using System;
using System.Collections.Generic;

namespace FxStudio.Core {
    [Serializable]
    public sealed class FxActionableFixStatus {
        public string Severity = string.Empty;
        public string Code = string.Empty;
        public string TrackTag = string.Empty;
        public string TrackName = string.Empty;
        public string SourceFile = string.Empty;
        public int Line;
        public float Timestamp = -1f;
        public string Message = string.Empty;
        public string FixHint = string.Empty;
    }

    [Serializable]
    public sealed class FxHealthVerdictStatus {
        public string Status = "FailedAudit";
        public int ErrorCount;
        public int WarningCount;
        public int AdvisoryCount;
        public List<FxActionableFixStatus> TopActionableFixes = new List<FxActionableFixStatus>();
        public List<FxActionableFixStatus> Errors = new List<FxActionableFixStatus>();
        public List<FxActionableFixStatus> Advisories = new List<FxActionableFixStatus>();
    }

    [Serializable]
    public sealed class FxMetadataStatus {
        public string FxId = string.Empty;
        public string DisplayName = string.Empty;
        public string ClassName = string.Empty;
        public string Category = string.Empty;
        public string BudgetTier = string.Empty;
        public string ExecutionMode = "Compiled";
        public float Duration;
        public float EffectiveTotalDuration;
        public bool IsLooping;
        public string PreviewStage = string.Empty;
        public string PreviewFraming = string.Empty;
        public List<string> SourceFiles = new List<string>();
    }

    [Serializable]
    public sealed class FxShaderDirectiveStatus {
        public string Blend = "Auto";
        public string BlendOp = "Add";
        public string Offset = "0, 0";
        public string ColorMask = "RGBA";
        public string ZWrite = "Auto";
        public string ZTest = "LEqual";
        public string Queue = "Transparent";
        public string RenderType = "Transparent";
        public string Cull = "Auto";
        public string AlphaMode = "Auto";
        public string NormalSpace = "World";
        public bool RequireDepth;
        public bool RequireOpaque;
        public string DarkCoreContrast = "Auto";
        public string VertexColor = "Auto";
        public string FloorClip = "Hard";
    }

    [Serializable]
    public sealed class FxShaderUniformStatus {
        public string Name = string.Empty;
        public string Type = string.Empty;
        public string DefaultValue = string.Empty;
    }

    [Serializable]
    public sealed class FxCustomShaderStatus {
        public string CustomShaderId = string.Empty;
        public string ShaderName = string.Empty;
        public string SnippetPath = string.Empty;
        public string GeneratedShaderPath = string.Empty;
        public bool CompiledOk;
        public bool IsStale;
        public bool InCatalog;
        public List<string> Includes = new List<string>();
        public FxShaderDirectiveStatus Directives = new FxShaderDirectiveStatus();
        public List<FxShaderUniformStatus> Uniforms = new List<FxShaderUniformStatus>();
        public List<string> Errors = new List<string>();
        public List<string> Warnings = new List<string>();
    }

    [Serializable]
    public sealed class FxCustomIncludeStatus {
        public string AssetPath = string.Empty;
        public bool Valid;
        public List<string> Errors = new List<string>();
    }

    [Serializable]
    public sealed class FxCustomSvgStatus {
        public string RelativePath = string.Empty;
        public string AssetPath = string.Empty;
        public string GeneratedCsPath = string.Empty;
        public bool EmbeddedInGeneratedCs;
        public bool IsStale;
        public bool Valid;
        public List<string> Errors = new List<string>();
    }

    [Serializable]
    public sealed class FxShape2DStatus {
        public string Name = string.Empty;
        public int Resolution;
        public int Width;
        public int Height;
        public int GridCols;
        public int GridRows;
        public bool IsFlipbook;
        public bool IsRamp;
        public int ActivePixelCount;
        public float OccupancyRatio;
        public float[] TightUvBounds = new float[4];
    }

    [Serializable]
    public sealed class FxMesh3DStatus {
        public string Name = string.Empty;
        public int Vertices;
        public int Triangles;
        public float[] BoundsSize = new float[3];
        public int DegenerateTriangleCount;
        public float DegenerateRatio;
        public float MaxSpineKinkAngleDeg;
        public bool HasTangledSpine;
        public float SilhouetteSolidity;
        public float MeanSilhouetteOverlap;
        public bool HasBlobSilhouette;
        public float UvStretchRatio;
        public bool HasUvStretch;
        public bool HasNormalAnomaly;
        public bool IsClosedInverted;
        public bool HasAnyError;
        public bool HasAnyIssue;
    }

    [Serializable]
    public sealed class FxCustomAssetsStatus {
        public List<FxCustomShaderStatus> Shaders = new List<FxCustomShaderStatus>();
        public List<FxCustomIncludeStatus> Includes = new List<FxCustomIncludeStatus>();
        public List<FxCustomSvgStatus> Svgs = new List<FxCustomSvgStatus>();
        public List<FxShape2DStatus> Shapes2D = new List<FxShape2DStatus>();
        public List<FxMesh3DStatus> Meshes3D = new List<FxMesh3DStatus>();
    }

    [Serializable]
    public sealed class FxBudgetMetricStatus {
        public int Actual;
        public int Limit;
        public float UtilizationPercent;
        public bool Exceeded;
    }

    [Serializable]
    public sealed class FxBudgetFloatMetricStatus {
        public float Actual;
        public float Limit;
        public float UtilizationPercent;
        public bool Exceeded;
    }

    [Serializable]
    public sealed class FxFloorBudgetMetricStatus {
        public float Actual;
        public float Limit;
        public float ClippingDepthMeters;
        public bool Exceeded;
    }

    [Serializable]
    public sealed class FxBudgetUtilizationStatus {
        public FxBudgetMetricStatus Emitters = new FxBudgetMetricStatus();
        public FxBudgetMetricStatus PeakAliveParticles = new FxBudgetMetricStatus();
        public FxBudgetMetricStatus DrawCalls = new FxBudgetMetricStatus();
        public FxBudgetFloatMetricStatus P95HardOverdraw = new FxBudgetFloatMetricStatus();
        public FxBudgetFloatMetricStatus MaxHeightY = new FxBudgetFloatMetricStatus();
        public FxFloorBudgetMetricStatus MinFloorY = new FxFloorBudgetMetricStatus();
        public FxBudgetMetricStatus CustomShapes2D = new FxBudgetMetricStatus();
        public FxBudgetMetricStatus CustomMeshVertices = new FxBudgetMetricStatus();
        public FxBudgetMetricStatus CustomMeshTriangles = new FxBudgetMetricStatus();
        public FxBudgetMetricStatus PeakDistortionTracks = new FxBudgetMetricStatus();
    }

    [Serializable]
    public sealed class FxOffscreenTrackStatus {
        public string Tag = string.Empty;
        public string Name = string.Empty;
        public string Kind = string.Empty;
        public int OffscreenFrames;
        public int VisibleFrames;
        public float FirstOffscreenTime = -1f;
    }

    [Serializable]
    public sealed class FxSpatialAndFramingStatus {
        public bool HasValidBounds;
        public float[] BoundsMin = new float[3];
        public float[] BoundsMax = new float[3];
        public float[] BoundsSize = new float[3];
        public float BoundsRadius;
        public float AppliedCameraDistance;
        public float PeakViewportCoverage;
        public int OffscreenTrackCount;
        public List<FxOffscreenTrackStatus> OffscreenTracks = new List<FxOffscreenTrackStatus>();
        public string FramingStatus = "Fit";
    }

    [Serializable]
    public sealed class FxOverdrawStatus {
        public float PeakHardLayers;
        public float P95HardLayers;
        public float MeanHardLayers;
        public float PeakSoftHaloLayers;
        public float MeanSoftHaloLayers;
        public float RawGeometryPeakLayers;
        public float ElevatedCoverageRatio;
        public float PeakCoverageRatio;
        public float SustainedCameraOcclusionSeconds;
    }

    [Serializable]
    public sealed class FxContinuityStatus {
        public int AbruptPopCount;
        public int FlickerCount;
        public int TeleportDiscontinuityCount;
        public int ZFightPairCount;
        public int LoopSeamParticleDelta;
        public float LoopSeamPositionDelta;
    }

    [Serializable]
    public sealed class FxAoeFootprintStatus {
        public bool Evaluated;
        public float CentroidOffset;
        public float MaxRadius;
        public float SymmetryRatio;
    }

    [Serializable]
    public sealed class FxVisualHealthStatus {
        public float MeanLuminance;
        public float PeakLuminance;
        public float NeutralMeanSaturation;
        public float NeutralBlowoutWhiteRatio;
        public float DaylightMeanSaturation;
        public float DaylightContrastDelta;
        public float DarkMeanSaturation;
        public int DeadFrameCount;
        public List<float> DeadFrameTimestamps = new List<float>();
        public FxOverdrawStatus Overdraw = new FxOverdrawStatus();
        public FxContinuityStatus Continuity = new FxContinuityStatus();
        public FxAoeFootprintStatus AoeFootprint = new FxAoeFootprintStatus();
    }

    [Serializable]
    public sealed class FxActStatus {
        public int Index;
        public string Preset = string.Empty;
        public float WindupDuration;
        public float HitTimestamp;
        public float HitStopDuration;
        public float RecoveryDuration;
        public float CameraShakeAmp;
        public float KnockbackDistance;
        public bool HasOpticalPunch;
        public int ParticleCountAtHit;
        public bool HasValidBoundsAtHit;
        public List<string> ActiveTracksAtHit = new List<string>();
    }

    [Serializable]
    public sealed class FxTrackStatus {
        public string Tag = string.Empty;
        public string Name = string.Empty;
        public string Kind = string.Empty;
        public string DslMethod = string.Empty;
        public string ShaderSource = "LegacyRecipe";
        public string CustomShaderId = string.Empty;
        public string RecipeId = string.Empty;
        public string BlendMode = string.Empty;
        public string CustomShapeName = string.Empty;
        public string CustomMeshName = string.Empty;
        public int VertexCount;
        public int TriangleCount;
        public int PeakParticles;
        public int PeakTrailPoints;
        public bool HasValidBounds;
        public float[] WorldBoundsMin = new float[3];
        public float[] WorldBoundsMax = new float[3];
        public bool HasScreenBBox;
        public float[] ScreenBBoxNorm = new float[4];
        public int OffscreenFrames;
        public int VisibleFrames;
        public bool IsClippingFloor;
        public bool IsPreviewOnly;
        public string SourceFile = string.Empty;
        public int SourceLine;
        public int SourceEndLine;
        public float StartTime;
        public float EndTime;
        public float ActiveDuration;
        public float AlphaStart;
        public float AlphaPeak;
        public float AlphaPreEnd;
        public float AlphaEnd;
        public float FadeOutDurationMs;
        public float MeanSaturation;
        public float PeakRadialSpeedMps;
        public float InitialAccelRatio;
        public string DecalSilhouetteKind = string.Empty;
        public int DecalRadialPeakCount;
        public float DecalOuterRingRatio;
        public float DecalAngularFillRatio;
        public float DecalAngularUniformity;
        public float DecalFloorLumaLift;
        public float DecalOrphanAftermathSeconds;
        public bool HasAbruptPop;
        public string FixHint = string.Empty;
    }

    [Serializable]
    public sealed class FxRuntimeParityStatus {
        public bool CompiledOk;
        public int PreviewTrackCount;
        public int RuntimeTrackCount;
        public int TrackCountDelta;
        public float BoundsDelta;
        public bool BakeCompatible;
        public List<string> BakeWarnings = new List<string>();
    }

    [Serializable]
    public sealed class FxStatusSnapshot {
        public FxHealthVerdictStatus HealthVerdict = new FxHealthVerdictStatus();
        public FxMetadataStatus Metadata = new FxMetadataStatus();
        public FxCustomAssetsStatus CustomAssets = new FxCustomAssetsStatus();
        public FxBudgetUtilizationStatus BudgetUtilization = new FxBudgetUtilizationStatus();
        public FxSpatialAndFramingStatus SpatialAndFraming = new FxSpatialAndFramingStatus();
        public FxVisualHealthStatus VisualHealth = new FxVisualHealthStatus();
        public List<FxActStatus> Acts = new List<FxActStatus>();
        public List<FxTrackStatus> Tracks = new List<FxTrackStatus>();
        public FxRuntimeParityStatus RuntimeParity = new FxRuntimeParityStatus();
    }
}
