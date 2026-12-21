# KKS Studio reflections

[Scene parameters](Reflection-Parameters.md) | [Searchable reference](Reference.html) | [中文指南](Reflections-Studio-Guide.zh-CN.md) | [Material parameters](https://tomtom1010-iee.github.io/TomBSDF/Reference.html#reflections)

For KKS Studio, Unity 2019.4.9f1, Windows D3D11, built-in Forward. The base release has native reflection probes and diffuse SH. The separate Reflections ZIP adds planar reflection and screen-space reflection (SSR). No test controller, diagnostic plugin or control script is needed.

## Install or remove

Exit Studio. Back up **only files being replaced**, outside the game. Install [the base](../INSTALL.md) once with its usual BepInEx, KKSAPI, Extended Save, Sideloader and MaterialEditor dependencies. Keep only one copy of each assembly and zipmod GUID, even if the filenames differ. Do not unzip a zipmod.

| Location relative to the game root | What belongs there |
| --- | --- |
| `BepInEx/plugins/TomRenderInfrastructure/` | The matching shared `TomRender.Core.dll` from the 0.2.0 base. |
| `BepInEx/plugins/TomBSDF/` | Base `KKS_TomBSDF.dll` and `TomBSDF.Runtime.dll`. |
| `BepInEx/plugins/TomProbe/` | Base `TomProbe.Runtime.dll` and updated `KKS_TomProbe.dll`. The latter changes the **new item** capture preset, not the resource archive. |
| `BepInEx/plugins/TomPlanarReflections/` | The optional pair `KKS_TomPlanarReflections.dll` and `TomPlanarReflections.Runtime.dll` from the 0.2.0 Reflections ZIP. |
| `mods/` | [TomBSDF 0.2.1](https://github.com/tomTom1010-IEE/TomBSDF/releases/tag/v0.2.1) and [Lighting Probes 0.2.6](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/lighting-probes-v0.2.6). Remove older copies first, including the former 0.2.2 item pack and any experimental standalone planar resources. |

Merge the `BepInEx` folder from the [optional Reflections ZIP](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/download/v0.2.0/TomRenderInfrastructure-KKS-Reflections-0.2.0.zip) into the game root after the base. Test a scene copy. To disable one effect, turn off its settings item. To remove both effects, close Studio and remove **only the two optional DLLs**. Native probes and SH continue to work. Keep the shared Core, resource packs, ME and scene files. The settings are ordinary Studio items with ME overrides. Saving without their item pack can lose settings. Do not roll back shared files unless restoring a compatible set.

## Set up a scene

1. **Room lighting.** Add a Reflection Probe under Tom Lighting > Probes. Position its center in open space. Use world-axis Size and Offset to cover the receiver. For diffuse bounce also add an SH Volume. Bounds ignore object scale and rotation. Set the layer preset on **both** items. New placements in this build start at 1, including scenery on character layers and characters themselves. Existing cards retain their saved or implicit values. Use preset 0 to exclude those layers, 2 for custom masks. A reset returns to the prefab value 0.
2. **Wet floor or wall mirror.** Add Tom Lighting > Reflections > Planar Reflection Surface. Face its local +Y toward the camera side. Fit width and length, align height, choose a group. On the opaque or cutout BSDF (including Tess variants), match `PlanarReflectionGroup` to `PlanarPlaneGroup` and increase `PlanarReflectionWeight` from 0. Start with a white mask. One eligible plane wins per camera; use priority to resolve overlaps.
3. **Glossy surfaces.** Add Screen Space Reflection Settings. Aim at an opaque subject in view. A valid plane uses its accepted share first. SSR can use the remainder, then the local probe, then sky. A dark probe is still valid. The receiver's red mask gates planar and green gates SSR. `ReflectionIntensity` scales the result, not the allocation.
4. **Glass and rain.** Planes can include supported transparent objects; enable rain separately. In ME rename the material **All Rain** on renderer **Rain selector** to a rain root object's exact name to restrict it. Do not rename the control material. Reflected glass falls back to a probe, and Feather hair may use hard edges. SSR cannot trace transparent-only colors, occluded or off-screen content. Strong waves can stretch the last visible mirror texel. Reduce `PlanarNormalDistortion` to soften that edge.

If a room reflects only sky, change `ProbeCapturePreset` to 1, toggle `ProbeRefresh` once and wait for completion. `ProbeInterval` does not change the mask and `ProbeSkybox` only changes the background. Check scene lights, far clip and receiver coverage before raising intensity.

## Screenshots and recording

Use either stock Screencap or the OfflineReShade branch. Supported F11, render captures and VideoExport **Screencap / Normal** recapture each output. Only the branch supports Ctrl+F10 color/depth and Normal + Depth. SSR uses full render-source resolution, 128 steps and 100 m even at 4K/2x. Plane captures ignore live scaling, budget and cadence; the normal mirror cap is 4K. Authored thickness, ranges, masks and weights are retained. Partial-viewport SSR, 360, stereo, Builtin and ReShade video backends are not covered.

## Rainline comparison

[Wide and low cameras](media/rainline/01-release.jpg) compare the public 0.1.1 base (left) and the integration Core with the optional provider (right). Both use the same TomBSDF 0.2.1, Lighting Probes 0.2.6 and **existing** probe entry. The two 1024 HDR reflection probes and SH volume already used preset 1 in both versions. The difference is not the new-item default.

[Same-build controls](media/rainline/02-switches.jpg) show both effects off, SSR alone, then planar + SSR. In the street-level view, SSR recovers parts of the lit sign and ring; the plane fills in more of the ring and display case where the water collects. The close view shows why the benefit depends on viewpoint and surface finish.

Both comparisons use the retuned **Wet Asphalt** road, 1920 x 1080 at 2x supersampling, AA 4, Filmic ACES exposure 1.2, the same fog settings and a stopped timeline. Camera-visible rain particles are hidden. [Rainy street and details](media/rainline/03-rain-on.jpg) use separate 4K captures with rain visible.

[Material change only](media/rainline/04-material.jpg) compares the original continuous film with the retuned road on the same integration build, both effects on. Coat mask values outside / inside puddles went from about 0.68 / 1.00 to 0.22 / 0.95. The coat roughness map now uses 0.26 / 0.03 times a material multiplier of 0.85. The original ripple normal stays in place at strength 0.05 instead of 0.02. The asphalt keeps roughness 0.65, base and detail normal strengths 0.85 and 0.08. Coat, planar and SSR weights stay at 1, reflection intensity at 1.7. These are scene settings, not new shader defaults.

| View | 0.1.1 vs both off: changed pixels / max channel delta | 0.1.1 vs both on: pixels over 8/255 |
| --- | ---: | ---: |
| Wide | 33,914 / 1 | 171,949 |
| Street level | 1,784 / 1 | 431,984 |
| Close | 9 / 1 | 116,117 |

Counts use the original PNGs (2,073,600 pixels, any RGB channel), not the JPEG boards. They describe the area affected, not a quality score or an acceptance threshold. Both runs reported camera depth mode `Depth`. With both effects off, no RGB channel differed by more than one code value between launches. Use the same-build controls to isolate the passes.

**Capture note:** the [cover](media/rainline/00-rainline.jpg) was shot at 3840 x 2160 with 2x supersampling. At one other angle, 4K with 2x supersampling produced black streaks on the white plinth with SSR and a dark patch on the road even with SSR off. The same angle at native 4K avoided both. Some low shots also show black speckles on the bottles with SSR. The causes are not yet established; compare the road separately from the display case.

## Source build and checks

Use a Windows developer checkout with the base dependencies, Unity 2019.4.9f1, PowerShell 7, .NET SDK and .NET Framework compiler. Set `KKS_GAME_ROOT` to a reference installation. Build the small embedded depth helper once before the provider. Preserve the isolated project and compiler cache for retries. These commands do not deploy files.

```powershell
./build/Build-PlanarDepthWindow.ps1 -Editor $env:UNITY_EDITOR -Workers 12
./build/Build-Reflections.ps1
dotnet build src/Probe/KKS_TomProbe/KKS_TomProbe.csproj -c Release "-p:GameRoot=$env:KKS_GAME_ROOT"
./tests/PlanarPrototype/Test-Reflections.ps1
pwsh -NoProfile -File tests/Probe/Test-NewCapturePreset.ps1
./build/Export-ReflectionReference.ps1
```

Take only the two provider DLLs and Core from `artifacts/reflections/bin` and the Probe entry from `artifacts/bin/KKS_TomProbe/Release`. The standalone Probe fixture tests the entry logic against substitutes, not a Studio save/reload. Build logs, reference paths, test scripts and local measurements are not install files. See [packaging](../packaging/README.md) for the separate 0.2.0 deliverables.
