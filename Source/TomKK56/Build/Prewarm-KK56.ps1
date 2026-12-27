#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [Parameter(Mandatory=$true)][string]$Unity,
    [string]$Python='python',
    [ValidateRange(1,16)][int]$Workers=12,
    [long]$CpuMask=65535,
    [switch]$CheckReuse
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$base=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$project=[IO.Path]::GetFullPath("$base\..\..")
$Work=[IO.Path]::GetFullPath($Work).TrimEnd('\')
if($Work -eq $project -or $Work.StartsWith("$project\",[StringComparison]::OrdinalIgnoreCase) -or
    $Work -match '\\(UserData|BepInEx|Koikatu_Data|CharaStudio_Data|mods|Assets)($|\\)') { throw 'Use an isolated build directory.' }
$unity=(Resolve-Path -LiteralPath $Unity).Path
$dest="$Work\TomKK56-Port"
$settings="$Work\KK56-Helpers\ProjectSettings"
if(Test-Path "$dest\ProjectSettings\GraphicsSettings.asset") {$settings="$dest\ProjectSettings"}
if(!(Test-Path -LiteralPath "$settings\GraphicsSettings.asset")) {throw 'Run the Helpers step before warming.'}
if(Test-Path "$dest\Temp\UnityLockfile") {throw 'The content project is open.'}
$plan=@(& $Python -B "$PSScriptRoot\variants.py")
if($LASTEXITCODE -or $plan.Count -ne 2476 -or ($plan|Sort-Object -Unique).Count -ne $plan.Count){throw 'Review warm plan against the full variant matrix.'}
if($CheckReuse) {
    $Workers=1
    $plan=@("tom/BSDF`tForwardBase`tDIRECTIONAL FOG_EXP2 TOM_BSDF_PLANAR_REFLECTION _TOM_ENV_CONTROLS",
        "tom/BSDFAlphaBackFront`tForwardBase`tDIRECTIONAL FOG_EXP2 TOM_BSDF_AREA_REALTIME UNITY_SPECCUBE_BLENDING _TOM_ENV_CONTROLS",
        "tom/BSDFAlphaBackFront`tForwardAdd`tFOG_EXP2 SPOT")
}
$prefix="$Work\KK56-Warm"
$evidence=Join-Path $Work ("Results\"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+"-warm")
[void][IO.Directory]::CreateDirectory($evidence)
$plan | Set-Content -Encoding utf8 -LiteralPath "$evidence\plan.tsv"
function Add-Bins([string]$src,[string]$dst) {
    if(!(Test-Path -LiteralPath "$src\Library\ShaderCache")){return}
    # Copy engine-produced files under their own keys only. Never replace,
    # relabel or discard a cache entry. No hard links between editors.
    & robocopy "$src\Library\ShaderCache" "$dst\Library\ShaderCache" '*.bin' /S /XC /XN /XO /XJ /R:1 /W:1 /NJH /NJS /NFL /NDL /NP | Out-Null
    if ($LASTEXITCODE -ge 8) {throw "Cannot copy $src shader cache to $dst"}
}
function Put([string]$src,[string]$dst) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dst))
    if(!(Test-Path -LiteralPath $dst) -or (Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath $dst).Hash) {
        [IO.File]::Copy($src,$dst,$true)
    }
}
$shaders="$project\Assets\Mods\TomBSDF\Shaders"
$files=Get-ChildItem -LiteralPath $shaders -File -Recurse|Where-Object Extension -In '.shader','.cginc'
$jobs=@()
for($i=0;$i -lt $Workers;$i++) {
    $id=$i.ToString('00')
    $folder="$prefix\$id"
    if((Test-Path "$folder\Temp\UnityLockfile") -or ((Test-Path $folder) -and !(Test-Path "$folder\Warm.tsv"))) {
        throw "Warm project already open or not owned: $folder"
    }
    [void][IO.Directory]::CreateDirectory($folder)
    $rows=@(for($first=0;$first -lt $plan.Count;$first+=$Workers) {
        $index=$first+(($i+[int]($first/$Workers))%$Workers)
        if ($index -lt $plan.Count) {$plan[$index]}
    })
    $rows|Set-Content -LiteralPath "$folder\Warm.tsv" -Encoding utf8
    Copy-Item -LiteralPath "$folder\Warm.tsv" -Destination "$evidence\$id.tsv"
    foreach($file in $files) {
        Put $file.FullName ("$folder\Assets\Mods\TomBSDF\Shaders\"+[IO.Path]::GetRelativePath($shaders,$file.FullName))
    }
    foreach($setting in 'ProjectVersion.txt','GraphicsSettings.asset','QualitySettings.asset','ProjectSettings.asset') {
        Put "$settings\$setting" "$folder\ProjectSettings\$setting"
    }
    Put "$PSScriptRoot\Isolated\KKVariantWarm.cs" "$folder\Assets\Editor\KKVariantWarm.cs"
    Put "$PSScriptRoot\Editor\KKBuildSettings.cs" "$folder\Assets\Editor\KKBuildSettings.cs"
    Add-Bins $dest $folder
    $jobs+=[pscustomobject]@{Folder=$folder;Log="$evidence\$id.log";Rows=$rows.Count;Process=$null}
}
$issued=@(Get-Content -LiteralPath ($jobs|ForEach-Object {"$($_.Folder)\Warm.tsv"}))
if($issued.Count -ne $plan.Count -or (Compare-Object $plan $issued -CaseSensitive)) {throw 'Incomplete variant schedule'}
$parent=[Diagnostics.Process]::GetCurrentProcess()
$mask=$parent.ProcessorAffinity
$invalid=@()
Write-Host "Warm: $($plan.Count) requests on $Workers separate editors; logs: $evidence"
try {
    if($CpuMask -gt 0){$parent.ProcessorAffinity=[intptr]$CpuMask}
    foreach($job in $jobs) {
        $argsList=@('-batchmode','-force-d3d11','-projectPath',('"'+$job.Folder+'"'),
            '-executeMethod','KKVariantWarm.Run','-logFile',('"'+$job.Log+'"'),'-quit')
        $job.Process=Start-Process -FilePath $unity -WorkingDirectory $job.Folder -ArgumentList $argsList -WindowStyle Hidden -PassThru
        if($CpuMask -gt 0 -and !$job.Process.HasExited) {$job.Process.ProcessorAffinity=[intptr]$CpuMask}
        Write-Host ("{0}  {1} variants  PID {2}" -f (Split-Path $job.Folder -Leaf),$job.Rows,$job.Process.Id)
    }
} finally {
    $parent.ProcessorAffinity=$mask
    foreach($job in $jobs) {if ($job.Process){$job.Process.WaitForExit()}}
}
if(Test-Path "$dest\Temp\UnityLockfile") {throw 'Content project is open. Close it before transferring the new cache entries.'}
foreach($job in $jobs) {
    if($job.Process.ExitCode -ne 0 -or !(Select-String -LiteralPath $job.Log -Pattern "^\[warm\] PASS $($job.Rows)$" -Quiet) -or
       (Select-String -LiteralPath $job.Log -Pattern 'Shader error in|Shader compiler: (internal error|exception while compiling)|error CS\d+|^Aborting batchmode' -Quiet)) {
        $invalid+=$job.Log
        continue
    }
    Add-Bins $job.Folder $dest
}
if($invalid.Count){throw "Retry the same warm projects. Inspect: $invalid"}
Write-Host "Warm complete: $($plan.Count) requests. Run Content then Verify on the same -Work."
$global:LASTEXITCODE=0
