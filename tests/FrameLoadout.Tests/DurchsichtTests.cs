using System;
using System.Diagnostics;
using System.Linq;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Sonderfälle beim Messen: 32-Bit-Spiele, Hänger, Gegenprobe, vorzeitig beendetes Spiel (ab 0.8.3).</summary>
public class DurchsichtTests
{
    private static byte[] Bytes(params uint[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    // ---------- 32-Bit-Spiele ----------

    [Fact]
    public void Meldung_64_Bit()
    {
        // SwapChain 8 Byte, Flags 0x200, SyncInterval 0 (wie AC Shadows)
        var p = PresentEventData.Read(Bytes(0xEC19600, 0x196, 0x200, 0), 0x0040);
        Assert.Equal(0x1960EC19600ul, p.SwapChain);
        Assert.Equal(0x200u, p.Flags);
        Assert.Equal(0, p.SyncInterval);
    }

    [Fact]
    public void Meldung_32_Bit_mit_VSync_ist_ein_echtes_Bild()
    {
        // SwapChain nur 4 Byte, Flags 0, SyncInterval 1 – vorher als Prüf-Present gelesen und verworfen
        var p = PresentEventData.Read(Bytes(0x0B63B698, 0, 1), PresentEventData.Header32Bit);
        Assert.Equal(0x0B63B698ul, p.SwapChain);
        Assert.Equal(0u, p.Flags);
        Assert.Equal(1, p.SyncInterval);
        Assert.True(FrameCapture.BringsFrame(p.Flags!.Value));
    }

    [Fact]
    public void Meldung_32_Bit_Pruef_Present_zaehlt_nicht()
    {
        var p = PresentEventData.Read(Bytes(0x0B63B698, 1, 0), PresentEventData.Header32Bit);
        Assert.False(FrameCapture.BringsFrame(p.Flags!.Value));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(8)]
    public void Meldung_zu_kurz_liest_nicht_darueber_hinaus(int length)
    {
        var p = PresentEventData.Read(new byte[length], 0);
        Assert.Null(p.Flags);
        Assert.Null(p.SyncInterval);
    }

    // ---------- Hänger während der Messung ----------

    [Theory]
    [InlineData(500)]
    [InlineData(1400)]
    [InlineData(3000)]
    public void Haenger_steht_in_der_Messung(int hangMs)
    {
        const int pid = 4711;
        long f = Stopwatch.Frequency;
        var t = new PresentTracker();
        long start = Stopwatch.GetTimestamp();
        long ms = f / 1000;
        for (int i = 0; i <= 60; i++) t.OnPresent(pid, start - f + i * f / 60, FrameSource.Dxgi, 1);
        t.Update(pid, true, start);
        long rec = t.StartRecording();

        long ts = rec, nextUpdate = rec;
        void RunTo(long end)
        {
            // Auswahl läuft alle 200 ms weiter, auch wenn keine Bilder kommen
            while (nextUpdate <= end) { t.Update(pid, true, nextUpdate); nextUpdate += 200 * ms; }
        }
        for (int i = 0; i < 60; i++) { ts += 16 * ms; RunTo(ts); t.OnPresent(pid, ts, FrameSource.Dxgi, 1); }
        ts += hangMs * ms;
        RunTo(ts);
        t.OnPresent(pid, ts, FrameSource.Dxgi, 1);
        for (int i = 0; i < 60; i++) { ts += 16 * ms; RunTo(ts); t.OnPresent(pid, ts, FrameSource.Dxgi, 1); }

        var frames = t.TakeRecording()!.Frames;
        Assert.InRange(frames.Max(x => x.Ms), hangMs - 1, hangMs + 1);
        Assert.InRange(frames.Count, 120, 121);
        // lückenlos: die Summe aller Bildzeiten entspricht der vergangenen Zeit
        double total = (frames[^1].Ts - frames[0].Ts) * 1000.0 / f;
        Assert.InRange(frames.Skip(1).Sum(x => x.Ms), total - 0.5, total + 0.5);
    }

    [Fact]
    public void Ohne_Messung_wird_ein_stehendes_Spiel_weiter_abgewaehlt()
    {
        long f = Stopwatch.Frequency;
        var t = new PresentTracker();
        long now = Stopwatch.GetTimestamp();
        for (int i = 0; i <= 60; i++) t.OnPresent(4712, now - f + i * f / 60, FrameSource.Dxgi, 1);
        t.Update(4712, true, now);
        Assert.Equal(4712, t.TargetPid);
        t.Update(4712, true, now + 4 * f);
        Assert.Equal(0, t.TargetPid);
    }

    [Fact]
    public void Hinweis_nur_bei_einem_Bild_ab_einer_Sekunde()
    {
        Assert.Null(MeasurementController.LongFrameWarning(null));
        Assert.Null(MeasurementController.LongFrameWarning(999));
        Assert.Contains("2,5 s", MeasurementController.LongFrameWarning(2500));
    }

    // ---------- Gegenprobe zählt denselben Datenstrom wie die Anzeige ----------

    [Fact]
    public void Gegenprobe_vergleicht_den_gemessenen_Datenstrom()
    {
        const int pid = 4713;
        long f = Stopwatch.Frequency;
        var t = new PresentTracker();
        long start = Stopwatch.GetTimestamp() - 10 * f;
        // Zwei SwapChains zu je 60 Bildern/s, beim Treiber kommen alle 120 an: angezeigt würden nur 60
        for (int i = 0; i < 7 * 60; i++)
        {
            long ts = start + i * f / 60;
            t.OnPresent(pid, ts, FrameSource.Dxgi, 1);
            t.OnPresent(pid, ts + f / 500, FrameSource.KernelPresent, 0);
            t.OnPresent(pid, ts + f / 120, FrameSource.Dxgi, 2);
            t.OnPresent(pid, ts + f / 120 + f / 500, FrameSource.KernelPresent, 0);
            if (i % 60 == 59) t.Update(pid, true, ts + f / 100);
        }
        var check = t.GetLiveAt(start + 7 * f).Check;
        Assert.Equal(CountCheckStatus.Mismatch, check.Status);
        Assert.InRange(check.Ratio, 0.45, 0.55);
    }

    // ---------- Spiel vor dem Stoppen beendet ----------

    [Fact]
    public void Spielname_bleibt_wenn_das_Spiel_vor_dem_Stoppen_endet()
    {
        var early = new MeasurementController.GameIdentity("Spiel.exe", "Mein Spiel", "Mein Spiel – Menü");
        Assert.Equal(early, MeasurementController.ChooseIdentity(default, early));
        // Prozessnummer inzwischen von einem anderen Programm benutzt
        Assert.Equal(early, MeasurementController.ChooseIdentity(new("anderes.exe", "Anderes", "Fenster"), early));
        // Spiel läuft noch: neuester Fenstertitel, fehlender Produktname vom Anfang
        Assert.Equal(new MeasurementController.GameIdentity("Spiel.exe", "Mein Spiel", "Level 1"),
            MeasurementController.ChooseIdentity(new("spiel.exe", null, "Level 1"), early) with { Name = "Spiel.exe" });
        // Ohne gemerkte Angaben gilt, was jetzt lesbar ist
        Assert.Equal("Spiel.exe", MeasurementController.ChooseIdentity(new("Spiel.exe", null, null), default).Name);
    }
}
