using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FrameLoadout.Sensors;

/// <summary>
/// GPU-Kernspannung bei NVIDIA. NVML kennt keine Spannung, deshalb über nvapi64.dll
/// (installiert der NVIDIA-Treiber selbst nach C:\Windows\System32, nichts wird heruntergeladen).
/// Die Spannungsabfrage ist eine nicht offiziell beschriebene NVAPI-Funktion
/// ("ClientVoltRailsGetStatus"). Sie wird nur gelesen, nie etwas an der Karte verändert.
/// </summary>
internal sealed unsafe class NvApiVoltage
{
    private const uint IdInitialize = 0x0150E828;
    private const uint IdEnumPhysicalGpus = 0xE5AC921F;
    private const uint IdVoltRailsGetStatus = 0x465F9BCF;

    private IntPtr _gpu;
    private delegate* unmanaged<IntPtr, uint*, int> _status;
    private uint _size;      // Größe der Antwort-Struktur, die der Treiber akzeptiert
    private int _offset;     // Stelle der Spannung (Mikrovolt) in der Antwort

    // Bekannter Aufbau: version, flags, 8 x reserviert, Spannung in µV, ... (Gesamtgröße 0x4C)
    private const uint KnownSize = 0x4C;
    private const int KnownOffset = 40;

    private NvApiVoltage() { }

    private static bool Load(out delegate* unmanaged<IntPtr, uint*, int> status, out IntPtr gpu)
    {
        status = null;
        gpu = IntPtr.Zero;
        string path = Path.Combine(Environment.SystemDirectory, "nvapi64.dll");
        if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out IntPtr lib)) return false;
        if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out IntPtr qi)) return false;
        var query = (delegate* unmanaged<uint, IntPtr>)qi;

        var init = (delegate* unmanaged<int>)query(IdInitialize);
        var enumGpus = (delegate* unmanaged<IntPtr*, uint*, int>)query(IdEnumPhysicalGpus);
        status = (delegate* unmanaged<IntPtr, uint*, int>)query(IdVoltRailsGetStatus);
        if (init == null || enumGpus == null || status == null) return false;
        if (init() != 0) return false;

        IntPtr* handles = stackalloc IntPtr[64];
        uint count = 0;
        if (enumGpus(handles, &count) != 0 || count == 0) return false;
        gpu = handles[0];
        return true;
    }

    public static NvApiVoltage? TryCreate()
    {
        try
        {
            if (!Load(out var status, out var gpu)) { Log.Info("NVAPI: Spannung nicht verfügbar."); return null; }
            var v = new NvApiVoltage { _gpu = gpu, _status = status, _size = KnownSize, _offset = KnownOffset };
            double? first = v.ReadMv();
            if (first == null) { Log.Info("NVAPI: Spannungsabfrage liefert keinen gültigen Wert."); return null; }
            Log.Info($"NVAPI: GPU-Spannung lesbar ({first:0} mV).");
            return v;
        }
        catch (Exception ex)
        {
            Log.Error("NVAPI", ex);
            return null;
        }
    }

    /// <summary>Aktuelle Kernspannung in Millivolt, oder null.</summary>
    public double? ReadMv()
    {
        uint* buf = stackalloc uint[1024];
        new Span<uint>(buf, 1024).Clear();
        buf[0] = _size | (1u << 16);
        if (_status(_gpu, buf) != 0) return null;
        uint uv = buf[_offset / 4];
        if (uv < 300_000 || uv > 1_500_000) return null; // unplausibel
        return uv / 1000.0;
    }

    /// <summary>
    /// Prüfmodus "--spannungstest": probiert alle Strukturgrößen durch und schreibt auf,
    /// welche der Treiber annimmt und wo ein Spannungswert steht. Danach 20 Messwerte im Sekundentakt.
    /// </summary>
    public static void Probe(string file)
    {
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        try
        {
            if (!Load(out var status, out var gpu)) { sb.AppendLine("NVAPI nicht ladbar."); File.WriteAllText(file, sb.ToString()); return; }
            uint* buf = stackalloc uint[1024];
            for (uint ver = 1; ver <= 3; ver++)
            {
                for (uint size = 8; size <= 0x400; size += 4)
                {
                    new Span<uint>(buf, 1024).Clear();
                    buf[0] = size | (ver << 16);
                    int rc = status(gpu, buf);
                    if (rc != 0) continue;
                    sb.Append(ci, $"Version {ver}, Größe 0x{size:X}: angenommen.");
                    for (int i = 1; i < size / 4; i++)
                        if (buf[i] >= 300_000 && buf[i] <= 1_500_000)
                            sb.Append(ci, $"  Offset {i * 4}: {buf[i]} µV");
                    sb.AppendLine();
                }
            }
            var v = new NvApiVoltage { _gpu = gpu, _status = status, _size = KnownSize, _offset = KnownOffset };
            sb.AppendLine("Messwerte mit Größe 0x4C / Offset 40:");
            for (int n = 0; n < 20; n++)
            {
                double? mv = v.ReadMv();
                sb.AppendLine(DateTime.Now.ToString("HH:mm:ss", ci) + "  " + (mv?.ToString("0.0", ci) ?? "–") + " mV");
                System.Threading.Thread.Sleep(1000);
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine("Fehler: " + ex.Message);
        }
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
    }
}
