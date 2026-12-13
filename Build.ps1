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
Get-ChildItem "$PSScriptRoot\src" -Recurse -Filter *.cs | Where-Object { $_.FullName -notmatch '\\obj\\|\\bin\\' } | ForEach-Object {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_.FullName), $null, $_.FullName))
}
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('[assembly: System.Reflection.AssemblyVersion("1.0.2")] [assembly: System.Reflection.AssemblyInformationalVersion("1.0.2-deterministic-speech")]'))
$refs = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
Get-ChildItem $managed -Filter *.dll | ForEach-Object { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)) }
foreach ($name in @('BepInEx.dll','0Harmony.dll')) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core $name))) }
Get-ChildItem (Join-Path $PSScriptRoot 'bin') -Filter *.dll | ForEach-Object { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)) }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RadioChatter', $trees, $refs, $options)
$resourcePath = Join-Path $PSScriptRoot 'src/Speech/phrases.json'
$provider = [Func[IO.Stream]]{ [IO.File]::OpenRead($resourcePath) }
$resources = [System.Collections.Generic.List[Microsoft.CodeAnalysis.ResourceDescription]]::new()
$resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new('RadioChatter.Speech.phrases.json', $provider, $true))
Get-ChildItem "$PSScriptRoot\src\Audio\Cues" -Filter *.wav | ForEach-Object {
    $cuePath = $_.FullName
    $cueProvider = [Func[IO.Stream]]({ [IO.File]::OpenRead($cuePath) }.GetNewClosure())
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new(('RadioChatter.Audio.Cues.' + $_.Name), $cueProvider, $true))
}
Get-ChildItem "$PSScriptRoot\src\Audio\Beds" -Filter *.wav | ForEach-Object {
    $bedPath = $_.FullName
    $bedProvider = [Func[IO.Stream]]({ [IO.File]::OpenRead($bedPath) }.GetNewClosure())
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new(('RadioChatter.Audio.Beds.' + $_.Name), $bedProvider, $true))
}
$outputPath = Join-Path $PSScriptRoot 'bin/RadioChatter.dll'
$stream = [IO.File]::Create($outputPath)
try { $result = $compilation.Emit($stream, $null, $null, $null, $resources) } finally { $stream.Dispose() }
$result.Diagnostics | ForEach-Object { $_.ToString() } | Set-Content (Join-Path $PSScriptRoot 'bin/Build-diagnostics.txt')
$result.Diagnostics | Where-Object { $_.Severity -eq 'Error' } | ForEach-Object { $_.ToString() }
if (!$result.Success) { throw 'Compilation failed' }
Write-Output "Built $outputPath"





































