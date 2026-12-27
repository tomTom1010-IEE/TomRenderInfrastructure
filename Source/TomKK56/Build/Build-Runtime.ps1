[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string] $GameRoot,
    [Parameter(Mandatory=$true)][string] $Out,
    [string] $Helpers,
    [switch] $CheckOnly
)
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Runtime'))
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$Out = [IO.Path]::GetFullPath($Out)
if ($Out.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase) -or $Out -eq $game) {
    throw 'Choose a staging directory outside the installed game.'
}
[void][IO.Directory]::CreateDirectory($Out)
$sdk = dotnet --version
$csc = Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
$managed = Join-Path $game 'CharaStudio_Data\Managed'
$be = Join-Path $game 'BepInEx'
$base = @('mscorlib','System','System.Core','System.Xml','UnityEngine') | ForEach-Object { "$managed\$_.dll" }
$plugin = @("$be\core\BepInEx.dll","$be\core\0Harmony.dll")
$studio = $plugin + @("$managed\Assembly-CSharp.dll","$managed\Assembly-CSharp-firstpass.dll")
$api = @("$be\plugins\KKAPI.dll","$be\plugins\KK_Plugins\KK_MaterialEditor.dll",
    "$be\plugins\KK_BepisPlugins\ExtensibleSaveFormat.dll")
$resource = @()
if (!$CheckOnly) {
    if (!$Helpers -or !(Test-Path -LiteralPath $Helpers -PathType Leaf)) {
        throw 'A 5.6 helper bundle is required. For a compile test only, use -CheckOnly.'
    }
    $resource = @("/resource:$((Resolve-Path -LiteralPath $Helpers).Path),Tom.KK56.Helpers")
}
function Build([string] $project, [string[]] $refs = @(), [string[]] $options = @()) {
    $name = Split-Path -Leaf $project
    $files = Get-ChildItem -LiteralPath (Join-Path $src $project) -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName
    $r = @($base + $refs | ForEach-Object { "/r:$_" })
    $options += @('/nostdlib+', '/langversion:7.3', '/noconfig', '/nologo', '/target:library', '/unsafe+',
        '/optimize+', '/deterministic+', "/out:$Out\$name.dll")
    dotnet $csc $options $r $files
    if ($LASTEXITCODE -ne 0) { throw "Compiler failed: $name" }
    Write-Host ("{0}  {1}" -f (Get-FileHash -LiteralPath "$Out\$name.dll").Hash.ToLowerInvariant(), $name)
}
Build 'Core\TomRender.Core' @() $resource
$core = @("$Out\TomRender.Core.dll")
Build 'BSDF\TomBSDF.Runtime' $core
Build 'Probe\TomProbe.Runtime' $core
Build 'Planar\TomPlanarReflections.Runtime' $core
Build 'Probe\KK_TomProbe' ($studio + $core + "$Out\TomProbe.Runtime.dll")
Build 'BSDF\KK_TomBSDF' ($studio + $core + "$Out\TomBSDF.Runtime.dll")
Build 'Planar\KK_TomPlanarReflections' ($studio + $api + $core + "$Out\TomBSDF.Runtime.dll" + "$Out\TomPlanarReflections.Runtime.dll")
foreach ($name in 'TomSkinSDF','TomTessellation','TomHairFeather') {
    Build "TomX\$name" ($core + $plugin) @('/define:TOM_X_BEPINEX')
}
