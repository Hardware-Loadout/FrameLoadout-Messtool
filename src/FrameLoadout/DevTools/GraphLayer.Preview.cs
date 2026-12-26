using System;
using System.Collections.Generic;
using FrameLoadout.Frames;

namespace FrameLoadout.UI;

internal sealed partial class GraphLayer
{
    /// <summary>
    /// Nur zur Kontrolle (--vorschau): zeichnet die Linie genau so wie im laufenden Overlay in ein Bild,
    /// auf dunklem Grund, und gibt es als fertiges Bild zurück.
    /// </summary>
    internal static unsafe System.Windows.Media.Imaging.BitmapSource RenderTest(List<FrameSample> frames, int w, int h, double ps)
    {
        var buf = new uint[w * h];
        fixed (uint* p = buf)
        {
            Draw((IntPtr)p, w, h, frames, frames.Count - 1, (float)Math.Max(0.5, 0.7 * ps), unchecked((int)0xFF36C2FF), 50);
            // über den Hintergrund des Graph-Feldes legen (dunkel + 7 % Weiß)
            for (int i = 0; i < buf.Length; i++)
            {
                uint v = p[i], a = v >> 24, inv = 255 - a;
                uint r = ((v >> 16) & 0xFF) + 0x1E * inv / 255, g = ((v >> 8) & 0xFF) + 0x20 * inv / 255, b = (v & 0xFF) + 0x25 * inv / 255;
                p[i] = 0xFF000000 | (r << 16) | (g << 8) | b;
            }
        }
        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, buf, w * 4);
        bmp.Freeze();
        return bmp;
    }
}
