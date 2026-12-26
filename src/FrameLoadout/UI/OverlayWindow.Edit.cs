using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FrameLoadout.Native;
using Forms = System.Windows.Forms;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

// Bedienung mit der Maus: Schloss, Verschieben, Größe und Deckkraft.
public partial class OverlayWindow
{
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

    private Win32.POINT? _testCursor; // nur im Prüflauf (--overlaytest, siehe DevTools): vorgegebene Mauslage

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
}
