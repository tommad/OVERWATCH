<p align="center">
  <img src="docs/assets/overwatch-banner.svg" alt="OVERWATCH — Radio Chatter Enhanced for Nuclear Option. Every callsign has a story." width="100%">
</p>

<p align="center"><strong>A battlefield you can hear. Crews you can answer. A reason to stay on the net.</strong></p>

<p align="center">
  <a href="https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0"><strong>Download 1.0.0</strong></a> ·
  <a href="https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.0/OVERWATCH-1.0.0-Source.zip">1.0.0 source</a> ·
  <a href="docs/INSTALLATION.md">Install guide</a> ·
  <a href="docs/FIRST-FLIGHT.md">Your first flight</a> ·
  <a href="docs/README.md">Full manual</a> ·
  <a href="#whats-next">What's next</a> ·
  <a href="docs/TROUBLESHOOTING.md">Get help</a>
</p>

---

## Every callsign has a story

**OVERWATCH — Radio Chatter Enhanced** brings a connected radio system to **Nuclear Option**. Ground crews report contacts and call for help. Aircraft call their weapons and announce their return. Ships sound alarms, report damage and request support. Tower manages your departure and arrival, while Overwatch turns what is happening in the battle into tasking you can act on.

Answer with your microphone, pick up a named assist, hear the handoff and work the assigned threat. You can also use the digital radio menu and map task board for their supported requests.

> **OVERWATCH 1.0.0 is out.** The 1.32 GiB download includes the full recording bank and offline CPU speech recognition. An optional NVIDIA speech model is available in-game. [Release notes →](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0)

## What it adds

| System | In the cockpit |
| --- | --- |
| **Four radio nets** | Command, Tactical, Air-to-Air and Tower, with persistent channel monitoring and adjustable audio ducking. |
| **Overwatch tasking** | Check-ins, pictures, vectors, named help requests, target briefings and mission progress. |
| **Ground combat chatter** | Contacts, engagements, escalating distress, status reports, friendly-fire reactions and Broken Arrow emergencies. |
| **Aircraft personalities** | Role-based callsigns, weapons and defensive calls, return-to-base reports, mask/turbine treatments and distinct voices. |
| **Naval radio** | Warship control-room sound, small-boat backgrounds, alarm variants, brace calls, damage, sinking and resupply dialogue. |
| **Tower & Approach** | Clearance delivery, traffic order, runway clearances, shared Approach sectors, handoffs, carrier/VTOL procedures and emergency arrivals. |
| **Command announcements** | A separate dispatcher voice and tones for authorization changes, base ownership and supported mission messages. |
| **Task board** | A TASK page beside the map with details, locate, accept, brief and cancel actions. |
| **Radio HUD & captions** | Station/channel activity, reception percentage, speaker-labelled captions and separate yellow instructions/readback prompts. |
| **Multiplayer radio** | Player PTT with radio treatment, host-assigned callsigns and shared radio/task state for matched builds. |
| **Local speech recognition** | Offline CPU speech recognition and a rules-based command parser. Compatible NVIDIA PCs can download an optional speech model. |
| **Rare special pilots** | Optional character encounters and Overwatch conversations, with individual toggles and music controls. |

[Explore the features and their limits →](docs/FEATURES.md)

## Start here

1. **[Install OVERWATCH 1.0.0](docs/INSTALLATION.md).** Download `OVERWATCH-NOMM.zip` from the release and extract it into `BepInEx/plugins/OverwatchRadio` with Nuclear Option closed.
2. **Open Settings → OVERWATCH.** Choose your microphone, check service readiness, set your bindings and select **Apply**. The **Tutorial** tab uses your saved controls.
3. **[Get your callsign and fly](docs/FIRST-FLIGHT.md).** Start on Tower, request your callsign, obtain departure clearance, then check in with Overwatch on Command.
4. **[Listen and respond](docs/RADIO-AND-COMMANDS.md).** Use the actual callsign of the crew requesting help. Listen for acknowledgement and briefing before working the task.

**Submitted to NOMNOM.** The catalog entry is awaiting maintainer review. The GitHub download and manual installation are available now. [Catalog submission](https://github.com/KopterBuzz/NOMNOM/pull/597)

## Know your callsign

**Players** use Falcon identities: the host is **Falcon 1-1**, the next joining player is **Falcon 1-2**, and so on. The host reserves them in join order. Tower delivers your assignment; it stays with you across respawns in that session. Reconnecting to the same host session retains it when your identity is recognized.

**AI units** use role-based families: Hunter for armor, Sentinel for air defense, Viper for fighters, Mako for corvettes, and many more. **Viper 3-1** uses a different numbering system from player **Falcon 1-3**. AI aircraft normally rotate through flights **1–11**, using higher numbers only when the normal pool is occupied.

[Player rules, ground/air/naval tables and modded aircraft →](docs/CALLSIGNS.md)

## Multiplayer radio

Talk to your teammates using your microphone in co-op. The host relays your voice over Nuclear Option's existing multiplayer connection. Players listening to your channel hear your voice with radio filtering and chirps. On Tower, tune to the same station.

Use **Air-to-Air PTT** to talk to players on Air-to-Air without triggering speech recognition, even when your radio is tuned elsewhere. Use **Selected-channel PTT** to transmit on your current channel.

**OVERWATCH 1.0** supports separate voice for both teams with the [Team Radio Update](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.0/OVERWATCH-1.0-Team-Radio-Update.zip). PALA and BDF can each talk to their teammates on the same channel at the same time. Install the update over the original 1.0 download on every participating PC. [Install and test notes](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0#team-radio-update)

Use the same OVERWATCH build and matching recordings on every PC. For a quick check, tune to **Air-to-Air** and try a short transmission in both directions. [Multiplayer setup and troubleshooting →](docs/MULTIPLAYER.md)

## Player manual

| You want to… | Read |
| --- | --- |
| Install, update, uninstall or choose a hardware path | [Installation & hardware](docs/INSTALLATION.md) |
| Fly from the apron to an assist and landing | [Your first flight](docs/FIRST-FLIGHT.md) |
| Understand channels, controls and voice commands | [Radio & commands](docs/RADIO-AND-COMMANDS.md) |
| Identify a unit or understand player assignments | [Callsign guide](docs/CALLSIGNS.md) |
| Learn tasking, naval, reception, HUD and dialogue systems | [Feature guide](docs/FEATURES.md) |
| Set up a matched-build co-op test | [Multiplayer](docs/MULTIPLAYER.md) |
| Fix missing audio, recognition, HUD or setup | [Troubleshooting](docs/TROUBLESHOOTING.md) |
| See what has been tested and what still needs a playtest | [Release status & checklist](docs/RELEASE-STATUS.md) |

## What's next

**2.0** focuses on AI crews that can take and carry out real missions. The plan starts with tasking a single aircraft, then expands to wingmen and coordinated flights, autonomous assistance, pilot rescue, resupply, engineering support, and larger friendly and enemy operations. The map task board will show who is assigned and how the mission is progressing in co-op.

Future work includes a voiced WSO or copilot, naval survivor recovery, more radio and ATC dialogue, improved co-op synchronization, NOVR testing, and performance and installation improvements. [Read the full roadmap →](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0#whats-next)

## Development & credits

OVERWATCH by [tommad](https://github.com/tommad) is based on [RadioChatter](https://github.com/lnenad/radiochatter) by Nenad Lukic (lnenad). Substantial AI assistance has been used for code and voice production.

OVERWATCH is source-available. Both automatic source archives on the 1.0.0 release contain the same source files as the uploaded ZIP. The build instructions require your own game and BepInEx reference assemblies. [Download the 1.0.0 source](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.0/OVERWATCH-1.0.0-Source.zip) · [Contribution and bug-report guidance](CONTRIBUTING.md)

MIT applies to tommad's original OVERWATCH code contributions. Upstream RadioChatter code, audio, recordings, music, speech models, and bundled third-party dependencies are outside that license scope.

OVERWATCH is an unofficial Nuclear Option mod.

The project uses NVorbis by Andrew Ward and contributors, Python, and speech model dependencies. The audio bank includes generated performances, Battlefield and Ace Combat voice references, sound effects, and cameo music. Those components retain the terms supplied by their respective creators.

Local diagnostics can contain recognized radio speech; review logs before posting them publicly.
