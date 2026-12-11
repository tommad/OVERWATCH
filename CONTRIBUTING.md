# Bug reports and contributions

Start with the [player manual](docs/README.md), [troubleshooting](docs/TROUBLESHOOTING.md) and [release status](docs/RELEASE-STATUS.md). The public source/release is currently **.155**; a staged fix described in development notes may not be in your download.

## Report a bug

Use the [issue forms](https://github.com/tommad/OVERWATCH/issues/new/choose). Include:

- OVERWATCH/game build, installation route and mission.
- Single-player, host or client; both builds for a co-op problem.
- Your callsign, selected/monitored channel and Tower station.
- Exact phrase spoken, recognized text, response and approximate time.
- Reproduction steps, expected outcome and what actually happened.
- Hardware/backend for a performance or recognition problem.

For audio problems, say whether it is the wrong speaker, clipped words, repeated text, effects/volume, a silent response or subtitle mismatch. For setup problems, retain the exact operation/path/error and drive-space figures.

Review logs before attaching them publicly. Local logs may contain recognized speech, names and paths. Do not post secrets, private webhooks, credentials, device pairing or `local-runtime.json`.

## Source changes

Game source/resources are in `src/`, first-run setup in `setup/`, and public service entry points in `services/`. Use your installed game/BepInEx assemblies when building; game-owned DLLs are not redistributed here.

Keep changes focused and reversible. Explain the player-visible problem, resulting behavior, checks performed and limitations. A simulation, installer code-path check, game boot and physical headset/two-PC playtest are different evidence; label each accurately.

Preserve player controls, existing data and a safe retry/rollback path. Audio identity, captions and multiplayer recording plans must agree. A callsign/recording-bank change also needs matching-build testing.

## Asset contributions

Discuss substantial new voice/model/audio work before submitting a large binary bank. Source visibility does not grant blanket rights to reuse third-party performances, effects or music. Keep attribution and component licenses intact; see [NOTICE.md](NOTICE.md).
