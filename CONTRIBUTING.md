# Contributing

Bug reports, ideas and pull requests are welcome, in English or German.

## Reporting a problem

Open an [issue](../../issues) with your graphics card, driver version, Windows version and the game. Attach
`frameloadout-log.txt` (next to the `.exe`). Wrong FPS in one game: see
[Problems and ideas](README.md#problems-and-ideas) for the extra file that helps.

## Building and testing

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
.\build.ps1          # builds Programm\FrameLoadout.exe
.\tests\testen.ps1   # runs the tests, no game needed
```

GitHub runs the same tests for every pull request. The app has to build without warnings.

## Where to find what

Everything is in `src/FrameLoadout`:

| Folder | Content |
|---|---|
| `Frames` | receives the frames from Windows (ETW), counts them, calculates FPS and lows |
| `Sensors` | reads graphics card, processor and memory (NVML, NVAPI, ADL, Windows) |
| `Measurement` | starts and stops a measurement, calculates the summary, writes JSON, CSV and text |
| `UI` | windows, overlay, tray icon, sounds |
| `Native` | calls into Windows |
| `Diagnostics` | command line tools such as `--selbsttest`, `--bilddiagnose` and `--gegenprobe` |
| `DevTools` | preview pictures and overlay checks, only in Debug builds, not in the released `.exe` |

`AppController.cs` connects these parts. The file format is described in [FORMAT.md](FORMAT.md) (German).

## House rules

- **Comments are in German**, because the project started that way. English comments in a pull request are fine.
- **Every visible text exists twice:** `T("Deutsch", "English")` in code, `{ui:Tr 'Deutsch', 'English'}` in XAML.
- **No third-party packages in the app.** Only the tests use xUnit.
- **Nothing is injected into games** and no driver is installed. Please keep it that way.
- **Changed a calculation?** Add a test, and compare with MSI Afterburner if you can
  (`FrameLoadout.exe --gegenprobe path\to\Benchmark.hml`). How that was done so far: [Gegenprobe.md](Gegenprobe.md) (German).
- **The JSON format stays compatible.** Add fields, do not rename or remove them.

By contributing you agree that your work is published under the [GPL-3.0](LICENSE).
