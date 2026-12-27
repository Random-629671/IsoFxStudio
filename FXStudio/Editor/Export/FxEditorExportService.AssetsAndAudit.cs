using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Mcp;
using FxStudio.Editor.Staging;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Export {
    public static partial class FxEditorExportService {
        public static FxExportResult ExportCustomShape2DPng(
            IFxDefinition definition,
            string shapeName,
            uint seed = 1234u,
            string outputDirectory = null,
            bool includeDiagnosticSheet = true) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            if (string.IsNullOrWhiteSpace(shapeName)) {
                throw new FxStudioBuildException("Shape2D name cannot be null or empty.");
            }

            uint safeSeed = NormalizeSeed(seed);
            var ctx = new FxContext(safeSeed, definition.DefaultPalette, scale: 1f, isPreview: true);
            FxBlueprint bp = FxBlueprintCompiler.BuildBlueprint(definition, ctx);

            CustomShape2DSpec spec = null;
            for (int i = 0; i < bp.CustomShapes2D.Count; i++) {
                if (string.Equals(bp.CustomShapes2D[i].Name, shapeName, StringComparison.Ordinal)) {
                    spec = bp.CustomShapes2D[i];
                    break;
                }
            }

            if (spec == null) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{shapeName}' was not found on FX '{definition.Meta.Id}'.");
            }

            string outDir = GetDefinitionExportDirectory(outputDirectory, definition.Meta.Id);
            string safeShape = SanitizeFileToken(spec.Name);
            ShapeTextureHandle handle = default;
            var result = new FxExportResult();

            try {
                handle = FxShapeCache.Acquire2D(spec);
                string rawPath = BuildTimestampedFilePath(outDir, $"shape2d_{safeShape}", ".png");
                File.WriteAllBytes(rawPath, handle.Texture.EncodeToPNG());
                result.PrimaryFilePath = rawPath;
                result.GeneratedFiles.Add(rawPath);

                string metaPath = Path.ChangeExtension(rawPath, ".json");
                var metaJson = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "fxId", definition.Meta.Id },
                    { "shapeName", spec.Name },
                    { "resolution", spec.Resolution },
                    { "gridCols", spec.GridCols },
                    { "gridRows", spec.GridRows },
                    { "isFlipbook", spec.IsFlipbook },
                    { "atlasWidth", handle.Metrics.Width },
                    { "atlasHeight", handle.Metrics.Height },
                    { "activePixelCount", handle.Metrics.ActivePixelCount },
                    { "occupancyRatio", handle.Metrics.OccupancyRatio },
                    { "tightUvBounds", new List<object> {
                        handle.Metrics.TightUvBounds.xMin,
                        handle.Metrics.TightUvBounds.yMin,
                        handle.Metrics.TightUvBounds.xMax,
                        handle.Metrics.TightUvBounds.yMax
                    } },
                    { "channels", "R=AlphaMask, G=CoreHeat, B=Accent, A=AlphaMask" }
                };
                File.WriteAllText(metaPath, FxJson.Stringify(metaJson, pretty: true));
                result.GeneratedFiles.Add(metaPath);

                if (includeDiagnosticSheet) {
                    CaptureOutput diagOut = IsoFxOffscreenRenderer.CaptureCustomShapes(new CaptureCustomShapesRequest {
                        FxId = definition.Meta.Id,
                        Seed = safeSeed,
                        TileSize = 256
                    });
                    if (!string.IsNullOrEmpty(diagOut.FilePath) && File.Exists(diagOut.FilePath)) {
                        string diagDest = Path.Combine(
                            outDir,
                            $"shape2d_{safeShape}_diagnostic_{DateTime.UtcNow:yyyyMMdd_HHmmss}.png");
                        File.Copy(diagOut.FilePath, diagDest, overwrite: true);
                        result.GeneratedFiles.Add(diagDest);
                    }
                }

                result.Success = true;
                result.FrameCount = 1;
                result.Summary = $"Exported Shape2D '{spec.Name}' ({handle.Metrics.Width}x{handle.Metrics.Height}, Occ={handle.Metrics.OccupancyRatio * 100f:0.0}%) -> {rawPath}";
                return result;
            } finally {
                if (handle.IsValid) {
                    FxShapeCache.Release2D(handle.ContentHash);
                }
            }
        }

        public static FxExportResult ExportProceduralTextureAtlas(string outputDirectory = null) {
            FxProceduralTextureAtlas.EnsureBound();

            string outDir = Path.Combine(
                string.IsNullOrWhiteSpace(outputDirectory) ? GetDefaultExportsDirectory() : Path.GetFullPath(outputDirectory),
                "ProceduralAtlas");
            Directory.CreateDirectory(outDir);

            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string noisePath = Path.Combine(outDir, $"FxProceduralNoiseAtlas_{stamp}.png");
            string flowPath = Path.Combine(outDir, $"FxProceduralFlowmap_{stamp}.png");
            string metaPath = Path.Combine(outDir, $"FxProceduralAtlasMetadata_{stamp}.json");

            Texture2D readableNoise = null;
            Texture2D readableFlow = null;

            try {
                readableNoise = CopyNonReadableTextureToReadable(FxProceduralTextureAtlas.NoiseAtlasTexture);
                readableFlow = CopyNonReadableTextureToReadable(FxProceduralTextureAtlas.FlowmapTexture);
                File.WriteAllBytes(noisePath, readableNoise.EncodeToPNG());
                File.WriteAllBytes(flowPath, readableFlow.EncodeToPNG());

                var metadata = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "atlasResolution", FxProceduralTextureAtlas.AtlasResolution },
                    { "noiseAtlasFile", noisePath },
                    { "noiseAtlasChannels", new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "R", "PeriodicFbm (4+8+16 octaves)" },
                        { "G", "PeriodicVoronoiCaustics (period 8)" },
                        { "B", "PeriodicWorleyCloud (periods 6+12)" },
                        { "A", "PeriodicSparkle (periods 32+64)" }
                    } },
                    { "flowmapFile", flowPath },
                    { "flowmapChannels", new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "R", "CurlVelocityX (0.5 + 0.5 * vx)" },
                        { "G", "CurlVelocityY (0.5 + 0.5 * vy)" },
                        { "B", "SpeedMagnitude [0..1]" },
                        { "A", "Opaque (1.0)" }
                    } }
                };
                File.WriteAllText(metaPath, FxJson.Stringify(metadata, pretty: true));

                var result = new FxExportResult {
                    Success = true,
                    PrimaryFilePath = noisePath,
                    FrameCount = 2,
                    Summary = $"Exported ProceduralTextureAtlas ({FxProceduralTextureAtlas.AtlasResolution}px) -> {outDir}"
                };
                result.GeneratedFiles.Add(noisePath);
                result.GeneratedFiles.Add(flowPath);
                result.GeneratedFiles.Add(metaPath);
                return result;
            } finally {
                if (readableNoise != null) {
                    UnityEngine.Object.DestroyImmediate(readableNoise);
                }

                if (readableFlow != null) {
                    UnityEngine.Object.DestroyImmediate(readableFlow);
                }
            }
        }

        public static FxExportResult ExportCustomMesh3D(
            IFxDefinition definition,
            string meshName,
            FxMeshExportFormat format,
            string outputDirectoryOrAssetFolder = null,
            uint seed = 1234u) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            if (string.IsNullOrWhiteSpace(meshName)) {
                throw new FxStudioBuildException("Mesh3D name cannot be null or empty.");
            }

            uint safeSeed = NormalizeSeed(seed);
            var ctx = new FxContext(safeSeed, definition.DefaultPalette, scale: 1f, isPreview: true);
            FxBlueprint bp = FxBlueprintCompiler.BuildBlueprint(definition, ctx);

            CustomMesh3DSpec meshSpec = null;
            for (int i = 0; i < bp.CustomMeshes3D.Count; i++) {
                if (string.Equals(bp.CustomMeshes3D[i].Name, meshName, StringComparison.Ordinal)) {
                    meshSpec = bp.CustomMeshes3D[i];
                    break;
                }
            }

            if (meshSpec == null) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D '{meshName}' was not found on FX '{definition.Meta.Id}'.");
            }

            ShapeMeshHandle meshHandle = default;
            try {
                meshHandle = FxShapeCache.AcquireMesh3D(meshSpec);
                Mesh mesh = meshHandle.Mesh;
                string safeFx = SanitizeFileToken(definition.Meta.Id);
                string safeMesh = SanitizeFileToken(meshSpec.Name);

                if (format == FxMeshExportFormat.UnityMeshAsset) {
                    string assetFolder = $"{NormalizeAssetRelativeFolder(outputDirectoryOrAssetFolder)}/{safeFx}/Meshes";
                    EnsureAssetFolderExists(assetFolder);
                    string assetPath = $"{assetFolder}/{safeMesh}.asset";

                    Mesh copy = UnityEngine.Object.Instantiate(mesh);
                    copy.name = safeMesh;
                    copy.hideFlags = HideFlags.None;
                    Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                    if (existing != null) {
                        try {
                            existing.Clear();
                            EditorUtility.CopySerialized(copy, existing);
                            existing.name = safeMesh;
                            existing.hideFlags = HideFlags.None;
                            EditorUtility.SetDirty(existing);
                        } finally {
                            UnityEngine.Object.DestroyImmediate(copy);
                        }
                    } else {
                        AssetDatabase.CreateAsset(copy, assetPath);
                    }

                    AssetDatabase.SaveAssets();

                    var assetRes = new FxExportResult {
                        Success = true,
                        PrimaryFilePath = assetPath,
                        FrameCount = 1,
                        Summary = $"Exported Mesh3D asset '{meshSpec.Name}' ({meshHandle.Metrics.VertexCount}v/{meshHandle.Metrics.TriangleCount}t) -> {assetPath}"
                    };
                    assetRes.GeneratedFiles.Add(assetPath);
                    return assetRes;
                }

                string outDir = GetDefinitionExportDirectory(outputDirectoryOrAssetFolder, definition.Meta.Id);
                string objPath = BuildTimestampedFilePath(outDir, $"mesh3d_{safeMesh}", ".obj");
                string objText = BuildWavefrontObjText(definition.Meta.Id, meshSpec.Name, mesh);
                File.WriteAllText(objPath, objText, Encoding.UTF8);

                var objRes = new FxExportResult {
                    Success = true,
                    PrimaryFilePath = objPath,
                    FrameCount = 1,
                    Summary = $"Exported Mesh3D OBJ '{meshSpec.Name}' ({meshHandle.Metrics.VertexCount}v/{meshHandle.Metrics.TriangleCount}t) -> {objPath}"
                };
                objRes.GeneratedFiles.Add(objPath);
                return objRes;
            } finally {
                if (meshHandle.IsValid) {
                    FxShapeCache.ReleaseMesh3D(meshHandle.ContentHash);
                }
            }
        }

        public static FxExportResult ExportAllCustomAssetsForDefinition(
            IFxDefinition definition,
            uint seed = 1337u,
            string outputDirectory = null,
            string unityAssetExportFolder = null) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            uint safeSeed = NormalizeSeed(seed);
            var ctx = new FxContext(safeSeed, definition.DefaultPalette, scale: 1f, isPreview: true);
            FxBlueprint bp = FxBlueprintCompiler.BuildBlueprint(definition, ctx);

            if (bp.CustomShapes2D.Count == 0 && bp.CustomMeshes3D.Count == 0) {
                throw new FxStudioBuildException(
                    $"FX '{definition.Meta.Id}' does not define any local CustomShape2D or CustomMesh3D assets.");
            }

            var combined = new FxExportResult();
            for (int i = 0; i < bp.CustomShapes2D.Count; i++) {
                FxExportResult r = ExportCustomShape2DPng(
                    definition,
                    bp.CustomShapes2D[i].Name,
                    safeSeed,
                    outputDirectory,
                    includeDiagnosticSheet: i == 0);
                combined.GeneratedFiles.AddRange(r.GeneratedFiles);
                if (string.IsNullOrEmpty(combined.PrimaryFilePath)) {
                    combined.PrimaryFilePath = r.PrimaryFilePath;
                }
            }

            for (int i = 0; i < bp.CustomMeshes3D.Count; i++) {
                string meshName = bp.CustomMeshes3D[i].Name;
                FxExportResult objRes = ExportCustomMesh3D(
                    definition,
                    meshName,
                    FxMeshExportFormat.WavefrontObj,
                    outputDirectory,
                    safeSeed);
                combined.GeneratedFiles.AddRange(objRes.GeneratedFiles);
                if (string.IsNullOrEmpty(combined.PrimaryFilePath)) {
                    combined.PrimaryFilePath = objRes.PrimaryFilePath;
                }

                FxExportResult assetRes = ExportCustomMesh3D(
                    definition,
                    meshName,
                    FxMeshExportFormat.UnityMeshAsset,
                    unityAssetExportFolder,
                    safeSeed);
                combined.GeneratedFiles.AddRange(assetRes.GeneratedFiles);
            }

            combined.Success = true;
            combined.FrameCount = combined.GeneratedFiles.Count;
            combined.Summary =
                $"Exported {bp.CustomShapes2D.Count} Shape2D + {bp.CustomMeshes3D.Count} Mesh3D assets ({combined.GeneratedFiles.Count} files) for '{definition.Meta.Id}'.";
            return combined;
        }

        public static FxExportResult ExportAuditAndTelemetryJson(
            IFxDefinition definition,
            uint seed = 1234u,
            string outputDirectory = null) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            uint safeSeed = NormalizeSeed(seed);
            var simOptions = new SimAuditOptions { Seed = safeSeed };
            FxAuditReport report = FxAuditorRunner.AuditDefinitionFull(
                definition,
                sourceFilePath: null,
                simOptions,
                existingRig: null);

            Dictionary<string, object> telemetryPayload = BuildTelemetryPayloadFromReport(report, simOptions.SampleRateHz);
            var root = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "generatedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
                { "fxId", definition.Meta.Id },
                { "seed", safeSeed },
                { "audit", FxJson.ToAuditReportDictionary(report) },
                { "telemetry", telemetryPayload }
            };

            string outDir = GetDefinitionExportDirectory(outputDirectory, definition.Meta.Id);
            string jsonPath = BuildTimestampedFilePath(outDir, $"{SanitizeFileToken(definition.Meta.Id)}_audit_telemetry", ".json");
            File.WriteAllText(jsonPath, FxJson.Stringify(root, pretty: true), Encoding.UTF8);

            var result = new FxExportResult {
                Success = true,
                PrimaryFilePath = jsonPath,
                FrameCount = 1,
                Summary = $"Exported Audit & Telemetry JSON (Passed={report.Passed}, Issues={report.Issues.Count}) -> {jsonPath}"
            };
            result.GeneratedFiles.Add(jsonPath);
            return result;
        }

        public static FxExportResult ExportLibraryAuditAndTelemetryJson(
            uint seed = 1234u,
            string outputDirectory = null) {
            uint safeSeed = NormalizeSeed(seed);
            var simOptions = new SimAuditOptions { Seed = safeSeed };
            List<IFxDefinition> definitions = FxAuditorRunner.DiscoverAllDefinitions();
            var entries = new List<object>(definitions.Count);
            int passedCount = 0;

            using (var rig = new IsoStagingRig()) {
                try {
                    for (int i = 0; i < definitions.Count; i++) {
                        IFxDefinition def = definitions[i];
                        if (EditorUtility.DisplayCancelableProgressBar(
                                "FxStudio Library Audit & Telemetry Export",
                                $"Auditing {def.Meta.Id} ({i + 1}/{definitions.Count})...",
                                (i + 1) / (float)Mathf.Max(1, definitions.Count))) {
                            return new FxExportResult {
                                Success = false,
                                Cancelled = true,
                                Summary = $"Library audit export cancelled at {i + 1}/{definitions.Count}."
                            };
                        }

                        FxAuditReport report = FxAuditorRunner.AuditDefinitionFull(
                            def,
                            sourceFilePath: null,
                            simOptions,
                            existingRig: rig);
                        if (report.Passed) {
                            passedCount++;
                        }

                        Dictionary<string, object> telemetry = BuildTelemetryPayloadFromReport(report, simOptions.SampleRateHz);
                        entries.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "fxId", def.Meta.Id },
                            { "category", def.Meta.Category.ToString() },
                            { "budgetTier", def.Meta.BudgetTier.ToString() },
                            { "duration", def.Meta.Duration },
                            { "audit", FxJson.ToAuditReportDictionary(report) },
                            { "telemetry", telemetry }
                        });
                    }
                } finally {
                    EditorUtility.ClearProgressBar();
                }
            }

            var root = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "generatedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
                { "seed", safeSeed },
                { "totalDefinitions", definitions.Count },
                { "passedCount", passedCount },
                { "failedCount", definitions.Count - passedCount },
                { "definitions", entries }
            };

            string baseDir = string.IsNullOrWhiteSpace(outputDirectory)
                ? GetDefaultExportsDirectory()
                : Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(baseDir);

            string jsonPath = BuildTimestampedFilePath(baseDir, "fxstudio_library_audit_telemetry", ".json");
            File.WriteAllText(jsonPath, FxJson.Stringify(root, pretty: true), Encoding.UTF8);

            var result = new FxExportResult {
                Success = true,
                PrimaryFilePath = jsonPath,
                FrameCount = definitions.Count,
                Summary = $"Exported Library Audit & Telemetry JSON ({passedCount}/{definitions.Count} passed) -> {jsonPath}"
            };
            result.GeneratedFiles.Add(jsonPath);
            return result;
        }

        private static Dictionary<string, object> BuildTelemetryPayloadFromReport(
            FxAuditReport report,
            float sampleRateHz) {
            FxStatusSnapshot status = report?.FxStatus ?? new FxStatusSnapshot();
            List<FxTrackStatus> trackStatuses = status.Tracks ?? new List<FxTrackStatus>(0);

            var tracksOut = new List<object>(trackStatuses.Count);
            for (int i = 0; i < trackStatuses.Count; i++) {
                tracksOut.Add(FxJson.SerializeTrackStatus(trackStatuses[i]));
            }

            List<FxAuditIssue> issues = report?.Issues ?? new List<FxAuditIssue>(0);
            var anomaliesOut = new List<object>(issues.Count);
            for (int i = 0; i < issues.Count; i++) {
                FxAuditIssue issue = issues[i];
                if (issue == null || issue.Severity == FxAuditSeverity.Info) {
                    continue;
                }

                anomaliesOut.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "code", issue.Code ?? string.Empty },
                    { "severity", issue.Severity.ToString() },
                    { "trackTag", issue.TrackTag ?? string.Empty },
                    { "trackName", issue.TrackName ?? string.Empty },
                    { "sourceLocation", issue.FilePath ?? string.Empty },
                    { "timestamp", issue.Timestamp },
                    { "message", issue.Message ?? string.Empty },
                    { "fixHint", issue.FixHint ?? string.Empty }
                });
            }

            float sampledDur = report?.Metrics != null && report.Metrics.EffectiveTotalDuration > 0f
                ? report.Metrics.EffectiveTotalDuration
                : (report?.Metrics?.Duration ?? 0f);

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "sampleFps", sampleRateHz },
                { "sampledDurationSeconds", sampledDur },
                { "tracks", tracksOut },
                { "anomalies", anomaliesOut }
            };
        }

        private static Texture2D CopyNonReadableTextureToReadable(Texture2D source) {
            if (source == null) {
                throw new FxStudioBuildException("Source texture cannot be null.");
            }

            int w = source.width;
            int h = source.height;
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) {
                name = "FxStudio_AtlasCopyRT"
            };
            RenderTexture prevActive = RenderTexture.active;
            Texture2D readable = null;

            try {
                rt.Create();
                Graphics.Blit(source, rt);
                readable = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false, linear: true);
                RenderTexture.active = rt;
                readable.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                readable.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                Texture2D result = readable;
                readable = null;
                return result;
            } finally {
                if (readable != null) {
                    UnityEngine.Object.DestroyImmediate(readable);
                }

                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static string BuildWavefrontObjText(string fxId, string meshName, Mesh mesh) {
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            Vector2[] uvs = mesh.uv;
            int[] tris = mesh.triangles;

            bool hasNormals = norms != null && norms.Length == verts.Length;
            bool hasUvs = uvs != null && uvs.Length == verts.Length;

            var sb = new StringBuilder(verts.Length * 48 + tris.Length * 16);
            sb.Append("# FxStudio CustomMesh3D Export\n");
            sb.Append("# FX: ").Append(fxId).Append(" | Mesh: ").Append(meshName).Append('\n');
            sb.Append("# Vertices: ").Append(verts.Length).Append(" | Triangles: ").Append(tris.Length / 3).Append('\n');
            sb.Append("o ").Append(SanitizeFileToken(meshName)).Append('\n');

            for (int i = 0; i < verts.Length; i++) {
                Vector3 v = verts[i];
                sb.AppendFormat(CultureInfo.InvariantCulture, "v {0:0.######} {1:0.######} {2:0.######}\n", v.x, v.y, v.z);
            }

            if (hasUvs) {
                for (int i = 0; i < uvs.Length; i++) {
                    Vector2 uv = uvs[i];
                    sb.AppendFormat(CultureInfo.InvariantCulture, "vt {0:0.######} {1:0.######}\n", uv.x, uv.y);
                }
            }

            if (hasNormals) {
                for (int i = 0; i < norms.Length; i++) {
                    Vector3 n = norms[i];
                    sb.AppendFormat(CultureInfo.InvariantCulture, "vn {0:0.######} {1:0.######} {2:0.######}\n", n.x, n.y, n.z);
                }
            }

            for (int t = 0; t + 2 < tris.Length; t += 3) {
                int i0 = tris[t] + 1;
                int i1 = tris[t + 1] + 1;
                int i2 = tris[t + 2] + 1;

                if (hasUvs && hasNormals) {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "f {0}/{0}/{0} {1}/{1}/{1} {2}/{2}/{2}\n", i0, i1, i2);
                } else if (hasUvs) {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "f {0}/{0} {1}/{1} {2}/{2}\n", i0, i1, i2);
                } else if (hasNormals) {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "f {0}//{0} {1}//{1} {2}//{2}\n", i0, i1, i2);
                } else {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "f {0} {1} {2}\n", i0, i1, i2);
                }
            }

            return sb.ToString();
        }
    }
}
