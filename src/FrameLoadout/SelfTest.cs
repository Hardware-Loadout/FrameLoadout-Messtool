using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using FrameLoadout.Frames;
using FrameLoadout.Native;
using FrameLoadout.Sensors;

namespace FrameLoadout;

/// <summary>
/// Prüfmodus ohne Oberfläche: "FrameLoadout.exe --selbsttest [Sekunden]".
/// Schreibt selbsttest.txt neben die .exe (welche Programme Bilder ausgeben, Sensorwerte).
/// </summary>
internal static class SelfTest
{
    public static async Task Run(string[] args)
    {
        try
        {
            await RunCore(args);
        }
        catch (Exception ex)
        {
            Log.Error("Selbsttest", ex);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    /// <summary>Dauer in Sekunden aus "--selbsttest [Sekunden]" lesen (Standard 8, erlaubt 2 bis 120).</summary>
    private static int ReadSeconds(string[] args)
    {
        int i = Array.IndexOf(args, "--selbsttest");
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int s) ? Math.Clamp(s, 2, 120) : 8;
    }

    private static async Task RunCore(string[] args)
    {
        int seconds = ReadSeconds(args);

        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine($"Frame Loadout Selbsttest {AppInfo.Version}, {DateTime.Now:yyyy-MM-dd HH:mm:ss}, Dauer {seconds} s");

        var tracker = new PresentTracker();
        using var capture = new FrameCapture(tracker, "FrameLoadout-Selbsttest");
        bool ok = capture.Start();
        sb.AppendLine(ok ? $"FPS-Messung (ETW): läuft, ms-Puffer={capture.MillisecondFlush}" : "FPS-Messung (ETW): FEHLER " + capture.Error);

        using var hub = new SensorHub(500);
        sb.AppendLine($"GPU: {hub.Info.GpuName} | Hersteller: {hub.Info.GpuVendor} | Treiber: {hub.Info.GpuDriver} | VRAM: {hub.Info.VramTotalMb:0} MB");
        sb.AppendLine($"Karte: {hub.Info.GpuBoardPartner ?? "unbekannt"} | Chip {hub.Info.GpuPciId ?? "–"} | Modell {hub.Info.GpuSubsystemId ?? "–"}");
        sb.AppendLine($"CPU: {hub.Info.CpuName} | RAM: {hub.Info.RamTotalMb:0} MB");

        var measure = new Measurement.MeasurementController(tracker, hub);
        var testSettings = new AppSettings { Messordner = Path.Combine(AppContext.BaseDirectory, "Messungen-Selbsttest") };

        for (int sec = 1; sec <= seconds; sec++)
        {
            await Task.Delay(1000);
            if (sec == 2) measure.Start();
            int fg = Win32.GetForegroundProcessId();
            var snap = tracker.Snapshot().Where(x => x.FramesLastSecond > 0).OrderByDescending(x => x.FramesLastSecond).Take(10).ToList();
            // Im Test: liefert der Vordergrund keine Bilder, das Programm mit den meisten Bildern nehmen.
            int pick = snap.Any(x => x.Pid == fg) || snap.Count == 0 ? fg : snap[0].Pid;
            // "--ziel ACShadows": dieses Programm messen, auch wenn es nicht im Vordergrund ist
            int zi = Array.IndexOf(args, "--ziel");
            // (oder die Prozessnummer, wenn das Programm mehrmals läuft)
            if (zi >= 0 && zi + 1 < args.Length)
            {
                if (int.TryParse(args[zi + 1], out int zielPid)) pick = zielPid;
                else if (System.Diagnostics.Process.GetProcessesByName(args[zi + 1]).FirstOrDefault() is { } zp) pick = zp.Id;
            }
            measure.NoteProcess(pick);
            tracker.Update(pick, true);
            sb.AppendLine($"--- Sekunde {sec}: Ereignisse gesamt {tracker.EventsTotal}, Vordergrund PID {fg} ({Win32.GetProcessImageName(fg)}), Ziel PID {tracker.TargetPid}");
            foreach (var x in snap)
                sb.AppendLine(string.Format(ci, "   PID {0,6} {1,-28} {2,-30} Bilder/s {3,5}  letztes vor {4,7:0.0} ms",
                    x.Pid, Win32.GetProcessImageName(x.Pid) ?? "?", FrameSourceNames.Of(x.Source), x.FramesLastSecond, x.AgeMs));
            var live = tracker.GetLive();
            if (live.HasData)
                sb.AppendLine(string.Format(ci, "   LIVE Ziel: {0:0.0} FPS, {1:0.00} ms, 1% {2:0.0}, 0.1% {3:0.0}, Quelle {4}, Gegenprobe {5}",
                    live.Fps, live.FrametimeMs, live.Low1Fps, live.Low01Fps, FrameSourceNames.Of(live.Source), CountCheck.Describe(live.Check)));
            var ss = hub.Latest;
            if (ss != null)
                sb.AppendLine(string.Format(ci, "   Sensoren: GPU {0} °C, {1} %, {2} W, Kern {3} MHz, {10} mV, Speicher {4} MHz, VRAM {5} MB, Lüfter {6} % / {7} U/min | CPU {8} %, {11} W | RAM {9} MB",
                    F(ss.GpuTempC), F(ss.GpuLoadPct), F(ss.GpuPowerW), F(ss.GpuCoreMhz), F(ss.GpuMemMhz), F(ss.VramUsedMb), F(ss.FanPct), F(ss.FanRpm), F(ss.CpuLoadPct), F(ss.RamUsedMb), F(ss.GpuVoltMv), F(ss.CpuPowerW)));
        }

        var result = await measure.StopAsync(hub.Info, testSettings);
        sb.AppendLine(result == null
            ? "Testmessung: FEHLER (kein Ergebnis)"
            : $"Testmessung: {result.Frames.Count} Bilder, {result.Sensors.Count} Sensorabfragen, Prozess {result.ProcessName}, Gegenprobe {CountCheck.Describe(result.Check)} -> {Path.GetFileName(result.JsonPath)}");

        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "selbsttest.txt"), Log.HideUserFolder(sb.ToString()), Encoding.UTF8);
    }

    /// <summary>Testfenster mit Dauer-Animation ("--lastfenster [Sekunden]"), damit ohne Spiel Bilder entstehen.</summary>
    public static void LoadWindow(string[] args)
    {
        int seconds = 10;
        int i = Array.IndexOf(args, "--lastfenster");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int s)) seconds = Math.Clamp(s, 2, 600);

        var box = new System.Windows.Shapes.Rectangle { Width = 80, Height = 80, Fill = System.Windows.Media.Brushes.White };
        var canvas = new System.Windows.Controls.Canvas { Background = System.Windows.Media.Brushes.DarkSlateBlue };
        canvas.Children.Add(box);
        var w = new Window { Title = "Frame Loadout Lasttest", Width = 640, Height = 360, Content = canvas, Left = 200, Top = 200 };
        var sw = Stopwatch.StartNew();
        System.Windows.Media.CompositionTarget.Rendering += (_, _) =>
        {
            double t = sw.Elapsed.TotalSeconds;
            System.Windows.Controls.Canvas.SetLeft(box, (t * 300) % 560);
            System.Windows.Controls.Canvas.SetTop(box, 140);
            canvas.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(t * 40 % 255), 40, 90));
            if (t > seconds) Application.Current.Shutdown();
        };
        w.Show();
        w.Activate();
    }

    /// <summary>"--auswerten datei_frames.csv": Kennzahlen aus einer vorhandenen CSV neu berechnen (auswertung.txt).</summary>
    public static void Evaluate(string[] args)
    {
        int i = Array.IndexOf(args, "--auswerten");
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        for (int a = i + 1; a < args.Length; a++)
        {
            var ms = new System.Collections.Generic.List<double>();
            var watt = new System.Collections.Generic.List<double>();
            var volt = new System.Collections.Generic.List<double>();
            foreach (string line in File.ReadLines(args[a]))
            {
                if (line.StartsWith("F,")) ms.Add(double.Parse(line.Split(',')[2], ci));
                else if (line.StartsWith("S,"))
                {
                    string[] c = line.Split(',');
                    if (c[6].Length > 0) watt.Add(double.Parse(c[6], ci));                       // gpu_watt
                    if (c.Length > 16 && c[16].Length > 0) volt.Add(double.Parse(c[16], ci));   // gpu_spannung_mv (ab 0.6.1)
                }
            }
            var s = FrameStatistics.Compute(ms);
            sb.AppendLine(Path.GetFileName(args[a]));
            if (s == null) { sb.AppendLine("  keine Bilder"); continue; }
            sb.AppendLine(string.Format(ci,
                "  Bilder {0}  Avg {1:0.00}  1%Low {2:0.00}  0,1%Low {3:0.00}  Min {4:0.00}  Max {5:0.00} | FrameAvg {6:0.00}/{7:0.00}  P {8:0.00}/{9:0.00}  Einzelbild {10:0.00}/{11:0.00}",
                s.Frames, s.AvgFps, s.Low1Fps, s.Low01Fps, s.MinFps, s.MaxFps, s.Low1FrameAvgFps, s.Low01FrameAvgFps, s.P1Fps, s.P01Fps, s.MinFrameFps, s.MaxFrameFps));
            var r = new FrameLoadout.Measurement.MeasurementResult
            {
                Start = File.GetLastWriteTime(args[a]),
                ProcessName = "Test.exe",
                Frames = ms.ConvertAll(x => new FrameLoadout.Frames.FrameSample(0, x)),
            };
            if (watt.Count > 0)
            {
                r.File.Gpu.PowerAvgW = Math.Round(watt.Average(), 2);
                r.File.Gpu.PowerMaxW = Math.Round(watt.Max(), 2);
            }
            if (volt.Count > 0)
            {
                r.File.Gpu.VoltAvgMv = Math.Round(volt.Average(), 1);
                r.File.Gpu.VoltMaxMv = Math.Round(volt.Max(), 1);
            }
            sb.Append(FrameLoadout.Measurement.MeasurementController.AfterburnerBlock(r));
        }
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "auswertung.txt"), sb.ToString(), Encoding.UTF8);
    }

    private static string F(double? v) => v.HasValue ? v.Value.ToString("0.#", CultureInfo.InvariantCulture) : "n.v.";

    /// <summary>Overlay mit Beispielwerten als Bild speichern (overlay-vorschau.png) – zur Kontrolle des Designs.</summary>
    public static void RenderPreview()
    {
        UI.OverlayWindow.RenderPreview(Path.Combine(AppContext.BaseDirectory, "overlay-vorschau.png"));
    }
}
