# Radio, controls & commands

[Manual](README.md) / Radio & commands · [First-flight walkthrough](FIRST-FLIGHT.md)

## Four nets

| Net | Main traffic | Use it for |
| --- | --- | --- |
| **Command** | Overwatch, help calls, support coordination, Command's dispatcher and emergency broadcasts | Check-in, tasking, named assists, pictures/vectors, RTB and Overwatch Mayday calls. |
| **Tactical** | Routine ground/naval movements, contacts, engagements and shipboard combat reports | Following the fight without making all routine reports Command traffic. |
| **Air-to-Air** | AI aircraft weapons/defensive/RTB chatter and player coordination | Talking to other pilots. The dedicated Air-to-Air PTT does not run AI command recognition. |
| **Tower** | Your local Tower, Approach or Carrier Control | Callsign delivery, departure, approach, landing and local readbacks. |

Addressing Overwatch or Tower helps the controller route your request; keep your selected net appropriate too. Player Tower voice has local station scope. Some direct replies and own-aircraft/emergency warnings are deliberately audible beyond ordinary monitor rules.

**Public .155 exception:** sinking/abandon-ship dialogue still uses Tactical, with a direct-audibility exception. The .157 candidate moves that dialogue to **Command**. Overwatch's wider loss/support broadcasts already use Command.

## Tune versus monitor

Your **selected channel** is your normal transmit/listening focus. A **monitored channel** remains in the receiver after you retune.

To hear Tactical while working Overwatch:

1. Select Tactical.
2. Toggle **Monitor selected channel** on.
3. Return to Command.

Repeat on Tactical to turn its monitor off. You can similarly monitor Air-to-Air, Tower or full Command.

**Command priority** is an additional monitor for priority broadcasts while elsewhere. It is not the full Command receiver and does not guarantee every ordinary crew help call. On Air-to-Air/Tower, enable full Command monitoring if you want the ordinary Command net as well.

With **Separate radio nets**, each net can carry one transmission at a time. Selected traffic lowers monitored traffic to the configured level (35% is the standard mix); monitored audio returns when selected traffic stops. Player voice is intended to take precedence over AI chatter. For a calmer radio, use **Gameplay → Reduced radio congestion** or fewer monitors.

## Default controls

These are shipped defaults, **not overrides of your saved bindings**. Check **Settings → OVERWATCH → Voice & controls**, then **Apply**.

| Action | Default |
| --- | --- |
| Selected-channel PTT / controller speech | `Mouse3` — usually the rear side button |
| Dedicated Air-to-Air PTT | `Mouse4` — usually the forward side button |
| Next channel | `Left Ctrl + Page Up` |
| Previous channel | `Left Ctrl + Page Down` |
| Monitor selected channel | `Numpad 5` |
| Toggle priority Command monitor | `Numpad 0` |
| Open/close digital radial menu | `F10` |
| Previous/next menu choice | `Left` / `Right` arrows |
| Alternate menu previous/next | `Up` / `Down` arrows |
| Confirm menu choice | `Enter` |
| Back / close menu | `Backspace` |

Mouse drivers may swap side-button labels. Bind the action to the button you actually want. Keyboard and digital HOTAS buttons can be used; the radial menu does not require a mouse, analog stick or wheel. If a HOTAS hat is exposed only as an analog axis, map it to digital buttons/keys through its normal software.

## Speak a clear request

Use **recipient → your callsign → request**, for example:

> “Overwatch, Falcon one-two, request picture.”

Hold PTT through the sentence, then release normally. Avoid clipping the first word or releasing before your last syllable. The transcript display lets you distinguish a misheard word from an intent/validation problem.

The local interpreter can help recover context, but it does not authorize invented targets, clearances or game facts. A request can still be declined or need clarification when the context is missing.

### Overwatch examples — Command

Replace **Falcon one-one** and the example crew with your real identities.

| Intent | Example |
| --- | --- |
| Check in | “Overwatch, Falcon one-one, checking in. On station and available for tasking.” |
| Radio check | “Overwatch, Falcon one-one, radio check.” |
| Repeat last | “Overwatch, Falcon one-one, say again your last.” |
| Picture | “Overwatch, Falcon one-one, request picture.” |
| Vector to selected target | “Overwatch, Falcon one-one, request vector to target.” |
| Vector home | “Overwatch, Falcon one-one, request vectors home.” |
| Close air support tasking | “Overwatch, Falcon one-one, request close air support tasking.” |
| Accept named help | “Overwatch, Falcon one-one, inbound to assist Hunter three.” |
| Direct crew acceptance | “Hunter three, Falcon one-one, inbound to assist.” |
| Decline a crew | “Hunter three, Falcon one-one, unable to assist.” |
| Hear the target brief | “Overwatch, Falcon one-one, send the targets.” |
| Cancel current task | “Overwatch, Falcon one-one, cancel my current task.” |
| Naval resupply | “Overwatch, Falcon one-one, en route to resupply Albacore one.” |
| RTB for rearm | “Overwatch, Falcon one-one, returning to base for rearm.” |
| RTB for fuel | “Overwatch, Falcon one-one, returning to base for fuel.” |
| RTB for repairs | “Overwatch, Falcon one-one, returning to base for repairs.” |
| Routine RTB | “Overwatch, Falcon one-one, returning to base.” |
| Mayday | “Overwatch, Falcon one-one, Mayday, Mayday, Mayday. Requesting emergency assistance.” |
| End an emergency | “Overwatch, Falcon one-one, cancel my Mayday.” |
| Reduce routine Overwatch traffic | “Overwatch, Falcon one-one, radio quiet.” |
| Restore normal Overwatch traffic | “Overwatch, Falcon one-one, resume normal calls.” |

Named assists require a real available requester. Resupply requires a current requesting ship; saying it does not create a supply task for any arbitrary vessel. Pictures/vectors require game information the controller can actually use.

### Tower / Approach examples — Tower

| Intent | Example |
| --- | --- |
| First callsign assignment | “Maris Tower, unassigned aircraft on the apron. Requesting departure clearance and callsign.” |
| Departure | “Maris Tower, Falcon one-one, ready for departure.” |
| Approach | “Maris Approach, Falcon one-one, inbound to Maris Airport, requesting approach.” |
| Landing | “Maris Tower, Falcon one-one, requesting landing.” |
| Field in sight | “Maris Tower, Falcon one-one, field in sight.” |
| Runway vacated | “Maris Tower, Falcon one-one, runway vacated.” |
| Readback | “Cleared for takeoff, runway two-four, Falcon one-one.” — only if that is the clearance received. |
| Emergency arrival | “Maris Tower, Falcon one-one, inbound as an emergency aircraft. Requesting landing.” |

Use **Carrier Control** when that is your controller. Carrier/VTOL instructions depend on the aircraft, landing site and current traffic; a phrase does not bypass those checks.

## Digital radial menu

In **public .155**, the menu provides:

- Check in and repeat last.
- Select a help call to accept or decline.
- Tower requests: callsign, departure, approach, landing, field in sight, runway vacated and the current readback.

Tap to open, navigate digitally, confirm to transmit, or back out. Opening/closing alone sends nothing. Disabled entries show why they cannot be used, such as the wrong channel or no valid controller. Requests are validated against the current mission/aircraft; a respawn invalidates an old open menu.

**Staged .157:** a **Requests** submenu adds Mayday and returning for rearm, fuel, repairs or routine RTB on Command. It is not in the public .155 ZIP yet. These use the same voice-command handling rather than a separate task/clearance shortcut.

## Readbacks and prompts

Yellow radio instructions and readback prompts are separate from the dialogue caption area. Chatter should not displace them. Optional spoken readback enforcement is configured in **Voice & controls**. Read back the actual runway/instruction with your callsign; do not copy a tutorial runway into a different clearance.
