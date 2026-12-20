### LARP City setup

- **Install** now uses the [current LARP City release server](https://larpcity.xyz/wiki/downloads.html) for the stable 1.3.1 Windows NVIDIA package.
- **Use ZIP** lets you install from an original `larp-v1.3.1-windows-FULL.zip` you already have. Legend checks the same SHA-256 before unpacking the archive. It rejects preview builds and modified archives.
- **VODKA 0.8.1** stays the default on a new setup. Story Mode, Multiplayer, Host Server and existing graphics settings are unchanged.

**Test coverage**

The original 1.3.1 ZIP passed an offline install test with Legend 1.6.9. The direct download was blocked on the test network. If you already have the original ZIP, choose **LARP City → Use ZIP**.

**1.4 RC2 is a separate preview.** Its Windows NVIDIA archive matched the [publisher’s SHA-256](https://git.larpcity.xyz/larpcity/larp/releases/download/v1.4-rc.2/SHA256SUMS.txt). An isolated test build passed 74 offline checks, including setup, settings and profile separation. No gameplay or FPS tests were run. Legend 1.6.9 accepts only stable 1.3.1 for LARP City.

Extract **Legend-Launcher-win-x64.zip** to a fresh folder. Existing runtime folders stay in place.
