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
        private static readonly Color32 ShowcaseLowerThirdBgColor = new Color32(8, 11, 18, 186);
        private static readonly Color32 ShowcaseLowerThirdAccentColor = new Color32(95, 195, 255, 255);
        private static readonly Color32 ShowcaseLowerThirdTextColor = new Color32(238, 244, 252, 255);

        public static FxExportResult ExportShowcaseReelMp4(
            IFxDefinition[] playlist,
            FxShowcaseReelExportRequest request = null) {
            request ??= new FxShowcaseReelExportRequest();
            request.Playlist = playlist;
            return ExportShowcaseReelMp4(request);
        }

        public static FxExportResult ExportShowcaseReelMp4(FxShowcaseReelExportRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("FxShowcaseReelExportRequest cannot be null.");
            }

            if (float.IsNaN(req.Fps) || float.IsInfinity(req.Fps) || req.Fps <= 0f) {
                throw new FxStudioBuildException($"FxShowcaseReelExportRequest Fps must be finite and > 0, got {req.Fps}.");
            }

            List<IFxDefinition> validPlaylist = FilterValidPlaylist(req.Playlist);
            if (validPlaylist.Count == 0) {
                throw new FxStudioBuildException("Showcase Reel export requires at least one valid IFxDefinition in Playlist.");
            }

            if (req.Speeds != null && req.Speeds.Length > 0) {
                ValidateVideoSpeedArray(req.Speeds);
                return ExportShowcaseReelAcrossSpeeds(req, validPlaylist);
            }

            return ExportSingleShowcaseReelMp4(req, validPlaylist, playbackSpeed: 1.0f, explicitSpeedTag: null, outputPathOverride: req.OutputPath);
        }

        private static FxExportResult ExportShowcaseReelAcrossSpeeds(
            FxShowcaseReelExportRequest req,
            List<IFxDefinition> validPlaylist) {
            float[] speeds = req.Speeds;
            var combined = new FxExportResult { Success = true };
            var speedTokens = new List<string>(speeds.Length);

            for (int i = 0; i < speeds.Length; i++) {
                float speed = speeds[i];
                speedTokens.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.##}x", speed));
                string perSpeedPath = ResolvePerSpeedOutputPath(req.OutputPath, speed, i, speeds.Length);
                string speedTag = $"{speed.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', '_')}x";

                FxExportResult singleRes = ExportSingleShowcaseReelMp4(req, validPlaylist, speed, speedTag, perSpeedPath);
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
                "Exported {0} Showcase Reel MP4 file(s) ({1} FX) at speeds [{2}] ({3} total frames) -> {4}",
                speeds.Length,
                validPlaylist.Count,
                string.Join(", ", speedTokens),
                combined.FrameCount,
                combined.PrimaryFilePath);
            return combined;
        }

        private static FxExportResult ExportSingleShowcaseReelMp4(
            FxShowcaseReelExportRequest req,
            List<IFxDefinition> validPlaylist,
            float playbackSpeed,
            string explicitSpeedTag,
            string outputPathOverride) {
            float speedVal = Mathf.Clamp(playbackSpeed, 0.05f, 10f);
            float fps = Mathf.Clamp(req.Fps, 0.25f, 60f);
            FxExportResolutionUtility.ResolveDimensions(
                req.Width,
                req.Height,
                fallbackResolution: 1920,
                req.AspectPreset,
                requireEven: true,
                maxDimension: 1920,
                out int width,
                out int height);

            float aspect = width / (float)Mathf.Max(1, height);
            uint seed = NormalizeSeed(req.Seed);
            float scale = Mathf.Clamp(req.Scale, 0.1f, 5.0f);
            bool showProgress = req.ShowProgressBar;
            int transitionFrames = req.TransitionSeconds > 0.01f
                ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Clamp(req.TransitionSeconds, 0.05f, 1.5f) * fps))
                : 0;

            string outPath;
            if (!string.IsNullOrWhiteSpace(outputPathOverride)) {
                outPath = PrepareOutputFilePath(outputPathOverride);
            } else {
                string baseDir = string.IsNullOrWhiteSpace(req.OutputDirectory)
                    ? GetDefaultExportsDirectory()
                    : Path.GetFullPath(req.OutputDirectory);
                string reelDir = Path.Combine(baseDir, "ShowcaseReel");
                string suffix = string.IsNullOrEmpty(explicitSpeedTag) ? string.Empty : $"_{explicitSpeedTag}";
                outPath = BuildTimestampedFilePath(
                    reelDir,
                    $"fxstudio_showcase_reel_{width}x{height}_{FormatFpsToken(fps)}fps{suffix}",
                    ".mp4");
            }

            string audioJsonPath = req.ExportAudioCuesJson
                ? Path.ChangeExtension(outPath, ".audio_cues.json")
                : string.Empty;

            RenderTexture sharedRt = null;
            Texture2D blendTex = null;
            Color32[] blendPixels = null;
            Color32[] prevTailPixels = null;
            var audioChunk = default(NativeArray<float>);
            int allocatedChunkFloats = 0;
            bool aborted = false;

            using (var rig = new IsoStagingRig()) {
                try {
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(width, height);
                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.SetAntiAliasingMode(req.AntiAliasing);
                    rig.SetDummyDistance(req.DummyDistanceOverride);
                    rig.SetFxFacingYaw(req.FxFacingYawDegrees);
                    rig.EnableShowcaseCameraDynamics = req.EnableShowcaseCameraDynamics;
                    rig.ApplyLightingPreset(req.Lighting);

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

                    var allMixedCues = new List<FxMixedAudioCue>(validPlaylist.Count * 2);
                    var snapshot = new FxFrameSnapshot();
                    int totalEncodedFrames = 0;
                    long globalFrameIndex = 0;
                    long totalAudioSampleCursor = 0;
                    float[] carryOverAudioTail = null;

                    using (MediaEncoder encoder = req.IncludeAudioTrack
                        ? new MediaEncoder(outPath, videoAttr, audioAttr)
                        : new MediaEncoder(outPath, videoAttr)) {
                        for (int idx = 0; idx < validPlaylist.Count && !aborted; idx++) {
                            IFxDefinition def = validPlaylist[idx];
                            FxMeta meta = def.Meta;

                            FxCompiledInstance compiled = rig.MountDefinition(def, seed, null, scale);
                            bool showTarget = req.ShowTargetAuto
                                ? IsoStagingRig.ShouldShowTargetForDefinition(meta.Category, compiled.Blueprint)
                                : req.ShowTargetFallback;
                            bool showCaster = req.ShowTargetAuto
                                ? rig.ActivePresentation.ShowCaster
                                : req.ShowCaster;
                            bool showTargetRing = req.ShowTargetAuto && rig.ActivePresentation.ShowTargetRing;
                            rig.SetStageVisibility(req.ShowFloor, showCaster, showTarget, showTargetRing);

                            float segDuration = ComputeMaxTimelineSeconds(def, compiled, req.EnableActPlayback);
                            int segFrames = Mathf.Max(1, Mathf.CeilToInt((segDuration / speedVal) * fps));
                            FxRigViewSettings segView = BuildShowcaseSegmentViewSettings(req, def, showTarget, showTargetRing);

                            if (idx > 0 && transitionFrames > 0 && prevTailPixels != null) {
                                int transAudioSampleStart = ComputeAudioSampleStart(globalFrameIndex, fps);
                                int transAudioSampleEnd = ComputeAudioSampleStart(globalFrameIndex + transitionFrames, fps);
                                int transAudioFrames = Mathf.Max(1, transAudioSampleEnd - transAudioSampleStart);
                                float[] transPcm = req.IncludeAudioTrack
                                    ? FxAudioCueMixer.RenderSegmentStereoPcm(
                                        segmentCues: null,
                                        segmentStartSec: 0f,
                                        totalSampleFrames: transAudioFrames,
                                        sampleRate: FxAudioCueMixer.DefaultSampleRate,
                                        carryOverAudioTail,
                                        out carryOverAudioTail)
                                    : null;

                                rig.EvaluateAtTime(0f, seed, req.EnableActPlayback, snapshot);
                                ApplyShowcaseSegmentCamera(rig, segView, aspect, segmentProgress01: 0f);
                                Color32[] nextHeadPixels;
                                Texture2D headTex = rig.RenderBeautyFromCurrentCamera(width, height, sharedRt);
                                try {
                                    nextHeadPixels = headTex.GetPixels32();
                                } finally {
                                    UnityEngine.Object.DestroyImmediate(headTex);
                                }

                                if (blendTex == null) {
                                    blendTex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
                                    blendPixels = new Color32[width * height];
                                }

                                int transPcmCursor = 0;
                                for (int b = 0; b < transitionFrames; b++) {
                                    if (showProgress &&
                                        EditorUtility.DisplayCancelableProgressBar(
                                            "FxStudio Export Showcase Reel MP4",
                                            $"Crossfade {idx}/{validPlaylist.Count - 1} -> {meta.Id}...",
                                            (idx + 0.05f) / validPlaylist.Count)) {
                                        aborted = true;
                                        break;
                                    }

                                    float u = (b + 1) / (float)(transitionFrames + 1);
                                    float smooth = u * u * (3f - 2f * u);
                                    BlendFrameBuffers(prevTailPixels, nextHeadPixels, blendPixels, smooth);
                                    blendTex.SetPixels32(blendPixels);
                                    blendTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

                                    if (!encoder.AddFrame(blendTex)) {
                                        throw new FxStudioBuildException($"MediaEncoder failed writing transition frame {b} before '{meta.Id}'.");
                                    }

                                    if (req.IncludeAudioTrack) {
                                        PushFrameAudioSamples(
                                            encoder,
                                            transPcm,
                                            ref transPcmCursor,
                                            globalFrameIndex,
                                            fps,
                                            ref totalAudioSampleCursor,
                                            ref audioChunk,
                                            ref allocatedChunkFloats);
                                    }

                                    totalEncodedFrames++;
                                    globalFrameIndex++;
                                }

                                if (aborted) {
                                    break;
                                }
                            }

                            float segmentStartSec = globalFrameIndex / fps;
                            List<FxMixedAudioCue> segCues = FxAudioCueMixer.ResolveCuesForBlueprint(
                                compiled.Blueprint,
                                meta,
                                idx,
                                segmentStartSec,
                                segDuration / speedVal,
                                speedVal);
                            allMixedCues.AddRange(segCues);

                            int segAudioSampleStart = ComputeAudioSampleStart(globalFrameIndex, fps);
                            int segAudioSampleEnd = ComputeAudioSampleStart(globalFrameIndex + segFrames, fps);
                            int segAudioFrames = Mathf.Max(1, segAudioSampleEnd - segAudioSampleStart);
                            float[] segPcm = req.IncludeAudioTrack
                                ? FxAudioCueMixer.RenderSegmentStereoPcm(
                                    segCues,
                                    segmentStartSec,
                                    segAudioFrames,
                                    FxAudioCueMixer.DefaultSampleRate,
                                    carryOverAudioTail,
                                    out carryOverAudioTail)
                                : null;

                            int segPcmCursor = 0;
                            for (int i = 0; i < segFrames; i++) {
                                float t = Mathf.Min(segDuration, (i * speedVal) / fps);
                                float frac = segFrames > 1 ? i / (float)(segFrames - 1) : 0f;

                                if (showProgress &&
                                    EditorUtility.DisplayCancelableProgressBar(
                                        "FxStudio Export Showcase Reel MP4",
                                        $"[{idx + 1}/{validPlaylist.Count}] {meta.DisplayName} ({speedVal:0.##}x, {t:0.00}s / {segDuration:0.00}s)...",
                                        (idx + (i + 1) / (float)segFrames) / validPlaylist.Count)) {
                                    aborted = true;
                                    break;
                                }

                                rig.EvaluateAtTime(t, seed, req.EnableActPlayback, snapshot);
                                ApplyShowcaseSegmentCamera(rig, segView, aspect, frac);

                                Texture2D frameTex = rig.RenderBeautyFromCurrentCamera(width, height, sharedRt);
                                try {
                                    if (i == segFrames - 1) {
                                        prevTailPixels = frameTex.GetPixels32();
                                    }

                                    if (req.ShowLowerThirdLabel) {
                                        float fadeAlpha = ComputeLowerThirdEnvelope(t, segDuration);
                                        if (fadeAlpha > 0.02f) {
                                            OverlayShowcaseLowerThird(frameTex, idx, validPlaylist.Count, meta, fadeAlpha);
                                        }
                                    }

                                    if (!encoder.AddFrame(frameTex)) {
                                        throw new FxStudioBuildException($"MediaEncoder failed writing frame {i} for '{meta.Id}'.");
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

                                    totalEncodedFrames++;
                                    globalFrameIndex++;
                                } finally {
                                    UnityEngine.Object.DestroyImmediate(frameTex);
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
                            Summary = "Showcase Reel MP4 export cancelled by user."
                        };
                    }

                    float reelDurationSec = totalEncodedFrames / fps;
                    if (req.ExportAudioCuesJson && !string.IsNullOrEmpty(audioJsonPath)) {
                        FxAudioCueMixer.WriteAudioCuesJson(
                            audioJsonPath,
                            allMixedCues,
                            reelDurationSec,
                            FxAudioCueMixer.DefaultSampleRate,
                            Mathf.Max(1, Mathf.RoundToInt(fps)));
                    }

                    var result = new FxExportResult {
                        Success = true,
                        PrimaryFilePath = outPath,
                        Width = width,
                        Height = height,
                        FrameCount = totalEncodedFrames,
                        Summary = string.Format(
                            CultureInfo.InvariantCulture,
                            "Exported Showcase Reel MP4 ({0} FX, {1}x{2} @ {3:0.##}fps, {4:0.##}x, {5:0.00}s, {6} frames, Audio={7}, Cues={8}) -> {9}",
                            validPlaylist.Count,
                            width,
                            height,
                            fps,
                            speedVal,
                            reelDurationSec,
                            totalEncodedFrames,
                            req.IncludeAudioTrack ? "48kHz Stereo" : "None",
                            allMixedCues.Count,
                            outPath)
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

                    if (blendTex != null) {
                        UnityEngine.Object.DestroyImmediate(blendTex);
                    }

                    if (sharedRt != null) {
                        sharedRt.Release();
                        UnityEngine.Object.DestroyImmediate(sharedRt);
                    }
                }
            }
        }

        private static List<IFxDefinition> FilterValidPlaylist(IFxDefinition[] playlist) {
            var list = new List<IFxDefinition>(playlist != null ? playlist.Length : 0);
            if (playlist == null) {
                return list;
            }

            for (int i = 0; i < playlist.Length; i++) {
                if (playlist[i] != null) {
                    list.Add(playlist[i]);
                }
            }

            return list;
        }

        private static FxRigViewSettings BuildShowcaseSegmentViewSettings(
            FxShowcaseReelExportRequest req,
            IFxDefinition def,
            bool showTarget,
            bool showTargetRing = false) {
            return new FxRigViewSettings {
                Definition = def,
                Scale = Mathf.Clamp(req.Scale, 0.1f, 5.0f),
                Seed = NormalizeSeed(req.Seed),
                Perspective = StagePerspective.TopDownIso,
                DirectionMode = req.DirectionMode == FxExportDirectionMode.Isometric4Corners ||
                                req.DirectionMode == FxExportDirectionMode.EWNS
                    ? FxExportDirectionMode.TopDownIso
                    : req.DirectionMode,
                UseCustomOrbit = req.DirectionMode == FxExportDirectionMode.CustomOrbit,
                OrbitPitchDegrees = req.OrbitPitchDegrees,
                OrbitYawDegrees = req.OrbitYawDegrees,
                CameraDistance = req.AutoFrameBounds ? 0f : 8.0f,
                FovOverride = req.FovOverride,
                FramingMode = req.AutoFrameBounds ? FxCameraFramingMode.AutoFitBounds : FxCameraFramingMode.FixedDistance,
                FxFacingYawDegrees = req.FxFacingYawDegrees,
                DummyDistanceOverride = req.DummyDistanceOverride,
                AntiAliasing = req.AntiAliasing,
                Lighting = req.Lighting,
                ShowFloor = req.ShowFloor,
                ShowCaster = req.ShowCaster,
                ShowTarget = showTarget,
                ShowTargetRing = showTargetRing,
                AutoStageDummiesFromMeta = req.ShowTargetAuto,
                EnableActPlayback = req.EnableActPlayback,
                EnableShowcaseCameraDynamics = req.EnableShowcaseCameraDynamics
            };
        }

        private static void ApplyShowcaseSegmentCamera(
            IsoStagingRig rig,
            FxRigViewSettings view,
            float aspect,
            float segmentProgress01) {
            bool useAutoFrame = ShouldUseAutoFrame(view);
            Vector3 shake = view.EnableActPlayback && rig.ActRig != null
                ? rig.ActRig.CurrentCameraShakeOffset
                : Vector3.zero;

            if (view.DirectionMode == FxExportDirectionMode.Turntable360) {
                float pitch = view.UseCustomOrbit ? view.OrbitPitchDegrees : rig.Profile.TopDownIsoPitchDegrees;
                float baseYaw = view.UseCustomOrbit ? view.OrbitYawDegrees : rig.Profile.TopDownIsoYawDegrees;
                rig.SetCameraCustomAngles(
                    pitch,
                    baseYaw + segmentProgress01 * 360f,
                    view.CameraDistance,
                    shake,
                    aspect,
                    useAutoFrame: useAutoFrame,
                    allowShowcaseDynamics: view.EnableShowcaseCameraDynamics);
            } else if (view.UseCustomOrbit) {
                rig.SetCameraCustomAngles(
                    view.OrbitPitchDegrees,
                    view.OrbitYawDegrees,
                    view.CameraDistance,
                    shake,
                    aspect,
                    useAutoFrame: useAutoFrame,
                    allowShowcaseDynamics: view.EnableShowcaseCameraDynamics);
            } else {
                rig.SetCameraPerspective(
                    StagePerspective.TopDownIso,
                    view.CameraDistance,
                    shake,
                    aspect,
                    useAutoFrame: useAutoFrame,
                    allowShowcaseDynamics: view.EnableShowcaseCameraDynamics);
            }
        }

        private static int ComputeAudioSampleStart(long globalFrameIndex, float fps) {
            return (int)Math.Round(globalFrameIndex * (double)FxAudioCueMixer.DefaultSampleRate / Math.Max(0.1, fps));
        }

        private static void PushFrameAudioSamples(
            MediaEncoder encoder,
            float[] pcmBuffer,
            ref int pcmCursorFloats,
            long globalFrameIndex,
            float fps,
            ref long totalAudioSampleCursor,
            ref NativeArray<float> reusableChunk,
            ref int allocatedChunkFloats) {
            long targetEndSamples = (long)Math.Round((globalFrameIndex + 1L) * (double)FxAudioCueMixer.DefaultSampleRate / Math.Max(0.1, fps));
            int sampleFramesForFrame = Mathf.Max(1, (int)(targetEndSamples - totalAudioSampleCursor));
            int floatCount = sampleFramesForFrame * FxAudioCueMixer.ChannelCount;

            if (!reusableChunk.IsCreated || allocatedChunkFloats != floatCount) {
                if (reusableChunk.IsCreated) {
                    reusableChunk.Dispose();
                }

                reusableChunk = new NativeArray<float>(floatCount, Allocator.Persistent);
                allocatedChunkFloats = floatCount;
            }

            if (pcmBuffer != null && pcmCursorFloats < pcmBuffer.Length) {
                int avail = Mathf.Min(floatCount, pcmBuffer.Length - pcmCursorFloats);
                NativeArray<float>.Copy(pcmBuffer, pcmCursorFloats, reusableChunk, 0, avail);
                for (int k = avail; k < floatCount; k++) {
                    reusableChunk[k] = 0f;
                }

                pcmCursorFloats += avail;
            } else {
                for (int k = 0; k < floatCount; k++) {
                    reusableChunk[k] = 0f;
                }
            }

            if (!encoder.AddSamples(reusableChunk)) {
                throw new FxStudioBuildException($"MediaEncoder failed writing {sampleFramesForFrame} stereo audio samples at frame {globalFrameIndex}.");
            }

            totalAudioSampleCursor += sampleFramesForFrame;
        }

        private static void BlendFrameBuffers(Color32[] from, Color32[] to, Color32[] dst, float t) {
            int len = Mathf.Min(dst.Length, Mathf.Min(from.Length, to.Length));
            int tFixed = Mathf.Clamp(Mathf.RoundToInt(t * 256f), 0, 256);
            int invFixed = 256 - tFixed;
            for (int i = 0; i < len; i++) {
                Color32 a = from[i];
                Color32 b = to[i];
                dst[i] = new Color32(
                    (byte)((a.r * invFixed + b.r * tFixed) >> 8),
                    (byte)((a.g * invFixed + b.g * tFixed) >> 8),
                    (byte)((a.b * invFixed + b.b * tFixed) >> 8),
                    255);
            }
        }

        private static float ComputeLowerThirdEnvelope(float t, float duration) {
            float fadeIn = Mathf.Clamp01(t / 0.22f);
            float fadeOut = duration > 0.30f ? Mathf.Clamp01((duration - t) / 0.22f) : 1f;
            return Mathf.Min(fadeIn, fadeOut);
        }

        private static void OverlayShowcaseLowerThird(
            Texture2D tex,
            int segmentIndex,
            int segmentCount,
            FxMeta meta,
            float alphaEnvelope) {
            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();

            int scale = w >= 1280 ? 2 : 1;
            string indexTag = string.Format(CultureInfo.InvariantCulture, "{0:00}/{1:00}", segmentIndex + 1, segmentCount);
            string title = string.IsNullOrWhiteSpace(meta.DisplayName) ? meta.Id : meta.DisplayName;
            string line = $"{indexTag}  |  {title.ToUpperInvariant()}";

            int textW = FxBitmapFont.MeasureTextWidth(line, scale);
            int textH = FxBitmapFont.MeasureTextHeight(line, scale);
            int padX = 10 * scale;
            int padY = 5 * scale;
            int margin = w >= 1280 ? 28 : 14;
            int boxW = textW + padX * 2;
            int boxH = textH + padY * 2;
            int boxX = margin;
            int boxY = Mathf.Max(margin, h - boxH - margin);

            Color32 bg = ShowcaseLowerThirdBgColor;
            bg.a = (byte)Mathf.RoundToInt(bg.a * alphaEnvelope);
            Color32 accent = ShowcaseLowerThirdAccentColor;
            accent.a = (byte)Mathf.RoundToInt(accent.a * alphaEnvelope);
            Color32 textCol = ShowcaseLowerThirdTextColor;
            textCol.a = (byte)Mathf.RoundToInt(textCol.a * alphaEnvelope);

            FxBitmapFont.FillRect(pixels, w, h, boxX, boxY, boxW, boxH, bg, alphaBlend: true);
            FxBitmapFont.FillRect(pixels, w, h, boxX, boxY, Mathf.Max(3, 2 * scale), boxH, accent, alphaBlend: true);
            FxBitmapFont.DrawText(pixels, w, h, boxX + padX, boxY + padY, line, textCol, scale);

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }
    }
}
