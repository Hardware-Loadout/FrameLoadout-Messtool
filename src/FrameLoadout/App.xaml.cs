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

        if (Diagnostics.CommandLine.TryRun(e.Args)) return; // Prüfwerkzeug statt des normalen Programms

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
