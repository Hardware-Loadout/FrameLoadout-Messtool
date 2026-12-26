namespace FrameLoadout.UI;

internal static partial class Tones
{
    /// <summary>Prüfmodus "--tontest": alle drei Töne nacheinander abspielen und melden, ob Windows sie angenommen hat.</summary>
    internal static string SelfTest()
    {
        bool a = Play(StartWav, true), b = Play(StopWav, true), c = Play(HiddenWav, true);
        return $"Start-Ton: {(a ? "ok" : "FEHLER")}, Stopp-Ton: {(b ? "ok" : "FEHLER")}, Hinweis-Ton: {(c ? "ok" : "FEHLER")}";
    }
}
