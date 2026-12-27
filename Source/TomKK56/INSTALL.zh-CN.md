# Tom Rendering · KK / CharaStudio · Unity 5.6 Beta 1

仅适用于 **KK（Koikatu）Windows / D3D11**，不是 KKS 更新包。请先用场景和角色副本测试。

下载：[Infrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/unity-5.6-beta.1) · [TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/releases/tag/unity-5.6-beta.1) · [TomX](https://github.com/tomTom1010-IEE/TomshadersX/releases/tag/unity-5.6-beta.1)。反射系统安装前两包，角色材质另加 TomX。完整实测组合是三包一起安装。包内 `-lab` 是保留的实测文件名，不是需要另装的版本。不要下载 GitHub 自动生成的源码 ZIP 作为插件。

## 安装与退出

1. 先退出游戏和 CharaStudio。使用已有的 KK 版 BepInEx 5、KKAPI、BepisPlugins（含 Sideloader、ExtendedSave）、MaterialEditor。需要渲染截图时还要有 KK 版 ScreenshotManager。都不随本包分发。
2. 对照 `SHA256SUMS.txt`，只备份这次实际替换的插件和 mod。逐个检查已有压缩包的 `manifest.xml`：`tom.Shaders.BSDF`、`tom.Shaders.X`、`tom.lightingprobes` 每个 GUID 只保留一个。旧下游移植、场景专用渲染覆盖和同名 DLL 先从加载路径移出。不要让两套代码同时发布同一张纹理或响应同一个截图事件。
3. 分别解压外层 ZIP。先把 Infrastructure 的 `mods` 和 `BepInEx` 合并到 KK 根目录，再合并 TomBSDF、TomX 中的 `mods`。完整组合有 **3 个 zipmod**，不要解开内层 zipmod。`BepInEx/plugins/TomRendering/` 应有 **10 个 DLL**。只装 zipmod 不能提供完整的材质积分表、角色遮罩、探针、平面或 SSR。
4. 从空场景和副本开始。检查日志中有无 DLL 加载失败、Shader 错误或重复 GUID。不能将物品进了目录、ME 能列出参数视为渲染已经成功。

| 安装部分 | 文件 |
|---|---|
| 资源 | `TomBSDF-KK-0.2.1-lab.zipmod`、`TomShadersX-KK-0.4.0-lab.zipmod`、`Tom-Lighting-Probes-KK-0.2.6-lab.zipmod` |
| 共享渲染与材质 | `TomRender.Core.dll`、`TomBSDF.Runtime.dll`、`KK_TomBSDF.dll` |
| 反射探针和 SH | `TomProbe.Runtime.dll`、`KK_TomProbe.dll` |
| 平面和屏幕空间反射 | `TomPlanarReflections.Runtime.dll`、`KK_TomPlanarReflections.dll` |
| 角色 | `TomSkinSDF.dll`、`TomHairFeather.dll`、`TomTessellation.dll` |

**临时停用平面与 SSR**：在 ME 里关闭相应设置物品，或退出后只移出表中的平面和屏幕空间反射两个 DLL。保留有物品的 Lighting Probes、BSDF、TomX、探针及共享 Core。**回退整个实验包**：按校验清单只撤下本次新增文件，逐个恢复被替换的版本。不要删除整个插件目录、配置、场景、角色或其他 mod。若移除了物品资源，不要覆盖保存包含这些物品的场景。

## 先摆一面镜子

1. 在地板副本上选 `tom/BSDF`。测试时用浅色、较高金属度、较小粗糙度，确认接收面在视野里。打开 `ReflectionsEnabled`，`ReflectionIntensity` 设为 1。
2. 在 **Tom Lighting → Probes** 放一个 Reflection Probe。把探针放在物体之外、房间里面，调整体积覆盖接收面。`ProbeCapturePreset=1` 包含角色层，常能解决地图物件被放在角色层而漏拍的问题；0 排除这两层，2 读取高低位遮罩。新添加默认 1，读入旧卡不强改。`ProbeSkybox` 只决定拍不到物体时的背景。SH Volume 补的是漫反射，不会单独映出人物。
3. 在 **Tom Lighting → Reflections** 添加 `Planar Reflection Surface`。它是看不见的定位物，不是镜片。沿本地 X/Z 设置宽和长，让本地 +Y 指向可见一侧。调 `PlanarPlaneGroup` 与接收材质 `PlanarReflectionGroup` 相同，把材质 `PlanarReflectionWeight` 从默认 0 调至 1。若没有效果，先检查高度容差、朝向、范围和遮罩的 R 通道。
4. 在同一分类添加 `Screen Space Reflection Settings` 才有 SSR。把平面权重临时调至 0，移动一个有颜色的不透明物体进出视野，观察 SSR 与局部探针的切换。最后一起打开做对照。同一相机一次只选择一个平面；落选面不借别处的镜像。
5. 材质按 **平面 → SSR → 局部探针 → 天空** 接受反射。每一级拿走该像素可接受的份额，剩余传给下一级。`SSRWeight`、`ProbeWeight`、`SkyWeight` 默认 1；`ReflectionIntensity` 调合成后的亮度。`PlanarReflectionMask` 的 R 控制平面，G 控制 SSR。`BaseWeight` / `CoatWeight` 后缀分别针对底层和涂层。没有平面或 SSR 设置物品时，这两级自动跳过。

## 第四级天空

打开有明确天空绑定的场景时，KK 反射插件按卡上保存的物件、渲染器、材质槽、曝光和旋转恢复天空，并为粗糙反射生成带模糊层的环境贴图。看到日志 `[Tom Planar] Explicit sky ready` 表示已经就绪。只有放了全景图物件、但没有保存天空绑定的卡不会自动启用。合并导入也不会接管当前天空。不需要为此关闭雾或换灯光。

兼容原场景的 `com.tomtom.studiomcp.scene/skyBinding`。KK 版 StudioMCP 本身不支持这个命令，另存时反射插件会把绑定保留在 `com.tomtom1010.planar.scene` 中。保留天空物件及其资源包；找不到唯一匹配的材质时会跳过，不从别的物品猜测。停用反射插件也会停用这项适配。已经丢失绑定的旧副本请从仍带绑定的原卡重新转换。

**远景发暗时**：检查卡片里的前向雾。雾与天空是分开的，插件不会替场景关雾。此版本不含测试场景或角色卡。

## 让表面保留细节

- 干湿分区先看粗糙度图的读入方式（独立贴图或 ORM）。用 `CoatMask` 和 `CoatWeight` 只让湿区产生水膜，再给 `CoatNormalMap` 指定正确的法线编码。薄膜干涉是涂层下的界面，单开 `ThinFilmWeight` 而 `CoatWeight=0` 不会出现薄膜色。
- 平面的 `PlanarContentMode` 控制普通透明物，雨另开 `PlanarIncludeRain`。在载体 ME 里重命名 `All Rain` 材质为目标雨根名称来限定雨源；保留 `All Rain` 表示不过滤。默认近端 0、远端 0（不限），实时自适应、每帧更新。截图路径在收到渲染捕获事件后使用完整质量，不受实时比例和更新周期限制。
- `Tom BSDF → Lighting` 的矩形灯需要接收材质启用场景照明。玻璃折射需要场景颜色和深度。镜中玻璃回退探针，镜中 Feather 可回退硬边。SSR 只看相机内可用的不透明颜色与深度，不能恢复屏外内容或仅有透明颜色的物件。
- 四级接收材质是 `tom/BSDF`、`tom/BSDFCutout` 及其 Tess 版本。透明、玻璃、旧 `xukmi/` 和 TomX 不会因此变成四级接收面。TomX 角色可以出现在倒影里；仅有透明颜色的发梢、衣物不能当独立的 SSR 深度命中。使用 SkinX 时保留 `TomSkinSDF.dll`，不要把内部打包的遮罩重新写进 ME。

## 从 KKS 迁移

保证的是 **Tom 侧的标识和存档约定**，不是两款游戏任意场景 PNG 的互读。先用副本，转换宿主原生场景后再核对 ME、角色、物品和贴图。两端其余依赖也必须存在且匹配；不要直接把 KKS 的资源包、DLL 或运行时生成的本地编号搬进 KK。

- 迁移时按 zipmod GUID、原始槽位、组和分类定位。保留 ME 的 shader 名、材质名、改名记录、贴图字典与 ID、偏移和缩放，以及 Sideloader 的 `itemInfo`。不能只搬数值。导入合并后如果物件键改变，ME 和物品解析记录要跟着映射。
- 保留平面物品的 `panel.filePath` 自带标识、组号和雨源材质名。不要把标识当作磁盘文件路径清空。加载前缺失物品资源会使后续另存丢数据。
- 先核对普通材质和默认探针，再开平面，最后开 SSR。隧道专属场景规则和分层调色不在包内，不会自动给任何场景染色、改灯或改角色层。

验证范围：KK CharaStudio 实测控制物品、四级反射、天空另存重载和截图接口（None）。真角色前发 HairX、脸 SkinX、双眼虹膜 EyeX 和湿路面倒影通过截图检查。原生头发的 DetailMask、HairGloss 不会自动转为异名贴图，换材质时需检查。未单独验收真角色软 Feather、F11、透明截图、录像或主游戏。

**退出注意**：部分测试会话退出后进程仍在，原因未定。先保存场景副本，确认进程已结束再更换文件。

对应源码：[TomBSDF](https://github.com/tomTom1010-IEE/TomBSDF/tree/unity-5.6-beta.1) · [Tom Shaders X](https://github.com/tomTom1010-IEE/TomshadersX/tree/unity-5.6-beta.1) · [Tom Render Infrastructure](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/tree/unity-5.6-beta.1)。许可与第三方声明随包提供。
