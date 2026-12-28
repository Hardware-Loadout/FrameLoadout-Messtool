using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace FrameLoadout.Frames;

/// <summary>Woher ein Bild-Ereignis kommt. Höhere Zahl = bevorzugte Quelle.</summary>
internal enum FrameSource : byte
{
    None = 0,
    KernelHistory = 1,
    KernelHistoryDetailed = 2,
    KernelPresent = 3,
    D3D9 = 4,
    Dxgi = 5,
}

internal static class FrameSourceNames
{
    public static string Of(FrameSource s) => s switch
    {
        FrameSource.Dxgi => "DXGI",
        FrameSource.D3D9 => "D3D9",
        FrameSource.KernelPresent => "DxgKrnl-Present",
        FrameSource.KernelHistoryDetailed => "DxgKrnl-PresentHistoryDetailed",
        FrameSource.KernelHistory => "DxgKrnl-PresentHistory",
        _ => "keine",
    };
}

/// <summary>Ein Bild: Zeitpunkt (QPC-Ticks) und Abstand zum vorherigen Bild in ms.</summary>
internal readonly record struct FrameSample(long Ts, double Ms);

/// <summary>Ringspeicher für die letzten Bilder eines Datenstroms.</summary>
internal sealed class FrameRing
{
    private readonly long[] _ts;
    private readonly double[] _ms;
    private int _head;
    private int _count;

    public FrameRing(int capacity)
    {
        _ts = new long[capacity];
        _ms = new double[capacity];
    }

    public void Add(long ts, double ms)
    {
        _ts[_head] = ts;
        _ms[_head] = ms;
        _head = (_head + 1) % _ts.Length;
        if (_count < _ts.Length) _count++;
    }

    public int CountSince(long minTs)
    {
        int n = 0;
        for (int i = 0; i < _count; i++)
        {
            int idx = (_head - 1 - i + _ts.Length) % _ts.Length;
            if (_ts[idx] < minTs) break;
            n++;
        }
        return n;
    }

    /// <summary>Kopiert die letzten n Bilder in zeitlicher Reihenfolge.</summary>
    public void CopyLast(int n, List<FrameSample> dst)
    {
        if (n > _count) n = _count;
        for (int i = n - 1; i >= 0; i--)
        {
            int idx = (_head - 1 - i + _ts.Length) % _ts.Length;
            dst.Add(new FrameSample(_ts[idx], _ms[idx]));
        }
    }

    /// <summary>Kopiert alle Bilder ab minTs in zeitlicher Reihenfolge.</summary>
    public void CopySince(long minTs, List<FrameSample> dst)
    {
        int n = CountSince(minTs);
        for (int i = n - 1; i >= 0; i--)
        {
            int idx = (_head - 1 - i + _ts.Length) % _ts.Length;
            dst.Add(new FrameSample(_ts[idx], _ms[idx]));
        }
    }
}

internal sealed class FrameStream
{
    public FrameStream(int pid, FrameSource source, ulong ctx)
    {
        Pid = pid;
        Source = source;
        Ctx = ctx;
    }

    public int Pid { get; }
    public FrameSource Source { get; }
    public ulong Ctx { get; }
    /// <summary>Allererstes Bild. Es steht nicht im Ringspeicher, weil es noch keine Dauer hat.</summary>
    public long FirstTs;
    public long LastTs;
    /// <summary>Gezählte Bilder dieses Datenstroms seit Beginn (für die Gegenprobe).</summary>
    public long Count;
    public readonly FrameRing Ring = new(16384);
}

/// <summary>Bilder einer laufenden Messung.</summary>
internal sealed class RecordingBuffer
{
    public int Pid;
    public long StartTs;
    public long EndTs; // 0 = läuft noch
    public FrameSource Source;
    public readonly List<FrameSample> Frames = new(1 << 16);
    /// <summary>Alle Bild-Meldungen des Spiels im Messzeitraum je Quelle (für die Gegenprobe beim Grafiktreiber).</summary>
    public readonly long[] CountBySource = new long[6];
}

/// <summary>Live-Werte für Overlay und Hauptfenster.</summary>
internal sealed class LiveFrames
{
    public static readonly LiveFrames Empty = new();
    public bool HasData;
    public int Pid;
    public FrameSource Source;
    public double Fps;
    public double FrametimeMs;
    public double Low1Fps;
    public double Low01Fps;
    /// <summary>Durchschnitts-FPS: während einer Messung seit Messbeginn, sonst letzte 10 Sekunden.</summary>
    public double AvgFps;
    /// <summary>true = Lows seit Messbeginn (wie Afterburner), false = letzte 10 Sekunden.</summary>
    public bool LowsFromRecording;
    /// <summary>Gegenprobe beim Grafiktreiber (letzte Sekunden). Mismatch = Zählung unsicher.</summary>
    public CountCheckResult Check = CountCheckResult.None;
}

/// <summary>
/// Sammelt die Bild-Ereignisse aller Programme und wählt das Spiel aus:
/// das Programm im Vordergrund, das gerade Bilder ausgibt.
/// </summary>
internal sealed class PresentTracker
{
    private sealed class PidState
    {
        public readonly long[] LastBySource = new long[6];
        /// <summary>Alle Bild-Meldungen je Quelle seit Beginn (auch die, die wegen einer besseren Quelle nicht zählen).</summary>
        public readonly long[] Count = new long[6];
    }

    /// <summary>Zeitraum der laufenden Gegenprobe beim Grafiktreiber.</summary>
    private const double CheckWindowSeconds = 2;
    private FrameStream? _checkStream;
    private long _checkTs;
    private long _checkCounted;
    private readonly long[] _checkBase = new long[6];
    private CountCheckResult _checkLast = CountCheckResult.None;
    private CountCheckResult _checkShown = CountCheckResult.None;

    private readonly object _lock = new();
    private readonly Dictionary<(int, FrameSource, ulong), FrameStream> _streams = new();
    private readonly Dictionary<int, PidState> _pids = new();
    private readonly int _ownPid = Environment.ProcessId;
    private readonly long _freq = Stopwatch.Frequency;
    private readonly List<FrameSample> _tmp = new(8192);
    private FrameStream? _primary;
    private int _targetPid;
    private RecordingBuffer? _rec;
    private long _lastCleanup;
    private long _eventsTotal;

    // Wie verspätet Windows die Bild-Ereignisse liefert (größter Wert der letzten Sekunden).
    private long _lagCur, _lagPrev, _lagWindowStart;

    // Lows seit Messbeginn: höchstens einmal pro Sekunde neu berechnen.
    private long _recStatsTs;
    private RecordingBuffer? _recStatsFor;
    private double _recLow1, _recLow01, _recAvg;

    public long EventsTotal => Interlocked.Read(ref _eventsTotal);

    /// <summary>
    /// Um so viele Sekunden zeigt der Graph "in die Vergangenheit": so lange braucht Windows höchstens,
    /// bis ein Bild gemeldet ist. Dadurch läuft der Graph gleichmäßig statt in Sprüngen.
    /// </summary>
    public double GraphDelaySeconds
    {
        get
        {
            lock (_lock)
            {
                double lag = Math.Max(_lagCur, _lagPrev) / (double)_freq;
                return Math.Clamp(lag + 0.01, 0.03, 0.5);
            }
        }
    }

    /// <summary>Die letzten Bilder des Spiels für den Graphen kopieren. Rückgabe: aktueller Zeitpunkt (QPC-Ticks), 0 = kein Spiel.</summary>
    public long CopyGraph(int frameCount, List<FrameSample> dst)
    {
        dst.Clear();
        lock (_lock)
        {
            var st = _primary;
            if (st == null) return 0;
            st.Ring.CopyLast(frameCount, dst);
            return Stopwatch.GetTimestamp();
        }
    }

    public int TargetPid
    {
        get { lock (_lock) return _targetPid; }
    }

    /// <summary>Wird vom ETW-Thread für jedes Present aufgerufen.</summary>
    public void OnPresent(int pid, long ts, FrameSource src, ulong ctx)
    {
        Interlocked.Increment(ref _eventsTotal);
        if (pid == _ownPid || pid <= 4) return;

        long arrival = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            long lag = arrival - ts;
            if (arrival - _lagWindowStart > 2 * _freq)
            {
                _lagPrev = _lagCur;
                _lagCur = 0;
                _lagWindowStart = arrival;
            }
            if (lag > _lagCur) _lagCur = lag;

            if (!_pids.TryGetValue(pid, out var ps))
                _pids[pid] = ps = new PidState();
            int si = (int)src;
            if (ts > ps.LastBySource[si]) ps.LastBySource[si] = ts;
            ps.Count[si]++;
            var recAll = _rec;
            if (recAll != null && recAll.Pid == pid && ts >= recAll.StartTs && (recAll.EndTs == 0 || ts <= recAll.EndTs))
                recAll.CountBySource[si]++;

            // Liefert dasselbe Programm auch über eine bessere Quelle, wird diese hier ignoriert
            // (sonst würde jedes Bild doppelt gezählt).
            for (int s = si + 1; s < ps.LastBySource.Length; s++)
                if (ps.LastBySource[s] != 0 && Math.Abs(ts - ps.LastBySource[s]) < _freq)
                    return;

            var key = (pid, src, ctx);
            if (!_streams.TryGetValue(key, out var st))
                _streams[key] = st = new FrameStream(pid, src, ctx);

            if (st.LastTs == 0) st.FirstTs = ts;
            else if (ts > st.LastTs)
            {
                double ms = (ts - st.LastTs) * 1000.0 / _freq;
                st.Ring.Add(ts, ms);
                st.Count++;
                var rec = _rec;
                if (rec != null && ReferenceEquals(st, _primary) && ts >= rec.StartTs && (rec.EndTs == 0 || ts <= rec.EndTs))
                {
                    rec.Frames.Add(new FrameSample(ts, ms));
                    rec.Source = src;
                }
            }
            if (ts > st.LastTs) st.LastTs = ts;
        }
    }

    /// <summary>Spiel auswählen. fgAllowed = Vordergrundprogramm steht nicht auf der Ignorier-Liste.</summary>
    public void Update(int foregroundPid, bool fgAllowed) => Update(foregroundPid, fgAllowed, Stopwatch.GetTimestamp());

    /// <summary>Wie Update, mit vorgegebener Uhrzeit (QPC-Ticks) – für Tests.</summary>
    internal void Update(int foregroundPid, bool fgAllowed, long now)
    {
        lock (_lock)
        {
            long active = _freq * 3 / 2;

            if (_rec is { Pid: not 0 })
            {
                _targetPid = _rec.Pid; // Während einer Messung bleibt das Spiel fest
            }
            else
            {
                if (foregroundPid > 0 && foregroundPid != _ownPid && fgAllowed && IsActive(foregroundPid, now, active))
                    _targetPid = foregroundPid;
                else if (_targetPid != 0 && !IsActive(_targetPid, now, _freq * 3))
                    _targetPid = 0;

                if (_rec != null && _rec.Pid == 0 && _targetPid != 0)
                    _rec.Pid = _targetPid;
            }

            var best = _targetPid == 0 ? null : Best(_targetPid, now, active);
            // Hängt das Spiel während einer Messung länger als 1,5 s, liefert es kurz gar keine Bilder. Der Datenstrom
            // bleibt trotzdem gewählt – sonst fehlte genau das lange Bild danach und die Messung sähe zu gut aus.
            bool keep = best == null && _rec is { Pid: not 0 } && _primary?.Pid == _rec.Pid;
            if (!keep)
            {
                if (best != null && !ReferenceEquals(best, _primary)) AddMissedFrames(best);
                _primary = best;
            }
            UpdateCheck(now);

            if (now - _lastCleanup > _freq * 10)
            {
                _lastCleanup = now;
                var dead = new List<(int, FrameSource, ulong)>();
                foreach (var kv in _streams)
                    if (now - kv.Value.LastTs > _freq * 30 && !ReferenceEquals(kv.Value, _primary))
                        dead.Add(kv.Key);
                foreach (var k in dead) _streams.Remove(k);

                var deadPids = new List<int>();
                foreach (var kv in _pids)
                {
                    long last = 0;
                    foreach (long t in kv.Value.LastBySource) last = Math.Max(last, t);
                    if (now - last > _freq * 30 && kv.Key != _targetPid) deadPids.Add(kv.Key);
                }
                foreach (int p in deadPids) _pids.Remove(p);
            }
        }
    }

    /// <summary>
    /// Baut das Spiel seine Bildausgabe während der Messung neu auf (z. B. andere Auflösung), kommen die Bilder aus
    /// einem neuen Datenstrom. Bis zum Umschalten sind schon Bilder vergangen: Sie werden hier nachgetragen, jedes mit
    /// dem Abstand zum vorigen. So bleibt die Messung lückenlos, und ein Hänger beim Wechsel ist enthalten.
    /// </summary>
    private void AddMissedFrames(FrameStream next)
    {
        if (_rec is not { Frames.Count: > 0 } rec || rec.Pid != next.Pid) return;
        long last = rec.Frames[^1].Ts;
        _tmp.Clear();
        next.Ring.CopySince(last + 1, _tmp);
        Add(next.FirstTs);
        foreach (var frame in _tmp) Add(frame.Ts);

        void Add(long ts)
        {
            if (ts <= last || (rec.EndTs != 0 && ts > rec.EndTs)) return;
            rec.Frames.Add(new FrameSample(ts, (ts - last) * 1000.0 / _freq));
            rec.Source = next.Source;
            last = ts;
        }
    }

    /// <summary>
    /// Gegenprobe beim Grafiktreiber alle 2 Sekunden: gezählte Bilder des Spiels gegen die Bilder, die beim
    /// Grafiktreiber ankommen. Als unsicher gemeldet wird erst, wenn zwei Zeiträume hintereinander abweichen
    /// (ein einzelner Ausreißer, z. B. beim Laden, löst keine Warnung aus).
    /// </summary>
    private void UpdateCheck(long now)
    {
        var st = _primary;
        if (st == null || !_pids.TryGetValue(st.Pid, out var ps))
        {
            _checkStream = null;
            _checkLast = _checkShown = CountCheckResult.None;
            return;
        }
        if (!ReferenceEquals(st, _checkStream))
        {
            _checkStream = st;
            _checkTs = now;
            _checkCounted = st.Count;
            Array.Copy(ps.Count, _checkBase, _checkBase.Length);
            _checkLast = _checkShown = CountCheckResult.None;
            return;
        }
        if (now - _checkTs < CheckWindowSeconds * _freq) return;

        Span<long> delta = stackalloc long[6];
        for (int i = 0; i < delta.Length; i++) delta[i] = ps.Count[i] - _checkBase[i];
        // Gezählt = der Datenstrom, aus dem auch die angezeigten FPS und die Messung kommen
        var res = CountCheck.Evaluate(st.Source, st.Count - _checkCounted, delta);
        _checkCounted = st.Count;
        bool firstMismatch = res.Status == CountCheckStatus.Mismatch && _checkLast.Status != CountCheckStatus.Mismatch;
        if (!firstMismatch) _checkShown = res; // beim ersten Abweichen noch das alte Ergebnis zeigen
        _checkLast = res;
        _checkTs = now;
        Array.Copy(ps.Count, _checkBase, _checkBase.Length);
    }

    private bool IsActive(int pid, long now, long window)
    {
        if (!_pids.TryGetValue(pid, out var ps)) return false;
        foreach (long t in ps.LastBySource)
            if (t != 0 && now - t < window) return true;
        return false;
    }

    private FrameStream? Best(int pid, long now, long window)
    {
        FrameStream? best = null;
        int bestCount = -1;
        foreach (var st in _streams.Values)
        {
            if (st.Pid != pid || now - st.LastTs > window) continue;
            int c = st.Ring.CountSince(now - _freq);
            if (best == null || st.Source > best.Source || (st.Source == best.Source && c > bestCount))
            {
                best = st;
                bestCount = c;
            }
        }
        return best;
    }

    /// <summary>
    /// Live-Werte: FPS (letzte Sekunde), Frametime (letztes Bild, wie Afterburner),
    /// Lows: während einer Messung seit Messbeginn (wie Afterburner), sonst letzte 10 s.
    /// </summary>
    public LiveFrames GetLive() => GetLiveAt(Stopwatch.GetTimestamp());

    /// <summary>Wie GetLive, mit vorgegebener Uhrzeit (QPC-Ticks) – für Tests.</summary>
    internal LiveFrames GetLiveAt(long now)
    {
        List<FrameSample> frames;
        FrameStream? st;
        double[]? recMs = null;
        RecordingBuffer? rec;
        CountCheckResult check;
        lock (_lock)
        {
            st = _primary;
            if (st == null) return LiveFrames.Empty;
            if (now - st.LastTs > 2 * _freq) return new LiveFrames { Pid = st.Pid, Source = st.Source };
            check = ReferenceEquals(_checkStream, st) ? _checkShown : CountCheckResult.None;
            _tmp.Clear();
            st.Ring.CopySince(st.LastTs - 10 * _freq, _tmp);
            frames = new List<FrameSample>(_tmp);

            rec = _rec is { EndTs: 0 } r && r.Pid == st.Pid && r.Frames.Count >= 2 ? r : null;
            if (rec != null && (!ReferenceEquals(rec, _recStatsFor) || now - _recStatsTs > _freq))
            {
                recMs = new double[rec.Frames.Count];
                for (int i = 0; i < recMs.Length; i++) recMs[i] = rec.Frames[i].Ms;
                _recStatsFor = rec;
                _recStatsTs = now;
            }
        }

        if (recMs != null)
        {
            var sorted = recMs;
            Array.Sort(sorted);
            double total = 0;
            foreach (double v in sorted) total += v;
            _recLow1 = FrameStatistics.TimeWeightedLow(sorted, total, 0.01);
            _recLow01 = FrameStatistics.TimeWeightedLow(sorted, total, 0.001);
            _recAvg = total > 0 ? sorted.Length * 1000.0 / total : 0;
        }

        var live = new LiveFrames { Pid = st.Pid, Source = st.Source, Check = check };
        if (frames.Count < 2) return live;

        long lastTs = frames[^1].Ts;
        double sum1 = 0;
        int n1 = 0;
        for (int i = frames.Count - 1; i >= 0 && frames[i].Ts >= lastTs - _freq; i--)
        {
            sum1 += frames[i].Ms;
            n1++;
        }
        live.HasData = n1 > 0 && sum1 > 0;
        live.Fps = live.HasData ? n1 * 1000.0 / sum1 : 0;
        live.FrametimeMs = live.HasData ? frames[^1].Ms : 0;

        if (rec != null)
        {
            live.Low1Fps = _recLow1;
            live.Low01Fps = _recLow01;
            live.AvgFps = _recAvg;
            live.LowsFromRecording = true;
        }
        else
        {
            var ms = new double[frames.Count];
            for (int i = 0; i < frames.Count; i++) ms[i] = frames[i].Ms;
            Array.Sort(ms);
            double total = 0;
            foreach (double v in ms) total += v;
            live.Low1Fps = FrameStatistics.TimeWeightedLow(ms, total, 0.01);
            live.Low01Fps = FrameStatistics.TimeWeightedLow(ms, total, 0.001);
            live.AvgFps = total > 0 ? ms.Length * 1000.0 / total : 0;
        }
        return live;
    }

    public long StartRecording()
    {
        lock (_lock)
        {
            _rec = new RecordingBuffer { Pid = _targetPid, StartTs = Stopwatch.GetTimestamp() };
            return _rec.StartTs;
        }
    }

    /// <summary>Endzeitpunkt setzen. Bilder bis dahin werden noch angenommen (ETW liefert leicht verzögert).</summary>
    public void EndRecording()
    {
        lock (_lock)
        {
            if (_rec != null && _rec.EndTs == 0) _rec.EndTs = Stopwatch.GetTimestamp();
        }
    }

    public RecordingBuffer? TakeRecording()
    {
        lock (_lock)
        {
            var r = _rec;
            _rec = null;
            return r;
        }
    }

    public bool IsRecording
    {
        get { lock (_lock) return _rec != null; }
    }

    /// <summary>Für den Selbsttest: alle aktiven Datenströme.</summary>
    public List<(int Pid, FrameSource Source, ulong Ctx, int FramesLastSecond, double AgeMs)> Snapshot()
    {
        var list = new List<(int, FrameSource, ulong, int, double)>();
        lock (_lock)
        {
            long now = Stopwatch.GetTimestamp();
            foreach (var st in _streams.Values)
                list.Add((st.Pid, st.Source, st.Ctx, st.Ring.CountSince(now - _freq), (now - st.LastTs) * 1000.0 / _freq));
        }
        return list;
    }
}
