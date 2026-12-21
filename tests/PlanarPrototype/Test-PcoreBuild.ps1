param([Parameter(Mandatory=$true)][string]$Evidence,[ValidateSet('parent','child','grandchild')][string]$Role='parent',[int]$Count=12)
$ErrorActionPreference='Stop'
$hostMask=[Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity.ToInt64()
$shell=[Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
if($Role -eq 'grandchild'){Write-Output $hostMask;exit 0}
if($Role -eq 'child'){
    $down=& $shell -NoProfile -File $PSCommandPath -Role grandchild -Evidence $Evidence
    if($LASTEXITCODE -ne 0){throw 'Grandchild failed'}
    @{child=$hostMask;grandchild=[long]$down;workers=$Count}|ConvertTo-Json|Set-Content -LiteralPath $Evidence
    exit 0
}
. "$PSScriptRoot/../../build/Start-PcoreBuild.ps1"
foreach($w in 12,16){
    $policy=Get-PcoreBuildPolicy $w
    $path=Join-Path $Evidence "affinity-$w.json"
    $p=Start-PcoreBuild -Program $shell -Policy $policy -Arguments @('-NoProfile','-File',$PSCommandPath,'-Role','child','-Count',"$w",'-Evidence',$path)
    $p.WaitForExit()
    if($p.ExitCode -ne 0){throw 'Private test child failed'}
    $r=Get-Content -Raw -LiteralPath $path|ConvertFrom-Json
    if($policy.mask -ne $r.child -or $policy.mask -ne $r.grandchild -or $hostMask -ne [Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity.ToInt64()){throw 'P-core mask inheritance failed'}
    $policy|ConvertTo-Json -Compress
}
