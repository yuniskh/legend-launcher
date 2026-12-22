# Legend Launcher 1.6.11

[**Download Legend 1.6.11 for Windows x64**](https://github.com/yuniskh/legend-launcher/releases/download/v1.6.11/Legend-Launcher-win-x64.zip) · [SHA-256 checksum](https://github.com/yuniskh/legend-launcher/releases/download/v1.6.11/SHA256SUMS.txt) · [Source ZIP](https://github.com/yuniskh/legend-launcher/archive/refs/tags/v1.6.11.zip)

Legend Launcher selects **VODKA 0.9.0** by default and remembers your graphics settings and installation folder. The ZIP contains only the launcher, license and setup guide. You’ll need a complete local VODKA installation.

## VODKA performance on the RTX 5090

**1440p · DLSS Quality · Reflex on · 120 FPS render cap**

**VODKA 0.8.1** · Best verified 30-second samples for each mode. Full sessions include slower stretches.

| DLSS Frame Generation | Rendered FPS (real) | Displayed FPS | Mean frame interval |
| :--- | ---: | ---: | ---: |
| 2× | **61.64** | 123.28 | 16.22 ms |
| 4× | 51.70 | **206.79** | 19.34 ms |

**Rendered FPS** counts frames the game produced. **Displayed FPS** includes the extra frames DLSS generated. Both figures in each row come from the same 30 seconds. The two rows cover different scenes, so they don’t measure the effect of switching modes.

**VODKA 0.9.0** passed offline setup checks. Gameplay performance is untested.

[See the frame counts, display latency and selection method](benchmarks/README.md#vodka-081-highlights)

## Set up VODKA 0.9.0

Back up your saves first. The upstream VODKA and FasterMP downloads are unavailable on GitHub.

1. Extract the Legend ZIP to a new folder and open **Legends Launcher.exe**.
2. Click **Choose VODKA folder** and select your complete 0.9.0 installation containing `vodka.exe`, its graphics libraries and the `shader-replace` folder.
3. Select your game folder separately. Review **Settings** and use **Check files** before choosing **Story Mode**.

Your story progress comes from the VODKA folder you select. Selecting a different installation does not transfer your saves or settings. If you only have 0.8.1, keep using the previous launcher and its original profile.

In **Settings**, you can adjust smooth frame pacing, texture sharpness, 16x anisotropic filtering and full-detail reflections. For uneven frame delivery, try frame pacing. Turning it off may reduce input delay. Higher reflection detail can lower FPS.

### Multiplayer and hosting

**Multiplayer** and **Host Server** use existing Legend-managed FasterMP p11.201 installations. Each button stays disabled if its local package is missing. Legend checks files before use and keeps the client separate from Story Mode. Existing 0.8.1 clients retain their own renderer and shader checks. The client uses its own progress and copies the current story graphics preferences when starting multiplayer.

Back up your progress. Multiplayer runs third-party code, and servers can see your IP address and player name. Choose trusted servers. Hosting defaults to this PC only. Home network hosting uses UDP 30120 and allows anyone who can reach the server to join. This release has no live multiplayer test results.

## Requirements

Use Windows x64 with .NET Framework 4.8. Close any running game before switching runtimes. Each runtime keeps its own settings, saves and cache. Each upstream project and graphics library retains its own license.

### Visual C++ requirement

Legend checks for the Microsoft Visual C++ v14 x64 runtime when you select a VODKA folder and when you select **Check files** or a play button. If the required files are present, Legend skips the download.

If you need the runtime, Legend asks for permission to download the installer from Microsoft. It verifies the file against a fixed SHA-256 checksum and checks Microsoft's digital signature before running it. Windows may ask for administrator approval. Legend checks again before play and never restarts Windows automatically. If the installer requires a restart, save your work, restart Windows and select **Check files** again.

### File checks

- The VODKA folder check verifies the 0.9.0 executable and 183 shader files. A complete installation also needs the matching graphics and input libraries.
- Use a standard Windows account. The launcher is unsigned. Its NVIDIA shader memory indicator is read-only. It has no built-in recorder or background uploader.

## Contribute a result

[Open an issue](https://github.com/yuniskh/legend-launcher/issues/new) with your GPU, driver, CPU, RAM, runtime version, resolution, upscaler and generation setting. Describe the route and test length. Separate rendered FPS from displayed FPS and include a frame-time percentile if you can. Please keep raw logs, personal paths and saves private.

[Pull requests](https://github.com/yuniskh/legend-launcher/pulls) are welcome. Build the [current source](Launcher/) on Windows x64 in PowerShell 7.2 or later with .NET Framework 4.8 and Windows PowerShell 5.1 installed.

```powershell
.\tools\Build-Dual.ps1
.\tools\Test-Dual.ps1
```

The offline test checks the packaged application without starting the game. The [setup integration test](Launcher/Test-Setup.ps1) requires a separate local fixture cache. No runtime or test data is included in the release.

The checksum on the [1.6.11 release](https://github.com/yuniskh/legend-launcher/releases/tag/v1.6.11) covers **Legend-Launcher-win-x64.zip**. GitHub generates the source ZIP and tar.gz from the same `v1.6.11` tag.

Legend Launcher by [@yuniskh](https://github.com/yuniskh) · [MIT license](LICENSE)
