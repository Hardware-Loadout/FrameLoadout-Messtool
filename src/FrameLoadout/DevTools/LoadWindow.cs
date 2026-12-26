using System;
using System.Diagnostics;
using System.Windows;

namespace FrameLoadout.Diagnostics;

internal static class LoadWindow
{
    /// <summary>Testfenster mit Dauer-Animation ("--lastfenster [Sekunden]"), damit ohne Spiel Bilder entstehen.</summary>
    public static void Show(string[] args)
    {
        int seconds = 10;
        int i = Array.IndexOf(args, "--lastfenster");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int s)) seconds = Math.Clamp(s, 2, 600);

        var box = new System.Windows.Shapes.Rectangle { Width = 80, Height = 80, Fill = System.Windows.Media.Brushes.White };
        var canvas = new System.Windows.Controls.Canvas { Background = System.Windows.Media.Brushes.DarkSlateBlue };
        canvas.Children.Add(box);
        var w = new Window { Title = "Frame Loadout Lasttest", Width = 640, Height = 360, Content = canvas, Left = 200, Top = 200 };
        var sw = Stopwatch.StartNew();
        System.Windows.Media.CompositionTarget.Rendering += (_, _) =>
        {
            double t = sw.Elapsed.TotalSeconds;
            System.Windows.Controls.Canvas.SetLeft(box, (t * 300) % 560);
            System.Windows.Controls.Canvas.SetTop(box, 140);
            canvas.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)(t * 40 % 255), 40, 90));
            if (t > seconds) Application.Current.Shutdown();
        };
        w.Show();
        w.Activate();
    }
}
