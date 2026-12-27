using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Mcp;
using FxStudio.Editor.Staging;
using UnityEngine;

namespace FxStudio.Editor.Export {
    public static partial class FxEditorExportService {
        public static FxExportResult ExportDebugForModel(FxDebugModelExportRequest req) {
            if (req == null || req.View == null || req.View.Definition == null) {
                throw new FxStudioBuildException("FxDebugModelExportRequest requires a valid IFxDefinition.");
            }

            if (float.IsNaN(req.Fps) || float.IsInfinity(req.Fps) || req.Fps <= 0f) {
                throw new FxStudioBuildException($"FxDebugModelExportRequest Fps must be finite and > 0, got {req.Fps}.");
            }

            IFxDefinition def = req.View.Definition;
            FxMeta meta = def.Meta;
            float clampedFps = req.EnforceLowFps
                ? Mathf.Clamp(req.Fps, 0.1f, 1.0f)
                : Mathf.Clamp(req.Fps, 0.1f, 60f);

            int tileSize = Mathf.Clamp(req.TileSize > 0 ? req.TileSize : 768, 512, 1024);
            int maxTiles = Mathf.Clamp(req.MaxTiles > 0 ? req.MaxTiles : 36, 1, 64);
            string outDir = GetDefinitionExportDirectory(req.OutputDirectory, meta.Id);

            var combined = new FxExportResult {
                Success = true
            };

            if (req.PrioritizeHighResSheet) {
                string sheetPath = BuildTimestampedFilePath(
                    outDir,
                    $"{SanitizeFileToken(meta.Id)}_debug_sheet_{tileSize}px_{FormatFpsToken(clampedFps)}fps",
                    ".png");

                FxExportResult sheetRes = ExportContactSheetPng(new FxContactSheetExportRequest {
                    View = req.View,
                    SampleByFps = true,
                    NormalizedMilestones = null,
                    Columns = req.Columns,
                    TileSize = tileSize,
                    AspectPreset = req.AspectPreset,
                    Fps = clampedFps,
                    MaxTiles = maxTiles,
                    IncludeDebugOverlays = req.IncludeDebugOverlays,
                    OutputPath = sheetPath,
                    OutputDirectory = req.OutputDirectory
                });

                combined.PrimaryFilePath = sheetRes.PrimaryFilePath;
                combined.Width = sheetRes.Width;
                combined.Height = sheetRes.Height;
                combined.FrameCount += sheetRes.FrameCount;
                combined.GeneratedFiles.AddRange(sheetRes.GeneratedFiles);
            }

            if (req.IncludeDiagnosticQuad) {
                string quadPath = ExportPeakDiagnosticQuadSheet(
                    req.View,
                    tileSize,
                    outDir,
                    out int quadWidth,
                    out int quadHeight);
                if (string.IsNullOrEmpty(combined.PrimaryFilePath)) {
                    combined.PrimaryFilePath = quadPath;
                    combined.Width = quadWidth;
                    combined.Height = quadHeight;
                }

                combined.GeneratedFiles.Add(quadPath);
                combined.FrameCount += 4;
            }

            if (req.IncludeTelemetryJson) {
                FxExportResult jsonRes = ExportAuditAndTelemetryJson(
                    def,
                    req.View.Seed,
                    req.OutputDirectory);
                if (string.IsNullOrEmpty(combined.PrimaryFilePath)) {
                    combined.PrimaryFilePath = jsonRes.PrimaryFilePath;
                }

                combined.GeneratedFiles.AddRange(jsonRes.GeneratedFiles);
            }

            if (req.IncludeLowFpsVideo || !req.PrioritizeHighResSheet) {
                float videoFps = Mathf.Clamp(clampedFps, 0.25f, 1.0f);
                FxExportResult videoRes = ExportComparisonMp4(new FxVideoExportRequest {
                    View = req.View,
                    Fps = videoFps,
                    Speeds = req.Speeds,
                    Resolution = Mathf.Clamp(tileSize, 512, 1024),
                    AspectPreset = req.AspectPreset,
                    VideoMode = FxVideoExportMode.DebugComparison,
                    IncludeRealtimePass = true,
                    IncludeHalfSpeedDebugPass = false,
                    IncludeDebugBounds = true,
                    IncludeDebugTrackBoxes = true,
                    IncludeDebugOverdraw = true,
                    IncludeAudioTrack = false,
                    ExportAudioCuesJson = false,
                    ShowProgressBar = req.ShowProgressBar,
                    OutputDirectory = req.OutputDirectory
                });

                if (!videoRes.Success) {
                    return videoRes;
                }

                if (string.IsNullOrEmpty(combined.PrimaryFilePath)) {
                    combined.PrimaryFilePath = videoRes.PrimaryFilePath;
                    combined.Width = videoRes.Width;
                    combined.Height = videoRes.Height;
                }

                combined.FrameCount += videoRes.FrameCount;
                combined.GeneratedFiles.AddRange(videoRes.GeneratedFiles);
            }

            combined.Summary = string.Format(
                CultureInfo.InvariantCulture,
                "Exported Model Debug Bundle ({0} file(s), {1:0.##}fps, Tile={2}px, Sheet={3}x{4}, Quad={5}, JSON={6}, Video={7}) -> {8}",
                combined.GeneratedFiles.Count,
                clampedFps,
                tileSize,
                combined.Width,
                combined.Height,
                req.IncludeDiagnosticQuad,
                req.IncludeTelemetryJson,
                req.IncludeLowFpsVideo,
                combined.PrimaryFilePath);
            return combined;
        }

        private static string ExportPeakDiagnosticQuadSheet(
            FxRigViewSettings view,
            int tileSize,
            string outDir,
            out int stitchedWidth,
            out int stitchedHeight) {
            IFxDefinition def = view.Definition;
            FxMeta meta = def.Meta;
            uint seed = NormalizeSeed(view.Seed);
            int quadTile = Mathf.Clamp(tileSize, 512, 896);

            var modes = new[] {
                FxExportImageMode.Beauty,
                FxExportImageMode.TrackAttribution,
                FxExportImageMode.BoundsWireframe,
                FxExportImageMode.OverdrawHeatmap
            };
            string[] titles = {
                "1. BEAUTY",
                "2. TRACK ATTRIBUTION",
                "3. BOUNDS WIREFRAME",
                "4. OVERDRAW HEATMAP"
            };

            var tiles = new List<ContactTile>(4);
            var backdrops = new List<Texture2D>(4);
            Texture2D stitched = null;

            using (var rig = new IsoStagingRig()) {
                try {
                    FxCompiledInstance compiled = MountAndConfigureRig(rig, view);
                    float peakTime = ResolveRepresentativeDebugTime(def, compiled);
                    var snapshot = new FxFrameSnapshot();
                    rig.EvaluateAtTime(peakTime, seed, view.EnableActPlayback, snapshot);
                    ApplyViewCamera(rig, view, aspectRatio: 1f);

                    for (int i = 0; i < modes.Length; i++) {
                        Texture2D tex = RenderFrameByMode(
                            rig,
                            view,
                            compiled,
                            snapshot,
                            peakTime,
                            fps: 1f,
                            quadTile,
                            quadTile,
                            modes[i],
                            out Texture2D backdropTex,
                            cleanOutput: modes[i] == FxExportImageMode.Beauty);
                        if (backdropTex != null) {
                            backdrops.Add(backdropTex);
                        }

                        tiles.Add(new ContactTile {
                            Texture = tex,
                            Title = titles[i],
                            Subtitle = string.Format(
                                CultureInfo.InvariantCulture,
                                "t={0:0.00}s | P={1}",
                                peakTime,
                                snapshot.AliveParticleCount)
                        });
                    }

                    string headerTitle = $"{meta.Id}  HIGH-RES DIAGNOSTIC QUAD";
                    string headerSub = string.Format(
                        CultureInfo.InvariantCulture,
                        "Tile={0}x{0} | Tier={1} | Anchor={2} | HintR={3:0.0}m | Seed={4}",
                        quadTile,
                        meta.BudgetTier,
                        meta.AnchorMode,
                        meta.BoundsHintRadius,
                        seed);

                    stitched = ContactSheetStitcher.StitchGrid(tiles, columns: 2, headerTitle, headerSub);
                    stitchedWidth = stitched.width;
                    stitchedHeight = stitched.height;
                    string outPath = BuildTimestampedFilePath(
                        outDir,
                        $"{SanitizeFileToken(meta.Id)}_debug_diag_quad_{quadTile}px",
                        ".png");
                    File.WriteAllBytes(outPath, stitched.EncodeToPNG());
                    return outPath;
                } finally {
                    for (int i = 0; i < backdrops.Count; i++) {
                        if (backdrops[i] != null) {
                            UnityEngine.Object.DestroyImmediate(backdrops[i]);
                        }
                    }

                    for (int i = 0; i < tiles.Count; i++) {
                        if (tiles[i].Texture != null) {
                            UnityEngine.Object.DestroyImmediate(tiles[i].Texture);
                        }
                    }

                    if (stitched != null) {
                        UnityEngine.Object.DestroyImmediate(stitched);
                    }
                }
            }
        }

        private static float ResolveRepresentativeDebugTime(IFxDefinition def, FxCompiledInstance compiled) {
            if (compiled != null && compiled.Blueprint.ActCues.Count > 0 && compiled.Blueprint.ActCues[0].HitTimestamp > 0.01f) {
                return compiled.Blueprint.ActCues[0].HitTimestamp;
            }

            float total = ComputeMaxTimelineSeconds(def, compiled, enableActPlayback: true);
            return Mathf.Clamp(total * 0.35f, 0.02f, total);
        }
    }
}
