# Tom Render Infrastructure | KK · Unity 5.6 Beta 1

**Koikatu / CharaStudio, Windows D3D11, Unity 5.6.2f1.** For Koikatsu Sunshine, use [the KKS branch](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/tree/main). Do not mix KK and KKS files.

[Download Tom Render Infrastructure for KK](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/unity-5.6-beta.1) · [中文说明](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/blob/unity-5.6-beta.1/Source/TomKK56/INSTALL.zh-CN.md) · [Setup guide](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/blob/unity-5.6-beta.1/Source/TomKK56/INSTALL.md)

Matching Beta 1 releases: [Infrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/unity-5.6-beta.1) · [TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/releases/tag/unity-5.6-beta.1) · [TomX](https://github.com/tomTom1010-IEE/TomshadersX/releases/tag/unity-5.6-beta.1). Choose the named release ZIP, not GitHub's source code archive. The `-lab` suffix on the zipmods is intentional; these are the tested files.

Shared rendering services for Koikatu. The ZIP contains **10 DLLs** and **Tom Lighting Probes 0.2.6**. The two shader packs are separate. Install Infrastructure and TomBSDF for layered reflections; add TomX for the complete tested setup.

## Install

1. Exit KK and CharaStudio. Use KK editions of BepInEx 5, KKAPI, BepisPlugins and MaterialEditor. No third-party binaries are supplied.
2. Copy `BepInEx` and `mods` from this release ZIP into the KK root. Add `mods` from the shader downloads. Keep only one copy of each GUID. Do not unpack individual zipmods.
3. Add a local probe and a planar surface or SSR settings in **Tom Lighting**. A new material starts with zero planar weight. Neither effect is forced on scenes without its controls.
4. To disable planar and SSR only, close Studio and remove `KK_TomPlanarReflections.dll` and `TomPlanarReflections.Runtime.dll`. Leave shared dependencies and item resources installed.

[English setup and removal](Source/TomKK56/INSTALL.md) · [中文安装与迁移](Source/TomKK56/INSTALL.zh-CN.md)

## Scope

| Layer | What runs in KK |
| --- | --- |
| Shared Core | Camera roles, render resource ownership, capture lifetime and Unity 5.6 helpers |
| Lighting Probes | Three reflection probes, two SH volumes, planar and SSR control items |
| BSDF companion | Physical tables, scene buffers, transparent shadow receivers, area-light quality and bounds |
| Character helpers | Hair Feather, SkinX mask packing, head SDF and displacement bounds |
| Reflections | One selected plane per camera, SSR, local probes, sky and explicit saved sky bindings |

Tested in KK CharaStudio: eight custom items, save/reload, four reflection sources, wet surfaces and a real-character screenshot. Not verified: the main game, actual F11, transparent captures and video. Some test sessions lingered on exit; verify the process has closed before changing files.

[Build all three parts](BUILD.md) · [Shared runtime](Source/TomKK56/Runtime/) · [Control resources](Assets/Mods/TomLightingProbes/) · [License scope](LICENSES/Scope.md)
