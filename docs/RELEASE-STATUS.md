# Release status & playtest checklist

[Manual](README.md) · [Download OVERWATCH v1.00](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.2) · [What’s next](ROADMAP.md)

## Current release

**OVERWATCH v1.00** is build **1.0.2**. The Full ZIP includes team voice on both factions, cameo final calls, the recording bank and offline CPU speech recognition. [Release and matching source](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.2)

## Verification

- **Package and source:** Verified the Full archive, including 39,412 entries carried forward byte-for-byte, and rebuilt the DLLs from the downloadable source. The rebuilt assemblies matched the packaged code apart from build timestamps and module IDs.
- **New gameplay checks:** 24 simulated team-radio checks and 39 cameo lifecycle, recorded-audio and Command-routing checks passed.
- **Open playtesting:** Live 2v2 radio and cameo shootdowns, physical NOVR, AMD GPU acceleration and installation from the live NOMM catalog. [Catalog submission](https://github.com/KopterBuzz/NOMNOM/pull/597)

## Playtest in this order

### 1. Clean install and rollback

- [ ] Public OVERWATCH v1.00 ZIP, BepInEx 5 x64 and one plugin copy.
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

### 3. NOVR HUD and prompts

- [ ] In a real headset, verify radio station/channel, captions and yellow prompts.
- [ ] Adjust scale/distance; verify digital menu navigation and PTT.
- [ ] Check desktop UI remains usable afterward.

### 4. Matched-build co-op

- [ ] Two-way player audio with full first/last words and chirps. In 2v2, speak on Air-to-Air on both sides at once and confirm each team hears only its own players.
- [ ] Shared callsigns, stable identities across respawn/reconnect.
- [ ] Named assist ownership, briefing and task HUD agree.
- [ ] Tower reply/handoff reaches both appropriately tuned listeners.
- [ ] Reconnect restores radio synchronization.

Report the exact build, mission/time, spoken/transcribed phrase, station/net and observed result. See [troubleshooting](TROUBLESHOOTING.md).

