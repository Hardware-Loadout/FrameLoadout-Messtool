using System;
using System.Runtime.InteropServices;
using System.Threading;
using static FrameLoadout.Lang;

namespace FrameLoadout.Frames;

/// <summary>
/// Eigene Echtzeit-Sitzung der Windows-Ereignisaufzeichnung (ETW).
/// Windows meldet darüber jedes "Present" (= ein fertiges Bild) aller Programme.
/// Es wird nichts in Spiele eingeschleust – wir hören nur zu, was Windows ohnehin protokolliert.
/// Benötigt Administratorrechte ODER Mitgliedschaft in der Gruppe "Leistungsprotokollbenutzer".
/// </summary>
internal sealed unsafe class EtwSession : IDisposable
{
    public readonly record struct Provider(string Name, Guid Id, ulong Keywords, ushort[] EventIds);

    private const ulong InvalidHandle = ulong.MaxValue;

    // Konstanten aus evntrace.h / evntcons.h
    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint EVENT_TRACE_USE_MS_FLUSH_TIMER = 0x00000010;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_RAW_TIMESTAMP = 0x00001000;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint EVENT_FILTER_TYPE_EVENT_ID = 0x80000200;
    private const uint ERROR_ACCESS_DENIED = 5;
    private const uint ERROR_INVALID_PARAMETER = 87;
    private const uint ERROR_ALREADY_EXISTS = 183;
    private const byte TRACE_LEVEL_INFORMATION = 4;

    // Größen/Offsets der Windows-Strukturen (64 Bit)
    private const int PropsStructSize = 120;               // EVENT_TRACE_PROPERTIES
    private const int PropsTotalSize = PropsStructSize + 2048; // + Platz für den Sitzungsnamen
    private const int LogfileSize = 448;                   // EVENT_TRACE_LOGFILEW

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(IntPtr eventRecord);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ControlTraceW(ulong sessionHandle, string? sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern uint EnableTraceEx2(ulong sessionHandle, in Guid providerId, uint controlCode, byte level,
        ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern ulong OpenTraceW(IntPtr logfile);

    [DllImport("advapi32.dll")]
    private static extern uint ProcessTrace(ulong* handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern uint CloseTrace(ulong traceHandle);

    private readonly string _sessionName;
    private readonly Action<IntPtr> _onEvent;
    private EventRecordCallback? _callback;
    private ulong _session;
    private ulong _trace = InvalidHandle;
    private IntPtr _props;
    private IntPtr _logfile;
    private IntPtr _namePtr;
    private Thread? _thread;

    private Func<string>? _error;
    /// <summary>Fehlertext in der eingestellten Sprache, null = kein Fehler.</summary>
    public string? Error => _error?.Invoke();

    internal static string PermissionText => T(
        "Keine Berechtigung für die FPS-Messung. Windows erlaubt sie nur Administratoren und der Gruppe „Leistungsprotokollbenutzer“. Unten auf „Berechtigung einrichten“ klicken – oder Frame Loadout per Rechtsklick „Als Administrator ausführen“.",
        "No permission to measure FPS. Windows allows it only for administrators and the group “Performance Log Users”. Click “Set up permission” below, or right-click Frame Loadout and choose “Run as administrator”.");

    /// <summary>true = Windows hat die Aufzeichnung verweigert (Benutzer nicht in „Leistungsprotokollbenutzer“, kein Administrator).</summary>
    public bool AccessDenied { get; private set; }
    public bool IsRunning => _thread is { IsAlive: true };
    public bool MillisecondFlush { get; private set; }
    /// <summary>Wie oft Windows die Ereignisse weiterreicht (ms). 1000 = Rückfall auf 1 Sekunde.</summary>
    public int FlushMs { get; private set; } = 1000;

    public EtwSession(string sessionName, Action<IntPtr> onEvent)
    {
        _sessionName = sessionName;
        _onEvent = onEvent;
    }

    public bool Start(Provider[] providers)
    {
        StopByName(_sessionName); // Reste einer abgestürzten Sitzung entfernen

        // Windows soll die Bild-Ereignisse alle 20 ms weiterreichen (kurze Verzögerung im Overlay).
        // Nimmt Windows das nicht an, wird es mit 100 ms versucht.
        uint rc = 0;
        foreach (uint flushMs in new uint[] { 20, 100 })
        {
            if (_props != IntPtr.Zero) Marshal.FreeHGlobal(_props);
            _props = NewProperties(EVENT_TRACE_REAL_TIME_MODE | EVENT_TRACE_USE_MS_FLUSH_TIMER, flushMs);
            rc = StartTraceW(out _session, _sessionName, _props);
            if (rc == ERROR_ALREADY_EXISTS)
            {
                StopByName(_sessionName);
                rc = StartTraceW(out _session, _sessionName, _props);
            }
            MillisecondFlush = rc == 0;
            if (rc == 0) FlushMs = (int)flushMs;
            if (rc != ERROR_INVALID_PARAMETER) break;
        }
        if (rc == ERROR_INVALID_PARAMETER)
        {
            Log.Info("ETW: Millisekunden-Puffer nicht unterstützt, nutze 1 Sekunde.");
            Marshal.FreeHGlobal(_props);
            _props = NewProperties(EVENT_TRACE_REAL_TIME_MODE, 1);
            rc = StartTraceW(out _session, _sessionName, _props);
        }
        if (rc != 0)
        {
            AccessDenied = rc == ERROR_ACCESS_DENIED;
            _error = AccessDenied
                ? () => PermissionText
                : () => T($"Die Windows-Ereignisaufzeichnung konnte nicht gestartet werden (Code {rc}).", $"Windows event tracing could not be started (code {rc}).");
            Log.Error("ETW StartTrace: " + rc);
            _session = 0;
            return false;
        }

        int enabled = 0;
        foreach (var p in providers)
        {
            uint e = EnableProvider(p);
            if (e == 0) enabled++;
            else Log.Error($"ETW: Quelle {p.Name} nicht aktiviert (Code {e})");
        }
        if (enabled == 0)
        {
            _error = () => T("Keine Bild-Quelle konnte aktiviert werden.", "No frame source could be enabled.");
            Dispose();
            return false;
        }

        _callback = OnEventRecord;
        _logfile = Marshal.AllocHGlobal(LogfileSize);
        new Span<byte>((void*)_logfile, LogfileSize).Clear();
        _namePtr = Marshal.StringToHGlobalUni(_sessionName);
        Marshal.WriteIntPtr(_logfile, 8, _namePtr);                // LoggerName
        Marshal.WriteInt32(_logfile, 28, unchecked((int)(PROCESS_TRACE_MODE_REAL_TIME |
                                                         PROCESS_TRACE_MODE_EVENT_RECORD |
                                                         PROCESS_TRACE_MODE_RAW_TIMESTAMP)));
        Marshal.WriteIntPtr(_logfile, 424, Marshal.GetFunctionPointerForDelegate(_callback)); // EventRecordCallback

        _trace = OpenTraceW(_logfile);
        if (_trace == InvalidHandle)
        {
            int err = Marshal.GetLastWin32Error();
            _error = () => T($"Die Ereignisaufzeichnung konnte nicht geöffnet werden (Code {err}).", $"Event tracing could not be opened (code {err}).");
            Log.Error("ETW OpenTrace: " + err);
            Dispose();
            return false;
        }

        _thread = new Thread(() =>
        {
            ulong h = _trace;
            uint r = ProcessTrace(&h, 1, IntPtr.Zero, IntPtr.Zero);
            Log.Info("ETW: Verarbeitung beendet (Code " + r + ")");
        })
        {
            IsBackground = true,
            Name = "ETW-Frames",
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.Start();
        Log.Info($"ETW: Sitzung '{_sessionName}' läuft ({enabled} Quellen, Weitergabe alle {FlushMs} ms).");
        return true;
    }

    private void OnEventRecord(IntPtr record)
    {
        try
        {
            _onEvent(record);
        }
        catch (Exception ex)
        {
            Log.Error("ETW-Ereignis", ex);
        }
    }

    private uint EnableProvider(Provider p)
    {
        // Nur die gewünschten Ereignis-Nummern durchlassen (spart Rechenzeit).
        int filterSize = 4 + 2 * p.EventIds.Length;
        IntPtr filter = Marshal.AllocHGlobal(filterSize);
        IntPtr desc = Marshal.AllocHGlobal(16);
        IntPtr parms = Marshal.AllocHGlobal(48);
        try
        {
            Marshal.WriteByte(filter, 0, 1);  // FilterIn = TRUE
            Marshal.WriteByte(filter, 1, 0);
            Marshal.WriteInt16(filter, 2, (short)p.EventIds.Length);
            for (int i = 0; i < p.EventIds.Length; i++)
                Marshal.WriteInt16(filter, 4 + 2 * i, (short)p.EventIds[i]);

            Marshal.WriteInt64(desc, 0, filter.ToInt64());
            Marshal.WriteInt32(desc, 8, filterSize);
            Marshal.WriteInt32(desc, 12, unchecked((int)EVENT_FILTER_TYPE_EVENT_ID));

            new Span<byte>((void*)parms, 48).Clear();
            Marshal.WriteInt32(parms, 0, 2);          // ENABLE_TRACE_PARAMETERS_VERSION_2
            Marshal.WriteIntPtr(parms, 32, desc);     // EnableFilterDesc
            Marshal.WriteInt32(parms, 40, 1);         // FilterDescCount

            uint rc = EnableTraceEx2(_session, p.Id, EVENT_CONTROL_CODE_ENABLE_PROVIDER, TRACE_LEVEL_INFORMATION,
                p.Keywords, 0, 0, parms);
            if (rc != 0)
            {
                Log.Info($"ETW: Filter für {p.Name} nicht möglich (Code {rc}), aktiviere ohne Filter.");
                rc = EnableTraceEx2(_session, p.Id, EVENT_CONTROL_CODE_ENABLE_PROVIDER, TRACE_LEVEL_INFORMATION,
                    p.Keywords, 0, 0, IntPtr.Zero);
            }
            return rc;
        }
        finally
        {
            Marshal.FreeHGlobal(filter);
            Marshal.FreeHGlobal(desc);
            Marshal.FreeHGlobal(parms);
        }
    }

    private static IntPtr NewProperties(uint logFileMode, uint flushTimer)
    {
        IntPtr p = Marshal.AllocHGlobal(PropsTotalSize);
        new Span<byte>((void*)p, PropsTotalSize).Clear();
        Marshal.WriteInt32(p, 0, PropsTotalSize);                 // Wnode.BufferSize
        Marshal.WriteInt32(p, 40, 1);                             // Wnode.ClientContext = QueryPerformanceCounter
        Marshal.WriteInt32(p, 44, unchecked((int)WNODE_FLAG_TRACED_GUID)); // Wnode.Flags
        Marshal.WriteInt32(p, 48, 64);                            // BufferSize (KB)
        Marshal.WriteInt32(p, 52, 16);                            // MinimumBuffers
        Marshal.WriteInt32(p, 56, 128);                           // MaximumBuffers
        Marshal.WriteInt32(p, 64, unchecked((int)logFileMode));   // LogFileMode
        Marshal.WriteInt32(p, 68, unchecked((int)flushTimer));    // FlushTimer
        Marshal.WriteInt32(p, 116, PropsStructSize);              // LoggerNameOffset
        return p;
    }

    private static void StopByName(string name)
    {
        IntPtr p = NewProperties(0, 0);
        try
        {
            _ = ControlTraceW(0, name, p, EVENT_TRACE_CONTROL_STOP);
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
    }

    public void Dispose()
    {
        if (_session != 0)
        {
            _ = ControlTraceW(_session, null, _props, EVENT_TRACE_CONTROL_STOP);
            _session = 0;
        }
        if (_trace != InvalidHandle)
        {
            _ = CloseTrace(_trace);
            _trace = InvalidHandle;
        }
        _thread?.Join(3000);
        _thread = null;
        if (_props != IntPtr.Zero) { Marshal.FreeHGlobal(_props); _props = IntPtr.Zero; }
        if (_logfile != IntPtr.Zero) { Marshal.FreeHGlobal(_logfile); _logfile = IntPtr.Zero; }
        if (_namePtr != IntPtr.Zero) { Marshal.FreeHGlobal(_namePtr); _namePtr = IntPtr.Zero; }
    }
}
