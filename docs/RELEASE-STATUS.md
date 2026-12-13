# Release status & playtest checklist

[Manual](README.md) · [Download 1.0.0](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0) · [What’s next](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0#whats-next)

## Current release

**1.0.0 is available on GitHub.** The game ZIP includes the recordings and default offline CPU speech model. The matching MIT source is a separate download on the same release. The older .155 release remains available as a historical pre-release.

## Verification

The release checks covered local game startup, the bundled CPU speech path, the package layout in an isolated NOMM test, and the public GitHub download checksums. The NOMM entry has been submitted for review. Live-catalog installation testing follows publication. [Catalog submission](https://github.com/KopterBuzz/NOMNOM/pull/597) Physical NOVR, AMD GPU acceleration and a matched two-PC 1.0.0 gameplay pass are still open.

## Playtest in this order

### 1. Clean install and rollback

- [ ] Public 1.0.0 ZIP, BepInEx 5 x64 and one plugin copy.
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

### 3. NOVR HUD and prompts

- [ ] In a real headset, verify radio station/channel, captions and yellow prompts.
- [ ] Adjust scale/distance; verify digital menu navigation and PTT.
- [ ] Check desktop UI remains usable afterward.

### 4. Matched-build co-op

- [ ] Two-way player audio with full first/last words and chirps.
- [ ] Shared callsigns, stable identities across respawn/reconnect.
- [ ] Named assist ownership, briefing and task HUD agree.
- [ ] Tower reply/handoff reaches both appropriately tuned listeners.
- [ ] Reconnect restores radio synchronization.

Report the exact build, mission/time, spoken/transcribed phrase, station/net and observed result. See [troubleshooting](TROUBLESHOOTING.md).

