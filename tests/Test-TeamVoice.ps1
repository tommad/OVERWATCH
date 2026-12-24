$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '../src'
$files = @(
    (Join-Path $source 'Comms/MultiplayerTeamVoice.cs')
    (Join-Path $source 'Comms/MultiplayerRadioProtocol.cs')
    (Join-Path $source 'Audio/MpVoiceFloor.cs')
    (Join-Path $source 'Audio/MpVoiceReorderBuffer.cs')
    (Join-Path $source 'Audio/MpVoiceFrame.cs')
    (Join-Path $PSScriptRoot 'TeamVoice.Tests.cs')
    (Join-Path $PSScriptRoot 'VoiceOrdering.Tests.cs')
)
$fixture = Add-Type -Path $files -CompilerOptions '/nowarn:0649' -PassThru |
    Where-Object FullName -EQ 'Overwatch.Comms.MultiplayerRadio'
$fixture.GetMethod('Run').Invoke($null, @())
[Overwatch.Audio.VoiceOrderingTests]::Run()


