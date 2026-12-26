namespace FrameLoadout.Measurement;

// Aufbau der JSON-Zusammenfassung. Beschreibung aller Felder: FORMAT.md
// Feldnamen bleiben stabil (wichtig für Programme, die die Dateien einlesen).

public sealed class MeasurementFile
{
    public int FormatVersion { get; set; } = 2;
    public string LowMethod { get; set; } = "afterburner";
    public string Program { get; set; } = "Frame Loadout";
    public string ProgramVersion { get; set; } = "";
    public string Date { get; set; } = "";
    public string StartTime { get; set; } = "";
    public string StartIso { get; set; } = "";
    public double DurationS { get; set; }
    public HardwareJson Hardware { get; set; } = new();
    public ProcessJson Process { get; set; } = new();
    public UserInfoJson? UserInfo { get; set; }
    public FpsJson Fps { get; set; } = new();
    public FrametimeJson Frametime { get; set; } = new();
    public GpuJson Gpu { get; set; } = new();
    public CpuJson Cpu { get; set; } = new();
    public SystemJson System { get; set; } = new();
    public double? FpsPerWatt { get; set; }
    public SensorMetaJson Sensors { get; set; } = new();
    public string CsvFile { get; set; } = "";
    public string[] Warnings { get; set; } = global::System.Array.Empty<string>();
}

public sealed class HardwareJson
{
    public string Gpu { get; set; } = "";
    public string GpuVendor { get; set; } = "";
    public string? GpuDriver { get; set; }
    public double? VramTotalMb { get; set; }
    /// <summary>Kartenhersteller, z. B. "MSI" (ab 0.8.1, aus der PCI-Kennung).</summary>
    public string? GpuBoardPartner { get; set; }
    /// <summary>Chip-Kennung "Hersteller:Chip", z. B. "10DE:2484".</summary>
    public string? GpuPciId { get; set; }
    /// <summary>Kartenhersteller und Modellnummer, z. B. "1462:3903" – je Kartenmodell eindeutig.</summary>
    public string? GpuSubsystemId { get; set; }
    /// <summary>Genauer Kartenname, z. B. "MSI GeForce RTX 3070 GAMING X TRIO" – nur wenn vom Nutzer eingetragen.</summary>
    public string? GpuBoardName { get; set; }
    public string Cpu { get; set; } = "";
    public double? RamTotalMb { get; set; }
}

public sealed class ProcessJson
{
    public string Name { get; set; } = "";
    /// <summary>Produktname aus der .exe (Dateieigenschaften), z. B. "Cyberpunk 2077". Nur ein Hinweis, ab 0.8.1.</summary>
    public string? ProductName { get; set; }
    /// <summary>Fenstertitel des Spiels beim Stopp. Nur ein Hinweis, ab 0.8.1.</summary>
    public string? WindowTitle { get; set; }
    public int Pid { get; set; }
    public string FrameSource { get; set; } = "";
}

public sealed class UserInfoJson
{
    public string? Game { get; set; }
    public string? Resolution { get; set; }
    public string? Preset { get; set; }
    public string? Upscaling { get; set; }
    public string? FrameGeneration { get; set; }
    public string? FrameGenerationTool { get; set; }
    public string? State { get; set; }
    public string? Note { get; set; }
}

public sealed class FpsJson
{
    public FpsValuesJson Displayed { get; set; } = new();
    public FpsValuesJson? Rendered { get; set; }
    public bool RenderedAvailable { get; set; }
}

public sealed class FpsValuesJson
{
    public int Frames { get; set; }
    // Hauptwerte: gleiche Rechenweise wie MSI Afterburner / RivaTuner
    public double? Avg { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public double? Low1 { get; set; }
    public double? Low01 { get; set; }
    // Zusatzwerte (andere Rechenweisen)
    public double? Low1FrameAvg { get; set; }
    public double? Low01FrameAvg { get; set; }
    public double? P1 { get; set; }
    public double? P01 { get; set; }
    public double? MinFrame { get; set; }
    public double? MaxFrame { get; set; }
}

public sealed class FrametimeJson
{
    public double? AvgMs { get; set; }
    public double? P99Ms { get; set; }
    public double? P999Ms { get; set; }
    public double? MaxMs { get; set; }
}

public sealed class GpuJson
{
    public double? PowerAvgW { get; set; }
    public double? PowerMaxW { get; set; }
    public double? TempAvgC { get; set; }
    public double? TempMaxC { get; set; }
    public double? CoreClockAvgMhz { get; set; }
    public double? MemClockAvgMhz { get; set; }
    public double? LoadAvgPct { get; set; }
    public double? VramMaxMb { get; set; }
    public double? FanAvgPct { get; set; }
    public double? FanAvgRpm { get; set; }
    public double? VoltAvgMv { get; set; }
    public double? VoltMaxMv { get; set; }
}

public sealed class CpuJson
{
    public double? TempAvgC { get; set; }
    public double? TempMaxC { get; set; }
    public double? PowerAvgW { get; set; }
    public double? LoadAvgPct { get; set; }
}

public sealed class SystemJson
{
    public double? RamMaxMb { get; set; }
}

public sealed class SensorMetaJson
{
    public int IntervalMs { get; set; }
    public int Samples { get; set; }
}
