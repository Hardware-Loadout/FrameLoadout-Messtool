using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace FrameLoadout.UI;

/// <summary>Symbol im Infobereich der Taskleiste (unten rechts) mit Menü.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _overlayItem;
    private readonly Forms.ToolStripMenuItem _measureItem;
    private readonly Icon _ico;
    private readonly IntPtr _hIcon;

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public TrayIcon(AppController app)
    {
        (_ico, _hIcon) = CreateIcon();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Frame Loadout öffnen", null, (_, _) => app.ShowMainWindow());
        _overlayItem = new Forms.ToolStripMenuItem("Overlay ein/aus", null, (_, _) => app.ToggleOverlay());
        _measureItem = new Forms.ToolStripMenuItem("Messung starten", null, (_, _) => app.ToggleMeasurement());
        menu.Items.Add(_overlayItem);
        menu.Items.Add(_measureItem);
        menu.Items.Add("Messordner öffnen", null, (_, _) => app.OpenMeasurementFolder());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => app.Exit());
        menu.Opening += (_, _) =>
        {
            _overlayItem.Text = app.OverlayVisible ? "Overlay ausblenden" : "Overlay einblenden";
            _measureItem.Text = app.Measure.IsRunning ? "Messung stoppen" : "Messung starten";
        };

        _icon = new Forms.NotifyIcon
        {
            Icon = _ico,
            Text = "Frame Loadout",
            ContextMenuStrip = menu,
            Visible = true,
        };
        // Doppelklick öffnet das Hauptfenster
        _icon.DoubleClick += (_, _) => app.ShowMainWindow();
    }

    public void SetStatus(string text) => _icon.Text = text.Length > 63 ? text[..63] : text;

    public void ShowBalloon(string title, string text) =>
        _icon.ShowBalloonTip(4000, title, text, Forms.ToolTipIcon.Info);

    private static (Icon, IntPtr) CreateIcon()
    {
        // Programmsymbol in der passenden Größe für den Infobereich
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/FrameLoadout.ico"));
            if (res != null)
            {
                using var s = res.Stream;
                return (new Icon(s, Forms.SystemInformation.SmallIconSize), IntPtr.Zero);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Programmsymbol laden", ex);
        }

        // Ersatz, falls das Symbol fehlt: selbst gezeichnetes "FL"
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            using var path = new GraphicsPath();
            const int r = 8;
            path.AddArc(0, 0, r, r, 180, 90);
            path.AddArc(31 - r, 0, r, r, 270, 90);
            path.AddArc(31 - r, 31 - r, r, r, 0, 90);
            path.AddArc(0, 31 - r, r, r, 90, 90);
            path.CloseFigure();
            using var bg = new SolidBrush(Color.FromArgb(0x0D, 0x11, 0x17));
            g.FillPath(bg, path);
            using var pen = new Pen(Color.FromArgb(0x36, 0xC2, 0xFF), 2f);
            g.DrawPath(pen, path);
            using var font = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var fg = new SolidBrush(Color.White);
            var size = g.MeasureString("FL", font);
            g.DrawString("FL", font, fg, (32 - size.Width) / 2 + 0.5f, (32 - size.Height) / 2 + 0.5f);
        }
        IntPtr h = bmp.GetHicon();
        return (Icon.FromHandle(h), h);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _ico.Dispose();
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
    }
}
