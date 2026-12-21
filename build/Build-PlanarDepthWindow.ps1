param([Parameter(Mandatory)][string]$Editor,[ValidateRange(12,16)][int]$Workers=12)
$ErrorActionPreference='Stop'
$repo=(Get-Item "$PSScriptRoot/..").FullName
$root=Join-Path $repo 'artifacts/local/planar-windows'
$project=Join-Path $root 'private-unity'
$version=(Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion
if($version -notmatch '^2019\.4\.9f1'){throw "Expected Unity 2019.4.9f1, got $version"}
foreach($dir in @("$project/Assets/Editor","$project/ProjectSettings","$project/Packages")){[void][IO.Directory]::CreateDirectory($dir)}
$utf8=[Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText("$project/ProjectSettings/ProjectVersion.txt","m_EditorVersion: 2019.4.9f1`n",$utf8)
[IO.File]::WriteAllText("$project/Packages/manifest.json",'{"dependencies":{"com.unity.modules.assetbundle":"1.0.0"}}',$utf8)
Copy-Item -LiteralPath "$repo/src/Planar/Shaders/PlanarDepthWindow.shader","$repo/src/Planar/Shaders/PlanarDepthWindow.shader.meta" -Destination "$project/Assets"
Copy-Item -LiteralPath "$repo/src/Planar/Authoring/DepthWindowBuild.cs" -Destination "$project/Assets/Editor"
. "$PSScriptRoot/Start-PcoreBuild.ps1"
$policy=Get-PcoreBuildPolicy $Workers
$log=Join-Path $root ("build-"+(Get-Date -Format 'yyyyMMdd-HHmmssfff')+".log")
$p=Start-PcoreBuild -Program $Editor -Policy $policy -Arguments @('-batchmode','-quit','-buildTarget','Win64','-job-worker-count',"$Workers",'-projectPath',$project,'-executeMethod','DepthWindowBuild.Run','-logFile',$log)
$policy | ConvertTo-Json | Set-Content -Encoding utf8 "$log.affinity.json"
$p.WaitForExit()
if($p.ExitCode){throw "Unity failed ($($p.ExitCode)); retain the project/cache. See $log"}
$result=Get-Item "$project/ScratchBundle/tom-planar-depth-window"
Copy-Item -LiteralPath $result.FullName -Destination $root
Get-FileHash "$root/tom-planar-depth-window"
