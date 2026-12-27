using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public sealed class FxCustomMesh3DBuilder {
        private const string TrackKind = "CustomMesh3D";

        private readonly string _ownerDefinitionTypeName;
        private readonly List<CustomMesh3DCommand> _commands = new List<CustomMesh3DCommand>(4);
        private readonly List<Vector2> _points2D = new List<Vector2>(64);
        private readonly List<Vector3> _points3D = new List<Vector3>(32);
        private readonly List<int> _subpathPointCounts = new List<int>(8);
        private readonly List<Vector3> _rawVertices = new List<Vector3>(0);
        private readonly List<int> _rawTriangles = new List<int>(0);
        private readonly List<Vector3> _rawNormals = new List<Vector3>(0);
        private readonly List<Vector2> _rawUvs = new List<Vector2>(0);
        private readonly List<Vector2> _rawUv2s = new List<Vector2>(0);
        private readonly List<Color32> _rawColors = new List<Color32>(0);
        private readonly List<Vector4> _rawTangents = new List<Vector4>(0);
        private bool _hasLastCommand;
        private MeshAxis _primaryAxis = MeshAxis.ForwardZ;
        private bool _axisExplicitlySet;
        private bool _hasBuryBase;

        public FxCustomMesh3DBuilder() : this(null) {
        }

        internal FxCustomMesh3DBuilder(string ownerDefinitionTypeName) {
            _ownerDefinitionTypeName = ownerDefinitionTypeName ?? string.Empty;
        }

        public FxCustomMesh3DBuilder Axis(MeshAxis axis) {
            if (!System.Enum.IsDefined(typeof(MeshAxis), axis)) {
                throw new FxStudioBuildException($"Unsupported MeshAxis '{axis}'.");
            }

            _primaryAxis = axis;
            _axisExplicitlySet = true;
            return this;
        }

        public FxCustomMesh3DBuilder RawMesh(
            Vector3[] vertices,
            int[] triangles,
            Vector3[] normals = null,
            Vector2[] uvs = null,
            Vector2[] uv2 = null,
            Color32[] colors = null,
            Vector4[] tangents = null) {
            if (vertices == null || vertices.Length < 3) {
                throw new FxStudioBuildException("RawMesh requires at least 3 vertices.");
            }

            if (triangles == null || triangles.Length < 3 || (triangles.Length % 3) != 0) {
                throw new FxStudioBuildException(
                    $"RawMesh triangles must be non-null, >= 3 indices, and a multiple of 3 (got {triangles?.Length ?? 0}).");
            }

            int vertCount = vertices.Length;
            int triCount = triangles.Length / 3;
            FxValidate.Range(vertCount, 3, CustomMesh3DSpec.MaxVertices, nameof(vertices), null, TrackKind);
            FxValidate.Range(triCount, 1, CustomMesh3DSpec.MaxTriangles, nameof(triangles), null, TrackKind);

            for (int i = 0; i < vertCount; i++) {
                FxValidate.Finite(vertices[i], $"vertices[{i}]", null, TrackKind);
            }

            for (int i = 0; i < triangles.Length; i++) {
                FxValidate.Range(triangles[i], 0, vertCount - 1, $"triangles[{i}]", null, TrackKind);
            }

            if (normals != null) {
                if (normals.Length != vertCount) {
                    throw new FxStudioBuildException(
                        $"RawMesh normals length ({normals.Length}) must match vertices length ({vertCount}).");
                }

                for (int i = 0; i < vertCount; i++) {
                    FxValidate.Finite(normals[i], $"normals[{i}]", null, TrackKind);
                }
            }

            if (uvs != null) {
                if (uvs.Length != vertCount) {
                    throw new FxStudioBuildException(
                        $"RawMesh uvs length ({uvs.Length}) must match vertices length ({vertCount}).");
                }

                for (int i = 0; i < vertCount; i++) {
                    FxValidate.Finite(uvs[i], $"uvs[{i}]", null, TrackKind);
                }
            }

            if (uv2 != null) {
                if (uv2.Length != vertCount) {
                    throw new FxStudioBuildException(
                        $"RawMesh uv2 length ({uv2.Length}) must match vertices length ({vertCount}).");
                }

                for (int i = 0; i < vertCount; i++) {
                    FxValidate.Finite(uv2[i], $"uv2[{i}]", null, TrackKind);
                }
            }

            if (colors != null && colors.Length != vertCount) {
                throw new FxStudioBuildException(
                    $"RawMesh colors length ({colors.Length}) must match vertices length ({vertCount}).");
            }

            if (tangents != null) {
                if (tangents.Length != vertCount) {
                    throw new FxStudioBuildException(
                        $"RawMesh tangents length ({tangents.Length}) must match vertices length ({vertCount}).");
                }

                for (int i = 0; i < vertCount; i++) {
                    FxValidate.Finite(tangents[i], $"tangents[{i}]", null, TrackKind);
                }
            }

            int vStart = _rawVertices.Count;
            _rawVertices.AddRange(vertices);

            int tStart = _rawTriangles.Count;
            _rawTriangles.AddRange(triangles);

            int nStart = 0;
            if (normals != null) {
                nStart = _rawNormals.Count;
                _rawNormals.AddRange(normals);
            }

            int uvStart = 0;
            if (uvs != null) {
                uvStart = _rawUvs.Count;
                _rawUvs.AddRange(uvs);
            }

            int uv2Start = 0;
            if (uv2 != null) {
                uv2Start = _rawUv2s.Count;
                _rawUv2s.AddRange(uv2);
            }

            int colStart = 0;
            if (colors != null) {
                colStart = _rawColors.Count;
                _rawColors.AddRange(colors);
            }

            int tanStart = 0;
            if (tangents != null) {
                tanStart = _rawTangents.Count;
                _rawTangents.AddRange(tangents);
            }

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.RawMesh,
                RawVertexStartIndex = vStart,
                RawVertexCount = vertCount,
                RawTriangleStartIndex = tStart,
                RawTriangleCount = triangles.Length,
                HasRawNormals = normals != null,
                RawNormalStartIndex = nStart,
                HasRawUvs = uvs != null,
                RawUvStartIndex = uvStart,
                HasRawUv2s = uv2 != null,
                RawUv2StartIndex = uv2Start,
                HasRawColors = colors != null,
                RawColorStartIndex = colStart,
                HasRawTangents = tangents != null,
                RawTangentStartIndex = tanStart
            });
            return this;
        }

        public FxCustomMesh3DBuilder Lathe(
            Vector2[] profilePoints,
            int radialSegments = 20,
            bool capEnds = true) {
            if (profilePoints == null || profilePoints.Length < 2) {
                throw new FxStudioBuildException("Lathe requires at least 2 profilePoints (x=radius, y=height).");
            }

            FxValidate.Range(radialSegments, 3, 64, nameof(radialSegments), null, TrackKind);

            int startIdx = _points2D.Count;
            for (int i = 0; i < profilePoints.Length; i++) {
                Vector2 pt = profilePoints[i];
                FxValidate.NonNegative(pt.x, $"profilePoint[{i}].x", null, TrackKind);
                FxValidate.Finite(pt.y, $"profilePoint[{i}].y", null, TrackKind);
                _points2D.Add(pt);
            }

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Lathe,
                RadialSegments = radialSegments,
                CapEnds = capEnds,
                PointsStartIndex = startIdx,
                PointsCount = profilePoints.Length
            });
            return this;
        }

        public FxCustomMesh3DBuilder Extrude2D(
            Vector2[] contour2D,
            float depth,
            float bevel = 0f,
            int bevelSegments = 1) {
            if (contour2D == null || contour2D.Length < 3) {
                throw new FxStudioBuildException("Extrude2D requires a contour2D with at least 3 vertices.");
            }

            FxValidate.Positive(depth, nameof(depth), null, TrackKind);
            FxValidate.NonNegative(bevel, nameof(bevel), null, TrackKind);
            FxValidate.Range(bevelSegments, 1, 4, nameof(bevelSegments), null, TrackKind);

            int startIdx = _points2D.Count;
            for (int i = 0; i < contour2D.Length; i++) {
                FxValidate.Finite(contour2D[i], $"contour2D[{i}]", null, TrackKind);
                _points2D.Add(contour2D[i]);
            }

            int subStart = _subpathPointCounts.Count;
            _subpathPointCounts.Add(contour2D.Length);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Extrude2D,
                Depth = depth,
                Bevel = bevel,
                BevelSegments = bevelSegments,
                PointsStartIndex = startIdx,
                PointsCount = contour2D.Length,
                SubpathStartsIndex = subStart,
                SubpathCount = 1
            });
            return this;
        }

        public FxCustomMesh3DBuilder ExtrudeContours2D(
            Vector2[] allPoints,
            int[] subpathPointCounts,
            float depth,
            float bevel = 0f,
            int bevelSegments = 1) {
            if (allPoints == null || allPoints.Length < 3) {
                throw new FxStudioBuildException("ExtrudeContours2D requires at least 3 vertices.");
            }

            if (subpathPointCounts == null || subpathPointCounts.Length == 0) {
                throw new FxStudioBuildException("ExtrudeContours2D requires at least one subpath.");
            }

            FxValidate.Positive(depth, nameof(depth), null, TrackKind);
            FxValidate.NonNegative(bevel, nameof(bevel), null, TrackKind);
            FxValidate.Range(bevelSegments, 1, 4, nameof(bevelSegments), null, TrackKind);

            int sum = 0;
            for (int s = 0; s < subpathPointCounts.Length; s++) {
                if (subpathPointCounts[s] < 3) {
                    throw new FxStudioBuildException(
                        $"ExtrudeContours2D subpath[{s}] must contain at least 3 points, got {subpathPointCounts[s]}.");
                }

                sum += subpathPointCounts[s];
            }

            if (sum != allPoints.Length) {
                throw new FxStudioBuildException(
                    $"ExtrudeContours2D point count mismatch: sum(subpathPointCounts)={sum} != allPoints.Length={allPoints.Length}.");
            }

            int startIdx = _points2D.Count;
            for (int i = 0; i < allPoints.Length; i++) {
                FxValidate.Finite(allPoints[i], $"allPoints[{i}]", null, TrackKind);
                _points2D.Add(allPoints[i]);
            }

            int subStart = _subpathPointCounts.Count;
            _subpathPointCounts.AddRange(subpathPointCounts);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Extrude2D,
                Depth = depth,
                Bevel = bevel,
                BevelSegments = bevelSegments,
                PointsStartIndex = startIdx,
                PointsCount = allPoints.Length,
                SubpathStartsIndex = subStart,
                SubpathCount = subpathPointCounts.Length
            });
            return this;
        }

        public FxCustomMesh3DBuilder ExtrudeSvgPath(
            string svgPathData,
            float depth,
            float normalizeSize = 1f,
            float bevel = 0f,
            int bevelSegments = 1,
            bool svgYDown = true) {
            FxValidate.Positive(depth, nameof(depth), null, TrackKind);
            FxValidate.Positive(normalizeSize, nameof(normalizeSize), null, TrackKind);
            FxValidate.NonNegative(bevel, nameof(bevel), null, TrackKind);
            FxValidate.Range(bevelSegments, 1, 4, nameof(bevelSegments), null, TrackKind);

            var parsedPts = new List<Vector2>(64);
            var parsedCounts = new List<int>(8);
            FxSvgPathParser.Parse(svgPathData, 100f, svgYDown, parsedPts, parsedCounts);

            AppendNormalizedExtrudeContours(parsedPts, parsedCounts, depth, normalizeSize, bevel, bevelSegments, "ExtrudeSvgPath");
            return this;
        }

        public FxCustomMesh3DBuilder ExtrudeSvgFile(
            string svgRelativePath,
            float depth = 0.12f,
            float normalizeSize = 1f,
            float bevel = 0f,
            int bevelSegments = 1,
            int layerIndex = -1) {
            FxValidate.Positive(depth, nameof(depth), null, TrackKind);
            FxValidate.Positive(normalizeSize, nameof(normalizeSize), null, TrackKind);
            FxValidate.NonNegative(bevel, nameof(bevel), null, TrackKind);
            FxValidate.Range(bevelSegments, 1, 4, nameof(bevelSegments), null, TrackKind);

            FxSvgDocumentData doc = FxEmbeddedSvgRegistry.ResolveOrThrow(_ownerDefinitionTypeName, svgRelativePath);
            if (doc.Layers == null || doc.Layers.Length == 0) {
                throw new FxStudioBuildException($"SVG '{svgRelativePath}' has no vector layers to extrude.");
            }

            if (layerIndex >= doc.Layers.Length) {
                throw new FxStudioBuildException(
                    $"ExtrudeSvgFile layerIndex ({layerIndex}) out of range [0..{doc.Layers.Length - 1}] for '{svgRelativePath}'.");
            }

            var collectedPts = new List<Vector2>(128);
            var collectedCounts = new List<int>(8);

            int startLayer = layerIndex >= 0 ? layerIndex : 0;
            int endLayer = layerIndex >= 0 ? layerIndex : doc.Layers.Length - 1;

            for (int l = startLayer; l <= endLayer; l++) {
                FxSvgLayerData layer = doc.Layers[l];
                if (layer == null || layer.Points == null || layer.SubpathPointCounts == null) {
                    continue;
                }

                if (layer.HasFill) {
                    int cursor = 0;
                    for (int s = 0; s < layer.SubpathPointCounts.Length; s++) {
                        int count = layer.SubpathPointCounts[s];
                        if (count >= 3) {
                            for (int p = 0; p < count; p++) {
                                collectedPts.Add(layer.Points[cursor + p]);
                            }

                            collectedCounts.Add(count);
                        }

                        cursor += count;
                    }
                } else if (layer.HasStroke) {
                    AppendExpandedStrokeRibbon(
                        layer.Points,
                        layer.SubpathPointCounts,
                        Mathf.Max(1e-4f, layer.StrokeWidth * 0.5f),
                        collectedPts,
                        collectedCounts);
                }
            }

            if (collectedPts.Count < 3 || collectedCounts.Count == 0) {
                throw new FxStudioBuildException(
                    $"ExtrudeSvgFile '{svgRelativePath}' produced no closed 2D contours with >= 3 points.");
            }

            AppendNormalizedExtrudeContours(
                collectedPts,
                collectedCounts,
                depth,
                normalizeSize,
                bevel,
                bevelSegments,
                $"ExtrudeSvgFile '{svgRelativePath}'");
            return this;
        }

        public FxCustomMesh3DBuilder SweepTube(
            Vector3[] spinePoints3D,
            float startRadius,
            float endRadius,
            AnimationCurve radiusCurve = null,
            int radialSegments = 10,
            bool capTip = true,
            bool capStart = false) {
            if (spinePoints3D == null || spinePoints3D.Length < 2) {
                throw new FxStudioBuildException("SweepTube requires at least 2 spinePoints3D.");
            }

            FxValidate.Positive(startRadius, nameof(startRadius), null, TrackKind);
            FxValidate.NonNegative(endRadius, nameof(endRadius), null, TrackKind);
            FxValidate.Range(radialSegments, 3, 32, nameof(radialSegments), null, TrackKind);

            int startIdx = _points3D.Count;
            for (int i = 0; i < spinePoints3D.Length; i++) {
                FxValidate.Finite(spinePoints3D[i], $"spinePoints3D[{i}]", null, TrackKind);
                _points3D.Add(spinePoints3D[i]);
            }

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.SweepTube,
                StartRadius = startRadius,
                EndRadius = endRadius,
                RadiusCurve = radiusCurve,
                RadialSegments = radialSegments,
                CapEnds = capTip,
                CapStart = capStart,
                PointsStartIndex = startIdx,
                PointsCount = spinePoints3D.Length
            });
            return this;
        }

        public FxCustomMesh3DBuilder Loft(
            Vector3[] spine,
            Vector2[] crossSection2D,
            AnimationCurve scaleX = null,
            AnimationCurve scaleY = null,
            AnimationCurve twistDeg = null,
            bool capEnds = true,
            bool flatShading = false) {
            if (spine == null || spine.Length < 2) {
                throw new FxStudioBuildException("Loft requires at least 2 spine points.");
            }

            if (crossSection2D == null || crossSection2D.Length < 3) {
                throw new FxStudioBuildException("Loft requires a crossSection2D with at least 3 points.");
            }

            int spineStart = _points3D.Count;
            for (int i = 0; i < spine.Length; i++) {
                FxValidate.Finite(spine[i], $"spine[{i}]", null, TrackKind);
                _points3D.Add(spine[i]);
            }

            int crossStart = _points2D.Count;
            for (int i = 0; i < crossSection2D.Length; i++) {
                FxValidate.Finite(crossSection2D[i], $"crossSection2D[{i}]", null, TrackKind);
                _points2D.Add(crossSection2D[i]);
            }

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Loft,
                PointsStartIndex = spineStart,
                PointsCount = spine.Length,
                CrossSectionStartIndex = crossStart,
                CrossSectionCount = crossSection2D.Length,
                ScaleCurveX = scaleX,
                ScaleCurveY = scaleY,
                TwistCurve = twistDeg,
                CapEnds = capEnds,
                FlatShading = flatShading
            });
            return this;
        }

        public FxCustomMesh3DBuilder Cylinder(
            float bottomRadius,
            float topRadius,
            float height,
            int radialSegs = 12,
            int heightSegs = 3,
            bool capBottom = true,
            bool capTop = true) {
            FxValidate.NonNegative(bottomRadius, nameof(bottomRadius), null, TrackKind);
            FxValidate.NonNegative(topRadius, nameof(topRadius), null, TrackKind);
            if (bottomRadius <= 1e-6f && topRadius <= 1e-6f) {
                throw new FxStudioBuildException("Cylinder requires at least one of bottomRadius or topRadius > 0.");
            }

            FxValidate.Positive(height, nameof(height), null, TrackKind);
            FxValidate.Range(radialSegs, 3, 64, nameof(radialSegs), null, TrackKind);
            FxValidate.Range(heightSegs, 1, 32, nameof(heightSegs), null, TrackKind);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Cylinder,
                BottomRadius = bottomRadius,
                TopRadius = topRadius,
                Height = height,
                RadialSegments = radialSegs,
                HeightSegments = heightSegs,
                CapBottom = capBottom,
                CapTop = capTop
            });
            return this;
        }

        public FxCustomMesh3DBuilder Cone(
            float radius,
            float height,
            int radialSegs = 12,
            int heightSegs = 2,
            bool capBottom = true) {
            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.Positive(height, nameof(height), null, TrackKind);
            FxValidate.Range(radialSegs, 3, 64, nameof(radialSegs), null, TrackKind);
            FxValidate.Range(heightSegs, 1, 32, nameof(heightSegs), null, TrackKind);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Cone,
                BottomRadius = radius,
                TopRadius = 0f,
                Height = height,
                RadialSegments = radialSegs,
                HeightSegments = heightSegs,
                CapBottom = capBottom,
                CapTop = false
            });
            return this;
        }

        public FxCustomMesh3DBuilder Box(Vector3 size, int segX = 1, int segY = 1, int segZ = 1) {
            FxValidate.Positive(size.x, "size.x", null, TrackKind);
            FxValidate.Positive(size.y, "size.y", null, TrackKind);
            FxValidate.Positive(size.z, "size.z", null, TrackKind);
            FxValidate.Range(segX, 1, 16, nameof(segX), null, TrackKind);
            FxValidate.Range(segY, 1, 16, nameof(segY), null, TrackKind);
            FxValidate.Range(segZ, 1, 16, nameof(segZ), null, TrackKind);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Box,
                BoxSize = size,
                SegX = segX,
                SegY = segY,
                SegZ = segZ
            });
            return this;
        }

        public FxCustomMesh3DBuilder Polyhedron(PolyhedronKind kind, float radius = 0.5f, int detail = 0) {
            if (!System.Enum.IsDefined(typeof(PolyhedronKind), kind)) {
                throw new FxStudioBuildException($"Unsupported PolyhedronKind '{kind}'.");
            }

            FxValidate.Positive(radius, nameof(radius), null, TrackKind);
            FxValidate.Range(detail, 0, 3, nameof(detail), null, TrackKind);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Polyhedron,
                PolyhedronKind = kind,
                PolyhedronRadius = radius,
                PolyhedronDetail = detail
            });
            return this;
        }

        public FxCustomMesh3DBuilder Plane(float width, float height, int segW = 1, int segH = 1) {
            FxValidate.Positive(width, nameof(width), null, TrackKind);
            FxValidate.Positive(height, nameof(height), null, TrackKind);
            FxValidate.Range(segW, 1, 32, nameof(segW), null, TrackKind);
            FxValidate.Range(segH, 1, 32, nameof(segH), null, TrackKind);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Plane,
                Width = width,
                Height = height,
                SegX = segW,
                SegY = segH
            });
            return this;
        }

        public FxCustomMesh3DBuilder TaperProfile(
            AnimationCurve radiusScaleByY,
            float scaleX = 1f,
            float scaleZ = 1f,
            float slantX = 0f,
            float slantZ = 0f) {
            EnsureLastCommand(nameof(TaperProfile));
            FxValidate.Positive(scaleX, nameof(scaleX), null, TrackKind);
            FxValidate.Positive(scaleZ, nameof(scaleZ), null, TrackKind);
            FxValidate.Finite(slantX, nameof(slantX), null, TrackKind);
            FxValidate.Finite(slantZ, nameof(slantZ), null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.TaperProfile = new MeshTaperProfileOp {
                Enabled = true,
                RadiusScaleByY = radiusScaleByY,
                ScaleX = scaleX,
                ScaleZ = scaleZ,
                SlantX = slantX,
                SlantZ = slantZ
            };
            return this;
        }

        public FxCustomMesh3DBuilder NoiseWarp(
            float amplitude,
            float frequency,
            uint seed,
            Vector3 axisScale,
            float midHeightBoost = 0f) {
            EnsureLastCommand(nameof(NoiseWarp));
            FxValidate.NonNegative(amplitude, nameof(amplitude), null, TrackKind);
            FxValidate.Positive(frequency, nameof(frequency), null, TrackKind);
            FxValidate.Finite(axisScale, nameof(axisScale), null, TrackKind);
            FxValidate.Finite(midHeightBoost, nameof(midHeightBoost), null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.NoiseWarp = new MeshNoiseWarpOp {
                Enabled = true,
                Amplitude = amplitude,
                Frequency = frequency,
                Seed = seed,
                AxisScale = axisScale,
                MidHeightBoost = midHeightBoost
            };
            return this;
        }

        public FxCustomMesh3DBuilder BuryBase(float depth = 0.14f, float baseThresholdY = 0.03f) {
            EnsureLastCommand(nameof(BuryBase));
            FxValidate.NonNegative(depth, nameof(depth), null, TrackKind);
            FxValidate.NonNegative(baseThresholdY, nameof(baseThresholdY), null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.BuryBase = new MeshBuryBaseOp {
                Enabled = true,
                Depth = depth,
                BaseThresholdY = baseThresholdY
            };
            _hasBuryBase = true;
            return this;
        }

        public FxCustomMesh3DBuilder FlatNormals() {
            EnsureLastCommand(nameof(FlatNormals));
            _commands[_commands.Count - 1].FlatShading = true;
            return this;
        }

        public FxCustomMesh3DBuilder BakeHeightVertexColor(
            float bottomShade = 0.22f,
            float topShade = 0.92f,
            float power = 0.7f,
            float upNormalBoost = 0.25f) {
            EnsureLastCommand(nameof(BakeHeightVertexColor));
            FxValidate.Finite(bottomShade, nameof(bottomShade), null, TrackKind);
            FxValidate.Finite(topShade, nameof(topShade), null, TrackKind);
            FxValidate.Positive(power, nameof(power), null, TrackKind);
            FxValidate.Finite(upNormalBoost, nameof(upNormalBoost), null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.HeightVertexColor = new MeshHeightVertexColorOp {
                Enabled = true,
                BottomShade = bottomShade,
                TopShade = topShade,
                Power = power,
                UpNormalBoost = upNormalBoost
            };
            return this;
        }

        public FxCustomMesh3DBuilder CylindricalHeightUvs() {
            EnsureLastCommand(nameof(CylindricalHeightUvs));
            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.UvProjection = MeshUvProjectionKind.CylindricalHeight;
            cmd.UvProjectionScale = 1f;
            return this;
        }

        public FxCustomMesh3DBuilder BoxProjectUvs(float uvScale = 1f) {
            EnsureLastCommand(nameof(BoxProjectUvs));
            FxValidate.Positive(uvScale, nameof(uvScale), null, TrackKind);
            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.UvProjection = MeshUvProjectionKind.BoxProject;
            cmd.UvProjectionScale = uvScale;
            return this;
        }

        public FxCustomMesh3DBuilder PaintRegion(Color color, float emissiveMask = 0f) {
            EnsureLastCommand(nameof(PaintRegion));
            FxValidate.NonNegative(color.r, "color.r", null, TrackKind);
            FxValidate.NonNegative(color.g, "color.g", null, TrackKind);
            FxValidate.NonNegative(color.b, "color.b", null, TrackKind);
            FxValidate.Range(emissiveMask, 0f, 1f, nameof(emissiveMask), null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.HasRegionColor = true;
            cmd.RegionColor = new Color(color.r, color.g, color.b, emissiveMask);
            return this;
        }

        public FxCustomMesh3DBuilder WithTransform(Vector3 offset, Vector3 eulerDeg, Vector3 scale) {
            EnsureLastCommand(nameof(WithTransform));
            FxValidate.Finite(offset, nameof(offset), null, TrackKind);
            FxValidate.Finite(eulerDeg, nameof(eulerDeg), null, TrackKind);
            FxValidate.Positive(scale.x, "scale.x", null, TrackKind);
            FxValidate.Positive(scale.y, "scale.y", null, TrackKind);
            FxValidate.Positive(scale.z, "scale.z", null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.HasTransform = true;
            cmd.Offset = offset;
            cmd.EulerDeg = eulerDeg;
            cmd.Scale = scale;
            return this;
        }

        public FxCustomMesh3DBuilder WithTransform(Vector3 offset, Vector3 eulerDeg, float uniformScale = 1f) {
            FxValidate.Positive(uniformScale, nameof(uniformScale), null, TrackKind);
            return WithTransform(offset, eulerDeg, new Vector3(uniformScale, uniformScale, uniformScale));
        }

        public FxCustomMesh3DBuilder RepeatRadial(int count) {
            return RepeatRadial(count, Vector3.up, Vector3.zero, 0f);
        }

        public FxCustomMesh3DBuilder RepeatRadial(int count, Vector3 axis, float startDeg = 0f) {
            return RepeatRadial(count, axis, Vector3.zero, startDeg);
        }

        public FxCustomMesh3DBuilder RepeatRadial(int count, Vector3 axis, Vector3 center, float startDeg = 0f) {
            EnsureLastCommand(nameof(RepeatRadial));
            FxValidate.Range(count, 2, CustomMesh3DSpec.MaxRadialRepeats, nameof(count), null, TrackKind);
            FxValidate.Finite(axis, nameof(axis), null, TrackKind);
            if (axis.sqrMagnitude < 1e-6f) {
                throw new FxStudioBuildException("RepeatRadial axis cannot be zero vector.");
            }

            FxValidate.Finite(center, nameof(center), null, TrackKind);
            FxValidate.Finite(startDeg, nameof(startDeg), null, TrackKind);

            CustomMesh3DCommand cmd = _commands[_commands.Count - 1];
            cmd.RadialRepeatCount = count;
            cmd.RadialAxis = axis.normalized;
            cmd.RadialCenter = center;
            cmd.RadialStartDeg = startDeg;
            return this;
        }

        internal CustomMesh3DSpec BuildSpec(string meshName) {
            return new CustomMesh3DSpec(
                meshName,
                _commands,
                _points2D,
                _points3D,
                _subpathPointCounts,
                _rawVertices,
                _rawTriangles,
                _rawNormals,
                _rawUvs,
                _rawUv2s,
                _rawColors,
                _rawTangents,
                _primaryAxis,
                _axisExplicitlySet,
                _hasBuryBase);
        }

        private void AppendNormalizedExtrudeContours(
            List<Vector2> parsedPts,
            List<int> parsedCounts,
            float depth,
            float normalizeSize,
            float bevel,
            int bevelSegments,
            string contextLabel) {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < parsedPts.Count; i++) {
                Vector2 p = parsedPts[i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }

            float maxSpan = Mathf.Max(maxX - minX, maxY - minY);
            if (maxSpan < 1e-5f) {
                throw new FxStudioBuildException($"{contextLabel} contour collapsed to zero area.");
            }

            Vector2 center = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            float scale = normalizeSize / maxSpan;

            int startIdx = _points2D.Count;
            for (int i = 0; i < parsedPts.Count; i++) {
                _points2D.Add((parsedPts[i] - center) * scale);
            }

            int subStart = _subpathPointCounts.Count;
            _subpathPointCounts.AddRange(parsedCounts);

            AddCommand(new CustomMesh3DCommand {
                Kind = CustomMesh3DCommandKind.Extrude2D,
                Depth = depth,
                Bevel = bevel,
                BevelSegments = bevelSegments,
                PointsStartIndex = startIdx,
                PointsCount = parsedPts.Count,
                SubpathStartsIndex = subStart,
                SubpathCount = parsedCounts.Count
            });
        }

        private static void AppendExpandedStrokeRibbon(
            Vector2[] pts,
            int[] subpathCounts,
            float halfWidth,
            List<Vector2> outPts,
            List<int> outCounts) {
            int cursor = 0;
            for (int s = 0; s < subpathCounts.Length; s++) {
                int rawCount = subpathCounts[s];
                var clean = new List<Vector2>(rawCount);
                for (int i = 0; i < rawCount; i++) {
                    Vector2 p = pts[cursor + i];
                    if (clean.Count == 0 || Vector2.SqrMagnitude(p - clean[clean.Count - 1]) > 1e-8f) {
                        clean.Add(p);
                    }
                }

                cursor += rawCount;
                if (clean.Count < 2) {
                    continue;
                }

                var leftSide = new List<Vector2>(clean.Count);
                var rightSide = new List<Vector2>(clean.Count);

                for (int i = 0; i < clean.Count; i++) {
                    Vector2 tangent;
                    if (i == 0) {
                        tangent = (clean[1] - clean[0]).normalized;
                    } else if (i == clean.Count - 1) {
                        tangent = (clean[i] - clean[i - 1]).normalized;
                    } else {
                        Vector2 d0 = (clean[i] - clean[i - 1]).normalized;
                        Vector2 d1 = (clean[i + 1] - clean[i]).normalized;
                        Vector2 sum = d0 + d1;
                        tangent = sum.sqrMagnitude > 1e-6f ? sum.normalized : d1;
                    }

                    Vector2 normal = new Vector2(-tangent.y, tangent.x);
                    leftSide.Add(clean[i] + normal * halfWidth);
                    rightSide.Add(clean[i] - normal * halfWidth);
                }

                int polyVerts = leftSide.Count + rightSide.Count;
                if (polyVerts < 4) {
                    continue;
                }

                for (int i = 0; i < leftSide.Count; i++) {
                    outPts.Add(leftSide[i]);
                }

                for (int i = rightSide.Count - 1; i >= 0; i--) {
                    outPts.Add(rightSide[i]);
                }

                outCounts.Add(polyVerts);
            }
        }

        private void AddCommand(CustomMesh3DCommand cmd) {
            if (_commands.Count >= CustomMesh3DSpec.MaxCommands) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D exceeded maximum command limit ({CustomMesh3DSpec.MaxCommands}).");
            }

            if (!_axisExplicitlySet && _commands.Count == 0 &&
                (cmd.Kind == CustomMesh3DCommandKind.Cylinder ||
                 cmd.Kind == CustomMesh3DCommandKind.Cone ||
                 cmd.Kind == CustomMesh3DCommandKind.Lathe)) {
                _primaryAxis = MeshAxis.UpY;
            }

            _commands.Add(cmd);
            _hasLastCommand = true;
        }

        private void EnsureLastCommand(string methodName) {
            if (!_hasLastCommand || _commands.Count == 0) {
                throw new FxStudioBuildException($"{methodName}() must be called after adding a geometry command.");
            }
        }
    }
}
