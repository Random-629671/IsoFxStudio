using System;
using System.Collections.Generic;
using FxStudio.Editor.Auditor;

namespace FxStudio.Editor.Mcp {
    public enum CapturePerspectiveGroup {
        EWNS = 0,
        TopDownIso = 1,
        Player = 2,
        Isometric4Corners = 3,
        OrthoTop = 4,
        SideElevation = 5,
        EWNS_East = 6,
        EWNS_West = 7,
        EWNS_North = 8,
        EWNS_South = 9,
        CinematicShowcase = 10
    }

    public sealed class CaptureAllRequest {
        public string FxId;
        public string Perspective = "EWNS";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public int[] Frames;
        public float Fps = 30f;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int TileSize = 512;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class CaptureAtFrameRequest {
        public string FxId;
        public int Frame = 6;
        public float Fps = 30f;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public string DiagnosticMode = "Beauty";
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int Resolution = 1024;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class CaptureTimelineStripRequest {
        public string FxId;
        public int StartFrame = 0;
        public int? EndFrame;
        public int Step = 3;
        public float Fps = 30f;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int TileSize = 384;
        public int MaxTiles = 16;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class CaptureWindowRequest {
        public string FxId;
        public float StartTime = 0f;
        public float? EndTime;
        public float Fps = 60f;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public string DiagnosticMode = "Beauty";
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int TileSize = 384;
        public int MaxTiles = 24;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class CaptureAnomaliesRequest {
        public string FxId;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int TileSize = 384;
        public int MaxAnomalies = 5;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class ExportContactSheetRequest {
        public string FxId;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public float Fps = 2.0f;
        public float[] Milestones;
        public int Columns;
        public int TileSize = 512;
        public int MaxTiles = 36;
        public bool IncludeDebugOverlays;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public string OutputPath;
        public string OutputDirectory;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class ExportComparisonVideoRequest {
        public string FxId;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public float? Fps;
        public float[] Speeds;
        public string VideoMode = "DebugComparison";
        public bool ShowCleanWatermark = true;
        public int Resolution = 768;
        public bool IncludeRealtimePass = true;
        public bool IncludeHalfSpeedDebugPass = true;
        public bool IncludeDebugBounds = true;
        public bool IncludeDebugTrackBoxes = true;
        public bool IncludeDebugOverdraw = true;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public string OutputPath;
        public string OutputDirectory;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class ExportDebugForModelRequest {
        public string FxId;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public float Fps = 1.0f;
        public int TileSize = 768;
        public int MaxTiles = 36;
        public int Columns;
        public bool IncludeDebugOverlays = true;
        public bool IncludeDiagnosticQuad = true;
        public bool IncludeTelemetryJson = true;
        public bool IncludeLowFpsVideo;
        public float[] Speeds;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public string OutputDirectory;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class ExportShowcaseReelRequest {
        public string[] FxIds;
        public int Width = 1920;
        public int Height = 1080;
        public float Fps = 60f;
        public float[] Speeds;
        public string Lighting = "CinematicArena";
        public string AntiAliasing = "Msaa4x";
        public float TransitionSeconds = 0.25f;
        public bool ShowLowerThirdLabel = true;
        public bool IncludeAudioTrack = true;
        public bool EnableShowcaseCameraDynamics = true;
        public bool AutoFrameBounds = true;
        public float FovOverride;
        public bool ShowStage = true;
        public uint Seed = 1234u;
        public string OutputPath;
        public string OutputDirectory;
    }

    public sealed class CaptureActRequest {
        public string FxId;
        public string ActPreset = "MeleeStrike";
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public float Fps = 30f;
        public bool ShowStage = true;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int TileSize = 448;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class CaptureCustomShapesRequest {
        public string FxId;
        public uint Seed = 1234u;
        public int TileSize = 320;
        public bool AttachInlineImage = true;
    }

    public sealed class CaptureTracksIsolatedRequest {
        public string FxId;
        public int Frame = -1;
        public float? TimeSeconds;
        public float Fps = 30f;
        public string Perspective = "TopDownIso";
        public float Distance = 8.0f;
        public float FovOverride;
        public bool AutoFrameBounds = true;
        public bool ShowStage = true;
        public bool IncludeCompositeTile = true;
        public bool OnlyVisibleTracks = true;
        public string[] TrackTags;
        public string Lighting = "Auto";
        public uint Seed = 1234u;
        public int TileSize = 384;
        public int MaxTiles = 20;
        public bool AttachInlineImage = true;
        public FxAuditProfile AuditProfile = FxAuditProfile.Strict;
    }

    public sealed class CaptureOutput {
        public const string MetadataKeyTracks = "tracks";
        public const string MetadataKeyAnomalies = "anomalies";
        public const string MetadataKeyTrackLifecycles = "trackLifecycles";
        public const string MetadataKeyAnomaliesSuppressed = "anomaliesSuppressed";

        public bool Success;
        public string Action;
        public string FxId;
        public string FilePath;
        public string McpPreviewPath;
        public string McpPreviewMimeType;
        public int Width;
        public int Height;
        public string Perspective;
        public string DiagnosticMode;
        public string Lighting;
        public uint Seed;
        public float Duration;
        public int FrameCount;
        public bool AnomaliesSuppressed;
        public Dictionary<string, object> ExtraMetadata = new Dictionary<string, object>(StringComparer.Ordinal);

        public void SetTrackTelemetry(
            List<object> tracks,
            List<object> anomalies,
            List<object> trackLifecycles = null,
            bool anomaliesSuppressed = false) {
            bool isCaptureAnomalies = string.Equals(Action, "captureAnomalies", StringComparison.OrdinalIgnoreCase);
            bool suppressed = anomaliesSuppressed && !isCaptureAnomalies;
            AnomaliesSuppressed = suppressed;
            ExtraMetadata[MetadataKeyTracks] = tracks ?? new List<object>(0);
            ExtraMetadata[MetadataKeyAnomalies] = suppressed
                ? new List<object>(0)
                : (anomalies ?? new List<object>(0));
            ExtraMetadata[MetadataKeyTrackLifecycles] = trackLifecycles ?? new List<object>(0);
            ExtraMetadata[MetadataKeyAnomaliesSuppressed] = suppressed;
        }

        public Dictionary<string, object> ToJsonDictionary() {
            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "success", Success },
                { "action", Action ?? string.Empty },
                { "fxId", FxId ?? string.Empty },
                { "filePath", FilePath ?? string.Empty },
                { "width", Width },
                { "height", Height },
                { "perspective", Perspective ?? string.Empty },
                { "diagnosticMode", DiagnosticMode ?? "Beauty" },
                { "lighting", Lighting ?? "NeutralStudio" },
                { "seed", Seed },
                { "duration", Duration },
                { "frameCount", FrameCount },
                { MetadataKeyAnomaliesSuppressed, AnomaliesSuppressed }
            };

            if (!string.IsNullOrWhiteSpace(McpPreviewPath)) {
                map["mcpPreviewPath"] = McpPreviewPath;
            }

            if (!string.IsNullOrWhiteSpace(McpPreviewMimeType)) {
                map["mcpPreviewMimeType"] = McpPreviewMimeType;
            }

            foreach (KeyValuePair<string, object> kv in ExtraMetadata) {
                map[kv.Key] = kv.Value;
            }

            return map;
        }
    }
}
