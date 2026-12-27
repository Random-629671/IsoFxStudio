using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public static class FxSvgPathParser {
        public const int MaxSubpaths = 64;
        public const int MaxSegmentsPerPath = 4096;
        private const int MaxCurveSubdivisions = 32;

        public static void Parse(
            string pathData,
            float viewBoxHeight,
            bool svgYDown,
            List<Vector2> outPoints,
            List<int> outSubpathPointCounts) {
            if (string.IsNullOrWhiteSpace(pathData)) {
                throw new FxStudioBuildException("SVG path data cannot be null or empty.");
            }

            if (outPoints == null || outSubpathPointCounts == null) {
                throw new FxStudioBuildException("SVG parser output lists cannot be null.");
            }

            int startPointsLen = outPoints.Count;
            int startSubpathLen = outSubpathPointCounts.Count;

            try {
                var reader = new PathReader(pathData);
                var currentPoints = new List<Vector2>(64);
                int totalSubpaths = 0;
                int totalSegments = 0;

                Vector2 current = Vector2.zero;
                Vector2 subpathStart = Vector2.zero;
                Vector2 lastCubicCtrl = Vector2.zero;
                Vector2 lastQuadCtrl = Vector2.zero;
                char prevCmd = '\0';
                char activeCmd = '\0';
                bool hasCurrent = false;
                bool needsSubpathStartSeed = false;
                float tessScale = 1f / Mathf.Max(1f, viewBoxHeight);

                while (true) {
                    reader.SkipWhitespaceAndCommas();
                    if (reader.IsAtEnd) {
                        break;
                    }

                    char peek = reader.Peek();
                    if (IsCommandChar(peek)) {
                        activeCmd = reader.ReadChar();
                    } else if (activeCmd == '\0') {
                        throw new FxStudioBuildException(
                            $"SVG path must begin with a command letter, found '{peek}' at index {reader.Index}.");
                    } else if (activeCmd == 'M') {
                        activeCmd = 'L';
                    } else if (activeCmd == 'm') {
                        activeCmd = 'l';
                    }

                    bool isRelative = char.IsLower(activeCmd);
                    char upper = char.ToUpperInvariant(activeCmd);

                    switch (upper) {
                        case 'M': {
                            FlushSubpath(currentPoints, svgYDown, viewBoxHeight, outPoints, outSubpathPointCounts, ref totalSubpaths);
                            Vector2 p = ReadPoint(ref reader, isRelative, hasCurrent ? current : Vector2.zero);
                            current = p;
                            subpathStart = p;
                            hasCurrent = true;
                            needsSubpathStartSeed = false;
                            currentPoints.Add(p);
                            lastCubicCtrl = current;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            activeCmd = isRelative ? 'l' : 'L';
                            break;
                        }
                        case 'L': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            Vector2 p = ReadPoint(ref reader, isRelative, current);
                            AddSegmentPoint(currentPoints, ref current, p, ref totalSegments);
                            lastCubicCtrl = current;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'H': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            float x = reader.ReadFloat();
                            if (isRelative) {
                                x += current.x;
                            }

                            Vector2 p = new Vector2(x, current.y);
                            AddSegmentPoint(currentPoints, ref current, p, ref totalSegments);
                            lastCubicCtrl = current;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'V': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            float y = reader.ReadFloat();
                            if (isRelative) {
                                y += current.y;
                            }

                            Vector2 p = new Vector2(current.x, y);
                            AddSegmentPoint(currentPoints, ref current, p, ref totalSegments);
                            lastCubicCtrl = current;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'Q': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            Vector2 ctrl = ReadPoint(ref reader, isRelative, current);
                            Vector2 end = ReadPoint(ref reader, isRelative, current);
                            TessellateQuadratic(currentPoints, current, ctrl, end, tessScale, ref totalSegments);
                            current = end;
                            lastQuadCtrl = ctrl;
                            lastCubicCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'T': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            Vector2 ctrl = (prevCmd == 'Q' || prevCmd == 'T')
                                ? current * 2f - lastQuadCtrl
                                : current;
                            Vector2 end = ReadPoint(ref reader, isRelative, current);
                            TessellateQuadratic(currentPoints, current, ctrl, end, tessScale, ref totalSegments);
                            current = end;
                            lastQuadCtrl = ctrl;
                            lastCubicCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'C': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            Vector2 c1 = ReadPoint(ref reader, isRelative, current);
                            Vector2 c2 = ReadPoint(ref reader, isRelative, current);
                            Vector2 end = ReadPoint(ref reader, isRelative, current);
                            TessellateCubic(currentPoints, current, c1, c2, end, tessScale, ref totalSegments);
                            current = end;
                            lastCubicCtrl = c2;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'S': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            Vector2 c1 = (prevCmd == 'C' || prevCmd == 'S')
                                ? current * 2f - lastCubicCtrl
                                : current;
                            Vector2 c2 = ReadPoint(ref reader, isRelative, current);
                            Vector2 end = ReadPoint(ref reader, isRelative, current);
                            TessellateCubic(currentPoints, current, c1, c2, end, tessScale, ref totalSegments);
                            current = end;
                            lastCubicCtrl = c2;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'A': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            SeedSubpathStartIfNeeded(currentPoints, ref needsSubpathStartSeed, subpathStart);
                            float rx = reader.ReadFloat();
                            float ry = reader.ReadFloat();
                            float xAxisRotDeg = reader.ReadFloat();
                            bool largeArc = reader.ReadFlag();
                            bool sweep = reader.ReadFlag();
                            Vector2 end = ReadPoint(ref reader, isRelative, current);
                            TessellateArc(
                                currentPoints,
                                current,
                                end,
                                rx,
                                ry,
                                xAxisRotDeg,
                                largeArc,
                                sweep,
                                ref totalSegments);
                            current = end;
                            lastCubicCtrl = current;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            break;
                        }
                        case 'Z': {
                            EnsureCurrent(hasCurrent, upper, reader.Index);
                            if (Vector2.SqrMagnitude(current - subpathStart) > 1e-8f) {
                                AddSegmentPoint(currentPoints, ref current, subpathStart, ref totalSegments);
                            } else {
                                current = subpathStart;
                            }

                            FlushSubpath(currentPoints, svgYDown, viewBoxHeight, outPoints, outSubpathPointCounts, ref totalSubpaths);
                            needsSubpathStartSeed = true;
                            lastCubicCtrl = current;
                            lastQuadCtrl = current;
                            prevCmd = upper;
                            activeCmd = '\0';
                            break;
                        }
                        default:
                            throw new FxStudioBuildException(
                                $"Unsupported SVG path command '{activeCmd}' at index {reader.Index}.");
                    }
                }

                FlushSubpath(currentPoints, svgYDown, viewBoxHeight, outPoints, outSubpathPointCounts, ref totalSubpaths);

                if (outSubpathPointCounts.Count == startSubpathLen) {
                    throw new FxStudioBuildException("SVG path produced no valid subpaths with at least 2 points.");
                }
            } catch {
                if (outPoints.Count > startPointsLen) {
                    outPoints.RemoveRange(startPointsLen, outPoints.Count - startPointsLen);
                }

                if (outSubpathPointCounts.Count > startSubpathLen) {
                    outSubpathPointCounts.RemoveRange(startSubpathLen, outSubpathPointCounts.Count - startSubpathLen);
                }

                throw;
            }
        }

        private static bool IsCommandChar(char c) {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }

        private static void SeedSubpathStartIfNeeded(
            List<Vector2> currentPoints,
            ref bool needsSeed,
            Vector2 subpathStart) {
            if (!needsSeed) {
                return;
            }

            currentPoints.Add(subpathStart);
            needsSeed = false;
        }

        private static void EnsureCurrent(bool hasCurrent, char cmd, int charIndex) {
            if (!hasCurrent) {
                throw new FxStudioBuildException(
                    $"SVG path command '{cmd}' at index {charIndex} cannot appear before an initial MoveTo ('M'/'m').");
            }
        }

        private static Vector2 ReadPoint(ref PathReader reader, bool relative, Vector2 origin) {
            float x = reader.ReadFloat();
            float y = reader.ReadFloat();
            return relative ? new Vector2(origin.x + x, origin.y + y) : new Vector2(x, y);
        }

        private static void AddSegmentPoint(
            List<Vector2> pts,
            ref Vector2 current,
            Vector2 next,
            ref int totalSegments) {
            if (totalSegments + 1 > MaxSegmentsPerPath) {
                throw new FxStudioBuildException(
                    $"SVG path exceeded MaxSegmentsPerPath ({MaxSegmentsPerPath}).");
            }

            if (pts.Count == 0 || Vector2.SqrMagnitude(next - pts[pts.Count - 1]) > 1e-9f) {
                pts.Add(next);
                totalSegments++;
            }

            current = next;
        }

        private static void TessellateQuadratic(
            List<Vector2> pts,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            float tessScale,
            ref int totalSegments) {
            float approxLen = (Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2)) * tessScale;
            int steps = Mathf.Clamp(Mathf.CeilToInt(approxLen * 12f), 6, MaxCurveSubdivisions);
            if (totalSegments + steps > MaxSegmentsPerPath) {
                throw new FxStudioBuildException(
                    $"SVG path exceeded MaxSegmentsPerPath ({MaxSegmentsPerPath}).");
            }

            for (int i = 1; i <= steps; i++) {
                float t = i / (float)steps;
                float u = 1f - t;
                Vector2 pt = (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
                if (pts.Count == 0 || Vector2.SqrMagnitude(pt - pts[pts.Count - 1]) > 1e-9f) {
                    pts.Add(pt);
                    totalSegments++;
                }
            }
        }

        private static void TessellateCubic(
            List<Vector2> pts,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            float tessScale,
            ref int totalSegments) {
            float approxLen = (Vector2.Distance(p0, p1) + Vector2.Distance(p1, p2) + Vector2.Distance(p2, p3)) * tessScale;
            int steps = Mathf.Clamp(Mathf.CeilToInt(approxLen * 14f), 8, MaxCurveSubdivisions);
            if (totalSegments + steps > MaxSegmentsPerPath) {
                throw new FxStudioBuildException(
                    $"SVG path exceeded MaxSegmentsPerPath ({MaxSegmentsPerPath}).");
            }

            for (int i = 1; i <= steps; i++) {
                float t = i / (float)steps;
                float u = 1f - t;
                float u2 = u * u;
                float t2 = t * t;
                Vector2 pt = (u2 * u) * p0 + (3f * u2 * t) * p1 + (3f * u * t2) * p2 + (t2 * t) * p3;
                if (pts.Count == 0 || Vector2.SqrMagnitude(pt - pts[pts.Count - 1]) > 1e-9f) {
                    pts.Add(pt);
                    totalSegments++;
                }
            }
        }

        private static void TessellateArc(
            List<Vector2> pts,
            Vector2 p1,
            Vector2 p2,
            float rxIn,
            float ryIn,
            float xAxisRotDeg,
            bool largeArc,
            bool sweep,
            ref int totalSegments) {
            if (Vector2.SqrMagnitude(p2 - p1) <= 1e-9f) {
                return;
            }

            float rx = Mathf.Abs(rxIn);
            float ry = Mathf.Abs(ryIn);
            if (rx <= 1e-6f || ry <= 1e-6f) {
                Vector2 cur = p1;
                AddSegmentPoint(pts, ref cur, p2, ref totalSegments);
                return;
            }

            float phi = xAxisRotDeg * Mathf.Deg2Rad;
            float cosPhi = Mathf.Cos(phi);
            float sinPhi = Mathf.Sin(phi);

            float dx2 = (p1.x - p2.x) * 0.5f;
            float dy2 = (p1.y - p2.y) * 0.5f;
            float x1p = cosPhi * dx2 + sinPhi * dy2;
            float y1p = -sinPhi * dx2 + cosPhi * dy2;

            float rxSq = rx * rx;
            float rySq = ry * ry;
            float x1pSq = x1p * x1p;
            float y1pSq = y1p * y1p;

            float lambda = (x1pSq / rxSq) + (y1pSq / rySq);
            if (lambda > 1f) {
                float scale = Mathf.Sqrt(lambda);
                rx *= scale;
                ry *= scale;
                rxSq = rx * rx;
                rySq = ry * ry;
            }

            float num = Mathf.Max(0f, rxSq * rySq - rxSq * y1pSq - rySq * x1pSq);
            float den = rxSq * y1pSq + rySq * x1pSq;
            float factor = den > 1e-12f ? Mathf.Sqrt(num / den) : 0f;
            if (largeArc == sweep) {
                factor = -factor;
            }

            float cxp = factor * ((rx * y1p) / ry);
            float cyp = factor * (-(ry * x1p) / rx);

            float cx = cosPhi * cxp - sinPhi * cyp + (p1.x + p2.x) * 0.5f;
            float cy = sinPhi * cxp + cosPhi * cyp + (p1.y + p2.y) * 0.5f;

            Vector2 startVec = new Vector2((x1p - cxp) / rx, (y1p - cyp) / ry);
            Vector2 endVec = new Vector2((-x1p - cxp) / rx, (-y1p - cyp) / ry);

            float theta1 = SignedVectorAngle(Vector2.right, startVec);
            float dTheta = SignedVectorAngle(startVec, endVec);

            if (!sweep && dTheta > 0f) {
                dTheta -= Mathf.PI * 2f;
            } else if (sweep && dTheta < 0f) {
                dTheta += Mathf.PI * 2f;
            }

            int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(dTheta) * 16f / Mathf.PI), 4, MaxCurveSubdivisions);
            if (totalSegments + steps > MaxSegmentsPerPath) {
                throw new FxStudioBuildException(
                    $"SVG path exceeded MaxSegmentsPerPath ({MaxSegmentsPerPath}).");
            }

            for (int i = 1; i <= steps; i++) {
                float theta = theta1 + dTheta * (i / (float)steps);
                float cosT = Mathf.Cos(theta);
                float sinT = Mathf.Sin(theta);
                float px = cosPhi * (rx * cosT) - sinPhi * (ry * sinT) + cx;
                float py = sinPhi * (rx * cosT) + cosPhi * (ry * sinT) + cy;
                Vector2 pt = i == steps ? p2 : new Vector2(px, py);
                if (pts.Count == 0 || Vector2.SqrMagnitude(pt - pts[pts.Count - 1]) > 1e-9f) {
                    pts.Add(pt);
                    totalSegments++;
                }
            }
        }

        private static float SignedVectorAngle(Vector2 u, Vector2 v) {
            float dot = Vector2.Dot(u, v);
            float det = u.x * v.y - u.y * v.x;
            return Mathf.Atan2(det, dot);
        }

        private static void FlushSubpath(
            List<Vector2> currentPoints,
            bool svgYDown,
            float viewBoxHeight,
            List<Vector2> outPoints,
            List<int> outSubpathPointCounts,
            ref int totalSubpaths) {
            if (currentPoints.Count >= 2) {
                if (totalSubpaths + 1 > MaxSubpaths) {
                    throw new FxStudioBuildException(
                        $"SVG path exceeded MaxSubpaths ({MaxSubpaths}).");
                }

                for (int i = 0; i < currentPoints.Count; i++) {
                    Vector2 p = currentPoints[i];
                    outPoints.Add(svgYDown ? new Vector2(p.x, viewBoxHeight - p.y) : p);
                }

                outSubpathPointCounts.Add(currentPoints.Count);
                totalSubpaths++;
            }

            currentPoints.Clear();
        }

        private struct PathReader {
            private readonly string _src;
            public int Index;

            public bool IsAtEnd => Index >= _src.Length;

            public PathReader(string src) {
                _src = src;
                Index = 0;
            }

            public char Peek() {
                return _src[Index];
            }

            public char ReadChar() {
                return _src[Index++];
            }

            public void SkipWhitespaceAndCommas() {
                while (Index < _src.Length) {
                    char c = _src[Index];
                    if (char.IsWhiteSpace(c) || c == ',') {
                        Index++;
                    } else {
                        break;
                    }
                }
            }

            public bool ReadFlag() {
                SkipWhitespaceAndCommas();
                if (IsAtEnd) {
                    throw new FxStudioBuildException(
                        $"Unexpected end of SVG path while expecting arc flag ('0' or '1') at index {Index}.");
                }

                char c = _src[Index++];
                if (c == '0') {
                    return false;
                }

                if (c == '1') {
                    return true;
                }

                throw new FxStudioBuildException(
                    $"Invalid SVG arc flag '{c}' at index {Index - 1}. Expected '0' or '1'.");
            }

            public float ReadFloat() {
                SkipWhitespaceAndCommas();
                if (IsAtEnd) {
                    throw new FxStudioBuildException(
                        $"Unexpected end of SVG path while expecting number at index {Index}.");
                }

                int start = Index;
                if (_src[Index] == '+' || _src[Index] == '-') {
                    Index++;
                }

                bool hasDigits = false;
                while (Index < _src.Length && char.IsDigit(_src[Index])) {
                    hasDigits = true;
                    Index++;
                }

                if (Index < _src.Length && _src[Index] == '.') {
                    Index++;
                    while (Index < _src.Length && char.IsDigit(_src[Index])) {
                        hasDigits = true;
                        Index++;
                    }
                }

                if (!hasDigits) {
                    throw new FxStudioBuildException(
                        $"Invalid numeric token in SVG path near index {start}.");
                }

                if (Index < _src.Length && (_src[Index] == 'e' || _src[Index] == 'E')) {
                    int expPos = Index;
                    Index++;
                    if (Index < _src.Length && (_src[Index] == '+' || _src[Index] == '-')) {
                        Index++;
                    }

                    bool hasExpDigits = false;
                    while (Index < _src.Length && char.IsDigit(_src[Index])) {
                        hasExpDigits = true;
                        Index++;
                    }

                    if (!hasExpDigits) {
                        throw new FxStudioBuildException(
                            $"Malformed exponent in SVG path near index {expPos}.");
                    }
                }

                string token = _src.Substring(start, Index - start);
                if (!float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float val) ||
                    float.IsNaN(val) ||
                    float.IsInfinity(val)) {
                    throw new FxStudioBuildException(
                        $"Failed to parse finite number '{token}' in SVG path at index {start}.");
                }

                return val;
            }
        }
    }
}
