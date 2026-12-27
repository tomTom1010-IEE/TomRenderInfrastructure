#Requires -Version 7.2
# Read CIL metadata only. No user scenes, no loaded game assemblies and no installed file changes.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$KK,
    [Parameter(Mandatory=$true)][string]$KKS,
    [Parameter(Mandatory=$true)][string]$Cecil,
    [string]$Report
)
$ErrorActionPreference='Stop'
Add-Type -Path $Cecil
function ModuleAt([string]$path) {
    [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $path).Path)
}
function Schema($members) {
    $fields=[ordered]@{}
    foreach($member in $members) {
        $key=$member.CustomAttributes|Where-Object {$_.AttributeType.Name -eq 'KeyAttribute'}
        if(!$key){continue}
        $type=if($member -is [Mono.Cecil.FieldDefinition]) {$member.FieldType} else {$member.PropertyType}
        $fields[$key.ConstructorArguments[0].Value]=$type.FullName
    }
    $fields
}
function Exact($type,$name,$argsText,$return) {
    $sig=@($type.Methods|Where-Object {$_.Name -ceq $name -and
        (($_.Parameters|ForEach-Object {$_.ParameterType.FullName}) -join ',') -ceq $argsText -and
        $_.ReturnType.FullName -ceq $return})
    if($sig.Count -ne 1){throw ("Host method missing: "+$type.FullName+'::'+$name)}
    $sig[0].FullName
}
function Describe($root,$id) {
    $be="$root\BepInEx\plugins"
    $pre=if($id -eq 'KK'){''}else{'KKS_'}
    $me=ModuleAt "$be\${id}_Plugins\${id}_MaterialEditor.dll"
    $sid=ModuleAt "$be\${id}_BepisPlugins\${pre}Sideloader.dll"
    $entry=ModuleAt "$root\CharaStudio_Data\Managed\Assembly-CSharp.dll"
    $editor=$me.GetType("KK_Plugins.MaterialEditor.SceneController")
    $rows=[ordered]@{}
    foreach($nested in ($editor.NestedTypes|Sort-Object Name)) {
        $fields=Schema $nested.Fields
        if($fields.Count){$rows[$nested.Name]=$fields}
    }
    $saved=@(($editor.Methods|Where-Object Name -eq OnSceneSave).Body.Instructions|
        Where-Object {$_.OpCode.Name -eq 'ldstr'}|ForEach-Object Operand|Sort-Object -Unique)
    $uar=$sid.GetType('Sideloader.AutoResolver.UniversalAutoResolver')
    $resolver=($uar.Methods|Where-Object Name -eq 'ResolveStudioObjects').Body.Instructions
    $studio=Schema $sid.GetType("Sideloader.AutoResolver.StudioResolveInfo").Properties
    $scene=$entry.GetType('Studio.SceneInfo')
    $ctor=($scene.Methods|Where-Object Name -eq '.ctor').Body.Instructions
    $version=($ctor[1..4]|ForEach-Object {$_.OpCode.Name -replace '^ldc\.i4\.',''}) -join '.'
    $native=$entry.GetType('Studio.OIItemInfo')
    $savedItem=@(($native.Methods|Where-Object Name -eq 'Save').Body.Instructions|
        Where-Object {$_.OpCode.Name -eq 'ldfld'}|ForEach-Object {$_.Operand.Name})
    $pattern=$entry.GetType('Studio.PatternInfo').Methods
    $panel=[ordered]@{}
    foreach($op in 'Load','Save') {
        $instructions=($pattern|Where-Object Name -eq $op).Body.Instructions
        if(!($instructions|Where-Object {$_.Operand -match '::_filePath$'})) {
            throw "$id does not persist the filePath used by the plane identifier."
        }
        $bytes=[Text.Encoding]::UTF8.GetBytes(($instructions|ForEach-Object ToString) -join [char]10)
        $panel[$op]=[ordered]@{instructions=$instructions.Count;cilTextSHA256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()}
    }
    if('panel' -notin $savedItem -or 'itemInfo' -notin $resolver.Operand -or $rows.Count -lt 9 -or $saved.Count -lt 10 -or $studio.Count -lt 11){
        throw "$id scene metadata missing"
    }
    [ordered]@{studioVersion=$version;nativeItemFields=$savedItem;ME=$me.Assembly.Name.Version.ToString()
        MEBlocks=$saved;MEKeys=$rows;SideloaderItemInfo=$studio;panelFilePath=$true;panelSerialization=$panel}
}
$left=Describe $KK 'KK'
$right=Describe $KKS 'KKS'
foreach($section in 'MEBlocks','MEKeys','SideloaderItemInfo','panelFilePath','panelSerialization') {
    if(($left[$section]|ConvertTo-Json -Depth 8 -Compress) -cne ($right[$section]|ConvertTo-Json -Depth 8 -Compress)){
        throw "Contract differs for $section; inspect versions before using scene data."
    }
}
$me=ModuleAt "$KK\BepInEx\plugins\KK_Plugins\KK_MaterialEditor.dll"
$capture=ModuleAt "$KK\BepInEx\plugins\KK_BepisPlugins\Screencap.dll"
$game=ModuleAt "$KK\CharaStudio_Data\Managed\Assembly-CSharp.dll"
$api=$me.GetType('MaterialEditorAPI.MaterialAPI')
$add=$game.GetType('Studio.AddObjectCommand').NestedTypes|Where-Object Name -eq 'AddItemCommand'
if('dicKey' -notin $add.Fields.Name){throw 'dicKey missing'}
$hooks=@(
    Exact $api 'SetFloat' 'UnityEngine.GameObject,System.String,System.String,System.Single' 'System.Boolean'
    Exact $api 'SetKeyword' 'UnityEngine.GameObject,System.String,System.String,System.Boolean' 'System.Boolean'
    Exact $me.GetType('KK_Plugins.MaterialEditor.SceneController') 'SetMaterialFloatProperty' 'System.Int32,UnityEngine.Material,System.String,System.Single,System.Boolean' 'System.Void'
    Exact $game.GetType('Studio.AddObjectItem') 'Load' 'Studio.OIItemInfo,Studio.ObjectCtrlInfo,Studio.TreeNodeObject,System.Boolean,System.Int32' 'Studio.OCIItem'
    Exact $game.GetType('Studio.OCIItem') 'set_visible' 'System.Boolean' 'System.Void'
    Exact $add 'Do' '' 'System.Void'
    Exact $capture.GetType('alphaShot.AlphaShot2') 'PerformRgCapture' 'System.Int32,System.Int32,UnityEngine.Color' 'UnityEngine.RenderTexture'
)
foreach ($event in 'OnPreCapture','OnPostCapture') {
    if (!($capture.GetType('Screencap.ScreenshotManager').Events|Where-Object {$_.Name -eq $event -and $_.EventType.FullName -eq 'System.Action'})){
        throw "$event missing"
    }
}
$audit=[ordered]@{KK=$left;KKS=$right;hooks=$hooks;checks='CIL metadata only, not binary scene conversion'}
if($Report) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Report)))
    $audit|ConvertTo-Json -Depth 9|Set-Content -LiteralPath $Report -Encoding utf8
}
"KK $($left.studioVersion) vs KKS $($right.studioVersion): ME blocks $($left.MEBlocks.Count), rows $($left.MEKeys.Count), Sideloader keys $($left.SideloaderItemInfo.Count); $($hooks.Count) hook signatures and 2 events."
"Native field differences: "+((Compare-Object $left.nativeItemFields $right.nativeItemFields).InputObject -join ',')
