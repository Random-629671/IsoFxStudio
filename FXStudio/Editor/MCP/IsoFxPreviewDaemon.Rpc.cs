using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using FxStudio.Editor.CustomAssets;
using FxStudio.Editor.Staging;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxPreviewDaemon {
        private static readonly string[] ValidRenderModes = {
            "frame",
            "strip",
            "window",
            "anomalies",
            "isolated",
            "all",
            "contact_sheet",
            "video",
            "debug",
            "reel"
        };

        private static void ExecuteMainThreadTask(QueuedHttpTask task) {
            string pathOnly = task.Path;
            int qIdx = pathOnly.IndexOf('?');
            if (qIdx >= 0) {
                pathOnly = pathOnly.Substring(0, qIdx);
            }

            Dictionary<string, object> args = ParseArgsOrNull(task.Body, out bool badJson);
            if (badJson) {
                task.StatusCode = 400;
                task.ResponseJson = BuildInvalidJsonEnvelope(pathOnly);
                return;
            }

            switch (pathOnly.ToLowerInvariant()) {
                case "/rpc/compile_and_audit":
                    ExecuteCompileAndAudit(args, task);
                    break;

                case "/rpc/apply_and_verify":
                    ExecuteApplyAndVerify(args, task);
                    break;

                case "/rpc/render":
                    ExecuteUnifiedRender(args, task);
                    break;

                case "/rpc/get_fx_status":
                    ExecuteGetFxStatus(args, task);
                    break;

                case "/rpc/list_fx_assets":
                    ExecuteListFxAssets(args, task);
                    break;

                case "/rpc/read_fx_asset":
                    ExecuteReadFxAsset(args, task);
                    break;

                case "/rpc/write_fx_asset":
                    ExecuteWriteFxAsset(args, task);
                    break;

                case "/rpc/write_fx_assets_batch":
                    ExecuteWriteFxAssetsBatch(args, task);
                    break;

                case "/rpc/delete_fx_asset":
                    ExecuteDeleteFxAsset(args, task);
                    break;

                case "/rpc/sync_custom_assets":
                    ExecuteSyncCustomAssets(args, task);
                    break;

                case "/rpc/generate_custom_shader":
                    ExecuteGenerateCustomShader(args, task);
                    break;

                case "/rpc/capture_all":
                    ExecuteCaptureMode(args, task, "all");
                    break;

                case "/rpc/capture_frame":
                case "/rpc/capture_at_frame":
                    ExecuteCaptureMode(args, task, "frame");
                    break;

                case "/rpc/capture_strip":
                case "/rpc/capture_timeline_strip":
                    ExecuteCaptureMode(args, task, "strip");
                    break;

                case "/rpc/capture_window":
                    ExecuteCaptureMode(args, task, "window");
                    break;

                case "/rpc/capture_anomalies":
                    ExecuteCaptureMode(args, task, "anomalies");
                    break;

                case "/rpc/export_contact_sheet":
                    ExecuteCaptureMode(args, task, "contact_sheet");
                    break;

                case "/rpc/export_video":
                case "/rpc/export_mp4":
                case "/rpc/export_comparison_video":
                    ExecuteCaptureMode(args, task, "video");
                    break;

                case "/rpc/export_debug":
                    ExecuteCaptureMode(args, task, "debug");
                    break;

                case "/rpc/export_showcase_reel":
                    ExecuteCaptureMode(args, task, "reel");
                    break;

                case "/rpc/capture_tracks_isolated":
                    ExecuteCaptureMode(args, task, "isolated");
                    break;

                case "/rpc/capture_act": {
                    var warnings = new List<string>(2);
                    if (!EnsureReadyForCapture(task, "capture_act", args)) {
                        return;
                    }

                    FxAuditProfile auditProfile = ParseAuditProfile(args, warnings, FxAuditProfile.Strict);
                    string fxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
                    var req = new CaptureActRequest {
                        FxId = fxId,
                        ActPreset = GetString(args, "actPreset", "MeleeStrike"),
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = GetBool(args, "autoFrameBounds", true),
                        Fps = GetFloat(args, "fps", 30f),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 448),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    };
                    CaptureOutput output = IsoFxOffscreenRenderer.CaptureAct(req);
                    task.StatusCode = 200;
                    task.ResponseJson = BuildCaptureEnvelopeJson(output, "capture_act", auditProfile, warnings);
                    break;
                }

                case "/rpc/capture_custom_shapes": {
                    var warnings = new List<string>(2);
                    if (!EnsureReadyForCapture(task, "capture_custom_shapes", args)) {
                        return;
                    }

                    FxAuditProfile auditProfile = ParseAuditProfile(args, warnings, FxAuditProfile.Strict);
                    string fxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
                    var req = new CaptureCustomShapesRequest {
                        FxId = fxId,
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 320),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true)
                    };
                    CaptureOutput output = IsoFxOffscreenRenderer.CaptureCustomShapes(req);
                    task.StatusCode = 200;
                    task.ResponseJson = BuildCaptureEnvelopeJson(output, "capture_custom_shapes", auditProfile, warnings);
                    break;
                }

                case "/rpc/inspect_api_and_catalog": {
                    string query = GetString(args, "query", null);
                    string section = GetString(args, "section", null);
                    string rawCatalog = IsoFxOffscreenRenderer.InspectApiAndCatalog(query, section);
                    Dictionary<string, object> parsedCatalog = FxJson.ParseObject(rawCatalog)
                        ?? new Dictionary<string, object>(StringComparer.Ordinal);
                    task.StatusCode = 200;
                    task.ResponseJson = BuildAciEnvelopeJson(
                        ok: true,
                        status: "completed",
                        summary: string.IsNullOrEmpty(section)
                            ? "Returned FxStudio API & catalog index manifest."
                            : $"Returned FxStudio API & catalog section '{section}'.",
                        data: parsedCatalog,
                        nextSteps: new List<object> {
                            MakeNextStep(
                                "apply_and_verify",
                                "Author or update FX files and run atomic validation + strict audit.",
                                new Dictionary<string, object>(StringComparer.Ordinal) {
                                    { "fxId", "<fx_id>" },
                                    { "files", new List<object>() },
                                    { "auditProfile", "Strict" }
                                })
                        },
                        pretty: false);
                    break;
                }

                case "/rpc/inspect_definition_source":
                    task.ResponseJson = ExecuteInspectDefinitionSourceJson(args, out int inspectStatusCode);
                    task.StatusCode = inspectStatusCode;
                    break;

                case "/rpc/scaffold_fx":
                    ExecuteScaffoldFx(args, task);
                    break;

                case "/rpc/bake_prefab":
                    ExecuteBakePrefab(args, task);
                    break;

                case "/rpc/live_update_uniforms":
                    ExecuteLiveUpdateUniforms(args, task);
                    break;

                default:
                    task.StatusCode = 404;
                    task.ResponseJson = BuildErrorEnvelopeJson(
                        status: "not_found",
                        summary: $"Unknown RPC endpoint '{pathOnly}'.",
                        code: "FX_UNKNOWN_ENDPOINT",
                        message: $"Unknown RPC endpoint '{pathOnly}'.",
                        fix: "Use one of the supported endpoints: apply_and_verify, render, live_update_uniforms, get_fx_status, get_job_status, compile_and_audit, list_fx_assets, read_fx_asset, write_fx_asset, write_fx_assets_batch, delete_fx_asset, sync_custom_assets, generate_custom_shader, scaffold_fx, bake_prefab, inspect_api_and_catalog, inspect_definition_source.");
                    break;
            }
        }

        private static void ExecuteUnifiedRender(Dictionary<string, object> args, QueuedHttpTask task) {
            if (!EnsureReadyForCapture(task, "render", args)) {
                return;
            }

            string rawMode = GetString(args, "mode", string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(rawMode)) {
                task.StatusCode = 400;
                task.ResponseJson = BuildErrorEnvelopeJson(
                    status: "validation_failed",
                    summary: "Missing required parameter 'mode' for /rpc/render.",
                    code: "FX_MISSING_RENDER_MODE",
                    message: $"Provide 'mode' as one of: {string.Join(", ", ValidRenderModes)}.",
                    fix: "Specify mode='contact_sheet', 'frame', 'strip', 'window', 'anomalies', 'isolated', 'all', 'video', 'debug', or 'reel'.");
                return;
            }

            string canonicalMode = NormalizeRenderMode(rawMode);
            if (string.IsNullOrEmpty(canonicalMode)) {
                task.StatusCode = 400;
                task.ResponseJson = BuildErrorEnvelopeJson(
                    status: "validation_failed",
                    summary: $"Unsupported render mode '{rawMode}'.",
                    code: "FX_INVALID_RENDER_MODE",
                    message: $"Render mode '{rawMode}' is not supported. Valid modes: {string.Join(", ", ValidRenderModes)}.",
                    fix: "Choose one of the valid render modes and retry.");
                return;
            }

            ExecuteCaptureMode(args, task, canonicalMode);
        }

        private static string NormalizeRenderMode(string rawMode) {
            switch (rawMode) {
                case "frame":
                case "at_frame":
                    return "frame";
                case "strip":
                case "timeline_strip":
                    return "strip";
                case "window":
                    return "window";
                case "anomalies":
                    return "anomalies";
                case "isolated":
                case "tracks_isolated":
                    return "isolated";
                case "all":
                    return "all";
                case "contact_sheet":
                case "contactsheet":
                case "sheet":
                    return "contact_sheet";
                case "video":
                case "mp4":
                case "comparison_video":
                    return "video";
                case "debug":
                    return "debug";
                case "reel":
                case "showcase_reel":
                    return "reel";
                default:
                    return string.Empty;
            }
        }

        private static void ExecuteCaptureMode(Dictionary<string, object> args, QueuedHttpTask task, string mode) {
            if (!EnsureReadyForCapture(task, "render", args)) {
                return;
            }

            var warnings = new List<string>(2);
            FxAuditProfile auditProfile = ParseAuditProfile(args, warnings, FxAuditProfile.Strict);
            bool autoFrame = GetBool(args, "autoFrameBounds", true);
            string fxId = string.Equals(mode, "reel", StringComparison.Ordinal)
                ? string.Empty
                : GetFxIdCanonical(args, warnings, allowClassNameFallback: false);

            if (!string.Equals(mode, "reel", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(fxId)) {
                task.StatusCode = 400;
                task.ResponseJson = BuildErrorEnvelopeJson(
                    status: "validation_failed",
                    summary: $"Missing required 'fxId' for render mode '{mode}'.",
                    code: "FX_INVALID_FX_ID",
                    message: $"Render mode '{mode}' requires a non-empty 'fxId'.",
                    fix: "Pass a valid compiled 'fxId' and retry.",
                    warnings: warnings);
                return;
            }

            CaptureOutput output;
            switch (mode) {
                case "all":
                    output = IsoFxOffscreenRenderer.CaptureAll(new CaptureAllRequest {
                        FxId = fxId,
                        Perspective = GetString(args, "perspective", "EWNS"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        Frames = GetIntArray(args, "frames"),
                        Fps = GetFloat(args, "fps", 30f),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 512),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    });
                    break;

                case "frame":
                    output = IsoFxOffscreenRenderer.CaptureAtFrame(new CaptureAtFrameRequest {
                        FxId = fxId,
                        Frame = GetInt(args, "frame", 6),
                        Fps = GetFloat(args, "fps", 30f),
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        DiagnosticMode = GetString(args, "diagnosticMode", "Beauty"),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        Resolution = GetInt(args, "resolution", 1024),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    });
                    break;

                case "strip":
                    output = IsoFxOffscreenRenderer.CaptureTimelineStrip(new CaptureTimelineStripRequest {
                        FxId = fxId,
                        StartFrame = GetInt(args, "startFrame", 0),
                        EndFrame = GetNullableInt(args, "endFrame"),
                        Step = GetInt(args, "step", 3),
                        Fps = GetFloat(args, "fps", 30f),
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 384),
                        MaxTiles = GetInt(args, "maxTiles", 16),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    });
                    break;

                case "window":
                    output = IsoFxOffscreenRenderer.CaptureWindow(new CaptureWindowRequest {
                        FxId = fxId,
                        StartTime = GetFloat(args, "startTime", 0f),
                        EndTime = GetNullableFloat(args, "endTime"),
                        Fps = GetFloat(args, "fps", 60f),
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        DiagnosticMode = GetString(args, "diagnosticMode", "Beauty"),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 384),
                        MaxTiles = GetInt(args, "maxTiles", 24),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    });
                    break;

                case "anomalies":
                    output = IsoFxOffscreenRenderer.CaptureAnomalies(new CaptureAnomaliesRequest {
                        FxId = fxId,
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 384),
                        MaxAnomalies = GetInt(args, "maxAnomalies", 5),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    });
                    break;

                case "isolated":
                    output = IsoFxOffscreenRenderer.CaptureTracksIsolated(new CaptureTracksIsolatedRequest {
                        FxId = fxId,
                        Frame = GetInt(args, "frame", -1),
                        TimeSeconds = GetNullableFloat(args, "timeSeconds"),
                        Fps = GetFloat(args, "fps", 30f),
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        ShowStage = GetBool(args, "showStage", true),
                        IncludeCompositeTile = GetBool(args, "includeCompositeTile", true),
                        OnlyVisibleTracks = GetBool(args, "onlyVisibleTracks", true),
                        TrackTags = GetStringArray(args, "trackTags"),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        TileSize = GetInt(args, "tileSize", 384),
                        MaxTiles = GetInt(args, "maxTiles", 20),
                        AttachInlineImage = GetBool(args, "attachInlineImage", true),
                        AuditProfile = auditProfile
                    });
                    break;

                case "contact_sheet":
                    output = IsoFxOffscreenRenderer.ExportContactSheet(new ExportContactSheetRequest {
                        FxId = fxId,
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        Fps = GetFloat(args, "fps", 2.0f),
                        Milestones = GetFloatArray(args, "milestones"),
                        Columns = GetInt(args, "columns", 0),
                        TileSize = GetInt(args, "tileSize", 512),
                        MaxTiles = GetInt(args, "maxTiles", 36),
                        IncludeDebugOverlays = GetBool(args, "includeDebugOverlays", false),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        OutputPath = GetString(args, "outputPath", null),
                        OutputDirectory = GetString(args, "outputDirectory", null),
                        AuditProfile = auditProfile
                    });
                    break;

                case "video":
                    output = IsoFxOffscreenRenderer.ExportComparisonVideo(new ExportComparisonVideoRequest {
                        FxId = fxId,
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        Fps = GetNullableFloat(args, "fps"),
                        Speeds = GetFloatArray(args, "speeds") ?? GetFloatArray(args, "speed"),
                        VideoMode = GetString(args, "videoMode", "DebugComparison"),
                        ShowCleanWatermark = GetBool(args, "showCleanWatermark", true),
                        Resolution = GetInt(args, "resolution", 768),
                        IncludeRealtimePass = GetBool(args, "includeRealtimePass", true),
                        IncludeHalfSpeedDebugPass = GetBool(args, "includeHalfSpeedDebugPass", true),
                        IncludeDebugBounds = GetBool(args, "includeDebugBounds", true),
                        IncludeDebugTrackBoxes = GetBool(args, "includeDebugTrackBoxes", true),
                        IncludeDebugOverdraw = GetBool(args, "includeDebugOverdraw", true),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        OutputPath = GetString(args, "outputPath", null),
                        OutputDirectory = GetString(args, "outputDirectory", null),
                        AuditProfile = auditProfile
                    });
                    break;

                case "debug":
                    output = IsoFxOffscreenRenderer.ExportDebugForModel(new ExportDebugForModelRequest {
                        FxId = fxId,
                        Perspective = GetString(args, "perspective", "TopDownIso"),
                        Distance = GetFloat(args, "distance", 8.0f),
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = autoFrame,
                        Fps = GetFloat(args, "fps", 1.0f),
                        TileSize = GetInt(args, "tileSize", 768),
                        MaxTiles = GetInt(args, "maxTiles", 36),
                        Columns = GetInt(args, "columns", 0),
                        IncludeDebugOverlays = GetBool(args, "includeDebugOverlays", true),
                        IncludeDiagnosticQuad = GetBool(args, "includeDiagnosticQuad", true),
                        IncludeTelemetryJson = GetBool(args, "includeTelemetryJson", true),
                        IncludeLowFpsVideo = GetBool(args, "includeLowFpsVideo", false),
                        Speeds = GetFloatArray(args, "speeds") ?? GetFloatArray(args, "speed"),
                        ShowStage = GetBool(args, "showStage", true),
                        Lighting = GetString(args, "lighting", "Auto"),
                        Seed = GetUInt(args, "seed", 1234u),
                        OutputDirectory = GetString(args, "outputDirectory", null),
                        AuditProfile = auditProfile
                    });
                    break;

                case "reel":
                    output = IsoFxOffscreenRenderer.ExportShowcaseReel(new ExportShowcaseReelRequest {
                        FxIds = GetStringArray(args, "fxIds"),
                        Width = GetInt(args, "width", 1920),
                        Height = GetInt(args, "height", 1080),
                        Fps = GetFloat(args, "fps", 60f),
                        Speeds = GetFloatArray(args, "speeds") ?? GetFloatArray(args, "speed"),
                        Lighting = GetString(args, "lighting", "CinematicArena"),
                        AntiAliasing = GetString(args, "antiAliasing", "Msaa4x"),
                        TransitionSeconds = GetFloat(args, "transitionSeconds", 0.25f),
                        ShowLowerThirdLabel = GetBool(args, "showLowerThirdLabel", true),
                        IncludeAudioTrack = GetBool(args, "includeAudioTrack", true),
                        EnableShowcaseCameraDynamics = GetBool(args, "enableShowcaseCameraDynamics", true),
                        AutoFrameBounds = autoFrame,
                        FovOverride = GetFloat(args, "fovOverride", 0f),
                        ShowStage = GetBool(args, "showStage", true),
                        Seed = GetUInt(args, "seed", 1234u),
                        OutputPath = GetString(args, "outputPath", null),
                        OutputDirectory = GetString(args, "outputDirectory", null)
                    });
                    break;

                default:
                    throw new FxStudioBuildException($"Unsupported render mode '{mode}'.");
            }

            task.StatusCode = output != null && output.Success ? 200 : 500;
            task.ResponseJson = BuildCaptureEnvelopeJson(output, mode, auditProfile, warnings);
        }

        private static string BuildCaptureEnvelopeJson(
            CaptureOutput output,
            string mode,
            FxAuditProfile auditProfile,
            List<string> warnings) {
            if (output == null) {
                return BuildErrorEnvelopeJson(
                    status: "render_failed",
                    summary: $"Render mode '{mode}' returned null output.",
                    code: "FX_RENDER_NULL_OUTPUT",
                    message: $"Offscreen renderer returned null output for mode '{mode}'.",
                    fix: "Check Unity Console logs for rendering errors and retry.",
                    warnings: warnings);
            }

            Dictionary<string, object> dict = output.ToJsonDictionary();
            dict["mode"] = mode;
            dict["auditProfile"] = auditProfile.ToString();
            if (!dict.ContainsKey("outputPath") && !string.IsNullOrEmpty(output.FilePath)) {
                dict["outputPath"] = output.FilePath;
            }

            var nextSteps = new List<object>();
            if (output.Success && !string.IsNullOrWhiteSpace(output.FxId)) {
                nextSteps.Add(MakeNextStep(
                    "bake_prefab",
                    "Bake the verified FX into a production prefab once visuals are approved.",
                    new Dictionary<string, object>(StringComparer.Ordinal) { { "fxId", output.FxId } }));
            }

            var errorsWithFix = new List<object>();
            if (!output.Success) {
                errorsWithFix.Add(MakeErrorWithFix(
                    "FX_RENDER_FAILED",
                    $"Render mode '{mode}' failed for '{output.FxId}'.",
                    "Inspect Unity Console and ensure the FX compiles and renders cleanly."));
            }

            return BuildAciEnvelopeJson(
                ok: output.Success,
                status: output.Success ? "completed" : "render_failed",
                summary: output.Success
                    ? $"Rendered '{mode}' for '{output.FxId}' -> {output.FilePath} ({output.FrameCount} frame(s))."
                    : $"Failed to render '{mode}' for '{output.FxId}'.",
                data: dict,
                errorsWithFix: errorsWithFix,
                warnings: warnings,
                nextSteps: nextSteps,
                topLevelExtras: dict);
        }

        internal static string ExecuteInspectDefinitionSourceJson(Dictionary<string, object> args, out int statusCode) {
            var warnings = new List<string>(2);
            string fxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            string className = GetString(args, "className", string.Empty);
            string fileName = GetString(args, "fileName", string.Empty);
            bool includeAllFiles = GetBool(args, "includeAllFiles", false);
            string lookup = !string.IsNullOrWhiteSpace(fxId) ? fxId.Trim() : className.Trim();

            if (string.IsNullOrWhiteSpace(lookup)) {
                statusCode = 400;
                return BuildErrorEnvelopeJson(
                    status: "validation_failed",
                    summary: "Provide at least one identifier ('fxId' or 'className').",
                    code: "FX_INVALID_FX_ID",
                    message: "Provide at least one identifier ('fxId' or 'className').",
                    fix: "Pass fxId (Meta.Id) or className and retry.",
                    warnings: warnings);
            }

            string defsRoot = GetNormalizedDefinitionsRootFull();
            IFxDefinition def = FxAuditorRunner.FindDefinitionById(lookup);
            string primaryPath = def != null
                ? FxAuditorRunner.FindSourceFileForDefinition(def)
                : IsoFxCompileStateTracker.FindCandidateDefinitionFile(lookup);

            string resolvedClassName = def != null
                ? def.GetType().Name
                : (!string.IsNullOrEmpty(primaryPath) ? Path.GetFileNameWithoutExtension(primaryPath) : ResolveFxFolderOrClassName(lookup));

            if (!string.IsNullOrWhiteSpace(fileName)) {
                var readArgs = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "fxClassName", resolvedClassName },
                    { "fileName", fileName.Trim() }
                };
                if (!TryResolveTargetPathInsideDefinitions(
                        readArgs,
                        out string targetFullPath,
                        out string targetAssetPath,
                        out int errCode,
                        out string errMsg)) {
                    statusCode = errCode;
                    return BuildErrorEnvelopeJson(
                        status: "access_denied",
                        summary: errMsg,
                        code: errCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                        message: errMsg,
                        fix: "Use a relative file name inside Assets/External/FxStudio/Definitions/<FxClassName>/.",
                        warnings: warnings);
                }

                string kind = ClassifyReadableDefinitionExtension(targetAssetPath);
                if (string.IsNullOrEmpty(kind)) {
                    statusCode = 403;
                    string msg = $"Reading '{targetAssetPath}' is forbidden.";
                    return BuildErrorEnvelopeJson(
                        status: "access_denied",
                        summary: msg,
                        code: "FX_EXTENSION_FORBIDDEN",
                        message: msg,
                        fix: "Read only .cs, .hlsl, .fxshader.hlsl, .fxshaders.hlsl, .svg, or generated .shader files inside Definitions/.",
                        warnings: warnings);
                }

                if (!File.Exists(targetFullPath)) {
                    statusCode = 404;
                    string msg = $"File '{fileName}' was not found inside definition '{resolvedClassName}'.";
                    return BuildErrorEnvelopeJson(
                        status: "not_found",
                        summary: msg,
                        code: "FX_ASSET_NOT_FOUND",
                        message: msg,
                        fix: "Call list_fx_assets to confirm available file names inside the FX folder.",
                        warnings: warnings);
                }

                var fileData = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "fxId", def != null ? def.Meta.Id : lookup },
                    { "className", resolvedClassName },
                    { "fileName", Path.GetFileName(targetFullPath) },
                    { "assetPath", targetAssetPath },
                    { "filePath", targetFullPath },
                    { "assetType", kind },
                    { "sourceCode", File.ReadAllText(targetFullPath, Encoding.UTF8) }
                };
                statusCode = 200;
                return BuildAciEnvelopeJson(
                    ok: true,
                    status: "completed",
                    summary: $"Read '{targetAssetPath}'.",
                    data: fileData,
                    warnings: warnings,
                    topLevelExtras: fileData);
            }

            if (string.IsNullOrWhiteSpace(primaryPath) || !File.Exists(primaryPath)) {
                statusCode = 404;
                string msg = $"No FX definition source file matched '{lookup}'.";
                return BuildErrorEnvelopeJson(
                    status: "not_found",
                    summary: msg,
                    code: "FX_DEFINITION_NOT_FOUND",
                    message: msg,
                    fix: "Call list_fx_assets to see available FX definitions.",
                    warnings: warnings);
            }

            string fullFilePath = Path.GetFullPath(primaryPath);
            if (!fullFilePath.StartsWith(defsRoot, StringComparison.OrdinalIgnoreCase)) {
                statusCode = 403;
                return BuildErrorEnvelopeJson(
                    status: "access_denied",
                    summary: "Access restricted to FX definition files.",
                    code: "FX_PATH_FORBIDDEN",
                    message: "Access restricted to FX definition files under Assets/External/FxStudio/Definitions/.",
                    fix: "Inspect only definitions inside Assets/External/FxStudio/Definitions/.",
                    warnings: warnings);
            }

            var response = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", def != null ? def.Meta.Id : lookup },
                { "className", resolvedClassName },
                { "assetPath", ToProjectAssetPath(fullFilePath) },
                { "filePath", fullFilePath },
                { "sourceCode", File.ReadAllText(fullFilePath, Encoding.UTF8) }
            };

            if (includeAllFiles) {
                var allFilesList = new List<object>(8);
                string folderDir = Path.Combine(defsRoot, resolvedClassName);
                if (Directory.Exists(folderDir)) {
                    string[] folderFiles = Directory.GetFiles(folderDir, "*", SearchOption.AllDirectories);
                    Array.Sort(folderFiles, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < folderFiles.Length; i++) {
                        string fFull = folderFiles[i];
                        string fNorm = fFull.Replace('\\', '/');
                        if (fNorm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                            continue;
                        }

                        string fAsset = ToProjectAssetPath(fFull);
                        string fKind = ClassifyReadableDefinitionExtension(fAsset);
                        if (string.IsNullOrEmpty(fKind) || string.Equals(fKind, "generatedShader", StringComparison.Ordinal)) {
                            continue;
                        }

                        allFilesList.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "fileName", Path.GetFileName(fFull) },
                            { "assetPath", fAsset },
                            { "filePath", fFull },
                            { "assetType", fKind },
                            { "content", File.ReadAllText(fFull, Encoding.UTF8) }
                        });
                    }
                } else {
                    allFilesList.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fileName", Path.GetFileName(fullFilePath) },
                        { "assetPath", ToProjectAssetPath(fullFilePath) },
                        { "filePath", fullFilePath },
                        { "assetType", "csharp" },
                        { "content", File.ReadAllText(fullFilePath, Encoding.UTF8) }
                    });
                }

                response["files"] = allFilesList;
            }

            statusCode = 200;
            return BuildAciEnvelopeJson(
                ok: true,
                status: "completed",
                summary: $"Inspected definition source for '{resolvedClassName}'.",
                data: response,
                warnings: warnings,
                topLevelExtras: response);
        }

        private static void ExecuteScaffoldFx(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "scaffold_fx",
                    reason: "Unity Editor is currently compiling or reloading assemblies.");
                return;
            }

            task.StatusCode = 200;
            task.ResponseJson = ExecuteScaffoldFxJson(args, defaultRefreshAssets: true);
        }

        internal static string ExecuteScaffoldFxJson(Dictionary<string, object> args, bool defaultRefreshAssets) {
            string categoryRaw = GetString(args, "category", "GroundAoe");
            string name = GetString(args, "name", string.Empty);
            string templateType = GetString(args, "templateType", "Minimal");
            bool overwrite = GetBool(args, "overwrite", false);
            bool refreshAssets = GetBool(args, "refreshAssets", defaultRefreshAssets);

            if (!Enum.TryParse(categoryRaw, ignoreCase: true, out FxCategory category)) {
                throw new FxStudioBuildException(
                    $"Invalid FxCategory '{categoryRaw}'. Valid options: {string.Join(", ", Enum.GetNames(typeof(FxCategory)))}.");
            }

            FxScaffoldResult result;
            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                result = IsoFxScaffolder.ScaffoldToFile(new FxScaffoldRequest {
                    Category = category,
                    Name = name,
                    TemplateType = templateType,
                    Overwrite = overwrite
                });

                if (refreshAssets) {
                    AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
                }
            }

            var generatedFilesOut = new List<object>(result.GeneratedFiles.Count);
            for (int i = 0; i < result.GeneratedFiles.Count; i++) {
                generatedFilesOut.Add(result.GeneratedFiles[i]);
            }

            var snippetPathsOut = new List<object>(result.ShaderSnippetPaths.Count);
            for (int i = 0; i < result.ShaderSnippetPaths.Count; i++) {
                snippetPathsOut.Add(result.ShaderSnippetPaths[i]);
            }

            var shaderErrorsOut = new List<object>(result.ShaderCompileErrors.Count);
            var errorsWithFix = new List<object>(result.ShaderCompileErrors.Count);
            for (int i = 0; i < result.ShaderCompileErrors.Count; i++) {
                shaderErrorsOut.Add(result.ShaderCompileErrors[i]);
                errorsWithFix.Add(MakeErrorWithFix(
                    "FX_SHADER_COMPILE_FAILED",
                    result.ShaderCompileErrors[i],
                    "Fix the scaffolded HLSL shader bundle and retry scaffold_fx or apply_and_verify."));
            }

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", result.FxId },
                { "className", result.ClassName },
                { "folderPath", result.FolderPath ?? string.Empty },
                { "filePath", result.FilePath },
                { "commonHlslPath", result.CommonHlslPath ?? string.Empty },
                { "shaderSnippetPaths", snippetPathsOut },
                { "generatedFiles", generatedFilesOut },
                { "templateType", result.TemplateType },
                { "staticAuditPassed", result.StaticAuditPassed },
                { "shadersCompiled", result.ShadersCompiled },
                { "shaderCompileErrors", shaderErrorsOut }
            };

            var nextSteps = new List<object>();
            if (result.Success) {
                nextSteps.Add(MakeNextStep(
                    "compile_and_audit",
                    "Compile the newly scaffolded C# class and run strict simulation audit.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", result.FxId },
                        { "auditProfile", "Strict" }
                    }));
            }

            return BuildAciEnvelopeJson(
                ok: result.Success,
                status: result.Success ? "completed" : "failed",
                summary: result.Success
                    ? $"Scaffolded '{result.ClassName}' ({result.FxId}) with {result.GeneratedFiles.Count} file(s)."
                    : $"Failed to scaffold '{result.ClassName}'.",
                data: payload,
                errorsWithFix: errorsWithFix,
                warnings: result.Warnings,
                nextSteps: nextSteps,
                topLevelExtras: payload);
        }

        private static void ExecuteBakePrefab(Dictionary<string, object> args, QueuedHttpTask task) {
            if (!EnsureReadyForCapture(task, "bake_prefab", args)) {
                return;
            }

            task.StatusCode = 200;
            task.ResponseJson = ExecuteBakePrefabJson(args);
        }

        internal static string ExecuteBakePrefabJson(Dictionary<string, object> args) {
            var warnings = new List<string>(2);
            string fxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            string outputFolder = GetString(args, "outputFolder", IsoFxPrefabBaker.DefaultOutputRoot);
            float scale = GetFloat(args, "scale", 1f);
            bool requireAuditPass = GetBool(args, "requireAuditPass", true);

            IFxDefinition definition = IsoFxOffscreenRenderer.ResolveDefinitionOrThrow(fxId);
            FxBakeResult result = IsoFxPrefabBaker.BakeDefinition(definition, new FxBakeOptions {
                OutputRootFolder = outputFolder,
                PaletteOverride = null,
                Scale = scale,
                RequireAuditPass = requireAuditPass
            });

            var matList = new List<object>(result.MaterialAssetPaths.Count);
            for (int i = 0; i < result.MaterialAssetPaths.Count; i++) {
                matList.Add(result.MaterialAssetPaths[i]);
            }

            var meshList = new List<object>(result.MeshAssetPaths.Count);
            for (int i = 0; i < result.MeshAssetPaths.Count; i++) {
                meshList.Add(result.MeshAssetPaths[i]);
            }

            var texList = new List<object>(result.TextureAssetPaths.Count);
            for (int i = 0; i < result.TextureAssetPaths.Count; i++) {
                texList.Add(result.TextureAssetPaths[i]);
            }

            var warnList = new List<object>(result.Warnings.Count);
            for (int i = 0; i < result.Warnings.Count; i++) {
                warnList.Add(result.Warnings[i]);
                warnings.Add(result.Warnings[i]);
            }

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "bakeCompatible", result.BakeCompatible },
                { "fxId", result.FxId },
                { "prefabPath", result.PrefabAssetPath },
                { "outputPath", result.PrefabAssetPath },
                { "materialPaths", matList },
                { "meshPaths", meshList },
                { "texturePaths", texList },
                { "bakeWarnings", warnList }
            };

            var errorsWithFix = new List<object>();
            if (!result.Success) {
                errorsWithFix.Add(MakeErrorWithFix(
                    "FX_BAKE_FAILED",
                    $"Failed to bake prefab for '{result.FxId}'.",
                    "Run get_fx_status with includeSimMetrics=true and auditProfile='Strict' to fix audit issues before baking."));
            }

            return BuildAciEnvelopeJson(
                ok: result.Success,
                status: result.Success ? "completed" : "bake_failed",
                summary: result.Success
                    ? $"Baked '{result.FxId}' prefab to '{result.PrefabAssetPath}'."
                    : $"Failed to bake prefab for '{result.FxId}'.",
                data: payload,
                errorsWithFix: errorsWithFix,
                warnings: warnings,
                topLevelExtras: payload);
        }

        private static bool EnsureReadyForCapture(QueuedHttpTask task, string retryAction, Dictionary<string, object> args) {
            if (!IsoFxCompileStateTracker.IsEditorReadyAfterReload ||
                EditorApplication.isCompiling ||
                EditorApplication.isUpdating ||
                IsoFxCompileStateTracker.IsCompiling ||
                IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    status: "reloading",
                    jobId: null,
                    retryAction: retryAction,
                    reason: "Unity Editor is currently compiling, updating assets, or reloading assemblies.",
                    retryPayload: args);
                return false;
            }

            if (IsoFxCompileStateTracker.LastCompileFailed) {
                List<string> compileErrors = IsoFxCompileStateTracker.GetLastCompileErrors();
                var errorObjects = new List<object>(compileErrors.Count);
                var errorsWithFix = new List<object>(compileErrors.Count);
                for (int i = 0; i < compileErrors.Count; i++) {
                    errorObjects.Add(compileErrors[i]);
                    errorsWithFix.Add(MakeErrorWithFix(
                        "FX_COMPILE_FAILED",
                        compileErrors[i],
                        "Fix the C# compiler error and re-run apply_and_verify or compile_and_audit."));
                }

                task.StatusCode = 409;
                task.ResponseJson = BuildAciEnvelopeJson(
                    ok: false,
                    status: "compile_failed",
                    summary: $"Unity C# compilation failed with {compileErrors.Count} error(s).",
                    data: new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "compilerErrors", errorObjects }
                    },
                    errorsWithFix: errorsWithFix,
                    nextSteps: new List<object> {
                        MakeNextStep(
                            "apply_and_verify",
                            "Fix compiler errors and re-apply the FX source files.",
                            new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "fxId", GetString(args, "fxId", "<fx_id>") },
                                { "auditProfile", "Strict" }
                            })
                    },
                    topLevelExtras: new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "error", "Unity C# compilation failed." },
                        { "compilerErrors", errorObjects }
                    });
                return false;
            }

            return true;
        }

        private static void ExecuteCompileAndAudit(Dictionary<string, object> args, QueuedHttpTask task) {
            var warnings = new List<string>(2);
            string fxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: true);
            if (!ValidateCompileAndAuditFxIdFormat(fxId, out int fmtStatus, out string fmtCode, out string fmtErr, out string fmtFix)) {
                task.StatusCode = fmtStatus;
                task.ResponseJson = BuildErrorEnvelopeJson(
                    status: "validation_failed",
                    summary: fmtErr,
                    code: fmtCode,
                    message: fmtErr,
                    fix: fmtFix,
                    warnings: warnings,
                    nextSteps: new List<object> {
                        MakeNextStep("list_fx_assets", "List valid FX definitions.", new Dictionary<string, object>(StringComparer.Ordinal))
                    });
                return;
            }

            bool isWildcard = string.Equals(fxId, "*", StringComparison.Ordinal);
            IFxDefinition existingDef = !isWildcard ? FxAuditorRunner.FindDefinitionById(fxId) : null;
            string candidateFile = !isWildcard && existingDef == null
                ? IsoFxCompileStateTracker.FindCandidateDefinitionFile(fxId)
                : null;

            if (!isWildcard && existingDef == null && string.IsNullOrEmpty(candidateFile)) {
                task.StatusCode = 404;
                string msg = $"No compiled IFxDefinition or source file matched fxId '{fxId}'.";
                task.ResponseJson = BuildErrorEnvelopeJson(
                    status: "not_found",
                    summary: msg,
                    code: "FX_DEFINITION_NOT_FOUND",
                    message: msg,
                    fix: "Call list_fx_assets to inspect available FX IDs/class names or scaffold_fx to create a new FX.",
                    warnings: warnings,
                    nextSteps: new List<object> {
                        MakeNextStep("list_fx_assets", "Inspect existing FX definitions.", new Dictionary<string, object>(StringComparer.Ordinal))
                    },
                    topLevelExtras: new Dictionary<string, object>(StringComparer.Ordinal) { { "fxId", fxId } });
                return;
            }

            string jobId = GetString(args, "jobId", string.Empty);
            if (string.IsNullOrWhiteSpace(jobId)) {
                jobId = Guid.NewGuid().ToString("N");
            }

            uint seed = GetUInt(args, "seed", 1234u);
            bool refreshAssets = GetBool(args, "refreshAssets", true);
            bool includeMilestoneStrip = GetBool(args, "includeMilestoneStrip", false);
            bool autoCaptureIsolatedTracks = GetBool(args, "autoCaptureIsolatedTracks", false);
            FxAuditProfile auditProfile = ParseAuditProfile(args, warnings, FxAuditProfile.Strict);

            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                IsoFxCompileStateTracker.WriteJobStateFile(jobId, "queued", fxId);
                IsoFxCompileStateTracker.SetPendingAuditJob(
                    jobId,
                    fxId,
                    seed,
                    includeMilestoneStrip: includeMilestoneStrip,
                    autoCaptureIsolatedTracks: autoCaptureIsolatedTracks,
                    needsRefresh: refreshAssets,
                    compileStatus: IsoFxCompileStateTracker.IsAwaitingAssemblyReload ? "reloading" : "compiling");
            } else {
                IsoFxCompileStateTracker.QueueAsyncAuditJob(
                    jobId,
                    fxId,
                    seed,
                    refreshAssets,
                    includeMilestoneStrip,
                    autoCaptureIsolatedTracks);
            }

            var data = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "jobId", jobId },
                { "fxId", fxId },
                { "seed", seed },
                { "auditProfile", auditProfile.ToString() },
                { "pollEndpoint", "POST /rpc/get_job_status" }
            };
            var nextSteps = new List<object> {
                MakeNextStep(
                    "get_job_status",
                    "Poll until compile and audit complete.",
                    new Dictionary<string, object>(StringComparer.Ordinal) { { "jobId", jobId } })
            };

            task.StatusCode = 202;
            task.ResponseJson = BuildAciEnvelopeJson(
                ok: true,
                status: "queued",
                summary: $"Queued compile_and_audit job '{jobId}' for '{fxId}' (profile={auditProfile}).",
                data: data,
                warnings: warnings,
                nextSteps: nextSteps,
                topLevelExtras: new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "jobId", jobId },
                    { "fxId", fxId },
                    { "auditProfile", auditProfile.ToString() },
                    { "pollEndpoint", "POST /rpc/get_job_status" }
                });
        }

        private static void ExecuteLiveUpdateUniforms(Dictionary<string, object> args, QueuedHttpTask task) {
            if (!EnsureReadyForCapture(task, "live_update_uniforms", args)) {
                return;
            }

            var warnings = new List<string>(2);
            string requestedFxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            string defaultTrackName = GetString(args, "trackName", null);
            if (string.IsNullOrWhiteSpace(defaultTrackName)) {
                defaultTrackName = null;
            }

            IsoFxPreviewWindow targetWindow = IsoFxPreviewWindow.FindOpenWindowForFx(requestedFxId);
            if (targetWindow == null) {
                string msg = string.IsNullOrWhiteSpace(requestedFxId)
                    ? "No IsoFxPreviewWindow with a mounted FX instance is currently open."
                    : $"No open IsoFxPreviewWindow matched fxId '{requestedFxId}'.";
                task.StatusCode = 404;
                task.ResponseJson = BuildErrorEnvelopeJson(
                    status: "not_found",
                    summary: msg,
                    code: "FX_PREVIEW_WINDOW_NOT_OPEN",
                    message: msg,
                    fix: "Open FxStudio/FX Preview Window and select the target FX before calling live_update_uniforms.",
                    warnings: warnings,
                    nextSteps: new List<object> {
                        MakeNextStep(
                            "render",
                            "Use offscreen render if interactive preview window is not open.",
                            new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "fxId", string.IsNullOrWhiteSpace(requestedFxId) ? "<fx_id>" : requestedFxId },
                                { "mode", "frame" },
                                { "autoFrameBounds", true }
                            })
                    });
                return;
            }

            var applied = new List<object>();
            var errors = new List<string>();
            var errorsWithFix = new List<object>();

            void ApplySingleUniform(string uName, string uType, object uVal, string uTrack) {
                if (string.IsNullOrWhiteSpace(uName)) {
                    const string missingNameErr = "Uniform entry is missing 'name'.";
                    errors.Add(missingNameErr);
                    errorsWithFix.Add(MakeErrorWithFix(
                        "FX_INVALID_UNIFORM_ENTRY",
                        missingNameErr,
                        "Provide { name, type, value, trackName? } for each uniform entry."));
                    return;
                }

                string cleanName = uName.Trim();
                string resolvedTrack = !string.IsNullOrWhiteSpace(uTrack) ? uTrack.Trim() : defaultTrackName;
                string normalizedType = NormalizeUniformType(uType, uVal);

                float floatVal = 0f;
                int intVal = 0;
                Vector4 vecVal = Vector4.zero;
                Color colorVal = Color.white;
                object serializedVal = null;

                try {
                    switch (normalizedType) {
                        case "float":
                            floatVal = Convert.ToSingle(uVal, CultureInfo.InvariantCulture);
                            serializedVal = floatVal;
                            break;

                        case "int":
                            intVal = Convert.ToInt32(uVal, CultureInfo.InvariantCulture);
                            serializedVal = intVal;
                            break;

                        case "color":
                            colorVal = ParseColorObject(uVal);
                            serializedVal = new List<object> { colorVal.r, colorVal.g, colorVal.b, colorVal.a };
                            break;

                        case "vector":
                            vecVal = ParseVector4Object(uVal);
                            serializedVal = new List<object> { vecVal.x, vecVal.y, vecVal.z, vecVal.w };
                            break;

                        default: {
                            string badTypeMsg = $"Unsupported uniform type '{uType}' for '{cleanName}'. Use 'float', 'int', 'color', or 'vector'.";
                            errors.Add(badTypeMsg);
                            errorsWithFix.Add(MakeErrorWithFix(
                                "FX_INVALID_UNIFORM_TYPE",
                                badTypeMsg,
                                "Set type to 'float', 'int', 'color', or 'vector'.",
                                track: resolvedTrack ?? string.Empty));
                            return;
                        }
                    }

                    bool ok = targetWindow.ApplyLiveUniformOverride(
                        cleanName,
                        resolvedTrack,
                        normalizedType,
                        floatVal,
                        intVal,
                        vecVal,
                        colorVal,
                        out string applyError);

                    if (!ok) {
                        string errMsg = !string.IsNullOrWhiteSpace(applyError)
                            ? applyError
                            : $"Failed to apply uniform '{cleanName}'.";
                        errors.Add(errMsg);
                        errorsWithFix.Add(MakeErrorWithFix(
                            "FX_UNIFORM_APPLY_FAILED",
                            errMsg,
                            "Verify the property name exists on the FX shader/track and the preview instance is mounted.",
                            track: resolvedTrack ?? string.Empty));
                        return;
                    }

                    applied.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "name", cleanName },
                        { "type", normalizedType },
                        { "value", serializedVal },
                        { "trackName", resolvedTrack ?? string.Empty }
                    });
                } catch (Exception ex) {
                    string errMsg = $"Failed to parse/apply uniform '{cleanName}': {ex.Message}";
                    errors.Add(errMsg);
                    errorsWithFix.Add(MakeErrorWithFix(
                        "FX_UNIFORM_PARSE_FAILED",
                        errMsg,
                        "For 'color', pass '#RRGGBB', '#RRGGBBAA', [r,g,b(,a)], or {r,g,b,a}. For 'vector', pass [x,y,z,w] or {x,y,z,w}.",
                        track: resolvedTrack ?? string.Empty));
                }
            }

            if (args.TryGetValue("uniforms", out object uniformsObj) && uniformsObj is List<object> uniformList) {
                for (int i = 0; i < uniformList.Count; i++) {
                    if (uniformList[i] is Dictionary<string, object> uMap) {
                        string name = GetString(uMap, "name", string.Empty);
                        if (string.IsNullOrWhiteSpace(name)) {
                            string legacyName = GetString(uMap, "uniformName", string.Empty);
                            if (!string.IsNullOrWhiteSpace(legacyName)) {
                                AddDeprecationWarning(warnings, "uniformName", "name");
                                name = legacyName;
                            }
                        }

                        string type = GetString(uMap, "type", string.Empty);
                        string track = GetString(uMap, "trackName", defaultTrackName);
                        uMap.TryGetValue("value", out object val);
                        ApplySingleUniform(name, type, val, track);
                    }
                }
            }

            if (args.TryGetValue("values", out object valuesObj) && valuesObj is Dictionary<string, object> valuesMap) {
                AddDeprecationWarning(warnings, "values", "uniforms");
                foreach (KeyValuePair<string, object> kv in valuesMap) {
                    ApplySingleUniform(kv.Key, string.Empty, kv.Value, defaultTrackName);
                }
            }

            string singleName = GetString(args, "name", string.Empty);
            if (string.IsNullOrWhiteSpace(singleName)) {
                string legacySingleName = GetString(args, "uniformName", string.Empty);
                if (!string.IsNullOrWhiteSpace(legacySingleName)) {
                    AddDeprecationWarning(warnings, "uniformName", "name");
                    singleName = legacySingleName;
                }
            }

            if (!string.IsNullOrWhiteSpace(singleName)) {
                AddDeprecationWarning(warnings, "name/value (top-level)", "uniforms");
                string singleType = GetString(args, "type", string.Empty);
                args.TryGetValue("value", out object singleVal);
                ApplySingleUniform(singleName, singleType, singleVal, defaultTrackName);
            }

            if (applied.Count == 0 && errors.Count == 0) {
                const string noUniformErr = "No uniforms provided. Supply a non-empty 'uniforms' array of { name, type, value, trackName? }.";
                errors.Add(noUniformErr);
                errorsWithFix.Add(MakeErrorWithFix(
                    "FX_MISSING_UNIFORMS",
                    noUniformErr,
                    "Send { fxId, uniforms: [{ name: \"_TintColor\", type: \"color\", value: \"#FF8800\" }] }."));
            }

            bool allOk = errors.Count == 0 && applied.Count > 0;
            var errorObjList = new List<object>(errors.Count);
            for (int i = 0; i < errors.Count; i++) {
                errorObjList.Add(errors[i]);
            }

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", requestedFxId },
                { "appliedCount", applied.Count },
                { "applied", applied },
                { "errors", errorObjList }
            };

            string status = allOk ? "completed" : (applied.Count > 0 ? "partial" : "validation_failed");
            task.StatusCode = !allOk && applied.Count == 0 ? 400 : 200;
            task.ResponseJson = BuildAciEnvelopeJson(
                ok: allOk,
                status: status,
                summary: allOk
                    ? $"Applied {applied.Count} live uniform override(s) to '{requestedFxId}'."
                    : $"Live uniform update status '{status}': applied {applied.Count}, failed {errors.Count}.",
                data: payload,
                errorsWithFix: errorsWithFix,
                warnings: warnings,
                topLevelExtras: payload);
        }

        private static string NormalizeUniformType(string rawType, object value) {
            string t = (rawType ?? string.Empty).Trim().ToLowerInvariant();
            switch (t) {
                case "float":
                case "single":
                case "number":
                    return "float";
                case "int":
                case "integer":
                    return "int";
                case "color":
                case "col":
                    return "color";
                case "vector":
                case "vec2":
                case "vec3":
                case "vec4":
                    return "vector";
                case "":
                    if (value is string s && s.TrimStart().StartsWith("#", StringComparison.Ordinal)) {
                        return "color";
                    }

                    if (value is List<object> || value is Dictionary<string, object>) {
                        return "vector";
                    }

                    return "float";
                default:
                    return t;
            }
        }

        private static Color ParseColorObject(object val) {
            if (val is string hex) {
                string trimmed = hex.Trim();
                if (ColorUtility.TryParseHtmlString(trimmed, out Color parsed)) {
                    return parsed;
                }

                throw new FxStudioBuildException($"Invalid color hex string '{trimmed}'. Use #RRGGBB or #RRGGBBAA.");
            }

            if (val is List<object> arr && arr.Count >= 3) {
                float r = Convert.ToSingle(arr[0], CultureInfo.InvariantCulture);
                float g = Convert.ToSingle(arr[1], CultureInfo.InvariantCulture);
                float b = Convert.ToSingle(arr[2], CultureInfo.InvariantCulture);
                float a = arr.Count >= 4 ? Convert.ToSingle(arr[3], CultureInfo.InvariantCulture) : 1f;
                return new Color(r, g, b, a);
            }

            if (val is Dictionary<string, object> map) {
                float r = GetFloat(map, "r", 1f);
                float g = GetFloat(map, "g", 1f);
                float b = GetFloat(map, "b", 1f);
                float a = GetFloat(map, "a", 1f);
                return new Color(r, g, b, a);
            }

            throw new FxStudioBuildException("Color uniform value must be a hex string (#RRGGBB/#RRGGBBAA), [r,g,b(,a)], or {r,g,b,a}.");
        }

        private static Vector4 ParseVector4Object(object val) {
            if (val is List<object> arr && arr.Count >= 1) {
                float x = Convert.ToSingle(arr[0], CultureInfo.InvariantCulture);
                float y = arr.Count >= 2 ? Convert.ToSingle(arr[1], CultureInfo.InvariantCulture) : 0f;
                float z = arr.Count >= 3 ? Convert.ToSingle(arr[2], CultureInfo.InvariantCulture) : 0f;
                float w = arr.Count >= 4 ? Convert.ToSingle(arr[3], CultureInfo.InvariantCulture) : 0f;
                return new Vector4(x, y, z, w);
            }

            if (val is Dictionary<string, object> map) {
                return new Vector4(
                    GetFloat(map, "x", 0f),
                    GetFloat(map, "y", 0f),
                    GetFloat(map, "z", 0f),
                    GetFloat(map, "w", 0f));
            }

            throw new FxStudioBuildException("Vector uniform value must be [x,y,z,w] or {x,y,z,w}.");
        }

        private static string BuildHealthJsonThreadSafe() {
            List<string> errors = IsoFxCompileStateTracker.GetLastCompileErrors();
            var errorList = new List<object>(errors.Count);
            var errorsWithFix = new List<object>(errors.Count);
            for (int i = 0; i < errors.Count; i++) {
                errorList.Add(errors[i]);
                errorsWithFix.Add(MakeErrorWithFix(
                    "FX_COMPILE_FAILED",
                    errors[i],
                    "Fix the C# compiler error and re-run apply_and_verify or compile_and_audit."));
            }

            bool isCompiling = IsoFxCompileStateTracker.IsCompilingThreadSafe;
            bool isAwaitingReload = IsoFxCompileStateTracker.IsAwaitingAssemblyReload;
            bool isEditorReady = IsoFxCompileStateTracker.IsEditorReadyAfterReload;
            string status = (isCompiling || isAwaitingReload)
                ? "compiling"
                : (IsoFxCompileStateTracker.LastCompileFailed ? "compile_failed" : "ready");

            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "port", s_activePort },
                { "url", ActiveUrl },
                { "daemonPid", s_cachedProcessId },
                { "unityVersion", s_cachedUnityVersion },
                { "projectRoot", IsoFxCompileStateTracker.CachedProjectRoot },
                { "isCompiling", isCompiling },
                { "isAwaitingReload", isAwaitingReload },
                { "isEditorReady", isEditorReady },
                { "lastCompileFailed", IsoFxCompileStateTracker.LastCompileFailed },
                { "compilationGeneration", IsoFxCompileStateTracker.CompilationGeneration },
                { "queuedTasks", TaskQueue.Count },
                { "compilerErrors", errorList },
                { "rendersDir", IsoFxCompileStateTracker.CachedRendersDir }
            };

            return BuildAciEnvelopeJson(
                ok: true,
                status: status,
                summary: $"FxStudio Preview Daemon is '{status}' at {ActiveUrl}.",
                data: map,
                errorsWithFix: errorsWithFix,
                topLevelExtras: map);
        }

        private static void WriteDaemonStateFile(string status) {
            string resolvedStatus = status ?? string.Empty;
            try {
                var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "status", resolvedStatus },
                    { "port", s_activePort },
                    { "lastPort", s_lastBoundPort > 0 ? s_lastBoundPort : DefaultBasePort },
                    { "url", ActiveUrl },
                    { "pid", s_cachedProcessId },
                    { "unityVersion", s_cachedUnityVersion },
                    { "projectRoot", IsoFxCompileStateTracker.CachedProjectRoot },
                    { "rendersDir", IsoFxCompileStateTracker.CachedRendersDir },
                    { "updatedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) }
                };

                string statePath = Path.Combine(IsoFxCompileStateTracker.GetStateDirectory(), "daemon-state.json");
                IsoFxCompileStateTracker.AtomicWriteText(statePath, FxJson.Stringify(map, pretty: true));
                s_lastWrittenStateStatus = resolvedStatus;
            } catch (IOException ex) {
                Debug.LogWarning($"[IsoFx.MCP] Failed to write daemon-state.json: {ex.Message}");
            } catch (UnauthorizedAccessException ex) {
                Debug.LogWarning($"[IsoFx.MCP] Failed to write daemon-state.json: {ex.Message}");
            }
        }

        internal static string GetFxIdCanonical(
            Dictionary<string, object> dict,
            List<string> warnings,
            bool allowClassNameFallback) {
            if (dict == null) {
                return string.Empty;
            }

            string canonical = GetString(dict, "fxId", string.Empty);
            if (!string.IsNullOrWhiteSpace(canonical)) {
                return canonical.Trim();
            }

            string idAlias = GetString(dict, "id", string.Empty);
            if (!string.IsNullOrWhiteSpace(idAlias)) {
                AddDeprecationWarning(warnings, "id", "fxId");
                return idAlias.Trim();
            }

            string defAlias = GetString(dict, "definitionId", string.Empty);
            if (!string.IsNullOrWhiteSpace(defAlias)) {
                AddDeprecationWarning(warnings, "definitionId", "fxId");
                return defAlias.Trim();
            }

            if (allowClassNameFallback) {
                string className = GetString(dict, "className", string.Empty);
                if (!string.IsNullOrWhiteSpace(className)) {
                    return className.Trim();
                }

                string fxClassAlias = GetString(dict, "fxClassName", string.Empty);
                if (!string.IsNullOrWhiteSpace(fxClassAlias)) {
                    AddDeprecationWarning(warnings, "fxClassName", "className");
                    return fxClassAlias.Trim();
                }
            }

            return string.Empty;
        }

        internal static FxAuditProfile ParseAuditProfile(
            Dictionary<string, object> dict,
            List<string> warnings,
            FxAuditProfile defaultProfile = FxAuditProfile.Strict) {
            string raw = GetString(dict, "auditProfile", string.Empty);
            if (string.IsNullOrWhiteSpace(raw)) {
                return defaultProfile;
            }

            string trimmed = raw.Trim();
            if (string.Equals(trimmed, "Strict", StringComparison.OrdinalIgnoreCase)) {
                return FxAuditProfile.Strict;
            }

            if (string.Equals(trimmed, "PreviewPreference", StringComparison.OrdinalIgnoreCase)) {
                return FxAuditProfile.PreviewPreference;
            }

            throw new FxStudioBuildException(
                $"Invalid auditProfile '{raw}'. Valid options: Strict, PreviewPreference.");
        }

        internal static string GetString(Dictionary<string, object> dict, string key, string fallback) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return val.ToString();
            }

            return fallback;
        }

        internal static int GetInt(Dictionary<string, object> dict, string key, int fallback) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return Convert.ToInt32(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        internal static int? GetNullableInt(Dictionary<string, object> dict, string key) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return Convert.ToInt32(val, CultureInfo.InvariantCulture);
            }

            return null;
        }

        internal static uint GetUInt(Dictionary<string, object> dict, string key, uint fallback) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return Convert.ToUInt32(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        internal static float GetFloat(Dictionary<string, object> dict, string key, float fallback) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return Convert.ToSingle(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        internal static float? GetNullableFloat(Dictionary<string, object> dict, string key) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return Convert.ToSingle(val, CultureInfo.InvariantCulture);
            }

            return null;
        }

        internal static bool GetBool(Dictionary<string, object> dict, string key, bool fallback) {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null) {
                return Convert.ToBoolean(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        internal static int[] GetIntArray(Dictionary<string, object> dict, string key) {
            if (dict == null || !dict.TryGetValue(key, out object val) || val == null) {
                return null;
            }

            if (val is List<object> list && list.Count > 0) {
                var arr = new int[list.Count];
                for (int i = 0; i < list.Count; i++) {
                    arr[i] = Convert.ToInt32(list[i], CultureInfo.InvariantCulture);
                }

                return arr;
            }

            return null;
        }

        internal static float[] GetFloatArray(Dictionary<string, object> dict, string key) {
            if (dict == null || !dict.TryGetValue(key, out object val) || val == null) {
                return null;
            }

            if (val is List<object> list) {
                if (list.Count == 0) {
                    return Array.Empty<float>();
                }

                var arr = new float[list.Count];
                for (int i = 0; i < list.Count; i++) {
                    if (list[i] == null || list[i] is bool || list[i] is string) {
                        throw new FxStudioBuildException($"'{key}' element[{i}] must be a finite number.");
                    }

                    arr[i] = Convert.ToSingle(list[i], CultureInfo.InvariantCulture);
                }

                return arr;
            }

            if (!(val is string) && !(val is bool)) {
                return new[] { Convert.ToSingle(val, CultureInfo.InvariantCulture) };
            }

            throw new FxStudioBuildException($"'{key}' must be an array of numbers.");
        }

        internal static string[] GetStringArray(Dictionary<string, object> dict, string key) {
            if (dict == null || !dict.TryGetValue(key, out object val) || val == null) {
                return null;
            }

            if (val is List<object> list && list.Count > 0) {
                var arr = new string[list.Count];
                for (int i = 0; i < list.Count; i++) {
                    arr[i] = list[i] != null ? list[i].ToString() : string.Empty;
                }

                return arr;
            }

            return null;
        }
    }
}
