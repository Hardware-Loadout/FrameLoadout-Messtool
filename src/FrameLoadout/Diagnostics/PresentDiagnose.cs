using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using FrameLoadout.Frames;

namespace FrameLoadout.Diagnostics;

/// <summary>
/// "--bilddiagnose [Sekunden]": schreibt in bilddiagnose.txt, welche Bild-Meldungen (Present) jedes Programm
/// an Windows schickt – mit Thread, SwapChain, Flags und Start/Ende. Damit lässt sich prüfen, ob ein Spiel
/// Meldungen schickt, die gar kein Bild auf den Bildschirm bringen (z. B. DXGI_PRESENT_TEST).
/// Läuft in einer eigenen Ereignis-Sitzung, auch während Frame Loadout misst. Es wird nichts ins Spiel eingeschleust.
/// </summary>
internal static unsafe class PresentDiagnose
{
    private readonly record struct Ev(long Ts, int Pid, int Tid, string Src, int Id, ulong Chain, uint Flags, int Sync);

    public static void Run(string[] args)
    {
        int seconds = 10;
        int i = Array.IndexOf(args, "--bilddiagnose");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int s)) seconds = Math.Clamp(s, 2, 60);
        string file = Path.Combine(AppContext.BaseDirectory, "bilddiagnose.txt");

        var events = new List<Ev>(200_000);
        var gate = new object();
        using var session = new EtwSession("FrameLoadout-Diagnose", rec =>
        {
            byte* r = (byte*)rec;
            int tid = (int)*(uint*)(r + 8);
            int pid = (int)*(uint*)(r + 12);
            long ts = *(long*)(r + 16);
            Guid provider = *(Guid*)(r + 24);
            ushort id = *(ushort*)(r + 40);
            ushort len = *(ushort*)(r + 86);
            byte* data = *(byte**)(r + 96);
            string src;
            ulong chain = 0;
            uint flags = 0;
            int sync = 0;
            if (provider == FrameCapture.DxgiProvider)
            {
                src = "DXGI";
                if ((id == 42 || id == 55) && data != null)
                {
                    var p = PresentEventData.Read(new ReadOnlySpan<byte>(data, len), *(ushort*)(r + 4));
                    chain = p.SwapChain;
                    flags = p.Flags ?? 0;
                    sync = p.SyncInterval ?? 0;
                }
                else if (len >= 4 && data != null)
                {
                    flags = *(uint*)data; // Present-Ende: Ergebnis (HRESULT)
                }
            }
            else if (provider == FrameCapture.DxgKrnlProvider) src = "DxgKrnl";
            else return;
            lock (gate)
                if (events.Count < 2_000_000) events.Add(new Ev(ts, pid, tid, src, id, chain, flags, sync));
        });
        bool ok = session.Start(new[]
        {
            new EtwSession.Provider("DXGI", FrameCapture.DxgiProvider, 0x2, new ushort[] { 42, 43, 55, 56 }),
            new EtwSession.Provider("DxgKrnl", FrameCapture.DxgKrnlProvider, 0x1 | 0x8000000, new ushort[] { 184, 171, 215 }),
        });
        if (!ok)
        {
            File.WriteAllText(file, "Ereignis-Sitzung nicht gestartet: " + session.Error + Environment.NewLine);
            return;
        }
        Thread.Sleep(seconds * 1000);
        session.Dispose();

        List<Ev> all;
        lock (gate) all = events.OrderBy(e => e.Ts).ToList();
        var ci = CultureInfo.InvariantCulture;
        double freq = System.Diagnostics.Stopwatch.Frequency;
        var sb = new StringBuilder();
        sb.AppendLine(ci, $"Bilddiagnose {DateTime.Now:yyyy-MM-dd HH:mm:ss}, {seconds} s, {all.Count} Ereignisse");
        sb.AppendLine("DXGI 42 = Present-Start, 43 = Present-Ende, 55/56 = Present (Mehrebenen) Start/Ende; Flag 0x1 = DXGI_PRESENT_TEST (kein Bild)");
        sb.AppendLine("DxgKrnl 184 = Present im Treiberkern, 171/215 = Bild an die Anzeige übergeben");

        foreach (var g in all.GroupBy(e => e.Pid).OrderByDescending(g => g.Count()).Take(4))
        {
            string name;
            try { name = System.Diagnostics.Process.GetProcessById(g.Key).ProcessName; }
            catch (ArgumentException) { name = "?"; }
            sb.AppendLine();
            sb.AppendLine(ci, $"=== Prozess {g.Key} ({name}): {g.Count()} Ereignisse ===");
            foreach (var c in g.GroupBy(e => (e.Src, e.Id)).OrderBy(c => c.Key.Src).ThenBy(c => c.Key.Id))
                sb.AppendLine(string.Format(ci, "  {0} {1}: {2} = {3:0.0} pro Sekunde", c.Key.Src, c.Key.Id, c.Count(), c.Count() / (double)seconds));
            sb.AppendLine("  Present-Starts (42/55) nach Thread, SwapChain und Flags:");
            foreach (var c in g.Where(e => e.Src == "DXGI" && (e.Id == 42 || e.Id == 55))
                         .GroupBy(e => (e.Tid, e.Chain, e.Id, e.Flags, e.Sync)).OrderByDescending(c => c.Count()))
                sb.AppendLine(string.Format(ci, "    Thread {0}, SwapChain 0x{1:X}, Ereignis {2}, Flags 0x{3:X}, Sync {4}: {5} = {6:0.0}/s",
                    c.Key.Tid, c.Key.Chain, c.Key.Id, c.Key.Flags, c.Key.Sync, c.Count(), c.Count() / (double)seconds));

            // Verschachtelung: Start, während auf demselben Thread ein Present noch läuft
            var open = new Dictionary<int, int>();
            int nested = 0;
            foreach (var e in g.Where(e => e.Src == "DXGI"))
            {
                bool start = e.Id == 42 || e.Id == 55;
                open.TryGetValue(e.Tid, out int depth);
                if (start) { if (depth > 0) nested++; open[e.Tid] = depth + 1; }
                else open[e.Tid] = Math.Max(0, depth - 1);
            }
            sb.AppendLine(ci, $"  Verschachtelte Present-Starts (gleicher Thread, vorheriges noch offen): {nested}");

            sb.AppendLine("  Ablauf (erste 150 Ereignisse, Zeit in ms ab erstem):");
            long t0 = g.First().Ts;
            foreach (var e in g.Take(150))
                sb.AppendLine(string.Format(ci, "    {0,9:0.000}  {1,-7} {2,3}  Thread {3,6}  SwapChain 0x{4:X}  Flags/Ergebnis 0x{5:X}  Sync {6}",
                    (e.Ts - t0) * 1000.0 / freq, e.Src, e.Id, e.Tid, e.Chain, e.Flags, e.Sync));
        }
        File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
    }
}
