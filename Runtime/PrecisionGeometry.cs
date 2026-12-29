using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace F_EasyUIMask
{
public partial class FEasyUIMask
{
    private sealed partial class PrecisionState
    {
        // Each part keeps 16-bit local indices with its own base vertex. The combined
        // mesh may exceed 65k vertices even when each UGUI Image is within its limit.
        private struct Part
        {
            internal int BaseVertex, FirstIndex, IndexCount;
            internal Texture Texture;
            internal Vector2 Min, Max;
            internal Vector4 ClipRect, Softness;
            internal int Depth;
            internal float Alpha;
            internal bool IsStencil, HasRect;
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly List<Vector2> projectedUVs = new List<Vector2>();
        private readonly List<Vector2> clipPositions = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        private bool PrepareGeometry(Rect outer, out Rect region, out int width, out int height)
        {
            parts.Clear();
            needsStencil = false;
            stencilParts.Clear();
            projected.Clear();
            projectedUVs.Clear();
            clipPositions.Clear();
            triangles.Clear();
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            region = new Rect(0, 0, 1, 1);
            width = height = 1;
            // Constrain only the final overlay to the host. Erosion must see the
            // real continuation of a shape, and dilation may enter from outside.
            float visualPadding = HasDecoration ? Mathf.Max(owner.strokeWidth, owner.feather) * 0.5f + 1 : 0;
            float sampling = Mathf.Abs(owner.margin) + visualPadding;
            outer = Rect.MinMaxRect(outer.xMin - sampling, outer.yMin - sampling, outer.xMax + sampling, outer.yMax + sampling);
            for (int i = 0; i < sources.Count; i++)
            {
                if (!AppendSource(sources[i], outer, ref min, ref max)) return false;
            }
            if (parts.Count == 0) return true;
            Vector2 padding = Vector2.one * (Mathf.Max(0, owner.margin) + visualPadding);
            min -= padding;
            max += padding;
            int limit = Mathf.Clamp(owner.maxTextureSize, 16, Mathf.Min(2048, SystemInfo.maxTextureSize));
            region = ScreenRegion(min, max, limit, out width, out height);
            if (!IsUsableOuter(region)) { Fail("Projected region exceeds the numeric range."); return false; }

            projectedMesh.Clear();
            for (int i = 0; i < projected.Count; i++)
            {
                Vector3 p = projected[i];
                projected[i] = new Vector3((p.x - region.xMin) / region.width * 2 - 1,
                    (p.y - region.yMin) / region.height * 2 - 1, p.z);
            }
            projectedMesh.SetVertices(projected);
            projectedMesh.SetUVs(0, projectedUVs);
            if (clipPositions.Count != 0)
            {
                while (clipPositions.Count < projected.Count) clipPositions.Add(Vector2.zero);
                projectedMesh.SetUVs(1, clipPositions);
            }
            projectedMesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                projectedMesh.SetTriangles(triangles, part.FirstIndex, part.IndexCount, i, false, part.BaseVertex);
            }
            return true;
        }

        private bool ProjectImage(Image image, Camera camera, bool clip, out Part part)
        {
            part = new Part
            {
                BaseVertex = projected.Count, FirstIndex = triangles.Count, Texture = image.mainTexture,
                Min = Vector2.positiveInfinity, Max = Vector2.negativeInfinity
            };
            if (clip && !ResolveClip(image, ref part)) return true;
            // CanvasRenderer owns its mesh. Read it only after the UGUI rebuild.
            Mesh mesh = image.canvasRenderer.cull ? UnclippedMesh(image) : image.canvasRenderer.GetMesh();
            positions.Clear(); uvs.Clear(); indices.Clear();
            if (mesh != null)
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (copyMeshMarker.Auto())
#endif
                {
                    mesh.GetVertices(positions);
                    mesh.GetUVs(0, uvs);
                    if (mesh.subMeshCount > 0) mesh.GetTriangles(indices, 0);
                }
            if (positions.Count == 0 || indices.Count == 0)
            {
                if (mesh != null && IsExpectedEmptyMesh(image)) return true;
                DeferMesh(image.name + " — target mesh is missing or has no triangles.");
                return false;
            }
            if (positions.Count != uvs.Count) { Fail(image.name + " — mesh UV0 is missing."); return false; }

            Matrix4x4 projection = ScreenMatrix(image.rectTransform, camera);
            if (part.HasRect)
            {
                Matrix4x4 toCanvas = image.canvas.rootCanvas.transform.worldToLocalMatrix * image.transform.localToWorldMatrix;
                while (clipPositions.Count < projected.Count) clipPositions.Add(Vector2.zero);
                for (int i = 0; i < positions.Count; i++)
                    clipPositions.Add(toCanvas.MultiplyPoint3x4(positions[i]));
            }
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 p = positions[i];
                Vector4 h = projection * new Vector4(p.x, p.y, p.z, 1);
                if (!IsFinite(h.w) || h.w <= 0 || !IsFinite(h.x) || !IsFinite(h.y)
                    || !IsFinite(uvs[i].x) || !IsFinite(uvs[i].y)
                    || (camera != null && !WithinClipDepth(camera.WorldToScreenPoint(image.transform.TransformPoint(p)).z, camera)))
                { Fail(image.name + " — target mesh crosses the clip range or has invalid UVs."); return false; }
                Vector2 screen = new Vector2(h.x / h.w, h.y / h.w);
                if (!IsFinite(screen.x) || !IsFinite(screen.y)) { Fail("Projected mesh exceeds the numeric range."); return false; }
                part.Min = Vector2.Min(part.Min, screen);
                part.Max = Vector2.Max(part.Max, screen);
                projected.Add(new Vector3(screen.x, screen.y, h.w));
            }
            projectedUVs.AddRange(uvs);
            triangles.AddRange(indices);
            part.IndexCount = indices.Count;
            return true;
        }

        private void DrawSources(CommandBuffer command, float pitch)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                if (part.IsStencil && part.Depth == 0)
                    command.ClearRenderTarget(true, false, Color.clear);
                properties.SetTexture("_MainTex", part.Texture);
                properties.SetFloat("_Threshold", owner.alphaThreshold);
                properties.SetFloat("_StencilAlpha", part.Alpha);
                properties.SetFloat("_Pitch", pitch);
                properties.SetFloat("_HasRect", part.HasRect ? 1 : 0);
                properties.SetVector("_TargetRect", part.ClipRect);
                properties.SetVector("_Softness", part.Softness);
                int pass = part.IsStencil ? 2 : (part.Depth > 0 ? 1 : 0);
                command.DrawMesh(projectedMesh, Matrix4x4.identity, DepthMaterial(part.Depth), i, pass, properties);
            }
            properties.Clear();
        }

        private static readonly int EdgeBuffer = Shader.PropertyToID("_FEasyUIMaskRowDistance");
        private bool HasDecoration { get { return owner.strokeWidth > 0 || owner.feather > 0; } }

        private void ApplyEdges(CommandBuffer command, RenderTexture target, float pitch)
        {
            if (parts.Count == 0 || (owner.margin == 0 && !HasDecoration)) return;
            float distance = Mathf.Max(Mathf.Abs(owner.margin), Mathf.Max(owner.strokeWidth, owner.feather) * 0.5f);
            extraction.SetFloat("_SearchRadius", Mathf.Ceil(distance / pitch) + 1);
            extraction.SetFloat("_Pitch", pitch);
            extraction.SetFloat("_Margin", owner.margin);
            extraction.SetFloat("_StrokeWidth", owner.strokeWidth);
            extraction.SetFloat("_Feather", owner.feather);
            command.GetTemporaryRT(EdgeBuffer, target.width, target.height, 0, FilterMode.Point,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            if (owner.margin != 0)
            {
                command.Blit(target, EdgeBuffer, extraction, 3);
                command.Blit(EdgeBuffer, target, extraction, 4);
            }
            if (HasDecoration)
            {
                // Recompute distance on the adjusted shape. Closed gaps and
                // vanished features must not leave a stroke or feather behind.
                command.Blit(target, EdgeBuffer, extraction, 3);
                command.Blit(EdgeBuffer, target, extraction, 5);
            }
            command.ReleaseTemporaryRT(EdgeBuffer);
        }
    }
}
}
