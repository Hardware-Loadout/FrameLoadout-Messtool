using FrameLoadout.Measurement;

namespace FrameLoadout.UI;

public partial class MeasurementInfoWindow
{
    /// <summary>Ergebnisfenster mit Beispielwerten als PNG speichern (Aufruf "--fenstervorschau").</summary>
    internal static void RenderPreview(string path)
    {
        var r = new MeasurementResult { JsonPath = "2026-11-27_21-37-08_RTX-3070_Cyberpunk2077.json", AfterburnerText = "x" };
        r.File.Hardware.Gpu = "NVIDIA GeForce RTX 3070";
        r.File.Process.Name = "Cyberpunk2077.exe";
        r.File.DurationS = 60;
        r.File.Fps.Displayed = new FpsValuesJson { Frames = 11136, Avg = 185.6, Low1 = 140.2, Low01 = 120.4 };
        r.File.Gpu.PowerAvgW = 158.2;
        r.File.Gpu.TempAvgC = 61;
        WindowPreview.Save(new MeasurementInfoWindow(r, new LastInputs()) { Topmost = false }, path);
    }
}
