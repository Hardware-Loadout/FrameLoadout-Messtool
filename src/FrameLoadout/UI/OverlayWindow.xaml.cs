using System;
using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using FrameLoadout.Frames;
using FrameLoadout.Native;
using Forms = System.Windows.Forms;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

/// <summary>Lage und Aussehen des Overlays, wie der Nutzer es eingestellt hat.</summary>
/// <param name="Position">ObenLinks … UntenRechts, Mitte oder Frei.</param>
/// <param name="FreeX">Nur bei Frei: Anteil des freien Platzes (0 = ganz links, 1 = ganz rechts).</param>
/// <param name="FreeY">Nur bei Frei: Anteil des freien Platzes (0 = ganz oben, 1 = ganz unten).</param>
/// <param name="Screen">"" = Hauptbildschirm, sonst der Windows-Name.</param>
/// <param name="Scale">Größe (1 = normal).</param>
/// <param name="Opacity">Deckkraft des Hintergrunds in Prozent.</param>
internal readonly record struct OverlayLook(string Position, double FreeX, double FreeY, string Screen, double Scale, int Opacity);

/// <summary>
/// Das Overlay: ein eigenes, durchsichtiges Fenster über allem, durchklickbar,
/// ohne Taskleisten-Eintrag. Es wird nichts ins Spiel eingeschleust.
/// </summary>
public partial class OverlayWindow : Window
{
    private static CultureInfo Fmt => Lang.Culture; // Komma oder Punkt, je nach Sprache
    private static string NV => T("n. v.", "n/a");
    private string _corner = "ObenLinks";
    private double _freeX = 0.5, _freeY = 0.5;   // Lage bei "Frei" als Anteil des freien Platzes
    private int _bgPercent = -1;                 // Deckkraft des Hintergrunds in Prozent (-1 = noch nicht gesetzt)
    private bool _moveMode, _dragging;
    private Action<OverlayLook>? _moved;
    private Win32.POINT _dragStartCursor;
    private WindowRect.Rect _dragStartRect;      // Lage des Overlays beim Anfassen (Bildpunkte)
    private string _screenName = "";             // "" = Hauptbildschirm, sonst Windows-Name des Bildschirms
    private static readonly Brush BorderNormal = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
    private static readonly Brush BorderMove = Frozen(Color.FromRgb(0xD8, 0x8A, 0x35)); // Orange: Overlay ist anfassbar
    private IntPtr _hwnd;
    private GraphLayer? _layer;
    private double _graphTopMs = 50;
    private Color _accent = Color.FromRgb(0x36, 0xC2, 0xFF);

    private static readonly Brush UnitBrush = Frozen(0x8B, 0x94, 0x9E);
    private static readonly Brush WarnBrush = Frozen(0xFF, 0xB4, 0x54);
    private static readonly Brush HotBrush = Frozen(0xFF, 0x5A, 0x5A);
    private bool _vramWarn;

    public OverlayWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => PlaceInCorner();
        _lockTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _lockTimer.Tick += (_, _) => WatchLockButton();
        _saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => ReportNow();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _lockTimer.Start();
            else
            {
                _lockTimer.Stop();
                EndMove(); // ausgeblendet: beim nächsten Einblenden wieder gesperrt
            }
        };
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b) => Frozen(Color.FromRgb(r, g, b));

    private static SolidColorBrush Frozen(Color c)
    {
        var br = new SolidColorBrush(c);
        br.Freeze();
        return br;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        long ex = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE).ToInt64();
        ex |= Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_LAYERED | Win32.WS_EX_TOPMOST;
        Win32.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));

        // Das Fenster ist echt durchsichtig (AllowsTransparency): Der Hintergrund kann durchscheinen,
        // Zahlen bleiben voll deckend. Runde Ecken und Rand zeichnet "Root" selbst.
        // Text ändert sich nur 5-mal pro Sekunde; die schnelle Frametime-Linie zeichnet GraphLayer getrennt.
    }

    internal void ApplySettings(AppSettings s)
    {
        _graphTopMs = s.OverlayGraphSkalaMs;
        Graph.TopMs = _graphTopMs;
        Graph.LanguageChanged();
        LockBtn.ToolTip = LockTip(_moveMode);
        _layer?.SetScale(_graphTopMs);
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(s.OverlayAkzentfarbe);
            // Eine gemeinsame Farbe für Kartenname, Logo-Kurve, Balken und Leuchtstreifen
            Root.Resources["Akzent"] = Frozen(c.R, c.G, c.B);
            StreifenAkzent.Color = c;
            StreifenEnde.Color = Color.FromArgb(0, c.R, c.G, c.B);
            Graph.SetAccent(c);
            _accent = c;
            _layer?.SetAccent(c);
        }
        catch
        {
            // ungültige Farbe -> Standard bleibt
        }
        ApplyLook(s.OverlayEcke, s.OverlayFreiX, s.OverlayFreiY, s.OverlayGroesse, s.OverlayDeckkraft, s.OverlayBildschirm);
    }

    /// <summary>Lage, Größe und Deckkraft setzen. Auch für die Sofort-Vorschau aus dem Einstellungsfenster.</summary>
    /// <param name="position">ObenLinks … UntenRechts, Mitte oder Frei.</param>
    /// <param name="freeX">Nur bei Frei: 0 = ganz links, 1 = ganz rechts.</param>
    /// <param name="freeY">Nur bei Frei: 0 = ganz oben, 1 = ganz unten.</param>
    /// <param name="scale">Größe (1 = normal).</param>
    /// <param name="opacityPercent">Deckkraft des Hintergrunds in Prozent (100 = voll deckend, 0 = nur Zahlen und Kacheln).</param>
    /// <param name="screen">Bildschirm, auf dem das Overlay liegt: "" = Hauptbildschirm, sonst der Windows-Name (z. B. \\.\DISPLAY1).</param>
    internal void ApplyLook(string position, double freeX, double freeY, double scale, int opacityPercent, string screen = "")
    {
        _corner = position;
        _screenName = screen ?? "";
        _freeX = Math.Clamp(freeX, 0, 1);
        _freeY = Math.Clamp(freeY, 0, 1);
        ScaleT.ScaleX = ScaleT.ScaleY = scale;
        opacityPercent = Math.Clamp(opacityPercent, 0, 100);
        if (opacityPercent != _bgPercent)
        {
            _bgPercent = opacityPercent;
            ApplyBackground();
        }
        PlaceInCorner();
    }

    /// <summary>Nur der dunkle Hintergrund wird durchsichtig – Zahlen, Balken und Linie bleiben kräftig.</summary>
    private void ApplyBackground()
    {
        // Ganz durchsichtige Stellen nimmt Windows nicht als Treffer für die Maus. Entsperrt bleibt darum ein
        // kaum sichtbarer Rest, damit man das Overlay überall anfassen kann.
        double opacity = Math.Max(_bgPercent / 100.0, _moveMode ? 0.02 : 0);
        var bg = new LinearGradientBrush(Color.FromRgb(0x13, 0x16, 0x1C), Color.FromRgb(0x0A, 0x0C, 0x10), 90) { Opacity = opacity };
        bg.Freeze();
        Root.Background = bg;
    }

    /// <summary>Deckkraft des Hintergrunds in Prozent, wie zuletzt gesetzt.</summary>
    internal int BackgroundPercent => _bgPercent;

    /// <summary>Der gewählte Bildschirm. Ist er nicht (mehr) angeschlossen, der Hauptbildschirm.</summary>
    private Forms.Screen TargetScreen()
    {
        var chosen = _screenName.Length == 0
            ? null
            : Array.Find(Forms.Screen.AllScreens, s => string.Equals(s.DeviceName, _screenName, StringComparison.OrdinalIgnoreCase));
        return chosen ?? Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
    }

    /// <summary>Name des Bildschirms, auf dem das Overlay gerade liegt ("" = Hauptbildschirm).</summary>
    internal string ScreenName => _screenName;

    /// <summary>true = das Overlay liegt auf demselben Bildschirm wie das angegebene Fenster (z. B. das Spiel).</summary>
    internal bool SharesScreenWith(IntPtr otherWindow)
    {
        if (_hwnd == IntPtr.Zero || otherWindow == IntPtr.Zero) return true;
        return string.Equals(Forms.Screen.FromHandle(_hwnd).DeviceName, Forms.Screen.FromHandle(otherWindow).DeviceName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Overlay an seinen Platz auf dem gewählten Bildschirm setzen.
    /// Gerechnet wird in Bildpunkten des gesamten Desktops, damit es auf jedem Bildschirm stimmt
    /// (auch links vom oder über dem Hauptbildschirm und bei unterschiedlicher Skalierung).
    /// </summary>
    internal void PlaceInCorner()
    {
        if (_dragging || (!IsLoaded && !IsVisible) || !WindowRect.TryGet(_hwnd, out var r)) return;
        var b = TargetScreen().Bounds;
        int fw = Math.Max(0, b.Width - r.Width), fh = Math.Max(0, b.Height - r.Height); // freier Platz neben dem Overlay
        double x = fw / 2.0, y = fh / 2.0;                                              // ohne weitere Angabe: Mitte
        if (_corner == "Frei")
        {
            x = _freeX * fw;
            y = _freeY * fh;
        }
        else
        {
            double rand = 16 * VisualTreeHelper.GetDpi(this).DpiScaleX; // Abstand zum Bildschirmrand
            double mx = Math.Min(rand, fw / 2.0), my = Math.Min(rand, fh / 2.0);
            if (_corner.EndsWith("Links", StringComparison.Ordinal)) x = mx;
            else if (_corner.EndsWith("Rechts", StringComparison.Ordinal)) x = fw - mx;
            if (_corner.StartsWith("Oben", StringComparison.Ordinal)) y = my;
            else if (_corner.StartsWith("Unten", StringComparison.Ordinal)) y = fh - my;
        }
        MoveTo(b.Left + (int)Math.Round(x), b.Top + (int)Math.Round(y), r);
    }

    private void MoveTo(int x, int y, WindowRect.Rect current)
    {
        if (x == current.Left && y == current.Top) return;
        Win32.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }

    /// <summary>Overlay erneut ganz nach vorne holen (Spiele setzen sich manchmal selbst nach vorne).</summary>
    internal void KeepOnTop()
    {
        if (_hwnd != IntPtr.Zero)
            Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        _layer?.Raise(); // die Linie muss über diesem Fenster liegen
    }

    /// <summary>
    /// Graph an die Messung anschließen. Die Linie zeichnet eine eigene Zeichenfläche (GraphLayer)
    /// im Takt des Bildschirms; dieses Fenster liefert nur den Hintergrund und die Lage.
    /// </summary>
    internal void AttachTracker(PresentTracker tracker)
    {
        _layer = new GraphLayer(tracker);
        _layer.SetAccent(_accent);
        _layer.SetScale(_graphTopMs);
        _layer.Start();
        Graph.LiveLayer = true;
        IsVisibleChanged += (_, _) => SyncGraphLayer();
        LocationChanged += (_, _) => SyncGraphLayer();
        LayoutUpdated += (_, _) => SyncGraphLayer();
        Closed += (_, _) => _layer.Dispose();
    }

    /// <summary>Der Linien-Zeichenfläche sagen, wo der Graph gerade auf dem Bildschirm liegt.</summary>
    private void SyncGraphLayer()
    {
        if (_layer == null) return;
        if (!IsVisible || PresentationSource.FromVisual(Graph) == null || Graph.ActualWidth <= 0)
        {
            _layer.SetVisible(false);
            return;
        }
        double ps = VisualTreeHelper.GetDpi(this).DpiScaleX * ScaleT.ScaleX;
        Point p = Graph.PointToScreen(new Point(0, 0));
        _layer.SetLayout((int)Math.Round(p.X), (int)Math.Round(p.Y),
            (int)Math.Round(Graph.ActualWidth * ps), (int)Math.Round(Graph.ActualHeight * ps), ps);
        _layer.SetVisible(true);
    }
}
