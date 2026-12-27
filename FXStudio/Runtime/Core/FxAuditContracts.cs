using System;
using System.Collections.Generic;
using UnityEngine;

namespace FxStudio.Core {
    public readonly struct FxTrailFrameState {
        public string Name { get; }
        public Vector3 HeadWorldPos { get; }
        public Vector3 TailWorldPos { get; }
        public int PositionCount { get; }
        public float PathLength { get; }

        public FxTrailFrameState(
            string name,
            Vector3 headWorldPos,
            Vector3 tailWorldPos,
            int positionCount,
            float pathLength) {
            Name = name ?? string.Empty;
            HeadWorldPos = headWorldPos;
            TailWorldPos = tailWorldPos;
            PositionCount = positionCount;
            PathLength = pathLength;
        }
    }

    public sealed class FxFrameSnapshot {
        public float TimeSeconds;
        public int AliveParticleCount;
        public Bounds WorldBounds;
        public bool HasValidBounds;
        public Bounds HeroGeometryBounds;
        public bool HasHeroGeometryBounds;
        public readonly List<Vector3> ParticlePositions = new List<Vector3>(256);
        public readonly List<FxTrailFrameState> TrailStates = new List<FxTrailFrameState>(4);

        public void Clear() {
            TimeSeconds = 0f;
            AliveParticleCount = 0;
            WorldBounds = new Bounds(Vector3.zero, Vector3.zero);
            HasValidBounds = false;
            HeroGeometryBounds = new Bounds(Vector3.zero, Vector3.zero);
            HasHeroGeometryBounds = false;
            ParticlePositions.Clear();
            TrailStates.Clear();
        }
    }

    [Serializable]
    public sealed class FxAuditIssue {
        public FxAuditSeverity Severity;
        public string Code;
        public string FilePath;
        public int Line;
        public string Message;
        public string TrackName;
        public string TrackTag;
        public float Timestamp = -1f;
        public string FixHint;
    }

    [Serializable]
    public sealed class FxTrackLifecycleSummary {
        public string Tag;
        public string Name;
        public string Kind;
        public string DslMethod;
        public string SourceLocation;
        public string SourceFile;
        public int SourceLine;
        public int SourceEndLine;
        public float StartTime;
        public float EndTime;
        public float ActiveDuration;
        public float AlphaStart;
        public float AlphaPeak;
        public float AlphaPreEnd;
        public float AlphaEnd;
        public float LastVisibleAlpha;
        public float FadeOutDurationMs;
        public float MinY;
        public float MaxY;
        public float MeanSaturation;
        public float PeakRadialSpeedMps;
        public float InitialAccelRatio;
        public string DecalSilhouetteKind;
        public int DecalRadialPeakCount;
        public float DecalOuterRingRatio;
        public float DecalAngularFillRatio;
        public float DecalAngularUniformity;
        public float DecalFloorLumaLift;
        public float DecalOrphanAftermathSeconds;
        public bool HasAbruptPop;
        public string FixHint;
    }

    [Serializable]
    public sealed class FxAuditMetrics {
        public float Duration;
        public float EffectiveTotalDuration;
        public bool IsLooping;
        public int EmitterCount;
        public int PeakAliveParticles;
        public int EstimatedDrawCalls;
        public float MinY;
        public float MaxY;
        public float BoundsRadius;
        public float LoopSeamPositionDelta;
        public int LoopSeamParticleDelta;
        public float PeakOverdrawLayers;
        public float PeakHardOverdrawLayers;
        public float P95HardOverdrawLayers;
        public float MeanHardOverdrawLayers;
        public float PeakSoftHaloLayers;
        public float MeanSoftHaloLayers;
        public float PeakRawGeometryOverdrawLayers;
        public float OverdrawCoverageRatio;
        public float PeakCoverageRatio;
        public float SustainedCameraOcclusionSeconds;
        public int CustomShape2DCount;
        public int MaxCustomShapeResolution;
        public float MinCustomShapeOccupancy;
        public int CustomMesh3DCount;
        public int TotalCustomMeshVertices;
        public int TotalCustomMeshTriangles;
        public int PeakDistortionTracks;
        public float MeanLuminance;
        public float PeakLuminance;
        public float NeutralMeanSaturation;
        public float NeutralBlowoutWhiteRatio;
        public float DaylightMeanSaturation;
        public float DaylightContrastDelta;
        public float DarkMeanSaturation;
        public float AoeFootprintCentroidOffset;
        public float AoeFootprintMaxRadius;
        public float AoeFootprintSymmetryRatio;
        public bool RuntimeBranchCompiledOk;
        public int AbruptPopCount;
        public int ZFightPairCount;
        public int FlickerCount;
        public int TeleportDiscontinuityCount;
        public int DeadFrameCount;
    }

    [Serializable]
    public sealed class FxAuditReport {
        public string FxId;
        public bool Passed;
        public FxAuditMetrics Metrics = new FxAuditMetrics();
        public List<FxAuditIssue> Issues = new List<FxAuditIssue>();
        public List<FxAuditIssue> Errors = new List<FxAuditIssue>();
        public List<FxAuditIssue> Advisories = new List<FxAuditIssue>();
        public List<FxTrackLifecycleSummary> TrackLifecycles = new List<FxTrackLifecycleSummary>();
        public List<string> CompilerErrors = new List<string>();
        public FxStatusSnapshot FxStatus = new FxStatusSnapshot();

        public void AddIssue(
            FxAuditSeverity severity,
            string code,
            string message,
            string filePath = "",
            int line = 0,
            string trackName = "",
            string trackTag = "",
            float timestamp = -1f,
            string fixHint = "") {
            var issue = new FxAuditIssue {
                Severity = severity,
                Code = code,
                FilePath = filePath ?? string.Empty,
                Line = line,
                Message = message ?? string.Empty,
                TrackName = trackName ?? string.Empty,
                TrackTag = trackTag ?? string.Empty,
                Timestamp = timestamp,
                FixHint = fixHint ?? string.Empty
            };

            Issues.Add(issue);
            if (severity == FxAuditSeverity.Error) {
                Errors.Add(issue);
                Passed = false;
            } else {
                Advisories.Add(issue);
            }
        }

        public void RebuildIssueGroups() {
            Errors.Clear();
            Advisories.Clear();
            for (int i = 0; i < Issues.Count; i++) {
                FxAuditIssue issue = Issues[i];
                if (issue == null) {
                    continue;
                }

                if (issue.Severity == FxAuditSeverity.Error) {
                    Errors.Add(issue);
                    Passed = false;
                } else {
                    Advisories.Add(issue);
                }
            }
        }

        public static string ResolveIssueCategory(FxAuditIssue issue) {
            if (issue == null) {
                return "VisualAdvisory";
            }

            if (issue.Severity == FxAuditSeverity.Error) {
                return "Error";
            }

            string code = issue.Code ?? string.Empty;
            if (code.StartsWith("FX_ADV_", StringComparison.Ordinal)) {
                return "AestheticAdvisory";
            }

            if (IsBudgetAdvisoryCode(code)) {
                return "BudgetAdvisory";
            }

            return "VisualAdvisory";
        }

        private static bool IsBudgetAdvisoryCode(string code) {
            switch (code) {
                case "FX_SIM_EMITTER_BUDGET":
                case "FX_SIM_DRAWCALL_BUDGET":
                case "FX_SIM_PARTICLE_BUDGET":
                case "FX_SIM_HEIGHT_OCCLUSION":
                case "FX_SIM_OVERDRAW_BUDGET":
                case "FX_SIM_SOFT_HALO_OVERDRAW":
                case "FX_SIM_DISTORTION_BUDGET":
                case "FX_SIM_CUSTOM_SHAPE_BUDGET":
                case "FX_SIM_CUSTOM_MESH_BUDGET":
                    return true;
                default:
                    return false;
            }
        }
    }
}
