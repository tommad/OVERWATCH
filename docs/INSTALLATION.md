# Installation & hardware

[Manual](README.md) · [Your first flight →](FIRST-FLIGHT.md)

OVERWATCH v1.00 (build 1.0.2) runs on 64-bit Windows with Nuclear Option and [BepInEx 5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.4). You can use a microphone for radio calls or use the supported actions in the digital radio menu and map task board.

## Install OVERWATCH v1.00

1. Download **[OVERWATCH-NOMM.zip](https://github.com/tommad/OVERWATCH/releases/download/overwatch-v1.0.2/OVERWATCH-NOMM.zip)**. The 1.32 GiB ZIP contains the complete recording bank, offline CPU speech recognition, team radio, and the cameo updates. Allow about 4 GiB free if the ZIP and extracted files share a drive.
2. Close Nuclear Option. In Steam, use **Nuclear Option → Manage → Browse local files** to find the folder containing `NuclearOption.exe`.
3. If BepInEx 5 x64 is missing, extract it to the game folder, run the game once, then close it. Use your manager's BepInEx installation if it already supplies one.
4. Extract the **contents** of `OVERWATCH-NOMM.zip` into `BepInEx/plugins/OverwatchRadio`. The result should look like this.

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

5. Launch Nuclear Option. Open **Settings → OVERWATCH**, select your microphone, check service readiness and select **Apply**. The welcome screen and **Tutorial** cover the controls, first flight and map task board.

Use one OVERWATCH installation per game profile. A previous OVERWATCH or RadioChatter DLL in a second plugin folder can load alongside v1.00. [Release and matching source](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.2)

## NOMM

The catalog entry is awaiting maintainer review. Use the manual steps above to play the GitHub release today. [Catalog submission](https://github.com/KopterBuzz/NOMNOM/pull/597)

## Speech recognition and VR

| Option | How to use it |
| --- | --- |
| **Bundled CPU speech** | The default. Recognition runs locally on supported Windows PCs, including those with AMD or Intel graphics. |
| **Optional NVIDIA speech model** | Open **Settings → OVERWATCH → Optional add-ons** or use the welcome screen. Download the model, select it and restart Nuclear Option. Switch back to CPU in the same menu. |
| **NOVR** | Headset radio UI is available for testing. Physical headset verification is still open. |

Recorded radio playback runs independently of speech recognition. The optional NVIDIA download is stored in the configured OVERWATCH data folder. AMD GPU acceleration is under investigation.

## Update, roll back or uninstall

- Before changing versions, close the game and back up `BepInEx/config/com.lnenad.radiochatter.cfg`.
- For a manual update, move the previous OVERWATCH plugin folder **outside** `BepInEx/plugins`, then copy in the new package. To roll back, restore the previous complete plugin folder with its matching bank.
- For a manual uninstall, remove `BepInEx/plugins/OverwatchRadio` while the game is closed. Keep the config to carry bindings over to a reinstall, and keep BepInEx if other mods use it.
- For a manager-owned install, update or remove it through the manager. Optional data in the configured OVERWATCH data folder is separate from the installed plugin.
- For multiplayer, every player needs the same build and matching recordings. Team radio is already included in the Full package.
