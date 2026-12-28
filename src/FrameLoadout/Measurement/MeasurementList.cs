using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FrameLoadout.Measurement;

/// <summary>Eine Messung in der Liste (aus der JSON-Datei gelesen).</summary>
internal sealed record MeasurementEntry(
    string File, DateTime? Start, string Gpu, string Game, double? AvgFps, double? Low1, double? PowerW, string? State,
    string? GpuVendor = null, string? BoardPartner = null)
{
    /// <summary>Voller Pfad der JSON-Datei.</summary>
    public string FullPath { get; init; } = "";
}

/// <summary>Liest die Messungen im Messordner für die Liste im Hauptfenster. Nur lesen.</summary>
internal static class MeasurementList
{
    /// <summary>Größer ist keine Frame-Loadout-Zusammenfassung (die sind 2–3 KB groß).</summary>
    public const long MaxFileBytes = 1_000_000;

    /// <summary>Messungen aus mehreren Ordnern (Messordner und Ersatzordner), die neuesten zuerst.</summary>
    public static List<MeasurementEntry> Read(string[] folders, int max = 30) =>
        folders.Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(f => Read(f, max))
            .OrderByDescending(e => e.File, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();

    /// <summary>Die neuesten Messungen zuerst (der Dateiname beginnt mit Datum und Uhrzeit).</summary>
    public static List<MeasurementEntry> Read(string folder, int max = 30)
    {
        var list = new List<MeasurementEntry>();
        if (!Directory.Exists(folder)) return list;
        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder, "*.json", SearchOption.TopDirectoryOnly)
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Messordner lesen", ex);
            return list;
        }
        foreach (string f in files)
        {
            if (list.Count >= max) break;
            if (TryRead(f) is { } e) list.Add(e);
        }
        return list;
    }

    /// <summary>
    /// Der Ergebnis-Block im Afterburner-Textformat aus der Textdatei einer Messung (derselbe Text wie beim Knopf
    /// „Ergebnis kopieren“ nach der Messung). Null, wenn die Datei fehlt oder keine Bilder erfasst wurden.
    /// </summary>
    public static string? ReadResultBlock(string txtPath)
    {
        try
        {
            return File.Exists(txtPath) ? FindResultBlock(File.ReadLines(txtPath)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Ergebnis lesen", ex);
            return null;
        }
    }

    /// <summary>Erste Zeile mit „benchmark completed“ und die eingerückten Wertzeilen direkt darunter.</summary>
    internal static string? FindResultBlock(IEnumerable<string> lines)
    {
        System.Text.StringBuilder? sb = null;
        foreach (string line in lines)
        {
            if (sb == null)
            {
                if (line.Contains(" benchmark completed, ", StringComparison.Ordinal)) sb = new System.Text.StringBuilder(line + "\r\n");
            }
            else if (line.StartsWith("          ", StringComparison.Ordinal) && line.Contains(':')) sb.Append(line).Append("\r\n");
            else break;
        }
        return sb?.ToString();
    }

    private static MeasurementEntry? TryRead(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaxFileBytes) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || Text(r, "program") != "Frame Loadout") return null;

            DateTime? start = null;
            if (DateTime.TryParseExact($"{Text(r, "date")} {Text(r, "startTime")}", "yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                start = dt;

            string gpu = Text(Obj(r, "hardware"), "gpu") ?? "";
            string? game = Text(Obj(r, "userInfo"), "game");
            if (string.IsNullOrWhiteSpace(game))
            {
                string? proc = Text(Obj(r, "process"), "name");
                game = string.IsNullOrEmpty(proc) ? "unbekannt" : Path.GetFileNameWithoutExtension(proc);
            }
            var disp = Obj(Obj(r, "fps"), "displayed");
            return new MeasurementEntry(info.Name, start, gpu, game, Num(disp, "avg"), Num(disp, "low1"),
                Num(Obj(r, "gpu"), "powerAvgW"), Text(Obj(r, "userInfo"), "state"),
                Text(Obj(r, "hardware"), "gpuVendor"), Text(Obj(r, "hardware"), "gpuBoardPartner")) { FullPath = path };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null; // kaputte oder fremde Datei: einfach nicht anzeigen
        }
    }

    private static JsonElement? Obj(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static string? Text(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Num(JsonElement? e, string name) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
