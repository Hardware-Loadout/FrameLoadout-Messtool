using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static FrameLoadout.Lang;

namespace FrameLoadout.UI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _s;
    private HotkeyDef? _overlayKey;
    private HotkeyDef? _measureKey;

    private readonly OverlayWindow? _overlay; // für die Sofort-Vorschau und das Verschieben mit der Maus
    private readonly Sensors.HardwareInfo? _hw; // erkannte Karte (für den Kartennamen)
    private double _freeX, _freeY;
    private bool _ready;

    internal SettingsWindow(AppSettings settings, OverlayWindow? overlay = null, Sensors.HardwareInfo? hw = null)
    {
        _s = settings;
        _overlay = overlay;
        _hw = hw;
        _freeX = settings.OverlayFreiX;
        _freeY = settings.OverlayFreiY;
        InitializeComponent();
        _overlayKey = HotkeyDef.Parse(settings.TasteOverlay);
        _measureKey = HotkeyDef.Parse(settings.TasteMessung);
        KeyOverlay.Text = _overlayKey?.Display() ?? T("keine", "none");
        KeyMeasure.Text = _measureKey?.Display() ?? T("keine", "none");
        foreach (ComboBoxItem item in LanguageBox.Items)
            if ((string)item.Tag == settings.Sprache) LanguageBox.SelectedItem = item;
        foreach (ComboBoxItem item in Corner.Items)
            if ((string)item.Tag == settings.OverlayEcke) Corner.SelectedItem = item;
        if (Corner.SelectedItem == null) Corner.SelectedIndex = 0;
        ScaleSlider.ValueChanged += (_, _) =>
        {
            ScaleText.Text = $"{ScaleSlider.Value * 100:0}{Pct}";
            Preview();
        };
        ScaleSlider.Value = settings.OverlayGroesse;
        ScaleText.Text = $"{ScaleSlider.Value * 100:0}{Pct}";
        OpacitySlider.ValueChanged += (_, _) =>
        {
            OpacityText.Text = $"{OpacitySlider.Value:0}{Pct}";
            Preview();
        };
        OpacitySlider.Value = settings.OverlayDeckkraft;
        OpacityText.Text = $"{OpacitySlider.Value:0}{Pct}";
        Corner.SelectionChanged += (_, _) => Preview();
        FillScreens(settings.OverlayBildschirm);
        ScreenBox.SelectionChanged += (_, _) => Preview();
        MoveBtn.IsEnabled = overlay != null;
        Closed += (_, _) => _overlay?.EndMove();
        _ready = true;
        GraphScale.Text = settings.OverlayGraphSkalaMs.ToString("0.#", CultureInfo.InvariantCulture);
        Interval.Text = settings.AbfrageIntervallMs.ToString(CultureInfo.InvariantCulture);
        Duration.Text = settings.FesteMessdauerSekunden.ToString(CultureInfo.InvariantCulture);
        Folder.Text = settings.Messordner;
        AskAfter.IsChecked = settings.FensterNachMessung;
        OverlayOnStart.IsChecked = settings.OverlayBeimStart;
        Sounds.IsChecked = settings.Signaltoene;
        ShowCard();
    }

    /// <summary>Erkannte Karte zeigen und den gemerkten Namen ins Feld setzen.</summary>
    private void ShowCard()
    {
        if (_hw == null)
        {
            CardName.IsEnabled = false;
            return;
        }
        string model = _hw.GpuSubsystemId is { } id ? $" ({T("Modell", "model")} {id})" : "";
        CardDetected.Text = Sensors.HardwareInfo.DisplayName(_hw.GpuName, _hw.GpuVendor, _hw.GpuBoardPartner) + model;
        if (Sensors.CardNames.Key(_hw.GpuPciId, _hw.GpuSubsystemId) == null)
        {
            CardName.IsEnabled = false;
            CardHint.Text = T("Das genaue Modell dieser Karte meldet Windows nicht – ein eigener Name ist hier nicht möglich.", "Windows does not report the exact model of this card, so it cannot get its own name.");
            return;
        }
        CardName.Text = Sensors.CardNames.Get(_s.KartenNamen, _hw.GpuPciId, _hw.GpuSubsystemId) ?? "";
    }

    private void KeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        Key k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.Tab or Key.None)
            return;
        if (k == Key.Escape)
        {
            Close();
            return;
        }
        var def = new HotkeyDef(k, Keyboard.Modifiers);
        var box = (TextBox)sender;
        box.Text = def.Display();
        if (box == KeyOverlay) _overlayKey = def;
        else _measureKey = def;
    }

    /// <summary>Alle angeschlossenen Bildschirme in die Auswahl eintragen (Tag: "" = Hauptbildschirm, sonst Windows-Name).</summary>
    private void FillScreens(string selected)
    {
        var haupt = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? default;
        foreach (var s in System.Windows.Forms.Screen.AllScreens)
        {
            var b = s.Bounds;
            string nummer = s.DeviceName.Replace(@"\\.\DISPLAY", "", StringComparison.OrdinalIgnoreCase);
            string name = s.Primary ? T("Hauptbildschirm", "Main monitor") : T("Bildschirm ", "Monitor ") + nummer;
            string lage = "";
            if (!s.Primary)
            {
                if (b.Left >= haupt.Right) lage = T(", rechts", ", right");
                else if (b.Right <= haupt.Left) lage = T(", links", ", left");
                else if (b.Bottom <= haupt.Top) lage = T(", oben", ", above");
                else if (b.Top >= haupt.Bottom) lage = T(", unten", ", below");
            }
            ScreenBox.Items.Add(new ComboBoxItem { Tag = s.Primary ? "" : s.DeviceName, Content = $"{name} ({b.Width} × {b.Height}{lage})" });
        }
        SelectScreen(selected);
    }

    /// <summary>Bildschirm in der Auswahl markieren. Ist er nicht angeschlossen, den Hauptbildschirm.</summary>
    private void SelectScreen(string name)
    {
        ComboBoxItem? treffer = null, haupt = null;
        foreach (ComboBoxItem item in ScreenBox.Items)
        {
            if ((string)item.Tag == "") haupt = item;
            if (string.Equals((string)item.Tag, name, StringComparison.OrdinalIgnoreCase)) treffer = item;
        }
        ScreenBox.SelectedItem = treffer ?? haupt;
        if (ScreenBox.SelectedItem == null && ScreenBox.Items.Count > 0) ScreenBox.SelectedIndex = 0;
    }

    private string SelectedScreen => ScreenBox.SelectedItem is ComboBoxItem item ? (string)item.Tag : "";

    /// <summary>Platz, Bildschirm, Größe und Deckkraft sofort am Overlay zeigen (gespeichert wird erst mit "Speichern").</summary>
    private void Preview()
    {
        if (!_ready || _overlay == null || Corner.SelectedItem is not ComboBoxItem item) return;
        _overlay.ApplyLook((string)item.Tag, _freeX, _freeY, ScaleSlider.Value, (int)Math.Round(OpacitySlider.Value), SelectedScreen);
    }

    /// <summary>Verschieben mit der Maus ein- und ausschalten.</summary>
    private void MoveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_overlay == null) return;
        if (_overlay.MoveMode)
        {
            _overlay.EndMove();
        }
        else
        {
            _overlay.BeginMove(look =>
            {
                _freeX = look.FreeX;
                _freeY = look.FreeY;
                _ready = false; // alle Felder erst umstellen, dann einmal anwenden
                SelectScreen(look.Screen);
                foreach (ComboBoxItem item in Corner.Items)
                    if ((string)item.Tag == look.Position) Corner.SelectedItem = item;
                ScaleSlider.Value = look.Scale;
                OpacitySlider.Value = look.Opacity;
                _ready = true;
                Preview();
            });
        }
        bool moving = _overlay.MoveMode;
        MoveBtn.Content = moving ? T("Fertig", "Done") : T("Verschieben", "Move");
        MoveHint.Text = moving
            ? T("Jetzt das Overlay (oranger Rand) mit gedrückter linker Maustaste an den gewünschten Platz ziehen, an den Ecken größer oder kleiner. Danach „Fertig“ anklicken.",
                "Now drag the overlay (orange border) with the left mouse button to where you want it, and pull a corner to resize it. Then click “Done”.")
            : T("Einen festen Platz wählen – oder „Verschieben“ anklicken und das Overlay mit der Maus selbst hinziehen. Im Betrieb geht das auch über das kleine Schloss im Overlay.",
                "Choose a fixed position, or click “Move” and drag the overlay with the mouse. While playing, the small lock in the overlay does the same.");
    }

    /// <summary>Einstellungsfenster als PNG speichern (nur zur Kontrolle der Anordnung, Aufruf "--fenstervorschau").</summary>
    internal static void RenderPreview(string path)
    {
        var hw = new Sensors.HardwareInfo
        {
            GpuName = "NVIDIA GeForce RTX 3070", GpuVendor = "NVIDIA", GpuBoardPartner = "MSI",
            GpuPciId = "10DE:2484", GpuSubsystemId = "1462:3903",
        };
        var s = new AppSettings();
        s.KartenNamen["10DE:2484/1462:3903"] = "MSI GeForce RTX™ 3070 GAMING X TRIO";
        WindowPreview.Save(new SettingsWindow(s, null, hw), path);
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = T("Ordner für die Messungen wählen", "Choose the folder for the results") };
        string current = Path.IsPathRooted(Folder.Text) ? Folder.Text : Path.Combine(AppContext.BaseDirectory, Folder.Text);
        if (Directory.Exists(current)) dlg.InitialDirectory = current;
        if (dlg.ShowDialog(this) == true) Folder.Text = dlg.FolderName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_overlayKey is { } a && _measureKey is { } b && a == b)
        {
            MessageBox.Show(this, T("Overlay und Messung brauchen zwei verschiedene Tasten.", "The overlay and measuring need two different keys."), T("Einstellungen", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(Interval.Text.Trim(), out int interval) || interval < 100 || interval > 5000)
        {
            MessageBox.Show(this, T("Abfrage bitte als Zahl zwischen 100 und 5000 (Millisekunden) eintragen.", "Please enter a sensor interval between 100 and 5000 (milliseconds)."), T("Einstellungen", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(Duration.Text.Trim(), out int dur) || dur < 0 || dur > 3600)
        {
            MessageBox.Show(this, T("Feste Dauer bitte als Zahl zwischen 0 und 3600 (Sekunden) eintragen. 0 = aus.", "Please enter a fixed duration between 0 and 3600 (seconds). 0 = off."), T("Einstellungen", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!double.TryParse(GraphScale.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double scale) || scale < 5 || scale > 500)
        {
            MessageBox.Show(this, T("Graph-Skala bitte als Zahl zwischen 5 und 500 (Millisekunden) eintragen. Standard: 50.", "Please enter a graph scale between 5 and 500 (milliseconds). Default: 50."), T("Einstellungen", "Settings"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _s.Sprache = LanguageBox.SelectedItem is ComboBoxItem lang ? (string)lang.Tag : "";
        _s.OverlayGraphSkalaMs = scale;
        _s.TasteOverlay = _overlayKey?.ToStorage() ?? "";
        _s.TasteMessung = _measureKey?.ToStorage() ?? "";
        _s.OverlayEcke = (string)((ComboBoxItem)Corner.SelectedItem).Tag;
        _s.OverlayBildschirm = SelectedScreen;
        _s.OverlayFreiX = Math.Round(_freeX, 4);
        _s.OverlayFreiY = Math.Round(_freeY, 4);
        _s.OverlayDeckkraft = (int)Math.Round(OpacitySlider.Value);
        _s.OverlayGroesse = Math.Round(ScaleSlider.Value, 2);
        _s.AbfrageIntervallMs = interval;
        _s.FesteMessdauerSekunden = dur;
        _s.Messordner = string.IsNullOrWhiteSpace(Folder.Text) ? "Messungen" : Folder.Text.Trim();
        _s.FensterNachMessung = AskAfter.IsChecked == true;
        _s.OverlayBeimStart = OverlayOnStart.IsChecked == true;
        _s.Signaltoene = Sounds.IsChecked == true;
        if (_hw != null && CardName.IsEnabled)
        {
            string? before = Sensors.CardNames.Get(_s.KartenNamen, _hw.GpuPciId, _hw.GpuSubsystemId);
            string? saved = Sensors.CardNames.Set(_s.KartenNamen, _hw.GpuPciId, _hw.GpuSubsystemId, CardName.Text, out bool ok);
            if (ok)
            {
                _hw.GpuBoardName = saved;
                if (saved != before) Log.Info($"Kartenname (Einstellungen): {_hw.GpuSubsystemId} = {saved ?? "gelöscht"}");
            }
        }
        _s.Sanitize();
        _s.Save();
        DialogResult = true;
    }
}
