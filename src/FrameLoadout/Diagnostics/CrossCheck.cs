using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FrameLoadout.Frames;

namespace FrameLoadout.Diagnostics;

/// <summary>
/// Gegenprobe gegen MSI Afterburner: "FrameLoadout.exe --gegenprobe pfad\Benchmark.hml [Messordner]".
/// Sucht zu jedem Afterburner-Ergebnis die Frame-Loadout-Messung, die zur selben Zeit endete,
/// rechnet sie aus den Rohdaten neu aus und schreibt die Unterschiede nach gegenprobe.txt.
/// </summary>
internal static class CrossCheck
{
    private sealed class AbRun
    {
        public DateTime End;
        public string Exe = "";
        public int Frames;
        public double Seconds, Avg, Min, Max, Low1, Low01;
    }

    private sealed class FlRun
    {
        public DateTime End;
        public string Exe = "";
        public string Csv = "";
        public string Json = "";
    }

    public static void Run(string[] args)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        try
        {
            int i = Array.IndexOf(args, "--gegenprobe");
            if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("Aufruf: --gegenprobe pfad\\Benchmark.hml [Messordner]");
            string abFile = args[i + 1];
            string folder = i + 2 < args.Length ? args[i + 2] : AppSettings.Load().MeasurementFolderFull;

            var ab = ReadAfterburner(abFile);
            var fl = ReadFrameLoadout(folder);
            sb.AppendLine("Gegenprobe Frame Loadout " + AppInfo.Version + " gegen MSI Afterburner");
            sb.AppendLine("Afterburner-Datei: " + abFile + " (" + ab.Count + " Läufe)");
            sb.AppendLine("Messordner:        " + folder + " (" + fl.Count + " Messungen)");
            sb.AppendLine("Frame Loadout wird aus den Rohdaten (CSV) neu berechnet, mit der aktuellen Rechenweise.");
            sb.AppendLine();

            var worst = new Dictionary<string, double>();
            var worstAbs = new Dictionary<string, double>();
            int pairs = 0;
            foreach (var a in ab)
            {
                // Beide Programme werden mit verschiedenen Tasten gestoppt -> Ende darf einige Sekunden abweichen.
                var f = fl.Where(x => Math.Abs((x.End - a.End).TotalSeconds) <= 6)
                          .OrderBy(x => Math.Abs((x.End - a.End).TotalSeconds)).FirstOrDefault();
                if (f == null) continue;

                var ms = new List<double>();
                foreach (string line in File.ReadLines(f.Csv))
                    if (line.StartsWith("F,", StringComparison.Ordinal)) ms.Add(double.Parse(line.Split(',')[2], ci));
                var s = FrameStatistics.Compute(ms);
                if (s == null) continue;
                pairs++;

                sb.AppendLine(ci, $"Lauf {a.End:dd.MM.yyyy HH:mm:ss}  {a.Exe}   ({Path.GetFileName(f.Json)})");
                sb.AppendLine("                   Afterburner   Frame Loadout   Unterschied");
                sb.AppendLine(string.Format(ci, "  Bilder          {0,12}   {1,13}   {2,11:+0;-0;0}", a.Frames, s.Frames, s.Frames - a.Frames));
                sb.AppendLine(string.Format(ci, "  Dauer (s)       {0,12:0.000}   {1,13:0.000}   {2,11:+0.000;-0.000;0.000}", a.Seconds, s.TotalMs / 1000, s.TotalMs / 1000 - a.Seconds));
                Row(sb, worst, worstAbs, "Average", a.Avg, s.AvgFps);
                Row(sb, worst, worstAbs, "Minimum", a.Min, s.MinFps ?? s.MinFrameFps);
                Row(sb, worst, worstAbs, "Maximum", a.Max, s.MaxFps ?? s.MaxFrameFps);
                Row(sb, worst, worstAbs, "1% Low", a.Low1, s.Low1Fps);
                Row(sb, worst, worstAbs, "0.1% Low", a.Low01, s.Low01Fps);
                sb.AppendLine();
            }

            if (pairs == 0)
            {
                sb.AppendLine("Keine Läufe gefunden, die bei beiden Programmen zur selben Zeit endeten.");
            }
            else
            {
                sb.AppendLine(ci, $"Zusammenfassung über {pairs} gemeinsame Läufe (größter Unterschied je Wert):");
                foreach (var k in worst.Keys)
                    sb.AppendLine(string.Format(ci, "  {0,-10} {1,6:0.00} FPS   {2,5:0.00} %", k, worstAbs[k], worst[k]));
                sb.AppendLine();
                sb.AppendLine("Hinweis: Afterburner schreibt eine Nachkommastelle. Beide Programme werden mit verschiedenen Tasten");
                sb.AppendLine("gestartet/gestoppt und messen die Zeit an verschiedenen Stellen (Afterburner im Spiel, Frame Loadout");
                sb.AppendLine("über Windows). Kleine Reste sind darum normal, vor allem bei 0,1 % Low (hängt an einem einzelnen Bild).");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine("Fehler: " + ex.Message);
        }
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "gegenprobe.txt"), Log.HideUserFolder(sb.ToString()), Encoding.UTF8);
    }

    private static void Row(StringBuilder sb, Dictionary<string, double> worst, Dictionary<string, double> worstAbs, string name, double ab, double fl)
    {
        var ci = CultureInfo.InvariantCulture;
        double diff = fl - ab;
        double pct = ab > 0 ? diff / ab * 100 : 0;
        sb.AppendLine(string.Format(ci, "  {0,-15} {1,12:0.0}   {2,13:0.00}   {3,11:+0.00;-0.00;0.00}  ({4:+0.0;-0.0;0.0} %)", name, ab, fl, diff, pct));
        if (!worst.TryGetValue(name, out double w) || Math.Abs(pct) > w) worst[name] = Math.Abs(pct);
        if (!worstAbs.TryGetValue(name, out double wa) || Math.Abs(diff) > wa) worstAbs[name] = Math.Abs(diff);
    }

    private static List<AbRun> ReadAfterburner(string file)
    {
        var ci = CultureInfo.InvariantCulture;
        var list = new List<AbRun>();
        var limit = TimeSpan.FromSeconds(1); // Suchmuster brechen nach 1 s ab statt bei einer kaputten Datei zu hängen
        var head = new Regex(@"^(\d\d-\d\d-\d{4}, \d\d:\d\d:\d\d) (.+?) benchmark completed, (\d+) frames rendered in ([\d.]+) s", RegexOptions.None, limit);
        var val = new Regex(@"^\s*(Average|Minimum|Maximum|1% low|0\.1% low) framerate\s*:\s*([\d.]+)", RegexOptions.None, limit);
        AbRun? cur = null;
        foreach (string line in File.ReadLines(file))
        {
            var m = head.Match(line);
            if (m.Success)
            {
                cur = new AbRun
                {
                    End = DateTime.ParseExact(m.Groups[1].Value, "dd-MM-yyyy, HH:mm:ss", ci),
                    Exe = m.Groups[2].Value,
                    Frames = int.Parse(m.Groups[3].Value, ci),
                    Seconds = double.Parse(m.Groups[4].Value, ci),
                };
                list.Add(cur);
                continue;
            }
            m = val.Match(line);
            if (!m.Success || cur == null) continue;
            double v = double.Parse(m.Groups[2].Value, ci);
            switch (m.Groups[1].Value)
            {
                case "Average": cur.Avg = v; break;
                case "Minimum": cur.Min = v; break;
                case "Maximum": cur.Max = v; break;
                case "1% low": cur.Low1 = v; break;
                case "0.1% low": cur.Low01 = v; break;
            }
        }
        return list;
    }

    private static List<FlRun> ReadFrameLoadout(string folder)
    {
        var list = new List<FlRun>();
        if (!Directory.Exists(folder)) return list;
        foreach (string json in Directory.GetFiles(folder, "*.json"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(json));
                var root = doc.RootElement;
                if (!root.TryGetProperty("startIso", out var iso) || !root.TryGetProperty("durationS", out var dur)) continue;
                string csv = Path.Combine(folder, Path.GetFileName(root.GetProperty("csvFile").GetString() ?? "")); // nur Dateien aus diesem Ordner
                if (!File.Exists(csv)) continue;
                var start = DateTimeOffset.Parse(iso.GetString()!, CultureInfo.InvariantCulture).LocalDateTime;
                string exe = root.TryGetProperty("process", out var p) && p.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                list.Add(new FlRun { End = start.AddSeconds(dur.GetDouble()), Exe = exe, Csv = csv, Json = json });
            }
            catch
            {
                // keine Messdatei von Frame Loadout
            }
        }
        return list;
    }
}
