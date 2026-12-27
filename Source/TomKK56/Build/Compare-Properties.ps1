#Requires -Version 7.2
# Authoring check only. Takes the live KKS trees, including uncommitted changes.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$BSDFShaders,
    [Parameter(Mandatory=$true)][string]$XShaders,
    [Parameter(Mandatory=$true)][string]$Infrastructure,
    [string]$Report
)
$ErrorActionPreference='Stop'
$mods=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\..\Assets\Mods")

function Read-Props([string[]]$Roots) {
    $index=[hashtable]::new([StringComparer]::Ordinal)
    foreach($dir in $Roots) {
        foreach($f in Get-ChildItem -LiteralPath $dir -Recurse -File -Filter '*.shader') {
            $text=Get-Content -LiteralPath $f.FullName -Raw -Encoding utf8
            if($text -cnotmatch '(?ms)^\s*Shader\s+"((?:tom|xukmi)/[^"]+)".*?\bProperties\b\s*\{(.*?)\}\s*SubShader') {continue}
            $name=$Matches[1]
            $fields=[hashtable]::new([StringComparer]::Ordinal)
            # These shader families declare each property on one line. Strip
            # editor-only drawers, not the display name, range or default.
            foreach($line in ($Matches[2] -split '\r?\n')) {
                $prop=($line -replace '^\s*(?:\[[^\]]+\]\s*)+','' -replace '//.*$','').Trim()
                if($prop -cmatch '^(_\w+)\s*\(.+\)\s*=') { $fields.Add($Matches[1],$prop) }
            }
            $index.Add($name,$fields)
        }
    }
    $index
}

$src=Read-Props @($BSDFShaders,$XShaders,
    "$Infrastructure\authoring\Assets\Mods\TomLightingProbes\Shaders",
    "$Infrastructure\resources\lighting-probes\Assets\PlanarS5",
    "$Infrastructure\resources\lighting-probes\Assets\TomSSRControls")
$dst=Read-Props @("$mods\TomBSDF\Shaders","$mods\TomX\Shaders","$mods\TomLightingProbes\Shaders","$PSScriptRoot\Legacy")
$summary=[ordered]@{}
$count=0
foreach($mod in 'TomBSDF','TomX','TomLightingProbes') {
    [xml]$manifest=Get-Content -LiteralPath "$mods\$mod\manifest.xml" -Raw -Encoding utf8
    foreach($shader in $manifest.SelectNodes('//Shader')) {
        $name=$shader.GetAttribute('Name')
        if(!$src.Contains($name) -or !$dst.Contains($name)){throw "Missing shader $name"}
        $props=@($shader.SelectNodes('*') | ForEach-Object {'_'+$_.GetAttribute('Name')})
        $lines=foreach($key in $props) {
            if(!$src[$name].Contains($key) -or $src[$name][$key] -cne $dst[$name][$key]) {
                throw "$name $key : KKS=$($src[$name][$key]) / KK=$($dst[$name][$key])"
            }
            $src[$name][$key]
        }
        $bytes=[Text.Encoding]::UTF8.GetBytes($lines -join [char]10)
        $summary[$name]=[ordered]@{matched=$props.Count;sha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
            privateKKS=@($src[$name].Keys|Where-Object {$_ -cnotin $props}|Sort-Object)
            privateKK=@($dst[$name].Keys|Where-Object {$_ -cnotin $props}|Sort-Object)}
        $count+=$props.Count
    }
}
if($summary.Count -ne 29 -or $count -ne 2764){throw 'Unexpected ME public surface. Check reference snapshot.'}
if($Report) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Report)))
    [ordered]@{scope='ShaderLab ME property declarations, excluding editor drawers, in manifest order'
        matched=$count;shaders=$summary}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath $Report -Encoding utf8
}
"Matched $count public ShaderLab definitions in $($summary.Count) shaders."
