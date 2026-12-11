# OVERWATCH — Radio Chatter Enhanced

Radio dialogue, Overwatch support tasks, tower and approach control, subtitles,
radio channels and player-to-player radio for Nuclear Option.

## Current status

**0.1.9.155 is a public test candidate, not a verified 1.0 release.** The public
NOMNOM catalog submission is pending review. Physical NOVR and matched-build
two-PC testing remain open. A live .154 playtest also exposed Command-announcement queue starvation; the separate .156 fix is staged and will be game-tested before promotion. This .155 candidate is the delivery-test baseline. All players in a co-op test need the same build/bank.

## Installation

The small `OVERWATCH-NOMM.zip` installs the plugin and setup runtime. On the first
game launch, OVERWATCH Radio Setup downloads and verifies the audio/model bank.
Allow approximately **10.3 GB download** and **15.6 GB free on the data drive**.
There are no ElevenLabs/API keys or paid-service accounts required by players.

The current unmodified NOMM is the target manager. This test candidate is not yet
listed in the default catalog; its first-run download design needs catalog review.
The manual setup ZIP requires BepInEx 5 Windows x64 already installed. Extract it
to the Nuclear Option folder, then use the same first-run setup in the game.

Pause/resume is supported. Later launches use the installed data offline. Updates
reuse verified matching files. Uninstall keeps controls and the chosen data folder;
delete the data folder separately to reclaim its space. Close the game before
updating the plugin. The ZIP alone is not a complete offline recording bank.

## Controls and help

Open **Settings → OVERWATCH → Tutorial** for procedures and your saved bindings.
Bind radio channels, monitoring and PTT in OVERWATCH settings. The no-mic menu
also routes supported requests through the normal validation paths.

Controls are retained in `BepInEx/config/com.lnenad.radiochatter.cfg`. Personal
service overrides, if used, belong in `local-runtime.json` in the selected data
folder. Do not upload that file or private support credentials in bug reports.

## Source and build

Game source/resources are in `src`, setup source in `setup`, service entry points
in `services`, and decoder source/notices in `third-party`. These match the .155
candidate; release metadata gives exact binary hashes. Build with PowerShell 7:

```powershell
./Build.ps1 -GameDir "C:/your/Nuclear Option"
```

Supply your own installed game/BepInEx reference assemblies. No game-owned DLLs
are in this repository. A rebuild can have different assembly metadata/MVID;
byte-reproducible builds are not claimed. `OVERWATCH.Vorbis.dll` is built from
the included NVorbis 0.10.5 source against the existing Unity runtime.

## Credits and terms

OVERWATCH is developed by **tommad**, derived from [lnenad's RadioChatter](https://github.com/lnenad/radiochatter).
Permission to redistribute the derived mod was supplied by the project maintainer.
The original namespace/plugin GUID is retained for compatibility and saved controls.
This release was developed with substantial AI assistance, including code and audio.

NVorbis is under the included MIT license. Model/package notices retain their own
terms. Source availability here does not assign a new blanket license to the
original code, third-party audio, model weights or character assets. See NOTICE.md.

Private playtest management, remote access, credentials, device pairing and
personal logs are excluded from this public mod. It does not install a support agent.

