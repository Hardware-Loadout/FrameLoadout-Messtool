using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FrameLoadout.UI;

/// <summary>Fensterinhalt als PNG speichern (nur zur Kontrolle der Anordnung, Aufruf "--fenstervorschau").</summary>
internal static class WindowPreview
{
    public static void Save(Window w, string path)
    {
        w.ShowInTaskbar = false;
        w.ShowActivated = false;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -4000;
        w.Top = -4000;
        w.Show();
        w.UpdateLayout();
        var root = (FrameworkElement)w.Content;
        const double scale = 2;
        double width = root.ActualWidth + root.Margin.Left + root.Margin.Right;
        double height = root.ActualHeight + root.Margin.Top + root.Margin.Bottom;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var hintergrund = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
            dc.DrawRectangle(hintergrund, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(root.Margin.Left, root.Margin.Top, root.ActualWidth, root.ActualHeight));
        }
        var bmp = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = File.Create(path)) enc.Save(fs);
        w.Close();
    }
}
