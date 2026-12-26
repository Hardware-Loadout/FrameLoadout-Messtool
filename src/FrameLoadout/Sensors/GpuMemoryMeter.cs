using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FrameLoadout.Sensors;

/// <summary>
/// Belegter Grafikspeicher (VRAM) aus Windows – derselbe Wert wie „Dedizierter GPU-Speicher“ im Task-Manager
/// und „Memory usage“ in MSI Afterburner.
///
/// Nur für AMD-Karten: Die AMD-Schnittstelle (ADL2_Adapter_VRAMUsage_Get) meldet bei der RX 9070 XT zu viel
/// (am 30.11.2026 in Cyberpunk: 20200 MB bei einer 16-GB-Karte, Afterburner und Windows zeigten 8550 MB).
/// NVIDIA-Karten lesen den Wert weiter über NVML.
///
/// Abgefragt wird über pdh.dll (gehört zu Windows) mit den englischen Namen, damit es auf jedem Windows
/// gleich funktioniert.
/// </summary>
internal sealed partial class GpuMemoryMeter : IDisposable
{
    private const uint FormatDouble = 0x00000200;   // PDH_FMT_DOUBLE
    private const uint MoreData = 0x800007D2;       // PDH_MORE_DATA
    private const int ItemSize = 24;                // PDH_FMT_COUNTERVALUE_ITEM_W auf 64 Bit: Name (8) + Status (4+4) + Wert (8)

    private IntPtr _query;
    private IntPtr _counter;
    private IntPtr _buffer;
    private uint _bufferSize;

    private GpuMemoryMeter() { }

    /// <summary>Messung anlegen. null, wenn Windows den Zähler nicht anbietet.</summary>
    public static GpuMemoryMeter? TryCreate()
    {
        var m = new GpuMemoryMeter();
        try
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out m._query) != 0) return null;
            if (PdhAddEnglishCounterW(m._query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out m._counter) != 0)
            {
                m.Dispose();
                Log.Info("VRAM: Windows bietet keinen Zähler für den Grafikspeicher an.");
                return null;
            }
            Log.Info("VRAM: Grafikspeicher kommt von Windows (wie Task-Manager und Afterburner).");
            return m;
        }
        catch (Exception ex)
        {
            Log.Error("VRAM", ex);
            m.Dispose();
            return null;
        }
    }

    /// <summary>Belegter Grafikspeicher in MB, oder null.</summary>
    public double? Read()
    {
        if (_query == IntPtr.Zero || PdhCollectQueryData(_query) != 0) return null;

        uint size = _bufferSize;
        uint rc = PdhGetFormattedCounterArrayW(_counter, FormatDouble, ref size, out uint count, _buffer);
        if (rc == MoreData)
        {
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _buffer = Marshal.AllocHGlobal((int)size);
            _bufferSize = size;
            rc = PdhGetFormattedCounterArrayW(_counter, FormatDouble, ref size, out count, _buffer);
        }
        if (rc != 0 || _buffer == IntPtr.Zero) return null;

        var bytes = new List<double>((int)count);
        for (int i = 0; i < count; i++)
        {
            int at = i * ItemSize;
            uint status = unchecked((uint)Marshal.ReadInt32(_buffer, at + 8));
            if (status > 1) continue;
            bytes.Add(BitConverter.Int64BitsToDouble(Marshal.ReadInt64(_buffer, at + 16)));
        }
        return PickMb(bytes);
    }

    /// <summary>
    /// Windows führt je Grafikkarte einen Eintrag (auch für die eingebaute Grafik des Prozessors und den
    /// Software-Treiber). Die Karte, auf der das Spiel läuft, ist die mit dem meisten belegten Speicher.
    /// </summary>
    internal static double? PickMb(IReadOnlyCollection<double> bytesPerAdapter)
    {
        double max = -1;
        foreach (double b in bytesPerAdapter)
            if (double.IsFinite(b) && b > max) max = b;
        return max < 0 ? null : max / 1048576.0;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_query); // beim Aufräumen ist ein Fehler ohne Folgen
            _query = IntPtr.Zero;
        }
        if (_buffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_buffer);
            _buffer = IntPtr.Zero;
        }
    }

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(IntPtr query);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(IntPtr query);
}
