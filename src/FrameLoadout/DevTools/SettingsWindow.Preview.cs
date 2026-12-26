namespace FrameLoadout.UI;

public partial class SettingsWindow
{
    /// <summary>Einstellungsfenster als PNG speichern (nur zur Kontrolle der Anordnung, Aufruf "--fenstervorschau").</summary>
    internal static void RenderPreview(string path)
    {
        var hw = new Sensors.HardwareInfo
        {
            GpuName = "NVIDIA GeForce RTX 3070", GpuVendor = "NVIDIA", GpuBoardPartner = "MSI",
            GpuPciId = "10DE:2484", GpuSubsystemId = "1462:3903",
        };
        var s = new AppSettings();
        s.KartenNamen["10DE:2484/1462:3903"] = "MSI GeForce RTX™ 3070 GAMING X TRIO";
        WindowPreview.Save(new SettingsWindow(s, null, hw), path);
    }
}
