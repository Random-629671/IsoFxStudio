using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Editor.Mcp;
using FxStudio.Editor.Staging;
using FxStudio.Shapes;
using UnityEngine;

namespace FxStudio.Editor.Auditor {
    public sealed class SimAuditOptions {
        public float SampleRateHz = 60f;
        public uint Seed = 1234u;
        public int OverdrawResolution = 128;
        public float MaxScreenOcclusionRatio = 0.65f;
        public float MaxSustainedCameraOcclusionSeconds = 0.40f;
        public float MinScreenVisibilityRatio = 0.004f;
        public float MinBoundsRadiusRatio = 0.30f;
        public float FloorClippingThresholdY = -0.05f;
        public float MaxAllowedSubGroundFraction = 0.10f;
        public float LoopSeamBoundsTolerance = 0.35f;
        public int LoopSeamMinParticleTolerance = 3;
        public float LoopSeamCurveTolerance = 0.15f;
        public float AbruptPopAlphaThreshold = 0.25f;
        public float AbruptPopSteepDropDelta = 0.50f;
        public float AbruptPopSteepDropWindowSeconds = 0.04f;
        public float DecalZFightMinBiasDelta = 0.003f;
        public float MinChromaticSaturation = 0.22f;
        public float MaxBlowoutWhiteRatio = 0.42f;
        public float MinDaylightContrastDelta = 0.08f;
        public float MaxAoeCentroidOffsetRatio = 0.30f;
        public float MinAoeQuadrantSymmetryRatio = 0.35f;
        public bool MeasurePerTrackSaturation = true;

        public static SimAuditOptions Default => new SimAuditOptions();
    }

    public static partial class IsoFxSimAuditor {
        private const float BoundsMismatchMaxRatio = 2.2f;
        private const float BoundsMismatchMinRatio = 0.3f;

        private struct ParticleOutlierTracker {
            public int Count;
            public float FarthestDist;
            public Vector3 FarthestPos;
            public float FarthestTime;
            public string TrackName;
            public int FarthestEmitterIndex;
        }

        internal readonly struct TrackContribution {
            public string Tag { get; }
            public string Name { get; }
            public string SourceLocation { get; }
            public float Score { get; }
            public string FormattedValue { get; }

            public TrackContribution(
                string tag,
                string name,
                string sourceLocation,
                float score,
                string formattedValue) {
                Tag = tag ?? string.Empty;
                Name = name ?? string.Empty;
                SourceLocation = sourceLocation ?? string.Empty;
                Score = score;
                FormattedValue = formattedValue ?? string.Empty;
            }
        }

        internal enum ContributorRankingMode {
            Overdraw = 0,
            Blowout = 1
        }

        private static ParticleSystem.Particle[] s_particleScratch = new ParticleSystem.Particle[512];

        public static FxAuditReport Audit(
            IFxDefinition definition,
            SimAuditOptions options = null,
            IsoStagingRig existingRig = null,
            FxAuditReport targetReport = null,
            FxAuditProfile profile = FxAuditProfile.PreviewPreference) {
            return AuditInternal(
                definition,
                options,
                existingRig,
                targetReport,
                customAssetsFromDisk: null,
                sourceFiles: null,
                profile: profile);
        }

        internal static FxAuditReport AuditInternal(
            IFxDefinition definition,
            SimAuditOptions options,
            IsoStagingRig existingRig,
            FxAuditReport targetReport,
            FxCustomAssetsStatus customAssetsFromDisk,
            List<string> sourceFiles,
            FxAuditProfile profile = FxAuditProfile.PreviewPreference) {
            FxAuditReport report = targetReport ?? new FxAuditReport { Passed = true };
            if (definition == null) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_NULL_DEFINITION",
                    FormatCriticIssueMessage(string.Empty, string.Empty, string.Empty, "Definition=null", "non-null IFxDefinition", "Pass a valid IFxDefinition instance to IsoFxSimAuditor.Audit."),
                    fixHint: "Pass a valid IFxDefinition instance to IsoFxSimAuditor.Audit.");
                PopulateEarlyStatusSnapshot(report, null, customAssetsFromDisk, sourceFiles);
                return report;
            }

            options ??= SimAuditOptions.Default;
            FxMeta meta = definition.Meta;
            report.FxId = meta.Id;

            FxMetricsBudget budget = FxMetricsBudget.Resolve(in meta);
            bool isAdvisoryBudget = FxMetricsBudget.IsAdvisoryBudgetTier(meta.BudgetTier);
            float minFloorAllowedY = Mathf.Min(budget.MinFloorY, options.FloorClippingThresholdY);
            uint buildSeed = options.Seed == 0u ? 1234u : options.Seed;

            FxBlueprint precheckBp;
            try {
                var buildContext = new FxContext(buildSeed, definition.DefaultPalette, scale: 1f, isPreview: true);
                precheckBp = FxBlueprintCompiler.BuildBlueprint(definition, buildContext);
            } catch (FxStudioBuildException bEx) {
                TrackSourceMap errMap = !string.IsNullOrEmpty(bEx.TrackName)
                    ? FxTrackSourceLocator.LocateForDefinition(definition)
                    : null;
                TrackSourceOrigin errOrigin = errMap != null ? errMap.FindOrigin(bEx.TrackName) : null;
                string errLoc = errOrigin != null ? errOrigin.SourceLocation : string.Empty;
                int errLine = errOrigin != null ? errOrigin.StartLine : 0;
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_COMPILE_FAILED",
                    FormatCriticIssueMessage(string.Empty, bEx.TrackName, errLoc, bEx.Message, "valid FX blueprint", "Fix the reported FxStudioBuildException at the indicated track and rebuild."),
                    filePath: errLoc,
                    line: errLine,
                    trackName: bEx.TrackName ?? string.Empty,
                    fixHint: "Fix the reported FxStudioBuildException at the indicated track and rebuild.");
                PopulateEarlyStatusSnapshot(report, definition, customAssetsFromDisk, sourceFiles);
                return report;
            } catch (Exception ex) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_COMPILE_FAILED",
                    FormatCriticIssueMessage(string.Empty, meta.Id, string.Empty, ex.Message, "valid FX blueprint", "Fix the exception thrown during BuildBlueprint and rebuild."),
                    fixHint: "Fix the exception thrown during BuildBlueprint and rebuild.");
                PopulateEarlyStatusSnapshot(report, definition, customAssetsFromDisk, sourceFiles);
                return report;
            }

            bool runtimeCompiledOk;
            FxBlueprint runtimeBp;
            bool runtimeHasBounds;
            Bounds runtimeBounds;
            EvaluateRuntimeBranch(
                definition,
                buildSeed,
                report,
                out runtimeCompiledOk,
                out runtimeBp,
                out runtimeHasBounds,
                out runtimeBounds);

            report.Metrics.RuntimeBranchCompiledOk = runtimeCompiledOk;

            bool runOptionalChecks = FxAuditPreferences.ShouldRunOptionalChecks(profile);
            var shapeStatuses = new List<FxShape2DStatus>(precheckBp.CustomShapes2D.Count);
            var meshStatuses = new List<FxMesh3DStatus>(precheckBp.CustomMeshes3D.Count);
            bool hasCustomAssetFailure = CheckCustomShapesAndMeshes(precheckBp, budget, report, shapeStatuses, meshStatuses);

            TrackSourceMap sourceMap = FxTrackSourceLocator.LocateForDefinition(definition);

            bool ownsRig = existingRig == null;
            IsoStagingRig rig = existingRig;
            bool prevShowcaseCameraDynamics = false;
            bool capturedShowcaseFlag = false;

            try {
                if (rig == null) {
                    rig = new IsoStagingRig();
                }

                prevShowcaseCameraDynamics = rig.EnableShowcaseCameraDynamics;
                capturedShowcaseFlag = true;
                rig.EnableShowcaseCameraDynamics = false;

                FxCompiledInstance instance;
                try {
                    instance = rig.MountDefinition(definition, buildSeed, definition.DefaultPalette, scale: 1f);
                } catch (FxStudioBuildException bEx) {
                    if (!hasCustomAssetFailure) {
                        TrackSourceOrigin errOrigin = !string.IsNullOrEmpty(bEx.TrackName)
                            ? sourceMap.FindOrigin(bEx.TrackName)
                            : null;
                        string errLoc = errOrigin != null ? errOrigin.SourceLocation : string.Empty;
                        int errLine = errOrigin != null ? errOrigin.StartLine : 0;
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_SIM_COMPILE_FAILED",
                            FormatCriticIssueMessage(string.Empty, bEx.TrackName, errLoc, bEx.Message, "compilable FX instance", "Fix the build failure on the reported track and re-run audit."),
                            filePath: errLoc,
                            line: errLine,
                            trackName: bEx.TrackName ?? string.Empty,
                            fixHint: "Fix the build failure on the reported track and re-run audit.");
                    }

                    PopulateEarlyStatusSnapshot(
                        report,
                        definition,
                        customAssetsFromDisk,
                        sourceFiles,
                        precheckBp,
                        shapeStatuses,
                        meshStatuses,
                        runtimeCompiledOk,
                        runtimeBp);
                    return report;
                } catch (Exception ex) {
                    if (!hasCustomAssetFailure) {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_SIM_COMPILE_FAILED",
                            FormatCriticIssueMessage(string.Empty, meta.Id, string.Empty, ex.Message, "compilable FX instance", "Fix the exception thrown during MountDefinition and re-run audit."),
                            fixHint: "Fix the exception thrown during MountDefinition and re-run audit.");
                    }

                    PopulateEarlyStatusSnapshot(
                        report,
                        definition,
                        customAssetsFromDisk,
                        sourceFiles,
                        precheckBp,
                        shapeStatuses,
                        meshStatuses,
                        runtimeCompiledOk,
                        runtimeBp);
                    return report;
                }

                FxBlueprint bp = instance.Blueprint;
                HashSet<string> buriedBaseMeshNames = BuildBuriedBaseCustomMeshNames(bp);
                int emitterCount = instance.CompiledEmitters.Count;
                int drawCalls = emitterCount +
                                instance.CompiledDecals.Count +
                                instance.CompiledSlashes.Count +
                                instance.CompiledTrails.Count +
                                instance.CompiledRibbonTrails.Count +
                                instance.CompiledShields.Count +
                                instance.CompiledBeams.Count +
                                instance.CompiledMeshes3D.Count +
                                instance.CompiledMeshArrays.Count +
                                instance.CompiledBoundMeshShells.Count +
                                instance.CompiledOuterShells.Count +
                                instance.CompiledGpuFields.Count;

                float effectiveTotalDur = Mathf.Max(0.05f, instance.EffectiveTotalDuration);
                ActCueSpec activeCue = bp.ActCues.Count > 0 ? bp.ActCues[0] : null;
                float hitStopTotal = (!meta.IsLooping && activeCue != null)
                    ? Mathf.Max(0f, activeCue.GetTotalHitStopDuration())
                    : 0f;
                float maxActEnd = 0f;
                if (!meta.IsLooping) {
                    for (int i = 0; i < bp.ActCues.Count; i++) {
                        ActCueSpec cue = bp.ActCues[i];
                        if (cue == null) {
                            continue;
                        }

                        float cueEnd = cue.GetTotalTimelineEndTime();
                        if (cueEnd > maxActEnd) {
                            maxActEnd = cueEnd;
                        }
                    }
                }

                float scanWallDuration = meta.IsLooping
                    ? Mathf.Max(0.05f, meta.Duration)
                    : Mathf.Max(effectiveTotalDur + hitStopTotal, maxActEnd);

                report.Metrics.Duration = meta.Duration;
                report.Metrics.EffectiveTotalDuration = effectiveTotalDur;
                report.Metrics.IsLooping = meta.IsLooping;
                report.Metrics.EmitterCount = emitterCount;
                report.Metrics.EstimatedDrawCalls = drawCalls;

                if (runOptionalChecks) {
                    if (emitterCount > budget.MaxEmitters) {
                        FxAuditSeverity emitterSev = (isAdvisoryBudget || emitterCount <= budget.MaxEmitters * 1.5f)
                            ? FxAuditSeverity.Info
                            : FxAuditSeverity.Warning;
                        string emitterFix = "Merge compatible emitters, switch secondary swarms to AddGpuField, or raise Meta.BudgetTier.";
                        report.AddIssue(
                            emitterSev,
                            "FX_SIM_EMITTER_BUDGET",
                            FormatCriticIssueMessage("GLOBAL", meta.Id, string.Empty, $"Emitters={emitterCount}", $"Limit<={budget.MaxEmitters} ({meta.BudgetTier})", emitterFix),
                            fixHint: emitterFix);
                    }

                    if (drawCalls > budget.MaxDrawCalls) {
                        FxAuditSeverity drawCallSev = (isAdvisoryBudget || drawCalls <= budget.MaxDrawCalls * 1.5f)
                            ? FxAuditSeverity.Info
                            : FxAuditSeverity.Warning;
                        string drawFix = "Consolidate layers into AddMeshArray / AddGpuField / shader bundles or raise Meta.BudgetTier.";
                        report.AddIssue(
                            drawCallSev,
                            "FX_SIM_DRAWCALL_BUDGET",
                            FormatCriticIssueMessage("GLOBAL", meta.Id, string.Empty, $"DrawCalls={drawCalls}", $"Limit<={budget.MaxDrawCalls} ({meta.BudgetTier})", drawFix),
                            fixHint: drawFix);
                    }

                    CheckDistortionBudget(bp, budget, report);
                }

                float simCameraDistance = rig.Profile.DefaultCameraDistance;
                if (rig.Profile.DefaultFramingMode == FxCameraFramingMode.AutoFitBounds) {
                    Quaternion isoRot = rig.ResolvePerspectiveRotation(StagePerspective.TopDownIso);
                    rig.ComputeAutoFitCamera(
                        isoRot,
                        isOrthographic: false,
                        aspectRatio: 1f,
                        out _,
                        out simCameraDistance,
                        out _,
                        seed: buildSeed,
                        enableActPlayback: true,
                        includeDummyRig: true);
                }

                float sampleHz = Mathf.Clamp(options.SampleRateHz, 30f, 120f);
                int steps = Mathf.Max(2, Mathf.CeilToInt(scanWallDuration * sampleHz));
                float stepDt = scanWallDuration / steps;

                var driver = new FxTimeDriver();
                var snapStart = new FxFrameSnapshot();
                var snapCurrent = new FxFrameSnapshot();
                var snapPreEnd = new FxFrameSnapshot();
                var snapEnd = new FxFrameSnapshot();
                var energySamples = new List<EnergySample>(steps + 1);
                var continuityRecorder = new ContinuityRecorder(instance, sourceMap, scanWallDuration, options.DecalZFightMinBiasDelta);
                var stepWallTimes = new List<float>(steps + 1);
                var stepHasVisible = new List<bool>(steps + 1);

                int peakAliveParticles = 0;
                float peakParticleTime = 0f;
                float minGeometryY = float.PositiveInfinity;
                float maxGeometryY = float.NegativeInfinity;
                float maxBoundsRadius = 0f;

                bool hasSweptBounds = false;
                Vector3 sweptMin = Vector3.zero;
                Vector3 sweptMax = Vector3.zero;

                int totalCheckedParticles = 0;
                int subGroundParticles = 0;
                float maxSubGroundVolumeRatio = 0f;
                float worstClipTime = 0f;
                string worstClipTrackName = string.Empty;
                string worstClipTrackTag = string.Empty;
                bool worstClipIsGpuClippedAboveFloor = false;
                float nonGpuMinY = float.PositiveInfinity;
                float nonGpuClipTime = 0f;
                string nonGpuClipTrackName = string.Empty;
                string nonGpuClipTrackTag = string.Empty;

                var emitterFloorAllowedYs = new float[emitterCount];
                var emitterSoftFloorClips = new bool[emitterCount];
                string ownerTypeName = bp.OwnerDefinitionTypeName;
                for (int e = 0; e < emitterCount; e++) {
                    EmitterSpec es = instance.CompiledEmitters[e].Spec;
                    float allowedY = minFloorAllowedY;
                    bool isSoftFloorClip = false;
                    if (es != null &&
                        FxCustomShaderGenerator.TryResolveSnippetFloorClipInfo(
                            ownerTypeName,
                            es.CustomShaderName,
                            out _,
                            out isSoftFloorClip,
                            out float fadeMeters) &&
                        isSoftFloorClip) {
                        allowedY = Mathf.Min(minFloorAllowedY, -Mathf.Max(fadeMeters, 0.25f));
                    }

                    emitterFloorAllowedYs[e] = allowedY;
                    emitterSoftFloorClips[e] = isSoftFloorClip;
                }

                Vector3 rootPos = instance.RootTransform.position;
                Vector2 rootOriginXZ = new Vector2(rootPos.x, rootPos.z);
                float outlierDistLimit = Mathf.Max(meta.BoundsHintRadius * 2.5f, 6.5f);
                float outlierHeightLimit = Mathf.Max(budget.MaxHeightY * 2.0f, 10.0f);
                var outlierTracker = default(ParticleOutlierTracker);

                float effFxT0 = rig.EvaluateActRigForAudit(0f, activeCue);
                driver.EvaluateAtTime(instance, buildSeed, effFxT0, snapStart, rig.PreviewSubstepCallback);
                rig.SetCameraPerspective(StagePerspective.TopDownIso, simCameraDistance, rig.ActRig.CurrentCameraShakeOffset);

                if (runOptionalChecks) {
                    float actorHeightRatio = rig.ComputeProjectedActorHeightRatio(rig.StageCamera);
                    if (actorHeightRatio > 0f && actorHeightRatio < 0.15f) {
                        string actorFix = FormattableString.Invariant($"Tighten Meta.BoundsHintRadius or set PreviewFraming=CombatCloseup (cameraDist={simCameraDistance:0.0}m).");
                        report.AddIssue(
                            FxAuditSeverity.Info,
                            "FX_SIM_FRAMING_ACTOR_TOO_SMALL",
                            FormatCriticIssueMessage("GLOBAL", meta.Id, string.Empty, FormattableString.Invariant($"ActorHeightRatio={actorHeightRatio * 100f:0.0}%"), "Limit>=15.0%", actorFix),
                            timestamp: 0f,
                            fixHint: actorFix);
                    }
                }

                bool needEnergySamples = runOptionalChecks || bp.ActCues.Count > 0;
                if (needEnergySamples) {
                    energySamples.Add(ComputeEnergySample(instance, effFxT0));
                }

                AccumulateStepMetrics(
                    instance,
                    buriedBaseMeshNames,
                    snapStart,
                    effFxT0,
                    rootOriginXZ,
                    rootPos.y,
                    minFloorAllowedY,
                    emitterFloorAllowedYs,
                    emitterSoftFloorClips,
                    outlierDistLimit,
                    outlierHeightLimit,
                    ref outlierTracker,
                    ref peakAliveParticles,
                    ref peakParticleTime,
                    ref minGeometryY,
                    ref maxGeometryY,
                    ref maxBoundsRadius,
                    ref hasSweptBounds,
                    ref sweptMin,
                    ref sweptMax,
                    ref totalCheckedParticles,
                    ref subGroundParticles,
                    ref maxSubGroundVolumeRatio,
                    ref worstClipTime,
                    ref worstClipTrackName,
                    ref worstClipTrackTag,
                    ref worstClipIsGpuClippedAboveFloor,
                    ref nonGpuMinY,
                    ref nonGpuClipTime,
                    ref nonGpuClipTrackName,
                    ref nonGpuClipTrackTag);
                bool anyVis0 = continuityRecorder.RecordSample(
                    rig,
                    instance,
                    0f,
                    effFxT0,
                    stepIndex: 0,
                    ref hasSweptBounds,
                    ref sweptMin,
                    ref sweptMax);
                stepWallTimes.Add(0f);
                stepHasVisible.Add(anyVis0 || snapStart.AliveParticleCount > 0 || snapStart.HasValidBounds);

                float prevEffFxT = effFxT0;
                for (int s = 1; s <= steps; s++) {
                    float wallT = s * stepDt;
                    float effFxT = rig.EvaluateActRigForAudit(wallT, activeCue);
                    float deltaFx = effFxT - prevEffFxT;

                    if (deltaFx > 1e-6f) {
                        driver.StepIncremental(instance, deltaFx, prevEffFxT, rig.PreviewSubstepCallback);
                    } else {
                        float evalDur = Mathf.Max(0.01f, instance.EffectiveDuration);
                        float norm = meta.IsLooping
                            ? Mathf.Repeat(Mathf.Max(0f, effFxT), evalDur) / evalDur
                            : Mathf.Clamp01(effFxT / evalDur);
                        rig.SyncSocketsAndBeamsForAudit();
                        rig.ApplyPreviewMotionAtTime(effFxT);
                        instance.EvaluateNonParticleTracks(effFxT, norm);
                    }

                    prevEffFxT = effFxT;
                    rig.SetCameraPerspective(StagePerspective.TopDownIso, simCameraDistance, rig.ActRig.CurrentCameraShakeOffset);

                    FxFrameSnapshot targetSnap = s == steps
                        ? snapEnd
                        : (s == steps - 1 ? snapPreEnd : snapCurrent);

                    FxTimeDriver.CollectSnapshot(instance, effFxT, targetSnap);
                    if (needEnergySamples) {
                        energySamples.Add(ComputeEnergySample(instance, effFxT));
                    }

                    AccumulateStepMetrics(
                        instance,
                        buriedBaseMeshNames,
                        targetSnap,
                        effFxT,
                        rootOriginXZ,
                        rootPos.y,
                        minFloorAllowedY,
                        emitterFloorAllowedYs,
                        emitterSoftFloorClips,
                        outlierDistLimit,
                        outlierHeightLimit,
                        ref outlierTracker,
                        ref peakAliveParticles,
                        ref peakParticleTime,
                        ref minGeometryY,
                        ref maxGeometryY,
                        ref maxBoundsRadius,
                        ref hasSweptBounds,
                        ref sweptMin,
                        ref sweptMax,
                        ref totalCheckedParticles,
                        ref subGroundParticles,
                        ref maxSubGroundVolumeRatio,
                        ref worstClipTime,
                        ref worstClipTrackName,
                        ref worstClipTrackTag,
                        ref worstClipIsGpuClippedAboveFloor,
                        ref nonGpuMinY,
                        ref nonGpuClipTime,
                        ref nonGpuClipTrackName,
                        ref nonGpuClipTrackTag);
                    bool anyVis = continuityRecorder.RecordSample(
                        rig,
                        instance,
                        wallT,
                        effFxT,
                        stepIndex: s,
                        ref hasSweptBounds,
                        ref sweptMin,
                        ref sweptMax);
                    stepWallTimes.Add(wallT);
                    stepHasVisible.Add(anyVis || targetSnap.AliveParticleCount > 0 || targetSnap.HasValidBounds);
                }

                if (float.IsPositiveInfinity(minGeometryY)) {
                    minGeometryY = 0f;
                }

                if (float.IsNegativeInfinity(maxGeometryY)) {
                    maxGeometryY = 0f;
                }

                report.Metrics.PeakAliveParticles = peakAliveParticles;
                report.Metrics.MinY = minGeometryY;
                report.Metrics.MaxY = maxGeometryY;
                report.Metrics.BoundsRadius = maxBoundsRadius;

                if (peakAliveParticles > budget.MaxAliveParticles) {
                    FxAuditSeverity particleSev;
                    if (isAdvisoryBudget || peakAliveParticles <= budget.MaxAliveParticles * 1.5f) {
                        particleSev = FxAuditSeverity.Info;
                    } else if (peakAliveParticles <= budget.MaxAliveParticles * 3) {
                        particleSev = FxAuditSeverity.Warning;
                    } else {
                        particleSev = FxAuditSeverity.Error;
                    }

                    if (runOptionalChecks || particleSev == FxAuditSeverity.Error) {
                        List<TrackContribution> topEmitters = CollectTopParticleContributors(continuityRecorder, maxCount: 2);
                        string topSummary = FormatTopContributors(topEmitters);
                        string particleFix = string.IsNullOrEmpty(topSummary)
                            ? "Reduce BurstCount/RateOverTime, shorten particle lifetimes, move swarms to AddGpuField, or raise Meta.BudgetTier."
                            : $"Reduce BurstCount/RateOverTime or move top emitters to AddGpuField ({topSummary}).";
                        string metricStr = string.IsNullOrEmpty(topSummary)
                            ? $"PeakAliveParticles={peakAliveParticles}"
                            : $"PeakAliveParticles={peakAliveParticles} ({topSummary})";

                        report.AddIssue(
                            particleSev,
                            "FX_SIM_PARTICLE_BUDGET",
                            FormatCriticIssueMessage("GLOBAL", meta.Id, string.Empty, metricStr, $"Limit<={budget.MaxAliveParticles} ({meta.BudgetTier})", particleFix),
                            timestamp: peakParticleTime,
                            fixHint: particleFix);
                    }
                }

                float subGroundParticleRatio = totalCheckedParticles > 0
                    ? subGroundParticles / (float)totalCheckedParticles
                    : 0f;
                bool hasSubGroundClip =
                    subGroundParticleRatio > options.MaxAllowedSubGroundFraction ||
                    maxSubGroundVolumeRatio > options.MaxAllowedSubGroundFraction;

                if (hasSubGroundClip) {
                    bool hasNonGpuSevereClip =
                        nonGpuMinY < -0.45f ||
                        subGroundParticleRatio >= 0.50f ||
                        maxSubGroundVolumeRatio >= 0.50f;

                    FxAuditSeverity sev;
                    string reportTrackName = worstClipTrackName;
                    string reportTrackTag = worstClipTrackTag;
                    float reportClipTime = worstClipTime;

                    if (hasNonGpuSevereClip) {
                        sev = FxAuditSeverity.Error;
                        if (nonGpuMinY < -0.45f && !string.IsNullOrEmpty(nonGpuClipTrackName)) {
                            reportTrackName = nonGpuClipTrackName;
                            reportTrackTag = nonGpuClipTrackTag;
                            reportClipTime = nonGpuClipTime;
                        }
                    } else if (worstClipIsGpuClippedAboveFloor && subGroundParticleRatio <= options.MaxAllowedSubGroundFraction) {
                        sev = FxAuditSeverity.Info;
                    } else {
                        sev = FxAuditSeverity.Info;
                    }

                    if (runOptionalChecks || sev == FxAuditSeverity.Error) {
                        ResolveSourceLocationAndLine(sourceMap, reportTrackName, reportTrackTag, out string clipLoc, out int clipLine);
                        string clipFix = "Raise LocalOffset.y above floor plane, enable FloorBounce/AllowSubGround (emitters), use @FloorClip Soft, or author .BuryBase(...) on grounded CustomMesh3D.";
                        report.AddIssue(
                            sev,
                            "FX_SIM_FLOOR_CLIPPING",
                            FormatCriticIssueMessage(
                                reportTrackTag,
                                reportTrackName,
                                clipLoc,
                                $"MinY={minGeometryY:0.00}m, SubGroundParticles={subGroundParticleRatio * 100f:0.0}%, SubGroundMeshVol={maxSubGroundVolumeRatio * 100f:0.0}%",
                                $"MinY>={minFloorAllowedY:0.00}m, SubGround<={options.MaxAllowedSubGroundFraction * 100f:0.0}%",
                                clipFix),
                            filePath: clipLoc,
                            line: clipLine,
                            trackName: reportTrackName,
                            trackTag: reportTrackTag,
                            timestamp: reportClipTime,
                            fixHint: clipFix);
                    }
                }

                if (runOptionalChecks && maxGeometryY > budget.MaxHeightY) {
                    FxAuditSeverity heightSev = (isAdvisoryBudget || maxGeometryY <= budget.MaxHeightY * 1.5f)
                        ? FxAuditSeverity.Info
                        : FxAuditSeverity.Warning;
                    string heightFix = "Reduce vertical velocity/scale or raise Meta.BudgetTier / BudgetOverrides.MaxHeightY.";
                    report.AddIssue(
                        heightSev,
                        "FX_SIM_HEIGHT_OCCLUSION",
                        FormatCriticIssueMessage("GLOBAL", meta.Id, string.Empty, $"MaxY={maxGeometryY:0.00}m", $"Limit<={budget.MaxHeightY:0.00}m ({meta.BudgetTier})", heightFix),
                        fixHint: heightFix);
                }

                if (runOptionalChecks && outlierTracker.Count > 0) {
                    string outlierTag = $"E{outlierTracker.FarthestEmitterIndex + 1}";
                    ResolveSourceLocationAndLine(sourceMap, outlierTracker.TrackName, outlierTag, out string outlierLoc, out int outlierLine);
                    Vector3 p = outlierTracker.FarthestPos;
                    string outlierFix = "Clamp emitter Speed, Lifetime, or Drag/Gravity so particles stay inside the expected FX bounds.";
                    report.AddIssue(
                        FxAuditSeverity.Info,
                        "FX_SIM_PARTICLE_OUTLIER",
                        FormatCriticIssueMessage(
                            outlierTag,
                            outlierTracker.TrackName,
                            outlierLoc,
                            $"OutlierCount={outlierTracker.Count}, FarthestDist={outlierTracker.FarthestDist:0.00}m at ({p.x:0.00},{p.y:0.00},{p.z:0.00})",
                            $"DistLimit<={outlierDistLimit:0.0}m, HeightLimit<={outlierHeightLimit:0.0}m",
                            outlierFix),
                        filePath: outlierLoc,
                        line: outlierLine,
                        trackName: outlierTracker.TrackName ?? string.Empty,
                        trackTag: outlierTag,
                        timestamp: outlierTracker.FarthestTime,
                        fixHint: outlierFix);
                }

                if (runOptionalChecks && meta.BoundsHintRadius > 0f) {
                    float minAllowedRadius = BoundsMismatchMinRatio * meta.BoundsHintRadius;
                    float maxAllowedRadius = BoundsMismatchMaxRatio * meta.BoundsHintRadius;
                    if (maxBoundsRadius > maxAllowedRadius || maxBoundsRadius < minAllowedRadius) {
                        bool tooLarge = maxBoundsRadius > maxAllowedRadius;
                        List<TrackContribution> topRadiusTracks = CollectTopRadialBoundsContributors(continuityRecorder, maxCount: 2);
                        string topSummary = FormatTopContributors(topRadiusTracks);
                        string boundsFix = tooLarge
                            ? $"Tighten track radii/velocities or raise Meta.BoundsHintRadius to ~{maxBoundsRadius:0.00}m{(string.IsNullOrEmpty(topSummary) ? string.Empty : $" ({topSummary})")}."
                            : $"Increase track scale/emission radius or lower Meta.BoundsHintRadius to ~{Mathf.Max(0.25f, maxBoundsRadius):0.00}m so framing matches actual extent.";
                        string primaryTag = topRadiusTracks.Count > 0 ? topRadiusTracks[0].Tag : "GLOBAL";
                        string primaryName = topRadiusTracks.Count > 0 ? topRadiusTracks[0].Name : meta.Id;
                        string primaryLoc = topRadiusTracks.Count > 0 ? topRadiusTracks[0].SourceLocation : string.Empty;
                        int primaryLine = 0;
                        if (topRadiusTracks.Count > 0) {
                            ResolveSourceLocationAndLine(sourceMap, primaryName, primaryTag, out primaryLoc, out primaryLine);
                        }

                        string metricStr = string.IsNullOrEmpty(topSummary)
                            ? $"ActualRadius={maxBoundsRadius:0.00}m ({maxBoundsRadius / meta.BoundsHintRadius:0.00}x)"
                            : $"ActualRadius={maxBoundsRadius:0.00}m ({maxBoundsRadius / meta.BoundsHintRadius:0.00}x; {topSummary})";

                        report.AddIssue(
                            FxAuditSeverity.Warning,
                            "FX_SIM_BOUNDS_MISMATCH",
                            FormatCriticIssueMessage(
                                primaryTag,
                                primaryName,
                                primaryLoc,
                                metricStr,
                                $"BoundsHintRadius={meta.BoundsHintRadius:0.00}m [Range {minAllowedRadius:0.00}m..{maxAllowedRadius:0.00}m]",
                                boundsFix),
                            filePath: primaryLoc,
                            line: primaryLine,
                            trackName: topRadiusTracks.Count > 0 ? primaryName : string.Empty,
                            trackTag: topRadiusTracks.Count > 0 ? primaryTag : string.Empty,
                            fixHint: boundsFix);
                    }
                }

                if (meta.IsLooping) {
                    CheckLoopSeam(instance, bp, snapStart, snapPreEnd, snapEnd, options, report);
                }

                List<FxActStatus> actStatuses = CheckHitSyncAndTiming(
                    rig,
                    instance,
                    bp,
                    driver,
                    buildSeed,
                    sourceMap,
                    energySamples,
                    runOptionalChecks,
                    report);

                if (runOptionalChecks) {
                    CheckDecalPopAndTrailSync(bp, meta, report);
                    CheckDoubleAnchorHeightOffset(bp, report);
                    CheckContinuity60Hz(continuityRecorder, instance, bp, options, report);
                }

                MeasureOverdrawAcrossKeyframes(
                    rig,
                    instance,
                    bp,
                    driver,
                    options,
                    buildSeed,
                    meta,
                    budget,
                    sourceMap,
                    peakParticleTime,
                    runOptionalChecks,
                    report);

                bool aoeEvaluated = false;
                if (runOptionalChecks) {
                    CheckDeadAndFrozenTracks(continuityRecorder, instance, bp, sourceMap, report);

                    CheckMultiLightingColorAndContrast(
                        rig,
                        instance,
                        bp,
                        driver,
                        options,
                        buildSeed,
                        sourceMap,
                        energySamples,
                        peakParticleTime,
                        report);

                    aoeEvaluated = CheckGroundAoeFootprintSymmetry(
                        rig,
                        bp,
                        driver,
                        options,
                        buildSeed,
                        meta,
                        maxBoundsRadius,
                        peakParticleTime,
                        report);
                }

                List<float> deadFrameTimestamps = CollectDeadFramesAndReport(
                    meta,
                    stepWallTimes,
                    stepHasVisible,
                    runOptionalChecks,
                    report);

                BuildTrackLifecyclesAndAttachHints(
                    rig,
                    instance,
                    driver,
                    continuityRecorder,
                    sourceMap,
                    options,
                    buildSeed,
                    runOptionalChecks,
                    report);

                if (runOptionalChecks) {
                    CheckDeadAir(meta, effectiveTotalDur, report);
                }

                PopulateFullStatusSnapshot(
                    report,
                    definition,
                    bp,
                    instance,
                    budget,
                    customAssetsFromDisk,
                    shapeStatuses,
                    meshStatuses,
                    sourceFiles,
                    continuityRecorder,
                    actStatuses,
                    hasSweptBounds,
                    sweptMin,
                    sweptMax,
                    simCameraDistance,
                    options.MinScreenVisibilityRatio,
                    deadFrameTimestamps,
                    aoeEvaluated,
                    runtimeCompiledOk,
                    runtimeBp,
                    runtimeHasBounds,
                    runtimeBounds);
            } finally {
                if (capturedShowcaseFlag && rig != null) {
                    rig.EnableShowcaseCameraDynamics = prevShowcaseCameraDynamics;
                }

                if (ownsRig && rig != null) {
                    rig.Dispose();
                }
            }

            return report;
        }

        internal static string FormatCriticIssueMessage(
            string trackTag,
            string trackName,
            string sourceLocation,
            string metricSummary,
            string limitSummary,
            string fixAction) {
            string label;
            if (!string.IsNullOrEmpty(trackTag) && !string.IsNullOrEmpty(trackName)) {
                label = $"{trackTag} '{trackName}'";
            } else if (!string.IsNullOrEmpty(trackTag)) {
                label = trackTag;
            } else if (!string.IsNullOrEmpty(trackName)) {
                label = $"'{trackName}'";
            } else {
                label = "GLOBAL";
            }

            string locPart = !string.IsNullOrEmpty(sourceLocation) ? $" @ {sourceLocation}" : string.Empty;
            string limitPart = !string.IsNullOrEmpty(limitSummary) ? $" vs Limit={limitSummary}" : string.Empty;
            string fixPart = !string.IsNullOrEmpty(fixAction) ? $" -> Fix: {fixAction}" : string.Empty;
            return $"[{label}{locPart}] {metricSummary}{limitPart}{fixPart}";
        }

        internal static string InferCategoryPrefixFromTag(string trackTag) {
            if (string.IsNullOrEmpty(trackTag)) {
                return null;
            }

            if (trackTag.StartsWith("RB", StringComparison.Ordinal)) return "RibbonTrail";
            if (trackTag.StartsWith("MA", StringComparison.Ordinal)) return "MeshArray";
            if (trackTag.StartsWith("SH", StringComparison.Ordinal)) return "Shield";
            if (trackTag.StartsWith("BS", StringComparison.Ordinal)) return "BoundMeshShell";
            if (trackTag.StartsWith("GF", StringComparison.Ordinal)) return "GpuField";
            if (trackTag.StartsWith("OS", StringComparison.Ordinal)) return "Mesh3D";
            if (trackTag.StartsWith("E", StringComparison.Ordinal)) return "Emitter";
            if (trackTag.StartsWith("D", StringComparison.Ordinal)) return "Decal";
            if (trackTag.StartsWith("S", StringComparison.Ordinal)) return "Slash";
            if (trackTag.StartsWith("T", StringComparison.Ordinal)) return "Trail";
            if (trackTag.StartsWith("B", StringComparison.Ordinal)) return "Beam";
            if (trackTag.StartsWith("M", StringComparison.Ordinal)) return "Mesh3D";
            if (trackTag.StartsWith("L", StringComparison.Ordinal)) return "Light";
            return null;
        }

        internal static void ResolveSourceLocationAndLine(
            TrackSourceMap sourceMap,
            string trackName,
            string trackTag,
            out string location,
            out int line) {
            location = string.Empty;
            line = 0;
            if (sourceMap == null || string.IsNullOrEmpty(trackName)) {
                return;
            }

            TrackSourceOrigin origin = sourceMap.FindOrigin(trackName, InferCategoryPrefixFromTag(trackTag));
            if (origin != null) {
                location = origin.SourceLocation;
                line = origin.StartLine;
            }
        }

        private static List<TrackContribution> CollectTopParticleContributors(
            ContinuityRecorder recorder,
            int maxCount) {
            var list = new List<TrackContribution>(4);
            if (recorder == null || maxCount <= 0) {
                return list;
            }

            IReadOnlyList<string> tags = recorder.OrderedTags;
            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null || hist.PeakParticles <= 0 || hist.Kind == "GpuField") {
                    continue;
                }

                list.Add(new TrackContribution(
                    hist.Tag,
                    hist.Name,
                    hist.SourceLocation,
                    hist.PeakParticles,
                    $"{hist.PeakParticles}p"));
            }

            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            if (list.Count > maxCount) {
                list.RemoveRange(maxCount, list.Count - maxCount);
            }

            return list;
        }

        private static List<TrackContribution> CollectTopRadialBoundsContributors(
            ContinuityRecorder recorder,
            int maxCount) {
            var list = new List<TrackContribution>(4);
            if (recorder == null || maxCount <= 0) {
                return list;
            }

            IReadOnlyList<string> tags = recorder.OrderedTags;
            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null || !hist.HasAccumulatedBounds || hist.MaxRadialExtentXZ <= 0.01f) {
                    continue;
                }

                list.Add(new TrackContribution(
                    hist.Tag,
                    hist.Name,
                    hist.SourceLocation,
                    hist.MaxRadialExtentXZ,
                    $"{hist.MaxRadialExtentXZ:0.00}m"));
            }

            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            if (list.Count > maxCount) {
                list.RemoveRange(maxCount, list.Count - maxCount);
            }

            return list;
        }

        internal static List<TrackContribution> CollectTopScreenContributors(
            FxCompiledInstance instance,
            TrackSourceMap sourceMap,
            Camera stageCamera,
            float fxTime,
            ContributorRankingMode mode,
            int maxCount) {
            var list = new List<TrackContribution>(8);
            if (instance == null || maxCount <= 0) {
                return list;
            }

            List<TrackTelemetryEntry> entries = FxTrackTelemetryCollector.CollectFromCompiledInstance(
                instance,
                sourceMap,
                fxTime,
                stageCamera);

            for (int i = 0; i < entries.Count; i++) {
                TrackTelemetryEntry e = entries[i];
                if (!e.IsVisible || string.Equals(e.Kind, "PulseLight", StringComparison.Ordinal)) {
                    continue;
                }

                if (string.Equals(e.BlendMode, "Opaque", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                float area = 0.02f;
                if (e.HasScreenBBox) {
                    float w = Mathf.Clamp01(e.ScreenBBoxMaxX) - Mathf.Clamp01(e.ScreenBBoxMinX);
                    float h = Mathf.Clamp01(e.ScreenBBoxMaxY) - Mathf.Clamp01(e.ScreenBBoxMinY);
                    area = Mathf.Max(0.001f, w * h);
                }

                float alphaWeight = Mathf.Clamp(e.EvaluatedAlpha, 0.1f, 3.0f);
                float score;
                string formatted;

                if (mode == ContributorRankingMode.Overdraw) {
                    float layerMult = 1f;
                    if (e.AliveParticles > 1) {
                        layerMult = 1f + Mathf.Min(e.AliveParticles * 0.08f, 8f);
                    } else if (string.Equals(e.Kind, "MeshArray", StringComparison.Ordinal)) {
                        layerMult = 2.0f;
                    }

                    score = area * alphaWeight * layerMult;
                    formatted = $"cov={area * 100f:0.0}%";
                } else {
                    bool isAdditive = !string.IsNullOrEmpty(e.BlendMode) &&
                                      e.BlendMode.IndexOf("Additive", StringComparison.OrdinalIgnoreCase) >= 0;
                    float blendWeight = isAdditive ? 1.75f : 0.75f;
                    score = area * alphaWeight * blendWeight;
                    formatted = $"a={e.EvaluatedAlpha:0.00}, {e.BlendMode}";
                }

                list.Add(new TrackContribution(e.Tag, e.Name, e.SourceLocation, score, formatted));
            }

            list.Sort((a, b) => b.Score.CompareTo(a.Score));
            if (list.Count > maxCount) {
                list.RemoveRange(maxCount, list.Count - maxCount);
            }

            return list;
        }

        internal static string FormatTopContributors(List<TrackContribution> contributors) {
            if (contributors == null || contributors.Count == 0) {
                return string.Empty;
            }

            if (contributors.Count == 1) {
                TrackContribution c0 = contributors[0];
                string l0 = !string.IsNullOrEmpty(c0.SourceLocation) ? $" @ {c0.SourceLocation}" : string.Empty;
                return $"Top-1: {c0.Tag} '{c0.Name}' ({c0.FormattedValue}{l0})";
            }

            TrackContribution a = contributors[0];
            TrackContribution b = contributors[1];
            string la = !string.IsNullOrEmpty(a.SourceLocation) ? $" @ {a.SourceLocation}" : string.Empty;
            string lb = !string.IsNullOrEmpty(b.SourceLocation) ? $" @ {b.SourceLocation}" : string.Empty;
            return $"Top-2: {a.Tag} '{a.Name}' ({a.FormattedValue}{la}), {b.Tag} '{b.Name}' ({b.FormattedValue}{lb})";
        }

        private static HashSet<string> BuildBuriedBaseCustomMeshNames(FxBlueprint bp) {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (bp == null || bp.CustomMeshes3D == null) {
                return names;
            }

            for (int i = 0; i < bp.CustomMeshes3D.Count; i++) {
                CustomMesh3DSpec spec = bp.CustomMeshes3D[i];
                if (spec != null && spec.HasBuryBase && !string.IsNullOrEmpty(spec.Name)) {
                    names.Add(spec.Name);
                }
            }

            return names;
        }

        private static List<float> CollectDeadFramesAndReport(
            FxMeta meta,
            List<float> stepWallTimes,
            List<bool> stepHasVisible,
            bool emitWarning,
            FxAuditReport report) {
            var deadTimestamps = new List<float>(8);
            int count = Mathf.Min(stepWallTimes.Count, stepHasVisible.Count);
            if (count == 0) {
                report.Metrics.DeadFrameCount = 0;
                return deadTimestamps;
            }

            int firstActive = -1;
            int lastActive = -1;
            for (int i = 0; i < count; i++) {
                if (stepHasVisible[i]) {
                    if (firstActive < 0) firstActive = i;
                    lastActive = i;
                }
            }

            if (firstActive < 0) {
                report.Metrics.DeadFrameCount = count;
                for (int i = 0; i < count && deadTimestamps.Count < 32; i++) {
                    deadTimestamps.Add(stepWallTimes[i]);
                }

                return deadTimestamps;
            }

            int scanStart = meta.IsLooping ? 0 : firstActive + 1;
            int scanEnd = meta.IsLooping ? count - 1 : lastActive - 1;
            int deadCount = 0;
            int consecutiveDead = 0;
            int maxConsecutiveDead = 0;
            float firstGapTime = -1f;

            for (int i = scanStart; i <= scanEnd; i++) {
                if (!stepHasVisible[i]) {
                    deadCount++;
                    consecutiveDead++;
                    if (firstGapTime < 0f) {
                        firstGapTime = stepWallTimes[i];
                    }

                    if (consecutiveDead > maxConsecutiveDead) {
                        maxConsecutiveDead = consecutiveDead;
                    }

                    if (deadTimestamps.Count < 32) {
                        deadTimestamps.Add(stepWallTimes[i]);
                    }
                } else {
                    consecutiveDead = 0;
                }
            }

            report.Metrics.DeadFrameCount = deadCount;
            if (emitWarning && maxConsecutiveDead >= 2) {
                string deadFix = "Overlap track StartTime/Duration windows or add an aftermath trail/glow to bridge the blank gap.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_SIM_DEAD_FRAMES",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"DeadFrames={deadCount}, MaxGap={maxConsecutiveDead} frames at t={firstGapTime:0.000}s",
                        "MaxGap<2 frames",
                        deadFix),
                    timestamp: firstGapTime,
                    fixHint: deadFix);
            }

            return deadTimestamps;
        }

        private static void CheckDeadAir(FxMeta meta, float totalDuration, FxAuditReport report) {
            if (meta.IsLooping || report == null || report.TrackLifecycles.Count == 0) {
                return;
            }

            float total = Mathf.Max(0.05f, totalDuration);
            float backdropThreshold = 0.85f * total;
            float minStart = float.PositiveInfinity;
            float maxEnd = 0f;
            bool hasHero = false;

            for (int i = 0; i < report.TrackLifecycles.Count; i++) {
                FxTrackLifecycleSummary t = report.TrackLifecycles[i];
                if (t == null || t.ActiveDuration <= 1e-4f || t.ActiveDuration >= backdropThreshold) {
                    continue;
                }

                hasHero = true;
                if (t.StartTime < minStart) {
                    minStart = t.StartTime;
                }

                if (t.EndTime > maxEnd) {
                    maxEnd = t.EndTime;
                }
            }

            if (!hasHero) {
                return;
            }

            float leading = Mathf.Max(0f, minStart);
            float trailing = Mathf.Max(0f, total - maxEnd);

            if (leading > 0.45f) {
                string leadFix = "Shift track StartTime earlier or add a windup anticipation track to fill leading idle time.";
                report.AddIssue(
                    FxAuditSeverity.Info,
                    "FX_SIM_DEAD_AIR_LEADING",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"LeadingDeadAir={leading:0.00}s (firstActive={minStart:0.00}s/{total:0.00}s)",
                        "Limit<=0.45s",
                        leadFix),
                    timestamp: 0f,
                    fixHint: leadFix);
            }

            if (trailing > 0.9f) {
                string trailFix = "Trim Meta.Duration or extend aftermath fade/embers to eliminate empty trailing duration.";
                report.AddIssue(
                    FxAuditSeverity.Info,
                    "FX_SIM_DEAD_AIR_TRAILING",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"TrailingDeadAir={trailing:0.00}s (lastActive={maxEnd:0.00}s/{total:0.00}s)",
                        "Limit<=0.90s",
                        trailFix),
                    timestamp: maxEnd,
                    fixHint: trailFix);
            }
        }

        private static EnergySample ComputeEnergySample(FxCompiledInstance instance, float sampleTime) {
            float particleEnergy = 0f;
            var emitters = instance.CompiledEmitters;
            for (int e = 0; e < emitters.Count; e++) {
                FxCompiledEmitter ce = emitters[e];
                if (ce.IsMuted || ce.ParticleSystem == null) {
                    continue;
                }

                ParticleSystem ps = ce.ParticleSystem;
                int maxP = ps.main.maxParticles;
                if (maxP > s_particleScratch.Length) {
                    int next = s_particleScratch.Length;
                    while (next < maxP) {
                        next *= 2;
                    }

                    s_particleScratch = new ParticleSystem.Particle[next];
                }

                int count = ps.GetParticles(s_particleScratch);
                for (int i = 0; i < count; i++) {
                    particleEnergy += 0.25f + Mathf.Max(0.02f, s_particleScratch[i].GetCurrentSize(ps));
                }
            }

            var gpuFields = instance.CompiledGpuFields;
            for (int i = 0; i < gpuFields.Count; i++) {
                FxCompiledGpuField gf = gpuFields[i];
                if (!gf.IsMuted && gf.Renderer != null && gf.Renderer.enabled && gf.LastEvaluatedActive) {
                    particleEnergy += gf.Spec.Count * 0.05f * Mathf.Clamp01(gf.LastEvaluatedAlpha);
                }
            }

            float meshEnergy = 0f;
            var decals = instance.CompiledDecals;
            for (int i = 0; i < decals.Count; i++) {
                FxCompiledDecal d = decals[i];
                if (d.Renderer != null && d.Renderer.enabled) {
                    float localT = sampleTime - d.Spec.StartTime;
                    float dur = Mathf.Max(0.01f, d.Spec.Duration);
                    float n = d.Spec.Looping ? Mathf.Repeat(Mathf.Max(0f, localT), dur) / dur : Mathf.Clamp01(localT / dur);
                    float a = d.Spec.Alpha * (d.Spec.AlphaCurve != null ? d.Spec.AlphaCurve.Evaluate(n) : 1f);
                    Vector3 sz = d.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * a;
                }
            }

            var slashes = instance.CompiledSlashes;
            for (int i = 0; i < slashes.Count; i++) {
                FxCompiledSlash s = slashes[i];
                if (s.Renderer != null && s.Renderer.enabled) {
                    float localT = sampleTime - s.Spec.StartTime;
                    float n = Mathf.Clamp01(localT / Mathf.Max(0.01f, s.Spec.Duration));
                    float a = s.Spec.Alpha * (s.Spec.AlphaCurve != null ? s.Spec.AlphaCurve.Evaluate(n) : 1f);
                    Vector3 sz = s.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * a * 1.4f;
                }
            }

            var ribbons = instance.CompiledRibbonTrails;
            for (int i = 0; i < ribbons.Count; i++) {
                FxCompiledRibbonTrail rt = ribbons[i];
                if (rt.Renderer != null && rt.Renderer.enabled) {
                    Vector3 sz = rt.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * rt.Spec.Alpha * 1.2f;
                }
            }

            var beams = instance.CompiledBeams;
            for (int i = 0; i < beams.Count; i++) {
                FxCompiledBeam b = beams[i];
                if (b.Renderer != null && b.Renderer.enabled) {
                    float localT = sampleTime - b.Spec.StartTime;
                    float dur = Mathf.Max(0.01f, b.Spec.Duration);
                    float n = b.Spec.Looping ? Mathf.Repeat(Mathf.Max(0f, localT), dur) / dur : Mathf.Clamp01(localT / dur);
                    float a = b.Spec.Alpha * (b.Spec.AlphaCurve != null ? b.Spec.AlphaCurve.Evaluate(n) : 1f);
                    Vector3 sz = b.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * a * 1.25f;
                }
            }

            var meshes3D = instance.CompiledMeshes3D;
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D m = meshes3D[i];
                if (m.Renderer != null && m.Renderer.enabled && m.LastEvaluatedActive) {
                    Vector3 sz = m.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * m.LastEvaluatedAlpha * 1.3f;
                }
            }

            var meshArrays = instance.CompiledMeshArrays;
            for (int i = 0; i < meshArrays.Count; i++) {
                FxCompiledMeshArray ma = meshArrays[i];
                if (!ma.IsMuted && ma.LastEvaluatedActive && ma.HasValidWorldBounds) {
                    Vector3 sz = ma.WorldBounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 18f) * ma.LastEvaluatedAlpha * 1.3f;
                }
            }

            var shields = instance.CompiledShields;
            for (int i = 0; i < shields.Count; i++) {
                FxCompiledShield sh = shields[i];
                if (sh.Renderer != null && sh.Renderer.enabled && sh.LastEvaluatedActive) {
                    Vector3 sz = sh.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * sh.LastEvaluatedAlpha;
                }
            }

            var boundShells = instance.CompiledBoundMeshShells;
            for (int i = 0; i < boundShells.Count; i++) {
                FxCompiledBoundMeshShell bms = boundShells[i];
                if (bms.Renderer != null && bms.Renderer.enabled && bms.LastEvaluatedActive) {
                    Vector3 sz = bms.Renderer.bounds.size;
                    meshEnergy += Mathf.Clamp(sz.x + sz.y + sz.z, 0.1f, 12f) * bms.LastEvaluatedAlpha;
                }
            }

            float lightEnergy = 0f;
            var lights = instance.CompiledLights;
            for (int i = 0; i < lights.Count; i++) {
                Light l = lights[i].Light;
                if (l != null && l.enabled && l.intensity > 0f) {
                    lightEnergy += l.intensity;
                }
            }

            return new EnergySample(sampleTime, particleEnergy, meshEnergy, lightEnergy);
        }

        private static void AccumulateStepMetrics(
            FxCompiledInstance instance,
            HashSet<string> buriedBaseMeshNames,
            FxFrameSnapshot snap,
            float sampleTime,
            Vector2 rootOriginXZ,
            float rootOriginY,
            float minFloorAllowedY,
            float[] emitterFloorAllowedYs,
            bool[] emitterSoftFloorClips,
            float outlierDistLimit,
            float outlierHeightLimit,
            ref ParticleOutlierTracker outlierTracker,
            ref int peakAliveParticles,
            ref float peakParticleTime,
            ref float minGeometryY,
            ref float maxGeometryY,
            ref float maxBoundsRadius,
            ref bool hasSweptBounds,
            ref Vector3 sweptMin,
            ref Vector3 sweptMax,
            ref int totalCheckedParticles,
            ref int subGroundParticles,
            ref float maxSubGroundVolumeRatio,
            ref float worstClipTime,
            ref string worstClipTrackName,
            ref string worstClipTrackTag,
            ref bool worstClipIsGpuClippedAboveFloor,
            ref float nonGpuMinY,
            ref float nonGpuClipTime,
            ref string nonGpuClipTrackName,
            ref string nonGpuClipTrackTag) {
            if (snap.AliveParticleCount > peakAliveParticles) {
                peakAliveParticles = snap.AliveParticleCount;
                peakParticleTime = sampleTime;
            }

            if (snap.HasValidBounds) {
                Bounds wb = snap.WorldBounds;
                if (!float.IsNaN(wb.min.x) && !float.IsInfinity(wb.min.x) &&
                    !float.IsNaN(wb.max.x) && !float.IsInfinity(wb.max.x)) {
                    if (!hasSweptBounds) {
                        hasSweptBounds = true;
                        sweptMin = wb.min;
                        sweptMax = wb.max;
                    } else {
                        sweptMin = Vector3.Min(sweptMin, wb.min);
                        sweptMax = Vector3.Max(sweptMax, wb.max);
                    }
                }
            }

            var emitters = instance.CompiledEmitters;
            for (int e = 0; e < emitters.Count; e++) {
                FxCompiledEmitter ce = emitters[e];
                if (ce.IsMuted) {
                    continue;
                }

                ParticleSystem ps = ce.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                ParticleSystem.MainModule main = ps.main;
                int maxP = main.maxParticles;
                if (maxP > s_particleScratch.Length) {
                    int next = s_particleScratch.Length;
                    while (next < maxP) {
                        next *= 2;
                    }

                    s_particleScratch = new ParticleSystem.Particle[next];
                }

                int count = ps.GetParticles(s_particleScratch);
                float emitterFloorAllowedY = (emitterFloorAllowedYs != null && e < emitterFloorAllowedYs.Length)
                    ? emitterFloorAllowedYs[e]
                    : minFloorAllowedY;
                bool emitterSoftFloor = emitterSoftFloorClips != null &&
                                        e < emitterSoftFloorClips.Length &&
                                        emitterSoftFloorClips[e];
                ParticleSystemSimulationSpace simSpace = main.simulationSpace;
                Transform spaceTrans = simSpace == ParticleSystemSimulationSpace.Local
                    ? ps.transform
                    : (simSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null);

                for (int i = 0; i < count; i++) {
                    Vector3 worldPos = spaceTrans != null
                        ? spaceTrans.TransformPoint(s_particleScratch[i].position)
                        : s_particleScratch[i].position;

                    if (!ce.Spec.AllowSubGround) {
                        totalCheckedParticles++;
                        bool exemptSoftParticle = emitterSoftFloor && worldPos.y >= emitterFloorAllowedY;
                        if (worldPos.y < emitterFloorAllowedY) {
                            subGroundParticles++;
                        }

                        float candidateMinY = exemptSoftParticle ? Mathf.Max(0f, worldPos.y) : worldPos.y;
                        if (candidateMinY < minGeometryY) {
                            minGeometryY = candidateMinY;
                            worstClipTime = sampleTime;
                            worstClipTrackName = ce.Spec.Name;
                            worstClipTrackTag = $"E{e + 1}";
                            worstClipIsGpuClippedAboveFloor = false;
                        }

                        if (!exemptSoftParticle && worldPos.y < nonGpuMinY) {
                            nonGpuMinY = worldPos.y;
                            nonGpuClipTime = sampleTime;
                            nonGpuClipTrackName = ce.Spec.Name;
                            nonGpuClipTrackTag = $"E{e + 1}";
                        }
                    }

                    float topY = worldPos.y + s_particleScratch[i].GetCurrentSize(ps) * 0.5f;
                    if (topY > maxGeometryY) {
                        maxGeometryY = topY;
                    }

                    float dx = worldPos.x - rootOriginXZ.x;
                    float dz = worldPos.z - rootOriginXZ.y;
                    float xzRadius = Mathf.Sqrt(dx * dx + dz * dz);
                    if (xzRadius > maxBoundsRadius) {
                        maxBoundsRadius = xzRadius;
                    }

                    float dy = worldPos.y - rootOriginY;
                    float dist3D = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (xzRadius > outlierDistLimit ||
                        worldPos.y > outlierHeightLimit ||
                        worldPos.y < -outlierHeightLimit) {
                        outlierTracker.Count++;
                        if (dist3D > outlierTracker.FarthestDist) {
                            outlierTracker.FarthestDist = dist3D;
                            outlierTracker.FarthestPos = worldPos;
                            outlierTracker.FarthestTime = sampleTime;
                            outlierTracker.TrackName = ce.Spec.Name;
                            outlierTracker.FarthestEmitterIndex = e;
                        }
                    }
                }
            }

            EvaluateNonParticleBounds(
                instance,
                buriedBaseMeshNames,
                sampleTime,
                rootOriginXZ,
                minFloorAllowedY,
                ref minGeometryY,
                ref maxGeometryY,
                ref maxBoundsRadius,
                ref hasSweptBounds,
                ref sweptMin,
                ref sweptMax,
                ref maxSubGroundVolumeRatio,
                ref worstClipTime,
                ref worstClipTrackName,
                ref worstClipTrackTag,
                ref worstClipIsGpuClippedAboveFloor,
                ref nonGpuMinY,
                ref nonGpuClipTime,
                ref nonGpuClipTrackName,
                ref nonGpuClipTrackTag);
        }

        private static bool IsRendererInAftermathSinkPhase(FxCompiledInstance instance, Renderer r, float sampleTime) {
            var meshes3D = instance.CompiledMeshes3D;
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D m = meshes3D[i];
                if (m.Renderer == r &&
                    !m.Spec.Looping &&
                    m.Spec.AftermathSinkIntoGround &&
                    m.Spec.AftermathTailDuration > 0f &&
                    sampleTime - m.Spec.StartTime > Mathf.Max(0.01f, m.Spec.Duration)) {
                    return true;
                }
            }

            var meshArrays = instance.CompiledMeshArrays;
            for (int i = 0; i < meshArrays.Count; i++) {
                FxCompiledMeshArray ma = meshArrays[i];
                if (ma.PreviewRenderers == null ||
                    ma.Spec.Looping ||
                    !ma.Spec.AftermathSinkIntoGround ||
                    ma.Spec.AftermathTailDuration <= 0f) {
                    continue;
                }

                float itemDur = Mathf.Max(0.01f, ma.Spec.ItemDuration > 0f ? ma.Spec.ItemDuration : ma.Spec.Duration);
                for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                    if (ma.PreviewRenderers[k] == r && ma.ElementLocalTimes[k] > itemDur) {
                        return true;
                    }
                }
            }

            var boundShells = instance.CompiledBoundMeshShells;
            for (int i = 0; i < boundShells.Count; i++) {
                FxCompiledBoundMeshShell b = boundShells[i];
                if (b.Renderer == r &&
                    !b.Spec.Looping &&
                    b.Spec.AftermathSinkIntoGround &&
                    b.Spec.AftermathTailDuration > 0f &&
                    sampleTime - b.Spec.StartTime > Mathf.Max(0.01f, b.Spec.Duration)) {
                    return true;
                }
            }

            var decals = instance.CompiledDecals;
            for (int i = 0; i < decals.Count; i++) {
                FxCompiledDecal d = decals[i];
                if (d.Renderer == r &&
                    !d.Spec.Looping &&
                    d.Spec.AftermathSinkIntoGround &&
                    d.Spec.AftermathTailDuration > 0f &&
                    sampleTime - d.Spec.StartTime > Mathf.Max(0.01f, d.Spec.Duration)) {
                    return true;
                }
            }

            var gpuFields = instance.CompiledGpuFields;
            for (int i = 0; i < gpuFields.Count; i++) {
                FxCompiledGpuField gf = gpuFields[i];
                if (gf.Renderer == r && gf.Spec.AllowSubGround) {
                    return true;
                }
            }

            return false;
        }

        private static bool IsIntentionalBuriedBase(
            FxCompiledInstance instance,
            Renderer r,
            HashSet<string> buriedBaseMeshNames) {
            if (instance == null || r == null || buriedBaseMeshNames == null || buriedBaseMeshNames.Count == 0) {
                return false;
            }

            var meshes3D = instance.CompiledMeshes3D;
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D m = meshes3D[i];
                if (m.Renderer == r &&
                    m.Spec != null &&
                    !string.IsNullOrEmpty(m.Spec.CustomMesh3DName) &&
                    buriedBaseMeshNames.Contains(m.Spec.CustomMesh3DName)) {
                    return true;
                }
            }

            var meshArrays = instance.CompiledMeshArrays;
            for (int i = 0; i < meshArrays.Count; i++) {
                FxCompiledMeshArray ma = meshArrays[i];
                if (ma.PreviewRenderers == null ||
                    ma.Spec == null ||
                    string.IsNullOrEmpty(ma.Spec.CustomMesh3DName) ||
                    !buriedBaseMeshNames.Contains(ma.Spec.CustomMesh3DName)) {
                    continue;
                }

                for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                    if (ma.PreviewRenderers[k] == r) {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void ResolveRendererIdentity(
            FxCompiledInstance instance,
            Renderer r,
            out string trackName,
            out string trackTag) {
            for (int i = 0; i < instance.CompiledDecals.Count; i++) {
                if (instance.CompiledDecals[i].Renderer == r) {
                    trackName = instance.CompiledDecals[i].Spec.Name;
                    trackTag = $"D{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledMeshes3D.Count; i++) {
                if (instance.CompiledMeshes3D[i].Renderer == r) {
                    trackName = instance.CompiledMeshes3D[i].Spec.Name;
                    trackTag = $"M{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledMeshArrays.Count; i++) {
                FxCompiledMeshArray ma = instance.CompiledMeshArrays[i];
                if (ma.PreviewRenderers != null) {
                    for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                        if (ma.PreviewRenderers[k] == r) {
                            trackName = ma.Spec.Name;
                            trackTag = $"MA{i + 1}";
                            return;
                        }
                    }
                }
            }

            for (int i = 0; i < instance.CompiledSlashes.Count; i++) {
                if (instance.CompiledSlashes[i].Renderer == r) {
                    trackName = instance.CompiledSlashes[i].Spec.Name;
                    trackTag = $"S{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledBeams.Count; i++) {
                if (instance.CompiledBeams[i].Renderer == r) {
                    trackName = instance.CompiledBeams[i].Spec.Name;
                    trackTag = $"B{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledShields.Count; i++) {
                if (instance.CompiledShields[i].Renderer == r) {
                    trackName = instance.CompiledShields[i].Spec.Name;
                    trackTag = $"SH{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledBoundMeshShells.Count; i++) {
                if (instance.CompiledBoundMeshShells[i].Renderer == r) {
                    trackName = instance.CompiledBoundMeshShells[i].Spec.Name;
                    trackTag = $"BS{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledGpuFields.Count; i++) {
                if (instance.CompiledGpuFields[i].Renderer == r) {
                    trackName = instance.CompiledGpuFields[i].Spec.Name;
                    trackTag = $"GF{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledTrails.Count; i++) {
                if (instance.CompiledTrails[i].TrailRenderer == r) {
                    trackName = instance.CompiledTrails[i].Spec.Name;
                    trackTag = $"T{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledRibbonTrails.Count; i++) {
                if (instance.CompiledRibbonTrails[i].Renderer == r) {
                    trackName = instance.CompiledRibbonTrails[i].Spec.Name;
                    trackTag = $"RB{i + 1}";
                    return;
                }
            }

            for (int i = 0; i < instance.CompiledOuterShells.Count; i++) {
                if (instance.CompiledOuterShells[i].Renderer == r) {
                    trackName = instance.CompiledOuterShells[i].Name;
                    trackTag = $"OS{i + 1}";
                    return;
                }
            }

            trackName = r != null ? r.gameObject.name : string.Empty;
            trackTag = string.Empty;
        }

        private static bool TryClassifyFloorClipRenderer(
            FxCompiledInstance instance,
            Renderer r,
            out bool isBillboard,
            out bool hasGpuFloorClip,
            out bool hasSoftFloorClip) {
            isBillboard = false;
            hasGpuFloorClip = false;
            hasSoftFloorClip = false;
            if (instance == null || r == null) {
                return false;
            }

            string ownerTypeName = instance.Blueprint != null ? instance.Blueprint.OwnerDefinitionTypeName : string.Empty;

            var meshes3D = instance.CompiledMeshes3D;
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D m = meshes3D[i];
                if (m.Renderer == r && m.Spec != null) {
                    isBillboard = m.Spec.Shape == Mesh3DShape.BillboardQuad || m.Spec.Billboard;
                    ResolveFloorClipFlags(ownerTypeName, m.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var meshArrays = instance.CompiledMeshArrays;
            for (int i = 0; i < meshArrays.Count; i++) {
                FxCompiledMeshArray ma = meshArrays[i];
                if (ma.Spec == null || ma.PreviewRenderers == null) {
                    continue;
                }

                for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                    if (ma.PreviewRenderers[k] == r) {
                        isBillboard = ma.Spec.Shape == Mesh3DShape.BillboardQuad;
                        ResolveFloorClipFlags(ownerTypeName, ma.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                        return true;
                    }
                }
            }

            var slashes = instance.CompiledSlashes;
            for (int i = 0; i < slashes.Count; i++) {
                FxCompiledSlash s = slashes[i];
                if (s.Renderer == r && s.Spec != null) {
                    ResolveFloorClipFlags(ownerTypeName, s.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var shields = instance.CompiledShields;
            for (int i = 0; i < shields.Count; i++) {
                FxCompiledShield sh = shields[i];
                if (sh.Renderer == r && sh.Spec != null) {
                    ResolveFloorClipFlags(ownerTypeName, sh.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var boundShells = instance.CompiledBoundMeshShells;
            for (int i = 0; i < boundShells.Count; i++) {
                FxCompiledBoundMeshShell bs = boundShells[i];
                if (bs.Renderer == r && bs.Spec != null) {
                    ResolveFloorClipFlags(ownerTypeName, bs.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var decals = instance.CompiledDecals;
            for (int i = 0; i < decals.Count; i++) {
                FxCompiledDecal d = decals[i];
                if (d.Renderer == r && d.Spec != null) {
                    ResolveFloorClipFlags(ownerTypeName, d.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var beams = instance.CompiledBeams;
            for (int i = 0; i < beams.Count; i++) {
                FxCompiledBeam b = beams[i];
                if (b.Renderer == r && b.Spec != null) {
                    ResolveFloorClipFlags(ownerTypeName, b.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var gpuFields = instance.CompiledGpuFields;
            for (int i = 0; i < gpuFields.Count; i++) {
                FxCompiledGpuField gf = gpuFields[i];
                if (gf.Renderer == r && gf.Spec != null) {
                    isBillboard = true;
                    ResolveFloorClipFlags(ownerTypeName, gf.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var ribbonTrails = instance.CompiledRibbonTrails;
            for (int i = 0; i < ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = ribbonTrails[i];
                if (rt.Renderer == r && rt.Spec != null) {
                    isBillboard = rt.Spec.GeometryMode == RibbonGeometryMode.IsometricViewAligned;
                    ResolveFloorClipFlags(ownerTypeName, rt.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            var trails = instance.CompiledTrails;
            for (int i = 0; i < trails.Count; i++) {
                FxCompiledTrail ct = trails[i];
                if (ct.TrailRenderer == r && ct.Spec != null) {
                    ResolveFloorClipFlags(ownerTypeName, ct.Spec.CustomShaderName, out hasGpuFloorClip, out hasSoftFloorClip);
                    return true;
                }
            }

            return false;
        }

        private static void ResolveFloorClipFlags(
            string ownerTypeName,
            string customShaderName,
            out bool hasGpuFloorClip,
            out bool hasSoftFloorClip) {
            hasGpuFloorClip = false;
            hasSoftFloorClip = false;
            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                FxCustomShaderGenerator.TryResolveSnippetFloorClipInfo(
                    ownerTypeName,
                    customShaderName,
                    out hasGpuFloorClip,
                    out hasSoftFloorClip,
                    out _);
            }
        }

        private static void EvaluateNonParticleBounds(
            FxCompiledInstance instance,
            HashSet<string> buriedBaseMeshNames,
            float sampleTime,
            Vector2 rootOriginXZ,
            float minFloorAllowedY,
            ref float minGeometryY,
            ref float maxGeometryY,
            ref float maxBoundsRadius,
            ref bool hasSweptBounds,
            ref Vector3 sweptMin,
            ref Vector3 sweptMax,
            ref float maxSubGroundVolumeRatio,
            ref float worstClipTime,
            ref string worstClipTrackName,
            ref string worstClipTrackTag,
            ref bool worstClipIsGpuClippedAboveFloor,
            ref float nonGpuMinY,
            ref float nonGpuClipTime,
            ref string nonGpuClipTrackName,
            ref string nonGpuClipTrackTag) {
            IReadOnlyList<Renderer> renderers = instance.NonParticleRenderers;
            for (int i = 0; i < renderers.Count; i++) {
                Renderer r = renderers[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = r.bounds;
                if (b.size.sqrMagnitude <= 1e-8f) {
                    continue;
                }

                if (!hasSweptBounds) {
                    hasSweptBounds = true;
                    sweptMin = b.min;
                    sweptMax = b.max;
                } else {
                    sweptMin = Vector3.Min(sweptMin, b.min);
                    sweptMax = Vector3.Max(sweptMax, b.max);
                }

                bool exemptFromFloorCheck = IsRendererInAftermathSinkPhase(instance, r, sampleTime) ||
                                            IsIntentionalBuriedBase(instance, r, buriedBaseMeshNames);
                bool isCleanlyGpuClipped = false;
                bool isHardGpuClippedAboveFloor = false;
                if (!exemptFromFloorCheck && b.min.y < minFloorAllowedY) {
                    TryClassifyFloorClipRenderer(instance, r, out bool isBillboard, out bool hasGpuFloorClip, out bool hasSoftFloorClip);
                    if (b.center.y >= 0.0f) {
                        if (hasSoftFloorClip || (hasGpuFloorClip && isBillboard)) {
                            isCleanlyGpuClipped = true;
                        } else if (isBillboard || hasGpuFloorClip) {
                            isHardGpuClippedAboveFloor = true;
                        }
                    }
                }

                if (!exemptFromFloorCheck) {
                    float candidateMinY = isCleanlyGpuClipped ? Mathf.Max(0f, b.min.y) : b.min.y;
                    if (candidateMinY < minGeometryY) {
                        minGeometryY = candidateMinY;
                        worstClipTime = sampleTime;
                        ResolveRendererIdentity(instance, r, out worstClipTrackName, out worstClipTrackTag);
                        worstClipIsGpuClippedAboveFloor = isHardGpuClippedAboveFloor;
                    }

                    if (!isCleanlyGpuClipped && !isHardGpuClippedAboveFloor && b.min.y < nonGpuMinY) {
                        nonGpuMinY = b.min.y;
                        nonGpuClipTime = sampleTime;
                        ResolveRendererIdentity(instance, r, out nonGpuClipTrackName, out nonGpuClipTrackTag);
                    }
                }

                if (b.max.y > maxGeometryY) {
                    maxGeometryY = b.max.y;
                }

                float dxMin = b.min.x - rootOriginXZ.x;
                float dzMin = b.min.z - rootOriginXZ.y;
                float dxMax = b.max.x - rootOriginXZ.x;
                float dzMax = b.max.z - rootOriginXZ.y;

                float r0 = Mathf.Sqrt(dxMin * dxMin + dzMin * dzMin);
                float r1 = Mathf.Sqrt(dxMax * dxMax + dzMin * dzMin);
                float r2 = Mathf.Sqrt(dxMin * dxMin + dzMax * dzMax);
                float r3 = Mathf.Sqrt(dxMax * dxMax + dzMax * dzMax);
                float cornerRadius = Mathf.Max(Mathf.Max(r0, r1), Mathf.Max(r2, r3));
                if (cornerRadius > maxBoundsRadius) {
                    maxBoundsRadius = cornerRadius;
                }

                if (!exemptFromFloorCheck && !isCleanlyGpuClipped && !isHardGpuClippedAboveFloor && b.min.y < minFloorAllowedY && b.size.y > 0.01f) {
                    float depthBelow = minFloorAllowedY - b.min.y;
                    float ratio = Mathf.Clamp01(depthBelow / b.size.y);
                    if (ratio > maxSubGroundVolumeRatio) {
                        maxSubGroundVolumeRatio = ratio;
                    }
                }
            }
        }
    }
}
