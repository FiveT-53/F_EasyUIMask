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
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly List<Vector2> projectedUVs = new List<Vector2>();
        private readonly List<int> triangles = new List<int>();
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        private bool PrepareGeometry(Rect outer, out Rect region, out int width, out int height)
        {
            parts.Clear();
            projected.Clear();
            projectedUVs.Clear();
            triangles.Clear();
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            region = new Rect(0, 0, 1, 1);
            width = height = 1;
            for (int i = 0; i < sources.Count; i++)
            {
                Source source = sources[i];
                if (!source.Image.isActiveAndEnabled) continue;
                Part part;
                if (!ProjectImage(source.Image, source.Camera, out part)) return false;
                if (part.IndexCount == 0) continue;
                Vector2 start = Vector2.Max(part.Min, outer.min);
                Vector2 end = Vector2.Min(part.Max, outer.max);
                if (start.x >= end.x || start.y >= end.y) continue;
                parts.Add(part);
                min = Vector2.Min(min, start);
                max = Vector2.Max(max, end);
            }
            if (parts.Count == 0) return true;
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
            projectedMesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                projectedMesh.SetTriangles(triangles, part.FirstIndex, part.IndexCount, i, false, part.BaseVertex);
            }
            return true;
        }

        private bool ProjectImage(Image image, Camera camera, out Part part)
        {
            part = new Part
            {
                BaseVertex = projected.Count, FirstIndex = triangles.Count, Texture = image.mainTexture,
                Min = Vector2.positiveInfinity, Max = Vector2.negativeInfinity
            };
            // CanvasRenderer owns its mesh. Read it only after the UGUI rebuild.
            Mesh mesh = image.canvasRenderer.GetMesh();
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

        private void DrawSources(CommandBuffer command)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                properties.SetTexture("_MainTex", parts[i].Texture);
                command.DrawMesh(projectedMesh, Matrix4x4.identity, extraction, i, 0, properties);
            }
            properties.Clear();
        }
    }
}
}
