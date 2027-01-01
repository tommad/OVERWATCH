# Installation & hardware

[Manual](README.md) · [Your first flight →](FIRST-FLIGHT.md)

OVERWATCH 1.12 runs on 64-bit Windows with Nuclear Option 0.35 and [BepInEx 5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.4). You can use a microphone for radio calls or use the supported actions in the digital radio menu and map task board.

## Test 1.12.1 RC 2

For the [prerelease](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.12.1-rc.2), download **OVERWATCH-1.12.1-rc.2-NO-0.35-Full.zip** and follow steps 2 onward below. Keep the bundled report-endpoint.txt beside Overwatch.dll. Use the same prerelease on every test PC. Back up your current folder and configuration before changing builds.

## Clean manual install

1. Download **[OVERWATCH-1.12-NO-0.35-Full.zip](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.12.0/OVERWATCH-1.12-NO-0.35-Full.zip)**. It contains the complete recording bank and offline CPU speech recognition.
2. Close Nuclear Option. In Steam, choose **Nuclear Option → Manage → Browse local files**. This opens the folder containing `NuclearOption.exe`.
3. If BepInEx 5 x64 is missing, extract BepInEx into that game folder, run the game once, then close it.
4. Extract the **contents** of the Full ZIP directly into the same game folder. The ZIP already contains `BepInEx/plugins/OverwatchRadio` and creates those folders as needed.

   ```text
   Nuclear Option/
     NuclearOption.exe
     BepInEx/
       plugins/
         OverwatchRadio/
           Overwatch.dll
           OVERWATCH.Vorbis.dll
           Setup/
           bank-overwatch-100-core/
   ```

5. Start Nuclear Option. Open **Settings → OVERWATCH** to select the microphone and apply your bindings. Start with the **Tutorial**.

Allow about 5 GiB free if the ZIP and extracted files share a drive. Use one OVERWATCH installation per game profile. [1.12 release and matching source](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.12.0)

## Upgrading from a manager install

When switching to the Full ZIP, remove the previous OVERWATCH plugin through its manager first. Keep the BepInEx configuration and optional data folders.

## Speech recognition and VR

| Option | How to use it |
| --- | --- |
| **Bundled CPU speech** | The default. Recognition runs locally on supported Windows PCs, including those with AMD or Intel graphics. |
| **Optional NVIDIA speech model** | Open **Settings → OVERWATCH → Optional add-ons** or use the welcome screen. Download the model, select it and restart Nuclear Option. Switch back to CPU in the same menu. |
| **NOVR** | Headset radio UI is available for testing. Physical headset verification is still open. |

Recorded radio playback runs independently of speech recognition. The optional NVIDIA download is stored in the configured OVERWATCH data folder. AMD GPU acceleration is under investigation. Already installed, verified NVIDIA files can be reused.

### Verify or repair NVIDIA speech

Under **Settings → OVERWATCH → Optional add-ons → NVIDIA speech options**, choose **Verify and repair**. If the NVIDIA runtime is in use, switch to CPU speech and restart first so Windows can release the files. Keep the game on CPU during repair.

The installer checks file contents against the pinned manifest and reuses verified components. Pause and resume are supported. Repair keeps the CPU selection. To try GPU recognition again, select NVIDIA speech and restart. The installer leaves display drivers and system CUDA installations alone.

## Update, roll back or uninstall

- Before changing versions, close the game and back up `BepInEx/config/com.tommad.overwatch.cfg` and `BepInEx/config/com.lnenad.radiochatter.cfg` if present. 1.12 imports the legacy settings if the new file is absent.
- For a manual update, move the previous OVERWATCH plugin folder **outside** `BepInEx/plugins`, then extract the Full ZIP into the game folder. To roll back, restore the previous complete plugin folder with its matching bank.
- For a manual uninstall, remove `BepInEx/plugins/OverwatchRadio` while the game is closed. Keep the config to carry bindings over to a reinstall, and keep BepInEx if other mods use it.
- For a manager-owned install, update or remove it through the manager. Optional data in the configured OVERWATCH data folder is separate from the installed plugin.
- For multiplayer, every player needs the same build and matching recordings. Team radio is already included in the Full package.
