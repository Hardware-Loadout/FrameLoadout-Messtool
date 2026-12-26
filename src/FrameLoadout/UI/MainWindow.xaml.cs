using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FrameLoadout.UI;

/// <summary>Kleines Statusfenster: Status, erkannte Hardware, Knöpfe.</summary>
public partial class MainWindow : Window
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
    private static readonly Brush Gruen = Frozen(0x4C, 0xC3, 0x8A);
    private static readonly Brush Grau = Frozen(0x6B, 0x70, 0x79);
    private static readonly Brush Rot = Frozen(0xFF, 0x5A, 0x5A);
    private static readonly Brush Orange = Frozen(0xD8, 0x8A, 0x35);
    private static readonly Brush RotKnopf = Frozen(0xE0, 0x4F, 0x4F);
    private static readonly Brush KnopfSchrift = Frozen(0x21, 0x16, 0x0A);

    private readonly AppController? _app;
    private bool _reallyClose;

    internal MainWindow(AppController app) : this()
    {
        _app = app;
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && _app.Settings.InInfobereichMinimieren)
                Hide();
        };
    }

    private MainWindow()
    {
        InitializeComponent();
        VersionText.Text = "Version " + AppInfo.Version;
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    internal void AllowClose() => _reallyClose = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_reallyClose || _app == null) return;
        var r = MessageBox.Show(this,
            "Frame Loadout beenden?\n\n„Nein“ versteckt das Fenster nur – das Programm läuft dann im Infobereich der Taskleiste weiter (Tasten funktionieren weiter).",
            "Frame Loadout", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        // Beenden erst, wenn dieser Schließvorgang vorbei ist: Das Programm schließt alle Fenster selbst, und
        // ein Fenster, das gerade schließt, darf nicht noch einmal geschlossen werden (sonst Fehler beim Beenden).
        e.Cancel = true;
        if (r == MessageBoxResult.Yes) Dispatcher.BeginInvoke(_app.Exit);
        else if (r == MessageBoxResult.No) Hide();
    }

    internal void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Alles, was das Fenster anzeigt (damit auch die Vorschau dieselbe Darstellung nutzt).</summary>
    private sealed record ViewState(
        string Gpu, string Driver, string Cpu, string? Game,
        bool EtwOk, string? EtwError, bool NeedsPermission,
        bool OverlayOn, bool OverlayHidden, string OverlayKey,
        bool Measuring, bool Stopping, string MeasureInfo, string MeasureKey,
        string? Last, string? Warning);

    internal void Refresh()
    {
        if (_app == null) return;
        var hw = _app.Sensors.Info;
        string vram = hw.VramTotalMb is { } v ? (v / 1024).ToString("0.#", De) + " GB VRAM" : "VRAM n. v.";
        string measureInfo = "";
        if (_app.Measure.IsRunning)
        {
            var el = _app.Measure.Elapsed;
            string dur = _app.Settings.FesteMessdauerSekunden > 0 ? $" von {_app.Settings.FesteMessdauerSekunden} s" : "";
            measureInfo = $"{el:mm\\:ss}{dur}";
        }
        Apply(new ViewState(
            hw.GpuDisplayName, $"Treiber {hw.GpuDriver ?? "n. v."} · {vram}", hw.CpuName, _app.CurrentProcessName,
            _app.Capture.IsRunning, _app.Capture.Error, _app.Capture.NeedsPermission,
            _app.OverlayVisible, _app.OverlayHiddenByGame, HotkeyDef.DisplayOf(_app.Settings.TasteOverlay),
            _app.Measure.IsRunning, _app.Measure.IsStopping, measureInfo, HotkeyDef.DisplayOf(_app.Settings.TasteMessung),
            _app.LastResultText, _app.WarningText));
    }

    private void Apply(ViewState s)
    {
        GpuText.Text = s.Gpu;
        DriverText.Text = s.Driver;
        CpuText.Text = s.Cpu;
        GameText.Text = string.IsNullOrEmpty(s.Game) ? "– kein Spiel im Vordergrund" : s.Game;

        EtwText.Text = s.EtwOk ? "bereit"
            : s.NeedsPermission ? "keine Berechtigung"
            : "Fehler: " + (s.EtwError ?? "nicht gestartet");
        PermissionBtn.Visibility = s.NeedsPermission ? Visibility.Visible : Visibility.Collapsed;
        EtwDot.Fill = s.EtwOk ? Gruen : Rot;

        if (s.OverlayHidden)
        {
            // Eingeschaltet, aber das Spiel läuft im exklusiven Vollbild und lässt kein Fenster darüber zu.
            OverlayText.Text = "an – im Spiel gerade nicht sichtbar";
            OverlayDot.Fill = Orange;
        }
        else
        {
            OverlayText.Text = s.OverlayOn ? "an" : "aus";
            OverlayDot.Fill = s.OverlayOn ? Gruen : Grau;
        }
        OverlayKeyText.Text = "Taste: " + s.OverlayKey;

        ApplyMeasure(s);

        LastText.Text = s.Last ?? "–";
        WarnText.Text = s.Warning ?? "";
        WarnText.Visibility = string.IsNullOrEmpty(s.Warning) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyMeasure(ViewState s)
    {
        MeasureKeyText.Text = "Taste: " + s.MeasureKey;
        if (s.Measuring)
        {
            MeasureText.Text = "läuft · " + s.MeasureInfo;
            MeasureDot.Fill = Rot;
            MeasureBtn.Content = "Messung stoppen";
            MeasureBtn.Background = RotKnopf;
            MeasureBtn.Foreground = Brushes.White;
        }
        else
        {
            MeasureText.Text = s.Stopping ? "wird gespeichert …" : "bereit";
            MeasureDot.Fill = s.Stopping ? Orange : Grau;
            MeasureBtn.Content = "Messung starten";
            MeasureBtn.Background = Orange;
            MeasureBtn.Foreground = KnopfSchrift;
        }
    }

    private void OverlayBtn_Click(object sender, RoutedEventArgs e) => _app?.ToggleOverlay();

    private void MeasureBtn_Click(object sender, RoutedEventArgs e) => _app?.ToggleMeasurement();

    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => _app?.OpenSettings(this);

    private void FolderBtn_Click(object sender, RoutedEventArgs e) => _app?.OpenMeasurementFolder();

    private async void PermissionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_app == null) return;
        try
        {
            await _app.SetupPermissionAsync(this);
        }
        catch (Exception ex)
        {
            Log.Error("Berechtigung einrichten", ex);
        }
    }

    /// <summary>Vorschau mit fehlender Berechtigung (wie beim ersten Start auf einem fremden PC).</summary>
    internal static void RenderPermissionPreview(string path) => RenderPreview(path, false, true);

    /// <summary>Hauptfenster mit Beispielwerten als PNG speichern (nur zur Design-Kontrolle).</summary>
    internal static void RenderPreview(string path, bool measuring) => RenderPreview(path, measuring, false);

    private static void RenderPreview(string path, bool measuring, bool noPermission)
    {
        const string permissionError = "Keine Berechtigung für die FPS-Messung. Windows erlaubt sie nur Administratoren und der Gruppe „Leistungsprotokollbenutzer“. Unten auf „Berechtigung einrichten“ klicken – oder Frame Loadout per Rechtsklick „Als Administrator ausführen“.";
        var w = new MainWindow
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
        };
        w.Apply(new ViewState(
            "NVIDIA GeForce RTX 3070", "Treiber 621.40 · 8 GB VRAM", "AMD Ryzen 7 5800X3D 8-Core Processor", "Cyberpunk2077.exe",
            !noPermission, noPermission ? permissionError : null, noPermission, true, false, "Num /",
            measuring, false, measuring ? "00:42 von 60 s" : "", "Num *",
            "2026-11-27_17-30-12_Cyberpunk2077.json\nØ 73,4 FPS · 1 % 53,0 · 0,1 % 41,6 · 231,6 W",
            noPermission ? permissionError : null));
        w.Show();
        w.UpdateLayout();
        var root = (FrameworkElement)w.Content;
        const double scale = 2;
        double width = root.ActualWidth + root.Margin.Left + root.Margin.Right;
        double height = root.ActualHeight + root.Margin.Top + root.Margin.Bottom;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(w.Background, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(root.Margin.Left, root.Margin.Top, root.ActualWidth, root.ActualHeight));
        }
        var bmp = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = File.Create(path)) enc.Save(fs);
        w._reallyClose = true;
        w.Close();
    }
}
