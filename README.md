# OVERWATCH 1.11 T1 for Nuclear Option 0.35

Full Windows prerelease based on the GitHub 1.11 release. Prerelease tag `overwatch-v1.1.1-no035-test1`. The plugin reports version `1.1.1.35`. Start with [the playtest guide](START-HERE.txt) for installation, the flight checklist and rollback.

The build targets Steam build 27525286. The adapter now reads fitted radar mounts, checks landing traffic across intersecting runways, listens for map theme changes through SafeEvent, and reads the units attached to naval rearmers. The kill report hook identifies the overload with a KillCause argument. The hook regression test rejects ambiguous matches.

## Reproduce the DLL

Use PowerShell 7 with Roslyn, Python 3 and a local Nuclear Option 0.35 installation with BepInEx 5 x64. From this directory run

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
pwsh -NoProfile -File .\tests\Test-All.ps1 -GameDir $game
Get-FileHash .\bin\Overwatch.dll -Algorithm SHA256
```

The test runner builds both DLLs. Compare the result with [the build record](verification/RELEASE-STATUS.json). The test build used the 0.35 staged game assemblies alongside the unchanged files from the existing installation. Assembly-CSharp.dll had SHA-256 `04af2c0aa7544d3f8502fb5a69d18abdcc4f261cc26978e0a2918d0fbafca915`. Other game or compiler versions may produce different output.

The Full ZIP includes the T1 DLL, Vorbis, the 1.11 recording bank, and local CPU speech recognition. No earlier install is required. See [NOTICE.md](NOTICE.md) for attribution. The source archive excludes game binaries and the recording bank.

Automated checks cover the build, routing and radio regressions. Live flights, host verification and multiplayer remain open.
