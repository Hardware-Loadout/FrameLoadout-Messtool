using System;
using System.Diagnostics;
using System.Text;
using FrameLoadout.Native;

namespace FrameLoadout.Measurement;

/// <summary>
/// Hinweise, welches Spiel gemessen wurde: Produktname aus den Dateieigenschaften der .exe (z. B. "Cyberpunk 2077")
/// und der Fenstertitel. Nur lesen. Beides ist nur ein Vorschlag – die Zuordnung bestätigt der Nutzer.
/// </summary>
internal static class GameHints
{
    public const int MaxLength = 150;

    public static (string? productName, string? windowTitle) Read(int pid)
    {
        if (pid <= 4) return (null, null);
        string? product = null, title = null;
        try
        {
            if (Win32.GetProcessImagePath(pid) is { } path)
            {
                var v = FileVersionInfo.GetVersionInfo(path);
                product = Clean(v.ProductName) ?? Clean(v.FileDescription);
            }
        }
        catch (Exception ex)
        {
            Log.Info("Produktname nicht lesbar: " + ex.Message);
        }
        try
        {
            using var p = Process.GetProcessById(pid);
            title = Clean(p.MainWindowTitle);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Spiel schon beendet: kein Fenstertitel
        }
        return (product, title);
    }

    /// <summary>Steuerzeichen raus, Leerzeichen zusammenfassen, höchstens 150 Zeichen. Null, wenn nichts übrig ist.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var sb = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text.Trim())
        {
            if (char.IsWhiteSpace(c)) // vor IsControl: Tabulator und Zeilenumbruch werden zum Leerzeichen
            {
                if (!space) sb.Append(' ');
                space = true;
                continue;
            }
            if (char.IsControl(c)) continue;
            space = false;
            sb.Append(c);
        }
        string s = sb.ToString().Trim();
        if (s.Length == 0) return null;
        return s.Length > MaxLength ? s[..MaxLength].TrimEnd() : s;
    }
}
