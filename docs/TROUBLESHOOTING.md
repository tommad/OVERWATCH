# Troubleshooting

[Manual](README.md) / Troubleshooting · [Known build issues](RELEASE-STATUS.md) · [Report a bug](https://github.com/tommad/OVERWATCH/issues/new/choose)

## Start with the status display

Check **build number, recordings, recognition, interpreter, microphone and radio panel** separately. “A process is running” is not proof that the service answered health checks. An indexed bank is not proof that speech recognition is ready.

Use the [first-flight](FIRST-FLIGHT.md) sequence with one clear request before debugging a long combat exchange.

| Symptom | First checks |
| --- | --- |
| No settings entry or plugin loading | BepInEx 5 x64 loaded; correct folder nesting; only one `RadioChatter.dll`. |
| Setup appears every launch | Same active data folder; completed verification; not launching a second mod profile/game copy. |
| Recognition NOT RESPONDING | Wait through warm-up; check the actual microphone, runtime/data completeness and service error. |
| Sidecar unavailable | Check recordings, recognition and interpreter independently; inspect the startup error before launching more service copies. |
| No cockpit panel | Enter an aircraft cockpit; enable Show radio panel; check scale/position and headset versus desktop surface. |
| Quiet monitored channels | Correct monitor enabled; check radio volume and monitored-during-selected volume; note whether selected traffic really is silent. |
| No Command dispatcher announcements | Command announcements enabled, appropriate receiver/monitor; public .155 also has a known queue issue. |
| No assist brief | Request still available, accepted assignment shown; public .155 has a known missing-location recording failure. |
| Co-op audio-pack mismatch | Same build **and complete bank** on both PCs, not just matching DLL labels. |
| Crates vanish without completion | Check delivery to the assigned ship, not disappearance alone. Another unit can receive supplies. |

## Setup or installation fails

Read the **exact phase/message** and note free space on **both C: and the game/data drive**. Download, installed-file checking, extraction and final verification are different phases.

- Close the game before replacing plugin/runtime files.
- Allow pause/resume/retry to reuse verified files. Do not start another installer at the same time.
- If copying reports access denied, a running game or owned Python/service process can still hold a runtime file. Close the normal game/service first. Do not indiscriminately terminate every Python process on the PC.
- “Cannot create a file when that file already exists” needs its operation/path from logs; it is not automatically evidence of a bad download. Keep that message and the surrounding log.
- Do not delete your data bank, saved controls or the entire BepInEx folder as the first repair.

The [installation guide](INSTALLATION.md) explains the correct ZIP and folder layout. GitHub's source archive and raw part files are not substitutes for the setup package.

## Recognition not ready, wrong input or bad transcripts

1. Choose the microphone in **Voice & controls** and select **Apply**. Check Windows' recording device too.
2. Wait for recognition **READY**, not just interpreter READY.
3. Use selected-channel PTT for Overwatch/Tower. Dedicated Air-to-Air PTT intentionally does not run AI recognition.
4. Say a short call: **“Overwatch, [your callsign], radio check.”**
5. Read the displayed transcript. If the text is wrong, report the spoken phrase and recognized text. If it is right but the response is wrong, report that as intent/handling rather than merely a microphone problem.

The interpreter can help ambiguous supported requests but is not a guarantee of understanding arbitrary conversation. Clear direct requests should not have to wait for model reasoning. Repeated “say again” can also mean the wrong callsign, station, unsupported context or unavailable task.

## Sidecar unavailable, but some speech still works

Recorded playback, recognition, interpretation and generated fallback are separate parts of the system. A missing generated-voice service does not necessarily mean prerecorded radio is absent. Conversely, hearing prerecorded chatter does not prove your microphone can be transcribed.

Finish setup, inspect the service state/error and avoid opening duplicate launchers until you know which component failed. If a runtime failed to launch, report the file/dependency error. Do not download random model packages into the live plugin folder.

## Missing HUD or prompts

- The compact radio display is cockpit-only by design; it is not expected over every external camera or menu.
- In **HUD**, enable **Show radio panel**, check scale/position, and apply changes.
- Captions and yellow instructions/readbacks have separate controls/areas. A hidden caption is not proof the actionable prompt is hidden too.
- In NOVR, enable **Headset radio surface** and check its distance/scale. Desktop success does not establish headset success.
- If bindings stop responding, first check game focus, typing fields, pause/settings/map state and overlapping game/HOTAS bindings. Report which bindings failed and whether PTT still worked.

## Stuttering when processing speech

Note whether the hitch occurs **while holding PTT, when releasing it, during transcription, during interpretation, or during a reply**. These point to different components.

Start with **Interpreter hardware: Auto**; try **CPU** for the compact interpreter when GPU contention is suspected. Recognition has a CPU path as well. The public AMD path is CPU-based; AMD GPU acceleration is not advertised as verified.

Report GPU model/VRAM, CPU/RAM, chosen backend, game FPS before/during the event and service state. A successful health check is not a performance benchmark. Do not assume any particular RTX model makes every local model configuration inexpensive to run.

## Radio replies or briefings are missing

For Overwatch, select Command and identify yourself. For Tower, verify the current station/Approach area. For a named assist, use the exact requesting crew and check that the board shows your assignment.

In **public .155**, two known issues are relevant:

- Female Command announcements can be starved/held behind support traffic.
- A missing optional landmark phrase can suppress an otherwise valid recorded CAS brief.

Their .156/.157 fixes are staged. Do not spend time repeatedly replacing healthy recordings to fix those older code paths. Include the target location/callsign and approximate time in a report.

## Useful logs and a useful report

The standard plugin log is **`BepInEx/LogOutput.log`** under the game folder. If a setup/service failure produces an additional log, include the relevant section and exact path/message. If a private playtest support collector was supplied separately, follow that tester's instructions; it is not part of the public mod.

Include:

1. Exact OVERWATCH/game build and installation route.
2. Mission, host/client/single-player role, callsign, channel and Tower station.
3. Approximate time and the words you said versus recognized text/response.
4. Expected behavior, actual behavior and whether it repeats.
5. Hardware/backend details for performance problems; both builds for co-op problems.

Review logs before uploading: they can contain recognized speech, local paths and player names. Leave out API keys, private webhooks, pairing credentials and `local-runtime.json`. Use the [bug-report template](https://github.com/tommad/OVERWATCH/issues/new/choose) so the essential details are not lost.
