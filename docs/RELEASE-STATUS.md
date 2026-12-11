# Release status & playtest checklist

[Manual](README.md) / Status · Updated **11 December 2026**

## Which build am I downloading?

| Build | Availability | Purpose |
| --- | --- | --- |
| **0.1.9.155** | [Public GitHub pre-release](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v0.1.9.155) | Installer/compressed-audio delivery test; current public source baseline. |
| **0.1.9.156** | Staged locally; not in the public download | Command announcement priority/support-queue repair. Included in the later .157 candidate. |
| **0.1.9.157** | Staged locally; not published | Requests radial page, location/assist repair, Tower sequencing/handoff changes and Command routing for sinking calls. |
| **1.0** | Not released | Polished release after the remaining installation, hardware and gameplay gates. |

Documentation covers the radio system and explicitly labels staged behavior. Updating this guide does **not** update your installed DLL or the public release assets. Do not mix .155 and .157 in multiplayer.

## Known issues in public .155

| Issue | What it can look like | Repair status |
| --- | --- | --- |
| Command queue starvation/support hold | The dispatcher has a recorded announcement but never gets heard on a busy net. | .156/.157 staged repair; gameplay verification pending. |
| Optional CAS landmark failure | A valid assist lacks the whole spoken target brief near an unrecorded location. | .157 keeps factual tracks/bearing/range and adds location components; staged. |
| On-runway departure sequence | An already lined-up aircraft can be told it is number two/hold short after traffic changes. | .157 occupancy/queue repair staged; real traffic test pending. |
| Intermittent post-takeoff handoff | A takeoff outside the tracked clearance flow gets a reminder without the normal spoken handoff, or the audio waits too long. | .157 recorded handoff/priority repair staged. |
| Sinking call net | Abandon-ship dialogue is still on Tactical, with direct audibility exceptions. | .157 moves it to Command. |
| New radial Requests page absent | No digital Mayday/RTB choices in the public menu. | Those choices are staged for .157; the .155 base menu still works. |

## What has been checked?

The .155 development checks covered compressed-file decoding and composition lengths, the complete local data transfer with interruption/resume, local game audio playback/offline reuse, and stock NOMM install/update/uninstall code paths in an isolated test environment.

Public hosting checks verified the bootstrap download, manifest pins, data-range responses and stock NOMM's hosted code path. These are useful evidence, but **not a completed visible Install-button test or a full cold first-run download from public hosting**. Default catalog submission/review is still pending.

The staged .157 candidate passed **3,340 production-source method checks** using real metadata/audio and simulated snapshots/input. They cover 26 named locations, 19 airfield banks, sector geometry, Approach recordings, briefs, menu routing and queue policies. Its actual compiled DLL passed the Command priority/ready-queue regression. These are **not** a real .157 mission, physical headset/HOTAS or matched two-PC test.

**Still open:** public hosted cold/visible install, current-candidate in-game behavior under traffic/congestion, physical NOVR, AMD GPU acceleration and matched-build co-op. CPU fallback availability is not an AMD GPU verification claim.

## Playtest in this order

### 1. Clean install and rollback

- [ ] Correct setup archive, BepInEx 5 x64 and one plugin copy.
- [ ] Data setup completes with sensible progress and enough room on both drives.
- [ ] Interrupt/retry reuses verified work; no “file already exists” loop.
- [ ] Existing controls survive an update.
- [ ] A retained matching previous package/bank can be restored when testing rollback.

### 2. Busy Escalation / Terminal Control

- [ ] Get one callsign; retain it across a respawn.
- [ ] Hear Tower's departure and Command handoff; see separate yellow instructions.
- [ ] Check in, accept a named assist and hear the complete controller/crew/target exchange.
- [ ] Verify captions identify the speaker/net and match the audio; interruptions end the caption cleanly.
- [ ] Exercise a busy runway, arrival sequence, go-around and post-landing vacate.
- [ ] Hear supported Command authorization/base/mission announcements.
- [ ] For .157 once available: verify Requests menu, new location audio and Command sinking routing.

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

## Later: 2.0

The proposed AI overhaul—coordinated flights, AI task acceptance/execution, requested wingmen, rescue operations and expanded logistics—is separate from the 1.0 radio release. No autonomous task-execution guarantee is made by the current callsign or radio systems.
