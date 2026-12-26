using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FrameLoadout.Sensors;

/// <summary>
/// NVIDIA-Grafikkarten über NVML (nvml.dll). Die Datei installiert der NVIDIA-Treiber selbst
/// nach C:\Windows\System32 – es wird nichts heruntergeladen.
/// </summary>
internal sealed unsafe class NvmlGpu : IGpuSensor
{
    private IntPtr _lib;
    private IntPtr _dev;
    private delegate* unmanaged<int> _shutdown;
    private delegate* unmanaged<IntPtr, int, uint*, int> _temperature;
    private delegate* unmanaged<IntPtr, uint*, int> _utilization;
    private delegate* unmanaged<IntPtr, uint*, int> _power;
    private delegate* unmanaged<IntPtr, int, uint*, int> _clock;
    private delegate* unmanaged<IntPtr, ulong*, int> _memory;
    private delegate* unmanaged<IntPtr, uint*, int> _fan;
    private delegate* unmanaged<IntPtr, uint*, int> _fanRpm;

    public string Name { get; private set; } = "NVIDIA";
    public string Vendor => "NVIDIA";
    public string? DriverVersion { get; private set; }
    public double? VramTotalMb { get; private set; }

    private NvmlGpu() { }

    public static NvmlGpu? TryCreate()
    {
        string path = Path.Combine(Environment.SystemDirectory, "nvml.dll");
        if (!File.Exists(path))
            path = @"C:\Program Files\NVIDIA Corporation\NVSMI\nvml.dll";
        if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out IntPtr lib))
            return null;

        var g = new NvmlGpu { _lib = lib };
        try
        {
            var init = (delegate* unmanaged<int>)Export(lib, "nvmlInit_v2");
            var count = (delegate* unmanaged<uint*, int>)Export(lib, "nvmlDeviceGetCount_v2");
            var byIndex = (delegate* unmanaged<uint, IntPtr*, int>)Export(lib, "nvmlDeviceGetHandleByIndex_v2");
            var name = (delegate* unmanaged<IntPtr, byte*, uint, int>)Export(lib, "nvmlDeviceGetName");
            var driver = (delegate* unmanaged<byte*, uint, int>)Export(lib, "nvmlSystemGetDriverVersion");
            g._shutdown = (delegate* unmanaged<int>)Export(lib, "nvmlShutdown");
            g._temperature = (delegate* unmanaged<IntPtr, int, uint*, int>)Export(lib, "nvmlDeviceGetTemperature");
            g._utilization = (delegate* unmanaged<IntPtr, uint*, int>)Export(lib, "nvmlDeviceGetUtilizationRates");
            g._power = (delegate* unmanaged<IntPtr, uint*, int>)Export(lib, "nvmlDeviceGetPowerUsage");
            g._clock = (delegate* unmanaged<IntPtr, int, uint*, int>)Export(lib, "nvmlDeviceGetClockInfo");
            g._memory = (delegate* unmanaged<IntPtr, ulong*, int>)Export(lib, "nvmlDeviceGetMemoryInfo");
            g._fan = (delegate* unmanaged<IntPtr, uint*, int>)Export(lib, "nvmlDeviceGetFanSpeed");
            g._fanRpm = (delegate* unmanaged<IntPtr, uint*, int>)Export(lib, "nvmlDeviceGetFanSpeedRPM");

            if (init == null || count == null || byIndex == null) { g.Dispose(); return null; }
            int rc = init();
            if (rc != 0) { Log.Info("NVML: Start fehlgeschlagen (Code " + rc + ")"); NativeLibrary.Free(lib); return null; }

            uint n;
            if (count(&n) != 0 || n == 0) { g.Dispose(); return null; }

            IntPtr dev;
            if (byIndex(0, &dev) != 0) { g.Dispose(); return null; }
            g._dev = dev;

            if (name != null)
            {
                byte* buf = stackalloc byte[256];
                if (name(dev, buf, 256) == 0) g.Name = AnsiString(buf);
            }
            if (driver != null)
            {
                byte* buf = stackalloc byte[128];
                if (driver(buf, 128) == 0) g.DriverVersion = AnsiString(buf);
            }
            if (g._memory != null)
            {
                ulong* mem = stackalloc ulong[3];
                if (g._memory(dev, mem) == 0) g.VramTotalMb = mem[0] / 1048576.0;
            }
            Log.Info($"NVML: {g.Name}, Treiber {g.DriverVersion}, {n} Karte(n)");
            return g;
        }
        catch (Exception ex)
        {
            Log.Error("NVML", ex);
            g.Dispose();
            return null;
        }
    }

    public GpuReading Read()
    {
        var r = new GpuReading();
        uint v;
        if (_temperature != null && _temperature(_dev, 0, &v) == 0) r.TempC = v;
        if (_utilization != null)
        {
            uint* u = stackalloc uint[2];
            if (_utilization(_dev, u) == 0) r.LoadPct = u[0];
        }
        if (_power != null && _power(_dev, &v) == 0) r.PowerW = v / 1000.0;
        if (_clock != null && _clock(_dev, 0, &v) == 0) r.CoreMhz = v;  // Grafiktakt
        if (_clock != null && _clock(_dev, 2, &v) == 0) r.MemMhz = v;   // Speichertakt
        if (_memory != null)
        {
            ulong* m = stackalloc ulong[3]; // total, free, used
            if (_memory(_dev, m) == 0) r.VramUsedMb = m[2] / 1048576.0;
        }
        if (_fan != null && _fan(_dev, &v) == 0) r.FanPct = v;
        if (_fanRpm != null)
        {
            uint* f = stackalloc uint[3]; // nvmlFanSpeedInfo_t { version, fan, speed }
            f[0] = 12u | (1u << 24);
            f[1] = 0;
            f[2] = 0;
            if (_fanRpm(_dev, f) == 0) r.FanRpm = f[2];
        }
        return r;
    }

    private static IntPtr Export(IntPtr lib, string name) =>
        NativeLibrary.TryGetExport(lib, name, out IntPtr p) ? p : IntPtr.Zero;

    private static string AnsiString(byte* p)
    {
        int len = 0;
        while (p[len] != 0) len++;
        return Encoding.UTF8.GetString(p, len).Trim();
    }

    public void Dispose()
    {
        if (_lib == IntPtr.Zero) return;
        try
        {
            if (_shutdown != null) _shutdown();
        }
        catch
        {
            // ignorieren
        }
        NativeLibrary.Free(_lib);
        _lib = IntPtr.Zero;
    }
}
