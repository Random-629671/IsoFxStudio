using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed class FxArrayRibbonBatchBuffer {
        private static readonly Vector3 DefaultIsoCameraNormal = new Vector3(-0.47f, 0.74f, -0.47f).normalized;
        private static readonly Color32 ZeroColor = new Color32(0, 0, 0, 0);
        private static Camera s_cachedMainCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnDomainReload() {
            s_cachedMainCamera = null;
        }

        private static Camera ResolveMainCamera() {
            if (s_cachedMainCamera == null || !s_cachedMainCamera.isActiveAndEnabled) {
                s_cachedMainCamera = Camera.main;
            }

            return s_cachedMainCamera;
        }

        private bool _wasActiveLastRebuild;

        public readonly int ItemCount;
        public readonly int SamplesPerItem;
        public readonly RibbonGeometryMode GeometryMode;

        public readonly Vector3[] Vertices;
        public readonly Vector3[] Normals;
        public readonly Vector2[] Uvs;
        public readonly Vector2[] Uv1s;
        public readonly Color32[] Colors;
        public readonly int[] Indices;

        private readonly Vector3[] _samplePositionsScratch;
        private readonly Vector3[] _tangentsScratch;
        private readonly Vector3[] _normalsScratch;
        private readonly Vector3[] _binormalsScratch;

        private Vector3[] _cachedScatterPositions;
        private uint _cachedScatterSeed;
        private uint _cachedScatterTrackSalt;
        private Vector3 _cachedScatterCenter;
        private float _cachedScatterMinRadius;
        private float _cachedScatterMaxRadius;
        private float _cachedScatterMinSpacing;

        public FxArrayRibbonBatchBuffer(int itemCount)
            : this(itemCount, RibbonGeometryMode.IsometricViewAligned, 0) {
        }

        public FxArrayRibbonBatchBuffer(int itemCount, RibbonGeometryMode geometryMode, int explicitSamplesPerItem = 0) {
            ItemCount = Mathf.Clamp(itemCount, 1, TrackArraySpec.MaxInstanceCount);
            GeometryMode = geometryMode;
            SamplesPerItem = explicitSamplesPerItem > 0
                ? Mathf.Clamp(explicitSamplesPerItem, 4, 32)
                : ResolveSamplesPerItem(ItemCount);

            int vertsPerSample = geometryMode == RibbonGeometryMode.CrossedRibbon ? 4 : 2;
            int indicesPerSeg = geometryMode == RibbonGeometryMode.CrossedRibbon ? 12 : 6;
            int totalVerts = ItemCount * SamplesPerItem * vertsPerSample;
            int totalIndices = ItemCount * (SamplesPerItem - 1) * indicesPerSeg;

            Vertices = new Vector3[totalVerts];
            Normals = new Vector3[totalVerts];
            Uvs = new Vector2[totalVerts];
            Uv1s = new Vector2[totalVerts];
            Colors = new Color32[totalVerts];
            Indices = new int[totalIndices];

            _samplePositionsScratch = new Vector3[SamplesPerItem];
            _tangentsScratch = new Vector3[SamplesPerItem];
            _normalsScratch = new Vector3[SamplesPerItem];
            _binormalsScratch = new Vector3[SamplesPerItem];

            BuildStaticTopology();
        }

        public static int ResolveSamplesPerItem(int itemCount) {
            if (itemCount <= 12) {
                return 12;
            }

            if (itemCount <= 36) {
                return 8;
            }

            if (itemCount <= 80) {
                return 6;
            }

            return 4;
        }

        public static Mesh CreateInitializedMesh(string meshName, FxArrayRibbonBatchBuffer buffer) {
            var mesh = new Mesh { name = meshName };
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

        public void Clear() {
            for (int i = 0; i < Vertices.Length; i++) {
                Vertices[i] = Vector3.zero;
                Colors[i] = ZeroColor;
            }

            _wasActiveLastRebuild = false;
        }

        public bool RebuildBatchMesh(
            Mesh targetMesh,
            Transform ribbonTransform,
            in TrackArraySpec spec,
            in FxPalette palette,
            float elapsedSeconds,
            float defaultDuration,
            float blueprintScale,
            float sizeVariantMul,
            float spinVariantMul,
            uint baseSeed,
            uint trackSalt,
            Vector3 socketOffset,
            float floorLocalY,
            in Bounds localMeshBounds,
            float stopFadeAlphaMultiplier,
            bool isPreviewMode,
            Vector3[] precomputedScatterPositions = null) {
            if (targetMesh == null || ribbonTransform == null) {
                return false;
            }

            float itemDur = Mathf.Max(0.01f, spec.ItemDuration > 0f ? spec.ItemDuration : (spec.Duration > 0f ? spec.Duration : defaultDuration));
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalItemDur = itemDur + aftermathDur;
            float trailDur = Mathf.Max(0.02f, itemDur * Mathf.Clamp(spec.ItemRibbonTrailFraction, 0.02f, 1.0f));

            bool isBilateralLine = spec.LayoutKind == ArrayLayoutKind.Line && spec.BilateralPairs;
            int pairCount = isBilateralLine ? Mathf.Max(1, (ItemCount + 1) / 2) : ItemCount;
            int staggerCount = isBilateralLine ? pairCount : ItemCount;

            Vector3[] scatterPositions = ResolveScatterPositions(in spec, baseSeed, trackSalt, precomputedScatterPositions);

            Vector3 viewVectorWorld = DefaultIsoCameraNormal;
            if (!isPreviewMode && Application.isPlaying) {
                Camera mainCam = ResolveMainCamera();
                if (mainCam != null) {
                    viewVectorWorld = -mainCam.transform.forward;
                }
            }

            Vector3 viewDirLocal = ribbonTransform.InverseTransformDirection(viewVectorWorld);
            if (viewDirLocal.sqrMagnitude < 1e-6f) {
                viewDirLocal = DefaultIsoCameraNormal;
            } else {
                viewDirLocal.Normalize();
            }

            float widthScale = blueprintScale * sizeVariantMul;
            float headHalfW = 0.5f * Mathf.Max(0.005f, spec.ItemRibbonHeadWidth) * widthScale;
            float tailHalfW = 0.5f * Mathf.Max(0f, spec.ItemRibbonTailWidth) * widthScale;

            bool anyActive = false;
            int vertsPerSample = GeometryMode == RibbonGeometryMode.CrossedRibbon ? 4 : 2;
            int strideVerts = SamplesPerItem * vertsPerSample;

            for (int i = 0; i < ItemCount; i++) {
                int baseItemVert = i * strideVerts;
                int layoutIdx = isBilateralLine ? (i / 2) : i;
                int staggerIdx = spec.ReverseStagger ? (staggerCount - 1 - layoutIdx) : layoutIdx;
                float itemStart = FxCompiledInstance.ComputeArrayItemStartTime(in spec, staggerIdx, staggerCount);
                float localTime = elapsedSeconds - itemStart;

                float tHead;
                float tTail;
                bool active;
                if (spec.Looping) {
                    if (localTime < 0f) {
                        active = false;
                        tHead = 0f;
                        tTail = 0f;
                    } else {
                        float cycleLocal = Mathf.Repeat(localTime, itemDur);
                        tHead = cycleLocal;
                        tTail = Mathf.Max(0f, cycleLocal - trailDur);
                        active = (tHead - tTail) > 1e-4f && stopFadeAlphaMultiplier > 1e-4f;
                    }
                } else {
                    tHead = Mathf.Min(localTime, totalItemDur);
                    tTail = Mathf.Max(0f, localTime - trailDur);
                    active = localTime >= 0f && localTime <= (totalItemDur + trailDur) && (tHead - tTail) > 1e-4f && stopFadeAlphaMultiplier > 1e-4f;
                }

                if (!active) {
                    CollapseItemVertices(baseItemVert, strideVerts);
                    continue;
                }

                float itemNormU = ItemCount > 1 ? i / (float)(ItemCount - 1) : 0f;
                for (int s = 0; s < SamplesPerItem; s++) {
                    float u = s / (float)(SamplesPerItem - 1);
                    float sampleLocalT = Mathf.Lerp(tTail, tHead, u);
                    float sampleElapsed = itemStart + sampleLocalT;

                    FxCompiledInstance.EvaluateArrayElementTiming(
                        in spec,
                        sampleLocalT,
                        itemDur,
                        aftermathDur,
                        blueprintScale,
                        out float sNorm,
                        out float sScaleVal,
                        out _,
                        out float sSinkY);

                    FxCompiledInstance.EvaluateArrayElementTransform(
                        in spec,
                        i,
                        ItemCount,
                        layoutIdx,
                        pairCount,
                        itemNormU,
                        isBilateralLine,
                        sNorm,
                        sampleLocalT,
                        sampleElapsed,
                        sScaleVal,
                        sSinkY,
                        blueprintScale,
                        sizeVariantMul,
                        spinVariantMul,
                        baseSeed,
                        trackSalt,
                        socketOffset,
                        floorLocalY,
                        in localMeshBounds,
                        out Vector3 samplePos,
                        out _,
                        out _,
                        scatterPositions);

                    _samplePositionsScratch[s] = samplePos;
                }

                float totalArcLen = 0f;
                for (int s = 0; s < SamplesPerItem; s++) {
                    Vector3 tan;
                    if (s == 0) {
                        tan = _samplePositionsScratch[1] - _samplePositionsScratch[0];
                    } else if (s == SamplesPerItem - 1) {
                        tan = _samplePositionsScratch[s] - _samplePositionsScratch[s - 1];
                    } else {
                        Vector3 d0 = _samplePositionsScratch[s] - _samplePositionsScratch[s - 1];
                        Vector3 d1 = _samplePositionsScratch[s + 1] - _samplePositionsScratch[s];
                        Vector3 n0 = d0.sqrMagnitude > 1e-8f ? d0.normalized : Vector3.forward;
                        Vector3 n1 = d1.sqrMagnitude > 1e-8f ? d1.normalized : n0;
                        tan = n0 + n1;
                        if (tan.sqrMagnitude < 1e-6f) {
                            tan = n0;
                        }
                    }

                    if (s > 0) {
                        totalArcLen += Vector3.Distance(_samplePositionsScratch[s - 1], _samplePositionsScratch[s]);
                    }

                    _tangentsScratch[s] = tan.sqrMagnitude > 1e-8f ? tan.normalized : Vector3.forward;
                }

                if (totalArcLen <= 1e-4f) {
                    CollapseItemVertices(baseItemVert, strideVerts);
                    continue;
                }

                Color tint = FxCompiledInstance.EvaluateArrayPerItemColor(in spec, in palette, itemNormU, out bool usesPerItemColor);
                if (!usesPerItemColor) {
                    tint = Color.white;
                }

                float headLifeDecay = 1f;
                if (!spec.Looping && localTime > totalItemDur) {
                    headLifeDecay = Mathf.Clamp01(1f - (localTime - totalItemDur) / trailDur);
                }

                byte rByte = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.r * 255f), 0, 255);
                byte gByte = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.g * 255f), 0, 255);
                byte bByte = (byte)Mathf.Clamp(Mathf.RoundToInt(tint.b * 255f), 0, 255);

                if (GeometryMode == RibbonGeometryMode.CrossedRibbon) {
                    Vector3 firstTan = _tangentsScratch[0];
                    Vector3 seedUp = Mathf.Abs(Vector3.Dot(firstTan, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
                    Vector3 n0 = Vector3.Cross(seedUp, firstTan).normalized;
                    if (n0.sqrMagnitude < 1e-6f) {
                        n0 = Vector3.right;
                    }

                    Vector3 b0 = Vector3.Cross(firstTan, n0).normalized;
                    _normalsScratch[0] = n0;
                    _binormalsScratch[0] = b0;

                    for (int s = 1; s < SamplesPerItem; s++) {
                        Vector3 tan = _tangentsScratch[s];
                        Vector3 prevN = _normalsScratch[s - 1];
                        Vector3 n = prevN - tan * Vector3.Dot(prevN, tan);
                        if (n.sqrMagnitude < 1e-6f) {
                            Vector3 alt = Mathf.Abs(Vector3.Dot(tan, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
                            n = Vector3.Cross(alt, tan);
                        }

                        n.Normalize();
                        _normalsScratch[s] = n;
                        _binormalsScratch[s] = Vector3.Cross(tan, n).normalized;
                    }
                }

                float tailSpan = tHead - tTail;
                float tailDistOffset = tailSpan > 1e-4f ? (tTail / tailSpan) * totalArcLen : 0f;
                float runningDist = 0f;
                for (int s = 0; s < SamplesPerItem; s++) {
                    if (s > 0) {
                        runningDist += Vector3.Distance(_samplePositionsScratch[s - 1], _samplePositionsScratch[s]);
                    }

                    float tailToHead = s / (float)(SamplesPerItem - 1);
                    float halfW = Mathf.Lerp(tailHalfW, headHalfW, tailToHead);

                    float tailPow = spec.ItemRibbonTailFadePower;
                    float tailAlphaMul = tailPow <= 1e-4f ? 1f : Mathf.Pow(tailToHead, tailPow);
                    float fadeAlpha = Mathf.Clamp01(tint.a * tailAlphaMul * headLifeDecay * stopFadeAlphaMultiplier);
                    byte aByte = (byte)Mathf.Clamp(Mathf.RoundToInt(fadeAlpha * 255f), 0, 255);
                    var vertColor = new Color32(rByte, gByte, bByte, aByte);

                    Vector3 centerPos = _samplePositionsScratch[s];
                    float uWorld = (tailDistOffset + runningDist) * 0.65f;
                    var uv1 = new Vector2(tailToHead, 1f - tailToHead);

                    if (GeometryMode == RibbonGeometryMode.CrossedRibbon) {
                        Vector3 sideA = _normalsScratch[s];
                        Vector3 sideB = _binormalsScratch[s];
                        Vector3 offsetA = sideA * halfW;
                        Vector3 offsetB = sideB * halfW;

                        int vIdx = baseItemVert + s * 4;
                        Vertices[vIdx + 0] = centerPos - offsetA;
                        Vertices[vIdx + 1] = centerPos + offsetA;
                        Vertices[vIdx + 2] = centerPos - offsetB;
                        Vertices[vIdx + 3] = centerPos + offsetB;

                        Normals[vIdx + 0] = sideB;
                        Normals[vIdx + 1] = sideB;
                        Normals[vIdx + 2] = sideA;
                        Normals[vIdx + 3] = sideA;

                        Uvs[vIdx + 0] = new Vector2(uWorld, 0f);
                        Uvs[vIdx + 1] = new Vector2(uWorld, 1f);
                        Uvs[vIdx + 2] = new Vector2(uWorld, 0f);
                        Uvs[vIdx + 3] = new Vector2(uWorld, 1f);

                        Uv1s[vIdx + 0] = uv1;
                        Uv1s[vIdx + 1] = uv1;
                        Uv1s[vIdx + 2] = uv1;
                        Uv1s[vIdx + 3] = uv1;

                        Colors[vIdx + 0] = vertColor;
                        Colors[vIdx + 1] = vertColor;
                        Colors[vIdx + 2] = vertColor;
                        Colors[vIdx + 3] = vertColor;
                    } else {
                        Vector3 tangent = _tangentsScratch[s];
                        Vector3 side = GeometryMode == RibbonGeometryMode.HorizontalFlat
                            ? Vector3.Cross(tangent, Vector3.up)
                            : Vector3.Cross(tangent, viewDirLocal);
                        if (side.sqrMagnitude < 1e-6f) {
                            Vector3 altUp = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                            side = Vector3.Cross(tangent, altUp);
                        }

                        side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.right;
                        Vector3 faceNorm = Vector3.Cross(side, tangent).normalized;
                        Vector3 sideOffset = side * halfW;

                        int vIdx = baseItemVert + s * 2;
                        Vertices[vIdx + 0] = centerPos - sideOffset;
                        Vertices[vIdx + 1] = centerPos + sideOffset;
                        Normals[vIdx + 0] = faceNorm;
                        Normals[vIdx + 1] = faceNorm;
                        Uvs[vIdx + 0] = new Vector2(uWorld, 0f);
                        Uvs[vIdx + 1] = new Vector2(uWorld, 1f);
                        Uv1s[vIdx + 0] = uv1;
                        Uv1s[vIdx + 1] = uv1;
                        Colors[vIdx + 0] = vertColor;
                        Colors[vIdx + 1] = vertColor;
                    }
                }

                anyActive = true;
            }

            if (!anyActive && !_wasActiveLastRebuild) {
                return false;
            }

            _wasActiveLastRebuild = anyActive;
            targetMesh.SetVertices(Vertices);
            targetMesh.SetNormals(Normals);
            targetMesh.SetUVs(0, Uvs);
            targetMesh.SetUVs(1, Uv1s);
            targetMesh.SetColors(Colors);

            if (anyActive) {
                targetMesh.RecalculateBounds();
            } else {
                targetMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 0.05f);
            }

            return anyActive;
        }

        private Vector3[] ResolveScatterPositions(
            in TrackArraySpec spec,
            uint baseSeed,
            uint trackSalt,
            Vector3[] precomputedScatterPositions) {
            if (precomputedScatterPositions != null) {
                return precomputedScatterPositions;
            }

            if (spec.LayoutKind != ArrayLayoutKind.ScatterDisc) {
                return null;
            }

            if (_cachedScatterPositions == null ||
                _cachedScatterPositions.Length != ItemCount ||
                _cachedScatterSeed != baseSeed ||
                _cachedScatterTrackSalt != trackSalt ||
                _cachedScatterCenter != spec.LayoutCenter ||
                !Mathf.Approximately(_cachedScatterMinRadius, spec.ScatterMinRadius) ||
                !Mathf.Approximately(_cachedScatterMaxRadius, spec.ScatterMaxRadius) ||
                !Mathf.Approximately(_cachedScatterMinSpacing, spec.ScatterMinSpacing)) {
                _cachedScatterPositions = FxCompiledInstance.ComputeScatterDiscPositions(in spec, ItemCount, baseSeed, trackSalt);
                _cachedScatterSeed = baseSeed;
                _cachedScatterTrackSalt = trackSalt;
                _cachedScatterCenter = spec.LayoutCenter;
                _cachedScatterMinRadius = spec.ScatterMinRadius;
                _cachedScatterMaxRadius = spec.ScatterMaxRadius;
                _cachedScatterMinSpacing = spec.ScatterMinSpacing;
            }

            return _cachedScatterPositions;
        }

        private void CollapseItemVertices(int baseVert, int vertCount) {
            for (int v = 0; v < vertCount; v++) {
                int idx = baseVert + v;
                Vertices[idx] = Vector3.zero;
                Colors[idx] = ZeroColor;
            }
        }

        private void BuildStaticTopology() {
            int idxCursor = 0;
            bool crossed = GeometryMode == RibbonGeometryMode.CrossedRibbon;
            int vertsPerSample = crossed ? 4 : 2;
            int vertsPerItem = SamplesPerItem * vertsPerSample;

            for (int i = 0; i < ItemCount; i++) {
                int itemBase = i * vertsPerItem;
                for (int s = 0; s < SamplesPerItem - 1; s++) {
                    int baseV = itemBase + s * vertsPerSample;
                    int nextV = baseV + vertsPerSample;

                    Indices[idxCursor++] = baseV + 0;
                    Indices[idxCursor++] = baseV + 1;
                    Indices[idxCursor++] = nextV + 1;
                    Indices[idxCursor++] = baseV + 0;
                    Indices[idxCursor++] = nextV + 1;
                    Indices[idxCursor++] = nextV + 0;

                    if (crossed) {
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
    }
}
