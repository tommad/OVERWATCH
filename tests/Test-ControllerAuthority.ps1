param([string]$GameDir='C:/Program Files (x86)/Steam/steamapps/common/Nuclear Option')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dirs=@("$GameDir/BepInEx/core","$GameDir/NuclearOption_Data/Managed","$root/bin")
$resolver={param($context,$name) foreach($dir in $dirs){$path=Join-Path $dir ($name.Name+'.dll');if(Test-Path -LiteralPath $path){return $context.LoadFromAssemblyPath($path)}};return $null}.GetNewClosure()
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving($resolver)
$assembly=[Reflection.Assembly]::LoadFrom("$root/bin/Overwatch.dll")
$instance=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,Public,NonPublic'
$type=$assembly.GetType('Overwatch.Comms.MpStationReply')
$reply=[Activator]::CreateInstance($type,$true)
foreach($pair in @(
    @('Sequence',[uint32]1),
    @('Role',[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioRole'),'Tower')),
    @('Type',[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioEventType'),'TowerTakeoff')),
    @('Station','Nonexistent authority test tower'),
    @('Text','Falcon 1-1, cleared for takeoff runway 27.'),
    @('Voice','nonexistent-authority-test-voice'),
    @('Seconds',[single]4),@('Priority',[int]3)
)){$type.GetField($pair[0],$instance).SetValue($reply,$pair[1])}
$stream=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($stream,[Text.Encoding]::UTF8,$true)
$type.GetMethod('Write',$instance).Invoke($reply,@($writer,$false))|Out-Null
$writer.Flush();$stream.Position=0
$reader=[IO.BinaryReader]::new($stream,[Text.Encoding]::UTF8,$true)
$accepted=$null-ne$type.GetMethod('Read',$static).Invoke($null,@($reader,$false,$false))
$reader.Dispose();$writer.Dispose();$stream.Dispose()
if($accepted){throw 'Unattributed controller reply was accepted'}
$radio=$assembly.GetType('Overwatch.Comms.MultiplayerRadio')
if($radio.GetMethod('TimelineRequest',$static) -or $radio.GetMethod('RelayStationReply',$static)){throw 'A client controller relay is present'}
foreach($kind in @('TowerTakeoff','TowerImpact','TowerNuclearPanic','TowerThreatReport','TowerLossBroadcast','TowerLossCheck','TowerCevRequest','CasBriefing','VoiceCommandResponse')){
    $role=if($kind -in @('TowerTakeoff','TowerImpact','TowerNuclearPanic','TowerThreatReport')){'Tower'}else{'Awacs'}
    $r=[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioRole'),$role)
    $t=[Enum]::Parse($assembly.GetType('Overwatch.Comms.RadioEventType'),$kind)
    $type.GetField('Role',$instance).SetValue($reply,$r)
    $type.GetField('Type',$instance).SetValue($reply,$t)
    $type.GetField('Origin',$instance).SetValue($reply,[uint32]1)
    $local=$type.GetMethod('LocalOnly',$static).Invoke($null,@($r,$t))
    if($local -ne ($kind -in @('TowerTakeoff','CasBriefing','VoiceCommandResponse'))){throw "Unexpected local reply for $kind"}
    foreach($hostFrame in @($false,$true)){
        $stream=[IO.MemoryStream]::new()
        $writer=[IO.BinaryWriter]::new($stream,[Text.Encoding]::UTF8,$true)
        $type.GetMethod('Write',$instance).Invoke($reply,@($writer,$hostFrame))
        $writer.Flush();$stream.Position=0
        $reader=[IO.BinaryReader]::new($stream,[Text.Encoding]::UTF8,$true)
        $result=$type.GetMethod('Read',$static).Invoke($null,@($reader,$hostFrame,$true))
        if(($null -ne $result) -ne $hostFrame){throw "Unexpected frame result for $kind"}
        $reader.Dispose();$writer.Dispose();$stream.Dispose()
    }
}
Write-Output 'Host-only controller relay and local reply policy passed. Live peer tests pending.'
