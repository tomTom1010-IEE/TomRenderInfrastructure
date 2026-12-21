param([string]$GameRoot = $env:KKS_GAME_ROOT, [string]$OutDir)
$ErrorActionPreference='Stop'
if (!$GameRoot) { throw 'Provide -GameRoot or KKS_GAME_ROOT.' }
$repo=Split-Path $PSScriptRoot
$out=if($OutDir){[IO.Path]::GetFullPath($OutDir)}else{Join-Path $repo 'artifacts/reflections/bin'}
[void][IO.Directory]::CreateDirectory($out)
$managed=Join-Path $GameRoot 'CharaStudio_Data/Managed'
$pl=Join-Path $GameRoot 'BepInEx/plugins'
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$coreProject=Join-Path $repo 'src/Core/TomRender.Core/TomRender.Core.csproj'
& dotnet build $coreProject -c Release "-p:GameRoot=$GameRoot" -o $out
if($LASTEXITCODE){throw 'Offline Core compilation failed'}
$refs=@("$managed/UnityEngine.dll","$managed/UnityEngine.CoreModule.dll","$out/TomRender.Core.dll")
$runtime=Join-Path $out 'TomPlanarReflections.Runtime.dll'
$refs+="$managed/UnityEngine.ParticleSystemModule.dll"
$refs+="$managed/UnityEngine.AssetBundleModule.dll"
$window=Join-Path $repo 'artifacts/local/planar-windows/tom-planar-depth-window'
if(!(Test-Path -LiteralPath $window)){throw 'Build the embedded D3D11 shader with Build-PlanarDepthWindow.ps1 first'}
# Keep the same metadata order as the qualified runtime; never include test controllers.
$sources=Get-ChildItem "$repo/src/Planar/TomPlanarReflections.Runtime/*.cs" -File | Sort-Object Name
& $csc /nologo /target:library /optimize+ "/out:$runtime" "/resource:$window,TomPlanar.DepthWindow" @($refs | ForEach-Object {"/r:$([IO.Path]::GetFullPath($_))"}) $sources.FullName
if($LASTEXITCODE){throw 'Runtime compilation failed'}
$refs+=@("$runtime","$managed/UnityEngine.JSONSerializeModule.dll","$managed/Assembly-CSharp.dll","$managed/Assembly-CSharp-firstpass.dll","$pl/TomBSDF/TomBSDF.Runtime.dll","$GameRoot/BepInEx/core/BepInEx.dll")
$refs+=@("$GameRoot/BepInEx/core/0Harmony.dll","$pl/KKSAPI.dll","$pl/KKS_BepisPlugins/KKS_ExtensibleSaveFormat.dll","$pl/KKS_Plugins/KKS_MaterialEditor.dll")
$entry=Get-ChildItem "$repo/src/Planar/KKS_TomPlanarReflections/*.cs" -File | Sort-Object Name
& $csc /nologo /target:library /optimize+ /r:System.Runtime.Serialization.dll "/out:$out\KKS_TomPlanarReflections.dll" @($refs | ForEach-Object {"/r:$([IO.Path]::GetFullPath($_))"}) $entry.FullName
if($LASTEXITCODE){throw 'Entry compilation failed'}
@($refs; "$pl/TomBSDF/KKS_TomBSDF.dll"; "$managed/System.Runtime.Serialization.dll"; $window; "$out/KKS_TomPlanarReflections.dll") | ForEach-Object {Get-FileHash -LiteralPath $_ -Algorithm SHA256} | Select-Object Path,Hash | ConvertTo-Json | Set-Content -Encoding UTF8 "$out/Dependencies.json"
