# KKS Installation And Upgrade

Version **0.2.0**. KKS / Unity 2019.4 Built-in Forward / D3D11.
This is not a Koikatsu / Unity 5.6 package.

The [0.2.0 release](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/v0.2.0) has a shared base with Lighting Probes 0.2.6 and a separate [Reflections add-on](docs/Reflections-Install.md). The base alone supports reflection probes and SH. The add-on provides planar and screen-space reflections.

## Install In This Order

1. Keep the usual BepInEx 5, KKSAPI, Extended Save, Sideloader and MaterialEditor
   stack installed. These third-party dependencies are not redistributed.
2. Close KKS and Studio. Back up old Tom DLLs and affected zipmods **outside**
   `BepInEx/plugins` and `mods`; backup subfolders there can still be loaded.
3. Download `TomRenderInfrastructure-KKS-0.2.0.zip`, extract to a temporary folder
   and merge only its `BepInEx` and `mods` folders into the game root.
4. For reflections install [TomBSDF 0.2.1](https://github.com/tomTom1010-IEE/TomBSDF/releases/tag/v0.2.1-infra.2), then merge the `BepInEx` folder from `TomRenderInfrastructure-KKS-Reflections-0.2.0.zip`. Keep an existing 0.2.1 shader pack. TomX is optional and separate.
5. Verify checksums and startup logs. Keep one copy of each assembly and one
   version per zipmod GUID. Keep existing configuration; no reset is necessary.
6. Test a saved-scene copy before changing an important scene or character.

Never unpack a zipmod into `abdata`. Keep it intact in `mods`. Do not copy an
authoring/source ZIP or Unity prefabs/materials/metadata into the game.

## Base Payload

| Location under game root | Files |
| --- | --- |
| `BepInEx/plugins/TomRenderInfrastructure/` | `TomRender.Core.dll` |
| `BepInEx/plugins/TomBSDF/` | `KKS_TomBSDF.dll`, `TomBSDF.Runtime.dll` |
| `BepInEx/plugins/TomProbe/` | `KKS_TomProbe.dll`, `TomProbe.Runtime.dll` |
| `BepInEx/plugins/TomHairFeather/` | `TomHairFeather.dll`, `hairx-feather.unity3d` |
| `BepInEx/plugins/TomShadersX/` | `TomSkinSDF.dll`, `TomTessellation.dll` |
| `mods/` | `Tom-Lighting-Probes-KKS-0.2.6.zipmod` |

Replace plugin/runtime pairs together at their original locations. Remove old
duplicate DLL copies, including copies left by earlier TomX/BSDF Complete packs.
Retire older copies of `tom.lightingprobes` (including 0.2.2) and experimental
standalone planar resources. Never leave two copies with the same GUID.
The Feather helper must stay beside its DLL. Retire the old `TomHairHeadBand.dll` if
present; Head Band is not part of this distribution.

### Upgrading From 0.1.x

Install the complete base. The suite version is separate from the individual plugin
versions. In particular the Probe entry still reports 0.2.2. Check the release
hashes. New Studio probes and SH volumes start with layer preset 1. Old scenes
keep their choices. For missing scenery on character layers set
`ProbeCapturePreset=1` and toggle `ProbeRefresh` on the affected items.

### Removing Reflections

Exit Studio and remove only `KKS_TomPlanarReflections.dll` and
`TomPlanarReflections.Runtime.dll` under `BepInEx/plugins/TomPlanarReflections/`.
Keep the shared base, TomBSDF and Lighting Probes. Removing the item pack and
resaving scenes can discard settings.

## Optional DOF Prototype

The older, separate [0.1.1 prototype](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/v0.1.1) is not required for reflections. Its optional `BepInEx` folder comes from
`TomRenderInfrastructure-KKS-SceneEffects-Prototype-0.1.1.zip`. It adds
`KKS_TomSceneEffects.dll` and `TomSceneEffects.Runtime.dll` under
`BepInEx/plugins/TomSceneEffects/`; it does not install a second Core.

Defaults are **global Native / scene Inherit**. Native uses the game's original
postprocessing order. Explicit BeforeTransparents runs native Studio DOF before
transparent geometry; **all transparents stay sharp**, not only glass. It uses
the game's DOF parameters and saved scene override, not a replacement effect.
Core protocol 1 routes successful opaque-effect output into BSDF's scene copy.
The prototype is not required for ordinary shading or base installation.

Global mode is the existing BepInEx setting `[Depth Of Field] Default Mode` in
`BepInEx/config/com.tomtom1010.sceneeffects.cfg`; a compatible configuration UI
can change it immediately. Scene overrides use the preserved typed provider API
(also exposed by optional StudioMCP) and save with the scene. The prototype does
not add its own scene-settings GUI or require StudioMCP for normal rendering.

## Configuration And Fallback

Existing plugin GUID/config paths and saved scene keys are retained. No `.cfg`,
scene, character, connection token, debug command or validation settings are
installed. Keep BSDF `Validation / File Bridge=false` for ordinary use.

Shader core colors, native lighting and material math do not require the optional
extensions to exist. Missing services take the documented shader fallback; that
does not create missing scene data, refraction, soft Feather or automatic bounds.
Use the installed base for the supported integrated feature set.

- BSDF: up to four unshadowed rectangles, scene buffers/refraction, native-map
  transparent shadow reuse and capture quality routing. SSR is supplied by the separate Reflections add-on.
- Probe: Studio-only native reflection captures and SH volumes; wait for a ready
  capture. Intensity cannot create missing lighting data.
- Feather: experimental recognized eye-writer/HairX soft boundary; unsupported
  configurations retain hard behavior. Not a universal transparency algorithm.
- Face SDF / Tess bounds: preserve their documented fallback and mesh/bounds limits.

## Rollback

Close the game, move the new cohort outside active plugin/mod directories and
restore the complete backed-up pairs and resource versions together. Do not remove
Core while migrated helpers remain. Recheck a scene copy after rollback; do not
overwrite a user scene or delete all configuration as a repair shortcut.

The [controlled regression](docs/Live-Regression.md) covers actual native DOF,
glass, Probe/SH, synthetic Feather and persistence. It is not exhaustive GPU,
whole-character, exporter or third-party-mod certification.
The [0.1.1 registry qualification](docs/Discovery-Registry.md) adds large-scene
performance, real ME/Screencap and resource-lifecycle checks. TomBSDF 0.2.1 and Lighting Probes 0.2.6 separate MaterialEditor shader sources from placeable items. They do not patch third-party plugins.
