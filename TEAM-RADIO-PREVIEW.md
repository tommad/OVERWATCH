# OVERWATCH team radio preview

This small patch is for the original public [OVERWATCH 1.0.0 installation](https://github.com/tommad/OVERWATCH/releases/tag/overwatch-v1.0.0). It replaces one DLL and reuses your installed recordings and recognition files. All players in the lobby need this preview and matching recordings.

## Install

1. Close Nuclear Option.
2. Extract the ZIP into a folder and open **PowerShell 7** in that folder.
3. Run .\Install-TeamRadio.ps1. When asked, enter the Nuclear Option folder that contains NuclearOption.exe. The script verifies your 1.0 DLL, saves a rollback copy, and prints the result.

To return to 1.0, close the game and run .\Install-TeamRadio.ps1 -Rollback from the same extracted folder.

## What to test

- With a PALA host and two players per side, set all radios to Air-to-Air. Each pair should hear only its own transmissions, including when both teams speak at the same time.
- Switch one player to the other team, wait for the radio to reconnect, then test again. Repeat after a reconnect to the lobby.
- On the host's team, check a Tower call and a named assist. The preview changes player voice routing. Host-synchronized AI radio, callsigns and tasks retain their existing scope.

This candidate passed 24 simulated routing checks and a local patch and rollback test. It still needs a live four-player game test. The preview's GitHub tag contains the corresponding source.
