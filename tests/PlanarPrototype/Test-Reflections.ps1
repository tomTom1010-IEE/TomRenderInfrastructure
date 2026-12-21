param([string]$GameRoot = $env:KKS_GAME_ROOT, [string]$OutDir)
$ErrorActionPreference='Stop'
if (!$GameRoot) { throw 'Provide -GameRoot or KKS_GAME_ROOT.' }
$repo=Split-Path (Split-Path $PSScriptRoot)
$out=if($OutDir){$OutDir}else{Join-Path $repo 'artifacts/reflections/bin'}
[void][Reflection.Assembly]::LoadFrom((Join-Path $out 'TomRender.Core.dll'))
foreach($dll in @('CharaStudio_Data/Managed/UnityEngine.CoreModule.dll','CharaStudio_Data/Managed/UnityEngine.dll')){
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $dll))
}
$a=[Reflection.Assembly]::LoadFrom((Join-Path $out 'TomPlanarReflections.Runtime.dll'))
$t=$a.GetType('TomRenderInfrastructure.Planar.TomPlanarReflectionControl',$true)
if($t.AssemblyQualifiedName -ne 'TomRenderInfrastructure.Planar.TomPlanarReflectionControl, TomPlanarReflections.Runtime, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null'){throw 'Control AQN drift'}
$random=[Random]::new(250)
$match=$t.GetMethod('MaterialNameMatches',[Reflection.BindingFlags]'Static,NonPublic')
foreach($case in @(
    @('RG_Road','RG_Road',$true),@('RG_Road (Instance)','RG_Road',$true),
    @('RG_Road (Instance) (Instance)','RG_Road',$true),@('RG_Road (Instance) (Instance)','RG_Road (Instance)',$true),
    @('rg_Road (Instance)','RG_Road',$false),@('RG_Road2 (Instance)','RG_Road',$false),
    @('RG_Road (Instance) wet (Instance)','RG_Road',$false),@('RG_Road (Instances)','RG_Road',$false))) {
    if($match.Invoke($null,[object[]]@($case[0],$case[1])) -ne $case[2]){throw "Selector regression: $case"}
}
for($i=0;$i -lt 1000;++$i){
    $n=[UnityEngine.Vector3]::new($random.NextDouble()-.5,$random.NextDouble()-.5,$random.NextDouble()-.5).normalized
    $p=[UnityEngine.Vector3]::new($random.NextDouble()*20-10,$random.NextDouble()*20-10,$random.NextDouble()*20-10)
    $d=[float]($random.NextDouble()*4-2)
    $s=[UnityEngine.Vector3]::Dot($n,$p)+$d
    $m=$t::Reflection([UnityEngine.Vector4]::new($n.x,$n.y,$n.z,$d));$q=$m.MultiplyPoint($p)
    if([Math]::Abs([UnityEngine.Vector3]::Dot($q,$n)+$d+$s) -gt .00002 -or ($m.MultiplyPoint($q)-$p).magnitude -gt .00003){throw "Reflection mismatch $i"}
}
foreach($dims in @(@(7680,4320),@(1920,1080),@(14000,1000),@(480,5120),@(1,1))){
    foreach($shot in @($false,$true)){
        $x=0;$y=0;$t::Size($dims[0],$dims[1],$shot,.5,[ref]$x,[ref]$y)
        $cap=if($shot){8294400}else{2073600}
        $long=if($shot){4096}else{2048}
        if($x*$y -gt $cap -or [Math]::Max($x,$y) -gt $long -or [Math]::Min($x,$y) -lt 1){throw 'Size cap mismatch'}
    }
}
foreach($pin in (Get-Content "$out/Dependencies.json" -Raw|ConvertFrom-Json)){
    if((Get-FileHash -LiteralPath $pin.Path).Hash -ne $pin.Hash){throw "Dependency drift: $($pin.Path)"}
}
$budget=$t.GetMethod('BudgetBytes',[Reflection.BindingFlags]'Static,NonPublic')
$maxLive=$budget.Invoke($null,[object[]]@(1920,1080,$true))
$maxShot=$budget.Invoke($null,[object[]]@(3840,2160,$true))
if($maxLive -gt 128MB -or $maxShot -gt 384MB -or $maxLive -lt 70MB -or $maxShot -lt 280MB){throw 'Admission accounting regression'}
"PASS: AQN, 8 exact material names, 1000 planes, 10 size caps; maximum live/shot private target bytes: $maxLive / $maxShot; dependency pins unchanged."
