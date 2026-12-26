using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Threading;
using FrameLoadout.Sensors;

namespace FrameLoadout.Diagnostics;

/// <summary>
/// "--sensorvergleich [Sekunden]": liest im Sekundentakt gleichzeitig die Werte von MSI Afterburner
/// (aus dessen freigegebenem Speicher "MAHMSharedMemory", nur lesen) und die eigenen Sensorwerte
/// und schreibt beide nebeneinander in sensorvergleich.txt. Afterburner muss dafür laufen.
/// </summary>
internal static class SensorCompare
{
    private const uint Signature = 0x4D41484D; // "MAHM"
    private const int NameLen = 260;

    private sealed record AbEntry(string Name, string Units, float Value);

    private static List<AbEntry>? ReadAfterburner()
    {
        try
        {
            using var mmf = MemoryMappedFile.OpenExisting("MAHMSharedMemory", MemoryMappedFileRights.Read);
            using var acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (acc.ReadUInt32(0) != Signature) return null;
            int headerSize = acc.ReadInt32(8);
            int count = acc.ReadInt32(12);
            int entrySize = acc.ReadInt32(16);
            var list = new List<AbEntry>(count);
            var buf = new byte[NameLen];
            for (int i = 0; i < count; i++)
            {
                long o = headerSize + (long)i * entrySize;
                string name = Str(acc, o, buf), units = Str(acc, o + NameLen, buf);
                float value = acc.ReadSingle(o + NameLen * 5);
                if (units == "V") { value *= 1000f; units = "mV"; } // Afterburner meldet Volt
                list.Add(new AbEntry(name, units, value));
            }
            return list;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static string Str(MemoryMappedViewAccessor acc, long offset, byte[] buf)
    {
        acc.ReadArray(offset, buf, 0, NameLen);
        int len = Array.IndexOf(buf, (byte)0);
        return Encoding.ASCII.GetString(buf, 0, len < 0 ? NameLen : len);
    }

    public static void Run(string[] args)
    {
        int seconds = 20;
        int i = Array.IndexOf(args, "--sensorvergleich");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int s)) seconds = Math.Clamp(s, 3, 300);
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        string file = Path.Combine(AppContext.BaseDirectory, "sensorvergleich.txt");

        var first = ReadAfterburner();
        if (first == null)
        {
            File.WriteAllText(file, "Afterburner-Speicher nicht gefunden. Läuft MSI Afterburner?\n");
            return;
        }
        sb.AppendLine("Afterburner-Quellen (Name | Einheit | Wert):");
        foreach (var e in first) sb.AppendLine(string.Format(ci, "  {0} | {1} | {2:0.###}", e.Name, e.Units, e.Value));

        using var nv = NvmlGpu.TryCreate();
        var volt = nv != null ? NvApiVoltage.TryCreate() : null;
        using var amd = nv == null ? AdlGpu.TryCreate() : null;
        IGpuSensor? gpu = (IGpuSensor?)nv ?? amd;
        var amdRaw = new StringBuilder();

        // Paare: (Spaltenname, Afterburner-Quelle, eigener Wert)
        var pairs = new (string Col, string Ab, Func<GpuReading, double?, double?> Own)[]
        {
            ("Spannung mV", "GPU voltage", (g, v) => v),
            ("Watt", "Power", (g, v) => g.PowerW),
            ("Takt MHz", "Core clock", (g, v) => g.CoreMhz),
            ("Speicher MHz", "Memory clock", (g, v) => g.MemMhz),
            ("Temp °C", "GPU temperature", (g, v) => g.TempC),
            ("Last %", "GPU usage", (g, v) => g.LoadPct),
            ("VRAM MB", "Memory usage", (g, v) => g.VramUsedMb),
            ("Lüfter %", "Fan speed", (g, v) => g.FanPct),
            ("Lüfter U/min", "Fan tachometer", (g, v) => g.FanRpm),
        };
        var sumAb = new double[pairs.Length];
        var sumOwn = new double[pairs.Length];
        var n = new int[pairs.Length];

        sb.AppendLine();
        sb.AppendLine("Zeit      " + string.Join("  ", pairs.Select(p => $"{p.Col,-22}")));
        sb.AppendLine("          " + string.Join("  ", pairs.Select(_ => $"{"Afterb. / Frame L.",-22}")));
        for (int t = 0; t < seconds; t++)
        {
            var ab = ReadAfterburner();
            var g = gpu?.Read() ?? new GpuReading();
            double? mv = volt?.ReadMv() ?? g.VoltMv;
            if (amd != null)
            {
                string pw = ab?.FirstOrDefault(x => x.Name.Equals("Power", StringComparison.OrdinalIgnoreCase))?.Value.ToString("0.0", ci) ?? "–";
                amdRaw.AppendLine(DateTime.Now.ToString("HH:mm:ss", ci) + "  Afterburner Power " + pw + " | ADL " + amd.RawLine());
            }
            var cells = new List<string>();
            for (int k = 0; k < pairs.Length; k++)
            {
                var e = ab?.FirstOrDefault(x => x.Name.Equals(pairs[k].Ab, StringComparison.OrdinalIgnoreCase));
                double? own = pairs[k].Own(g, mv);
                if (e != null && own.HasValue) { sumAb[k] += e.Value; sumOwn[k] += own.Value; n[k]++; }
                string a = e != null ? e.Value.ToString("0.0", ci) + " " + e.Units : "–";
                string b = own?.ToString("0.0", ci) ?? "–";
                cells.Add($"{a + " / " + b,-22}");
            }
            sb.AppendLine(DateTime.Now.ToString("HH:mm:ss", ci) + "  " + string.Join("  ", cells));
            Thread.Sleep(1000);
        }

        sb.AppendLine();
        sb.AppendLine("Durchschnitt (Afterburner / Frame Loadout / Unterschied):");
        for (int k = 0; k < pairs.Length; k++)
        {
            if (n[k] == 0) { sb.AppendLine(ci, $"  {pairs[k].Col}: keine gemeinsamen Werte"); continue; }
            double a = sumAb[k] / n[k], b = sumOwn[k] / n[k];
            double pct = a != 0 ? (b - a) / a * 100 : 0;
            sb.AppendLine(string.Format(ci, "  {0,-14} {1,9:0.0} / {2,9:0.0}   {3,7:+0.00;-0.00} %", pairs[k].Col, a, b, pct));
        }
        if (amdRaw.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine("AMD-Rohwerte (ADL-Sensornummer=Wert, 23 = ASIC-Leistung, 73 = Kartenleistung):");
            sb.Append(amdRaw);
        }
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
    }
}
