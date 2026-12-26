using System;
using FrameLoadout.Native;
using Microsoft.Win32;

namespace FrameLoadout.Sensors;

/// <summary>CPU-Name, CPU-Auslastung, RAM und Grafikkarten-Daten aus der Windows-Registrierung.</summary>
internal static class SystemInfo
{
    public static string CpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            string? name = key?.GetValue("ProcessorNameString") as string;
            return string.IsNullOrWhiteSpace(name) ? "unbekannt" : System.Text.RegularExpressions.Regex.Replace(name.Trim(), @"\s+", " ",
                System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
        }
        catch
        {
            return "unbekannt";
        }
    }

    public static (double totalMb, double usedMb) Ram()
    {
        var m = new Win32.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.MEMORYSTATUSEX>() };
        if (!Win32.GlobalMemoryStatusEx(ref m)) return (0, 0);
        double total = m.ullTotalPhys / 1048576.0;
        double used = (m.ullTotalPhys - m.ullAvailPhys) / 1048576.0;
        return (total, used);
    }

    public sealed class GpuRegistryInfo
    {
        public string? Name;
        public string? DriverVersion;
        public string? RadeonSoftwareVersion;
        public double? VramMb;
    }

    /// <summary>Grafikkarte eines Herstellers (vendorTag z. B. "VEN_10DE" oder "VEN_1002") in der Registrierung suchen.</summary>
    public static GpuRegistryInfo? FindGpu(string? vendorTag)
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls == null) return null;
            foreach (string sub in cls.GetSubKeyNames())
            {
                if (sub.Length != 4 || !char.IsDigit(sub[0])) continue;
                try
                {
                    using var k = cls.OpenSubKey(sub);
                    if (k == null) continue;
                    string id = (k.GetValue("MatchingDeviceId") as string ?? "").ToUpperInvariant();
                    string desc = k.GetValue("DriverDesc") as string ?? "";
                    if (vendorTag != null && !id.Contains(vendorTag)) continue;
                    if (vendorTag == null && (desc.Contains("Microsoft") || desc.Length == 0)) continue;

                    var info = new GpuRegistryInfo
                    {
                        Name = desc,
                        DriverVersion = k.GetValue("DriverVersion") as string,
                        RadeonSoftwareVersion = k.GetValue("RadeonSoftwareVersion") as string,
                    };
                    object? mem = k.GetValue("HardwareInformation.qwMemorySize");
                    if (mem is long l) info.VramMb = l / 1048576.0;
                    else if (mem is byte[] b && b.Length >= 8) info.VramMb = BitConverter.ToUInt64(b, 0) / 1048576.0;
                    else if (k.GetValue("HardwareInformation.MemorySize") is byte[] b4 && b4.Length >= 4)
                        info.VramMb = BitConverter.ToUInt32(b4, 0) / 1048576.0;
                    return info;
                }
                catch
                {
                    // Unterschlüssel ohne Leserecht überspringen
                }
            }
        }
        catch
        {
            // ignorieren
        }
        return null;
    }
}

/// <summary>CPU-Auslastung aus GetSystemTimes (wie "Prozessorzeit" in Windows).</summary>
internal sealed class CpuLoadMeter
{
    private long _idle, _kernel, _user;
    private bool _hasPrev;

    public double? Read()
    {
        if (!Win32.GetSystemTimes(out long idle, out long kernel, out long user)) return null;
        double? result = null;
        if (_hasPrev)
        {
            long dIdle = idle - _idle;
            long dTotal = (kernel - _kernel) + (user - _user); // Kernel-Zeit enthält Leerlauf
            if (dTotal > 0) result = Math.Clamp((dTotal - dIdle) * 100.0 / dTotal, 0, 100);
        }
        _idle = idle;
        _kernel = kernel;
        _user = user;
        _hasPrev = true;
        return result;
    }
}
