using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public sealed class FxRamp2DBuilder {
        private struct ColorStop : IComparable<ColorStop> {
            public float T;
            public Color Color;

            public int CompareTo(ColorStop other) {
                return T.CompareTo(other.T);
            }
        }

        private readonly List<ColorStop> _stops = new List<ColorStop>(8);
        private readonly List<Gradient> _rowGradients = new List<Gradient>(4);
        private Func<float, float, Color> _evaluator;
        private GradientMode _mode = GradientMode.Blend;

        public FxRamp2DBuilder Mode(GradientMode mode) {
            _mode = mode;
            return this;
        }

        public FxRamp2DBuilder Stop(float t, Color color) {
            FxValidate.Range(t, 0f, 1f, nameof(t), null, "Ramp2D");
            FxValidate.Finite(color, nameof(color), null, "Ramp2D");
            _stops.Add(new ColorStop {
                T = t,
                Color = color
            });
            return this;
        }

        public FxRamp2DBuilder RowGradient(Gradient gradient) {
            if (gradient == null) {
                throw new FxStudioBuildException("Ramp2D RowGradient cannot be null.");
            }

            _rowGradients.Add(gradient);
            return this;
        }

        public FxRamp2DBuilder Evaluate(Func<float, float, Color> evaluator) {
            _evaluator = evaluator ?? throw new FxStudioBuildException("Ramp2D Evaluate callback cannot be null.");
            return this;
        }

        internal Color32[] BuildPixels(string rampName, int width, int height) {
            if (_evaluator != null) {
                return BuildPixelsFromFunc(rampName, width, height, _evaluator);
            }

            if (_rowGradients.Count > 0) {
                return BuildPixelsFromRowGradients(rampName, width, height, _rowGradients);
            }

            if (_stops.Count == 0) {
                throw new FxStudioBuildException(
                    $"Ramp2D '{rampName}' requires at least one Stop(...), RowGradient(...), or Evaluate(...).");
            }

            var sorted = new List<ColorStop>(_stops);
            sorted.Sort();

            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++) {
                float u = width > 1 ? x / (float)(width - 1) : 0f;
                Color32 c = ToColor32(EvaluateStops(sorted, u, _mode));
                for (int y = 0; y < height; y++) {
                    pixels[y * width + x] = c;
                }
            }

            return pixels;
        }

        public static Color32[] BuildPixelsFromGradient(string rampName, Gradient gradient, int width, int height) {
            if (gradient == null) {
                throw new FxStudioBuildException($"Ramp2D '{rampName}' gradient cannot be null.");
            }

            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++) {
                float u = width > 1 ? x / (float)(width - 1) : 0f;
                Color sample = gradient.Evaluate(u);
                FxValidate.Finite(sample, "sample", rampName, "Ramp2D");
                Color32 c = ToColor32(sample);
                for (int y = 0; y < height; y++) {
                    pixels[y * width + x] = c;
                }
            }

            return pixels;
        }

        public static Color32[] BuildPixelsFromRowGradients(
            string rampName,
            int width,
            int height,
            IReadOnlyList<Gradient> rowGradients) {
            if (rowGradients == null || rowGradients.Count == 0) {
                throw new FxStudioBuildException($"Ramp2D '{rampName}' requires at least one row gradient.");
            }

            for (int i = 0; i < rowGradients.Count; i++) {
                if (rowGradients[i] == null) {
                    throw new FxStudioBuildException($"Ramp2D '{rampName}' rowGradients[{i}] cannot be null.");
                }
            }

            if (rowGradients.Count == 1) {
                return BuildPixelsFromGradient(rampName, rowGradients[0], width, height);
            }

            var pixels = new Color32[width * height];
            int maxRowIdx = rowGradients.Count - 1;
            for (int y = 0; y < height; y++) {
                float v = height > 1 ? y / (float)(height - 1) : 0.5f;
                float scaledV = v * maxRowIdx;
                int rowA = Mathf.Min(maxRowIdx, Mathf.FloorToInt(scaledV));
                int rowB = Mathf.Min(maxRowIdx, rowA + 1);
                float blend = scaledV - rowA;

                Gradient gradA = rowGradients[rowA];
                Gradient gradB = rowGradients[rowB];
                int rowOffset = y * width;

                for (int x = 0; x < width; x++) {
                    float u = width > 1 ? x / (float)(width - 1) : 0f;
                    Color ca = gradA.Evaluate(u);
                    Color cb = gradB.Evaluate(u);
                    Color blended = Color.LerpUnclamped(ca, cb, blend);
                    FxValidate.Finite(blended, "blended", rampName, "Ramp2D");
                    pixels[rowOffset + x] = ToColor32(blended);
                }
            }

            return pixels;
        }

        public static Color32[] BuildPixelsFromFunc(
            string rampName,
            int width,
            int height,
            Func<float, float, Color> evaluateRgba) {
            if (evaluateRgba == null) {
                throw new FxStudioBuildException($"Ramp2D '{rampName}' evaluateRgba callback cannot be null.");
            }

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++) {
                float v = height > 1 ? y / (float)(height - 1) : 0.5f;
                int rowOffset = y * width;
                for (int x = 0; x < width; x++) {
                    float u = width > 1 ? x / (float)(width - 1) : 0f;
                    Color c = evaluateRgba(u, v);
                    FxValidate.Finite(c, "evaluateRgba", rampName, "Ramp2D");
                    pixels[rowOffset + x] = ToColor32(c);
                }
            }

            return pixels;
        }

        private static Color EvaluateStops(List<ColorStop> stops, float t, GradientMode mode) {
            if (stops.Count == 1) {
                return stops[0].Color;
            }

            if (t <= stops[0].T) {
                return stops[0].Color;
            }

            int last = stops.Count - 1;
            if (t >= stops[last].T) {
                return stops[last].Color;
            }

            for (int i = 0; i < last; i++) {
                ColorStop a = stops[i];
                ColorStop b = stops[i + 1];
                if (t <= b.T) {
                    if (mode == GradientMode.Fixed) {
                        return b.Color;
                    }

                    float span = b.T - a.T;
                    float frac = span > 1e-6f ? (t - a.T) / span : 0f;
                    return Color.LerpUnclamped(a.Color, b.Color, frac);
                }
            }

            return stops[last].Color;
        }

        private static Color32 ToColor32(Color c) {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255));
        }
    }

    public sealed class FxShape2DBuilder {
        private const string TrackKind = "Shape2D";

        private readonly CustomShape2DFrameSpec _frame = new CustomShape2DFrameSpec();
        private readonly List<(int pointStart, int pointCount)> _svgYDownSpans = new List<(int, int)>(4);
        private readonly List<Vector2> _pendingPathPoints = new List<Vector2>(32);
        private readonly List<int> _pendingSubpathCounts = new List<int>(8);
        private Vector2 _pathCurrent;
        private Vector2 _pathSubpathStart;
        private int _currentSubpathPointCount;
        private bool _hasLastCommand;

        public FxShape2DBuilder ChannelMode(Shape2DChannelMode mode) {
            if (!Enum.IsDefined(typeof(Shape2DChannelMode), mode)) {
                throw new FxStudioBuildException($"Unsupported Shape2DChannelMode '{mode}'.");
            }

            _frame.ChannelMode = mode;
            return this;
        }

        public FxShape2DBuilder ToChannel(ShapeChannel channel, bool additive = false) {
            if (!Enum.IsDefined(typeof(ShapeChannel), channel)) {
                throw new FxStudioBuildException($"Unsupported ShapeChannel '{channel}'.");
            }

            EnsureLastCommand(nameof(ToChannel));
            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.TargetChannel = channel;
            cmd.AdditiveBlend = additive;
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder RadialGradient(
            float cx,
            float cy,
            float innerR,
            float outerR,
            float[] stops,
            float[] values,
            ShapeChannel ch = ShapeChannel.Default,
            bool additive = true) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.NonNegative(innerR, nameof(innerR), null, TrackKind);
            FxValidate.Finite(outerR, nameof(outerR), null, TrackKind);
            FxValidate.OrderedMinMax(innerR, outerR, nameof(innerR), nameof(outerR), null, TrackKind);
            if (outerR <= innerR) {
                throw new FxStudioBuildException(
                    $"RadialGradient outerR ({outerR}) must be > innerR ({innerR}). Fix: pass outerR strictly greater than innerR.",
                    null, TrackKind, nameof(outerR));
            }

            if (stops == null || values == null || stops.Length == 0 || stops.Length != values.Length) {
                throw new FxStudioBuildException("RadialGradient requires non-empty stops and values arrays of equal length.");
            }

            if (!Enum.IsDefined(typeof(ShapeChannel), ch)) {
                throw new FxStudioBuildException($"Unsupported ShapeChannel '{ch}'.");
            }

            int stopsCount = stops.Length;
            var sortedPairs = new (float pos, float val)[stopsCount];
            for (int i = 0; i < stopsCount; i++) {
                FxValidate.Range(stops[i], 0f, 1f, $"stops[{i}]", null, TrackKind);
                FxValidate.Finite(values[i], $"values[{i}]", null, TrackKind);
                sortedPairs[i] = (stops[i], values[i]);
            }

            Array.Sort(sortedPairs, (a, b) => a.pos.CompareTo(b.pos));

            int stopsStart = _frame.ScalarData.Count;
            for (int i = 0; i < stopsCount; i++) {
                _frame.ScalarData.Add(sortedPairs[i].pos);
            }

            for (int i = 0; i < stopsCount; i++) {
                _frame.ScalarData.Add(sortedPairs[i].val);
            }

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.RadialGradient,
                Op = ShapeCombineOp.Union,
                SmoothK = 0.0001f,
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                GradientInnerR = innerR,
                GradientOuterR = outerR,
                StopsStartIndex = stopsStart,
                StopsCount = stopsCount,
                TargetChannel = ch,
                AdditiveBlend = additive
            });
            return this;
        }

        public FxShape2DBuilder JaggedPolyline(
            Vector2[] points,
            float widthStart,
            float widthEnd,
            ShapeChannel ch = ShapeChannel.Default,
            float feather = 0.003f,
            bool additive = false) {
            if (points == null || points.Length < 2) {
                throw new FxStudioBuildException("JaggedPolyline requires at least 2 points.");
            }

            FxValidate.Positive(widthStart, nameof(widthStart), null, TrackKind);
            FxValidate.NonNegative(widthEnd, nameof(widthEnd), null, TrackKind);
            FxValidate.NonNegative(feather, nameof(feather), null, TrackKind);

            if (!Enum.IsDefined(typeof(ShapeChannel), ch)) {
                throw new FxStudioBuildException($"Unsupported ShapeChannel '{ch}'.");
            }

            int startIdx = _frame.PolylinePoints.Count;
            for (int i = 0; i < points.Length; i++) {
                FxValidate.Finite(points[i], $"points[{i}]", null, TrackKind);
                _frame.PolylinePoints.Add(points[i]);
            }

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.JaggedPolyline,
                Op = ShapeCombineOp.Union,
                SmoothK = 0.0001f,
                PaintStrength = 1f,
                RadiusA = widthStart,
                RadiusB = widthEnd,
                Roundness = feather,
                PointsStartIndex = startIdx,
                PointsCount = points.Length,
                TargetChannel = ch,
                AdditiveBlend = additive
            });
            return this;
        }

        public FxShape2DBuilder MultiLobeCloud(
            int lobeCount,
            uint seed,
            float spread = 0.19f,
            float minRadius = 0.17f,
            float maxRadius = 0.31f,
            float centerRadius = 0.33f,
            ShapeChannel ch = ShapeChannel.RGBA) {
            FxValidate.Range(lobeCount, 0, 128, nameof(lobeCount), null, TrackKind);
            FxValidate.NonNegative(spread, nameof(spread), null, TrackKind);
            FxValidate.Positive(minRadius, nameof(minRadius), null, TrackKind);
            FxValidate.Positive(maxRadius, nameof(maxRadius), null, TrackKind);
            FxValidate.OrderedMinMax(minRadius, maxRadius, nameof(minRadius), nameof(maxRadius), null, TrackKind);
            FxValidate.NonNegative(centerRadius, nameof(centerRadius), null, TrackKind);

            if (!Enum.IsDefined(typeof(ShapeChannel), ch)) {
                throw new FxStudioBuildException($"Unsupported ShapeChannel '{ch}'.");
            }

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.MultiLobeCloud,
                Op = ShapeCombineOp.Union,
                SmoothK = 0.0001f,
                PaintStrength = 1f,
                Count = lobeCount,
                CloudSeed = seed,
                CloudSpread = spread,
                CloudMinRadius = minRadius,
                CloudMaxRadius = maxRadius,
                CloudCenterRadius = centerRadius,
                TargetChannel = ch,
                AdditiveBlend = false
            });
            return this;
        }

        public FxShape2DBuilder ViewBox(float width, float height) {
            FxValidate.Positive(width, nameof(width), null, TrackKind);
            FxValidate.Positive(height, nameof(height), null, TrackKind);
            _frame.ViewBoxWidth = width;
            _frame.ViewBoxHeight = height;
            return this;
        }

        public FxShape2DBuilder SoftEdge(float feather) {
            FxValidate.Positive(feather, nameof(feather), null, TrackKind);
            _frame.SoftEdge = feather;
            return this;
        }

        public FxShape2DBuilder AutoFit(float margin = 0.06f) {
            FxValidate.Range(margin, 0f, 0.4f, nameof(margin), null, TrackKind);
            _frame.AutoFitEnabled = true;
            _frame.AutoFitMargin = margin;
            return this;
        }

        public FxShape2DBuilder SeamlessTile(bool enabled = true) {
            _frame.SeamlessTile = enabled;
            return this;
        }

        public FxShape2DBuilder NoiseWarp(float strength, float scale = 6f, uint seedSalt = 0u) {
            FxValidate.NonNegative(strength, nameof(strength), null, TrackKind);
            FxValidate.Positive(scale, nameof(scale), null, TrackKind);
            _frame.NoiseWarpStrength = strength;
            _frame.NoiseWarpScale = scale;
            _frame.NoiseWarpSeedSalt = seedSalt;
            return this;
        }

        public FxShape2DBuilder Circle(
            float cx,
            float cy,
            float radius,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Circle,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                RadiusA = radius
            });
            return this;
        }

        public FxShape2DBuilder SubtractCircle(float cx, float cy, float radius, float smoothK = 0f) {
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            return Circle(
                cx,
                cy,
                radius,
                smoothK > 1e-5f ? ShapeCombineOp.SmoothSubtract : ShapeCombineOp.Subtract,
                smoothK > 1e-5f ? smoothK : 0.04f);
        }

        public FxShape2DBuilder Ellipse(
            float cx,
            float cy,
            float rx,
            float ry,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(rx, nameof(rx), null, TrackKind);
            FxValidate.Positive(ry, nameof(ry), null, TrackKind);
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Ellipse,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                Size = new Vector2(rx, ry),
                AngleDeg = angleDeg
            });
            return this;
        }

        public FxShape2DBuilder Box(
            float cx,
            float cy,
            float width,
            float height,
            float cornerRadius = 0f,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(width, nameof(width), null, TrackKind);
            FxValidate.Positive(height, nameof(height), null, TrackKind);
            float maxR = Mathf.Min(width, height) * 0.5f;
            FxValidate.Range(cornerRadius, 0f, maxR, nameof(cornerRadius), null, TrackKind);
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Box,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                Size = new Vector2(width, height),
                Roundness = cornerRadius,
                AngleDeg = angleDeg
            });
            return this;
        }

        public FxShape2DBuilder Rect(
            float cx,
            float cy,
            float width,
            float height,
            float cornerRadius = 0f,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            return Box(cx, cy, width, height, cornerRadius, angleDeg, op, smoothK);
        }

        public FxShape2DBuilder SubtractBox(
            float cx,
            float cy,
            float width,
            float height,
            float cornerRadius = 0f,
            float angleDeg = 0f,
            float smoothK = 0f) {
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            return Box(
                cx,
                cy,
                width,
                height,
                cornerRadius,
                angleDeg,
                smoothK > 1e-5f ? ShapeCombineOp.SmoothSubtract : ShapeCombineOp.Subtract,
                smoothK > 1e-5f ? smoothK : 0.04f);
        }

        public FxShape2DBuilder Capsule(
            float x0,
            float y0,
            float x1,
            float y1,
            float radius,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(x0, nameof(x0), null, TrackKind);
            FxValidate.Finite(y0, nameof(y0), null, TrackKind);
            FxValidate.Finite(x1, nameof(x1), null, TrackKind);
            FxValidate.Finite(y1, nameof(y1), null, TrackKind);
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Capsule,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(x0, y0),
                B = new Vector2(x1, y1),
                RadiusA = radius
            });
            return this;
        }

        public FxShape2DBuilder TaperedCapsule(
            float x0,
            float y0,
            float x1,
            float y1,
            float r0,
            float r1,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(x0, nameof(x0), null, TrackKind);
            FxValidate.Finite(y0, nameof(y0), null, TrackKind);
            FxValidate.Finite(x1, nameof(x1), null, TrackKind);
            FxValidate.Finite(y1, nameof(y1), null, TrackKind);
            FxValidate.Positive(r0, nameof(r0), null, TrackKind);
            FxValidate.Positive(r1, nameof(r1), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.TaperedCapsule,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(x0, y0),
                B = new Vector2(x1, y1),
                RadiusA = r0,
                RadiusB = r1
            });
            return this;
        }

        public FxShape2DBuilder AccentTaperedLine(
            float x0,
            float y0,
            float x1,
            float y1,
            float r0,
            float r1,
            float accentStrength = 1f) {
            TaperedCapsule(x0, y0, x1, y1, r0, r1, ShapeCombineOp.PaintAccent);
            return AsAccent(accentStrength);
        }

        public FxShape2DBuilder Ring(
            float cx,
            float cy,
            float radius,
            float thickness,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.Positive(thickness, nameof(thickness), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Ring,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                RadiusA = radius,
                StrokeWidth = thickness
            });
            return this;
        }

        public FxShape2DBuilder Arc(
            float cx,
            float cy,
            float radius,
            float thickness,
            float startDeg,
            float sweepDeg,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.Positive(thickness, nameof(thickness), null, TrackKind);
            FxValidate.Finite(startDeg, nameof(startDeg), null, TrackKind);
            FxValidate.Finite(sweepDeg, nameof(sweepDeg), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            if (Mathf.Abs(sweepDeg) < 0.5f) {
                throw new FxStudioBuildException(
                    $"Arc sweepDeg magnitude must be >= 0.5, got {sweepDeg}. Fix: pass an arc sweep with |sweepDeg| >= 0.5.",
                    null, TrackKind, nameof(sweepDeg));
            }

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Arc,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                RadiusA = radius,
                StrokeWidth = thickness,
                AngleDeg = startDeg,
                ArcSweepDeg = sweepDeg
            });
            return this;
        }

        public FxShape2DBuilder RadialTicks(
            float cx,
            float cy,
            float radius,
            int tickCount,
            float length,
            float thickness,
            int majorEveryN = 4,
            float majorScale = 1.5f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.Range(tickCount, 2, 180, nameof(tickCount), null, TrackKind);
            FxValidate.Positive(length, nameof(length), null, TrackKind);
            FxValidate.Positive(thickness, nameof(thickness), null, TrackKind);
            FxValidate.NonNegative(majorEveryN, nameof(majorEveryN), null, TrackKind);
            FxValidate.Range(majorScale, 0.5f, 4.0f, nameof(majorScale), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.RadialTicks,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                RadiusA = radius,
                Count = tickCount,
                Size = new Vector2(length, 0f),
                StrokeWidth = thickness,
                PatternMajorEveryN = majorEveryN,
                PatternMajorScale = majorScale
            });
            return this;
        }

        public FxShape2DBuilder GridLines(
            int cols,
            int rows,
            float lineThickness,
            int subLines = 0,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Range(cols, 1, 64, nameof(cols), null, TrackKind);
            FxValidate.Range(rows, 1, 64, nameof(rows), null, TrackKind);
            FxValidate.Positive(lineThickness, nameof(lineThickness), null, TrackKind);
            FxValidate.Range(subLines, 0, 8, nameof(subLines), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.GridLines,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                GridRepeatCols = cols,
                GridRepeatRows = rows,
                StrokeWidth = lineThickness,
                PatternSubLines = subLines
            });
            return this;
        }

        public FxShape2DBuilder Polygon(
            Vector2[] points,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            if (points == null || points.Length < 3) {
                throw new FxStudioBuildException("Polygon requires at least 3 vertices.");
            }

            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);

            int startIdx = _frame.PolylinePoints.Count;
            for (int i = 0; i < points.Length; i++) {
                FxValidate.Finite(points[i], $"points[{i}]", null, TrackKind);
                _frame.PolylinePoints.Add(points[i]);
            }

            int subStart = _frame.SubpathPointCounts.Count;
            _frame.SubpathPointCounts.Add(points.Length);

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Polygon,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                PointsStartIndex = startIdx,
                PointsCount = points.Length,
                SubpathStartsIndex = subStart,
                SubpathCount = 1
            });
            return this;
        }

        public FxShape2DBuilder RegularPolygon(
            float cx,
            float cy,
            float radius,
            int sides,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, TrackKind);
            FxValidate.Range(sides, 3, 64, nameof(sides), null, TrackKind);

            var verts = new Vector2[sides];
            float baseRad = angleDeg * Mathf.Deg2Rad;
            for (int i = 0; i < sides; i++) {
                float theta = baseRad + (i / (float)sides) * (Mathf.PI * 2f);
                verts[i] = new Vector2(cx + Mathf.Sin(theta) * radius, cy + Mathf.Cos(theta) * radius);
            }

            return Polygon(verts, op, smoothK);
        }

        public FxShape2DBuilder Star(
            float cx,
            float cy,
            float outerRadius,
            float innerRadius,
            int points,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(outerRadius, nameof(outerRadius), null, TrackKind);
            FxValidate.Positive(innerRadius, nameof(innerRadius), null, TrackKind);
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, TrackKind);
            FxValidate.Range(points, 3, 32, nameof(points), null, TrackKind);

            int totalVerts = points * 2;
            var verts = new Vector2[totalVerts];
            float baseRad = angleDeg * Mathf.Deg2Rad;
            for (int i = 0; i < totalVerts; i++) {
                float r = (i & 1) == 0 ? outerRadius : innerRadius;
                float theta = baseRad + (i / (float)totalVerts) * (Mathf.PI * 2f);
                verts[i] = new Vector2(cx + Mathf.Sin(theta) * r, cy + Mathf.Cos(theta) * r);
            }

            return Polygon(verts, op, smoothK);
        }

        public FxShape2DBuilder Petal(
            float cx,
            float cy,
            float length,
            float width,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(length, nameof(length), null, TrackKind);
            FxValidate.Positive(width, nameof(width), null, TrackKind);
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Petal,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                Size = new Vector2(width, length),
                AngleDeg = angleDeg
            });
            return this;
        }

        public FxShape2DBuilder Crescent(
            float cx,
            float cy,
            float outerRadius,
            float innerRadius,
            float innerOffsetX,
            float innerOffsetY,
            float angleDeg = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Positive(outerRadius, nameof(outerRadius), null, TrackKind);
            FxValidate.Positive(innerRadius, nameof(innerRadius), null, TrackKind);
            FxValidate.Finite(innerOffsetX, nameof(innerOffsetX), null, TrackKind);
            FxValidate.Finite(innerOffsetY, nameof(innerOffsetY), null, TrackKind);
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.Crescent,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                A = new Vector2(cx, cy),
                B = new Vector2(innerOffsetX, innerOffsetY),
                RadiusA = outerRadius,
                InnerRadius = innerRadius,
                AngleDeg = angleDeg
            });
            return this;
        }

        public FxShape2DBuilder HexGrid(
            int cols,
            int rows,
            float borderThickness,
            float cellFillAccent = 0f,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Range(cols, 1, 64, nameof(cols), null, TrackKind);
            FxValidate.Range(rows, 1, 64, nameof(rows), null, TrackKind);
            FxValidate.Positive(borderThickness, nameof(borderThickness), null, TrackKind);
            FxValidate.Range(cellFillAccent, 0f, 1f, nameof(cellFillAccent), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.HexGrid,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                GridRepeatCols = cols,
                GridRepeatRows = rows,
                StrokeWidth = borderThickness,
                PatternCellFillAccent = cellFillAccent
            });
            return this;
        }

        public FxShape2DBuilder VoronoiCells(
            int cellCount,
            uint seed,
            float crackWidth,
            bool invertCells = false,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f,
            bool encodeCellIdInB = false) {
            FxValidate.Range(cellCount, 2, 256, nameof(cellCount), null, TrackKind);
            FxValidate.Positive(crackWidth, nameof(crackWidth), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);

            AddCommand(new Shape2DCommand {
                Kind = Shape2DCommandKind.VoronoiCells,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                Count = cellCount,
                PatternSeed = seed,
                StrokeWidth = crackWidth,
                PatternInvertCells = invertCells,
                PatternEncodeCellIdInB = encodeCellIdInB
            });
            return this;
        }

        public FxShape2DBuilder MoveTo(float x, float y) {
            FxValidate.Finite(x, nameof(x), null, TrackKind);
            FxValidate.Finite(y, nameof(y), null, TrackKind);
            CommitPendingSubpath();
            _pathCurrent = new Vector2(x, y);
            _pathSubpathStart = _pathCurrent;
            _pendingPathPoints.Add(_pathCurrent);
            _currentSubpathPointCount = 1;
            return this;
        }

        public FxShape2DBuilder LineTo(float x, float y) {
            FxValidate.Finite(x, nameof(x), null, TrackKind);
            FxValidate.Finite(y, nameof(y), null, TrackKind);
            EnsurePathStarted();
            _pathCurrent = new Vector2(x, y);
            _pendingPathPoints.Add(_pathCurrent);
            _currentSubpathPointCount++;
            return this;
        }

        public FxShape2DBuilder QuadTo(float cx, float cy, float x, float y) {
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Finite(x, nameof(x), null, TrackKind);
            FxValidate.Finite(y, nameof(y), null, TrackKind);
            EnsurePathStarted();

            Vector2 p0 = _pathCurrent;
            Vector2 p1 = new Vector2(cx, cy);
            Vector2 p2 = new Vector2(x, y);
            const int steps = 14;
            for (int i = 1; i <= steps; i++) {
                float t = i / (float)steps;
                float u = 1f - t;
                Vector2 pt = (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
                _pendingPathPoints.Add(pt);
                _currentSubpathPointCount++;
            }

            _pathCurrent = p2;
            return this;
        }

        public FxShape2DBuilder CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) {
            FxValidate.Finite(c1x, nameof(c1x), null, TrackKind);
            FxValidate.Finite(c1y, nameof(c1y), null, TrackKind);
            FxValidate.Finite(c2x, nameof(c2x), null, TrackKind);
            FxValidate.Finite(c2y, nameof(c2y), null, TrackKind);
            FxValidate.Finite(x, nameof(x), null, TrackKind);
            FxValidate.Finite(y, nameof(y), null, TrackKind);
            EnsurePathStarted();

            Vector2 p0 = _pathCurrent;
            Vector2 p1 = new Vector2(c1x, c1y);
            Vector2 p2 = new Vector2(c2x, c2y);
            Vector2 p3 = new Vector2(x, y);
            const int steps = 18;
            for (int i = 1; i <= steps; i++) {
                float t = i / (float)steps;
                float u = 1f - t;
                float u2 = u * u;
                float t2 = t * t;
                Vector2 pt = (u2 * u) * p0 + (3f * u2 * t) * p1 + (3f * u * t2) * p2 + (t2 * t) * p3;
                _pendingPathPoints.Add(pt);
                _currentSubpathPointCount++;
            }

            _pathCurrent = p3;
            return this;
        }

        public FxShape2DBuilder ClosePath() {
            EnsurePathStarted();
            if (Vector2.SqrMagnitude(_pathCurrent - _pathSubpathStart) > 1e-8f) {
                _pendingPathPoints.Add(_pathSubpathStart);
                _currentSubpathPointCount++;
            }

            CommitPendingSubpath();
            return this;
        }

        public FxShape2DBuilder FillPath(ShapeCombineOp op = ShapeCombineOp.Union, float smoothK = 0.04f) {
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            CommitPendingSubpath();
            if (_pendingSubpathCounts.Count == 0) {
                throw new FxStudioBuildException("FillPath requires at least one path segment via MoveTo/LineTo/QuadTo/CubicTo.");
            }

            AddPolylineCommand(
                Shape2DCommandKind.PolylineFill,
                op,
                smoothK,
                0f,
                _pendingPathPoints,
                _pendingSubpathCounts);
            _pendingPathPoints.Clear();
            _pendingSubpathCounts.Clear();
            return this;
        }

        public FxShape2DBuilder StrokePath(float strokeWidth, ShapeCombineOp op = ShapeCombineOp.Union, float smoothK = 0.04f) {
            FxValidate.Positive(strokeWidth, nameof(strokeWidth), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            CommitPendingSubpath();
            if (_pendingSubpathCounts.Count == 0) {
                throw new FxStudioBuildException("StrokePath requires at least one path segment via MoveTo/LineTo/QuadTo/CubicTo.");
            }

            AddPolylineCommand(
                Shape2DCommandKind.PolylineStroke,
                op,
                smoothK,
                strokeWidth,
                _pendingPathPoints,
                _pendingSubpathCounts);
            _pendingPathPoints.Clear();
            _pendingSubpathCounts.Clear();
            return this;
        }

        public FxShape2DBuilder FillSvgPath(
            string svgPathData,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f,
            bool svgYDown = true) {
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            var pts = new List<Vector2>(64);
            var counts = new List<int>(8);
            FxSvgPathParser.Parse(svgPathData, _frame.ViewBoxHeight, svgYDown: false, pts, counts);
            int pointStart = _frame.PolylinePoints.Count;
            AddPolylineCommand(Shape2DCommandKind.PolylineFill, op, smoothK, 0f, pts, counts);
            if (svgYDown && pts.Count > 0) {
                _svgYDownSpans.Add((pointStart, pts.Count));
            }

            return this;
        }

        public FxShape2DBuilder StrokeSvgPath(
            string svgPathData,
            float strokeWidth,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f,
            bool svgYDown = true) {
            FxValidate.Positive(strokeWidth, nameof(strokeWidth), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            var pts = new List<Vector2>(64);
            var counts = new List<int>(8);
            FxSvgPathParser.Parse(svgPathData, _frame.ViewBoxHeight, svgYDown: false, pts, counts);
            int pointStart = _frame.PolylinePoints.Count;
            AddPolylineCommand(Shape2DCommandKind.PolylineStroke, op, smoothK, strokeWidth, pts, counts);
            if (svgYDown && pts.Count > 0) {
                _svgYDownSpans.Add((pointStart, pts.Count));
            }

            return this;
        }

        public FxShape2DBuilder FillContours(
            IReadOnlyList<Vector2> points,
            IReadOnlyList<int> subpathPointCounts,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            ValidateContours(points, subpathPointCounts, nameof(FillContours));
            AddPolylineCommand(Shape2DCommandKind.PolylineFill, op, smoothK, 0f, points, subpathPointCounts);
            return this;
        }

        public FxShape2DBuilder StrokeContours(
            IReadOnlyList<Vector2> points,
            IReadOnlyList<int> subpathPointCounts,
            float strokeWidth,
            ShapeCombineOp op = ShapeCombineOp.Union,
            float smoothK = 0.04f) {
            FxValidate.Positive(strokeWidth, nameof(strokeWidth), null, TrackKind);
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            ValidateContours(points, subpathPointCounts, nameof(StrokeContours));
            AddPolylineCommand(Shape2DCommandKind.PolylineStroke, op, smoothK, strokeWidth, points, subpathPointCounts);
            return this;
        }

        public FxShape2DBuilder Combine(ShapeCombineOp op, float smoothK = 0.04f) {
            FxValidate.NonNegative(smoothK, nameof(smoothK), null, TrackKind);
            EnsureLastCommand(nameof(Combine));
            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.Op = op;
            cmd.SmoothK = Mathf.Max(0.0001f, smoothK);
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder AsSmoothUnion(float smoothK = 0.04f) => Combine(ShapeCombineOp.SmoothUnion, smoothK);
        public FxShape2DBuilder AsSubtract() => Combine(ShapeCombineOp.Subtract);
        public FxShape2DBuilder AsSmoothSubtract(float smoothK = 0.04f) => Combine(ShapeCombineOp.SmoothSubtract, smoothK);
        public FxShape2DBuilder AsIntersect() => Combine(ShapeCombineOp.Intersect);

        public FxShape2DBuilder AsAccent(float strength = 1f) {
            FxValidate.Range(strength, 0f, 2f, nameof(strength), null, TrackKind);
            EnsureLastCommand(nameof(AsAccent));
            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.Op = ShapeCombineOp.PaintAccent;
            cmd.PaintStrength = strength;
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder MirrorX(bool enabled = true) {
            EnsureLastCommand(nameof(MirrorX));
            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.MirrorX = enabled;
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder MirrorY(bool enabled = true) {
            EnsureLastCommand(nameof(MirrorY));
            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.MirrorY = enabled;
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder RepeatRadial(int count, float cx, float cy, float startDeg = 0f) {
            EnsureLastCommand(nameof(RepeatRadial));
            FxValidate.Range(count, 2, 64, nameof(count), null, TrackKind);
            FxValidate.Finite(cx, nameof(cx), null, TrackKind);
            FxValidate.Finite(cy, nameof(cy), null, TrackKind);
            FxValidate.Finite(startDeg, nameof(startDeg), null, TrackKind);

            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.RadialRepeatCount = count;
            cmd.RadialCenter = new Vector2(cx, cy);
            cmd.RadialStartDeg = startDeg;
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder RepeatGrid(int cols, int rows, float staggerX = 0f) {
            EnsureLastCommand(nameof(RepeatGrid));
            FxValidate.Range(cols, 1, 32, nameof(cols), null, TrackKind);
            FxValidate.Range(rows, 1, 32, nameof(rows), null, TrackKind);
            FxValidate.Finite(staggerX, nameof(staggerX), null, TrackKind);

            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.GridRepeatCols = cols;
            cmd.GridRepeatRows = rows;
            cmd.GridStaggerX = staggerX;
            _frame.Commands[last] = cmd;
            return this;
        }

        public FxShape2DBuilder ScatterRandom(
            int count,
            uint seed,
            float minScale,
            float maxScale,
            float minRotDeg,
            float maxRotDeg,
            float minSpacing) {
            EnsureLastCommand(nameof(ScatterRandom));
            FxValidate.Range(count, 1, 128, nameof(count), null, TrackKind);
            FxValidate.Positive(minScale, nameof(minScale), null, TrackKind);
            FxValidate.Positive(maxScale, nameof(maxScale), null, TrackKind);
            FxValidate.OrderedMinMax(minScale, maxScale, nameof(minScale), nameof(maxScale), null, TrackKind);
            FxValidate.Finite(minRotDeg, nameof(minRotDeg), null, TrackKind);
            FxValidate.Finite(maxRotDeg, nameof(maxRotDeg), null, TrackKind);
            FxValidate.NonNegative(minSpacing, nameof(minSpacing), null, TrackKind);

            int last = _frame.Commands.Count - 1;
            Shape2DCommand cmd = _frame.Commands[last];
            cmd.ScatterCount = count;
            cmd.ScatterSeed = seed;
            cmd.ScatterMinScale = minScale;
            cmd.ScatterMaxScale = maxScale;
            cmd.ScatterMinRotDeg = minRotDeg;
            cmd.ScatterMaxRotDeg = maxRotDeg;
            cmd.ScatterMinSpacing = minSpacing;
            _frame.Commands[last] = cmd;
            return this;
        }

        internal CustomShape2DFrameSpec BuildFrame(string shapeName) {
            if (_currentSubpathPointCount > 0 || _pendingSubpathCounts.Count > 0) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{shapeName}' has an uncommitted path. Call FillPath() or StrokePath() after MoveTo/LineTo.");
            }

            if (_frame.Commands.Count == 0) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{shapeName}' must contain at least one shape command.");
            }

            var clone = new CustomShape2DFrameSpec {
                ViewBoxWidth = _frame.ViewBoxWidth,
                ViewBoxHeight = _frame.ViewBoxHeight,
                SoftEdge = _frame.SoftEdge,
                AutoFitEnabled = _frame.AutoFitEnabled,
                AutoFitMargin = _frame.AutoFitMargin,
                SeamlessTile = _frame.SeamlessTile,
                NoiseWarpStrength = _frame.NoiseWarpStrength,
                NoiseWarpScale = _frame.NoiseWarpScale,
                NoiseWarpSeedSalt = _frame.NoiseWarpSeedSalt,
                ChannelMode = _frame.ChannelMode
            };
            clone.Commands.AddRange(_frame.Commands);
            clone.PolylinePoints.AddRange(_frame.PolylinePoints);
            clone.SubpathPointCounts.AddRange(_frame.SubpathPointCounts);
            clone.ScalarData.AddRange(_frame.ScalarData);

            for (int i = 0; i < _svgYDownSpans.Count; i++) {
                (int start, int count) = _svgYDownSpans[i];
                int end = Mathf.Min(clone.PolylinePoints.Count, start + count);
                for (int p = start; p < end; p++) {
                    Vector2 pt = clone.PolylinePoints[p];
                    clone.PolylinePoints[p] = new Vector2(pt.x, clone.ViewBoxHeight - pt.y);
                }
            }

            return clone;
        }

        private void AddCommand(Shape2DCommand cmd) {
            if (_frame.Commands.Count >= CustomShape2DSpec.MaxCommandsPerFrame) {
                throw new FxStudioBuildException(
                    $"CustomShape2D exceeded maximum command limit ({CustomShape2DSpec.MaxCommandsPerFrame}).");
            }

            _frame.Commands.Add(cmd);
            _hasLastCommand = true;
        }

        private void AddPolylineCommand(
            Shape2DCommandKind kind,
            ShapeCombineOp op,
            float smoothK,
            float strokeWidth,
            IReadOnlyList<Vector2> pts,
            IReadOnlyList<int> counts) {
            int pointsStart = _frame.PolylinePoints.Count;
            for (int i = 0; i < pts.Count; i++) {
                _frame.PolylinePoints.Add(pts[i]);
            }

            int subStart = _frame.SubpathPointCounts.Count;
            for (int i = 0; i < counts.Count; i++) {
                _frame.SubpathPointCounts.Add(counts[i]);
            }

            AddCommand(new Shape2DCommand {
                Kind = kind,
                Op = op,
                SmoothK = Mathf.Max(0.0001f, smoothK),
                PaintStrength = 1f,
                StrokeWidth = strokeWidth,
                PointsStartIndex = pointsStart,
                PointsCount = pts.Count,
                SubpathStartsIndex = subStart,
                SubpathCount = counts.Count
            });
        }

        private static void ValidateContours(
            IReadOnlyList<Vector2> points,
            IReadOnlyList<int> subpathPointCounts,
            string caller) {
            if (points == null || points.Count < 2) {
                throw new FxStudioBuildException($"{caller} requires at least 2 points.");
            }

            if (subpathPointCounts == null || subpathPointCounts.Count == 0) {
                throw new FxStudioBuildException($"{caller} requires at least one subpath count.");
            }

            int sum = 0;
            for (int s = 0; s < subpathPointCounts.Count; s++) {
                if (subpathPointCounts[s] < 2) {
                    throw new FxStudioBuildException($"{caller} subpath[{s}] must contain at least 2 points.");
                }

                sum += subpathPointCounts[s];
            }

            if (sum != points.Count) {
                throw new FxStudioBuildException($"{caller} point count mismatch: sum={sum} != points.Count={points.Count}.");
            }

            for (int i = 0; i < points.Count; i++) {
                FxValidate.Finite(points[i], $"points[{i}]", null, TrackKind);
            }
        }

        private void CommitPendingSubpath() {
            if (_currentSubpathPointCount >= 2) {
                _pendingSubpathCounts.Add(_currentSubpathPointCount);
            } else if (_currentSubpathPointCount == 1) {
                _pendingPathPoints.RemoveAt(_pendingPathPoints.Count - 1);
            }

            _currentSubpathPointCount = 0;
        }

        private void EnsurePathStarted() {
            if (_currentSubpathPointCount <= 0) {
                throw new FxStudioBuildException("Path command requires MoveTo(x, y) first.");
            }
        }

        private void EnsureLastCommand(string methodName) {
            if (!_hasLastCommand || _frame.Commands.Count == 0) {
                throw new FxStudioBuildException($"{methodName}() must be called after adding a shape command.");
            }
        }
    }
}
