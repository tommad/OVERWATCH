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
$context=New-Value 'Comms.RadioCommandContext' @{Player='Falcon 1-1';Controller='Overwatch';Tower='Carrier Control';Grounded=$true}
$netType=$assembly.GetType('Overwatch.Game.RadioNet')
if(!$netType){$netType=$context.GetType().GetField('Net',$fields).FieldType}
$decide=$assembly.GetType('Overwatch.Comms.DeterministicRadio').GetMethod('Decide',$static)
foreach($case in @(
    @('Command','Overwatch Falcon 1-1, checking in','execute','check_in'),
    @('Command','Overwatch Falcon 1-1, requesting tasking','execute','tasking_options'),
    @('Command','Overwatch Falcon 1-1, request a mission','execute','tasking_options'),
    @('Command','Overwatch Falcon 1-1, request close air support tasking','execute','task_role_cas'),
    @('Tower','Carrier Control, Unassigned aircraft on the flight deck, requesting callsign and departure clearance','execute','callsign_delivery'),
    @('Tower','Tower, Falcon 1-1, ready for departure','execute','tower_departure_request'),
    @('Tower','Tower, Falcon 1-1, requesting takeoff','execute','tower_departure_request')
)){
    Set-Value $context 'Net' ([Enum]::Parse($netType,$case[0]))
    $decision=$decide.Invoke($null,[object[]]@($case[1],$context))
    Assert-Result ((Get-Value $decision 'Action')-eq$case[2] -and (Get-Value $decision 'Family')-eq$case[3]) "Tester phrase: $($case[1])"
}
Set-Value $context 'Net' ([Enum]::Parse($netType,'Command'))
Set-Value $context 'ConfirmCas' $true
foreach($role in @('CAS','CAP','SEAD','strike','maritime strike','search and destroy')){
    $decision=$decide.Invoke($null,[object[]]@($role,$context))
    Assert-Result ((Get-Value $decision 'Action')-eq'execute' -and (Get-Value $decision 'Family')-eq'task_role_confirm') "Mission choice accepted after tasking prompt: $role"
}
Set-Value $context 'ConfirmCas' $false
foreach($phrase in @('do not request tasking','cancel my task','what is my assignment','requesting tasking if available')){
    $decision=$decide.Invoke($null,[object[]]@("Overwatch Falcon 1-1, $phrase",$context))
    Assert-Result ((Get-Value $decision 'Family')-ne'tasking_options') "Tasking choice does not swallow: $phrase"
}
$matcher=$assembly.GetType('Overwatch.Comms.TowerReadbackMatcher')
$expectationType=$assembly.GetType('Overwatch.Comms.TowerReadbackExpectation')
foreach($phrase in @(
    'Unassigned aircraft, carrier control. Your callsign is Falcon one-one. Contact carrier control when ready for departure.',
    'Unassigned aircraft, Tower. Your callsign is Falcon one-one. Contact Tower when ready for departure.',
    'Falcon one-one, carrier control. Contact Overwatch once airborne.',
    'Falcon one-one, Tower. Contact Tower when ready for departure.'
)){
    $arguments=[object[]]@($phrase,[Activator]::CreateInstance($expectationType))
    Assert-Result (!$matcher.GetMethod('TryCreate',$static).Invoke($null,$arguments)) "Advisory creates no mandatory readback: $phrase"
}
foreach($case in @(
    @('Falcon one-one, Tower. Contact Overwatch on Command.','Handoff','Falcon one-one, contacting Overwatch on Command'),
    @('Falcon one-one, Tower. Cleared for takeoff runway 27 left.','Takeoff','Falcon one-one, cleared for takeoff runway 27 left'),
    @('Falcon one-one, Tower. Cleared to land runway 09.','Landing','Falcon one-one, cleared to land runway 09'),
    @('Falcon one-one, Tower. Line up and wait runway 27.','LineUp','Falcon one-one, line up and wait runway 27')
)){
    $arguments=[object[]]@($case[0],[Activator]::CreateInstance($expectationType))
    Assert-Result ($matcher.GetMethod('TryCreate',$static).Invoke($null,$arguments)) "Real instruction requires readback: $($case[1])"
    Assert-Result ((Get-Value $arguments[1] 'Kind').ToString()-eq$case[1] -and $matcher.GetMethod('IsMatch',$static).Invoke($null,[object[]]@($case[2],$arguments[1]))) "Real readback remains valid: $($case[1])"
}
$expectation=New-Value 'Comms.TowerReadbackExpectation' @{Kind=[Enum]::Parse($assembly.GetType('Overwatch.Comms.TowerReadbackKind'),'Handoff');Callsign='Falcon 1-1';HandoffStation='Overwatch'}
$sessionType=$assembly.GetType('Overwatch.Comms.TowerReadbackSession')
$session=$sessionType.GetConstructors($fields)[0].Invoke([object[]]@($null,$null,$null,$null,$null))
$sessionType.GetMethod('Add',$fields).Invoke($session,[object[]]@($expectation,[single]0))|Out-Null
foreach($phrase in @('Tower, Falcon 1-1, ready for departure','Carrier Control, Falcon 1-1, ready for departure, requesting takeoff.')){
    $intent=$assembly.GetType('Overwatch.Comms.VoiceIntentParser').GetMethod('Parse',$static).Invoke($null,[object[]]@($phrase,'Overwatch','Falcon 1-1'))
    Assert-Result (!(Invoke-Value $session 'TryHandle' @($phrase,$intent,[single]1))) "Pending readback does not consume departure request: $phrase"
}
Assert-Result ($sessionType.GetProperty('Count',$fields).GetValue($session)-eq 1) 'New request preserves the pending real readback'
$player=New-Value 'Game.PlayerState' @{Valid=$true;AircraftInstanceId=[int]42;Grounded=$true}
$site=New-Value 'Game.AirbaseInfo' @{InstanceId=[int]7;Name='Carrier Control';IsCarrier=$true}
$deck=New-Value 'Comms.DeckPadProcedureSession'
Assert-Result ($null-eq(Invoke-Value $deck 'Request' @($player,$site,$false,$false)) -and (Get-Value $deck 'FailureReason')-like'*runway*') 'Missing carrier runway returns a reason and no clearance'
$player=Set-Value $player 'VerticalOperationsSupported' $true
Assert-Result ($null-eq(Invoke-Value $deck 'Request' @($player,$site,$false,$false)) -and (Get-Value $deck 'FailureReason')-like'*pad*') 'Missing VTOL pad returns a reason and no clearance'
$player=Set-Value $player 'VerticalOperationsSupported' $false
$runway=New-Value 'Game.RunwayInfo' @{Index=[int]3;Takeoff=$true;Landing=$true;NativeAssigned=$true;NativeDepartureReady=$true;TrafficKnown=$true}
$runways=[Array]::CreateInstance($runway.GetType(),1);$runways.SetValue($runway,0);$site=Set-Value $site 'Runways' $runways
Assert-Result ((Invoke-Value $deck 'Request' @($player,$site,$false,$false))-eq'depart') 'Known clear native carrier runway permits departure'
$runway=Set-Value $runway 'TrafficConflict' $true;$runways.SetValue($runway,0);$site=Set-Value $site 'Runways' $runways
Assert-Result ((Invoke-Value $deck 'Request' @($player,$site,$false,$false))-eq'hold') 'Carrier conflict produces hold instead of departure'
$runway=Set-Value $runway 'TrafficConflict' $false;$runway=Set-Value $runway 'TrafficKnown' $false;$runways.SetValue($runway,0);$site=Set-Value $site 'Runways' $runways
Assert-Result ((Invoke-Value $deck 'Request' @($player,$site,$false,$false))-eq'hold') 'Unknown deck occupancy cannot create a clearance'
$player=Set-Value $player 'Grounded' $false
Assert-Result ($null-eq(Invoke-Value $deck 'Request' @($player,$site,$false,$false)) -and (Get-Value $deck 'FailureReason')-like'*airborne*') 'Airborne aircraft receives a specific departure rejection'
$player=Set-Value $player 'Grounded' $true;$player=Set-Value $player 'Destroyed' $true
Assert-Result ($null-eq(Invoke-Value $deck 'Request' @($player,$site,$false,$false))) 'Destroyed aircraft cannot obtain deck departure clearance'

# A tasking menu ages from completed audio, not queuing or PTT release.
$pilot=New-Value 'Game.PlayerState' @{Valid=$true;AircraftInstanceId=[int]42}
$world=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]7;Player=$pilot}
$exchangeType=$assembly.GetType('Overwatch.Comms.TaskingChoiceExchange')
$exchange=$exchangeType.GetConstructors($fields)[0].Invoke([object[]]@($world))
Assert-Result (!(Invoke-Value $exchange 'CanReply' @($world,[single]103,[single]104,[single]20))) 'Queued or interrupted prompt does not open reply window'
Invoke-Value $exchange 'Open' @([single]120)
Assert-Result (!(Invoke-Value $exchange 'CanReply' @($world,[single]119.9,[single]121,[single]20))) 'PTT begun before the audible prompt finished does not select a role'
Assert-Result (Invoke-Value $exchange 'CanReply' @($world,[single]120,[single]120,[single]20)) 'Full window starts when the recording completes'
Assert-Result (Invoke-Value $exchange 'CanReply' @($world,[single]139.9,[single]141,[single]20)) 'Reply captured at the end of the window survives recognition delay'
Assert-Result (!(Invoke-Value $exchange 'CanReply' @($world,[single]140,[single]141,[single]20))) 'New PTT at expiry is rejected'
Assert-Result (!(Invoke-Value $exchange 'CanReply' @($world,[single]121,[single]142,[single]20))) 'Stale recognition result is rejected'
$next=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]8;Player=$pilot}
Assert-Result (!(Invoke-Value $exchange 'CanReply' @($next,[single]121,[single]122,[single]20))) 'New mission cannot use the old tasking prompt'
$pilot=Set-Value $pilot 'AircraftInstanceId' ([int]43)
$next=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]7;Player=$pilot}
Assert-Result (!(Invoke-Value $exchange 'CanReply' @($next,[single]121,[single]122,[single]20))) 'New aircraft cannot use the old tasking prompt'

Set-Value $context 'ConfirmTasking' $true
$parseIntent=$assembly.GetType('Overwatch.Comms.VoiceIntentParser').GetMethod('Parse',$static)
foreach($choice in @(
    @('close air support','Cas'),@('combat air patrol','Cap'),@('suppression of enemy air defenses','Sead'),
    @('strike','Strike'),@('maritime strike','MaritimeStrike'),@('search and destroy','SearchAndDestroy'),
    @('the suppression of enemy air defences mission please','Sead'),@('CAS','Cas'),@('CAP','Cap'),@('SEAD','Sead')
)){
    $decision=$decide.Invoke($null,[object[]]@($choice[0],$context))
    $intent=$parseIntent.Invoke($null,[object[]]@((Get-Value $decision 'Words'),'Overwatch','Falcon 1-1'))
    Assert-Result ((Get-Value $decision 'Family')-eq'task_role_confirm' -and
        (Get-Value $intent 'Kind').ToString()-eq'SetMissionRole' -and
        (Get-Value $intent 'MissionRole').ToString()-eq$choice[1]) "Tasking audio choice routes to actual mission action: $($choice[0])"
}
foreach($negative in @('not strike','strike or maritime strike','the mission','Falcon 1-2, combat air patrol')){
    $decision=$decide.Invoke($null,[object[]]@($negative,$context))
    Assert-Result ((Get-Value $decision 'Family')-ne'task_role_confirm') "Prompt rejects unspecified, negative, or misaddressed selection: $negative"
}
Set-Value $context 'Net' ([Enum]::Parse($netType,'Tower'))
$decision=$decide.Invoke($null,[object[]]@('close air support',$context))
Assert-Result ((Get-Value $decision 'Family')-ne'task_role_confirm') 'Tower does not accept the Command mission choice'
Set-Value $context 'Net' ([Enum]::Parse($netType,'Command'))
Set-Value $context 'ConfirmTasking' $false
$decision=$decide.Invoke($null,[object[]]@('suppression of enemy air defenses',$context))
Assert-Result ((Get-Value $decision 'Family')-ne'task_role_confirm') 'Bare mission choice requires a live prompt'

$providerType=$assembly.GetType('Overwatch.Speech.RecordedAudioProvider')
$provider=$providerType.GetConstructors()[0].Invoke([object[]]@($null))
$voice=$providerType.GetField('CommandRadioVoiceId',$static).GetRawConstantValue()
$text='Copy your tasking request. State your mission type: close air support, combat air patrol, suppression of enemy air defenses, strike, maritime strike, or search and destroy.'
Assert-Result (Invoke-Value $provider 'IsPrepared' @($voice,$text)) 'Normal recorded provider advertises the dedicated Overwatch audio'
$decoded=Invoke-Value $provider 'Resolve' @($voice,$text,$false)
$samples=[single[]](Get-Value $decoded 'Samples')
$rate=Get-Value $decoded 'SampleRate'
Assert-Result ($rate-eq24000 -and $samples.Length -gt 10*$rate -and $samples.Length -lt 14*$rate -and
    @($samples | Where-Object { [math]::Abs($_)-gt.04 } | Select-Object -First 1).Count -eq 1) 'Normal playback provider decodes the full audible mono recording'
$cueType=$assembly.GetType('Overwatch.Audio.RadioCueStyle')
$cued=$assembly.GetType('Overwatch.Audio.RadioCueProcessor').GetMethod('Add',$static).Invoke($null,
    [object[]]@($samples,$rate,[Enum]::Parse($cueType,'Prc'),[single]0.4,$true,$true))
Assert-Result ($cued.Length -gt $samples.Length) 'Playback adds the normal Overwatch entry and exit chirps'

# Maris-like field with a runway and a pad away from the departure apron.
$position=New-Value 'Game.GPos' @{x=[single]500;y=[single]0;z=[single]0}
$pad=New-Value 'Game.LandingPadInfo' @{Index=[int]1;Position=$position;RadiusM=[single]20;TrafficKnown=$true;Available=$true}
$pads=[Array]::CreateInstance($pad.GetType(),1);$pads.SetValue($pad,0)
$strip=New-Value 'Game.RunwayInfo' @{Index=[int]1;Takeoff=$true}
$strips=[Array]::CreateInstance($strip.GetType(),1);$strips.SetValue($strip,0)
$mixed=New-Value 'Game.AirbaseInfo' @{InstanceId=[int]7;Name='Maris Airport';LandingPads=$pads;Runways=$strips}
$hybrid=New-Value 'Game.PlayerState' @{Valid=$true;Grounded=$true;AircraftInstanceId=[int]42;VerticalOperationsSupported=$true;RunwayProceduresSupported=$true}
$usePad=$deck.GetType().GetMethod('UsePadForLandDeparture',$static)
Assert-Result (!$usePad.Invoke($null,[object[]]@($hybrid,$mixed))) 'Runway-capable aircraft away from a Maris pad uses the runway departure procedure'
$onPad=Set-Value $hybrid 'Position' $position
Assert-Result ($usePad.Invoke($null,[object[]]@($onPad,$mixed))) 'Runway-capable aircraft on a Maris pad retains vertical departure'
$verticalOnly=Set-Value $hybrid 'RunwayProceduresSupported' $false
Assert-Result ($usePad.Invoke($null,[object[]]@($verticalOnly,$mixed))) 'VTOL-only aircraft retains pad procedure'
$heliport=Set-Value $mixed 'Runways' $null
Assert-Result ($usePad.Invoke($null,[object[]]@($hybrid,$heliport))) 'Pad-only heliport retains vertical departure'
$pad.Occupied=$true
$pads.SetValue($pad,0)
$deck=New-Value 'Comms.DeckPadProcedureSession'
Assert-Result ((Invoke-Value $deck 'Request' @($onPad,$mixed,$false,$false))-eq'hold') 'Occupied Maris pad still withholds departure clearance'
$pad.Occupied=$false
$pads.SetValue($pad,0)
Assert-Result ((Invoke-Value $deck 'Next' @($onPad,$mixed))-eq'depart') 'Maris pad hold advances only after the pad clears'

$policy=$assembly.GetType('Overwatch.Comms.TowerDepartureModePolicy')
foreach($kind in @('VTOLTrainer1','EW1','SmallFighter1')){
    Assert-Result ($policy.GetMethod('SupportsBoth',$static).Invoke($null,@($kind))) "Documented dual-mode aircraft: $kind"
}
foreach($kind in @('AttackHelo1','UtilityHelo1','QuadVTOL1','Fighter1')){
    Assert-Result (!$policy.GetMethod('SupportsBoth',$static).Invoke($null,@($kind))) "Single-mode aircraft skips the choice: $kind"
}
$enabled=Set-Value $hybrid 'ConventionalVtolDepartureSupported' $true
Assert-Result ($policy.GetMethod('CanOffer',$static).Invoke($null,@($enabled,$mixed))) 'Mixed-use Maris field offers departure modes for a dual-mode airframe'
Assert-Result (!$policy.GetMethod('CanOffer',$static).Invoke($null,@($enabled,$heliport))) 'Pad-only field does not offer unavailable runway departure'
$carrier=Set-Value $mixed 'IsCarrier' $true
Assert-Result (!$policy.GetMethod('CanOffer',$static).Invoke($null,@($enabled,$carrier))) 'Carrier Control keeps its own departure procedure'
Set-Value $context 'Net' ([Enum]::Parse($netType,'Tower'))
Set-Value $context 'Grounded' $true
Set-Value $context 'ConfirmDepartureMode' $true
foreach($choice in @(
    @('vertical takeoff','Vertical'),@('vertical','Vertical'),
    @('conventional takeoff','Conventional'),@('standard','Conventional'),@('request a rolling takeoff please','Conventional')
)){
    $decision=$decide.Invoke($null,[object[]]@($choice[0],$context))
    Assert-Result ((Get-Value $decision 'Family')-eq'tower_departure_mode' -and (Get-Value $decision 'Target')-eq$choice[1]) "Tower choice routes: $($choice[0])"
}
foreach($text in @('not vertical','vertical or standard','Falcon 1-2 standard')){
    $decision=$decide.Invoke($null,[object[]]@($text,$context))
    Assert-Result ((Get-Value $decision 'Family')-ne'tower_departure_mode') "Invalid or misaddressed choice ignored: $text"
}
Set-Value $context 'ConfirmDepartureMode' $false
$decision=$decide.Invoke($null,[object[]]@('standard',$context))
Assert-Result ((Get-Value $decision 'Family')-ne'tower_departure_mode') 'A bare standard reply requires a current Tower prompt'
$world=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]7;Player=$enabled}
$exchangeType=$assembly.GetType('Overwatch.Comms.TowerDepartureModeExchange')
$exchange=$exchangeType.GetConstructors($fields)[0].Invoke([object[]]@($world,$mixed))
Assert-Result (!(Invoke-Value $exchange 'CanReply' @([single]20,[single]21,[single]20))) 'Departure menu starts its reply window after playback ends'
Invoke-Value $exchange 'Heard' @([single]23)
Assert-Result (Invoke-Value $exchange 'CanReply' @([single]42,[single]44,[single]20)) 'Departure choice accepts PTT recorded before expiry'
Assert-Result (!(Invoke-Value $exchange 'CanReply' @([single]43,[single]44,[single]20))) 'Departure choice rejects a new PTT at expiry'
$otherField=Set-Value $mixed 'InstanceId' ([int]8)
Assert-Result (!(Invoke-Value $exchange 'Matches' @($world,$otherField))) 'Departure choice is bound to its airport'
$towerText=$providerType.GetField('DepartureChoiceText',$static).GetRawConstantValue()
$towerVoiceFor=$providerType.GetMethod('DepartureChoiceVoiceFor',$static)
foreach($actor in @('atc-01','atc-02','atc-03','atc-05','atc-06','atc-04')){
    $stationVoice=$towerVoiceFor.Invoke($null,@($actor))
    Assert-Result ($stationVoice -and (Invoke-Value $provider 'IsPrepared' @($stationVoice,$towerText))) "Departure prompt resolves to the assigned actor: $actor"
    $wave=Invoke-Value $provider 'Resolve' @($stationVoice,$towerText,$false)
    Assert-Result ((Get-Value $wave 'SampleRate')-eq24000 -and (Get-Value $wave 'Samples').Length -gt 36000) "Departure recording decodes via the real playback provider: $actor"
}
Assert-Result ($null-eq$towerVoiceFor.Invoke($null,@('unassigned-tower'))) 'Unknown tower does not borrow the wrong actor'
Write-Output "$script:checks reported-radio regression checks passed"
