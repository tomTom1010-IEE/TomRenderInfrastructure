#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [Parameter(Mandatory=$true)][string]$Mono,
    [Parameter(Mandatory=$true)][string]$KK,
    [Parameter(Mandatory=$true)][string]$KKS
)
$ErrorActionPreference='Stop'
$Work=[IO.Path]::GetFullPath($Work)
if($Work -match '(?i)[\\/](UserData|Assets|BepInEx|mods)([\\/]|$)'){throw "Supply an isolated work directory"}
foreach($root in $KK,$KKS){
    $base=(Resolve-Path -LiteralPath $root).Path.TrimEnd('\')
    if($Work -eq $base -or $Work.StartsWith("$base\",[StringComparison]::OrdinalIgnoreCase)){
        throw "Do not place test outputs inside a game installation"
    }
}
$stage=Join-Path $Work ("Interop\"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe="$stage\SceneRecords.exe"
[void][IO.Directory]::CreateDirectory($stage)
$csc=Join-Path (Split-Path (Get-Command dotnet).Source) "sdk\$(dotnet --version)\Roslyn\bincore\csc.dll"
dotnet $csc /nostdlib+ /noconfig /nologo /optimize+ /target:exe "/out:$exe" "/r:$fx\mscorlib.dll" "/r:$fx\System.dll" "/r:$fx\System.Core.dll" "/r:$fx\System.Xml.dll" "$PSScriptRoot\..\Tests\Interop\SceneRecords.cs"
if($LASTEXITCODE -ne 0){throw "Fixture compiler failed"}
& python -B "$PSScriptRoot/identity.py"
if($LASTEXITCODE -ne 0){throw "Manifest no longer matches the KKS material/slot contract"}
$xml=[xml]'<fixture/>'
foreach ($module in 'TomLightingProbes','TomBSDF','TomX') {
    $root=[IO.Path]::GetFullPath("$PSScriptRoot/../../../Assets/Mods/$module")
    $manifest=[xml](Get-Content -LiteralPath "$root/manifest.xml" -Raw -Encoding UTF8)
    foreach($shader in $manifest.SelectNodes('//Shader')) {
        [void]$xml.DocumentElement.AppendChild($xml.ImportNode($shader,$true))
    }
    foreach($csv in (Get-ChildItem -LiteralPath $root -Recurse -File -Filter 'ItemList_*.csv'|Sort-Object Name)) {
        foreach($row in (Import-Csv -LiteralPath $csv.FullName)) {
            $node=$xml.CreateElement('item')
            $node.SetAttribute('guid',$manifest.manifest.guid)
            $node.SetAttribute('group',$row.'Group Number')
            $node.SetAttribute('category',$row.'Category Number')
            $node.SetAttribute('slot',$row.ID)
            $node.SetAttribute('name',$row.Name)
            [void]$xml.DocumentElement.AppendChild($node)
        }
    }
}
$xml.Save("$stage/schema.xml")
function Run($id,$game,$from,$to){
    $outDir="$stage\$to"
    [void][IO.Directory]::CreateDirectory($outDir)
    $lines=& $Mono $exe $id $game $from $outDir "$stage/schema.xml"
    if($LASTEXITCODE -ne 0){throw "Failed at $to"}
    $lines|Set-Content -LiteralPath "$stage\$to.txt" -Encoding utf8
    $lines|Select-Object -Last 1
}
Run KKS $KKS '-' 'source'
Run KK $KK "$stage\source" 'decoded'
Run KKS $KKS "$stage\decoded" 'return'
"Only synthetic plugin blocks, not native scenes. Evidence: $stage"
