param(
    [string]$GameDir='C:/Program Files (x86)/Steam/steamapps/common/Nuclear Option',
    [switch]$RequireBank, [string]$SampleDir,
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

$resources=$assembly.GetManifestResourceNames()
Assert-Result ($resources -ccontains 'Overwatch.Audio.Cues.overwatch-splash-track.wav') 'Paced splash track recording is embedded'
Assert-Result ($resources -ccontains 'Overwatch.Audio.Cues.overwatch-splash-and.wav') 'Final conjunction is embedded'
$stream=$assembly.GetManifestResourceStream('Overwatch.Audio.Cues.overwatch-splash-track.wav')
$buffer=[IO.MemoryStream]::new()
try {
    $stream.CopyTo($buffer)
    $recording=$assembly.GetType('Overwatch.Speech.WavParser').GetMethod('Parse',$static).Invoke($null,(,$buffer.ToArray()))
} finally { $stream.Dispose(); $buffer.Dispose() }
# A real gap between spoken words, excluding any silence at the ends.
$run=0; $longest=0; $before=$false; $after=$false
foreach($sample in $recording.Samples){
    if([Math]::Abs($sample) -gt .02){
        if($longest -gt 0){$after=$true}
        $before=$true
    }
    if($before -and $sample -eq 0){$run++}else{$run=0}
    if($run -gt $longest){$longest=$run; $after=$false}
}
Assert-Result ($after -and $longest -ge .115*$recording.SampleRate -and $longest -lt .13*$recording.SampleRate) 'A short pause separates splash and track'
Assert-Result ($resources -cnotcontains 'Overwatch.Audio.Cues.overwatch-splash.wav') 'Original stitched splash sound is absent'
$bank=Join-Path $GameDir 'BepInEx/plugins/OverwatchRadio/bank-overwatch-100-core'
$bp=[Reflection.Assembly]::LoadFrom("$GameDir/BepInEx/core/BepInEx.dll")
$bp.GetType('BepInEx.Paths').GetProperty('GameRootPath',$static).SetValue($null,[IO.Path]::GetFullPath($GameDir))
$cfgPath=Join-Path ([IO.Path]::GetTempPath()) ("splash-"+[guid]::NewGuid().ToString('N')+".cfg")
[IO.File]::WriteAllText($cfgPath,"[General]`nPlayerCallsign = Fargo 1-1`n")
$cfgFile=$bp.GetType('BepInEx.Configuration.ConfigFile').GetConstructor([type[]]@([string],[bool])).Invoke(@([string]$cfgPath,$false))
$cfgFile.SaveOnConfigSet=$false
$config=$assembly.GetType('Overwatch.Config').GetConstructors()[0].Invoke((,$cfgFile))
$log=$bp.GetType('BepInEx.Logging.ManualLogSource').GetConstructors($fields)[0].Invoke(@('Splash test'))
$splash=Get-Value $config 'SplashCalls'
$identity=$assembly.GetType('Overwatch.Comms.PlayerRadioIdentity')
function Set-TestPilotSlot([int]$slot) {
    if(!$identity.GetMethod('Assign',$static).Invoke($null,@($slot))){throw "Invalid host slot $slot"}
}
Assert-Result ($null -eq $config.GetType().GetField('PlayerCallsign',$fields)) 'Player callsign has no editable binding'
Assert-Result ($config.GetType().GetProperty('EffectivePlayerCallsign',$fields).GetValue($config) -eq 'Falcon 1-1') 'Ignore an imported custom pilot callsign'
$p=New-Value 'Game.PlayerState' @{Valid=$true;AircraftInstanceId=[int]42}
$world=New-Value 'Game.Snapshot' @{InMission=$true;MissionInstanceId=[int]7;Player=$p}
$regType=$assembly.GetType('Overwatch.Game.FriendlyTacticalRegistry')
$reg=$regType.GetField('Current',$static).GetValue($null)
$targets=Get-Value $reg '_knownTracks'
$eventType=$assembly.GetType('Overwatch.Comms.RadioEventType')
$kill=[Enum]::Parse($eventType,'PlayerKill')
$awacs=[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioRole'),'Awacs')
$inbox=$assembly.GetType('Overwatch.Comms.RadioEventBus').GetField('inbox',$static).GetValue($null)
$dirType=$assembly.GetType('Overwatch.Comms.CommsDirector')
function Start-Scenario {
    $script:director=$dirType.GetConstructors()[0].Invoke(@($config,(New-Value 'Audio.RadioAudioPlayer'),$log))
    $queue=Get-Value $director '_queue'
    $script:pending=$queue.GetType().GetField('pending',$fields).GetValue($queue)
}
function Confirm-Kill([uint32]$id,[bool]$friendly=$false,[bool]$missile=$false) {
    $evt=New-Value 'Comms.RadioEvent' @{Type=$kill;SubjectId=$id;SubjectName='Q-40 Hammerhead';SubjectIsAircraft=$true;SubjectIsFriendly=$friendly;SubjectIsMissile=$missile}
    $null=Invoke-Value $inbox 'Push' @($evt)
}
function Advance-Radio([single]$at) {
    Set-Value $world 'Time' $at
    Invoke-Value $director 'DrainPatchedEvents' @($world)
}
function Expect-Call([int]$index,[string]$text) {
    $item=$pending[$index]
    Assert-Result ($item.Text -ceq $text -and $item.Type -eq $kill -and $item.Role -eq $awacs -and $item.Channel.ToString() -eq 'Command') "Command $index expected '$text', got '$($item.Text)'"
}
$targets[[uint32]9000]='Track 115'
$targets[[uint32]765]='Track 121'
$targets[[uint32]1001]='Track 113'
$targets[[uint32]1002]='Track 04'
$targets[[uint32]1003]='Track 2007'
$targets[[uint32]1004]='Track 09'
$single='Falcon 1-1, splash track 115.'
$pair='Falcon 1-1, splash track 115 and 121.'
$group='Falcon 1-1, splash track 115, 121, and 113.'
Start-Scenario
Confirm-Kill 9000
Advance-Radio 20
Advance-Radio 24
Assert-Result (!$splash.Value -and $pending.Count -eq 0) 'Off by default'
$splash.Value=$true
$mp=$assembly.GetType('Overwatch.Comms.MultiplayerRadio')
$station=$assembly.GetType('Overwatch.Comms.MpStationReply')
Assert-Result (!$mp.GetMethod('Public',$static).Invoke($null,@($awacs,$kill)) -and !$station.GetMethod('Shared',$static).Invoke($null,@($awacs,$kill))) 'A local kill is never a team broadcast or a shared clearance'
$initial=$targets.Count
Confirm-Kill 0
Confirm-Kill 999999
Confirm-Kill 1001 $true
Confirm-Kill 765 $false $true
Advance-Radio 25
Advance-Radio 29
Assert-Result ($pending.Count -eq 0 -and $targets.Count -eq $initial) 'No new track from the kill feed, no friendlies or missiles'
Start-Scenario
Confirm-Kill 9000
Advance-Radio 40
Advance-Radio 42.99
Assert-Result ($pending.Count -eq 0) 'Wait through the short burst'
Advance-Radio 43
Expect-Call 0 $single
Confirm-Kill 9000
Advance-Radio 44
Advance-Radio 49
Assert-Result ($pending.Count -eq 1) 'Duplicate native kill remains silent'
Start-Scenario
Confirm-Kill 9000
Advance-Radio 50
Confirm-Kill 765
Confirm-Kill 9000
Advance-Radio 51
Confirm-Kill 1001
Advance-Radio 52.9
Assert-Result ($pending.Count -eq 0) 'A burst stays together'
Confirm-Kill 1002
Advance-Radio 53
Expect-Call 0 $group
Advance-Radio 56
Expect-Call 1 'Falcon 1-1, splash track 04.'
Assert-Result ($pending.Count -eq 2) 'New window on the boundary and no duplicate numbers'
Start-Scenario
foreach($id in 9000,765,1001,1002,1003,1004){Confirm-Kill $id}
Advance-Radio 60
Advance-Radio 63
Expect-Call 0 'Falcon 1-1, splash track 115, 121, 113, 04, and 2007.'
Expect-Call 1 'Falcon 1-1, splash track 09.'
Start-Scenario
Confirm-Kill 9000
Advance-Radio 70
$splash.Value=$false
Advance-Radio 71
$splash.Value=$true
Advance-Radio 74
Assert-Result ($pending.Count -eq 0) 'Turning off pending calls is immediate'
Confirm-Kill 765
Advance-Radio 75
Set-TestPilotSlot 2
Advance-Radio 78
Assert-Result ($pending.Count -eq 0) 'Pending kills cannot transfer between callsigns'
Confirm-Kill 1001
Advance-Radio 79
Invoke-Value $director 'ResetForAircraft' @([int]95)
Advance-Radio 83
Assert-Result ($pending.Count -eq 0) 'No old kill on a new aircraft'
Start-Scenario
Confirm-Kill 9000
Advance-Radio 90
Advance-Radio 86
Advance-Radio 95
Assert-Result ($pending.Count -eq 0) 'Reset pending call on clock rollback'
$mode=$world.GetType().GetField('Mode',$fields).FieldType
$solo=Get-Value $world 'Mode'
Set-Value $world 'Mode' ([Enum]::Parse($mode,'MultiplayerClient'))
Start-Scenario
Confirm-Kill 9000
Advance-Radio 110
Advance-Radio 114
Assert-Result ($pending.Count -eq 0) 'Client waits for a synchronized roster'
Set-Value $reg 'SharedRoster' $true
$shared=Get-Value $reg '_sharedNames'
$shared[[uint32]9000]=New-Value 'Comms.MpRosterEntry' @{Id=[uint32]9000;Kind=[byte]3;Name='Track 732'}
$shared[[uint32]765]=New-Value 'Comms.MpRosterEntry' @{Id=[uint32]765;Kind=[byte]1;Name='Track 999'}
Confirm-Kill 765
Confirm-Kill 9000
Confirm-Kill 1001
Advance-Radio 115
Advance-Radio 118
Expect-Call 0 'Falcon 1-2, splash track 732.'
Invoke-Value $reg 'ClearShared' @()
Set-Value $world 'Mode' $solo
$identity.GetMethod('Reset',$static).Invoke($null,@())
Assert-Result ([IO.File]::ReadAllText($cfgPath) -eq "[General]`nPlayerCallsign = Fargo 1-1`n") 'Legacy configuration remains untouched'
[IO.File]::Delete($cfgPath)
if(!(Test-Path "$bank/CasComponents/catalog.jsonl") -or !(Test-Path "$bank/RecordedRadio/player-addresses.jsonl")){
    if($RequireBank){throw 'Install the full recording bank in the test copy.'}
    Write-Output "$script:checks splash behavior checks passed. Voice checks require the full recording bank."
    exit 0
}

# Load the same catalogs in the same order as RadioAudioPlayer.Initialize.
$assembly.GetType('Overwatch.Speech.RecordedRadioLibrary').GetMethod('Load',$static).Invoke($null,@("$bank/RecordedRadio"))
$assembly.GetType('Overwatch.Audio.ProductionCast').GetMethod('Load',$static).Invoke($null,@([string]$bank))
$casType=$assembly.GetType('Overwatch.Speech.CasComponentLibrary')
$casType.GetMethod('Load',$static).Invoke($null,@("$bank/CasComponents"))
$cas=$casType.GetField('Current',$static).GetValue($null)
$providerType=$assembly.GetType('Overwatch.Speech.RecordedAudioProvider')
$provider=$providerType.GetConstructors()[0].Invoke([object[]]@($config))
$voiceSelect=$assembly.GetType('Overwatch.Audio.VoicePoolPolicy').GetMethod('Select',$static)
$processor=[Activator]::CreateInstance($assembly.GetType('Overwatch.Audio.RadioEffectProcessor'),[object[]]@($config))
$worker=Invoke-Value $processor 'CaptureWorker' @($awacs,$kill)
function Check-Recording([string]$expected,[string]$plan,[string]$label) {
    Expect-Call 0 $expected
    $text=$pending[0].Text
    $actual=(Invoke-Value $cas 'ExportPlan' @($text)) -join ','
    Assert-Result ($actual -ceq $plan) "$label exact recorded sequence $actual"
    $voice=$voiceSelect.Invoke($null,@($awacs,$kill,$text,[uint32]0))
    Assert-Result ($voice -eq '__radio_pool__:control01' -and (Invoke-Value $provider 'IsPrepared' @($voice,$text))) "$label assigned Overwatch voice"
    $clip=Invoke-Value $provider 'Resolve' @($voice,$text,$true)
    Assert-Result ($clip.NativeRadioColor -and !$clip.HoldingResponse -and $clip.SampleRate -eq 24000 -and $clip.Samples.Length -gt 30000) "$label decoded clean audio"
    $out=$worker.Invoke($clip)
    Assert-Result ($out.SampleRate -eq 24000 -and $out.Samples.Length -gt $clip.Samples.Length) "$label radio cues applied"
    if($SampleDir){
        $bytes=[byte[]]::new($out.Samples.Length*4)
        [Buffer]::BlockCopy($out.Samples,0,$bytes,0,$bytes.Length)
        [IO.File]::WriteAllBytes((Join-Path $SampleDir ($label+'.pcm')),$bytes)
    }
}
Start-Scenario
Confirm-Kill 9000
Advance-Radio 120
Advance-Radio 123
Check-Recording $single 'splash/address/1,splash/track,track-number/115/final' 'Single'
Start-Scenario
Confirm-Kill 9000
Confirm-Kill 765
Advance-Radio 125
Advance-Radio 128
Check-Recording $pair 'splash/address/1,splash/track,track-number/115/continuing,splash/and,track-number/121/final' 'Pair'
Start-Scenario
Confirm-Kill 9000
Advance-Radio 130
Confirm-Kill 765
Advance-Radio 131
Confirm-Kill 1001
Advance-Radio 132
Advance-Radio 133
Check-Recording $group 'splash/address/1,splash/track,track-number/115/continuing,track-number/121/continuing,splash/and,track-number/113/final' 'Triple'
Start-Scenario
foreach($id in 9000,765,1001,1002){Confirm-Kill $id}
Advance-Radio 134
Advance-Radio 137
Check-Recording 'Falcon 1-1, splash track 115, 121, 113, and 04.' 'splash/address/1,splash/track,track-number/115/continuing,track-number/121/continuing,track-number/113/continuing,splash/and,track-number/4/final' 'Four'
Start-Scenario
foreach($id in 9000,765,1001,1002,1003){Confirm-Kill $id}
Advance-Radio 138
Check-Recording 'Falcon 1-1, splash track 115, 121, 113, 04, and 2007.' 'splash/address/1,splash/track,track-number/115/continuing,track-number/121/continuing,track-number/113/continuing,track-number/4/continuing,splash/and,digit/2/continuing,digit/0/continuing,digit/0/continuing,digit/7/final' 'Five'
Start-Scenario
Set-TestPilotSlot 64
Confirm-Kill 1003
Advance-Radio 140
Advance-Radio 143
Check-Recording 'Falcon 1-64, splash track 2007.' 'splash/address/64,splash/track,digit/2/continuing,digit/0/continuing,digit/0/continuing,digit/7/final' 'Digits'
$numbers=[Collections.Generic.List[int]]::new()
$numbers.Add(115)
$defaultVoice=$providerType.GetField('CommandRadioVoiceId',$static).GetRawConstantValue()
foreach($slot in 1..64){
    $label="Falcon 1-$slot, splash track 115."
    $registered=Invoke-Value $cas 'RegisterSplash' @($label,[int]$slot,$numbers)
    $keys=Invoke-Value $cas 'ExportPlan' @($label)
    $clip=Invoke-Value $provider 'Resolve' @($defaultVoice,$label,$false)
    Assert-Result ($registered -and ($keys -join ',') -ceq "splash/address/$slot,splash/track,track-number/115/final" -and $clip.SampleRate -eq 24000 -and $clip.Samples.Length -gt 45000) "Recorded address for Falcon 1-$slot"
}
Assert-Result (!(Invoke-Value $cas 'RegisterSplash' @('Other, splash track 115.',[int]0,$numbers))) 'No substitution for an unknown callsign'
$casType.GetField('Enabled',$static).SetValue($null,$false)
Assert-Result (!(Invoke-Value $provider 'IsPrepared' @($defaultVoice,$group))) 'Disabled components do not produce a partial recording'
Write-Output "$script:checks splash checks passed"
