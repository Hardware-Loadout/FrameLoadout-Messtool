using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using FrameLoadout.Sensors;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

/// <summary>Eine Messung in der Liste rechts (Karte, antippen = Textdatei öffnen).</summary>
public sealed class MeasurementListItem
{
    private static CultureInfo Fmt => Lang.Culture; // Komma oder Punkt, je nach Sprache

    internal MeasurementListItem(MeasurementEntry e)
    {
        Entry = e;
        Title = Choice(e.Game);
        When = e.Start is { } s ? s.ToString(T("dd.MM.yyyy · HH:mm", "d MMM yyyy · HH:mm"), Fmt) : T("Datum unbekannt", "Unknown date");
        var parts = new List<string>();
        if (e.AvgFps is { } a) parts.Add(T("Ø ", "Avg ") + a.ToString("0.0", Fmt));
        if (e.Low1 is { } l) parts.Add(T("1 % ", "1% ") + l.ToString("0.0", Fmt));
        if (e.PowerW is { } w) parts.Add(w.ToString("0", Fmt) + " W");
        Stats = e.AvgFps == null ? T("keine Bilder", "no frames") : string.Join("  ·  ", parts);
        string gpu = HardwareInfo.DisplayName(MeasurementController.ShortGpuName(e.Gpu), e.GpuVendor, e.BoardPartner);
        Sub = string.IsNullOrWhiteSpace(e.State) ? gpu : gpu + " · " + Choice(e.State);
    }

    internal MeasurementEntry Entry { get; }
    public string Title { get; }
    public string When { get; }
    public string Stats { get; }
    public string Sub { get; }
    /// <summary>Ohne erfasste Bilder gibt es nichts zu kopieren.</summary>
    public bool CanCopy => Entry.AvgFps != null;
}

/// <summary>
/// Hauptfenster: eigene Titelleiste, in der Mitte die Live-Werte, rechts die letzten Messungen.
/// Das kleine Statusfenster (MainWindow) gibt es weiter, erreichbar über die Leiste links.
/// </summary>
public partial class AppWindow : Window
{
    private static CultureInfo Fmt => Lang.Culture; // Komma oder Punkt, je nach Sprache
    private static readonly SolidColorBrush Gruen = Frozen(0x4C, 0xC3, 0x8A);
    private static readonly SolidColorBrush Grau = Frozen(0x6B, 0x70, 0x79);
    private static readonly SolidColorBrush GrauText = Frozen(0x8A, 0x90, 0x9A);
    private static readonly SolidColorBrush Rot = Frozen(0xFF, 0x5A, 0x5A);
    private static readonly SolidColorBrush RotKnopf = Frozen(0xE5, 0x48, 0x4D);
    private static readonly SolidColorBrush Orange = Frozen(0xF0, 0x96, 0x2F);
    private static readonly SolidColorBrush DunkleSchrift = Frozen(0x0E, 0x10, 0x14);

    private readonly AppController? _app; // null = Vorschau mit Beispielwerten
    private readonly ObservableCollection<MeasurementListItem> _items = new();
    private bool _reallyClose;

    // Frametime-Graph
    private readonly List<FrameSample> _graphFrames = new(4096);
    private bool _renderHooked;
    private long _graphLastLoop;
    private long _graphLastDraw;
    private double _graphDelay = 0.05;
    private double _powerMax = 250;

    /// <summary>true, solange die Live-Werte zu sehen sind.</summary>
    internal bool ShowsLiveValues => IsVisible && WindowState != WindowState.Minimized;

    internal AppWindow(AppController? app)
    {
        _app = app;
        InitializeComponent();
        MeasureList.ItemsSource = _items;
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && _app?.Settings.InInfobereichMinimieren == true)
                Hide();
            UpdateMaximized();
            UpdateGraphHook();
        };
        IsVisibleChanged += (_, _) => UpdateGraphHook();
        BarPower.HotFrom = null;
        LiveGraph.PixelMode = true; // sparsam zeichnen (wie die Overlay-Ebene)
        if (_app == null) return;
        Loaded += (_, _) => RefreshList();
        UpdateHardwareText();
        LiveGraph.TopMs = _app.Settings.OverlayGraphSkalaMs;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    // ---------- Von außen ----------

    /// <summary>Fenster zeigen und nach vorne holen.</summary>
    internal void ShowFront()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Nach dem Speichern der Einstellungen.</summary>
    internal void ApplySettings()
    {
        if (_app != null) LiveGraph.TopMs = _app.Settings.OverlayGraphSkalaMs;
        LiveGraph.LanguageChanged();
        UpdateMaximized(); // Hinweistext des Knopfs
        UpdateHardwareText();
    }

    private void UpdateHardwareText()
    {
        if (_app == null) return;
        var hw = _app.Sensors.Info;
        string text = HardwareLine(hw);
        if (HardwareText.Text != text) HardwareText.Text = text;
        if (GpuNameText.Text != hw.GpuDisplayName) GpuNameText.Text = hw.GpuDisplayName;
        if (hw.VramTotalMb is { } v && v > 0) BarVram.Maximum = v;
    }

    /// <summary>Kurze Zeile für die Titelleiste, z. B. „GeForce RTX 3070 · MSI · Treiber 621.40 · AMD Ryzen 7 5800X3D“.</summary>
    internal static string HardwareLine(HardwareInfo hw)
    {
        var parts = new List<string> { hw.GpuDisplayName };
        if (!string.IsNullOrWhiteSpace(hw.GpuDriver)) parts.Add(T("Treiber ", "Driver ") + hw.GpuDriver);
        if (!string.IsNullOrWhiteSpace(hw.CpuName) && hw.CpuName != "unbekannt") parts.Add(hw.CpuName.Trim());
        return string.Join("  ·  ", parts);
    }

    /// <summary>Messstatus in Titelleiste und Mess-Seite (vom Programm 2-mal pro Sekunde aufgerufen).</summary>
    internal void RefreshStatus(bool measuring, bool stopping, string elapsed, string measureKey, string? warning, bool needsPermission)
    {
        if (measuring)
        {
            MeasureText.Text = T("Messung läuft · ", "Measuring · ") + elapsed;
            MeasureDot.Fill = Rot;
            MeasureBtnText.Text = T("Messung stoppen", "Stop measuring");
            MeasureBtnIcon.Text = "\uE71A";
            MeasureBtn.Background = RotKnopf;
            MeasureBtn.Foreground = Brushes.White;
            MeasureStateText.Text = T("läuft · ", "running · ") + elapsed;
            MeasureStateText.Foreground = Rot;
        }
        else
        {
            MeasureText.Text = stopping ? T("Messung wird gespeichert …", "Saving …") : T("Bereit · ", "Ready · ") + measureKey;
            MeasureDot.Fill = stopping ? Orange : Gruen;
            MeasureBtnText.Text = T("Messung starten", "Start measuring");
            MeasureBtnIcon.Text = "\uE768";
            MeasureBtn.Background = Orange;
            MeasureBtn.Foreground = DunkleSchrift;
            MeasureStateText.Text = stopping ? T("wird gespeichert …", "saving …") : T("bereit", "ready");
            MeasureStateText.Foreground = stopping ? Orange : Gruen;
        }
        MeasureKeyText.Text = T("Taste ", "Key: ") + measureKey;
        MeasureBtn.IsEnabled = !stopping;
        WarnText.Text = warning ?? "";
        WarnText.Visibility = string.IsNullOrEmpty(warning) ? Visibility.Collapsed : Visibility.Visible;
        BannerText.Text = T("Windows erlaubt die FPS-Messung noch nicht. Ein Klick richtet das ein (Windows fragt einmal nach).", "Windows does not allow FPS measuring yet. One click sets it up (Windows asks once).");
        Banner.Visibility = needsPermission ? Visibility.Visible : Visibility.Collapsed;
        UpdateHardwareText();
    }

    /// <summary>Live-Werte (vom Programm 5-mal pro Sekunde aufgerufen, nur wenn das Fenster zu sehen ist).</summary>
    internal void RefreshLive(LiveFrames live, SensorSample? s, HardwareInfo info, string? process)
    {
        bool has = live.HasData;
        LiveDot.Fill = has ? Gruen : Grau;
        string proc = string.IsNullOrWhiteSpace(process) ? "" : process.ToUpperInvariant();
        LiveText.Text = has ? "LIVE · " + (proc.Length > 0 ? proc : T("SPIEL", "GAME"))
            : proc.Length > 0 ? T("WARTE AUF BILDER · ", "WAITING FOR FRAMES · ") + proc : T("KEIN SPIEL IM VORDERGRUND", "NO GAME IN FOREGROUND");
        if (has && live.Check.Status == CountCheckStatus.Mismatch)
        {
            // Gegenprobe beim Grafiktreiber passt nicht: FPS-Zahl bei diesem Spiel nicht vertrauen
            LiveDot.Fill = Orange;
            LiveText.Text = T($"ZÄHLUNG UNSICHER · {live.Check.Counted} GEZÄHLT, {live.Check.Kernel} BEIM TREIBER · ",
                $"COUNT UNCERTAIN · {live.Check.Counted} COUNTED, {live.Check.Kernel} AT DRIVER · ") + proc;
        }
        FpsText.Text = has ? live.Fps.ToString("0", Fmt) : "–";
        FrametimeText.Text = has ? live.FrametimeMs.ToString("0.0", Fmt) + " ms" : "– ms";
        LiveGraph.HasData = has;
        string span = live.LowsFromRecording ? T("seit Messbeginn", "since start") : T("letzte 10 Sekunden", "last 10 seconds");
        AvgText.Text = has ? $"{T("Ø", "Avg")} {live.AvgFps.ToString("0.0", Fmt)} FPS · {span}" : T("Starte ein Spiel – die Werte erscheinen hier.", "Start a game and the values appear here.");
        LowsNoteText.Text = span;

        TileAvg.Text = has ? live.AvgFps.ToString("0.0", Fmt) : "–";
        TileLow1.Text = has ? live.Low1Fps.ToString("0.0", Fmt) : "–";
        TileLow01.Text = has ? live.Low01Fps.ToString("0.0", Fmt) : "–";
        TileFpw.Text = has && s?.GpuPowerW is { } pw && pw > 1 ? (live.AvgFps / pw).ToString("0.00", Fmt) : "–";
        TileCpuW.Text = s?.CpuPowerW is { } cw ? cw.ToString("0", Fmt) : "–";
        TileCpuLoad.Text = s?.CpuLoadPct is { } cl ? cl.ToString("0", Fmt) : "–";

        if (s?.GpuPowerW is { } p && p * 1.25 > _powerMax) _powerMax = Math.Ceiling(p * 1.25 / 50) * 50;
        BarPower.Maximum = _powerMax;
        if (info.VramTotalMb is { } vt && vt > 0) BarVram.Maximum = vt;
        SetBar(BarCore, ValCore, s?.GpuCoreMhz, "0", " MHz");
        SetBar(BarMem, ValMem, s?.GpuMemMhz, "0", " MHz");
        SetBar(BarVolt, ValVolt, s?.GpuVoltMv, "0", " mV");
        SetBar(BarTemp, ValTemp, s?.GpuTempC, "0", " °C");
        SetBar(BarPower, ValPower, s?.GpuPowerW, "0", " W");
        SetBar(BarLoad, ValLoad, s?.GpuLoadPct, "0", Pct);
        BarVram.Value = s?.VramUsedMb;
        SetValue(ValVram, s?.VramUsedMb is { } vu ? (vu / 1024).ToString("0.0", Fmt) : null, " GB");
    }

    private static void SetBar(SegmentBar bar, TextBlock text, double? value, string format, string unit)
    {
        bar.Value = value;
        SetValue(text, value?.ToString(format, Fmt), unit);
    }

    /// <summary>Zahl groß, Einheit klein und grau (nur neu setzen, wenn sich etwas geändert hat).</summary>
    private static void SetValue(TextBlock text, string? number, string unit)
    {
        string key = (number ?? "–") + unit;
        if (Equals(text.Tag, key)) return;
        text.Tag = key;
        text.Inlines.Clear();
        text.Inlines.Add(new Run(number ?? "–"));
        if (number != null) text.Inlines.Add(new Run(unit) { FontSize = 11.5, Foreground = GrauText });
    }

    // ---------- Frametime-Graph ----------

    private void UpdateGraphHook()
    {
        bool want = _app != null && ShowsLiveValues;
        if (want == _renderHooked) return;
        _renderHooked = want;
        if (want)
        {
            _graphLastLoop = 0;
            CompositionTarget.Rendering += OnRendering;
        }
        else CompositionTarget.Rendering -= OnRendering;
    }

    /// <summary>Höchstens so oft pro Sekunde wird der Graph hier neu gezeichnet (das Overlay bleibt genau).</summary>
    internal const int GraphMaxFps = 60;

    /// <summary>Ist wieder ein Bild für den Graphen fällig? (Bildschirme mit 144 Hz würden sonst 144-mal zeichnen.)</summary>
    private bool GraphFrameDue(long now)
    {
        // kleine Toleranz, damit bei 60 Hz kein Bild übersprungen wird
        if (_graphLastDraw != 0 && now - _graphLastDraw < Stopwatch.Frequency / (GraphMaxFps + 4)) return false;
        _graphLastDraw = now;
        return true;
    }

    /// <summary>Wie im Overlay: mit kleiner, gleichbleibender Verzögerung zeichnen, damit die Linie gleichmäßig läuft.</summary>
    private void OnRendering(object? sender, EventArgs e)
    {
        if (_app == null) return;
        long now = Stopwatch.GetTimestamp();
        double freq = Stopwatch.Frequency;
        if (!GraphFrameDue(now)) return;
        double dt = _graphLastLoop == 0 ? 0 : (now - _graphLastLoop) / freq;
        _graphLastLoop = now;
        _graphDelay += (_app.Tracker.GraphDelaySeconds - _graphDelay) * (1 - Math.Exp(-dt / 0.5));
        double ps = VisualTreeHelper.GetDpi(LiveGraph).PixelsPerDip;
        long nowTs = _app.Tracker.CopyGraph(LiveGraph.Capacity(ps) + 1024, _graphFrames);
        long edge = (nowTs == 0 ? now : nowTs) - (long)(_graphDelay * freq);
        LiveGraph.SetFrames(_graphFrames, edge, ps);
    }

    // ---------- Liste der Messungen ----------

    /// <summary>Liste der letzten Messungen neu lesen.</summary>
    internal void RefreshList()
    {
        if (_app != null) FillList(MeasurementList.Read(_app.Settings.MeasurementFolderFull));
    }

    private void FillList(IEnumerable<MeasurementEntry> entries)
    {
        _items.Clear();
        foreach (var e in entries) _items.Add(new MeasurementListItem(e));
        EmptyText.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>„Kopieren“ auf einer Karte: Werte der Messung in die Zwischenablage (Afterburner-Textformat).</summary>
    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // sonst öffnet die Karte darunter zusätzlich die Datei
        if (_app == null || sender is not Button { Tag: MeasurementListItem item } button) return;
        string txt = Path.ChangeExtension(Path.Combine(_app.Settings.MeasurementFolderFull, item.Entry.File), ".txt");
        string? block = MeasurementList.ReadResultBlock(txt);
        button.Content = block == null ? T("Keine Werte", "No values") : await TryCopyAsync(block) ? T("Kopiert ✓", "Copied ✓") : T("Nochmal versuchen", "Try again");
        await System.Threading.Tasks.Task.Delay(1500);
        button.Content = T("Kopieren", "Copy");
    }

    /// <summary>In die Zwischenablage legen. Hält ein anderes Programm sie gerade offen, wird es kurz weiter versucht.</summary>
    private static async System.Threading.Tasks.Task<bool> TryCopyAsync(string text)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                await System.Threading.Tasks.Task.Delay(60);
            }
        }
        Log.Info("Kopieren fehlgeschlagen: Zwischenablage belegt");
        return false;
    }

    /// <summary>Karte antippen oder „Öffnen“: die gut lesbare Textdatei öffnen (fehlt sie, die Zusammenfassung).</summary>
    private void Card_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // der Knopf „Öffnen“ liegt auf der Karte: nur einmal öffnen
        if (_app == null || (sender as FrameworkElement)?.Tag is not MeasurementListItem item) return;
        string json = Path.Combine(_app.Settings.MeasurementFolderFull, item.Entry.File);
        string txt = Path.ChangeExtension(json, ".txt");
        try
        {
            Process.Start(new ProcessStartInfo(File.Exists(txt) ? txt : json) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Messung öffnen", ex);
        }
    }

    // ---------- Knöpfe ----------

    private void Nav_Click(object sender, RoutedEventArgs e) => NavMessen.IsChecked = true;

    private void Measure_Click(object sender, RoutedEventArgs e) => _app?.ToggleMeasurement();

    private void Overlay_Click(object sender, RoutedEventArgs e) => _app?.ToggleOverlay();

    private void Status_Click(object sender, RoutedEventArgs e) => _app?.ShowStatusWindow();

    private void Settings_Click(object sender, RoutedEventArgs e) => _app?.OpenSettings(this);

    private void RefreshList_Click(object sender, RoutedEventArgs e) => RefreshList();

    private void Folder_Click(object sender, RoutedEventArgs e) => _app?.OpenMeasurementFolder();

    private async void Permission_Click(object sender, RoutedEventArgs e)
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

    // ---------- Titelleiste ----------

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Maximiert ragt ein Fenster mit eigener Titelleiste etwas über den Bildschirm: Rand ausgleichen.</summary>
    private void UpdateMaximized()
    {
        bool max = WindowState == WindowState.Maximized;
        var frame = SystemParameters.WindowResizeBorderThickness;
        RootBorder.Margin = max ? new Thickness(frame.Left + 1, frame.Top + 1, frame.Right + 1, frame.Bottom + 1) : new Thickness(0);
        RootBorder.BorderThickness = new Thickness(max ? 0 : 1);
        MaxBtn.Content = max ? "\uE923" : "\uE922";
        MaxBtn.ToolTip = max ? T("Verkleinern", "Restore") : T("Maximieren", "Maximize");
    }

    // ---------- Schließen ----------

    internal void AllowClose() => _reallyClose = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_reallyClose || _app == null) return;
        var r = MessageBox.Show(this,
            T("Frame Loadout beenden?\n\n„Nein“ versteckt das Fenster nur – das Programm läuft dann im Infobereich der Taskleiste weiter (Tasten und Messen funktionieren weiter).",
              $"Exit Frame Loadout?\n\n“{NoButton}” only hides the window. The program keeps running in the notification area of the taskbar (hotkeys and measuring still work)."),
            "Frame Loadout", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        // Beenden erst nach diesem Schließvorgang (siehe MainWindow.OnClosing)
        e.Cancel = true;
        if (r == MessageBoxResult.Yes) Dispatcher.BeginInvoke(_app.Exit);
        else if (r == MessageBoxResult.No) Hide();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_renderHooked) CompositionTarget.Rendering -= OnRendering;
        _renderHooked = false;
        base.OnClosed(e);
    }

    // ---------- Vorschau ----------

    /// <summary>Hauptfenster mit Beispielwerten als PNG speichern (Aufruf "--fenstervorschau").</summary>
    internal static void RenderPreview(string path, bool measuring) => WindowPreview.Save(CreatePreview(measuring), path);

    private static AppWindow CreatePreview(bool measuring)
    {
        var w = new AppWindow(null) { Width = 1380, Height = 880 };
        var hw = new HardwareInfo
        {
            GpuName = "NVIDIA GeForce RTX 3070", GpuVendor = "NVIDIA", GpuBoardPartner = "MSI", GpuBoardName = "MSI GeForce RTX 3070 GAMING X TRIO",
            GpuDriver = "621.40", VramTotalMb = 8192, CpuName = "AMD Ryzen 7 5800X3D 8-Core Processor",
        };
        w.HardwareText.Text = HardwareLine(hw);
        w.GpuNameText.Text = hw.GpuDisplayName;
        w.RefreshStatus(measuring, false, "01:23", "Num *", null, false);
        var live = new LiveFrames
        {
            HasData = true, Fps = 76, FrametimeMs = 13.2, AvgFps = 75.7, Low1Fps = 58.2, Low01Fps = 49.6, LowsFromRecording = measuring,
        };
        var s = new SensorSample
        {
            GpuTempC = 66, GpuLoadPct = 98, GpuPowerW = 214.6, GpuCoreMhz = 1905, GpuMemMhz = 7001, GpuVoltMv = 1050,
            VramUsedMb = 6420, CpuLoadPct = 31, CpuPowerW = 78,
        };
        w.RefreshLive(live, s, hw, "Cyberpunk2077.exe");

        var rnd = new Random(5);
        const long freq = 10_000_000;
        long edge = 1000 * freq;
        const int n = 1400;
        var frames = new List<FrameSample>(n);
        for (int i = 0; i < n; i++)
        {
            double t = -18 + (i + 1) * 18.0 / n;
            frames.Add(new FrameSample(edge + (long)(t * freq), 12.4 + rnd.NextDouble() * 1.8 + (i % 260 == 0 ? 11 : 0)));
        }
        w.LiveGraph.SetFrames(frames, edge, 1);

        var now = new DateTime(2026, 11, 30, 22, 44, 0);
        w.FillList(new[]
        {
            new MeasurementEntry("a.json", now, "NVIDIA GeForce RTX 3070", "Cyberpunk 2077", 75.7, 58.2, 135, "Undervolt", "NVIDIA", "MSI"),
            new MeasurementEntry("b.json", now.AddMinutes(-9), "NVIDIA GeForce RTX 3070", "Cyberpunk 2077", 74.9, 57.1, 214, "Werkszustand", "NVIDIA", "MSI"),
            new MeasurementEntry("c.json", now.AddMinutes(-31), "NVIDIA GeForce RTX 3070", "Rocket League", 248.3, 171.5, 162, null, "NVIDIA", "MSI"),
            new MeasurementEntry("d.json", now.AddDays(-1), "NVIDIA GeForce RTX 3070", "Rocket League", 239.2, 131.1, 128, "Undervolt", "NVIDIA", "MSI"),
        });
        return w;
    }
}
