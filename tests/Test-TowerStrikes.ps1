param([Parameter(Mandatory)][string]$GameDir, [switch]$RequireBank)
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
function Test-Result($value,$what) { if(!$value){throw "Strike check failed: $what"}; $script:checks++ }
$checks=0
$sites=Import-Csv "$PSScriptRoot/Inverno.csv"
$bank=Join-Path $game 'BepInEx/plugins/OverwatchRadio/bank-overwatch-100-core'
if(!(Test-Path -LiteralPath "$bank/RecordedRadio/catalog.jsonl")){
    if($RequireBank){throw 'Missing installed voice bank'}
    Write-Output 'Recorded playback skipped without the optional 1.11 voice bank.'
    exit 0
}
$libType=Get-ModType 'Speech.RecordedRadioLibrary'
$castType=Get-ModType 'Audio.ProductionCast'
$libType.GetMethod('Load',$stat).Invoke($null,@("$bank/RecordedRadio"))
$castType.GetMethod('Load',$stat).Invoke($null,@([string]$bank))
$library=$libType.GetField('Current',$stat).GetValue($null)
$cast=$castType.GetField('Current',$stat).GetValue($null)
$tryRead=$libType.GetMethod('TryRead',$inst)
# Instantiate the same settings as first launch in a test-only process.
$cfgType=Get-ModType 'Config'
$configCtor=$cfgType.GetConstructors($inst) | Where-Object {$_.GetParameters().Length -eq 1} | Select-Object -First 1
$type=$configCtor.GetParameters()[0].ParameterType
$cfgPath=Join-Path ([System.IO.Path]::GetTempPath()) ("ow-check-"+[Guid]::NewGuid().ToString('N')+".cfg")
$f=[Activator]::CreateInstance($type,[object[]]@([string]$cfgPath,$false,$null))
$f.SaveOnConfigSet=$false
$paths=$type.Assembly.GetType('BepInEx.Paths',$true)
$paths.GetProperty('GameRootPath',$stat).SetValue($null,[string]$game)
$config=$configCtor.Invoke((,$f))
$processor=[Activator]::CreateInstance((Get-ModType 'Audio.RadioEffectProcessor'),[object[]]@($config))
$capture=$processor.GetType().GetMethod('CaptureWorker',$inst)
$native=Get-ModType 'Game.NativeTowerIncidents'
$stations=$native.GetField('Stations',$stat).GetValue($null)
$evidence=(Get-ModType 'Game.NuclearTowerTelemetry').GetField('Evidence',$stat).GetValue($null)
$reset=$evidence.GetType().GetMethod('Reset',$inst)
$damage=$native.GetMethod('Damage',$stat)
$kill=$native.GetMethod('ConfirmedDestroyed',$stat)
$wave=(Get-ModType 'Comms.TowerBlast').GetConstructors($inst)[0]
$directorType=Get-ModType 'Comms.CommsDirector'
$update=$directorType.GetMethod('UpdateTowerIncident',$inst)
$ctor=$directorType.GetConstructors($inst)[0]
$log=[Activator]::CreateInstance($ctor.GetParameters()[2].ParameterType,@('Strike tests'))
$player=New-ModObject 'Audio.RadioAudioPlayer'
$director=$ctor.Invoke(@($config,$player,$log))
$queue=Get-MemberValue $director '_queue'
$world=New-ModObject 'Game.Snapshot'
$receiptType=Get-ModType 'Comms.GroundSpeechPlayback'
$panel=Get-ModType 'Game.RadioNetPanel'
$panel.GetField('Active',$stat).SetValue($null,$true)
$panel.GetField('Selected',$stat).SetValue($null,[Enum]::Parse((Get-ModType 'Comms.RadioNet'),'Tower'))
function Set-Clock([single]$now){
    $world.Time=$now
    $update.Invoke($director,@($world))
}
function New-Station([string]$name,[int]$id,[uint32]$tower) {
    $fact=New-ModObject 'Comms.TowerIncidentFact'
    Set-MemberValue $fact 'AirbaseId' $id
    Set-MemberValue $fact 'TowerId' $tower
    Set-MemberValue $fact 'Name' $name
    Set-MemberValue $fact 'Friendly' $true
    Set-MemberValue $fact 'Known' $true
    if($id -eq 1){$panel.GetField('_towerName',$stat).SetValue($null,$name)}
    $stations.Add($id,$fact)
    return $fact
}
function Read-NextCall([string]$kind,[string]$station,[uint32]$id,[string]$channel){
    Test-Result ($queue.Count -eq 1) "$station expected $kind but got $($queue.Count) queued"
    $call=$queue[0]; $queue.RemoveAt(0)
    Test-Result ("$($call.Type)" -eq $kind -and $call.SubjectId -eq $id -and "$($call.Channel)" -eq $channel) "$station expected $kind on $channel, got $($call.Type) on $($call.Channel)"
    $name=(Get-ModType 'Comms.TowerRadioNames').GetMethod('Spoken',$stat).Invoke($null,@($station))
    Test-Result ($call.Text.Contains($name,[StringComparison]::OrdinalIgnoreCase)) "$name caption $($call.Text)"
    $receipt=$receiptType.GetMethod('Capture',$stat).Invoke($null,@($id,$call.Text))
    Test-Result ($null -ne $receipt -and $receiptType.GetMethod('IsValid',$stat).Invoke($null,@($receipt))) "$kind playback receipt"
    $tag=$call.RecordedVoice.Substring('__radio_pool__:'.Length)
    $readArgs=@($tag,$call.Text,$null)
    Test-Result ($tryRead.Invoke($library,$readArgs)) "$station decode $kind"
    $dry=$readArgs[2]
    $wet=$capture.Invoke($processor,@($call.Role,$call.Type)).Invoke($dry)
    Test-Result ($wet.Samples.Length -gt 200 -and $wet.SampleRate -eq 24000) "$station radio mix $kind"
    if($kind -eq 'TowerImpact'){Test-Result ($wet.Samples.Length -eq ($dry.Samples.Length+[int]($dry.SampleRate*.045)+[int]($dry.SampleRate*.11))) 'impact squelch without an end beep'}
    if($kind -eq 'TowerNuclearPanic'){Test-Result ($wet.Samples.Length -eq $dry.Samples.Length+3720) 'panic must cut off without a beep'}
    [void]$receiptType.GetMethod('Finished',$stat).Invoke($null,@($receipt))
    return ,$receipt
}
function Reset-Case{
    $directorType.GetMethod('ResetTowerIncident',$inst).Invoke($director,$null)
    $receiptType.GetMethod('Clear',$stat).Invoke($null,$null)
    $queue.Clear();$stations.Clear();$reset.Invoke($evidence,$null)
}
$blast=$wave.Invoke(@([uint32]11,[uint32]9,$true,$true))
$normal=$wave.Invoke(@([uint32]12,[uint32]9,$false,$true))
$dud=$wave.Invoke(@([uint32]13,[uint32]9,$true,$false))
function Invoke-Evidence([string]$method,[object[]]$values){$evidence.GetType().GetMethod($method,$inst).Invoke($evidence,$values)}
Invoke-Evidence 'Attach' @(-101,[uint32]9,$blast)
Invoke-Evidence 'Attach' @(-102,[uint32]9,$normal)
Invoke-Evidence 'Attach' @(-103,[uint32]9,$dud)
Invoke-Evidence 'Attach' @(-104,[uint32]98,$blast)
foreach($id in -101,-102,-103,-104,-105) {
    $result=Invoke-Evidence 'Source' @($id)
    Test-Result ((Get-MemberValue $result 'Nuclear') -eq ($id -eq -101)) "detonation identity $id"
}
Invoke-Evidence 'Destroy' @(-101)
Test-Result (!(Get-MemberValue (Invoke-Evidence 'Source' @(-101)) 'Nuclear')) 'retired wave'
Invoke-Evidence 'Detonated' @([uint32]11,[single]1,$true,$true)
Test-Result (Invoke-Evidence 'Projectile' @([uint32]11,[single]5)) 'armed nuclear fragment'
Test-Result (!(Invoke-Evidence 'Projectile' @([uint32]11,[single]11))) 'expired fragments'
$all=@((Get-ModType 'Comms.TowerRadioNames').GetProperty('Stations',$stat).GetValue($null) | Where-Object {$_ -notin 'Maris Heliport','The Farm'})
Test-Result ($all.Count -eq 52) 'station coverage'
foreach($name in $all){
    Reset-Case
    $fact=New-Station $name 1 88
    $other=New-Station 'Other airfield' 2 90
    $damage.Invoke($null,@([uint32]89,[single]1,[single]4,[uint32]11,$true))
    $damage.Invoke($null,@([uint32]88,[single]1,[single]0,[uint32]11,$true))
    Set-Clock 1
    Test-Result ($queue.Count -eq 0) 'neighbour and zero damage ignored'
    Set-MemberValue $fact 'LastInbound' ([single]2)
    Set-Clock 2
    $warning=Read-NextCall 'TowerThreatReport' $name 88 Tower
    foreach($i in 1..3){$damage.Invoke($null,@([uint32]88,[single]3,[single]2,[uint32]12,$false))}
    Set-Clock 3
    $hit=Read-NextCall 'TowerImpact' $name 88 Tower
    Set-Clock 4
    Test-Result ($queue.Count -eq 0 -and !(Get-MemberValue $fact 'Offline') -and (Get-MemberValue $fact 'HitSerial') -eq 1) 'nonlethal fragments interrupt once'
    $damage.Invoke($null,@([uint32]88,[single]6,[single]2,[uint32]11,$true))
    $damage.Invoke($null,@([uint32]88,[single]7,[single]4,[uint32]12,$false))
    Test-Result ($kill.Invoke($null,@([uint32]88,[single]7))) 'conventional knockout'
    Test-Result (!$kill.Invoke($null,@([uint32]88,[single]7))) 'repeat loss deduplicated'
    Set-Clock 7
    $lost=Read-NextCall 'TowerImpact' $name 88 Tower
    foreach($step in 1..4){
        Set-Clock (7+5*$step-4)
        Set-Clock (7+5*$step)
        $part=Read-NextCall @('','TowerLossCheck','TowerLossCheck','TowerLossBroadcast','TowerCevRequest')[$step] $name 88 @('','Tower','Tower','Command','Command')[$step]
    }
    Set-Clock 28;Set-Clock 100
    Test-Result ($queue.Count -eq 0 -and !(Get-MemberValue $other 'Offline')) 'one conventional sequence'
    $fact.GetType().GetMethod('Observe',$inst).Invoke($fact,@($true))
    Invoke-Evidence 'Repair' @([uint32]88)
    Set-Clock 101
    Test-Result (!$receiptType.GetMethod('IsValid',$stat).Invoke($null,@($lost))) 'repair cancels old receipts'
    Invoke-Evidence 'Attach' @(-301,[uint32]9,$blast)
    $source=Invoke-Evidence 'Source' @(-301)
    $damage.Invoke($null,@([uint32]88,[single]112,[single]10,(Get-MemberValue $source 'Projectile'),(Get-MemberValue $source 'Nuclear')))
    Test-Result ($kill.Invoke($null,@([uint32]88,[single]112))) 'delayed shockwave destruction'
    Set-Clock 112
    $panic=Read-NextCall 'TowerNuclearPanic' $name 88 Command
    Set-Clock 114
    Test-Result ($queue.Count -eq 0) 'pause before command confirmation'
    Set-Clock 116
    $confirm=Read-NextCall 'TowerLossBroadcast' $name 88 Command
    Set-Clock 200
    Test-Result ($queue.Count -eq 0 -and (Get-MemberValue $fact 'LossSerial') -eq 2) 'nuclear confirmation once, no conventional calls'
}
Write-Output "$checks tower strike checks passed for $($all.Count) station profiles."
