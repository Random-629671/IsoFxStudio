using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Shapes {
    public static partial class FxCustomMesh3DGenerator {
        private sealed class GeometryBuffer {
            public readonly List<Vector3> Vertices = new List<Vector3>(256);
            public readonly List<Vector3> Normals = new List<Vector3>(256);
            public readonly List<Vector2> Uvs = new List<Vector2>(256);
            public readonly List<Vector2> Uv2s = new List<Vector2>(0);
            public readonly List<Color> Colors = new List<Color>(256);
            public readonly List<Vector4> Tangents = new List<Vector4>(0);
            public readonly List<int> Triangles = new List<int>(512);
            public bool HasUv2;
            public bool HasTangents;

            public void Clear() {
                Vertices.Clear();
                Normals.Clear();
                Uvs.Clear();
                Uv2s.Clear();
                Colors.Clear();
                Tangents.Clear();
                Triangles.Clear();
                HasUv2 = false;
                HasTangents = false;
            }

            public int AddVertex(Vector3 pos, Vector3 normal, Vector2 uv) {
                return AddVertex(pos, normal, uv, Color.white);
            }

            public int AddVertex(Vector3 pos, Vector3 normal, Vector2 uv, Color color) {
                if (float.IsNaN(pos.x) || float.IsInfinity(pos.x) ||
                    float.IsNaN(pos.y) || float.IsInfinity(pos.y) ||
                    float.IsNaN(pos.z) || float.IsInfinity(pos.z)) {
                    throw new FxStudioBuildException($"CustomMesh3D generated non-finite vertex position {pos}.");
                }

                int idx = Vertices.Count;
                Vertices.Add(pos);
                Normals.Add(normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up);
                Uvs.Add(uv);
                Colors.Add(color);
                return idx;
            }

            public void AddTriangle(int a, int b, int c) {
                Triangles.Add(a);
                Triangles.Add(b);
                Triangles.Add(c);
            }
        }

        public static Mesh Generate(CustomMesh3DSpec spec, out CustomMesh3DMetrics metrics) {
            if (spec == null) {
                throw new FxStudioBuildException("CustomMesh3DSpec cannot be null.");
            }

            var total = new GeometryBuffer();
            var local = new GeometryBuffer();

            for (int i = 0; i < spec.Commands.Count; i++) {
                CustomMesh3DCommand cmd = spec.Commands[i];
                local.Clear();

                switch (cmd.Kind) {
                    case CustomMesh3DCommandKind.RawMesh:
                        GenerateRawMesh(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Lathe:
                        GenerateLathe(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Extrude2D:
                        GenerateExtrude2D(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.SweepTube:
                        GenerateSweepTube(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Loft:
                        GenerateLoft(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Cylinder:
                        GenerateCylinder(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Cone:
                        GenerateCone(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Box:
                        GenerateBox(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Polyhedron:
                        GeneratePolyhedron(spec, cmd, local);
                        break;
                    case CustomMesh3DCommandKind.Plane:
                        GeneratePlane(spec, cmd, local);
                        break;
                    default:
                        throw new FxStudioBuildException($"Unsupported CustomMesh3DCommandKind '{cmd.Kind}'.");
                }

                if (local.Vertices.Count == 0 || local.Triangles.Count == 0) {
                    throw new FxStudioBuildException(
                        $"CustomMesh3D '{spec.Name}' command[{i}] ({cmd.Kind}) generated empty geometry.");
                }

                ApplyMeshModifiers(spec, cmd, local);

                if (cmd.HasRegionColor && !cmd.HeightVertexColor.Enabled) {
                    Color paint = cmd.RegionColor;
                    for (int v = 0; v < local.Colors.Count; v++) {
                        local.Colors[v] = paint;
                    }
                }

                if (cmd.HasTransform) {
                    ApplyTransform(local, cmd.Offset, cmd.EulerDeg, cmd.Scale);
                }

                AppendWithRadialRepeat(spec.Name, cmd, local, total);
            }

            if (total.Vertices.Count == 0 || total.Triangles.Count == 0) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D '{spec.Name}' produced empty mesh geometry.");
            }

            ValidateBudgetLimits(spec.Name, total.Vertices.Count, total.Triangles.Count / 3);

            var mesh = new Mesh {
                name = $"FxStudio_CustomMesh3D_{spec.Name}",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = IndexFormat.UInt16
            };

            mesh.SetVertices(total.Vertices);
            mesh.SetNormals(total.Normals);
            mesh.SetUVs(0, total.Uvs);
            if (total.HasUv2 && total.Uv2s.Count == total.Vertices.Count) {
                mesh.SetUVs(1, total.Uv2s);
            }

            mesh.SetColors(total.Colors);
            if (total.HasTangents && total.Tangents.Count == total.Vertices.Count) {
                mesh.SetTangents(total.Tangents);
            }

            mesh.SetTriangles(total.Triangles, 0, calculateBounds: true);

            metrics = new CustomMesh3DMetrics {
                VertexCount = total.Vertices.Count,
                TriangleCount = total.Triangles.Count / 3,
                BoundsSize = mesh.bounds.size
            };

            return mesh;
        }

        private static void GenerateLathe(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            var filtered = new List<Vector2>(cmd.PointsCount);
            for (int i = 0; i < cmd.PointsCount; i++) {
                Vector2 pt = spec.Points2D[cmd.PointsStartIndex + i];
                if (filtered.Count == 0 || Vector2.SqrMagnitude(pt - filtered[filtered.Count - 1]) > 1e-10f) {
                    filtered.Add(pt);
                }
            }

            if (filtered.Count < 2) {
                throw new FxStudioBuildException(
                    $"Lathe in CustomMesh3D '{spec.Name}' requires at least 2 distinct profile points.");
            }

            GenerateLatheFromProfile(spec.Name, filtered, cmd.RadialSegments, cmd.CapEnds, outBuf);
        }

        private static void GenerateLatheFromProfile(
            string specName,
            List<Vector2> filtered,
            int radialSegments,
            bool capEnds,
            GeometryBuffer outBuf) {
            int segCount = filtered.Count - 1;
            var segLengths = new float[segCount];
            var segNormals = new Vector2[segCount];
            var cumDist = new float[filtered.Count];
            float totalLen = 0f;
            float maxRadius = 0f;

            Vector2 first = filtered[0];
            Vector2 last = filtered[filtered.Count - 1];
            bool ascending = last.y >= first.y;
            float windingSign = ascending ? 1f : -1f;

            for (int i = 0; i < filtered.Count; i++) {
                if (filtered[i].x > maxRadius) {
                    maxRadius = filtered[i].x;
                }
            }

            for (int k = 0; k < segCount; k++) {
                Vector2 d = filtered[k + 1] - filtered[k];
                float len = d.magnitude;
                segLengths[k] = len;
                cumDist[k] = totalLen;
                totalLen += len;
                segNormals[k] = len > 1e-6f
                    ? new Vector2(d.y / len, -d.x / len) * windingSign
                    : Vector2.right;
            }

            cumDist[segCount] = totalLen;
            if (totalLen < 1e-6f) {
                throw new FxStudioBuildException(
                    $"Lathe in CustomMesh3D '{specName}' profile has zero total length.");
            }

            int rSegs = Mathf.Max(3, radialSegments);
            float invTotalLen = 1f / totalLen;

            for (int k = 0; k < segCount; k++) {
                if (segLengths[k] <= 1e-6f) {
                    continue;
                }

                Vector2 p0 = filtered[k];
                Vector2 p1 = filtered[k + 1];
                bool p0Pole = p0.x <= 1e-5f;
                bool p1Pole = p1.x <= 1e-5f;
                if (p0Pole && p1Pole) {
                    continue;
                }

                Vector2 n0 = segNormals[k];
                if (k > 0 && segLengths[k - 1] > 1e-6f && Vector2.Dot(segNormals[k - 1], segNormals[k]) >= 0.65f) {
                    Vector2 avg = segNormals[k - 1] + segNormals[k];
                    if (avg.sqrMagnitude > 1e-6f) {
                        n0 = avg.normalized;
                    }
                }

                Vector2 n1 = segNormals[k];
                if (k < segCount - 1 && segLengths[k + 1] > 1e-6f && Vector2.Dot(segNormals[k], segNormals[k + 1]) >= 0.65f) {
                    Vector2 avg = segNormals[k] + segNormals[k + 1];
                    if (avg.sqrMagnitude > 1e-6f) {
                        n1 = avg.normalized;
                    }
                }

                float v0 = cumDist[k] * invTotalLen;
                float v1 = cumDist[k + 1] * invTotalLen;

                int baseStart = outBuf.Vertices.Count;
                for (int s = 0; s <= rSegs; s++) {
                    float u = s / (float)rSegs;
                    float theta = u * (Mathf.PI * 2f);
                    float cos = Mathf.Cos(theta);
                    float sin = Mathf.Sin(theta);

                    outBuf.AddVertex(
                        new Vector3(cos * p0.x, p0.y, sin * p0.x),
                        new Vector3(cos * n0.x, n0.y, sin * n0.x),
                        new Vector2(u, v0));
                }

                int baseEnd = outBuf.Vertices.Count;
                for (int s = 0; s <= rSegs; s++) {
                    float u = s / (float)rSegs;
                    float theta = u * (Mathf.PI * 2f);
                    float cos = Mathf.Cos(theta);
                    float sin = Mathf.Sin(theta);

                    outBuf.AddVertex(
                        new Vector3(cos * p1.x, p1.y, sin * p1.x),
                        new Vector3(cos * n1.x, n1.y, sin * n1.x),
                        new Vector2(u, v1));
                }

                for (int s = 0; s < rSegs; s++) {
                    int a = baseStart + s;
                    int b = baseEnd + s;
                    int c = a + 1;
                    int d = b + 1;

                    if (ascending) {
                        if (!p0Pole) {
                            outBuf.AddTriangle(a, b, c);
                        }

                        if (!p1Pole) {
                            outBuf.AddTriangle(c, b, d);
                        }
                    } else {
                        if (!p0Pole) {
                            outBuf.AddTriangle(a, c, b);
                        }

                        if (!p1Pole) {
                            outBuf.AddTriangle(c, d, b);
                        }
                    }
                }
            }

            if (capEnds) {
                float sideTexelDensity = Mathf.Sqrt(Mathf.Max(1e-4f, (Mathf.PI * 2f * Mathf.Max(0.05f, maxRadius)) * totalLen));

                if (first.x > 1e-4f) {
                    AddLatheDiscCap(outBuf, first.x, first.y, rSegs, faceUp: !ascending, sideTexelDensity);
                }

                if (last.x > 1e-4f) {
                    AddLatheDiscCap(outBuf, last.x, last.y, rSegs, faceUp: ascending, sideTexelDensity);
                }
            }
        }

        private static void AddLatheDiscCap(
            GeometryBuffer outBuf,
            float radius,
            float y,
            int radialSegments,
            bool faceUp,
            float sideTexelDensity) {
            Vector3 normal = faceUp ? Vector3.up : Vector3.down;
            float uvRadius = Mathf.Clamp(radius / Mathf.Max(1e-4f, sideTexelDensity), 0.03f, 0.48f);
            int centerIdx = outBuf.AddVertex(new Vector3(0f, y, 0f), normal, new Vector2(0.5f, 0.5f));
            int rimStart = outBuf.Vertices.Count;

            for (int s = 0; s <= radialSegments; s++) {
                float u = s / (float)radialSegments;
                float theta = u * (Mathf.PI * 2f);
                float cos = Mathf.Cos(theta);
                float sin = Mathf.Sin(theta);
                outBuf.AddVertex(
                    new Vector3(cos * radius, y, sin * radius),
                    normal,
                    new Vector2(0.5f + cos * uvRadius, 0.5f + sin * uvRadius));
            }

            for (int s = 0; s < radialSegments; s++) {
                int v0 = rimStart + s;
                int v1 = rimStart + s + 1;
                if (faceUp) {
                    outBuf.AddTriangle(centerIdx, v1, v0);
                } else {
                    outBuf.AddTriangle(centerIdx, v0, v1);
                }
            }
        }

        private static void BuildParallelTransportFrames(
            IReadOnlyList<Vector3> pts,
            string errorLabel,
            out float[] arcLen,
            out float totalLen,
            out Vector3[] tangents,
            out Vector3[] frameNormals,
            out Vector3[] frameBinormals) {
            int pointCount = pts.Count;
            arcLen = new float[pointCount];
            totalLen = 0f;
            for (int i = 1; i < pointCount; i++) {
                totalLen += Vector3.Distance(pts[i - 1], pts[i]);
                arcLen[i] = totalLen;
            }

            if (totalLen < 1e-5f) {
                throw new FxStudioBuildException($"{errorLabel} spine has zero total length.");
            }

            tangents = new Vector3[pointCount];
            frameNormals = new Vector3[pointCount];
            frameBinormals = new Vector3[pointCount];

            for (int i = 0; i < pointCount; i++) {
                Vector3 tan;
                if (i == 0) {
                    tan = pts[1] - pts[0];
                } else if (i == pointCount - 1) {
                    tan = pts[i] - pts[i - 1];
                } else {
                    Vector3 dPrev = pts[i] - pts[i - 1];
                    Vector3 dNext = pts[i + 1] - pts[i];
                    Vector3 nPrev = dPrev.sqrMagnitude > 1e-10f ? dPrev.normalized : Vector3.forward;
                    Vector3 nNext = dNext.sqrMagnitude > 1e-10f ? dNext.normalized : nPrev;
                    tan = nPrev + nNext;
                    if (tan.sqrMagnitude < 1e-6f) {
                        tan = nPrev;
                    }
                }

                tangents[i] = tan.sqrMagnitude > 1e-8f ? tan.normalized : Vector3.forward;
            }

            BuildOrthonormalBasis(tangents[0], out Vector3 initN, out Vector3 initB);
            frameNormals[0] = initN;
            frameBinormals[0] = initB;

            for (int i = 1; i < pointCount; i++) {
                Vector3 prevN = frameNormals[i - 1];
                Vector3 tCur = tangents[i];
                Vector3 projected = prevN - tCur * Vector3.Dot(prevN, tCur);
                if (projected.sqrMagnitude < 1e-6f) {
                    projected = Vector3.Cross(frameBinormals[i - 1], tCur);
                    if (projected.sqrMagnitude < 1e-6f) {
                        BuildOrthonormalBasis(tCur, out projected, out _);
                    }
                }

                frameNormals[i] = projected.normalized;
                Vector3 crossB = Vector3.Cross(tCur, frameNormals[i]);
                if (crossB.sqrMagnitude < 1e-8f) {
                    BuildOrthonormalBasis(tCur, out frameNormals[i], out frameBinormals[i]);
                } else {
                    frameBinormals[i] = crossB.normalized;
                }
            }
        }

        private static void GenerateSweepTube(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            var pts = new List<Vector3>(cmd.PointsCount);
            for (int i = 0; i < cmd.PointsCount; i++) {
                Vector3 pt = spec.Points3D[cmd.PointsStartIndex + i];
                if (pts.Count == 0 || Vector3.Distance(pt, pts[pts.Count - 1]) > 1e-5f) {
                    pts.Add(pt);
                }
            }

            if (pts.Count < 2) {
                throw new FxStudioBuildException(
                    $"SweepTube in CustomMesh3D '{spec.Name}' requires at least 2 distinct spine points.");
            }

            GenerateTubeAlongSpine(
                $"SweepTube in CustomMesh3D '{spec.Name}'",
                pts,
                cmd.StartRadius,
                cmd.EndRadius,
                cmd.RadiusCurve,
                cmd.RadialSegments,
                cmd.CapEnds,
                cmd.CapStart,
                outBuf);
        }

        private static void GenerateTubeAlongSpine(
            string errorLabel,
            IReadOnlyList<Vector3> pts,
            float startRadius,
            float endRadius,
            AnimationCurve radiusCurve,
            int radialSegments,
            bool capEnds,
            bool capStart,
            GeometryBuffer outBuf) {
            BuildParallelTransportFrames(
                pts,
                errorLabel,
                out float[] arcLen,
                out float totalLen,
                out Vector3[] tangents,
                out Vector3[] frameNormals,
                out Vector3[] frameBinormals);

            int pointCount = pts.Count;
            var radii = new float[pointCount];
            float maxRadius = 0f;

            for (int i = 0; i < pointCount; i++) {
                float t = arcLen[i] / totalLen;
                float curveMul = radiusCurve != null ? Mathf.Max(0f, radiusCurve.Evaluate(t)) : 1f;
                radii[i] = Mathf.Max(0f, Mathf.Lerp(startRadius, endRadius, t) * curveMul);
                if (radii[i] > maxRadius) {
                    maxRadius = radii[i];
                }
            }

            int rSegs = Mathf.Max(3, radialSegments);
            int ringStride = rSegs + 1;
            int baseVertOffset = outBuf.Vertices.Count;

            for (int i = 0; i < pointCount; i++) {
                float v = arcLen[i] / totalLen;
                float r = radii[i];
                float slope;
                if (i == 0) {
                    slope = (radii[1] - radii[0]) / Mathf.Max(1e-4f, arcLen[1] - arcLen[0]);
                } else if (i == pointCount - 1) {
                    slope = (radii[i] - radii[i - 1]) / Mathf.Max(1e-4f, arcLen[i] - arcLen[i - 1]);
                } else {
                    slope = (radii[i + 1] - radii[i - 1]) / Mathf.Max(1e-4f, arcLen[i + 1] - arcLen[i - 1]);
                }

                Vector3 center = pts[i];
                Vector3 n = frameNormals[i];
                Vector3 b = frameBinormals[i];
                Vector3 tan = tangents[i];

                for (int j = 0; j <= rSegs; j++) {
                    float u = j / (float)rSegs;
                    float theta = u * (Mathf.PI * 2f);
                    Vector3 radialDir = n * Mathf.Cos(theta) + b * Mathf.Sin(theta);
                    Vector3 rawNormal = radialDir - tan * slope;
                    Vector3 vertNormal = rawNormal.sqrMagnitude > 1e-8f ? rawNormal.normalized : radialDir;
                    outBuf.AddVertex(center + radialDir * r, vertNormal, new Vector2(u, v));
                }
            }

            for (int i = 0; i < pointCount - 1; i++) {
                int rowBase = baseVertOffset + i * ringStride;
                int nextRowBase = rowBase + ringStride;
                for (int j = 0; j < rSegs; j++) {
                    int v00 = rowBase + j;
                    int v01 = rowBase + j + 1;
                    int v10 = nextRowBase + j;
                    int v11 = nextRowBase + j + 1;

                    outBuf.AddTriangle(v00, v01, v10);
                    outBuf.AddTriangle(v01, v11, v10);
                }
            }

            float sideTexelDensity = Mathf.Sqrt(Mathf.Max(1e-4f, (Mathf.PI * 2f * Mathf.Max(0.02f, maxRadius)) * totalLen));

            if (capEnds && radii[pointCount - 1] > 1e-4f) {
                AddSweepEndCap(
                    outBuf,
                    pts[pointCount - 1],
                    frameNormals[pointCount - 1],
                    frameBinormals[pointCount - 1],
                    tangents[pointCount - 1],
                    radii[pointCount - 1],
                    rSegs,
                    sideTexelDensity);
            }

            if (capStart && radii[0] > 1e-4f) {
                AddSweepEndCap(
                    outBuf,
                    pts[0],
                    frameNormals[0],
                    frameBinormals[0],
                    -tangents[0],
                    radii[0],
                    rSegs,
                    sideTexelDensity);
            }
        }

        private static void AddFacetTriangle(
            GeometryBuffer outBuf,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector2 uvA,
            Vector2 uvB,
            Vector2 uvC) {
            Vector3 faceNormal = Vector3.Cross(b - a, c - a);
            faceNormal = faceNormal.sqrMagnitude > 1e-8f ? faceNormal.normalized : Vector3.up;

            int i0 = outBuf.AddVertex(a, faceNormal, uvA, Color.white);
            int i1 = outBuf.AddVertex(b, faceNormal, uvB, Color.white);
            int i2 = outBuf.AddVertex(c, faceNormal, uvC, Color.white);
            outBuf.AddTriangle(i0, i1, i2);
        }

        private static void AddSweepEndCap(
            GeometryBuffer outBuf,
            Vector3 center,
            Vector3 frameNormal,
            Vector3 frameBinormal,
            Vector3 capNormal,
            float radius,
            int radialSegments,
            float sideTexelDensity) {
            float uvRadius = Mathf.Clamp(radius / Mathf.Max(1e-4f, sideTexelDensity), 0.03f, 0.48f);
            int centerIdx = outBuf.AddVertex(center, capNormal, new Vector2(0.5f, 0.5f));
            int rimStart = outBuf.Vertices.Count;

            for (int j = 0; j <= radialSegments; j++) {
                float u = j / (float)radialSegments;
                float theta = u * (Mathf.PI * 2f);
                float cos = Mathf.Cos(theta);
                float sin = Mathf.Sin(theta);
                Vector3 radialDir = frameNormal * cos + frameBinormal * sin;
                outBuf.AddVertex(
                    center + radialDir * radius,
                    capNormal,
                    new Vector2(0.5f + cos * uvRadius, 0.5f + sin * uvRadius));
            }

            bool forwardCap = Vector3.Dot(Vector3.Cross(frameNormal, frameBinormal), capNormal) >= 0f;
            for (int j = 0; j < radialSegments; j++) {
                int v0 = rimStart + j;
                int v1 = rimStart + j + 1;
                if (forwardCap) {
                    outBuf.AddTriangle(centerIdx, v0, v1);
                } else {
                    outBuf.AddTriangle(centerIdx, v1, v0);
                }
            }
        }

        private static Vector4 ComputeOrthogonalTangent(Vector3 normal) {
            BuildOrthonormalBasis(normal, out Vector3 ortho, out _);
            return new Vector4(ortho.x, ortho.y, ortho.z, 1f);
        }

        private static void ApplyTransform(
            GeometryBuffer buf,
            Vector3 offset,
            Vector3 eulerDeg,
            Vector3 scale) {
            Vector3 safeScale = new Vector3(
                Mathf.Max(1e-4f, scale.x),
                Mathf.Max(1e-4f, scale.y),
                Mathf.Max(1e-4f, scale.z));
            Quaternion rot = Quaternion.Euler(eulerDeg);
            Matrix4x4 mat = Matrix4x4.TRS(offset, rot, safeScale);
            bool hasValidNormalMat = Mathf.Abs(mat.determinant) > 1e-10f;
            Matrix4x4 normalMat = hasValidNormalMat ? mat.inverse.transpose : Matrix4x4.identity;

            for (int i = 0; i < buf.Vertices.Count; i++) {
                buf.Vertices[i] = mat.MultiplyPoint3x4(buf.Vertices[i]);
                Vector3 n = hasValidNormalMat
                    ? normalMat.MultiplyVector(buf.Normals[i])
                    : (rot * buf.Normals[i]);
                n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
                buf.Normals[i] = n;

                if (buf.HasTangents && i < buf.Tangents.Count) {
                    Vector4 t4 = buf.Tangents[i];
                    Vector3 tDir = mat.MultiplyVector(new Vector3(t4.x, t4.y, t4.z));
                    tDir -= n * Vector3.Dot(n, tDir);
                    if (tDir.sqrMagnitude > 1e-8f) {
                        tDir.Normalize();
                    } else {
                        BuildOrthonormalBasis(n, out tDir, out _);
                    }

                    buf.Tangents[i] = new Vector4(tDir.x, tDir.y, tDir.z, t4.w);
                }
            }
        }

        private static void AppendWithRadialRepeat(
            string specName,
            CustomMesh3DCommand cmd,
            GeometryBuffer local,
            GeometryBuffer total) {
            int repeatCount = cmd.RadialRepeatCount > 1 ? cmd.RadialRepeatCount : 1;
            int cmdVerts = local.Vertices.Count;
            int cmdTris = local.Triangles.Count / 3;

            ValidateBudgetLimits(
                specName,
                total.Vertices.Count + cmdVerts * repeatCount,
                (total.Triangles.Count / 3) + cmdTris * repeatCount);

            if (local.HasUv2 && !total.HasUv2) {
                for (int i = 0; i < total.Vertices.Count; i++) {
                    total.Uv2s.Add(Vector2.zero);
                }

                total.HasUv2 = true;
            }

            if (local.HasTangents && !total.HasTangents) {
                for (int i = 0; i < total.Vertices.Count; i++) {
                    total.Tangents.Add(ComputeOrthogonalTangent(total.Normals[i]));
                }

                total.HasTangents = true;
            }

            if (repeatCount == 1) {
                int baseVert = total.Vertices.Count;
                total.Vertices.AddRange(local.Vertices);
                total.Normals.AddRange(local.Normals);
                total.Uvs.AddRange(local.Uvs);
                total.Colors.AddRange(local.Colors);

                if (total.HasUv2) {
                    if (local.HasUv2 && local.Uv2s.Count == cmdVerts) {
                        total.Uv2s.AddRange(local.Uv2s);
                    } else {
                        for (int i = 0; i < cmdVerts; i++) {
                            total.Uv2s.Add(Vector2.zero);
                        }
                    }
                }

                if (total.HasTangents) {
                    if (local.HasTangents && local.Tangents.Count == cmdVerts) {
                        total.Tangents.AddRange(local.Tangents);
                    } else {
                        for (int i = 0; i < cmdVerts; i++) {
                            total.Tangents.Add(ComputeOrthogonalTangent(local.Normals[i]));
                        }
                    }
                }

                for (int i = 0; i < local.Triangles.Count; i++) {
                    total.Triangles.Add(baseVert + local.Triangles[i]);
                }

                return;
            }

            Vector3 axis = cmd.RadialAxis.sqrMagnitude > 1e-6f ? cmd.RadialAxis.normalized : Vector3.up;
            Vector3 center = cmd.RadialCenter;
            float stepDeg = 360f / repeatCount;

            for (int k = 0; k < repeatCount; k++) {
                float angleDeg = cmd.RadialStartDeg + k * stepDeg;
                Quaternion rot = Quaternion.AngleAxis(angleDeg, axis);
                int baseVert = total.Vertices.Count;

                for (int v = 0; v < cmdVerts; v++) {
                    Vector3 p = center + rot * (local.Vertices[v] - center);
                    Vector3 n = (rot * local.Normals[v]).normalized;
                    total.Vertices.Add(p);
                    total.Normals.Add(n);
                    total.Uvs.Add(local.Uvs[v]);
                    total.Colors.Add(local.Colors[v]);

                    if (total.HasUv2) {
                        total.Uv2s.Add(local.HasUv2 && v < local.Uv2s.Count ? local.Uv2s[v] : Vector2.zero);
                    }

                    if (total.HasTangents) {
                        if (local.HasTangents && v < local.Tangents.Count) {
                            Vector4 lt = local.Tangents[v];
                            Vector3 rt = rot * new Vector3(lt.x, lt.y, lt.z);
                            rt -= n * Vector3.Dot(n, rt);
                            if (rt.sqrMagnitude > 1e-8f) {
                                rt.Normalize();
                            } else {
                                BuildOrthonormalBasis(n, out rt, out _);
                            }

                            total.Tangents.Add(new Vector4(rt.x, rt.y, rt.z, lt.w));
                        } else {
                            total.Tangents.Add(ComputeOrthogonalTangent(n));
                        }
                    }
                }

                for (int t = 0; t < local.Triangles.Count; t++) {
                    total.Triangles.Add(baseVert + local.Triangles[t]);
                }
            }
        }

        private static void ValidateBudgetLimits(string specName, int totalVerts, int totalTris) {
            if (totalVerts > CustomMesh3DSpec.MaxVertices) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D '{specName}' vertex count {totalVerts} exceeds maximum {CustomMesh3DSpec.MaxVertices}.");
            }

            if (totalTris > CustomMesh3DSpec.MaxTriangles) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D '{specName}' triangle count {totalTris} exceeds maximum {CustomMesh3DSpec.MaxTriangles}.");
            }
        }

        private static void BuildOrthonormalBasis(Vector3 forward, out Vector3 right, out Vector3 up) {
            Vector3 f = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(f, Vector3.up)) > 0.985f ? Vector3.forward : Vector3.up;
            Vector3 rightRaw = Vector3.Cross(upRef, f);
            right = rightRaw.sqrMagnitude > 1e-8f ? rightRaw.normalized : Vector3.right;
            Vector3 upRaw = Vector3.Cross(f, right);
            up = upRaw.sqrMagnitude > 1e-8f ? upRaw.normalized : Vector3.up;
        }
    }
}
