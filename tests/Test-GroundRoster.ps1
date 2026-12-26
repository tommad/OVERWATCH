param([Parameter(Mandatory)][string]$GameDir,[string]$BinaryDirectory)
$ErrorActionPreference='Stop'
$bin=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../bin'))
if($BinaryDirectory){$bin=[IO.Path]::GetFullPath($BinaryDirectory)}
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
function Test-Result($value,$what) { if(!$value){throw "Ground roster check failed: $what"}; $script:checks++ }
$checks=0
$reg=New-ModObject 'Game.FriendlyTacticalRegistry'
$type=$reg.GetType()
$world=New-ModObject 'Game.Snapshot'
$world.MissionInstanceId=12
$world.LocalFactionInstanceId=1
$world.InMission=$true
$world.HasUnitSnapshot=$true
$pilot=New-ModObject 'Game.PlayerState'
$pilot.Valid=$true
$world.Player=$pilot
$solo=$type.GetField('_groundSolo',$inst).GetValue($reg)
$hold=$true
$guard=[Func[string,bool]]{param($name) $script:hold -and $name -eq 'Sentinel 1'}
function Update-Roster([single]$at){
    $world.Time=$at
    $null=$type.GetMethod('Update',$inst).Invoke($reg,[object[]]@($world,'Falcon 1-1',$guard))
}
function New-Sentinel { $type.GetMethod('GroundName',$inst).Invoke($reg,@('Sentinel')) }
function Get-GroundName($registry,[uint32]$id) { $type.GetMethod('GroundCallsign',$inst).Invoke($registry,@($id)) }
foreach($id in 1..51){
    $unit=New-ModObject 'Game.UnitLifecycleInfo'
    $unit.Id=[uint32]$id
    $unit.IsGroundVehicle=$true
    $unit.IsFriendly=$true
    $world.UnitLifecycles.Add($unit)
    $name=New-Sentinel
    Test-Result ($name -eq "Sentinel $id") "unique slot $id"
    $solo[[uint32]$id]=$name
}
Update-Roster 0
$world.UnitLifecycles.RemoveAt(0)
foreach($tick in 1..31){Update-Roster $tick}
Test-Result ((Get-GroundName $reg 1) -eq 'Sentinel 1') 'pending exchange'
$hold=$false
foreach($tick in 32..60){Update-Roster $tick}
$world.HasUnitSnapshot=$false
Update-Roster 61
$world.HasUnitSnapshot=$true
foreach($tick in 62..91){Update-Roster $tick}
Test-Result ((Get-GroundName $reg 1) -eq 'Sentinel 1') 'partial snapshot resets timer'
Update-Roster 92
Test-Result ($null -eq (Get-GroundName $reg 1)) 'stale identity removed'
$solo[[uint32]52]=New-Sentinel
Test-Result ((Get-GroundName $reg 52) -eq 'Sentinel 1') 'lowest free slot'
$rows=$type.GetMethod('ExportRoster',$inst).Invoke($reg,$null)
$client=New-ModObject 'Game.FriendlyTacticalRegistry'
$type.GetMethod('ApplyRoster',$inst).Invoke($client,(,$rows))
Test-Result ($null -eq (Get-GroundName $client 1)) 'old ID absent on client'
Test-Result ((Get-GroundName $client 52) -eq 'Sentinel 1') 'new ID on client'
Test-Result ((Get-GroundName $client 51) -eq 'Sentinel 51') 'overflow stays distinct'
$world.MissionInstanceId++
Update-Roster 93
Test-Result ((New-Sentinel) -eq 'Sentinel 1') 'mission reset'
Write-Output "$checks ground roster checks passed"
