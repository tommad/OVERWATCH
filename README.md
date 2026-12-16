<p align="center">
  <img src="docs/assets/overwatch-banner.svg" alt="OVERWATCH — Radio Chatter Enhanced for Nuclear Option. Every callsign has a story." width="100%">
</p>

<p align="center"><strong>A battlefield you can hear. Crews you can answer. A reason to stay on the net.</strong></p>

<p align="center">
  <a href="https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-v1.00-Manual.zip"><strong>Download OVERWATCH v1.00</strong></a> ·
  <a href="https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.4">v1.00 release notes</a> ·
  <a href="https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-v1.00-Source.zip">Matching source</a> ·
  <a href="docs/INSTALLATION.md">Install guide</a> ·
  <a href="docs/FIRST-FLIGHT.md">Your first flight</a> ·
  <a href="docs/README.md">Player manual</a> ·
  <a href="#multiplayer-radio">Multiplayer</a> ·
  <a href="#whats-next">What's next</a> ·
  <a href="docs/TROUBLESHOOTING.md">Get help</a>
</p>

---

## Every callsign has a story

**OVERWATCH — Radio Chatter Enhanced** brings a connected radio system to **Nuclear Option**. Ground crews report contacts and call for help. Aircraft call their weapons and announce their return. Ships sound alarms, report damage and request support. Tower manages your departure and arrival, while Overwatch turns what is happening in the battle into tasking you can act on.

Answer with your microphone, pick up a named assist, hear the handoff and work the assigned threat. You can also use the digital radio menu and map task board for their supported requests.

> **Public download** · OVERWATCH v1.00 includes the full recording bank, offline CPU recognition, team radio and cameo final calls. [Release notes](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.4)

## OVERWATCH 1.10 playtest build

The 1.10 candidate updates the recorded cast and rebuilds parts of the radio system. Players still get offline speech recognition, Tower and Approach, Overwatch tasking, and team-scoped co-op radio.

- **Re-recorded dialogue.** The candidate replaces 4,844 recordings across air crews, ground units, Tower and Approach, with updated delivery and radio treatment.
- **Consistent callsigns and reports.** Updated exchanges keep the callsign and report in the same performance where they were recorded together. The assigned cast is standard.
- **Overwatch and Tower.** Overwatch retains its established voice. The handoff when Maris Tower goes offline uses the correct speaker. A separate strike-audio fix is staged for in-game testing.

The candidate bank contains **164,984 spoken dialogue entries**, including callsign, context and delivery variants, backed by **35,464 unique speech clips**. [1.10 build status and verification](docs/RELEASE-STATUS.md#110-candidate)

## Highlights in the public v1.00 build

- **Separate radio for each team.** PALA and BDF can use the same radio channels at the same time. Players hear their own teammates, with radio filtering and chirps.
- **Final calls for special pilots.** Dominican Papi Six-Niner, Lawnmower One, and Solo One each have a dedicated final transmission. A burning descent or ejection can trigger it, and the call can finish through an aircraft loss. With Papi's music enabled, the song carries into the impact before the radio drops out.
- **One Full download.** These features are included alongside the existing recordings and CPU speech recognition. The optional NVIDIA model is still available in the in-game settings.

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
| **Multiplayer radio** | Team-scoped player voice on both sides, with shared callsigns, AI radio and tasking for the host’s team. |
| **Local speech recognition** | Offline CPU speech recognition and a rules-based command parser. Compatible NVIDIA PCs can download an optional speech model. |
| **Rare special pilots** | Optional encounters, Overwatch exchanges and final calls, with separate character and music controls. |

[Explore the features and their limits →](docs/FEATURES.md)

## Start here

1. **[Install OVERWATCH v1.00](docs/INSTALLATION.md).** With BepInEx 5 installed and Nuclear Option closed, extract the [manual ZIP](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-v1.00-Manual.zip) into the folder containing `NuclearOption.exe`. The ZIP already contains the plugin folder.
2. **Open Settings → OVERWATCH.** Choose your microphone, check service readiness, set your bindings and select **Apply**. The **Tutorial** tab uses your saved controls.
3. **[Get your callsign and fly](docs/FIRST-FLIGHT.md).** Start on Tower, request your callsign, obtain departure clearance, then check in with Overwatch on Command.
4. **[Listen and respond](docs/RADIO-AND-COMMANDS.md).** Use the actual callsign of the crew requesting help. Listen for acknowledgement and briefing before working the task.

The manual ZIP is ready to install from GitHub. The release also includes a manager ZIP for manual import into NOMM. [Install guide](docs/INSTALLATION.md#nomm)

## Know your callsign

**Players on the host’s team** use Falcon identities: the host is **Falcon 1-1**, the next joining player is **Falcon 1-2**, and so on. The host reserves them in join order. Tower delivers your assignment; it stays with you across respawns in that session. Reconnecting to the same host session retains it when your identity is recognized.

**AI units** use role-based families: Hunter for armor, Sentinel for air defense, Viper for fighters, Mako for corvettes, and many more. **Viper 3-1** uses a different numbering system from player **Falcon 1-3**. AI aircraft normally rotate through flights **1–11**, using higher numbers only when the normal pool is occupied.

[Player rules, ground/air/naval tables and modded aircraft →](docs/CALLSIGNS.md)

## Multiplayer radio

Talk to your teammates in co-op using your microphone. The host relays audio over Nuclear Option’s existing multiplayer connection. Each player hears their own team on channels they select or monitor. For Tower voice, teammates also need to tune to the same station.

**Air-to-Air PTT** goes straight to Air-to-Air and bypasses controller speech recognition. **Selected-channel PTT** transmits on your tuned channel. The host’s team also shares AI broadcasts, callsigns and task assignments.

Everyone needs the same OVERWATCH build and matching recordings. Use v1.00 for public-download lobbies. For a quick test, select Air-to-Air and try a short transmission in both directions. For a 2v2, try speaking on both sides at once. [Multiplayer setup and troubleshooting →](docs/MULTIPLAYER.md)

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

Future work includes a voiced WSO or copilot, naval survivor recovery, more radio and ATC dialogue, improved co-op synchronization, NOVR testing, and performance and installation improvements. [See the detailed roadmap →](docs/ROADMAP.md)

## Development & credits

OVERWATCH by [tommad](https://github.com/tommad) is based on [RadioChatter](https://github.com/lnenad/radiochatter) by Nenad Lukic (lnenad). Substantial AI assistance has been used for code and voice production.

The original OVERWATCH code is open source. The source download includes the code and build instructions for this release. [Source code](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-v1.00-Source.zip) · [Contribution and bug-report guidance](CONTRIBUTING.md)

OVERWATCH is an unofficial Nuclear Option mod.

The project uses NVorbis by Andrew Ward and contributors, Python, and speech model dependencies. The audio bank includes generated performances, Battlefield and Ace Combat voice references, sound effects, and cameo music.

Local diagnostics can contain recognized radio speech; review logs before posting them publicly.
