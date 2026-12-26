using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

public partial class MainWindow
{
    /// <summary>Vorschau mit fehlender Berechtigung (wie beim ersten Start auf einem fremden PC).</summary>
    internal static void RenderPermissionPreview(string path) => RenderPreview(path, false, true);

    /// <summary>Hauptfenster mit Beispielwerten als PNG speichern (nur zur Design-Kontrolle).</summary>
    internal static void RenderPreview(string path, bool measuring) => RenderPreview(path, measuring, false);

    private static void RenderPreview(string path, bool measuring, bool noPermission)
    {
        string permissionError = Frames.EtwSession.PermissionText;
        var w = new MainWindow
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -4000,
            Top = -4000,
        };
        w.Apply(new ViewState(
            "NVIDIA GeForce RTX 3070", T("Treiber", "Driver") + " 621.40 · 8 GB VRAM", "AMD Ryzen 7 5800X3D 8-Core Processor", "Cyberpunk2077.exe",
            !noPermission, noPermission ? permissionError : null, noPermission, true, false, "Num /",
            measuring, false, measuring ? T("00:42 von 60 s", "00:42 of 60 s") : "", "Num *",
            "2026-11-27_17-30-12_Cyberpunk2077.json\n" + T("Ø 73,4 FPS · 1 % 53,0 · 0,1 % 41,6 · 231,6 W", "Avg 73.4 FPS · 1% 53.0 · 0.1% 41.6 · 231.6 W"),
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
