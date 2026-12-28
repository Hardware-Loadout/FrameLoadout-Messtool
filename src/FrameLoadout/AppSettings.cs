using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrameLoadout;

/// <summary>Zuletzt eingetragene Angaben im Fenster nach der Messung (werden vorausgefüllt).</summary>
public sealed class LastInputs
{
    public string? Aufloesung { get; set; }
    public string? Preset { get; set; }
    public string? Upscaling { get; set; }
    public string? FrameGen { get; set; }
    public string? FrameGenTool { get; set; }
    public string? Zustand { get; set; }

    /// <summary>
    /// Spielname je Programmdatei und Produktname, z. B. "re9|resident evil requiem" → "Resident Evil - Requiem".
    /// Der Produktname gehört dazu, weil viele Spiele gleich heißende Dateien haben (Game.exe, …-Shipping.exe).
    /// Ältere Einträge ohne Produktname (nur "re9") gelten weiter als Rückfall.
    /// Einmal im Fenster nach der Messung eingetragen, steht der Name beim nächsten Mal schon drin.
    /// </summary>
    public Dictionary<string, string>? SpielNamen { get; set; }

    public const int MaxSpielNamen = 200;
    public const int MaxSpielNameLaenge = 120;

    private static string ExeKey(string? processName) =>
        string.IsNullOrWhiteSpace(processName) ? "" : Path.GetFileNameWithoutExtension(processName.Trim()).ToLowerInvariant();

    /// <summary>Schlüssel aus Programmdatei und Produktname (ohne Produktname nur die Datei).</summary>
    internal static string GameKey(string? processName, string? productName)
    {
        string exe = ExeKey(processName);
        if (exe.Length == 0) return "";
        string product = (productName ?? "").Trim().ToLowerInvariant();
        return product.Length == 0 ? exe : exe + "|" + product;
    }

    /// <summary>Gemerkter Spielname oder null.</summary>
    public string? KnownGame(string? processName, string? productName = null)
    {
        if (SpielNamen == null) return null;
        string key = GameKey(processName, productName);
        if (key.Length == 0) return null;
        if (SpielNamen.TryGetValue(key, out string? name) && !string.IsNullOrWhiteSpace(name)) return name;
        // Rückfall: Eintrag nur mit Dateinamen (aus älteren Versionen)
        return SpielNamen.TryGetValue(ExeKey(processName), out name) && !string.IsNullOrWhiteSpace(name) ? name : null;
    }

    /// <summary>Vorschlag für das Feld „Spiel“: gemerkter Name, sonst der Name der Programmdatei.</summary>
    public string GameFor(string? processName, string? productName = null)
    {
        if (ExeKey(processName).Length == 0) return "";
        return KnownGame(processName, productName) ?? Path.GetFileNameWithoutExtension(processName!.Trim());
    }

    /// <summary>
    /// Im Fenster nach der Messung eingetragenen Spielnamen merken. Ein leeres Feld ändert nichts,
    /// der Dateiname selbst löscht den Eintrag.
    /// </summary>
    public void RememberGame(string? processName, string? productName, string? game)
    {
        if (!string.IsNullOrWhiteSpace(game)) SetGame(processName, productName, game, out _);
    }

    /// <summary>
    /// Spielnamen merken; leerer Name oder der Dateiname selbst löscht den Eintrag. Gibt den gespeicherten Namen
    /// zurück (null = gelöscht oder nicht möglich), ok = true wenn gemerkt oder gelöscht.
    /// </summary>
    public string? SetGame(string? processName, string? productName, string? game, out bool ok)
    {
        ok = false;
        string key = GameKey(processName, productName);
        if (key.Length == 0) return null;
        string name = (game ?? "").Trim();
        SpielNamen ??= new Dictionary<string, string>();
        if (name.Length == 0 || string.Equals(name, ExeKey(processName), StringComparison.OrdinalIgnoreCase))
        {
            // zurück auf den Dateinamen: auch einen älteren Eintrag nur mit Dateinamen entfernen
            SpielNamen.Remove(key);
            SpielNamen.Remove(ExeKey(processName));
            ok = true;
            return null;
        }
        if (name.Length > MaxSpielNameLaenge) return null;
        if (!SpielNamen.ContainsKey(key) && SpielNamen.Count >= MaxSpielNamen) return null;
        SpielNamen[key] = name;
        ok = true;
        return name;
    }
}

/// <summary>Einstellungen, gespeichert in einstellungen.json neben der .exe.</summary>
public sealed class AppSettings
{
    /// <summary>Sprache der Oberfläche: leer = wie Windows (Deutsch oder sonst Englisch), "de" oder "en".</summary>
    public string Sprache { get; set; } = "";
    public string TasteOverlay { get; set; } = "Divide";
    public string TasteMessung { get; set; } = "Multiply";
    /// <summary>Lage des Overlays: ObenLinks, ObenMitte, ObenRechts, MitteLinks, Mitte, MitteRechts, UntenLinks, UntenMitte, UntenRechts oder Frei.</summary>
    public string OverlayEcke { get; set; } = "ObenLinks";
    /// <summary>Nur bei "Frei": Lage als Anteil des freien Platzes (0 = ganz links/oben, 1 = ganz rechts/unten).</summary>
    public double OverlayFreiX { get; set; } = 0.5;
    public double OverlayFreiY { get; set; } = 0.5;
    /// <summary>Deckkraft des Overlay-Hintergrunds in Prozent (100 = voll deckend, 0 = nur Zahlen und Kacheln).</summary>
    public int OverlayDeckkraft { get; set; } = 90;
    public double OverlayGroesse { get; set; } = 1.0;
    /// <summary>Bildschirm für das Overlay: leer = Hauptbildschirm, sonst der Windows-Name (z. B. \\.\DISPLAY1).</summary>
    public string OverlayBildschirm { get; set; } = "";

    [JsonIgnore]
    public static readonly string[] OverlayLagen =
    {
        "ObenLinks", "ObenMitte", "ObenRechts", "MitteLinks", "Mitte", "MitteRechts", "UntenLinks", "UntenMitte", "UntenRechts", "Frei",
    };
    /// <summary>Feste Skala des Frametime-Graphen: oberer Rand in Millisekunden (Afterburner: 50).</summary>
    public double OverlayGraphSkalaMs { get; set; } = 50;
    public string OverlayAkzentfarbe { get; set; } = "#36C2FF";
    public bool OverlayBeimStart { get; set; }
    /// <summary>Kurze Töne bei Start/Stopp der Messung und wenn ein Spiel das Overlay verdeckt.</summary>
    public bool Signaltoene { get; set; } = true;
    public string Messordner { get; set; } = "Messungen";
    public int AbfrageIntervallMs { get; set; } = 500;
    public int FesteMessdauerSekunden { get; set; }
    public bool FensterNachMessung { get; set; } = true;
    public bool InInfobereichMinimieren { get; set; } = true;
    /// <summary>
    /// false (Standard, ab 0.8.2): Fenster und Overlay zeichnet der Prozessor – Frame Loadout belegt dann keinen
    /// Grafikspeicher und nimmt dem Spiel nichts von der Grafikkarte weg. true = wie früher mit der Grafikkarte zeichnen.
    /// </summary>
    public bool FensterMitGrafikkarte { get; set; }

    public List<string> IgnorierteProzesse { get; set; } = new()
    {
        "dwm.exe", "explorer.exe", "Discord.exe", "chrome.exe", "msedge.exe", "firefox.exe",
        "opera.exe", "opera_gx.exe", "brave.exe", "Claude.exe", "MSIAfterburner.exe", "RTSS.exe", "steamwebhelper.exe",
        "steam.exe", "EpicGamesLauncher.exe", "LosslessScaling.exe", "obs64.exe", "Spotify.exe",
        "NVIDIA app.exe", "RadeonSoftware.exe", "TextInputHost.exe", "SearchHost.exe", "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe",
    };

    public LastInputs LetzteAngaben { get; set; } = new();

    /// <summary>
    /// Genauer Name je Karte, z. B. "10DE:2484/1462:3903" → "MSI GeForce RTX 3070 GAMING X TRIO".
    /// Eingetragen in den Einstellungen.
    /// </summary>
    public Dictionary<string, string> KartenNamen { get; set; } = new();

    [JsonIgnore]
    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "einstellungen.json");

    [JsonIgnore]
    public string MeasurementFolderFull =>
        Path.IsPathRooted(Messordner) ? Messordner : Path.Combine(AppContext.BaseDirectory, Messordner);

    /// <summary>Ersatz, wenn sich im Messordner nicht speichern lässt (z. B. Programm unter C:\Program Files, Laufwerk fehlt).</summary>
    [JsonIgnore]
    public static string FallbackFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Frame Loadout", "Messungen");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true, // von Hand geänderte Dateien: Groß- und Kleinschreibung egal
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static AppSettings Load()
    {
        AppSettings s;
        try
        {
            if (File.Exists(FilePath))
            {
                s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
            }
            else
            {
                s = new AppSettings();
                s.Save();
            }
        }
        catch (Exception ex)
        {
            Log.Error("einstellungen.json ist fehlerhaft, nutze Standardwerte (Kopie: einstellungen.defekt.json)", ex);
            try
            {
                File.Copy(FilePath, Path.Combine(AppContext.BaseDirectory, "einstellungen.defekt.json"), true);
            }
            catch (Exception copyEx)
            {
                Log.Error("Kopie der fehlerhaften einstellungen.json nicht möglich", copyEx); // Start geht trotzdem weiter
            }
            s = new AppSettings();
        }
        s.Sanitize();
        return s;
    }

    /// <summary>Nur die Sprache lesen (für Meldungen, bevor das Programm richtig startet). Ändert nichts an der Datei.</summary>
    public static string ReadLanguage()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options)?.Sprache ?? "" : "";
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return ""; // Load meldet eine kaputte Datei im Protokoll
        }
    }

    public void Save()
    {
        try
        {
            // Erst daneben schreiben, dann austauschen: Stürzt der PC dabei ab, bleibt die alte Datei heil.
            string temp = FilePath + ".neu";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Einstellungen speichern", ex);
        }
    }

    public void Sanitize()
    {
        Sprache = Lang.Clean(Sprache);
        AbfrageIntervallMs = Math.Clamp(AbfrageIntervallMs, 100, 5000);
        OverlayGroesse = Math.Clamp(OverlayGroesse, 0.5, 2.5);
        if (Array.IndexOf(OverlayLagen, OverlayEcke) < 0) OverlayEcke = "ObenLinks";
        OverlayFreiX = double.IsFinite(OverlayFreiX) ? Math.Clamp(OverlayFreiX, 0, 1) : 0.5;
        OverlayFreiY = double.IsFinite(OverlayFreiY) ? Math.Clamp(OverlayFreiY, 0, 1) : 0.5;
        OverlayDeckkraft = Math.Clamp(OverlayDeckkraft, 0, 100);
        OverlayBildschirm = (OverlayBildschirm ?? "").Trim();
        OverlayGraphSkalaMs = double.IsFinite(OverlayGraphSkalaMs) ? Math.Clamp(OverlayGraphSkalaMs, 5, 500) : 50;
        FesteMessdauerSekunden = Math.Clamp(FesteMessdauerSekunden, 0, 3600);
        if (string.IsNullOrWhiteSpace(Messordner)) Messordner = "Messungen";
        IgnorierteProzesse ??= new List<string>();
        LetzteAngaben ??= new LastInputs();
        LetzteAngaben.SpielNamen?.Remove("");
        var cards = new Dictionary<string, string>();
        foreach (var (key, name) in KartenNamen ?? new Dictionary<string, string>())
        {
            if (!Sensors.CardNames.IsValidKey(key) || cards.Count >= Sensors.CardNames.MaxEntries) continue;
            string? clean = Sensors.CardNames.Clean(name, null);
            if (clean != null) cards[key] = clean;
        }
        KartenNamen = cards;
    }
}
