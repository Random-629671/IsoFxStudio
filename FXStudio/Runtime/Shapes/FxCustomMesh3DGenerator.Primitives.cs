using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public static partial class FxCustomMesh3DGenerator {
        private readonly struct SpatialBucket : IEquatable<SpatialBucket> {
            public readonly int X;
            public readonly int Y;
            public readonly int Z;

            public SpatialBucket(int x, int y, int z) {
                X = x;
                Y = y;
                Z = z;
            }

            public static SpatialBucket FromPosition(Vector3 p) {
                return new SpatialBucket(
                    Mathf.RoundToInt(p.x * 100f),
                    Mathf.RoundToInt(p.y * 100f),
                    Mathf.RoundToInt(p.z * 100f));
            }

            public Vector3 ToQuantizedPosition() {
                return new Vector3(X * 0.01f, Y * 0.01f, Z * 0.01f);
            }

            public bool Equals(SpatialBucket other) {
                return X == other.X && Y == other.Y && Z == other.Z;
            }

            public override bool Equals(object obj) {
                return obj is SpatialBucket other && Equals(other);
            }

            public override int GetHashCode() {
                unchecked {
                    int hash = X * 73856093;
                    hash ^= Y * 19349663;
                    hash ^= Z * 83492791;
                    return hash;
                }
            }
        }

        private readonly struct VertUvKey : IEquatable<VertUvKey> {
            public readonly int Index;
            public readonly int U;
            public readonly int V;

            public VertUvKey(int index, Vector2 uv) {
                Index = index;
                U = Mathf.RoundToInt(uv.x * 65536f);
                V = Mathf.RoundToInt(uv.y * 65536f);
            }

            public bool Equals(VertUvKey other) {
                return Index == other.Index && U == other.U && V == other.V;
            }

            public override bool Equals(object obj) {
                return obj is VertUvKey other && Equals(other);
            }

            public override int GetHashCode() {
                unchecked {
                    int hash = Index * 397;
                    hash = (hash * 397) ^ U;
                    hash = (hash * 397) ^ V;
                    return hash;
                }
            }
        }

        private readonly struct VertAxisKey : IEquatable<VertAxisKey> {
            public readonly int Index;
            public readonly int Axis;

            public VertAxisKey(int index, int axis) {
                Index = index;
                Axis = axis;
            }

            public bool Equals(VertAxisKey other) {
                return Index == other.Index && Axis == other.Axis;
            }

            public override bool Equals(object obj) {
                return obj is VertAxisKey other && Equals(other);
            }

            public override int GetHashCode() {
                unchecked {
                    return (Index * 397) ^ Axis;
                }
            }
        }

        private static void GenerateCylinder(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            GenerateFrustum(
                spec,
                cmd.BottomRadius,
                cmd.TopRadius,
                cmd.Height,
                cmd.RadialSegments,
                cmd.HeightSegments,
                cmd.CapBottom,
                cmd.CapTop,
                outBuf);
        }

        private static void GenerateCone(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            GenerateFrustum(
                spec,
                cmd.BottomRadius,
                0f,
                cmd.Height,
                cmd.RadialSegments,
                cmd.HeightSegments,
                cmd.CapBottom,
                capTop: false,
                outBuf);
        }

        private static void GenerateFrustum(
            CustomMesh3DSpec spec,
            float rawBottomRadius,
            float rawTopRadius,
            float height,
            int radialSegments,
            int heightSegments,
            bool capBottom,
            bool capTop,
            GeometryBuffer outBuf) {
            string specName = spec != null ? spec.Name : "CustomMesh3D";
            if (height <= 1e-5f || float.IsNaN(height) || float.IsInfinity(height)) {
                throw new FxStudioBuildException($"[{specName}] Cylinder/Cone height must be > 0 (got {height}).");
            }

            if (rawBottomRadius < 0f || rawTopRadius < 0f || float.IsNaN(rawBottomRadius) || float.IsNaN(rawTopRadius)) {
                throw new FxStudioBuildException($"[{specName}] Cylinder/Cone radii must be non-negative finite values (bottom={rawBottomRadius}, top={rawTopRadius}).");
            }

            float bottomRadius = rawBottomRadius <= 1e-6f ? 0f : rawBottomRadius;
            float topRadius = rawTopRadius <= 1e-6f ? 0f : rawTopRadius;
            if (bottomRadius == 0f && topRadius == 0f) {
                throw new FxStudioBuildException($"[{specName}] Cylinder/Cone cannot have both bottomRadius and topRadius equal to zero.");
            }

            int rSegs = Mathf.Max(3, radialSegments);
            int hSegs = Mathf.Max(1, heightSegments);

            int sideVerts = (hSegs + 1) * (rSegs + 1);
            int capVerts = ((capBottom && bottomRadius > 0f) ? (rSegs + 2) : 0) + ((capTop && topRadius > 0f) ? (rSegs + 2) : 0);
            int sideTris = 0;
            for (int y = 0; y < hSegs; y++) {
                float r0 = Mathf.Lerp(bottomRadius, topRadius, (float)y / hSegs);
                float r1 = Mathf.Lerp(bottomRadius, topRadius, (float)(y + 1) / hSegs);
                sideTris += (r0 <= 1e-6f || r1 <= 1e-6f) ? rSegs : rSegs * 2;
            }

            int capTris = ((capBottom && bottomRadius > 0f) ? rSegs : 0) + ((capTop && topRadius > 0f) ? rSegs : 0);
            ValidateBudgetLimits(specName, outBuf.Vertices.Count + sideVerts + capVerts, outBuf.Triangles.Count / 3 + sideTris + capTris);

            float slope = (bottomRadius - topRadius) / height;
            int stride = rSegs + 1;
            int baseVertStart = outBuf.Vertices.Count;

            for (int y = 0; y <= hSegs; y++) {
                float t = (float)y / hSegs;
                float py = t * height;
                float r = Mathf.Lerp(bottomRadius, topRadius, t);
                if (r <= 1e-6f) {
                    r = 0f;
                }

                for (int s = 0; s <= rSegs; s++) {
                    float u = (float)s / rSegs;
                    float theta = s == rSegs ? 0f : u * Mathf.PI * 2f;
                    float cos = Mathf.Cos(theta);
                    float sin = Mathf.Sin(theta);
                    Vector3 pos = new Vector3(cos * r, py, sin * r);
                    Vector3 normal = new Vector3(cos, slope, sin).normalized;
                    outBuf.AddVertex(pos, normal, new Vector2(u, t));
                }
            }

            for (int y = 0; y < hSegs; y++) {
                float r0 = Mathf.Lerp(bottomRadius, topRadius, (float)y / hSegs);
                float r1 = Mathf.Lerp(bottomRadius, topRadius, (float)(y + 1) / hSegs);
                if (r0 <= 1e-6f) r0 = 0f;
                if (r1 <= 1e-6f) r1 = 0f;

                int row0 = baseVertStart + y * stride;
                int row1 = row0 + stride;

                for (int s = 0; s < rSegs; s++) {
                    int a = row0 + s;
                    int b = row1 + s;
                    int c = row0 + s + 1;
                    int d = row1 + s + 1;

                    float midTheta = ((s + 0.5f) / rSegs) * Mathf.PI * 2f;
                    Vector3 outward = new Vector3(Mathf.Cos(midTheta), slope, Mathf.Sin(midTheta));

                    if (r1 == 0f) {
                        AddCheckedOutwardTriangle(outBuf, a, b, c, outward);
                    } else if (r0 == 0f) {
                        AddCheckedOutwardTriangle(outBuf, c, b, d, outward);
                    } else {
                        AddCheckedOutwardTriangle(outBuf, a, b, c, outward);
                        AddCheckedOutwardTriangle(outBuf, c, b, d, outward);
                    }
                }
            }

            if (capBottom && bottomRadius > 0f) {
                AddDiscCap(outBuf, 0f, bottomRadius, rSegs, Vector3.down);
            }

            if (capTop && topRadius > 0f) {
                AddDiscCap(outBuf, height, topRadius, rSegs, Vector3.up);
            }
        }

        private static void AddDiscCap(GeometryBuffer outBuf, float y, float radius, int rSegs, Vector3 normal) {
            int center = outBuf.AddVertex(new Vector3(0f, y, 0f), normal, new Vector2(0.5f, 0.5f));
            int rimStart = outBuf.Vertices.Count;

            for (int s = 0; s <= rSegs; s++) {
                float u = (float)s / rSegs;
                float theta = s == rSegs ? 0f : u * Mathf.PI * 2f;
                float cos = Mathf.Cos(theta);
                float sin = Mathf.Sin(theta);
                Vector3 pos = new Vector3(cos * radius, y, sin * radius);
                Vector2 uv = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);
                outBuf.AddVertex(pos, normal, uv);
            }

            bool faceDown = normal.y < 0f;
            for (int s = 0; s < rSegs; s++) {
                int v0 = rimStart + s;
                int v1 = rimStart + s + 1;
                if (faceDown) {
                    AddCheckedOutwardTriangle(outBuf, center, v0, v1, normal);
                } else {
                    AddCheckedOutwardTriangle(outBuf, center, v1, v0, normal);
                }
            }
        }

        private static void GenerateBox(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            string specName = spec != null ? spec.Name : "CustomMesh3D";
            Vector3 size = cmd.BoxSize;
            if (size.x <= 1e-5f || size.y <= 1e-5f || size.z <= 1e-5f) {
                throw new FxStudioBuildException($"[{specName}] BoxSize components must all be > 0 (got {size}).");
            }

            int segX = Mathf.Max(1, cmd.SegX);
            int segY = Mathf.Max(1, cmd.SegY);
            int segZ = Mathf.Max(1, cmd.SegZ);

            int estVerts = 2 * ((segX + 1) * (segY + 1) + (segZ + 1) * (segY + 1) + (segX + 1) * (segZ + 1));
            int estTris = 4 * (segX * segY + segZ * segY + segX * segZ);
            ValidateBudgetLimits(specName, outBuf.Vertices.Count + estVerts, outBuf.Triangles.Count / 3 + estTris);

            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;

            AddGridFace(outBuf, new Vector3(hx, -hy, hz), new Vector3(-size.x, 0f, 0f), new Vector3(0f, size.y, 0f), Vector3.forward, segX, segY);
            AddGridFace(outBuf, new Vector3(-hx, -hy, -hz), new Vector3(size.x, 0f, 0f), new Vector3(0f, size.y, 0f), Vector3.back, segX, segY);
            AddGridFace(outBuf, new Vector3(hx, -hy, -hz), new Vector3(0f, 0f, size.z), new Vector3(0f, size.y, 0f), Vector3.right, segZ, segY);
            AddGridFace(outBuf, new Vector3(-hx, -hy, hz), new Vector3(0f, 0f, -size.z), new Vector3(0f, size.y, 0f), Vector3.left, segZ, segY);
            AddGridFace(outBuf, new Vector3(-hx, hy, -hz), new Vector3(size.x, 0f, 0f), new Vector3(0f, 0f, size.z), Vector3.up, segX, segZ);
            AddGridFace(outBuf, new Vector3(-hx, -hy, hz), new Vector3(size.x, 0f, 0f), new Vector3(0f, 0f, -size.z), Vector3.down, segX, segZ);
        }

        private static void GeneratePlane(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            string specName = spec != null ? spec.Name : "CustomMesh3D";
            if (cmd.Width <= 1e-5f || cmd.Height <= 1e-5f) {
                throw new FxStudioBuildException($"[{specName}] Plane Width and Height must be > 0 (width={cmd.Width}, height={cmd.Height}).");
            }

            int segW = Mathf.Max(1, cmd.SegX);
            int segH = Mathf.Max(1, cmd.SegY);
            ValidateBudgetLimits(specName, outBuf.Vertices.Count + (segW + 1) * (segH + 1), outBuf.Triangles.Count / 3 + segW * segH * 2);

            Vector3 origin = new Vector3(-cmd.Width * 0.5f, -cmd.Height * 0.5f, 0f);
            AddGridFace(outBuf, origin, new Vector3(cmd.Width, 0f, 0f), new Vector3(0f, cmd.Height, 0f), Vector3.forward, segW, segH);
        }

        private static void AddGridFace(
            GeometryBuffer outBuf,
            Vector3 origin,
            Vector3 uAxis,
            Vector3 vAxis,
            Vector3 faceNormal,
            int uSegs,
            int vSegs) {
            int start = outBuf.Vertices.Count;
            int stride = uSegs + 1;

            for (int j = 0; j <= vSegs; j++) {
                float v = (float)j / vSegs;
                for (int i = 0; i <= uSegs; i++) {
                    float u = (float)i / uSegs;
                    Vector3 pos = origin + uAxis * u + vAxis * v;
                    outBuf.AddVertex(pos, faceNormal, new Vector2(u, v));
                }
            }

            bool flip = Vector3.Dot(Vector3.Cross(vAxis, uAxis), faceNormal) < 0f;
            for (int j = 0; j < vSegs; j++) {
                int row0 = start + j * stride;
                int row1 = row0 + stride;
                for (int i = 0; i < uSegs; i++) {
                    int a = row0 + i;
                    int b = row1 + i;
                    int c = row0 + i + 1;
                    int d = row1 + i + 1;

                    if (flip) {
                        AddCheckedOutwardTriangle(outBuf, a, c, b, faceNormal);
                        AddCheckedOutwardTriangle(outBuf, b, c, d, faceNormal);
                    } else {
                        AddCheckedOutwardTriangle(outBuf, a, b, c, faceNormal);
                        AddCheckedOutwardTriangle(outBuf, c, b, d, faceNormal);
                    }
                }
            }
        }

        private static void GeneratePolyhedron(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            string specName = spec != null ? spec.Name : "CustomMesh3D";
            if (cmd.PolyhedronRadius <= 1e-5f || float.IsNaN(cmd.PolyhedronRadius) || float.IsInfinity(cmd.PolyhedronRadius)) {
                throw new FxStudioBuildException($"[{specName}] PolyhedronRadius must be > 0 (got {cmd.PolyhedronRadius}).");
            }

            var unitVerts = new List<Vector3>();
            var tris = new List<int>();

            switch (cmd.PolyhedronKind) {
                case PolyhedronKind.Tetrahedron:
                    BuildTetrahedron(unitVerts, tris);
                    break;
                case PolyhedronKind.Octahedron:
                    BuildOctahedron(unitVerts, tris);
                    break;
                case PolyhedronKind.Icosahedron:
                    BuildIcosahedron(unitVerts, tris);
                    break;
                case PolyhedronKind.Dodecahedron:
                    BuildDodecahedron(unitVerts, tris);
                    break;
                default:
                    throw new FxStudioBuildException($"[{specName}] Unsupported PolyhedronKind: {cmd.PolyhedronKind}.");
            }

            for (int i = 0; i < unitVerts.Count; i++) {
                unitVerts[i] = unitVerts[i].normalized;
            }

            int detail = Mathf.Clamp(cmd.PolyhedronDetail, 0, 3);
            if (detail > 0) {
                SubdivideUnitSphere(unitVerts, tris, detail);
            }

            for (int t = 0; t < tris.Count; t += 3) {
                int a = tris[t];
                int b = tris[t + 1];
                int c = tris[t + 2];
                Vector3 p0 = unitVerts[a];
                Vector3 p1 = unitVerts[b];
                Vector3 p2 = unitVerts[c];
                Vector3 outward = p0 + p1 + p2;
                if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0f) {
                    tris[t + 1] = c;
                    tris[t + 2] = b;
                }
            }

            int triCount = tris.Count / 3;
            ValidateBudgetLimits(specName, outBuf.Vertices.Count + unitVerts.Count * 2, outBuf.Triangles.Count / 3 + triCount);

            float radius = cmd.PolyhedronRadius;
            var uvVertCache = new Dictionary<VertUvKey, int>(unitVerts.Count + 64);
            double signedVolume = 0.0;

            for (int t = 0; t < tris.Count; t += 3) {
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];

                Vector3 d0 = unitVerts[i0];
                Vector3 d1 = unitVerts[i1];
                Vector3 d2 = unitVerts[i2];

                Vector2 uv0 = ComputeSphericalUv(d0);
                Vector2 uv1 = ComputeSphericalUv(d1);
                Vector2 uv2 = ComputeSphericalUv(d2);

                bool p0Pole = Mathf.Abs(d0.y) > 0.9995f;
                bool p1Pole = Mathf.Abs(d1.y) > 0.9995f;
                bool p2Pole = Mathf.Abs(d2.y) > 0.9995f;

                if (p0Pole && !p1Pole && !p2Pole) {
                    FixSeamPair(ref uv1, ref uv2);
                    uv0.x = (uv1.x + uv2.x) * 0.5f;
                } else if (p1Pole && !p0Pole && !p2Pole) {
                    FixSeamPair(ref uv0, ref uv2);
                    uv1.x = (uv0.x + uv2.x) * 0.5f;
                } else if (p2Pole && !p0Pole && !p1Pole) {
                    FixSeamPair(ref uv0, ref uv1);
                    uv2.x = (uv0.x + uv1.x) * 0.5f;
                } else {
                    float minU = Mathf.Min(uv0.x, Mathf.Min(uv1.x, uv2.x));
                    float maxU = Mathf.Max(uv0.x, Mathf.Max(uv1.x, uv2.x));
                    if (maxU - minU > 0.5f) {
                        if (uv0.x < 0.5f) uv0.x += 1f;
                        if (uv1.x < 0.5f) uv1.x += 1f;
                        if (uv2.x < 0.5f) uv2.x += 1f;
                    }
                }

                int v0 = GetOrAddPolyVertex(outBuf, uvVertCache, i0, d0 * radius, d0, uv0);
                int v1 = GetOrAddPolyVertex(outBuf, uvVertCache, i1, d1 * radius, d1, uv1);
                int v2 = GetOrAddPolyVertex(outBuf, uvVertCache, i2, d2 * radius, d2, uv2);

                AddCheckedOutwardTriangle(outBuf, v0, v1, v2, d0 + d1 + d2);

                Vector3 a = outBuf.Vertices[v0];
                Vector3 b = outBuf.Vertices[v1];
                Vector3 c = outBuf.Vertices[v2];
                Vector3 cross = Vector3.Cross(b, c);
                signedVolume += a.x * cross.x + a.y * cross.y + a.z * cross.z;
            }

            if (signedVolume <= 0.0) {
                throw new FxStudioBuildException($"[{specName}] Generated polyhedron {cmd.PolyhedronKind} failed positive closed-volume invariant (vol={signedVolume}).");
            }
        }

        private static int GetOrAddPolyVertex(
            GeometryBuffer outBuf,
            Dictionary<VertUvKey, int> cache,
            int origIdx,
            Vector3 pos,
            Vector3 normal,
            Vector2 uv) {
            var key = new VertUvKey(origIdx, uv);
            if (cache.TryGetValue(key, out int existing)) {
                return existing;
            }

            int created = outBuf.AddVertex(pos, normal, uv);
            cache[key] = created;
            return created;
        }

        private static Vector2 ComputeSphericalUv(Vector3 unitDir) {
            float u = Mathf.Atan2(unitDir.z, unitDir.x) / (Mathf.PI * 2f) + 0.5f;
            float v = Mathf.Asin(Mathf.Clamp(unitDir.y, -1f, 1f)) / Mathf.PI + 0.5f;
            return new Vector2(u, v);
        }

        private static void FixSeamPair(ref Vector2 uvA, ref Vector2 uvB) {
            if (Mathf.Abs(uvA.x - uvB.x) > 0.5f) {
                if (uvA.x < uvB.x) {
                    uvA.x += 1f;
                } else {
                    uvB.x += 1f;
                }
            }
        }

        private static void BuildTetrahedron(List<Vector3> verts, List<int> tris) {
            verts.Add(new Vector3(1f, 1f, 1f));
            verts.Add(new Vector3(1f, -1f, -1f));
            verts.Add(new Vector3(-1f, 1f, -1f));
            verts.Add(new Vector3(-1f, -1f, 1f));

            AddOrientedTri(verts, tris, 0, 1, 2);
            AddOrientedTri(verts, tris, 0, 3, 1);
            AddOrientedTri(verts, tris, 0, 2, 3);
            AddOrientedTri(verts, tris, 1, 3, 2);
        }

        private static void BuildOctahedron(List<Vector3> verts, List<int> tris) {
            verts.Add(new Vector3(1f, 0f, 0f));
            verts.Add(new Vector3(-1f, 0f, 0f));
            verts.Add(new Vector3(0f, 1f, 0f));
            verts.Add(new Vector3(0f, -1f, 0f));
            verts.Add(new Vector3(0f, 0f, 1f));
            verts.Add(new Vector3(0f, 0f, -1f));

            AddOrientedTri(verts, tris, 2, 4, 0);
            AddOrientedTri(verts, tris, 2, 0, 5);
            AddOrientedTri(verts, tris, 2, 5, 1);
            AddOrientedTri(verts, tris, 2, 1, 4);
            AddOrientedTri(verts, tris, 3, 0, 4);
            AddOrientedTri(verts, tris, 3, 5, 0);
            AddOrientedTri(verts, tris, 3, 1, 5);
            AddOrientedTri(verts, tris, 3, 4, 1);
        }

        private static void BuildIcosahedron(List<Vector3> verts, List<int> tris) {
            float phi = (1f + Mathf.Sqrt(5f)) * 0.5f;

            verts.Add(new Vector3(-1f, phi, 0f));
            verts.Add(new Vector3(1f, phi, 0f));
            verts.Add(new Vector3(-1f, -phi, 0f));
            verts.Add(new Vector3(1f, -phi, 0f));
            verts.Add(new Vector3(0f, -1f, phi));
            verts.Add(new Vector3(0f, 1f, phi));
            verts.Add(new Vector3(0f, -1f, -phi));
            verts.Add(new Vector3(0f, 1f, -phi));
            verts.Add(new Vector3(phi, 0f, -1f));
            verts.Add(new Vector3(phi, 0f, 1f));
            verts.Add(new Vector3(-phi, 0f, -1f));
            verts.Add(new Vector3(-phi, 0f, 1f));

            int[] faces = {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };

            for (int i = 0; i < faces.Length; i += 3) {
                AddOrientedTri(verts, tris, faces[i], faces[i + 1], faces[i + 2]);
            }
        }

        private static void BuildDodecahedron(List<Vector3> verts, List<int> tris) {
            var icoVerts = new List<Vector3>(12);
            var icoTris = new List<int>(60);
            BuildIcosahedron(icoVerts, icoTris);

            int faceCount = icoTris.Count / 3;
            var vertToFaces = new List<int>[icoVerts.Count];
            for (int i = 0; i < icoVerts.Count; i++) {
                vertToFaces[i] = new List<int>(5);
            }

            for (int f = 0; f < faceCount; f++) {
                int a = icoTris[f * 3];
                int b = icoTris[f * 3 + 1];
                int c = icoTris[f * 3 + 2];
                Vector3 centroid = (icoVerts[a] + icoVerts[b] + icoVerts[c]).normalized;
                verts.Add(centroid);
                vertToFaces[a].Add(f);
                vertToFaces[b].Add(f);
                vertToFaces[c].Add(f);
            }

            var ring = new List<(int faceIdx, float angle)>(5);
            for (int v = 0; v < icoVerts.Count; v++) {
                Vector3 normal = icoVerts[v].normalized;
                BuildOrthonormalBasis(normal, out Vector3 right, out Vector3 up);
                ring.Clear();

                List<int> adj = vertToFaces[v];
                for (int i = 0; i < adj.Count; i++) {
                    int fIdx = adj[i];
                    Vector3 d = verts[fIdx] - normal * Vector3.Dot(verts[fIdx], normal);
                    float angle = Mathf.Atan2(Vector3.Dot(d, up), Vector3.Dot(d, right));
                    ring.Add((fIdx, angle));
                }

                ring.Sort((x, y) => x.angle.CompareTo(y.angle));
                int p0 = ring[0].faceIdx;
                for (int i = 1; i < ring.Count - 1; i++) {
                    AddOrientedTri(verts, tris, p0, ring[i].faceIdx, ring[i + 1].faceIdx);
                }
            }
        }

        private static void AddOrientedTri(List<Vector3> verts, List<int> tris, int a, int b, int c) {
            Vector3 p0 = verts[a];
            Vector3 p1 = verts[b];
            Vector3 p2 = verts[c];
            Vector3 outward = p0 + p1 + p2;
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0f) {
                tris.Add(a);
                tris.Add(c);
                tris.Add(b);
            } else {
                tris.Add(a);
                tris.Add(b);
                tris.Add(c);
            }
        }

        private static void SubdivideUnitSphere(List<Vector3> verts, List<int> tris, int detail) {
            var midpointCache = new Dictionary<ulong, int>();
            var nextTris = new List<int>(tris.Count * 4);

            for (int level = 0; level < detail; level++) {
                midpointCache.Clear();
                nextTris.Clear();
                if (nextTris.Capacity < tris.Count * 4) {
                    nextTris.Capacity = tris.Count * 4;
                }

                for (int t = 0; t < tris.Count; t += 3) {
                    int a = tris[t];
                    int b = tris[t + 1];
                    int c = tris[t + 2];

                    int ab = GetOrCreateMidpoint(verts, midpointCache, a, b);
                    int bc = GetOrCreateMidpoint(verts, midpointCache, b, c);
                    int ca = GetOrCreateMidpoint(verts, midpointCache, c, a);

                    nextTris.Add(a);
                    nextTris.Add(ab);
                    nextTris.Add(ca);

                    nextTris.Add(b);
                    nextTris.Add(bc);
                    nextTris.Add(ab);

                    nextTris.Add(c);
                    nextTris.Add(ca);
                    nextTris.Add(bc);

                    nextTris.Add(ab);
                    nextTris.Add(bc);
                    nextTris.Add(ca);
                }

                tris.Clear();
                tris.AddRange(nextTris);
            }
        }

        private static int GetOrCreateMidpoint(List<Vector3> verts, Dictionary<ulong, int> cache, int a, int b) {
            uint lo = a < b ? (uint)a : (uint)b;
            uint hi = a < b ? (uint)b : (uint)a;
            ulong key = ((ulong)lo << 32) | hi;

            if (cache.TryGetValue(key, out int existing)) {
                return existing;
            }

            Vector3 mid = (verts[a] + verts[b]).normalized;
            int idx = verts.Count;
            verts.Add(mid);
            cache[key] = idx;
            return idx;
        }

        private static void AddCheckedOutwardTriangle(GeometryBuffer buf, int a, int b, int c, Vector3 expectedOutward) {
            if (a == b || b == c || c == a) {
                return;
            }

            Vector3 p0 = buf.Vertices[a];
            Vector3 p1 = buf.Vertices[b];
            Vector3 p2 = buf.Vertices[c];
            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
            float area2 = cross.magnitude;
            if (area2 * 0.5f < 1e-7f) {
                return;
            }

            if (expectedOutward.sqrMagnitude > 1e-12f && Vector3.Dot(cross, expectedOutward) < 0f) {
                buf.AddTriangle(a, c, b);
            } else {
                buf.AddTriangle(a, b, c);
            }
        }

        private static void ApplyMeshModifiers(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer buf) {
            if (buf.Vertices.Count == 0 || buf.Triangles.Count == 0) {
                return;
            }

            string specName = spec != null ? spec.Name : "CustomMesh3D";
            bool deformed = false;

            if (cmd.TaperProfile.Enabled) {
                ApplyTaperProfile(cmd.TaperProfile, buf);
                deformed = true;
            }

            if (cmd.NoiseWarp.Enabled) {
                ApplyNoiseWarp(cmd.NoiseWarp, buf);
                deformed = true;
            }

            if (cmd.BuryBase.Enabled) {
                ApplyBuryBase(cmd.BuryBase, buf);
                deformed = true;
            }

            if (deformed && !cmd.FlatShading) {
                RecomputeNormalsPreservingHardEdges(buf);
            }

            if (cmd.FlatShading) {
                ApplyFlatNormals(specName, buf);
            }

            if (cmd.UvProjection != MeshUvProjectionKind.None) {
                ApplyUvProjection(specName, cmd.UvProjection, cmd.UvProjectionScale, buf);
            }

            if (cmd.HeightVertexColor.Enabled) {
                BakeHeightVertexColor(cmd.HeightVertexColor, cmd.HasRegionColor, cmd.RegionColor, buf);
            }
        }

        private static void ComputeYBounds(List<Vector3> verts, out float minY, out float maxY, out float spanY) {
            minY = verts[0].y;
            maxY = verts[0].y;
            for (int i = 1; i < verts.Count; i++) {
                float y = verts[i].y;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

            spanY = Mathf.Max(1e-5f, maxY - minY);
        }

        private static void ApplyTaperProfile(MeshTaperProfileOp op, GeometryBuffer buf) {
            ComputeYBounds(buf.Vertices, out float minY, out _, out float heightSpan);
            for (int i = 0; i < buf.Vertices.Count; i++) {
                Vector3 p = buf.Vertices[i];
                float ny = Mathf.Clamp01((p.y - minY) / heightSpan);
                float rScale = op.RadiusScaleByY != null ? op.RadiusScaleByY.Evaluate(ny) : 1f;
                float leanFactor = ny * ny * heightSpan;
                p.x = p.x * rScale * op.ScaleX + op.SlantX * leanFactor;
                p.z = p.z * rScale * op.ScaleZ + op.SlantZ * leanFactor;
                buf.Vertices[i] = p;
            }
        }

        private static void ApplyNoiseWarp(MeshNoiseWarpOp op, GeometryBuffer buf) {
            ComputeYBounds(buf.Vertices, out float minY, out _, out float heightSpan);
            float freq = op.Frequency > 1e-5f ? op.Frequency : 1f;
            var bucketOffsets = new Dictionary<SpatialBucket, Vector3>(buf.Vertices.Count);

            for (int i = 0; i < buf.Vertices.Count; i++) {
                Vector3 p = buf.Vertices[i];
                SpatialBucket bucket = SpatialBucket.FromPosition(p);
                if (!bucketOffsets.TryGetValue(bucket, out Vector3 offset)) {
                    Vector3 qp = bucket.ToQuantizedPosition();
                    float ny = Mathf.Clamp01((qp.y - minY) / heightSpan);
                    float boost = 1f + op.MidHeightBoost * Mathf.Sin(ny * Mathf.PI);
                    Vector3 noise = SampleDeterministicNoise3D(qp * freq, op.Seed);
                    offset = new Vector3(
                        noise.x * op.AxisScale.x,
                        noise.y * op.AxisScale.y,
                        noise.z * op.AxisScale.z) * (op.Amplitude * boost);
                    bucketOffsets[bucket] = offset;
                }

                buf.Vertices[i] = p + offset;
            }
        }

        private static Vector3 SampleDeterministicNoise3D(Vector3 p, uint seed) {
            float nx = ValueNoise3D(p.x, p.y, p.z, seed ^ 0x9E3779B9u) * 2f - 1f;
            float ny = ValueNoise3D(p.x + 17.3f, p.y + 31.7f, p.z + 47.1f, seed ^ 0x85EBCA6Bu) * 2f - 1f;
            float nz = ValueNoise3D(p.x + 59.9f, p.y + 11.3f, p.z + 73.7f, seed ^ 0xC2B2AE35u) * 2f - 1f;
            return new Vector3(nx, ny, nz);
        }

        private static float ValueNoise3D(float x, float y, float z, uint seed) {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            int iz = Mathf.FloorToInt(z);

            float fx = x - ix;
            float fy = y - iy;
            float fz = z - iz;

            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);
            float uz = fz * fz * (3f - 2f * fz);

            float c000 = HashToFloat01(ix, iy, iz, seed);
            float c100 = HashToFloat01(ix + 1, iy, iz, seed);
            float c010 = HashToFloat01(ix, iy + 1, iz, seed);
            float c110 = HashToFloat01(ix + 1, iy + 1, iz, seed);
            float c001 = HashToFloat01(ix, iy, iz + 1, seed);
            float c101 = HashToFloat01(ix + 1, iy, iz + 1, seed);
            float c011 = HashToFloat01(ix, iy + 1, iz + 1, seed);
            float c111 = HashToFloat01(ix + 1, iy + 1, iz + 1, seed);

            float x00 = Mathf.Lerp(c000, c100, ux);
            float x10 = Mathf.Lerp(c010, c110, ux);
            float x01 = Mathf.Lerp(c001, c101, ux);
            float x11 = Mathf.Lerp(c011, c111, ux);

            float y0 = Mathf.Lerp(x00, x10, uy);
            float y1 = Mathf.Lerp(x01, x11, uy);

            return Mathf.Lerp(y0, y1, uz);
        }

        private static float HashToFloat01(int x, int y, int z, uint seed) {
            unchecked {
                uint h = seed;
                h ^= (uint)x * 0x27D4EB2Du;
                h = (h << 13) | (h >> 19);
                h ^= (uint)y * 0x165667B1u;
                h = (h << 17) | (h >> 15);
                h ^= (uint)z * 0xD3A2646Cu;
                h ^= h >> 15;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) * (1f / 16777215f);
            }
        }

        private static void ApplyBuryBase(MeshBuryBaseOp op, GeometryBuffer buf) {
            ComputeYBounds(buf.Vertices, out float minY, out _, out _);
            float threshold = minY + op.BaseThresholdY;
            float buriedY = minY - op.Depth;
            for (int i = 0; i < buf.Vertices.Count; i++) {
                Vector3 p = buf.Vertices[i];
                if (p.y <= threshold) {
                    p.y = buriedY;
                    buf.Vertices[i] = p;
                }
            }
        }

        private static void RecomputeNormalsPreservingHardEdges(GeometryBuffer buf) {
            int vertCount = buf.Vertices.Count;
            var acc = new Vector3[vertCount];

            for (int t = 0; t < buf.Triangles.Count; t += 3) {
                int i0 = buf.Triangles[t];
                int i1 = buf.Triangles[t + 1];
                int i2 = buf.Triangles[t + 2];
                Vector3 fn = Vector3.Cross(buf.Vertices[i1] - buf.Vertices[i0], buf.Vertices[i2] - buf.Vertices[i0]);
                acc[i0] += fn;
                acc[i1] += fn;
                acc[i2] += fn;
            }

            var selfN = new Vector3[vertCount];
            for (int i = 0; i < vertCount; i++) {
                if (acc[i].sqrMagnitude > 1e-12f) {
                    selfN[i] = acc[i].normalized;
                } else if (buf.Normals[i].sqrMagnitude > 1e-12f) {
                    selfN[i] = buf.Normals[i].normalized;
                } else {
                    selfN[i] = Vector3.up;
                }
            }

            var buckets = new Dictionary<SpatialBucket, List<int>>(vertCount);
            for (int i = 0; i < vertCount; i++) {
                SpatialBucket key = SpatialBucket.FromPosition(buf.Vertices[i]);
                if (!buckets.TryGetValue(key, out List<int> list)) {
                    list = new List<int>(2);
                    buckets[key] = list;
                }

                list.Add(i);
            }

            bool syncTangents = buf.HasTangents && buf.Tangents.Count == vertCount;
            foreach (KeyValuePair<SpatialBucket, List<int>> kv in buckets) {
                List<int> list = kv.Value;
                if (list.Count == 1) {
                    int idx = list[0];
                    buf.Normals[idx] = selfN[idx];
                    if (syncTangents) {
                        buf.Tangents[idx] = ComputeOrthogonalTangent(selfN[idx]);
                    }

                    continue;
                }

                for (int a = 0; a < list.Count; a++) {
                    int idxA = list[a];
                    Vector3 refN = selfN[idxA];
                    Vector3 sum = Vector3.zero;
                    for (int b = 0; b < list.Count; b++) {
                        int idxB = list[b];
                        if (Vector3.Dot(refN, selfN[idxB]) > 0.65f) {
                            sum += acc[idxB];
                        }
                    }

                    Vector3 finalN = sum.sqrMagnitude > 1e-12f ? sum.normalized : refN;
                    buf.Normals[idxA] = finalN;
                    if (syncTangents) {
                        buf.Tangents[idxA] = ComputeOrthogonalTangent(finalN);
                    }
                }
            }
        }

        private static bool IsNonIndexedIdentity(GeometryBuffer buf) {
            int triVertCount = buf.Triangles.Count;
            if (buf.Vertices.Count != triVertCount) {
                return false;
            }

            for (int i = 0; i < triVertCount; i++) {
                if (buf.Triangles[i] != i) {
                    return false;
                }
            }

            return true;
        }

        private static void ApplyFlatNormals(string specName, GeometryBuffer buf) {
            int triVertCount = buf.Triangles.Count;
            int triCount = triVertCount / 3;
            bool syncTangents = buf.HasTangents && buf.Tangents.Count == buf.Vertices.Count;

            if (IsNonIndexedIdentity(buf)) {
                for (int t = 0; t < triVertCount; t += 3) {
                    Vector3 p0 = buf.Vertices[t];
                    Vector3 p1 = buf.Vertices[t + 1];
                    Vector3 p2 = buf.Vertices[t + 2];
                    Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                    Vector3 fn = cross.sqrMagnitude > 1e-12f ? cross.normalized : buf.Normals[t];
                    buf.Normals[t] = fn;
                    buf.Normals[t + 1] = fn;
                    buf.Normals[t + 2] = fn;
                    if (syncTangents) {
                        Vector4 tan = ComputeOrthogonalTangent(fn);
                        buf.Tangents[t] = tan;
                        buf.Tangents[t + 1] = tan;
                        buf.Tangents[t + 2] = tan;
                    }
                }

                return;
            }

            ValidateBudgetLimits(specName, triVertCount, triCount);

            bool hasColors = buf.Colors.Count == buf.Vertices.Count;
            bool hasUv2 = buf.HasUv2 && buf.Uv2s.Count == buf.Vertices.Count;
            bool hasTangents = buf.HasTangents && buf.Tangents.Count == buf.Vertices.Count;

            var newVerts = new List<Vector3>(triVertCount);
            var newNormals = new List<Vector3>(triVertCount);
            var newUvs = new List<Vector2>(triVertCount);
            List<Vector2> newUv2s = hasUv2 ? new List<Vector2>(triVertCount) : null;
            List<Color> newColors = hasColors ? new List<Color>(triVertCount) : null;
            List<Vector4> newTangents = hasTangents ? new List<Vector4>(triVertCount) : null;
            var newTris = new List<int>(triVertCount);

            for (int t = 0; t < triVertCount; t += 3) {
                int i0 = buf.Triangles[t];
                int i1 = buf.Triangles[t + 1];
                int i2 = buf.Triangles[t + 2];

                Vector3 p0 = buf.Vertices[i0];
                Vector3 p1 = buf.Vertices[i1];
                Vector3 p2 = buf.Vertices[i2];
                Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                Vector3 fn = cross.sqrMagnitude > 1e-12f ? cross.normalized : buf.Normals[i0];
                Vector4 tan = hasTangents ? ComputeOrthogonalTangent(fn) : Vector4.zero;

                int baseIdx = newVerts.Count;
                AddFlatVertex(buf, i0, fn, tan, hasUv2, hasColors, hasTangents, newVerts, newNormals, newUvs, newUv2s, newColors, newTangents);
                AddFlatVertex(buf, i1, fn, tan, hasUv2, hasColors, hasTangents, newVerts, newNormals, newUvs, newUv2s, newColors, newTangents);
                AddFlatVertex(buf, i2, fn, tan, hasUv2, hasColors, hasTangents, newVerts, newNormals, newUvs, newUv2s, newColors, newTangents);
                newTris.Add(baseIdx);
                newTris.Add(baseIdx + 1);
                newTris.Add(baseIdx + 2);
            }

            buf.Vertices.Clear();
            buf.Vertices.AddRange(newVerts);
            buf.Normals.Clear();
            buf.Normals.AddRange(newNormals);
            buf.Uvs.Clear();
            buf.Uvs.AddRange(newUvs);
            buf.Triangles.Clear();
            buf.Triangles.AddRange(newTris);

            if (hasUv2) {
                buf.Uv2s.Clear();
                buf.Uv2s.AddRange(newUv2s);
            }

            if (hasColors) {
                buf.Colors.Clear();
                buf.Colors.AddRange(newColors);
            }

            if (hasTangents) {
                buf.Tangents.Clear();
                buf.Tangents.AddRange(newTangents);
            }
        }

        private static void AddFlatVertex(
            GeometryBuffer buf,
            int srcIdx,
            Vector3 faceNormal,
            Vector4 tangent,
            bool hasUv2,
            bool hasColors,
            bool hasTangents,
            List<Vector3> outVerts,
            List<Vector3> outNormals,
            List<Vector2> outUvs,
            List<Vector2> outUv2s,
            List<Color> outColors,
            List<Vector4> outTangents) {
            outVerts.Add(buf.Vertices[srcIdx]);
            outNormals.Add(faceNormal);
            outUvs.Add(buf.Uvs[srcIdx]);
            if (hasUv2) outUv2s.Add(buf.Uv2s[srcIdx]);
            if (hasColors) outColors.Add(buf.Colors[srcIdx]);
            if (hasTangents) outTangents.Add(tangent);
        }

        private static void ApplyUvProjection(string specName, MeshUvProjectionKind kind, float rawScale, GeometryBuffer buf) {
            float scale = rawScale > 1e-4f ? rawScale : 1f;
            if (kind == MeshUvProjectionKind.CylindricalHeight) {
                ApplyCylindricalUvProjection(specName, scale, buf);
            } else if (kind == MeshUvProjectionKind.BoxProject) {
                ApplyBoxUvProjection(specName, scale, buf);
            } else {
                throw new FxStudioBuildException($"[{specName}] Unsupported MeshUvProjectionKind: {kind}.");
            }
        }

        private static void ApplyCylindricalUvProjection(string specName, float scale, GeometryBuffer buf) {
            ComputeYBounds(buf.Vertices, out float minY, out _, out float spanY);
            bool nonIndexed = IsNonIndexedIdentity(buf);
            Dictionary<VertUvKey, int> cache = nonIndexed ? null : new Dictionary<VertUvKey, int>(buf.Vertices.Count + 64);
            bool[] assigned = nonIndexed ? null : new bool[buf.Vertices.Count];

            for (int t = 0; t < buf.Triangles.Count; t += 3) {
                int i0 = buf.Triangles[t];
                int i1 = buf.Triangles[t + 1];
                int i2 = buf.Triangles[t + 2];

                Vector2 uv0 = ComputeCylindricalUv(buf.Vertices[i0], minY, spanY);
                Vector2 uv1 = ComputeCylindricalUv(buf.Vertices[i1], minY, spanY);
                Vector2 uv2 = ComputeCylindricalUv(buf.Vertices[i2], minY, spanY);

                float minU = Mathf.Min(uv0.x, Mathf.Min(uv1.x, uv2.x));
                float maxU = Mathf.Max(uv0.x, Mathf.Max(uv1.x, uv2.x));
                if (maxU - minU > 0.5f) {
                    if (uv0.x < 0.5f) uv0.x += 1f;
                    if (uv1.x < 0.5f) uv1.x += 1f;
                    if (uv2.x < 0.5f) uv2.x += 1f;
                }

                uv0.x *= scale;
                uv1.x *= scale;
                uv2.x *= scale;

                if (nonIndexed) {
                    buf.Uvs[i0] = uv0;
                    buf.Uvs[i1] = uv1;
                    buf.Uvs[i2] = uv2;
                } else {
                    buf.Triangles[t] = AssignOrCloneUvVertex(buf, cache, assigned, i0, uv0);
                    buf.Triangles[t + 1] = AssignOrCloneUvVertex(buf, cache, assigned, i1, uv1);
                    buf.Triangles[t + 2] = AssignOrCloneUvVertex(buf, cache, assigned, i2, uv2);
                }
            }

            if (!nonIndexed) {
                ValidateBudgetLimits(specName, buf.Vertices.Count, buf.Triangles.Count / 3);
            }
        }

        private static Vector2 ComputeCylindricalUv(Vector3 p, float minY, float spanY) {
            float u = Mathf.Atan2(p.z, p.x) / (Mathf.PI * 2f) + 0.5f;
            float v = Mathf.Clamp01((p.y - minY) / spanY);
            return new Vector2(u, v);
        }

        private static int AssignOrCloneUvVertex(
            GeometryBuffer buf,
            Dictionary<VertUvKey, int> cache,
            bool[] assigned,
            int origIdx,
            Vector2 uv) {
            var key = new VertUvKey(origIdx, uv);
            if (cache.TryGetValue(key, out int existing)) {
                return existing;
            }

            if (origIdx < assigned.Length && !assigned[origIdx]) {
                buf.Uvs[origIdx] = uv;
                assigned[origIdx] = true;
                cache[key] = origIdx;
                return origIdx;
            }

            int cloned = CloneVertexWithUv(buf, origIdx, uv);
            cache[key] = cloned;
            return cloned;
        }

        private static void ApplyBoxUvProjection(string specName, float scale, GeometryBuffer buf) {
            bool nonIndexed = IsNonIndexedIdentity(buf);
            Dictionary<VertAxisKey, int> cache = nonIndexed ? null : new Dictionary<VertAxisKey, int>(buf.Vertices.Count + 64);
            bool[] assigned = nonIndexed ? null : new bool[buf.Vertices.Count];

            for (int t = 0; t < buf.Triangles.Count; t += 3) {
                int i0 = buf.Triangles[t];
                int i1 = buf.Triangles[t + 1];
                int i2 = buf.Triangles[t + 2];

                Vector3 fn = Vector3.Cross(buf.Vertices[i1] - buf.Vertices[i0], buf.Vertices[i2] - buf.Vertices[i0]);
                float ax = Mathf.Abs(fn.x);
                float ay = Mathf.Abs(fn.y);
                float az = Mathf.Abs(fn.z);

                int axis;
                if (ax >= ay && ax >= az) {
                    axis = 0;
                } else if (ay >= az) {
                    axis = 1;
                } else {
                    axis = 2;
                }

                Vector2 uv0 = ProjectBoxUv(buf.Vertices[i0], axis, scale);
                Vector2 uv1 = ProjectBoxUv(buf.Vertices[i1], axis, scale);
                Vector2 uv2 = ProjectBoxUv(buf.Vertices[i2], axis, scale);

                if (nonIndexed) {
                    buf.Uvs[i0] = uv0;
                    buf.Uvs[i1] = uv1;
                    buf.Uvs[i2] = uv2;
                } else {
                    buf.Triangles[t] = AssignOrCloneAxisVertex(buf, cache, assigned, i0, axis, uv0);
                    buf.Triangles[t + 1] = AssignOrCloneAxisVertex(buf, cache, assigned, i1, axis, uv1);
                    buf.Triangles[t + 2] = AssignOrCloneAxisVertex(buf, cache, assigned, i2, axis, uv2);
                }
            }

            if (!nonIndexed) {
                ValidateBudgetLimits(specName, buf.Vertices.Count, buf.Triangles.Count / 3);
            }
        }

        private static Vector2 ProjectBoxUv(Vector3 p, int axis, float scale) {
            if (axis == 0) {
                return new Vector2(p.z * scale, p.y * scale);
            }

            if (axis == 1) {
                return new Vector2(p.x * scale, p.z * scale);
            }

            return new Vector2(p.x * scale, p.y * scale);
        }

        private static int AssignOrCloneAxisVertex(
            GeometryBuffer buf,
            Dictionary<VertAxisKey, int> cache,
            bool[] assigned,
            int origIdx,
            int axis,
            Vector2 uv) {
            var key = new VertAxisKey(origIdx, axis);
            if (cache.TryGetValue(key, out int existing)) {
                return existing;
            }

            if (origIdx < assigned.Length && !assigned[origIdx]) {
                buf.Uvs[origIdx] = uv;
                assigned[origIdx] = true;
                cache[key] = origIdx;
                return origIdx;
            }

            int cloned = CloneVertexWithUv(buf, origIdx, uv);
            cache[key] = cloned;
            return cloned;
        }

        private static int CloneVertexWithUv(GeometryBuffer buf, int srcIdx, Vector2 uv) {
            int dst = buf.Vertices.Count;
            buf.Vertices.Add(buf.Vertices[srcIdx]);
            buf.Normals.Add(buf.Normals[srcIdx]);
            buf.Uvs.Add(uv);
            if (buf.HasUv2 && buf.Uv2s.Count > srcIdx) {
                buf.Uv2s.Add(buf.Uv2s[srcIdx]);
            }

            if (buf.Colors.Count > srcIdx) {
                buf.Colors.Add(buf.Colors[srcIdx]);
            }

            if (buf.HasTangents && buf.Tangents.Count > srcIdx) {
                buf.Tangents.Add(buf.Tangents[srcIdx]);
            }

            return dst;
        }

        private static void BakeHeightVertexColor(
            MeshHeightVertexColorOp op,
            bool hasRegionColor,
            Color regionColor,
            GeometryBuffer buf) {
            int vertCount = buf.Vertices.Count;
            ComputeYBounds(buf.Vertices, out float minY, out _, out float spanY);
            float power = Mathf.Max(0.05f, op.Power);

            if (buf.Colors.Count != vertCount) {
                buf.Colors.Clear();
                for (int i = 0; i < vertCount; i++) {
                    buf.Colors.Add(Color.white);
                }
            }

            for (int i = 0; i < vertCount; i++) {
                float ny = Mathf.Clamp01((buf.Vertices[i].y - minY) / spanY);
                float upDot = Mathf.Max(0f, buf.Normals[i].y);
                float shade = Mathf.Clamp01(Mathf.Lerp(op.BottomShade, op.TopShade, Mathf.Pow(ny, power)) + upDot * op.UpNormalBoost);
                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);

                if (hasRegionColor) {
                    float f = g * (1f / 255f);
                    buf.Colors[i] = new Color(regionColor.r * f, regionColor.g * f, regionColor.b * f, regionColor.a);
                } else {
                    buf.Colors[i] = (Color)new Color32(g, g, g, 255);
                }
            }
        }
    }
}
