# OVERWATCH 1.11 T5 for Nuclear Option 0.35

Windows playtest based on the GitHub 1.11 release. Prerelease tag `overwatch-v1.1.1-no035-test5`. The plugin reports version `1.1.5.35`. Start with [the playtest guide](START-HERE.txt) for installation, the flight checklist and rollback.

The build targets Steam build 27635720. The adapter now reads fitted radar mounts, checks landing traffic across intersecting runways, listens for map theme changes through SafeEvent, and reads the units attached to naval rearmers. The kill report hook identifies the overload with a KillCause argument. The hook regression test rejects ambiguous matches.

## T5 radio changes

- The new map and older airfields share the same tower damage logic. A station needs a real tower building. The plugin follows each missile through its impact or delayed shockwave and requires confirmed tower loss before declaring it offline. A surviving hit gives a short radio interruption.
- SEAD uses current, observed contacts in the friendly faction tracking database. The game supplies the track position. Range limits only filter known contacts. Selecting an enemy cannot create a contact or refresh a lost position.
- The native local RWR directional cue provides a compass bearing rounded to 15 degrees for four seconds. The radio panel has no emitter position, range or network message for this cue.
- Only host-generated controller traffic enters the shared timeline. Each pilot hears their own locally generated replies. The host checks the target set for shared task grants and commits. Live co-op acceptance is still open.

For a review of the detection changes, see [the datalink tests](tests/Test-Datalink.ps1), [the adapter](src/Game/GameAdapter.cs) and [the local warning display](src/Game/LocalRadarBearing.cs).

## Inverno Highlands

The 16 approach sectors cover 35 named sites across missions. Cold Front combines the 16 base locations with 17 extra sites. Palace Arrest adds two to the base map. The adapter uses live field positions, runway geometry, allegiance and availability. At Borealis, the two parallel runways have separate left and right assignments. The N18 highway site has pads only.

The DLL embeds local ATC parts and the station table. The matching T5 bank supplies player callsigns, runway and incident speech, location names, recovery calls and warnings. The plugin uses the existing radio effects, squelch and speaker cues after joining each call. Controller assignments use neutral profile IDs. The supplied source includes the inputs needed to compile the DLL. Gameplay and full audio verification require the matching Full package.

Run the automated checks with the T5 bank installed under the game's BepInEx/plugins/OverwatchRadio directory. The Inverno suite checks 35 stations, 315 relative locations, 64 callsign slots, 589 ATC entries and 545 transmissions using the default effects. For an explicit check of the recording bank, run the following command after building.

```powershell
pwsh -NoProfile -File .\tests\Test-Inverno.ps1 -GameDir $game -RequireBank
```

## Retained HUD and music changes

The physical helmet display shows the selected friendly unit’s assigned callsign. Dynamic music ducks during audible radio transmissions and local push-to-talk. The default level is 25% and can be adjusted independently of monitored channels. The new display and audio tests run in Test-Rewrite.ps1.

## Reproduce the DLL

Use PowerShell 7 with Roslyn, Python 3 and a local Nuclear Option 0.35 installation with BepInEx 5 x64. From this directory run

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
pwsh -NoProfile -File .\tests\Test-All.ps1 -GameDir $game
Get-FileHash .\bin\Overwatch.dll -Algorithm SHA256
```

The test runner builds both DLLs. Compare the result with [the build record](verification/RELEASE-STATUS.json). The test build used the 0.35.4 staged game assemblies alongside the unchanged files from the existing installation. Assembly-CSharp.dll had SHA-256 `675e0dc4bcfbda736a83a52c03d519cb88c238f940f6cfcea5c9026a3468e55c`. Other game or compiler versions may produce different output.

The Full ZIP includes the complete recording bank and Vorbis. No previous OVERWATCH installation is required. Dependencies and original attribution are covered in [NOTICE.md](NOTICE.md). Game files and the full recording bank are excluded from this source archive.

Automated checks cover the build, routing and radio regressions. Live flights, host verification and mixed network conditions remain open. This package has no production release sign-off.
