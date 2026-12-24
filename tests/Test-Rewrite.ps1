param([string]$GameDir='C:/Program Files (x86)/Steam/steamapps/common/Nuclear Option')
$ErrorActionPreference='Stop'
$bin=Join-Path $PSScriptRoot '../bin'
$dirs=@("$GameDir/BepInEx/core","$GameDir/NuclearOption_Data/Managed",$bin)
$resolver={param($context,$name) foreach($dir in $dirs){$path=Join-Path $dir ($name.Name+'.dll');if(Test-Path -LiteralPath $path){return $context.LoadFromAssemblyPath($path)}};return $null}.GetNewClosure()
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving($resolver)
$assembly=[Reflection.Assembly]::LoadFrom("$bin/Overwatch.dll")
$static=[Reflection.BindingFlags]'Static,Public,NonPublic'
$fields=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$script:checks=0
function Assert-Result($condition,$message){if(!$condition){throw $message};$script:checks++;Write-Output "PASS $message"}
function Invoke-Static([string]$type,[string]$method,[object[]]$parameters){
  $members=@($assembly.GetType('Overwatch.'+$type).GetMethods($static)|Where-Object {$_.Name-eq$method -and $_.GetParameters().Count-eq$parameters.Count})
  if($members.Count-gt 1){$members=@($members|Where-Object {$_.GetParameters()[0].ParameterType-eq$parameters[0].GetType()})}
  return $members[0].Invoke($null,$parameters)
}
Assert-Result ((Invoke-Static 'Speech.NumberSpeech' 'Natural' @([int]::MinValue))-eq'minus two billion one hundred forty seven million four hundred eighty three thousand six hundred forty eight') 'Minimum integer is pronounced without overflow'
Assert-Result ((Invoke-Static 'Speech.NumberSpeech' 'Bearing' @([single]359.6))-eq'zero zero zero') 'Rounded bearing wraps north'
Assert-Result ((Invoke-Static 'Speech.NumberSpeech' 'HeadingRunway' @([single]-90))-eq'27') 'Negative heading maps to runway'
Assert-Result ((Invoke-Static 'Speech.MiniJson' 'ExtractString' @('{"message":"text contains \"other\":\"decoy\"","other":"real"}','other'))-eq'real') 'JSON values cannot impersonate object keys'
Assert-Result ($null-eq(Invoke-Static 'Speech.MiniJson' 'ExtractString' @('{broken','other'))) 'Malformed JSON is rejected'
foreach($pair in @(@('Falcon one one','Falcon 1-1',$true),@('Falcon one seven','Falcon 1-1',$false),@('Falcon one one seven','Falcon 1-1',$false),@('Hunter twenty three inbound','Hunter 23',$true),@('Hunter two three inbound','Hunter 23',$true),@('Hunter twenty four inbound','Hunter 23',$false))){
  Assert-Result ((Invoke-Static 'Comms.VoiceIntentParser' 'ContainsSpokenCallsign' @($pair[0],$pair[1]))-eq$pair[2]) "Callsign boundaries: $($pair[0])"
}
foreach($case in @(
  @('Tower, Falcon one one, request takeoff','RequestTakeoff'),
  @('Tower, Falcon one one, not ready for takeoff','Unknown'),
  @('Overwatch, Falcon one one, requesting SEAD','SetMissionRole'),
  @('Overwatch, Falcon one one, enemy missiles launching','Unknown'),
  @('Overwatch, Falcon one one, cancel radio quiet','RequestAwacsResume'),
  @('Tower, Falcon one one, field in sight','ReportFieldInSight'),
  @('Tower, Falcon one one, field not in sight','Unknown'),
  @('Tower, Falcon one one, declaring an emergency','DeclareEmergencyArrival'),
  @('Tower, Falcon one one, not declaring an emergency','Unknown')
)){
  $intent=Invoke-Static 'Comms.VoiceIntentParser' 'Parse' @($case[0],'Overwatch','Falcon 1-1')
  Assert-Result ($intent.GetType().GetField('Kind',$fields).GetValue($intent).ToString()-eq$case[1]) "Intent: $($case[0])"
}
$matcher=$assembly.GetType('Overwatch.Comms.TowerReadbackMatcher')
$expectationType=$assembly.GetType('Overwatch.Comms.TowerReadbackExpectation')
$arguments=[object[]]@('Falcon 1-1, cleared for takeoff, runway 27 left.',[Activator]::CreateInstance($expectationType))
Assert-Result ($matcher.GetMethod('TryCreate',$static).Invoke($null,$arguments)) 'A departure clearance creates a readback expectation'
foreach($case in @(@('Falcon one one cleared for takeoff runway two seven left',$true),@('Falcon one one cleared for takeoff runway two seven right',$false),@('Falcon one seven cleared for takeoff runway two seven left',$false),@('Falcon one one not cleared for takeoff runway two seven left',$false))){
  Assert-Result ((Invoke-Static 'Comms.TowerReadbackMatcher' 'IsMatch' @($case[0],$arguments[1]))-eq$case[1]) "Readback: $($case[0])"
}
$samples=[single[]]@(0,1,-1,[single]::NaN)
$wave=[byte[]](Invoke-Static 'Speech.WaveCodec' 'Encode' @($samples,[int]8000,[int]1))
$decoded=Invoke-Static 'Speech.WaveCodec' 'Decode' @(,$wave)
$pcm=$decoded.GetType().GetField('Samples',$fields).GetValue($decoded)
Assert-Result ($pcm.Count-eq 4 -and $pcm[1]-gt .99 -and $pcm[2]-lt -.99 -and $pcm[3]-eq 0) 'Microphone wave roundtrip clamps and sanitizes samples'
$truncated=$wave[0..42]
$rejected=$false
try{Invoke-Static 'Speech.WaveCodec' 'Decode' @(,[byte[]]$truncated)|Out-Null}catch{$rejected=$true}
Assert-Result $rejected 'Truncated wave cannot enter the audio pipeline'
$taskType=$assembly.GetType('Overwatch.Comms.MissionTaskCoordinator')
$task=[Activator]::CreateInstance($taskType,$true)
$taskType.GetField('Active',$fields).SetValue($task,$true)
$taskType.GetField('TargetId',$fields).SetValue($task,[uint32]123)
$snapshot=[Activator]::CreateInstance($assembly.GetType('Overwatch.Game.Snapshot'),$true)
$role=[Enum]::Parse($assembly.GetType('Overwatch.Comms.FlightMissionRole'),'Sead')
$request=[object[]]@($snapshot,$role,'Falcon 1-1','Overwatch',$null,[uint32]0,$null)
$assigned=$taskType.GetMethod('TryAssign',$fields).Invoke($task,$request)
Assert-Result (!$assigned -and $taskType.GetField('Active',$fields).GetValue($task) -and $taskType.GetField('TargetId',$fields).GetValue($task)-eq 123) 'A failed replacement preserves the real mission coordinator state'
$replyType=$assembly.GetType('Overwatch.Comms.MpStationReply')
$reply=[Activator]::CreateInstance($replyType,$true)
foreach($entry in @{Origin=[uint32]1;Sequence=[uint32]1;Role=[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioRole'),'Awacs');Type=[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioEventType'),'VoiceCommandResponse');Station=('s'*128);Text=('t'*2048);Voice=('v'*256);Seconds=[single]90;Priority=[int]1000;Components=[string[]](1..64|ForEach-Object {'k'*96})}.GetEnumerator()){$replyType.GetField($entry.Key,$fields).SetValue($reply,$entry.Value)}
$memory=[IO.MemoryStream]::new();$writer=[IO.BinaryWriter]::new($memory)
$replyType.GetMethod('Write',$fields).Invoke($reply,[object[]]@($writer,$true))|Out-Null
$maximum=$assembly.GetType('Overwatch.Comms.MpPacket').GetField('MaxBytes',$static).GetRawConstantValue()
Assert-Result ($memory.Length+64-le$maximum) 'A maximum-sized valid component reply fits the full packet envelope'
$writer.Dispose();$memory.Dispose()
foreach($name in @('PlayerStationFirePatch','PlayerStationLaunchPatch','KillDisplayPatch','UnitReportKilledPatch','AircraftLockedByMissilePatch','FlightHudUpdatePatch','FlightHudSetAircraftPatch')){
    $hook=$assembly.GetType('Overwatch.Game.'+$name)
    $attribute=@($hook.GetCustomAttributesData()|Where-Object {$_.AttributeType.FullName-eq'HarmonyLib.HarmonyPatch'})[0]
    $arguments=$attribute.ConstructorArguments
    $target=$arguments[0].Value;$method=$arguments[1].Value
    $found=if($arguments.Count-eq 3){
        $parameters=[type[]]@($arguments[2].Value|ForEach-Object {$_.Value})
        $target.GetMethod($method,[Reflection.BindingFlags]'Instance,Static,Public,NonPublic',$null,$parameters,$null)
    }else{
        $matchesByName=@($target.GetMethods([Reflection.BindingFlags]'Instance,Static,Public,NonPublic')|Where-Object {$_.Name-eq$method})
        if($matchesByName.Count -ne 1){throw "Expected one target for $name, found $($matchesByName.Count). Specify the argument types."}
        $matchesByName[0]
    }
    Assert-Result ($null-ne$found) "Replacement hook resolves against the installed game: $name"
}
$supportType=$assembly.GetType('Overwatch.Comms.GroundSupportGroup')
$support=[Activator]::CreateInstance($supportType,$true)
$stateType=$assembly.GetType('Overwatch.Comms.SupportRequestState')
$transition=$assembly.GetType('Overwatch.Comms.GroundSupportCoordinator').GetMethod('Transition',$static)
foreach($state in @('Waiting','Accepted','Dismissed','Resolved')){
    $transition.Invoke($null,@($support,[Enum]::Parse($stateType,$state),[single]10))|Out-Null
    $actual=@{}
    foreach($field in @('Pending','Accepted','Dismissed','Resolved')){$actual[$field]=$supportType.GetField($field,$fields).GetValue($support)}
    Assert-Result ($actual.Pending-eq($state-eq'Waiting') -and $actual.Accepted-eq($state-eq'Accepted') -and $actual.Resolved-eq($state-eq'Resolved') -and $actual.Dismissed-eq($state-in@('Dismissed','Resolved'))) "Real support transition has one coherent state: $state"
}
$delivery=$supportType.GetField('Delivery',$fields).GetValue($support)
$delivery.GetType().GetMethod('ObserveAlive',$fields).Invoke($delivery,@([uint32]31))|Out-Null
$delivery.GetType().GetMethod('ConfirmedLost',$fields).Invoke($delivery,@([uint32]31,[single]11))|Out-Null
$transition.Invoke($null,@($support,[Enum]::Parse($stateType,'Accepted'),[single]12))|Out-Null
Assert-Result ($supportType.GetField('LossesAtAcceptance',$fields).GetValue($support)-eq 1 -and $supportType.GetField('AcceptedAt',$fields).GetValue($support)-eq 12) 'Real support acceptance records the existing loss baseline and time'
Write-Output "$script:checks rewrite checks passed"
