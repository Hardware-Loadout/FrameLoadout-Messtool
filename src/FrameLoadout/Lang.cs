using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;

namespace FrameLoadout;

/// <summary>
/// Sprache der Oberfläche: Deutsch oder Englisch. Beide Texte stehen direkt nebeneinander im Code
/// (<see cref="T"/>) bzw. in den Fenstern ({ui:Tr 'Deutsch', 'English'}), damit keiner vergessen wird.
/// Umschalten wirkt sofort, ohne Neustart. Das Protokoll und die Prüf-Aufrufe (--selbsttest usw.) bleiben Deutsch.
/// </summary>
public sealed class Lang : INotifyPropertyChanged
{
    public const string Auto = "";
    public const string De = "de";
    public const string En = "en";

    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo Englisch = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Für die Bindungen in den Fenstern.</summary>
    public static Lang Current { get; } = new();

    private bool _german = true;

    private Lang() { }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool German
    {
        get => _german;
        private set
        {
            if (_german == value) return;
            _german = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(German)));
        }
    }

    public static bool IsGerman => Current._german;

    /// <summary>Zahlen- und Datumsformat zur Sprache (Komma oder Punkt).</summary>
    public static CultureInfo Culture => Current._german ? Deutsch : Englisch;

    /// <summary>Prozentzeichen: im Deutschen mit Abstand, im Englischen ohne.</summary>
    public static string Pct => Current._german ? " %" : "%";

    /// <summary>Beschriftung des Nein-Knopfs in Windows-Meldungen: Die Knöpfe folgen Windows, nicht dieser Einstellung.</summary>
    public static string NoButton => Resolve(Auto, CultureInfo.CurrentUICulture) ? "Nein" : "No";

    /// <summary>Den Text in der eingestellten Sprache nehmen.</summary>
    public static string T(string de, string en) => Current._german ? de : en;

    /// <summary>Sprache einstellen: "de", "en" oder leer = wie Windows.</summary>
    public static void Set(string? setting) => Current.German = Resolve(setting, CultureInfo.CurrentUICulture);

    /// <summary>true = Deutsch. Ohne Vorgabe entscheidet die Windows-Anzeigesprache: Deutsch bleibt Deutsch, alles andere wird Englisch.</summary>
    internal static bool Resolve(string? setting, CultureInfo windows) => Clean(setting) switch
    {
        De => true,
        En => false,
        _ => string.Equals(windows.TwoLetterISOLanguageName, "de", StringComparison.OrdinalIgnoreCase),
    };

    /// <summary>Nur "de", "en" oder leer zulassen.</summary>
    internal static string Clean(string? setting) => setting?.Trim().ToLowerInvariant() switch
    {
        De => De,
        En => En,
        _ => Auto,
    };

    /// <summary>Feste Werte, die gespeichert oder weitergereicht werden (deutsch, englisch), v. a. die Auswahl nach der Messung.</summary>
    private static readonly (string De, string En)[] Choices =
    {
        ("Niedrig", "Low"), ("Mittel", "Medium"), ("Hoch", "High"),
        ("Aus (nativ)", "Off (native)"), ("Aus", "Off"),
        ("DLSS Qualität", "DLSS Quality"), ("DLSS Ausgewogen", "DLSS Balanced"), ("DLSS Leistung", "DLSS Performance"),
        ("DLSS Ultra-Leistung", "DLSS Ultra Performance"),
        ("FSR Qualität", "FSR Quality"), ("FSR Ausgewogen", "FSR Balanced"), ("FSR Leistung", "FSR Performance"),
        ("XeSS Qualität", "XeSS Quality"), ("XeSS Ausgewogen", "XeSS Balanced"), ("XeSS Leistung", "XeSS Performance"),
        ("Werkszustand", "Stock"),
        // Ersatztexte der Hardware-Erkennung
        ("unbekannt", "unknown"), ("Keine Grafikkarte erkannt", "No graphics card detected"),
    };

    /// <summary>
    /// Einen gemerkten Auswahlwert in die eingestellte Sprache übersetzen (z. B. "Werkszustand" → "Stock").
    /// Selbst eingetippte Texte bleiben, wie sie sind.
    /// </summary>
    public static string Choice(string? value)
    {
        if (value == null) return "";
        foreach (var (de, en) in Choices)
            if (value == de || value == en) return T(de, en);
        return value;
    }

    internal static IEnumerable<(string De, string En)> AllChoices => Choices;
}

/// <summary>Wählt für eine Bindung an <see cref="Lang.German"/> den passenden Text.</summary>
internal sealed class LangConverter : IValueConverter
{
    private readonly string _de, _en;

    public LangConverter(string de, string en)
    {
        _de = de;
        _en = en;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? _de : _en;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
