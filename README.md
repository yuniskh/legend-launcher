# Legend Launcher 1.6.11

[**Download Legend 1.6.11 for Windows x64**](https://github.com/yuniskh/legend-launcher/releases/download/v1.6.11/Legend-Launcher-win-x64.zip) · [SHA-256 checksum](https://github.com/yuniskh/legend-launcher/releases/download/v1.6.11/SHA256SUMS.txt) · [Source ZIP](https://github.com/yuniskh/legend-launcher/archive/refs/tags/v1.6.11.zip)

## What's new

**Legend 1.6.11 supports an existing VODKA 0.9.0 installation on Windows.** VODKA is selected by default. The upstream VODKA and FasterMP downloads are unavailable on GitHub. This release contains the launcher only. Keep your working installation and back up your saves before making changes.

1. Extract the Legend ZIP to a new folder and open **Legends Launcher.exe**.
2. Click **Choose VODKA folder** and select your complete 0.9.0 installation containing `vodka.exe`, its graphics libraries and the `shader-replace` folder.
3. Select your game folder separately. Review **Settings** and use **Check files** before choosing **Story Mode**.

Legend remembers the folder you select. Your story progress comes from that folder. Selecting a different installation does not transfer your saves or settings. If you only have 0.8.1, keep using the previous launcher and its original profile.

In **Settings**, you can adjust smooth frame pacing, texture sharpness, 16x anisotropic filtering and full-detail reflections. For uneven frame delivery, try frame pacing. Turning it off may reduce input delay. Higher reflection detail can lower FPS.

### LARP City 1.4 RC2

The separate NVIDIA preview remains available. Select **LARP City → Install**, or choose **Use ZIP** with the original `larp-v1.4-rc.2-windows-FULL.zip`. A verified 1.3.1 installation can supply saves, controls and settings. RC2 builds its own shader cache.

Legend tries the publisher first. If the connection fails, it asks before contacting the third-party archive at `lucia.st`. You can decline. A checksum failure stops setup. Every source must match the same [published SHA-256](https://git.larpcity.xyz/larpcity/larp/releases/download/v1.4-rc.2/SHA256SUMS.txt).

### Multiplayer and hosting

**Multiplayer** and **Host Server** use existing Legend-managed FasterMP p11.201 installations. Each button stays disabled if its local package is missing. Legend checks files before use and keeps the client separate from Story Mode. Existing 0.8.1 clients retain their own renderer and shader checks. The client uses its own progress and copies the current story graphics preferences when starting multiplayer.

Back up your progress. Multiplayer runs third-party code, and servers can see your IP address and player name. Choose trusted servers. Hosting defaults to this PC only. Home network hosting uses UDP 30120 and allows anyone who can reach the server to join. This release has no live multiplayer test results.

## Previous RTX 5090 results at 1440p with DLSS Quality

The LARP City measurements below are from 1.3.1. RC2 has passed setup tests. Its gameplay performance has yet to be measured.

These measurements are from earlier builds. No 0.9.0 gameplay measurements are included.

| Runtime | Real rendered FPS | Displayed FPS including 2× frame generation |
| --- | ---: | ---: |
| VODKA 0.7.0 | **50.76** | **93.27** |
| LARP City 1.3.1 | **45.03** | Unmeasured |

Across 74 minutes and 41 seconds with VODKA, the renderer produced a new game frame about every 19.7 ms. With generated frames included, the display showed a frame about every 10.7 ms. Both figures come from the same sessions with frame generation enabled. [Full measurements](benchmarks/README.md)

## Requirements

Use Windows x64 with .NET Framework 4.8. Close any running game before switching runtimes. Each runtime keeps its own settings, saves and cache.

### First time using VODKA

Legend checks for the Microsoft Visual C++ v14 x64 runtime when you select a VODKA folder and when you select **Check files** or a play button. If the required files are present, Legend skips the download.

If you need the runtime, Legend asks for permission to download the installer from Microsoft. It verifies the file against a fixed SHA-256 checksum and checks Microsoft's digital signature before running it. Windows may ask for administrator approval. Legend checks again before play and never restarts Windows automatically. If the installer requires a restart, save your work, restart Windows and select **Check files** again.

## What I measured

I tested at **2560 × 1440** with DLSS Quality reconstructing from **1712 × 960**, hardware ray tracing, Reflex, a 60 FPS render cap and 2× DLSS frame generation. The test PC had a GeForce RTX 5090, Ryzen 9 9950X3D and 32 GB of RAM.

| Runtime | Timed runs | Rendered FPS | Mean time per rendered frame | Displayed FPS incl. generated frames | Median display latency |
| --- | ---: | ---: | ---: | ---: | ---: |
| VODKA 0.7.0 | 3 | 50.36–51.54 | 19.40–19.86 ms | 87.35–97.16 | 27.84–29.20 ms |
| LARP City 1.3.1 | 2 | 42.81–46.28 | 21.61–23.36 ms | Unmeasured | Unmeasured |

Each range spans the results of individual runs. These were mixed sessions with different scenes, menu time and transitions. They show what this PC delivered under those conditions. A matched route would be needed to rank the runtimes. The captures predate the shader memory adjustment and the public 1.6 build.

**What does the delay mean?** PresentMon measures time from frame start until display. Controller input and monitor pixel response are outside this measurement. A higher displayed FPS can make motion look smoother without a corresponding increase in game updates.

[See every timed run, frame pacing and measurement method](benchmarks/README.md) · [Download aggregate data](benchmarks/results.jsonl)

## Setup notes

- The VODKA folder check verifies the 0.9.0 executable and 183 shader files. A complete installation also needs the matching graphics and input libraries.
- LARP City 1.4 RC2 setup checks the Windows NVIDIA FULL package against its [pinned checksum](Launcher/packages.tsv). The download is about 135 MiB.
- Use a standard Windows account. The launcher is unsigned. Its NVIDIA shader memory indicator is read-only. It has no built-in recorder or background uploader.
- LARP City setup uses `%LOCALAPPDATA%\Legends Portable`. Existing folders are preserved. Each upstream project and graphics library retains its own license.

## Contribute a result

[Open an issue](https://github.com/yuniskh/legend-launcher/issues/new) with your GPU, driver, CPU, RAM, runtime version, resolution, upscaler and generation setting. Describe the route and test length. Separate rendered FPS from displayed FPS and include a frame-time percentile if you can. Please keep raw logs, personal paths and saves private.

[Pull requests](https://github.com/yuniskh/legend-launcher/pulls) are welcome. Build the [current source](Launcher/) on Windows x64 in PowerShell 7.2 or later with .NET Framework 4.8 and Windows PowerShell 5.1 installed.

```powershell
.\tools\Build-Dual.ps1
.\tools\Test-Dual.ps1
```

The offline test checks the packaged application without starting either runtime. The [setup integration test](Launcher/Test-Setup.ps1) requires a separate local fixture cache. No runtime or test data is included in the release.

The checksum on the [1.6.11 release](https://github.com/yuniskh/legend-launcher/releases/tag/v1.6.11) covers **Legend-Launcher-win-x64.zip**. GitHub generates the source ZIP and tar.gz from the same `v1.6.11` tag.

Legend Launcher by [@yuniskh](https://github.com/yuniskh) · [MIT license](LICENSE)
