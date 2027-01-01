param(
    [string]$GameDir='C:/Program Files (x86)/Steam/steamapps/common/Nuclear Option',
    [string]$BinaryDirectory=(Join-Path $PSScriptRoot '../bin')
)
$ErrorActionPreference='Stop'
$bin=[IO.Path]::GetFullPath($BinaryDirectory)
$dirs=@("$GameDir/BepInEx/core","$GameDir/NuclearOption_Data/Managed",$bin)
$resolver={param($context,$name) foreach($dir in $dirs){$path=Join-Path $dir ($name.Name+'.dll');if(Test-Path -LiteralPath $path){return $context.LoadFromAssemblyPath($path)}};return $null}.GetNewClosure()
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving($resolver)
$assembly=[Reflection.Assembly]::LoadFrom("$bin/Overwatch.dll")
$static=[Reflection.BindingFlags]'Static,Public,NonPublic'
$fields=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$script:checks=0
function Assert-Result($condition,$message){if(!$condition){throw $message};$script:checks++;Write-Output "PASS $message"}
function New-Value($name,$values=@{}){
    $type=$assembly.GetType('Overwatch.'+$name)
    $value=[Activator]::CreateInstance($type,$true)
    foreach($entry in $values.GetEnumerator()){$type.GetField($entry.Key,$fields).SetValue($value,$entry.Value)}
    return $value
}
function Set-Value($value,$name,$data){$value.GetType().GetField($name,$fields).SetValue($value,$data);if($value.GetType().IsValueType){return $value}}
function Get-Value($value,$name){return $value.GetType().GetField($name,$fields).GetValue($value)}
function Invoke-Value($value,$name,[object[]]$parameters){return $value.GetType().GetMethod($name,$fields).Invoke($value,$parameters)}
$bp=[Reflection.Assembly]::LoadFrom("$GameDir/BepInEx/core/BepInEx.dll")
$bp.GetType('BepInEx.Paths').GetProperty('GameRootPath',$static).SetValue($null,[IO.Path]::GetFullPath($GameDir))
$configFile=$bp.GetType('BepInEx.Configuration.ConfigFile').GetConstructor([type[]]@([string],[bool])).Invoke(@("$bin/TowerRouting.test.cfg",$false))
$configFile.SaveOnConfigSet=$false
$config=$assembly.GetType('Overwatch.Config').GetConstructors()[0].Invoke((,$configFile))
(Get-Value $config 'VoiceCommandsEnabled').Value=$false
$log=$bp.GetType('BepInEx.Logging.ManualLogSource').GetConstructors($fields)[0].Invoke(@('Tower routing test'))
$panel=$assembly.GetType('Overwatch.Game.RadioNetPanel')
$panel.GetField('Selected',$static).SetValue($null,[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioNet'),'Tower'))
$airspace=$assembly.GetType('Overwatch.Game.TowerControlWorld')
$castType=$assembly.GetType('Overwatch.Audio.ProductionCast')
$bank="$GameDir/BepInEx/plugins/OverwatchRadio/bank-overwatch-100-core"
$libType=$assembly.GetType('Overwatch.Speech.RecordedRadioLibrary')
$usingBank=Test-Path "$bank/RecordedRadio/catalog.jsonl"
if($usingBank){
    $libType.GetMethod('Load',$static).Invoke($null,@("$bank/RecordedRadio"))
    $castType.GetMethod('Load',$static).Invoke($null,@($bank))
}
$cast=$castType.GetField('Current',$static).GetValue($null)
(Get-Value $config 'RadioInputDiagnostics').Value=$false
(Get-Value $config 'TowerAirspaceEnabled').Value=$true
$panel.GetField('Active',$static).SetValue($null,$true)
$audio=New-Value 'Audio.RadioAudioPlayer'
$director=$assembly.GetType('Overwatch.Comms.CommsDirector').GetConstructors()[0].Invoke(@($config,$audio,$log))
$eventType=$assembly.GetType('Overwatch.Comms.RadioEventType')
function New-Location([float]$x){New-Value 'Game.GPos' @{x=[single]$x;y=[single]5;z=[single]1000}}
function New-Station([string]$name,[int]$id,[float]$x,[bool]$mobile){
    $r=New-Value 'Game.RunwayInfo' @{Index=[int]0;Name='01';Takeoff=$true;Landing=$true;TrafficKnown=$true;Start=(New-Location ($x-900));End=(New-Location ($x+900))}
    $strips=[Array]::CreateInstance($r.GetType(),1)
    $strips.SetValue($r,0)
    New-Value 'Game.AirbaseInfo' @{InstanceId=$id;Name=$name;IsCarrier=$mobile;Position=(New-Location $x);Runways=$strips;RadiusM=[single]1200}
}
$vigName='Vigil Cay Naval Airbase'
$marisName='Maris Airport'
$carrierName='Carrier Control'
$vig=New-Station $vigName 101 0 $false
$maris=New-Station $marisName 102 22000 $false
$deck=New-Station 'Mobile deck' 103 3500 $true
function Test-Station([float]$x,[int]$serial,[string]$expected,[bool]$reverse,[bool]$ground=$true){
    $pilot=New-Value 'Game.PlayerState' @{Valid=$true;Grounded=$ground;AircraftInstanceId=$serial;RunwayProceduresSupported=$true;Position=(New-Location $x)}
    $snapshot=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]15;Player=$pilot;Time=[single]($serial*2)}
    $sites=$snapshot.GetType().GetField('FriendlyAirbases',$fields).GetValue($snapshot)
    $land=$snapshot.GetType().GetField('RadioLocations',$fields).GetValue($snapshot)
    $land.Add($vig);$land.Add($maris)
    if($disableVigil){
        $snapshot.GetType().GetField('BaseControls',$fields).GetValue($snapshot).Add((New-Value 'Game.BaseControlInfo' @{Id=[int]101;Friendly=$true;Disabled=$true}))
    }
    if($reverse){$sites.Add($maris);$sites.Add($vig);$sites.Add($deck)}
    else{$sites.Add($deck);$sites.Add($vig);$sites.Add($maris)}
    $null=$airspace.GetMethod('Tick',$static).Invoke($null,@($config,$snapshot))
    $null=$panel.GetMethod('RefreshTower',$static).Invoke($null,@($snapshot))
    $null=Invoke-Value $director 'UpdateTowerVoiceStation' @($snapshot)
    if($disableVigil){
        $controller=$airspace.GetProperty('Current',$static).GetValue($null)
        Assert-Result (!$controller.GetType().GetProperty('Operational',$fields).GetValue($controller)) 'Offline tower stays offline with carrier nearby'
    }
    $station=$panel.GetProperty('TowerStation',$static).GetValue($null)
    $voice=Get-Value $cast 'TowerStation'
    $argsHome=[object[]]@($snapshot,$null,[single]0)
    $null=$director.GetType().GetMethod('TryGetHomeBase',$fields).Invoke($director,$argsHome)
    $authority=$assembly.GetType('Overwatch.Comms.PlayerClearanceRequest').GetMethod('Station',$static).Invoke($null,@($argsHome[1]))
    $hear=$airspace.GetMethod('CanHear',$static).Invoke($null,@($expected,[Enum]::Parse($eventType,'VoiceCommandResponse')))
    $runwayAudio=$airspace.GetMethod('CanHear',$static).Invoke($null,@($expected,[Enum]::Parse($eventType,'TowerTakeoff')))
    Assert-Result $runwayAudio "Departure audio filter accepts the local station $expected"
    $other=if($expected -eq $carrierName){$vigName}else{$carrierName}
    $wrong=$airspace.GetMethod('CanHear',$static).Invoke($null,@($other,[Enum]::Parse($eventType,'VoiceCommandResponse')))
    Write-Output "Expected $expected at $x / tuned $station / voice $voice / home $authority / hears requested station $hear / hears other $wrong"
    Assert-Result ($station -eq $expected -and $voice -eq $expected -and $hear -and !$wrong) "Tower station and receiver agree at $expected"
    if($ground){
        Assert-Result ($authority -eq $expected) "Callsign authority follows current field $expected"
        $argsLocal=[object[]]@($snapshot,$null)
        $ok=$director.GetType().GetMethod('LocalDepartureController',$fields).Invoke($director,$argsLocal)
        Assert-Result ($ok -and (Get-Value $argsLocal[1] 'InstanceId') -eq (Get-Value $argsHome[1] 'InstanceId')) "Departure and callsign agree at $expected"
    }
}
Test-Station 100 1 $vigName $false
Test-Station 22100 2 $marisName $true
Test-Station 3500 3 $carrierName $false
Test-Station 100 4 $vigName $true
Test-Station 3500 5 $carrierName $true $false

# A deck closer than the field centre must not snatch a player already on a land runway.
$runways=$vig.GetType().GetField('Runways',$fields).GetValue($vig)
$runways[0]=(Set-Value $runways[0] 'PlayerOnRunway' $true)
Test-Station 1950 6 $vigName $true
$runways[0]=(Set-Value $runways[0] 'PlayerOnRunway' $false)
$disableVigil=$true
Test-Station 100 7 $vigName $false
$disableVigil=$false
(Get-Value $config 'TowerAirspaceEnabled').Value=$false
Test-Station 3500 8 $carrierName $false
Test-Station 100 9 $vigName $true

(Get-Value $config 'TowerAirspaceEnabled').Value=$true
Test-Station 100 10 $vigName $true $false

# Recreate the two distances from the Vigil report. A compatible jet can
# choose a runway even when verticalLanding is true in the aircraft pack.
$pad=New-Value 'Game.LandingPadInfo' @{Index=[int]0;Position=(New-Location 1230);RadiusM=[single]20;Available=$true;TrafficKnown=$true}
$pads=[Array]::CreateInstance($pad.GetType(),1)
$pads[0]=$pad
$vig=Set-Value $vig 'LandingPads' $pads
$runways[0]=Set-Value $runways[0] 'Name' 'Runway 01'
$policy=$assembly.GetType('Overwatch.Comms.TowerDepartureModePolicy')
$session=$assembly.GetType('Overwatch.Comms.DeckPadProcedureSession')
function New-Pilot([string]$name,[bool]$vertical,[string]$key,[float]$x,[bool]$ground){
    $pilot=New-Value 'Game.PlayerState' @{Valid=$true;Grounded=$ground;AircraftInstanceId=[int]88;AircraftName=$name;Position=(New-Location $x)}
    $ref=[object[]]@($pilot,$vertical,$key)
    $null=$policy.GetMethod('SetCapabilities',$static).Invoke($null,$ref)
    return $ref[0]
}
function New-World($pilot){
    $world=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]15;Player=$pilot;Time=[single]99}
    $sites=$world.GetType().GetField('FriendlyAirbases',$fields).GetValue($world)
    $sites.Add($deck);$sites.Add($vig)
    $world.GetType().GetField('RadioLocations',$fields).GetValue($world).Add($vig)
    $null=$airspace.GetMethod('Tick',$static).Invoke($null,@($config,$world))
    $null=$panel.GetMethod('RefreshTower',$static).Invoke($null,@($world))
    return $world
}
$choice=$assembly.GetType('Overwatch.Speech.RecordedAudioProvider').GetMethod('DepartureChoiceVoiceFor',$static).Invoke($null,@('atc-03'))
Assert-Result (![string]::IsNullOrWhiteSpace($choice)) 'Vigil controller has a recorded departure choice prompt'
foreach($x in 100,-376){
    foreach($model in @(@('XFA-33 Fenrir',$true,'custom'),@('FS-12 Revoker',$false,'Fighter1'))){
        $pilot=New-Pilot $model[0] $model[1] $model[2] $x $true
        $world=New-World $pilot
        $distance=1230-$x
        $choiceContext=[object[]]@($world,$null)
        $canChoose=$director.GetType().GetMethod('TryDepartureModeField',$fields).Invoke($director,$choiceContext)
        Assert-Result ($canChoose -eq $model[1]) "$($model[0]) controller recognizes the takeoff options at $distance m"
        Assert-Result ($policy.GetMethod('CanOffer',$static).Invoke($null,@($pilot,$vig)) -eq $model[1]) "$($model[0]) takeoff choice follows runway and vertical capability"
        Assert-Result (!(Invoke-Value $director 'UseDeckPadTower' @($world))) "$($model[0]) off pad at $distance m avoids a false pad hold"
        if($usingBank){
            Assert-Result (Invoke-Value $director 'UseProceduralTower' @($world)) "$($model[0]) Vigil runway procedure has coverage"
        }
        $pilot=Set-Value $pilot 'Grounded' $false
        $world=New-World $pilot
        Assert-Result (!(Invoke-Value $director 'UseDeckPadTower' @($world))) "$($model[0]) returning without a pad assignment avoids pad queue"
        if($usingBank){
            Assert-Result (Invoke-Value $director 'UseProceduralTower' @($world)) "$($model[0]) arrival uses runway traffic checks"
        }
    }
}
$jet=New-Pilot 'XFA-33 Fenrir' $true 'custom' 1230 $true
Assert-Result ($session.GetMethod('UsePadForLandDeparture',$static).Invoke($null,@($jet,$vig))) 'A hybrid on a pad keeps vertical departure'
$jet=Set-Value $jet 'Grounded' $false
$pads[0]=Set-Value $pad 'Assigned' $true
Assert-Result ($session.GetMethod('UsePadForLandArrival',$static).Invoke($null,@($jet,$vig))) 'Native pad assignment takes precedence'
$pending=New-Value 'Comms.DeckPadProcedureSession'
Assert-Result ((Invoke-Value $pending 'Request' @($jet,$vig,$true,$true)) -eq 'continue') 'Assigned pad without queue priority cannot grant landing'
$pads[0]=Set-Value $pads[0] 'FirstInQueue' $true
Assert-Result ((Invoke-Value $pending 'Next' @($jet,$vig)) -eq 'land') 'Clear assigned pad with first priority can grant landing'
$pads[0]=$pad
$helo=New-Pilot 'SAH-46 Chicane' $true 'AttackHelo1' 100 $true
Assert-Result (!(Get-Value $helo 'RunwayProceduresSupported')) 'Helicopter remains vertical only'
$hold=New-Value 'Comms.DeckPadProcedureSession'
Assert-Result ((Invoke-Value $hold 'Request' @($helo,$vig,$false,$false)) -eq 'hold') 'Vertical-only aircraft stays on hold outside a pad'
$helo=Set-Value $helo 'Grounded' $false
$null=Invoke-Value $hold 'RetireGroundHold' @($helo)
Assert-Result ($null -eq (Get-Value $hold 'Stage')) 'A ground hold does not survive liftoff'

# Exercise the actual map model without a live Unity canvas.
$ringType=$assembly.GetType('Overwatch.Game.CarrierTowerRing')
$collect=$ringType.GetMethod('Collect',$static)
$rings=[Activator]::CreateInstance($collect.GetParameters()[2].ParameterType)
$outline=$ringType.GetField('Outline',$static).GetValue($null)
$errors=foreach($p in $outline){
    $a=Get-Value $p 'X';$b=Get-Value $p 'Z'
    [Math]::Abs([Math]::Sqrt($a*$a+$b*$b)-6000)
}
Assert-Result ($outline.Length -ge 64 -and ($errors | Measure-Object -Maximum).Maximum -lt 0.001) 'Each ring vertex sits at 6 km'
$world=New-World (New-Pilot 'Revoker' $false 'Fighter1' 100 $true)
$active=$collect.Invoke($null,@($world,[single]0.1,$rings))
Assert-Result ($active -eq 0 -and $rings.Count -eq 1 -and !(Get-Value $rings[103] 'Selected')) 'Nearby deck remains visible without taking Vigil control'
$sites=$world.GetType().GetField('FriendlyAirbases',$fields).GetValue($world)
$sites[0]=New-Station 'Mobile deck' 103 5000 $true
$sites.Add((New-Station 'Other deck' 104 6300 $true))
$sites.Add((New-Station 'Invalid position' 105 ([single]::NaN) $true))
$world.Player=New-Pilot 'Revoker' $false 'Fighter1' 6100 $false
$active=$collect.Invoke($null,@($world,[single]0.25,$rings))
Assert-Result ($rings.Count -eq 2 -and $active -eq 104 -and (Get-Value $rings[104] 'Selected') -and !(Get-Value $rings[103] 'Selected')) 'Only closer of two valid decks is highlighted'
Assert-Result ((Get-Value $rings[103] 'X') -eq 1250 -and (Get-Value $rings[103] 'Z') -eq 250 -and (Get-Value $rings[103] 'Radius') -eq 1500) 'Moving carrier center and radius follow map zoom'
$sites.RemoveAt(2)
$world.Player=New-Pilot 'Revoker' $false 'Fighter1' 10999 $false
$active=$collect.Invoke($null,@($world,[single]1,$rings))
Assert-Result ($active -eq 103 -and $rings.Count -eq 1) 'Removed carrier disappears and remaining ship controls inside 6 km'
$world.Player=New-Pilot 'Revoker' $false 'Fighter1' 11001 $false
$active=$collect.Invoke($null,@($world,[single]1,$rings))
Assert-Result ($active -eq 0 -and $rings.Count -eq 1) 'Outside 6 km the ring remains visible but inactive'
$world.InMission=$false
$null=$collect.Invoke($null,@($world,[single]1,$rings))
Assert-Result ($rings.Count -eq 0) 'Rings clear on leaving the mission'
$tarantula=New-Pilot 'VL-49 Tarantula' $true 'QuadVTOL1' 31 $true
Assert-Result ((Get-Value $tarantula 'NonTaxiTransport') -and !(Get-Value $tarantula 'RunwayProceduresSupported')) 'VL-49 identified for vertical spot departure'
$vortex=New-Pilot 'FS-20 Vortex' $true 'SmallFighter1' 31 $true
Assert-Result (!(Get-Value $vortex 'NonTaxiTransport') -and (Get-Value $vortex 'RunwayProceduresSupported')) 'FS-20 stays a dual-mode jet'
Write-Output "$script:checks tower routing regression checks passed"
