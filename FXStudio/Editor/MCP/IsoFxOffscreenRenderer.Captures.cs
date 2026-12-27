using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Staging;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public readonly struct ActKeyframe {
        public float TimeSec { get; }
        public string PhaseLabel { get; }
        public bool Highlight { get; }

        public ActKeyframe(float timeSec, string phaseLabel, bool highlight) {
            TimeSec = timeSec;
            PhaseLabel = phaseLabel;
            Highlight = highlight;
        }
    }

    public static partial class IsoFxOffscreenRenderer {
        public static CaptureOutput CaptureAtFrame(CaptureAtFrameRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureAtFrameRequest cannot be null.");
            }

            if (req.Frame < 0) {
                throw new FxStudioBuildException($"CaptureAtFrame frame must be non-negative, got {req.Frame}.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            StageDiagnosticMode diagMode = ParseDiagnosticMode(req.DiagnosticMode);
            StageLightingPreset lighting = ParseLighting(req.Lighting);

            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int frame = req.Frame;
            int res = Mathf.Clamp(req.Resolution, 256, 2048);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            float t = frame / fps;
            FxAuditProfile auditProfile = req.AuditProfile;
            bool anomaliesSuppressed = FxAuditPreferences.AreOptionalAnomaliesSuppressed(auditProfile);

            if ((persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) &&
                diagMode == StageDiagnosticMode.Beauty) {
                return CaptureAll(new CaptureAllRequest {
                    FxId = meta.Id,
                    Perspective = persp.ToString(),
                    Distance = req.Distance,
                    FovOverride = req.FovOverride,
                    AutoFrameBounds = autoFrame,
                    Frames = new[] { frame },
                    Fps = fps,
                    ShowStage = req.ShowStage,
                    Lighting = req.Lighting,
                    Seed = seed,
                    TileSize = Mathf.Clamp(res / 2, 256, 768),
                    AttachInlineImage = req.AttachInlineImage,
                    AuditProfile = auditProfile
                });
            }

            if (persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) {
                throw new FxStudioBuildException(
                    $"DiagnosticMode '{diagMode}' requires a single camera perspective (TopDownIso, Player, SideElevation, OrthoTop, EWNS_East/West/North/South), not '{persp}'.");
            }

            StagePerspective stagePersp = ToStagePerspective(persp);
            Texture2D finalTex = null;
            Texture2D backdropTex = null;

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

                    var snapshot = new FxFrameSnapshot();
                    rig.EvaluateAtTime(t, seed, enableActPlayback: true, outSnapshot: snapshot);
                    rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                    float appliedDist = rig.LastAppliedCameraDistance;

                    List<TrackTelemetryEntry> tracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                    List<TrackAnomalyEntry> anomalies = FxTrackTelemetryCollector.DetectAnomalies(tracks, meta, frame);

                    string topHeader = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} | F{1} ({2:0.00}s/{3:0.00}s) | {4} | {5}",
                        meta.Id,
                        frame,
                        t,
                        meta.Duration,
                        stagePersp,
                        diagMode);

                    var extraMeta = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "frame", frame },
                        { "fps", fps },
                        { "timeSeconds", t },
                        { "aliveParticles", snapshot.AliveParticleCount },
                        { "hasValidBounds", snapshot.HasValidBounds },
                        { "autoFrameBounds", autoFrame },
                        { "appliedCameraDistance", appliedDist }
                    };

                    if (snapshot.HasValidBounds) {
                        extraMeta["boundsMinY"] = snapshot.WorldBounds.min.y;
                        extraMeta["boundsMaxY"] = snapshot.WorldBounds.max.y;
                        extraMeta["boundsSize"] = new List<object> {
                            snapshot.WorldBounds.size.x,
                            snapshot.WorldBounds.size.y,
                            snapshot.WorldBounds.size.z
                        };
                    }

                    if (diagMode == StageDiagnosticMode.OverdrawHeatmap) {
                        rig.SetStageVisibility(
                            req.ShowStage,
                            req.ShowStage && pres.ShowCaster,
                            req.ShowStage && pres.ShowTarget,
                            req.ShowStage && pres.ShowTargetRing);
                        rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                        backdropTex = rig.RenderBeautyFromCurrentCamera(res, res);

                        OverdrawMeasurement od = rig.CaptureOverdrawPixels(
                            res,
                            res,
                            stagePersp,
                            dist,
                            excludeFlatGroundDecalsFromCoverage: false,
                            out Color[] rawPixels,
                            useAutoFrame: autoFrame);

                        FxMetricsBudget budget = FxMetricsBudget.ForTier(meta.BudgetTier);
                        string bottomStats = string.Format(
                            CultureInfo.InvariantCulture,
                            "Peak={0:0.0}x (Budget {1:0.0}x) | Mean={2:0.0}x | Cover={3:0.0}% | Particles={4}",
                            od.PeakLayers,
                            budget.MaxOverdrawLayers,
                            od.MeanActiveLayers,
                            od.ScreenCoverageRatio * 100f,
                            snapshot.AliveParticleCount);

                        finalTex = ContactSheetStitcher.BuildOverdrawHeatmapTexture(
                            backdropTex,
                            rawPixels,
                            res,
                            res,
                            od,
                            budget.MaxOverdrawLayers,
                            topHeader,
                            bottomStats);

                        extraMeta["peakOverdrawLayers"] = od.PeakLayers;
                        extraMeta["meanActiveLayers"] = od.MeanActiveLayers;
                        extraMeta["overdrawCoverageRatio"] = od.ScreenCoverageRatio;
                    } else if (diagMode == StageDiagnosticMode.BoundsWireframe) {
                        finalTex = rig.RenderBeautyFromCurrentCamera(res, res);

                        string boundsText = snapshot.HasValidBounds
                            ? string.Format(
                                CultureInfo.InvariantCulture,
                                "AABB MinY={0:0.00}m MaxY={1:0.00}m Size=({2:0.00},{3:0.00},{4:0.00}) | HintR={5:0.0}m | Alive={6}",
                                snapshot.WorldBounds.min.y,
                                snapshot.WorldBounds.max.y,
                                snapshot.WorldBounds.size.x,
                                snapshot.WorldBounds.size.y,
                                snapshot.WorldBounds.size.z,
                                meta.BoundsHintRadius,
                                snapshot.AliveParticleCount)
                            : string.Format(
                                CultureInfo.InvariantCulture,
                                "No active bounds | HintR={0:0.0}m | Alive={1}",
                                meta.BoundsHintRadius,
                                snapshot.AliveParticleCount);

                        Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                        ContactSheetStitcher.OverlayBoundsWireframe(
                            finalTex,
                            rig.StageCamera,
                            snapshot,
                            meta,
                            topHeader,
                            boundsText,
                            anchorOrigin);
                    } else if (diagMode == StageDiagnosticMode.TrackAttribution) {
                        finalTex = rig.RenderBeautyFromCurrentCamera(res, res);
                        ContactSheetStitcher.OverlayTrackAttribution(finalTex, tracks, topHeader);
                    } else {
                        finalTex = rig.RenderBeautyFromCurrentCamera(res, res);
                        string footer = string.Format(
                            CultureInfo.InvariantCulture,
                            "Seed={0} | Dist={1:0.0}m{2} | Alive={3} | Light={4}",
                            seed,
                            appliedDist,
                            autoFrame ? " (Auto)" : string.Empty,
                            snapshot.AliveParticleCount,
                            lighting);
                        ContactSheetStitcher.AnnotateSingleTile(finalTex, topHeader, footer);
                    }

                    string outPath = SavePngToRenders(finalTex, meta.Id, $"f{frame}_{diagMode}");
                    string previewPath = string.Empty;
                    string previewMime = string.Empty;
                    if (req.AttachInlineImage) {
                        PrepareMcpPreviewImage(finalTex, outPath, out previewPath, out previewMime);
                    }

                    List<object> lifecyclesMeta = CollectLifecycleJsonForMountedRig(
                        rig,
                        definition,
                        seed,
                        auditProfile: auditProfile);

                    var output = new CaptureOutput {
                        Success = true,
                        Action = "captureAtFrame",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = finalTex.width,
                        Height = finalTex.height,
                        Perspective = stagePersp.ToString(),
                        DiagnosticMode = diagMode.ToString(),
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = 1,
                        ExtraMetadata = extraMeta
                    };
                    output.SetTrackTelemetry(
                        FxTrackTelemetryCollector.SerializeTracks(tracks),
                        FxTrackTelemetryCollector.SerializeAnomalies(anomalies),
                        lifecyclesMeta,
                        anomaliesSuppressed: anomaliesSuppressed);
                    return output;
                } finally {
                    if (backdropTex != null) {
                        UnityEngine.Object.DestroyImmediate(backdropTex);
                    }

                    if (finalTex != null) {
                        UnityEngine.Object.DestroyImmediate(finalTex);
                    }
                }
            }
        }

        public static CaptureOutput CaptureTimelineStrip(CaptureTimelineStripRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureTimelineStripRequest cannot be null.");
            }

            if (req.StartFrame < 0) {
                throw new FxStudioBuildException($"CaptureTimelineStrip startFrame must be non-negative, got {req.StartFrame}.");
            }

            if (req.Step <= 0) {
                throw new FxStudioBuildException($"CaptureTimelineStrip step must be positive, got {req.Step}.");
            }

            if (req.EndFrame.HasValue && req.EndFrame.Value <= req.StartFrame) {
                throw new FxStudioBuildException(
                    $"CaptureTimelineStrip endFrame ({req.EndFrame.Value}) must be greater than startFrame ({req.StartFrame}).");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            StagePerspective stagePersp = ToStagePerspective(persp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);

            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int step = req.Step;
            int tileSize = Mathf.Clamp(req.TileSize, 192, 1024);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            FxAuditProfile auditProfile = req.AuditProfile;
            bool anomaliesSuppressed = FxAuditPreferences.AreOptionalAnomaliesSuppressed(auditProfile);

            var tiles = new List<ContactTile>(16);
            var telemetryAcc = new TrackTelemetryAccumulator();
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                    PreviewPresentation stripPres = rig.ActivePresentation;
                    rig.SetStageVisibility(
                        req.ShowStage,
                        req.ShowStage && stripPres.ShowCaster,
                        req.ShowStage && stripPres.ShowTarget,
                        req.ShowStage && stripPres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);

                    float totalDur = Mathf.Max(0.05f, compiled.EffectiveTotalDuration);
                    int baseFrames = Mathf.Max(1, Mathf.CeilToInt(meta.Duration * fps));
                    int totalWithAftermathFrames = Mathf.Max(baseFrames, Mathf.CeilToInt(totalDur * fps));
                    int maxExtendedFrames = Mathf.Max(totalWithAftermathFrames + Mathf.CeilToInt(fps), baseFrames + 1);
                    int startFrame = Mathf.Clamp(req.StartFrame, 0, maxExtendedFrames);
                    int endFrame = req.EndFrame.HasValue
                        ? Mathf.Clamp(req.EndFrame.Value, startFrame + 1, Math.Max(startFrame + 1, maxExtendedFrames))
                        : Mathf.Max(startFrame + 1, totalWithAftermathFrames);

                    int maxTiles = Mathf.Clamp(req.MaxTiles > 0 ? req.MaxTiles : 16, 2, 36);
                    var frames = new List<int>(maxTiles);
                    for (int f = startFrame; f <= endFrame; f += step) {
                        frames.Add(f);
                    }

                    if (frames.Count == 0 || frames[frames.Count - 1] != endFrame) {
                        frames.Add(endFrame);
                    }

                    if (frames.Count > maxTiles) {
                        var sampled = new List<int>(maxTiles);
                        for (int i = 0; i < maxTiles; i++) {
                            int idx = Mathf.RoundToInt((i / (float)(maxTiles - 1)) * (frames.Count - 1));
                            int val = frames[idx];
                            if (sampled.Count == 0 || sampled[sampled.Count - 1] != val) {
                                sampled.Add(val);
                            }
                        }

                        frames = sampled;
                    }

                    float? hitTime = compiled.Blueprint.ActCues.Count > 0
                        ? compiled.Blueprint.ActCues[0].HitTimestamp
                        : (float?)null;
                    int closestHitTile = -1;
                    float bestHitDiff = float.MaxValue;

                    var snap = new FxFrameSnapshot();
                    for (int i = 0; i < frames.Count; i++) {
                        int frame = frames[i];
                        float t = Mathf.Min(totalDur, frame / fps);
                        if (hitTime.HasValue) {
                            float diff = Mathf.Abs(t - hitTime.Value);
                            if (diff < bestHitDiff) {
                                bestHitDiff = diff;
                                closestHitTile = i;
                            }
                        }

                        rig.EvaluateAtTime(t, seed, enableActPlayback: true, outSnapshot: snap);
                        rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                        telemetryAcc.RecordSample(rig, frame, rig.StageCamera);
                        Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);

                        tiles.Add(new ContactTile {
                            Texture = tex,
                            Title = string.Format(CultureInfo.InvariantCulture, "F{0} ({1:0.00}s)", frame, t),
                            Subtitle = $"P={snap.AliveParticleCount}"
                        });
                    }

                    if (closestHitTile >= 0 && closestHitTile < tiles.Count) {
                        ContactTile hitTile = tiles[closestHitTile];
                        hitTile.Title += " [HIT]";
                        hitTile.HasAccentBorder = true;
                        hitTile.AccentBorderColor = new Color32(255, 165, 40, 255);
                        tiles[closestHitTile] = hitTile;
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    int columns = tiles.Count <= 6 ? tiles.Count : (tiles.Count <= 12 ? 4 : 6);
                    string headerTitle = $"{meta.Id}  TIMELINE STRIP  [{stagePersp}]";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Range=F{0}..F{1} (step={2}, {3:0.##}fps) | Dur={4:0.00}s | Dist={5:0.0}m{6} | Seed={7}",
                        startFrame,
                        endFrame,
                        step,
                        fps,
                        meta.Duration,
                        appliedDist,
                        autoFrame ? " (Auto)" : string.Empty,
                        seed);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, "timeline");
                    string previewPath = string.Empty;
                    string previewMime = string.Empty;
                    if (req.AttachInlineImage) {
                        PrepareMcpPreviewImage(stitched, outPath, out previewPath, out previewMime);
                    }

                    telemetryAcc.BuildMetadata(out List<object> tracksMeta, out List<object> anomaliesMeta);
                    List<object> lifecyclesMeta = CollectLifecycleJsonForMountedRig(
                        rig,
                        definition,
                        seed,
                        auditProfile: auditProfile);

                    var output = new CaptureOutput {
                        Success = true,
                        Action = "captureTimelineStrip",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = stagePersp.ToString(),
                        DiagnosticMode = "Beauty",
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "frames", new List<object>(frames.Select(x => (object)x)) },
                            { "fps", fps },
                            { "step", step },
                            { "autoFrameBounds", autoFrame },
                            { "appliedCameraDistance", appliedDist }
                        }
                    };
                    output.SetTrackTelemetry(
                        tracksMeta,
                        anomaliesMeta,
                        lifecyclesMeta,
                        anomaliesSuppressed: anomaliesSuppressed);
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

        public static CaptureOutput CaptureAct(CaptureActRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureActRequest cannot be null.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            ActPreset actPreset = ParseActPreset(req.ActPreset);
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.TopDownIso);
            StagePerspective stagePersp = ToStagePerspective(persp);
            StageLightingPreset lighting = ParseLighting(req.Lighting);

            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int tileSize = Mathf.Clamp(req.TileSize, 256, 768);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            FxAuditProfile auditProfile = req.AuditProfile;
            bool anomaliesSuppressed = FxAuditPreferences.AreOptionalAnomaliesSuppressed(auditProfile);

            var tiles = new List<ContactTile>(8);
            var telemetryAcc = new TrackTelemetryAccumulator();
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);

                    ActCueSpec cue = ResolveActCue(compiled.Blueprint, actPreset, meta);
                    PreviewPresentation actPres = rig.ActivePresentation;
                    bool showTarget = !actPres.ShowTargetRing &&
                                      (actPreset != ActPreset.AuraLoop ||
                                       IsoStagingRig.ShouldShowTargetForDefinition(meta.Category, compiled.Blueprint));
                    rig.SetStageVisibility(
                        req.ShowStage,
                        req.ShowStage,
                        req.ShowStage && showTarget,
                        req.ShowStage && actPres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);

                    List<ActKeyframe> keyframes = BuildActKeyframes(cue, meta);
                    var frameList = new List<object>(keyframes.Count);

                    for (int i = 0; i < keyframes.Count; i++) {
                        ActKeyframe kf = keyframes[i];
                        rig.EvaluateAtTime(kf.TimeSec, seed, enableActPlayback: true, outSnapshot: null, cueOverride: cue);
                        rig.SetCameraPerspective(stagePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);

                        int approxFrame = Mathf.RoundToInt(kf.TimeSec * fps);
                        frameList.Add(approxFrame);
                        telemetryAcc.RecordSample(rig, approxFrame, rig.StageCamera);

                        Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);

                        tiles.Add(new ContactTile {
                            Texture = tex,
                            Title = kf.PhaseLabel,
                            Subtitle = string.Format(
                                CultureInfo.InvariantCulture,
                                "t={0:0.00}s (fx={1:0.00}s){2}",
                                kf.TimeSec,
                                rig.ActRig.EffectiveFxTime,
                                rig.ActRig.IsInHitStop ? " FREEZE" : string.Empty),
                            HasAccentBorder = kf.Highlight,
                            AccentBorderColor = new Color32(255, 110, 65, 255)
                        });
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    string headerTitle = $"{meta.Id}  ACT SEQUENCE: {actPreset}  [{stagePersp}]";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Anchor={0} | Windup={1:0.00}s | Hit={2:0.00}s | HitStop={3:0.00}s | Knock={4:0.0}m",
                        meta.AnchorMode,
                        cue.WindupDuration,
                        cue.HitTimestamp,
                        cue.HitStopDuration,
                        cue.KnockbackDistance);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns: 4, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, $"act_{actPreset}");
                    string previewPath = string.Empty;
                    string previewMime = string.Empty;
                    if (req.AttachInlineImage) {
                        PrepareMcpPreviewImage(stitched, outPath, out previewPath, out previewMime);
                    }

                    telemetryAcc.BuildMetadata(out List<object> tracksMeta, out List<object> anomaliesMeta);
                    List<object> lifecyclesMeta = CollectLifecycleJsonForMountedRig(
                        rig,
                        definition,
                        seed,
                        auditProfile: auditProfile);

                    var output = new CaptureOutput {
                        Success = true,
                        Action = "captureAct",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = stagePersp.ToString(),
                        DiagnosticMode = "Beauty",
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "actPreset", actPreset.ToString() },
                            { "anchorMode", meta.AnchorMode.ToString() },
                            { "frames", frameList },
                            { "hitTimestamp", cue.HitTimestamp },
                            { "hitStopDuration", cue.HitStopDuration },
                            { "autoFrameBounds", autoFrame },
                            { "appliedCameraDistance", appliedDist }
                        }
                    };
                    output.SetTrackTelemetry(
                        tracksMeta,
                        anomaliesMeta,
                        lifecyclesMeta,
                        anomaliesSuppressed: anomaliesSuppressed);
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

        public static List<ActKeyframe> BuildActKeyframes(ActCueSpec cue, FxMeta meta) {
            if (cue == null) {
                throw new FxStudioBuildException("ActCueSpec cannot be null.");
            }

            if (cue.Preset == ActPreset.AuraLoop) {
                float d = Mathf.Max(0.2f, meta.Duration);
                return new List<ActKeyframe>(8) {
                    new ActKeyframe(0.00f * d, "LOOP 0%", false),
                    new ActKeyframe(0.14f * d, "LOOP 14%", false),
                    new ActKeyframe(0.28f * d, "LOOP 28%", false),
                    new ActKeyframe(0.42f * d, "LOOP 42%", false),
                    new ActKeyframe(0.56f * d, "LOOP 56%", true),
                    new ActKeyframe(0.70f * d, "LOOP 70%", false),
                    new ActKeyframe(0.84f * d, "LOOP 84%", false),
                    new ActKeyframe(0.98f * d, "LOOP 98%", false)
                };
            }

            float hit = Mathf.Max(0.02f, cue.HitTimestamp);
            float hitStopDur = Mathf.Max(0f, cue.HitStopDuration);
            float hitStopEnd = hit + hitStopDur;
            float recLen = Mathf.Max(0.12f, cue.RecoveryDuration);
            float maxTimeline = Mathf.Max(Mathf.Max(0.05f, meta.Duration), cue.GetTotalTimelineEndTime());
            hit = Mathf.Clamp(hit, 0.02f, maxTimeline);
            hitStopEnd = Mathf.Clamp(hit + hitStopDur, hit, maxTimeline);

            float knockbackPeak = Mathf.Clamp(hitStopEnd + recLen * 0.35f, hitStopEnd, maxTimeline);
            float recoveryMid = Mathf.Clamp(Mathf.Max(hitStopEnd + recLen * 0.72f, meta.Duration * 0.70f), knockbackPeak, maxTimeline);
            float recoveryEnd = Mathf.Clamp(Mathf.Max(cue.GetTotalTimelineEndTime(), meta.Duration * 0.85f), recoveryMid, maxTimeline);
            float hitStopMid = hitStopDur > 0.005f
                ? Mathf.Clamp(hit + hitStopDur * 0.5f, hit, hitStopEnd)
                : Mathf.Clamp(Mathf.Lerp(hit, knockbackPeak, 0.35f), hit, knockbackPeak);

            List<ActKeyframe> keyframes;
            if (cue.TotalHitCount > 1) {
                keyframes = new List<ActKeyframe>(8);
                int totalHits = cue.TotalHitCount;
                int maxHitTiles = Mathf.Min(totalHits, 5);
                bool includeWindup = totalHits <= 4 && cue.WindupDuration > 0.005f;
                float windupStart = Mathf.Max(0f, hit - cue.WindupDuration);
                keyframes.Add(new ActKeyframe(
                    cue.WindupDuration > 0.005f ? windupStart : 0f,
                    cue.WindupDuration > 0.005f ? "1.START" : "1.READY",
                    false));

                if (includeWindup) {
                    float firstHitT = Mathf.Max(0.02f, cue.GetChronologicalHitEvent(0).Timestamp);
                    float windupT = Mathf.Lerp(windupStart, firstHitT, 0.65f);
                    keyframes.Add(new ActKeyframe(windupT, "2.WINDUP", false));
                }

                float priorHitStop = 0f;
                float lastHitWallEnd = 0f;
                int hitTileStep = Mathf.Max(1, totalHits / maxHitTiles);
                int addedHits = 0;
                for (int h = 0; h < totalHits; h++) {
                    ActHitEventSpec he = cue.GetChronologicalHitEvent(h);
                    float hitWallStart = Mathf.Max(0f, he.Timestamp) + priorHitStop;
                    float hStop = Mathf.Max(0f, he.HitStopDuration);
                    priorHitStop += hStop;
                    lastHitWallEnd = hitWallStart + hStop;

                    bool pick = addedHits < maxHitTiles && (h == 0 || h == totalHits - 1 || (h % hitTileStep) == 0);
                    if (pick) {
                        string label = h == 0
                            ? (cue.Preset == ActPreset.SpinSlash ? "FINISHER!" : "HIT-0!")
                            : $"HIT-{h}";
                        keyframes.Add(new ActKeyframe(hitWallStart, label, true));
                        addedHits++;
                    }
                }

                float tailEnd = Mathf.Clamp(Mathf.Max(lastHitWallEnd + recLen, meta.Duration * 0.90f), lastHitWallEnd, maxTimeline);
                if (keyframes.Count <= 6) {
                    keyframes.Add(new ActKeyframe(Mathf.Lerp(lastHitWallEnd, tailEnd, 0.35f), "RECOVER", false));
                }

                while (keyframes.Count < 7) {
                    keyframes.Add(new ActKeyframe(Mathf.Lerp(lastHitWallEnd, tailEnd, 0.65f), "FOLLOW", false));
                }

                keyframes.Add(new ActKeyframe(tailEnd, "SETTLE", false));
            } else if (cue.Preset == ActPreset.SpinSlash) {
                float windupEnd = Mathf.Clamp(cue.WindupDuration, 0.06f, Mathf.Max(0.06f, hit * 0.45f));
                float spinSpan = Mathf.Max(0.05f, hit - windupEnd);
                float spinIn = windupEnd + spinSpan * 0.33f;
                float spinMid = windupEnd + spinSpan * 0.68f;
                keyframes = new List<ActKeyframe>(8) {
                    new ActKeyframe(Mathf.Max(0.02f, windupEnd * 0.85f), "1.WINDUP", false),
                    new ActKeyframe(spinIn, "2.SPIN-IN", false),
                    new ActKeyframe(spinMid, "3.SPIN-MID", false),
                    new ActKeyframe(hit, "4.FINISHER!", true),
                    new ActKeyframe(hitStopMid, hitStopDur > 0.005f ? "5.HIT-STOP" : "5.PEAK", true),
                    new ActKeyframe(knockbackPeak, "6.KNOCKBACK", false),
                    new ActKeyframe(recoveryMid, "7.RECOVER", false),
                    new ActKeyframe(recoveryEnd, "8.SETTLE", false)
                };
            } else if (cue.WindupDuration <= 0.005f) {
                float approaching = Mathf.Clamp(hit * 0.45f, 0f, hit);
                float preImpact = Mathf.Clamp(hit - 0.01f, approaching, hit);
                keyframes = new List<ActKeyframe>(8) {
                    new ActKeyframe(0f, "1.READY", false),
                    new ActKeyframe(approaching, "2.APPROACHING", false),
                    new ActKeyframe(preImpact, "3.PRE-IMPACT", false),
                    new ActKeyframe(hit, "4.IMPACT!", true),
                    new ActKeyframe(hitStopMid, hitStopDur > 0.005f ? "5.HIT-STOP" : "5.PEAK", true),
                    new ActKeyframe(knockbackPeak, "6.KNOCKBACK", false),
                    new ActKeyframe(recoveryMid, "7.RECOVER", false),
                    new ActKeyframe(recoveryEnd, "8.SETTLE", false)
                };
            } else {
                float windupStart = Mathf.Max(0f, hit - cue.WindupDuration);
                float windupSpan = Mathf.Max(0f, hit - windupStart);
                float windupMid = windupStart + windupSpan * 0.50f;
                float preHit = windupStart + windupSpan * 0.88f;
                keyframes = new List<ActKeyframe>(8) {
                    new ActKeyframe(windupStart, "1.START", false),
                    new ActKeyframe(windupMid, "2.WINDUP", false),
                    new ActKeyframe(preHit, "3.PRE-HIT", false),
                    new ActKeyframe(hit, "4.IMPACT!", true),
                    new ActKeyframe(hitStopMid, hitStopDur > 0.005f ? "5.HIT-STOP" : "5.PEAK", true),
                    new ActKeyframe(knockbackPeak, "6.KNOCKBACK", false),
                    new ActKeyframe(recoveryMid, "7.RECOVER", false),
                    new ActKeyframe(recoveryEnd, "8.SETTLE", false)
                };
            }

            for (int i = 0; i < keyframes.Count; i++) {
                float clamped = Mathf.Clamp(keyframes[i].TimeSec, 0f, maxTimeline);
                if (i > 0 && clamped < keyframes[i - 1].TimeSec) {
                    clamped = keyframes[i - 1].TimeSec;
                }

                keyframes[i] = new ActKeyframe(clamped, keyframes[i].PhaseLabel, keyframes[i].Highlight);
            }

            return keyframes;
        }

        public static CaptureOutput CaptureMilestoneStrip(string fxId, uint seed = 1234u, int tileSize = 320) {
            IFxDefinition definition = ResolveDefinitionOrThrow(fxId);
            FxMeta meta = definition.Meta;
            StageLightingPreset lighting = ParseLighting("Auto");
            int clampedTile = Mathf.Clamp(tileSize, 192, 512);
            uint safeSeed = seed == 0u ? 1234u : seed;

            var tiles = new List<ContactTile>(8);
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, safeSeed, paletteOverride: null, scale: 1f);
                    PreviewPresentation pres = rig.ActivePresentation;
                    rig.SetStageVisibility(true, pres.ShowCaster, pres.ShowTarget, pres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(clampedTile, clampedTile);

                    var snap = new FxFrameSnapshot();
                    if (compiled.Blueprint.ActCues.Count > 0) {
                        ActCueSpec cue = compiled.Blueprint.ActCues[0];
                        List<ActKeyframe> keyframes = BuildActKeyframes(cue, meta);
                        for (int i = 0; i < keyframes.Count; i++) {
                            ActKeyframe kf = keyframes[i];
                            rig.EvaluateAtTime(kf.TimeSec, safeSeed, enableActPlayback: true, outSnapshot: snap, cueOverride: cue);
                            rig.SetCameraPerspective(
                                StagePerspective.TopDownIso,
                                0f,
                                rig.ActRig.CurrentCameraShakeOffset,
                                aspectRatio: 1f,
                                useAutoFrame: true);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(clampedTile, clampedTile, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = kf.PhaseLabel,
                                Subtitle = string.Format(
                                    CultureInfo.InvariantCulture,
                                    "t={0:0.00}s | P={1}",
                                    kf.TimeSec,
                                    snap.AliveParticleCount),
                                HasAccentBorder = kf.Highlight,
                                AccentBorderColor = new Color32(255, 165, 40, 255)
                            });
                        }
                    } else {
                        float[] milestones = { 0.12f, 0.28f, 0.44f, 0.60f, 0.72f, 0.90f };
                        float dur = Mathf.Max(0.05f, compiled.EffectiveDuration);
                        for (int i = 0; i < milestones.Length; i++) {
                            float t = milestones[i] * dur;
                            rig.EvaluateAtTime(t, safeSeed, enableActPlayback: true, outSnapshot: snap);
                            rig.SetCameraPerspective(
                                StagePerspective.TopDownIso,
                                0f,
                                rig.ActRig.CurrentCameraShakeOffset,
                                aspectRatio: 1f,
                                useAutoFrame: true);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(clampedTile, clampedTile, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = string.Format(CultureInfo.InvariantCulture, "{0}%", Mathf.RoundToInt(milestones[i] * 100f)),
                                Subtitle = string.Format(
                                    CultureInfo.InvariantCulture,
                                    "t={0:0.00}s | P={1}",
                                    t,
                                    snap.AliveParticleCount)
                            });
                        }
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    int columns = tiles.Count <= 6 ? 3 : 4;
                    string headerTitle = $"{meta.Id}  MILESTONE STRIP  [{StagePerspective.TopDownIso}]";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Dur={0:0.00}s | Dist={1:0.0}m (Auto) | Light={2} | Seed={3}",
                        meta.Duration,
                        appliedDist,
                        lighting,
                        safeSeed);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, "milestones");
                    PrepareMcpPreviewImage(stitched, outPath, out string previewPath, out string previewMime);

                    return new CaptureOutput {
                        Success = true,
                        Action = "captureMilestoneStrip",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = StagePerspective.TopDownIso.ToString(),
                        DiagnosticMode = "Beauty",
                        Lighting = lighting.ToString(),
                        Seed = safeSeed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "autoFrameBounds", true },
                            { "appliedCameraDistance", appliedDist }
                        }
                    };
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
    }
}
