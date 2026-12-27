[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidateSet('Helpers','Content','Tests')][string]$Mode,
    [Parameter(Mandatory=$true)][string]$Project,
    [string]$Runtime
)
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$dev=[IO.Path]::GetFullPath("$src\..\..")
$dst=[IO.Path]::GetFullPath($Project).TrimEnd('\')
if ($dst -eq $dev -or $dst.StartsWith("$dev\Assets\",[StringComparison]::OrdinalIgnoreCase) -or
    $dst -match '\\(UserData|BepInEx|CharaStudio_Data|Koikatu_Data|mods)($|\\)') {
    throw 'A dedicated scratch Unity project outside Assets and the game is required.'
}
if (Test-Path -LiteralPath "$dst\Temp\UnityLockfile") {
    throw "Close only the scratch editor at $dst first"
}
if ($Mode -ne 'Helpers') {
    $Runtime=(Resolve-Path -LiteralPath $Runtime).Path
}
function Stage([string]$source,[string]$dest) {
    $to=[IO.Path]::GetFullPath([IO.Path]::Combine($dst,$dest))
    if (!$to.StartsWith("$dst\",[StringComparison]::OrdinalIgnoreCase)) {throw $to}
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    if (!(Test-Path -LiteralPath $to) -or
        (Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $to).Hash) {
        [IO.File]::Copy($source,$to,$true)
    }
}
Stage "$dev\ProjectSettings\ProjectVersion.txt" 'ProjectSettings\ProjectVersion.txt'
$mods="$dev\Assets\Mods"
$assets=@('TomBSDF','TomX','TomLightingProbes') | ForEach-Object {
    Get-ChildItem -LiteralPath "$mods\$_" -File -Recurse | Where-Object Extension -In '.shader','.cginc','.compute','.xml','.csv'
}
if ($Mode -eq 'Helpers') {
    $helpers=@('TomBSDFCopyNativeShadow.shader','TomBSDFCopySceneDepth.shader','TomPlanarLayer.cginc','TomPlanarRange.cginc',
        'PlanarPyramid.shader','ProbeBackground.shader','HiddenHairFeather.shader','PlanarDepthWindow.shader','HiddenPackMasks.shader')
    foreach ($h in $helpers) {
        $f=@($assets | Where-Object Name -eq $h)
        if ($f.Count -ne 1) {throw "Expected exactly one helper: $h"}
        Stage $f[0].FullName "Assets\$h"
    }
    Stage "$PSScriptRoot\Editor\KKHelperBuild.cs" 'Assets\Editor\KKHelperBuild.cs'
    return
}
foreach ($dll in 'TomRender.Core','TomBSDF.Runtime','TomProbe.Runtime','TomPlanarReflections.Runtime') {
    Stage "$Runtime\$dll.dll" "Assets\Plugins\$dll.dll"
}
Stage "$dev\Assets\Scripts\ItemComponent.cs" 'Assets\ItemComponent.cs'
Stage "$PSScriptRoot\Isolated\PreviewShaders.cs" 'Assets\PreviewShaders.cs'
Stage "$src\Runtime\TomX\TomSkinSDF\TomXDefaults.cs" 'Assets\TomXDefaults.cs'
if ($Mode -eq 'Tests') {
    Stage "$src\Runtime\TomX\TomSkinSDF\TomSkinMaskCache.cs" 'Assets\TomSkinMaskCache.cs'
    Stage "$src\Runtime\TomX\TomSkinSDF\TomSkinSDFHead.cs" 'Assets\TomSkinSDFHead.cs'
    Stage "$src\Runtime\TomX\TomHairFeather\TomHairFeatherCamera.cs" 'Assets\TomHairFeatherCamera.cs'
    Stage "$src\Runtime\TomX\TomTessellation\TomTessellationBounds.cs" 'Assets\TomTessellationBounds.cs'
    Stage "$src\Runtime\Planar\KK_TomPlanarReflections\ReflectionAppliedValues.cs" 'Assets\ReflectionAppliedValues.cs'
    foreach ($f in (Get-ChildItem -LiteralPath "$src\Tests\Assets" -Recurse -File)) {
        Stage $f.FullName ('Assets\'+[IO.Path]::GetRelativePath("$src\Tests\Assets",$f.FullName))
    }
    return
}
foreach ($f in $assets) {Stage $f.FullName ('Assets\Mods\'+[IO.Path]::GetRelativePath($mods,$f.FullName))}
foreach ($f in (Get-ChildItem -LiteralPath "$PSScriptRoot\Legacy" -File)) {
    Stage $f.FullName "Assets\Mods\TomBSDF\Shaders\$($f.Name)"
}
foreach ($f in (Get-ChildItem -LiteralPath "$src\Inputs\LUT" -Filter '*.bin' -File)) {Stage $f.FullName "Inputs\LUT\$($f.Name)"}
Stage "$src\Inputs\KKS-defaults.json" 'Inputs\KKS-defaults.json'
foreach ($module in 'TomBSDF','TomLightingProbes') {
    $xml=[xml]'<items/>'
    $items=Get-ChildItem -LiteralPath "$mods\$module\List" -Filter 'ItemList_*.csv' -File -Recurse | Sort-Object Name
    foreach ($file in $items) {
        foreach ($row in (Import-Csv -LiteralPath $file.FullName)) {
            $n=$xml.CreateElement('item')
            $n.SetAttribute('bundle',$row.'Bundle Path')
            $n.SetAttribute('asset',$row.'File Name')
            $n.SetAttribute('id',$row.ID)
            [void]$xml.DocumentElement.AppendChild($n)
        }
    }
    $xml.Save("$dst\Inputs\$module-items.xml")
}
Stage "$PSScriptRoot\Editor\KKContentBuild.cs" 'Assets\Editor\KKContentBuild.cs'
Stage "$PSScriptRoot\Editor\KKBuildSettings.cs" 'Assets\Editor\KKBuildSettings.cs'
Stage "$mods\TomBSDF\Editor\TomKK56PhysicalTables.cs" 'Assets\Editor\TomKK56PhysicalTables.cs'
