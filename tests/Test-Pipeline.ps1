$ErrorActionPreference='Stop'
Add-Type -Path @((Join-Path $PSScriptRoot 'Pipeline.Tests.cs'),(Join-Path $PSScriptRoot '../src/Audio/RecordedSpeechPipeline.cs')) -CompilerOptions '/nowarn:0649'
[Overwatch.Audio.PipelineTests]::Run()
