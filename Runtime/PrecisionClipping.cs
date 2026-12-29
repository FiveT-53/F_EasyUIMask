using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace F_EasyUIMask
{
public partial class FEasyUIMask
{
    private sealed partial class PrecisionState
    {
        private const int MaxStencils = 8;
        private readonly List<Image> stencils = new List<Image>();
        private readonly List<RectMask2D> rectClippers = new List<RectMask2D>();
        private readonly Dictionary<Image, Part> stencilParts = new Dictionary<Image, Part>();
        private readonly Material[] depthMaterials = new Material[MaxStencils + 1];
        private bool needsStencil;
        private Mesh culledMesh;
        private static Action<Image, VertexHelper> populateImage;

        private static RectMask2D RectClipper(Image image)
        {
            // Setting maskable updates the stencil immediately. UGUI may retain its
            // registered rectangle until the next RecalculateClipping or reparent.
            CanvasRenderer renderer = image.canvasRenderer;
            return renderer.hasRectClipping || renderer.cull ? MaskUtilities.GetRectMaskForClippable(image) : null;
        }

        private bool CollectStencils(ref Source source, int display, out string failure, bool checkLayout)
        {
            failure = null;
            Image image = source.Image;
            if (!source.Clip || !image.isActiveAndEnabled || !image.maskable) return true;
            Transform stop = MaskUtilities.FindRootSortOverrideCanvas(image.transform);
            if (stop == image.transform) return true;
            source.StencilStart = stencils.Count;
            for (Transform node = image.transform.parent; node != null; node = node.parent)
            {
                Mask mask = node.GetComponent<Mask>();
                if (mask != null && mask.MaskEnabled() && mask.graphic.IsActive())
                {
                    Image shape = mask.graphic as Image;
                    if (source.StencilCount == MaxStencils)
                    {
                        failure = "More than eight nested stencil masks. Reduce the nesting depth.";
                        return false;
                    }
                    if (shape == null || mask.GetType() != typeof(Mask))
                    {
                        failure = "Use a standard Mask with an Image on " + node.name + ".";
                        return false;
                    }
                    Camera camera;
                    if (!ValidateImage(shape, display, out camera, out failure, checkLayout, true))
                    {
                        failure = "Mask " + node.name + " — " + failure;
                        return false;
                    }
                    stencils.Add(shape);
                    source.StencilCount++;
                }
                if (node == stop) break;
            }
            return true;
        }

        private bool ResolveClip(Image image, ref Part part)
        {
            RectMask2D clipper = RectClipper(image);
            if (clipper == null) return true;
            // UGUI intersects all active rectangles (including padding) and uses
            // the softness of the nearest clipper, in root Canvas coordinates.
            MaskUtilities.GetRectMasksForClip(clipper, rectClippers);
            bool valid;
            Rect rect = Clipping.FindCullAndClipWorldRect(rectClippers, out valid);
            if (!valid || image.canvasRenderer.cull) return false;
            part.ClipRect = new Vector4(rect.xMin, rect.yMin, rect.xMax, rect.yMax);
            Vector2 softness = image.canvasRenderer.clippingSoftness;
            part.Softness = new Vector4(softness.x, softness.y, 0, 0);
            part.HasRect = true;
            return true;
        }

        // When clipping is intentionally ignored, UGUI can skip geometry rebuilds
        // for a fully culled graphic. Call the standard Image mesh generator on a
        // private buffer. Never un-cull or replace the target's CanvasRenderer mesh.
        private Mesh UnclippedMesh(Image image)
        {
            if (populateImage == null)
            {
                MethodInfo method = typeof(Image).GetMethod("OnPopulateMesh", BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(VertexHelper) }, null);
                if (method == null)
                    throw new NotSupportedException("Cannot rebuild a culled Image on this UGUI version. Enable target clipping.");
                populateImage = (Action<Image, VertexHelper>)Delegate.CreateDelegate(typeof(Action<Image, VertexHelper>), method);
            }
            if (culledMesh == null)
                culledMesh = new Mesh { name = "FEasyUIMask culled source", hideFlags = HideFlags.HideAndDontSave };
            using (var helper = new VertexHelper())
            {
                populateImage(image, helper);
                helper.FillMesh(culledMesh);
            }
            return culledMesh;
        }

        private bool AppendSource(Source source, Rect outer, ref Vector2 min, ref Vector2 max)
        {
            if (!source.Image.isActiveAndEnabled) return true;
            if (source.Clip)
            {
                Mask own = source.Image.GetComponent<Mask>();
                if (own != null && own.MaskEnabled() && !own.showMaskGraphic) return true;
            }
            Part target;
            if (!ProjectImage(source.Image, source.Camera, source.Clip, out target)) return false;
            if (target.IndexCount == 0) return true;
            Vector2 start = Vector2.Max(target.Min, outer.min);
            Vector2 end = Vector2.Min(target.Max, outer.max);
            if (start.x >= end.x || start.y >= end.y) return true;

            // Recreate the ancestor intersection in a private stencil buffer. Each
            // mask increments only pixels that survived all the previous masks.
            int first = parts.Count;
            for (int i = 0; i < source.StencilCount; i++)
            {
                Image mask = stencils[source.StencilStart + i];
                Part shape;
                if (!stencilParts.TryGetValue(mask, out shape))
                {
                    if (!ProjectImage(mask, source.Camera, true, out shape)) return false;
                    shape.IsStencil = true;
                    shape.Alpha = mask.color.a * mask.canvasRenderer.GetAlpha() * mask.canvasRenderer.GetInheritedAlpha();
                    stencilParts.Add(mask, shape);
                }
                if (shape.IndexCount == 0)
                {
                    parts.RemoveRange(first, parts.Count - first);
                    return true;
                }
                shape.Depth = i;
                parts.Add(shape);
            }
            target.Depth = source.StencilCount;
            needsStencil |= target.Depth > 0;
            parts.Add(target);
            min = Vector2.Min(min, start);
            max = Vector2.Max(max, end);
            return true;
        }

        private Material DepthMaterial(int depth)
        {
            if (depth == 0) return extraction;
            if (depthMaterials[depth] == null)
            {
                depthMaterials[depth] = new Material(extraction) { hideFlags = HideFlags.HideAndDontSave };
                depthMaterials[depth].SetInt("_MaskDepth", depth);
            }
            return depthMaterials[depth];
        }

        private void ReleaseClipResources()
        {
            if (culledMesh != null) DestroyOwned(culledMesh);
            for (int i = 1; i < depthMaterials.Length; i++)
                if (depthMaterials[i] != null) DestroyOwned(depthMaterials[i]);
        }
    }
}
}
