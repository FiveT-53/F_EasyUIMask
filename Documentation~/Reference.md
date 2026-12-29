# 行为与 API 参考 / Behavior and API reference

[中文入门](../README.md) · [English quick start](../README_en.md)

## 精确组件 FEasyUIMask / Precision component

3.1.0 沿用 `F_EasyUIMask` 命名空间，运行时程序集为 `FEasyUIMask`，编辑器程序集为 `FEasyUIMask.Editor`。精确遮罩从 3.0.0 的单个 Simple Image 扩展到四类标准 Image 及其组合。旧实例仍使用 `targetUI`，新增列表、目标裁剪和边缘效果均默认关闭。验证范围见 [Release](Release.md)。

Version 3.1.0 keeps the `F_EasyUIMask` namespace and the `FEasyUIMask` and `FEasyUIMask.Editor` assemblies. Precision masking expands from one Simple Image in 3.0.0 to all four standard Image types and combinations of them. Upgraded instances keep their single target. Lists, target clipping and edge effects default to off.

### 绑定来源 / Selecting sources

| 选择 / Selection | 行为 / Behavior |
| --- | --- |
| `useTargetList = false` | 只取 `targetUI` 自身的标准 Image。`applyTargetClipping` 默认关闭。Only the Image on the assigned object participates. Target clipping defaults to off. |
| `useTargetList = true` | 仅用 `targets`，保留原 `targetUI`。每次刷新重新遍历所选来源。Only the list contributes. Switching back restores the single binding. |
| `new MaskSource(target)` | 默认绑定自身。可独立指定 `includeChildren` 和 `applyClipping`。Both flags default to false and apply per entry. |
| `includeChildren = true` | 收集根及后代，可用纯 RectTransform 作根。`exclusions` 中每个后代及其子树只从该项剔除。Collect the root and descendants, including nested canvases. Exclusions affect only this entry. |

- `MaskSource` 是可序列化的类，公开 `RectTransform target`、`bool includeChildren`、`bool applyClipping`、`List<RectTransform> exclusions`。支持无参构造和 `MaskSource(RectTransform target, bool includeChildren = false, bool applyClipping = false)`。列表增删或替换后请刷新。
- 自动收集跨嵌套 Canvas。跳过插件遮罩与辅助对象所在的分支、隐藏的模板图形、RawImage、文字和派生 Graphic。普通容器和跳过的非插件 Graphic 仍可向下遍历。不会沿其他遮罩的引用递归。`SourceReport` 是最近一次收集的只读视图，列出参与、禁用、重复、排除、跳过的原因。相同 Image 和相同裁剪选择只取一次。不同裁剪策略各自贡献，未裁剪的来源可能填回另一项被裁掉的部分。
- 自动收集到的标准 Image 仍需通过资源和投影验证。子树中没有可收集的 Image 可以是有效空。显式列表为空、条目丢失、排除引用为空或不在根的后代中、显式绑定不受支持的目标、缺少 Sprite 或材质不符，都会使整份结果失效。仅在 `includeChildren` 开启时使用排除列表。

`MaskSource` is a serializable class with a parameterless constructor and the constructor shown above. Add, replace or remove entries and refresh. A subtree can start at a container. Collection skips plugin branches, hidden stencil graphics and unsupported Graphic types, and never follows another overlay's references. `SourceReport` describes the latest traversal. A given Image and clipping choice contributes once. A second, unclipped source can add back pixels removed by a clipped source. Collected standard Images still need valid resources and projections. A subtree with no eligible Images can be empty. An empty explicit list, missing entry, invalid subtree exclusion, unsupported explicit target or invalid Image fails the whole request.

### 网格与透明度 / Mesh and alpha

取 Canvas 重建后的标准 `UnityEngine.UI.Image` 网格、UV0 和当前 Sprite 纹理，用 GPU 采样，保留透视插值。无需开启 Read/Write。采样 Alpha ≥ `alphaThreshold` 才计入，默认 0.5。忽略目标 Image 颜色、顶点 Alpha、CanvasGroup Alpha 和目标自身的点击设置。

| 类型 / Image type | 取形依据 / Contour |
| --- | --- |
| Simple | 实际四边形或 Sprite Mesh，支持 Preserve Aspect、凹形与孔洞。Generated quad or Sprite Mesh, including aspect preservation and holes. |
| Sliced | 跟随九宫格边框调整、中心开关和无 Border 时的回退。Uses UGUI's border adjustment, center flag and borderless fallback. |
| Filled | 取当前填充量、所有合法方法和起点、径向方向。实测引擎在 `fillAmount < 0.001` 生成空网格。Uses the current fill, method, origin and direction. Very small fills can be empty. |
| Tiled | 保留图集分块、重复 UV 和末块裁切。遵循 UGUI 的顶点上限调整。无 Border 且关闭 Fill Center 时为空。Preserves atlas tiles, repeating UVs and partial tiles. UGUI can increase tile sizes. A borderless tile with its center off is empty. |

采样沿用实际纹理的过滤、Wrap 和图集 UV。压缩、缩放、纹理边缘和图集留白都会影响临界像素。换图或图集重绑定后，按刷新规则采集当前网格。没有专门适配分离 Alpha、Image 派生类、自定义材质或 `IMeshModifier`（包括 Outline、Shadow）。RawImage、TMP 不提供本组件的轮廓。

The GPU samples the current Sprite via the rebuilt Image mesh and UV0, including perspective interpolation. Source Read/Write is unnecessary. Texture alpha at or above the threshold contributes. Target tint, vertex and CanvasGroup alpha and target raycast settings do not enter this test. Filtering, wrapping, atlas padding, compression and downsampling can change boundary pixels. Refresh after a sprite swap or atlas binding as described below. Split alpha, Image subclasses, custom materials and mesh modifiers are unsupported.

### 目标裁剪与自身裁剪 / Two clipping paths

1. **目标来源**默认忽略祖先裁剪。显式开启后按 UGUI 的排序根、`maskable` 和实际 CanvasRenderer 裁剪状态取有效祖先。RectMask2D 相交时计入 padding，按实际矩形裁剪的 softness 计算两轴覆盖率乘积。软裁剪阈值为 128/255，硬裁剪为 0.5，和目标纹理 Alpha 阈值分别判定。直接切换 `maskable` 后，UGUI 可能保留已注册的矩形裁剪，直到重新计算裁剪或换父级。
2. **目标的模板链**使用独立深度模板附件重绘标准 Mask 和 Image，支持隐藏模板和嵌套，最多八级。模板可以使用无 Sprite 的白色 Image。模板测试使用纹理 Alpha、模板图形和继承透明度及矩形裁剪的乘积，阈值为 0.001。启用裁剪时，明确选择的隐藏模板图形自身贡献空。不会检测兄弟对象或三维物体遮挡。
3. **遮罩自身**由 UGUI 独立应用自身祖先的 Stencil、RectMask2D、softness 和射线过滤。视觉软边不改写祖先的点击判定。组合作用时，先提取被选来源的轮廓，再由遮罩所在层级裁剪整个覆盖层。

Target ancestor clipping is opt-in. It respects the sorting root, maskability and effective renderer state. Intersected RectMask2Ds use padding and the renderer's softness, with a coverage threshold of 128/255 for soft clipping and 0.5 otherwise, independent of the source alpha threshold. Recalculate clipping if a maskability change leaves an old rectangle registered in UGUI. Up to eight nested standard Masks with Image graphics are rebuilt in a private stencil buffer. Their alpha test uses 0.001 after tint, inherited opacity and rectangle clipping. A hidden Mask can clip descendants without contributing its own visible graphic. Occlusion by other objects is outside scope. The overlay's own ancestors separately apply UGUI stencil, rectangle clipping, softness and their normal raycast rules.

### 轮廓、装饰与点击 / Shape, appearance and hits

每项取形并按选项裁剪后做并集。合并结果先调整边距，再按模式选择覆盖区并绘制装饰。外扩和内缩保留必要的外框附近采样空间，最终输出限于自身 RectTransform。下表假定 `raycastTarget` 为真，且不受其他 UI 过滤。

| 状态 / State | 正向 / Forward | 反向 / Inverted |
| --- | --- | --- |
| 有效轮廓 / Valid | 形状内，含边界 / Inside including boundary | 外框内的形状外部 / Outside the shape within the host |
| 有效空 / Valid empty | 无 / None | 整个外框 / Whole host |
| 首次准备中、无效或外框外 / First preparation, invalid or outside host | 无 / None | 无 / None |
| 等待普通变化 / Ordinary update pending | 旧的完整结果 / Previous snapshot | 旧的完整结果 / Previous snapshot |

禁用但配置正确、全透明、空填充、空平铺、完全裁掉或最终与外框无交集的来源贡献空。无效配置清空显示与命中并保留宿主。洞口放行只表示本遮罩不拦截。`raycastTarget = false` 让 UGUI 跳过该 Graphic，此时过滤器作为祖先不限制后代。`color.a` 与 `CrossFadeAlpha` 变化复用当前轮廓。淡出不会自动关闭或停止拦截。

`margin` 使用屏幕像素。正值扩大目标形状和反向洞口，负值收缩它们。可以合并邻近区域、闭合孔洞或把细线缩至空。`strokeWidth` 和 `feather` 为以调整后边界为中心的总宽度。羽化线性改变填充覆盖率，反向时翻转填充。`strokeColor.a` 控制描边不透明度，遮罩透明度影响填充和描边。描边与羽化都不扩大点击区。

The union is evaluated before applying the margin. Positive values grow the target shape and inverted hole. Negative values erode them. Nearby shapes may merge, holes may close and thin features may disappear. Stroke and feather are centered on the adjusted boundary and affect appearance only. Inversion flips fill coverage. Overlay alpha scales both fill and stroke. Fading leaves the object and its raycast setting intact. Disabled but valid, transparent, fully clipped, empty or out-of-bounds sources can yield a valid empty shape. Invalid input clears both outputs without closing the host. A pass-through never guarantees a specific receiver.

离散规则如下。`p` 为每纹素的屏幕像素长度。到最近异类纹素中心的距离为 `r` 个纹素，在搜索半径内，形状内取 `d = (r - 0.5) * p`，外部取相反数。`d + margin >= 0` 的位置保留。对调整后的结果重算距离。非零羽化宽度对应 `saturate(0.5 + d / feather)`，非零描边宽度对应 `saturate(0.5 + (strokeWidth / 2 - abs(d)) / p)`。零宽关闭相应效果。命中读取最终 R ≥ 128 的几何区域。纹素共享边线和角点归形状，CPU/GPU 在 0.0005 纹素容差内取相邻最大覆盖。

For the formulas above, `p` is the screen-pixel pitch and `r` is the distance to the nearest opposite texel center within the bounded search. Signed distance `d` is positive inside. Margin is applied once, then distances are recomputed for stroke and feather. CPU hits use the resulting binary red channel. Adjacent closed texels share edges and corners with a 0.0005-texel tolerance on both CPU and GPU.

### 公共 API / Public API

| 字段 / Field | 默认与含义 / Default and meaning |
| --- | --- |
| `RectTransform targetUI` | null，单目标 / Single binding |
| `bool applyTargetClipping` | false，单目标的祖先裁剪 / Clip the single target |
| `bool useTargetList` · `List<MaskSource> targets` | false，空列表 / Empty list, disabled |
| `bool realTimeUpdate` | false，仅用于不取祖先裁剪的单目标 / Live tracking for a single source without target clipping |
| `bool invertMask` | false，开启时镂空 / Invert to cut holes |
| `float alphaThreshold` | 0.5，有效范围 [0.001, 1] / Inclusive threshold |
| `int maxTextureSize` | 2048，限制到 [16, min(2048, 设备上限)] / Clamped to device and package limits |
| `float margin` | 0，范围 [−128, 128] 屏幕像素 / Signed screen pixels |
| `float strokeWidth` · `float feather` | 0，范围 [0, 128] 屏幕像素 / Total width in screen pixels |
| `Color strokeColor` | 白色 / White |
| `color` · `raycastTarget` · `maskable` | 沿用 UGUI Graphic 与 MaskableGraphic / Standard UGUI properties |

| 只读属性 / Read-only property | 用途 / Meaning |
| --- | --- |
| `bool IsReady` | 有完整快照，等待下一份时仍可能为真 / A snapshot exists, possibly the previous one |
| `bool IsPreparing` | 有待处理请求、重建重试或回读 / Queued work, mesh retry or pending readback |
| `uint RequestedRevision` | 显式请求序号，自动更新沿用上次序号 / Explicit request number retained by automatic updates |
| `uint CommittedRevision` | 当前提交对应的请求序号，无结果时为 0 / Request number of the active snapshot, 0 when absent |
| `string FailureReason` | 最近的失败说明，成功提交采样请求后清除 / Last failure, cleared on successful submission |
| `IReadOnlyList<string> SourceReport` | 最近列表收集记录，后续收集会替换内容 / Latest list traversal, reused on refresh |
| `Vector2 EffectiveTexelSize` | 已提交纹素的屏幕像素宽高，无结果时为零 / Screen pixels per committed texel, zero when absent |

| 方法 / Method | 契约 / Contract |
| --- | --- |
| `Init()` | 为活动播放实例准备资源，可重复调用，无需已有 Canvas / Optional and idempotent, no activation |
| `ConfigureResources(Material extraction, Material coverage)` | 设置两个包内模板，撤销旧状态并请求重采样 / Supply both package templates and invalidate previous state |
| `RefreshMask()` | 播放时提交请求，可激活自身，不激活父级或启用组件 / Queue a fresh sample in play mode, activating only this object if necessary |
| `Close()` | 清空结果并停用整个宿主，保留配置 / Clear state and deactivate the whole host, retaining configuration |
| `IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)` | UGUI 射线过滤回调，参数使用对应的事件摄像机，Overlay 传 null / Raycast filter, use the event camera or null for Overlay |

### 刷新与等待 / Refresh and readiness

首次启用自动准备，自动提交可能使用序号 0。显式请求会增加 `RequestedRevision`，同帧多次请求可合并。自动更新不会产生新的显式序号。编辑器主动刷新预览也会递增序号。请把请求号作为同一实例、同一业务步骤内的凭据，不跨重载保存。下面的方法可放到独立控制器上，在布局或滚动结束后调用 `StartCoroutine(RefreshStep(mask))`。需要全程防误触时，用额外的输入层守住等待和失效阶段，见[完整示例](../Samples~/Guide/GuideMaskExample.cs)。

First enable prepares the shape automatically and can commit revision zero. Explicit requests increment the revision. Multiple calls in one frame may coalesce. Automatic updates retain the latest number. A forced editor preview also increments it. Treat the number as local to this instance and step. After layout settles, run this coroutine from a separate controller. Keep an independent input guard if clicks must be blocked before readiness or during failures.

```csharp
private System.Collections.IEnumerator RefreshStep(F_EasyUIMask.FEasyUIMask mask)
{
    mask.RefreshMask();
    uint request = mask.RequestedRevision;
    while (mask != null && mask.RequestedRevision == request && mask.IsPreparing)
        yield return null;

    if (mask == null || mask.RequestedRevision != request) yield break;
    if (!mask.IsReady || mask.CommittedRevision != request)
    {
        UnityEngine.Debug.LogWarning(mask.FailureReason ?? "Mask request interrupted");
        yield break;
    }
    // This request is visible. Release the step's input guard here.
}
```

- 轮廓在 LateUpdate 准备，等待 Canvas 重建，读取每个来源当次布局。重建期间输入变化时有限重试，新增请求保留。一次只有一份回读在途。投影、外框、正反模式、GPU 输出和 CPU 字节一起提交。新显式请求会取代旧请求。不要在每帧显式刷新，否则可能持续替换待提交的结果。
- 实时关闭时，普通目标变动等待显式或结构刷新。换图、滚动、改层级或裁剪链、列表、边缘参数后，应等布局稳定再刷新。显式请求会对同引用纹理重新采样。切换来源模式或裁剪选项后也应刷新。
- 开启 `realTimeUpdate` 后，仅单目标且 `applyTargetClipping` 关闭时检查输入状态、目标变换、网格和材质脏通知、图集注册与填充属性。连续动画期间显示和点击允许一起滞后。无法检测的外部纹理写入仍需显式刷新。列表和目标裁剪保留开关值，按需刷新。
- 宿主变换、尺寸、Canvas 或观察投影失效时，撤销旧映射并请求重新准备。关闭、销毁、过期请求和准备中丢失的绑定不能重新提交旧快照。修复配置后可显式刷新。活动 RT 丢失时清空相应命中并请求恢复。无法创建 RT、缺少硬件能力或回读失败时检查 `FailureReason`。

Preparation runs in LateUpdate after requesting a Canvas rebuild. Re-entrant requests survive. A changing mesh can be retried a limited number of times. One readback can be in flight. Projection, bounds, mode, GPU result and CPU bytes commit together. A newer explicit request supersedes an older one. Requesting every frame can prevent a pending result from committing.

Refresh after layout, list, clipping, edge or source changes, even when reusing a texture reference. Live tracking observes single-target input, transform, dirty notifications, fill and atlas registration when target clipping is off. Rendering and hits may lag together. External texture writes can require an explicit refresh. Lists and target clipping are on demand. Host and projection changes invalidate the old mapping. Close, destruction, superseded requests and lost bindings prevent stale commits. Restore invalid configuration and refresh. Lost active RTs also withdraw hit data and request recovery.

### 运行时创建 / Creating a mask at runtime

从 Inspector 添加时，脚本的默认引用提供 `Runtime/PrecisionAlphaExtraction.mat` 和 `Runtime/PrecisionCoverage.mat`。丢失时使用 **Package Resources → Restore Package Resources**。在播放中直接添加组件时，由调用脚本的序列化字段保存这两个资源，使 Player 构建包含相应 Shader。在独立控制器中加入以下代码，将 `host` 设为 Canvas 下无其他 Graphic 的覆盖层。

Adding the component in the Inspector uses the script's default material references. Restore missing references with **Package Resources → Restore Package Resources**. For runtime creation, assign the two package assets to serialized fields on a controller so their shaders are referenced by the build. Pass an empty overlay RectTransform under a Canvas, with no other Graphic.

```csharp
[UnityEngine.SerializeField] private UnityEngine.Material extraction; // PrecisionAlphaExtraction.mat
[UnityEngine.SerializeField] private UnityEngine.Material coverage;   // PrecisionCoverage.mat

private F_EasyUIMask.FEasyUIMask CreateMask(UnityEngine.RectTransform host,
                                             UnityEngine.RectTransform target)
{
    var mask = host.gameObject.AddComponent<F_EasyUIMask.FEasyUIMask>();
    mask.ConfigureResources(extraction, coverage);
    mask.targetUI = target;
    mask.invertMask = true;
    mask.color = new UnityEngine.Color(0, 0, 0, 0.65f);
    mask.RefreshMask();
    return mask;
}
```

### 投影、预览与成本 / Projection, previews and costs

- 同一显示器内可使用不同父级、Canvas、CanvasScaler 与视口。支持 Overlay，以及明确设置根 Canvas `worldCamera` 的 Camera 和 World Space。旋转、镜像、非等比缩放和透视按当前投影计算。使用稳定的宿主和观察摄像机。跨显示器、摄像机输出到 RT、XR、同时适配多视角、跨摄像机裁剪面均超出支持范围。内部遮罩 RT 和摄像机输出是两件事。
- 选中单个活动对象可看 Scene、Game 和 Prefab Stage 预览。切换 Inspector 不要求重采样。`OnValidate` 只排队，主线程更新临时资源。预览不激活宿主、跨 Stage 取形或保存临时资源到资产。退出选择、切换阶段、禁用、销毁、重载和退出时清理。普通关闭立即撤销结果，在途资源等回调结束后释放。重载或退出可能等待 GPU。
- 对每个实例，按所有来源的合并屏幕区域分配线性 RGBA32 纹理，使用 Point、Clamp 和保护边，无 mipmap 或 MSAA。尺寸达到上限时同时放大两轴纹素步长。距离很远的小目标也可能占用很大区域。双槽满 2048² 时，颜色纹理和 CPU 字节共约 64 MiB。模板、临时边缘纹理、Mesh 和驱动开销另计。详见[实测数据](Release.md)。
- 点击只读当前 CPU 快照。正常刷新使用异步 GPU 回读。没有固定帧延迟或无限精度承诺。优先缩小目标分布和遮罩外框。降低 `maxTextureSize` 后，检查细线、孔洞、末块和 `EffectiveTexelSize`。若设备缺少所需格式、异步回读或 8 位模板支持，请调整目标裁剪或改用矩形组件。忽略目标裁剪时，完全被剔除的 Image 可通过标准 UGUI 网格生成方法重建到私有缓冲，当前仅在所列 Mono 环境验证。

Use one display and a stable host and observer. Overlay, different CanvasScalers and viewports, rotation, mirroring, nonuniform scale and perspective are supported within that scope. Camera and World Space root canvases need an explicit `worldCamera`. Camera output to RT, XR, multiple observers, cross-display projection and clipping-plane crossings are outside scope.

Select one active object for Scene, Game or Prefab Stage preview. A main-thread queue maintains transient resources across Inspector replacements. Leaving the selection, stage or object releases them without activating business objects or persisting temporary assets. In-flight resources survive until their callback. Teardown can wait for the GPU.

Each instance uses the combined projected region with a guard border, linear RGBA32, Point/Clamp, no mipmaps or MSAA and a shared downsampling pitch. Two full 2048² slots use about 64 MiB for color and CPU copies before stencil, effect scratch, mesh and driver costs. Widely separated targets can be expensive. Check narrow features and committed texel size after lowering quality. Clicks read committed CPU data only. Refresh is asynchronous with no fixed latency guarantee. Check device capabilities and `FailureReason`. Target Mask clipping requires an 8-bit stencil. Rebuilding a fully culled Image when target clipping is ignored uses UGUI's mesh generation method on a private buffer, verified only on the Mono configuration listed in [Release](Release.md).

### P1 组件迁移 / Component migration

旧 `Runtime/FEasyUIMask.cs` 的 GUID 随文件移动到 `FEasyUIRectMask.cs`，原矩形字段名、类型、枚举值和 helper owner 字段名保留，owner 的类型改为矩形组件。新精确组件使用与旧矩形不同的脚本 GUID，不按旧场景实验字段自动转换。从 v2.0.0 导入的场景、Prefab、Variant、对象引用、owner、UnityEvent 和显式迁移类型后的消费脚本夹具已通过 32 项检查，原始 RuntimeOnly UnityEvent 在真实 Play Mode 下另通过 9 项调用检查，不能替代任意业务工程迁移审计。

```csharp
// Old rectangle consumer -> P1 rectangle consumer
[SerializeField] private F_EasyUIMask.FEasyUIRectMask rectangle;
void ShowRectangle(RectTransform target)
{
    rectangle.areaSelectMode = F_EasyUIMask.FEasyUIRectMask.AreaSelectMode.UITarget;
    rectangle.targetUI = target;
    rectangle.RefreshMask();
}
```

审计 `FEasyUIMask` 字段、方法参数、GetComponent/泛型参数、继承、反射字符串和程序集限定类型名。共用的 targetUI/RefreshMask 等调用仍可能编译，但会指向不同形状语义。必须按用途选择组件，不宣称无损源码兼容。P0 场景随旧 GUID 成为矩形组件，需要精确功能时在测试副本中显式添加新组件并迁移目标/阈值/质量及资源，不批量改写业务资产。

The original script GUID moves with the rectangle component. Audit fields, arguments, GetComponent/generics, inheritance and reflection names. Shared member names may still compile while changing semantics. Representative v2.0.0 scene/Prefab/variant/reference/UnityEvent/owner fixtures passed after explicitly migrating consumer types; arbitrary business consumers still require an audit. P0 scenes become rectangle instances through their old script reference; precision requires explicit new components in test copies.

## 矩形组件 FEasyUIRectMask：区域与交互规则

目标原始矩形为 T，本体当前 RectTransform 外框为 O，绘制和命中共用交集 I = O ∩ T；裁剪结果不覆盖原始 T。

| 状态 | 正向覆盖/拦截 | 反向覆盖/拦截 |
| --- | --- | --- |
| 普通交集 | I | O 中除去 I 的部分 |
| 无交集或 Manual 零尺寸 | 空 | 整个 O |
| 目标覆盖整个外框 | 整个 O | 空 |
| 无效投影、缺少配置或无效外框 | 空 | 空 |

以上拦截以 `raycastTarget=true` 为前提。目标边界归入交集，反向洞口边界放行；外框外始终不拦截。关闭 `raycastTarget` 只使本 Graphic 不作为射线目标，不保证其他 UI 或子节点也能穿透。透明度与射线开关独立。

Manual 的负尺寸逐轴钳制为零，不回写公开字段；零尺寸是有效空目标。NaN、Infinity 和溢出使状态失效。UITarget 零面积或不可逆变换视为无效，区别于 Manual 有效空目标。

UITarget 将目标自身世界四角经两端根 Canvas 投影，得到遮罩局部轴对齐包围矩形。旋转、镜像和透视可能产生矩形空白区；不按透明像素、子节点或上级 Mask 的可见部分收缩。

支持同显示器的不同父节点、Canvas、CanvasScaler 和摄像机 viewport。World Space 仅按明确指定的观察摄像机对齐；不支持跨显示器、RenderTexture、立体摄像机、多观察视角同时对齐或跨近远裁剪面的目标。不承诺识别所有自定义渲染合成拓扑。Manual 本地计算不要求摄像机。

## 公共字段与方法

| 字段 | 类型 | 含义 |
| --- | --- | --- |
| `areaSelectMode` | `AreaSelectMode` | `Manual` 或 `UITarget` |
| `realTimeUpdate` | `bool` | 激活且启用时逐帧检查变化 |
| `invertMask` | `bool` | false 正向，true 反向 |
| `targetOffset` | `Vector2` | 相对遮罩 Pivot 的目标中心 |
| `targetSize` | `Vector2` | 遮罩本地单位的宽高 |
| `targetUI` | `RectTransform` | 跟随目标 |

| 方法 | 契约 |
| --- | --- |
| `Init()` | 幂等准备运行时资源，不显示或关闭，不要求已有 Canvas；通常无需主动调用 |
| `RefreshMask()` | 提交当前区域和模式，可激活自身，但不激活父节点或启用组件；强制请求顶点重建 |
| `Close()` | 失效并停用整个 GameObject，影响同物体组件和子层级；重复调用安全，不清空配置 |

实时关闭时，直接赋值字段保留上一份已提交区域与模式，直到显式刷新或结构变化触发新刷新。实时开启时仅在自定义状态变化后置脏。实际显示在正常 Canvas 重建阶段生效；不承诺函数返回前完成渲染或复杂自动布局同帧零延迟。依赖自动布局的调用方应在布局完成后刷新。

失败检测只失效本组件显示和命中，不关闭宿主。实时开启时持续尝试恢复；关闭时一次请求无论成败都会消费，等待显式刷新或启用、父节点、Canvas 结构变化的新请求。主动 Close 后不会自行重新激活。

## 编辑器与辅助对象

Inspector、手柄、重新选择及 Undo/Redo 共用主线程去重刷新队列。只有单个活动选择处于 Manual / Edit Area 时才注册编辑输入；Escape 退出，Alt/View 保持导航，暂不支持多对象编辑。

`Refresh Preview` 不激活对象或启用组件。编辑模式及 Prefab Stage 仅更新非序列化缓存，不创建辅助对象、不修改持久资产；跨 Stage 目标拒绝预览。播放场景实例走不激活宿主的运行时入口。编辑模式实时检查仅适用于当前选中遮罩；关闭实时更新后，移动目标或摄像机需手动刷新预览。不进行全场景自动预览。

运行时 `TargetArea` 由序列化 owner 标记识别，域重载后按归属恢复。同名用户对象不认领、不迁移、不删除。辅助对象被移走、添加子节点或额外组件时保留并提示；仅清理直接属于本遮罩且无用户内容的区域。显示和点击不依赖辅助对象。

## 迁移

- Awake / Init 不再自动隐藏宿主；依赖初始隐藏时将 GameObject 设为 inactive。
- 非中心 Pivot 的 Manual 偏移改为相对 Pivot。要保留旧运行时中心，使用 `newOffset = oldOffset + mask.rectTransform.rect.center`；不自动批量迁移。
- 实时关闭时，赋值后调用 RefreshMask 提交完整区域和模式。失败不再关闭整个宿主。


---

## Rectangle component FEasyUIRectMask: geometry and interaction

Let T be the original target rectangle, O the current mask RectTransform, and I = O ∩ T. Rendering and hit testing share I without overwriting T.

| State | Forward coverage / blocking | Inverted coverage / blocking |
| --- | --- | --- |
| Ordinary intersection | I | O excluding I |
| No intersection or zero-size Manual target | Empty | All O |
| Target covers the outer rect | All O | Empty |
| Invalid projection, missing configuration or unusable outer rect | Empty | Empty |

Blocking assumes `raycastTarget=true`. Target boundaries belong to the intersection and pass through in inverted mode. Points outside O never hit. Disabling `raycastTarget` removes this Graphic as a target without guaranteeing that other UI or descendants pass through. Alpha and raycast participation are independent.

Manual negative size components clamp to zero without rewriting fields; zero is a valid empty target. NaN, Infinity and overflow invalidate the state. A zero-area or non-invertible UITarget is invalid, unlike a valid empty Manual target.

UITarget projects its own four world corners through the two root Canvas configurations into a mask-local axis-aligned bounding rectangle. Rotation, mirroring and perspective can leave rectangular empty corners; transparency, children and ancestor Mask visibility do not shrink the target.

Different parents, canvases, CanvasScalers and camera viewports on the same display are supported. World Space uses the explicitly chosen observer. Cross-display projection, RenderTexture output, stereo cameras, simultaneous multi-view alignment and targets crossing camera clipping planes are unsupported. Not every custom rendering/compositing topology can be detected. Manual local calculations do not require a camera.

## Public fields and methods

| Field | Type | Meaning |
| --- | --- | --- |
| `areaSelectMode` | `AreaSelectMode` | `Manual` or `UITarget` |
| `realTimeUpdate` | `bool` | Check changes each frame while active and enabled |
| `invertMask` | `bool` | false for forward, true for inverted |
| `targetOffset` | `Vector2` | Target center relative to the mask pivot |
| `targetSize` | `Vector2` | Width and height in mask-local UI units |
| `targetUI` | `RectTransform` | Followed target |

| Method | Contract |
| --- | --- |
| `Init()` | Idempotently prepares runtime resources without showing or hiding; a Canvas is not required yet; normally optional |
| `RefreshMask()` | Commits current bounds and mode, may activate this GameObject, never activates its parent or enables the component, and forces a vertex rebuild request |
| `Close()` | Invalidates and deactivates the whole GameObject, affecting its components and descendants; repeatable without clearing configuration |

With real-time updates disabled, assignments retain the previous complete state until an explicit refresh or structural event requests another refresh. Real-time updates dirty vertices only when custom state changes. Rendering takes effect during normal Canvas rebuilding, not synchronously before the call returns. Complex layout has no same-frame zero-delay guarantee; refresh after layout completes when needed.

Detected failure clears only this component's rendering and hit state, leaving the host active. Real-time mode keeps attempting recovery. Otherwise each request is consumed regardless of success and waits for an explicit refresh or another enable/parent/Canvas hierarchy event. A deliberately closed object never reactivates itself.

## Editor and helpers

Inspector, handles, reselection and Undo/Redo share a coalesced main-thread queue. Only a single active selection in Manual / Edit Area captures editing input. Escape exits; Alt/View navigation remains available. Multi-object area editing is not supported.

`Refresh Preview` never activates objects or enables components. Edit Mode and Prefab Stage update only nonserialized caches, without creating helpers or modifying persistent assets; cross-stage targets are rejected. Playing scene instances use the runtime path without activation. Edit-mode real-time checking applies only to the selected mask. With it disabled, refresh manually after moving a target or camera. There is no automatic whole-scene preview.

Runtime `TargetArea` helpers use serialized owner markers for recovery after domain reloads. Same-name user objects are never claimed, migrated or deleted. Moved helpers or those containing user children or extra components are preserved with a warning. Cleanup touches only directly owned areas without user content. Rendering and hit testing do not depend on helpers.

## Migration

- Awake / Init no longer hide the host automatically. Initialize the GameObject as inactive when it must start hidden.
- Manual offsets now use the mask pivot. Preserve an old non-center-pivot runtime center with `newOffset = oldOffset + mask.rectTransform.rect.center`. No bulk migration occurs.
- With real-time updates disabled, call RefreshMask after assignments to commit complete bounds and mode. Configuration failure no longer deactivates the host.
