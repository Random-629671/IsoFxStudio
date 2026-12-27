using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public enum Shape2DChannelMode {
        LegacySdfRgba = 0,
        IndependentRgba = 1
    }

    public enum ShapeChannel {
        Default = 0,
        R = 1,
        G = 2,
        B = 3,
        A = 4,
        RGB = 5,
        RGBA = 6
    }

    public enum ShapeCombineOp {
        Union = 0,
        SmoothUnion = 1,
        Subtract = 2,
        SmoothSubtract = 3,
        Intersect = 4,
        PaintAccent = 5
    }

    public enum Shape2DCommandKind {
        Circle = 0,
        Ellipse = 1,
        Box = 2,
        Capsule = 3,
        TaperedCapsule = 4,
        Ring = 5,
        Arc = 6,
        Polygon = 7,
        Petal = 9,
        Crescent = 10,
        PolylineFill = 11,
        PolylineStroke = 12,
        HexGrid = 13,
        VoronoiCells = 14,
        RadialTicks = 15,
        GridLines = 16,
        RadialGradient = 17,
        JaggedPolyline = 18,
        MultiLobeCloud = 19
    }

    [Serializable]
    public struct Shape2DCommand {
        public Shape2DCommandKind Kind;
        public ShapeCombineOp Op;
        public float SmoothK;
        public float PaintStrength;

        public Vector2 A;
        public Vector2 B;
        public Vector2 Size;
        public float RadiusA;
        public float RadiusB;
        public float Roundness;
        public float AngleDeg;
        public float ArcSweepDeg;
        public float InnerRadius;
        public int Count;
        public float StrokeWidth;

        public int PointsStartIndex;
        public int PointsCount;
        public int SubpathStartsIndex;
        public int SubpathCount;

        public bool MirrorX;
        public bool MirrorY;
        public int RadialRepeatCount;
        public Vector2 RadialCenter;
        public float RadialStartDeg;

        public int GridRepeatCols;
        public int GridRepeatRows;
        public float GridStaggerX;

        public int ScatterCount;
        public uint ScatterSeed;
        public float ScatterMinScale;
        public float ScatterMaxScale;
        public float ScatterMinRotDeg;
        public float ScatterMaxRotDeg;
        public float ScatterMinSpacing;

        public uint PatternSeed;
        public float PatternCellFillAccent;
        public bool PatternInvertCells;
        public int PatternMajorEveryN;
        public float PatternMajorScale;
        public int PatternSubLines;
        public bool PatternEncodeCellIdInB;

        public ShapeChannel TargetChannel;
        public bool AdditiveBlend;
        public int StopsStartIndex;
        public int StopsCount;
        public float GradientInnerR;
        public float GradientOuterR;
        public float CloudSpread;
        public float CloudMinRadius;
        public float CloudMaxRadius;
        public float CloudCenterRadius;
        public uint CloudSeed;
    }

    [Serializable]
    public struct Shape2DMetrics {
        public int Width;
        public int Height;
        public int ActivePixelCount;
        public float OccupancyRatio;
        public Rect TightUvBounds;
        public Rect PaddedTightUvBounds;
    }

    [Serializable]
    public sealed class CustomShape2DFrameSpec {
        public float ViewBoxWidth = 1f;
        public float ViewBoxHeight = 1f;
        public float SoftEdge = 0.015f;
        public bool AutoFitEnabled;
        public float AutoFitMargin = 0.06f;
        public bool SeamlessTile;
        public float NoiseWarpStrength;
        public float NoiseWarpScale = 6f;
        public uint NoiseWarpSeedSalt;
        public Shape2DChannelMode ChannelMode = Shape2DChannelMode.LegacySdfRgba;

        public readonly List<Shape2DCommand> Commands = new List<Shape2DCommand>(8);
        public readonly List<Vector2> PolylinePoints = new List<Vector2>(32);
        public readonly List<int> SubpathPointCounts = new List<int>(8);
        public readonly List<float> ScalarData = new List<float>(0);
    }

    [Serializable]
    public sealed class CustomShape2DSpec {
        public const int MinResolution = 32;
        public const int MaxResolution = 1024;
        public const int MinRampWidth = 4;
        public const int MaxAtlasDimension = 1024;
        public const int MaxCommandsPerFrame = 2048;

        public string Name { get; }
        public int Resolution { get; }
        public int Width { get; }
        public int Height { get; }
        public int GridCols { get; }
        public int GridRows { get; }
        public bool IsFlipbook => !IsRamp && (GridCols > 1 || GridRows > 1);
        public int TotalFrames => IsRamp ? 1 : GridCols * GridRows;
        public bool IsSeamlessTile { get; }
        public bool IsRamp { get; }
        public Color32[] RampPixels => _rampPixels;
        public IReadOnlyList<CustomShape2DFrameSpec> Frames => _frames;
        public ulong ContentHash { get; }

        private readonly List<CustomShape2DFrameSpec> _frames;
        private readonly Color32[] _rampPixels;

        public CustomShape2DSpec(
            string name,
            int resolution,
            int gridCols,
            int gridRows,
            List<CustomShape2DFrameSpec> frames) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("CustomShape2D name cannot be null or empty.");
            }

            ValidateResolution(resolution, name);

            if (gridCols < 1 || gridRows < 1) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{name}' grid dimensions must be >= 1, got {gridCols}x{gridRows}.");
            }

            if (resolution * gridCols > MaxAtlasDimension || resolution * gridRows > MaxAtlasDimension) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{name}' atlas size ({resolution * gridCols}x{resolution * gridRows}) exceeds max {MaxAtlasDimension}.");
            }

            if (frames == null || frames.Count != gridCols * gridRows) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{name}' expected {gridCols * gridRows} frames, got {frames?.Count ?? 0}.");
            }

            bool anySeamless = false;
            for (int i = 0; i < frames.Count; i++) {
                if (frames[i] == null || frames[i].Commands.Count == 0) {
                    throw new FxStudioBuildException(
                        $"CustomShape2D '{name}' frame {i} has no drawing commands.");
                }

                if (frames[i].Commands.Count > MaxCommandsPerFrame) {
                    throw new FxStudioBuildException(
                        $"CustomShape2D '{name}' frame {i} exceeded max commands ({MaxCommandsPerFrame}).");
                }

                if (frames[i].SeamlessTile) {
                    anySeamless = true;
                }
            }

            Name = name;
            Resolution = resolution;
            Width = resolution;
            Height = resolution;
            GridCols = gridCols;
            GridRows = gridRows;
            IsSeamlessTile = anySeamless;
            IsRamp = false;
            _frames = frames;
            _rampPixels = null;
            ContentHash = ComputeContentHash();
        }

        private CustomShape2DSpec(string name, int width, int height, Color32[] pixels) {
            Name = name;
            Width = width;
            Height = height;
            Resolution = Mathf.Max(width, height);
            GridCols = 1;
            GridRows = 1;
            IsSeamlessTile = false;
            IsRamp = true;
            _frames = new List<CustomShape2DFrameSpec>(0);
            _rampPixels = pixels;
            ContentHash = ComputeContentHash();
        }

        public static CustomShape2DSpec CreateRamp(string name, int width, int height, Color32[] pixels) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Ramp2D name cannot be null or empty.");
            }

            ValidateRampDimensions(width, height, name);

            if (pixels == null || pixels.Length != width * height) {
                throw new FxStudioBuildException(
                    $"Ramp2D '{name}' pixel buffer length ({pixels?.Length ?? 0}) must equal width * height ({width * height}).");
            }

            var copy = new Color32[pixels.Length];
            Array.Copy(pixels, copy, pixels.Length);
            return new CustomShape2DSpec(name, width, height, copy);
        }

        public static void ValidateResolution(int resolution, string shapeName) {
            if (resolution < MinResolution || resolution > MaxResolution || (resolution & (resolution - 1)) != 0) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{shapeName}' resolution must be a power of 2 in [{MinResolution}..{MaxResolution}], got {resolution}.");
            }
        }

        public static void ValidateRampDimensions(int width, int height, string rampName) {
            if (width < MinRampWidth || width > MaxResolution) {
                throw new FxStudioBuildException(
                    $"Ramp2D '{rampName}' width must be in [{MinRampWidth}..{MaxResolution}], got {width}.");
            }

            if (height < 1 || height > MaxResolution) {
                throw new FxStudioBuildException(
                    $"Ramp2D '{rampName}' height must be in [1..{MaxResolution}], got {height}.");
            }
        }

        private ulong ComputeContentHash() {
            const ulong fnvOffset = 14695981039346656037UL;
            ulong hash = fnvOffset;

            MixInt(ref hash, IsRamp ? 1 : 0);
            MixInt(ref hash, Width);
            MixInt(ref hash, Height);

            if (IsRamp) {
                MixInt(ref hash, _rampPixels.Length);
                for (int i = 0; i < _rampPixels.Length; i++) {
                    Color32 c = _rampPixels[i];
                    uint packed = (uint)c.r | ((uint)c.g << 8) | ((uint)c.b << 16) | ((uint)c.a << 24);
                    MixUInt(ref hash, packed);
                }

                hash ^= hash >> 30;
                hash *= 0xBF58476D1CE4E5B9UL;
                hash ^= hash >> 27;
                hash *= 0x94D049BB133111EBUL;
                hash ^= hash >> 31;
                return hash == 0UL ? 1UL : hash;
            }

            MixInt(ref hash, Resolution);
            MixInt(ref hash, GridCols);
            MixInt(ref hash, GridRows);
            MixInt(ref hash, _frames.Count);

            for (int f = 0; f < _frames.Count; f++) {
                CustomShape2DFrameSpec frame = _frames[f];
                MixFloat(ref hash, frame.ViewBoxWidth);
                MixFloat(ref hash, frame.ViewBoxHeight);
                MixFloat(ref hash, frame.SoftEdge);
                MixInt(ref hash, frame.AutoFitEnabled ? 1 : 0);
                MixFloat(ref hash, frame.AutoFitMargin);
                MixInt(ref hash, frame.SeamlessTile ? 1 : 0);
                MixFloat(ref hash, frame.NoiseWarpStrength);
                MixFloat(ref hash, frame.NoiseWarpScale);
                MixUInt(ref hash, frame.NoiseWarpSeedSalt);
                MixInt(ref hash, (int)frame.ChannelMode);

                MixInt(ref hash, frame.Commands.Count);
                for (int c = 0; c < frame.Commands.Count; c++) {
                    Shape2DCommand cmd = frame.Commands[c];
                    MixInt(ref hash, (int)cmd.Kind);
                    MixInt(ref hash, (int)cmd.Op);
                    MixFloat(ref hash, cmd.SmoothK);
                    MixFloat(ref hash, cmd.PaintStrength);
                    MixVector2(ref hash, cmd.A);
                    MixVector2(ref hash, cmd.B);
                    MixVector2(ref hash, cmd.Size);
                    MixFloat(ref hash, cmd.RadiusA);
                    MixFloat(ref hash, cmd.RadiusB);
                    MixFloat(ref hash, cmd.Roundness);
                    MixFloat(ref hash, cmd.AngleDeg);
                    MixFloat(ref hash, cmd.ArcSweepDeg);
                    MixFloat(ref hash, cmd.InnerRadius);
                    MixInt(ref hash, cmd.Count);
                    MixFloat(ref hash, cmd.StrokeWidth);
                    MixInt(ref hash, cmd.PointsStartIndex);
                    MixInt(ref hash, cmd.PointsCount);
                    MixInt(ref hash, cmd.SubpathStartsIndex);
                    MixInt(ref hash, cmd.SubpathCount);
                    MixInt(ref hash, cmd.MirrorX ? 1 : 0);
                    MixInt(ref hash, cmd.MirrorY ? 1 : 0);
                    MixInt(ref hash, cmd.RadialRepeatCount);
                    MixVector2(ref hash, cmd.RadialCenter);
                    MixFloat(ref hash, cmd.RadialStartDeg);
                    MixInt(ref hash, cmd.GridRepeatCols);
                    MixInt(ref hash, cmd.GridRepeatRows);
                    MixFloat(ref hash, cmd.GridStaggerX);
                    MixInt(ref hash, cmd.ScatterCount);
                    MixUInt(ref hash, cmd.ScatterSeed);
                    MixFloat(ref hash, cmd.ScatterMinScale);
                    MixFloat(ref hash, cmd.ScatterMaxScale);
                    MixFloat(ref hash, cmd.ScatterMinRotDeg);
                    MixFloat(ref hash, cmd.ScatterMaxRotDeg);
                    MixFloat(ref hash, cmd.ScatterMinSpacing);
                    MixUInt(ref hash, cmd.PatternSeed);
                    MixFloat(ref hash, cmd.PatternCellFillAccent);
                    MixInt(ref hash, cmd.PatternInvertCells ? 1 : 0);
                    MixInt(ref hash, cmd.PatternMajorEveryN);
                    MixFloat(ref hash, cmd.PatternMajorScale);
                    MixInt(ref hash, cmd.PatternSubLines);
                    MixInt(ref hash, cmd.PatternEncodeCellIdInB ? 1 : 0);
                    MixInt(ref hash, (int)cmd.TargetChannel);
                    MixInt(ref hash, cmd.AdditiveBlend ? 1 : 0);
                    MixInt(ref hash, cmd.StopsStartIndex);
                    MixInt(ref hash, cmd.StopsCount);
                    MixFloat(ref hash, cmd.GradientInnerR);
                    MixFloat(ref hash, cmd.GradientOuterR);
                    MixFloat(ref hash, cmd.CloudSpread);
                    MixFloat(ref hash, cmd.CloudMinRadius);
                    MixFloat(ref hash, cmd.CloudMaxRadius);
                    MixFloat(ref hash, cmd.CloudCenterRadius);
                    MixUInt(ref hash, cmd.CloudSeed);
                }

                MixInt(ref hash, frame.PolylinePoints.Count);
                for (int p = 0; p < frame.PolylinePoints.Count; p++) {
                    MixVector2(ref hash, frame.PolylinePoints[p]);
                }

                MixInt(ref hash, frame.SubpathPointCounts.Count);
                for (int s = 0; s < frame.SubpathPointCounts.Count; s++) {
                    MixInt(ref hash, frame.SubpathPointCounts[s]);
                }

                MixInt(ref hash, frame.ScalarData.Count);
                for (int d = 0; d < frame.ScalarData.Count; d++) {
                    MixFloat(ref hash, frame.ScalarData[d]);
                }
            }

            hash ^= hash >> 30;
            hash *= 0xBF58476D1CE4E5B9UL;
            hash ^= hash >> 27;
            hash *= 0x94D049BB133111EBUL;
            hash ^= hash >> 31;
            return hash == 0UL ? 1UL : hash;
        }

        private static void MixInt(ref ulong hash, int val) {
            MixUInt(ref hash, unchecked((uint)val));
        }

        private static void MixUInt(ref ulong hash, uint val) {
            const ulong fnvPrime = 1099511628211UL;
            hash ^= val & 0xFFu;
            hash *= fnvPrime;
            hash ^= (val >> 8) & 0xFFu;
            hash *= fnvPrime;
            hash ^= (val >> 16) & 0xFFu;
            hash *= fnvPrime;
            hash ^= (val >> 24) & 0xFFu;
            hash *= fnvPrime;
        }

        private static void MixFloat(ref ulong hash, float val) {
            float normalized = val == 0f ? 0f : val;
            int bits = BitConverter.SingleToInt32Bits(normalized);
            MixInt(ref hash, bits);
        }

        private static void MixVector2(ref ulong hash, Vector2 v) {
            MixFloat(ref hash, v.x);
            MixFloat(ref hash, v.y);
        }
    }
}
