$ErrorActionPreference='Stop'
Add-Type -Path @((Join-Path $PSScriptRoot 'Inbox.Tests.cs'),(Join-Path $PSScriptRoot '../src/Comms/BoundedInbox.cs'))
[Overwatch.Comms.InboxTests]::Run()
