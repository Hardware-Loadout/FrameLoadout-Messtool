using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace FrameLoadout.Native;

/// <summary>
/// Knopf „Berechtigung einrichten“: trägt den eigenen Windows-Benutzer in die Gruppe „Leistungsprotokollbenutzer“ ein.
/// Nur diese Gruppe (oder Administratorrechte) erlaubt die FPS-Messung über die Windows-Ereignisaufzeichnung.
///
/// Ablauf: Das normale Programm startet sich selbst ein zweites Mal mit Administratorrechten
/// (Windows fragt „Möchten Sie zulassen …?“) und dem Aufruf "--berechtigung-einrichten &lt;Benutzer-SID&gt;".
/// Dieser zweite Start fügt genau diesen Benutzer genau dieser einen Gruppe hinzu und beendet sich sofort.
/// Kein Befehl, keine Eingabeaufforderung, kein fremdes Programm: nur die Windows-Funktion NetLocalGroupAddMembers.
/// Gruppe und Benutzer werden über ihre festen Kennungen (SID) angesprochen, damit es auf deutschem und
/// englischem Windows („Performance Log Users“) gleich funktioniert.
/// </summary>
internal static class PerfLogPermission
{
    /// <summary>Feste Kennung der Gruppe „Leistungsprotokollbenutzer“ / „Performance Log Users“.</summary>
    public const string GroupSid = "S-1-5-32-559";
    public const string Argument = "--berechtigung-einrichten";

    /// <summary>Rückgabewerte des Administrator-Starts.</summary>
    public const int ExitAdded = 0;
    public const int ExitAlreadyMember = 1;
    public const int ExitInvalidArgument = 2;

    private const int ERROR_CANCELLED = 1223;      // Nutzer hat bei der Windows-Frage „Nein“ geklickt
    private const uint ERROR_MEMBER_IN_ALIAS = 1378; // schon Mitglied

    public enum Outcome { Added, AlreadyMember, Cancelled, Failed }

    /// <summary>Ist der aktuelle Windows-Benutzer (laut Anmeldung) schon in der Gruppe? Erst nach Ab-/Anmelden aktuell.</summary>
    public static bool TokenHasGroup()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return id.Groups?.Contains(new SecurityIdentifier(GroupSid)) == true;
        }
        catch (SystemException)
        {
            return false;
        }
    }

    /// <summary>Nur echte Benutzerkennungen annehmen (lokales Konto, Domäne, Microsoft-/Entra-Konto).</summary>
    public static bool IsValidUserSid(string? sid)
    {
        if (string.IsNullOrWhiteSpace(sid) || sid.Length > 200) return false;
        if (!sid.StartsWith("S-1-5-21-", StringComparison.Ordinal) && !sid.StartsWith("S-1-12-1-", StringComparison.Ordinal))
            return false;
        try
        {
            _ = new SecurityIdentifier(sid);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Rückgabewert des Administrator-Starts in ein Ergebnis übersetzen.</summary>
    public static Outcome FromExitCode(int code) => code switch
    {
        ExitAdded => Outcome.Added,
        ExitAlreadyMember => Outcome.AlreadyMember,
        _ => Outcome.Failed,
    };

    /// <summary>
    /// Im normalen Programm: sich selbst mit Administratorrechten starten und warten. Nicht im UI-Thread aufrufen.
    /// </summary>
    public static Outcome Request(out int code)
    {
        code = -1;
        string? exe = Environment.ProcessPath;
        string? sid;
        using (var id = WindowsIdentity.GetCurrent()) sid = id.User?.Value;
        if (exe == null || !IsValidUserSid(sid))
        {
            Log.Error("Berechtigung einrichten: Programmpfad oder Benutzer unbekannt");
            return Outcome.Failed;
        }
        var psi = new ProcessStartInfo(exe, $"{Argument} {sid}") { UseShellExecute = true, Verb = "runas" };
        try
        {
            using var p = Process.Start(psi);
            if (p == null) return Outcome.Failed;
            p.WaitForExit();
            code = p.ExitCode;
            Log.Info($"Berechtigung einrichten: Rückgabe {code}");
            return FromExitCode(code);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ERROR_CANCELLED)
        {
            Log.Info("Berechtigung einrichten: Windows-Frage abgelehnt");
            return Outcome.Cancelled;
        }
        catch (Win32Exception ex)
        {
            Log.Error("Berechtigung einrichten", ex);
            code = ex.NativeErrorCode;
            return Outcome.Failed;
        }
    }

    /// <summary>
    /// Im Administrator-Start: den Benutzer der Gruppe hinzufügen. Gibt den Rückgabewert für das Programm zurück
    /// (0 = eingetragen, 1 = war schon drin, 2 = ungültiger Aufruf, sonst Windows-Fehlercode).
    /// </summary>
    public static int AddMember(string? userSid)
    {
        if (!IsValidUserSid(userSid))
        {
            Log.Error("Berechtigung einrichten: ungültige Benutzerkennung");
            return ExitInvalidArgument;
        }
        try
        {
            // Name der Gruppe in der Sprache dieses Windows (z. B. „Leistungsprotokollbenutzer“)
            string full = new SecurityIdentifier(GroupSid).Translate(typeof(NTAccount)).Value;
            string group = full[(full.IndexOf('\\') + 1)..];

            var user = new SecurityIdentifier(userSid!);
            byte[] bytes = new byte[user.BinaryLength];
            user.GetBinaryForm(bytes, 0);
            IntPtr sidPtr = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, sidPtr, bytes.Length);
                var info = new LOCALGROUP_MEMBERS_INFO_0 { lgrmi0_sid = sidPtr };
                uint rc = NetLocalGroupAddMembers(null, group, 0, ref info, 1);
                if (rc == 0)
                {
                    Log.Info($"Berechtigung einrichten: Benutzer zur Gruppe „{group}“ hinzugefügt");
                    return ExitAdded;
                }
                if (rc == ERROR_MEMBER_IN_ALIAS)
                {
                    Log.Info($"Berechtigung einrichten: Benutzer war schon in „{group}“");
                    return ExitAlreadyMember;
                }
                Log.Error($"Berechtigung einrichten: NetLocalGroupAddMembers Code {rc}");
                return rc is > 2 and <= int.MaxValue ? (int)rc : 3;
            }
            finally
            {
                Marshal.FreeHGlobal(sidPtr);
            }
        }
        catch (SystemException ex)
        {
            Log.Error("Berechtigung einrichten", ex);
            return 3;
        }
    }

    /// <summary>Frame Loadout mit Administratorrechten neu starten (bis zum nächsten Anmelden). false = abgelehnt/Fehler.</summary>
    public static bool RestartElevated()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null) return false;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, RestartArgument) { UseShellExecute = true, Verb = "runas" });
            return p != null;
        }
        catch (Win32Exception ex)
        {
            if (ex.NativeErrorCode != ERROR_CANCELLED) Log.Error("Als Administrator neu starten", ex);
            return false;
        }
    }

    /// <summary>Neuer Start wartet kurz, bis der alte beendet ist (sonst „läuft bereits“).</summary>
    public const string RestartArgument = "--neustart";

    [StructLayout(LayoutKind.Sequential)]
    private struct LOCALGROUP_MEMBERS_INFO_0
    {
        public IntPtr lgrmi0_sid;
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint NetLocalGroupAddMembers(string? servername, string groupname, uint level,
        ref LOCALGROUP_MEMBERS_INFO_0 buf, uint totalentries);
}
