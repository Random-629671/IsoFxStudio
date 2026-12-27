using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public static partial class FxBlueprintCompiler {
        internal static int[] BuildMesh3DTopologicalOrder(
            IReadOnlyList<Mesh3DSpec> specs,
            string fxId,
            out int[] parentIndices) {
            int count = specs != null ? specs.Count : 0;
            parentIndices = new int[count];
            if (count == 0) {
                return Array.Empty<int>();
            }

            var indexByName = new Dictionary<string, int>(count, StringComparer.Ordinal);
            var duplicateNames = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < count; i++) {
                Mesh3DSpec spec = specs[i]
                    ?? throw new FxStudioBuildException($"Mesh3DSpec at index {i} is null in FX '{fxId}'.");
                parentIndices[i] = -1;

                if (indexByName.ContainsKey(spec.Name)) {
                    duplicateNames.Add(spec.Name);
                } else {
                    indexByName[spec.Name] = i;
                }
            }

            for (int i = 0; i < count; i++) {
                Mesh3DSpec spec = specs[i];
                if (string.IsNullOrEmpty(spec.ParentMeshName)) {
                    continue;
                }

                if (!string.IsNullOrEmpty(spec.ParentMotionName)) {
                    throw new FxStudioBuildException(
                        $"Mesh3D '{spec.Name}' in FX '{fxId}' cannot specify both AttachTo('{spec.ParentMotionName}') and AttachToMesh('{spec.ParentMeshName}'). Attach the root Mesh3D to the MotionRig instead.");
                }

                if (duplicateNames.Contains(spec.ParentMeshName)) {
                    throw new FxStudioBuildException(
                        $"Mesh3D '{spec.Name}' in FX '{fxId}' references ambiguous duplicate parent Mesh3D name '{spec.ParentMeshName}' via AttachToMesh().");
                }

                if (!indexByName.TryGetValue(spec.ParentMeshName, out int parentIdx)) {
                    throw new FxStudioBuildException(
                        $"Mesh3D '{spec.Name}' in FX '{fxId}' references unknown parent Mesh3D '{spec.ParentMeshName}' via AttachToMesh().");
                }

                if (parentIdx == i) {
                    throw new FxStudioBuildException(
                        $"Mesh3D '{spec.Name}' in FX '{fxId}' cannot attach to itself via AttachToMesh().");
                }

                parentIndices[i] = parentIdx;
            }

            var visitState = new int[count];
            var order = new List<int>(count);

            for (int i = 0; i < count; i++) {
                if (visitState[i] == 0) {
                    VisitMesh3DDependency(i, specs, parentIndices, visitState, order, fxId);
                }
            }

            return order.ToArray();
        }

        private static void VisitMesh3DDependency(
            int idx,
            IReadOnlyList<Mesh3DSpec> specs,
            int[] parentIndices,
            int[] visitState,
            List<int> order,
            string fxId) {
            visitState[idx] = 1;

            int parentIdx = parentIndices[idx];
            if (parentIdx >= 0) {
                if (visitState[parentIdx] == 1) {
                    throw new FxStudioBuildException(
                        $"Circular AttachToMesh dependency cycle detected involving Mesh3D '{specs[idx].Name}' -> '{specs[parentIdx].Name}' in FX '{fxId}'.");
                }

                if (visitState[parentIdx] == 0) {
                    VisitMesh3DDependency(parentIdx, specs, parentIndices, visitState, order, fxId);
                }
            }

            visitState[idx] = 2;
            order.Add(idx);
        }

        public static Mesh BuildPlanarQuadMesh() {
            return BuildCroppedPlanarQuadMesh(new Rect(0f, 0f, 1f, 1f), "FxStudio_PlanarQuad");
        }

        public static Mesh BuildVerticalQuadMesh(string meshName = "FxStudio_VerticalQuad") {
            var mesh = new Mesh { name = meshName };
            var vertices = new[] {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f)
            };
            var normals = new[] {
                Vector3.forward,
                Vector3.forward,
                Vector3.forward,
                Vector3.forward
            };
            var uvs = new[] {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            var uv2s = new[] {
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f)
            };
            var colors = new[] { Color.white, Color.white, Color.white, Color.white };
            var indices = new[] { 0, 1, 2, 0, 2, 3 };

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildBillboardQuadMesh(string meshName = "FxStudio_BillboardQuad") {
            var mesh = new Mesh { name = meshName };
            var vertices = new[] {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f)
            };
            var normals = new[] {
                -Vector3.forward,
                -Vector3.forward,
                -Vector3.forward,
                -Vector3.forward
            };
            var uvs = new[] {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            var uv2s = new[] {
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f)
            };
            var colors = new[] { Color.white, Color.white, Color.white, Color.white };
            var indices = new[] { 0, 2, 1, 0, 3, 2 };

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one);
            return mesh;
        }

        public static Mesh BuildPlanarDiscMesh() {
            return BuildCircularPlanarDiscMesh(64, "FxStudio_PlanarDisc");
        }

        public static Mesh BuildCircularPlanarDiscMesh(int segments = 64, string meshName = "FxStudio_PlanarDisc") {
            int segs = Mathf.Max(12, segments);
            int vertCount = segs + 1;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var uv2s = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[segs * 3];

            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;
            uvs[0] = new Vector2(0.5f, 0.5f);
            uv2s[0] = new Vector2(0.5f, 0f);
            colors[0] = Color.white;

            for (int i = 0; i < segs; i++) {
                float angle = (i / (float)segs) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * 0.5f;
                float z = Mathf.Sin(angle) * 0.5f;
                int vIdx = i + 1;
                vertices[vIdx] = new Vector3(x, 0f, z);
                normals[vIdx] = Vector3.up;
                uvs[vIdx] = new Vector2(x + 0.5f, z + 0.5f);
                uv2s[vIdx] = new Vector2(0.5f, 0f);
                colors[vIdx] = Color.white;

                int tri = i * 3;
                int curIdx = vIdx;
                int nextIdx = (i + 1 < segs) ? (i + 2) : 1;
                indices[tri] = 0;
                indices[tri + 1] = nextIdx;
                indices[tri + 2] = curIdx;
            }

            var mesh = new Mesh { name = meshName };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildCroppedPlanarQuadMesh(Rect uvBounds, string meshName = "FxStudio_CroppedPlanarQuad") {
            float xMin = Mathf.Clamp01(uvBounds.xMin);
            float yMin = Mathf.Clamp01(uvBounds.yMin);
            float xMax = Mathf.Clamp(uvBounds.xMax, xMin + 1e-4f, 1f);
            float yMax = Mathf.Clamp(uvBounds.yMax, yMin + 1e-4f, 1f);

            var mesh = new Mesh { name = meshName };
            var vertices = new[] {
                new Vector3(xMin - 0.5f, 0f, yMin - 0.5f),
                new Vector3(xMax - 0.5f, 0f, yMin - 0.5f),
                new Vector3(xMax - 0.5f, 0f, yMax - 0.5f),
                new Vector3(xMin - 0.5f, 0f, yMax - 0.5f)
            };
            var normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            var uvs = new[] {
                new Vector2(xMin, yMin),
                new Vector2(xMax, yMin),
                new Vector2(xMax, yMax),
                new Vector2(xMin, yMax)
            };
            var uv2s = new[] {
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f)
            };
            var colors = new[] { Color.white, Color.white, Color.white, Color.white };
            var indices = new[] { 0, 2, 1, 0, 3, 2 };

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildUnitCubeMesh() {
            var mesh = new Mesh { name = "FxStudio_ProjectedDecalCube" };
            var vertices = new[] {
                new Vector3(-0.5f, -0.5f, -0.5f),
                new Vector3(0.5f, -0.5f, -0.5f),
                new Vector3(0.5f, -0.5f, 0.5f),
                new Vector3(-0.5f, -0.5f, 0.5f),
                new Vector3(-0.5f, 0.5f, -0.5f),
                new Vector3(0.5f, 0.5f, -0.5f),
                new Vector3(0.5f, 0.5f, 0.5f),
                new Vector3(-0.5f, 0.5f, 0.5f)
            };
            var normals = new[] {
                new Vector3(-1f, -1f, -1f).normalized,
                new Vector3(1f, -1f, -1f).normalized,
                new Vector3(1f, -1f, 1f).normalized,
                new Vector3(-1f, -1f, 1f).normalized,
                new Vector3(-1f, 1f, -1f).normalized,
                new Vector3(1f, 1f, -1f).normalized,
                new Vector3(1f, 1f, 1f).normalized,
                new Vector3(-1f, 1f, 1f).normalized
            };
            var colors = new[] {
                Color.white, Color.white, Color.white, Color.white,
                Color.white, Color.white, Color.white, Color.white
            };
            var indices = new[] {
                0, 1, 2, 0, 2, 3,
                4, 6, 5, 4, 7, 6,
                3, 2, 6, 3, 6, 7,
                0, 5, 1, 0, 4, 5,
                0, 3, 7, 0, 7, 4,
                1, 6, 2, 1, 5, 6
            };

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildPlanarSectorMesh(float startDeg, float sweepDeg, int segments = 64) {
            int segs = Mathf.Clamp(segments, 6, 96);
            float clampedSweep = Mathf.Clamp(Mathf.Abs(sweepDeg), 1f, 360f) * (sweepDeg < 0f ? -1f : 1f);
            bool positiveSweep = clampedSweep >= 0f;
            float openArcFlag = Mathf.Abs(clampedSweep) < 359.9f ? 1f : 0f;

            int vertCount = (segs + 1) * 2;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var uv2s = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[segs * 3];

            for (int i = 0; i <= segs; i++) {
                float u = i / (float)segs;
                float angleDeg = startDeg + u * clampedSweep;
                float rad = angleDeg * Mathf.Deg2Rad;
                float x = Mathf.Sin(rad) * 0.5f;
                float z = Mathf.Cos(rad) * 0.5f;

                int innerIdx = i * 2;
                int outerIdx = innerIdx + 1;

                vertices[innerIdx] = Vector3.zero;
                normals[innerIdx] = Vector3.up;
                uvs[innerIdx] = new Vector2(0.5f, 0.5f);
                uv2s[innerIdx] = new Vector2(u, openArcFlag);
                colors[innerIdx] = Color.white;

                vertices[outerIdx] = new Vector3(x, 0f, z);
                normals[outerIdx] = Vector3.up;
                uvs[outerIdx] = new Vector2(x + 0.5f, z + 0.5f);
                uv2s[outerIdx] = new Vector2(u, openArcFlag);
                colors[outerIdx] = Color.white;

                if (i < segs) {
                    int tri = i * 3;
                    int nextOuterIdx = outerIdx + 2;
                    indices[tri] = innerIdx;
                    if (positiveSweep) {
                        indices[tri + 1] = outerIdx;
                        indices[tri + 2] = nextOuterIdx;
                    } else {
                        indices[tri + 1] = nextOuterIdx;
                        indices[tri + 2] = outerIdx;
                    }
                }
            }

            var mesh = new Mesh { name = "FxStudio_PlanarSector" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildSlashArcMesh(SlashSpec spec) {
            int segs = Mathf.Clamp(spec.ArcSegments, 6, 192);
            int vertCount = (segs + 1) * 2;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[segs * 6];
            float effectiveStart = spec.FlipSweepDirection
                ? (spec.StartAngleDegrees + spec.ArcDegrees)
                : spec.StartAngleDegrees;
            float effectiveArc = spec.FlipSweepDirection
                ? -spec.ArcDegrees
                : spec.ArcDegrees;
            bool positiveSweep = effectiveArc >= 0f;

            for (int i = 0; i <= segs; i++) {
                float u = i / (float)segs;
                float angleDeg = effectiveStart + u * effectiveArc;
                float rad = angleDeg * Mathf.Deg2Rad;
                float sin = Mathf.Sin(rad);
                float cos = Mathf.Cos(rad);

                float env = Mathf.Max(0f, Mathf.Sin(u * Mathf.PI));
                float taper = spec.WidthCurve != null
                    ? Mathf.Clamp01(spec.WidthCurve.Evaluate(u))
                    : Mathf.Pow(env, 0.65f);
                float innerRadius = Mathf.Lerp(spec.OuterRadius, spec.InnerRadius, taper);

                int idxInner = i * 2;
                int idxOuter = idxInner + 1;
                float helicalMicroY = Mathf.Abs(effectiveArc) > 360.01f ? (u * 0.004f) : 0f;

                vertices[idxInner] = new Vector3(sin * innerRadius, helicalMicroY, cos * innerRadius);
                vertices[idxOuter] = new Vector3(sin * spec.OuterRadius, helicalMicroY, cos * spec.OuterRadius);
                normals[idxInner] = Vector3.up;
                normals[idxOuter] = Vector3.up;
                uvs[idxInner] = new Vector2(u, 0f);
                uvs[idxOuter] = new Vector2(u, 1f);
                colors[idxInner] = Color.white;
                colors[idxOuter] = Color.white;

                if (i < segs) {
                    int tri = i * 6;
                    if (positiveSweep) {
                        indices[tri] = idxInner;
                        indices[tri + 1] = idxOuter;
                        indices[tri + 2] = idxOuter + 2;
                        indices[tri + 3] = idxInner;
                        indices[tri + 4] = idxOuter + 2;
                        indices[tri + 5] = idxInner + 2;
                    } else {
                        indices[tri] = idxInner;
                        indices[tri + 1] = idxOuter + 2;
                        indices[tri + 2] = idxOuter;
                        indices[tri + 3] = idxInner;
                        indices[tri + 4] = idxInner + 2;
                        indices[tri + 5] = idxOuter + 2;
                    }
                }
            }

            var mesh = new Mesh { name = $"FxStudio_SlashArc_{spec.Name}" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildUvSphereMesh(int rings, int segments) {
            int vertCount = (rings + 1) * (segments + 1);
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[rings * segments * 6];

            int vIdx = 0;
            for (int r = 0; r <= rings; r++) {
                float v = r / (float)rings;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int s = 0; s <= segments; s++) {
                    float u = s / (float)segments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(
                        sinPhi * Mathf.Cos(theta),
                        cosPhi,
                        sinPhi * Mathf.Sin(theta));

                    vertices[vIdx] = n * 0.5f;
                    normals[vIdx] = n;
                    uvs[vIdx] = new Vector2(u, 1f - v);
                    colors[vIdx] = Color.white;
                    vIdx++;
                }
            }

            int tIdx = 0;
            int stride = segments + 1;
            for (int r = 0; r < rings; r++) {
                for (int s = 0; s < segments; s++) {
                    int a = r * stride + s;
                    int b = a + stride;
                    indices[tIdx++] = a;
                    indices[tIdx++] = a + 1;
                    indices[tIdx++] = b;
                    indices[tIdx++] = a + 1;
                    indices[tIdx++] = b + 1;
                    indices[tIdx++] = b;
                }
            }

            var mesh = new Mesh { name = "FxStudio_UvSphere" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildGeodesicSphereMesh(int subdivisions = 3) {
            int level = Mathf.Clamp(subdivisions, 1, 4);
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;

            var dirs = new List<Vector3>(162) {
                new Vector3(-1f, t, 0f).normalized,
                new Vector3(1f, t, 0f).normalized,
                new Vector3(-1f, -t, 0f).normalized,
                new Vector3(1f, -t, 0f).normalized,
                new Vector3(0f, -1f, t).normalized,
                new Vector3(0f, 1f, t).normalized,
                new Vector3(0f, -1f, -t).normalized,
                new Vector3(0f, 1f, -t).normalized,
                new Vector3(t, 0f, -1f).normalized,
                new Vector3(t, 0f, 1f).normalized,
                new Vector3(-t, 0f, -1f).normalized,
                new Vector3(-t, 0f, 1f).normalized
            };

            var tris = new List<int>(60) {
                0, 11, 5,   0, 5, 1,    0, 1, 7,    0, 7, 10,   0, 10, 11,
                1, 5, 9,    5, 11, 4,   11, 10, 2,  10, 7, 6,   7, 1, 8,
                3, 9, 4,    3, 4, 2,    3, 2, 6,    3, 6, 8,    3, 8, 9,
                4, 9, 5,    2, 4, 11,   6, 2, 10,   8, 6, 7,    9, 8, 1
            };

            for (int i = 0; i < tris.Count; i += 3) {
                Vector3 a = dirs[tris[i]];
                Vector3 b = dirs[tris[i + 1]];
                Vector3 c = dirs[tris[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) {
                    (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
                }
            }

            var midpointCache = new Dictionary<ulong, int>(256);
            for (int s = 0; s < level; s++) {
                midpointCache.Clear();
                var nextTris = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3) {
                    int i0 = tris[i];
                    int i1 = tris[i + 1];
                    int i2 = tris[i + 2];

                    int m01 = GetOrCreateMidpoint(i0, i1, dirs, midpointCache);
                    int m12 = GetOrCreateMidpoint(i1, i2, dirs, midpointCache);
                    int m20 = GetOrCreateMidpoint(i2, i0, dirs, midpointCache);

                    nextTris.Add(i0);  nextTris.Add(m01); nextTris.Add(m20);
                    nextTris.Add(i1);  nextTris.Add(m12); nextTris.Add(m01);
                    nextTris.Add(i2);  nextTris.Add(m20); nextTris.Add(m12);
                    nextTris.Add(m01); nextTris.Add(m12); nextTris.Add(m20);
                }

                tris = nextTris;
            }

            var finalNormals = new List<Vector3>(dirs);
            var finalUvs = new List<Vector2>(dirs.Count);
            for (int i = 0; i < dirs.Count; i++) {
                Vector3 n = dirs[i];
                float u = Mathf.Atan2(n.z, n.x) / (Mathf.PI * 2f) + 0.5f;
                float v = Mathf.Asin(Mathf.Clamp(n.y, -1f, 1f)) / Mathf.PI + 0.5f;
                finalUvs.Add(new Vector2(u, v));
            }

            var seamDupes = new Dictionary<int, int>(32);
            for (int i = 0; i < tris.Count; i += 3) {
                int ia = tris[i];
                int ib = tris[i + 1];
                int ic = tris[i + 2];
                float ua = finalUvs[ia].x;
                float ub = finalUvs[ib].x;
                float uc = finalUvs[ic].x;

                float maxU = Mathf.Max(ua, Mathf.Max(ub, uc));
                float minU = Mathf.Min(ua, Mathf.Min(ub, uc));
                if (maxU - minU > 0.5f) {
                    if (ua < 0.25f) {
                        tris[i] = GetOrCreateSeamDuplicate(ia, finalNormals, finalUvs, seamDupes);
                    }

                    if (ub < 0.25f) {
                        tris[i + 1] = GetOrCreateSeamDuplicate(ib, finalNormals, finalUvs, seamDupes);
                    }

                    if (uc < 0.25f) {
                        tris[i + 2] = GetOrCreateSeamDuplicate(ic, finalNormals, finalUvs, seamDupes);
                    }
                }
            }

            int vertCount = finalNormals.Count;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            for (int i = 0; i < vertCount; i++) {
                Vector3 n = finalNormals[i];
                vertices[i] = n * 0.5f;
                normals[i] = n;
                uvs[i] = finalUvs[i];
                colors[i] = Color.white;
            }

            var mesh = new Mesh { name = "FxStudio_GeodesicSphere" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int GetOrCreateMidpoint(
            int a,
            int b,
            List<Vector3> dirs,
            Dictionary<ulong, int> cache) {
            uint lo = (uint)Mathf.Min(a, b);
            uint hi = (uint)Mathf.Max(a, b);
            ulong key = ((ulong)lo << 32) | hi;
            if (cache.TryGetValue(key, out int existing)) {
                return existing;
            }

            Vector3 mid = (dirs[a] + dirs[b]).normalized;
            int idx = dirs.Count;
            dirs.Add(mid);
            cache[key] = idx;
            return idx;
        }

        private static int GetOrCreateSeamDuplicate(
            int sourceIndex,
            List<Vector3> normals,
            List<Vector2> uvs,
            Dictionary<int, int> seamDupes) {
            if (seamDupes.TryGetValue(sourceIndex, out int existing)) {
                return existing;
            }

            int dupIdx = normals.Count;
            normals.Add(normals[sourceIndex]);
            Vector2 uv = uvs[sourceIndex];
            uvs.Add(new Vector2(uv.x + 1f, uv.y));
            seamDupes[sourceIndex] = dupIdx;
            return dupIdx;
        }

        public static Mesh BuildMesh3D(Mesh3DShape shape, float coneTopRatio = 0.15f, float torusTubeRatio = 0.22f) {
            return shape switch {
                Mesh3DShape.Sphere => BuildUvSphereMesh(16, 24),
                Mesh3DShape.Hemisphere => BuildHemisphereMesh(10, 24),
                Mesh3DShape.Cylinder => BuildTaperedCylinderMesh(1f, 1f, 1, 24, "FxStudio_Cylinder3D"),
                Mesh3DShape.Cone => BuildTaperedCylinderMesh(1f, coneTopRatio, 2, 24, "FxStudio_Cone3D"),
                Mesh3DShape.Torus => BuildTorusMesh(24, 14, torusTubeRatio),
                Mesh3DShape.GeodesicSphere => BuildGeodesicSphereMesh(3),
                Mesh3DShape.PlanarDisc => BuildPlanarDiscMesh(),
                Mesh3DShape.BillboardQuad => BuildBillboardQuadMesh(),
                _ => throw new FxStudioBuildException($"Unsupported Mesh3DShape '{shape}'.")
            };
        }

        public static Mesh BuildHemisphereMesh(int rings, int segments) {
            int vertCount = (rings + 1) * (segments + 1);
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[rings * segments * 6];

            int vIdx = 0;
            for (int r = 0; r <= rings; r++) {
                float v = r / (float)rings;
                float phi = v * (Mathf.PI * 0.5f);
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int s = 0; s <= segments; s++) {
                    float u = s / (float)segments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(
                        sinPhi * Mathf.Cos(theta),
                        cosPhi,
                        sinPhi * Mathf.Sin(theta));

                    vertices[vIdx] = n * 0.5f;
                    normals[vIdx] = n;
                    uvs[vIdx] = new Vector2(u, 1f - v);
                    colors[vIdx] = Color.white;
                    vIdx++;
                }
            }

            int tIdx = 0;
            int stride = segments + 1;
            for (int r = 0; r < rings; r++) {
                for (int s = 0; s < segments; s++) {
                    int a = r * stride + s;
                    int b = a + stride;
                    indices[tIdx++] = a;
                    indices[tIdx++] = a + 1;
                    indices[tIdx++] = b;
                    indices[tIdx++] = a + 1;
                    indices[tIdx++] = b + 1;
                    indices[tIdx++] = b;
                }
            }

            var mesh = new Mesh { name = "FxStudio_Hemisphere3D" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildTaperedCylinderMesh(
            float bottomScale,
            float topScale,
            int verticalSegments,
            int radialSegments,
            string meshName) {
            int vSegs = Mathf.Max(1, verticalSegments);
            int rSegs = Mathf.Max(3, radialSegments);
            int vertCount = (vSegs + 1) * (rSegs + 1);
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[vSegs * rSegs * 6];

            float bottomR = 0.5f * Mathf.Max(0f, bottomScale);
            float topR = 0.5f * Mathf.Max(0f, topScale);
            float slopeY = bottomR - topR;

            int vIdx = 0;
            for (int r = 0; r <= vSegs; r++) {
                float y = r / (float)vSegs;
                float radius = Mathf.Lerp(bottomR, topR, y);

                for (int s = 0; s <= rSegs; s++) {
                    float u = s / (float)rSegs;
                    float theta = u * Mathf.PI * 2f;
                    float cos = Mathf.Cos(theta);
                    float sin = Mathf.Sin(theta);

                    vertices[vIdx] = new Vector3(cos * radius, y, sin * radius);
                    normals[vIdx] = new Vector3(cos, slopeY, sin).normalized;
                    uvs[vIdx] = new Vector2(u, y);
                    colors[vIdx] = Color.white;
                    vIdx++;
                }
            }

            int tIdx = 0;
            int stride = rSegs + 1;
            for (int r = 0; r < vSegs; r++) {
                for (int s = 0; s < rSegs; s++) {
                    int a = r * stride + s;
                    int b = a + stride;
                    indices[tIdx++] = a;
                    indices[tIdx++] = b;
                    indices[tIdx++] = a + 1;
                    indices[tIdx++] = a + 1;
                    indices[tIdx++] = b;
                    indices[tIdx++] = b + 1;
                }
            }

            var mesh = new Mesh { name = meshName };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Mesh BuildTorusMesh(int majorSegments, int minorSegments, float tubeRatio) {
            int maj = Mathf.Max(8, majorSegments);
            int min = Mathf.Max(6, minorSegments);
            float minorR = Mathf.Clamp(tubeRatio, 0.04f, 0.48f) * 0.5f;
            float majorR = 0.5f - minorR;

            int vertCount = (maj + 1) * (min + 1);
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var indices = new int[maj * min * 6];

            int vIdx = 0;
            for (int i = 0; i <= maj; i++) {
                float u = i / (float)maj;
                float phi = u * Mathf.PI * 2f;
                float cosPhi = Mathf.Cos(phi);
                float sinPhi = Mathf.Sin(phi);
                Vector3 center = new Vector3(cosPhi * majorR, 0f, sinPhi * majorR);
                Vector3 radialOut = new Vector3(cosPhi, 0f, sinPhi);

                for (int j = 0; j <= min; j++) {
                    float v = j / (float)min;
                    float theta = v * Mathf.PI * 2f;
                    float cosTheta = Mathf.Cos(theta);
                    float sinTheta = Mathf.Sin(theta);

                    Vector3 normal = radialOut * cosTheta + Vector3.up * sinTheta;
                    vertices[vIdx] = center + normal * minorR;
                    normals[vIdx] = normal;
                    uvs[vIdx] = new Vector2(u, v);
                    colors[vIdx] = Color.white;
                    vIdx++;
                }
            }

            int tIdx = 0;
            int stride = min + 1;
            for (int i = 0; i < maj; i++) {
                for (int j = 0; j < min; j++) {
                    int a = i * stride + j;
                    int nextTheta = a + 1;
                    int nextPhi = a + stride;
                    int nextBoth = nextPhi + 1;

                    indices[tIdx++] = a;
                    indices[tIdx++] = nextTheta;
                    indices[tIdx++] = nextPhi;
                    indices[tIdx++] = nextTheta;
                    indices[tIdx++] = nextBoth;
                    indices[tIdx++] = nextPhi;
                }
            }

            var mesh = new Mesh { name = "FxStudio_Torus3D" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
