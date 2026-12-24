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
$admissionType=$assembly.GetType('Overwatch.Comms.MpReplyAdmission')
$admission=[Activator]::CreateInstance($admissionType,$true)
$rateAccepted=$admissionType.GetMethod('Admit',$instance).Invoke($admission,@([uint32]12,[uint32]1,[single]10))
$source=Get-Content "$root/src/Comms/MultiplayerRadioTimeline.cs" -Raw
$directOffer=$source.Contains('reply.Origin=owner;HostOffer(reply,subject,flags,null);')
$evidence=@{
    binary_sha256=(Get-FileHash "$root/bin/Overwatch.dll" -Algorithm SHA256).Hash.ToLowerInvariant()
    fabricated_packet_passed_shape_validation=$accepted
    fabricated_sequence_passed_admission=$rateAccepted
    current_request_path_directly_offers_client_payload=$directOffer
    live_network_exploit_tested=$false
    scope='Actual compiled packet decoder and admission policy; static request-path inspection. No game/network exploit was executed.'
    host_verification_implemented=$false
}
$evidence|ConvertTo-Json|Set-Content "$root/verification/controller-authority.json"
$reader.Dispose();$writer.Dispose();$stream.Dispose()
if($accepted-and$rateAccepted-and$directOffer){Write-Output 'CONFIRMED: controller metadata admission does not establish host world authority.'}
else{throw 'Authority path changed; review the implementation and replace this characterization before clearing the release gate.'}
