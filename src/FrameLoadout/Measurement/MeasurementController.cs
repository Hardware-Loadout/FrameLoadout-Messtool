using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FrameLoadout.Frames;
using FrameLoadout.Native;
using FrameLoadout.Sensors;

namespace FrameLoadout.Measurement;

/// <summary>Startet und stoppt Messungen. Gerechnet wird in MeasurementSummary, geschrieben in ResultFiles.</summary>
internal sealed class MeasurementController
{
    private readonly PresentTracker _tracker;
    private readonly SensorHub _sensors;
    private readonly List<SensorSample> _trace = new();
    private DateTime _start;
    private long _startClock; // Stoppuhr-Stand beim Start (für die Laufzeit-Anzeige, unabhängig von der Windows-Uhrzeit)

    public bool IsRunning { get; private set; }
    public bool IsStopping { get; private set; }
    public DateTime StartedAt => _start;
    public TimeSpan Elapsed => IsRunning ? Stopwatch.GetElapsedTime(_startClock) : TimeSpan.Zero;

    public MeasurementController(PresentTracker tracker, SensorHub sensors)
    {
        _tracker = tracker;
        _sensors = sensors;
    }

    public void Start()
    {
        if (IsRunning || IsStopping) return;
        lock (_trace) _trace.Clear();
        _sensors.Sampled += OnSample;
        _start = DateTime.Now;
        _startClock = Stopwatch.GetTimestamp();
        _early = null;
        _earlyPid = 0;
        _tracker.StartRecording();
        IsRunning = true;
        Log.Info("Messung gestartet");
    }

    private int _earlyPid;
    private Task<GameIdentity>? _early;

    /// <summary>Name, Produktname und Fenstertitel eines Spiels (alles, was gerade lesbar ist).</summary>
    internal readonly record struct GameIdentity(string? Name, string? Product, string? Title);

    private static GameIdentity ReadIdentity(int pid)
    {
        var (product, title) = GameHints.Read(pid);
        return new GameIdentity(Win32.GetProcessImageName(pid), product, title);
    }

    /// <summary>
    /// Während der Messung einmal merken, welches Spiel gemessen wird. Wird das Spiel vor dem Stoppen beendet,
    /// wäre der Name sonst nicht mehr lesbar.
    /// </summary>
    public void NoteProcess(int pid)
    {
        if (!IsRunning || pid <= 0 || _earlyPid == pid) return;
        _earlyPid = pid;
        _early = Task.Run(() => ReadIdentity(pid));
    }

    /// <summary>
    /// Aktuelle Angaben nehmen, solange dasselbe Spiel noch läuft; fehlt etwas oder ist das Spiel beendet
    /// (oder die Prozessnummer schon neu vergeben), gilt das, was während der Messung gemerkt wurde.
    /// </summary>
    internal static GameIdentity ChooseIdentity(GameIdentity now, GameIdentity early)
    {
        if (now.Name == null || (early.Name != null && !string.Equals(now.Name, early.Name, StringComparison.OrdinalIgnoreCase)))
            return early;
        return new GameIdentity(now.Name, now.Product ?? early.Product, now.Title ?? early.Title);
    }

    private void OnSample(SensorSample s)
    {
        lock (_trace) _trace.Add(s);
    }

    /// <summary>Kürzere Lücken am Anfang und Ende einer Messung sind normal und ändern nichts.</summary>
    private const double MinIdleSeconds = 1;

    /// <summary>
    /// Sensorwerte der Messung übernehmen. Wurde vor dem Spiel gestartet oder erst nach dem Spiel gestoppt, zählt die
    /// Zeit ohne Bilder nicht mit: Sonst wären Watt und Takt vom Desktop dabei, und FPS pro Watt sähe zu gut aus.
    /// </summary>
    internal static void TakeSensors(MeasurementResult r, RecordingBuffer rec, List<SensorSample> trace)
    {
        long from = rec.StartTs, to = rec.EndTs;
        if (rec.Frames.Count > 0)
        {
            long minIdle = (long)(MinIdleSeconds * Stopwatch.Frequency);
            var first = rec.Frames[0];
            long gameStart = first.Ts - (long)(first.Ms * Stopwatch.Frequency / 1000);
            long gameEnd = rec.Frames[^1].Ts;
            if (gameStart - from >= minIdle) from = gameStart;
            if (to - gameEnd >= minIdle) to = gameEnd;
        }
        r.IdleSeconds = (from - rec.StartTs + rec.EndTs - to) / (double)Stopwatch.Frequency;
        r.Sensors = trace.Where(x => x.Ts >= from && x.Ts <= to).ToList();
    }

    /// <summary>Stoppt die Messung. Wartet kurz, weil Windows die letzten Bilder leicht verzögert meldet.</summary>
    public async Task<MeasurementResult?> StopAsync(HardwareInfo hw, AppSettings settings)
    {
        if (!IsRunning) return null;
        IsRunning = false;
        IsStopping = true;
        try
        {
            _tracker.EndRecording();
            await Task.Delay(700);
            _sensors.Sampled -= OnSample;
            var rec = _tracker.TakeRecording();
            if (rec == null) return null;

            GameIdentity game = default;
            if (rec.Pid != 0)
            {
                var early = _early != null && _earlyPid == rec.Pid ? await _early : default;
                game = ChooseIdentity(ReadIdentity(rec.Pid), early);
            }

            var r = new MeasurementResult
            {
                Start = _start,
                StartTs = rec.StartTs,
                EndTs = rec.EndTs,
                DurationS = (rec.EndTs - rec.StartTs) / (double)Stopwatch.Frequency,
                Pid = rec.Pid,
                ProcessName = rec.Pid != 0 ? game.Name ?? $"PID {rec.Pid}" : "",
                ProductName = game.Product,
                WindowTitle = game.Title,
                Source = rec.Source,
                Frames = rec.Frames,
            };
            r.Check = CountCheck.Evaluate(rec.Source, rec.Frames.Count, rec.CountBySource);
            Log.Info($"Gegenprobe Grafiktreiber: {CountCheck.Describe(r.Check)} | Meldungen je Quelle {string.Join("/", rec.CountBySource)}");
            lock (_trace) TakeSensors(r, rec, _trace);

            r.File = MeasurementSummary.Build(r, hw, settings);
            ResultFiles.Write(r, settings);
            Log.Info($"Messung gespeichert: {Path.GetFileName(r.JsonPath)} ({r.Frames.Count} Bilder)");
            return r;
        }
        finally
        {
            IsStopping = false;
        }
    }
}
