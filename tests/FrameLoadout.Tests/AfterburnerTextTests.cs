using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using FrameLoadout.Frames;
using FrameLoadout.Measurement;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>
/// Prüft den Ergebnistext im Format von MSI Afterburner ("Benchmark.hml").
/// Andere Programme lesen genau diesen Text ein – er darf sich nicht um ein Zeichen verschieben.
/// </summary>
public partial class AfterburnerTextTests
{
    private const string Rand = "                     "; // 21 Leerzeichen wie bei Afterburner

    // Dieselben Suchmuster, mit denen der Text eingelesen wird (siehe CrossCheck.ReadAfterburner).
    [GeneratedRegex(@"^(\d\d-\d\d-\d{4}, \d\d:\d\d:\d\d) (.+?) benchmark completed, (\d+) frames rendered in ([\d.]+) s")]
    private static partial Regex Kopfzeile();

    [GeneratedRegex(@"^\s*(Average|Minimum|Maximum|1% low|0\.1% low) framerate\s*:\s*([\d.]+)")]
    private static partial Regex Wertzeile();

    private static MeasurementResult Messung(double ms, int bilder, string programm = "Spiel.exe")
    {
        return new MeasurementResult
        {
            Start = new DateTime(2026, 11, 27, 20, 0, 0),
            DurationS = 10,
            ProcessName = programm,
            Frames = Enumerable.Range(0, bilder).Select(i => new FrameSample(i, ms)).ToList(),
        };
    }

    [Fact]
    public void Text_ist_Zeichen_fuer_Zeichen_wie_bei_Afterburner()
    {
        string text = MeasurementController.AfterburnerBlock(Messung(10, 1000));
        string erwartet =
            "27-11-2026, 20:00:10 Spiel.exe benchmark completed, 1000 frames rendered in 10.000 s\r\n" +
            Rand + "Average framerate  :  100.0 FPS\r\n" +
            Rand + "Minimum framerate  :  100.0 FPS\r\n" +
            Rand + "Maximum framerate  :  100.0 FPS\r\n" +
            Rand + "1% low framerate   :  100.0 FPS\r\n" +
            Rand + "0.1% low framerate :  100.0 FPS\r\n";
        Assert.Equal(erwartet, text);
    }

    [Fact]
    public void Watt_und_Spannung_kommen_als_Zusatzzeilen_dazu()
    {
        var r = Messung(10, 1000);
        r.File.Gpu.PowerAvgW = 200;
        r.File.Gpu.PowerMaxW = 250;
        r.File.Gpu.VoltAvgMv = 900;
        r.File.Gpu.VoltMaxMv = 950;
        string text = MeasurementController.AfterburnerBlock(r);
        Assert.EndsWith(
            Rand + "0.1% low framerate :  100.0 FPS\r\n" +
            Rand + "GPU power average  :  200.0 W\r\n" +
            Rand + "GPU power maximum  :  250.0 W\r\n" +
            Rand + "FPS per watt       :  0.500\r\n" +
            Rand + "GPU voltage average:  900.0 mV\r\n" +
            Rand + "GPU voltage maximum:  950.0 mV\r\n", text);
    }

    [Fact]
    public void Ohne_Wattwert_gibt_es_keine_Zusatzzeilen()
    {
        string text = MeasurementController.AfterburnerBlock(Messung(10, 1000));
        Assert.DoesNotContain("GPU power", text);
        Assert.DoesNotContain("FPS per watt", text);
        Assert.DoesNotContain("GPU voltage", text);
    }

    [Fact]
    public void Zahlen_haben_immer_einen_Punkt_auch_auf_deutschem_Windows()
    {
        var vorher = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            string text = MeasurementController.AfterburnerBlock(Messung(7.3, 2000));
            Assert.DoesNotContain(",", text.Substring(text.IndexOf('\n'))); // nur die Kopfzeile hat ein Komma (nach dem Datum)
            Assert.Contains("Average framerate  :  137.0 FPS", text);       // 1000 / 7,3 = 136,99
        }
        finally
        {
            CultureInfo.CurrentCulture = vorher;
        }
    }

    [Fact]
    public void Die_Werte_lassen_sich_wieder_herauslesen()
    {
        Regex kopf = Kopfzeile(), wert = Wertzeile();
        string[] zeilen = MeasurementController.AfterburnerBlock(Messung(8, 5000)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        var k = kopf.Match(zeilen[0]);
        Assert.True(k.Success);
        Assert.Equal("Spiel.exe", k.Groups[2].Value);
        Assert.Equal("5000", k.Groups[3].Value);
        Assert.Equal("40.000", k.Groups[4].Value);

        var gelesen = zeilen.Skip(1).Select(z => wert.Match(z)).Where(m => m.Success)
            .ToDictionary(m => m.Groups[1].Value, m => double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        Assert.Equal(5, gelesen.Count);
        Assert.All(gelesen.Values, v => Assert.Equal(125.0, v)); // 1000 / 8 ms
    }

    [Fact]
    public void Ohne_Programmname_steht_unbekannt_im_Text()
    {
        string text = MeasurementController.AfterburnerBlock(Messung(10, 1000, ""));
        Assert.Contains(" unbekannt.exe benchmark completed", text);
    }

    [Fact]
    public void Ohne_Bilder_bleibt_der_Text_leer()
    {
        Assert.Equal("", MeasurementController.AfterburnerBlock(Messung(10, 0)));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3070", "RTX 3070")]
    [InlineData("AMD Radeon RX 7800 XT", "RX 7800 XT")]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", "Arc(TM) A770 Graphics")]
    [InlineData("Unbekannte Karte", "Unbekannte Karte")]
    public void Kurzer_Kartenname_fuer_den_Dateinamen(string lang, string kurz)
    {
        Assert.Equal(kurz, MeasurementController.ShortGpuName(lang));
    }
}
