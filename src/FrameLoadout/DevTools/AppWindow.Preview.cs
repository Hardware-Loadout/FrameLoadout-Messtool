using System;
using System.Collections.Generic;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using FrameLoadout.Sensors;

namespace FrameLoadout.UI;

public partial class AppWindow
{
    /// <summary>Hauptfenster mit Beispielwerten als PNG speichern (Aufruf "--fenstervorschau").</summary>
    internal static void RenderPreview(string path, bool measuring) => WindowPreview.Save(CreatePreview(measuring), path);

    private static AppWindow CreatePreview(bool measuring)
    {
        var w = new AppWindow(null) { Width = 1380, Height = 880 };
        var hw = new HardwareInfo
        {
            GpuName = "NVIDIA GeForce RTX 3070", GpuVendor = "NVIDIA", GpuBoardPartner = "MSI", GpuBoardName = "MSI GeForce RTX 3070 GAMING X TRIO",
            GpuDriver = "621.40", VramTotalMb = 8192, CpuName = "AMD Ryzen 7 5800X3D 8-Core Processor",
        };
        w.HardwareText.Text = HardwareLine(hw);
        w.GpuNameText.Text = hw.GpuDisplayName;
        w.RefreshStatus(measuring, false, "01:23", "Num *", null, false);
        var live = new LiveFrames
        {
            HasData = true, Fps = 76, FrametimeMs = 13.2, AvgFps = 75.7, Low1Fps = 58.2, Low01Fps = 49.6, LowsFromRecording = measuring,
        };
        var s = new SensorSample
        {
            GpuTempC = 66, GpuLoadPct = 98, GpuPowerW = 214.6, GpuCoreMhz = 1905, GpuMemMhz = 7001, GpuVoltMv = 1050,
            VramUsedMb = 6420, CpuLoadPct = 31, CpuPowerW = 78,
        };
        w.RefreshLive(live, s, hw, "Cyberpunk2077.exe");

        var rnd = new Random(5);
        const long freq = 10_000_000;
        long edge = 1000 * freq;
        const int n = 1400;
        var frames = new List<FrameSample>(n);
        for (int i = 0; i < n; i++)
        {
            double t = -18 + (i + 1) * 18.0 / n;
            frames.Add(new FrameSample(edge + (long)(t * freq), 12.4 + rnd.NextDouble() * 1.8 + (i % 260 == 0 ? 11 : 0)));
        }
        w.LiveGraph.SetFrames(frames, edge, 1);

        var now = new DateTime(2026, 11, 30, 22, 44, 0);
        w.FillList(new[]
        {
            new MeasurementEntry("a.json", now, "NVIDIA GeForce RTX 3070", "Cyberpunk 2077", 75.7, 58.2, 135, "Undervolt", "NVIDIA", "MSI"),
            new MeasurementEntry("b.json", now.AddMinutes(-9), "NVIDIA GeForce RTX 3070", "Cyberpunk 2077", 74.9, 57.1, 214, "Werkszustand", "NVIDIA", "MSI"),
            new MeasurementEntry("c.json", now.AddMinutes(-31), "NVIDIA GeForce RTX 3070", "Rocket League", 248.3, 171.5, 162, null, "NVIDIA", "MSI"),
            new MeasurementEntry("d.json", now.AddDays(-1), "NVIDIA GeForce RTX 3070", "Rocket League", 239.2, 131.1, 128, "Undervolt", "NVIDIA", "MSI"),
        });
        return w;
    }
}
