using System;

namespace FrameLoadout.Frames;

/// <summary>
/// Verbindet die Windows-Ereignisaufzeichnung mit dem PresentTracker.
/// Quellen (alle in Windows eingebaut):
///  - Microsoft-Windows-DXGI    Event 42/55 = Present_Start (DirectX 10/11/12), ohne Prüf-Presents (DXGI_PRESENT_TEST)
///  - Microsoft-Windows-D3D9    Event 1     = Present_Start (DirectX 9)
///  - Microsoft-Windows-DxgKrnl Event 184/215/171 = Present im Grafiktreiber-Kern (Ersatz für Vulkan/OpenGL)
/// </summary>
internal sealed unsafe class FrameCapture : IDisposable
{
    public static readonly Guid DxgiProvider = new("ca11c036-0102-4a2d-a6ad-f03cfed5d3c9");
    public static readonly Guid D3D9Provider = new("783aca0a-790e-4d7f-8451-aa850511c6b9");
    public static readonly Guid DxgKrnlProvider = new("802ec45a-1e99-4b83-9920-87c98277ba9d");

    /// <summary>DXGI_PRESENT_TEST: das Programm fragt nur, ob sein Fenster noch sichtbar ist – es kommt kein Bild.</summary>
    public const uint DxgiPresentTest = 0x1;

    /// <summary>
    /// Bringt ein DXGI-Present ein Bild auf den Bildschirm? Nein bei DXGI_PRESENT_TEST.
    /// Assassin's Creed Shadows schickt pro Bild ein echtes Present und ein Prüf-Present (mit FSR, auf der
    /// RX 9070 XT am 04.12.2026 mit --bilddiagnose gesehen: je 60 pro Sekunde). Gezählt wurden bis 0.8.2 beide,
    /// also doppelt so viele Bilder wie der Spiel-Benchmark und Afterburner zeigen. Laut Microsoft bringt ein
    /// Present mit DXGI_PRESENT_TEST kein Bild; im Treiberkern kamen nur die echten Presents an (60/s).
    /// </summary>
    internal static bool BringsFrame(uint dxgiFlags) => (dxgiFlags & DxgiPresentTest) == 0;

    private readonly PresentTracker _tracker;
    private readonly EtwSession _session;

    public FrameCapture(PresentTracker tracker, string sessionName = "FrameLoadout-Frames")
    {
        _tracker = tracker;
        _session = new EtwSession(sessionName, OnEvent);
    }

    public string? Error => _session.Error;
    public bool IsRunning => _session.IsRunning;
    /// <summary>true = FPS-Messung läuft nicht, weil die Berechtigung fehlt (Knopf „Berechtigung einrichten“).</summary>
    public bool NeedsPermission => !_session.IsRunning && _session.AccessDenied;
    public bool MillisecondFlush => _session.MillisecondFlush;

    public bool Start() => _session.Start(new[]
    {
        new EtwSession.Provider("DXGI", DxgiProvider, 0x2, new ushort[] { 42, 55 }),
        new EtwSession.Provider("D3D9", D3D9Provider, 0x2, new ushort[] { 1 }),
        new EtwSession.Provider("DxgKrnl", DxgKrnlProvider, 0x1 | 0x8000000, new ushort[] { 184, 171, 215 }),
    });

    /// <summary>Eine Meldung von Windows auswerten (für Tests auch direkt aufrufbar).</summary>
    internal void OnEvent(IntPtr record)
    {
        // EVENT_RECORD / EVENT_HEADER (64 Bit):
        //  +4 Flags, +12 ProcessId, +16 TimeStamp, +24 ProviderId, +40 EventDescriptor.Id,
        //  +86 UserDataLength, +96 UserData
        byte* r = (byte*)record;
        ushort headerFlags = *(ushort*)(r + 4);
        ushort id = *(ushort*)(r + 40);
        int pid = (int)*(uint*)(r + 12);
        long ts = *(long*)(r + 16);
        Guid provider = *(Guid*)(r + 24);
        ushort len = *(ushort*)(r + 86);
        byte* data = *(byte**)(r + 96);

        FrameSource src;
        ulong ctx = 0;
        if (provider == DxgiProvider)
        {
            if (id != 42 && id != 55) return;
            src = FrameSource.Dxgi;
            var p = data == null ? default : PresentEventData.Read(new ReadOnlySpan<byte>(data, len), headerFlags);
            if (p.Flags is { } flags && !BringsFrame(flags)) return;
            ctx = p.SwapChain;
        }
        else if (provider == D3D9Provider)
        {
            if (id != 1) return;
            src = FrameSource.D3D9;
            if (data != null) ctx = PresentEventData.Read(new ReadOnlySpan<byte>(data, len), headerFlags).SwapChain;
        }
        else if (provider == DxgKrnlProvider)
        {
            switch (id)
            {
                case 184: src = FrameSource.KernelPresent; break;
                case 215: src = FrameSource.KernelHistoryDetailed; break;
                case 171: src = FrameSource.KernelHistory; break;
                default: return;
            }
        }
        else
        {
            return;
        }

        _tracker.OnPresent(pid, ts, src, ctx);
    }

    public void Dispose() => _session.Dispose();
}
