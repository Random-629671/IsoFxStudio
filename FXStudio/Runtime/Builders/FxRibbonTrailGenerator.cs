using System;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public struct FxRibbonNode {
        public Vector3 WorldPosition;
        public float BirthTime;
        public float CumulativeDistance;
    }

    public sealed class FxRibbonTrailBuffer {
        private const int MaxSubdivideSteps = 4;
        private const float TeleportResetDistance = 24f;

        public readonly RibbonGeometryMode GeometryMode;
        public readonly int MaxNodes;

        public readonly FxRibbonNode[] Nodes;
        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Vector2[] Uvs;
        public readonly Vector2[] Uv1s;
        public readonly Color32[] Colors;
        public readonly int[] Indices;

        public readonly FxRibbonNode[] OrderedScratch;
        public readonly Vector3[] TangentsScratch;
        public readonly Vector3[] FrameNormalsScratch;
        public readonly Vector3[] FrameBinormalsScratch;

        private int _ringHead;
        private int _nodeCount;
        private bool _hasLiveTip;
        private Vector3 _liveTipWorldPos;
        private float _liveTipBirthTime;
        private float _liveTipCumDist;
        private Vector3 _lastCommittedPos;
        private float _lastCommittedTime;
        private float _totalDistance;

        public int ActivePointCount => _nodeCount + (_hasLiveTip && _nodeCount > 0 ? 1 : 0);
        public bool HasActivePoints => _nodeCount > 0 || _hasLiveTip;

        public FxRibbonTrailBuffer(int maxNodes, RibbonGeometryMode geometryMode) {
            MaxNodes = Mathf.Clamp(maxNodes, 8, 128);
            GeometryMode = geometryMode;

            int vertsPerNode = geometryMode == RibbonGeometryMode.CrossedRibbon ? 4 : 2;
            int indicesPerSeg = geometryMode == RibbonGeometryMode.CrossedRibbon ? 12 : 6;

            Nodes = new FxRibbonNode[MaxNodes];
            Vertices = new Vector3[MaxNodes * vertsPerNode];
            Normals = new Vector3[MaxNodes * vertsPerNode];
            Uvs = new Vector2[MaxNodes * vertsPerNode];
            Uv1s = new Vector2[MaxNodes * vertsPerNode];
            Colors = new Color32[MaxNodes * vertsPerNode];
            Indices = new int[(MaxNodes - 1) * indicesPerSeg];

            OrderedScratch = new FxRibbonNode[MaxNodes];
            TangentsScratch = new Vector3[MaxNodes];
            FrameNormalsScratch = new Vector3[MaxNodes];
            FrameBinormalsScratch = new Vector3[MaxNodes];

            BuildStaticTopology(vertsPerNode);
        }

        public void Clear() {
            _ringHead = 0;
            _nodeCount = 0;
            _hasLiveTip = false;
            _liveTipWorldPos = Vector3.zero;
            _liveTipBirthTime = 0f;
            _liveTipCumDist = 0f;
            _lastCommittedPos = Vector3.zero;
            _lastCommittedTime = 0f;
            _totalDistance = 0f;
        }

        public void RecordSample(
            Vector3 worldPos,
            float monotonicTime,
            float trailTime,
            float minVertexDistance,
            bool allowEmit) {
            float safeTrailTime = Mathf.Max(0.02f, trailTime);
            ExpireOldTailNodes(monotonicTime, safeTrailTime, keepMinimumAnchor: allowEmit);

            if (!allowEmit) {
                if (_hasLiveTip) {
                    float tipDist = Vector3.Distance(_lastCommittedPos, _liveTipWorldPos);
                    if (_nodeCount == 0 || tipDist > 1e-4f) {
                        PushNode(_liveTipWorldPos, _liveTipBirthTime, _totalDistance + tipDist);
                        _lastCommittedPos = _liveTipWorldPos;
                        _lastCommittedTime = _liveTipBirthTime;
                        _totalDistance += tipDist;
                    }

                    _hasLiveTip = false;
                }

                ExpireOldTailNodes(monotonicTime, safeTrailTime, keepMinimumAnchor: false);
                return;
            }

            if (_nodeCount == 0) {
                PushNode(worldPos, monotonicTime, 0f);
                _lastCommittedPos = worldPos;
                _lastCommittedTime = monotonicTime;
                _totalDistance = 0f;
                _liveTipWorldPos = worldPos;
                _liveTipBirthTime = monotonicTime;
                _liveTipCumDist = 0f;
                _hasLiveTip = true;
                return;
            }

            float dist = Vector3.Distance(_lastCommittedPos, worldPos);
            if (dist >= TeleportResetDistance) {
                Clear();
                PushNode(worldPos, monotonicTime, 0f);
                _lastCommittedPos = worldPos;
                _lastCommittedTime = monotonicTime;
                _liveTipWorldPos = worldPos;
                _liveTipBirthTime = monotonicTime;
                _hasLiveTip = true;
                return;
            }

            float safeMinDist = Mathf.Max(0.015f, minVertexDistance);
            if (dist >= safeMinDist) {
                int subSteps = Mathf.Clamp(Mathf.FloorToInt(dist / (safeMinDist * 2.5f)) + 1, 1, MaxSubdivideSteps);
                if (subSteps > 1) {
                    float prevTime = _lastCommittedTime;
                    Vector3 prevPos = _lastCommittedPos;
                    float segDist = dist / subSteps;
                    for (int s = 1; s <= subSteps; s++) {
                        float u = s / (float)subSteps;
                        Vector3 p = Vector3.Lerp(prevPos, worldPos, u);
                        float t = Mathf.Lerp(prevTime, monotonicTime, u);
                        _totalDistance += segDist;
                        PushNode(p, t, _totalDistance);
                    }
                } else {
                    _totalDistance += dist;
                    PushNode(worldPos, monotonicTime, _totalDistance);
                }

                _lastCommittedPos = worldPos;
                _lastCommittedTime = monotonicTime;
            }

            _liveTipWorldPos = worldPos;
            _liveTipBirthTime = monotonicTime;
            _liveTipCumDist = _totalDistance + Vector3.Distance(_lastCommittedPos, worldPos);
            _hasLiveTip = true;
        }

        public int GatherOrderedNodes(out Vector3 headPos, out Vector3 tailPos, out float totalLength) {
            headPos = Vector3.zero;
            tailPos = Vector3.zero;
            totalLength = 0f;

            if (_nodeCount == 0) {
                return 0;
            }

            int startIdx = (_ringHead - _nodeCount + MaxNodes) % MaxNodes;
            int writeCount = 0;

            bool appendLiveTip = _hasLiveTip &&
                                 _nodeCount < MaxNodes &&
                                 Vector3.Distance(_lastCommittedPos, _liveTipWorldPos) > 1e-4f;

            int maxCommitted = appendLiveTip ? Mathf.Min(_nodeCount, MaxNodes - 1) : _nodeCount;
            for (int i = 0; i < maxCommitted; i++) {
                int src = (startIdx + i) % MaxNodes;
                OrderedScratch[writeCount++] = Nodes[src];
            }

            if (appendLiveTip && writeCount < MaxNodes) {
                OrderedScratch[writeCount++] = new FxRibbonNode {
                    WorldPosition = _liveTipWorldPos,
                    BirthTime = _liveTipBirthTime,
                    CumulativeDistance = _liveTipCumDist
                };
            }

            if (writeCount > 0) {
                tailPos = OrderedScratch[0].WorldPosition;
                headPos = OrderedScratch[writeCount - 1].WorldPosition;
                totalLength = Mathf.Max(0f, OrderedScratch[writeCount - 1].CumulativeDistance - OrderedScratch[0].CumulativeDistance);
            }

            return writeCount;
        }

        private void PushNode(Vector3 worldPos, float birthTime, float cumulativeDist) {
            Nodes[_ringHead] = new FxRibbonNode {
                WorldPosition = worldPos,
                BirthTime = birthTime,
                CumulativeDistance = cumulativeDist
            };

            _ringHead = (_ringHead + 1) % MaxNodes;
            if (_nodeCount < MaxNodes) {
                _nodeCount++;
            }
        }

        private void ExpireOldTailNodes(float monotonicTime, float trailTime, bool keepMinimumAnchor) {
            int minKeep = keepMinimumAnchor ? 1 : 0;
            while (_nodeCount > minKeep) {
                int tailIdx = (_ringHead - _nodeCount + MaxNodes) % MaxNodes;
                if (monotonicTime - Nodes[tailIdx].BirthTime > trailTime) {
                    _nodeCount--;
                } else {
                    break;
                }
            }
        }

        private void BuildStaticTopology(int vertsPerNode) {
            int idxCursor = 0;
            for (int i = 0; i < MaxNodes - 1; i++) {
                int baseV = i * vertsPerNode;
                int nextV = baseV + vertsPerNode;

                Indices[idxCursor++] = baseV + 0;
                Indices[idxCursor++] = baseV + 1;
                Indices[idxCursor++] = nextV + 1;
                Indices[idxCursor++] = baseV + 0;
                Indices[idxCursor++] = nextV + 1;
                Indices[idxCursor++] = nextV + 0;

                if (vertsPerNode == 4) {
                    Indices[idxCursor++] = baseV + 2;
                    Indices[idxCursor++] = baseV + 3;
                    Indices[idxCursor++] = nextV + 3;
                    Indices[idxCursor++] = baseV + 2;
                    Indices[idxCursor++] = nextV + 3;
                    Indices[idxCursor++] = nextV + 2;
                }
            }
        }
    }

    public static class FxRibbonTrailGenerator {
        private static readonly Vector3 DefaultIsoCameraNormal = new Vector3(-0.47f, 0.74f, -0.47f).normalized;
        private static Camera s_cachedMainCamera;

        private static Camera ResolveMainCamera() {
            if (s_cachedMainCamera == null || !s_cachedMainCamera.isActiveAndEnabled) {
                s_cachedMainCamera = Camera.main;
            }

            return s_cachedMainCamera;
        }

        public static Mesh CreateInitializedMesh(string name, FxRibbonTrailBuffer buffer) {
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.SetVertices(buffer.Vertices);
            mesh.SetNormals(buffer.Normals);
            mesh.SetUVs(0, buffer.Uvs);
            mesh.SetUVs(1, buffer.Uv1s);
            mesh.SetColors(buffer.Colors);
            mesh.SetTriangles(buffer.Indices, 0, calculateBounds: false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 0.1f);
            return mesh;
        }

        public static bool RebuildMesh(
            Mesh targetMesh,
            FxRibbonTrailBuffer buffer,
            Transform ribbonTransform,
            RibbonTrailSpec spec,
            float monotonicTime,
            float worldScale,
            float variantScale,
            float fadeMultiplier,
            bool isPreviewMode) {
            if (targetMesh == null || buffer == null || ribbonTransform == null) {
                return false;
            }

            int pointCount = buffer.GatherOrderedNodes(out _, out _, out float survivingLength);
            if (pointCount < 2) {
                return false;
            }

            FxRibbonNode[] pts = buffer.OrderedScratch;
            Vector3[] tangents = buffer.TangentsScratch;
            Vector3[] normals = buffer.FrameNormalsScratch;
            Vector3[] binormals = buffer.FrameBinormalsScratch;

            for (int i = 0; i < pointCount; i++) {
                Vector3 tan;
                if (i == 0) {
                    tan = pts[1].WorldPosition - pts[0].WorldPosition;
                } else if (i == pointCount - 1) {
                    tan = pts[i].WorldPosition - pts[i - 1].WorldPosition;
                } else {
                    Vector3 dPrev = pts[i].WorldPosition - pts[i - 1].WorldPosition;
                    Vector3 dNext = pts[i + 1].WorldPosition - pts[i].WorldPosition;
                    Vector3 nPrev = dPrev.sqrMagnitude > 1e-8f ? dPrev.normalized : Vector3.forward;
                    Vector3 nNext = dNext.sqrMagnitude > 1e-8f ? dNext.normalized : nPrev;
                    tan = nPrev + nNext;
                    if (tan.sqrMagnitude < 1e-6f) {
                        tan = nPrev;
                    }
                }

                tangents[i] = tan.sqrMagnitude > 1e-8f ? tan.normalized : Vector3.forward;
            }

            BuildOrthonormalBasis(tangents[0], out Vector3 initN, out Vector3 initB);
            normals[0] = initN;
            binormals[0] = initB;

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

            float safeTrailTime = Mathf.Max(0.02f, spec.TrailTime);
            float widthScale = worldScale * Mathf.Lerp(1f, variantScale, 0.72f);
            float headW = Mathf.Max(0.005f, spec.HeadWidth * widthScale);
            float tailW = Mathf.Max(0f, spec.TailWidth * widthScale);
            float spiralAmp = spec.SpiralAmplitude * worldScale * Mathf.Lerp(1f, variantScale, 0.45f);
            float spiralFreq = spec.SpiralFrequency;
            float spiralSpeed = spec.SpiralSpeed * Mathf.Lerp(1f, variantScale, 0.35f);
            float turbAmp = spec.TurbulenceAmplitude * worldScale * Mathf.Lerp(1f, variantScale, 0.40f);
            float turbFreq = spec.TurbulenceFrequency;
            float turbSpeed = spec.TurbulenceSpeed;

            Matrix4x4 worldToLocal = ribbonTransform.worldToLocalMatrix;
            int vertsPerNode = buffer.GeometryMode == RibbonGeometryMode.CrossedRibbon ? 4 : 2;
            float invLength = survivingLength > 1e-4f ? 1f / survivingLength : 1f;
            float baseCumDist = pts[0].CumulativeDistance;

            Vector3 viewVector = DefaultIsoCameraNormal;
            if (!isPreviewMode && Application.isPlaying) {
                Camera mainCam = ResolveMainCamera();
                if (mainCam != null) {
                    viewVector = -mainCam.transform.forward;
                }
            }

            Vector3 lastLocalCenter = Vector3.zero;
            for (int i = 0; i < pointCount; i++) {
                FxRibbonNode node = pts[i];
                float tailToHead = survivingLength > 1e-4f
                    ? Mathf.Clamp01((node.CumulativeDistance - baseCumDist) * invLength)
                    : (i / (float)(pointCount - 1));
                float headToTail = 1f - tailToHead;
                float age01 = Mathf.Clamp01((monotonicTime - node.BirthTime) / safeTrailTime);

                float wCurve = spec.WidthCurve != null ? Mathf.Max(0f, spec.WidthCurve.Evaluate(headToTail)) : 1f;
                float halfW = 0.5f * Mathf.Lerp(tailW, headW, tailToHead) * wCurve;

                float aCurve = spec.AlphaCurve != null ? Mathf.Clamp01(spec.AlphaCurve.Evaluate(headToTail)) : 1f;
                float finalNodeAlpha = Mathf.Clamp01(aCurve * (1f - age01 * 0.65f) * fadeMultiplier);
                byte alphaByte = (byte)Mathf.Clamp(Mathf.RoundToInt(finalNodeAlpha * 255f), 0, 255);
                var vertColor = new Color32(255, 255, 255, alphaByte);

                Vector3 worldPos = node.WorldPosition;
                Vector3 n = normals[i];
                Vector3 b = binormals[i];

                if (spiralAmp > 1e-4f) {
                    float wakeEnvelope = Mathf.SmoothStep(0f, 0.22f, headToTail) * (1f - headToTail * 0.22f);
                    float phase = node.CumulativeDistance * (spiralFreq * Mathf.PI * 2f) -
                                  monotonicTime * (spiralSpeed * Mathf.PI * 2f) +
                                  spec.SpiralPhaseOffset;
                    worldPos += (n * Mathf.Cos(phase) + b * Mathf.Sin(phase)) * (spiralAmp * wakeEnvelope);
                }

                if (turbAmp > 1e-4f) {
                    float wakeEnv = Mathf.Clamp01(headToTail * 2.5f);
                    float p1 = node.CumulativeDistance * turbFreq * 2.3f - monotonicTime * turbSpeed * 3.1f + spec.SpiralPhaseOffset;
                    float p2 = node.CumulativeDistance * turbFreq * 3.7f + monotonicTime * turbSpeed * 2.4f;
                    worldPos += (n * Mathf.Sin(p1) + b * Mathf.Cos(p2)) * (turbAmp * wakeEnv);
                }

                Vector3 localPos = worldToLocal.MultiplyPoint3x4(worldPos);
                lastLocalCenter = localPos;
                float uWorld = node.CumulativeDistance * spec.UvWorldTiling;
                var uv1 = new Vector2(tailToHead, age01);

                int baseV = i * vertsPerNode;
                if (buffer.GeometryMode == RibbonGeometryMode.CrossedRibbon) {
                    Vector3 sideA = worldToLocal.MultiplyVector((n + b) * (0.70710678f * halfW));
                    Vector3 sideB = worldToLocal.MultiplyVector((n - b) * (0.70710678f * halfW));
                    Vector3 normA = worldToLocal.MultiplyVector((n - b) * 0.70710678f).normalized;
                    Vector3 normB = worldToLocal.MultiplyVector((n + b) * 0.70710678f).normalized;

                    buffer.Vertices[baseV + 0] = localPos - sideA;
                    buffer.Vertices[baseV + 1] = localPos + sideA;
                    buffer.Vertices[baseV + 2] = localPos - sideB;
                    buffer.Vertices[baseV + 3] = localPos + sideB;

                    buffer.Normals[baseV + 0] = normA;
                    buffer.Normals[baseV + 1] = normA;
                    buffer.Normals[baseV + 2] = normB;
                    buffer.Normals[baseV + 3] = normB;

                    buffer.Uvs[baseV + 0] = new Vector2(uWorld, 0f);
                    buffer.Uvs[baseV + 1] = new Vector2(uWorld, 1f);
                    buffer.Uvs[baseV + 2] = new Vector2(uWorld, 0f);
                    buffer.Uvs[baseV + 3] = new Vector2(uWorld, 1f);

                    buffer.Uv1s[baseV + 0] = uv1;
                    buffer.Uv1s[baseV + 1] = uv1;
                    buffer.Uv1s[baseV + 2] = uv1;
                    buffer.Uv1s[baseV + 3] = uv1;

                    buffer.Colors[baseV + 0] = vertColor;
                    buffer.Colors[baseV + 1] = vertColor;
                    buffer.Colors[baseV + 2] = vertColor;
                    buffer.Colors[baseV + 3] = vertColor;
                } else {
                    Vector3 worldSide;
                    if (buffer.GeometryMode == RibbonGeometryMode.HorizontalFlat) {
                        worldSide = Vector3.Cross(tangents[i], Vector3.up);
                        if (worldSide.sqrMagnitude < 1e-6f) {
                            worldSide = n;
                        } else {
                            worldSide.Normalize();
                        }
                    } else {
                        worldSide = Vector3.Cross(tangents[i], viewVector);
                        if (worldSide.sqrMagnitude < 1e-6f) {
                            worldSide = n;
                        } else {
                            worldSide.Normalize();
                        }
                    }

                    Vector3 worldNorm = Vector3.Cross(worldSide, tangents[i]).normalized;
                    Vector3 localSide = worldToLocal.MultiplyVector(worldSide * halfW);
                    Vector3 localNorm = worldToLocal.MultiplyVector(worldNorm).normalized;

                    buffer.Vertices[baseV + 0] = localPos - localSide;
                    buffer.Vertices[baseV + 1] = localPos + localSide;
                    buffer.Normals[baseV + 0] = localNorm;
                    buffer.Normals[baseV + 1] = localNorm;
                    buffer.Uvs[baseV + 0] = new Vector2(uWorld, 0f);
                    buffer.Uvs[baseV + 1] = new Vector2(uWorld, 1f);
                    buffer.Uv1s[baseV + 0] = uv1;
                    buffer.Uv1s[baseV + 1] = uv1;
                    buffer.Colors[baseV + 0] = vertColor;
                    buffer.Colors[baseV + 1] = vertColor;
                }
            }

            var zeroColor = new Color32(0, 0, 0, 0);
            int totalVerts = buffer.Vertices.Length;
            for (int v = pointCount * vertsPerNode; v < totalVerts; v++) {
                buffer.Vertices[v] = lastLocalCenter;
                buffer.Colors[v] = zeroColor;
            }

            targetMesh.SetVertices(buffer.Vertices);
            targetMesh.SetNormals(buffer.Normals);
            targetMesh.SetUVs(0, buffer.Uvs);
            targetMesh.SetUVs(1, buffer.Uv1s);
            targetMesh.SetColors(buffer.Colors);
            targetMesh.RecalculateBounds();
            return true;
        }

        private static void BuildOrthonormalBasis(Vector3 forward, out Vector3 right, out Vector3 up) {
            Vector3 f = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(f, Vector3.up)) > 0.985f ? Vector3.forward : Vector3.up;
            right = Vector3.Cross(upRef, f).normalized;
            up = Vector3.Cross(f, right).normalized;
        }
    }
}
