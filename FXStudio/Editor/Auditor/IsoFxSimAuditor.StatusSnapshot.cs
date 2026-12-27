using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Baker;
using FxStudio.Editor.Mcp;
using UnityEngine;

namespace FxStudio.Editor.Auditor {
    public static partial class IsoFxSimAuditor {
        private static void EvaluateRuntimeBranch(
            IFxDefinition definition,
            uint buildSeed,
            FxAuditReport report,
            out bool runtimeCompiledOk,
            out FxBlueprint runtimeBp,
            out bool runtimeHasBounds,
            out Bounds runtimeBounds) {
            runtimeCompiledOk = true;
            runtimeBp = null;
            runtimeHasBounds = false;
            runtimeBounds = default;

            try {
                var runtimeContext = new FxContext(buildSeed, definition.DefaultPalette, scale: 1f, isPreview: false);
                using (FxCompiledInstance runtimeInst = FxBlueprintCompiler.Compile(definition, runtimeContext, parent: null)) {
                    if (runtimeInst == null) {
                        runtimeCompiledOk = false;
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_SIM_RUNTIME_BRANCH_ERROR",
                            $"Compiling FX '{definition.Meta.Id}' with ctx.IsPreview=false produced a null instance.");
                        return;
                    }

                    runtimeBp = runtimeInst.Blueprint;
                    EvaluateRuntimeKeyframeBounds(
                        runtimeInst,
                        buildSeed,
                        out runtimeHasBounds,
                        out runtimeBounds);
                }
            } catch (Exception ex) {
                runtimeCompiledOk = false;
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_RUNTIME_BRANCH_ERROR",
                    $"Compiling FX '{definition.Meta.Id}' with ctx.IsPreview=false failed: {ex.Message}");
            }
        }

        private static void EvaluateRuntimeKeyframeBounds(
            FxCompiledInstance runtimeInst,
            uint buildSeed,
            out bool hasBounds,
            out Bounds combinedBounds) {
            hasBounds = false;
            combinedBounds = default;

            FxBlueprint bp = runtimeInst.Blueprint;
            float dur = Mathf.Max(0.05f, runtimeInst.EffectiveTotalDuration);
            var keyTimes = new List<float>(8) {
                0f,
                Mathf.Clamp(dur * 0.25f, 0f, dur),
                Mathf.Clamp(dur * 0.50f, 0f, dur),
                Mathf.Clamp(dur * 0.85f, 0f, dur)
            };

            for (int i = 0; i < bp.ActCues.Count; i++) {
                float hitT = Mathf.Clamp(bp.ActCues[i].HitTimestamp, 0f, dur);
                AddDistinctSampleTime(keyTimes, hitT);
            }

            keyTimes.Sort();
            var driver = new FxTimeDriver();
            var snap = new FxFrameSnapshot();

            for (int i = 0; i < keyTimes.Count; i++) {
                driver.EvaluateAtTime(runtimeInst, buildSeed, keyTimes[i], snap);
                if (snap.HasValidBounds &&
                    !float.IsNaN(snap.WorldBounds.min.x) &&
                    !float.IsInfinity(snap.WorldBounds.min.x)) {
                    if (!hasBounds) {
                        hasBounds = true;
                        combinedBounds = snap.WorldBounds;
                    } else {
                        combinedBounds.Encapsulate(snap.WorldBounds);
                    }
                }
            }
        }

        internal static void PopulateEarlyStatusSnapshot(
            FxAuditReport report,
            IFxDefinition definition,
            FxCustomAssetsStatus customAssetsFromDisk,
            List<string> sourceFiles,
            FxBlueprint previewBp = null,
            List<FxShape2DStatus> shapes2D = null,
            List<FxMesh3DStatus> meshes3D = null,
            bool runtimeCompiledOk = false,
            FxBlueprint runtimeBp = null,
            string inferredClassName = null,
            string inferredExecutionMode = null) {
            if (report == null) {
                return;
            }

            var status = new FxStatusSnapshot();
            FxMeta meta = definition != null ? definition.Meta : default;
            FxMetricsBudget budget = definition != null ? FxMetricsBudget.Resolve(in meta) : FxMetricsBudget.ForTier(FxBudgetTier.Standard);

            status.Metadata = BuildMetadataStatus(
                report.FxId,
                definition,
                previewBp,
                report.Metrics,
                sourceFiles,
                inferredClassName,
                inferredExecutionMode);

            status.CustomAssets = customAssetsFromDisk ?? new FxCustomAssetsStatus();
            if (shapes2D != null) {
                status.CustomAssets.Shapes2D = shapes2D;
            }

            if (meshes3D != null) {
                status.CustomAssets.Meshes3D = meshes3D;
            }

            status.BudgetUtilization = BuildBudgetUtilization(report.Metrics, budget);
            status.SpatialAndFraming = new FxSpatialAndFramingStatus {
                FramingStatus = "Unchecked"
            };
            status.VisualHealth = BuildVisualHealth(report.Metrics, deadFrameTimestamps: null, aoeEvaluated: false);
            status.RuntimeParity = BuildRuntimeParity(
                definition,
                previewBp,
                hasPreviewBounds: false,
                previewBounds: default,
                runtimeCompiledOk,
                runtimeBp,
                hasRuntimeBounds: false,
                runtimeBounds: default);
            status.HealthVerdict = BuildHealthVerdict(report, status.SpatialAndFraming.FramingStatus);

            report.FxStatus = status;
        }

        private static void PopulateFullStatusSnapshot(
            FxAuditReport report,
            IFxDefinition definition,
            FxBlueprint previewBp,
            FxCompiledInstance previewInst,
            FxMetricsBudget budget,
            FxCustomAssetsStatus customAssetsFromDisk,
            List<FxShape2DStatus> shapeStatuses,
            List<FxMesh3DStatus> meshStatuses,
            List<string> sourceFiles,
            ContinuityRecorder recorder,
            List<FxActStatus> actStatuses,
            bool hasSweptBounds,
            Vector3 sweptMin,
            Vector3 sweptMax,
            float appliedCameraDistance,
            float minVisibilityRatio,
            List<float> deadFrameTimestamps,
            bool aoeEvaluated,
            bool runtimeCompiledOk,
            FxBlueprint runtimeBp,
            bool runtimeHasBounds,
            Bounds runtimeBounds) {
            var status = new FxStatusSnapshot();

            List<string> normalizedSourceFiles = sourceFiles;
            if ((normalizedSourceFiles == null || normalizedSourceFiles.Count == 0) && definition != null) {
                List<string> discovered = FxAuditorRunner.FindAllSourceFilesForDefinition(definition, includeGeneratedFiles: true);
                normalizedSourceFiles = NormalizeProjectPaths(discovered);
            }

            status.Metadata = BuildMetadataStatus(
                report.FxId,
                definition,
                previewBp,
                report.Metrics,
                normalizedSourceFiles,
                inferredClassName: null,
                inferredExecutionMode: null);

            status.CustomAssets = customAssetsFromDisk ?? new FxCustomAssetsStatus();
            status.CustomAssets.Shapes2D = shapeStatuses ?? new List<FxShape2DStatus>(0);
            status.CustomAssets.Meshes3D = meshStatuses ?? new List<FxMesh3DStatus>(0);

            status.BudgetUtilization = BuildBudgetUtilization(report.Metrics, budget);
            status.Acts = actStatuses ?? new List<FxActStatus>(0);

            Dictionary<string, int> runtimeTrackCounts = BuildTrackMultiset(runtimeBp);
            Dictionary<string, int> previewSeenCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, bool> previewOnlyByTag = new Dictionary<string, bool>(StringComparer.Ordinal);
            var trackStatuses = BuildTrackStatusList(
                report,
                recorder,
                runtimeCompiledOk ? runtimeTrackCounts : null,
                previewSeenCounts,
                previewOnlyByTag,
                previewInst);
            status.Tracks = trackStatuses;

            status.SpatialAndFraming = BuildSpatialAndFraming(
                report.Metrics,
                recorder,
                hasSweptBounds,
                sweptMin,
                sweptMax,
                appliedCameraDistance,
                minVisibilityRatio);

            status.VisualHealth = BuildVisualHealth(report.Metrics, deadFrameTimestamps, aoeEvaluated);

            Bounds previewSweptBounds = default;
            if (hasSweptBounds) {
                previewSweptBounds.SetMinMax(sweptMin, sweptMax);
            }

            status.RuntimeParity = BuildRuntimeParity(
                definition,
                previewBp,
                hasSweptBounds,
                previewSweptBounds,
                runtimeCompiledOk,
                runtimeBp,
                runtimeHasBounds,
                runtimeBounds);

            status.HealthVerdict = BuildHealthVerdict(report, status.SpatialAndFraming.FramingStatus);
            report.FxStatus = status;
        }

        private static FxMetadataStatus BuildMetadataStatus(
            string fxId,
            IFxDefinition definition,
            FxBlueprint previewBp,
            FxAuditMetrics metrics,
            List<string> sourceFiles,
            string inferredClassName,
            string inferredExecutionMode) {
            string resolvedMode = inferredExecutionMode;
            if (definition != null) {
                if (definition is IFxScriptedFx) {
                    resolvedMode = "Scripted";
                } else if (definition is IPureFx || definition.ExecutionMode == FxExecutionMode.Pure) {
                    resolvedMode = "Pure";
                } else {
                    resolvedMode = "Compiled";
                }
            } else if (string.IsNullOrEmpty(resolvedMode)) {
                resolvedMode = "Compiled";
            }

            if (definition != null) {
                FxMeta meta = definition.Meta;
                return new FxMetadataStatus {
                    FxId = !string.IsNullOrEmpty(meta.Id) ? meta.Id : (fxId ?? string.Empty),
                    DisplayName = meta.DisplayName ?? string.Empty,
                    ClassName = definition.GetType().Name,
                    Category = meta.Category.ToString(),
                    BudgetTier = meta.BudgetTier.ToString(),
                    ExecutionMode = resolvedMode,
                    Duration = meta.Duration,
                    EffectiveTotalDuration = metrics != null && metrics.EffectiveTotalDuration > 0f
                        ? metrics.EffectiveTotalDuration
                        : meta.Duration,
                    IsLooping = meta.IsLooping,
                    PreviewStage = meta.PreviewStage.ToString(),
                    PreviewFraming = meta.PreviewFraming.ToString(),
                    SourceFiles = sourceFiles != null ? new List<string>(sourceFiles) : new List<string>()
                };
            }

            return new FxMetadataStatus {
                FxId = fxId ?? string.Empty,
                DisplayName = fxId ?? string.Empty,
                ClassName = inferredClassName ?? string.Empty,
                Category = string.Empty,
                BudgetTier = string.Empty,
                ExecutionMode = resolvedMode,
                Duration = 0f,
                EffectiveTotalDuration = 0f,
                IsLooping = false,
                PreviewStage = string.Empty,
                PreviewFraming = string.Empty,
                SourceFiles = sourceFiles != null ? new List<string>(sourceFiles) : new List<string>()
            };
        }

        private static FxBudgetUtilizationStatus BuildBudgetUtilization(
            FxAuditMetrics m,
            FxMetricsBudget b) {
            m ??= new FxAuditMetrics();
            return new FxBudgetUtilizationStatus {
                Emitters = MakeIntBudgetMetric(m.EmitterCount, b.MaxEmitters),
                PeakAliveParticles = MakeIntBudgetMetric(m.PeakAliveParticles, b.MaxAliveParticles),
                DrawCalls = MakeIntBudgetMetric(m.EstimatedDrawCalls, b.MaxDrawCalls),
                P95HardOverdraw = MakeFloatBudgetMetric(m.P95HardOverdrawLayers, b.MaxOverdrawLayers),
                MaxHeightY = MakeFloatBudgetMetric(m.MaxY, b.MaxHeightY),
                MinFloorY = new FxFloorBudgetMetricStatus {
                    Actual = m.MinY,
                    Limit = b.MinFloorY,
                    ClippingDepthMeters = m.MinY < b.MinFloorY ? (b.MinFloorY - m.MinY) : 0f,
                    Exceeded = m.MinY < b.MinFloorY
                },
                CustomShapes2D = MakeIntBudgetMetric(m.CustomShape2DCount, b.MaxCustomShapes2D),
                CustomMeshVertices = MakeIntBudgetMetric(m.TotalCustomMeshVertices, b.MaxCustomMeshVertices),
                CustomMeshTriangles = MakeIntBudgetMetric(m.TotalCustomMeshTriangles, b.MaxCustomMeshTriangles),
                PeakDistortionTracks = MakeIntBudgetMetric(m.PeakDistortionTracks, b.MaxConcurrentDistortionTracks)
            };
        }

        private static FxBudgetMetricStatus MakeIntBudgetMetric(int actual, int limit) {
            float pct = limit > 0 ? (actual / (float)limit) * 100f : 0f;
            return new FxBudgetMetricStatus {
                Actual = actual,
                Limit = limit,
                UtilizationPercent = pct,
                Exceeded = limit > 0 && actual > limit
            };
        }

        private static FxBudgetFloatMetricStatus MakeFloatBudgetMetric(float actual, float limit) {
            float pct = limit > 1e-5f ? (actual / limit) * 100f : 0f;
            return new FxBudgetFloatMetricStatus {
                Actual = actual,
                Limit = limit,
                UtilizationPercent = pct,
                Exceeded = limit > 1e-5f && actual > limit
            };
        }

        private static FxSpatialAndFramingStatus BuildSpatialAndFraming(
            FxAuditMetrics metrics,
            ContinuityRecorder recorder,
            bool hasSweptBounds,
            Vector3 sweptMin,
            Vector3 sweptMax,
            float appliedCameraDistance,
            float minVisibilityRatio) {
            var offscreenList = new List<FxOffscreenTrackStatus>();
            bool clippedTop = false;
            bool clippedBottom = false;
            bool clippedEdges = false;

            IReadOnlyList<string> tags = recorder.OrderedTags;
            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null || hist.VisibleFrames <= 0) {
                    continue;
                }

                if (hist.OffscreenFrames > 0) {
                    offscreenList.Add(new FxOffscreenTrackStatus {
                        Tag = hist.Tag ?? string.Empty,
                        Name = hist.Name ?? string.Empty,
                        Kind = hist.Kind ?? string.Empty,
                        OffscreenFrames = hist.OffscreenFrames,
                        VisibleFrames = hist.VisibleFrames,
                        FirstOffscreenTime = hist.FirstOffscreenTime
                    });
                }

                if (hist.HasScreenBBox) {
                    if (hist.ScreenMaxY > 1.02f) {
                        clippedTop = true;
                    }

                    if (hist.ScreenMinY < -0.02f) {
                        clippedBottom = true;
                    }

                    if (hist.ScreenMinX < -0.02f || hist.ScreenMaxX > 1.02f) {
                        clippedEdges = true;
                    }
                }
            }

            string framingStatus;
            if (metrics.PeakCoverageRatio < minVisibilityRatio) {
                framingStatus = "TooSmall";
            } else if (clippedTop) {
                framingStatus = "ClippedTop";
            } else if (clippedBottom) {
                framingStatus = "ClippedBottom";
            } else if (clippedEdges || offscreenList.Count > 0) {
                framingStatus = "ClippedEdges";
            } else {
                framingStatus = "Fit";
            }

            Vector3 size = hasSweptBounds ? Vector3.Max(Vector3.zero, sweptMax - sweptMin) : Vector3.zero;
            return new FxSpatialAndFramingStatus {
                HasValidBounds = hasSweptBounds,
                BoundsMin = hasSweptBounds ? new[] { sweptMin.x, sweptMin.y, sweptMin.z } : new float[3],
                BoundsMax = hasSweptBounds ? new[] { sweptMax.x, sweptMax.y, sweptMax.z } : new float[3],
                BoundsSize = hasSweptBounds ? new[] { size.x, size.y, size.z } : new float[3],
                BoundsRadius = metrics.BoundsRadius,
                AppliedCameraDistance = appliedCameraDistance,
                PeakViewportCoverage = metrics.PeakCoverageRatio,
                OffscreenTrackCount = offscreenList.Count,
                OffscreenTracks = offscreenList,
                FramingStatus = framingStatus
            };
        }

        private static FxVisualHealthStatus BuildVisualHealth(
            FxAuditMetrics m,
            List<float> deadFrameTimestamps,
            bool aoeEvaluated) {
            m ??= new FxAuditMetrics();
            return new FxVisualHealthStatus {
                MeanLuminance = m.MeanLuminance,
                PeakLuminance = m.PeakLuminance,
                NeutralMeanSaturation = m.NeutralMeanSaturation,
                NeutralBlowoutWhiteRatio = m.NeutralBlowoutWhiteRatio,
                DaylightMeanSaturation = m.DaylightMeanSaturation,
                DaylightContrastDelta = m.DaylightContrastDelta,
                DarkMeanSaturation = m.DarkMeanSaturation,
                DeadFrameCount = m.DeadFrameCount,
                DeadFrameTimestamps = deadFrameTimestamps != null ? new List<float>(deadFrameTimestamps) : new List<float>(),
                Overdraw = new FxOverdrawStatus {
                    PeakHardLayers = m.PeakHardOverdrawLayers,
                    P95HardLayers = m.P95HardOverdrawLayers,
                    MeanHardLayers = m.MeanHardOverdrawLayers,
                    PeakSoftHaloLayers = m.PeakSoftHaloLayers,
                    MeanSoftHaloLayers = m.MeanSoftHaloLayers,
                    RawGeometryPeakLayers = m.PeakRawGeometryOverdrawLayers,
                    ElevatedCoverageRatio = m.OverdrawCoverageRatio,
                    PeakCoverageRatio = m.PeakCoverageRatio,
                    SustainedCameraOcclusionSeconds = m.SustainedCameraOcclusionSeconds
                },
                Continuity = new FxContinuityStatus {
                    AbruptPopCount = m.AbruptPopCount,
                    FlickerCount = m.FlickerCount,
                    TeleportDiscontinuityCount = m.TeleportDiscontinuityCount,
                    ZFightPairCount = m.ZFightPairCount,
                    LoopSeamParticleDelta = m.LoopSeamParticleDelta,
                    LoopSeamPositionDelta = m.LoopSeamPositionDelta
                },
                AoeFootprint = new FxAoeFootprintStatus {
                    Evaluated = aoeEvaluated,
                    CentroidOffset = m.AoeFootprintCentroidOffset,
                    MaxRadius = m.AoeFootprintMaxRadius,
                    SymmetryRatio = m.AoeFootprintSymmetryRatio
                }
            };
        }

        private static List<FxTrackStatus> BuildTrackStatusList(
            FxAuditReport report,
            ContinuityRecorder recorder,
            Dictionary<string, int> runtimeTrackCounts,
            Dictionary<string, int> previewSeenCounts,
            Dictionary<string, bool> previewOnlyByTag,
            FxCompiledInstance previewInst) {
            var list = new List<FxTrackStatus>(report.TrackLifecycles.Count);

            var lifecycleByTag = new Dictionary<string, FxTrackLifecycleSummary>(
                report.TrackLifecycles.Count,
                StringComparer.Ordinal);
            for (int i = 0; i < report.TrackLifecycles.Count; i++) {
                FxTrackLifecycleSummary lc = report.TrackLifecycles[i];
                if (lc != null && !string.IsNullOrEmpty(lc.Tag)) {
                    lifecycleByTag[lc.Tag] = lc;
                }
            }

            IReadOnlyList<string> tags = recorder.OrderedTags;
            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null) {
                    continue;
                }

                lifecycleByTag.TryGetValue(hist.Tag, out FxTrackLifecycleSummary lc);

                bool isPreviewOnly = false;
                if (runtimeTrackCounts != null) {
                    if (string.Equals(hist.Kind, "OuterShell", StringComparison.Ordinal) ||
                        string.Equals(hist.Kind, "PulseEcho", StringComparison.Ordinal)) {
                        isPreviewOnly = ResolveOuterShellPreviewOnly(hist.Tag, previewInst, previewOnlyByTag);
                    } else {
                        string multisetKey = BuildTrackMultisetKey(hist.Kind, hist.Name);
                        previewSeenCounts.TryGetValue(multisetKey, out int seenCount);
                        seenCount++;
                        previewSeenCounts[multisetKey] = seenCount;

                        runtimeTrackCounts.TryGetValue(multisetKey, out int runtimeCount);
                        isPreviewOnly = seenCount > runtimeCount;
                    }
                }

                previewOnlyByTag[hist.Tag] = isPreviewOnly;

                float[] screenBBox = hist.HasScreenBBox
                    ? new[] { hist.ScreenMinX, hist.ScreenMinY, hist.ScreenMaxX, hist.ScreenMaxY }
                    : new float[4];

                list.Add(new FxTrackStatus {
                    Tag = hist.Tag ?? string.Empty,
                    Name = hist.Name ?? string.Empty,
                    Kind = hist.Kind ?? string.Empty,
                    DslMethod = hist.DslMethod ?? string.Empty,
                    ShaderSource = hist.ShaderSource ?? "Custom",
                    CustomShaderId = hist.CustomShaderId ?? string.Empty,
                    RecipeId = hist.RecipeId ?? string.Empty,
                    BlendMode = hist.BlendMode ?? string.Empty,
                    CustomShapeName = hist.CustomShapeName ?? string.Empty,
                    CustomMeshName = hist.CustomMeshName ?? string.Empty,
                    VertexCount = hist.VertexCount,
                    TriangleCount = hist.TriangleCount,
                    PeakParticles = hist.PeakParticles,
                    PeakTrailPoints = hist.PeakTrailPoints,
                    HasValidBounds = hist.HasAccumulatedBounds,
                    WorldBoundsMin = hist.HasAccumulatedBounds
                        ? new[] { hist.BoundsMin.x, hist.BoundsMin.y, hist.BoundsMin.z }
                        : new float[3],
                    WorldBoundsMax = hist.HasAccumulatedBounds
                        ? new[] { hist.BoundsMax.x, hist.BoundsMax.y, hist.BoundsMax.z }
                        : new float[3],
                    HasScreenBBox = hist.HasScreenBBox,
                    ScreenBBoxNorm = screenBBox,
                    OffscreenFrames = hist.OffscreenFrames,
                    VisibleFrames = hist.VisibleFrames,
                    IsClippingFloor = hist.IsClippingFloor,
                    IsPreviewOnly = isPreviewOnly,
                    SourceFile = hist.SourceFile ?? string.Empty,
                    SourceLine = hist.SourceLine,
                    SourceEndLine = hist.SourceEndLine,
                    StartTime = lc != null ? lc.StartTime : 0f,
                    EndTime = lc != null ? lc.EndTime : 0f,
                    ActiveDuration = lc != null ? lc.ActiveDuration : 0f,
                    AlphaStart = lc != null ? lc.AlphaStart : 0f,
                    AlphaPeak = lc != null ? lc.AlphaPeak : Mathf.Max(0f, hist.PeakAlpha),
                    AlphaPreEnd = lc != null ? lc.AlphaPreEnd : 0f,
                    AlphaEnd = lc != null ? lc.AlphaEnd : 0f,
                    FadeOutDurationMs = lc != null ? lc.FadeOutDurationMs : 0f,
                    MeanSaturation = lc != null ? lc.MeanSaturation : hist.MeanSaturation,
                    PeakRadialSpeedMps = lc != null ? lc.PeakRadialSpeedMps : hist.PeakRadialSpeedMps,
                    InitialAccelRatio = lc != null ? lc.InitialAccelRatio : hist.InitialAccelRatio,
                    DecalSilhouetteKind = lc != null ? (lc.DecalSilhouetteKind ?? string.Empty) : (hist.DecalSilhouetteKind ?? string.Empty),
                    DecalRadialPeakCount = lc != null ? lc.DecalRadialPeakCount : hist.DecalRadialPeakCount,
                    DecalOuterRingRatio = lc != null ? lc.DecalOuterRingRatio : hist.DecalOuterRingRatio,
                    DecalAngularFillRatio = lc != null ? lc.DecalAngularFillRatio : hist.DecalAngularFillRatio,
                    DecalAngularUniformity = lc != null ? lc.DecalAngularUniformity : hist.DecalAngularUniformity,
                    DecalFloorLumaLift = lc != null ? lc.DecalFloorLumaLift : hist.DecalFloorLumaLift,
                    DecalOrphanAftermathSeconds = lc != null ? lc.DecalOrphanAftermathSeconds : hist.DecalOrphanAftermathSeconds,
                    HasAbruptPop = hist.HasAbruptPop,
                    FixHint = lc != null ? (lc.FixHint ?? string.Empty) : string.Empty
                });
            }

            return list;
        }

        private static bool ResolveOuterShellPreviewOnly(
            string tag,
            FxCompiledInstance previewInst,
            Dictionary<string, bool> previewOnlyByTag) {
            if (previewInst == null || !TryParseTrackTag(tag, "OS", out int osIdx) || osIdx >= previewInst.CompiledOuterShells.Count) {
                return false;
            }

            FxCompiledOuterShell os = previewInst.CompiledOuterShells[osIdx];
            string parentTag = os.ParentKind switch {
                FxOuterShellParentKind.Shield => $"SH{os.ParentIndex + 1}",
                FxOuterShellParentKind.Mesh3D => $"M{os.ParentIndex + 1}",
                _ => $"BS{os.ParentIndex + 1}"
            };

            return previewOnlyByTag.TryGetValue(parentTag, out bool parentPreviewOnly) && parentPreviewOnly;
        }

        private static FxRuntimeParityStatus BuildRuntimeParity(
            IFxDefinition definition,
            FxBlueprint previewBp,
            bool hasPreviewBounds,
            Bounds previewBounds,
            bool runtimeCompiledOk,
            FxBlueprint runtimeBp,
            bool hasRuntimeBounds,
            Bounds runtimeBounds) {
            int previewCount = CountBlueprintTracks(previewBp);
            int runtimeCount = CountBlueprintTracks(runtimeBp);

            float boundsDelta = 0f;
            if (!runtimeCompiledOk) {
                boundsDelta = 0f;
            } else if (!hasPreviewBounds && !hasRuntimeBounds) {
                boundsDelta = 0f;
            } else if (hasPreviewBounds != hasRuntimeBounds) {
                boundsDelta = hasPreviewBounds ? previewBounds.size.magnitude : runtimeBounds.size.magnitude;
            } else {
                boundsDelta = Mathf.Max(
                    Vector3.Distance(previewBounds.min, runtimeBounds.min),
                    Vector3.Distance(previewBounds.max, runtimeBounds.max));
            }

            var bakeWarnings = new List<string>(4);
            if (!runtimeCompiledOk) {
                bakeWarnings.Add("Runtime branch (ctx.IsPreview=false) failed to compile.");
            }

            FxBlueprint inspectedBp = runtimeBp ?? previewBp;
            IsoFxPrefabBaker.CollectBakeCompatibilityWarnings(
                definition,
                inspectedBp,
                bakeWarnings,
                out bool defBakeCompatible);
            bool bakeCompatible = runtimeCompiledOk && defBakeCompatible;

            if (runtimeCompiledOk && previewCount != runtimeCount) {
                bakeWarnings.Add($"Preview and runtime branches differ by {Math.Abs(runtimeCount - previewCount)} track(s) (preview={previewCount}, runtime={runtimeCount}).");
            }

            return new FxRuntimeParityStatus {
                CompiledOk = runtimeCompiledOk,
                PreviewTrackCount = previewCount,
                RuntimeTrackCount = runtimeCount,
                TrackCountDelta = runtimeCompiledOk ? (runtimeCount - previewCount) : 0,
                BoundsDelta = boundsDelta,
                BakeCompatible = bakeCompatible,
                BakeWarnings = bakeWarnings
            };
        }

        private static FxHealthVerdictStatus BuildHealthVerdict(
            FxAuditReport report,
            string framingStatus) {
            int errorCount = 0;
            int warningCount = 0;
            int advisoryCount = 0;
            bool hasCompileFailure = report.CompilerErrors != null && report.CompilerErrors.Count > 0;

            var orderedFixes = new List<FxActionableFixStatus>(report.Issues.Count);
            var errorFixes = new List<FxActionableFixStatus>(report.Issues.Count);
            var advisoryFixes = new List<FxActionableFixStatus>(report.Issues.Count);
            var seenFixKeys = new HashSet<string>(StringComparer.Ordinal);
            var seenErrorKeys = new HashSet<string>(StringComparer.Ordinal);
            var seenAdvisoryKeys = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < report.Issues.Count; i++) {
                FxAuditIssue issue = report.Issues[i];
                if (issue == null) {
                    continue;
                }

                if (issue.Severity == FxAuditSeverity.Error) {
                    errorCount++;
                    if (string.Equals(issue.Code, "FX_COMPILE_FAILED", StringComparison.Ordinal)) {
                        hasCompileFailure = true;
                    }
                } else if (issue.Severity == FxAuditSeverity.Warning) {
                    warningCount++;
                    advisoryCount++;
                } else {
                    advisoryCount++;
                }
            }

            int compilerErrorCount = 0;
            if (report.CompilerErrors != null) {
                for (int i = 0; i < report.CompilerErrors.Count; i++) {
                    string ce = report.CompilerErrors[i];
                    if (string.IsNullOrWhiteSpace(ce)) {
                        continue;
                    }

                    compilerErrorCount++;
                    string key = "COMPILE:" + ce;
                    var fix = new FxActionableFixStatus {
                        Severity = "Error",
                        Code = "FX_COMPILE_FAILED",
                        Message = ce,
                        FixHint = "Fix the reported compiler error and re-run audit."
                    };
                    if (seenFixKeys.Add(key) && orderedFixes.Count < 10) {
                        orderedFixes.Add(fix);
                    }

                    if (seenErrorKeys.Add(key) && errorFixes.Count < 32) {
                        errorFixes.Add(fix);
                    }
                }
            }

            AddIssuesBySeverity(report.Issues, FxAuditSeverity.Error, seenFixKeys, orderedFixes, maxTotal: 10);

            AddIssuesBySeverity(report.Issues, FxAuditSeverity.Error, seenErrorKeys, errorFixes, maxTotal: 32);

            AddIssuesBySeverity(
                report.Issues,
                FxAuditSeverity.Info,
                seenAdvisoryKeys,
                advisoryFixes,
                maxTotal: 32,
                requiredCodePrefix: "FX_ADV_");
            AddIssuesBySeverity(report.Issues, FxAuditSeverity.Warning, seenAdvisoryKeys, advisoryFixes, maxTotal: 32);
            AddIssuesBySeverity(report.Issues, FxAuditSeverity.Info, seenAdvisoryKeys, advisoryFixes, maxTotal: 32);

            string verdictStatus;
            if (hasCompileFailure) {
                verdictStatus = "CompileFailed";
            } else if (!report.Passed || errorCount > 0) {
                verdictStatus = "FailedAudit";
            } else if (warningCount > 0) {
                verdictStatus = "ReadyWithNotes";
            } else {
                verdictStatus = "Ready";
            }

            return new FxHealthVerdictStatus {
                Status = verdictStatus,
                ErrorCount = errorCount + compilerErrorCount,
                WarningCount = warningCount,
                AdvisoryCount = advisoryCount,
                TopActionableFixes = orderedFixes,
                Errors = errorFixes,
                Advisories = advisoryFixes
            };
        }

        private static void AddIssuesBySeverity(
            List<FxAuditIssue> issues,
            FxAuditSeverity severity,
            HashSet<string> seenKeys,
            List<FxActionableFixStatus> dest,
            int maxTotal,
            string requiredCodePrefix = null) {
            if (issues == null) {
                return;
            }

            for (int i = 0; i < issues.Count && dest.Count < maxTotal; i++) {
                FxAuditIssue issue = issues[i];
                if (issue == null || issue.Severity != severity) {
                    continue;
                }

                if (!string.IsNullOrEmpty(requiredCodePrefix) &&
                    (string.IsNullOrEmpty(issue.Code) ||
                     !issue.Code.StartsWith(requiredCodePrefix, StringComparison.Ordinal))) {
                    continue;
                }

                string dedupKey = $"{issue.Severity}:{issue.Code}:{issue.TrackTag}:{issue.TrackName}:{issue.Line}";
                if (!seenKeys.Add(dedupKey)) {
                    continue;
                }

                dest.Add(new FxActionableFixStatus {
                    Severity = issue.Severity.ToString(),
                    Code = issue.Code ?? string.Empty,
                    TrackTag = issue.TrackTag ?? string.Empty,
                    TrackName = issue.TrackName ?? string.Empty,
                    SourceFile = StripLineSuffix(issue.FilePath),
                    Line = issue.Line,
                    Timestamp = issue.Timestamp,
                    Message = issue.Message ?? string.Empty,
                    FixHint = issue.FixHint ?? string.Empty
                });
            }
        }

        internal static string StripLineSuffix(string filePath) {
            if (string.IsNullOrEmpty(filePath)) {
                return string.Empty;
            }

            int colon = filePath.LastIndexOf(':');
            if (colon > 2 && int.TryParse(filePath.Substring(colon + 1), out _)) {
                return filePath.Substring(0, colon);
            }

            return filePath;
        }

        private static int CountBlueprintTracks(FxBlueprint bp) {
            if (bp == null) {
                return 0;
            }

            return bp.Decals.Count +
                   bp.Emitters.Count +
                   bp.Slashes.Count +
                   bp.Trails.Count +
                   bp.RibbonTrails.Count +
                   bp.Beams.Count +
                   bp.Meshes3D.Count +
                   bp.MeshArrays.Count +
                   bp.Shields.Count +
                   bp.BoundMeshShells.Count +
                   bp.GpuFields.Count +
                   bp.Lights.Count;
        }

        private static Dictionary<string, int> BuildTrackMultiset(FxBlueprint bp) {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (bp == null) {
                return counts;
            }

            for (int i = 0; i < bp.Decals.Count; i++) {
                GroundDecalSpec d = bp.Decals[i];
                string kind = d.Shape == DecalShape.CircleRing ? "GroundRing" : "GroundDecal";
                IncrementMultiset(counts, BuildTrackMultisetKey(kind, d.Name));
            }

            for (int i = 0; i < bp.Emitters.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("Emitter", bp.Emitters[i].Name));
                IncrementMultiset(counts, BuildTrackMultisetKey("SubEmitter", bp.Emitters[i].Name));
            }

            for (int i = 0; i < bp.Slashes.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("SlashArc", bp.Slashes[i].Name));
            }

            for (int i = 0; i < bp.Trails.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("Trail", bp.Trails[i].Name));
            }

            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("RibbonTrail", bp.RibbonTrails[i].Name));
            }

            for (int i = 0; i < bp.Beams.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("Beam", bp.Beams[i].Name));
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("Mesh3D", bp.Meshes3D[i].Name));
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("MeshArray", bp.MeshArrays[i].Name));
            }

            for (int i = 0; i < bp.Shields.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("ShieldSphere", bp.Shields[i].Name));
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("BoundMeshShell", bp.BoundMeshShells[i].Name));
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("GpuField", bp.GpuFields[i].Name));
            }

            for (int i = 0; i < bp.Lights.Count; i++) {
                IncrementMultiset(counts, BuildTrackMultisetKey("PulseLight", bp.Lights[i].Name));
            }

            return counts;
        }

        private static string BuildTrackMultisetKey(string kind, string name) {
            return $"{kind ?? string.Empty}|{name ?? string.Empty}";
        }

        private static void IncrementMultiset(Dictionary<string, int> map, string key) {
            map[key] = map.TryGetValue(key, out int cur) ? cur + 1 : 1;
        }

        private static List<string> NormalizeProjectPaths(IReadOnlyList<string> fullPaths) {
            var list = new List<string>(fullPaths != null ? fullPaths.Count : 0);
            if (fullPaths == null) {
                return list;
            }

            for (int i = 0; i < fullPaths.Count; i++) {
                string norm = (fullPaths[i] ?? string.Empty).Replace('\\', '/');
                int assetsIdx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
                list.Add(assetsIdx >= 0 ? norm.Substring(assetsIdx + 1) : norm);
            }

            return list;
        }
    }
}
