# Troubleshooting

[Manual](README.md) / Troubleshooting · [Known build issues](RELEASE-STATUS.md) · [Report a bug](https://github.com/tommad/OVERWATCH/issues/new/choose)

## Start with the status display

Check **build number, recordings, recognition, microphone and radio panel** separately. “A process is running” is not proof that the service answered health checks. An indexed bank is not proof that speech recognition is ready.

Use the [first-flight](FIRST-FLIGHT.md) sequence with one clear request before debugging a long combat exchange.

| Symptom | First checks |
| --- | --- |
| No settings entry or plugin loading | BepInEx 5 x64 loaded; correct folder nesting; only one `RadioChatter.dll`. |
| Welcome screen appears every launch | Confirm that you can save settings and that you are launching the same mod profile and game copy. |
| Recognition NOT RESPONDING | Wait through warm-up; check the actual microphone, runtime/data completeness and service error. |
| Sidecar unavailable | Check recordings, recognition separately; inspect the startup error before launching more service copies. |
| No cockpit panel | Enter an aircraft cockpit; enable Show radio panel; check scale/position and headset versus desktop surface. |
| Quiet monitored channels | Correct monitor enabled; check radio volume and monitored-during-selected volume; note whether selected traffic really is silent. |
| No Command dispatcher announcements | Command announcements enabled, appropriate receiver or Command monitor enabled. |
| No assist brief | Request still available, accepted assignment shown on the map task board. |
| Co-op audio-pack mismatch | Confirm every player has the same build and complete matching recordings. |
| Can’t hear a teammate | Confirm you share a faction, check the transmitter’s PTT and microphone, and tune to or monitor the same net. For Tower, check the station as well. |
| Crates vanish without completion | Check delivery to the assigned ship, not disappearance alone. Another unit can receive supplies. |

## Setup or installation fails

Read the **exact phase/message** and note free space on **both C: and the game/data drive**. Download, installed-file checking, extraction and final verification are different phases.

- Close the game before replacing plugin/runtime files.
- If an optional NVIDIA model download was interrupted, retry from Optional add-ons after checking free space.
- If copying reports access denied, a running game or owned Python/service process can still hold a runtime file. Close the normal game/service first. Do not indiscriminately terminate every Python process on the PC.
- “Cannot create a file when that file already exists” needs its operation/path from logs; it is not automatically evidence of a bad download. Keep that message and the surrounding log.
- Do not delete your data bank, saved controls or the entire BepInEx folder as the first repair.

The [installation guide](INSTALLATION.md) explains the correct ZIP and folder layout. For manual installation, use **OVERWATCH-1.12.1-NO-0.35-Full.zip**. The archive creates the plugin folder when extracted into the game folder.

## Recognition not ready, wrong input or bad transcripts

1. Open **Settings → OVERWATCH → Voice & controls**, choose the input and click **Test microphone**. Speak for five seconds without holding PTT. The test checks local audio, then discards it. Select **Apply** to keep the device. If there are no samples, check the Windows input meter and microphone access for desktop apps.
2. Wait for recognition **READY**.
3. Use selected-channel PTT for Overwatch/Tower. Dedicated Air-to-Air PTT intentionally does not run AI recognition.
4. Say a short call: **“Overwatch, [your callsign], radio check.”**
5. Read the displayed transcript. If the text is wrong, report the spoken phrase and recognized text. If it is right but the response is wrong, report that as intent/handling rather than merely a microphone problem.

Repeated “say again” can mean a misheard phrase, the wrong callsign or station, or a request that is unavailable in the current context.

## Sidecar unavailable, but some speech still works

The recognition service turns your microphone audio into text. The bundled recordings can still play if recognition is unavailable.

Check recognition status and the startup error before opening another copy of the service. If a runtime failed to launch, report the file/dependency error. Do not download random model packages into the live plugin folder.

## Throttle buttons or double presses

Under **Voice & controls**, select **Any device**, click a radio action and select **Game**. Hold the button, click its **HELD** row and select **Apply**. If the controller is missing at the main menu, try again in a solo flight. Avoid buttons already assigned to flight actions. For identical devices or POV hats, try **DirectInput**.

**Repeat delay** filters repeated menu commands. Start with 200 ms and increase it if a single press still skips options. Zero disables filtering. PTT responds immediately.

## Missing HUD or prompts

- The compact radio display is cockpit-only by design; it is not expected over every external camera or menu.
- In **HUD**, enable **Show radio panel**, check scale/position, and apply changes.
- Captions and yellow instructions/readbacks have separate controls/areas. A hidden caption is not proof the actionable prompt is hidden too.
- In NOVR, enable **Headset radio surface** and check its distance/scale. Desktop success does not establish headset success.
- If bindings stop responding, first check game focus, typing fields, pause/settings/map state and overlapping game/HOTAS bindings. Report which bindings failed and whether PTT still worked.

## Stuttering when processing speech

Note whether the hitch occurs **while holding PTT, when releasing it, during transcription, or during a reply**. These point to different components.

If the optional NVIDIA speech model causes a hitch, select the bundled **CPU** model under **Settings → OVERWATCH → Optional add-ons**, then restart. AMD and Intel graphics use CPU recognition.

Report GPU model/VRAM, CPU/RAM, chosen backend, game FPS before/during the event and service state. A successful health check is not a performance benchmark. Do not assume any particular RTX model makes every local model configuration inexpensive to run.

## Radio replies or briefings are missing

For Overwatch, select Command and identify yourself. For Tower, verify the current station/Approach area. For a named assist, use the exact requesting crew and check that the board shows your assignment.

If the brief or announcement still goes missing, include the target location, callsign and approximate time in your report.

## Recognition works but the controller stays silent

Check the log for a successful speech command followed by an unavailable recording. Older builds could use a custom single-player identity without matching audio. On those builds, close the game, back up the config and restore `PlayerCallsign = Falcon 1-1` under `[General]` in `BepInEx/config/com.tommad.overwatch.cfg`. Builds with the callsign fix ignore this legacy value. Multiplayer continues to use the host assignment.

## Updates and bug reports

Open **Settings → OVERWATCH → Support**. **Check now** looks up the latest stable GitHub release. Automatic checks are on by default and run once per launch at the main menu after onboarding. GitHub receives a normal HTTPS request and the connecting IP address. Toggle **Auto check** off to stop startup requests. **Open GitHub releases** opens the official releases page. Download and install updates with the game closed.

Describe the issue in up to 1,200 characters. If you want a reply, enter your **Discord username** in the optional box. Use your username, not a display name. The preview shows the name exactly as it will appear in the attachment. Anyone in the support channel can read it. Leave it blank to omit it. Select **Review report and log**. The preview contains the mod and game versions, your description and up to 16,000 characters of recent OVERWATCH entries from the last 256 KiB of `BepInEx/LogOutput.log`. Missing or locked logs are marked as unavailable. Check every page. Filters omit common private lines but can miss identifying details. Go back to edit or use **Copy report** to remove more details manually. Copying places the preview on your clipboard.

**Send log to Discord** uploads that preview to the displayed relay for the OVERWATCH support channel. Channel members can read the attachment. The relay provider receives the request and the connecting IP address for rate limiting. The mod sends no audio files, configuration files or full log. If delivery is unconfigured or fails, copy the preview and share it manually with support. The mod never retries automatically.

## Useful logs and a useful report

The standard plugin log is **`BepInEx/LogOutput.log`** under the game folder. If a setup/service failure produces an additional log, include the relevant section and exact path/message. If a private playtest support collector was supplied separately, follow that tester's instructions; it is not part of the public mod.

Include:

1. Exact OVERWATCH/game build and installation route.
2. Mission, host/client/single-player role, callsign, channel and Tower station.
3. Approximate time and the words you said versus recognized text/response.
4. Expected behavior, actual behavior and whether it repeats.
5. Hardware and recognition backend for performance problems. For co-op, include each player’s build, team, selected channel and Tower station.

Review logs before uploading: they can contain recognized speech, local paths and player names. Leave out API keys, private webhooks, pairing credentials and `local-runtime.json`. Use the [bug-report template](https://github.com/tommad/OVERWATCH/issues/new/choose) so the essential details are not lost.
