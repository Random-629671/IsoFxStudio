using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public static class IsoFxBatchmodeEntry {
        public static void Execute() {
            string requestFile = GetCommandLineArg("-isofxRequestFile");
            string responseFile = GetCommandLineArg("-isofxResponseFile");
            int exitCode = 0;
            string responseJson = "{}";

            try {
                if (string.IsNullOrWhiteSpace(requestFile) || !File.Exists(requestFile)) {
                    throw new FxStudioBuildException($"Missing or unreadable -isofxRequestFile: '{requestFile}'.");
                }

                string rawReq = File.ReadAllText(requestFile, Encoding.UTF8);
                Dictionary<string, object> reqMap = FxJson.ParseObject(rawReq)
                    ?? throw new FxStudioBuildException("Invalid JSON in -isofxRequestFile.");

                string action = IsoFxPreviewDaemon.GetString(reqMap, "action", string.Empty);
                Dictionary<string, object> args = reqMap.TryGetValue("args", out object argsObj) && argsObj is Dictionary<string, object> parsedArgs
                    ? parsedArgs
                    : reqMap;

                responseJson = DispatchBatchAction(action, args, out int statusCode);
                if (statusCode >= 400) {
                    exitCode = 1;
                }
            } catch (Exception ex) {
                exitCode = 1;
                responseJson = FxJson.Stringify(new Dictionary<string, object> {
                    { "success", false },
                    { "error", ex.Message },
                    { "stackTrace", ex.StackTrace ?? string.Empty }
                }, pretty: true);
                Debug.LogError($"[IsoFx.Batchmode] Execution failed: {ex}");
            } finally {
                ShaderRecipeRegistry.CleanupCachedMaterials();
                if (!string.IsNullOrWhiteSpace(responseFile)) {
                    try {
                        IsoFxCompileStateTracker.AtomicWriteText(responseFile, responseJson);
                    } catch (Exception writeEx) {
                        exitCode = 1;
                        Debug.LogError($"[IsoFx.Batchmode] Failed to write response file '{responseFile}': {writeEx}");
                    }
                }

                if (Application.isBatchMode) {
                    EditorApplication.Exit(exitCode);
                }
            }
        }

        private static string DispatchBatchAction(string action, Dictionary<string, object> args, out int statusCode) {
            statusCode = 200;
            switch ((action ?? string.Empty).Trim().ToLowerInvariant()) {
                case "compile_and_audit": {
                    string fxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty);
                    uint seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u);
                    bool includeMilestoneStrip = IsoFxPreviewDaemon.GetBool(args, "includeMilestoneStrip", false);
                    bool autoCaptureIsolatedTracks = IsoFxPreviewDaemon.GetBool(args, "autoCaptureIsolatedTracks", false);
                    return IsoFxCompileStateTracker.ExecuteAuditJsonForRequest(
                        fxId,
                        seed,
                        includeMilestoneStrip,
                        autoCaptureIsolatedTracks);
                }

                case "get_fx_status":
                    return IsoFxPreviewDaemon.ExecuteGetFxStatusJson(args, out statusCode);

                case "list_fx_assets":
                    return IsoFxPreviewDaemon.ExecuteListFxAssetsJson(args, out statusCode);

                case "read_fx_asset":
                    return IsoFxPreviewDaemon.ExecuteReadFxAssetJson(args, out statusCode);

                case "write_fx_asset":
                    return IsoFxPreviewDaemon.ExecuteWriteFxAssetJson(args, defaultRefreshAssets: false, out statusCode);

                case "write_fx_assets_batch":
                    return IsoFxPreviewDaemon.ExecuteWriteFxAssetsBatchJson(args, defaultRefreshAssets: false, out statusCode);

                case "delete_fx_asset":
                    return IsoFxPreviewDaemon.ExecuteDeleteFxAssetJson(args, defaultRefreshAssets: false, out statusCode);

                case "sync_custom_assets":
                    return IsoFxPreviewDaemon.ExecuteSyncCustomAssetsJson(args, out statusCode);

                case "generate_custom_shader":
                    return IsoFxPreviewDaemon.ExecuteGenerateCustomShaderJson(args, out statusCode);

                case "capture_all": {
                    var req = new CaptureAllRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "EWNS"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        Frames = IsoFxPreviewDaemon.GetIntArray(args, "frames"),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 30f),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 512),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureAll(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_at_frame": {
                    var req = new CaptureAtFrameRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Frame = IsoFxPreviewDaemon.GetInt(args, "frame", 6),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 30f),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        DiagnosticMode = IsoFxPreviewDaemon.GetString(args, "diagnosticMode", "Beauty"),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        Resolution = IsoFxPreviewDaemon.GetInt(args, "resolution", 1024),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureAtFrame(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_timeline_strip": {
                    var req = new CaptureTimelineStripRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        StartFrame = IsoFxPreviewDaemon.GetInt(args, "startFrame", 0),
                        EndFrame = IsoFxPreviewDaemon.GetNullableInt(args, "endFrame"),
                        Step = IsoFxPreviewDaemon.GetInt(args, "step", 3),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 30f),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 384),
                        MaxTiles = IsoFxPreviewDaemon.GetInt(args, "maxTiles", 16),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureTimelineStrip(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_window": {
                    var req = new CaptureWindowRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        StartTime = IsoFxPreviewDaemon.GetFloat(args, "startTime", 0f),
                        EndTime = IsoFxPreviewDaemon.GetNullableFloat(args, "endTime"),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 60f),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        DiagnosticMode = IsoFxPreviewDaemon.GetString(args, "diagnosticMode", "Beauty"),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 384),
                        MaxTiles = IsoFxPreviewDaemon.GetInt(args, "maxTiles", 24),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureWindow(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_anomalies": {
                    var req = new CaptureAnomaliesRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 384),
                        MaxAnomalies = IsoFxPreviewDaemon.GetInt(args, "maxAnomalies", 5),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureAnomalies(req).ToJsonDictionary(), pretty: true);
                }

                case "export_contact_sheet": {
                    var req = new ExportContactSheetRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", true),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 2.0f),
                        Milestones = IsoFxPreviewDaemon.GetFloatArray(args, "milestones"),
                        Columns = IsoFxPreviewDaemon.GetInt(args, "columns", 0),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 512),
                        MaxTiles = IsoFxPreviewDaemon.GetInt(args, "maxTiles", 36),
                        IncludeDebugOverlays = IsoFxPreviewDaemon.GetBool(args, "includeDebugOverlays", false),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        OutputPath = IsoFxPreviewDaemon.GetString(args, "outputPath", null),
                        OutputDirectory = IsoFxPreviewDaemon.GetString(args, "outputDirectory", null)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.ExportContactSheet(req).ToJsonDictionary(), pretty: true);
                }

                case "export_mp4":
                case "export_comparison_video": {
                    var req = new ExportComparisonVideoRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        Fps = IsoFxPreviewDaemon.GetNullableFloat(args, "fps"),
                        Speeds = IsoFxPreviewDaemon.GetFloatArray(args, "speeds") ?? IsoFxPreviewDaemon.GetFloatArray(args, "speed"),
                        VideoMode = IsoFxPreviewDaemon.GetString(args, "videoMode", "DebugComparison"),
                        ShowCleanWatermark = IsoFxPreviewDaemon.GetBool(args, "showCleanWatermark", true),
                        Resolution = IsoFxPreviewDaemon.GetInt(args, "resolution", 768),
                        IncludeRealtimePass = IsoFxPreviewDaemon.GetBool(args, "includeRealtimePass", true),
                        IncludeHalfSpeedDebugPass = IsoFxPreviewDaemon.GetBool(args, "includeHalfSpeedDebugPass", true),
                        IncludeDebugBounds = IsoFxPreviewDaemon.GetBool(args, "includeDebugBounds", true),
                        IncludeDebugTrackBoxes = IsoFxPreviewDaemon.GetBool(args, "includeDebugTrackBoxes", true),
                        IncludeDebugOverdraw = IsoFxPreviewDaemon.GetBool(args, "includeDebugOverdraw", true),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        OutputPath = IsoFxPreviewDaemon.GetString(args, "outputPath", null),
                        OutputDirectory = IsoFxPreviewDaemon.GetString(args, "outputDirectory", null)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.ExportComparisonVideo(req).ToJsonDictionary(), pretty: true);
                }

                case "export_debug": {
                    var req = new ExportDebugForModelRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", true),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 1.0f),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 768),
                        MaxTiles = IsoFxPreviewDaemon.GetInt(args, "maxTiles", 36),
                        Columns = IsoFxPreviewDaemon.GetInt(args, "columns", 0),
                        IncludeDebugOverlays = IsoFxPreviewDaemon.GetBool(args, "includeDebugOverlays", true),
                        IncludeDiagnosticQuad = IsoFxPreviewDaemon.GetBool(args, "includeDiagnosticQuad", true),
                        IncludeTelemetryJson = IsoFxPreviewDaemon.GetBool(args, "includeTelemetryJson", true),
                        IncludeLowFpsVideo = IsoFxPreviewDaemon.GetBool(args, "includeLowFpsVideo", false),
                        Speeds = IsoFxPreviewDaemon.GetFloatArray(args, "speeds") ?? IsoFxPreviewDaemon.GetFloatArray(args, "speed"),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        OutputDirectory = IsoFxPreviewDaemon.GetString(args, "outputDirectory", null)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.ExportDebugForModel(req).ToJsonDictionary(), pretty: true);
                }

                case "export_showcase_reel": {
                    var req = new ExportShowcaseReelRequest {
                        FxIds = IsoFxPreviewDaemon.GetStringArray(args, "fxIds"),
                        Width = IsoFxPreviewDaemon.GetInt(args, "width", 1920),
                        Height = IsoFxPreviewDaemon.GetInt(args, "height", 1080),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 60f),
                        Speeds = IsoFxPreviewDaemon.GetFloatArray(args, "speeds") ?? IsoFxPreviewDaemon.GetFloatArray(args, "speed"),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "CinematicArena"),
                        AntiAliasing = IsoFxPreviewDaemon.GetString(args, "antiAliasing", "Msaa4x"),
                        TransitionSeconds = IsoFxPreviewDaemon.GetFloat(args, "transitionSeconds", 0.25f),
                        ShowLowerThirdLabel = IsoFxPreviewDaemon.GetBool(args, "showLowerThirdLabel", true),
                        IncludeAudioTrack = IsoFxPreviewDaemon.GetBool(args, "includeAudioTrack", true),
                        EnableShowcaseCameraDynamics = IsoFxPreviewDaemon.GetBool(args, "enableShowcaseCameraDynamics", true),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", true),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        OutputPath = IsoFxPreviewDaemon.GetString(args, "outputPath", null),
                        OutputDirectory = IsoFxPreviewDaemon.GetString(args, "outputDirectory", null)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.ExportShowcaseReel(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_act": {
                    var req = new CaptureActRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        ActPreset = IsoFxPreviewDaemon.GetString(args, "actPreset", "MeleeStrike"),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", false),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 30f),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 448),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureAct(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_custom_shapes": {
                    var req = new CaptureCustomShapesRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 320),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureCustomShapes(req).ToJsonDictionary(), pretty: true);
                }

                case "capture_tracks_isolated": {
                    var req = new CaptureTracksIsolatedRequest {
                        FxId = IsoFxPreviewDaemon.GetString(args, "fxId", string.Empty),
                        Frame = IsoFxPreviewDaemon.GetInt(args, "frame", -1),
                        TimeSeconds = IsoFxPreviewDaemon.GetNullableFloat(args, "timeSeconds"),
                        Fps = IsoFxPreviewDaemon.GetFloat(args, "fps", 30f),
                        Perspective = IsoFxPreviewDaemon.GetString(args, "perspective", "TopDownIso"),
                        Distance = IsoFxPreviewDaemon.GetFloat(args, "distance", 8.0f),
                        FovOverride = IsoFxPreviewDaemon.GetFloat(args, "fovOverride", 0f),
                        AutoFrameBounds = IsoFxPreviewDaemon.GetBool(args, "autoFrameBounds", true),
                        ShowStage = IsoFxPreviewDaemon.GetBool(args, "showStage", true),
                        IncludeCompositeTile = IsoFxPreviewDaemon.GetBool(args, "includeCompositeTile", true),
                        OnlyVisibleTracks = IsoFxPreviewDaemon.GetBool(args, "onlyVisibleTracks", true),
                        TrackTags = IsoFxPreviewDaemon.GetStringArray(args, "trackTags"),
                        Lighting = IsoFxPreviewDaemon.GetString(args, "lighting", "Auto"),
                        Seed = IsoFxPreviewDaemon.GetUInt(args, "seed", 1234u),
                        TileSize = IsoFxPreviewDaemon.GetInt(args, "tileSize", 384),
                        MaxTiles = IsoFxPreviewDaemon.GetInt(args, "maxTiles", 20),
                        AttachInlineImage = IsoFxPreviewDaemon.GetBool(args, "attachInlineImage", true)
                    };
                    return FxJson.Stringify(IsoFxOffscreenRenderer.CaptureTracksIsolated(req).ToJsonDictionary(), pretty: true);
                }

                case "inspect_api_and_catalog": {
                    string query = IsoFxPreviewDaemon.GetString(args, "query", null);
                    string section = IsoFxPreviewDaemon.GetString(args, "section", null);
                    return IsoFxOffscreenRenderer.InspectApiAndCatalog(query, section);
                }

                case "inspect_definition_source":
                    return IsoFxPreviewDaemon.ExecuteInspectDefinitionSourceJson(args, out statusCode);

                case "scaffold_fx":
                    return IsoFxPreviewDaemon.ExecuteScaffoldFxJson(args, defaultRefreshAssets: false);

                case "bake_prefab":
                    return IsoFxPreviewDaemon.ExecuteBakePrefabJson(args);

                case "health":
                    return FxJson.Stringify(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "ok", true },
                        { "status", "ready" },
                        { "mode", "batchmode" },
                        { "unityVersion", Application.unityVersion },
                        { "projectRoot", IsoFxCompileStateTracker.CachedProjectRoot },
                        { "rendersDir", IsoFxCompileStateTracker.CachedRendersDir }
                    }, pretty: true);

                default:
                    throw new FxStudioBuildException($"Unsupported batchmode action '{action}'.");
            }
        }

        private static string GetCommandLineArg(string flag) {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}