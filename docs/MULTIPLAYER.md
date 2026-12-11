# Multiplayer radio

[Manual](README.md) / Multiplayer · [Troubleshooting](TROUBLESHOOTING.md)

## Before joining

Both players need the **same OVERWATCH build and complete matching audio bank**, with setup finished. Matching DLL version text alone does not prove the bank matches. The public .155 download and a developer's staged .157 installation are different builds.

Start with the same release package. Choose each PC's microphone independently, wait for recognition readiness if using controller voice, and agree on a simple first test. A lighter local interpreter/CPU recognition choice can coexist with another player's heavier hardware path; it does not excuse mismatched shared recordings or radio protocol/build.

The public mod does not need the private tester dashboard, device pairing, a Discord webhook or remote access.

## Player identities

The host reserves **Falcon 1-1**. Other same-side players receive the next unique join-order slots, **Falcon 1-2**, **1-3**, etc. Contact Tower for first-time callsign delivery. Keep that identity across respawns; do not request a new one every time.

A recognized reconnect to the same host session retains its identity. A new session starts a fresh roster. [Full rules](CALLSIGNS.md#player-callsigns).

## Talk to another player

1. Both enter an aircraft and select **Air-to-Air**.
2. Hold your dedicated **Air-to-Air PTT**, say a short sentence, then release normally.
3. Have the other player answer. Confirm the full first/last words, radio treatment and chirps.
4. Try selected-channel PTT on **Command**, then the same **Tower station**.

Dedicated Air-to-Air PTT carries player radio and does **not** send that speech to AI recognition. Selected-channel PTT is used for the selected net and supported controller requests. The first sentence of a controller call should name the station and your assigned callsign.

Player voice is carried through the existing game multiplayer connection; the mod does not require installing a separate VoIP provider as part of this playtest. Normal game/network requirements still apply. The first diagnostic step for inaudible voice is to check PTT, microphone, net and station—not change router settings blindly.

## What should be shared?

| Item | Expected scope |
| --- | --- |
| Player radio | Peers receiving the appropriate net; Tower voice also has station scope. |
| AI/controller radio events | Shared events/recording plans for matching builds, subject to each listener's channel, monitoring, station and reception. |
| Callsigns | Host-authoritative roster. Peers should identify the same unit consistently. |
| Task reservations/ownership | Shared; another player's accepted task should not look freely available. |
| Your HUD prompts/settings | Local to your aircraft/settings. Another player does not need to receive your yellow action prompt. |
| Local recognition/interpreter | Runs on your PC for your input. Hardware choice can differ without changing the shared bank. |

Recorded AI radio primarily shares the event/selected recording or composition plan. It is not simply every AI unit opening a microphone stream. This avoids making prerecorded speech depend on voice-packet delivery, but does not guarantee sample-exact listening under every latency condition.

Different monitors, Tower stations or reception can explain different listening experiences. If both players have matching settings but one misses a Tower reply, check-in or task handoff, that is useful evidence—not something to ignore as normal.

## Short two-player checklist

- [ ] Same displayed build and completed matching bank; no mismatch message.
- [ ] Unique callsigns delivered by Tower; retained after a respawn.
- [ ] A short Air-to-Air sentence works **both directions**, with clean beginning/end and chirps.
- [ ] One player's departure request produces the expected Tower reply for both listeners on that station.
- [ ] Overwatch check-in and a **named assist** have the correct player/crew identity.
- [ ] Task ownership and brief agree across the task board/HUD.
- [ ] A Tower/Approach handoff works without granting the wrong runway or addressing the wrong player.
- [ ] One reconnect preserves identity and restores synchronization.

Physical two-PC validation of the current public delivery candidate remains open. Report a mismatch or failed item with **both players' build numbers**, channels, station, exact phrase and approximate time. Do not repeatedly reinstall the entire bank to diagnose a microphone selection error.
