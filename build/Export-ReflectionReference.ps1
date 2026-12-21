# PowerShell 7. Derive the field list and ranges from the shipped resource overlay.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
[xml]$manifest = Get-Content "$root/resources/lighting-probes/Assets/Mods/TomLightingProbes/manifest.xml" -Raw
[xml]$tips = Get-Content "$root/authoring/Assets/Mods/TomLightingProbes/Tooltips/tom_probe_tooltips.xml" -Raw
$notes = @{
    ProbeCapturePreset = '0 excludes Chara and Action/Chara, including scenery on those layers. 1 includes them and characters. 2 uses custom masks. New placements start at 1 in the integration build; old cards and ME Reset retain the prefab default 0.'
    ProbeBackground = 'Linear RGB clear color when sky is disabled or missing. HDR capture can preserve values above 1.'
    PlanarPlaneEnabled = 'Turn this plane on or off. Only one eligible plane wins per camera.'
    PlanarPlaneWidth = 'Coverage on local X, in meters before carrier scaling.'
    PlanarPlaneLength = 'Coverage on local Z. The local +Y side faces the viewer.'
    PlanarHeightTolerance = 'Maximum receiver distance from the surface in meters. Keep small around adjacent floors.'
    PlanarEdgeFade = 'Fade at the authored extent in meters, not at the screen edge.'
    PlanarPlaneGroup = 'Match the receiver material PlanarReflectionGroup. Group 0 is valid.'
    PlanarPlanePriority = 'Higher priority wins among eligible planes. Unselected receivers use lower tiers.'
    PlanarNear = 'Near limit in meters from reflected eye to hit. Zero disables near rejection.'
    PlanarFar = 'Far limit in meters from reflected eye to hit. Zero is unlimited.'
    PlanarNearFade = 'Near transition width in meters. Rejected coverage falls through to the remaining tiers.'
    PlanarFarFade = 'Far transition width in meters beyond the far limit. Width zero gives a hard boundary.'
    PlanarClipBias = 'Clip plane offset in meters. This is not a distance limit.'
    PlanarCaptureLayersLo = 'Mirror layer bits 0 to 15 as an unsigned integer.'
    PlanarCaptureLayersHi = 'Mirror layer bits 16 to 31 as an unsigned integer.'
    PlanarContentMode = '1 includes supported ordinary transparencies. 0 includes opaque and cutout only.'
    PlanarIncludeRain = 'Enable supported rain and soft particles. Rename the All Rain selector material to restrict it to a scene root.'
    PlanarAdaptive = 'Use measured mirror GPU time to move between live scales 0.5, 0.375 and 0.25. No valid timing uses 0.5.'
    PlanarBudget = 'Live mirror and mip target in milliseconds. Not a hard limit. No content is removed when over budget.'
    PlanarRealtimeScale = 'Fixed live resolution ratio when adaptive scaling is disabled. Captures ignore it.'
    PlanarUpdateInterval = 'Live frames between updates. 1 is smoothest. Higher values can lag moving subjects. Captures always refresh.'
    ScreenReflectionEnabled = 'Enable screen tracing. No settings item means no SSR.'
    ScreenReflectionLiveScale = 'Live trace resolution relative to the camera source. Captures trace at full resolution.'
    ScreenReflectionSteps = 'Live linear trace step count. Supported screenshots and recordings use 128.'
    ScreenReflectionDistance = 'Maximum live trace distance in meters. Supported captures use 100 m.'
    ScreenReflectionThickness = 'Depth hit tolerance in meters. Large values can accept false hits; very small values can miss. Preserved for captures.'
}
$intro = 'Tom Lighting > Probes supplies reflected environments and diffuse SH. Tom Lighting > Reflections requires the optional provider. Ranges are from Lighting Probes 0.2.6. Default means declared ME default; a dash means the prefab supplies the value. Preset 1 on new probes is an entry-plugin override, not a change to the prefab.'
$common = 'The 256, 512 and 1024 items start at quality 0, 1 and 2. Their size is 10 x 6 x 10 m and their interval is 5 seconds. SH Fast starts at 3 x 2 x 3 samples, Standard at 4 x 3 x 4; both cover 8 x 4 x 8 m and use a 30 second interval. Size and offset are world-aligned.'
$material = 'https://tomtom1010-iee.github.io/TomBSDF/Reference.html#reflections'
function Escape([string]$s) { [Net.WebUtility]::HtmlEncode($s) }
$table = [Collections.Generic.List[string]]::new()
$markdown = [Collections.Generic.List[string]]::new()
$markdown.Add("# Studio reflection parameters`n`n[Setup](Reflections-Install.md) | [中文使用指南](Reflections-Studio-Guide.zh-CN.md) | [BSDF material controls]($material)`n`n$intro`n`n$common")
$controls = $manifest.SelectNodes('/manifest/MaterialEditor/Shader')
foreach ($control in $controls) {
    $shader = $control.GetAttribute('Name')
    $help = $tips.SelectSingleNode("/MaterialEditorTooltips/Shader[@Name='$shader']")
    $markdown.Add("`n## $shader`n`n| MaterialEditor field | Range | Default | Meaning |`n| --- | --- | --- | --- |")
    $table.Add("<section><h2>$shader</h2><table><thead><tr><th>MaterialEditor field</th><th>Range</th><th>Default</th><th>Meaning</th></tr></thead><tbody>")
    foreach ($p in $control.SelectNodes('Property')) {
        $key = $p.GetAttribute('Name')
        $desc = $notes[$key]
        if (!$desc -and $help) { $desc = $help.SelectSingleNode("Property[@Name='$key']").InnerText }
        if (!$desc) { throw "Missing description for $shader/$key" }
        $range = $p.GetAttribute('Range') -replace ', ', ' to '
        if (!$range) { $range = $p.GetAttribute('Type') }
        $default = $p.GetAttribute('DefaultValue')
        if (!$default) { $default = '-' }
        $markdown.Add("| ``$key`` | $range | $default | $desc |")
        $table.Add("<tr><th scope='row'>$key</th><td>$range</td><td>$default</td><td>$(Escape $desc)</td></tr>")
    }
    $table.Add('</tbody></table></section>')
}
$page = @"
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Studio reflection parameters | Tom Lighting</title>
<style>
*{box-sizing:border-box}body{margin:0 auto;padding:24px 16px;max-width:1140px;font:16px/1.55 system-ui;color:#192521;background:#fff}
a{color:#066756}h1{font-size:28px}h2{font-size:20px;overflow-wrap:anywhere}p{max-width:90ch}
input{padding:8px;font:inherit;border:1px solid #647971;width:min(100%,28rem)}
table{border-collapse:collapse;text-align:left;width:100%;font-size:15px}
td,th{padding:9px 12px;border-bottom:1px solid #ccd5d2;vertical-align:top}
thead{background:#e6f1ec}th:first-child{width:30%}td:nth-child(2){width:16%}
@media(max-width:850px){thead{display:none}table,tbody,tr,th,td{display:block}th:first-child,td:nth-child(2){width:auto}
th,td{padding:4px 0;border:none;overflow-wrap:anywhere}td:nth-child(2)::before{content:"Range: "}td:nth-child(3)::before{content:"Default: "}tr{padding:10px 0;border-bottom:1px solid #96ada6}}
[hidden]{display:none}
</style></head><body><main>
<h1>Studio reflection parameters</h1>
<p><a href="$material">BSDF receiver parameters</a> · <a href="https://github.com/tomTom1010-IEE/TomRenderInfrastructure">Infrastructure</a></p>
<p>$(Escape $intro)</p><p>$(Escape $common)</p>
<label>Search fields, shaders and descriptions <input type="search" id="search"></label>
<p role="status" id="count"></p>
$($table -join "`n")
</main>
<script>
const input = document.querySelector('#search');
function filter() {
  const query = input.value.trim().toLowerCase();
  let total = 0;
  for (const section of document.querySelectorAll('section')) {
    const matchesShader = section.querySelector('h2').textContent.toLowerCase().includes(query);
    let visible = 0;
    for (const row of section.querySelectorAll('tbody tr')) {
      row.hidden = !matchesShader && !row.textContent.toLowerCase().includes(query);
      if (!row.hidden) visible++;
    }
    section.hidden = !visible;
    total += visible;
  }
  document.querySelector('#count').textContent = total + ' matching fields';
}
input.addEventListener('input', filter);
filter();
</script></body></html>
"@
[IO.File]::WriteAllText("$root/docs/Reflection-Parameters.md", ($markdown -join "`n") + "`n")
[IO.File]::WriteAllText("$root/docs/Reference.html", $page.Replace("`r`n","`n") + "`n")
