using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using FrameLoadout.Sensors;
using Xunit;
using Xunit.Abstractions;

namespace FrameLoadout.Tests;

/// <summary>Messung vor dem Spielstart, neue SwapChain mitten in der Messung, Messordner nicht beschreibbar.</summary>
public sealed class SonderfaelleTests : IDisposable
{
    private const int Pid = 4720;
    private static readonly long F = Stopwatch.Frequency;
    private readonly ITestOutputHelper _out;
    private readonly string _folder = Directory.CreateTempSubdirectory("FrameLoadout-Sonderfaelle").FullName;

    public SonderfaelleTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => Directory.Delete(_folder, true);

    // ---------- Sensorwerte nur aus der Zeit, in der das Spiel lief ----------

    /// <summary>Messung über 60 s, das Spiel liefert von gameFrom bis gameTo Bilder. Im Spiel 300 W, sonst 40 W.</summary>
    private static MeasurementResult Measure(double gameFrom, double gameTo)
    {
        long start = 1000 * F;
        var rec = new RecordingBuffer { Pid = Pid, StartTs = start, EndTs = start + 60 * F };
        for (int i = 0; gameFrom + i * 0.01 <= gameTo; i++) rec.Frames.Add(new FrameSample(start + (long)((gameFrom + i * 0.01) * F), 10));
        var trace = new List<SensorSample>();
        for (int i = -4; i < 250; i++)
        {
            double s = i * 0.25 + 0.1;
            trace.Add(new SensorSample { Ts = start + (long)(s * F), GpuPowerW = s >= gameFrom && s <= gameTo ? 300 : 40 });
        }
        var r = new MeasurementResult { Start = new DateTime(2026, 12, 28, 12, 0, 0), DurationS = 60, Frames = rec.Frames };
        MeasurementController.TakeSensors(r, rec, trace);
        r.File = MeasurementSummary.Build(r, new HardwareInfo(), new AppSettings());
        return r;
    }

    [Theory]
    [InlineData(20, 60)] // vor dem Spiel gestartet
    [InlineData(0, 30)]  // nach dem Spiel gestoppt
    [InlineData(10, 40)] // beides
    public void Watt_nur_aus_der_Zeit_mit_Spiel(double from, double to)
    {
        var r = Measure(from, to);
        _out.WriteLine($"{r.File.Gpu.PowerAvgW} W, {r.File.FpsPerWatt} FPS/W");
        Assert.Equal(300, r.File.Gpu.PowerAvgW);
        Assert.Equal(0.333, r.File.FpsPerWatt);
        string sec = (60 - (to - from)).ToString("0.0", Lang.Culture);
        Assert.Contains(r.File.Warnings, w => w.Contains(sec + " s"));
    }

    [Fact]
    public void Spiel_laeuft_durch_dann_zaehlen_alle_Sensorwerte()
    {
        var r = Measure(0.3, 59.7); // kleine Lücken am Rand sind normal
        Assert.Equal(240, r.Sensors.Count);
        Assert.Empty(r.File.Warnings);
    }

    [Fact]
    public void Ohne_Bilder_bleiben_die_Sensorwerte_der_ganzen_Messung()
    {
        var r = Measure(1, 0);
        Assert.Empty(r.Frames);
        Assert.Equal(240, r.Sensors.Count);
        Assert.Single(r.File.Warnings);
    }

    // ---------- Neue SwapChain mitten in der Messung ----------

    [Theory]
    [InlineData(1UL, 300, nameof(FrameSource.Dxgi))]  // Vergleich: gleiche SwapChain
    [InlineData(2UL, 0, nameof(FrameSource.Dxgi))]
    [InlineData(2UL, 300, nameof(FrameSource.Dxgi))]
    [InlineData(2UL, 1400, nameof(FrameSource.Dxgi))]
    [InlineData(2UL, 3000, nameof(FrameSource.Dxgi))]
    [InlineData(2UL, 40_000, nameof(FrameSource.Dxgi))] // langes Laden: alte Datenströme werden zwischendurch aufgeräumt
    [InlineData(2UL, 300, nameof(FrameSource.D3D9))]
    public void Neue_SwapChain_kein_Bild_fehlt(ulong second, int hangMs, string sourceName)
    {
        var source = Enum.Parse<FrameSource>(sourceName);
        var t = new PresentTracker();
        long ts = Stopwatch.GetTimestamp() - 2 * F, next = ts;
        void Frame(ulong ctx, long at, FrameSource src)
        {
            while (next < at) { t.Update(Pid, true, next); next += F / 5; } // Auswahl läuft alle 200 ms
            t.OnPresent(Pid, at, src, ctx);
        }
        while (ts < Stopwatch.GetTimestamp()) { ts += F / 100; Frame(1, ts, source); }
        t.StartRecording();
        for (int i = 0; i < 300; i++) { ts += F / 100; Frame(1, ts, source); }
        ts += hangMs * F / 1000;
        for (int i = 0; i < 300; i++) { ts += F / 100; Frame(second, ts, source); }
        t.Update(Pid, true, ts + 1);
        var frames = t.TakeRecording()!.Frames;

        _out.WriteLine($"{frames.Count} Bilder, längstes {frames.Max(x => x.Ms):0.0} ms");
        Assert.InRange(frames.Count, 599, 600);
        Assert.InRange(frames.Max(x => x.Ms), hangMs + 9.9, hangMs + 10.1);
        for (int i = 1; i < frames.Count; i++) // lückenlos und nichts doppelt
            Assert.Equal((frames[i].Ts - frames[i - 1].Ts) * 1000.0 / F, frames[i].Ms, 0.001);
    }

    [Fact]
    public void Nach_dem_Ende_der_Messung_kommt_kein_Bild_mehr_dazu()
    {
        var t = new PresentTracker();
        long ts = Stopwatch.GetTimestamp() - F;
        for (int i = 0; i < 90; i++) { ts += F / 100; t.OnPresent(Pid, ts, FrameSource.Dxgi, 1); }
        t.Update(Pid, true, ts);
        long start = t.StartRecording();
        t.OnPresent(Pid, start + 1, FrameSource.Dxgi, 1);
        t.EndRecording();
        long end = Stopwatch.GetTimestamp();
        for (int i = 0; i < 200; i++) t.OnPresent(Pid, end + 1 + i * F / 100, FrameSource.Dxgi, 2);
        t.Update(Pid, true, end + 2 * F);
        Assert.Single(t.TakeRecording()!.Frames);
    }

    // ---------- Messordner nicht beschreibbar ----------

    private static MeasurementResult Save(string folder, string fallback)
    {
        var settings = new AppSettings { Messordner = folder };
        var r = new MeasurementResult { Start = new DateTime(2026, 12, 28, 12, 0, 0), DurationS = 1, ProcessName = "spiel.exe" };
        for (int i = 0; i < 200; i++) r.Frames.Add(new FrameSample(i * F / 100, 10));
        r.File = MeasurementSummary.Build(r, new HardwareInfo(), settings);
        ResultFiles.Write(r, settings.MeasurementFolderFull, fallback);
        return r;
    }

    [Fact]
    public void Gesperrter_Messordner_dann_in_Dokumente_und_in_der_Liste()
    {
        string blocked = Path.Combine(_folder, "datei");
        File.WriteAllText(blocked, "x"); // unter einer Datei lässt sich kein Ordner anlegen
        string fallback = Path.Combine(_folder, "ersatz");
        var r = Save(Path.Combine(blocked, "Messungen"), fallback);

        Assert.All(new[] { r.JsonPath, r.CsvPath, r.TxtPath }, p => { Assert.StartsWith(fallback, p); Assert.True(File.Exists(p)); });
        const string note = @"Frame Loadout\Messungen";
        Assert.Contains(r.File.Warnings, w => w.Contains(note));
        Assert.Contains(note, File.ReadAllText(r.TxtPath));
        // Ergebnisse werden geteilt: kein Pfad mit dem Windows-Benutzernamen
        Assert.All(new[] { r.JsonPath, r.CsvPath, r.TxtPath }, p => Assert.DoesNotContain(@":\", File.ReadAllText(p)));
        var entry = Assert.Single(MeasurementList.Read([Path.Combine(blocked, "Messungen"), fallback]));
        Assert.Equal(r.JsonPath, entry.FullPath);
    }

    [Fact]
    public void Halb_geschriebene_Messung_bleibt_nicht_liegen()
    {
        string normal = Path.Combine(_folder, "normal"), fallback = Path.Combine(_folder, "ersatz");
        string json = Save(normal, fallback).JsonPath;
        foreach (string f in Directory.GetFiles(normal)) File.Delete(f);
        Directory.CreateDirectory(json); // CSV klappt noch, die JSON-Datei nicht mehr
        Save(normal, fallback);
        Assert.Empty(Directory.GetFiles(normal));
        Assert.Equal(4, Directory.GetFiles(fallback).Length); // JSON, CSV, TXT, Benchmark.hml
    }

    [Fact]
    public void Normaler_Messordner_bleibt_wie_bisher()
    {
        string normal = Path.Combine(_folder, "normal"), fallback = Path.Combine(_folder, "ersatz");
        var r = Save(normal, fallback);
        Assert.StartsWith(normal, r.JsonPath);
        Assert.DoesNotContain(r.File.Warnings, w => w.Contains(@"Frame Loadout\Messungen"));
        Assert.False(Directory.Exists(fallback));
        Assert.Single(MeasurementList.Read([normal, fallback]));
        // derselbe Ordner in verschiedenen Schreibweisen: nicht doppelt
        Assert.Single(MeasurementList.Read([normal, normal + @"\", normal.Replace('\\', '/')]));
    }

    [Fact]
    public void Ordner_Knopf_oeffnet_den_Ersatzordner_wenn_der_Messordner_schreibgeschuetzt_ist()
    {
        string normal = Path.Combine(_folder, "normal"), fallback = Path.Combine(_folder, "ersatz");
        var info = Directory.CreateDirectory(normal);
        var acl = info.GetAccessControl();
        var deny = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        acl.AddAccessRule(deny);
        info.SetAccessControl(acl);
        try
        {
            Assert.Equal(normal, ResultFiles.FolderToOpen(normal, fallback)); // es gibt noch keinen Ersatzordner
            var r = Save(normal, fallback);
            Assert.StartsWith(fallback, r.JsonPath);
            Assert.Equal(fallback, ResultFiles.FolderToOpen(normal, fallback));
        }
        finally
        {
            acl.RemoveAccessRule(deny);
            info.SetAccessControl(acl);
        }
    }

    [Fact]
    public void Ordner_Knopf_oeffnet_einen_neuen_leeren_Messordner()
    {
        string neu = Path.Combine(_folder, "neu"), fallback = Path.Combine(_folder, "ersatz");
        Save(fallback, fallback); // ältere Messung im Ersatzordner
        Assert.Equal(neu, ResultFiles.FolderToOpen(neu, fallback));
        Assert.Empty(Directory.GetFileSystemEntries(neu)); // angelegt, und von der Schreibprobe bleibt nichts übrig
    }
}
