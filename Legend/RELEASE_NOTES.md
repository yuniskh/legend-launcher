### LARP City setup

- **Install** now uses the [current LARP City release server](https://larpcity.xyz/wiki/downloads.html) for the stable 1.3.1 Windows NVIDIA package.
- **Use ZIP** lets you install from an original `larp-v1.3.1-windows-FULL.zip` you already have. Legend checks the same SHA-256 before unpacking the archive. It rejects preview builds and modified archives.
- **VODKA 0.8.1** stays the default on a new setup. Story Mode, Multiplayer, Host Server and existing graphics settings are unchanged.

**Test coverage**

The 1.3.1 ZIP install passed offline tests. The test network blocked the publisher’s download server, so we could not verify a live download or obtain the 1.4 RC2 Windows package. RC2 is untested and unsupported in this release.

Extract **Legend-Launcher-win-x64.zip** to a fresh folder. Existing runtime folders stay in place.
