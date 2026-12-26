using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameLoadout.Frames;
using FrameLoadout.Native;
using FrameLoadout.Sensors;
using Forms = System.Windows.Forms;

namespace FrameLoadout.UI;

// Kontrollbilder und Prüflauf des Overlays (nur im Entwickler-Build).
public partial class OverlayWindow
{
    /// <summary>Overlay mit Beispielwerten als PNG speichern (nur zur Design-Kontrolle).</summary>
    internal static void RenderPreview(string path, int opacityPercent = 100, bool unlocked = false)
    {
        var w = new OverlayWindow();
        w.ApplyLook("ObenLinks", 0, 0, 1.0, opacityPercent);
        if (unlocked)
        {
            w.Root.BorderBrush = BorderMove;
            w.ShowEditControls(true);
        }
        var rnd = new Random(3);
        int n = 8 * 140;
        const long freq = 10_000_000;
        long edge = 1000 * freq;
        var frames = new List<FrameSample>(n);
        for (int i = 0; i < n; i++)
        {
            double t = -8 + (i + 1) * 8.0 / n;
            frames.Add(new FrameSample(edge + (long)(t * freq), 7.1 + rnd.NextDouble() * 0.9 + (i % 230 == 0 ? 9 : 0)));
        }
        var live = new LiveFrames { HasData = true, Fps = 137, FrametimeMs = 7.3, AvgFps = 131, Low1Fps = 104, Low01Fps = 88, Source = FrameSource.Dxgi };
        var s = new SensorSample
        {
            GpuTempC = 64, GpuLoadPct = 98, GpuPowerW = 218.4, GpuCoreMhz = 1920, GpuMemMhz = 7001, GpuVoltMv = 1068.75,
            VramUsedMb = 6420, FanPct = 54, FanRpm = 1650, CpuLoadPct = 23, CpuPowerW = 64, RamUsedMb = 14600,
        };
        var hw = new HardwareInfo { GpuName = "NVIDIA GeForce RTX 3070", VramTotalMb = 8192, RamTotalMb = 32768 };
        w.UpdateText(live, s, hw, "Cyberpunk2077.exe", !unlocked, TimeSpan.FromSeconds(42));
        w.Graph.SetFrames(frames, edge, 2);
        w.Graph.Width = 272;

        var root = w.Root;
        w.Content = null;
        var host = new Border
        {
            Padding = new Thickness(24),
            Background = new LinearGradientBrush(Color.FromRgb(0x5A, 0x6B, 0x7A), Color.FromRgb(0x2B, 0x22, 0x1C), 45),
            Child = root,
        };
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        const double scale = 2;
        var bmp = new RenderTargetBitmap((int)(host.ActualWidth * scale), (int)(host.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = File.Create(path)) enc.Save(fs);
        w.Close();

        // Kontrollbild der Live-Linie (eigener Zeichenweg im laufenden Overlay), 2-fach vergrößert
        var live2 = GraphLayer.RenderTest(frames, 272 * 2, 50 * 2, 2);
        var enc2 = new PngBitmapEncoder();
        enc2.Frames.Add(BitmapFrame.Create(live2));
        using var fs2 = File.Create(Path.Combine(Path.GetDirectoryName(path)!, "overlay-linie-live.png"));
        enc2.Save(fs2);
    }

    /// <summary>
    /// Kontrolle für Lage, Deckkraft und Verschieben: zeigt das Overlay kurz an, probiert alle Plätze durch
    /// und schreibt das Ergebnis in eine Textdatei.
    /// </summary>
    internal static void PlacementTest(string path)
    {
        var sb = new System.Text.StringBuilder();
        var w = new OverlayWindow();
        w.Show();
        w.UpdateLayout();
        CheckAllPlaces(sb, w);
        CheckOpacityAndDrag(sb, w);
        CheckLock(sb, w);
        w.Close();
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>Jeden Platz auf jedem angeschlossenen Bildschirm ausprobieren. "innen" = liegt ganz auf diesem Bildschirm.</summary>
    private static void CheckAllPlaces(System.Text.StringBuilder sb, OverlayWindow w)
    {
        foreach (var screen in Forms.Screen.AllScreens)
        {
            string name = screen.Primary ? "" : screen.DeviceName;
            var b = screen.Bounds;
            sb.AppendLine(CultureInfo.InvariantCulture, $"Bildschirm {screen.DeviceName}{(screen.Primary ? " (Haupt)" : "")}: links {b.Left}, oben {b.Top}, {b.Width} x {b.Height}");
            foreach (string pos in AppSettings.OverlayLagen)
            {
                w.ApplyLook(pos, 0.25, 0.75, 1.0, 60, name);
                w.UpdateLayout();
                w.PlaceInCorner();
                WindowRect.TryGet(w._hwnd, out var r);
                bool inside = r.Left >= b.Left && r.Top >= b.Top && r.Right <= b.Right && r.Bottom <= b.Bottom;
                sb.AppendLine(CultureInfo.InvariantCulture, $"  {pos,-12} links {r.Left,6}  oben {r.Top,6}  {(inside ? "innen" : "AUSSERHALB")}");
            }
        }
    }

    /// <summary>Schloss, Ziehen, Ecken-Griffe und Deckkraft-Regler prüfen (ohne echte Maus).</summary>
    private static void CheckLock(System.Text.StringBuilder sb, OverlayWindow w)
    {
        static string Ja(bool ok) => ok ? "ja" : "NEIN";
        static MouseButtonEventArgs Taste(RoutedEvent e) => new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = e };
        WindowRect.Rect Lage()
        {
            WindowRect.TryGet(w._hwnd, out var r);
            return r;
        }
        bool Through() => (Win32.GetWindowLongPtr(w._hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TRANSPARENT) != 0;
        void Zieh(UIElement an, int dx, int dy)
        {
            w._testCursor = new Win32.POINT { X = 1000, Y = 1000 };
            an.RaiseEvent(Taste(UIElement.MouseLeftButtonDownEvent));
            w._testCursor = new Win32.POINT { X = 1000 + dx, Y = 1000 + dy };
            w.RaiseEvent(Taste(UIElement.MouseLeftButtonUpEvent));
        }

        OverlayLook? gemeldet = null;
        w.UserChanged += l => gemeldet = l;
        w.ApplyLook("ObenLinks", 0, 0, 1.0, 90);
        w.UpdateLayout();
        w.PlaceInCorner();
        sb.AppendLine("Schloss:");
        w.SetLockHover(true);
        sb.AppendLine("  Maus auf dem Schloss, klickbar: " + Ja(!Through()));
        w.SetLockHover(false);
        sb.AppendLine("  Maus daneben, durchklickbar: " + Ja(Through()));
        w.LockBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        w.UpdateLayout();
        sb.AppendLine("  Entsperrt, anfassbar mit Griffen und Regler: " + Ja(w.MoveMode && !Through() && w.Grips.IsVisible && w.OpacityPanel.IsVisible));

        var a = Lage();
        Zieh(w, 0, 0);
        sb.AppendLine("  Nur angeklickt, Platz bleibt oben links: " + Ja(w._corner == "ObenLinks"));
        Zieh(w, 300, 150);
        var b = Lage();
        sb.AppendLine($"  Verschoben um {b.Left - a.Left} / {b.Top - a.Top} (erwartet 300 / 150): " + Ja(b.Left - a.Left == 300 && b.Top - a.Top == 150));

        foreach (Border grip in w.Grips.Children)
        {
            int ecke = int.Parse((string)grip.Tag, CultureInfo.InvariantCulture);
            bool left = ecke is 0 or 2, top = ecke is 0 or 1;
            foreach (int weg in new[] { 60, -60 }) // nach außen, dann nach innen
            {
                var v = Lage();
                Zieh(grip, left ? -weg : weg, top ? -weg : weg);
                w.UpdateLayout();
                var n = Lage();
                bool fest = Math.Abs(left ? n.Right - v.Right : n.Left - v.Left) <= 2 && Math.Abs(top ? n.Bottom - v.Bottom : n.Top - v.Top) <= 2;
                sb.AppendLine($"  Ecke {ecke} um {weg}: Breite {v.Width} -> {n.Width}, Gegenecke fest: " + Ja(fest && (weg > 0 ? n.Width > v.Width : n.Width < v.Width)));
            }
        }

        w.OpacityBar.Value = 35;
        w.ReportNow();
        sb.AppendLine("  Gemeldet zum Speichern: " + (gemeldet is { } g
            ? string.Create(CultureInfo.InvariantCulture, $"{g.Position}, Größe {g.Scale:0.00}, Deckkraft {g.Opacity} % ") + Ja(g.Opacity == 35 && g.Position == "Frei")
            : "NEIN"));
        w.LockBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        sb.AppendLine("  Wieder gesperrt, durchklickbar, Bedienung weg: " + Ja(!w.MoveMode && Through() && w.Grips.Visibility != Visibility.Visible));
        w.LockAvailable = false;
        sb.AppendLine("  Schloss ist bei offenen Einstellungen weg: " + Ja(!w.LockBtn.IsVisible));
        w.LockAvailable = true;
        w._testCursor = null;
    }

    /// <summary>Deckkraft, Durchklicken und Verschieben mit der Maus prüfen.</summary>
    private static void CheckOpacityAndDrag(System.Text.StringBuilder sb, OverlayWindow w)
    {
        bool layered = (Win32.GetWindowLongPtr(w._hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_LAYERED) != 0;
        sb.AppendLine("Fenster kann durchscheinen: " + (layered ? "ja" : "NEIN"));
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Deckkraft 60 % -> Hintergrund {w.Root.Background.Opacity:0.00} (erwartet 0.60)"));
        w.ApplyLook("ObenLinks", 0, 0, 1.0, 100);
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Deckkraft 100 % -> Hintergrund {w.Root.Background.Opacity:0.00} (erwartet 1.00)"));

        bool Through() => (Win32.GetWindowLongPtr(w._hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TRANSPARENT) != 0;
        sb.AppendLine("Durchklickbar im Normalbetrieb: " + (Through() ? "ja" : "NEIN"));
        string reported = "nichts gemeldet";
        w.BeginMove(l => reported = string.Create(CultureInfo.InvariantCulture, $"{l.FreeX:0.000} / {l.FreeY:0.000} auf '{l.Screen}'"));
        sb.AppendLine("Anfassbar beim Verschieben: " + (!Through() ? "ja" : "NEIN"));

        // Ziehen nachstellen: Maustaste drücken, Fenster landet auf dem letzten Bildschirm (halb über dessen
        // rechtem Rand), Maustaste loslassen. Erwartet: Das Overlay gehört danach zu diesem Bildschirm und liegt ganz darauf.
        var ziel = Forms.Screen.AllScreens[^1];
        var zb = ziel.Bounds;
        w._testCursor = new Win32.POINT();
        w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
        sb.AppendLine("Ziehen begonnen: " + (w._dragging ? "ja" : "NEIN"));
        WindowRect.TryGet(w._hwnd, out var vorher);
        w._testCursor = new Win32.POINT { X = zb.Right - vorher.Width * 3 / 4 - vorher.Left, Y = zb.Top + 200 - vorher.Top };
        w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
        w.ReportNow();
        WindowRect.TryGet(w._hwnd, out var nachher);
        bool drin = nachher.Left >= zb.Left && nachher.Top >= zb.Top && nachher.Right <= zb.Right && nachher.Bottom <= zb.Bottom;
        sb.AppendLine(CultureInfo.InvariantCulture, $"Nach dem Loslassen auf {ziel.DeviceName}: Platz {w._corner}, links {nachher.Left}, oben {nachher.Top}, " +
                      $"{(drin ? "ganz auf dem Bildschirm" : "RAGT HINAUS")}, gemeldet {reported}");
        w.EndMove();
        sb.AppendLine("Danach wieder durchklickbar: " + (Through() ? "ja" : "NEIN"));
        WindowRect.TryGet(w._hwnd, out var danach);
        sb.AppendLine(CultureInfo.InvariantCulture, $"Platz bleibt nach dem Verschieben: {(danach.Left == nachher.Left && danach.Top == nachher.Top ? "ja" : "NEIN")}");
    }
}
