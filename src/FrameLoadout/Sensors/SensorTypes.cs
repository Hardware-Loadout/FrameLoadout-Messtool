using System;

namespace FrameLoadout.Sensors;

/// <summary>Werte der Grafikkarte bei einer Abfrage. null = auf dieser Karte nicht verfügbar.</summary>
internal sealed class GpuReading
{
    public double? TempC;
    public double? LoadPct;
    public double? PowerW;
    public double? CoreMhz;
    public double? MemMhz;
    public double? VramUsedMb;
    public double? FanPct;
    public double? FanRpm;
    public double? VoltMv;
}

internal interface IGpuSensor : IDisposable
{
    string Name { get; }
    string Vendor { get; }
    string? DriverVersion { get; }
    double? VramTotalMb { get; }
    GpuReading Read();
}

/// <summary>Eine komplette Sensor-Abfrage (GPU, CPU, System).</summary>
internal sealed class SensorSample
{
    public long Ts;          // QPC-Ticks (gleiche Uhr wie die Bilder)
    public DateTime Time;
    public double? GpuTempC;
    public double? GpuLoadPct;
    public double? GpuPowerW;
    public double? GpuCoreMhz;
    public double? GpuMemMhz;
    public double? VramUsedMb;
    public double? FanPct;
    public double? FanRpm;
    public double? GpuVoltMv;  // GPU-Kernspannung in Millivolt
    public double? CpuTempC;   // ohne Treiber nicht lesbar -> null
    public double? CpuLoadPct;
    public double? CpuPowerW;  // ganzer Prozessor, aus der Energiemessung von Windows (siehe CpuPowerMeter); null = PC bietet sie nicht an
    public double? RamUsedMb;
}

/// <summary>Erkannte Hardware.</summary>
internal sealed class HardwareInfo
{
    public string GpuName = "Keine Grafikkarte erkannt";
    public string GpuVendor = "";
    public string? GpuDriver;
    public double? VramTotalMb;
    /// <summary>Kartenhersteller, z. B. "MSI" (aus der PCI-Kennung).</summary>
    public string? GpuBoardPartner;
    /// <summary>Chip-Kennung, z. B. "10DE:2484".</summary>
    public string? GpuPciId;
    /// <summary>Kartenhersteller und Modellnummer, z. B. "1462:3903" (bei MSI die RTX 3070 Gaming X Trio).</summary>
    public string? GpuSubsystemId;
    /// <summary>Genauer Kartenname, z. B. "MSI GeForce RTX 3070 GAMING X TRIO" (vom Nutzer in den Einstellungen, siehe CardNames).</summary>
    public volatile string? GpuBoardName;
    public string CpuName = "unbekannt";

    /// <summary>Name für die Anzeige: genauer Kartenname, sonst z. B. "NVIDIA GeForce RTX 3070 · MSI".</summary>
    public string GpuDisplayName => GpuBoardName is { Length: > 0 } n ? n : DisplayName(GpuName, GpuVendor, GpuBoardPartner);

    internal static string DisplayName(string gpu, string? chipVendor, string? partner)
    {
        gpu = Lang.Choice(gpu); // „Keine Grafikkarte erkannt“
        if (string.IsNullOrWhiteSpace(partner)) return gpu;
        if (string.Equals(partner, chipVendor, System.StringComparison.OrdinalIgnoreCase))
            return partner switch
            {
                "NVIDIA" => gpu + " · Founders Edition",
                "AMD" => gpu + Lang.T(" · Referenzkarte", " · reference card"),
                "Intel" => gpu + " · Limited Edition",
                _ => gpu,
            };
        return gpu + " · " + partner;
    }
    public double RamTotalMb;

    /// <summary>Kurzer Kartenname ohne Hersteller, z. B. "RTX 3070".</summary>
    public static string ShortGpuName(string gpu)
    {
        string s = gpu;
        foreach (string p in new[] { "NVIDIA GeForce ", "NVIDIA ", "AMD Radeon ", "AMD ", "Intel(R) ", "Intel " })
            if (s.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { s = s[p.Length..]; break; }
        return s;
    }
}
