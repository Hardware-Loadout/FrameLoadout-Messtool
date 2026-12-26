using FrameLoadout.Sensors;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Watt bei AMD-Karten: Kartenleistung (73) vor ASIC-Leistung (23), wie Afterburner.</summary>
public class AmdSensorTests
{
    [Theory]
    [InlineData(48.0, null, 48.0)]   // RX 9070 XT: nur Kartenleistung
    [InlineData(null, 120.0, 120.0)] // ältere Karte: nur ASIC-Leistung
    [InlineData(250.0, 210.0, 250.0)] // beide da: Kartenleistung
    [InlineData(0.0, 35.0, 35.0)]    // Kartenleistung meldet 0: ASIC-Leistung nehmen
    [InlineData(0.0, null, 0.0)]
    [InlineData(null, null, null)]
    public void PickPower(double? board, double? asic, double? expected) =>
        Assert.Equal(expected, AdlGpu.PickPower(board, asic));

    [Theory]
    [InlineData(8550.0, 20200.0, 16304.0, 8550.0)] // RX 9070 XT in Cyberpunk: Windows stimmt, AMD-Wert zu hoch
    [InlineData(null, 20200.0, 16304.0, null)]     // ohne Windows-Wert: lieber nichts als über 100 %
    [InlineData(null, 6000.0, 16304.0, 6000.0)]    // ohne Windows-Wert: glaubhafter AMD-Wert
    [InlineData(null, 6000.0, null, 6000.0)]
    [InlineData(0.0, 500.0, 16304.0, 0.0)]
    [InlineData(null, null, 16304.0, null)]
    public void PickVram(double? windows, double? adl, double? total, double? expected) =>
        Assert.Equal(expected, AdlGpu.PickVram(windows, adl, total));

    [Fact]
    public void Grafikspeicher_nimmt_die_Karte_mit_dem_meisten_Speicher()
    {
        // Karte 8574 MB, eingebaute Grafik 120 MB, Software-Treiber 0
        Assert.Equal(8574.0, GpuMemoryMeter.PickMb(new[] { 8574.0 * 1048576, 120.0 * 1048576, 0.0 }));
        Assert.Equal(0.0, GpuMemoryMeter.PickMb(new[] { 0.0 }));
        Assert.Null(GpuMemoryMeter.PickMb(System.Array.Empty<double>()));
        Assert.Null(GpuMemoryMeter.PickMb(new[] { double.NaN }));
    }
}
