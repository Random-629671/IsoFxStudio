using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public static partial class FxCustomMesh3DGenerator {
        private sealed class ExtrudePolyNode {
            public List<Vector2> Poly;
            public float AbsArea;
            public float MinX;
            public float MaxX;
            public float MinY;
            public float MaxY;
            public Vector2 InteriorPoint;
            public int Depth;
            public int ParentIndex = -1;
        }

        private static void GenerateExtrude2D(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < cmd.PointsCount; i++) {
                Vector2 p = spec.Points2D[cmd.PointsStartIndex + i];
                if (p.x < minX) {
                    minX = p.x;
                }

                if (p.x > maxX) {
                    maxX = p.x;
                }

                if (p.y < minY) {
                    minY = p.y;
                }

                if (p.y > maxY) {
                    maxY = p.y;
                }
            }

            float invSpanX = 1f / Mathf.Max(1e-5f, maxX - minX);
            float invSpanY = 1f / Mathf.Max(1e-5f, maxY - minY);
            Vector2 uvMin = new Vector2(minX, minY);
            Vector2 uvInvSpan = new Vector2(invSpanX, invSpanY);

            var nodes = new List<ExtrudePolyNode>(cmd.SubpathCount);
            int cursor = cmd.PointsStartIndex;

            for (int s = 0; s < cmd.SubpathCount; s++) {
                int rawCount = spec.SubpathPointCounts[cmd.SubpathStartsIndex + s];
                List<Vector2> poly = PrepareSimpleCcwPolygon(spec.Points2D, cursor, rawCount);
                cursor += rawCount;

                if (poly == null) {
                    continue;
                }

                ComputeBounds2D(poly, out float pMinX, out float pMaxX, out float pMinY, out float pMaxY);
                float area = Mathf.Abs(ComputeSignedArea2D(poly));
                Vector2 interiorPt = FindGuaranteedInteriorPoint(poly);

                nodes.Add(new ExtrudePolyNode {
                    Poly = poly,
                    AbsArea = area,
                    MinX = pMinX,
                    MaxX = pMaxX,
                    MinY = pMinY,
                    MaxY = pMaxY,
                    InteriorPoint = interiorPt
                });
            }

            if (nodes.Count == 0) {
                throw new FxStudioBuildException(
                    $"Extrude2D in CustomMesh3D '{spec.Name}' had no non-degenerate subpaths.");
            }

            if (nodes.Count == 1) {
                ExtrudePolygonGroup(
                    spec.Name,
                    nodes[0].Poly,
                    holesCw: null,
                    cmd.Depth,
                    cmd.Bevel,
                    cmd.BevelSegments,
                    uvMin,
                    uvInvSpan,
                    outBuf);
                return;
            }

            nodes.Sort((a, b) => b.AbsArea.CompareTo(a.AbsArea));

            for (int i = 0; i < nodes.Count; i++) {
                ExtrudePolyNode child = nodes[i];
                int depth = 0;
                int immediateParent = -1;

                for (int j = 0; j < i; j++) {
                    ExtrudePolyNode candidate = nodes[j];
                    if (child.InteriorPoint.x < candidate.MinX - 1e-5f ||
                        child.InteriorPoint.x > candidate.MaxX + 1e-5f ||
                        child.InteriorPoint.y < candidate.MinY - 1e-5f ||
                        child.InteriorPoint.y > candidate.MaxY + 1e-5f) {
                        continue;
                    }

                    if (IsPointInPolygon2D(child.InteriorPoint, candidate.Poly)) {
                        depth++;
                        immediateParent = j;
                    }
                }

                child.Depth = depth;
                child.ParentIndex = immediateParent;
            }

            for (int i = 0; i < nodes.Count; i++) {
                if ((nodes[i].Depth & 1) != 0) {
                    continue;
                }

                List<List<Vector2>> holes = null;
                for (int j = i + 1; j < nodes.Count; j++) {
                    if ((nodes[j].Depth & 1) == 1 && nodes[j].ParentIndex == i) {
                        holes ??= new List<List<Vector2>>(4);
                        var cwHole = new List<Vector2>(nodes[j].Poly);
                        cwHole.Reverse();
                        holes.Add(cwHole);
                    }
                }

                ExtrudePolygonGroup(
                    spec.Name,
                    nodes[i].Poly,
                    holes,
                    cmd.Depth,
                    cmd.Bevel,
                    cmd.BevelSegments,
                    uvMin,
                    uvInvSpan,
                    outBuf);
            }
        }

        private static void ExtrudePolygonGroup(
            string specName,
            List<Vector2> outerCcw,
            List<List<Vector2>> holesCw,
            float depth,
            float bevel,
            int bevelSegments,
            Vector2 uvMin,
            Vector2 uvInvSpan,
            GeometryBuffer outBuf) {
            float halfD = depth * 0.5f;

            float minEdgeLen = ComputeMinEdgeLength(outerCcw);
            if (holesCw != null) {
                for (int h = 0; h < holesCw.Count; h++) {
                    float hMin = ComputeMinEdgeLength(holesCw[h]);
                    if (hMin < minEdgeLen) {
                        minEdgeLen = hMin;
                    }
                }
            }

            float maxAllowedBevel = Mathf.Min(bevel, halfD * 0.85f, minEdgeLen * 0.22f);
            List<Vector2> outerMiter = null;
            List<List<Vector2>> holeMiters = null;
            List<Vector2> capPoly = null;
            List<int> capTris = null;
            float activeBevel = 0f;

            if (maxAllowedBevel > 1e-5f) {
                outerMiter = ComputeInwardMiterDirections(outerCcw);
                if (holesCw != null && holesCw.Count > 0) {
                    holeMiters = new List<List<Vector2>>(holesCw.Count);
                    for (int h = 0; h < holesCw.Count; h++) {
                        holeMiters.Add(ComputeInwardMiterDirections(holesCw[h]));
                    }
                }

                float candidate = maxAllowedBevel;
                for (int attempt = 0; attempt < 5; attempt++) {
                    List<Vector2> insetOuter = ApplyMiterOffset(outerCcw, outerMiter, candidate);
                    bool valid = ComputeSignedArea2D(insetOuter) > 1e-7f && !HasSelfIntersection2D(insetOuter);

                    List<List<Vector2>> insetHoles = null;
                    if (valid && holesCw != null && holesCw.Count > 0) {
                        insetHoles = new List<List<Vector2>>(holesCw.Count);
                        for (int h = 0; h < holesCw.Count; h++) {
                            List<Vector2> insetHole = ApplyMiterOffset(holesCw[h], holeMiters[h], candidate);
                            if (ComputeSignedArea2D(insetHole) >= -1e-7f || HasSelfIntersection2D(insetHole)) {
                                valid = false;
                                break;
                            }

                            insetHoles.Add(insetHole);
                        }

                        if (valid && !AreLoopsMutuallyDisjoint(insetOuter, insetHoles)) {
                            valid = false;
                        }
                    }

                    if (valid && TryBridgeAndTriangulate(insetOuter, insetHoles, out List<Vector2> mergedInset, out List<int> insetTris)) {
                        capPoly = mergedInset;
                        capTris = insetTris;
                        activeBevel = candidate;
                        break;
                    }

                    candidate *= 0.5f;
                }
            }

            if (capPoly == null) {
                if (!TryBridgeAndTriangulate(outerCcw, holesCw, out capPoly, out capTris)) {
                    throw new FxStudioBuildException(
                        $"Extrude2D in CustomMesh3D '{specName}' failed triangulation (contours may be self-intersecting or overlapping).");
                }

                activeBevel = 0f;
            }

            float bodyHalfZ = halfD - activeBevel;
            int capVertCount = capPoly.Count;

            int frontStart = outBuf.Vertices.Count;
            for (int i = 0; i < capVertCount; i++) {
                Vector2 p = capPoly[i];
                Vector2 uv = new Vector2((p.x - uvMin.x) * uvInvSpan.x, (p.y - uvMin.y) * uvInvSpan.y);
                outBuf.AddVertex(new Vector3(p.x, p.y, halfD), Vector3.forward, uv);
            }

            for (int t = 0; t < capTris.Count; t += 3) {
                outBuf.AddTriangle(
                    frontStart + capTris[t],
                    frontStart + capTris[t + 1],
                    frontStart + capTris[t + 2]);
            }

            int backStart = outBuf.Vertices.Count;
            for (int i = 0; i < capVertCount; i++) {
                Vector2 p = capPoly[i];
                Vector2 uv = new Vector2((p.x - uvMin.x) * uvInvSpan.x, (p.y - uvMin.y) * uvInvSpan.y);
                outBuf.AddVertex(new Vector3(p.x, p.y, -halfD), Vector3.back, uv);
            }

            for (int t = 0; t < capTris.Count; t += 3) {
                outBuf.AddTriangle(
                    backStart + capTris[t],
                    backStart + capTris[t + 2],
                    backStart + capTris[t + 1]);
            }

            float outerPerim = ComputeLoopPerimeter(outerCcw);
            EmitRingExtrusionWalls(outerCcw, outerMiter, activeBevel, bevelSegments, bodyHalfZ, halfD, depth, outerPerim, outBuf);
            if (holesCw != null) {
                for (int h = 0; h < holesCw.Count; h++) {
                    List<Vector2> hMiter = holeMiters != null ? holeMiters[h] : null;
                    EmitRingExtrusionWalls(holesCw[h], hMiter, activeBevel, bevelSegments, bodyHalfZ, halfD, depth, outerPerim, outBuf);
                }
            }
        }

        private static float ComputeLoopPerimeter(List<Vector2> ring) {
            float total = 0f;
            int n = ring.Count;
            for (int i = 0; i < n; i++) {
                total += Vector2.Distance(ring[i], ring[(i + 1) % n]);
            }

            return total;
        }

        private static void EmitRingExtrusionWalls(
            List<Vector2> ring,
            List<Vector2> insetOffsets,
            float activeBevel,
            int bevelSegments,
            float bodyHalfZ,
            float halfD,
            float depth,
            float uvReferencePerim,
            GeometryBuffer outBuf) {
            int n = ring.Count;
            var perimCum = new float[n + 1];
            float totalPerim = 0f;
            for (int i = 0; i < n; i++) {
                perimCum[i] = totalPerim;
                totalPerim += Vector2.Distance(ring[i], ring[(i + 1) % n]);
            }

            perimCum[n] = totalPerim;
            float invPerim = 1f / Mathf.Max(1e-5f, uvReferencePerim > 1e-5f ? uvReferencePerim : totalPerim);

            if (activeBevel > 1e-5f && insetOffsets != null) {
                int bSegs = Mathf.Clamp(bevelSegments, 1, 4);

                for (int b = 0; b < bSegs; b++) {
                    float t0 = b / (float)bSegs;
                    float t1 = (b + 1) / (float)bSegs;
                    float ang0 = t0 * (Mathf.PI * 0.5f);
                    float ang1 = t1 * (Mathf.PI * 0.5f);

                    float inset0 = activeBevel * (1f - Mathf.Sin(ang0));
                    float inset1 = activeBevel * (1f - Mathf.Sin(ang1));
                    float z0 = bodyHalfZ + activeBevel * Mathf.Cos(ang0);
                    float z1 = bodyHalfZ + activeBevel * Mathf.Cos(ang1);

                    AddBevelRingStrip(
                        ring,
                        insetOffsets,
                        inset1,
                        z1,
                        Mathf.Sin(ang1),
                        Mathf.Cos(ang1),
                        inset0,
                        z0,
                        Mathf.Sin(ang0),
                        Mathf.Cos(ang0),
                        perimCum,
                        invPerim,
                        halfD,
                        outBuf);

                    AddBevelRingStrip(
                        ring,
                        insetOffsets,
                        inset0,
                        -z0,
                        Mathf.Sin(ang0),
                        -Mathf.Cos(ang0),
                        inset1,
                        -z1,
                        Mathf.Sin(ang1),
                        -Mathf.Cos(ang1),
                        perimCum,
                        invPerim,
                        halfD,
                        outBuf);
                }
            }

            if (bodyHalfZ > 1e-5f) {
                float vBack = (-bodyHalfZ + halfD) / Mathf.Max(1e-5f, depth);
                float vFront = (bodyHalfZ + halfD) / Mathf.Max(1e-5f, depth);

                for (int i = 0; i < n; i++) {
                    Vector2 p0 = ring[i];
                    Vector2 p1 = ring[(i + 1) % n];
                    Vector2 edge = (p1 - p0).normalized;
                    Vector3 sideNormal = new Vector3(edge.y, -edge.x, 0f);
                    float u0 = perimCum[i] * invPerim;
                    float u1 = perimCum[i + 1] * invPerim;

                    int b0 = outBuf.AddVertex(new Vector3(p0.x, p0.y, -bodyHalfZ), sideNormal, new Vector2(u0, vBack));
                    int b1 = outBuf.AddVertex(new Vector3(p1.x, p1.y, -bodyHalfZ), sideNormal, new Vector2(u1, vBack));
                    int f0 = outBuf.AddVertex(new Vector3(p0.x, p0.y, bodyHalfZ), sideNormal, new Vector2(u0, vFront));
                    int f1 = outBuf.AddVertex(new Vector3(p1.x, p1.y, bodyHalfZ), sideNormal, new Vector2(u1, vFront));

                    outBuf.AddTriangle(b0, b1, f0);
                    outBuf.AddTriangle(b1, f1, f0);
                }
            }
        }

        private static bool TryBridgeAndTriangulate(
            List<Vector2> outerCcw,
            List<List<Vector2>> holesCw,
            out List<Vector2> mergedPoly,
            out List<int> outIndices) {
            if (holesCw == null || holesCw.Count == 0) {
                mergedPoly = outerCcw;
                return TryTriangulateEarClipping(mergedPoly, out outIndices);
            }

            var sortedHoles = new List<(List<Vector2> Hole, float MaxX, int MaxIdx)>(holesCw.Count);
            for (int h = 0; h < holesCw.Count; h++) {
                List<Vector2> hole = holesCw[h];
                int maxIdx = 0;
                for (int i = 1; i < hole.Count; i++) {
                    if (hole[i].x > hole[maxIdx].x ||
                        (Mathf.Abs(hole[i].x - hole[maxIdx].x) <= 1e-6f && hole[i].y > hole[maxIdx].y)) {
                        maxIdx = i;
                    }
                }

                sortedHoles.Add((hole, hole[maxIdx].x, maxIdx));
            }

            sortedHoles.Sort((a, b) => b.MaxX.CompareTo(a.MaxX));

            mergedPoly = new List<Vector2>(outerCcw);
            for (int h = 0; h < sortedHoles.Count; h++) {
                List<Vector2> hole = sortedHoles[h].Hole;
                int mIdx = sortedHoles[h].MaxIdx;
                if (!TryFindBridgeVertex(mergedPoly, hole, mIdx, sortedHoles, h + 1, out int outerBridgeIdx)) {
                    outIndices = null;
                    return false;
                }

                mergedPoly = SpliceHoleIntoLoop(mergedPoly, outerBridgeIdx, hole, mIdx);
            }

            return TryTriangulateEarClipping(mergedPoly, out outIndices);
        }

        private static bool TryFindBridgeVertex(
            List<Vector2> merged,
            List<Vector2> hole,
            int mIdx,
            List<(List<Vector2> Hole, float MaxX, int MaxIdx)> allHoles,
            int remainingHoleStart,
            out int outBridgeIdx) {
            Vector2 m = hole[mIdx];
            int n = merged.Count;

            float bestX = float.MaxValue;
            int hitEdgeIdx = -1;
            int hitExactVertexIdx = -1;

            for (int i = 0; i < n; i++) {
                Vector2 a = merged[i];
                Vector2 b = merged[(i + 1) % n];

                if (Mathf.Abs(a.y - m.y) <= 1e-6f && a.x >= m.x - 1e-6f && a.x < bestX) {
                    bestX = a.x;
                    hitEdgeIdx = i;
                    hitExactVertexIdx = i;
                }

                bool straddles = (a.y <= m.y && b.y > m.y) || (b.y <= m.y && a.y > m.y);
                if (!straddles) {
                    continue;
                }

                float t = (m.y - a.y) / (b.y - a.y);
                float xInt = a.x + t * (b.x - a.x);
                if (xInt >= m.x - 1e-6f && xInt < bestX) {
                    bestX = xInt;
                    hitEdgeIdx = i;
                    hitExactVertexIdx = -1;
                }
            }

            if (hitEdgeIdx >= 0) {
                int candidateIdx;
                if (hitExactVertexIdx >= 0) {
                    candidateIdx = hitExactVertexIdx;
                } else {
                    int nextIdx = (hitEdgeIdx + 1) % n;
                    Vector2 pA = merged[hitEdgeIdx];
                    Vector2 pB = merged[nextIdx];
                    int pIdx = pA.x >= pB.x ? hitEdgeIdx : nextIdx;
                    Vector2 p = merged[pIdx];
                    Vector2 iPt = new Vector2(bestX, m.y);

                    candidateIdx = pIdx;
                    float bestCos = -2f;
                    float bestDistSq = float.MaxValue;

                    for (int r = 0; r < n; r++) {
                        if (r == pIdx) {
                            continue;
                        }

                        Vector2 rPt = merged[r];
                        if (Vector2.SqrMagnitude(rPt - m) < 1e-10f ||
                            Vector2.SqrMagnitude(rPt - p) < 1e-10f) {
                            continue;
                        }

                        if (!IsPointInTriangle2D(rPt, m, iPt, p)) {
                            continue;
                        }

                        Vector2 diff = rPt - m;
                        float dSq = diff.sqrMagnitude;
                        if (dSq < 1e-10f) {
                            continue;
                        }

                        float cosAng = diff.x / Mathf.Sqrt(dSq);
                        if (cosAng > bestCos + 1e-5f || (Mathf.Abs(cosAng - bestCos) <= 1e-5f && dSq < bestDistSq)) {
                            bestCos = cosAng;
                            bestDistSq = dSq;
                            candidateIdx = r;
                        }
                    }
                }

                if (IsBridgeCandidateValid(merged, candidateIdx, hole, mIdx, allHoles, remainingHoleStart)) {
                    outBridgeIdx = candidateIdx;
                    return true;
                }
            }

            var candidates = new List<(int Idx, float DistSq)>(n);
            for (int i = 0; i < n; i++) {
                candidates.Add((i, (merged[i] - m).sqrMagnitude));
            }

            candidates.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));
            for (int c = 0; c < candidates.Count; c++) {
                int idx = candidates[c].Idx;
                if (IsBridgeCandidateValid(merged, idx, hole, mIdx, allHoles, remainingHoleStart)) {
                    outBridgeIdx = idx;
                    return true;
                }
            }

            outBridgeIdx = -1;
            return false;
        }

        private static bool IsBridgeCandidateValid(
            List<Vector2> merged,
            int outerIdx,
            List<Vector2> hole,
            int holeIdx,
            List<(List<Vector2> Hole, float MaxX, int MaxIdx)> allHoles,
            int remainingHoleStart) {
            Vector2 pOuter = merged[outerIdx];
            Vector2 pHole = hole[holeIdx];

            if (Vector2.SqrMagnitude(pOuter - pHole) < 1e-10f) {
                return false;
            }

            if (!IsPointInVertexCone(merged, outerIdx, pHole) ||
                !IsPointInVertexCone(hole, holeIdx, pOuter)) {
                return false;
            }

            if (SegmentCrossesLoopInterior(pHole, pOuter, merged)) {
                return false;
            }

            if (SegmentCrossesLoopInterior(pHole, pOuter, hole)) {
                return false;
            }

            if (allHoles != null) {
                for (int h = remainingHoleStart; h < allHoles.Count; h++) {
                    if (SegmentCrossesLoopInterior(pHole, pOuter, allHoles[h].Hole)) {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool IsPointInVertexCone(List<Vector2> poly, int idx, Vector2 target) {
            int n = poly.Count;
            Vector2 prev = poly[(idx - 1 + n) % n];
            Vector2 curr = poly[idx];
            Vector2 next = poly[(idx + 1) % n];

            Vector2 u = prev - curr;
            Vector2 v = next - curr;
            Vector2 d = target - curr;

            if (Cross2D(v, u) >= 0f) {
                return Cross2D(v, d) >= -1e-6f && Cross2D(d, u) >= -1e-6f;
            }

            return !(Cross2D(u, d) > 1e-6f && Cross2D(d, v) > 1e-6f);
        }

        private static bool SegmentCrossesLoopInterior(Vector2 a, Vector2 b, List<Vector2> loop) {
            int n = loop.Count;
            for (int i = 0; i < n; i++) {
                Vector2 c = loop[i];
                Vector2 d = loop[(i + 1) % n];

                bool cIsEndpoint = Vector2.SqrMagnitude(c - a) < 1e-10f || Vector2.SqrMagnitude(c - b) < 1e-10f;
                bool dIsEndpoint = Vector2.SqrMagnitude(d - a) < 1e-10f || Vector2.SqrMagnitude(d - b) < 1e-10f;
                if (cIsEndpoint || dIsEndpoint) {
                    continue;
                }

                if (SegmentsIntersectOrTouch2D(a, b, c, d)) {
                    return true;
                }
            }

            return false;
        }

        private static bool SegmentsIntersectOrTouch2D(Vector2 a, Vector2 b, Vector2 c, Vector2 d) {
            float d1 = Cross2D(b - a, c - a);
            float d2 = Cross2D(b - a, d - a);
            float d3 = Cross2D(d - c, a - c);
            float d4 = Cross2D(d - c, b - c);

            if (((d1 > 1e-6f && d2 < -1e-6f) || (d1 < -1e-6f && d2 > 1e-6f)) &&
                ((d3 > 1e-6f && d4 < -1e-6f) || (d3 < -1e-6f && d4 > 1e-6f))) {
                return true;
            }

            if (Mathf.Abs(d1) <= 1e-6f && OnSegment2D(a, b, c)) return true;
            if (Mathf.Abs(d2) <= 1e-6f && OnSegment2D(a, b, d)) return true;
            if (Mathf.Abs(d3) <= 1e-6f && OnSegment2D(c, d, a)) return true;
            if (Mathf.Abs(d4) <= 1e-6f && OnSegment2D(c, d, b)) return true;

            return false;
        }

        private static bool OnSegment2D(Vector2 a, Vector2 b, Vector2 p) {
            return p.x >= Mathf.Min(a.x, b.x) - 1e-6f &&
                   p.x <= Mathf.Max(a.x, b.x) + 1e-6f &&
                   p.y >= Mathf.Min(a.y, b.y) - 1e-6f &&
                   p.y <= Mathf.Max(a.y, b.y) + 1e-6f;
        }

        private static List<Vector2> SpliceHoleIntoLoop(
            List<Vector2> outerLoop,
            int outerBridgeIdx,
            List<Vector2> holeLoop,
            int holeBridgeIdx) {
            int oCount = outerLoop.Count;
            int hCount = holeLoop.Count;
            var result = new List<Vector2>(oCount + hCount + 2);

            for (int i = 0; i <= outerBridgeIdx; i++) {
                result.Add(outerLoop[i]);
            }

            for (int k = 0; k <= hCount; k++) {
                result.Add(holeLoop[(holeBridgeIdx + k) % hCount]);
            }

            result.Add(outerLoop[outerBridgeIdx]);

            for (int i = outerBridgeIdx + 1; i < oCount; i++) {
                result.Add(outerLoop[i]);
            }

            return result;
        }

        private static List<Vector2> PrepareSimpleCcwPolygon(IReadOnlyList<Vector2> src, int start, int count) {
            if (count < 3) {
                return null;
            }

            var dedup = new List<Vector2>(count);
            for (int i = 0; i < count; i++) {
                Vector2 p = src[start + i];
                if (dedup.Count == 0 || Vector2.SqrMagnitude(p - dedup[dedup.Count - 1]) > 1e-10f) {
                    dedup.Add(p);
                }
            }

            if (dedup.Count > 1 && Vector2.SqrMagnitude(dedup[dedup.Count - 1] - dedup[0]) <= 1e-10f) {
                dedup.RemoveAt(dedup.Count - 1);
            }

            if (dedup.Count < 3) {
                return null;
            }

            var cleaned = new List<Vector2>(dedup.Count);
            for (int i = 0; i < dedup.Count; i++) {
                Vector2 prev = dedup[(i - 1 + dedup.Count) % dedup.Count];
                Vector2 curr = dedup[i];
                Vector2 next = dedup[(i + 1) % dedup.Count];
                Vector2 d1 = (curr - prev).normalized;
                Vector2 d2 = (next - curr).normalized;
                float cross = Mathf.Abs(Cross2D(d1, d2));
                float dot = Vector2.Dot(d1, d2);
                if (cross < 1e-5f && dot > 0f) {
                    continue;
                }

                cleaned.Add(curr);
            }

            if (cleaned.Count < 3) {
                return null;
            }

            float signedArea = ComputeSignedArea2D(cleaned);
            if (Mathf.Abs(signedArea) < 1e-7f) {
                return null;
            }

            if (signedArea < 0f) {
                cleaned.Reverse();
            }

            return cleaned;
        }

        private static List<Vector2> ApplyMiterOffset(List<Vector2> poly, List<Vector2> miters, float distance) {
            var res = new List<Vector2>(poly.Count);
            for (int i = 0; i < poly.Count; i++) {
                res.Add(poly[i] + miters[i] * distance);
            }

            return res;
        }

        private static float ComputeMinEdgeLength(List<Vector2> poly) {
            float minLen = float.MaxValue;
            int n = poly.Count;
            for (int i = 0; i < n; i++) {
                float len = Vector2.Distance(poly[i], poly[(i + 1) % n]);
                if (len < minLen) {
                    minLen = len;
                }
            }

            return minLen;
        }

        private static bool HasSelfIntersection2D(List<Vector2> poly) {
            int n = poly.Count;
            for (int i = 0; i < n; i++) {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                for (int j = i + 2; j < n; j++) {
                    if (i == 0 && j == n - 1) {
                        continue;
                    }

                    Vector2 c = poly[j];
                    Vector2 d = poly[(j + 1) % n];
                    if (SegmentsIntersectOrTouch2D(a, b, c, d)) {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool AreLoopsMutuallyDisjoint(List<Vector2> outer, List<List<Vector2>> holes) {
            for (int h = 0; h < holes.Count; h++) {
                List<Vector2> hole = holes[h];
                if (!IsPointInPolygon2D(hole[0], outer)) {
                    return false;
                }

                for (int i = 0; i < hole.Count; i++) {
                    Vector2 a = hole[i];
                    Vector2 b = hole[(i + 1) % hole.Count];
                    for (int k = 0; k < outer.Count; k++) {
                        if (SegmentsIntersectOrTouch2D(a, b, outer[k], outer[(k + 1) % outer.Count])) {
                            return false;
                        }
                    }

                    for (int h2 = h + 1; h2 < holes.Count; h2++) {
                        List<Vector2> other = holes[h2];
                        for (int k = 0; k < other.Count; k++) {
                            if (SegmentsIntersectOrTouch2D(a, b, other[k], other[(k + 1) % other.Count])) {
                                return false;
                            }
                        }
                    }
                }
            }

            return true;
        }

        private static void ComputeBounds2D(
            List<Vector2> poly,
            out float minX,
            out float maxX,
            out float minY,
            out float maxY) {
            minX = float.MaxValue;
            maxX = float.MinValue;
            minY = float.MaxValue;
            maxY = float.MinValue;

            for (int i = 0; i < poly.Count; i++) {
                Vector2 p = poly[i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }
        }

        private static Vector2 FindGuaranteedInteriorPoint(List<Vector2> ccwPoly) {
            int n = ccwPoly.Count;
            for (int i = 0; i < n; i++) {
                Vector2 a = ccwPoly[(i - 1 + n) % n];
                Vector2 b = ccwPoly[i];
                Vector2 c = ccwPoly[(i + 1) % n];

                if (Cross2D(b - a, c - a) <= 1e-7f) {
                    continue;
                }

                bool anyInside = false;
                for (int k = 0; k < n; k++) {
                    if (k == (i - 1 + n) % n || k == i || k == (i + 1) % n) {
                        continue;
                    }

                    if (IsPointInTriangle2D(ccwPoly[k], a, b, c)) {
                        anyInside = true;
                        break;
                    }
                }

                if (!anyInside) {
                    return (a + b + c) / 3f;
                }
            }

            Vector2 centroid = Vector2.zero;
            for (int i = 0; i < n; i++) {
                centroid += ccwPoly[i];
            }

            centroid /= n;
            if (IsPointInPolygon2D(centroid, ccwPoly)) {
                return centroid;
            }

            ComputeBounds2D(ccwPoly, out float minX, out float maxX, out float minY, out float maxY);
            float probeY = (minY + maxY) * 0.5f;
            var xs = new List<float>(8);
            for (int i = 0, j = n - 1; i < n; j = i++) {
                Vector2 a = ccwPoly[i];
                Vector2 b = ccwPoly[j];
                if ((a.y > probeY) != (b.y > probeY)) {
                    xs.Add(a.x + (b.x - a.x) * (probeY - a.y) / (b.y - a.y));
                }
            }

            if (xs.Count >= 2) {
                xs.Sort();
                return new Vector2((xs[0] + xs[1]) * 0.5f, probeY);
            }

            return centroid;
        }

        private static bool IsPointInPolygon2D(Vector2 p, List<Vector2> poly) {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++) {
                Vector2 a = poly[i];
                Vector2 b = poly[j];
                bool intersect = ((a.y > p.y) != (b.y > p.y)) &&
                                 (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x);
                if (intersect) {
                    inside = !inside;
                }
            }

            return inside;
        }

        private static void AddBevelRingStrip(
            List<Vector2> poly,
            List<Vector2> insetOffsets,
            float insetBack,
            float zBack,
            float radWeightBack,
            float zWeightBack,
            float insetFront,
            float zFront,
            float radWeightFront,
            float zWeightFront,
            float[] perimCum,
            float invPerim,
            float halfD,
            GeometryBuffer outBuf) {
            int n = poly.Count;
            float invDepth = 1f / Mathf.Max(1e-5f, halfD * 2f);
            float vBack = (zBack + halfD) * invDepth;
            float vFront = (zFront + halfD) * invDepth;

            for (int i = 0; i < n; i++) {
                int iNext = (i + 1) % n;
                Vector2 p0 = poly[i];
                Vector2 p1 = poly[iNext];
                Vector2 edge = (p1 - p0).normalized;
                Vector2 outXY = new Vector2(edge.y, -edge.x);

                Vector2 pb0 = p0 + insetOffsets[i] * insetBack;
                Vector2 pb1 = p1 + insetOffsets[iNext] * insetBack;
                Vector2 pf0 = p0 + insetOffsets[i] * insetFront;
                Vector2 pf1 = p1 + insetOffsets[iNext] * insetFront;

                Vector3 nBack = new Vector3(outXY.x * radWeightBack, outXY.y * radWeightBack, zWeightBack).normalized;
                Vector3 nFront = new Vector3(outXY.x * radWeightFront, outXY.y * radWeightFront, zWeightFront).normalized;

                float u0 = perimCum[i] * invPerim;
                float u1 = perimCum[i + 1] * invPerim;

                int vb0 = outBuf.AddVertex(new Vector3(pb0.x, pb0.y, zBack), nBack, new Vector2(u0, vBack));
                int vb1 = outBuf.AddVertex(new Vector3(pb1.x, pb1.y, zBack), nBack, new Vector2(u1, vBack));
                int vf0 = outBuf.AddVertex(new Vector3(pf0.x, pf0.y, zFront), nFront, new Vector2(u0, vFront));
                int vf1 = outBuf.AddVertex(new Vector3(pf1.x, pf1.y, zFront), nFront, new Vector2(u1, vFront));

                outBuf.AddTriangle(vb0, vb1, vf0);
                outBuf.AddTriangle(vb1, vf1, vf0);
            }
        }

        private static List<Vector2> ComputeInwardMiterDirections(List<Vector2> poly) {
            int n = poly.Count;
            var dirs = new List<Vector2>(n);
            for (int i = 0; i < n; i++) {
                Vector2 pPrev = poly[(i - 1 + n) % n];
                Vector2 pCurr = poly[i];
                Vector2 pNext = poly[(i + 1) % n];

                Vector2 ePrev = (pCurr - pPrev).normalized;
                Vector2 eNext = (pNext - pCurr).normalized;
                Vector2 nPrev = new Vector2(-ePrev.y, ePrev.x);
                Vector2 nNext = new Vector2(-eNext.y, eNext.x);

                Vector2 bisector = nPrev + nNext;
                if (bisector.sqrMagnitude < 1e-6f) {
                    dirs.Add(nNext);
                    continue;
                }

                bisector.Normalize();
                float cosHalf = Vector2.Dot(bisector, nNext);
                float miterScale = Mathf.Min(2.0f, 1f / Mathf.Max(0.5f, cosHalf));
                dirs.Add(bisector * miterScale);
            }

            return dirs;
        }

        private static bool TryTriangulateEarClipping(List<Vector2> poly, out List<int> outIndices) {
            int n = poly.Count;
            outIndices = new List<int>(Mathf.Max(3, (n - 2) * 3));
            if (n < 3) {
                return false;
            }

            var remaining = new List<int>(n);
            for (int i = 0; i < n; i++) {
                remaining.Add(i);
            }

            int guard = 0;
            int maxIterations = n * n + 32;

            while (remaining.Count > 3 && guard < maxIterations) {
                guard++;
                int bestR = -1;
                int bestPrev = -1;
                int bestCurr = -1;
                int bestNext = -1;
                float bestQuality = -1f;
                int remCount = remaining.Count;

                for (int r = 0; r < remCount; r++) {
                    int iPrev = remaining[(r - 1 + remCount) % remCount];
                    int iCurr = remaining[r];
                    int iNext = remaining[(r + 1) % remCount];

                    Vector2 a = poly[iPrev];
                    Vector2 b = poly[iCurr];
                    Vector2 c = poly[iNext];

                    float area2 = Cross2D(b - a, c - a);
                    if (area2 <= 1e-8f) {
                        continue;
                    }

                    bool anyInside = false;
                    for (int k = 0; k < remCount; k++) {
                        int idx = remaining[k];
                        if (idx == iPrev || idx == iCurr || idx == iNext) {
                            continue;
                        }

                        Vector2 pt = poly[idx];
                        if (Vector2.SqrMagnitude(pt - a) < 1e-10f ||
                            Vector2.SqrMagnitude(pt - b) < 1e-10f ||
                            Vector2.SqrMagnitude(pt - c) < 1e-10f) {
                            continue;
                        }

                        if (IsPointInTriangle2D(pt, a, b, c)) {
                            anyInside = true;
                            break;
                        }
                    }

                    if (anyInside) {
                        continue;
                    }

                    float maxEdgeSq = Mathf.Max(
                        Vector2.SqrMagnitude(b - a),
                        Mathf.Max(Vector2.SqrMagnitude(c - b), Vector2.SqrMagnitude(a - c)));
                    float quality = area2 / Mathf.Max(1e-10f, maxEdgeSq);
                    if (quality > bestQuality) {
                        bestQuality = quality;
                        bestR = r;
                        bestPrev = iPrev;
                        bestCurr = iCurr;
                        bestNext = iNext;
                    }
                }

                if (bestR < 0) {
                    return false;
                }

                outIndices.Add(bestPrev);
                outIndices.Add(bestCurr);
                outIndices.Add(bestNext);
                remaining.RemoveAt(bestR);
            }

            if (remaining.Count != 3) {
                return false;
            }

            outIndices.Add(remaining[0]);
            outIndices.Add(remaining[1]);
            outIndices.Add(remaining[2]);
            return true;
        }

        private static bool IsPointInTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c) {
            const float eps = -1e-6f;
            float c1 = Cross2D(b - a, p - a);
            float c2 = Cross2D(c - b, p - b);
            float c3 = Cross2D(a - c, p - c);
            return c1 >= eps && c2 >= eps && c3 >= eps;
        }

        private static float ComputeSignedArea2D(List<Vector2> poly) {
            float area = 0f;
            int n = poly.Count;
            for (int i = 0; i < n; i++) {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
            }

            return area * 0.5f;
        }

        private static float Cross2D(Vector2 a, Vector2 b) {
            return a.x * b.y - a.y * b.x;
        }

        private static void GenerateLoft(CustomMesh3DSpec spec, CustomMesh3DCommand cmd, GeometryBuffer outBuf) {
            var spine = new List<Vector3>(cmd.PointsCount);
            for (int i = 0; i < cmd.PointsCount; i++) {
                Vector3 pt = spec.Points3D[cmd.PointsStartIndex + i];
                if (spine.Count == 0 || Vector3.Distance(pt, spine[spine.Count - 1]) > 1e-5f) {
                    spine.Add(pt);
                }
            }

            if (spine.Count < 2) {
                throw new FxStudioBuildException(
                    $"Loft in CustomMesh3D '{spec.Name}' requires at least 2 distinct spine points.");
            }

            List<Vector2> cross = PrepareSimpleCcwPolygon(
                spec.Points2D,
                cmd.CrossSectionStartIndex,
                cmd.CrossSectionCount);

            if (cross == null || cross.Count < 3) {
                throw new FxStudioBuildException(
                    $"Loft in CustomMesh3D '{spec.Name}' crossSection2D collapsed to degenerate contour.");
            }

            BuildParallelTransportFrames(
                spine,
                $"Loft in CustomMesh3D '{spec.Name}'",
                out float[] arcLen,
                out float totalSpineLen,
                out Vector3[] tangents,
                out Vector3[] frameNormals,
                out Vector3[] frameBinormals);

            int spineCount = spine.Count;

            int cCount = cross.Count;
            var ringPositions = new Vector3[spineCount * (cCount + 1)];
            var ringUvs = new Vector2[spineCount * (cCount + 1)];
            var ringPerims = new float[spineCount];
            var ringCum = new float[cCount + 1];
            int ringStride = cCount + 1;
            float maxRingPerim = 0f;

            for (int i = 0; i < spineCount; i++) {
                float v = arcLen[i] / totalSpineLen;
                float sx = cmd.ScaleCurveX != null ? Mathf.Max(0.002f, cmd.ScaleCurveX.Evaluate(v)) : 1f;
                float sy = cmd.ScaleCurveY != null ? Mathf.Max(0.002f, cmd.ScaleCurveY.Evaluate(v)) : 1f;
                float twistRad = cmd.TwistCurve != null ? cmd.TwistCurve.Evaluate(v) * Mathf.Deg2Rad : 0f;
                float cosT = Mathf.Cos(twistRad);
                float sinT = Mathf.Sin(twistRad);

                Vector3 center = spine[i];
                Vector3 nAxis = frameNormals[i];
                Vector3 bAxis = frameBinormals[i];

                for (int j = 0; j <= cCount; j++) {
                    Vector2 cp = cross[j % cCount];
                    float px = cp.x * sx;
                    float py = cp.y * sy;
                    float rx = px * cosT - py * sinT;
                    float ry = px * sinT + py * cosT;

                    int idx = i * ringStride + j;
                    ringPositions[idx] = center + nAxis * rx + bAxis * ry;
                }

                float perim = 0f;
                int rowBase = i * ringStride;
                for (int j = 0; j < cCount; j++) {
                    perim += Vector3.Distance(ringPositions[rowBase + j], ringPositions[rowBase + j + 1]);
                }

                ringPerims[i] = perim;
                if (perim > maxRingPerim) {
                    maxRingPerim = perim;
                }
            }

            float safeMaxPerim = Mathf.Max(1e-5f, maxRingPerim);
            for (int i = 0; i < spineCount; i++) {
                float v = arcLen[i] / totalSpineLen;
                int rowBase = i * ringStride;
                float curPerim = ringPerims[i];
                float uSpan = Mathf.Clamp(curPerim / safeMaxPerim, 0.03f, 1.0f);
                float uStart = 0.5f - uSpan * 0.5f;
                float invCurPerim = 1f / Mathf.Max(1e-5f, curPerim);

                float acc = 0f;
                ringCum[0] = 0f;
                for (int j = 0; j < cCount; j++) {
                    acc += Vector3.Distance(ringPositions[rowBase + j], ringPositions[rowBase + j + 1]);
                    ringCum[j + 1] = acc;
                }

                for (int j = 0; j <= cCount; j++) {
                    float localU = curPerim > 1e-5f ? (ringCum[j] * invCurPerim) : (j / (float)cCount);
                    ringUvs[rowBase + j] = new Vector2(uStart + localU * uSpan, v);
                }
            }

            if (cmd.FlatShading) {
                for (int i = 0; i < spineCount - 1; i++) {
                    int rowA = i * ringStride;
                    int rowB = rowA + ringStride;
                    for (int j = 0; j < cCount; j++) {
                        Vector3 p00 = ringPositions[rowA + j];
                        Vector3 p01 = ringPositions[rowA + j + 1];
                        Vector3 p10 = ringPositions[rowB + j];
                        Vector3 p11 = ringPositions[rowB + j + 1];

                        Vector2 uv00 = ringUvs[rowA + j];
                        Vector2 uv01 = ringUvs[rowA + j + 1];
                        Vector2 uv10 = ringUvs[rowB + j];
                        Vector2 uv11 = ringUvs[rowB + j + 1];

                        AddFacetTriangle(outBuf, p00, p01, p10, uv00, uv01, uv10);
                        AddFacetTriangle(outBuf, p01, p11, p10, uv01, uv11, uv10);
                    }
                }
            } else {
                var smoothNormals = new Vector3[ringPositions.Length];
                for (int i = 0; i < spineCount - 1; i++) {
                    int rowA = i * ringStride;
                    int rowB = rowA + ringStride;
                    for (int j = 0; j < cCount; j++) {
                        int i00 = rowA + j;
                        int i01 = rowA + j + 1;
                        int i10 = rowB + j;
                        int i11 = rowB + j + 1;

                        Vector3 n1 = Vector3.Cross(ringPositions[i01] - ringPositions[i00], ringPositions[i10] - ringPositions[i00]);
                        Vector3 n2 = Vector3.Cross(ringPositions[i11] - ringPositions[i01], ringPositions[i10] - ringPositions[i01]);

                        smoothNormals[i00] += n1;
                        smoothNormals[i01] += n1 + n2;
                        smoothNormals[i10] += n1 + n2;
                        smoothNormals[i11] += n2;
                    }
                }

                for (int i = 0; i < spineCount; i++) {
                    int seamStart = i * ringStride;
                    int seamEnd = seamStart + cCount;
                    Vector3 combinedSeam = smoothNormals[seamStart] + smoothNormals[seamEnd];
                    smoothNormals[seamStart] = combinedSeam;
                    smoothNormals[seamEnd] = combinedSeam;
                }

                int sideVertBase = outBuf.Vertices.Count;
                for (int i = 0; i < ringPositions.Length; i++) {
                    Vector3 n = smoothNormals[i];
                    if (n.sqrMagnitude <= 1e-8f) {
                        int spineIdx = i / ringStride;
                        Vector3 radialFallback = ringPositions[i] - spine[spineIdx];
                        n = radialFallback.sqrMagnitude > 1e-8f ? radialFallback.normalized : frameNormals[spineIdx];
                    } else {
                        n.Normalize();
                    }

                    outBuf.AddVertex(ringPositions[i], n, ringUvs[i]);
                }

                for (int i = 0; i < spineCount - 1; i++) {
                    int rowA = sideVertBase + i * ringStride;
                    int rowB = rowA + ringStride;
                    for (int j = 0; j < cCount; j++) {
                        int v00 = rowA + j;
                        int v01 = rowA + j + 1;
                        int v10 = rowB + j;
                        int v11 = rowB + j + 1;

                        outBuf.AddTriangle(v00, v01, v10);
                        outBuf.AddTriangle(v01, v11, v10);
                    }
                }
            }

            if (cmd.CapEnds && TryTriangulateEarClipping(cross, out List<int> capTris)) {
                ComputeBounds2D(cross, out float minX, out float maxX, out float minY, out float maxY);
                float crossCenterX = (minX + maxX) * 0.5f;
                float crossCenterY = (minY + maxY) * 0.5f;
                float crossAbsArea = Mathf.Abs(ComputeSignedArea2D(cross));
                float sideTexelDensity = Mathf.Sqrt(Mathf.Max(1e-5f, safeMaxPerim * totalSpineLen));
                float invCapDensity = 1f / sideTexelDensity;

                float startSx = cmd.ScaleCurveX != null ? Mathf.Max(0.002f, cmd.ScaleCurveX.Evaluate(0f)) : 1f;
                float startSy = cmd.ScaleCurveY != null ? Mathf.Max(0.002f, cmd.ScaleCurveY.Evaluate(0f)) : 1f;
                if (startSx > 0.02f && startSy > 0.02f && (crossAbsArea * startSx * startSy) > 1e-5f) {
                    Vector3 capN = -tangents[0];
                    int capBase = outBuf.Vertices.Count;
                    for (int j = 0; j < cCount; j++) {
                        Vector2 cp = cross[j];
                        Vector2 uv = new Vector2(
                            0.5f + ((cp.x - crossCenterX) * startSx) * invCapDensity,
                            0.5f + ((cp.y - crossCenterY) * startSy) * invCapDensity);
                        outBuf.AddVertex(ringPositions[j], capN, uv);
                    }

                    for (int t = 0; t < capTris.Count; t += 3) {
                        outBuf.AddTriangle(capBase + capTris[t], capBase + capTris[t + 2], capBase + capTris[t + 1]);
                    }
                }

                float endSx = cmd.ScaleCurveX != null ? Mathf.Max(0.002f, cmd.ScaleCurveX.Evaluate(1f)) : 1f;
                float endSy = cmd.ScaleCurveY != null ? Mathf.Max(0.002f, cmd.ScaleCurveY.Evaluate(1f)) : 1f;
                if (endSx > 0.02f && endSy > 0.02f && (crossAbsArea * endSx * endSy) > 1e-5f) {
                    Vector3 capN = tangents[spineCount - 1];
                    int lastRow = (spineCount - 1) * ringStride;
                    int capBase = outBuf.Vertices.Count;
                    for (int j = 0; j < cCount; j++) {
                        Vector2 cp = cross[j];
                        Vector2 uv = new Vector2(
                            0.5f + ((cp.x - crossCenterX) * endSx) * invCapDensity,
                            0.5f + ((cp.y - crossCenterY) * endSy) * invCapDensity);
                        outBuf.AddVertex(ringPositions[lastRow + j], capN, uv);
                    }

                    for (int t = 0; t < capTris.Count; t += 3) {
                        outBuf.AddTriangle(capBase + capTris[t], capBase + capTris[t + 1], capBase + capTris[t + 2]);
                    }
                }
            }
        }
    }
}
