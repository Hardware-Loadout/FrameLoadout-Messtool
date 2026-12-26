using System;
using System.IO;
using System.Linq;
using System.Text;
using FrameLoadout.Frames;
using static FrameLoadout.Lang;

namespace FrameLoadout.Measurement;

/// <summary>Gut lesbare Textdatei zu einer Messung.</summary>
internal static class TextReport
{
    /// <summary>
    /// Gut lesbare Textdatei mit allen Werten der Messung (zum schnellen Nachschauen).
    /// Unten steht zusätzlich der Block im Afterburner-Format.
    /// </summary>
    public static void Write(MeasurementResult r)
    {
        if (string.IsNullOrEmpty(r.TxtPath)) return;
        try
        {
            var cul = Culture;
            string avg = T(" im Schnitt", " average");
            string peak = T("Spitze ", "peak ");
            var f = r.File;
            var d = f.Fps.Displayed;
            var sb = new StringBuilder();
            string N(double? v, string fmt, string unit = "") => v.HasValue ? v.Value.ToString(fmt, cul) + unit : T("n. v.", "n/a");
            void Line(string name, string value) => sb.Append("  ").Append(name.PadRight(17)).AppendLine(value);
            void Head(string text)
            {
                sb.AppendLine();
                sb.AppendLine(text);
                sb.AppendLine(new string('-', text.Length));
            }

            string title = T("FRAME LOADOUT – MESSUNG", "FRAME LOADOUT – MEASUREMENT");
            sb.AppendLine(title);
            sb.AppendLine(new string('=', title.Length));
            Line(T("Datum", "Date"), r.Start.ToString(T("dd.MM.yyyy, HH:mm:ss", "d MMM yyyy, HH:mm:ss"), cul) + T(" Uhr", ""));
            Line(T("Dauer", "Duration"), f.DurationS.ToString("0.0", cul) + " s  (" + d.Frames + T(" Bilder)", " frames)"));
            Line(T("Spiel", "Game"), string.IsNullOrEmpty(f.Process.Name) ? T("nicht erkannt", "not detected") : f.Process.Name);
            Line(T("Grafikkarte", "Graphics card"), (!string.IsNullOrEmpty(f.Hardware.GpuBoardName) ? f.Hardware.GpuBoardName
                    : Choice(f.Hardware.Gpu) + (string.IsNullOrEmpty(f.Hardware.GpuBoardPartner) ? "" : T(" von ", " by ") + f.Hardware.GpuBoardPartner))
                + (string.IsNullOrEmpty(f.Hardware.GpuDriver) ? "" : T("  (Treiber ", "  (driver ") + f.Hardware.GpuDriver + ")"));
            Line(T("Prozessor", "Processor"), Choice(f.Hardware.Cpu));

            if (f.UserInfo is { } u)
            {
                Head(T("Deine Angaben", "Your details"));
                if (u.Game != null) Line(T("Spiel", "Game"), u.Game);
                if (u.Resolution != null) Line(T("Auflösung", "Resolution"), u.Resolution);
                if (u.Preset != null) Line(T("Grafik-Preset", "Graphics preset"), u.Preset);
                if (u.Upscaling != null) Line("Upscaling", u.Upscaling);
                if (u.FrameGeneration != null)
                    Line("Frame Generation", u.FrameGeneration + (u.FrameGenerationTool != null ? "  (" + u.FrameGenerationTool + ")" : ""));
                if (u.State != null) Line(T("Zustand", "Card state"), u.State);
                if (u.Note != null) Line(T("Notiz", "Note"), u.Note);
            }

            // Aus den ungerundeten Werten, damit hier dasselbe steht wie unten im Afterburner-Block.
            var st = r.Frames.Count > 0 ? FrameStatistics.Compute(r.Frames.Select(x => x.Ms).ToArray()) : null;
            Head(T("FPS (gerechnet wie MSI Afterburner)", "FPS (calculated like MSI Afterburner)"));
            Line("Average", N(st?.AvgFps ?? d.Avg, "0.0"));
            Line("Minimum", N(st != null ? st.MinFps ?? st.MinFrameFps : d.Min, "0.0"));
            Line("Maximum", N(st != null ? st.MaxFps ?? st.MaxFrameFps : d.Max, "0.0"));
            Line(T("1 % Low", "1% low"), N(st?.Low1Fps ?? d.Low1, "0.0"));
            Line(T("0,1 % Low", "0.1% low"), N(st?.Low01Fps ?? d.Low01, "0.0"));
            Line("Frametime", N(f.Frametime.AvgMs, "0.00", " ms" + avg) + T("   (längstes Bild ", "   (longest frame ") + N(f.Frametime.MaxMs, "0.0", " ms") + ")");
            if (r.Check.Counted > 0 || r.Check.Kernel > 0) Line(T("Gegenprobe", "Cross-check"), CountCheck.Describe(r.Check));

            Head(T("Grafikkarte", "Graphics card"));
            Line(T("Watt", "Power"), N(f.Gpu.PowerAvgW, "0.0", " W" + avg) + "   (" + peak + N(f.Gpu.PowerMaxW, "0.0", " W") + ")");
            Line(T("FPS pro Watt", "FPS per watt"), N(f.FpsPerWatt, "0.000"));
            Line(T("Temperatur", "Temperature"), N(f.Gpu.TempAvgC, "0.0", " °C" + avg) + "   (" + peak + N(f.Gpu.TempMaxC, "0", " °C") + ")");
            Line(T("Auslastung", "Load"), N(f.Gpu.LoadAvgPct, "0.0", Pct));
            Line(T("GPU-Takt", "GPU clock"), N(f.Gpu.CoreClockAvgMhz, "0", " MHz"));
            Line(T("Spannung", "Voltage"), N(f.Gpu.VoltAvgMv, "0", " mV" + avg) + "   (" + peak + N(f.Gpu.VoltMaxMv, "0", " mV") + ")");
            Line(T("VRAM-Takt", "VRAM clock"), N(f.Gpu.MemClockAvgMhz, "0", " MHz"));
            Line("VRAM", N(f.Gpu.VramMaxMb, "0", T(" MB Spitze", " MB peak")) + (f.Hardware.VramTotalMb.HasValue ? T("   (von ", "   (of ") + N(f.Hardware.VramTotalMb, "0", " MB") + ")" : ""));
            Line(T("Lüfter", "Fan"), N(f.Gpu.FanAvgPct, "0", Pct) + "   /   " + N(f.Gpu.FanAvgRpm, "0", T(" U/min", " rpm")));

            Head("System");
            Line(T("CPU-Auslastung", "CPU load"), N(f.Cpu.LoadAvgPct, "0.0", Pct));
            Line(T("CPU-Temperatur", "CPU temperature"), N(f.Cpu.TempAvgC, "0.0", " °C"));
            Line(T("CPU-Watt", "CPU power"), N(f.Cpu.PowerAvgW, "0.0", " W"));
            Line("RAM", N(f.System.RamMaxMb, "0", T(" MB Spitze", " MB peak")));

            if (f.Warnings.Length > 0)
            {
                Head(T("Hinweise", "Notes"));
                foreach (string w in f.Warnings) sb.Append("  ").AppendLine(w);
            }

            if (r.AfterburnerText.Length > 0)
            {
                Head(T("Im Textformat von MSI Afterburner (zum Kopieren und Vergleichen)", "In the text format of MSI Afterburner (to copy and compare)"));
                sb.Append(r.AfterburnerText);
            }

            Head(T("Dateien", "Files"));
            Line(T("Zusammenfassung", "Summary"), Path.GetFileName(r.JsonPath));
            Line(T("Rohdaten", "Raw data"), Path.GetFileName(r.CsvPath));
            Line(T("Programm", "Program"), "Frame Loadout " + f.ProgramVersion);

            File.WriteAllText(r.TxtPath, sb.ToString(), new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            Log.Info("Textdatei konnte nicht geschrieben werden: " + ex.Message);
        }
    }
}
