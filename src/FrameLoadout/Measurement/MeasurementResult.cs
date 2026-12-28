using System;
using System.Collections.Generic;
using FrameLoadout.Frames;
using FrameLoadout.Sensors;

namespace FrameLoadout.Measurement;

/// <summary>Ergebnis einer Messung (Rohdaten + Zusammenfassung).</summary>
internal sealed class MeasurementResult
{
    public DateTime Start;
    public long StartTs;
    public long EndTs;
    public double DurationS;
    /// <summary>Zeit vor dem ersten und nach dem letzten Bild, die bei den Sensorwerten nicht mitzählt (0 = Spiel lief durch).</summary>
    public double IdleSeconds;
    public int Pid;
    public string ProcessName = "";
    public string? ProductName;
    public string? WindowTitle;
    public FrameSource Source;
    public List<FrameSample> Frames = new();
    public List<SensorSample> Sensors = new();
    public MeasurementFile File = new();
    public string JsonPath = "";
    public string CsvPath = "";
    public string TxtPath = "";
    /// <summary>Ergebnis im Afterburner-Textformat (zum Kopieren).</summary>
    public string AfterburnerText = "";
    /// <summary>Gegenprobe der Bildzählung beim Grafiktreiber (nur bei einer neuen Messung, nicht bei --textdatei).</summary>
    public CountCheckResult Check = CountCheckResult.None;
}
