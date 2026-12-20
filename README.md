# Legend Launcher 1.6.10

[**Download Legend 1.6.10 for Windows x64**](https://github.com/yuniskh/legend-launcher/releases/download/v1.6.10/Legend-Launcher-win-x64.zip) · [SHA-256 checksum](https://github.com/yuniskh/legend-launcher/releases/download/v1.6.10/SHA256SUMS.txt) · [Source ZIP](https://github.com/yuniskh/legend-launcher/archive/refs/tags/v1.6.10.zip)

## What's new

**VODKA 0.8.1 is still the default.** The LARP City button now opens **1.4 RC2**, a preview for Windows with NVIDIA graphics.

1. Back up your saves and extract Legend to a new folder. Choose **LARP City → Install**. If you have the original `larp-v1.4-rc.2-windows-FULL.zip`, choose **Use ZIP**.
2. If Legend detects a verified 1.3.1 installation, choose **Yes** to copy your saves, controls and settings or **No** to start with an empty profile. Your previous installation stays in place.
3. Let RC2 rebuild shaders on the first run. The new version uses a separate cache because the shader translator changed. To go back to 1.3.1, use your old launcher and profile. Later progress stays in the version where you saved it.

Legend tries the publisher first. If the connection fails, it asks before contacting the third-party archive at `lucia.st`. You can decline. A checksum failure stops setup. Every source must match the same [published SHA-256](https://git.larpcity.xyz/larpcity/larp/releases/download/v1.4-rc.2/SHA256SUMS.txt).

### VODKA modes

**Story Mode**, **Multiplayer** and **Host Server** are available under VODKA. Multiplayer and hosting are optional. Legend downloads their files directly from [FasterMP p11.201, build 196](https://github.com/traidy2222/FasterMP/releases/tag/p11.201) after you confirm. The launcher checks the download hashes before installing.

### Playing together

1. Set up VODKA and choose your game folder. Use **Story Mode** for your usual progress with native mods disabled.
2. Select **Multiplayer** and confirm the optional installation. Legend copies the checked renderer components, graphics and controls into a fresh profile with its own saves and cache. It leaves story saves in place. Select **Multiplayer** again when you want to play. Press **F8** for the [server browser](https://github.com/traidy2222/FasterMP/blob/p11.201/docs/players/getting-started.md) and select **Free Roam**.
3. To host, select **Host Server** and confirm setup. Select it again, choose **This PC only** or a trusted **Home network**, then **Start server**. Join **Legends** from F8. Stop the server with Ctrl+C in its console. Hosting leaves the game closed.

**Privacy and compatibility.** FasterMP runs third-party native code. Separate folders prevent ordinary save mixing, but they do not sandbox the mod. Back up your profile before trying it. Read [FasterMP’s privacy notes](https://github.com/traidy2222/FasterMP/blob/p11.201/docs/players/privacy.md) before joining. Hosts can see your address and player name. Legend starts with autojoin, automatic mod replacement and automatic crash reports disabled. Use matching builds. Online servers can require a different version.

The optional client download is about 14 MB and the server about 10 MB. Use a complete Legend-installed VODKA runtime for the verified graphics components. Each multiplayer launch copies current VODKA graphics settings into its own profile. Controls are copied once. The host defaults to loopback, uses UDP 30120 for up to eight players and requests no router port forwarding. Home network mode is unlisted and has no password. Anyone who can reach it may join. Windows Firewall may prompt before allowing LAN access.

**Upgrading from Legend 1.6.1 through 1.6.6?** Close the game, extract the ZIP to a new folder and select **VODKA → Install**. Choose **Yes** to copy saves, settings and bindings from the newest supported profile (0.7.7, 0.7.6, 0.7.5, 0.7.3, 0.7.1 or 0.7.0). Choose **No** to start fresh.

**Keep your old folder for rollback.** Each installation has a separate cache, so the first launch can take longer while VODKA prepares shaders and pipelines.

## Previous RTX 5090 results at 1440p with DLSS Quality

The LARP City measurements below are from 1.3.1. RC2 has passed setup tests. Its gameplay performance has yet to be measured.

These measurements are from earlier builds. No VODKA 0.8.1 gameplay results are included.

| Runtime | Real rendered FPS | Displayed FPS including 2× frame generation |
| --- | ---: | ---: |
| VODKA 0.7.0 | **50.76** | **93.27** |
| LARP City 1.3.1 | **45.03** | Unmeasured |

Across 74 minutes and 41 seconds with VODKA, the renderer produced a new game frame about every 19.7 ms. With generated frames included, the display showed a frame about every 10.7 ms. Both figures come from the same sessions with frame generation enabled. [Full measurements](benchmarks/README.md)

## Try both runtimes

1. Extract the ZIP and open **Legends Launcher.exe** on Windows x64 with .NET Framework 4.8.
2. Pick **VODKA** or **LARP City**. Choose **Install** for a new setup. **Choose folder** can reuse an existing VODKA 0.8.1 or Windows NVIDIA LARP City 1.4 RC2 installation.
3. Select your existing game folder, review **Settings** and click **Check files**. Choose **Story Mode** or **Play LARP City** when ready.

Close the running session before switching. Each runtime keeps its own saves, settings and pipeline cache. Choose your existing runtime folder to keep using your progress. VODKA is the default when the launcher opens.

### First time using VODKA

Legend checks for the Microsoft Visual C++ v14 x64 runtime after installing VODKA and when you select **Check files** or a play button. If the required files are present, Legend skips the download.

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

- The installer checks SHA-256 against [pinned packages](Launcher/packages.tsv) before installing. [VODKA 0.8.1](https://github.com/skuza-oss/vodka/releases/tag/v0.8.1) downloads about 508 MiB with graphics dependencies. [LARP City 1.4 RC2](https://git.larpcity.xyz/larpcity/larp/releases/tag/v1.4-rc.2) uses the Windows NVIDIA FULL package, about 135 MiB.
- Use a standard Windows account. The launcher is unsigned. Its NVIDIA shader memory indicator is read-only. It has no built-in recorder or background uploader.
- Automatic setup uses `%LOCALAPPDATA%\Legends Portable`. Existing folders are preserved. Each upstream project and graphics library retains its own license.

## Contribute a result

[Open an issue](https://github.com/yuniskh/legend-launcher/issues/new) with your GPU, driver, CPU, RAM, runtime version, resolution, upscaler and generation setting. Describe the route and test length. Separate rendered FPS from displayed FPS and include a frame-time percentile if you can. Please keep raw logs, personal paths and saves private.

[Pull requests](https://github.com/yuniskh/legend-launcher/pulls) are welcome. Build the [current source](Launcher/) on Windows x64 in PowerShell 7.2 or later with .NET Framework 4.8 and Windows PowerShell 5.1 installed.

```powershell
.\tools\Build-Dual.ps1
.\tools\Test-Dual.ps1
```

The offline test checks the packaged application without starting either runtime. The [setup integration test](Launcher/Test-Setup.ps1) downloads both runtimes into a temporary test directory if run without a cache.

The checksum on the [1.6.10 release](https://github.com/yuniskh/legend-launcher/releases/tag/v1.6.10) covers **Legend-Launcher-win-x64.zip**. GitHub generates the source ZIP and tar.gz from the same `v1.6.10` tag.

Legend Launcher by [@yuniskh](https://github.com/yuniskh) · [MIT license](LICENSE)
