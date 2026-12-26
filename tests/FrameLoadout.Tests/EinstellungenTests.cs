using System.Windows.Input;
using FrameLoadout.UI;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Prüft Einstellungen und Tasten: kaputte Werte werden abgefangen, gute bleiben erhalten.</summary>
public class EinstellungenTests
{
    [Fact]
    public void Unsinnige_Werte_werden_auf_erlaubte_Grenzen_gesetzt()
    {
        var s = new AppSettings
        {
            OverlayDeckkraft = 150,
            OverlayGroesse = 9,
            OverlayEcke = "Quatsch",
            OverlayFreiX = double.NaN,
            OverlayFreiY = 2,
            OverlayGraphSkalaMs = double.NaN,
            AbfrageIntervallMs = 1,
            FesteMessdauerSekunden = -5,
            Messordner = "  ",
        };
        s.Sanitize();
        Assert.Equal(100, s.OverlayDeckkraft);
        Assert.Equal(2.5, s.OverlayGroesse);
        Assert.Equal("ObenLinks", s.OverlayEcke);
        Assert.Equal(0.5, s.OverlayFreiX);
        Assert.Equal(1, s.OverlayFreiY);
        Assert.Equal(50, s.OverlayGraphSkalaMs);
        Assert.Equal(100, s.AbfrageIntervallMs);
        Assert.Equal(0, s.FesteMessdauerSekunden);
        Assert.Equal("Messungen", s.Messordner);
    }

    [Fact]
    public void Gute_Werte_bleiben_unveraendert()
    {
        var s = new AppSettings
        {
            OverlayDeckkraft = 60, OverlayGroesse = 1.2, OverlayEcke = "UntenMitte", OverlayFreiX = 0.25, OverlayFreiY = 0.75,
            OverlayGraphSkalaMs = 33, AbfrageIntervallMs = 500, FesteMessdauerSekunden = 60, Messordner = "Messungen",
        };
        s.Sanitize();
        Assert.Equal(60, s.OverlayDeckkraft);
        Assert.Equal(1.2, s.OverlayGroesse);
        Assert.Equal("UntenMitte", s.OverlayEcke);
        Assert.Equal(0.25, s.OverlayFreiX);
        Assert.Equal(0.75, s.OverlayFreiY);
        Assert.Equal(33, s.OverlayGraphSkalaMs);
        Assert.Equal(500, s.AbfrageIntervallMs);
        Assert.Equal(60, s.FesteMessdauerSekunden);
    }

    [Fact]
    public void Deckkraft_darf_bis_ganz_durchsichtig_gehen()
    {
        var s = new AppSettings { OverlayDeckkraft = -20 };
        s.Sanitize();
        Assert.Equal(0, s.OverlayDeckkraft);
    }

    [Fact]
    public void Alle_zehn_Plaetze_fuer_das_Overlay_sind_erlaubt()
    {
        Assert.Equal(10, AppSettings.OverlayLagen.Length);
        foreach (string platz in AppSettings.OverlayLagen)
        {
            var s = new AppSettings { OverlayEcke = platz };
            s.Sanitize();
            Assert.Equal(platz, s.OverlayEcke);
        }
    }

    [Fact]
    public void Overlay_liegt_ohne_Angabe_auf_dem_Hauptbildschirm()
    {
        Assert.Equal("", new AppSettings().OverlayBildschirm);
        var s = new AppSettings { OverlayBildschirm = null! }; // z. B. "null" in einer von Hand geänderten Datei
        s.Sanitize();
        Assert.Equal("", s.OverlayBildschirm);

        s.OverlayBildschirm = @"  \\.\DISPLAY3 ";
        s.Sanitize();
        Assert.Equal(@"\\.\DISPLAY3", s.OverlayBildschirm);
    }

    [Fact]
    public void Standard_Tasten_sind_die_auf_dem_Ziffernblock()
    {
        var s = new AppSettings();
        Assert.Equal("Num /", HotkeyDef.DisplayOf(s.TasteOverlay));
        Assert.Equal("Num *", HotkeyDef.DisplayOf(s.TasteMessung));
    }

    [Fact]
    public void Tastenkombination_lesen_speichern_und_anzeigen()
    {
        var t = HotkeyDef.Parse("Ctrl+Shift+F9")!.Value;
        Assert.Equal(Key.F9, t.Key);
        Assert.Equal(ModifierKeys.Control | ModifierKeys.Shift, t.Modifiers);
        Assert.Equal("Ctrl+Shift+F9", t.ToStorage());
        Assert.Equal("Strg + Umschalt + F9", t.Display());
        Assert.Equal(2u | 4u, t.Win32Modifiers);           // Windows-Kennzahlen: Strg = 2, Umschalt = 4
        Assert.Equal(t, HotkeyDef.Parse("strg + umschalt + f9")); // deutsche Schreibweise, Groß/Klein egal
        Assert.Equal(t, HotkeyDef.Parse(t.ToStorage()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl")]
    [InlineData("GibtEsNicht")]
    public void Ungueltige_Taste_ergibt_keine(string? text)
    {
        Assert.Null(HotkeyDef.Parse(text));
        Assert.Equal("keine", HotkeyDef.DisplayOf(text));
    }

    [Theory]
    [InlineData("Divide", "Num /")]
    [InlineData("Multiply", "Num *")]
    [InlineData("NumPad5", "Num 5")]
    [InlineData("D7", "7")]
    [InlineData("Alt+Home", "Alt + Pos1")]
    [InlineData("Win+PageDown", "Win + Bild ab")]
    public void Tasten_werden_verstaendlich_angezeigt(string gespeichert, string anzeige)
    {
        Assert.Equal(anzeige, HotkeyDef.DisplayOf(gespeichert));
    }

    // Tastenabfrage für Spiele, die Windows-Tastenkürzel blockieren: virtuelle Codes Umschalt 0x10, Strg 0x11, Alt 0x12, Win 0x5B
    [Theory]
    [InlineData(0u, new int[0], true)]                 // Num / allein
    [InlineData(0u, new[] { 0x11 }, false)]            // Strg + Num / ist eine andere Kombination
    [InlineData(6u, new[] { 0x11, 0x10 }, true)]       // Strg + Umschalt verlangt und gedrückt
    [InlineData(6u, new[] { 0x11 }, false)]            // Umschalt fehlt
    [InlineData(2u, new[] { 0x11, 0x12 }, false)]      // Alt zu viel
    [InlineData(8u, new[] { 0x5B }, true)]             // linke Win-Taste
    public void Tastenabfrage_prueft_genau_die_Zusatztasten(uint wanted, int[] down, bool expected) =>
        Assert.Equal(expected, HotkeyManager.ModifiersMatch(wanted, vk => System.Array.IndexOf(down, vk) >= 0));

    [Fact]
    public void Ein_Tastendruck_loest_nur_einmal_aus()
    {
        Assert.True(HotkeyManager.ShouldFire(0, 5_000));        // erstes Mal
        Assert.False(HotkeyManager.ShouldFire(5_000, 5_030));   // zweiter Weg meldet denselben Druck
        Assert.False(HotkeyManager.ShouldFire(5_000, 5_399));
        Assert.True(HotkeyManager.ShouldFire(5_000, 5_400));    // neuer Druck
    }

    [Fact]
    public void Spielname_wird_pro_Programmdatei_gemerkt()
    {
        var last = new LastInputs();
        Assert.Equal("re9", last.GameFor("re9.exe"));          // noch nichts gemerkt: Dateiname
        Assert.Equal("", last.GameFor(null));

        last.RememberGame("re9.exe", null, "  Resident Evil - Requiem ");
        Assert.Equal("Resident Evil - Requiem", last.GameFor("re9.exe"));
        Assert.Equal("Resident Evil - Requiem", last.GameFor("RE9.EXE")); // Groß/Klein egal
        Assert.Equal("Cyberpunk2077", last.GameFor("Cyberpunk2077.exe")); // anderes Spiel unberührt

        last.RememberGame("re9.exe", null, "");                  // leeres Feld löscht nichts
        Assert.Equal("Resident Evil - Requiem", last.GameFor("re9.exe"));

        last.RememberGame("re9.exe", null, "re9");               // zurück auf den Dateinamen
        Assert.Equal("re9", last.GameFor("re9.exe"));
        Assert.Empty(last.SpielNamen!);
    }

    [Fact]
    public void Gleiche_Dateinamen_werden_ueber_den_Produktnamen_unterschieden()
    {
        var last = new LastInputs();
        last.RememberGame("Game.exe", "Spiel A", "Spiel A – Remastered");
        last.RememberGame("Game.exe", "Spiel B", "Spiel B");
        Assert.Equal("Spiel A – Remastered", last.GameFor("Game.exe", "Spiel A"));
        Assert.Equal("Spiel B", last.GameFor("Game.exe", "spiel b"));      // Groß/Klein egal
        Assert.Equal("Game", last.GameFor("Game.exe", "Spiel C"));         // unbekannt: Dateiname
        Assert.Equal("Game", last.GameFor("Game.exe"));                     // ohne Produktname kein Treffer
    }

    [Fact]
    public void Alter_Eintrag_nur_mit_Dateinamen_gilt_weiter()
    {
        var last = new LastInputs { SpielNamen = new() { ["re9"] = "Resident Evil - Requiem" } };
        Assert.Equal("Resident Evil - Requiem", last.GameFor("re9.exe", "RESIDENT EVIL requiem"));

        // Eintrag mit Produktname geht vor
        Assert.Equal("Resident Evil Requiem", last.SetGame("re9.exe", "RESIDENT EVIL requiem", "Resident Evil Requiem", out bool ok));
        Assert.True(ok);
        Assert.Equal("Resident Evil Requiem", last.GameFor("re9.exe", "RESIDENT EVIL requiem"));

        // null löscht beide
        Assert.Null(last.SetGame("re9.exe", "RESIDENT EVIL requiem", null, out ok));
        Assert.True(ok);
        Assert.Empty(last.SpielNamen!);
    }

    [Fact]
    public void Gemerkte_Spielnamen_ueberstehen_Speichern_und_Laden()
    {
        var s = new AppSettings();
        s.LetzteAngaben.RememberGame("re9.exe", null, "Resident Evil - Requiem");
        string json = System.Text.Json.JsonSerializer.Serialize(s);
        var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
        back.Sanitize();
        Assert.Equal("Resident Evil - Requiem", back.LetzteAngaben.GameFor("re9.exe"));
    }

    [Fact]
    public void Kommazahlen_Vergleich_fuer_den_Graphen()
    {
        Assert.True(GraphLayer.Same(50, 50));
        Assert.True(GraphLayer.Same(0.1 + 0.2, 0.3)); // Rechen-Rundung zählt nicht als Unterschied
        Assert.False(GraphLayer.Same(50, 50.001));
    }
}
