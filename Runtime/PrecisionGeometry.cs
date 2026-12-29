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
        // One reusable mesh, with local indices per source. The combined mesh can
        // exceed 65k vertices while each individual Image stays within UGUI limits.
        private struct Part
        {
            internal int BaseVertex, FirstIndex, IndexCount;
            internal Matrix4x4 ToScreen, ToCanvas;
            internal Texture Texture;
            internal Vector2 Min, Max;
            internal Vector4 ClipRect, Softness;
            internal int Depth;
            internal float Alpha;
            internal bool IsStencil, HasRect;
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly Mesh sourceMesh = new Mesh { name = "FEasyUIMask precision projected", hideFlags = HideFlags.HideAndDontSave };
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> indices = new List<int>();
        private readonly List<Vector3> allVertices = new List<Vector3>();
        private readonly List<Vector2> allUVs = new List<Vector2>();
        private readonly List<int> allIndices = new List<int>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private int drawnVertices, drawCount;
#endif
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        private bool PrepareGeometry(Rect outer, out Rect region, out int width, out int height)
        {
            parts.Clear();
            needsStencil = false;
            stencilParts.Clear();
            allVertices.Clear(); allUVs.Clear(); allIndices.Clear();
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
            sourceMesh.Clear();
            sourceMesh.SetVertices(allVertices);
            sourceMesh.SetUVs(0, allUVs);
            sourceMesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                sourceMesh.SetTriangles(allIndices, part.FirstIndex, part.IndexCount, i, false, part.BaseVertex);
            }
            return true;
        }

        private bool ProjectImage(Image image, Camera camera, bool clip, out Part part)
        {
            part = new Part { Texture = image.mainTexture };
            if (clip && !ResolveClip(image, ref part)) return true;

            // CanvasRenderer meshes expose CPU data but aren't reliable DrawMesh
            // inputs. Copy the streams we use and leave projection to the GPU.
            Mesh mesh = image.canvasRenderer.cull ? UnclippedMesh(image) : image.canvasRenderer.GetMesh();
            if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0 || mesh.GetIndexCount(0) == 0)
            {
                if (mesh != null && IsExpectedEmptyMesh(image)) return true;
                DeferMesh(image.name + " — target mesh is missing or has no triangles.");
                return false;
            }
            if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord0))
            { Fail(image.name + " — mesh UV0 is missing."); return false; }

            part.ToScreen = ScreenMatrix(image.rectTransform, camera);
            if (part.HasRect)
                part.ToCanvas = image.canvas.rootCanvas.transform.worldToLocalMatrix * image.transform.localToWorldMatrix;

            // Standard Images are planar. The projected AABB encloses the real
            // mesh and only limits the processing region, never the shape itself.
            Bounds local = mesh.bounds;
            Rect bounds;
            if (!ProjectBounds(image.rectTransform, camera, part.ToScreen,
                Rect.MinMaxRect(local.min.x, local.min.y, local.max.x, local.max.y), out bounds))
            {
                if (IsExpectedEmptyMesh(image)) return true;
                Fail(image.name + " — target mesh bounds are invalid.");
                return false;
            }
            part.Min = bounds.min;
            part.Max = bounds.max;
            mesh.GetVertices(vertices); mesh.GetUVs(0, uv); mesh.GetTriangles(indices, 0);
            part.BaseVertex = allVertices.Count;
            part.FirstIndex = allIndices.Count;
            part.IndexCount = indices.Count;
            allVertices.AddRange(vertices);
            allUVs.AddRange(uv);
            allIndices.AddRange(indices);
            return true;
        }

        private void DrawSources(CommandBuffer command, Rect region, float pitch)
        {
            properties.SetVector("_Region", new Vector4(region.xMin, region.yMin, 2 / region.width, 2 / region.height));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            drawnVertices = allVertices.Count;
            drawCount = parts.Count;
#endif
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                if (part.IsStencil && part.Depth == 0)
                    command.ClearRenderTarget(true, false, Color.clear);
                properties.SetTexture("_MainTex", part.Texture);
                properties.SetMatrix("_ToScreen", part.ToScreen);
                properties.SetMatrix("_ToCanvas", part.ToCanvas);
                properties.SetFloat("_Threshold", owner.alphaThreshold);
                properties.SetFloat("_StencilAlpha", part.Alpha);
                properties.SetFloat("_Pitch", pitch);
                properties.SetFloat("_HasRect", part.HasRect ? 1 : 0);
                properties.SetVector("_TargetRect", part.ClipRect);
                properties.SetVector("_Softness", part.Softness);
                int pass = part.IsStencil ? 2 : (part.Depth > 0 ? 1 : 0);
                command.DrawMesh(sourceMesh, Matrix4x4.identity, DepthMaterial(part.Depth), i, pass, properties);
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
