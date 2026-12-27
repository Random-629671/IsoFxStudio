using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Staging;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        private const int MaxCachedRenders = 120;
        private static int s_renderSequence;

        public static string GetProjectRootDirectory() {
            return Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        }

        public static string GetRendersDirectory() {
            string custom = Environment.GetEnvironmentVariable("ISOFX_RENDER_DIR");
            string dir = !string.IsNullOrWhiteSpace(custom)
                ? Path.GetFullPath(custom)
                : Path.Combine(GetProjectRootDirectory(), ".isofx", "renders");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static IFxDefinition ResolveDefinitionOrThrow(string fxId) {
            if (string.IsNullOrWhiteSpace(fxId)) {
                throw new FxStudioBuildException("fxId cannot be null or empty.");
            }

            IFxDefinition def = FxAuditorRunner.FindDefinitionById(fxId);
            if (def != null) {
                return def;
            }

            List<IFxDefinition> all = FxAuditorRunner.DiscoverAllDefinitions();
            string available = all.Count > 0
                ? string.Join(", ", all.Select(d => d.Meta.Id))
                : "<none>";
            throw new FxStudioBuildException(
                $"FX definition '{fxId}' was not found. Available FX IDs: {available}.");
        }

        public static CaptureOutput CaptureAll(CaptureAllRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureAllRequest cannot be null.");
            }

            ValidateCameraDistance(req.Distance, req.AutoFrameBounds);
            ValidateFps(req.Fps);

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            CapturePerspectiveGroup persp = ParsePerspective(req.Perspective, CapturePerspectiveGroup.EWNS);
            StageLightingPreset lighting = ParseLighting(req.Lighting);
            float fps = Mathf.Clamp(req.Fps, 0.05f, 120f);
            int tileSize = Mathf.Clamp(req.TileSize, 192, 1024);
            float dist = req.Distance;
            bool autoFrame = req.AutoFrameBounds;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            FxAuditProfile auditProfile = req.AuditProfile;
            bool anomaliesSuppressed = FxAuditPreferences.AreOptionalAnomaliesSuppressed(auditProfile);

            if (req.Frames != null) {
                for (int i = 0; i < req.Frames.Length; i++) {
                    if (req.Frames[i] < 0) {
                        throw new FxStudioBuildException(
                            $"CaptureAll frame index at position {i} must be non-negative, got {req.Frames[i]}.");
                    }
                }
            }

            var tiles = new List<ContactTile>(16);
            var telemetryAcc = new TrackTelemetryAccumulator();
            RenderTexture sharedRt = null;
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    rig.SetCameraFovOverride(req.FovOverride);
                    rig.ApplyLightingPreset(lighting);
                    FxCompiledInstance compiled = rig.MountDefinition(definition, seed, paletteOverride: null, scale: 1f);
                    int[] frames = ResolveFramesForCaptureAll(req.Frames, definition, compiled.Blueprint, persp, fps);
                    PreviewPresentation pres = rig.ActivePresentation;
                    rig.SetStageVisibility(
                        req.ShowStage,
                        req.ShowStage && pres.ShowCaster,
                        req.ShowStage && pres.ShowTarget,
                        req.ShowStage && pres.ShowTargetRing);
                    sharedRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);

                    int columns;
                    if (persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) {
                        columns = 4;
                        float pitch = rig.Profile.TopDownIsoPitchDegrees;
                        for (int f = 0; f < frames.Length; f++) {
                            int frame = frames[f];
                            float t = frame / fps;
                            rig.EvaluateAtTime(t, seed, enableActPlayback: true);

                            if (persp == CapturePerspectiveGroup.EWNS) {
                                StagePerspective[] dirs = {
                                    StagePerspective.EWNS_East,
                                    StagePerspective.EWNS_West,
                                    StagePerspective.EWNS_North,
                                    StagePerspective.EWNS_South
                                };
                                string[] dirLabels = { "EAST (+X)", "WEST (-X)", "NORTH (+Z)", "SOUTH (-Z)" };
                                for (int d = 0; d < dirs.Length; d++) {
                                    rig.SetCameraPerspective(dirs[d], dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                                    if (d == 0) {
                                        telemetryAcc.RecordSample(rig, frame, rig.StageCamera);
                                    }

                                    Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                                    tiles.Add(new ContactTile {
                                        Texture = tex,
                                        Title = dirLabels[d],
                                        Subtitle = string.Format(CultureInfo.InvariantCulture, "F{0} | {1:0.00}s", frame, t)
                                    });
                                }
                            } else {
                                float[] yaws = { 45f, 135f, 225f, 315f };
                                string[] cornerLabels = { "ISO NE (45)", "ISO SE (135)", "ISO SW (225)", "ISO NW (315)" };
                                for (int c = 0; c < yaws.Length; c++) {
                                    Texture2D tex = rig.RenderBeautyCustomAnglesToTexture(
                                        tileSize,
                                        tileSize,
                                        pitch,
                                        yaws[c],
                                        dist,
                                        includeActShake: true,
                                        sharedRt,
                                        useAutoFrame: autoFrame);
                                    if (c == 0) {
                                        telemetryAcc.RecordSample(rig, frame, rig.StageCamera);
                                    }

                                    tiles.Add(new ContactTile {
                                        Texture = tex,
                                        Title = cornerLabels[c],
                                        Subtitle = string.Format(CultureInfo.InvariantCulture, "F{0} | {1:0.00}s", frame, t)
                                    });
                                }
                            }
                        }

                        if (frames.Length == 1) {
                            columns = 2;
                        }
                    } else {
                        StagePerspective singlePersp = ToStagePerspective(persp);
                        columns = frames.Length <= 4 ? 2 : 4;
                        for (int f = 0; f < frames.Length; f++) {
                            int frame = frames[f];
                            float t = frame / fps;
                            rig.EvaluateAtTime(t, seed, enableActPlayback: true);
                            rig.SetCameraPerspective(singlePersp, dist, rig.ActRig.CurrentCameraShakeOffset, aspectRatio: 1f, useAutoFrame: autoFrame);
                            telemetryAcc.RecordSample(rig, frame, rig.StageCamera);
                            Texture2D tex = rig.RenderBeautyFromCurrentCamera(tileSize, tileSize, sharedRt);
                            tiles.Add(new ContactTile {
                                Texture = tex,
                                Title = string.Format(CultureInfo.InvariantCulture, "FRAME {0}", frame),
                                Subtitle = string.Format(CultureInfo.InvariantCulture, "t={0:0.00}s | {1}", t, persp)
                            });
                        }
                    }

                    float appliedDist = rig.LastAppliedCameraDistance;
                    string headerTitle = $"{meta.Id}  [{persp}]  Light={lighting}";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Cat={0} | Dur={1:0.00}s | Loop={2} | Dist={3:0.0}m{4} | Seed={5} | Grid=1m",
                        meta.Category,
                        meta.Duration,
                        meta.IsLooping,
                        appliedDist,
                        autoFrame ? " (Auto)" : string.Empty,
                        seed);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                    string outPath = SavePngToRenders(stitched, meta.Id, $"all_{persp}");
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
                        Action = "captureAll",
                        FxId = meta.Id,
                        FilePath = outPath,
                        McpPreviewPath = previewPath,
                        McpPreviewMimeType = previewMime,
                        Width = stitched.width,
                        Height = stitched.height,
                        Perspective = persp.ToString(),
                        DiagnosticMode = "Beauty",
                        Lighting = lighting.ToString(),
                        Seed = seed,
                        Duration = meta.Duration,
                        FrameCount = tiles.Count,
                        ExtraMetadata = {
                            { "frames", new List<object>(frames.Select(x => (object)x)) },
                            { "fps", fps },
                            { "tileCount", tiles.Count },
                            { "showStage", req.ShowStage },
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

        internal static List<object> CollectLifecycleJsonForMountedRig(
            IsoStagingRig rig,
            IFxDefinition definition,
            uint seed,
            bool measurePerTrackSaturation = true,
            FxAuditProfile auditProfile = FxAuditProfile.Strict) {
            IsoFxSimAuditor.CollectTrackLifecyclesForMountedRig(
                rig,
                definition,
                seed,
                measurePerTrackSaturation,
                auditProfile,
                out List<FxTrackLifecycleSummary> lifecycles);
            return SerializeLifecycleList(lifecycles);
        }

        internal static List<object> SerializeLifecycleList(IReadOnlyList<FxTrackLifecycleSummary> lifecycles) {
            if (lifecycles == null) {
                return new List<object>(0);
            }

            var list = new List<object>(lifecycles.Count);
            for (int i = 0; i < lifecycles.Count; i++) {
                list.Add(FxJson.SerializeLifecycleSummary(lifecycles[i]));
            }

            return list;
        }

        private static string SavePngToRenders(Texture2D texture, string fxId, string tag) {
            string rendersDir = GetRendersDirectory();
            string safeFx = SanitizeFileToken(fxId);
            string safeTag = SanitizeFileToken(tag);
            string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            int seq = Interlocked.Increment(ref s_renderSequence) & 0xFFFF;
            string fileName = $"{safeFx}_{safeTag}_{timestamp}_{seq:X4}.png";
            string fullPath = Path.Combine(rendersDir, fileName);

            byte[] pngBytes = texture.EncodeToPNG();
            File.WriteAllBytes(fullPath, pngBytes);
            PruneOldRenders(rendersDir);
            return fullPath;
        }

        internal static void PrepareMcpPreviewImage(
            Texture2D sourceTex,
            string fullPngPath,
            out string previewPath,
            out string previewMime) {
            previewPath = fullPngPath ?? string.Empty;
            previewMime = "image/png";
            if (sourceTex == null || string.IsNullOrWhiteSpace(fullPngPath) || !File.Exists(fullPngPath)) {
                return;
            }

            const int maxPreviewDim = 1280;
            const long maxPreviewBytes = 180_000L;
            var fi = new FileInfo(fullPngPath);
            if (fi.Length <= maxPreviewBytes && sourceTex.width <= maxPreviewDim && sourceTex.height <= maxPreviewDim) {
                return;
            }

            int srcW = Mathf.Max(1, sourceTex.width);
            int srcH = Mathf.Max(1, sourceTex.height);
            float scale = Mathf.Min(1f, maxPreviewDim / (float)Mathf.Max(srcW, srcH));
            int dstW = Mathf.Max(64, Mathf.RoundToInt(srcW * scale));
            int dstH = Mathf.Max(64, Mathf.RoundToInt(srcH * scale));

            RenderTexture tmpRt = RenderTexture.GetTemporary(dstW, dstH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D tmpTex = null;
            RenderTexture prevActive = RenderTexture.active;
            try {
                Graphics.Blit(sourceTex, tmpRt);
                RenderTexture.active = tmpRt;
                tmpTex = new Texture2D(dstW, dstH, TextureFormat.RGB24, mipChain: false, linear: false);
                tmpTex.ReadPixels(new Rect(0, 0, dstW, dstH), 0, 0);
                tmpTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

                string dir = Path.GetDirectoryName(fullPngPath) ?? GetRendersDirectory();
                string stem = Path.GetFileNameWithoutExtension(fullPngPath);
                string jpgPath = Path.Combine(dir, $"{stem}_mcp.jpg");
                File.WriteAllBytes(jpgPath, tmpTex.EncodeToJPG(80));
                previewPath = jpgPath;
                previewMime = "image/jpeg";
            } finally {
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(tmpRt);
                if (tmpTex != null) {
                    UnityEngine.Object.DestroyImmediate(tmpTex);
                }
            }
        }

        internal static void PrepareMcpPreviewFromFile(
            string fullPngPath,
            out string previewPath,
            out string previewMime) {
            previewPath = fullPngPath ?? string.Empty;
            previewMime = "image/png";
            if (string.IsNullOrWhiteSpace(fullPngPath) || !File.Exists(fullPngPath)) {
                return;
            }

            const long maxPreviewBytes = 180_000L;
            var fi = new FileInfo(fullPngPath);
            if (fi.Length <= maxPreviewBytes) {
                return;
            }

            var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                byte[] bytes = File.ReadAllBytes(fullPngPath);
                if (!ImageConversion.LoadImage(loaded, bytes, markNonReadable: false)) {
                    return;
                }

                PrepareMcpPreviewImage(loaded, fullPngPath, out previewPath, out previewMime);
            } finally {
                UnityEngine.Object.DestroyImmediate(loaded);
            }
        }

        private static void PruneOldRenders(string rendersDir) {
            try {
                var dirInfo = new DirectoryInfo(rendersDir);
                PrunePattern(dirInfo.GetFiles("*.png"), MaxCachedRenders);
                PrunePattern(dirInfo.GetFiles("*_mcp.jpg"), MaxCachedRenders);
            } catch (IOException) {
                // Non-fatal cleanup race; ignore locked files during concurrent reads.
            } catch (UnauthorizedAccessException) {
                // Non-fatal cleanup race; ignore protected files during concurrent reads.
            }
        }

        private static void PrunePattern(FileInfo[] files, int maxKeep) {
            if (files == null || files.Length <= maxKeep) {
                return;
            }

            Array.Sort(files, (a, b) => a.CreationTimeUtc.CompareTo(b.CreationTimeUtc));
            int toDelete = files.Length - maxKeep;
            for (int i = 0; i < toDelete; i++) {
                files[i].Delete();
            }
        }

        private static void DisposeTileTextures(List<ContactTile> tiles) {
            for (int i = 0; i < tiles.Count; i++) {
                if (tiles[i].Texture != null) {
                    UnityEngine.Object.DestroyImmediate(tiles[i].Texture);
                }
            }

            tiles.Clear();
        }
    }
}
