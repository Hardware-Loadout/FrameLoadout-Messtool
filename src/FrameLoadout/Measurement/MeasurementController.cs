using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using FrameLoadout.Frames;
using FrameLoadout.Native;
using FrameLoadout.Sensors;
using static FrameLoadout.Lang;

namespace FrameLoadout.Measurement;

/// <summary>Ergebnis einer Messung (Rohdaten + Zusammenfassung).</summary>
internal sealed class MeasurementResult
{
    public DateTime Start;
    public long StartTs;
    public long EndTs;
    public double DurationS;
    public int Pid;
    public string ProcessName = "";
    public string? ProductName;
    public string? WindowTitle;
    public FrameSource Source;
    public List<FrameSample> Frames = new();
    public List<SensorSample> Sensors = new();
    public MeasurementFile File = new();
    public string JsonPath = "";
    public string CsvPath = "";
    public string TxtPath = "";
    /// <summary>Ergebnis im Afterburner-Textformat (zum Kopieren).</summary>
    public string AfterburnerText = "";
    /// <summary>Gegenprobe der Bildzählung beim Grafiktreiber (nur bei einer neuen Messung, nicht bei --textdatei).</summary>
    public CountCheckResult Check = CountCheckResult.None;
}

/// <summary>Startet/stoppt Messungen und schreibt die Dateien.</summary>
internal sealed class MeasurementController
{
    private readonly PresentTracker _tracker;
    private readonly SensorHub _sensors;
    private readonly List<SensorSample> _trace = new();
    private DateTime _start;
    private long _startClock; // Stoppuhr-Stand beim Start (für die Laufzeit-Anzeige, unabhängig von der Windows-Uhrzeit)

    public bool IsRunning { get; private set; }
    public bool IsStopping { get; private set; }
    public DateTime StartedAt => _start;
    public TimeSpan Elapsed => IsRunning ? Stopwatch.GetElapsedTime(_startClock) : TimeSpan.Zero;

    public MeasurementController(PresentTracker tracker, SensorHub sensors)
    {
        _tracker = tracker;
        _sensors = sensors;
    }

    public void Start()
    {
        if (IsRunning || IsStopping) return;
        lock (_trace) _trace.Clear();
        _sensors.Sampled += OnSample;
        _start = DateTime.Now;
        _startClock = Stopwatch.GetTimestamp();
        _early = null;
        _earlyPid = 0;
        _tracker.StartRecording();
        IsRunning = true;
        Log.Info("Messung gestartet");
    }

    private int _earlyPid;
    private Task<GameIdentity>? _early;

    /// <summary>Name, Produktname und Fenstertitel eines Spiels (alles, was gerade lesbar ist).</summary>
    internal readonly record struct GameIdentity(string? Name, string? Product, string? Title);

    private static GameIdentity ReadIdentity(int pid)
    {
        var (product, title) = GameHints.Read(pid);
        return new GameIdentity(Win32.GetProcessImageName(pid), product, title);
    }

    /// <summary>
    /// Während der Messung einmal merken, welches Spiel gemessen wird. Wird das Spiel vor dem Stoppen beendet,
    /// wäre der Name sonst nicht mehr lesbar.
    /// </summary>
    public void NoteProcess(int pid)
    {
        if (!IsRunning || pid <= 0 || _earlyPid == pid) return;
        _earlyPid = pid;
        _early = Task.Run(() => ReadIdentity(pid));
    }

    /// <summary>
    /// Aktuelle Angaben nehmen, solange dasselbe Spiel noch läuft; fehlt etwas oder ist das Spiel beendet
    /// (oder die Prozessnummer schon neu vergeben), gilt das, was während der Messung gemerkt wurde.
    /// </summary>
    internal static GameIdentity ChooseIdentity(GameIdentity now, GameIdentity early)
    {
        if (now.Name == null || (early.Name != null && !string.Equals(now.Name, early.Name, StringComparison.OrdinalIgnoreCase)))
            return early;
        return new GameIdentity(now.Name, now.Product ?? early.Product, now.Title ?? early.Title);
    }

    private void OnSample(SensorSample s)
    {
        lock (_trace) _trace.Add(s);
    }

    /// <summary>Stoppt die Messung. Wartet kurz, weil Windows die letzten Bilder leicht verzögert meldet.</summary>
    public async Task<MeasurementResult?> StopAsync(HardwareInfo hw, AppSettings settings)
    {
        if (!IsRunning) return null;
        IsRunning = false;
        IsStopping = true;
        try
        {
            _tracker.EndRecording();
            await Task.Delay(700);
            _sensors.Sampled -= OnSample;
            var rec = _tracker.TakeRecording();
            if (rec == null) return null;

            GameIdentity game = default;
            if (rec.Pid != 0)
            {
                var early = _early != null && _earlyPid == rec.Pid ? await _early : default;
                game = ChooseIdentity(ReadIdentity(rec.Pid), early);
            }

            var r = new MeasurementResult
            {
                Start = _start,
                StartTs = rec.StartTs,
                EndTs = rec.EndTs,
                DurationS = (rec.EndTs - rec.StartTs) / (double)Stopwatch.Frequency,
                Pid = rec.Pid,
                ProcessName = rec.Pid != 0 ? game.Name ?? $"PID {rec.Pid}" : "",
                ProductName = game.Product,
                WindowTitle = game.Title,
                Source = rec.Source,
                Frames = rec.Frames,
            };
            r.Check = CountCheck.Evaluate(rec.Source, rec.Frames.Count, rec.CountBySource);
            Log.Info($"Gegenprobe Grafiktreiber: {CountCheck.Describe(r.Check)} | Meldungen je Quelle {string.Join("/", rec.CountBySource)}");
            lock (_trace)
                r.Sensors = _trace.Where(x => x.Ts >= rec.StartTs && x.Ts <= rec.EndTs).ToList();

            r.File = BuildSummary(r, hw, settings);
            Write(r, settings);
            Log.Info($"Messung gespeichert: {Path.GetFileName(r.JsonPath)} ({r.Frames.Count} Bilder)");
            return r;
        }
        finally
        {
            IsStopping = false;
        }
    }

    private static MeasurementFile BuildSummary(MeasurementResult r, HardwareInfo hw, AppSettings settings)
    {
        var f = new MeasurementFile
        {
            ProgramVersion = AppInfo.Version,
            Date = r.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            StartTime = r.Start.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            StartIso = new DateTimeOffset(r.Start).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
            DurationS = R(r.DurationS, 3) ?? 0,
            Hardware = new HardwareJson
            {
                Gpu = hw.GpuName,
                GpuVendor = hw.GpuVendor,
                GpuDriver = hw.GpuDriver,
                VramTotalMb = R(hw.VramTotalMb, 0),
                GpuBoardPartner = hw.GpuBoardPartner,
                GpuPciId = hw.GpuPciId,
                GpuSubsystemId = hw.GpuSubsystemId,
                GpuBoardName = hw.GpuBoardName,
                Cpu = hw.CpuName,
                RamTotalMb = R(hw.RamTotalMb, 0),
            },
            Process = new ProcessJson
            {
                Name = r.ProcessName, ProductName = r.ProductName, WindowTitle = r.WindowTitle,
                Pid = r.Pid, FrameSource = FrameSourceNames.Of(r.Source),
            },
        };

        var st = FrameStatistics.Compute(r.Frames.Select(x => x.Ms).ToArray());
        f.Fps.Displayed = new FpsValuesJson
        {
            Frames = r.Frames.Count,
            Avg = R(st?.AvgFps),
            Min = R(st?.MinFps),
            Max = R(st?.MaxFps),
            Low1 = R(st?.Low1Fps),
            Low01 = R(st?.Low01Fps),
            Low1FrameAvg = R(st?.Low1FrameAvgFps),
            Low01FrameAvg = R(st?.Low01FrameAvgFps),
            P1 = R(st?.P1Fps),
            P01 = R(st?.P01Fps),
            MinFrame = R(st?.MinFrameFps),
            MaxFrame = R(st?.MaxFrameFps),
        };
        f.Fps.RenderedAvailable = false;
        f.Fps.Rendered = null;
        f.Frametime = new FrametimeJson
        {
            AvgMs = R(st?.AvgMs, 3),
            P99Ms = R(st?.P99Ms, 3),
            P999Ms = R(st?.P999Ms, 3),
            MaxMs = R(st?.MaxMs, 3),
        };

        var s = r.Sensors;
        f.Gpu = new GpuJson
        {
            PowerAvgW = R(Avg(s, x => x.GpuPowerW)),
            PowerMaxW = R(Max(s, x => x.GpuPowerW)),
            TempAvgC = R(Avg(s, x => x.GpuTempC)),
            TempMaxC = R(Max(s, x => x.GpuTempC)),
            CoreClockAvgMhz = R(Avg(s, x => x.GpuCoreMhz), 0),
            MemClockAvgMhz = R(Avg(s, x => x.GpuMemMhz), 0),
            LoadAvgPct = R(Avg(s, x => x.GpuLoadPct)),
            VramMaxMb = R(Max(s, x => x.VramUsedMb), 0),
            FanAvgPct = R(Avg(s, x => x.FanPct)),
            FanAvgRpm = R(Avg(s, x => x.FanRpm), 0),
            VoltAvgMv = R(Avg(s, x => x.GpuVoltMv), 1),
            VoltMaxMv = R(Max(s, x => x.GpuVoltMv), 1),
        };
        f.Cpu = new CpuJson
        {
            TempAvgC = R(Avg(s, x => x.CpuTempC)),
            TempMaxC = R(Max(s, x => x.CpuTempC)),
            PowerAvgW = R(Avg(s, x => x.CpuPowerW)),
            LoadAvgPct = R(Avg(s, x => x.CpuLoadPct)),
        };
        f.System = new SystemJson { RamMaxMb = R(Max(s, x => x.RamUsedMb), 0) };
        f.Sensors = new SensorMetaJson { IntervalMs = settings.AbfrageIntervallMs, Samples = s.Count };
        if (st != null && f.Gpu.PowerAvgW is > 0)
            f.FpsPerWatt = R(st.AvgFps / f.Gpu.PowerAvgW.Value, 3);

        var warn = new List<string>();
        if (r.Frames.Count == 0) warn.Add(T("Keine Bilder erfasst. Lief ein Spiel im Vordergrund?", "No frames recorded. Was a game in the foreground?"));
        else if (r.Frames.Count < 100) warn.Add(T("Sehr wenige Bilder erfasst – Messung eventuell zu kurz.", "Very few frames recorded. The measurement may have been too short."));
        if (s.Count == 0) warn.Add(T("Keine Sensorwerte erfasst.", "No sensor values recorded."));
        if (CountCheck.Warning(r.Check) is { } countWarn) warn.Add(countWarn);
        if (LongFrameWarning(st?.MaxMs) is { } longWarn) warn.Add(longWarn);
        f.Warnings = warn.ToArray();
        return f;
    }

    /// <summary>Ab dieser Länge ist ein einzelnes Bild kein Ruckler mehr, sondern ein Hänger oder Ladebildschirm.</summary>
    internal const double LongFrameMs = 1000;

    internal static string? LongFrameWarning(double? maxMs) =>
        maxMs is { } ms && ms >= LongFrameMs
            ? T($"Das Spiel stand einmal {(ms / 1000).ToString("0.0", Culture)} s still (Ladebildschirm, Hänger oder minimiert). " +
                "Das zieht Durchschnitt und Lows nach unten – für einen Vergleich besser neu messen.",
                $"The game stood still once for {(ms / 1000).ToString("0.0", Culture)} s (loading screen, hang or minimized). " +
                "This lowers the average and the lows. Measure again if you want to compare.")
            : null;

    private static double? Avg(List<SensorSample> s, Func<SensorSample, double?> sel)
    {
        double sum = 0;
        int n = 0;
        foreach (var x in s)
            if (sel(x) is { } v) { sum += v; n++; }
        return n > 0 ? sum / n : null;
    }

    private static double? Max(List<SensorSample> s, Func<SensorSample, double?> sel)
    {
        double? m = null;
        foreach (var x in s)
            if (sel(x) is { } v && (m == null || v > m)) m = v;
        return m;
    }

    private static double? R(double? v, int digits = 2) =>
        v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? Math.Round(v.Value, digits) : null;

    // ---------- Dateien ----------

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

    public static string ShortGpuName(string gpu)
    {
        string s = gpu;
        foreach (string p in new[] { "NVIDIA GeForce ", "NVIDIA ", "AMD Radeon ", "AMD ", "Intel(R) ", "Intel " })
            if (s.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { s = s[p.Length..]; break; }
        return s;
    }

    private static void Write(MeasurementResult r, AppSettings settings)
    {
        string folder = settings.MeasurementFolderFull;
        Directory.CreateDirectory(folder);
        string game = string.IsNullOrEmpty(r.ProcessName) ? "unbekannt" : Path.GetFileNameWithoutExtension(r.ProcessName);
        string baseName = $"{r.Start:yyyy-MM-dd_HH-mm-ss}_{SafeName(ShortGpuName(r.File.Hardware.Gpu))}_{SafeName(game)}";
        r.JsonPath = Path.Combine(folder, baseName + ".json");
        r.CsvPath = Path.Combine(folder, baseName + "_frames.csv");
        r.File.CsvFile = Path.GetFileName(r.CsvPath);
        WriteCsv(r);
        WriteJson(r);

        // Zusätzlich wie Afterburner: Textblock an "Benchmark.hml" anhängen.
        r.AfterburnerText = AfterburnerBlock(r);
        r.TxtPath = Path.Combine(folder, baseName + ".txt");
        WriteText(r);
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

    /// <summary>
    /// Ergebnis im exakt gleichen Textformat wie MSI Afterburner ("Benchmark.hml"):
    /// eine Nachkommastelle, Punkt als Dezimaltrennzeichen.
    /// </summary>
    public static string AfterburnerBlock(MeasurementResult r)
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

    public static void WriteJson(MeasurementResult r)
    {
        File.WriteAllText(r.JsonPath, JsonSerializer.Serialize(r.File, JsonOptions), new UTF8Encoding(false));
    }

    /// <summary>
    /// Gut lesbare Textdatei mit allen Werten der Messung (zum schnellen Nachschauen).
    /// Unten steht zusätzlich der Block im Afterburner-Format.
    /// </summary>
    public static void WriteText(MeasurementResult r)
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
                if (line.StartsWith("F,"))
                    r.Frames.Add(new FrameSample(0, double.Parse(line.Split(',')[2], CultureInfo.InvariantCulture)));
            var st = FrameStatistics.Compute(r.Frames.Select(x => x.Ms).ToArray());
            if (st != null)
            {
                var d = file.Fps.Displayed;
                d.Avg = R(st.AvgFps);
                d.Min = R(st.MinFps);
                d.Max = R(st.MaxFps);
                d.Low1 = R(st.Low1Fps);
                d.Low01 = R(st.Low01Fps);
            }
            r.AfterburnerText = AfterburnerBlock(r);
        }
        WriteText(r);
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
