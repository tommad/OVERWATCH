# Multiplayer radio

[Manual](README.md) / Multiplayer · [Troubleshooting](TROUBLESHOOTING.md)

## Shared calls and tasking

Install the 1.12.1 Full ZIP on every machine, including the host. Each pilot can enable personal splash calls. The local kill display supplies credit and clients use the host's hostile track roster. A pilot's kill confirmations stay local, even when the pilot is hosting.

Shared tower strike broadcasts originate on the host. A client can listen to its own controller replies but cannot relay their text or audio as a shared controller message. A radar warning alone cannot generate a shared SEAD task. The host checks the current team tracks when a pilot requests a mission and again when the pilot accepts it. Live co-op tests are still needed.

## Before joining

Use the [OVERWATCH 1.12.1 full package](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.12.1) and matching recordings on every PC. Choose your own microphone and PTT bindings. One player can use CPU recognition and another can use the optional NVIDIA model.

The host relays voice over Nuclear Option's multiplayer connection. Both factions can talk to their own teammates on the same channel at the same time.

## Player identities

For shared callsign delivery on the host’s team, the host reserves **Falcon 1-1**. Other same-side players receive the next unique join-order slots, **Falcon 1-2**, **1-3**, etc. Contact Tower for first-time callsign delivery. Keep that identity across respawns; do not request a new one every time.

A recognized reconnect to the same host session retains its identity. A new session starts a fresh roster. [Full rules](CALLSIGNS.md#player-callsigns).

## Talk to another player

1. With a teammate, enter an aircraft and select **Air-to-Air**.
2. Hold your dedicated **Air-to-Air PTT**, say a short sentence, then release normally.
3. Have the other player answer. Confirm the full first/last words, radio treatment and chirps.
4. Try selected-channel PTT on **Command**, then the same **Tower station**.

Dedicated Air-to-Air PTT carries player radio and does **not** send that speech to AI recognition. Selected-channel PTT is used for the selected net and supported controller requests. The first sentence of a controller call should name the station and your assigned callsign.

If voice is missing, check that you’re on the same team, then check your PTT, microphone, selected or monitored channel, and Tower station.

## What should be shared?

| Item | Expected scope |
| --- | --- |
| Player radio | Teammates listening on the appropriate net. Tower also requires the same station. |
| AI/controller radio events | Shared with the host’s team, subject to each listener’s channel, monitoring, station and reception. |
| Callsigns | Host-authoritative roster for the host’s team. |
| Task reservations/ownership | Shared with the host’s team. A teammate’s accepted task should show as assigned. |
| Your HUD prompts/settings | Local to your aircraft/settings. Another player does not need to receive your yellow action prompt. |
| Local recognition | Runs on your PC for your input. Hardware choice can differ without changing the shared bank. |

Recorded AI radio primarily shares the event/selected recording or composition plan. It is not simply every AI unit opening a microphone stream. This avoids making prerecorded speech depend on voice-packet delivery, but does not guarantee sample-exact listening under every latency condition.

Different monitors, Tower stations or reception can explain different listening experiences. If both players have matching settings but one misses a Tower reply, check-in or task handoff, that is useful evidence—not something to ignore as normal.

## Co-op checklist

- [ ] Same displayed build and completed matching bank; no mismatch message.
- [ ] Unique callsigns delivered by Tower; retained after a respawn.
- [ ] A short Air-to-Air sentence works **both directions**, with clean beginning/end and chirps.
- [ ] One player's departure request produces the expected Tower reply for both listeners on that station.
- [ ] Overwatch check-in and a **named assist** have the correct player/crew identity.
- [ ] Task ownership and brief agree across the task board/HUD.
- [ ] A Tower/Approach handoff works without granting the wrong runway or addressing the wrong player.
- [ ] One reconnect preserves identity and restores synchronization.
- [ ] In a 2v2, both teams transmit on Air-to-Air at once. Each side hears only its own teammates. Repeat after a team switch.

Live 2v2 testing of this build is still open. Report the build numbers, teams, channels, station, exact phrase and approximate time if a check fails.
