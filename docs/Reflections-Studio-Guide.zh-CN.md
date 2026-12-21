# KKS Studio 反射使用说明

**湿地、镜面用平面反射；一般亮面用屏幕空间反射（SSR）。** 两者都没命中的部分可以显示探针和天空。只有装上包，不会让旧场景自动多出倒影。本文适用于 Windows D3D11 的 KKS Studio，不适用于 KK。

## 安装、暂停和卸载

1. 退出 Studio。把将被替换的文件备份到**游戏目录外**；同一个模组不同版本可能文件名不同，不要留下两份。保留已有的 BepInEx、KKAPI、Sideloader、MaterialEditor（已测 4.0.3）、TomBSDF companion 等依赖。
2. 先装 [Infrastructure 0.2.0 基础包](https://github.com/tomTom1010-IEE/TomRenderInfrastructure/releases/tag/v0.2.0)（已含 Lighting Probes 0.2.6），再装 [TomBSDF 0.2.1](https://github.com/tomTom1010-IEE/TomBSDF/releases/tag/v0.2.1-infra.2)。已有同版着色器的用户不用重装。要用平面和 SSR，再把同一发行页上 `TomRenderInfrastructure-KKS-Reflections-0.2.0.zip` 的 `BepInEx` 目录合入游戏根目录。新建探针的默认值由基础包的 `KKS_TomProbe.dll` 提供。不要同时保留相同 GUID 的两个资源包或早期独立平面包。[安装文件表](Reflections-Install.md)
3. 临时关闭某个平面或 SSR：在它自己的 ME 面板把启用项设为 0，设置会保留。停用整个提供插件：退出 Studio，只移走 `BepInEx/plugins/TomPlanarReflections/` 下的 `KKS_TomPlanarReflections.dll` 和 `TomPlanarReflections.Runtime.dll`。这样会同时关闭平面、SSR 和插件提供的自定义环境接受控制。**不要删除共享 Core、两个 zipmod、ME 或场景卡**；保留这些资源时，载体能随场景另存，再装回插件后继续使用。要回滚共享文件，请恢复备份。

## 先让房间被探针拍到

在 **Tom Lighting → Probes** 添加 Reflection Probe，把采样点放在房间内的空处，别埋进墙里。用 `ProbeSizeX/Y/Z` 罩住接收物，用 `ProbeOffsetX/Y/Z` 移动中心；旋转、缩放物品不会改变这个世界坐标盒。室内可同时打开探针和材质的 `ProbeBoxProjection`。**SH Volume 只补漫反射**，适合看墙面、皮肤上的环境光，不会让镜面出现房间的像。

只看到天空、关掉天空后只剩黑色？先在反射探针和 SH 体积上**分别**检查 `ProbeCapturePreset`，把它改成 **1**，然后把 `ProbeRefresh` 从 0 切到 1（或反向）一次，等采集完成再存档。部分温泉场景把房屋放在角色层；0 排除了这些层，1 把房屋和角色一起拍进来。2 才读取 `ProbeMaskLow/High`。`ProbeSkybox` 只决定空处的底色；`ProbeUpdateMode = 2` 和 `ProbeInterval` 只决定多久再拍，不会改变可见层。仍然偏暗时检查灯是否亮着、远裁剪面是否够远。

新版探针入口只给**新添加**的两类探针选 1。旧卡不会被自动改写；旧版入口和 ME 重置后的资源初值仍是 0。要排除人物且保留同层建筑，单靠图层掩码无法区分它们。[全部场景参数](Reflection-Parameters.md)

## 做一块有倒影的湿地

1. 在 Studio 物品目录添加 **Tom Lighting → Reflections → Planar Reflection Surface**。把载体中心摆在路面上，局部 **+Y 朝向观看的一侧**，局部 X/Z 沿地面铺开。做墙镜时把载体转到墙面。载体本身不可见。
2. 选载体，打开 MaterialEditor，编辑 `tom/PlanarReflectionControl`。先用宽和长盖住要反射的区域，组号例如设为 **1**。
3. 选真正的**路面物品**，到其 BSDF 材质的 **Reflections** 分类，把 `PlanarReflectionGroup` 同样设为 **1**，把 `PlanarReflectionWeight` 从 **0** 调到 **1**。先用白色遮罩和较光滑的材质确认位置，再恢复自己的湿度、粗糙度和法线。默认组 0 也可用，两边必须一致。只有载体、没有正权重的接收材质，不会出现镜像。

| 载体上的 ME 参数（省略公共前缀 Planar） | 怎么调 |
| --- | --- |
| PlaneEnabled、PlaneWidth / PlaneLength | 启用；平面宽、长（默认 10 × 10，缩放载体也会改变覆盖范围）。 |
| HeightTolerance、EdgeFade | 离开平面多高还算接收面（默认 0.05 米）；边缘过渡宽度（默认 0.25 米）。附近还有另一层楼板时不要盲目加大容差。 |
| PlaneGroup、PlanePriority | 组号匹配接收材质；一个相机同一时间只选一个合格平面。数值较高的优先，同优先级尽量维持当前平面。落选的墙镜不会借用地面的图像。 |
| Near / Far、NearFade / FarFade | 限定**镜像视点到被反射物**的距离，不是到镜面的距离。近、远默认 0，分别表示不拒绝近物、不设远限；两端的渐变带单独调节。被拒绝的部分交给后续反射。 |
| ClipBias、CaptureLayersLo / Hi | 前者是抑制穿面的裁切偏移（默认 0.01 米），不是可视距离。后两项是可见图层位掩码（低、高各 16 层），都为 65535 表示不额外排除；不熟悉图层时保持默认。 |
| ContentMode、IncludeRain | 新建平面默认包含支持的普通透明物；雨单独控制，默认关。旧场景按保存的设置显示。 |
| Adaptive、Budget、RealtimeScale、UpdateInterval | 都只影响实时预览。默认自适应、目标 6 ms、比例 0.5、每帧更新。预算不是硬上限。隔帧可能让运动倒影滞后；保持 1 最稳。 |

**只反射某一组雨：** 打开载体的 `PlanarIncludeRain`。在 ME 展开初名 **All Rain** 的材质，点材质行的**改名箭头**，选 **Rain selector** 渲染器，把材质名改成雨的场景根节点原名（例如 `Front rainfall`），应用并保存。保留 **All Rain** 表示不限定雨根。不要改载体控制材质名，也不要把载体物品改成雨的名字。改名记录的筛选与读档已实测；这组手动面板操作请在试用时确认。

### Rainline 湿路面对照

**先把水洼和沥青分开，再调倒影。** 看[材质前后对照](media/rainline/04-material.jpg)：反射系统保持不变。左侧连续水膜把路面连成一整片亮面；右侧在红环下方留下清晰的积水倒影，展柜前能看见沥青颗粒。放大右下角路灯的高光，可以看到水波。

| `RG_Road` 材质 | 本次示例设置 |
| --- | --- |
| 底层 | `Roughness` 0.65，主法线 0.85，细节法线 0.08。 |
| 水膜覆盖 | `CoatWeight` 1；用 `CoatMask` 区分洼外和洼内，灰度约 0.22 和 0.95。 |
| 水膜粗糙度 | `CoatRoughness` 0.85；`CoatRoughnessMap` 与遮罩对齐，洼外约 0.26，洼内约 0.03。**覆盖越高处越光滑**，别把两张图填反。 |
| 水波 | 沿用原水波法线，`CoatNormalScale` 从 0.02 调到 0.05，`CoatNormalBaseBlend` 0。水波来自材质，和是否让雨粒子进入镜像是两件事。 |
| 反射 | 折射率 `CoatIOR` 1.333，总强度 `ReflectionIntensity` 1.7。平面组号 1，平面和 SSR 的接受权重均为 1。 |

[0.1.1 与新版](media/rainline/01-release.jpg)两边都用了这套新材质。低机位看店面红环和白色展柜的下方：[同版开关图](media/rainline/02-switches.jpg)从左到右依次是探针和天空、加上 SSR、再加平面反射。为排除随机雨丝，这两组对照都隐藏了雨粒子。[雨夜展示图](media/rainline/03-rain-on.jpg)则保留了场景降雨。

## 不放镜面的亮面：添加 SSR

在同一物品分类添加 **Screen Space Reflection Settings**，在 ME 打开 `tom/ScreenReflectionControl`。场景没有这个物品就没有 SSR。用可接受 SSR 的亮面看一件画面里清楚可见的不透明物体；仅靠屏幕外物体不能测试 SSR。

| ME 参数 | 用途 |
| --- | --- |
| ScreenReflectionEnabled | 整个场景的 SSR 开关。 |
| ScreenReflectionLiveScale、ScreenReflectionSteps、ScreenReflectionDistance | 实时追踪比例、步数和最长距离；默认 0.5、64 步、24 米。截图和支持的录像不受这三项限制。 |
| ScreenReflectionThickness | 命中容差（默认 0.25 米）。太小可能漏物，太大可能串到物体后面。截图和录像保留此值。 |

## 接收材质：Reflections

**权重是“接受多少”，不是增亮。** 一个像素先用选中平面的可信部分，剩余交给 SSR，再交给局部探针，最后才是天空。比如平面接受一半，SSR 只能从未用的一半中取。暗探针也算有效探针。要调整体亮度，请用总强度。

| 材质参数 | 用法 |
| --- | --- |
| ReflectionsEnabled、ReflectionIntensity | 前者默认开；关掉后该材质不收这四级环境反射，但不会关闭直接灯光。后者是总强度，0–4、默认 1。 |
| PlanarReflectionWeight / Group、PlanarBaseWeight / CoatWeight | 平面权重默认 0；组号要匹配载体。底层与 Coat（水膜／清漆）可分别接受镜像。PlanarNormalDistortion 控制法线扰动，PlanarStretch 控制倒影拉长。 |
| SSRWeight、SSRBaseWeight / SSRCoatWeight | 接受 SSR 的总份额及底层／Coat 的份额，默认都是 1。 |
| ProbeWeight、SkyWeight | 接受局部探针、天空的份额，默认都是 1。任何一级设 0 都是跳过该级；跳过最后的天空，余量就没有环境反射。ProbeBlending 和 ProbeBoxProjection 分别控制探针混合和盒投影。 |
| PlanarReflectionMask | 共用一张遮罩：**R 控制平面，G 控制 SSR**。白色同时允许两者，纯红只允许平面，纯绿只允许 SSR，黑色仍可回退探针／天空。SpecularOcclusionStrength 和 SpecularHorizonStrength 作用于最终的间接高光。 |

屏幕命中和平面接收支持 `tom/BSDF`、`tom/BSDFCutout` 及这两者的 Tess 版。SSR 看不到画面外或被前景挡住的物体，也不追踪透明层；要看玻璃瓶、雨等在地面的倒影，启用平面的对应内容开关。镜像中的玻璃用探针，不再次折射场景；Feather 头发可显示为硬边。

### 想让镜子照到 TomX 角色

把反射设在镜子、地面或光亮的曲面上，不用把角色材质换成 BSDF。平面镜里的 `tom/HairX` 前发可以比主视图的软 Feather 更硬；这不等于头发漏画了。想照出 `tom/MainAlphaX` 的半透明发梢或衣料，请在平面载体上打开“包含普通透明物”。

只用 SSR 的曲面能照到屏幕上可见的不透明服装（`MainOpaqueX`）、皮肤（`SkinX`）和裁切前发（`HairX`）。它看不到半透明发梢**自身**的颜色：发梢后面有可命中的脸时，倒影会显示脸；没有可用的屏幕命中，才继续用探针、天空。实测能看到可见眼部材质（`EyeX`）的颜色，但没有验证到独立虹膜的倒影位置。需要从侧面或画面外也能稳定照到角色时，请用平面镜。

在 Crystal 的角色特写里，实时开关镜子、正常结束或取消录像后，主视图的前发和眼睛都与原帧逐像素相同。

## 截图与录像

原版 BepisPlugins Screencap 和 OfflineReShade 分支版都支持 F11、渲染截图、None / blackout / rgAlpha 及 4K/2×。录像请选择 **VideoExport → Screencap → Normal**。仅分支版支持 **Ctrl+F10 颜色＋深度导出**及 **Normal + Depth** 录像；普通截图和 Normal 录像不会逐帧导出深度。一次只装一版 Screencap。Builtin / ReShade 录像后端、360 和 3D 不在支持范围内。

每个支持的输出都重新渲染。SSR 按**实际源尺寸**全分辨率、**128 步、100 米**追踪：4K/2× 若渲染源是 7680 × 4320，SSR 也按该尺寸。平面沿用截图质量（常规镜像约封顶 4K），不使用实时预算、比例或隔帧。材质强度、遮罩、SSR 厚度和平面远近范围都保留。低档预览里没追到的远物可能在截图里出现，这是追踪范围变长，不是改了材质。高分辨率需要更多显存。

**局部黑斑**：Rainline 个别低机位开启 SSR 后，玻璃瓶或白色展台上会有黑点或黑条。有一处 4K/2× 的路面发黑，关闭 SSR 仍存在，改用同机位 4K/1× 后消失。遇到类似情况可先试原生 4K 或略微调整机位。

## 常见边缘问题

**强波纹的边缘限制：**镜像不拍摄取景框以外的物体。波纹把它们折进视野时，画面只能延展最边上的颜色；在明暗反差大的墙镜上，可能看到阶梯状色块。扰动很大或跨越遮挡边界时，倒影也可能部分退回探针。这不是旧版四边固定变淡的问题。需要更平稳的边缘时，可先调低接收材质的 **PlanarNormalDistortion（平面倒影法线扰动）**，不必改掉材质本身的波纹。提高截图分辨率不会扩大镜像视野。
