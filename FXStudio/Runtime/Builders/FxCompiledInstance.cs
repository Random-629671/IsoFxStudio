using System;
using System.Collections.Generic;
using FxStudio.Core;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEngine;

namespace FxStudio.Builders {
    public enum FxOuterShellParentKind {
        Shield = 0,
        Mesh3D = 1,
        BoundMeshShell = 2
    }

    public sealed class FxCompiledMotion {
        public MotionSpec Spec;
        public Transform Transform;
        public Vector3 LastVelocity;
    }

    public sealed class FxCompiledEmitter {
        public EmitterSpec Spec;
        public ParticleSystem ParticleSystem;
        public ParticleSystemRenderer Renderer;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public Vector4 TightUvBounds = new Vector4(0f, 0f, 1f, 1f);
        public Mesh TargetMeshFallback;
        public string ResolvedCustomShaderKey;
        public uint InitialSeed;
        public int ParentMotionIndex = -1;
        public bool IsSubEmitterChild;
        public bool HasSubEmitters;
        public EmitterSpawnState CustomSpawnState;
        public EmitterBurstSpec[] ResolvedBursts;
        public EmitterBurstSpec[] ScaledBurstsScratch;
        public ParticleSystem.Burst[] CachedBurstArray;
        public bool InheritVelocityPrimed;
        public bool IsMuted;
        public bool UseAnalyticFloorBounce;
        public bool HasLastSocketLocalPos;
        public Vector3 LastSocketLocalPos;
        public Vector3 LastSocketVelocity;
        public ParticleSystem.Particle[] ParticleScratch;
        public int CachedBounceParticleCount = -1;
        public float CachedBounceSimTime = -1f;
    }

    public sealed class FxCompiledDecal {
        public GroundDecalSpec Spec;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public Vector4 TightUvBounds = new Vector4(0f, 0f, 1f, 1f);
        public string ResolvedCustomShaderKey;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
    }

    public sealed class FxCompiledSlash {
        public SlashSpec Spec;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
    }

    public sealed class FxCompiledTrail {
        public TrailSpec Spec;
        public Transform Transform;
        public TrailRenderer TrailRenderer;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
    }

    public sealed class FxCompiledLight {
        public LightSpec Spec;
        public Light Light;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
    }

    public sealed class FxCompiledShield {
        public ShieldSpec Spec;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
        public bool LastEvaluatedActive { get; internal set; }
        public float LastEvaluatedAlpha { get; internal set; }
        public float LastEvaluatedScale { get; internal set; }
        public float LastEvaluatedLocalTime { get; internal set; }
        public float LastEvaluatedDuration { get; internal set; }
    }

    public sealed class FxCompiledBeam {
        public BeamSpec Spec;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Mesh Mesh;
        public FxBeamBuffer Buffer;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public uint TrackSalt;
        public int ParentMotionIndex = -1;
        public bool HasAttachedStart;
        public int StartMotionIndex = -1;
        public FxTrackSocket StartSocket;
        public bool HasAttachedEnd;
        public int EndMotionIndex = -1;
        public FxTrackSocket EndSocket;
        public bool HasEndpointOverride;
        public Vector3 OverrideWorldStart;
        public Vector3 OverrideWorldEnd;
        public bool IsMuted;
    }

    public sealed class FxCompiledMesh3D {
        public Mesh3DSpec Spec;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public bool HasPaintedRegions;
        public int ParentMotionIndex = -1;
        public int ParentMeshIndex = -1;
        public bool HasMeshChildren;
        public bool IsMuted;
        public bool LastEvaluatedActive { get; internal set; }
        public float LastEvaluatedAlpha { get; internal set; }
        public float LastEvaluatedScale { get; internal set; }
        public float LastEvaluatedLocalTime { get; internal set; }
        public float LastEvaluatedDuration { get; internal set; }
    }

    public sealed class FxCompiledBoundMeshShell {
        public BoundMeshShellSpec Spec;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Mesh FallbackMesh;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
        public bool LastEvaluatedActive { get; internal set; }
        public float LastEvaluatedAlpha { get; internal set; }
        public float LastEvaluatedScale { get; internal set; }
        public float LastEvaluatedExtrude { get; internal set; }
        public float LastEvaluatedLocalTime { get; internal set; }
        public float LastEvaluatedDuration { get; internal set; }
    }

    public sealed class FxCompiledOuterShell {
        public string Name;
        public FxOuterShellParentKind ParentKind;
        public int ParentIndex;
        public string ParentTrackName;
        public bool IsEcho;
        public int EchoIndex;
        public OuterShellSpec ShellSpec;
        public PulseEchoSpec EchoSpec;
        public string ResolvedCustomShaderKey;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor = Color.white;
        public float ColorHdrMultiplier = 1f;
        public string CustomShapeName;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public bool? ZWriteOverride;
        public Transform Transform;
        public MeshRenderer Renderer;
        public MeshFilter MeshFilter;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public bool IsMuted;
    }

    public sealed partial class FxCompiledInstance : IDisposable {
        private const int SocketCount = 6;
        private const int MaxShieldImpacts = 4;
        private const float DefaultShieldImpactDuration = 0.55f;

        private struct ShieldImpactSlot {
            public Vector3 LocalDirFromRoot;
            public float Elapsed;
            public float Duration;
            public float Intensity;
            public bool Active;
        }

        private readonly MaterialPropertyBlock _sharedMpb = new MaterialPropertyBlock();
        private readonly List<FxCompiledMotion> _motions = new List<FxCompiledMotion>(4);
        private readonly List<FxCompiledEmitter> _emitters = new List<FxCompiledEmitter>(8);
        private readonly List<FxCompiledDecal> _decals = new List<FxCompiledDecal>(4);
        private readonly List<FxCompiledSlash> _slashes = new List<FxCompiledSlash>(2);
        private readonly List<FxCompiledTrail> _trails = new List<FxCompiledTrail>(2);
        private readonly List<FxCompiledRibbonTrail> _ribbonTrails = new List<FxCompiledRibbonTrail>(2);
        private readonly List<FxCompiledLight> _lights = new List<FxCompiledLight>(2);
        private readonly List<FxCompiledShield> _shields = new List<FxCompiledShield>(2);
        private readonly List<FxCompiledBeam> _beams = new List<FxCompiledBeam>(2);
        private readonly List<FxCompiledMesh3D> _meshes3D = new List<FxCompiledMesh3D>(4);
        private int[] _mesh3DEvalOrder = Array.Empty<int>();
        private readonly List<FxCompiledMeshArray> _meshArrays = new List<FxCompiledMeshArray>(4);
        private readonly List<FxCompiledBoundMeshShell> _boundMeshShells = new List<FxCompiledBoundMeshShell>(2);
        private readonly List<FxCompiledOuterShell> _outerShells = new List<FxCompiledOuterShell>(4);
        private readonly List<FxCompiledGpuField> _gpuFields = new List<FxCompiledGpuField>(4);
        private readonly List<FxEventCueSpec> _sortedEventCues = new List<FxEventCueSpec>(4);
        private readonly List<FxAudioCueSpec> _sortedAudioCues = new List<FxAudioCueSpec>(4);
        private readonly List<Renderer> _nonParticleRenderers = new List<Renderer>(16);
        private readonly List<Mesh> _ownedMeshes = new List<Mesh>(12);
        private readonly List<Material> _ownedMaterials = new List<Material>(4);
        private readonly List<ulong> _acquiredShape2DHashes = new List<ulong>(4);
        private readonly List<ulong> _acquiredMesh3DHashes = new List<ulong>(4);
        private readonly FxPureEvalState _pureEvalState = new FxPureEvalState();
        private readonly FxScriptContext _scriptCtx = new FxScriptContext();
        private Vector4[] _uniformValues;
        private int[] _uniformIntValues;
        private bool[] _uniformActive;

        private readonly bool[] _hasSocketWorldOverride = new bool[SocketCount];
        private readonly Vector3[] _socketWorldOverrides = new Vector3[SocketCount];
        private readonly Transform[] _boundSocketTransforms = new Transform[SocketCount];
        private readonly ShieldImpactSlot[] _shieldImpacts = new ShieldImpactSlot[MaxShieldImpacts];

        private readonly bool _isPreviewBuild;
        private MeshRenderer _boundMeshRenderer;
        private MeshFilter _boundMeshFilter;
        private SkinnedMeshRenderer _boundSkinnedRenderer;
        private Mesh _boundExternalPoseMesh;
        private bool _followBoundRendererTransform;
        private bool _hasFrozenAfterimagePose;
        private Vector3 _frozenAfterimageWorldPos;
        private Quaternion _frozenAfterimageWorldRot;

        private FxPalette _activePalette;
        private Gradient _cachedTempRampGradient;
        private Color _cachedTempRampCore;
        private Color _cachedTempRampMid;
        private Color _cachedTempRampEdge;
        private bool _hasCachedTempRamp;
        private Transform _floorCollisionPlane;
        private float _runtimeScale = 1f;
        private float _variantScale = 1f;
        private uint _currentSeed = 1u;
        private float _simTimeCursor;
        private bool _hasSteppedImpactSparks;
        private float _lastEvaluatedElapsed;
        private float _lastEvaluatedNorm;
        private int _nextShieldImpactWriteIndex;
        private ParticleSystem.Particle[] _analyticBounceScratch;

        private bool _hasDimensionsOverride;
        private float _overrideWidth;
        private float _overrideLength;
        private bool _hasArcAngleOverride;
        private float _overrideConeAngleDeg;
        private bool _hasProgressOverride;
        private float _overrideProgress01;
        private float _durationOverride;
        private float _stopFadeAlphaMultiplier = 1f;
        private bool _isEmittingStopped;
        private bool _disposed;

        public GameObject RootObject { get; }
        public Transform RootTransform { get; }
        public FxBlueprint Blueprint { get; }
        public IFxDefinition Definition { get; }
        public IPureFx PureDefinition { get; }
        public IFxScriptedFx ScriptedDefinition { get; }
        public bool HasPalette { get; private set; }
        public FxPalette ActivePalette => _activePalette;
        public float RuntimeScale => _runtimeScale;
        public float VariantScale => _variantScale;
        public uint CurrentSeed => _currentSeed;
        public float EffectiveDuration => _durationOverride > 0f ? _durationOverride : Blueprint.Meta.Duration;
        public float EffectiveTotalDuration => Blueprint.ComputeTotalDurationWithAftermath(_durationOverride);
        public bool HasSimulatedSystems => _emitters.Count > 0 || HasAnyImpactSparkSystems();
        public bool HasRibbonTrails => _ribbonTrails.Count > 0;
        public bool NeedsDepthTexture { get; private set; }
        public bool NeedsOpaqueTexture { get; private set; }
        public bool IsEmittingStopped => _isEmittingStopped;
        public bool IsDisposed => _disposed;
        internal Transform FloorCollisionPlane => _floorCollisionPlane;
        internal float SimTimeCursor => _simTimeCursor;
        internal FxScriptContext ScriptContext => _scriptCtx;

        public float CurrentCharge { get; private set; }
        public Vector4 CurrentChannels { get; private set; }
        public float CurrentBloomBoost { get; private set; }
        public float CurrentBloomThresholdDrop { get; private set; }

        public IReadOnlyList<FxCompiledMotion> CompiledMotions => _motions;
        public IReadOnlyList<FxCompiledEmitter> CompiledEmitters => _emitters;
        public IReadOnlyList<FxCompiledDecal> CompiledDecals => _decals;
        public IReadOnlyList<FxCompiledSlash> CompiledSlashes => _slashes;
        public IReadOnlyList<FxCompiledTrail> CompiledTrails => _trails;
        public IReadOnlyList<FxCompiledRibbonTrail> CompiledRibbonTrails => _ribbonTrails;
        public IReadOnlyList<FxCompiledLight> CompiledLights => _lights;
        public IReadOnlyList<FxCompiledShield> CompiledShields => _shields;
        public IReadOnlyList<FxCompiledBeam> CompiledBeams => _beams;
        public IReadOnlyList<FxCompiledMesh3D> CompiledMeshes3D => _meshes3D;
        public IReadOnlyList<int> Mesh3DEvaluationOrder => _mesh3DEvalOrder;
        public IReadOnlyList<FxCompiledMeshArray> CompiledMeshArrays => _meshArrays;
        public IReadOnlyList<FxCompiledBoundMeshShell> CompiledBoundMeshShells => _boundMeshShells;
        public IReadOnlyList<FxCompiledOuterShell> CompiledOuterShells => _outerShells;
        public IReadOnlyList<FxCompiledGpuField> CompiledGpuFields => _gpuFields;
        public IReadOnlyList<FxEventCueSpec> SortedEventCues => _sortedEventCues;
        public IReadOnlyList<FxAudioCueSpec> SortedAudioCues => _sortedAudioCues;
        public IReadOnlyList<Renderer> NonParticleRenderers => _nonParticleRenderers;

        public bool HasBoundMeshTracksOrTargetMeshEmitters {
            get {
                if (_boundMeshShells.Count > 0) {
                    return true;
                }

                for (int i = 0; i < _emitters.Count; i++) {
                    if (_emitters[i].Spec.EmissionShape == EmissionShapeKind.TargetMesh) {
                        return true;
                    }
                }

                return false;
            }
        }

        internal FxCompiledInstance(
            GameObject rootObject,
            FxBlueprint blueprint,
            IFxDefinition definition,
            Transform floorCollisionPlane,
            bool isPreviewBuild = false) {
            RootObject = rootObject;
            RootTransform = rootObject.transform;
            Blueprint = blueprint;
            Definition = definition;
            PureDefinition = definition as IPureFx;
            ScriptedDefinition = definition as IFxScriptedFx;
            int bindingCount = blueprint.UniformBindings != null ? blueprint.UniformBindings.Count : 0;
            _uniformValues = bindingCount > 0 ? new Vector4[bindingCount] : Array.Empty<Vector4>();
            _uniformIntValues = bindingCount > 0 ? new int[bindingCount] : Array.Empty<int>();
            _uniformActive = bindingCount > 0 ? new bool[bindingCount] : Array.Empty<bool>();
            HasPalette = blueprint.HasPalette;
            _activePalette = blueprint.Palette;
            _floorCollisionPlane = floorCollisionPlane;
            _isPreviewBuild = isPreviewBuild;
        }

        internal void AddMotion(FxCompiledMotion item) => _motions.Add(item);

        internal int FindMotionIndex(string motionName) {
            for (int i = 0; i < _motions.Count; i++) {
                if (string.Equals(_motions[i].Spec.Name, motionName, StringComparison.Ordinal)) {
                    return i;
                }
            }

            return -1;
        }

        internal void AddEmitter(FxCompiledEmitter item) => _emitters.Add(item);

        internal void AddDecal(FxCompiledDecal item) {
            _decals.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddSlash(FxCompiledSlash item) {
            _slashes.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddTrail(FxCompiledTrail item) {
            _trails.Add(item);
            if (item.TrailRenderer != null) {
                _nonParticleRenderers.Add(item.TrailRenderer);
            }
        }

        internal void AddRibbonTrail(FxCompiledRibbonTrail item) {
            _ribbonTrails.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddLight(FxCompiledLight item) => _lights.Add(item);

        internal void AddShield(FxCompiledShield item) {
            _shields.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddBeam(FxCompiledBeam item) {
            _beams.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddMesh3D(FxCompiledMesh3D item) {
            _meshes3D.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void SetMesh3DEvaluationOrder(int[] order) {
            _mesh3DEvalOrder = order != null && order.Length > 0 ? order : Array.Empty<int>();
        }

        internal void AddMeshArray(FxCompiledMeshArray item) {
            _meshArrays.Add(item);
            RegisterOwnedMaterial(item.InstancedMaterial);
            RegisterOwnedMaterial(item.CapInstancedMaterial);
            RegisterOwnedMaterial(item.ImpactShockMaterial);

            if (item.RibbonRenderer != null) {
                _nonParticleRenderers.Add(item.RibbonRenderer);
            }

            if (item.PreviewRenderers != null) {
                for (int i = 0; i < item.PreviewRenderers.Length; i++) {
                    if (item.PreviewRenderers[i] != null) {
                        _nonParticleRenderers.Add(item.PreviewRenderers[i]);
                    }
                }
            }

            if (item.CapPreviewRenderers != null) {
                for (int i = 0; i < item.CapPreviewRenderers.Length; i++) {
                    if (item.CapPreviewRenderers[i] != null) {
                        _nonParticleRenderers.Add(item.CapPreviewRenderers[i]);
                    }
                }
            }

            if (item.ImpactShockPreviewRenderers != null) {
                for (int i = 0; i < item.ImpactShockPreviewRenderers.Length; i++) {
                    if (item.ImpactShockPreviewRenderers[i] != null) {
                        _nonParticleRenderers.Add(item.ImpactShockPreviewRenderers[i]);
                    }
                }
            }
        }

        internal void AddBoundMeshShell(FxCompiledBoundMeshShell item) {
            _boundMeshShells.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddOuterShell(FxCompiledOuterShell item) {
            _outerShells.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void AddGpuField(FxCompiledGpuField item) {
            _gpuFields.Add(item);
            if (item.Renderer != null) {
                _nonParticleRenderers.Add(item.Renderer);
            }
        }

        internal void BuildSortedEventCues() {
            _sortedEventCues.Clear();
            var src = Blueprint.EventCues;
            for (int i = 0; i < src.Count; i++) {
                if (src[i] != null) {
                    _sortedEventCues.Add(src[i]);
                }
            }

            if (_sortedEventCues.Count > 1) {
                _sortedEventCues.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
            }
        }

        internal void BuildSortedAudioCues() {
            _sortedAudioCues.Clear();
            var src = Blueprint.AudioCues;
            for (int i = 0; i < src.Count; i++) {
                if (src[i] != null) {
                    _sortedAudioCues.Add(src[i]);
                }
            }

            if (_sortedAudioCues.Count > 1) {
                _sortedAudioCues.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
            }
        }

        internal void RegisterOwnedMesh(Mesh mesh) {
            if (mesh != null && !_ownedMeshes.Contains(mesh)) {
                _ownedMeshes.Add(mesh);
            }
        }

        internal void RegisterOwnedMaterial(Material mat) {
            if (mat != null && !_ownedMaterials.Contains(mat)) {
                _ownedMaterials.Add(mat);
            }
        }

        internal void RegisterAcquiredShape2D(ShapeTextureHandle handle) {
            if (handle.IsValid) {
                _acquiredShape2DHashes.Add(handle.ContentHash);
            }
        }

        internal void RegisterAcquiredMesh3D(ShapeMeshHandle handle) {
            if (handle.IsValid) {
                _acquiredMesh3DHashes.Add(handle.ContentHash);
            }
        }

        public void ClearTrackMutes() {
            for (int i = 0; i < _emitters.Count; i++) {
                _emitters[i].IsMuted = false;
            }

            for (int i = 0; i < _decals.Count; i++) {
                _decals[i].IsMuted = false;
            }

            for (int i = 0; i < _slashes.Count; i++) {
                _slashes[i].IsMuted = false;
            }

            for (int i = 0; i < _trails.Count; i++) {
                _trails[i].IsMuted = false;
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                _ribbonTrails[i].IsMuted = false;
            }

            for (int i = 0; i < _lights.Count; i++) {
                _lights[i].IsMuted = false;
            }

            for (int i = 0; i < _shields.Count; i++) {
                _shields[i].IsMuted = false;
            }

            for (int i = 0; i < _beams.Count; i++) {
                _beams[i].IsMuted = false;
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                _meshes3D[i].IsMuted = false;
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                _meshArrays[i].IsMuted = false;
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                _boundMeshShells[i].IsMuted = false;
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                _outerShells[i].IsMuted = false;
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                _gpuFields[i].IsMuted = false;
            }
        }

        public void SetEndpoints(Vector3 worldStart, Vector3 worldEnd) {
            if (_disposed) {
                return;
            }

            for (int i = 0; i < _beams.Count; i++) {
                _beams[i].HasEndpointOverride = true;
                _beams[i].OverrideWorldStart = worldStart;
                _beams[i].OverrideWorldEnd = worldEnd;
            }
        }

        public void SetBeamEndpoints(int beamIndex, Vector3 worldStart, Vector3 worldEnd) {
            if (_disposed || beamIndex < 0 || beamIndex >= _beams.Count) {
                return;
            }

            _beams[beamIndex].HasEndpointOverride = true;
            _beams[beamIndex].OverrideWorldStart = worldStart;
            _beams[beamIndex].OverrideWorldEnd = worldEnd;
        }

        public void ClearEndpointsOverride() {
            for (int i = 0; i < _beams.Count; i++) {
                _beams[i].HasEndpointOverride = false;
            }
        }

        public void SetDimensions(float width, float length) {
            if (_disposed) {
                return;
            }

            if (float.IsNaN(width) || float.IsInfinity(width) || width <= 0f) {
                throw new FxStudioBuildException($"SetDimensions width must be finite and positive, got {width}.");
            }

            if (float.IsNaN(length) || float.IsInfinity(length) || length <= 0f) {
                throw new FxStudioBuildException($"SetDimensions length must be finite and positive, got {length}.");
            }

            _hasDimensionsOverride = true;
            _overrideWidth = width;
            _overrideLength = length;
            EvaluateNonParticleTracks(_lastEvaluatedElapsed, _lastEvaluatedNorm);
        }

        public void SetArcAngle(float coneAngleDeg) {
            if (_disposed) {
                return;
            }

            if (float.IsNaN(coneAngleDeg) || float.IsInfinity(coneAngleDeg)) {
                throw new FxStudioBuildException($"SetArcAngle coneAngleDeg must be finite, got {coneAngleDeg}.");
            }

            _hasArcAngleOverride = true;
            _overrideConeAngleDeg = Mathf.Clamp(coneAngleDeg, 1f, 360f);
            EvaluateNonParticleTracks(_lastEvaluatedElapsed, _lastEvaluatedNorm);
        }

        public void SetProgress(float normalized01) {
            if (_disposed) {
                return;
            }

            if (float.IsNaN(normalized01) || float.IsInfinity(normalized01)) {
                throw new FxStudioBuildException($"SetProgress normalized01 must be finite, got {normalized01}.");
            }

            _hasProgressOverride = true;
            _overrideProgress01 = Mathf.Clamp01(normalized01);
            EvaluateNonParticleTracks(_lastEvaluatedElapsed, _lastEvaluatedNorm);
        }

        public void SyncDuration(float targetDurationSeconds) {
            if (_disposed) {
                return;
            }

            if (float.IsNaN(targetDurationSeconds) || float.IsInfinity(targetDurationSeconds) || targetDurationSeconds <= 0f) {
                throw new FxStudioBuildException($"SyncDuration targetDurationSeconds must be finite and positive, got {targetDurationSeconds}.");
            }

            _durationOverride = targetDurationSeconds;
        }

        public void SetVariantScale(float variantScale) {
            if (_disposed) {
                return;
            }

            if (float.IsNaN(variantScale) || float.IsInfinity(variantScale) || variantScale <= 0f) {
                throw new FxStudioBuildException($"SetVariantScale must be finite and positive, got {variantScale}.");
            }

            _variantScale = Mathf.Clamp(variantScale, 0.5f, 2.5f);
            ApplyVariantScaleToEmitters();

            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                ce.HasLastSocketLocalPos = false;
                ce.LastSocketLocalPos = Vector3.zero;
                ce.LastSocketVelocity = Vector3.zero;
                ParticleSystem ps = ce.ParticleSystem;
                if (ps != null &&
                    !ce.IsSubEmitterChild &&
                    (ce.ParentMotionIndex >= 0 || ce.Spec.Socket != FxTrackSocket.DefaultRoot) &&
                    ce.Spec.SpawnMode == EmitterSpawnMode.Default &&
                    Mathf.Abs(ce.Spec.InheritMotionVelocityFactor) > 1e-5f) {
                    if (ce.ParentMotionIndex < 0 && ce.Spec.Socket != FxTrackSocket.DefaultRoot) {
                        ps.transform.localPosition = ResolveSocketLocalPosition(ce.Spec.Socket) + ce.Spec.LocalOffset * Blueprint.Scale;
                    }

                    ps.Simulate(0f, withChildren: ce.HasSubEmitters, restart: true, fixedTimeStep: false);
                    ce.InheritVelocityPrimed = true;
                } else {
                    ce.InheritVelocityPrimed = false;
                }
            }
        }

        public void NotifyShieldImpact(
            Vector3 worldPos,
            Vector3 worldNormal,
            float intensity = 1f,
            float durationSeconds = DefaultShieldImpactDuration) {
            if (_disposed || _shields.Count == 0) {
                return;
            }

            if (float.IsNaN(intensity) || float.IsInfinity(intensity)) {
                throw new FxStudioBuildException($"NotifyShieldImpact intensity must be finite, got {intensity}.");
            }

            if (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds <= 0f) {
                throw new FxStudioBuildException($"NotifyShieldImpact durationSeconds must be finite and positive, got {durationSeconds}.");
            }

            Vector3 centerWorld = _shields[0].Transform != null
                ? _shields[0].Transform.position
                : RootTransform.position + new Vector3(0f, 0.95f * _runtimeScale, 0f);

            Vector3 delta = worldPos - centerWorld;
            Vector3 dirWorld;
            if (delta.sqrMagnitude > 1e-5f) {
                dirWorld = delta.normalized;
            } else if (worldNormal.sqrMagnitude > 1e-5f) {
                dirWorld = worldNormal.normalized;
            } else {
                dirWorld = Vector3.forward;
            }

            Vector3 localDir = RootTransform.InverseTransformDirection(dirWorld);
            localDir = localDir.sqrMagnitude > 1e-6f ? localDir.normalized : Vector3.forward;

            int slotIndex = -1;
            for (int i = 0; i < MaxShieldImpacts; i++) {
                if (!_shieldImpacts[i].Active) {
                    slotIndex = i;
                    break;
                }
            }

            if (slotIndex < 0) {
                slotIndex = _nextShieldImpactWriteIndex;
                _nextShieldImpactWriteIndex = (_nextShieldImpactWriteIndex + 1) % MaxShieldImpacts;
            }

            _shieldImpacts[slotIndex] = new ShieldImpactSlot {
                LocalDirFromRoot = localDir,
                Elapsed = 0f,
                Duration = Mathf.Max(0.05f, durationSeconds),
                Intensity = Mathf.Clamp(intensity, 0.2f, 2.5f),
                Active = true
            };

            float effectiveProgress = _hasProgressOverride ? _overrideProgress01 : _lastEvaluatedNorm;
            for (int i = 0; i < _shields.Count; i++) {
                EvaluateShield(_shields[i], _lastEvaluatedElapsed, effectiveProgress);
            }
        }

        public void AdvanceShieldImpacts(float deltaTime) {
            if (_disposed || deltaTime <= 0f) {
                return;
            }

            for (int i = 0; i < MaxShieldImpacts; i++) {
                if (!_shieldImpacts[i].Active) {
                    continue;
                }

                float next = _shieldImpacts[i].Elapsed + deltaTime;
                if (next >= _shieldImpacts[i].Duration) {
                    _shieldImpacts[i] = default;
                } else {
                    _shieldImpacts[i].Elapsed = next;
                }
            }
        }

        public void ClearShieldImpacts() {
            for (int i = 0; i < MaxShieldImpacts; i++) {
                _shieldImpacts[i] = default;
            }

            _nextShieldImpactWriteIndex = 0;
        }

        public void ClearDynamicOverrides() {
            _hasDimensionsOverride = false;
            _overrideWidth = 0f;
            _overrideLength = 0f;
            _hasArcAngleOverride = false;
            _overrideConeAngleDeg = 0f;
            _hasProgressOverride = false;
            _overrideProgress01 = 0f;
            _durationOverride = 0f;
            _variantScale = 1f;
            _stopFadeAlphaMultiplier = 1f;
            _isEmittingStopped = false;
            ClearShieldImpacts();
        }

        public void StopEmittingAll() {
            if (_disposed) {
                return;
            }

            _isEmittingStopped = true;
            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                if (ce.IsSubEmitterChild) {
                    continue;
                }

                ParticleSystem ps = ce.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                ParticleSystem.EmissionModule emission = ps.emission;
                emission.enabled = false;
                ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }

            for (int i = 0; i < _trails.Count; i++) {
                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null) {
                    tr.emitting = false;
                }
            }

            StopRibbonTrailsEmitting();
        }

        public bool HasAnyAliveParticles() {
            if (_disposed) {
                return false;
            }

            for (int i = 0; i < _emitters.Count; i++) {
                if (_emitters[i].IsMuted) {
                    continue;
                }

                ParticleSystem ps = _emitters[i].ParticleSystem;
                if (ps != null && ps.particleCount > 0) {
                    return true;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                if (_meshArrays[i].IsMuted) {
                    continue;
                }

                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs != null && sparkPs.particleCount > 0) {
                    return true;
                }
            }

            return false;
        }

        public bool HasAnyAliveTrailPoints() {
            if (_disposed) {
                return false;
            }

            for (int i = 0; i < _trails.Count; i++) {
                if (_trails[i].IsMuted) {
                    continue;
                }

                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null && tr.enabled && tr.positionCount > 0) {
                    return true;
                }
            }

            return HasAnyAliveRibbonTrails();
        }

        public void SyncFloorCollisionPlaneToWorldFloor(float floorWorldY = FxStudioPaths.FloorPlaneAnchorBias) {
            if (_disposed || _floorCollisionPlane == null) {
                return;
            }

            Vector3 worldPos = _floorCollisionPlane.position;
            worldPos.y = floorWorldY;
            _floorCollisionPlane.position = worldPos;

            float floorSurfaceY = floorWorldY - FxStudioPaths.FloorPlaneAnchorBias;
            for (int i = 0; i < _decals.Count; i++) {
                FxCompiledDecal decal = _decals[i];
                if (decal.Transform != null &&
                    decal.Spec.SnapToFloor &&
                    decal.ParentMotionIndex < 0 &&
                    Mathf.Abs(decal.Spec.LocalRotationEuler.x) < 1e-3f &&
                    Mathf.Abs(decal.Spec.LocalRotationEuler.z) < 1e-3f) {
                    Vector3 decalWorld = decal.Transform.position;
                    decalWorld.y = floorSurfaceY + decal.Spec.ElevationBias;
                    decal.Transform.position = decalWorld;
                }
            }
        }

        public void SetPalette(FxPalette? palette) {
            HasPalette = palette.HasValue;
            _activePalette = palette ?? FxContext.NeutralPalette;
            Blueprint.SetPalette(palette);

            for (int i = 0; i < _emitters.Count; i++) {
                ApplyEmitterPalette(_emitters[i]);
            }
        }

        internal void RefreshTextureRequirements() {
            bool needsDepth = false;
            bool needsOpaque = false;

            for (int i = 0; i < _emitters.Count; i++) {
                InspectRendererTextureRequirements(_emitters[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _decals.Count; i++) {
                InspectRendererTextureRequirements(_decals[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _slashes.Count; i++) {
                InspectRendererTextureRequirements(_slashes[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _trails.Count; i++) {
                InspectRendererTextureRequirements(_trails[i].TrailRenderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                InspectRendererTextureRequirements(_ribbonTrails[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _shields.Count; i++) {
                InspectRendererTextureRequirements(_shields[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _beams.Count; i++) {
                InspectRendererTextureRequirements(_beams[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                InspectRendererTextureRequirements(_meshes3D[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                InspectMaterialTextureRequirements(ma.InstancedMaterial, ref needsDepth, ref needsOpaque);
                InspectMaterialTextureRequirements(ma.CapInstancedMaterial, ref needsDepth, ref needsOpaque);
                InspectMaterialTextureRequirements(ma.ImpactShockMaterial, ref needsDepth, ref needsOpaque);
                InspectRendererTextureRequirements(ma.RibbonRenderer, ref needsDepth, ref needsOpaque);
                InspectRendererTextureRequirements(ma.ImpactSparkRenderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                InspectRendererTextureRequirements(_boundMeshShells[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                InspectRendererTextureRequirements(_outerShells[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                InspectRendererTextureRequirements(_gpuFields[i].Renderer, ref needsDepth, ref needsOpaque);
            }

            NeedsDepthTexture = needsDepth;
            NeedsOpaqueTexture = needsOpaque;
        }

        private static void InspectRendererTextureRequirements(
            Renderer renderer,
            ref bool needsDepth,
            ref bool needsOpaque) {
            if (renderer == null || (needsDepth && needsOpaque)) {
                return;
            }

            InspectMaterialTextureRequirements(renderer.sharedMaterial, ref needsDepth, ref needsOpaque);
        }

        private static void InspectMaterialTextureRequirements(
            Material mat,
            ref bool needsDepth,
            ref bool needsOpaque) {
            if (mat == null || (needsDepth && needsOpaque)) {
                return;
            }

            Shader shader = mat.shader;
            if (shader == null) {
                return;
            }

            if (!needsDepth) {
                if (IsTruthyShaderTag(mat.GetTag("RequiresDepthTexture", false)) ||
                    IsTruthyShaderTag(mat.GetTag("FxRequiresDepth", false)) ||
                    IsTruthyShaderTag(mat.GetTag("FxRequiresDepthTexture", false)) ||
                    mat.HasProperty("_CameraDepthTexture")) {
                    needsDepth = true;
                }
            }

            if (!needsOpaque) {
                if (IsTruthyShaderTag(mat.GetTag("RequiresOpaqueTexture", false)) ||
                    IsTruthyShaderTag(mat.GetTag("FxRequiresOpaque", false)) ||
                    IsTruthyShaderTag(mat.GetTag("FxRequiresOpaqueTexture", false)) ||
                    mat.HasProperty("_CameraOpaqueTexture")) {
                    needsOpaque = true;
                }
            }
        }

        private static bool IsTruthyShaderTag(string tagValue) {
            if (string.IsNullOrEmpty(tagValue)) {
                return false;
            }

            return string.Equals(tagValue, "True", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(tagValue, "On", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(tagValue, "1", StringComparison.Ordinal);
        }

        public void ApplyLiveUniformFloat(string uniformName, float value, string trackName = null) {
            if (_disposed) {
                return;
            }

            FxUniform.ValidateName(uniformName);
            if (float.IsNaN(value) || float.IsInfinity(value)) {
                throw new FxStudioBuildException($"ApplyLiveUniformFloat '{uniformName}' value must be finite, got {value}.");
            }

            ApplyLiveUniformInternal(trackName, uniformName, FxScriptContext.KindFloat, new Vector4(value, 0f, 0f, 0f), 0);
        }

        public void ApplyLiveUniformColor(string uniformName, Color value, string trackName = null) {
            if (_disposed) {
                return;
            }

            FxUniform.ValidateName(uniformName);
            if (float.IsNaN(value.r) || float.IsInfinity(value.r) ||
                float.IsNaN(value.g) || float.IsInfinity(value.g) ||
                float.IsNaN(value.b) || float.IsInfinity(value.b) ||
                float.IsNaN(value.a) || float.IsInfinity(value.a)) {
                throw new FxStudioBuildException($"ApplyLiveUniformColor '{uniformName}' color components must be finite.");
            }

            ApplyLiveUniformInternal(trackName, uniformName, FxScriptContext.KindColor, new Vector4(value.r, value.g, value.b, value.a), 0);
        }

        public void ApplyLiveUniformVector(string uniformName, Vector4 value, string trackName = null) {
            if (_disposed) {
                return;
            }

            FxUniform.ValidateName(uniformName);
            if (float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                float.IsNaN(value.z) || float.IsInfinity(value.z) ||
                float.IsNaN(value.w) || float.IsInfinity(value.w)) {
                throw new FxStudioBuildException($"ApplyLiveUniformVector '{uniformName}' components must be finite.");
            }

            ApplyLiveUniformInternal(trackName, uniformName, FxScriptContext.KindVector, value, 0);
        }

        private void ApplyLiveUniformInternal(string trackName, string uniformName, byte kind, Vector4 value, int intValue) {
            string normalizedTrack = string.IsNullOrEmpty(trackName) ? null : trackName;
            Blueprint.UpsertUniformBindingConstant(normalizedTrack, uniformName, kind, value, intValue, out int bindingIdx);

            int requiredLen = Blueprint.UniformBindings.Count;
            if (_uniformValues == null || _uniformValues.Length < requiredLen) {
                int nextLen = Math.Max(requiredLen, (_uniformValues != null ? _uniformValues.Length : 0) * 2);
                Array.Resize(ref _uniformValues, nextLen);
                Array.Resize(ref _uniformIntValues, nextLen);
                Array.Resize(ref _uniformActive, nextLen);
            }

            _uniformValues[bindingIdx] = value;
            _uniformIntValues[bindingIdx] = intValue;
            _uniformActive[bindingIdx] = true;

            int propId = Shader.PropertyToID(uniformName);
            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                if (normalizedTrack != null && !string.Equals(ma.Spec.Name, normalizedTrack, StringComparison.Ordinal)) {
                    continue;
                }

                SetUniformOnMaterial(ma.InstancedMaterial, propId, kind, value, intValue);
                SetUniformOnMaterial(ma.CapInstancedMaterial, propId, kind, value, intValue);
                SetUniformOnMaterial(ma.ImpactShockMaterial, propId, kind, value, intValue);
            }

            EvaluateNonParticleTracks(_lastEvaluatedElapsed, _lastEvaluatedNorm);
        }

        public void SetRuntimeScale(float scale) {
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) {
                throw new FxStudioBuildException($"Runtime scale must be finite and positive, got {scale}.");
            }

            _runtimeScale = scale;
            RootTransform.localScale = Vector3.one * scale;
            for (int i = 0; i < _trails.Count; i++) {
                if (_trails[i].TrailRenderer != null) {
                    _trails[i].TrailRenderer.widthMultiplier = scale;
                }
            }
        }

        public void ResetForDeterministicEval(uint seed) {
            if (_disposed) {
                return;
            }

            uint baseSeed = seed == 0u ? 1u : seed;
            _currentSeed = baseSeed;
            _simTimeCursor = 0f;
            _hasSteppedImpactSparks = false;
            _lastEvaluatedElapsed = 0f;
            _lastEvaluatedNorm = 0f;
            _stopFadeAlphaMultiplier = 1f;
            _isEmittingStopped = false;
            ClearShieldImpacts();
            EvaluateMotionsAtTime(0f);

            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                ParticleSystem ps = ce.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                ParticleSystem.EmissionModule emission = ps.emission;
                emission.enabled = !ce.IsMuted;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(true);
                ps.useAutoRandomSeed = false;
                uint branchSeed = FxRng.ForkSeed(baseSeed, (uint)(i + 1) * 7919u);
                ps.randomSeed = branchSeed;
                ce.InitialSeed = branchSeed;
                ce.CustomSpawnState.Reset(branchSeed);
                ce.HasLastSocketLocalPos = false;
                ce.LastSocketLocalPos = Vector3.zero;
                ce.LastSocketVelocity = Vector3.zero;
                ce.CachedBounceParticleCount = -1;
                ce.CachedBounceSimTime = -1f;
                ApplyEmitterPalette(ce);

                if (ce.Renderer != null) {
                    ce.Renderer.enabled = !ce.IsMuted;
                }
            }

            ApplyVariantScaleToEmitters();

            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                ParticleSystem ps = ce.ParticleSystem;
                if (ps != null &&
                    !ce.IsSubEmitterChild &&
                    (ce.ParentMotionIndex >= 0 || ce.Spec.Socket != FxTrackSocket.DefaultRoot) &&
                    ce.Spec.SpawnMode == EmitterSpawnMode.Default &&
                    Mathf.Abs(ce.Spec.InheritMotionVelocityFactor) > 1e-5f) {
                    if (ce.ParentMotionIndex < 0 && ce.Spec.Socket != FxTrackSocket.DefaultRoot) {
                        ps.transform.localPosition = ResolveSocketLocalPosition(ce.Spec.Socket) + ce.Spec.LocalOffset * Blueprint.Scale;
                    }

                    ps.Simulate(0f, withChildren: ce.HasSubEmitters, restart: true, fixedTimeStep: false);
                    ce.InheritVelocityPrimed = true;
                } else {
                    ce.InheritVelocityPrimed = false;
                }
            }

            for (int i = 0; i < _trails.Count; i++) {
                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null) {
                    tr.Clear();
                    tr.emitting = false;
                    tr.widthMultiplier = _runtimeScale;
                }
            }

            ResetRibbonTrails();
            RebuildAllArrayImpactSchedules();
            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                if (ma.Spec.LayoutKind == ArrayLayoutKind.ScatterDisc) {
                    int cnt = Mathf.Clamp(ma.Spec.Count, 1, TrackArraySpec.MaxInstanceCount);
                    if (ma.ScatterPositions == null || ma.ScatterPositions.Length != cnt || ma.ScatterPositionsSeed != baseSeed) {
                        ma.ScatterPositions = ComputeScatterDiscPositions(in ma.Spec, cnt, baseSeed, ma.TrackSalt);
                        ma.ScatterPositionsSeed = baseSeed;
                    }
                }

                if (ma.VariantMeshes != null && ma.VariantMeshes.Length > 1 && ma.PreviewTransforms != null) {
                    int cnt = Mathf.Min(ma.PreviewTransforms.Length, Mathf.Clamp(ma.Spec.Count, 1, TrackArraySpec.MaxInstanceCount));
                    for (int k = 0; k < cnt; k++) {
                        Transform pt = ma.PreviewTransforms[k];
                        if (pt == null) {
                            continue;
                        }

                        var mf = pt.GetComponent<MeshFilter>();
                        if (mf != null) {
                            int vIdx = GetItemVariantIndex(in ma.Spec, k, ma.VariantMeshes.Length, baseSeed, ma.TrackSalt);
                            mf.sharedMesh = ma.VariantMeshes[vIdx];
                        }
                    }
                }

                if (ma.ImpactSparkSystem != null) {
                    ma.ImpactSparkSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ma.ImpactSparkSystem.Clear(true);
                    ma.ImpactSparkSystem.useAutoRandomSeed = false;
                    ma.ImpactSparkSystem.randomSeed = FxRng.ForkSeed(baseSeed, ma.TrackSalt ^ 0x51A7u);
                }

                if (ma.ImpactLightPool != null) {
                    for (int l = 0; l < ma.ImpactLightPool.Length; l++) {
                        if (ma.ImpactLightPool[l] != null) {
                            ma.ImpactLightPool[l].enabled = false;
                        }
                    }
                }
            }
        }

        public void SimulateParticleStep(float deltaTime, bool restart, bool fixedTimeStep) {
            if (_disposed) {
                return;
            }

            float prevSimTime = restart ? 0f : _simTimeCursor;
            float nextSimTime = prevSimTime + Mathf.Max(0f, deltaTime);
            bool includeImpactStepStart = restart || !_hasSteppedImpactSparks;
            _simTimeCursor = nextSimTime;
            _hasSteppedImpactSparks = true;

            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                if (ce.IsMuted) {
                    if (ce.Renderer != null) {
                        ce.Renderer.enabled = false;
                    }

                    continue;
                }

                if (ce.IsSubEmitterChild) {
                    continue;
                }

                ParticleSystem ps = ce.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                if (ce.ParentMotionIndex < 0 && ce.Spec.Socket != FxTrackSocket.DefaultRoot) {
                    Vector3 newLocalPos = ResolveSocketLocalPosition(ce.Spec.Socket) + ce.Spec.LocalOffset * Blueprint.Scale;
                    ce.LastSocketVelocity = (!restart && ce.HasLastSocketLocalPos && deltaTime > 1e-5f)
                        ? (newLocalPos - ce.LastSocketLocalPos) / deltaTime
                        : Vector3.zero;
                    ce.LastSocketLocalPos = newLocalPos;
                    ce.HasLastSocketLocalPos = true;
                    ps.transform.localPosition = newLocalPos;
                }

                bool withChildren = ce.HasSubEmitters;
                if (ce.Spec.SpawnMode != EmitterSpawnMode.Default) {
                    if (restart) {
                        ps.Simulate(0f, withChildren: withChildren, restart: true, fixedTimeStep: false);
                    }

                    if (!_isEmittingStopped) {
                        Vector3 inheritedSimVelocity = Vector3.zero;
                        if (Mathf.Abs(ce.Spec.InheritMotionVelocityFactor) > 1e-5f) {
                            if (ce.ParentMotionIndex >= 0 && ce.ParentMotionIndex < _motions.Count) {
                                inheritedSimVelocity = _motions[ce.ParentMotionIndex].LastVelocity * ce.Spec.InheritMotionVelocityFactor;
                            } else if (ce.Spec.Socket != FxTrackSocket.DefaultRoot) {
                                inheritedSimVelocity = ce.LastSocketVelocity * ce.Spec.InheritMotionVelocityFactor;
                            }
                        }
                        var spawnParams = BuildScaledSpawnParams(ce, _variantScale);
                        FxEmitterSpawnHelper.EmitForStep(
                            ps,
                            ref ce.CustomSpawnState,
                            in spawnParams,
                            prevSimTime,
                            nextSimTime,
                            Blueprint.Scale,
                            inheritedSimVelocity);
                    }

                    ps.Simulate(deltaTime, withChildren: withChildren, restart: false, fixedTimeStep: fixedTimeStep);
                } else {
                    bool effectiveRestart = restart;
                    if (restart && ce.InheritVelocityPrimed) {
                        ce.InheritVelocityPrimed = false;
                        effectiveRestart = false;
                    }

                    ps.Simulate(deltaTime, withChildren: withChildren, restart: effectiveRestart, fixedTimeStep: fixedTimeStep);
                }

                ce.CachedBounceParticleCount = -1;
                if (ce.UseAnalyticFloorBounce) {
                    FxEmitterSpawnHelper.ApplyAnalyticFloorBounceWithCount(
                        ps,
                        ref ce.ParticleScratch,
                        GetFloorSurfaceWorldY() + 0.02f,
                        ce.Spec.BounceFactor,
                        ce.Spec.DampenFactor,
                        ce.Spec.AngularDampenFactor,
                        ce.Spec.FloorRadiusScale,
                        out int bounceCount);
                    ce.CachedBounceParticleCount = bounceCount;
                    ce.CachedBounceSimTime = _simTimeCursor;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                ParticleSystem sparkPs = ma.ImpactSparkSystem;
                if (sparkPs == null || ma.IsMuted) {
                    continue;
                }

                if (restart) {
                    sparkPs.Simulate(0f, withChildren: false, restart: true, fixedTimeStep: false);
                }

                ArrayItemImpactSpec impact = ma.Spec.ItemImpact;
                if (!_isEmittingStopped && impact != null && impact.Enabled && impact.SpawnSparks && ma.ImpactEvents != null) {
                    EmitImpactSparksForStep(ma, impact, sparkPs, prevSimTime, nextSimTime, includeImpactStepStart);
                }

                sparkPs.Simulate(deltaTime, withChildren: false, restart: false, fixedTimeStep: fixedTimeStep);
            }
        }

        private bool HasAnyImpactSparkSystems() {
            for (int i = 0; i < _meshArrays.Count; i++) {
                if (_meshArrays[i].ImpactSparkSystem != null) {
                    return true;
                }
            }

            return false;
        }

        private void EmitImpactSparksForStep(
            FxCompiledMeshArray ma,
            ArrayItemImpactSpec impact,
            ParticleSystem sparkPs,
            float prevSimTime,
            float nextSimTime,
            bool includeStart) {
            Color baseCol = HasPalette ? _activePalette.GetRoleColor(impact.SparkColorRole) : Color.white;
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * 255f), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * 255f), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * 255f), 0, 255);
            var startColor = new Color32(r, g, b, 255);

            float floorLocalY = _floorCollisionPlane != null ? _floorCollisionPlane.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias : 0f;
            float scale = Blueprint.Scale;
            bool looping = ma.Spec.Looping;
            float loopDur = looping
                ? Mathf.Max(0.01f, ma.Spec.ItemDuration > 0f ? ma.Spec.ItemDuration : (ma.Spec.Duration > 0f ? ma.Spec.Duration : EffectiveDuration))
                : 0f;

            for (int e = 0; e < ma.ImpactEvents.Length; e++) {
                ArrayItemImpactEvent evt = ma.ImpactEvents[e];
                if (!looping) {
                    bool inStep = includeStart
                        ? (evt.TimeSeconds >= prevSimTime && evt.TimeSeconds <= nextSimTime)
                        : (evt.TimeSeconds > prevSimTime && evt.TimeSeconds <= nextSimTime);
                    if (!inStep) {
                        continue;
                    }

                    EmitImpactSparkBurst(ma, impact, sparkPs, in evt, floorLocalY, scale, startColor, 0u);
                } else {
                    int firstCycle = Mathf.Max(0, Mathf.FloorToInt((prevSimTime - evt.TimeSeconds) / loopDur));
                    int lastCycle = Mathf.FloorToInt((nextSimTime - evt.TimeSeconds) / loopDur);
                    if (lastCycle < firstCycle) {
                        continue;
                    }

                    for (int c = firstCycle; c <= lastCycle; c++) {
                        float fireTime = evt.TimeSeconds + c * loopDur;
                        bool inStep = includeStart
                            ? (fireTime >= prevSimTime && fireTime <= nextSimTime)
                            : (fireTime > prevSimTime && fireTime <= nextSimTime);
                        if (!inStep) {
                            continue;
                        }

                        EmitImpactSparkBurst(ma, impact, sparkPs, in evt, floorLocalY, scale, startColor, (uint)c * 16777619u);
                    }
                }
            }
        }

        private void EmitImpactSparkBurst(
            FxCompiledMeshArray ma,
            ArrayItemImpactSpec impact,
            ParticleSystem sparkPs,
            in ArrayItemImpactEvent evt,
            float floorLocalY,
            float scale,
            Color32 startColor,
            uint cycleSalt) {
            Vector3 emitPos = evt.LocalPos;
            emitPos.y = Mathf.Max(emitPos.y, floorLocalY + 0.04f * scale);
            uint rng = FxRng.ForkSeed(_currentSeed, ma.TrackSalt ^ (uint)((evt.ItemIndex + 1) * 104729u) ^ cycleSalt ^ 0x9E3779B9u);

            for (int s = 0; s < impact.SparksPerImpact; s++) {
                float angle = FxRng.NextFloat(ref rng) * (Mathf.PI * 2f);
                float upBias = FxRng.Range(ref rng, 0.35f, 1.0f);
                float horiz = Mathf.Sqrt(Mathf.Max(0.01f, 1f - upBias * upBias));
                Vector3 dir = new Vector3(Mathf.Cos(angle) * horiz, upBias, Mathf.Sin(angle) * horiz).normalized;
                float speed = FxRng.Range(ref rng, impact.SparkSpeedMin, impact.SparkSpeedMax) * scale;
                float life = FxRng.Range(ref rng, impact.SparkLifetimeMin, impact.SparkLifetimeMax);
                float size = FxRng.Range(ref rng, impact.SparkSizeMin, impact.SparkSizeMax) * scale;

                var ep = new ParticleSystem.EmitParams {
                    position = emitPos,
                    velocity = dir * speed,
                    startLifetime = life,
                    startSize = size,
                    startColor = startColor
                };
                sparkPs.Emit(ep, 1);
            }
        }

        public void ClearParticlesAndTrails() {
            if (_disposed) {
                return;
            }

            _sharedMpb.Clear();

            for (int i = 0; i < _emitters.Count; i++) {
                ParticleSystem ps = _emitters[i].ParticleSystem;
                if (ps != null) {
                    ParticleSystem.EmissionModule emission = ps.emission;
                    emission.enabled = true;
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Clear(true);
                }
            }

            for (int i = 0; i < _trails.Count; i++) {
                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null) {
                    tr.Clear();
                    tr.emitting = false;
                    tr.enabled = false;
                }
            }

            ResetRibbonTrails();

            for (int i = 0; i < _decals.Count; i++) {
                if (_decals[i].Renderer != null) {
                    _decals[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _slashes.Count; i++) {
                if (_slashes[i].Renderer != null) {
                    _slashes[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _shields.Count; i++) {
                if (_shields[i].Renderer != null) {
                    _shields[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _beams.Count; i++) {
                if (_beams[i].Renderer != null) {
                    _beams[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                if (_meshes3D[i].Renderer != null) {
                    _meshes3D[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                DisableMeshArrayRenderers(ma);
                ma.ActiveInstanceCount = 0;
                ma.LastEvaluatedActive = false;
                ma.LastEvaluatedAlpha = 0f;
                ma.HasValidWorldBounds = false;
                if (ma.ElementActive != null) {
                    Array.Clear(ma.ElementActive, 0, ma.ElementActive.Length);
                }

                ma.ArrayMpb?.Clear();
                ma.CapArrayMpb?.Clear();
                ma.RibbonBuffer?.Clear();
                ma.RibbonMpb?.Clear();
                ma.ImpactShockActiveCount = 0;
                ma.ImpactShockMpb?.Clear();
                if (ma.ImpactSparkSystem != null) {
                    ma.ImpactSparkSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ma.ImpactSparkSystem.Clear(true);
                }
                if (ma.ImpactLightPool != null) {
                    for (int l = 0; l < ma.ImpactLightPool.Length; l++) {
                        if (ma.ImpactLightPool[l] != null) {
                            ma.ImpactLightPool[l].enabled = false;
                        }
                    }
                }
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                if (_boundMeshShells[i].Renderer != null) {
                    _boundMeshShells[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                if (_outerShells[i].Renderer != null) {
                    _outerShells[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                FxCompiledGpuField gf = _gpuFields[i];
                if (gf.Renderer != null) {
                    gf.Renderer.enabled = false;
                }

                gf.LastEvaluatedActive = false;
                gf.LastEvaluatedAlpha = 0f;
            }

            for (int i = 0; i < _lights.Count; i++) {
                if (_lights[i].Light != null) {
                    _lights[i].Light.enabled = false;
                }
            }
        }

        public void Dispose() {
            if (_disposed) {
                return;
            }

            _disposed = true;
            ClearTargetRendererBinding();
            ClearSocketOverrides();
            _sharedMpb.Clear();
            _cachedTempRampGradient = null;
            _hasCachedTempRamp = false;

            for (int i = 0; i < _emitters.Count; i++) {
                _emitters[i].CustomShapeTexture = null;
                _emitters[i].CustomShape2Texture = null;
                _emitters[i].ParticleScratch = null;
                _emitters[i].CachedBounceParticleCount = -1;
                if (!string.IsNullOrEmpty(_emitters[i].Spec.CustomMesh3DName) && _emitters[i].Renderer != null) {
                    _emitters[i].Renderer.mesh = null;
                }
            }

            for (int i = 0; i < _decals.Count; i++) {
                _decals[i].CustomShapeTexture = null;
                _decals[i].CustomShape2Texture = null;
            }

            for (int i = 0; i < _slashes.Count; i++) {
                _slashes[i].CustomShapeTexture = null;
                _slashes[i].CustomShape2Texture = null;
            }

            for (int i = 0; i < _trails.Count; i++) {
                _trails[i].CustomShapeTexture = null;
                _trails[i].CustomShape2Texture = null;
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                _ribbonTrails[i].CustomShapeTexture = null;
                _ribbonTrails[i].CustomShape2Texture = null;
                _ribbonTrails[i].Buffer?.Clear();
            }

            for (int i = 0; i < _beams.Count; i++) {
                _beams[i].CustomShapeTexture = null;
                _beams[i].CustomShape2Texture = null;
            }

            for (int i = 0; i < _shields.Count; i++) {
                _shields[i].CustomShapeTexture = null;
                _shields[i].CustomShape2Texture = null;
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                _meshes3D[i].CustomShapeTexture = null;
                _meshes3D[i].CustomShape2Texture = null;
                if (!string.IsNullOrEmpty(_meshes3D[i].Spec.CustomMesh3DName) && _meshes3D[i].MeshFilter != null) {
                    _meshes3D[i].MeshFilter.sharedMesh = null;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                ma.CustomShapeTexture = null;
                ma.CustomShape2Texture = null;
                ma.SharedMesh = null;
                ma.VariantMeshes = null;
                ma.VariantLocalBounds = null;
                ma.VariantMatrices = null;
                ma.VariantColors = null;
                ma.VariantData = null;
                ma.VariantActiveCounts = null;
                ma.VariantMpbs = null;
                ma.ElementVariantIndices = null;
                ma.ScatterPositions = null;
                ma.InstancedMaterial = null;
                ma.CapMesh = null;
                ma.CapInstancedMaterial = null;
                ma.RibbonMesh = null;
                ma.RibbonBuffer?.Clear();
                ma.RibbonBuffer = null;
                ma.RibbonMpb?.Clear();
                ma.RibbonMpb = null;
                ma.ActiveInstanceCount = 0;
                ma.LastEvaluatedActive = false;
                if (ma.ElementActive != null) {
                    Array.Clear(ma.ElementActive, 0, ma.ElementActive.Length);
                }

                ma.ArrayMpb?.Clear();
                ma.ArrayMpb = null;
                ma.CapArrayMpb?.Clear();
                ma.CapArrayMpb = null;
                ma.ImpactShockMesh = null;
                ma.ImpactShockMaterial = null;
                ma.ImpactShockActiveCount = 0;
                ma.ImpactShockMpb?.Clear();
                ma.ImpactShockMpb = null;
                ma.ImpactSparkSystem = null;
                ma.ImpactSparkRenderer = null;
                ma.ImpactLightPool = null;
                ma.ImpactEvents = null;

                if (ma.ImpactShockPreviewMpbs != null) {
                    for (int k = 0; k < ma.ImpactShockPreviewMpbs.Length; k++) {
                        ma.ImpactShockPreviewMpbs[k]?.Clear();
                        ma.ImpactShockPreviewMpbs[k] = null;
                    }
                }

                if (ma.PreviewMpbs != null) {
                    for (int k = 0; k < ma.PreviewMpbs.Length; k++) {
                        ma.PreviewMpbs[k]?.Clear();
                        ma.PreviewMpbs[k] = null;
                    }
                }

                if (ma.CapPreviewMpbs != null) {
                    for (int k = 0; k < ma.CapPreviewMpbs.Length; k++) {
                        ma.CapPreviewMpbs[k]?.Clear();
                        ma.CapPreviewMpbs[k] = null;
                    }
                }
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                _boundMeshShells[i].CustomShapeTexture = null;
                _boundMeshShells[i].CustomShape2Texture = null;
                if (_boundMeshShells[i].MeshFilter != null) {
                    _boundMeshShells[i].MeshFilter.sharedMesh = null;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                _outerShells[i].CustomShapeTexture = null;
                _outerShells[i].CustomShape2Texture = null;
                if (_outerShells[i].MeshFilter != null) {
                    _outerShells[i].MeshFilter.sharedMesh = null;
                }
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                FxCompiledGpuField gf = _gpuFields[i];
                gf.CustomShapeTexture = null;
                gf.CustomShape2Texture = null;
                gf.Mesh = null;
                if (gf.MeshFilter != null) {
                    gf.MeshFilter.sharedMesh = null;
                }
            }

            for (int i = 0; i < _acquiredShape2DHashes.Count; i++) {
                FxShapeCache.Release2D(_acquiredShape2DHashes[i]);
            }

            _acquiredShape2DHashes.Clear();

            for (int i = 0; i < _acquiredMesh3DHashes.Count; i++) {
                FxShapeCache.ReleaseMesh3D(_acquiredMesh3DHashes[i]);
            }

            _acquiredMesh3DHashes.Clear();

            for (int i = 0; i < _ownedMaterials.Count; i++) {
                Material mat = _ownedMaterials[i];
                if (mat != null) {
                    if (Application.isPlaying) {
                        UnityEngine.Object.Destroy(mat);
                    } else {
                        UnityEngine.Object.DestroyImmediate(mat);
                    }
                }
            }

            _ownedMaterials.Clear();

            for (int i = 0; i < _ownedMeshes.Count; i++) {
                Mesh mesh = _ownedMeshes[i];
                if (mesh != null) {
                    if (Application.isPlaying) {
                        UnityEngine.Object.Destroy(mesh);
                    } else {
                        UnityEngine.Object.DestroyImmediate(mesh);
                    }
                }
            }

            _ownedMeshes.Clear();

            if (RootObject != null) {
                if (Application.isPlaying) {
                    UnityEngine.Object.Destroy(RootObject);
                } else {
                    UnityEngine.Object.DestroyImmediate(RootObject);
                }
            }
        }

        private void ApplyVariantScaleToEmitters() {
            float rateMul = Mathf.Lerp(1f, _variantScale, 0.70f);
            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                ParticleSystem ps = ce.ParticleSystem;
                if (ps == null || ce.Spec.SpawnMode != EmitterSpawnMode.Default) {
                    continue;
                }

                ParticleSystem.EmissionModule em = ps.emission;
                em.rateOverTime = ce.Spec.RateOverTime * rateMul;

                EmitterBurstSpec[] bursts = ce.ResolvedBursts;
                if (bursts != null && bursts.Length > 0 && ce.CachedBurstArray != null && ce.CachedBurstArray.Length == bursts.Length) {
                    for (int bi = 0; bi < bursts.Length; bi++) {
                        short scaledBurst = (short)Mathf.Clamp(
                            Mathf.RoundToInt(bursts[bi].Count * rateMul),
                            1,
                            Mathf.Min(ce.Spec.MaxParticles, short.MaxValue));
                        ce.CachedBurstArray[bi] = new ParticleSystem.Burst(bursts[bi].Time, scaledBurst);
                    }

                    em.SetBursts(ce.CachedBurstArray);
                }
            }
        }

        private static EmitterSpawnParams BuildScaledSpawnParams(FxCompiledEmitter ce, float variantScale) {
            EmitterSpec spec = ce.Spec;
            if (Mathf.Abs(variantScale - 1f) <= 1e-4f) {
                return new EmitterSpawnParams(spec, ce.ResolvedBursts);
            }

            float rateMul = Mathf.Lerp(1f, variantScale, 0.70f);
            float sizeMul = Mathf.Lerp(1f, variantScale, 0.25f);
            float swirlMul = Mathf.Lerp(1f, variantScale, 0.45f);
            int scaledBurst = spec.BurstCount > 0
                ? Mathf.Clamp(Mathf.RoundToInt(spec.BurstCount * rateMul), 1, spec.MaxParticles)
                : 0;

            EmitterBurstSpec[] scaledBursts = null;
            if (ce.ResolvedBursts != null && ce.ResolvedBursts.Length > 0) {
                scaledBursts = ce.ScaledBurstsScratch;
                if (scaledBursts == null || scaledBursts.Length != ce.ResolvedBursts.Length) {
                    scaledBursts = new EmitterBurstSpec[ce.ResolvedBursts.Length];
                    ce.ScaledBurstsScratch = scaledBursts;
                }

                for (int bi = 0; bi < ce.ResolvedBursts.Length; bi++) {
                    EmitterBurstSpec src = ce.ResolvedBursts[bi];
                    scaledBursts[bi] = new EmitterBurstSpec {
                        Time = src.Time,
                        Count = Mathf.Clamp(Mathf.RoundToInt(src.Count * rateMul), 1, spec.MaxParticles)
                    };
                }
            }

            return new EmitterSpawnParams(
                spec.SpawnMode,
                spec.EmissionShape,
                spec.AlignMode,
                scaledBurst,
                spec.BurstTime,
                spec.RateOverTime * rateMul,
                spec.StartDelay,
                spec.Duration,
                spec.Looping,
                spec.LifetimeRange,
                spec.SpeedRange,
                spec.SizeRange * sizeMul,
                spec.StartRotationDegRange,
                spec.AngularVelocityDegRange,
                spec.EmissionRadius,
                spec.ShapeRadiusThickness,
                spec.SweepStartAngleDeg,
                spec.SweepAngleDeg,
                spec.SweepSpeedDegPerSec * swirlMul,
                spec.RadialBias,
                spec.TangentSwirl * swirlMul,
                spec.SpiralStep,
                spec.ConvergeMinRadius,
                spec.ConvergeMaxRadius,
                spec.ConvergeSpherical,
                spec.MultiColorGradient,
                scaledBursts);
        }
    }
}
