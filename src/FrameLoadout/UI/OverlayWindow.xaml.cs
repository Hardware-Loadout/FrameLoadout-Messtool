using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameLoadout.Frames;
using FrameLoadout.Native;
using FrameLoadout.Sensors;
using Forms = System.Windows.Forms;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

/// <summary>Lage und Aussehen des Overlays, wie der Nutzer es eingestellt hat.</summary>
/// <param name="Position">ObenLinks … UntenRechts, Mitte oder Frei.</param>
/// <param name="FreeX">Nur bei Frei: Anteil des freien Platzes (0 = ganz links, 1 = ganz rechts).</param>
/// <param name="FreeY">Nur bei Frei: Anteil des freien Platzes (0 = ganz oben, 1 = ganz unten).</param>
/// <param name="Screen">"" = Hauptbildschirm, sonst der Windows-Name.</param>
/// <param name="Scale">Größe (1 = normal).</param>
/// <param name="Opacity">Deckkraft des Hintergrunds in Prozent.</param>
internal readonly record struct OverlayLook(string Position, double FreeX, double FreeY, string Screen, double Scale, int Opacity);

/// <summary>
/// Das Overlay: ein eigenes, durchsichtiges Fenster über allem, durchklickbar,
/// ohne Taskleisten-Eintrag. Es wird nichts ins Spiel eingeschleust.
/// </summary>
public partial class OverlayWindow : Window
{
    private static CultureInfo Fmt => Lang.Culture; // Komma oder Punkt, je nach Sprache
    private static string NV => T("n. v.", "n/a");
    private string _corner = "ObenLinks";
    private double _freeX = 0.5, _freeY = 0.5;   // Lage bei "Frei" als Anteil des freien Platzes
    private int _bgPercent = -1;                 // Deckkraft des Hintergrunds in Prozent (-1 = noch nicht gesetzt)
    private bool _moveMode, _dragging;
    private Action<OverlayLook>? _moved;
    private Win32.POINT _dragStartCursor;
    private WindowRect.Rect _dragStartRect;      // Lage des Overlays beim Anfassen (Bildpunkte)
    private string _screenName = "";             // "" = Hauptbildschirm, sonst Windows-Name des Bildschirms
    private static readonly Brush BorderNormal = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
    private static readonly Brush BorderMove = Frozen(Color.FromRgb(0xD8, 0x8A, 0x35)); // Orange: Overlay ist anfassbar
    private IntPtr _hwnd;
    private GraphLayer? _layer;
    private double _graphTopMs = 50;
    private Color _accent = Color.FromRgb(0x36, 0xC2, 0xFF);

    private static readonly Brush UnitBrush = Frozen(0x8B, 0x94, 0x9E);
    private static readonly Brush WarnBrush = Frozen(0xFF, 0xB4, 0x54);
    private static readonly Brush HotBrush = Frozen(0xFF, 0x5A, 0x5A);
    private bool _vramWarn;

    public OverlayWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => PlaceInCorner();
        _lockTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _lockTimer.Tick += (_, _) => WatchLockButton();
        _saveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => ReportNow();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _lockTimer.Start();
            else
            {
                _lockTimer.Stop();
                EndMove(); // ausgeblendet: beim nächsten Einblenden wieder gesperrt
            }
        };
    }

    private static Brush Frozen(byte r, byte g, byte b) => Frozen(Color.FromRgb(r, g, b));

    private static Brush Frozen(Color c)
    {
        var br = new SolidColorBrush(c);
        br.Freeze();
        return br;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        long ex = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE).ToInt64();
        ex |= Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_LAYERED | Win32.WS_EX_TOPMOST;
        Win32.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));

        // Das Fenster ist echt durchsichtig (AllowsTransparency): Der Hintergrund kann durchscheinen,
        // Zahlen bleiben voll deckend. Runde Ecken und Rand zeichnet "Root" selbst.
        // Text ändert sich nur 5-mal pro Sekunde; die schnelle Frametime-Linie zeichnet GraphLayer getrennt.
    }

    internal void ApplySettings(AppSettings s)
    {
        _graphTopMs = s.OverlayGraphSkalaMs;
        Graph.TopMs = _graphTopMs;
        Graph.LanguageChanged();
        LockBtn.ToolTip = LockTip(_moveMode);
        _layer?.SetScale(_graphTopMs);
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(s.OverlayAkzentfarbe);
            // Eine gemeinsame Farbe für Kartenname, Logo-Kurve, Balken und Leuchtstreifen
            Root.Resources["Akzent"] = Frozen(c.R, c.G, c.B);
            StreifenAkzent.Color = c;
            StreifenEnde.Color = Color.FromArgb(0, c.R, c.G, c.B);
            Graph.SetAccent(c);
            _accent = c;
            _layer?.SetAccent(c);
        }
        catch
        {
            // ungültige Farbe -> Standard bleibt
        }
        ApplyLook(s.OverlayEcke, s.OverlayFreiX, s.OverlayFreiY, s.OverlayGroesse, s.OverlayDeckkraft, s.OverlayBildschirm);
    }

    /// <summary>Lage, Größe und Deckkraft setzen. Auch für die Sofort-Vorschau aus dem Einstellungsfenster.</summary>
    /// <param name="position">ObenLinks … UntenRechts, Mitte oder Frei.</param>
    /// <param name="freeX">Nur bei Frei: 0 = ganz links, 1 = ganz rechts.</param>
    /// <param name="freeY">Nur bei Frei: 0 = ganz oben, 1 = ganz unten.</param>
    /// <param name="scale">Größe (1 = normal).</param>
    /// <param name="opacityPercent">Deckkraft des Hintergrunds in Prozent (100 = voll deckend, 0 = nur Zahlen und Kacheln).</param>
    /// <param name="screen">Bildschirm, auf dem das Overlay liegt: "" = Hauptbildschirm, sonst der Windows-Name (z. B. \\.\DISPLAY1).</param>
    internal void ApplyLook(string position, double freeX, double freeY, double scale, int opacityPercent, string screen = "")
    {
        _corner = position;
        _screenName = screen ?? "";
        _freeX = Math.Clamp(freeX, 0, 1);
        _freeY = Math.Clamp(freeY, 0, 1);
        ScaleT.ScaleX = ScaleT.ScaleY = scale;
        opacityPercent = Math.Clamp(opacityPercent, 0, 100);
        if (opacityPercent != _bgPercent)
        {
            _bgPercent = opacityPercent;
            ApplyBackground();
        }
        PlaceInCorner();
    }

    /// <summary>Nur der dunkle Hintergrund wird durchsichtig – Zahlen, Balken und Linie bleiben kräftig.</summary>
    private void ApplyBackground()
    {
        // Ganz durchsichtige Stellen nimmt Windows nicht als Treffer für die Maus. Entsperrt bleibt darum ein
        // kaum sichtbarer Rest, damit man das Overlay überall anfassen kann.
        double opacity = Math.Max(_bgPercent / 100.0, _moveMode ? 0.02 : 0);
        var bg = new LinearGradientBrush(Color.FromRgb(0x13, 0x16, 0x1C), Color.FromRgb(0x0A, 0x0C, 0x10), 90) { Opacity = opacity };
        bg.Freeze();
        Root.Background = bg;
    }

    /// <summary>Deckkraft des Hintergrunds in Prozent, wie zuletzt gesetzt.</summary>
    internal int BackgroundPercent => _bgPercent;

    /// <summary>Der gewählte Bildschirm. Ist er nicht (mehr) angeschlossen, der Hauptbildschirm.</summary>
    private Forms.Screen TargetScreen()
    {
        var chosen = _screenName.Length == 0
            ? null
            : Array.Find(Forms.Screen.AllScreens, s => string.Equals(s.DeviceName, _screenName, StringComparison.OrdinalIgnoreCase));
        return chosen ?? Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];
    }

    /// <summary>Name des Bildschirms, auf dem das Overlay gerade liegt ("" = Hauptbildschirm).</summary>
    internal string ScreenName => _screenName;

    /// <summary>true = das Overlay liegt auf demselben Bildschirm wie das angegebene Fenster (z. B. das Spiel).</summary>
    internal bool SharesScreenWith(IntPtr otherWindow)
    {
        if (_hwnd == IntPtr.Zero || otherWindow == IntPtr.Zero) return true;
        return string.Equals(Forms.Screen.FromHandle(_hwnd).DeviceName, Forms.Screen.FromHandle(otherWindow).DeviceName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Overlay an seinen Platz auf dem gewählten Bildschirm setzen.
    /// Gerechnet wird in Bildpunkten des gesamten Desktops, damit es auf jedem Bildschirm stimmt
    /// (auch links vom oder über dem Hauptbildschirm und bei unterschiedlicher Skalierung).
    /// </summary>
    internal void PlaceInCorner()
    {
        if (_dragging || (!IsLoaded && !IsVisible) || !WindowRect.TryGet(_hwnd, out var r)) return;
        var b = TargetScreen().Bounds;
        int fw = Math.Max(0, b.Width - r.Width), fh = Math.Max(0, b.Height - r.Height); // freier Platz neben dem Overlay
        double x = fw / 2.0, y = fh / 2.0;                                              // ohne weitere Angabe: Mitte
        if (_corner == "Frei")
        {
            x = _freeX * fw;
            y = _freeY * fh;
        }
        else
        {
            double rand = 16 * VisualTreeHelper.GetDpi(this).DpiScaleX; // Abstand zum Bildschirmrand
            double mx = Math.Min(rand, fw / 2.0), my = Math.Min(rand, fh / 2.0);
            if (_corner.EndsWith("Links", StringComparison.Ordinal)) x = mx;
            else if (_corner.EndsWith("Rechts", StringComparison.Ordinal)) x = fw - mx;
            if (_corner.StartsWith("Oben", StringComparison.Ordinal)) y = my;
            else if (_corner.StartsWith("Unten", StringComparison.Ordinal)) y = fh - my;
        }
        MoveTo(b.Left + (int)Math.Round(x), b.Top + (int)Math.Round(y), r);
    }

    private void MoveTo(int x, int y, WindowRect.Rect current)
    {
        if (x == current.Left && y == current.Top) return;
        Win32.SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }

    // ---------- Schloss: gesperrt = durchklickbar, entsperrt = verschieben, Größe und Deckkraft ändern ----------

    internal const double MinScale = 0.6, MaxScale = 2.0; // wie der Regler in den Einstellungen

    private readonly System.Windows.Threading.DispatcherTimer _lockTimer; // schaut nach, ob die Maus auf dem Schloss steht
    private readonly System.Windows.Threading.DispatcherTimer _saveTimer; // meldet Änderungen gesammelt, nicht bei jedem Bildpunkt
    private bool _lockHover;
    private bool _lockAvailable = true;
    private int _grip = -1;          // Ecke, an der gerade gezogen wird (-1 = keine)
    private double _gripStartScale;
    private bool _syncingOpacity;

    /// <summary>Der Nutzer hat das Overlay mit dem Schloss entsperrt und etwas geändert (zum Speichern).</summary>
    internal event Action<OverlayLook>? UserChanged;

    internal OverlayLook Look => new(_corner, _freeX, _freeY, _screenName, ScaleT.ScaleX, Math.Max(0, _bgPercent));

    /// <summary>Solange das Einstellungsfenster offen ist, gibt es das Schloss nicht (dort heißt der Knopf „Verschieben“).</summary>
    internal bool LockAvailable
    {
        get => _lockAvailable;
        set
        {
            if (!value) EndMove();
            _lockAvailable = value;
            LockBtn.Visibility = value ? Visibility.Visible : Visibility.Hidden;
        }
    }

    /// <summary>
    /// Gesperrt lässt das Overlay jeden Klick zum Spiel durch. Nur wenn der sichtbare Mauszeiger genau auf dem Schloss
    /// steht, nimmt es ihn kurz an. In Spielen ohne Mauszeiger (Shooter) passiert dadurch nie etwas.
    /// </summary>
    private void WatchLockButton()
    {
        if (_moveMode || !_lockAvailable || _hwnd == IntPtr.Zero || Mouse.Captured != null) return;
        bool over = false;
        if (Win32.TryGetVisibleCursor(out var p) && PresentationSource.FromVisual(LockBtn) != null && LockBtn.ActualWidth > 0)
        {
            Point a = LockBtn.PointToScreen(new Point(0, 0)), b = LockBtn.PointToScreen(new Point(LockBtn.ActualWidth, LockBtn.ActualHeight));
            over = InsideLock(p.X, p.Y, a.X, a.Y, b.X, b.Y);
        }
        SetLockHover(over);
    }

    internal static bool InsideLock(double x, double y, double left, double top, double right, double bottom) =>
        x >= left && x < right && y >= top && y < bottom;

    private void SetLockHover(bool over)
    {
        if (over == _lockHover) return;
        _lockHover = over;
        if (over) Win32.EnableWindow(_hwnd, true); // ein offenes Dialogfenster sperrt sonst alle anderen Fenster
        SetClickThrough(!over);
        IsHitTestVisible = over;
        LockBtn.Opacity = over ? 1 : 0.45;
    }

    private void LockBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_moveMode) EndMove();
        else BeginMove(look => UserChanged?.Invoke(look));
    }

    private void ShowEditControls(bool on)
    {
        OpacityPanel.Visibility = Grips.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        GpuName.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        LockBtn.Content = on ? "\uE785" : "\uE72E";
        LockBtn.Foreground = on ? BorderMove : LockNormal;
        LockBtn.Opacity = on ? 1 : 0.45;
        LockBtn.ToolTip = LockTip(on);
        if (!on) return;
        _syncingOpacity = true;
        OpacityBar.Value = Math.Max(0, _bgPercent);
        OpacityLabel.Text = $"{OpacityBar.Value:0}{Pct}";
        _syncingOpacity = false;
    }

    private static string LockTip(bool unlocked) => unlocked
        ? T("Sperren: Klicks gehen wieder zum Spiel", "Lock: clicks go to the game again")
        : T("Entsperren: verschieben, Größe und Deckkraft ändern", "Unlock: move, resize, change opacity");

    private static readonly Brush LockNormal = Frozen(0xA9, 0xB1, 0xBA);

    private void OpacityBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityLabel == null) return; // beim Laden des Fensters
        OpacityLabel.Text = $"{OpacityBar.Value:0}{Pct}";
        if (_syncingOpacity || !_moveMode) return;
        _bgPercent = (int)Math.Round(OpacityBar.Value);
        ApplyBackground();
        ReportSoon();
    }

    /// <summary>Ecke angefasst: Größe ändern, die gegenüberliegende Ecke bleibt stehen.</summary>
    private void Grip_Down(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // nicht zusätzlich verschieben
        if (!_moveMode || sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out int corner)) return;
        if (!TryCursor(out _dragStartCursor) || !WindowRect.TryGet(_hwnd, out _dragStartRect)) return;
        _gripStartScale = ScaleT.ScaleX;
        _grip = corner;
        _dragging = CaptureMouse();
        if (!_dragging) _grip = -1;
    }

    /// <summary>Neue Größe aus der Mausbewegung: Breite und Höhe zählen gemeinsam, damit es sich in jede Richtung gleich anfühlt.</summary>
    internal static double ScaleFromDrag(int corner, int dx, int dy, int width, int height, double startScale)
    {
        if (width + height <= 0) return startScale;
        bool left = corner is 0 or 2, top = corner is 0 or 1;
        double grow = (left ? -dx : dx) + (top ? -dy : dy);
        return Math.Clamp(startScale * (width + height + grow) / (width + height), MinScale, MaxScale);
    }

    private void ResizeTo(Win32.POINT p)
    {
        double scale = ScaleFromDrag(_grip, p.X - _dragStartCursor.X, p.Y - _dragStartCursor.Y,
            _dragStartRect.Width, _dragStartRect.Height, _gripStartScale);
        if (Math.Abs(scale - ScaleT.ScaleX) < 0.002) return;
        ScaleT.ScaleX = ScaleT.ScaleY = scale;
        UpdateLayout();
        if (!WindowRect.TryGet(_hwnd, out var r)) return;
        int x = _grip is 0 or 2 ? _dragStartRect.Right - r.Width : _dragStartRect.Left;
        int y = _grip is 0 or 1 ? _dragStartRect.Bottom - r.Height : _dragStartRect.Top;
        MoveTo(x, y, r);
    }

    private void ReportSoon()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void ReportNow()
    {
        if (!_saveTimer.IsEnabled) return;
        _saveTimer.Stop();
        _moved?.Invoke(Look);
    }

    // ---------- Mit der Maus verschieben ----------

    internal bool MoveMode => _moveMode;

    /// <summary>
    /// Overlay anfassbar machen: Es lässt sich mit gedrückter linker Maustaste ziehen – auch auf einen anderen Bildschirm.
    /// Dazu gibt es Griffe in den Ecken (Größe) und oben den Regler für die Deckkraft. Änderungen meldet "moved".
    /// </summary>
    internal void BeginMove(Action<OverlayLook> moved)
    {
        if (_hwnd == IntPtr.Zero || _moveMode) return;
        _moveMode = true;
        _lockHover = false;
        _moved = moved;
        SetClickThrough(false);
        Win32.EnableWindow(_hwnd, true); // ein offenes Einstellungsfenster sperrt sonst alle anderen Fenster
        IsHitTestVisible = true;
        Cursor = Cursors.SizeAll;
        Root.BorderBrush = BorderMove;
        ApplyBackground();
        ShowEditControls(true);
    }

    /// <summary>Verschieben beenden: Das Overlay ist wieder durchklickbar.</summary>
    internal void EndMove()
    {
        if (!_moveMode) return;
        if (_dragging) ReleaseMouseCapture(); // übernimmt noch die letzte Lage
        ReportNow();
        _moveMode = false;
        _moved = null;
        ApplyBackground();
        ShowEditControls(false);
        SetClickThrough(true);
        IsHitTestVisible = false;
        Cursor = null;
        Root.BorderBrush = BorderNormal;
        PlaceInCorner();
    }

    private void SetClickThrough(bool on)
    {
        long ex = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE).ToInt64();
        ex = on ? ex | Win32.WS_EX_TRANSPARENT : ex & ~Win32.WS_EX_TRANSPARENT;
        Win32.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!_moveMode || !TryCursor(out _dragStartCursor) || !WindowRect.TryGet(_hwnd, out _dragStartRect)) return;
        _dragging = CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        FollowMouse();
    }

    private Win32.POINT? _testCursor; // nur im Prüflauf (--overlaytest): vorgegebene Mauslage

    private bool TryCursor(out Win32.POINT p)
    {
        if (_testCursor is not { } t) return Win32.GetCursorPos(out p);
        p = t;
        return true;
    }

    /// <summary>Overlay zur Maus bewegen oder in der Größe anpassen.</summary>
    private void FollowMouse()
    {
        if (!_dragging || !TryCursor(out Win32.POINT p) || !WindowRect.TryGet(_hwnd, out var r)) return;
        if (_grip >= 0)
        {
            ResizeTo(p);
            return;
        }
        // Über alle Bildschirme hinweg verschiebbar, aber nie aus dem sichtbaren Bereich hinaus.
        var all = Forms.SystemInformation.VirtualScreen;
        int x = Math.Clamp(_dragStartRect.Left + p.X - _dragStartCursor.X, all.Left, Math.Max(all.Left, all.Right - r.Width));
        int y = Math.Clamp(_dragStartRect.Top + p.Y - _dragStartCursor.Y, all.Top, Math.Max(all.Top, all.Bottom - r.Height));
        MoveTo(x, y, r);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        FollowMouse(); // letzte Bewegung vor dem Loslassen nicht verlieren
        ReleaseMouseCapture(); // meldet die neue Lage über OnLostMouseCapture
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging) return;
        _dragging = false;
        bool resized = _grip >= 0;
        _grip = -1;
        if (!WindowRect.TryGet(_hwnd, out var r)) return;

        // Nur angeklickt, nicht bewegt: der feste Platz (z. B. oben links) bleibt.
        if (!resized && r.Left == _dragStartRect.Left && r.Top == _dragStartRect.Top) return;

        // Der Bildschirm, auf dem die Mitte des Overlays liegt, ist ab jetzt sein Bildschirm.
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(r.Left + r.Width / 2, r.Top + r.Height / 2));
        var b = screen.Bounds;
        int fw = Math.Max(0, b.Width - r.Width), fh = Math.Max(0, b.Height - r.Height);
        _corner = "Frei";
        _screenName = screen.Primary ? "" : screen.DeviceName;
        _freeX = fw > 0 ? Math.Clamp((r.Left - b.Left) / (double)fw, 0, 1) : 0;
        _freeY = fh > 0 ? Math.Clamp((r.Top - b.Top) / (double)fh, 0, 1) : 0;
        PlaceInCorner(); // ragte es über den Rand, rückt es ganz auf diesen Bildschirm
        ReportSoon();
    }

    /// <summary>Overlay erneut ganz nach vorne holen (Spiele setzen sich manchmal selbst nach vorne).</summary>
    internal void KeepOnTop()
    {
        if (_hwnd != IntPtr.Zero)
            Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        _layer?.Raise(); // die Linie muss über diesem Fenster liegen
    }

    /// <summary>
    /// Graph an die Messung anschließen. Die Linie zeichnet eine eigene Zeichenfläche (GraphLayer)
    /// im Takt des Bildschirms; dieses Fenster liefert nur den Hintergrund und die Lage.
    /// </summary>
    internal void AttachTracker(PresentTracker tracker)
    {
        _layer = new GraphLayer(tracker);
        _layer.SetAccent(_accent);
        _layer.SetScale(_graphTopMs);
        _layer.Start();
        Graph.LiveLayer = true;
        IsVisibleChanged += (_, _) => SyncGraphLayer();
        LocationChanged += (_, _) => SyncGraphLayer();
        LayoutUpdated += (_, _) => SyncGraphLayer();
        Closed += (_, _) => _layer.Dispose();
    }

    /// <summary>Der Linien-Zeichenfläche sagen, wo der Graph gerade auf dem Bildschirm liegt.</summary>
    private void SyncGraphLayer()
    {
        if (_layer == null) return;
        if (!IsVisible || PresentationSource.FromVisual(Graph) == null || Graph.ActualWidth <= 0)
        {
            _layer.SetVisible(false);
            return;
        }
        double ps = VisualTreeHelper.GetDpi(this).DpiScaleX * ScaleT.ScaleX;
        Point p = Graph.PointToScreen(new Point(0, 0));
        _layer.SetLayout((int)Math.Round(p.X), (int)Math.Round(p.Y),
            (int)Math.Round(Graph.ActualWidth * ps), (int)Math.Round(Graph.ActualHeight * ps), ps);
        _layer.SetVisible(true);
    }

    internal void UpdateText(LiveFrames live, SensorSample? s, HardwareInfo hw, string? processName, bool recording, TimeSpan recElapsed)
    {
        GpuName.Text = OverlayName(hw.GpuDisplayName);
        Graph.HasData = live.HasData;

        RecPanel.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        if (recording) RecText.Text = "REC " + (recElapsed.TotalHours >= 1 ? recElapsed.ToString(@"h\:mm\:ss") : recElapsed.ToString(@"mm\:ss"));

        if (live.HasData)
        {
            FpsText.Text = live.Fps.ToString("0", Fmt);
            Set(FtText, live.FrametimeMs, "0.0", " ms");
            AvgText.Text = live.AvgFps.ToString("0", Fmt);
            Low1Text.Text = live.Low1Fps.ToString("0", Fmt);
            Low01Text.Text = live.Low01Fps.ToString("0", Fmt);
        }
        else
        {
            FpsText.Text = "–";
            Plain(FtText, "–");
            AvgText.Text = Low1Text.Text = Low01Text.Text = "–";
        }

        // Temperatur färbt sich, wenn es heiß wird.
        Brush? tempColor = null;
        if (s?.GpuTempC >= 87) tempColor = HotBrush;
        else if (s?.GpuTempC >= 80) tempColor = WarnBrush;
        Set(GpuTemp, s?.GpuTempC, "0", " °C", tempColor);
        Set(GpuLoad, s?.GpuLoadPct, "0", Pct);
        Set(GpuPower, s?.GpuPowerW, "0.0", " W");
        Set(GpuClock, s?.GpuCoreMhz, "0", " MHz");
        // Wie Afterburner abgeschnitten, nicht gerundet (1068,75 mV -> "1068 mV").
        Set(GpuVolt, s?.GpuVoltMv is { } mv ? Math.Floor(mv) : null, "0", " mV");
        Set(MemClock, s?.GpuMemMhz, "0", " MHz");

        // VRAM in MB wie bei Afterburner, damit sich die Werte direkt vergleichen lassen.
        double? vramShare = s?.VramUsedMb is { } vu && hw.VramTotalMb is { } vt && vt > 0 ? vu / vt : null;
        Set(Vram, s?.VramUsedMb, "0", hw.VramTotalMb is { } tot ? $" / {tot.ToString("0", Fmt)} MB" : " MB");
        Plain(VramPct, vramShare is { } vs ? (vs * 100).ToString("0", Fmt) + Pct : "");
        VramScale.ScaleX = Share(vramShare);
        bool vramWarn = vramShare >= 0.92; // fast voll -> Balken wird orange
        if (vramWarn != _vramWarn)
        {
            _vramWarn = vramWarn;
            if (vramWarn) VramBar.Fill = WarnBrush;
            else VramBar.ClearValue(System.Windows.Shapes.Shape.FillProperty);
        }

        Set(FanRpm, s?.FanRpm, "0", T(" U/min", " rpm"));
        Plain(FanPct, s?.FanPct is { } fp ? fp.ToString("0", Fmt) + Pct : "");
        FanScale.ScaleX = Share(s?.FanPct / 100);

        Set(CpuLoad, s?.CpuLoadPct, "0", Pct);
        CpuScale.ScaleX = Share(s?.CpuLoadPct / 100);
        // Temperatur und Watt des Prozessors nur zeigen, wenn sie lesbar sind (ohne Treiber nicht).
        string cpuExtra = "";
        if (s?.CpuTempC is { } ct) cpuExtra = ct.ToString("0", Fmt) + " °C";
        if (s?.CpuPowerW is { } cp) cpuExtra += (cpuExtra.Length > 0 ? " · " : "") + cp.ToString("0", Fmt) + " W";
        Plain(CpuExtra, cpuExtra);

        double? ramShare = s?.RamUsedMb is { } ru && hw.RamTotalMb > 0 ? ru / hw.RamTotalMb : null;
        Set(Ram, s?.RamUsedMb, "0", " MB");
        Plain(RamPct, ramShare is { } rs ? (rs * 100).ToString("0", Fmt) + Pct : "");
        RamScale.ScaleX = Share(ramShare);

        Plain(ProcText, string.IsNullOrEmpty(processName)
            ? T("Kein Spiel erkannt", "No game detected")
            : $"{processName} · {(live.HasData ? FrameSourceNames.Of(live.Source) : T("keine Bilder", "no frames"))}"
              + (live.Check.Status == CountCheckStatus.Mismatch ? T(" · ZÄHLUNG UNSICHER", " · COUNT UNCERTAIN") : ""));
    }

    /// <summary>Kartenname für die schmale Kopfzeile: ohne „NVIDIA“/„AMD“ davor, damit das Modell auch neben „REC“ ganz zu lesen ist.</summary>
    internal static string OverlayName(string name)
    {
        foreach (string brand in new[] { "NVIDIA ", "AMD " })
            if (name.StartsWith(brand, StringComparison.OrdinalIgnoreCase)) return name[brand.Length..];
        return name;
    }

    private static double Share(double? v) => v.HasValue ? Math.Clamp(v.Value, 0, 1) : 0;

    /// <summary>Text nur anfassen, wenn er sich geändert hat (spart Rechenzeit).</summary>
    private static void Plain(TextBlock tb, string text)
    {
        if (tb.Tag as string == text) return;
        tb.Tag = text;
        tb.Text = text;
    }

    /// <summary>Messwert setzen: Zahl hell und groß, Einheit kleiner und grau. Fehlt der Wert, steht "n. v." da.</summary>
    private static void Set(TextBlock tb, double? v, string format, string unit, Brush? color = null)
    {
        string? num = v?.ToString(format, Fmt);
        string mark = "";
        if (color != null) mark = ReferenceEquals(color, HotBrush) ? "!h" : "!w";
        string key = (num ?? NV) + unit + mark;
        if (tb.Tag as string == key) return;
        tb.Tag = key;
        tb.Inlines.Clear();
        if (num == null)
        {
            tb.Inlines.Add(new System.Windows.Documents.Run(NV) { Foreground = UnitBrush, FontSize = tb.FontSize * 0.8 });
            return;
        }
        var n = new System.Windows.Documents.Run(num);
        if (color != null) n.Foreground = color;
        tb.Inlines.Add(n);
        tb.Inlines.Add(new System.Windows.Documents.Run(unit) { Foreground = UnitBrush, FontSize = Math.Round(tb.FontSize * 0.72, 1) });
    }

    /// <summary>Overlay mit Beispielwerten als PNG speichern (nur zur Design-Kontrolle).</summary>
    internal static void RenderPreview(string path, int opacityPercent = 100, bool unlocked = false)
    {
        var w = new OverlayWindow();
        w.ApplyLook("ObenLinks", 0, 0, 1.0, opacityPercent);
        if (unlocked)
        {
            w.Root.BorderBrush = BorderMove;
            w.ShowEditControls(true);
        }
        var rnd = new Random(3);
        int n = 8 * 140;
        const long freq = 10_000_000;
        long edge = 1000 * freq;
        var frames = new List<FrameSample>(n);
        for (int i = 0; i < n; i++)
        {
            double t = -8 + (i + 1) * 8.0 / n;
            frames.Add(new FrameSample(edge + (long)(t * freq), 7.1 + rnd.NextDouble() * 0.9 + (i % 230 == 0 ? 9 : 0)));
        }
        var live = new LiveFrames { HasData = true, Fps = 137, FrametimeMs = 7.3, AvgFps = 131, Low1Fps = 104, Low01Fps = 88, Source = FrameSource.Dxgi };
        var s = new SensorSample
        {
            GpuTempC = 64, GpuLoadPct = 98, GpuPowerW = 218.4, GpuCoreMhz = 1920, GpuMemMhz = 7001, GpuVoltMv = 1068.75,
            VramUsedMb = 6420, FanPct = 54, FanRpm = 1650, CpuLoadPct = 23, CpuPowerW = 64, RamUsedMb = 14600,
        };
        var hw = new HardwareInfo { GpuName = "NVIDIA GeForce RTX 3070", VramTotalMb = 8192, RamTotalMb = 32768 };
        w.UpdateText(live, s, hw, "Cyberpunk2077.exe", !unlocked, TimeSpan.FromSeconds(42));
        w.Graph.SetFrames(frames, edge, 2);
        w.Graph.Width = 272;

        var root = w.Root;
        w.Content = null;
        var host = new Border
        {
            Padding = new Thickness(24),
            Background = new LinearGradientBrush(Color.FromRgb(0x5A, 0x6B, 0x7A), Color.FromRgb(0x2B, 0x22, 0x1C), 45),
            Child = root,
        };
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        const double scale = 2;
        var bmp = new RenderTargetBitmap((int)(host.ActualWidth * scale), (int)(host.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(host);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var fs = File.Create(path)) enc.Save(fs);
        w.Close();

        // Kontrollbild der Live-Linie (eigener Zeichenweg im laufenden Overlay), 2-fach vergrößert
        var live2 = GraphLayer.RenderTest(frames, 272 * 2, 50 * 2, 2);
        var enc2 = new PngBitmapEncoder();
        enc2.Frames.Add(BitmapFrame.Create(live2));
        using var fs2 = File.Create(Path.Combine(Path.GetDirectoryName(path)!, "overlay-linie-live.png"));
        enc2.Save(fs2);
    }

    /// <summary>
    /// Kontrolle für Lage, Deckkraft und Verschieben: zeigt das Overlay kurz an, probiert alle Plätze durch
    /// und schreibt das Ergebnis in eine Textdatei.
    /// </summary>
    internal static void PlacementTest(string path)
    {
        var sb = new System.Text.StringBuilder();
        var w = new OverlayWindow();
        w.Show();
        w.UpdateLayout();
        CheckAllPlaces(sb, w);
        CheckOpacityAndDrag(sb, w);
        CheckLock(sb, w);
        w.Close();
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>Jeden Platz auf jedem angeschlossenen Bildschirm ausprobieren. "innen" = liegt ganz auf diesem Bildschirm.</summary>
    private static void CheckAllPlaces(System.Text.StringBuilder sb, OverlayWindow w)
    {
        foreach (var screen in Forms.Screen.AllScreens)
        {
            string name = screen.Primary ? "" : screen.DeviceName;
            var b = screen.Bounds;
            sb.AppendLine($"Bildschirm {screen.DeviceName}{(screen.Primary ? " (Haupt)" : "")}: links {b.Left}, oben {b.Top}, {b.Width} x {b.Height}");
            foreach (string pos in AppSettings.OverlayLagen)
            {
                w.ApplyLook(pos, 0.25, 0.75, 1.0, 60, name);
                w.UpdateLayout();
                w.PlaceInCorner();
                WindowRect.TryGet(w._hwnd, out var r);
                bool inside = r.Left >= b.Left && r.Top >= b.Top && r.Right <= b.Right && r.Bottom <= b.Bottom;
                sb.AppendLine($"  {pos,-12} links {r.Left,6}  oben {r.Top,6}  {(inside ? "innen" : "AUSSERHALB")}");
            }
        }
    }

    /// <summary>Schloss, Ziehen, Ecken-Griffe und Deckkraft-Regler prüfen (ohne echte Maus).</summary>
    private static void CheckLock(System.Text.StringBuilder sb, OverlayWindow w)
    {
        static string Ja(bool ok) => ok ? "ja" : "NEIN";
        static MouseButtonEventArgs Taste(RoutedEvent e) => new(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = e };
        WindowRect.Rect Lage()
        {
            WindowRect.TryGet(w._hwnd, out var r);
            return r;
        }
        bool Through() => (Win32.GetWindowLongPtr(w._hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TRANSPARENT) != 0;
        void Zieh(UIElement an, int dx, int dy)
        {
            w._testCursor = new Win32.POINT { X = 1000, Y = 1000 };
            an.RaiseEvent(Taste(UIElement.MouseLeftButtonDownEvent));
            w._testCursor = new Win32.POINT { X = 1000 + dx, Y = 1000 + dy };
            w.RaiseEvent(Taste(UIElement.MouseLeftButtonUpEvent));
        }

        OverlayLook? gemeldet = null;
        w.UserChanged += l => gemeldet = l;
        w.ApplyLook("ObenLinks", 0, 0, 1.0, 90);
        w.UpdateLayout();
        w.PlaceInCorner();
        sb.AppendLine("Schloss:");
        w.SetLockHover(true);
        sb.AppendLine("  Maus auf dem Schloss, klickbar: " + Ja(!Through()));
        w.SetLockHover(false);
        sb.AppendLine("  Maus daneben, durchklickbar: " + Ja(Through()));
        w.LockBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        w.UpdateLayout();
        sb.AppendLine("  Entsperrt, anfassbar mit Griffen und Regler: " + Ja(w.MoveMode && !Through() && w.Grips.IsVisible && w.OpacityPanel.IsVisible));

        var a = Lage();
        Zieh(w, 0, 0);
        sb.AppendLine("  Nur angeklickt, Platz bleibt oben links: " + Ja(w._corner == "ObenLinks"));
        Zieh(w, 300, 150);
        var b = Lage();
        sb.AppendLine($"  Verschoben um {b.Left - a.Left} / {b.Top - a.Top} (erwartet 300 / 150): " + Ja(b.Left - a.Left == 300 && b.Top - a.Top == 150));

        foreach (Border grip in w.Grips.Children)
        {
            int ecke = int.Parse((string)grip.Tag, CultureInfo.InvariantCulture);
            bool left = ecke is 0 or 2, top = ecke is 0 or 1;
            foreach (int weg in new[] { 60, -60 }) // nach außen, dann nach innen
            {
                var v = Lage();
                Zieh(grip, left ? -weg : weg, top ? -weg : weg);
                w.UpdateLayout();
                var n = Lage();
                bool fest = Math.Abs(left ? n.Right - v.Right : n.Left - v.Left) <= 2 && Math.Abs(top ? n.Bottom - v.Bottom : n.Top - v.Top) <= 2;
                sb.AppendLine($"  Ecke {ecke} um {weg}: Breite {v.Width} -> {n.Width}, Gegenecke fest: " + Ja(fest && (weg > 0 ? n.Width > v.Width : n.Width < v.Width)));
            }
        }

        w.OpacityBar.Value = 35;
        w.ReportNow();
        sb.AppendLine("  Gemeldet zum Speichern: " + (gemeldet is { } g
            ? string.Create(CultureInfo.InvariantCulture, $"{g.Position}, Größe {g.Scale:0.00}, Deckkraft {g.Opacity} % ") + Ja(g.Opacity == 35 && g.Position == "Frei")
            : "NEIN"));
        w.LockBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        sb.AppendLine("  Wieder gesperrt, durchklickbar, Bedienung weg: " + Ja(!w.MoveMode && Through() && w.Grips.Visibility != Visibility.Visible));
        w.LockAvailable = false;
        sb.AppendLine("  Schloss ist bei offenen Einstellungen weg: " + Ja(!w.LockBtn.IsVisible));
        w.LockAvailable = true;
        w._testCursor = null;
    }

    /// <summary>Deckkraft, Durchklicken und Verschieben mit der Maus prüfen.</summary>
    private static void CheckOpacityAndDrag(System.Text.StringBuilder sb, OverlayWindow w)
    {
        bool layered = (Win32.GetWindowLongPtr(w._hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_LAYERED) != 0;
        sb.AppendLine("Fenster kann durchscheinen: " + (layered ? "ja" : "NEIN"));
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Deckkraft 60 % -> Hintergrund {w.Root.Background.Opacity:0.00} (erwartet 0.60)"));
        w.ApplyLook("ObenLinks", 0, 0, 1.0, 100);
        sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"Deckkraft 100 % -> Hintergrund {w.Root.Background.Opacity:0.00} (erwartet 1.00)"));

        bool Through() => (Win32.GetWindowLongPtr(w._hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TRANSPARENT) != 0;
        sb.AppendLine("Durchklickbar im Normalbetrieb: " + (Through() ? "ja" : "NEIN"));
        string reported = "nichts gemeldet";
        w.BeginMove(l => reported = string.Create(CultureInfo.InvariantCulture, $"{l.FreeX:0.000} / {l.FreeY:0.000} auf '{l.Screen}'"));
        sb.AppendLine("Anfassbar beim Verschieben: " + (!Through() ? "ja" : "NEIN"));

        // Ziehen nachstellen: Maustaste drücken, Fenster landet auf dem letzten Bildschirm (halb über dessen
        // rechtem Rand), Maustaste loslassen. Erwartet: Das Overlay gehört danach zu diesem Bildschirm und liegt ganz darauf.
        var ziel = Forms.Screen.AllScreens[^1];
        var zb = ziel.Bounds;
        w._testCursor = new Win32.POINT();
        w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
        sb.AppendLine("Ziehen begonnen: " + (w._dragging ? "ja" : "NEIN"));
        WindowRect.TryGet(w._hwnd, out var vorher);
        w._testCursor = new Win32.POINT { X = zb.Right - vorher.Width * 3 / 4 - vorher.Left, Y = zb.Top + 200 - vorher.Top };
        w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
        w.ReportNow();
        WindowRect.TryGet(w._hwnd, out var nachher);
        bool drin = nachher.Left >= zb.Left && nachher.Top >= zb.Top && nachher.Right <= zb.Right && nachher.Bottom <= zb.Bottom;
        sb.AppendLine($"Nach dem Loslassen auf {ziel.DeviceName}: Platz {w._corner}, links {nachher.Left}, oben {nachher.Top}, " +
                      $"{(drin ? "ganz auf dem Bildschirm" : "RAGT HINAUS")}, gemeldet {reported}");
        w.EndMove();
        sb.AppendLine("Danach wieder durchklickbar: " + (Through() ? "ja" : "NEIN"));
        WindowRect.TryGet(w._hwnd, out var danach);
        sb.AppendLine($"Platz bleibt nach dem Verschieben: {(danach.Left == nachher.Left && danach.Top == nachher.Top ? "ja" : "NEIN")}");
    }
}
