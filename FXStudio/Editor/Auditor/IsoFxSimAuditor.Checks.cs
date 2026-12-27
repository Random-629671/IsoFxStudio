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
    public static partial class IsoFxSimAuditor {
        private const float SparseShapeOccupancyThreshold = 0.12f;
        private static readonly string[] ThinOpenRibbonTrackNameTokens = {
            "ribbon", "slash", "claw", "arc", "strip", "swipe", "blade",
            "tear", "crescent", "sheet", "wave", "ring", "flare", "flash", "spark"
        };
        private static readonly string[] GearPeriodicityExemptNameTokens = {
            "rune", "sigil", "magic", "clock", "gear", "portal"
        };

        private readonly struct DistortionWindow {
            public float Start { get; }
            public float End { get; }
            public bool AlwaysActive { get; }

            public DistortionWindow(float start, float end, bool alwaysActive) {
                Start = start;
                End = end;
                AlwaysActive = alwaysActive;
            }
        }

        internal readonly struct EnergySample {
            public float Time { get; }
            public float ParticleEnergy { get; }
            public float MeshEnergy { get; }
            public float LightEnergy { get; }

            public EnergySample(float time, float particleEnergy, float meshEnergy, float lightEnergy) {
                Time = time;
                ParticleEnergy = particleEnergy;
                MeshEnergy = meshEnergy;
                LightEnergy = lightEnergy;
            }
        }

        private static bool IsDistortionOrOpaqueSamplingTrack(
            string ownerTypeName,
            string customShaderName) {
            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                return FxCustomShaderGenerator.DoesSnippetRequireOpaque(ownerTypeName, customShaderName);
            }

            return false;
        }

        private static void CheckDistortionBudget(
            FxBlueprint bp,
            FxMetricsBudget budget,
            FxAuditReport report) {
            var windows = new List<DistortionWindow>(4);
            float metaDur = Mathf.Max(0.05f, bp.Meta.Duration);
            string ownerTypeName = bp.OwnerDefinitionTypeName;

            for (int i = 0; i < bp.Emitters.Count; i++) {
                EmitterSpec e = bp.Emitters[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, e.CustomShaderName)) {
                    continue;
                }

                float end = e.StartDelay + Mathf.Max(0.05f, e.Duration) + e.LifetimeRange.y;
                windows.Add(new DistortionWindow(e.StartDelay, end, e.Looping));
            }

            for (int i = 0; i < bp.Decals.Count; i++) {
                GroundDecalSpec d = bp.Decals[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, d.CustomShaderName)) {
                    continue;
                }

                windows.Add(new DistortionWindow(d.StartTime, d.StartTime + Mathf.Max(0.02f, d.Duration), d.Looping));
            }

            for (int i = 0; i < bp.Slashes.Count; i++) {
                SlashSpec s = bp.Slashes[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, s.CustomShaderName)) {
                    continue;
                }

                windows.Add(new DistortionWindow(s.StartTime, s.StartTime + Mathf.Max(0.03f, s.Duration), false));
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                Mesh3DSpec m = bp.Meshes3D[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, m.CustomShaderName)) {
                    continue;
                }

                int copies = 1 + (m.OuterShells != null ? m.OuterShells.Count : 0) + (m.PulseEcho != null ? m.PulseEcho.EchoCount : 0);
                for (int c = 0; c < copies; c++) {
                    windows.Add(new DistortionWindow(m.StartTime, m.StartTime + Mathf.Max(0.02f, m.Duration), m.Looping));
                }
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                TrackArraySpec a = bp.MeshArrays[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, a.CustomShaderName)) {
                    continue;
                }

                int count = Mathf.Clamp(a.Count, 1, TrackArraySpec.MaxInstanceCount);
                bool isBilateral = a.LayoutKind == ArrayLayoutKind.Line && a.BilateralPairs;
                int maxIdx = Mathf.Max(0, (isBilateral ? Mathf.Max(1, (count + 1) / 2) : count) - 1);
                float itemDur = a.ItemDuration > 0f ? a.ItemDuration : Mathf.Max(0.02f, a.Duration);
                float end = a.StartTime + maxIdx * Mathf.Max(0f, a.StaggerDelay) + itemDur;
                windows.Add(new DistortionWindow(a.StartTime, end, a.Looping));
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                BoundMeshShellSpec b = bp.BoundMeshShells[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, b.CustomShaderName)) {
                    continue;
                }

                int copies = 1 + (b.OuterShells != null ? b.OuterShells.Count : 0) + (b.PulseEcho != null ? b.PulseEcho.EchoCount : 0);
                for (int c = 0; c < copies; c++) {
                    windows.Add(new DistortionWindow(b.StartTime, b.StartTime + Mathf.Max(0.02f, b.Duration), b.Looping));
                }
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                GpuFieldSpec gf = bp.GpuFields[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, gf.CustomShaderName)) {
                    continue;
                }

                windows.Add(new DistortionWindow(
                    gf.StartTime,
                    gf.StartTime + Mathf.Max(0.02f, gf.Duration) + Mathf.Max(0f, gf.AftermathTailDuration),
                    gf.Looping));
            }

            for (int i = 0; i < bp.Beams.Count; i++) {
                BeamSpec b = bp.Beams[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, b.CustomShaderName)) {
                    continue;
                }

                windows.Add(new DistortionWindow(b.StartTime, b.StartTime + Mathf.Max(0.02f, b.Duration), b.Looping));
            }

            for (int i = 0; i < bp.Trails.Count; i++) {
                TrailSpec t = bp.Trails[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, t.CustomShaderName)) {
                    continue;
                }

                float start = t.HasWindow ? t.StartTime : 0f;
                float end = t.HasWindow ? t.StartTime + Mathf.Max(0.02f, t.Duration) + t.TrailTime : metaDur;
                windows.Add(new DistortionWindow(start, end, !t.HasWindow && bp.Meta.IsLooping));
            }

            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                RibbonTrailSpec r = bp.RibbonTrails[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, r.CustomShaderName)) {
                    continue;
                }

                float start = r.HasWindow ? r.StartTime : 0f;
                float end = r.HasWindow ? r.StartTime + Mathf.Max(0.02f, r.Duration) + r.TrailTime : metaDur;
                windows.Add(new DistortionWindow(start, end, !r.HasWindow && bp.Meta.IsLooping));
            }

            for (int i = 0; i < bp.Shields.Count; i++) {
                ShieldSpec s = bp.Shields[i];
                if (!IsDistortionOrOpaqueSamplingTrack(ownerTypeName, s.CustomShaderName)) {
                    continue;
                }

                int copies = 1 + (s.OuterShells != null ? s.OuterShells.Count : 0) + (s.PulseEcho != null ? s.PulseEcho.EchoCount : 0);
                for (int c = 0; c < copies; c++) {
                    windows.Add(new DistortionWindow(0f, metaDur, true));
                }
            }

            if (windows.Count == 0) {
                report.Metrics.PeakDistortionTracks = 0;
                return;
            }

            int peakConcurrent = 0;
            for (int i = 0; i < windows.Count; i++) {
                float sampleT = windows[i].Start + 1e-4f;
                int count = CountActiveWindowsAtTime(windows, sampleT);
                if (count > peakConcurrent) {
                    peakConcurrent = count;
                }
            }

            const int samples = 30;
            for (int s = 0; s <= samples; s++) {
                float t = (s / (float)samples) * metaDur;
                int count = CountActiveWindowsAtTime(windows, t);
                if (count > peakConcurrent) {
                    peakConcurrent = count;
                }
            }

            report.Metrics.PeakDistortionTracks = peakConcurrent;
            int limit = Math.Max(1, budget.MaxConcurrentDistortionTracks);
            if (peakConcurrent > limit) {
                bool isAdvisoryBudget = FxMetricsBudget.IsAdvisoryBudgetTier(bp.Meta.BudgetTier);
                string fix = "Stagger distortion track windows, remove unnecessary @RequireOpaque directives, or raise Meta.BudgetTier.";
                report.AddIssue(
                    isAdvisoryBudget ? FxAuditSeverity.Warning : FxAuditSeverity.Error,
                    "FX_SIM_DISTORTION_BUDGET",
                    FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, $"PeakDistortionTracks={peakConcurrent}", $"Limit<={limit} ({bp.Meta.BudgetTier})", fix),
                    fixHint: fix);
            }
        }

        private static int CountActiveWindowsAtTime(List<DistortionWindow> windows, float t) {
            int count = 0;
            for (int i = 0; i < windows.Count; i++) {
                DistortionWindow w = windows[i];
                if (w.AlwaysActive || (t >= w.Start && t <= w.End)) {
                    count++;
                }
            }

            return count;
        }

        private static bool CheckCustomShapesAndMeshes(
            FxBlueprint bp,
            FxMetricsBudget budget,
            FxAuditReport report,
            List<FxShape2DStatus> outShapeStatuses,
            List<FxMesh3DStatus> outMeshStatuses) {
            bool hasFailure = false;
            bool isAdvisoryBudget = FxMetricsBudget.IsAdvisoryBudgetTier(bp.Meta.BudgetTier);
            int shapeCount = bp.CustomShapes2D.Count;
            int meshCount = bp.CustomMeshes3D.Count;

            report.Metrics.CustomShape2DCount = shapeCount;
            report.Metrics.CustomMesh3DCount = meshCount;

            if (shapeCount > budget.MaxCustomShapes2D) {
                FxAuditSeverity sev = isAdvisoryBudget
                    ? FxAuditSeverity.Info
                    : (shapeCount > budget.MaxCustomShapes2D * 2
                        ? FxAuditSeverity.Error
                        : FxAuditSeverity.Warning);
                if (sev == FxAuditSeverity.Error) {
                    hasFailure = true;
                }

                string shapeFix = "Pack multiple masks into RGBA channels via Shape2DChannelMode.IndependentRgba or raise Meta.BudgetTier.";
                report.AddIssue(
                    sev,
                    "FX_SIM_CUSTOM_SHAPE_BUDGET",
                    FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, $"CustomShapes2D={shapeCount}", $"Limit<={budget.MaxCustomShapes2D} ({bp.Meta.BudgetTier})", shapeFix),
                    fixHint: shapeFix);
            }

            int maxShapeRes = 0;
            float minOccupancy = float.PositiveInfinity;

            for (int i = 0; i < shapeCount; i++) {
                CustomShape2DSpec spec = bp.CustomShapes2D[i];
                if (spec.Resolution > maxShapeRes) {
                    maxShapeRes = spec.Resolution;
                }

                if (spec.Resolution > budget.MaxCustomShapeResolution) {
                    FxAuditSeverity resSev = isAdvisoryBudget
                        ? FxAuditSeverity.Info
                        : (spec.Resolution > budget.MaxCustomShapeResolution * 2
                            ? FxAuditSeverity.Error
                            : FxAuditSeverity.Warning);
                    if (resSev == FxAuditSeverity.Error) {
                        hasFailure = true;
                    }

                    string resFix = $"Lower CustomShape2D '{spec.Name}' resolution to <= {budget.MaxCustomShapeResolution}px or raise Meta.BudgetTier.";
                    report.AddIssue(
                        resSev,
                        "FX_SIM_CUSTOM_SHAPE_BUDGET",
                        FormatCriticIssueMessage("Shape2D", spec.Name, string.Empty, $"Resolution={spec.Resolution}px", $"Limit<={budget.MaxCustomShapeResolution}px ({bp.Meta.BudgetTier})", resFix),
                        trackName: spec.Name,
                        fixHint: resFix);
                }

                ShapeTextureHandle handle = default;
                try {
                    if (!spec.IsRamp && spec.Frames != null) {
                        CheckShape2DRepeatRadialOrder(spec, report);
                    }

                    handle = FxShapeCache.Acquire2D(spec);
                    int activePixels = handle.Metrics.ActivePixelCount;
                    float occ = handle.Metrics.OccupancyRatio;
                    Rect tight = handle.Metrics.TightUvBounds;

                    outShapeStatuses?.Add(new FxShape2DStatus {
                        Name = spec.Name ?? string.Empty,
                        Resolution = spec.Resolution,
                        Width = handle.Metrics.Width > 0 ? handle.Metrics.Width : spec.Width,
                        Height = handle.Metrics.Height > 0 ? handle.Metrics.Height : spec.Height,
                        GridCols = spec.GridCols,
                        GridRows = spec.GridRows,
                        IsFlipbook = spec.IsFlipbook,
                        IsRamp = spec.IsRamp,
                        ActivePixelCount = activePixels,
                        OccupancyRatio = occ,
                        TightUvBounds = new[] { tight.xMin, tight.yMin, tight.xMax, tight.yMax }
                    });

                    if (occ < minOccupancy) {
                        minOccupancy = occ;
                    }

                    if (activePixels <= 0) {
                        hasFailure = true;
                        string emptyFix = "Check ViewBox/coordinates and ensure at least one SDF/path command draws inside the canvas.";
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_SIM_CUSTOM_SHAPE_EMPTY",
                            FormatCriticIssueMessage("Shape2D", spec.Name, string.Empty, "ActivePixels=0", "ActivePixels>0", emptyFix),
                            trackName: spec.Name,
                            fixHint: emptyFix);
                    } else if (occ < SparseShapeOccupancyThreshold && !spec.IsRamp) {
                        string sparseFix = "Use .AutoFit() or tighten ViewBox/stroke width to increase active UV occupancy.";
                        report.AddIssue(
                            FxAuditSeverity.Info,
                            "FX_SIM_CUSTOM_SHAPE_SPARSE",
                            FormatCriticIssueMessage("Shape2D", spec.Name, string.Empty, FormattableString.Invariant($"Occupancy={occ * 100f:0.0}%"), FormattableString.Invariant($"Limit>={SparseShapeOccupancyThreshold * 100f:0}%"), sparseFix),
                            trackName: spec.Name,
                            fixHint: sparseFix);
                    }

                    if (handle.IsValid && handle.Texture != null && handle.Texture.isReadable && ContainsStaticFractureKeyword(spec.Name)) {
                        const int grid = 16;
                        float sumR = 0f;
                        float sumG = 0f;
                        for (int gy = 0; gy < grid; gy++) {
                            float v = (gy + 0.5f) / grid;
                            for (int gx = 0; gx < grid; gx++) {
                                float u = (gx + 0.5f) / grid;
                                Color px = handle.Texture.GetPixelBilinear(u, v);
                                sumR += px.r;
                                sumG += px.g;
                            }
                        }

                        float invSamples = 1f / (grid * grid);
                        float meanR = sumR * invSamples;
                        float meanG = sumG * invSamples;
                        if (meanR > 0.70f && meanG > 0.70f) {
                            const string satFix = "Check smoothstep argument order or lower stroke/mask density so cracks remain sparse over dark background.";
                            report.AddIssue(
                                FxAuditSeverity.Warning,
                                "FX_SIM_CUSTOM_SHAPE_SATURATED",
                                FormatCriticIssueMessage("Shape2D", spec.Name, string.Empty, FormattableString.Invariant($"Crack/fracture texture channels saturated (meanR={meanR:0.00}, meanG={meanG:0.00}) -> renders as solid blob"), "meanR/meanG <= 0.70", satFix),
                                trackName: spec.Name,
                                fixHint: satFix);
                        }
                    }
                } catch (FxStudioBuildException ex) {
                    hasFailure = true;
                    outShapeStatuses?.Add(new FxShape2DStatus {
                        Name = spec.Name ?? string.Empty,
                        Resolution = spec.Resolution,
                        Width = spec.Width,
                        Height = spec.Height,
                        GridCols = spec.GridCols,
                        GridRows = spec.GridRows,
                        IsFlipbook = spec.IsFlipbook,
                        IsRamp = spec.IsRamp
                    });

                    bool isEmptyError = ex.Message.IndexOf("0 visible pixels", StringComparison.OrdinalIgnoreCase) >= 0;
                    string exFix = isEmptyError
                        ? "Ensure SDF/SVG commands draw inside the canvas bounds."
                        : "Fix the reported CustomShape2D build exception.";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        isEmptyError ? "FX_SIM_CUSTOM_SHAPE_EMPTY" : "FX_SIM_COMPILE_FAILED",
                        ex.Message,
                        trackName: spec.Name,
                        fixHint: exFix);
                } finally {
                    if (handle.IsValid) {
                        FxShapeCache.Release2D(handle.ContentHash);
                    }
                }
            }

            report.Metrics.MaxCustomShapeResolution = maxShapeRes;
            report.Metrics.MinCustomShapeOccupancy = float.IsPositiveInfinity(minOccupancy) ? 0f : minOccupancy;

            int totalMeshVerts = 0;
            int totalMeshTris = 0;

            for (int i = 0; i < meshCount; i++) {
                CustomMesh3DSpec meshSpec = bp.CustomMeshes3D[i];
                ShapeMeshHandle meshHandle = default;
                try {
                    meshHandle = FxShapeCache.AcquireMesh3D(meshSpec);
                    totalMeshVerts += meshHandle.Metrics.VertexCount;
                    totalMeshTris += meshHandle.Metrics.TriangleCount;

                    if (FxMesh3DSanityAuditor.AnalyzeAndReport(meshSpec, meshHandle.Mesh, report, out Mesh3DSanityReport sanity, budget, isAdvisoryBudget)) {
                        hasFailure = true;
                    }

                    Vector3 bSz = meshHandle.Metrics.BoundsSize;
                    outMeshStatuses?.Add(new FxMesh3DStatus {
                        Name = meshSpec.Name ?? string.Empty,
                        Vertices = sanity.VertexCount,
                        Triangles = sanity.TriangleCount,
                        BoundsSize = new[] { bSz.x, bSz.y, bSz.z },
                        DegenerateTriangleCount = sanity.DegenerateTriangleCount,
                        DegenerateRatio = sanity.DegenerateRatio,
                        MaxSpineKinkAngleDeg = sanity.MaxSpineKinkAngleDeg,
                        HasTangledSpine = sanity.HasTangledSpine,
                        SilhouetteSolidity = sanity.SilhouetteSolidity,
                        MeanSilhouetteOverlap = sanity.MeanSilhouetteOverlap,
                        HasBlobSilhouette = sanity.HasBlobSilhouette,
                        UvStretchRatio = sanity.UvStretchRatio,
                        HasUvStretch = sanity.HasUvStretch,
                        HasNormalAnomaly = sanity.HasNormalAnomaly,
                        IsClosedInverted = sanity.IsClosedInverted,
                        HasAnyError = sanity.HasAnyError,
                        HasAnyIssue = sanity.HasAnyIssue
                    });
                } catch (FxStudioBuildException ex) {
                    hasFailure = true;
                    outMeshStatuses?.Add(new FxMesh3DStatus {
                        Name = meshSpec.Name ?? string.Empty,
                        HasAnyError = true,
                        HasAnyIssue = true
                    });

                    bool isBudgetError =
                        ex.Message.IndexOf("vertex count", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ex.Message.IndexOf("triangle count", StringComparison.OrdinalIgnoreCase) >= 0;
                    string exFix = isBudgetError
                        ? "Simplify mesh segments/radial repeats or raise Meta.BudgetTier."
                        : "Fix the reported CustomMesh3D build exception.";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        isBudgetError ? "FX_SIM_CUSTOM_MESH_BUDGET" : "FX_SIM_COMPILE_FAILED",
                        ex.Message,
                        trackName: meshSpec.Name,
                        fixHint: exFix);
                } finally {
                    if (meshHandle.IsValid) {
                        FxShapeCache.ReleaseMesh3D(meshHandle.ContentHash);
                    }
                }
            }

            report.Metrics.TotalCustomMeshVertices = totalMeshVerts;
            report.Metrics.TotalCustomMeshTriangles = totalMeshTris;

            if (totalMeshVerts > budget.MaxCustomMeshVertices ||
                totalMeshTris > budget.MaxCustomMeshTriangles) {
                bool severe = !isAdvisoryBudget &&
                              (totalMeshVerts > budget.MaxCustomMeshVertices * 2 ||
                               totalMeshTris > budget.MaxCustomMeshTriangles * 2);
                if (severe) {
                    hasFailure = true;
                }

                FxAuditSeverity meshBudgetSev = isAdvisoryBudget
                    ? FxAuditSeverity.Info
                    : (severe ? FxAuditSeverity.Error : FxAuditSeverity.Warning);
                string meshFix = "Reduce segment counts / RepeatRadial counts on CustomMesh3D specs or raise Meta.BudgetTier.";
                report.AddIssue(
                    meshBudgetSev,
                    "FX_SIM_CUSTOM_MESH_BUDGET",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        bp.Meta.Id,
                        string.Empty,
                        $"Verts={totalMeshVerts}, Tris={totalMeshTris}",
                        $"Verts<={budget.MaxCustomMeshVertices}, Tris<={budget.MaxCustomMeshTriangles} ({bp.Meta.BudgetTier})",
                        meshFix),
                    fixHint: meshFix);
            }

            return hasFailure;
        }

        private static void CheckLoopSeam(
            FxCompiledInstance instance,
            FxBlueprint bp,
            FxFrameSnapshot snapStart,
            FxFrameSnapshot snapPreEnd,
            FxFrameSnapshot snapEnd,
            SimAuditOptions options,
            FxAuditReport report) {
            int maxParticleDelta = Mathf.Max(
                Mathf.Abs(snapEnd.AliveParticleCount - snapStart.AliveParticleCount),
                Mathf.Abs(snapStart.AliveParticleCount - snapPreEnd.AliveParticleCount));

            float posDeltaEnd = snapStart.HasValidBounds && snapEnd.HasValidBounds
                ? Vector3.Distance(snapStart.WorldBounds.center, snapEnd.WorldBounds.center) +
                  Vector3.Distance(snapStart.WorldBounds.size, snapEnd.WorldBounds.size) * 0.5f
                : 0f;

            float posDeltaPre = snapStart.HasValidBounds && snapPreEnd.HasValidBounds
                ? Vector3.Distance(snapStart.WorldBounds.center, snapPreEnd.WorldBounds.center)
                : 0f;

            float maxPosDelta = Mathf.Max(posDeltaEnd, posDeltaPre);

            report.Metrics.LoopSeamParticleDelta = maxParticleDelta;
            report.Metrics.LoopSeamPositionDelta = maxPosDelta;

            int allowedParticleDelta = Mathf.Max(
                options.LoopSeamMinParticleTolerance,
                Mathf.CeilToInt(report.Metrics.PeakAliveParticles * 0.20f));

            float wrapTime = Mathf.Max(0.05f, bp.Meta.Duration);

            if (instance.HasSimulatedSystems) {
                if (maxParticleDelta > allowedParticleDelta) {
                    string loopFix = "Ensure looping emitters use constant RateOverTime or wrap-symmetric bursts with prewarm-friendly lifetimes.";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, $"LoopParticleDelta={maxParticleDelta}", $"Limit<={allowedParticleDelta}", loopFix),
                        timestamp: wrapTime,
                        fixHint: loopFix);
                } else if (snapStart.HasValidBounds && !snapPreEnd.HasValidBounds) {
                    string loopFix = "Keep at least one looping visual or emitter active through the end of the cycle before wrapping to t=0.";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, "BoundsPreEnd=Empty while BoundsStart=Valid", "Continuous bounds across wrap", loopFix),
                        timestamp: wrapTime,
                        fixHint: loopFix);
                } else if (maxPosDelta > options.LoopSeamBoundsTolerance) {
                    string loopFix = "Match start/end positions and curve tangents across the loop boundary (t=0 == t=1).";
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, $"LoopBoundsDelta={maxPosDelta:0.00}m", $"Limit<={options.LoopSeamBoundsTolerance:0.00}m", loopFix),
                        timestamp: wrapTime,
                        fixHint: loopFix);
                }
            }

            const string curveSeamFix = "Match curve values at t=0 and t=1 (or fade AlphaCurve to 0 at both boundaries).";

            for (int i = 0; i < bp.Decals.Count; i++) {
                GroundDecalSpec d = bp.Decals[i];
                if (!d.Looping || IsAlphaZeroAtBoundaries(d.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(d.AlphaCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(d.ScaleCurve, options.LoopSeamCurveTolerance)) {
                    string tag = $"D{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, d.Name, string.Empty, "AlphaCurve/ScaleCurve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: d.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.Shields.Count; i++) {
                ShieldSpec s = bp.Shields[i];
                if (IsAlphaZeroAtBoundaries(s.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(s.AlphaCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(s.ScaleCurve, options.LoopSeamCurveTolerance)) {
                    string tag = $"SH{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, s.Name, string.Empty, "AlphaCurve/ScaleCurve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: s.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.Beams.Count; i++) {
                BeamSpec b = bp.Beams[i];
                if (!b.Looping || IsAlphaZeroAtBoundaries(b.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(b.AlphaCurve, options.LoopSeamCurveTolerance)) {
                    string tag = $"B{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, b.Name, string.Empty, "AlphaCurve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: b.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                Mesh3DSpec m = bp.Meshes3D[i];
                if (!m.Looping || IsAlphaZeroAtBoundaries(m.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(m.AlphaCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(m.ScaleCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(m.ScaleCurveX, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(m.ScaleCurveY, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(m.ScaleCurveZ, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(m.RotationCurveX, options.LoopSeamCurveTolerance * 45f, isAngle: true) ||
                    HasCurveDiscontinuity(m.RotationCurveY, options.LoopSeamCurveTolerance * 45f, isAngle: true) ||
                    HasCurveDiscontinuity(m.RotationCurveZ, options.LoopSeamCurveTolerance * 45f, isAngle: true)) {
                    string tag = $"M{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, m.Name, string.Empty, "Alpha/Scale/Rotation curve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: m.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                TrackArraySpec a = bp.MeshArrays[i];
                if (!a.Looping || IsAlphaZeroAtBoundaries(a.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(a.AlphaCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(a.ScaleCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(a.ScaleCurveX, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(a.ScaleCurveY, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(a.ScaleCurveZ, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(a.RotationCurveX, options.LoopSeamCurveTolerance * 45f, isAngle: true) ||
                    HasCurveDiscontinuity(a.RotationCurveY, options.LoopSeamCurveTolerance * 45f, isAngle: true) ||
                    HasCurveDiscontinuity(a.RotationCurveZ, options.LoopSeamCurveTolerance * 45f, isAngle: true)) {
                    string tag = $"MA{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, a.Name, string.Empty, "Alpha/Scale/Rotation curve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: a.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                BoundMeshShellSpec bms = bp.BoundMeshShells[i];
                if (!bms.Looping || IsAlphaZeroAtBoundaries(bms.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(bms.AlphaCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(bms.ScaleCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(bms.ScaleCurveX, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(bms.ScaleCurveY, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(bms.ScaleCurveZ, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(bms.RotationCurveX, options.LoopSeamCurveTolerance * 45f, isAngle: true) ||
                    HasCurveDiscontinuity(bms.RotationCurveY, options.LoopSeamCurveTolerance * 45f, isAngle: true) ||
                    HasCurveDiscontinuity(bms.RotationCurveZ, options.LoopSeamCurveTolerance * 45f, isAngle: true)) {
                    string tag = $"BS{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, bms.Name, string.Empty, "Alpha/Scale/Rotation curve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: bms.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                GpuFieldSpec gf = bp.GpuFields[i];
                if (!gf.Looping || IsAlphaZeroAtBoundaries(gf.AlphaCurve)) {
                    continue;
                }

                if (HasCurveDiscontinuity(gf.AlphaCurve, options.LoopSeamCurveTolerance) ||
                    HasCurveDiscontinuity(gf.ScaleCurve, options.LoopSeamCurveTolerance)) {
                    string tag = $"GF{i + 1}";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, gf.Name, string.Empty, "AlphaCurve/ScaleCurve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", curveSeamFix),
                        trackName: gf.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: curveSeamFix);
                }
            }

            for (int i = 0; i < bp.Lights.Count; i++) {
                LightSpec l = bp.Lights[i];
                if (HasCurveDiscontinuity(l.IntensityCurve, options.LoopSeamCurveTolerance)) {
                    string tag = $"L{i + 1}";
                    string lightFix = "Match IntensityCurve values at t=0 and t=1 for seamless lighting wrap.";
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_LOOP_SEAM",
                        FormatCriticIssueMessage(tag, l.Name, string.Empty, "IntensityCurve discontinuity between t=0 and t=1", $"Delta<={options.LoopSeamCurveTolerance:0.00}", lightFix),
                        trackName: l.Name,
                        trackTag: tag,
                        timestamp: wrapTime,
                        fixHint: lightFix);
                }
            }
        }

        private static List<FxActStatus> CheckHitSyncAndTiming(
            IsoStagingRig rig,
            FxCompiledInstance instance,
            FxBlueprint bp,
            FxTimeDriver driver,
            uint safeSeed,
            TrackSourceMap sourceMap,
            IReadOnlyList<EnergySample> energySamples,
            bool runOptionalChecks,
            FxAuditReport report) {
            if (runOptionalChecks) {
                CheckAuthoringVisualSafety(instance, bp, sourceMap, report);
                CheckImpactFrameWeak(rig, instance, bp, driver, safeSeed, sourceMap, report);
            }

            var actStatuses = new List<FxActStatus>(bp.ActCues.Count);
            if (bp.ActCues.Count == 0) {
                return actStatuses;
            }

            var hitSnap = new FxFrameSnapshot();
            var allSamples = new List<EnergySample>(energySamples.Count + bp.ActCues.Count);
            allSamples.AddRange(energySamples);

            for (int i = 0; i < bp.ActCues.Count; i++) {
                ActCueSpec cue = bp.ActCues[i];
                float hitT = Mathf.Max(0f, cue.HitTimestamp);
                float effHitT = rig.EvaluateActRigForAudit(hitT, cue);
                driver.EvaluateAtTime(instance, safeSeed, effHitT, hitSnap, rig.PreviewSubstepCallback);

                var activeTrackTags = new List<string>(8);
                List<TrackTelemetryEntry> hitEntries = FxTrackTelemetryCollector.CollectFromCompiledInstance(
                    instance,
                    sourceMap,
                    hitT,
                    camera: null);
                for (int t = 0; t < hitEntries.Count; t++) {
                    if (hitEntries[t].IsVisible) {
                        activeTrackTags.Add(hitEntries[t].Tag);
                    }
                }

                bool hasOpticalPunch =
                    cue.OpticalChromaticAmp > 0f ||
                    cue.OpticalVignettePulse > 0f ||
                    cue.OpticalExposureFlash > 0f ||
                    cue.OpticalRadialSpeedlinesAmp > 0f ||
                    cue.OpticalInvertFlashDuration > 0f ||
                    cue.OpticalRadialBlurAmp > 0f ||
                    cue.OpticalChromaticSplitAmp > 0f ||
                    cue.OpticalAnamorphicFlareAmp > 0f ||
                    cue.OpticalSlashSplitOffset > 0f ||
                    cue.OpticalBloomBoost > 0f;

                actStatuses.Add(new FxActStatus {
                    Index = i,
                    Preset = cue.Preset.ToString(),
                    WindupDuration = cue.WindupDuration,
                    HitTimestamp = cue.HitTimestamp,
                    HitStopDuration = cue.HitStopDuration,
                    RecoveryDuration = cue.RecoveryDuration,
                    CameraShakeAmp = cue.CameraShakeAmp,
                    KnockbackDistance = cue.KnockbackDistance,
                    HasOpticalPunch = hasOpticalPunch,
                    ParticleCountAtHit = hitSnap.AliveParticleCount,
                    HasValidBoundsAtHit = hitSnap.HasValidBounds,
                    ActiveTracksAtHit = activeTrackTags
                });

                if (bp.Meta.IsLooping || cue.Preset == ActPreset.AuraLoop) {
                    continue;
                }

                allSamples.Add(ComputeEnergySample(instance, hitT));

                bool checkHitSync = cue.Preset == ActPreset.ProjectileHit ||
                                    cue.Preset == ActPreset.MeleeStrike ||
                                    cue.Preset == ActPreset.GroundSlam ||
                                    cue.Preset == ActPreset.SpinSlash;

                if (checkHitSync) {
                    CheckSingleHitSync(bp, cue.Preset, hitT, hitSnap, report);
                }

                if (cue.AdditionalHits != null) {
                    for (int h = 0; h < cue.AdditionalHits.Count; h++) {
                        float extraHitT = Mathf.Max(0f, cue.AdditionalHits[h].Timestamp);
                        float effExtraHitT = rig.EvaluateActRigForAudit(extraHitT, cue);
                        driver.EvaluateAtTime(instance, safeSeed, effExtraHitT, hitSnap, rig.PreviewSubstepCallback);
                        allSamples.Add(ComputeEnergySample(instance, extraHitT));
                        if (checkHitSync) {
                            CheckSingleHitSync(bp, cue.Preset, extraHitT, hitSnap, report, cue.AdditionalHits[h].Label);
                        }
                    }
                }
            }

            if (runOptionalChecks && !bp.Meta.IsLooping) {
                CheckPrematurePeak(bp, allSamples, report);
            }

            return actStatuses;
        }

        private static void CheckSingleHitSync(
            FxBlueprint bp,
            ActPreset preset,
            float hitT,
            FxFrameSnapshot hitSnap,
            FxAuditReport report,
            string hitLabel = null) {
            bool hasActiveParticles = hitSnap.AliveParticleCount > 0;
            bool hasActiveNonParticle = hitSnap.HasValidBounds;
            bool anyTrackStartedByHit = HasAnyVisualStartedByTime(bp, hitT + 0.005f);
            string hitTagSuffix = string.IsNullOrEmpty(hitLabel) ? string.Empty : $" [{hitLabel}]";

            if (!hasActiveParticles && !hasActiveNonParticle) {
                string fix = FormattableString.Invariant($"Start an impact track/burst at or before HitTimestamp={hitT:0.000}s.");
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_HIT_SYNC_EMPTY",
                    FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, FormattableString.Invariant($"{preset}{hitTagSuffix} at t={hitT:0.000}s has 0 active geometry/particles"), "Active>=1", fix),
                    timestamp: hitT,
                    fixHint: fix);
            } else if (!anyTrackStartedByHit) {
                string fix = FormattableString.Invariant($"Shift track StartTime <= {hitT:0.000}s or move ActCue.HitTimestamp later to match visual impact.");
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_HIT_SYNC_EMPTY",
                    FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, FormattableString.Invariant($"All visual tracks start after HitTimestamp={hitT:0.000}s ({preset}{hitTagSuffix})"), "At least 1 track started by HitTimestamp", fix),
                    timestamp: hitT,
                    fixHint: fix);
            }
        }

        private static void CheckAuthoringVisualSafety(
            FxCompiledInstance instance,
            FxBlueprint bp,
            TrackSourceMap sourceMap,
            FxAuditReport report) {
            CheckCullOverrideConflicts(bp, sourceMap, report);
            CheckAdditiveTwoSidedShells(instance, bp, sourceMap, report);
            CheckGroundRingPartialArc(bp, sourceMap, report);
            CheckRigVerticalUpYAxis(bp, sourceMap, report);
        }

        private static void CheckGroundRingPartialArc(FxBlueprint bp, TrackSourceMap sourceMap, FxAuditReport report) {
            if (bp == null || report == null || bp.Meta.Category != FxCategory.GroundAoe || bp.Meta.AllowAsymmetricGroundFootprint) {
                return;
            }

            const string arcFix = "Pass sweepDeg=360f to AddGroundRing (5th param is angular span, not end angle), or use bp.AddShaderRingDecal(...).";
            for (int i = 0; i < bp.Decals.Count; i++) {
                GroundDecalSpec d = bp.Decals[i];
                if (d == null || d.Shape != DecalShape.CircleRing) {
                    continue;
                }

                float absSweep = Mathf.Abs(d.SweepAngleDegrees);
                if (absSweep > 270f && absSweep < 359.9f) {
                    float missingDeg = 360f - absSweep;
                    string tag = $"D{i + 1}";
                    ResolveSourceLocationAndLine(sourceMap, d.Name, tag, out string loc, out int line);
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_GROUND_RING_PARTIAL_ARC",
                        FormatCriticIssueMessage(tag, d.Name, loc, FormattableString.Invariant($"CircleRing SweepAngleDegrees={d.SweepAngleDegrees:0.0}deg leaves a {missingDeg:0.0}deg missing wedge gap"), "SweepAngleDegrees=360deg (or <=270deg intentional arc)", arcFix),
                        filePath: loc,
                        line: line,
                        trackName: d.Name,
                        trackTag: tag,
                        timestamp: d.StartTime,
                        fixHint: arcFix);
                }
            }
        }

        private static void CheckRigVerticalUpYAxis(FxBlueprint bp, TrackSourceMap sourceMap, FxAuditReport report) {
            if (bp == null || report == null || bp.Motions.Count == 0 || bp.Meshes3D.Count == 0) {
                return;
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                Mesh3DSpec m = bp.Meshes3D[i];
                if (m == null || string.IsNullOrEmpty(m.ParentMotionName)) {
                    continue;
                }

                MotionSpec rig = null;
                for (int r = 0; r < bp.Motions.Count; r++) {
                    if (string.Equals(bp.Motions[r].Name, m.ParentMotionName, StringComparison.Ordinal)) {
                        rig = bp.Motions[r];
                        break;
                    }
                }

                if (rig == null || rig.PathKind != MotionPathKind.ForwardRay || !rig.OrientAlongVelocity) {
                    continue;
                }

                Vector3 dirNorm = rig.Direction.sqrMagnitude > 1e-6f ? rig.Direction.normalized : Vector3.forward;
                if (Mathf.Abs(dirNorm.y) <= 0.85f) {
                    continue;
                }

                bool meshRotatedToAxis = Mathf.Abs(m.LocalRotationEuler.x) > 15f || Mathf.Abs(m.LocalRotationEuler.z) > 15f;
                bool isUpY =
                    (!string.IsNullOrEmpty(m.CustomMesh3DName) &&
                     bp.TryGetCustomMesh3D(m.CustomMesh3DName, out CustomMesh3DSpec cmSpec) &&
                     cmSpec.PrimaryAxis == MeshAxis.UpY) ||
                    (string.IsNullOrEmpty(m.CustomMesh3DName) &&
                     (m.Shape == Mesh3DShape.Cylinder || m.Shape == Mesh3DShape.Cone));

                if (isUpY && !meshRotatedToAxis) {
                    string tag = $"M{i + 1}";
                    ResolveSourceLocationAndLine(sourceMap, m.Name, tag, out string loc, out int line);
                    string fix = $"Call .OrientAlongVelocity(false) on MotionRig '{rig.Name}' or add .RotationEuler(90f, 0f, 0f) on Mesh3D '{m.Name}'.";
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_RIG_VERTICAL_UPY_AXIS",
                        FormatCriticIssueMessage(tag, m.Name, loc, $"UpY mesh attached to vertical MotionRig '{rig.Name}' with OrientAlongVelocity=true rotates +Y 90deg sideways (horizontal)", "OrientAlongVelocity=false or RotationEuler X/Z correction", fix),
                        filePath: loc,
                        line: line,
                        trackName: m.Name,
                        trackTag: tag,
                        timestamp: m.StartTime,
                        fixHint: fix);
                }
            }
        }

        private static void CheckImpactFrameWeak(
            IsoStagingRig rig,
            FxCompiledInstance instance,
            FxBlueprint bp,
            FxTimeDriver driver,
            uint safeSeed,
            TrackSourceMap sourceMap,
            FxAuditReport report) {
            if (bp == null || report == null || bp.Meta.IsLooping) {
                return;
            }

            if ((bp.Meta.Category != FxCategory.GroundAoe && bp.Meta.Category != FxCategory.Impact) || bp.Meta.Duration < 0.45f) {
                return;
            }

            if (bp.Meta.Category == FxCategory.GroundAoe && bp.ActCues.Count == 0 && IsGentleSupportGroundAoe(bp.Meta)) {
                return;
            }

            float impactT = bp.ActCues.Count > 0 ? Mathf.Max(0f, bp.ActCues[0].HitTimestamp) : 0f;
            float evalT = bp.ActCues.Count > 0 ? rig.EvaluateActRigForAudit(impactT, bp.ActCues[0]) : impactT;
            var impactSnap = new FxFrameSnapshot();
            driver.EvaluateAtTime(instance, safeSeed, evalT, impactSnap, rig.PreviewSubstepCallback);

            List<TrackTelemetryEntry> entries = FxTrackTelemetryCollector.CollectFromCompiledInstance(
                instance,
                sourceMap,
                impactT,
                camera: null);

            int strongNonLightCount = 0;
            bool hasVisibleDecalOrMeshAtImpact = false;
            bool hasVisible3DCoreAtImpact = false;
            bool hasAnyGroundDecalAtImpact = false;
            bool hasVisibleBounds = false;
            Bounds visibleBounds = default;
            for (int t = 0; t < entries.Count; t++) {
                TrackTelemetryEntry entry = entries[t];
                if (entry == null) {
                    continue;
                }

                string kind = entry.Kind ?? string.Empty;
                bool isLight = string.Equals(kind, "PulseLight", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(kind, "Light", StringComparison.OrdinalIgnoreCase);
                bool isGroundDecal = string.Equals(kind, "GroundDecal", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(kind, "GroundRing", StringComparison.OrdinalIgnoreCase);
                bool isMesh = kind.IndexOf("Mesh", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isDecalOrMesh = isGroundDecal ||
                                     kind.IndexOf("Decal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     kind.IndexOf("Ring", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     isMesh ||
                                     kind.IndexOf("Slash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     kind.IndexOf("Shield", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isGroundDecal && entry.IsVisible) {
                    hasAnyGroundDecalAtImpact = true;
                }

                if (entry.IsVisible && entry.EvaluatedAlpha >= 0.25f) {
                    if (!isLight) {
                        strongNonLightCount++;
                    }

                    if (isDecalOrMesh) {
                        hasVisibleDecalOrMeshAtImpact = true;
                    }

                    if (isMesh) {
                        hasVisible3DCoreAtImpact = true;
                    }
                }

                if (!isLight && entry.IsVisible && entry.EvaluatedAlpha > 0.05f && entry.HasValidBounds) {
                    if (!hasVisibleBounds) {
                        visibleBounds = new Bounds();
                        visibleBounds.SetMinMax(entry.WorldBoundsMin, entry.WorldBoundsMax);
                        hasVisibleBounds = true;
                    } else {
                        visibleBounds.Encapsulate(entry.WorldBoundsMin);
                        visibleBounds.Encapsulate(entry.WorldBoundsMax);
                    }
                }
            }

            float visibleImpactRadius = hasVisibleBounds
                ? Mathf.Max(visibleBounds.extents.x, visibleBounds.extents.z)
                : 0f;
            bool hasInvisibleStartDecal = hasAnyGroundDecalAtImpact && !hasVisibleDecalOrMeshAtImpact;
            bool has3DCore = bp.Meshes3D.Count > 0 || bp.MeshArrays.Count > 0;
            bool weakByVisibility = strongNonLightCount == 0;
            bool weakByFootprint =
                bp.ActCues.Count == 0 &&
                !has3DCore &&
                bp.Meta.BoundsHintRadius > 0.5f &&
                visibleImpactRadius < 0.22f * bp.Meta.BoundsHintRadius;
            bool weakByInvisibleDecal =
                bp.ActCues.Count == 0 &&
                !hasVisible3DCoreAtImpact &&
                hasInvisibleStartDecal;

            if (weakByVisibility || weakByFootprint || weakByInvisibleDecal) {
                string fix = FormattableString.Invariant($"Start an immediate impact flash/core with AlphaCurve(0)>=0.8 at t={impactT:0.000}s (default GroundDecal AlphaCurve starts at 0), add a 3D flash/dome/rock layer, and add AddActCue(ActPreset.GroundSlam).");
                report.AddIssue(
                    FxAuditSeverity.Info,
                    "FX_SIM_IMPACT_FRAME_WEAK",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        bp.Meta.Id,
                        string.Empty,
                        FormattableString.Invariant($"Impact frame at t={impactT:0.000}s weak (StrongVisibleTracks={strongNonLightCount}, ImpactRadius={visibleImpactRadius:0.00}m vs BoundsHint={bp.Meta.BoundsHintRadius:0.00}m, InvisibleStartDecal={hasInvisibleStartDecal}, ActCues={bp.ActCues.Count}, Has3DCore={has3DCore})"),
                        "StrongVisibleTracks>=1 and ImpactRadius>=22% BoundsHint (or ActCue/3D core)",
                        fix),
                    timestamp: impactT,
                    fixHint: fix);
            }
        }

        private static void CheckShape2DRepeatRadialOrder(CustomShape2DSpec spec, FxAuditReport report) {
            if (spec == null || spec.Frames == null || report == null) {
                return;
            }

            for (int f = 0; f < spec.Frames.Count; f++) {
                CustomShape2DFrameSpec frame = spec.Frames[f];
                if (frame == null || frame.Commands == null) {
                    continue;
                }

                for (int c = 0; c < frame.Commands.Count; c++) {
                    Shape2DCommand cmd = frame.Commands[c];
                    if (cmd.RadialRepeatCount <= 1) {
                        continue;
                    }

                    bool isCenteredSymmetric =
                        (cmd.Kind == Shape2DCommandKind.Ring ||
                         cmd.Kind == Shape2DCommandKind.Circle ||
                         cmd.Kind == Shape2DCommandKind.RadialTicks ||
                         cmd.Kind == Shape2DCommandKind.RadialGradient) &&
                        Vector2.Distance(cmd.A, cmd.RadialCenter) <= 0.02f;

                    bool isCenteredPolygonBeforeOffCenter = false;
                    string nextKindName = string.Empty;
                    if (!isCenteredSymmetric &&
                        cmd.Kind == Shape2DCommandKind.Polygon &&
                        c + 1 < frame.Commands.Count &&
                        TryGetShape2DCommandAnchor(frame, cmd, out Vector2 cmdAnchor) &&
                        Vector2.Distance(cmdAnchor, cmd.RadialCenter) <= 0.02f) {
                        Shape2DCommand next = frame.Commands[c + 1];
                        if (next.RadialRepeatCount <= 1 &&
                            TryGetShape2DCommandAnchor(frame, next, out Vector2 nextAnchor) &&
                            Vector2.Distance(nextAnchor, cmd.RadialCenter) >= 0.04f) {
                            isCenteredPolygonBeforeOffCenter = true;
                            nextKindName = next.Kind.ToString();
                        }
                    }

                    if (!isCenteredSymmetric && !isCenteredPolygonBeforeOffCenter) {
                        continue;
                    }

                    const string fixHint = "RepeatRadial(...) is POSTFIX — it repeats the PREVIOUS command, not the next one. Place .Petal(...) / .Box(...) / .AccentTaperedLine(...) BEFORE .RepeatRadial(...).";
                    string found = isCenteredSymmetric
                        ? FormattableString.Invariant($"RepeatRadial({cmd.RadialRepeatCount}) applied to centered {cmd.Kind} at ({cmd.A.x:0.00},{cmd.A.y:0.00}) (likely intended for the next command)")
                        : FormattableString.Invariant($"RepeatRadial({cmd.RadialRepeatCount}) applied to centered {cmd.Kind} immediately before unrepeated off-center {nextKindName}");

                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_SHAPE2D_REPEAT_RADIAL_ORDER",
                        FormatCriticIssueMessage(
                            "Shape2D",
                            spec.Name,
                            string.Empty,
                            found,
                            "Call .RepeatRadial(...) immediately AFTER the off-center primitive to repeat",
                            fixHint),
                        trackName: spec.Name,
                        fixHint: fixHint);
                    return;
                }
            }
        }

        private static bool TryGetShape2DCommandAnchor(CustomShape2DFrameSpec frame, Shape2DCommand cmd, out Vector2 anchor) {
            switch (cmd.Kind) {
                case Shape2DCommandKind.Polygon:
                case Shape2DCommandKind.PolylineFill:
                case Shape2DCommandKind.PolylineStroke:
                case Shape2DCommandKind.JaggedPolyline:
                    if (frame.PolylinePoints == null ||
                        cmd.PointsCount <= 0 ||
                        cmd.PointsStartIndex < 0 ||
                        cmd.PointsStartIndex + cmd.PointsCount > frame.PolylinePoints.Count) {
                        anchor = default;
                        return false;
                    }

                    Vector2 sum = Vector2.zero;
                    for (int p = 0; p < cmd.PointsCount; p++) {
                        sum += frame.PolylinePoints[cmd.PointsStartIndex + p];
                    }

                    anchor = sum / cmd.PointsCount;
                    return true;
                case Shape2DCommandKind.Capsule:
                case Shape2DCommandKind.TaperedCapsule:
                    anchor = 0.5f * (cmd.A + cmd.B);
                    return true;
                case Shape2DCommandKind.Circle:
                case Shape2DCommandKind.Ellipse:
                case Shape2DCommandKind.Box:
                case Shape2DCommandKind.Ring:
                case Shape2DCommandKind.Arc:
                case Shape2DCommandKind.Petal:
                case Shape2DCommandKind.Crescent:
                case Shape2DCommandKind.RadialTicks:
                case Shape2DCommandKind.RadialGradient:
                    anchor = cmd.A;
                    return true;
                default:
                    anchor = default;
                    return false;
            }
        }

        private static bool IsGentleSupportGroundAoe(FxMeta meta) {
            string id = meta.Id ?? string.Empty;
            string displayName = meta.DisplayName ?? string.Empty;
            string combined = id + " " + displayName;

            string[] impactKeywords = {
                "slam", "impact", "meteor", "strike", "blast", "burst", "nova",
                "quake", "stomp", "cataclysm", "explosion", "shatter", "crash", "smash"
            };
            for (int i = 0; i < impactKeywords.Length; i++) {
                if (combined.IndexOf(impactKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return false;
                }
            }

            string[] gentleKeywords = {
                "heal", "sanctuary", "blessing", "regen", "aura", "ward", "shrine",
                "restore", "rejuv", "bloom", "mist", "pool", "field", "zone", "buff"
            };
            for (int i = 0; i < gentleKeywords.Length; i++) {
                if (combined.IndexOf(gentleKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        private static bool HasGearPeriodicityExemptToken(string text) {
            if (string.IsNullOrEmpty(text)) {
                return false;
            }

            for (int i = 0; i < GearPeriodicityExemptNameTokens.Length; i++) {
                if (text.IndexOf(GearPeriodicityExemptNameTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        private static void CheckCullOverrideConflicts(FxBlueprint bp, TrackSourceMap sourceMap, FxAuditReport report) {
            if (bp == null || report == null) {
                return;
            }

            string ownerTypeName = bp.OwnerDefinitionTypeName;
            const string cullFix = "Set .TwoSided(true) on the track builder or change the shader directive to '// @Cull Back'.";

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                Mesh3DSpec m = bp.Meshes3D[i];
                if (m.TwoSided || string.IsNullOrWhiteSpace(m.CustomShaderName)) {
                    continue;
                }

                FxInspectedSnippetMetadata meta = FxCustomShaderGenerator.TryInspectTrackSnippet(ownerTypeName, m.CustomShaderName);
                if (meta != null && string.Equals(meta.Cull, "Off", StringComparison.OrdinalIgnoreCase)) {
                    string tag = $"M{i + 1}";
                    ResolveSourceLocationAndLine(sourceMap, m.Name, tag, out string loc, out int line);
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_CULL_OVERRIDE_CONFLICT",
                        FormatCriticIssueMessage(tag, m.Name, loc, $"TwoSided=false vs '{m.CustomShaderName}' @Cull Off", "Matching cull state", cullFix),
                        filePath: loc,
                        line: line,
                        trackName: m.Name,
                        trackTag: tag,
                        timestamp: m.StartTime,
                        fixHint: cullFix);
                }
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                TrackArraySpec a = bp.MeshArrays[i];
                if (a.TwoSided || string.IsNullOrWhiteSpace(a.CustomShaderName)) {
                    continue;
                }

                FxInspectedSnippetMetadata meta = FxCustomShaderGenerator.TryInspectTrackSnippet(ownerTypeName, a.CustomShaderName);
                if (meta != null && string.Equals(meta.Cull, "Off", StringComparison.OrdinalIgnoreCase)) {
                    string tag = $"MA{i + 1}";
                    ResolveSourceLocationAndLine(sourceMap, a.Name, tag, out string loc, out int line);
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_CULL_OVERRIDE_CONFLICT",
                        FormatCriticIssueMessage(tag, a.Name, loc, $"TwoSided=false vs '{a.CustomShaderName}' @Cull Off", "Matching cull state", cullFix),
                        filePath: loc,
                        line: line,
                        trackName: a.Name,
                        trackTag: tag,
                        timestamp: a.StartTime,
                        fixHint: cullFix);
                }
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                BoundMeshShellSpec b = bp.BoundMeshShells[i];
                if (b.TwoSided || string.IsNullOrWhiteSpace(b.CustomShaderName)) {
                    continue;
                }

                FxInspectedSnippetMetadata meta = FxCustomShaderGenerator.TryInspectTrackSnippet(ownerTypeName, b.CustomShaderName);
                if (meta != null && string.Equals(meta.Cull, "Off", StringComparison.OrdinalIgnoreCase)) {
                    string tag = $"BS{i + 1}";
                    ResolveSourceLocationAndLine(sourceMap, b.Name, tag, out string loc, out int line);
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_CULL_OVERRIDE_CONFLICT",
                        FormatCriticIssueMessage(tag, b.Name, loc, $"TwoSided=false vs '{b.CustomShaderName}' @Cull Off", "Matching cull state", cullFix),
                        filePath: loc,
                        line: line,
                        trackName: b.Name,
                        trackTag: tag,
                        timestamp: b.StartTime,
                        fixHint: cullFix);
                }
            }

            for (int i = 0; i < bp.Emitters.Count; i++) {
                EmitterSpec e = bp.Emitters[i];
                bool isMesh3D = e.AlignMode == IsometricAlignMode.Mesh3D ||
                                e.AlignMode == IsometricAlignMode.Mesh3DAlignedToVelocity;
                if (!isMesh3D || e.TwoSided || string.IsNullOrWhiteSpace(e.CustomShaderName)) {
                    continue;
                }

                FxInspectedSnippetMetadata meta = FxCustomShaderGenerator.TryInspectTrackSnippet(ownerTypeName, e.CustomShaderName);
                if (meta != null && string.Equals(meta.Cull, "Off", StringComparison.OrdinalIgnoreCase)) {
                    string tag = $"E{i + 1}";
                    ResolveSourceLocationAndLine(sourceMap, e.Name, tag, out string loc, out int line);
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_CULL_OVERRIDE_CONFLICT",
                        FormatCriticIssueMessage(tag, e.Name, loc, $"TwoSided=false vs '{e.CustomShaderName}' @Cull Off", "Matching cull state", cullFix),
                        filePath: loc,
                        line: line,
                        trackName: e.Name,
                        trackTag: tag,
                        timestamp: e.StartDelay,
                        fixHint: cullFix);
                }
            }
        }

        private static bool IsThinOpenRibbonTrackName(string trackName) {
            if (string.IsNullOrEmpty(trackName)) {
                return false;
            }

            for (int i = 0; i < ThinOpenRibbonTrackNameTokens.Length; i++) {
                if (trackName.IndexOf(ThinOpenRibbonTrackNameTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        private static bool IsOpenSheetOrThinRibbonMesh(Mesh mesh) {
            if (mesh == null) {
                return false;
            }

            Vector3 size = mesh.bounds.size;
            float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            float minDim = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            if (maxDim > 1e-4f && (minDim / maxDim) < 0.12f) {
                return true;
            }

            if (!mesh.isReadable) {
                return false;
            }

            int[] triangles = mesh.triangles;
            if (triangles == null || triangles.Length < 3) {
                return false;
            }

            var edgeCounts = new Dictionary<long, int>(triangles.Length);
            int triLimit = triangles.Length - (triangles.Length % 3);
            for (int i = 0; i < triLimit; i += 3) {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];
                AddUndirectedEdge(edgeCounts, a, b);
                AddUndirectedEdge(edgeCounts, b, c);
                AddUndirectedEdge(edgeCounts, c, a);
            }

            int totalEdges = edgeCounts.Count;
            if (totalEdges <= 0) {
                return false;
            }

            int boundaryEdges = 0;
            foreach (KeyValuePair<long, int> kv in edgeCounts) {
                if (kv.Value == 1) {
                    boundaryEdges++;
                }
            }

            return boundaryEdges > 0 && (boundaryEdges / (float)totalEdges) >= 0.10f;
        }

        private static void AddUndirectedEdge(Dictionary<long, int> edgeCounts, int v0, int v1) {
            if (v0 == v1) {
                return;
            }

            int minV = v0 < v1 ? v0 : v1;
            int maxV = v0 < v1 ? v1 : v0;
            long key = ((long)(uint)minV << 32) | (uint)maxV;
            if (edgeCounts.TryGetValue(key, out int count)) {
                edgeCounts[key] = count + 1;
            } else {
                edgeCounts[key] = 1;
            }
        }

        private static void CheckAdditiveTwoSidedShells(
            FxCompiledInstance instance,
            FxBlueprint bp,
            TrackSourceMap sourceMap,
            FxAuditReport report) {
            if (instance == null || instance.CompiledMeshes3D.Count == 0) {
                return;
            }

            string ownerTypeName = bp.OwnerDefinitionTypeName;
            float bpScale = Mathf.Max(0.1f, bp.Scale);
            float metaDur = Mathf.Max(0.01f, bp.Meta.Duration);
            bool isCombatBurstCategory = !bp.Meta.IsLooping &&
                                         (bp.Meta.Category == FxCategory.MeleeSlash || bp.Meta.Category == FxCategory.Impact);
            var meshes = instance.CompiledMeshes3D;

            for (int i = 0; i < meshes.Count; i++) {
                FxCompiledMesh3D cm = meshes[i];
                Mesh3DSpec m = cm.Spec;
                if (m == null || cm.IsMuted || !m.TwoSided) {
                    continue;
                }

                if (m.Shape == Mesh3DShape.PlanarDisc ||
                    m.Shape == Mesh3DShape.BillboardQuad ||
                    m.Billboard ||
                    IsThinOpenRibbonTrackName(m.Name)) {
                    continue;
                }

                Mesh sharedMesh = cm.MeshFilter != null ? cm.MeshFilter.sharedMesh : null;
                if (IsOpenSheetOrThinRibbonMesh(sharedMesh)) {
                    continue;
                }

                string snippetBlend = !string.IsNullOrWhiteSpace(m.CustomShaderName)
                    ? FxCustomShaderGenerator.TryResolveSnippetBlendName(ownerTypeName, m.CustomShaderName)
                    : string.Empty;
                bool isAdditive = string.Equals(snippetBlend, "Additive", StringComparison.OrdinalIgnoreCase) ||
                                  (string.IsNullOrEmpty(snippetBlend) && m.CustomShaderBlendMode == BlendModeKind.Additive);
                if (!isAdditive) {
                    continue;
                }

                float localHeight = sharedMesh != null
                    ? sharedMesh.bounds.size.y
                    : 1f;
                float peakScaleY = EvaluatePeakCurveValue(m.ScaleCurve) * EvaluatePeakCurveValue(m.ScaleCurveY);
                float worldHeight = localHeight * m.BaseScale3D.y * peakScaleY * bpScale;
                if (worldHeight < 0.75f) {
                    continue;
                }

                float baseDur = Mathf.Max(0.01f, m.Duration > 0f ? m.Duration : metaDur);
                float tailDur = m.Looping ? 0f : Mathf.Max(0f, m.AftermathTailDuration);
                float trackActiveDuration = baseDur + tailDur;
                bool isShortBurstMesh = isCombatBurstCategory && !m.Looping && trackActiveDuration <= 0.35f;

                string tag = $"M{i + 1}";
                ResolveSourceLocationAndLine(sourceMap, m.Name, tag, out string loc, out int line);
                string fix = "Use TwoSided=false (// @Cull Back) on closed additive 3D shells to avoid doubling interior overdraw and whiteout.";
                report.AddIssue(
                    isShortBurstMesh ? FxAuditSeverity.Info : FxAuditSeverity.Warning,
                    "FX_SIM_ADDITIVE_TWOSIDED_SHELL",
                    FormatCriticIssueMessage(tag, m.Name, loc, $"Additive+TwoSided=true (h={worldHeight:0.00}m, dur={trackActiveDuration:0.00}s)", "Cull=Back on volumetric additive shells", fix),
                    filePath: loc,
                    line: line,
                    trackName: m.Name,
                    trackTag: tag,
                    timestamp: m.StartTime,
                    fixHint: fix);
            }
        }

        private static float EvaluatePeakCurveValue(AnimationCurve curve) {
            if (curve == null || curve.length == 0) {
                return 1f;
            }

            float peak = 0f;
            const int samples = 12;
            for (int i = 0; i <= samples; i++) {
                float val = Mathf.Abs(curve.Evaluate(i / (float)samples));
                if (val > peak) {
                    peak = val;
                }
            }

            return peak > 1e-4f ? peak : 1f;
        }

        private static void CheckPrematurePeak(
            FxBlueprint bp,
            IReadOnlyList<EnergySample> samples,
            FxAuditReport report) {
            if (samples == null || samples.Count == 0) {
                return;
            }

            float maxP = 0f;
            float maxM = 0f;
            float maxL = 0f;
            for (int i = 0; i < samples.Count; i++) {
                if (samples[i].ParticleEnergy > maxP) maxP = samples[i].ParticleEnergy;
                if (samples[i].MeshEnergy > maxM) maxM = samples[i].MeshEnergy;
                if (samples[i].LightEnergy > maxL) maxL = samples[i].LightEnergy;
            }

            if (maxP <= 1e-5f && maxM <= 1e-5f && maxL <= 1e-5f) {
                return;
            }

            float peakScore = -1f;
            float peakTime = 0f;
            for (int i = 0; i < samples.Count; i++) {
                EnergySample s = samples[i];
                float score =
                    (maxP > 1e-5f ? (s.ParticleEnergy / maxP) * 1.20f : 0f) +
                    (maxM > 1e-5f ? (s.MeshEnergy / maxM) : 0f) +
                    (maxL > 1e-5f ? (s.LightEnergy / maxL) : 0f);

                if (score > peakScore + 1e-4f ||
                    (Mathf.Abs(score - peakScore) <= 1e-4f && s.Time > peakTime)) {
                    peakScore = score;
                    peakTime = s.Time;
                }
            }

            for (int i = 0; i < bp.ActCues.Count; i++) {
                ActCueSpec cue = bp.ActCues[i];
                if (cue == null || cue.Preset == ActPreset.AuraLoop || cue.WindupDuration < 0.12f) {
                    continue;
                }

                float hitThreshold = cue.HitTimestamp - 0.06f;
                if (hitThreshold > 0.01f && peakTime < hitThreshold) {
                    string fix = $"Delay main burst/mesh energy until HitTimestamp={cue.HitTimestamp:0.00}s or lower WindupDuration.";
                    report.AddIssue(
                        FxAuditSeverity.Info,
                        "FX_SIM_PREMATURE_PEAK",
                        FormatCriticIssueMessage("GLOBAL", bp.Meta.Id, string.Empty, $"PeakEnergyTime={peakTime:0.00}s (Windup={cue.WindupDuration:0.00}s)", $"Limit>={hitThreshold:0.00}s (Hit={cue.HitTimestamp:0.00}s)", fix),
                        timestamp: peakTime,
                        fixHint: fix);
                }
            }
        }

        private static bool HasAnyVisualStartedByTime(FxBlueprint bp, float hitThreshold) {
            for (int i = 0; i < bp.Emitters.Count; i++) {
                EmitterSpec e = bp.Emitters[i];
                float earliestBurst = e.GetEarliestBurstTime(out bool hasBurst);
                if (hasBurst && e.StartDelay + earliestBurst <= hitThreshold) {
                    return true;
                }

                if (e.RateOverTime > 0f && e.StartDelay <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.Decals.Count; i++) {
                if (bp.Decals[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.Slashes.Count; i++) {
                if (bp.Slashes[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                if (!bp.RibbonTrails[i].HasWindow || bp.RibbonTrails[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.Beams.Count; i++) {
                if (bp.Beams[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                if (bp.Meshes3D[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                if (bp.MeshArrays[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                if (bp.BoundMeshShells[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                if (bp.GpuFields[i].StartTime <= hitThreshold) {
                    return true;
                }
            }

            if (bp.Shields.Count > 0) {
                return true;
            }

            return false;
        }

        private static bool IsStaticFractureOrScorchDecal(GroundDecalSpec d) {
            if (d == null) {
                return false;
            }

            if (d.Shape == DecalShape.Scorch) {
                return true;
            }

            return ContainsStaticFractureKeyword(d.Name) ||
                   ContainsStaticFractureKeyword(d.CustomShapeName);
        }

        private static bool ContainsStaticFractureKeyword(string text) {
            if (string.IsNullOrEmpty(text)) {
                return false;
            }

            return text.IndexOf("crack", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("scorch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("gouge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("crater", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("fissure", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void CheckDecalPopAndTrailSync(FxBlueprint bp, FxMeta meta, FxAuditReport report) {
            for (int i = 0; i < bp.Decals.Count; i++) {
                GroundDecalSpec d = bp.Decals[i];
                if (Mathf.Abs(d.SpinDegPerSec) > 1e-3f && IsStaticFractureOrScorchDecal(d)) {
                    string tag = $"D{i + 1}";
                    string fix = "Remove .Spin(...) on static fracture/scorch decals so ground cracks do not rotate unrealistically.";
                    report.AddIssue(
                        FxAuditSeverity.Info,
                        "FX_SIM_STATIC_DECAL_SPIN",
                        FormatCriticIssueMessage(tag, d.Name, string.Empty, $"Spin={d.SpinDegPerSec:0.0} deg/s on static fracture/scorch", "Spin=0", fix),
                        trackName: d.Name,
                        trackTag: tag,
                        timestamp: d.StartTime,
                        fixHint: fix);
                }
            }

            if (!meta.IsLooping) {
                for (int i = 0; i < bp.Decals.Count; i++) {
                    GroundDecalSpec d = bp.Decals[i];
                    if (d.Looping) {
                        continue;
                    }

                    bool flatScale = IsCurveConstant(d.ScaleCurve, 0.02f);
                    bool abruptAlphaStart = d.AlphaCurve == null || d.AlphaCurve.Evaluate(0f) > 0.2f;
                    if (flatScale && abruptAlphaStart) {
                        string tag = $"D{i + 1}";
                        string fix = "Add a quick scale pop or short fade-in curve at t=0 so the decal does not pop in rigidly.";
                        report.AddIssue(
                            FxAuditSeverity.Info,
                            "FX_SIM_STATIC_POP_DECAL",
                            FormatCriticIssueMessage(tag, d.Name, string.Empty, "ScaleCurve=flat, AlphaCurve(0)>0.20", "Animated scale or AlphaCurve(0)<=0.20", fix),
                            trackName: d.Name,
                            trackTag: tag,
                            timestamp: d.StartTime,
                            fixHint: fix);
                    }
                }
            }

            if (!meta.IsLooping && bp.Trails.Count > 0) {
                for (int i = 0; i < bp.Trails.Count; i++) {
                    TrailSpec tr = bp.Trails[i];
                    float tStart = tr.HasWindow ? tr.StartTime : 0f;
                    float tEnd = tr.HasWindow ? tr.StartTime + tr.Duration : meta.Duration;

                    if (tr.MotionKind == TrailMotionKind.ArcSweep && bp.Slashes.Count > 0) {
                        SlashSpec nearestSlash = FindNearestSlashForTrail(bp.Slashes, tr, tStart, tEnd);
                        float slashEnd = nearestSlash.StartTime + nearestSlash.Duration;
                        if (Mathf.Abs(tStart - nearestSlash.StartTime) > 0.08f ||
                            Mathf.Abs(tEnd - slashEnd) > 0.12f) {
                            string tag = $"T{i + 1}";
                            string fix = $"Align Trail window to Slash '{nearestSlash.Name}' [{nearestSlash.StartTime:0.00}s..{slashEnd:0.00}s].";
                            report.AddIssue(
                                FxAuditSeverity.Warning,
                                "FX_SIM_TRAIL_WINDOW_DESYNC",
                                FormatCriticIssueMessage(tag, tr.Name, string.Empty, $"Window=[{tStart:0.00}s..{tEnd:0.00}s]", $"Slash=[{nearestSlash.StartTime:0.00}s..{slashEnd:0.00}s]", fix),
                                trackName: tr.Name,
                                trackTag: tag,
                                timestamp: tStart,
                                fixHint: fix);
                        }
                    }

                    CheckTrailHitsAnyActCue(bp.ActCues, tr.Name, $"T{i + 1}", "Trail", tStart, tEnd, report);
                }
            }

            if (!meta.IsLooping && bp.RibbonTrails.Count > 0) {
                for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                    RibbonTrailSpec rt = bp.RibbonTrails[i];
                    float tStart = rt.HasWindow ? rt.StartTime : 0f;
                    float tEnd = rt.HasWindow ? rt.StartTime + rt.Duration : meta.Duration;
                    CheckTrailHitsAnyActCue(bp.ActCues, rt.Name, $"RB{i + 1}", "RibbonTrail", tStart, tEnd, report);
                }
            }
        }

        private static SlashSpec FindNearestSlashForTrail(
            IReadOnlyList<SlashSpec> slashes,
            TrailSpec trail,
            float tStart,
            float tEnd) {
            SlashSpec best = slashes[0];
            float bestScore = float.MaxValue;

            for (int i = 0; i < slashes.Count; i++) {
                SlashSpec s = slashes[i];
                float sEnd = s.StartTime + s.Duration;
                float diff = Mathf.Abs(tStart - s.StartTime) + Mathf.Abs(tEnd - sEnd);
                if (!string.IsNullOrEmpty(trail.ParentMotionName) &&
                    string.Equals(trail.ParentMotionName, s.ParentMotionName, StringComparison.Ordinal)) {
                    diff *= 0.25f;
                }

                if (diff < bestScore) {
                    bestScore = diff;
                    best = s;
                }
            }

            return best;
        }

        private static void CheckTrailHitsAnyActCue(
            IReadOnlyList<ActCueSpec> cues,
            string trackName,
            string trackTag,
            string kindLabel,
            float tStart,
            float tEnd,
            FxAuditReport report) {
            if (cues == null || cues.Count == 0) {
                return;
            }

            bool hasNonAuraCue = false;
            float closestHit = 0f;
            float bestDist = float.MaxValue;

            for (int i = 0; i < cues.Count; i++) {
                ActCueSpec cue = cues[i];
                if (cue == null || cue.Preset == ActPreset.AuraLoop) {
                    continue;
                }

                hasNonAuraCue = true;
                if (tEnd >= cue.HitTimestamp - 0.02f && tStart <= cue.HitTimestamp + 0.15f) {
                    return;
                }

                float d = tStart > cue.HitTimestamp
                    ? tStart - cue.HitTimestamp
                    : cue.HitTimestamp - tEnd;
                if (d < bestDist) {
                    bestDist = d;
                    closestHit = cue.HitTimestamp;
                }
            }

            if (hasNonAuraCue) {
                string fix = $"Shift {kindLabel} window so it overlaps HitTimestamp={closestHit:0.00}s.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_SIM_TRAIL_WINDOW_DESYNC",
                    FormatCriticIssueMessage(trackTag, trackName, string.Empty, $"Window=[{tStart:0.00}s..{tEnd:0.00}s]", $"Overlaps HitTimestamp={closestHit:0.00}s", fix),
                    trackName: trackName,
                    trackTag: trackTag,
                    timestamp: tStart,
                    fixHint: fix);
            }
        }

        private static bool IsCurveConstant(AnimationCurve curve, float tolerance) {
            if (curve == null || curve.length == 0) {
                return true;
            }

            float v0 = curve.Evaluate(0f);
            return Mathf.Abs(curve.Evaluate(0.25f) - v0) <= tolerance &&
                   Mathf.Abs(curve.Evaluate(0.50f) - v0) <= tolerance &&
                   Mathf.Abs(curve.Evaluate(1.00f) - v0) <= tolerance;
        }

        private static bool IsAlphaZeroAtBoundaries(AnimationCurve alphaCurve) {
            if (alphaCurve == null || alphaCurve.length < 2) {
                return false;
            }

            return alphaCurve.Evaluate(0f) <= 0.02f && alphaCurve.Evaluate(1f) <= 0.02f;
        }

        private static bool HasCurveDiscontinuity(AnimationCurve curve, float tolerance, bool isAngle = false) {
            if (curve == null || curve.length < 2) {
                return false;
            }

            float v0 = curve.Evaluate(0f);
            float v1 = curve.Evaluate(1f);
            return isAngle
                ? Mathf.Abs(Mathf.DeltaAngle(v0, v1)) > tolerance
                : Mathf.Abs(v0 - v1) > tolerance;
        }

        private static void MeasureOverdrawAcrossKeyframes(
            IsoStagingRig rig,
            FxCompiledInstance instance,
            FxBlueprint bp,
            FxTimeDriver driver,
            SimAuditOptions options,
            uint safeSeed,
            FxMeta meta,
            FxMetricsBudget budget,
            TrackSourceMap sourceMap,
            float peakParticleTime,
            bool runOptionalChecks,
            FxAuditReport report) {
            bool isAdvisoryBudget = FxMetricsBudget.IsAdvisoryBudgetTier(meta.BudgetTier);
            float primaryHitSample = bp.ActCues.Count > 0
                ? Mathf.Clamp(bp.ActCues[0].HitTimestamp, 0.01f, meta.Duration * 0.95f)
                : Mathf.Clamp(meta.Duration * 0.10f, 0.01f, meta.Duration * 0.95f);

            var sampleTimes = new List<float>(16) {
                Mathf.Clamp(peakParticleTime, 0.01f, meta.Duration * 0.95f),
                meta.Duration * 0.25f,
                meta.Duration * 0.50f,
                meta.Duration * 0.75f
            };

            float maxT = Mathf.Max(0.05f, instance.EffectiveTotalDuration);
            var hitTimestamps = new List<float>(8);
            for (int i = 0; i < bp.ActCues.Count; i++) {
                ActCueSpec cue = bp.ActCues[i];
                if (cue == null) {
                    continue;
                }

                int hitCount = cue.TotalHitCount;
                for (int h = 0; h < hitCount; h++) {
                    ActHitEventSpec ev = cue.GetChronologicalHitEvent(h);
                    float hitT = Mathf.Clamp(ev.Timestamp, 0.01f, maxT * 0.95f);
                    hitTimestamps.Add(hitT);
                    AddDistinctSampleTime(sampleTimes, hitT);
                }
            }

            if (bp.ActCues.Count == 0) {
                AddDistinctSampleTime(sampleTimes, primaryHitSample);
            }

            if (meta.Duration > 0.80f) {
                float step = 0.30f;
                for (float t = step; t < meta.Duration - 0.05f; t += step) {
                    AddDistinctSampleTime(sampleTimes, t);
                }
            }

            sampleTimes.Sort();

            float maxPeakHardLayers = 0f;
            float maxP95HardLayers = 0f;
            float maxMeanHardLayers = 0f;
            float maxPeakSoftHaloLayers = 0f;
            float maxP95SoftHaloLayers = 0f;
            float maxMeanSoftHaloLayers = 0f;
            float maxRawPeakLayers = 0f;
            float maxElevatedCoverage = 0f;
            float maxTotalCoverage = 0f;
            float peakCoverageTime = primaryHitSample;
            float peakHardOverdrawTime = primaryHitSample;
            float peakSoftOverdrawTime = primaryHitSample;
            float impactMaxP95 = 0f;
            float impactMaxPeak = 0f;
            float sustainedMaxP95 = 0f;
            float sustainedMaxPeak = 0f;
            float sustainedExceedSpan = 0f;
            float currentSustainedRunStart = -1f;
            int res = Mathf.Clamp(options.OverdrawResolution, 64, 256);
            ActCueSpec primaryCue = bp.ActCues.Count > 0 ? bp.ActCues[0] : null;
            var unsupportedSeen = new HashSet<string>(StringComparer.Ordinal);
            var unsupportedList = new List<UnsupportedOverdrawShaderEntry>(4);

            for (int i = 0; i < sampleTimes.Count; i++) {
                float sampleT = sampleTimes[i];
                float effSampleT = rig.EvaluateActRigForAudit(sampleT, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, effSampleT, outSnapshot: null, rig.PreviewSubstepCallback);
                unsupportedList.Clear();
                OverdrawMeasurement allOd = rig.MeasureOverdraw(
                    res,
                    res,
                    StagePerspective.TopDownIso,
                    distance: -1f,
                    excludeFlatGroundDecalsFromCoverage: false,
                    useAutoFrame: true,
                    unsupportedShadersOut: unsupportedList);

                if (runOptionalChecks && unsupportedList.Count > 0) {
                    for (int u = 0; u < unsupportedList.Count; u++) {
                        UnsupportedOverdrawShaderEntry entry = unsupportedList[u];
                        string key = $"{(entry.IsParticleEmitter ? 'E' : 'N')}:{entry.TrackIndex}:{entry.ShaderName}";
                        if (!unsupportedSeen.Add(key)) {
                            continue;
                        }

                        string trackName = entry.RendererName;
                        string trackTag = string.Empty;
                        if (entry.IsParticleEmitter &&
                            entry.TrackIndex >= 0 &&
                            entry.TrackIndex < instance.CompiledEmitters.Count) {
                            trackName = instance.CompiledEmitters[entry.TrackIndex].Spec.Name;
                            trackTag = $"E{entry.TrackIndex + 1}";
                        } else if (!entry.IsParticleEmitter &&
                                   entry.TrackIndex >= 0 &&
                                   entry.TrackIndex < instance.NonParticleRenderers.Count) {
                            ResolveRendererIdentity(instance, instance.NonParticleRenderers[entry.TrackIndex], out trackName, out trackTag);
                        }

                        ResolveSourceLocationAndLine(sourceMap, trackName, trackTag, out string loc, out int line);
                        string shaderFix = $"Add an Overdraw SubShader (LOD 100) to shader '{entry.ShaderName}' or regenerate it via FxCustomShaderGenerator so overdraw telemetry includes this track.";
                        report.AddIssue(
                            FxAuditSeverity.Warning,
                            "FX_SIM_OVERDRAW_SHADER_UNSUPPORTED",
                            FormatCriticIssueMessage(
                                trackTag,
                                trackName,
                                loc,
                                $"Shader='{entry.ShaderName}' lacks SubShader LOD 100 (excluded from overdraw pass)",
                                "Multi-subshader FxStudio/* shader with LOD 100",
                                shaderFix),
                            filePath: loc,
                            line: line,
                            trackName: trackName,
                            trackTag: trackTag,
                            timestamp: sampleT,
                            fixHint: shaderFix);
                    }
                }

                if (allOd.PeakHardLayers > maxPeakHardLayers) {
                    maxPeakHardLayers = allOd.PeakHardLayers;
                }

                if (allOd.P95HardLayers > maxP95HardLayers) {
                    maxP95HardLayers = allOd.P95HardLayers;
                    peakHardOverdrawTime = sampleT;
                }

                if (allOd.MeanHardActiveLayers > maxMeanHardLayers) {
                    maxMeanHardLayers = allOd.MeanHardActiveLayers;
                }

                if (allOd.PeakSoftHaloLayers > maxPeakSoftHaloLayers) {
                    maxPeakSoftHaloLayers = allOd.PeakSoftHaloLayers;
                }

                if (allOd.P95SoftHaloLayers > maxP95SoftHaloLayers) {
                    maxP95SoftHaloLayers = allOd.P95SoftHaloLayers;
                    peakSoftOverdrawTime = sampleT;
                }

                if (allOd.MeanSoftHaloLayers > maxMeanSoftHaloLayers) {
                    maxMeanSoftHaloLayers = allOd.MeanSoftHaloLayers;
                }

                if (allOd.RawGeometryPeakLayers > maxRawPeakLayers) {
                    maxRawPeakLayers = allOd.RawGeometryPeakLayers;
                }

                if (allOd.ScreenCoverageRatio > maxTotalCoverage) {
                    maxTotalCoverage = allOd.ScreenCoverageRatio;
                    peakCoverageTime = sampleT;
                }

                bool inImpactWindow = false;
                for (int h = 0; h < hitTimestamps.Count; h++) {
                    if (Mathf.Abs(sampleT - hitTimestamps[h]) <= 0.12f) {
                        inImpactWindow = true;
                        break;
                    }
                }

                if (!inImpactWindow &&
                    bp.ActCues.Count == 0 &&
                    !meta.IsLooping &&
                    meta.Duration <= 0.75f &&
                    Mathf.Abs(sampleT - primaryHitSample) <= 0.12f) {
                    inImpactWindow = true;
                }

                if (inImpactWindow) {
                    currentSustainedRunStart = -1f;
                    if (allOd.P95HardLayers > impactMaxP95) {
                        impactMaxP95 = allOd.P95HardLayers;
                    }

                    if (allOd.PeakHardLayers > impactMaxPeak) {
                        impactMaxPeak = allOd.PeakHardLayers;
                    }
                } else {
                    if (allOd.P95HardLayers > sustainedMaxP95) {
                        sustainedMaxP95 = allOd.P95HardLayers;
                    }

                    if (allOd.PeakHardLayers > sustainedMaxPeak) {
                        sustainedMaxPeak = allOd.PeakHardLayers;
                    }

                    if (allOd.P95HardLayers > budget.MaxOverdrawLayers) {
                        if (currentSustainedRunStart < 0f) {
                            currentSustainedRunStart = sampleT;
                        }

                        float runSpan = sampleT - currentSustainedRunStart;
                        if (runSpan > sustainedExceedSpan) {
                            sustainedExceedSpan = runSpan;
                        }
                    } else {
                        currentSustainedRunStart = -1f;
                    }
                }

                if (runOptionalChecks) {
                    OverdrawMeasurement elevatedOd = rig.MeasureOverdraw(
                        res,
                        res,
                        StagePerspective.TopDownIso,
                        distance: -1f,
                        excludeFlatGroundDecalsFromCoverage: true,
                        useAutoFrame: true);
                    if (elevatedOd.ScreenCoverageRatio > maxElevatedCoverage) {
                        maxElevatedCoverage = elevatedOd.ScreenCoverageRatio;
                    }
                }
            }

            report.Metrics.PeakOverdrawLayers = maxPeakHardLayers;
            report.Metrics.PeakHardOverdrawLayers = maxPeakHardLayers;
            report.Metrics.P95HardOverdrawLayers = maxP95HardLayers;
            report.Metrics.MeanHardOverdrawLayers = maxMeanHardLayers;
            report.Metrics.PeakSoftHaloLayers = maxPeakSoftHaloLayers;
            report.Metrics.MeanSoftHaloLayers = maxMeanSoftHaloLayers;
            report.Metrics.PeakRawGeometryOverdrawLayers = maxRawPeakLayers;
            report.Metrics.OverdrawCoverageRatio = maxElevatedCoverage;
            report.Metrics.PeakCoverageRatio = maxTotalCoverage;

            bool isShortCombatBurst = !meta.IsLooping &&
                                      (meta.Category == FxCategory.MeleeSlash || meta.Category == FxCategory.Impact) &&
                                      meta.Duration <= 0.75f;

            bool impactExceeded = impactMaxP95 > budget.MaxOverdrawLayers * 1.35f ||
                                  impactMaxPeak > budget.MaxOverdrawLayers * 2.7f;
            bool sustainedExceeded = (sustainedMaxP95 > budget.MaxOverdrawLayers ||
                                      sustainedMaxPeak > budget.MaxOverdrawLayers * 2.0f) &&
                                     (sustainedExceedSpan >= 0.25f ||
                                      sustainedMaxP95 > budget.MaxOverdrawLayers * 1.35f);

            if (runOptionalChecks && (impactExceeded || sustainedExceeded)) {
                bool withinGeneralHeadroom = maxP95HardLayers <= budget.MaxOverdrawLayers * 2.0f &&
                                             maxPeakHardLayers <= budget.MaxOverdrawLayers * 3.5f;
                bool withinBurstPeakHeadroom = isShortCombatBurst &&
                                               maxP95HardLayers <= budget.MaxOverdrawLayers * 1.5f &&
                                               maxPeakHardLayers <= budget.MaxOverdrawLayers * 4.0f;
                bool withinImpactHeadroom = impactExceeded &&
                                            !sustainedExceeded &&
                                            impactMaxP95 <= budget.MaxOverdrawLayers * 2.7f &&
                                            impactMaxPeak <= budget.MaxOverdrawLayers * 5.4f;
                bool isOverdrawAdvisory = !isAdvisoryBudget &&
                                          (withinGeneralHeadroom || withinBurstPeakHeadroom || withinImpactHeadroom);
                FxAuditSeverity overdrawSeverity = (isAdvisoryBudget || isOverdrawAdvisory)
                    ? FxAuditSeverity.Info
                    : FxAuditSeverity.Warning;

                float effOdTime = rig.EvaluateActRigForAudit(peakHardOverdrawTime, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, effOdTime, outSnapshot: null, rig.PreviewSubstepCallback);
                rig.SetCameraPerspective(StagePerspective.TopDownIso, -1f, default, 1f, useAutoFrame: true);
                List<TrackContribution> topOd = CollectTopScreenContributors(
                    instance,
                    sourceMap,
                    rig.StageCamera,
                    effOdTime,
                    ContributorRankingMode.Overdraw,
                    maxCount: 2);
                string topOdStr = FormatTopContributors(topOd);
                string odFix = string.IsNullOrEmpty(topOdStr)
                    ? "Trim overlapping billboard sizes, use // @Cull Back on 3D shells, or stagger concurrent layers."
                    : $"Reduce overlap/size or set @Cull Back on top contributors ({topOdStr}).";
                string odMetric = string.IsNullOrEmpty(topOdStr)
                    ? $"P95Hard={maxP95HardLayers:0.0}, PeakHard={maxPeakHardLayers:0.0}, SoftHalo={maxPeakSoftHaloLayers:0.0}, RawGeom={maxRawPeakLayers:0.0}"
                    : $"P95Hard={maxP95HardLayers:0.0}, PeakHard={maxPeakHardLayers:0.0}, SoftHalo={maxPeakSoftHaloLayers:0.0}, RawGeom={maxRawPeakLayers:0.0} ({topOdStr})";

                report.AddIssue(
                    overdrawSeverity,
                    "FX_SIM_OVERDRAW_BUDGET",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        odMetric,
                        $"Limit<={budget.MaxOverdrawLayers:0.0} layers ({meta.BudgetTier})",
                        odFix),
                    timestamp: peakHardOverdrawTime,
                    fixHint: odFix);
            }

            if (runOptionalChecks && maxP95SoftHaloLayers > budget.MaxOverdrawLayers * 1.5f) {
                bool isSoftHaloAdvisory = isAdvisoryBudget ||
                                          maxP95SoftHaloLayers <= budget.MaxOverdrawLayers * 2.5f;
                float effSoftTime = rig.EvaluateActRigForAudit(peakSoftOverdrawTime, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, effSoftTime, outSnapshot: null, rig.PreviewSubstepCallback);
                rig.SetCameraPerspective(StagePerspective.TopDownIso, -1f, default, 1f, useAutoFrame: true);
                List<TrackContribution> topSoft = CollectTopScreenContributors(
                    instance,
                    sourceMap,
                    rig.StageCamera,
                    effSoftTime,
                    ContributorRankingMode.Overdraw,
                    maxCount: 2);
                string topSoftStr = FormatTopContributors(topSoft);
                string softFix = string.IsNullOrEmpty(topSoftStr)
                    ? "Tighten alpha falloff tails or trim large low-alpha halo quads."
                    : $"Tighten alpha falloff tails or trim halo quad sizes on top contributors ({topSoftStr}).";
                string softMetric = string.IsNullOrEmpty(topSoftStr)
                    ? $"P95SoftHalo={maxP95SoftHaloLayers:0.0}, PeakSoftHalo={maxPeakSoftHaloLayers:0.0}"
                    : $"P95SoftHalo={maxP95SoftHaloLayers:0.0}, PeakSoftHalo={maxPeakSoftHaloLayers:0.0} ({topSoftStr})";

                report.AddIssue(
                    isSoftHaloAdvisory ? FxAuditSeverity.Info : FxAuditSeverity.Warning,
                    "FX_SIM_SOFT_HALO_OVERDRAW",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        softMetric,
                        $"Limit<={budget.MaxOverdrawLayers * 1.5f:0.0} layers ({meta.BudgetTier})",
                        softFix),
                    timestamp: peakSoftOverdrawTime,
                    fixHint: softFix);
            }

            float coverageLimit;
            if (meta.BudgetTier == FxBudgetTier.HeavyBoss || meta.BudgetTier == FxBudgetTier.Showcase) {
                coverageLimit = Mathf.Max(options.MaxScreenOcclusionRatio, 0.80f);
            } else if (meta.BudgetTier == FxBudgetTier.HeroSkill) {
                coverageLimit = Mathf.Max(options.MaxScreenOcclusionRatio, 0.72f);
            } else {
                coverageLimit = options.MaxScreenOcclusionRatio;
            }

            float sustainedOcclusionSeconds = 0f;
            if (runOptionalChecks &&
                maxElevatedCoverage > coverageLimit &&
                (meta.IsLooping || meta.Duration >= options.MaxSustainedCameraOcclusionSeconds)) {
                sustainedOcclusionSeconds = MeasureSustainedTopDownIsoOcclusionSeconds(
                    rig,
                    instance,
                    primaryCue,
                    driver,
                    safeSeed,
                    meta,
                    coverageLimit);
            }

            report.Metrics.SustainedCameraOcclusionSeconds = sustainedOcclusionSeconds;
            if (runOptionalChecks && sustainedOcclusionSeconds > options.MaxSustainedCameraOcclusionSeconds) {
                string occFix = "Shrink elevated translucent meshes/smoke or shorten opaque dwell time so gameplay stays readable.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_SIM_CAMERA_OCCLUSION",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"SustainedOcclusion={sustainedOcclusionSeconds:0.00}s (peak={maxElevatedCoverage * 100f:0.0}%)",
                        $"Limit<={options.MaxSustainedCameraOcclusionSeconds:0.00}s above {coverageLimit * 100f:0.0}%",
                        occFix),
                    timestamp: primaryHitSample,
                    fixHint: occFix);
            }

            if (maxTotalCoverage < options.MinScreenVisibilityRatio) {
                FxAuditSeverity visSev = maxTotalCoverage < 0.001f ? FxAuditSeverity.Error : FxAuditSeverity.Warning;
                if (runOptionalChecks || visSev == FxAuditSeverity.Error) {
                    string visFix = "Increase track scale, alpha, or camera framing tightness so the FX reads clearly in TopDownIso.";
                    report.AddIssue(
                        visSev,
                        "FX_SIM_LOW_VISIBILITY",
                        FormatCriticIssueMessage(
                            "GLOBAL",
                            meta.Id,
                            string.Empty,
                            $"PeakCoverage={maxTotalCoverage * 100f:0.00}%",
                            $"Limit>={options.MinScreenVisibilityRatio * 100f:0.0}%",
                            visFix),
                        timestamp: primaryHitSample,
                        fixHint: visFix);
                }
            } else if (runOptionalChecks &&
                       meta.BoundsHintRadius > 0.25f &&
                       report.Metrics.BoundsRadius < meta.BoundsHintRadius * options.MinBoundsRadiusRatio) {
                string radFix = $"Scale FX geometry up or lower Meta.BoundsHintRadius to ~{Mathf.Max(0.25f, report.Metrics.BoundsRadius):0.00}m.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_SIM_LOW_VISIBILITY",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"BoundsRadius={report.Metrics.BoundsRadius:0.00}m",
                        $"Limit>={options.MinBoundsRadiusRatio * 100f:0}% of BoundsHintRadius ({meta.BoundsHintRadius:0.00}m)",
                        radFix),
                    timestamp: primaryHitSample,
                    fixHint: radFix);
            }

            float beautyEvalTime = maxTotalCoverage > 0f
                ? peakCoverageTime
                : Mathf.Max(primaryHitSample, Mathf.Clamp(peakParticleTime, 0.01f, meta.Duration * 0.95f));
            float effBeautyTime = rig.EvaluateActRigForAudit(beautyEvalTime, primaryCue);
            driver.EvaluateAtTime(instance, safeSeed, effBeautyTime, outSnapshot: null, rig.PreviewSubstepCallback);
            BeautyVisibilityMeasurement beautyVis = rig.MeasureBeautyVisibility(64, 64, StagePerspective.TopDownIso);

            if ((beautyVis.ChangedPixelCount == 0 || beautyVis.MaxColorDelta < 0.025f) &&
                Mathf.Abs(primaryHitSample - beautyEvalTime) > 0.02f) {
                float fallbackEffTime = rig.EvaluateActRigForAudit(primaryHitSample, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, fallbackEffTime, outSnapshot: null, rig.PreviewSubstepCallback);
                beautyVis = rig.MeasureBeautyVisibility(64, 64, StagePerspective.TopDownIso);
                beautyEvalTime = primaryHitSample;
            }

            if (beautyVis.ChangedPixelCount == 0 || beautyVis.MaxColorDelta < 0.025f) {
                string invisFix = "Verify track shaders compile cleanly, output alpha > 0, and are not fully occluded or culled away from the camera.";
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SIM_BEAUTY_INVISIBLE",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"ChangedPixels={beautyVis.ChangedPixelCount}, MaxColorDelta={beautyVis.MaxColorDelta:0.000}",
                        "ChangedPixels>0, MaxColorDelta>=0.025",
                        invisFix),
                    timestamp: beautyEvalTime,
                    fixHint: invisFix);
            }
        }

        private static bool CheckGroundAoeFootprintSymmetry(
            IsoStagingRig rig,
            FxBlueprint bp,
            FxTimeDriver driver,
            SimAuditOptions options,
            uint safeSeed,
            FxMeta meta,
            float maxBoundsRadius,
            float peakParticleTime,
            FxAuditReport report) {
            if (rig == null ||
                bp == null ||
                meta.Category != FxCategory.GroundAoe ||
                meta.AllowAsymmetricGroundFootprint ||
                bp.Decals.Count == 0) {
                return false;
            }

            float dur = Mathf.Max(0.05f, meta.Duration);
            var sampleTimes = new List<float>(8) {
                Mathf.Clamp(peakParticleTime, 0.01f, dur * 0.95f),
                dur * 0.25f,
                dur * 0.50f,
                dur * 0.75f
            };
            for (int i = 0; i < bp.ActCues.Count; i++) {
                ActCueSpec cue = bp.ActCues[i];
                if (cue != null) {
                    AddDistinctSampleTime(sampleTimes, Mathf.Clamp(cue.HitTimestamp, 0.01f, dur * 0.95f));
                }
            }

            sampleTimes.Sort();
            float orthoHalfHeight = Mathf.Max(2.0f, Mathf.Max(meta.BoundsHintRadius * 1.35f, maxBoundsRadius * 1.25f));
            AoeFootprintMeasurement fp = rig.MeasureDecalFootprintOrthographic(
                driver,
                safeSeed,
                sampleTimes,
                orthoHalfHeight,
                resolution: 128);

            report.Metrics.AoeFootprintCentroidOffset = fp.CentroidOffsetFromOrigin;
            report.Metrics.AoeFootprintMaxRadius = fp.MaxRadius;
            report.Metrics.AoeFootprintSymmetryRatio = fp.QuadrantSymmetryRatio;

            if (fp.ActivePixelCount >= 24 && fp.MaxRadius > 0.1f) {
                float centroidRatio = fp.CentroidOffsetFromOrigin / Mathf.Max(0.1f, fp.MaxRadius);
                if (centroidRatio > options.MaxAoeCentroidOffsetRatio) {
                    string fix = "Center GroundDecal offsets around origin or set Meta.AllowAsymmetricGroundFootprint = true for intentionally directional AoEs.";
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_AOE_ASYMMETRIC_FOOTPRINT",
                        FormatCriticIssueMessage(
                            "GLOBAL",
                            meta.Id,
                            string.Empty,
                            $"AoeCentroidOffset={fp.CentroidOffsetFromOrigin:0.00}m ({centroidRatio:0.00} of maxR={fp.MaxRadius:0.00}m)",
                            $"Ratio<={options.MaxAoeCentroidOffsetRatio:0.00}",
                            fix),
                        timestamp: peakParticleTime,
                        fixHint: fix);
                }

                if (fp.QuadrantSymmetryRatio < options.MinAoeQuadrantSymmetryRatio) {
                    string fix = "Balance decal quadrant coverage (check polar UV wrap / StartAngle / SweepAngle) or set Meta.AllowAsymmetricGroundFootprint = true.";
                    report.AddIssue(
                        FxAuditSeverity.Warning,
                        "FX_SIM_AOE_ASYMMETRIC_FOOTPRINT",
                        FormatCriticIssueMessage(
                            "GLOBAL",
                            meta.Id,
                            string.Empty,
                            $"AoeSymmetryRatio={fp.QuadrantSymmetryRatio:0.00} (NE={fp.QuadrantWeightNE:0.0}, NW={fp.QuadrantWeightNW:0.0}, SE={fp.QuadrantWeightSE:0.0}, SW={fp.QuadrantWeightSW:0.0})",
                            $"Limit>={options.MinAoeQuadrantSymmetryRatio:0.00}",
                            fix),
                        timestamp: peakParticleTime,
                        fixHint: fix);
                }
            }

            return true;
        }

        private static void AddDistinctSampleTime(List<float> times, float t) {
            for (int i = 0; i < times.Count; i++) {
                if (Mathf.Abs(times[i] - t) < 0.015f) {
                    return;
                }
            }

            times.Add(t);
        }

        private static float MeasureSustainedTopDownIsoOcclusionSeconds(
            IsoStagingRig rig,
            FxCompiledInstance instance,
            ActCueSpec primaryCue,
            FxTimeDriver driver,
            uint safeSeed,
            FxMeta meta,
            float coverageLimit) {
            const float scanHz = 15f;
            float dur = Mathf.Max(0.05f, meta.Duration);
            int scanSteps = Mathf.Max(3, Mathf.CeilToInt(dur * scanHz));
            float scanDt = dur / scanSteps;

            float currentRun = 0f;
            float maxRun = 0f;
            float leadingRun = 0f;
            bool inLeadingRun = true;

            for (int s = 0; s < scanSteps; s++) {
                float t = (s + 0.5f) * scanDt;
                float effT = rig.EvaluateActRigForAudit(t, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, effT, outSnapshot: null, rig.PreviewSubstepCallback);
                OverdrawMeasurement od = rig.MeasureOverdraw(
                    64,
                    64,
                    StagePerspective.TopDownIso,
                    distance: -1f,
                    excludeFlatGroundDecalsFromCoverage: true,
                    useAutoFrame: true);

                if (od.ScreenCoverageRatio > coverageLimit) {
                    currentRun += scanDt;
                    if (currentRun > maxRun) {
                        maxRun = currentRun;
                    }

                    if (inLeadingRun) {
                        leadingRun += scanDt;
                    }
                } else {
                    currentRun = 0f;
                    inLeadingRun = false;
                }
            }

            if (meta.IsLooping && currentRun > 0f && leadingRun > 0f) {
                float wrappedRun = currentRun + leadingRun;
                if (wrappedRun > dur) {
                    wrappedRun = dur;
                }

                if (wrappedRun > maxRun) {
                    maxRun = wrappedRun;
                }
            }

            return maxRun;
        }

        private static void CheckDoubleAnchorHeightOffset(FxBlueprint bp, FxAuditReport report) {
            if (bp == null || report == null) {
                return;
            }

            FxMeta meta = bp.Meta;
            bool centerMounted = meta.AnchorMode == FxAnchorMode.CasterCenter ||
                                 meta.AnchorMode == FxAnchorMode.TargetCenter ||
                                 meta.IsProjectile;
            if (!centerMounted) {
                return;
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                Mesh3DSpec m = bp.Meshes3D[i];
                if (m.Socket == FxTrackSocket.DefaultRoot &&
                    string.IsNullOrWhiteSpace(m.ParentMotionName) &&
                    string.IsNullOrWhiteSpace(m.ParentMeshName)) {
                    ReportDoubleAnchorIfHigh(report, meta, m.Name, $"M{i + 1}", m.LocalOffset.y);
                }
            }

            for (int i = 0; i < bp.Emitters.Count; i++) {
                EmitterSpec e = bp.Emitters[i];
                if (e.Socket == FxTrackSocket.DefaultRoot && string.IsNullOrWhiteSpace(e.ParentMotionName)) {
                    ReportDoubleAnchorIfHigh(report, meta, e.Name, $"E{i + 1}", e.LocalOffset.y);
                }
            }

            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                RibbonTrailSpec rt = bp.RibbonTrails[i];
                if (rt.Socket == FxTrackSocket.DefaultRoot && string.IsNullOrWhiteSpace(rt.ParentMotionName)) {
                    ReportDoubleAnchorIfHigh(report, meta, rt.Name, $"RB{i + 1}", rt.LocalOffset.y);
                }
            }

            for (int i = 0; i < bp.Trails.Count; i++) {
                TrailSpec tr = bp.Trails[i];
                if (tr.Socket == FxTrackSocket.DefaultRoot && string.IsNullOrWhiteSpace(tr.ParentMotionName)) {
                    ReportDoubleAnchorIfHigh(report, meta, tr.Name, $"T{i + 1}", tr.LocalOffset.y + tr.HeightOffset);
                }
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                TrackArraySpec ma = bp.MeshArrays[i];
                if (ma.Socket == FxTrackSocket.DefaultRoot && string.IsNullOrWhiteSpace(ma.ParentMotionName)) {
                    ReportDoubleAnchorIfHigh(report, meta, ma.Name, $"MA{i + 1}", ma.LocalOffset.y);
                }
            }

            for (int i = 0; i < bp.Shields.Count; i++) {
                ShieldSpec sh = bp.Shields[i];
                if (sh.Socket == FxTrackSocket.DefaultRoot && string.IsNullOrWhiteSpace(sh.ParentMotionName)) {
                    ReportDoubleAnchorIfHigh(report, meta, sh.Name, $"SH{i + 1}", sh.LocalOffset.y);
                }
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                GpuFieldSpec gf = bp.GpuFields[i];
                if (gf.Socket == FxTrackSocket.DefaultRoot && string.IsNullOrWhiteSpace(gf.ParentMotionName)) {
                    ReportDoubleAnchorIfHigh(report, meta, gf.Name, $"GF{i + 1}", gf.LocalOffset.y);
                }
            }
        }

        private static void ReportDoubleAnchorIfHigh(
            FxAuditReport report,
            in FxMeta meta,
            string trackName,
            string trackTag,
            float localY) {
            if (localY < 0.75f) {
                return;
            }

            string fix = "Set LocalOffset.y near 0f or switch Meta.AnchorMode to OriginGround.";
            report.AddIssue(
                FxAuditSeverity.Warning,
                "FX_ADV_DOUBLE_ANCHOR_HEIGHT",
                FormatCriticIssueMessage(
                    trackTag,
                    trackName,
                    string.Empty,
                    $"LocalOffset.y={localY:0.00}m on {meta.AnchorMode}{(meta.IsProjectile ? " (IsProjectile)" : string.Empty)} -> ~{0.95f + localY:0.00}m",
                    "LocalOffset.y<0.75m when center-mounted",
                    fix),
                trackName: trackName,
                trackTag: trackTag,
                fixHint: fix);
        }
    }
}
