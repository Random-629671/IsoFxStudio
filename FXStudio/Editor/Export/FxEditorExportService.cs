using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using FxStudio.Editor.Mcp;
using FxStudio.Editor.Staging;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Export {
    public static partial class FxEditorExportService {
        public const string DefaultUnityAssetExportFolder = "Assets/Exports/FxStudio";

        public static string GetDefaultExportsDirectory() {
            string projectRoot = IsoFxOffscreenRenderer.GetProjectRootDirectory();
            string dir = Path.Combine(projectRoot, ".isofx", "exports");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string GetDefinitionExportDirectory(string baseExportsDirectory, string fxId) {
            string root = string.IsNullOrWhiteSpace(baseExportsDirectory)
                ? GetDefaultExportsDirectory()
                : Path.GetFullPath(baseExportsDirectory);
            string dir = Path.Combine(root, SanitizeFileToken(fxId));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string NormalizeAssetRelativeFolder(string folder) {
            string normalized = string.IsNullOrWhiteSpace(folder)
                ? DefaultUnityAssetExportFolder
                : folder.Replace('\\', '/').Trim().TrimEnd('/');

            if (!normalized.StartsWith("Assets/", StringComparison.Ordinal) &&
                !string.Equals(normalized, "Assets", StringComparison.Ordinal)) {
                throw new FxStudioBuildException(
                    $"Unity asset export folder must reside inside 'Assets/', got '{folder}'.");
            }

            return normalized;
        }

        public static void EnsureAssetFolderExists(string assetFolderPath) {
            string normalized = NormalizeAssetRelativeFolder(assetFolderPath);
            if (AssetDatabase.IsValidFolder(normalized)) {
                return;
            }

            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++) {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next)) {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        public static FxExportResult ExportFramePng(FxFrameExportRequest req) {
            if (req == null || req.View == null || req.View.Definition == null) {
                throw new FxStudioBuildException("FxFrameExportRequest requires a valid IFxDefinition.");
            }

            if (float.IsNaN(req.Fps) || float.IsInfinity(req.Fps) || req.Fps <= 0f) {
                throw new FxStudioBuildException($"FxFrameExportRequest Fps must be finite and > 0, got {req.Fps}.");
            }

            IFxDefinition def = req.View.Definition;
            FxMeta meta = def.Meta;
            FxExportResolutionUtility.ResolveDimensions(
                req.Width,
                req.Height,
                req.Resolution,
                req.AspectPreset,
                requireEven: false,
                maxDimension: 2048,
                out int width,
                out int height);

            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            float t = Mathf.Max(0f, req.TimeSeconds);
            uint seed = NormalizeSeed(req.View.Seed);

            bool isMultiDirectionBeauty = req.Mode == FxExportImageMode.Beauty &&
                                          (req.View.DirectionMode == FxExportDirectionMode.Isometric4Corners ||
                                           req.View.DirectionMode == FxExportDirectionMode.EWNS ||
                                           req.View.DirectionMode == FxExportDirectionMode.Turntable360);

            if (isMultiDirectionBeauty) {
                return ExportMultiDirectionFrameSheet(req, width, height, fps, t, seed);
            }

            Texture2D finalTex = null;
            Texture2D backdropTex = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    FxCompiledInstance compiled = MountAndConfigureRig(rig, req.View);
                    var snapshot = new FxFrameSnapshot();
                    rig.EvaluateAtTime(t, seed, req.View.EnableActPlayback, snapshot);
                    float aspect = width / (float)Mathf.Max(1, height);
                    ApplyViewCamera(rig, req.View, aspect);

                    finalTex = RenderFrameByMode(
                        rig,
                        req.View,
                        compiled,
                        snapshot,
                        t,
                        fps,
                        width,
                        height,
                        req.Mode,
                        out backdropTex,
                        req.CleanOutput);

                    string outPath = !string.IsNullOrWhiteSpace(req.OutputPath)
                        ? PrepareOutputFilePath(req.OutputPath)
                        : BuildTimestampedFilePath(
                            GetDefinitionExportDirectory(req.OutputDirectory, meta.Id),
                            $"{SanitizeFileToken(meta.Id)}_frame_{req.Mode}_t{t:0.00}",
                            ".png");

                    File.WriteAllBytes(outPath, finalTex.EncodeToPNG());

                    var result = new FxExportResult {
                        Success = true,
                        PrimaryFilePath = outPath,
                        Width = finalTex.width,
                        Height = finalTex.height,
                        FrameCount = 1,
                        Summary = $"Exported {req.Mode} frame PNG ({finalTex.width}x{finalTex.height}, Dir={ResolveDirectionLabel(req.View)}) -> {outPath}"
                    };
                    result.GeneratedFiles.Add(outPath);
                    return result;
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

        private static FxExportResult ExportMultiDirectionFrameSheet(
            FxFrameExportRequest req,
            int targetWidth,
            int targetHeight,
            float fps,
            float t,
            uint seed) {
            IFxDefinition def = req.View.Definition;
            FxMeta meta = def.Meta;

            int tileW = Mathf.Clamp(targetWidth / 2, 256, 960);
            int tileH = Mathf.Clamp(targetHeight / 2, 256, 540);
            float tileAspect = tileW / (float)Mathf.Max(1, tileH);
            bool useAutoFrame = ShouldUseAutoFrame(req.View);

            var tiles = new List<ContactTile>(6);
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    MountAndConfigureRig(rig, req.View);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileW, tileH);

                    var snapshot = new FxFrameSnapshot();
                    rig.EvaluateAtTime(t, seed, req.View.EnableActPlayback, snapshot);
                    Vector3 shake = req.View.EnableActPlayback && rig.ActRig != null
                        ? rig.ActRig.CurrentCameraShakeOffset
                        : Vector3.zero;
                    int frameIdx = Mathf.RoundToInt(t * fps);

                    int cols;
                    if (req.View.DirectionMode == FxExportDirectionMode.EWNS) {
                        cols = 2;
                        StagePerspective[] dirs = {
                            StagePerspective.EWNS_East,
                            StagePerspective.EWNS_West,
                            StagePerspective.EWNS_North,
                            StagePerspective.EWNS_South
                        };
                        string[] labels = { "EAST (+X)", "WEST (-X)", "NORTH (+Z)", "SOUTH (-Z)" };
                        for (int i = 0; i < dirs.Length; i++) {
                            rig.SetCameraPerspective(dirs[i], req.View.CameraDistance, shake, tileAspect, useAutoFrame, req.View.EnableShowcaseCameraDynamics);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileW, tileH, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = labels[i],
                                Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.00}s (F{1})", t, frameIdx)
                            });
                        }
                    } else if (req.View.DirectionMode == FxExportDirectionMode.Isometric4Corners) {
                        cols = 2;
                        float pitch = req.View.UseCustomOrbit ? req.View.OrbitPitchDegrees : rig.Profile.TopDownIsoPitchDegrees;
                        float[] yaws = { 45f, 135f, 225f, 315f };
                        string[] labels = { "ISO NE (45)", "ISO SE (135)", "ISO SW (225)", "ISO NW (315)" };
                        for (int i = 0; i < yaws.Length; i++) {
                            rig.SetCameraCustomAngles(pitch, yaws[i], req.View.CameraDistance, shake, tileAspect, useAutoFrame, req.View.EnableShowcaseCameraDynamics);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileW, tileH, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = labels[i],
                                Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.00}s (F{1})", t, frameIdx)
                            });
                        }
                    } else {
                        cols = 3;
                        float pitch = req.View.UseCustomOrbit ? req.View.OrbitPitchDegrees : rig.Profile.TopDownIsoPitchDegrees;
                        float baseYaw = req.View.UseCustomOrbit ? req.View.OrbitYawDegrees : rig.Profile.TopDownIsoYawDegrees;
                        const int steps = 6;
                        for (int i = 0; i < steps; i++) {
                            float angleOffset = i * (360f / steps);
                            float yaw = baseYaw + angleOffset;
                            rig.SetCameraCustomAngles(pitch, yaw, req.View.CameraDistance, shake, tileAspect, useAutoFrame, req.View.EnableShowcaseCameraDynamics);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileW, tileH, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = string.Format(CultureInfo.InvariantCulture, "TURN +{0:0}deg", angleOffset),
                                Subtitle = string.Format(CultureInfo.InvariantCulture, "Yaw={0:0} | t={1:0.00}s", Mathf.Repeat(yaw, 360f), t)
                            });
                        }
                    }

                    string headerTitle = $"{meta.Id}  {req.View.DirectionMode}  [t={t:0.00}s]";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Facing={0:0}deg | AA={1} | Frame={2} | Light={3}",
                        req.View.FxFacingYawDegrees,
                        req.View.AntiAliasing,
                        req.View.FramingMode,
                        req.View.Lighting);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, cols, headerTitle, headerSub);
                    string outPath = !string.IsNullOrWhiteSpace(req.OutputPath)
                        ? PrepareOutputFilePath(req.OutputPath)
                        : BuildTimestampedFilePath(
                            GetDefinitionExportDirectory(req.OutputDirectory, meta.Id),
                            $"{SanitizeFileToken(meta.Id)}_{req.View.DirectionMode}_t{t:0.00}",
                            ".png");

                    File.WriteAllBytes(outPath, stitched.EncodeToPNG());
                    var result = new FxExportResult {
                        Success = true,
                        PrimaryFilePath = outPath,
                        Width = stitched.width,
                        Height = stitched.height,
                        FrameCount = tiles.Count,
                        Summary = $"Exported {req.View.DirectionMode} sheet ({tiles.Count} angles, {stitched.width}x{stitched.height}) -> {outPath}"
                    };
                    result.GeneratedFiles.Add(outPath);
                    return result;
                } finally {
                    for (int i = 0; i < tiles.Count; i++) {
                        if (tiles[i].Texture != null) {
                            UnityEngine.Object.DestroyImmediate(tiles[i].Texture);
                        }
                    }

                    tiles.Clear();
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

        public static FxExportResult ExportContactSheetPng(FxContactSheetExportRequest req) {
            if (req == null || req.View == null || req.View.Definition == null) {
                throw new FxStudioBuildException("FxContactSheetExportRequest requires a valid IFxDefinition.");
            }

            if (float.IsNaN(req.Fps) || float.IsInfinity(req.Fps) || req.Fps <= 0f) {
                throw new FxStudioBuildException($"ContactSheet Fps must be finite and > 0, got {req.Fps}.");
            }

            IFxDefinition def = req.View.Definition;
            FxMeta meta = def.Meta;

            int tileW;
            int tileH;
            if (req.TileWidth > 0 && req.TileHeight > 0) {
                tileW = Mathf.Clamp(req.TileWidth, 192, 1024);
                tileH = Mathf.Clamp(req.TileHeight, 192, 1024);
            } else if (req.AspectPreset == FxAspectPreset.Widescreen_16_9) {
                tileW = Mathf.Clamp(req.TileSize > 0 ? Mathf.Max(req.TileSize, 480) : 512, 320, 1024);
                tileH = Mathf.Clamp(Mathf.RoundToInt(tileW * (9f / 16f)), 180, 576);
            } else {
                int s = Mathf.Clamp(req.TileSize > 0 ? req.TileSize : 384, 192, 1024);
                tileW = s;
                tileH = s;
            }

            float tileAspect = tileW / (float)Mathf.Max(1, tileH);
            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int maxTiles = Mathf.Clamp(req.MaxTiles > 0 ? req.MaxTiles : 36, 1, 64);
            uint seed = NormalizeSeed(req.View.Seed);

            bool hasExplicitMilestones = req.NormalizedMilestones != null && req.NormalizedMilestones.Length > 0;
            bool useMilestones = hasExplicitMilestones && !req.SampleByFps;

            var tiles = new List<ContactTile>(maxTiles);
            var telemetryAcc = new TrackTelemetryAccumulator();
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    FxCompiledInstance compiled = MountAndConfigureRig(rig, req.View);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileW, tileH);

                    float totalDuration = ComputeMaxTimelineSeconds(def, compiled, req.View.EnableActPlayback);
                    float? hitTime = compiled.Blueprint.ActCues.Count > 0
                        ? compiled.Blueprint.ActCues[0].HitTimestamp
                        : (float?)null;

                    bool isFourAngleMode = req.View.DirectionMode == FxExportDirectionMode.Isometric4Corners ||
                                           req.View.DirectionMode == FxExportDirectionMode.EWNS;
                    bool useAutoFrame = ShouldUseAutoFrame(req.View);

                    List<float> sampleTimes = BuildContactSheetSampleTimes(
                        totalDuration,
                        fps,
                        useMilestones ? req.NormalizedMilestones : null,
                        isFourAngleMode ? Mathf.Max(1, maxTiles / 4) : maxTiles,
                        out bool wasCapped);

                    if (isFourAngleMode) {
                        for (int sIdx = 0; sIdx < sampleTimes.Count; sIdx++) {
                            float sampleT = sampleTimes[sIdx];
                            int frameIdx = Mathf.RoundToInt(sampleT * fps);
                            var snap = new FxFrameSnapshot();
                            rig.EvaluateAtTime(sampleT, seed, req.View.EnableActPlayback, snap);
                            Vector3 shake = req.View.EnableActPlayback && rig.ActRig != null
                                ? rig.ActRig.CurrentCameraShakeOffset
                                : Vector3.zero;

                            if (req.View.DirectionMode == FxExportDirectionMode.EWNS) {
                                StagePerspective[] dirs = {
                                    StagePerspective.EWNS_East,
                                    StagePerspective.EWNS_West,
                                    StagePerspective.EWNS_North,
                                    StagePerspective.EWNS_South
                                };
                                string[] labels = { "EAST (+X)", "WEST (-X)", "NORTH (+Z)", "SOUTH (-Z)" };
                                for (int i = 0; i < dirs.Length; i++) {
                                    rig.SetCameraPerspective(dirs[i], req.View.CameraDistance, shake, tileAspect, useAutoFrame, req.View.EnableShowcaseCameraDynamics);
                                    if (i == 0) {
                                        telemetryAcc.RecordSample(rig, frameIdx, rig.StageCamera);
                                    }

                                    Texture2D tileTex = rig.RenderBeautyFromCurrentCamera(tileW, tileH, sharedRt);
                                    try {
                                        if (req.IncludeDebugOverlays) {
                                            Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                                            ContactSheetStitcher.OverlayBoundsWireframe(tileTex, rig.StageCamera, snap, meta, null, null, anchorOrigin);
                                        }

                                        tiles.Add(new ContactTile {
                                            Texture = tileTex,
                                            Title = sampleTimes.Count > 1 ? $"{labels[i]} t={sampleT:0.00}s" : labels[i],
                                            Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.00}s (F{1}) | P={2}", sampleT, frameIdx, snap.AliveParticleCount)
                                        });
                                        tileTex = null;
                                    } finally {
                                        if (tileTex != null) {
                                            UnityEngine.Object.DestroyImmediate(tileTex);
                                        }
                                    }
                                }
                            } else {
                                float pitch = req.View.UseCustomOrbit ? req.View.OrbitPitchDegrees : rig.Profile.TopDownIsoPitchDegrees;
                                float[] yaws = { 45f, 135f, 225f, 315f };
                                string[] labels = { "ISO NE (45)", "ISO SE (135)", "ISO SW (225)", "ISO NW (315)" };
                                for (int i = 0; i < yaws.Length; i++) {
                                    rig.SetCameraCustomAngles(pitch, yaws[i], req.View.CameraDistance, shake, tileAspect, useAutoFrame, req.View.EnableShowcaseCameraDynamics);
                                    if (i == 0) {
                                        telemetryAcc.RecordSample(rig, frameIdx, rig.StageCamera);
                                    }

                                    Texture2D tileTex = rig.RenderBeautyFromCurrentCamera(tileW, tileH, sharedRt);
                                    try {
                                        if (req.IncludeDebugOverlays) {
                                            Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                                            ContactSheetStitcher.OverlayBoundsWireframe(tileTex, rig.StageCamera, snap, meta, null, null, anchorOrigin);
                                        }

                                        tiles.Add(new ContactTile {
                                            Texture = tileTex,
                                            Title = sampleTimes.Count > 1 ? $"{labels[i]} t={sampleT:0.00}s" : labels[i],
                                            Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.00}s (F{1}) | P={2}", sampleT, frameIdx, snap.AliveParticleCount)
                                        });
                                        tileTex = null;
                                    } finally {
                                        if (tileTex != null) {
                                            UnityEngine.Object.DestroyImmediate(tileTex);
                                        }
                                    }
                                }
                            }
                        }
                    } else {
                        int closestHitTile = -1;
                        float bestHitDiff = float.MaxValue;
                        var snap = new FxFrameSnapshot();

                        for (int i = 0; i < sampleTimes.Count; i++) {
                            float t = sampleTimes[i];
                            float pct = totalDuration > 1e-4f ? Mathf.Clamp01(t / totalDuration) : 0f;
                            int frameIdx = Mathf.RoundToInt(t * fps);

                            if (hitTime.HasValue) {
                                float diff = Mathf.Abs(t - hitTime.Value);
                                if (diff < bestHitDiff) {
                                    bestHitDiff = diff;
                                    closestHitTile = i;
                                }
                            }

                            rig.EvaluateAtTime(t, seed, req.View.EnableActPlayback, snap);
                            float turnFrac = sampleTimes.Count > 1 ? i / (float)(sampleTimes.Count - 1) : 0f;
                            ApplyViewCamera(rig, req.View, tileAspect, turnFrac);

                            List<TrackTelemetryEntry> tracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                            telemetryAcc.RecordSample(rig, frameIdx, rig.StageCamera);
                            bool hasClip = false;
                            for (int k = 0; k < tracks.Count; k++) {
                                if (tracks[k].IsVisible && tracks[k].IsClippingFloor) {
                                    hasClip = true;
                                    break;
                                }
                            }

                            Texture2D tileTex = rig.RenderBeautyFromCurrentCamera(tileW, tileH, sharedRt);
                            try {
                                if (req.IncludeDebugOverlays) {
                                    Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                                    ContactSheetStitcher.OverlayBoundsWireframe(tileTex, rig.StageCamera, snap, meta, null, null, anchorOrigin);
                                }

                                string yText = snap.HasValidBounds
                                    ? string.Format(CultureInfo.InvariantCulture, "Y=[{0:0.00}..{1:0.00}]", snap.WorldBounds.min.y, snap.WorldBounds.max.y)
                                    : "Y=none";

                                string title = req.View.DirectionMode == FxExportDirectionMode.Turntable360
                                    ? string.Format(CultureInfo.InvariantCulture, "{0:0}% +{1:0}deg (F{2})", pct * 100f, turnFrac * 360f, frameIdx)
                                    : string.Format(CultureInfo.InvariantCulture, "{0:0}%  t={1:0.00}s (F{2})", pct * 100f, t, frameIdx);

                                tiles.Add(new ContactTile {
                                    Texture = tileTex,
                                    Title = title,
                                    Subtitle = $"P={snap.AliveParticleCount} | {yText}{(hasClip ? " [CLIP]" : string.Empty)}",
                                    HasAccentBorder = hasClip,
                                    AccentBorderColor = new Color32(255, 72, 72, 255)
                                });
                                tileTex = null;
                            } finally {
                                if (tileTex != null) {
                                    UnityEngine.Object.DestroyImmediate(tileTex);
                                }
                            }
                        }

                        if (closestHitTile >= 0 && closestHitTile < tiles.Count && !tiles[closestHitTile].HasAccentBorder) {
                            ContactTile hitTile = tiles[closestHitTile];
                            hitTile.Title += " [HIT]";
                            hitTile.HasAccentBorder = true;
                            hitTile.AccentBorderColor = new Color32(255, 165, 40, 255);
                            tiles[closestHitTile] = hitTile;
                        }
                    }

                    int cols = isFourAngleMode
                        ? (tiles.Count <= 4 ? 2 : 4)
                        : (req.Columns > 0 ? Mathf.Clamp(req.Columns, 1, tiles.Count) : ResolveAutoColumns(tiles.Count));
                    string camLabel = ResolveDirectionLabel(req.View);
                    string fpsText = useMilestones ? "Milestones" : string.Format(CultureInfo.InvariantCulture, "{0:0.##}fps{1}", fps, wasCapped ? " (capped)" : string.Empty);
                    string headerTitle = $"{meta.Id}  CONTACT SHEET  [{camLabel} | {fpsText}]";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Dur={0:0.00}s | Tiles={1} ({2}x{3}) | Tier={4} | Facing={5:0}deg | Light={6}",
                        totalDuration,
                        tiles.Count,
                        tileW,
                        tileH,
                        meta.BudgetTier,
                        req.View.FxFacingYawDegrees,
                        req.View.Lighting);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, cols, headerTitle, headerSub);
                    string outPath = !string.IsNullOrWhiteSpace(req.OutputPath)
                        ? PrepareOutputFilePath(req.OutputPath)
                        : BuildTimestampedFilePath(
                            GetDefinitionExportDirectory(req.OutputDirectory, meta.Id),
                            $"{SanitizeFileToken(meta.Id)}_contact_sheet_{FormatFpsToken(fps)}fps",
                            ".png");

                    File.WriteAllBytes(outPath, stitched.EncodeToPNG());
                    telemetryAcc.BuildMetadata(out List<object> tracksMeta, out List<object> anomaliesMeta);

                    var result = new FxExportResult {
                        Success = true,
                        PrimaryFilePath = outPath,
                        Width = stitched.width,
                        Height = stitched.height,
                        FrameCount = tiles.Count,
                        Summary = $"Exported Contact Sheet ({tiles.Count} tiles @ {fpsText}, {stitched.width}x{stitched.height}, {camLabel}) -> {outPath}",
                        TracksMetadata = tracksMeta,
                        AnomaliesMetadata = anomaliesMeta
                    };
                    result.GeneratedFiles.Add(outPath);
                    return result;
                } finally {
                    for (int i = 0; i < tiles.Count; i++) {
                        if (tiles[i].Texture != null) {
                            UnityEngine.Object.DestroyImmediate(tiles[i].Texture);
                        }
                    }

                    tiles.Clear();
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

        public static FxExportResult ExportPngSequence(FxPngSequenceExportRequest req) {
            if (req == null || req.View == null || req.View.Definition == null) {
                throw new FxStudioBuildException("FxPngSequenceExportRequest requires a valid IFxDefinition.");
            }

            if (float.IsNaN(req.Fps) || float.IsInfinity(req.Fps) || req.Fps <= 0f) {
                throw new FxStudioBuildException($"FxPngSequenceExportRequest Fps must be finite and > 0, got {req.Fps}.");
            }

            IFxDefinition def = req.View.Definition;
            FxMeta meta = def.Meta;
            float fps = Mathf.Clamp(req.Fps, 0.05f, 60f);
            FxExportResolutionUtility.ResolveDimensions(
                req.Width,
                req.Height,
                req.Resolution,
                req.AspectPreset,
                requireEven: false,
                maxDimension: 2048,
                out int width,
                out int height);

            float aspect = width / (float)Mathf.Max(1, height);
            uint seed = NormalizeSeed(req.View.Seed);

            string rootDir = GetDefinitionExportDirectory(req.OutputDirectory, meta.Id);
            string seqTag = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string seqDir = Path.Combine(rootDir, $"{SanitizeFileToken(meta.Id)}_seq_{width}x{height}_{FormatFpsToken(fps)}fps_{req.Mode}_{seqTag}");
            Directory.CreateDirectory(seqDir);

            var result = new FxExportResult();
            using (var rig = new IsoStagingRig()) {
                try {
                    FxCompiledInstance compiled = MountAndConfigureRig(rig, req.View);
                    float totalDuration = ComputeMaxTimelineSeconds(def, compiled, req.View.EnableActPlayback);
                    int totalFrames = Mathf.Max(1, Mathf.CeilToInt(totalDuration * fps));
                    var snapshot = new FxFrameSnapshot();

                    for (int f = 0; f < totalFrames; f++) {
                        float t = Mathf.Min(totalDuration, f / fps);
                        float turnFrac = totalFrames > 1 ? f / (float)(totalFrames - 1) : 0f;
                        if (EditorUtility.DisplayCancelableProgressBar(
                                "FxStudio Export PNG Sequence",
                                $"Rendering {meta.Id} frame {f + 1}/{totalFrames} ({width}x{height} @ {fps:0.##} fps)...",
                                (f + 1) / (float)totalFrames)) {
                            result.Success = false;
                            result.Cancelled = true;
                            result.Summary = $"PNG sequence export cancelled at frame {f + 1}/{totalFrames}.";
                            return result;
                        }

                        rig.EvaluateAtTime(t, seed, req.View.EnableActPlayback, snapshot);
                        ApplyViewCamera(rig, req.View, aspect, turnFrac);

                        Texture2D frameTex = null;
                        Texture2D backdropTex = null;
                        try {
                            frameTex = RenderFrameByMode(
                                rig,
                                req.View,
                                compiled,
                                snapshot,
                                t,
                                fps,
                                width,
                                height,
                                req.Mode,
                                out backdropTex,
                                req.CleanOutput);
                            string framePath = Path.Combine(seqDir, $"{SanitizeFileToken(meta.Id)}_{f:D04}.png");
                            File.WriteAllBytes(framePath, frameTex.EncodeToPNG());
                            result.GeneratedFiles.Add(framePath);
                        } finally {
                            if (backdropTex != null) {
                                UnityEngine.Object.DestroyImmediate(backdropTex);
                            }

                            if (frameTex != null) {
                                UnityEngine.Object.DestroyImmediate(frameTex);
                            }
                        }
                    }

                    result.Success = true;
                    result.PrimaryFilePath = seqDir;
                    result.Width = width;
                    result.Height = height;
                    result.FrameCount = totalFrames;
                    result.Summary = $"Exported {totalFrames} PNG frames ({width}x{height}, {fps:0.##}fps, {req.Mode}) -> {seqDir}";
                    return result;
                } finally {
                    EditorUtility.ClearProgressBar();
                }
            }
        }

        public static FxExportResult BakePrefabWithThumbnail(
            IFxDefinition definition,
            FxBakeOptions bakeOptions,
            string thumbnailOutputDirectory = null,
            StagePerspective perspective = StagePerspective.TopDownIso,
            float distance = 8.0f,
            StageLightingPreset lighting = StageLightingPreset.NeutralStudio,
            int thumbnailSize = 512) {
            if (definition == null) {
                throw new FxStudioBuildException("Cannot bake a null IFxDefinition.");
            }

            FxBakeOptions opts = bakeOptions ?? new FxBakeOptions();
            FxBakeResult bakeRes = IsoFxPrefabBaker.BakeDefinition(definition, opts);

            FxMeta meta = definition.Meta;
            float peakTime = ResolveRepresentativeThumbnailTime(definition, opts.Seed, opts.PaletteOverride, opts.Scale);
            string thumbDir = string.IsNullOrWhiteSpace(thumbnailOutputDirectory)
                ? GetDefinitionExportDirectory(null, meta.Id)
                : Path.GetFullPath(thumbnailOutputDirectory);
            Directory.CreateDirectory(thumbDir);

            string thumbPath = Path.Combine(
                thumbDir,
                $"{SanitizeFileToken(meta.Id)}_prefab_thumb_{DateTime.UtcNow:yyyyMMdd_HHmmss}.png");

            FxExportResult thumbRes = ExportFramePng(new FxFrameExportRequest {
                View = new FxRigViewSettings {
                    Definition = definition,
                    Scale = opts.Scale,
                    Seed = opts.Seed,
                    Perspective = perspective,
                    CameraDistance = distance,
                    FramingMode = FxCameraFramingMode.AutoFitBounds,
                    AntiAliasing = StageAntiAliasingMode.Msaa4x,
                    Lighting = lighting,
                    ShowFloor = true,
                    ShowCaster = true,
                    ShowTarget = IsoStagingRig.ShouldShowTargetForCategory(meta.Category),
                    AutoStageDummiesFromMeta = true,
                    EnableActPlayback = true
                },
                TimeSeconds = peakTime,
                Fps = 60f,
                Resolution = Mathf.Clamp(thumbnailSize, 256, 1024),
                Mode = FxExportImageMode.Beauty,
                CleanOutput = true,
                OutputPath = thumbPath
            });

            var combined = new FxExportResult {
                Success = true,
                PrimaryFilePath = bakeRes.PrefabAssetPath,
                Width = thumbRes.Width,
                Height = thumbRes.Height,
                FrameCount = 1,
                Summary = $"Baked '{bakeRes.FxId}' -> {bakeRes.PrefabAssetPath} | Thumbnail -> {thumbRes.PrimaryFilePath}"
            };
            combined.GeneratedFiles.Add(bakeRes.PrefabAssetPath);
            combined.GeneratedFiles.Add(thumbRes.PrimaryFilePath);
            return combined;
        }

        internal static List<float> BuildContactSheetSampleTimes(
            float totalDuration,
            float fps,
            float[] milestones,
            int maxTiles,
            out bool wasCapped) {
            wasCapped = false;
            float dur = Mathf.Max(0.05f, totalDuration);

            if (milestones != null && milestones.Length > 0) {
                var list = new List<float>(milestones.Length);
                for (int i = 0; i < milestones.Length && i < maxTiles; i++) {
                    list.Add(Mathf.Clamp01(milestones[i]) * dur);
                }

                return list;
            }

            float stepSec = 1f / Mathf.Max(0.05f, fps);
            int expectedCount = Mathf.Max(1, Mathf.FloorToInt(dur / stepSec + 1e-4f)) + 1;
            var times = new List<float>(Mathf.Min(expectedCount, maxTiles));

            if (expectedCount <= maxTiles) {
                for (int k = 0; ; k++) {
                    float t = k * stepSec;
                    if (t >= dur - 1e-4f) {
                        break;
                    }

                    times.Add(t);
                }

                if (times.Count == 0 || (dur - times[times.Count - 1]) > 1e-3f) {
                    times.Add(dur);
                }
            } else {
                wasCapped = true;
                int count = Mathf.Max(2, maxTiles);
                for (int i = 0; i < count; i++) {
                    times.Add((i / (float)(count - 1)) * dur);
                }
            }

            if (times.Count == 0) {
                times.Add(0f);
            }

            return times;
        }

        internal static int ResolveAutoColumns(int tileCount) {
            if (tileCount <= 3) return Mathf.Max(1, tileCount);
            if (tileCount == 4) return 2;
            if (tileCount <= 6) return 3;
            if (tileCount <= 12) return 4;
            if (tileCount <= 20) return 5;
            return 6;
        }

        internal static string FormatFpsToken(float fps) {
            return fps.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '_');
        }

        internal static FxCompiledInstance MountAndConfigureRig(IsoStagingRig rig, FxRigViewSettings view) {
            uint seed = NormalizeSeed(view.Seed);
            float scale = Mathf.Clamp(view.Scale, 0.1f, 5.0f);
            rig.SetCameraFovOverride(view.FovOverride);
            rig.SetAntiAliasingMode(view.AntiAliasing);
            rig.SetDummyDistance(view.DummyDistanceOverride);
            rig.SetFxFacingYaw(view.FxFacingYawDegrees);
            rig.EnableShowcaseCameraDynamics = view.EnableShowcaseCameraDynamics;
            rig.ApplyLightingPreset(view.Lighting);
            FxCompiledInstance compiled = rig.MountDefinition(view.Definition, seed, null, scale);
            bool showCaster = view.AutoStageDummiesFromMeta
                ? (view.ShowFloor && rig.ActivePresentation.ShowCaster)
                : view.ShowCaster;
            bool showTarget = view.AutoStageDummiesFromMeta
                ? (view.ShowFloor && rig.ActivePresentation.ShowTarget)
                : view.ShowTarget;
            bool showTargetRing = view.AutoStageDummiesFromMeta
                ? (view.ShowFloor && rig.ActivePresentation.ShowTargetRing)
                : view.ShowTargetRing;
            rig.SetStageVisibility(view.ShowFloor, showCaster, showTarget, showTargetRing);
            ApplyMutedTracks(compiled, view.MutedTrackKeys);
            return compiled;
        }

        internal static bool ShouldUseAutoFrame(FxRigViewSettings view) {
            return view != null && (view.FramingMode == FxCameraFramingMode.AutoFitBounds || view.CameraDistance <= 0f);
        }

        internal static void ApplyViewCamera(IsoStagingRig rig, FxRigViewSettings view) {
            ApplyViewCamera(rig, view, aspectRatio: 1f, turntableProgress01: 0f);
        }

        internal static void ApplyViewCamera(
            IsoStagingRig rig,
            FxRigViewSettings view,
            float aspectRatio,
            float turntableProgress01 = 0f) {
            bool useAutoFrame = ShouldUseAutoFrame(view);
            Vector3 shake = view.EnableActPlayback && rig.ActRig != null
                ? rig.ActRig.CurrentCameraShakeOffset
                : Vector3.zero;

            switch (view.DirectionMode) {
                case FxExportDirectionMode.TopDownIso:
                    rig.SetCameraPerspective(StagePerspective.TopDownIso, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
                    break;
                case FxExportDirectionMode.CustomOrbit:
                    rig.SetCameraCustomAngles(view.OrbitPitchDegrees, view.OrbitYawDegrees, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
                    break;
                case FxExportDirectionMode.Turntable360: {
                    float pitch = view.UseCustomOrbit ? view.OrbitPitchDegrees : rig.Profile.TopDownIsoPitchDegrees;
                    float baseYaw = view.UseCustomOrbit ? view.OrbitYawDegrees : rig.Profile.TopDownIsoYawDegrees;
                    float yaw = baseYaw + turntableProgress01 * 360f;
                    rig.SetCameraCustomAngles(pitch, yaw, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
                    break;
                }
                case FxExportDirectionMode.UseCurrentView:
                default:
                    if (view.UseCustomOrbit) {
                        rig.SetCameraCustomAngles(view.OrbitPitchDegrees, view.OrbitYawDegrees, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
                    } else {
                        rig.SetCameraPerspective(view.Perspective, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
                    }

                    break;
            }
        }

        internal static string ResolveDirectionLabel(FxRigViewSettings view) {
            if (view == null) {
                return "TopDownIso";
            }

            switch (view.DirectionMode) {
                case FxExportDirectionMode.TopDownIso:
                    return "TopDownIso";
                case FxExportDirectionMode.Isometric4Corners:
                    return "Iso4Corners";
                case FxExportDirectionMode.EWNS:
                    return "EWNS";
                case FxExportDirectionMode.Turntable360:
                    return "Turntable360";
                case FxExportDirectionMode.CustomOrbit:
                    return string.Format(CultureInfo.InvariantCulture, "Orbit({0:0},{1:0})", view.OrbitPitchDegrees, view.OrbitYawDegrees);
                case FxExportDirectionMode.UseCurrentView:
                default:
                    return view.UseCustomOrbit
                        ? string.Format(CultureInfo.InvariantCulture, "Orbit({0:0},{1:0})", view.OrbitPitchDegrees, view.OrbitYawDegrees)
                        : view.Perspective.ToString();
            }
        }

        internal static float ComputeMaxTimelineSeconds(
            IFxDefinition def,
            FxCompiledInstance compiled,
            bool enableActPlayback) {
            float dur = Mathf.Max(0.05f, def.Meta.Duration);
            if (compiled != null) {
                dur = Mathf.Max(dur, compiled.EffectiveTotalDuration);
            }

            if (!enableActPlayback || def.Meta.IsLooping || compiled == null) {
                return dur;
            }

            var cues = compiled.Blueprint.ActCues;
            if (cues.Count == 0) {
                return dur;
            }

            for (int i = 0; i < cues.Count; i++) {
                ActCueSpec cue = cues[i];
                if (cue == null) {
                    continue;
                }

                float actEnd = cue.GetTotalTimelineEndTime();
                if (actEnd > dur) {
                    dur = actEnd;
                }
            }

            return dur;
        }

        internal static void ApplyMutedTracks(FxCompiledInstance inst, IReadOnlyCollection<string> mutedTrackKeys) {
            if (inst == null || inst.IsDisposed) {
                return;
            }

            HashSet<string> mutedSet = null;
            if (mutedTrackKeys != null && mutedTrackKeys.Count > 0) {
                mutedSet = mutedTrackKeys as HashSet<string>
                    ?? new HashSet<string>(mutedTrackKeys, StringComparer.Ordinal);
            }

            for (int i = 0; i < inst.CompiledDecals.Count; i++) {
                inst.CompiledDecals[i].IsMuted = mutedSet != null && mutedSet.Contains($"Decal:{i}:{inst.CompiledDecals[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledEmitters.Count; i++) {
                inst.CompiledEmitters[i].IsMuted = mutedSet != null && mutedSet.Contains($"Emitter:{i}:{inst.CompiledEmitters[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledSlashes.Count; i++) {
                inst.CompiledSlashes[i].IsMuted = mutedSet != null && mutedSet.Contains($"Slash:{i}:{inst.CompiledSlashes[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledTrails.Count; i++) {
                inst.CompiledTrails[i].IsMuted = mutedSet != null && mutedSet.Contains($"Trail:{i}:{inst.CompiledTrails[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledRibbonTrails.Count; i++) {
                inst.CompiledRibbonTrails[i].IsMuted = mutedSet != null && mutedSet.Contains($"Ribbon:{i}:{inst.CompiledRibbonTrails[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledBeams.Count; i++) {
                inst.CompiledBeams[i].IsMuted = mutedSet != null && mutedSet.Contains($"Beam:{i}:{inst.CompiledBeams[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledMeshes3D.Count; i++) {
                inst.CompiledMeshes3D[i].IsMuted = mutedSet != null && mutedSet.Contains($"Mesh3D:{i}:{inst.CompiledMeshes3D[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledMeshArrays.Count; i++) {
                inst.CompiledMeshArrays[i].IsMuted = mutedSet != null && mutedSet.Contains($"MeshArray:{i}:{inst.CompiledMeshArrays[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledShields.Count; i++) {
                inst.CompiledShields[i].IsMuted = mutedSet != null && mutedSet.Contains($"Shield:{i}:{inst.CompiledShields[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledBoundMeshShells.Count; i++) {
                inst.CompiledBoundMeshShells[i].IsMuted = mutedSet != null && mutedSet.Contains($"BoundMesh:{i}:{inst.CompiledBoundMeshShells[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledGpuFields.Count; i++) {
                inst.CompiledGpuFields[i].IsMuted = mutedSet != null && mutedSet.Contains($"GpuField:{i}:{inst.CompiledGpuFields[i].Spec.Name}");
            }

            for (int i = 0; i < inst.CompiledOuterShells.Count; i++) {
                inst.CompiledOuterShells[i].IsMuted = mutedSet != null && mutedSet.Contains($"OuterShell:{i}:{inst.CompiledOuterShells[i].Name}");
            }

            for (int i = 0; i < inst.CompiledLights.Count; i++) {
                inst.CompiledLights[i].IsMuted = mutedSet != null && mutedSet.Contains($"Light:{i}:{inst.CompiledLights[i].Spec.Name}");
            }
        }

        internal static Texture2D RenderFrameByMode(
            IsoStagingRig rig,
            FxRigViewSettings view,
            FxCompiledInstance compiled,
            FxFrameSnapshot snapshot,
            float timeSeconds,
            float fps,
            int resolution,
            FxExportImageMode mode,
            out Texture2D backdropTex) {
            return RenderFrameByMode(
                rig,
                view,
                compiled,
                snapshot,
                timeSeconds,
                fps,
                resolution,
                resolution,
                mode,
                out backdropTex,
                cleanOutput: false);
        }

        internal static Texture2D RenderFrameByMode(
            IsoStagingRig rig,
            FxRigViewSettings view,
            FxCompiledInstance compiled,
            FxFrameSnapshot snapshot,
            float timeSeconds,
            float fps,
            int width,
            int height,
            FxExportImageMode mode,
            out Texture2D backdropTex,
            bool cleanOutput = false) {
            backdropTex = null;
            FxMeta meta = view.Definition.Meta;
            int frameIdx = Mathf.RoundToInt(timeSeconds * fps);
            string camLabel = ResolveDirectionLabel(view);

            string topHeader = string.Format(
                CultureInfo.InvariantCulture,
                "{0} | t={1:0.00}s (F{2}) | {3} | {4}",
                meta.Id,
                timeSeconds,
                frameIdx,
                camLabel,
                mode);

            if (mode == FxExportImageMode.OverdrawHeatmap) {
                OverdrawMeasurement od = rig.CaptureOverdrawPixelsFromCurrentCamera(
                    width,
                    height,
                    excludeFlatGroundDecalsFromCoverage: false,
                    out Color[] rawPixels);

                backdropTex = rig.RenderBeautyFromCurrentCamera(width, height);

                FxMetricsBudget budget = FxMetricsBudget.ForTier(meta.BudgetTier);
                string bottomStats = string.Format(
                    CultureInfo.InvariantCulture,
                    "Peak={0:0.0}x (Budget {1:0.0}x) | Mean={2:0.0}x | Cover={3:0.0}% | Particles={4}",
                    od.PeakLayers,
                    budget.MaxOverdrawLayers,
                    od.MeanActiveLayers,
                    od.ScreenCoverageRatio * 100f,
                    snapshot.AliveParticleCount);

                return ContactSheetStitcher.BuildOverdrawHeatmapTexture(
                    backdropTex,
                    rawPixels,
                    width,
                    height,
                    od,
                    budget.MaxOverdrawLayers,
                    topHeader,
                    bottomStats);
            }

            Texture2D tex = rig.RenderBeautyFromCurrentCamera(width, height);
            try {
                if (mode == FxExportImageMode.BoundsWireframe) {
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
                        tex,
                        rig.StageCamera,
                        snapshot,
                        meta,
                        topHeader,
                        boundsText,
                        anchorOrigin);
                } else if (mode == FxExportImageMode.TrackAttribution) {
                    List<TrackTelemetryEntry> tracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                    ContactSheetStitcher.OverlayTrackAttribution(tex, tracks, topHeader);
                } else if (!cleanOutput) {
                    string footer = string.Format(
                        CultureInfo.InvariantCulture,
                        "Seed={0} | Dist={1:0.0}m | Facing={2:0}deg | Alive={3} | Light={4}",
                        NormalizeSeed(view.Seed),
                        rig.LastAppliedCameraDistance,
                        view.FxFacingYawDegrees,
                        snapshot.AliveParticleCount,
                        view.Lighting);
                    ContactSheetStitcher.AnnotateSingleTile(tex, topHeader, footer);
                }

                Texture2D result = tex;
                tex = null;
                return result;
            } finally {
                if (tex != null) {
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }
        }

        private static float ResolveRepresentativeThumbnailTime(
            IFxDefinition definition,
            uint seed,
            FxPalette? paletteOverride,
            float scale) {
            var context = new FxContext(NormalizeSeed(seed), paletteOverride ?? definition.DefaultPalette, scale, isPreview: true);
            FxBlueprint bp = FxBlueprintCompiler.BuildBlueprint(definition, context);
            if (bp.ActCues.Count > 0 && bp.ActCues[0].HitTimestamp > 0.01f) {
                return bp.ActCues[0].HitTimestamp;
            }

            return Mathf.Max(0.05f, definition.Meta.Duration * 0.35f);
        }

        internal static uint NormalizeSeed(uint seed) {
            return seed == 0u ? 1234u : seed;
        }

        internal static string BuildTimestampedFilePath(string directory, string baseName, string extension) {
            Directory.CreateDirectory(directory);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string candidate = Path.Combine(directory, $"{baseName}_{stamp}{extension}");
            if (!File.Exists(candidate)) {
                return candidate;
            }

            for (int suffix = 1; suffix < 1000; suffix++) {
                string indexed = Path.Combine(directory, $"{baseName}_{stamp}_{suffix}{extension}");
                if (!File.Exists(indexed)) {
                    return indexed;
                }
            }

            return Path.Combine(directory, $"{baseName}_{stamp}_{Guid.NewGuid():N}{extension}");
        }

        internal static string PrepareOutputFilePath(string fullPath) {
            string resolved = Path.GetFullPath(fullPath);
            string dir = Path.GetDirectoryName(resolved);
            if (!string.IsNullOrEmpty(dir)) {
                Directory.CreateDirectory(dir);
            }

            return resolved;
        }

        internal static string SanitizeFileToken(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return "fx";
            }

            char[] chars = raw.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++) {
                char c = chars[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) {
                    chars[i] = '_';
                }
            }

            return new string(chars);
        }
    }
}
