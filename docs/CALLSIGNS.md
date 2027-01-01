# Callsign guide

[Manual](README.md) / Callsigns · [Radio examples](RADIO-AND-COMMANDS.md)

## Player callsigns

The host assigns these callsigns to players on the host’s team. Players on either team can use teammate voice radio. [Multiplayer radio](MULTIPLAYER.md)

| Player | Assigned radio identity |
| --- | --- |
| Host | **Falcon 1-1** |
| First joining teammate | **Falcon 1-2** |
| Next teammate | **Falcon 1-3**, then successive slots |

The host reserves identities using the game's player join order, independently of who speaks first. Tower's clearance-delivery exchange tells you the reserved callsign. Asking first does not let a client steal the host's slot.

- Your callsign belongs to **you**, not the aircraft you spawned in.
- It stays consistent across respawns in the same session; you do not request a new one after every death.
- A recognized reconnect to the **same running host session** keeps the slot. Starting a new session resets the roster.
- Departed players' slots are not handed to a different person during that session. A recycled network player ID is checked against identity.
- Duplicate assignments are rejected. The protocol supports slots **1–64**; this is not a claim that the game supports 64 simultaneous players.
- Single-player radio uses **Falcon 1-1**. OVERWATCH ignores old `PlayerCallsign` values, including those imported from legacy settings. In multiplayer the host assigns the Falcon slot. This keeps tower delivery and AWACS responses aligned with the recorded voices.

For example, **Falcon 1-3** means the third player slot. **Viper 3-1** is an AI flight identity and does not mean that player.

## AI aircraft and helicopters

Families are chosen from the aircraft's role/model/payload. The list below describes standard defaults; role pools and exact type overrides are configurable.

| Aircraft / role | Family |
| --- | --- |
| Cricket / light counter-insurgency | **Junebug** |
| Cavalier | **Mustang** |
| Compass | **Colt** |
| Vagrant | **Bandit** |
| Revoker/Vortex and fighter role | **Viper** |
| Ifrit and interceptor role | **Hornet** |
| Eclipse / fleet interceptor | **Maverick** |
| Ternion / heavy multirole | **Warlock** |
| Attack aircraft, including recognized A-10-style models | **Hawg** |
| Darkreach / strategic bomber | **Mystic** |
| Alkyon / supersonic bomber | **Spectre** |
| Tarantula / heavy VTOL | **Donkey** |
| Ibis / transport helicopter | **Dustoff** |
| Knockout / scout helicopter | **Scout** |
| Kukri / heavy attack helicopter | **Gunfighter** |
| Other attack helicopters | **Cujo** |
| Radar-equipped Medusa/Chimera or AWACS role | **Wizard** |
| Electronic warfare | **Mage** |
| Cargo/transport aircraft | **Bigbird** |
| Unclassified aircraft | **Nomad**, unless a more specific role/override applies |

### Aircraft numbering and replacement

Normal AI aircraft identities use **family + flight number + “-1”**, such as **Viper 4-1**. Each configured pool rotates through flights **1–11**, skipping active names. A replacement advances through the pool instead of constantly reviving the same native name. A compatible unused native name can seed that rotation once.

If every normal name in that role's pool is occupied, higher flight numbers are allowed to avoid duplicates. Subsequent allocations return to the normal pool when a slot is available. This is an identity allocator, **not an AI flight-formation system**: the suffix does not mean the mod has created a coordinated multi-aircraft flight.

## Ground crews

Ground groups can represent a formation/convoy, not necessarily one vehicle. Membership is retained when a convoy stops or loses its leader. Names are kept distinct and issued ground identities are not immediately recycled onto an unrelated crew.

| Role | Family |
| --- | --- |
| Armor / tanks | **Hunter** |
| Mechanized / IFV / APC | **Ghost** |
| Air defense | **Sentinel** |
| Transport convoy | **Packhorse** |
| Reconnaissance | **Pathfinder** |
| Artillery / MLRS | **Hammer** |
| Engineering / CEV | **Wrench** |
| Fuel logistics | **Texaco** |
| Ammunition logistics | **Arsenal** |
| General/unclassified ground family | **Nomad** |

The cast bank assigns all ten families **1–50**. That is identity coverage, not 500 separate actors or a promise that every identity has a unique full recording for every event. Some calls use actor-specific reusable components and recorded callsigns; coverage/delivery differs by event. Larger unplanned identity counts do not magically create new recordings.

## Naval callsigns

Ships use a family and integer, for example **Albacore 2**, without the aircraft “-1” suffix.

| Ship / role | Family | Named cast coverage |
| --- | --- | --- |
| Cursor / flatdeck carrier | **Flounder** | 1–5 |
| Hyperion / fleet carrier | **Leviathan** | 1–5 |
| Annex / assault carrier | **Gator** | 1–5 |
| Devotion / escort carrier | **Orca** | 1–5 |
| Andromeda / cruiser | **Kraken** | 1–5 |
| Dynamo / destroyer | **Barracuda** | 1–5 |
| Argus/Ironside / frigate | **Albacore** | 1–5 |
| Shard / corvette | **Mako** | **1–10** |
| Styx / missile cutter | **Moray** | 1–5 |
| Manticore / gunboat | **Stingray** | 1–5 |
| Atlas / supply ship | **Manatee** | 1–5 |
| Recognized landing craft | **Skipper** | 1–5 |
| Patrol boats | **Puffer** | 1–5 |

That is a **70-ship named bank**. Unknown/modded ships use role/size fallbacks; that does not guarantee extra bespoke audio beyond the bank. Shards use the warship treatment, not the small-boat sound bed.

## Towers and modded units

Towers are identified by their location, such as **Maris Tower**, **Bifurca Tower**, **Kilo Niner Two Control** or **Farm Control**. Approach uses a related sector name. The assigned voice remains consistent for that location. Carrier operations use **Carrier Control**.

Modded units do not need to appear in a fixed list just to receive a callsign. The classifier checks identifiers, role/capabilities and, for ships, size. An exact **type override** can take precedence over the default pool. If a modded aircraft gets the wrong family, report its full display name/type code rather than changing random recorded files.

In multiplayer the host shares the radio roster, so peers should agree on the unit's identity. Callsigns can be shown on friendly map/aircraft labels when their HUD settings are enabled.

### Configure an exact type override

Close the game and back up `BepInEx/config/com.lnenad.radiochatter.cfg`. The **Callsigns** section accepts exact type code, definition key or display-name mappings:

```ini
[Callsigns]
TypeOverrides = A-10E=Hawg;Custom Patrol Boat=Puffer
```

Those are examples: use the actual identifier supplied by the vehicle mod. Separate rules with semicolons; a slash such as `Hawg/Viper` defines a name pool. Existing exact overrides take priority over the role pool. `RolePools` in the same section changes role-wide defaults.

Changing a name pool does not record that name, create a new actor or change the aircraft's AI behavior. Prefer an existing voiced family when you want complete radio coverage, and keep host/client configurations consistent when testing a custom vehicle.

## Ground number reuse

The host (or the solo game) reuses the lowest available number in a callsign pool. A number stays reserved for at least 30 seconds after its unit or formation disappears. Support requests and pending radio traffic can extend that wait. If all 50 recorded numbers in a family are busy, the next crew keeps a distinct higher number. A call without a recording stays silent.
