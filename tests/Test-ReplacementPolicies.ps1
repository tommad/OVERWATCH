$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot '../src'
$files=@(
    "$source/Audio/AcknowledgementQueue.cs", "$source/Comms/InboundTracker.cs",
    "$source/Comms/CarrierCommsPolicy.cs", "$source/Comms/AircraftSessionPolicy.cs",
    "$source/Comms/WeaponBrevityClassifier.cs", "$source/Comms/StartupRadioGate.cs",
    "$source/Comms/TowerReadbackSession.cs", "$source/Game/AttackObservationGate.cs",
    "$PSScriptRoot/ReplacementPolicies.Tests.cs"
)
Add-Type -Path $files -CompilerOptions '/nowarn:0649' | Out-Null
[Overwatch.Tests.ReplacementPolicies]::Run()
