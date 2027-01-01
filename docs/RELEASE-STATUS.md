# Release status & playtest checklist

[Manual](README.md) · [Download OVERWATCH 1.12](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.12.0) · [What’s next](ROADMAP.md)

## 1.12.1 RC 1 verification

This Windows x64 prerelease targets Nuclear Option 0.35.x. The build used BepInEx 5.4.23.4, Unity 6000.3.28 module references, Mono framework libraries, and compile-time contracts for game, Mirage and UI APIs drawn from the shipped 1.12 plugin. No game libraries or substitute reference DLLs ship in the ZIP. A control build from commit 6b2d1a8 reproduced both 1.12 DLLs exactly. The candidate adds no new game or Mirage member references. Both new TextMeshPro input APIs were checked against Unity's source.

The [suite receipt](../verification/results.json) records 24 passing suites out of 25. The full run included binary tests with compile-time references. Test-Rewrite stopped at the PlayerStationFirePatch reflection check because the installed game's private targets were unavailable. The other 56 checks passed separately. All 67 Harmony attributes match 1.12. This comparison cannot establish whether hooks bind at runtime. Discord forwarding was verified separately with one synthetic attachment. The optional username was tested offline.

Before a stable release, rerun with an installed game, check the hooks, fly solo and with a second player, and test the HOTAS and NVIDIA hardware paths. Verify shared controller authority in a trusted lobby. The stable release review still needs matching provenance, content and acceptance evidence.

## 1.12 verification

Built against Nuclear Option 0.35.4 (Steam build 27635720). All 20 [automated suites](https://github.com/tommad/OVERWATCH/blob/overwatch-v1.12.0/verification/results.json) passed. These include 59 ground roster checks, 163 radio request checks and tests for Inverno, tower strikes, controller authority, datalink and splash calls.

Live flight and multiplayer testing of this build remain open. Check a fresh launch, both departure choices, radio volume during music, friendly HUD labels and tower incidents. With a matched host and client, confirm that losing an emitter track clears the marker and stops vectors.

## Previous release

**Overwatch | Dynamic Radio Network 1.10** includes the updated recorded cast, the tower-strike fix, team voice on both factions, and offline CPU speech recognition. [Release and matching source](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.1.0)

## 1.10 verification

| Area | Verification |
| --- | --- |
| Recorded cast | 4,844 replacement recordings verified. The bank contains 164,984 spoken dialogue entries, 114,047 distinct normalized wordings and 35,464 unique speech clips. |
| Gameplay | Offline CPU recognition, radio controls, tasking and multiplayer radio remain part of the build. The assigned cast is standard. |
| Package verification | The merged ZIP passed per-file bank verification, and the source passed all 13 automated suites. The pre-merge recording-bank playback pass covered 39,288 cases. |
| Tower strike audio | The full ZIP contains all 10 strike audio changes and the controller interruption fix. Automated playback checks passed. Live strike timing remains to be tested. |
| Live playtest | Headset use, matched-build co-op and in-game testing of the optional NVIDIA setup still need verification. |

## v1.00 archive

[v1.00 release and source](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.4)

### v1.00 verification

- **Package and source:** Verified the Full archive, including 39,412 entries carried forward byte-for-byte, and rebuilt the DLLs from the downloadable source. The rebuilt assemblies matched the packaged code apart from build timestamps and module IDs.
- **New gameplay checks:** 24 simulated team-radio checks and 39 cameo lifecycle, recorded-audio and Command-routing checks passed.
- **Open playtesting:** Live 2v2 radio and cameo shootdowns, physical NOVR and AMD GPU acceleration.

## Playtest in this order

### 1. Clean install and rollback

- [ ] Complete package for the version you are testing, BepInEx 5 x64 and one plugin copy.
- [ ] The bundled recordings and CPU recognition are ready on first boot.
- [ ] An interrupted optional model download can be retried safely.
- [ ] Existing controls survive an update.
- [ ] A retained matching previous package/bank can be restored when testing rollback.

### 2. Busy Escalation / Terminal Control

- [ ] Get one callsign; retain it across a respawn.
- [ ] Hear Tower's departure and Command handoff; see separate yellow instructions.
- [ ] Check in, accept a named assist and hear the complete controller/crew/target exchange.
- [ ] Verify captions identify the speaker/net and match the audio; interruptions end the caption cleanly.
- [ ] Exercise a busy runway, arrival sequence, go-around and post-landing vacate.
- [ ] Hear supported Command authorization/base/mission announcements.
- [ ] Verify the radial Requests page, named location audio and Command sinking calls.
- [ ] In a cameo encounter, compare ordinary damage with a burning descent or ejection. Confirm the final call plays once and finishes. On a Papi crash, listen for the song dropping out during the impact.

### 3. Departure and recording checks

- [ ] Try both departure choices with a Vagrant, Medusa or Vortex at a field with a runway and a pad.
- [ ] On Command, request tasking and try a spoken choice within 20 seconds after the prompt ends.
- [ ] Hear the callsign and report in the same voice on air and ground calls.
- [ ] On the Maris Tower outage exchange, check that Overwatch announces the fallback and Tower retains its own warnings.
- [ ] Check both conventional and nuclear events. Listen for the explosion interrupting the transmission and the caption ending with it.

### 4. NOVR HUD and prompts

- [ ] In a real headset, verify radio station/channel, captions and yellow prompts.
- [ ] Adjust scale/distance; verify digital menu navigation and PTT.
- [ ] Check desktop UI remains usable afterward.

### 5. Matched-build co-op

- [ ] Two-way player audio with full first/last words and chirps. In 2v2, speak on Air-to-Air on both sides at once and confirm each team hears only its own players.
- [ ] Shared callsigns, stable identities across respawn/reconnect.
- [ ] Named assist ownership, briefing and task HUD agree.
- [ ] Tower reply/handoff reaches both appropriately tuned listeners.
- [ ] Reconnect restores radio synchronization.

Report the exact build, mission/time, spoken/transcribed phrase, station/net and observed result. See [troubleshooting](TROUBLESHOOTING.md).
