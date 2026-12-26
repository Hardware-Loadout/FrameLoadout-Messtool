using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrameLoadout.Frames;
using FrameLoadout.Sensors;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

// Messwerte in die Felder des Overlays schreiben.
public partial class OverlayWindow
{
    internal void UpdateText(LiveFrames live, SensorSample? s, HardwareInfo hw, string? processName, bool recording, TimeSpan recElapsed)
    {
        GpuName.Text = OverlayName(hw.GpuDisplayName);
        Graph.HasData = live.HasData;

        RecPanel.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        if (recording) RecText.Text = "REC " + (recElapsed.TotalHours >= 1 ? recElapsed.ToString(@"h\:mm\:ss", Fmt) : recElapsed.ToString(@"mm\:ss", Fmt));

        if (live.HasData)
        {
            FpsText.Text = live.Fps.ToString("0", Fmt);
            Set(FtText, live.FrametimeMs, "0.0", " ms");
            AvgText.Text = live.AvgFps.ToString("0", Fmt);
            Low1Text.Text = live.Low1Fps.ToString("0", Fmt);
            Low01Text.Text = live.Low01Fps.ToString("0", Fmt);
        }
        else
        {
            FpsText.Text = "–";
            Plain(FtText, "–");
            AvgText.Text = Low1Text.Text = Low01Text.Text = "–";
        }

        // Temperatur färbt sich, wenn es heiß wird.
        Brush? tempColor = null;
        if (s?.GpuTempC >= 87) tempColor = HotBrush;
        else if (s?.GpuTempC >= 80) tempColor = WarnBrush;
        Set(GpuTemp, s?.GpuTempC, "0", " °C", tempColor);
        Set(GpuLoad, s?.GpuLoadPct, "0", Pct);
        Set(GpuPower, s?.GpuPowerW, "0.0", " W");
        Set(GpuClock, s?.GpuCoreMhz, "0", " MHz");
        // Wie Afterburner abgeschnitten, nicht gerundet (1068,75 mV -> "1068 mV").
        Set(GpuVolt, s?.GpuVoltMv is { } mv ? Math.Floor(mv) : null, "0", " mV");
        Set(MemClock, s?.GpuMemMhz, "0", " MHz");

        // VRAM in MB wie bei Afterburner, damit sich die Werte direkt vergleichen lassen.
        double? vramShare = s?.VramUsedMb is { } vu && hw.VramTotalMb is { } vt && vt > 0 ? vu / vt : null;
        Set(Vram, s?.VramUsedMb, "0", hw.VramTotalMb is { } tot ? $" / {tot.ToString("0", Fmt)} MB" : " MB");
        Plain(VramPct, vramShare is { } vs ? (vs * 100).ToString("0", Fmt) + Pct : "");
        VramScale.ScaleX = Share(vramShare);
        bool vramWarn = vramShare >= 0.92; // fast voll -> Balken wird orange
        if (vramWarn != _vramWarn)
        {
            _vramWarn = vramWarn;
            if (vramWarn) VramBar.Fill = WarnBrush;
            else VramBar.ClearValue(System.Windows.Shapes.Shape.FillProperty);
        }

        Set(FanRpm, s?.FanRpm, "0", T(" U/min", " rpm"));
        Plain(FanPct, s?.FanPct is { } fp ? fp.ToString("0", Fmt) + Pct : "");
        FanScale.ScaleX = Share(s?.FanPct / 100);

        Set(CpuLoad, s?.CpuLoadPct, "0", Pct);
        CpuScale.ScaleX = Share(s?.CpuLoadPct / 100);
        // Temperatur und Watt des Prozessors nur zeigen, wenn sie lesbar sind (ohne Treiber nicht).
        string cpuExtra = "";
        if (s?.CpuTempC is { } ct) cpuExtra = ct.ToString("0", Fmt) + " °C";
        if (s?.CpuPowerW is { } cp) cpuExtra += (cpuExtra.Length > 0 ? " · " : "") + cp.ToString("0", Fmt) + " W";
        Plain(CpuExtra, cpuExtra);

        double? ramShare = s?.RamUsedMb is { } ru && hw.RamTotalMb > 0 ? ru / hw.RamTotalMb : null;
        Set(Ram, s?.RamUsedMb, "0", " MB");
        Plain(RamPct, ramShare is { } rs ? (rs * 100).ToString("0", Fmt) + Pct : "");
        RamScale.ScaleX = Share(ramShare);

        Plain(ProcText, string.IsNullOrEmpty(processName)
            ? T("Kein Spiel erkannt", "No game detected")
            : $"{processName} · {(live.HasData ? FrameSourceNames.Of(live.Source) : T("keine Bilder", "no frames"))}"
              + (live.Check.Status == CountCheckStatus.Mismatch ? T(" · ZÄHLUNG UNSICHER", " · COUNT UNCERTAIN") : ""));
    }

    /// <summary>Kartenname für die schmale Kopfzeile: ohne „NVIDIA“/„AMD“ davor, damit das Modell auch neben „REC“ ganz zu lesen ist.</summary>
    internal static string OverlayName(string name)
    {
        foreach (string brand in new[] { "NVIDIA ", "AMD " })
            if (name.StartsWith(brand, StringComparison.OrdinalIgnoreCase)) return name[brand.Length..];
        return name;
    }

    private static double Share(double? v) => v.HasValue ? Math.Clamp(v.Value, 0, 1) : 0;

    /// <summary>Text nur anfassen, wenn er sich geändert hat (spart Rechenzeit).</summary>
    private static void Plain(TextBlock tb, string text)
    {
        if (tb.Tag as string == text) return;
        tb.Tag = text;
        tb.Text = text;
    }

    /// <summary>Messwert setzen: Zahl hell und groß, Einheit kleiner und grau. Fehlt der Wert, steht "n. v." da.</summary>
    private static void Set(TextBlock tb, double? v, string format, string unit, Brush? color = null)
    {
        string? num = v?.ToString(format, Fmt);
        string mark = "";
        if (color != null) mark = ReferenceEquals(color, HotBrush) ? "!h" : "!w";
        string key = (num ?? NV) + unit + mark;
        if (tb.Tag as string == key) return;
        tb.Tag = key;
        tb.Inlines.Clear();
        if (num == null)
        {
            tb.Inlines.Add(new System.Windows.Documents.Run(NV) { Foreground = UnitBrush, FontSize = tb.FontSize * 0.8 });
            return;
        }
        var n = new System.Windows.Documents.Run(num);
        if (color != null) n.Foreground = color;
        tb.Inlines.Add(n);
        tb.Inlines.Add(new System.Windows.Documents.Run(unit) { Foreground = UnitBrush, FontSize = Math.Round(tb.FontSize * 0.72, 1) });
    }
}
