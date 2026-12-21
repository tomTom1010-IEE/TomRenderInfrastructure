# Studio reflection parameters

[Setup](Reflections-Install.md) | [中文使用指南](Reflections-Studio-Guide.zh-CN.md) | [BSDF material controls](https://tomtom1010-iee.github.io/TomBSDF/Reference.html#reflections)

Tom Lighting > Probes supplies reflected environments and diffuse SH. Tom Lighting > Reflections requires the optional provider. Ranges are from Lighting Probes 0.2.6. Default means declared ME default; a dash means the prefab supplies the value. Preset 1 on new probes is an entry-plugin override, not a change to the prefab.

The 256, 512 and 1024 items start at quality 0, 1 and 2. Their size is 10 x 6 x 10 m and their interval is 5 seconds. SH Fast starts at 3 x 2 x 3 samples, Standard at 4 x 3 x 4; both cover 8 x 4 x 8 m and use a 30 second interval. Size and offset are world-aligned.

## tom/ReflectionProbeControl

| MaterialEditor field | Range | Default | Meaning |
| --- | --- | --- | --- |
| `ProbeEnabled` | 0 to 1 | - | Enable both capture requests and lighting contribution. Studio item visibility is an additional gate; it does not modify this saved value. |
| `ProbeIntensity` | 0 to 8 | - | Lighting multiplier, 0 to 8. Applies without recapture. SH affects diffuse indirect only; reflection uses native probe intensity. |
| `ProbePriority` | 0 to 100 | - | Higher values take precedence in overlapping bounds. SH selects one volume per renderer; this is not a multi-volume per-pixel blend. |
| `ProbeGroup` | 0 to 999 | - | Integer group number, 0 to 999. Used by RefreshScope=1; it does not restrict which objects receive lighting. |
| `ProbeRefreshScope` | 0 to 2 | - | 0 current item; 1 enabled items with the same group number; 2 all enabled Tom probes. SH finishes before reflection in a shared refresh batch. |
| `ProbeRefresh` | 0 to 1 | - | Change 0 to 1 or 1 to 0 to request one capture. Loading saved values does not replay this command. Never auto-reset this value. |
| `ProbeUpdateMode` | 0 to 3 | - | 0 load only; 1 debounce position/configuration changes; 2 timed updates; 3 manual. Capture settings changes invalidate data in every mode. Rotation and scale are ignored. |
| `ProbeCaptureOnLoad` | 0 to 1 | - | Wait for stable restored material settings, then capture on load/enable. A late restored sky invalidates the capture automatically. Scene files store settings, not captured cubemaps/SH atlases. |
| `ProbeInterval` | 0.5 to 3600 | - | Seconds between requests, not a guaranteed completion period. Requests coalesce while busy. SH minimum is 5 seconds. |
| `ProbeNearClip` | 0.01 to 100 | - | Near clipping plane for every capture face. Not a spherical radius or reliable self-exclusion. Use capture layers to omit characters. |
| `ProbeFarClip` | 0.02 to 2000 | - | Far clipping plane in world units for each capture face. Clamped above NearClip; a small value omits distant environment. |
| `ProbeShadowDistance` | 0 to 500 | - | Maximum shadow distance during capture. Does not change the main view's shadow-distance setting. |
| `ProbeCapturePreset` | 0 to 2 | - | 0 excludes Chara and Action/Chara, including scenery on those layers. 1 includes them and characters. 2 uses custom masks. New placements start at 1 in the integration build; old cards and ME Reset retain the prefab default 0. |
| `ProbeMaskLow` | 0 to 65535 | - | Custom mask, bits 0-15 as an unsigned integer. Used only by CapturePreset=2. Values are rounded. |
| `ProbeMaskHigh` | 0 to 65535 | - | Custom mask, bits 16-31 as an unsigned integer. Used only by CapturePreset=2. Split halves avoid float precision loss. |
| `ProbeSkybox` | 0 to 1 | - | 1 snapshots RenderSettings.skybox, including exposure and rotation, for all capture faces; 0 uses the linear HDR Background Color. Does not bake main-camera postprocessing. |
| `ProbeBackground` | Color | - | Linear RGB clear color when sky is disabled or missing. HDR capture can preserve values above 1. |
| `ProbeSizeX` | 0.01 to 1000 | - | World-axis X extent of the influence bounds. Ignores item/parent rotation and scale; changing SH bounds requires recapture. |
| `ProbeSizeY` | 0.01 to 1000 | - | World-axis Y extent of the influence bounds. Ignores item/parent rotation and scale; changing SH bounds requires recapture. |
| `ProbeSizeZ` | 0.01 to 1000 | - | World-axis Z extent of the influence bounds. Ignores item/parent rotation and scale; changing SH bounds requires recapture. |
| `ProbeOffsetX` | -1000 to 1000 | - | World-axis X offset from the item's world position. Ignores item rotation and scale. |
| `ProbeOffsetY` | -1000 to 1000 | - | World-axis Y offset from the item's world position. Ignores item rotation and scale. |
| `ProbeOffsetZ` | -1000 to 1000 | - | World-axis Z offset from the item's world position. Ignores item rotation and scale. |
| `ProbeQuality` | 0 to 2 | - | 0=256, 1=512, 2=1024 pixels per face. Rounded and clamped; no reimport required. |
| `ProbeHDR` | 0 to 1 | - | HDR capture. Changing HDR rebuilds the internal runtime probe and requests a new capture; the Studio item is retained. |
| `ProbeBoxProjection` | 0 to 1 | - | Unity box-projected reflection using the explicit world bounds. Requires receiver shader support. |
| `ProbeBlendDistance` | 0 to 100 | - | Native reflection blend distance at the volume boundary, in world units. Requires receiver shader support. |
| `ProbeTimeSlicing` | 0 to 2 | - | 0=AllFacesAtOnce, 1=IndividualFaces, 2=NoTimeSlicing. Applied on the next capture. NoTimeSlicing can stall a frame. |

## tom/SHVolumeControl

| MaterialEditor field | Range | Default | Meaning |
| --- | --- | --- | --- |
| `ProbeEnabled` | 0 to 1 | - | Enable both capture requests and lighting contribution. Studio item visibility is an additional gate; it does not modify this saved value. |
| `ProbeIntensity` | 0 to 8 | - | Lighting multiplier, 0 to 8. Applies without recapture. SH affects diffuse indirect only; reflection uses native probe intensity. |
| `ProbePriority` | 0 to 100 | - | Higher values take precedence in overlapping bounds. SH selects one volume per renderer; this is not a multi-volume per-pixel blend. |
| `ProbeGroup` | 0 to 999 | - | Integer group number, 0 to 999. Used by RefreshScope=1; it does not restrict which objects receive lighting. |
| `ProbeRefreshScope` | 0 to 2 | - | 0 current item; 1 enabled items with the same group number; 2 all enabled Tom probes. SH finishes before reflection in a shared refresh batch. |
| `ProbeRefresh` | 0 to 1 | - | Change 0 to 1 or 1 to 0 to request one capture. Loading saved values does not replay this command. Never auto-reset this value. |
| `ProbeUpdateMode` | 0 to 3 | - | 0 load only; 1 debounce position/configuration changes; 2 timed updates; 3 manual. Capture settings changes invalidate data in every mode. Rotation and scale are ignored. |
| `ProbeCaptureOnLoad` | 0 to 1 | - | Wait for stable restored material settings, then capture on load/enable. A late restored sky invalidates the capture automatically. Scene files store settings, not captured cubemaps/SH atlases. |
| `ProbeInterval` | 5 to 3600 | - | Seconds between requests, not a guaranteed completion period. Requests coalesce while busy. SH minimum is 5 seconds. |
| `ProbeNearClip` | 0.01 to 100 | - | Near clipping plane for every capture face. Not a spherical radius or reliable self-exclusion. Use capture layers to omit characters. |
| `ProbeFarClip` | 0.02 to 2000 | - | Far clipping plane in world units for each capture face. Clamped above NearClip; a small value omits distant environment. |
| `ProbeShadowDistance` | 0 to 500 | - | Maximum shadow distance during capture. Does not change the main view's shadow-distance setting. |
| `ProbeCapturePreset` | 0 to 2 | - | 0 excludes Chara and Action/Chara, including scenery on those layers. 1 includes them and characters. 2 uses custom masks. New placements start at 1 in the integration build; old cards and ME Reset retain the prefab default 0. |
| `ProbeMaskLow` | 0 to 65535 | - | Custom mask, bits 0-15 as an unsigned integer. Used only by CapturePreset=2. Values are rounded. |
| `ProbeMaskHigh` | 0 to 65535 | - | Custom mask, bits 16-31 as an unsigned integer. Used only by CapturePreset=2. Split halves avoid float precision loss. |
| `ProbeSkybox` | 0 to 1 | - | 1 snapshots RenderSettings.skybox, including exposure and rotation, for all capture faces; 0 uses the linear HDR Background Color. Does not bake main-camera postprocessing. |
| `ProbeBackground` | Color | - | Linear RGB clear color when sky is disabled or missing. HDR capture can preserve values above 1. |
| `ProbeSizeX` | 0.01 to 1000 | - | World-axis X extent of the influence bounds. Ignores item/parent rotation and scale; changing SH bounds requires recapture. |
| `ProbeSizeY` | 0.01 to 1000 | - | World-axis Y extent of the influence bounds. Ignores item/parent rotation and scale; changing SH bounds requires recapture. |
| `ProbeSizeZ` | 0.01 to 1000 | - | World-axis Z extent of the influence bounds. Ignores item/parent rotation and scale; changing SH bounds requires recapture. |
| `ProbeOffsetX` | -1000 to 1000 | - | World-axis X offset from the item's world position. Ignores item rotation and scale. |
| `ProbeOffsetY` | -1000 to 1000 | - | World-axis Y offset from the item's world position. Ignores item rotation and scale. |
| `ProbeOffsetZ` | -1000 to 1000 | - | World-axis Z offset from the item's world position. Ignores item rotation and scale. |
| `SHGridX` | 2 to 8 | - | Sample count on world axis X, rounded to 2 through 8. Total capture cost is GridX times GridY times GridZ. |
| `SHGridY` | 2 to 8 | - | Sample count on world axis Y, rounded to 2 through 8. Total capture cost is GridX times GridY times GridZ. |
| `SHGridZ` | 2 to 8 | - | Sample count on world axis Z, rounded to 2 through 8. Total capture cost is GridX times GridY times GridZ. |
| `SHCaptureQuality` | 0 to 3 | - | 0=8, 1=16, 2=32, 3=64 pixels per cubemap face. This controls SH integration quality, not spatial sample count. |
| `SHEdgeFade` | 0 to 0.49 | - | Boundary fade as a fraction of volume size, 0 to 0.49. Blends custom diffuse back to the receiver's normal indirect lighting. |
| `SHSamplesPerFrame` | 1 to 4 | - | Per-volume requested sample budget, also limited by the plugin global budget. Each sample renders six faces plus synchronous CPU readback. |
| `ProbeOcclusionCulling` | 0 to 1 | - | Use baked scene occlusion culling during SH capture. Disable to diagnose incorrectly omitted geometry. |

## tom/PlanarReflectionControl

| MaterialEditor field | Range | Default | Meaning |
| --- | --- | --- | --- |
| `PlanarPlaneEnabled` | 0 to 1 | 1 | Turn this plane on or off. Only one eligible plane wins per camera. |
| `PlanarPlaneWidth` | 0.01 to 1000 | 10 | Coverage on local X, in meters before carrier scaling. |
| `PlanarPlaneLength` | 0.01 to 1000 | 10 | Coverage on local Z. The local +Y side faces the viewer. |
| `PlanarHeightTolerance` | 0.001 to 2 | 0.05 | Maximum receiver distance from the surface in meters. Keep small around adjacent floors. |
| `PlanarEdgeFade` | 0 to 10 | 0.25 | Fade at the authored extent in meters, not at the screen edge. |
| `PlanarPlaneGroup` | 0 to 65535 | 0 | Match the receiver material PlanarReflectionGroup. Group 0 is valid. |
| `PlanarPlanePriority` | -32768 to 32767 | 0 | Higher priority wins among eligible planes. Unselected receivers use lower tiers. |
| `PlanarNear` | 0 to 10000 | 0 | Near limit in meters from reflected eye to hit. Zero disables near rejection. |
| `PlanarFar` | 0 to 10000 | 0 | Far limit in meters from reflected eye to hit. Zero is unlimited. |
| `PlanarNearFade` | 0 to 10000 | 0.5 | Near transition width in meters. Rejected coverage falls through to the remaining tiers. |
| `PlanarFarFade` | 0 to 10000 | 2 | Far transition width in meters beyond the far limit. Width zero gives a hard boundary. |
| `PlanarClipBias` | 0.0001 to 0.1 | 0.01 | Clip plane offset in meters. This is not a distance limit. |
| `PlanarCaptureLayersLo` | 0 to 65535 | 65535 | Mirror layer bits 0 to 15 as an unsigned integer. |
| `PlanarCaptureLayersHi` | 0 to 65535 | 65535 | Mirror layer bits 16 to 31 as an unsigned integer. |
| `PlanarContentMode` | 0 to 1 | 1 | 1 includes supported ordinary transparencies. 0 includes opaque and cutout only. |
| `PlanarIncludeRain` | 0 to 1 | 0 | Enable supported rain and soft particles. Rename the All Rain selector material to restrict it to a scene root. |
| `PlanarAdaptive` | 0 to 1 | 1 | Use measured mirror GPU time to move between live scales 0.5, 0.375 and 0.25. No valid timing uses 0.5. |
| `PlanarBudget` | 0.25 to 32 | 6 | Live mirror and mip target in milliseconds. Not a hard limit. No content is removed when over budget. |
| `PlanarRealtimeScale` | 0.25 to 1 | 0.5 | Fixed live resolution ratio when adaptive scaling is disabled. Captures ignore it. |
| `PlanarUpdateInterval` | 1 to 4 | 1 | Live frames between updates. 1 is smoothest. Higher values can lag moving subjects. Captures always refresh. |

## tom/ScreenReflectionControl

| MaterialEditor field | Range | Default | Meaning |
| --- | --- | --- | --- |
| `ScreenReflectionEnabled` | 0 to 1 | 1 | Enable screen tracing. No settings item means no SSR. |
| `ScreenReflectionLiveScale` | 0.25 to 1 | 0.5 | Live trace resolution relative to the camera source. Captures trace at full resolution. |
| `ScreenReflectionSteps` | 8 to 128 | 64 | Live linear trace step count. Supported screenshots and recordings use 128. |
| `ScreenReflectionDistance` | 0.1 to 100 | 24 | Maximum live trace distance in meters. Supported captures use 100 m. |
| `ScreenReflectionThickness` | 0.01 to 1 | 0.25 | Depth hit tolerance in meters. Large values can accept false hits; very small values can miss. Preserved for captures. |
