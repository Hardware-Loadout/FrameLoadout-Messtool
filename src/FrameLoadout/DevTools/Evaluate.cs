using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;

namespace FrameLoadout.Diagnostics;

internal static class Evaluate
{
    /// <summary>"--auswerten datei_frames.csv": Kennzahlen aus einer vorhandenen CSV neu berechnen (auswertung.txt).</summary>
    public static void Run(string[] args)
    {
        int i = Array.IndexOf(args, "--auswerten");
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        for (int a = i + 1; a < args.Length; a++)
        {
            var ms = new List<double>();
            var watt = new List<double>();
            var volt = new List<double>();
            foreach (string line in File.ReadLines(args[a]))
            {
                if (line.StartsWith("F,", StringComparison.Ordinal)) ms.Add(double.Parse(line.Split(',')[2], ci));
                else if (line.StartsWith("S,", StringComparison.Ordinal))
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
            var r = new MeasurementResult
            {
                Start = File.GetLastWriteTime(args[a]),
                ProcessName = "Test.exe",
                Frames = ms.ConvertAll(x => new FrameSample(0, x)),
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
            sb.Append(AfterburnerText.Block(r));
        }
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "auswertung.txt"), sb.ToString(), Encoding.UTF8);
    }
}
