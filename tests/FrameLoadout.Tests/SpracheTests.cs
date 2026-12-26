using System;
using System.Globalization;
using System.IO;
using System.Linq;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using FrameLoadout.Sensors;
using FrameLoadout.UI;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Die Sprache gilt für das ganze Programm: Diese Tests laufen deshalb nie gleichzeitig mit anderen.</summary>
[CollectionDefinition("Sprache", DisableParallelization = true)]
public class SpracheSammlung;

/// <summary>Deutsch und Englisch: Auswahl, Zahlenformat, Meldungen, Ergebnisdatei. Alle anderen Tests laufen auf Deutsch.</summary>
[Collection("Sprache")]
public sealed class SpracheTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("frameloadout-test-").FullName;

    public SpracheTests() => Lang.Set("en");

    public void Dispose()
    {
        Lang.Set("de");
        Directory.Delete(_folder, true);
    }

    [Theory]
    [InlineData("", "de-DE", true)]
    [InlineData("", "de-AT", true)]
    [InlineData("", "de-CH", true)]
    [InlineData("", "en-US", false)]
    [InlineData("", "fr-FR", false)]     // jede andere Windows-Sprache: Englisch
    [InlineData(null, "de-AT", true)]
    [InlineData("de", "en-US", true)]    // eigene Auswahl geht vor
    [InlineData("en", "de-DE", false)]
    [InlineData(" EN ", "de-DE", false)]
    [InlineData("quatsch", "de-DE", true)]
    public void Sprache_folgt_der_Auswahl_sonst_Windows(string? setting, string windows, bool german) =>
        Assert.Equal(german, Lang.Resolve(setting, CultureInfo.GetCultureInfo(windows)));

    [Theory]
    [InlineData("de", "de")]
    [InlineData("EN", "en")]
    [InlineData("fr", "")]
    [InlineData(null, "")]
    public void Einstellung_laesst_nur_bekannte_Sprachen_zu(string? value, string expected)
    {
        var s = new AppSettings { Sprache = value! };
        s.Sanitize();
        Assert.Equal(expected, s.Sprache);
    }

    [Fact]
    public void Umschalten_meldet_sich_bei_den_Fenstern()
    {
        int changes = 0;
        void Count(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => changes++;
        Lang.Current.PropertyChanged += Count;
        Lang.Set("de");
        Lang.Set("de"); // keine Änderung, keine Meldung
        Lang.Set("en");
        Lang.Current.PropertyChanged -= Count;
        Assert.Equal(2, changes);
        Assert.Equal("yes", Lang.T("ja", "yes"));
    }

    [Fact]
    public void Offene_Fenster_wechseln_die_Sprache_ohne_Neustart()
    {
        string? before = null, after = null;
        var t = new System.Threading.Thread(() =>
        {
            var text = new System.Windows.Controls.TextBlock();
            var binding = (System.Windows.Data.Binding)new Tr("Messen", "Measure").ProvideValue(null!);
            text.SetBinding(System.Windows.Controls.TextBlock.TextProperty, binding);
            before = text.Text;
            Lang.Set("de");
            after = text.Text;
        });
        t.SetApartmentState(System.Threading.ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Equal("Measure", before);
        Assert.Equal("Messen", after);
    }

    [Fact]
    public void Gemerkte_Auswahl_wechselt_die_Sprache_eigene_Texte_nicht()
    {
        Assert.Equal("Stock", Lang.Choice("Werkszustand"));
        Assert.Equal("Off", Lang.Choice("Aus"));
        Assert.Equal("Mein eigener Text", Lang.Choice("Mein eigener Text"));
        Assert.Equal("", Lang.Choice(null));
        Lang.Set("de");
        Assert.Equal("Werkszustand", Lang.Choice("Stock"));
        Assert.Equal("DLSS Leistung", Lang.Choice("DLSS Performance"));
    }

    [Fact]
    public void Auswahlwerte_sind_in_beiden_Sprachen_eindeutig()
    {
        var all = Lang.AllChoices.ToList();
        Assert.Equal(all.Count, all.Select(x => x.De).Distinct().Count());
        Assert.Equal(all.Count, all.Select(x => x.En).Distinct().Count());
    }

    [Fact]
    public void Tasten_auf_Englisch()
    {
        Assert.Equal("Ctrl + Shift + F9", HotkeyDef.DisplayOf("Ctrl+Shift+F9"));
        Assert.Equal("Page Up", HotkeyDef.DisplayOf("PageUp"));
        Assert.Equal("none", HotkeyDef.DisplayOf(""));
        Assert.Equal("Ctrl+Shift+F9", HotkeyDef.Parse("Strg+Umschalt+F9")!.Value.ToStorage()); // gespeichert wird immer gleich
    }

    [Fact]
    public void Karte_in_der_Liste_auf_Englisch()
    {
        var item = new MeasurementListItem(new MeasurementEntry("a.json", new DateTime(2026, 12, 1, 11, 0, 0),
            "AMD Radeon RX 9070 XT", "Mein Spiel", 119.3, 88.1, 303.9, "Werkszustand", "AMD", "AMD"));
        Assert.Equal("Avg 119.3  ·  1% 88.1  ·  304 W", item.Stats);
        Assert.Equal("1 Dec 2026 · 11:00", item.When);
        Assert.EndsWith("reference card · Stock", item.Sub);
        Assert.Equal("No graphics card detected", new HardwareInfo().GpuDisplayName);
    }

    [Fact]
    public void Gegenprobe_auf_Englisch()
    {
        var c = new CountCheckResult(CountCheckStatus.Mismatch, 120, 60, 2);
        Assert.Equal("UNCERTAIN (120 counted, 60 at the graphics driver, ratio 2.00)", CountCheck.Describe(c));
        Assert.StartsWith("Count uncertain: 120 frames counted", CountCheck.Warning(c));
        Assert.Contains("1.5 s", MeasurementController.LongFrameWarning(1500));
    }

    private MeasurementResult Schreiben(string name)
    {
        var frames = Enumerable.Range(0, 300).Select(i => new FrameSample(i, i % 50 == 0 ? 20 : 10)).ToList();
        var r = new MeasurementResult
        {
            Start = new DateTime(2026, 12, 1, 11, 0, 0), DurationS = 3, ProcessName = "game.exe", Frames = frames,
            TxtPath = Path.Combine(_folder, name), Check = new CountCheckResult(CountCheckStatus.Ok, 300, 300, 1),
        };
        r.File.Hardware.Gpu = "NVIDIA GeForce RTX 3070";
        r.File.Hardware.GpuBoardPartner = "MSI";
        r.File.Hardware.GpuDriver = "621.40";
        r.File.Hardware.Cpu = "unbekannt";
        r.File.Hardware.VramTotalMb = 8192;
        r.File.Process.Name = "game.exe";
        r.File.Gpu.PowerAvgW = 200.5;
        r.File.Gpu.VramMaxMb = 6400;
        r.File.UserInfo = new UserInfoJson { Game = "My Game", Resolution = "2560x1440", Preset = "High", State = "Stock", Note = "x" };
        r.AfterburnerText = MeasurementController.AfterburnerBlock(r);
        MeasurementController.WriteText(r);
        return r;
    }

    [Fact]
    public void Textdatei_auf_Englisch_ohne_deutsche_Reste()
    {
        var r = Schreiben("en.txt");
        string text = File.ReadAllText(r.TxtPath);
        Assert.Contains("FRAME LOADOUT – MEASUREMENT", text);
        Assert.Contains("1 Dec 2026, 11:00:00", text);
        Assert.Contains("200.5 W average", text);
        Assert.Contains("NVIDIA GeForce RTX 3070 by MSI  (driver 621.40)", text);
        Assert.Contains("n/a", text);
        foreach (string word in new[] { "Bilder", "Schnitt", "Spitze", "Grafikkarte", "Treiber", "Uhr", "n. v.", "unbekannt", " von ", "Lüfter", "ä", "ö", "ü", "ß" })
            Assert.DoesNotContain(word, text);
    }

    [Fact]
    public void Afterburner_Block_ist_in_beiden_Sprachen_gleich()
    {
        var en = Schreiben("en.txt");
        Lang.Set("de");
        var de = Schreiben("de.txt");
        Assert.Equal(en.AfterburnerText, de.AfterburnerText);
        Assert.Equal(en.AfterburnerText, MeasurementList.ReadResultBlock(en.TxtPath));
        Assert.Contains("200,5 W im Schnitt", File.ReadAllText(de.TxtPath));
    }

    [Fact]
    public void Fehlende_Berechtigung_wird_auf_Englisch_erklaert() =>
        Assert.Contains("Performance Log Users", EtwSession.PermissionText);
}
