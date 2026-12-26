using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace FrameLoadout.Sensors;

internal sealed unsafe partial class NvApiVoltage
{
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
