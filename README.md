<p align="center">
  <img src="docs/assets/overwatch-banner.svg" alt="OVERWATCH — Radio Chatter Enhanced for Nuclear Option. Every callsign has a story." width="100%">
</p>

<p align="center"><strong>A battlefield you can hear. Crews you can answer. A reason to stay on the net.</strong></p>

<p align="center">
  <a href="https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v0.1.9.155"><strong>Download the playtest</strong></a> ·
  <a href="docs/INSTALLATION.md">Install guide</a> ·
  <a href="docs/FIRST-FLIGHT.md">Your first flight</a> ·
  <a href="docs/README.md">Full manual</a> ·
  <a href="docs/TROUBLESHOOTING.md">Get help</a>
</p>

---

## Every callsign has a story

**OVERWATCH — Radio Chatter Enhanced** brings a connected radio system to **Nuclear Option**. Ground crews report contacts and call for help. Aircraft call their weapons and announce their return. Ships sound alarms, report damage and request support. Tower manages your departure and arrival, while Overwatch turns what is happening in the battle into tasking you can act on.

Answer with your microphone, pick up a named assist, hear the handoff and work the assigned threat. You can also use the digital radio menu and map task board for their supported requests.

> **Public playtest: 0.1.9.155.** This download is an installer/audio delivery test, with known gameplay issues. It is **not the final 1.0 release**. Newer .156/.157 fixes are staged locally and are not included in this download. [Build status →](docs/RELEASE-STATUS.md)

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
| **Local speech tools** | Local recognition and contextual interpretation, with a compact CPU path and NVIDIA options. No player API subscription required. |
| **Rare special pilots** | Optional character encounters and Overwatch conversations, with individual toggles and music controls. |

[Explore the features and their limits →](docs/FEATURES.md)

## Start here

1. **[Install the playtest](docs/INSTALLATION.md).** The small setup ZIP downloads the radio/model bank on first launch. Allow about **10.3 GB of downloads** and **15.6 GB free on the chosen data drive**.
2. **Open Settings → OVERWATCH.** Choose your microphone, check service readiness, set your bindings and select **Apply**. The **Tutorial** tab uses your saved controls.
3. **[Get your callsign and fly](docs/FIRST-FLIGHT.md).** Start on Tower, request your callsign, obtain departure clearance, then check in with Overwatch on Command.
4. **[Listen and respond](docs/RADIO-AND-COMMANDS.md).** Use the actual callsign of the crew requesting help. Listen for acknowledgement and briefing before working the task.

**NOMM status:** stock NOMM is the target manager, but OVERWATCH is **not yet in the default catalog**. Catalog review and the visible Install-button test remain open. Use the documented manual setup route for now. GitHub's “Source code” ZIP is not an installer.

## Know your callsign

**Players** use Falcon identities: the host is **Falcon 1-1**, the next joining player is **Falcon 1-2**, and so on. The host reserves them in join order. Tower delivers your assignment; it stays with you across respawns in that session. Reconnecting to the same host session retains it when your identity is recognized.

**AI units** use role-based families: Hunter for armor, Sentinel for air defense, Viper for fighters, Mako for corvettes, and many more. **Viper 3-1** uses a different numbering system from player **Falcon 1-3**. AI aircraft normally rotate through flights **1–11**, using higher numbers only when the normal pool is occupied.

[Player rules, ground/air/naval tables and modded aircraft →](docs/CALLSIGNS.md)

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
| See public-build limitations and staged changes | [Release status & checklist](docs/RELEASE-STATUS.md) |

## Development & credits

Developed by **[tommad](https://github.com/tommad)**, derived from **[lnenad's RadioChatter](https://github.com/lnenad/radiochatter)** with redistribution permission confirmed by the maintainer. Substantial AI assistance has been used for code and voice production.

Public source matches the **.155** baseline; documentation also labels staged work. Game source is in `src/`, setup in `setup/`, service entry points in `services/`, and decoder source/notices in `third-party/`.

```powershell
./Build.ps1 -GameDir "C:/your/Nuclear Option"
```

Supply your own game/BepInEx reference assemblies. No game-owned DLLs are included in this repository; byte-reproducible builds are not claimed. See [contribution and bug-report guidance](CONTRIBUTING.md).

Nuclear Option, BepInEx, NOMM and referenced games/creators are separate projects; no affiliation or endorsement is claimed. NVorbis retains its MIT license. Models, performances and other assets retain their respective terms; source availability does not grant a blanket reuse license. See [NOTICE.md](NOTICE.md).

The public mod contains **no private playtester management agent, remote access, device pairing or personal credentials**. Local diagnostics can contain recognized radio speech; review logs before posting them publicly.
