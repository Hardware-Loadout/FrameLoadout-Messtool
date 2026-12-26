using FrameLoadout.Native;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>
/// Knopf „Berechtigung einrichten“: Der Administrator-Start darf nur echte Benutzerkennungen annehmen.
/// Das eigentliche Eintragen braucht Administratorrechte und wird hier nicht ausgeführt.
/// </summary>
public class BerechtigungTests
{
    [Theory]
    [InlineData("S-1-5-21-1004336348-1177238915-682003330-1001", true)] // lokales Konto / Microsoft-Konto
    [InlineData("S-1-12-1-1234567890-1234567890-1234567890-1234567890", true)] // Entra-/Arbeitskonto
    [InlineData("S-1-5-32-544", false)]  // Gruppe Administratoren – keine Benutzerkennung
    [InlineData("S-1-5-32-559", false)]  // die Gruppe selbst
    [InlineData("S-1-1-0", false)]       // Jeder
    [InlineData("S-1-5-21-abc", false)]
    [InlineData("S-1-5-21-1-2-3-1001 S-1-5-21-1-2-3-1002", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Nur_Benutzerkennungen_werden_angenommen(string? sid, bool expected) =>
        Assert.Equal(expected, PerfLogPermission.IsValidUserSid(sid));

    [Fact]
    public void Ungueltiger_Aufruf_aendert_nichts()
    {
        Assert.Equal(PerfLogPermission.ExitInvalidArgument, PerfLogPermission.AddMember("S-1-5-32-544"));
        Assert.Equal(PerfLogPermission.ExitInvalidArgument, PerfLogPermission.AddMember(null));
    }

    [Theory]
    [InlineData(0, "Added")]
    [InlineData(1, "AlreadyMember")]
    [InlineData(2, "Failed")]
    [InlineData(5, "Failed")]
    [InlineData(-1, "Failed")]
    public void Rueckgabewerte_werden_richtig_gelesen(int code, string expected) =>
        Assert.Equal(expected, PerfLogPermission.FromExitCode(code).ToString());
}
