using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using FrameLoadout.Native;
using FrameLoadout.Sensors;
using FrameLoadout.UI;
using static FrameLoadout.Lang;

namespace FrameLoadout;

/// <summary>Steuert alles: Messung, Overlay, Tasten, Fenster.</summary>
internal sealed class AppController : IDisposable
{
    private static CultureInfo Fmt => Lang.Culture; // Komma oder Punkt, je nach Sprache
    private const string AppTitle = "Frame Loadout";

    private OverlayWindow? _overlay;
    private AppWindow? _window; // großes Hauptfenster
    private MainWindow? _main;  // kleines Statusfenster
    private HotkeyManager? _hotkeys;
    private TrayIcon? _tray;
    private DispatcherTimer? _timer;
    private int _tick;
    private readonly Dictionary<int, (string? Name, long Ts)> _nameCache = new();
    private string? _hotkeyWarning;

    public AppSettings Settings { get; private set; } = new();
    public SensorHub Sensors { get; private set; } = null!;
    public PresentTracker Tracker { get; } = new();
    public FrameCapture Capture { get; private set; } = null!;
    public MeasurementController Measure { get; private set; } = null!;

    public bool OverlayVisible => _overlay?.IsVisible == true;

    /// <summary>
    /// true = Das Overlay ist eingeschaltet, aber gerade nicht zu sehen, weil ein Spiel im exklusiven Vollbild läuft.
    /// Die Messung läuft in diesem Fall ganz normal weiter.
    /// </summary>
    public bool OverlayHiddenByGame { get; private set; }

    private bool _hiddenHintPending; // Hinweis-Sprechblase zeigen, sobald das Spiel den Bildschirm wieder freigibt
    private bool _hiddenHintShown;   // nur einmal je Programmlauf
    public string? CurrentProcessName { get; private set; }
    private MeasurementFile? _lastResult; // für die Anzeige „Letzte Messung“ (folgt der eingestellten Sprache)
    public string? LastResultText => _lastResult == null ? null : ResultText(_lastResult, LastFolderFile);
    public string? LastFolderFile { get; private set; }

    public string? WarningText
    {
        get
        {
            var parts = new List<string>();
            if (!Capture.IsRunning && Capture.Error != null) parts.Add(Capture.Error);
            if (_hotkeyWarning != null) parts.Add(_hotkeyWarning);
            return parts.Count == 0 ? null : string.Join("\n", parts);
        }
    }

    public void Start()
    {
        Settings = AppSettings.Load();
        Set(Settings.Sprache);
        // Vor dem ersten Fenster festlegen: ohne Grafikkarte zeichnen (kein Grafikspeicher, nichts weg vom Spiel).
        if (!Settings.FensterMitGrafikkarte)
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Log.Info(Settings.FensterMitGrafikkarte ? "Fenster: mit Grafikkarte gezeichnet" : "Fenster: ohne Grafikkarte gezeichnet (kein Grafikspeicher)");
        Tones.Enabled = Settings.Signaltoene;
        Sensors = new SensorHub(Settings.AbfrageIntervallMs);
        Sensors.Info.GpuBoardName = CardNames.Get(Settings.KartenNamen, Sensors.Info.GpuPciId, Sensors.Info.GpuSubsystemId);
        if (Sensors.Info.GpuBoardName != null) Log.Info("Kartenname: " + Sensors.Info.GpuBoardName);
        Capture = new FrameCapture(Tracker);
        if (!Capture.Start()) Log.Error("FPS-Messung nicht gestartet: " + Capture.Error);
        Measure = new MeasurementController(Tracker, Sensors);

        _overlay = new OverlayWindow();
        _overlay.ApplySettings(Settings);
        _overlay.AttachTracker(Tracker);
        _overlay.UserChanged += SaveOverlayLook;

        _main = new MainWindow(this);
        _window = new AppWindow(this);
        _window.Show();

        _hotkeys = new HotkeyManager();
        _hotkeys.Pressed += OnHotkey;
        RegisterHotkeys();

        _tray = new TrayIcon(this);

        if (Settings.OverlayBeimStart) ToggleOverlay();

        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        _main.Refresh();
    }

    private void RegisterHotkeys()
    {
        if (_hotkeys == null) return;
        var problems = new List<string>();
        var o = HotkeyDef.Parse(Settings.TasteOverlay);
        var m = HotkeyDef.Parse(Settings.TasteMessung);
        if (!_hotkeys.Register(HotkeyManager.IdOverlay, o)) problems.Add(o?.Display() ?? "?");
        if (!_hotkeys.Register(HotkeyManager.IdMeasure, m)) problems.Add(m?.Display() ?? "?");
        _hotkeyWarning = problems.Count == 0
            ? null
            : T($"Taste(n) {string.Join(", ", problems)} werden schon von einem anderen Programm benutzt. Bitte in den Einstellungen andere wählen.",
                $"Another program already uses: {string.Join(", ", problems)}. Please choose different keys in the settings.");
        if (_hotkeyWarning != null) Log.Error(_hotkeyWarning);
    }

    private void OnHotkey(int id)
    {
        if (id == HotkeyManager.IdOverlay) ToggleOverlay();
        else if (id == HotkeyManager.IdMeasure) ToggleMeasurement();
    }

    private void Tick()
    {
        _tick++;
        try
        {
            if (_tick % 2 == 0)
            {
                long d0 = Diag.Begin();
                int fg = Win32.GetForegroundProcessId();
                bool allowed = fg > 0 && !IsIgnored(fg);
                Tracker.Update(fg, allowed);
                int target = Tracker.TargetPid;
                CurrentProcessName = target == 0 ? null : ProcessName(target);
                if (Measure.IsRunning) Measure.NoteProcess(target);
                Diag.End("Spiel-Auswahl", d0);
            }

            if (Measure.IsRunning && Settings.FesteMessdauerSekunden > 0 &&
                Measure.Elapsed.TotalSeconds >= Settings.FesteMessdauerSekunden)
                _ = StopMeasurementAsync();

            if (_tick % 2 == 0 && _window is { ShowsLiveValues: true })
            {
                long d6 = Diag.Begin();
                _window.RefreshLive(Tracker.GetLive(), Sensors.Latest, Sensors.Info, CurrentProcessName);
                Diag.End("Mess-Seite", d6);
            }

            if (_overlay is { IsVisible: true })
            {
                // Zahlen 5-mal pro Sekunde. Der Graph zeichnet sich selbst (bis zu 60-mal pro Sekunde).
                if (_tick % 2 == 0)
                {
                    long d1 = Diag.Begin();
                    var live = Tracker.GetLive();
                    Diag.End("Werte berechnen", d1);
                    long d2 = Diag.Begin();
                    _overlay.UpdateText(live, Sensors.Latest, Sensors.Info, CurrentProcessName, Measure.IsRunning, Measure.Elapsed);
                    Diag.End("Zahlen setzen", d2);
                }
                if (_tick % 10 == 0)
                {
                    long d3 = Diag.Begin();
                    _overlay.KeepOnTop();
                    Diag.End("Nach vorne holen", d3);
                }
            }

            if (_tick % 5 == 0)
            {
                CheckOverlayHidden();
                long d4 = Diag.Begin();
                if (_main is { IsVisible: true }) _main.Refresh();
                RefreshWindowStatus();
                Diag.End("Hauptfenster", d4);
                long d5 = Diag.Begin();
                _tray?.SetStatus(Measure.IsRunning ? $"{AppTitle} – {T("Messung läuft", "measuring")} ({Measure.Elapsed:mm\\:ss})" : AppTitle);
                Diag.End("Taskleisten-Symbol", d5);
            }

            if (_tick % 20 == 0) TrimWhenInBackground();
        }
        catch (Exception ex)
        {
            Log.Error("Tick", ex);
        }
    }

    private void RefreshWindowStatus()
    {
        if (_window is not { IsVisible: true }) return;
        // Fehlt nur die Berechtigung, steht das oben im Fenster mit Knopf – nicht noch einmal als langer Text.
        bool needs = Capture.NeedsPermission;
        _window.RefreshStatus(Measure.IsRunning, Measure.IsStopping, $"{Measure.Elapsed:mm\\:ss}",
            HotkeyDef.DisplayOf(Settings.TasteMessung), needs ? _hotkeyWarning : WarningText, needs);
    }

    /// <summary>
    /// Zweimal pro Sekunde prüfen, ob ein Spiel im exklusiven Vollbild das Overlay verdeckt.
    /// Beim Eintreten: Signalton. Danach (sobald wieder etwas zu sehen ist) einmalig ein Hinweis mit Tipp.
    /// </summary>
    private void CheckOverlayHidden()
    {
        bool exclusive = Fullscreen.GameOwnsScreen();
        // Verdeckt ist das Overlay nur, wenn es auf demselben Bildschirm liegt wie das Spiel.
        bool hidden = OverlayVisible && exclusive && _overlay!.SharesScreenWith(Win32.GetForegroundWindow());
        if (hidden && !OverlayHiddenByGame)
        {
            Tones.OverlayHidden();
            Log.Info($"Overlay nicht sichtbar: {CurrentProcessName ?? "Spiel"} läuft im exklusiven Vollbild. Messung läuft weiter.");
            _hiddenHintPending = !_hiddenHintShown;
        }
        OverlayHiddenByGame = hidden;

        if (_hiddenHintPending && !exclusive)
        {
            _hiddenHintPending = false;
            _hiddenHintShown = true;
            _tray?.ShowBalloon(T("Overlay war im Spiel nicht zu sehen", "The overlay was hidden in the game"),
                T("Das Spiel lief im exklusiven Vollbild. Gemessen wurde trotzdem. Tipp: im Spiel „Randlos“ wählen oder das Overlay in den Einstellungen auf einen anderen Bildschirm legen.",
                  "The game ran in exclusive fullscreen. Measuring still worked. Tip: choose “Borderless” in the game or put the overlay on another monitor in the settings."));
        }
    }

    private long _backgroundSince; // Zeitpunkt (Stopwatch), seit dem kein Fenster zu sehen ist; 0 = Fenster offen
    private bool _trimmed;

    /// <summary>
    /// Läuft Frame Loadout nur im Hintergrund (Fenster versteckt oder minimiert, z. B. beim Zocken),
    /// einmal unbenutzten Speicher an Windows zurückgeben. Nicht während einer Messung.
    /// </summary>
    private void TrimWhenInBackground()
    {
        bool shown = _window is { IsVisible: true } w && w.WindowState != WindowState.Minimized ||
                     _main is { IsVisible: true } m && m.WindowState != WindowState.Minimized;
        long now = Stopwatch.GetTimestamp();
        if (shown)
        {
            _backgroundSince = 0;
            _trimmed = false;
            return;
        }
        if (_backgroundSince == 0) _backgroundSince = now;
        double seconds = (now - _backgroundSince) / (double)Stopwatch.Frequency;
        if (!MemoryTrim.ShouldTrim(shown, seconds, Measure.IsRunning || Measure.IsStopping, _trimmed)) return;
        _trimmed = true;
        long d = Diag.Begin();
        double mb = MemoryTrim.Run();
        Diag.End("Speicher aufräumen", d);
        Log.Info($"Im Hintergrund: Speicher aufgeräumt ({mb:0} MB an Windows zurückgegeben, jetzt {Environment.WorkingSet / 1048576.0:0} MB)");
    }

    private string? ProcessName(int pid)
    {
        long now = Stopwatch.GetTimestamp();
        if (_nameCache.TryGetValue(pid, out var c) && now - c.Ts < Stopwatch.Frequency * 10) return c.Name;
        string? name = Win32.GetProcessImageName(pid);
        _nameCache[pid] = (name, now);
        if (_nameCache.Count > 500) _nameCache.Clear();
        return name;
    }

    private bool IsIgnored(int pid)
    {
        if (pid == Environment.ProcessId) return true;
        string? name = ProcessName(pid);
        if (name == null) return false;
        return Settings.IgnorierteProzesse.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
    }

    // ---------- Aktionen ----------

    public void ToggleOverlay()
    {
        if (_overlay == null) return;
        if (_overlay.IsVisible)
        {
            _overlay.Hide();
        }
        else
        {
            _overlay.Show();
            _overlay.UpdateText(Tracker.GetLive(), Sensors.Latest, Sensors.Info, CurrentProcessName, Measure.IsRunning, Measure.Elapsed);
            _overlay.PlaceInCorner();
            _overlay.KeepOnTop();
        }
        _main?.Refresh();
    }

    /// <summary>Über das Schloss im Overlay geändert: Lage, Größe und Deckkraft gleich merken.</summary>
    private void SaveOverlayLook(OverlayLook look)
    {
        Settings.OverlayEcke = look.Position;
        Settings.OverlayFreiX = Math.Round(look.FreeX, 4);
        Settings.OverlayFreiY = Math.Round(look.FreeY, 4);
        Settings.OverlayBildschirm = look.Screen;
        Settings.OverlayGroesse = Math.Round(look.Scale, 2);
        Settings.OverlayDeckkraft = look.Opacity;
        Settings.Sanitize();
        Settings.Save();
    }

    public void ToggleMeasurement()
    {
        if (Measure.IsStopping) return;
        if (Measure.IsRunning) _ = StopMeasurementAsync();
        else
        {
            Measure.Start();
            Tones.MeasurementStarted();
            _main?.Refresh();
        }
    }

    private async Task StopMeasurementAsync()
    {
        if (!Measure.IsRunning) return;
        Tones.MeasurementStopped();
        try
        {
            var r = await Measure.StopAsync(Sensors.Info, Settings);
            _main?.Refresh();
            if (r == null) return;
            _window?.RefreshList();

            LastFolderFile = r.JsonPath;
            _lastResult = r.File;

            if (Settings.FensterNachMessung)
            {
                var dlg = new MeasurementInfoWindow(r, Settings.LetzteAngaben);
                if (dlg.ShowDialog() == true && dlg.Info != null)
                {
                    r.File.UserInfo = dlg.Info;
                    ResultFiles.WriteJson(r);
                    TextReport.Write(r);
                    dlg.RememberInputs(Settings.LetzteAngaben);
                    Settings.Save();
                    _window?.RefreshList();
                }
            }
            else
            {
                _tray?.ShowBalloon(T("Messung gespeichert", "Measurement saved"), LastResultText ?? "");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Messung speichern", ex);
            MessageBox.Show(T("Die Messung konnte nicht gespeichert werden:\n", "The measurement could not be saved:\n") + ex.Message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        _main?.Refresh();
    }

    private static string ResultText(MeasurementFile f, string? path)
    {
        var d = f.Fps.Displayed;
        string text = d.Avg is { } avg
            ? T("Ø ", "Avg ") + $"{avg.ToString("0.0", Fmt)} FPS · 1{Pct} {Num(d.Low1)} · {T("0,1 %", "0.1%")} {Num(d.Low01)} · {Num(f.Gpu.PowerAvgW)} W"
            : T("Keine Bilder erfasst – lief ein Spiel im Vordergrund?", "No frames recorded. Was a game in the foreground?");
        return Path.GetFileName(path) + "\n" + text;
    }

    private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.#", Fmt) : T("n. v.", "n/a");

    public void OpenSettings(Window owner)
    {
        _hotkeys?.UnregisterAll(); // sonst kommen die Tasten im Einstellungsfenster nicht an
        // Das Overlay ist während der Einstellungen zu sehen: Lage, Größe und Deckkraft zeigen sich sofort.
        bool wasVisible = OverlayVisible;
        if (!wasVisible) ToggleOverlay();
        if (_overlay != null) _overlay.LockAvailable = false; // hier gilt der Knopf Verschieben
        var w = new SettingsWindow(Settings, _overlay, Sensors.Info) { Owner = owner };
        w.ShowDialog();
        if (_overlay != null) _overlay.LockAvailable = true;
        Set(Settings.Sprache);     // vor den Tasten: deren Warnung ist auch übersetzt
        RegisterHotkeys();
        Sensors.IntervalMs = Settings.AbfrageIntervallMs;
        Tones.Enabled = Settings.Signaltoene;
        _overlay?.ApplySettings(Settings); // gespeicherter Stand (bei "Abbrechen" der alte)
        if (!wasVisible && OverlayVisible) ToggleOverlay();
        _main?.Refresh();
        _window?.ApplySettings();
        _window?.RefreshList();
    }

    private bool _permissionBusy;

    /// <summary>
    /// Knopf „Berechtigung einrichten“: Benutzer (mit Windows-Frage) in „Leistungsprotokollbenutzer“ eintragen.
    /// Windows übernimmt das erst nach dem Ab-/Anmelden – bis dahin wird ein Neustart als Administrator angeboten.
    /// </summary>
    public async Task SetupPermissionAsync(Window owner)
    {
        if (_permissionBusy) return;
        _permissionBusy = true;
        try
        {
            int code = -1;
            var outcome = await Task.Run(() => PerfLogPermission.Request(out code));
            string? head = outcome switch
            {
                PerfLogPermission.Outcome.Added => T("Erledigt: Dein Windows-Benutzer ist jetzt in der Gruppe „Leistungsprotokollbenutzer“.", "Done: your Windows user is now in the group “Performance Log Users”."),
                PerfLogPermission.Outcome.AlreadyMember => T("Dein Windows-Benutzer ist schon in der Gruppe „Leistungsprotokollbenutzer“ eingetragen.", "Your Windows user is already in the group “Performance Log Users”."),
                _ => null,
            };
            if (outcome == PerfLogPermission.Outcome.Cancelled) return;
            if (head == null)
            {
                MessageBox.Show(owner,
                    T($"Die Berechtigung konnte nicht eingerichtet werden (Code {code}).\n\n" +
                      "Ersatzweise: Frame Loadout beenden und per Rechtsklick „Als Administrator ausführen“ starten.",
                      $"The permission could not be set up (code {code}).\n\n" +
                      "Alternative: exit Frame Loadout, right-click it and choose “Run as administrator”."),
                    AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var answer = MessageBox.Show(owner,
                head + "\n\n" + T("Windows übernimmt das erst nach einem Ab- und Anmelden (oder einem Neustart des PCs). " +
                "Danach misst Frame Loadout ganz normal mit Doppelklick.\n\n" +
                "Soll Frame Loadout bis dahin jetzt als Administrator neu starten? Dann kannst du sofort messen.",
                "Windows applies this after you sign out and in again (or restart the PC). " +
                "From then on Frame Loadout measures with a normal double-click.\n\n" +
                "Restart Frame Loadout as administrator until then? You can measure right away."),
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (answer == MessageBoxResult.Yes && !Measure.IsRunning && PerfLogPermission.RestartElevated())
            {
                Log.Info("Neustart als Administrator");
                Exit();
            }
        }
        finally
        {
            _permissionBusy = false;
        }
    }

    public void OpenMeasurementFolder()
    {
        try
        {
            string folder = Settings.MeasurementFolderFull;
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex) when (Directory.Exists(AppSettings.FallbackFolder))
            {
                Log.Info("Messordner nicht erreichbar, öffne den Ersatzordner: " + ex.Message);
                folder = AppSettings.FallbackFolder;
            }
            // Voller Pfad zum Windows-Explorer, damit kein gleichnamiges fremdes Programm gestartet werden kann.
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Messordner öffnen", ex);
        }
    }

    public void ShowMainWindow() => _window?.ShowFront();

    public void ShowStatusWindow() => _main?.ShowFromTray();

    /// <summary>Programm beenden. Läuft gerade eine Messung, wird vorher gefragt (sie ginge sonst verloren).</summary>
    public void Exit()
    {
        if (Measure.IsRunning || Measure.IsStopping)
        {
            var answer = MessageBox.Show(
                T("Es läuft gerade eine Messung. Wenn du jetzt beendest, geht sie verloren.\n\nTrotzdem beenden?",
                  "A measurement is running. If you exit now, it is lost.\n\nExit anyway?"),
                AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
        }
        _main?.AllowClose();
        _window?.AllowClose();
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        _timer?.Stop();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        Capture?.Dispose();
        Sensors?.Dispose();
        Log.Info("Ende");
    }
}
