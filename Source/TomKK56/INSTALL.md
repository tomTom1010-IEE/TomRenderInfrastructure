# Koikatu / CharaStudio | Unity 5.6 Beta 1

**KK for Windows, Unity 5.6.2f1, D3D11, built-in Forward, Linear.** Not an update for Koikatsu Sunshine (KKS). Start with copies of scenes and cards. Do not install GitHub's source archives into your game.

## Choose packages

[Infrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/unity-5.6-beta.1) · [TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/releases/tag/unity-5.6-beta.1) · [TomX](https://github.com/tomTom1010-IEE/TomshadersX/releases/tag/unity-5.6-beta.1)

| Download | Copy from its ZIP | Contents |
| --- | --- | --- |
| Tom Render Infrastructure | `BepInEx` and `mods` | 10 DLLs under `BepInEx/plugins/TomRendering/` and Lighting Probes 0.2.6 |
| TomBSDF | `mods` | 0.2.1 scene materials, wet surfaces, glass, rectangle light and reflection receivers |
| Tom Shaders X | `mods` | 0.4.0 character materials for hair, eyes, skin, clothing and liquid |

Use Infrastructure + TomBSDF for the reflection system. Add TomX for character materials. Install all three for the tested setup. Install the KK editions of BepInEx 5, KKAPI, BepisPlugins (Sideloader and ExtensibleSaveFormat) and MaterialEditor first. Use the KK ScreenshotManager for render captures. These dependencies are not included.

1. Exit the game and Studio. Extract each download separately. Verify its SHA-256 against the release checksum; the inner manifest lists individual files.
2. Back up only files you replace. Remove conflicting versions from the load path first. Keep one copy per GUID: `tom.Shaders.BSDF`, `tom.Shaders.X`, `tom.lightingprobes`. Do not mix other ports or the KKS assemblies with this build.
3. Merge the folders listed above into the KK root. Leave the zipmods compressed. The `-lab` suffix is intentional: the files match the tested build. Do not install the same files again under different names.
4. Open a scene copy. In MaterialEditor choose `tom/BSDF` on a glossy surface. Add a reflection probe under **Tom Lighting > Probes**, inside the room and outside solid geometry. New probes include character layers (preset 1); older cards retain their settings. SH volumes provide diffuse lighting, not a mirror image.
5. Add **Tom Lighting > Reflections > Planar Reflection Surface**. Align its local XZ plane to the receiver, +Y towards the visible side. Match `PlanarPlaneGroup` to `PlanarReflectionGroup` and set the material's `PlanarReflectionWeight` above zero. Add **Screen Space Reflection Settings** for SSR. Unused coverage falls back from planar to SSR to local probes to sky. The shared mask uses red for planar and green for SSR.
6. For characters, assign TomX shaders to the appropriate slots. Changing a shader is not a texture converter. Check the original front hair detail and gloss maps manually if their names differ. Keep `TomSkinSDF.dll` for packed skin controls.

## Limits and removal

One plane is selected per camera. Screen hits need on-screen color and opaque depth. Glass in a mirror uses probes and soft hair can fall back to a hard edge. An explicitly saved sky binding is restored on full load; adding a sky-shaped object alone does not override the environment. KK and KKS share material field names, not native scene or character formats.

Tested: KK Studio render captures (None), scene item reload, wet road, four reflection sources, explicit sky reload, and a character close-up with combined reflections. Not certified: the main game, actual F11, transparent captures, video or soft Feather on a real character. Some test sessions lingered at exit. Check that the process has ended before changing files.

To disable planar and SSR only, close Studio and move `KK_TomPlanarReflections.dll` and `TomPlanarReflections.Runtime.dll` out of the plugin path. To uninstall, remove only files installed by these ZIPs and restore any previous versions. Do not delete shared folders. Do not overwrite a scene with its required item zipmods missing.

**Corresponding source:** [TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/tree/unity-5.6-beta.1) · [Tom Shaders X](https://github.com/tomTom1010-IEE/TomshadersX/tree/unity-5.6-beta.1) · [Tom Render Infrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/tree/unity-5.6-beta.1). License and third-party notices are included.
