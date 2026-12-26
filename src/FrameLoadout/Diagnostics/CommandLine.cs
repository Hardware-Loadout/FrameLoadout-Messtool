using System;
using System.Collections.Generic;
using System.Windows;
using FrameLoadout.Measurement;

namespace FrameLoadout.Diagnostics;

/// <summary>Prüfwerkzeuge, die statt des normalen Programms laufen, z. B. "FrameLoadout.exe --selbsttest 10".</summary>
internal static partial class CommandLine
{
    /// <param name="Run">Bekommt alle Argumente des Aufrufs.</param>
    /// <param name="EndsItself">true = läuft nach dem Aufruf weiter und beendet das Programm selbst.</param>
    private readonly record struct Tool(Action<string[]> Run, bool EndsItself = false);

    private static Dictionary<string, Tool> Tools()
    {
        var tools = new Dictionary<string, Tool>(StringComparer.Ordinal)
        {
            ["--selbsttest"] = new(args => _ = SelfTest.Run(args), EndsItself: true),
            ["--sensorvergleich"] = new(SensorCompare.Run),
            ["--bilddiagnose"] = new(PresentDiagnose.Run),
            ["--gegenprobe"] = new(CrossCheck.Run),
            ["--auswerten"] = new(Evaluate.Run),
            ["--textdatei"] = new(RewriteTexts),
        };
        AddDevTools(tools);
        return tools;
    }

    /// <summary>Werkzeuge nur für die Entwicklung (Ordner DevTools). Fehlen im fertigen Programm.</summary>
    static partial void AddDevTools(Dictionary<string, Tool> tools);

    /// <summary>true = es war ein Prüfwerkzeug gemeint, das normale Programm soll nicht starten.</summary>
    public static bool TryRun(string[] args)
    {
        var tools = Tools();
        foreach (string arg in args)
        {
            if (!tools.TryGetValue(arg, out var tool)) continue;
            tool.Run(args);
            if (!tool.EndsItself) Application.Current.Shutdown();
            return true;
        }
        return false;
    }

    /// <summary>Textdatei für vorhandene Messungen nachträglich anlegen: --textdatei messung1.json [messung2.json ...]</summary>
    private static void RewriteTexts(string[] args)
    {
        for (int i = Array.IndexOf(args, "--textdatei") + 1; i < args.Length; i++)
        {
            try { ResultFiles.RewriteText(args[i]); }
            catch (Exception ex) { Log.Error("Textdatei " + args[i], ex); }
        }
    }
}
