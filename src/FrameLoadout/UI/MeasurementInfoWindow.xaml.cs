using System;
using System.Globalization;
using System.IO;
using System.Windows;
using FrameLoadout.Measurement;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

/// <summary>Fenster nach dem Stopp: Ergebnis anzeigen und optionale Angaben eintragen.</summary>
public partial class MeasurementInfoWindow : Window
{
    private static CultureInfo Fmt => Lang.Culture; // Komma oder Punkt, je nach Sprache

    internal UserInfoJson? Info { get; private set; }

    private readonly string _afterburnerText;
    private readonly string? _processName;
    private readonly string? _productName;

    internal MeasurementInfoWindow(MeasurementResult r, LastInputs last)
    {
        InitializeComponent();
        Fill(Preset, "Niedrig", "Mittel", "Hoch", "Ultra", "Raytracing Ultra", "Raytracing Overdrive");
        Fill(Upscaling, "Aus (nativ)", "DLAA", "DLSS Qualität", "DLSS Ausgewogen", "DLSS Leistung", "DLSS Ultra-Leistung",
            "FSR Qualität", "FSR Ausgewogen", "FSR Leistung", "XeSS Qualität", "XeSS Ausgewogen", "XeSS Leistung");
        Fill(FrameGen, "Aus", "2x", "3x", "4x");
        Fill(State, "Werkszustand", "OC", "Undervolting");
        _afterburnerText = r.AfterburnerText;
        CopyButton.IsEnabled = _afterburnerText.Length > 0;
        var f = r.File;
        var d = f.Fps.Displayed;
        SummaryText.Text = d.Avg is { } avg
            ? $"{T("Ø", "Avg")} {avg.ToString("0.0", Fmt)} FPS · 1{Pct} Low {N(d.Low1)} · {T("0,1 %", "0.1%")} Low {N(d.Low01)}"
            : T("Keine Bilder erfasst", "No frames recorded");
        DetailText.Text =
            $"{Choice(f.Hardware.Gpu)} · {N(f.Gpu.PowerAvgW)} W {T("Ø", "avg")} · {N(f.Gpu.TempAvgC)} °C {T("Ø", "avg")} · {f.DurationS.ToString("0", Fmt)} s · {d.Frames} {T("Bilder", "frames")}\n" +
            $"{T("Prozess", "Process")}: {(string.IsNullOrEmpty(f.Process.Name) ? "–" : f.Process.Name)} · {T("Datei", "File")}: {Path.GetFileName(r.JsonPath)}";
        if (f.Warnings.Length > 0)
        {
            WarnText.Text = string.Join("\n", f.Warnings);
            WarnText.Visibility = Visibility.Visible;
        }

        _processName = f.Process.Name;
        _productName = f.Process.ProductName;
        Game.Text = last.GameFor(f.Process.Name, f.Process.ProductName);
        Resolution.Text = last.Aufloesung ?? $"{(int)SystemParameters.PrimaryScreenWidth}x{(int)SystemParameters.PrimaryScreenHeight}";
        Preset.Text = Choice(last.Preset);
        Upscaling.Text = Choice(last.Upscaling);
        FrameGen.Text = Choice(last.FrameGen ?? "Aus");
        FrameGenTool.Text = last.FrameGenTool ?? "";
        State.Text = Choice(last.Zustand ?? "Werkszustand");

        // Das Fenster nimmt dem Spiel NICHT den Fokus weg. Sonst landen Tasten, die fürs Spiel oder für
        // Afterburner gedacht sind (z. B. Num +), versehentlich in den Eingabefeldern.
    }

    /// <summary>Auswahlliste in der eingestellten Sprache füllen.</summary>
    private static void Fill(System.Windows.Controls.ComboBox box, params string[] values) =>
        box.ItemsSource = Array.ConvertAll(values, Choice);

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_afterburnerText)) return;
        try
        {
            Clipboard.SetText(_afterburnerText);
            CopyButton.Content = T("Kopiert ✓", "Copied ✓");
        }
        catch (Exception ex)
        {
            Log.Info("Kopieren fehlgeschlagen: " + ex.Message);
            CopyButton.Content = T("Kopieren fehlgeschlagen", "Copying failed");
        }
    }

    private static string N(double? v) => v.HasValue ? v.Value.ToString("0.#", Fmt) : T("n. v.", "n/a");

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Info = new UserInfoJson
        {
            Game = Clean(Game.Text),
            Resolution = Clean(Resolution.Text),
            Preset = Clean(Preset.Text),
            Upscaling = Clean(Upscaling.Text),
            FrameGeneration = Clean(FrameGen.Text),
            FrameGenerationTool = Clean(FrameGen.Text) is null or "Aus" or "Off" ? null : Clean(FrameGenTool.Text),
            State = Clean(State.Text),
            Note = Clean(Note.Text),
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
        last.Aufloesung = Clean(Resolution.Text);
        last.Preset = Clean(Preset.Text);
        last.Upscaling = Clean(Upscaling.Text);
        last.FrameGen = Clean(FrameGen.Text);
        last.FrameGenTool = Clean(FrameGenTool.Text);
        last.Zustand = Clean(State.Text);
        last.RememberGame(_processName, _productName, Clean(Game.Text));
    }
}
