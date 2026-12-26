param([Parameter(Mandatory)][string]$GameDir, [switch]$RequireBank, [string]$SampleDir)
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
function Test-Result($value,$what) { if(!$value){throw "Inverno failed: $what"}; $script:checks++ }
$checks=0
$sites=Import-Csv "$PSScriptRoot/Inverno.csv"
Test-Result ($sites.Count -eq 35) '35 named locations'
$policy=Get-ModType 'Comms.TowerAirspacePolicy'
$names=Get-ModType 'Comms.TowerRadioNames'
$parse=(Get-ModType 'Comms.VoiceIntentParser').GetMethod('Parse',$stat)
$siteType=Get-ModType 'Comms.TowerAirspaceSite'
$layoutType=Get-ModType 'Comms.TowerAirspaceLayout'
$at=$layoutType.GetMethod('At',$inst)
$build=$layoutType.GetMethod('Build',$stat)
foreach($map in @('Inverno','Cold Front','16. Palace Arrest')){
    $included=@($sites|Where-Object { $_.Mission -in @('Inverno',$map) })
    $source=[Array]::CreateInstance($siteType,$included.Count)
    $positions=@{}
    $id=0
    foreach($field in $included) {
        $s=New-ModObject 'Comms.TowerAirspaceSite'
        $positions[$field.Name]=New-Position $field.X $field.Y $field.Z
        Set-MemberValue $s 'Id' ([int]($id+1))
        Set-MemberValue $s 'Name' $field.Name
        Set-MemberValue $s 'Position' $positions[$field.Name]
        Set-MemberValue $s 'Radius' ([single]$field.Radius)
        Set-MemberValue $s 'Friendly' $true
        Set-MemberValue $s 'Operational' $true
        $source[$id++]=$s
    }
    $layout=$build.Invoke($null,(,$source))
    $locals=Get-MemberValue $layout 'LocalAreas'
    $sectors=Get-MemberValue $layout 'ApproachAreas'
    Test-Result ($locals.Count -eq $included.Count -and $sectors.Count -eq 16) "$map sector count"
    foreach($area in @($locals)+@($sectors)){
        $boundary=$area.GetType().GetField('Boundary',$inst).GetValue($area)
        $surface=$policy.GetMethod('Area',$stat).Invoke($null,(,$boundary))
        Test-Result ($surface -gt 1) "$map zero-area cell"
    }
    foreach($field in $included) {
        $current=$at.Invoke($layout,@($positions[$field.Name]))
        Test-Result ($current.GetType().GetProperty('Key',$inst).GetValue($current) -ceq $field.Name) "$map local control at $($field.Name)"
        $site=Get-MemberValue $current 'Site'
        Test-Result ((Get-MemberValue $site 'Parent') -ceq $field.Parent) "$map parent of $($field.Name)"
        Test-Result ($current.GetType().GetProperty('Display',$inst).GetValue($current) -ceq $field.Radio) "spoken $($field.Name)"
        Test-Result ($names.GetMethod('Mentions',$stat).Invoke($null,@($field.Radio,$field.Name))) $field.Radio
        $intent=$parse.Invoke($null,@(($field.Radio+', Falcon one one, request takeoff'),'Overwatch','Falcon 1-1'))
        Test-Result ((Get-MemberValue $intent 'Station').ToString() -eq 'Tower' -and (Get-MemberValue $intent 'StationAddressed')) "voice prefix $($field.Radio)"
    }
    Set-MemberValue $source[0] 'Friendly' $false
    $hostile=$build.Invoke($null,(,$source))
    Test-Result ($null -eq $at.Invoke($hostile,@($positions[$included[0].Name]))) "$map enemy tower"
    Set-MemberValue $source[0] 'Friendly' $true
    Set-MemberValue $source[0] 'Operational' $false
    $offline=$build.Invoke($null,(,$source))
    $tower=$at.Invoke($offline,@($positions[$included[0].Name]))
    Test-Result (!$tower.GetType().GetProperty('Operational',$inst).GetValue($tower)) "$map dead tower"
    Write-Output "$map - $($locals.Count) local and $($sectors.Count) approach areas"
}
$context=New-ModObject 'Comms.RadioCommandContext'
Set-MemberValue $context 'Net' ([Enum]::Parse((Get-ModType 'Comms.RadioNet'),'Tower'))
Set-MemberValue $context 'Controller' 'Overwatch'
Set-MemberValue $context 'Player' 'Falcon 1-1'
Set-MemberValue $context 'Tower' 'Borealis International Airport'
Set-MemberValue $context 'TowerReady' $true
$decide=(Get-ModType 'Comms.DeterministicRadio').GetMethod('Decide',$stat)
foreach($request in 'inbound for Larix','request landing at Larix','request approach to Larix'){
    $phrase="Borealis Approach, Falcon one one, $request"
    $decision=$decide.Invoke($null,@($phrase,$context))
    Test-Result ((Get-MemberValue $decision 'Action') -eq 'execute') "$phrase routed as $(Get-MemberValue $decision 'Action')"
    foreach($inputText in $phrase,(Get-MemberValue $decision 'Words')){
        $dest=$names.GetMethod('DestinationWords',$stat).Invoke($null,@($inputText))
        Test-Result ($names.GetMethod('Mentions',$stat).Invoke($null,@($dest,'Larix Airbase'))) "destination lost from $dest"
        Test-Result (!$names.GetMethod('Mentions',$stat).Invoke($null,@($dest,'Borealis International Airport'))) "controller retained in $dest"
    }
}
$notOpencut=$names.GetMethod('Mentions',$stat).Invoke($null,@('Red Belt Opencut','Red Belt Airstrip'))
Test-Result (!$notOpencut) 'Red Belt Airstrip and Opencut must not cross-tune'
foreach($prefix in 'Borealis Approach','Juliet Three Control','November One Eight Control','Kramenka Approach') {
    $intent=$parse.Invoke($null,@(($prefix+', Falcon one one, request approach'),'Overwatch','Falcon 1-1'))
    Test-Result ((Get-MemberValue $intent 'Station').ToString() -eq 'Tower') $prefix
}
$runwayType=Get-ModType 'Game.RunwayInfo'
$label=(Get-ModType 'Game.InvernoAirfield').GetMethod('LabelParallel',$stat)
foreach($reverse in @($false,$true)){
    $strips=[Array]::CreateInstance($runwayType,2)
    for($index=0;$index -lt 2;$index++) {
        if($index -eq 0){$a=New-Position -14190 98 51502;$b=New-Position -16322 97 49713}
        else{$a=New-Position -15081 98 51570;$b=New-Position -17555 98 49495}
        $strip=New-ModObject 'Game.RunwayInfo'
        if($reverse){$strip.Start=$b;$strip.End=$a;$strip.Name='Runway 05'}
        else{$strip.Start=$a;$strip.End=$b;$strip.Name='Runway 23'}
        $strips[$index]=$strip
    }
    $label.Invoke($null,@('Borealis International Airport',$strips))
    $expected=if($reverse){'Runway 05R,Runway 05L'}else{'Runway 23L,Runway 23R'}
    Test-Result (($strips.Name -join ',') -ceq $expected) "Borealis $expected"
}
$matcher=Get-ModType 'Comms.TowerReadbackMatcher'
$params=@('Falcon one-one, runway two three left, cleared for takeoff.',$null)
Test-Result ($matcher.GetMethod('TryCreate',$stat).Invoke($null,$params)) 'readback created'
Test-Result ($matcher.GetMethod('IsMatch',$stat).Invoke($null,@('Falcon one one cleared for takeoff runway two three left',$params[1]))) 'correct parallel runway'
Test-Result (!$matcher.GetMethod('IsMatch',$stat).Invoke($null,@('Falcon one one cleared for takeoff runway two three right',$params[1]))) 'opposite side rejected'
Test-Result ($matcher.GetMethod('IsMatch',$stat).Invoke($null,@('Falcon 1-1 cleared for takeoff runway 23L',$params[1]))) 'compact parallel runway'
$params=@('Falcon one-one, contact Borealis Tower. Report field in sight.',$null)
Test-Result ($matcher.GetMethod('TryCreate',$stat).Invoke($null,$params)) 'approach handoff readback created'
Test-Result ($matcher.GetMethod('IsMatch',$stat).Invoke($null,@('Falcon one one contacting Borealis Tower',$params[1]))) 'handoff excludes next report'
Test-Result (!$matcher.GetMethod('IsMatch',$stat).Invoke($null,@('Falcon one one contacting Pathara Tower',$params[1]))) 'wrong tower rejected'
Write-Output "$checks geography and radio checks passed"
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
$inverno=$libType.GetProperty('InvernoCount',$inst).GetValue($library)
$lines=Get-Content -LiteralPath "$PSScriptRoot/../src/Audio/Inverno/lines.tsv"
Test-Result ($inverno -eq $lines.Count -and $inverno -eq 589) "$inverno of $($lines.Count) Inverno bindings"
$voice=$castType.GetMethod('TowerVoice',$inst)
$tryPick=$libType.GetMethod('TryPick',$inst)
$hasMatching=$libType.GetMethod('HasMatching',$inst)
$bind=$libType.GetMethod('BindSelected',$inst)
$tryRead=$libType.GetMethod('TryRead',$inst)
$stationFor=$libType.GetMethod('StationFor',$inst)
$ready=(Get-ModType 'Comms.TowerProcedureCoverage').GetMethod('Ready',$stat)
$slots=[Collections.Generic.Dictionary[string,string]]::new()
$unique=[Collections.Generic.HashSet[string]]::new()
foreach($field in $sites){
    $actor=$voice.Invoke($cast,@($field.Name))
    Test-Result (![string]::IsNullOrWhiteSpace($actor)) "assigned controller $($field.Name)"
    [void]$unique.Add($actor)
    $airport=New-ModObject 'Game.AirbaseInfo'
    $airport.Name=$field.Name
    if($field.Directions) {
        $d=$field.Directions.Split(' ')
        $physical=[Array]::CreateInstance($runwayType,$d.Count)
        for($i=0;$i -lt $d.Count;$i++) {
            $r=New-ModObject 'Game.RunwayInfo'
            $r.Name='Runway '+$d[$i];$r.Takeoff=$true;$r.Landing=$true
            $physical[$i]=$r
        }
        $airport.Runways=$physical
        foreach($number in 1..64) {
            Test-Result ($ready.Invoke($null,@($airport,"Falcon 1-$number"))) "$($airport.Name) complete runway procedure slot $number"
        }
    }
    $slots['tower_station']=$field.Name
    foreach($number in 1,2,64) {
        $slots['callsign']="Falcon 1-$number"
        $slots['awacs']='Tower'
        $slots['recorded_delivery']='composed'
        $actions=@('tower_queue_arrival_2_ahead_1','tower_queue_departure_2_generic','approach_sequence')
        if([int]$field.Pads -gt 0) {
            $actions+=@('vtol_proc_inbound','vtol_proc_continue','vtol_proc_hold','vtol_proc_depart','vtol_proc_land','vtol_proc_landed','vtol_proc_handoff','vtol_proc_waveoff')
        }
        foreach($action in $actions) {
            $slots['recorded_delivery']=if($action -eq 'vtol_proc_waveoff'){'urgent'}else{'composed'}
            Test-Result ($hasMatching.Invoke($library,@($actor,$action,$slots))) "$action slot $number $($field.Name)"
        }
    }
}
Test-Result ($unique.Count -eq 6) 'all production controllers represented'
Test-Result ($voice.Invoke($cast,@('Maris Airport')) -eq 'atc-05') 'original cast preserved'
Test-Result ($null -eq $voice.Invoke($cast,@('Landing zone'))) 'mission runway markers must not become controllers'
Write-Output "All 64 runway slots, pad, queue, and cast checks passed"
$slots.Clear()
$bindings=@{}
$reads=0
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
function Get-Worker([string]$role,[string]$type) {
    $capture.Invoke($processor,@([Enum]::Parse((Get-ModType 'Comms.RadioRole'),$role),[Enum]::Parse((Get-ModType 'Comms.RadioEventType'),$type)))
}
$towerWorker=Get-Worker 'Tower' 'TowerApproach'
$commandWorker=Get-Worker 'Awacs' 'CasBriefing'
$threatWorker=Get-Worker 'Tower' 'TowerThreatReport'
$panicWorker=Get-Worker 'Tower' 'TowerNuclearPanic'
$fxChecks=0
$captions=[ordered]@{}
function Save-Transmission($clip,$worker,[string]$style,[string]$label,[string]$caption) {
    Test-Result ($clip.NativeRadioColor -and $clip.SampleRate -eq 24000) "dry input $label"
    $n=$clip.Samples.Length
    $out=$worker.Invoke($clip)
    # At 24 kHz the normal squelch adds 3720 samples. The tower end tone
    # adds 1800. The PRC start/end pair adds 18000. Interrupted calls end abruptly.
    $expected=@{Tower=5520;Command=21720;Interrupted=3720}[$style]
    Test-Result ($out.SampleRate -eq 24000 -and $out.Samples.Length -eq ($n+$expected)) "$label $style got $($out.Samples.Length-$n) extra samples"
    Test-Result ($clip.Samples.Length -eq $n -and ![object]::ReferenceEquals($clip.Samples,$out.Samples)) "original audio retained $label"
    if($SampleDir){
        $bytes=[byte[]]::new($out.Samples.Length*4)
        [Buffer]::BlockCopy($out.Samples,0,$bytes,0,$bytes.Length)
        [IO.File]::WriteAllBytes((Join-Path $SampleDir ($label+'.pcm')),$bytes)
    }
    $script:captions[$label]=$caption
    $script:fxChecks++
}
$idxByName=@{}
for($n=0;$n -lt $sites.Count;$n++){$idxByName[$sites[$n].Name]='{0:D2}' -f $n}

foreach($row in $lines) {
    $field,$actor,$action,$rw,$script,$components,$reference=$row.Split([char]9)
    $slots['tower_station']=$field
    $slots['runway']=$rw
    $expectedName=($field -replace '^APPROACH\|','')
    if($action -eq 'approach_tower_handoff'){$expectedName=($sites | Where-Object Name -eq $field).Parent}
    Test-Result ($actor -ceq $voice.Invoke($cast,@($expectedName))) "actor mismatch $action $field"
    foreach($number in 1,64){
        $slots['callsign']="Falcon 1-$number"
        $params=@($actor,$action,$slots,$null)
        Test-Result ($tryPick.Invoke($library,$params)) "$field $action $rw slot $number"
        $line=$params[3]
        $text=Get-MemberValue $line 'Text'
        $expectedText=if($number -eq 1){$script}else{$script.Replace('Falcon one-one','Falcon one-sixty-four')}
        Test-Result ($text -ceq $expectedText) "$action $field $rw spoke '$text', expected '$expectedText'"
        $tag=$bind.Invoke($library,@($line,[int]-1))
        $params=@($tag,$text,$null)
        Test-Result ($tryRead.Invoke($library,$params)) "decode $action $field $rw slot $number"
        $clip=$params[2]
        Test-Result ($clip.SampleRate -eq 24000 -and $clip.Samples.Length -gt 4800 -and $clip.Samples.Length -lt 24*24000) "sample count $field $action $rw"
        $bindings[$tag]=@($text,$field)
        if($number -eq 1 -and (($action -in @('approach_inbound','approach_tower_handoff','tower_player_delivery') -and !$rw) -or ($field -eq 'Borealis International Airport' -and $rw -eq 'runway two three left' -and $action -in @('tower_player_delivery','tower_queue_lineup','tower_proc_takeoff','tower_proc_land')))){
            $stem=$idxByName[($field -replace '^APPROACH\|','')]+'-'+$action
            if($rw){$stem+='-23L'}
            Save-Transmission $clip $towerWorker Tower $stem $text
        }
        $reads++
    }
}
# Simulate network playback without the sender's small, local recent-take cache.
$libType.GetField('_selected',$inst).GetValue($library).Clear()
foreach($entry in $bindings.GetEnumerator()) {
    Test-Result ($stationFor.Invoke($library,@($entry.Key,$entry.Value[0])) -ceq $entry.Value[1]) "remote station identity $($entry.Value[1])"
}
Test-Result ($bindings.Count -eq $reads) 'each address and field has a separate playback binding'

# Named controller calls and reports must remain usable independently of the
# geographic label a mission displays. Check both playback and remote plan export.
$casType=Get-ModType 'Speech.CasComponentLibrary'
$casType.GetMethod('Load',$stat).Invoke($null,@("$bank/CasComponents"))
$cas=$casType.GetField('Current',$stat).GetValue($null)
$location=$casType.GetMethod('LocationKeys',$inst)
$register=$casType.GetMethod('Register',$inst)
$readCas=$casType.GetMethod('TryRead',$inst)
$export=$casType.GetMethod('ExportPlan',$inst)
$import=$casType.GetMethod('ImportPlan',$inst)
$locType=Get-ModType 'Comms.InvernoAtc'
$prefix='Falcon one-one, Overwatch. '
function Test-Command([string]$line,[string]$file,[string]$place) {
    Test-Result ($line.Contains($place)) "$file caption missing $place in $line"
    $keys=$export.Invoke($cas,@($line))
    Test-Result ($keys.Length -ge 1 -and $import.Invoke($cas,@($line,$keys))) "export and import $file"
    $params=@('control01',$line,$null)
    Test-Result ($readCas.Invoke($cas,$params)) "decode $file"
    Save-Transmission $params[2] $commandWorker Command $file $line
}
$courtesy=(Get-ModType 'Comms.PlayerDialoguePolicy').GetMethod('Courtesy',$stat)
Test-Result ($courtesy.Invoke($null,@('Borealis Approach, Falcon one one, roger','Falcon 1-1'))) 'named approach courtesy'
Test-Result (!$courtesy.Invoke($null,@('Borealis Approach, Falcon one two, roger','Falcon 1-1'))) 'other pilot not acknowledged'
$castCounts=@{}
foreach($field in $sites){
    $n=$idxByName[$field.Name]
    $actor=$voice.Invoke($cast,@($field.Name))
    $castCounts[$actor]++
    if($field.Name -ne $field.Parent){
        Test-Result ($actor -ne $voice.Invoke($cast,@($field.Parent))) "controller diversity at $($field.Name)"
    }
    $place=$locType.GetMethod('LocationName',$stat).Invoke($null,@($field.Name))
    foreach($preposition in 'inside','north of','northeast of','east of','southeast of','south of','southwest of','west of','northwest of'){
        $keys=$location.Invoke($cas,@("Target area $preposition $($field.Name)."))
        Test-Result ($keys.Count -eq 2 -and $keys[1] -ceq "alert/impact-location/inverno-$n") "relative location $preposition $($field.Name)"
        $params=@($prefix,$keys,$null)
        Test-Result ($register.Invoke($cas,$params) -and $params[2] -ceq "Target area $preposition $place.") "spoken location $preposition $place"
        if($preposition -eq 'northeast of'){
            $brief=[string[]](@('count/armor/2','targets/tracks-are','track-number/1/continuing','targets/and','track-number/2/final')+$keys+@('bearing/045','range/metric/10'))
            $params=@($prefix,$brief,$null)
            Test-Result ($register.Invoke($cas,$params)) "CAS brief $place"
            Test-Command ($prefix+$params[2]) "$n-brief" $place
        }
    }
    foreach($kind in 'RecoveryField','HomePlateField'){
        $key=$casType.GetMethod($kind,$inst).Invoke($cas,@($field.Name))
        Test-Result ($key -like "*/inverno-$n") "$kind $place"
        $message=if($kind -eq 'RecoveryField'){[string[]]@('recovery/mayday',$key,'recovery/handoff')}else{[string[]]@($key)}
        $params=@($prefix,[string[]]@($message),$null)
        Test-Result ($register.Invoke($cas,$params)) "register $kind $place"
        Test-Command ($prefix+$params[2]) "$n-$kind" $place
    }
    foreach($kind in 'RegisterAreaAlert','RegisterNuclearAlert'){
        $keys=[string[]]@()
        if($kind -eq 'RegisterAreaAlert'){$keys=[string[]]@('alert/incoming-missiles')}
        $params=@($field.Name,$keys,$null)
        Test-Result ($casType.GetMethod($kind,$inst).Invoke($cas,$params)) "$kind $place"
        Test-Command $params[2] "$n-$kind" $place
    }
    $params=@([string[]]@($field.Name),$null)
    Test-Result ($casType.GetMethod('RegisterImpactLocations',$inst).Invoke($cas,$params)) "impact $place"
    Test-Command $params[1] "$n-impact" $place
    $slots.Clear()
    $slots['tower_station']=$field.Name
    foreach($key in 'tower_incident_threat','tower_incident_check1','tower_incident_check2','tower_incident_offline','tower_incident_cev','tower_nuclear_panic','tower_nuclear_confirm'){
        $speaker=if($key -in 'tower_incident_threat','tower_nuclear_panic'){$actor}else{'control01'}
        $params=@($speaker,$key,$slots,$null)
        Test-Result ($tryPick.Invoke($library,$params)) "missing $key $place"
        $take=$params[3]
        $text=Get-MemberValue $take 'Text'
        Test-Result ($text.Contains($field.Radio)) "$key wrong station $text"
        $tag=$bind.Invoke($library,@($take,[int]-1))
        $argsOut=@($tag,$text,$null)
        Test-Result ($tryRead.Invoke($library,$argsOut)) "decode $key $place"
        Test-Result ($stationFor.Invoke($library,@($tag,$text)) -ceq $field.Name) "remote $key $place"
        if($speaker -eq 'control01'){Save-Transmission $argsOut[2] $commandWorker Command "$n-$key" $text}
        elseif($key -eq 'tower_incident_threat'){Save-Transmission $argsOut[2] $threatWorker Interrupted "$n-$key" $text}
        else{Save-Transmission $argsOut[2] $panicWorker Interrupted "$n-$key" $text}
    }
}
foreach($number in $castCounts.Values){Test-Result ($number -in 5,6) 'balanced station coverage'}
Test-Result ($location.Invoke($cas,@('Target area inside Nowhere.')).Count -eq 0) 'unknown destination must not borrow a recording'
Test-Result ($location.Invoke($cas,@('Target area inside Maris Airport.')).Count -eq 1) 'retain prior map full reads'
Test-Result ($fxChecks -eq 545 -and $captions.Count -eq $fxChecks) 'every preview has a unique identity'
if($SampleDir){$captions | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $SampleDir 'Calls.json') -Encoding UTF8}
Write-Output "$fxChecks transmissions through radio effects and cues. 315 CAS locations, 35 sites, 6 controller profiles."
Write-Output "$checks Inverno checks passed, $inverno station bindings, $reads decoded calls across 35 sites."

