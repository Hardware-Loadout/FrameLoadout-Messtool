# Frame Loadout – Anleitung

[English](README.md) · **Deutsch**

![Hauptfenster mit Beispielwerten](docs/de/hauptfenster.png)

Frame Loadout misst FPS, Frametimes und die Werte der Grafikkarte (Watt, Temperatur, Takt …)
und schreibt **pro Messung eine Datei mit allem**. Gerechnet wird wie bei MSI Afterburner / RivaTuner.

- **Eine Datei:** `FrameLoadout.exe` (Doppelklick genügt), Download unter [Releases](../../releases)
- **Keine Fremdprogramme, keine Fremdpakete:** nur Windows selbst und die Schnittstellen, die der
  NVIDIA- bzw. AMD-Treiber ohnehin mitbringt.
- **Nichts ins Spiel eingeschleust:** kein Eingriff in den Spielprozess. Das Overlay ist ein eigenes Fenster.
- **Keine Administratorrechte nötig.** Voraussetzung: Dein Windows-Benutzer ist in der Gruppe
  „Leistungsprotokollbenutzer“. Fehlt das, zeigt das Fenster oben den Knopf **„Berechtigung einrichten“**:
  Windows fragt einmal nach Administratorrechten, dann trägt Frame Loadout den Benutzer selbst ein
  (über die feste Gruppenkennung S-1-5-32-559, klappt auf deutschem und englischem Windows). Wirksam ab dem nächsten
  Ab- und Anmelden; bis dahin bietet Frame Loadout einen Neustart als Administrator an.
  Der Eintrag bleibt bestehen, auch wenn du Frame Loadout löschst. Rückgängig machst du ihn in einer PowerShell mit
  Administratorrechten: `Remove-LocalGroupMember -SID "S-1-5-32-559" -Member "DeinBenutzername"`.
- **Nichts wird verschickt.** Einstellungen, Protokoll und Messungen liegen nur neben der `.exe`. Bevor du eine `.json`
  weitergibst: Darin steht auch der Fenstertitel des Spiels.
- **Deutsch und Englisch** (ab 0.9.0): Das Programm richtet sich nach Windows. Umstellen kannst du es unter
  **Einstellungen → Sprache / Language**, ohne Neustart.

<sub>Die Programmfenster auf dieser Seite zeigen Beispielwerte.</sub>

## Warum es das gibt

Ich teste Grafikkarten für meinen Kanal [Hardware Loadout](https://hardwareloadout.at) und baue sie ständig um. Mit MSI
Afterburner und RivaTuner musste ich nach jedem Kartenwechsel den Kartennamen im Overlay von Hand ändern. Die FPS landeten in
einer Datei, die Watt in einer anderen. Ich wollte ein Programm, das die Karte selbst erkennt und alles in ein Ergebnis schreibt.

## Eine Messung, alles beisammen

| Während der Messung | Nach dem Stoppen |
|---|---|
| ![Messung läuft](docs/de/messung-laeuft.png) | ![Ergebnisfenster](docs/de/ergebnis.png) |

## Das Overlay gehört dorthin, wo du es willst

Normalerweise ist das Overlay gesperrt und Klicks gehen hindurch ans Spiel. Ein Klick auf das kleine **Schloss** oben rechts
entsperrt es: überall anfassen und verschieben (auch auf einen anderen Bildschirm), an den Ecken größer oder kleiner ziehen
und oben mit dem Regler die Deckkraft einstellen. Noch ein Klick auf das Schloss, und es bleibt so. Neun feste Plätze gibt es
zusätzlich in den Einstellungen.

![Plätze des Overlays](docs/overlay-platz.svg)

| Gesperrt | Entsperrt | Hintergrund 0 % |
|---|---|---|
| ![Overlay gesperrt](docs/de/overlay.png) | ![Overlay entsperrt mit Griffen und Regler](docs/de/overlay-entsperrt.png) | ![Overlay mit durchsichtigem Hintergrund](docs/de/overlay-durchsichtig.png) |

## Unterschied zu MSI Afterburner

Afterburner ist ein starkes Programm und kann weit mehr als messen. Durchschnitt, Min, Max und Lows werden gleich berechnet.

| | MSI Afterburner + RivaTuner | Frame Loadout |
|---|---|---|
| Durchschnitt, Min, Max, 1 % und 0,1 % Low | ✅ | ✅ gleiche Rechenweise |
| Wo werden die Bilder gezählt? | im Spiel (eingeklinkt) | außerhalb, über Windows (ETW) |
| Programme | zwei | eine `.exe`, nichts zu installieren |
| FPS und Grafikkarten-Werte einer Messung | getrennte Dateien | zusammen |
| Jedes einzelne Bild im Benchmark-Ergebnis | – | ✅ CSV |
| FPS pro Watt | – | ✅ |
| Gegenprobe der Bildzählung | – | ✅ |
| Overlay im exklusiven Vollbild | ✅ | – randlos verwenden |
| CPU-Temperatur | ✅ | – bräuchte einen Kernel-Treiber |
| Übertakten und Lüfterkurven | ✅ | – |
| Frei gestaltbares Overlay | ✅ | Platz, Größe, Deckkraft, Farbe |
| Quelltext | geschlossen | offen |

## Was getestet ist

Beide Programme liefen gleichzeitig, Spiel Cyberpunk 2077. Mehr dazu in [Gegenprobe.md](Gegenprobe.md).

| | Afterburner | Frame Loadout |
|---|---|---|
| RTX 3070, 63 s: FPS im Schnitt | 73,3 | 73,4 |
| RTX 3070, 63 s: 1 % Low / 0,1 % Low | 53,0 / 41,3 | 53,0 / 41,6 |
| RTX 3070, 43 s: Watt | 232,5 W | 232,2 W |
| RX 9070 XT, 60 s: Watt | 245,7 W | 245,3 W |
| RX 9070 XT, 60 s: Spannung | 1062 mV | 1062 mV |
| RX 9070 XT, 60 s: Grafikspeicher | 8745 MB | 8745 MB |

- **Karten:** MSI RTX 3070 Gaming X Trio, XFX RX 9070 XT
- **Spiele:** Cyberpunk 2077, Resident Evil Requiem, Assassin's Creed Shadows, Rocket League, Crimson Desert
- **Gleich viele Bilder wie beim Grafiktreiber:** Cyberpunk 2077, Assassin's Creed Shadows (mit und ohne FSR Frame
  Generation), Crimson Desert und ein 32-Bit-Testfenster (DirectX 11 mit VSync)
- **Automatische Tests** für Rechnung, Dateiformate, Einstellungen, Gegenprobe und beide Sprachen

**Noch nicht getestet:** andere Karten, Windows 10, Vulkan- und OpenGL-Spiele, CPU-Watt bei AMD-Prozessoren.
Rückmeldungen sind willkommen.

---

## Starten

1. ZIP entpacken und `FrameLoadout.exe` doppelklicken. Windows warnt evtl., weil das Programm nicht signiert ist.
   Versionen nach 0.9.1 baut GitHub direkt aus diesem Quelltext. Mit `gh attestation verify` lässt sich das nachprüfen,
   der Befehl steht in der [README](README.md#check-the-download).
2. Es öffnet sich das Hauptfenster: Live-Werte in der Mitte, rechts die letzten Messungen („Öffnen“ zeigt die
   Textdatei, „Kopieren“ legt die Werte in die Zwischenablage), links Overlay, Statusfenster und Einstellungen.
3. Minimieren schickt das Programm in den **Infobereich der Taskleiste** (unten rechts, Programmsymbol).
   Dort per Rechtsklick: Frame Loadout, Overlay, Messung, Messordner, Beenden.
   Schließen fragt nach: „Ja“ beendet, „Nein“ versteckt nur das Fenster (Messen und Tasten laufen weiter).

Die Grafikkarte wird bei jedem Start automatisch erkannt. Nach einem Kartenwechsel
musst du nichts umstellen.

## Tasten

| Taste | Funktion |
|---|---|
| **Num /** (Ziffernblock, Geteilt) | Overlay ein/aus |
| **Num \*** (Ziffernblock, Mal) | Messung starten / stoppen |

Beide Tasten kannst du unter **Einstellungen** ändern (ins Feld klicken, neue Taste drücken).

Manche Spiele (z. B. Resident Evil Requiem) schalten die normalen Windows-Tastenkürzel ab. Ab 0.8.1 fragt
Frame Loadout die Tasten deshalb zusätzlich alle 15 ms selbst ab – wie Afterburner. Ins Spiel wird dabei nichts
eingeschleust. Läuft ein Spiel **als Administrator**, muss auch Frame Loadout als Administrator laufen.
Optional: **feste Messdauer** (z. B. 60 s), dann stoppt die Messung von selbst.

## Bildmodus im Spiel

Das Overlay ist ein eigenes Fenster, das über dem Spiel liegt. Darum gilt:

- **Randloses Fenster (Borderless)** → Overlay sichtbar ✅ (empfohlen)
- **Fenstermodus** → Overlay sichtbar ✅
- **Vollbild (exklusiv)** → Overlay kann **unsichtbar** sein. Bei vielen DirectX-12-Spielen ist „Vollbild“
  in Wahrheit trotzdem randlos (Windows-Vollbildoptimierung), dann geht es. Das muss pro Spiel getestet werden.

**Wichtig:** Die **Messung selbst funktioniert in jedem Bildmodus**, auch wenn das Overlay nicht zu sehen ist.

## Wo liegen die Dateien?

Im Ordner `Messungen\` neben der .exe (in den Einstellungen änderbar). Lässt sich dort nicht speichern, landet die Messung
in `Dokumente\Frame Loadout\Messungen` und steht trotzdem in der Liste. Pro Messung:

- `JJJJ-MM-TT_HH-MM-SS_<Karte>_<Spiel>.txt`: **alle Werte gut lesbar** (FPS, Lows, Watt, Temperatur, Takt, deine Angaben)
  und unten der Block im Afterburner-Format. Einfach per Doppelklick öffnen. (ab 0.6.0)
- `JJJJ-MM-TT_HH-MM-SS_<Karte>_<Spiel>.json`: Zusammenfassung (FPS, Lows, Watt, Temperatur, Takt, FPS pro Watt, deine Angaben)
- `…_frames.csv`: Rohdaten, jedes einzelne Bild plus jede Sensorabfrage (zum Nachprüfen)

Zusätzlich hängt Frame Loadout jedes Ergebnis an **`Benchmark.hml`** im Messordner an, im **exakt gleichen
Textformat wie MSI Afterburner**.

Das genaue Dateiformat steht in `FORMAT.md`.

### Ergebnis weitergeben

Im Ergebnisfenster nach der Messung auf **„Ergebnis kopieren“** klicken, oder später bei der Messung im Hauptfenster auf
**„Kopieren“**. Das kopiert den Lauf im
Afterburner-Textformat (Average, Minimum, 1 % Low, 0,1 % Low mit einer Nachkommastelle) – zum Einfügen
überall dort, wo bisher Afterburner-Ergebnisse eingefügt wurden.
Oder `Benchmark.hml` im Messordner öffnen und die gewünschten Läufe markieren und kopieren.

### Angaben zur Messung

Nach dem Stopp erscheint ein Fenster mit dem Ergebnis. Dort kannst du optional Spiel, Auflösung,
Preset, Upscaling, Frame Generation, Zustand (Werkszustand/OC/UV) und eine Notiz eintragen.
„Überspringen“ speichert ohne Angaben. Deine letzten Angaben werden beim nächsten Mal vorausgefüllt.

- **Spiel:** Beim ersten Mal steht der Name der Programmdatei da (z. B. „re9“). Trag einmal den richtigen Namen ein
  (z. B. „Resident Evil - Requiem“) – das Programm merkt ihn sich für genau dieses Spiel.
  Gemerkt wird über Dateiname **und** Produktname der Spieldatei, damit Spiele mit gleich heißender Datei
  (Game.exe, …-Shipping.exe) nicht verwechselt werden. Produktname und Fenstertitel stehen auch in jeder Messung.
- **Grafikkarte:** In jeder Messung stehen Kartenhersteller und Modellnummer (z. B. MSI, 1462:3903 =
  RTX 3070 Gaming X Trio), im Overlay und Statusfenster z. B. „RTX 3070 · MSI“. Den genauen Kartennamen kennt
  Windows nicht: unter **Einstellungen → Name der Karte** einmal eintragen (z. B. „MSI GeForce RTX 3070 GAMING X TRIO“).
  Er wird für genau diese Karte gemerkt und steht dann im Overlay, im Statusfenster und in jeder neuen Messung.

## Welches Programm wird gemessen?

Das Programm, das **im Vordergrund** ist **und Bilder ausgibt**, also das Spiel.
Programme wie Discord, Browser, Steam, OBS, Afterburner usw. werden ignoriert
(Liste `IgnorierteProzesse` in `einstellungen.json`). Der gemessene Prozessname steht in jeder Datei,
so siehst du Fehlmessungen sofort. Während einer Messung bleibt das Spiel fest, auch wenn du kurz wegklickst.

---

## So werden die Werte berechnet

Grundlage ist die **Frametime**: der zeitliche Abstand zwischen zwei Bildern, die das Spiel an Windows übergibt
(„Present“). Das ist dasselbe Messprinzip wie bei PresentMon/CapFrameX und Afterburner/RivaTuner.

**Die Hauptwerte rechnet Frame Loadout genau wie MSI Afterburner / RivaTuner**, damit neue Messungen
zu bisherigen Afterburner-Benchmarks passen (geprüft in `Gegenprobe.md`).

| Wert | Berechnung (wie Afterburner) |
|---|---|
| **Durchschnitts-FPS** | Anzahl Bilder ÷ Summe aller Frametimes (in Sekunden) |
| **1 % Low** | Die langsamsten Bilder werden aufsummiert, bis sie zusammen **1 % der Messzeit** ausmachen. Die Frametime des Bildes, mit dem diese Grenze erreicht wird, in FPS umgerechnet (1000 ÷ ms). Einzelne lange Ruckler wiegen dadurch stark. |
| **0,1 % Low** | Genauso mit **0,1 % der Messzeit**. Bei 60 s sind das 60 ms, also bestimmt oft schon ein einzelner Ruckler den Wert. |
| **Minimum / Maximum FPS** | Gleitendes 1-Sekunden-Fenster: bei jedem Bild wird der FPS-Wert der zurückliegenden Sekunde berechnet. Min/Max = kleinster/größter dieser Werte. (ab 0.5.0, vorher feste Sekunden-Abschnitte) |

Zusätzlich in der Datei (eigene Rechenweisen, zum Vergleich mit anderen Testseiten):

| Wert | Berechnung |
|---|---|
| `low1FrameAvg` / `low01FrameAvg` | Mittel der langsamsten 1 % bzw. 0,1 % der **Bilder** (z. B. 6000 Bilder → die 60 langsamsten) |
| `p1` / `p01` | Perzentil: Frametime, die von 99 % bzw. 99,9 % der Bilder unterschritten wird, in FPS |
| `minFrame` / `maxFrame` | einzelnes langsamstes / schnellstes Bild |
| **Frametime P99 / P99,9** | 99. bzw. 99,9. Perzentil der Frametimes in ms (Rang-Methode: Wert an Stelle „aufrunden(p × Anzahl)“ der sortierten Liste). |
| **FPS pro Watt** | Durchschnitts-FPS ÷ durchschnittliche GPU-Leistungsaufnahme |
| **Sensor-Durchschnitte** | Mittelwert aller Sensorabfragen während der Messung (Standard alle 500 ms) |

**Warum nicht auf die Kommastelle gleich wie Afterburner?** Beide Programme rechnen gleich, messen aber
mit zwei verschiedenen Uhren: Afterburner im Spiel, Frame Loadout über Windows. Jedes einzelne Bild
weicht dadurch um Bruchteile einer Millisekunde ab. Bei der Gegenprobe lagen alle FPS-Werte unter 1 % auseinander.

Im Overlay (ab 0.3.0):

- **FPS** = Durchschnitt der letzten Sekunde.
- **Frametime** = das **letzte einzelne Bild** (wie bei Afterburner). Der Wert springt darum stärker als die FPS-Zahl.
- **1 % / 0,1 % Low** = während einer Messung **seit Messbeginn** (wie Afterburner, entspricht dem Endergebnis),
  ohne Messung die letzten 10 Sekunden.
- **Ø FPS** = während einer Messung seit Messbeginn, ohne Messung die letzten 10 Sekunden.
- **Graph** (ab 0.4.0) = gleiches Prinzip wie bei Afterburner: jedes Bild ist einen Bildpunkt breit, mit jedem
  neuen Bild rückt der Graph einen Bildpunkt weiter. Er läuft also umso schneller, je höher die FPS sind.
  Die aktuelle Frametime steht direkt über dem Graphen.
- **Graph-Skala** (ab 0.5.1) = fest von 0 bis 50 ms, die Mittellinie liegt bei 25 ms. Ein ruhiger Verlauf bleibt
  dadurch flach und Ausreißer stechen heraus. Änderbar unter Einstellungen → „Graph-Skala (ms)“ (5 bis 500).
- Das Overlay zeigt alles etwa 0,1 Sekunden später als Afterburner, weil Windows die Bilder so lange zum
  Weiterreichen braucht (Afterburner sitzt im Spiel, Frame Loadout bewusst nicht).
- VRAM und RAM stehen in MB und GPU-Watt mit einer Kommastelle, wie bei Afterburner.
- **GPU-Takt** = Takt des Grafikchips. **VRAM-Takt** = Takt des Grafikspeichers (bei der RTX 3070 ab Werk 7000 MHz,
  derselbe Wert wie „Memory clock“ in Afterburner).
- Zahlen werden 5-mal pro Sekunde aktualisiert, Sensorwerte im eingestellten Abfrage-Intervall (Standard 500 ms).

### Eingebaute Gegenprobe beim Grafiktreiber (ab 0.8.2)

Frame Loadout zählt doppelt: was das Spiel als Bild meldet und was beim Grafiktreiber ankommt. Weichen beide mehr als
10 % ab, steht im Fenster und im Overlay **„ZÄHLUNG UNSICHER“** und in der Messung ein Hinweis. In der Textdatei steht
immer eine Zeile „Gegenprobe“ (passt / UNSICHER / nicht möglich). Bei Vulkan und OpenGL zählt Frame Loadout schon beim
Treiber, dort ist keine Gegenprobe möglich.

Steht das Spiel während der Messung länger als eine Sekunde still (Ladebildschirm, Hänger), zählt das mit, und die
Messung bekommt einen Hinweis. Was ein Programm genau meldet, zeigt `FrameLoadout.exe --bilddiagnose 5`.

### Selbst nachprüfen: Gegenprobe gegen Afterburner
Wenn du eine Messung mit beiden Programmen gleichzeitig machst, vergleicht Frame Loadout sie automatisch:

```
FrameLoadout.exe --gegenprobe "C:\Pfad\zu\Afterburner\Benchmark.hml"
```

Das schreibt `gegenprobe.txt` neben die .exe: zu jedem Afterburner-Lauf die Frame-Loadout-Messung, die zur selben
Zeit endete, mit allen Unterschieden und einer Zusammenfassung. Die Afterburner-Datei wird nur gelesen.

Alte CSV-Dateien neu ausrechnen: `FrameLoadout.exe --auswerten "pfad\datei_frames.csv"` schreibt `auswertung.txt`.

---

## Was (noch) nicht geht

- **CPU-Temperatur:** zeigt „n. v.“. Diesen Wert kann man nur mit einem Kernel-Treiber
  auslesen (das machen Afterburner/HWiNFO/LibreHardwareMonitor). Bewusst weggelassen, weil nichts installiert werden soll.
  CPU-Watt (ab 0.7.3 über die Energiemessung von Windows), CPU-Auslastung und RAM funktionieren.
- **Gerenderte FPS (Basis) bei Frame Generation:** noch nicht verfügbar. Gemessen werden die **angezeigten** Bilder,
  die das Spiel an Windows übergibt. Bei DLSS FG zählen die generierten Bilder also mit. In der Datei steht
  `renderedAvailable: false`. Ausnahme: Werkzeuge wie Lossless Scaling, die die Zusatzbilder in einem **eigenen**
  Programm erzeugen. Dort misst Frame Loadout nur die Bilder des Spiels selbst.
- **Getestete Karten:** RTX 3070 und RX 9070 XT. Andere NVIDIA- und AMD-Karten sollten gehen, sind aber ungeprüft.
  Stecken mehrere Karten im PC, liest Frame Loadout die erste. Intel-Karten: nur FPS.
- **Overlay im exklusiven Vollbild:** siehe oben.

## Hilfe bei Problemen

- `frameloadout-log.txt` neben der .exe enthält ein Protokoll (Fehler, erkannte Hardware).
- **Prüfmodus:** `FrameLoadout.exe --selbsttest 10` schreibt `selbsttest.txt` (welche Programme gerade wie viele
  Bilder ausgeben, alle Sensorwerte).
- Einstellungen stehen in `einstellungen.json` neben der .exe (z. B. `OverlayAkzentfarbe`, `IgnorierteProzesse`).

## Selbst neu bauen

- `build.ps1` baut die .exe nach `Programm\`. Benötigt das installierte .NET 10 SDK; die .exe braucht dann die
  .NET 10 Desktop Runtime auf dem PC.
- `weitergeben.ps1` baut eine **eigenständige** .exe (läuft ohne installiertes .NET) und packt sie mit
  `LIESMICH-ZUERST.txt` in `Weitergeben\FrameLoadout-Messtool-<Version>.zip` – zum Verschicken an andere zum Testen.
- `tests\testen.ps1` lässt die Tests laufen.
- Mithelfen: Aufbau des Codes und Hausregeln stehen in [CONTRIBUTING.md](CONTRIBUTING.md) (Englisch).
- Das Programm nutzt keine Fremdpakete. Nur die Tests brauchen xUnit (kommt beim ersten Mal von nuget.org).

## Lizenz

[GPL-3.0](LICENSE): Du darfst das Programm nutzen, ändern und weitergeben. Gibst du eine geänderte Version weiter,
muss auch deren Quelltext offen sein.

**Name und Logo:** Die Lizenz gilt für den Code. Name und Logo von Frame Loadout und Hardware Loadout gehören nicht dazu
(Ordner `logo`, das Programmsymbol und die Logos in den Bildern). Unveränderte Kopien darfst du so weitergeben, wie sie sind.
Gibst du eine geänderte Version weiter, gib ihr einen anderen Namen und ein anderes Logo.
