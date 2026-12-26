using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace FrameLoadout.Sensors;

/// <summary>
/// AMD-Grafikkarten über ADL (atiadlxx.dll). Die Datei installiert der AMD-Treiber selbst
/// nach C:\Windows\System32 – es wird nichts heruntergeladen.
/// Mit der XFX RX 9070 XT gegen Afterburner geprüft (Watt, Takt Speicher, Temperatur). Beim Start wird
/// amd-sensoren.txt geschrieben, damit die Sensor-Zuordnung geprüft werden kann.
/// </summary>
internal sealed unsafe class AdlGpu : IGpuSensor
{
    // ADL_PMLOG_SENSORS (Auszug)
    private const int PMLOG_CLK_GFXCLK = 1;
    private const int PMLOG_CLK_MEMCLK = 2;
    private const int PMLOG_TEMPERATURE_EDGE = 8;
    private const int PMLOG_FAN_RPM = 14;
    private const int PMLOG_FAN_PERCENTAGE = 15;
    private const int PMLOG_INFO_ACTIVITY_GFX = 19;
    private const int PMLOG_GFX_VOLTAGE = 21;
    private const int PMLOG_ASIC_POWER = 23;
    private const int PMLOG_TEMPERATURE_HOTSPOT = 27;
    private const int PMLOG_TEMPERATURE_GFX = 28;
    private const int PMLOG_BOARD_POWER = 73;

    /// <summary>
    /// Watt der Karte: Kartenleistung (Sensor 73) zuerst – die RX 9070 XT kennt nur diesen, und Afterburner zeigt
    /// genau diesen Wert (am 30.11.2026 mit --sensorvergleich geprüft). Ältere Karten haben nur die ASIC-Leistung (23).
    /// </summary>
    internal static double? PickPower(double? board, double? asic) => board is > 0 ? board : asic ?? board;

    /// <summary>
    /// Belegter Grafikspeicher: der Wert von Windows (wie Task-Manager und Afterburner) zuerst. Der AMD-eigene Wert
    /// zählt bei der RX 9070 XT zu viel (20 GB bei einer 16-GB-Karte) und gilt nur als Rückfall – und auch dann nur,
    /// wenn er nicht über der Größe der Karte liegt.
    /// </summary>
    internal static double? PickVram(double? windowsMb, double? adlMb, double? totalMb)
    {
        if (windowsMb is >= 0) return windowsMb;
        if (adlMb is not >= 0) return null;
        return totalMb is > 0 && adlMb > totalMb ? null : adlMb;
    }

    private const int AdapterInfoSize = 1572;
    private const int MaxSensors = 256;
    private const int PmLogSize = 4 + MaxSensors * 8;

    private IntPtr _lib;
    private IntPtr _ctx;
    private int _index;
    private IntPtr _pmBuf;
    private delegate* unmanaged<IntPtr, int> _destroy;
    private delegate* unmanaged<IntPtr, int, IntPtr, int> _pmLog;
    private delegate* unmanaged<IntPtr, int, int*, int> _vramUsage;
    private GpuMemoryMeter? _winVram;

    public string Name { get; private set; } = "AMD";
    public string Vendor => "AMD";
    public string? DriverVersion { get; set; }
    public double? VramTotalMb { get; set; }

    private AdlGpu() { }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static IntPtr AdlMalloc(int size) => Marshal.AllocHGlobal(size);

    public static AdlGpu? TryCreate()
    {
        string path = Path.Combine(Environment.SystemDirectory, "atiadlxx.dll");
        if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out IntPtr lib))
            return null;

        var g = new AdlGpu { _lib = lib };
        try
        {
            var create = (delegate* unmanaged<delegate* unmanaged[Stdcall]<int, IntPtr>, int, IntPtr*, int>)Export(lib, "ADL2_Main_Control_Create");
            var numAdapters = (delegate* unmanaged<IntPtr, int*, int>)Export(lib, "ADL2_Adapter_NumberOfAdapters_Get");
            var adapterInfo = (delegate* unmanaged<IntPtr, IntPtr, int, int>)Export(lib, "ADL2_Adapter_AdapterInfo_Get");
            var active = (delegate* unmanaged<IntPtr, int, int*, int>)Export(lib, "ADL2_Adapter_Active_Get");
            g._destroy = (delegate* unmanaged<IntPtr, int>)Export(lib, "ADL2_Main_Control_Destroy");
            g._pmLog = (delegate* unmanaged<IntPtr, int, IntPtr, int>)Export(lib, "ADL2_New_QueryPMLogData_Get");
            g._vramUsage = (delegate* unmanaged<IntPtr, int, int*, int>)Export(lib, "ADL2_Adapter_VRAMUsage_Get");

            if (create == null || numAdapters == null || adapterInfo == null) { g.Dispose(); return null; }

            IntPtr ctx;
            if (create(&AdlMalloc, 1, &ctx) != 0) { g.Dispose(); return null; }
            g._ctx = ctx;

            int n;
            if (numAdapters(ctx, &n) != 0 || n <= 0) { g.Dispose(); return null; }

            IntPtr info = Marshal.AllocHGlobal(n * AdapterInfoSize);
            try
            {
                new Span<byte>((void*)info, n * AdapterInfoSize).Clear();
                for (int i = 0; i < n; i++) Marshal.WriteInt32(info, i * AdapterInfoSize, AdapterInfoSize);
                if (adapterInfo(ctx, info, n * AdapterInfoSize) != 0) { g.Dispose(); return null; }

                int chosen = -1;
                string chosenName = "";
                for (int i = 0; i < n; i++)
                {
                    IntPtr a = info + i * AdapterInfoSize;
                    int vendor = Marshal.ReadInt32(a, 276);
                    if (vendor != 1002) continue; // AMD
                    int idx = Marshal.ReadInt32(a, 4);
                    string name = Marshal.PtrToStringAnsi(a + 280) ?? "AMD Radeon";
                    int act = 0;
                    bool isActive = active != null && active(ctx, idx, &act) == 0 && act == 1;
                    if (chosen < 0 || isActive)
                    {
                        chosen = idx;
                        chosenName = name.Trim();
                        if (isActive) break;
                    }
                }
                if (chosen < 0) { g.Dispose(); return null; }
                g._index = chosen;
                g.Name = chosenName;
            }
            finally
            {
                Marshal.FreeHGlobal(info);
            }

            g._pmBuf = Marshal.AllocHGlobal(PmLogSize);
            g._winVram = GpuMemoryMeter.TryCreate();
            g.DumpSensors();
            Log.Info("ADL: " + g.Name);
            return g;
        }
        catch (Exception ex)
        {
            Log.Error("ADL", ex);
            g.Dispose();
            return null;
        }
    }

    private bool QueryPmLog()
    {
        if (_pmLog == null) return false;
        new Span<byte>((void*)_pmBuf, PmLogSize).Clear();
        Marshal.WriteInt32(_pmBuf, 0, PmLogSize);
        return _pmLog(_ctx, _index, _pmBuf) == 0;
    }

    private double? Sensor(int i)
    {
        int supported = Marshal.ReadInt32(_pmBuf, 4 + i * 8);
        if (supported == 0) return null;
        return Marshal.ReadInt32(_pmBuf, 8 + i * 8);
    }

    public GpuReading Read()
    {
        var r = new GpuReading();
        if (QueryPmLog())
        {
            r.TempC = Sensor(PMLOG_TEMPERATURE_EDGE) ?? Sensor(PMLOG_TEMPERATURE_GFX) ?? Sensor(PMLOG_TEMPERATURE_HOTSPOT);
            r.LoadPct = Sensor(PMLOG_INFO_ACTIVITY_GFX);
            r.PowerW = PickPower(Sensor(PMLOG_BOARD_POWER), Sensor(PMLOG_ASIC_POWER));
            r.CoreMhz = Sensor(PMLOG_CLK_GFXCLK);
            r.MemMhz = Sensor(PMLOG_CLK_MEMCLK);
            r.FanRpm = Sensor(PMLOG_FAN_RPM);
            r.FanPct = Sensor(PMLOG_FAN_PERCENTAGE);
            r.VoltMv = Sensor(PMLOG_GFX_VOLTAGE); // Millivolt
        }
        double? adlVram = null;
        if (_vramUsage != null)
        {
            int mb;
            if (_vramUsage(_ctx, _index, &mb) == 0) adlVram = mb;
        }
        r.VramUsedMb = PickVram(_winVram?.Read(), adlVram, VramTotalMb);
        return r;
    }

    /// <summary>
    /// Alle unterstützten Sensoren als „Nummer=Wert“ aus der letzten Abfrage von Read() (für --sensorvergleich).
    /// Bewusst keine eigene Abfrage: Der Treiber mittelt seit der letzten Abfrage, eine zweite direkt danach
    /// liefert stark springende Kurzzeitwerte und stört die nächste Messung.
    /// </summary>
    internal string RawLine()
    {
        var parts = new List<string>();
        for (int i = 0; i < MaxSensors; i++)
            if (Sensor(i) is { } v) parts.Add(i + "=" + v);
        return string.Join(" ", parts);
    }

    /// <summary>Alle unterstützten Sensoren in amd-sensoren.txt schreiben (zur Kontrolle der Zuordnung).</summary>
    private void DumpSensors()
    {
        try
        {
            if (!QueryPmLog()) return;
            var sb = new StringBuilder();
            sb.AppendLine(CultureInfo.InvariantCulture, $"AMD-Sensoren ({Name}), {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("Nummer = Wert (nur unterstützte Sensoren)");
            for (int i = 0; i < MaxSensors; i++)
            {
                double? v = Sensor(i);
                if (v != null) sb.AppendLine(CultureInfo.InvariantCulture, $"{i} = {v}");
            }
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "amd-sensoren.txt"), sb.ToString());
        }
        catch (Exception ex)
        {
            Log.Error("ADL-Sensorliste", ex);
        }
    }

    private static IntPtr Export(IntPtr lib, string name) =>
        NativeLibrary.TryGetExport(lib, name, out IntPtr p) ? p : IntPtr.Zero;

    public void Dispose()
    {
        if (_ctx != IntPtr.Zero && _destroy != null) _destroy(_ctx);
        _ctx = IntPtr.Zero;
        _winVram?.Dispose();
        _winVram = null;
        if (_pmBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_pmBuf); _pmBuf = IntPtr.Zero; }
        if (_lib != IntPtr.Zero) { NativeLibrary.Free(_lib); _lib = IntPtr.Zero; }
    }
}
