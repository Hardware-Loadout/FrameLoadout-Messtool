using System.Diagnostics;
using FrameLoadout.Frames;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Gegenprobe der Bildzählung beim Grafiktreiber.</summary>
public class CountCheckTests
{
    private static long[] Kernel(long present, long historyDetailed = 0, long history = 0)
    {
        var a = new long[6];
        a[(int)FrameSource.KernelPresent] = present;
        a[(int)FrameSource.KernelHistoryDetailed] = historyDetailed;
        a[(int)FrameSource.KernelHistory] = history;
        return a;
    }

    [Fact]
    public void Passt_wenn_gleich_viele()
    {
        var r = CountCheck.Evaluate(FrameSource.Dxgi, 6447, Kernel(6450, 6450));
        Assert.Equal(CountCheckStatus.Ok, r.Status);
        Assert.Null(CountCheck.Warning(r));
    }

    [Fact]
    public void AcShadows_alter_Fehler_waere_erkannt_worden()
    {
        // vor der Korrektur: 12166 gezählt, beim Treiber ~6447
        var r = CountCheck.Evaluate(FrameSource.Dxgi, 12166, Kernel(6447, 6447));
        Assert.Equal(CountCheckStatus.Mismatch, r.Status);
        Assert.InRange(r.Ratio, 1.88, 1.89);
        Assert.Contains("zu hoch", CountCheck.Warning(r));
    }

    [Fact]
    public void Zu_wenig_gezaehlt_wird_auch_gemeldet()
    {
        var r = CountCheck.Evaluate(FrameSource.Dxgi, 500, Kernel(1000));
        Assert.Equal(CountCheckStatus.Mismatch, r.Status);
        Assert.Contains("zu niedrig", CountCheck.Warning(r));
    }

    [Theory]
    [InlineData(1090, 1000, false)] // 9 % – noch in Ordnung
    [InlineData(1110, 1000, true)]  // 11 %
    [InlineData(910, 1000, false)]
    [InlineData(880, 1000, true)]
    public void Grenze_zehn_Prozent(long counted, long kernel, bool unsicher) =>
        Assert.Equal(unsicher ? CountCheckStatus.Mismatch : CountCheckStatus.Ok,
            CountCheck.Evaluate(FrameSource.Dxgi, counted, Kernel(kernel)).Status);

    [Fact]
    public void Ohne_Treiber_Meldungen_keine_Aussage()
    {
        Assert.Equal(CountCheckStatus.Unknown, CountCheck.Evaluate(FrameSource.Dxgi, 5000, Kernel(0)).Status);
        Assert.Equal(CountCheckStatus.Unknown, CountCheck.Evaluate(FrameSource.Dxgi, 50, Kernel(10)).Status);
    }

    [Fact]
    public void Bilder_schon_vom_Treiber_keine_Gegenprobe()
    {
        // Vulkan/OpenGL: gezählt wird schon beim Treiber
        Assert.Equal(CountCheckStatus.Unknown, CountCheck.Evaluate(FrameSource.KernelPresent, 1000, Kernel(1000)).Status);
    }

    [Fact]
    public void Haeufigstes_Treiber_Ereignis_zaehlt()
    {
        var r = CountCheck.Evaluate(FrameSource.Dxgi, 1000, Kernel(0, 1000, 400));
        Assert.Equal(CountCheckStatus.Ok, r.Status);
        Assert.Equal(1000, r.Kernel);
    }

    [Fact]
    public void Tracker_meldet_live_erst_nach_zwei_abweichenden_Zeitraeumen()
    {
        var t = new PresentTracker();
        long f = Stopwatch.Frequency;
        long start = Stopwatch.GetTimestamp() - 10 * f;
        const int pid = 4321;
        // 6 Sekunden: Spiel meldet 120 Bilder/s über DXGI, beim Treiber kommen 60/s an
        void Feed(int fromS, int toS)
        {
            for (long i = fromS * 120; i < toS * 120; i++)
            {
                long ts = start + i * f / 120;
                t.OnPresent(pid, ts, FrameSource.Dxgi, 0x1);
                if (i % 2 == 0) t.OnPresent(pid, ts + f / 1000, FrameSource.KernelPresent, 0);
            }
        }
        CountCheckStatus StatusAt(int s)
        {
            t.Update(pid, true, start + s * f);
            return t.GetLiveAt(start + s * f).Check.Status;
        }
        Feed(0, 1);
        Assert.Equal(CountCheckStatus.Unknown, StatusAt(1)); // Beginn der Gegenprobe
        Feed(1, 3);
        Assert.Equal(CountCheckStatus.Unknown, StatusAt(3)); // erste Abweichung: noch keine Warnung
        Feed(3, 5);
        Assert.Equal(CountCheckStatus.Mismatch, StatusAt(5)); // zweite Abweichung: Warnung
        var live = t.GetLiveAt(start + 5 * f);
        Assert.Equal(240, live.Check.Counted);
        Assert.Equal(120, live.Check.Kernel);
    }

    [Fact]
    public void Tracker_live_passt_bei_gleicher_Zahl()
    {
        var t = new PresentTracker();
        long f = Stopwatch.Frequency;
        long start = Stopwatch.GetTimestamp() - 10 * f;
        const int pid = 4322;
        for (long i = 0; i < 5 * 60; i++)
        {
            long ts = start + i * f / 60;
            t.OnPresent(pid, ts, FrameSource.Dxgi, 0x1);
            t.OnPresent(pid, ts + f / 1000, FrameSource.KernelPresent, 0);
            if (i % 60 == 59) t.Update(pid, true, ts + f / 100);
        }
        Assert.Equal(CountCheckStatus.Ok, t.GetLiveAt(start + 5 * f).Check.Status);
    }

    [Fact]
    public void Tracker_zaehlt_Treiber_Meldungen_in_der_Messung()
    {
        var t = new PresentTracker();
        long f = Stopwatch.Frequency;
        const int pid = 777;
        long now = Stopwatch.GetTimestamp();
        // Spiel aktiv machen
        for (int i = 0; i < 10; i++) t.OnPresent(pid, now - f + i * f / 60, FrameSource.Dxgi, 0x1);
        t.Update(pid, true);
        long recStart = t.StartRecording();
        for (int i = 1; i <= 120; i++)
        {
            long ts = recStart + i * f / 60;
            t.OnPresent(pid, ts, FrameSource.Dxgi, 0x1);
            t.OnPresent(pid, ts + f / 2000, FrameSource.KernelPresent, 0);
            t.OnPresent(pid, ts + f / 1000, FrameSource.KernelHistoryDetailed, 0);
        }
        t.EndRecording();
        var rec = t.TakeRecording()!;
        Assert.Equal(120, rec.CountBySource[(int)FrameSource.Dxgi]);
        Assert.Equal(120, rec.CountBySource[(int)FrameSource.KernelPresent]);
        var r = CountCheck.Evaluate(rec.Source, rec.Frames.Count, rec.CountBySource);
        Assert.Equal(CountCheckStatus.Ok, r.Status);
    }
}
