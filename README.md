# OVERWATCH 1.0.0

Install OVERWATCH in stock NOMM. The package includes the radio recordings and
offline CPU speech recognition. On first launch, open the Tutorial for your
controls, radio procedures and the Map Tasks lesson.

NVIDIA speech is optional. Open it from the welcome screen or **Settings →
OVERWATCH → Optional add-ons**. Download it, then restart Nuclear Option. Use
the same menu to switch back to CPU speech. The add-on is kept in the configured
OVERWATCH data folder outside the mod package. CPU speech uses base.en and the
NVIDIA add-on uses large-v3-turbo.

Close the game before updating or uninstalling. NOMM removes the packaged radio
bank with the mod. Your BepInEx controls and downloaded optional data stay.
OVERWATCH by tommad is based on RadioChatter by Nenad Lukic (lnenad).

## License

The MIT License applies to the original OVERWATCH code contributions by tommad. Upstream RadioChatter code, audio, recordings, music, speech models, and bundled third-party dependencies are outside that license scope.


Build with PowerShell 7 using `./Build.ps1 -GameDir "C:/your/Nuclear Option"`. Supply your own installed game and BepInEx.
