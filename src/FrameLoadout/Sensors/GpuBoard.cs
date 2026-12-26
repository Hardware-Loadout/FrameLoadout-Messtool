using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace FrameLoadout.Sensors;

/// <summary>
/// Welche Karte genau steckt im PC? Windows kennt für jede Grafikkarte die PCI-Kennung, z. B.
/// "PCI\VEN_10DE&amp;DEV_2484&amp;SUBSYS_39031462": Chip 10DE:2484 (NVIDIA RTX 3070), gebaut von 1462 (MSI),
/// Modellnummer 3903 (bei MSI die Gaming X Trio). Nur lesen, über die Windows-Geräteverwaltung (SetupAPI).
/// </summary>
internal static class GpuBoard
{
    /// <summary>Ergebnis: Chip-Kennung, Kartenhersteller-Kennung und Name des Kartenherstellers.</summary>
    internal sealed record Info(string PciId, string SubsystemId, string? Partner);

    /// <summary>Bekannte Kartenhersteller nach PCI-Kennung (die 4 letzten Stellen von SUBSYS).</summary>
    private static readonly Dictionary<string, string> Partners = new(StringComparer.OrdinalIgnoreCase)
    {
        ["10DE"] = "NVIDIA",      // Founders Edition
        ["1002"] = "AMD",         // Referenzkarte
        ["8086"] = "Intel",       // Limited Edition
        ["1462"] = "MSI",
        ["1043"] = "ASUS",
        ["1458"] = "Gigabyte",
        ["3842"] = "EVGA",
        ["19DA"] = "Zotac",
        ["1569"] = "Palit",
        ["10B0"] = "Gainward",
        ["1B4C"] = "KFA2/Galax",
        ["196E"] = "PNY",
        ["7377"] = "Colorful",
        ["1DA2"] = "Sapphire",
        ["174B"] = "Sapphire",
        ["148C"] = "PowerColor",
        ["1682"] = "XFX",
        ["1EAE"] = "XFX",
        ["1849"] = "ASRock",
        ["1D05"] = "Tongfang",
        ["1F96"] = "Sparkle",
        ["1ACC"] = "Point of View",
        ["1048"] = "Elsa",
        ["1028"] = "Dell",
        ["103C"] = "HP",
        ["17AA"] = "Lenovo",
        ["1025"] = "Acer",
    };

    private static readonly Regex PciPattern = new(
        @"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})&SUBSYS_([0-9A-F]{4})([0-9A-F]{4})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Kennung aus dem Windows-Gerätenamen lesen. Null, wenn sie nicht darin steht.</summary>
    internal static Info? Parse(string? instanceId)
    {
        if (string.IsNullOrEmpty(instanceId)) return null;
        var m = PciPattern.Match(instanceId);
        if (!m.Success) return null;
        string ven = m.Groups[1].Value.ToUpperInvariant();
        string dev = m.Groups[2].Value.ToUpperInvariant();
        string subDev = m.Groups[3].Value.ToUpperInvariant();
        string subVen = m.Groups[4].Value.ToUpperInvariant();
        if (subVen == "0000") return new Info($"{ven}:{dev}", "", null);
        return new Info($"{ven}:{dev}", $"{subVen}:{subDev}", PartnerName(subVen));
    }

    internal static string? PartnerName(string subVendor) =>
        Partners.TryGetValue(subVendor, out string? n) ? n : null;

    /// <summary>
    /// Die Karte suchen, deren Chip-Hersteller passt (vendorTag z. B. "10DE") und deren Name möglichst genau
    /// dem gemessenen Namen entspricht. Gibt es mehrere gleiche, nimmt es die erste.
    /// </summary>
    internal static Info? Find(string? chipVendor, string? gpuName)
    {
        try
        {
            var all = Devices();
            Info? sameVendor = null;
            foreach (var (id, name) in all)
            {
                var info = Parse(id);
                if (info == null) continue;
                bool vendorOk = chipVendor == null || info.PciId.StartsWith(chipVendor + ":", StringComparison.OrdinalIgnoreCase);
                if (!vendorOk) continue;
                if (gpuName != null && string.Equals(name?.Trim(), gpuName.Trim(), StringComparison.OrdinalIgnoreCase)) return info;
                sameVendor ??= info;
            }
            return sameVendor;
        }
        catch (Exception ex)
        {
            Log.Info("Kartenhersteller nicht lesbar: " + ex.Message);
            return null;
        }
    }

    /// <summary>Chip-Hersteller-Kennung zum Namen aus NVML/ADL.</summary>
    internal static string? VendorTag(string? vendor) => vendor switch
    {
        "NVIDIA" => "10DE",
        "AMD" => "1002",
        "Intel" => "8086",
        _ => null,
    };

    // ---------- Windows-Geräteverwaltung ----------

    private static readonly Guid DisplayClass = new("4d36e968-e325-11ce-bfc1-08002be10318");
    private const uint DIGCF_PRESENT = 0x2;
    private const uint SPDRP_DEVICEDESC = 0x0;
    private const uint SPDRP_FRIENDLYNAME = 0xC;
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, string? enumerator, IntPtr parent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA data, [Out] char[] id, int size, out int required);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref SP_DEVINFO_DATA data, uint property,
        out uint regType, byte[]? buffer, int size, out int required);

    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    /// <summary>Alle eingesteckten Grafikkarten: Windows-Gerätename und Anzeigename.</summary>
    private static List<(string id, string? name)> Devices()
    {
        var list = new List<(string, string?)>();
        Guid cls = DisplayClass;
        IntPtr set = SetupDiGetClassDevsW(ref cls, null, IntPtr.Zero, DIGCF_PRESENT);
        if (set == InvalidHandle || set == IntPtr.Zero) return list;
        try
        {
            for (uint i = 0; i < 16; i++)
            {
                var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiEnumDeviceInfo(set, i, ref data)) break;
                var id = new char[512];
                if (!SetupDiGetDeviceInstanceIdW(set, ref data, id, id.Length, out _)) continue;
                string? name = Property(set, ref data, SPDRP_FRIENDLYNAME) ?? Property(set, ref data, SPDRP_DEVICEDESC);
                list.Add((new string(id, 0, Math.Max(0, Array.IndexOf(id, '\0'))), name)); // bis zum Endzeichen
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return list;
    }

    private static string? Property(IntPtr set, ref SP_DEVINFO_DATA data, uint property)
    {
        var buffer = new byte[1024];
        if (!SetupDiGetDeviceRegistryPropertyW(set, ref data, property, out _, buffer, buffer.Length, out int required)) return null;
        string s = Encoding.Unicode.GetString(buffer, 0, Math.Max(0, Math.Min(required, buffer.Length))).TrimEnd('\0');
        return s.Length == 0 ? null : s;
    }

    /// <summary>Kurztext für Protokoll und Selbsttest.</summary>
    internal static string Describe(Info? i) =>
        i == null ? "unbekannt" : string.Create(CultureInfo.InvariantCulture,
            $"{i.Partner ?? "unbekannter Hersteller"} (Chip {i.PciId}, Karte {(i.SubsystemId.Length == 0 ? "–" : i.SubsystemId)})");
}
