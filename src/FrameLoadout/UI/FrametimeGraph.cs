using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using FrameLoadout.Frames;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

/// <summary>
/// Frametime-Verlauf, gezeichnet nach dem Prinzip von Afterburner/RivaTuner:
/// jedes Bild ist genau einen Bildpunkt breit, mit jedem neuen Bild rückt der Graph einen Bildpunkt weiter.
/// Die Geschwindigkeit hängt dadurch von den FPS ab, genau wie dort.
/// </summary>
internal sealed class FrametimeGraph : FrameworkElement
{
    private IReadOnlyList<FrameSample> _frames = Array.Empty<FrameSample>();
    private int _last = -1;            // Index des neuesten gezeichneten Bildes
    private long _lastDrawnTs;         // Zeitpunkt des neuesten gezeichneten Bildes
    private double _pixelScale = 1;    // Bildpunkte pro WPF-Einheit
    private Pen _linePen;
    private FormattedText? _emptyText;
    private static readonly Brush BackBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)));
    private static readonly Pen GridPen = FrozenPen(new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly Brush LabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E)));
    private static readonly Brush ScaleBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x99, 0x7D, 0x85, 0x90)));
    private static readonly Typeface LabelFace = new("Bahnschrift");
    private Brush _fillBrush;
    private FormattedText? _scaleTop, _scaleMid;
    private double _scaleFor = -1;

    /// <summary>Deckkraft der Fläche unter der Linie: oben im Graphen kräftiger, unten zarter (0–255).</summary>
    internal const int FillAlphaTop = 96, FillAlphaBottom = 40;

    public FrametimeGraph()
    {
        _linePen = FrozenPen(new SolidColorBrush(Color.FromRgb(0x36, 0xC2, 0xFF)), 1.4);
        _fillBrush = MakeFill(Color.FromRgb(0x36, 0xC2, 0xFF));
    }

    public void SetAccent(Color c)
    {
        _linePen = FrozenPen(new SolidColorBrush(c), 1.4);
        _fillBrush = MakeFill(c);
        _accentArgb = (c.R << 16) | (c.G << 8) | c.B;
    }

    private int _accentArgb = 0x36C2FF;
    private System.Windows.Media.Imaging.WriteableBitmap? _bitmap;

    /// <summary>
    /// true = Linie und Fläche werden Bildpunkt für Bildpunkt in ein Bild geschrieben (wie die Overlay-Ebene).
    /// Viel sparsamer als Linien-Geometrie, wenn der Graph sehr oft neu gezeichnet wird (Mess-Seite im Hauptfenster).
    /// </summary>
    public bool PixelMode { get; set; }

    /// <summary>Linie und Fläche als Bild zeichnen (PixelMode). Gibt false zurück, wenn es nichts zu zeichnen gibt.</summary>
    private bool RenderPixels(DrawingContext dc, double w, double h, double top)
    {
        if (_frames is not List<FrameSample> list) return false;
        double ps = _pixelScale > 0 ? _pixelScale : 1;
        int pw = Math.Max(1, (int)Math.Floor(w * ps)), ph = Math.Max(1, (int)Math.Floor(h * ps));
        if (_bitmap == null || _bitmap.PixelWidth != pw || _bitmap.PixelHeight != ph)
            _bitmap = new System.Windows.Media.Imaging.WriteableBitmap(pw, ph, 96 * ps, 96 * ps, PixelFormats.Pbgra32, null);
        _bitmap.Lock();
        try
        {
            GraphLayer.Draw(_bitmap.BackBuffer, pw, ph, list, _last, (float)Math.Max(0.5, 0.7 * ps), _accentArgb, top);
            _bitmap.AddDirtyRect(new Int32Rect(0, 0, pw, ph));
        }
        finally
        {
            _bitmap.Unlock();
        }
        dc.DrawImage(_bitmap, new Rect(0, 0, pw / ps, ph / ps));
        return true;
    }

    private static LinearGradientBrush MakeFill(Color c)
    {
        var b = new LinearGradientBrush(
            Color.FromArgb(FillAlphaTop, c.R, c.G, c.B), Color.FromArgb(FillAlphaBottom, c.R, c.G, c.B), 90)
        {
            MappingMode = BrushMappingMode.Absolute,
        };
        b.Freeze();
        return b;
    }

    /// <summary>Beschriftung nach einem Sprachwechsel neu erzeugen.</summary>
    public void LanguageChanged()
    {
        _scaleTop = _emptyText = null;
        InvalidateVisual();
    }

    /// <summary>Skala klein an den linken Rand schreiben: oberer Rand und Mitte in Millisekunden.</summary>
    private void DrawScale(DrawingContext dc, double h)
    {
        double top = TopMs >= 1 ? TopMs : 50;
        if (_scaleTop == null || !GraphLayer.Same(_scaleFor, top))
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            _scaleTop = new FormattedText(top.ToString("0.#", Culture) + " ms", CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, LabelFace, 8.5, ScaleBrush, dpi);
            _scaleMid = new FormattedText((top / 2).ToString("0.#", Culture), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, LabelFace, 8.5, ScaleBrush, dpi);
            _scaleFor = top;
        }
        dc.DrawText(_scaleTop, new Point(5, 2));
        dc.DrawText(_scaleMid!, new Point(5, h / 2 - _scaleMid!.Height - 0.5));
    }

    /// <summary>Wie viele Bilder der Graph höchstens zeigt (= seine Breite in Bildpunkten).</summary>
    public int Capacity(double pixelScale) => Math.Max(16, (int)Math.Ceiling(ActualWidth * pixelScale) + 2);

    /// <summary>
    /// Neue Daten übergeben. Gezeichnet werden alle Bilder bis zum Zeitpunkt edgeTs.
    /// Neu gezeichnet wird nur, wenn seit dem letzten Mal ein Bild dazugekommen ist.
    /// </summary>
    /// <param name="frames">Bilder in zeitlicher Reihenfolge.</param>
    /// <param name="edgeTs">Bis zu diesem Zeitpunkt (QPC-Ticks) wird gezeichnet.</param>
    /// <param name="pixelScale">Bildpunkte pro WPF-Einheit (Bildschirm-Skalierung × Overlay-Größe).</param>
    /// <returns>true, wenn neu gezeichnet wird.</returns>
    public bool SetFrames(IReadOnlyList<FrameSample> frames, long edgeTs, double pixelScale)
    {
        int last = frames.Count - 1;
        while (last >= 0 && frames[last].Ts > edgeTs) last--;
        long ts = last >= 0 ? frames[last].Ts : 0;
        _frames = frames;
        _last = last;
        if (ts == _lastDrawnTs && GraphLayer.Same(pixelScale, _pixelScale)) return false;
        _lastDrawnTs = ts;
        _pixelScale = pixelScale;
        InvalidateVisual();
        return true;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var dc = drawingContext;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        dc.DrawRoundedRectangle(BackBrush, null, new Rect(0, 0, w, h), 6, 6);

        if (LiveLayer)
        {
            // Im laufenden Overlay zeichnet GraphLayer die Linie. Hier nur Hintergrund, Mittellinie und Skala.
            if (_hasData)
            {
                dc.DrawLine(GridPen, new Point(0, h / 2), new Point(w, h / 2));
                DrawScale(dc, h);
            }
            else DrawEmpty(dc, w, h);
            return;
        }

        double ps = _pixelScale > 0 ? _pixelScale : 1;
        int cols = (int)Math.Floor(w * ps);
        int first = Math.Max(0, _last - cols + 1);
        int count = _last - first + 1;
        if (count < 2 || _last >= _frames.Count)
        {
            DrawEmpty(dc, w, h);
            return;
        }

        double top = TopMs >= 1 ? TopMs : 50; // feste Skala wie bei Afterburner

        dc.DrawLine(GridPen, new Point(0, h / 2), new Point(w, h / 2));
        DrawScale(dc, h);
        if (PixelMode && RenderPixels(dc, w, h, top)) return;

        // Neuestes Bild ganz rechts, jedes ältere genau einen Bildpunkt weiter links.
        // Erst die zarte Fläche unter der Linie, dann die Linie selbst (wie GraphLayer im laufenden Overlay).
        var geo = new StreamGeometry();
        var area = new StreamGeometry();
        using (var g = geo.Open())
        using (var a = area.Open())
        {
            double xFirst = (cols - (_last - first) - 0.5) / ps, xLast = (cols - 0.5) / ps;
            a.BeginFigure(new Point(xFirst, h), true, true);
            for (int i = first; i <= _last; i++)
            {
                double x = (cols - (_last - i) - 0.5) / ps;
                double y = h - Math.Min(_frames[i].Ms, top) / top * (h - 2) - 1;
                if (i == first) g.BeginFigure(new Point(x, y), false, false);
                else g.LineTo(new Point(x, y), true, false);
                a.LineTo(new Point(x, y), false, false);
            }
            a.LineTo(new Point(xLast, h), false, false);
        }
        geo.Freeze();
        area.Freeze();
        if (_fillBrush is LinearGradientBrush lg && !GraphLayer.Same(lg.EndPoint.Y, h))
        {
            var b = lg.Clone();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(0, h);
            b.Freeze();
            _fillBrush = b;
        }
        var clip = new RectangleGeometry(new Rect(0, 0, w, h), 6, 6);
        clip.Freeze();
        dc.PushClip(clip); // Fläche bleibt innerhalb der runden Ecken
        dc.DrawGeometry(_fillBrush, null, area);
        dc.Pop();
        dc.DrawGeometry(null, _linePen, geo);
    }

    /// <summary>true = die Linie zeichnet GraphLayer; dieses Element liefert nur den Hintergrund.</summary>
    public bool LiveLayer { get; set; }

    /// <summary>Oberer Rand des Graphen in Millisekunden (feste Skala).</summary>
    public double TopMs { get; set; } = 50;

    private bool _hasData;

    /// <summary>Gibt es gerade Bilder vom Spiel? Sonst steht "keine Bilder" im Feld.</summary>
    public bool HasData
    {
        get => _hasData;
        set
        {
            if (_hasData == value) return;
            _hasData = value;
            if (LiveLayer) InvalidateVisual();
        }
    }

    private void DrawEmpty(DrawingContext dc, double w, double h)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _emptyText ??= new FormattedText(T("keine Bilder", "no frames"), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelFace, 10, LabelBrush, dpi);
        dc.DrawText(_emptyText, new Point((w - _emptyText.Width) / 2, (h - _emptyText.Height) / 2));
    }

    private static SolidColorBrush Frozen(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }

    private static Pen FrozenPen(Brush b, double thickness)
    {
        var p = new Pen(b, thickness) { LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
}
