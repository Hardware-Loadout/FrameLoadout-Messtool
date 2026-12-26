using System;
using System.Globalization;
using System.IO;
using System.Windows;
using FrameLoadout.Measurement;

namespace FrameLoadout.UI;

/// <summary>Fenster nach dem Stopp: Ergebnis anzeigen und optionale Angaben eintragen.</summary>
public partial class MeasurementInfoWindow : Window
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    internal UserInfoJson? Info { get; private set; }

    private readonly string _afterburnerText;
    private readonly string? _processName;
    private readonly string? _productName;

    internal MeasurementInfoWindow(MeasurementResult r, LastInputs last)
    {
        InitializeComponent();
        _afterburnerText = r.AfterburnerText;
        CopyButton.IsEnabled = _afterburnerText.Length > 0;
        var f = r.File;
        var d = f.Fps.Displayed;
        SummaryText.Text = d.Avg is { } avg
            ? $"Ø {avg.ToString("0.0", De)} FPS · 1 % Low {N(d.Low1)} · 0,1 % Low {N(d.Low01)}"
            : "Keine Bilder erfasst";
        DetailText.Text =
            $"{f.Hardware.Gpu} · {N(f.Gpu.PowerAvgW)} W Ø · {N(f.Gpu.TempAvgC)} °C Ø · {f.DurationS.ToString("0", De)} s · {d.Frames} Bilder\n" +
            $"Prozess: {(string.IsNullOrEmpty(f.Process.Name) ? "–" : f.Process.Name)} · Datei: {Path.GetFileName(r.JsonPath)}";
        if (f.Warnings.Length > 0)
        {
            WarnText.Text = string.Join("\n", f.Warnings);
            WarnText.Visibility = Visibility.Visible;
        }

        _processName = f.Process.Name;
        _productName = f.Process.ProductName;
        Game.Text = last.GameFor(f.Process.Name, f.Process.ProductName);
        Resolution.Text = last.Aufloesung ?? $"{(int)SystemParameters.PrimaryScreenWidth}x{(int)SystemParameters.PrimaryScreenHeight}";
        Preset.Text = last.Preset ?? "";
        Upscaling.Text = last.Upscaling ?? "";
        FrameGen.Text = last.FrameGen ?? "Aus";
        FrameGenTool.Text = last.FrameGenTool ?? "";
        State.Text = last.Zustand ?? "Werkszustand";

        // Das Fenster nimmt dem Spiel NICHT den Fokus weg. Sonst landen Tasten, die fürs Spiel oder für
        // Afterburner gedacht sind (z. B. Num +), versehentlich in den Eingabefeldern.
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_afterburnerText)) return;
        try
        {
            Clipboard.SetText(_afterburnerText);
            CopyButton.Content = "Kopiert ✓";
        }
        catch (Exception ex)
        {
            Log.Info("Kopieren fehlgeschlagen: " + ex.Message);
            CopyButton.Content = "Kopieren fehlgeschlagen";
        }
    }

    private static string N(double? v) => v.HasValue ? v.Value.ToString("0.#", De) : "n. v.";

    private static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Info = new UserInfoJson
        {
            Game = T(Game.Text),
            Resolution = T(Resolution.Text),
            Preset = T(Preset.Text),
            Upscaling = T(Upscaling.Text),
            FrameGeneration = T(FrameGen.Text),
            FrameGenerationTool = T(FrameGen.Text) is null or "Aus" ? null : T(FrameGenTool.Text),
            State = T(State.Text),
            Note = T(Note.Text),
        };
        DialogResult = true;
    }

    /// <summary>Ergebnisfenster mit Beispielwerten als PNG speichern (Aufruf "--fenstervorschau").</summary>
    internal static void RenderPreview(string path)
    {
        var r = new MeasurementResult { JsonPath = "2026-11-27_21-37-08_RTX-3070_Cyberpunk2077.json", AfterburnerText = "x" };
        r.File.Hardware.Gpu = "NVIDIA GeForce RTX 3070";
        r.File.Process.Name = "Cyberpunk2077.exe";
        r.File.DurationS = 60;
        r.File.Fps.Displayed = new FpsValuesJson { Frames = 11136, Avg = 185.6, Low1 = 140.2, Low01 = 120.4 };
        r.File.Gpu.PowerAvgW = 158.2;
        r.File.Gpu.TempAvgC = 61;
        WindowPreview.Save(new MeasurementInfoWindow(r, new LastInputs()) { Topmost = false }, path);
    }

    internal void RememberInputs(LastInputs last)
    {
        last.Aufloesung = T(Resolution.Text);
        last.Preset = T(Preset.Text);
        last.Upscaling = T(Upscaling.Text);
        last.FrameGen = T(FrameGen.Text);
        last.FrameGenTool = T(FrameGenTool.Text);
        last.Zustand = T(State.Text);
        last.RememberGame(_processName, _productName, T(Game.Text));
    }
}
