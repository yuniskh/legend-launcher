# Legend Launcher 2.0

Use Legend as a **GTA 6 PC launcher** if you already play Grand Theft Auto VI (GTA VI) on Windows. Save the program, working folder and launch options for each setup. Switch profiles instead of editing shortcuts.

Legend is an independent, open-source launcher for Windows programs. It doesn't include the game or install a runtime. Game files alone aren't enough to play.

[**Download for Windows x64**](https://github.com/yuniskh/legend-launcher/releases/download/v2.0.0/Legend-Launcher-win-x64.zip) · [Check the SHA-256](https://github.com/yuniskh/legend-launcher/releases/download/v2.0.0/SHA256SUMS.txt) · [Release notes](https://github.com/yuniskh/legend-launcher/releases/tag/v2.0.0)

## VODKA performance on the RTX 5090

**1440p · DLSS Quality · Reflex on · 120 FPS render cap**

**VODKA 0.8.1** · Best verified 30-second samples per mode, recorded before Legend 2.0. Full sessions included slower stretches.

| DLSS Frame Generation | Rendered FPS (real) | Displayed FPS | Mean frame interval |
| :--- | ---: | ---: | ---: |
| 2× | **61.64** | 123.28 | 16.22 ms |
| 4× | 51.70 | **206.79** | 19.34 ms |

**Rendered FPS** counts frames the game produced. **Displayed FPS** includes the extra frames DLSS generated. The last column shows the average time between rendered frames.

Both FPS figures in each row come from the same 30 seconds. The two rows cover different scenes, so they don’t measure the effect of switching modes.

**VODKA 0.9.0** passed offline setup checks. Gameplay performance is untested.

[See frame counts, display latency and how we picked the samples](https://github.com/yuniskh/legend-launcher/blob/c0a6abf2c9a999e6329cb8438dc140c2366baf62/benchmarks/README.md#vodka-081-highlights)

## Add your first program

Already using **VODKA** or **LARP City**? Pick the launcher you normally open for that setup in step 2. If you use both, create a separate profile for each and choose your favorite as the default. Neither program is required by Legend.

1. Extract the ZIP and open **Legends Launcher.exe** as a standard Windows user.
2. Select **Add program** and pick a trusted local `.exe`. Use the program's own launcher if it needs one.
3. Name your profile. Leave **Start in** blank to use the program folder. Add launch arguments only if the program needs them.
4. Choose **Save profile**. **Check files** verifies the program and working folder without starting anything. It cannot tell whether a program is safe.
5. Select **Launch** when you're ready. Add another profile for a different set of arguments or use **Set default** to change the startup selection.

## Control settings from Legend

Choose **Edit profile → Link INI** to connect an existing UTF-8 settings file. Legend recognizes `on/off`, `true/false` and `yes/no` switches. Review the file and options before making changes. Close the program first.

**Apply changes** asks for confirmation and saves a dated backup beside the original before writing. If the value has changed since you opened the profile, reopen it and review the new value. **Unlink** removes the connection. **Remove profile** leaves the program and its files in place.

## Moving from 1.x

This is a fresh, independent implementation. It starts with an empty library. It does not install game runtimes, migrate saves or change older installations. If an existing setup needs a specific launch procedure, keep that setup and add its own trusted launcher as a program.

Earlier versions offered integrations for VODKA, LARP City and FasterMP. Those projects are separate from Legend and retain their own licenses. [Legend 1.6.11](https://github.com/yuniskh/legend-launcher/releases/tag/v1.6.11) remains available for the previous workflow.

## Privacy and requirements

- Windows x64 with .NET Framework 4.8. The executable is unsigned.
- Profiles are local to your Windows account in `%LOCALAPPDATA%\Legend\library.json`. They can contain program paths and arguments. Keep that file and its backup private, avoid storing secrets, and never install a library file from a stranger.
- Legend has no online service, downloader or built-in telemetry. Programs you open have their own network and privacy settings.
- The public ZIP includes the launcher, license and quick-start guide. It contains no profiles, game content or third-party runtimes.

## Build and test

From the repository root in PowerShell 7.2 or later on Windows x64 with .NET Framework 4.8 and Windows PowerShell 5.1 installed, run

```powershell
.\tools\Build.ps1
.\tools\Test.ps1
```

The build uses the Windows .NET Framework compiler and the artwork in [App](App/). The tests unpack the release, verify its checksum, exercise profiles and settings with temporary fixtures, render the interface offscreen, and launch a small test program. They never open your library or start a game.

[Report an issue](https://github.com/yuniskh/legend-launcher/issues/new) · [Contribute a change](https://github.com/yuniskh/legend-launcher/pulls) · [MIT license](LICENSE)

Legend Launcher by [@yuniskh](https://github.com/yuniskh)
