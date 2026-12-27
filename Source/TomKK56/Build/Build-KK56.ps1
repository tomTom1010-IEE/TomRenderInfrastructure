#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Work,
    [Parameter(Mandatory=$true)][string]$UnityPy,
    [Parameter(Mandatory=$true)][string]$Unity,
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [string]$Python='python',
    [string]$Output,
    [long]$CpuMask=65535,
    [ValidateRange(1,16)][int]$Workers=12,
    [ValidateSet('All','Helpers','Runtime','Prewarm','Content','Verify')][string]$Step='All'
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$Base=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$Work=[IO.Path]::GetFullPath($Work).TrimEnd('\')
$Dev=[IO.Path]::GetFullPath("$Base\..\..").TrimEnd('\')
$GameRoot=(Resolve-Path -LiteralPath $GameRoot).Path.TrimEnd('\')
$Unity=(Resolve-Path -LiteralPath $Unity).Path
$UnityPy=(Resolve-Path -LiteralPath $UnityPy).Path
if (!$Output) {$Output="$Base\Artifacts\KK56-beta1"}
$Output=[IO.Path]::GetFullPath($Output)
if ($Work -eq $Dev -or $Work.StartsWith("$Dev\",[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Put the isolated work tree outside your development project.'
}
foreach($dir in @($Output,$Work)) {
    if($dir -eq $GameRoot -or $dir.StartsWith("$GameRoot\",[StringComparison]::OrdinalIgnoreCase) -or
       $dir -match '\\(UserData|BepInEx|CharaStudio_Data|Koikatu_Data|mods|Assets)($|\\)'){
        throw "Unsafe destination: $dir"
    }
}
if(!(Test-Path -LiteralPath "$UnityPy\UnityPy\__init__.py")) {throw 'Pass a local directory containing UnityPy.'}
$HelperProject="$Work\KK56-Helpers"
$Project="$Work\TomKK56-Port"
$Tests="$Work\KK56-Evaluation"
$Helper="$HelperProject\Out\tom-kk56-helpers.unity3d"
$Runtime="$Project\Runtime56"
$Content="$Project\Out\Content"
$RunId=Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$Evidence="$Work\Results\$RunId"
[void][IO.Directory]::CreateDirectory($Evidence)

function CheckPython([string]$Name,[string[]]$Arguments) {
    & $Python -B "$PSScriptRoot\$Name.py" @Arguments
    if ($LASTEXITCODE -ne 0) {throw "Failed: $Name"}
}
function Batch([string]$Folder,[string]$Method,[string]$Log,[hashtable]$EnvVars=@{}) {
    $argsList=@('-batchmode','-force-d3d11','-projectPath',('"'+$Folder+'"'),
        '-executeMethod',$Method,'-logFile',('"'+$Log+'"'))
    if (!$EnvVars.Count) {$argsList+='-quit'}
    $parent=[Diagnostics.Process]::GetCurrentProcess()
    $old=$parent.ProcessorAffinity
    $restore=@{}
    try {
        foreach ($key in $EnvVars.Keys) {
            $restore[$key]=[Environment]::GetEnvironmentVariable($key)
            [Environment]::SetEnvironmentVariable($key,$EnvVars[$key])
        }
        if ($CpuMask -gt 0) {$parent.ProcessorAffinity=[intptr]$CpuMask}
        $p=Start-Process -FilePath $Unity -ArgumentList $argsList -WorkingDirectory $Folder -PassThru -WindowStyle Hidden
        if($CpuMask -gt 0 -and !$p.HasExited) {$p.ProcessorAffinity=[intptr]$CpuMask}
    } finally {
        $parent.ProcessorAffinity=$old
        foreach ($key in $restore.Keys) {[Environment]::SetEnvironmentVariable($key,$restore[$key])}
    }
    Write-Host "$Method PID $($p.Id) -> $Log"
    $p.WaitForExit()
    $errorInLog=Select-String -LiteralPath $Log -Pattern 'Shader error in|Shader compiler: (internal error|exception while compiling)|error CS\d+|^Aborting batchmode|^Error building|^The file .+ is corrupted!' -Quiet
    if ($p.ExitCode -ne 0 -or $errorInLog -or !(Select-String -LiteralPath $Log -Pattern '\[KK56 (helper|content|QA)\] (editor end: )?PASS' -Quiet)) {
        throw "Inspect $Log then retry with the same -Work to retain the shader cache."
    }
}
CheckPython 'identity' @()
if ($Step -in 'All','Helpers') {
    & "$PSScriptRoot\Stage-Isolated.ps1" -Mode Helpers -Project $HelperProject
    Batch $HelperProject 'KKHelperBuild.Run' "$Evidence\helper.log"
}
if ($Step -in 'All','Runtime') {
    & "$PSScriptRoot\Build-Runtime.ps1" -Out $Runtime -Helpers $Helper -GameRoot $GameRoot
}
if ($Step -in 'All','Prewarm') {
    & "$PSScriptRoot\Prewarm-KK56.ps1" -Work $Work -Unity $Unity -Python $Python -CpuMask $CpuMask -Workers $Workers
}
if ($Step -in 'All','Content') {
    & "$PSScriptRoot\Stage-Isolated.ps1" -Mode Content -Project $Project -Runtime $Runtime
    Batch $Project 'KKContentBuild.Run' "$Evidence\content.log"
}
if ($Step -in 'All','Verify') {
    & "$PSScriptRoot\Check-Player.ps1" -Project $Project -GameRoot $GameRoot -Report "$Evidence\player.json" -Cecil (Join-Path (Split-Path $Unity) 'Data\Managed\Mono.Cecil.dll')
    CheckPython 'audit' @($Content,'--library',$UnityPy,'--report',"$Evidence\compiled.json")
    & "$PSScriptRoot\Stage-Isolated.ps1" -Mode Tests -Project $Tests -Runtime $Runtime
    Batch $Tests 'RunReflectionChecks.Run' "$Evidence\play.log" @{
        TOM56_MODE='all'
        TOM56_RESULTS="$Evidence\Frames"
        TOM56_BUNDLES=$Content
    }
    CheckPython 'proof' @("$Evidence\play.log","$Evidence\Frames",$Runtime,"$Evidence\compiled.json","$Evidence\proof.json")
    CheckPython 'pack' @($Content,$Runtime,"$Evidence\compiled.json","$Evidence\proof.json",$Output)
}
Write-Host "Local only. Evidence: $Evidence"
