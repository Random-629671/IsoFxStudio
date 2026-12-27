using FxStudio.Builders;
using UnityEngine;
using UnityEngine.Rendering;
#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Runtime {
    public sealed class IsoFxUrpPostReceiver : MonoBehaviour {
        private const int MaxActivePunches = 8;

        private struct ActiveOpticalPunch {
            public float Elapsed;
            public float Duration;
            public float ChromaticAmp;
            public float VignettePulse;
            public float ExposureFlash;
            public float RadialSpeedlinesAmp;
            public float InvertFlashDuration;
            public float RadialBlurAmp;
            public float ChromaticSplitAmp;
            public float AnamorphicFlareAmp;
            public float SlashSplitAngleDeg;
            public float SlashSplitOffset;
            public float BloomBoost;
            public float BloomThresholdDrop;
            public float FovKickDeg;
            public bool HasWorldCenter;
            public Vector3 WorldCenter;
            public string FullscreenShaderKey;
        }

        [SerializeField] private Volume _targetVolume;
        [SerializeField] private Camera _targetCamera;
        [SerializeField] private string _fullscreenShaderKey;
        [SerializeField] private bool _autoTickInUpdate = true;

        private readonly ActiveOpticalPunch[] _punches = new ActiveOpticalPunch[MaxActivePunches];
        private int _activeCount;
        private float _punchClock;
        private bool _hadRuntimeOpticalPunch;
        private Camera _kickedCamera;
        private bool _hasCameraFovModified;
        private bool _baseCameraWasOrtho;
        private float _baseCameraFov;
        private float _baseCameraOrthoSize;

#if FXSTUDIO_HAS_URP
        private ChromaticAberration _chromatic;
        private Vignette _vignette;
        private ColorAdjustments _colorAdjustments;
        private Bloom _bloom;
        private bool _hasBaseline;
        private bool _wasModified;
        private bool _chromaticModified;
        private bool _vignetteModified;
        private bool _exposureModified;
        private bool _bloomModified;
        private bool _baseChromaticOverride;
        private float _baseChromatic;
        private bool _baseVignetteOverride;
        private float _baseVignette;
        private bool _baseExposureOverride;
        private float _baseExposure;
        private bool _baseBloomIntensityOverride;
        private float _baseBloomIntensity;
        private bool _baseBloomThresholdOverride;
        private float _baseBloomThreshold;
#endif

        public bool AutoTickInUpdate {
            get => _autoTickInUpdate;
            set => _autoTickInUpdate = value;
        }

        public Camera TargetCamera {
            get => _targetCamera;
            set => _targetCamera = value;
        }

        public string FullscreenShaderKey {
            get => _fullscreenShaderKey;
            set => _fullscreenShaderKey = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private void Awake() {
            if (_targetVolume == null) {
                _targetVolume = GetComponent<Volume>();
            }

            BindVolumeComponents();
        }

        private void OnEnable() {
            IsoFx.OnHitFrame -= HandleHitFrame;
            IsoFx.OnHitFrame += HandleHitFrame;
            BindVolumeComponents();
        }

        private void OnDisable() {
            IsoFx.OnHitFrame -= HandleHitFrame;
            _activeCount = 0;
            _hadRuntimeOpticalPunch = false;
            IsoFxOpticalPunchState.ClearRuntimeValues();
            RestoreBaseline();
        }

        private void Update() {
            if (!_autoTickInUpdate) {
                return;
            }

            if (_activeCount == 0 && !HasAnyActiveRuntimeBloomBoost()) {
                if (_hadRuntimeOpticalPunch) {
                    IsoFxOpticalPunchState.ClearRuntimeValues();
                    _hadRuntimeOpticalPunch = false;
                }

#if FXSTUDIO_HAS_URP
                if (_wasModified || _hasCameraFovModified) {
                    RestoreBaseline();
                }
#else
                if (_hasCameraFovModified) {
                    RestoreCameraFov();
                }
#endif
                return;
            }

            Step(Time.unscaledDeltaTime);
        }

        public void TriggerPunch(float chromaticAmp, float vignettePulse, float exposureFlash, float duration) {
            TriggerPunch(chromaticAmp, vignettePulse, exposureFlash, duration, 0f, 0f, 0f);
        }

        public void TriggerPunch(
            float chromaticAmp,
            float vignettePulse,
            float exposureFlash,
            float duration,
            float radialSpeedlinesAmp,
            float invertFlashDuration,
            float radialBlurAmp) {
            TriggerPunch(
                chromaticAmp,
                vignettePulse,
                exposureFlash,
                duration,
                radialSpeedlinesAmp,
                invertFlashDuration,
                radialBlurAmp,
                chromaticSplitAmp: 0f,
                anamorphicFlareAmp: 0f,
                slashSplitAngleDeg: 0f,
                slashSplitOffset: 0f,
                hasWorldCenter: false,
                worldCenter: default);
        }

        public void TriggerPunch(
            float chromaticAmp,
            float vignettePulse,
            float exposureFlash,
            float duration,
            float radialSpeedlinesAmp,
            float invertFlashDuration,
            float radialBlurAmp,
            float chromaticSplitAmp,
            float anamorphicFlareAmp,
            float slashSplitAngleDeg,
            float slashSplitOffset,
            bool hasWorldCenter = false,
            Vector3 worldCenter = default,
            float bloomBoost = 0f,
            float bloomThresholdDrop = 0f,
            float fovKickDeg = 0f,
            string fullscreenShaderKey = null) {
            float effectiveDuration = duration > 1e-4f
                ? duration
                : (Mathf.Abs(fovKickDeg) > 1e-4f ? 0.24f : 0f);
            float maxWindow = Mathf.Max(effectiveDuration, invertFlashDuration);
            if (maxWindow <= 1e-4f) {
                return;
            }

            if (chromaticAmp <= 1e-4f &&
                vignettePulse <= 1e-4f &&
                Mathf.Abs(exposureFlash) <= 1e-4f &&
                radialSpeedlinesAmp <= 1e-4f &&
                invertFlashDuration <= 1e-4f &&
                radialBlurAmp <= 1e-4f &&
                chromaticSplitAmp <= 1e-4f &&
                anamorphicFlareAmp <= 1e-4f &&
                slashSplitOffset <= 1e-4f &&
                bloomBoost <= 1e-4f &&
                bloomThresholdDrop <= 1e-4f &&
                Mathf.Abs(fovKickDeg) <= 1e-4f) {
                return;
            }

            int targetIdx = _activeCount < MaxActivePunches ? _activeCount++ : FindLeastRemainingSlot();
            _punches[targetIdx] = new ActiveOpticalPunch {
                Elapsed = 0f,
                Duration = effectiveDuration,
                ChromaticAmp = chromaticAmp,
                VignettePulse = vignettePulse,
                ExposureFlash = exposureFlash,
                RadialSpeedlinesAmp = radialSpeedlinesAmp,
                InvertFlashDuration = invertFlashDuration,
                RadialBlurAmp = radialBlurAmp,
                ChromaticSplitAmp = chromaticSplitAmp,
                AnamorphicFlareAmp = anamorphicFlareAmp,
                SlashSplitAngleDeg = slashSplitAngleDeg,
                SlashSplitOffset = slashSplitOffset,
                BloomBoost = bloomBoost,
                BloomThresholdDrop = bloomThresholdDrop,
                FovKickDeg = fovKickDeg,
                HasWorldCenter = hasWorldCenter,
                WorldCenter = worldCenter,
                FullscreenShaderKey = string.IsNullOrWhiteSpace(fullscreenShaderKey) ? null : fullscreenShaderKey.Trim()
            };
        }

        public void Step(float deltaTime) {
            GatherActiveRuntimeBloomDeltas(out float runtimeBloomBoost, out float runtimeBloomThreshDrop);
            bool hasRuntimeBloom = runtimeBloomBoost > 1e-4f || runtimeBloomThreshDrop > 1e-4f;
            if (_activeCount == 0 && !hasRuntimeBloom) {
                IsoFxOpticalPunchState.ClearRuntimeValues();
                _hadRuntimeOpticalPunch = false;
                RestoreBaseline();
                return;
            }

            float dt = Mathf.Max(0f, deltaTime);
            _punchClock += dt;
            float sumChromatic = 0f;
            float sumVignette = 0f;
            float sumExposure = 0f;
            float sumFovKickDeg = 0f;
            float maxSpeedlines = 0f;
            float maxInvert = 0f;
            float maxRadialBlur = 0f;
            float maxChromaticSplit = 0f;
            float maxAnamorphicFlare = 0f;
            float bestSlashAngleDeg = 0f;
            float maxSlashOffset = 0f;
            float sumBloomBoost = 0f;
            float maxBloomThreshDrop = 0f;
            float bestScreenWeight = -1f;
            float bestShaderKeyWeight = -1f;
            bool bestHasWorldCenter = false;
            Vector3 bestWorldCenter = Vector3.zero;
            string bestFullscreenShaderKey = null;
            bool evaluatedAnyPunch = false;

            for (int i = _activeCount - 1; i >= 0; i--) {
                ActiveOpticalPunch p = _punches[i];
                float maxWindow = Mathf.Max(p.Duration, p.InvertFlashDuration);

                if (p.Elapsed < maxWindow) {
                    evaluatedAnyPunch = true;
                    OpticalPunchSample sample = ActCueSpec.EvaluateOpticalPunchAtOffset(
                        p.Elapsed,
                        p.ChromaticAmp,
                        p.VignettePulse,
                        p.ExposureFlash,
                        p.Duration,
                        p.RadialSpeedlinesAmp,
                        p.InvertFlashDuration,
                        p.RadialBlurAmp,
                        p.ChromaticSplitAmp,
                        p.AnamorphicFlareAmp,
                        p.SlashSplitAngleDeg,
                        p.SlashSplitOffset,
                        p.BloomBoost,
                        p.BloomThresholdDrop,
                        p.FovKickDeg);

                    sumChromatic += sample.Chromatic;
                    sumVignette += sample.Vignette;
                    sumExposure += sample.Exposure;
                    sumFovKickDeg += sample.FovKickDeg;
                    sumBloomBoost += sample.BloomBoost;
                    if (sample.BloomThresholdDrop > maxBloomThreshDrop) maxBloomThreshDrop = sample.BloomThresholdDrop;
                    if (sample.RadialSpeedlines > maxSpeedlines) maxSpeedlines = sample.RadialSpeedlines;
                    if (sample.InvertFlash > maxInvert) maxInvert = sample.InvertFlash;
                    if (sample.RadialBlur > maxRadialBlur) maxRadialBlur = sample.RadialBlur;
                    if (sample.ChromaticSplit > maxChromaticSplit) maxChromaticSplit = sample.ChromaticSplit;
                    if (sample.AnamorphicFlare > maxAnamorphicFlare) maxAnamorphicFlare = sample.AnamorphicFlare;
                    if (sample.SlashSplitOffset > maxSlashOffset) {
                        maxSlashOffset = sample.SlashSplitOffset;
                        bestSlashAngleDeg = sample.SlashSplitAngleDeg;
                    }

                    float screenWeight = sample.RadialSpeedlines + sample.InvertFlash + sample.RadialBlur +
                                         sample.ChromaticSplit + sample.AnamorphicFlare + sample.SlashSplitOffset * 6f;
                    if (screenWeight > bestScreenWeight) {
                        bestScreenWeight = screenWeight;
                        if (p.HasWorldCenter) {
                            bestHasWorldCenter = true;
                            bestWorldCenter = p.WorldCenter;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(p.FullscreenShaderKey) && screenWeight > bestShaderKeyWeight) {
                        bestShaderKeyWeight = screenWeight;
                        bestFullscreenShaderKey = p.FullscreenShaderKey;
                    }
                }

                float nextElapsed = p.Elapsed + dt;
                if (nextElapsed >= maxWindow) {
                    int lastIdx = _activeCount - 1;
                    if (i != lastIdx) {
                        _punches[i] = _punches[lastIdx];
                    }

                    _activeCount--;
                    continue;
                }

                p.Elapsed = nextElapsed;
                _punches[i] = p;
            }

            float combinedBloomBoost = Mathf.Max(sumBloomBoost, runtimeBloomBoost);
            float combinedBloomDrop = Mathf.Max(maxBloomThreshDrop, runtimeBloomThreshDrop);
            bool hasScreenAmp = maxSpeedlines > 1e-4f ||
                                maxInvert > 1e-4f ||
                                maxRadialBlur > 1e-4f ||
                                maxChromaticSplit > 1e-4f ||
                                maxAnamorphicFlare > 1e-4f ||
                                maxSlashOffset > 1e-4f;

            if (!evaluatedAnyPunch || !hasScreenAmp) {
                IsoFxOpticalPunchState.ClearRuntimeValues();
                _hadRuntimeOpticalPunch = false;
            } else {
                string resolvedShaderKey = !string.IsNullOrWhiteSpace(bestFullscreenShaderKey)
                    ? bestFullscreenShaderKey
                    : (!string.IsNullOrWhiteSpace(_fullscreenShaderKey) ? _fullscreenShaderKey : null);
                IsoFxOpticalPunchState.SetRuntimeValues(
                    maxSpeedlines,
                    maxInvert,
                    maxRadialBlur,
                    _punchClock,
                    maxChromaticSplit,
                    maxAnamorphicFlare,
                    bestSlashAngleDeg,
                    maxSlashOffset,
                    bestHasWorldCenter,
                    bestWorldCenter,
                    resolvedShaderKey);
                _hadRuntimeOpticalPunch = true;
            }

            if (!evaluatedAnyPunch && combinedBloomBoost <= 1e-4f && combinedBloomDrop <= 1e-4f) {
                RestoreBaseline();
            } else {
                ApplyPunchDelta(sumChromatic, sumVignette, sumExposure, combinedBloomBoost, combinedBloomDrop, sumFovKickDeg);
            }
        }

        private void HandleHitFrame(IsoFxActCueEvent evt) {
            if (evt.OpticalPunchDuration <= 1e-4f &&
                evt.OpticalInvertFlashDuration <= 1e-4f &&
                Mathf.Abs(evt.OpticalFovKickDeg) <= 1e-4f) {
                return;
            }

            TriggerPunch(
                evt.OpticalChromaticAmp,
                evt.OpticalVignettePulse,
                evt.OpticalExposureFlash,
                evt.OpticalPunchDuration,
                evt.OpticalRadialSpeedlinesAmp,
                evt.OpticalInvertFlashDuration,
                evt.OpticalRadialBlurAmp,
                evt.OpticalChromaticSplitAmp,
                evt.OpticalAnamorphicFlareAmp,
                evt.OpticalSlashSplitAngleDeg,
                evt.OpticalSlashSplitOffset,
                hasWorldCenter: true,
                worldCenter: evt.ImpactWorldPosition,
                bloomBoost: evt.OpticalBloomBoost,
                bloomThresholdDrop: evt.OpticalBloomThresholdDrop,
                fovKickDeg: evt.OpticalFovKickDeg);
        }

        private int FindLeastRemainingSlot() {
            int bestIdx = 0;
            float minRemaining = float.MaxValue;
            for (int i = 0; i < _activeCount; i++) {
                float maxWindow = Mathf.Max(_punches[i].Duration, _punches[i].InvertFlashDuration);
                float rem = maxWindow - _punches[i].Elapsed;
                if (rem < minRemaining) {
                    minRemaining = rem;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        private void BindVolumeComponents() {
#if FXSTUDIO_HAS_URP
            if (_targetVolume == null) {
                return;
            }

            bool isPlaying = Application.isPlaying;
            VolumeProfile profile = isPlaying ? _targetVolume.profile : _targetVolume.sharedProfile;
            if (profile == null) {
                return;
            }

            if (!profile.TryGet(out _chromatic) && isPlaying) {
                _chromatic = profile.Add<ChromaticAberration>(overrides: false);
            }

            if (!profile.TryGet(out _vignette) && isPlaying) {
                _vignette = profile.Add<Vignette>(overrides: false);
            }

            if (!profile.TryGet(out _colorAdjustments) && isPlaying) {
                _colorAdjustments = profile.Add<ColorAdjustments>(overrides: false);
            }

            if (!profile.TryGet(out _bloom) && isPlaying) {
                _bloom = profile.Add<Bloom>(overrides: false);
            }

            if (!_hasBaseline) {
                _baseChromaticOverride = _chromatic != null && _chromatic.intensity.overrideState;
                _baseChromatic = _chromatic != null ? _chromatic.intensity.value : 0f;
                _baseVignetteOverride = _vignette != null && _vignette.intensity.overrideState;
                _baseVignette = _vignette != null ? _vignette.intensity.value : 0f;
                _baseExposureOverride = _colorAdjustments != null && _colorAdjustments.postExposure.overrideState;
                _baseExposure = _colorAdjustments != null ? _colorAdjustments.postExposure.value : 0f;
                _baseBloomIntensityOverride = _bloom != null && _bloom.intensity.overrideState;
                _baseBloomIntensity = _bloom != null ? _bloom.intensity.value : 0f;
                _baseBloomThresholdOverride = _bloom != null && _bloom.threshold.overrideState;
                _baseBloomThreshold = _bloom != null ? _bloom.threshold.value : 0.9f;
                _hasBaseline = true;
            }
#endif
        }

        private static bool HasAnyActiveRuntimeBloomBoost() {
            if (IsoFxRuntimeManager.HasInstance) {
                var active = IsoFxRuntimeManager.Instance.ActiveInstances;
                for (int i = 0; i < active.Count; i++) {
                    IsoFxInstance inst = active[i];
                    if (inst != null && (inst.CurrentBloomBoost > 1e-4f || inst.CurrentBloomThresholdDrop > 1e-4f)) {
                        return true;
                    }
                }
            }

            return IsoFxBakedAnimator.HasAnyActiveBloomBoost();
        }

        private static void GatherActiveRuntimeBloomDeltas(out float maxBoost, out float maxThreshDrop) {
            maxBoost = 0f;
            maxThreshDrop = 0f;

            if (IsoFxRuntimeManager.HasInstance) {
                var active = IsoFxRuntimeManager.Instance.ActiveInstances;
                for (int i = 0; i < active.Count; i++) {
                    IsoFxInstance inst = active[i];
                    if (inst == null) {
                        continue;
                    }

                    if (inst.CurrentBloomBoost > maxBoost) {
                        maxBoost = inst.CurrentBloomBoost;
                    }

                    if (inst.CurrentBloomThresholdDrop > maxThreshDrop) {
                        maxThreshDrop = inst.CurrentBloomThresholdDrop;
                    }
                }
            }

            IsoFxBakedAnimator.GatherActiveBloomDeltas(ref maxBoost, ref maxThreshDrop);
        }

        private void ApplyPunchDelta(
            float chromaticDelta,
            float vignetteDelta,
            float exposureDelta,
            float bloomBoostDelta,
            float bloomThresholdDropDelta,
            float fovKickDelta) {
            ApplyCameraFovKick(fovKickDelta);
#if FXSTUDIO_HAS_URP
            if (_targetVolume == null) {
                return;
            }

            if (!_hasBaseline) {
                BindVolumeComponents();
            }

            if (_chromatic != null && Mathf.Abs(chromaticDelta) > 1e-4f) {
                _chromatic.intensity.Override(Mathf.Clamp01(_baseChromatic + chromaticDelta));
                _chromaticModified = true;
            } else if (_chromatic != null && _chromaticModified) {
                _chromatic.intensity.value = _baseChromatic;
                _chromatic.intensity.overrideState = _baseChromaticOverride;
                _chromaticModified = false;
            }

            if (_vignette != null && Mathf.Abs(vignetteDelta) > 1e-4f) {
                _vignette.intensity.Override(Mathf.Clamp01(_baseVignette + vignetteDelta));
                _vignetteModified = true;
            } else if (_vignette != null && _vignetteModified) {
                _vignette.intensity.value = _baseVignette;
                _vignette.intensity.overrideState = _baseVignetteOverride;
                _vignetteModified = false;
            }

            if (_colorAdjustments != null && Mathf.Abs(exposureDelta) > 1e-4f) {
                _colorAdjustments.postExposure.Override(_baseExposure + exposureDelta);
                _exposureModified = true;
            } else if (_colorAdjustments != null && _exposureModified) {
                _colorAdjustments.postExposure.value = _baseExposure;
                _colorAdjustments.postExposure.overrideState = _baseExposureOverride;
                _exposureModified = false;
            }

            if (_bloom != null && (bloomBoostDelta > 1e-4f || bloomThresholdDropDelta > 1e-4f)) {
                if (bloomBoostDelta > 1e-4f) {
                    _bloom.intensity.Override(Mathf.Clamp(_baseBloomIntensity + bloomBoostDelta, 0f, 4.0f));
                } else {
                    _bloom.intensity.value = _baseBloomIntensity;
                    _bloom.intensity.overrideState = _baseBloomIntensityOverride;
                }

                if (bloomThresholdDropDelta > 1e-4f) {
                    _bloom.threshold.Override(Mathf.Clamp(_baseBloomThreshold - bloomThresholdDropDelta, 0.25f, 2.0f));
                } else {
                    _bloom.threshold.value = _baseBloomThreshold;
                    _bloom.threshold.overrideState = _baseBloomThresholdOverride;
                }

                _bloomModified = true;
            } else if (_bloom != null && _bloomModified) {
                _bloom.intensity.value = _baseBloomIntensity;
                _bloom.intensity.overrideState = _baseBloomIntensityOverride;
                _bloom.threshold.value = _baseBloomThreshold;
                _bloom.threshold.overrideState = _baseBloomThresholdOverride;
                _bloomModified = false;
            }

            _wasModified = _chromaticModified || _vignetteModified || _exposureModified || _bloomModified;
#endif
        }

        private void ApplyCameraFovKick(float fovKickDelta) {
            float clampedKick = Mathf.Clamp(fovKickDelta, -12.0f, 12.0f);
            if (Mathf.Abs(clampedKick) <= 1e-4f) {
                if (_hasCameraFovModified) {
                    RestoreCameraFov();
                }

                return;
            }

            Camera cam = _targetCamera != null ? _targetCamera : Camera.main;
            if (cam == null) {
                if (_hasCameraFovModified) {
                    RestoreCameraFov();
                }

                return;
            }

            if (_hasCameraFovModified && _kickedCamera != cam) {
                RestoreCameraFov();
            }

            if (!_hasCameraFovModified) {
                _kickedCamera = cam;
                _baseCameraWasOrtho = cam.orthographic;
                _baseCameraFov = cam.fieldOfView;
                _baseCameraOrthoSize = cam.orthographicSize;
                _hasCameraFovModified = true;
            }

            if (_kickedCamera != null) {
                if (_kickedCamera.orthographic) {
                    float scaleFactor = Mathf.Clamp(1f + clampedKick / 60f, 0.5f, 1.5f);
                    _kickedCamera.orthographicSize = Mathf.Max(0.1f, _baseCameraOrthoSize * scaleFactor);
                } else {
                    _kickedCamera.fieldOfView = Mathf.Clamp(_baseCameraFov + clampedKick, 5f, 170f);
                }
            }
        }

        private void RestoreCameraFov() {
            if (!_hasCameraFovModified) {
                return;
            }

            if (_kickedCamera != null) {
                if (_baseCameraWasOrtho && _kickedCamera.orthographic) {
                    _kickedCamera.orthographicSize = _baseCameraOrthoSize;
                } else if (!_baseCameraWasOrtho && !_kickedCamera.orthographic) {
                    _kickedCamera.fieldOfView = _baseCameraFov;
                }
            }

            _kickedCamera = null;
            _hasCameraFovModified = false;
        }

        private void RestoreBaseline() {
            RestoreCameraFov();
#if FXSTUDIO_HAS_URP
            if (!_hasBaseline || !_wasModified) {
                return;
            }

            if (_chromatic != null) {
                _chromatic.intensity.value = _baseChromatic;
                _chromatic.intensity.overrideState = _baseChromaticOverride;
            }

            if (_vignette != null) {
                _vignette.intensity.value = _baseVignette;
                _vignette.intensity.overrideState = _baseVignetteOverride;
            }

            if (_colorAdjustments != null) {
                _colorAdjustments.postExposure.value = _baseExposure;
                _colorAdjustments.postExposure.overrideState = _baseExposureOverride;
            }

            if (_bloom != null) {
                _bloom.intensity.value = _baseBloomIntensity;
                _bloom.intensity.overrideState = _baseBloomIntensityOverride;
                _bloom.threshold.value = _baseBloomThreshold;
                _bloom.threshold.overrideState = _baseBloomThresholdOverride;
            }

            _chromaticModified = false;
            _vignetteModified = false;
            _exposureModified = false;
            _bloomModified = false;
            _wasModified = false;
#endif
        }
    }
}
