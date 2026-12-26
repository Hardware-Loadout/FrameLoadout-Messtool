using System;
using static FrameLoadout.Lang;

namespace FrameLoadout.Frames;

internal enum CountCheckStatus : byte
{
    /// <summary>Keine Gegenprobe möglich (zu wenige Treiber-Meldungen, oder die Bilder kommen schon vom Treiber).</summary>
    Unknown = 0,
    Ok = 1,
    /// <summary>Gezählte Bilder und Treiber-Meldungen weichen deutlich voneinander ab.</summary>
    Mismatch = 2,
}

internal readonly record struct CountCheckResult(CountCheckStatus Status, long Counted, long Kernel, double Ratio)
{
    public static readonly CountCheckResult None = new(CountCheckStatus.Unknown, 0, 0, 0);
}

/// <summary>
/// Gegenprobe der FPS-Zählung beim Grafiktreiber.
///
/// Frame Loadout zählt, was das Spiel bei DirectX als Bild ankündigt (DXGI/D3D9). Unabhängig davon meldet der
/// Grafiktreiber-Kern (DxgKrnl), welche Bilder wirklich bei ihm ankommen. Normalerweise sind beide gleich.
/// Weichen sie deutlich ab, zählt Frame Loadout bei diesem Spiel etwas falsch – z. B. Prüf-Meldungen ohne Bild
/// (so geschehen bei Assassin's Creed Shadows: 120 angekündigt, 60 beim Treiber) oder Bilder, die verworfen werden.
/// </summary>
internal static class CountCheck
{
    /// <summary>Erlaubte Abweichung (10 %). Darüber gilt die Zählung als unsicher.</summary>
    public const double Tolerance = 0.10;

    /// <summary>Mindestzahl an Treiber-Meldungen für eine Aussage.</summary>
    public const long MinKernelFrames = 30;

    /// <summary>
    /// counted = von Frame Loadout gezählte Bilder, kernelBySource = Treiber-Meldungen je Quelle im selben Zeitraum
    /// (Index wie FrameSource). Der Treiber meldet ein Bild über bis zu drei Ereignisse; genommen wird das häufigste.
    /// </summary>
    public static CountCheckResult Evaluate(FrameSource countedSource, long counted, ReadOnlySpan<long> kernelBySource)
    {
        // Kommen die Bilder schon vom Treiber (Vulkan/OpenGL), gibt es nichts gegenzuprüfen.
        if (countedSource <= FrameSource.KernelPresent) return CountCheckResult.None;
        long kernel = 0;
        foreach (var s in new[] { FrameSource.KernelPresent, FrameSource.KernelHistoryDetailed, FrameSource.KernelHistory })
            if ((int)s < kernelBySource.Length) kernel = Math.Max(kernel, kernelBySource[(int)s]);
        if (kernel < MinKernelFrames || counted <= 0) return new CountCheckResult(CountCheckStatus.Unknown, counted, kernel, 0);
        double ratio = counted / (double)kernel;
        var status = Math.Abs(ratio - 1) > Tolerance ? CountCheckStatus.Mismatch : CountCheckStatus.Ok;
        return new CountCheckResult(status, counted, kernel, ratio);
    }

    /// <summary>Hinweis für die Messdatei, oder null wenn alles passt.</summary>
    public static string? Warning(CountCheckResult c)
    {
        if (c.Status != CountCheckStatus.Mismatch) return null;
        string what = c.Ratio > 1
            ? T("Das Spiel meldet mehr Bilder, als beim Grafiktreiber ankommen – die FPS sind vermutlich zu hoch.",
                "The game reports more frames than reach the graphics driver, so the FPS are probably too high.")
            : T("Beim Grafiktreiber kommen mehr Bilder an, als gezählt wurden – die FPS sind vermutlich zu niedrig.",
                "More frames reach the graphics driver than were counted, so the FPS are probably too low.");
        string ratio = c.Ratio.ToString("0.00", Culture);
        return T($"Zählung unsicher: {c.Counted} Bilder gezählt, beim Grafiktreiber kamen {c.Kernel} an (Verhältnis {ratio}). {what} " +
                 "Bitte mit Afterburner oder dem Spiel-Benchmark gegenprüfen.",
                 $"Count uncertain: {c.Counted} frames counted, {c.Kernel} reached the graphics driver (ratio {ratio}). {what} " +
                 "Please check against Afterburner or the benchmark of the game.");
    }

    /// <summary>Eine Zeile für die Textdatei der Messung.</summary>
    public static string Describe(CountCheckResult c)
    {
        string ratio = c.Ratio.ToString("0.00", Culture);
        return c.Status switch
        {
            CountCheckStatus.Ok => T($"passt ({c.Counted} gezählt, {c.Kernel} beim Grafiktreiber)",
                $"OK ({c.Counted} counted, {c.Kernel} at the graphics driver)"),
            CountCheckStatus.Mismatch => T($"UNSICHER ({c.Counted} gezählt, {c.Kernel} beim Grafiktreiber, Verhältnis {ratio})",
                $"UNCERTAIN ({c.Counted} counted, {c.Kernel} at the graphics driver, ratio {ratio})"),
            _ => c.Kernel > 0 || c.Counted > 0 ? T("nicht möglich (zu wenige Treiber-Meldungen)", "not possible (too few driver events)")
                : T("nicht möglich", "not possible"),
        };
    }
}
