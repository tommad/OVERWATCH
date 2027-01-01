# Radio, controls & commands

[Manual](README.md) / Radio & commands · [First-flight walkthrough](FIRST-FLIGHT.md)

## Advanced settings

In Nuclear Option, open **Settings → OVERWATCH → Advanced**. Choose Flight, Combat, Ground support, Audio, Reception, HUD, Voice & co-op or System. Select **Apply** to save. **Reset this section** stages the defaults for that section. **Cancel changes** discards all pending edits.

Use **Flight** to check takeoff, approach, landing and procedural Tower calls. Check **Voice & co-op** for the speech worker and multiplayer voice. **System** includes the recorded voices and diagnostic logging. Turning off recorded radio or the speech worker can silence replies. Leave transcript logging off unless you need it for a private test.

F1 Configuration Manager remains available. Its changes apply independently of the game menu. Use it with care, especially for raw voice identifiers, aircraft naming tables and station lists. The player and controller callsigns are fixed by OVERWATCH.

## Four nets

| Net | Main traffic | Use it for |
| --- | --- | --- |
| **Command** | Overwatch, help calls, support coordination, Command's dispatcher and emergency broadcasts | Check-in, tasking, named assists, pictures/vectors, RTB and Overwatch Mayday calls. |
| **Tactical** | Routine ground/naval movements, contacts, engagements and shipboard combat reports | Following the fight without making all routine reports Command traffic. |
| **Air-to-Air** | AI aircraft weapons/defensive/RTB chatter and player coordination | Talking to teammates on either faction. Dedicated Air-to-Air PTT bypasses controller recognition. |
| **Tower** | Your local Tower, Approach or Carrier Control | Callsign delivery, departure, approach, landing and local readbacks. |

Addressing Overwatch or Tower helps the controller route your request; keep your selected net appropriate too. Player Tower voice has local station scope. Some direct replies and own-aircraft/emergency warnings are deliberately audible beyond ordinary monitor rules.

Sinking and abandon-ship calls go out on **Command**, along with Overwatch’s wider loss and support broadcasts and the special pilots’ final calls.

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

### Bind a HOTAS button

In **OVERWATCH > Voice & controls**, click **Bind controls from** to cycle through any device, the connected controllers and keyboard/mouse only. Pick your stick or throttle if several devices report the same button. This filter only affects new bindings.

1. Click the action and wait for the prompt. Press and release your joystick button twice, with a short pause between presses. For a keyboard or mouse, press and release once. Press any shortcut modifiers after capture begins and hold them while pressing the main control. Repeat the same combination for joystick shortcuts. PTT uses a single key or button.
2. Check the displayed button and device before selecting **Apply**. **Escape** cancels capture. Losing focus or waiting 20 seconds also cancels it.
3. Existing bindings stay unchanged until you rebind them. Unity saves a controller slot (J1 to J8), so recheck your bindings after reconnecting devices in another order. A generic JoystickButton value can respond to any device. If your driver only reports generic buttons, use **Any device** or map the button to a keyboard key.

After switching windows or leaving settings, release both PTT buttons before transmitting. A generic joystick binding can overlap a slot-specific binding with the same button number. Choose the specific controller for each action.

Mouse drivers may swap side-button labels. Bind the action to the button you actually want. Keyboard and digital HOTAS buttons can be used; the radial menu does not require a mouse, analog stick or wheel. If a HOTAS hat is exposed only as an analog axis, map it to digital buttons/keys through its normal software.

## Speak a clear request

Use **recipient → your callsign → request**, for example:

> “Overwatch, Falcon one-two, request picture.”

Hold PTT through the sentence, then release normally. Avoid clipping the first word or releasing before your last syllable. The transcript display lets you distinguish a misheard word from an intent/validation problem.

The command parser uses your words, selected net, callsign and current exchange. A request can be declined or need clarification when context is missing.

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

If told to hold, monitor Tower. A pending request follows an updated runway or pad assignment. Changing surfaces does not transfer an issued clearance. Wait for explicit authorization for the new surface. If a hold persists, include the aircraft, field, game mode, and nearby `ATC waiting for clearance` lines from a redacted log in your report.

## Digital radial menu

**Choosing a takeoff type**

Stay on **Tower**. When the controller finishes asking for a takeoff type, **F10** opens **Vertical takeoff** and **Conventional takeoff** directly for 20 seconds. Use the arrows to select and **Enter** to confirm. If the menu was already open on the main or Tower page, move the selection before confirming. **Backspace** returns to **Tower requests**, where **Choose takeoff** reopens the question. If the question expires, request departure again. Wait for the controller to clear you before lifting off.

The menu provides these calls:

- Check in and repeat last.
- Select a help call to accept or decline.
- Tower requests: callsign, departure, approach, landing, field in sight, runway vacated and the current readback.

Tap to open, navigate digitally, confirm to transmit, or back out. Opening/closing alone sends nothing. Disabled entries show why they cannot be used, such as the wrong channel or no valid controller. Requests are validated against the current mission/aircraft; a respawn invalidates an old open menu.

Use **Requests** on Command to declare a Mayday or report a return to base for rearm, fuel, repairs, or a routine recovery. Menu and voice calls follow the same validation.

## Optional kill confirmations

Open **Advanced → Combat**, turn on **Splash confirmations** and select **Apply**. Leave `RecordedCasBriefings` enabled for the recorded numbers. Select Command or monitor the full Command net. The feature is off by default.

A credited kill on a numbered hostile starts a three-second window. OVERWATCH says “Falcon 1-1, splash track 115.” Two kills can produce “Falcon 1-1, splash track 115 and 121.” Three credited kills in that window produce one call such as “Falcon 1-1, splash track 115, 121, and 113.” Each call carries up to five numbers. New kills after that start the next group. No callsign or track number is assigned from damage alone.

## SEAD tasking

On **Command**, request SEAD by voice or select **Requests > Request tasking > Suppress air defenses**. OVERWATCH checks current team tracks within 80 km for an enemy air defense. You can also select an eligible SEAD contact on the map's **TASK** page.

An RWR alert alone supplies no target. Only the game's own warning appears. On track loss, the red assignment marker disappears and OVERWATCH stops providing vectors. Request a new task after your team reacquires the contact.

## Readbacks and prompts

Yellow radio instructions and readback prompts are separate from the dialogue caption area. Chatter should not displace them. Optional spoken readback enforcement is configured in **Voice & controls**. Read back the actual runway/instruction with your callsign; do not copy a tutorial runway into a different clearance.
