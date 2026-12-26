using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace FrameLoadout;

/// <summary>
/// Kleine Stoppuhr für die Fehlersuche: merkt sich, welche Arbeitsschritte des Programms zuletzt wie lange
/// gedauert haben. Stockt das Overlay, steht im Protokoll, welcher Schritt in dieser Zeit lief.
/// Wird nur vom Oberflächen-Thread benutzt.
/// </summary>
internal static class Diag
{
    private const int N = 32;
    private static readonly string[] Names = new string[N];
    private static readonly long[] Ends = new long[N];
    private static readonly double[] Ms = new double[N];
    private static int _head;

    public static long Begin() => Stopwatch.GetTimestamp();

    public static void End(string name, long begin)
    {
        long now = Stopwatch.GetTimestamp();
        double ms = (now - begin) * 1000.0 / Stopwatch.Frequency;
        if (ms < 1) return; // nur Schritte ab 1 ms sind interessant
        Names[_head] = name;
        Ends[_head] = now;
        Ms[_head] = ms;
        _head = (_head + 1) % N;
    }

    /// <summary>Alle gemerkten Schritte, die seit dem Zeitpunkt "since" geendet haben.</summary>
    public static string Since(long since)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < N; i++)
        {
            int idx = (_head + i) % N;
            if (Names[idx] == null || Ends[idx] < since) continue;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(Names[idx]).Append(' ').Append(Ms[idx].ToString("0.0", CultureInfo.InvariantCulture)).Append(" ms");
        }
        return sb.Length == 0 ? "kein eigener Schritt (Wartezeit außerhalb des Programms)" : sb.ToString();
    }
}
