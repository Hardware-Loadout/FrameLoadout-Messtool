using System;
using System.Collections.Generic;
using System.IO;
using FrameLoadout.Native;
using FrameLoadout.Sensors;
using FrameLoadout.UI;

namespace FrameLoadout.Diagnostics;

// Nur im Entwickler-Build (Debug): Kontrollbilder und Prüfläufe. Alle Ausgaben landen neben der .exe.
internal static partial class CommandLine
{
    static partial void AddDevTools(Dictionary<string, Tool> tools)
    {
        tools["--fenstervorschau"] = new(_ => WindowPreviews());
        tools["--vorschau"] = new(_ => OverlayWindow.RenderPreview(Output("overlay-vorschau.png")));
        tools["--overlaytest"] = new(_ => OverlayCheck());
        tools["--tontest"] = new(_ => ToneCheck());
        tools["--spannungstest"] = new(_ => NvApiVoltage.Probe(Output("spannungstest.txt")));
        tools["--auswerten"] = new(Evaluate.Run);
        tools["--lastfenster"] = new(LoadWindow.Show, EndsItself: true);
    }

    private static string Output(string name) => Path.Combine(AppContext.BaseDirectory, name);

    private static void WindowPreviews()
    {
        MainWindow.RenderPreview(Output("hauptfenster-vorschau.png"), false);
        MainWindow.RenderPreview(Output("hauptfenster-vorschau-messung.png"), true);
        MainWindow.RenderPermissionPreview(Output("hauptfenster-vorschau-berechtigung.png"));
        SettingsWindow.RenderPreview(Output("einstellungen-vorschau.png"));
        MeasurementInfoWindow.RenderPreview(Output("ergebnis-vorschau.png"));
        AppWindow.RenderPreview(Output("app-fenster-vorschau.png"), false);
        AppWindow.RenderPreview(Output("app-fenster-vorschau-messung.png"), true);
    }

    private static void OverlayCheck()
    {
        OverlayWindow.PlacementTest(Output("overlay-test.txt"));
        OverlayWindow.RenderPreview(Output("overlay-vorschau-50.png"), 50);
        OverlayWindow.RenderPreview(Output("overlay-vorschau-0.png"), 0);
        OverlayWindow.RenderPreview(Output("overlay-vorschau-entsperrt.png"), 60, true);
    }

    private static void ToneCheck() =>
        File.WriteAllText(Output("ton-test.txt"), Tones.SelfTest() + Environment.NewLine +
            "Exklusives Vollbild gerade aktiv: " + (Fullscreen.GameOwnsScreen() ? "ja" : "nein") + Environment.NewLine);
}
