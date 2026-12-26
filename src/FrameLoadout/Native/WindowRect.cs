using System;
using System.Runtime.InteropServices;

namespace FrameLoadout.Native;

/// <summary>Lage eines Fensters in Bildpunkten des gesamten Desktops (über alle Bildschirme hinweg).</summary>
internal static partial class WindowRect
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr window, out Rect rect);

    /// <summary>Lage des Fensters lesen. false, wenn es das Fenster (noch) nicht gibt.</summary>
    public static bool TryGet(IntPtr window, out Rect rect)
    {
        rect = default;
        return window != IntPtr.Zero && GetWindowRect(window, out rect);
    }
}
