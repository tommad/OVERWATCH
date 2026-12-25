$ErrorActionPreference='Stop'
Add-Type -Path @((Join-Path $PSScriptRoot 'AssignedCast.Tests.cs'),(Join-Path $PSScriptRoot '../src/Audio/VoicePoolPolicy.cs'))
[Overwatch.Audio.AssignedCastChecks]::Run()
