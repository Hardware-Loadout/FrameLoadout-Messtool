# Gegenprobe Frame Loadout ↔ MSI Afterburner

RTX 3070 MSI Gaming X Trio, Treiber 621.40, Cyberpunk 2077, 2560x1440, randloses Fenster.
Beide Programme gleichzeitig gestartet/gestoppt (Afterburner Num - / Num +, Frame Loadout Num \*).
Afterburner-Daten: `Benchmark.hml` (FPS) und
`HardwareMonitoring.hml` (Sensoren, Mittel über denselben Zeitraum).

## Ergebnis

| Lauf | | Afterburner | Frame Loadout | Abweichung | Ziel |
|---|---|---|---|---|---|
| **Benchmark 21:06** (Volllast) | Bilder / Dauer | 7856 / 88,563 s | 7857 / 88,577 s | 1 Bild | |
| | Ø FPS | 88,7 | 88,69 | **0,0 %** ✅ | < 2 % |
| | Ø GPU-Watt | 188,61 W | 189,83 W | **+0,6 %** ✅ | < 3 % |
| | Ø Temperatur | 57,5 °C | 58,1 °C | ✅ plausibel | |
| | Ø Kerntakt | 1684 MHz | 1683 MHz | ✅ | |
| | Ø GPU-Last | 83,0 % | 82,7 % | ✅ | |
| **Menü 20:58** (kurz) | Bilder / Dauer | 1423 / 5,938 s | 1422 / 5,929 s | 1 Bild | |
| | Ø FPS | 239,6 | 239,83 | **+0,1 %** ✅ | < 2 % |
| | Ø GPU-Watt | 106,66 W | 107,07 W | **+0,4 %** ✅ | < 3 % |
| | Temperatur / Takt | 48,9 °C / 1935 MHz | 49 °C / 1935 MHz | ✅ | |

**Fazit:** Beide Programme sehen dieselben Bilder (gleiche Anzahl, gleiche Dauer). FPS und Watt liegen
deutlich innerhalb der Ziele.

## Warum die Lows anders aussehen – und wie Afterburner rechnet

Benchmark 21:06, Afterburner: 1 % Low **58,4**, 0,1 % Low **10,0**, Min **64,6**, Max **135,1**.

Aus denselben Rohdaten (Frame-Loadout-CSV) nachgerechnet:

| Methode | 1 % Low | 0,1 % Low |
|---|---|---|
| Frame Loadout „low1/low01“ (Mittel der langsamsten 1 % / 0,1 % der **Bilder**) | 48,2 | 23,7 |
| Perzentil („p1/p01“) | 61,1 | 32,8 |
| **Integral: langsamste Bilder, bis 1 % / 0,1 % der Gesamt**zeit** erreicht sind; Frametime an dieser Grenze** | **58,5** | **10,0** |

Min/Max von Afterburner = FPS des langsamsten/schnellsten **1-Sekunden-Abschnitts** (nachgerechnet: 65 / 135).

→ Afterburner/RivaTuner verwenden die **Integral-Methode** (zeitgewichtet). Ein einzelner Ruckler
(hier ein 99,9-ms-Bild) bestimmt dadurch das 0,1 % Low komplett.
Die Unterschiede kommen also **nur von der Rechenweise**, nicht von der Messung.

## Ab Version 0.2.0: Hauptwerte wie Afterburner

Seit 0.2.0 sind `low1`, `low01`, `min`, `max` auf die Afterburner-Rechenweise umgestellt
(eigene Methoden zusätzlich gespeichert). Dieselben Rohdaten neu ausgewertet:

| Lauf | Wert | Afterburner | Frame Loadout 0.2.0 | Abweichung |
|---|---|---|---|---|
| Benchmark 21:06 | Ø FPS | 88,7 | 88,69 | 0,0 % |
| | 1 % Low | 58,4 | 58,45 | 0,1 % |
| | 0,1 % Low | 10,0 | 10,01 | 0,1 % |
| | Min / Max | 64,6 / 135,1 | 64,95 / 135,17 | 0,5 % / 0,1 % |
| Menü 20:58 | Ø FPS | 239,6 | 239,83 | 0,1 % |
| | 1 % Low | 198,7 | 198,10 | 0,3 % |
| | 0,1 % Low | 145,6 | 146,28 | 0,5 % |
| | Min / Max | 239,1 / 240,3 | 239,53 / 239,97 | 0,2 % / 0,1 % |

Rest-Abweichung: Afterburner misst die Zeit im Spiel, Frame Loadout über Windows. Jedes Bild weicht dadurch um
Bruchteile einer Millisekunde ab. Gleiche Bildanzahl, gleiche Rechenweise.

## Ab Version 0.5.0: Minimum/Maximum genau wie Afterburner

Bis 0.4.0 lag „Minimum“ bei jedem Lauf rund 0,4 FPS über Afterburner. Ursache: Afterburner nimmt kein festes
Sekunden-Raster, sondern ein **gleitendes 1-Sekunden-Fenster** (bei jedem Bild der FPS-Wert der letzten Sekunde).
Aus den Rohdaten nachgerechnet (`--gegenprobe`, alle drei Doppel-Messungen):

| Lauf | Wert | Afterburner | Frame Loadout 0.5.0 | Unterschied |
|---|---|---|---|---|
| Menü 20:58 (6 s) | Average | 239,6 | 239,83 | +0,23 |
| | Minimum / Maximum | 239,1 / 240,3 | 239,14 / 240,26 | +0,04 / −0,04 |
| | 1 % Low / 0,1 % Low | 198,7 / 145,6 | 198,10 / 146,28 | −0,60 / +0,68 |
| Benchmark 21:06 (89 s) | Average | 88,7 | 88,69 | −0,01 |
| | Minimum / Maximum | 64,6 / 135,1 | 64,64 / 135,18 | +0,04 / +0,08 |
| | 1 % Low / 0,1 % Low | 58,4 / 10,0 | 58,45 / 10,01 | +0,05 / +0,01 |
| Benchmark 21:22 (43 s) | Average | 77,0 | 77,01 | +0,01 |
| | Minimum / Maximum | 66,1 / 98,8 | 66,19 / 98,82 | +0,09 / +0,02 |
| | 1 % Low / 0,1 % Low | 61,3 / 38,5 | 61,25 / 38,74 | −0,05 / +0,24 |

Größter Unterschied über alle Läufe: Average 0,23 FPS (0,10 %), Minimum 0,09, Maximum 0,08,
1 % Low 0,60 (0,30 %), 0,1 % Low 0,68 (0,62 %). Die größten Reste stammen vom nur 6 Sekunden langen Menü-Lauf.

Diese Reste lassen sich nicht wegrechnen: Afterburner misst jedes Bild im Spiel, Frame Loadout über Windows.
Ein einzelnes Bild kann dadurch um Bruchteile einer Millisekunde anders lang sein, und das 0,1 % Low hängt
oft an genau einem Bild.

## Sensoren, Lauf 21:22 (43 s, Cyberpunk-Benchmark)

Afterburner-Mittel aus `HardwareMonitoring.hml` (88 Zeilen im selben Zeitraum) gegen Frame Loadout:

| Wert | Afterburner | Frame Loadout | Abweichung |
|---|---|---|---|
| GPU-Watt (Mittel) | 232,49 W | 232,24 W | −0,1 % |
| GPU-Watt (Spitze) | 237,27 W | 233,97 W | −1,4 % |
| GPU-Temperatur | 63,0 °C | 63,7 °C | +0,7 °C |
| GPU-Last | 98,1 % | 98,0 % | −0,1 % |
| Kerntakt | 1902 MHz | 1901 MHz | −0,1 % |
| Speichertakt (VRAM-Takt) | 7001 MHz | 7001 MHz | 0 |
| VRAM (Spitze) | 7417 MB | 7417 MB | 0 |
| Lüfter | 41,5 % / 1364 U/min | 41,2 % / 1364 U/min | 0 |
| CPU-Last | 40,1 % | 38,7 % | −1,4 Punkte |
| RAM (Spitze) | 24475 MB | 24479 MB | 0 |

## Version 0.6.1: Benchmark 17:30 (63 s) und Spannung

FPS aus beiden `Benchmark.hml` (gleichzeitig gemessen, Werkszustand):

| Wert | Afterburner | Frame Loadout | Unterschied |
|---|---|---|---|
| Bilder / Dauer | 4648 / 63,359 s | 4649 / 63,369 s | 1 Bild |
| Average | 73,3 | 73,4 | +0,1 |
| Minimum / Maximum | 63,2 / 97,7 | 63,2 / 97,8 | 0 / +0,1 |
| 1 % Low / 0,1 % Low | 53,0 / 41,3 | 53,0 / 41,6 | 0 / +0,3 |

Afterburner hatte bei diesem Lauf kein Sensor-Protokoll (`EnableLog=0`). Deshalb danach Direktvergleich mit
`FrameLoadout.exe --sensorvergleich 20/30`: liest jede Sekunde gleichzeitig Afterburners freigegebenen Speicher
(`MAHMSharedMemory`) und die eigenen Sensoren. Spiel lief (Last 36–40 %).

| Wert | Afterburner | Frame Loadout | Unterschied |
|---|---|---|---|
| Spannung (30 s, 756–762 mV) | 761,2 mV | 761,7 mV | +0,06 % |
| Spannung (20 s, 931–1081 mV) | 931 … 1081 mV | 931,3 … 1081,3 mV | jede Sekunde gleiche Stufe |
| Watt (20 s / 30 s) | 84,4 / 51,5 W | 84,3 / 51,4 W | −0,1 % / −0,2 % |
| Kerntakt | 1824,0 / 786,5 MHz | 1816,5 / 786,5 MHz | −0,4 % / 0 |
| Speichertakt | 7001 MHz | 7001 MHz | 0 |
| Temperatur | 45,3 / 41,1 °C | 45,6 / 41,5 °C | +0,3 / +0,4 °C |
| GPU-Last | 38,0 / 38,3 % | 38,0 / 37,8 % | 0 / −0,5 Punkte |

Spannung: Beide lesen dieselben 6,25-mV-Stufen. Afterburner zeigt sie abgeschnitten an (762,5 → „762“),
das Overlay von Frame Loadout macht es ab 0.6.1 genauso. Einzelne Takt-Ausreißer (z. B. 1935 / 1815 MHz)
kommen daher, dass beide Programme nicht im exakt selben Augenblick abfragen.

## RX 9070 XT (30.11.2026, Version 0.8.2)

XFX RX 9070 XT, Treiber 26.11.2, 60 Sekunden in Cyberpunk 2077, `FrameLoadout.exe --sensorvergleich 60`:

| Wert | Afterburner | Frame Loadout | Unterschied |
|---|---|---|---|
| Watt | 245,7 W | 245,3 W | −0,2 % |
| Spannung | 1062 mV | 1062 mV | 0 % |
| Grafiktakt | 3090 MHz | 3101 MHz | +0,4 % |
| Speichertakt | 2505 MHz | 2505 MHz | 0 % |
| Temperatur | 55,7 °C | 55,9 °C | +0,2 % |
| Auslastung | 93,2 % | 94,7 % | +1,6 % |
| VRAM | 8745 MB | 8745 MB | 0 % |
| Lüfter | 40,6 % / 1496 U/min | 40,9 % / 1503 U/min | +0,5 % |

## Assassin's Creed Shadows (04.12.2026): Prüf-Meldungen zählten mit

Das Spiel meldet pro Bild zusätzlich ein Present, das kein Bild bringt (DXGI_PRESENT_TEST). Frame Loadout zählte bis
dahin beide und zeigte ohne Frame Generation doppelt so viele FPS. Seitdem werden solche Meldungen ignoriert, und jede
Messung wird zusätzlich mit den Bildern verglichen, die beim Grafiktreiber ankommen.
