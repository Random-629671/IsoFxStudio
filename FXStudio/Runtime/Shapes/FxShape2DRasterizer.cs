using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public static class FxShape2DRasterizer {
        private const float EmptySentinelDistance = 1e4f;
        private const float TwoPi = Mathf.PI * 2f;

        private readonly struct JaggedSegmentData {
            public readonly Vector2 A;
            public readonly Vector2 B;
            public readonly float RadiusA;
            public readonly float RadiusB;
            public readonly float MinX;
            public readonly float MinY;
            public readonly float MaxX;
            public readonly float MaxY;

            public JaggedSegmentData(Vector2 a, Vector2 b, float radiusA, float radiusB, float minX, float minY, float maxX, float maxY) {
                A = a;
                B = b;
                RadiusA = radiusA;
                RadiusB = radiusB;
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
            }
        }

        private readonly struct CloudLobeData {
            public readonly Vector2 Pos;
            public readonly float InvRadius;
            public readonly float RadiusSq;
            public readonly float Peak;
            public readonly float MinX;
            public readonly float MinY;
            public readonly float MaxX;
            public readonly float MaxY;

            public CloudLobeData(Vector2 pos, float radius, float peak) {
                Pos = pos;
                InvRadius = 1f / radius;
                RadiusSq = radius * radius;
                Peak = peak;
                MinX = pos.x - radius;
                MinY = pos.y - radius;
                MaxX = pos.x + radius;
                MaxY = pos.y + radius;
            }
        }

        private struct CommandRuntimeData {
            public float MinX;
            public float MinY;
            public float MaxX;
            public float MaxY;
            public bool Unbounded;
            public int JaggedStartIndex;
            public int JaggedCount;
            public int CloudStartIndex;
            public int CloudCount;
            public float Feather;
            public float EffectivePaintStrength;
        }

        private readonly struct ScatterInstance {
            public readonly Vector2 Pos;
            public readonly float Scale;
            public readonly float RotDeg;

            public ScatterInstance(Vector2 pos, float scale, float rotDeg) {
                Pos = pos;
                Scale = scale;
                RotDeg = rotDeg;
            }
        }

        private struct PixelEvalResult {
            public float Distance;
            public float Accent;
            public float CellFillAlpha;
            public float CellCenterHeat;
            public bool HasCellHeat;
            public float RawBOverride;
            public bool HasRawBOverride;
        }

        private static readonly float[][] s_floatPool = new float[5][];
        private static Color32[] s_pixelScratch;

        private static float[] RentFloatBuffer(int slot, int requiredLength) {
            float[] buf = s_floatPool[slot];
            if (buf == null || buf.Length < requiredLength) {
                buf = new float[requiredLength];
                s_floatPool[slot] = buf;
            }

            return buf;
        }

        private static Color32[] RentPixelBuffer(int exactLength) {
            if (s_pixelScratch == null || s_pixelScratch.Length != exactLength) {
                s_pixelScratch = new Color32[exactLength];
            }

            return s_pixelScratch;
        }

        public static Texture2D Rasterize(CustomShape2DSpec spec, out Shape2DMetrics metrics) {
            return Rasterize(
                spec,
                out metrics,
                readable:
#if UNITY_EDITOR
                    true
#else
                    false
#endif
            );
        }

        public static Texture2D Rasterize(CustomShape2DSpec spec, out Shape2DMetrics metrics, bool readable) {
            if (spec == null) {
                throw new FxStudioBuildException("CustomShape2DSpec cannot be null.");
            }

            if (spec.IsRamp) {
                return RasterizeRamp(spec, readable, out metrics);
            }

            int frameRes = spec.Resolution;
            int cols = spec.GridCols;
            int rows = spec.GridRows;
            int texWidth = frameRes * cols;
            int texHeight = frameRes * rows;
            bool isFlipbook = spec.IsFlipbook;
            int tilePad = isFlipbook ? 1 : 0;

            int framePixels = frameRes * frameRes;
            Color32[] pixels = RentPixelBuffer(texWidth * texHeight);
            Array.Clear(pixels, 0, pixels.Length);
            float[] distBuffer = RentFloatBuffer(0, framePixels);
            float[] accentBuffer = RentFloatBuffer(1, framePixels);
            float[] fillBuffer = RentFloatBuffer(2, framePixels);
            float[] heatBuffer = RentFloatBuffer(3, framePixels);
            float[] rawBBuffer = RentFloatBuffer(4, framePixels);

            int totalActivePixels = 0;
            int minActiveX = texWidth;
            int minActiveY = texHeight;
            int maxActiveX = -1;
            int maxActiveY = -1;

            ScatterInstance[][][] allScatterCaches = new ScatterInstance[spec.TotalFrames][][];
            for (int f = 0; f < spec.TotalFrames; f++) {
                allScatterCaches[f] = BuildScatterCache(spec.Frames[f]);
            }

            bool hasSharedFlipbookFit = false;
            Vector2 sharedFitCenter = Vector2.zero;
            float sharedFitScale = 1f;
            if (isFlipbook && AnyFrameAutoFitEnabled(spec)) {
                hasSharedFlipbookFit = ComputeSharedFlipbookAutoFit(
                    spec,
                    allScatterCaches,
                    frameRes,
                    out sharedFitCenter,
                    out sharedFitScale);
            }

            for (int f = 0; f < spec.TotalFrames; f++) {
                CustomShape2DFrameSpec frame = spec.Frames[f];
                int col = f % cols;
                int rowFromTop = f / cols;
                int rowFromBottom = (rows - 1) - rowFromTop;
                int tileOriginX = col * frameRes;
                int tileOriginY = rowFromBottom * frameRes;

                RasterizeFrameIntoTile(
                    frame,
                    allScatterCaches[f],
                    hasSharedFlipbookFit,
                    sharedFitCenter,
                    sharedFitScale,
                    frameRes,
                    tilePad,
                    tileOriginX,
                    tileOriginY,
                    texWidth,
                    distBuffer,
                    accentBuffer,
                    fillBuffer,
                    heatBuffer,
                    rawBBuffer,
                    pixels,
                    ref totalActivePixels,
                    ref minActiveX,
                    ref minActiveY,
                    ref maxActiveX,
                    ref maxActiveY);
            }

            if (totalActivePixels == 0) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{spec.Name}' rasterized to 0 visible pixels. Ensure commands overlap the ViewBox.");
            }

            float invW = 1f / texWidth;
            float invH = 1f / texHeight;
            Rect tightBounds = Rect.MinMaxRect(
                minActiveX * invW,
                minActiveY * invH,
                (maxActiveX + 1) * invW,
                (maxActiveY + 1) * invH);

            Rect paddedBounds;
            if (spec.IsFlipbook || spec.IsSeamlessTile) {
                paddedBounds = new Rect(0f, 0f, 1f, 1f);
            } else {
                int padMinX = Mathf.Max(0, minActiveX - 1);
                int padMinY = Mathf.Max(0, minActiveY - 1);
                int padMaxX = Mathf.Min(texWidth - 1, maxActiveX + 1);
                int padMaxY = Mathf.Min(texHeight - 1, maxActiveY + 1);
                paddedBounds = Rect.MinMaxRect(
                    padMinX * invW,
                    padMinY * invH,
                    (padMaxX + 1) * invW,
                    (padMaxY + 1) * invH);
            }

            metrics = new Shape2DMetrics {
                Width = texWidth,
                Height = texHeight,
                ActivePixelCount = totalActivePixels,
                OccupancyRatio = totalActivePixels / (float)(texWidth * texHeight),
                TightUvBounds = tightBounds,
                PaddedTightUvBounds = paddedBounds
            };

            bool useMips = !spec.IsFlipbook;
            var texture = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, mipChain: useMips, linear: true) {
                name = $"FxStudio_Shape2D_{spec.Name}",
                wrapMode = spec.IsSeamlessTile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = useMips ? FilterMode.Trilinear : FilterMode.Bilinear,
                anisoLevel = useMips ? 8 : 1,
                hideFlags = HideFlags.HideAndDontSave
            };

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: useMips, makeNoLongerReadable: !readable);
            return texture;
        }

        private static Texture2D RasterizeRamp(CustomShape2DSpec spec, bool readable, out Shape2DMetrics metrics) {
            int w = spec.Width;
            int h = spec.Height;
            int totalPixels = w * h;
            var fullBounds = new Rect(0f, 0f, 1f, 1f);

            metrics = new Shape2DMetrics {
                Width = w,
                Height = h,
                ActivePixelCount = totalPixels,
                OccupancyRatio = 1f,
                TightUvBounds = fullBounds,
                PaddedTightUvBounds = fullBounds
            };

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false, linear: true) {
                name = $"FxStudio_Ramp2D_{spec.Name}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            texture.SetPixels32(spec.RampPixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: !readable);
            return texture;
        }

        public static Vector4 ToShaderTightBoundsVector(Rect bounds) {
            return new Vector4(bounds.xMin, bounds.yMin, bounds.xMax, bounds.yMax);
        }

        private static void RasterizeFrameIntoTile(
            CustomShape2DFrameSpec frame,
            ScatterInstance[][] scatterCache,
            bool useSharedFit,
            Vector2 sharedFitCenter,
            float sharedFitScale,
            int frameRes,
            int tilePad,
            int tileOriginX,
            int tileOriginY,
            int atlasWidth,
            float[] distBuffer,
            float[] accentBuffer,
            float[] fillBuffer,
            float[] heatBuffer,
            float[] rawBBuffer,
            Color32[] atlasPixels,
            ref int totalActivePixels,
            ref int minActiveX,
            ref int minActiveY,
            ref int maxActiveX,
            ref int maxActiveY) {
            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float baseFeather = Mathf.Max(frame.SoftEdge, Mathf.Min(vbW, vbH) / (frameRes * 1.15f));

            bool hasFit;
            Vector2 fitCenter;
            float fitScale;
            if (useSharedFit) {
                hasFit = true;
                fitCenter = sharedFitCenter;
                fitScale = sharedFitScale;
            } else {
                hasFit = ComputeAutoFitTransform(
                    frame,
                    scatterCache,
                    frameRes,
                    baseFeather,
                    out fitCenter,
                    out fitScale);
            }

            Vector2 viewCenter = new Vector2(vbW * 0.5f, vbH * 0.5f);
            float effectiveFeather = hasFit ? baseFeather / fitScale : baseFeather;
            int innerSpan = Mathf.Max(1, frameRes - tilePad * 2);

            PrecomputeFrameData(
                frame,
                scatterCache,
                effectiveFeather,
                out CommandRuntimeData[] runtimeData,
                out JaggedSegmentData[] jaggedSegs,
                out CloudLobeData[] cloudLobes);

            int[] rowActiveCount = new int[frameRes];
            int[] rowMinX = new int[frameRes];
            int[] rowMaxX = new int[frameRes];
            float[] rowMinDist = new float[frameRes];
            bool hasNoiseWarp = frame.NoiseWarpStrength > 1e-6f;
            float warpStrength = frame.NoiseWarpStrength;
            float warpScale = frame.NoiseWarpScale;
            uint warpSalt = frame.NoiseWarpSeedSalt;
            bool seamless = frame.SeamlessTile;
            float invFitScale = hasFit ? 1f / fitScale : 1f;

            if (frame.ChannelMode == Shape2DChannelMode.IndependentRgba) {
                int cmdCount = frame.Commands.Count;
                Parallel.For(0, frameRes, y => {
                    int rowAct = 0;
                    int rMinX = atlasWidth;
                    int rMaxX = -1;
                    bool inPadY = y < tilePad || y >= frameRes - tilePad;
                    float v = inPadY ? 0f : ((y - tilePad) + 0.5f) / innerSpan;
                    int atlasY = tileOriginY + y;
                    int atlasRowOffset = atlasY * atlasWidth + tileOriginX;

                    for (int x = 0; x < frameRes; x++) {
                        bool inPadX = x < tilePad || x >= frameRes - tilePad;
                        if (inPadX || inPadY) {
                            atlasPixels[atlasRowOffset + x] = new Color32(0, 0, 0, 0);
                            continue;
                        }

                        float u = ((x - tilePad) + 0.5f) / innerSpan;
                        Vector2 worldP = new Vector2(u * vbW, v * vbH);
                        if (hasFit) {
                            worldP = fitCenter + (worldP - viewCenter) * invFitScale;
                        }

                        if (hasNoiseWarp) {
                            worldP = ApplyNoiseWarp(worldP, vbW, vbH, warpStrength, warpScale, warpSalt, seamless);
                        }

                        float accR = 0f;
                        float accG = 0f;
                        float accB = 0f;
                        float accA = 0f;

                        for (int i = 0; i < cmdCount; i++) {
                            Shape2DCommand cmd = frame.Commands[i];
                            CommandRuntimeData rt = runtimeData[i];

                            ShapeChannel ch = cmd.TargetChannel;
                            if (ch == ShapeChannel.Default) {
                                ch = cmd.Op == ShapeCombineOp.PaintAccent ? ShapeChannel.B : ShapeChannel.RGBA;
                            }

                            bool outsideAabb = !rt.Unbounded &&
                                (worldP.x < rt.MinX || worldP.x > rt.MaxX || worldP.y < rt.MinY || worldP.y > rt.MaxY);
                            if (outsideAabb) {
                                if (cmd.Op == ShapeCombineOp.Intersect && !cmd.AdditiveBlend) {
                                    ApplyChannelOp(ch, 0f, ShapeCombineOp.Intersect, false, ref accR, ref accG, ref accB, ref accA);
                                }

                                continue;
                            }

                            ScatterInstance[] scatter = scatterCache != null ? scatterCache[i] : null;
                            float val;
                            if (cmd.Kind == Shape2DCommandKind.RadialGradient) {
                                val = EvaluateRadialGradientFull(frame, in cmd, in rt, scatter, worldP);
                            } else if (cmd.Kind == Shape2DCommandKind.MultiLobeCloud) {
                                val = EvaluateMultiLobeCloudFull(frame, in cmd, in rt, cloudLobes, scatter, worldP);
                            } else {
                                float cmdDist = EvaluateCommandFull(
                                    frame,
                                    in cmd,
                                    in rt,
                                    jaggedSegs,
                                    cloudLobes,
                                    scatter,
                                    worldP,
                                    out _,
                                    out _,
                                    out _,
                                    out _,
                                    out _);
                                val = SmoothStep(rt.Feather, -rt.Feather, cmdDist) * rt.EffectivePaintStrength;
                            }

                            ApplyChannelOp(ch, val, cmd.Op, cmd.AdditiveBlend, ref accR, ref accG, ref accB, ref accA);
                        }

                        byte r = ToByte(accR);
                        byte g = ToByte(accG);
                        byte b = ToByte(accB);
                        byte a = ToByte(accA);
                        atlasPixels[atlasRowOffset + x] = new Color32(r, g, b, a);

                        if (r > 5 || g > 5 || b > 5 || a > 5) {
                            int atlasX = tileOriginX + x;
                            rowAct++;
                            if (atlasX < rMinX) rMinX = atlasX;
                            if (atlasX > rMaxX) rMaxX = atlasX;
                        }
                    }

                    rowActiveCount[y] = rowAct;
                    rowMinX[y] = rMinX;
                    rowMaxX[y] = rMaxX;
                });

                for (int y = 0; y < frameRes; y++) {
                    if (rowActiveCount[y] <= 0) {
                        continue;
                    }

                    int atlasY = tileOriginY + y;
                    totalActivePixels += rowActiveCount[y];
                    if (rowMinX[y] < minActiveX) minActiveX = rowMinX[y];
                    if (rowMaxX[y] > maxActiveX) maxActiveX = rowMaxX[y];
                    if (atlasY < minActiveY) minActiveY = atlasY;
                    if (atlasY > maxActiveY) maxActiveY = atlasY;
                }

                return;
            }

            Parallel.For(0, frameRes, y => {
                bool inPadY = y < tilePad || y >= frameRes - tilePad;
                float v = inPadY ? 0f : ((y - tilePad) + 0.5f) / innerSpan;
                float localMinDist = 0f;
                int rowOffset = y * frameRes;

                for (int x = 0; x < frameRes; x++) {
                    int localIdx = rowOffset + x;
                    bool inPadX = x < tilePad || x >= frameRes - tilePad;
                    if (inPadX || inPadY) {
                        distBuffer[localIdx] = EmptySentinelDistance;
                        accentBuffer[localIdx] = 0f;
                        fillBuffer[localIdx] = 0f;
                        heatBuffer[localIdx] = -1f;
                        rawBBuffer[localIdx] = -1f;
                        continue;
                    }

                    float u = ((x - tilePad) + 0.5f) / innerSpan;
                    Vector2 worldP = new Vector2(u * vbW, v * vbH);
                    if (hasFit) {
                        worldP = fitCenter + (worldP - viewCenter) * invFitScale;
                    }

                    if (hasNoiseWarp) {
                        worldP = ApplyNoiseWarp(worldP, vbW, vbH, warpStrength, warpScale, warpSalt, seamless);
                    }

                    PixelEvalResult eval = EvaluateFrameAtPoint(
                        frame,
                        scatterCache,
                        runtimeData,
                        jaggedSegs,
                        cloudLobes,
                        worldP,
                        effectiveFeather,
                        includeAccent: true);

                    distBuffer[localIdx] = eval.Distance;
                    accentBuffer[localIdx] = eval.Accent;
                    fillBuffer[localIdx] = eval.CellFillAlpha;
                    heatBuffer[localIdx] = eval.HasCellHeat ? eval.CellCenterHeat : -1f;
                    rawBBuffer[localIdx] = eval.HasRawBOverride ? eval.RawBOverride : -1f;
                    if (eval.Distance < localMinDist) {
                        localMinDist = eval.Distance;
                    }
                }

                rowMinDist[y] = localMinDist;
            });

            float minDist = 0f;
            for (int y = 0; y < frameRes; y++) {
                if (rowMinDist[y] < minDist) {
                    minDist = rowMinDist[y];
                }
            }

            float maxInnerDepth = Mathf.Max(effectiveFeather * 2f, -minDist);
            Parallel.For(0, frameRes, y => {
                int atlasY = tileOriginY + y;
                int rowOffset = y * frameRes;
                int atlasRowOffset = atlasY * atlasWidth + tileOriginX;
                int rowAct = 0;
                int rMinX = atlasWidth;
                int rMaxX = -1;

                for (int x = 0; x < frameRes; x++) {
                    int localIdx = rowOffset + x;
                    float d = distBuffer[localIdx];
                    float sdfAlpha = SmoothStep(effectiveFeather, -effectiveFeather, d);
                    float alpha = Mathf.Max(sdfAlpha, fillBuffer[localIdx]);

                    float coreHeat = heatBuffer[localIdx] >= 0f
                        ? heatBuffer[localIdx]
                        : (d < 0f ? Mathf.Clamp01((-d) / maxInnerDepth) : 0f);
                    float accentMask = rawBBuffer[localIdx] >= 0f
                        ? Mathf.Clamp01(rawBBuffer[localIdx])
                        : Mathf.Clamp01(accentBuffer[localIdx]) * SmoothStep(0.01f, 0.25f, alpha);

                    byte r = ToByte(alpha);
                    byte g = ToByte(coreHeat);
                    byte b = ToByte(accentMask);

                    atlasPixels[atlasRowOffset + x] = new Color32(r, g, b, r);

                    if (r > 5) {
                        int atlasX = tileOriginX + x;
                        rowAct++;
                        if (atlasX < rMinX) rMinX = atlasX;
                        if (atlasX > rMaxX) rMaxX = atlasX;
                    }
                }

                rowActiveCount[y] = rowAct;
                rowMinX[y] = rMinX;
                rowMaxX[y] = rMaxX;
            });

            for (int y = 0; y < frameRes; y++) {
                if (rowActiveCount[y] <= 0) {
                    continue;
                }

                int atlasY = tileOriginY + y;
                totalActivePixels += rowActiveCount[y];
                if (rowMinX[y] < minActiveX) minActiveX = rowMinX[y];
                if (rowMaxX[y] > maxActiveX) maxActiveX = rowMaxX[y];
                if (atlasY < minActiveY) minActiveY = atlasY;
                if (atlasY > maxActiveY) maxActiveY = atlasY;
            }
        }

        private static ScatterInstance[][] BuildScatterCache(CustomShape2DFrameSpec frame) {
            ScatterInstance[][] cache = null;
            for (int i = 0; i < frame.Commands.Count; i++) {
                Shape2DCommand cmd = frame.Commands[i];
                if (cmd.ScatterCount <= 0) {
                    continue;
                }

                if (cache == null) {
                    cache = new ScatterInstance[frame.Commands.Count][];
                }

                cache[i] = GenerateScatterInstances(frame.ViewBoxWidth, frame.ViewBoxHeight, frame.SeamlessTile, in cmd);
            }

            return cache;
        }

        private static ScatterInstance[] GenerateScatterInstances(float vbW, float vbH, bool wrapToroidal, in Shape2DCommand cmd) {
            uint rngState = cmd.ScatterSeed == 0u ? 1u : cmd.ScatterSeed;
            NextUnitFloat(ref rngState);
            NextUnitFloat(ref rngState);

            var list = new List<ScatterInstance>(cmd.ScatterCount);
            float halfW = vbW * 0.5f;
            float halfH = vbH * 0.5f;
            float minSpacingSq = cmd.ScatterMinSpacing * cmd.ScatterMinSpacing;
            int maxAttempts = Mathf.Max(cmd.ScatterCount * 64, 256);

            for (int attempt = 0; attempt < maxAttempts && list.Count < cmd.ScatterCount; attempt++) {
                float x = NextUnitFloat(ref rngState) * vbW;
                float y = NextUnitFloat(ref rngState) * vbH;

                if (minSpacingSq > 1e-8f) {
                    bool tooClose = false;
                    for (int k = 0; k < list.Count; k++) {
                        float dx = Mathf.Abs(x - list[k].Pos.x);
                        float dy = Mathf.Abs(y - list[k].Pos.y);
                        if (wrapToroidal) {
                            if (dx > halfW) {
                                dx = vbW - dx;
                            }

                            if (dy > halfH) {
                                dy = vbH - dy;
                            }
                        }

                        if (dx * dx + dy * dy < minSpacingSq) {
                            tooClose = true;
                            break;
                        }
                    }

                    if (tooClose) {
                        continue;
                    }
                }

                float scale = Mathf.Lerp(cmd.ScatterMinScale, cmd.ScatterMaxScale, NextUnitFloat(ref rngState));
                float rot = Mathf.Lerp(cmd.ScatterMinRotDeg, cmd.ScatterMaxRotDeg, NextUnitFloat(ref rngState));
                list.Add(new ScatterInstance(new Vector2(x, y), scale, rot));
            }

            return list.ToArray();
        }

        private static float NextUnitFloat(ref uint state) {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00FFFFFFu) / 16777216f;
        }

        private static bool AnyFrameAutoFitEnabled(CustomShape2DSpec spec) {
            for (int i = 0; i < spec.TotalFrames; i++) {
                if (spec.Frames[i].AutoFitEnabled && !spec.Frames[i].SeamlessTile) {
                    return true;
                }
            }

            return false;
        }

        private static bool ComputeSharedFlipbookAutoFit(
            CustomShape2DSpec spec,
            ScatterInstance[][][] allScatterCaches,
            int frameRes,
            out Vector2 shapeCenter,
            out float fitScale) {
            CustomShape2DFrameSpec refFrame = spec.Frames[0];
            float vbW = refFrame.ViewBoxWidth;
            float vbH = refFrame.ViewBoxHeight;
            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;
            float maxMargin = 0f;
            bool anyInside = false;

            for (int f = 0; f < spec.TotalFrames; f++) {
                CustomShape2DFrameSpec frame = spec.Frames[f];
                if (frame.AutoFitMargin > maxMargin) {
                    maxMargin = frame.AutoFitMargin;
                }

                float feather = Mathf.Max(frame.SoftEdge, Mathf.Min(frame.ViewBoxWidth, frame.ViewBoxHeight) / (frameRes * 1.15f));
                if (AccumulateFrameBounds(
                    frame,
                    allScatterCaches[f],
                    frameRes,
                    feather,
                    ref minX,
                    ref minY,
                    ref maxX,
                    ref maxY)) {
                    anyInside = true;
                }
            }

            if (!anyInside) {
                shapeCenter = new Vector2(vbW * 0.5f, vbH * 0.5f);
                fitScale = 1f;
                return false;
            }

            float spanX = Mathf.Max(1e-4f, maxX - minX);
            float spanY = Mathf.Max(1e-4f, maxY - minY);
            float availW = vbW * Mathf.Max(0.1f, 1f - 2f * maxMargin);
            float availH = vbH * Mathf.Max(0.1f, 1f - 2f * maxMargin);
            shapeCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            fitScale = Mathf.Min(availW / spanX, availH / spanY);
            return true;
        }

        private static bool AccumulateFrameBounds(
            CustomShape2DFrameSpec frame,
            ScatterInstance[][] scatterCache,
            int frameRes,
            float feather,
            ref float minX,
            ref float minY,
            ref float maxX,
            ref float maxY) {
            int grid = Mathf.Clamp(frameRes / 2, 32, 64);
            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            bool anyInside = false;
            bool hasWarp = frame.NoiseWarpStrength > 1e-6f;
            bool isIndependent = frame.ChannelMode == Shape2DChannelMode.IndependentRgba;

            PrecomputeFrameData(
                frame,
                scatterCache,
                feather,
                out CommandRuntimeData[] runtimeData,
                out JaggedSegmentData[] jaggedSegs,
                out CloudLobeData[] cloudLobes);

            for (int y = 0; y < grid; y++) {
                float py = ((y + 0.5f) / grid) * vbH;
                for (int x = 0; x < grid; x++) {
                    float px = ((x + 0.5f) / grid) * vbW;
                    Vector2 sampleP = new Vector2(px, py);
                    if (hasWarp) {
                        sampleP = ApplyNoiseWarp(
                            sampleP,
                            vbW,
                            vbH,
                            frame.NoiseWarpStrength,
                            frame.NoiseWarpScale,
                            frame.NoiseWarpSeedSalt,
                            frame.SeamlessTile);
                    }

                    bool hit;
                    if (isIndependent) {
                        hit = false;
                        for (int i = 0; i < frame.Commands.Count; i++) {
                            Shape2DCommand cmd = frame.Commands[i];
                            CommandRuntimeData rt = runtimeData[i];
                            if (!rt.Unbounded && (sampleP.x < rt.MinX || sampleP.x > rt.MaxX || sampleP.y < rt.MinY || sampleP.y > rt.MaxY)) {
                                continue;
                            }

                            ScatterInstance[] sc = scatterCache != null ? scatterCache[i] : null;
                            float v;
                            if (cmd.Kind == Shape2DCommandKind.RadialGradient) {
                                v = EvaluateRadialGradientFull(frame, in cmd, in rt, sc, sampleP);
                            } else if (cmd.Kind == Shape2DCommandKind.MultiLobeCloud) {
                                v = EvaluateMultiLobeCloudFull(frame, in cmd, in rt, cloudLobes, sc, sampleP);
                            } else {
                                float cd = EvaluateCommandFull(frame, in cmd, in rt, jaggedSegs, cloudLobes, sc, sampleP, out _, out _, out _, out _, out _);
                                v = SmoothStep(rt.Feather, -rt.Feather, cd) * rt.EffectivePaintStrength;
                            }

                            if (v > 0.02f) {
                                hit = true;
                                break;
                            }
                        }
                    } else {
                        PixelEvalResult eval = EvaluateFrameAtPoint(
                            frame,
                            scatterCache,
                            runtimeData,
                            jaggedSegs,
                            cloudLobes,
                            sampleP,
                            feather,
                            includeAccent: false);
                        hit = eval.Distance <= feather || eval.CellFillAlpha > 0.01f;
                    }

                    if (hit) {
                        anyInside = true;
                        if (px < minX) minX = px;
                        if (px > maxX) maxX = px;
                        if (py < minY) minY = py;
                        if (py > maxY) maxY = py;
                    }
                }
            }

            if (anyInside) {
                float cellPadX = (vbW / grid) * 0.5f;
                float cellPadY = (vbH / grid) * 0.5f;
                minX -= cellPadX;
                maxX += cellPadX;
                minY -= cellPadY;
                maxY += cellPadY;
            }

            return anyInside;
        }

        private static bool ComputeAutoFitTransform(
            CustomShape2DFrameSpec frame,
            ScatterInstance[][] scatterCache,
            int frameRes,
            float feather,
            out Vector2 shapeCenter,
            out float fitScale) {
            shapeCenter = new Vector2(frame.ViewBoxWidth * 0.5f, frame.ViewBoxHeight * 0.5f);
            fitScale = 1f;
            if (!frame.AutoFitEnabled || frame.SeamlessTile) {
                return false;
            }

            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;
            if (!AccumulateFrameBounds(frame, scatterCache, frameRes, feather, ref minX, ref minY, ref maxX, ref maxY)) {
                return false;
            }

            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float spanX = Mathf.Max(1e-4f, maxX - minX);
            float spanY = Mathf.Max(1e-4f, maxY - minY);
            float availW = vbW * Mathf.Max(0.1f, 1f - 2f * frame.AutoFitMargin);
            float availH = vbH * Mathf.Max(0.1f, 1f - 2f * frame.AutoFitMargin);

            shapeCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            fitScale = Mathf.Min(availW / spanX, availH / spanY);
            return true;
        }

        private static PixelEvalResult EvaluateFrameAtPoint(
            CustomShape2DFrameSpec frame,
            ScatterInstance[][] scatterCache,
            CommandRuntimeData[] runtimeData,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            Vector2 p,
            float feather,
            bool includeAccent) {
            float d = EmptySentinelDistance;
            float accent = 0f;
            float fillAlpha = 0f;
            float cellHeat = 0f;
            bool hasCellHeat = false;
            float rawBOverride = 0f;
            bool hasRawBOverride = false;
            bool hasShape = false;

            for (int i = 0; i < frame.Commands.Count; i++) {
                Shape2DCommand cmd = frame.Commands[i];
                if (cmd.Op == ShapeCombineOp.PaintAccent && !includeAccent) {
                    continue;
                }

                CommandRuntimeData rt = runtimeData[i];
                bool outsideAabb = !rt.Unbounded &&
                    (p.x < rt.MinX || p.x > rt.MaxX || p.y < rt.MinY || p.y > rt.MaxY);
                if (outsideAabb) {
                    if (cmd.Op == ShapeCombineOp.Intersect && hasShape) {
                        d = EmptySentinelDistance;
                        fillAlpha = 0f;
                    }

                    continue;
                }

                ScatterInstance[] scatter = scatterCache != null ? scatterCache[i] : null;

                if (cmd.Kind == Shape2DCommandKind.RadialGradient) {
                    float gVal = EvaluateRadialGradientFull(frame, in cmd, in rt, scatter, p);
                    if (cmd.Op == ShapeCombineOp.PaintAccent) {
                        if (gVal > accent) accent = gVal;
                    } else if (cmd.Op == ShapeCombineOp.Subtract || cmd.Op == ShapeCombineOp.SmoothSubtract) {
                        fillAlpha = Mathf.Clamp01(fillAlpha * (1f - gVal));
                    } else if (cmd.Op == ShapeCombineOp.Intersect) {
                        fillAlpha = Mathf.Min(fillAlpha, gVal);
                    } else if (gVal > fillAlpha) {
                        fillAlpha = gVal;
                    }

                    continue;
                }

                if (cmd.Kind == Shape2DCommandKind.MultiLobeCloud) {
                    float cVal = EvaluateMultiLobeCloudFull(frame, in cmd, in rt, cloudLobes, scatter, p);
                    if (cmd.Op == ShapeCombineOp.PaintAccent) {
                        if (cVal > accent) accent = cVal;
                    } else if (cmd.Op == ShapeCombineOp.Subtract || cmd.Op == ShapeCombineOp.SmoothSubtract) {
                        fillAlpha = Mathf.Clamp01(fillAlpha * (1f - cVal));
                    } else if (cmd.Op == ShapeCombineOp.Intersect) {
                        fillAlpha = Mathf.Min(fillAlpha, cVal);
                    } else if (cVal > fillAlpha) {
                        fillAlpha = cVal;
                    }

                    continue;
                }

                float cmdDist = EvaluateCommandFull(
                    frame,
                    in cmd,
                    in rt,
                    jaggedSegs,
                    cloudLobes,
                    scatter,
                    p,
                    out float hexDist01,
                    out float voronoiCellId,
                    out bool hasVoronoiCellId,
                    out float patternHeat,
                    out bool hasPatternHeat);

                switch (cmd.Op) {
                    case ShapeCombineOp.Union:
                        d = hasShape ? Mathf.Min(d, cmdDist) : cmdDist;
                        hasShape = true;
                        ApplyPatternMetadata(
                            in cmd,
                            cmdDist,
                            rt.Feather,
                            includeAccent,
                            hexDist01,
                            voronoiCellId,
                            hasVoronoiCellId,
                            patternHeat,
                            hasPatternHeat,
                            ref cellHeat,
                            ref hasCellHeat,
                            ref fillAlpha,
                            ref accent,
                            ref rawBOverride,
                            ref hasRawBOverride);
                        break;
                    case ShapeCombineOp.SmoothUnion:
                        d = hasShape ? SmoothMin(d, cmdDist, cmd.SmoothK) : cmdDist;
                        hasShape = true;
                        ApplyPatternMetadata(
                            in cmd,
                            cmdDist,
                            rt.Feather,
                            includeAccent,
                            hexDist01,
                            voronoiCellId,
                            hasVoronoiCellId,
                            patternHeat,
                            hasPatternHeat,
                            ref cellHeat,
                            ref hasCellHeat,
                            ref fillAlpha,
                            ref accent,
                            ref rawBOverride,
                            ref hasRawBOverride);
                        break;
                    case ShapeCombineOp.Subtract:
                        if (hasShape) {
                            d = Mathf.Max(d, -cmdDist);
                            if (cmdDist < 0f) {
                                fillAlpha *= SmoothStep(-rt.Feather, rt.Feather, cmdDist);
                            }
                        }

                        break;
                    case ShapeCombineOp.SmoothSubtract:
                        if (hasShape) {
                            d = SmoothMax(d, -cmdDist, cmd.SmoothK);
                            if (cmdDist < 0f) {
                                fillAlpha *= SmoothStep(-rt.Feather, rt.Feather, cmdDist);
                            }
                        }

                        break;
                    case ShapeCombineOp.Intersect:
                        if (hasShape) {
                            d = Mathf.Max(d, cmdDist);
                            fillAlpha *= SmoothStep(rt.Feather, -rt.Feather, cmdDist);
                        } else {
                            d = EmptySentinelDistance;
                        }

                        break;
                    case ShapeCombineOp.PaintAccent: {
                        float a = SmoothStep(rt.Feather, -rt.Feather, cmdDist) * rt.EffectivePaintStrength;
                        if (a > accent) {
                            accent = a;
                        }

                        break;
                    }
                }
            }

            return new PixelEvalResult {
                Distance = hasShape ? d : EmptySentinelDistance,
                Accent = accent,
                CellFillAlpha = fillAlpha,
                CellCenterHeat = cellHeat,
                HasCellHeat = hasCellHeat,
                RawBOverride = rawBOverride,
                HasRawBOverride = hasRawBOverride
            };
        }

        private static void ApplyPatternMetadata(
            in Shape2DCommand cmd,
            float cmdDist,
            float feather,
            bool includeAccent,
            float hexDist01,
            float voronoiCellId,
            bool hasVoronoiCellId,
            float patternHeat,
            bool hasPatternHeat,
            ref float cellHeat,
            ref bool hasCellHeat,
            ref float fillAlpha,
            ref float accent,
            ref float rawBOverride,
            ref bool hasRawBOverride) {
            if (cmd.Kind == Shape2DCommandKind.HexGrid) {
                hasCellHeat = true;
                cellHeat = Mathf.Max(cellHeat, 1f - Mathf.Clamp01(hexDist01 * 2f));
                if (cmd.PatternCellFillAccent > 0f) {
                    fillAlpha = Mathf.Max(fillAlpha, cmd.PatternCellFillAccent);
                }

                if (includeAccent) {
                    float borderAccent = SmoothStep(feather, -feather, cmdDist);
                    if (borderAccent > accent) {
                        accent = borderAccent;
                    }
                }
            } else if (hasVoronoiCellId) {
                hasRawBOverride = true;
                rawBOverride = voronoiCellId;
            } else if (hasPatternHeat) {
                hasCellHeat = true;
                cellHeat = Mathf.Max(cellHeat, patternHeat);
            }
        }

        private static bool IsSelfTiledPattern(Shape2DCommandKind kind) {
            return kind == Shape2DCommandKind.HexGrid || kind == Shape2DCommandKind.GridLines;
        }

        private static float EvaluateCommandFull(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            ScatterInstance[] scatter,
            Vector2 p,
            out float hexDist01,
            out float voronoiCellId,
            out bool hasVoronoiCellId,
            out float patternHeat,
            out bool hasPatternHeat) {
            hexDist01 = 0.5f;
            voronoiCellId = 0f;
            hasVoronoiCellId = false;
            patternHeat = 0f;
            hasPatternHeat = false;

            if (scatter != null && scatter.Length > 0) {
                return EvaluateScattered(
                    frame,
                    in cmd,
                    in rt,
                    jaggedSegs,
                    cloudLobes,
                    scatter,
                    p,
                    out hexDist01,
                    out voronoiCellId,
                    out hasVoronoiCellId,
                    out patternHeat,
                    out hasPatternHeat);
            }

            if (!IsSelfTiledPattern(cmd.Kind) && (cmd.GridRepeatCols > 1 || cmd.GridRepeatRows > 1)) {
                return EvaluateRepeatGrid(
                    frame,
                    in cmd,
                    in rt,
                    jaggedSegs,
                    cloudLobes,
                    p,
                    out hexDist01,
                    out voronoiCellId,
                    out hasVoronoiCellId,
                    out patternHeat,
                    out hasPatternHeat);
            }

            if (frame.SeamlessTile && !IsSelfTiledPattern(cmd.Kind) && cmd.Kind != Shape2DCommandKind.VoronoiCells) {
                float best = EmptySentinelDistance;
                float vbW = frame.ViewBoxWidth;
                float vbH = frame.ViewBoxHeight;
                for (int oy = -1; oy <= 1; oy++) {
                    for (int ox = -1; ox <= 1; ox++) {
                        Vector2 shifted = new Vector2(p.x + ox * vbW, p.y + oy * vbH);
                        float d = EvaluateCommandWithSymmetry(
                            frame,
                            in cmd,
                            in rt,
                            jaggedSegs,
                            cloudLobes,
                            shifted,
                            out float cHex,
                            out float cVorId,
                            out bool cHasVor,
                            out float cHeat,
                            out bool cHasHeat);
                        if (d < best) {
                            best = d;
                            hexDist01 = cHex;
                            voronoiCellId = cVorId;
                            hasVoronoiCellId = cHasVor;
                            patternHeat = cHeat;
                            hasPatternHeat = cHasHeat;
                        }
                    }
                }

                return best;
            }

            return EvaluateCommandWithSymmetry(
                frame,
                in cmd,
                in rt,
                jaggedSegs,
                cloudLobes,
                p,
                out hexDist01,
                out voronoiCellId,
                out hasVoronoiCellId,
                out patternHeat,
                out hasPatternHeat);
        }

        private static float EvaluateScattered(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            ScatterInstance[] scatter,
            Vector2 p,
            out float hexDist01,
            out float voronoiCellId,
            out bool hasVoronoiCellId,
            out float patternHeat,
            out bool hasPatternHeat) {
            hexDist01 = 0.5f;
            voronoiCellId = 0f;
            hasVoronoiCellId = false;
            patternHeat = 0f;
            hasPatternHeat = false;

            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float halfW = vbW * 0.5f;
            float halfH = vbH * 0.5f;
            bool wrap = frame.SeamlessTile;
            Vector2 viewCenter = new Vector2(halfW, halfH);
            float best = EmptySentinelDistance;

            for (int i = 0; i < scatter.Length; i++) {
                ScatterInstance inst = scatter[i];
                float dx = p.x - inst.Pos.x;
                float dy = p.y - inst.Pos.y;
                if (wrap) {
                    if (dx > halfW) dx -= vbW;
                    else if (dx < -halfW) dx += vbW;
                    if (dy > halfH) dy -= vbH;
                    else if (dy < -halfH) dy += vbH;
                }

                Vector2 localOffset = Rotate2D(new Vector2(dx, dy), -inst.RotDeg) / inst.Scale;
                float d = EvaluateCommandWithSymmetry(
                    frame,
                    in cmd,
                    in rt,
                    jaggedSegs,
                    cloudLobes,
                    viewCenter + localOffset,
                    out float cHex,
                    out float cVorId,
                    out bool cHasVor,
                    out float cHeat,
                    out bool cHasHeat) * inst.Scale;
                if (d < best) {
                    best = d;
                    hexDist01 = cHex;
                    voronoiCellId = cVorId;
                    hasVoronoiCellId = cHasVor;
                    patternHeat = cHeat;
                    hasPatternHeat = cHasHeat;
                }
            }

            return best;
        }

        private static float EvaluateRepeatGrid(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            Vector2 p,
            out float hexDist01,
            out float voronoiCellId,
            out bool hasVoronoiCellId,
            out float patternHeat,
            out bool hasPatternHeat) {
            hexDist01 = 0.5f;
            voronoiCellId = 0f;
            hasVoronoiCellId = false;
            patternHeat = 0f;
            hasPatternHeat = false;

            int cols = Mathf.Max(1, cmd.GridRepeatCols);
            int rows = Mathf.Max(1, cmd.GridRepeatRows);
            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float cellW = vbW / cols;
            float cellH = vbH / rows;
            Vector2 viewCenter = new Vector2(vbW * 0.5f, vbH * 0.5f);

            int baseRow = Mathf.FloorToInt(p.y / cellH);
            float best = EmptySentinelDistance;

            for (int ry = baseRow - 1; ry <= baseRow + 1; ry++) {
                if (!frame.SeamlessTile && (ry < 0 || ry >= rows)) {
                    continue;
                }

                int wrappedRow = WrapMod(ry, rows);
                float stagger = ((wrappedRow & 1) != 0) ? cmd.GridStaggerX * cellW : 0f;
                int baseCol = Mathf.FloorToInt((p.x - stagger) / cellW);

                for (int rx = baseCol - 1; rx <= baseCol + 1; rx++) {
                    if (!frame.SeamlessTile && (rx < 0 || rx >= cols)) {
                        continue;
                    }

                    Vector2 cellCenter = new Vector2((rx + 0.5f) * cellW + stagger, (ry + 0.5f) * cellH);
                    Vector2 localP = viewCenter + (p - cellCenter);
                    float d = EvaluateCommandWithSymmetry(
                        frame,
                        in cmd,
                        in rt,
                        jaggedSegs,
                        cloudLobes,
                        localP,
                        out float cHex,
                        out float cVorId,
                        out bool cHasVor,
                        out float cHeat,
                        out bool cHasHeat);
                    if (d < best) {
                        best = d;
                        hexDist01 = cHex;
                        voronoiCellId = cVorId;
                        hasVoronoiCellId = cHasVor;
                        patternHeat = cHeat;
                        hasPatternHeat = cHasHeat;
                    }
                }
            }

            return best;
        }

        private static float EvaluateHexGridSdf(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p,
            out float hexDist01) {
            const float sqrt3 = 1.73205081f;
            int cols = Mathf.Max(1, cmd.GridRepeatCols);
            int rows = Mathf.Max(1, cmd.GridRepeatRows);
            if (frame.SeamlessTile && (rows & 1) == 1) {
                rows += 1;
            }

            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float cellW = vbW / cols;
            float halfBorder = Mathf.Clamp(cmd.StrokeWidth / Mathf.Max(1e-5f, cellW), 0.004f, 0.92f) * 0.5f;

            Vector2 q = new Vector2((p.x / vbW) * cols, (p.y / vbH) * (rows * 0.5f * sqrt3));
            const float rx = 1f;
            const float ry = sqrt3;
            const float hrx = 0.5f;
            const float hry = sqrt3 * 0.5f;

            Vector2 a = new Vector2(PosMod(q.x, rx) - hrx, PosMod(q.y, ry) - hry);
            Vector2 b = new Vector2(PosMod(q.x - hrx, rx) - hrx, PosMod(q.y - hry, ry) - hry);
            Vector2 gv = a.sqrMagnitude < b.sqrMagnitude ? a : b;

            float ax = Mathf.Abs(gv.x);
            float ay = Mathf.Abs(gv.y);
            hexDist01 = Mathf.Max(ax, ax * 0.5f + ay * 0.8660254f);
            float distToEdge = 0.5f - hexDist01;
            return (distToEdge - halfBorder) * cellW;
        }

        private static float EvaluateVoronoiCellsSdf(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p,
            out float cellId01,
            out bool hasCellId) {
            int cellCount = Mathf.Max(2, cmd.Count);
            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float aspect = vbW / Mathf.Max(1e-4f, vbH);
            int gCols = Mathf.Max(2, Mathf.RoundToInt(Mathf.Sqrt(cellCount * aspect)));
            int gRows = Mathf.Max(2, Mathf.RoundToInt(cellCount / (float)gCols));
            float cellW = vbW / gCols;
            float cellH = vbH / gRows;

            int baseX = Mathf.FloorToInt(p.x / cellW);
            int baseY = Mathf.FloorToInt(p.y / cellH);

            int bestOx = 0;
            int bestOy = 0;
            int bestWx = 0;
            int bestWy = 0;
            Vector2 bestSeed = Vector2.zero;
            float minDistSq = float.MaxValue;

            for (int oy = -1; oy <= 1; oy++) {
                int ny = baseY + oy;
                int wy = WrapMod(ny, gRows);
                for (int ox = -1; ox <= 1; ox++) {
                    int nx = baseX + ox;
                    int wx = WrapMod(nx, gCols);

                    float jx = 0.12f + 0.76f * HashGrid(wx, wy, cmd.PatternSeed);
                    float jy = 0.12f + 0.76f * HashGrid(wx, wy, cmd.PatternSeed ^ 0x85EBCA6Bu);
                    Vector2 seedPos = new Vector2((nx + jx) * cellW, (ny + jy) * cellH);
                    float dSq = (p - seedPos).sqrMagnitude;
                    if (dSq < minDistSq) {
                        minDistSq = dSq;
                        bestOx = ox;
                        bestOy = oy;
                        bestWx = wx;
                        bestWy = wy;
                        bestSeed = seedPos;
                    }
                }
            }

            int bestNx = baseX + bestOx;
            int bestNy = baseY + bestOy;
            float minEdgeDist = float.MaxValue;
            for (int oy = -1; oy <= 1; oy++) {
                int ny = bestNy + oy;
                int wy = WrapMod(ny, gRows);
                for (int ox = -1; ox <= 1; ox++) {
                    if (ox == 0 && oy == 0) {
                        continue;
                    }

                    int nx = bestNx + ox;
                    int wx = WrapMod(nx, gCols);
                    float jx = 0.12f + 0.76f * HashGrid(wx, wy, cmd.PatternSeed);
                    float jy = 0.12f + 0.76f * HashGrid(wx, wy, cmd.PatternSeed ^ 0x85EBCA6Bu);
                    Vector2 otherSeed = new Vector2((nx + jx) * cellW, (ny + jy) * cellH);

                    Vector2 diff = otherSeed - bestSeed;
                    float len = diff.magnitude;
                    if (len > 1e-6f) {
                        float edgeDist = Vector2.Dot(0.5f * (bestSeed + otherSeed) - p, diff / len);
                        if (edgeDist < minEdgeDist) {
                            minEdgeDist = edgeDist;
                        }
                    }
                }
            }

            hasCellId = cmd.PatternEncodeCellIdInB;
            cellId01 = hasCellId ? HashGrid(bestWx, bestWy, cmd.PatternSeed ^ 0x517CC1B7u) : 0f;

            float halfCrack = cmd.StrokeWidth * 0.5f;
            return cmd.PatternInvertCells
                ? halfCrack - minEdgeDist
                : minEdgeDist - halfCrack;
        }

        private static float EvaluateRadialTicksSdf(
            in Shape2DCommand cmd,
            Vector2 p,
            out float heat,
            out bool hasHeat) {
            Vector2 rel = p - cmd.A;
            int count = Mathf.Max(2, cmd.Count);
            float step = (Mathf.PI * 2f) / count;
            float theta = Mathf.Atan2(rel.x, rel.y);
            int baseIdx = Mathf.RoundToInt(theta / step);

            float best = EmptySentinelDistance;
            bool bestIsMajor = false;

            for (int offset = -1; offset <= 1; offset++) {
                int k = WrapMod(baseIdx + offset, count);
                bool isMajor = cmd.PatternMajorEveryN > 0 && (k % cmd.PatternMajorEveryN == 0);
                float tickLen = isMajor ? cmd.Size.x * cmd.PatternMajorScale : cmd.Size.x;
                float halfT = (isMajor ? cmd.StrokeWidth * Mathf.Lerp(1f, cmd.PatternMajorScale, 0.30f) : cmd.StrokeWidth) * 0.5f;

                float tickAngle = k * step;
                Vector2 dir = new Vector2(Mathf.Sin(tickAngle), Mathf.Cos(tickAngle));
                Vector2 perp = new Vector2(dir.y, -dir.x);

                float along = Vector2.Dot(rel, dir) - cmd.RadiusA;
                float across = Mathf.Abs(Vector2.Dot(rel, perp));
                Vector2 q = new Vector2(across - halfT, Mathf.Abs(along) - tickLen * 0.5f);
                float d = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);

                if (d < best) {
                    best = d;
                    bestIsMajor = isMajor;
                }
            }

            hasHeat = true;
            heat = best < 0f ? (bestIsMajor ? 0.95f : 0.62f) : 0f;
            return best;
        }

        private static float EvaluateGridLinesSdf(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p,
            out float heat,
            out bool hasHeat) {
            int cols = Mathf.Max(1, cmd.GridRepeatCols);
            int rows = Mathf.Max(1, cmd.GridRepeatRows);
            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float cellW = vbW / cols;
            float cellH = vbH / rows;

            float gx = p.x / cellW;
            float gy = p.y / cellH;
            float dxMajor = Mathf.Abs(gx - Mathf.Round(gx)) * cellW;
            float dyMajor = Mathf.Abs(gy - Mathf.Round(gy)) * cellH;
            float dMajor = Mathf.Min(dxMajor, dyMajor) - cmd.StrokeWidth * 0.5f;

            float boxClip = EvaluateBoxSdf(
                p - new Vector2(vbW * 0.5f, vbH * 0.5f),
                new Vector2(vbW * 0.5f, vbH * 0.5f),
                0f);

            dMajor = Mathf.Max(dMajor, boxClip);

            if (cmd.PatternSubLines <= 0) {
                hasHeat = true;
                heat = dMajor < 0f ? 0.85f : 0f;
                return dMajor;
            }

            int subDiv = cmd.PatternSubLines + 1;
            float subW = cellW / subDiv;
            float subH = cellH / subDiv;
            float sx = p.x / subW;
            float sy = p.y / subH;
            float dxSub = Mathf.Abs(sx - Mathf.Round(sx)) * subW;
            float dySub = Mathf.Abs(sy - Mathf.Round(sy)) * subH;
            float dSub = Mathf.Max(Mathf.Min(dxSub, dySub) - cmd.StrokeWidth * 0.22f, boxClip);

            float d = Mathf.Min(dMajor, dSub);
            hasHeat = true;
            heat = d < 0f ? (dMajor <= dSub ? 0.95f : 0.35f) : 0f;
            return d;
        }

        private static float EvaluateCommandWithSymmetry(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            Vector2 p,
            out float hexDist01,
            out float voronoiCellId,
            out bool hasVoronoiCellId,
            out float patternHeat,
            out bool hasPatternHeat) {
            float d = EvaluateSingleOrRadial(
                frame,
                in cmd,
                in rt,
                jaggedSegs,
                cloudLobes,
                p,
                out hexDist01,
                out voronoiCellId,
                out hasVoronoiCellId,
                out patternHeat,
                out hasPatternHeat);

            if (cmd.MirrorX) {
                Vector2 mx = new Vector2(frame.ViewBoxWidth - p.x, p.y);
                float dm = EvaluateSingleOrRadial(frame, in cmd, in rt, jaggedSegs, cloudLobes, mx, out float mHex, out float mVor, out bool mHasVor, out float mHeat, out bool mHasHeat);
                if (dm < d) {
                    d = dm;
                    hexDist01 = mHex;
                    voronoiCellId = mVor;
                    hasVoronoiCellId = mHasVor;
                    patternHeat = mHeat;
                    hasPatternHeat = mHasHeat;
                }
            }

            if (cmd.MirrorY) {
                Vector2 my = new Vector2(p.x, frame.ViewBoxHeight - p.y);
                float dm = EvaluateSingleOrRadial(frame, in cmd, in rt, jaggedSegs, cloudLobes, my, out float mHex, out float mVor, out bool mHasVor, out float mHeat, out bool mHasHeat);
                if (dm < d) {
                    d = dm;
                    hexDist01 = mHex;
                    voronoiCellId = mVor;
                    hasVoronoiCellId = mHasVor;
                    patternHeat = mHeat;
                    hasPatternHeat = mHasHeat;
                }
            }

            if (cmd.MirrorX && cmd.MirrorY) {
                Vector2 mxy = new Vector2(frame.ViewBoxWidth - p.x, frame.ViewBoxHeight - p.y);
                float dm = EvaluateSingleOrRadial(frame, in cmd, in rt, jaggedSegs, cloudLobes, mxy, out float mHex, out float mVor, out bool mHasVor, out float mHeat, out bool mHasHeat);
                if (dm < d) {
                    d = dm;
                    hexDist01 = mHex;
                    voronoiCellId = mVor;
                    hasVoronoiCellId = mHasVor;
                    patternHeat = mHeat;
                    hasPatternHeat = mHasHeat;
                }
            }

            return d;
        }

        private static float EvaluateSingleOrRadial(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            Vector2 p,
            out float hexDist01,
            out float voronoiCellId,
            out bool hasVoronoiCellId,
            out float patternHeat,
            out bool hasPatternHeat) {
            if (cmd.RadialRepeatCount <= 1) {
                return EvaluateCommandPrimitive(
                    frame,
                    in cmd,
                    in rt,
                    jaggedSegs,
                    cloudLobes,
                    p,
                    out hexDist01,
                    out voronoiCellId,
                    out hasVoronoiCellId,
                    out patternHeat,
                    out hasPatternHeat);
            }

            hexDist01 = 0.5f;
            voronoiCellId = 0f;
            hasVoronoiCellId = false;
            patternHeat = 0f;
            hasPatternHeat = false;

            float best = EmptySentinelDistance;
            int count = cmd.RadialRepeatCount;
            float stepDeg = 360f / count;
            Vector2 rel = p - cmd.RadialCenter;

            for (int k = 0; k < count; k++) {
                float rotDeg = -(cmd.RadialStartDeg + k * stepDeg);
                Vector2 q = cmd.RadialCenter + Rotate2D(rel, rotDeg);
                float d = EvaluateCommandPrimitive(
                    frame,
                    in cmd,
                    in rt,
                    jaggedSegs,
                    cloudLobes,
                    q,
                    out float cHex,
                    out float cVor,
                    out bool cHasVor,
                    out float cHeat,
                    out bool cHasHeat);
                if (d < best) {
                    best = d;
                    hexDist01 = cHex;
                    voronoiCellId = cVor;
                    hasVoronoiCellId = cHasVor;
                    patternHeat = cHeat;
                    hasPatternHeat = cHasHeat;
                }
            }

            return best;
        }

        private static float EvaluateCommandPrimitive(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            JaggedSegmentData[] jaggedSegs,
            CloudLobeData[] cloudLobes,
            Vector2 p,
            out float hexDist01,
            out float voronoiCellId,
            out bool hasVoronoiCellId,
            out float patternHeat,
            out bool hasPatternHeat) {
            hexDist01 = 0.5f;
            voronoiCellId = 0f;
            hasVoronoiCellId = false;
            patternHeat = 0f;
            hasPatternHeat = false;

            switch (cmd.Kind) {
                case Shape2DCommandKind.HexGrid:
                    return EvaluateHexGridSdf(frame, in cmd, p, out hexDist01);

                case Shape2DCommandKind.VoronoiCells:
                    return EvaluateVoronoiCellsSdf(frame, in cmd, p, out voronoiCellId, out hasVoronoiCellId);

                case Shape2DCommandKind.RadialTicks:
                    return EvaluateRadialTicksSdf(in cmd, p, out patternHeat, out hasPatternHeat);

                case Shape2DCommandKind.GridLines:
                    return EvaluateGridLinesSdf(frame, in cmd, p, out patternHeat, out hasPatternHeat);

                case Shape2DCommandKind.Circle:
                    return Vector2.Distance(p, cmd.A) - cmd.RadiusA;

                case Shape2DCommandKind.Ellipse:
                    return EvaluateEllipseSdf(Rotate2D(p - cmd.A, -cmd.AngleDeg), cmd.Size);

                case Shape2DCommandKind.Box:
                    return EvaluateBoxSdf(Rotate2D(p - cmd.A, -cmd.AngleDeg), cmd.Size * 0.5f, cmd.Roundness);

                case Shape2DCommandKind.Capsule:
                    return EvaluateSegmentDistance(p, cmd.A, cmd.B) - cmd.RadiusA;

                case Shape2DCommandKind.TaperedCapsule:
                    return EvaluateTaperedCapsuleSdf(p, cmd.A, cmd.B, cmd.RadiusA, cmd.RadiusB);

                case Shape2DCommandKind.Ring:
                    return Mathf.Abs(Vector2.Distance(p, cmd.A) - cmd.RadiusA) - cmd.StrokeWidth * 0.5f;

                case Shape2DCommandKind.Arc:
                    return EvaluateArcSdf(p - cmd.A, cmd.RadiusA, cmd.StrokeWidth * 0.5f, cmd.AngleDeg, cmd.ArcSweepDeg);

                case Shape2DCommandKind.Polygon:
                case Shape2DCommandKind.PolylineFill:
                    return EvaluatePolylineFillSdf(frame, in cmd, p);

                case Shape2DCommandKind.Petal:
                    return EvaluateVesicaSdf(Rotate2D(p - cmd.A, -cmd.AngleDeg), cmd.Size.y * 0.5f, cmd.Size.x * 0.5f);

                case Shape2DCommandKind.Crescent: {
                    Vector2 q = Rotate2D(p - cmd.A, -cmd.AngleDeg);
                    float dOuter = q.magnitude - cmd.RadiusA;
                    float dInner = Vector2.Distance(q, cmd.B) - cmd.InnerRadius;
                    return Mathf.Max(dOuter, -dInner);
                }

                case Shape2DCommandKind.PolylineStroke:
                    return EvaluatePolylineStrokeSdf(frame, in cmd, p) - cmd.StrokeWidth * 0.5f;

                case Shape2DCommandKind.JaggedPolyline:
                    return EvaluateJaggedPolylineSdf(p, jaggedSegs, rt.JaggedStartIndex, rt.JaggedCount);

                default:
                    throw new FxStudioBuildException($"Unsupported Shape2DCommandKind '{cmd.Kind}'.");
            }
        }

        private static float EvaluateBoxSdf(Vector2 p, Vector2 halfExtents, float radius) {
            Vector2 b = new Vector2(Mathf.Max(0f, halfExtents.x - radius), Mathf.Max(0f, halfExtents.y - radius));
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - b;
            Vector2 posQ = Vector2.Max(q, Vector2.zero);
            return posQ.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
        }

        private static float EvaluateEllipseSdf(Vector2 p, Vector2 ab) {
            float px = Mathf.Abs(p.x);
            float py = Mathf.Abs(p.y);
            float a = ab.x;
            float b = ab.y;

            if (Mathf.Abs(a - b) < 1e-4f * Mathf.Max(a, b)) {
                return Mathf.Sqrt(px * px + py * py) - a;
            }

            if (px > py) {
                (px, py) = (py, px);
                (a, b) = (b, a);
            }

            float l = b * b - a * a;
            float m = a * px / l;
            float m2 = m * m;
            float n = b * py / l;
            float n2 = n * n;
            float c = (m2 + n2 - 1f) / 3f;
            float c3 = c * c * c;
            float q = c3 + m2 * n2 * 2f;
            float d = c3 + m2 * n2;
            float g = m + m * n2;

            float co;
            if (d < 0f && c3 < -1e-12f) {
                float h = Mathf.Acos(Mathf.Clamp(q / c3, -1f, 1f)) / 3f;
                float s = Mathf.Cos(h);
                float t = Mathf.Sin(h) * 1.73205081f;
                float rx = Mathf.Sqrt(Mathf.Max(0f, -c * (s + t + 2f) + m2));
                float ry = Mathf.Sqrt(Mathf.Max(0f, -c * (s - t + 2f) + m2));
                co = (ry + Mathf.Sign(l) * rx + Mathf.Abs(g) / Mathf.Max(1e-7f, rx * ry) - m) * 0.5f;
            } else {
                float h = 2f * m * n * Mathf.Sqrt(Mathf.Max(0f, d));
                float s = SignedCubeRoot(q + h);
                float u = SignedCubeRoot(q - h);
                float rx = -s - u - c * 4f + 2f * m2;
                float ry = (s - u) * 1.73205081f;
                float rm = Mathf.Sqrt(rx * rx + ry * ry);
                co = (ry / Mathf.Sqrt(Mathf.Max(1e-7f, rm - rx)) + 2f * g / Mathf.Max(1e-7f, rm) - m) * 0.5f;
            }

            co = Mathf.Clamp(co, -1f, 1f);
            float si = Mathf.Sqrt(Mathf.Max(0f, 1f - co * co));
            Vector2 r = new Vector2(a * co, b * si);
            float dy = py - r.y;
            float sign = Mathf.Abs(dy) <= 1e-6f
                ? ((px * px) / (a * a) + (py * py) / (b * b) < 1f ? -1f : 1f)
                : (dy < 0f ? -1f : 1f);
            return Vector2.Distance(r, new Vector2(px, py)) * sign;
        }

        private static float SignedCubeRoot(float x) {
            return x >= 0f ? Mathf.Pow(x, 1f / 3f) : -Mathf.Pow(-x, 1f / 3f);
        }

        private static float EvaluateSegmentDistance(Vector2 p, Vector2 a, Vector2 b) {
            Vector2 pa = p - a;
            Vector2 ba = b - a;
            float len2 = Vector2.Dot(ba, ba);
            float h = len2 > 1e-10f ? Mathf.Clamp01(Vector2.Dot(pa, ba) / len2) : 0f;
            return (pa - ba * h).magnitude;
        }

        private static float EvaluateTaperedCapsuleSdf(Vector2 p, Vector2 a, Vector2 b, float r1, float r2) {
            Vector2 ba = b - a;
            float len2 = Vector2.Dot(ba, ba);
            if (len2 < 1e-8f) {
                return Vector2.Distance(p, a) - Mathf.Max(r1, r2);
            }

            float len = Mathf.Sqrt(len2);
            float rDiff = r1 - r2;
            if (Mathf.Abs(rDiff) >= len - 1e-5f) {
                return r1 >= r2 ? Vector2.Distance(p, a) - r1 : Vector2.Distance(p, b) - r2;
            }

            Vector2 dir = ba / len;
            Vector2 pa = p - a;
            float px = Mathf.Abs(pa.x * dir.y - pa.y * dir.x);
            float py = pa.x * dir.x + pa.y * dir.y;
            float sinB = rDiff / len;
            float cosB = Mathf.Sqrt(Mathf.Max(0f, 1f - sinB * sinB));
            float k = -sinB * px + cosB * py;

            if (k < 0f) {
                return Mathf.Sqrt(px * px + py * py) - r1;
            }

            if (k > cosB * len) {
                float dy = py - len;
                return Mathf.Sqrt(px * px + dy * dy) - r2;
            }

            return cosB * px + sinB * py - r1;
        }

        private static float EvaluateArcSdf(Vector2 rel, float radius, float halfThickness, float startDeg, float sweepDeg) {
            if (Mathf.Abs(sweepDeg) >= 359.9f) {
                return Mathf.Abs(rel.magnitude - radius) - halfThickness;
            }

            float midRad = (startDeg + sweepDeg * 0.5f) * Mathf.Deg2Rad;
            float halfAperture = Mathf.Clamp(Mathf.Abs(sweepDeg) * 0.5f * Mathf.Deg2Rad, 1e-4f, Mathf.PI);

            Vector2 fwd = new Vector2(Mathf.Sin(midRad), Mathf.Cos(midRad));
            Vector2 right = new Vector2(fwd.y, -fwd.x);
            float lx = Mathf.Abs(Vector2.Dot(rel, right));
            float ly = Vector2.Dot(rel, fwd);

            float sx = Mathf.Sin(halfAperture);
            float sy = Mathf.Cos(halfAperture);
            if (sy * lx > sx * ly) {
                return Vector2.Distance(new Vector2(lx, ly), new Vector2(sx * radius, sy * radius)) - halfThickness;
            }

            return Mathf.Abs(Mathf.Sqrt(lx * lx + ly * ly) - radius) - halfThickness;
        }

        private static float EvaluateVesicaSdf(Vector2 p, float halfLength, float halfWidth) {
            if (halfWidth >= halfLength * 0.98f) {
                return EvaluateEllipseSdf(p, new Vector2(halfWidth, halfLength));
            }

            float px = Mathf.Abs(p.x);
            float py = Mathf.Abs(p.y);
            float r = (halfWidth * halfWidth + halfLength * halfLength) / (2f * halfWidth);
            float d = r - halfWidth;

            if ((py - halfLength) * d > px * halfWidth) {
                return Vector2.Distance(new Vector2(px, py), new Vector2(0f, halfLength));
            }

            return Vector2.Distance(new Vector2(px, py), new Vector2(-d, 0f)) - r;
        }

        private static float EvaluatePolylineFillSdf(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p) {
            float d2 = float.MaxValue;
            int winding = 0;
            int cursor = cmd.PointsStartIndex;

            for (int s = 0; s < cmd.SubpathCount; s++) {
                int count = frame.SubpathPointCounts[cmd.SubpathStartsIndex + s];
                if (count < 2) {
                    cursor += count;
                    continue;
                }

                for (int i = 0; i < count; i++) {
                    Vector2 v0 = frame.PolylinePoints[cursor + i];
                    Vector2 v1 = frame.PolylinePoints[cursor + ((i + 1) % count)];
                    Vector2 e = v1 - v0;
                    Vector2 w = p - v0;
                    float eDot = Vector2.Dot(e, e);
                    if (eDot < 1e-10f) {
                        continue;
                    }

                    Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / eDot);
                    float segD2 = Vector2.Dot(b, b);
                    if (segD2 < d2) {
                        d2 = segD2;
                    }

                    float cross = e.x * w.y - e.y * w.x;
                    if (v0.y <= p.y) {
                        if (v1.y > p.y && cross > 0f) {
                            winding++;
                        }
                    } else if (v1.y <= p.y && cross < 0f) {
                        winding--;
                    }
                }

                cursor += count;
            }

            if (d2 == float.MaxValue) {
                return EmptySentinelDistance;
            }

            float sign = winding != 0 ? -1f : 1f;
            return sign * Mathf.Sqrt(d2);
        }

        private static float EvaluatePolylineStrokeSdf(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p) {
            float d2 = float.MaxValue;
            int cursor = cmd.PointsStartIndex;

            for (int s = 0; s < cmd.SubpathCount; s++) {
                int count = frame.SubpathPointCounts[cmd.SubpathStartsIndex + s];
                if (count < 2) {
                    cursor += count;
                    continue;
                }

                for (int i = 0; i < count - 1; i++) {
                    Vector2 v0 = frame.PolylinePoints[cursor + i];
                    Vector2 v1 = frame.PolylinePoints[cursor + i + 1];
                    Vector2 e = v1 - v0;
                    Vector2 w = p - v0;
                    float eDot = Vector2.Dot(e, e);
                    Vector2 b = eDot > 1e-10f
                        ? w - e * Mathf.Clamp01(Vector2.Dot(w, e) / eDot)
                        : w;
                    float segD2 = Vector2.Dot(b, b);
                    if (segD2 < d2) {
                        d2 = segD2;
                    }
                }

                cursor += count;
            }

            return d2 == float.MaxValue ? EmptySentinelDistance : Mathf.Sqrt(d2);
        }

        private static Vector2 ApplyNoiseWarp(
            Vector2 p,
            float vbW,
            float vbH,
            float strength,
            float scale,
            uint seedSalt,
            bool periodic) {
            float invMin = 1f / Mathf.Max(1e-4f, Mathf.Min(vbW, vbH));
            int periodX = periodic ? Mathf.Max(1, Mathf.RoundToInt(vbW * scale * invMin)) : 0;
            int periodY = periodic ? Mathf.Max(1, Mathf.RoundToInt(vbH * scale * invMin)) : 0;
            Vector2 np = periodic
                ? new Vector2((p.x / Mathf.Max(1e-5f, vbW)) * periodX, (p.y / Mathf.Max(1e-5f, vbH)) * periodY)
                : p * (scale * invMin);
            float nx = ValueNoise(np + new Vector2(1.37f, 7.19f), seedSalt, periodX, periodY) - 0.5f;
            float ny = ValueNoise(np + new Vector2(11.83f, 3.41f), seedSalt ^ 0x9E3779B9u, periodX, periodY) - 0.5f;
            return p + new Vector2(nx, ny) * (strength * 2f);
        }

        private static float ValueNoise(Vector2 p, uint seedSalt, int periodX = 0, int periodY = 0) {
            int ix = Mathf.FloorToInt(p.x);
            int iy = Mathf.FloorToInt(p.y);
            float fx = p.x - ix;
            float fy = p.y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            int ix0 = periodX > 0 ? WrapMod(ix, periodX) : ix;
            int ix1 = periodX > 0 ? WrapMod(ix + 1, periodX) : ix + 1;
            int iy0 = periodY > 0 ? WrapMod(iy, periodY) : iy;
            int iy1 = periodY > 0 ? WrapMod(iy + 1, periodY) : iy + 1;

            float a = HashGrid(ix0, iy0, seedSalt);
            float b = HashGrid(ix1, iy0, seedSalt);
            float c = HashGrid(ix0, iy1, seedSalt);
            float d = HashGrid(ix1, iy1, seedSalt);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        private static float HashGrid(int x, int y, uint seedSalt) {
            uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u + seedSalt * 2246822519u);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777216f;
        }

        private static int WrapMod(int value, int period) {
            int m = value % period;
            return m < 0 ? m + period : m;
        }

        private static float PosMod(float value, float period) {
            float m = value % period;
            return m < 0f ? m + period : m;
        }

        private static Vector2 Rotate2D(Vector2 v, float angleDeg) {
            if (Mathf.Abs(angleDeg) < 1e-5f) {
                return v;
            }

            float rad = angleDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static float SmoothMin(float a, float b, float k) {
            float safeK = Mathf.Max(1e-4f, k);
            float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / safeK);
            return Mathf.Lerp(b, a, h) - safeK * h * (1f - h);
        }

        private static float SmoothMax(float a, float b, float k) {
            float safeK = Mathf.Max(1e-4f, k);
            float h = Mathf.Clamp01(0.5f - 0.5f * (b - a) / safeK);
            return Mathf.Lerp(b, a, h) + safeK * h * (1f - h);
        }

        private static float SmoothStep(float edge0, float edge1, float x) {
            float denom = edge1 - edge0;
            if (Mathf.Abs(denom) < 1e-7f) {
                return x >= edge1 ? 1f : 0f;
            }

            float t = Mathf.Clamp01((x - edge0) / denom);
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float v) {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
        }

        private static void ApplyChannelOp(
            ShapeChannel ch,
            float val,
            ShapeCombineOp op,
            bool additive,
            ref float accR,
            ref float accG,
            ref float accB,
            ref float accA) {
            if (ch == ShapeChannel.R || ch == ShapeChannel.RGB || ch == ShapeChannel.RGBA) {
                BlendChannel(ref accR, val, op, additive);
            }

            if (ch == ShapeChannel.G || ch == ShapeChannel.RGB || ch == ShapeChannel.RGBA) {
                BlendChannel(ref accG, val, op, additive);
            }

            if (ch == ShapeChannel.B || ch == ShapeChannel.RGB || ch == ShapeChannel.RGBA) {
                BlendChannel(ref accB, val, op, additive);
            }

            if (ch == ShapeChannel.A || ch == ShapeChannel.RGBA) {
                BlendChannel(ref accA, val, op, additive);
            }
        }

        private static void BlendChannel(ref float acc, float val, ShapeCombineOp op, bool additive) {
            if (additive) {
                acc = Mathf.Clamp01(acc + val);
                return;
            }

            float v = Mathf.Clamp01(val);
            switch (op) {
                case ShapeCombineOp.Union:
                case ShapeCombineOp.SmoothUnion:
                case ShapeCombineOp.PaintAccent:
                    if (v > acc) acc = v;
                    break;
                case ShapeCombineOp.Subtract:
                case ShapeCombineOp.SmoothSubtract:
                    acc = Mathf.Clamp01(acc * (1f - v));
                    break;
                case ShapeCombineOp.Intersect:
                    if (v < acc) acc = v;
                    break;
            }
        }

        private static void PrecomputeFrameData(
            CustomShape2DFrameSpec frame,
            ScatterInstance[][] scatterCache,
            float effectiveFeather,
            out CommandRuntimeData[] runtimeData,
            out JaggedSegmentData[] jaggedSegs,
            out CloudLobeData[] cloudLobes) {
            int cmdCount = frame.Commands.Count;
            runtimeData = new CommandRuntimeData[cmdCount];
            List<JaggedSegmentData> jaggedList = null;
            List<CloudLobeData> cloudList = null;

            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            float warpPad = frame.NoiseWarpStrength > 1e-6f ? frame.NoiseWarpStrength * 2f : 0f;

            for (int i = 0; i < cmdCount; i++) {
                Shape2DCommand cmd = frame.Commands[i];
                float cmdFeather = (cmd.Kind == Shape2DCommandKind.JaggedPolyline && cmd.Roundness > 1e-6f)
                    ? cmd.Roundness
                    : effectiveFeather;
                float smoothPad = (cmd.Op == ShapeCombineOp.SmoothUnion || cmd.Op == ShapeCombineOp.SmoothSubtract)
                    ? Mathf.Max(0f, cmd.SmoothK)
                    : 0f;
                float pad = cmdFeather + smoothPad + 0.002f;
                float paintStrength = cmd.PaintStrength > 0f ? cmd.PaintStrength : 1f;

                var rt = new CommandRuntimeData {
                    MinX = 0f,
                    MinY = 0f,
                    MaxX = vbW,
                    MaxY = vbH,
                    Unbounded = false,
                    Feather = cmdFeather,
                    EffectivePaintStrength = paintStrength
                };

                if (cmd.Kind == Shape2DCommandKind.RadialGradient) {
                    if (cmd.StopsCount <= 0 || cmd.StopsStartIndex < 0 || cmd.StopsStartIndex + cmd.StopsCount * 2 > frame.ScalarData.Count) {
                        throw new FxStudioBuildException($"Invalid RadialGradient stops range at command[{i}].");
                    }
                } else if (cmd.Kind == Shape2DCommandKind.JaggedPolyline) {
                    jaggedList ??= new List<JaggedSegmentData>(Mathf.Max(8, cmd.PointsCount));
                    BuildJaggedSegments(frame, in cmd, cmdFeather, jaggedList, out int jStart, out int jCount);
                    rt.JaggedStartIndex = jStart;
                    rt.JaggedCount = jCount;
                } else if (cmd.Kind == Shape2DCommandKind.MultiLobeCloud) {
                    cloudList ??= new List<CloudLobeData>(Mathf.Max(8, cmd.Count + 1));
                    BuildCloudLobes(in cmd, vbW, vbH, cloudList, out int cStart, out int cCount);
                    rt.CloudStartIndex = cStart;
                    rt.CloudCount = cCount;
                }

                bool hasScatter = scatterCache != null && scatterCache[i] != null && scatterCache[i].Length > 0;
                if (frame.SeamlessTile ||
                    cmd.GridRepeatCols > 1 ||
                    cmd.GridRepeatRows > 1 ||
                    hasScatter ||
                    cmd.Kind == Shape2DCommandKind.HexGrid ||
                    cmd.Kind == Shape2DCommandKind.VoronoiCells ||
                    cmd.Kind == Shape2DCommandKind.GridLines) {
                    rt.Unbounded = true;
                    runtimeData[i] = rt;
                    continue;
                }

                float minX = 0f;
                float minY = 0f;
                float maxX = vbW;
                float maxY = vbH;
                bool hasBounds = true;

                switch (cmd.Kind) {
                    case Shape2DCommandKind.Circle: {
                        float r = Mathf.Max(0f, cmd.RadiusA);
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.Ellipse: {
                        float r = Mathf.Max(Mathf.Abs(cmd.Size.x), Mathf.Abs(cmd.Size.y));
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.Box: {
                        float hx = Mathf.Abs(cmd.Size.x) * 0.5f;
                        float hy = Mathf.Abs(cmd.Size.y) * 0.5f;
                        float rad = cmd.AngleDeg * Mathf.Deg2Rad;
                        float c = Mathf.Abs(Mathf.Cos(rad));
                        float s = Mathf.Abs(Mathf.Sin(rad));
                        float ex = c * hx + s * hy;
                        float ey = s * hx + c * hy;
                        minX = cmd.A.x - ex;
                        maxX = cmd.A.x + ex;
                        minY = cmd.A.y - ey;
                        maxY = cmd.A.y + ey;
                        break;
                    }
                    case Shape2DCommandKind.Capsule: {
                        float r = Mathf.Max(0f, cmd.RadiusA);
                        minX = Mathf.Min(cmd.A.x, cmd.B.x) - r;
                        maxX = Mathf.Max(cmd.A.x, cmd.B.x) + r;
                        minY = Mathf.Min(cmd.A.y, cmd.B.y) - r;
                        maxY = Mathf.Max(cmd.A.y, cmd.B.y) + r;
                        break;
                    }
                    case Shape2DCommandKind.TaperedCapsule: {
                        float r = Mathf.Max(Mathf.Max(0f, cmd.RadiusA), Mathf.Max(0f, cmd.RadiusB));
                        minX = Mathf.Min(cmd.A.x, cmd.B.x) - r;
                        maxX = Mathf.Max(cmd.A.x, cmd.B.x) + r;
                        minY = Mathf.Min(cmd.A.y, cmd.B.y) - r;
                        maxY = Mathf.Max(cmd.A.y, cmd.B.y) + r;
                        break;
                    }
                    case Shape2DCommandKind.Ring:
                    case Shape2DCommandKind.Arc: {
                        float r = Mathf.Max(0f, cmd.RadiusA) + Mathf.Max(0f, cmd.StrokeWidth) * 0.5f;
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.Polygon:
                    case Shape2DCommandKind.PolylineFill: {
                        if (cmd.PointsCount > 0 && cmd.PointsStartIndex >= 0 && cmd.PointsStartIndex + cmd.PointsCount <= frame.PolylinePoints.Count) {
                            ComputePointListAabb(frame.PolylinePoints, cmd.PointsStartIndex, cmd.PointsCount, 0f, out minX, out minY, out maxX, out maxY);
                        } else {
                            hasBounds = false;
                        }

                        break;
                    }
                    case Shape2DCommandKind.PolylineStroke: {
                        if (cmd.PointsCount > 0 && cmd.PointsStartIndex >= 0 && cmd.PointsStartIndex + cmd.PointsCount <= frame.PolylinePoints.Count) {
                            ComputePointListAabb(frame.PolylinePoints, cmd.PointsStartIndex, cmd.PointsCount, Mathf.Max(0f, cmd.StrokeWidth) * 0.5f, out minX, out minY, out maxX, out maxY);
                        } else {
                            hasBounds = false;
                        }

                        break;
                    }
                    case Shape2DCommandKind.Petal: {
                        float r = Mathf.Max(Mathf.Abs(cmd.Size.x), Mathf.Abs(cmd.Size.y)) * 0.5f;
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.Crescent: {
                        float r = Mathf.Max(0f, cmd.RadiusA);
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.RadialTicks: {
                        float majorScale = cmd.PatternMajorScale > 0f ? cmd.PatternMajorScale : 1f;
                        float r = Mathf.Max(0f, cmd.RadiusA) + Mathf.Max(0f, cmd.Size.x) * majorScale * 0.5f + Mathf.Max(0f, cmd.StrokeWidth) * 0.5f;
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.RadialGradient: {
                        float r = Mathf.Max(0f, cmd.GradientOuterR);
                        minX = cmd.A.x - r;
                        maxX = cmd.A.x + r;
                        minY = cmd.A.y - r;
                        maxY = cmd.A.y + r;
                        break;
                    }
                    case Shape2DCommandKind.JaggedPolyline: {
                        if (rt.JaggedCount > 0) {
                            minX = jaggedList[rt.JaggedStartIndex].MinX;
                            minY = jaggedList[rt.JaggedStartIndex].MinY;
                            maxX = jaggedList[rt.JaggedStartIndex].MaxX;
                            maxY = jaggedList[rt.JaggedStartIndex].MaxY;
                            for (int s = 1; s < rt.JaggedCount; s++) {
                                JaggedSegmentData seg = jaggedList[rt.JaggedStartIndex + s];
                                if (seg.MinX < minX) minX = seg.MinX;
                                if (seg.MinY < minY) minY = seg.MinY;
                                if (seg.MaxX > maxX) maxX = seg.MaxX;
                                if (seg.MaxY > maxY) maxY = seg.MaxY;
                            }
                        } else {
                            hasBounds = false;
                        }

                        break;
                    }
                    case Shape2DCommandKind.MultiLobeCloud: {
                        if (rt.CloudCount > 0) {
                            minX = cloudList[rt.CloudStartIndex].MinX;
                            minY = cloudList[rt.CloudStartIndex].MinY;
                            maxX = cloudList[rt.CloudStartIndex].MaxX;
                            maxY = cloudList[rt.CloudStartIndex].MaxY;
                            for (int l = 1; l < rt.CloudCount; l++) {
                                CloudLobeData lobe = cloudList[rt.CloudStartIndex + l];
                                if (lobe.MinX < minX) minX = lobe.MinX;
                                if (lobe.MinY < minY) minY = lobe.MinY;
                                if (lobe.MaxX > maxX) maxX = lobe.MaxX;
                                if (lobe.MaxY > maxY) maxY = lobe.MaxY;
                            }
                        } else {
                            hasBounds = false;
                        }

                        break;
                    }
                    default:
                        rt.Unbounded = true;
                        hasBounds = false;
                        break;
                }

                if (!hasBounds && !rt.Unbounded) {
                    rt.MinX = 1f;
                    rt.MaxX = -1f;
                    rt.MinY = 1f;
                    rt.MaxY = -1f;
                } else if (!rt.Unbounded) {
                    minX -= pad;
                    minY -= pad;
                    maxX += pad;
                    maxY += pad;

                    if (cmd.MirrorX) {
                        float mMinX = vbW - maxX;
                        float mMaxX = vbW - minX;
                        if (mMinX < minX) minX = mMinX;
                        if (mMaxX > maxX) maxX = mMaxX;
                    }

                    if (cmd.MirrorY) {
                        float mMinY = vbH - maxY;
                        float mMaxY = vbH - minY;
                        if (mMinY < minY) minY = mMinY;
                        if (mMaxY > maxY) maxY = mMaxY;
                    }

                    if (cmd.RadialRepeatCount > 1) {
                        Vector2 rc = cmd.RadialCenter;
                        float d0 = Vector2.Distance(rc, new Vector2(minX, minY));
                        float d1 = Vector2.Distance(rc, new Vector2(maxX, minY));
                        float d2 = Vector2.Distance(rc, new Vector2(minX, maxY));
                        float d3 = Vector2.Distance(rc, new Vector2(maxX, maxY));
                        float maxCorner = Mathf.Max(Mathf.Max(d0, d1), Mathf.Max(d2, d3));
                        minX = rc.x - maxCorner;
                        maxX = rc.x + maxCorner;
                        minY = rc.y - maxCorner;
                        maxY = rc.y + maxCorner;
                    }

                    minX -= warpPad;
                    minY -= warpPad;
                    maxX += warpPad;
                    maxY += warpPad;

                    rt.MinX = minX;
                    rt.MinY = minY;
                    rt.MaxX = maxX;
                    rt.MaxY = maxY;
                }

                runtimeData[i] = rt;
            }

            jaggedSegs = jaggedList != null ? jaggedList.ToArray() : Array.Empty<JaggedSegmentData>();
            cloudLobes = cloudList != null ? cloudList.ToArray() : Array.Empty<CloudLobeData>();
        }

        private static void ComputePointListAabb(
            List<Vector2> pts,
            int start,
            int count,
            float extraPad,
            out float minX,
            out float minY,
            out float maxX,
            out float maxY) {
            minX = pts[start].x;
            maxX = pts[start].x;
            minY = pts[start].y;
            maxY = pts[start].y;
            for (int i = 1; i < count; i++) {
                Vector2 p = pts[start + i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }

            minX -= extraPad;
            minY -= extraPad;
            maxX += extraPad;
            maxY += extraPad;
        }

        private static void BuildJaggedSegments(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            float feather,
            List<JaggedSegmentData> dst,
            out int startIndex,
            out int segCount) {
            startIndex = dst.Count;
            segCount = 0;

            int pStart = cmd.PointsStartIndex;
            int pCount = cmd.PointsCount;
            if (pCount < 2 || pStart < 0 || pStart + pCount > frame.PolylinePoints.Count) {
                return;
            }

            float totalLen = 0f;
            for (int i = 0; i < pCount - 1; i++) {
                totalLen += Vector2.Distance(frame.PolylinePoints[pStart + i], frame.PolylinePoints[pStart + i + 1]);
            }

            if (totalLen <= 1e-6f) {
                return;
            }

            float halfStart = Mathf.Max(0f, cmd.RadiusA) * 0.5f;
            float halfEnd = Mathf.Max(0f, cmd.RadiusB) * 0.5f;
            float cumLen = 0f;
            float invTotalLen = 1f / totalLen;

            for (int i = 0; i < pCount - 1; i++) {
                Vector2 a = frame.PolylinePoints[pStart + i];
                Vector2 b = frame.PolylinePoints[pStart + i + 1];
                float len = Vector2.Distance(a, b);
                if (len <= 1e-6f) {
                    continue;
                }

                float t0 = cumLen * invTotalLen;
                cumLen += len;
                float t1 = cumLen * invTotalLen;

                float r0 = Mathf.Lerp(halfStart, halfEnd, t0);
                float r1 = Mathf.Lerp(halfStart, halfEnd, t1);
                float pad = Mathf.Max(r0, r1) + feather + 0.002f;

                dst.Add(new JaggedSegmentData(
                    a,
                    b,
                    r0,
                    r1,
                    Mathf.Min(a.x, b.x) - pad,
                    Mathf.Min(a.y, b.y) - pad,
                    Mathf.Max(a.x, b.x) + pad,
                    Mathf.Max(a.y, b.y) + pad));
                segCount++;
            }
        }

        private static void BuildCloudLobes(
            in Shape2DCommand cmd,
            float vbW,
            float vbH,
            List<CloudLobeData> dst,
            out int startIndex,
            out int lobeCount) {
            startIndex = dst.Count;
            lobeCount = 0;

            uint rngState = cmd.CloudSeed == 0u ? 1u : cmd.CloudSeed;
            Vector2 center = new Vector2(vbW * 0.5f, vbH * 0.5f);

            if (cmd.CloudCenterRadius > 1e-6f) {
                dst.Add(new CloudLobeData(center, cmd.CloudCenterRadius, 0.92f));
                lobeCount++;
            }

            int orbitCount = Mathf.Max(0, cmd.Count);
            float minR = Mathf.Max(1e-5f, cmd.CloudMinRadius);
            float maxR = Mathf.Max(minR, cmd.CloudMaxRadius);
            float spread = Mathf.Max(0f, cmd.CloudSpread);

            for (int i = 0; i < orbitCount; i++) {
                float angle = FxRng.NextFloat(ref rngState) * TwoPi;
                float dist = FxRng.NextFloat(ref rngState) * spread;
                Vector2 pos = new Vector2(center.x + Mathf.Cos(angle) * dist, center.y + Mathf.Sin(angle) * dist);
                float r = Mathf.Lerp(minR, maxR, FxRng.NextFloat(ref rngState));
                float peak = Mathf.Lerp(0.55f, 0.80f, FxRng.NextFloat(ref rngState));
                dst.Add(new CloudLobeData(pos, r, peak));
                lobeCount++;
            }
        }

        private static float EvaluateJaggedPolylineSdf(
            Vector2 p,
            JaggedSegmentData[] segments,
            int start,
            int count) {
            if (count <= 0) {
                return EmptySentinelDistance;
            }

            float minDist = EmptySentinelDistance;
            int end = start + count;
            for (int i = start; i < end; i++) {
                JaggedSegmentData seg = segments[i];
                if (p.x < seg.MinX || p.x > seg.MaxX || p.y < seg.MinY || p.y > seg.MaxY) {
                    continue;
                }

                float d = EvaluateTaperedCapsuleSdf(p, seg.A, seg.B, seg.RadiusA, seg.RadiusB);
                if (d < minDist) {
                    minDist = d;
                }
            }

            return minDist;
        }

        private static float EvaluateRadialGradientFull(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            ScatterInstance[] scatter,
            Vector2 p) {
            if (scatter != null && scatter.Length > 0) {
                float best = 0f;
                float vbW = frame.ViewBoxWidth;
                float vbH = frame.ViewBoxHeight;
                float halfW = vbW * 0.5f;
                float halfH = vbH * 0.5f;
                Vector2 viewCenter = new Vector2(halfW, halfH);
                for (int i = 0; i < scatter.Length; i++) {
                    ScatterInstance inst = scatter[i];
                    float dx = p.x - inst.Pos.x;
                    float dy = p.y - inst.Pos.y;
                    if (frame.SeamlessTile) {
                        if (dx > halfW) dx -= vbW;
                        else if (dx < -halfW) dx += vbW;
                        if (dy > halfH) dy -= vbH;
                        else if (dy < -halfH) dy += vbH;
                    }

                    Vector2 local = viewCenter + Rotate2D(new Vector2(dx, dy), -inst.RotDeg) / inst.Scale;
                    float v = EvaluateRadialGradientCore(frame, in cmd, local);
                    if (v > best) best = v;
                }

                return Mathf.Clamp01(best * rt.EffectivePaintStrength);
            }

            float maxVal = EvaluateRadialGradientSymmetry(frame, in cmd, p);
            return Mathf.Clamp01(maxVal * rt.EffectivePaintStrength);
        }

        private static float EvaluateRadialGradientSymmetry(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p) {
            float best = 0f;
            int radialCount = Mathf.Max(1, cmd.RadialRepeatCount);
            float stepDeg = 360f / radialCount;
            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;

            for (int k = 0; k < radialCount; k++) {
                Vector2 rp = radialCount > 1
                    ? cmd.RadialCenter + Rotate2D(p - cmd.RadialCenter, -(cmd.RadialStartDeg + k * stepDeg))
                    : p;
                float v = EvaluateRadialGradientCore(frame, in cmd, rp);
                if (v > best) best = v;

                if (cmd.MirrorX) {
                    v = EvaluateRadialGradientCore(frame, in cmd, new Vector2(vbW - rp.x, rp.y));
                    if (v > best) best = v;
                }

                if (cmd.MirrorY) {
                    v = EvaluateRadialGradientCore(frame, in cmd, new Vector2(rp.x, vbH - rp.y));
                    if (v > best) best = v;
                }

                if (cmd.MirrorX && cmd.MirrorY) {
                    v = EvaluateRadialGradientCore(frame, in cmd, new Vector2(vbW - rp.x, vbH - rp.y));
                    if (v > best) best = v;
                }
            }

            return best;
        }

        private static float EvaluateRadialGradientCore(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            Vector2 p) {
            float dx = p.x - cmd.A.x;
            float dy = p.y - cmd.A.y;
            if (frame.SeamlessTile) {
                float vbW = frame.ViewBoxWidth;
                float vbH = frame.ViewBoxHeight;
                dx = PosMod(dx + vbW * 0.5f, vbW) - vbW * 0.5f;
                dy = PosMod(dy + vbH * 0.5f, vbH) - vbH * 0.5f;
            }

            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            float span = cmd.GradientOuterR - cmd.GradientInnerR;
            float t = span > 1e-5f
                ? Mathf.Clamp01((dist - cmd.GradientInnerR) / span)
                : (dist <= cmd.GradientInnerR ? 0f : 1f);

            int count = cmd.StopsCount;
            int posBase = cmd.StopsStartIndex;
            int valBase = posBase + count;
            List<float> scalarData = frame.ScalarData;

            if (count <= 0) {
                return 0f;
            }

            if (count == 1 || t <= scalarData[posBase]) {
                return Mathf.Clamp01(scalarData[valBase]);
            }

            int last = count - 1;
            if (t >= scalarData[posBase + last]) {
                return Mathf.Clamp01(scalarData[valBase + last]);
            }

            for (int i = 0; i < last; i++) {
                float p0 = scalarData[posBase + i];
                float p1 = scalarData[posBase + i + 1];
                if (t <= p1) {
                    float f = (p1 - p0) > 1e-6f ? (t - p0) / (p1 - p0) : 0f;
                    return Mathf.Clamp01(Mathf.Lerp(scalarData[valBase + i], scalarData[valBase + i + 1], f));
                }
            }

            return Mathf.Clamp01(scalarData[valBase + last]);
        }

        private static float EvaluateMultiLobeCloudFull(
            CustomShape2DFrameSpec frame,
            in Shape2DCommand cmd,
            in CommandRuntimeData rt,
            CloudLobeData[] cloudLobes,
            ScatterInstance[] scatter,
            Vector2 p) {
            if (rt.CloudCount <= 0) {
                return 0f;
            }

            float vbW = frame.ViewBoxWidth;
            float vbH = frame.ViewBoxHeight;
            if (scatter != null && scatter.Length > 0) {
                float best = 0f;
                float halfW = vbW * 0.5f;
                float halfH = vbH * 0.5f;
                Vector2 viewCenter = new Vector2(halfW, halfH);
                for (int i = 0; i < scatter.Length; i++) {
                    ScatterInstance inst = scatter[i];
                    float dx = p.x - inst.Pos.x;
                    float dy = p.y - inst.Pos.y;
                    if (frame.SeamlessTile) {
                        if (dx > halfW) dx -= vbW;
                        else if (dx < -halfW) dx += vbW;
                        if (dy > halfH) dy -= vbH;
                        else if (dy < -halfH) dy += vbH;
                    }

                    Vector2 local = viewCenter + Rotate2D(new Vector2(dx, dy), -inst.RotDeg) / inst.Scale;
                    float v = EvaluateMultiLobeCloudCore(local, cloudLobes, rt.CloudStartIndex, rt.CloudCount, frame.SeamlessTile, vbW, vbH);
                    if (v > best) best = v;
                }

                return Mathf.Clamp01(best * rt.EffectivePaintStrength);
            }

            float val = EvaluateMultiLobeCloudCore(p, cloudLobes, rt.CloudStartIndex, rt.CloudCount, frame.SeamlessTile, vbW, vbH);
            return Mathf.Clamp01(val * rt.EffectivePaintStrength);
        }

        private static float EvaluateMultiLobeCloudCore(
            Vector2 p,
            CloudLobeData[] lobes,
            int start,
            int count,
            bool seamless,
            float vbW,
            float vbH) {
            float acc = 0f;
            float halfW = vbW * 0.5f;
            float halfH = vbH * 0.5f;

            for (int i = 0; i < count; i++) {
                CloudLobeData lobe = lobes[start + i];
                float dx = p.x - lobe.Pos.x;
                float dy = p.y - lobe.Pos.y;
                if (seamless) {
                    dx = PosMod(dx + halfW, vbW) - halfW;
                    dy = PosMod(dy + halfH, vbH) - halfH;
                }

                float dSq = dx * dx + dy * dy;
                if (dSq >= lobe.RadiusSq) {
                    continue;
                }

                float t = Mathf.Sqrt(dSq) * lobe.InvRadius;
                float u = 1f - t;
                float lobeVal = lobe.Peak * u * u;
                acc = 1f - (1f - acc) * (1f - lobeVal);
            }

            return acc;
        }
    }
}
