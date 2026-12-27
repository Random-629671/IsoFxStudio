using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Editor.Staging {
    public readonly struct OverdrawMeasurement {
        public float PeakLayers { get; }
        public float MeanActiveLayers { get; }
        public float ScreenCoverageRatio { get; }
        public int ActivePixelCount { get; }
        public int TotalPixelCount { get; }
        public float PeakHardLayers { get; }
        public float MeanHardActiveLayers { get; }
        public float P95HardLayers { get; }
        public float PeakSoftHaloLayers { get; }
        public float MeanSoftHaloLayers { get; }
        public float P95SoftHaloLayers { get; }
        public float RawGeometryPeakLayers { get; }

        public OverdrawMeasurement(
            float peakLayers,
            float meanActiveLayers,
            float screenCoverageRatio,
            int activePixelCount,
            int totalPixelCount)
            : this(
                peakLayers,
                meanActiveLayers,
                screenCoverageRatio,
                activePixelCount,
                totalPixelCount,
                peakLayers,
                meanActiveLayers,
                peakLayers,
                0f,
                0f,
                0f,
                peakLayers) {
        }

        public OverdrawMeasurement(
            float peakHardLayers,
            float meanHardActiveLayers,
            float screenCoverageRatio,
            int activePixelCount,
            int totalPixelCount,
            float peakLayers,
            float meanActiveLayers,
            float p95HardLayers,
            float peakSoftHaloLayers,
            float meanSoftHaloLayers,
            float p95SoftHaloLayers,
            float rawGeometryPeakLayers) {
            PeakLayers = peakLayers;
            MeanActiveLayers = meanActiveLayers;
            ScreenCoverageRatio = screenCoverageRatio;
            ActivePixelCount = activePixelCount;
            TotalPixelCount = totalPixelCount;
            PeakHardLayers = peakHardLayers;
            MeanHardActiveLayers = meanHardActiveLayers;
            P95HardLayers = p95HardLayers;
            PeakSoftHaloLayers = peakSoftHaloLayers;
            MeanSoftHaloLayers = meanSoftHaloLayers;
            P95SoftHaloLayers = p95SoftHaloLayers;
            RawGeometryPeakLayers = rawGeometryPeakLayers;
        }
    }

    public readonly struct FxSweepBoundsResult {
        public bool HasValidBounds { get; }
        public Bounds WorldBounds { get; }
        public Vector3 RecommendedFocus { get; }
        public float MaxRadialExtent { get; }
        public Bounds HeroBounds { get; }
        public bool HasHeroBounds { get; }
        public Bounds FramingBounds { get; }

        public FxSweepBoundsResult(
            bool hasValidBounds,
            Bounds worldBounds,
            Vector3 recommendedFocus,
            float maxRadialExtent)
            : this(
                hasValidBounds,
                worldBounds,
                recommendedFocus,
                maxRadialExtent,
                default,
                false,
                worldBounds) {
        }

        public FxSweepBoundsResult(
            bool hasValidBounds,
            Bounds worldBounds,
            Vector3 recommendedFocus,
            float maxRadialExtent,
            Bounds heroBounds,
            bool hasHeroBounds,
            Bounds framingBounds) {
            HasValidBounds = hasValidBounds;
            WorldBounds = worldBounds;
            RecommendedFocus = recommendedFocus;
            MaxRadialExtent = maxRadialExtent;
            HeroBounds = heroBounds;
            HasHeroBounds = hasHeroBounds;
            FramingBounds = framingBounds;
        }
    }

    public readonly struct PreviewPresentation {
        public FxPreviewMode ResolvedMode { get; }
        public bool ShowCaster { get; }
        public bool ShowTarget { get; }
        public bool SimulateProjectileFlight { get; }
        public bool ShowTargetRing { get; }

        public PreviewPresentation(
            FxPreviewMode resolvedMode,
            bool showCaster,
            bool showTarget,
            bool simulateProjectileFlight)
            : this(resolvedMode, showCaster, showTarget, simulateProjectileFlight, showTargetRing: false) {
        }

        public PreviewPresentation(
            FxPreviewMode resolvedMode,
            bool showCaster,
            bool showTarget,
            bool simulateProjectileFlight,
            bool showTargetRing) {
            ResolvedMode = resolvedMode;
            ShowCaster = showCaster;
            ShowTarget = showTarget;
            SimulateProjectileFlight = simulateProjectileFlight;
            ShowTargetRing = showTargetRing;
        }
    }

    public sealed partial class IsoStagingRig : IDisposable {
        private readonly Scene _previewScene;
        private readonly PreviewStageProfile _profile;
        private readonly bool _ownsProfile;
        private readonly Vector3 _baseTargetLocalPosition;
        private readonly FxTimeDriver _timeDriver = new FxTimeDriver();
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>(12);
        private readonly List<(Vector3 worldPos, float range, Color linearColor)> _impactLightsScratch =
            new List<(Vector3 worldPos, float range, Color linearColor)>(8);

        private GameObject _stageRoot;
        private Transform _contentPivot;
        private GameObject _floorObject;
        private MeshRenderer _floorRenderer;
        private Material _floorMaterial;
        private Material _casterMaterial;
        private Material _targetMaterial;
        private Material _contactShadowMaterial;
        private Material _overdrawStageMaskMaterial;
        private Material _overdrawHeatmapBlitMaterial;
        private RenderTexture _hdrIntermediateRt;
        private RenderTexture _overdrawTempRt;
        private Texture2D _overdrawReadTex;
        private Color[] _overdrawPixelScratch;

        private Light _keyLight;
        private Light _fillLight;
        private Camera _camera;
#if FXSTUDIO_HAS_URP
        private Volume _postVolume;
        private VolumeProfile _volumeProfile;
        private Bloom _bloomEffect;
        private Tonemapping _tonemappingEffect;
        private ChromaticAberration _chromaticAberrationEffect;
        private Vignette _vignetteEffect;
        private ColorAdjustments _colorAdjustmentsEffect;
        private UniversalAdditionalCameraData _urpCamData;
#endif

        private DummyActorRig _dummyRig;
        private ActPlaybackRig _actRig;
        private Transform _fxMount;
        private FxCompiledInstance _mountedFx;
        private StageLightingPreset _requestedLighting;
        private StageLightingPreset _activeLighting;
        private StageAntiAliasingMode _antiAliasingMode;
        private float _fxFacingYawDegrees;
        private float _lastEvaluatedFxTime;
        private float _lastEvaluatedWallTime;
        private float _lastContinuousSimTime;
        private uint _lastEvaluatedSeed = 1234u;
        private bool _lastEvaluatedActPlayback = true;
        private float _lastAppliedCameraDistance;
        private Vector3 _lastAppliedFocusWorld;
        private float _lastPreviewRenderMs;
        private bool _savedAmbientState;
        private AmbientMode _prevAmbientMode;
        private Color _prevAmbientSkyColor;
        private Color _prevAmbientEquatorColor;
        private Color _prevAmbientGroundColor;
        private Color _prevAmbientLight;
        private float _baseVignetteIntensity;
        private float _baseBloomIntensity;
        private float _baseBloomThreshold = 0.86f;
        private float _fovOverride;
        private bool _enableShowcaseCameraDynamics;
        private bool _enableProjectileFlightPreview = true;
        private bool _interactivePreviewMode;
        private bool _cameraAaDirty = true;
        private bool _disposed;
        private PreviewPresentation _activePresentation;
        private readonly Action<float> _previewSubstepCallback;
        private ActCueSpec _activeSubstepCue;
        private bool _activeSubstepActEnabled;
        private bool _mountedUsesDynamicActorSockets;
        private bool _hasCachedOpticalPunch;
        private OpticalPunchSample _cachedOpticalPunch;
        private float _cachedOpticalPunchTime;
        private Vector3 _cachedOpticalPunchWorldCenter;
        private readonly List<Vector3> _sweepParticlePositions = new List<Vector3>(512);
        private readonly List<float> _sweepParticleDistSq = new List<float>(512);
        private readonly List<(float MaxY, float Weight)> _sweepHeroMaxYSamples = new List<(float MaxY, float Weight)>(32);

        private bool _sweepCacheValid;
        private FxCompiledInstance _sweepCacheInstance;
        private uint _sweepCacheSeed;
        private bool _sweepCacheEnableAct;
        private bool _sweepCacheIncludeDummies;
        private bool _sweepCacheShowCaster;
        private bool _sweepCacheShowTarget;
        private bool _sweepCacheShowTargetRing;
        private float _sweepCacheFacingYaw;
        private float _sweepCacheDummyDistance;
        private float _sweepCacheVariantScale;
        private FxSweepBoundsResult _sweepCacheResult;

        public Scene PreviewScene => _previewScene;
        public PreviewStageProfile Profile => _profile;
        public Camera StageCamera => _camera;
        public DummyActorRig DummyRig => _dummyRig;
        public ActPlaybackRig ActRig => _actRig;
        public FxCompiledInstance MountedFx => _mountedFx;
        public StageLightingPreset RequestedLighting => _requestedLighting;
        public StageLightingPreset ActiveLighting => _activeLighting;
        public StageAntiAliasingMode AntiAliasingMode => _antiAliasingMode;
        public float FxFacingYawDegrees => _fxFacingYawDegrees;
        public float ActiveDummyDistance => _profile.ActiveDummyDistance;
        public float LastEvaluatedFxTime => _lastEvaluatedFxTime;
        public float LastAppliedCameraDistance => _lastAppliedCameraDistance;
        public Vector3 LastAppliedFocusWorld => _lastAppliedFocusWorld;
        public float LastPreviewRenderMs => _lastPreviewRenderMs;
        public bool EnableShowcaseCameraDynamics {
            get => _enableShowcaseCameraDynamics;
            set => _enableShowcaseCameraDynamics = value;
        }
        public bool InteractivePreviewMode {
            get => _interactivePreviewMode;
            set {
                if (_interactivePreviewMode == value) {
                    return;
                }

                _interactivePreviewMode = value;
                _cameraAaDirty = true;
                ApplyLightingPreset(_requestedLighting);
            }
        }
        public Vector3 FxMountWorldPosition => _fxMount != null ? _fxMount.position : Vector3.zero;
        public Quaternion FxMountWorldRotation => _fxMount != null ? _fxMount.rotation : Quaternion.identity;
        public PreviewPresentation ActivePresentation => _activePresentation;
        public bool EnableProjectileFlightPreview {
            get => _enableProjectileFlightPreview;
            set {
                if (_enableProjectileFlightPreview == value) {
                    return;
                }

                _enableProjectileFlightPreview = value;
                InvalidateSweepBoundsCache();
            }
        }
        public bool IsProjectileFlightActive =>
            _mountedFx != null &&
            _enableProjectileFlightPreview &&
            _activePresentation.SimulateProjectileFlight;
        public Action<float> PreviewSubstepCallback => _previewSubstepCallback;
        public bool IsDisposed => _disposed;

        public IsoStagingRig(PreviewStageProfile profile = null) {
            _previewSubstepCallback = ApplyPreviewMotionAtTime;
            PreviewStageProfile sourceProfile = profile != null
                ? profile
                : AssetDatabase.LoadAssetAtPath<PreviewStageProfile>(PreviewStageProfile.DefaultAssetPath);

            if (sourceProfile != null) {
                _profile = UnityEngine.Object.Instantiate(sourceProfile);
                _profile.name = $"{sourceProfile.name}_RuntimeCopy";
                _profile.hideFlags = HideFlags.HideAndDontSave;
                _ownsProfile = true;
            } else {
                _profile = PreviewStageProfile.CreateDefaultTransient();
                _ownsProfile = true;
            }

            _baseTargetLocalPosition = _profile.TargetLocalPosition;
            _antiAliasingMode = _profile.DefaultAntiAliasing;
            _lastAppliedCameraDistance = _profile.DefaultCameraDistance;
            _lastAppliedFocusWorld = _profile.FocusOffset;

            _previewScene = EditorSceneManager.NewPreviewScene();
            if (!_previewScene.IsValid()) {
                if (_ownsProfile && _profile != null) {
                    UnityEngine.Object.DestroyImmediate(_profile);
                }

                throw new FxStudioBuildException("Failed to create isolated Unity PreviewScene for IsoStagingRig.");
            }

            try {
                BuildMaterials();
                BuildStageHierarchy();
                ApplyLightingPreset(StageLightingPreset.NeutralStudio);
                SetAntiAliasingMode(_profile.DefaultAntiAliasing);
                SetCameraPerspective(StagePerspective.TopDownIso, _profile.DefaultCameraDistance);
            } catch {
                Dispose();
                throw;
            }
        }

        public void SetAntiAliasingMode(StageAntiAliasingMode mode) {
            EnsureNotDisposed();
            if (!Enum.IsDefined(typeof(StageAntiAliasingMode), mode)) {
                throw new FxStudioBuildException($"Unsupported StageAntiAliasingMode '{mode}'.");
            }

            if (_antiAliasingMode == mode && !_cameraAaDirty) {
                return;
            }

            _antiAliasingMode = mode;
            ApplyCameraAntiAliasingSettings(mode);
            _cameraAaDirty = false;
        }

        public void SetCameraFovOverride(float fovDegrees) {
            EnsureNotDisposed();
            _fovOverride = (!float.IsNaN(fovDegrees) && !float.IsInfinity(fovDegrees) && fovDegrees > 1f)
                ? Mathf.Clamp(fovDegrees, 18f, 75f)
                : 0f;
        }

        public void SetDummyDistance(float distanceMeters) {
            EnsureNotDisposed();
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters)) {
                throw new FxStudioBuildException($"Dummy distance must be finite, got {distanceMeters}.");
            }

            Vector3 nextTarget = distanceMeters <= 0f
                ? _baseTargetLocalPosition
                : new Vector3(
                    _profile.CasterLocalPosition.x,
                    _baseTargetLocalPosition.y,
                    _profile.CasterLocalPosition.z + Mathf.Clamp(distanceMeters, 1.0f, 8.0f));

            if ((nextTarget - _profile.TargetLocalPosition).sqrMagnitude <= 1e-6f) {
                return;
            }

            _profile.TargetLocalPosition = nextTarget;
            _dummyRig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);

            if (_mountedFx != null) {
                ResolveAnchorTransform(_mountedFx.Blueprint.Meta.AnchorMode, out Vector3 anchorWorldPos, out Quaternion anchorWorldRot);
                _fxMount.SetPositionAndRotation(anchorWorldPos, anchorWorldRot);
                SyncMountedSocketsFromDummyRig();
                SyncMountedBeamEndpointsFromDummyRig();
            }

            InvalidateSweepBoundsCache();
        }

        public void SetFxFacingYaw(float yawDegrees) {
            EnsureNotDisposed();
            if (float.IsNaN(yawDegrees) || float.IsInfinity(yawDegrees)) {
                throw new FxStudioBuildException($"FxFacingYawDegrees must be finite, got {yawDegrees}.");
            }

            float normalized = Mathf.Repeat(yawDegrees, 360f);
            if (normalized > 180f) {
                normalized -= 360f;
            }

            if (Mathf.Abs(normalized - _fxFacingYawDegrees) <= 1e-4f) {
                return;
            }

            _fxFacingYawDegrees = normalized;
            if (_contentPivot != null) {
                _contentPivot.localRotation = Quaternion.Euler(0f, _fxFacingYawDegrees, 0f);
            }

            if (_mountedFx != null) {
                SyncMountedSocketsFromDummyRig();
                SyncMountedBeamEndpointsFromDummyRig();
            }

            InvalidateSweepBoundsCache();
        }

        public void InvalidateSweepBoundsCache() {
            _sweepCacheValid = false;
        }

        public FxCompiledInstance MountDefinition(
            IFxDefinition definition,
            uint seed = 1u,
            FxPalette? paletteOverride = null,
            float scale = 1f) {
            EnsureNotDisposed();
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            UnmountFx();
            InvalidateSweepBoundsCache();

            if (_contentPivot != null) {
                _contentPivot.localRotation = Quaternion.Euler(0f, _fxFacingYawDegrees, 0f);
            }

            _dummyRig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
            ResolveAnchorTransform(definition.Meta.AnchorMode, out Vector3 anchorWorldPos, out Quaternion anchorWorldRot);
            _fxMount.SetPositionAndRotation(anchorWorldPos, anchorWorldRot);

            FxPalette? palette = paletteOverride ?? definition.DefaultPalette;
            var context = new FxContext(seed, palette, scale, isPreview: true);
            FxCompiledInstance compiled = FxBlueprintCompiler.Compile(definition, context, parent: null);

            try {
                if (compiled.RootObject.scene != _previewScene) {
                    SceneManager.MoveGameObjectToScene(compiled.RootObject, _previewScene);
                }

                compiled.RootTransform.SetParent(_fxMount, worldPositionStays: false);
                compiled.SyncFloorCollisionPlaneToWorldFloor(FxStudioPaths.FloorPlaneAnchorBias);
                _mountedFx = compiled;
                _activePresentation = ResolvePreviewPresentation(definition.Meta, compiled.Blueprint);
                _mountedUsesDynamicActorSockets = ComputeUsesDynamicActorSockets(definition.Meta, compiled.Blueprint);
                if (_activePresentation.ShowTargetRing) {
                    _dummyRig.SetTargetRingRadius(Mathf.Clamp(definition.Meta.BoundsHintRadius * 0.85f, 1.85f, 4.50f));
                } else {
                    _dummyRig.SetTargetRingRadius(DummyRigBuilder.TargetRingRadius);
                }

                _dummyRig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
                ApplyPreviewMotionAtTime(0f);

                UpdateCameraOpaqueRequirement(compiled);
                BindDummyPreviewMeshIfNeeded(compiled);
                SyncMountedSocketsFromDummyRig();

                bool showFloor = _floorObject == null || _floorObject.activeSelf;
                _dummyRig.SetVisibility(
                    showCaster: _activePresentation.ShowCaster,
                    showTarget: _activePresentation.ShowTarget,
                    showTargetRing: _activePresentation.ShowTargetRing);
                _dummyRig.SetShadowVisibility(
                    showFloor && _activePresentation.ShowCaster,
                    showFloor && _activePresentation.ShowTarget,
                    showFloor && _activePresentation.ShowTargetRing);
                if (_requestedLighting == StageLightingPreset.Auto) {
                    ApplyLightingPreset(StageLightingPreset.Auto);
                } else {
                    PushAmbientSettings(_profile.GetLightingSettings(_activeLighting));
                }

                EvaluateAtTime(0f, seed, enableActPlayback: true);
                return _mountedFx;
            } catch {
                if (ReferenceEquals(_mountedFx, compiled)) {
                    _mountedFx = null;
                }

                compiled.Dispose();
                throw;
            }
        }

        public void ResolveAnchorTransform(
            FxAnchorMode anchorMode,
            out Vector3 worldPos,
            out Quaternion worldRot) {
            Vector3 casterPos = _dummyRig != null && _dummyRig.CasterRoot != null
                ? _dummyRig.CasterRoot.position
                : _profile.CasterLocalPosition;
            Vector3 targetPos = _dummyRig != null && _dummyRig.TargetRoot != null
                ? _dummyRig.TargetRoot.position
                : _profile.TargetLocalPosition;

            Vector3 flatRay = targetPos - casterPos;
            flatRay.y = 0f;
            worldRot = flatRay.sqrMagnitude > 1e-6f
                ? Quaternion.LookRotation(flatRay.normalized, Vector3.up)
                : Quaternion.Euler(0f, _fxFacingYawDegrees, 0f);

            switch (anchorMode) {
                case FxAnchorMode.OriginGround:
                    worldPos = new Vector3(casterPos.x, 0f, casterPos.z);
                    break;
                case FxAnchorMode.CasterCenter:
                    worldPos = _dummyRig != null && _dummyRig.CasterCenterSocket != null
                        ? _dummyRig.CasterCenterSocket.position
                        : new Vector3(casterPos.x, 0.95f, casterPos.z);
                    break;
                case FxAnchorMode.CasterWeaponTip:
                    worldPos = _dummyRig != null && _dummyRig.CasterWeaponTipSocket != null
                        ? _dummyRig.CasterWeaponTipSocket.position
                        : new Vector3(casterPos.x + 0.30f, 0.86f, casterPos.z + 0.55f);
                    break;
                case FxAnchorMode.TargetFeet:
                    worldPos = _dummyRig != null && _dummyRig.TargetFeetSocket != null
                        ? _dummyRig.TargetFeetSocket.position
                        : new Vector3(targetPos.x, 0f, targetPos.z);
                    break;
                case FxAnchorMode.TargetCenter:
                    worldPos = _dummyRig != null && _dummyRig.TargetCenterSocket != null
                        ? _dummyRig.TargetCenterSocket.position
                        : new Vector3(targetPos.x, 0.95f, targetPos.z);
                    break;
                case FxAnchorMode.CasterToTargetRay:
                    worldPos = new Vector3(casterPos.x, 0f, casterPos.z);
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported FxAnchorMode '{anchorMode}'.");
            }
        }

        public void UnmountFx() {
            _hasCachedOpticalPunch = false;
            _cachedOpticalPunch = OpticalPunchSample.None;
            InvalidateSweepBoundsCache();
            _activePresentation = default;
            _activeSubstepCue = null;
            _activeSubstepActEnabled = false;
            _mountedUsesDynamicActorSockets = false;
            if (_mountedFx != null) {
                _mountedFx.Dispose();
                _mountedFx = null;
            }

            RestoreAmbientSettings();
            UpdateCameraOpaqueRequirement(null);
        }

        public void ApplyPreviewMotionAtTime(float fxTime) {
            if (_mountedFx == null || _fxMount == null) {
                return;
            }

            if (!IsProjectileFlightActive) {
                if (_activeSubstepActEnabled && _mountedUsesDynamicActorSockets && _actRig != null) {
                    _actRig.EvaluatePoseOnlyAtFxTime(fxTime, _activeSubstepCue);
                }

                ResolveAnchorTransform(_mountedFx.Blueprint.Meta.AnchorMode, out Vector3 restPos, out Quaternion restRot);
                _fxMount.SetPositionAndRotation(restPos, restRot);
                if (_activeSubstepActEnabled && _mountedUsesDynamicActorSockets) {
                    SyncMountedSocketsFromDummyRig();
                    SyncMountedBeamEndpointsFromDummyRig();
                }

                return;
            }

            FxMeta meta = _mountedFx.Blueprint.Meta;
            float dur = Mathf.Max(0.05f, meta.Duration);
            const float flightY = 0.95f;
            Vector3 localPos;
            Quaternion localRot;

            if (meta.IsLooping) {
                float radius = Mathf.Clamp(meta.BoundsHintRadius * 0.95f, 1.35f, 2.20f);
                float phase01 = Mathf.Repeat(Mathf.Max(0f, fxTime), dur) / dur;
                float angle = phase01 * Mathf.PI * 2f;
                float sinA = Mathf.Sin(angle);
                float cosA = Mathf.Cos(angle);
                localPos = new Vector3(radius * sinA, flightY, radius * cosA);
                Vector3 tangent = new Vector3(cosA, 0f, -sinA);
                localRot = Quaternion.LookRotation(tangent, Vector3.up);
            } else {
                float halfSpan = Mathf.Clamp(meta.BoundsHintRadius * 1.4f, 1.8f, 3.0f);
                float t01 = Mathf.Clamp01(Mathf.Max(0f, fxTime) / dur);
                localPos = new Vector3(0f, flightY, Mathf.Lerp(-halfSpan, halfSpan, t01));
                localRot = Quaternion.identity;
            }

            _fxMount.localPosition = localPos;
            _fxMount.localRotation = localRot;
        }

        public void SetStageVisibility(bool showFloor, bool showCaster, bool showTarget) {
            SetStageVisibility(showFloor, showCaster, showTarget, showTargetRing: false);
        }

        public void SetStageVisibility(bool showFloor, bool showCaster, bool showTarget, bool showTargetRing) {
            EnsureNotDisposed();
            bool casterChanged = _dummyRig.CasterRoot != null && _dummyRig.CasterRoot.gameObject.activeSelf != showCaster;
            bool targetChanged = _dummyRig.TargetRoot != null && _dummyRig.TargetRoot.gameObject.activeSelf != showTarget;
            bool ringChanged = _dummyRig.TargetRingRoot != null && _dummyRig.TargetRingRoot.gameObject.activeSelf != showTargetRing;

            if (_floorObject != null) {
                _floorObject.SetActive(showFloor);
            }

            _dummyRig.SetVisibility(showCaster, showTarget, showTargetRing);
            _dummyRig.SetShadowVisibility(showFloor && showCaster, showFloor && showTarget, showFloor && showTargetRing);

            if (casterChanged || targetChanged || ringChanged) {
                InvalidateSweepBoundsCache();
            }
        }

        public void EvaluateAtTime(
            float seconds,
            uint seed = 1u,
            bool enableActPlayback = true,
            FxFrameSnapshot outSnapshot = null,
            ActCueSpec cueOverride = null) {
            EnsureNotDisposed();
            _lastEvaluatedSeed = seed == 0u ? 1u : seed;
            _lastEvaluatedActPlayback = enableActPlayback;

            if (_mountedFx == null) {
                ApplyOpticalPunchToVolume(0f, null);
                ApplyDynamicBloomToVolume(0f, null);
                _actRig?.ResetActorMaterialFeedback();
                return;
            }

            float fxTime = Mathf.Max(0f, seconds);
            float wallTime = fxTime;
            _lastEvaluatedWallTime = wallTime;
            ActCueSpec activeCue = cueOverride ?? (_mountedFx.Blueprint.ActCues.Count > 0
                ? _mountedFx.Blueprint.ActCues[0]
                : null);

            if (enableActPlayback) {
                _actRig.EvaluateAtTime(fxTime, activeCue, _mountedFx.Blueprint.ActorStatusTints);
                ApplyOpticalPunchToVolume(fxTime, activeCue);
                fxTime = _actRig.EffectiveFxTime;
            } else {
                _dummyRig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
                _actRig.ResetActorMaterialFeedback();
                ApplyOpticalPunchToVolume(0f, null);
            }

            if (enableActPlayback && _mountedUsesDynamicActorSockets && _actRig != null && !IsProjectileFlightActive) {
                _actRig.EvaluatePoseOnlyAtFxTime(0f, activeCue);
                ResolveAnchorTransform(_mountedFx.Blueprint.Meta.AnchorMode, out Vector3 zeroPos, out Quaternion zeroRot);
                _fxMount.SetPositionAndRotation(zeroPos, zeroRot);
            }

            SyncMountedSocketsFromDummyRig();
            SyncMountedBeamEndpointsFromDummyRig();
            _lastEvaluatedFxTime = fxTime;
            _activeSubstepCue = activeCue;
            _activeSubstepActEnabled = enableActPlayback;
            try {
                _timeDriver.EvaluateAtTime(_mountedFx, seed, fxTime, outSnapshot, _previewSubstepCallback);
            } finally {
                _activeSubstepCue = null;
                _activeSubstepActEnabled = false;
                if (enableActPlayback && _mountedUsesDynamicActorSockets && _actRig != null) {
                    _actRig.EvaluateAtTime(wallTime, activeCue, _mountedFx.Blueprint.ActorStatusTints);
                    if (!IsProjectileFlightActive) {
                        ResolveAnchorTransform(_mountedFx.Blueprint.Meta.AnchorMode, out Vector3 restorePos, out Quaternion restoreRot);
                        _fxMount.SetPositionAndRotation(restorePos, restoreRot);
                    }

                    SyncMountedSocketsFromDummyRig();
                    SyncMountedBeamEndpointsFromDummyRig();
                }
            }

            float dur = Mathf.Max(0.01f, _mountedFx.Blueprint.Meta.Duration);
            _lastContinuousSimTime = _mountedFx.Blueprint.Meta.IsLooping
                ? dur + Mathf.Repeat(fxTime, dur)
                : fxTime;

            ApplyDynamicBloomToVolume(enableActPlayback ? wallTime : 0f, enableActPlayback ? activeCue : null);
            UpdateCinematicFloorLights();
        }

        public void AdvancePlaybackIncremental(
            float deltaWallSeconds,
            float targetWallSeconds,
            uint seed = 1u,
            bool enableActPlayback = true,
            FxFrameSnapshot outSnapshot = null,
            ActCueSpec cueOverride = null) {
            EnsureNotDisposed();
            _lastEvaluatedSeed = seed == 0u ? 1u : seed;
            _lastEvaluatedActPlayback = enableActPlayback;

            if (_mountedFx == null) {
                ApplyOpticalPunchToVolume(0f, null);
                ApplyDynamicBloomToVolume(0f, null);
                _actRig?.ResetActorMaterialFeedback();
                return;
            }

            float deltaWall = Mathf.Max(0f, deltaWallSeconds);
            float clampedWall = Mathf.Max(0f, targetWallSeconds);
            _lastEvaluatedWallTime = clampedWall;
            ActCueSpec activeCue = cueOverride ?? (_mountedFx.Blueprint.ActCues.Count > 0
                ? _mountedFx.Blueprint.ActCues[0]
                : null);

            float actBloomEvalTime = 0f;
            if (_mountedFx.Blueprint.Meta.IsLooping) {
                float dur = Mathf.Max(0.01f, _mountedFx.Blueprint.Meta.Duration);
                float wallMod = Mathf.Repeat(clampedWall, dur);
                actBloomEvalTime = wallMod;

                if (enableActPlayback) {
                    _actRig.EvaluateAtTime(wallMod, activeCue, _mountedFx.Blueprint.ActorStatusTints);
                    ApplyOpticalPunchToVolume(wallMod, activeCue);
                } else {
                    _dummyRig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
                    _actRig.ResetActorMaterialFeedback();
                    ApplyOpticalPunchToVolume(0f, null);
                }

                SyncMountedSocketsFromDummyRig();
                SyncMountedBeamEndpointsFromDummyRig();

                if (deltaWall > 1e-6f) {
                    _activeSubstepCue = activeCue;
                    _activeSubstepActEnabled = enableActPlayback;
                    try {
                        _timeDriver.StepIncremental(_mountedFx, deltaWall, _lastContinuousSimTime, _previewSubstepCallback);
                    } finally {
                        _activeSubstepCue = null;
                        _activeSubstepActEnabled = false;
                        if (enableActPlayback && _mountedUsesDynamicActorSockets && _actRig != null) {
                            _actRig.EvaluateAtTime(wallMod, activeCue, _mountedFx.Blueprint.ActorStatusTints);
                            if (!IsProjectileFlightActive) {
                                ResolveAnchorTransform(_mountedFx.Blueprint.Meta.AnchorMode, out Vector3 restorePos, out Quaternion restoreRot);
                                _fxMount.SetPositionAndRotation(restorePos, restoreRot);
                            }

                            SyncMountedSocketsFromDummyRig();
                            SyncMountedBeamEndpointsFromDummyRig();
                        }
                    }

                    _lastContinuousSimTime += deltaWall;
                    _lastEvaluatedFxTime = enableActPlayback
                        ? _actRig.EffectiveFxTime
                        : Mathf.Repeat(_lastContinuousSimTime, dur);
                } else {
                    float evalT = enableActPlayback
                        ? _actRig.EffectiveFxTime
                        : Mathf.Repeat(_lastContinuousSimTime, dur);
                    ApplyPreviewMotionAtTime(evalT);
                    _mountedFx.EvaluateNonParticleTracks(evalT, Mathf.Clamp01(evalT / dur));
                    _lastEvaluatedFxTime = evalT;
                }
            } else {
                float prevEffFxT = _lastEvaluatedFxTime;
                float effFxT;
                actBloomEvalTime = clampedWall;

                if (enableActPlayback) {
                    _actRig.EvaluateAtTime(clampedWall, activeCue, _mountedFx.Blueprint.ActorStatusTints);
                    ApplyOpticalPunchToVolume(clampedWall, activeCue);
                    effFxT = _actRig.EffectiveFxTime;
                } else {
                    _dummyRig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
                    _actRig.ResetActorMaterialFeedback();
                    ApplyOpticalPunchToVolume(0f, null);
                    effFxT = clampedWall;
                }

                SyncMountedSocketsFromDummyRig();
                SyncMountedBeamEndpointsFromDummyRig();

                float deltaFx = effFxT - prevEffFxT;
                if (deltaFx > 1e-6f) {
                    _activeSubstepCue = activeCue;
                    _activeSubstepActEnabled = enableActPlayback;
                    try {
                        _timeDriver.StepIncremental(_mountedFx, deltaFx, prevEffFxT, _previewSubstepCallback);
                    } finally {
                        _activeSubstepCue = null;
                        _activeSubstepActEnabled = false;
                        if (enableActPlayback && _mountedUsesDynamicActorSockets && _actRig != null) {
                            _actRig.EvaluateAtTime(clampedWall, activeCue, _mountedFx.Blueprint.ActorStatusTints);
                            if (!IsProjectileFlightActive) {
                                ResolveAnchorTransform(_mountedFx.Blueprint.Meta.AnchorMode, out Vector3 restorePos, out Quaternion restoreRot);
                                _fxMount.SetPositionAndRotation(restorePos, restoreRot);
                            }

                            SyncMountedSocketsFromDummyRig();
                            SyncMountedBeamEndpointsFromDummyRig();
                        }
                    }
                } else {
                    float evalDur = Mathf.Max(0.01f, _mountedFx.EffectiveDuration);
                    ApplyPreviewMotionAtTime(effFxT);
                    _mountedFx.EvaluateNonParticleTracks(effFxT, Mathf.Clamp01(effFxT / evalDur));
                }

                _lastEvaluatedFxTime = effFxT;
                _lastContinuousSimTime = effFxT;
            }

            if (outSnapshot != null) {
                FxTimeDriver.CollectSnapshot(_mountedFx, _lastEvaluatedFxTime, outSnapshot);
            }

            ApplyDynamicBloomToVolume(enableActPlayback ? actBloomEvalTime : 0f, enableActPlayback ? activeCue : null);
            UpdateCinematicFloorLights();
        }

        public float EvaluateActRigForAudit(float wallSeconds, ActCueSpec cueOverride = null) {
            EnsureNotDisposed();
            if (_mountedFx == null) {
                ApplyOpticalPunchToVolume(0f, null);
                _actRig?.ResetActorMaterialFeedback();
                return Mathf.Max(0f, wallSeconds);
            }

            float clampedWall = Mathf.Max(0f, wallSeconds);
            _lastEvaluatedWallTime = clampedWall;
            ActCueSpec activeCue = cueOverride ?? (_mountedFx.Blueprint.ActCues.Count > 0
                ? _mountedFx.Blueprint.ActCues[0]
                : null);

            _actRig.EvaluateAtTime(clampedWall, activeCue, _mountedFx.Blueprint.ActorStatusTints);
            ApplyOpticalPunchToVolume(clampedWall, activeCue);
            SyncMountedSocketsFromDummyRig();
            SyncMountedBeamEndpointsFromDummyRig();
            _lastEvaluatedFxTime = _actRig.EffectiveFxTime;
            ApplyPreviewMotionAtTime(_lastEvaluatedFxTime);
            return _lastEvaluatedFxTime;
        }

        public void SyncSocketsAndBeamsForAudit() {
            EnsureNotDisposed();
            if (_mountedFx == null) {
                return;
            }

            SyncMountedSocketsFromDummyRig();
            SyncMountedBeamEndpointsFromDummyRig();
        }

        public void CollectCurrentSnapshot(FxFrameSnapshot outSnapshot) {
            EnsureNotDisposed();
            if (_mountedFx == null || outSnapshot == null) {
                outSnapshot?.Clear();
                return;
            }

            FxTimeDriver.CollectSnapshot(_mountedFx, _lastEvaluatedFxTime, outSnapshot);
        }

        public static bool ShouldShowTargetForCategory(FxCategory category) {
            return category == FxCategory.MeleeSlash ||
                   category == FxCategory.Impact;
        }

        public static bool ShouldShowTargetForDefinition(FxCategory category, FxBlueprint blueprint) {
            if (blueprint != null) {
                return ResolvePreviewPresentation(blueprint.Meta, blueprint).ShowTarget;
            }

            return ShouldShowTargetForCategory(category);
        }

        public static PreviewPresentation ResolvePreviewPresentation(in FxMeta meta, FxBlueprint blueprint) {
            switch (meta.PreviewMode) {
                case FxPreviewMode.ProjectileFlight:
                    return new PreviewPresentation(FxPreviewMode.ProjectileFlight, showCaster: false, showTarget: false, simulateProjectileFlight: true);
                case FxPreviewMode.WorldSpace:
                    return new PreviewPresentation(FxPreviewMode.WorldSpace, showCaster: false, showTarget: false, simulateProjectileFlight: false);
                case FxPreviewMode.CasterOnly:
                    return new PreviewPresentation(FxPreviewMode.CasterOnly, showCaster: true, showTarget: false, simulateProjectileFlight: false);
                case FxPreviewMode.TargetOnly:
                    return new PreviewPresentation(FxPreviewMode.TargetOnly, showCaster: false, showTarget: true, simulateProjectileFlight: false);
                case FxPreviewMode.CasterAndTarget:
                    return new PreviewPresentation(FxPreviewMode.CasterAndTarget, showCaster: true, showTarget: true, simulateProjectileFlight: false);
                case FxPreviewMode.DummyRing:
                    return new PreviewPresentation(FxPreviewMode.DummyRing, showCaster: true, showTarget: false, simulateProjectileFlight: false, showTargetRing: true);
            }

            bool hasTargetDep = HasTargetDependency(blueprint);
            bool hasCasterDep = HasCasterDependency(blueprint);

            switch (meta.Category) {
                case FxCategory.Projectile:
                    if (blueprint == null ||
                        (blueprint.Beams.Count == 0 &&
                         meta.AnchorMode != FxAnchorMode.CasterWeaponTip &&
                         blueprint.Motions.Count == 0 &&
                         !hasTargetDep)) {
                        return new PreviewPresentation(FxPreviewMode.ProjectileFlight, showCaster: false, showTarget: false, simulateProjectileFlight: true);
                    }

                    if (meta.AnchorMode == FxAnchorMode.CasterWeaponTip && !hasTargetDep) {
                        return new PreviewPresentation(FxPreviewMode.CasterOnly, showCaster: true, showTarget: false, simulateProjectileFlight: false);
                    }

                    return new PreviewPresentation(FxPreviewMode.CasterAndTarget, showCaster: true, showTarget: true, simulateProjectileFlight: false);

                case FxCategory.StatusAura:
                    return hasTargetDep
                        ? new PreviewPresentation(FxPreviewMode.CasterAndTarget, showCaster: true, showTarget: true, simulateProjectileFlight: false)
                        : new PreviewPresentation(FxPreviewMode.CasterOnly, showCaster: true, showTarget: false, simulateProjectileFlight: false);

                case FxCategory.MeleeSlash:
                    if ((meta.AnchorMode == FxAnchorMode.TargetCenter || meta.AnchorMode == FxAnchorMode.TargetFeet) && !hasCasterDep) {
                        return new PreviewPresentation(FxPreviewMode.TargetOnly, showCaster: false, showTarget: true, simulateProjectileFlight: false);
                    }

                    if (!hasTargetDep && ShouldAutoUseDummyRing(blueprint)) {
                        return new PreviewPresentation(FxPreviewMode.DummyRing, showCaster: true, showTarget: false, simulateProjectileFlight: false, showTargetRing: true);
                    }

                    return new PreviewPresentation(FxPreviewMode.CasterAndTarget, showCaster: true, showTarget: true, simulateProjectileFlight: false);

                case FxCategory.Impact:
                    if (!hasTargetDep && hasCasterDep && ShouldAutoUseDummyRing(blueprint)) {
                        return new PreviewPresentation(FxPreviewMode.DummyRing, showCaster: true, showTarget: false, simulateProjectileFlight: false, showTargetRing: true);
                    }

                    if (hasCasterDep) {
                        return new PreviewPresentation(FxPreviewMode.CasterAndTarget, showCaster: true, showTarget: true, simulateProjectileFlight: false);
                    }

                    if (meta.AnchorMode == FxAnchorMode.TargetCenter || meta.AnchorMode == FxAnchorMode.TargetFeet) {
                        return new PreviewPresentation(FxPreviewMode.TargetOnly, showCaster: false, showTarget: true, simulateProjectileFlight: false);
                    }

                    return new PreviewPresentation(FxPreviewMode.CasterOnly, showCaster: true, showTarget: false, simulateProjectileFlight: false);

                case FxCategory.GroundAoe:
                case FxCategory.Telegraph:
                default:
                    if (hasTargetDep) {
                        return new PreviewPresentation(FxPreviewMode.CasterAndTarget, showCaster: true, showTarget: true, simulateProjectileFlight: false);
                    }

                    if (hasCasterDep) {
                        if (meta.Category == FxCategory.GroundAoe && ShouldAutoUseDummyRing(blueprint)) {
                            return new PreviewPresentation(FxPreviewMode.DummyRing, showCaster: true, showTarget: false, simulateProjectileFlight: false, showTargetRing: true);
                        }

                        return new PreviewPresentation(FxPreviewMode.CasterOnly, showCaster: true, showTarget: false, simulateProjectileFlight: false);
                    }

                    return new PreviewPresentation(FxPreviewMode.WorldSpace, showCaster: false, showTarget: false, simulateProjectileFlight: false);
            }
        }

        private static bool ShouldAutoUseDummyRing(FxBlueprint blueprint) {
            if (blueprint == null) {
                return false;
            }

            for (int i = 0; i < blueprint.ActCues.Count; i++) {
                if (blueprint.ActCues[i].Preset == ActPreset.SpinSlash) {
                    return true;
                }
            }

            for (int i = 0; i < blueprint.Slashes.Count; i++) {
                if (Mathf.Abs(blueprint.Slashes[i].ArcDegrees) >= 240f) {
                    return true;
                }
            }

            return false;
        }

        private static bool ComputeUsesDynamicActorSockets(in FxMeta meta, FxBlueprint blueprint) {
            if (meta.AnchorMode == FxAnchorMode.CasterCenter ||
                meta.AnchorMode == FxAnchorMode.CasterWeaponTip ||
                meta.AnchorMode == FxAnchorMode.TargetFeet ||
                meta.AnchorMode == FxAnchorMode.TargetCenter) {
                return true;
            }

            if (blueprint != null && blueprint.Beams.Count > 0) {
                return true;
            }

            return HasCasterDependency(blueprint) || HasTargetDependency(blueprint);
        }

        private static bool HasTargetDependency(FxBlueprint blueprint) {
            if (blueprint == null) {
                return false;
            }

            for (int i = 0; i < blueprint.ActorStatusTints.Count; i++) {
                if (IsTargetSocket(blueprint.ActorStatusTints[i].TargetSocket)) return true;
            }

            for (int i = 0; i < blueprint.Beams.Count; i++) {
                BeamSpec b = blueprint.Beams[i];
                if (b.StartAnchor == BeamAnchorEndpoint.TargetCenter ||
                    b.StartAnchor == BeamAnchorEndpoint.TargetFeet ||
                    b.EndAnchor == BeamAnchorEndpoint.TargetCenter ||
                    b.EndAnchor == BeamAnchorEndpoint.TargetFeet ||
                    IsTargetSocket(b.Socket)) {
                    return true;
                }
            }

            for (int i = 0; i < blueprint.Motions.Count; i++) {
                if (IsTargetSocket(blueprint.Motions[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Emitters.Count; i++) {
                if (IsTargetSocket(blueprint.Emitters[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Decals.Count; i++) {
                if (IsTargetSocket(blueprint.Decals[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Slashes.Count; i++) {
                if (IsTargetSocket(blueprint.Slashes[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Trails.Count; i++) {
                if (IsTargetSocket(blueprint.Trails[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.RibbonTrails.Count; i++) {
                if (IsTargetSocket(blueprint.RibbonTrails[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Shields.Count; i++) {
                if (IsTargetSocket(blueprint.Shields[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Meshes3D.Count; i++) {
                if (IsTargetSocket(blueprint.Meshes3D[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.MeshArrays.Count; i++) {
                if (IsTargetSocket(blueprint.MeshArrays[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.BoundMeshShells.Count; i++) {
                if (IsTargetSocket(blueprint.BoundMeshShells[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.GpuFields.Count; i++) {
                if (IsTargetSocket(blueprint.GpuFields[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Lights.Count; i++) {
                if (IsTargetSocket(blueprint.Lights[i].Socket)) return true;
            }

            return false;
        }

        private static bool HasCasterDependency(FxBlueprint blueprint) {
            if (blueprint == null) {
                return false;
            }

            if (blueprint.BoundMeshShells.Count > 0 || blueprint.ActCues.Count > 0) {
                return true;
            }

            for (int i = 0; i < blueprint.ActorStatusTints.Count; i++) {
                if (!IsTargetSocket(blueprint.ActorStatusTints[i].TargetSocket)) return true;
            }

            for (int i = 0; i < blueprint.Beams.Count; i++) {
                BeamSpec b = blueprint.Beams[i];
                if (b.StartAnchor == BeamAnchorEndpoint.CasterCenter ||
                    b.StartAnchor == BeamAnchorEndpoint.CasterWeaponTip ||
                    b.EndAnchor == BeamAnchorEndpoint.CasterCenter ||
                    b.EndAnchor == BeamAnchorEndpoint.CasterWeaponTip ||
                    IsCasterSocket(b.Socket)) {
                    return true;
                }
            }

            for (int i = 0; i < blueprint.Motions.Count; i++) {
                if (IsCasterSocket(blueprint.Motions[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Emitters.Count; i++) {
                if (IsCasterSocket(blueprint.Emitters[i].Socket) || blueprint.Emitters[i].EmissionShape == EmissionShapeKind.TargetMesh) return true;
            }

            for (int i = 0; i < blueprint.Decals.Count; i++) {
                if (IsCasterSocket(blueprint.Decals[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Slashes.Count; i++) {
                if (IsCasterSocket(blueprint.Slashes[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Trails.Count; i++) {
                if (IsCasterSocket(blueprint.Trails[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.RibbonTrails.Count; i++) {
                if (IsCasterSocket(blueprint.RibbonTrails[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Shields.Count; i++) {
                if (IsCasterSocket(blueprint.Shields[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Meshes3D.Count; i++) {
                if (IsCasterSocket(blueprint.Meshes3D[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.MeshArrays.Count; i++) {
                if (IsCasterSocket(blueprint.MeshArrays[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.GpuFields.Count; i++) {
                if (IsCasterSocket(blueprint.GpuFields[i].Socket)) return true;
            }

            for (int i = 0; i < blueprint.Lights.Count; i++) {
                if (IsCasterSocket(blueprint.Lights[i].Socket)) return true;
            }

            return false;
        }

        private static bool IsCasterSocket(FxTrackSocket socket) {
            return socket == FxTrackSocket.CasterCenter || socket == FxTrackSocket.CasterWeaponTip;
        }

        private static bool IsTargetSocket(FxTrackSocket socket) {
            return socket == FxTrackSocket.TargetFeet || socket == FxTrackSocket.TargetCenter;
        }

        private static bool BlueprintRequiresOpaqueColorTexture(FxBlueprint bp) {
            if (bp == null) {
                return false;
            }

            string ownerType = bp.OwnerDefinitionTypeName;
            for (int i = 0; i < bp.Emitters.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Emitters[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.Decals.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Decals[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.Slashes.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Slashes[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Meshes3D[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.MeshArrays[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.BoundMeshShells[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.GpuFields[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.Beams.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Beams[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.Trails.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Trails[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.RibbonTrails[i].CustomShaderName)) return true;
            }

            for (int i = 0; i < bp.Shields.Count; i++) {
                if (IsOpaqueRefractionTrack(ownerType, bp.Shields[i].CustomShaderName)) return true;
            }

            return false;
        }

        private static bool IsOpaqueRefractionTrack(
            string ownerTypeName,
            string customShaderName) {
            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                return FxCustomShaderGenerator.DoesSnippetRequireOpaque(ownerTypeName, customShaderName);
            }

            return false;
        }

        private void UpdateCameraOpaqueRequirement(FxCompiledInstance instance) {
#if FXSTUDIO_HAS_URP
            if (_urpCamData != null) {
                bool needsDepth = instance != null && instance.NeedsDepthTexture;
                bool needsColor = instance != null && instance.NeedsOpaqueTexture;
                _urpCamData.requiresDepthOption = needsDepth
                    ? CameraOverrideOption.On
                    : CameraOverrideOption.Off;
                _urpCamData.requiresColorOption = needsColor
                    ? CameraOverrideOption.On
                    : CameraOverrideOption.Off;
            }
#endif
        }

        private void BindDummyPreviewMeshIfNeeded(FxCompiledInstance compiled) {
            if (compiled == null || !compiled.HasBoundMeshTracksOrTargetMeshEmitters || _dummyRig == null) {
                return;
            }

            Renderer targetPreviewRenderer = ResolveDummyPreviewRenderer(compiled.Blueprint);
            if (targetPreviewRenderer is MeshRenderer mr) {
                compiled.BindMeshRenderer(mr, followTransform: true);
            }
        }

        private Renderer ResolveDummyPreviewRenderer(FxBlueprint bp) {
            if (bp.Meta.AnchorMode == FxAnchorMode.CasterWeaponTip) {
                return _dummyRig.CasterWeaponRenderer ?? _dummyRig.CasterBodyRenderer;
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                FxTrackSocket s = bp.BoundMeshShells[i].Socket;
                if (s == FxTrackSocket.CasterWeaponTip && _dummyRig.CasterWeaponRenderer != null) {
                    return _dummyRig.CasterWeaponRenderer;
                }

                if (IsTargetSocket(s) && _dummyRig.TargetBodyRenderer != null) {
                    return _dummyRig.TargetBodyRenderer;
                }
            }

            for (int i = 0; i < bp.Emitters.Count; i++) {
                if (bp.Emitters[i].EmissionShape != EmissionShapeKind.TargetMesh) {
                    continue;
                }

                FxTrackSocket s = bp.Emitters[i].Socket;
                if (s == FxTrackSocket.CasterWeaponTip && _dummyRig.CasterWeaponRenderer != null) {
                    return _dummyRig.CasterWeaponRenderer;
                }

                if (IsTargetSocket(s) && _dummyRig.TargetBodyRenderer != null) {
                    return _dummyRig.TargetBodyRenderer;
                }
            }

            if (bp.Meta.AnchorMode == FxAnchorMode.TargetCenter || bp.Meta.AnchorMode == FxAnchorMode.TargetFeet) {
                return _dummyRig.TargetBodyRenderer ?? _dummyRig.CasterBodyRenderer;
            }

            return _dummyRig.CasterBodyRenderer ?? _dummyRig.CasterWeaponRenderer;
        }

        private void SyncMountedSocketsFromDummyRig() {
            if (_mountedFx == null || _dummyRig == null) {
                return;
            }

            Vector3 casterPos = _dummyRig.CasterRoot != null ? _dummyRig.CasterRoot.position : _profile.CasterLocalPosition;
            _mountedFx.SetSocketWorldPosition(FxTrackSocket.OriginGround, new Vector3(casterPos.x, 0f, casterPos.z));

            if (_dummyRig.CasterCenterSocket != null) {
                _mountedFx.SetSocketWorldPosition(FxTrackSocket.CasterCenter, _dummyRig.CasterCenterSocket.position);
            }

            if (_dummyRig.CasterWeaponTipSocket != null) {
                _mountedFx.SetSocketWorldPosition(FxTrackSocket.CasterWeaponTip, _dummyRig.CasterWeaponTipSocket.position);
            }

            if (_dummyRig.TargetFeetSocket != null) {
                _mountedFx.SetSocketWorldPosition(FxTrackSocket.TargetFeet, _dummyRig.TargetFeetSocket.position);
            }

            if (_dummyRig.TargetCenterSocket != null) {
                _mountedFx.SetSocketWorldPosition(FxTrackSocket.TargetCenter, _dummyRig.TargetCenterSocket.position);
            }
        }

        private Vector3 ResolveOpticalPunchImpactWorldPosition() {
            if (_mountedFx == null) {
                return FxMountWorldPosition;
            }

            bool targetVisible = _dummyRig != null &&
                                 _dummyRig.TargetRoot != null &&
                                 _dummyRig.TargetRoot.gameObject.activeSelf &&
                                 _dummyRig.TargetCenterSocket != null;

            FxAnchorMode anchorMode = _mountedFx.Blueprint.Meta.AnchorMode;
            if (targetVisible &&
                (anchorMode == FxAnchorMode.TargetFeet ||
                 anchorMode == FxAnchorMode.TargetCenter ||
                 anchorMode == FxAnchorMode.CasterToTargetRay ||
                 ShouldShowTargetForDefinition(_mountedFx.Blueprint.Meta.Category, _mountedFx.Blueprint))) {
                return _dummyRig.TargetCenterSocket.position;
            }

            Vector3 mountPos = FxMountWorldPosition;
            if (anchorMode == FxAnchorMode.CasterCenter || anchorMode == FxAnchorMode.TargetCenter) {
                return mountPos;
            }

            return mountPos + new Vector3(0f, 0.90f * _mountedFx.Blueprint.Scale, 0f);
        }

        private void ApplyOpticalPunchToVolume(float actTimeSeconds, ActCueSpec cue) {
            OpticalPunchSample sample = ActCueSpec.EvaluateOpticalPunch(actTimeSeconds, cue);
            if (sample.HasScreenEffect) {
                _hasCachedOpticalPunch = true;
                _cachedOpticalPunch = sample;
                _cachedOpticalPunchTime = actTimeSeconds;
                _cachedOpticalPunchWorldCenter = ResolveOpticalPunchImpactWorldPosition();
            } else {
                _hasCachedOpticalPunch = false;
                _cachedOpticalPunch = OpticalPunchSample.None;
            }

#if FXSTUDIO_HAS_URP
            if (_chromaticAberrationEffect != null) {
                _chromaticAberrationEffect.intensity.Override(sample.Chromatic);
            }

            if (_vignetteEffect != null) {
                _vignetteEffect.intensity.Override(Mathf.Max(_baseVignetteIntensity, sample.Vignette));
            }

            if (_colorAdjustmentsEffect != null) {
                _colorAdjustmentsEffect.postExposure.Override(Mathf.Clamp(sample.Exposure, -1.0f, 0.35f));
            }
#endif
        }

        private void PushRigOpticalPunchToGlobalState() {
            if (_hasCachedOpticalPunch) {
                IsoFxOpticalPunchState.SetStagingValues(
                    _cachedOpticalPunch.RadialSpeedlines,
                    _cachedOpticalPunch.InvertFlash,
                    _cachedOpticalPunch.RadialBlur,
                    _cachedOpticalPunchTime,
                    _cachedOpticalPunch.ChromaticSplit,
                    _cachedOpticalPunch.AnamorphicFlare,
                    _cachedOpticalPunch.SlashSplitAngleDeg,
                    _cachedOpticalPunch.SlashSplitOffset,
                    hasWorldCenter: true,
                    worldCenter: _cachedOpticalPunchWorldCenter);
            } else {
                IsoFxOpticalPunchState.ClearStagingValues();
            }
        }

        private static void ClearRigOpticalPunchFromGlobalState() {
            IsoFxOpticalPunchState.ClearStagingValues();
        }

        private void ApplyDynamicBloomToVolume(float actTimeSeconds, ActCueSpec cueOverride) {
#if FXSTUDIO_HAS_URP
            if (_bloomEffect == null) {
                return;
            }

            bool enableBloom = _profile.EnablePostProcessing && _profile.EnableBloom;
            _bloomEffect.active = enableBloom;
            if (!enableBloom) {
                _bloomEffect.intensity.Override(0f);
                return;
            }

            float fxBoost = _mountedFx != null ? _mountedFx.CurrentBloomBoost : 0f;
            float fxThreshDrop = _mountedFx != null ? _mountedFx.CurrentBloomThresholdDrop : 0f;

            float overrideBoost = 0f;
            float overrideThreshDrop = 0f;
            if (cueOverride != null &&
                (_mountedFx == null || !ContainsActCue(_mountedFx.Blueprint.ActCues, cueOverride))) {
                OpticalPunchSample sample = ActCueSpec.EvaluateOpticalPunch(actTimeSeconds, cueOverride);
                overrideBoost = sample.BloomBoost;
                overrideThreshDrop = sample.BloomThresholdDrop;
            }

            float rawBoost = Mathf.Max(fxBoost, overrideBoost) + Mathf.Min(fxBoost, overrideBoost) * 0.35f;
            float compressedBoost = Mathf.Clamp(rawBoost / (1f + rawBoost * 0.65f), 0f, 0.65f);
            float clampedDrop = Mathf.Clamp(Mathf.Max(fxThreshDrop, overrideThreshDrop), 0f, 0.24f);

            _bloomEffect.intensity.Override(Mathf.Clamp(_baseBloomIntensity + compressedBoost, 0f, 1.35f));
            _bloomEffect.threshold.Override(Mathf.Clamp(_baseBloomThreshold - clampedDrop, 0.52f, 2.0f));
#endif
        }

        private static bool ContainsActCue(IReadOnlyList<ActCueSpec> cues, ActCueSpec target) {
            if (cues == null || target == null) {
                return false;
            }

            for (int i = 0; i < cues.Count; i++) {
                if (ReferenceEquals(cues[i], target)) {
                    return true;
                }
            }

            return false;
        }

        public Vector3 GetCombinedCameraShakeOffset(Vector3 baseShakeOffset = default) {
            if (_mountedFx == null) {
                return baseShakeOffset;
            }

            return baseShakeOffset + _mountedFx.EvaluateImpactCameraShake(_lastEvaluatedFxTime);
        }

        private void SyncMountedBeamEndpointsFromDummyRig() {
            if (_mountedFx == null || _mountedFx.CompiledBeams.Count == 0) {
                return;
            }

            var beams = _mountedFx.CompiledBeams;
            for (int i = 0; i < beams.Count; i++) {
                BeamSpec spec = beams[i].Spec;
                if (spec.StartAnchor == BeamAnchorEndpoint.CustomLocal &&
                    spec.EndAnchor == BeamAnchorEndpoint.CustomLocal) {
                    continue;
                }

                Vector3 worldStart = ResolveBeamEndpointWorld(spec.StartAnchor, spec.StartPoint * _mountedFx.Blueprint.Scale);
                Vector3 worldEnd = ResolveBeamEndpointWorld(spec.EndAnchor, spec.EndPoint * _mountedFx.Blueprint.Scale);
                _mountedFx.SetBeamEndpoints(i, worldStart, worldEnd);
            }
        }

        private Vector3 ResolveBeamEndpointWorld(BeamAnchorEndpoint anchor, Vector3 customLocal) {
            switch (anchor) {
                case BeamAnchorEndpoint.CasterCenter:
                    return _dummyRig != null && _dummyRig.CasterCenterSocket != null
                        ? _dummyRig.CasterCenterSocket.position
                        : _fxMount.TransformPoint(new Vector3(0f, 0.95f, 0f));
                case BeamAnchorEndpoint.CasterWeaponTip:
                    return _dummyRig != null && _dummyRig.CasterWeaponTipSocket != null
                        ? _dummyRig.CasterWeaponTipSocket.position
                        : _fxMount.TransformPoint(new Vector3(0.30f, 0.86f, 0.55f));
                case BeamAnchorEndpoint.TargetFeet:
                    return _dummyRig != null && _dummyRig.TargetFeetSocket != null
                        ? _dummyRig.TargetFeetSocket.position
                        : _fxMount.TransformPoint(_profile.TargetLocalPosition);
                case BeamAnchorEndpoint.TargetCenter:
                    return _dummyRig != null && _dummyRig.TargetCenterSocket != null
                        ? _dummyRig.TargetCenterSocket.position
                        : _fxMount.TransformPoint(_profile.TargetLocalPosition + new Vector3(0f, 0.95f, 0f));
                case BeamAnchorEndpoint.CustomLocal:
                default:
                    return _fxMount.TransformPoint(customLocal);
            }
        }

        public void Dispose() {
            if (_disposed) {
                return;
            }

            _disposed = true;
            UnmountFx();
            RestoreAmbientSettings();

            if (_hdrIntermediateRt != null) {
                _hdrIntermediateRt.Release();
                UnityEngine.Object.DestroyImmediate(_hdrIntermediateRt);
                _hdrIntermediateRt = null;
            }

            if (_overdrawTempRt != null) {
                _overdrawTempRt.Release();
                UnityEngine.Object.DestroyImmediate(_overdrawTempRt);
                _overdrawTempRt = null;
            }

            if (_overdrawReadTex != null) {
                UnityEngine.Object.DestroyImmediate(_overdrawReadTex);
                _overdrawReadTex = null;
            }

            _overdrawPixelScratch = null;

#if FXSTUDIO_HAS_URP
            if (_postVolume != null) {
                _postVolume.enabled = false;
                _postVolume.sharedProfile = null;
            }

            if (_volumeProfile != null) {
                for (int i = _volumeProfile.components.Count - 1; i >= 0; i--) {
                    VolumeComponent comp = _volumeProfile.components[i];
                    if (comp != null) {
                        UnityEngine.Object.DestroyImmediate(comp);
                    }
                }

                _volumeProfile.components.Clear();
                UnityEngine.Object.DestroyImmediate(_volumeProfile);
                _volumeProfile = null;
            }

            _colorAdjustmentsEffect = null;
            _vignetteEffect = null;
            _chromaticAberrationEffect = null;
            _tonemappingEffect = null;
            _bloomEffect = null;
#endif

            if (_dummyRig != null && _dummyRig.TelegraphRingRoot != null) {
                MeshFilter mf = _dummyRig.TelegraphRingRoot.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) {
                    UnityEngine.Object.DestroyImmediate(mf.sharedMesh);
                    mf.sharedMesh = null;
                }
            }

            if (_stageRoot != null) {
                UnityEngine.Object.DestroyImmediate(_stageRoot);
                _stageRoot = null;
            }

            for (int i = 0; i < _ownedAssets.Count; i++) {
                if (_ownedAssets[i] != null) {
                    UnityEngine.Object.DestroyImmediate(_ownedAssets[i]);
                }
            }

            _ownedAssets.Clear();

            if (_ownsProfile && _profile != null) {
                UnityEngine.Object.DestroyImmediate(_profile);
            }

            if (_previewScene.IsValid()) {
                EditorSceneManager.ClosePreviewScene(_previewScene);
            }
        }

        private void EnsureNotDisposed() {
            if (_disposed) {
                throw new ObjectDisposedException(nameof(IsoStagingRig));
            }
        }
    }
}
