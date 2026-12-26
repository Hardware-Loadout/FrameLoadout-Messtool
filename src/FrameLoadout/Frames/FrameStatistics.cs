using System;
using System.Collections.Generic;

namespace FrameLoadout.Frames;

/// <summary>
/// Berechnung der FPS-Kennzahlen. Genaue Erklärung steht in LIESMICH.md.
///
/// HAUPTWERTE – gleiche Rechenweise wie MSI Afterburner / RivaTuner (geprüft in Gegenprobe.md):
///  Durchschnitt = Anzahl Bilder / Summe aller Frametimes
///  1 % Low      = langsamste Bilder nehmen, bis sie zusammen 1 % der Gesamtzeit ausmachen;
///                 Frametime des Bildes an dieser Grenze, umgerechnet in FPS (zeitgewichtet)
///  0,1 % Low    = dasselbe mit 0,1 % der Gesamtzeit
///  Min / Max    = langsamster / schnellster FPS-Zählerwert (je ca. 1 Sekunde Bilder zusammengefasst)
///
/// ZUSATZWERTE (eigene Methoden):
///  Low1FrameAvg / Low01FrameAvg = Mittel der langsamsten 1 % / 0,1 % der BILDER
///  P1 / P01                     = 99. / 99,9. Perzentil der Frametime (Rang-Methode)
///  MinFrame / MaxFrame          = einzelnes langsamstes / schnellstes Bild
/// </summary>
internal sealed class FrameStatistics
{
    public int Frames;
    public double TotalMs;
    public double AvgFps;

    // Afterburner-kompatibel
    public double Low1Fps;
    public double Low01Fps;
    public double? MinFps;
    public double? MaxFps;

    // Zusatzwerte
    public double Low1FrameAvgFps;
    public double Low01FrameAvgFps;
    public double P1Fps;
    public double P01Fps;
    public double MinFrameFps;
    public double MaxFrameFps;

    public double AvgMs;
    public double P99Ms;
    public double P999Ms;
    public double MaxMs;
    public double MinMs;

    /// <param name="frametimesMs">Frametimes in zeitlicher Reihenfolge.</param>
    public static FrameStatistics? Compute(IReadOnlyList<double> frametimesMs)
    {
        int n = frametimesMs.Count;
        if (n == 0) return null;

        var sorted = new double[n];
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            sorted[i] = frametimesMs[i];
            sum += sorted[i];
        }
        if (sum <= 0) return null;
        Array.Sort(sorted);

        var s = new FrameStatistics
        {
            Frames = n,
            TotalMs = sum,
            AvgMs = sum / n,
            AvgFps = n * 1000.0 / sum,
            MinMs = sorted[0],
            MaxMs = sorted[n - 1],
            P99Ms = Percentile(sorted, 0.99),
            P999Ms = Percentile(sorted, 0.999),
            Low1Fps = TimeWeightedLow(sorted, sum, 0.01),
            Low01Fps = TimeWeightedLow(sorted, sum, 0.001),
            Low1FrameAvgFps = WorstAverageFps(sorted, 0.01),
            Low01FrameAvgFps = WorstAverageFps(sorted, 0.001),
        };
        s.MinFrameFps = s.MaxMs > 0 ? 1000.0 / s.MaxMs : 0;
        s.MaxFrameFps = s.MinMs > 0 ? 1000.0 / s.MinMs : 0;
        s.P1Fps = s.P99Ms > 0 ? 1000.0 / s.P99Ms : 0;
        s.P01Fps = s.P999Ms > 0 ? 1000.0 / s.P999Ms : 0;
        (s.MinFps, s.MaxFps) = CounterMinMax(frametimesMs);
        return s;
    }

    /// <summary>
    /// Afterburner/RivaTuner-Methode: langsamste Bilder aufsummieren, bis fraction der Gesamtzeit erreicht ist.
    /// Ergebnis = 1000 / Frametime des Bildes, mit dem die Grenze erreicht wurde.
    /// </summary>
    public static double TimeWeightedLow(double[] sortedAscending, double totalMs, double fraction)
    {
        double limit = totalMs * fraction;
        double acc = 0;
        for (int i = sortedAscending.Length - 1; i >= 0; i--)
        {
            acc += sortedAscending[i];
            if (acc >= limit) return sortedAscending[i] > 0 ? 1000.0 / sortedAscending[i] : 0;
        }
        return sortedAscending[0] > 0 ? 1000.0 / sortedAscending[0] : 0;
    }

    /// <summary>
    /// Minimum/Maximum wie bei Afterburner/RivaTuner: gleitendes Fenster von einer Sekunde.
    /// Bei jedem Bild wird der FPS-Wert der zurückliegenden Sekunde berechnet (so viele Bilder zurück,
    /// bis mindestens 1000 ms zusammen sind). Min/Max = kleinster/größter dieser Werte.
    /// An drei Doppel-Messungen geprüft (Gegenprobe.md). Kürzer als 1 Sekunde gemessen: null.
    /// </summary>
    public static (double? min, double? max) CounterMinMax(IReadOnlyList<double> frametimesMs)
    {
        double? min = null, max = null;
        double acc = 0;
        int start = 0;
        for (int i = 0; i < frametimesMs.Count; i++)
        {
            acc += frametimesMs[i];
            while (acc - frametimesMs[start] >= 1000)
            {
                acc -= frametimesMs[start];
                start++;
            }
            if (acc >= 1000)
            {
                double fps = (i - start + 1) * 1000.0 / acc;
                if (min == null || fps < min) min = fps;
                if (max == null || fps > max) max = fps;
            }
        }
        return (min, max);
    }

    /// <summary>Rang-Methode: Wert an Position aufrunden(p · n) in der aufsteigend sortierten Liste.</summary>
    public static double Percentile(double[] sortedAscending, double p)
    {
        int n = sortedAscending.Length;
        int rank = (int)Math.Ceiling(p * n);
        int idx = Math.Clamp(rank - 1, 0, n - 1);
        return sortedAscending[idx];
    }

    /// <summary>Durchschnitt der langsamsten Bilder (Anteil fraction, mindestens 1 Bild) als FPS.</summary>
    public static double WorstAverageFps(double[] sortedAscending, double fraction)
    {
        int n = sortedAscending.Length;
        int k = Math.Max(1, (int)Math.Floor(n * fraction));
        double s = 0;
        for (int i = n - k; i < n; i++) s += sortedAscending[i];
        return s > 0 ? k * 1000.0 / s : 0;
    }
}
