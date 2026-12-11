# Feature guide

[Manual](README.md) / Features · [Public/staged build status](RELEASE-STATUS.md)

## A radio system tied to the battle

OVERWATCH combines recorded performances, reusable actor/callsign/number components and game-state-driven dialogue. A change of tone, target report or alarm should relate to something happening in the mission. This is more than a looping radio soundtrack.

Recorded dialogue and model services are separate. Common supported exchanges can use the recorded bank without live voice synthesis. Speech recognition turns your microphone input into text; contextual interpretation can help recover a supported intent. Neither a model nor an impressive radio read is permission to invent a clearance, friendly airfield or confirmed kill.

## Overwatch, Command and tasking

**Overwatch** is the player-facing controller: check-ins, task requests, pictures, vectors, support coordination, target briefs and recovery information.

**Command's dispatcher** is a distinct voice with identifying tones. It announces supported mission messages, friendly base gains/losses and tactical/strategic authorization changes. These are matched to game events; a mass nuclear-launch warning requires confirmed launch conditions, not merely an authorization message. Supported missile alerts name the threatened friendly base and include an identified aircraft/source track when the game makes that information available.

The public bank includes the recorded mission-message set, but .155 has a known priority/queue problem that can prevent Command announcements playing in a busy net. The repair is staged, not in the public ZIP.

### Types of work

| Task | What to expect |
| --- | --- |
| **Named assist** | A ground/naval requester, controller handoff, crew reply and actionable threat information when available. |
| **Close air support** | Assigned contacts/tracks, bearing/range and updates tied to the accepted task. A lost contact is not automatically a confirmed kill. |
| **Counter-battery** | A request caused by indirect fire, with a suspected launcher area to search. The red search circle is deliberately approximate. |
| **Strike opportunities** | Observed targets; related nearby/grouped targets can be presented together. The board does not reveal every unseen enemy. |
| **Naval resupply** | A current eligible ship's supply request, navigation and completion based on delivery/ammunition evidence at that ship. Small expendable boats do not generate the same routine resupply traffic. |
| **Broken Arrow** | An airfield-defense emergency gated by real capture pressure, a ground breach, critical losses and available recorded coverage. It is intentionally rarer than an ordinary support call. |

Requests may expire, be stood down, become unserviceable, or already belong to another player. Naming a new eligible crew can switch your assist with an acknowledgement. Normal RTB reporting is not an automatic task cancellation.

## The map TASK page

Open the tactical map and select **TASK** beside it. Help calls sort ahead of ordinary mission opportunities. Assigned/urgent entries are distinguished, with explicit state labels such as **YOUR TASK**, **RESERVING**, **URGENT**, **CRITICAL** or **EMERGENCY**. Another player's assignment is shown as owned elsewhere.

Use the filters for **All**, **Help**, **Missions** and **Assigned**. Select an entry for details, then use the applicable **accept**, **brief**, **cancel** or **locate** action. Locate briefly highlights the requesting friendly unit where appropriate. Check the separate HUD markers for the task you actually accepted.

The status text is the reliable guide; colors and labels can be refined between candidates. In .155 help entries use an amber emphasis rather than a promise of the proposed blue/red redesign.

## Ground and aircraft chatter

Ground crews have role-based identities, assigned voices and personality/delivery variants. Routine reports include movement/checkpoints, observed contacts and engagements. Combat conditions can increase urgency and change the background treatment. Distress, friendly-fire reactions and last-stand/Broken Arrow dialogue are separate from calm routine traffic.

Aircraft have contact, weapons, defensive, distress and RTB dialogue, with plane mask or helicopter turbine treatments where applicable. Reports distinguish rearm, fuel, damage and routine return. “Bingo” and “Winchester” belong to their appropriate states rather than every RTB.

Professional and less restrained personalities have different wording. Some dialogue contains strong language. Turn down routine activity with **Reduced radio congestion** instead of turning off the help/emergency systems.

## Naval sound and conditions

Large ships use a control-room treatment; smaller boats have boat/engine/gunfire backgrounds. Shards/Makos use the warship treatment. The bank includes general-quarters announcements, real alarm variants, missile warnings, brace-for-impact calls, hit acknowledgements, condition reports and sinking/abandonment dialogue.

- A live inbound missile can keep its warning bed beneath later ship speech.
- Brace calls require evidence of a threatening likely impact; they are not a generic alarm on every contact.
- Hit/condition reporting does not require the player to have accepted an assist first.
- Damage/fire/flooding wording is selected through the mod's condition/evidence logic; it does not add a new physical flooding or damage-control simulation to the game.
- Abandon-ship transmissions are intended to finish. Ships do not use the aircraft/ground mid-transmission death-explosion gag.
- Overwatch can confirm a loss and request helicopters to search for survivors. This radio request is not a claim that 2.0 AI rescue task execution has been implemented.

Sinking/abandon-ship routing changes from Tactical to Command in staged .157. See [release status](RELEASE-STATUS.md).

## Tower, Approach, carriers and emergencies

Tower provides first-time callsign delivery, departure/arrival requests, native/host traffic checks, sequencing and runway clearances. **Approach** handles the wider sector; smaller fields can share a parent's Approach sector while retaining their own local Tower zone. Both stay on the Tower channel.

Local ATC zones are shown on the map. They are operational boundaries, separate from relay reception range. The controller for your position and the destination can differ until the handoff is complete.

Carrier launch/recovery and VTOL-pad procedures use compatible sites and distinct instructions. Emergency arrivals can receive an “emergency aircraft” acknowledgement. Overwatch's player Mayday recovery vectors choose a usable **friendly airfield**; they do not grant landing clearance or choose a carrier just because it is closer.

Friendly tower losses can produce station-specific threat/impact sequences, radio checks and Command/CEV-response requests. Nuclear destruction has separate panic/confirmation dialogue. These depend on friendly station identity and the actual observed loss, not simply any explosion near a field.

Native traffic can still produce edge cases. The .157 candidate repairs on-runway queue numbering and an intermittent post-takeoff handoff; .155 should not be treated as final ATC validation.

## Reception and relays

The cockpit panel shows reception as a **percentage**, plus connection/path information. Friendly radar infrastructure, eligible airborne radar aircraft, large warships and friendly land bases can contribute coverage.

| Relay | Default base range |
| --- | --- |
| Ground radar relay | 30 km |
| Large naval relay | 20 km |
| Friendly land airfield with an operational identified tower | 30 km |
| Friendly land-base command-post fallback without a working tower | 20 km |

Receiver altitude and relay height modestly extend these gameplay ranges; the table is not an exact hard-edge circle in every flight condition. Relay overlays appear on hover to avoid filling the map with overlapping range circles. Capturing an eligible base activates friendly coverage; tower loss can reduce it to command-post coverage.

Poor reception adds the radio-filtered static/breakup treatment and intermittent speech loss. This is a receiver-coverage model, **not a full terrain/line-of-sight or every-transmitter simulation**. A mission with no deployed infrastructure can retain direct communications, so destroying a random tower is not a universal bad-signal test.

## HUD, captions and settings

The cockpit radio display shows the selected station/net and monitored activity. An expanded view can show more receiving speakers. Styled subtitles identify the speaker/channel, page longer calls and keep yellow actionable instructions/readback prompts in a separate area.

Settings cover radio volume/chirps/filtering, monitor ducking, PTT and menu bindings, microphone, interpreter hardware, HUD position/scale, caption width/position/backdrop, reception, routine congestion and cameo toggles. Select **Apply** after edits. The in-game Tutorial uses your saved bindings.

The NOVR surface shares radio state, captions, prompts and menu behavior with the desktop system. Physical headset readability/input still need a real playtest; implementation is not a claim of verified support for every headset/VR mod version.

<details>
<summary><strong>Optional special pilots — spoilers</strong></summary>

**Lawnmower One**, **Dominican Papi Six-Niner** and **Solo** have character dialogue, Overwatch exchanges, reactions and optional music. They use eligible existing friendly AI aircraft rather than spawning a new aircraft or changing its AI orders.

The default is one **10% chance roll per mission**, at most one selected special pilot, and only when the character has an eligible aircraft. It is approximately one in ten eligible missions, not guaranteed every tenth mission or a fresh roll on every spawn. Individual characters and music can be disabled.

</details>

## What belongs to 2.0

Coordinated AI flights, an AI accepting and executing your tasks, mission-specific wingmen, autonomous rescue dispatch and a broader AI/logistics overhaul are **2.0 plans**. The 1.0 radio/task foundation must not be mistaken for those AI behaviors already existing.
