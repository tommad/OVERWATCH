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
# OVERWATCH must leave the game's radar-warning UI alone.
Test-Result ($null -eq $dll.GetType('Overwatch.Game.LocalRadarBearing')) 'no additional bearing display'
Test-Result ($null -eq $dll.GetType('Overwatch.Game.LocalRadarBearingPatch')) 'no directional warning patch'
$radarHooks=Get-ChildItem "$PSScriptRoot/../src" -Recurse -Filter '*.cs' | Select-String -Pattern '\b(RadarWarning|ShowDirectionalWarning|LocalRadarBearing)\b'
Test-Result (!$radarHooks) 'no native RWR hooks or custom bearing consumers'
$world.Contacts.Add($contact)
Test-Eligibility $false 'stale database entry'
$contact.Observed=$true
foreach($x in 80001,[single]::NaN,[single]::PositiveInfinity){
    $contact.Position=New-Position $x 0 0;$world.Contacts[0]=$contact
    Test-Eligibility $false 'out of range or invalid'
}
$contact.Position=New-Position 3000 0 4400
foreach($flag in 'IsMissile','IsAircraft','IsAirDefense'){
    $contact.$flag=($flag -ne 'IsAirDefense');$world.Contacts[0]=$contact
    Test-Eligibility $false "ineligible contact flag $flag"
    $contact.$flag=($flag -eq 'IsAirDefense')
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
# Move the hidden unit. The marker must only move when its observed track moves.
$unit.Position=New-Position 27000 0 900;$world.UnitLifecycles[0]=$unit
$update=$role.GetType().GetMethod('Update',$inst)
$null=$update.Invoke($role,@($world))
Test-Result ((Get-MemberValue $role 'Position').x -eq 3000) 'raw unit movement cannot move the marker'
$contact.Position=New-Position 3800 0 4600;$world.Contacts[0]=$contact
$null=$update.Invoke($role,@($world))
Test-Result ((Get-MemberValue $role 'Position').x -eq 3800) 'marker follows the observed team position'

# A stale entry still present in the database must behave like a missing track.
$contact.Observed=$false;$world.Contacts[0]=$contact;$world.Time=10.25
Test-Eligibility $false 'track no longer observed'
Test-Result (!$role.GetType().GetMethod('TracksCurrent',$inst).Invoke($role,@($world))) 'stale marker rejected even before task update'
Test-Result ($role.GetType().GetMethod('Vector',$inst).Invoke($role,@($world,'Falcon','Overwatch')) -notmatch 'bearing|range|kilometer') 'stale entry has no vector'
$null=$update.Invoke($role,@($world))
Test-Result (!(Get-MemberValue $role 'Active') -and (Get-MemberValue $role 'Position').x -eq 0) 'stale entry clears the active assignment'
$contact.Observed=$true;$world.Contacts[0]=$contact;$world.Time=10.5
$null=$update.Invoke($role,@($world))
Test-Result (!(Get-MemberValue $role 'Active')) 'reacquisition does not automatically reassign'
Test-Result ($assign.Invoke($role,$params)) 'fresh request after reacquisition'
$world.Contacts.Clear();$world.Time=10.75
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
Write-Output "$checks track-only SEAD and native RWR isolation checks passed."
