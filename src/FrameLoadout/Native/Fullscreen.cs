using System.Runtime.InteropServices;

namespace FrameLoadout.Native;

/// <summary>
/// Erkennt "echtes" exklusives Vollbild: Dann gehört der Bildschirm allein dem Spiel und Windows zeichnet
/// keine Fenster mehr darüber – auch unser Overlay nicht. (Die Messung läuft trotzdem weiter.)
/// Gefragt wird Windows selbst (shell32.dll); am Spiel wird nichts angefasst.
/// </summary>
internal static partial class Fullscreen
{
    private const int ExclusiveDirect3D = 3; // QUNS_RUNNING_D3D_FULL_SCREEN

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);

    /// <summary>true = ein Spiel läuft gerade im exklusiven Vollbild.</summary>
    public static bool GameOwnsScreen() => SHQueryUserNotificationState(out int state) == 0 && state == ExclusiveDirect3D;
}
