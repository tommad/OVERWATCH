param([string]$GameDir='C:/Program Files (x86)/Steam/steamapps/common/Nuclear Option',[switch]$SkipGame)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$destination=Join-Path $root 'verification'
New-Item -ItemType Directory -Force -Path $destination|Out-Null
$pwsh=(Get-Process -Id $PID).Path
$python=(Get-Command python -ErrorAction Stop).Source
# Bind the verification receipt to the inputs that actually ran. A DLL hash
# alone cannot establish that an edited source tree was the tested tree.
function Get-VerificationInputs {
    $paths=@(foreach($folder in @('src','services','setup','third-party','tests')) {
        Get-ChildItem (Join-Path $root $folder) -Recurse -File |
            Where-Object { [IO.Path]::GetRelativePath($root,$_.FullName) -notmatch '(^|[\\/])(obj|bin|__pycache__)[\\/]' }
    }) + @(Get-ChildItem $root -Filter 'Build*.ps1' -File) + @(Get-Item (Join-Path $root 'tools/Check-Release.py'))
    return @($paths | Sort-Object FullName | ForEach-Object {
        @{path=[IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/');sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}
    })
}
$inputsBefore=Get-VerificationInputs
$suites=@(
    @{Name='microphone-input';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-VoiceInput.ps1")}
    @{Name='settings-and-support';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Support.ps1")}
    @{Name='tower-clearances';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Clearances.ps1")}
    @{Name='assigned-cast';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-AssignedCast.ps1")}
    @{Name='radio-bindings';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-RadioBindings.ps1")}
    @{Name='team-voice-and-ordering';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-TeamVoice.ps1")}
    @{Name='recording-pipeline';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Pipeline.ps1")}
    @{Name='shared-missions';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Missions.ps1")}
    @{Name='event-inbox';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Inbox.ps1")}
    @{Name='recognition-worker';Program=$python;Args=@('-B',"$PSScriptRoot/Test-Worker.py")}
    @{Name='recognition-launcher';Program=$python;Args=@('-B',"$PSScriptRoot/Test-Launcher.py")}
    @{Name='nvidia-addon';Program=$python;Args=@('-B',"$PSScriptRoot/Test-Nvidia.py")}
    @{Name='installer';Program=$python;Args=@('-B',"$PSScriptRoot/Test-Installer.py")}
    @{Name='release-gates';Program=$python;Args=@('-B',"$PSScriptRoot/Test-Release-Gates.py")}
    @{Name='replacement-policies';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-ReplacementPolicies.ps1")}
    @{Name='fallback-contracts';Program=$python;Args=@('-B',"$PSScriptRoot/Test-FallbackContracts.py")}
)
if(!$SkipGame){
    $suites=@(@{Name='game-build';Program=$pwsh;Args=@('-NoProfile','-File',"$root/Build.ps1",'-GameDir',$GameDir)})+$suites
    $suites+=@(
        @{Name='runtime-grammar-wave-packet-hooks';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Rewrite.ps1",'-GameDir',$GameDir)}
        @{Name='inverno-atc';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Inverno.ps1",'-GameDir',$GameDir)}
        @{Name='controller-authority';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-ControllerAuthority.ps1",'-GameDir',$GameDir)}
        @{Name='splash-calls';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-SplashCalls.ps1",'-GameDir',$GameDir)}
        @{Name='datalink';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Datalink.ps1",'-GameDir',$GameDir)}
        @{Name='tower-strikes';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-TowerStrikes.ps1",'-GameDir',$GameDir)}
        @{Name='command-routing';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-Routing.ps1",'-GameDir',$GameDir)}
        @{Name='ground-roster';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-GroundRoster.ps1",'-GameDir',$GameDir)}
        @{Name='reported-radio-requests';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-ReportedRadioRequests.ps1",'-GameDir',$GameDir)}
        @{Name='tower-routing';Program=$pwsh;Args=@('-NoProfile','-File',"$PSScriptRoot/Test-TowerRouting.ps1",'-GameDir',$GameDir)}
    )
}
$results=foreach($suite in $suites){
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $program=$suite.Program;$arguments=$suite.Args
    $output=(& $program @arguments 2>&1|Out-String)
    $exit=$LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $destination ($suite.Name+'.log')),$output)
    Write-Host (($suite.Name)+': '+$(if($exit-eq 0){'PASS'}else{'FAIL'}))
    @{suite=$suite.Name;passed=($exit-eq 0);exit_code=$exit;elapsed_ms=$timer.ElapsedMilliseconds;log=($suite.Name+'.log')}
}
$binary=Join-Path $root 'bin/Overwatch.dll'
$inputsAfter=Get-VerificationInputs
$inputsChanged=(@($inputsBefore|ForEach-Object {$_.path+' '+$_.sha256}) -join "`n") -ne (@($inputsAfter|ForEach-Object {$_.path+' '+$_.sha256}) -join "`n")
$version=[regex]::Match((Get-Content (Join-Path $root 'src/Plugin.cs') -Raw),'public const string Version\s*=\s*"([^"]+)"').Groups[1].Value
if (!$version) { throw 'Cannot identify the plugin version.' }
$summary=@{development_build=$version;game_tests_run=(!$SkipGame);suites=$results;live_gameplay_tested=$false;authorship_certified=$false;input_files=$inputsBefore;inputs_changed_during_run=$inputsChanged;toolchain=@{powershell=$PSVersionTable.PSVersion.ToString();python=(& $python --version | Out-String).Trim()}}
if(Test-Path -LiteralPath $binary){$summary.binary_sha256=(Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant()}
$summary|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $destination 'results.json')
if(@($results|Where-Object {!$_.passed}).Count){throw 'One or more verification suites failed; see verification/results.json.'}
if($inputsChanged){throw 'Verification inputs changed while the suites ran. Rerun the suite against a stable tree.'}
Write-Output "All $($suites.Count) verification suites passed. Live gameplay remains untested."
