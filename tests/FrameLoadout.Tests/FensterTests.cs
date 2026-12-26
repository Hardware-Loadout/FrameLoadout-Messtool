using System;
using System.IO;
using System.Linq;
using FrameLoadout.Measurement;
using FrameLoadout.Native;
using FrameLoadout.UI;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Hauptfenster: Liste der Messungen, Balken, Speicher aufräumen.</summary>
public sealed class FensterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("frameloadout-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    private void Datei(string name, string text) => File.WriteAllText(Path.Combine(_folder, name), text);

    private static string Messung(string time, string proc, string? game) =>
        "{\"program\":\"Frame Loadout\",\"date\":\"2026-12-01\",\"startTime\":\"" + time + "\"," +
        "\"hardware\":{\"gpu\":\"AMD Radeon RX 9070 XT\",\"gpuVendor\":\"AMD\",\"gpuBoardPartner\":\"XFX\"}," +
        "\"process\":{\"name\":\"" + proc + "\"},\"userInfo\":{\"game\":" + (game == null ? "null" : "\"" + game + "\"") + "}," +
        "\"fps\":{\"displayed\":{\"avg\":119.3,\"low1\":88.1}},\"gpu\":{\"powerAvgW\":303.9}}";

    [Fact]
    public void Liste_neueste_zuerst_und_nur_eigene_Messungen()
    {
        Datei("2026-12-01_10-00-00_a.json", Messung("10:00:00", "spiel.exe", null));
        Datei("2026-12-01_11-00-00_b.json", Messung("11:00:00", "spiel.exe", "Mein Spiel"));
        Datei("2026-12-01_12-00-00_kaputt.json", "{ das ist kein JSON");
        Datei("2026-12-01_13-00-00_fremd.json", "{\"program\":\"Anderes\"}");
        Datei("2026-12-01_14-00-00_c.txt", "keine JSON-Datei");

        var list = MeasurementList.Read(_folder);

        Assert.Equal(new[] { "Mein Spiel", "spiel" }, list.Select(x => x.Game));
        Assert.Equal(119.3, list[0].AvgFps);
        Assert.Equal(new DateTime(2026, 12, 1, 11, 0, 0), list[0].Start);
        Assert.Single(MeasurementList.Read(_folder, 1));
    }

    [Fact]
    public void Kopieren_liefert_genau_den_Block_der_Messung()
    {
        var frames = Enumerable.Range(0, 300).Select(i => new FrameLoadout.Frames.FrameSample(i, i % 50 == 0 ? 20 : 10)).ToList();
        var r = new MeasurementResult
        {
            Start = new DateTime(2026, 12, 1, 11, 0, 0), DurationS = 3, ProcessName = "spiel.exe", Frames = frames,
            TxtPath = Path.Combine(_folder, "messung.txt"),
        };
        r.File.Gpu.PowerAvgW = 200;
        r.File.Gpu.VoltAvgMv = 900;
        r.AfterburnerText = MeasurementController.AfterburnerBlock(r);
        MeasurementController.WriteText(r);

        Assert.Equal(r.AfterburnerText, MeasurementList.ReadResultBlock(r.TxtPath));
        Assert.Contains("GPU voltage average", r.AfterburnerText);
    }

    [Theory]
    [InlineData(@"Messung gespeichert: C:\Users\Max\FL\a.json", @"C:\Users\Max", @"Messung gespeichert: %USERPROFILE%\FL\a.json")]
    [InlineData(@"Fehler in c:\users\max\x", @"C:\Users\Max", @"Fehler in %USERPROFILE%\x")]
    [InlineData(@"in C:\Users\Eva Muster\Desktop\FL", @"C:\Users\Max", @"in C:\Users\***\Desktop\FL")]   // anderes Konto
    [InlineData(@"in C:\Users\Public\FL", @"C:\Users\Max", @"in C:\Users\Public\FL")]
    [InlineData("ohne Ordner", @"C:\Users\Max", "ohne Ordner")]
    [InlineData("kein Benutzerordner", "", "kein Benutzerordner")]
    public void Protokoll_verraet_den_Benutzernamen_nicht(string text, string ordner, string erwartet) =>
        Assert.Equal(erwartet, Log.HideUserFolder(text, ordner));

    [Fact]
    public void Kopieren_ohne_Werte_liefert_nichts()
    {
        Datei("leer.txt", "FRAME LOADOUT\r\nKeine Bilder erfasst\r\n");
        Assert.Null(MeasurementList.ReadResultBlock(Path.Combine(_folder, "leer.txt")));
        Assert.Null(MeasurementList.ReadResultBlock(Path.Combine(_folder, "gibt-es-nicht.txt")));
    }

    [Fact]
    public void Liste_ohne_Ordner_ist_leer() => Assert.Empty(MeasurementList.Read(Path.Combine(_folder, "gibt-es-nicht")));

    [Fact]
    public void Karte_zeigt_die_wichtigsten_Werte()
    {
        Datei("2026-12-01_11-00-00_b.json", Messung("11:00:00", "spiel.exe", "Mein Spiel"));
        var item = new MeasurementListItem(MeasurementList.Read(_folder)[0]);
        Assert.Equal("Ø 119,3  ·  1 % 88,1  ·  304 W", item.Stats);
        Assert.Equal("01.12.2026 · 11:00", item.When);
        Assert.Contains("XFX", item.Sub);
    }

    [Theory]
    [InlineData(false, 10, false, false, true)]
    [InlineData(false, 9, false, false, false)]   // noch zu kurz im Hintergrund
    [InlineData(true, 60, false, false, false)]   // Fenster offen
    [InlineData(false, 60, true, false, false)]   // nie während einer Messung
    [InlineData(false, 60, false, true, false)]   // nur einmal je Hintergrund-Phase
    public void Speicher_aufraeumen_nur_im_Hintergrund(bool shown, double seconds, bool measuring, bool trimmed, bool expected) =>
        Assert.Equal(expected, MemoryTrim.ShouldTrim(shown, seconds, measuring, trimmed));

    [Theory]
    [InlineData(null, 100, 40, 0)]
    [InlineData(0.0, 100, 40, 0)]
    [InlineData(50.0, 100, 40, 20)]
    [InlineData(100.0, 100, 40, 40)]
    [InlineData(250.0, 100, 40, 40)]
    [InlineData(-5.0, 100, 40, 0)]
    [InlineData(10.0, 0, 40, 0)]
    public void Balken_leuchtende_Stuecke(double? value, double max, int count, int expected) =>
        Assert.Equal(expected, SegmentBar.LitCount(value, max, count));
}
