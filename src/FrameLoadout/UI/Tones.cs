using System;
using System.Runtime.InteropServices;

namespace FrameLoadout.UI;

/// <summary>
/// Kurze Signaltöne: Messung gestartet (aufsteigend), Messung gestoppt (absteigend), Overlay verdeckt (zweimal gleich).
/// Die Töne werden selbst berechnet (keine Sounddateien) und über Windows abgespielt (winmm.dll),
/// ohne das Programm aufzuhalten. In den Einstellungen abschaltbar.
/// </summary>
internal static partial class Tones
{
    private const int Rate = 44100;          // Abtastwerte pro Sekunde
    private const double Volume = 0.22;      // 0–1, bewusst leise
    private const uint Async = 0x1, NoDefault = 0x2, Memory = 0x4;

    /// <summary>false = alle Töne aus (Einstellung "Signaltöne").</summary>
    public static bool Enabled { get; set; } = true;

    // Einmal berechnet und fest im Speicher verankert, weil Windows beim Abspielen im Hintergrund weiter darauf zugreift.
    private static readonly byte[] StartWav = Pinned(BuildWav((660, 90), (880, 140)));
    private static readonly byte[] StopWav = Pinned(BuildWav((880, 90), (660, 140)));
    private static readonly byte[] HiddenWav = Pinned(BuildWav((440, 110), (0, 70), (440, 110)));

    public static void MeasurementStarted() => Play(StartWav);

    public static void MeasurementStopped() => Play(StopWav);

    /// <summary>Das Overlay ist an, aber im Spiel gerade nicht zu sehen.</summary>
    public static void OverlayHidden() => Play(HiddenWav);

    private static bool Play(byte[] wav, bool wait = false)
    {
        if (!Enabled) return false;
        try
        {
            // Das Feld ist fest im Speicher verankert (Pinned), die Adresse bleibt also gültig, solange Windows spielt.
            IntPtr p = Marshal.UnsafeAddrOfPinnedArrayElement(wav, 0);
            return PlaySoundW(p, IntPtr.Zero, (wait ? 0 : Async) | NoDefault | Memory);
        }
        catch (Exception ex)
        {
            Log.Error("Signalton", ex);
            return false;
        }
    }

    /// <summary>Prüfmodus "--tontest": alle drei Töne nacheinander abspielen und melden, ob Windows sie angenommen hat.</summary>
    internal static string SelfTest()
    {
        bool a = Play(StartWav, true), b = Play(StopWav, true), c = Play(HiddenWav, true);
        return $"Start-Ton: {(a ? "ok" : "FEHLER")}, Stopp-Ton: {(b ? "ok" : "FEHLER")}, Hinweis-Ton: {(c ? "ok" : "FEHLER")}";
    }

    private static byte[] Pinned(byte[] data)
    {
        byte[] fest = GC.AllocateArray<byte>(data.Length, pinned: true);
        data.CopyTo(fest, 0);
        return fest;
    }

    /// <summary>
    /// Tonfolge als WAV-Datei im Speicher bauen (16 Bit, Mono). Hz = 0 bedeutet Pause.
    /// Jeder Ton wird sanft ein- und ausgeblendet, damit es nicht knackt.
    /// </summary>
    internal static byte[] BuildWav(params (double Hz, int Ms)[] notes)
    {
        int total = 0;
        foreach (var n in notes) total += Rate * n.Ms / 1000;

        byte[] wav = new byte[44 + total * 2];
        var span = wav.AsSpan();
        "RIFF"u8.CopyTo(span);
        BitConverter.TryWriteBytes(span[4..], 36 + total * 2);
        "WAVEfmt "u8.CopyTo(span[8..]);
        BitConverter.TryWriteBytes(span[16..], 16);          // Länge des Format-Blocks
        BitConverter.TryWriteBytes(span[20..], (short)1);    // PCM
        BitConverter.TryWriteBytes(span[22..], (short)1);    // Mono
        BitConverter.TryWriteBytes(span[24..], Rate);
        BitConverter.TryWriteBytes(span[28..], Rate * 2);    // Bytes pro Sekunde
        BitConverter.TryWriteBytes(span[32..], (short)2);    // Bytes pro Abtastwert
        BitConverter.TryWriteBytes(span[34..], (short)16);   // Bit pro Abtastwert
        "data"u8.CopyTo(span[36..]);
        BitConverter.TryWriteBytes(span[40..], total * 2);

        int pos = 44;
        int fade = Rate * 8 / 1000; // 8 ms ein- und ausblenden
        foreach (var (hz, ms) in notes)
        {
            int count = Rate * ms / 1000;
            for (int i = 0; i < count; i++)
            {
                double envelope = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)fade);
                double value = hz <= 0 ? 0 : Math.Sin(2 * Math.PI * hz * i / Rate) * Volume * envelope;
                BitConverter.TryWriteBytes(span[pos..], (short)(value * short.MaxValue));
                pos += 2;
            }
        }
        return wav;
    }

    [LibraryImport("winmm.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySoundW(IntPtr sound, IntPtr module, uint flags);
}
