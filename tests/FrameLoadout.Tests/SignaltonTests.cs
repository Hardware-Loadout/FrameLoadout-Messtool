using System;
using System.Text;
using FrameLoadout.UI;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Prüft die selbst berechneten Signaltöne: gültige WAV-Daten, richtige Länge, kein Knacken an den Rändern.</summary>
public class SignaltonTests
{
    [Fact]
    public void Ton_ist_eine_gueltige_WAV_Datei_mit_der_richtigen_Laenge()
    {
        byte[] wav = Tones.BuildWav((660, 100), (880, 100)); // 0,2 Sekunden
        int abtastwerte = 44100 * 200 / 1000;
        Assert.Equal(44 + abtastwerte * 2, wav.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVEfmt ", Encoding.ASCII.GetString(wav, 8, 8));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 20));      // unkomprimiert
        Assert.Equal(1, BitConverter.ToInt16(wav, 22));      // Mono
        Assert.Equal(44100, BitConverter.ToInt32(wav, 24));
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));
        Assert.Equal(abtastwerte * 2, BitConverter.ToInt32(wav, 40));
    }

    [Fact]
    public void Ton_beginnt_und_endet_leise_und_ist_nie_zu_laut()
    {
        byte[] wav = Tones.BuildWav((440, 120));
        int anzahl = (wav.Length - 44) / 2;
        short erster = BitConverter.ToInt16(wav, 44), letzter = BitConverter.ToInt16(wav, 44 + (anzahl - 1) * 2);
        Assert.Equal(0, erster);
        Assert.Equal(0, letzter);

        int lautester = 0;
        for (int i = 0; i < anzahl; i++) lautester = Math.Max(lautester, Math.Abs((int)BitConverter.ToInt16(wav, 44 + i * 2)));
        Assert.InRange(lautester, short.MaxValue / 10, short.MaxValue / 3); // hörbar, aber deutlich unter Vollausschlag
    }

    [Fact]
    public void Pause_ist_wirklich_still()
    {
        byte[] wav = Tones.BuildWav((0, 50));
        for (int i = 44; i < wav.Length; i++) Assert.Equal(0, wav[i]);
    }

    [Fact]
    public void Signaltoene_sind_in_neuen_Einstellungen_an_und_lassen_sich_abschalten()
    {
        Assert.True(new AppSettings().Signaltoene);
        var s = new AppSettings { Signaltoene = false };
        s.Sanitize();
        Assert.False(s.Signaltoene);
    }
}
