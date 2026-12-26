param([string]$GameDir = 'C:/Program Files (x86)/Steam/steamapps/common/Nuclear Option')
$ErrorActionPreference = 'Stop'
$bin = Join-Path $PSScriptRoot '../bin'
$dirs = @("$GameDir/BepInEx/core", "$GameDir/NuclearOption_Data/Managed", $bin)
$resolver = {
    param($context, $name)
    foreach ($dir in $dirs) {
        $p = Join-Path $dir ($name.Name + '.dll')
        if (Test-Path -LiteralPath $p) { return $context.LoadFromAssemblyPath($p) }
    }
    return $null
}.GetNewClosure()
[Runtime.Loader.AssemblyLoadContext]::Default.add_Resolving($resolver)
$asm = [Reflection.Assembly]::LoadFrom("$bin/Overwatch.dll")
$fields = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$t = $asm.GetType('Overwatch.Comms.RadioCommandContext')
$net = $t.GetField('Net', $fields)
$ctx = [Activator]::CreateInstance($t, $true)
$settings = @{ Net = [Enum]::Parse($net.FieldType, 'Tower'); Player = 'Falcon 1-1'; Controller = 'Overwatch'
    Tower = 'Opal Airport'; Grounded = $true }
foreach ($entry in $settings.GetEnumerator()) { $t.GetField($entry.Key, $fields).SetValue($ctx, $entry.Value) }
$decide = $asm.GetType('Overwatch.Comms.DeterministicRadio').GetMethod('Decide', [Reflection.BindingFlags]'Static,NonPublic')
$cases = @(
    @('Opal Tower Unassigned Aircraft, Requesting a Call Sign', 'execute', 'callsign_delivery'),
    @('Opal Tower, Unassigned Aircraft, Requesting callsign', 'execute', 'callsign_delivery'),
    @('Tower, requesting a callsign', 'execute', 'callsign_delivery'),
    @('Feldspar Tower, unassigned aircraft requesting a callsign', 'clarify', ''),
    @('Opal Tower, do not assign me a callsign', 'ignore', '')
)
$rows = foreach ($case in $cases) {
    $result = $decide.Invoke($null, [object[]]@($case[0], $ctx))
    $action = $result.GetType().GetField('Action', $fields).GetValue($result)
    $family = $result.GetType().GetField('Family', $fields).GetValue($result)
    if ($action -ne $case[1] -or "$family" -ne $case[2]) { throw "Unexpected route for '$($case[0])': $action $family" }
    @{phrase = $case[0]; action = $action; family = $family}
}
@{dll_sha256 = (Get-FileHash -LiteralPath "$bin/Overwatch.dll").Hash.ToLowerInvariant(); cases = $rows} |
    ConvertTo-Json -Depth 5 | Tee-Object (Join-Path $PSScriptRoot '../verification/Routing-verification.json')




