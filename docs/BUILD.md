# Build OVERWATCH 1.10

Run `Build.ps1 -GameDir 'C:/path/to/Nuclear Option'` with PowerShell 7. The game directory needs Nuclear Option and BepInEx 5. The build reads their managed libraries locally and writes `bin/Overwatch.dll`, `bin/OVERWATCH.Vorbis.dll`, and the service scripts.

The 1.10 tag contains the source for both DLLs and the first-party Python scripts. The recording bank and bundled recognition models are in the separate manual ZIP. See [installation](INSTALLATION.md) and [credits](../README.md#development--credits).
