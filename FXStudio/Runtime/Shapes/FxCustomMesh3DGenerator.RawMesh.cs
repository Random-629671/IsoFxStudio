using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public static partial class FxCustomMesh3DGenerator {
        private static void GenerateRawMesh(
            CustomMesh3DSpec spec,
            CustomMesh3DCommand cmd,
            GeometryBuffer outBuf) {
            int vCount = cmd.RawVertexCount;
            int tCount = cmd.RawTriangleCount;
            if (vCount < 3 || tCount < 3) {
                throw new FxStudioBuildException($"RawMesh in CustomMesh3D '{spec.Name}' has empty geometry.");
            }

            int vStart = cmd.RawVertexStartIndex;
            int tStart = cmd.RawTriangleStartIndex;

            var verts = new Vector3[vCount];
            for (int i = 0; i < vCount; i++) {
                verts[i] = spec.RawVertices[vStart + i];
            }

            var tris = new int[tCount];
            for (int i = 0; i < tCount; i++) {
                tris[i] = spec.RawTriangles[tStart + i];
            }

            Vector2[] uvs = cmd.HasRawUvs
                ? SliceUvs(spec, cmd.RawUvStartIndex, vCount)
                : GenerateFallbackUvs(verts);

            Vector3[] normals = cmd.HasRawNormals
                ? SliceAndNormalizeNormals(spec, cmd.RawNormalStartIndex, vCount)
                : ComputeSmoothNormals(verts, tris);

            Vector4[] tangents = cmd.HasRawTangents
                ? SliceAndNormalizeTangents(spec, cmd.RawTangentStartIndex, vCount)
                : ComputeLengyelTangents(verts, normals, uvs, tris);

            for (int i = 0; i < vCount; i++) {
                Color color = cmd.HasRawColors
                    ? (Color)spec.RawColors[cmd.RawColorStartIndex + i]
                    : Color.white;
                outBuf.AddVertex(verts[i], normals[i], uvs[i], color);
                outBuf.Tangents.Add(tangents[i]);
                if (cmd.HasRawUv2s) {
                    outBuf.Uv2s.Add(spec.RawUv2s[cmd.RawUv2StartIndex + i]);
                }
            }

            outBuf.HasTangents = true;
            outBuf.HasUv2 = cmd.HasRawUv2s;

            for (int i = 0; i < tCount; i += 3) {
                outBuf.AddTriangle(tris[i], tris[i + 1], tris[i + 2]);
            }
        }

        private static Vector2[] SliceUvs(CustomMesh3DSpec spec, int start, int count) {
            var arr = new Vector2[count];
            for (int i = 0; i < count; i++) {
                arr[i] = spec.RawUvs[start + i];
            }

            return arr;
        }

        private static Vector3[] SliceAndNormalizeNormals(CustomMesh3DSpec spec, int start, int count) {
            var arr = new Vector3[count];
            for (int i = 0; i < count; i++) {
                Vector3 n = spec.RawNormals[start + i];
                arr[i] = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.up;
            }

            return arr;
        }

        private static Vector4[] SliceAndNormalizeTangents(CustomMesh3DSpec spec, int start, int count) {
            var arr = new Vector4[count];
            for (int i = 0; i < count; i++) {
                Vector4 t = spec.RawTangents[start + i];
                Vector3 dir = new Vector3(t.x, t.y, t.z);
                dir = dir.sqrMagnitude > 1e-10f ? dir.normalized : Vector3.right;
                float w = t.w < 0f ? -1f : 1f;
                arr[i] = new Vector4(dir.x, dir.y, dir.z, w);
            }

            return arr;
        }

        private static Vector2[] GenerateFallbackUvs(Vector3[] verts) {
            Vector3 min = verts[0];
            Vector3 max = verts[0];
            for (int i = 1; i < verts.Length; i++) {
                Vector3 p = verts[i];
                if (p.x < min.x) min.x = p.x;
                if (p.y < min.y) min.y = p.y;
                if (p.z < min.z) min.z = p.z;
                if (p.x > max.x) max.x = p.x;
                if (p.y > max.y) max.y = p.y;
                if (p.z > max.z) max.z = p.z;
            }

            Vector3 size = max - min;
            float maxSpan = Mathf.Max(size.x, Mathf.Max(size.y, Mathf.Max(size.z, 1e-4f)));
            var uvs = new Vector2[verts.Length];

            bool flatY = size.y < maxSpan * 0.05f;
            bool flatZ = size.z < maxSpan * 0.05f;
            bool flatX = size.x < maxSpan * 0.05f;

            for (int i = 0; i < verts.Length; i++) {
                Vector3 rel = verts[i] - min;
                if (flatY) {
                    uvs[i] = new Vector2(rel.x / maxSpan, rel.z / maxSpan);
                } else if (flatZ) {
                    uvs[i] = new Vector2(rel.x / maxSpan, rel.y / maxSpan);
                } else if (flatX) {
                    uvs[i] = new Vector2(rel.z / maxSpan, rel.y / maxSpan);
                } else {
                    float inv = 1f / (maxSpan * 1.5f);
                    uvs[i] = new Vector2((rel.x + rel.z * 0.5f) * inv, (rel.y + rel.z * 0.5f) * inv);
                }
            }

            return uvs;
        }

        private static Vector3[] ComputeSmoothNormals(Vector3[] verts, int[] tris) {
            var normals = new Vector3[verts.Length];
            for (int t = 0; t < tris.Length; t += 3) {
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];
                Vector3 faceCross = Vector3.Cross(verts[i1] - verts[i0], verts[i2] - verts[i0]);
                normals[i0] += faceCross;
                normals[i1] += faceCross;
                normals[i2] += faceCross;
            }

            for (int i = 0; i < normals.Length; i++) {
                normals[i] = normals[i].sqrMagnitude > 1e-12f ? normals[i].normalized : Vector3.up;
            }

            return normals;
        }

        private static Vector4[] ComputeLengyelTangents(
            Vector3[] verts,
            Vector3[] normals,
            Vector2[] uvs,
            int[] tris) {
            int vertCount = verts.Length;
            var tan1 = new Vector3[vertCount];
            var tan2 = new Vector3[vertCount];

            for (int t = 0; t < tris.Length; t += 3) {
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];

                Vector3 v0 = verts[i0];
                Vector3 v1 = verts[i1];
                Vector3 v2 = verts[i2];

                Vector2 w0 = uvs[i0];
                Vector2 w1 = uvs[i1];
                Vector2 w2 = uvs[i2];

                Vector3 e1 = v1 - v0;
                Vector3 e2 = v2 - v0;
                float s1 = w1.x - w0.x;
                float s2 = w2.x - w0.x;
                float t1 = w1.y - w0.y;
                float t2 = w2.y - w0.y;

                float denom = s1 * t2 - s2 * t1;
                if (Mathf.Abs(denom) <= 1e-8f) {
                    continue;
                }

                float r = 1f / denom;
                Vector3 sdir = (e1 * t2 - e2 * t1) * r;
                Vector3 tdir = (e2 * s1 - e1 * s2) * r;

                tan1[i0] += sdir;
                tan1[i1] += sdir;
                tan1[i2] += sdir;

                tan2[i0] += tdir;
                tan2[i1] += tdir;
                tan2[i2] += tdir;
            }

            var tangents = new Vector4[vertCount];
            for (int i = 0; i < vertCount; i++) {
                Vector3 n = normals[i];
                Vector3 t = tan1[i];
                Vector3 ortho = t - n * Vector3.Dot(n, t);
                float w;
                if (ortho.sqrMagnitude > 1e-10f) {
                    ortho.Normalize();
                    w = Vector3.Dot(Vector3.Cross(n, t), tan2[i]) < 0f ? -1f : 1f;
                } else {
                    BuildOrthonormalBasis(n, out ortho, out _);
                    w = 1f;
                }

                tangents[i] = new Vector4(ortho.x, ortho.y, ortho.z, w);
            }

            return tangents;
        }
    }
}
