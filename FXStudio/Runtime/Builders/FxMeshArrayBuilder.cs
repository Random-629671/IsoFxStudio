using System;
using FxStudio.Core;
using FxStudio.Shapes;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public sealed class MeshArrayBuilder {
        private readonly TrackArraySpec _spec;
        private readonly FxBlueprint _blueprint;
        private bool _hasCustomAlphaCurve;

        internal MeshArrayBuilder(TrackArraySpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public MeshArrayBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "MeshArray");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public MeshArrayBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "MeshArray", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public MeshArrayBuilder Shape(Mesh3DShape shape) {
            if (!Enum.IsDefined(typeof(Mesh3DShape), shape)) {
                throw new FxStudioBuildException($"Unsupported Mesh3DShape '{shape}'.", _spec.Name, "MeshArray", nameof(Shape));
            }

            _spec.Shape = shape;
            _spec.CustomMesh3DName = string.Empty;
            _spec.CustomMesh3DVariants = null;
            _spec.UsePlanarQuad = false;
            _spec.UseVerticalQuad = false;
            _spec.RequireCustomMesh3D = false;
            if (shape == Mesh3DShape.PlanarDisc) {
                _spec.ErosionAmount = 0f;
                _spec.DepthFadeDistance = 0f;
            }

            return this;
        }

        public MeshArrayBuilder PlanarDisc(bool snapToFloor = false) {
            _spec.Shape = Mesh3DShape.PlanarDisc;
            _spec.CustomMesh3DName = string.Empty;
            _spec.CustomMesh3DVariants = null;
            _spec.UsePlanarQuad = false;
            _spec.UseVerticalQuad = false;
            _spec.RequireCustomMesh3D = false;
            _spec.SnapToFloor = snapToFloor;
            _spec.ErosionAmount = 0f;
            _spec.DepthFadeDistance = 0f;
            return this;
        }

        public MeshArrayBuilder PlanarQuad(bool snapToFloor = true) {
            _spec.UsePlanarQuad = true;
            _spec.UseVerticalQuad = false;
            _spec.CustomMesh3DName = string.Empty;
            _spec.CustomMesh3DVariants = null;
            _spec.RequireCustomMesh3D = false;
            _spec.SnapToFloor = snapToFloor;
            return this;
        }

        public MeshArrayBuilder VerticalQuad(bool snapToFloor = false) {
            _spec.UseVerticalQuad = true;
            _spec.UsePlanarQuad = false;
            _spec.CustomMesh3DName = string.Empty;
            _spec.CustomMesh3DVariants = null;
            _spec.RequireCustomMesh3D = false;
            _spec.SnapToFloor = snapToFloor;
            return this;
        }

        public MeshArrayBuilder CustomMesh3D(string meshName) {
            FxValidate.NotNullOrWhiteSpace(meshName, nameof(meshName), _spec.Name, "MeshArray");
            _spec.CustomMesh3DName = meshName;
            _spec.CustomMesh3DVariants = null;
            _spec.UsePlanarQuad = false;
            _spec.UseVerticalQuad = false;
            return this;
        }

        public MeshArrayBuilder CustomMeshes3D(params string[] meshNames) {
            if (meshNames == null || meshNames.Length == 0) {
                throw new FxStudioBuildException("MeshArray CustomMeshes3D requires at least one mesh name.", _spec.Name, "MeshArray", nameof(CustomMeshes3D));
            }

            var copied = new string[meshNames.Length];
            for (int i = 0; i < meshNames.Length; i++) {
                FxValidate.NotNullOrWhiteSpace(meshNames[i], $"meshNames[{i}]", _spec.Name, "MeshArray");
                copied[i] = meshNames[i];
            }

            _spec.CustomMesh3DName = copied[0];
            _spec.CustomMesh3DVariants = copied;
            _spec.UsePlanarQuad = false;
            _spec.UseVerticalQuad = false;
            return this;
        }

        public MeshArrayBuilder MeshVariantMode(ArrayMeshVariantMode mode) {
            if (!Enum.IsDefined(typeof(ArrayMeshVariantMode), mode)) {
                throw new FxStudioBuildException($"Unsupported ArrayMeshVariantMode '{mode}'.", _spec.Name, "MeshArray", nameof(MeshVariantMode));
            }

            _spec.MeshVariantMode = mode;
            return this;
        }

        public MeshArrayBuilder SourceAxis(MeshAxis axis) {
            if (!Enum.IsDefined(typeof(MeshAxis), axis)) {
                throw new FxStudioBuildException($"Unsupported MeshAxis '{axis}'.", _spec.Name, "MeshArray", nameof(SourceAxis));
            }

            _spec.SourceMeshAxis = axis;
            _spec.HasExplicitSourceMeshAxis = true;
            return this;
        }

        public MeshArrayBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "MeshArray");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "MeshArray");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public MeshArrayBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "MeshArray");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "MeshArray");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public MeshArrayBuilder WrapUv(UvWrapMode mode) {
            return WrapUv(mode, Vector2.one, Vector2.zero, 0f);
        }

        public MeshArrayBuilder WrapUv(
            UvWrapMode mode,
            Vector2 tiling,
            Vector2 scrollSpeed,
            float swirlOrWarp = 0f) {
            if (!Enum.IsDefined(typeof(UvWrapMode), mode)) {
                throw new FxStudioBuildException($"Unsupported UvWrapMode '{mode}'.", _spec.Name, "MeshArray", nameof(WrapUv));
            }

            FxValidate.Positive(tiling.x, "tiling.x", _spec.Name, "MeshArray");
            FxValidate.Positive(tiling.y, "tiling.y", _spec.Name, "MeshArray");
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "MeshArray");
            FxValidate.Finite(swirlOrWarp, nameof(swirlOrWarp), _spec.Name, "MeshArray");

            _spec.UvWrapMode = mode;
            _spec.UvTiling = tiling;
            _spec.UvScrollSpeed = scrollSpeed;
            _spec.UvSwirlOrWarp = swirlOrWarp;
            return this;
        }

        public MeshArrayBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "MeshArray");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "MeshArray", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public MeshArrayBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "MeshArray");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public MeshArrayBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public MeshArrayBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "MeshArray", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public MeshArrayBuilder Reveal(
            AnimationCurve sweepEndCurve,
            AnimationCurve sweepStartCurve = null,
            float softness = 0.06f,
            MeshRevealAxis clipAxis = MeshRevealAxis.UvY) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "MeshArray");
            if (!Enum.IsDefined(typeof(MeshRevealAxis), clipAxis)) {
                throw new FxStudioBuildException($"Unsupported MeshRevealAxis '{clipAxis}'.", _spec.Name, "MeshArray", nameof(Reveal));
            }

            if (sweepEndCurve != null) {
                _spec.SweepProgressCurve = sweepEndCurve;
            }

            if (sweepStartCurve != null) {
                _spec.TailProgressCurve = sweepStartCurve;
            }

            _spec.SweepSoftness = Mathf.Clamp(softness, 0.005f, 0.4f);
            _spec.RevealClipAxis = clipAxis;
            return this;
        }

        public MeshArrayBuilder Color(Color color, float hdrMultiplier = 1.15f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "MeshArray");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "MeshArray");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public MeshArrayBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1.15f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "MeshArray", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "MeshArray");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public MeshArrayBuilder Line(
            Vector3 start,
            Vector3 end,
            int count,
            bool bilateralPairs = false,
            float pairHalfWidth = 0.6f) {
            FxValidate.Finite(start, nameof(start), _spec.Name, "MeshArray");
            FxValidate.Finite(end, nameof(end), _spec.Name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            if (bilateralPairs && count < 2) {
                throw new FxStudioBuildException("MeshArray Line with bilateralPairs=true requires count >= 2.", _spec.Name, "MeshArray", nameof(Line));
            }

            FxValidate.NonNegative(pairHalfWidth, nameof(pairHalfWidth), _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.Line;
            _spec.LineStart = start;
            _spec.LineEnd = end;
            _spec.Count = count;
            _spec.BilateralPairs = bilateralPairs;
            _spec.BilateralHalfWidth = pairHalfWidth;
            return this;
        }

        public MeshArrayBuilder BilateralPairSpacing(
            float halfWidth,
            float outwardYawDeg = 0f,
            float outwardRollDeg = 0f) {
            FxValidate.NonNegative(halfWidth, nameof(halfWidth), _spec.Name, "MeshArray");
            FxValidate.Finite(outwardYawDeg, nameof(outwardYawDeg), _spec.Name, "MeshArray");
            FxValidate.Finite(outwardRollDeg, nameof(outwardRollDeg), _spec.Name, "MeshArray");

            _spec.BilateralPairs = true;
            _spec.BilateralHalfWidth = halfWidth;
            _spec.BilateralOutwardYawDeg = outwardYawDeg;
            _spec.BilateralOutwardRollDeg = outwardRollDeg;
            return this;
        }

        public MeshArrayBuilder Arc(
            Vector3 center,
            float radius,
            float startDeg,
            float sweepDeg,
            int count) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            FxValidate.NonNegative(radius, nameof(radius), _spec.Name, "MeshArray");
            FxValidate.Finite(startDeg, nameof(startDeg), _spec.Name, "MeshArray");
            FxValidate.Finite(sweepDeg, nameof(sweepDeg), _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.Arc;
            _spec.LayoutCenter = center;
            _spec.LayoutRadius = radius;
            _spec.ArcStartDegrees = startDeg;
            _spec.ArcSweepDegrees = sweepDeg;
            _spec.Count = count;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder Grid(int cols, int rows, Vector2 sizeXZ, Vector3 center = default) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            FxValidate.Positive(cols, nameof(cols), _spec.Name, "MeshArray");
            FxValidate.Positive(rows, nameof(rows), _spec.Name, "MeshArray");

            int total = cols * rows;
            FxValidate.Range(total, 1, TrackArraySpec.MaxInstanceCount, "cols*rows", _spec.Name, "MeshArray");
            FxValidate.NonNegative(sizeXZ.x, "sizeXZ.x", _spec.Name, "MeshArray");
            FxValidate.NonNegative(sizeXZ.y, "sizeXZ.y", _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.Grid;
            _spec.GridCols = cols;
            _spec.GridRows = rows;
            _spec.GridSizeXZ = sizeXZ;
            _spec.LayoutCenter = center;
            _spec.Count = total;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder Grid(int cols, int rows, float sizeX, float sizeZ, Vector3 center = default) {
            return Grid(cols, rows, new Vector2(sizeX, sizeZ), center);
        }

        public MeshArrayBuilder CircleRing(Vector3 center, float radius, int count, float startDeg = 0f) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            FxValidate.NonNegative(radius, nameof(radius), _spec.Name, "MeshArray");
            FxValidate.Finite(startDeg, nameof(startDeg), _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.CircleRing;
            _spec.LayoutCenter = center;
            _spec.LayoutRadius = radius;
            _spec.ArcStartDegrees = startDeg;
            _spec.ArcSweepDegrees = 360f;
            _spec.Count = count;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder ConcentricRings(
            Vector3 center,
            float[] ringRadii,
            int[] ringCounts,
            float staggerPerRingDeg = 15f) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            if (ringRadii == null || ringCounts == null || ringRadii.Length == 0 || ringRadii.Length != ringCounts.Length) {
                throw new FxStudioBuildException("MeshArray ConcentricRings requires non-empty equal-length ringRadii and ringCounts arrays.", _spec.Name, "MeshArray", nameof(ConcentricRings));
            }

            FxValidate.Finite(staggerPerRingDeg, nameof(staggerPerRingDeg), _spec.Name, "MeshArray");

            var copiedRadii = new float[ringRadii.Length];
            var copiedCounts = new int[ringCounts.Length];
            int totalCount = 0;
            for (int r = 0; r < ringRadii.Length; r++) {
                FxValidate.NonNegative(ringRadii[r], $"ringRadii[{r}]", _spec.Name, "MeshArray");
                FxValidate.Positive(ringCounts[r], $"ringCounts[{r}]", _spec.Name, "MeshArray");
                copiedRadii[r] = ringRadii[r];
                copiedCounts[r] = ringCounts[r];
                totalCount += ringCounts[r];
            }

            FxValidate.Range(totalCount, 1, TrackArraySpec.MaxInstanceCount, "totalCount", _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.ConcentricRings;
            _spec.LayoutCenter = center;
            _spec.RingRadii = copiedRadii;
            _spec.RingCounts = copiedCounts;
            _spec.RingStaggerPerRingDeg = staggerPerRingDeg;
            _spec.Count = totalCount;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder ScatterDisc(
            Vector3 center,
            float minRadius,
            float maxRadius,
            int count,
            float minSpacing = 0f) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            FxValidate.NonNegative(minRadius, nameof(minRadius), _spec.Name, "MeshArray");
            FxValidate.NonNegative(maxRadius, nameof(maxRadius), _spec.Name, "MeshArray");
            FxValidate.OrderedMinMax(minRadius, maxRadius, nameof(minRadius), nameof(maxRadius), _spec.Name, "MeshArray");
            FxValidate.NonNegative(minSpacing, nameof(minSpacing), _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.ScatterDisc;
            _spec.LayoutCenter = center;
            _spec.ScatterMinRadius = minRadius;
            _spec.ScatterMaxRadius = maxRadius;
            _spec.ScatterMinSpacing = minSpacing;
            _spec.Count = count;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder GoldenSpiralShell(
            Vector3 center,
            float radiusMin,
            float radiusMax,
            float heightMin,
            float heightMax,
            int count,
            float azimuthJitterRad = 0.25f) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            FxValidate.NonNegative(radiusMin, nameof(radiusMin), _spec.Name, "MeshArray");
            FxValidate.NonNegative(radiusMax, nameof(radiusMax), _spec.Name, "MeshArray");
            FxValidate.OrderedMinMax(radiusMin, radiusMax, nameof(radiusMin), nameof(radiusMax), _spec.Name, "MeshArray");
            FxValidate.OrderedMinMax(heightMin, heightMax, nameof(heightMin), nameof(heightMax), _spec.Name, "MeshArray");
            FxValidate.NonNegative(azimuthJitterRad, nameof(azimuthJitterRad), _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.GoldenSpiralShell;
            _spec.LayoutCenter = center;
            _spec.ShellRadiusMin = radiusMin;
            _spec.ShellRadiusMax = radiusMax;
            _spec.ShellHeightMin = heightMin;
            _spec.ShellHeightMax = heightMax;
            _spec.ShellAzimuthJitterRad = azimuthJitterRad;
            _spec.Count = count;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder GoldenSpiralShell(
            Vector3 center,
            Vector2 radiusRange,
            Vector2 heightRange,
            int count,
            float azimuthJitterRad = 0.25f) {
            return GoldenSpiralShell(
                center,
                radiusRange.x,
                radiusRange.y,
                heightRange.x,
                heightRange.y,
                count,
                azimuthJitterRad);
        }

        public MeshArrayBuilder HemisphereShell(
            Vector3 center,
            float radiusMin,
            float radiusMax,
            int count,
            float minElevationDeg = 8f,
            float maxElevationDeg = 82f,
            float azimuthJitterRad = 0.25f) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            FxValidate.NonNegative(radiusMin, nameof(radiusMin), _spec.Name, "MeshArray");
            FxValidate.NonNegative(radiusMax, nameof(radiusMax), _spec.Name, "MeshArray");
            FxValidate.OrderedMinMax(radiusMin, radiusMax, nameof(radiusMin), nameof(radiusMax), _spec.Name, "MeshArray");
            FxValidate.Range(minElevationDeg, -89f, 89f, nameof(minElevationDeg), _spec.Name, "MeshArray");
            FxValidate.Range(maxElevationDeg, -89f, 89f, nameof(maxElevationDeg), _spec.Name, "MeshArray");
            FxValidate.OrderedMinMax(minElevationDeg, maxElevationDeg, nameof(minElevationDeg), nameof(maxElevationDeg), _spec.Name, "MeshArray");
            FxValidate.NonNegative(azimuthJitterRad, nameof(azimuthJitterRad), _spec.Name, "MeshArray");

            _spec.LayoutKind = ArrayLayoutKind.HemisphereShell;
            _spec.LayoutCenter = center;
            _spec.ShellRadiusMin = radiusMin;
            _spec.ShellRadiusMax = radiusMax;
            _spec.ShellMinElevationDeg = minElevationDeg;
            _spec.ShellMaxElevationDeg = maxElevationDeg;
            _spec.ShellAzimuthJitterRad = azimuthJitterRad;
            _spec.Count = count;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder AlongSpline(Vector3[] waypoints, int count, bool closed = false) {
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), _spec.Name, "MeshArray");
            if (waypoints == null || waypoints.Length < 2) {
                throw new FxStudioBuildException("MeshArray AlongSpline requires at least 2 waypoints.", _spec.Name, "MeshArray", nameof(AlongSpline));
            }

            var copied = new Vector3[waypoints.Length];
            for (int i = 0; i < waypoints.Length; i++) {
                FxValidate.Finite(waypoints[i], $"waypoints[{i}]", _spec.Name, "MeshArray");
                copied[i] = waypoints[i];
            }

            _spec.LayoutKind = ArrayLayoutKind.AlongSpline;
            _spec.LayoutCenter = Vector3.zero;
            _spec.SplineWaypoints = copied;
            _spec.SplineClosed = closed;
            _spec.Count = count;
            _spec.BilateralPairs = false;
            return this;
        }

        public MeshArrayBuilder FlowAlongSpline(float speed, bool alignToTangent = true) {
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "MeshArray");
            _spec.FlowAlongSplineEnabled = true;
            _spec.FlowAlongSplineSpeed = speed;
            _spec.FlowAlignToTangent = alignToTangent;
            if (alignToTangent && _spec.OrientationMode == ArrayOrientationMode.None) {
                _spec.OrientationMode = ArrayOrientationMode.AlongTangent;
            }

            return this;
        }

        public MeshArrayBuilder PeakHoldCap(
            float capHeightOffset,
            float fallSpeed,
            Color capColor,
            float capThickness = 0.08f,
            string customShader = null,
            BlendModeKind customBlend = BlendModeKind.Additive) {
            FxValidate.NonNegative(capHeightOffset, nameof(capHeightOffset), _spec.Name, "MeshArray");
            FxValidate.NonNegative(fallSpeed, nameof(fallSpeed), _spec.Name, "MeshArray");
            FxValidate.Finite(capColor, nameof(capColor), _spec.Name, "MeshArray");
            FxValidate.Positive(capThickness, nameof(capThickness), _spec.Name, "MeshArray");
            if (!Enum.IsDefined(typeof(BlendModeKind), customBlend)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{customBlend}'.", _spec.Name, "MeshArray", nameof(PeakHoldCap));
            }

            _spec.HasPeakHoldCap = true;
            _spec.PeakHoldCapHeightOffset = capHeightOffset;
            _spec.PeakHoldCapFallSpeed = fallSpeed;
            _spec.PeakHoldCapColor = capColor;
            _spec.PeakHoldCapThickness = Mathf.Clamp(capThickness, 0.01f, 0.5f);
            _spec.PeakHoldCapCustomShaderName = string.IsNullOrWhiteSpace(customShader) ? string.Empty : customShader.Trim();
            _spec.PeakHoldCapCustomBlendMode = customBlend;
            return this;
        }

        public MeshArrayBuilder PerItemTargetConverge(
            Vector3 targetPoint,
            float spreadRadius = 0f,
            AnimationCurve travelCurve = null,
            bool alignToFlight = true) {
            FxValidate.Finite(targetPoint, nameof(targetPoint), _spec.Name, "MeshArray");
            FxValidate.NonNegative(spreadRadius, nameof(spreadRadius), _spec.Name, "MeshArray");

            _spec.HasTargetConverge = true;
            _spec.HasBezierConverge = false;
            _spec.MatchBezierLaunchOrientation = false;
            _spec.TargetConvergePoint = targetPoint;
            _spec.TargetConvergeSpreadRadius = spreadRadius;
            _spec.TargetConvergeCurve = travelCurve;
            _spec.TargetConvergeAlignToFlight = alignToFlight;
            return this;
        }

        public MeshArrayBuilder PerItemBezierConverge(
            Vector3 targetPoint,
            float spreadRadius = 0f,
            float arcLateralSpread = 1.8f,
            float arcVerticalLift = 1.6f,
            AnimationCurve travelCurve = null,
            bool alignToFlight = true) {
            FxValidate.Finite(targetPoint, nameof(targetPoint), _spec.Name, "MeshArray");
            FxValidate.NonNegative(spreadRadius, nameof(spreadRadius), _spec.Name, "MeshArray");
            FxValidate.NonNegative(arcLateralSpread, nameof(arcLateralSpread), _spec.Name, "MeshArray");
            FxValidate.Finite(arcVerticalLift, nameof(arcVerticalLift), _spec.Name, "MeshArray");

            _spec.HasTargetConverge = true;
            _spec.HasBezierConverge = true;
            _spec.MatchBezierLaunchOrientation = false;
            _spec.TargetConvergePoint = targetPoint;
            _spec.TargetConvergeSpreadRadius = spreadRadius;
            _spec.BezierArcLateralSpread = arcLateralSpread;
            _spec.BezierArcVerticalLift = arcVerticalLift;
            _spec.TargetConvergeCurve = travelCurve;
            _spec.TargetConvergeAlignToFlight = alignToFlight;
            return this;
        }

        public MeshArrayBuilder MatchBezierLaunchOrientation(
            Vector3 targetPoint,
            float spreadRadius = 0f,
            float arcLateralSpread = 1.8f,
            float arcVerticalLift = 1.6f,
            string syncRngSeedFromTrackName = null) {
            FxValidate.Finite(targetPoint, nameof(targetPoint), _spec.Name, "MeshArray");
            FxValidate.NonNegative(spreadRadius, nameof(spreadRadius), _spec.Name, "MeshArray");
            FxValidate.NonNegative(arcLateralSpread, nameof(arcLateralSpread), _spec.Name, "MeshArray");
            FxValidate.Finite(arcVerticalLift, nameof(arcVerticalLift), _spec.Name, "MeshArray");

            _spec.HasTargetConverge = false;
            _spec.HasBezierConverge = false;
            _spec.MatchBezierLaunchOrientation = true;
            _spec.TargetConvergePoint = targetPoint;
            _spec.TargetConvergeSpreadRadius = spreadRadius;
            _spec.BezierArcLateralSpread = arcLateralSpread;
            _spec.BezierArcVerticalLift = arcVerticalLift;
            if (!string.IsNullOrWhiteSpace(syncRngSeedFromTrackName)) {
                _spec.RngSeedSourceTrackName = syncRngSeedFromTrackName.Trim();
            }

            return this;
        }

        public MeshArrayBuilder SyncRngSeedFrom(string sourceTrackName) {
            FxValidate.NotNullOrWhiteSpace(sourceTrackName, nameof(sourceTrackName), _spec.Name, "MeshArray");
            _spec.RngSeedSourceTrackName = sourceTrackName.Trim();
            return this;
        }

        public MeshArrayBuilder AttachItemRibbonTrail(
            float headWidth = 0.14f,
            float tailWidth = 0.01f,
            float trailFraction = 0.28f,
            PaletteColorRole colorRole = PaletteColorRole.MidBody,
            float hdrMultiplier = 1.35f,
            float alpha = 1.0f) {
            FxValidate.Positive(headWidth, nameof(headWidth), _spec.Name, "MeshArray");
            FxValidate.NonNegative(tailWidth, nameof(tailWidth), _spec.Name, "MeshArray");
            FxValidate.Positive(trailFraction, nameof(trailFraction), _spec.Name, "MeshArray");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "MeshArray");
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "MeshArray");

            _spec.HasItemRibbonTrail = true;
            _spec.ItemRibbonHeadWidth = Mathf.Clamp(headWidth, 0.01f, 2.0f);
            _spec.ItemRibbonTailWidth = Mathf.Clamp(tailWidth, 0f, 1.5f);
            _spec.ItemRibbonTrailFraction = Mathf.Clamp(trailFraction, 0.02f, 1.0f);
            _spec.ItemRibbonColorRole = colorRole;
            _spec.HasItemRibbonExplicitColor = false;
            _spec.ItemRibbonHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.ItemRibbonAlpha = Mathf.Clamp(alpha, 0f, 2.0f);
            return this;
        }

        public MeshArrayBuilder AttachItemRibbonTrail(
            Color color,
            float headWidth = 0.14f,
            float tailWidth = 0.01f,
            float trailFraction = 0.28f,
            float hdrMultiplier = 1.35f,
            float alpha = 1.0f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "MeshArray");
            FxValidate.Positive(headWidth, nameof(headWidth), _spec.Name, "MeshArray");
            FxValidate.NonNegative(tailWidth, nameof(tailWidth), _spec.Name, "MeshArray");
            FxValidate.Positive(trailFraction, nameof(trailFraction), _spec.Name, "MeshArray");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "MeshArray");
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "MeshArray");

            _spec.HasItemRibbonTrail = true;
            _spec.ItemRibbonHeadWidth = Mathf.Clamp(headWidth, 0.01f, 2.0f);
            _spec.ItemRibbonTailWidth = Mathf.Clamp(tailWidth, 0f, 1.5f);
            _spec.ItemRibbonTrailFraction = Mathf.Clamp(trailFraction, 0.02f, 1.0f);
            _spec.HasItemRibbonExplicitColor = true;
            _spec.ItemRibbonExplicitColor = color;
            _spec.ItemRibbonExplicitHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.ItemRibbonHdrMultiplier = _spec.ItemRibbonExplicitHdrMultiplier;
            _spec.ItemRibbonAlpha = Mathf.Clamp(alpha, 0f, 2.0f);
            return this;
        }

        public MeshArrayBuilder ItemRibbonGeometry(RibbonGeometryMode mode, int samplesPerItem = 0) {
            if (!Enum.IsDefined(typeof(RibbonGeometryMode), mode)) {
                throw new FxStudioBuildException($"Unsupported RibbonGeometryMode '{mode}' in ItemRibbonGeometry.", _spec.Name, "MeshArray", nameof(ItemRibbonGeometry));
            }

            FxValidate.NonNegative(samplesPerItem, nameof(samplesPerItem), _spec.Name, "MeshArray");
            _spec.ItemRibbonGeometryMode = mode;
            _spec.ItemRibbonSamplesPerItem = samplesPerItem == 0 ? 0 : Mathf.Clamp(samplesPerItem, 4, 32);
            return this;
        }

        public MeshArrayBuilder ItemRibbonShaderTuning(
            float scrollSpeed = 2.8f,
            float noiseScale = 1.8f,
            float erosion = 0.34f) {
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "MeshArray");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "MeshArray");
            FxValidate.Range(erosion, 0f, 1f, nameof(erosion), _spec.Name, "MeshArray");

            _spec.ItemRibbonScrollSpeed = scrollSpeed;
            _spec.ItemRibbonNoiseScale = Mathf.Max(0.1f, noiseScale);
            _spec.ItemRibbonErosion = erosion;
            return this;
        }

        [Obsolete("unusedCoreSharpness, unusedCoreWidth, unusedEdgeFeather, and unusedDistortion are ignored. Use ItemRibbonShaderTuning(scrollSpeed, noiseScale, erosion) instead.", false)]
        public MeshArrayBuilder ItemRibbonShaderTuning(
            float scrollSpeed,
            float noiseScale,
            float erosion,
            float unusedCoreSharpness,
            float unusedCoreWidth = 0.44f,
            float unusedEdgeFeather = 0.16f,
            float unusedDistortion = 0.06f) {
            return ItemRibbonShaderTuning(scrollSpeed, noiseScale, erosion);
        }

        public MeshArrayBuilder ItemRibbonTailFade(float power) {
            FxValidate.Range(power, 0f, 3f, nameof(power), _spec.Name, "MeshArray");
            _spec.ItemRibbonTailFadePower = power;
            return this;
        }

        public MeshArrayBuilder ItemRibbonCustomShader(
            string customShaderName,
            BlendModeKind blendMode = BlendModeKind.Additive,
            Vector4? customParams = null) {
            FxValidate.NotNullOrWhiteSpace(customShaderName, nameof(customShaderName), _spec.Name, "MeshArray");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}' in ItemRibbonCustomShader.", _spec.Name, "MeshArray", nameof(ItemRibbonCustomShader));
            }

            if (customParams.HasValue) {
                FxValidate.Finite(customParams.Value, nameof(customParams), _spec.Name, "MeshArray");
                _spec.ItemRibbonCustomShaderParams = customParams.Value;
            }

            _spec.ItemRibbonCustomShaderName = customShaderName;
            _spec.ItemRibbonCustomBlendMode = blendMode;
            return this;
        }

        public MeshArrayBuilder OnItemImpact(Action<ArrayItemImpactBuilder> configure) {
            if (configure == null) {
                throw new FxStudioBuildException("MeshArray OnItemImpact configure callback cannot be null.", _spec.Name, "MeshArray", nameof(OnItemImpact));
            }

            _spec.ItemImpact ??= new ArrayItemImpactSpec();
            _spec.ItemImpact.Enabled = true;
            configure(new ArrayItemImpactBuilder(_spec.ItemImpact, _blueprint, _spec.Name));
            return this;
        }

        public MeshArrayBuilder OrientToLayout(
            ArrayOrientationMode mode = ArrayOrientationMode.AlongTangent) {
            if (!Enum.IsDefined(typeof(ArrayOrientationMode), mode)) {
                throw new FxStudioBuildException($"Unsupported ArrayOrientationMode '{mode}'.", _spec.Name, "MeshArray", nameof(OrientToLayout));
            }

            _spec.OrientationMode = mode;
            return this;
        }

        public MeshArrayBuilder FaceTargetPoint(Vector3 point, bool flattenY = true) {
            FxValidate.Finite(point, nameof(point), _spec.Name, "MeshArray");
            _spec.OrientationMode = ArrayOrientationMode.FacePoint;
            _spec.FaceTargetPoint = point;
            _spec.FacePointFlattenY = flattenY;
            return this;
        }

        public MeshArrayBuilder Stagger(float delayPerItem, float durationPerItem = -1f, bool reverseOrder = false) {
            FxValidate.NonNegative(delayPerItem, nameof(delayPerItem), _spec.Name, "MeshArray");
            FxValidate.Finite(durationPerItem, nameof(durationPerItem), _spec.Name, "MeshArray");

            _spec.StaggerDelay = delayPerItem;
            _spec.ItemDuration = durationPerItem > 0f ? Mathf.Max(0.02f, durationPerItem) : 0f;
            _spec.ReverseStagger = reverseOrder;
            return this;
        }

        public MeshArrayBuilder StaggerPower(float power, float totalSpanSeconds = -1f) {
            FxValidate.Finite(power, nameof(power), _spec.Name, "MeshArray");
            if (power <= 0.01f) {
                throw new FxStudioBuildException($"MeshArray StaggerPower power must be > 0.01, got {power}.", _spec.Name, "MeshArray", nameof(StaggerPower));
            }

            FxValidate.Finite(totalSpanSeconds, nameof(totalSpanSeconds), _spec.Name, "MeshArray");

            _spec.StaggerPower = Mathf.Clamp(power, 0.05f, 8f);
            _spec.HasCustomStaggerPower = true;
            _spec.StaggerDistributionCurve = null;
            if (totalSpanSeconds >= 0f) {
                _spec.StaggerTotalSpan = totalSpanSeconds;
            }

            return this;
        }

        public MeshArrayBuilder StaggerCurve(AnimationCurve distributionCurve, float totalSpanSeconds = -1f) {
            if (distributionCurve == null) {
                throw new FxStudioBuildException("MeshArray StaggerCurve distributionCurve cannot be null.", _spec.Name, "MeshArray", nameof(StaggerCurve));
            }

            FxValidate.Finite(totalSpanSeconds, nameof(totalSpanSeconds), _spec.Name, "MeshArray");

            _spec.StaggerDistributionCurve = distributionCurve;
            _spec.HasCustomStaggerPower = false;
            if (totalSpanSeconds >= 0f) {
                _spec.StaggerTotalSpan = totalSpanSeconds;
            }

            return this;
        }

        public MeshArrayBuilder PhaseWave(
            float freq,
            float amp,
            Vector3 axis,
            bool modulateScale = true,
            float spatialCycles = 2f,
            float phaseOffsetRad = 0f) {
            FxValidate.Finite(axis, nameof(axis), _spec.Name, "MeshArray");
            FxValidate.Finite(freq, nameof(freq), _spec.Name, "MeshArray");
            FxValidate.Finite(amp, nameof(amp), _spec.Name, "MeshArray");
            FxValidate.Finite(spatialCycles, nameof(spatialCycles), _spec.Name, "MeshArray");
            FxValidate.Finite(phaseOffsetRad, nameof(phaseOffsetRad), _spec.Name, "MeshArray");

            _spec.HasPhaseWave = true;
            _spec.PhaseWaveFreq = freq;
            _spec.PhaseWaveAmp = amp;
            _spec.PhaseWaveAxis = axis;
            _spec.PhaseWaveModulateScale = modulateScale;
            _spec.PhaseWaveSpatialCycles = spatialCycles;
            _spec.PhaseWaveOffsetRad = phaseOffsetRad;
            return this;
        }

        public MeshArrayBuilder PerItemTransform(
            Vector3 jitterPos,
            Vector3 rotOffset,
            AnimationCurve scaleRampCurve = null) {
            FxValidate.Finite(jitterPos, nameof(jitterPos), _spec.Name, "MeshArray");
            FxValidate.Finite(rotOffset, nameof(rotOffset), _spec.Name, "MeshArray");
            FxValidate.NonNegative(jitterPos.x, "jitterPos.x", _spec.Name, "MeshArray");
            FxValidate.NonNegative(jitterPos.y, "jitterPos.y", _spec.Name, "MeshArray");
            FxValidate.NonNegative(jitterPos.z, "jitterPos.z", _spec.Name, "MeshArray");

            _spec.PerItemJitterPos = jitterPos;
            _spec.PerItemRotationOffset = rotOffset;
            _spec.PerItemScaleRampCurve = scaleRampCurve;
            return this;
        }

        public MeshArrayBuilder PerItemScaleRange(
            float minScale,
            float maxScale,
            int heroEveryN = 0,
            float heroScaleMult = 1.35f) {
            FxValidate.Positive(minScale, nameof(minScale), _spec.Name, "MeshArray");
            FxValidate.Positive(maxScale, nameof(maxScale), _spec.Name, "MeshArray");
            FxValidate.OrderedMinMax(minScale, maxScale, nameof(minScale), nameof(maxScale), _spec.Name, "MeshArray");
            FxValidate.NonNegative(heroEveryN, nameof(heroEveryN), _spec.Name, "MeshArray");
            FxValidate.Positive(heroScaleMult, nameof(heroScaleMult), _spec.Name, "MeshArray");

            _spec.HasPerItemScaleRange = true;
            _spec.PerItemScaleMin = minScale;
            _spec.PerItemScaleMax = maxScale;
            _spec.PerItemHeroEveryN = heroEveryN;
            _spec.PerItemHeroScaleMult = heroScaleMult;
            return this;
        }

        public MeshArrayBuilder PerItemPitchTiltRange(float minDeg, float maxDeg) {
            FxValidate.OrderedMinMax(minDeg, maxDeg, nameof(minDeg), nameof(maxDeg), _spec.Name, "MeshArray");

            _spec.HasPerItemPitchTiltRange = true;
            _spec.PerItemPitchTiltMinDeg = minDeg;
            _spec.PerItemPitchTiltMaxDeg = maxDeg;
            return this;
        }

        public MeshArrayBuilder PerItemRotationStep(Vector3 stepEulerPerItem, Vector3 jitterRot = default) {
            FxValidate.Finite(stepEulerPerItem, nameof(stepEulerPerItem), _spec.Name, "MeshArray");
            FxValidate.Finite(jitterRot, nameof(jitterRot), _spec.Name, "MeshArray");
            FxValidate.NonNegative(jitterRot.x, "jitterRot.x", _spec.Name, "MeshArray");
            FxValidate.NonNegative(jitterRot.y, "jitterRot.y", _spec.Name, "MeshArray");
            FxValidate.NonNegative(jitterRot.z, "jitterRot.z", _spec.Name, "MeshArray");

            _spec.PerItemRotationStep = stepEulerPerItem;
            _spec.PerItemJitterRot = jitterRot;
            return this;
        }

        public MeshArrayBuilder PerItemTravel(
            Vector3 travelDelta,
            AnimationCurve travelCurve = null,
            ArrayTravelSpace space = ArrayTravelSpace.LayoutFrame) {
            FxValidate.Finite(travelDelta, nameof(travelDelta), _spec.Name, "MeshArray");
            if (!Enum.IsDefined(typeof(ArrayTravelSpace), space)) {
                throw new FxStudioBuildException($"Unsupported ArrayTravelSpace '{space}'.", _spec.Name, "MeshArray", nameof(PerItemTravel));
            }

            _spec.PerItemTravelOffset = travelDelta;
            _spec.PerItemTravelCurve = travelCurve;
            _spec.PerItemTravelSpace = space;
            return this;
        }

        public MeshArrayBuilder PerItemColor(Gradient gradient) {
            if (gradient == null) {
                throw new FxStudioBuildException("MeshArray PerItemColor Gradient cannot be null.", _spec.Name, "MeshArray", nameof(PerItemColor));
            }

            _spec.PerItemColorMode = ArrayPerItemColorMode.Gradient;
            _spec.PerItemColorGradient = gradient;
            _spec.PerItemPaletteStops = null;
            return this;
        }

        public MeshArrayBuilder PerItemColor(params PaletteColorRole[] paletteStops) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "MeshArray", nameof(PerItemColor));
            }

            if (paletteStops == null || paletteStops.Length == 0) {
                throw new FxStudioBuildException("MeshArray PerItemColor paletteStops cannot be null or empty.", _spec.Name, "MeshArray", nameof(PerItemColor));
            }

            var copied = new PaletteColorRole[paletteStops.Length];
            for (int i = 0; i < paletteStops.Length; i++) {
                if (!Enum.IsDefined(typeof(PaletteColorRole), paletteStops[i])) {
                    throw new FxStudioBuildException($"Unsupported PaletteColorRole '{paletteStops[i]}'.", _spec.Name, "MeshArray", nameof(PerItemColor));
                }

                copied[i] = paletteStops[i];
            }

            _spec.PerItemColorMode = ArrayPerItemColorMode.PaletteStops;
            _spec.PerItemPaletteStops = copied;
            _spec.PerItemColorGradient = null;
            return this;
        }

        public MeshArrayBuilder PerItemColor(params Color[] colorStops) {
            if (colorStops == null || colorStops.Length == 0) {
                throw new FxStudioBuildException("MeshArray PerItemColor colorStops cannot be null or empty.", _spec.Name, "MeshArray", nameof(PerItemColor));
            }

            var grad = new Gradient();
            int len = Mathf.Min(colorStops.Length, 8);
            var cKeys = new GradientColorKey[len];
            var aKeys = new GradientAlphaKey[len];
            for (int i = 0; i < len; i++) {
                FxValidate.Finite(colorStops[i], $"colorStops[{i}]", _spec.Name, "MeshArray");
                float t = len > 1 ? i / (float)(len - 1) : 0f;
                cKeys[i] = new GradientColorKey(colorStops[i], t);
                aKeys[i] = new GradientAlphaKey(colorStops[i].a, t);
            }

            grad.SetKeys(cKeys, aKeys);
            return PerItemColor(grad);
        }

        public MeshArrayBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "MeshArray");
            _spec.LocalOffset = v;
            return this;
        }

        public MeshArrayBuilder RotationEuler(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(RotationEuler), _spec.Name, "MeshArray");
            _spec.LocalRotationEuler = v;
            return this;
        }

        public MeshArrayBuilder Spin(float degPerSecX, float degPerSecY, float degPerSecZ) {
            var v = new Vector3(degPerSecX, degPerSecY, degPerSecZ);
            FxValidate.Finite(v, nameof(Spin), _spec.Name, "MeshArray");
            _spec.AngularVelocityEuler = v;
            return this;
        }

        public MeshArrayBuilder Scale3D(float x, float y, float z) {
            FxValidate.Positive(x, nameof(x), _spec.Name, "MeshArray");
            FxValidate.Positive(y, nameof(y), _spec.Name, "MeshArray");
            FxValidate.Positive(z, nameof(z), _spec.Name, "MeshArray");
            _spec.BaseScale3D = new Vector3(x, y, z);
            return this;
        }

        public MeshArrayBuilder Scale3DCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.ScaleCurveX = curveX;
            _spec.ScaleCurveY = curveY;
            _spec.ScaleCurveZ = curveZ;
            return this;
        }

        public MeshArrayBuilder RotationEulerCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.RotationCurveX = curveX;
            _spec.RotationCurveY = curveY;
            _spec.RotationCurveZ = curveZ;
            return this;
        }

        public MeshArrayBuilder PivotOffset(Vector3 pivotOffset) {
            FxValidate.Finite(pivotOffset, nameof(pivotOffset), _spec.Name, "MeshArray");
            _spec.PivotOffset = pivotOffset;
            return this;
        }

        public MeshArrayBuilder PivotOffset(float x, float y, float z) {
            return PivotOffset(new Vector3(x, y, z));
        }

        public MeshArrayBuilder ConeTopRatio(float ratio) {
            FxValidate.NonNegative(ratio, nameof(ratio), _spec.Name, "MeshArray");
            _spec.ConeTopRatio = Mathf.Clamp(ratio, 0f, 3.0f);
            return this;
        }

        public MeshArrayBuilder TorusTubeRatio(float ratio) {
            FxValidate.Positive(ratio, nameof(ratio), _spec.Name, "MeshArray");
            _spec.TorusTubeRatio = Mathf.Clamp(ratio, 0.04f, 0.48f);
            return this;
        }

        public MeshArrayBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public MeshArrayBuilder Alpha(float alpha, float hdrMultiplier = 1.15f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "MeshArray");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "MeshArray");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public MeshArrayBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
                _hasCustomAlphaCurve = true;
            }

            return this;
        }

        public MeshArrayBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "MeshArray");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "MeshArray");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public MeshArrayBuilder Looping(bool looping = true) {
            _spec.Looping = looping;
            return this;
        }

        public MeshArrayBuilder HideOnStopEmitting(bool hide = true) {
            _spec.HideOnStopEmitting = hide;
            return this;
        }

        public MeshArrayBuilder SnapToFloor(bool snap = true) {
            _spec.SnapToFloor = snap;
            return this;
        }

        public MeshArrayBuilder AftermathTail(float extraSeconds, bool sinkIntoGround = false) {
            FxValidate.NonNegative(extraSeconds, nameof(extraSeconds), _spec.Name, "MeshArray");
            _spec.AftermathTailDuration = extraSeconds;
            _spec.AftermathSinkIntoGround = sinkIntoGround;
            if (!_hasCustomAlphaCurve && extraSeconds > 0f) {
                _spec.AlphaCurve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.12f, 1f),
                    new Keyframe(1f, 0.85f));
            }

            return this;
        }

        public MeshArrayBuilder AftermathRumble(
            float leadInSeconds,
            float amplitudeXZ = 0.04f,
            float frequencyHz = 48f) {
            FxValidate.NonNegative(leadInSeconds, nameof(leadInSeconds), _spec.Name, "MeshArray");
            FxValidate.NonNegative(amplitudeXZ, nameof(amplitudeXZ), _spec.Name, "MeshArray");
            FxValidate.Positive(frequencyHz, nameof(frequencyHz), _spec.Name, "MeshArray");

            _spec.AftermathRumbleLeadInSeconds = leadInSeconds;
            _spec.AftermathRumbleAmplitudeXZ = amplitudeXZ;
            _spec.AftermathRumbleFrequencyHz = frequencyHz;
            return this;
        }

        public MeshArrayBuilder Shadows(bool cast = true, bool receive = true) {
            _spec.ShadowCasting = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
            _spec.ReceiveShadows = receive;
            return this;
        }

        public MeshArrayBuilder CastShadows(ShadowCastingMode mode = ShadowCastingMode.On) {
            if (!Enum.IsDefined(typeof(ShadowCastingMode), mode)) {
                throw new FxStudioBuildException($"Unsupported ShadowCastingMode '{mode}'.", _spec.Name, "MeshArray", nameof(CastShadows));
            }

            _spec.ShadowCasting = mode;
            return this;
        }

        public MeshArrayBuilder ReceiveShadows(bool enabled = true) {
            _spec.ReceiveShadows = enabled;
            return this;
        }

        public MeshArrayBuilder Fresnel(float power) {
            FxValidate.Positive(power, nameof(power), _spec.Name, "MeshArray");
            _spec.FresnelPower = Mathf.Clamp(power, 0.4f, 6.0f);
            return this;
        }

        public MeshArrayBuilder TwoSided(bool enabled = true) {
            _spec.TwoSided = enabled;
            return this;
        }

        public MeshArrayBuilder ShaderTuning(float scrollU = 0.35f, float scrollV = 1.2f, float noiseScale = 4.0f, float erosion = 0.22f, float depthFade = 0.35f) {
            FxValidate.Finite(scrollU, nameof(scrollU), _spec.Name, "MeshArray");
            FxValidate.Finite(scrollV, nameof(scrollV), _spec.Name, "MeshArray");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "MeshArray");
            FxValidate.Range(erosion, 0f, 1f, nameof(erosion), _spec.Name, "MeshArray");
            FxValidate.NonNegative(depthFade, nameof(depthFade), _spec.Name, "MeshArray");

            _spec.ScrollSpeedU = scrollU;
            _spec.ScrollSpeedV = scrollV;
            _spec.NoiseScale = Mathf.Max(0.2f, noiseScale);
            _spec.ErosionAmount = erosion;
            _spec.DepthFadeDistance = Mathf.Clamp(depthFade, 0f, 2f);
            return this;
        }

        public MeshArrayBuilder Flowmap(float strength, float speed = 1.0f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "MeshArray");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "MeshArray");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public MeshArrayBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "MeshArray");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public MeshArrayBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public MeshArrayBuilder ChargeReactivity(float spinBoost = 0f, float scaleBoost = 0f, float hdrBoost = 0f) {
            FxValidate.Finite(spinBoost, nameof(spinBoost), _spec.Name, "MeshArray");
            FxValidate.Finite(scaleBoost, nameof(scaleBoost), _spec.Name, "MeshArray");
            FxValidate.Finite(hdrBoost, nameof(hdrBoost), _spec.Name, "MeshArray");

            _spec.ChargeSpinBoost = spinBoost;
            _spec.ChargeScaleBoost = Mathf.Clamp(scaleBoost, -0.8f, 4.0f);
            _spec.ChargeHdrBoost = Mathf.Clamp(hdrBoost, -0.8f, 4.0f);
            return this;
        }
    }

    public sealed class ArrayItemImpactBuilder {
        private readonly ArrayItemImpactSpec _spec;
        private readonly FxBlueprint _blueprint;
        private readonly string _trackName;

        internal ArrayItemImpactBuilder(ArrayItemImpactSpec spec, FxBlueprint blueprint = null, string trackName = null) {
            _spec = spec;
            _blueprint = blueprint;
            _trackName = trackName;
        }

        public ArrayItemImpactBuilder AccumulateCharge(float chargePerImpact, float riseSeconds = 0.06f) {
            FxValidate.NonNegative(chargePerImpact, nameof(chargePerImpact), _trackName, "ArrayItemImpact");
            FxValidate.Positive(riseSeconds, nameof(riseSeconds), _trackName, "ArrayItemImpact");
            _spec.ChargePerImpact = Mathf.Clamp01(chargePerImpact);
            _spec.ChargeRiseSeconds = Mathf.Max(0.005f, riseSeconds);
            return this;
        }

        public ArrayItemImpactBuilder SpawnShockwaveRing(
            float radius = 1.4f,
            float duration = 0.36f,
            PaletteColorRole colorRole = PaletteColorRole.AccentCool,
            float hdrMultiplier = 1.4f,
            float alpha = 0.9f,
            string customShader = null,
            BlendModeKind customBlend = BlendModeKind.Additive,
            Vector4? customParams = null) {
            FxValidate.Positive(radius, nameof(radius), _trackName, "ArrayItemImpact");
            FxValidate.Positive(duration, nameof(duration), _trackName, "ArrayItemImpact");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _trackName, "ArrayItemImpact");
            FxValidate.NonNegative(alpha, nameof(alpha), _trackName, "ArrayItemImpact");
            if (!Enum.IsDefined(typeof(BlendModeKind), customBlend)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{customBlend}'.", _trackName, "ArrayItemImpact", nameof(SpawnShockwaveRing));
            }

            if (customParams.HasValue) {
                FxValidate.Finite(customParams.Value, nameof(customParams), _trackName, "ArrayItemImpact");
            }

            _spec.SpawnShockwave = true;
            _spec.ShockwaveRadius = Mathf.Clamp(radius, 0.1f, 20f);
            _spec.ShockwaveDuration = Mathf.Max(0.04f, duration);
            _spec.ShockwaveColorRole = colorRole;
            _spec.HasShockwaveExplicitColor = false;
            _spec.ShockwaveHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.ShockwaveAlpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.ShockwaveCustomShaderName = string.IsNullOrWhiteSpace(customShader) ? string.Empty : customShader.Trim();
            _spec.ShockwaveCustomBlendMode = customBlend;
            _spec.ShockwaveCustomParams = customParams ?? Vector4.zero;
            return this;
        }

        public ArrayItemImpactBuilder SpawnShockwaveRing(
            Color color,
            float radius = 1.4f,
            float duration = 0.36f,
            float hdrMultiplier = 1.4f,
            float alpha = 0.9f,
            string customShader = null,
            BlendModeKind customBlend = BlendModeKind.Additive,
            Vector4? customParams = null) {
            FxValidate.Finite(color, nameof(color), _trackName, "ArrayItemImpact");
            FxValidate.Positive(radius, nameof(radius), _trackName, "ArrayItemImpact");
            FxValidate.Positive(duration, nameof(duration), _trackName, "ArrayItemImpact");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _trackName, "ArrayItemImpact");
            FxValidate.NonNegative(alpha, nameof(alpha), _trackName, "ArrayItemImpact");
            if (!Enum.IsDefined(typeof(BlendModeKind), customBlend)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{customBlend}'.", _trackName, "ArrayItemImpact", nameof(SpawnShockwaveRing));
            }

            if (customParams.HasValue) {
                FxValidate.Finite(customParams.Value, nameof(customParams), _trackName, "ArrayItemImpact");
            }

            _spec.SpawnShockwave = true;
            _spec.ShockwaveRadius = Mathf.Clamp(radius, 0.1f, 20f);
            _spec.ShockwaveDuration = Mathf.Max(0.04f, duration);
            _spec.HasShockwaveExplicitColor = true;
            _spec.ShockwaveExplicitColor = color;
            _spec.ShockwaveExplicitHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.ShockwaveHdrMultiplier = _spec.ShockwaveExplicitHdrMultiplier;
            _spec.ShockwaveAlpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.ShockwaveCustomShaderName = string.IsNullOrWhiteSpace(customShader) ? string.Empty : customShader.Trim();
            _spec.ShockwaveCustomBlendMode = customBlend;
            _spec.ShockwaveCustomParams = customParams ?? Vector4.zero;
            return this;
        }

        public ArrayItemImpactBuilder SpawnImpactSparks(
            int countPerImpact = 16,
            float speedMin = 3.0f,
            float speedMax = 8.0f,
            float lifetimeMin = 0.22f,
            float lifetimeMax = 0.52f,
            float sizeMin = 0.05f,
            float sizeMax = 0.12f,
            float gravity = 1.4f,
            float drag = 2.0f,
            bool floorBounce = true,
            PaletteColorRole colorRole = PaletteColorRole.AccentHot,
            float hdrMultiplier = 1.8f,
            string customShader = null,
            BlendModeKind customBlend = BlendModeKind.Additive) {
            ValidateSparkParams(countPerImpact, speedMin, speedMax, lifetimeMin, lifetimeMax, sizeMin, sizeMax, gravity, drag, hdrMultiplier, customBlend);

            _spec.SpawnSparks = true;
            _spec.SparksPerImpact = Mathf.Clamp(countPerImpact, 1, 64);
            _spec.SparkSpeedMin = Mathf.Max(0.05f, speedMin);
            _spec.SparkSpeedMax = Mathf.Max(_spec.SparkSpeedMin, speedMax);
            _spec.SparkLifetimeMin = Mathf.Max(0.05f, lifetimeMin);
            _spec.SparkLifetimeMax = Mathf.Max(_spec.SparkLifetimeMin, lifetimeMax);
            _spec.SparkSizeMin = Mathf.Max(0.005f, sizeMin);
            _spec.SparkSizeMax = Mathf.Max(_spec.SparkSizeMin, sizeMax);
            _spec.SparkGravity = gravity;
            _spec.SparkDrag = drag;
            _spec.SparkFloorBounce = floorBounce;
            _spec.SparkColorRole = colorRole;
            _spec.HasSparkExplicitColor = false;
            _spec.SparkHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.SparkCustomShaderName = string.IsNullOrWhiteSpace(customShader) ? string.Empty : customShader.Trim();
            _spec.SparkCustomBlendMode = customBlend;
            return this;
        }

        public ArrayItemImpactBuilder SpawnImpactSparks(
            Color color,
            int countPerImpact = 16,
            float speedMin = 3.0f,
            float speedMax = 8.0f,
            float lifetimeMin = 0.22f,
            float lifetimeMax = 0.52f,
            float sizeMin = 0.05f,
            float sizeMax = 0.12f,
            float gravity = 1.4f,
            float drag = 2.0f,
            bool floorBounce = true,
            float hdrMultiplier = 1.8f,
            string customShader = null,
            BlendModeKind customBlend = BlendModeKind.Additive) {
            FxValidate.Finite(color, nameof(color), _trackName, "ArrayItemImpact");
            ValidateSparkParams(countPerImpact, speedMin, speedMax, lifetimeMin, lifetimeMax, sizeMin, sizeMax, gravity, drag, hdrMultiplier, customBlend);

            _spec.SpawnSparks = true;
            _spec.SparksPerImpact = Mathf.Clamp(countPerImpact, 1, 64);
            _spec.SparkSpeedMin = Mathf.Max(0.05f, speedMin);
            _spec.SparkSpeedMax = Mathf.Max(_spec.SparkSpeedMin, speedMax);
            _spec.SparkLifetimeMin = Mathf.Max(0.05f, lifetimeMin);
            _spec.SparkLifetimeMax = Mathf.Max(_spec.SparkLifetimeMin, lifetimeMax);
            _spec.SparkSizeMin = Mathf.Max(0.005f, sizeMin);
            _spec.SparkSizeMax = Mathf.Max(_spec.SparkSizeMin, sizeMax);
            _spec.SparkGravity = gravity;
            _spec.SparkDrag = drag;
            _spec.SparkFloorBounce = floorBounce;
            _spec.HasSparkExplicitColor = true;
            _spec.SparkExplicitColor = color;
            _spec.SparkExplicitHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.SparkHdrMultiplier = _spec.SparkExplicitHdrMultiplier;
            _spec.SparkCustomShaderName = string.IsNullOrWhiteSpace(customShader) ? string.Empty : customShader.Trim();
            _spec.SparkCustomBlendMode = customBlend;
            return this;
        }

        public ArrayItemImpactBuilder PulseLocalLight(
            float peakIntensity = 6.0f,
            float range = 4.5f,
            float duration = 0.16f,
            PaletteColorRole colorRole = PaletteColorRole.AccentHot,
            float heightOffset = 0.35f) {
            FxValidate.NonNegative(peakIntensity, nameof(peakIntensity), _trackName, "ArrayItemImpact");
            FxValidate.Positive(range, nameof(range), _trackName, "ArrayItemImpact");
            FxValidate.Positive(duration, nameof(duration), _trackName, "ArrayItemImpact");
            FxValidate.NonNegative(heightOffset, nameof(heightOffset), _trackName, "ArrayItemImpact");

            _spec.PulseLight = true;
            _spec.LightPeakIntensity = peakIntensity;
            _spec.LightRange = Mathf.Max(0.25f, range);
            _spec.LightDuration = Mathf.Max(0.02f, duration);
            _spec.LightColorRole = colorRole;
            _spec.HasLightExplicitColor = false;
            _spec.LightHeightOffset = Mathf.Max(0.02f, heightOffset);
            return this;
        }

        public ArrayItemImpactBuilder PulseLocalLight(
            Color color,
            float peakIntensity = 6.0f,
            float range = 4.5f,
            float duration = 0.16f,
            float heightOffset = 0.35f) {
            FxValidate.Finite(color, nameof(color), _trackName, "ArrayItemImpact");
            FxValidate.NonNegative(peakIntensity, nameof(peakIntensity), _trackName, "ArrayItemImpact");
            FxValidate.Positive(range, nameof(range), _trackName, "ArrayItemImpact");
            FxValidate.Positive(duration, nameof(duration), _trackName, "ArrayItemImpact");
            FxValidate.NonNegative(heightOffset, nameof(heightOffset), _trackName, "ArrayItemImpact");

            _spec.PulseLight = true;
            _spec.LightPeakIntensity = peakIntensity;
            _spec.LightRange = Mathf.Max(0.25f, range);
            _spec.LightDuration = Mathf.Max(0.02f, duration);
            _spec.HasLightExplicitColor = true;
            _spec.LightExplicitColor = color;
            _spec.LightHeightOffset = Mathf.Max(0.02f, heightOffset);
            return this;
        }

        public ArrayItemImpactBuilder CameraShakeImpulse(float amplitude = 0.045f, float duration = 0.12f) {
            FxValidate.NonNegative(amplitude, nameof(amplitude), _trackName, "ArrayItemImpact");
            FxValidate.Positive(duration, nameof(duration), _trackName, "ArrayItemImpact");
            _spec.CameraShakeAmplitude = Mathf.Clamp01(amplitude);
            _spec.CameraShakeDuration = Mathf.Max(0.02f, duration);
            return this;
        }

        public ArrayItemImpactBuilder BloomImpulse(float intensityBoost = 0.12f, float duration = 0.14f) {
            FxValidate.NonNegative(intensityBoost, nameof(intensityBoost), _trackName, "ArrayItemImpact");
            FxValidate.Positive(duration, nameof(duration), _trackName, "ArrayItemImpact");
            _spec.BloomIntensityBoost = Mathf.Clamp(intensityBoost, 0f, 2.0f);
            _spec.BloomDuration = Mathf.Max(0.02f, duration);
            return this;
        }

        public ArrayItemImpactBuilder AudioCue(FxSfxCategory category = FxSfxCategory.ImpactHit, float volume = 0.4f) {
            if (!Enum.IsDefined(typeof(FxSfxCategory), category)) {
                throw new FxStudioBuildException($"Unsupported FxSfxCategory '{category}'.", _trackName, "ArrayItemImpact", nameof(AudioCue));
            }

            FxValidate.Range(volume, 0f, 1f, nameof(volume), _trackName, "ArrayItemImpact");
            _spec.EmitAudioCue = true;
            _spec.AudioCategory = category;
            _spec.AudioVolume = volume;
            return this;
        }

        public ArrayItemImpactBuilder EmitEventTag(string tag) {
            _spec.EventTag = string.IsNullOrWhiteSpace(tag) ? string.Empty : tag.Trim();
            return this;
        }

        private void ValidateSparkParams(
            int countPerImpact,
            float speedMin,
            float speedMax,
            float lifetimeMin,
            float lifetimeMax,
            float sizeMin,
            float sizeMax,
            float gravity,
            float drag,
            float hdrMultiplier,
            BlendModeKind customBlend) {
            FxValidate.Positive(countPerImpact, nameof(countPerImpact), _trackName, "ArrayItemImpact");
            FxValidate.Positive(speedMin, nameof(speedMin), _trackName, "ArrayItemImpact");
            FxValidate.Positive(speedMax, nameof(speedMax), _trackName, "ArrayItemImpact");
            FxValidate.OrderedMinMax(speedMin, speedMax, nameof(speedMin), nameof(speedMax), _trackName, "ArrayItemImpact");
            FxValidate.Positive(lifetimeMin, nameof(lifetimeMin), _trackName, "ArrayItemImpact");
            FxValidate.Positive(lifetimeMax, nameof(lifetimeMax), _trackName, "ArrayItemImpact");
            FxValidate.OrderedMinMax(lifetimeMin, lifetimeMax, nameof(lifetimeMin), nameof(lifetimeMax), _trackName, "ArrayItemImpact");
            FxValidate.Positive(sizeMin, nameof(sizeMin), _trackName, "ArrayItemImpact");
            FxValidate.Positive(sizeMax, nameof(sizeMax), _trackName, "ArrayItemImpact");
            FxValidate.OrderedMinMax(sizeMin, sizeMax, nameof(sizeMin), nameof(sizeMax), _trackName, "ArrayItemImpact");
            FxValidate.Finite(gravity, nameof(gravity), _trackName, "ArrayItemImpact");
            FxValidate.NonNegative(drag, nameof(drag), _trackName, "ArrayItemImpact");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _trackName, "ArrayItemImpact");
            if (!Enum.IsDefined(typeof(BlendModeKind), customBlend)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{customBlend}'.", _trackName, "ArrayItemImpact", nameof(SpawnImpactSparks));
            }
        }
    }
}
