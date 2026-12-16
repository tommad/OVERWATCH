# Installation & hardware

[Manual](README.md) · [Your first flight →](FIRST-FLIGHT.md)

OVERWATCH v1.00 runs on 64-bit Windows with Nuclear Option and [BepInEx 5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.4). You can use a microphone for radio calls or use the supported actions in the digital radio menu and map task board.

## Clean manual install

1. Download **[OVERWATCH-v1.00-Manual.zip](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-v1.00-Manual.zip)**. It contains the complete recording bank and offline CPU speech recognition.
2. Close Nuclear Option. In Steam, choose **Nuclear Option → Manage → Browse local files**. This opens the folder containing `NuclearOption.exe`.
3. If BepInEx 5 x64 is missing, extract BepInEx into that game folder, run the game once, then close it.
4. Extract the **contents** of the manual ZIP directly into the same game folder. The ZIP already contains `BepInEx/plugins/OverwatchRadio` and creates those folders as needed.

   ```text
   Nuclear Option/
     NuclearOption.exe
     BepInEx/
       plugins/
         OverwatchRadio/
           RadioChatter.dll
           OVERWATCH.Vorbis.dll
           Setup/
           bank-overwatch-100-core/
   ```

5. Start Nuclear Option. Open **Settings → OVERWATCH** to select the microphone and apply your bindings. Start with the **Tutorial**.

Allow about 4 GiB free if the ZIP and extracted files share a drive. Use one OVERWATCH installation per game profile. [Release and matching source](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.4)

## NOMM

For a manager-owned install, use **[OVERWATCH-NOMM.zip](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-NOMM.zip)** with NOMM. The manager creates the plugin folder. This ZIP is for manual import. Use the manual ZIP above for direct extraction into the game folder.

## Speech recognition and VR

| Option | How to use it |
| --- | --- |
| **Bundled CPU speech** | The default. Recognition runs locally on supported Windows PCs, including those with AMD or Intel graphics. |
| **Optional NVIDIA speech model** | Open **Settings → OVERWATCH → Optional add-ons** or use the welcome screen. Download the model, select it and restart Nuclear Option. Switch back to CPU in the same menu. |
| **NOVR** | Headset radio UI is available for testing. Physical headset verification is still open. |

Recorded radio playback runs independently of speech recognition. The optional NVIDIA download is stored in the configured OVERWATCH data folder. AMD GPU acceleration is under investigation. If an older v1.00 install cannot find the optional NVIDIA files, close the game and extract the [small NVIDIA setup update](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.4/OVERWATCH-v1.00-NVIDIA-Setup-Update.zip) into the game folder. Already installed, verified NVIDIA files can be reused.

## 1.10 playtest builds

If you received a 1.10 playtest ZIP, use the complete package with its matching recording bank. With the game closed, back up both `BepInEx/config/com.lnenad.radiochatter.cfg` and `BepInEx/config/com.tommad.overwatch.cfg` if present, then move the old plugin folder out of `BepInEx/plugins` before extracting. The 1.10 plugin is `BepInEx/plugins/OverwatchRadio/Overwatch.dll`. On first launch, check your bindings and CPU recognition in **Settings → OVERWATCH**. [1.10 build status](RELEASE-STATUS.md#110-candidate)

## Update, roll back or uninstall

- Before changing versions, close the game and back up `BepInEx/config/com.lnenad.radiochatter.cfg`.
- For a manual update, move the previous OVERWATCH plugin folder **outside** `BepInEx/plugins`, then extract the manual ZIP into the game folder. To roll back, restore the previous complete plugin folder with its matching bank.
- For a manual uninstall, remove `BepInEx/plugins/OverwatchRadio` while the game is closed. Keep the config to carry bindings over to a reinstall, and keep BepInEx if other mods use it.
- For a manager-owned install, update or remove it through the manager. Optional data in the configured OVERWATCH data folder is separate from the installed plugin.
- For multiplayer, every player needs the same build and matching recordings. Team radio is already included in the Full package.
