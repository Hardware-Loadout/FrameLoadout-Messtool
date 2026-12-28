using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FrameLoadout.Frames;
using FrameLoadout.Sensors;
using static FrameLoadout.Lang;

namespace FrameLoadout.Measurement;

/// <summary>Rechnet aus Bildern und Sensorwerten die Zusammenfassung einer Messung.</summary>
internal static class MeasurementSummary
{
    public static MeasurementFile Build(MeasurementResult r, HardwareInfo hw, AppSettings settings)
    {
        var f = new MeasurementFile
        {
            ProgramVersion = AppInfo.Version,
            Date = r.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            StartTime = r.Start.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            StartIso = new DateTimeOffset(r.Start).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
            DurationS = Round(r.DurationS, 3) ?? 0,
            Hardware = new HardwareJson
            {
                Gpu = hw.GpuName,
                GpuVendor = hw.GpuVendor,
                GpuDriver = hw.GpuDriver,
                VramTotalMb = Round(hw.VramTotalMb, 0),
                GpuBoardPartner = hw.GpuBoardPartner,
                GpuPciId = hw.GpuPciId,
                GpuSubsystemId = hw.GpuSubsystemId,
                GpuBoardName = hw.GpuBoardName,
                Cpu = hw.CpuName,
                RamTotalMb = Round(hw.RamTotalMb, 0),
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
            Avg = Round(st?.AvgFps),
            Min = Round(st?.MinFps),
            Max = Round(st?.MaxFps),
            Low1 = Round(st?.Low1Fps),
            Low01 = Round(st?.Low01Fps),
            Low1FrameAvg = Round(st?.Low1FrameAvgFps),
            Low01FrameAvg = Round(st?.Low01FrameAvgFps),
            P1 = Round(st?.P1Fps),
            P01 = Round(st?.P01Fps),
            MinFrame = Round(st?.MinFrameFps),
            MaxFrame = Round(st?.MaxFrameFps),
        };
        f.Fps.RenderedAvailable = false;
        f.Fps.Rendered = null;
        f.Frametime = new FrametimeJson
        {
            AvgMs = Round(st?.AvgMs, 3),
            P99Ms = Round(st?.P99Ms, 3),
            P999Ms = Round(st?.P999Ms, 3),
            MaxMs = Round(st?.MaxMs, 3),
        };

        var s = r.Sensors;
        f.Gpu = new GpuJson
        {
            PowerAvgW = Round(Avg(s, x => x.GpuPowerW)),
            PowerMaxW = Round(Max(s, x => x.GpuPowerW)),
            TempAvgC = Round(Avg(s, x => x.GpuTempC)),
            TempMaxC = Round(Max(s, x => x.GpuTempC)),
            CoreClockAvgMhz = Round(Avg(s, x => x.GpuCoreMhz), 0),
            MemClockAvgMhz = Round(Avg(s, x => x.GpuMemMhz), 0),
            LoadAvgPct = Round(Avg(s, x => x.GpuLoadPct)),
            VramMaxMb = Round(Max(s, x => x.VramUsedMb), 0),
            FanAvgPct = Round(Avg(s, x => x.FanPct)),
            FanAvgRpm = Round(Avg(s, x => x.FanRpm), 0),
            VoltAvgMv = Round(Avg(s, x => x.GpuVoltMv), 1),
            VoltMaxMv = Round(Max(s, x => x.GpuVoltMv), 1),
        };
        f.Cpu = new CpuJson
        {
            TempAvgC = Round(Avg(s, x => x.CpuTempC)),
            TempMaxC = Round(Max(s, x => x.CpuTempC)),
            PowerAvgW = Round(Avg(s, x => x.CpuPowerW)),
            LoadAvgPct = Round(Avg(s, x => x.CpuLoadPct)),
        };
        f.System = new SystemJson { RamMaxMb = Round(Max(s, x => x.RamUsedMb), 0) };
        f.Sensors = new SensorMetaJson { IntervalMs = settings.AbfrageIntervallMs, Samples = s.Count };
        if (st != null && f.Gpu.PowerAvgW is > 0)
            f.FpsPerWatt = Round(st.AvgFps / f.Gpu.PowerAvgW.Value, 3);

        var warn = new List<string>();
        if (r.Frames.Count == 0) warn.Add(T("Keine Bilder erfasst. Lief ein Spiel im Vordergrund?", "No frames recorded. Was a game in the foreground?"));
        else if (r.Frames.Count < 100) warn.Add(T("Sehr wenige Bilder erfasst – Messung eventuell zu kurz.", "Very few frames recorded. The measurement may have been too short."));
        if (s.Count == 0) warn.Add(T("Keine Sensorwerte erfasst.", "No sensor values recorded."));
        if (CountCheck.Warning(r.Check) is { } countWarn) warn.Add(countWarn);
        if (LongFrameWarning(st?.MaxMs) is { } longWarn) warn.Add(longWarn);
        if (r.IdleSeconds > 0)
        {
            string sec = r.IdleSeconds.ToString("0.0", Culture);
            warn.Add(T($"In {sec} s der Messung kamen keine Bilder vom Spiel (zu früh gestartet oder zu spät gestoppt). Watt, Takt und Temperatur zählen nur aus der Zeit mit Spiel.",
                $"No frames came from the game for {sec} s of the measurement (started too early or stopped too late). Power, clocks and temperature only count while the game was running."));
        }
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

    internal static double? Round(double? v, int digits = 2) =>
        v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) ? Math.Round(v.Value, digits) : null;
}
