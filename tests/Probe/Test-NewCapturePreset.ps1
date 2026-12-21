# Run only in a fresh pwsh process. This compiles the real entry source against
# isolated stand-ins; it does not patch Studio or read a player's scene.
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '../../src/Probe/KKS_TomProbe/Plugin.cs'
Add-Type -Path $source, "$PSScriptRoot/ProbeEntryFixture.cs"
[ProbeEntryFixture]::Run()
