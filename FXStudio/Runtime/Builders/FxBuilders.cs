using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public sealed class MotionRigBuilder {
        private readonly MotionSpec _spec;

        internal MotionRigBuilder(MotionSpec spec) {
            _spec = spec;
        }

        public MotionRigBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "MotionRig", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public MotionRigBuilder Path(MotionPathKind kind) {
            if (!Enum.IsDefined(typeof(MotionPathKind), kind)) {
                string valid = string.Join(", ", Enum.GetNames(typeof(MotionPathKind)));
                throw new FxStudioBuildException($"Unsupported MotionPathKind '{kind}'. Valid options: {valid}.", _spec.Name, "MotionRig", nameof(Path));
            }

            _spec.PathKind = kind;
            return this;
        }

        public MotionRigBuilder Ray(Vector3 startOffset, Vector3 direction, float distance) {
            FxValidate.Finite(startOffset, nameof(startOffset), _spec.Name, "MotionRig");
            FxValidate.Finite(direction, nameof(direction), _spec.Name, "MotionRig");
            FxValidate.Positive(distance, nameof(distance), _spec.Name, "MotionRig");

            _spec.PathKind = MotionPathKind.ForwardRay;
            _spec.StartOffset = startOffset;
            _spec.Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            _spec.Distance = Mathf.Max(0.01f, distance);
            return this;
        }

        public MotionRigBuilder Orbit(float radius, float angularSpeedRad, float startAngleDegrees = 0f, float heightOffset = 0.95f) {
            FxValidate.Positive(radius, nameof(radius), _spec.Name, "MotionRig");
            FxValidate.Finite(angularSpeedRad, nameof(angularSpeedRad), _spec.Name, "MotionRig");
            FxValidate.Finite(startAngleDegrees, nameof(startAngleDegrees), _spec.Name, "MotionRig");
            FxValidate.Finite(heightOffset, nameof(heightOffset), _spec.Name, "MotionRig");

            _spec.PathKind = MotionPathKind.Orbit;
            _spec.Radius = Mathf.Max(0.05f, radius);
            _spec.AngularSpeed = angularSpeedRad;
            _spec.StartAngleDegrees = startAngleDegrees;
            _spec.StartOffset = new Vector3(0f, heightOffset, 0f);
            return this;
        }

        public MotionRigBuilder OrbitDegPerSec(float radius, float angularSpeedDegPerSec, float startAngleDegrees = 0f, float heightOffset = 0.95f) {
            FxValidate.Finite(angularSpeedDegPerSec, nameof(angularSpeedDegPerSec), _spec.Name, "MotionRig");
            return Orbit(radius, angularSpeedDegPerSec * Mathf.Deg2Rad, startAngleDegrees, heightOffset);
        }

        public MotionRigBuilder ArcSweep(float radius, float arcSpanDegrees, float startAngleDegrees = -75f, float heightOffset = 0.95f) {
            FxValidate.Positive(radius, nameof(radius), _spec.Name, "MotionRig");
            FxValidate.Finite(arcSpanDegrees, nameof(arcSpanDegrees), _spec.Name, "MotionRig");
            FxValidate.Finite(startAngleDegrees, nameof(startAngleDegrees), _spec.Name, "MotionRig");
            FxValidate.Finite(heightOffset, nameof(heightOffset), _spec.Name, "MotionRig");

            _spec.PathKind = MotionPathKind.ArcSweep;
            _spec.Radius = Mathf.Max(0.05f, radius);
            _spec.ArcSpanDegrees = arcSpanDegrees;
            _spec.StartAngleDegrees = startAngleDegrees;
            _spec.StartOffset = new Vector3(0f, heightOffset, 0f);
            return this;
        }

        public MotionRigBuilder Ballistic(Vector3 startOffset, Vector3 direction, float distance, float arcHeight) {
            FxValidate.Finite(startOffset, nameof(startOffset), _spec.Name, "MotionRig");
            FxValidate.Finite(direction, nameof(direction), _spec.Name, "MotionRig");
            FxValidate.Positive(distance, nameof(distance), _spec.Name, "MotionRig");
            FxValidate.Finite(arcHeight, nameof(arcHeight), _spec.Name, "MotionRig");

            _spec.PathKind = MotionPathKind.BallisticArc;
            _spec.StartOffset = startOffset;
            _spec.Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            _spec.Distance = Mathf.Max(0.01f, distance);
            _spec.ArcHeight = arcHeight;
            return this;
        }

        public MotionRigBuilder Helix(Vector3 startOffset, Vector3 direction, float distance, float radius, float turns = 2.0f, float startAngleDegrees = 0f) {
            FxValidate.Finite(startOffset, nameof(startOffset), _spec.Name, "MotionRig");
            FxValidate.Finite(direction, nameof(direction), _spec.Name, "MotionRig");
            FxValidate.Positive(distance, nameof(distance), _spec.Name, "MotionRig");
            FxValidate.Positive(radius, nameof(radius), _spec.Name, "MotionRig");
            FxValidate.Finite(turns, nameof(turns), _spec.Name, "MotionRig");
            FxValidate.Finite(startAngleDegrees, nameof(startAngleDegrees), _spec.Name, "MotionRig");

            _spec.PathKind = MotionPathKind.Helix3D;
            _spec.StartOffset = startOffset;
            _spec.Direction = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            _spec.Distance = Mathf.Max(0.01f, distance);
            _spec.Radius = Mathf.Max(0.01f, radius);
            _spec.HelixTurns = turns;
            _spec.StartAngleDegrees = startAngleDegrees;
            return this;
        }

        public MotionRigBuilder Spline(Vector3[] waypoints, bool closed = false) {
            if (waypoints == null || waypoints.Length < 2) {
                throw new FxStudioBuildException("MotionRig Spline requires at least 2 waypoints.", _spec.Name, "MotionRig", nameof(Spline));
            }

            var copied = new Vector3[waypoints.Length];
            for (int i = 0; i < waypoints.Length; i++) {
                FxValidate.Finite(waypoints[i], $"waypoints[{i}]", _spec.Name, "MotionRig");
                copied[i] = waypoints[i];
            }

            _spec.PathKind = MotionPathKind.Spline;
            _spec.StartOffset = Vector3.zero;
            _spec.SplineWaypoints = copied;
            _spec.SplineClosed = closed;
            return this;
        }

        public MotionRigBuilder Tilt(float tiltDegrees, float rollDegrees = 0f) {
            FxValidate.Finite(tiltDegrees, nameof(tiltDegrees), _spec.Name, "MotionRig");
            FxValidate.Finite(rollDegrees, nameof(rollDegrees), _spec.Name, "MotionRig");
            _spec.LocalRotationEuler = new Vector3(tiltDegrees, 0f, rollDegrees);
            return this;
        }

        public MotionRigBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "MotionRig");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "MotionRig");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public MotionRigBuilder OrientAlongVelocity(bool enabled = true) {
            _spec.OrientAlongVelocity = enabled;
            return this;
        }

        public MotionRigBuilder ProgressCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ProgressCurve = curve;
            }

            return this;
        }

        public MotionRigBuilder SpinCurve(AnimationCurve angleDegreesCurve) {
            _spec.SpinAngleCurve = angleDegreesCurve;
            return this;
        }

        public MotionRigBuilder AngularSpeedCurve(AnimationCurve radPerSecCurve) {
            _spec.AngularSpeedCurve = radPerSecCurve;
            return this;
        }

        public MotionRigBuilder AngularSpeedDegCurve(AnimationCurve degPerSecCurve) {
            _spec.AngularSpeedCurve = ScaleCurveValues(
                degPerSecCurve,
                Mathf.Deg2Rad,
                _spec.Name,
                "MotionRig",
                nameof(degPerSecCurve));
            return this;
        }

        internal static AnimationCurve ScaleCurveValues(
            AnimationCurve source,
            float factor,
            string trackName,
            string trackKind,
            string paramName) {
            if (source == null) {
                return null;
            }

            Keyframe[] srcKeys = source.keys;
            var scaledKeys = new Keyframe[srcKeys.Length];
            for (int i = 0; i < srcKeys.Length; i++) {
                Keyframe k = srcKeys[i];
                FxValidate.Finite(k.time, $"{paramName}[{i}].time", trackName, trackKind);
                FxValidate.Finite(k.value, $"{paramName}[{i}].value", trackName, trackKind);
                scaledKeys[i] = new Keyframe(
                    k.time,
                    k.value * factor,
                    k.inTangent * factor,
                    k.outTangent * factor,
                    k.inWeight,
                    k.outWeight) {
                    weightedMode = k.weightedMode
                };
            }

            return new AnimationCurve(scaledKeys) {
                preWrapMode = source.preWrapMode,
                postWrapMode = source.postWrapMode
            };
        }
    }

    public sealed class GroundDecalBuilder {
        private readonly GroundDecalSpec _spec;
        private readonly FxBlueprint _blueprint;
        private bool _hasCustomAlphaCurve;

        internal GroundDecalBuilder(GroundDecalSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public GroundDecalBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "GroundDecal");
            _spec.ParentMotionName = motionName;
            _spec.SnapToFloor = false;
            return this;
        }

        public GroundDecalBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "GroundDecal", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public GroundDecalBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "GroundDecal");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "GroundDecal", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public GroundDecalBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "GroundDecal");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public GroundDecalBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public GroundDecalBuilder WipeMode(DecalWipeMode mode) {
            if (!Enum.IsDefined(typeof(DecalWipeMode), mode)) {
                throw new FxStudioBuildException($"Unsupported DecalWipeMode '{mode}'.", _spec.Name, "GroundDecal", nameof(WipeMode));
            }

            _spec.WipeMode = mode;
            return this;
        }

        public GroundDecalBuilder ProgressiveWipe(DecalWipeMode mode, AnimationCurve progressCurve = null) {
            WipeMode(mode);
            if (progressCurve != null) {
                _spec.ProgressCurve = progressCurve;
            }

            return this;
        }

        public GroundDecalBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "GroundDecal");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "GroundDecal");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public GroundDecalBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "GroundDecal");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "GroundDecal");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public GroundDecalBuilder WrapUv(UvWrapMode mode) {
            return WrapUv(mode, Vector2.one, Vector2.zero, 0f);
        }

        public GroundDecalBuilder WrapUv(
            UvWrapMode mode,
            Vector2 tiling,
            Vector2 scrollSpeed,
            float swirlOrWarp = 0f) {
            if (!Enum.IsDefined(typeof(UvWrapMode), mode)) {
                throw new FxStudioBuildException($"Unsupported UvWrapMode '{mode}'.", _spec.Name, "GroundDecal", nameof(WrapUv));
            }

            FxValidate.Positive(tiling.x, "tiling.x", _spec.Name, "GroundDecal");
            FxValidate.Positive(tiling.y, "tiling.y", _spec.Name, "GroundDecal");
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "GroundDecal");
            FxValidate.Finite(swirlOrWarp, nameof(swirlOrWarp), _spec.Name, "GroundDecal");

            _spec.UvWrapMode = mode;
            _spec.UvTiling = tiling;
            _spec.UvScrollSpeed = scrollSpeed;
            _spec.UvSwirlOrWarp = swirlOrWarp;
            return this;
        }

        public GroundDecalBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "GroundDecal", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public GroundDecalBuilder Color(Color color, float hdrMultiplier = 1f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "GroundDecal");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "GroundDecal");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public GroundDecalBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "GroundDecal", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "GroundDecal");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public GroundDecalBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "GroundDecal");
            _spec.LocalOffset = v;
            return this;
        }

        public GroundDecalBuilder RotationEuler(float x, float y, float z) {
            return RotationEuler(new Vector3(x, y, z));
        }

        public GroundDecalBuilder RotationEuler(Vector3 euler) {
            FxValidate.Finite(euler, nameof(euler), _spec.Name, "GroundDecal");
            _spec.LocalRotationEuler = euler;
            if (Mathf.Abs(euler.x) > 1e-3f || Mathf.Abs(euler.z) > 1e-3f) {
                _spec.SnapToFloor = false;
            }

            return this;
        }

        public GroundDecalBuilder Spin(float degPerSec) {
            FxValidate.Finite(degPerSec, nameof(degPerSec), _spec.Name, "GroundDecal");
            _spec.SpinDegPerSec = degPerSec;
            return this;
        }

        public GroundDecalBuilder Arc(float startDeg, float sweepDeg, int segments = 64) {
            FxValidate.Finite(startDeg, nameof(startDeg), _spec.Name, "GroundDecal");
            FxValidate.Finite(sweepDeg, nameof(sweepDeg), _spec.Name, "GroundDecal");
            FxValidate.Positive(segments, nameof(segments), _spec.Name, "GroundDecal");

            if (Mathf.Abs(sweepDeg) < 1f) {
                throw new FxStudioBuildException($"GroundDecal Arc sweepDeg magnitude must be >= 1 degree, got {sweepDeg}.", _spec.Name, "GroundDecal", nameof(Arc));
            }

            float sign = sweepDeg < 0f ? -1f : 1f;
            _spec.StartAngleDegrees = startDeg;
            _spec.SweepAngleDegrees = Mathf.Clamp(Mathf.Abs(sweepDeg), 1f, 360f) * sign;
            _spec.ArcSegments = Mathf.Clamp(segments, 6, 96);
            return this;
        }

        public GroundDecalBuilder ArcSweep(float startDeg, float sweepDeg, int segments = 64) {
            return Arc(startDeg, sweepDeg, segments);
        }

        public GroundDecalBuilder Ring(
            Vector3 centerOffset,
            float radius,
            float startDeg,
            float sweepDeg,
            Vector3 localRotation,
            float thickness = 0.08f,
            int segments = 64) {
            FxValidate.Finite(centerOffset, nameof(centerOffset), _spec.Name, "GroundDecal");
            FxValidate.Positive(radius, nameof(radius), _spec.Name, "GroundDecal");

            _spec.LocalOffset = centerOffset;
            _spec.Radius = Mathf.Max(0.05f, radius);
            Arc(startDeg, sweepDeg, segments);
            RotationEuler(localRotation);
            Thickness(thickness);
            if (Mathf.Abs(centerOffset.y) > 1e-3f) {
                _spec.SnapToFloor = false;
            }

            return this;
        }

        public GroundDecalBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "GroundDecal");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public GroundDecalBuilder SnapToFloor(bool snap = true) {
            _spec.SnapToFloor = snap;
            return this;
        }

        public GroundDecalBuilder Radius(float radiusMeters) {
            FxValidate.Positive(radiusMeters, nameof(radiusMeters), _spec.Name, "GroundDecal");
            _spec.Radius = Mathf.Max(0.1f, radiusMeters);
            return this;
        }

        public GroundDecalBuilder Length(float lengthMeters) {
            FxValidate.Positive(lengthMeters, nameof(lengthMeters), _spec.Name, "GroundDecal");
            _spec.Length = Mathf.Max(0.1f, lengthMeters);
            return this;
        }

        public GroundDecalBuilder Thickness(float normalizedThickness) {
            FxValidate.Positive(normalizedThickness, nameof(normalizedThickness), _spec.Name, "GroundDecal");
            _spec.RingThickness = Mathf.Clamp(normalizedThickness, 0.004f, 0.4f);
            return this;
        }

        public GroundDecalBuilder ConeAngle(float degrees) {
            FxValidate.Positive(degrees, nameof(degrees), _spec.Name, "GroundDecal");
            _spec.ConeAngleDegrees = Mathf.Clamp(degrees, 5f, 175f);
            return this;
        }

        public GroundDecalBuilder ElevationBias(float meters) {
            FxValidate.Positive(meters, nameof(meters), _spec.Name, "GroundDecal");
            _spec.ElevationBias = Mathf.Max(0.01f, meters);
            return this;
        }

        public GroundDecalBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "GroundDecal");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "GroundDecal");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public GroundDecalBuilder AftermathTail(float extraSeconds, bool sinkIntoGround = false) {
            FxValidate.NonNegative(extraSeconds, nameof(extraSeconds), _spec.Name, "GroundDecal");
            if (extraSeconds > 0f && sinkIntoGround) {
                throw new FxStudioBuildException(
                    $"[GroundDecal '{_spec.Name}'] AftermathSinkIntoGround cannot be enabled on a ground decal. Fix: pass sinkIntoGround: false to .AftermathTail(...).",
                    _spec.Name,
                    "GroundDecal",
                    nameof(AftermathTail));
            }

            _spec.AftermathTailDuration = extraSeconds;
            _spec.AftermathSinkIntoGround = sinkIntoGround;
            if (!_hasCustomAlphaCurve && extraSeconds > 0f) {
                _spec.AlphaCurve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.1f, 1f),
                    new Keyframe(1f, 0.85f));
            }

            return this;
        }

        public GroundDecalBuilder Alpha(float alpha, float hdrMultiplier = 1f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "GroundDecal");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "GroundDecal");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public GroundDecalBuilder AlphaCutout(float cutoff = 0.15f) {
            FxValidate.Range(cutoff, 0f, 0.95f, nameof(cutoff), _spec.Name, "GroundDecal");
            _spec.AlphaCutoff = cutoff;
            return this;
        }

        public GroundDecalBuilder Softness(float softness) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "GroundDecal");
            _spec.Softness = Mathf.Clamp(softness, 0.004f, 0.5f);
            return this;
        }

        [Obsolete("unusedGlowFalloff is ignored. Use Softness(float softness) instead.", false)]
        public GroundDecalBuilder Softness(float softness, float unusedGlowFalloff) {
            return Softness(softness);
        }

        public GroundDecalBuilder NoiseScale(float noiseScale = 5.0f) {
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "GroundDecal");
            _spec.NoiseScale = Mathf.Max(0.5f, noiseScale);
            return this;
        }

        [Obsolete("unusedDistortAmount is ignored. Use NoiseScale(float noiseScale) instead.", false)]
        public GroundDecalBuilder Noise(float unusedDistortAmount, float noiseScale = 5.0f) {
            return NoiseScale(noiseScale);
        }

        public GroundDecalBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public GroundDecalBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
                _hasCustomAlphaCurve = true;
            }

            return this;
        }

        public GroundDecalBuilder ProgressCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ProgressCurve = curve;
            }

            return this;
        }

        public GroundDecalBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public GroundDecalBuilder ChargeReactivity(float spinBoost = 0f, float scaleBoost = 0f, float hdrBoost = 0f) {
            FxValidate.Finite(spinBoost, nameof(spinBoost), _spec.Name, "GroundDecal");
            FxValidate.Finite(scaleBoost, nameof(scaleBoost), _spec.Name, "GroundDecal");
            FxValidate.Finite(hdrBoost, nameof(hdrBoost), _spec.Name, "GroundDecal");

            _spec.ChargeSpinBoost = spinBoost;
            _spec.ChargeScaleBoost = Mathf.Clamp(scaleBoost, -0.8f, 4.0f);
            _spec.ChargeHdrBoost = Mathf.Clamp(hdrBoost, -0.8f, 4.0f);
            return this;
        }
    }

    public sealed class SlashMeshBuilder {
        private readonly SlashSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal SlashMeshBuilder(SlashSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public SlashMeshBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "SlashArc");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public SlashMeshBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "SlashArc", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public SlashMeshBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "SlashArc");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "SlashArc", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public SlashMeshBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "SlashArc");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public SlashMeshBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public SlashMeshBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "SlashArc");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "SlashArc");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public SlashMeshBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "SlashArc");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "SlashArc");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public SlashMeshBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "SlashArc", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public SlashMeshBuilder Color(Color color, float hdrMultiplier = 1.15f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "SlashArc");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "SlashArc");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public SlashMeshBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "SlashArc", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "SlashArc");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public SlashMeshBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "SlashArc");
            _spec.LocalOffset = v;
            return this;
        }

        public SlashMeshBuilder Radii(float innerRadius, float outerRadius) {
            FxValidate.Positive(innerRadius, nameof(innerRadius), _spec.Name, "SlashArc");
            FxValidate.Positive(outerRadius, nameof(outerRadius), _spec.Name, "SlashArc");
            FxValidate.OrderedMinMax(innerRadius, outerRadius, nameof(innerRadius), nameof(outerRadius), _spec.Name, "SlashArc");

            _spec.InnerRadius = Mathf.Max(0.05f, innerRadius);
            _spec.OuterRadius = Mathf.Max(_spec.InnerRadius + 0.05f, outerRadius);
            return this;
        }

        public SlashMeshBuilder Arc(float arcDegrees, float startAngleDegrees = -70f, int segments = 28) {
            FxValidate.Finite(arcDegrees, nameof(arcDegrees), _spec.Name, "SlashArc");
            FxValidate.Finite(startAngleDegrees, nameof(startAngleDegrees), _spec.Name, "SlashArc");
            FxValidate.Positive(segments, nameof(segments), _spec.Name, "SlashArc");

            float sign = arcDegrees < 0f ? -1f : 1f;
            float absArc = Mathf.Clamp(Mathf.Abs(arcDegrees), 10f, 1080f);
            _spec.ArcDegrees = absArc * sign;
            _spec.StartAngleDegrees = startAngleDegrees;
            int minSegsForArc = absArc > 360f ? Mathf.CeilToInt((absArc / 360f) * 36f) : 6;
            _spec.ArcSegments = Mathf.Clamp(Mathf.Max(segments, minSegsForArc), 6, 192);
            return this;
        }

        public SlashMeshBuilder ArcSweep(float startDeg, float sweepDeg, int segments = 28) {
            return Arc(sweepDeg, startDeg, segments);
        }

        public SlashMeshBuilder FlipSweepDirection(bool flip = true) {
            _spec.FlipSweepDirection = flip;
            return this;
        }

        public SlashMeshBuilder Tilt(float tiltDegrees, float rollDegrees = 0f, float heightOffset = 0.95f) {
            FxValidate.Finite(tiltDegrees, nameof(tiltDegrees), _spec.Name, "SlashArc");
            FxValidate.Finite(rollDegrees, nameof(rollDegrees), _spec.Name, "SlashArc");
            FxValidate.NonNegative(heightOffset, nameof(heightOffset), _spec.Name, "SlashArc");

            _spec.TiltAngleDegrees = tiltDegrees;
            _spec.RollDegrees = rollDegrees;
            _spec.HeightOffset = heightOffset;
            return this;
        }

        public SlashMeshBuilder Height(float heightOffset) {
            FxValidate.NonNegative(heightOffset, nameof(heightOffset), _spec.Name, "SlashArc");
            _spec.HeightOffset = heightOffset;
            return this;
        }

        public SlashMeshBuilder RotationEuler(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(RotationEuler), _spec.Name, "SlashArc");
            _spec.TiltAngleDegrees = x;
            _spec.YawDegrees = y;
            _spec.RollDegrees = z;
            return this;
        }

        public SlashMeshBuilder RotationEuler(Vector3 localRotation) {
            return RotationEuler(localRotation.x, localRotation.y, localRotation.z);
        }

        public SlashMeshBuilder Ring(
            Vector3 centerOffset,
            float radius,
            float startDeg,
            float sweepDeg,
            Vector3 localRotation,
            float width = 0.25f,
            int segments = 32) {
            FxValidate.Finite(centerOffset, nameof(centerOffset), _spec.Name, "SlashArc");
            FxValidate.Positive(radius, nameof(radius), _spec.Name, "SlashArc");
            FxValidate.Positive(width, nameof(width), _spec.Name, "SlashArc");

            float halfW = Mathf.Max(0.02f, width * 0.5f);
            float inner = Mathf.Max(0.02f, radius - halfW);
            float outer = Mathf.Max(inner + 0.02f, radius + halfW);
            _spec.LocalOffset = centerOffset;
            _spec.HeightOffset = 0f;
            _spec.InnerRadius = inner;
            _spec.OuterRadius = outer;
            Arc(sweepDeg, startDeg, segments);
            RotationEuler(localRotation);
            return this;
        }

        public SlashMeshBuilder Yaw(float yawDegrees) {
            FxValidate.Finite(yawDegrees, nameof(yawDegrees), _spec.Name, "SlashArc");
            _spec.YawDegrees = yawDegrees;
            return this;
        }

        public SlashMeshBuilder Timing(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "SlashArc");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "SlashArc");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.03f, duration);
            return this;
        }

        public SlashMeshBuilder ShaderTuning(float scrollSpeed, float erosionAmount = 0.25f, float alpha = 1f, float hdrMultiplier = 1.15f) {
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "SlashArc");
            FxValidate.Range(erosionAmount, 0f, 1f, nameof(erosionAmount), _spec.Name, "SlashArc");
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "SlashArc");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "SlashArc");

            _spec.ScrollSpeed = scrollSpeed;
            _spec.ErosionAmount = erosionAmount;
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.1f, hdrMultiplier);
            return this;
        }

        public SlashMeshBuilder Flowmap(float strength, float speed = 1.0f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "SlashArc");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "SlashArc");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public SlashMeshBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "SlashArc");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public SlashMeshBuilder SweepTrailWidth(float width01) {
            FxValidate.Positive(width01, nameof(width01), _spec.Name, "SlashArc");
            _spec.SweepTrailWidth = Mathf.Clamp(width01, 0.05f, 0.95f);
            return this;
        }

        public SlashMeshBuilder SweepCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.SweepProgressCurve = curve;
            }

            return this;
        }

        public SlashMeshBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
            }

            return this;
        }

        public SlashMeshBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public SlashMeshBuilder WidthCurve(AnimationCurve curve) {
            _spec.WidthCurve = curve;
            return this;
        }

        public SlashMeshBuilder Spin(float degPerSecY) {
            return Spin(0f, degPerSecY, 0f);
        }

        public SlashMeshBuilder Spin(float degPerSecX, float degPerSecY, float degPerSecZ) {
            var v = new Vector3(degPerSecX, degPerSecY, degPerSecZ);
            FxValidate.Finite(v, nameof(Spin), _spec.Name, "SlashArc");
            _spec.AngularVelocityEuler = v;
            return this;
        }

        public SlashMeshBuilder RotationEulerCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.RotationCurveX = curveX;
            _spec.RotationCurveY = curveY;
            _spec.RotationCurveZ = curveZ;
            return this;
        }

        public SlashMeshBuilder SpinCurve(AnimationCurve angleDegreesCurve) {
            _spec.SpinAngleCurveY = angleDegreesCurve;
            return this;
        }

        public SlashMeshBuilder AngularSpeedCurve(AnimationCurve degPerSecCurve) {
            _spec.AngularSpeedCurveY = degPerSecCurve;
            return this;
        }

        public SlashMeshBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }
    }

    public sealed class TrailBuilder {
        private readonly TrailSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal TrailBuilder(TrailSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public TrailBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "Trail");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public TrailBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "Trail", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public TrailBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "Trail");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Trail", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public TrailBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "Trail");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public TrailBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public TrailBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Trail");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Trail");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public TrailBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Trail");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Trail");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public TrailBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Trail", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public TrailBuilder Color(Color color, float hdrMultiplier = 1f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "Trail");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Trail");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public TrailBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Trail", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Trail");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public TrailBuilder Motion(TrailMotionKind kind, float radius, float speed, float heightOffset = 0.9f) {
            if (!Enum.IsDefined(typeof(TrailMotionKind), kind)) {
                throw new FxStudioBuildException($"Unsupported TrailMotionKind '{kind}'.", _spec.Name, "Trail", nameof(Motion));
            }

            FxValidate.Positive(radius, nameof(radius), _spec.Name, "Trail");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "Trail");
            FxValidate.NonNegative(heightOffset, nameof(heightOffset), _spec.Name, "Trail");

            _spec.MotionKind = kind;
            _spec.MotionRadius = Mathf.Max(0.05f, radius);
            _spec.MotionSpeed = speed;
            _spec.HeightOffset = Mathf.Max(0.05f, heightOffset);
            return this;
        }

        public TrailBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "Trail");
            _spec.LocalOffset = v;
            return this;
        }

        public TrailBuilder Tilt(float tiltDegrees, float rollDegrees = 0f) {
            FxValidate.Finite(tiltDegrees, nameof(tiltDegrees), _spec.Name, "Trail");
            FxValidate.Finite(rollDegrees, nameof(rollDegrees), _spec.Name, "Trail");
            _spec.LocalRotationEuler = new Vector3(tiltDegrees, 0f, rollDegrees);
            return this;
        }

        public TrailBuilder Width(float startWidth, float endWidth) {
            FxValidate.Positive(startWidth, nameof(startWidth), _spec.Name, "Trail");
            FxValidate.NonNegative(endWidth, nameof(endWidth), _spec.Name, "Trail");
            _spec.StartWidth = Mathf.Max(0.01f, startWidth);
            _spec.EndWidth = endWidth;
            return this;
        }

        public TrailBuilder TrailTime(float seconds) {
            FxValidate.Positive(seconds, nameof(seconds), _spec.Name, "Trail");
            _spec.TrailTime = Mathf.Max(0.02f, seconds);
            return this;
        }

        public TrailBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "Trail");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "Trail");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            _spec.HasWindow = true;
            return this;
        }

        public TrailBuilder ArcAndDistance(float arcSpanDegrees, float forwardDistance) {
            FxValidate.Finite(arcSpanDegrees, nameof(arcSpanDegrees), _spec.Name, "Trail");
            FxValidate.Positive(forwardDistance, nameof(forwardDistance), _spec.Name, "Trail");
            _spec.ArcSpanDegrees = Mathf.Clamp(arcSpanDegrees, 5f, 360f);
            _spec.ForwardDistance = Mathf.Max(0.1f, forwardDistance);
            return this;
        }

        public TrailBuilder Flowmap(float strength, float speed = 1.0f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "Trail");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "Trail");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public TrailBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "Trail");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public TrailBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public TrailBuilder Alpha(float alpha) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "Trail");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            return this;
        }
    }

    public sealed class LightBuilder {
        private readonly LightSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal LightBuilder(LightSpec spec) : this(spec, null) {
        }

        internal LightBuilder(LightSpec spec, FxBlueprint blueprint) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public LightBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "Light");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public LightBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "Light", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public LightBuilder Color(Color color) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "Light");
            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = 1f;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public LightBuilder ColorRole(PaletteColorRole role) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Light", nameof(ColorRole));
            }

            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            return this;
        }

        public LightBuilder IntensityAndRange(float peakIntensity, float rangeMeters) {
            FxValidate.NonNegative(peakIntensity, nameof(peakIntensity), _spec.Name, "Light");
            FxValidate.Positive(rangeMeters, nameof(rangeMeters), _spec.Name, "Light");
            _spec.PeakIntensity = peakIntensity;
            _spec.Range = Mathf.Max(0.1f, rangeMeters);
            return this;
        }

        public LightBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "Light");
            _spec.LocalOffset = v;
            return this;
        }

        public LightBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "Light");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "Light");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public LightBuilder HideOnStopEmitting(bool hide = true) {
            _spec.HideOnStopEmitting = hide;
            return this;
        }

        public LightBuilder Curve(AnimationCurve intensityCurve) {
            if (intensityCurve != null) {
                _spec.IntensityCurve = intensityCurve;
            }

            return this;
        }

        public LightBuilder ChargeReactivity(float hdrBoost = 0f) {
            FxValidate.Finite(hdrBoost, nameof(hdrBoost), _spec.Name, "Light");
            _spec.ChargeHdrBoost = Mathf.Clamp(hdrBoost, -0.8f, 4.0f);
            return this;
        }

        public LightBuilder Shadows(
            LightShadows mode = LightShadows.Soft,
            float strength = 1f,
            float bias = 0.05f,
            float normalBias = 0.4f) {
            if (!Enum.IsDefined(typeof(LightShadows), mode)) {
                throw new FxStudioBuildException($"Unsupported LightShadows '{mode}'.", _spec.Name, "Light", nameof(Shadows));
            }

            FxValidate.Range(strength, 0f, 1f, nameof(strength), _spec.Name, "Light");
            FxValidate.Range(bias, 0f, 2f, nameof(bias), _spec.Name, "Light");
            FxValidate.Range(normalBias, 0f, 3f, nameof(normalBias), _spec.Name, "Light");

            _spec.ShadowType = mode;
            _spec.ShadowStrength = strength;
            _spec.ShadowBias = bias;
            _spec.ShadowNormalBias = normalBias;
            return this;
        }
    }

    public sealed class ShieldBuilder {
        private readonly ShieldSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal ShieldBuilder(ShieldSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public ShieldBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "Shield");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public ShieldBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "Shield", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public ShieldBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "Shield");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Shield", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public ShieldBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "Shield");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public ShieldBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public ShieldBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Shield", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public ShieldBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Shield");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Shield");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public ShieldBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Shield");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Shield");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public ShieldBuilder WrapUv(UvWrapMode mode) {
            return WrapUv(mode, Vector2.one, Vector2.zero, 0f);
        }

        public ShieldBuilder WrapUv(
            UvWrapMode mode,
            Vector2 tiling,
            Vector2 scrollSpeed,
            float swirlOrWarp = 0f) {
            if (!Enum.IsDefined(typeof(UvWrapMode), mode)) {
                throw new FxStudioBuildException($"Unsupported UvWrapMode '{mode}'.", _spec.Name, "Shield", nameof(WrapUv));
            }

            FxValidate.Positive(tiling.x, "tiling.x", _spec.Name, "Shield");
            FxValidate.Positive(tiling.y, "tiling.y", _spec.Name, "Shield");
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "Shield");
            FxValidate.Finite(swirlOrWarp, nameof(swirlOrWarp), _spec.Name, "Shield");

            _spec.UvWrapMode = mode;
            _spec.UvTiling = tiling;
            _spec.UvScrollSpeed = scrollSpeed;
            _spec.UvSwirlOrWarp = swirlOrWarp;
            return this;
        }

        public ShieldBuilder Color(Color color, float hdrMultiplier = 1f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "Shield");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Shield");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public ShieldBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Shield", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Shield");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public ShieldBuilder Radius(float radiusMeters, float centerHeight = 0.95f) {
            FxValidate.Positive(radiusMeters, nameof(radiusMeters), _spec.Name, "Shield");
            FxValidate.Finite(centerHeight, nameof(centerHeight), _spec.Name, "Shield");
            _spec.Radius = Mathf.Max(0.1f, radiusMeters);
            _spec.LocalOffset = new Vector3(0f, centerHeight, 0f);
            return this;
        }

        public ShieldBuilder Fresnel(float power, float pulseSpeed = 1f, float alpha = 0.9f) {
            FxValidate.Positive(power, nameof(power), _spec.Name, "Shield");
            FxValidate.Finite(pulseSpeed, nameof(pulseSpeed), _spec.Name, "Shield");
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "Shield");

            _spec.FresnelPower = Mathf.Clamp(power, 0.5f, 6f);
            _spec.PulseSpeed = pulseSpeed;
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            return this;
        }

        public ShieldBuilder HideOnStopEmitting(bool hide = true) {
            _spec.HideOnStopEmitting = hide;
            return this;
        }

        public ShieldBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public ShieldBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
            }

            return this;
        }

        public ShieldBuilder AddOuterShell(
            float scaleMul = 1.12f,
            float alphaMul = 0.35f,
            float fresnelPower = 3.5f,
            float extrudeMeters = 0f) {
            BoundMeshShellBuilder.ValidateOuterShellParams(scaleMul, alphaMul, fresnelPower, extrudeMeters);
            _spec.OuterShells ??= new List<OuterShellSpec>(2);
            _spec.OuterShells.Add(new OuterShellSpec {
                ScaleMultiplier = Mathf.Max(0.05f, scaleMul),
                AlphaMultiplier = Mathf.Clamp(alphaMul, 0f, 2f),
                FresnelPower = Mathf.Clamp(fresnelPower, 0.4f, 6f),
                ExtrudeMeters = extrudeMeters
            });
            return this;
        }

        public ShieldBuilder PulseEcho(
            int echoCount = 2,
            float intervalSec = 0.35f,
            float endScaleMul = 1.35f,
            float startAlpha = 0.45f) {
            BoundMeshShellBuilder.ValidatePulseEchoParams(echoCount, intervalSec, endScaleMul, startAlpha);
            _spec.PulseEcho = new PulseEchoSpec {
                EchoCount = Mathf.Clamp(echoCount, 1, 8),
                IntervalSeconds = Mathf.Max(0.02f, intervalSec),
                EndScaleMultiplier = Mathf.Max(1.01f, endScaleMul),
                StartAlpha = Mathf.Clamp(startAlpha, 0f, 2f)
            };
            return this;
        }

        public ShieldBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "Shield");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "Shield");
            _spec.StartTime = startTime;
            _spec.Duration = duration;
            return this;
        }

        public ShieldBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }
    }

    public sealed class BeamBuilder {
        private readonly BeamSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal BeamBuilder(BeamSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public BeamBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "Beam");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public BeamBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "Beam", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public BeamBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "Beam");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Beam", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public BeamBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "Beam");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public BeamBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public BeamBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Beam");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Beam");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public BeamBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Beam");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Beam");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public BeamBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Beam", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public BeamBuilder Color(Color color, float hdrMultiplier = 1.25f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "Beam");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Beam");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public BeamBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1.25f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Beam", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Beam");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public BeamBuilder Geometry(BeamGeometryMode mode, int radialSegments = 6) {
            if (!Enum.IsDefined(typeof(BeamGeometryMode), mode)) {
                throw new FxStudioBuildException($"Unsupported BeamGeometryMode '{mode}'.", _spec.Name, "Beam", nameof(Geometry));
            }

            FxValidate.Positive(radialSegments, nameof(radialSegments), _spec.Name, "Beam");
            _spec.GeometryMode = mode;
            _spec.RadialSegments = Mathf.Clamp(radialSegments, 3, 24);
            return this;
        }

        public BeamBuilder Endpoints(Vector3 startPoint, Vector3 endPoint) {
            FxValidate.Finite(startPoint, nameof(startPoint), _spec.Name, "Beam");
            FxValidate.Finite(endPoint, nameof(endPoint), _spec.Name, "Beam");
            _spec.StartAnchor = BeamAnchorEndpoint.CustomLocal;
            _spec.EndAnchor = BeamAnchorEndpoint.CustomLocal;
            _spec.StartEndpointRef = string.Empty;
            _spec.EndEndpointRef = string.Empty;
            _spec.StartPoint = startPoint;
            _spec.EndPoint = endPoint;
            return this;
        }

        public BeamBuilder Anchors(BeamAnchorEndpoint startAnchor, BeamAnchorEndpoint endAnchor) {
            if (!Enum.IsDefined(typeof(BeamAnchorEndpoint), startAnchor)) {
                throw new FxStudioBuildException($"Unsupported BeamAnchorEndpoint '{startAnchor}'.", _spec.Name, "Beam", nameof(Anchors));
            }

            if (!Enum.IsDefined(typeof(BeamAnchorEndpoint), endAnchor)) {
                throw new FxStudioBuildException($"Unsupported BeamAnchorEndpoint '{endAnchor}'.", _spec.Name, "Beam", nameof(Anchors));
            }

            _spec.StartAnchor = startAnchor;
            _spec.EndAnchor = endAnchor;
            _spec.StartEndpointRef = string.Empty;
            _spec.EndEndpointRef = string.Empty;
            return this;
        }

        public BeamBuilder AttachEndpoints(string motionOrAnchorA, string motionOrAnchorB) {
            FxValidate.NotNullOrWhiteSpace(motionOrAnchorA, nameof(motionOrAnchorA), _spec.Name, "Beam");
            FxValidate.NotNullOrWhiteSpace(motionOrAnchorB, nameof(motionOrAnchorB), _spec.Name, "Beam");

            _spec.StartEndpointRef = motionOrAnchorA.Trim();
            _spec.EndEndpointRef = motionOrAnchorB.Trim();
            return this;
        }

        public BeamBuilder CubicBezier(Vector3 ctrlA, Vector3 ctrlB) {
            FxValidate.Finite(ctrlA, nameof(ctrlA), _spec.Name, "Beam");
            FxValidate.Finite(ctrlB, nameof(ctrlB), _spec.Name, "Beam");
            _spec.UseCubicBezier = true;
            _spec.BezierControlA = ctrlA;
            _spec.BezierControlB = ctrlB;
            return this;
        }

        public BeamBuilder WaveSine(float amp, float freq = 2.0f, float speed = 2.0f) {
            FxValidate.NonNegative(amp, nameof(amp), _spec.Name, "Beam");
            FxValidate.Positive(freq, nameof(freq), _spec.Name, "Beam");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "Beam");

            _spec.WaveSineAmp = amp;
            _spec.WaveSineFreq = Mathf.Max(0.05f, freq);
            _spec.WaveSineSpeed = speed;
            return this;
        }

        public BeamBuilder Segments(int segments, int radialSegments = 6) {
            FxValidate.Positive(segments, nameof(segments), _spec.Name, "Beam");
            FxValidate.Positive(radialSegments, nameof(radialSegments), _spec.Name, "Beam");
            _spec.Segments = Mathf.Clamp(segments, 2, 128);
            _spec.RadialSegments = Mathf.Clamp(radialSegments, 3, 24);
            return this;
        }

        public BeamBuilder Jitter(float radiusMeters, float jaggedness = 0.75f, bool pinEnds = true) {
            FxValidate.NonNegative(radiusMeters, nameof(radiusMeters), _spec.Name, "Beam");
            FxValidate.Finite(jaggedness, nameof(jaggedness), _spec.Name, "Beam");
            _spec.JitterRadius = radiusMeters;
            _spec.Jaggedness = Mathf.Clamp01(jaggedness);
            _spec.PinEnds = pinEnds;
            return this;
        }

        public BeamBuilder Arc(float arcHeightMeters) {
            FxValidate.Finite(arcHeightMeters, nameof(arcHeightMeters), _spec.Name, "Beam");
            _spec.ArcHeight = arcHeightMeters;
            return this;
        }

        public BeamBuilder RadiusCurve(AnimationCurve envelopeCurve) {
            _spec.RadiusEnvelopeCurve = envelopeCurve;
            return this;
        }

        public BeamBuilder Width(float startWidth, float endWidth) {
            FxValidate.Positive(startWidth, nameof(startWidth), _spec.Name, "Beam");
            FxValidate.NonNegative(endWidth, nameof(endWidth), _spec.Name, "Beam");
            _spec.StartWidth = Mathf.Max(0.005f, startWidth);
            _spec.EndWidth = Mathf.Max(0.002f, endWidth);
            return this;
        }

        public BeamBuilder WidthCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.WidthCurve = curve;
            }

            return this;
        }

        public BeamBuilder Flicker(float flickerHz) {
            FxValidate.NonNegative(flickerHz, nameof(flickerHz), _spec.Name, "Beam");
            _spec.FlickerHz = flickerHz;
            return this;
        }

        public BeamBuilder Branches(int count, float lengthRatio = 0.38f, float radiusScale = 0.55f, int segments = 8) {
            FxValidate.NonNegative(count, nameof(count), _spec.Name, "Beam");
            FxValidate.Positive(lengthRatio, nameof(lengthRatio), _spec.Name, "Beam");
            FxValidate.Positive(radiusScale, nameof(radiusScale), _spec.Name, "Beam");
            FxValidate.Positive(segments, nameof(segments), _spec.Name, "Beam");

            _spec.BranchCount = Mathf.Clamp(count, 0, 16);
            _spec.BranchLengthRatio = Mathf.Clamp(lengthRatio, 0.08f, 1.0f);
            _spec.BranchRadiusScale = Mathf.Clamp(radiusScale, 0.1f, 1.5f);
            _spec.BranchSegments = Mathf.Clamp(segments, 2, 64);
            return this;
        }

        public BeamBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "Beam");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "Beam");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public BeamBuilder Looping(bool looping = true) {
            _spec.Looping = looping;
            return this;
        }

        public BeamBuilder Alpha(float alpha, float hdrMultiplier = 1.25f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "Beam");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Beam");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public BeamBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
            }

            return this;
        }

        public BeamBuilder Reveal(AnimationCurve sweepEndCurve, AnimationCurve sweepStartCurve = null, float softness = 0.06f) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "Beam");
            if (sweepEndCurve != null) {
                _spec.SweepProgressCurve = sweepEndCurve;
            }

            if (sweepStartCurve != null) {
                _spec.TailProgressCurve = sweepStartCurve;
            }

            _spec.SweepSoftness = Mathf.Clamp(softness, 0.01f, 0.4f);
            return this;
        }

        public BeamBuilder ScrollAndErosion(float scrollSpeed = 3.5f, float noiseScale = 6.0f, float erosion = 0.12f) {
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "Beam");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "Beam");
            FxValidate.Range(erosion, 0f, 1f, nameof(erosion), _spec.Name, "Beam");

            _spec.ScrollSpeed = scrollSpeed;
            _spec.NoiseScale = Mathf.Max(0.2f, noiseScale);
            _spec.ErosionAmount = erosion;
            return this;
        }

        [Obsolete("unusedCoreSharpness and unusedDistortion are ignored. Use ScrollAndErosion(scrollSpeed, noiseScale, erosion) instead.", false)]
        public BeamBuilder ShaderTuning(float unusedCoreSharpness = 2.0f, float scrollSpeed = 3.5f, float noiseScale = 6.0f, float unusedDistortion = 0.08f, float erosion = 0.12f) {
            return ScrollAndErosion(scrollSpeed, noiseScale, erosion);
        }

        public BeamBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "Beam");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public BeamBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }
    }

    public sealed class Mesh3DBuilder {
        private readonly Mesh3DSpec _spec;
        private readonly FxBlueprint _blueprint;
        private bool _hasCustomAlphaCurve;

        internal Mesh3DBuilder(Mesh3DSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public Mesh3DBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "Mesh3D");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public Mesh3DBuilder AttachToMesh(string parentMeshName) {
            FxValidate.NotNullOrWhiteSpace(parentMeshName, nameof(parentMeshName), _spec.Name, "Mesh3D");
            if (string.Equals(parentMeshName, _spec.Name, StringComparison.Ordinal)) {
                throw new FxStudioBuildException(
                    $"Mesh3D '{_spec.Name}' cannot attach to itself via AttachToMesh().",
                    _spec.Name,
                    "Mesh3D",
                    nameof(AttachToMesh));
            }

            _spec.ParentMeshName = parentMeshName;
            return this;
        }

        public Mesh3DBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "Mesh3D", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public Mesh3DBuilder Billboard(bool enabled = true) {
            _spec.Billboard = enabled;
            return this;
        }

        public Mesh3DBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "Mesh3D");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Mesh3D", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public Mesh3DBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "Mesh3D");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public Mesh3DBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public Mesh3DBuilder DiscRadius(float radiusMeters) {
            FxValidate.Positive(radiusMeters, nameof(radiusMeters), _spec.Name, "Mesh3D");
            float diameter = Mathf.Max(0.05f, radiusMeters) * 2f;
            _spec.BaseScale3D = _spec.Shape == Mesh3DShape.BillboardQuad
                ? new Vector3(diameter, diameter, 1f)
                : new Vector3(diameter, 1f, diameter);
            return this;
        }

        public Mesh3DBuilder CustomMesh3D(string meshName) {
            FxValidate.NotNullOrWhiteSpace(meshName, nameof(meshName), _spec.Name, "Mesh3D");
            _spec.CustomMesh3DName = meshName;
            return this;
        }

        public Mesh3DBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Mesh3D");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Mesh3D");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public Mesh3DBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Mesh3D");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Mesh3D");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public Mesh3DBuilder WrapUv(UvWrapMode mode) {
            return WrapUv(mode, Vector2.one, Vector2.zero, 0f);
        }

        public Mesh3DBuilder WrapUv(
            UvWrapMode mode,
            Vector2 tiling,
            Vector2 scrollSpeed,
            float swirlOrWarp = 0f) {
            if (!Enum.IsDefined(typeof(UvWrapMode), mode)) {
                throw new FxStudioBuildException($"Unsupported UvWrapMode '{mode}'.", _spec.Name, "Mesh3D", nameof(WrapUv));
            }

            FxValidate.Positive(tiling.x, "tiling.x", _spec.Name, "Mesh3D");
            FxValidate.Positive(tiling.y, "tiling.y", _spec.Name, "Mesh3D");
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "Mesh3D");
            FxValidate.Finite(swirlOrWarp, nameof(swirlOrWarp), _spec.Name, "Mesh3D");

            _spec.UvWrapMode = mode;
            _spec.UvTiling = tiling;
            _spec.UvScrollSpeed = scrollSpeed;
            _spec.UvSwirlOrWarp = swirlOrWarp;
            return this;
        }

        public Mesh3DBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Mesh3D", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public Mesh3DBuilder Reveal(
            AnimationCurve sweepEndCurve,
            AnimationCurve sweepStartCurve = null,
            float softness = 0.06f,
            MeshRevealAxis clipAxis = MeshRevealAxis.UvY) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "Mesh3D");
            if (!Enum.IsDefined(typeof(MeshRevealAxis), clipAxis)) {
                throw new FxStudioBuildException($"Unsupported MeshRevealAxis '{clipAxis}'.", _spec.Name, "Mesh3D", nameof(Reveal));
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

        public Mesh3DBuilder Color(Color color, float hdrMultiplier = 1.15f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "Mesh3D");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Mesh3D");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public Mesh3DBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1.15f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Mesh3D", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Mesh3D");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public Mesh3DBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "Mesh3D");
            _spec.LocalOffset = v;
            return this;
        }

        public Mesh3DBuilder RotationEuler(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(RotationEuler), _spec.Name, "Mesh3D");
            _spec.LocalRotationEuler = v;
            return this;
        }

        public Mesh3DBuilder Spin(float degPerSecX, float degPerSecY, float degPerSecZ) {
            var v = new Vector3(degPerSecX, degPerSecY, degPerSecZ);
            FxValidate.Finite(v, nameof(Spin), _spec.Name, "Mesh3D");
            _spec.AngularVelocityEuler = v;
            return this;
        }

        public Mesh3DBuilder SpinCurve(AnimationCurve angleDegreesCurve) {
            _spec.SpinAngleCurveY = angleDegreesCurve;
            return this;
        }

        public Mesh3DBuilder AngularSpeedCurve(AnimationCurve radPerSecCurve) {
            _spec.AngularSpeedCurveY = radPerSecCurve;
            return this;
        }

        public Mesh3DBuilder AngularSpeedDegCurve(AnimationCurve degPerSecCurve) {
            _spec.AngularSpeedCurveY = MotionRigBuilder.ScaleCurveValues(
                degPerSecCurve,
                Mathf.Deg2Rad,
                _spec.Name,
                "Mesh3D",
                nameof(degPerSecCurve));
            return this;
        }

        public Mesh3DBuilder Scale3D(float x, float y, float z) {
            FxValidate.Positive(x, nameof(x), _spec.Name, "Mesh3D");
            FxValidate.Positive(y, nameof(y), _spec.Name, "Mesh3D");
            FxValidate.Positive(z, nameof(z), _spec.Name, "Mesh3D");
            _spec.BaseScale3D = new Vector3(x, y, z);
            return this;
        }

        public Mesh3DBuilder Scale3DCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.ScaleCurveX = curveX;
            _spec.ScaleCurveY = curveY;
            _spec.ScaleCurveZ = curveZ;
            return this;
        }

        public Mesh3DBuilder RotationEulerCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.RotationCurveX = curveX;
            _spec.RotationCurveY = curveY;
            _spec.RotationCurveZ = curveZ;
            return this;
        }

        public Mesh3DBuilder PivotOffset(Vector3 pivotOffset) {
            FxValidate.Finite(pivotOffset, nameof(pivotOffset), _spec.Name, "Mesh3D");
            _spec.PivotOffset = pivotOffset;
            return this;
        }

        public Mesh3DBuilder PivotOffset(float x, float y, float z) {
            return PivotOffset(new Vector3(x, y, z));
        }

        public Mesh3DBuilder ConeTopRatio(float ratio) {
            FxValidate.NonNegative(ratio, nameof(ratio), _spec.Name, "Mesh3D");
            _spec.ConeTopRatio = Mathf.Clamp(ratio, 0f, 3.0f);
            return this;
        }

        public Mesh3DBuilder TorusTubeRatio(float ratio) {
            FxValidate.Positive(ratio, nameof(ratio), _spec.Name, "Mesh3D");
            _spec.TorusTubeRatio = Mathf.Clamp(ratio, 0.04f, 0.48f);
            return this;
        }

        public Mesh3DBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public Mesh3DBuilder Alpha(float alpha, float hdrMultiplier = 1.15f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "Mesh3D");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Mesh3D");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public Mesh3DBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
                _hasCustomAlphaCurve = true;
            }

            return this;
        }

        public Mesh3DBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "Mesh3D");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "Mesh3D");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public Mesh3DBuilder Looping(bool looping = true) {
            _spec.Looping = looping;
            return this;
        }

        public Mesh3DBuilder HideOnStopEmitting(bool hide = true) {
            _spec.HideOnStopEmitting = hide;
            return this;
        }

        public Mesh3DBuilder AftermathTail(float extraSeconds, bool sinkIntoGround = false) {
            FxValidate.NonNegative(extraSeconds, nameof(extraSeconds), _spec.Name, "Mesh3D");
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

        public Mesh3DBuilder AddOuterShell(
            float scaleMul = 1.12f,
            float alphaMul = 0.35f,
            float fresnelPower = 3.5f,
            float extrudeMeters = 0f) {
            BoundMeshShellBuilder.ValidateOuterShellParams(scaleMul, alphaMul, fresnelPower, extrudeMeters);
            _spec.OuterShells ??= new List<OuterShellSpec>(2);
            _spec.OuterShells.Add(new OuterShellSpec {
                ScaleMultiplier = Mathf.Max(0.05f, scaleMul),
                AlphaMultiplier = Mathf.Clamp(alphaMul, 0f, 2f),
                FresnelPower = Mathf.Clamp(fresnelPower, 0.4f, 6f),
                ExtrudeMeters = extrudeMeters
            });
            return this;
        }

        public Mesh3DBuilder PulseEcho(
            int echoCount = 2,
            float intervalSec = 0.35f,
            float endScaleMul = 1.35f,
            float startAlpha = 0.45f) {
            BoundMeshShellBuilder.ValidatePulseEchoParams(echoCount, intervalSec, endScaleMul, startAlpha);
            _spec.PulseEcho = new PulseEchoSpec {
                EchoCount = Mathf.Clamp(echoCount, 1, 8),
                IntervalSeconds = Mathf.Max(0.02f, intervalSec),
                EndScaleMultiplier = Mathf.Max(1.01f, endScaleMul),
                StartAlpha = Mathf.Clamp(startAlpha, 0f, 2f)
            };
            return this;
        }

        public Mesh3DBuilder Fresnel(float power) {
            FxValidate.Positive(power, nameof(power), _spec.Name, "Mesh3D");
            _spec.FresnelPower = Mathf.Clamp(power, 0.4f, 6.0f);
            return this;
        }

        public Mesh3DBuilder TwoSided(bool enabled = true) {
            _spec.TwoSided = enabled;
            return this;
        }

        public Mesh3DBuilder Shadows(bool cast = true, bool receive = true) {
            _spec.ShadowCasting = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
            _spec.ReceiveShadows = receive;
            return this;
        }

        public Mesh3DBuilder CastShadows(ShadowCastingMode mode = ShadowCastingMode.On) {
            if (!Enum.IsDefined(typeof(ShadowCastingMode), mode)) {
                throw new FxStudioBuildException($"Unsupported ShadowCastingMode '{mode}'.", _spec.Name, "Mesh3D", nameof(CastShadows));
            }

            _spec.ShadowCasting = mode;
            return this;
        }

        public Mesh3DBuilder ReceiveShadows(bool enabled = true) {
            _spec.ReceiveShadows = enabled;
            return this;
        }

        public Mesh3DBuilder ShaderTuning(float scrollU = 0.35f, float scrollV = 1.2f, float noiseScale = 4.0f, float erosion = 0.22f, float depthFade = 0.35f) {
            FxValidate.Finite(scrollU, nameof(scrollU), _spec.Name, "Mesh3D");
            FxValidate.Finite(scrollV, nameof(scrollV), _spec.Name, "Mesh3D");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "Mesh3D");
            FxValidate.Range(erosion, 0f, 1f, nameof(erosion), _spec.Name, "Mesh3D");
            FxValidate.NonNegative(depthFade, nameof(depthFade), _spec.Name, "Mesh3D");

            _spec.ScrollSpeedU = scrollU;
            _spec.ScrollSpeedV = scrollV;
            _spec.NoiseScale = Mathf.Max(0.2f, noiseScale);
            _spec.ErosionAmount = erosion;
            _spec.DepthFadeDistance = Mathf.Clamp(depthFade, 0f, 2f);
            return this;
        }

        public Mesh3DBuilder Flowmap(float strength, float speed = 1.0f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "Mesh3D");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "Mesh3D");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public Mesh3DBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "Mesh3D");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public Mesh3DBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public Mesh3DBuilder ChargeReactivity(float spinBoost = 0f, float scaleBoost = 0f, float hdrBoost = 0f) {
            FxValidate.Finite(spinBoost, nameof(spinBoost), _spec.Name, "Mesh3D");
            FxValidate.Finite(scaleBoost, nameof(scaleBoost), _spec.Name, "Mesh3D");
            FxValidate.Finite(hdrBoost, nameof(hdrBoost), _spec.Name, "Mesh3D");

            _spec.ChargeSpinBoost = spinBoost;
            _spec.ChargeScaleBoost = Mathf.Clamp(scaleBoost, -0.8f, 4.0f);
            _spec.ChargeHdrBoost = Mathf.Clamp(hdrBoost, -0.8f, 4.0f);
            return this;
        }
    }

    public sealed class ActCueBuilder {
        private readonly ActCueSpec _spec;

        internal ActCueBuilder(ActCueSpec spec) {
            _spec = spec;
        }

        public ActCueBuilder Timing(float windupDuration, float hitTimestamp, float hitStopDuration, float recoveryDuration) {
            FxValidate.NonNegative(windupDuration, nameof(windupDuration), null, "ActCue");
            FxValidate.NonNegative(hitTimestamp, nameof(hitTimestamp), null, "ActCue");
            FxValidate.NonNegative(hitStopDuration, nameof(hitStopDuration), null, "ActCue");
            FxValidate.NonNegative(recoveryDuration, nameof(recoveryDuration), null, "ActCue");

            _spec.WindupDuration = windupDuration;
            _spec.HitTimestamp = hitTimestamp;
            _spec.HitStopDuration = hitStopDuration;
            _spec.RecoveryDuration = recoveryDuration;
            return this;
        }

        public ActCueBuilder Impulse(float cameraShakeAmp, float knockbackDistance) {
            FxValidate.NonNegative(cameraShakeAmp, nameof(cameraShakeAmp), null, "ActCue");
            FxValidate.NonNegative(knockbackDistance, nameof(knockbackDistance), null, "ActCue");

            _spec.CameraShakeAmp = cameraShakeAmp;
            _spec.KnockbackDistance = knockbackDistance;
            return this;
        }

        public ActCueBuilder AddHit(
            float timestamp,
            float hitStopDuration = 0.025f,
            float cameraShakeAmp = 0.14f,
            float knockbackDistance = 0.35f,
            string label = null) {
            FxValidate.NonNegative(timestamp, nameof(timestamp), null, "ActCue");
            FxValidate.NonNegative(hitStopDuration, nameof(hitStopDuration), null, "ActCue");
            FxValidate.NonNegative(cameraShakeAmp, nameof(cameraShakeAmp), null, "ActCue");
            FxValidate.NonNegative(knockbackDistance, nameof(knockbackDistance), null, "ActCue");

            if (_spec.AdditionalHits == null) {
                _spec.AdditionalHits = new List<ActHitEventSpec>(4);
            }

            if (_spec.AdditionalHits.Count >= 15) {
                throw new FxStudioBuildException("ActCue AddHit supports at most 15 additional hits (16 total hits per cue).", null, "ActCue", nameof(AddHit));
            }

            var entry = new ActHitEventSpec {
                Timestamp = timestamp,
                HitStopDuration = hitStopDuration,
                CameraShakeAmp = cameraShakeAmp,
                KnockbackDistance = knockbackDistance,
                Label = label ?? string.Empty
            };

            _spec.AdditionalHits.Add(entry);
            for (int i = 1; i < _spec.AdditionalHits.Count; i++) {
                ActHitEventSpec key = _spec.AdditionalHits[i];
                int j = i - 1;
                while (j >= 0 && _spec.AdditionalHits[j].Timestamp > key.Timestamp) {
                    _spec.AdditionalHits[j + 1] = _spec.AdditionalHits[j];
                    j--;
                }

                _spec.AdditionalHits[j + 1] = key;
            }

            return this;
        }

        public ActCueBuilder OpticalPunch(Action<OpticalPunchBuilder> configure) {
            if (configure == null) {
                throw new FxStudioBuildException("ActCue OpticalPunch configure callback cannot be null.", null, "ActCue", nameof(OpticalPunch));
            }

            configure(new OpticalPunchBuilder(_spec));
            return this;
        }

        [Obsolete("Use OpticalPunch(Action<OpticalPunchBuilder>) instead.", false)]
        public ActCueBuilder OpticalPunch(
            float chromaticAmp = 0.45f,
            float vignettePulse = 0.25f,
            float exposureFlash = 0.35f,
            float duration = 0.16f,
            float radialSpeedlinesAmp = 0f,
            float invertFlashDuration = 0f,
            float radialBlurAmp = 0f,
            float chromaticSplitAmp = 0f,
            float anamorphicFlareAmp = 0f,
            float slashSplitAngleDeg = 0f,
            float slashSplitOffset = 0f,
            float fovKickDeg = 0f,
            float bloomBoost = 0f,
            float bloomThresholdDrop = 0f) {
            FxValidate.NonNegative(chromaticAmp, nameof(chromaticAmp), null, "ActCue");
            FxValidate.NonNegative(vignettePulse, nameof(vignettePulse), null, "ActCue");
            FxValidate.Finite(exposureFlash, nameof(exposureFlash), null, "ActCue");
            FxValidate.NonNegative(duration, nameof(duration), null, "ActCue");
            FxValidate.NonNegative(radialSpeedlinesAmp, nameof(radialSpeedlinesAmp), null, "ActCue");
            FxValidate.NonNegative(invertFlashDuration, nameof(invertFlashDuration), null, "ActCue");
            FxValidate.NonNegative(radialBlurAmp, nameof(radialBlurAmp), null, "ActCue");
            FxValidate.NonNegative(chromaticSplitAmp, nameof(chromaticSplitAmp), null, "ActCue");
            FxValidate.NonNegative(anamorphicFlareAmp, nameof(anamorphicFlareAmp), null, "ActCue");
            FxValidate.Finite(slashSplitAngleDeg, nameof(slashSplitAngleDeg), null, "ActCue");
            FxValidate.NonNegative(slashSplitOffset, nameof(slashSplitOffset), null, "ActCue");
            FxValidate.Finite(fovKickDeg, nameof(fovKickDeg), null, "ActCue");
            FxValidate.NonNegative(bloomBoost, nameof(bloomBoost), null, "ActCue");
            FxValidate.NonNegative(bloomThresholdDrop, nameof(bloomThresholdDrop), null, "ActCue");

            _spec.OpticalChromaticAmp = Mathf.Clamp01(chromaticAmp);
            _spec.OpticalVignettePulse = Mathf.Clamp01(vignettePulse);
            _spec.OpticalExposureFlash = Mathf.Clamp(exposureFlash, -2f, 3f);
            _spec.OpticalPunchDuration = duration;
            _spec.OpticalRadialSpeedlinesAmp = Mathf.Clamp01(radialSpeedlinesAmp);
            _spec.OpticalInvertFlashDuration = invertFlashDuration;
            _spec.OpticalRadialBlurAmp = Mathf.Clamp01(radialBlurAmp);
            _spec.OpticalChromaticSplitAmp = Mathf.Clamp01(chromaticSplitAmp);
            _spec.OpticalAnamorphicFlareAmp = Mathf.Clamp01(anamorphicFlareAmp);
            _spec.OpticalSlashSplitAngleDeg = slashSplitAngleDeg;
            _spec.OpticalSlashSplitOffset = Mathf.Clamp(slashSplitOffset, 0f, 0.25f);
            _spec.OpticalFovKickDeg = Mathf.Clamp(fovKickDeg, -12f, 12f);
            if (bloomBoost > 0f) {
                _spec.OpticalBloomBoost = Mathf.Clamp(bloomBoost, 0f, 3.0f);
            }

            if (bloomThresholdDrop > 0f) {
                _spec.OpticalBloomThresholdDrop = Mathf.Clamp(bloomThresholdDrop, 0f, 0.75f);
            }

            return this;
        }

        public ActCueBuilder OpticalBloom(float intensityBoost, float thresholdDrop = 0.12f) {
            FxValidate.NonNegative(intensityBoost, nameof(intensityBoost), null, "ActCue");
            FxValidate.Range(thresholdDrop, 0f, 0.75f, nameof(thresholdDrop), null, "ActCue");
            _spec.OpticalBloomBoost = Mathf.Clamp(intensityBoost, 0f, 3.0f);
            _spec.OpticalBloomThresholdDrop = thresholdDrop;
            return this;
        }
    }
}
