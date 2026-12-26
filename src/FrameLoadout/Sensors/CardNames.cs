using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameLoadout.Sensors;

/// <summary>
/// Genauer Name einer Karte, z. B. „MSI GeForce RTX 3070 GAMING X TRIO“. Windows kennt ihn nicht, nur die Nummern.
/// Der Name kommt vom Nutzer (Einstellungen) und wird
/// pro Karte gemerkt. Schlüssel: Chip und Kartenmodell, z. B. "10DE:2484/1462:3903".
/// </summary>
internal static class CardNames
{
    public const int MaxNameLength = 100;
    public const int MaxEntries = 100;

    private static readonly Regex IdPattern = new("^[0-9A-F]{4}:[0-9A-F]{4}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Schlüssel aus Chip-Kennung und Kartenmodell. Null, wenn eine Kennung fehlt oder falsch aussieht.</summary>
    public static string? Key(string? pciId, string? subsystemId)
    {
        string p = (pciId ?? "").Trim().ToUpperInvariant();
        string s = (subsystemId ?? "").Trim().ToUpperInvariant();
        if (!IdPattern.IsMatch(p) || !IdPattern.IsMatch(s)) return null;
        return p + "/" + s;
    }

    public static bool IsValidKey(string? key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        int slash = key.IndexOf('/');
        return slash > 0 && Key(key[..slash], key[(slash + 1)..]) == key;
    }

    /// <summary>
    /// Namen säubern: Steuerzeichen raus, Leerzeichen zusammenfassen, 2 bis 100 Zeichen.
    /// Fehlt der Kartenhersteller vorne im Namen (z. B. „GeForce RTX 3070 GAMING X TRIO“), wird er davorgesetzt.
    /// Null, wenn danach nichts Brauchbares übrig ist.
    /// </summary>
    public static string? Clean(string? name, string? partner)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var sb = new StringBuilder(name.Length);
        bool space = false;
        foreach (char c in name.Trim())
        {
            if (char.IsWhiteSpace(c)) // vor IsControl: Tabulator und Zeilenumbruch werden zum Leerzeichen
            {
                if (!space) sb.Append(' ');
                space = true;
                continue;
            }
            if (char.IsControl(c) || c is '<' or '>') continue;
            space = false;
            sb.Append(c);
        }
        string n = sb.ToString().Trim();
        if (n.Length < 2) return null;
        if (!string.IsNullOrWhiteSpace(partner) && !ContainsPartner(n, partner))
        {
            // „KFA2/Galax“: nur das erste Wort davorsetzen
            string prefix = partner.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
            n = prefix + " " + n;
        }
        return n.Length > MaxNameLength ? n[..MaxNameLength].TrimEnd() : n;
    }

    private static bool ContainsPartner(string name, string partner)
    {
        foreach (string part in partner.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (name.Contains(part, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Kartenhersteller aus dem Kartenmodell lesen ("1462:3903" → "MSI").</summary>
    public static string? PartnerOf(string? subsystemId)
    {
        string s = (subsystemId ?? "").Trim();
        return s.Length >= 4 ? GpuBoard.PartnerName(s[..4]) : null;
    }

    /// <summary>
    /// Namen merken (oder mit leerem Namen löschen). Gibt den gespeicherten Namen zurück,
    /// null wenn gelöscht oder nicht möglich (falsche Kennung, Liste voll).
    /// </summary>
    public static string? Set(Dictionary<string, string> names, string? pciId, string? subsystemId, string? name, out bool ok)
    {
        ok = false;
        string? key = Key(pciId, subsystemId);
        if (key == null) return null;
        if (string.IsNullOrWhiteSpace(name))
        {
            names.Remove(key);
            ok = true;
            return null;
        }
        string? clean = Clean(name, PartnerOf(subsystemId));
        if (clean == null) return null;
        if (!names.ContainsKey(key) && names.Count >= MaxEntries) return null;
        names[key] = clean;
        ok = true;
        return clean;
    }

    public static string? Get(Dictionary<string, string>? names, string? pciId, string? subsystemId)
    {
        string? key = Key(pciId, subsystemId);
        return key != null && names != null && names.TryGetValue(key, out string? n) ? n : null;
    }
}
