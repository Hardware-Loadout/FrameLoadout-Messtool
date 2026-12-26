using FrameLoadout.Sensors;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Kartenhersteller und Modellnummer aus der PCI-Kennung von Windows.</summary>
public class GpuBoardTests
{
    [Theory]
    // Kennung einer RTX 3070 Gaming X Trio von MSI
    [InlineData(@"PCI\VEN_10DE&DEV_2484&SUBSYS_39031462&REV_A1\4&22F77229&0&0008", "10DE:2484", "1462:3903", "MSI")]
    [InlineData(@"pci\ven_1002&dev_7550&subsys_24171da2&rev_c0\6&1", "1002:7550", "1DA2:2417", "Sapphire")]
    [InlineData(@"PCI\VEN_10DE&DEV_2684&SUBSYS_165B10DE&REV_A1\x", "10DE:2684", "10DE:165B", "NVIDIA")]
    [InlineData(@"PCI\VEN_1002&DEV_7550&SUBSYS_0E3E1EAE&REV_C0\x", "1002:7550", "1EAE:0E3E", "XFX")]
    [InlineData(@"PCI\VEN_10DE&DEV_2484&SUBSYS_1234ABCD&REV_A1\x", "10DE:2484", "ABCD:1234", null)] // unbekannter Hersteller
    public void Kennung_wird_richtig_gelesen(string id, string pci, string subsystem, string? partner)
    {
        var i = GpuBoard.Parse(id)!;
        Assert.Equal(pci, i.PciId);
        Assert.Equal(subsystem, i.SubsystemId);
        Assert.Equal(partner, i.Partner);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"ROOT\BasicDisplay\0000")]
    [InlineData(@"PCI\VEN_10DE&DEV_2484")]
    public void Ohne_Kennung_kein_Ergebnis(string? id) => Assert.Null(GpuBoard.Parse(id));

    [Fact]
    public void Ohne_Kartenhersteller_bleibt_die_Modellnummer_leer()
    {
        var i = GpuBoard.Parse(@"PCI\VEN_8086&DEV_4680&SUBSYS_00000000&REV_0C\3")!;
        Assert.Equal("8086:4680", i.PciId);
        Assert.Equal("", i.SubsystemId);
        Assert.Null(i.Partner);
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3070", "NVIDIA", "MSI", "NVIDIA GeForce RTX 3070 · MSI")]
    [InlineData("NVIDIA GeForce RTX 4090", "NVIDIA", "NVIDIA", "NVIDIA GeForce RTX 4090 · Founders Edition")]
    [InlineData("AMD Radeon RX 9070 XT", "AMD", "AMD", "AMD Radeon RX 9070 XT · Referenzkarte")]
    [InlineData("AMD Radeon RX 9070 XT", "AMD", "Sapphire", "AMD Radeon RX 9070 XT · Sapphire")]
    [InlineData("NVIDIA GeForce RTX 3070", "NVIDIA", null, "NVIDIA GeForce RTX 3070")] // alte Messung / unbekannt
    public void Anzeige_mit_Kartenhersteller(string gpu, string vendor, string? partner, string expected) =>
        Assert.Equal(expected, HardwareInfo.DisplayName(gpu, vendor, partner));

    [Theory]
    [InlineData("GeForce RTX™ 3070 GAMING X TRIO", "MSI", "MSI GeForce RTX™ 3070 GAMING X TRIO")]
    [InlineData("MSI GeForce RTX 3070 GAMING X TRIO", "MSI", "MSI GeForce RTX 3070 GAMING X TRIO")]   // schon drin
    [InlineData("msi rtx 3070 gaming x trio", "MSI", "msi rtx 3070 gaming x trio")]                   // Groß/Klein egal
    [InlineData("  RX 9070 XT   Pulse \t", "Sapphire", "Sapphire RX 9070 XT Pulse")]                   // Leerzeichen
    [InlineData("RX 9070\tXT", "Sapphire", "Sapphire RX 9070 XT")]                                       // Tabulator dazwischen
    [InlineData("Galax RTX 4070 EX", "KFA2/Galax", "Galax RTX 4070 EX")]
    [InlineData("RTX 4070 EX", "KFA2/Galax", "KFA2 RTX 4070 EX")]
    [InlineData("RTX 3070 <b>X</b>", null, "RTX 3070 bX/b")]                                          // keine Spitzklammern
    public void Kartenname_wird_gesaeubert(string name, string? partner, string expected) =>
        Assert.Equal(expected, CardNames.Clean(name, partner));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("x")]
    public void Unbrauchbarer_Kartenname(string? name) => Assert.Null(CardNames.Clean(name, "MSI"));

    [Fact]
    public void Kartenname_wird_pro_Karte_gemerkt()
    {
        var names = new System.Collections.Generic.Dictionary<string, string>();
        Assert.Equal("MSI GeForce RTX 3070 GAMING X TRIO",
            CardNames.Set(names, "10de:2484", "1462:3903", "GeForce RTX 3070 GAMING X TRIO", out bool ok));
        Assert.True(ok);
        Assert.Equal("MSI GeForce RTX 3070 GAMING X TRIO", CardNames.Get(names, "10DE:2484", "1462:3903"));
        Assert.Null(CardNames.Get(names, "10DE:2484", "1043:87C1"));   // andere 3070 (ASUS)
        Assert.Null(CardNames.Set(names, "10DE:2484", "", "Name", out ok));  // ohne Modell nicht möglich
        Assert.False(ok);
        Assert.Null(CardNames.Set(names, "10DE:2484", "1462:3903", "", out ok)); // leer = löschen
        Assert.True(ok);
        Assert.Empty(names);
    }

    [Fact]
    public void Kaputte_Kartennamen_in_den_Einstellungen_werden_entfernt()
    {
        var s = new AppSettings();
        s.KartenNamen["10DE:2484/1462:3903"] = " MSI  RTX 3070 ";
        s.KartenNamen["Quatsch"] = "MSI RTX 3070";
        s.KartenNamen["10DE:2484/1043:87C1"] = "";
        s.KartenNamen = s.KartenNamen; // wie aus einstellungen.json gelesen
        s.Sanitize();
        Assert.Single(s.KartenNamen);
        Assert.Equal("MSI RTX 3070", s.KartenNamen["10DE:2484/1462:3903"]);
    }

    [Fact]
    public void Anzeige_nimmt_den_genauen_Namen_zuerst()
    {
        var hw = new HardwareInfo { GpuName = "NVIDIA GeForce RTX 3070", GpuVendor = "NVIDIA", GpuBoardPartner = "MSI" };
        Assert.Equal("NVIDIA GeForce RTX 3070 · MSI", hw.GpuDisplayName);
        hw.GpuBoardName = "MSI GeForce RTX 3070 GAMING X TRIO";
        Assert.Equal("MSI GeForce RTX 3070 GAMING X TRIO", hw.GpuDisplayName);
    }

    [Fact]
    public void Produktname_wird_aus_der_laufenden_Datei_gelesen()
    {
        // eigener Testprozess: hat immer Dateieigenschaften
        var (product, _) = FrameLoadout.Measurement.GameHints.Read(System.Environment.ProcessId);
        Assert.False(string.IsNullOrWhiteSpace(product));
        Assert.Equal((null, null), FrameLoadout.Measurement.GameHints.Read(0));
    }

    [Theory]
    [InlineData("  RESIDENT   EVIL\trequiem ", "RESIDENT EVIL requiem")]
    [InlineData("\u0001", null)]
    [InlineData(null, null)]
    public void Spielhinweis_wird_gesaeubert(string? text, string? expected) =>
        Assert.Equal(expected, FrameLoadout.Measurement.GameHints.Clean(text));

    [Fact]
    public void Chip_Hersteller_aus_dem_Namen()
    {
        Assert.Equal("10DE", GpuBoard.VendorTag("NVIDIA"));
        Assert.Equal("1002", GpuBoard.VendorTag("AMD"));
        Assert.Null(GpuBoard.VendorTag(""));
    }
}
