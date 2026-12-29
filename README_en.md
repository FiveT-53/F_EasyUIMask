# F_Easy UI Mask

[中文](README.md) · [Behavior and API](Documentation~/Reference.md) · [Verification and costs](Documentation~/Release.md)

Highlight buttons, cut holes around icons or block selected clicks in Unity UGUI. A single overlay can follow the outlines of several targets. Rendering and raycasts share one committed shape and reuse it while the UI is still.

| Component | Use it for |
| --- | --- |
| `FEasyUIMask` | Sprite alpha and mesh contours of standard Simple, Sliced, Filled and Tiled Images, including lists and subtrees |
| `FEasyUIRectMask` | A lightweight rectangle drawn by hand or fitted to the bounds of a target |

![Step six highlights a button with a badge, a ring, a 37% sector and a clipped row of tiles using one overlay](Documentation~/Guide.png)

## Installation

Requires Unity 2022.3 or later. UPM installs `com.unity.ugui`. Precision masks need asynchronous RGBA32 GPU readback. Tested on Unity **2022.3.62f3c1**, Windows x64 Mono, Built-in and D3D11. Other configurations and Tuanjie remain unverified.

- **Development candidate described here.** In **Window → Package Manager → ＋ → Add package from tarball…**, select the candidate `.tgz`. Alternatively, use **Add package from disk…** with `package.json` from a clean copy of the package. This unpublished candidate still reports version 3.0.0. Look for **Interactive Mask Guide** under **Samples**.
- **Published v3.0.0.** This release includes the rectangle component and precision masking for one Simple Image. To use it, install Git, restart Unity Hub and enter `https://github.com/FiveT-53/F_EasyUIMask.git#v3.0.0` in **Add package from git URL…**.
- Back up the project before upgrading. Keep a single copy of the plugin to avoid duplicate assemblies in Assets.

## Cut out a ring in three steps

Start with a Canvas that has a `GraphicRaycaster`, an `EventSystem` and an input module in the scene. Use a standard `Image` with a ring-shaped Sprite.

1. Place a separate empty UI object above your targets. Add **F_Easy UI Mask** and stretch its RectTransform over the area to cover. Within the same Canvas, place it after the targets in sibling order.
2. Drag the ring object into **Target UI**. Keep the default resources, threshold and quality. The source texture can keep Read/Write disabled.
3. Enable **Invert Mask** and choose a translucent black **Color**, for example with alpha 0.65. Enter Play mode. Preparation starts automatically. Leave **Raycast Target** on and wait for **Ready**. Clicks pass through the solid ring. The overlay catches clicks in its transparent center and around it.

Turn **Invert Mask** off to cover and block only the shape. Both modes work inside the overlay's own bounds. When a click passes through, other UI, sorting and raycast settings decide the recipient. The overlay does not clip its children.

### Run the sample

Choose **F_Easy UI Mask → Samples → Interactive Mask Guide → Import** in Package Manager. Open the imported `Guide.unity` and enter Play mode. The scene uses `StandaloneInputModule` and requires the legacy Input Manager or Both. The plugin filters raycasts through UGUI.

Click the ring and its center and check the receiver shown below the board. Use **Next step** to switch targets, open three holes, exclude a child, clip a row and add edge effects. On the last step compare **Fade out** with **Close**. The [sample script](Samples~/Guide/GuideMaskExample.cs) also shows how to guard input while waiting for a new shape.

### Combine targets and adjust edges

| Goal | Inspector settings |
| --- | --- |
| Highlight several controls | Turn on **Use Target List**. Use **Add Target UI** to include the original target or **Add Source** for each new one. Only the list participates. Switch back to restore the single binding |
| Include a badge extending past a button | Select **Include Children** on the button. A plain RectTransform can also be the root. Each **Exclusions** entry removes a branch from that source only |
| Follow the visible part of a row | Enable **Apply Clipping** on that source, or **Apply Target Clipping** for a single target. Refresh after scrolling settles |
| Expand a hole or shrink a hit area | Under **Edges**, positive `margin` expands the shape and negative values shrink it. `strokeWidth` and `feather` affect appearance only. All use screen pixels and default to 0 |
| Balance detail and memory | Under **Quality**, set `alphaThreshold` (inclusive, default 0.5) and `maxTextureSize` (default 2048). Check the committed texel size. Downsampling can remove narrow gaps and thin lines |

The mask clips each source as requested, takes the union, applies the margin, selects forward or inverted coverage and draws the stroke and feather. Duplicates and overlaps do not increase opacity. Expand **Last Collection** to review included, duplicate and skipped nodes.

## Switch targets from a script

Attach `MaskExample.cs` to a separate object outside the overlay hierarchy. Assign a configured `mask`. Call `ShowFor` or `ShowGroup` once layout settles. Pass a descendant of `button` as `badgeToSkip` and the row's Image transform as `row`.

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

- **On demand by default.** First enable prepares the shape. After motion, sprite swaps, fill changes, list changes, clipping or edge edits, call `RefreshMask()` once when layout is stable. Until then a hole can stay at the old position. Select the overlay and click **Refresh Preview** in Edit mode.
- **Wait for the current request.** The mask does not block input before its first commit or while invalid. A previous snapshot can still be visible during preparation. Check `RequestedRevision` and `CommittedRevision` along with `IsReady`. See the [wait example](Documentation~/Reference.md).
- **Live tracking.** Use **Real Time Update** on rectangles and on single precision targets with target clipping off. Display and hits can lag behind animation together. Refresh lists, subtrees and target clipping on demand. Avoid explicit requests on every frame.
- **Fade and close.** `mask.CrossFadeAlpha(0f, 0.35f, true)` reuses the contour. Alpha is independent of `raycastTarget`. `Close()` deactivates the whole overlay object and its children while retaining configuration. `RefreshMask()` can activate the object itself. It leaves inactive parents and disabled components alone.
- **Runtime creation.** With `AddComponent<FEasyUIMask>()`, pass the two package materials to `ConfigureResources` as shown in the [creation example](Documentation~/Reference.md). Adding the component in the Inspector assigns the defaults automatically.

## For a rectangular mask

Add **F_Easy UI Rect Mask** to a separate UI object. Set **Area Select Mode** to **UITarget** and assign a target, or choose **Manual** and set **Target Offset** relative to the overlay pivot and **Target Size**. Use **Edit Area** to drag the center and edges in the Scene view. Press Escape to exit. Zero Manual width or height is a valid empty area and covers the entire outer rectangle when inverted. Rotated targets use their bounding rectangle.

## Troubleshooting and upgrades

- Check the Inspector or `FailureReason`. For missing assets, try **Package Resources → Restore Package Resources**. An empty explicit list, missing reference or unsupported explicit target invalidates the entire result. A disabled but valid Image or an empty fill contributes an empty shape. If all contributions are empty, inversion covers the full outer rectangle.
- Source Image tint, vertex alpha and CanvasGroup alpha are ignored. RawImage, TMP, custom materials, mesh effects and split alpha are unsupported. Opt-in clipping handles standard Mask and RectMask2D ancestors. Other objects occluding the target are outside its scope.
- Use the same display for the overlay and targets. Set an explicit camera on each Screen Space - Camera or World Space root Canvas. Camera output to an RT, XR, multiple views and clipping-plane crossings are unsupported.
- From **3.0.0**, existing precision masks retain their single binding with lists, target clipping and edge effects off. From **2.0.0**, existing rectangle scenes and Prefabs remain rectangles. Change rectangle fields, `GetComponent` calls, inheritance and other type references from `FEasyUIMask` to `FEasyUIRectMask`. See [migration notes](Documentation~/Reference.md).

[MIT license](LICENSE) · [Changelog](CHANGELOG.md) · [Release maintenance](Documentation~/Release.md)
