# Build OVERWATCH 1.12.1

Run `Build.ps1 -GameDir 'C:/path/to/Nuclear Option'` with PowerShell 7. The game directory needs Nuclear Option and BepInEx 5. Use the installed game’s managed libraries, including Rewired_Core.dll, for controller input. The build reads their managed libraries locally and writes `bin/Overwatch.dll`, `bin/OVERWATCH.Vorbis.dll`, and the first-party scripts in `bin/services` and `bin/Setup`. The build also stages the public Discord report route in bin/report-endpoint.txt. Keep it beside the plugin for in-game delivery. Overlay those two script directories on a matching test package. Keep the packaged `Setup/runtime`, descriptors and bundled manifests intact.

The 1.12.1 tag contains the source for both DLLs and the first-party Python scripts. The recording bank and bundled recognition models are in the separate Full ZIP. See [installation](INSTALLATION.md) and [credits](../README.md#development--credits).

## Offline regression tests

Run `pwsh -NoProfile -File tests/Test-All.ps1 -SkipGame` with Python 3 and PowerShell 7. Use a scratch checkout to preserve previous verification receipts. The runner writes logs and a receipt under `verification/`.

The tower suite runs both controllers and the queue admission method against simulated aircraft, runway occupancy, clocks and host replies. It checks departure, urgent radio interruption, handoff, shared tasking, team speech, recovery, go-arounds, respawn and loss of a queued clearance. The speech launcher test uses the real worker protocol with simulated inference and GPU discovery.

Before release, run the full suite with `-GameDir` and check a live two-player session. Put one pilot on a 30 km inbound and the other at the threshold. Confirm a distant check-in leaves the runway available, then repeat with the inbound on final and verify that departure waits. On shared radio channels, interrupt a pending clearance with an urgent warning and confirm that a valid clearance is offered again once traffic allows. Repeat on the carrier and confirm that actual audio matches the subtitles.

## Support and update configuration

The official Full ZIP already points at the hosted relay. To host a separate Discord forwarding service, follow [the maintainer setup](../tools/discord-reports/README.md). Run `node tests/Test-DiscordRelay.mjs` with Node 22 or later for its separate offline tests. The player needs neither Node nor Cloudflare credentials. Ship only the public endpoint file next to the plugin DLL. Keep the release version in `Plugin.Version` synchronized with the published tag, such as `overwatch-v1.12.1`.

Before release, open the native settings on a game-equipped PC and check the Support tab, the eight Advanced sections and the F1 warning. Test report submission with a dedicated test channel and a synthetic log. Verify that the update banner appears at the main menu when a newer stable release exists and stays out of missions.

## NOMM packaging

Attach the verified Full ZIP before publishing a stable GitHub release. Use the tag `overwatch-vX.Y.Z` and the filename `OVERWATCH-X.Y.Z-NO-<game version>-Full.zip`. The **Package OVERWATCH for NOMM** workflow verifies GitHub's digest, the version in the build record, the plugin and bank manifest hashes, and every output file. It attaches `OVERWATCH-NOMM.zip` to the same release. NOMM creates the plugin directory, so the DLL goes at the root of this archive.

If you publish through another workflow with its default GitHub token, GitHub can suppress the release event. To run packaging manually, open **Actions → Package OVERWATCH for NOMM → Run workflow**, choose **main** and enter the published tag. An existing uploaded NOMM ZIP is preserved. Publish a new version for changes to shipped content so the catalog hash stays valid.
