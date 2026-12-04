# Legend Launcher

Legend is a Windows x64 launcher by **@yuniskh**. Choose a local renderer, set your graphics profile, and launch from one window. Legend checks the active Direct3D adapter and displays the graphics modes available for your installation.

![Coastal road at sunset from the Legend launcher](Legend/Assets/coastal-drive.jpg)

## Get started

1. Download **Legend-Launcher-win-x64.zip** and **SHA256SUMS.txt** from the same release. [Latest Windows release](https://github.com/yuniskh/legend-launcher/releases/latest)
2. In PowerShell, run `Get-FileHash .\Legend-Launcher-win-x64.zip -Algorithm SHA256` and compare the full result with the checksum. Extract the ZIP into a writable folder. On Windows configurations using RemoteSigned, a verified ZIP may need **Properties → Unblock** before extraction. Organization-managed devices follow their administrator's script policy.
3. Open **Legend.exe**. Under **Installation**, choose **Import renderer** and select your own compatible 64-bit renderer. Use **Browse** to select the folder containing your game. Legend checks for title build **1.0.2.1**. The separate renderer and game installation are prerequisites.
4. Choose a resolution, frame cap and antialiasing mode. **Save settings** remembers the selection. **Play** starts the renderer. For subsequent sessions, `Legend.exe --play` uses your saved preferences.

## Graphics controls

| Setting | Available choices |
| --- | --- |
| Output | 1920 × 1080, 2560 × 1440, or 3840 × 2160 |
| Frame cap | 30 or 60 FPS with frame generation off |
| Antialiasing | Native, NVIDIA DLAA, or supported DLSS reconstruction modes |
| Frame generation | Off, AMD FSR 2×, or NVIDIA multipliers reported by the GPU and supported by the renderer |
| Window | Automatic, windowed, or borderless |

The compatible renderer requires a hardware Direct3D 12 adapter with Shader Model 6.6 and mesh shaders. A disabled option explains which capability is missing. Frame generation requests uncapped presentation and keeps game timing at 60 Hz. These profiles use raster lighting. Frame time and visual results depend on the renderer, driver, hardware and scene.

Legend recognizes the R7 through R16 renderer builds by fingerprint and has a compatibility profile for supported imports. An R16 user gets the R16 settings when they import that build. The release contains Legend's launcher and GPU probe. Supply your renderer, game and optional vendor runtimes locally.

For supported optional graphics libraries, run one of the following commands from the folder containing `Legend.exe`, then select **Refresh**. The installer checks pinned file hashes and the DLL publisher. See the vendor releases for their terms. [NVIDIA Streamline](https://github.com/NVIDIA-RTX/Streamline/releases/tag/v2.14.16) · [AMD FidelityFX](https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/releases/tag/v2.4.0)

```powershell
.\Legend\Install-LegendGraphics.ps1 -Root . -Provider NVIDIA
.\Legend\Install-LegendGraphics.ps1 -Root . -Provider AMD
```

## Updates and local data

Select **Installation → Check for updates**. Legend contacts the public GitHub Releases API when you click. **View release** opens the download page when a newer stable version is available. To update, close Legend and the renderer, verify the new ZIP, and extract it over the same launcher folder.

Legend stores preferences in `%LOCALAPPDATA%\Legend\settings.json`. Runtime imports, data, caches and logs live under `Runtimes`, `Data`, `Cache` and `Logs` in your installation. Release ZIPs contain only the files listed in the package manifest. [Package manifest](https://github.com/yuniskh/legend-launcher/blob/main/tools/package-files.txt)

## Build and contribute

On Windows x64, install Git, PowerShell 7.2 or later, Visual Studio 2022 C++ x64 build tools and the Windows SDK. The application also uses the .NET Framework 4.x compiler and Windows PowerShell 5.1. From the repository root, run the following in PowerShell 7.

```powershell
.\tools\Build.ps1
.\tools\Test-Package.ps1
```

The build compiles both executables and writes the ZIP and checksum to `dist`. It retrieves 16 headers pinned to upstream Git blobs. The package test opens the launcher in smoke-test mode, checks both executables, tests release version handling, and verifies the contents of the archive. To publish an update, change `Legend/VERSION` and push a matching `vMAJOR.MINOR.PATCH` tag. The release workflow rebuilds and tests the tagged source before publishing the download. To publish an existing tag that has no release yet, open **Actions → Publish Legend → Run workflow** and enter the tag.

To report a problem, include your Legend version, GPU, driver, selected renderer profile and steps to reproduce. Review any screenshots or log excerpts for personal information before posting. Code changes are welcome through pull requests. [Report an issue](https://github.com/yuniskh/legend-launcher/issues) · [Open a pull request](https://github.com/yuniskh/legend-launcher/pulls)

Legend is available under the MIT license. Vendor header notices accompany the GPU probe. [License](LICENSE) · [Header notices](notices/SDK-headers.txt)
