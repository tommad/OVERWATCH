# Installation & hardware

[Manual](README.md) / Installation · [Next: your first flight →](FIRST-FLIGHT.md)

## Before downloading

The public download is **0.1.9.155**, a playtest for installation and compressed audio. Read [known issues](RELEASE-STATUS.md). Keep a copy of a working setup when testing an update.

You need:

- **64-bit Windows** and an installed copy of **Nuclear Option**.
- **BepInEx 5 for Windows x64**. The manual setup ZIP does not supply the loader.
- Internet for the initial data download. A completed bank is available offline afterward; multiplayer still requires a game connection.
- About **10.3 GB of downloads** and **15.6 GB free on the chosen data drive**. Leave free space on Windows' drive too.
- A microphone for voice commands/player voice. Supported menu/task-board actions work without one.

Players do **not** need ElevenLabs credits, API keys, a paid model service or a separate Python installation for the bundled runtime.

## Which download?

| File or option | Use it for |
| --- | --- |
| **[OVERWATCH-0.1.9.155-Manual-Setup.zip](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v0.1.9.155/OVERWATCH-0.1.9.155-Manual-Setup.zip)** | Manual plugin setup in a game with BepInEx 5 x64. About 26 MB; downloads the bank in-game. |
| **OVERWATCH-NOMM.zip** | The manager/plugin package used by the stock NOMM delivery test. It also downloads data on first launch. |
| `.part01` … `.part10`, component manifests | Downloader assets. Let setup fetch and verify what it needs; do not extract them as a manual modpack. |
| GitHub **Source code (zip/tar.gz)** | Developer source, **not a playable installation**. |

Neither small ZIP is a complete offline Full bank.

## Manual installation

1. **Close Nuclear Option.** Let any active setup/service shut down before replacing files. Disable an older conflicting OVERWATCH/RadioChatter plugin through the manager that owns it; retain settings/data.
2. In Steam, select **Nuclear Option → Manage → Browse local files**. Use the folder containing `NuclearOption.exe`.
3. If you do not already have BepInEx 5 x64, get **`BepInEx_win_x64_5.4.23.4.zip`** from the [BepInEx release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.4). Extract it into the game root, launch once, then close the game. Use Windows x64, not BepInEx 6 or a different platform. If your manager supplies BepInEx 5, use that installation.
4. Extract **the contents** of the manual setup ZIP into the game root, preserving folders. The result should include:

   ```text
   Nuclear Option/
     NuclearOption.exe
     BepInEx/
       plugins/
         RadioChatter/
           RadioChatter.dll
           OVERWATCH.Vorbis.dll
           ...setup files supplied by the archive...
   ```

   Avoid an extra nested `OVERWATCH-.../BepInEx/` folder.
5. Launch the game. In **OVERWATCH Radio Setup**, choose a data drive with room, start the download and wait for verification.
6. Open **Settings → OVERWATCH**, check readiness, select your microphone and **Apply**. Continue with [your first flight](FIRST-FLIGHT.md).

Do not combine a manager-owned copy with a second manually installed `RadioChatter.dll`.

## NOMM status

**OVERWATCH is not yet in the default public NOMM catalog.** The published .155 package targets the stock manager; its first-run downloader still needs catalog acceptance, and the visible Install-button test remains open.

After approval, the intended flow is **find OVERWATCH → Install → launch the game → finish Radio Setup**, without manually collecting part files.

For this pre-release, use the manual route unless deliberately testing the custom catalog. Files in [`catalog-test/`](../catalog-test/) are delivery-test material, not proof of default catalog availability.

## First-run setup and disk space

Recordings, models and the portable runtime are downloaded separately from the small plugin ZIP. Setup verifies pinned manifests and places the bank in your selected data folder.

- Use **pause/resume** to interrupt a download. Retrying should reuse verified work.
- Download completion and final file verification are different stages. Read the status message as well as the percentage.
- A roomy game drive does not guarantee Windows/AppData has room. Check **both drives** after a disk-space failure.
- Later launches reuse complete matching data. Missing or mismatched content still needs repair.
- Finish setup online before relying on the bank offline.

## CPU, NVIDIA and AMD

| Component | Hardware behavior |
| --- | --- |
| Recorded playback | Does not require NVIDIA or a live generated-voice service. |
| Recognition | Bundled CPU path plus an NVIDIA path. CPU is the starting path on AMD/Intel graphics. |
| Context interpreter | **Auto** chooses the compact CPU model on non-NVIDIA or lower-memory GPUs; suitable NVIDIA hardware can use the larger model. |
| Generated-voice fallback | Separate runtime/GPU requirements. Recorded playback working does not establish support for every local voice backend. |
| AMD GPU acceleration | Under investigation. A verified ROCm runtime is not bundled; requesting it without that runtime falls back to CPU recognition. |
| NOVR | Headset radio UI is implemented; physical headset verification remains open. |

No universal FPS/VRAM minimum has been established. Start with **Interpreter hardware: Auto**. If speech processing causes stutters, try **CPU** for the interpreter and report your hardware/backend. See [troubleshooting](TROUBLESHOOTING.md#stuttering-when-processing-speech).

## Update and rollback

1. Close the game and finish active setup operations.
2. Back up `BepInEx/config/com.lnenad.radiochatter.cfg`; note the active data folder.
3. Update through the same manager/route. Do not delete a healthy bank just to update the plugin.
4. Let setup verify/reuse that release's data. Confirm the build and service readiness.
5. For co-op, both players need the same build **and bank**.

Keep the old package for rollback. If the data bank changes, rollback needs the old matching metadata/assets too; swapping only the DLL is not universally sufficient.

## Uninstall

For a manager install, disable/uninstall through that manager. For a manual install, close the game and remove the `BepInEx/plugins/RadioChatter` plugin folder. Keep BepInEx if other mods use it.

The delivery design retains your controls/settings and chosen external data folder. To reclaim bank space, identify that data folder and remove it separately when no game/service is using it. Keep your config backup if reinstalling later.

Do not remove the entire game's `BepInEx` folder as an OVERWATCH cleanup step: other mods and settings may be there.
