using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Runtime;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Editor.Staging {
    public readonly struct UnsupportedOverdrawShaderEntry {
        public string RendererName { get; }
        public string ShaderName { get; }
        public bool IsParticleEmitter { get; }
        public int TrackIndex { get; }

        public UnsupportedOverdrawShaderEntry(
            string rendererName,
            string shaderName,
            bool isParticleEmitter,
            int trackIndex) {
            RendererName = rendererName ?? string.Empty;
            ShaderName = shaderName ?? string.Empty;
            IsParticleEmitter = isParticleEmitter;
            TrackIndex = trackIndex;
        }
    }

    public readonly struct BeautyVisibilityMeasurement {
        public int ChangedPixelCount { get; }
        public int TotalPixelCount { get; }
        public float ChangedPixelRatio { get; }
        public float MaxColorDelta { get; }

        public BeautyVisibilityMeasurement(
            int changedPixelCount,
            int totalPixelCount,
            float maxColorDelta) {
            ChangedPixelCount = changedPixelCount;
            TotalPixelCount = totalPixelCount;
            ChangedPixelRatio = totalPixelCount > 0 ? changedPixelCount / (float)totalPixelCount : 0f;
            MaxColorDelta = maxColorDelta;
        }
    }

    public readonly struct BeautyColorMetricsMeasurement {
        public int ChangedPixelCount { get; }
        public int BodyPixelCount { get; }
        public int TotalPixelCount { get; }
        public float ChangedPixelRatio { get; }
        public float MaxColorDelta { get; }
        public float MeanSaturation { get; }
        public float BlowoutWhiteRatio { get; }
        public float MeanLuminanceContrastDelta { get; }
        public float MeanLuminance { get; }
        public float PeakLuminance { get; }

        public BeautyColorMetricsMeasurement(
            int changedPixelCount,
            int bodyPixelCount,
            int totalPixelCount,
            float maxColorDelta,
            float meanSaturation,
            float blowoutWhiteRatio,
            float meanLuminanceContrastDelta)
            : this(
                changedPixelCount,
                bodyPixelCount,
                totalPixelCount,
                maxColorDelta,
                meanSaturation,
                blowoutWhiteRatio,
                meanLuminanceContrastDelta,
                0f,
                0f) {
        }

        public BeautyColorMetricsMeasurement(
            int changedPixelCount,
            int bodyPixelCount,
            int totalPixelCount,
            float maxColorDelta,
            float meanSaturation,
            float blowoutWhiteRatio,
            float meanLuminanceContrastDelta,
            float meanLuminance,
            float peakLuminance) {
            ChangedPixelCount = changedPixelCount;
            BodyPixelCount = bodyPixelCount;
            TotalPixelCount = totalPixelCount;
            ChangedPixelRatio = totalPixelCount > 0 ? changedPixelCount / (float)totalPixelCount : 0f;
            MaxColorDelta = maxColorDelta;
            MeanSaturation = meanSaturation;
            BlowoutWhiteRatio = blowoutWhiteRatio;
            MeanLuminanceContrastDelta = meanLuminanceContrastDelta;
            MeanLuminance = meanLuminance;
            PeakLuminance = peakLuminance;
        }
    }

    public readonly struct AoeFootprintMeasurement {
        public int ActivePixelCount { get; }
        public int TotalPixelCount { get; }
        public Vector2 CentroidXZ { get; }
        public float CentroidOffsetFromOrigin { get; }
        public float MaxRadius { get; }
        public float QuadrantWeightNE { get; }
        public float QuadrantWeightNW { get; }
        public float QuadrantWeightSE { get; }
        public float QuadrantWeightSW { get; }
        public float QuadrantSymmetryRatio { get; }
        public float NegativeXSeamRatio { get; }
        public float[] RadialProfile8 { get; }

        public AoeFootprintMeasurement(
            int activePixelCount,
            int totalPixelCount,
            Vector2 centroidXZ,
            float centroidOffsetFromOrigin,
            float maxRadius,
            float qNe,
            float qNw,
            float qSe,
            float qSw,
            float symmetryRatio)
            : this(
                activePixelCount,
                totalPixelCount,
                centroidXZ,
                centroidOffsetFromOrigin,
                maxRadius,
                qNe,
                qNw,
                qSe,
                qSw,
                symmetryRatio,
                0f,
                null) {
        }

        public AoeFootprintMeasurement(
            int activePixelCount,
            int totalPixelCount,
            Vector2 centroidXZ,
            float centroidOffsetFromOrigin,
            float maxRadius,
            float qNe,
            float qNw,
            float qSe,
            float qSw,
            float symmetryRatio,
            float negativeXSeamRatio,
            float[] radialProfile8) {
            ActivePixelCount = activePixelCount;
            TotalPixelCount = totalPixelCount;
            CentroidXZ = centroidXZ;
            CentroidOffsetFromOrigin = centroidOffsetFromOrigin;
            MaxRadius = maxRadius;
            QuadrantWeightNE = qNe;
            QuadrantWeightNW = qNw;
            QuadrantWeightSE = qSe;
            QuadrantWeightSW = qSw;
            QuadrantSymmetryRatio = symmetryRatio;
            NegativeXSeamRatio = negativeXSeamRatio;
            RadialProfile8 = radialProfile8;
        }
    }

    public readonly struct DecalSilhouetteMeasurement {
        public static readonly DecalSilhouetteMeasurement Empty = new DecalSilhouetteMeasurement(
            0,
            0,
            0f,
            0f,
            0f,
            0f,
            0f,
            0f,
            0f,
            null,
            "Empty");

        public int ActivePixelCount { get; }
        public int RadialPeakCount { get; }
        public float OuterRingRatio { get; }
        public float AngularFillRatio { get; }
        public float AngularUniformity { get; }
        public float MeanDecalLuma { get; }
        public float FloorBaseLuma { get; }
        public float FloorLumaLift { get; }
        public float NegativeXSeamRatio { get; }
        public float[] RadialProfile8 { get; }
        public string SilhouetteKind { get; }

        public DecalSilhouetteMeasurement(
            int activePixelCount,
            int radialPeakCount,
            float outerRingRatio,
            float angularFillRatio,
            float angularUniformity,
            float meanDecalLuma,
            float floorBaseLuma,
            float floorLumaLift,
            float negativeXSeamRatio,
            float[] radialProfile8,
            string silhouetteKind) {
            ActivePixelCount = activePixelCount;
            RadialPeakCount = radialPeakCount;
            OuterRingRatio = outerRingRatio;
            AngularFillRatio = angularFillRatio;
            AngularUniformity = angularUniformity;
            MeanDecalLuma = meanDecalLuma;
            FloorBaseLuma = floorBaseLuma;
            FloorLumaLift = floorLumaLift;
            NegativeXSeamRatio = negativeXSeamRatio;
            RadialProfile8 = radialProfile8;
            SilhouetteKind = silhouetteKind ?? "Empty";
        }
    }

    public sealed partial class IsoStagingRig {
        private const int MaxSsaaWidth = 3840;
        private const int MaxSsaaHeight = 2160;
        private const int MaxInteractiveViewportPixels = 1280;
        private const float StageFloorY = 0f;
        private const int FootprintPerimeterSamples = 16;
        private const float MicroFxCompactFramingMaxRadius = 2.2f;
        private const float MicroFxMinMeasureDistance = 3.2f;

        private readonly List<UnsupportedOverdrawShaderEntry> _lastUnsupportedOverdrawShaders =
            new List<UnsupportedOverdrawShaderEntry>(8);

        public IReadOnlyList<UnsupportedOverdrawShaderEntry> LastUnsupportedOverdrawShaders => _lastUnsupportedOverdrawShaders;
        public int LastUnsupportedOverdrawShaderCount => _lastUnsupportedOverdrawShaders.Count;

        public void CopyUnsupportedOverdrawShaders(List<UnsupportedOverdrawShaderEntry> destination) {
            if (destination == null) {
                return;
            }

            destination.Clear();
            for (int i = 0; i < _lastUnsupportedOverdrawShaders.Count; i++) {
                destination.Add(_lastUnsupportedOverdrawShaders[i]);
            }
        }

        private readonly struct FootprintFramingData {
            public Vector3 Origin { get; }
            public float OuterRadius { get; }
            public float GroundMinY { get; }
            public float GroundTopY { get; }
            public Bounds CoreBounds { get; }
            public Vector3 FocusWorld { get; }

            public FootprintFramingData(
                Vector3 origin,
                float outerRadius,
                float groundMinY,
                float groundTopY,
                Bounds coreBounds,
                Vector3 focusWorld) {
                Origin = origin;
                OuterRadius = outerRadius;
                GroundMinY = groundMinY;
                GroundTopY = groundTopY;
                CoreBounds = coreBounds;
                FocusWorld = focusWorld;
            }
        }

        public void ApplyLightingPreset(StageLightingPreset preset) {
            EnsureNotDisposed();
            _requestedLighting = preset;
            preset = preset == StageLightingPreset.Auto ? ResolveAutoLighting() : preset;
            _activeLighting = preset;
            StageLightingSettings s = _profile.GetLightingSettings(preset);

            if (_camera != null) {
                _camera.backgroundColor = s.BackgroundColor;
            }

            if (_floorMaterial != null) {
                _floorMaterial.SetColor(PropBaseColor, s.FloorBaseColor);
                _floorMaterial.SetColor(PropEdgeFadeColor, s.BackgroundColor);
                _floorMaterial.SetColor(PropGridColor, s.FloorGridColor);
                _floorMaterial.SetColor(PropSubGridColor, s.FloorSubGridColor);
                _floorMaterial.SetColor(PropAxisColor, s.FloorAxisColor);
                _floorMaterial.SetColor(PropRingColor, s.FloorRingColor);
                _floorMaterial.SetFloat(PropFadeRadius, _profile.FloorSizeMeters * 0.48f);
                _floorMaterial.SetFloat(PropFloorReflectivity, Mathf.Clamp(s.FloorReflectivity, 0f, 0.60f));
                _floorMaterial.SetFloat(PropFloorSmoothness, Mathf.Max(0.05f, s.FloorSmoothness));
                _floorMaterial.SetFloat(PropGridOpacity, s.FloorGridOpacity);
                _floorMaterial.SetFloat(PropFloorStonePattern, Mathf.Clamp01(s.FloorStonePattern));
                _floorMaterial.SetFloat(PropReceiveShadows, s.ReceiveRealtimeShadows ? 1f : 0f);
                _floorMaterial.SetFloat(PropArenaCircleRadius, s.ArenaCircleRadius);
            }

            if (_floorRenderer != null) {
                _floorRenderer.receiveShadows = s.ReceiveRealtimeShadows;
            }

            SetDummyBodyReceiveShadows(s.ReceiveRealtimeShadows);

            _baseVignetteIntensity = s.VignetteIntensity;

            float darkScalar = s.KeyLightIntensity < 0.55f
                ? Mathf.Clamp01(0.32f + s.KeyLightIntensity * 0.7f)
                : 1f;
            if (_casterMaterial != null) {
                _casterMaterial.SetColor(PropBaseColor, _profile.CasterMatteColor * darkScalar);
                Color shadowTint = Color.Lerp(_profile.CasterMatteColor * 0.44f * darkScalar, s.AmbientLightColor, 0.55f);
                _casterMaterial.SetColor(PropShadowTint, shadowTint);
            }

            if (_targetMaterial != null) {
                _targetMaterial.SetColor(PropBaseColor, _profile.TargetMatteColor * darkScalar);
                Color shadowTint = Color.Lerp(_profile.TargetMatteColor * 0.44f * darkScalar, s.AmbientLightColor, 0.55f);
                _targetMaterial.SetColor(PropShadowTint, shadowTint);
            }

            if (_keyLight != null) {
                _keyLight.color = s.KeyLightColor;
                _keyLight.intensity = s.KeyLightIntensity;
                _keyLight.transform.rotation = Quaternion.Euler(s.KeyLightEuler);
                _keyLight.shadows = s.ReceiveRealtimeShadows ? LightShadows.Soft : LightShadows.None;
                _keyLight.shadowStrength = 0.78f;
                _keyLight.shadowBias = 0.04f;
                _keyLight.shadowNormalBias = 0.35f;
            }

            if (_fillLight != null) {
                _fillLight.color = s.FillLightColor;
                _fillLight.intensity = s.FillLightIntensity;
            }

            PushAmbientSettings(s);

#if FXSTUDIO_HAS_URP
            bool enablePost = _profile.EnablePostProcessing;
            if (_postVolume != null) {
                _postVolume.enabled = false;
            }

            if (_tonemappingEffect != null) {
                _tonemappingEffect.active = enablePost && _profile.EnableAcesTonemapping;
                _tonemappingEffect.mode.Override(TonemappingMode.ACES);
            }

            if (_bloomEffect != null) {
                bool enableBloom = enablePost && _profile.EnableBloom;
                _baseBloomIntensity = enableBloom ? Mathf.Clamp(s.BloomIntensity, 0f, 1.15f) : 0f;
                _baseBloomThreshold = Mathf.Max(s.BloomThreshold, 0.35f);
                _bloomEffect.active = enableBloom;
                _bloomEffect.intensity.Override(_baseBloomIntensity);
                _bloomEffect.threshold.Override(_baseBloomThreshold);
                float scatter = s.BloomScatter > 0.001f
                    ? Mathf.Clamp(s.BloomScatter, 0.20f, 0.85f)
                    : Mathf.Clamp(_profile.DefaultBloomScatter, 0.20f, 0.85f);
                _bloomEffect.scatter.Override(scatter);
                _bloomEffect.highQualityFiltering.Override(!_interactivePreviewMode);
            } else {
                _baseBloomIntensity = 0f;
                _baseBloomThreshold = Mathf.Max(s.BloomThreshold, 0.35f);
            }

            if (_vignetteEffect != null) {
                _vignetteEffect.intensity.Override(_baseVignetteIntensity);
            }

            if (_urpCamData != null) {
                _urpCamData.renderPostProcessing = HasAnyActivePostEffect();
            }
#endif
            ApplyDynamicBloomToVolume(0f, null);
            UpdateCinematicFloorLights();
        }

        private void PushAmbientSettings(in StageLightingSettings s) {
            if (!_savedAmbientState) {
                _prevAmbientMode = RenderSettings.ambientMode;
                _prevAmbientSkyColor = RenderSettings.ambientSkyColor;
                _prevAmbientEquatorColor = RenderSettings.ambientEquatorColor;
                _prevAmbientGroundColor = RenderSettings.ambientGroundColor;
                _prevAmbientLight = RenderSettings.ambientLight;
                _savedAmbientState = true;
            }

            Color sky = s.AmbientSkyColor.a > 0.001f
                ? s.AmbientSkyColor
                : Color.Lerp(s.AmbientLightColor, s.FillLightColor, 0.35f);
            Color ground = s.AmbientGroundColor.a > 0.001f
                ? s.AmbientGroundColor
                : s.AmbientLightColor * 0.45f;
            Color equator = Color.Lerp(ground, sky, 0.45f);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientLight = s.AmbientLightColor;
        }

        private void RestoreAmbientSettings() {
            if (!_savedAmbientState) {
                return;
            }

            RenderSettings.ambientMode = _prevAmbientMode;
            RenderSettings.ambientSkyColor = _prevAmbientSkyColor;
            RenderSettings.ambientEquatorColor = _prevAmbientEquatorColor;
            RenderSettings.ambientGroundColor = _prevAmbientGroundColor;
            RenderSettings.ambientLight = _prevAmbientLight;
            _savedAmbientState = false;
        }

        private void SetDummyBodyReceiveShadows(bool receiveShadows) {
            if (_dummyRig == null) {
                return;
            }

            for (int i = 0; i < _dummyRig.CasterRenderers.Count; i++) {
                if (_dummyRig.CasterRenderers[i] != null) {
                    _dummyRig.CasterRenderers[i].receiveShadows = receiveShadows;
                }
            }

            for (int i = 0; i < _dummyRig.TargetRenderers.Count; i++) {
                if (_dummyRig.TargetRenderers[i] != null) {
                    _dummyRig.TargetRenderers[i].receiveShadows = receiveShadows;
                }
            }

            for (int i = 0; i < _dummyRig.RingTargetRenderers.Count; i++) {
                if (_dummyRig.RingTargetRenderers[i] != null) {
                    _dummyRig.RingTargetRenderers[i].receiveShadows = receiveShadows;
                }
            }
        }

        private bool HasAnyActivePostEffect() {
#if FXSTUDIO_HAS_URP
            if (!_profile.EnablePostProcessing) {
                return false;
            }

            bool hasBloom = _bloomEffect != null && _bloomEffect.active && _bloomEffect.intensity.value > 0.001f;
            bool hasVignette = _vignetteEffect != null && _vignetteEffect.active && _vignetteEffect.intensity.value > 0.001f;
            bool hasOpticalPunch = _hasCachedOpticalPunch || IsoFxOpticalPunchState.HasActiveEffect;
            bool hasChromatic = _chromaticAberrationEffect != null && _chromaticAberrationEffect.active && _chromaticAberrationEffect.intensity.value > 0.001f;
            bool hasExposure = _colorAdjustmentsEffect != null && _colorAdjustmentsEffect.active && Mathf.Abs(_colorAdjustmentsEffect.postExposure.value) > 0.001f;
            bool hasTonemap = _tonemappingEffect != null && _tonemappingEffect.active;
            return hasBloom || hasVignette || hasOpticalPunch || hasChromatic || hasExposure || hasTonemap;
#else
            return false;
#endif
        }

        internal StageLightingPreset ResolveAutoLighting() {
            if (_mountedFx == null) {
                return StageLightingPreset.NeutralStudio;
            }

            FxMeta meta = _mountedFx.Blueprint.Meta;
            switch (meta.PreviewStage) {
                case FxPreviewStage.NeutralStudio:
                    return StageLightingPreset.NeutralStudio;
                case FxPreviewStage.DarkDungeon:
                    return StageLightingPreset.DarkDungeon;
                case FxPreviewStage.BrightDaylight:
                    return StageLightingPreset.BrightDaylight;
                case FxPreviewStage.CinematicArena:
                    return StageLightingPreset.CinematicArena;
                case FxPreviewStage.VoidShowcase:
                    return StageLightingPreset.VoidShowcase;
                case FxPreviewStage.StylizedGlow:
                    return StageLightingPreset.StylizedGlow;
                case FxPreviewStage.MatteStoneArena:
                    return StageLightingPreset.MatteStoneArena;
                default:
                    return (meta.BudgetTier == FxBudgetTier.Showcase || meta.BudgetTier == FxBudgetTier.HeavyBoss)
                        ? StageLightingPreset.CinematicArena
                        : StageLightingPreset.NeutralStudio;
            }
        }

        public FxSweepBoundsResult ComputeSweepBounds(
            uint seed = 0u,
            bool enableActPlayback = true,
            bool includeDummyRig = true) {
            EnsureNotDisposed();
            uint resolvedSeed = seed == 0u ? _lastEvaluatedSeed : seed;
            if (resolvedSeed == 0u) {
                resolvedSeed = 1234u;
            }

            bool showCaster = _dummyRig != null && _dummyRig.CasterRoot != null && _dummyRig.CasterRoot.gameObject.activeSelf;
            bool showTarget = _dummyRig != null && _dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf;
            bool showTargetRing = _dummyRig != null && _dummyRig.TargetRingRoot != null && _dummyRig.TargetRingRoot.gameObject.activeSelf;
            float variantScale = _mountedFx != null ? _mountedFx.VariantScale : 1f;
            float dummyDist = _profile.ActiveDummyDistance;

            if (_sweepCacheValid &&
                ReferenceEquals(_sweepCacheInstance, _mountedFx) &&
                _sweepCacheSeed == resolvedSeed &&
                _sweepCacheEnableAct == enableActPlayback &&
                _sweepCacheIncludeDummies == includeDummyRig &&
                _sweepCacheShowCaster == showCaster &&
                _sweepCacheShowTarget == showTarget &&
                _sweepCacheShowTargetRing == showTargetRing &&
                Mathf.Abs(_sweepCacheFacingYaw - _fxFacingYawDegrees) <= 1e-4f &&
                Mathf.Abs(_sweepCacheDummyDistance - dummyDist) <= 1e-4f &&
                Mathf.Abs(_sweepCacheVariantScale - variantScale) <= 1e-4f) {
                return _sweepCacheResult;
            }

            if (_mountedFx == null) {
                Bounds emptyBounds = new Bounds(_profile.FocusOffset, new Vector3(2.4f, 1.8f, 2.4f));
                return new FxSweepBoundsResult(false, emptyBounds, _profile.FocusOffset, 1.2f);
            }

            float savedWallTime = _lastEvaluatedWallTime;
            uint savedSeed = _lastEvaluatedSeed;
            bool savedAct = _lastEvaluatedActPlayback;

            FxMeta meta = _mountedFx.Blueprint.Meta;
            ResolveAnchorTransform(meta.AnchorMode, out Vector3 mountOrigin, out _);
            float totalDuration = Mathf.Max(0.05f, _mountedFx.EffectiveTotalDuration);
            ActCueSpec activeCue = _mountedFx.Blueprint.ActCues.Count > 0 ? _mountedFx.Blueprint.ActCues[0] : null;
            if (enableActPlayback && !meta.IsLooping && activeCue != null) {
                float actEnd = activeCue.GetTotalTimelineEndTime();
                if (actEnd > totalDuration) {
                    totalDuration = actEnd;
                }
            }

            var sampleTimes = new List<float>(24);
            const int uniformSamples = 15;
            for (int i = 0; i < uniformSamples; i++) {
                sampleTimes.Add((i / (float)(uniformSamples - 1)) * totalDuration);
            }

            if (activeCue != null) {
                for (int h = 0; h < activeCue.TotalHitCount; h++) {
                    ActHitEventSpec hitEvent = activeCue.GetChronologicalHitEvent(h);
                    if (hitEvent.Timestamp > 0.005f) {
                        float hitT = Mathf.Clamp(hitEvent.Timestamp, 0f, totalDuration);
                        sampleTimes.Add(hitT);
                        sampleTimes.Add(Mathf.Min(totalDuration, hitT + 0.05f));
                        if (h == 0) {
                            sampleTimes.Add(Mathf.Min(totalDuration, hitT + 0.15f));
                        }
                    }
                }
            }

            sampleTimes.Sort();

            bool hasBounds = false;
            Bounds combined = default;
            bool hasHeroBounds = false;
            Bounds heroCombined = default;
            _sweepParticlePositions.Clear();
            _sweepHeroMaxYSamples.Clear();
            var snap = new FxFrameSnapshot();

            try {
                EvaluateAtTime(sampleTimes[0], resolvedSeed, enableActPlayback, snap);
                float firstWeight = sampleTimes.Count > 1 ? Mathf.Max(0.01f, sampleTimes[1] - sampleTimes[0]) : totalDuration;
                AccumulateSweepSnapshot(snap, firstWeight, ref hasBounds, ref combined, ref hasHeroBounds, ref heroCombined);

                float prevT = sampleTimes[0];
                for (int i = 1; i < sampleTimes.Count; i++) {
                    float currT = sampleTimes[i];
                    float deltaT = currT - prevT;
                    if (deltaT <= 1e-5f) {
                        continue;
                    }

                    AdvancePlaybackIncremental(deltaT, currT, resolvedSeed, enableActPlayback, snap);
                    prevT = currT;
                    AccumulateSweepSnapshot(snap, deltaT, ref hasBounds, ref combined, ref hasHeroBounds, ref heroCombined);
                }
            } finally {
                EvaluateAtTime(savedWallTime, savedSeed, savedAct, outSnapshot: null);
            }

            if (hasHeroBounds && _profile.AutoFrameAllowVerticalSkyPierce && _sweepHeroMaxYSamples.Count >= 3) {
                float p85HeroMaxY = ComputeDurationWeightedPercentileY(_sweepHeroMaxYSamples, 0.80f);
                Vector3 hMin = heroCombined.min;
                Vector3 hMax = heroCombined.max;
                if (hMax.y > p85HeroMaxY) {
                    hMax.y = Mathf.Max(hMin.y + 0.5f, p85HeroMaxY);
                    heroCombined.SetMinMax(hMin, hMax);
                }
            }

            float hintPad = Mathf.Clamp(meta.BoundsHintRadius * 0.75f, 0.65f, 8.0f);
            float explicitHeightHint = meta.BudgetOverrides.MaxHeightY > 0f
                ? Mathf.Clamp(meta.BudgetOverrides.MaxHeightY * 0.85f, 0.70f, 16.0f)
                : 0.70f;
            Bounds hintBounds = new Bounds(
                new Vector3(mountOrigin.x, explicitHeightHint * 0.5f, mountOrigin.z),
                new Vector3(hintPad * 2f, explicitHeightHint, hintPad * 2f));
            if (!hasBounds) {
                combined = hintBounds;
                hasBounds = true;
            } else {
                combined.Encapsulate(hintBounds);
            }

            Bounds framingCombined = hasHeroBounds ? heroCombined : hintBounds;
            if (hasHeroBounds) {
                framingCombined.Encapsulate(hintBounds);
            }

            if (TryBuildClampedP90ParticleBounds(mountOrigin, meta, variantScale, hasHeroBounds, heroCombined, out Bounds p90Bounds)) {
                framingCombined.Encapsulate(p90Bounds);
            }

            Vector3 fMin = framingCombined.min;
            Vector3 fMax = framingCombined.max;
            fMin.y = Mathf.Max(fMin.y, StageFloorY - 0.05f);
            if (fMax.y < fMin.y + 0.5f) {
                fMax.y = fMin.y + 0.5f;
            }

            framingCombined.SetMinMax(fMin, fMax);

            EncapsulateDummyBounds(ref combined, includeDummyRig, showCaster, showTarget);
            EncapsulateDummyBounds(ref framingCombined, includeDummyRig, showCaster, showTarget);

            Vector3 center = framingCombined.center;
            float clampedFocusY = Mathf.Clamp(
                center.y,
                0.45f,
                Mathf.Max(1.05f, framingCombined.min.y + framingCombined.size.y * 0.45f));
            Vector3 recommendedFocus = new Vector3(center.x, clampedFocusY, center.z);
            float maxRadial = Mathf.Max(combined.extents.x, combined.extents.z);

            _sweepCacheResult = new FxSweepBoundsResult(
                hasBounds,
                combined,
                recommendedFocus,
                maxRadial,
                heroCombined,
                hasHeroBounds,
                framingCombined);
            _sweepCacheInstance = _mountedFx;
            _sweepCacheSeed = resolvedSeed;
            _sweepCacheEnableAct = enableActPlayback;
            _sweepCacheIncludeDummies = includeDummyRig;
            _sweepCacheShowCaster = showCaster;
            _sweepCacheShowTarget = showTarget;
            _sweepCacheShowTargetRing = showTargetRing;
            _sweepCacheFacingYaw = _fxFacingYawDegrees;
            _sweepCacheDummyDistance = dummyDist;
            _sweepCacheVariantScale = variantScale;
            _sweepCacheValid = true;
            return _sweepCacheResult;
        }

        private void AccumulateSweepSnapshot(
            FxFrameSnapshot snap,
            float durationWeight,
            ref bool hasBounds,
            ref Bounds combined,
            ref bool hasHeroBounds,
            ref Bounds heroCombined) {
            if (snap.HasValidBounds && IsFiniteBounds(snap.WorldBounds)) {
                if (!hasBounds) {
                    combined = snap.WorldBounds;
                    hasBounds = true;
                } else {
                    combined.Encapsulate(snap.WorldBounds);
                }
            }

            if (snap.HasHeroGeometryBounds && IsFiniteBounds(snap.HeroGeometryBounds)) {
                if (!hasHeroBounds) {
                    heroCombined = snap.HeroGeometryBounds;
                    hasHeroBounds = true;
                } else {
                    heroCombined.Encapsulate(snap.HeroGeometryBounds);
                }

                if (durationWeight > 0f) {
                    _sweepHeroMaxYSamples.Add((snap.HeroGeometryBounds.max.y, durationWeight));
                }
            }

            for (int i = 0; i < snap.ParticlePositions.Count; i++) {
                Vector3 p = snap.ParticlePositions[i];
                if (IsFiniteVec(p)) {
                    _sweepParticlePositions.Add(p);
                }
            }
        }

        private static float ComputeDurationWeightedPercentileY(List<(float MaxY, float Weight)> samples, float percentile01) {
            if (samples.Count == 0) {
                return 0f;
            }

            samples.Sort((a, b) => a.MaxY.CompareTo(b.MaxY));
            float totalWeight = 0f;
            for (int i = 0; i < samples.Count; i++) {
                totalWeight += Mathf.Max(0.0001f, samples[i].Weight);
            }

            float targetWeight = totalWeight * Mathf.Clamp01(percentile01);
            float accum = 0f;
            for (int i = 0; i < samples.Count; i++) {
                accum += Mathf.Max(0.0001f, samples[i].Weight);
                if (accum >= targetWeight) {
                    return samples[i].MaxY;
                }
            }

            return samples[samples.Count - 1].MaxY;
        }

        private bool TryBuildClampedP90ParticleBounds(
            Vector3 mountOrigin,
            in FxMeta meta,
            float variantScale,
            bool hasHeroBounds,
            Bounds heroCombined,
            out Bounds p90Bounds) {
            p90Bounds = default;
            int count = _sweepParticlePositions.Count;
            if (count <= 0) {
                return false;
            }

            _sweepParticleDistSq.Clear();
            for (int i = 0; i < count; i++) {
                Vector3 delta = _sweepParticlePositions[i] - mountOrigin;
                _sweepParticleDistSq.Add(delta.sqrMagnitude);
            }

            _sweepParticleDistSq.Sort();
            int keepCount = Mathf.Clamp(Mathf.CeilToInt(count * 0.90f), 1, count);
            float p90ThresholdSq = _sweepParticleDistSq[keepCount - 1];

            bool hasP90 = false;
            for (int i = 0; i < count; i++) {
                Vector3 p = _sweepParticlePositions[i];
                if ((p - mountOrigin).sqrMagnitude > p90ThresholdSq + 1e-6f) {
                    continue;
                }

                if (!hasP90) {
                    p90Bounds = new Bounds(p, new Vector3(0.1f, 0.1f, 0.1f));
                    hasP90 = true;
                } else {
                    p90Bounds.Encapsulate(p);
                }
            }

            if (!hasP90) {
                return false;
            }

            float safeVarScale = Mathf.Max(0.1f, variantScale);
            float heroRadial = hasHeroBounds
                ? Mathf.Max(
                    Mathf.Max(Mathf.Abs(heroCombined.min.x - mountOrigin.x), Mathf.Abs(heroCombined.max.x - mountOrigin.x)),
                    Mathf.Max(Mathf.Abs(heroCombined.min.z - mountOrigin.z), Mathf.Abs(heroCombined.max.z - mountOrigin.z)))
                : 0f;
            float hintRadial = Mathf.Max(meta.BoundsHintRadius * 1.45f, 3.2f) * safeVarScale;
            float maxParticleRadial = Mathf.Max(heroRadial * 1.25f, hintRadial);

            float heroHeight = hasHeroBounds ? Mathf.Max(0.5f, heroCombined.max.y - mountOrigin.y) : 1.85f;
            float maxParticleVertical = Mathf.Max(
                heroHeight * 1.35f,
                meta.BudgetOverrides.MaxHeightY > 0f ? meta.BudgetOverrides.MaxHeightY : 4.5f,
                3.5f) * safeVarScale;

            Vector3 pMin = p90Bounds.min;
            Vector3 pMax = p90Bounds.max;
            ClampAxisRange(ref pMin.x, ref pMax.x, mountOrigin.x - maxParticleRadial, mountOrigin.x + maxParticleRadial);
            ClampAxisRange(ref pMin.y, ref pMax.y, mountOrigin.y - 0.5f, mountOrigin.y + maxParticleVertical);
            ClampAxisRange(ref pMin.z, ref pMax.z, mountOrigin.z - maxParticleRadial, mountOrigin.z + maxParticleRadial);
            p90Bounds.SetMinMax(pMin, pMax);
            return true;
        }

        public void ComputeAutoFitCamera(
            Quaternion cameraRotation,
            bool isOrthographic,
            float aspectRatio,
            out Vector3 focusWorld,
            out float distance,
            out float orthoHalfHeight,
            uint seed = 0u,
            bool enableActPlayback = true,
            bool includeDummyRig = true,
            float fovOverrideDegrees = 0f) {
            EnsureNotDisposed();
            float safeAspect = Mathf.Clamp(aspectRatio, 0.25f, 4.0f);
            float usableFraction = Mathf.Clamp(1f - _profile.AutoFrameSafetyMargin, 0.50f, 0.95f);
            if (_mountedFx != null && _mountedFx.Blueprint.Meta.PreviewFraming == FxPreviewFraming.CombatCloseup) {
                usableFraction = Mathf.Max(usableFraction, 0.90f);
            }

            FxSweepBoundsResult sweep = ComputeSweepBounds(seed, enableActPlayback, includeDummyRig);
            focusWorld = sweep.RecommendedFocus;

            Bounds b = sweep.FramingBounds;
            FootprintFramingData footprint = new FootprintFramingData();
            bool hasFootprintFraming = !isOrthographic &&
                                       TryBuildFootprintFraming(b, includeDummyRig, out footprint);

            if (hasFootprintFraming) {
                focusWorld = footprint.FocusWorld;
            }

            Vector3 camRight = cameraRotation * Vector3.right;
            Vector3 camUp = cameraRotation * Vector3.up;
            Vector3 camForward = cameraRotation * Vector3.forward;

            if (isOrthographic) {
                Vector3 orthoMin = b.min;
                Vector3 orthoMax = b.max;
                orthoMin.y = Mathf.Max(orthoMin.y, StageFloorY - 0.05f);
                focusWorld.y = 0f;
                float maxRx = 0.5f;
                float maxRy = 0.5f;
                for (int c = 0; c < 8; c++) {
                    Vector3 corner = GetBoundsCorner(orthoMin, orthoMax, c);
                    Vector3 delta = corner - focusWorld;
                    float rx = Mathf.Abs(Vector3.Dot(delta, camRight));
                    float ry = Mathf.Abs(Vector3.Dot(delta, camUp));
                    if (rx > maxRx) maxRx = rx;
                    if (ry > maxRy) maxRy = ry;
                }

                float reqOrthoV = maxRy / usableFraction;
                float reqOrthoH = (maxRx / safeAspect) / usableFraction;
                orthoHalfHeight = Mathf.Max(1.5f, Mathf.Max(reqOrthoV, reqOrthoH));
                distance = Mathf.Max(12f, orthoMax.y + 8f);
                return;
            }

            float activeFov = fovOverrideDegrees > 1f
                ? Mathf.Clamp(fovOverrideDegrees, 18f, 75f)
                : _profile.PerspectiveFov;
            float halfFovRad = activeFov * 0.5f * Mathf.Deg2Rad;
            float tanHalfV = Mathf.Max(0.05f, Mathf.Tan(halfFovRad));
            float tanHalfH = tanHalfV * safeAspect;

            float requiredDist = _profile.AutoFrameMinDistance;

            if (hasFootprintFraming) {
                Vector3 coreMin = footprint.CoreBounds.min;
                Vector3 coreMax = footprint.CoreBounds.max;
                for (int c = 0; c < 8; c++) {
                    Vector3 corner = GetBoundsCorner(coreMin, coreMax, c);
                    AccumulateFitDistanceForPoint(
                        corner,
                        focusWorld,
                        camRight,
                        camUp,
                        camForward,
                        tanHalfV,
                        tanHalfH,
                        usableFraction,
                        ref requiredDist);
                }

                Vector3 o = footprint.Origin;
                float r = footprint.OuterRadius;
                for (int i = 0; i < FootprintPerimeterSamples; i++) {
                    float ang = (i / (float)FootprintPerimeterSamples) * (Mathf.PI * 2f);
                    float px = o.x + Mathf.Cos(ang) * r;
                    float pz = o.z + Mathf.Sin(ang) * r;

                    AccumulateFitDistanceForPoint(
                        new Vector3(px, footprint.GroundMinY, pz),
                        focusWorld,
                        camRight,
                        camUp,
                        camForward,
                        tanHalfV,
                        tanHalfH,
                        usableFraction,
                        ref requiredDist);

                    AccumulateFitDistanceForPoint(
                        new Vector3(px, footprint.GroundTopY, pz),
                        focusWorld,
                        camRight,
                        camUp,
                        camForward,
                        tanHalfV,
                        tanHalfH,
                        usableFraction,
                        ref requiredDist);
                }
            } else {
                Bounds fitBounds = ClampAutoRadialBounds(b);
                requiredDist = ComputeBoundsRequiredDistance(
                    fitBounds,
                    focusWorld,
                    camRight,
                    camUp,
                    camForward,
                    tanHalfV,
                    tanHalfH,
                    usableFraction);

                if (includeDummyRig && _mountedFx != null && sweep.HasHeroBounds) {
                    FxMeta meta = _mountedFx.Blueprint.Meta;
                    if ((meta.Category == FxCategory.MeleeSlash || meta.Category == FxCategory.Impact) &&
                        meta.BoundsHintRadius <= 2.6f) {
                        Bounds fxFitBounds = ClampAutoRadialBounds(sweep.HeroBounds);
                        Vector3 fxFocus = sweep.HeroBounds.center;
                        fxFocus.y = Mathf.Clamp(
                            fxFocus.y,
                            0.45f,
                            Mathf.Max(1.05f, sweep.HeroBounds.min.y + sweep.HeroBounds.size.y * 0.45f));
                        float fxOnlyDist = ComputeBoundsRequiredDistance(
                            fxFitBounds,
                            fxFocus,
                            camRight,
                            camUp,
                            camForward,
                            tanHalfV,
                            tanHalfH,
                            usableFraction);
                        requiredDist = Mathf.Min(requiredDist, Mathf.Max(_profile.AutoFrameMinDistance, fxOnlyDist * 1.35f));
                        focusWorld = Vector3.Lerp(focusWorld, fxFocus, 0.65f);
                    }
                }
            }

            distance = Mathf.Clamp(requiredDist, _profile.AutoFrameMinDistance, _profile.AutoFrameMaxDistance);
            orthoHalfHeight = Mathf.Max(1.5f, _profile.OrthoHalfHeight * (distance / Mathf.Max(0.1f, _profile.DefaultCameraDistance)));
        }

        private Bounds ClampAutoRadialBounds(Bounds bounds) {
            if (_mountedFx == null) {
                return bounds;
            }

            FxPreviewFraming framing = _mountedFx.Blueprint.Meta.PreviewFraming;
            if (framing != FxPreviewFraming.Auto && framing != FxPreviewFraming.FullBounds) {
                return bounds;
            }

            Vector3 mountOrigin = FxMountWorldPosition;
            float variantScale = Mathf.Max(0.1f, _mountedFx.VariantScale);
            float radialMult = framing == FxPreviewFraming.FullBounds ? 1.85f : 1.45f;
            float minRadial = framing == FxPreviewFraming.FullBounds ? 4.0f : 3.2f;
            float maxAutoRadial = Mathf.Max(_mountedFx.Blueprint.Meta.BoundsHintRadius * radialMult, minRadial) * variantScale;

            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            ClampAxisRange(ref min.x, ref max.x, mountOrigin.x - maxAutoRadial, mountOrigin.x + maxAutoRadial);
            ClampAxisRange(ref min.z, ref max.z, mountOrigin.z - maxAutoRadial, mountOrigin.z + maxAutoRadial);
            min.y = Mathf.Max(min.y, StageFloorY - 0.05f);

            Bounds clamped = default;
            clamped.SetMinMax(min, max);
            return clamped;
        }

        private static void ClampAxisRange(ref float minVal, ref float maxVal, float clampMin, float clampMax) {
            minVal = Mathf.Clamp(minVal, clampMin, clampMax);
            maxVal = Mathf.Clamp(maxVal, clampMin, clampMax);
            if (maxVal <= minVal) {
                if (minVal > clampMin + 0.1f) {
                    minVal = maxVal - 0.1f;
                } else {
                    maxVal = minVal + 0.1f;
                }
            }
        }

        private float ComputeBoundsRequiredDistance(
            Bounds bounds,
            Vector3 focusWorld,
            Vector3 camRight,
            Vector3 camUp,
            Vector3 camForward,
            float tanHalfV,
            float tanHalfH,
            float usableFraction) {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            min.y = Mathf.Max(min.y, StageFloorY - 0.05f);
            if (_profile.AutoFrameAllowVerticalSkyPierce) {
                float maxVerticalFit = Mathf.Max(2.5f, _profile.AutoFrameMaxVerticalFitHeight);
                if (_mountedFx != null) {
                    FxCategory cat = _mountedFx.Blueprint.Meta.Category;
                    if (cat == FxCategory.GroundAoe || cat == FxCategory.Impact) {
                        maxVerticalFit = Mathf.Min(maxVerticalFit, 3.6f);
                    }
                }

                max.y = Mathf.Min(max.y, focusWorld.y + maxVerticalFit);
                if (max.y < min.y + 0.5f) {
                    max.y = min.y + 0.5f;
                }
            }

            float requiredDist = _profile.AutoFrameMinDistance;
            for (int c = 0; c < 8; c++) {
                Vector3 corner = GetBoundsCorner(min, max, c);
                AccumulateFitDistanceForPoint(
                    corner,
                    focusWorld,
                    camRight,
                    camUp,
                    camForward,
                    tanHalfV,
                    tanHalfH,
                    usableFraction,
                    ref requiredDist);
            }

            return requiredDist;
        }

        private float ResolveCompactMicroFxDistance(float requestedDistance, StagePerspective perspective) {
            if (requestedDistance > 0f || _mountedFx == null || perspective == StagePerspective.TopOrthographic) {
                return requestedDistance;
            }

            FxMeta meta = _mountedFx.Blueprint.Meta;
            if (meta.BoundsHintRadius > MicroFxCompactFramingMaxRadius) {
                return requestedDistance;
            }

            float effectiveRadius = Mathf.Max(0.35f, meta.BoundsHintRadius * Mathf.Max(0.1f, _mountedFx.VariantScale));
            float fovDeg = ResolveEffectivePerspectiveFov(perspective);
            float tanHalfV = Mathf.Max(0.05f, Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad));
            float compactDist = (effectiveRadius * 1.72f) / tanHalfV;
            return Mathf.Clamp(compactDist, MicroFxMinMeasureDistance, _profile.DefaultCameraDistance);
        }

        private static void AccumulateFitDistanceForPoint(
            Vector3 point,
            Vector3 focusWorld,
            Vector3 camRight,
            Vector3 camUp,
            Vector3 camForward,
            float tanHalfV,
            float tanHalfH,
            float usableFraction,
            ref float requiredDist) {
            Vector3 delta = point - focusWorld;
            float rx = Mathf.Abs(Vector3.Dot(delta, camRight));
            float ry = Mathf.Abs(Vector3.Dot(delta, camUp));
            float rz = Vector3.Dot(delta, camForward);

            float distV = (ry / (tanHalfV * usableFraction)) - rz;
            float distH = (rx / (tanHalfH * usableFraction)) - rz;
            float req = Mathf.Max(distV, distH);
            if (req > requiredDist) {
                requiredDist = req;
            }
        }

        private void EncapsulateDummyBounds(ref Bounds combined, bool includeDummyRig, bool showCaster, bool showTarget) {
            if (!includeDummyRig || _dummyRig == null) {
                return;
            }

            if (showCaster && _dummyRig.CasterRoot != null) {
                Vector3 cp = _dummyRig.CasterRoot.position;
                combined.Encapsulate(new Bounds(new Vector3(cp.x, 0.92f, cp.z), new Vector3(0.95f, 1.85f, 0.95f)));
            }

            if (showTarget && _dummyRig.TargetRoot != null) {
                Vector3 tp = _dummyRig.TargetRoot.position;
                combined.Encapsulate(new Bounds(new Vector3(tp.x, 0.92f, tp.z), new Vector3(0.95f, 1.85f, 0.95f)));
            }

            if (_dummyRig.TargetRingRoot != null &&
                _dummyRig.TargetRingRoot.gameObject.activeSelf &&
                _dummyRig.RingTargetRoots != null) {
                for (int i = 0; i < _dummyRig.RingTargetRoots.Count; i++) {
                    Transform rt = _dummyRig.RingTargetRoots[i];
                    if (rt != null) {
                        Vector3 rp = rt.position;
                        combined.Encapsulate(new Bounds(new Vector3(rp.x, 0.92f, rp.z), new Vector3(0.95f, 1.85f, 0.95f)));
                    }
                }
            }
        }

        private bool TryBuildFootprintFraming(
            Bounds sweptBounds,
            bool includeDummyRig,
            out FootprintFramingData framingData) {
            framingData = default;
            if (_mountedFx == null) {
                return false;
            }

            FxMeta meta = _mountedFx.Blueprint.Meta;
            Vector3 o = FxMountWorldPosition;
            float rawHeight = Mathf.Max(0.25f, sweptBounds.max.y - o.y);

            bool explicitCombatCloseup = meta.PreviewFraming == FxPreviewFraming.CombatCloseup;
            bool autoCombatCloseup = meta.PreviewFraming == FxPreviewFraming.Auto &&
                                     (meta.Category == FxCategory.MeleeSlash || meta.Category == FxCategory.Impact) &&
                                     rawHeight <= 3.2f &&
                                     (meta.BudgetTier == FxBudgetTier.Showcase ||
                                      meta.BudgetTier == FxBudgetTier.HeavyBoss ||
                                      meta.BudgetTier == FxBudgetTier.HeroSkill ||
                                      meta.BoundsHintRadius > 2.6f);
            bool isCombatCloseup = explicitCombatCloseup || autoCombatCloseup;

            FxPreviewFraming mode = meta.PreviewFraming;
            if (mode == FxPreviewFraming.Auto) {
                mode = (meta.BudgetTier == FxBudgetTier.Showcase ||
                        meta.BudgetTier == FxBudgetTier.HeavyBoss ||
                        meta.BudgetTier == FxBudgetTier.HeroSkill ||
                        autoCombatCloseup)
                    ? FxPreviewFraming.GroundFootprint
                    : FxPreviewFraming.FullBounds;
            }

            if (mode != FxPreviewFraming.GroundFootprint && mode != FxPreviewFraming.CombatCloseup) {
                return false;
            }

            float variantScale = _mountedFx.VariantScale;
            bool explicitR = meta.PreviewFramingRadius > 0f;
            float r = (explicitR ? meta.PreviewFramingRadius : meta.BoundsHintRadius) * variantScale;

            float sweptHalf = Mathf.Max(
                Mathf.Max(Mathf.Abs(sweptBounds.min.x - o.x), Mathf.Abs(sweptBounds.max.x - o.x)),
                Mathf.Max(Mathf.Abs(sweptBounds.min.z - o.z), Mathf.Abs(sweptBounds.max.z - o.z)));
            if (!explicitR && sweptHalf > r * 1.6f) {
                r = Mathf.Min(sweptHalf, Mathf.Max(r * 2.0f, 9.0f));
            }

            if (isCombatCloseup && !explicitR) {
                r = Mathf.Clamp(r * 0.72f, 2.0f, 3.8f);
            }
            float groundLayerTopRel = Mathf.Clamp(rawHeight, 0.35f, 1.25f);
            float combatCoreTopRel = Mathf.Clamp(rawHeight, 1.85f, 2.75f);
            float coreRadius = Mathf.Clamp(r * 0.55f, 1.20f, 3.20f);

            var coreBounds = new Bounds();
            coreBounds.SetMinMax(
                new Vector3(o.x - coreRadius, o.y - 0.05f, o.z - coreRadius),
                new Vector3(o.x + coreRadius, o.y + combatCoreTopRel, o.z + coreRadius));

            bool showCaster = _dummyRig != null && _dummyRig.CasterRoot != null && _dummyRig.CasterRoot.gameObject.activeSelf;
            bool showTarget = _dummyRig != null && _dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf;
            EncapsulateDummyBounds(ref coreBounds, includeDummyRig, showCaster, showTarget);

            Vector3 framingFocus = new Vector3(o.x, o.y + Mathf.Clamp(combatCoreTopRel * 0.34f, 0.75f, 1.05f), o.z);
            framingData = new FootprintFramingData(
                o,
                r,
                o.y - 0.05f,
                o.y + groundLayerTopRel,
                coreBounds,
                framingFocus);
            return true;
        }

        public Vector3 ResolveActiveFocusOffset(StagePerspective perspective = StagePerspective.TopDownIso) {
            EnsureNotDisposed();
            Vector3 casterPos = _dummyRig != null && _dummyRig.CasterRoot != null
                ? _dummyRig.CasterRoot.position
                : _profile.CasterLocalPosition;
            Vector3 targetPos = _dummyRig != null && _dummyRig.TargetRoot != null
                ? _dummyRig.TargetRoot.position
                : _profile.TargetLocalPosition;
            Vector3 focus = new Vector3(casterPos.x, _profile.FocusOffset.y, casterPos.z);

            if (_mountedFx != null) {
                if (IsProjectileFlightActive) {
                    focus = new Vector3(casterPos.x, 0.95f, casterPos.z);
                } else if (_activePresentation.ResolvedMode == FxPreviewMode.WorldSpace) {
                    focus = new Vector3(casterPos.x, _profile.FocusOffset.y, casterPos.z);
                } else {
                    FxAnchorMode anchorMode = _mountedFx.Blueprint.Meta.AnchorMode;

                    switch (anchorMode) {
                        case FxAnchorMode.TargetFeet:
                        case FxAnchorMode.TargetCenter:
                            focus = new Vector3(targetPos.x, _profile.FocusOffset.y, targetPos.z);
                            break;
                        case FxAnchorMode.CasterToTargetRay: {
                            Vector3 mid = Vector3.Lerp(casterPos, targetPos, 0.5f);
                            focus = new Vector3(mid.x, _profile.FocusOffset.y, mid.z);
                            break;
                        }
                        case FxAnchorMode.OriginGround:
                        case FxAnchorMode.CasterCenter:
                        case FxAnchorMode.CasterWeaponTip: {
                            if (_dummyRig != null && _dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf &&
                                ShouldShowTargetForDefinition(_mountedFx.Blueprint.Meta.Category, _mountedFx.Blueprint)) {
                                Vector3 mid = Vector3.Lerp(casterPos, targetPos, 0.42f);
                                focus = new Vector3(mid.x, _profile.FocusOffset.y, mid.z);
                            }

                            break;
                        }
                    }
                }
            }

            switch (perspective) {
                case StagePerspective.PlayerPOV: {
                    Vector3 forwardDir = (targetPos - casterPos);
                    forwardDir.y = 0f;
                    Vector3 dir = forwardDir.sqrMagnitude > 1e-6f ? forwardDir.normalized : Vector3.forward;
                    Vector3 p = casterPos + dir * 0.8f;
                    return new Vector3(p.x, 1.05f, p.z);
                }
                case StagePerspective.TopOrthographic:
                    return new Vector3(focus.x, 0f, focus.z);
                case StagePerspective.SideElevation:
                    return new Vector3(focus.x, 0.9f, focus.z + (_mountedFx == null ? 0.5f : 0f));
                default:
                    return focus;
            }
        }

        public Quaternion ResolvePerspectiveRotation(StagePerspective perspective) {
            return perspective switch {
                StagePerspective.TopDownIso => Quaternion.Euler(_profile.TopDownIsoPitchDegrees, _profile.TopDownIsoYawDegrees, 0f),
                StagePerspective.EWNS_East => Quaternion.Euler(_profile.EwnsPitchDegrees, -90f, 0f),
                StagePerspective.EWNS_West => Quaternion.Euler(_profile.EwnsPitchDegrees, 90f, 0f),
                StagePerspective.EWNS_North => Quaternion.Euler(_profile.EwnsPitchDegrees, 180f, 0f),
                StagePerspective.EWNS_South => Quaternion.Euler(_profile.EwnsPitchDegrees, 0f, 0f),
                StagePerspective.PlayerPOV => Quaternion.Euler(_profile.PlayerPovPitchDegrees, _fxFacingYawDegrees, 0f),
                StagePerspective.TopOrthographic => Quaternion.Euler(90f, 0f, 0f),
                StagePerspective.SideElevation => Quaternion.Euler(6f, -90f, 0f),
                StagePerspective.CinematicShowcase => Quaternion.Euler(_profile.ShowcasePitchDegrees, _profile.ShowcaseYawDegrees, 0f),
                _ => throw new FxStudioBuildException($"Unsupported StagePerspective '{perspective}'.")
            };
        }

        public float ResolveEffectivePerspectiveFov(StagePerspective perspective) {
            if (_fovOverride > 1f) {
                return Mathf.Clamp(_fovOverride, 18f, 75f);
            }

            if (_profile != null) {
                StageLightingSettings activeSettings = _profile.GetLightingSettings(_activeLighting);
                if (activeSettings.PreferredFov > 1f) {
                    return Mathf.Clamp(activeSettings.PreferredFov, 20f, 68f);
                }
            }

            return perspective == StagePerspective.CinematicShowcase
                ? Mathf.Clamp(_profile.ShowcaseFov, 24f, 68f)
                : Mathf.Clamp(_profile.PerspectiveFov, 20f, 60f);
        }

        public void SetCameraPerspective(
            StagePerspective perspective,
            float distance = -1f,
            Vector3 cameraShakeOffset = default,
            float aspectRatio = 1f,
            bool useAutoFrame = false,
            bool allowShowcaseDynamics = false) {
            EnsureNotDisposed();
            bool isOrtho = perspective == StagePerspective.TopOrthographic;
            Quaternion rot = ResolvePerspectiveRotation(perspective);
            float baseFov = ResolveEffectivePerspectiveFov(perspective);

            Vector3 focus;
            float dist;
            float orthoSize;

            if (useAutoFrame && _mountedFx != null) {
                ComputeAutoFitCamera(
                    rot,
                    isOrtho,
                    aspectRatio,
                    out focus,
                    out dist,
                    out orthoSize,
                    _lastEvaluatedSeed,
                    _lastEvaluatedActPlayback,
                    includeDummyRig: true,
                    fovOverrideDegrees: baseFov);
            } else {
                dist = distance > 0f ? distance : _profile.DefaultCameraDistance;
                focus = ResolveActiveFocusOffset(perspective);
                orthoSize = Mathf.Max(1.5f, _profile.OrthoHalfHeight * (dist / Mathf.Max(0.1f, _profile.DefaultCameraDistance)));
                if (isOrtho) {
                    dist = Mathf.Max(10f, dist);
                }
            }

            float effectiveFov = baseFov;
            Quaternion effectiveRot = rot;
            if (allowShowcaseDynamics &&
                _enableShowcaseCameraDynamics &&
                _lastEvaluatedActPlayback &&
                !isOrtho &&
                _actRig != null) {
                effectiveFov = Mathf.Clamp(baseFov + _actRig.CurrentCameraPunchZoomFovDelta, 18f, 75f);
                effectiveRot = rot * Quaternion.Euler(_actRig.CurrentCameraMicroTiltEuler);
            }

            _camera.orthographic = isOrtho;
            _camera.fieldOfView = effectiveFov;
            _camera.orthographicSize = orthoSize;
            _camera.aspect = Mathf.Clamp(aspectRatio, 0.25f, 4.0f);

            _lastAppliedCameraDistance = dist;
            _lastAppliedFocusWorld = focus;

            Vector3 combinedShake = GetCombinedCameraShakeOffset(cameraShakeOffset);
            Vector3 camPos = focus + (rot * (Vector3.back * dist)) + combinedShake;
            _camera.transform.SetPositionAndRotation(camPos, effectiveRot);
        }

        public void SetTopOrthographicCustomCamera(float orthoHalfHeight, Vector3 focusWorld) {
            EnsureNotDisposed();
            _camera.orthographic = true;
            _camera.orthographicSize = Mathf.Max(1.0f, orthoHalfHeight);
            _camera.aspect = 1f;
            Quaternion rot = Quaternion.Euler(90f, 0f, 0f);
            Vector3 camPos = new Vector3(focusWorld.x, 18f, focusWorld.z);
            _lastAppliedCameraDistance = 18f;
            _lastAppliedFocusWorld = focusWorld;
            _camera.transform.SetPositionAndRotation(camPos, rot);
        }

        public void SetCameraCustomAngles(
            float pitchDegrees,
            float yawDegrees,
            float distance = -1f,
            Vector3 cameraShakeOffset = default,
            float aspectRatio = 1f,
            bool useAutoFrame = false,
            bool allowShowcaseDynamics = false) {
            EnsureNotDisposed();
            Quaternion rot = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            float baseFov = ResolveEffectivePerspectiveFov(StagePerspective.TopDownIso);

            Vector3 focus;
            float dist;
            if (useAutoFrame && _mountedFx != null) {
                ComputeAutoFitCamera(
                    rot,
                    isOrthographic: false,
                    aspectRatio,
                    out focus,
                    out dist,
                    out _,
                    _lastEvaluatedSeed,
                    _lastEvaluatedActPlayback,
                    includeDummyRig: true,
                    fovOverrideDegrees: baseFov);
            } else {
                dist = distance > 0f ? distance : _profile.DefaultCameraDistance;
                focus = ResolveActiveFocusOffset(StagePerspective.TopDownIso);
            }

            float effectiveFov = baseFov;
            Quaternion effectiveRot = rot;
            if (allowShowcaseDynamics &&
                _enableShowcaseCameraDynamics &&
                _lastEvaluatedActPlayback &&
                _actRig != null) {
                effectiveFov = Mathf.Clamp(baseFov + _actRig.CurrentCameraPunchZoomFovDelta, 18f, 75f);
                effectiveRot = rot * Quaternion.Euler(_actRig.CurrentCameraMicroTiltEuler);
            }

            _camera.orthographic = false;
            _camera.fieldOfView = effectiveFov;
            _camera.aspect = Mathf.Clamp(aspectRatio, 0.25f, 4.0f);

            _lastAppliedCameraDistance = dist;
            _lastAppliedFocusWorld = focus;

            Vector3 combinedShake = GetCombinedCameraShakeOffset(cameraShakeOffset);
            Vector3 camPos = focus + (rot * (Vector3.back * dist)) + combinedShake;
            _camera.transform.SetPositionAndRotation(camPos, effectiveRot);
        }

        public Texture2D RenderBeautyToTexture(
            int width,
            int height,
            StagePerspective perspective,
            float distance = -1f,
            bool includeActShake = false,
            bool useAutoFrame = false) {
            EnsureNotDisposed();
            Vector3 shake = includeActShake ? _actRig.CurrentCameraShakeOffset : Vector3.zero;
            float aspect = width / (float)Mathf.Max(1, height);
            SetCameraPerspective(perspective, distance, shake, aspect, useAutoFrame, allowShowcaseDynamics: includeActShake);
            return RenderBeautyFromCurrentCameraInternal(width, height, reusableRt: null, interactiveCap: false);
        }

        public Texture2D RenderBeautyCustomAnglesToTexture(
            int width,
            int height,
            float pitchDegrees,
            float yawDegrees,
            float distance = -1f,
            bool includeActShake = false,
            RenderTexture reusableRt = null,
            bool useAutoFrame = false) {
            EnsureNotDisposed();
            Vector3 shake = includeActShake ? _actRig.CurrentCameraShakeOffset : Vector3.zero;
            float aspect = width / (float)Mathf.Max(1, height);
            SetCameraCustomAngles(pitchDegrees, yawDegrees, distance, shake, aspect, useAutoFrame, allowShowcaseDynamics: includeActShake);
            return RenderBeautyFromCurrentCameraInternal(width, height, reusableRt, interactiveCap: false);
        }

        public void RenderBeautyToTarget(RenderTexture destinationRt) {
            RenderBeautyToTargetInternal(destinationRt, interactiveCap: _interactivePreviewMode);
        }

        private void RenderBeautyToTargetInternal(RenderTexture destinationRt, bool interactiveCap) {
            EnsureNotDisposed();
            if (destinationRt == null) {
                throw new FxStudioBuildException("Destination RenderTexture cannot be null.");
            }

            if (_cameraAaDirty) {
                ApplyCameraAntiAliasingSettings(_antiAliasingMode);
                _cameraAaDirty = false;
            }

            RenderTexture hdrRt = EnsureHdrIntermediateRt(destinationRt.width, destinationRt.height, _antiAliasingMode, interactiveCap);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevCamTarget = _camera.targetTexture;
            bool prevAllowHdr = _camera.allowHDR;
            bool prevAllowMsaa = _camera.allowMSAA;
            float prevAspect = _camera.aspect;
            bool adjustBuiltInShadowRes = interactiveCap && _keyLight != null && UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null;
            LightShadowResolution prevShadowRes = adjustBuiltInShadowRes ? _keyLight.shadowResolution : LightShadowResolution.FromQualitySettings;
#if FXSTUDIO_HAS_URP
            bool prevCamPost = _urpCamData != null && _urpCamData.renderPostProcessing;
            AntialiasingMode prevCamUrpAa = _urpCamData != null ? _urpCamData.antialiasing : AntialiasingMode.None;
#endif

            try {
                if (!destinationRt.IsCreated()) {
                    destinationRt.Create();
                }

                if (adjustBuiltInShadowRes) {
                    _keyLight.shadowResolution = LightShadowResolution.Medium;
                }

                if (!interactiveCap && _interactivePreviewMode) {
                    _camera.allowMSAA = _antiAliasingMode == StageAntiAliasingMode.Msaa4x;
#if FXSTUDIO_HAS_URP
                    if (_urpCamData != null && _antiAliasingMode == StageAntiAliasingMode.Smaa) {
                        _urpCamData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        _urpCamData.antialiasingQuality = AntialiasingQuality.High;
                    }
#endif
                }

#if FXSTUDIO_HAS_URP
                bool hasPost = HasAnyActivePostEffect();
                bool enablePost = _postVolume != null && hasPost;
                bool prevVolEnabled = _postVolume != null && _postVolume.enabled;
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = hasPost;
                }

                if (_postVolume != null) {
                    _postVolume.enabled = enablePost;
                }
#endif
                long startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
                try {
                    PushRigOpticalPunchToGlobalState();
                    IsoFxOpticalPunchState.ClearPassAppliedFlag();
                    _camera.aspect = destinationRt.width / (float)Mathf.Max(1, destinationRt.height);
                    _camera.allowHDR = true;
                    _camera.targetTexture = hdrRt;
                    _mountedFx?.RenderPreviewInstancedArrays(_camera);
                    _camera.Render();

                    Material fullscreenMat = IsoFxOpticalPunchState.HasActiveEffect && !IsoFxOpticalPunchState.WasPassApplied
                        ? IsoFxOpticalPunchState.GetOrCreateSharedBlitMaterial()
                        : null;
                    if (fullscreenMat != null && IsoFxOpticalPunchState.TryApplyToMaterial(fullscreenMat, _camera)) {
                        Graphics.Blit(hdrRt, destinationRt, fullscreenMat, pass: 0);
                    } else {
                        Graphics.Blit(hdrRt, destinationRt);
                    }
                } finally {
                    long endTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
                    _lastPreviewRenderMs = (float)((endTimestamp - startTimestamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                    ClearRigOpticalPunchFromGlobalState();
#if FXSTUDIO_HAS_URP
                    if (_postVolume != null) {
                        _postVolume.enabled = prevVolEnabled;
                    }

                    if (_urpCamData != null) {
                        _urpCamData.renderPostProcessing = prevCamPost;
                        _urpCamData.antialiasing = prevCamUrpAa;
                    }
#endif
                }
            } finally {
                if (adjustBuiltInShadowRes) {
                    _keyLight.shadowResolution = prevShadowRes;
                }

                _camera.targetTexture = prevCamTarget;
                _camera.allowHDR = prevAllowHdr;
                _camera.allowMSAA = prevAllowMsaa;
                _camera.aspect = prevAspect;
                RenderTexture.active = prevActive;
            }
        }

        public Texture2D RenderBeautyFromCurrentCamera(
            int width,
            int height,
            RenderTexture reusableRt = null) {
            return RenderBeautyFromCurrentCameraInternal(width, height, reusableRt, interactiveCap: false);
        }

        private Texture2D RenderBeautyFromCurrentCameraInternal(
            int width,
            int height,
            RenderTexture reusableRt,
            bool interactiveCap) {
            EnsureNotDisposed();
            bool ownsRt = reusableRt == null || reusableRt.width != width || reusableRt.height != height;
            RenderTexture rt = ownsRt ? CreateBeautyRenderTexture(width, height) : reusableRt;

            RenderTexture prevActive = RenderTexture.active;
            Texture2D tex = null;

            try {
                RenderBeautyToTargetInternal(rt, interactiveCap);

                tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                Texture2D completed = tex;
                tex = null;
                return completed;
            } finally {
                if (tex != null) {
                    UnityEngine.Object.DestroyImmediate(tex);
                }

                RenderTexture.active = prevActive;
                if (ownsRt) {
                    rt.Release();
                    UnityEngine.Object.DestroyImmediate(rt);
                }
            }
        }

        public static RenderTexture CreateBeautyRenderTexture(int width, int height, int antiAliasing = 1) {
            RenderTextureReadWrite readWrite = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? RenderTextureReadWrite.sRGB
                : RenderTextureReadWrite.Default;
            int safeAa = antiAliasing >= 4 ? 4 : (antiAliasing >= 2 ? 2 : 1);
            return new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, readWrite) {
                name = "FxStudio_BeautyTempRT",
                antiAliasing = safeAa,
                filterMode = FilterMode.Bilinear
            };
        }

        public BeautyVisibilityMeasurement MeasureBeautyVisibility(
            int width = 64,
            int height = 64,
            StagePerspective perspective = StagePerspective.TopDownIso,
            float distance = -1f,
            float pixelDeltaThreshold = 0.025f) {
            BeautyColorMetricsMeasurement metrics = MeasureBeautyColorAndContrast(
                width,
                height,
                perspective,
                _activeLighting,
                distance,
                pixelDeltaThreshold,
                bodyDeltaThreshold: 0.045f,
                useAutoFrame: distance <= 0f);
            return new BeautyVisibilityMeasurement(
                metrics.ChangedPixelCount,
                metrics.TotalPixelCount,
                metrics.MaxColorDelta);
        }

        public BeautyColorMetricsMeasurement MeasureBeautyColorAndContrast(
            int width,
            int height,
            StagePerspective perspective,
            StageLightingPreset lighting,
            float distance = -1f,
            float pixelDeltaThreshold = 0.03f,
            float bodyDeltaThreshold = 0.05f,
            bool useAutoFrame = true) {
            EnsureNotDisposed();
            if (_mountedFx == null) {
                return new BeautyColorMetricsMeasurement(0, 0, Mathf.Max(1, width * height), 0f, 0f, 0f, 0f, 0f, 0f);
            }

            StageLightingPreset prevLighting = _requestedLighting;
            StageAntiAliasingMode prevAa = _antiAliasingMode;
            CaptureBloomState(out float prevBloomIntensity, out float prevBloomThreshold, out bool prevBloomActive);
            ApplyLightingPreset(lighting);
            SetAntiAliasingMode(StageAntiAliasingMode.None);

            float aspect = width / (float)Mathf.Max(1, height);
            bool effectiveAutoFrame = useAutoFrame && distance <= 0f;
            float effectiveDistance = effectiveAutoFrame ? -1f : ResolveCompactMicroFxDistance(distance, perspective);
            SetCameraPerspective(perspective, effectiveDistance, default, aspect, useAutoFrame: effectiveAutoFrame);

            var savedRenderers = new List<(Renderer Renderer, bool WasEnabled)>(24);
            var savedLights = new List<(Light Light, bool WasEnabled)>(6);
            RenderTexture reusableRt = CreateBeautyRenderTexture(width, height);
            Texture2D fxTex = null;
            Texture2D baseTex = null;

            try {
                fxTex = RenderBeautyFromCurrentCamera(width, height, reusableRt);

                DisableAllMountedFxRenderersAndLights(savedRenderers, savedLights);

                baseTex = RenderBeautyFromCurrentCamera(width, height, reusableRt);

                Color[] fxPixels = fxTex.GetPixels();
                Color[] basePixels = baseTex.GetPixels();
                return ComputeBeautyColorMetrics(
                    fxPixels,
                    basePixels,
                    pixelDeltaThreshold,
                    bodyDeltaThreshold);
            } finally {
                RestoreSavedRenderersAndLights(savedRenderers, savedLights);
                SetAntiAliasingMode(prevAa);
                if (prevLighting != lighting) {
                    ApplyLightingPreset(prevLighting);
                }

                RestoreBloomState(prevBloomIntensity, prevBloomThreshold, prevBloomActive);

                if (fxTex != null) {
                    UnityEngine.Object.DestroyImmediate(fxTex);
                }

                if (baseTex != null) {
                    UnityEngine.Object.DestroyImmediate(baseTex);
                }

                reusableRt.Release();
                UnityEngine.Object.DestroyImmediate(reusableRt);
            }
        }

        public BeautyColorMetricsMeasurement MeasureIsolatedTrackColorMetrics(
            string trackTag,
            int width = 48,
            int height = 48) {
            EnsureNotDisposed();
            int totalPixels = Mathf.Max(1, width * height);
            if (_mountedFx == null || string.IsNullOrEmpty(trackTag)) {
                return new BeautyColorMetricsMeasurement(0, 0, totalPixels, 0f, 0f, 0f, 0f, 0f, 0f);
            }

            if (trackTag.StartsWith("L", StringComparison.Ordinal)) {
                if (int.TryParse(trackTag.Substring(1), out int lOneBased)) {
                    int lIdx = lOneBased - 1;
                    if (lIdx >= 0 && lIdx < _mountedFx.CompiledLights.Count && _mountedFx.CompiledLights[lIdx].Light != null) {
                        Color.RGBToHSV(_mountedFx.CompiledLights[lIdx].Light.color, out _, out float ls, out _);
                        return new BeautyColorMetricsMeasurement(0, 0, totalPixels, 0f, ls, 0f, 0f, 0f, 0f);
                    }
                }

                return new BeautyColorMetricsMeasurement(0, 0, totalPixels, 0f, 0f, 0f, 0f, 0f, 0f);
            }

            StageLightingPreset prevLighting = _requestedLighting;
            StageAntiAliasingMode prevAa = _antiAliasingMode;
            CaptureBloomState(out float prevBloomIntensity, out float prevBloomThreshold, out bool prevBloomActive);
            ApplyLightingPreset(StageLightingPreset.NeutralStudio);
            SetAntiAliasingMode(StageAntiAliasingMode.None);
            float aspect = width / (float)Mathf.Max(1, height);
            SetCameraPerspective(StagePerspective.TopDownIso, -1f, default, aspect, useAutoFrame: true);

            var savedRenderers = new List<(Renderer Renderer, bool WasEnabled)>(24);
            var savedLights = new List<(Light Light, bool WasEnabled)>(6);
            RenderTexture reusableRt = CreateBeautyRenderTexture(width, height);
            Texture2D fxTex = null;
            Texture2D baseTex = null;

            try {
                DisableAllMountedFxRenderersAndLights(savedRenderers, savedLights);
                baseTex = RenderBeautyFromCurrentCamera(width, height, reusableRt);

                bool enabledAny = EnableSingleTrackByTag(trackTag, savedRenderers);
                if (!enabledAny) {
                    return new BeautyColorMetricsMeasurement(0, 0, totalPixels, 0f, 0f, 0f, 0f, 0f, 0f);
                }

                fxTex = RenderBeautyFromCurrentCamera(width, height, reusableRt);
                Color[] fxPixels = fxTex.GetPixels();
                Color[] basePixels = baseTex.GetPixels();
                return ComputeBeautyColorMetrics(
                    fxPixels,
                    basePixels,
                    pixelDeltaThreshold: 0.025f,
                    bodyDeltaThreshold: 0.04f);
            } finally {
                RestoreSavedRenderersAndLights(savedRenderers, savedLights);
                SetAntiAliasingMode(prevAa);
                if (prevLighting != StageLightingPreset.NeutralStudio) {
                    ApplyLightingPreset(prevLighting);
                }

                RestoreBloomState(prevBloomIntensity, prevBloomThreshold, prevBloomActive);

                if (fxTex != null) {
                    UnityEngine.Object.DestroyImmediate(fxTex);
                }

                if (baseTex != null) {
                    UnityEngine.Object.DestroyImmediate(baseTex);
                }

                reusableRt.Release();
                UnityEngine.Object.DestroyImmediate(reusableRt);
            }
        }

        public Texture2D RenderIsolatedTrackFromCurrentCamera(
            string trackTag,
            int width,
            int height,
            RenderTexture reusableRt = null) {
            EnsureNotDisposed();
            if (_mountedFx == null || string.IsNullOrEmpty(trackTag)) {
                return null;
            }

            var savedRenderers = new List<(Renderer Renderer, bool WasEnabled)>(24);
            var savedLights = new List<(Light Light, bool WasEnabled)>(6);
            try {
                DisableAllMountedFxRenderersAndLights(savedRenderers, savedLights);

                bool enabledAny;
                if (TryParseTagIndex(trackTag, "L", out int lIdx) && lIdx < _mountedFx.CompiledLights.Count) {
                    enabledAny = RestoreLightIfOriginallyEnabled(_mountedFx.CompiledLights[lIdx].Light, savedLights);
                } else {
                    enabledAny = EnableSingleTrackByTag(trackTag, savedRenderers);
                }

                if (!enabledAny) {
                    return null;
                }

                return RenderBeautyFromCurrentCamera(width, height, reusableRt);
            } finally {
                RestoreSavedRenderersAndLights(savedRenderers, savedLights);
            }
        }

        public AoeFootprintMeasurement MeasureDecalFootprintOrthographic(
            FxTimeDriver driver,
            uint seed,
            IReadOnlyList<float> sampleTimes,
            float orthoHalfHeight,
            int resolution = 128,
            int isolatedDecalIndex = -1) {
            EnsureNotDisposed();
            if (_mountedFx == null || driver == null || sampleTimes == null || sampleTimes.Count == 0) {
                return new AoeFootprintMeasurement(0, resolution * resolution, Vector2.zero, 0f, 0f, 0f, 0f, 0f, 0f, 1f);
            }

            int res = Mathf.Clamp(resolution, 64, 256);
            float halfHeight = Mathf.Max(1.0f, orthoHalfHeight);
            Vector3 originWorld = _fxMount != null ? _fxMount.position : Vector3.zero;
            originWorld.y = 0f;

            bool prevFloorActive = _floorObject != null && _floorObject.activeSelf;
            bool prevCasterActive = _dummyRig.CasterRoot != null && _dummyRig.CasterRoot.gameObject.activeSelf;
            bool prevTargetActive = _dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf;
            bool prevTargetRingActive = _dummyRig.TargetRingRoot != null && _dummyRig.TargetRingRoot.gameObject.activeSelf;
            bool prevCasterShadow = _dummyRig.CasterShadowRenderer != null && _dummyRig.CasterShadowRenderer.enabled;
            bool prevTargetShadow = _dummyRig.TargetShadowRenderer != null && _dummyRig.TargetShadowRenderer.enabled;
            bool prevTargetRingShadow = false;
            if (_dummyRig.RingTargetShadowRenderers != null) {
                for (int i = 0; i < _dummyRig.RingTargetShadowRenderers.Count; i++) {
                    if (_dummyRig.RingTargetShadowRenderers[i] != null && _dummyRig.RingTargetShadowRenderers[i].enabled) {
                        prevTargetRingShadow = true;
                        break;
                    }
                }
            }
            Color prevBg = _camera.backgroundColor;
            StageLightingPreset prevLighting = _requestedLighting;
            StageAntiAliasingMode prevAa = _antiAliasingMode;
            CaptureBloomState(out float prevBloomIntensity, out float prevBloomThreshold, out bool prevBloomActive);
#if FXSTUDIO_HAS_URP
            bool prevPost = _urpCamData != null && _urpCamData.renderPostProcessing;
#endif

            var decals = _mountedFx.CompiledDecals;
            var savedMutes = new List<(FxCompiledDecal Decal, bool WasMuted)>(decals.Count);
            var savedNonDecals = new List<(Renderer Renderer, bool WasEnabled)>(24);
            var savedLights = new List<(Light Light, bool WasEnabled)>(6);

            RenderTexture rt = CreateBeautyRenderTexture(res, res);
            Texture2D tex = null;
            var maxIntensity = new float[res * res];

            try {
                SetAntiAliasingMode(StageAntiAliasingMode.None);

                for (int i = 0; i < decals.Count; i++) {
                    FxCompiledDecal d = decals[i];
                    savedMutes.Add((d, d.IsMuted));
                    bool tilted = Mathf.Abs(d.Spec.LocalRotationEuler.x) > 15f ||
                                  Mathf.Abs(d.Spec.LocalRotationEuler.z) > 15f;
                    if (tilted || (isolatedDecalIndex >= 0 && i != isolatedDecalIndex)) {
                        d.IsMuted = true;
                    }
                }

                if (_floorObject != null) {
                    _floorObject.SetActive(false);
                }

                _dummyRig.SetVisibility(false, false, false);
                _dummyRig.SetShadowVisibility(false, false, false);
                _camera.backgroundColor = Color.black;
#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = false;
                }
#endif

                for (int s = 0; s < sampleTimes.Count; s++) {
                    driver.EvaluateAtTime(_mountedFx, seed, sampleTimes[s]);

                    DisableNonDecalRenderersAndLights(savedNonDecals, savedLights);
                    SetTopOrthographicCustomCamera(halfHeight, originWorld);

                    if (tex == null) {
                        tex = RenderBeautyFromCurrentCamera(res, res, rt);
                    } else {
                        RenderTexture prevActive = RenderTexture.active;
                        try {
                            RenderBeautyToTarget(rt);
                            RenderTexture.active = rt;
                            tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
                            tex.Apply();
                        } finally {
                            RenderTexture.active = prevActive;
                        }
                    }

                    Color[] pixels = tex.GetPixels();
                    int len = Mathf.Min(pixels.Length, maxIntensity.Length);
                    for (int p = 0; p < len; p++) {
                        float val = Mathf.Max(pixels[p].r, Mathf.Max(pixels[p].g, pixels[p].b));
                        if (val > maxIntensity[p]) {
                            maxIntensity[p] = val;
                        }
                    }

                    RestoreSavedRenderersAndLights(savedNonDecals, savedLights);
                    savedNonDecals.Clear();
                    savedLights.Clear();
                }

                float sumW = 0f;
                float sumX = 0f;
                float sumZ = 0f;
                float maxRadius = 0f;
                float qNe = 0f;
                float qNw = 0f;
                float qSe = 0f;
                float qSw = 0f;
                int activePixels = 0;

                for (int py = 0; py < res; py++) {
                    float normZ = (py + 0.5f) / res - 0.5f;
                    float localZ = normZ * (2f * halfHeight);
                    int rowBase = py * res;

                    for (int px = 0; px < res; px++) {
                        float w = maxIntensity[rowBase + px];
                        if (w <= 0.04f) {
                            continue;
                        }

                        activePixels++;
                        float normX = (px + 0.5f) / res - 0.5f;
                        float localX = normX * (2f * halfHeight);

                        sumW += w;
                        sumX += localX * w;
                        sumZ += localZ * w;

                        float rad = Mathf.Sqrt(localX * localX + localZ * localZ);
                        if (rad > maxRadius) {
                            maxRadius = rad;
                        }

                        if (localX >= 0f) {
                            if (localZ >= 0f) qNe += w;
                            else qSe += w;
                        } else {
                            if (localZ >= 0f) qNw += w;
                            else qSw += w;
                        }
                    }
                }

                if (activePixels == 0 || sumW <= 1e-6f) {
                    return new AoeFootprintMeasurement(0, res * res, Vector2.zero, 0f, 0f, 0f, 0f, 0f, 0f, 1f);
                }

                Vector2 centroid = new Vector2(sumX / sumW, sumZ / sumW);
                float centroidOffset = centroid.magnitude;
                float minQ = Mathf.Min(Mathf.Min(qNe, qNw), Mathf.Min(qSe, qSw));
                float maxQ = Mathf.Max(Mathf.Max(qNe, qNw), Mathf.Max(qSe, qSw));
                float symmetryRatio = maxQ > 1e-6f ? (minQ / maxQ) : 1f;

                ComputeRadialAndSeamMetrics(
                    maxIntensity,
                    res,
                    halfHeight,
                    maxRadius,
                    out float negativeXSeamRatio,
                    out float[] radialProfile8);

                return new AoeFootprintMeasurement(
                    activePixels,
                    res * res,
                    centroid,
                    centroidOffset,
                    maxRadius,
                    qNe,
                    qNw,
                    qSe,
                    qSw,
                    symmetryRatio,
                    negativeXSeamRatio,
                    radialProfile8);
            } finally {
                RestoreSavedRenderersAndLights(savedNonDecals, savedLights);
                for (int i = 0; i < savedMutes.Count; i++) {
                    if (savedMutes[i].Decal != null) {
                        savedMutes[i].Decal.IsMuted = savedMutes[i].WasMuted;
                    }
                }

                if (_floorObject != null) {
                    _floorObject.SetActive(prevFloorActive);
                }

                _dummyRig.SetVisibility(prevCasterActive, prevTargetActive, prevTargetRingActive);
                _dummyRig.SetShadowVisibility(prevCasterShadow, prevTargetShadow, prevTargetRingShadow);
                _camera.backgroundColor = prevBg;
                SetAntiAliasingMode(prevAa);
                ApplyLightingPreset(prevLighting);
                RestoreBloomState(prevBloomIntensity, prevBloomThreshold, prevBloomActive);
#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = prevPost;
                }
#endif

                if (tex != null) {
                    UnityEngine.Object.DestroyImmediate(tex);
                }

                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        public DecalSilhouetteMeasurement MeasureIsolatedDecalSilhouette(
            int decalIndex,
            bool isAlphaBlend,
            int resolution = 64) {
            EnsureNotDisposed();
            if (_mountedFx == null || decalIndex < 0 || decalIndex >= _mountedFx.CompiledDecals.Count) {
                return DecalSilhouetteMeasurement.Empty;
            }

            FxCompiledDecal targetDecal = _mountedFx.CompiledDecals[decalIndex];
            if (targetDecal == null ||
                targetDecal.Renderer == null ||
                !targetDecal.Renderer.enabled ||
                !targetDecal.Renderer.gameObject.activeInHierarchy ||
                targetDecal.IsMuted) {
                return DecalSilhouetteMeasurement.Empty;
            }

            int res = Mathf.Clamp(resolution, 48, 128);
            Bounds decalBounds = targetDecal.Renderer.bounds;
            Vector3 focusWorld;
            float halfExtent;
            if (decalBounds.size.sqrMagnitude > 1e-8f && IsFiniteBounds(decalBounds)) {
                focusWorld = new Vector3(decalBounds.center.x, 0f, decalBounds.center.z);
                halfExtent = Mathf.Max(0.25f, Mathf.Max(decalBounds.extents.x, decalBounds.extents.z) * 1.15f);
            } else {
                focusWorld = targetDecal.Transform != null
                    ? new Vector3(targetDecal.Transform.position.x, 0f, targetDecal.Transform.position.z)
                    : (_fxMount != null ? new Vector3(_fxMount.position.x, 0f, _fxMount.position.z) : Vector3.zero);
                halfExtent = Mathf.Max(0.25f, targetDecal.Spec.Radius * _mountedFx.Blueprint.Scale * 1.15f);
            }

            Material mat = targetDecal.Renderer.sharedMaterial;
            bool isMultiply = mat != null &&
                              mat.HasProperty(PropSrcBlend) &&
                              mat.HasProperty(PropDstBlend) &&
                              Mathf.Approximately(mat.GetFloat(PropSrcBlend), 2f) &&
                              Mathf.Approximately(mat.GetFloat(PropDstBlend), 0f);

            bool prevFloorActive = _floorObject != null && _floorObject.activeSelf;
            bool prevCasterActive = _dummyRig.CasterRoot != null && _dummyRig.CasterRoot.gameObject.activeSelf;
            bool prevTargetActive = _dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf;
            bool prevTargetRingActive = _dummyRig.TargetRingRoot != null && _dummyRig.TargetRingRoot.gameObject.activeSelf;
            bool prevCasterShadow = _dummyRig.CasterShadowRenderer != null && _dummyRig.CasterShadowRenderer.enabled;
            bool prevTargetShadow = _dummyRig.TargetShadowRenderer != null && _dummyRig.TargetShadowRenderer.enabled;
            bool prevTargetRingShadow = false;
            if (_dummyRig.RingTargetShadowRenderers != null) {
                for (int i = 0; i < _dummyRig.RingTargetShadowRenderers.Count; i++) {
                    if (_dummyRig.RingTargetShadowRenderers[i] != null && _dummyRig.RingTargetShadowRenderers[i].enabled) {
                        prevTargetRingShadow = true;
                        break;
                    }
                }
            }

            bool prevCamOrtho = _camera.orthographic;
            float prevCamOrthoSize = _camera.orthographicSize;
            float prevCamFov = _camera.fieldOfView;
            float prevCamAspect = _camera.aspect;
            Vector3 prevCamPos = _camera.transform.position;
            Quaternion prevCamRot = _camera.transform.rotation;
            Color prevBg = _camera.backgroundColor;
            float prevLastDist = _lastAppliedCameraDistance;
            Vector3 prevLastFocus = _lastAppliedFocusWorld;
            StageLightingPreset prevLighting = _requestedLighting;
            StageAntiAliasingMode prevAa = _antiAliasingMode;
            CaptureBloomState(out float prevBloomIntensity, out float prevBloomThreshold, out bool prevBloomActive);
#if FXSTUDIO_HAS_URP
            bool prevPost = _urpCamData != null && _urpCamData.renderPostProcessing;
#endif

            var savedRenderers = new List<(Renderer Renderer, bool WasEnabled)>(24);
            var savedLights = new List<(Light Light, bool WasEnabled)>(6);
            RenderTexture orthoRt = CreateBeautyRenderTexture(res, res);
            RenderTexture floorRt = null;
            Texture2D orthoTex = null;
            Texture2D decalFloorTex = null;
            Texture2D floorBaseTex = null;

            try {
                DisableAllMountedFxRenderersAndLights(savedRenderers, savedLights);
                RestoreRendererIfOriginallyEnabled(targetDecal.Renderer, savedRenderers);

                if (_floorObject != null) {
                    _floorObject.SetActive(false);
                }

                _dummyRig.SetVisibility(false, false, false);
                _dummyRig.SetShadowVisibility(false, false, false);
                SetAntiAliasingMode(StageAntiAliasingMode.None);
#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = false;
                }
#endif

                _camera.orthographic = true;
                _camera.orthographicSize = halfExtent;
                _camera.aspect = 1f;
                _camera.backgroundColor = isMultiply ? Color.white : Color.black;
                _camera.transform.SetPositionAndRotation(
                    new Vector3(focusWorld.x, 18f, focusWorld.z),
                    Quaternion.Euler(90f, 0f, 0f));

                orthoTex = RenderBeautyFromCurrentCamera(res, res, orthoRt);
                Color[] orthoPixels = orthoTex.GetPixels();
                int pixelCount = res * res;
                var intensity = new float[pixelCount];

                int activePixels = 0;
                float maxRadius = 0f;
                float worldSpan = 2f * halfExtent;
                int len = Mathf.Min(orthoPixels.Length, pixelCount);
                for (int py = 0; py < res; py++) {
                    float localZ = ((py + 0.5f) / res - 0.5f) * worldSpan;
                    int rowBase = py * res;
                    for (int px = 0; px < res; px++) {
                        int idx = rowBase + px;
                        if (idx >= len) {
                            break;
                        }

                        Color c = orthoPixels[idx];
                        float val;
                        if (isMultiply) {
                            float luma = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                            val = Mathf.Clamp01(1f - luma);
                        } else {
                            val = Mathf.Clamp01(Mathf.Max(c.r, Mathf.Max(c.g, c.b)));
                        }

                        intensity[idx] = val;
                        if (val <= 0.04f) {
                            continue;
                        }

                        activePixels++;
                        float localX = ((px + 0.5f) / res - 0.5f) * worldSpan;
                        float rad = Mathf.Sqrt(localX * localX + localZ * localZ);
                        if (rad > maxRadius) {
                            maxRadius = rad;
                        }
                    }
                }

                float meanDecalLuma = 0f;
                float floorBaseLuma = 0f;
                float floorLumaLift = 0f;

                if (activePixels < 16 || maxRadius <= 1e-5f) {
                    return new DecalSilhouetteMeasurement(
                        activePixels,
                        0,
                        0f,
                        0f,
                        0f,
                        0f,
                        0f,
                        0f,
                        0f,
                        new float[8],
                        "Empty");
                }

                ComputeRadialAndSeamMetrics(
                    intensity,
                    res,
                    halfExtent,
                    maxRadius,
                    out float negativeXSeamRatio,
                    out float[] radialProfile8);

                int radialPeakCount = CountSeparatedRadialPeaks(radialProfile8);
                float innerMax = Mathf.Max(radialProfile8[0], Mathf.Max(radialProfile8[1], radialProfile8[2]));
                float outerMax = Mathf.Max(
                    Mathf.Max(radialProfile8[4], radialProfile8[5]),
                    Mathf.Max(radialProfile8[6], radialProfile8[7]));
                float outerRingRatio = outerMax / Mathf.Max(0.05f, innerMax);

                int peakBin = 0;
                float peakVal = radialProfile8[0];
                for (int b = 1; b < 8; b++) {
                    if (radialProfile8[b] > peakVal) {
                        peakVal = radialProfile8[b];
                        peakBin = b;
                    }
                }

                float bandMinR;
                float bandMaxR;
                if (peakBin >= 3) {
                    float peakR = ((peakBin + 0.5f) / 8f) * maxRadius;
                    bandMinR = Mathf.Max(0f, peakR - 0.14f * maxRadius);
                    bandMaxR = Mathf.Min(maxRadius, peakR + 0.14f * maxRadius);
                } else {
                    bandMinR = 0.30f * maxRadius;
                    bandMaxR = 0.78f * maxRadius;
                }

                Span<float> wedgeSum = stackalloc float[16];
                Span<int> wedgeCount = stackalloc int[16];
                for (int py = 0; py < res; py++) {
                    float localZ = ((py + 0.5f) / res - 0.5f) * worldSpan;
                    int rowBase = py * res;
                    for (int px = 0; px < res; px++) {
                        int idx = rowBase + px;
                        if (idx >= len) {
                            break;
                        }

                        float localX = ((px + 0.5f) / res - 0.5f) * worldSpan;
                        float rad = Mathf.Sqrt(localX * localX + localZ * localZ);
                        if (rad < bandMinR || rad > bandMaxR || rad <= 1e-5f) {
                            continue;
                        }

                        float ang = Mathf.Atan2(localZ, localX);
                        float ang01 = ang >= 0f ? ang / (2f * Mathf.PI) : (ang + 2f * Mathf.PI) / (2f * Mathf.PI);
                        int wedge = Mathf.Clamp((int)(ang01 * 16f), 0, 15);
                        wedgeSum[wedge] += intensity[idx];
                        wedgeCount[wedge]++;
                    }
                }

                Span<float> wedgeMean = stackalloc float[16];
                float maxWedgeMean = 0f;
                float sumWedgeMean = 0f;
                for (int w = 0; w < 16; w++) {
                    float m = wedgeCount[w] > 0 ? wedgeSum[w] / wedgeCount[w] : 0f;
                    wedgeMean[w] = m;
                    sumWedgeMean += m;
                    if (m > maxWedgeMean) {
                        maxWedgeMean = m;
                    }
                }

                float angularFillRatio = 0f;
                float angularUniformity = 0f;
                if (maxWedgeMean > 1e-5f) {
                    float fillThresh = 0.30f * maxWedgeMean;
                    int filledWedges = 0;
                    for (int w = 0; w < 16; w++) {
                        if (wedgeMean[w] >= fillThresh) {
                            filledWedges++;
                        }
                    }

                    angularFillRatio = filledWedges / 16f;
                    float meanWedge = sumWedgeMean / 16f;
                    float varSum = 0f;
                    for (int w = 0; w < 16; w++) {
                        float diff = wedgeMean[w] - meanWedge;
                        varSum += diff * diff;
                    }

                    float stdDev = Mathf.Sqrt(varSum / 16f);
                    angularUniformity = 1f - Mathf.Clamp01(stdDev / Mathf.Max(1e-4f, meanWedge));
                }

                if (isAlphaBlend) {
                    const int floorRes = 48;
                    if (_floorObject != null) {
                        _floorObject.SetActive(true);
                    }

                    _camera.backgroundColor = prevBg;
                    SetCameraPerspective(StagePerspective.TopDownIso, -1f, default, 1f, useAutoFrame: true);

                    floorRt = CreateBeautyRenderTexture(floorRes, floorRes);
                    decalFloorTex = RenderBeautyFromCurrentCamera(floorRes, floorRes, floorRt);
                    targetDecal.Renderer.enabled = false;
                    floorBaseTex = RenderBeautyFromCurrentCamera(floorRes, floorRes, floorRt);

                    Color[] decalFloorPixels = decalFloorTex.GetPixels();
                    Color[] baseFloorPixels = floorBaseTex.GetPixels();
                    int floorCount = Mathf.Min(decalFloorPixels.Length, baseFloorPixels.Length);
                    float sumDecalLuma = 0f;
                    float sumBaseLuma = 0f;
                    int changedCount = 0;
                    for (int i = 0; i < floorCount; i++) {
                        Color d = decalFloorPixels[i];
                        Color f = baseFloorPixels[i];
                        float delta = Mathf.Max(Mathf.Abs(d.r - f.r), Mathf.Max(Mathf.Abs(d.g - f.g), Mathf.Abs(d.b - f.b)));
                        if (delta > 0.03f) {
                            sumDecalLuma += 0.2126f * d.r + 0.7152f * d.g + 0.0722f * d.b;
                            sumBaseLuma += 0.2126f * f.r + 0.7152f * f.g + 0.0722f * f.b;
                            changedCount++;
                        }
                    }

                    if (changedCount > 0) {
                        meanDecalLuma = sumDecalLuma / changedCount;
                        floorBaseLuma = sumBaseLuma / changedCount;
                        floorLumaLift = meanDecalLuma - floorBaseLuma;
                    }
                }

                string silhouetteKind = ClassifyDecalSilhouetteKind(
                    activePixels,
                    isAlphaBlend,
                    floorLumaLift,
                    radialPeakCount,
                    outerRingRatio,
                    angularFillRatio,
                    angularUniformity);

                return new DecalSilhouetteMeasurement(
                    activePixels,
                    radialPeakCount,
                    outerRingRatio,
                    angularFillRatio,
                    angularUniformity,
                    meanDecalLuma,
                    floorBaseLuma,
                    floorLumaLift,
                    negativeXSeamRatio,
                    radialProfile8,
                    silhouetteKind);
            } finally {
                RestoreSavedRenderersAndLights(savedRenderers, savedLights);
                if (_floorObject != null) {
                    _floorObject.SetActive(prevFloorActive);
                }

                _dummyRig.SetVisibility(prevCasterActive, prevTargetActive, prevTargetRingActive);
                _dummyRig.SetShadowVisibility(prevCasterShadow, prevTargetShadow, prevTargetRingShadow);
                _camera.orthographic = prevCamOrtho;
                _camera.orthographicSize = prevCamOrthoSize;
                _camera.fieldOfView = prevCamFov;
                _camera.aspect = prevCamAspect;
                _camera.transform.SetPositionAndRotation(prevCamPos, prevCamRot);
                _camera.backgroundColor = prevBg;
                _lastAppliedCameraDistance = prevLastDist;
                _lastAppliedFocusWorld = prevLastFocus;
                SetAntiAliasingMode(prevAa);
                ApplyLightingPreset(prevLighting);
                RestoreBloomState(prevBloomIntensity, prevBloomThreshold, prevBloomActive);
#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = prevPost;
                }
#endif

                if (orthoTex != null) {
                    UnityEngine.Object.DestroyImmediate(orthoTex);
                }

                if (decalFloorTex != null) {
                    UnityEngine.Object.DestroyImmediate(decalFloorTex);
                }

                if (floorBaseTex != null) {
                    UnityEngine.Object.DestroyImmediate(floorBaseTex);
                }

                orthoRt.Release();
                UnityEngine.Object.DestroyImmediate(orthoRt);

                if (floorRt != null) {
                    floorRt.Release();
                    UnityEngine.Object.DestroyImmediate(floorRt);
                }
            }
        }

        private static int CountSeparatedRadialPeaks(float[] radialProfile8) {
            Span<int> candidates = stackalloc int[8];
            int candidateCount = 0;

            for (int b = 0; b < 8; b++) {
                float val = radialProfile8[b];
                if (b == 0) {
                    if (val >= 0.45f && val >= radialProfile8[1]) {
                        candidates[candidateCount++] = 0;
                    }
                } else if (b < 7) {
                    if (val >= 0.35f && val > radialProfile8[b - 1] && val >= radialProfile8[b + 1]) {
                        candidates[candidateCount++] = b;
                    }
                } else {
                    if (val >= 0.35f && val > radialProfile8[6]) {
                        candidates[candidateCount++] = 7;
                    }
                }
            }

            if (candidateCount == 0) {
                return 0;
            }

            int acceptedCount = 1;
            int lastPeakIdx = candidates[0];
            for (int c = 1; c < candidateCount; c++) {
                int candIdx = candidates[c];
                float valley = radialProfile8[lastPeakIdx];
                for (int b = lastPeakIdx + 1; b < candIdx; b++) {
                    if (radialProfile8[b] < valley) {
                        valley = radialProfile8[b];
                    }
                }

                if (radialProfile8[lastPeakIdx] - valley >= 0.14f && radialProfile8[candIdx] - valley >= 0.14f) {
                    acceptedCount++;
                    lastPeakIdx = candIdx;
                } else if (radialProfile8[candIdx] > radialProfile8[lastPeakIdx]) {
                    lastPeakIdx = candIdx;
                }
            }

            return acceptedCount;
        }

        private static string ClassifyDecalSilhouetteKind(
            int activePixels,
            bool isAlphaBlend,
            float floorLumaLift,
            int radialPeakCount,
            float outerRingRatio,
            float angularFillRatio,
            float angularUniformity) {
            if (activePixels < 16) {
                return "Empty";
            }

            if (isAlphaBlend && floorLumaLift > 0.06f && (radialPeakCount >= 2 || outerRingRatio > 1.15f)) {
                return "BrightRingOnDarkFloor";
            }

            if (radialPeakCount >= 2) {
                return "ConcentricMultiRing";
            }

            if (outerRingRatio > 1.30f && angularFillRatio >= 0.85f && angularUniformity >= 0.74f) {
                return "SolidClosedRing";
            }

            if (outerRingRatio > 1.30f) {
                return "BrokenRing";
            }

            if (angularUniformity < 0.72f || angularFillRatio < 0.85f) {
                return "CenterRadiating";
            }

            return "SoftDisc";
        }

        private static void ComputeRadialAndSeamMetrics(
            float[] maxIntensity,
            int res,
            float halfHeight,
            float maxRadius,
            out float negativeXSeamRatio,
            out float[] radialProfile8) {
            radialProfile8 = new float[8];
            if (maxRadius > 1e-5f) {
                var binSum = new float[8];
                var binCount = new int[8];
                for (int py = 0; py < res; py++) {
                    float localZ = ((py + 0.5f) / res - 0.5f) * (2f * halfHeight);
                    int rowBase = py * res;
                    for (int px = 0; px < res; px++) {
                        float localX = ((px + 0.5f) / res - 0.5f) * (2f * halfHeight);
                        float rad = Mathf.Sqrt(localX * localX + localZ * localZ);
                        if (rad <= maxRadius) {
                            int bin = Mathf.Clamp((int)((rad / maxRadius) * 8f), 0, 7);
                            binSum[bin] += maxIntensity[rowBase + px];
                            binCount[bin]++;
                        }
                    }
                }

                float maxBinMean = 0f;
                for (int b = 0; b < 8; b++) {
                    float mean = binCount[b] > 0 ? binSum[b] / binCount[b] : 0f;
                    radialProfile8[b] = mean;
                    if (mean > maxBinMean) {
                        maxBinMean = mean;
                    }
                }

                if (maxBinMean > 1e-5f) {
                    float invMax = 1f / maxBinMean;
                    for (int b = 0; b < 8; b++) {
                        radialProfile8[b] = Mathf.Clamp01(radialProfile8[b] * invMax);
                    }
                } else {
                    for (int b = 0; b < 8; b++) {
                        radialProfile8[b] = 0f;
                    }
                }
            }

            float pixelSize = (2f * halfHeight) / res;
            float centerDeadband = pixelSize * 1.5f;
            int rowAbove = res / 2;
            int rowBelow = rowAbove - 1;
            if (rowBelow < 0 || rowAbove >= res) {
                negativeXSeamRatio = 0f;
                return;
            }

            float negXDiffSum = 0f;
            int negXCount = 0;
            for (int px = 0; px < res; px++) {
                float localX = ((px + 0.5f) / res - 0.5f) * (2f * halfHeight);
                if (localX >= -centerDeadband) {
                    continue;
                }

                float vAbove = maxIntensity[rowAbove * res + px];
                float vBelow = maxIntensity[rowBelow * res + px];
                if (Mathf.Max(vAbove, vBelow) <= 0.04f) {
                    continue;
                }

                negXDiffSum += Mathf.Abs(vAbove - vBelow);
                negXCount++;
            }

            int band = Mathf.Max(4, res / 16);
            int yMin = Mathf.Max(1, rowAbove - band);
            int yMax = Mathf.Min(res - 1, rowAbove + band);
            var posXDiffs = new List<float>(res * band);
            for (int py = yMin; py <= yMax; py++) {
                int rowCurr = py * res;
                int rowPrev = (py - 1) * res;
                for (int px = 0; px < res; px++) {
                    float localX = ((px + 0.5f) / res - 0.5f) * (2f * halfHeight);
                    if (localX <= centerDeadband) {
                        continue;
                    }

                    float vCurr = maxIntensity[rowCurr + px];
                    float vPrev = maxIntensity[rowPrev + px];
                    if (Mathf.Max(vCurr, vPrev) <= 0.04f) {
                        continue;
                    }

                    posXDiffs.Add(Mathf.Abs(vCurr - vPrev));
                }
            }

            if (negXCount == 0 || posXDiffs.Count == 0) {
                negativeXSeamRatio = 0f;
                return;
            }

            posXDiffs.Sort();
            float baselineMedian = posXDiffs[posXDiffs.Count / 2];
            float meanNegXJump = negXDiffSum / negXCount;
            negativeXSeamRatio = meanNegXJump / Mathf.Max(baselineMedian, 0.01f);
        }

        private static BeautyColorMetricsMeasurement ComputeBeautyColorMetrics(
            Color[] fxPixels,
            Color[] basePixels,
            float pixelDeltaThreshold,
            float bodyDeltaThreshold) {
            int count = Mathf.Min(fxPixels.Length, basePixels.Length);
            int changedCount = 0;
            int bodyCount = 0;
            int blowoutCount = 0;
            float maxDelta = 0f;
            float satSum = 0f;
            float contrastDeltaSum = 0f;
            float lumaSum = 0f;
            float peakLuma = 0f;

            for (int i = 0; i < count; i++) {
                Color fx = fxPixels[i];
                Color bp = basePixels[i];

                float dr = Mathf.Abs(fx.r - bp.r);
                float dg = Mathf.Abs(fx.g - bp.g);
                float db = Mathf.Abs(fx.b - bp.b);
                float delta = Mathf.Max(dr, Mathf.Max(dg, db));
                if (delta > maxDelta) {
                    maxDelta = delta;
                }

                if (delta > pixelDeltaThreshold) {
                    changedCount++;
                }

                if (delta > bodyDeltaThreshold) {
                    bodyCount++;
                    Color.RGBToHSV(fx, out _, out float sat, out _);
                    satSum += sat;

                    if (fx.r > 0.92f && fx.g > 0.92f && fx.b > 0.92f) {
                        blowoutCount++;
                    }

                    float lumaFx = 0.2126f * fx.r + 0.7152f * fx.g + 0.0722f * fx.b;
                    float lumaBase = 0.2126f * bp.r + 0.7152f * bp.g + 0.0722f * bp.b;
                    contrastDeltaSum += Mathf.Abs(lumaFx - lumaBase);
                    lumaSum += lumaFx;
                    if (lumaFx > peakLuma) {
                        peakLuma = lumaFx;
                    }
                }
            }

            if (bodyCount == 0 && changedCount > 0) {
                for (int i = 0; i < count; i++) {
                    Color fx = fxPixels[i];
                    Color bp = basePixels[i];
                    float delta = Mathf.Max(Mathf.Abs(fx.r - bp.r), Mathf.Max(Mathf.Abs(fx.g - bp.g), Mathf.Abs(fx.b - bp.b)));
                    if (delta > pixelDeltaThreshold) {
                        bodyCount++;
                        Color.RGBToHSV(fx, out _, out float sat, out _);
                        satSum += sat;
                        if (fx.r > 0.92f && fx.g > 0.92f && fx.b > 0.92f) {
                            blowoutCount++;
                        }

                        float lumaFx = 0.2126f * fx.r + 0.7152f * fx.g + 0.0722f * fx.b;
                        float lumaBase = 0.2126f * bp.r + 0.7152f * bp.g + 0.0722f * bp.b;
                        contrastDeltaSum += Mathf.Abs(lumaFx - lumaBase);
                        lumaSum += lumaFx;
                        if (lumaFx > peakLuma) {
                            peakLuma = lumaFx;
                        }
                    }
                }
            }

            float meanSat = bodyCount > 0 ? (satSum / bodyCount) : 0f;
            float blowoutRatio = bodyCount > 0 ? (blowoutCount / (float)bodyCount) : 0f;
            float meanContrast = bodyCount > 0 ? (contrastDeltaSum / bodyCount) : 0f;
            float meanLuma = bodyCount > 0 ? (lumaSum / bodyCount) : 0f;

            return new BeautyColorMetricsMeasurement(
                changedCount,
                bodyCount,
                Mathf.Max(1, count),
                maxDelta,
                meanSat,
                blowoutRatio,
                meanContrast,
                meanLuma,
                peakLuma);
        }

        private void DisableAllMountedFxRenderersAndLights(
            List<(Renderer Renderer, bool WasEnabled)> savedRenderers,
            List<(Light Light, bool WasEnabled)> savedLights) {
            var emitters = _mountedFx.CompiledEmitters;
            for (int i = 0; i < emitters.Count; i++) {
                ParticleSystemRenderer r = emitters[i].Renderer;
                if (r != null) {
                    savedRenderers.Add((r, r.enabled));
                    r.enabled = false;
                }
            }

            var nonParticles = _mountedFx.NonParticleRenderers;
            for (int i = 0; i < nonParticles.Count; i++) {
                Renderer r = nonParticles[i];
                if (r != null) {
                    savedRenderers.Add((r, r.enabled));
                    r.enabled = false;
                }
            }

            var lights = _mountedFx.CompiledLights;
            for (int i = 0; i < lights.Count; i++) {
                Light l = lights[i].Light;
                if (l != null) {
                    savedLights.Add((l, l.enabled));
                    l.enabled = false;
                }
            }
        }

        private void DisableNonDecalRenderersAndLights(
            List<(Renderer Renderer, bool WasEnabled)> savedRenderers,
            List<(Light Light, bool WasEnabled)> savedLights) {
            var emitters = _mountedFx.CompiledEmitters;
            for (int i = 0; i < emitters.Count; i++) {
                ParticleSystemRenderer r = emitters[i].Renderer;
                if (r != null) {
                    savedRenderers.Add((r, r.enabled));
                    r.enabled = false;
                }
            }

            var decals = _mountedFx.CompiledDecals;
            var decalSet = new HashSet<Renderer>();
            for (int i = 0; i < decals.Count; i++) {
                if (decals[i].Renderer != null && !decals[i].IsMuted) {
                    decalSet.Add(decals[i].Renderer);
                }
            }

            var nonParticles = _mountedFx.NonParticleRenderers;
            for (int i = 0; i < nonParticles.Count; i++) {
                Renderer r = nonParticles[i];
                if (r != null && !decalSet.Contains(r)) {
                    savedRenderers.Add((r, r.enabled));
                    r.enabled = false;
                }
            }

            var lights = _mountedFx.CompiledLights;
            for (int i = 0; i < lights.Count; i++) {
                Light l = lights[i].Light;
                if (l != null) {
                    savedLights.Add((l, l.enabled));
                    l.enabled = false;
                }
            }
        }

        private bool EnableSingleTrackByTag(
            string trackTag,
            List<(Renderer Renderer, bool WasEnabled)> savedRenderers) {
            if (TryParseTagIndex(trackTag, "D", out int dIdx) && dIdx < _mountedFx.CompiledDecals.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledDecals[dIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "E", out int eIdx) && eIdx < _mountedFx.CompiledEmitters.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledEmitters[eIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "S", out int sIdx) && sIdx < _mountedFx.CompiledSlashes.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledSlashes[sIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "T", out int tIdx) && tIdx < _mountedFx.CompiledTrails.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledTrails[tIdx].TrailRenderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "RB", out int rbIdx) && rbIdx < _mountedFx.CompiledRibbonTrails.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledRibbonTrails[rbIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "B", out int bIdx) && bIdx < _mountedFx.CompiledBeams.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledBeams[bIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "MA", out int maIdx) && maIdx < _mountedFx.CompiledMeshArrays.Count) {
                FxCompiledMeshArray ma = _mountedFx.CompiledMeshArrays[maIdx];
                bool any = false;
                if (ma.PreviewRenderers != null) {
                    for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                        if (RestoreRendererIfOriginallyEnabled(ma.PreviewRenderers[k], savedRenderers)) {
                            any = true;
                        }
                    }
                }

                if (ma.CapPreviewRenderers != null) {
                    for (int k = 0; k < ma.CapPreviewRenderers.Length; k++) {
                        if (RestoreRendererIfOriginallyEnabled(ma.CapPreviewRenderers[k], savedRenderers)) {
                            any = true;
                        }
                    }
                }

                return any;
            }

            if (TryParseTagIndex(trackTag, "M", out int mIdx) && mIdx < _mountedFx.CompiledMeshes3D.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledMeshes3D[mIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "SH", out int shIdx) && shIdx < _mountedFx.CompiledShields.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledShields[shIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "BS", out int bsIdx) && bsIdx < _mountedFx.CompiledBoundMeshShells.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledBoundMeshShells[bsIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "GF", out int gfIdx) && gfIdx < _mountedFx.CompiledGpuFields.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledGpuFields[gfIdx].Renderer, savedRenderers);
            }

            if (TryParseTagIndex(trackTag, "OS", out int osIdx) && osIdx < _mountedFx.CompiledOuterShells.Count) {
                return RestoreRendererIfOriginallyEnabled(_mountedFx.CompiledOuterShells[osIdx].Renderer, savedRenderers);
            }

            return false;
        }

        private static bool TryParseTagIndex(string tag, string prefix, out int zeroBasedIndex) {
            zeroBasedIndex = -1;
            if (!tag.StartsWith(prefix, StringComparison.Ordinal)) {
                return false;
            }

            if (!int.TryParse(tag.Substring(prefix.Length), out int oneBased) || oneBased <= 0) {
                return false;
            }

            zeroBasedIndex = oneBased - 1;
            return true;
        }

        private static bool RestoreRendererIfOriginallyEnabled(
            Renderer r,
            List<(Renderer Renderer, bool WasEnabled)> savedRenderers) {
            if (r == null) {
                return false;
            }

            for (int i = 0; i < savedRenderers.Count; i++) {
                if (ReferenceEquals(savedRenderers[i].Renderer, r)) {
                    r.enabled = savedRenderers[i].WasEnabled;
                    return savedRenderers[i].WasEnabled;
                }
            }

            return false;
        }

        private static bool RestoreLightIfOriginallyEnabled(
            Light l,
            List<(Light Light, bool WasEnabled)> savedLights) {
            if (l == null) {
                return false;
            }

            for (int i = 0; i < savedLights.Count; i++) {
                if (ReferenceEquals(savedLights[i].Light, l)) {
                    l.enabled = savedLights[i].WasEnabled;
                    return savedLights[i].WasEnabled;
                }
            }

            return false;
        }

        private static void RestoreSavedRenderersAndLights(
            List<(Renderer Renderer, bool WasEnabled)> savedRenderers,
            List<(Light Light, bool WasEnabled)> savedLights) {
            for (int i = 0; i < savedRenderers.Count; i++) {
                if (savedRenderers[i].Renderer != null) {
                    savedRenderers[i].Renderer.enabled = savedRenderers[i].WasEnabled;
                }
            }

            for (int i = 0; i < savedLights.Count; i++) {
                if (savedLights[i].Light != null) {
                    savedLights[i].Light.enabled = savedLights[i].WasEnabled;
                }
            }
        }

        public OverdrawMeasurement MeasureOverdraw(
            int width = 128,
            int height = 128,
            StagePerspective perspective = StagePerspective.TopDownIso,
            float distance = -1f,
            bool excludeFlatGroundDecalsFromCoverage = false,
            bool useAutoFrame = true) {
            return MeasureOverdraw(
                width,
                height,
                perspective,
                distance,
                excludeFlatGroundDecalsFromCoverage,
                useAutoFrame,
                unsupportedShadersOut: null);
        }

        public OverdrawMeasurement MeasureOverdraw(
            int width,
            int height,
            StagePerspective perspective,
            float distance,
            bool excludeFlatGroundDecalsFromCoverage,
            bool useAutoFrame,
            List<UnsupportedOverdrawShaderEntry> unsupportedShadersOut) {
            float aspect = width / (float)Mathf.Max(1, height);
            bool effectiveAutoFrame = useAutoFrame && distance <= 0f;
            float effectiveDistance = effectiveAutoFrame ? -1f : ResolveCompactMicroFxDistance(distance, perspective);
            SetCameraPerspective(perspective, effectiveDistance, default, aspect, effectiveAutoFrame);
            OverdrawMeasurement result = CaptureOverdrawFromCurrentCameraInternal(
                width,
                height,
                excludeFlatGroundDecalsFromCoverage,
                capturePixels: false,
                out _);
            if (unsupportedShadersOut != null) {
                CopyUnsupportedOverdrawShaders(unsupportedShadersOut);
            }

            return result;
        }

        public OverdrawMeasurement MeasureOverdrawFromCurrentCamera(
            int width = 128,
            int height = 128,
            bool excludeFlatGroundDecalsFromCoverage = false) {
            return CaptureOverdrawFromCurrentCameraInternal(
                width,
                height,
                excludeFlatGroundDecalsFromCoverage,
                capturePixels: false,
                out _);
        }

        public OverdrawMeasurement CaptureOverdrawPixels(
            int width,
            int height,
            StagePerspective perspective,
            float distance,
            bool excludeFlatGroundDecalsFromCoverage,
            out Color[] rawPixels,
            bool useAutoFrame = true) {
            float aspect = width / (float)Mathf.Max(1, height);
            bool effectiveAutoFrame = useAutoFrame && distance <= 0f;
            float effectiveDistance = effectiveAutoFrame ? -1f : ResolveCompactMicroFxDistance(distance, perspective);
            SetCameraPerspective(perspective, effectiveDistance, default, aspect, effectiveAutoFrame);
            return CaptureOverdrawFromCurrentCameraInternal(
                width,
                height,
                excludeFlatGroundDecalsFromCoverage,
                capturePixels: true,
                out rawPixels);
        }

        public OverdrawMeasurement CaptureOverdrawPixelsFromCurrentCamera(
            int width,
            int height,
            bool excludeFlatGroundDecalsFromCoverage,
            out Color[] rawPixels) {
            return CaptureOverdrawFromCurrentCameraInternal(
                width,
                height,
                excludeFlatGroundDecalsFromCoverage,
                capturePixels: true,
                out rawPixels);
        }

        private RenderTexture EnsureHdrIntermediateRt(int width, int height, StageAntiAliasingMode aaMode, bool interactiveCap) {
            int targetW;
            int targetH;
            int targetMsaa;
            if (interactiveCap) {
                targetW = width;
                targetH = height;
                if (targetW > MaxInteractiveViewportPixels || targetH > MaxInteractiveViewportPixels) {
                    float scale = MaxInteractiveViewportPixels / (float)Mathf.Max(targetW, targetH);
                    targetW = Mathf.Max(1, Mathf.RoundToInt(targetW * scale));
                    targetH = Mathf.Max(1, Mathf.RoundToInt(targetH * scale));
                }

                targetMsaa = 1;
            } else {
                targetW = aaMode == StageAntiAliasingMode.Ssaa2x ? Mathf.Min(width * 2, MaxSsaaWidth) : width;
                targetH = aaMode == StageAntiAliasingMode.Ssaa2x ? Mathf.Min(height * 2, MaxSsaaHeight) : height;
                targetMsaa = aaMode == StageAntiAliasingMode.Msaa4x ? 4 : 1;
            }

            if (_hdrIntermediateRt != null &&
                (_hdrIntermediateRt.width != targetW ||
                 _hdrIntermediateRt.height != targetH ||
                 _hdrIntermediateRt.antiAliasing != targetMsaa)) {
                _hdrIntermediateRt.Release();
                UnityEngine.Object.DestroyImmediate(_hdrIntermediateRt);
                _hdrIntermediateRt = null;
            }

            if (_hdrIntermediateRt == null) {
                RenderTextureFormat hdrFormat = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR)
                    ? RenderTextureFormat.DefaultHDR
                    : RenderTextureFormat.ARGBHalf;
                _hdrIntermediateRt = new RenderTexture(targetW, targetH, 24, hdrFormat, RenderTextureReadWrite.Linear) {
                    name = "FxStudio_BeautyHdrIntermediateRT",
                    antiAliasing = targetMsaa,
                    filterMode = FilterMode.Bilinear
                };
            }

            if (!_hdrIntermediateRt.IsCreated()) {
                _hdrIntermediateRt.Create();
            }

            return _hdrIntermediateRt;
        }

        public void RenderOverdrawHeatmapToTarget(
            RenderTexture destinationRt,
            float budgetMaxLayers,
            bool excludeFlatGroundDecalsFromCoverage = false,
            float channelMode = 0f) {
            EnsureNotDisposed();
            if (destinationRt == null) {
                throw new FxStudioBuildException("Destination RenderTexture cannot be null.");
            }

            if (_overdrawHeatmapBlitMaterial == null) {
                throw new FxStudioBuildException("Missing FxStudio/Editor/OverdrawHeatmapBlit material.");
            }

            if (!destinationRt.IsCreated()) {
                destinationRt.Create();
            }

            int w = destinationRt.width;
            int h = destinationRt.height;
            if (_mountedFx == null) {
                _lastUnsupportedOverdrawShaders.Clear();
                RenderTexture prevActive = RenderTexture.active;
                try {
                    RenderTexture.active = destinationRt;
                    GL.Clear(clearDepth: true, clearColor: true, new Color(0.1098f, 0.1216f, 0.1412f, 1f));
                } finally {
                    RenderTexture.active = prevActive;
                }

                return;
            }

            EnsureOverdrawTargets(w, h, allocateReadbackTex: false);
            long startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            RenderOverdrawRawPass(w, h, excludeFlatGroundDecalsFromCoverage);
            _overdrawHeatmapBlitMaterial.SetFloat(PropBudgetMax, Mathf.Max(1f, budgetMaxLayers));
            _overdrawHeatmapBlitMaterial.SetFloat(PropChannelMode, channelMode);
            Graphics.Blit(_overdrawTempRt, destinationRt, _overdrawHeatmapBlitMaterial, pass: 0);
            long endTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            _lastPreviewRenderMs = (float)((endTimestamp - startTimestamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        private void EnsureOverdrawTargets(int width, int height, bool allocateReadbackTex = true) {
            bool useFloat32 = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat) &&
                              SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat);
            RenderTextureFormat targetRtFormat = useFloat32 ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGBHalf;
            TextureFormat targetReadFormat = useFloat32 ? TextureFormat.RGBAFloat : TextureFormat.RGBAHalf;

            if (_overdrawTempRt == null ||
                _overdrawTempRt.width != width ||
                _overdrawTempRt.height != height ||
                _overdrawTempRt.format != targetRtFormat) {
                if (_overdrawTempRt != null) {
                    _overdrawTempRt.Release();
                    UnityEngine.Object.DestroyImmediate(_overdrawTempRt);
                }

                _overdrawTempRt = new RenderTexture(width, height, 24, targetRtFormat, RenderTextureReadWrite.Linear) {
                    name = "FxStudio_OverdrawTempRT",
                    antiAliasing = 1,
                    hideFlags = HideFlags.HideAndDontSave
                };
                _overdrawTempRt.Create();
            } else if (!_overdrawTempRt.IsCreated()) {
                _overdrawTempRt.Create();
            }

            if (!allocateReadbackTex) {
                return;
            }

            if (_overdrawReadTex == null ||
                _overdrawReadTex.width != width ||
                _overdrawReadTex.height != height ||
                _overdrawReadTex.format != targetReadFormat) {
                if (_overdrawReadTex != null) {
                    UnityEngine.Object.DestroyImmediate(_overdrawReadTex);
                }

                _overdrawReadTex = new Texture2D(width, height, targetReadFormat, mipChain: false, linear: true) {
                    name = "FxStudio_OverdrawReadTex",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            int expectedPixels = width * height;
            if (_overdrawPixelScratch == null || _overdrawPixelScratch.Length != expectedPixels) {
                _overdrawPixelScratch = new Color[expectedPixels];
            }
        }

        private void RenderOverdrawRawPass(int width, int height, bool excludeFlatGroundDecalsFromCoverage) {
            _lastUnsupportedOverdrawShaders.Clear();
            var savedMaterials = new List<(Renderer Renderer, Material OriginalMaterial, bool WasEnabled)>(18);
            var savedShaderLods = new List<(Shader Shader, int PrevMaxLod)>(8);
            Material prevFloorMat = _floorRenderer != null ? _floorRenderer.sharedMaterial : null;

            RenderTexture prevCamTarget = _camera.targetTexture;
            Color prevBg = _camera.backgroundColor;
            bool prevHdr = _camera.allowHDR;
            bool prevMsaa = _camera.allowMSAA;
            float prevAspect = _camera.aspect;
#if FXSTUDIO_HAS_URP
            bool prevPost = _urpCamData != null && _urpCamData.renderPostProcessing;
            AntialiasingMode prevUrpAa = _urpCamData != null ? _urpCamData.antialiasing : AntialiasingMode.None;
#endif

            try {
                if (_floorRenderer != null) {
                    _floorRenderer.sharedMaterial = _overdrawStageMaskMaterial;
                }

                if (_dummyRig.CasterShadowRenderer != null) {
                    savedMaterials.Add((_dummyRig.CasterShadowRenderer, _dummyRig.CasterShadowRenderer.sharedMaterial, _dummyRig.CasterShadowRenderer.enabled));
                    _dummyRig.CasterShadowRenderer.enabled = false;
                }

                if (_dummyRig.TargetShadowRenderer != null) {
                    savedMaterials.Add((_dummyRig.TargetShadowRenderer, _dummyRig.TargetShadowRenderer.sharedMaterial, _dummyRig.TargetShadowRenderer.enabled));
                    _dummyRig.TargetShadowRenderer.enabled = false;
                }

                if (_dummyRig.TelegraphRingRenderer != null) {
                    savedMaterials.Add((_dummyRig.TelegraphRingRenderer, _dummyRig.TelegraphRingRenderer.sharedMaterial, _dummyRig.TelegraphRingRenderer.enabled));
                    _dummyRig.TelegraphRingRenderer.enabled = false;
                }

                if (_dummyRig.RingTargetShadowRenderers != null) {
                    for (int i = 0; i < _dummyRig.RingTargetShadowRenderers.Count; i++) {
                        Renderer r = _dummyRig.RingTargetShadowRenderers[i];
                        if (r != null) {
                            savedMaterials.Add((r, r.sharedMaterial, r.enabled));
                            r.enabled = false;
                        }
                    }
                }

                for (int i = 0; i < _dummyRig.CasterRenderers.Count; i++) {
                    Renderer r = _dummyRig.CasterRenderers[i];
                    if (r != null) {
                        savedMaterials.Add((r, r.sharedMaterial, r.enabled));
                        r.sharedMaterial = _overdrawStageMaskMaterial;
                    }
                }

                for (int i = 0; i < _dummyRig.TargetRenderers.Count; i++) {
                    Renderer r = _dummyRig.TargetRenderers[i];
                    if (r != null) {
                        savedMaterials.Add((r, r.sharedMaterial, r.enabled));
                        r.sharedMaterial = _overdrawStageMaskMaterial;
                    }
                }

                if (_dummyRig.RingTargetRenderers != null) {
                    for (int i = 0; i < _dummyRig.RingTargetRenderers.Count; i++) {
                        Renderer r = _dummyRig.RingTargetRenderers[i];
                        if (r != null) {
                            savedMaterials.Add((r, r.sharedMaterial, r.enabled));
                            r.sharedMaterial = _overdrawStageMaskMaterial;
                        }
                    }
                }

                var emitters = _mountedFx.CompiledEmitters;
                for (int i = 0; i < emitters.Count; i++) {
                    ParticleSystemRenderer r = emitters[i].Renderer;
                    if (r != null) {
                        bool wasActiveAndEnabled = r.enabled && r.gameObject.activeInHierarchy;
                        savedMaterials.Add((r, r.sharedMaterial, r.enabled));
                        bool isOpaque = emitters[i].Spec.CustomShaderBlendMode == BlendModeKind.Opaque ||
                                        IsOpaqueMaterial(r.sharedMaterial);
                        if (isOpaque) {
                            r.sharedMaterial = _overdrawStageMaskMaterial;
                        } else if (IsFxStudioOverdrawShader(r.sharedMaterial != null ? r.sharedMaterial.shader : null)) {
                            Shader sh = r.sharedMaterial.shader;
                            if (!ContainsSavedShader(savedShaderLods, sh)) {
                                savedShaderLods.Add((sh, sh.maximumLOD));
                            }

                            sh.maximumLOD = 100;
                        } else {
                            if (wasActiveAndEnabled && emitters[i].ParticleSystem != null && emitters[i].ParticleSystem.particleCount > 0) {
                                _lastUnsupportedOverdrawShaders.Add(new UnsupportedOverdrawShaderEntry(
                                    r.gameObject.name,
                                    DescribeShaderName(r.sharedMaterial),
                                    isParticleEmitter: true,
                                    trackIndex: i));
                            }

                            r.enabled = false;
                        }
                    }
                }

                var nonParticles = _mountedFx.NonParticleRenderers;
                for (int i = 0; i < nonParticles.Count; i++) {
                    Renderer r = nonParticles[i];
                    if (r == null) {
                        continue;
                    }

                    bool wasActiveAndEnabled = r.enabled && r.gameObject.activeInHierarchy;
                    savedMaterials.Add((r, r.sharedMaterial, r.enabled));
                    bool isGroundDecal = r.gameObject.name.StartsWith("Decal_", StringComparison.Ordinal);
                    if (excludeFlatGroundDecalsFromCoverage && isGroundDecal) {
                        r.enabled = false;
                    } else if (IsOpaqueMaterial(r.sharedMaterial)) {
                        r.sharedMaterial = _overdrawStageMaskMaterial;
                    } else if (IsFxStudioOverdrawShader(r.sharedMaterial != null ? r.sharedMaterial.shader : null)) {
                        Shader sh = r.sharedMaterial.shader;
                        if (!ContainsSavedShader(savedShaderLods, sh)) {
                            savedShaderLods.Add((sh, sh.maximumLOD));
                        }

                        sh.maximumLOD = 100;
                    } else {
                        if (wasActiveAndEnabled) {
                            _lastUnsupportedOverdrawShaders.Add(new UnsupportedOverdrawShaderEntry(
                                r.gameObject.name,
                                DescribeShaderName(r.sharedMaterial),
                                isParticleEmitter: false,
                                trackIndex: i));
                        }

                        r.enabled = false;
                    }
                }

                _camera.targetTexture = _overdrawTempRt;
                _camera.aspect = width / (float)Mathf.Max(1, height);
                _camera.backgroundColor = Color.black;
                _camera.allowHDR = true;
                _camera.allowMSAA = false;
#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = false;
                    _urpCamData.antialiasing = AntialiasingMode.None;
                }
#endif
                _camera.Render();
            } finally {
                for (int i = 0; i < savedShaderLods.Count; i++) {
                    if (savedShaderLods[i].Shader != null) {
                        savedShaderLods[i].Shader.maximumLOD = savedShaderLods[i].PrevMaxLod;
                    }
                }

                for (int i = 0; i < savedMaterials.Count; i++) {
                    var item = savedMaterials[i];
                    if (item.Renderer != null) {
                        item.Renderer.sharedMaterial = item.OriginalMaterial;
                        item.Renderer.enabled = item.WasEnabled;
                    }
                }

                if (_floorRenderer != null) {
                    _floorRenderer.sharedMaterial = prevFloorMat;
                }

                _camera.targetTexture = prevCamTarget;
                _camera.backgroundColor = prevBg;
                _camera.allowHDR = prevHdr;
                _camera.allowMSAA = prevMsaa;
                _camera.aspect = prevAspect;
#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.renderPostProcessing = prevPost;
                    _urpCamData.antialiasing = prevUrpAa;
                }
#endif
            }
        }

        private static string DescribeShaderName(Material mat) {
            if (mat == null) {
                return "<MissingMaterial>";
            }

            if (mat.shader == null) {
                return "<MissingShader>";
            }

            return !string.IsNullOrEmpty(mat.shader.name) ? mat.shader.name : "<UnnamedShader>";
        }

        private OverdrawMeasurement CaptureOverdrawFromCurrentCameraInternal(
            int width,
            int height,
            bool excludeFlatGroundDecalsFromCoverage,
            bool capturePixels,
            out Color[] outPixels) {
            EnsureNotDisposed();
            outPixels = null;
            if (_mountedFx == null) {
                _lastUnsupportedOverdrawShaders.Clear();
                return new OverdrawMeasurement(0f, 0f, 0f, 0, width * height);
            }

            EnsureOverdrawTargets(width, height, allocateReadbackTex: true);
            RenderTexture rt = _overdrawTempRt;
            Texture2D readTex = _overdrawReadTex;
            RenderTexture prevActive = RenderTexture.active;

            try {
                RenderOverdrawRawPass(width, height, excludeFlatGroundDecalsFromCoverage);

                RenderTexture.active = rt;
                readTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

                int pixelCount;
                if (readTex.format == TextureFormat.RGBAFloat) {
                    NativeArray<Color> rawNative = readTex.GetRawTextureData<Color>();
                    pixelCount = Mathf.Min(rawNative.Length, _overdrawPixelScratch.Length);
                    rawNative.Slice(0, pixelCount).CopyTo(_overdrawPixelScratch);
                } else {
                    Color[] fallbackPixels = readTex.GetPixels();
                    pixelCount = Mathf.Min(fallbackPixels.Length, _overdrawPixelScratch.Length);
                    Array.Copy(fallbackPixels, _overdrawPixelScratch, pixelCount);
                }

                if (capturePixels) {
                    var copy = new Color[pixelCount];
                    Array.Copy(_overdrawPixelScratch, copy, pixelCount);
                    outPixels = copy;
                }

                float peakHardLayers = 0f;
                float sumHardActiveLayers = 0f;
                int hardActiveCount = 0;

                float peakSoftLayers = 0f;
                float sumSoftActiveLayers = 0f;
                int softActiveCount = 0;

                float rawPeakLayers = 0f;
                int visibleActiveCount = 0;

                const int histBuckets = 64;
                Span<int> hardHist = stackalloc int[histBuckets];
                Span<int> softHist = stackalloc int[histBuckets];

                for (int i = 0; i < pixelCount; i++) {
                    Color px = _overdrawPixelScratch[i];
                    float hard = Mathf.Max(0f, px.r * 32.0f);
                    float soft = Mathf.Max(0f, px.g * 32.0f);
                    float raw = Mathf.Max(0f, px.b * 32.0f);

                    if (raw > rawPeakLayers) {
                        rawPeakLayers = raw;
                    }

                    if (hard + soft > 0.25f) {
                        visibleActiveCount++;
                    }

                    if (hard > 0.25f) {
                        hardActiveCount++;
                        sumHardActiveLayers += hard;
                        if (hard > peakHardLayers) {
                            peakHardLayers = hard;
                        }

                        int bin = Mathf.Clamp(Mathf.FloorToInt(hard * 2f), 0, histBuckets - 1);
                        hardHist[bin]++;
                    }

                    if (soft > 0.25f) {
                        softActiveCount++;
                        sumSoftActiveLayers += soft;
                        if (soft > peakSoftLayers) {
                            peakSoftLayers = soft;
                        }

                        int bin = Mathf.Clamp(Mathf.FloorToInt(soft * 2f), 0, histBuckets - 1);
                        softHist[bin]++;
                    }
                }

                float p95Hard = ComputePercentileFromHistogram(hardHist, hardActiveCount, 0.95f, peakHardLayers);
                float p95Soft = ComputePercentileFromHistogram(softHist, softActiveCount, 0.95f, peakSoftLayers);

                int totalPixels = Mathf.Max(1, pixelCount);
                float meanHardActive = hardActiveCount > 0 ? sumHardActiveLayers / hardActiveCount : 0f;
                float meanSoftActive = softActiveCount > 0 ? sumSoftActiveLayers / softActiveCount : 0f;
                float coverage = visibleActiveCount / (float)totalPixels;
                return new OverdrawMeasurement(
                    peakHardLayers,
                    meanHardActive,
                    coverage,
                    visibleActiveCount,
                    totalPixels,
                    peakHardLayers,
                    meanHardActive,
                    p95Hard,
                    peakSoftLayers,
                    meanSoftActive,
                    p95Soft,
                    rawPeakLayers);
            } finally {
                RenderTexture.active = prevActive;
            }
        }

        private static bool ContainsSavedShader(
            List<(Shader Shader, int PrevMaxLod)> savedLods,
            Shader target) {
            for (int i = 0; i < savedLods.Count; i++) {
                if (ReferenceEquals(savedLods[i].Shader, target)) {
                    return true;
                }
            }

            return false;
        }

        private void UpdateCinematicFloorLights() {
            if (_floorMaterial == null) {
                return;
            }

            bool isReflectiveShowcase = _activeLighting == StageLightingPreset.CinematicArena ||
                                        _activeLighting == StageLightingPreset.VoidShowcase;
            if (!isReflectiveShowcase || _mountedFx == null) {
                _floorMaterial.SetFloat(PropFxCharge, 0f);
                _floorMaterial.SetColor(PropFloorChargeColor, Color.black);
                _floorMaterial.SetColor(PropFxBounceColor, Color.clear);
                for (int i = 0; i < PropPulseLightCol.Length; i++) {
                    _floorMaterial.SetColor(PropPulseLightCol[i], Color.clear);
                }

                return;
            }

            float charge = _mountedFx.CurrentCharge;
            _floorMaterial.SetFloat(PropFxCharge, charge);
            Color chargeTint = _mountedFx.HasPalette
                ? Color.Lerp(_mountedFx.ActivePalette.MidBody, _mountedFx.ActivePalette.CoreHot, Mathf.Clamp01(0.35f + charge * 0.65f)).linear
                : new Color(0.92f, 0.94f, 1.0f, 1.0f);
            chargeTint.a = 1f;
            _floorMaterial.SetColor(PropFloorChargeColor, chargeTint);

            int slot = 0;
            var lights = _mountedFx.CompiledLights;
            for (int i = 0; i < lights.Count && slot < PropPulseLightCol.Length; i++) {
                FxCompiledLight cl = lights[i];
                if (cl.IsMuted || cl.Light == null || !cl.Light.enabled || cl.Light.intensity <= 0.01f) {
                    continue;
                }

                Vector3 lp = cl.Light.transform.position;
                float range = Mathf.Max(1f, cl.Light.range);
                float rawIntensity = Mathf.Max(0f, cl.Light.intensity);
                float compressedIntensity = rawIntensity / (1f + rawIntensity * 0.42f);
                Color lin = cl.Light.color.linear * compressedIntensity;
                lin.a = 1f;
                _floorMaterial.SetVector(PropPulseLightPos[slot], new Vector4(lp.x, Mathf.Max(0.25f, lp.y), lp.z, range));
                _floorMaterial.SetColor(PropPulseLightCol[slot], lin);
                slot++;
            }

            if (slot < PropPulseLightCol.Length) {
                _impactLightsScratch.Clear();
                _mountedFx.GatherActiveImpactLights(_impactLightsScratch, PropPulseLightCol.Length - slot);
                for (int i = 0; i < _impactLightsScratch.Count && slot < PropPulseLightCol.Length; i++) {
                    var il = _impactLightsScratch[i];
                    _floorMaterial.SetVector(PropPulseLightPos[slot], new Vector4(il.worldPos.x, Mathf.Max(0.25f, il.worldPos.y), il.worldPos.z, il.range));
                    _floorMaterial.SetColor(PropPulseLightCol[slot], il.linearColor);
                    slot++;
                }
            }

            for (int i = slot; i < PropPulseLightCol.Length; i++) {
                _floorMaterial.SetColor(PropPulseLightCol[i], Color.clear);
            }

            bool hasActiveFxVisual = false;
            Vector3 bounceCenter = Vector3.zero;
            int bounceSamples = 0;

            var emitters = _mountedFx.CompiledEmitters;
            for (int i = 0; i < emitters.Count; i++) {
                FxCompiledEmitter ce = emitters[i];
                if (!ce.IsMuted && ce.Renderer != null && ce.Renderer.enabled &&
                    ce.ParticleSystem != null && ce.ParticleSystem.particleCount > 0) {
                    hasActiveFxVisual = true;
                    bounceCenter += ce.ParticleSystem.transform.position;
                    bounceSamples++;
                }
            }

            var nonParticles = _mountedFx.NonParticleRenderers;
            for (int i = 0; i < nonParticles.Count; i++) {
                Renderer r = nonParticles[i];
                if (r != null && r.enabled) {
                    hasActiveFxVisual = true;
                    bounceCenter += r.bounds.center;
                    bounceSamples++;
                }
            }

            if (hasActiveFxVisual && bounceSamples > 0) {
                Vector3 avgPos = bounceCenter / bounceSamples;
                float radius = Mathf.Max(2.8f, _mountedFx.Blueprint.Meta.BoundsHintRadius * 1.45f);
                Color hdrColor;
                if (_mountedFx.HasPalette) {
                    FxPalette pal = _mountedFx.ActivePalette;
                    hdrColor = Color.Lerp(pal.MidBody, pal.CoreHot, 0.35f).linear;
                    hdrColor *= Mathf.Clamp(pal.HdrIntensity * 0.30f, 0.25f, 1.05f);
                } else {
                    hdrColor = new Color(0.55f, 0.58f, 0.64f, 1f);
                }

                hdrColor.a = 1f;
                _floorMaterial.SetVector(PropFxBouncePos, new Vector4(avgPos.x, Mathf.Clamp(avgPos.y, 0.35f, 2.5f), avgPos.z, radius));
                _floorMaterial.SetColor(PropFxBounceColor, hdrColor);
            } else {
                _floorMaterial.SetColor(PropFxBounceColor, Color.clear);
            }
        }

        private static readonly int PropSrcBlend = Shader.PropertyToID("_SrcBlend");

        private void CaptureBloomState(out float intensity, out float threshold, out bool active) {
#if FXSTUDIO_HAS_URP
            if (_bloomEffect != null) {
                intensity = _bloomEffect.intensity.value;
                threshold = _bloomEffect.threshold.value;
                active = _bloomEffect.active;
                return;
            }
#endif
            intensity = 0f;
            threshold = _baseBloomThreshold;
            active = false;
        }

        private void RestoreBloomState(float intensity, float threshold, bool active) {
#if FXSTUDIO_HAS_URP
            if (_bloomEffect != null) {
                _bloomEffect.active = active;
                _bloomEffect.intensity.Override(intensity);
                _bloomEffect.threshold.Override(threshold);
            }
#endif
        }

        private static bool IsFxStudioOverdrawShader(Shader sh) {
            return sh != null &&
                   sh.subshaderCount > 1 &&
                   sh.name != null &&
                   sh.name.StartsWith("FxStudio/", StringComparison.Ordinal);
        }

        private static bool IsOpaqueMaterial(Material mat) {
            if (mat == null) {
                return false;
            }

            if (mat.HasProperty(PropSrcBlend) && mat.HasProperty(PropDstBlend)) {
                float src = mat.GetFloat(PropSrcBlend);
                float dst = mat.GetFloat(PropDstBlend);
                if (Mathf.Approximately(dst, 0f)) {
                    return Mathf.Approximately(src, 1f);
                }
            }

            return string.Equals(mat.GetTag("RenderType", false, string.Empty), "Opaque", StringComparison.OrdinalIgnoreCase);
        }

        private static float ComputePercentileFromHistogram(
            ReadOnlySpan<int> hist,
            int totalActive,
            float percentile01,
            float fallbackPeak) {
            if (totalActive <= 0) {
                return 0f;
            }

            int targetRank = Mathf.CeilToInt(totalActive * Mathf.Clamp01(percentile01));
            int cumulative = 0;
            for (int b = 0; b < hist.Length; b++) {
                cumulative += hist[b];
                if (cumulative >= targetRank) {
                    float bucketVal = (b + 1) * 0.5f;
                    return Mathf.Min(bucketVal, fallbackPeak);
                }
            }

            return fallbackPeak;
        }

        public float ComputeProjectedActorHeightRatio(Camera camera = null) {
            Camera cam = camera != null ? camera : _camera;
            if (cam == null || _dummyRig == null) {
                return -1f;
            }

            Transform actor = null;
            if (_dummyRig.CasterRoot != null && _dummyRig.CasterRoot.gameObject.activeSelf) {
                actor = _dummyRig.CasterRoot;
            } else if (_dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf) {
                actor = _dummyRig.TargetRoot;
            } else if (_dummyRig.TargetRingRoot != null &&
                       _dummyRig.TargetRingRoot.gameObject.activeSelf &&
                       _dummyRig.RingTargetRoots != null) {
                for (int i = 0; i < _dummyRig.RingTargetRoots.Count; i++) {
                    if (_dummyRig.RingTargetRoots[i] != null) {
                        actor = _dummyRig.RingTargetRoots[i];
                        break;
                    }
                }
            }

            if (actor == null) {
                return -1f;
            }

            Vector3 foot = actor.position;
            Vector3 head = foot + new Vector3(0f, 1.80f, 0f);
            Vector3 vpFoot = cam.WorldToViewportPoint(foot);
            Vector3 vpHead = cam.WorldToViewportPoint(head);
            if (vpFoot.z <= 0f && vpHead.z <= 0f) {
                return 0f;
            }

            return Mathf.Clamp01(Mathf.Abs(vpHead.y - vpFoot.y));
        }

        private static Vector3 GetBoundsCorner(Vector3 min, Vector3 max, int index) {
            return new Vector3(
                (index & 1) != 0 ? max.x : min.x,
                (index & 2) != 0 ? max.y : min.y,
                (index & 4) != 0 ? max.z : min.z);
        }

        private static bool IsFiniteBounds(Bounds b) {
            return IsFiniteVec(b.min) && IsFiniteVec(b.max) && b.size.sqrMagnitude > 1e-8f;
        }

        private static bool IsFiniteVec(Vector3 v) {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                   !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                   !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }
    }
}
