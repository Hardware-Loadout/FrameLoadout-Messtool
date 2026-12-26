using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

/// <summary>Symbol im Infobereich der Taskleiste (unten rechts) mit Menü.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _ico;
    private readonly IntPtr _hIcon;

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public TrayIcon(AppController app)
    {
        (_ico, _hIcon) = CreateIcon();
        var menu = new Forms.ContextMenuStrip();
        var open = new Forms.ToolStripMenuItem("", null, (_, _) => app.ShowMainWindow());
        var overlay = new Forms.ToolStripMenuItem("", null, (_, _) => app.ToggleOverlay());
        var measure = new Forms.ToolStripMenuItem("", null, (_, _) => app.ToggleMeasurement());
        var folder = new Forms.ToolStripMenuItem("", null, (_, _) => app.OpenMeasurementFolder());
        var exit = new Forms.ToolStripMenuItem("", null, (_, _) => app.Exit());
        menu.Items.AddRange(new Forms.ToolStripItem[] { open, overlay, measure, folder, new Forms.ToolStripSeparator(), exit });

        // Beschriftung bei jedem Öffnen neu: folgt dem Zustand und der eingestellten Sprache
        void Label()
        {
            open.Text = T("Frame Loadout öffnen", "Open Frame Loadout");
            overlay.Text = app.OverlayVisible ? T("Overlay ausblenden", "Hide overlay") : T("Overlay einblenden", "Show overlay");
            measure.Text = app.Measure.IsRunning ? T("Messung stoppen", "Stop measuring") : T("Messung starten", "Start measuring");
            folder.Text = T("Messordner öffnen", "Open results folder");
            exit.Text = T("Beenden", "Exit");
        }
        Label(); // schon jetzt, damit das Menü beim ersten Öffnen die richtige Größe hat
        menu.Opening += (_, _) => Label();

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
