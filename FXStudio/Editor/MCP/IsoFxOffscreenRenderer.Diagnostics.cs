using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Export;
using FxStudio.Editor.Staging;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        public static CaptureOutput CaptureWindow(CaptureWindowRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureWindowRequest cannot be null.");
            }

            if (float.IsNaN(req.StartTime) || float.IsInfinity(req.StartTime) || req.StartTime < 0f) {
                throw new FxStudioBuildException($"CaptureWindow startTime must be finite and >= 0, got {req.StartTime}.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            if (persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) {
                throw new FxStudioBuildException(
                    $"CaptureWindow requires a single camera perspective, not '{persp}'.");
            }

            StagePerspective stagePersp = ToStagePerspective(persp);
            StageDiagnosticMode diagMode = ParseDiagnosticMode(req.DiagnosticMode);
            StageLightingPreset lighting = ParseLighting(req.Lighting);

            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int tileSize = Mathf.Clamp(req.TileSize, 192, 1024);
            int maxTiles = Mathf.Clamp(req.MaxTiles, 2, 32);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;

            var tiles = new List<ContactTile>(maxTiles);
            var telemetryAcc = new TrackTelemetryAccumulator();
            var sampledTimes = new List<object>(maxTiles);
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                    PreviewPresentation pres = rig.ActivePresentation;
                    rig.SetStageVisibility(
                        req.ShowStage,
                        req.ShowStage && pres.ShowCaster,
                        req.ShowStage && pres.ShowTarget,
                        req.ShowStage && pres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);

                    if (float.IsNaN(req.StartTime) || float.IsInfinity(req.StartTime)) {
                        throw new FxStudioBuildException($"CaptureWindow StartTime must be finite, got {req.StartTime}.");
                    }

                    if (req.EndTime.HasValue && (float.IsNaN(req.EndTime.Value) || float.IsInfinity(req.EndTime.Value))) {
                        throw new FxStudioBuildException($"CaptureWindow EndTime must be finite, got {req.EndTime.Value}.");
                    }

                    float maxTimeline = FxEditorExportService.ComputeMaxTimelineSeconds(definition, compiled, enableActPlayback: true);
                    float startTime = Mathf.Clamp(req.StartTime, 0f, maxTimeline + 0.5f);
                    float defaultEnd = Mathf.Min(maxTimeline + 0.05f, startTime + 0.35f);
                    float endTime = req.EndTime.HasValue
                        ? Mathf.Max(startTime + (1f / fps), req.EndTime.Value)
                        : Mathf.Max(startTime + (1f / fps), defaultEnd);
                    endTime = Mathf.Min(endTime, maxTimeline + 1.0f);

                    float stepSec = 1f / fps;
                    var times = new List<float>(maxTiles);
                    for (float t = startTime; t <= endTime + 1e-5f; t += stepSec) {
                        times.Add(Mathf.Min(t, endTime));
                    }

                    if (times.Count == 0 || Mathf.Abs(times[times.Count - 1] - endTime) > 1e-4f) {
                        times.Add(endTime);
                    }

                    if (times.Count > maxTiles) {
                        var resampled = new List<float>(maxTiles);
                        for (int i = 0; i < maxTiles; i++) {
                            float u = i / (float)(maxTiles - 1);
                            resampled.Add(Mathf.Lerp(startTime, endTime, u));
                        }

                        times = resampled;
                    }

                    FxMetricsBudget budget = FxMetricsBudget.Resolve(in meta);
                    var snap = new FxFrameSnapshot();
                    for (int i = 0; i < times.Count; i++) {
                        float t = times[i];
                        sampledTimes.Add(t);
                        int approxFrame = Mathf.RoundToInt(t * fps);

                        rig.EvaluateAtTime(t, seed, enableActPlayback: true, outSnapshot: snap);
                        rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);

                        List<TrackTelemetryEntry> frameTracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                        telemetryAcc.RecordSample(rig, approxFrame, rig.StageCamera);

                        bool hasClip = false;
                        int visCount = 0;
                        float minAlpha = 1f;
                        for (int k = 0; k < frameTracks.Count; k++) {
                            if (frameTracks[k].IsVisible) {
                                visCount++;
                                if (frameTracks[k].IsClippingFloor) {
                                    hasClip = true;
                                }

                                if (frameTracks[k].EvaluatedAlpha < minAlpha) {
                                    minAlpha = frameTracks[k].EvaluatedAlpha;
                                }
                            }
                        }

                        Texture2D tileTex;
                        string sub;
                        if (diagMode == StageDiagnosticMode.OverdrawHeatmap) {
                            OverdrawMeasurement od = rig.CaptureOverdrawPixelsFromCurrentCamera(
                                tileSize,
                                tileSize,
                                excludeFlatGroundDecalsFromCoverage: false,
                                out Color[] rawPixels);
                            Texture2D backdropTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            try {
                                tileTex = ContactSheetStitcher.BuildOverdrawHeatmapTexture(
                                    backdropTex,
                                    rawPixels,
                                    tileSize,
                                    tileSize,
                                    od,
                                    budget.MaxOverdrawLayers,
                                    topHeader: null,
                                    bottomStats: null);
                            } finally {
                                if (backdropTex != null) {
                                    UnityEngine.Object.DestroyImmediate(backdropTex);
                                }
                            }

                            sub = string.Format(
                                CultureInfo.InvariantCulture,
                                "Peak={0:0.0}x Mean={1:0.0}x P={2}",
                                od.PeakLayers,
                                od.MeanActiveLayers,
                                snap.AliveParticleCount);
                        } else if (diagMode == StageDiagnosticMode.BoundsWireframe) {
                            tileTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                            ContactSheetStitcher.OverlayBoundsWireframe(
                                tileTex,
                                rig.StageCamera,
                                snap,
                                meta,
                                topHeader: null,
                                bottomStats: null,
                                anchorOrigin);
                            sub = snap.HasValidBounds
                                ? string.Format(
                                    CultureInfo.InvariantCulture,
                                    "Y=[{0:0.00}..{1:0.00}] P={2}{3}",
                                    snap.WorldBounds.min.y,
                                    snap.WorldBounds.max.y,
                                    snap.AliveParticleCount,
                                    hasClip ? " [CLIP]" : string.Empty)
                                : string.Format(CultureInfo.InvariantCulture, "NoBounds P={0}", snap.AliveParticleCount);
                        } else if (diagMode == StageDiagnosticMode.TrackAttribution) {
                            tileTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            ContactSheetStitcher.OverlayTrackAttribution(tileTex, frameTracks, topHeader: null);
                            sub = visCount > 0
                                ? string.Format(CultureInfo.InvariantCulture, "V={0} aMin={1:0.00} P={2}{3}", visCount, minAlpha, snap.AliveParticleCount, hasClip ? " [CLIP]" : string.Empty)
                                : string.Format(CultureInfo.InvariantCulture, "V=0 P={0}", snap.AliveParticleCount);
                        } else {
                            tileTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            sub = visCount > 0
                                ? string.Format(CultureInfo.InvariantCulture, "V={0} aMin={1:0.00} P={2}{3}", visCount, minAlpha, snap.AliveParticleCount, hasClip ? " [CLIP]" : string.Empty)
                                : string.Format(CultureInfo.InvariantCulture, "V=0 P={0}", snap.AliveParticleCount);
                        }

                        tiles.Add(new ContactTile {
                            Texture = tileTex,
                            Title = string.Format(CultureInfo.InvariantCulture, "t={0:0.000}s (F{1})", t, approxFrame),
                            Subtitle = sub,
                            HasAccentBorder = hasClip,
                            AccentBorderColor = new Color32(255, 72, 72, 255)
                        });
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    int columns = tiles.Count <= 4 ? tiles.Count : (tiles.Count <= 12 ? 4 : 6);
                    string headerTitle = $"{meta.Id}  WINDOW [{startTime:0.000}s..{endTime:0.000}s]  @{fps:0.##}fps";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Persp={0} | Mode={1} | Dist={2:0.0}m{3} | Seed={4} | Light={5}",
                        stagePersp,
                        diagMode,
                        appliedDist,
                        autoFrame ? " (Auto)" : string.Empty,
                        seed,
                        lighting);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, $"window_{FxEditorExportService.FormatFpsToken(fps)}fps");
                    string previewPath = string.Empty;
                    string previewMime = string.Empty;
                    if (req.AttachInlineImage) {
                        PrepareMcpPreviewImage(stitched, outPath, out previewPath, out previewMime);
                    }

                    telemetryAcc.BuildMetadata(out List<object> tracksMeta, out List<object> anomaliesMeta);
                    List<object> lifecyclesMeta = CollectLifecycleJsonForMountedRig(rig, definition, seed);

                    var output = new CaptureOutput {
                        Success = true,
                        Action = "captureWindow",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = stagePersp.ToString(),
                        DiagnosticMode = diagMode.ToString(),
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "startTime", startTime },
                            { "endTime", endTime },
                            { "fps", fps },
                            { "sampledTimes", sampledTimes },
                            { "autoFrameBounds", autoFrame },
                            { "appliedCameraDistance", appliedDist }
                        }
                    };
                    output.SetTrackTelemetry(tracksMeta, anomaliesMeta, lifecyclesMeta);
                    return output;
                } finally {
                    DisposeTileTextures(tiles);
                    if (stitched != null) {
                        UnityEngine.Object.DestroyImmediate(stitched);
                    }

                    if (sharedRt != null) {
                        sharedRt.Release();
                        UnityEngine.Object.DestroyImmediate(sharedRt);
                    }
                }
            }
        }

        public static CaptureOutput CaptureAnomalies(CaptureAnomaliesRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureAnomaliesRequest cannot be null.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            if (persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) {
                throw new FxStudioBuildException(
                    $"CaptureAnomalies requires a single camera perspective, not '{persp}'.");
            }

            StagePerspective stagePersp = ToStagePerspective(persp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);
            int tileSize = Mathf.Clamp(req.TileSize, 256, 768);
            int maxAnomalies = Mathf.Clamp(req.MaxAnomalies, 1, 8);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;

            var tiles = new List<ContactTile>(maxAnomalies * 3);
            var anomalyOut = new List<object>(maxAnomalies);
            var telemetryAcc = new TrackTelemetryAccumulator();
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    FxAuditReport auditReport = FxAuditorRunner.AuditDefinitionFull(
                        definition,
                        sourceFilePath: null,
                        new SimAuditOptions { Seed = seed },
                        existingRig: rig);

                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                    PreviewPresentation pres = rig.ActivePresentation;
                    rig.SetStageVisibility(
                        req.ShowStage,
                        req.ShowStage && pres.ShowCaster,
                        req.ShowStage && pres.ShowTarget,
                        req.ShowStage && pres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);

                    float maxTimeline = FxEditorExportService.ComputeMaxTimelineSeconds(definition, compiled, enableActPlayback: true);
                    List<FxAuditIssue> selectedIssues = SelectRepresentativeAnomalies(auditReport, maxAnomalies);

                    if (selectedIssues.Count == 0) {
                        float[] cleanTimes = {
                            0f,
                            Mathf.Clamp(meta.Duration * 0.35f, 0.01f, maxTimeline),
                            Mathf.Clamp(meta.Duration * 0.85f, 0.02f, maxTimeline)
                        };
                        string[] labels = { "CLEAN: START", "CLEAN: PEAK", "CLEAN: END" };

                        for (int i = 0; i < 3; i++) {
                            float t = cleanTimes[i];
                            rig.EvaluateAtTime(t, seed, enableActPlayback: true);
                            rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                            telemetryAcc.RecordSample(rig, Mathf.RoundToInt(t * 60f), rig.StageCamera);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = labels[i],
                                Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.000}s | 0 ANOMALIES", t),
                                HasAccentBorder = i == 1,
                                AccentBorderColor = new Color32(95, 235, 145, 255)
                            });
                        }
                    } else {
                        const float step60 = 1f / 60f;
                        for (int a = 0; a < selectedIssues.Count; a++) {
                            FxAuditIssue issue = selectedIssues[a];
                            float tErr = ResolveAnomalyTimestamp(issue, auditReport, compiled, maxTimeline);
                            float tBefore = Mathf.Max(0f, tErr - step60);
                            float tAfter = Mathf.Min(maxTimeline, tErr + step60);
                            if (tErr <= 1e-4f) {
                                tAfter = Mathf.Min(maxTimeline, step60);
                            }

                            rig.EvaluateAtTime(tBefore, seed, enableActPlayback: true);
                            rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                            List<TrackTelemetryEntry> beforeTracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                            TrackTelemetryEntry beforeTarget = FindMatchingTrack(beforeTracks, issue);
                            Texture2D beforeTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = beforeTex,
                                Title = string.Format(CultureInfo.InvariantCulture, "#{0} BEFORE t={1:0.000}s", a + 1, tBefore),
                                Subtitle = string.IsNullOrEmpty(issue.TrackName) ? issue.Code : $"Track={issue.TrackName}"
                            });

                            rig.EvaluateAtTime(tErr, seed, enableActPlayback: true);
                            rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                            List<TrackTelemetryEntry> atTracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                            telemetryAcc.RecordSample(rig, Mathf.RoundToInt(tErr * 60f), rig.StageCamera);
                            TrackTelemetryEntry atTarget = FindMatchingTrack(atTracks, issue) ?? beforeTarget;
                            Texture2D atTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            ContactSheetStitcher.OverlayAnomalyHighlight(
                                atTex,
                                atTarget,
                                issue,
                                dashedRing: false,
                                footerHint: issue.FixHint);
                            tiles.Add(new ContactTile {
                                Texture = atTex,
                                Title = string.Format(CultureInfo.InvariantCulture, "#{0} AT {1} t={2:0.000}s", a + 1, issue.Code, tErr),
                                Subtitle = issue.Line > 0 ? $"L{issue.Line} | {issue.Severity}" : issue.Severity.ToString(),
                                HasAccentBorder = true,
                                AccentBorderColor = new Color32(255, 58, 52, 255)
                            });

                            rig.EvaluateAtTime(tAfter, seed, enableActPlayback: true);
                            rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                            List<TrackTelemetryEntry> afterTracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                            TrackTelemetryEntry afterTarget = FindMatchingTrack(afterTracks, issue);
                            Texture2D afterTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            bool vanished = afterTarget == null || !afterTarget.IsVisible;
                            if (vanished && (atTarget != null || beforeTarget != null)) {
                                ContactSheetStitcher.OverlayAnomalyHighlight(
                                    afterTex,
                                    atTarget ?? beforeTarget,
                                    issue,
                                    dashedRing: true,
                                    footerHint: "Track vanished after pop");
                            }

                            tiles.Add(new ContactTile {
                                Texture = afterTex,
                                Title = string.Format(CultureInfo.InvariantCulture, "#{0} AFTER t={1:0.000}s", a + 1, tAfter),
                                Subtitle = vanished ? "TRACK VANISHED" : "NEXT FRAME",
                                HasAccentBorder = vanished && string.Equals(issue.Code, "FX_SIM_ABRUPT_TRACK_POP", StringComparison.Ordinal),
                                AccentBorderColor = new Color32(255, 145, 55, 255)
                            });

                            anomalyOut.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "code", issue.Code ?? string.Empty },
                                { "severity", issue.Severity.ToString() },
                                { "trackName", issue.TrackName ?? string.Empty },
                                { "trackTag", issue.TrackTag ?? string.Empty },
                                { "timestamp", tErr },
                                { "line", issue.Line },
                                { "filePath", issue.FilePath ?? string.Empty },
                                { "message", issue.Message ?? string.Empty },
                                { "fixHint", issue.FixHint ?? string.Empty }
                            });
                        }
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    int columns = 3;
                    string headerTitle = selectedIssues.Count == 0
                        ? $"{meta.Id}  ANOMALY CHECK  [PASSED: 0 ISSUES]"
                        : $"{meta.Id}  ANOMALY SHEET  [{selectedIssues.Count} ISSUE(S) | BEFORE / AT / AFTER]";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Persp={0} | Seed={1} | Light={2}",
                        stagePersp,
                        seed,
                        lighting);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, "anomalies");
                    string previewPath = string.Empty;
                    string previewMime = string.Empty;
                    if (req.AttachInlineImage) {
                        PrepareMcpPreviewImage(stitched, outPath, out previewPath, out previewMime);
                    }

                    telemetryAcc.BuildMetadata(out List<object> tracksMeta, out _);
                    List<object> lifecyclesMeta = SerializeLifecycleList(auditReport.TrackLifecycles);

                    var output = new CaptureOutput {
                        Success = true,
                        Action = "captureAnomalies",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = stagePersp.ToString(),
                        DiagnosticMode = "AnomalyHighlight",
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "auditPassed", auditReport.Passed },
                            { "anomalyCount", selectedIssues.Count },
                            { "totalIssueCount", auditReport.Issues.Count },
                            { "autoFrameBounds", autoFrame },
                            { "appliedCameraDistance", appliedDist }
                        }
                    };
                    output.SetTrackTelemetry(tracksMeta, anomalyOut, lifecyclesMeta);
                    return output;
                } finally {
                    DisposeTileTextures(tiles);
                    if (stitched != null) {
                        UnityEngine.Object.DestroyImmediate(stitched);
                    }

                    if (sharedRt != null) {
                        sharedRt.Release();
                        UnityEngine.Object.DestroyImmediate(sharedRt);
                    }
                }
            }
        }

        public static CaptureOutput ExportContactSheet(ExportContactSheetRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("ExportContactSheetRequest cannot be null.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            FxExportDirectionMode directionMode = ResolveExportDirectionMode(persp, out StagePerspective stagePersp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int tileSize = Mathf.Clamp(req.TileSize > 0 ? req.TileSize : 512, 192, 1024);

            bool showTarget = IsoStagingRig.ShouldShowTargetForCategory(meta.Category);
            bool hasMilestones = req.Milestones != null && req.Milestones.Length > 0;

            FxExportResult exportRes = FxEditorExportService.ExportContactSheetPng(new FxContactSheetExportRequest {
                View = new FxRigViewSettings {
                    Definition = definition,
                    Scale = 1.0f,
                    Seed = seed,
                    Perspective = stagePersp,
                    DirectionMode = directionMode,
                    CameraDistance = req.Distance,
                    FovOverride = req.FovOverride,
                    FramingMode = req.AutoFrameBounds ? FxCameraFramingMode.AutoFitBounds : FxCameraFramingMode.FixedDistance,
                    Lighting = lighting,
                    ShowFloor = req.ShowStage,
                    ShowCaster = req.ShowStage,
                    ShowTarget = req.ShowStage && showTarget,
                    AutoStageDummiesFromMeta = req.ShowStage,
                    EnableActPlayback = true
                },
                NormalizedMilestones = hasMilestones ? req.Milestones : null,
                SampleByFps = !hasMilestones,
                Columns = req.Columns,
                TileSize = tileSize,
                Fps = fps,
                MaxTiles = Mathf.Clamp(req.MaxTiles > 0 ? req.MaxTiles : 36, 1, 64),
                IncludeDebugOverlays = req.IncludeDebugOverlays,
                OutputPath = req.OutputPath,
                OutputDirectory = req.OutputDirectory
            });

            List<object> lifecyclesMeta;
            using (var rig = new IsoStagingRig()) {
                rig.ApplyLightingPreset(lighting);
                rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                lifecyclesMeta = CollectLifecycleJsonForMountedRig(rig, definition, seed, measurePerTrackSaturation: false);
            }

            PrepareMcpPreviewFromFile(exportRes.PrimaryFilePath, out string previewPath, out string previewMime);

            var output = new CaptureOutput {
                Success = exportRes.Success,
                Action = "exportContactSheet",
                FxId = meta.Id,
                FilePath = exportRes.PrimaryFilePath,
                McpPreviewPath = previewPath,
                McpPreviewMimeType = previewMime,
                Width = exportRes.Width > 0 ? exportRes.Width : tileSize,
                Height = exportRes.Height > 0 ? exportRes.Height : tileSize,
                Perspective = persp.ToString(),
                DiagnosticMode = "ContactSheetPng",
                Lighting = lighting.ToString(),
                Seed = seed,
                Duration = meta.Duration,
                FrameCount = exportRes.FrameCount,
                ExtraMetadata = {
                    { "fps", fps },
                    { "tileSize", tileSize },
                    { "includeDebugOverlays", req.IncludeDebugOverlays },
                    { "autoFrameBounds", req.AutoFrameBounds },
                    { "generatedFiles", new List<object>(exportRes.GeneratedFiles) },
                    { "summary", exportRes.Summary ?? string.Empty }
                }
            };
            output.SetTrackTelemetry(exportRes.TracksMetadata, exportRes.AnomaliesMetadata, lifecyclesMeta);
            return output;
        }

        public static CaptureOutput ExportComparisonVideo(ExportComparisonVideoRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("ExportComparisonVideoRequest cannot be null.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);

            FxVideoExportMode videoMode = ParseVideoExportMode(req.VideoMode);
            float rawFps = req.Fps.HasValue
                ? req.Fps.Value
                : (videoMode == FxVideoExportMode.CleanBeauty ? 60f : 1.0f);
            ValidateFps(rawFps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            FxExportDirectionMode directionMode = ResolveExportDirectionMode(persp, out StagePerspective stagePersp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            float fps = Mathf.Clamp(rawFps, 0.25f, 60f);
            int res = Mathf.Clamp(req.Resolution, 256, 1920) & ~1;

            bool showTarget = IsoStagingRig.ShouldShowTargetForCategory(meta.Category);
            var videoReq = new FxVideoExportRequest {
                View = new FxRigViewSettings {
                    Definition = definition,
                    Scale = 1.0f,
                    Seed = seed,
                    Perspective = stagePersp,
                    DirectionMode = directionMode,
                    CameraDistance = req.Distance,
                    FovOverride = req.FovOverride,
                    FramingMode = req.AutoFrameBounds ? FxCameraFramingMode.AutoFitBounds : FxCameraFramingMode.FixedDistance,
                    Lighting = lighting,
                    ShowFloor = req.ShowStage,
                    ShowCaster = req.ShowStage,
                    ShowTarget = req.ShowStage && showTarget,
                    AutoStageDummiesFromMeta = req.ShowStage,
                    EnableActPlayback = true
                },
                Fps = fps,
                Speeds = req.Speeds,
                Resolution = res,
                VideoMode = videoMode,
                ShowCleanWatermark = req.ShowCleanWatermark,
                IncludeRealtimePass = videoMode == FxVideoExportMode.CleanBeauty || req.IncludeRealtimePass,
                IncludeHalfSpeedDebugPass = videoMode != FxVideoExportMode.CleanBeauty && req.IncludeHalfSpeedDebugPass,
                IncludeDebugBounds = req.IncludeDebugBounds,
                IncludeDebugTrackBoxes = req.IncludeDebugTrackBoxes,
                IncludeDebugOverdraw = req.IncludeDebugOverdraw,
                ShowProgressBar = false,
                OutputPath = req.OutputPath,
                OutputDirectory = req.OutputDirectory
            };

            FxExportResult exportRes = FxEditorExportService.ExportComparisonMp4(videoReq);

            List<object> lifecyclesMeta;
            using (var rig = new IsoStagingRig()) {
                rig.ApplyLightingPreset(lighting);
                rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                lifecyclesMeta = CollectLifecycleJsonForMountedRig(rig, definition, seed, measurePerTrackSaturation: false);
            }

            var speedsOut = new List<object>();
            if (req.Speeds != null) {
                for (int i = 0; i < req.Speeds.Length; i++) {
                    speedsOut.Add(req.Speeds[i]);
                }
            }

            var output = new CaptureOutput {
                Success = exportRes.Success,
                Action = "exportMp4",
                FxId = meta.Id,
                FilePath = exportRes.PrimaryFilePath,
                Width = exportRes.Width > 0 ? exportRes.Width : res,
                Height = exportRes.Height > 0 ? exportRes.Height : res,
                Perspective = persp.ToString(),
                DiagnosticMode = videoMode == FxVideoExportMode.CleanBeauty ? "CleanBeautyMp4" : "ComparisonVideoMp4",
                Lighting = lighting.ToString(),
                Seed = seed,
                Duration = meta.Duration,
                FrameCount = exportRes.FrameCount,
                ExtraMetadata = {
                    { "fps", fps },
                    { "videoMode", videoMode.ToString() },
                    { "speeds", speedsOut },
                    { "generatedFiles", new List<object>(exportRes.GeneratedFiles) },
                    { "autoFrameBounds", req.AutoFrameBounds },
                    { "summary", exportRes.Summary ?? string.Empty }
                }
            };
            output.SetTrackTelemetry(null, null, lifecyclesMeta);
            return output;
        }

        public static CaptureOutput ExportDebugForModel(ExportDebugForModelRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("ExportDebugForModelRequest cannot be null.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            FxExportDirectionMode directionMode = ResolveExportDirectionMode(persp, out StagePerspective stagePersp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            float clampedFps = Mathf.Clamp(req.Fps, 0.1f, 1.0f);
            int tileSize = Mathf.Clamp(req.TileSize > 0 ? req.TileSize : 768, 512, 1024);

            bool showTarget = IsoStagingRig.ShouldShowTargetForCategory(meta.Category);
            FxExportResult exportRes = FxEditorExportService.ExportDebugForModel(new FxDebugModelExportRequest {
                View = new FxRigViewSettings {
                    Definition = definition,
                    Scale = 1.0f,
                    Seed = seed,
                    Perspective = stagePersp,
                    DirectionMode = directionMode,
                    CameraDistance = req.Distance,
                    FovOverride = req.FovOverride,
                    FramingMode = req.AutoFrameBounds ? FxCameraFramingMode.AutoFitBounds : FxCameraFramingMode.FixedDistance,
                    Lighting = lighting,
                    ShowFloor = req.ShowStage,
                    ShowCaster = req.ShowStage,
                    ShowTarget = req.ShowStage && showTarget,
                    AutoStageDummiesFromMeta = req.ShowStage,
                    EnableActPlayback = true
                },
                Fps = clampedFps,
                EnforceLowFps = true,
                TileSize = tileSize,
                MaxTiles = Mathf.Clamp(req.MaxTiles > 0 ? req.MaxTiles : 36, 1, 64),
                Columns = req.Columns,
                PrioritizeHighResSheet = true,
                IncludeDebugOverlays = req.IncludeDebugOverlays,
                IncludeDiagnosticQuad = req.IncludeDiagnosticQuad,
                IncludeTelemetryJson = req.IncludeTelemetryJson,
                IncludeLowFpsVideo = req.IncludeLowFpsVideo,
                Speeds = req.Speeds,
                ShowProgressBar = false,
                OutputDirectory = req.OutputDirectory
            });

            string quadPath = string.Empty;
            string telemetryPath = string.Empty;
            var videoPaths = new List<object>();
            for (int i = 0; i < exportRes.GeneratedFiles.Count; i++) {
                string f = exportRes.GeneratedFiles[i];
                if (f.IndexOf("_debug_diag_quad_", StringComparison.OrdinalIgnoreCase) >= 0) {
                    quadPath = f;
                } else if (f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
                    telemetryPath = f;
                } else if (f.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) {
                    videoPaths.Add(f);
                }
            }

            List<object> lifecyclesMeta;
            using (var rig = new IsoStagingRig()) {
                rig.ApplyLightingPreset(lighting);
                rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                lifecyclesMeta = CollectLifecycleJsonForMountedRig(rig, definition, seed, measurePerTrackSaturation: false);
            }

            PrepareMcpPreviewFromFile(exportRes.PrimaryFilePath, out string previewPath, out string previewMime);
            PrepareMcpPreviewFromFile(quadPath, out string quadPreviewPath, out string quadPreviewMime);

            var output = new CaptureOutput {
                Success = exportRes.Success,
                Action = "exportDebug",
                FxId = meta.Id,
                FilePath = exportRes.PrimaryFilePath,
                McpPreviewPath = previewPath,
                McpPreviewMimeType = previewMime,
                Width = exportRes.Width > 0 ? exportRes.Width : tileSize,
                Height = exportRes.Height > 0 ? exportRes.Height : tileSize,
                Perspective = persp.ToString(),
                DiagnosticMode = "ModelDebugHighResSheet",
                Lighting = lighting.ToString(),
                Seed = seed,
                Duration = meta.Duration,
                FrameCount = exportRes.FrameCount,
                ExtraMetadata = {
                    { "fps", clampedFps },
                    { "tileSize", tileSize },
                    { "prioritizeHighResSheet", true },
                    { "diagnosticQuadPath", quadPath },
                    { "diagnosticQuadPreviewPath", quadPreviewPath },
                    { "diagnosticQuadPreviewMimeType", quadPreviewMime },
                    { "telemetryJsonPath", telemetryPath },
                    { "videoPaths", videoPaths },
                    { "generatedFiles", new List<object>(exportRes.GeneratedFiles) },
                    { "autoFrameBounds", req.AutoFrameBounds },
                    { "summary", exportRes.Summary ?? string.Empty }
                }
            };
            output.SetTrackTelemetry(null, null, lifecyclesMeta);
            return output;
        }

        public static CaptureOutput ExportShowcaseReel(ExportShowcaseReelRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("ExportShowcaseReelRequest cannot be null.");
            }

            ValidateFps(req.Fps);
            StageLightingPreset lighting = ParseLighting(req.Lighting);
            StageAntiAliasingMode aaMode = StageAntiAliasingMode.Msaa4x;
            if (!string.IsNullOrWhiteSpace(req.AntiAliasing) &&
                Enum.TryParse(req.AntiAliasing.Trim(), ignoreCase: true, out StageAntiAliasingMode parsedAa)) {
                aaMode = parsedAa;
            }

            var playlist = new List<IFxDefinition>();
            if (req.FxIds != null && req.FxIds.Length > 0) {
                for (int i = 0; i < req.FxIds.Length; i++) {
                    if (!string.IsNullOrWhiteSpace(req.FxIds[i])) {
                        playlist.Add(ResolveDefinitionOrThrow(req.FxIds[i]));
                    }
                }
            } else {
                List<IFxDefinition> all = FxAuditorRunner.DiscoverAllDefinitions();
                for (int i = 0; i < all.Count; i++) {
                    if (all[i].Meta.BudgetTier == FxBudgetTier.Showcase) {
                        playlist.Add(all[i]);
                    }
                }

                if (playlist.Count == 0) {
                    playlist.AddRange(all);
                }
            }

            if (playlist.Count == 0) {
                throw new FxStudioBuildException("No definitions resolved for ExportShowcaseReel.");
            }

            float fps = Mathf.Clamp(req.Fps, 0.25f, 60f);
            int width = Mathf.Clamp(req.Width, 640, 1920) & ~1;
            int height = Mathf.Clamp(req.Height, 360, 1080) & ~1;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;

            FxExportResult exportRes = FxEditorExportService.ExportShowcaseReelMp4(new FxShowcaseReelExportRequest {
                Playlist = playlist.ToArray(),
                Seed = seed,
                Fps = fps,
                Speeds = req.Speeds,
                Width = width,
                Height = height,
                AspectPreset = FxAspectPreset.Widescreen_16_9,
                Lighting = lighting,
                AntiAliasing = aaMode,
                ShowFloor = req.ShowStage,
                ShowCaster = req.ShowStage,
                ShowTargetAuto = true,
                ShowTargetFallback = req.ShowStage,
                EnableActPlayback = true,
                EnableShowcaseCameraDynamics = req.EnableShowcaseCameraDynamics,
                AutoFrameBounds = req.AutoFrameBounds,
                FovOverride = req.FovOverride,
                TransitionSeconds = req.TransitionSeconds,
                ShowLowerThirdLabel = req.ShowLowerThirdLabel,
                IncludeAudioTrack = req.IncludeAudioTrack,
                ExportAudioCuesJson = true,
                ShowProgressBar = false,
                OutputPath = req.OutputPath,
                OutputDirectory = req.OutputDirectory
            });

            var speedsOut = new List<object>();
            if (req.Speeds != null) {
                for (int i = 0; i < req.Speeds.Length; i++) {
                    speedsOut.Add(req.Speeds[i]);
                }
            }

            var output = new CaptureOutput {
                Success = exportRes.Success,
                Action = "exportShowcaseReel",
                FxId = playlist.Count == 1 ? playlist[0].Meta.Id : $"reel_{playlist.Count}_fx",
                FilePath = exportRes.PrimaryFilePath,
                Width = exportRes.Width > 0 ? exportRes.Width : width,
                Height = exportRes.Height > 0 ? exportRes.Height : height,
                Perspective = StagePerspective.TopDownIso.ToString(),
                DiagnosticMode = "ShowcaseReelMp4",
                Lighting = lighting.ToString(),
                Seed = seed,
                Duration = exportRes.FrameCount / fps,
                FrameCount = exportRes.FrameCount,
                ExtraMetadata = {
                    { "fps", fps },
                    { "speeds", speedsOut },
                    { "playlistCount", playlist.Count },
                    { "autoFrameBounds", req.AutoFrameBounds },
                    { "generatedFiles", new List<object>(exportRes.GeneratedFiles) },
                    { "summary", exportRes.Summary ?? string.Empty }
                }
            };
            return output;
        }

        public static CaptureOutput CaptureTracksIsolated(CaptureTracksIsolatedRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureTracksIsolatedRequest cannot be null.");
            }

            if (req.TimeSeconds.HasValue && (float.IsNaN(req.TimeSeconds.Value) || float.IsInfinity(req.TimeSeconds.Value))) {
                throw new FxStudioBuildException($"CaptureTracksIsolated timeSeconds must be finite, got {req.TimeSeconds.Value}.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            if (persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) {
                throw new FxStudioBuildException(
                    $"CaptureTracksIsolated requires a single camera perspective, not '{persp}'.");
            }

            StagePerspective stagePersp = ToStagePerspective(persp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);

            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int tileSize = Mathf.Clamp(req.TileSize, 192, 1024);
            int maxTiles = Mathf.Clamp(req.MaxTiles, 1, 36);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;

            var tiles = new List<ContactTile>(maxTiles);
            var isolatedTags = new List<object>(maxTiles);
            var decalDiagnostics = new List<object>();
            var telemetryAcc = new TrackTelemetryAccumulator();
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                    PreviewPresentation pres = rig.ActivePresentation;
                    rig.SetStageVisibility(
                        req.ShowStage,
                        req.ShowStage && pres.ShowCaster,
                        req.ShowStage && pres.ShowTarget,
                        req.ShowStage && pres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);

                    float evalTime;
                    if (req.TimeSeconds.HasValue) {
                        evalTime = Mathf.Max(0f, req.TimeSeconds.Value);
                    } else if (req.Frame >= 0) {
                        evalTime = req.Frame / fps;
                    } else if (compiled.Blueprint.ActCues.Count > 0 && compiled.Blueprint.ActCues[0].HitTimestamp > 0f) {
                        evalTime = compiled.Blueprint.ActCues[0].HitTimestamp;
                    } else {
                        evalTime = Mathf.Max(0.05f, meta.Duration) * 0.5f;
                    }

                    int approxFrame = req.Frame >= 0 ? req.Frame : Mathf.RoundToInt(evalTime * fps);
                    var snap = new FxFrameSnapshot();
                    rig.EvaluateAtTime(evalTime, seed, enableActPlayback: true, outSnapshot: snap);
                    rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);

                    List<TrackTelemetryEntry> frameTracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                    telemetryAcc.RecordSample(rig, approxFrame, rig.StageCamera);

                    int visibleCount = 0;
                    for (int i = 0; i < frameTracks.Count; i++) {
                        if (frameTracks[i].IsVisible) {
                            visibleCount++;
                        }
                    }

                    var selectedTracks = new List<TrackTelemetryEntry>(frameTracks.Count);
                    if (req.TrackTags != null && req.TrackTags.Length > 0) {
                        var requestedTagSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < req.TrackTags.Length; i++) {
                            if (!string.IsNullOrWhiteSpace(req.TrackTags[i])) {
                                requestedTagSet.Add(req.TrackTags[i].Trim());
                            }
                        }

                        for (int i = 0; i < frameTracks.Count; i++) {
                            if (!string.IsNullOrEmpty(frameTracks[i].Tag) && requestedTagSet.Contains(frameTracks[i].Tag)) {
                                selectedTracks.Add(frameTracks[i]);
                            }
                        }
                    } else if (req.OnlyVisibleTracks && visibleCount > 0) {
                        for (int i = 0; i < frameTracks.Count; i++) {
                            if (frameTracks[i].IsVisible) {
                                selectedTracks.Add(frameTracks[i]);
                            }
                        }
                    } else {
                        selectedTracks.AddRange(frameTracks);
                    }

                    if (req.IncludeCompositeTile && tiles.Count < maxTiles) {
                        Texture2D compTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                        tiles.Add(new ContactTile {
                            Texture = compTex,
                            Title = "COMPOSITE",
                            Subtitle = string.Format(
                                CultureInfo.InvariantCulture,
                                "t={0:0.000}s | V={1}/{2}",
                                evalTime,
                                visibleCount,
                                frameTracks.Count),
                            HasAccentBorder = true,
                            AccentBorderColor = new Color32(110, 195, 255, 255)
                        });
                    }

                    string ownerTypeName = definition.GetType().Name;
                    for (int i = 0; i < selectedTracks.Count && tiles.Count < maxTiles; i++) {
                        TrackTelemetryEntry entry = selectedTracks[i];
                        if (string.IsNullOrEmpty(entry.Tag)) {
                            continue;
                        }

                        Texture2D isoTex = rig.RenderIsolatedTrackFromCurrentCamera(entry.Tag, tileSize, tileSize, sharedRt);
                        if (isoTex == null) {
                            continue;
                        }

                        isolatedTags.Add(entry.Tag);
                        tiles.Add(new ContactTile {
                            Texture = isoTex,
                            Title = $"{entry.Tag} {entry.Name}",
                            Subtitle = string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} | a={1:0.00}",
                                entry.Kind,
                                entry.EvaluatedAlpha)
                        });

                        if (entry.Tag.StartsWith("D", StringComparison.Ordinal) &&
                            int.TryParse(entry.Tag.Substring(1), out int dOneBased)) {
                            int dIdx = dOneBased - 1;
                            if (dIdx >= 0 && dIdx < compiled.CompiledDecals.Count) {
                                bool isAlphaBlend = ResolveIsAlphaBlendNonPremulDecal(ownerTypeName, compiled.CompiledDecals[dIdx].Spec);
                                DecalSilhouetteMeasurement sil = rig.MeasureIsolatedDecalSilhouette(dIdx, isAlphaBlend, 64);
                                decalDiagnostics.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                                    { "tag", entry.Tag },
                                    { "name", entry.Name ?? string.Empty },
                                    { "silhouetteKind", sil.SilhouetteKind },
                                    { "radialPeakCount", sil.RadialPeakCount },
                                    { "outerRingRatio", sil.OuterRingRatio },
                                    { "angularFillRatio", sil.AngularFillRatio },
                                    { "angularUniformity", sil.AngularUniformity },
                                    { "floorLumaLift", sil.FloorLumaLift },
                                    { "negativeXSeamRatio", sil.NegativeXSeamRatio }
                                });
                            }
                        }
                    }

                    if (tiles.Count == 0) {
                        Texture2D fallbackTex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                        tiles.Add(new ContactTile {
                            Texture = fallbackTex,
                            Title = "COMPOSITE",
                            Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.000}s | 0 isolated tracks", evalTime)
                        });
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    int columns = tiles.Count <= 4 ? tiles.Count : (tiles.Count <= 12 ? 4 : 6);
                    string headerTitle = $"{meta.Id}  ISOLATED TRACKS  t={evalTime:0.000}s ({isolatedTags.Count} tracks)";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Persp={0} | Dist={1:0.0}m{2} | Seed={3} | Light={4}",
                        stagePersp,
                        appliedDist,
                        autoFrame ? " (Auto)" : string.Empty,
                        seed,
                        lighting);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, "tracks_isolated");
                    string previewPath = string.Empty;
                    string previewMime = string.Empty;
                    if (req.AttachInlineImage) {
                        PrepareMcpPreviewImage(stitched, outPath, out previewPath, out previewMime);
                    }

                    telemetryAcc.BuildMetadata(out List<object> tracksMeta, out List<object> anomaliesMeta);
                    List<object> lifecyclesMeta = CollectLifecycleJsonForMountedRig(rig, definition, seed);

                    var output = new CaptureOutput {
                        Success = true,
                        Action = "captureTracksIsolated",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = stagePersp.ToString(),
                        DiagnosticMode = "IsolatedTracks",
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "timeSeconds", evalTime },
                            { "frame", approxFrame },
                            { "fps", fps },
                            { "isolatedTrackTags", isolatedTags },
                            { "tileCount", tiles.Count },
                            { "includeCompositeTile", req.IncludeCompositeTile },
                            { "appliedCameraDistance", appliedDist },
                            { "decalDiagnostics", decalDiagnostics }
                        }
                    };
                    output.SetTrackTelemetry(tracksMeta, anomaliesMeta, lifecyclesMeta);
                    return output;
                } finally {
                    DisposeTileTextures(tiles);
                    if (stitched != null) {
                        UnityEngine.Object.DestroyImmediate(stitched);
                    }

                    if (sharedRt != null) {
                        sharedRt.Release();
                        UnityEngine.Object.DestroyImmediate(sharedRt);
                    }
                }
            }
        }

        private static bool ResolveIsAlphaBlendNonPremulDecal(string ownerTypeName, GroundDecalSpec spec) {
            if (spec == null) {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(spec.CustomShaderName)) {
                string snippetBlend = CustomAssets.FxCustomShaderGenerator.TryResolveSnippetBlendName(ownerTypeName, spec.CustomShaderName);
                if (!string.IsNullOrEmpty(snippetBlend)) {
                    return string.Equals(snippetBlend, "Alpha", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(snippetBlend, "AlphaBlend", StringComparison.OrdinalIgnoreCase);
                }
            }

            if (spec.CustomShaderBlendMode == BlendModeKind.Premultiplied) {
                return false;
            }

            Shaders.CustomShaderRegistry.ResolveBlendModes(spec.CustomShaderBlendMode, out _, out UnityEngine.Rendering.BlendMode dst);
            return dst != UnityEngine.Rendering.BlendMode.One && dst != UnityEngine.Rendering.BlendMode.Zero;
        }

        private static FxExportDirectionMode ResolveExportDirectionMode(
            CapturePerspectiveGroup persp,
            out StagePerspective stagePersp) {
            if (persp == CapturePerspectiveGroup.EWNS) {
                stagePersp = StagePerspective.TopDownIso;
                return FxExportDirectionMode.EWNS;
            }

            if (persp == CapturePerspectiveGroup.Isometric4Corners) {
                stagePersp = StagePerspective.TopDownIso;
                return FxExportDirectionMode.Isometric4Corners;
            }

            stagePersp = ToStagePerspective(persp);
            return FxExportDirectionMode.UseCurrentView;
        }

        private static FxVideoExportMode ParseVideoExportMode(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return FxVideoExportMode.DebugComparison;
            }

            switch (raw.Trim().ToLowerInvariant()) {
                case "debug":
                case "debugcomparison":
                case "comparison":
                    return FxVideoExportMode.DebugComparison;
                case "clean":
                case "cleanbeauty":
                case "beauty":
                    return FxVideoExportMode.CleanBeauty;
                default:
                    throw new FxStudioBuildException(
                        $"Unsupported videoMode '{raw}'. Valid options: DebugComparison, CleanBeauty.");
            }
        }

        private static List<FxAuditIssue> SelectRepresentativeAnomalies(FxAuditReport report, int maxCount) {
            var sorted = new List<FxAuditIssue>(report.Issues);
            sorted.Sort((a, b) => b.Severity.CompareTo(a.Severity));

            var picked = new List<FxAuditIssue>(maxCount);
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < sorted.Count && picked.Count < maxCount; i++) {
                FxAuditIssue issue = sorted[i];
                if (issue.Severity == FxAuditSeverity.Info) {
                    continue;
                }

                string key = $"{issue.Code}:{issue.TrackName}:{Mathf.RoundToInt(issue.Timestamp * 60f)}";
                if (seenKeys.Add(key)) {
                    picked.Add(issue);
                }
            }

            return picked;
        }

        private static float ResolveAnomalyTimestamp(
            FxAuditIssue issue,
            FxAuditReport report,
            FxCompiledInstance compiled,
            float maxTimeline) {
            if (issue.Timestamp >= 0f) {
                return Mathf.Clamp(issue.Timestamp, 0f, maxTimeline);
            }

            if (!string.IsNullOrEmpty(issue.TrackName) && report.TrackLifecycles != null) {
                for (int i = 0; i < report.TrackLifecycles.Count; i++) {
                    FxTrackLifecycleSummary lc = report.TrackLifecycles[i];
                    if (string.Equals(lc.Name, issue.TrackName, StringComparison.Ordinal)) {
                        float mid = (lc.StartTime + lc.EndTime) * 0.5f;
                        return Mathf.Clamp(mid, 0f, maxTimeline);
                    }
                }
            }

            if (compiled.Blueprint.ActCues.Count > 0 && compiled.Blueprint.ActCues[0].HitTimestamp > 0f) {
                return Mathf.Clamp(compiled.Blueprint.ActCues[0].HitTimestamp, 0f, maxTimeline);
            }

            return Mathf.Clamp(compiled.Blueprint.Meta.Duration * 0.35f, 0f, maxTimeline);
        }

        private static TrackTelemetryEntry FindMatchingTrack(
            IReadOnlyList<TrackTelemetryEntry> tracks,
            FxAuditIssue issue) {
            if (tracks == null || tracks.Count == 0) {
                return null;
            }

            if (!string.IsNullOrEmpty(issue.TrackTag)) {
                for (int i = 0; i < tracks.Count; i++) {
                    if (string.Equals(tracks[i].Tag, issue.TrackTag, StringComparison.Ordinal)) {
                        return tracks[i];
                    }
                }
            }

            if (!string.IsNullOrEmpty(issue.TrackName)) {
                for (int i = 0; i < tracks.Count; i++) {
                    if (string.Equals(tracks[i].Name, issue.TrackName, StringComparison.Ordinal)) {
                        return tracks[i];
                    }
                }
            }

            return null;
        }
    }
}
