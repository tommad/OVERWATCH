$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot '../src'
$production=@('Speech/RadioMicrophone','Speech/VoiceCommandController','Speech/ServiceHealthPolicy',
    'Speech/SpeechTranscriptFilter','Speech/WaveCodec','Comms/RadioPttState','Comms/SpeechText',
    'Game/RadioMicrophoneCheck') | ForEach-Object { Join-Path $source "$_.cs" }
Add-Type -Path ($production+@("$PSScriptRoot/VoiceInput.Tests.cs")) -CompilerOptions '/nowarn:0649,0414,0169'
[Overwatch.Speech.VoiceInputTests]::Run()
