using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FrameLoadout.Frames;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>
/// Prüf-Presents (DXGI_PRESENT_TEST) bringen kein Bild auf den Bildschirm und dürfen nicht gezählt werden.
/// Assassin's Creed Shadows schickt pro Bild eines davon – vorher zeigte Frame Loadout doppelt so viele FPS.
/// </summary>
public class PresentTestFlagTests
{
    [Theory]
    [InlineData(0x0u, true)]     // normales Present
    [InlineData(0x200u, true)]   // DXGI_PRESENT_ALLOW_TEARING (AC Shadows, echtes Bild)
    [InlineData(0x1u, false)]    // DXGI_PRESENT_TEST (AC Shadows, Prüfung ohne Bild)
    [InlineData(0x201u, false)]
    [InlineData(0x2u, true)]     // DXGI_PRESENT_DO_NOT_SEQUENCE zählt weiter
    public void BringsFrame(uint flags, bool expected) => Assert.Equal(expected, FrameCapture.BringsFrame(flags));

    /// <summary>
    /// Nachgebaute Windows-Meldungen gehen denselben Weg wie im Betrieb: FrameCapture.OnEvent → PresentTracker.
    /// Ablauf wie in der Bilddiagnose: im Wechsel echtes Present und Prüf-Present, echtes alle ~16,7 ms.
    /// </summary>
    [Theory]
    [InlineData(42, false)]
    [InlineData(55, false)]
    [InlineData(42, true)] // 32-Bit-Spiel
    public void AcShadows_ohne_Pruef_Presents_60_statt_120_Bilder(int eventId, bool game32Bit)
    {
        const int pid = 1234;
        var tracker = new PresentTracker();
        using var capture = new FrameCapture(tracker, "FrameLoadout-Test"); // wird nicht gestartet
        long f = Stopwatch.Frequency;
        long t0 = Stopwatch.GetTimestamp() - 2 * f;
        tracker.Update(pid, true, t0);
        for (int i = 0; i < 120; i++)
        {
            long real = t0 + i * f / 60;
            Send(capture, pid, real, (ushort)eventId, 0x200, game32Bit);
            Send(capture, pid, real + f / 80, (ushort)eventId, 0x1, game32Bit);
        }
        var stream = Assert.Single(tracker.Snapshot()); // beide Arten haben dieselbe SwapChain
        Assert.Equal(0xABCul, stream.Ctx);
        tracker.Update(pid, true);
        var live = tracker.GetLive();
        Assert.True(live.HasData);
        Assert.InRange(live.Fps, 58, 62);
        Assert.InRange(live.FrametimeMs, 16.6, 16.8);
    }

    /// <summary>Baut eine DXGI-Meldung im Speicher auf (EVENT_RECORD, 64 Bit) und gibt sie an FrameCapture.</summary>
    private static void Send(FrameCapture capture, int pid, long ts, ushort eventId, uint flags, bool game32Bit)
    {
        byte[] data = game32Bit
            ? [.. BitConverter.GetBytes(0xABCu), .. BitConverter.GetBytes(flags), .. BitConverter.GetBytes(0)]
            : [.. BitConverter.GetBytes(0xABCul), .. BitConverter.GetBytes(flags), .. BitConverter.GetBytes(0)];
        const int recordSize = 112;
        IntPtr record = Marshal.AllocHGlobal(recordSize + data.Length);
        try
        {
            Marshal.Copy(new byte[recordSize], 0, record, recordSize);
            Marshal.Copy(data, 0, record + recordSize, data.Length);
            Marshal.WriteInt16(record, 4, (short)(game32Bit ? PresentEventData.Header32Bit : 0x0040));
            Marshal.WriteInt32(record, 12, pid);
            Marshal.WriteInt64(record, 16, ts);
            Marshal.Copy(FrameCapture.DxgiProvider.ToByteArray(), 0, record + 24, 16);
            Marshal.WriteInt16(record, 40, (short)eventId);
            Marshal.WriteInt16(record, 86, (short)data.Length);
            Marshal.WriteIntPtr(record, 96, record + recordSize);
            capture.OnEvent(record);
        }
        finally
        {
            Marshal.FreeHGlobal(record);
        }
    }
}
