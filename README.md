# F_Easy UI Mask

[English](README_en.md) · [行为与 API](Documentation~/Reference.md) · [验证范围与开销](Documentation~/Release.md)

在 Unity UGUI 上高亮按钮、镂空图标或拦截局部点击。一个覆盖层就能为多个目标同时开洞。显示和点击读取同一份已生成的轮廓，静止时复用。

| 组件 | 适用场景 |
| --- | --- |
| `FEasyUIMask` | 沿标准 Image 的网格和 Sprite 透明度取形，支持 Simple、Sliced、Filled、Tiled、多个目标和子树 |
| `FEasyUIRectMask` | 手动框选，或用目标的外接矩形，适合不需要图片轮廓的面板 |

![示例第六步，一个遮罩同时高亮带徽章的按钮、圆环、37% 扇形和裁剪后的平铺行](Documentation~/Guide.png)

## 安装

最低 Unity 2022.3。UPM 会安装 `com.unity.ugui`。精确组件需要支持异步 RGBA32 GPU 回读。已在 Unity **2022.3.62f3c1**、Windows x64 Mono、Built-in、D3D11 验证，其他环境和团结引擎待验证。

通过 Git 安装 **3.1.0** 时，在 **Window → Package Manager → ＋ → Add package from git URL…** 中粘贴以下地址。如果刚安装 Git，请先重启 Unity Hub。

```text
https://github.com/FiveT-53/F_EasyUIMask.git#v3.1.0
```

- **本地安装**可在 **Add package from tarball…** 选择 `.tgz`，或在 **Add package from disk…** 选择干净包目录的 `package.json`。
- **升级**时，固定到 `#v3.0.0` 的项目需要改用上面的新地址。安装后可在 **Samples** 中找到 **Interactive Mask Guide**。
- 升级前备份工程。同一工程只保留一份插件，避免与 Assets 中的旧副本重复。

## 三步为圆环图标开洞

准备一个已有 `GraphicRaycaster`、`EventSystem` 和输入模块的 Canvas。圆环使用带 Sprite 的标准 `Image`。

1. 在目标上方放一个独立的 UI 空对象，添加 **F_Easy UI Mask**，将 RectTransform 拉伸到要覆盖的范围。同一 Canvas 下，可把它排在目标之后。
2. 将圆环对象拖入 **Target UI**。保留默认资源、阈值和质量，无需开启源图 Read/Write。
3. 勾选 **Invert Mask**，将 **Color** 设为半透明黑色，例如 Alpha 为 0.65。进入 Play 后自动准备。保持 **Raycast Target** 开启，待 **Ready** 后点击。圆环实体处放行，透明圆心和外围仍会拦截。

关闭 **Invert Mask** 即为正向，只覆盖并拦截图形内侧。两种模式都只在遮罩自身外框内生效。放行时，实际接收者由下层 UI、排序和射线设置决定。覆盖层不负责裁剪子 UI。

### 试用完整示例

在 Package Manager 选 **F_Easy UI Mask → Samples → Interactive Mask Guide → Import**。打开导入目录中的 `Guide.unity` 并进入 Play。示例使用 `StandaloneInputModule`，需要启用旧 Input Manager 或 Both。组件本身通过 UGUI 过滤射线。

点击圆环和圆心，观察下方显示的接收对象。用 **Next step** 依次体验换目标、三个洞口、子树排除、列表裁剪和边缘效果。最后一步用 **Fade out** 和 **Close** 比较透明与关闭的区别。[示例脚本](Samples~/Guide/GuideMaskExample.cs) 展示了如何在等待新轮廓时暂时阻止误触。

### 组合目标与调整边缘

| 想做什么 | 在 Inspector 中设置 |
| --- | --- |
| 同时高亮多个控件 | 开启 **Use Target List**，用 **Add Target UI** 加入原目标，或 **Add Source** 逐个绑定。仅列表生效，切回单目标时仍保留原设置 |
| 包含伸出按钮的徽章 | 对按钮开启 **Include Children**。可用纯 RectTransform 作根。将不需要的子节点加入 **Exclusions**，仅在该项内排除整支子树 |
| 只高亮滚动视口内的区域 | 对相应列表项开启 **Apply Clipping**。单目标用 **Apply Target Clipping**。滚动停稳后刷新 |
| 扩大洞口或缩小点击区 | 展开 **Edges**。`margin` 正值扩张、负值收缩，影响形状和命中。`strokeWidth` 与 `feather` 仅改变画面。均用屏幕像素，默认 0 |
| 调整细节与内存 | 在 **Quality** 设置 `alphaThreshold`（默认 0.5，含等号）和 `maxTextureSize`（默认 2048）。检查实际纹素尺寸，降采样可能吞掉窄缝和细线 |

取形顺序为各来源按选项裁剪、合并、调整边距、决定正反覆盖，再加描边和羽化。重复来源和重叠区域不会加深。**Last Collection** 可查收集、去重与跳过原因。

## 在脚本中换目标

将下面的 `MaskExample.cs` 挂在遮罩层级外，绑定已配置的 `mask`。布局稳定后调用 `ShowFor` 或 `ShowGroup`。`badgeToSkip` 必须是 `button` 的后代，`row` 是列表项 Image。

```csharp
using F_EasyUIMask;
using UnityEngine;

public sealed class MaskExample : MonoBehaviour
{
    [SerializeField] private FEasyUIMask mask;

    public void ShowFor(RectTransform target)
    {
        mask.useTargetList = false;
        mask.applyTargetClipping = false;
        mask.targetUI = target;
        mask.invertMask = true;
        mask.RefreshMask();
    }

    public void ShowGroup(RectTransform button, RectTransform badgeToSkip, RectTransform row)
    {
        var source = new MaskSource(button, includeChildren: true);
        source.exclusions.Add(badgeToSkip);
        mask.targets.Clear();
        mask.targets.Add(source);
        mask.targets.Add(new MaskSource(row, applyClipping: true));
        mask.useTargetList = true;
        mask.invertMask = true;
        mask.RefreshMask();
    }

    public void Hide() => mask.Close();
}
```

- **默认按需刷新**。首次启用自动准备。之后，移动、换图、修改填充、列表、裁剪或边缘参数时，等布局稳定再调用一次 `RefreshMask()`。未刷新时旧洞口可能仍在原位。编辑模式可选中遮罩并点 **Refresh Preview**。
- **等待结果**。首份轮廓就绪前和失效时，遮罩不会拦截。准备中可能仍显示上一份结果。请用 `RequestedRevision` 和 `CommittedRevision` 核对本次请求，单看 `IsReady` 不够。完整等待代码见[行为参考](Documentation~/Reference.md)。
- **实时跟随**。矩形和未开启目标裁剪的精确单目标可开启 **Real Time Update**。动画期间显示与点击可能一起滞后。列表、子树和目标裁剪按需刷新。避免每帧重复提交显式请求。
- **淡出与关闭**。`mask.CrossFadeAlpha(0f, 0.35f, true)` 复用轮廓。透明度与 `raycastTarget` 独立。`Close()` 停用整个遮罩对象及子对象，保留配置。`RefreshMask()` 可重新激活自身，不激活父级，也不启用已禁用的组件。
- **代码创建**。用 `AddComponent<FEasyUIMask>()` 时，需要通过 `ConfigureResources` 传入两个包内材质。见[创建示例](Documentation~/Reference.md)。从 Inspector 添加时自动绑定。

## 只需要矩形时

在独立 UI 对象上添加 **F_Easy UI Rect Mask**。在 **Target Area Select Mode** 选择 **UITarget** 并将目标拖入 **Target**，或选择 **Manual**，设置 **Offset (from Pivot)** 与 **Size**。点击 **Edit Area** 后在 Scene 拖动中心和边缘，按 Escape 退出。Manual 零宽或零高视为空，反向时覆盖整个外框。旋转目标使用外接矩形。

## 排查与升级

- 选中遮罩，查看 Inspector 或 `FailureReason`。资源丢失可点 **Package Resources → Restore Package Resources**。显式列表为空、缺失引用或不支持的显式目标会清空整份结果。禁用但配置有效的 Image 或空填充贡献空形状。全部为空时，反向覆盖整个外框。
- 标准 Image 的取形忽略自身颜色、顶点和 CanvasGroup 透明度。RawImage、TMP、自定义材质、网格效果和分离 Alpha 不在支持范围。目标裁剪处理标准 Mask 和 RectMask2D，不分析其他物体遮挡。
- 遮罩和目标需在同一显示器。Screen Space - Camera 和 World Space 的根 Canvas 需显式指定摄像机。摄像机输出到 RT、XR、多视角和跨裁剪面不在支持范围。
- 从 **3.0.0** 升级，旧精确实例仍只绑定原目标，列表、目标裁剪和边缘效果默认关闭。从 **2.0.0** 升级，旧矩形场景与 Prefab 保持矩形。请将操作矩形的字段、`GetComponent`、继承和其他类型引用从 `FEasyUIMask` 改为 `FEasyUIRectMask`。参见[迁移与兼容说明](Documentation~/Reference.md)。

[MIT 许可证](LICENSE) · [更新日志](CHANGELOG.md) · [维护与验证](Documentation~/Release.md)
