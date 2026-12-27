using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed class FxBeamBuffer {
        public readonly BeamGeometryMode GeometryMode;
        public readonly int MainSegments;
        public readonly int RadialSegments;
        public readonly int BranchCount;
        public readonly int BranchSegments;
        public readonly int MaxPolylinePoints;

        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Vector2[] Uvs;
        public readonly Color[] Colors;
        public readonly int[] Indices;

        public readonly Vector3[] PointsScratch;
        public readonly Vector3[] TangentsScratch;
        public readonly Vector3[] FrameNormalsScratch;
        public readonly Vector3[] FrameBinormalsScratch;
        public readonly Vector2[] RadialJitterScratch;
        public readonly Vector3[] MainPointsCopy;

        public FxBeamBuffer(
            BeamGeometryMode geometryMode,
            int mainSegments,
            int radialSegments,
            int branchCount,
            int branchSegments) {
            GeometryMode = geometryMode;
            MainSegments = Mathf.Clamp(mainSegments, 2, 128);
            RadialSegments = Mathf.Clamp(radialSegments, 3, 24);
            BranchCount = Mathf.Clamp(branchCount, 0, 16);
            BranchSegments = Mathf.Clamp(branchSegments, 2, 64);

            int mainPointCount = MainSegments + 1;
            int branchPointCount = BranchSegments + 1;
            MaxPolylinePoints = Mathf.Max(mainPointCount, branchPointCount);

            int vertsPerRing = geometryMode == BeamGeometryMode.CrossedRibbon ? 4 : (RadialSegments + 1);
            int indicesPerSeg = geometryMode == BeamGeometryMode.CrossedRibbon ? 12 : (RadialSegments * 6);

            int totalVerts = mainPointCount * vertsPerRing + BranchCount * branchPointCount * vertsPerRing;
            int totalIndices = MainSegments * indicesPerSeg + BranchCount * BranchSegments * indicesPerSeg;

            Vertices = new Vector3[totalVerts];
            Normals = new Vector3[totalVerts];
            Uvs = new Vector2[totalVerts];
            Colors = new Color[totalVerts];
            Indices = new int[totalIndices];

            PointsScratch = new Vector3[MaxPolylinePoints];
            TangentsScratch = new Vector3[MaxPolylinePoints];
            FrameNormalsScratch = new Vector3[MaxPolylinePoints];
            FrameBinormalsScratch = new Vector3[MaxPolylinePoints];
            RadialJitterScratch = new Vector2[MaxPolylinePoints];
            MainPointsCopy = new Vector3[mainPointCount];

            BuildStaticTopology();
        }

        private void BuildStaticTopology() {
            int vertCursor = 0;
            int idxCursor = 0;

            BuildPolylineTopology(MainSegments, ref vertCursor, ref idxCursor);
            for (int b = 0; b < BranchCount; b++) {
                BuildPolylineTopology(BranchSegments, ref vertCursor, ref idxCursor);
            }
        }

        private void BuildPolylineTopology(int segs, ref int vertCursor, ref int idxCursor) {
            int pointCount = segs + 1;
            if (GeometryMode == BeamGeometryMode.CrossedRibbon) {
                for (int i = 0; i < pointCount; i++) {
                    float u = i / (float)segs;
                    int baseV = vertCursor + i * 4;
                    Uvs[baseV + 0] = new Vector2(u, 0f);
                    Uvs[baseV + 1] = new Vector2(u, 1f);
                    Uvs[baseV + 2] = new Vector2(u, 0f);
                    Uvs[baseV + 3] = new Vector2(u, 1f);

                    if (i < segs) {
                        int nextV = baseV + 4;
                        Indices[idxCursor++] = baseV + 0;
                        Indices[idxCursor++] = baseV + 1;
                        Indices[idxCursor++] = nextV + 1;
                        Indices[idxCursor++] = baseV + 0;
                        Indices[idxCursor++] = nextV + 1;
                        Indices[idxCursor++] = nextV + 0;

                        Indices[idxCursor++] = baseV + 2;
                        Indices[idxCursor++] = baseV + 3;
                        Indices[idxCursor++] = nextV + 3;
                        Indices[idxCursor++] = baseV + 2;
                        Indices[idxCursor++] = nextV + 3;
                        Indices[idxCursor++] = nextV + 2;
                    }
                }

                vertCursor += pointCount * 4;
                return;
            }

            int ringStride = RadialSegments + 1;
            for (int i = 0; i < pointCount; i++) {
                float u = i / (float)segs;
                int rowBase = vertCursor + i * ringStride;
                for (int j = 0; j <= RadialSegments; j++) {
                    Uvs[rowBase + j] = new Vector2(u, j / (float)RadialSegments);
                }

                if (i < segs) {
                    int nextRowBase = rowBase + ringStride;
                    for (int j = 0; j < RadialSegments; j++) {
                        int v00 = rowBase + j;
                        int v01 = rowBase + j + 1;
                        int v10 = nextRowBase + j;
                        int v11 = nextRowBase + j + 1;

                        Indices[idxCursor++] = v00;
                        Indices[idxCursor++] = v01;
                        Indices[idxCursor++] = v10;
                        Indices[idxCursor++] = v01;
                        Indices[idxCursor++] = v11;
                        Indices[idxCursor++] = v10;
                    }
                }
            }

            vertCursor += pointCount * ringStride;
        }
    }

    public static class FxBeamMeshGenerator {
        public static Mesh CreateInitializedMesh(string name, FxBeamBuffer buffer) {
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.vertices = buffer.Vertices;
            mesh.normals = buffer.Normals;
            mesh.uv = buffer.Uvs;
            mesh.colors = buffer.Colors;
            mesh.triangles = buffer.Indices;
            mesh.RecalculateBounds();
            return mesh;
        }

        public static void GenerateIntoMesh(
            Mesh targetMesh,
            FxBeamBuffer buffer,
            Vector3 startPoint,
            Vector3 endPoint,
            float jitterRadius,
            float jaggedness,
            float arcHeight,
            bool pinEnds,
            AnimationCurve radiusEnvelopeCurve,
            float startWidth,
            float endWidth,
            AnimationCurve widthCurve,
            float branchLengthRatio,
            float branchRadiusScale,
            float scale,
            uint seed,
            bool uploadTopology = false,
            bool useCubicBezier = false,
            Vector3 bezierControlA = default,
            Vector3 bezierControlB = default,
            float waveSineAmp = 0f,
            float waveSineFreq = 2.0f,
            float waveSineSpeed = 2.0f,
            float elapsedSeconds = 0f) {
            if (targetMesh == null || buffer == null) {
                return;
            }

            uint rngState = seed == 0u ? 1u : seed;
            float scaledRadius = Mathf.Max(0f, jitterRadius) * scale;
            float scaledArc = arcHeight * scale;
            float scaledStartW = Mathf.Max(0.002f, startWidth) * scale;
            float scaledEndW = Mathf.Max(0.001f, endWidth) * scale;
            float scaledWaveAmp = Mathf.Max(0f, waveSineAmp) * scale;

            int mainSegs = buffer.MainSegments;
            int mainPointCount = mainSegs + 1;
            Vector3 mainChordDelta = endPoint - startPoint;
            float mainChordLen = mainChordDelta.magnitude;
            Vector3 mainChordForward = mainChordLen > 1e-4f ? (mainChordDelta / mainChordLen) : Vector3.forward;
            BuildOrthonormalBasis(mainChordForward, out Vector3 mainChordRight, out Vector3 mainChordUp);

            BuildJaggedPolyline(
                startPoint,
                endPoint,
                mainSegs,
                scaledRadius,
                jaggedness,
                scaledArc,
                pinEnds,
                pinBothEnds: true,
                radiusEnvelopeCurve,
                useCubicBezier,
                bezierControlA * scale,
                bezierControlB * scale,
                scaledWaveAmp,
                waveSineFreq,
                waveSineSpeed,
                elapsedSeconds,
                ref rngState,
                buffer.PointsScratch,
                buffer.RadialJitterScratch);

            for (int i = 0; i < mainPointCount; i++) {
                buffer.MainPointsCopy[i] = buffer.PointsScratch[i];
            }

            int vertCursor = 0;
            WritePolylineGeometry(
                buffer,
                buffer.PointsScratch,
                mainPointCount,
                scaledStartW,
                scaledEndW,
                widthCurve,
                tipAlphaFade: false,
                colorGain: 1.0f,
                mainChordRight,
                ref vertCursor);

            if (buffer.BranchCount > 0) {
                float mainLen = mainChordLen;
                Vector3 mainForward = mainChordForward;
                Vector3 mainRight = mainChordRight;
                Vector3 mainUp = mainChordUp;

                int branchSegs = buffer.BranchSegments;
                int branchPointCount = branchSegs + 1;
                float branchBaseLen = Mathf.Max(0.25f, mainLen * Mathf.Clamp(branchLengthRatio, 0.08f, 1.0f));
                float branchRadius = scaledRadius * Mathf.Clamp(branchRadiusScale, 0.1f, 1.5f);
                float branchStartW = scaledStartW * 0.55f;
                float branchEndW = scaledEndW * 0.25f;

                int minRootIdx = Mathf.Clamp(Mathf.RoundToInt(mainSegs * 0.18f), 1, Mathf.Max(1, mainSegs - 2));
                int maxRootIdx = Mathf.Clamp(Mathf.RoundToInt(mainSegs * 0.82f), minRootIdx + 1, Mathf.Max(minRootIdx + 1, mainSegs));

                for (int b = 0; b < buffer.BranchCount; b++) {
                    int rootIdx = FxRng.RangeInt(ref rngState, minRootIdx, maxRootIdx);
                    Vector3 bStart = buffer.MainPointsCopy[rootIdx];

                    float forkAngle = FxRng.Range(ref rngState, 24f, 62f) * Mathf.Deg2Rad;
                    float azimuth = FxRng.Range(ref rngState, 0f, Mathf.PI * 2f);
                    Vector3 radial = mainRight * Mathf.Cos(azimuth) + mainUp * Mathf.Sin(azimuth);
                    Vector3 bDir = (mainForward * Mathf.Cos(forkAngle) + radial * Mathf.Sin(forkAngle)).normalized;
                    float bLen = branchBaseLen * FxRng.Range(ref rngState, 0.68f, 1.18f);
                    Vector3 bEnd = bStart + bDir * bLen;
                    BuildOrthonormalBasis(bDir, out Vector3 branchRight, out _);

                    BuildJaggedPolyline(
                        bStart,
                        bEnd,
                        branchSegs,
                        branchRadius,
                        jaggedness,
                        arcHeight: 0f,
                        pinEnds: true,
                        pinBothEnds: false,
                        radiusEnvelopeCurve: null,
                        useCubicBezier: false,
                        bezierCtrlA: Vector3.zero,
                        bezierCtrlB: Vector3.zero,
                        waveSineAmp: 0f,
                        waveSineFreq: 0f,
                        waveSineSpeed: 0f,
                        elapsedSeconds: 0f,
                        ref rngState,
                        buffer.PointsScratch,
                        buffer.RadialJitterScratch);

                    WritePolylineGeometry(
                        buffer,
                        buffer.PointsScratch,
                        branchPointCount,
                        branchStartW,
                        branchEndW,
                        widthCurve: null,
                        tipAlphaFade: true,
                        colorGain: 0.78f,
                        branchRight,
                        ref vertCursor);
                }
            }

            if (uploadTopology) {
                targetMesh.vertices = buffer.Vertices;
                targetMesh.normals = buffer.Normals;
                targetMesh.uv = buffer.Uvs;
                targetMesh.colors = buffer.Colors;
                targetMesh.triangles = buffer.Indices;
            } else {
                targetMesh.SetVertices(buffer.Vertices);
                targetMesh.SetNormals(buffer.Normals);
                targetMesh.SetColors(buffer.Colors);
            }

            targetMesh.RecalculateBounds();
        }

        private static void BuildJaggedPolyline(
            Vector3 startPoint,
            Vector3 endPoint,
            int segments,
            float radius,
            float jaggedness,
            float arcHeight,
            bool pinEnds,
            bool pinBothEnds,
            AnimationCurve radiusEnvelopeCurve,
            bool useCubicBezier,
            Vector3 bezierCtrlA,
            Vector3 bezierCtrlB,
            float waveSineAmp,
            float waveSineFreq,
            float waveSineSpeed,
            float elapsedSeconds,
            ref uint rngState,
            Vector3[] outPoints,
            Vector2[] radialScratch) {
            int pointCount = segments + 1;
            Vector3 delta = endPoint - startPoint;
            float length = delta.magnitude;

            if (length < 1e-4f) {
                for (int i = 0; i < pointCount; i++) {
                    outPoints[i] = startPoint;
                }

                return;
            }

            Vector3 forward = delta / length;
            BuildOrthonormalBasis(forward, out Vector3 right, out Vector3 up);

            Vector3 bezierP1 = Vector3.zero;
            Vector3 bezierP2 = Vector3.zero;
            if (useCubicBezier) {
                bezierP1 = startPoint + right * bezierCtrlA.x + up * bezierCtrlA.y + forward * bezierCtrlA.z;
                bezierP2 = endPoint + right * bezierCtrlB.x + up * bezierCtrlB.y + forward * bezierCtrlB.z;
            }

            for (int i = 0; i < pointCount; i++) {
                radialScratch[i] = Vector2.zero;
            }

            if (radius > 1e-5f) {
                float jag = Mathf.Clamp01(jaggedness);
                int q1 = Mathf.Max(1, segments / 4);
                int q2 = Mathf.Max(q1, segments / 2);
                int q3 = Mathf.Max(q2, (segments * 3) / 4);

                Vector2 macro1 = RandomInsideDisk(ref rngState, radius * 0.85f);
                Vector2 macro2 = RandomInsideDisk(ref rngState, radius * 0.95f);
                Vector2 macro3 = RandomInsideDisk(ref rngState, radius * 0.85f);
                Vector2 endMacro = pinBothEnds ? Vector2.zero : RandomInsideDisk(ref rngState, radius);

                for (int i = 0; i < pointCount; i++) {
                    Vector2 coarse;
                    if (i <= q1) {
                        coarse = Vector2.Lerp(Vector2.zero, macro1, q1 > 0 ? i / (float)q1 : 1f);
                    } else if (i <= q2) {
                        int span = Mathf.Max(1, q2 - q1);
                        coarse = Vector2.Lerp(macro1, macro2, (i - q1) / (float)span);
                    } else if (i <= q3) {
                        int span = Mathf.Max(1, q3 - q2);
                        coarse = Vector2.Lerp(macro2, macro3, (i - q2) / (float)span);
                    } else {
                        int span = Mathf.Max(1, segments - q3);
                        coarse = Vector2.Lerp(macro3, endMacro, (i - q3) / (float)span);
                    }

                    Vector2 fine = RandomInsideDisk(ref rngState, radius * (0.35f + 0.55f * jag));
                    Vector2 combined = coarse * (1f - 0.35f * jag) + fine;
                    float mag = combined.magnitude;
                    if (mag > radius) {
                        combined *= radius / mag;
                    }

                    radialScratch[i] = combined;
                }
            }

            for (int i = 0; i < pointCount; i++) {
                float t = i / (float)segments;
                float env = radiusEnvelopeCurve != null
                    ? Mathf.Max(0f, radiusEnvelopeCurve.Evaluate(t))
                    : 1f;

                if (pinEnds) {
                    if (i == 0 || (pinBothEnds && i == segments)) {
                        env = 0f;
                    } else if (radiusEnvelopeCurve == null) {
                        env = pinBothEnds ? Mathf.Sin(t * Mathf.PI) : Mathf.Sin(Mathf.Min(1f, t * 2f) * Mathf.PI * 0.5f);
                    }
                }

                Vector3 basePos;
                if (useCubicBezier) {
                    float omt = 1f - t;
                    float omt2 = omt * omt;
                    float t2 = t * t;
                    basePos = (omt2 * omt) * startPoint +
                              (3f * omt2 * t) * bezierP1 +
                              (3f * omt * t2) * bezierP2 +
                              (t2 * t) * endPoint;
                } else {
                    basePos = Vector3.Lerp(startPoint, endPoint, t);
                }

                if (Mathf.Abs(arcHeight) > 1e-5f) {
                    basePos += up * (4f * arcHeight * t * (1f - t));
                }

                if (waveSineAmp > 1e-5f) {
                    float phase = t * (waveSineFreq * Mathf.PI * 2f) - elapsedSeconds * (waveSineSpeed * Mathf.PI * 2f);
                    float waveEnv = pinEnds ? Mathf.Sin(t * Mathf.PI) : 1f;
                    float waveX = Mathf.Sin(phase) * waveSineAmp * waveEnv;
                    float waveY = Mathf.Sin(phase * 1.5f + 1.1f) * (waveSineAmp * 0.35f) * waveEnv;
                    basePos += right * waveX + up * waveY;
                }

                Vector2 off = radialScratch[i] * env;
                outPoints[i] = basePos + right * off.x + up * off.y;
            }
        }

        private static void WritePolylineGeometry(
            FxBeamBuffer buffer,
            Vector3[] points,
            int pointCount,
            float startWidth,
            float endWidth,
            AnimationCurve widthCurve,
            bool tipAlphaFade,
            float colorGain,
            Vector3 preferredNormalRef,
            ref int vertCursor) {
            Vector3[] tangents = buffer.TangentsScratch;
            Vector3[] normals = buffer.FrameNormalsScratch;
            Vector3[] binormals = buffer.FrameBinormalsScratch;

            for (int i = 0; i < pointCount; i++) {
                Vector3 tan;
                if (i == 0) {
                    tan = points[1] - points[0];
                } else if (i == pointCount - 1) {
                    tan = points[i] - points[i - 1];
                } else {
                    Vector3 dPrev = points[i] - points[i - 1];
                    Vector3 dNext = points[i + 1] - points[i];
                    Vector3 nPrev = dPrev.sqrMagnitude > 1e-8f ? dPrev.normalized : Vector3.forward;
                    Vector3 nNext = dNext.sqrMagnitude > 1e-8f ? dNext.normalized : nPrev;
                    tan = nPrev + nNext;
                    if (tan.sqrMagnitude < 1e-6f) {
                        tan = nPrev;
                    }
                }

                tangents[i] = tan.sqrMagnitude > 1e-8f ? tan.normalized : Vector3.forward;
            }

            Vector3 initNormal = preferredNormalRef - tangents[0] * Vector3.Dot(preferredNormalRef, tangents[0]);
            Vector3 initBinormal;
            if (initNormal.sqrMagnitude > 1e-6f) {
                initNormal.Normalize();
                initBinormal = Vector3.Cross(tangents[0], initNormal).normalized;
            } else {
                BuildOrthonormalBasis(tangents[0], out initNormal, out initBinormal);
            }

            normals[0] = initNormal;
            binormals[0] = initBinormal;

            for (int i = 1; i < pointCount; i++) {
                Vector3 prevN = normals[i - 1];
                Vector3 tCur = tangents[i];
                Vector3 projected = prevN - tCur * Vector3.Dot(prevN, tCur);
                if (projected.sqrMagnitude < 1e-6f) {
                    projected = Vector3.Cross(binormals[i - 1], tCur);
                    if (projected.sqrMagnitude < 1e-6f) {
                        BuildOrthonormalBasis(tCur, out projected, out _);
                    }
                }

                normals[i] = projected.normalized;
                binormals[i] = Vector3.Cross(tCur, normals[i]).normalized;
            }

            int segs = pointCount - 1;
            if (buffer.GeometryMode == BeamGeometryMode.CrossedRibbon) {
                for (int i = 0; i < pointCount; i++) {
                    float t = i / (float)segs;
                    float wMul = widthCurve != null ? Mathf.Max(0f, widthCurve.Evaluate(t)) : 1f;
                    float halfW = 0.5f * Mathf.Lerp(startWidth, endWidth, t) * wMul;
                    float alphaFade = tipAlphaFade ? (1f - t * 0.85f) : 1f;
                    var vertColor = new Color(colorGain, colorGain, colorGain, alphaFade);

                    Vector3 p = points[i];
                    Vector3 n = normals[i];
                    Vector3 b = binormals[i];

                    int baseV = vertCursor + i * 4;
                    buffer.Vertices[baseV + 0] = p - n * halfW;
                    buffer.Vertices[baseV + 1] = p + n * halfW;
                    buffer.Vertices[baseV + 2] = p - b * halfW;
                    buffer.Vertices[baseV + 3] = p + b * halfW;

                    buffer.Normals[baseV + 0] = b;
                    buffer.Normals[baseV + 1] = b;
                    buffer.Normals[baseV + 2] = n;
                    buffer.Normals[baseV + 3] = n;

                    buffer.Colors[baseV + 0] = vertColor;
                    buffer.Colors[baseV + 1] = vertColor;
                    buffer.Colors[baseV + 2] = vertColor;
                    buffer.Colors[baseV + 3] = vertColor;
                }

                vertCursor += pointCount * 4;
                return;
            }

            int radialSegs = buffer.RadialSegments;
            int ringStride = radialSegs + 1;
            for (int i = 0; i < pointCount; i++) {
                float t = i / (float)segs;
                float wMul = widthCurve != null ? Mathf.Max(0f, widthCurve.Evaluate(t)) : 1f;
                float halfW = 0.5f * Mathf.Lerp(startWidth, endWidth, t) * wMul;
                float alphaFade = tipAlphaFade ? (1f - t * 0.85f) : 1f;
                var vertColor = new Color(colorGain, colorGain, colorGain, alphaFade);

                Vector3 p = points[i];
                Vector3 n = normals[i];
                Vector3 b = binormals[i];
                int rowBase = vertCursor + i * ringStride;

                for (int j = 0; j <= radialSegs; j++) {
                    float theta = (j / (float)radialSegs) * (Mathf.PI * 2f);
                    float cos = Mathf.Cos(theta);
                    float sin = Mathf.Sin(theta);
                    Vector3 radialDir = n * cos + b * sin;

                    int vIdx = rowBase + j;
                    buffer.Vertices[vIdx] = p + radialDir * halfW;
                    buffer.Normals[vIdx] = radialDir;
                    buffer.Colors[vIdx] = vertColor;
                }
            }

            vertCursor += pointCount * ringStride;
        }

        private static Vector2 RandomInsideDisk(ref uint rngState, float maxRadius) {
            float angle = FxRng.NextFloat(ref rngState) * (Mathf.PI * 2f);
            float r = Mathf.Sqrt(FxRng.NextFloat(ref rngState)) * maxRadius;
            return new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r);
        }

        private static void BuildOrthonormalBasis(Vector3 forward, out Vector3 right, out Vector3 up) {
            Vector3 f = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(f, Vector3.up)) > 0.985f ? Vector3.forward : Vector3.up;
            right = Vector3.Cross(upRef, f).normalized;
            up = Vector3.Cross(f, right).normalized;
        }
    }
}
