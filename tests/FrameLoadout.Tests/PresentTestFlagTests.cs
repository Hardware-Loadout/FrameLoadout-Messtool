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

    [Fact]
    public void AcShadows_ohne_Pruef_Presents_60_statt_120_Bilder()
    {
        // Ablauf wie in der Bilddiagnose: im Wechsel Prüf-Present und echtes Present, echtes alle ~16,7 ms
        var tracker = new PresentTracker();
        long f = System.Diagnostics.Stopwatch.Frequency;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp() - 2 * f;
        int counted = 0;
        for (int i = 0; i < 120; i++)
        {
            long real = t0 + i * f / 60;
            long test = real + f / 80;
            if (FrameCapture.BringsFrame(0x200)) { tracker.OnPresent(1234, real, FrameSource.Dxgi, 0xABC); counted++; }
            if (FrameCapture.BringsFrame(0x1)) { tracker.OnPresent(1234, test, FrameSource.Dxgi, 0xABC); counted++; }
        }
        Assert.Equal(120, counted); // nur die echten
        tracker.Update(1234, true);
        var live = tracker.GetLive();
        Assert.True(live.HasData);
        Assert.InRange(live.Fps, 58, 62);
    }
}
