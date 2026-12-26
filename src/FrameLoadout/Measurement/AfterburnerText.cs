using System;
using System.Globalization;
using System.Linq;
using System.Text;
using FrameLoadout.Frames;

namespace FrameLoadout.Measurement;

/// <summary>Ergebnis als Text wie bei MSI Afterburner.</summary>
internal static class AfterburnerText
{
    /// <summary>
    /// Ergebnis im exakt gleichen Textformat wie MSI Afterburner ("Benchmark.hml"):
    /// eine Nachkommastelle, Punkt als Dezimaltrennzeichen.
    /// </summary>
    public static string Block(MeasurementResult r)
    {
        var st = FrameStatistics.Compute(r.Frames.Select(x => x.Ms).ToArray());
        if (st == null) return "";
        var ci = CultureInfo.InvariantCulture;
        string F(double? v) => (v ?? 0).ToString("0.0", ci).PadLeft(6);
        string exe = string.IsNullOrEmpty(r.ProcessName) ? "unbekannt.exe" : r.ProcessName;
        DateTime end = r.Start.AddSeconds(r.DurationS);
        const string pad = "                     ";
        var sb = new StringBuilder();
        sb.Append(end.ToString("dd-MM-yyyy, HH:mm:ss", ci)).Append(' ').Append(exe)
          .Append(" benchmark completed, ").Append(st.Frames.ToString(ci))
          .Append(" frames rendered in ").Append((st.TotalMs / 1000.0).ToString("0.000", ci)).Append(" s\r\n");
        sb.Append(pad).Append("Average framerate  : ").Append(F(st.AvgFps)).Append(" FPS\r\n");
        sb.Append(pad).Append("Minimum framerate  : ").Append(F(st.MinFps ?? st.MinFrameFps)).Append(" FPS\r\n");
        sb.Append(pad).Append("Maximum framerate  : ").Append(F(st.MaxFps ?? st.MaxFrameFps)).Append(" FPS\r\n");
        sb.Append(pad).Append("1% low framerate   : ").Append(F(st.Low1Fps)).Append(" FPS\r\n");
        sb.Append(pad).Append("0.1% low framerate : ").Append(F(st.Low01Fps)).Append(" FPS\r\n");

        // Zusatzzeilen von Frame Loadout (gibt es bei Afterburner nicht). Wer den Text einliest, kann sie nutzen,
        // wenn vorhanden; alte Afterburner-Texte ohne diese Zeilen funktionieren weiter.
        var gpu = r.File?.Gpu;
        if (gpu?.PowerAvgW is > 0)
        {
            sb.Append(pad).Append("GPU power average  : ").Append(F(gpu.PowerAvgW)).Append(" W\r\n");
            if (gpu.PowerMaxW is > 0)
                sb.Append(pad).Append("GPU power maximum  : ").Append(F(gpu.PowerMaxW)).Append(" W\r\n");
            sb.Append(pad).Append("FPS per watt       : ")
              .Append((st.AvgFps / gpu.PowerAvgW.Value).ToString("0.000", ci).PadLeft(6)).Append("\r\n");
        }
        if (gpu?.VoltAvgMv is > 0)
        {
            sb.Append(pad).Append("GPU voltage average: ").Append(F(gpu.VoltAvgMv)).Append(" mV\r\n");
            if (gpu.VoltMaxMv is > 0)
                sb.Append(pad).Append("GPU voltage maximum: ").Append(F(gpu.VoltMaxMv)).Append(" mV\r\n");
        }
        return sb.ToString();
    }
}
