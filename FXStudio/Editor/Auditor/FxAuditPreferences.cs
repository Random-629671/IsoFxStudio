using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEditor;

namespace FxStudio.Editor.Auditor {
    public enum FxAuditProfile {
        PreviewPreference = 0,
        Strict = 1
    }

    public static class FxAuditPreferences {
        public const string AttachAuditMessagesPrefKey = "FxStudio.AttachAuditMessages";

        private static volatile bool s_attachAuditMessages;

        [InitializeOnLoadMethod]
        private static void InitializeFromEditorPrefs() {
            s_attachAuditMessages = EditorPrefs.GetBool(AttachAuditMessagesPrefKey, false);
        }

        public static bool AttachAuditMessages {
            get => s_attachAuditMessages;
            set {
                s_attachAuditMessages = value;
                EditorPrefs.SetBool(AttachAuditMessagesPrefKey, value);
            }
        }

        public static bool ShouldRunOptionalChecks(FxAuditProfile profile = FxAuditProfile.PreviewPreference) {
            return profile == FxAuditProfile.Strict || AttachAuditMessages;
        }

        public static bool AreOptionalAnomaliesSuppressed(FxAuditProfile profile = FxAuditProfile.PreviewPreference) {
            return !ShouldRunOptionalChecks(profile);
        }

        public static FxAuditReport FilterReportForOutput(
            FxAuditReport report,
            FxAuditProfile profile = FxAuditProfile.PreviewPreference) {
            if (report == null || profile == FxAuditProfile.Strict || AttachAuditMessages) {
                return report;
            }

            var compilerErrors = report.CompilerErrors != null
                ? new List<string>(report.CompilerErrors)
                : new List<string>(0);

            var filteredIssues = new List<FxAuditIssue>(report.Errors != null ? report.Errors.Count : 4);
            var filteredErrors = new List<FxAuditIssue>(report.Errors != null ? report.Errors.Count : 4);
            if (report.Issues != null) {
                for (int i = 0; i < report.Issues.Count; i++) {
                    FxAuditIssue issue = report.Issues[i];
                    if (issue != null && issue.Severity == FxAuditSeverity.Error) {
                        filteredIssues.Add(issue);
                        filteredErrors.Add(issue);
                    }
                }
            }

            bool passed = filteredErrors.Count == 0 && compilerErrors.Count == 0;
            FxStatusSnapshot srcStatus = report.FxStatus;
            var filteredStatus = new FxStatusSnapshot {
                HealthVerdict = BuildFilteredHealthVerdict(filteredErrors, compilerErrors, passed),
                Metadata = srcStatus != null ? srcStatus.Metadata : new FxMetadataStatus { FxId = report.FxId ?? string.Empty },
                CustomAssets = CloneCustomAssetsFiltered(srcStatus != null ? srcStatus.CustomAssets : null),
                BudgetUtilization = srcStatus != null ? srcStatus.BudgetUtilization : new FxBudgetUtilizationStatus(),
                SpatialAndFraming = CloneSpatialAndFramingFiltered(srcStatus != null ? srcStatus.SpatialAndFraming : null),
                VisualHealth = srcStatus != null ? srcStatus.VisualHealth : new FxVisualHealthStatus(),
                Acts = srcStatus != null && srcStatus.Acts != null ? srcStatus.Acts : new List<FxActStatus>(0),
                Tracks = CloneTracksFiltered(srcStatus != null ? srcStatus.Tracks : null),
                RuntimeParity = CloneRuntimeParityFiltered(srcStatus != null ? srcStatus.RuntimeParity : null)
            };

            return new FxAuditReport {
                FxId = report.FxId ?? string.Empty,
                Passed = passed,
                Metrics = report.Metrics ?? new FxAuditMetrics(),
                Issues = filteredIssues,
                Errors = filteredErrors,
                Advisories = new List<FxAuditIssue>(0),
                TrackLifecycles = report.TrackLifecycles != null
                    ? new List<FxTrackLifecycleSummary>(report.TrackLifecycles)
                    : new List<FxTrackLifecycleSummary>(0),
                CompilerErrors = compilerErrors,
                FxStatus = filteredStatus
            };
        }

        private static FxCustomAssetsStatus CloneCustomAssetsFiltered(FxCustomAssetsStatus src) {
            if (src == null) {
                return new FxCustomAssetsStatus();
            }

            var shaders = new List<FxCustomShaderStatus>(src.Shaders != null ? src.Shaders.Count : 0);
            if (src.Shaders != null) {
                for (int i = 0; i < src.Shaders.Count; i++) {
                    FxCustomShaderStatus s = src.Shaders[i];
                    if (s == null) {
                        continue;
                    }

                    shaders.Add(new FxCustomShaderStatus {
                        CustomShaderId = s.CustomShaderId ?? string.Empty,
                        ShaderName = s.ShaderName ?? string.Empty,
                        SnippetPath = s.SnippetPath ?? string.Empty,
                        GeneratedShaderPath = s.GeneratedShaderPath ?? string.Empty,
                        CompiledOk = s.CompiledOk,
                        IsStale = s.IsStale,
                        InCatalog = s.InCatalog,
                        Includes = s.Includes != null ? new List<string>(s.Includes) : new List<string>(0),
                        Directives = s.Directives ?? new FxShaderDirectiveStatus(),
                        Uniforms = s.Uniforms != null ? new List<FxShaderUniformStatus>(s.Uniforms) : new List<FxShaderUniformStatus>(0),
                        Errors = s.Errors != null ? new List<string>(s.Errors) : new List<string>(0),
                        Warnings = new List<string>(0)
                    });
                }
            }

            var meshes3D = new List<FxMesh3DStatus>(src.Meshes3D != null ? src.Meshes3D.Count : 0);
            if (src.Meshes3D != null) {
                for (int i = 0; i < src.Meshes3D.Count; i++) {
                    FxMesh3DStatus m = src.Meshes3D[i];
                    if (m == null) {
                        continue;
                    }

                    meshes3D.Add(new FxMesh3DStatus {
                        Name = m.Name ?? string.Empty,
                        Vertices = m.Vertices,
                        Triangles = m.Triangles,
                        BoundsSize = CopyFloatArray(m.BoundsSize, 3),
                        DegenerateTriangleCount = m.DegenerateTriangleCount,
                        DegenerateRatio = m.DegenerateRatio,
                        MaxSpineKinkAngleDeg = m.MaxSpineKinkAngleDeg,
                        HasTangledSpine = m.HasTangledSpine,
                        SilhouetteSolidity = m.SilhouetteSolidity,
                        MeanSilhouetteOverlap = m.MeanSilhouetteOverlap,
                        HasBlobSilhouette = m.HasBlobSilhouette,
                        UvStretchRatio = m.UvStretchRatio,
                        HasUvStretch = m.HasUvStretch,
                        HasNormalAnomaly = m.HasNormalAnomaly,
                        IsClosedInverted = m.IsClosedInverted,
                        HasAnyError = m.HasAnyError,
                        HasAnyIssue = m.HasAnyError
                    });
                }
            }

            return new FxCustomAssetsStatus {
                Shaders = shaders,
                Includes = src.Includes != null ? new List<FxCustomIncludeStatus>(src.Includes) : new List<FxCustomIncludeStatus>(0),
                Svgs = src.Svgs != null ? new List<FxCustomSvgStatus>(src.Svgs) : new List<FxCustomSvgStatus>(0),
                Shapes2D = src.Shapes2D != null ? new List<FxShape2DStatus>(src.Shapes2D) : new List<FxShape2DStatus>(0),
                Meshes3D = meshes3D
            };
        }

        private static FxSpatialAndFramingStatus CloneSpatialAndFramingFiltered(FxSpatialAndFramingStatus src) {
            if (src == null) {
                return new FxSpatialAndFramingStatus {
                    FramingStatus = "Unchecked"
                };
            }

            return new FxSpatialAndFramingStatus {
                HasValidBounds = src.HasValidBounds,
                BoundsMin = CopyFloatArray(src.BoundsMin, 3),
                BoundsMax = CopyFloatArray(src.BoundsMax, 3),
                BoundsSize = CopyFloatArray(src.BoundsSize, 3),
                BoundsRadius = src.BoundsRadius,
                AppliedCameraDistance = src.AppliedCameraDistance,
                PeakViewportCoverage = src.PeakViewportCoverage,
                OffscreenTrackCount = src.OffscreenTrackCount,
                OffscreenTracks = src.OffscreenTracks != null
                    ? new List<FxOffscreenTrackStatus>(src.OffscreenTracks)
                    : new List<FxOffscreenTrackStatus>(0),
                FramingStatus = !string.IsNullOrEmpty(src.FramingStatus) ? src.FramingStatus : "Unchecked"
            };
        }

        private static List<FxTrackStatus> CloneTracksFiltered(List<FxTrackStatus> src) {
            if (src == null || src.Count == 0) {
                return new List<FxTrackStatus>(0);
            }

            var result = new List<FxTrackStatus>(src.Count);
            for (int i = 0; i < src.Count; i++) {
                FxTrackStatus t = src[i];
                if (t == null) {
                    continue;
                }

                result.Add(new FxTrackStatus {
                    Tag = t.Tag ?? string.Empty,
                    Name = t.Name ?? string.Empty,
                    Kind = t.Kind ?? string.Empty,
                    DslMethod = t.DslMethod ?? string.Empty,
                    ShaderSource = t.ShaderSource ?? "LegacyRecipe",
                    CustomShaderId = t.CustomShaderId ?? string.Empty,
                    RecipeId = t.RecipeId ?? string.Empty,
                    BlendMode = t.BlendMode ?? string.Empty,
                    CustomShapeName = t.CustomShapeName ?? string.Empty,
                    CustomMeshName = t.CustomMeshName ?? string.Empty,
                    VertexCount = t.VertexCount,
                    TriangleCount = t.TriangleCount,
                    PeakParticles = t.PeakParticles,
                    PeakTrailPoints = t.PeakTrailPoints,
                    HasValidBounds = t.HasValidBounds,
                    WorldBoundsMin = CopyFloatArray(t.WorldBoundsMin, 3),
                    WorldBoundsMax = CopyFloatArray(t.WorldBoundsMax, 3),
                    HasScreenBBox = t.HasScreenBBox,
                    ScreenBBoxNorm = CopyFloatArray(t.ScreenBBoxNorm, 4),
                    OffscreenFrames = t.OffscreenFrames,
                    VisibleFrames = t.VisibleFrames,
                    IsClippingFloor = t.IsClippingFloor,
                    IsPreviewOnly = t.IsPreviewOnly,
                    SourceFile = t.SourceFile ?? string.Empty,
                    SourceLine = t.SourceLine,
                    SourceEndLine = t.SourceEndLine,
                    StartTime = t.StartTime,
                    EndTime = t.EndTime,
                    ActiveDuration = t.ActiveDuration,
                    AlphaStart = t.AlphaStart,
                    AlphaPeak = t.AlphaPeak,
                    AlphaPreEnd = t.AlphaPreEnd,
                    AlphaEnd = t.AlphaEnd,
                    FadeOutDurationMs = t.FadeOutDurationMs,
                    MeanSaturation = t.MeanSaturation,
                    PeakRadialSpeedMps = t.PeakRadialSpeedMps,
                    InitialAccelRatio = t.InitialAccelRatio,
                    DecalSilhouetteKind = t.DecalSilhouetteKind ?? string.Empty,
                    DecalRadialPeakCount = t.DecalRadialPeakCount,
                    DecalOuterRingRatio = t.DecalOuterRingRatio,
                    DecalAngularFillRatio = t.DecalAngularFillRatio,
                    DecalAngularUniformity = t.DecalAngularUniformity,
                    DecalFloorLumaLift = t.DecalFloorLumaLift,
                    DecalOrphanAftermathSeconds = t.DecalOrphanAftermathSeconds,
                    HasAbruptPop = t.HasAbruptPop,
                    FixHint = t.FixHint ?? string.Empty
                });
            }

            return result;
        }

        private static FxRuntimeParityStatus CloneRuntimeParityFiltered(FxRuntimeParityStatus src) {
            if (src == null) {
                return new FxRuntimeParityStatus();
            }

            return new FxRuntimeParityStatus {
                CompiledOk = src.CompiledOk,
                PreviewTrackCount = src.PreviewTrackCount,
                RuntimeTrackCount = src.RuntimeTrackCount,
                TrackCountDelta = src.TrackCountDelta,
                BoundsDelta = src.BoundsDelta,
                BakeCompatible = src.BakeCompatible,
                BakeWarnings = new List<string>(0)
            };
        }

        private static float[] CopyFloatArray(float[] src, int len) {
            var dst = new float[len];
            if (src != null) {
                int copyLen = Math.Min(src.Length, len);
                Array.Copy(src, dst, copyLen);
            }

            return dst;
        }

        private static FxHealthVerdictStatus BuildFilteredHealthVerdict(
            List<FxAuditIssue> errorIssues,
            List<string> compilerErrors,
            bool passed) {
            bool hasCompileFailure = compilerErrors != null && compilerErrors.Count > 0;
            var topFixes = new List<FxActionableFixStatus>(errorIssues.Count + (compilerErrors != null ? compilerErrors.Count : 0));
            var errorFixes = new List<FxActionableFixStatus>(errorIssues.Count + (compilerErrors != null ? compilerErrors.Count : 0));
            var seenTopKeys = new HashSet<string>(StringComparer.Ordinal);
            var seenErrorKeys = new HashSet<string>(StringComparer.Ordinal);

            if (compilerErrors != null) {
                for (int i = 0; i < compilerErrors.Count; i++) {
                    string ce = compilerErrors[i];
                    if (string.IsNullOrWhiteSpace(ce)) {
                        continue;
                    }

                    string key = "COMPILE:" + ce;
                    var fix = new FxActionableFixStatus {
                        Severity = "Error",
                        Code = "FX_COMPILE_FAILED",
                        Message = ce,
                        FixHint = "Fix the reported compiler error and re-run audit."
                    };

                    if (seenTopKeys.Add(key) && topFixes.Count < 10) {
                        topFixes.Add(fix);
                    }

                    if (seenErrorKeys.Add(key) && errorFixes.Count < 32) {
                        errorFixes.Add(fix);
                    }
                }
            }

            for (int i = 0; i < errorIssues.Count; i++) {
                FxAuditIssue issue = errorIssues[i];
                if (string.Equals(issue.Code, "FX_COMPILE_FAILED", StringComparison.Ordinal)) {
                    hasCompileFailure = true;
                }

                string dedupKey = $"{issue.Severity}:{issue.Code}:{issue.TrackTag}:{issue.TrackName}:{issue.Line}";
                var fix = new FxActionableFixStatus {
                    Severity = issue.Severity.ToString(),
                    Code = issue.Code ?? string.Empty,
                    TrackTag = issue.TrackTag ?? string.Empty,
                    TrackName = issue.TrackName ?? string.Empty,
                    SourceFile = IsoFxSimAuditor.StripLineSuffix(issue.FilePath),
                    Line = issue.Line,
                    Timestamp = issue.Timestamp,
                    Message = issue.Message ?? string.Empty,
                    FixHint = issue.FixHint ?? string.Empty
                };

                if (seenTopKeys.Add(dedupKey) && topFixes.Count < 10) {
                    topFixes.Add(fix);
                }

                if (seenErrorKeys.Add(dedupKey) && errorFixes.Count < 32) {
                    errorFixes.Add(fix);
                }
            }

            int compilerErrorCount = 0;
            if (compilerErrors != null) {
                for (int i = 0; i < compilerErrors.Count; i++) {
                    if (!string.IsNullOrWhiteSpace(compilerErrors[i])) {
                        compilerErrorCount++;
                    }
                }
            }

            int errorCount = errorIssues.Count + compilerErrorCount;
            string verdictStatus = hasCompileFailure
                ? "CompileFailed"
                : (!passed || errorCount > 0 ? "FailedAudit" : "Ready");

            return new FxHealthVerdictStatus {
                Status = verdictStatus,
                ErrorCount = errorCount,
                WarningCount = 0,
                AdvisoryCount = 0,
                TopActionableFixes = topFixes,
                Errors = errorFixes,
                Advisories = new List<FxActionableFixStatus>(0)
            };
        }
    }
}
