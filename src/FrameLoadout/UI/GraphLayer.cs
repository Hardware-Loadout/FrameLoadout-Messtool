using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using FrameLoadout.Frames;

namespace FrameLoadout.UI;

/// <summary>
/// Die Frametime-Linie als eigene, kleine Zeichenfläche über dem Overlay.
/// Sie hat einen eigenen Thread, der genau im Takt des Bildschirms läuft (unabhängig vom restlichen Fenster)
/// und zeichnet nach dem Prinzip von Afterburner/RivaTuner: jedes Bild ist einen Bildpunkt breit,
/// mit jedem neuen Bild rückt die Linie einen Bildpunkt weiter.
/// Durchklickbar, nimmt nie den Fokus, nichts wird ins Spiel eingeschleust.
/// </summary>
internal sealed class GraphLayer : IDisposable
{
    private readonly PresentTracker _tracker;
    private readonly object _sync = new();
    private Thread? _thread;
    private volatile bool _run;

    // Vom Oberflächen-Thread gesetzt, vom Zeichen-Thread gelesen (unter _sync)
    private int _x, _y, _w, _h;
    private double _ps = 1;
    private bool _visible;
    private bool _raise;
    private int _argb = unchecked((int)0xFF36C2FF);
    private double _topMs = 50;
    private int _version;

    public GraphLayer(PresentTracker tracker)
    {
        _tracker = tracker;
    }

    /// <summary>Zwei Kommazahlen gelten als gleich, wenn sie sich praktisch nicht unterscheiden.</summary>
    internal static bool Same(double a, double b) => Math.Abs(a - b) < 1e-9;

    public void Start()
    {
        if (_thread != null) return;
        _run = true;
        _thread = new Thread(ThreadProc) { IsBackground = true, Name = "Graph", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Lage und Größe in Bildpunkten des Bildschirms; ps = Bildpunkte pro WPF-Einheit.</summary>
    public void SetLayout(int x, int y, int w, int h, double ps)
    {
        lock (_sync)
        {
            if (x == _x && y == _y && w == _w && h == _h && Same(ps, _ps)) return;
            _x = x; _y = y; _w = w; _h = h; _ps = ps;
            _version++;
        }
    }

    public void SetVisible(bool visible)
    {
        lock (_sync)
        {
            if (_visible == visible) return;
            _visible = visible;
            _raise = visible;
            _version++;
        }
    }

    public void SetAccent(System.Windows.Media.Color c)
    {
        lock (_sync)
        {
            _argb = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
            _version++;
        }
    }

    /// <summary>Feste Skala: der obere Rand des Graphen in Millisekunden (wie bei Afterburner, dort 50 ms).</summary>
    public void SetScale(double topMs)
    {
        lock (_sync)
        {
            if (Same(_topMs, topMs)) return;
            _topMs = topMs;
            _version++;
        }
    }

    /// <summary>Wieder ganz nach vorne holen (über das Overlay-Fenster).</summary>
    public void Raise()
    {
        lock (_sync) _raise = true;
    }

    public void Dispose()
    {
        _run = false;
        _thread?.Join(1000);
        _thread = null;
    }

    // ---------- Zeichen-Thread ----------

    private void ThreadProc()
    {
        IntPtr hwnd = IntPtr.Zero, memDc = IntPtr.Zero, dib = IntPtr.Zero, oldBmp = IntPtr.Zero, bits = IntPtr.Zero;
        var frames = new List<FrameSample>(4096);
        int version = -1, w = 0, h = 0, x = 0, y = 0, argb = 0;
        double ps = 1, topMs = 50;
        bool visible = false, shown = false;
        long lastDrawnTs = -1;
        double delay = 0.1;
        long lastLoop = 0;
        long freq = Stopwatch.Frequency;

        // Kontrolle fürs Protokoll
        long diagStart = 0, lastDraw = 0;
        int diagLoops = 0, diagDraws = 0, diagLogs = 0;
        double diagMaxGap = 0;

        try
        {
            hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST,
                "Static", "Frame Loadout Graph", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                Log.Error("Graph: Fenster konnte nicht angelegt werden (Code " + Marshal.GetLastWin32Error() + ")");
                return;
            }

            while (_run)
            {
                while (PeekMessageW(out MSG msg, IntPtr.Zero, 0, 0, 1))
                {
                    TranslateMessage(ref msg);
                    DispatchMessageW(ref msg);
                }

                bool layoutChanged = false, raise;
                lock (_sync)
                {
                    raise = _raise;
                    _raise = false;
                    if (version != _version)
                    {
                        version = _version;
                        layoutChanged = true;
                        visible = _visible && _w > 4 && _h > 4;
                        x = _x; y = _y; ps = _ps; argb = _argb; topMs = _topMs;
                        if (_w != w || _h != h)
                        {
                            w = _w; h = _h;
                            if (memDc != IntPtr.Zero) { SelectObject(memDc, oldBmp); DeleteDC(memDc); memDc = IntPtr.Zero; }
                            if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
                        }
                    }
                }

                if (!visible)
                {
                    if (shown) { ShowWindow(hwnd, SW_HIDE); shown = false; }
                    lastDrawnTs = -1;
                    Thread.Sleep(50);
                    continue;
                }

                if (dib == IntPtr.Zero)
                {
                    var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                    IntPtr screen = GetDC(IntPtr.Zero);
                    memDc = CreateCompatibleDC(screen);
                    dib = CreateDIBSection(screen, ref bi, 0, out bits, IntPtr.Zero, 0);
                    ReleaseDC(IntPtr.Zero, screen);
                    if (dib == IntPtr.Zero || bits == IntPtr.Zero)
                    {
                        Log.Error("Graph: Zeichenfläche konnte nicht angelegt werden");
                        return;
                    }
                    oldBmp = SelectObject(memDc, dib);
                    layoutChanged = true;
                }

                // Windows meldet die Bilder leicht verspätet und in Schüben. Gezeichnet wird darum mit einer kleinen,
                // gleichbleibenden Verzögerung – so rückt die Linie Bild für Bild weiter statt in Sprüngen.
                long now = Stopwatch.GetTimestamp();
                double dt = lastLoop == 0 ? 0 : (now - lastLoop) / (double)freq;
                lastLoop = now;
                delay += (_tracker.GraphDelaySeconds - delay) * (1 - Math.Exp(-dt / 0.5));

                long nowTs = _tracker.CopyGraph(w + 1024, frames);
                long edge = (nowTs == 0 ? now : nowTs) - (long)(delay * freq);
                int last = frames.Count - 1;
                while (last >= 0 && frames[last].Ts > edge) last--;
                long ts = last >= 0 ? frames[last].Ts : 0;

                if (ts != lastDrawnTs || layoutChanged)
                {
                    lastDrawnTs = ts;
                    Draw(bits, w, h, frames, last, (float)Math.Max(0.5, 0.7 * ps), argb, topMs);
                    var dst = new POINT { x = x, y = y };
                    var size = new SIZE { cx = w, cy = h };
                    var src = new POINT();
                    var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                    UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
                    if (!shown) { ShowWindow(hwnd, SW_SHOWNOACTIVATE); shown = true; raise = true; }

                    diagDraws++;
                    if (lastDraw != 0)
                    {
                        double gap = (now - lastDraw) / (double)freq;
                        if (gap > diagMaxGap) diagMaxGap = gap;
                    }
                    lastDraw = now;
                }
                if (raise)
                    SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // TOPMOST, NOSIZE|NOMOVE|NOACTIVATE

                diagLoops++;
                if (diagStart == 0) diagStart = now;
                double span = (now - diagStart) / (double)freq;
                if (span >= 10)
                {
                    if (diagLogs++ < 12)
                        Log.Info(string.Format(CultureInfo.InvariantCulture,
                            "Graph: {0:0} Takte/s, {1:0} neu gezeichnet/s, längster Abstand {2:0.0} ms, Verzögerung {3:0} ms",
                            diagLoops / span, diagDraws / span, diagMaxGap * 1000, delay * 1000));
                    diagLoops = diagDraws = 0;
                    diagMaxGap = 0;
                    diagStart = now;
                }

                // Auf das nächste Bild des Bildschirms warten (Takt von Windows selbst).
                if (DwmFlush() != 0) Thread.Sleep(4);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Graph", ex);
        }
        finally
        {
            if (memDc != IntPtr.Zero) { SelectObject(memDc, oldBmp); DeleteDC(memDc); }
            if (dib != IntPtr.Zero) DeleteObject(dib);
            if (hwnd != IntPtr.Zero) DestroyWindow(hwnd);
        }
    }

    /// <summary>
    /// Nur zur Kontrolle (--vorschau): zeichnet die Linie genau so wie im laufenden Overlay in ein Bild,
    /// auf dunklem Grund, und gibt es als fertiges Bild zurück.
    /// </summary>
    internal static unsafe System.Windows.Media.Imaging.BitmapSource RenderTest(List<FrameSample> frames, int w, int h, double ps)
    {
        var buf = new uint[w * h];
        fixed (uint* p = buf)
        {
            Draw((IntPtr)p, w, h, frames, frames.Count - 1, (float)Math.Max(0.5, 0.7 * ps), unchecked((int)0xFF36C2FF), 50);
            // über den Hintergrund des Graph-Feldes legen (dunkel + 7 % Weiß)
            for (int i = 0; i < buf.Length; i++)
            {
                uint v = p[i], a = v >> 24, inv = 255 - a;
                uint r = ((v >> 16) & 0xFF) + 0x1E * inv / 255, g = ((v >> 8) & 0xFF) + 0x20 * inv / 255, b = (v & 0xFF) + 0x25 * inv / 255;
                p[i] = 0xFF000000 | (r << 16) | (g << 8) | b;
            }
        }
        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, buf, w * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Neuestes Bild ganz rechts, jedes ältere genau einen Bildpunkt weiter links.</summary>
    internal static unsafe void Draw(IntPtr bits, int w, int h, List<FrameSample> frames, int last, float radius, int argb, double top)
    {
        uint* px = (uint*)bits;
        new Span<uint>(px, w * h).Clear();
        int first = Math.Max(0, last - w + 1);
        int count = last - first + 1;
        if (count < 2) return;
        // Feste Skala (0 bis top ms) wie bei Afterburner: ruhiger Verlauf bleibt flach, Ausreißer stechen heraus.
        // Längere Bilder als die Skala stoßen oben an.
        if (top < 1) top = 50;

        uint cr = (uint)(argb >> 16) & 0xFF, cg = (uint)(argb >> 8) & 0xFF, cb = (uint)argb & 0xFF;
        float x0 = 0, y0 = 0;
        for (int i = first; i <= last; i++)
        {
            float x1 = w - (last - i) - 0.5f;
            float y1 = (float)(h - Math.Min(frames[i].Ms, top) / top * (h - 2) - 1);
            if (i > first) Segment(px, w, h, x0, y0, x1, y1, radius, cr, cg, cb);
            x0 = x1;
            y0 = y1;
        }

        // Zarte Fläche unter der Linie: oben im Graphen kräftiger, unten zarter. Sie liegt "hinter" der Linie,
        // und bleibt innerhalb der runden Ecken des Graph-Feldes (Eckenradius 6 Einheiten).
        float aTop = FrametimeGraph.FillAlphaTop, aBottom = FrametimeGraph.FillAlphaBottom;
        float aStep = h > 1 ? (aBottom - aTop) / (h - 1) : 0;
        float corner = radius / 0.7f * 6f; // radius = 0,7 × Bildpunkte pro Einheit
        int cornerPx = (int)MathF.Ceiling(corner);
        for (int i = first; i <= last; i++)
        {
            int x = w - (last - i) - 1;
            if (x < 0 || x >= w) continue;
            int yStart = (int)(h - Math.Min(frames[i].Ms, top) / top * (h - 2) - 1);
            if (yStart < 0) yStart = 0;
            float edgeX = 0; // Abstand in die runde Ecke hinein (0 = Spalte liegt nicht in einer Ecke)
            if (x < cornerPx) edgeX = corner - (x + 0.5f);
            else if (x >= w - cornerPx) edgeX = (x + 0.5f) - (w - corner);
            for (int y = yStart; y < h; y++)
            {
                if (edgeX > 0 && y >= h - cornerPx)
                {
                    float edgeY = (y + 0.5f) - (h - corner);
                    if (edgeY > 0 && edgeX * edgeX + edgeY * edgeY > corner * corner) break; // außerhalb der runden Ecke
                }
                uint* p = px + y * w + x;
                uint pa = *p >> 24;
                if (pa >= 255) continue;
                uint k = (uint)(aTop + aStep * y) * (255 - pa) / 255;
                if (k == 0) continue;
                uint v = *p;
                *p = ((pa + k) << 24)
                     | ((((v >> 16) & 0xFF) + cr * k / 255) << 16)
                     | ((((v >> 8) & 0xFF) + cg * k / 255) << 8)
                     | ((v & 0xFF) + cb * k / 255);
            }
        }
    }

    /// <summary>
    /// Ein geglättetes Linienstück direkt in die Bildpunkte schreiben. Sehr sparsam: es werden nur die wenigen
    /// Bildpunkte rund um das Stück berührt. Überlappen sich zwei Stücke, gilt der kräftigere Wert (keine Flecken).
    /// </summary>
    private static unsafe void Segment(uint* px, int w, int h, float x0, float y0, float x1, float y1, float rad, uint cr, uint cg, uint cb)
    {
        float reach = rad + 1;
        int minX = Math.Max(0, (int)MathF.Floor(MathF.Min(x0, x1) - reach));
        int maxX = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(x0, x1) + reach));
        int minY = Math.Max(0, (int)MathF.Floor(MathF.Min(y0, y1) - reach));
        int maxY = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(y0, y1) + reach));
        float dx = x1 - x0, dy = y1 - y0;
        float len2 = dx * dx + dy * dy;
        float inv = len2 > 0 ? 1 / len2 : 0;
        for (int y = minY; y <= maxY; y++)
        {
            float cy = y + 0.5f;
            uint* row = px + y * w;
            for (int x = minX; x <= maxX; x++)
            {
                float cx = x + 0.5f;
                float t = ((cx - x0) * dx + (cy - y0) * dy) * inv;
                if (t < 0) t = 0; else if (t > 1) t = 1;
                float ex = cx - (x0 + t * dx), ey = cy - (y0 + t * dy);
                float cov = rad + 0.5f - MathF.Sqrt(ex * ex + ey * ey);
                if (cov <= 0) continue;
                uint a = cov >= 1 ? 255u : (uint)(cov * 255 + 0.5f);
                if ((row[x] >> 24) >= a) continue;
                // Farbe mit der Deckkraft vormultipliziert (so verlangt es Windows für durchscheinende Fenster)
                row[x] = (a << 24) | ((cr * a / 255) << 16) | ((cg * a / 255) << 8) | (cb * a / 255);
            }
        }
    }

    // ---------- Windows-Funktionen ----------

    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;
    private const uint ULW_ALPHA = 2;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; public uint lPrivate; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref MSG msg);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDc, ref POINT dst, ref SIZE size, IntPtr srcDc,
        ref POINT src, uint colorKey, ref BLENDFUNCTION blend, uint flags);

    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
}
