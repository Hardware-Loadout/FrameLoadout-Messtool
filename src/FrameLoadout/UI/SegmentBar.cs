using System;
using System.Windows;
using System.Windows.Media;

namespace FrameLoadout.UI;

/// <summary>
/// Balken aus einzelnen Stücken (wie bei MSI Afterburner): blau bis zur Warngrenze, darüber orange.
/// Leere Stücke bleiben zart sichtbar, damit man die ganze Länge sieht.
/// </summary>
internal sealed class SegmentBar : FrameworkElement
{
    private static readonly Brush OnBrush = Frozen(Color.FromRgb(0x36, 0xC2, 0xFF));
    private static readonly Brush HotBrush = Frozen(Color.FromRgb(0xF0, 0x96, 0x2F));
    private static readonly Brush OffBrush = Frozen(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));

    private double? _value;

    /// <summary>Wert ganz rechts (voller Balken).</summary>
    public double Maximum { get; set; } = 100;

    /// <summary>Ab diesem Wert werden die Stücke orange (null = nie).</summary>
    public double? HotFrom { get; set; }

    /// <summary>Breite eines Stücks samt Abstand.</summary>
    public double Step { get; set; } = 7;

    /// <summary>Aktueller Wert (null = nicht verfügbar, alle Stücke leer).</summary>
    public double? Value
    {
        get => _value;
        set
        {
            if (Nullable.Equals(_value, value)) return;
            _value = value;
            InvalidateVisual();
        }
    }

    /// <summary>Wie viele Stücke bei diesem Wert leuchten (für Tests und die Vorschau).</summary>
    internal static int LitCount(double? value, double maximum, int count)
    {
        if (value is not { } v || maximum <= 0 || count <= 0 || double.IsNaN(v)) return 0;
        double share = Math.Clamp(v / maximum, 0, 1);
        return (int)Math.Round(share * count, MidpointRounding.AwayFromZero);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double step = Math.Max(3, Step);
        int count = Math.Max(1, (int)Math.Floor((w + 2) / step));
        double gap = 2;
        double segW = (w - gap * (count - 1)) / count;
        int lit = LitCount(_value, Maximum, count);
        int hotIndex = HotFrom is { } hf && Maximum > 0 ? (int)Math.Floor(Math.Clamp(hf / Maximum, 0, 1) * count) : int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Brush b = i < lit ? (i >= hotIndex ? HotBrush : OnBrush) : OffBrush;
            drawingContext.DrawRoundedRectangle(b, null, new Rect(i * (segW + gap), 0, segW, h), 1.5, 1.5);
        }
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
