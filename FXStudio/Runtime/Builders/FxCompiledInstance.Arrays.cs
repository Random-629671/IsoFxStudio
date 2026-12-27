using System;
using FxStudio.Core;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public struct FxArrayMaterialPropertyFlags {
        public bool HasMidColor;
        public bool HasCoreColor;
        public bool HasEdgeColor;
        public bool HasGroundTint;
        public bool HasFxTime;
        public bool HasFxProgress;
        public bool HasFresnelPower;
        public bool HasScrollSpeedU;
        public bool HasScrollSpeed;
        public bool HasNoiseScale;
        public bool HasErosion;
        public bool HasDepthFade;
        public bool HasFlowStrength;
        public bool HasFlowSpeed;
        public bool HasDarkCoreContrast;
        public bool HasCullMode;
        public bool HasUvWrapMode;
        public bool HasUvTilingScroll;
        public bool HasUvSwirlWarp;
        public bool HasSweepStart;
        public bool HasSweepEnd;
        public bool HasSweepSoftness;
        public bool HasUvClipAxis;
        public bool HasFloorWorldY;
        public bool HasZWrite;
        public bool HasHdrIntensity;
        public bool HasCustomParams;
        public bool HasShapeTex;
        public bool HasUseCustomShape;
        public bool HasShapeAccentStrength;
        public bool HasShapeTex2;
        public bool HasUseCustomShape2;
        public bool HasShape2AccentStrength;
        public bool HasShapeType;
        public bool HasRingRadius;
        public bool HasRingThickness;
        public bool HasSoftness;

        public static FxArrayMaterialPropertyFlags FromMaterial(Material mat) {
            if (mat == null) {
                return default;
            }

            return new FxArrayMaterialPropertyFlags {
                HasMidColor = mat.HasProperty(ShaderRecipeRegistry.PropMidColor),
                HasCoreColor = mat.HasProperty(ShaderRecipeRegistry.PropCoreColor),
                HasEdgeColor = mat.HasProperty(ShaderRecipeRegistry.PropEdgeColor),
                HasGroundTint = mat.HasProperty(ShaderRecipeRegistry.PropGroundTint),
                HasFxTime = mat.HasProperty(ShaderRecipeRegistry.PropFxTime),
                HasFxProgress = mat.HasProperty(ShaderRecipeRegistry.PropFxProgress),
                HasFresnelPower = mat.HasProperty(ShaderRecipeRegistry.PropFresnelPower),
                HasScrollSpeedU = mat.HasProperty(ShaderRecipeRegistry.PropScrollSpeedU),
                HasScrollSpeed = mat.HasProperty(ShaderRecipeRegistry.PropScrollSpeed),
                HasNoiseScale = mat.HasProperty(ShaderRecipeRegistry.PropNoiseScale),
                HasErosion = mat.HasProperty(ShaderRecipeRegistry.PropErosion),
                HasDepthFade = mat.HasProperty(ShaderRecipeRegistry.PropDepthFade),
                HasFlowStrength = mat.HasProperty(ShaderRecipeRegistry.PropFlowStrength),
                HasFlowSpeed = mat.HasProperty(ShaderRecipeRegistry.PropFlowSpeed),
                HasDarkCoreContrast = mat.HasProperty(ShaderRecipeRegistry.PropDarkCoreContrast),
                HasCullMode = mat.HasProperty(ShaderRecipeRegistry.PropCullMode),
                HasUvWrapMode = mat.HasProperty(ShaderRecipeRegistry.PropUvWrapMode),
                HasUvTilingScroll = mat.HasProperty(ShaderRecipeRegistry.PropUvTilingScroll),
                HasUvSwirlWarp = mat.HasProperty(ShaderRecipeRegistry.PropUvSwirlWarp),
                HasSweepStart = mat.HasProperty(ShaderRecipeRegistry.PropSweepStart),
                HasSweepEnd = mat.HasProperty(ShaderRecipeRegistry.PropSweepEnd),
                HasSweepSoftness = mat.HasProperty(ShaderRecipeRegistry.PropSweepSoftness),
                HasUvClipAxis = mat.HasProperty(ShaderRecipeRegistry.PropUvClipAxis),
                HasFloorWorldY = mat.HasProperty(ShaderRecipeRegistry.PropFloorWorldY),
                HasZWrite = mat.HasProperty(ShaderRecipeRegistry.PropZWrite),
                HasHdrIntensity = mat.HasProperty(ShaderRecipeRegistry.PropHdrIntensity),
                HasCustomParams = mat.HasProperty(ShaderRecipeRegistry.PropCustomParams),
                HasShapeTex = mat.HasProperty(ShaderRecipeRegistry.PropShapeTex),
                HasUseCustomShape = mat.HasProperty(ShaderRecipeRegistry.PropUseCustomShape),
                HasShapeAccentStrength = mat.HasProperty(ShaderRecipeRegistry.PropShapeAccentStrength),
                HasShapeTex2 = mat.HasProperty(ShaderRecipeRegistry.PropShapeTex2),
                HasUseCustomShape2 = mat.HasProperty(ShaderRecipeRegistry.PropUseCustomShape2),
                HasShape2AccentStrength = mat.HasProperty(ShaderRecipeRegistry.PropShape2AccentStrength),
                HasShapeType = mat.HasProperty(ShaderRecipeRegistry.PropShapeType),
                HasRingRadius = mat.HasProperty(ShaderRecipeRegistry.PropRingRadius),
                HasRingThickness = mat.HasProperty(ShaderRecipeRegistry.PropRingThickness),
                HasSoftness = mat.HasProperty(ShaderRecipeRegistry.PropSoftness)
            };
        }
    }

    public sealed class FxCompiledMeshArray {
        public TrackArraySpec Spec;
        public Transform ParentTransform;
        public Transform ContainerTransform;
        public Mesh SharedMesh;
        public Mesh[] VariantMeshes;
        public Bounds[] VariantLocalBounds;
        public Matrix4x4[][] VariantMatrices;
        public Vector4[][] VariantColors;
        public Vector4[][] VariantData;
        public int[] VariantActiveCounts;
        public MaterialPropertyBlock[] VariantMpbs;
        public int[] ElementVariantIndices;
        public Vector3[] ScatterPositions;
        public uint ScatterPositionsSeed;
        public Material InstancedMaterial;
        public FxArrayMaterialPropertyFlags MainMatFlags;
        public FxArrayMaterialPropertyFlags CapMatFlags;
        public FxArrayMaterialPropertyFlags ImpactShockMatFlags;
        public bool UsePreviewInstancing;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public string ResolvedItemRibbonCustomShaderKey;
        public string ResolvedImpactShockwaveCustomShaderKey;
        public bool HasPaintedRegions;
        public int ParentMotionIndex = -1;
        public uint TrackSalt;
        public bool IsMuted;

        public ArrayItemImpactEvent[] ImpactEvents;
        public Mesh ImpactShockMesh;
        public Material ImpactShockMaterial;
        public Transform[] ImpactShockPreviewTransforms;
        public MeshRenderer[] ImpactShockPreviewRenderers;
        public MaterialPropertyBlock[] ImpactShockPreviewMpbs;
        public Matrix4x4[] ImpactShockLocalMatrices;
        public Matrix4x4[] ImpactShockRenderMatrices;
        public Vector4[] ImpactShockActiveColors;
        public Vector4[] ImpactShockActiveData;
        public MaterialPropertyBlock ImpactShockMpb;
        public int ImpactShockActiveCount;
        public Bounds ImpactShockWorldBounds;
        public ParticleSystem ImpactSparkSystem;
        public ParticleSystemRenderer ImpactSparkRenderer;
        public Light[] ImpactLightPool;

        public Transform[] PreviewTransforms;
        public MeshRenderer[] PreviewRenderers;
        public MaterialPropertyBlock[] PreviewMpbs;

        public Matrix4x4[] LocalMatrices;
        public Matrix4x4[] RenderMatrices;
        public Vector4[] ActiveColors;
        public Vector4[] ActiveData;
        public float[] ActiveSweepStarts;
        public float[] ActiveSweepEnds;
        public bool[] ElementActive;
        public float[] ElementLocalTimes;
        public float[] ElementAlphas;
        public MaterialPropertyBlock ArrayMpb;
        public bool HasDistinctActiveSweeps;

        public Mesh CapMesh;
        public Material CapInstancedMaterial;
        public Transform[] CapPreviewTransforms;
        public MeshRenderer[] CapPreviewRenderers;
        public MaterialPropertyBlock[] CapPreviewMpbs;
        public Matrix4x4[] CapLocalMatrices;
        public Matrix4x4[] CapRenderMatrices;
        public Vector4[] CapActiveColors;
        public Vector4[] CapActiveData;
        public MaterialPropertyBlock CapArrayMpb;

        public FxArrayRibbonBatchBuffer RibbonBuffer;
        public Transform RibbonTransform;
        public MeshFilter RibbonMeshFilter;
        public MeshRenderer RibbonRenderer;
        public Mesh RibbonMesh;
        public MaterialPropertyBlock RibbonMpb;

        public int ActiveInstanceCount;
        public bool LastEvaluatedActive;
        public float LastEvaluatedAlpha;
        public bool HasValidWorldBounds;
        public Bounds WorldBounds;
    }

    public sealed partial class FxCompiledInstance {
        private const float GoldenAngleRad = 2.39996323f;
        private static readonly Bounds DefaultUnitBounds = new Bounds(Vector3.zero, Vector3.one);

        private void EvaluateMeshArray(FxCompiledMeshArray array, float elapsedSeconds) {
            if (array == null || array.SharedMesh == null || array.InstancedMaterial == null) {
                return;
            }

            if (array.IsMuted || (_isEmittingStopped && array.Spec.HideOnStopEmitting)) {
                DisableMeshArrayRenderers(array);
                if (array.ElementActive != null) {
                    Array.Clear(array.ElementActive, 0, array.ElementActive.Length);
                }

                if (array.RibbonRenderer != null) {
                    array.RibbonRenderer.enabled = false;
                }

                array.ActiveInstanceCount = 0;
                array.LastEvaluatedActive = false;
                array.LastEvaluatedAlpha = 0f;
                array.HasValidWorldBounds = false;
                return;
            }

            TrackArraySpec spec = array.Spec;
            int count = Mathf.Clamp(spec.Count, 1, TrackArraySpec.MaxInstanceCount);
            float defaultDur = Mathf.Max(0.01f, EffectiveDuration);
            float itemDur = Mathf.Max(0.01f, spec.ItemDuration > 0f ? spec.ItemDuration : (spec.Duration > 0f ? spec.Duration : defaultDur));
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalItemDur = itemDur + aftermathDur;

            float spinVariantMul = Mathf.Lerp(1f, _variantScale, 0.55f);
            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float hdrVariantBoost = Mathf.Lerp(1f, _variantScale, 0.25f);

            Vector3 socketOffset = array.ParentMotionIndex < 0
                ? ResolveSocketLocalPosition(spec.Socket)
                : Vector3.zero;
            float floorLocalY = _floorCollisionPlane != null
                ? _floorCollisionPlane.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias
                : 0f;

            bool isBilateralLine = spec.LayoutKind == ArrayLayoutKind.Line && spec.BilateralPairs;
            int pairCount = isBilateralLine ? Mathf.Max(1, (count + 1) / 2) : count;
            int staggerCount = isBilateralLine ? pairCount : count;

            Matrix4x4 parentWorldMatrix = array.ParentTransform != null
                ? array.ParentTransform.localToWorldMatrix
                : RootTransform.localToWorldMatrix;
            Bounds localMeshBounds = array.SharedMesh.bounds;
            Bounds capLocalBounds = array.CapMesh != null ? array.CapMesh.bounds : DefaultUnitBounds;
            Bounds combinedWorldBounds = default;
            bool hasCombinedBounds = false;

            int activeWrite = 0;
            float maxAlpha = 0f;
            bool hasSweepCurves = spec.SweepProgressCurve != null || spec.TailProgressCurve != null;
            bool useGpuInstancedBuffers = !_isPreviewBuild || array.UsePreviewInstancing;
            if (hasSweepCurves && useGpuInstancedBuffers) {
                if (array.ActiveSweepStarts == null || array.ActiveSweepStarts.Length < count) {
                    array.ActiveSweepStarts = new float[count];
                    array.ActiveSweepEnds = new float[count];
                }
            }

            Vector3[] scatterPositions = null;
            if (spec.LayoutKind == ArrayLayoutKind.ScatterDisc) {
                if (array.ScatterPositions == null || array.ScatterPositions.Length != count || array.ScatterPositionsSeed != _currentSeed) {
                    array.ScatterPositions = ComputeScatterDiscPositions(in spec, count, _currentSeed, array.TrackSalt);
                    array.ScatterPositionsSeed = _currentSeed;
                }

                scatterPositions = array.ScatterPositions;
            }

            bool hasVariants = array.VariantMeshes != null && array.VariantMeshes.Length > 1 && array.VariantLocalBounds != null;
            int variantCount = hasVariants ? array.VariantMeshes.Length : 1;

            float firstSweepStart = 0f;
            float firstSweepEnd = 1f;
            bool distinctSweeps = false;

            for (int i = 0; i < count; i++) {
                int layoutIdx = isBilateralLine ? (i / 2) : i;
                int staggerIdx = spec.ReverseStagger ? (staggerCount - 1 - layoutIdx) : layoutIdx;
                float itemStart = ComputeArrayItemStartTime(in spec, staggerIdx, staggerCount);
                float localTime = elapsedSeconds - itemStart;

                bool withinItemTime = spec.Looping ? localTime >= 0f : (localTime >= 0f && localTime <= totalItemDur);
                bool itemActive = !_isEmittingStopped
                    ? withinItemTime
                    : (_stopFadeAlphaMultiplier > 1e-4f && withinItemTime);

                array.ElementActive[i] = itemActive;
                array.ElementLocalTimes[i] = localTime;

                if (!itemActive) {
                    array.ElementAlphas[i] = 0f;
                    if (_isPreviewBuild && !array.UsePreviewInstancing) {
                        if (array.PreviewRenderers != null && array.PreviewRenderers[i] != null) {
                            array.PreviewRenderers[i].enabled = false;
                        }

                        if (array.CapPreviewRenderers != null && array.CapPreviewRenderers[i] != null) {
                            array.CapPreviewRenderers[i].enabled = false;
                        }
                    }

                    continue;
                }

                int variantIdx = hasVariants
                    ? GetItemVariantIndex(in spec, i, variantCount, _currentSeed, array.TrackSalt)
                    : 0;
                if (array.ElementVariantIndices != null && i < array.ElementVariantIndices.Length) {
                    array.ElementVariantIndices[i] = variantIdx;
                }

                Bounds elemLocalBounds = hasVariants ? array.VariantLocalBounds[variantIdx] : localMeshBounds;

                EvaluateArrayElementTiming(
                    in spec,
                    localTime,
                    itemDur,
                    aftermathDur,
                    Blueprint.Scale,
                    out float norm,
                    out float scaleCurveVal,
                    out float alphaCurveVal,
                    out float sinkOffsetY);

                float finalAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
                array.ElementAlphas[i] = finalAlpha;
                if (finalAlpha > maxAlpha) {
                    maxAlpha = finalAlpha;
                }

                float itemNormU = count > 1 ? i / (float)(count - 1) : 0f;
                EvaluateArrayElementTransform(
                    in spec,
                    i,
                    count,
                    layoutIdx,
                    pairCount,
                    itemNormU,
                    isBilateralLine,
                    norm,
                    localTime,
                    elapsedSeconds,
                    scaleCurveVal * Mathf.Max(MinAxisScale, 1f + CurrentCharge * spec.ChargeScaleBoost),
                    sinkOffsetY,
                    Blueprint.Scale,
                    sizeVariantMul,
                    spinVariantMul,
                    _currentSeed,
                    array.TrackSalt,
                    socketOffset,
                    floorLocalY,
                    in elemLocalBounds,
                    out Vector3 localPos,
                    out Quaternion localRot,
                    out Vector3 localScale,
                    scatterPositions);

                if (spec.AftermathRumbleLeadInSeconds > 1e-5f) {
                    localPos += EvaluateArrayAftermathRumble(
                        in spec,
                        i,
                        localTime,
                        itemDur,
                        elapsedSeconds,
                        Blueprint.Scale,
                        _currentSeed,
                        array.TrackSalt);
                }

                if (Mathf.Abs(spec.ChargeSpinBoost) > 1e-4f) {
                    float chargeAngleY = spec.ChargeSpinBoost * IntegrateChargeOverInterval(itemStart, elapsedSeconds);
                    localRot *= Quaternion.Euler(0f, chargeAngleY, 0f);
                }

                Color elemTint = EvaluateArrayPerItemColor(in spec, in _activePalette, itemNormU, out bool usesPerItemColor);
                var packedColor = new Vector4(elemTint.r, elemTint.g, elemTint.b, elemTint.a * finalAlpha);
                float effectiveProgress = _hasProgressOverride ? _overrideProgress01 : norm;
                var packedData = new Vector4(effectiveProgress, usesPerItemColor ? 1f : 0f, itemNormU, 1f);

                float itemSweepEnd = spec.SweepProgressCurve != null ? Mathf.Clamp01(spec.SweepProgressCurve.Evaluate(norm)) : 1f;
                float itemSweepStart = spec.TailProgressCurve != null ? Mathf.Clamp01(spec.TailProgressCurve.Evaluate(norm)) : 0f;

                Matrix4x4 localMat = Matrix4x4.TRS(localPos, localRot, localScale);
                array.LocalMatrices[i] = localMat;

                Matrix4x4 worldMat = parentWorldMatrix * localMat;
                Bounds elemWorldBounds = TransformLocalBounds(in elemLocalBounds, in worldMat);
                if (!hasCombinedBounds) {
                    combinedWorldBounds = elemWorldBounds;
                    hasCombinedBounds = true;
                } else {
                    combinedWorldBounds.Encapsulate(elemWorldBounds);
                }

                if (_isPreviewBuild && !array.UsePreviewInstancing && array.PreviewRenderers != null) {
                    Transform elemTrans = array.PreviewTransforms[i];
                    MeshRenderer elemRend = array.PreviewRenderers[i];
                    MaterialPropertyBlock elemMpb = array.PreviewMpbs[i];

                    elemTrans.localPosition = localPos;
                    elemTrans.localRotation = localRot;
                    elemTrans.localScale = localScale;
                    elemRend.enabled = true;

                    elemMpb.Clear();
                    elemMpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, packedColor);
                    elemMpb.SetVector(ShaderRecipeRegistry.PropInstanceData, packedData);
                    if (hasSweepCurves) {
                        elemMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, itemSweepStart);
                        elemMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, itemSweepEnd);
                    }

                    elemRend.SetPropertyBlock(elemMpb);
                } else {
                    array.RenderMatrices[activeWrite] = worldMat;
                    array.ActiveColors[activeWrite] = packedColor;
                    array.ActiveData[activeWrite] = packedData;
                    if (hasSweepCurves && array.ActiveSweepStarts != null) {
                        array.ActiveSweepStarts[activeWrite] = itemSweepStart;
                        array.ActiveSweepEnds[activeWrite] = itemSweepEnd;
                        if (activeWrite == 0) {
                            firstSweepStart = itemSweepStart;
                            firstSweepEnd = itemSweepEnd;
                        } else if (Mathf.Abs(itemSweepStart - firstSweepStart) > 1e-4f ||
                                   Mathf.Abs(itemSweepEnd - firstSweepEnd) > 1e-4f) {
                            distinctSweeps = true;
                        }
                    }
                }

                if (spec.HasPeakHoldCap && array.CapMesh != null) {
                    EvaluatePeakHoldCapTransform(
                        in spec,
                        i,
                        count,
                        layoutIdx,
                        pairCount,
                        itemNormU,
                        isBilateralLine,
                        itemDur,
                        aftermathDur,
                        localTime,
                        elapsedSeconds,
                        Blueprint.Scale,
                        sizeVariantMul,
                        spinVariantMul,
                        _currentSeed,
                        array.TrackSalt,
                        socketOffset,
                        floorLocalY,
                        in elemLocalBounds,
                        localPos,
                        localRot,
                        localScale,
                        out Vector3 capLocalPos,
                        out Quaternion capLocalRot,
                        out Vector3 capLocalScale);

                    Color capCol = spec.PeakHoldCapColor;
                    var packedCapColor = new Vector4(capCol.r, capCol.g, capCol.b, capCol.a * finalAlpha);
                    var packedCapData = new Vector4(effectiveProgress, 1f, itemNormU, 1f);

                    Matrix4x4 capLocalMat = Matrix4x4.TRS(capLocalPos, capLocalRot, capLocalScale);
                    array.CapLocalMatrices[i] = capLocalMat;

                    Matrix4x4 capWorldMat = parentWorldMatrix * capLocalMat;
                    combinedWorldBounds.Encapsulate(TransformLocalBounds(in capLocalBounds, in capWorldMat));

                    if (_isPreviewBuild && !array.UsePreviewInstancing && array.CapPreviewRenderers != null) {
                        Transform capTrans = array.CapPreviewTransforms[i];
                        MeshRenderer capRend = array.CapPreviewRenderers[i];
                        MaterialPropertyBlock capMpb = array.CapPreviewMpbs[i];

                        capTrans.localPosition = capLocalPos;
                        capTrans.localRotation = capLocalRot;
                        capTrans.localScale = capLocalScale;
                        capRend.enabled = true;

                        capMpb.Clear();
                        capMpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, packedCapColor);
                        capMpb.SetVector(ShaderRecipeRegistry.PropInstanceData, packedCapData);
                        capRend.SetPropertyBlock(capMpb);
                    } else {
                        array.CapRenderMatrices[activeWrite] = capWorldMat;
                        array.CapActiveColors[activeWrite] = packedCapColor;
                        array.CapActiveData[activeWrite] = packedCapData;
                    }
                }

                activeWrite++;
            }

            array.HasDistinctActiveSweeps = distinctSweeps;
            if (activeWrite > 0) {
                ApplyArrayMaterialProperties(array, elapsedSeconds, hdrVariantBoost, firstSweepStart, firstSweepEnd);
            }

            if (spec.HasItemRibbonTrail &&
                array.RibbonBuffer != null &&
                array.RibbonMesh != null &&
                array.RibbonRenderer != null &&
                array.RibbonTransform != null) {
                EnsureTrackSharedMaterialBound(
                    array.RibbonRenderer,
                    array.ResolvedItemRibbonCustomShaderKey,
                    spec.ItemRibbonCustomBlendMode);

                bool ribbonVisible = array.RibbonBuffer.RebuildBatchMesh(
                    array.RibbonMesh,
                    array.RibbonTransform,
                    in spec,
                    in _activePalette,
                    elapsedSeconds,
                    defaultDur,
                    Blueprint.Scale,
                    sizeVariantMul,
                    spinVariantMul,
                    _currentSeed,
                    array.TrackSalt,
                    socketOffset,
                    floorLocalY,
                    in localMeshBounds,
                    _stopFadeAlphaMultiplier,
                    _isPreviewBuild);

                array.RibbonRenderer.enabled = ribbonVisible;
                if (ribbonVisible) {
                    ApplyArrayItemRibbonMpb(
                        array.RibbonRenderer,
                        array.RibbonMpb,
                        in spec,
                        in _activePalette,
                        elapsedSeconds,
                        hdrVariantBoost,
                        _stopFadeAlphaMultiplier,
                        array.ResolvedItemRibbonCustomShaderKey,
                        GetFloorSurfaceWorldY(),
                        CurrentChannels,
                        HasPalette);
                    if ((Blueprint.UniformBindings != null && Blueprint.UniformBindings.Count > 0) || ScriptedDefinition != null) {
                        ApplyUserUniformsToBlock(array.RibbonMpb, spec.Name);
                        array.RibbonRenderer.SetPropertyBlock(array.RibbonMpb);
                    }
                    Bounds ribbonWorldBounds = TransformLocalBounds(array.RibbonMesh.bounds, array.RibbonTransform.localToWorldMatrix);
                    if (!hasCombinedBounds) {
                        combinedWorldBounds = ribbonWorldBounds;
                        hasCombinedBounds = true;
                    } else {
                        combinedWorldBounds.Encapsulate(ribbonWorldBounds);
                    }
                }
            }

            EvaluateArrayImpactEffects(
                array,
                elapsedSeconds,
                hdrVariantBoost,
                floorLocalY,
                in parentWorldMatrix,
                ref combinedWorldBounds,
                ref hasCombinedBounds);

            array.ActiveInstanceCount = activeWrite;
            array.LastEvaluatedActive = activeWrite > 0;
            array.LastEvaluatedAlpha = maxAlpha;
            array.HasValidWorldBounds = hasCombinedBounds;
            array.WorldBounds = hasCombinedBounds
                ? combinedWorldBounds
                : new Bounds(RootTransform.position, Vector3.zero);
        }

        public static void ApplyArrayItemRibbonMpb(
            MeshRenderer ribbonRenderer,
            MaterialPropertyBlock mpb,
            in TrackArraySpec spec,
            in FxPalette palette,
            float elapsedSeconds,
            float hdrVariantBoost,
            float stopFadeAlphaMultiplier) {
            ApplyArrayItemRibbonMpb(
                ribbonRenderer,
                mpb,
                in spec,
                in palette,
                elapsedSeconds,
                hdrVariantBoost,
                stopFadeAlphaMultiplier,
                string.Empty,
                FxStudioPaths.DisabledFloorClipWorldY,
                Vector4.zero);
        }

        public static void ApplyArrayItemRibbonMpb(
            MeshRenderer ribbonRenderer,
            MaterialPropertyBlock mpb,
            in TrackArraySpec spec,
            in FxPalette palette,
            float elapsedSeconds,
            float hdrVariantBoost,
            float stopFadeAlphaMultiplier,
            string resolvedCustomShaderKey,
            float floorSurfaceWorldY,
            Vector4 channels,
            bool hasPalette = true) {
            if (ribbonRenderer == null || mpb == null) {
                return;
            }

            float alpha = spec.ItemRibbonAlpha * stopFadeAlphaMultiplier;
            float baseHdr = hasPalette ? palette.HdrIntensity : 1f;
            float ribbonHdrMul = spec.HasItemRibbonExplicitColor
                ? spec.ItemRibbonExplicitHdrMultiplier
                : spec.ItemRibbonHdrMultiplier;
            float hdrIntensity = baseHdr * ribbonHdrMul * hdrVariantBoost;

            mpb.Clear();
            if (hasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(mpb, in palette, alpha);
                if (spec.HasItemRibbonExplicitColor) {
                    mpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ItemRibbonExplicitColor);
                } else if (spec.ItemRibbonColorRole != PaletteColorRole.White) {
                    mpb.SetColor(ShaderRecipeRegistry.PropMidColor, palette.GetRoleColor(spec.ItemRibbonColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(mpb, hdrIntensity, alpha);
                if (spec.HasItemRibbonExplicitColor) {
                    mpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ItemRibbonExplicitColor);
                }
            }

            ShaderRecipeRegistry.ApplyChannelsToBlock(mpb, channels);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, spec.ItemRibbonScrollSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, spec.ItemRibbonNoiseScale);
            mpb.SetFloat(ShaderRecipeRegistry.PropErosion, spec.ItemRibbonErosion);
            mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, hdrIntensity);
            mpb.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
            if (!string.IsNullOrEmpty(resolvedCustomShaderKey)) {
                mpb.SetVector(ShaderRecipeRegistry.PropCustomParams, spec.ItemRibbonCustomShaderParams);
            }
            ribbonRenderer.SetPropertyBlock(mpb);
        }

        public void SubmitInstancedDraws() {
            if (_disposed || _isPreviewBuild || _meshArrays.Count == 0) {
                return;
            }

            int layer = RootObject != null ? RootObject.layer : 0;
            for (int a = 0; a < _meshArrays.Count; a++) {
                FxCompiledMeshArray array = _meshArrays[a];
                if (array.IsMuted) {
                    continue;
                }

                SubmitMeshArrayInstancedDraws(array, layer, targetCamera: null);
            }
        }

        public void RenderPreviewInstancedArrays(Camera targetCamera) {
            if (_disposed || !_isPreviewBuild || _meshArrays.Count == 0) {
                return;
            }

            int layer = RootObject != null ? RootObject.layer : 0;
            for (int a = 0; a < _meshArrays.Count; a++) {
                FxCompiledMeshArray array = _meshArrays[a];
                if (array.IsMuted || !array.UsePreviewInstancing) {
                    continue;
                }

                SubmitMeshArrayInstancedDraws(array, layer, targetCamera);
            }
        }

        private void SubmitMeshArrayInstancedDraws(FxCompiledMeshArray array, int layer, Camera targetCamera) {
            Matrix4x4 parentWorld = array.ParentTransform != null
                ? array.ParentTransform.localToWorldMatrix
                : RootTransform.localToWorldMatrix;

            ShadowCastingMode shadowCasting = array.Spec.ShadowCasting;
            bool receiveShadows = array.Spec.ReceiveShadows;
            bool hasVariants = array.VariantMeshes != null &&
                               array.VariantMeshes.Length > 1 &&
                               array.VariantMatrices != null &&
                               array.VariantActiveCounts != null &&
                               array.VariantMpbs != null;

            bool drawMain = array.LastEvaluatedActive &&
                            array.ActiveInstanceCount > 0 &&
                            array.SharedMesh != null &&
                            array.InstancedMaterial != null &&
                            array.ArrayMpb != null;

            if (drawMain) {
                int count = Mathf.Clamp(array.Spec.Count, 1, TrackArraySpec.MaxInstanceCount);
                Bounds localMeshBounds = array.SharedMesh.bounds;
                Bounds capLocalBounds = array.CapMesh != null ? array.CapMesh.bounds : DefaultUnitBounds;
                bool drawCaps = array.Spec.HasPeakHoldCap &&
                                array.CapMesh != null &&
                                array.CapInstancedMaterial != null &&
                                array.CapLocalMatrices != null &&
                                array.CapRenderMatrices != null &&
                                array.CapArrayMpb != null;

                if (hasVariants) {
                    Array.Clear(array.VariantActiveCounts, 0, array.VariantActiveCounts.Length);
                }

                Bounds worldBounds = default;
                bool hasBounds = false;
                int writeIdx = 0;

                for (int i = 0; i < count && writeIdx < array.RenderMatrices.Length; i++) {
                    if (!array.ElementActive[i]) {
                        continue;
                    }

                    Matrix4x4 worldMat = parentWorld * array.LocalMatrices[i];
                    array.RenderMatrices[writeIdx] = worldMat;

                    int vIdx = hasVariants && array.ElementVariantIndices != null && i < array.ElementVariantIndices.Length
                        ? array.ElementVariantIndices[i]
                        : 0;
                    Bounds elemLocalBounds = hasVariants && array.VariantLocalBounds != null
                        ? array.VariantLocalBounds[vIdx]
                        : localMeshBounds;

                    if (hasVariants) {
                        int vWrite = array.VariantActiveCounts[vIdx];
                        array.VariantMatrices[vIdx][vWrite] = worldMat;
                        array.VariantColors[vIdx][vWrite] = array.ActiveColors[writeIdx];
                        array.VariantData[vIdx][vWrite] = array.ActiveData[writeIdx];
                        array.VariantActiveCounts[vIdx] = vWrite + 1;
                    }

                    Bounds elemBounds = TransformLocalBounds(in elemLocalBounds, in worldMat);
                    if (!hasBounds) {
                        worldBounds = elemBounds;
                        hasBounds = true;
                    } else {
                        worldBounds.Encapsulate(elemBounds);
                    }

                    if (drawCaps) {
                        Matrix4x4 capWorldMat = parentWorld * array.CapLocalMatrices[i];
                        array.CapRenderMatrices[writeIdx] = capWorldMat;
                        worldBounds.Encapsulate(TransformLocalBounds(in capLocalBounds, in capWorldMat));
                    }

                    writeIdx++;
                }

                if (writeIdx > 0) {
                    if (!hasBounds || worldBounds.size.sqrMagnitude < 1e-6f) {
                        Vector3 center = hasBounds ? worldBounds.center : RootTransform.position;
                        worldBounds = new Bounds(center, new Vector3(0.1f, 0.1f, 0.1f));
                    }

                    array.WorldBounds = worldBounds;
                    array.HasValidWorldBounds = true;

                    if (array.HasDistinctActiveSweeps && array.ActiveSweepStarts != null && array.ActiveSweepEnds != null) {
                        int activeCursor = 0;
                        for (int i = 0; i < count && activeCursor < writeIdx; i++) {
                            if (!array.ElementActive[i]) {
                                continue;
                            }

                            Mesh itemMesh = hasVariants && array.ElementVariantIndices != null
                                ? array.VariantMeshes[array.ElementVariantIndices[i]]
                                : array.SharedMesh;

                            array.ArrayMpb.Clear();
                            array.ArrayMpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, array.ActiveColors[activeCursor]);
                            array.ArrayMpb.SetVector(ShaderRecipeRegistry.PropInstanceData, array.ActiveData[activeCursor]);
                            array.ArrayMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, array.ActiveSweepStarts[activeCursor]);
                            array.ArrayMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, array.ActiveSweepEnds[activeCursor]);

                            var itemParams = new RenderParams(array.InstancedMaterial) {
                                camera = targetCamera,
                                worldBounds = array.WorldBounds,
                                matProps = array.ArrayMpb,
                                shadowCastingMode = shadowCasting,
                                receiveShadows = receiveShadows,
                                layer = layer
                            };

                            Graphics.RenderMesh(itemParams, itemMesh, 0, array.RenderMatrices[activeCursor]);
                            activeCursor++;
                        }
                    } else if (hasVariants) {
                        for (int v = 0; v < array.VariantMeshes.Length; v++) {
                            int vCount = array.VariantActiveCounts[v];
                            if (vCount <= 0) {
                                continue;
                            }

                            MaterialPropertyBlock vMpb = array.VariantMpbs[v];
                            vMpb.Clear();
                            vMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceColor, array.VariantColors[v]);
                            vMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceData, array.VariantData[v]);

                            var rparams = new RenderParams(array.InstancedMaterial) {
                                camera = targetCamera,
                                worldBounds = array.WorldBounds,
                                matProps = vMpb,
                                shadowCastingMode = shadowCasting,
                                receiveShadows = receiveShadows,
                                layer = layer
                            };

                            Graphics.RenderMeshInstanced(rparams, array.VariantMeshes[v], 0, array.VariantMatrices[v], vCount);
                        }
                    } else {
                        array.ArrayMpb.Clear();
                        array.ArrayMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceColor, array.ActiveColors);
                        array.ArrayMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceData, array.ActiveData);

                        var rparams = new RenderParams(array.InstancedMaterial) {
                            camera = targetCamera,
                            worldBounds = array.WorldBounds,
                            matProps = array.ArrayMpb,
                            shadowCastingMode = shadowCasting,
                            receiveShadows = receiveShadows,
                            layer = layer
                        };

                        Graphics.RenderMeshInstanced(rparams, array.SharedMesh, 0, array.RenderMatrices, writeIdx);
                    }

                    if (drawCaps) {
                        array.CapArrayMpb.Clear();
                        array.CapArrayMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceColor, array.CapActiveColors);
                        array.CapArrayMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceData, array.CapActiveData);

                        var capParams = new RenderParams(array.CapInstancedMaterial) {
                            camera = targetCamera,
                            worldBounds = array.WorldBounds,
                            matProps = array.CapArrayMpb,
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = false,
                            layer = layer
                        };

                        Graphics.RenderMeshInstanced(capParams, array.CapMesh, 0, array.CapRenderMatrices, writeIdx);
                    }
                }
            }

            if (array.ImpactShockActiveCount > 0 &&
                array.ImpactShockMesh != null &&
                array.ImpactShockMaterial != null &&
                array.ImpactShockMpb != null &&
                array.ImpactShockRenderMatrices != null) {
                Bounds localShockBounds = array.ImpactShockMesh.bounds;
                Bounds shockWorldBounds = default;
                bool hasShockBounds = false;
                int shockCount = Mathf.Min(array.ImpactShockActiveCount, array.ImpactShockRenderMatrices.Length);
                for (int e = 0; e < shockCount; e++) {
                    Matrix4x4 shockWorldMat = parentWorld * array.ImpactShockLocalMatrices[e];
                    array.ImpactShockRenderMatrices[e] = shockWorldMat;
                    Bounds sb = TransformLocalBounds(in localShockBounds, in shockWorldMat);
                    if (!hasShockBounds) {
                        shockWorldBounds = sb;
                        hasShockBounds = true;
                    } else {
                        shockWorldBounds.Encapsulate(sb);
                    }
                }

                array.ImpactShockWorldBounds = hasShockBounds
                    ? shockWorldBounds
                    : new Bounds(RootTransform.position, Vector3.one * 0.1f);

                array.ImpactShockMpb.Clear();
                array.ImpactShockMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceColor, array.ImpactShockActiveColors);
                array.ImpactShockMpb.SetVectorArray(ShaderRecipeRegistry.PropInstanceData, array.ImpactShockActiveData);

                var shockParams = new RenderParams(array.ImpactShockMaterial) {
                    camera = targetCamera,
                    worldBounds = array.ImpactShockWorldBounds,
                    matProps = array.ImpactShockMpb,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    layer = layer
                };

                Graphics.RenderMeshInstanced(shockParams, array.ImpactShockMesh, 0, array.ImpactShockRenderMatrices, shockCount);
            }
        }

        private void ApplyArrayMaterialProperties(
            FxCompiledMeshArray array,
            float elapsedSeconds,
            float hdrVariantBoost,
            float defaultSweepStart,
            float defaultSweepEnd) {
            Material mat = array.InstancedMaterial;
            TrackArraySpec spec = array.Spec;
            ref FxArrayMaterialPropertyFlags mf = ref array.MainMatFlags;

            float arrayChargeHdr = Mathf.Max(0.05f, 1f + CurrentCharge * spec.ChargeHdrBoost);
            float baseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float trackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float hdrIntensity = baseHdr * trackHdrMul * hdrVariantBoost * arrayChargeHdr;

            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToMaterial(mat, in _activePalette, 1f);
                if (spec.HasExplicitColor) {
                    if (mf.HasMidColor) {
                        mat.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    }

                    if (mf.HasGroundTint) {
                        mat.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                    }
                } else if (spec.ColorRole != PaletteColorRole.White) {
                    Color roleCol = _activePalette.GetRoleColor(spec.ColorRole);
                    if (mf.HasMidColor) {
                        mat.SetColor(ShaderRecipeRegistry.PropMidColor, roleCol);
                    }

                    if (spec.ColorRole != PaletteColorRole.GroundTint && mf.HasGroundTint) {
                        mat.SetColor(ShaderRecipeRegistry.PropGroundTint, roleCol);
                    }
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToMaterial(mat, hdrIntensity, 1f);
                if (spec.HasExplicitColor) {
                    if (mf.HasMidColor) {
                        mat.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    }

                    if (mf.HasGroundTint) {
                        mat.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                    }
                }
            }

            float sweepSoft = spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f;
            float floorSurfaceWorldY = GetFloorSurfaceWorldY();

            if (mf.HasFxTime) mat.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            if (mf.HasFxProgress) mat.SetFloat(ShaderRecipeRegistry.PropFxProgress, _hasProgressOverride ? _overrideProgress01 : 0f);
            if (mf.HasFresnelPower) mat.SetFloat(ShaderRecipeRegistry.PropFresnelPower, spec.FresnelPower);
            if (mf.HasScrollSpeedU) mat.SetFloat(ShaderRecipeRegistry.PropScrollSpeedU, spec.ScrollSpeedU);
            if (mf.HasScrollSpeed) mat.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, spec.ScrollSpeedV);
            if (mf.HasNoiseScale) mat.SetFloat(ShaderRecipeRegistry.PropNoiseScale, spec.NoiseScale);
            if (mf.HasErosion) mat.SetFloat(ShaderRecipeRegistry.PropErosion, spec.ErosionAmount);
            if (mf.HasDepthFade) mat.SetFloat(ShaderRecipeRegistry.PropDepthFade, spec.DepthFadeDistance);
            if (mf.HasFlowStrength) mat.SetFloat(ShaderRecipeRegistry.PropFlowStrength, spec.FlowStrength);
            if (mf.HasFlowSpeed) mat.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, spec.FlowSpeed);
            if (mf.HasDarkCoreContrast) mat.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            if (mf.HasCullMode) mat.SetFloat(ShaderRecipeRegistry.PropCullMode, spec.TwoSided ? 0f : 2f);
            if (mf.HasUvWrapMode) mat.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)spec.UvWrapMode);
            if (mf.HasUvTilingScroll) {
                Vector2 uvTiling = spec.UvTiling.sqrMagnitude > 1e-6f ? spec.UvTiling : Vector2.one;
                mat.SetVector(
                    ShaderRecipeRegistry.PropUvTilingScroll,
                    new Vector4(uvTiling.x, uvTiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
            }

            if (mf.HasUvSwirlWarp) mat.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, spec.UvSwirlOrWarp);
            if (mf.HasSweepStart) mat.SetFloat(ShaderRecipeRegistry.PropSweepStart, defaultSweepStart);
            if (mf.HasSweepEnd) mat.SetFloat(ShaderRecipeRegistry.PropSweepEnd, defaultSweepEnd);
            if (mf.HasSweepSoftness) mat.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoft);
            if (mf.HasUvClipAxis) mat.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, (float)spec.RevealClipAxis);
            if (mf.HasFloorWorldY) mat.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
            if (spec.ZWriteOverride.HasValue && mf.HasZWrite) {
                mat.SetFloat(ShaderRecipeRegistry.PropZWrite, spec.ZWriteOverride.Value ? 1f : 0f);
            }

            ShaderRecipeRegistry.ApplyChannelsToMaterial(mat, CurrentChannels);
            if (mf.HasHdrIntensity) mat.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, hdrIntensity);

            if (mf.HasCustomParams) {
                mat.SetVector(ShaderRecipeRegistry.PropCustomParams, spec.CustomShaderParams);
            }

            ApplyUserUniformsToMaterial(mat, spec.Name);

            if (array.CustomShapeTexture != null) {
                if (mf.HasShapeTex) mat.SetTexture(ShaderRecipeRegistry.PropShapeTex, array.CustomShapeTexture);
                if (mf.HasUseCustomShape) mat.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                if (mf.HasShapeAccentStrength) mat.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            if (array.CustomShape2Texture != null) {
                if (mf.HasShapeTex2) mat.SetTexture(ShaderRecipeRegistry.PropShapeTex2, array.CustomShape2Texture);
                if (mf.HasUseCustomShape2) mat.SetFloat(ShaderRecipeRegistry.PropUseCustomShape2, 1f);
                if (mf.HasShape2AccentStrength) mat.SetFloat(ShaderRecipeRegistry.PropShape2AccentStrength, spec.Shape2AccentStrength);
            }

            if (spec.HasPeakHoldCap && array.CapInstancedMaterial != null) {
                Material capMat = array.CapInstancedMaterial;
                ref FxArrayMaterialPropertyFlags cf = ref array.CapMatFlags;
                float capHdr = Mathf.Max(1.6f, baseHdr * trackHdrMul * 1.15f * hdrVariantBoost);
                if (HasPalette) {
                    ShaderRecipeRegistry.ApplyPaletteToMaterial(capMat, in _activePalette, 1f);
                    if (cf.HasCoreColor) capMat.SetColor(ShaderRecipeRegistry.PropCoreColor, Color.Lerp(spec.PeakHoldCapColor, Color.white, 0.45f));
                    if (cf.HasMidColor) capMat.SetColor(ShaderRecipeRegistry.PropMidColor, spec.PeakHoldCapColor);
                    if (cf.HasEdgeColor) capMat.SetColor(ShaderRecipeRegistry.PropEdgeColor, spec.PeakHoldCapColor * 0.45f);
                } else {
                    ShaderRecipeRegistry.ApplyNoPaletteToMaterial(capMat, capHdr, 1f);
                    if (cf.HasMidColor) capMat.SetColor(ShaderRecipeRegistry.PropMidColor, spec.PeakHoldCapColor);
                }

                if (cf.HasFxTime) capMat.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                if (cf.HasFresnelPower) capMat.SetFloat(ShaderRecipeRegistry.PropFresnelPower, 1.25f);
                if (cf.HasErosion) capMat.SetFloat(ShaderRecipeRegistry.PropErosion, 0f);
                if (cf.HasDepthFade) capMat.SetFloat(ShaderRecipeRegistry.PropDepthFade, 0f);
                if (cf.HasCullMode) capMat.SetFloat(ShaderRecipeRegistry.PropCullMode, 2f);
                if (cf.HasFloorWorldY) capMat.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
                if (cf.HasHdrIntensity) capMat.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, capHdr);
            }
        }

        private static void DisableMeshArrayRenderers(FxCompiledMeshArray array) {
            if (array.PreviewRenderers != null) {
                for (int i = 0; i < array.PreviewRenderers.Length; i++) {
                    if (array.PreviewRenderers[i] != null) {
                        array.PreviewRenderers[i].enabled = false;
                    }
                }
            }

            if (array.CapPreviewRenderers != null) {
                for (int i = 0; i < array.CapPreviewRenderers.Length; i++) {
                    if (array.CapPreviewRenderers[i] != null) {
                        array.CapPreviewRenderers[i].enabled = false;
                    }
                }
            }

            if (array.ImpactShockPreviewRenderers != null) {
                for (int i = 0; i < array.ImpactShockPreviewRenderers.Length; i++) {
                    if (array.ImpactShockPreviewRenderers[i] != null) {
                        array.ImpactShockPreviewRenderers[i].enabled = false;
                    }
                }
            }

            if (array.ImpactLightPool != null) {
                for (int l = 0; l < array.ImpactLightPool.Length; l++) {
                    if (array.ImpactLightPool[l] != null) {
                        array.ImpactLightPool[l].enabled = false;
                    }
                }
            }
        }

        private void RebuildAllArrayImpactSchedules() {
            float defaultDur = Mathf.Max(0.01f, EffectiveDuration);
            float spinVariantMul = Mathf.Lerp(1f, _variantScale, 0.55f);
            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float floorLocalY = _floorCollisionPlane != null ? _floorCollisionPlane.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias : 0f;

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                if (ma.Spec.ItemImpact == null || !ma.Spec.ItemImpact.Enabled) {
                    ma.ImpactEvents = null;
                    continue;
                }

                Vector3 socketOffset = ma.ParentMotionIndex < 0 ? ResolveSocketLocalPosition(ma.Spec.Socket) : Vector3.zero;
                Bounds localBounds = ma.SharedMesh != null ? ma.SharedMesh.bounds : DefaultUnitBounds;
                ma.ImpactEvents = BuildSortedArrayImpactSchedule(
                    in ma.Spec,
                    defaultDur,
                    Blueprint.Scale,
                    sizeVariantMul,
                    spinVariantMul,
                    _currentSeed,
                    ma.TrackSalt,
                    socketOffset,
                    floorLocalY,
                    in localBounds);
            }
        }

        public static ArrayItemImpactEvent[] BuildSortedArrayImpactSchedule(
            in TrackArraySpec spec,
            float defaultDuration,
            float blueprintScale,
            float sizeVariantMul,
            float spinVariantMul,
            uint baseSeed,
            uint trackSalt,
            Vector3 socketOffset,
            float floorLocalY,
            in Bounds localMeshBounds) {
            int count = Mathf.Clamp(spec.Count, 1, TrackArraySpec.MaxInstanceCount);
            float itemDur = Mathf.Max(0.01f, spec.ItemDuration > 0f ? spec.ItemDuration : (spec.Duration > 0f ? spec.Duration : defaultDuration));
            bool isBilateralLine = spec.LayoutKind == ArrayLayoutKind.Line && spec.BilateralPairs;
            int pairCount = isBilateralLine ? Mathf.Max(1, (count + 1) / 2) : count;
            int staggerCount = isBilateralLine ? pairCount : count;
            float endScaleVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(1f)) : 1f;

            var events = new ArrayItemImpactEvent[count];
            for (int i = 0; i < count; i++) {
                int layoutIdx = isBilateralLine ? (i / 2) : i;
                int staggerIdx = spec.ReverseStagger ? (staggerCount - 1 - layoutIdx) : layoutIdx;
                float itemStart = ComputeArrayItemStartTime(in spec, staggerIdx, staggerCount);
                float arrivalTime = itemStart + itemDur;
                float itemNormU = count > 1 ? i / (float)(count - 1) : 0f;

                EvaluateArrayElementTransform(
                    in spec,
                    i,
                    count,
                    layoutIdx,
                    pairCount,
                    itemNormU,
                    isBilateralLine,
                    1f,
                    itemDur,
                    arrivalTime,
                    endScaleVal,
                    0f,
                    blueprintScale,
                    sizeVariantMul,
                    spinVariantMul,
                    baseSeed,
                    trackSalt,
                    socketOffset,
                    floorLocalY,
                    in localMeshBounds,
                    out Vector3 arrivalLocalPos,
                    out _,
                    out _);

                events[i] = new ArrayItemImpactEvent {
                    TimeSeconds = arrivalTime,
                    ItemIndex = i,
                    LocalPos = arrivalLocalPos,
                    Weight = 1f
                };
            }

            Array.Sort(events, (a, b) => {
                int cmp = a.TimeSeconds.CompareTo(b.TimeSeconds);
                return cmp != 0 ? cmp : a.ItemIndex.CompareTo(b.ItemIndex);
            });
            return events;
        }

        private void EvaluateArrayImpactEffects(
            FxCompiledMeshArray array,
            float elapsedSeconds,
            float hdrVariantBoost,
            float floorLocalY,
            in Matrix4x4 parentWorldMatrix,
            ref Bounds combinedWorldBounds,
            ref bool hasCombinedBounds) {
            ArrayItemImpactSpec impact = array.Spec.ItemImpact;
            if (impact == null || !impact.Enabled || array.ImpactEvents == null || array.ImpactEvents.Length == 0) {
                array.ImpactShockActiveCount = 0;
                return;
            }

            float baseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;

            if (array.ImpactSparkRenderer != null) {
                bool sparksActive = array.ImpactSparkSystem != null && array.ImpactSparkSystem.particleCount > 0;
                array.ImpactSparkRenderer.enabled = sparksActive;
                if (sparksActive) {
                    float sparkHdrMul = impact.HasSparkExplicitColor
                        ? impact.SparkExplicitHdrMultiplier
                        : impact.SparkHdrMultiplier;
                    float sparkHdr = baseHdr * sparkHdrMul * hdrVariantBoost;
                    _sharedMpb.Clear();
                    if (HasPalette) {
                        ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, 1f);
                        Color sparkCol = impact.HasSparkExplicitColor
                            ? impact.SparkExplicitColor
                            : _activePalette.GetRoleColor(impact.SparkColorRole);
                        _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, sparkCol);
                    } else {
                        ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, sparkHdr, 1f);
                        if (impact.HasSparkExplicitColor) {
                            _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, impact.SparkExplicitColor);
                        }
                    }

                    ShaderRecipeRegistry.ApplyChannelsToBlock(_sharedMpb, CurrentChannels);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSoftness, 1.4f);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, 0.2f);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, GetFloorSurfaceWorldY() - FxStudioPaths.ShaderFloorClipEpsilon);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, sparkHdr);
                    array.ImpactSparkRenderer.SetPropertyBlock(_sharedMpb);
                }
            }

            if (impact.SpawnShockwave && array.ImpactShockMesh != null && array.ImpactShockMaterial != null) {
                float shockDur = Mathf.Max(0.04f, impact.ShockwaveDuration);
                float floorSurfaceWorldY = GetFloorSurfaceWorldY();
                int shockWrite = 0;
                Bounds localShockBounds = array.ImpactShockMesh.bounds;
                Bounds shockWorldBounds = default;
                bool hasShockBounds = false;

                float shockHdrMul = impact.HasShockwaveExplicitColor
                    ? impact.ShockwaveExplicitHdrMultiplier
                    : impact.ShockwaveHdrMultiplier;
                float shockHdr = baseHdr * shockHdrMul * hdrVariantBoost;
                ref FxArrayMaterialPropertyFlags sf = ref array.ImpactShockMatFlags;
                if (HasPalette) {
                    Color shockCol = impact.HasShockwaveExplicitColor
                        ? impact.ShockwaveExplicitColor
                        : _activePalette.GetRoleColor(impact.ShockwaveColorRole);
                    ShaderRecipeRegistry.ApplyPaletteToMaterial(array.ImpactShockMaterial, in _activePalette, 1f);
                    if (sf.HasGroundTint) {
                        array.ImpactShockMaterial.SetColor(ShaderRecipeRegistry.PropGroundTint, shockCol);
                    }

                    if (sf.HasMidColor) {
                        array.ImpactShockMaterial.SetColor(ShaderRecipeRegistry.PropMidColor, shockCol);
                    }
                } else {
                    ShaderRecipeRegistry.ApplyNoPaletteToMaterial(array.ImpactShockMaterial, shockHdr, 1f);
                    if (impact.HasShockwaveExplicitColor) {
                        if (sf.HasGroundTint) {
                            array.ImpactShockMaterial.SetColor(ShaderRecipeRegistry.PropGroundTint, impact.ShockwaveExplicitColor);
                        }

                        if (sf.HasMidColor) {
                            array.ImpactShockMaterial.SetColor(ShaderRecipeRegistry.PropMidColor, impact.ShockwaveExplicitColor);
                        }
                    }
                }

                ShaderRecipeRegistry.ApplyChannelsToMaterial(array.ImpactShockMaterial, CurrentChannels);
                if (sf.HasFxTime) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                if (sf.HasShapeType) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropShapeType, 0f);
                if (sf.HasRingRadius) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropRingRadius, 0.90f);
                if (sf.HasRingThickness) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropRingThickness, 0.11f);
                if (sf.HasSoftness) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropSoftness, 0.08f);
                if (sf.HasCullMode) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropCullMode, 0f);
                if (sf.HasFloorWorldY) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
                if (sf.HasHdrIntensity) array.ImpactShockMaterial.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, shockHdr);
                if (!string.IsNullOrEmpty(array.ResolvedImpactShockwaveCustomShaderKey)) {
                    if (sf.HasCustomParams) {
                        array.ImpactShockMaterial.SetVector(ShaderRecipeRegistry.PropCustomParams, impact.ShockwaveCustomParams);
                    }

                    ApplyUserUniformsToMaterial(array.ImpactShockMaterial, array.Spec.Name);
                }

                for (int e = 0; e < array.ImpactEvents.Length; e++) {
                    ArrayItemImpactEvent evt = array.ImpactEvents[e];
                    float age = elapsedSeconds - evt.TimeSeconds;
                    if (age < 0f) {
                        if (_isPreviewBuild && array.ImpactShockPreviewRenderers != null && e < array.ImpactShockPreviewRenderers.Length && array.ImpactShockPreviewRenderers[e] != null) {
                            array.ImpactShockPreviewRenderers[e].enabled = false;
                        }
                        continue;
                    }

                    if (age > shockDur) {
                        if (_isPreviewBuild && array.ImpactShockPreviewRenderers != null && e < array.ImpactShockPreviewRenderers.Length && array.ImpactShockPreviewRenderers[e] != null) {
                            array.ImpactShockPreviewRenderers[e].enabled = false;
                        }
                        continue;
                    }

                    float u = Mathf.Clamp01(age / shockDur);
                    float easeOut = 1f - (1f - u) * (1f - u);
                    float diameter = Mathf.Lerp(impact.ShockwaveStartScale, impact.ShockwaveRadius * 2f, easeOut) * Blueprint.Scale;
                    float alpha = (1f - u * u) * impact.ShockwaveAlpha * _stopFadeAlphaMultiplier;

                    Vector3 ringPos = evt.LocalPos;
                    ringPos.y = Mathf.Max(ringPos.y, floorLocalY) + impact.ShockwaveElevation * Blueprint.Scale;
                    Quaternion ringRot = Quaternion.Euler(0f, (evt.ItemIndex * 47.5f) % 360f, 0f);
                    Vector3 ringScale = new Vector3(Mathf.Max(MinAxisScale, diameter), 1f, Mathf.Max(MinAxisScale, diameter));

                    var packedColor = new Vector4(1f, 1f, 1f, alpha);
                    var packedData = new Vector4(u, 0f, evt.ItemIndex / (float)Mathf.Max(1, array.ImpactEvents.Length - 1), 1f);

                    Matrix4x4 localMat = Matrix4x4.TRS(ringPos, ringRot, ringScale);
                    Matrix4x4 worldMat = parentWorldMatrix * localMat;
                    Bounds elemBounds = TransformLocalBounds(in localShockBounds, in worldMat);
                    if (!hasCombinedBounds) {
                        combinedWorldBounds = elemBounds;
                        hasCombinedBounds = true;
                    } else {
                        combinedWorldBounds.Encapsulate(elemBounds);
                    }

                    if (!hasShockBounds) {
                        shockWorldBounds = elemBounds;
                        hasShockBounds = true;
                    } else {
                        shockWorldBounds.Encapsulate(elemBounds);
                    }

                    if (_isPreviewBuild && array.ImpactShockPreviewRenderers != null && e < array.ImpactShockPreviewRenderers.Length) {
                        Transform st = array.ImpactShockPreviewTransforms[e];
                        MeshRenderer sr = array.ImpactShockPreviewRenderers[e];
                        MaterialPropertyBlock smpb = array.ImpactShockPreviewMpbs[e];

                        st.localPosition = ringPos;
                        st.localRotation = ringRot;
                        st.localScale = ringScale;
                        sr.enabled = true;
                        smpb.Clear();
                        smpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, packedColor);
                        smpb.SetVector(ShaderRecipeRegistry.PropInstanceData, packedData);
                        sr.SetPropertyBlock(smpb);
                    } else if (shockWrite < array.ImpactShockRenderMatrices.Length) {
                        array.ImpactShockLocalMatrices[shockWrite] = localMat;
                        array.ImpactShockRenderMatrices[shockWrite] = worldMat;
                        array.ImpactShockActiveColors[shockWrite] = packedColor;
                        array.ImpactShockActiveData[shockWrite] = packedData;
                        shockWrite++;
                    }
                }

                array.ImpactShockActiveCount = shockWrite;
                array.ImpactShockWorldBounds = hasShockBounds ? shockWorldBounds : new Bounds(RootTransform.position, Vector3.one * 0.1f);
            }

            if (impact.PulseLight && array.ImpactLightPool != null) {
                float lightDur = Mathf.Max(0.02f, impact.LightDuration);
                int slot = 0;
                Color lightCol = impact.HasLightExplicitColor
                    ? impact.LightExplicitColor
                    : (HasPalette ? _activePalette.GetRoleColor(impact.LightColorRole) : Color.white);
                float chargeMul = Mathf.Max(0.05f, 1f + CurrentCharge * array.Spec.ChargeHdrBoost);

                for (int e = array.ImpactEvents.Length - 1; e >= 0 && slot < array.ImpactLightPool.Length; e--) {
                    ArrayItemImpactEvent evt = array.ImpactEvents[e];
                    float age = elapsedSeconds - evt.TimeSeconds;
                    if (age < 0f || age > lightDur) {
                        continue;
                    }

                    Light pt = array.ImpactLightPool[slot++];
                    if (pt == null) {
                        continue;
                    }

                    float inv = 1f - Mathf.Clamp01(age / lightDur);
                    float env = inv * inv;
                    Vector3 pos = evt.LocalPos;
                    pos.y = Mathf.Max(pos.y, floorLocalY) + impact.LightHeightOffset * Blueprint.Scale;
                    pt.transform.localPosition = pos;
                    pt.color = lightCol;
                    pt.intensity = Mathf.Max(0f, impact.LightPeakIntensity * env * chargeMul * _stopFadeAlphaMultiplier);
                    pt.range = impact.LightRange * Blueprint.Scale * _runtimeScale;
                    pt.enabled = pt.intensity > 0.01f;
                }

                for (int l = slot; l < array.ImpactLightPool.Length; l++) {
                    if (array.ImpactLightPool[l] != null) {
                        array.ImpactLightPool[l].enabled = false;
                    }
                }
            }
        }

        public static float ComputeArrayItemStartTime(in TrackArraySpec spec, int staggerIdx, int staggerCount) {
            return TrackArraySpec.ComputeArrayItemStartTime(in spec, staggerIdx, staggerCount);
        }

        public static void EvaluateArrayElementTiming(
            in TrackArraySpec spec,
            float localTime,
            float itemDur,
            float aftermathDur,
            float blueprintScale,
            out float norm,
            out float scaleCurveVal,
            out float alphaCurveVal,
            out float sinkOffsetY) {
            sinkOffsetY = 0f;
            if (!spec.Looping && aftermathDur > 0f && localTime > itemDur) {
                float aftermathU = Mathf.Clamp01((localTime - itemDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = ComputeAftermathFadeAlpha(spec.AlphaCurve, aftermathU);
                if (spec.AftermathSinkIntoGround) {
                    float sinkDepth = Mathf.Max(0.5f, spec.BaseScale3D.y) * blueprintScale * 1.15f;
                    sinkOffsetY = -sinkDepth * (aftermathU * aftermathU);
                }
            } else {
                norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), itemDur) / itemDur
                    : Mathf.Clamp01(localTime / itemDur);
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
            }
        }

        public static void EvaluateArrayElementTransform(
            in TrackArraySpec spec,
            int index,
            int count,
            int layoutIdx,
            int pairCount,
            float itemNormU,
            bool isBilateralLine,
            float norm,
            float localTime,
            float elapsedSeconds,
            float scaleCurveVal,
            float sinkOffsetY,
            float blueprintScale,
            float sizeVariantMul,
            float spinVariantMul,
            uint baseSeed,
            uint trackSalt,
            Vector3 socketOffset,
            float floorLocalY,
            out Vector3 outLocalPos,
            out Quaternion outLocalRot,
            out Vector3 outLocalScale) {
            EvaluateArrayElementTransform(
                in spec,
                index,
                count,
                layoutIdx,
                pairCount,
                itemNormU,
                isBilateralLine,
                norm,
                localTime,
                elapsedSeconds,
                scaleCurveVal,
                sinkOffsetY,
                blueprintScale,
                sizeVariantMul,
                spinVariantMul,
                baseSeed,
                trackSalt,
                socketOffset,
                floorLocalY,
                in DefaultUnitBounds,
                out outLocalPos,
                out outLocalRot,
                out outLocalScale);
        }

        public static int GetItemVariantIndex(
            in TrackArraySpec spec,
            int itemIndex,
            int variantCount,
            uint baseSeed,
            uint trackSalt) {
            if (variantCount <= 1) {
                return 0;
            }

            if (spec.MeshVariantMode == ArrayMeshVariantMode.RoundRobin) {
                int mod = itemIndex % variantCount;
                return mod < 0 ? mod + variantCount : mod;
            }

            uint hash = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(itemIndex + 1) * 7919u) ^ 0x564152u);
            return (int)(hash % (uint)variantCount);
        }

        public static Vector3[] ComputeScatterDiscPositions(
            in TrackArraySpec spec,
            int count,
            uint baseSeed,
            uint trackSalt) {
            int safeCount = Mathf.Max(1, count);
            var positions = new Vector3[safeCount];
            float minR = Mathf.Max(0f, spec.ScatterMinRadius);
            float maxR = Mathf.Max(minR, spec.ScatterMaxRadius);
            float minRSq = minR * minR;
            float maxRSq = maxR * maxR;
            float minSpacing = Mathf.Max(0f, spec.ScatterMinSpacing);
            float minSpacingSq = minSpacing * minSpacing;
            const int MaxAttemptsPerItem = 24;

            uint rng = FxRng.ForkSeed(baseSeed, trackSalt ^ 0x53434154u);
            for (int i = 0; i < safeCount; i++) {
                Vector3 chosen = spec.LayoutCenter;
                bool placed = false;
                int attempts = minSpacingSq > 1e-8f ? MaxAttemptsPerItem : 1;

                for (int a = 0; a < attempts; a++) {
                    float angle = FxRng.NextFloat(ref rng) * (Mathf.PI * 2f);
                    float rSq = Mathf.Lerp(minRSq, maxRSq, FxRng.NextFloat(ref rng));
                    float r = Mathf.Sqrt(Mathf.Max(0f, rSq));
                    Vector3 candidate = spec.LayoutCenter + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);

                    if (minSpacingSq <= 1e-8f || i == 0) {
                        chosen = candidate;
                        placed = true;
                        break;
                    }

                    bool overlaps = false;
                    for (int j = 0; j < i; j++) {
                        Vector3 d = candidate - positions[j];
                        if (d.x * d.x + d.z * d.z < minSpacingSq) {
                            overlaps = true;
                            break;
                        }
                    }

                    chosen = candidate;
                    if (!overlaps) {
                        placed = true;
                        break;
                    }
                }

                if (!placed && minSpacingSq > 1e-8f) {
                    float fallbackAngle = i * GoldenAngleRad;
                    float fallbackR = Mathf.Lerp(minR, maxR, safeCount > 1 ? i / (float)(safeCount - 1) : 0.5f);
                    chosen = spec.LayoutCenter + new Vector3(Mathf.Cos(fallbackAngle) * fallbackR, 0f, Mathf.Sin(fallbackAngle) * fallbackR);
                }

                positions[i] = chosen;
            }

            return positions;
        }

        public static Vector3 EvaluateArrayAftermathRumble(
            in TrackArraySpec spec,
            int index,
            float localTime,
            float itemDur,
            float elapsedSeconds,
            float blueprintScale,
            uint baseSeed,
            uint trackSalt) {
            if (spec.Looping || spec.AftermathRumbleLeadInSeconds <= 1e-5f || spec.AftermathRumbleAmplitudeXZ <= 1e-6f) {
                return Vector3.zero;
            }

            float leadIn = spec.AftermathRumbleLeadInSeconds;
            float rumbleStart = Mathf.Max(0f, itemDur - leadIn);
            if (localTime < rumbleStart || localTime > itemDur) {
                return Vector3.zero;
            }

            float effectiveLead = Mathf.Max(1e-5f, itemDur - rumbleStart);
            float u = Mathf.Clamp01((localTime - rumbleStart) / effectiveLead);
            float amp = spec.AftermathRumbleAmplitudeXZ * u * blueprintScale;
            uint rSeed = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u) ^ 0x52554Du);
            float phaseX = FxRng.NextFloat(ref rSeed) * (Mathf.PI * 2f);
            float phaseZ = FxRng.NextFloat(ref rSeed) * (Mathf.PI * 2f);
            float omega = spec.AftermathRumbleFrequencyHz * (Mathf.PI * 2f);

            return new Vector3(
                Mathf.Sin(elapsedSeconds * omega + phaseX) * amp,
                0f,
                Mathf.Cos(elapsedSeconds * omega * 1.17f + phaseZ) * amp);
        }

        public static void EvaluateArrayElementTransform(
            in TrackArraySpec spec,
            int index,
            int count,
            int layoutIdx,
            int pairCount,
            float itemNormU,
            bool isBilateralLine,
            float norm,
            float localTime,
            float elapsedSeconds,
            float scaleCurveVal,
            float sinkOffsetY,
            float blueprintScale,
            float sizeVariantMul,
            float spinVariantMul,
            uint baseSeed,
            uint trackSalt,
            Vector3 socketOffset,
            float floorLocalY,
            in Bounds localMeshBounds,
            out Vector3 outLocalPos,
            out Quaternion outLocalRot,
            out Vector3 outLocalScale,
            Vector3[] precomputedScatterPositions = null) {
            ComputeArrayLayoutSlot(
                in spec,
                index,
                count,
                layoutIdx,
                pairCount,
                isBilateralLine,
                localTime,
                baseSeed,
                trackSalt,
                out Vector3 layoutPos,
                out Vector3 tangent,
                out float sideSign,
                precomputedScatterPositions);

            Vector3 jitterPos = Vector3.zero;
            Vector3 jitterRot = Vector3.zero;
            Vector3 targetSpreadOffset = Vector3.zero;
            float bezierLatWeight = 0f;
            float bezierLiftScale1 = 1f;
            float bezierLiftScale2 = 0.45f;
            float bezierSwirlAngle = 0f;

            bool usesTargetSpread = spec.HasTargetConverge || spec.MatchBezierLaunchOrientation;
            bool usesBezierParams = (spec.HasTargetConverge && spec.HasBezierConverge) || spec.MatchBezierLaunchOrientation;
            bool needsRng = spec.PerItemJitterPos.sqrMagnitude > 1e-8f ||
                            spec.PerItemJitterRot.sqrMagnitude > 1e-8f ||
                            (usesTargetSpread && spec.TargetConvergeSpreadRadius > 1e-4f) ||
                            usesBezierParams;
            if (needsRng) {
                uint itemState = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u));
                if (spec.PerItemJitterPos.sqrMagnitude > 1e-8f) {
                    jitterPos = new Vector3(
                        FxRng.Range(ref itemState, -spec.PerItemJitterPos.x, spec.PerItemJitterPos.x),
                        FxRng.Range(ref itemState, -spec.PerItemJitterPos.y, spec.PerItemJitterPos.y),
                        FxRng.Range(ref itemState, -spec.PerItemJitterPos.z, spec.PerItemJitterPos.z));
                }

                if (spec.PerItemJitterRot.sqrMagnitude > 1e-8f) {
                    uint rotState = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u) ^ 0x524F54u);
                    jitterRot = new Vector3(
                        FxRng.Range(ref rotState, -spec.PerItemJitterRot.x, spec.PerItemJitterRot.x),
                        FxRng.Range(ref rotState, -spec.PerItemJitterRot.y, spec.PerItemJitterRot.y),
                        FxRng.Range(ref rotState, -spec.PerItemJitterRot.z, spec.PerItemJitterRot.z));
                }

                if (usesTargetSpread && spec.TargetConvergeSpreadRadius > 1e-4f) {
                    float angle = FxRng.NextFloat(ref itemState) * (Mathf.PI * 2f);
                    float rad = Mathf.Sqrt(FxRng.NextFloat(ref itemState)) * spec.TargetConvergeSpreadRadius;
                    targetSpreadOffset = new Vector3(Mathf.Cos(angle) * rad, 0f, Mathf.Sin(angle) * rad);
                }

                if (usesBezierParams) {
                    bezierLatWeight = FxRng.Range(ref itemState, 0.55f, 1.25f) * ((index % 2 == 0) ? 1f : -1f);
                    bezierLiftScale1 = FxRng.Range(ref itemState, 0.65f, 1.25f);
                    bezierLiftScale2 = FxRng.Range(ref itemState, 0.20f, 0.60f);
                    bezierSwirlAngle = FxRng.Range(ref itemState, -0.45f, 0.45f);
                }
            }

            Vector3 startSlotPos = layoutPos + jitterPos;
            ResolveArrayOrientation(
                in spec,
                startSlotPos,
                tangent,
                out Quaternion frameRot,
                out bool isOriented);

            Vector3 effectiveSlotPos = startSlotPos;
            if (spec.HasTargetConverge) {
                Vector3 targetSlotPos = spec.TargetConvergePoint + targetSpreadOffset;
                float convergeT = spec.TargetConvergeCurve != null ? spec.TargetConvergeCurve.Evaluate(norm) : norm;

                if (spec.HasBezierConverge) {
                    EvaluateCubicBezierConverge(
                        in spec,
                        startSlotPos,
                        targetSlotPos,
                        convergeT,
                        bezierLatWeight,
                        bezierLiftScale1,
                        bezierLiftScale2,
                        bezierSwirlAngle,
                        out effectiveSlotPos,
                        out Vector3 bezierTangent);

                    if (spec.TargetConvergeAlignToFlight && bezierTangent.sqrMagnitude > 1e-6f) {
                        Vector3 flightDir = bezierTangent.normalized;
                        Vector3 upRef = Mathf.Abs(Vector3.Dot(flightDir, Vector3.up)) > 0.985f
                            ? Vector3.forward
                            : Vector3.up;
                        frameRot = Quaternion.LookRotation(flightDir, upRef);
                        isOriented = true;
                    }
                } else {
                    Vector3 flightVec = targetSlotPos - startSlotPos;
                    effectiveSlotPos = Vector3.LerpUnclamped(startSlotPos, targetSlotPos, convergeT);

                    if (spec.TargetConvergeAlignToFlight && flightVec.sqrMagnitude > 1e-6f) {
                        Vector3 flightDir = flightVec.normalized;
                        Vector3 upRef = Mathf.Abs(Vector3.Dot(flightDir, Vector3.up)) > 0.985f
                            ? Vector3.forward
                            : Vector3.up;
                        frameRot = Quaternion.LookRotation(flightDir, upRef);
                        isOriented = true;
                    }
                }
            } else if (spec.MatchBezierLaunchOrientation) {
                Vector3 targetSlotPos = spec.TargetConvergePoint + targetSpreadOffset;
                EvaluateCubicBezierConverge(
                    in spec,
                    startSlotPos,
                    targetSlotPos,
                    0.01f,
                    bezierLatWeight,
                    bezierLiftScale1,
                    bezierLiftScale2,
                    bezierSwirlAngle,
                    out _,
                    out Vector3 launchTangent);

                if (launchTangent.sqrMagnitude > 1e-6f) {
                    Vector3 flightDir = launchTangent.normalized;
                    Vector3 upRef = Mathf.Abs(Vector3.Dot(flightDir, Vector3.up)) > 0.985f
                        ? Vector3.forward
                        : Vector3.up;
                    frameRot = Quaternion.LookRotation(flightDir, upRef);
                    isOriented = true;
                }
            }

            Quaternion meshAlignRot = isOriented ? ComputeMeshAlignRotation(in spec) : Quaternion.identity;
            Quaternion layoutRot = frameRot * meshAlignRot;

            Vector3 waveScaleOffset = Vector3.zero;
            Vector3 wavePosOffset = Vector3.zero;
            if (spec.HasPhaseWave) {
                float phaseRad = (elapsedSeconds * spec.PhaseWaveFreq + itemNormU * spec.PhaseWaveSpatialCycles) *
                                 (Mathf.PI * 2f) + spec.PhaseWaveOffsetRad;
                if (spec.PhaseWaveModulateScale) {
                    float wave01 = 0.5f + 0.5f * Mathf.Sin(phaseRad);
                    waveScaleOffset = spec.PhaseWaveAxis * (spec.PhaseWaveAmp * wave01);
                } else {
                    wavePosOffset = spec.PhaseWaveAxis * (spec.PhaseWaveAmp * Mathf.Sin(phaseRad));
                }
            }

            float scaleRamp = spec.PerItemScaleRampCurve != null
                ? Mathf.Max(0.01f, spec.PerItemScaleRampCurve.Evaluate(itemNormU))
                : 1f;

            float sx = spec.ScaleCurveX != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveX.Evaluate(norm)) : 1f;
            float sy = spec.ScaleCurveY != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveY.Evaluate(norm)) : 1f;
            float sz = spec.ScaleCurveZ != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveZ.Evaluate(norm)) : 1f;
            var curveScale3D = new Vector3(sx, sy, sz);

            float rx = spec.RotationCurveX != null ? spec.RotationCurveX.Evaluate(norm) : 0f;
            float ry = spec.RotationCurveY != null ? spec.RotationCurveY.Evaluate(norm) : 0f;
            float rz = spec.RotationCurveZ != null ? spec.RotationCurveZ.Evaluate(norm) : 0f;
            var curveRotEuler = new Vector3(rx, ry, rz);

            Vector3 bilateralRot = isBilateralLine
                ? new Vector3(0f, spec.BilateralOutwardYawDeg * sideSign, spec.BilateralOutwardRollDeg * sideSign)
                : Vector3.zero;

            float pitchTiltDeg = 0f;
            if (spec.HasPerItemPitchTiltRange) {
                uint tiltRng = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u) ^ 0x54494C54u);
                pitchTiltDeg = FxRng.Range(ref tiltRng, spec.PerItemPitchTiltMinDeg, spec.PerItemPitchTiltMaxDeg);
            }

            Quaternion itemBaseRot = layoutRot * Quaternion.Euler(
                spec.LocalRotationEuler +
                spec.PerItemRotationOffset +
                spec.PerItemRotationStep * index +
                jitterRot +
                bilateralRot +
                new Vector3(pitchTiltDeg, 0f, 0f));
            Quaternion animRot = Quaternion.Euler(curveRotEuler + spec.AngularVelocityEuler * (localTime * spinVariantMul));
            outLocalRot = itemBaseRot * animRot;

            float rangeScaleMul = 1f;
            if (spec.HasPerItemScaleRange) {
                uint scaleRng = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u) ^ 0x53434C45u);
                rangeScaleMul = FxRng.Range(ref scaleRng, spec.PerItemScaleMin, spec.PerItemScaleMax);
                if (spec.PerItemHeroEveryN > 0 && (index % spec.PerItemHeroEveryN == 0)) {
                    rangeScaleMul *= spec.PerItemHeroScaleMult;
                }
            }

            Vector3 perItemBaseScale = spec.BaseScale3D * (scaleRamp * rangeScaleMul) + waveScaleOffset;
            perItemBaseScale.x = Mathf.Max(0.01f, perItemBaseScale.x);
            perItemBaseScale.y = Mathf.Max(0.01f, perItemBaseScale.y);
            perItemBaseScale.z = Mathf.Max(0.01f, perItemBaseScale.z);

            float worldScale = blueprintScale * Mathf.Max(MinAxisScale, scaleCurveVal) * sizeVariantMul;
            outLocalScale = Vector3.Scale(perItemBaseScale, curveScale3D) * worldScale;
            outLocalScale.x = Mathf.Max(MinAxisScale, outLocalScale.x);
            outLocalScale.y = Mathf.Max(MinAxisScale, outLocalScale.y);
            outLocalScale.z = Mathf.Max(MinAxisScale, outLocalScale.z);

            float travelT = spec.PerItemTravelCurve != null ? spec.PerItemTravelCurve.Evaluate(norm) : norm;
            Vector3 rawTravel = spec.PerItemTravelOffset * travelT;
            Vector3 travelDelta;
            if (rawTravel.sqrMagnitude <= 1e-10f) {
                travelDelta = Vector3.zero;
            } else {
                switch (spec.PerItemTravelSpace) {
                    case ArrayTravelSpace.ArraySpace:
                        travelDelta = rawTravel;
                        break;
                    case ArrayTravelSpace.ItemLocal:
                        travelDelta = itemBaseRot * rawTravel;
                        break;
                    case ArrayTravelSpace.RadialOutward:
                        travelDelta = ComputeRadialTravelFrame(in spec, startSlotPos) * rawTravel;
                        break;
                    case ArrayTravelSpace.LayoutFrame:
                    default: {
                        Quaternion travelFrameRot = isOriented
                            ? frameRot
                            : ComputeDefaultLayoutTravelFrame(in spec, startSlotPos, tangent, isBilateralLine, sideSign);
                        travelDelta = travelFrameRot * rawTravel;
                        break;
                    }
                }
            }

            Vector3 anchorPos = socketOffset + (spec.LocalOffset + effectiveSlotPos + travelDelta + wavePosOffset) * blueprintScale;
            anchorPos.y += sinkOffsetY;

            if (spec.PivotOffset.sqrMagnitude > 1e-8f) {
                outLocalPos = anchorPos + outLocalRot * Vector3.Scale(-spec.PivotOffset, outLocalScale);
            } else {
                outLocalPos = anchorPos;
            }

            if (spec.SnapToFloor) {
                Matrix4x4 elemMat = Matrix4x4.TRS(outLocalPos, outLocalRot, outLocalScale);
                Bounds transformedBounds = TransformLocalBounds(in localMeshBounds, in elemMat);
                float clearance = (spec.UsePlanarQuad || spec.UseVerticalQuad || spec.Shape == Mesh3DShape.PlanarDisc)
                    ? FxStudioPaths.FloorPlaneAnchorBias
                    : 0.002f;
                float targetMinY = floorLocalY + spec.LocalOffset.y * blueprintScale + clearance + sinkOffsetY;
                outLocalPos.y += targetMinY - transformedBounds.min.y;
            }
        }

        private static bool ShouldApplyPlanarPitchCompensation(in TrackArraySpec spec) {
            if (spec.UseVerticalQuad) {
                return false;
            }

            bool isHorizontalPlanar = spec.UsePlanarQuad || spec.Shape == Mesh3DShape.PlanarDisc;
            bool hasManualPitch = Mathf.Abs(spec.LocalRotationEuler.x) >= 45f ||
                                  Mathf.Abs(spec.PerItemRotationOffset.x) >= 45f;
            return isHorizontalPlanar && !spec.SnapToFloor && !spec.FacePointFlattenY && !hasManualPitch;
        }

        private static void EvaluateCubicBezierConverge(
            in TrackArraySpec spec,
            Vector3 p0,
            Vector3 p3,
            float rawT,
            float latWeight,
            float liftScale1,
            float liftScale2,
            float swirlAngle,
            out Vector3 position,
            out Vector3 tangent) {
            Vector3 delta = p3 - p0;
            Vector3 forward = delta.sqrMagnitude > 1e-6f ? delta.normalized : Vector3.forward;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.985f ? Vector3.forward : Vector3.up;
            Vector3 sideAxis = Vector3.Cross(upRef, forward).normalized;

            Vector3 radialOut = new Vector3(p0.x - spec.LayoutCenter.x, 0f, p0.z - spec.LayoutCenter.z);
            Vector3 lateralDir;
            if (radialOut.sqrMagnitude > 1e-4f) {
                radialOut.Normalize();
                float cosA = Mathf.Cos(swirlAngle);
                float sinA = Mathf.Sin(swirlAngle);
                lateralDir = new Vector3(
                    radialOut.x * cosA - radialOut.z * sinA,
                    0f,
                    radialOut.x * sinA + radialOut.z * cosA);
            } else {
                lateralDir = sideAxis * Mathf.Sign(latWeight);
            }

            float latMag = spec.BezierArcLateralSpread * Mathf.Abs(latWeight);
            Vector3 lateralVec = lateralDir * latMag;

            Vector3 p1 = Vector3.LerpUnclamped(p0, p3, 0.28f) + lateralVec + Vector3.up * (spec.BezierArcVerticalLift * liftScale1);
            Vector3 p2 = Vector3.LerpUnclamped(p0, p3, 0.72f) + lateralVec * 0.42f + Vector3.up * (spec.BezierArcVerticalLift * liftScale2);

            float t = Mathf.Clamp01(rawT);
            float u = 1f - t;
            float uu = u * u;
            float tt = t * t;

            position = (uu * u) * p0 + (3f * uu * t) * p1 + (3f * u * tt) * p2 + (tt * t) * p3;
            tangent = 3f * uu * (p1 - p0) + 6f * u * t * (p2 - p1) + 3f * tt * (p3 - p2);
            if (tangent.sqrMagnitude < 1e-6f) {
                tangent = delta.sqrMagnitude > 1e-6f ? delta : Vector3.forward;
            }
        }

        public static void EvaluatePeakHoldCapTransform(
            in TrackArraySpec spec,
            int index,
            int count,
            int layoutIdx,
            int pairCount,
            float itemNormU,
            bool isBilateralLine,
            float itemDur,
            float aftermathDur,
            float localTime,
            float elapsedSeconds,
            float blueprintScale,
            float sizeVariantMul,
            float spinVariantMul,
            uint baseSeed,
            uint trackSalt,
            Vector3 socketOffset,
            float floorLocalY,
            in Bounds localMeshBounds,
            Vector3 currentElemLocalPos,
            Quaternion currentElemLocalRot,
            Vector3 currentElemLocalScale,
            out Vector3 outCapLocalPos,
            out Quaternion outCapLocalRot,
            out Vector3 outCapLocalScale) {
            Matrix4x4 currMat = Matrix4x4.TRS(currentElemLocalPos, currentElemLocalRot, currentElemLocalScale);
            Bounds currBounds = TransformLocalBounds(in localMeshBounds, in currMat);
            float bestTopY = currBounds.max.y;

            float fallSpeed = Mathf.Max(0f, spec.PeakHoldCapFallSpeed) * blueprintScale;
            if (localTime > 1e-4f) {
                float lookback = fallSpeed > 1e-4f
                    ? Mathf.Min(localTime, Mathf.Clamp(3.0f * blueprintScale / Mathf.Max(0.25f, fallSpeed), 0.25f, 1.8f))
                    : Mathf.Min(localTime, 1.2f);
                const int sampleSteps = 12;

                for (int s = 1; s <= sampleSteps; s++) {
                    float age = lookback * (s / (float)sampleSteps);
                    float pastLocalTime = localTime - age;
                    if (pastLocalTime < 0f) {
                        continue;
                    }

                    float pastElapsed = elapsedSeconds - age;
                    EvaluateArrayElementTiming(
                        in spec,
                        pastLocalTime,
                        itemDur,
                        aftermathDur,
                        blueprintScale,
                        out float pastNorm,
                        out float pastScaleCurveVal,
                        out _,
                        out float pastSinkOffsetY);

                    EvaluateArrayElementTransform(
                        in spec,
                        index,
                        count,
                        layoutIdx,
                        pairCount,
                        itemNormU,
                        isBilateralLine,
                        pastNorm,
                        pastLocalTime,
                        pastElapsed,
                        pastScaleCurveVal,
                        pastSinkOffsetY,
                        blueprintScale,
                        sizeVariantMul,
                        spinVariantMul,
                        baseSeed,
                        trackSalt,
                        socketOffset,
                        floorLocalY,
                        in localMeshBounds,
                        out Vector3 pastPos,
                        out Quaternion pastRot,
                        out Vector3 pastScale);

                    Matrix4x4 pastMat = Matrix4x4.TRS(pastPos, pastRot, pastScale);
                    Bounds pastBounds = TransformLocalBounds(in localMeshBounds, in pastMat);
                    float decayedTopY = pastBounds.max.y - fallSpeed * age;
                    if (decayedTopY > bestTopY) {
                        bestTopY = decayedTopY;
                    }
                }
            }

            float capThickness = Mathf.Max(0.01f, spec.PeakHoldCapThickness) * blueprintScale * sizeVariantMul;
            float capHeightOffset = Mathf.Max(0f, spec.PeakHoldCapHeightOffset) * blueprintScale;
            float capWidthX = Mathf.Max(0.02f, localMeshBounds.size.x * currentElemLocalScale.x);
            float capWidthZ = Mathf.Max(0.02f, localMeshBounds.size.z * currentElemLocalScale.z);

            Vector3 euler = currentElemLocalRot.eulerAngles;
            outCapLocalRot = Quaternion.Euler(0f, euler.y, 0f);
            outCapLocalScale = new Vector3(capWidthX, capThickness, capWidthZ);
            outCapLocalPos = new Vector3(
                currBounds.center.x,
                bestTopY + capHeightOffset + capThickness * 0.5f,
                currBounds.center.z);
        }

        private static void ComputeArrayLayoutSlot(
            in TrackArraySpec spec,
            int index,
            int count,
            int layoutIdx,
            int pairCount,
            bool isBilateralLine,
            float localTime,
            uint baseSeed,
            uint trackSalt,
            out Vector3 pos,
            out Vector3 tangent,
            out float sideSign,
            Vector3[] precomputedScatterPositions = null) {
            sideSign = isBilateralLine ? ((index % 2 == 0) ? -1f : 1f) : 0f;

            switch (spec.LayoutKind) {
                case ArrayLayoutKind.Line: {
                    float u = pairCount > 1 ? layoutIdx / (float)(pairCount - 1) : 0f;
                    pos = Vector3.Lerp(spec.LineStart, spec.LineEnd, u);
                    Vector3 delta = spec.LineEnd - spec.LineStart;
                    tangent = delta.sqrMagnitude > 1e-8f ? delta.normalized : Vector3.forward;
                    if (isBilateralLine) {
                        Vector3 upRef = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.985f
                            ? Vector3.forward
                            : Vector3.up;
                        Vector3 right = Vector3.Cross(upRef, tangent).normalized;
                        pos += right * (sideSign * spec.BilateralHalfWidth);
                    }

                    break;
                }
                case ArrayLayoutKind.Arc: {
                    bool fullCircle = Mathf.Abs(spec.ArcSweepDegrees) >= 359.9f;
                    float arcU = fullCircle
                        ? (index / (float)count)
                        : (count > 1 ? index / (float)(count - 1) : 0f);
                    float deg = spec.ArcStartDegrees + spec.ArcSweepDegrees * arcU;
                    float rad = deg * Mathf.Deg2Rad;
                    float sin = Mathf.Sin(rad);
                    float cos = Mathf.Cos(rad);
                    pos = spec.LayoutCenter + new Vector3(sin * spec.LayoutRadius, 0f, cos * spec.LayoutRadius);
                    float tanSign = spec.ArcSweepDegrees >= 0f ? 1f : -1f;
                    tangent = new Vector3(cos * tanSign, 0f, -sin * tanSign);
                    break;
                }
                case ArrayLayoutKind.Grid: {
                    int cols = Mathf.Max(1, spec.GridCols);
                    int rows = Mathf.Max(1, spec.GridRows);
                    int col = index % cols;
                    int row = index / cols;
                    float ux = cols > 1 ? (col / (float)(cols - 1)) - 0.5f : 0f;
                    float uz = rows > 1 ? (row / (float)(rows - 1)) - 0.5f : 0f;
                    pos = spec.LayoutCenter + new Vector3(ux * spec.GridSizeXZ.x, 0f, uz * spec.GridSizeXZ.y);
                    tangent = Vector3.forward;
                    break;
                }
                case ArrayLayoutKind.CircleRing: {
                    float deg = spec.ArcStartDegrees + (360f * index) / count;
                    float rad = deg * Mathf.Deg2Rad;
                    float sin = Mathf.Sin(rad);
                    float cos = Mathf.Cos(rad);
                    pos = spec.LayoutCenter + new Vector3(sin * spec.LayoutRadius, 0f, cos * spec.LayoutRadius);
                    tangent = new Vector3(cos, 0f, -sin);
                    break;
                }
                case ArrayLayoutKind.AlongSpline: {
                    float baseU = spec.SplineClosed
                        ? (index / (float)count)
                        : (count > 1 ? index / (float)(count - 1) : 0f);
                    float splineU = baseU;
                    if (spec.FlowAlongSplineEnabled) {
                        float deltaU = Mathf.Max(0f, localTime) * spec.FlowAlongSplineSpeed;
                        if (spec.SplineClosed || spec.Looping) {
                            splineU = Mathf.Repeat(baseU + deltaU, 1f);
                        } else if (spec.StaggerDelay > 1e-4f) {
                            float startU = spec.FlowAlongSplineSpeed >= 0f ? 0f : 1f;
                            splineU = Mathf.Clamp01(startU + deltaU);
                        } else {
                            splineU = Mathf.Clamp01(baseU + deltaU);
                        }
                    }

                    Vector3 splinePos = MotionSpec.EvaluateCatmullRom(
                        spec.SplineWaypoints,
                        spec.SplineClosed,
                        splineU,
                        Vector3.forward,
                        out tangent);
                    if (spec.FlowAlongSplineEnabled && spec.FlowAlongSplineSpeed < 0f) {
                        tangent = -tangent;
                    }

                    pos = spec.LayoutCenter + splinePos;
                    break;
                }
                case ArrayLayoutKind.GoldenSpiralShell: {
                    uint layoutRng = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u) ^ 0x51A7F00Du);
                    float frac = count > 1 ? (index + 0.5f) / count : 0.5f;
                    float theta = index * GoldenAngleRad;
                    if (spec.ShellAzimuthJitterRad > 1e-5f) {
                        theta += FxRng.Range(ref layoutRng, -spec.ShellAzimuthJitterRad, spec.ShellAzimuthJitterRad);
                    }

                    float radius = Mathf.Lerp(spec.ShellRadiusMin, spec.ShellRadiusMax, FxRng.NextFloat(ref layoutRng));
                    float y = Mathf.Lerp(spec.ShellHeightMin, spec.ShellHeightMax, frac);
                    if (count > 1 && spec.ShellHeightMax > spec.ShellHeightMin) {
                        float bandHalf = (spec.ShellHeightMax - spec.ShellHeightMin) / (count * 2f);
                        y = Mathf.Clamp(
                            y + FxRng.Range(ref layoutRng, -bandHalf, bandHalf),
                            spec.ShellHeightMin,
                            spec.ShellHeightMax);
                    }

                    float cosT = Mathf.Cos(theta);
                    float sinT = Mathf.Sin(theta);
                    pos = spec.LayoutCenter + new Vector3(cosT * radius, y, sinT * radius);
                    tangent = new Vector3(-sinT, 0f, cosT);
                    break;
                }
                case ArrayLayoutKind.HemisphereShell: {
                    uint layoutRng = FxRng.ForkSeed(baseSeed, trackSalt ^ ((uint)(index + 1) * 7919u) ^ 0x51A7F00Du);
                    float frac = count > 1 ? (index + 0.5f) / count : 0.5f;
                    float minSin = Mathf.Sin(Mathf.Clamp(spec.ShellMinElevationDeg, -89f, 89f) * Mathf.Deg2Rad);
                    float maxSin = Mathf.Sin(Mathf.Clamp(spec.ShellMaxElevationDeg, -89f, 89f) * Mathf.Deg2Rad);
                    float sinElev = Mathf.Lerp(minSin, maxSin, frac);
                    float cosElev = Mathf.Sqrt(Mathf.Max(0f, 1f - sinElev * sinElev));

                    float theta = index * GoldenAngleRad;
                    if (spec.ShellAzimuthJitterRad > 1e-5f) {
                        theta += FxRng.Range(ref layoutRng, -spec.ShellAzimuthJitterRad, spec.ShellAzimuthJitterRad);
                    }

                    float radius = Mathf.Lerp(spec.ShellRadiusMin, spec.ShellRadiusMax, FxRng.NextFloat(ref layoutRng));
                    float cosT = Mathf.Cos(theta);
                    float sinT = Mathf.Sin(theta);
                    var dir = new Vector3(cosT * cosElev, sinElev, sinT * cosElev);
                    pos = spec.LayoutCenter + dir * radius;
                    tangent = new Vector3(-sinT, 0f, cosT);
                    break;
                }
                case ArrayLayoutKind.ConcentricRings: {
                    if (spec.RingRadii == null || spec.RingCounts == null || spec.RingRadii.Length == 0 || spec.RingRadii.Length != spec.RingCounts.Length) {
                        pos = spec.LayoutCenter;
                        tangent = Vector3.forward;
                        break;
                    }

                    int remaining = index;
                    int ringIdx = 0;
                    int ringCount = Mathf.Max(1, spec.RingCounts[0]);
                    for (int r = 0; r < spec.RingRadii.Length; r++) {
                        int rc = Mathf.Max(1, spec.RingCounts[r]);
                        if (remaining < rc || r == spec.RingRadii.Length - 1) {
                            ringIdx = r;
                            ringCount = rc;
                            break;
                        }

                        remaining -= rc;
                    }

                    float ringRadius = spec.RingRadii[ringIdx];
                    float deg = spec.ArcStartDegrees + ringIdx * spec.RingStaggerPerRingDeg + (360f * remaining) / ringCount;
                    float rad = deg * Mathf.Deg2Rad;
                    float sin = Mathf.Sin(rad);
                    float cos = Mathf.Cos(rad);
                    pos = spec.LayoutCenter + new Vector3(sin * ringRadius, 0f, cos * ringRadius);
                    tangent = new Vector3(cos, 0f, -sin);
                    break;
                }
                case ArrayLayoutKind.ScatterDisc: {
                    if (precomputedScatterPositions != null && index >= 0 && index < precomputedScatterPositions.Length) {
                        pos = precomputedScatterPositions[index];
                    } else {
                        Vector3[] generated = ComputeScatterDiscPositions(in spec, count, baseSeed, trackSalt);
                        pos = index >= 0 && index < generated.Length ? generated[index] : spec.LayoutCenter;
                    }

                    Vector3 radial = pos - spec.LayoutCenter;
                    radial.y = 0f;
                    if (radial.sqrMagnitude > 1e-6f) {
                        radial.Normalize();
                        tangent = new Vector3(radial.z, 0f, -radial.x);
                    } else {
                        tangent = Vector3.forward;
                    }

                    break;
                }
                default:
                    throw new FxStudioBuildException($"Unsupported ArrayLayoutKind '{spec.LayoutKind}'.");
            }
        }

        private static Quaternion ComputeMeshAlignRotation(in TrackArraySpec spec) {
            return (spec.SourceMeshAxis == MeshAxis.UpY || ShouldApplyPlanarPitchCompensation(in spec))
                ? Quaternion.Euler(90f, 0f, 0f)
                : Quaternion.identity;
        }

        private static Quaternion ComputeRadialTravelFrame(in TrackArraySpec spec, Vector3 itemPos) {
            Vector3 dir = itemPos - spec.LayoutCenter;
            if (spec.LayoutKind != ArrayLayoutKind.HemisphereShell) {
                dir.y = 0f;
            }

            if (dir.sqrMagnitude <= 1e-6f) {
                return Quaternion.identity;
            }

            Vector3 dirNorm = dir.normalized;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(dirNorm, Vector3.up)) > 0.985f
                ? Vector3.forward
                : Vector3.up;
            return Quaternion.LookRotation(dirNorm, upRef);
        }

        private static Quaternion ComputeDefaultLayoutTravelFrame(
            in TrackArraySpec spec,
            Vector3 itemPos,
            Vector3 tangent,
            bool isBilateralLine,
            float sideSign) {
            switch (spec.LayoutKind) {
                case ArrayLayoutKind.CircleRing:
                case ArrayLayoutKind.ConcentricRings:
                case ArrayLayoutKind.ScatterDisc:
                case ArrayLayoutKind.Arc:
                case ArrayLayoutKind.Grid:
                case ArrayLayoutKind.GoldenSpiralShell:
                case ArrayLayoutKind.HemisphereShell:
                    return ComputeRadialTravelFrame(in spec, itemPos);
                case ArrayLayoutKind.Line: {
                    if (isBilateralLine && Mathf.Abs(sideSign) > 0.5f) {
                        Vector3 tanNorm = tangent.sqrMagnitude > 1e-6f ? tangent.normalized : Vector3.forward;
                        Vector3 upRef = Mathf.Abs(Vector3.Dot(tanNorm, Vector3.up)) > 0.985f
                            ? Vector3.forward
                            : Vector3.up;
                        Vector3 sideDir = Vector3.Cross(upRef, tanNorm).normalized * sideSign;
                        if (sideDir.sqrMagnitude > 1e-6f) {
                            return Quaternion.LookRotation(sideDir, upRef);
                        }
                    }

                    if (tangent.sqrMagnitude > 1e-6f) {
                        Vector3 dirTan = tangent.normalized;
                        Vector3 upRef = Mathf.Abs(Vector3.Dot(dirTan, Vector3.up)) > 0.985f
                            ? Vector3.forward
                            : Vector3.up;
                        return Quaternion.LookRotation(dirTan, upRef);
                    }

                    return Quaternion.identity;
                }
                case ArrayLayoutKind.AlongSpline: {
                    if (tangent.sqrMagnitude > 1e-6f) {
                        Vector3 dirTan = tangent.normalized;
                        Vector3 upRef = Mathf.Abs(Vector3.Dot(dirTan, Vector3.up)) > 0.985f
                            ? Vector3.forward
                            : Vector3.up;
                        return Quaternion.LookRotation(dirTan, upRef);
                    }

                    return Quaternion.identity;
                }
                default:
                    return Quaternion.identity;
            }
        }

        private static void ResolveArrayOrientation(
            in TrackArraySpec spec,
            Vector3 itemPos,
            Vector3 tangent,
            out Quaternion frameRot,
            out bool isOriented) {
            ArrayOrientationMode mode = spec.OrientationMode;
            if (spec.LayoutKind == ArrayLayoutKind.AlongSpline &&
                spec.FlowAlongSplineEnabled &&
                spec.FlowAlignToTangent &&
                mode == ArrayOrientationMode.None) {
                mode = ArrayOrientationMode.AlongTangent;
            }

            switch (mode) {
                case ArrayOrientationMode.None:
                    frameRot = Quaternion.identity;
                    isOriented = false;
                    return;
                case ArrayOrientationMode.AlongTangent: {
                    if (tangent.sqrMagnitude <= 1e-6f) {
                        frameRot = Quaternion.identity;
                        isOriented = false;
                        return;
                    }

                    Vector3 dirTan = tangent.normalized;
                    Vector3 upRef = Mathf.Abs(Vector3.Dot(dirTan, Vector3.up)) > 0.985f
                        ? Vector3.forward
                        : Vector3.up;
                    frameRot = Quaternion.LookRotation(dirTan, upRef);
                    isOriented = true;
                    return;
                }
                case ArrayOrientationMode.FaceOutward: {
                    Vector3 dir = itemPos - spec.LayoutCenter;
                    if (spec.LayoutKind != ArrayLayoutKind.HemisphereShell) {
                        dir.y = 0f;
                    }

                    if (dir.sqrMagnitude <= 1e-6f) {
                        frameRot = Quaternion.identity;
                        isOriented = false;
                        return;
                    }

                    Vector3 dirNorm = dir.normalized;
                    Vector3 upRef = Mathf.Abs(Vector3.Dot(dirNorm, Vector3.up)) > 0.985f
                        ? Vector3.forward
                        : Vector3.up;
                    frameRot = Quaternion.LookRotation(dirNorm, upRef);
                    isOriented = true;
                    return;
                }
                case ArrayOrientationMode.FaceInward: {
                    Vector3 dir = spec.LayoutCenter - itemPos;
                    if (spec.LayoutKind != ArrayLayoutKind.HemisphereShell) {
                        dir.y = 0f;
                    }

                    if (dir.sqrMagnitude <= 1e-6f) {
                        frameRot = Quaternion.identity;
                        isOriented = false;
                        return;
                    }

                    Vector3 dirNorm = dir.normalized;
                    Vector3 upRef = Mathf.Abs(Vector3.Dot(dirNorm, Vector3.up)) > 0.985f
                        ? Vector3.forward
                        : Vector3.up;
                    frameRot = Quaternion.LookRotation(dirNorm, upRef);
                    isOriented = true;
                    return;
                }
                case ArrayOrientationMode.FacePoint: {
                    Vector3 dir = spec.FaceTargetPoint - itemPos;
                    if (spec.FacePointFlattenY) {
                        dir.y = 0f;
                    }

                    if (dir.sqrMagnitude <= 1e-6f) {
                        frameRot = Quaternion.identity;
                        isOriented = false;
                        return;
                    }

                    Vector3 dirNorm = dir.normalized;
                    Vector3 pointUpRef = Mathf.Abs(Vector3.Dot(dirNorm, Vector3.up)) > 0.985f
                        ? Vector3.forward
                        : Vector3.up;
                    frameRot = Quaternion.LookRotation(dirNorm, pointUpRef);
                    isOriented = true;
                    return;
                }
                default:
                    frameRot = Quaternion.identity;
                    isOriented = false;
                    return;
            }
        }

        public static Color EvaluateArrayPerItemColor(
            in TrackArraySpec spec,
            in FxPalette palette,
            float itemNormU,
            out bool usesPerItemColor) {
            if (spec.PerItemColorMode == ArrayPerItemColorMode.Gradient && spec.PerItemColorGradient != null) {
                usesPerItemColor = true;
                return spec.PerItemColorGradient.Evaluate(Mathf.Clamp01(itemNormU));
            }

            if (spec.PerItemColorMode == ArrayPerItemColorMode.PaletteStops &&
                spec.PerItemPaletteStops != null &&
                spec.PerItemPaletteStops.Length > 0) {
                usesPerItemColor = true;
                int len = spec.PerItemPaletteStops.Length;
                if (len == 1) {
                    return palette.GetRoleColor(spec.PerItemPaletteStops[0]);
                }

                float scaled = Mathf.Clamp01(itemNormU) * (len - 1);
                int idx0 = Mathf.Min(len - 2, Mathf.FloorToInt(scaled));
                float t = scaled - idx0;
                Color c0 = palette.GetRoleColor(spec.PerItemPaletteStops[idx0]);
                Color c1 = palette.GetRoleColor(spec.PerItemPaletteStops[idx0 + 1]);
                return Color.Lerp(c0, c1, t);
            }

            usesPerItemColor = false;
            return Color.white;
        }

        private static Bounds TransformLocalBounds(in Bounds localBounds, in Matrix4x4 matrix) {
            Vector3 center = matrix.MultiplyPoint3x4(localBounds.center);
            Vector3 extents = localBounds.extents;

            Vector3 axisX = new Vector3(matrix.m00, matrix.m10, matrix.m20) * extents.x;
            Vector3 axisY = new Vector3(matrix.m01, matrix.m11, matrix.m21) * extents.y;
            Vector3 axisZ = new Vector3(matrix.m02, matrix.m12, matrix.m22) * extents.z;

            Vector3 worldExtents = new Vector3(
                Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
                Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
                Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z));

            return new Bounds(center, worldExtents * 2f);
        }
    }
}
