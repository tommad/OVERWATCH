$ErrorActionPreference='Stop'
Add-Type -Path @((Join-Path $PSScriptRoot 'MissionLedger.Tests.cs'),(Join-Path $PSScriptRoot '../src/Comms/SharedMissionLedger.cs')) -CompilerOptions '/nowarn:0649'
[Overwatch.Comms.MissionLedgerTests]::Run()
