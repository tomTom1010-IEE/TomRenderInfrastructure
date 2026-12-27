#Requires -Version 7.2
# Assemble just the public source overlays and two locally provided SDK inputs.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$BSDF,
    [Parameter(Mandatory=$true)][string]$TomX,
    [Parameter(Mandatory=$true)][string]$ModdingTools,
    [Parameter(Mandatory=$true)][string]$Destination
)
$ErrorActionPreference='Stop'
$BSDF=(Resolve-Path -LiteralPath $BSDF).Path
$TomX=(Resolve-Path -LiteralPath $TomX).Path
$ModdingTools=(Resolve-Path -LiteralPath $ModdingTools).Path
$dst=[IO.Path]::GetFullPath($Destination)
if ((Test-Path -LiteralPath $dst) -or $dst -match '\\(UserData|BepInEx|mods|CharaStudio_Data|Koikatu_Data|Assets)($|\\)') {
    throw 'Choose a new, empty staging location outside the game and all three checkouts.'
}
foreach($root in $PSScriptRoot,$BSDF,$TomX,$ModdingTools) {
    if ($dst.StartsWith($root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) {
        throw "Do not stage inside $root"
    }
}
if ((Get-Content -LiteralPath "$ModdingTools\ProjectSettings\ProjectVersion.txt" -First 1) -notmatch '^m_EditorVersion: 5\.6\.2f1$') {
    throw 'Use a KoikatsuModdingTools project for Unity 5.6.2f1.'
}
function Include([string]$root,[string[]]$paths) {
    foreach ($rel in $paths) {
        $from=Join-Path $root $rel
        $to=Join-Path $dst $rel
        if ((Get-Item -LiteralPath $from).LinkType -or (Test-Path -LiteralPath $to)) {throw $from}
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        Copy-Item -LiteralPath $from -Destination $to -Recurse
    }
}
Include $ModdingTools @('Assets/Scripts/ItemComponent.cs','ProjectSettings/ProjectVersion.txt')
Include $PSScriptRoot @('Assets/Mods/TomLightingProbes','Assets/Mods/TomLightingProbes.meta',
    'Source/TomKK56/Runtime','Source/TomKK56/Build','Source/TomKK56/Inputs','Source/TomKK56/Tests',
    'Source/TomKK56/INSTALL.md','Source/TomKK56/INSTALL.zh-CN.md','LICENSE','LICENSES')
Include $BSDF @('Assets/Mods/TomBSDF','Assets/Mods/TomBSDF.meta','Source/TomKK56/Build/Legacy','Source/TomKK56/Inputs/LUT')
Include $TomX @('Assets/Mods/TomX','Assets/Mods/TomX.meta')
Write-Host "Source ready: $dst\Source\TomKK56"
