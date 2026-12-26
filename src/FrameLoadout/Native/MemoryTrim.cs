using System;
using System.Runtime;
using System.Runtime.InteropServices;

namespace FrameLoadout.Native;

/// <summary>
/// Gibt Arbeitsspeicher an Windows zurück, wenn Frame Loadout nur im Hintergrund läuft (z. B. beim Zocken).
/// Nur aufräumen, nichts löschen: Was die App danach wieder braucht, holt Windows sofort zurück.
/// Die Messung selbst (ETW-Puffer, Bilddaten) bleibt davon unberührt.
/// </summary>
internal static class MemoryTrim
{
    /// <summary>So lange muss kein Frame-Loadout-Fenster zu sehen sein, bevor aufgeräumt wird.</summary>
    internal const int BackgroundSeconds = 10;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    /// <summary>Soll jetzt aufgeräumt werden? Einmal je Hintergrund-Phase, nie während einer Messung.</summary>
    internal static bool ShouldTrim(bool windowShown, double backgroundSeconds, bool measuring, bool alreadyTrimmed) =>
        !windowShown && !measuring && !alreadyTrimmed && backgroundSeconds >= BackgroundSeconds;

    /// <summary>Unbenutzten .NET-Speicher freigeben und den Arbeitssatz verkleinern. Gibt die freigegebenen MB zurück.</summary>
    internal static double Run()
    {
        long before = Environment.WorkingSet;
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        return Math.Max(0, before - Environment.WorkingSet) / 1048576.0;
    }
}
