param([Parameter(Mandatory)][string]$GameDir)
$ErrorActionPreference='Stop'
$bin=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../bin'))
$game=[IO.Path]::GetFullPath($GameDir)
$dirs=@("$game/BepInEx/core","$game/NuclearOption_Data/Managed",$bin)
$resolver={param($context,$name) foreach($dir in $dirs){$path=Join-Path $dir ($name.Name+'.dll');if(Test-Path -LiteralPath $path){return $context.LoadFromAssemblyPath($path)}};return $null}.GetNewClosure()
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving($resolver)
$dll=[Reflection.Assembly]::LoadFrom("$bin/Overwatch.dll")
$stat=[Reflection.BindingFlags]'Static,Public,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,Public,NonPublic'
function Get-ModType([string]$name) { $dll.GetType("Overwatch.$name",$true) }
function New-ModObject([string]$name) { [Activator]::CreateInstance((Get-ModType $name),$true) }
function Set-MemberValue($obj,[string]$name,$value) { $obj.GetType().GetField($name,$inst).SetValue($obj,$value) }
function Get-MemberValue($obj,[string]$name) { $obj.GetType().GetField($name,$inst).GetValue($obj) }
function New-Position([single]$x,[single]$y,[single]$z) { [Activator]::CreateInstance((Get-ModType 'Game.GPos'),[object[]]@($x,$y,$z)) }
function Test-Result($value,$what) { if(!$value){throw "Datalink check failed: $what"}; $script:checks++ }
$checks=0
$world=New-ModObject 'Game.Snapshot'
$world.MissionInstanceId=12;$world.LocalFactionInstanceId=1;$world.Time=10;$world.InMission=$true
$pilot=New-ModObject 'Game.PlayerState'
$pilot.Valid=$true;$pilot.AircraftInstanceId=42;$pilot.Position=New-Position 0 0 0
$world.Player=$pilot
$unit=New-ModObject 'Game.UnitLifecycleInfo'
$unit.Id=31;$unit.RequiresTrack=$true;$unit.IsGroundVehicle=$true;$unit.DisplayName='Mobile SAM'
$unit.Position=New-Position 10 0 17
$world.UnitLifecycles.Add($unit)
$contact=New-ModObject 'Game.ContactInfo'
$contact.Id=31;$contact.IsAirDefense=$true;$contact.DisplayName='Tracked SAM'
$contact.Position=New-Position 3000 0 4400
$sead=[Enum]::Parse((Get-ModType 'Comms.FlightMissionRole'),'Sead')
$policy=Get-ModType 'Comms.MapTaskBoardPolicy'
$known=$policy.GetMethod('KnownMissionTarget',$stat)
$role=New-ModObject 'Comms.MissionTaskCoordinator'
$assign=$role.GetType().GetMethod('TryAssign',$inst)
$select=$world.GetType().GetMethod('SelectContact',$inst)
$adapter=Get-ModType 'Game.GameAdapter'
$source=Get-Content "$PSScriptRoot/../src/Game/GameAdapter.cs" -Raw
$tracking=$source.Substring($source.IndexOf('private static void FillContacts(')).Split('private static void FillMissileThreats(')[0]
Test-Result ($tracking.Contains('trackingDatabase.Values') -and $tracking.Contains('!track.Observed()') -and $tracking.Contains('track.GetPosition()')) 'observed faction positions'
Test-Result ($tracking -notmatch 'PositionOf\(|UnitRegistry|HasRadarEmission') 'no true-position fallback on selection or tracking'
Test-Result ($null -eq $adapter.GetMethod('FillRadarEmitters',$stat) -and $null -eq $world.GetType().GetField('RadarEmitters',$inst)) 'no alternate radar feed'
function Test-Eligibility([bool]$expected,[string]$label){
    $task=New-ModObject 'Comms.MissionTaskCoordinator'
    Test-Result ($known.Invoke($null,@($world,$sead,[uint32]31)) -eq $expected) "board and host $label"
    foreach($target in 0,31){
        $params=@($world,$sead,'Falcon','Overwatch',$null,[uint32]$target,$null)
        Test-Result ($assign.Invoke($task,$params) -eq $expected) "assignment $target $label"
        if(!$expected){Test-Result ($null -eq $params[4]) "no vector $label"}
    }
}
Test-Eligibility $false 'undetected unit in range'
$select.Invoke($world,@([uint32]31))
Test-Result (!$world.HasSelectedTarget -and !$world.Contacts.Count) 'selection cannot create a track'
$warning=New-ModObject 'Game.LocalRadarBearing'
$on=$warning.GetType().GetMethod('Observe',$inst)
$read=$warning.GetType().GetMethod('Read',$inst)
foreach($case in @(@(1,0,90),@(0,1,0),@(-1,0,270),@(0,-1,180),@(1,-1,135),@(-1,100,0))){
    foreach($scale in 1,16000){
        $on.Invoke($warning,@($world,42,[single]($case[0]*$scale),[single]($case[1]*$scale),[single]2))
        Test-Result ($read.Invoke($warning,@($world,[single]5)) -ceq (('RWR  {0:000}' -f $case[2])+[char]176)) 'RWR angle only'
    }
}
Test-Result ($null -eq $read.Invoke($warning,@($world,[single]6))) 'warning expires after four seconds'
foreach($case in @(@(41,1,1),@(42,0,0),@(42,[single]::NaN,0),@(42,0,[single]::PositiveInfinity))){
    $on.Invoke($warning,@($world,$case[0],[single]$case[1],[single]$case[2],[single]8))
    Test-Result ($null -eq $read.Invoke($warning,@($world,[single]9))) 'bad request or different aircraft'
}
$on.Invoke($warning,@($world,42,[single]1,[single]0,[single]10))
$world.MissionInstanceId=13
Test-Result ($null -eq $read.Invoke($warning,@($world,[single]10))) 'mission change clears cue'
Test-Eligibility $false 'RWR alone'
$world.Contacts.Add($contact)
Test-Eligibility $false 'stale database entry'
$contact.Observed=$true
foreach($x in 80001,[single]::NaN,[single]::PositiveInfinity){
    $contact.Position=New-Position $x 0 0;$world.Contacts[0]=$contact
    Test-Eligibility $false 'out of range or invalid'
}
$contact.Position=New-Position 80000 0 0;$world.Contacts[0]=$contact
Test-Eligibility $true '80 km inclusive'
foreach($flag in 'IsFriendly','Disabled','IsAircraft','IsMissile'){
    $unit.$flag=$true;$world.UnitLifecycles[0]=$unit
    Test-Eligibility $false $flag
    $unit.$flag=$false;$world.UnitLifecycles[0]=$unit
}
$contact.Position=New-Position 3000 0 4400;$world.Contacts[0]=$contact
$select.Invoke($world,@([uint32]31))
Test-Result ($world.HasSelectedTarget -and $world.SelectedTarget.Position.x -eq 3000) 'selected track coordinates only'
$params=@($world,$sead,'Falcon','Overwatch',$null,[uint32]31,[uint32[]]@(31))
Test-Result ($assign.Invoke($role,$params)) 'mission grant'
Test-Result ((Get-MemberValue $role 'Position').x -eq 3000) 'tracked rather than lifecycle position'
$brief=New-ModObject 'Comms.CasBriefingSession'
$brief.GetType().GetMethod('Begin',$inst).Invoke($brief,@($null,$null))
$sync=$brief.GetType().GetMethod('Sync',$inst)
$reported=[Collections.Generic.HashSet[uint32]]::new()
[void]$reported.Add(31)
$sync.Invoke($brief,@($world,[uint32[]]@(31),$reported,$null))
$targets=Get-MemberValue $brief 'Targets'
Test-Result ($targets.Count -eq 1 -and (Get-MemberValue $targets[0] 'Position').z -eq 4400) 'brief uses track, not raw report'
$world.Contacts.Clear();$world.Time=10.25
$select.Invoke($world,@([uint32]31))
Test-Result (!$world.HasSelectedTarget -and $world.SelectedTarget.Id -eq 0) 'selection clears'
$sync.Invoke($brief,@($world,[uint32[]]@(31),$reported,$null))
Test-Result (Get-MemberValue $targets[0] 'Lost') 'no fallback to hidden position in briefing'
Test-Result ($role.GetType().GetMethod('Vector',$inst).Invoke($role,@($world,'Falcon','Overwatch')) -notmatch 'bearing|range|kilometer') 'vector suppressed before update'
$null=$role.GetType().GetMethod('Update',$inst).Invoke($role,@($world))
Test-Result (!(Get-MemberValue $role 'Active') -and (Get-MemberValue $role 'TargetId') -eq 0 -and (Get-MemberValue $role 'Position').x -eq 0) 'marker gone on first untracked update'
Test-Eligibility $false 'track dropped'
$world.Contacts.Add($contact)
Test-Eligibility $true 'observed again'
Write-Output "$checks datalink, assignment and local RWR checks passed."
