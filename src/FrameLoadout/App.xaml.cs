using System;
using System.Linq;
using System.Threading;
using System.Windows;
using static FrameLoadout.Lang;

namespace FrameLoadout;

public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, a) =>
        {
            Log.Error("Unerwarteter Fehler", a.Exception);
            a.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("Absturz", a.ExceptionObject as Exception);

        if (e.Args.Length >= 1 && e.Args[0] == Native.PerfLogPermission.Argument)
        {
            // Zweiter Start mit Administratorrechten vom Knopf „Berechtigung einrichten“: nur eintragen, sofort beenden.
            Shutdown(Native.PerfLogPermission.AddMember(e.Args.Length >= 2 ? e.Args[1] : null));
            return;
        }
        // Zum Ansehen der Vorschaubilder in einer bestimmten Sprache: --fenstervorschau --sprache en
        int li = Array.IndexOf(e.Args, "--sprache");
        Set(li >= 0 && li + 1 < e.Args.Length ? e.Args[li + 1] : AppSettings.ReadLanguage());

        if (e.Args.Contains("--selbsttest"))
        {
            _ = SelfTest.Run(e.Args); // läuft weiter und beendet das Programm selbst
            return;
        }
        if (e.Args.Contains("--spannungstest"))
        {
            Sensors.NvApiVoltage.Probe(System.IO.Path.Combine(AppContext.BaseDirectory, "spannungstest.txt"));
            Shutdown();
            return;
        }
        if (e.Args.Contains("--sensorvergleich"))
        {
            SensorCompare.Run(e.Args);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--bilddiagnose"))
        {
            Frames.PresentDiagnose.Run(e.Args);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--auswerten"))
        {
            SelfTest.Evaluate(e.Args);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--textdatei"))
        {
            // Textdatei für vorhandene Messungen nachträglich anlegen: --textdatei messung1.json [messung2.json ...]
            int ti = Array.IndexOf(e.Args, "--textdatei");
            for (int a = ti + 1; a < e.Args.Length; a++)
            {
                try { Measurement.MeasurementController.RewriteText(e.Args[a]); }
                catch (Exception ex) { Log.Error("Textdatei " + e.Args[a], ex); }
            }
            Shutdown();
            return;
        }
        if (e.Args.Contains("--gegenprobe"))
        {
            CrossCheck.Run(e.Args);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--lastfenster"))
        {
            SelfTest.LoadWindow(e.Args);
            return;
        }
        if (e.Args.Contains("--fenstervorschau"))
        {
            UI.MainWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "hauptfenster-vorschau.png"), false);
            UI.MainWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "hauptfenster-vorschau-messung.png"), true);
            UI.MainWindow.RenderPermissionPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "hauptfenster-vorschau-berechtigung.png"));
            UI.SettingsWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "einstellungen-vorschau.png"));
            UI.MeasurementInfoWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "ergebnis-vorschau.png"));
            UI.AppWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "app-fenster-vorschau.png"), false);
            UI.AppWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "app-fenster-vorschau-messung.png"), true);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--tontest"))
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "ton-test.txt"),
                UI.Tones.SelfTest() + Environment.NewLine +
                "Exklusives Vollbild gerade aktiv: " + (Native.Fullscreen.GameOwnsScreen() ? "ja" : "nein") + Environment.NewLine);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--overlaytest"))
        {
            UI.OverlayWindow.PlacementTest(System.IO.Path.Combine(AppContext.BaseDirectory, "overlay-test.txt"));
            UI.OverlayWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "overlay-vorschau-50.png"), 50);
            UI.OverlayWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "overlay-vorschau-0.png"), 0);
            UI.OverlayWindow.RenderPreview(System.IO.Path.Combine(AppContext.BaseDirectory, "overlay-vorschau-entsperrt.png"), 60, true);
            Shutdown();
            return;
        }
        if (e.Args.Contains("--vorschau"))
        {
            SelfTest.RenderPreview();
            Shutdown();
            return;
        }

        _mutex = new Mutex(true, "FrameLoadout-EinzelInstanz", out bool created);
        if (!created && e.Args.Contains(Native.PerfLogPermission.RestartArgument))
        {
            // Neustart als Administrator: warten, bis sich der alte Start beendet hat
            try { created = _mutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { created = true; }
        }
        _ownsMutex = created;
        if (!created)
        {
            MessageBox.Show(T("Frame Loadout läuft bereits.\nDas Symbol findest du im Infobereich der Taskleiste (unten rechts).",
                    "Frame Loadout is already running.\nYou find its icon in the notification area of the taskbar (bottom right)."),
                "Frame Loadout", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Log.Info("Start Frame Loadout " + AppInfo.Version);
        _controller = new AppController();
        _controller.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        if (_ownsMutex)
        {
            try { _mutex?.ReleaseMutex(); }
            catch (ApplicationException) { /* gehörte nicht (mehr) diesem Thread */ }
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}

internal static class AppInfo
{
    public static string Version =>
        typeof(AppInfo).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";
}
