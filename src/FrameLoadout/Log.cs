using System;
using System.IO;
using System.Text;

namespace FrameLoadout;

/// <summary>Einfaches Protokoll neben der .exe (frameloadout-log.txt) zur Fehlersuche.</summary>
internal static class Log
{
    private static readonly object Sync = new();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "frameloadout-log.txt");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("FEHLER", ex == null ? message : message + ": " + ex);

    /// <summary>
    /// Der Benutzerordner enthält meist den Namen des Nutzers. Das Protokoll wird bei Problemen weitergegeben,
    /// darum steht dort nur %USERPROFILE%.
    /// </summary>
    internal static string HideUserFolder(string message, string userFolder)
    {
        if (userFolder.Length >= 4) message = message.Replace(userFolder, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        // Auch andere Benutzer: Als Administrator gestartet läuft das Programm unter Umständen mit einem anderen Konto.
        return OtherUserFolder.Replace(message, "$1***");
    }

    private static readonly System.Text.RegularExpressions.Regex OtherUserFolder = new(
        @"([A-Z]:\\Users\\)(?!Public\\)[^\\/:*?""<>|\r\n]+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Text zum Weitergeben (Protokoll, Prüfdateien): ohne den Namen des Benutzers in Ordnerpfaden.</summary>
    internal static string HideUserFolder(string message) =>
        HideUserFolder(message, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    private static void Write(string level, string message)
    {
        try
        {
            message = HideUserFolder(message);
            lock (Sync)
            {
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 2_000_000)
                    File.Move(FilePath, FilePath + ".alt", overwrite: true);
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Protokoll darf das Programm nie zum Absturz bringen.
        }
    }
}
