using System;
using UnityEngine;

namespace FxStudio.Core {
    public enum FxCategory {
        GroundAoe = 0,
        Telegraph = 1,
        MeleeSlash = 2,
        Projectile = 3,
        Impact = 4,
        StatusAura = 5
    }

    public enum FxAnchorMode {
        OriginGround = 0,
        CasterCenter = 1,
        CasterWeaponTip = 2,
        TargetFeet = 3,
        TargetCenter = 4,
        CasterToTargetRay = 5
    }

    public enum FxTrackSocket {
        DefaultRoot = 0,
        OriginGround = 1,
        CasterCenter = 2,
        CasterWeaponTip = 3,
        TargetFeet = 4,
        TargetCenter = 5
    }

    public enum FxActorFeedbackRole {
        Caster = 0,
        Target = 1
    }

    public enum FxActorFeedbackPhase {
        WindupRim = 0,
        HitFlash = 1,
        Ended = 2,
        StatusOverlay = 3
    }

    public enum FxBudgetTier {
        Light = 0,
        Standard = 1,
        HeavyBoss = 2,
        Showcase = 3,
        HeroSkill = 4
    }

    public enum FxPreviewStage {
        Auto = 0,
        NeutralStudio = 1,
        DarkDungeon = 2,
        BrightDaylight = 3,
        CinematicArena = 4,
        VoidShowcase = 5,
        StylizedGlow = 6,
        MatteStoneArena = 7
    }

    public enum FxPreviewFraming {
        Auto = 0,
        FullBounds = 1,
        GroundFootprint = 2,
        CombatCloseup = 3
    }

    public enum FxPreviewMode {
        Auto = 0,
        CasterOnly = 1,
        CasterAndTarget = 2,
        TargetOnly = 3,
        ProjectileFlight = 4,
        WorldSpace = 5,
        DummyRing = 6
    }

    public enum FxExecutionMode {
        Pure = 0,
        Simulated = 1,
        Hybrid = 2
    }

    public enum FxAuditSeverity {
        Info = 0,
        Warning = 1,
        Error = 2
    }

    public enum FxSfxCategory {
        Generic = 0,
        CastWhoosh = 1,
        ChargeHum = 2,
        ImpactHit = 3,
        Explosion = 4,
        SlashSteel = 5,
        FireBurst = 6,
        FrostShatter = 7,
        LightningCrack = 8,
        ArcaneChime = 9,
        WaterSplash = 10,
        PaperFlutter = 11,
        PortalOpen = 12,
        DigitalGlitch = 13,
        HeavySlam = 14,
        ShieldPulse = 15,
        VineRustle = 16,
        GlassShatter = 17
    }

    [Serializable]
    public struct FxBudgetOverrides {
        public int MaxAliveParticles;
        public int MaxEmitters;
        public int MaxDrawCalls;
        public float MaxOverdrawLayers;
        public float MaxHeightY;
        public bool HasMinFloorYOverride;
        public float MinFloorY;
        public int MaxCustomShapes2D;
        public int MaxCustomShapeResolution;
        public int MaxCustomMeshVertices;
        public int MaxCustomMeshTriangles;
        public int MaxConcurrentDistortionTracks;
    }

    [Serializable]
    public struct FxMeta {
        public string Id;
        public string DisplayName;
        public FxCategory Category;
        public float Duration;
        public bool IsLooping;
        public FxBudgetTier BudgetTier;
        public float BoundsHintRadius;
        public FxAnchorMode AnchorMode;
        public FxBudgetOverrides BudgetOverrides;
        public bool AllowAsymmetricGroundFootprint;
        public FxPreviewStage PreviewStage;
        public FxPreviewFraming PreviewFraming;
        public float PreviewFramingRadius;
        public FxPreviewMode PreviewMode;

        public bool IsProjectile => PreviewMode == FxPreviewMode.ProjectileFlight;

        public FxMeta(
            string id,
            string displayName,
            FxCategory category,
            float duration,
            bool isLooping,
            FxBudgetTier budgetTier = FxBudgetTier.Standard,
            float boundsHintRadius = 3.0f,
            FxAnchorMode? anchorMode = null,
            FxBudgetOverrides? budgetOverrides = null,
            bool allowAsymmetricGroundFootprint = false,
            FxPreviewStage previewStage = FxPreviewStage.Auto,
            FxPreviewFraming previewFraming = FxPreviewFraming.Auto,
            float previewFramingRadius = 0f,
            FxPreviewMode previewMode = FxPreviewMode.Auto,
            bool isProjectile = false) {
            if (string.IsNullOrWhiteSpace(id)) {
                throw new FxStudioBuildException("FxMeta.Id cannot be null or empty.");
            }

            if (!Enum.IsDefined(typeof(FxCategory), category)) {
                throw new FxStudioBuildException($"Invalid FxCategory '{category}' for FX '{id}'.");
            }

            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0f) {
                throw new FxStudioBuildException($"FxMeta '{id}' Duration must be finite and greater than zero.");
            }

            if (!Enum.IsDefined(typeof(FxBudgetTier), budgetTier)) {
                throw new FxStudioBuildException($"Invalid FxBudgetTier '{budgetTier}' for FX '{id}'.");
            }

            if (float.IsNaN(boundsHintRadius) || float.IsInfinity(boundsHintRadius) || boundsHintRadius <= 0f) {
                throw new FxStudioBuildException($"FxMeta '{id}' BoundsHintRadius must be finite and greater than zero.");
            }

            FxAnchorMode resolvedAnchor = anchorMode ?? GetDefaultAnchorMode(category);
            if (!Enum.IsDefined(typeof(FxAnchorMode), resolvedAnchor)) {
                throw new FxStudioBuildException($"Invalid FxAnchorMode '{resolvedAnchor}' for FX '{id}'.");
            }

            FxBudgetOverrides overrides = budgetOverrides ?? default;
            ValidateBudgetOverrides(id, in overrides);

            if (!Enum.IsDefined(typeof(FxPreviewStage), previewStage)) {
                throw new FxStudioBuildException($"Invalid FxPreviewStage '{previewStage}' for FX '{id}'.");
            }

            if (!Enum.IsDefined(typeof(FxPreviewFraming), previewFraming)) {
                throw new FxStudioBuildException($"Invalid FxPreviewFraming '{previewFraming}' for FX '{id}'.");
            }

            if (float.IsNaN(previewFramingRadius) || float.IsInfinity(previewFramingRadius) || previewFramingRadius < 0f) {
                throw new FxStudioBuildException($"FxMeta '{id}' PreviewFramingRadius must be finite and >= 0.");
            }

            if (!Enum.IsDefined(typeof(FxPreviewMode), previewMode)) {
                throw new FxStudioBuildException($"Invalid FxPreviewMode '{previewMode}' for FX '{id}'.");
            }

            FxPreviewMode resolvedPreviewMode = (isProjectile && previewMode == FxPreviewMode.Auto)
                ? FxPreviewMode.ProjectileFlight
                : previewMode;

            Id = id;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id : displayName;
            Category = category;
            Duration = duration;
            IsLooping = isLooping;
            BudgetTier = budgetTier;
            BoundsHintRadius = boundsHintRadius;
            AnchorMode = resolvedAnchor;
            BudgetOverrides = overrides;
            AllowAsymmetricGroundFootprint = allowAsymmetricGroundFootprint;
            PreviewStage = previewStage;
            PreviewFraming = previewFraming;
            PreviewFramingRadius = previewFramingRadius;
            PreviewMode = resolvedPreviewMode;
        }

        private static void ValidateBudgetOverrides(string id, in FxBudgetOverrides ov) {
            if (float.IsNaN(ov.MaxOverdrawLayers) || float.IsInfinity(ov.MaxOverdrawLayers) ||
                float.IsNaN(ov.MaxHeightY) || float.IsInfinity(ov.MaxHeightY) ||
                float.IsNaN(ov.MinFloorY) || float.IsInfinity(ov.MinFloorY)) {
                throw new FxStudioBuildException($"FxMeta '{id}' BudgetOverrides float limits must be finite.");
            }
        }

        public static FxAnchorMode GetDefaultAnchorMode(FxCategory category) {
            return category switch {
                FxCategory.GroundAoe => FxAnchorMode.OriginGround,
                FxCategory.Telegraph => FxAnchorMode.OriginGround,
                FxCategory.MeleeSlash => FxAnchorMode.OriginGround,
                FxCategory.Projectile => FxAnchorMode.CasterToTargetRay,
                FxCategory.Impact => FxAnchorMode.TargetCenter,
                FxCategory.StatusAura => FxAnchorMode.CasterCenter,
                _ => throw new FxStudioBuildException($"Invalid FxCategory '{category}'.")
            };
        }
    }

    [Serializable]
    public struct FxMetricsBudget {
        public int MaxAliveParticles;
        public int MaxEmitters;
        public int MaxDrawCalls;
        public float MaxOverdrawLayers;
        public float MaxHeightY;
        public float MinFloorY;
        public int MaxCustomShapes2D;
        public int MaxCustomShapeResolution;
        public int MaxCustomMeshVertices;
        public int MaxCustomMeshTriangles;
        public int MaxConcurrentDistortionTracks;

        public static bool IsAdvisoryBudgetTier(FxBudgetTier tier) {
            return tier == FxBudgetTier.Showcase;
        }

        public static FxMetricsBudget ForTier(FxBudgetTier tier) {
            return tier switch {
                FxBudgetTier.Light => new FxMetricsBudget {
                    MaxAliveParticles = 120,
                    MaxEmitters = 4,
                    MaxDrawCalls = 6,
                    MaxOverdrawLayers = 4.0f,
                    MaxHeightY = 4.5f,
                    MinFloorY = -0.05f,
                    MaxCustomShapes2D = 4,
                    MaxCustomShapeResolution = 256,
                    MaxCustomMeshVertices = 1024,
                    MaxCustomMeshTriangles = 2048,
                    MaxConcurrentDistortionTracks = 2
                },
                FxBudgetTier.Standard => new FxMetricsBudget {
                    MaxAliveParticles = 320,
                    MaxEmitters = 8,
                    MaxDrawCalls = 18,
                    MaxOverdrawLayers = 7.5f,
                    MaxHeightY = 4.5f,
                    MinFloorY = -0.05f,
                    MaxCustomShapes2D = 4,
                    MaxCustomShapeResolution = 512,
                    MaxCustomMeshVertices = 3000,
                    MaxCustomMeshTriangles = 6000,
                    MaxConcurrentDistortionTracks = 2
                },
                FxBudgetTier.HeavyBoss => new FxMetricsBudget {
                    MaxAliveParticles = 750,
                    MaxEmitters = 14,
                    MaxDrawCalls = 26,
                    MaxOverdrawLayers = 9.0f,
                    MaxHeightY = 6.0f,
                    MinFloorY = -0.05f,
                    MaxCustomShapes2D = 8,
                    MaxCustomShapeResolution = 512,
                    MaxCustomMeshVertices = 6000,
                    MaxCustomMeshTriangles = 12000,
                    MaxConcurrentDistortionTracks = 3
                },
                FxBudgetTier.Showcase => new FxMetricsBudget {
                    MaxAliveParticles = 4000,
                    MaxEmitters = 32,
                    MaxDrawCalls = 64,
                    MaxOverdrawLayers = 16.0f,
                    MaxHeightY = 24.0f,
                    MinFloorY = -0.05f,
                    MaxCustomShapes2D = 20,
                    MaxCustomShapeResolution = 1024,
                    MaxCustomMeshVertices = 16000,
                    MaxCustomMeshTriangles = 32000,
                    MaxConcurrentDistortionTracks = 6
                },
                FxBudgetTier.HeroSkill => new FxMetricsBudget {
                    MaxAliveParticles = 520,
                    MaxEmitters = 12,
                    MaxDrawCalls = 22,
                    MaxOverdrawLayers = 8.5f,
                    MaxHeightY = 5.5f,
                    MinFloorY = -0.05f,
                    MaxCustomShapes2D = 6,
                    MaxCustomShapeResolution = 512,
                    MaxCustomMeshVertices = 4500,
                    MaxCustomMeshTriangles = 9000,
                    MaxConcurrentDistortionTracks = 3
                },
                _ => throw new FxStudioBuildException($"Unknown FxBudgetTier '{tier}'.")
            };
        }

        public static FxMetricsBudget Resolve(in FxMeta meta) {
            FxMetricsBudget b = ForTier(meta.BudgetTier);
            FxBudgetOverrides ov = meta.BudgetOverrides;

            if (ov.MaxAliveParticles > 0) b.MaxAliveParticles = ov.MaxAliveParticles;
            if (ov.MaxEmitters > 0) b.MaxEmitters = ov.MaxEmitters;
            if (ov.MaxDrawCalls > 0) b.MaxDrawCalls = ov.MaxDrawCalls;
            if (ov.MaxOverdrawLayers > 0f) b.MaxOverdrawLayers = ov.MaxOverdrawLayers;
            if (ov.MaxHeightY > 0f) b.MaxHeightY = ov.MaxHeightY;
            if (ov.HasMinFloorYOverride) b.MinFloorY = ov.MinFloorY;
            if (ov.MaxCustomShapes2D > 0) b.MaxCustomShapes2D = ov.MaxCustomShapes2D;
            if (ov.MaxCustomShapeResolution > 0) b.MaxCustomShapeResolution = ov.MaxCustomShapeResolution;
            if (ov.MaxCustomMeshVertices > 0) b.MaxCustomMeshVertices = ov.MaxCustomMeshVertices;
            if (ov.MaxCustomMeshTriangles > 0) b.MaxCustomMeshTriangles = ov.MaxCustomMeshTriangles;
            if (ov.MaxConcurrentDistortionTracks > 0) b.MaxConcurrentDistortionTracks = ov.MaxConcurrentDistortionTracks;

            return b;
        }
    }

    public sealed class FxContext {
        public static readonly FxPalette NeutralPalette = new FxPalette(
            "Neutral",
            Color.white,
            Color.white,
            Color.black,
            Color.black,
            Color.white,
            Color.white,
            Color.white,
            1f);

        public uint Seed { get; }
        public FxRng Rng { get; }
        public bool HasPalette { get; }
        public FxPalette Palette { get; }
        public float Scale { get; }
        public bool IsPreview { get; }
        public float IntensityMultiplier { get; }
        public Vector3 StartPoint { get; }
        public Vector3 EndPoint { get; }
        public bool HasExplicitEndpoints { get; }

        public FxContext(
            uint seed = 1337u,
            FxPalette? palette = null,
            float scale = 1f,
            bool isPreview = false,
            float intensityMultiplier = 1f,
            Vector3? startPoint = null,
            Vector3? endPoint = null) {
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) {
                throw new FxStudioBuildException($"FxContext scale must be finite and positive, got {scale}.");
            }

            if (float.IsNaN(intensityMultiplier) || float.IsInfinity(intensityMultiplier) || intensityMultiplier <= 0f) {
                throw new FxStudioBuildException(
                    $"FxContext intensityMultiplier must be finite and positive, got {intensityMultiplier}.");
            }

            Seed = seed == 0u ? 1u : seed;
            Rng = new FxRng(Seed);
            HasPalette = palette.HasValue;
            Palette = palette ?? NeutralPalette;
            Scale = scale;
            IsPreview = isPreview;
            IntensityMultiplier = intensityMultiplier;
            HasExplicitEndpoints = startPoint.HasValue && endPoint.HasValue;
            StartPoint = startPoint ?? Vector3.zero;
            EndPoint = endPoint ?? new Vector3(0f, 0f, 2.5f);
        }

        public FxContext WithPalette(FxPalette? overridePalette) {
            return new FxContext(
                Seed,
                overridePalette,
                Scale,
                IsPreview,
                IntensityMultiplier,
                HasExplicitEndpoints ? StartPoint : (Vector3?)null,
                HasExplicitEndpoints ? EndPoint : (Vector3?)null);
        }

        public FxContext WithEndpoints(Vector3 startPoint, Vector3 endPoint) {
            return new FxContext(
                Seed,
                HasPalette ? Palette : (FxPalette?)null,
                Scale,
                IsPreview,
                IntensityMultiplier,
                startPoint,
                endPoint);
        }
    }

    public interface IFxDefinition {
        FxMeta Meta { get; }
        FxExecutionMode ExecutionMode { get; }
        FxPalette? DefaultPalette { get; }
        void Build(FxBlueprint bp, FxContext ctx);
    }

    public interface IPureFx : IFxDefinition {
        void EvaluatePure(FxPureEvalState state);
    }

    public interface ISimulatedFx : IFxDefinition {
    }

    public interface IFxScriptedFx {
        void EvaluateScript(FxScriptContext ctx);
    }

    public abstract class FxDefinitionBase : IFxDefinition {
        public abstract FxMeta Meta { get; }
        public virtual FxExecutionMode ExecutionMode => this is IPureFx ? FxExecutionMode.Pure : FxExecutionMode.Simulated;
        public virtual FxPalette? DefaultPalette => null;
        public abstract void Build(FxBlueprint bp, FxContext ctx);
    }

    public sealed class FxPureEvalState {
        public float ElapsedSeconds { get; internal set; }
        public float NormalizedTime { get; internal set; }
        public float Duration { get; internal set; }
        public float Scale { get; internal set; }
        public bool HasPalette { get; internal set; }
        public FxPalette Palette { get; internal set; }
    }

    public sealed class FxStudioBuildException : Exception {
        public string TrackName { get; }
        public string TrackKind { get; }
        public string BuildStep { get; }

        public FxStudioBuildException(string message) : base(message) {
        }

        public FxStudioBuildException(string message, Exception innerException) : base(message, innerException) {
        }

        public FxStudioBuildException(
            string message,
            string trackName,
            string trackKind,
            string buildStep,
            Exception innerException = null)
            : base(message, innerException) {
            TrackName = trackName;
            TrackKind = trackKind;
            BuildStep = buildStep;
        }
    }
}
