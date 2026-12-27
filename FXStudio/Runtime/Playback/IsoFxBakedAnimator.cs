using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Runtime {
    [Serializable]
    public struct BakedMotionTrack {
        public string Name;
        public Transform Transform;
        public FxTrackSocket Socket;
        public MotionPathKind PathKind;
        public Vector3 StartOffset;
        public Vector3 Direction;
        public float Distance;
        public float Radius;
        public float ArcHeight;
        public float HelixTurns;
        public float StartAngleDegrees;
        public float ArcSpanDegrees;
        public float AngularSpeed;
        public Vector3 LocalRotationEuler;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public bool OrientAlongVelocity;
        public AnimationCurve ProgressCurve;
        public AnimationCurve SpinAngleCurve;
        public AnimationCurve AngularSpeedCurve;
        public Vector3[] SplineWaypoints;
        public bool SplineClosed;
    }

    [Serializable]
    public struct BakedEmitterTrack {
        public string Name;
        public ParticleSystem ParticleSystem;
        public ParticleSystemRenderer Renderer;
        public uint InitialSeed;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool UseTemperatureRamp;
        public Gradient MultiColorGradient;
        public float AlphaScale;
        public float HdrMultiplier;
        public float Softness;
        public float DepthFadeDistance;
        public float NoiseScale;
        public float ScrollSpeed;
        public float ErosionAmount;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public IsometricAlignMode AlignMode;
        public int ParentMotionIndex;
        public bool IsSubEmitterChild;
        public bool HasSubEmitters;
        public string CollisionSubEmitterName;
        public string DeathSubEmitterName;
        public Mesh TargetMeshFallback;

        public EmitterSpawnMode SpawnMode;
        public EmissionShapeKind EmissionShape;
        public int BurstCount;
        public float BurstTime;
        public EmitterBurstSpec[] Bursts;
        public float RateOverTime;
        public float StartDelay;
        public float Duration;
        public bool Looping;
        public Vector2 LifetimeRange;
        public Vector2 SpeedRange;
        public Vector2 SizeRange;
        public Vector2 StartRotationDegRange;
        public Vector2 AngularVelocityDegRange;
        public float EmissionRadius;
        public float ShapeRadiusThickness;
        public float SweepStartAngleDeg;
        public float SweepAngleDeg;
        public float SweepSpeedDegPerSec;
        public float RadialBias;
        public float TangentSwirl;
        public float SpiralStep;
        public float ConvergeMinRadius;
        public float ConvergeMaxRadius;
        public bool ConvergeSpherical;
        public float Drag;
        public float OrbitVelocityY;
        public float OrbitVelocityX;
        public float OrbitVelocityZ;
        public float RadialVelocity;
        public float ChargeOrbitBoost;
        public float ChargeHdrBoost;
        public float InheritMotionVelocityFactor;
        public bool HasZWriteOverride;
        public bool ZWrite;

        public Vector3 LocalOffset;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public float AlphaCutoff;
        public Vector4 TightUvBounds;
        public bool TwoSided;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool UseAnalyticFloorBounce;
        public float BounceFactor;
        public float DampenFactor;
        public float AngularDampenFactor;
        public float FloorRadiusScale;
    }

    [Serializable]
    public struct BakedDecalTrack {
        public string Name;
        public Transform Transform;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public DecalShape Shape;
        public DecalWipeMode WipeMode;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public float SpinDegPerSec;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public float Radius;
        public float Length;
        public float RingThickness;
        public float ConeAngleDegrees;
        public float ElevationBias;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float Alpha;
        public float HdrMultiplier;
        public float Softness;
        public float NoiseScale;
        public float DarkCoreContrast;
        public bool SnapToFloor;
        public AnimationCurve ScaleCurve;
        public AnimationCurve AlphaCurve;
        public AnimationCurve ProgressCurve;
        public int ParentMotionIndex;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public float AlphaCutoff;
        public Vector4 TightUvBounds;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
        public float ChargeSpinBoost;
        public float ChargeScaleBoost;
        public float ChargeHdrBoost;
    }

    [Serializable]
    public struct BakedSlashTrack {
        public string Name;
        public Transform Transform;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public Vector3 LocalOffset;
        public float HeightOffset;
        public float TiltAngleDegrees;
        public float YawDegrees;
        public float RollDegrees;
        public Vector3 AngularVelocityEuler;
        public float StartTime;
        public float Duration;
        public float ScrollSpeed;
        public float ErosionAmount;
        public float SweepTrailWidth;
        public float SweepSoftness;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public float Alpha;
        public float HdrMultiplier;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve AlphaCurve;
        public AnimationCurve ScaleCurve;
        public AnimationCurve RotationCurveX;
        public AnimationCurve RotationCurveY;
        public AnimationCurve RotationCurveZ;
        public AnimationCurve SpinAngleCurveY;
        public AnimationCurve AngularSpeedCurveY;
        public int ParentMotionIndex;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedTrailTrack {
        public string Name;
        public Transform Transform;
        public TrailRenderer TrailRenderer;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public TrailMotionKind MotionKind;
        public float TrailTime;
        public float MotionRadius;
        public float MotionSpeed;
        public float HeightOffset;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public float ArcSpanDegrees;
        public float ForwardDistance;
        public int DeterministicSampleCount;
        public float StartTime;
        public float Duration;
        public bool HasWindow;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public float Alpha;
        public float HdrMultiplier;
        public int ParentMotionIndex;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedRibbonTrailTrack {
        public string Name;
        public Transform HeadSamplerTransform;
        public Transform MeshTransform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public RibbonGeometryMode GeometryMode;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public Vector3 LocalOffset;
        public float HeadWidth;
        public float TailWidth;
        public AnimationCurve WidthCurve;
        public AnimationCurve AlphaCurve;
        public float TrailTime;
        public float MinVertexDistance;
        public int MaxSamples;
        public float StartTime;
        public float Duration;
        public bool HasWindow;
        public bool Looping;
        public float SpiralAmplitude;
        public float SpiralFrequency;
        public float SpiralSpeed;
        public float SpiralPhaseOffset;
        public float TurbulenceAmplitude;
        public float TurbulenceFrequency;
        public float TurbulenceSpeed;
        public float UvWorldTiling;
        public float ScrollSpeed;
        public float NoiseScale;
        public float ErosionAmount;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public float Alpha;
        public float HdrMultiplier;
        public int ParentMotionIndex;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedShieldTrack {
        public string Name;
        public Transform Transform;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public Vector3 LocalOffset;
        public float Radius;
        public float FresnelPower;
        public float PulseSpeed;
        public float ContactRimWidth;
        public float Alpha;
        public float HdrMultiplier;
        public float StartTime;
        public float Duration;
        public bool HideOnStopEmitting;
        public bool HasZWriteOverride;
        public bool ZWrite;
        public AnimationCurve ScaleCurve;
        public AnimationCurve AlphaCurve;
        public int ParentMotionIndex;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
    }

    [Serializable]
    public struct BakedBeamTrack {
        public string Name;
        public Transform Transform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public uint TrackSalt;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public BeamGeometryMode GeometryMode;
        public Vector3 StartPoint;
        public Vector3 EndPoint;
        public bool UseCubicBezier;
        public Vector3 BezierControlA;
        public Vector3 BezierControlB;
        public float WaveSineAmp;
        public float WaveSineFreq;
        public float WaveSineSpeed;
        public int Segments;
        public int RadialSegments;
        public float JitterRadius;
        public float Jaggedness;
        public float ArcHeight;
        public bool PinEnds;
        public AnimationCurve RadiusEnvelopeCurve;
        public float StartWidth;
        public float EndWidth;
        public AnimationCurve WidthCurve;
        public float FlickerHz;
        public float ScrollSpeed;
        public float NoiseScale;
        public float ErosionAmount;
        public float DarkCoreContrast;
        public int BranchCount;
        public int BranchSegments;
        public float BranchLengthRatio;
        public float BranchRadiusScale;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float Alpha;
        public float HdrMultiplier;
        public AnimationCurve AlphaCurve;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve TailProgressCurve;
        public float SweepSoftness;
        public int ParentMotionIndex;
        public bool HasAttachedStart;
        public int StartMotionIndex;
        public FxTrackSocket StartSocket;
        public bool HasAttachedEnd;
        public int EndMotionIndex;
        public FxTrackSocket EndSocket;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedMesh3DTrack {
        public string Name;
        public Transform Transform;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public Mesh3DShape Shape;
        public bool HasCustomMesh3D;
        public bool Billboard;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public Vector3 AngularVelocityEuler;
        public Vector3 BaseScale3D;
        public Vector3 PivotOffset;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float FresnelPower;
        public float ScrollSpeedU;
        public float ScrollSpeedV;
        public float NoiseScale;
        public float ErosionAmount;
        public float DepthFadeDistance;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public bool TwoSided;
        public float Alpha;
        public float HdrMultiplier;
        public bool HideOnStopEmitting;
        public AnimationCurve ScaleCurve;
        public AnimationCurve ScaleCurveX;
        public AnimationCurve ScaleCurveY;
        public AnimationCurve ScaleCurveZ;
        public AnimationCurve RotationCurveX;
        public AnimationCurve RotationCurveY;
        public AnimationCurve RotationCurveZ;
        public AnimationCurve SpinAngleCurveY;
        public AnimationCurve AngularSpeedCurveY;
        public AnimationCurve AlphaCurve;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve TailProgressCurve;
        public float SweepSoftness;
        public MeshRevealAxis RevealClipAxis;
        public int ParentMotionIndex;
        public bool HasParentMesh;
        public int ParentMeshIndex;
        public bool HasMeshChildren;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
        public float ChargeSpinBoost;
        public float ChargeScaleBoost;
        public float ChargeHdrBoost;
    }

    [Serializable]
    public struct BakedMeshArrayTrack {
        public string Name;
        public Transform ContainerTransform;
        public Material SharedMaterial;
        public bool HasCustomShader;
        public Transform[] ElementTransforms;
        public MeshRenderer[] ElementRenderers;
        public Material CapSharedMaterial;
        public bool CapHasCustomShader;
        public Transform[] CapElementTransforms;
        public MeshRenderer[] CapElementRenderers;
        public Transform RibbonTransform;
        public MeshFilter RibbonMeshFilter;
        public MeshRenderer RibbonRenderer;
        public bool ItemRibbonHasCustomShader;
        public ArrayItemImpactEvent[] ImpactEvents;
        public Transform[] ImpactShockwaveTransforms;
        public MeshRenderer[] ImpactShockwaveRenderers;
        public bool ImpactShockwaveHasCustomShader;
        public Material ImpactShockwaveSharedMaterial;
        public ParticleSystem ImpactSparkSystem;
        public ParticleSystemRenderer ImpactSparkRenderer;
        public bool ImpactSparkHasCustomShader;
        public Vector4 ImpactSparkCustomShaderParams;
        public Light[] ImpactLightPool;
        public Bounds LocalMeshBounds;
        public Bounds[] VariantLocalMeshBounds;
        public uint TrackSalt;
        public int ParentMotionIndex;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public TrackArraySpec Spec;
    }

    [Serializable]
    public struct BakedBoundMeshShellTrack {
        public string Name;
        public Transform Transform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public Mesh FallbackMesh;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public float ShellExtrude;
        public AnimationCurve ExtrudeCurve;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float FresnelPower;
        public float ScrollSpeedU;
        public float ScrollSpeedV;
        public float NoiseScale;
        public float ErosionAmount;
        public float DepthFadeDistance;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public bool TwoSided;
        public float Alpha;
        public float HdrMultiplier;
        public Vector3 PivotOffset;
        public AnimationCurve ScaleCurve;
        public AnimationCurve ScaleCurveX;
        public AnimationCurve ScaleCurveY;
        public AnimationCurve ScaleCurveZ;
        public AnimationCurve RotationCurveX;
        public AnimationCurve RotationCurveY;
        public AnimationCurve RotationCurveZ;
        public AnimationCurve AlphaCurve;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve TailProgressCurve;
        public float SweepSoftness;
        public MeshRevealAxis RevealClipAxis;
        public int ParentMotionIndex;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedGpuFieldTrack {
        public string Name;
        public Transform Transform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public int ParticleCount;
        public Bounds LocalBounds;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool HideOnStopEmitting;
        public bool AllowSubGround;
        public float Alpha;
        public float HdrMultiplier;
        public float Softness;
        public float DepthFadeDistance;
        public float DarkCoreContrast;
        public float AlphaCutoff;
        public bool TwoSided;
        public float ChargeHdrBoost;
        public AnimationCurve ScaleCurve;
        public AnimationCurve AlphaCurve;
        public int ParentMotionIndex;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedOuterShellTrack {
        public string Name;
        public Transform Transform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public FxOuterShellParentKind ParentKind;
        public int ParentIndex;
        public bool IsEcho;
        public int EchoIndex;
        public float ScaleMultiplier;
        public float AlphaMultiplier;
        public float FresnelPower;
        public float ExtrudeMeters;
        public int EchoCount;
        public float EchoIntervalSeconds;
        public float EchoEndScaleMultiplier;
        public float EchoStartAlpha;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public Texture2D CustomShapeTexture;
        public float ShapeAccentStrength;
        public Texture2D CustomShape2Texture;
        public float Shape2AccentStrength;
        public float HdrMultiplier;
        public bool TwoSided;
        public bool HasCustomShader;
        public Vector4 CustomShaderParams;
        public bool HasZWriteOverride;
        public bool ZWrite;
    }

    [Serializable]
    public struct BakedLightTrack {
        public string Name;
        public Light Light;
        public FxTrackSocket Socket;
        public Vector3 LocalOffset;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public float PeakIntensity;
        public float Range;
        public float StartTime;
        public float Duration;
        public bool HideOnStopEmitting;
        public float ChargeHdrBoost;
        public AnimationCurve IntensityCurve;
        public int ParentMotionIndex;
    }

    [Serializable]
    public struct BakedUniformBinding {
        public string TrackName;
        public string UniformName;
        public byte Kind;
        public bool HasCurve;
        public AnimationCurve Curve;
        public bool HasVectorCurves;
        public AnimationCurve CurveX;
        public AnimationCurve CurveY;
        public AnimationCurve CurveZ;
        public AnimationCurve CurveW;
        public bool HasGradient;
        public Gradient Gradient;
        public Vector4 Constant;
        public int IntConstant;
        public float StartTime;
        public float Duration;
        public float Multiplier;
    }

    public sealed partial class IsoFxBakedAnimator : MonoBehaviour {
        private const int SocketCount = 6;
        private const float DefaultMaxFadeTailSeconds = 2.0f;
        private const float DefaultTrackFadeOutSeconds = 0.25f;
        private static readonly string[] s_sfxCategoryNames = BuildSfxCategoryNames();
        private static readonly List<IsoFxBakedAnimator> s_activeAnimators = new List<IsoFxBakedAnimator>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnDomainReload() {
            s_activeAnimators.Clear();
        }

        [Header("Baked Metadata")]
        [SerializeField] private string _fxId;
        [SerializeField] private FxAnchorMode _anchorMode;
        [SerializeField] private float _duration = 1f;
        [SerializeField] private float _totalPlaybackDuration = 1f;
        [SerializeField] private bool _isLooping;
        [SerializeField] private float _scale = 1f;
        [SerializeField] private bool _playOnAwake = true;
        [SerializeField] private bool _autoTickInUpdate = true;
        [SerializeField] private bool _drivePaletteFromAnimator;
        [SerializeField] private bool _hasPalette;
        [SerializeField] private FxPalette _palette;

        [Header("Serialized Tracks")]
        [SerializeField] private List<BakedMotionTrack> _motions = new List<BakedMotionTrack>();
        [SerializeField] private List<BakedEmitterTrack> _emitters = new List<BakedEmitterTrack>();
        [SerializeField] private List<BakedDecalTrack> _decals = new List<BakedDecalTrack>();
        [SerializeField] private List<BakedSlashTrack> _slashes = new List<BakedSlashTrack>();
        [SerializeField] private List<BakedTrailTrack> _trails = new List<BakedTrailTrack>();
        [SerializeField] private List<BakedRibbonTrailTrack> _ribbonTrails = new List<BakedRibbonTrailTrack>();
        [SerializeField] private List<BakedShieldTrack> _shields = new List<BakedShieldTrack>();
        [SerializeField] private List<BakedBeamTrack> _beams = new List<BakedBeamTrack>();
        [SerializeField] private List<BakedMesh3DTrack> _meshes3D = new List<BakedMesh3DTrack>();
        [SerializeField] private int[] _mesh3DEvalOrder = Array.Empty<int>();
        [SerializeField] private List<BakedMeshArrayTrack> _meshArrays = new List<BakedMeshArrayTrack>();
        [SerializeField] private List<BakedBoundMeshShellTrack> _boundMeshShells = new List<BakedBoundMeshShellTrack>();
        [SerializeField] private List<BakedGpuFieldTrack> _gpuFields = new List<BakedGpuFieldTrack>();
        [SerializeField] private List<BakedOuterShellTrack> _outerShells = new List<BakedOuterShellTrack>();
        [SerializeField] private List<BakedLightTrack> _lights = new List<BakedLightTrack>();
        [SerializeField] private List<ActCueSpec> _actCues = new List<ActCueSpec>();
        [SerializeField] private List<FxEventCueSpec> _eventCues = new List<FxEventCueSpec>();
        [SerializeField] private List<FxAudioCueSpec> _audioCues = new List<FxAudioCueSpec>();
        [SerializeField] private List<ActorStatusTintSpec> _actorStatusTints = new List<ActorStatusTintSpec>();
        [SerializeField] private List<FxChannelCurveSpec> _channelCurves = new List<FxChannelCurveSpec>();
        [SerializeField] private FxChargeDecaySpec _chargeDecay = new FxChargeDecaySpec();
        [SerializeField] private List<FxBloomTrackSpec> _bloomTracks = new List<FxBloomTrackSpec>();
        [SerializeField] private List<BakedUniformBinding> _uniformBindings = new List<BakedUniformBinding>();
        [SerializeField] private float _chargeBloomIntensityBoost;
        [SerializeField] private float _chargeBloomThresholdDrop;

        private readonly bool[] _hasSocketWorldOverride = new bool[SocketCount];
        private readonly Vector3[] _socketWorldOverrides = new Vector3[SocketCount];
        private readonly Transform[] _boundSocketTransforms = new Transform[SocketCount];

        [NonSerialized] private Transform _cachedFloorAnchor;
        [NonSerialized] private bool _floorAnchorLookedUp;

        private MaterialPropertyBlock _mpb;
        private FxBeamBuffer[] _beamBuffers;
        private Mesh[] _runtimeBeamMeshes;
        private FxRibbonTrailBuffer[] _ribbonBuffers;
        private Mesh[] _runtimeRibbonMeshes;
        private float[] _ribbonClocks;
        private RibbonTrailSpec _ribbonSpecScratch;
        private FxArrayRibbonBatchBuffer[] _arrayRibbonBuffers;
        private Mesh[] _runtimeArrayRibbonMeshes;
        private bool[] _arrayRibbonWasActive;
        private EmitterSpawnState[] _emitterSpawnStates;
        private ParticleSystem.Particle[] _analyticBounceScratch;
        private Vector3[][] _arrayScatterPositions;
        private uint[] _arrayScatterSeeds;
        private int[] _nextArrayImpactIndices;
        private float _lastArrayImpactDispatchTime;
        private Vector3[] _motionVelocities;
        private bool[] _emitterInheritVelocityPrimed;
        private bool[] _emitterHasLastSocketPos;
        private Vector3[] _emitterLastSocketPos;
        private Vector3[] _emitterLastSocketVelocity;
        private bool[] _shieldEvalActive;
        private float[] _shieldEvalAlpha;
        private float[] _shieldEvalLocalTime;
        private bool[] _mesh3DEvalActive;
        private float[] _mesh3DEvalAlpha;
        private float[] _mesh3DEvalLocalTime;
        private bool[] _boundEvalActive;
        private float[] _boundEvalAlpha;
        private float[] _boundEvalLocalTime;
        private float[] _boundEvalExtrude;
        private int[] _uniformPropIds;
        private Vector4[] _uniformValues;
        private int[] _uniformIntValues;
        private bool[] _uniformActive;

        private MeshRenderer _boundMeshRenderer;
        private SkinnedMeshRenderer _boundSkinnedRenderer;
        private Mesh _runtimeSkinnedPoseMesh;
        private float _elapsed;
        private float _simTimeCursor;
        private float _variantScale = 1f;
        private uint[] _triggeredCueHitMasks;
        private uint _windupFeedbackActiveMask;
        private uint[] _hitFeedbackActiveMasks;
        private uint _statusTintActiveMask;
        private int _nextEventCueIndex;
        private int _nextAudioCueIndex;
        private uint _activeSeed = 1234u;
        private bool _hasEndpointOverride;
        private Vector3 _overrideWorldStart;
        private Vector3 _overrideWorldEnd;
        private bool _isPlaying;
        private bool _isStopping;
        private float _stopElapsed;
        private float _stopFadeDuration = DefaultTrackFadeOutSeconds;
        private float _maxFadeTailSeconds = DefaultMaxFadeTailSeconds;
        private float _stopFadeAlphaMultiplier = 1f;

        public event Action<IsoFxActCueEvent> OnHitFrame;
        public event Action<IsoFxActCueEvent> OnHitStop;
        public event Action<IsoFxActCueEvent> OnCameraImpulse;
        public event Action<IsoFxEventCue> OnEventCue;
        public event Action<IsoFxAudioCue> OnAudioCue;
        public event Action<IsoFxActorVisualFeedbackEvent> OnActorVisualFeedback;

        public float CurrentCharge { get; private set; }
        public Vector4 CurrentChannels { get; private set; }
        public float CurrentBloomBoost { get; private set; }
        public float CurrentBloomThresholdDrop { get; private set; }

        public string FxId => _fxId;
        public FxAnchorMode AnchorMode => _anchorMode;
        public float Duration => _duration;
        public float TotalPlaybackDuration => Mathf.Max(_duration, _totalPlaybackDuration);
        public bool IsLooping => _isLooping;
        public float Scale => _scale;
        public bool HasPalette => _hasPalette;
        public FxPalette Palette => _palette;
        public FxPalette? PaletteOrNull => _hasPalette ? _palette : (FxPalette?)null;
        public bool IsPlaying => _isPlaying && !_isStopping;
        public bool IsStopping => _isStopping;
        public bool IsActive => _isPlaying || _isStopping;
        public float Elapsed => _elapsed;
        public bool AutoTickInUpdate {
            get => _autoTickInUpdate;
            set => SetAutoTickInUpdate(value);
        }

        public IReadOnlyList<BakedMotionTrack> MotionTracks => _motions;
        public IReadOnlyList<BakedEmitterTrack> EmitterTracks => _emitters;
        public IReadOnlyList<BakedDecalTrack> DecalTracks => _decals;
        public IReadOnlyList<BakedSlashTrack> SlashTracks => _slashes;
        public IReadOnlyList<BakedTrailTrack> TrailTracks => _trails;
        public IReadOnlyList<BakedRibbonTrailTrack> RibbonTrailTracks => _ribbonTrails;
        public IReadOnlyList<BakedShieldTrack> ShieldTracks => _shields;
        public IReadOnlyList<BakedBeamTrack> BeamTracks => _beams;
        public IReadOnlyList<BakedMesh3DTrack> Mesh3DTracks => _meshes3D;
        public IReadOnlyList<BakedMeshArrayTrack> MeshArrayTracks => _meshArrays;
        public IReadOnlyList<BakedBoundMeshShellTrack> BoundMeshShellTracks => _boundMeshShells;
        public IReadOnlyList<BakedGpuFieldTrack> GpuFieldTracks => _gpuFields;
        public IReadOnlyList<BakedOuterShellTrack> OuterShellTracks => _outerShells;
        public IReadOnlyList<BakedLightTrack> LightTracks => _lights;
        public IReadOnlyList<ActCueSpec> ActCues => _actCues;
        public IReadOnlyList<FxEventCueSpec> EventCues => _eventCues;
        public IReadOnlyList<ActorStatusTintSpec> ActorStatusTints => _actorStatusTints;
        public IReadOnlyList<BakedUniformBinding> UniformBindings => _uniformBindings;

        public void ConfigureMetadata(
            string fxId,
            float duration,
            bool isLooping,
            float scale,
            FxPalette? palette,
            float totalPlaybackDuration = -1f,
            FxAnchorMode anchorMode = FxAnchorMode.OriginGround) {
            _fxId = fxId;
            _anchorMode = anchorMode;
            _duration = Mathf.Max(0.01f, duration);
            _totalPlaybackDuration = totalPlaybackDuration > 0f ? Mathf.Max(_duration, totalPlaybackDuration) : _duration;
            _isLooping = isLooping;
            _scale = Mathf.Max(0.01f, scale);
            _hasPalette = palette.HasValue;
            _palette = palette ?? FxContext.NeutralPalette;
            _drivePaletteFromAnimator = false;
            _cachedFloorAnchor = null;
            _floorAnchorLookedUp = false;
            _motions.Clear();
            _emitters.Clear();
            _decals.Clear();
            _slashes.Clear();
            _trails.Clear();
            _ribbonTrails.Clear();
            _shields.Clear();
            _beams.Clear();
            _meshes3D.Clear();
            _mesh3DEvalOrder = Array.Empty<int>();
            _meshArrays.Clear();
            _boundMeshShells.Clear();
            _gpuFields.Clear();
            _outerShells.Clear();
            _lights.Clear();
            _actCues.Clear();
            _eventCues.Clear();
            _audioCues.Clear();
            _actorStatusTints.Clear();
            _channelCurves.Clear();
            _chargeDecay = new FxChargeDecaySpec();
            _bloomTracks.Clear();
            _uniformBindings.Clear();
            _chargeBloomIntensityBoost = 0f;
            _chargeBloomThresholdDrop = 0f;
            _emitterSpawnStates = null;
            _nextArrayImpactIndices = null;
            _lastArrayImpactDispatchTime = 0f;
            _uniformPropIds = null;
            _uniformValues = null;
            _uniformIntValues = null;
            _uniformActive = null;
        }

        public void ConfigureChannelsAndBloom(
            IReadOnlyList<FxChannelCurveSpec> channelCurves,
            FxChargeDecaySpec chargeDecay,
            IReadOnlyList<FxBloomTrackSpec> bloomTracks,
            float chargeBloomIntensityBoost,
            float chargeBloomThresholdDrop) {
            _channelCurves.Clear();
            if (channelCurves != null) {
                for (int i = 0; i < channelCurves.Count; i++) {
                    FxChannelCurveSpec c = channelCurves[i];
                    if (c == null) continue;
                    _channelCurves.Add(new FxChannelCurveSpec {
                        Channel = c.Channel,
                        StartTime = c.StartTime,
                        Duration = c.Duration,
                        Additive = c.Additive,
                        Curve = c.Curve != null ? new AnimationCurve(c.Curve.keys) : null
                    });
                }
            }

            _chargeDecay = chargeDecay != null
                ? new FxChargeDecaySpec {
                    Enabled = chargeDecay.Enabled,
                    DecayStartTime = chargeDecay.DecayStartTime,
                    DecayDuration = chargeDecay.DecayDuration,
                    DecayCurve = chargeDecay.DecayCurve != null ? new AnimationCurve(chargeDecay.DecayCurve.keys) : null
                }
                : new FxChargeDecaySpec();

            _bloomTracks.Clear();
            if (bloomTracks != null) {
                for (int i = 0; i < bloomTracks.Count; i++) {
                    FxBloomTrackSpec bt = bloomTracks[i];
                    if (bt == null) continue;
                    _bloomTracks.Add(new FxBloomTrackSpec {
                        StartTime = bt.StartTime,
                        Duration = bt.Duration,
                        ThresholdDrop = bt.ThresholdDrop,
                        ThresholdDropCurve = bt.ThresholdDropCurve != null ? new AnimationCurve(bt.ThresholdDropCurve.keys) : null,
                        IntensityBoostCurve = bt.IntensityBoostCurve != null ? new AnimationCurve(bt.IntensityBoostCurve.keys) : null
                    });
                }
            }

            _chargeBloomIntensityBoost = chargeBloomIntensityBoost;
            _chargeBloomThresholdDrop = chargeBloomThresholdDrop;
        }

        public void ConfigureUniformBindings(IReadOnlyList<FxUniformBindingSpec> bindings) {
            _uniformBindings.Clear();
            _uniformPropIds = null;
            _uniformValues = null;
            _uniformIntValues = null;
            _uniformActive = null;

            if (bindings == null) {
                return;
            }

            for (int i = 0; i < bindings.Count; i++) {
                FxUniformBindingSpec b = bindings[i];
                if (b == null || string.IsNullOrWhiteSpace(b.UniformName)) {
                    continue;
                }

                _uniformBindings.Add(new BakedUniformBinding {
                    TrackName = b.TrackName ?? string.Empty,
                    UniformName = b.UniformName,
                    Kind = b.Kind,
                    HasCurve = b.Curve != null,
                    Curve = b.Curve != null ? new AnimationCurve(b.Curve.keys) : null,
                    HasVectorCurves = false,
                    CurveX = null,
                    CurveY = null,
                    CurveZ = null,
                    CurveW = null,
                    HasGradient = b.Gradient != null,
                    Gradient = CloneGradientOrNull(b.Gradient),
                    Constant = b.Constant,
                    IntConstant = b.IntConstant,
                    StartTime = b.StartTime,
                    Duration = b.Duration,
                    Multiplier = b.Multiplier
                });
            }
        }

        public void ConfigureUniformBindings(IReadOnlyList<BakedUniformBinding> bakedBindings) {
            _uniformBindings.Clear();
            _uniformPropIds = null;
            _uniformValues = null;
            _uniformIntValues = null;
            _uniformActive = null;

            if (bakedBindings == null) {
                return;
            }

            for (int i = 0; i < bakedBindings.Count; i++) {
                BakedUniformBinding b = bakedBindings[i];
                if (string.IsNullOrWhiteSpace(b.UniformName)) {
                    continue;
                }

                _uniformBindings.Add(CloneBakedUniformBinding(in b));
            }
        }

        public void AddBakedUniformBinding(BakedUniformBinding binding) {
            if (string.IsNullOrWhiteSpace(binding.UniformName)) {
                return;
            }

            _uniformBindings.Add(CloneBakedUniformBinding(in binding));
            _uniformPropIds = null;
            _uniformValues = null;
            _uniformIntValues = null;
            _uniformActive = null;
        }

        private static BakedUniformBinding CloneBakedUniformBinding(in BakedUniformBinding src) {
            AnimationCurve cx = src.CurveX != null ? new AnimationCurve(src.CurveX.keys) : null;
            AnimationCurve cy = src.CurveY != null ? new AnimationCurve(src.CurveY.keys) : null;
            AnimationCurve cz = src.CurveZ != null ? new AnimationCurve(src.CurveZ.keys) : null;
            AnimationCurve cw = src.CurveW != null ? new AnimationCurve(src.CurveW.keys) : null;
            bool hasVecCurves = src.HasVectorCurves && (cx != null || cy != null || cz != null || cw != null);
            Gradient grad = CloneGradientOrNull(src.Gradient);

            return new BakedUniformBinding {
                TrackName = src.TrackName ?? string.Empty,
                UniformName = src.UniformName,
                Kind = src.Kind,
                HasCurve = src.HasCurve && src.Curve != null,
                Curve = src.Curve != null ? new AnimationCurve(src.Curve.keys) : null,
                HasVectorCurves = hasVecCurves,
                CurveX = cx,
                CurveY = cy,
                CurveZ = cz,
                CurveW = cw,
                HasGradient = src.HasGradient && grad != null,
                Gradient = grad,
                Constant = src.Constant,
                IntConstant = src.IntConstant,
                StartTime = src.StartTime,
                Duration = src.Duration,
                Multiplier = src.Multiplier
            };
        }

        private static Gradient CloneGradientOrNull(Gradient src) {
            if (src == null) {
                return null;
            }

            var copy = new Gradient {
                mode = src.mode
            };
            copy.SetKeys(src.colorKeys, src.alphaKeys);
            return copy;
        }

        public void AddBakedBloomTrack(FxBloomTrackSpec track) {
            if (track == null) {
                return;
            }

            _bloomTracks.Add(new FxBloomTrackSpec {
                StartTime = track.StartTime,
                Duration = track.Duration,
                ThresholdDrop = track.ThresholdDrop,
                ThresholdDropCurve = track.ThresholdDropCurve != null
                    ? new AnimationCurve(track.ThresholdDropCurve.keys)
                    : null,
                IntensityBoostCurve = track.IntensityBoostCurve != null
                    ? new AnimationCurve(track.IntensityBoostCurve.keys)
                    : null
            });
        }

        public void AddMotionTrack(BakedMotionTrack track) => _motions.Add(track);
        public void AddEmitterTrack(BakedEmitterTrack track) => _emitters.Add(track);
        public void AddDecalTrack(BakedDecalTrack track) => _decals.Add(track);
        public void AddSlashTrack(BakedSlashTrack track) => _slashes.Add(track);
        public void AddTrailTrack(BakedTrailTrack track) => _trails.Add(track);
        public void AddRibbonTrailTrack(BakedRibbonTrailTrack track) => _ribbonTrails.Add(track);
        public void AddShieldTrack(BakedShieldTrack track) => _shields.Add(track);
        public void AddBeamTrack(BakedBeamTrack track) => _beams.Add(track);
        public void AddMesh3DTrack(BakedMesh3DTrack track) => _meshes3D.Add(track);

        public void SetMesh3DEvaluationOrder(int[] order) {
            _mesh3DEvalOrder = order != null && order.Length > 0 ? (int[])order.Clone() : Array.Empty<int>();
        }

        public void AddMeshArrayTrack(BakedMeshArrayTrack track) => _meshArrays.Add(track);
        public void AddBoundMeshShellTrack(BakedBoundMeshShellTrack track) => _boundMeshShells.Add(track);
        public void AddGpuFieldTrack(BakedGpuFieldTrack track) => _gpuFields.Add(track);
        public void AddOuterShellTrack(BakedOuterShellTrack track) => _outerShells.Add(track);
        public void AddLightTrack(BakedLightTrack track) => _lights.Add(track);

        public void AddActCue(ActCueSpec cue) {
            if (cue != null) {
                _actCues.Add(cue);
            }
        }

        public void AddEventCue(FxEventCueSpec cue) {
            if (cue != null) {
                _eventCues.Add(cue);
                if (_eventCues.Count > 1) {
                    _eventCues.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
                }
            }
        }

        public void AddAudioCue(FxAudioCueSpec cue) {
            if (cue != null) {
                _audioCues.Add(cue);
                if (_audioCues.Count > 1) {
                    _audioCues.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
                }
            }
        }

        public void AddActorStatusTint(ActorStatusTintSpec tint) {
            if (tint != null) {
                _actorStatusTints.Add(tint);
            }
        }

        public void SetVariantScale(float variantScale) {
            if (float.IsNaN(variantScale) || float.IsInfinity(variantScale) || variantScale <= 0f) {
                return;
            }

            _variantScale = Mathf.Clamp(variantScale, 0.5f, 2.5f);
        }

        public void SetSocketWorldPosition(FxTrackSocket socket, Vector3 worldPosition) {
            int idx = (int)socket;
            if (idx <= 0 || idx >= SocketCount) {
                return;
            }

            _hasSocketWorldOverride[idx] = true;
            _socketWorldOverrides[idx] = worldPosition;
        }

        public void BindSocketTransform(FxTrackSocket socket, Transform targetTransform) {
            int idx = (int)socket;
            if (idx <= 0 || idx >= SocketCount) {
                return;
            }

            _boundSocketTransforms[idx] = targetTransform;
        }

        public void ClearSocketOverrides() {
            for (int i = 0; i < SocketCount; i++) {
                _hasSocketWorldOverride[i] = false;
                _socketWorldOverrides[i] = Vector3.zero;
                _boundSocketTransforms[i] = null;
            }
        }

        public void BindTargetRenderer(Renderer targetRenderer) {
            if (targetRenderer == null) {
                throw new FxStudioBuildException("Target Renderer cannot be null on IsoFxBakedAnimator.");
            }

            if (targetRenderer is MeshRenderer mr) {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) {
                    throw new FxStudioBuildException(
                        $"Target MeshRenderer '{mr.name}' does not have a valid MeshFilter/sharedMesh.");
                }

                _boundMeshRenderer = mr;
                _boundSkinnedRenderer = null;
                ApplyBoundMeshToBakedShells(mf.sharedMesh);
                ApplyTargetRendererToBakedEmitters(mr, null);
                SyncBoundTargetTransform();
                return;
            }

            if (targetRenderer is SkinnedMeshRenderer smr) {
                _boundMeshRenderer = null;
                _boundSkinnedRenderer = smr;
                if (_runtimeSkinnedPoseMesh == null) {
                    _runtimeSkinnedPoseMesh = new Mesh { name = "FxStudio_BakedRuntimePoseMesh" };
                    _runtimeSkinnedPoseMesh.MarkDynamic();
                }

                smr.BakeMesh(_runtimeSkinnedPoseMesh, useScale: true);
                ApplyBoundMeshToBakedShells(_runtimeSkinnedPoseMesh);
                ApplyTargetRendererToBakedEmitters(null, smr);
                SyncBoundTargetTransform();
                return;
            }

            throw new FxStudioBuildException(
                $"BindTargetRenderer supports MeshRenderer or SkinnedMeshRenderer, got '{targetRenderer.GetType().Name}'.");
        }

        public void ClearTargetRendererBinding() {
            _boundMeshRenderer = null;
            _boundSkinnedRenderer = null;

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                BakedBoundMeshShellTrack shell = _boundMeshShells[i];
                if (shell.MeshFilter != null) {
                    shell.MeshFilter.sharedMesh = shell.FallbackMesh;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                BakedOuterShellTrack os = _outerShells[i];
                if (os.ParentKind == FxOuterShellParentKind.BoundMeshShell &&
                    os.MeshFilter != null &&
                    os.ParentIndex >= 0 &&
                    os.ParentIndex < _boundMeshShells.Count) {
                    os.MeshFilter.sharedMesh = _boundMeshShells[os.ParentIndex].FallbackMesh;
                }
            }

            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack e = _emitters[i];
                if (e.EmissionShape != EmissionShapeKind.TargetMesh || e.ParticleSystem == null) {
                    continue;
                }

                ParticleSystem.ShapeModule shape = e.ParticleSystem.shape;
                shape.meshRenderer = null;
                shape.skinnedMeshRenderer = null;
                shape.shapeType = ParticleSystemShapeType.Mesh;
                shape.mesh = e.TargetMeshFallback;
            }
        }

        public void SetEndpoints(Vector3 worldStart, Vector3 worldEnd) {
            _hasEndpointOverride = true;
            _overrideWorldStart = worldStart;
            _overrideWorldEnd = worldEnd;
        }

        public void ClearEndpointsOverride() {
            _hasEndpointOverride = false;
        }

        public void SyncFloorWorldY(float floorWorldY = FxStudioPaths.FloorPlaneAnchorBias) {
            Transform floorAnchor = ResolveFloorPlaneAnchor();
            if (floorAnchor != null) {
                Vector3 wp = floorAnchor.position;
                wp.y = floorWorldY;
                floorAnchor.position = wp;
            }

            float floorSurfaceY = floorWorldY - FxStudioPaths.FloorPlaneAnchorBias;
            for (int i = 0; i < _decals.Count; i++) {
                BakedDecalTrack decal = _decals[i];
                if (decal.Transform != null &&
                    decal.SnapToFloor &&
                    decal.ParentMotionIndex < 0 &&
                    Mathf.Abs(decal.LocalRotationEuler.x) < 1e-3f &&
                    Mathf.Abs(decal.LocalRotationEuler.z) < 1e-3f) {
                    Vector3 dw = decal.Transform.position;
                    dw.y = floorSurfaceY + decal.ElevationBias;
                    decal.Transform.position = dw;
                }
            }
        }

        public void SetPalette(FxPalette? palette) {
            if (palette.HasValue) {
                FxPalette p = palette.Value;
                SetPalette(in p);
                return;
            }

            _hasPalette = false;
            _palette = FxContext.NeutralPalette;
            _drivePaletteFromAnimator = false;
            ApplyEmitterColorsToSystems();
            EvaluateNonParticleTracks(_elapsed);
        }

        public void SetPalette(in FxPalette palette) {
            _hasPalette = true;
            _palette = palette;
            _drivePaletteFromAnimator = true;
            ApplyEmitterColorsToSystems();
            EvaluateNonParticleTracks(_elapsed);
        }

        private void ApplyEmitterColorsToSystems() {
            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack track = _emitters[i];
                ParticleSystem ps = track.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                ParticleSystem.MainModule main = ps.main;
                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                bool hasColorGradient = track.UseTemperatureRamp || col.enabled;

                if (track.MultiColorGradient != null) {
                    var randomGrad = new ParticleSystem.MinMaxGradient(track.MultiColorGradient) {
                        mode = ParticleSystemGradientMode.RandomColor
                    };
                    main.startColor = randomGrad;
                } else if (hasColorGradient) {
                    main.startColor = Color.white;
                } else if (track.HasExplicitColor) {
                    main.startColor = track.ExplicitColor;
                } else if (_hasPalette && _drivePaletteFromAnimator) {
                    main.startColor = _palette.GetRoleColor(track.ColorRole);
                }

                if (track.UseTemperatureRamp && _hasPalette && _drivePaletteFromAnimator) {
                    col.enabled = true;
                    col.color = BuildPaletteThreeStopGradient(in _palette);
                }
            }
        }

        private static Gradient BuildPaletteThreeStopGradient(in FxPalette palette) {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] {
                    new GradientColorKey(palette.CoreHot, 0.0f),
                    new GradientColorKey(palette.MidBody, 0.45f),
                    new GradientColorKey(palette.EdgeShadow, 1.0f)
                },
                new[] {
                    new GradientAlphaKey(0f, 0.0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.7f, 0.65f),
                    new GradientAlphaKey(0f, 1.0f)
                });
            return gradient;
        }

        public void Play() {
            _elapsed = 0f;
            _simTimeCursor = 0f;
            _isStopping = false;
            _stopElapsed = 0f;
            _stopFadeDuration = DefaultTrackFadeOutSeconds;
            _maxFadeTailSeconds = DefaultMaxFadeTailSeconds;
            _stopFadeAlphaMultiplier = 1f;
            EnsureCueHitMaskCapacity(_actCues.Count);
            ClearCueHitMasks();
            _windupFeedbackActiveMask = 0u;
            _statusTintActiveMask = 0u;
            _nextEventCueIndex = 0;
            _nextAudioCueIndex = 0;
            ResetArrayImpactCursors();
            _isPlaying = true;
            SetRegisteredPlaying(true);

            EnsureEmitterSpawnStatesReset(seedOverride: 0u);
            ResetRuntimeRibbonBuffers();
            EvaluateMotionsAtTime(0f);

            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack track = _emitters[i];
                if (track.IsSubEmitterChild) {
                    continue;
                }

                ParticleSystem ps = track.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                if (track.ParentMotionIndex < 0 && track.Socket != FxTrackSocket.DefaultRoot) {
                    Vector3 initPos = ResolveSocketLocalPosition(track.Socket) + track.LocalOffset * _scale;
                    ps.transform.localPosition = initPos;
                    _emitterLastSocketPos[i] = initPos;
                    _emitterHasLastSocketPos[i] = true;
                    _emitterLastSocketVelocity[i] = Vector3.zero;
                }

                bool withChildren = track.HasSubEmitters;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(true);
                ps.useAutoRandomSeed = false;
                ps.randomSeed = track.InitialSeed == 0u ? 1u : track.InitialSeed;

                if (_autoTickInUpdate) {
                    ps.Play(withChildren);
                    if (track.SpawnMode != EmitterSpawnMode.Default) {
                        EmitterSpawnParams p = BuildSpawnParams(in track);
                        FxEmitterSpawnHelper.EmitForStep(
                            ps,
                            ref _emitterSpawnStates[i],
                            in p,
                            0f,
                            0.0001f,
                            _scale,
                            ResolveInheritedSimVelocity(i, in track));
                    }
                } else {
                    if (track.SpawnMode != EmitterSpawnMode.Default) {
                        ps.Simulate(0f, withChildren: withChildren, restart: true, fixedTimeStep: false);
                        EmitterSpawnParams p = BuildSpawnParams(in track);
                        FxEmitterSpawnHelper.EmitForStep(
                            ps,
                            ref _emitterSpawnStates[i],
                            in p,
                            0f,
                            0.0001f,
                            _scale,
                            ResolveInheritedSimVelocity(i, in track));
                        ps.Simulate(0.0001f, withChildren: withChildren, restart: false, fixedTimeStep: false);
                    } else {
                        ps.Simulate(0.0001f, withChildren: withChildren, restart: true, fixedTimeStep: false);
                    }
                }
            }

            _simTimeCursor = 0.0001f;

            for (int i = 0; i < _trails.Count; i++) {
                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null) {
                    tr.Clear();
                    tr.enabled = true;
                }
            }

            if (_ribbonTrails.Count > 0) {
                StepRuntimeRibbonBuffers(0.0001f, 0f, allowEmit: true);
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs == null || _meshArrays[i].Spec == null) {
                    continue;
                }

                sparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                sparkPs.Clear(true);
                sparkPs.useAutoRandomSeed = false;
                ArrayItemImpactSpec impact = _meshArrays[i].Spec.ItemImpact;
                if (impact != null && impact.Enabled && impact.SpawnSparks && _meshArrays[i].ImpactEvents != null) {
                    if (_autoTickInUpdate) {
                        sparkPs.Play(false);
                        EmitBakedImpactSparksForStep(_meshArrays[i], impact, sparkPs, 0f, 0.0001f, inclusiveStart: true);
                    } else {
                        sparkPs.Simulate(0f, withChildren: false, restart: true, fixedTimeStep: false);
                        EmitBakedImpactSparksForStep(_meshArrays[i], impact, sparkPs, 0f, 0.0001f, inclusiveStart: true);
                        sparkPs.Simulate(0.0001f, withChildren: false, restart: false, fixedTimeStep: false);
                    }
                }
            }

            EvaluateNonParticleTracks(0f);
            DispatchActCuesForStep(0f);
            EvaluateActorVisualFeedback(0f);
            DispatchEventCuesUpTo(0f);
            DispatchAudioCuesUpTo(0f);
            DispatchArrayImpactCuesUpTo(0f);
        }

        public void StopEmitting(float maxFadeTailSeconds = DefaultMaxFadeTailSeconds) {
            if (!_isPlaying || _isStopping) {
                return;
            }

            float safeTail = Mathf.Max(
                0.05f,
                float.IsNaN(maxFadeTailSeconds) || float.IsInfinity(maxFadeTailSeconds)
                    ? DefaultMaxFadeTailSeconds
                    : maxFadeTailSeconds);
            _isStopping = true;
            _stopElapsed = 0f;
            _maxFadeTailSeconds = safeTail;
            _stopFadeDuration = Mathf.Min(DefaultTrackFadeOutSeconds, safeTail);
            _stopFadeAlphaMultiplier = 1f;

            for (int i = 0; i < _emitters.Count; i++) {
                ParticleSystem ps = _emitters[i].ParticleSystem;
                if (ps != null) {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs != null) {
                    sparkPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        public void Stop() {
            EndAllActiveActorFeedback();
            _isPlaying = false;
            _isStopping = false;
            _stopElapsed = 0f;
            _stopFadeDuration = DefaultTrackFadeOutSeconds;
            _maxFadeTailSeconds = DefaultMaxFadeTailSeconds;
            _stopFadeAlphaMultiplier = 1f;
            SetRegisteredPlaying(false);
            CurrentCharge = 0f;
            CurrentChannels = Vector4.zero;
            CurrentBloomBoost = 0f;
            CurrentBloomThresholdDrop = 0f;
            ClearCueHitMasks();
            _windupFeedbackActiveMask = 0u;
            _statusTintActiveMask = 0u;
            _nextEventCueIndex = 0;
            _nextAudioCueIndex = 0;
            ResetArrayImpactCursors();

            for (int i = 0; i < _emitters.Count; i++) {
                ParticleSystem ps = _emitters[i].ParticleSystem;
                if (ps != null) {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Clear(true);
                }
            }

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

            for (int i = 0; i < _trails.Count; i++) {
                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null) {
                    tr.Clear();
                    tr.enabled = false;
                }
            }

            ResetRuntimeRibbonBuffers();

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
                MeshRenderer[] rends = _meshArrays[i].ElementRenderers;
                if (rends != null) {
                    for (int k = 0; k < rends.Length; k++) {
                        if (rends[k] != null) {
                            rends[k].enabled = false;
                        }
                    }
                }

                MeshRenderer[] capRends = _meshArrays[i].CapElementRenderers;
                if (capRends != null) {
                    for (int k = 0; k < capRends.Length; k++) {
                        if (capRends[k] != null) {
                            capRends[k].enabled = false;
                        }
                    }
                }

                if (_meshArrays[i].RibbonRenderer != null) {
                    _meshArrays[i].RibbonRenderer.enabled = false;
                }

                MeshRenderer[] shockRends = _meshArrays[i].ImpactShockwaveRenderers;
                if (shockRends != null) {
                    for (int k = 0; k < shockRends.Length; k++) {
                        if (shockRends[k] != null) {
                            shockRends[k].enabled = false;
                        }
                    }
                }

                Light[] impactLights = _meshArrays[i].ImpactLightPool;
                if (impactLights != null) {
                    for (int k = 0; k < impactLights.Length; k++) {
                        if (impactLights[k] != null) {
                            impactLights[k].enabled = false;
                        }
                    }
                }

                if (_meshArrays[i].ImpactSparkSystem != null) {
                    _meshArrays[i].ImpactSparkSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    _meshArrays[i].ImpactSparkSystem.Clear(true);
                }
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                if (_boundMeshShells[i].Renderer != null) {
                    _boundMeshShells[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                if (_gpuFields[i].Renderer != null) {
                    _gpuFields[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                if (_outerShells[i].Renderer != null) {
                    _outerShells[i].Renderer.enabled = false;
                }
            }

            for (int i = 0; i < _lights.Count; i++) {
                if (_lights[i].Light != null) {
                    _lights[i].Light.enabled = false;
                }
            }
        }

        public void Tick(float deltaTime) {
            if ((!_isPlaying && !_isStopping) || deltaTime <= 0f) {
                return;
            }

            AdvancePlayback(deltaTime, simulateParticles: !_autoTickInUpdate);
        }

        public void RestoreBakedStaticMeshesAndCleanRuntimeState(
            IReadOnlyList<Mesh> bakedBeamMeshes,
            IReadOnlyList<Mesh> bakedRibbonMeshes,
            IReadOnlyList<Mesh> bakedArrayRibbonMeshes = null) {
            if (bakedBeamMeshes != null) {
                for (int i = 0; i < _beams.Count && i < bakedBeamMeshes.Count; i++) {
                    if (_beams[i].MeshFilter != null && bakedBeamMeshes[i] != null) {
                        _beams[i].MeshFilter.sharedMesh = bakedBeamMeshes[i];
                    }
                }
            }

            if (bakedRibbonMeshes != null) {
                for (int i = 0; i < _ribbonTrails.Count && i < bakedRibbonMeshes.Count; i++) {
                    if (_ribbonTrails[i].MeshFilter != null && bakedRibbonMeshes[i] != null) {
                        _ribbonTrails[i].MeshFilter.sharedMesh = bakedRibbonMeshes[i];
                    }
                }
            }

            if (bakedArrayRibbonMeshes != null) {
                for (int i = 0; i < _meshArrays.Count && i < bakedArrayRibbonMeshes.Count; i++) {
                    if (_meshArrays[i].RibbonMeshFilter != null && bakedArrayRibbonMeshes[i] != null) {
                        _meshArrays[i].RibbonMeshFilter.sharedMesh = bakedArrayRibbonMeshes[i];
                    }
                }
            }

            ReleaseRuntimeTransientResources();
        }

        private void Awake() {
            ResolveFloorPlaneAnchor();
        }

        private void Start() {
            if (Application.isPlaying && _playOnAwake) {
                Play();
            }
        }

        private void Update() {
            if (!Application.isPlaying || (!_isPlaying && !_isStopping) || !_autoTickInUpdate) {
                return;
            }

            AdvancePlayback(Time.deltaTime, simulateParticles: false);
        }

        private void OnDisable() {
            EndAllActiveActorFeedback();
            SetRegisteredPlaying(false);
        }

        private void OnDestroy() {
            EndAllActiveActorFeedback();
            SetRegisteredPlaying(false);
            ReleaseRuntimeTransientResources();
        }

        private void SetRegisteredPlaying(bool registered) {
            if (!Application.isPlaying) {
                return;
            }

            if (registered) {
                if (!s_activeAnimators.Contains(this)) {
                    s_activeAnimators.Add(this);
                }
            } else {
                s_activeAnimators.Remove(this);
            }
        }

        internal static bool HasAnyActiveBloomBoost() {
            for (int i = 0; i < s_activeAnimators.Count; i++) {
                IsoFxBakedAnimator anim = s_activeAnimators[i];
                if (anim != null && (anim.CurrentBloomBoost > 1e-4f || anim.CurrentBloomThresholdDrop > 1e-4f)) {
                    return true;
                }
            }

            return false;
        }

        internal static void GatherActiveBloomDeltas(ref float maxBoost, ref float maxThreshDrop) {
            for (int i = 0; i < s_activeAnimators.Count; i++) {
                IsoFxBakedAnimator anim = s_activeAnimators[i];
                if (anim == null) {
                    continue;
                }

                if (anim.CurrentBloomBoost > maxBoost) {
                    maxBoost = anim.CurrentBloomBoost;
                }

                if (anim.CurrentBloomThresholdDrop > maxThreshDrop) {
                    maxThreshDrop = anim.CurrentBloomThresholdDrop;
                }
            }
        }

        private void ReleaseRuntimeTransientResources() {
            if (_mpb != null) {
                _mpb.Clear();
                _mpb = null;
            }

            if (_runtimeBeamMeshes != null) {
                for (int i = 0; i < _runtimeBeamMeshes.Length; i++) {
                    Mesh m = _runtimeBeamMeshes[i];
                    if (m != null) {
                        if (Application.isPlaying) {
                            Destroy(m);
                        } else {
                            DestroyImmediate(m);
                        }
                    }
                }

                _runtimeBeamMeshes = null;
            }

            if (_runtimeRibbonMeshes != null) {
                for (int i = 0; i < _runtimeRibbonMeshes.Length; i++) {
                    Mesh m = _runtimeRibbonMeshes[i];
                    if (m != null) {
                        if (Application.isPlaying) {
                            Destroy(m);
                        } else {
                            DestroyImmediate(m);
                        }
                    }
                }

                _runtimeRibbonMeshes = null;
            }

            if (_runtimeArrayRibbonMeshes != null) {
                for (int i = 0; i < _runtimeArrayRibbonMeshes.Length; i++) {
                    Mesh m = _runtimeArrayRibbonMeshes[i];
                    if (m != null) {
                        if (Application.isPlaying) {
                            Destroy(m);
                        } else {
                            DestroyImmediate(m);
                        }
                    }
                }

                _runtimeArrayRibbonMeshes = null;
            }

            if (_ribbonBuffers != null) {
                if (Application.isPlaying && IsoFxRuntimeManager.HasInstance) {
                    for (int i = 0; i < _ribbonBuffers.Length; i++) {
                        IsoFxRuntimeManager.Instance.ReleaseRibbonTrailBuffer(_ribbonBuffers[i]);
                    }
                }

                _ribbonBuffers = null;
            }

            if (_arrayRibbonBuffers != null) {
                for (int i = 0; i < _arrayRibbonBuffers.Length; i++) {
                    _arrayRibbonBuffers[i]?.Clear();
                }

                _arrayRibbonBuffers = null;
            }

            _arrayRibbonWasActive = null;

            if (_runtimeSkinnedPoseMesh != null) {
                if (Application.isPlaying) {
                    Destroy(_runtimeSkinnedPoseMesh);
                } else {
                    DestroyImmediate(_runtimeSkinnedPoseMesh);
                }

                _runtimeSkinnedPoseMesh = null;
            }

            _beamBuffers = null;
            _ribbonClocks = null;
            _emitterSpawnStates = null;
            _emitterInheritVelocityPrimed = null;
            _emitterHasLastSocketPos = null;
            _emitterLastSocketPos = null;
            _emitterLastSocketVelocity = null;
            _nextArrayImpactIndices = null;
            _lastArrayImpactDispatchTime = 0f;
            _uniformPropIds = null;
            _uniformValues = null;
            _uniformIntValues = null;
            _uniformActive = null;
        }

        private Transform ResolveFloorPlaneAnchor() {
            if (!_floorAnchorLookedUp) {
                _cachedFloorAnchor = transform.Find("FloorPlaneAnchor");
                _floorAnchorLookedUp = true;
            }

            return _cachedFloorAnchor;
        }

        private void SetAutoTickInUpdate(bool enabled) {
            if (_autoTickInUpdate == enabled) {
                return;
            }

            _autoTickInUpdate = enabled;
            for (int i = 0; i < _emitters.Count; i++) {
                if (_emitters[i].IsSubEmitterChild) {
                    continue;
                }

                ParticleSystem ps = _emitters[i].ParticleSystem;
                if (ps == null) {
                    continue;
                }

                bool withChildren = _emitters[i].HasSubEmitters;
                if (!_autoTickInUpdate) {
                    if (_isPlaying) {
                        if (ps.isPlaying) {
                            ps.Pause(withChildren);
                        }
                    } else if (ps.isPlaying) {
                        ps.Stop(withChildren, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                } else if (_isPlaying && !_isStopping) {
                    ps.Play(withChildren);
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs == null) {
                    continue;
                }

                if (!_autoTickInUpdate) {
                    if (_isPlaying) {
                        if (sparkPs.isPlaying) {
                            sparkPs.Pause(false);
                        }
                    } else if (sparkPs.isPlaying) {
                        sparkPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                } else if (_isPlaying && !_isStopping) {
                    sparkPs.Play(false);
                }
            }
        }

        private void AdvancePlayback(float deltaTime, bool simulateParticles) {
            if (_boundSkinnedRenderer != null && _runtimeSkinnedPoseMesh != null) {
                _boundSkinnedRenderer.BakeMesh(_runtimeSkinnedPoseMesh, useScale: true);
            }

            if (_isStopping) {
                StepStoppingTail(deltaTime, simulateParticles);
                return;
            }

            float prevElapsed = _elapsed;
            float nextElapsed = prevElapsed + deltaTime;
            float baseDur = Mathf.Max(0.01f, _duration);
            float totalDur = Mathf.Max(baseDur, _totalPlaybackDuration);
            float evalTime = _isLooping ? Mathf.Repeat(nextElapsed, baseDur) : nextElapsed;
            bool hasMotions = _motions.Count > 0;

            if (simulateParticles) {
                float simTime = prevElapsed;
                float maxFixedWindow = FxTimeDriver.FixedStepSeconds * FxTimeDriver.MaxIncrementalSubstepsPerFrame;

                if (deltaTime > maxFixedWindow + 1e-6f) {
                    float stepDt = deltaTime / FxTimeDriver.MaxIncrementalSubstepsPerFrame;
                    for (int s = 0; s < FxTimeDriver.MaxIncrementalSubstepsPerFrame; s++) {
                        simTime += stepDt;
                        float simEvalTime = _isLooping ? Mathf.Repeat(simTime, baseDur) : simTime;
                        if (hasMotions) {
                            EvaluateMotionsAtTime(simEvalTime);
                        }

                        SimulateAllBakedEmitters(stepDt, restart: false, fixedTimeStep: false);
                    }
                } else {
                    float remaining = deltaTime;
                    int substeps = 0;

                    while (remaining > FxTimeDriver.FixedStepSeconds + 1e-6f && substeps < FxTimeDriver.MaxIncrementalSubstepsPerFrame) {
                        simTime += FxTimeDriver.FixedStepSeconds;
                        float simEvalTime = _isLooping ? Mathf.Repeat(simTime, baseDur) : simTime;
                        if (hasMotions) {
                            EvaluateMotionsAtTime(simEvalTime);
                        }

                        SimulateAllBakedEmitters(FxTimeDriver.FixedStepSeconds, restart: false, fixedTimeStep: true);
                        remaining -= FxTimeDriver.FixedStepSeconds;
                        substeps++;
                    }

                    if (remaining > 1e-6f) {
                        simTime += remaining;
                        float simEvalTime = _isLooping ? Mathf.Repeat(simTime, baseDur) : simTime;
                        if (hasMotions) {
                            EvaluateMotionsAtTime(simEvalTime);
                        }

                        SimulateAllBakedEmitters(remaining, restart: false, fixedTimeStep: false);
                    }
                }

                if (hasMotions) {
                    EvaluateMotionsAtTime(evalTime);
                }
            } else {
                if (hasMotions) {
                    EvaluateMotionsAtTime(evalTime);
                }

                EnsureEmitterSpawnStatesInitialized();
                float floorBounceY = GetBakedFloorSurfaceWorldY() + 0.02f;
                for (int i = 0; i < _emitters.Count; i++) {
                    BakedEmitterTrack track = _emitters[i];
                    if (track.IsSubEmitterChild || track.ParticleSystem == null) {
                        continue;
                    }

                    if (track.ParentMotionIndex < 0 && track.Socket != FxTrackSocket.DefaultRoot) {
                        Vector3 newLocalPos = ResolveSocketLocalPosition(track.Socket) + track.LocalOffset * _scale;
                        _emitterLastSocketVelocity[i] = (_emitterHasLastSocketPos[i] && deltaTime > 1e-5f)
                            ? (newLocalPos - _emitterLastSocketPos[i]) / deltaTime
                            : Vector3.zero;
                        _emitterLastSocketPos[i] = newLocalPos;
                        _emitterHasLastSocketPos[i] = true;
                        track.ParticleSystem.transform.localPosition = newLocalPos;
                    }

                    if (track.SpawnMode != EmitterSpawnMode.Default) {
                        EmitterSpawnParams p = BuildSpawnParams(in track);
                        FxEmitterSpawnHelper.EmitForStep(
                            track.ParticleSystem,
                            ref _emitterSpawnStates[i],
                            in p,
                            prevElapsed,
                            nextElapsed,
                            _scale,
                            ResolveInheritedSimVelocity(i, in track));
                    }

                    if (track.UseAnalyticFloorBounce) {
                        FxEmitterSpawnHelper.ApplyAnalyticFloorBounce(
                            track.ParticleSystem,
                            ref _analyticBounceScratch,
                            floorBounceY,
                            track.BounceFactor,
                            track.DampenFactor,
                            track.AngularDampenFactor > 0f ? track.AngularDampenFactor : 0.65f,
                            track.FloorRadiusScale);
                    }
                }

                for (int i = 0; i < _meshArrays.Count; i++) {
                    BakedMeshArrayTrack ma = _meshArrays[i];
                    if (ma.ImpactSparkSystem != null && ma.Spec != null &&
                        ma.Spec.ItemImpact != null && ma.Spec.ItemImpact.Enabled && ma.Spec.ItemImpact.SpawnSparks &&
                        ma.ImpactEvents != null) {
                        EmitBakedImpactSparksForStep(in ma, ma.Spec.ItemImpact, ma.ImpactSparkSystem, prevElapsed, nextElapsed, inclusiveStart: false);
                    }
                }
            }

            if (_ribbonTrails.Count > 0) {
                StepRuntimeRibbonBuffers(deltaTime, evalTime, allowEmit: true);
            }

            DispatchActCuesForStep(nextElapsed);
            EvaluateActorVisualFeedback(evalTime);
            DispatchEventCuesUpTo(nextElapsed);
            DispatchAudioCuesUpTo(nextElapsed);
            DispatchArrayImpactCuesUpTo(nextElapsed);

            if (_isLooping) {
                if (nextElapsed >= baseDur) {
                    _elapsed = Mathf.Repeat(nextElapsed, baseDur);
                    ClearTriggeredCueMasks();
                    _nextEventCueIndex = 0;
                    _nextAudioCueIndex = 0;
                    ResetArrayImpactCursors();
                    DispatchActCuesForStep(_elapsed);
                    DispatchEventCuesUpTo(_elapsed);
                    DispatchAudioCuesUpTo(_elapsed);
                    DispatchArrayImpactCuesUpTo(_elapsed);
                } else {
                    _elapsed = nextElapsed;
                }
            } else if (nextElapsed >= totalDur) {
                EndAllActiveActorFeedback();
                _elapsed = totalDur;
                _isPlaying = false;
                SetRegisteredPlaying(false);
            } else {
                _elapsed = nextElapsed;
            }

            EvaluateNonParticleTracks(_elapsed);
        }

        private void StepStoppingTail(float deltaTime, bool simulateParticles) {
            _stopElapsed += deltaTime;
            _elapsed += deltaTime;

            float floorBounceY = GetBakedFloorSurfaceWorldY() + 0.02f;
            if (simulateParticles) {
                float maxFixedWindow = FxTimeDriver.FixedStepSeconds * FxTimeDriver.MaxIncrementalSubstepsPerFrame;
                if (deltaTime > maxFixedWindow + 1e-6f) {
                    float stepDt = deltaTime / FxTimeDriver.MaxIncrementalSubstepsPerFrame;
                    for (int s = 0; s < FxTimeDriver.MaxIncrementalSubstepsPerFrame; s++) {
                        SimulateStoppingTailParticles(stepDt, fixedTimeStep: false, floorBounceY);
                    }
                } else {
                    float remaining = deltaTime;
                    int substeps = 0;
                    while (remaining > FxTimeDriver.FixedStepSeconds + 1e-6f && substeps < FxTimeDriver.MaxIncrementalSubstepsPerFrame) {
                        SimulateStoppingTailParticles(FxTimeDriver.FixedStepSeconds, fixedTimeStep: true, floorBounceY);
                        remaining -= FxTimeDriver.FixedStepSeconds;
                        substeps++;
                    }

                    if (remaining > 1e-6f) {
                        SimulateStoppingTailParticles(remaining, fixedTimeStep: false, floorBounceY);
                    }
                }
            } else {
                for (int i = 0; i < _emitters.Count; i++) {
                    BakedEmitterTrack track = _emitters[i];
                    if (track.IsSubEmitterChild || track.ParticleSystem == null || !track.UseAnalyticFloorBounce) {
                        continue;
                    }

                    FxEmitterSpawnHelper.ApplyAnalyticFloorBounce(
                        track.ParticleSystem,
                        ref _analyticBounceScratch,
                        floorBounceY,
                        track.BounceFactor,
                        track.DampenFactor,
                        track.AngularDampenFactor > 0f ? track.AngularDampenFactor : 0.65f,
                        track.FloorRadiusScale);
                }
            }

            if (_ribbonTrails.Count > 0) {
                StepRuntimeRibbonBuffers(deltaTime, _elapsed, allowEmit: false);
            }

            _stopFadeAlphaMultiplier = _stopFadeDuration > 1e-4f
                ? Mathf.Clamp01(1f - (_stopElapsed / _stopFadeDuration))
                : 0f;
            EvaluateNonParticleTracks(_elapsed);

            if (_stopElapsed >= _maxFadeTailSeconds) {
                Stop();
                return;
            }

            bool fadeRemaining = _stopElapsed < _stopFadeDuration;
            bool particlesAlive = HasAnyAliveParticles();
            bool trailsAlive = HasAnyAliveTrailPoints();
            if (!(fadeRemaining || particlesAlive || trailsAlive)) {
                Stop();
            }
        }

        private void SimulateStoppingTailParticles(float stepDt, bool fixedTimeStep, float floorBounceY) {
            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack track = _emitters[i];
                if (track.IsSubEmitterChild || track.ParticleSystem == null) {
                    continue;
                }

                ParticleSystem ps = track.ParticleSystem;
                ps.Simulate(stepDt, withChildren: track.HasSubEmitters, restart: false, fixedTimeStep: fixedTimeStep);
                if (track.UseAnalyticFloorBounce) {
                    FxEmitterSpawnHelper.ApplyAnalyticFloorBounce(
                        ps,
                        ref _analyticBounceScratch,
                        floorBounceY,
                        track.BounceFactor,
                        track.DampenFactor,
                        track.AngularDampenFactor > 0f ? track.AngularDampenFactor : 0.65f,
                        track.FloorRadiusScale);
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs != null) {
                    sparkPs.Simulate(stepDt, withChildren: false, restart: false, fixedTimeStep: fixedTimeStep);
                }
            }
        }

        private bool HasAnyAliveParticles() {
            for (int i = 0; i < _emitters.Count; i++) {
                ParticleSystem ps = _emitters[i].ParticleSystem;
                if (ps != null && ps.particleCount > 0) {
                    return true;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs != null && sparkPs.particleCount > 0) {
                    return true;
                }
            }

            return false;
        }

        private bool HasAnyAliveTrailPoints() {
            if (_ribbonBuffers != null) {
                for (int i = 0; i < _ribbonBuffers.Length; i++) {
                    if (_ribbonBuffers[i] != null && _ribbonBuffers[i].HasActivePoints) {
                        return true;
                    }
                }
            }

            for (int i = 0; i < _trails.Count; i++) {
                TrailRenderer tr = _trails[i].TrailRenderer;
                if (tr != null && tr.enabled && tr.positionCount > 0) {
                    return true;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                if (_meshArrays[i].RibbonRenderer != null && _meshArrays[i].RibbonRenderer.enabled) {
                    return true;
                }
            }

            return false;
        }

        private void SimulateAllBakedEmitters(float stepDt, bool restart, bool fixedTimeStep) {
            EnsureEmitterSpawnStatesInitialized();
            float prevSimTime = restart ? 0f : _simTimeCursor;
            float nextSimTime = prevSimTime + Mathf.Max(0f, stepDt);
            _simTimeCursor = nextSimTime;

            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack track = _emitters[i];
                if (track.IsSubEmitterChild) {
                    continue;
                }

                ParticleSystem ps = track.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                if (track.ParentMotionIndex < 0 && track.Socket != FxTrackSocket.DefaultRoot) {
                    Vector3 newLocalPos = ResolveSocketLocalPosition(track.Socket) + track.LocalOffset * _scale;
                    _emitterLastSocketVelocity[i] = (!restart && _emitterHasLastSocketPos[i] && stepDt > 1e-5f)
                        ? (newLocalPos - _emitterLastSocketPos[i]) / stepDt
                        : Vector3.zero;
                    _emitterLastSocketPos[i] = newLocalPos;
                    _emitterHasLastSocketPos[i] = true;
                    ps.transform.localPosition = newLocalPos;
                }

                bool withChildren = track.HasSubEmitters;
                if (track.SpawnMode != EmitterSpawnMode.Default) {
                    if (restart) {
                        ps.Simulate(0f, withChildren: withChildren, restart: true, fixedTimeStep: false);
                    }

                    EmitterSpawnParams p = BuildSpawnParams(in track);
                    FxEmitterSpawnHelper.EmitForStep(
                        ps,
                        ref _emitterSpawnStates[i],
                        in p,
                        prevSimTime,
                        nextSimTime,
                        _scale,
                        ResolveInheritedSimVelocity(i, in track));
                    ps.Simulate(stepDt, withChildren: withChildren, restart: false, fixedTimeStep: fixedTimeStep);
                } else {
                    bool effectiveRestart = restart;
                    if (restart &&
                        _emitterInheritVelocityPrimed != null &&
                        i < _emitterInheritVelocityPrimed.Length &&
                        _emitterInheritVelocityPrimed[i]) {
                        _emitterInheritVelocityPrimed[i] = false;
                        effectiveRestart = false;
                    }

                    ps.Simulate(stepDt, withChildren: withChildren, restart: effectiveRestart, fixedTimeStep: fixedTimeStep);
                }

                if (track.UseAnalyticFloorBounce) {
                    FxEmitterSpawnHelper.ApplyAnalyticFloorBounce(
                        ps,
                        ref _analyticBounceScratch,
                        GetBakedFloorSurfaceWorldY() + 0.02f,
                        track.BounceFactor,
                        track.DampenFactor,
                        track.AngularDampenFactor > 0f ? track.AngularDampenFactor : 0.65f,
                        track.FloorRadiusScale);
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                BakedMeshArrayTrack ma = _meshArrays[i];
                ParticleSystem sparkPs = ma.ImpactSparkSystem;
                if (sparkPs == null || ma.Spec == null) {
                    continue;
                }

                if (restart) {
                    sparkPs.Simulate(0f, withChildren: false, restart: true, fixedTimeStep: false);
                }

                ArrayItemImpactSpec impact = ma.Spec.ItemImpact;
                if (impact != null && impact.Enabled && impact.SpawnSparks && ma.ImpactEvents != null) {
                    EmitBakedImpactSparksForStep(in ma, impact, sparkPs, prevSimTime, nextSimTime, inclusiveStart: restart);
                }

                sparkPs.Simulate(stepDt, withChildren: false, restart: false, fixedTimeStep: fixedTimeStep);
            }
        }

        private void EmitBakedImpactSparksForStep(
            in BakedMeshArrayTrack ma,
            ArrayItemImpactSpec impact,
            ParticleSystem sparkPs,
            float prevSimTime,
            float nextSimTime,
            bool inclusiveStart) {
            Color baseCol = impact.HasSparkExplicitColor
                ? impact.SparkExplicitColor
                : (_hasPalette ? _palette.GetRoleColor(impact.SparkColorRole) : Color.white);
            byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * 255f), 0, 255);
            byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * 255f), 0, 255);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * 255f), 0, 255);
            var startColor = new Color32(r, g, b, 255);

            Transform floorAnchor = ResolveFloorPlaneAnchor();
            float floorLocalY = floorAnchor != null ? floorAnchor.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias : 0f;
            float baseDur = Mathf.Max(0.01f, _duration);
            float span = nextSimTime - prevSimTime;
            float prevMod = _isLooping ? Mathf.Repeat(Mathf.Max(0f, prevSimTime), baseDur) : prevSimTime;

            for (int e = 0; e < ma.ImpactEvents.Length; e++) {
                ArrayItemImpactEvent evt = ma.ImpactEvents[e];
                bool hitInStep;
                if (!_isLooping) {
                    hitInStep = (inclusiveStart ? evt.TimeSeconds >= prevSimTime : evt.TimeSeconds > prevSimTime) &&
                                evt.TimeSeconds <= nextSimTime;
                } else if (span >= baseDur) {
                    hitInStep = evt.TimeSeconds >= 0f && evt.TimeSeconds <= baseDur;
                } else if (prevMod + span <= baseDur) {
                    hitInStep = (inclusiveStart ? evt.TimeSeconds >= prevMod : evt.TimeSeconds > prevMod) &&
                                evt.TimeSeconds <= prevMod + span;
                } else {
                    float wrappedEnd = prevMod + span - baseDur;
                    hitInStep = (evt.TimeSeconds <= baseDur && (inclusiveStart ? evt.TimeSeconds >= prevMod : evt.TimeSeconds > prevMod)) ||
                                (evt.TimeSeconds >= 0f && evt.TimeSeconds <= wrappedEnd);
                }

                if (!hitInStep) {
                    continue;
                }

                Vector3 emitPos = evt.LocalPos;
                emitPos.y = Mathf.Max(emitPos.y, floorLocalY + 0.04f * _scale);
                uint rng = FxRng.ForkSeed(_activeSeed, ma.TrackSalt ^ (uint)((evt.ItemIndex + 1) * 104729u) ^ 0x9E3779B9u);

                for (int s = 0; s < impact.SparksPerImpact; s++) {
                    float angle = FxRng.NextFloat(ref rng) * (Mathf.PI * 2f);
                    float upBias = FxRng.Range(ref rng, 0.35f, 1.0f);
                    float horiz = Mathf.Sqrt(Mathf.Max(0.01f, 1f - upBias * upBias));
                    Vector3 dir = new Vector3(Mathf.Cos(angle) * horiz, upBias, Mathf.Sin(angle) * horiz).normalized;
                    float speed = FxRng.Range(ref rng, impact.SparkSpeedMin, impact.SparkSpeedMax) * _scale;
                    float life = FxRng.Range(ref rng, impact.SparkLifetimeMin, impact.SparkLifetimeMax);
                    float size = FxRng.Range(ref rng, impact.SparkSizeMin, impact.SparkSizeMax) * _scale;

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
        }

        private void EnsureEmitterSpawnStatesInitialized() {
            if (_emitterSpawnStates != null && _emitterSpawnStates.Length == _emitters.Count &&
                _emitterInheritVelocityPrimed != null && _emitterInheritVelocityPrimed.Length == _emitters.Count &&
                _emitterHasLastSocketPos != null && _emitterHasLastSocketPos.Length == _emitters.Count &&
                _emitterLastSocketPos != null && _emitterLastSocketPos.Length == _emitters.Count &&
                _emitterLastSocketVelocity != null && _emitterLastSocketVelocity.Length == _emitters.Count) {
                return;
            }

            EnsureEmitterSpawnStatesReset(0u);
        }

        private void EnsureEmitterSpawnStatesReset(uint seedOverride) {
            if (_emitterSpawnStates == null || _emitterSpawnStates.Length != _emitters.Count) {
                _emitterSpawnStates = new EmitterSpawnState[_emitters.Count];
            }

            if (_emitterInheritVelocityPrimed == null || _emitterInheritVelocityPrimed.Length != _emitters.Count) {
                _emitterInheritVelocityPrimed = _emitters.Count > 0 ? new bool[_emitters.Count] : Array.Empty<bool>();
            } else {
                Array.Clear(_emitterInheritVelocityPrimed, 0, _emitterInheritVelocityPrimed.Length);
            }

            if (_emitterHasLastSocketPos == null || _emitterHasLastSocketPos.Length != _emitters.Count) {
                _emitterHasLastSocketPos = _emitters.Count > 0 ? new bool[_emitters.Count] : Array.Empty<bool>();
            } else {
                Array.Clear(_emitterHasLastSocketPos, 0, _emitterHasLastSocketPos.Length);
            }

            if (_emitterLastSocketPos == null || _emitterLastSocketPos.Length != _emitters.Count) {
                _emitterLastSocketPos = _emitters.Count > 0 ? new Vector3[_emitters.Count] : Array.Empty<Vector3>();
            } else {
                Array.Clear(_emitterLastSocketPos, 0, _emitterLastSocketPos.Length);
            }

            if (_emitterLastSocketVelocity == null || _emitterLastSocketVelocity.Length != _emitters.Count) {
                _emitterLastSocketVelocity = _emitters.Count > 0 ? new Vector3[_emitters.Count] : Array.Empty<Vector3>();
            } else {
                Array.Clear(_emitterLastSocketVelocity, 0, _emitterLastSocketVelocity.Length);
            }

            for (int i = 0; i < _emitters.Count; i++) {
                uint seed = seedOverride != 0u
                    ? FxRng.ForkSeed(seedOverride, (uint)(i + 1) * 7919u)
                    : (_emitters[i].InitialSeed == 0u ? 1u : _emitters[i].InitialSeed);
                _emitterSpawnStates[i].Reset(seed);
            }
        }

        private void EnsureMotionVelocitiesInitialized() {
            if (_motionVelocities == null || _motionVelocities.Length != _motions.Count) {
                _motionVelocities = _motions.Count > 0 ? new Vector3[_motions.Count] : Array.Empty<Vector3>();
            }
        }

        private Vector3 ResolveInheritedSimVelocity(int emitterIndex, in BakedEmitterTrack track) {
            if (Mathf.Abs(track.InheritMotionVelocityFactor) <= 1e-5f) {
                return Vector3.zero;
            }

            if (track.ParentMotionIndex >= 0 &&
                _motionVelocities != null &&
                track.ParentMotionIndex < _motionVelocities.Length) {
                return _motionVelocities[track.ParentMotionIndex] * track.InheritMotionVelocityFactor;
            }

            if (track.ParentMotionIndex < 0 &&
                track.Socket != FxTrackSocket.DefaultRoot &&
                _emitterLastSocketVelocity != null &&
                emitterIndex >= 0 &&
                emitterIndex < _emitterLastSocketVelocity.Length) {
                return _emitterLastSocketVelocity[emitterIndex] * track.InheritMotionVelocityFactor;
            }

            return Vector3.zero;
        }

        private static EmitterSpawnParams BuildSpawnParams(in BakedEmitterTrack track) {
            return new EmitterSpawnParams(
                track.SpawnMode,
                track.EmissionShape,
                track.AlignMode,
                track.BurstCount,
                track.BurstTime,
                track.RateOverTime,
                track.StartDelay,
                track.Duration,
                track.Looping,
                track.LifetimeRange,
                track.SpeedRange,
                track.SizeRange,
                track.StartRotationDegRange,
                track.AngularVelocityDegRange,
                track.EmissionRadius,
                track.ShapeRadiusThickness,
                track.SweepStartAngleDeg,
                track.SweepAngleDeg,
                track.SweepSpeedDegPerSec,
                track.RadialBias,
                track.TangentSwirl,
                track.SpiralStep,
                track.ConvergeMinRadius,
                track.ConvergeMaxRadius,
                track.ConvergeSpherical,
                track.MultiColorGradient,
                track.Bursts);
        }

        private void EnsureCueHitMaskCapacity(int cueCount) {
            if (cueCount <= 0) {
                return;
            }

            if (_triggeredCueHitMasks == null || _triggeredCueHitMasks.Length < cueCount) {
                int newLen = _triggeredCueHitMasks != null ? Math.Max(cueCount, _triggeredCueHitMasks.Length * 2) : Math.Max(cueCount, 4);
                _triggeredCueHitMasks = new uint[newLen];
                _hitFeedbackActiveMasks = new uint[newLen];
            }
        }

        private void EnsureArrayImpactCursors() {
            int arrayCount = _meshArrays.Count;
            if (arrayCount == 0) {
                _nextArrayImpactIndices = null;
                return;
            }

            if (_nextArrayImpactIndices == null || _nextArrayImpactIndices.Length != arrayCount) {
                _nextArrayImpactIndices = new int[arrayCount];
            }
        }

        private void ResetArrayImpactCursors() {
            _lastArrayImpactDispatchTime = 0f;
            int arrayCount = _meshArrays.Count;
            if (arrayCount == 0) {
                _nextArrayImpactIndices = null;
                return;
            }

            if (_nextArrayImpactIndices == null || _nextArrayImpactIndices.Length != arrayCount) {
                _nextArrayImpactIndices = new int[arrayCount];
            } else {
                Array.Clear(_nextArrayImpactIndices, 0, arrayCount);
            }
        }

        private void ClearTriggeredCueMasks() {
            if (_triggeredCueHitMasks != null) {
                Array.Clear(_triggeredCueHitMasks, 0, _triggeredCueHitMasks.Length);
            }
        }

        private void ClearCueHitMasks() {
            ClearTriggeredCueMasks();
            if (_hitFeedbackActiveMasks != null) {
                Array.Clear(_hitFeedbackActiveMasks, 0, _hitFeedbackActiveMasks.Length);
            }
        }

        private bool HasAnyActiveHitFeedback() {
            if (_hitFeedbackActiveMasks == null) {
                return false;
            }

            for (int i = 0; i < _hitFeedbackActiveMasks.Length; i++) {
                if (_hitFeedbackActiveMasks[i] != 0u) {
                    return true;
                }
            }

            return false;
        }

        private void DispatchActCuesForStep(float nextElapsed) {
            int cueCount = _actCues.Count;
            EnsureCueHitMaskCapacity(cueCount);
            Vector3 impactWorldPos = ResolveImpactWorldPosition();
            for (int c = 0; c < cueCount; c++) {
                ActCueSpec cue = _actCues[c];
                if (cue == null) {
                    continue;
                }

                int hitCount = cue.TotalHitCount < 32 ? cue.TotalHitCount : 32;
                uint mask = _triggeredCueHitMasks[c];
                for (int h = 0; h < hitCount; h++) {
                    uint bit = 1u << h;
                    if ((mask & bit) != 0u) {
                        continue;
                    }

                    ActHitEventSpec hit = cue.GetHitEvent(h);
                    if (nextElapsed >= hit.Timestamp) {
                        mask |= bit;
                        var cueEvent = new IsoFxActCueEvent(
                            _fxId,
                            instance: null,
                            cue,
                            transform.position,
                            transform.rotation,
                            impactWorldPos,
                            h,
                            hit.Label);

                        OnHitFrame?.Invoke(cueEvent);
                        IsoFx.RaiseHitFrame(in cueEvent);

                        if (hit.HitStopDuration > 0f) {
                            OnHitStop?.Invoke(cueEvent);
                            IsoFx.RaiseHitStop(in cueEvent);
                        }

                        if (hit.CameraShakeAmp > 0f || hit.KnockbackDistance > 0f) {
                            OnCameraImpulse?.Invoke(cueEvent);
                            IsoFx.RaiseCameraImpulse(in cueEvent);
                        }
                    }
                }

                _triggeredCueHitMasks[c] = mask;
            }
        }

        private void DispatchEventCuesUpTo(float timeSeconds) {
            if (_eventCues.Count == 0) {
                return;
            }

            while (_nextEventCueIndex < _eventCues.Count && timeSeconds >= _eventCues[_nextEventCueIndex].Timestamp) {
                FxEventCueSpec spec = _eventCues[_nextEventCueIndex++];
                var evt = new IsoFxEventCue(
                    _fxId,
                    instance: null,
                    spec.Timestamp,
                    spec.Tag,
                    transform.position,
                    transform.rotation);
                OnEventCue?.Invoke(evt);
                IsoFx.RaiseEventCue(in evt);
            }
        }

        private void DispatchAudioCuesUpTo(float timeSeconds) {
            if (_audioCues.Count == 0) {
                return;
            }

            while (_nextAudioCueIndex < _audioCues.Count && timeSeconds >= _audioCues[_nextAudioCueIndex].TimeSeconds) {
                FxAudioCueSpec spec = _audioCues[_nextAudioCueIndex++];
                var evt = new IsoFxAudioCue(
                    _fxId,
                    instance: null,
                    spec.TimeSeconds,
                    spec.SfxCategory,
                    spec.Pitch,
                    spec.Volume,
                    transform.position,
                    transform.rotation);
                OnAudioCue?.Invoke(evt);
                IsoFx.RaiseAudioCue(in evt);
            }
        }

        public void DispatchArrayImpactCuesUpTo(float timeSeconds) {
            if (_meshArrays.Count == 0) {
                return;
            }

            EnsureArrayImpactCursors();
            if (timeSeconds < _lastArrayImpactDispatchTime) {
                Array.Clear(_nextArrayImpactIndices, 0, _nextArrayImpactIndices.Length);
            }

            _lastArrayImpactDispatchTime = timeSeconds;

            for (int a = 0; a < _meshArrays.Count; a++) {
                BakedMeshArrayTrack ma = _meshArrays[a];
                ArrayItemImpactSpec impact = ma.Spec != null ? ma.Spec.ItemImpact : null;
                if (impact == null || !impact.Enabled || ma.ImpactEvents == null || ma.ImpactEvents.Length == 0) {
                    continue;
                }

                int cursor = _nextArrayImpactIndices[a];
                while (cursor < ma.ImpactEvents.Length && timeSeconds >= ma.ImpactEvents[cursor].TimeSeconds) {
                    ArrayItemImpactEvent evt = ma.ImpactEvents[cursor++];
                    Vector3 worldImpactPos = transform.TransformPoint(evt.LocalPos);

                    if (impact.CameraShakeAmplitude > 1e-4f) {
                        var impulseEvt = new IsoFxActCueEvent(
                            _fxId,
                            instance: null,
                            transform.position,
                            transform.rotation,
                            worldImpactPos,
                            evt.TimeSeconds,
                            impact.CameraShakeAmplitude,
                            impact.BloomIntensityBoost,
                            impact.BloomDuration);
                        OnCameraImpulse?.Invoke(impulseEvt);
                        IsoFx.RaiseCameraImpulse(in impulseEvt);
                    }

                    if (impact.EmitAudioCue) {
                        var audioEvt = new IsoFxAudioCue(
                            _fxId,
                            instance: null,
                            evt.TimeSeconds,
                            ResolveSfxCategoryName(impact.AudioCategory),
                            1.0f + (evt.ItemIndex % 5) * 0.04f,
                            impact.AudioVolume,
                            worldImpactPos,
                            transform.rotation);
                        OnAudioCue?.Invoke(audioEvt);
                        IsoFx.RaiseAudioCue(in audioEvt);
                    }

                    if (!string.IsNullOrEmpty(impact.EventTag)) {
                        var tagEvt = new IsoFxEventCue(
                            _fxId,
                            instance: null,
                            evt.TimeSeconds,
                            impact.EventTag,
                            worldImpactPos,
                            transform.rotation);
                        OnEventCue?.Invoke(tagEvt);
                        IsoFx.RaiseEventCue(in tagEvt);
                    }
                }

                _nextArrayImpactIndices[a] = cursor;
            }
        }

        private void EvaluateActorVisualFeedback(float evalTime) {
            Color windupColor = _hasPalette ? _palette.MidBody : Color.white;
            Color hitColor = _hasPalette ? _palette.CoreHot : Color.white;
            int totalCues = _actCues.Count;
            EnsureCueHitMaskCapacity(totalCues);
            int windupCueCount = totalCues < 32 ? totalCues : 32;
            for (int c = 0; c < totalCues; c++) {
                ActCueSpec cue = _actCues[c];
                if (cue == null || cue.Preset == ActPreset.AuraLoop) {
                    continue;
                }

                if (c < windupCueCount) {
                    uint bit = 1u << c;
                    float hitTime = Mathf.Max(0f, cue.HitTimestamp);
                    float windupStart = Mathf.Max(0f, hitTime - Mathf.Max(0f, cue.WindupDuration));
                    bool inWindup = cue.WindupDuration > 0.005f && evalTime >= windupStart && evalTime < hitTime;

                    if (inWindup && (_windupFeedbackActiveMask & bit) == 0u) {
                        _windupFeedbackActiveMask |= bit;
                        var windupEvt = new IsoFxActorVisualFeedbackEvent(
                            _fxId,
                            instance: null,
                            FxActorFeedbackRole.Caster,
                            FxActorFeedbackPhase.WindupRim,
                            windupColor,
                            rimStrength: 1.6f,
                            hitFlashAmount: 0f,
                            durationSeconds: Mathf.Max(0.01f, hitTime - evalTime));
                        OnActorVisualFeedback?.Invoke(windupEvt);
                        IsoFx.RaiseActorVisualFeedback(in windupEvt);
                    } else if (!inWindup && (_windupFeedbackActiveMask & bit) != 0u) {
                        _windupFeedbackActiveMask &= ~bit;
                        var windupEndEvt = new IsoFxActorVisualFeedbackEvent(
                            _fxId,
                            instance: null,
                            FxActorFeedbackRole.Caster,
                            FxActorFeedbackPhase.Ended,
                            windupColor,
                            0f,
                            0f,
                            0f);
                        OnActorVisualFeedback?.Invoke(windupEndEvt);
                        IsoFx.RaiseActorVisualFeedback(in windupEndEvt);
                    }
                }

                int hitCount = cue.TotalHitCount < 32 ? cue.TotalHitCount : 32;
                uint prevHitMask = _hitFeedbackActiveMasks[c];
                uint nextHitMask = prevHitMask;
                bool triggerHitFlash = false;
                float maxRemaining = 0f;

                for (int h = 0; h < hitCount; h++) {
                    uint hBit = 1u << h;
                    ActHitEventSpec hitData = cue.GetHitEvent(h);
                    float ht = Mathf.Max(0f, hitData.Timestamp);
                    float hitEnd = ht + (hitData.HitStopDuration > 0.001f ? hitData.HitStopDuration : 0.045f);
                    bool inHit = evalTime >= ht && evalTime <= hitEnd;
                    if (inHit) {
                        if ((prevHitMask & hBit) == 0u) {
                            triggerHitFlash = true;
                        }

                        nextHitMask |= hBit;
                        float rem = Mathf.Max(0.01f, hitEnd - evalTime);
                        if (rem > maxRemaining) {
                            maxRemaining = rem;
                        }
                    } else {
                        nextHitMask &= ~hBit;
                    }
                }

                _hitFeedbackActiveMasks[c] = nextHitMask;
                if (triggerHitFlash) {
                    var hitEvt = new IsoFxActorVisualFeedbackEvent(
                        _fxId,
                        instance: null,
                        FxActorFeedbackRole.Target,
                        FxActorFeedbackPhase.HitFlash,
                        hitColor,
                        rimStrength: 1.85f,
                        hitFlashAmount: 0.78f,
                        durationSeconds: maxRemaining);
                    OnActorVisualFeedback?.Invoke(hitEvt);
                    IsoFx.RaiseActorVisualFeedback(in hitEvt);
                } else if (nextHitMask == 0u && prevHitMask != 0u) {
                    var hitEndEvt = new IsoFxActorVisualFeedbackEvent(
                        _fxId,
                        instance: null,
                        FxActorFeedbackRole.Target,
                        FxActorFeedbackPhase.Ended,
                        hitColor,
                        0f,
                        0f,
                        0f);
                    OnActorVisualFeedback?.Invoke(hitEndEvt);
                    IsoFx.RaiseActorVisualFeedback(in hitEndEvt);
                }
            }

            int tintCount = _actorStatusTints.Count < 32 ? _actorStatusTints.Count : 32;
            for (int t = 0; t < tintCount; t++) {
                ActorStatusTintSpec tint = _actorStatusTints[t];
                if (tint == null) {
                    continue;
                }

                uint bit = 1u << t;
                float endTime = tint.StartTime + Mathf.Max(0.01f, tint.Duration);
                bool active = evalTime >= tint.StartTime && evalTime < endTime;

                if (active && (_statusTintActiveMask & bit) == 0u) {
                    _statusTintActiveMask |= bit;
                    var statusEvt = new IsoFxActorVisualFeedbackEvent(
                        _fxId,
                        instance: null,
                        tint.Role,
                        FxActorFeedbackPhase.StatusOverlay,
                        tint.TintColor,
                        rimStrength: 1.45f * tint.Intensity,
                        hitFlashAmount: Mathf.Clamp01(0.75f * tint.Intensity),
                        durationSeconds: Mathf.Max(0.01f, endTime - evalTime),
                        tint.Mode,
                        tint.TargetSocket);
                    OnActorVisualFeedback?.Invoke(statusEvt);
                    IsoFx.RaiseActorVisualFeedback(in statusEvt);
                } else if (!active && (_statusTintActiveMask & bit) != 0u) {
                    _statusTintActiveMask &= ~bit;
                    var statusEndEvt = new IsoFxActorVisualFeedbackEvent(
                        _fxId,
                        instance: null,
                        tint.Role,
                        FxActorFeedbackPhase.Ended,
                        tint.TintColor,
                        0f,
                        0f,
                        0f,
                        tint.Mode,
                        tint.TargetSocket);
                    OnActorVisualFeedback?.Invoke(statusEndEvt);
                    IsoFx.RaiseActorVisualFeedback(in statusEndEvt);
                }
            }
        }

        private void EndAllActiveActorFeedback() {
            bool anyHitFeedback = HasAnyActiveHitFeedback();
            if (_windupFeedbackActiveMask == 0u && !anyHitFeedback && _statusTintActiveMask == 0u) {
                return;
            }

            Color windupColor = _hasPalette ? _palette.MidBody : Color.white;
            Color hitColor = _hasPalette ? _palette.CoreHot : Color.white;

            if (_windupFeedbackActiveMask != 0u) {
                _windupFeedbackActiveMask = 0u;
                var endCaster = new IsoFxActorVisualFeedbackEvent(
                    _fxId,
                    instance: null,
                    FxActorFeedbackRole.Caster,
                    FxActorFeedbackPhase.Ended,
                    windupColor,
                    0f,
                    0f,
                    0f);
                OnActorVisualFeedback?.Invoke(endCaster);
                IsoFx.RaiseActorVisualFeedback(in endCaster);
            }

            if (anyHitFeedback) {
                Array.Clear(_hitFeedbackActiveMasks, 0, _hitFeedbackActiveMasks.Length);
                var endTarget = new IsoFxActorVisualFeedbackEvent(
                    _fxId,
                    instance: null,
                    FxActorFeedbackRole.Target,
                    FxActorFeedbackPhase.Ended,
                    hitColor,
                    0f,
                    0f,
                    0f);
                OnActorVisualFeedback?.Invoke(endTarget);
                IsoFx.RaiseActorVisualFeedback(in endTarget);
            }

            if (_statusTintActiveMask != 0u) {
                int tintCount = _actorStatusTints.Count < 32 ? _actorStatusTints.Count : 32;
                for (int t = 0; t < tintCount; t++) {
                    uint bit = 1u << t;
                    if ((_statusTintActiveMask & bit) == 0u) {
                        continue;
                    }

                    ActorStatusTintSpec tint = _actorStatusTints[t];
                    var endTint = new IsoFxActorVisualFeedbackEvent(
                        _fxId,
                        instance: null,
                        tint.Role,
                        FxActorFeedbackPhase.Ended,
                        tint.TintColor,
                        0f,
                        0f,
                        0f,
                        tint.Mode,
                        tint.TargetSocket);
                    OnActorVisualFeedback?.Invoke(endTint);
                    IsoFx.RaiseActorVisualFeedback(in endTint);
                }

                _statusTintActiveMask = 0u;
            }
        }

        private MaterialPropertyBlock EnsureMpb() {
            if (_mpb == null) {
                _mpb = new MaterialPropertyBlock();
            }

            return _mpb;
        }

        private static string[] BuildSfxCategoryNames() {
            Array values = Enum.GetValues(typeof(FxSfxCategory));
            int maxVal = 0;
            for (int i = 0; i < values.Length; i++) {
                int v = (int)values.GetValue(i);
                if (v > maxVal) {
                    maxVal = v;
                }
            }

            var table = new string[maxVal + 1];
            for (int i = 0; i < values.Length; i++) {
                var val = (FxSfxCategory)values.GetValue(i);
                int idx = (int)val;
                if (idx >= 0) {
                    table[idx] = val.ToString();
                }
            }

            return table;
        }

        private static string ResolveSfxCategoryName(FxSfxCategory category) {
            int idx = (int)category;
            return (uint)idx < (uint)s_sfxCategoryNames.Length && s_sfxCategoryNames[idx] != null
                ? s_sfxCategoryNames[idx]
                : string.Empty;
        }
    }
}
