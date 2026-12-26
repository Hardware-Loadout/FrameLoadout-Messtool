using FrameLoadout.UI;
using Xunit;

namespace FrameLoadout.Tests;

/// <summary>Schloss im Overlay: Größe an den Ecken ziehen und Treffer auf dem Schloss.</summary>
public class OverlaySchlossTests
{
    // Ecken: 0 = oben links, 1 = oben rechts, 2 = unten links, 3 = unten rechts. Overlay 300 x 420 Bildpunkte.
    [Theory]
    [InlineData(3, 72, 0, 1.1)]     // rechte Ecke nach rechts: größer
    [InlineData(3, 0, 72, 1.1)]     // nach unten: genauso viel größer
    [InlineData(3, 36, 36, 1.1)]
    [InlineData(3, -72, 0, 0.9)]    // nach innen: kleiner
    [InlineData(0, -72, 0, 1.1)]    // linke obere Ecke nach außen (links): größer
    [InlineData(0, 0, -72, 1.1)]    // nach oben: größer
    [InlineData(1, 72, -72, 1.2)]   // rechts oben nach außen
    [InlineData(2, -72, 72, 1.2)]   // links unten nach außen
    [InlineData(3, 0, 0, 1.0)]
    public void Groesse_folgt_der_Ecke(int corner, int dx, int dy, double expected) =>
        Assert.Equal(expected, OverlayWindow.ScaleFromDrag(corner, dx, dy, 300, 420, 1.0), 3);

    [Theory]
    [InlineData(5000, OverlayWindow.MaxScale)]
    [InlineData(-5000, OverlayWindow.MinScale)]
    public void Groesse_bleibt_in_den_Grenzen(int dx, double expected) =>
        Assert.Equal(expected, OverlayWindow.ScaleFromDrag(3, dx, 0, 300, 420, 1.0));

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3070", "GeForce RTX 3070")]
    [InlineData("AMD Radeon RX 9070 XT · XFX", "Radeon RX 9070 XT · XFX")]
    [InlineData("MSI GeForce RTX 3070 GAMING X TRIO", "MSI GeForce RTX 3070 GAMING X TRIO")]
    [InlineData("Grafikkarte", "Grafikkarte")]
    public void Kartenname_passt_in_die_Kopfzeile(string name, string expected) =>
        Assert.Equal(expected, OverlayWindow.OverlayName(name));

    [Fact]
    public void Ohne_Fenstergroesse_aendert_sich_nichts() =>
        Assert.Equal(1.3, OverlayWindow.ScaleFromDrag(3, 50, 50, 0, 0, 1.3));

    [Theory]
    [InlineData(100, 50, true)]
    [InlineData(119, 67, true)]
    [InlineData(120, 60, false)]
    [InlineData(99, 60, false)]
    [InlineData(110, 68, false)]
    public void Nur_genau_auf_dem_Schloss_zaehlt_die_Maus(double x, double y, bool expected) =>
        Assert.Equal(expected, OverlayWindow.InsideLock(x, y, 100, 50, 120, 68));
}
