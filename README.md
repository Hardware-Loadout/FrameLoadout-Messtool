<p align="center">
  <img src="logo/frame-loadout-symbol-256.png" width="96" alt="Frame Loadout logo">
</p>

<h1 align="center">Frame Loadout</h1>

<p align="center">
  <b>Press one key, play, press it again. You get FPS, lows, watts and FPS per watt in one file.</b><br>
  A small benchmark tool for Windows. No injection into the game, no kernel driver.
</p>

<p align="center"><b>English</b> · <a href="LIESMICH.md">Deutsch</a> · <a href="../../releases">Download</a></p>

![Main window](docs/hauptfenster.png)

<sub>The program windows on this page are shown with sample values. The program speaks English and German: it follows Windows, and you can change it in the settings.</sub>

## Why it exists

I test graphics cards for my channel [Hardware Loadout](https://hardwareloadout.at) and swap them a lot. With MSI Afterburner
and RivaTuner, I had to change the card name in my overlay by hand after every swap. FPS ended up in one file, watts in
another. I wanted one program that detects the card itself and puts everything into one result. That is Frame Loadout.

## What you get

### Everything about a run in one place

Press `Num *` to start and again to stop. Then you can note the game, resolution, preset, upscaling, frame generation and
whether the card was undervolted. Frame Loadout remembers your last entries and the name of each game.

| While measuring | After stopping |
|---|---|
| ![Measurement running](docs/messung-laeuft.png) | ![Result window](docs/ergebnis.png) |

Each run creates three files next to the program:

| File | Content |
|---|---|
| `….txt` | all values, easy to read |
| `….json` | summary for your own tools |
| `…_frames.csv` | every single frame and every sensor reading |

The latest runs are listed in the main window. **Open** opens the text file, **Copy** copies the values to the clipboard
in Afterburner's text format. The same text is also added to a `Benchmark.hml`.

### An overlay you can put anywhere

`Num /` shows or hides it. Normally it is locked and clicks go straight through to the game. Click the small lock in its corner
to unlock it: drag it anywhere, on any monitor, pull a corner to resize it, and set the background opacity with the slider at
the top. Click the lock again and it stays there. Nine fixed positions are in the settings as well.

![Overlay positions](docs/overlay-platz.svg)

| Locked | Unlocked | Background 0% |
|---|---|---|
| ![Locked overlay](docs/overlay.png) | ![Unlocked overlay with handles and slider](docs/overlay-entsperrt.png) | ![Overlay with transparent background](docs/overlay-durchsichtig.png) |

### The card is detected by itself

NVIDIA or AMD, chip, board partner and driver version. Swap the card, start the program, done.

### It checks its own frame counting

Frame Loadout counts twice: the frames the game reports, and the frames that reach the graphics driver. If the two differ by
more than 10 %, the window, the overlay and the result file say so. This exists because one game fooled the tool:
Assassin's Creed Shadows sends extra "test" reports that are not frames, and the FPS looked twice as high as they were.

## Compared with MSI Afterburner

Afterburner is a great tool and does far more than measuring. The calculation of average, min, max and lows is the same.

| | MSI Afterburner + RivaTuner | Frame Loadout |
|---|---|---|
| Average, min, max, 1 % and 0.1 % low | ✅ | ✅ same method |
| Where frames are measured | inside the game (hook) | outside, through Windows (ETW) |
| Programs needed | two | one `.exe`, nothing to install |
| FPS and GPU values of a run | separate files | together |
| Every single frame in the benchmark result | – | ✅ CSV |
| FPS per watt | – | ✅ |
| Cross-check of the frame count | – | ✅ |
| Overlay in exclusive fullscreen | ✅ | – use borderless |
| CPU temperature | ✅ | – needs a kernel driver |
| Overclocking and fan curves | ✅ | – |
| Freely designed overlay | ✅ | position, size, opacity, color |
| Source code | closed | open |

## What has been tested

**Against Afterburner, both running at the same time in Cyberpunk 2077:**

| | Afterburner | Frame Loadout |
|---|---|---|
| RTX 3070, 63 s: average FPS | 73.3 | 73.4 |
| RTX 3070, 63 s: 1 % low / 0.1 % low | 53.0 / 41.3 | 53.0 / 41.6 |
| RTX 3070, 43 s: GPU power | 232.5 W | 232.2 W |
| RX 9070 XT, 60 s: GPU power | 245.7 W | 245.3 W |
| RX 9070 XT, 60 s: GPU voltage | 1062 mV | 1062 mV |
| RX 9070 XT, 60 s: VRAM used | 8745 MB | 8745 MB |

The method and more runs are in [Gegenprobe.md](Gegenprobe.md) (German).

- **Cards:** MSI RTX 3070 Gaming X Trio, XFX RX 9070 XT
- **Games:** Cyberpunk 2077, Resident Evil Requiem, Assassin's Creed Shadows, Rocket League, Crimson Desert
- **Frame count equal to the driver's count:** Cyberpunk 2077, Assassin's Creed Shadows (with and without FSR frame
  generation), Crimson Desert, and a 32-bit DirectX 11 test window with VSync
- **Automated tests** for the calculation, the file formats, the settings, the cross-check and both languages

**Not tested yet:** other cards, Windows 10, Vulkan and OpenGL games, CPU power on AMD processors. Reports are welcome.

## Install

1. Download the ZIP from [Releases](../../releases) and unpack it, for example to `C:\FrameLoadout`.
2. Start `FrameLoadout.exe`. .NET does not have to be installed.
3. Windows may show "Windows protected your PC", because the program is not code-signed: *More info* → *Run anyway*.
   If you prefer, [check the download](#check-the-download) or [build it yourself](#build-it-yourself).
4. Windows allows this kind of measurement only for administrators and the group *Performance Log Users*. Click the orange
   button **"Set up permission"** once, confirm the Windows prompt, then sign out and in again.
   It adds your own user to that one group and does nothing else ([source](src/FrameLoadout/Native/PerfLogPermission.cs)).
   The membership stays even if you delete Frame Loadout. To undo it, run this in an elevated PowerShell:
   `Remove-LocalGroupMember -SID "S-1-5-32-559" -Member "YourUserName"`

Settings, log and measurements stay next to the `.exe`. Nothing is sent anywhere.

## Settings

<img src="docs/einstellungen.png" width="420" align="right" alt="Settings window">

| Setting | Meaning |
|---|---|
| Sprache / Language | same as Windows, German or English |
| Overlay key / Measuring key | click the field, press a key |
| Overlay position | nine fixed places, or *Move* = drag with the mouse |
| Overlay monitor | monitor for the overlay |
| Overlay size / opacity | size / background opacity |
| Graph scale (ms) | top of the frametime graph |
| Sensor interval (ms) | how often sensors are read |
| Fixed duration (s) | stop automatically after this time, 0 = off |
| Results folder | where the files go (`Messungen` by default). If it is not writable: `Documents\Frame Loadout\Messungen` |
| After a measurement … | ask for game, preset etc. |
| Show the overlay … | show the overlay at start |
| Sounds | short beep at start and stop |
| Name of the card | exact name of your card, remembered per card |

<br clear="right">

## How it works

Windows reports every `Present` of a game through Event Tracing for Windows (ETW), the source PresentMon uses as well. Frame
Loadout listens to it. GPU values come from libraries that the NVIDIA or AMD driver already installs (`nvml.dll`,
`nvapi64.dll`, `atiadlxx.dll`), CPU power from the Windows energy meter. The overlay is a normal, click-through window.

| Value | Calculation |
|---|---|
| Average | frames ÷ total time |
| 1 % / 0.1 % low | add up the slowest frames until they fill 1 % / 0.1 % of the total time; the FPS of the frame at that limit |
| Min / max | lowest and highest value of a sliding one-second window |

## Limits

- The overlay is not visible in exclusive fullscreen. Measuring works either way.
- With frame generation, the *displayed* frames are counted, including the generated ones.
- With several graphics cards in one PC, the first one is read. Intel cards: FPS only.
- Windows, 64-bit.

## Check the download

Versions after 0.9.1 are built by GitHub directly from the source code in this repository
([how](.github/workflows/release.yml)), not on a private PC. GitHub signs a proof of that. You can check it with the
[GitHub CLI](https://cli.github.com), using the name of the ZIP you downloaded:

```powershell
gh attestation verify FrameLoadout-Messtool-VERSION.zip --repo Hardware-Loadout/FrameLoadout-Messtool
```

This proves where the file came from. It does not replace a code-signing certificate, so Windows may still show its warning.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The app itself uses no third-party packages.

```powershell
.\build.ps1          # builds Programm\FrameLoadout.exe
.\tests\testen.ps1   # runs the tests, no game needed
.\weitergeben.ps1    # builds the self-contained ZIP
```

The file format is described in [FORMAT.md](FORMAT.md) (German). Want to help? See [CONTRIBUTING.md](CONTRIBUTING.md).

## Problems and ideas

Please open an [issue](../../issues) and attach `frameloadout-log.txt` (next to the `.exe`). If the FPS look wrong in a game,
run `FrameLoadout.exe --bilddiagnose 5` while the game is running and attach `bilddiagnose.txt` too. It lists the four
programs that show the most frames, so have a look at it before you upload it. A `.json` result contains the window title of the
game.

⭐ If Frame Loadout is useful to you, a star helps others find it.

## License

[GPL-3.0](LICENSE). You may use, change and share it. If you distribute a changed version, its source has to stay open too.

**Name and logo:** The license covers the code. The names and logos of Frame Loadout and Hardware Loadout are not part of it
(folder `logo`, the app icon and the logos in the pictures). You may pass on unchanged copies as they are. If you distribute a
changed version, give it a different name and a different logo.

Made by [Hardware Loadout](https://hardwareloadout.at). Not affiliated with MSI, NVIDIA, AMD or Intel.
