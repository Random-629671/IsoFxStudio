using System;
using FxStudio.Core;
using FxStudio.Shapes;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public enum ArrayLayoutKind {
        Line = 0,
        Arc = 1,
        Grid = 2,
        CircleRing = 3,
        AlongSpline = 4,
        GoldenSpiralShell = 5,
        HemisphereShell = 6,
        ConcentricRings = 7,
        ScatterDisc = 8
    }

    public enum ArrayMeshVariantMode {
        DeterministicHash = 0,
        RoundRobin = 1
    }

    public enum ArrayOrientationMode {
        None = 0,
        AlongTangent = 1,
        FaceOutward = 2,
        FaceInward = 3,
        FacePoint = 4
    }

    public enum ArrayPerItemColorMode {
        None = 0,
        Gradient = 1,
        PaletteStops = 2
    }

    public enum ArrayTravelSpace {
        LayoutFrame = 0,
        ArraySpace = 1,
        ItemLocal = 2,
        RadialOutward = 3
    }

    [Serializable]
    public struct ArrayItemImpactEvent {
        public float TimeSeconds;
        public int ItemIndex;
        public Vector3 LocalPos;
        public float Weight;
    }

    [Serializable]
    public sealed class ArrayItemImpactSpec {
        public bool Enabled;
        public float ChargePerImpact;
        public float ChargeRiseSeconds = 0.06f;

        public bool SpawnShockwave;
        public float ShockwaveRadius = 1.4f;
        public float ShockwaveStartScale = 0.12f;
        public float ShockwaveDuration = 0.36f;
        public float ShockwaveElevation = 0.03f;
        public string ShockwaveCustomShaderName = string.Empty;
        public BlendModeKind ShockwaveCustomBlendMode = BlendModeKind.Additive;
        public Vector4 ShockwaveCustomParams = Vector4.zero;
        public PaletteColorRole ShockwaveColorRole = PaletteColorRole.AccentCool;
        public bool HasShockwaveExplicitColor;
        public Color ShockwaveExplicitColor = Color.white;
        public float ShockwaveExplicitHdrMultiplier = 1.4f;
        public float ShockwaveHdrMultiplier = 1.4f;
        public float ShockwaveAlpha = 0.9f;

        public bool SpawnSparks;
        public int SparksPerImpact = 16;
        public float SparkSpeedMin = 3.0f;
        public float SparkSpeedMax = 8.0f;
        public float SparkLifetimeMin = 0.22f;
        public float SparkLifetimeMax = 0.52f;
        public float SparkSizeMin = 0.05f;
        public float SparkSizeMax = 0.12f;
        public float SparkGravity = 1.4f;
        public float SparkDrag = 2.0f;
        public bool SparkFloorBounce = true;
        public float SparkBounceFactor = 0.45f;
        public float SparkDampenFactor = 0.25f;
        public PaletteColorRole SparkColorRole = PaletteColorRole.AccentHot;
        public bool HasSparkExplicitColor;
        public Color SparkExplicitColor = Color.white;
        public float SparkExplicitHdrMultiplier = 1.8f;
        public float SparkHdrMultiplier = 1.8f;
        public string SparkCustomShaderName = string.Empty;
        public BlendModeKind SparkCustomBlendMode = BlendModeKind.Additive;

        public bool PulseLight;
        public float LightPeakIntensity = 6.0f;
        public float LightRange = 4.5f;
        public float LightDuration = 0.16f;
        public float LightHeightOffset = 0.35f;
        public PaletteColorRole LightColorRole = PaletteColorRole.AccentHot;
        public bool HasLightExplicitColor;
        public Color LightExplicitColor = Color.white;

        public float CameraShakeAmplitude;
        public float CameraShakeDuration = 0.12f;
        public float BloomIntensityBoost;
        public float BloomDuration = 0.14f;

        public bool EmitAudioCue;
        public FxSfxCategory AudioCategory = FxSfxCategory.ImpactHit;
        public float AudioVolume = 0.4f;
        public string EventTag = string.Empty;
    }

    [Serializable]
    public sealed class TrackArraySpec {
        public const int MaxInstanceCount = 250;

        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;

        public int Count;
        public Mesh3DShape Shape;
        public string CustomMesh3DName;
        public string[] CustomMesh3DVariants;
        public ArrayMeshVariantMode MeshVariantMode;
        public MeshAxis SourceMeshAxis;
        public bool HasExplicitSourceMeshAxis;
        public bool UsePlanarQuad;
        public bool UseVerticalQuad;
        public bool RequireCustomMesh3D;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;

        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public ArrayPerItemColorMode PerItemColorMode;
        public Gradient PerItemColorGradient;
        public PaletteColorRole[] PerItemPaletteStops;

        public ArrayLayoutKind LayoutKind;
        public Vector3 LineStart;
        public Vector3 LineEnd;
        public bool BilateralPairs;
        public float BilateralHalfWidth;
        public float BilateralOutwardYawDeg;
        public float BilateralOutwardRollDeg;

        public Vector3 LayoutCenter;
        public float LayoutRadius;
        public float ArcStartDegrees;
        public float ArcSweepDegrees;

        public float ShellRadiusMin;
        public float ShellRadiusMax;
        public float ShellHeightMin;
        public float ShellHeightMax;
        public float ShellAzimuthJitterRad;
        public float ShellMinElevationDeg;
        public float ShellMaxElevationDeg;

        public int GridCols;
        public int GridRows;
        public Vector2 GridSizeXZ;

        public float[] RingRadii;
        public int[] RingCounts;
        public float RingStaggerPerRingDeg;

        public float ScatterMinRadius;
        public float ScatterMaxRadius;
        public float ScatterMinSpacing;

        public Vector3[] SplineWaypoints;
        public bool SplineClosed;
        public bool FlowAlongSplineEnabled;
        public float FlowAlongSplineSpeed;
        public bool FlowAlignToTangent;

        public ArrayOrientationMode OrientationMode;
        public Vector3 FaceTargetPoint;
        public bool FacePointFlattenY;

        public float StaggerDelay;
        public float ItemDuration;
        public bool ReverseStagger;
        public float StaggerTotalSpan;
        public float StaggerPower;
        public bool HasCustomStaggerPower;
        public AnimationCurve StaggerDistributionCurve;

        public bool HasPhaseWave;
        public float PhaseWaveFreq;
        public float PhaseWaveAmp;
        public Vector3 PhaseWaveAxis;
        public bool PhaseWaveModulateScale;
        public float PhaseWaveSpatialCycles;
        public float PhaseWaveOffsetRad;

        public bool HasPeakHoldCap;
        public float PeakHoldCapHeightOffset;
        public float PeakHoldCapFallSpeed;
        public Color PeakHoldCapColor;
        public float PeakHoldCapThickness;
        public string PeakHoldCapCustomShaderName;
        public BlendModeKind PeakHoldCapCustomBlendMode;

        public bool HasTargetConverge;
        public Vector3 TargetConvergePoint;
        public float TargetConvergeSpreadRadius;
        public AnimationCurve TargetConvergeCurve;
        public bool TargetConvergeAlignToFlight;
        public bool HasBezierConverge;
        public float BezierArcLateralSpread;
        public float BezierArcVerticalLift;
        public bool MatchBezierLaunchOrientation;
        public string RngSeedSourceTrackName;

        public bool HasItemRibbonTrail;
        public float ItemRibbonHeadWidth;
        public float ItemRibbonTailWidth;
        public float ItemRibbonTrailFraction;
        public PaletteColorRole ItemRibbonColorRole;
        public bool HasItemRibbonExplicitColor;
        public Color ItemRibbonExplicitColor;
        public float ItemRibbonExplicitHdrMultiplier;
        public float ItemRibbonHdrMultiplier;
        public float ItemRibbonAlpha;
        public float ItemRibbonTailFadePower;
        public RibbonGeometryMode ItemRibbonGeometryMode;
        public int ItemRibbonSamplesPerItem;
        public float ItemRibbonScrollSpeed;
        public float ItemRibbonNoiseScale;
        public float ItemRibbonErosion;
        public string ItemRibbonCustomShaderName;
        public BlendModeKind ItemRibbonCustomBlendMode;
        public Vector4 ItemRibbonCustomShaderParams;
        public ArrayItemImpactSpec ItemImpact;

        public Vector3 PerItemJitterPos;
        public Vector3 PerItemJitterRot;
        public Vector3 PerItemRotationOffset;
        public Vector3 PerItemRotationStep;
        public AnimationCurve PerItemScaleRampCurve;
        public bool HasPerItemScaleRange;
        public float PerItemScaleMin = 1f;
        public float PerItemScaleMax = 1f;
        public int PerItemHeroEveryN;
        public float PerItemHeroScaleMult = 1.35f;
        public bool HasPerItemPitchTiltRange;
        public float PerItemPitchTiltMinDeg;
        public float PerItemPitchTiltMaxDeg;
        public Vector3 PerItemTravelOffset;
        public AnimationCurve PerItemTravelCurve;
        public ArrayTravelSpace PerItemTravelSpace;

        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public Vector3 AngularVelocityEuler;
        public Vector3 BaseScale3D;
        public Vector3 PivotOffset;
        public float ConeTopRatio;
        public float TorusTubeRatio;

        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float AftermathRumbleLeadInSeconds;
        public float AftermathRumbleAmplitudeXZ = 0.04f;
        public float AftermathRumbleFrequencyHz = 48f;
        public bool SnapToFloor;
        public bool HideOnStopEmitting;
        public ShadowCastingMode ShadowCasting = ShadowCastingMode.Off;
        public bool ReceiveShadows;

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
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float ChargeSpinBoost;
        public float ChargeScaleBoost;
        public float ChargeHdrBoost;
        public float Alpha;
        public float HdrMultiplier;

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

        public static float ComputeArrayItemStartTime(in TrackArraySpec spec, int staggerIdx, int staggerCount) {
            if (staggerCount <= 0) {
                return spec.StartTime;
            }

            bool hasCurve = spec.StaggerDistributionCurve != null;
            bool hasPower = Mathf.Abs(spec.StaggerPower - 1f) > 1e-4f;
            if (!hasCurve && !hasPower && spec.StaggerTotalSpan <= 0f) {
                return spec.StartTime + Mathf.Max(0, staggerIdx) * Mathf.Max(0f, spec.StaggerDelay);
            }

            float totalSpan = spec.StaggerTotalSpan > 0f
                ? spec.StaggerTotalSpan
                : Mathf.Max(0, staggerCount - 1) * Mathf.Max(0f, spec.StaggerDelay);
            if (totalSpan <= 0f) {
                return spec.StartTime;
            }

            float u = staggerCount > 1
                ? Mathf.Clamp01(staggerIdx / (float)(staggerCount - 1))
                : 0f;
            float mappedU;
            if (hasCurve) {
                mappedU = Mathf.Clamp01(spec.StaggerDistributionCurve.Evaluate(u));
            } else if (hasPower) {
                mappedU = Mathf.Pow(u, Mathf.Max(0.05f, spec.StaggerPower));
            } else {
                mappedU = u;
            }

            return spec.StartTime + mappedU * totalSpan;
        }

        public static TrackArraySpec CreateDefault(string name, int count, in FxMeta meta, bool requireCustomMesh) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "MeshArray");
            FxValidate.Range(count, 1, MaxInstanceCount, nameof(count), name, "MeshArray");

            AnimationCurve defaultAlpha = meta.IsLooping
                ? AnimationCurve.Constant(0f, 1f, 1f)
                : new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.12f, 1f),
                    new Keyframe(0.75f, 0.85f),
                    new Keyframe(1f, 0f));

            return new TrackArraySpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                Count = count,
                Shape = Mesh3DShape.Cone,
                CustomMesh3DName = string.Empty,
                CustomMesh3DVariants = null,
                MeshVariantMode = ArrayMeshVariantMode.DeterministicHash,
                UsePlanarQuad = false,
                UseVerticalQuad = false,
                RequireCustomMesh3D = requireCustomMesh,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                UvWrapMode = UvWrapMode.UvRepeat,
                UvTiling = Vector2.one,
                UvScrollSpeed = Vector2.zero,
                UvSwirlOrWarp = 0f,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.15f,
                HasExplicitColorRole = false,
                PerItemColorMode = ArrayPerItemColorMode.None,
                PerItemColorGradient = null,
                PerItemPaletteStops = null,
                LayoutKind = ArrayLayoutKind.Line,
                LineStart = Vector3.zero,
                LineEnd = new Vector3(0f, 0f, 3f),
                BilateralPairs = false,
                BilateralHalfWidth = 0.6f,
                BilateralOutwardYawDeg = 0f,
                BilateralOutwardRollDeg = 0f,
                LayoutCenter = Vector3.zero,
                LayoutRadius = 2.0f,
                ArcStartDegrees = 0f,
                ArcSweepDegrees = 180f,
                ShellRadiusMin = 1.5f,
                ShellRadiusMax = 3.5f,
                ShellHeightMin = 0.5f,
                ShellHeightMax = 3.0f,
                ShellAzimuthJitterRad = 0.25f,
                ShellMinElevationDeg = 8f,
                ShellMaxElevationDeg = 82f,
                GridCols = 1,
                GridRows = count,
                GridSizeXZ = new Vector2(2f, 2f),
                RingRadii = null,
                RingCounts = null,
                RingStaggerPerRingDeg = 15f,
                ScatterMinRadius = 0f,
                ScatterMaxRadius = 2.0f,
                ScatterMinSpacing = 0f,
                SplineWaypoints = null,
                SplineClosed = false,
                FlowAlongSplineEnabled = false,
                FlowAlongSplineSpeed = 0f,
                FlowAlignToTangent = true,
                OrientationMode = ArrayOrientationMode.None,
                FaceTargetPoint = Vector3.zero,
                FacePointFlattenY = true,
                StaggerDelay = 0f,
                ItemDuration = 0f,
                ReverseStagger = false,
                StaggerTotalSpan = 0f,
                StaggerPower = 1f,
                HasCustomStaggerPower = false,
                StaggerDistributionCurve = null,
                HasPhaseWave = false,
                PhaseWaveFreq = 2f,
                PhaseWaveAmp = 0.5f,
                PhaseWaveAxis = Vector3.up,
                PhaseWaveModulateScale = true,
                PhaseWaveSpatialCycles = 2f,
                PhaseWaveOffsetRad = 0f,
                HasPeakHoldCap = false,
                PeakHoldCapHeightOffset = 0.06f,
                PeakHoldCapFallSpeed = 1.2f,
                PeakHoldCapColor = Color.white,
                PeakHoldCapThickness = 0.08f,
                PeakHoldCapCustomShaderName = string.Empty,
                PeakHoldCapCustomBlendMode = BlendModeKind.Additive,
                HasTargetConverge = false,
                TargetConvergePoint = Vector3.zero,
                TargetConvergeSpreadRadius = 0f,
                TargetConvergeCurve = null,
                TargetConvergeAlignToFlight = true,
                HasBezierConverge = false,
                BezierArcLateralSpread = 1.8f,
                BezierArcVerticalLift = 1.6f,
                MatchBezierLaunchOrientation = false,
                RngSeedSourceTrackName = string.Empty,
                HasItemRibbonTrail = false,
                ItemRibbonHeadWidth = 0.14f,
                ItemRibbonTailWidth = 0.01f,
                ItemRibbonTrailFraction = 0.28f,
                ItemRibbonColorRole = PaletteColorRole.MidBody,
                HasItemRibbonExplicitColor = false,
                ItemRibbonExplicitColor = Color.white,
                ItemRibbonExplicitHdrMultiplier = 1.35f,
                ItemRibbonHdrMultiplier = 1.35f,
                ItemRibbonAlpha = 1.0f,
                ItemRibbonTailFadePower = 0.65f,
                ItemRibbonGeometryMode = RibbonGeometryMode.IsometricViewAligned,
                ItemRibbonSamplesPerItem = 0,
                ItemRibbonScrollSpeed = 2.8f,
                ItemRibbonNoiseScale = 1.8f,
                ItemRibbonErosion = 0.34f,
                ItemRibbonCustomShaderName = string.Empty,
                ItemRibbonCustomBlendMode = BlendModeKind.Additive,
                ItemRibbonCustomShaderParams = Vector4.zero,
                ItemImpact = null,
                PerItemJitterPos = Vector3.zero,
                PerItemJitterRot = Vector3.zero,
                PerItemRotationOffset = Vector3.zero,
                PerItemRotationStep = Vector3.zero,
                PerItemScaleRampCurve = null,
                HasPerItemScaleRange = false,
                PerItemScaleMin = 1f,
                PerItemScaleMax = 1f,
                PerItemHeroEveryN = 0,
                PerItemHeroScaleMult = 1.35f,
                HasPerItemPitchTiltRange = false,
                PerItemPitchTiltMinDeg = 0f,
                PerItemPitchTiltMaxDeg = 0f,
                PerItemTravelOffset = Vector3.zero,
                PerItemTravelCurve = null,
                PerItemTravelSpace = ArrayTravelSpace.LayoutFrame,
                LocalOffset = Vector3.zero,
                LocalRotationEuler = Vector3.zero,
                AngularVelocityEuler = Vector3.zero,
                BaseScale3D = Vector3.one,
                PivotOffset = Vector3.zero,
                ConeTopRatio = 0.15f,
                TorusTubeRatio = 0.22f,
                StartTime = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                AftermathTailDuration = 0f,
                AftermathSinkIntoGround = false,
                AftermathRumbleLeadInSeconds = 0f,
                AftermathRumbleAmplitudeXZ = 0.04f,
                AftermathRumbleFrequencyHz = 48f,
                SnapToFloor = false,
                HideOnStopEmitting = false,
                ShadowCasting = ShadowCastingMode.Off,
                ReceiveShadows = false,
                FresnelPower = 2.0f,
                ScrollSpeedU = 0.35f,
                ScrollSpeedV = 1.2f,
                NoiseScale = 4.0f,
                ErosionAmount = 0.22f,
                DepthFadeDistance = 0.35f,
                FlowStrength = 0f,
                FlowSpeed = 1.0f,
                DarkCoreContrast = 0f,
                TwoSided = true,
                Alpha = 1f,
                HdrMultiplier = 1.15f,
                ScaleCurve = AnimationCurve.Constant(0f, 1f, 1f),
                ScaleCurveX = null,
                ScaleCurveY = null,
                ScaleCurveZ = null,
                RotationCurveX = null,
                RotationCurveY = null,
                RotationCurveZ = null,
                AlphaCurve = defaultAlpha,
                SweepProgressCurve = null,
                TailProgressCurve = null,
                SweepSoftness = 0.06f,
                RevealClipAxis = MeshRevealAxis.UvY
            };
        }
    }
}
