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

# Exercise the compiled director, radial menu and both departure procedures without a microphone.
$bp=[Reflection.Assembly]::LoadFrom("$GameDir/BepInEx/core/BepInEx.dll")
$bp.GetType('BepInEx.Paths').GetProperty('GameRootPath',$static).SetValue($null,[IO.Path]::GetFullPath($GameDir))
$configFile=$bp.GetType('BepInEx.Configuration.ConfigFile').GetConstructor([type[]]@([string],[bool])).Invoke(@("$bin/DepartureMenu.test.cfg",$false))
$configFile.SaveOnConfigSet=$false
$config=$assembly.GetType('Overwatch.Config').GetConstructors()[0].Invoke((,$configFile))
(Get-Value $config 'VoiceCommandsEnabled').Value=$false
$log=$bp.GetType('BepInEx.Logging.ManualLogSource').GetConstructors($fields)[0].Invoke(@('Departure menu test'))
$panel=$assembly.GetType('Overwatch.Game.RadioNetPanel')
$panel.GetField('_towerName',$static).SetValue($null,(Get-Value $mixed 'Name'))
$panel.GetField('Selected',$static).SetValue($null,[Enum]::Parse($netType,'Tower'))
$fieldsInWorld=$world.GetType().GetField('FriendlyAirbases',$fields).GetValue($world)
$fieldsInWorld.Add($mixed)
function Confirm-RadioItem($menu) {
    $out=[object[]]@($null)
    if($menu.GetType().GetMethod('Confirm',$fields).Invoke($menu,$out)){return $out[0]}
}
function Send-RadioItem($request) {
    $out=[object[]]@($world,$request,$null)
    return $director.GetType().GetMethod('RequestQuickRadio',$fields).Invoke($director,$out)
}
$menu=New-Value 'Game.QuickRadioMenuModel'
foreach($choice in @('Vertical','Conventional')){
    $audio=New-Value 'Audio.RadioAudioPlayer'
    $director=$assembly.GetType('Overwatch.Comms.CommsDirector').GetConstructors()[0].Invoke(@($config,$audio,$log))
    Set-Value $director '_procedureSnapshot' $world
    Set-Value $world 'Time' ([single]25)
    $regular=Invoke-Value $director 'ReadQuickRadio' @($world)
    Invoke-Value $menu 'Show' @($regular)
    Assert-Result ((Get-Value $menu 'Page')-eq'root') 'Without a live departure question F10 opens the normal radio menu'
    Invoke-Value $menu 'Move' @([int]-2)
    Assert-Result ($null-eq(Confirm-RadioItem $menu) -and (Get-Value $menu 'Page')-eq'tower') 'Tower requests remains reachable'
    Invoke-Value $menu 'Move' @([int]1)
    $departure=Confirm-RadioItem $menu
    Assert-Result (@(Get-Value $menu 'Items').Count-eq 8 -and (Get-Value $departure 'Action').ToString()-eq'Departure') 'Normal Tower wheel retains Request departure and eight items'
    Assert-Result (Send-RadioItem $departure) 'Request departure reaches Tower with voice commands disabled'
    $hint=$director.GetType().GetProperty('DepartureModeHint',$fields).GetValue($director)
    Assert-Result ($hint.Contains((Get-Value $config 'QuickRadioOpen').Value.ToString()) -and $hint -notmatch 'Say ') 'The no-mic hint includes the menu binding'
    # No cast is loaded in this process, so the subtitle fallback opens immediately.
    $active=Invoke-Value $director 'ReadQuickRadio' @($world)
    $prompt=Get-Value $active 'DepartureChoice'
    Assert-Result ($null-ne$prompt) 'Tower opens the two-mode question at a mixed-use airport'
    Invoke-Value $menu 'Refresh' @($active)
    Assert-Result ((Get-Value $menu 'Page')-eq'takeoff' -and $null-eq(Confirm-RadioItem $menu)) 'An incoming prompt cannot turn the same confirm press into a choice'
    Invoke-Value $menu 'Cancel' @()
    Invoke-Value $menu 'Refresh' @($active)
    Assert-Result ((Get-Value $menu 'Page')-eq'tower' -and @(Get-Value $menu 'Items').Count-eq 8) 'Back stays on the Tower page within the eight-item limit'
    Invoke-Value $menu 'Move' @([int]1)
    Assert-Result ($null-eq(Confirm-RadioItem $menu) -and (Get-Value $menu 'Page')-eq'takeoff') 'Choose takeoff reopens the current question without transmitting'
    Invoke-Value $menu 'Show' @($active)
    $labels=@(Get-Value $menu 'Items'|ForEach-Object {Get-Value $_ 'Label'})
    Assert-Result ((Get-Value $menu 'Page')-eq'takeoff' -and ($labels -join '|')-eq'Vertical takeoff|Conventional takeoff|Back') "F10 opens directly to the takeoff wheel for $choice"
    if($choice-eq'Conventional'){Invoke-Value $menu 'Move' @([int]1)}
    Invoke-Value $menu 'Refresh' @((Invoke-Value $director 'ReadQuickRadio' @($world)))
    $request=Confirm-RadioItem $menu
    Assert-Result ((Get-Value $request 'Action').ToString()-eq($choice+'Takeoff') -and (Get-Value $request 'DepartureChoice')-eq$prompt) "$choice stays selected through refresh with the original question"

    $busy=Invoke-Value $director 'ReadQuickRadio' @($world)
    Set-Value $busy 'TowerBusy' $true
    Invoke-Value $menu 'Refresh' @($busy)
    Assert-Result ($null-eq(Confirm-RadioItem $menu)) "$choice waits while another Tower call is playing"
    Invoke-Value $menu 'Refresh' @($active)
    Assert-Result ($null-eq(Get-Value $menu 'Notice') -and $null-ne(Confirm-RadioItem $menu)) "$choice becomes selectable when Tower finishes"
    Set-Value $world 'MissionInstanceId' ([int]8)
    Assert-Result (!(Send-RadioItem $request)) "$choice is rejected after a mission change"
    Set-Value $world 'MissionInstanceId' ([int]7)
    $panel.GetField('Selected',$static).SetValue($null,[Enum]::Parse($netType,'Command'))
    Assert-Result (!(Send-RadioItem $request)) "$choice cannot be sent on Command"
    $panel.GetField('Selected',$static).SetValue($null,[Enum]::Parse($netType,'Tower'))
    $fieldsInWorld[0]=$otherField
    Assert-Result (!(Send-RadioItem $request)) "$choice is rejected at another airfield"
    $fieldsInWorld[0]=$mixed
    $replacement=$exchangeType.GetConstructors($fields)[0].Invoke([object[]]@($world,$mixed))
    Set-Value $director '_departureMode' $replacement
    Assert-Result ($null-eq(Get-Value (Invoke-Value $director 'ReadQuickRadio' @($world)) 'DepartureChoice')) 'The menu waits for the recorded prompt to finish'
    Invoke-Value $replacement 'Heard' @([single]25)
    Assert-Result (!(Send-RadioItem $request)) "$choice cannot answer a replacement question"
    Invoke-Value $menu 'Refresh' @((Invoke-Value $director 'ReadQuickRadio' @($world)))
    Assert-Result ($null-eq(Confirm-RadioItem $menu)) 'A replacement prompt needs a fresh selection'
    Invoke-Value $menu 'Move' @([int]1)
    if($choice-eq'Conventional'){Invoke-Value $menu 'Move' @([int]1)}
    $request=Confirm-RadioItem $menu
    Assert-Result (Send-RadioItem $request) "Tower accepts the $choice menu reply"
    $padStage=Get-Value (Get-Value $director '_deckPad') 'Stage'
    $runwayStage=(Get-Value (Get-Value $director '_towerProcedure') 'Stage').ToString()
    if($choice-eq'Vertical'){
        Assert-Result ($padStage-eq'hold' -and $runwayStage-eq'None') 'Vertical selects the pad and holds while away from the pad'
    }else{
        Assert-Result (!$padStage -and $runwayStage-eq'DepartureHold') 'Conventional selects the runway and waits for traffic clearance'
    }
    Assert-Result (!(Send-RadioItem $request)) "$choice cannot be sent twice"
    Invoke-Value $menu 'Refresh' @((Invoke-Value $director 'ReadQuickRadio' @($world)))
    Assert-Result (!(Get-Value $menu 'Open')) 'An answered question removes the takeoff wheel'
    Set-Value $director '_departureMode' $prompt
    Invoke-Value $menu 'Show' @($active)
    Set-Value $world 'Time' ([single]45)
    Invoke-Value $menu 'Refresh' @((Invoke-Value $director 'ReadQuickRadio' @($world)))
    Assert-Result (!(Get-Value $menu 'Open') -and $null-eq(Confirm-RadioItem $menu)) 'Expiry dismisses the choices without transmitting'
}

$towerText=$providerType.GetField('DepartureChoiceText',$static).GetRawConstantValue()
$towerVoiceFor=$providerType.GetMethod('DepartureChoiceVoiceFor',$static)
foreach($actor in @('atc-01','atc-02','atc-03','atc-05','atc-06','atc-04')){
    $stationVoice=$towerVoiceFor.Invoke($null,@($actor))
    Assert-Result ($stationVoice -and (Invoke-Value $provider 'IsPrepared' @($stationVoice,$towerText))) "Departure prompt resolves to the assigned actor: $actor"
    $wave=Invoke-Value $provider 'Resolve' @($stationVoice,$towerText,$false)
    Assert-Result ((Get-Value $wave 'SampleRate')-eq24000 -and (Get-Value $wave 'Samples').Length -gt 36000) "Departure recording decodes via the real playback provider: $actor"
}
Assert-Result ($null-eq$towerVoiceFor.Invoke($null,@('unassigned-tower'))) 'Unknown tower does not borrow the wrong actor'
# Direct HUD notices and mic transcripts must not impersonate received radio.
$overlay=New-Value 'Audio.SubtitleOverlay'
$model=Get-Value $overlay 'Model'
$entries=$model.GetType().GetField('_entries',$fields).GetValue($model)
$roles=$assembly.GetType('Overwatch.Comms.RadioRole')
foreach($roleName in 'Game','Awacs','Tower'){
    $null=Invoke-Value $overlay 'Message' @([Enum]::Parse($roles,$roleName),'Missing radio audio',[single]10,[single]5)
    Assert-Result ($entries.Count -eq 0) "No silent $roleName caption"
}
Assert-Result (-not ([Enum]::GetNames($assembly.GetType('Overwatch.Audio.RadioCaptionKind')) -contains 'TextOnly')) 'No TEXT caption path'
Assert-Result ($null -eq $assembly.GetType('Overwatch.Audio.RadioAudioPlayer').GetMethod('ShowSubtitleFallback',$fields)) 'Missing clip cannot call the overlay'
foreach($roleName in 'System','Player'){
    $null=Invoke-Value $overlay 'Message' @([Enum]::Parse($roles,$roleName),$roleName,[single]10,[single]5)
    Assert-Result ($entries.Count -gt 0 -and (Get-Value $entries[$entries.Count-1] "Text") -eq $roleName) "Preserve $roleName UI"
}
Write-Output "$script:checks reported-radio regression checks passed"
