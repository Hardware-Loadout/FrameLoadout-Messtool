using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Interop;
using FrameLoadout.Native;
using static FrameLoadout.Lang;

namespace FrameLoadout;

/// <summary>Eine Tastenkombination, gespeichert als Text, z. B. "Divide" oder "Ctrl+Shift+F9".</summary>
internal readonly record struct HotkeyDef(Key Key, ModifierKeys Modifiers)
{
    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    public uint Win32Modifiers =>
        (Modifiers.HasFlag(ModifierKeys.Alt) ? 1u : 0) |
        (Modifiers.HasFlag(ModifierKeys.Control) ? 2u : 0) |
        (Modifiers.HasFlag(ModifierKeys.Shift) ? 4u : 0) |
        (Modifiers.HasFlag(ModifierKeys.Windows) ? 8u : 0);

    public static HotkeyDef? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var mods = ModifierKeys.None;
        Key? key = null;
        foreach (string raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "strg": mods |= ModifierKeys.Control; break;
                case "alt": mods |= ModifierKeys.Alt; break;
                case "shift": case "umschalt": mods |= ModifierKeys.Shift; break;
                case "win": mods |= ModifierKeys.Windows; break;
                default:
                    if (Enum.TryParse(raw, true, out Key k)) key = k;
                    break;
            }
        }
        return key is { } kk && kk != Key.None ? new HotkeyDef(kk, mods) : null;
    }

    /// <summary>Text für einstellungen.json.</summary>
    public string ToStorage()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>Text für die Anzeige, z. B. "Num /".</summary>
    public string Display()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add(T("Strg", "Ctrl"));
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add(T("Umschalt", "Shift"));
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(KeyName(Key));
        return string.Join(" + ", parts);
    }

    private static string KeyName(Key k) => k switch
    {
        Key.Divide => "Num /",
        Key.Multiply => "Num *",
        Key.Subtract => "Num -",
        Key.Add => "Num +",
        Key.Decimal => T("Num ,", "Num ."),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (k - Key.NumPad0),
        >= Key.D0 and <= Key.D9 => (k - Key.D0).ToString(CultureInfo.InvariantCulture),
        Key.Scroll => T("Rollen", "Scroll Lock"),
        Key.Pause => "Pause",
        Key.Insert => T("Einfg", "Insert"),
        Key.Home => T("Pos1", "Home"),
        Key.End => T("Ende", "End"),
        Key.PageUp => T("Bild auf", "Page Up"),
        Key.PageDown => T("Bild ab", "Page Down"),
        _ => k.ToString(),
    };

    public static string DisplayOf(string? stored) => Parse(stored)?.Display() ?? T("keine", "none");
}

/// <summary>
/// Globale Tasten auf zwei Wegen, beide nur Windows-Funktionen (nichts wird ins Spiel eingeschleust):
/// 1. RegisterHotKey – der normale Weg.
/// 2. Tastenabfrage alle 15 ms (GetAsyncKeyState) – für Spiele, die Windows-Tastenkürzel abschalten
///    (z. B. Resident Evil mit Raw Input „ohne Hotkeys“). So macht es auch Afterburner.
/// Kommen beide Wege für denselben Tastendruck, zählt nur der erste (<see cref="Debounce"/>).
/// </summary>
internal sealed class HotkeyManager : IDisposable
{
    public const int IdOverlay = 1;
    public const int IdMeasure = 2;
    private static readonly int[] Ids = { IdOverlay, IdMeasure };

    /// <summary>Innerhalb dieser Zeit zählt ein zweites Auslösen derselben Taste nicht (doppelte Meldung).</summary>
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(400);

    private const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkLWin = 0x5B, VkRWin = 0x5C;

    private readonly HwndSource _source;
    private readonly System.Windows.Threading.Dispatcher _dispatcher;
    private readonly HotkeyDef?[] _defs = new HotkeyDef?[Ids.Length + 1];
    private readonly bool[] _wasDown = new bool[Ids.Length + 1];
    private readonly long[] _lastFire = new long[Ids.Length + 1];
    private readonly System.Threading.Thread _poller;
    private volatile bool _stop;
    private bool _pollLogged;

    public event Action<int>? Pressed;

    public HotkeyManager()
    {
        var p = new HwndSourceParameters("FrameLoadoutHotkeys")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE: unsichtbares Nachrichtenfenster
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        _poller = new System.Threading.Thread(PollLoop) { IsBackground = true, Name = "Tastenabfrage" };
        _poller.Start();
    }

    public bool Register(int id, HotkeyDef? def)
    {
        Win32.UnregisterHotKey(_source.Handle, id);
        lock (_defs)
        {
            _defs[id] = def;
            _wasDown[id] = true; // erst nach dem Loslassen auslösen (die Taste kann beim Speichern noch gedrückt sein)
        }
        if (def is not { } d) return true;
        return Win32.RegisterHotKey(_source.Handle, id, d.Win32Modifiers | Win32.MOD_NOREPEAT, d.VirtualKey);
    }

    public void UnregisterAll()
    {
        lock (_defs) Array.Clear(_defs);
        foreach (int id in Ids) Win32.UnregisterHotKey(_source.Handle, id);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY)
        {
            Fire(wParam.ToInt32(), false);
            handled = true;
        }
        return IntPtr.Zero;
    }

    /// <summary>Auslösen (im UI-Thread). Doppelte Meldungen desselben Tastendrucks werden verworfen.</summary>
    private void Fire(int id, bool fromPolling)
    {
        if (id <= 0 || id >= _lastFire.Length) return;
        long now = Environment.TickCount64;
        if (!ShouldFire(_lastFire[id], now)) return;
        _lastFire[id] = now;
        if (fromPolling && !_pollLogged)
        {
            _pollLogged = true;
            Log.Info("Tasten: über die Tastenabfrage erkannt (das Programm im Vordergrund blockiert Windows-Tastenkürzel).");
        }
        Pressed?.Invoke(id);
    }

    /// <summary>Darf die Taste wieder auslösen? Erst wenn seit dem letzten Mal die Sperrzeit vorbei ist.</summary>
    internal static bool ShouldFire(long lastFireMs, long nowMs) =>
        lastFireMs == 0 || nowMs - lastFireMs >= (long)Debounce.TotalMilliseconds;

    private void PollLoop()
    {
        while (!_stop)
        {
            System.Threading.Thread.Sleep(15);
            foreach (int id in Ids)
            {
                HotkeyDef? def;
                lock (_defs) def = _defs[id];
                if (def is not { } d) continue;
                bool down = IsDown((int)d.VirtualKey) && ModifiersMatch(d.Win32Modifiers, IsDown);
                bool pressed;
                lock (_defs)
                {
                    pressed = down && !_wasDown[id];
                    _wasDown[id] = down;
                }
                if (pressed) _dispatcher.BeginInvoke(() => Fire(id, true));
            }
        }
    }

    private static bool IsDown(int vk) => (Win32.GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>
    /// Sind genau die verlangten Zusatztasten gedrückt (Alt=1, Strg=2, Umschalt=4, Win=8)?
    /// Ohne Zusatztasten darf keine gedrückt sein, damit z. B. Strg+Num / nicht auch auslöst.
    /// </summary>
    internal static bool ModifiersMatch(uint wanted, Func<int, bool> isDown) =>
        isDown(VkMenu) == ((wanted & 1) != 0) &&
        isDown(VkControl) == ((wanted & 2) != 0) &&
        isDown(VkShift) == ((wanted & 4) != 0) &&
        (isDown(VkLWin) || isDown(VkRWin)) == ((wanted & 8) != 0);

    public void Dispose()
    {
        _stop = true;
        UnregisterAll();
        _source.Dispose();
    }
}
