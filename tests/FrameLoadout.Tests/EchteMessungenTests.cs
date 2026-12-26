using System;
using System.Globalization;
using System.IO;
using System.Linq;
using FrameLoadout.Frames;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>
/// Rechnet zwei echte Messungen (Cyberpunk 2077, RTX 3070) aus ihren Einzelbildern nach und vergleicht
/// mit den Werten, die das Programm damals gespeichert hat. So fällt sofort auf, wenn eine spätere
/// Änderung die Messart verschiebt.
///
/// Die Dateien in "Daten" enthalten nur die Frametimes (ms, 4 Nachkommastellen, eine pro Zeile).
/// Wegen dieser Rundung ist eine Abweichung bis 0,01 FPS erlaubt.
/// </summary>
public class EchteMessungenTests
{
    private const double Erlaubt = 0.011;

    private static double[] Lade(string name) =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Daten", name))
            .Where(z => z.Length > 0)
            .Select(z => double.Parse(z, CultureInfo.InvariantCulture))
            .ToArray();

    [Fact]
    public void Messung_vom_27_11_2026_21_37_Uhr_Version_0_7_1()
    {
        var s = FrameStatistics.Compute(Lade("messung-2026-11-27_21-37-08.txt"))!;
        Assert.Equal(11997, s.Frames);
        Assert.InRange(s.AvgFps, 185.58 - Erlaubt, 185.58 + Erlaubt);
        Assert.InRange(s.MinFps!.Value, 166.21 - Erlaubt, 166.21 + Erlaubt);
        Assert.InRange(s.MaxFps!.Value, 228.20 - Erlaubt, 228.20 + Erlaubt);
        Assert.InRange(s.Low1Fps, 110.42 - Erlaubt, 110.42 + Erlaubt);
        Assert.InRange(s.Low01Fps, 70.53 - Erlaubt, 70.53 + Erlaubt);
        Assert.InRange(s.Low1FrameAvgFps, 102.31 - Erlaubt, 102.31 + Erlaubt);
        Assert.InRange(s.Low01FrameAvgFps, 65.94 - Erlaubt, 65.94 + Erlaubt);
        Assert.InRange(s.P1Fps, 121.34 - Erlaubt, 121.34 + Erlaubt);
        Assert.InRange(s.P01Fps, 81.12 - Erlaubt, 81.12 + Erlaubt);
        Assert.InRange(s.MinFrameFps, 38.92 - Erlaubt, 38.92 + Erlaubt);
        Assert.InRange(s.MaxFrameFps, 289.22 - Erlaubt, 289.22 + Erlaubt);
    }

    [Fact]
    public void Messung_vom_27_11_2026_17_04_Uhr_Version_0_6_0()
    {
        var s = FrameStatistics.Compute(Lade("messung-2026-11-27_17-04-46.txt"))!;
        Assert.Equal(270, s.Frames);
        Assert.InRange(s.AvgFps, 70.31 - Erlaubt, 70.31 + Erlaubt);
        Assert.InRange(s.MinFps!.Value, 67.93 - Erlaubt, 67.93 + Erlaubt);
        Assert.InRange(s.MaxFps!.Value, 72.67 - Erlaubt, 72.67 + Erlaubt);
        Assert.InRange(s.Low1Fps, 58.56 - Erlaubt, 58.56 + Erlaubt);
        Assert.InRange(s.Low01Fps, 57.24 - Erlaubt, 57.24 + Erlaubt);
        Assert.InRange(s.MinFrameFps, 57.24 - Erlaubt, 57.24 + Erlaubt);
        Assert.InRange(s.MaxFrameFps, 86.89 - Erlaubt, 86.89 + Erlaubt);
    }
}
