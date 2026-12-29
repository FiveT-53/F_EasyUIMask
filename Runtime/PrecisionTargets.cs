using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace F_EasyUIMask
{
/// <summary>One source in an explicitly enabled mask list. Exclusions affect only this subtree.</summary>
[Serializable]
public sealed class MaskSource
{
    public RectTransform target;
    public bool includeChildren;
    public bool applyClipping;
    public List<RectTransform> exclusions = new List<RectTransform>();

    public MaskSource() { }
    public MaskSource(RectTransform target, bool includeChildren = false, bool applyClipping = false)
    {
        this.target = target;
        this.includeChildren = includeChildren;
        this.applyClipping = applyClipping;
    }
}

public partial class FEasyUIMask
{
    private sealed partial class PrecisionState
    {
        private struct Source
        {
            internal Image Image;
            internal Camera Camera;
            internal bool Clip;
            internal int StencilStart, StencilCount;
        }

        private List<Source> sources = new List<Source>();
        private List<Source> collected = new List<Source>();
        private readonly HashSet<Image> selected = new HashSet<Image>();
        private readonly HashSet<Image> selectedClipped = new HashSet<Image>();
        private readonly HashSet<Transform> excluded = new HashSet<Transform>();
        private readonly Stack<Transform> traversal = new Stack<Transform>();
        private readonly List<RectTransform> submittedRoots = new List<RectTransform>();
        private readonly List<string> report = new List<string>();
        private Dictionary<Image, InputState> beforeLayout = new Dictionary<Image, InputState>();
        private Dictionary<Image, InputState> previousLayout = new Dictionary<Image, InputState>();
        private bool listMode;

        internal IReadOnlyList<string> Report { get { return report; } }

        private bool CollectSources(int display, out string failure, bool checkLayout = true)
        {
            collected.Clear();
            selected.Clear();
            selectedClipped.Clear();
            stencils.Clear();
            report.Clear();
            failure = null;
            if (!owner.useTargetList)
            {
                if (observed == null)
                {
                    failure = (owner.targetUI == null ? "" : owner.targetUI.name + " — ")
                        + "Bind a standard Image with a Sprite to Target UI.";
                    return false;
                }
                collected.Add(new Source { Image = observed, Clip = owner.applyTargetClipping });
            }
            else
            {
                if (owner.targets == null || owner.targets.Count == 0)
                {
                    failure = "Target list is empty. Add at least one source or turn off Use Target List.";
                    return false;
                }
                for (int i = 0; i < owner.targets.Count; i++)
                {
                    if (!CollectEntry(owner.targets[i], i, out failure)) return false;
                }
            }

            for (int i = 0; i < collected.Count; i++)
            {
                Source entry = collected[i];
                if (!ValidateImage(entry.Image, display, out entry.Camera, out failure, checkLayout)
                    || !CollectStencils(ref entry, display, out failure, checkLayout))
                {
                    failure = entry.Image.name + " — " + failure;
                    return false;
                }
                collected[i] = entry;
            }

            bool changed = listMode != owner.useTargetList || sources.Count != collected.Count;
            for (int i = 0; !changed && i < sources.Count; i++)
                changed = !ReferenceEquals(sources[i].Image, collected[i].Image) || sources[i].Clip != collected[i].Clip;
            if (changed && (active != null || pending != null)) Revoke();
            listMode = owner.useTargetList;
            List<Source> previous = sources;
            sources = collected;
            collected = previous;
            collected.Clear();
            return true;
        }

        private bool CollectEntry(MaskSource entry, int index, out string failure)
        {
            failure = null;
            if (entry == null || entry.target == null)
            {
                failure = "Source " + (index + 1) + " is missing. Assign a target or remove this entry.";
                return false;
            }
            RectTransform root = entry.target;
            string label = (index + 1) + ". " + root.name;
            if (!IsInSameWorld(root) || IsPluginObject(root))
            {
                failure = label + " — choose a UI object in the same stage, outside the plugin's own graphics.";
                return false;
            }
            if (!entry.includeChildren)
            {
                Image image = root.GetComponent<Image>();
                if (image == null)
                {
                    failure = label + " — assign a standard Image or enable Include Children for a container.";
                    return false;
                }
                Select(image, label, entry.applyClipping);
                return true;
            }

            excluded.Clear();
            failure = ValidateExclusions(entry, index, excluded);
            if (failure != null) return false;

            traversal.Clear();
            traversal.Push(root);
            while (traversal.Count != 0)
            {
                Transform current = traversal.Pop();
                string name = current == root ? label : label + " / " + current.name;
                if (excluded.Contains(current) || IsPluginObject(current))
                {
                    report.Add(name + (excluded.Contains(current) ? " — excluded subtree" : " — skipped mask/helper subtree"));
                    continue;
                }
                Graphic graphic = current.GetComponent<Graphic>();
                Mask mask = current.GetComponent<Mask>();
                if (graphic == null)
                    report.Add(name + " — container");
                else if (mask != null && mask.enabled && !mask.showMaskGraphic)
                    report.Add(name + " — hidden stencil graphic");
                else if (graphic.GetType() != typeof(Image))
                    report.Add(name + " — skipped " + graphic.GetType().Name + " (only standard Images are collected)");
                else
                    Select((Image)graphic, name, entry.applyClipping);

                // A sorting Canvas changes the clip chain, not membership of this subtree.
                for (int i = current.childCount - 1; i >= 0; i--)
                    traversal.Push(current.GetChild(i));
            }
            return true;
        }

        private static string ValidateExclusions(MaskSource entry, int index, HashSet<Transform> destination)
        {
            if (!entry.includeChildren || entry.exclusions == null) return null;
            for (int i = 0; i < entry.exclusions.Count; i++)
            {
                RectTransform node = entry.exclusions[i];
                if (node == null || node == entry.target || !node.IsChildOf(entry.target))
                    return (index + 1) + ". " + entry.target.name + " — exclusion " + (i + 1)
                        + " must reference a child of this source.";
                destination?.Add(node);
            }
            return null;
        }

        private static bool IsPluginObject(Transform node)
        {
            return node.GetComponent<FEasyUIMask>() != null || node.GetComponent<FEasyUIRectMask>() != null
                || node.GetComponent<FEasyUIMaskTargetArea>() != null;
        }

        private void Select(Image image, string name, bool clip)
        {
            if (!(clip ? selectedClipped : selected).Add(image))
            {
                report.Add(name + " — duplicate");
                return;
            }
            collected.Add(new Source { Image = image, Clip = clip });
            report.Add(name + (image.isActiveAndEnabled ? " — " + image.type : " — disabled, empty")
                + (clip ? " (with clipping)" : ""));
        }

        private bool IsInSameWorld(RectTransform target)
        {
#if UNITY_EDITOR
            return target.gameObject.scene.IsValid() && target.gameObject.scene.isLoaded
                && Application.IsPlaying(target.gameObject) == Application.IsPlaying(owner.gameObject)
                && UnityEditor.SceneManagement.StageUtility.GetStageHandle(target.gameObject).Equals(
                    UnityEditor.SceneManagement.StageUtility.GetStageHandle(owner.gameObject));
#else
            return target.gameObject.scene.IsValid() && target.gameObject.scene.isLoaded;
#endif
        }

        private bool ValidateImage(Image image, int display, out Camera camera, out string failure, bool checkLayout, bool stencil = false)
        {
            camera = null;
            failure = null;
            if (!IsInSameWorld(image.rectTransform))
                failure = "Target and mask must be loaded objects in the same playing world and editor stage.";
            else if (image.GetType() != typeof(Image) || image.type < Image.Type.Simple || image.type > Image.Type.Filled)
                failure = "Use a standard Simple, Sliced, Tiled or Filled Image.";
            else if (!stencil && image.overrideSprite == null)
                failure = "Target Sprite is missing. Assign a Sprite to the Image.";
            else if (image.overrideSprite != null && image.overrideSprite.associatedAlphaSplitTexture != null)
                failure = "Split Alpha is unsupported. Use a texture with an integrated alpha channel.";
            else if (image.mainTexture == null)
                failure = "Target texture is missing.";
            else if (image.material != image.defaultMaterial || HasMeshModifiers(image))
                failure = "Custom materials and mesh effects are unsupported. Use an unmodified Image.";
            else if (checkLayout && image.isActiveAndEnabled && (!HasInvertibleTransform(image.rectTransform) || !IsUsableOuter(image.rectTransform.rect)))
                failure = "Target must have an invertible transform and a finite positive rectangle.";
            if (failure != null) return false;
            int sourceDisplay;
            if (!TryGetProjection(image.GetComponentInParent<Canvas>(true), out camera, out sourceDisplay, out failure))
                return false;
            if (sourceDisplay != display) { failure = "Cross-display projection is unsupported."; return false; }
            Rect bounds;
            if (checkLayout && image.isActiveAndEnabled && !ProjectRect(image.rectTransform, camera, ScreenMatrix(image.rectTransform, camera), out bounds))
            { failure = "Target crosses the camera clip range or has a degenerate projection."; return false; }
            return true;
        }

        private bool HasMeshModifiers(Image image)
        {
            image.GetComponents(components);
            for (int i = 0; i < components.Count; i++)
                if (components[i] is IMeshModifier) return true;
            return false;
        }

        private void RememberBindings()
        {
            // Only one slot can be in flight. Keep the required roots separately
            // from the expanded Images (a valid container may have no Images).
            submittedRoots.Clear();
            if (!listMode) return;
            for (int i = 0; i < owner.targets.Count; i++) submittedRoots.Add(owner.targets[i].target);
        }

        private string BindingFailure()
        {
            if (owner.useTargetList != listMode) return "Source mode changed during preparation.";
            if (!listMode)
            {
                if (observed == null || owner.targetUI != observed.rectTransform)
                    return "Target UI changed during preparation.";
            }
            else if (owner.targets == null || owner.targets.Count != submittedRoots.Count)
                return "Target list changed during preparation.";
            for (int i = 0; i < submittedRoots.Count; i++)
            {
                MaskSource entry = owner.targets[i];
                if (entry == null || entry.target == null || entry.target != submittedRoots[i])
                    return "Source " + (i + 1) + " changed or was removed during preparation.";
                string failure = ValidateExclusions(entry, i, null);
                if (failure != null) return failure;
            }
            // The draw can finish after a Sprite, graphic or clip dependency was
            // removed. Check just the submitted bindings, without recollecting
            // subtrees or mistaking an animation's next layout for a new request.
            for (int i = 0; i < sources.Count + stencils.Count; i++)
            {
                bool stencil = i >= sources.Count;
                Image image = stencil ? stencils[i - sources.Count] : sources[i].Image;
                if (image == null) return "A collected Image disappeared during preparation.";
                if (!ValidateImage(image, host.Display, out _, out string failure, false, stencil))
                    return image.name + " — " + failure;
            }
            return null;
        }

        private bool RebuildSources(bool retry)
        {
            beforeLayout.Clear();
            for (int i = 0; i < sources.Count + stencils.Count; i++)
            {
                Image image = i < sources.Count ? sources[i].Image : stencils[i - sources.Count];
                if (beforeLayout.ContainsKey(image)) continue;
                InputState state = InputState.Capture(owner, image);
                InputState previous;
                if (image.isActiveAndEnabled && (retry || !previousLayout.TryGetValue(image, out previous)
                    || state.NeedsGeometryRebuild(previous)))
                    image.SetVerticesDirty();
                beforeLayout[image] = state;
            }
            verticesDirty = false;
            Canvas.ForceUpdateCanvases();
            if (disposed || !owner.isActiveAndEnabled) return false;
            ObserveTarget();
            CheckHost();
            return true;
        }

        private bool MeshesReady()
        {
            for (int i = 0; i < sources.Count + stencils.Count; i++)
            {
                Image image = i < sources.Count ? sources[i].Image : stencils[i - sources.Count];
                if (!image.isActiveAndEnabled) continue;
                InputState before;
                if (!beforeLayout.TryGetValue(image, out before) || !before.Equals(InputState.Capture(owner, image))
                    || verticesDirty || (image.canvasRenderer.cull && RectClipper(image) == null))
                {
                    DeferMesh(image.name + " — target mesh has not finished rebuilding.");
                    return false;
                }
            }
            Dictionary<Image, InputState> old = previousLayout;
            previousLayout = beforeLayout;
            beforeLayout = old;
            beforeLayout.Clear();
            return true;
        }
    }
}
}
