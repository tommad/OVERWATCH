param([Parameter(Mandatory=$true)][string]$GameDir)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'bin') | Out-Null
& (Join-Path $PSScriptRoot 'Build-Vorbis.ps1') -GameDir $GameDir
$game = [IO.Path]::GetFullPath($GameDir)
$managed = Join-Path $game 'NuclearOption_Data\Managed'
$core = Join-Path $game 'BepInEx\core'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$sourceRoot = Join-Path $PSScriptRoot 'src'
Get-ChildItem $sourceRoot -Recurse -Filter *.cs | Where-Object { [IO.Path]::GetRelativePath($sourceRoot,$_.FullName) -notmatch '(^|[\\/])(obj|bin)[\\/]' } | Sort-Object FullName | ForEach-Object {
    $relativePath = 'src/' + [IO.Path]::GetRelativePath($sourceRoot, $_.FullName).Replace('\', '/')
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), $null, $relativePath))
}
$refs = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
Get-ChildItem $managed -Filter *.dll | Sort-Object Name | ForEach-Object { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)) }
foreach ($name in @('BepInEx.dll','0Harmony.dll')) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core $name))) }
$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $PSScriptRoot 'bin/OVERWATCH.Vorbis.dll')))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Overwatch', $trees, $refs, $options)
$resourcePath = Join-Path $PSScriptRoot 'src/Speech/phrases.json'
# Embed the same resource bytes from a GitHub source archive or a Windows checkout.
$phraseText = [IO.File]::ReadAllText($resourcePath)
$phraseBytes = [Text.Encoding]::UTF8.GetBytes(($phraseText -replace "\r?\n", "`r`n"))
$provider = [Func[IO.Stream]]({ [IO.MemoryStream]::new($phraseBytes, $false) }.GetNewClosure())
$resources = [System.Collections.Generic.List[Microsoft.CodeAnalysis.ResourceDescription]]::new()
$resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new('Overwatch.Speech.phrases.json', $provider, $true))
Get-ChildItem "$PSScriptRoot\src\Audio\Cues" -Filter *.wav | Sort-Object Name | ForEach-Object {
    $cuePath = $_.FullName
    $cueProvider = [Func[IO.Stream]]({ [IO.File]::OpenRead($cuePath) }.GetNewClosure())
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new(('Overwatch.Audio.Cues.' + $_.Name), $cueProvider, $true))
}
Get-ChildItem "$PSScriptRoot\src\Audio\Beds" -Filter *.wav | Sort-Object Name | ForEach-Object {
    $bedPath = $_.FullName
    $bedProvider = [Func[IO.Stream]]({ [IO.File]::OpenRead($bedPath) }.GetNewClosure())
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new(('Overwatch.Audio.Beds.' + $_.Name), $bedProvider, $true))
}
Get-ChildItem "$PSScriptRoot\src\Audio\Inverno" -File | Where-Object { $_.Extension -eq '.wav' -or $_.Name -eq 'lines.tsv' } | Sort-Object Name | ForEach-Object {
    $componentPath = $_.FullName
    $componentProvider = [Func[IO.Stream]]({ [IO.File]::OpenRead($componentPath) }.GetNewClosure())
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new(('Overwatch.Audio.Inverno.' + $_.Name), $componentProvider, $true))
}
$outputPath = Join-Path $PSScriptRoot 'bin/Overwatch.dll'
$stream = [IO.File]::Create($outputPath)
try { $result = $compilation.Emit($stream, $null, $null, $null, $resources) } finally { $stream.Dispose() }
$result.Diagnostics | ForEach-Object { $_.ToString() } | Set-Content (Join-Path $PSScriptRoot 'bin/Build-diagnostics.txt')
$result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
if (!$result.Success) { throw 'Compilation failed' }
# Distribute only the public report route. Reject credentials, direct webhooks and query strings.
$reportPath = Join-Path $sourceRoot 'Support/report-endpoint.txt'
$reportRoute = [IO.File]::ReadAllText($reportPath).Trim()
if ($reportRoute -cnotmatch '\Ahttps://[a-z0-9-]+\.[a-z0-9-]+\.workers\.dev/v1/reports\z' -or $reportRoute.Length -gt 255) {
    throw 'Invalid public OVERWATCH report address. Keep Discord credentials out of the build.'
}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'bin/report-endpoint.txt'), $reportRoute + [Environment]::NewLine)
# Stage first-party scripts only. The verified release supplies the portable
# runtime, pinned descriptors and model payloads separately.
foreach($folder in 'services','Setup'){
    $dest=Join-Path $PSScriptRoot "bin/$folder"
    New-Item -ItemType Directory -Force $dest | Out-Null
    Get-ChildItem (Join-Path $PSScriptRoot $folder.ToLowerInvariant()) -File -Filter '*.py' |
        Copy-Item -Destination $dest -Force
}
Write-Output "Built $outputPath"
