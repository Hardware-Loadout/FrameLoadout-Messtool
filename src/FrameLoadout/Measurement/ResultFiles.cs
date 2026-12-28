using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FrameLoadout.Frames;
using FrameLoadout.Sensors;

namespace FrameLoadout.Measurement;

/// <summary>Schreibt die Dateien einer Messung: JSON, CSV, Textdatei und Benchmark.hml.</summary>
internal static class ResultFiles
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string SafeName(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
        s = s.Replace(' ', '-');
        while (s.Contains("--")) s = s.Replace("--", "-");
        return s.Trim('-');
    }

    public static void Write(MeasurementResult r, AppSettings settings) =>
        Write(r, settings.MeasurementFolderFull, AppSettings.FallbackFolder);

    /// <summary>Speichert im Messordner. Geht das nicht, im Ersatzordner – die Messung soll nicht verloren gehen.</summary>
    internal static void Write(MeasurementResult r, string folder, string fallback)
    {
        try
        {
            WriteTo(folder, r);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Error("Im Messordner speichern nicht möglich, nutze " + fallback, ex);
            foreach (string half in new[] { r.JsonPath, r.CsvPath, r.TxtPath }) TryDelete(half);
            // Ohne vollen Pfad: Er enthält den Windows-Benutzernamen, und Ergebnisse werden oft geteilt.
            r.File.Warnings = [.. r.File.Warnings, Lang.T(
                @"Im Messordner ließ sich nicht speichern. Die Messung liegt in Dokumente\Frame Loadout\Messungen.",
                @"Saving to the results folder failed. The measurement is in Documents\Frame Loadout\Messungen.")];
            WriteTo(fallback, r);
        }
    }

    /// <summary>
    /// Ordner für den Knopf „Ordner“: der, in dem Messungen landen. Das ist der Ersatzordner, sobald sich im
    /// Messordner nicht speichern lässt – auch wenn es ihn gibt, er aber schreibgeschützt ist.
    /// </summary>
    internal static string FolderToOpen(string folder, string fallback) =>
        CanSaveIn(folder) || !Directory.Exists(fallback) ? folder : fallback;

    /// <summary>Probiert es mit einer leeren Datei aus, die Windows beim Schließen gleich wieder löscht.</summary>
    private static bool CanSaveIn(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            using var probe = new FileStream(Path.Combine(folder, Path.GetRandomFileName()), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Info("Im Messordner lässt sich nicht speichern: " + ex.Message);
            return false;
        }
    }

    /// <summary>Reste eines abgebrochenen Speicherns entfernen, damit die Messung nicht doppelt in der Liste steht.</summary>
    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Info("Unvollständige Datei bleibt liegen: " + ex.Message);
        }
    }

    private static void WriteTo(string folder, MeasurementResult r)
    {
        Directory.CreateDirectory(folder);
        string game = string.IsNullOrEmpty(r.ProcessName) ? "unbekannt" : Path.GetFileNameWithoutExtension(r.ProcessName);
        string baseName = $"{r.Start:yyyy-MM-dd_HH-mm-ss}_{SafeName(HardwareInfo.ShortGpuName(r.File.Hardware.Gpu))}_{SafeName(game)}";
        r.JsonPath = Path.Combine(folder, baseName + ".json");
        r.CsvPath = Path.Combine(folder, baseName + "_frames.csv");
        r.File.CsvFile = Path.GetFileName(r.CsvPath);
        WriteCsv(r);
        WriteJson(r);

        // Zusätzlich wie Afterburner: Textblock an "Benchmark.hml" anhängen.
        r.AfterburnerText = AfterburnerText.Block(r);
        r.TxtPath = Path.Combine(folder, baseName + ".txt");
        TextReport.Write(r);
        if (r.AfterburnerText.Length > 0)
        {
            try
            {
                File.AppendAllText(Path.Combine(folder, "Benchmark.hml"), r.AfterburnerText, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log.Info("Benchmark.hml konnte nicht geschrieben werden: " + ex.Message);
            }
        }
    }

    public static void WriteJson(MeasurementResult r)
    {
        File.WriteAllText(r.JsonPath, JsonSerializer.Serialize(r.File, JsonOptions), new UTF8Encoding(false));
    }

    /// <summary>
    /// Textdatei für eine schon vorhandene Messung nachträglich anlegen ("--textdatei pfad\messung.json").
    /// Die FPS-Werte werden dabei aus den Rohdaten (CSV) mit der aktuellen Rechenweise neu berechnet.
    /// Die JSON-Datei selbst bleibt unverändert.
    /// </summary>
    public static string? RewriteText(string jsonPath)
    {
        var file = JsonSerializer.Deserialize<MeasurementFile>(File.ReadAllText(jsonPath), JsonOptions);
        if (file == null) return null;
        string folder = Path.GetDirectoryName(Path.GetFullPath(jsonPath)) ?? "";
        var r = new MeasurementResult
        {
            File = file,
            Start = DateTimeOffset.Parse(file.StartIso, CultureInfo.InvariantCulture).LocalDateTime,
            DurationS = file.DurationS,
            ProcessName = file.Process.Name,
            JsonPath = jsonPath,
            CsvPath = Path.Combine(folder, Path.GetFileName(file.CsvFile)), // nur Dateien aus diesem Ordner
            TxtPath = Path.ChangeExtension(jsonPath, ".txt"),
        };
        if (File.Exists(r.CsvPath))
        {
            foreach (string line in File.ReadLines(r.CsvPath))
                if (line.StartsWith("F,", StringComparison.Ordinal))
                    r.Frames.Add(new FrameSample(0, double.Parse(line.Split(',')[2], CultureInfo.InvariantCulture)));
            var st = FrameStatistics.Compute(r.Frames.Select(x => x.Ms).ToArray());
            if (st != null)
            {
                var d = file.Fps.Displayed;
                d.Avg = MeasurementSummary.Round(st.AvgFps);
                d.Min = MeasurementSummary.Round(st.MinFps);
                d.Max = MeasurementSummary.Round(st.MaxFps);
                d.Low1 = MeasurementSummary.Round(st.Low1Fps);
                d.Low01 = MeasurementSummary.Round(st.Low01Fps);
            }
            r.AfterburnerText = AfterburnerText.Block(r);
        }
        TextReport.Write(r);
        return r.TxtPath;
    }

    private static void WriteCsv(MeasurementResult r)
    {
        var ci = CultureInfo.InvariantCulture;
        double freq = Stopwatch.Frequency;
        using var w = new StreamWriter(r.CsvPath, false, new UTF8Encoding(false));
        w.WriteLine("typ,zeit_s,frametime_ms,quelle,gpu_temp_c,gpu_last_pct,gpu_watt,gpu_takt_mhz,speicher_takt_mhz,vram_mb,luefter_pct,luefter_upm,cpu_temp_c,cpu_last_pct,cpu_watt,ram_mb,gpu_spannung_mv");
        string src = FrameSourceNames.Of(r.Source);

        static string V(double? v, string fmt) => v.HasValue ? v.Value.ToString(fmt, CultureInfo.InvariantCulture) : "";

        int fi = 0, si = 0;
        var frames = r.Frames;
        var sens = r.Sensors;
        while (fi < frames.Count || si < sens.Count)
        {
            bool takeFrame = si >= sens.Count || (fi < frames.Count && frames[fi].Ts <= sens[si].Ts);
            if (takeFrame)
            {
                var f = frames[fi++];
                double t = (f.Ts - r.StartTs) / freq;
                w.Write("F,");
                w.Write(t.ToString("0.000000", ci));
                w.Write(',');
                w.Write(f.Ms.ToString("0.0000", ci));
                w.Write(',');
                w.Write(src);
                w.WriteLine(",,,,,,,,,,,,,");
            }
            else
            {
                var s = sens[si++];
                double t = (s.Ts - r.StartTs) / freq;
                w.WriteLine(string.Join(",",
                    "S", t.ToString("0.000000", ci), "", "",
                    V(s.GpuTempC, "0.#"), V(s.GpuLoadPct, "0.#"), V(s.GpuPowerW, "0.###"), V(s.GpuCoreMhz, "0"),
                    V(s.GpuMemMhz, "0"), V(s.VramUsedMb, "0"), V(s.FanPct, "0.#"), V(s.FanRpm, "0"),
                    V(s.CpuTempC, "0.#"), V(s.CpuLoadPct, "0.#"), V(s.CpuPowerW, "0.###"), V(s.RamUsedMb, "0"),
                    V(s.GpuVoltMv, "0.##")));
            }
        }
    }
}
