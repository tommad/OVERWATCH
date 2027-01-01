param([string]$SampleLog)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../src'
$files=@('FixedControllerSetting','Support/BugReport','Support/SupportClient','Comms/PlayerRadioIdentity',
    'Game/RadioShortcut','Game/GameControllers','Game/DirectRadio','Game/ExtendedBindings','Game/DirectState','Game/WindowsJoystick','Game/RadioSettingsModel','Game/AdvancedSettings','Game/RadioBindingCapture') | ForEach-Object {Join-Path $src "$_.cs"}
# Use the complete production binding list with a small in-memory BepInEx adapter.
$plugin=Get-Content (Join-Path $src 'Plugin.cs') -Raw
$config=$plugin.Substring($plugin.IndexOf('internal sealed class Config'))
$fixture=Join-Path ([IO.Path]::GetTempPath()) ("ow-config-"+[guid]::NewGuid()+".cs")
$work=Join-Path ([IO.Path]::GetTempPath()) ("ow-report-"+[guid]::NewGuid())
try {
    $null=[IO.Directory]::CreateDirectory($work)
    [IO.File]::WriteAllText($fixture,'using BepInEx.Configuration;using UnityEngine;namespace Overwatch {'+$config)
    Add-Type -Path ($files+@($fixture,"$PSScriptRoot/Support.Tests.cs","$PSScriptRoot/GameController.Tests.cs")) -CompilerOptions '/nowarn:0649,0414,0169,SYSLIB0014'
    [Overwatch.Support.SupportTests]::Run($work,$SampleLog,(Join-Path $src 'Support'))
} finally {
    [IO.File]::Delete($fixture)
    [IO.File]::Delete((Join-Path $work 'fixture.log'))
    [IO.Directory]::Delete($work)
}
