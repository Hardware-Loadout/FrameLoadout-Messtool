# Frame Loadout – Dateiformat (Version 2)

**Version 2 (ab Programmversion 0.2.0):** `low1`, `low01`, `min`, `max` werden genau wie bei
MSI Afterburner / RivaTuner berechnet (damit sie zu älteren Afterburner-Messungen passen).
Die eigenen Rechenweisen stehen zusätzlich in `low1FrameAvg`, `low01FrameAvg`, `p1`, `p01`, `minFrame`, `maxFrame`.
Dateien mit `formatVersion: 1` (nur Testdateien vom 26.11.2026) hatten in `low1/low01/min/max` noch die eigenen Methoden.

Pro Messung entstehen drei Dateien mit gleichem Namensanfang:

```
JJJJ-MM-TT_HH-MM-SS_<Karte>_<Spiel>.txt          alle Werte gut lesbar
JJJJ-MM-TT_HH-MM-SS_<Karte>_<Spiel>.json         Zusammenfassung
JJJJ-MM-TT_HH-MM-SS_<Karte>_<Spiel>_frames.csv   Rohdaten
```

`<Karte>` ist der Kartenname ohne Herstellerpräfix, Leerzeichen durch `-` ersetzt (z. B. `RTX-3070`, `RX-9070-XT`).
`<Spiel>` ist der Name der gemessenen .exe ohne Endung (z. B. `Cyberpunk2077`), `unbekannt` falls kein Spiel erkannt wurde.

JSON und CSV sind UTF-8 (ohne BOM). Zahlen verwenden **Punkt** als Dezimaltrennzeichen.

Zusätzlich (ab 0.2.1) wird jedes Ergebnis an `Benchmark.hml` im Messordner **angehängt**, im exakt gleichen
Textformat wie MSI Afterburner (eine Nachkommastelle, Punkt als Dezimaltrennzeichen, Zeitpunkt = Messende).
Programme, die Afterburner-Texte einlesen, können sie direkt verwenden:

```
26-11-2026, 21:07:50 Cyberpunk2077.exe benchmark completed, 7857 frames rendered in 88.587 s
                     Average framerate  :   88.7 FPS
                     Minimum framerate  :   65.0 FPS
                     Maximum framerate  :  135.2 FPS
                     1% low framerate   :   58.5 FPS
                     0.1% low framerate :   10.0 FPS
                     GPU power average  :  231.6 W
                     GPU power maximum  :  234.3 W
                     FPS per watt       :  0.383
                     GPU voltage average: 1065.3 mV
                     GPU voltage maximum: 1068.8 mV
```

**Ab 0.6.1:** Unter den fünf Afterburner-Zeilen folgen **Zusatzzeilen von Frame Loadout**
(gibt es bei Afterburner nicht). Die FPS-Zeilen bleiben unverändert.

| Zeile | Wert | Herkunft |
|---|---|---|
| `GPU power average  :  …  W` | eine Nachkommastelle | `gpu.powerAvgW` |
| `GPU power maximum  :  …  W` | eine Nachkommastelle | `gpu.powerMaxW` (fehlt, wenn nicht verfügbar) |
| `FPS per watt       :  …` | drei Nachkommastellen | Average FPS ÷ `gpu.powerAvgW` |
| `GPU voltage average:  …  mV` | eine Nachkommastelle | `gpu.voltAvgMv` |
| `GPU voltage maximum:  …  mV` | eine Nachkommastelle | `gpu.voltMaxMv` |

Fehlt die Leistungsmessung, fehlen die drei Watt-Zeilen; fehlt die Spannung, fehlen die zwei Volt-Zeilen.
Ein Einleser soll alle Zusatzzeilen daher als **optional** behandeln; alte Afterburner-Texte haben sie nie.

**Sprache (ab 0.9.0):** Feldnamen, Spaltennamen, Zahlenformat und der Afterburner-Block sind in beiden Sprachen gleich.
Nur Texte für Menschen folgen der eingestellten Sprache: die `.txt`-Datei, `warnings` und die Auswahlwerte in `userInfo`
(z. B. `"Werkszustand"` oder `"Stock"`, `"Aus"` oder `"Off"`, `"DLSS Qualität"` oder `"DLSS Quality"`).

Feldnamen sind **stabil**. Neue Felder können in späteren Versionen dazukommen. Bestehende werden nicht
umbenannt. Bei inkompatiblen Änderungen wird `formatVersion` erhöht. Felder, die nicht verfügbar sind,
haben den Wert `null` (sie fehlen nie).

---

## JSON-Zusammenfassung

| Feld | Typ | Einheit | Bedeutung |
|---|---|---|---|
| `formatVersion` | Zahl | – | Version dieses Formats, aktuell `2` |
| `lowMethod` | Text | – | Rechenweise der Hauptwerte `low1/low01/min/max`, aktuell `"afterburner"` |
| `program` | Text | – | immer `"Frame Loadout"` |
| `programVersion` | Text | – | Programmversion, z. B. `"0.1.0"` |
| `date` | Text | – | Startdatum `JJJJ-MM-TT` (Ortszeit) |
| `startTime` | Text | – | Startzeit `HH:MM:SS` (Ortszeit) |
| `startIso` | Text | – | Start als ISO 8601 mit Zeitzone |
| `durationS` | Zahl | s | Dauer der Messung |
| **`hardware`** | Objekt | | |
| `hardware.gpu` | Text | – | voller Grafikkartenname, z. B. `"NVIDIA GeForce RTX 3070"` |
| `hardware.gpuVendor` | Text | – | `"NVIDIA"`, `"AMD"` oder leer |
| `hardware.gpuDriver` | Text/null | – | Treiberversion (NVIDIA z. B. `"621.40"`, AMD Adrenalin-Version) |
| `hardware.vramTotalMb` | Zahl/null | MB | Grafikspeicher gesamt |
| `hardware.gpuBoardPartner` | Text/null | – | Kartenhersteller, z. B. `MSI`, `ASUS`, `Sapphire`; `NVIDIA`/`AMD`/`Intel` = Founders/Referenzkarte. Ab 0.8.1, null wenn unbekannt |
| `hardware.gpuPciId` | Text/null | – | Chip-Kennung `Hersteller:Chip`, z. B. `10DE:2484` (RTX 3070). Ab 0.8.1 |
| `hardware.gpuSubsystemId` | Text/null | – | Kartenhersteller und Modellnummer, z. B. `1462:3903` (MSI RTX 3070 Gaming X Trio). Je Kartenmodell eindeutig. Ab 0.8.1 |
| `hardware.gpuBoardName` | Text/null | – | Genauer Kartenname, z. B. `MSI GeForce RTX™ 3070 GAMING X TRIO`. Nur wenn der Nutzer ihn in den Einstellungen eingetragen hat, sonst null. Ab 0.8.1 |
| `hardware.cpu` | Text | – | Prozessorname |
| `hardware.ramTotalMb` | Zahl/null | MB | Arbeitsspeicher gesamt |
| **`process`** | Objekt | | |
| `process.name` | Text | – | gemessene .exe, z. B. `"Cyberpunk2077.exe"` (leer = nichts erkannt) |
| `process.productName` | Text/null | – | Produktname aus den Dateieigenschaften der .exe (sonst Dateibeschreibung), z. B. `"RESIDENT EVIL requiem"`. Nur ein Hinweis. Ab 0.8.1, höchstens 150 Zeichen |
| `process.windowTitle` | Text/null | – | Fenstertitel des Spiels beim Stopp. Nur ein Hinweis. Ab 0.8.1, höchstens 150 Zeichen |
| `process.pid` | Zahl | – | Prozessnummer (0 = nichts erkannt) |
| `process.frameSource` | Text | – | Bildquelle: `DXGI` (DirectX 10–12), `D3D9`, `DxgKrnl-…` (Vulkan/OpenGL über den Grafikkern) |
| **`userInfo`** | Objekt/null | | Angaben aus dem Fenster nach der Messung. `null` = übersprungen |
| `userInfo.game` | Text/null | – | Spiel |
| `userInfo.resolution` | Text/null | – | Auflösung, z. B. `"2560x1440"` |
| `userInfo.preset` | Text/null | – | Grafik-Preset |
| `userInfo.upscaling` | Text/null | – | z. B. `"DLSS Qualität"` |
| `userInfo.frameGeneration` | Text/null | – | `"Aus"`, `"2x"`, `"3x"`, `"4x"` |
| `userInfo.frameGenerationTool` | Text/null | – | `"DLSS"`, `"MFG Unlocker"`, `"XeMFG"`, `"Game Frame"` … (null wenn FG aus) |
| `userInfo.state` | Text/null | – | `"Werkszustand"`, `"OC"`, `"Undervolting"` |
| `userInfo.note` | Text/null | – | freie Notiz |
| **`fps`** | Objekt | | |
| `fps.displayed` | Objekt | | Werte der angezeigten Bilder (siehe unten) |
| `fps.rendered` | Objekt/null | | gerenderte Basis-Bilder bei Frame Generation, aktuell immer `null` |
| `fps.renderedAvailable` | bool | – | `true`, wenn `fps.rendered` gefüllt ist |
| `fps.*.frames` | Zahl | – | Anzahl Bilder |
| `fps.*.avg` | Zahl/null | FPS | Durchschnitt = Bilder ÷ Summe der Frametimes (wie Afterburner) |
| `fps.*.min` | Zahl/null | FPS | **wie Afterburner:** kleinster Wert eines gleitenden 1-Sekunden-Fensters (bei jedem Bild der FPS-Wert der zurückliegenden Sekunde). `null` bei Messung < 1 s |
| `fps.*.max` | Zahl/null | FPS | **wie Afterburner:** größter Wert desselben Fensters |
| `fps.*.low1` | Zahl/null | FPS | **1 % Low wie Afterburner:** langsamste Bilder aufsummieren, bis 1 % der Gesamtzeit erreicht ist; 1000 ÷ Frametime des Grenzbildes |
| `fps.*.low01` | Zahl/null | FPS | **0,1 % Low wie Afterburner:** dasselbe mit 0,1 % der Gesamtzeit |
| `fps.*.low1FrameAvg` | Zahl/null | FPS | Zusatz: Mittel der langsamsten 1 % der Bilder |
| `fps.*.low01FrameAvg` | Zahl/null | FPS | Zusatz: Mittel der langsamsten 0,1 % der Bilder |
| `fps.*.p1` | Zahl/null | FPS | Zusatz: 1000 ÷ 99. Perzentil der Frametime |
| `fps.*.p01` | Zahl/null | FPS | Zusatz: 1000 ÷ 99,9. Perzentil der Frametime |
| `fps.*.minFrame` | Zahl/null | FPS | Zusatz: aus der längsten einzelnen Frametime |
| `fps.*.maxFrame` | Zahl/null | FPS | Zusatz: aus der kürzesten einzelnen Frametime |
| **`frametime`** | Objekt | | |
| `frametime.avgMs` | Zahl/null | ms | durchschnittliche Frametime |
| `frametime.p99Ms` | Zahl/null | ms | 99. Perzentil (Rang-Methode) |
| `frametime.p999Ms` | Zahl/null | ms | 99,9. Perzentil (Rang-Methode) |
| `frametime.maxMs` | Zahl/null | ms | längste Frametime |
| **`gpu`** | Objekt | | Mittel/Maximum über alle Sensorabfragen der Messung |
| `gpu.powerAvgW` / `gpu.powerMaxW` | Zahl/null | W | Leistungsaufnahme der Karte |
| `gpu.tempAvgC` / `gpu.tempMaxC` | Zahl/null | °C | GPU-Temperatur |
| `gpu.coreClockAvgMhz` | Zahl/null | MHz | Grafiktakt |
| `gpu.memClockAvgMhz` | Zahl/null | MHz | Speichertakt (wie vom Treiber gemeldet) |
| `gpu.loadAvgPct` | Zahl/null | % | GPU-Auslastung |
| `gpu.vramMaxMb` | Zahl/null | MB | höchste VRAM-Belegung |
| `gpu.fanAvgPct` / `gpu.fanAvgRpm` | Zahl/null | % / U/min | Lüfter |
| `gpu.voltAvgMv` / `gpu.voltMaxMv` | Zahl/null | mV | GPU-Kernspannung (ab 0.6.1). NVIDIA über nvapi64.dll des Treibers, AMD über ADL |
| **`cpu`** | Objekt | | |
| `cpu.tempAvgC` / `cpu.tempMaxC` | Zahl/null | °C | aktuell immer `null` (braucht Treiber) |
| `cpu.powerAvgW` | Zahl/null | W | CPU-Paketleistung über die Windows-Energiemessung (ab 0.7.3), sonst `null` |
| `cpu.loadAvgPct` | Zahl/null | % | CPU-Auslastung gesamt |
| **`system`** | Objekt | | |
| `system.ramMaxMb` | Zahl/null | MB | höchste RAM-Belegung |
| `fpsPerWatt` | Zahl/null | FPS/W | `fps.displayed.avg` ÷ `gpu.powerAvgW` |
| `sensors.intervalMs` | Zahl | ms | Abstand der Sensorabfragen |
| `sensors.samples` | Zahl | – | Anzahl Sensorabfragen in der Messung |
| `csvFile` | Text | – | Dateiname der zugehörigen CSV |
| `warnings` | Liste Text | – | Hinweise, z. B. „Keine Bilder erfasst“, „Zählung unsicher“ oder ein Stillstand über 1 s. Leer = alles in Ordnung |

### Beispiel

```json
{
  "formatVersion": 2,
  "lowMethod": "afterburner",
  "program": "Frame Loadout",
  "programVersion": "0.2.0",
  "date": "2026-11-26",
  "startTime": "20:48:03",
  "startIso": "2026-11-26T20:48:03+01:00",
  "durationS": 60.012,
  "hardware": {
    "gpu": "NVIDIA GeForce RTX 3070",
    "gpuVendor": "NVIDIA",
    "gpuDriver": "621.40",
    "vramTotalMb": 8192,
    "gpuBoardPartner": "MSI",
    "gpuPciId": "10DE:2484",
    "gpuSubsystemId": "1462:3903",
    "cpu": "12th Gen Intel(R) Core(TM) i9-12900KF",
    "ramTotalMb": 48965
  },
  "process": { "name": "Cyberpunk2077.exe", "pid": 5604, "frameSource": "DXGI" },
  "userInfo": {
    "game": "Cyberpunk 2077",
    "resolution": "2560x1440",
    "preset": "Ultra",
    "upscaling": "DLSS Qualität",
    "frameGeneration": "Aus",
    "frameGenerationTool": null,
    "state": "Werkszustand",
    "note": "Eingebauter Benchmark"
  },
  "fps": {
    "displayed": {
      "frames": 4932, "avg": 82.17, "min": 71.4, "max": 98.2, "low1": 64.9, "low01": 50.1,
      "low1FrameAvg": 61.2, "low01FrameAvg": 47.8, "p1": 66.1, "p01": 55.0, "minFrame": 41.3, "maxFrame": 118.2
    },
    "rendered": null,
    "renderedAvailable": false
  },
  "frametime": { "avgMs": 12.17, "p99Ms": 15.13, "p999Ms": 18.18, "maxMs": 24.21 },
  "gpu": {
    "powerAvgW": 219.4, "powerMaxW": 228.1, "tempAvgC": 66.2, "tempMaxC": 68,
    "coreClockAvgMhz": 1905, "memClockAvgMhz": 7001, "loadAvgPct": 97.8,
    "vramMaxMb": 7420, "fanAvgPct": 55, "fanAvgRpm": 1660
  },
  "cpu": { "tempAvgC": null, "tempMaxC": null, "powerAvgW": null, "loadAvgPct": 24.6 },
  "system": { "ramMaxMb": 18210 },
  "fpsPerWatt": 0.375,
  "sensors": { "intervalMs": 500, "samples": 120 },
  "csvFile": "2026-11-26_20-48-03_RTX-3070_Cyberpunk2077_frames.csv",
  "warnings": []
}
```
(Werte im Beispiel sind zur Veranschaulichung, keine echte Messung.)

---

## CSV-Rohdaten

Trennzeichen Komma, Dezimalpunkt, erste Zeile = Spaltennamen. Zeilen sind zeitlich sortiert.
Spalte `typ` sagt, was die Zeile enthält:

- `F` = ein Bild (Frame): `zeit_s`, `frametime_ms`, `quelle` gefüllt, Sensorspalten leer
- `S` = eine Sensorabfrage: `zeit_s` und Sensorspalten gefüllt, `frametime_ms`/`quelle` leer

| Spalte | Einheit | Bedeutung |
|---|---|---|
| `typ` | – | `F` oder `S` |
| `zeit_s` | s | Zeit seit Messbeginn (bei `F`: Zeitpunkt des Present) |
| `frametime_ms` | ms | Abstand zum vorherigen Bild |
| `quelle` | – | Bildquelle (`DXGI`, `D3D9`, `DxgKrnl-…`), aktuell Frame-Typ „angezeigt“ |
| `gpu_temp_c` | °C | GPU-Temperatur |
| `gpu_last_pct` | % | GPU-Auslastung |
| `gpu_watt` | W | GPU-Leistungsaufnahme |
| `gpu_takt_mhz` | MHz | Grafiktakt |
| `speicher_takt_mhz` | MHz | Speichertakt |
| `vram_mb` | MB | VRAM-Belegung |
| `luefter_pct` | % | Lüfter |
| `luefter_upm` | U/min | Lüfter-Drehzahl |
| `cpu_temp_c` | °C | leer (nicht verfügbar) |
| `cpu_last_pct` | % | CPU-Auslastung |
| `cpu_watt` | W | CPU-Leistung über die Windows-Energiemessung (ab 0.7.3), sonst leer |
| `ram_mb` | MB | RAM-Belegung |
| `gpu_spannung_mv` | mV | GPU-Kernspannung (ab 0.6.1, letzte Spalte; ältere Dateien haben sie nicht) |

Leere Felder = nicht verfügbar. Die Summe aller `frametime_ms` entspricht ungefähr `durationS × 1000`.

```
typ,zeit_s,frametime_ms,quelle,gpu_temp_c,gpu_last_pct,gpu_watt,gpu_takt_mhz,speicher_takt_mhz,vram_mb,luefter_pct,luefter_upm,cpu_temp_c,cpu_last_pct,cpu_watt,ram_mb,gpu_spannung_mv
F,0.004585,12.1594,DXGI,,,,,,,,,,,,,
S,0.014847,,,66,98,219.327,1905,7001,7410,55,1650,,24.5,78.2,18120,1050
F,0.016744,12.1591,DXGI,,,,,,,,,,,,,
```
