$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../src/Game'
Add-Type -Path @("$src/RadioBindingCapture.cs","$PSScriptRoot/RadioBindingCapture.Tests.cs")
[Overwatch.Tests.RadioBindingTests]::Run()
