using System;
using System.Runtime.InteropServices;

namespace FrameLoadout.Sensors;

/// <summary>
/// Stromverbrauch des Prozessors in Watt – ohne eigenen Treiber.
///
/// Windows 10/11 misst die Leistung des Prozessors selbst (der Prozessor zählt seine Energie mit, Windows
/// liest das aus) und stellt sie als Leistungsindikator "Energy Meter" bereit, deutsch "Energiemessung".
/// Der Eintrag "RAPL_Package0_PKG" ist der ganze Prozessor (alle Kerne + eingebaute Grafik + Rest).
/// Das ist dieselbe Quelle, aus der HWiNFO & Co. "CPU Package Power" lesen.
///
/// Abgefragt wird über pdh.dll (gehört zu Windows) mit den englischen Namen, damit es auf jedem
/// Windows gleich funktioniert. Bietet der PC den Zähler nicht an, bleibt der Wert leer.
/// </summary>
internal sealed partial class CpuPowerMeter : IDisposable
{
    private const uint FormatDouble = 0x00000200;   // PDH_FMT_DOUBLE
    private const uint MoreData = 0x800007D2;       // PDH_MORE_DATA: Puffer zu klein, benötigte Größe wird gemeldet
    private const int ItemSize = 24;                // PDH_FMT_COUNTERVALUE_ITEM_W auf 64 Bit: Name (8) + Status (4+4) + Wert (8)

    private IntPtr _query;
    private IntPtr _counter;
    private IntPtr _buffer;
    private uint _bufferSize;

    private CpuPowerMeter() { }

    /// <summary>Messung anlegen. null, wenn Windows auf diesem PC keinen Energie-Zähler anbietet.</summary>
    public static CpuPowerMeter? TryCreate()
    {
        var m = new CpuPowerMeter();
        try
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out m._query) != 0) return null;
            if (PdhAddEnglishCounterW(m._query, @"\Energy Meter(*)\Power", IntPtr.Zero, out m._counter) != 0)
            {
                m.Dispose();
                Log.Info("CPU-Watt: Windows bietet auf diesem PC keine Energiemessung an.");
                return null;
            }
            // Startwert; der erste echte Wert kommt bei der zweiten Abfrage. Ein Fehler hier zeigt sich dort.
            uint first = PdhCollectQueryData(m._query);
            Log.Info("CPU-Watt: Energiemessung von Windows gefunden." + (first == 0 ? "" : $" (erste Abfrage: 0x{first:X8})"));
            return m;
        }
        catch (Exception ex)
        {
            Log.Error("CPU-Watt", ex);
            m.Dispose();
            return null;
        }
    }

    /// <summary>Aktuelle Leistung des Prozessors in Watt (bei mehreren Prozessoren die Summe), oder null.</summary>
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

        double milliwatt = 0;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            int at = i * ItemSize;
            string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(_buffer, at)) ?? "";
            uint status = unchecked((uint)Marshal.ReadInt32(_buffer, at + 8));
            // Nur der ganze Prozessor ("..._PKG"); die übrigen Einträge sind Teilmengen davon (Kerne, Grafik, RAM).
            if (status > 1 || !name.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)) continue;
            milliwatt += BitConverter.Int64BitsToDouble(Marshal.ReadInt64(_buffer, at + 16));
            found = true;
        }
        if (!found) return null;
        double watt = milliwatt / 1000.0;
        return watt is > 0 and < 2000 ? watt : null; // unplausible Werte verwerfen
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
