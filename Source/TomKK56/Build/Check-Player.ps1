#Requires -Version 7.2
# Check the actual target DLL contracts without loading any game or BepInEx code.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Project,
    [Parameter(Mandatory=$true)][string]$Report,
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [Parameter(Mandatory=$true)][string]$Cecil
)
$ErrorActionPreference='Stop'
Add-Type -Path $Cecil
function ModuleAt([string]$path) {
    [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $path).Path)
}
function SavedMembers($assembly,$name) {
    $type=$assembly.GetType($name)
    if(!$type){throw "Missing $name in $($assembly.Name)"}
    foreach($field in $type.Fields) {
        if($field.IsStatic -or $field.IsNotSerialized -or $field.IsInitOnly){continue}
        if($field.IsPublic -or ($field.CustomAttributes|Where-Object {$_.AttributeType.Name -eq 'SerializeField'})) {
            $field.Name+':'+$field.FieldType.FullName
        }
    }
}
$game="$GameRoot\CharaStudio_Data\Managed"
$be="$GameRoot\BepInEx"
$runtime="$Project\Runtime56"
$paths=@('mscorlib','System','System.Core','Assembly-CSharp','UnityEngine')|ForEach-Object {"$game\$_.dll"}
$paths+=@("$be\core\BepInEx.dll","$be\core\0Harmony.dll","$be\plugins\KKAPI.dll","$be\plugins\KK_Plugins\KK_MaterialEditor.dll",
    "$be\plugins\KK_BepisPlugins\ExtensibleSaveFormat.dll")
$libs=@{}
$versions=[ordered]@{}
foreach($file in $paths) {
    $lib=ModuleAt $file
    $name=$lib.Assembly.Name.Name
    $libs[$name]=$lib
    $versions[$name]=$lib.Assembly.Name.Version.ToString()
}
$compiled=ModuleAt "$Project\Library\ScriptAssemblies\Assembly-CSharp.dll"
$studio=[ordered]@{}
foreach($name in 'Studio.ItemComponent','Studio.ItemComponent/Info') {
    $actual=@(SavedMembers $compiled $name)
    $expected=@(SavedMembers $libs['Assembly-CSharp'] $name)
    if(!$expected.Length -or ($actual -join ';') -cne ($expected -join ';')){throw "Studio prefab schema drift: $name"}
    $studio[$name]=$expected
}
$modules='TomRender.Core','TomBSDF.Runtime','TomProbe.Runtime','TomPlanarReflections.Runtime',
    'KK_TomBSDF','KK_TomProbe','KK_TomPlanarReflections','TomSkinSDF','TomTessellation','TomHairFeather'
$modules|ForEach-Object {
    $libs[$_]=ModuleAt "$runtime\$_.dll"
    if($libs[$_].Assembly.Name.Name -cne $_){throw "Assembly identity mismatch: $_"}
}
if('Tom.KK56.Helpers' -notin $libs['TomRender.Core'].Resources.Name) {throw "CheckOnly DLL cannot be shipped"}
$entry=[ordered]@{}
$refs=[ordered]@{}
foreach($m in $modules) {
    $refs[$m]=@()
    $lib=$libs[$m]
    foreach($ref in $lib.AssemblyReferences) {
        $target=$libs[$ref.Name]
        if(!$target -or $ref.FullName -cne $target.Assembly.Name.FullName) {
            throw "Invalid KK reference in $m : $($ref.FullName)"
        }
        $refs[$m]+=$ref.Name
    }
    foreach($type in $lib.Types) {
        $attr=$type.CustomAttributes|Where-Object {$_.AttributeType.FullName -eq 'BepInEx.BepInPlugin'}
        if(!$attr){continue}
        $guid=$attr.ConstructorArguments[0].Value
        if($entry.Contains($guid)){throw "Duplicate plugin $guid"}
        $hostExe=@($type.CustomAttributes|Where-Object {$_.AttributeType.Name -eq 'BepInProcess'}|
            ForEach-Object { $_.ConstructorArguments[0].Value -replace '\.exe$','' })
        if($hostExe.Count -and 'CharaStudio' -notin $hostExe) {throw "Wrong Studio target $guid"}
        $entry[$guid]=[ordered]@{module=$m;version=$attr.ConstructorArguments[2].Value;process=$hostExe}
    }
}
if($entry.Count -ne 6){throw "Unexpected number of KK plugins"}
# KK's global Debug drops calls at compile time. Check the shipped IL, not just the source.
$sky=$libs['KK_TomPlanarReflections'].GetType('TomRenderInfrastructure.Planar.KK.StudioSky')
$skyLogs=[ordered]@{}
foreach($row in @(@('Tick','Log','Explicit sky ready'),@('Warn','LogWarning','Saved sky skipped'))) {
    $body=($sky.Methods|Where-Object Name -eq $row[0]).Body.Instructions
    $target="System.Void UnityEngine.Debug::$($row[1])(System.Object)"
    $calls=@($body|Where-Object { $_.OpCode.Name -eq 'call' -and $_.Operand.FullName -ceq $target })
    $tags=@($body|Where-Object { $_.OpCode.Name -eq 'ldstr' -and $_.Operand.Contains($row[2]) })
    if($calls.Count -ne 1 -or $tags.Count -ne 1){throw "Missing KK sky diagnostic: $($row[2])"}
    $skyLogs[$row[2]]=$target
}
$check=[ordered]@{target=$versions;studio=$studio;plugins=$entry;references=$refs;skyLogs=$skyLogs}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Report)))
$check|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $Report -Encoding utf8
"KK assembly references and Studio prefab schema OK: $($modules.Count) libraries; $($entry.Count) plugin entries."
foreach($module in @($libs.Values)+@($compiled)){
    if($module -is [IDisposable]){$module.Dispose()}
}
