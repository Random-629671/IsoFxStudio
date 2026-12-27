using System;
using System.Collections.Generic;
using FxStudio.Core;
using FxStudio.Editor.Staging;
using UnityEngine;

namespace FxStudio.Editor.Export {
    public enum FxExportImageMode {
        Beauty = 0,
        OverdrawHeatmap = 1,
        BoundsWireframe = 2,
        TrackAttribution = 3
    }

    public enum FxMeshExportFormat {
        WavefrontObj = 0,
        UnityMeshAsset = 1
    }

    public enum FxAspectPreset {
        Square_1_1 = 0,
        Widescreen_16_9 = 1
    }

    public enum FxResolutionPreset {
        Square_512 = 0,
        Square_768 = 1,
        Square_1024 = 2,
        HD_720p = 3,
        HD_900p = 4,
        FHD_1080p = 5
    }

    public enum FxExportDirectionMode {
        UseCurrentView = 0,
        TopDownIso = 1,
        Isometric4Corners = 2,
        EWNS = 3,
        Turntable360 = 4,
        CustomOrbit = 5
    }

    public enum FxVideoExportMode {
        DebugComparison = 0,
        CleanBeauty = 1
    }

    public static class FxExportResolutionUtility {
        public static void ResolvePresetDimensions(
            FxResolutionPreset preset,
            out int width,
            out int height,
            out FxAspectPreset aspectPreset) {
            switch (preset) {
                case FxResolutionPreset.Square_512:
                    width = 512;
                    height = 512;
                    aspectPreset = FxAspectPreset.Square_1_1;
                    break;
                case FxResolutionPreset.Square_768:
                    width = 768;
                    height = 768;
                    aspectPreset = FxAspectPreset.Square_1_1;
                    break;
                case FxResolutionPreset.Square_1024:
                    width = 1024;
                    height = 1024;
                    aspectPreset = FxAspectPreset.Square_1_1;
                    break;
                case FxResolutionPreset.HD_720p:
                    width = 1280;
                    height = 720;
                    aspectPreset = FxAspectPreset.Widescreen_16_9;
                    break;
                case FxResolutionPreset.HD_900p:
                    width = 1600;
                    height = 900;
                    aspectPreset = FxAspectPreset.Widescreen_16_9;
                    break;
                case FxResolutionPreset.FHD_1080p:
                    width = 1920;
                    height = 1080;
                    aspectPreset = FxAspectPreset.Widescreen_16_9;
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported FxResolutionPreset '{preset}'.");
            }
        }

        public static void ResolveDimensions(
            int requestedWidth,
            int requestedHeight,
            int fallbackResolution,
            FxAspectPreset aspectPreset,
            bool requireEven,
            int maxDimension,
            out int width,
            out int height) {
            int maxDim = Mathf.Clamp(maxDimension, 256, 2048);
            if (requestedWidth > 0 && requestedHeight > 0) {
                width = Mathf.Clamp(requestedWidth, 256, maxDim);
                height = Mathf.Clamp(requestedHeight, 256, maxDim);
            } else if (aspectPreset == FxAspectPreset.Widescreen_16_9) {
                int w = Mathf.Clamp(fallbackResolution > 0 ? fallbackResolution : 1920, 640, maxDim);
                int h = Mathf.Clamp(Mathf.RoundToInt(w * (9f / 16f)), 360, maxDim);
                width = w;
                height = h;
            } else {
                int s = Mathf.Clamp(fallbackResolution > 0 ? fallbackResolution : 768, 256, maxDim);
                width = s;
                height = s;
            }

            if (requireEven) {
                width &= ~1;
                height &= ~1;
                if (width < 256) width = 256;
                if (height < 256) height = 256;
            }
        }
    }

    public sealed class FxRigViewSettings {
        public IFxDefinition Definition;
        public float Scale = 1.0f;
        public uint Seed = 1234u;
        public StagePerspective Perspective = StagePerspective.TopDownIso;
        public FxExportDirectionMode DirectionMode = FxExportDirectionMode.UseCurrentView;
        public bool UseCustomOrbit;
        public float OrbitPitchDegrees = 48f;
        public float OrbitYawDegrees = 45f;
        public float CameraDistance = 8.0f;
        public float FovOverride;
        public FxCameraFramingMode FramingMode = FxCameraFramingMode.AutoFitBounds;
        public float FxFacingYawDegrees;
        public float DummyDistanceOverride = -1f;
        public StageAntiAliasingMode AntiAliasing = StageAntiAliasingMode.Msaa4x;
        public StageLightingPreset Lighting = StageLightingPreset.Auto;
        public bool ShowFloor = true;
        public bool ShowCaster = true;
        public bool ShowTarget = true;
        public bool ShowTargetRing;
        public bool AutoStageDummiesFromMeta;
        public bool EnableActPlayback = true;
        public bool EnableShowcaseCameraDynamics;
        public IReadOnlyCollection<string> MutedTrackKeys;
    }

    public sealed class FxFrameExportRequest {
        public FxRigViewSettings View = new FxRigViewSettings();
        public float TimeSeconds;
        public float Fps = 60f;
        public int Resolution = 768;
        public int Width;
        public int Height;
        public FxAspectPreset AspectPreset = FxAspectPreset.Square_1_1;
        public FxExportImageMode Mode = FxExportImageMode.Beauty;
        public bool CleanOutput;
        public string OutputPath;
        public string OutputDirectory;
    }

    public sealed class FxContactSheetExportRequest {
        public FxRigViewSettings View = new FxRigViewSettings();
        public float[] NormalizedMilestones;
        public bool SampleByFps = true;
        public int Columns;
        public int TileSize = 384;
        public int TileWidth;
        public int TileHeight;
        public FxAspectPreset AspectPreset = FxAspectPreset.Square_1_1;
        public float Fps = 2.0f;
        public int MaxTiles = 36;
        public bool IncludeDebugOverlays;
        public string OutputPath;
        public string OutputDirectory;
    }

    public sealed class FxPngSequenceExportRequest {
        public FxRigViewSettings View = new FxRigViewSettings();
        public float Fps = 30f;
        public int Resolution = 512;
        public int Width;
        public int Height;
        public FxAspectPreset AspectPreset = FxAspectPreset.Square_1_1;
        public FxExportImageMode Mode = FxExportImageMode.Beauty;
        public bool CleanOutput;
        public string OutputDirectory;
    }

    public sealed class FxVideoExportRequest {
        public FxRigViewSettings View = new FxRigViewSettings();
        public float Fps = 60f;
        public float PlaybackSpeed = 1.0f;
        public float[] Speeds;
        public int Resolution = 768;
        public int Width;
        public int Height;
        public FxAspectPreset AspectPreset = FxAspectPreset.Square_1_1;
        public FxVideoExportMode VideoMode = FxVideoExportMode.DebugComparison;
        public bool ShowCleanWatermark = true;
        public float TurntableRevolutions = 1.0f;
        public bool IncludeRealtimePass = true;
        public bool IncludeHalfSpeedDebugPass = true;
        public float TransitionSlateSeconds = 0.30f;
        public bool IncludeDebugBounds = true;
        public bool IncludeDebugTrackBoxes = true;
        public bool IncludeDebugOverdraw = true;
        public bool IncludeAudioTrack;
        public bool ExportAudioCuesJson = true;
        public bool ShowProgressBar = true;
        public string OutputPath;
        public string OutputDirectory;
    }

    public sealed class FxDebugModelExportRequest {
        public FxRigViewSettings View = new FxRigViewSettings();
        public float Fps = 1.0f;
        public bool EnforceLowFps = true;
        public int TileSize = 768;
        public int MaxTiles = 36;
        public int Columns;
        public FxAspectPreset AspectPreset = FxAspectPreset.Square_1_1;
        public bool PrioritizeHighResSheet = true;
        public bool IncludeDebugOverlays = true;
        public bool IncludeDiagnosticQuad = true;
        public bool IncludeTelemetryJson = true;
        public bool IncludeLowFpsVideo;
        public float[] Speeds;
        public bool ShowProgressBar = true;
        public string OutputDirectory;
    }

    public sealed class FxShowcaseReelExportRequest {
        public IFxDefinition[] Playlist;
        public float Scale = 1.0f;
        public uint Seed = 1234u;
        public float Fps = 60f;
        public float[] Speeds;
        public int Width = 1920;
        public int Height = 1080;
        public FxAspectPreset AspectPreset = FxAspectPreset.Widescreen_16_9;
        public StageLightingPreset Lighting = StageLightingPreset.CinematicArena;
        public StageAntiAliasingMode AntiAliasing = StageAntiAliasingMode.Msaa4x;
        public FxExportDirectionMode DirectionMode = FxExportDirectionMode.TopDownIso;
        public float OrbitPitchDegrees = 48f;
        public float OrbitYawDegrees = 45f;
        public float FxFacingYawDegrees;
        public float DummyDistanceOverride = PreviewStageProfile.ShowcaseWideDummyDistance;
        public bool ShowFloor = true;
        public bool ShowCaster = true;
        public bool ShowTargetAuto = true;
        public bool ShowTargetFallback = true;
        public bool EnableActPlayback = true;
        public bool EnableShowcaseCameraDynamics = true;
        public bool AutoFrameBounds = true;
        public float FovOverride;
        public float TransitionSeconds = 0.25f;
        public bool ShowLowerThirdLabel = true;
        public bool IncludeAudioTrack = true;
        public bool ExportAudioCuesJson = true;
        public bool ShowProgressBar = true;
        public string OutputPath;
        public string OutputDirectory;
    }

    public sealed class FxExportResult {
        public bool Success;
        public bool Cancelled;
        public string PrimaryFilePath;
        public readonly List<string> GeneratedFiles = new List<string>(8);
        public int Width;
        public int Height;
        public int FrameCount;
        public string Summary;
        public List<object> TracksMetadata;
        public List<object> AnomaliesMetadata;
    }
}
