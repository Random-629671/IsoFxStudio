using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Mcp;
using FxStudio.Editor.Staging;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace FxStudio.Editor.Export {
    public static partial class FxEditorExportService {
        private static readonly Color32 VideoHudBgColor = new Color32(10, 12, 18, 214);
        private static readonly Color32 VideoCleanWatermarkBgColor = new Color32(10, 12, 18, 150);
        private static readonly Color32 VideoHudHeaderBgColor = new Color32(14, 18, 26, 232);
        private static readonly Color32 VideoHudBorderColor = new Color32(62, 78, 102, 255);
        private static readonly Color32 VideoTextPrimaryColor = new Color32(238, 242, 248, 255);
        private static readonly Color32 VideoTextMutedColor = new Color32(166, 186, 214, 255);
        private static readonly Color32 VideoRealtimeBadgeColor = new Color32(85, 225, 255, 255);
        private static readonly Color32 VideoSlowMoBadgeColor = new Color32(255, 200, 70, 255);
        private static readonly Color32 VideoAlertColor = new Color32(255, 82, 74, 255);
        private static readonly Color32 VideoOkColor = new Color32(105, 238, 155, 255);
        private static readonly Color32 VideoHitStopColor = new Color32(255, 132, 54, 255);

        private static readonly Color32[] VideoTrackColors = {
            new Color32(60, 225, 255, 255),
            new Color32(255, 195, 50, 255),
            new Color32(255, 95, 215, 255),
            new Color32(105, 245, 105, 255),
            new Color32(255, 130, 50, 255),
            new Color32(165, 135, 255, 255),
            new Color32(250, 245, 90, 255),
            new Color32(75, 245, 195, 255)
        };

        private readonly struct VideoAngleSegment {
            public string Label { get; }
            public bool UseCustomAngles { get; }
            public StagePerspective Perspective { get; }
            public float PitchDegrees { get; }
            public float YawDegrees { get; }
            public bool IsTurntable { get; }
            public float TurntableRevolutions { get; }

            public VideoAngleSegment(
                string label,
                bool useCustomAngles,
                StagePerspective perspective,
                float pitchDegrees,
                float yawDegrees,
                bool isTurntable = false,
                float turntableRevolutions = 1f) {
                Label = label;
                UseCustomAngles = useCustomAngles;
                Perspective = perspective;
                PitchDegrees = pitchDegrees;
                YawDegrees = yawDegrees;
                IsTurntable = isTurntable;
                TurntableRevolutions = turntableRevolutions;
            }
        }

        public static FxExportResult ExportCleanBeautyMp4(FxVideoExportRequest req) {
            if (req == null || req.View == null || req.View.Definition == null) {
                throw new FxStudioBuildException("FxVideoExportRequest requires a valid IFxDefinition.");
            }

            req.VideoMode = FxVideoExportMode.CleanBeauty;
            req.IncludeRealtimePass = true;
            req.IncludeHalfSpeedDebugPass = false;
            return ExportComparisonMp4(req);
        }

        public static FxExportResult ExportComparisonMp4(FxVideoExportRequest req) {
            if (req == null || req.View == null || req.View.Definition == null) {
                throw new FxStudioBuildException("FxVideoExportRequest requires a valid IFxDefinition.");
            }

            if (float.IsNaN(req.Fps) || float.IsInfinity(req.Fps) || req.Fps <= 0f) {
                throw new FxStudioBuildException($"FxVideoExportRequest Fps must be finite and > 0, got {req.Fps}.");
            }

            if (req.Speeds != null && req.Speeds.Length > 0) {
                ValidateVideoSpeedArray(req.Speeds);
                return ExportVideoAcrossSpeeds(req);
            }

            return ExportSingleComparisonMp4(req, explicitSpeed: null, speedOutputPathOverride: req.OutputPath);
        }

        private static void ValidateVideoSpeedArray(float[] speeds) {
            for (int i = 0; i < speeds.Length; i++) {
                float s = speeds[i];
                if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0f) {
                    throw new FxStudioBuildException(
                        $"Video export speed at index {i} must be finite and > 0, got {s}.");
                }
            }
        }

        private static FxExportResult ExportVideoAcrossSpeeds(FxVideoExportRequest req) {
            float[] speeds = req.Speeds;
            var combined = new FxExportResult { Success = true };
            var speedTokens = new List<string>(speeds.Length);

            for (int i = 0; i < speeds.Length; i++) {
                float speed = speeds[i];
                speedTokens.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.##}x", speed));

                string perSpeedPath = ResolvePerSpeedOutputPath(req.OutputPath, speed, i, speeds.Length);
                FxExportResult singleRes = ExportSingleComparisonMp4(req, speed, perSpeedPath);
                if (!singleRes.Success) {
                    return singleRes;
                }

                if (string.IsNullOrEmpty(combined.PrimaryFilePath)) {
                    combined.PrimaryFilePath = singleRes.PrimaryFilePath;
                    combined.Width = singleRes.Width;
                    combined.Height = singleRes.Height;
                }

                combined.FrameCount += singleRes.FrameCount;
                combined.GeneratedFiles.AddRange(singleRes.GeneratedFiles);
            }

            combined.Summary = string.Format(
                CultureInfo.InvariantCulture,
                "Exported {0} MP4 file(s) for '{1}' at speeds [{2}] ({3} total frames) -> {4}",
                speeds.Length,
                req.View.Definition.Meta.Id,
                string.Join(", ", speedTokens),
                combined.FrameCount,
                combined.PrimaryFilePath);
            return combined;
        }

        private static string ResolvePerSpeedOutputPath(string requestedOutputPath, float speed, int index, int totalCount) {
            if (string.IsNullOrWhiteSpace(requestedOutputPath)) {
                return null;
            }

            string full = Path.GetFullPath(requestedOutputPath);
            if (totalCount <= 1) {
                return full;
            }

            string dir = Path.GetDirectoryName(full) ?? GetDefaultExportsDirectory();
            string stem = Path.GetFileNameWithoutExtension(full);
            string ext = Path.GetExtension(full);
            if (string.IsNullOrEmpty(ext)) {
                ext = ".mp4";
            }

            string speedTag = speed.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '_');
            return Path.Combine(dir, $"{stem}_{speedTag}x_{index + 1}{ext}");
        }

        private static FxExportResult ExportSingleComparisonMp4(
            FxVideoExportRequest req,
            float? explicitSpeed,
            string speedOutputPathOverride) {
            bool isCleanBeauty = req.VideoMode == FxVideoExportMode.CleanBeauty;
            bool hasExplicitSpeed = explicitSpeed.HasValue;
            float speedVal = hasExplicitSpeed ? Mathf.Clamp(explicitSpeed.Value, 0.05f, 10f) : Mathf.Clamp(req.PlaybackSpeed > 0f ? req.PlaybackSpeed : 1.0f, 0.05f, 10f);

            bool includeRealtime = isCleanBeauty || hasExplicitSpeed || req.IncludeRealtimePass;
            bool includeHalfSpeed = !isCleanBeauty && !hasExplicitSpeed && req.IncludeHalfSpeedDebugPass;

            if (!includeRealtime && !includeHalfSpeed) {
                throw new FxStudioBuildException("At least one video pass (1x or 0.5x) must be enabled.");
            }

            IFxDefinition def = req.View.Definition;
            FxMeta meta = def.Meta;
            float fps = Mathf.Clamp(req.Fps, 0.25f, 60f);

            FxExportResolutionUtility.ResolveDimensions(
                req.Width,
                req.Height,
                req.Resolution,
                req.AspectPreset,
                requireEven: true,
                maxDimension: 1920,
                out int width,
                out int height);

            float aspect = width / (float)Mathf.Max(1, height);
            uint seed = NormalizeSeed(req.View.Seed);
            bool showProgress = req.ShowProgressBar;

            string speedFileToken = hasExplicitSpeed
                ? $"{speedVal.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '_')}x"
                : (isCleanBeauty ? "clean_beauty" : "1x_05x");
            string modeToken = hasExplicitSpeed
                ? $"{(isCleanBeauty ? "clean" : "debug")}_{speedFileToken}"
                : speedFileToken;

            string outPath = !string.IsNullOrWhiteSpace(speedOutputPathOverride)
                ? PrepareOutputFilePath(speedOutputPathOverride)
                : BuildTimestampedFilePath(
                    GetDefinitionExportDirectory(req.OutputDirectory, meta.Id),
                    $"{SanitizeFileToken(meta.Id)}_{width}x{height}_{FormatFpsToken(fps)}fps_{modeToken}",
                    ".mp4");
            string audioJsonPath = req.ExportAudioCuesJson
                ? Path.ChangeExtension(outPath, ".audio_cues.json")
                : string.Empty;

            RenderTexture sharedRt = null;
            Texture2D slateTex = null;
            var audioChunk = default(NativeArray<float>);
            int allocatedChunkFloats = 0;
            bool aborted = false;

            using (var rig = new IsoStagingRig()) {
                try {
                    FxCompiledInstance compiled = MountAndConfigureRig(rig, req.View);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(width, height);

                    float totalDuration = ComputeMaxTimelineSeconds(def, compiled, req.View.EnableActPlayback);
                    float? hitTime = compiled.Blueprint.ActCues.Count > 0
                        ? compiled.Blueprint.ActCues[0].HitTimestamp
                        : (float?)null;

                    List<VideoAngleSegment> angleSegments = BuildVideoAngleSegments(rig, req.View, req.TurntableRevolutions);
                    int angleCount = angleSegments.Count;

                    int framesPrimaryPerAngle = includeRealtime
                        ? Mathf.Max(1, Mathf.CeilToInt((totalDuration / speedVal) * fps))
                        : 0;
                    int framesPrimaryTotal = framesPrimaryPerAngle * angleCount;
                    int framesSlate = (includeRealtime && includeHalfSpeed && req.TransitionSlateSeconds > 0.01f)
                        ? Mathf.Max(1, Mathf.RoundToInt(req.TransitionSlateSeconds * fps))
                        : 0;
                    int frames05xPerAngle = includeHalfSpeed
                        ? Mathf.Max(1, Mathf.CeilToInt((totalDuration / 0.5f) * fps))
                        : 0;
                    int frames05xTotal = frames05xPerAngle * angleCount;
                    int totalVideoFrames = framesPrimaryTotal + framesSlate + frames05xTotal;
                    int encodedCount = 0;
                    long globalFrameIndex = 0;
                    long totalAudioSampleCursor = 0;
                    float[] carryOverAudioTail = null;
                    var allMixedCues = new List<FxMixedAudioCue>(Mathf.Max(2, angleCount * 2));

                    var videoAttr = new VideoTrackAttributes {
                        frameRate = ToMediaRational(fps),
                        width = (uint)width,
                        height = (uint)height,
                        includeAlpha = false,
                        bitRateMode = VideoBitrateMode.High
                    };

                    var audioAttr = new AudioTrackAttributes {
                        sampleRate = new MediaRational(FxAudioCueMixer.DefaultSampleRate),
                        channelCount = (ushort)FxAudioCueMixer.ChannelCount,
                        language = "en"
                    };

                    var snapshot = new FxFrameSnapshot();
                    int odW = aspect >= 1.2f ? 160 : 128;
                    int odH = aspect >= 1.2f ? 90 : 128;

                    using (MediaEncoder encoder = req.IncludeAudioTrack
                        ? new MediaEncoder(outPath, videoAttr, audioAttr)
                        : new MediaEncoder(outPath, videoAttr)) {
                        if (framesPrimaryPerAngle > 0) {
                            bool drawDebugInPrimary = !isCleanBeauty && (hasExplicitSpeed || !includeHalfSpeed);

                            for (int a = 0; a < angleCount && !aborted; a++) {
                                VideoAngleSegment seg = angleSegments[a];
                                float segStartSec = globalFrameIndex / fps;
                                List<FxMixedAudioCue> segCues = FxAudioCueMixer.ResolveCuesForBlueprint(
                                    compiled.Blueprint,
                                    meta,
                                    a,
                                    segStartSec,
                                    totalDuration / speedVal,
                                    speedVal);
                                allMixedCues.AddRange(segCues);

                                float[] segPcm = null;
                                int segPcmCursor = 0;
                                if (req.IncludeAudioTrack) {
                                    int s0 = ComputeAudioSampleStart(globalFrameIndex, fps);
                                    int s1 = ComputeAudioSampleStart(globalFrameIndex + framesPrimaryPerAngle, fps);
                                    segPcm = FxAudioCueMixer.RenderSegmentStereoPcm(
                                        segCues,
                                        segStartSec,
                                        Mathf.Max(1, s1 - s0),
                                        FxAudioCueMixer.DefaultSampleRate,
                                        carryOverAudioTail,
                                        out carryOverAudioTail);
                                }

                                for (int i = 0; i < framesPrimaryPerAngle; i++) {
                                    float t = Mathf.Min(totalDuration, (i * speedVal) / fps);
                                    float frac = framesPrimaryPerAngle > 1 ? i / (float)(framesPrimaryPerAngle - 1) : 0f;

                                    if (showProgress &&
                                        EditorUtility.DisplayCancelableProgressBar(
                                            isCleanBeauty ? "FxStudio Export Clean Beauty MP4" : $"FxStudio Export MP4 ({fps:0.##}fps @ {speedVal:0.##}x)",
                                            $"Pass ({seg.Label}, {speedVal:0.##}x): {meta.Id} frame {encodedCount + 1}/{totalVideoFrames} (t={t:0.00}s)...",
                                            (encodedCount + 1) / (float)Mathf.Max(1, totalVideoFrames))) {
                                        aborted = true;
                                        break;
                                    }

                                    rig.EvaluateAtTime(t, seed, req.View.EnableActPlayback, snapshot);
                                    ApplyVideoAngleCamera(rig, req.View, seg, aspect, frac);

                                    if (drawDebugInPrimary) {
                                        OverdrawMeasurement overdraw = default;
                                        bool hasOverdraw = false;
                                        if (req.IncludeDebugOverdraw) {
                                            overdraw = rig.MeasureOverdrawFromCurrentCamera(
                                                odW,
                                                odH,
                                                excludeFlatGroundDecalsFromCoverage: false);
                                            hasOverdraw = true;
                                        }

                                        List<TrackTelemetryEntry> tracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                                        Texture2D frameTex = rig.RenderBeautyFromCurrentCamera(width, height, sharedRt);
                                        try {
                                            if (req.IncludeDebugBounds) {
                                                Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                                                ContactSheetStitcher.OverlayBoundsWireframe(
                                                    frameTex,
                                                    rig.StageCamera,
                                                    snapshot,
                                                    meta,
                                                    topHeader: null,
                                                    bottomStats: null,
                                                    anchorOrigin);
                                            }

                                            OverlaySpeedDebugHud(
                                                frameTex,
                                                rig,
                                                req.View,
                                                seg.Label,
                                                speedVal,
                                                snapshot,
                                                tracks,
                                                overdraw,
                                                hasOverdraw,
                                                t,
                                                totalDuration,
                                                hitTime,
                                                fps,
                                                req.IncludeDebugTrackBoxes);

                                            if (!encoder.AddFrame(frameTex)) {
                                                throw new FxStudioBuildException($"MediaEncoder failed writing frame {i} to '{outPath}'.");
                                            }
                                        } finally {
                                            UnityEngine.Object.DestroyImmediate(frameTex);
                                        }
                                    } else {
                                        Texture2D frameTex = rig.RenderBeautyFromCurrentCamera(width, height, sharedRt);
                                        try {
                                            if (isCleanBeauty) {
                                                if (req.ShowCleanWatermark) {
                                                    OverlayCleanWatermark(frameTex, meta, seg.Label, angleCount > 1);
                                                }
                                            } else {
                                                bool hitStop = req.View.EnableActPlayback && rig.ActRig != null && rig.ActRig.IsInHitStop;
                                                OverlayRealtimeHud(frameTex, meta, seg.Label, speedVal, t, totalDuration, hitTime, hitStop);
                                            }

                                            if (!encoder.AddFrame(frameTex)) {
                                                throw new FxStudioBuildException($"MediaEncoder failed writing 1x frame {i} to '{outPath}'.");
                                            }
                                        } finally {
                                            UnityEngine.Object.DestroyImmediate(frameTex);
                                        }
                                    }

                                    if (req.IncludeAudioTrack) {
                                        PushFrameAudioSamples(
                                            encoder,
                                            segPcm,
                                            ref segPcmCursor,
                                            globalFrameIndex,
                                            fps,
                                            ref totalAudioSampleCursor,
                                            ref audioChunk,
                                            ref allocatedChunkFloats);
                                    }

                                    encodedCount++;
                                    globalFrameIndex++;
                                }
                            }
                        }

                        if (!aborted && framesSlate > 0) {
                            float[] slatePcm = null;
                            int slatePcmCursor = 0;
                            if (req.IncludeAudioTrack) {
                                int s0 = ComputeAudioSampleStart(globalFrameIndex, fps);
                                int s1 = ComputeAudioSampleStart(globalFrameIndex + framesSlate, fps);
                                slatePcm = FxAudioCueMixer.RenderSegmentStereoPcm(
                                    segmentCues: null,
                                    segmentStartSec: 0f,
                                    totalSampleFrames: Mathf.Max(1, s1 - s0),
                                    sampleRate: FxAudioCueMixer.DefaultSampleRate,
                                    carryOverAudioTail,
                                    out carryOverAudioTail);
                            }

                            slateTex = BuildTransitionSlateTexture(
                                width,
                                height,
                                meta,
                                totalDuration,
                                seed,
                                fps);
                            for (int i = 0; i < framesSlate; i++) {
                                if (showProgress &&
                                    EditorUtility.DisplayCancelableProgressBar(
                                        $"FxStudio Export MP4 ({fps:0.##}fps)",
                                        $"Transition slate {i + 1}/{framesSlate}...",
                                        (encodedCount + 1) / (float)Mathf.Max(1, totalVideoFrames))) {
                                    aborted = true;
                                    break;
                                }

                                if (!encoder.AddFrame(slateTex)) {
                                    throw new FxStudioBuildException($"MediaEncoder failed writing transition frame {i} to '{outPath}'.");
                                }

                                if (req.IncludeAudioTrack) {
                                    PushFrameAudioSamples(
                                        encoder,
                                        slatePcm,
                                        ref slatePcmCursor,
                                        globalFrameIndex,
                                        fps,
                                        ref totalAudioSampleCursor,
                                        ref audioChunk,
                                        ref allocatedChunkFloats);
                                }

                                encodedCount++;
                                globalFrameIndex++;
                            }
                        }

                        if (!aborted && frames05xPerAngle > 0) {
                            for (int a = 0; a < angleCount && !aborted; a++) {
                                VideoAngleSegment seg = angleSegments[a];
                                float[] slowPcm = null;
                                int slowPcmCursor = 0;
                                if (req.IncludeAudioTrack) {
                                    int s0 = ComputeAudioSampleStart(globalFrameIndex, fps);
                                    int s1 = ComputeAudioSampleStart(globalFrameIndex + frames05xPerAngle, fps);
                                    slowPcm = FxAudioCueMixer.RenderSegmentStereoPcm(
                                        segmentCues: null,
                                        segmentStartSec: 0f,
                                        totalSampleFrames: Mathf.Max(1, s1 - s0),
                                        sampleRate: FxAudioCueMixer.DefaultSampleRate,
                                        carryOverAudioTail,
                                        out carryOverAudioTail);
                                }

                                for (int i = 0; i < frames05xPerAngle; i++) {
                                    float t = Mathf.Min(totalDuration, (i * 0.5f) / fps);
                                    float frac = frames05xPerAngle > 1 ? i / (float)(frames05xPerAngle - 1) : 0f;

                                    if (showProgress &&
                                        EditorUtility.DisplayCancelableProgressBar(
                                            $"FxStudio Export MP4 ({fps:0.##}fps)",
                                            $"Pass 2 (0.5x Debug, {seg.Label}): {meta.Id} frame {encodedCount + 1}/{totalVideoFrames} (t={t:0.000}s)...",
                                            (encodedCount + 1) / (float)Mathf.Max(1, totalVideoFrames))) {
                                        aborted = true;
                                        break;
                                    }

                                    rig.EvaluateAtTime(t, seed, req.View.EnableActPlayback, snapshot);
                                    ApplyVideoAngleCamera(rig, req.View, seg, aspect, frac);

                                    OverdrawMeasurement overdraw = default;
                                    bool hasOverdraw = false;
                                    if (req.IncludeDebugOverdraw) {
                                        overdraw = rig.MeasureOverdrawFromCurrentCamera(
                                            odW,
                                            odH,
                                            excludeFlatGroundDecalsFromCoverage: false);
                                        hasOverdraw = true;
                                    }

                                    List<TrackTelemetryEntry> tracks = FxTrackTelemetryCollector.CollectFrame(rig, rig.StageCamera);
                                    Texture2D frameTex = rig.RenderBeautyFromCurrentCamera(width, height, sharedRt);

                                    try {
                                        if (req.IncludeDebugBounds) {
                                            Vector3 anchorOrigin = new Vector3(rig.FxMountWorldPosition.x, 0f, rig.FxMountWorldPosition.z);
                                            ContactSheetStitcher.OverlayBoundsWireframe(
                                                frameTex,
                                                rig.StageCamera,
                                                snapshot,
                                                meta,
                                                topHeader: null,
                                                bottomStats: null,
                                                anchorOrigin);
                                        }

                                        OverlaySpeedDebugHud(
                                            frameTex,
                                            rig,
                                            req.View,
                                            seg.Label,
                                            0.5f,
                                            snapshot,
                                            tracks,
                                            overdraw,
                                            hasOverdraw,
                                            t,
                                            totalDuration,
                                            hitTime,
                                            fps,
                                            req.IncludeDebugTrackBoxes);

                                        if (!encoder.AddFrame(frameTex)) {
                                            throw new FxStudioBuildException($"MediaEncoder failed writing 0.5x debug frame {i} to '{outPath}'.");
                                        }

                                        if (req.IncludeAudioTrack) {
                                            PushFrameAudioSamples(
                                                encoder,
                                                slowPcm,
                                                ref slowPcmCursor,
                                                globalFrameIndex,
                                                fps,
                                                ref totalAudioSampleCursor,
                                                ref audioChunk,
                                                ref allocatedChunkFloats);
                                        }

                                        encodedCount++;
                                        globalFrameIndex++;
                                    } finally {
                                        UnityEngine.Object.DestroyImmediate(frameTex);
                                    }
                                }
                            }
                        }
                    }

                    if (aborted) {
                        DeleteFileQuietly(outPath);
                        DeleteFileQuietly(audioJsonPath);
                        return new FxExportResult {
                            Success = false,
                            Cancelled = true,
                            Summary = $"MP4 export cancelled by user for '{meta.Id}'."
                        };
                    }

                    if (req.ExportAudioCuesJson && !string.IsNullOrEmpty(audioJsonPath)) {
                        if (allMixedCues.Count == 0) {
                            allMixedCues.AddRange(FxAudioCueMixer.ResolveCuesForBlueprint(
                                compiled.Blueprint,
                                meta,
                                0,
                                0f,
                                totalDuration / speedVal,
                                speedVal));
                        }

                        FxAudioCueMixer.WriteAudioCuesJson(
                            audioJsonPath,
                            allMixedCues,
                            encodedCount / fps,
                            FxAudioCueMixer.DefaultSampleRate,
                            Mathf.Max(1, Mathf.RoundToInt(fps)));
                    }

                    string summaryKind = isCleanBeauty ? "Clean Beauty MP4" : "Debug MP4";
                    var result = new FxExportResult {
                        Success = true,
                        PrimaryFilePath = outPath,
                        Width = width,
                        Height = height,
                        FrameCount = encodedCount,
                        Summary = $"Exported {summaryKind} ({width}x{height} @ {fps:0.##}fps, {speedVal:0.##}x, {encodedCount} frames, Dir={ResolveDirectionLabel(req.View)}, AA={req.View.AntiAliasing}) -> {outPath}"
                    };
                    result.GeneratedFiles.Add(outPath);
                    if (req.ExportAudioCuesJson && !string.IsNullOrEmpty(audioJsonPath) && File.Exists(audioJsonPath)) {
                        result.GeneratedFiles.Add(audioJsonPath);
                    }

                    return result;
                } catch {
                    DeleteFileQuietly(outPath);
                    DeleteFileQuietly(audioJsonPath);
                    throw;
                } finally {
                    if (showProgress) {
                        EditorUtility.ClearProgressBar();
                    }

                    if (audioChunk.IsCreated) {
                        audioChunk.Dispose();
                    }

                    if (slateTex != null) {
                        UnityEngine.Object.DestroyImmediate(slateTex);
                    }

                    if (sharedRt != null) {
                        sharedRt.Release();
                        UnityEngine.Object.DestroyImmediate(sharedRt);
                    }
                }
            }
        }

        internal static MediaRational ToMediaRational(float fps) {
            float safe = Mathf.Clamp(fps, 0.25f, 120f);
            if (safe >= 1f && Mathf.Abs(safe - Mathf.Round(safe)) < 0.005f) {
                return new MediaRational(Mathf.RoundToInt(safe), 1);
            }

            if (safe < 1f) {
                float inv = 1f / safe;
                if (Mathf.Abs(inv - Mathf.Round(inv)) < 0.005f) {
                    return new MediaRational(1, Mathf.Clamp(Mathf.RoundToInt(inv), 1, 100));
                }
            }

            int num = Mathf.Max(1, Mathf.RoundToInt(safe * 100f));
            return new MediaRational(num, 100);
        }

        private static List<VideoAngleSegment> BuildVideoAngleSegments(
            IsoStagingRig rig,
            FxRigViewSettings view,
            float turntableRevolutions) {
            var list = new List<VideoAngleSegment>(4);
            float defaultIsoPitch = rig.Profile.TopDownIsoPitchDegrees;
            float defaultIsoYaw = rig.Profile.TopDownIsoYawDegrees;
            float revs = Mathf.Clamp(turntableRevolutions <= 0f ? 1f : turntableRevolutions, 0.25f, 4f);

            switch (view.DirectionMode) {
                case FxExportDirectionMode.TopDownIso:
                    list.Add(new VideoAngleSegment("TopDownIso", false, StagePerspective.TopDownIso, defaultIsoPitch, defaultIsoYaw));
                    break;
                case FxExportDirectionMode.Isometric4Corners: {
                    float pitch = view.UseCustomOrbit ? view.OrbitPitchDegrees : defaultIsoPitch;
                    list.Add(new VideoAngleSegment("ISO NE (45)", true, StagePerspective.TopDownIso, pitch, 45f));
                    list.Add(new VideoAngleSegment("ISO SE (135)", true, StagePerspective.TopDownIso, pitch, 135f));
                    list.Add(new VideoAngleSegment("ISO SW (225)", true, StagePerspective.TopDownIso, pitch, 225f));
                    list.Add(new VideoAngleSegment("ISO NW (315)", true, StagePerspective.TopDownIso, pitch, 315f));
                    break;
                }
                case FxExportDirectionMode.EWNS:
                    list.Add(new VideoAngleSegment("EAST (+X)", false, StagePerspective.EWNS_East, rig.Profile.EwnsPitchDegrees, -90f));
                    list.Add(new VideoAngleSegment("WEST (-X)", false, StagePerspective.EWNS_West, rig.Profile.EwnsPitchDegrees, 90f));
                    list.Add(new VideoAngleSegment("NORTH (+Z)", false, StagePerspective.EWNS_North, rig.Profile.EwnsPitchDegrees, 180f));
                    list.Add(new VideoAngleSegment("SOUTH (-Z)", false, StagePerspective.EWNS_South, rig.Profile.EwnsPitchDegrees, 0f));
                    break;
                case FxExportDirectionMode.Turntable360: {
                    float pitch = view.UseCustomOrbit ? view.OrbitPitchDegrees : defaultIsoPitch;
                    float baseYaw = view.UseCustomOrbit ? view.OrbitYawDegrees : defaultIsoYaw;
                    list.Add(new VideoAngleSegment("360 Turntable", true, StagePerspective.TopDownIso, pitch, baseYaw, isTurntable: true, turntableRevolutions: revs));
                    break;
                }
                case FxExportDirectionMode.CustomOrbit:
                    list.Add(new VideoAngleSegment(
                        string.Format(CultureInfo.InvariantCulture, "Orbit({0:0},{1:0})", view.OrbitPitchDegrees, view.OrbitYawDegrees),
                        true,
                        StagePerspective.TopDownIso,
                        view.OrbitPitchDegrees,
                        view.OrbitYawDegrees));
                    break;
                case FxExportDirectionMode.UseCurrentView:
                default:
                    if (view.UseCustomOrbit) {
                        list.Add(new VideoAngleSegment(
                            string.Format(CultureInfo.InvariantCulture, "Orbit({0:0},{1:0})", view.OrbitPitchDegrees, view.OrbitYawDegrees),
                            true,
                        StagePerspective.TopDownIso,
                        view.OrbitPitchDegrees,
                        view.OrbitYawDegrees));
                    } else {
                        list.Add(new VideoAngleSegment(view.Perspective.ToString(), false, view.Perspective, defaultIsoPitch, defaultIsoYaw));
                    }

                    break;
            }

            return list;
        }

        private static void ApplyVideoAngleCamera(
            IsoStagingRig rig,
            FxRigViewSettings view,
            VideoAngleSegment seg,
            float aspectRatio,
            float segmentProgress01) {
            bool useAutoFrame = ShouldUseAutoFrame(view);
            Vector3 shake = view.EnableActPlayback && rig.ActRig != null
                ? rig.ActRig.CurrentCameraShakeOffset
                : Vector3.zero;

            if (seg.IsTurntable) {
                float yaw = seg.YawDegrees + segmentProgress01 * 360f * seg.TurntableRevolutions;
                rig.SetCameraCustomAngles(seg.PitchDegrees, yaw, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
            } else if (seg.UseCustomAngles) {
                rig.SetCameraCustomAngles(seg.PitchDegrees, seg.YawDegrees, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
            } else {
                rig.SetCameraPerspective(seg.Perspective, view.CameraDistance, shake, aspectRatio, useAutoFrame, view.EnableShowcaseCameraDynamics);
            }
        }

        private static void OverlayCleanWatermark(
            Texture2D tex,
            FxMeta meta,
            string angleLabel,
            bool showAngle) {
            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();

            int scale = w >= 1280 ? 2 : 1;
            string label = showAngle
                ? $"{meta.DisplayName}  |  {angleLabel}"
                : meta.DisplayName;
            int textH = FxBitmapFont.MeasureTextHeight(label, scale);
            int margin = w >= 1280 ? 18 : 12;

            FxBitmapFont.DrawTextWithBadge(
                pixels,
                w,
                h,
                margin,
                Mathf.Max(margin, h - textH - margin - 8),
                label,
                VideoTextPrimaryColor,
                VideoCleanWatermarkBgColor,
                scale,
                padding: 5);

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static void OverlayRealtimeHud(
            Texture2D tex,
            FxMeta meta,
            string angleLabel,
            float playbackSpeed,
            float timeSeconds,
            float totalDuration,
            float? hitTime,
            bool isInHitStop) {
            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();

            int textScale = w >= 640 ? 2 : 1;
            string leftLabel = string.Format(
                CultureInfo.InvariantCulture,
                "{0:0.##}x REALTIME | {1} | {2} | t={3:0.00}s/{4:0.00}s",
                playbackSpeed,
                meta.Id,
                angleLabel,
                timeSeconds,
                totalDuration);

            FxBitmapFont.DrawTextWithBadge(
                pixels,
                w,
                h,
                12,
                12,
                leftLabel,
                VideoRealtimeBadgeColor,
                VideoHudBgColor,
                textScale,
                padding: 5);

            if (isInHitStop) {
                string badge = "HIT-STOP";
                int bw = FxBitmapFont.MeasureTextWidth(badge, textScale);
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    Mathf.Max(12, w - bw - 18),
                    12,
                    badge,
                    VideoTextPrimaryColor,
                    new Color32(195, 70, 25, 235),
                    textScale,
                    padding: 5);
            }

            DrawTimelineProgressBar(pixels, w, h, timeSeconds, totalDuration, hitTime, VideoRealtimeBadgeColor);
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static void OverlaySpeedDebugHud(
            Texture2D tex,
            IsoStagingRig rig,
            FxRigViewSettings view,
            string angleLabel,
            float playbackSpeed,
            FxFrameSnapshot snapshot,
            IReadOnlyList<TrackTelemetryEntry> tracks,
            OverdrawMeasurement overdraw,
            bool hasOverdraw,
            float timeSeconds,
            float totalDuration,
            float? hitTime,
            float fps,
            bool drawTrackBoxes) {
            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();

            FxMeta meta = view.Definition.Meta;
            FxMetricsBudget budget = FxMetricsBudget.Resolve(in meta);
            int headerScale = w >= 640 ? 2 : 1;
            int headerHeight = headerScale >= 2 ? 30 : 22;

            bool anyClipping = false;
            int visibleTracks = 0;
            for (int i = 0; i < tracks.Count; i++) {
                if (tracks[i].IsVisible) {
                    visibleTracks++;
                    if (tracks[i].IsClippingFloor) {
                        anyClipping = true;
                    }
                }
            }

            bool overParticleBudget = snapshot.AliveParticleCount > budget.MaxAliveParticles;
            bool overOverdrawBudget = hasOverdraw && overdraw.PeakLayers > budget.MaxOverdrawLayers;
            bool isInHitStop = view.EnableActPlayback && rig.ActRig != null && rig.ActRig.IsInHitStop;

            var activeDisplayTracks = new List<TrackTelemetryEntry>(tracks.Count);
            for (int i = 0; i < tracks.Count; i++) {
                if (tracks[i].IsVisible && tracks[i].IsClippingFloor) {
                    activeDisplayTracks.Add(tracks[i]);
                }
            }

            for (int i = 0; i < tracks.Count; i++) {
                if (tracks[i].IsVisible && !tracks[i].IsClippingFloor) {
                    activeDisplayTracks.Add(tracks[i]);
                }
            }

            int maxTrackLines = w >= 640 ? 5 : 3;
            int shownTrackLines = Mathf.Min(maxTrackLines, activeDisplayTracks.Count);
            int totalHudLines = 4 + shownTrackLines;
            int lineStep = 11;
            int panelPad = 8;
            int panelHeight = panelPad * 2 + totalHudLines * lineStep;
            int panelX = 8;
            int panelW = w - 16;
            int panelY = h - panelHeight - 10;

            if (drawTrackBoxes) {
                DrawTrackScreenMarkers(pixels, w, h, tracks, headerHeight + 6, panelY - 6);
            }

            FxBitmapFont.FillRect(pixels, w, h, 0, 0, w, headerHeight, VideoHudHeaderBgColor, alphaBlend: true);
            FxBitmapFont.FillRect(pixels, w, h, 0, headerHeight - 1, w, 1, VideoHudBorderColor);

            float normPct = totalDuration > 1e-4f ? Mathf.Clamp01(timeSeconds / totalDuration) * 100f : 0f;
            int simFrame = Mathf.RoundToInt(timeSeconds * fps);
            string topText = string.Format(
                CultureInfo.InvariantCulture,
                "{0:0.##}x DEBUG | {1} | {2} | t={3:0.000}s/{4:0.00}s ({5:0}%) | F{6}",
                playbackSpeed,
                meta.Id,
                angleLabel,
                timeSeconds,
                totalDuration,
                normPct,
                simFrame);
            FxBitmapFont.DrawText(pixels, w, h, 10, headerScale >= 2 ? 8 : 6, topText, VideoSlowMoBadgeColor, headerScale);

            string statusText;
            Color32 statusColor;
            if (anyClipping) {
                statusText = "CLIPPING";
                statusColor = VideoAlertColor;
            } else if (overParticleBudget) {
                statusText = "PARTICLE!";
                statusColor = VideoAlertColor;
            } else if (overOverdrawBudget) {
                statusText = "OVERDRAW!";
                statusColor = VideoAlertColor;
            } else if (isInHitStop) {
                statusText = "HIT-STOP";
                statusColor = VideoHitStopColor;
            } else {
                statusText = "OK";
                statusColor = VideoOkColor;
            }

            int statusW = FxBitmapFont.MeasureTextWidth(statusText, headerScale);
            FxBitmapFont.DrawText(
                pixels,
                w,
                h,
                Mathf.Max(10, w - statusW - 12),
                headerScale >= 2 ? 8 : 6,
                statusText,
                statusColor,
                headerScale);

            FxBitmapFont.FillRect(pixels, w, h, panelX, panelY, panelW, panelHeight, VideoHudBgColor, alphaBlend: true);
            FxBitmapFont.DrawRectOutline(pixels, w, h, panelX, panelY, panelW, panelHeight, 1, anyClipping ? VideoAlertColor : VideoHudBorderColor);

            int maxChars = Mathf.Max(40, (panelW - panelPad * 2) / 6);
            int curY = panelY + panelPad;

            string row0 = TruncateText(string.Format(
                CultureInfo.InvariantCulture,
                "META | Scale={0:0.00} Seed={1} Anchor={2} Cam={3} Dist={4:0.0}m Facing={5:0}deg",
                view.Scale,
                NormalizeSeed(view.Seed),
                meta.AnchorMode,
                angleLabel,
                rig.LastAppliedCameraDistance,
                view.FxFacingYawDegrees), maxChars);
            FxBitmapFont.DrawText(pixels, w, h, panelX + panelPad, curY, row0, VideoSlowMoBadgeColor, scale: 1);
            curY += lineStep;

            float effFxT = view.EnableActPlayback && rig.ActRig != null ? rig.ActRig.EffectiveFxTime : timeSeconds;
            string row1 = TruncateText(string.Format(
                CultureInfo.InvariantCulture,
                "SIM  | Particles={0}/{1} | Tracks={2}/{3} vis | EffFxT={4:0.000}s | HitStop={5}",
                snapshot.AliveParticleCount,
                budget.MaxAliveParticles,
                visibleTracks,
                tracks.Count,
                effFxT,
                isInHitStop ? "YES" : "NO"), maxChars);
            FxBitmapFont.DrawText(pixels, w, h, panelX + panelPad, curY, row1, overParticleBudget ? VideoAlertColor : VideoTextPrimaryColor, scale: 1);
            curY += lineStep;

            string row2 = snapshot.HasValidBounds
                ? TruncateText(string.Format(
                    CultureInfo.InvariantCulture,
                    "AABB | MinY={0:0.00}m MaxY={1:0.00}m | Size=({2:0.00},{3:0.00},{4:0.00})m | HintR={5:0.0}m",
                    snapshot.WorldBounds.min.y,
                    snapshot.WorldBounds.max.y,
                    snapshot.WorldBounds.size.x,
                    snapshot.WorldBounds.size.y,
                    snapshot.WorldBounds.size.z,
                    meta.BoundsHintRadius), maxChars)
                : TruncateText(string.Format(
                    CultureInfo.InvariantCulture,
                    "AABB | <inactive> | HintR={0:0.0}m",
                    meta.BoundsHintRadius), maxChars);
            bool boundsClip = snapshot.HasValidBounds && snapshot.WorldBounds.min.y < -0.05f;
            FxBitmapFont.DrawText(pixels, w, h, panelX + panelPad, curY, row2, boundsClip ? VideoAlertColor : VideoTextPrimaryColor, scale: 1);
            curY += lineStep;

            string row3 = hasOverdraw
                ? TruncateText(string.Format(
                    CultureInfo.InvariantCulture,
                    "GPU  | Overdraw Peak={0:0.0}x (Max {1:0.0}x) | Mean={2:0.0}x | Cover={3:0.0}%",
                    overdraw.PeakLayers,
                    budget.MaxOverdrawLayers,
                    overdraw.MeanActiveLayers,
                    overdraw.ScreenCoverageRatio * 100f), maxChars)
                : "GPU  | Overdraw sampling disabled";
            FxBitmapFont.DrawText(pixels, w, h, panelX + panelPad, curY, row3, overOverdrawBudget ? VideoAlertColor : VideoTextMutedColor, scale: 1);
            curY += lineStep;

            for (int i = 0; i < shownTrackLines; i++) {
                TrackTelemetryEntry tr = activeDisplayTracks[i];
                string boundsPart = tr.HasValidBounds
                    ? string.Format(CultureInfo.InvariantCulture, "Y=[{0:0.00}..{1:0.00}]", tr.WorldBoundsMin.y, tr.WorldBoundsMax.y)
                    : "noBounds";
                string clipTag = tr.IsClippingFloor ? " [CLIP]" : string.Empty;
                string line = TruncateText(string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0}] {1} ({2}) a={3:0.00} s={4:0.00} P={5} {6}{7}",
                    tr.Tag,
                    tr.Name,
                    tr.Kind,
                    tr.EvaluatedAlpha,
                    tr.EvaluatedScale,
                    tr.AliveParticles,
                    boundsPart,
                    clipTag), maxChars);

                Color32 lineColor = tr.IsClippingFloor
                    ? VideoAlertColor
                    : VideoTrackColors[i % VideoTrackColors.Length];
                FxBitmapFont.DrawText(pixels, w, h, panelX + panelPad, curY, line, lineColor, scale: 1);
                curY += lineStep;
            }

            DrawTimelineProgressBar(pixels, w, h, timeSeconds, totalDuration, hitTime, VideoSlowMoBadgeColor);
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static void DrawTrackScreenMarkers(
            Color32[] pixels,
            int w,
            int h,
            IReadOnlyList<TrackTelemetryEntry> tracks,
            int minTopY,
            int maxBottomY) {
            for (int i = 0; i < tracks.Count; i++) {
                TrackTelemetryEntry track = tracks[i];
                if (!track.IsVisible || !track.IsOnScreen) {
                    continue;
                }

                Color32 color = track.IsClippingFloor
                    ? VideoAlertColor
                    : VideoTrackColors[i % VideoTrackColors.Length];

                if (track.HasScreenBBox) {
                    int bx0 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMinX * (w - 1)), 2, w - 8);
                    int by0 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMinY * (h - 1)), minTopY, maxBottomY - 6);
                    int bx1 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMaxX * (w - 1)), bx0 + 4, w - 2);
                    int by1 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMaxY * (h - 1)), by0 + 4, maxBottomY);
                    FxBitmapFont.DrawRectOutline(pixels, w, h, bx0, by0, bx1 - bx0 + 1, by1 - by0 + 1, track.IsClippingFloor ? 2 : 1, color);
                }

                int cx = Mathf.Clamp(Mathf.RoundToInt(track.ScreenCentroidX * (w - 1)), 8, w - 36);
                int cy = Mathf.Clamp(Mathf.RoundToInt(track.ScreenCentroidY * (h - 1)), minTopY + 4, maxBottomY - 14);
                string badge = track.IsClippingFloor ? $"[{track.Tag}!]" : $"[{track.Tag}]";
                FxBitmapFont.DrawTextWithBadge(pixels, w, h, cx, cy, badge, color, VideoHudBgColor, scale: 1, padding: 2);
            }
        }

        private static void DrawTimelineProgressBar(
            Color32[] pixels,
            int w,
            int h,
            float timeSeconds,
            float totalDuration,
            float? hitTime,
            Color32 fillColor) {
            int barH = 4;
            int barY = h - barH;
            FxBitmapFont.FillRect(pixels, w, h, 0, barY, w, barH, new Color32(28, 32, 42, 235));

            float frac = totalDuration > 1e-4f ? Mathf.Clamp01(timeSeconds / totalDuration) : 0f;
            int fillW = Mathf.Clamp(Mathf.RoundToInt(frac * w), 0, w);
            if (fillW > 0) {
                FxBitmapFont.FillRect(pixels, w, h, 0, barY, fillW, barH, fillColor);
            }

            if (hitTime.HasValue && totalDuration > 1e-4f && hitTime.Value >= 0f && hitTime.Value <= totalDuration) {
                int hitX = Mathf.Clamp(Mathf.RoundToInt((hitTime.Value / totalDuration) * (w - 3)), 0, w - 3);
                FxBitmapFont.FillRect(pixels, w, h, hitX, barY - 2, 3, barH + 2, VideoHitStopColor);
            }
        }

        private static Texture2D BuildTransitionSlateTexture(
            int width,
            int height,
            FxMeta meta,
            float totalDuration,
            uint seed,
            float fps) {
            var pixels = new Color32[width * height];
            var bg = new Color32(16, 19, 26, 255);
            for (int i = 0; i < pixels.Length; i++) {
                pixels[i] = bg;
            }

            FxBitmapFont.DrawRectOutline(pixels, width, height, 16, 16, width - 32, height - 32, 2, VideoSlowMoBadgeColor);

            int titleScale = width >= 640 ? 3 : 2;
            int subScale = width >= 640 ? 2 : 1;

            string title = "PASS 2: 0.5x SLOW-MOTION";
            string sub = "DEBUG TELEMETRY + BOUNDS + TRACKS";
            string detail = string.Format(
                CultureInfo.InvariantCulture,
                "{0} | Dur={1:0.00}s | {2:0.##}fps | Tier={3} | Seed={4}",
                meta.Id,
                totalDuration,
                fps,
                meta.BudgetTier,
                seed);

            int titleW = FxBitmapFont.MeasureTextWidth(title, titleScale);
            int subW = FxBitmapFont.MeasureTextWidth(sub, subScale);
            int detailW = FxBitmapFont.MeasureTextWidth(detail, 1);

            int centerY = height / 2;
            FxBitmapFont.DrawText(pixels, width, height, Mathf.Max(20, (width - titleW) / 2), centerY - 34, title, VideoSlowMoBadgeColor, titleScale);
            FxBitmapFont.DrawText(pixels, width, height, Mathf.Max(20, (width - subW) / 2), centerY + 6, sub, VideoTextPrimaryColor, subScale);
            FxBitmapFont.DrawText(pixels, width, height, Mathf.Max(20, (width - detailW) / 2), centerY + 34, detail, VideoTextMutedColor, 1);

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                tex.SetPixels32(pixels);
                tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return tex;
            } catch {
                UnityEngine.Object.DestroyImmediate(tex);
                throw;
            }
        }

        private static string TruncateText(string raw, int maxChars) {
            if (string.IsNullOrEmpty(raw) || raw.Length <= maxChars) {
                return raw;
            }

            if (maxChars <= 3) {
                return raw.Substring(0, maxChars);
            }

            return raw.Substring(0, maxChars - 3) + "...";
        }

        private static void DeleteFileQuietly(string filePath) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) {
                return;
            }

            try {
                File.Delete(filePath);
            } catch (IOException) {
                // Ignore transient file lock during aborted encoder teardown.
            }
        }
    }
}
