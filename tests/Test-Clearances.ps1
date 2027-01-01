$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../src'
$files=@('Game/Snapshot','Game/NativeTowerTraffic','Comms/TowerDepartureOccupancyPolicy','Comms/TowerRunwaySelection','Comms/TowerProcedureSession',
    'Comms/DeckPadProcedureSession','Comms/TransmissionQueue','Comms/MultiplayerRadioProtocol',
    'Comms/MultiplayerTowerTraffic','Comms/TowerTrafficAuthority','Comms/RadioPttState',
    'Comms/RadioTypes','Comms/RadioNets','Comms/ReducedRadioCongestion','Comms/SharedMissionLedger',
    'Comms/TowerDepartureContext','Comms/ProceduralTowerController','Comms/DeckPadProcedureController','Audio/MpVoiceFrame',
    'Audio/MpVoiceFloor','Audio/MpVoiceReorderBuffer') | ForEach-Object { Join-Path $src "$_.cs" }

# Compile the actual admission path without the rest of the Unity-dependent director.
$director=Get-Content (Join-Path $src 'Comms/CommsDirector.cs') -Raw
$start=$director.IndexOf('private bool QueueText(')
$end=$director.IndexOf('private void RecordHeardTransmission(')
if($start -lt 0 -or $end -le $start){throw 'Could not isolate the production QueueText method'}
$fixture=Join-Path ([IO.Path]::GetTempPath()) ("ow-queue-"+[guid]::NewGuid()+".cs")
try {
    $code='namespace Overwatch.Comms { internal sealed partial class CommsDirector {'+$director.Substring($start,$end-$start)+'}}'
    [IO.File]::WriteAllText($fixture,$code)
    Add-Type -Path ($files+@($fixture,"$PSScriptRoot/Clearances.Tests.cs","$PSScriptRoot/Sorties.Tests.cs","$PSScriptRoot/MissionLedger.Tests.cs")) -CompilerOptions '/nowarn:0649,0414,0169'
    [Overwatch.Comms.ClearanceTests]::Run()
    [Overwatch.Comms.SortieTests]::Run()
} finally {
    [IO.File]::Delete($fixture)
}
