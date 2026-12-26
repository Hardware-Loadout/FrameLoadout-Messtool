using System;
using System.Diagnostics;
using System.Threading;

namespace FrameLoadout.Sensors;

/// <summary>Fragt alle Sensoren im eingestellten Abstand ab (eigener Hintergrund-Thread).</summary>
internal sealed class SensorHub : IDisposable
{
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly Thread _thread;
    private readonly CpuLoadMeter _cpu = new();
    private CpuPowerMeter? _cpuPower; // CPU-Watt aus der Energiemessung von Windows (wird im Sensor-Thread angelegt)
    private IGpuSensor? _gpu;
    private NvApiVoltage? _nvVolt; // Spannung bei NVIDIA (NVML kann das nicht)
    private volatile int _intervalMs;

    public HardwareInfo Info { get; } = new();
    public volatile SensorSample? Latest;
    public event Action<SensorSample>? Sampled;

    public int IntervalMs
    {
        get => _intervalMs;
        set => _intervalMs = Math.Clamp(value, 100, 5000);
    }

    public SensorHub(int intervalMs)
    {
        IntervalMs = intervalMs;
        Detect();
        _thread = new Thread(Loop) { IsBackground = true, Name = "Sensoren" };
        _thread.Start();
    }

    private void Detect()
    {
        Info.CpuName = SystemInfo.CpuName();
        Info.RamTotalMb = SystemInfo.Ram().totalMb;

        _gpu = NvmlGpu.TryCreate();
        if (_gpu != null) _nvVolt = NvApiVoltage.TryCreate();
        string? vendorTag = "VEN_10DE";
        if (_gpu == null)
        {
            _gpu = AdlGpu.TryCreate();
            vendorTag = "VEN_1002";
        }

        if (_gpu != null)
        {
            var reg = SystemInfo.FindGpu(vendorTag);
            Info.GpuName = _gpu.Name;
            Info.GpuVendor = _gpu.Vendor;
            Info.GpuDriver = _gpu.DriverVersion ?? reg?.RadeonSoftwareVersion ?? reg?.DriverVersion;
            Info.VramTotalMb = _gpu.VramTotalMb ?? reg?.VramMb;
            if (_gpu is AdlGpu adl)
            {
                adl.DriverVersion = Info.GpuDriver;
                adl.VramTotalMb = Info.VramTotalMb;
            }
        }
        else
        {
            var reg = SystemInfo.FindGpu(null);
            if (reg?.Name != null)
            {
                Info.GpuName = reg.Name;
                Info.GpuDriver = reg.DriverVersion;
                Info.VramTotalMb = reg.VramMb;
            }
            Log.Info("Keine NVIDIA/AMD-Schnittstelle gefunden – nur Name aus der Registrierung.");
        }
        var board = GpuBoard.Find(GpuBoard.VendorTag(Info.GpuVendor), Info.GpuName);
        if (board != null)
        {
            Info.GpuBoardPartner = board.Partner;
            Info.GpuPciId = board.PciId;
            Info.GpuSubsystemId = board.SubsystemId.Length == 0 ? null : board.SubsystemId;
        }
        Log.Info("Karte: " + GpuBoard.Describe(board));
        Log.Info($"Hardware: GPU={Info.GpuName} ({Info.GpuVendor}), Treiber={Info.GpuDriver}, VRAM={Info.VramTotalMb:0} MB, CPU={Info.CpuName}");
    }

    private void Loop()
    {
        _cpu.Read(); // Startwert für die Auslastung
        _cpuPower = CpuPowerMeter.TryCreate(); // hier statt beim Programmstart, damit das Fenster nicht darauf wartet
        do
        {
            try
            {
                var s = Sample();
                Latest = s;
                Sampled?.Invoke(s);
            }
            catch (Exception ex)
            {
                Log.Error("Sensorabfrage", ex);
            }
        }
        while (!_stop.Wait(_intervalMs));
    }

    private SensorSample Sample()
    {
        var s = new SensorSample { Ts = Stopwatch.GetTimestamp(), Time = DateTime.Now };
        if (_gpu != null)
        {
            var g = _gpu.Read();
            s.GpuTempC = g.TempC;
            s.GpuLoadPct = g.LoadPct;
            s.GpuPowerW = g.PowerW;
            s.GpuCoreMhz = g.CoreMhz;
            s.GpuMemMhz = g.MemMhz;
            s.VramUsedMb = g.VramUsedMb;
            s.FanPct = g.FanPct;
            s.FanRpm = g.FanRpm;
            s.GpuVoltMv = g.VoltMv ?? _nvVolt?.ReadMv();
        }
        s.CpuLoadPct = _cpu.Read();
        s.CpuPowerW = _cpuPower?.Read();
        s.RamUsedMb = SystemInfo.Ram().usedMb;
        // CPU-Temperatur: nur mit Kernel-Treiber lesbar -> bewusst nicht verfügbar.
        // (Die "Thermozone" von Windows liefert auf Desktop-PCs meist einen festen Scheinwert.)
        return s;
    }

    public void Dispose()
    {
        _stop.Set();
        _thread.Join(2000);
        _gpu?.Dispose();
        _cpuPower?.Dispose();
    }
}
