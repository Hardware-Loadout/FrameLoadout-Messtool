using System;
using System.Collections.Generic;
using System.Linq;
using FrameLoadout.Frames;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>
/// Prüft die FPS-Rechnung mit kleinen Beispielen, bei denen das richtige Ergebnis von Hand nachgerechnet ist.
/// Schlägt einer dieser Tests fehl, hat sich die Messart geändert.
/// </summary>
public class FrameStatisticsTests
{
    private static double[] Gleich(double ms, int anzahl) => Enumerable.Repeat(ms, anzahl).ToArray();

    /// <summary>Langsame Bilder mitten in die schnellen mischen (die Reihenfolge darf keine Rolle spielen).</summary>
    private static double[] Gemischt(double schnellMs, int schnell, double langsamMs, int langsam)
    {
        var list = new List<double>(Gleich(schnellMs, schnell));
        for (int i = 0; i < langsam; i++) list.Insert((i + 1) * schnell / (langsam + 1), langsamMs);
        return list.ToArray();
    }

    [Fact]
    public void Ohne_Bilder_gibt_es_kein_Ergebnis()
    {
        Assert.Null(FrameStatistics.Compute(Array.Empty<double>()));
        Assert.Null(FrameStatistics.Compute(new double[] { 0, 0, 0 }));
    }

    [Fact]
    public void Gleichmaessige_10_ms_ergeben_ueberall_100_FPS()
    {
        var s = FrameStatistics.Compute(Gleich(10, 1000))!;
        Assert.Equal(1000, s.Frames);
        Assert.Equal(10000, s.TotalMs, 6);
        Assert.Equal(10, s.AvgMs, 6);
        Assert.Equal(100, s.AvgFps, 6);
        Assert.Equal(100, s.Low1Fps, 6);
        Assert.Equal(100, s.Low01Fps, 6);
        Assert.Equal(100, s.MinFps!.Value, 6);
        Assert.Equal(100, s.MaxFps!.Value, 6);
        Assert.Equal(100, s.MinFrameFps, 6);
        Assert.Equal(100, s.MaxFrameFps, 6);
        Assert.Equal(100, s.P1Fps, 6);
        Assert.Equal(100, s.P01Fps, 6);
    }

    [Fact]
    public void Durchschnitt_ist_Bilder_durch_Zeit_und_nicht_der_Mittelwert_der_FPS()
    {
        // 2 Bilder in 40 ms = 50 FPS. (Der Mittelwert aus 100 und 33,3 FPS wäre 66,7 – das wäre falsch.)
        var s = FrameStatistics.Compute(new double[] { 10, 30 })!;
        Assert.Equal(50, s.AvgFps, 6);
        Assert.Equal(20, s.AvgMs, 6);
    }

    [Fact]
    public void Low_Werte_sind_zeitgewichtet_wie_bei_Afterburner_Beispiel_A()
    {
        // 990 Bilder zu 10 ms + 10 Bilder zu 100 ms = 10.900 ms.
        // 1 % der Zeit = 109 ms: erstes langsames Bild 100 ms (zu wenig), zweites 200 ms -> Grenze erreicht bei 100 ms = 10 FPS.
        // 0,1 % der Zeit = 10,9 ms: schon das erste langsame Bild reicht -> 10 FPS.
        var s = FrameStatistics.Compute(Gemischt(10, 990, 100, 10))!;
        Assert.Equal(1000, s.Frames);
        Assert.Equal(10900, s.TotalMs, 6);
        Assert.Equal(1000 * 1000.0 / 10900, s.AvgFps, 6);
        Assert.Equal(10, s.Low1Fps, 6);
        Assert.Equal(10, s.Low01Fps, 6);
    }

    [Fact]
    public void Low_Werte_sind_zeitgewichtet_wie_bei_Afterburner_Beispiel_B()
    {
        // 9.990 Bilder zu 10 ms + 10 Bilder zu 20 ms = 100.100 ms.
        // 1 % der Zeit = 1.001 ms: die zehn 20-ms-Bilder bringen nur 200 ms, die Grenze fällt auf ein 10-ms-Bild -> 100 FPS.
        // 0,1 % der Zeit = 100,1 ms: fünf 20-ms-Bilder = 100 ms (knapp zu wenig), das sechste reicht -> 20 ms = 50 FPS.
        var s = FrameStatistics.Compute(Gemischt(10, 9990, 20, 10))!;
        Assert.Equal(100, s.Low1Fps, 6);
        Assert.Equal(50, s.Low01Fps, 6);
    }

    [Fact]
    public void Low_Rechnung_direkt()
    {
        double[] sortiert = { 10, 10, 10, 10, 20, 40 }; // Summe 100
        Assert.Equal(25, FrameStatistics.TimeWeightedLow(sortiert, 100, 0.40), 6);  // 40 ms erreichen 40 % -> 1000/40
        Assert.Equal(50, FrameStatistics.TimeWeightedLow(sortiert, 100, 0.41), 6);  // erst mit dem 20-ms-Bild -> 1000/20
        Assert.Equal(100, FrameStatistics.TimeWeightedLow(sortiert, 100, 0.61), 6); // erst mit einem 10-ms-Bild
    }

    [Fact]
    public void Perzentil_nach_Rang_Methode()
    {
        double[] einsBisHundert = Enumerable.Range(1, 100).Select(x => (double)x).ToArray();
        Assert.Equal(50, FrameStatistics.Percentile(einsBisHundert, 0.50));
        Assert.Equal(99, FrameStatistics.Percentile(einsBisHundert, 0.99));
        Assert.Equal(100, FrameStatistics.Percentile(einsBisHundert, 0.999));
        Assert.Equal(7, FrameStatistics.Percentile(new double[] { 7 }, 0.99));
    }

    [Fact]
    public void Zusatzwerte_fuer_1_bis_100_ms()
    {
        double[] werte = Enumerable.Range(1, 100).Select(x => (double)x).Reverse().ToArray();
        var s = FrameStatistics.Compute(werte)!;
        Assert.Equal(1, s.MinMs, 6);
        Assert.Equal(100, s.MaxMs, 6);
        Assert.Equal(99, s.P99Ms, 6);
        Assert.Equal(100, s.P999Ms, 6);
        Assert.Equal(1000.0 / 99, s.P1Fps, 6);
        Assert.Equal(10, s.P01Fps, 6);
        Assert.Equal(10, s.MinFrameFps, 6);     // langsamstes Bild 100 ms
        Assert.Equal(1000, s.MaxFrameFps, 6);   // schnellstes Bild 1 ms
        Assert.Equal(10, s.Low1FrameAvgFps, 6); // langsamstes 1 % der Bilder = 1 Bild zu 100 ms
    }

    [Fact]
    public void Mittel_der_langsamsten_Bilder()
    {
        double[] einsBisHundert = Enumerable.Range(1, 100).Select(x => (double)x).ToArray();
        Assert.Equal(10, FrameStatistics.WorstAverageFps(einsBisHundert, 0.01), 6);
        Assert.Equal(10 * 1000.0 / 955, FrameStatistics.WorstAverageFps(einsBisHundert, 0.10), 6); // 91..100 = 955 ms
        Assert.Equal(1000.0 / 50, FrameStatistics.WorstAverageFps(einsBisHundert.Take(50).ToArray(), 0.001), 6); // mindestens 1 Bild
    }

    [Fact]
    public void Minimum_und_Maximum_gibt_es_erst_ab_einer_Sekunde()
    {
        var (min, max) = FrameStatistics.CounterMinMax(Gleich(10, 50)); // nur 0,5 Sekunden
        Assert.Null(min);
        Assert.Null(max);
    }

    [Fact]
    public void Minimum_und_Maximum_ueber_ein_gleitendes_Sekundenfenster()
    {
        // Erst 1 Sekunde mit 100 FPS, dann 2 Sekunden mit 50 FPS.
        var werte = Gleich(10, 100).Concat(Gleich(20, 100)).ToArray();
        var (min, max) = FrameStatistics.CounterMinMax(werte);
        Assert.Equal(50, min!.Value, 6);
        Assert.Equal(100, max!.Value, 6);

        var s = FrameStatistics.Compute(werte)!;
        Assert.Equal(50, s.MinFps!.Value, 6);
        Assert.Equal(100, s.MaxFps!.Value, 6);
    }

    [Fact]
    public void Ein_einzelner_Ruckler_veraendert_das_Sekunden_Minimum_kaum()
    {
        // 300 Bilder zu 10 ms, eines davon 60 ms: das Fenster mit dem Ruckler enthält 95 Bilder in 1.000 ms...
        // Die Sekunde mit dem Ruckler: 94 x 10 ms + 60 ms = 1.000 ms, das sind 95 Bilder -> 95 FPS
        // (nicht 16,7 FPS wie das einzelne langsame Bild).
        var werte = Gleich(10, 300);
        werte[150] = 60;
        var (min, max) = FrameStatistics.CounterMinMax(werte);
        Assert.Equal(95, min!.Value, 6);
        Assert.Equal(100, max!.Value, 6);
    }
}
