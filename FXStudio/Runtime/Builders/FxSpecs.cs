using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public enum EmitterSpawnMode {
        Default = 0,
        AngularSweep = 1,
        ConvergeInward = 2
    }

    public enum EmissionShapeKind {
        Cone = 0,
        Sphere = 1,
        Hemisphere = 2,
        CircleEdge = 3,
        Ring = 4,
        Box = 5,
        TargetMesh = 6
    }

    public enum MotionPathKind {
        ForwardRay = 0,
        Orbit = 1,
        ArcSweep = 2,
        BallisticArc = 3,
        Helix3D = 4,
        Spline = 5
    }

    public enum IsometricAlignMode {
        CameraFacingWithPitchBias = 0,
        HorizontalBillboard = 1,
        VelocityStretched = 2,
        VerticalBillboard = 3,
        Mesh3D = 4,
        Mesh3DAlignedToVelocity = 5
    }

    public enum BlendModeKind {
        Additive = 0,
        AlphaBlend = 1,
        Premultiplied = 2,
        Opaque = 3,
        Multiply = 4
    }

    public enum FxChannelId {
        Charge = 0,
        Heat = 1,
        ImpactPulse = 2,
        Custom = 3
    }

    [Serializable]
    public sealed class FxChannelCurveSpec {
        public FxChannelId Channel;
        public AnimationCurve Curve;
        public float StartTime;
        public float Duration;
        public bool Additive;
    }

    [Serializable]
    public sealed class FxChargeDecaySpec {
        public bool Enabled;
        public float DecayStartTime;
        public float DecayDuration = 0.5f;
        public AnimationCurve DecayCurve;
    }

    [Serializable]
    public sealed class FxBloomTrackSpec {
        public AnimationCurve IntensityBoostCurve;
        public AnimationCurve ThresholdDropCurve;
        public float StartTime;
        public float Duration;
        public float ThresholdDrop;
    }

    [Serializable]
    public sealed class FxUniformBindingSpec {
        public string TrackName;
        public string UniformName;
        public byte Kind;
        public Vector4 Constant;
        public int IntConstant;
        public AnimationCurve Curve;
        public Gradient Gradient;
        public float StartTime;
        public float Duration;
        public float Multiplier = 1f;

        [NonSerialized]
        private int _propertyId;
        [NonSerialized]
        private bool _propertyIdResolved;

        public int PropertyId {
            get {
                if (!_propertyIdResolved) {
                    _propertyId = Shader.PropertyToID(UniformName);
                    _propertyIdResolved = true;
                }

                return _propertyId;
            }
        }
    }

    public enum DecalShape {
        CircleRing = 0,
        FilledDisc = 1,
        ConeSector = 2,
        LineStrip = 3,
        Scorch = 4
    }

    public enum DecalWipeMode {
        None = 0,
        RadialOut = 1,
        LinearForward = 2
    }

    public enum TrailMotionKind {
        Orbit = 0,
        SpiralUp = 1,
        ArcSweep = 2,
        ForwardRay = 3
    }

    public enum ActPreset {
        MeleeStrike = 0,
        CastSpell = 1,
        ProjectileHit = 2,
        GroundSlam = 3,
        AuraLoop = 4,
        SpinSlash = 5
    }

    public enum BeamGeometryMode {
        VolumetricTube = 0,
        CrossedRibbon = 1
    }

    public enum BeamAnchorEndpoint {
        CustomLocal = 0,
        CasterCenter = 1,
        CasterWeaponTip = 2,
        TargetFeet = 3,
        TargetCenter = 4
    }

    public enum Mesh3DShape {
        Sphere = 0,
        Hemisphere = 1,
        Cylinder = 2,
        Cone = 3,
        Torus = 4,
        GeodesicSphere = 6,
        PlanarDisc = 7,
        BillboardQuad = 8
    }

    public enum UvWrapMode {
        UvRepeat = 0,
        TriplanarLocal = 1,
        PolarSwirl = 2,
        FlowDistorted = 3
    }

    public enum MeshRevealAxis {
        UvY = 0,
        UvX = 1,
        LocalY = 2,
        LocalZ = 3
    }

    public static class FxCurves {
        public static AnimationCurve EaseOut(float startVal = 0.15f, float endVal = 1f) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.EaseOut parameters must be finite.");
            }

            float delta = endVal - startVal;
            float t0 = 2.4f * delta;
            float t1 = 0.35f * delta;
            return new AnimationCurve(
                new Keyframe(0f, startVal, t0, t0) { weightedMode = WeightedMode.None },
                new Keyframe(0.55f, Mathf.Lerp(startVal, endVal, 0.88f), t1, t1) { weightedMode = WeightedMode.None },
                new Keyframe(1f, endVal, 0f, 0f) { weightedMode = WeightedMode.None });
        }

        public static AnimationCurve EaseInOut(float startVal = 0f, float endVal = 1f) {
            return AnimationCurve.EaseInOut(0f, startVal, 1f, endVal);
        }

        private static readonly Comparison<Keyframe> KeyframeTimeComparison =
            (a, b) => a.time.CompareTo(b.time);

        public static AnimationCurve Monotone(params Keyframe[] keys) {
            if (keys == null || keys.Length == 0) {
                throw new FxStudioBuildException("FxCurves.Monotone requires at least one Keyframe.");
            }

            int n = keys.Length;
            var sorted = new Keyframe[n];
            for (int i = 0; i < n; i++) {
                Keyframe k = keys[i];
                if (float.IsNaN(k.time) || float.IsInfinity(k.time) ||
                    float.IsNaN(k.value) || float.IsInfinity(k.value)) {
                    throw new FxStudioBuildException($"FxCurves.Monotone keyframe[{i}] must have finite time and value.");
                }

                sorted[i] = k;
            }

            if (n > 1) {
                Array.Sort(sorted, KeyframeTimeComparison);
            }

            if (n == 1) {
                sorted[0].inTangent = 0f;
                sorted[0].outTangent = 0f;
                sorted[0].weightedMode = WeightedMode.None;
                return new AnimationCurve(sorted);
            }

            var dt = new float[n - 1];
            var delta = new float[n - 1];
            for (int i = 0; i < n - 1; i++) {
                float h = sorted[i + 1].time - sorted[i].time;
                dt[i] = h;
                delta[i] = h > 1e-6f ? (sorted[i + 1].value - sorted[i].value) / h : 0f;
            }

            var m = new float[n];
            m[0] = delta[0];
            m[n - 1] = delta[n - 2];

            for (int i = 1; i < n - 1; i++) {
                if (delta[i - 1] * delta[i] <= 0f) {
                    m[i] = 0f;
                } else {
                    float w1 = 2f * dt[i] + dt[i - 1];
                    float w2 = dt[i] + 2f * dt[i - 1];
                    m[i] = (w1 + w2) / (w1 / delta[i - 1] + w2 / delta[i]);
                }
            }

            for (int i = 0; i < n - 1; i++) {
                float d = delta[i];
                if (Mathf.Abs(d) <= 1e-6f) {
                    m[i] = 0f;
                    m[i + 1] = 0f;
                    continue;
                }

                float alpha = m[i] / d;
                float beta = m[i + 1] / d;
                if (alpha < 0f) {
                    m[i] = 0f;
                    alpha = 0f;
                }

                if (beta < 0f) {
                    m[i + 1] = 0f;
                    beta = 0f;
                }

                float rSq = alpha * alpha + beta * beta;
                if (rSq > 9f) {
                    float tau = 3f / Mathf.Sqrt(rSq);
                    m[i] = tau * alpha * d;
                    m[i + 1] = tau * beta * d;
                }
            }

            for (int i = 0; i < n; i++) {
                sorted[i].inTangent = m[i];
                sorted[i].outTangent = m[i];
                sorted[i].weightedMode = WeightedMode.None;
            }

            return new AnimationCurve(sorted);
        }

        public static AnimationCurve ClampedSmooth(params (float time, float value)[] keys) {
            if (keys == null || keys.Length == 0) {
                throw new FxStudioBuildException("FxCurves.ClampedSmooth requires at least one key.");
            }

            var keyframes = new Keyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++) {
                keyframes[i] = new Keyframe(keys[i].time, keys[i].value);
            }

            return Monotone(keyframes);
        }

        public static AnimationCurve EaseOutExpo(float startVal = 0f, float endVal = 1f) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.EaseOutExpo parameters must be finite.");
            }

            float[] knots = { 0f, 0.04f, 0.10f, 0.20f, 0.35f, 0.55f, 0.78f, 1.0f };
            float denom = 1f - Mathf.Pow(2f, -10f);
            float kLn2 = 10f * Mathf.Log(2f);
            float delta = endVal - startVal;
            var keys = new Keyframe[knots.Length];

            for (int i = 0; i < knots.Length; i++) {
                float t = knots[i];
                float p = Mathf.Pow(2f, -10f * t);
                float val = i == 0 ? startVal : (i == knots.Length - 1 ? endVal : startVal + delta * ((1f - p) / denom));
                float deriv = (kLn2 * p / denom) * delta;
                keys[i] = new Keyframe(t, val, deriv, deriv) {
                    weightedMode = WeightedMode.None
                };
            }

            return new AnimationCurve(keys);
        }

        public static AnimationCurve EaseOutQuint(float startVal = 0f, float endVal = 1f) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.EaseOutQuint parameters must be finite.");
            }

            float[] knots = { 0f, 0.08f, 0.18f, 0.32f, 0.50f, 0.72f, 1.0f };
            float delta = endVal - startVal;
            var keys = new Keyframe[knots.Length];

            for (int i = 0; i < knots.Length; i++) {
                float t = knots[i];
                float omt = 1f - t;
                float omt4 = omt * omt * omt * omt;
                float val = i == 0 ? startVal : (i == knots.Length - 1 ? endVal : startVal + delta * (1f - omt4 * omt));
                float deriv = 5f * omt4 * delta;
                keys[i] = new Keyframe(t, val, deriv, deriv) {
                    weightedMode = WeightedMode.None
                };
            }

            return new AnimationCurve(keys);
        }

        public static AnimationCurve EaseInCubic(float startVal = 0f, float endVal = 1f, int steps = 10) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.EaseInCubic parameters must be finite.");
            }

            int n = Mathf.Max(2, steps);
            float delta = endVal - startVal;
            var keys = new Keyframe[n];

            for (int i = 0; i < n; i++) {
                float t = i / (float)(n - 1);
                float val = i == 0 ? startVal : (i == n - 1 ? endVal : startVal + delta * (t * t * t));
                float deriv = 3f * t * t * delta;
                keys[i] = new Keyframe(t, val, deriv, deriv) {
                    weightedMode = WeightedMode.None
                };
            }

            return new AnimationCurve(keys);
        }

        public static AnimationCurve EaseOutCubic(float startVal = 0f, float endVal = 1f, int steps = 10) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.EaseOutCubic parameters must be finite.");
            }

            int n = Mathf.Max(2, steps);
            float delta = endVal - startVal;
            var keys = new Keyframe[n];

            for (int i = 0; i < n; i++) {
                float t = i / (float)(n - 1);
                float omt = 1f - t;
                float val = i == 0 ? startVal : (i == n - 1 ? endVal : startVal + delta * (1f - omt * omt * omt));
                float deriv = 3f * omt * omt * delta;
                keys[i] = new Keyframe(t, val, deriv, deriv) {
                    weightedMode = WeightedMode.None
                };
            }

            return new AnimationCurve(keys);
        }

        public static AnimationCurve EaseOutQuart(float startVal = 0f, float endVal = 1f, int steps = 10) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.EaseOutQuart parameters must be finite.");
            }

            int n = Mathf.Max(2, steps);
            float delta = endVal - startVal;
            var keys = new Keyframe[n];

            for (int i = 0; i < n; i++) {
                float t = i / (float)(n - 1);
                float omt = 1f - t;
                float omt3 = omt * omt * omt;
                float val = i == 0 ? startVal : (i == n - 1 ? endVal : startVal + delta * (1f - omt3 * omt));
                float deriv = 4f * omt3 * delta;
                keys[i] = new Keyframe(t, val, deriv, deriv) {
                    weightedMode = WeightedMode.None
                };
            }

            return new AnimationCurve(keys);
        }

        public static AnimationCurve EaseOutBack(
            float startVal = 0f,
            float endVal = 1f,
            float overshoot = 1.70158f,
            int steps = 12) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal) ||
                float.IsNaN(overshoot) || float.IsInfinity(overshoot)) {
                throw new FxStudioBuildException("FxCurves.EaseOutBack parameters must be finite.");
            }

            int n = Mathf.Max(2, steps);
            float c1 = overshoot;
            float c3 = c1 + 1f;
            float delta = endVal - startVal;
            var keys = new Keyframe[n];

            for (int i = 0; i < n; i++) {
                float t = i / (float)(n - 1);
                float p = t - 1f;
                float p2 = p * p;
                float eased = 1f + c3 * (p2 * p) + c1 * p2;
                float val = i == 0 ? startVal : (i == n - 1 ? endVal : startVal + delta * eased);
                float deriv = (3f * c3 * p2 + 2f * c1 * p) * delta;
                keys[i] = new Keyframe(t, val, deriv, deriv) {
                    weightedMode = WeightedMode.None
                };
            }

            return new AnimationCurve(keys);
        }

        public static AnimationCurve LinearOut(float startVal = 0f, float endVal = 1f) {
            if (float.IsNaN(startVal) || float.IsInfinity(startVal) ||
                float.IsNaN(endVal) || float.IsInfinity(endVal)) {
                throw new FxStudioBuildException("FxCurves.LinearOut parameters must be finite.");
            }

            float slope = endVal - startVal;
            return new AnimationCurve(
                new Keyframe(0f, startVal, slope, slope) { weightedMode = WeightedMode.None },
                new Keyframe(1f, endVal, slope, slope) { weightedMode = WeightedMode.None });
        }
    }

    [Serializable]
    public sealed class MotionSpec {
        public string Name;
        public FxTrackSocket Socket;
        public MotionPathKind PathKind;
        public Vector3 StartOffset;
        public Vector3 Direction;
        public float Distance;
        public float Radius;
        public float ArcHeight;
        public float HelixTurns;
        public float StartAngleDegrees;
        public float ArcSpanDegrees;
        public float AngularSpeed;
        public Vector3 LocalRotationEuler;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public bool OrientAlongVelocity;
        public AnimationCurve ProgressCurve;
        public AnimationCurve SpinAngleCurve;
        public AnimationCurve AngularSpeedCurve;
        public Vector3[] SplineWaypoints;
        public bool SplineClosed;

        public static MotionSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("MotionRig name cannot be null or empty.");
            }

            return new MotionSpec {
                Name = name,
                Socket = FxTrackSocket.DefaultRoot,
                PathKind = MotionPathKind.ForwardRay,
                StartOffset = new Vector3(0f, 0.95f, 0f),
                Direction = Vector3.forward,
                Distance = 5.0f,
                Radius = 1.5f,
                ArcHeight = 1.2f,
                HelixTurns = 2.0f,
                StartAngleDegrees = -75f,
                ArcSpanDegrees = 150f,
                AngularSpeed = Mathf.PI * 2f,
                LocalRotationEuler = Vector3.zero,
                StartTime = 0f,
                Duration = Mathf.Max(0.05f, meta.Duration),
                Looping = meta.IsLooping,
                OrientAlongVelocity = true,
                ProgressCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f),
                SplineWaypoints = null,
                SplineClosed = false
            };
        }

        public static float IntegrateCurveNormalized(AnimationCurve curve, float norm01, int steps = 24) {
            if (curve == null) {
                return 0f;
            }

            float target = Mathf.Clamp01(norm01);
            if (target <= 1e-6f) {
                return 0f;
            }

            int n = steps > 1 ? steps : 1;
            float h = target / n;
            float sum = 0.5f * (curve.Evaluate(0f) + curve.Evaluate(target));
            for (int i = 1; i < n; i++) {
                sum += curve.Evaluate(i * h);
            }

            return sum * h;
        }

        public static Vector3 EvaluatePosition(
            MotionPathKind kind,
            Vector3 startOffset,
            Vector3 direction,
            float distance,
            float radius,
            float arcHeight,
            float startAngleDeg,
            float arcSpanDeg,
            float angularSpeed,
            Vector3 localEuler,
            float startTime,
            float duration,
            bool looping,
            AnimationCurve progressCurve,
            float elapsedSeconds,
            float scale,
            float defaultDuration,
            out Vector3 tangentDir,
            float helixTurns = 2.0f,
            Vector3[] splineWaypoints = null,
            bool splineClosed = false,
            AnimationCurve spinAngleCurve = null,
            AnimationCurve angularSpeedCurve = null) {
            float safeDur = Mathf.Max(0.01f, duration > 0f ? duration : defaultDuration);
            float localTime = elapsedSeconds - startTime;
            float clampedLocal = Mathf.Max(0f, localTime);
            float norm;

            if (looping) {
                norm = localTime <= 0f ? 0f : Mathf.Repeat(localTime, safeDur) / safeDur;
            } else if (localTime <= 0f) {
                norm = 0f;
            } else if (localTime >= safeDur) {
                norm = 1f;
            } else {
                norm = localTime / safeDur;
            }

            float curved = progressCurve != null ? Mathf.Clamp01(progressCurve.Evaluate(norm)) : norm;
            Vector3 dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward;
            Quaternion tiltRot = localEuler.sqrMagnitude > 1e-6f ? Quaternion.Euler(localEuler) : Quaternion.identity;

            switch (kind) {
                case MotionPathKind.ForwardRay: {
                    Vector3 relDir = tiltRot * dir;
                    tangentDir = relDir;
                    return (startOffset + relDir * (distance * curved)) * scale;
                }
                case MotionPathKind.Orbit: {
                    float orbitTime = looping ? clampedLocal : Mathf.Clamp(localTime, 0f, safeDur);
                    float angle = orbitTime * angularSpeed + startAngleDeg * Mathf.Deg2Rad;
                    if (spinAngleCurve != null) {
                        angle += spinAngleCurve.Evaluate(norm) * Mathf.Deg2Rad;
                    }

                    if (angularSpeedCurve != null) {
                        float extraRad = IntegrateCurveNormalized(angularSpeedCurve, norm) * safeDur;
                        if (looping && orbitTime > safeDur) {
                            int fullLoops = Mathf.FloorToInt(orbitTime / safeDur);
                            if (fullLoops > 0) {
                                extraRad += fullLoops * IntegrateCurveNormalized(angularSpeedCurve, 1f) * safeDur;
                            }
                        }

                        angle += extraRad;
                    }

                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    Vector3 rel = tiltRot * new Vector3(cos * radius, 0f, sin * radius);
                    float omega = angularSpeed + (angularSpeedCurve != null ? angularSpeedCurve.Evaluate(norm) : 0f);
                    if (Mathf.Abs(omega) <= 1e-6f && spinAngleCurve != null) {
                        float n0 = Mathf.Max(0f, norm - 0.002f);
                        float n1 = Mathf.Min(1f, norm + 0.002f);
                        float dn = n1 - n0;
                        if (dn > 1e-6f) {
                            omega = ((spinAngleCurve.Evaluate(n1) - spinAngleCurve.Evaluate(n0)) * Mathf.Deg2Rad) / (dn * safeDur);
                        }
                    }

                    Vector3 rawTan = Mathf.Abs(omega) > 1e-6f
                        ? new Vector3(-sin * omega, 0f, cos * omega)
                        : new Vector3(-sin, 0f, cos);
                    tangentDir = rawTan.sqrMagnitude > 1e-6f ? (tiltRot * rawTan.normalized) : (tiltRot * dir);
                    return (startOffset + rel) * scale;
                }
                case MotionPathKind.ArcSweep: {
                    float deg = startAngleDeg + arcSpanDeg * curved;
                    float rad = deg * Mathf.Deg2Rad;
                    float sin = Mathf.Sin(rad);
                    float cos = Mathf.Cos(rad);
                    Vector3 rel = tiltRot * new Vector3(sin * radius, 0f, cos * radius);
                    float sign = arcSpanDeg >= 0f ? 1f : -1f;
                    Vector3 rawTan = new Vector3(cos * sign, 0f, -sin * sign);
                    tangentDir = tiltRot * rawTan.normalized;
                    return (startOffset + rel) * scale;
                }
                case MotionPathKind.BallisticArc: {
                    float yArc = 4f * arcHeight * curved * (1f - curved);
                    float dy = 4f * arcHeight * (1f - 2f * curved);
                    Vector3 relPos = dir * (distance * curved) + Vector3.up * yArc;
                    Vector3 tan = dir * distance + Vector3.up * dy;
                    Vector3 tiltedPos = tiltRot * relPos;
                    Vector3 tiltedTan = tiltRot * tan;
                    tangentDir = tiltedTan.sqrMagnitude > 1e-6f ? tiltedTan.normalized : (tiltRot * dir);
                    return (startOffset + tiltedPos) * scale;
                }
                case MotionPathKind.Helix3D: {
                    Vector3 upRef = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.985f ? Vector3.forward : Vector3.up;
                    Vector3 rightAxis = Vector3.Cross(upRef, dir).normalized;
                    Vector3 upAxis = Vector3.Cross(dir, rightAxis);

                    float totalRad = helixTurns * Mathf.PI * 2f;
                    float angle = startAngleDeg * Mathf.Deg2Rad + totalRad * curved;
                    float envelope = Mathf.Sin(curved * Mathf.PI);
                    float activeR = radius * envelope;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);

                    Vector3 helixOffset = (rightAxis * cos + upAxis * sin) * activeR;
                    Vector3 relPos = dir * (distance * curved) + helixOffset;

                    float dEnvelope = Mathf.PI * Mathf.Cos(curved * Mathf.PI);
                    Vector3 radialDeriv = (rightAxis * cos + upAxis * sin) * (radius * dEnvelope)
                                        + (-rightAxis * sin + upAxis * cos) * (activeR * totalRad);
                    Vector3 spiralTan = dir * distance + radialDeriv;
                    Vector3 tiltedPos = tiltRot * relPos;
                    Vector3 tiltedTan = tiltRot * spiralTan;
                    tangentDir = tiltedTan.sqrMagnitude > 1e-6f ? tiltedTan.normalized : (tiltRot * dir);
                    return (startOffset + tiltedPos) * scale;
                }
                case MotionPathKind.Spline: {
                    Vector3 splinePos = EvaluateCatmullRom(
                        splineWaypoints,
                        splineClosed,
                        curved,
                        dir,
                        out Vector3 splineTan);
                    Vector3 relPos = tiltRot * splinePos;
                    tangentDir = splineTan.sqrMagnitude > 1e-6f ? (tiltRot * splineTan.normalized) : (tiltRot * dir);
                    return (startOffset + relPos) * scale;
                }
                default:
                    throw new FxStudioBuildException($"Unsupported MotionPathKind '{kind}'.");
            }
        }

        public static Vector3 EvaluateVelocity(
            MotionPathKind kind,
            Vector3 startOffset,
            Vector3 direction,
            float distance,
            float radius,
            float arcHeight,
            float startAngleDeg,
            float arcSpanDeg,
            float angularSpeed,
            Vector3 localEuler,
            float startTime,
            float duration,
            bool looping,
            AnimationCurve progressCurve,
            float elapsedSeconds,
            float scale,
            float defaultDuration,
            float helixTurns = 2.0f,
            Vector3[] splineWaypoints = null,
            bool splineClosed = false,
            AnimationCurve spinAngleCurve = null,
            AnimationCurve angularSpeedCurve = null) {
            float safeDur = Mathf.Max(0.01f, duration > 0f ? duration : defaultDuration);
            float localTime = elapsedSeconds - startTime;
            if (localTime < 0f || (!looping && localTime > safeDur)) {
                return Vector3.zero;
            }

            if (kind == MotionPathKind.Orbit && spinAngleCurve == null) {
                Quaternion tiltRot = localEuler.sqrMagnitude > 1e-6f ? Quaternion.Euler(localEuler) : Quaternion.identity;
                float orbitTime = looping ? localTime : Mathf.Clamp(localTime, 0f, safeDur);
                float norm = looping
                    ? Mathf.Repeat(orbitTime, safeDur) / safeDur
                    : Mathf.Clamp01(orbitTime / safeDur);
                float angle = orbitTime * angularSpeed + startAngleDeg * Mathf.Deg2Rad;
                if (angularSpeedCurve != null) {
                    float extraRad = IntegrateCurveNormalized(angularSpeedCurve, norm) * safeDur;
                    if (looping && orbitTime > safeDur) {
                        int fullLoops = Mathf.FloorToInt(orbitTime / safeDur);
                        if (fullLoops > 0) {
                            extraRad += fullLoops * IntegrateCurveNormalized(angularSpeedCurve, 1f) * safeDur;
                        }
                    }

                    angle += extraRad;
                }

                float omega = angularSpeed + (angularSpeedCurve != null ? angularSpeedCurve.Evaluate(norm) : 0f);
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                return (tiltRot * new Vector3(-sin * omega * radius, 0f, cos * omega * radius)) * scale;
            }

            const float h = 0.002f;
            float t0;
            float t1;
            if (looping) {
                float localEval = Mathf.Repeat(localTime, safeDur);
                t0 = startTime + Mathf.Max(0f, localEval - h);
                t1 = startTime + Mathf.Min(safeDur - 1e-5f, localEval + h);
            } else {
                t0 = Mathf.Max(startTime, elapsedSeconds - h);
                t1 = Mathf.Min(startTime + safeDur, elapsedSeconds + h);
            }

            float dt = t1 - t0;
            if (dt <= 1e-6f) {
                return Vector3.zero;
            }

            Vector3 p0 = EvaluatePosition(
                kind, startOffset, direction, distance, radius, arcHeight, startAngleDeg, arcSpanDeg,
                angularSpeed, localEuler, startTime, duration, looping, progressCurve,
                t0, scale, defaultDuration, out _, helixTurns, splineWaypoints, splineClosed, spinAngleCurve, angularSpeedCurve);
            Vector3 p1 = EvaluatePosition(
                kind, startOffset, direction, distance, radius, arcHeight, startAngleDeg, arcSpanDeg,
                angularSpeed, localEuler, startTime, duration, looping, progressCurve,
                t1, scale, defaultDuration, out _, helixTurns, splineWaypoints, splineClosed, spinAngleCurve, angularSpeedCurve);
            return (p1 - p0) / dt;
        }

        public static Vector3 EvaluateCatmullRom(
            Vector3[] waypoints,
            bool closed,
            float u01,
            Vector3 fallbackDir,
            out Vector3 tangent) {
            if (waypoints == null || waypoints.Length == 0) {
                tangent = fallbackDir;
                return Vector3.zero;
            }

            if (waypoints.Length == 1) {
                tangent = fallbackDir;
                return waypoints[0];
            }

            int n = waypoints.Length;
            int segCount = closed ? n : (n - 1);
            float scaledU = Mathf.Clamp01(u01) * segCount;
            int segIdx = Mathf.Min(segCount - 1, Mathf.FloorToInt(scaledU));
            float t = scaledU - segIdx;

            Vector3 p1 = waypoints[segIdx];
            Vector3 p2 = closed ? waypoints[(segIdx + 1) % n] : waypoints[segIdx + 1];
            Vector3 p0;
            Vector3 p3;

            if (closed) {
                p0 = waypoints[(segIdx - 1 + n) % n];
                p3 = waypoints[(segIdx + 2) % n];
            } else {
                p0 = segIdx > 0 ? waypoints[segIdx - 1] : (2f * p1 - p2);
                p3 = segIdx + 2 < n ? waypoints[segIdx + 2] : (2f * p2 - p1);
            }

            float t2 = t * t;
            float t3 = t2 * t;

            Vector3 c0 = 2f * p1;
            Vector3 c1 = -p0 + p2;
            Vector3 c2 = 2f * p0 - 5f * p1 + 4f * p2 - p3;
            Vector3 c3 = -p0 + 3f * p1 - 3f * p2 + p3;

            Vector3 pos = 0.5f * (c0 + c1 * t + c2 * t2 + c3 * t3);
            Vector3 deriv = 0.5f * (c1 + (2f * t) * c2 + (3f * t2) * c3);
            if (deriv.sqrMagnitude < 1e-6f) {
                Vector3 chord = p2 - p1;
                tangent = chord.sqrMagnitude > 1e-6f ? chord.normalized : fallbackDir;
            } else {
                tangent = deriv.normalized;
            }

            return pos;
        }
    }

    [Serializable]
    public struct EmitterBurstSpec {
        public int Count;
        public float Time;
    }

    [Serializable]
    public sealed class EmitterSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public EmitterSpawnMode SpawnMode;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public IsometricAlignMode AlignMode;
        public Mesh3DShape ParticleMeshShape;
        public string CustomMesh3DName;
        public bool TwoSided;
        public BlendModeKind BlendMode;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public string CollisionSubEmitterName;
        public string DeathSubEmitterName;

        public int BurstCount;
        public float BurstTime;
        public bool HasExplicitBursts;
        public List<EmitterBurstSpec> Bursts;
        public float RateOverTime;
        public float StartDelay;
        public float Duration;
        public bool Looping;

        public Vector2 LifetimeRange;
        public Vector2 SpeedRange;
        public Vector2 SizeRange;
        public float EndSizeScale;
        public bool HasEndSizeScale;
        public AnimationCurve SizeOverLifeCurve;
        public bool HasExplicitSizeCurve;
        public Gradient ColorOverLifeGradient;
        public Gradient MultiColorGradient;
        public bool UseTemperatureRamp;

        public EmissionShapeKind EmissionShape;
        public float EmissionRadius;
        public float ConeAngleDegrees;
        public float ShapeRadiusThickness;
        public Vector3 ShapeBoxSize;

        public float SweepStartAngleDeg;
        public float SweepAngleDeg;
        public float SweepSpeedDegPerSec;
        public float RadialBias;
        public float TangentSwirl;
        public float SpiralStep;
        public float ConvergeMinRadius;
        public float ConvergeMaxRadius;
        public bool ConvergeSpherical;

        public float GravityModifier;
        public float Drag;
        public float TurbulenceStrength;
        public float TurbulenceFrequency;

        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public Vector2 StartRotationDegRange;
        public Vector2 AngularVelocityDegRange;
        public float StretchVelocityScale;
        public float StretchLengthScale;
        public bool HasExplicitStretch;
        public float ElevationBias;
        public float AlphaScale;
        public float HdrMultiplier;
        public float Softness;
        public float DepthFadeDistance;
        public float NoiseScale;
        public float ScrollSpeed;
        public float ErosionAmount;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public float AlphaCutoff;

        public bool AllowSubGround;
        public bool FloorBounce;
        public float BounceFactor;
        public float DampenFactor;
        public float AngularDampenFactor = 0.65f;
        public float FloorRadiusScale = 0.35f;
        public ShadowCastingMode ShadowCasting = ShadowCastingMode.Off;
        public bool ReceiveShadows;
        public bool OrbitEnabled;
        public float OrbitVelocityY;
        public float OrbitVelocityX;
        public float OrbitVelocityZ;
        public float RadialVelocity;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float ChargeOrbitBoost;
        public float ChargeHdrBoost;
        public float InheritMotionVelocityFactor;
        public int MaxParticles;

        public static EmitterSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Emitter name cannot be null or empty.");
            }

            return new EmitterSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                SpawnMode = EmitterSpawnMode.Default,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                AlignMode = IsometricAlignMode.CameraFacingWithPitchBias,
                ParticleMeshShape = Mesh3DShape.Sphere,
                CustomMesh3DName = string.Empty,
                TwoSided = true,
                BlendMode = BlendModeKind.Additive,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1f,
                HasExplicitColorRole = false,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                CollisionSubEmitterName = string.Empty,
                DeathSubEmitterName = string.Empty,
                BurstCount = 0,
                BurstTime = 0f,
                HasExplicitBursts = false,
                Bursts = null,
                RateOverTime = 0f,
                StartDelay = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                LifetimeRange = new Vector2(0.5f, 0.5f),
                SpeedRange = new Vector2(1f, 1f),
                SizeRange = new Vector2(0.25f, 0.25f),
                EndSizeScale = 1f,
                HasEndSizeScale = false,
                SizeOverLifeCurve = null,
                HasExplicitSizeCurve = false,
                ColorOverLifeGradient = null,
                MultiColorGradient = null,
                UseTemperatureRamp = false,
                EmissionShape = EmissionShapeKind.Sphere,
                EmissionRadius = 0.1f,
                ConeAngleDegrees = 25f,
                ShapeRadiusThickness = 1f,
                ShapeBoxSize = Vector3.one,
                SweepStartAngleDeg = 0f,
                SweepAngleDeg = 360f,
                SweepSpeedDegPerSec = 0f,
                RadialBias = 0f,
                TangentSwirl = 0f,
                SpiralStep = 0f,
                ConvergeMinRadius = 0.25f,
                ConvergeMaxRadius = 1.5f,
                ConvergeSpherical = false,
                GravityModifier = 0f,
                Drag = 0f,
                TurbulenceStrength = 0f,
                TurbulenceFrequency = 1.5f,
                LocalOffset = Vector3.zero,
                LocalRotationEuler = Vector3.zero,
                StartRotationDegRange = Vector2.zero,
                AngularVelocityDegRange = Vector2.zero,
                StretchVelocityScale = 0f,
                StretchLengthScale = 1f,
                HasExplicitStretch = false,
                ElevationBias = 0f,
                AlphaScale = 1f,
                HdrMultiplier = 1f,
                Softness = 1.4f,
                DepthFadeDistance = 0.25f,
                NoiseScale = 4.0f,
                ScrollSpeed = 1.0f,
                ErosionAmount = 0f,
                FlowStrength = 0f,
                FlowSpeed = 1.0f,
                DarkCoreContrast = 0f,
                AlphaCutoff = 0f,
                AllowSubGround = false,
                FloorBounce = false,
                BounceFactor = 0.35f,
                DampenFactor = 0.25f,
                AngularDampenFactor = 0.65f,
                FloorRadiusScale = 0.35f,
                ShadowCasting = ShadowCastingMode.Off,
                ReceiveShadows = false,
                OrbitEnabled = false,
                OrbitVelocityY = 0f,
                OrbitVelocityX = 0f,
                OrbitVelocityZ = 0f,
                RadialVelocity = 0f,
                ChargeOrbitBoost = 0f,
                ChargeHdrBoost = 0f,
                InheritMotionVelocityFactor = 0f,
                MaxParticles = 64
            };
        }

        public void CollectResolvedBursts(List<EmitterBurstSpec> dest) {
            if (dest == null) {
                throw new FxStudioBuildException("CollectResolvedBursts dest cannot be null.");
            }

            dest.Clear();
            if (HasExplicitBursts) {
                if (Bursts != null) {
                    for (int i = 0; i < Bursts.Count; i++) {
                        EmitterBurstSpec b = Bursts[i];
                        if (b.Count > 0) {
                            dest.Add(new EmitterBurstSpec {
                                Count = b.Count,
                                Time = Mathf.Max(0f, b.Time)
                            });
                        }
                    }
                }
            } else if (BurstCount > 0) {
                dest.Add(new EmitterBurstSpec {
                    Count = BurstCount,
                    Time = Mathf.Max(0f, BurstTime)
                });
            }

            for (int i = 1; i < dest.Count; i++) {
                EmitterBurstSpec key = dest[i];
                int j = i - 1;
                while (j >= 0 && dest[j].Time > key.Time) {
                    dest[j + 1] = dest[j];
                    j--;
                }

                dest[j + 1] = key;
            }
        }

        public EmitterBurstSpec[] BuildSortedBurstArray() {
            var temp = new List<EmitterBurstSpec>(4);
            CollectResolvedBursts(temp);
            return temp.Count > 0 ? temp.ToArray() : Array.Empty<EmitterBurstSpec>();
        }

        public float GetEarliestBurstTime(out bool hasBurst) {
            if (HasExplicitBursts) {
                bool found = false;
                float earliest = float.MaxValue;
                if (Bursts != null) {
                    for (int i = 0; i < Bursts.Count; i++) {
                        EmitterBurstSpec b = Bursts[i];
                        if (b.Count <= 0) {
                            continue;
                        }

                        float t = Mathf.Max(0f, b.Time);
                        if (!found || t < earliest) {
                            earliest = t;
                            found = true;
                        }
                    }
                }

                hasBurst = found;
                return found ? earliest : 0f;
            }

            if (BurstCount > 0) {
                hasBurst = true;
                return Mathf.Max(0f, BurstTime);
            }

            hasBurst = false;
            return 0f;
        }
    }

    [Serializable]
    public sealed class GroundDecalSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public DecalShape Shape;
        public DecalWipeMode WipeMode;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public float SpinDegPerSec;
        public float Radius;
        public float Length;
        public float RingThickness;
        public float ConeAngleDegrees;
        public float StartAngleDegrees;
        public float SweepAngleDegrees;
        public int ArcSegments;
        public float ElevationBias;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float Alpha;
        public float HdrMultiplier;
        public float Softness;
        public float NoiseScale;
        public float DarkCoreContrast;
        public float AlphaCutoff;
        public bool SnapToFloor;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float ChargeSpinBoost;
        public float ChargeScaleBoost;
        public float ChargeHdrBoost;
        public AnimationCurve ScaleCurve;
        public AnimationCurve AlphaCurve;
        public AnimationCurve ProgressCurve;

        public static GroundDecalSpec CreateDefault(string name, DecalShape shape, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("GroundDecal name cannot be null or empty.");
            }

            return new GroundDecalSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                Shape = shape,
                WipeMode = DecalWipeMode.None,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                UvWrapMode = UvWrapMode.UvRepeat,
                UvTiling = Vector2.one,
                UvScrollSpeed = Vector2.zero,
                UvSwirlOrWarp = 0f,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.AlphaBlend,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.GroundTint,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1f,
                HasExplicitColorRole = false,
                LocalOffset = Vector3.zero,
                LocalRotationEuler = Vector3.zero,
                SpinDegPerSec = 0f,
                Radius = 2.5f,
                Length = 4.0f,
                RingThickness = 0.08f,
                ConeAngleDegrees = 60f,
                StartAngleDegrees = 0f,
                SweepAngleDegrees = 360f,
                ArcSegments = 64,
                ElevationBias = 0.02f,
                StartTime = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                AftermathTailDuration = 0f,
                AftermathSinkIntoGround = false,
                Alpha = 1f,
                HdrMultiplier = 1f,
                Softness = 0.08f,
                NoiseScale = 5.0f,
                DarkCoreContrast = 0f,
                SnapToFloor = true,
                ScaleCurve = AnimationCurve.Constant(0f, 1f, 1f),
                AlphaCurve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.1f, 1f),
                    new Keyframe(0.8f, 0.85f),
                    new Keyframe(1f, 0f)),
                ProgressCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            };
        }
    }

    [Serializable]
    public sealed class SlashSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public Vector3 LocalOffset;
        public float InnerRadius;
        public float OuterRadius;
        public float ArcDegrees;
        public float StartAngleDegrees;
        public bool FlipSweepDirection;
        public float TiltAngleDegrees;
        public float YawDegrees;
        public float RollDegrees;
        public Vector3 AngularVelocityEuler;
        public float HeightOffset;
        public int ArcSegments;
        public float StartTime;
        public float Duration;
        public float ScrollSpeed;
        public float ErosionAmount;
        public float SweepTrailWidth;
        public float SweepSoftness;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float Alpha;
        public float HdrMultiplier;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve AlphaCurve;
        public AnimationCurve ScaleCurve;
        public AnimationCurve WidthCurve;
        public AnimationCurve RotationCurveX;
        public AnimationCurve RotationCurveY;
        public AnimationCurve RotationCurveZ;
        public AnimationCurve SpinAngleCurveY;
        public AnimationCurve AngularSpeedCurveY;

        public static SlashSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("SlashArc name cannot be null or empty.");
            }

            return new SlashSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.15f,
                HasExplicitColorRole = false,
                LocalOffset = Vector3.zero,
                InnerRadius = 1.0f,
                OuterRadius = 2.4f,
                ArcDegrees = 140f,
                StartAngleDegrees = -70f,
                FlipSweepDirection = false,
                TiltAngleDegrees = 12f,
                YawDegrees = 0f,
                RollDegrees = 0f,
                AngularVelocityEuler = Vector3.zero,
                HeightOffset = 0.95f,
                ArcSegments = 28,
                StartTime = 0f,
                Duration = Mathf.Min(0.35f, meta.Duration),
                ScrollSpeed = 1.8f,
                ErosionAmount = 0.25f,
                SweepTrailWidth = 0.55f,
                SweepSoftness = 0.12f,
                FlowStrength = 0f,
                FlowSpeed = 1.0f,
                DarkCoreContrast = 0f,
                Alpha = 1f,
                HdrMultiplier = 1.15f,
                SweepProgressCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f),
                AlphaCurve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.15f, 1f),
                    new Keyframe(0.75f, 0.85f),
                    new Keyframe(1f, 0f)),
                ScaleCurve = AnimationCurve.Constant(0f, 1f, 1f),
                WidthCurve = null,
                RotationCurveX = null,
                RotationCurveY = null,
                RotationCurveZ = null
            };
        }
    }

    [Serializable]
    public sealed class TrailSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public TrailMotionKind MotionKind;
        public float TrailTime;
        public float StartWidth;
        public float EndWidth;
        public float MotionRadius;
        public float MotionSpeed;
        public float HeightOffset;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public float ArcSpanDegrees;
        public float ForwardDistance;
        public int DeterministicSampleCount;
        public float StartTime;
        public float Duration;
        public bool HasWindow;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float Alpha;
        public float HdrMultiplier;

        public static TrailSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Trail name cannot be null or empty.");
            }

            return new TrailSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1f,
                HasExplicitColorRole = false,
                MotionKind = TrailMotionKind.ForwardRay,
                TrailTime = Mathf.Min(0.28f, meta.Duration * 0.6f),
                StartWidth = 0.32f,
                EndWidth = 0.02f,
                MotionRadius = 1.5f,
                MotionSpeed = 12f,
                HeightOffset = 0.9f,
                LocalOffset = Vector3.zero,
                LocalRotationEuler = Vector3.zero,
                ArcSpanDegrees = 160f,
                ForwardDistance = 6.0f,
                DeterministicSampleCount = 24,
                StartTime = 0f,
                Duration = 0f,
                HasWindow = false,
                FlowStrength = 0f,
                FlowSpeed = 1.0f,
                DarkCoreContrast = 0f,
                Alpha = 1f,
                HdrMultiplier = 1f
            };
        }
    }

    [Serializable]
    public sealed class LightSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public float PeakIntensity;
        public float Range;
        public Vector3 LocalOffset;
        public float StartTime;
        public float Duration;
        public bool HideOnStopEmitting;
        public float ChargeHdrBoost;
        public LightShadows ShadowType = LightShadows.None;
        public float ShadowStrength = 1f;
        public float ShadowBias = 0.05f;
        public float ShadowNormalBias = 0.4f;
        public AnimationCurve IntensityCurve;

        public static LightSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Light name cannot be null or empty.");
            }

            return new LightSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                ColorRole = PaletteColorRole.LightColor,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1f,
                HasExplicitColorRole = false,
                PeakIntensity = 6.0f,
                Range = 6.5f,
                LocalOffset = new Vector3(0f, 1.1f, 0f),
                StartTime = 0f,
                Duration = meta.Duration,
                HideOnStopEmitting = false,
                ShadowType = LightShadows.None,
                ShadowStrength = 1f,
                ShadowBias = 0.05f,
                ShadowNormalBias = 0.4f,
                IntensityCurve = new AnimationCurve(
                    new Keyframe(0f, 0.2f),
                    new Keyframe(0.1f, 1f),
                    new Keyframe(0.6f, 0.35f),
                    new Keyframe(1f, 0f))
            };
        }
    }

    [Serializable]
    public sealed class ShieldSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public float Radius;
        public Vector3 LocalOffset;
        public float FresnelPower;
        public float PulseSpeed;
        public float ContactRimWidth;
        public float Alpha;
        public float HdrMultiplier;
        public float StartTime;
        public float Duration;
        public bool HideOnStopEmitting;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public AnimationCurve ScaleCurve;
        public AnimationCurve AlphaCurve;
        public List<OuterShellSpec> OuterShells;
        public PulseEchoSpec PulseEcho;

        public static ShieldSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Shield name cannot be null or empty.");
            }

            return new ShieldSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1f,
                HasExplicitColorRole = false,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                UvWrapMode = UvWrapMode.UvRepeat,
                UvTiling = Vector2.one,
                UvScrollSpeed = Vector2.zero,
                UvSwirlOrWarp = 0f,
                Radius = 1.15f,
                LocalOffset = new Vector3(0f, 0.95f, 0f),
                FresnelPower = 2.4f,
                PulseSpeed = 1.0f,
                ContactRimWidth = 0.45f,
                Alpha = 0.9f,
                HdrMultiplier = 1f,
                StartTime = 0f,
                Duration = 0f,
                HideOnStopEmitting = false,
                ScaleCurve = AnimationCurve.Constant(0f, 1f, 1f),
                AlphaCurve = AnimationCurve.Constant(0f, 1f, 1f),
                OuterShells = new List<OuterShellSpec>(2),
                PulseEcho = null
            };
        }
    }

    [Serializable]
    public sealed class BeamSpec {
        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public BeamGeometryMode GeometryMode;
        public BeamAnchorEndpoint StartAnchor;
        public BeamAnchorEndpoint EndAnchor;
        public string StartEndpointRef;
        public string EndEndpointRef;
        public Vector3 StartPoint;
        public Vector3 EndPoint;
        public bool UseCubicBezier;
        public Vector3 BezierControlA;
        public Vector3 BezierControlB;
        public float WaveSineAmp;
        public float WaveSineFreq;
        public float WaveSineSpeed;
        public int Segments;
        public int RadialSegments;
        public float JitterRadius;
        public float Jaggedness;
        public float ArcHeight;
        public bool PinEnds;
        public AnimationCurve RadiusEnvelopeCurve;
        public float StartWidth;
        public float EndWidth;
        public AnimationCurve WidthCurve;
        public float FlickerHz;
        public float ScrollSpeed;
        public float NoiseScale;
        public float ErosionAmount;
        public float DarkCoreContrast;
        public int BranchCount;
        public int BranchSegments;
        public float BranchLengthRatio;
        public float BranchRadiusScale;
        public float StartTime;
        public float Duration;
        public bool Looping;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float Alpha;
        public float HdrMultiplier;
        public AnimationCurve AlphaCurve;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve TailProgressCurve;
        public float SweepSoftness;

        public static BeamSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Beam name cannot be null or empty.");
            }

            AnimationCurve defaultAlpha = meta.IsLooping
                ? AnimationCurve.Constant(0f, 1f, 1f)
                : new AnimationCurve(
                    new Keyframe(0f, 0.35f),
                    new Keyframe(0.08f, 1.0f),
                    new Keyframe(0.75f, 0.85f),
                    new Keyframe(1f, 0f));

            return new BeamSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.25f,
                HasExplicitColorRole = false,
                GeometryMode = BeamGeometryMode.VolumetricTube,
                StartAnchor = BeamAnchorEndpoint.CustomLocal,
                EndAnchor = BeamAnchorEndpoint.CustomLocal,
                StartEndpointRef = string.Empty,
                EndEndpointRef = string.Empty,
                StartPoint = new Vector3(0f, 0.95f, 0.35f),
                EndPoint = new Vector3(0f, 0.95f, 2.25f),
                UseCubicBezier = false,
                BezierControlA = Vector3.zero,
                BezierControlB = Vector3.zero,
                WaveSineAmp = 0f,
                WaveSineFreq = 2.0f,
                WaveSineSpeed = 2.0f,
                Segments = 16,
                RadialSegments = 6,
                JitterRadius = 0.22f,
                Jaggedness = 0.72f,
                ArcHeight = 0f,
                PinEnds = true,
                RadiusEnvelopeCurve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.18f, 1f),
                    new Keyframe(0.82f, 1f),
                    new Keyframe(1f, 0f)),
                StartWidth = 0.16f,
                EndWidth = 0.12f,
                WidthCurve = AnimationCurve.Constant(0f, 1f, 1f),
                FlickerHz = 16f,
                ScrollSpeed = 3.5f,
                NoiseScale = 6.0f,
                ErosionAmount = 0.12f,
                DarkCoreContrast = 0f,
                BranchCount = 0,
                BranchSegments = 8,
                BranchLengthRatio = 0.38f,
                BranchRadiusScale = 0.55f,
                StartTime = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                Alpha = 1f,
                HdrMultiplier = 1.25f,
                AlphaCurve = defaultAlpha,
                SweepProgressCurve = AnimationCurve.Constant(0f, 1f, 1f),
                TailProgressCurve = AnimationCurve.Constant(0f, 1f, 0f),
                SweepSoftness = 0.06f
            };
        }
    }

    [Serializable]
    public sealed class Mesh3DSpec {
        public string Name;
        public string ParentMotionName;
        public string ParentMeshName;
        public FxTrackSocket Socket;
        public Mesh3DShape Shape;
        public bool Billboard;
        public string CustomMesh3DName;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public UvWrapMode UvWrapMode;
        public Vector2 UvTiling;
        public Vector2 UvScrollSpeed;
        public float UvSwirlOrWarp;
        public bool RequireCustomMesh3D;
        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;
        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;
        public Vector3 AngularVelocityEuler;
        public Vector3 BaseScale3D;
        public Vector3 PivotOffset;
        public float ConeTopRatio;
        public float TorusTubeRatio;
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float FresnelPower;
        public float ScrollSpeedU;
        public float ScrollSpeedV;
        public float NoiseScale;
        public float ErosionAmount;
        public float DepthFadeDistance;
        public float FlowStrength;
        public float FlowSpeed;
        public float DarkCoreContrast;
        public bool TwoSided;
        public ShadowCastingMode ShadowCasting = ShadowCastingMode.Off;
        public bool ReceiveShadows;
        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }
        public float ChargeSpinBoost;
        public float ChargeScaleBoost;
        public float ChargeHdrBoost;
        public float Alpha;
        public float HdrMultiplier;
        public bool HideOnStopEmitting;
        public AnimationCurve ScaleCurve;
        public AnimationCurve ScaleCurveX;
        public AnimationCurve ScaleCurveY;
        public AnimationCurve ScaleCurveZ;
        public AnimationCurve RotationCurveX;
        public AnimationCurve RotationCurveY;
        public AnimationCurve RotationCurveZ;
        public AnimationCurve SpinAngleCurveY;
        public AnimationCurve AngularSpeedCurveY;
        public AnimationCurve AlphaCurve;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve TailProgressCurve;
        public float SweepSoftness;
        public MeshRevealAxis RevealClipAxis;
        public List<OuterShellSpec> OuterShells;
        public PulseEchoSpec PulseEcho;

        public static Mesh3DSpec CreateCustom(string name, in FxMeta meta) {
            Mesh3DSpec spec = CreateDefault(name, Mesh3DShape.Sphere, meta);
            spec.RequireCustomMesh3D = true;
            return spec;
        }

        public static Mesh3DSpec CreateDefault(string name, Mesh3DShape shape, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("Mesh3D name cannot be null or empty.");
            }

            bool isPlanar = shape == Mesh3DShape.PlanarDisc || shape == Mesh3DShape.BillboardQuad;
            bool isBillboardQuad = shape == Mesh3DShape.BillboardQuad;

            AnimationCurve defaultAlpha = meta.IsLooping
                ? AnimationCurve.Constant(0f, 1f, 1f)
                : new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.12f, 1f),
                    new Keyframe(0.75f, 0.85f),
                    new Keyframe(1f, 0f));

            return new Mesh3DSpec {
                Name = name,
                ParentMotionName = string.Empty,
                ParentMeshName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                Shape = shape,
                Billboard = isBillboardQuad,
                CustomMesh3DName = string.Empty,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                UvWrapMode = UvWrapMode.UvRepeat,
                UvTiling = Vector2.one,
                UvScrollSpeed = Vector2.zero,
                UvSwirlOrWarp = 0f,
                RequireCustomMesh3D = false,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.15f,
                HasExplicitColorRole = false,
                LocalOffset = Vector3.zero,
                LocalRotationEuler = Vector3.zero,
                AngularVelocityEuler = Vector3.zero,
                BaseScale3D = Vector3.one,
                PivotOffset = Vector3.zero,
                ConeTopRatio = 0.15f,
                TorusTubeRatio = 0.22f,
                StartTime = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                AftermathTailDuration = 0f,
                AftermathSinkIntoGround = false,
                FresnelPower = 2.0f,
                ScrollSpeedU = 0.35f,
                ScrollSpeedV = 1.2f,
                NoiseScale = 4.0f,
                ErosionAmount = isPlanar ? 0f : 0.22f,
                DepthFadeDistance = isPlanar ? 0f : 0.35f,
                FlowStrength = 0f,
                FlowSpeed = 1.0f,
                DarkCoreContrast = 0f,
                TwoSided = true,
                ShadowCasting = ShadowCastingMode.Off,
                ReceiveShadows = false,
                Alpha = 1f,
                HdrMultiplier = 1.15f,
                HideOnStopEmitting = false,
                ScaleCurve = AnimationCurve.Constant(0f, 1f, 1f),
                ScaleCurveX = null,
                ScaleCurveY = null,
                ScaleCurveZ = null,
                RotationCurveX = null,
                RotationCurveY = null,
                RotationCurveZ = null,
                AlphaCurve = defaultAlpha,
                SweepProgressCurve = null,
                TailProgressCurve = null,
                SweepSoftness = 0.06f,
                RevealClipAxis = MeshRevealAxis.UvY,
                OuterShells = new List<OuterShellSpec>(2),
                PulseEcho = null
            };
        }
    }

    public readonly struct OpticalPunchSample {
        public static readonly OpticalPunchSample None = default;

        public readonly float Chromatic;
        public readonly float Vignette;
        public readonly float Exposure;
        public readonly float FovKickDeg;
        public readonly float RadialSpeedlines;
        public readonly float InvertFlash;
        public readonly float RadialBlur;
        public readonly float ChromaticSplit;
        public readonly float AnamorphicFlare;
        public readonly float SlashSplitAngleDeg;
        public readonly float SlashSplitOffset;
        public readonly float BloomBoost;
        public readonly float BloomThresholdDrop;
        public readonly bool IsActive;

        public bool HasScreenEffect =>
            Chromatic > 1e-4f ||
            Vignette > 1e-4f ||
            Exposure > 1e-4f ||
            Mathf.Abs(FovKickDeg) > 1e-4f ||
            RadialSpeedlines > 1e-4f ||
            InvertFlash > 1e-4f ||
            RadialBlur > 1e-4f ||
            ChromaticSplit > 1e-4f ||
            AnamorphicFlare > 1e-4f ||
            SlashSplitOffset > 1e-4f;

        public OpticalPunchSample(
            float chromatic,
            float vignette,
            float exposure,
            float fovKickDeg,
            float radialSpeedlines,
            float invertFlash,
            float radialBlur,
            float chromaticSplit,
            float anamorphicFlare,
            float slashSplitAngleDeg,
            float slashSplitOffset,
            float bloomBoost,
            float bloomThresholdDrop,
            bool isActive) {
            Chromatic = chromatic;
            Vignette = vignette;
            Exposure = exposure;
            FovKickDeg = fovKickDeg;
            RadialSpeedlines = radialSpeedlines;
            InvertFlash = invertFlash;
            RadialBlur = radialBlur;
            ChromaticSplit = chromaticSplit;
            AnamorphicFlare = anamorphicFlare;
            SlashSplitAngleDeg = slashSplitAngleDeg;
            SlashSplitOffset = slashSplitOffset;
            BloomBoost = bloomBoost;
            BloomThresholdDrop = bloomThresholdDrop;
            IsActive = isActive;
        }
    }

    public sealed class OpticalPunchBuilder {
        private readonly ActCueSpec _spec;

        public OpticalPunchBuilder(ActCueSpec spec) {
            _spec = spec ?? throw new FxStudioBuildException("OpticalPunchBuilder spec cannot be null.");
        }

        public OpticalPunchBuilder Chromatic(float amp) {
            FxValidate.NonNegative(amp, nameof(amp), null, "OpticalPunch");
            _spec.OpticalChromaticAmp = amp;
            return this;
        }

        public OpticalPunchBuilder Vignette(float pulse) {
            FxValidate.NonNegative(pulse, nameof(pulse), null, "OpticalPunch");
            _spec.OpticalVignettePulse = pulse;
            return this;
        }

        public OpticalPunchBuilder Exposure(float flash) {
            FxValidate.NonNegative(flash, nameof(flash), null, "OpticalPunch");
            _spec.OpticalExposureFlash = flash;
            return this;
        }

        public OpticalPunchBuilder Duration(float seconds) {
            FxValidate.Positive(seconds, nameof(seconds), null, "OpticalPunch");
            _spec.OpticalPunchDuration = seconds;
            return this;
        }

        public OpticalPunchBuilder RadialSpeedlines(float amp) {
            FxValidate.NonNegative(amp, nameof(amp), null, "OpticalPunch");
            _spec.OpticalRadialSpeedlinesAmp = amp;
            return this;
        }

        public OpticalPunchBuilder InvertFlash(float durationSeconds) {
            FxValidate.NonNegative(durationSeconds, nameof(durationSeconds), null, "OpticalPunch");
            _spec.OpticalInvertFlashDuration = durationSeconds;
            return this;
        }

        public OpticalPunchBuilder RadialBlur(float amp) {
            FxValidate.NonNegative(amp, nameof(amp), null, "OpticalPunch");
            _spec.OpticalRadialBlurAmp = amp;
            return this;
        }

        public OpticalPunchBuilder ChromaticSplit(float amp) {
            FxValidate.NonNegative(amp, nameof(amp), null, "OpticalPunch");
            _spec.OpticalChromaticSplitAmp = amp;
            return this;
        }

        public OpticalPunchBuilder AnamorphicFlare(float amp) {
            FxValidate.NonNegative(amp, nameof(amp), null, "OpticalPunch");
            _spec.OpticalAnamorphicFlareAmp = amp;
            return this;
        }

        public OpticalPunchBuilder SlashSplit(float angleDeg, float offset) {
            FxValidate.Finite(angleDeg, nameof(angleDeg), null, "OpticalPunch");
            FxValidate.NonNegative(offset, nameof(offset), null, "OpticalPunch");
            _spec.OpticalSlashSplitAngleDeg = angleDeg;
            _spec.OpticalSlashSplitOffset = offset;
            return this;
        }

        public OpticalPunchBuilder Bloom(float intensityBoost, float thresholdDrop = 0f) {
            FxValidate.NonNegative(intensityBoost, nameof(intensityBoost), null, "OpticalPunch");
            FxValidate.Range(thresholdDrop, 0f, 0.75f, nameof(thresholdDrop), null, "OpticalPunch");
            _spec.OpticalBloomBoost = intensityBoost;
            _spec.OpticalBloomThresholdDrop = thresholdDrop;
            return this;
        }

        public OpticalPunchBuilder FovKick(float degrees) {
            FxValidate.Finite(degrees, nameof(degrees), null, "OpticalPunch");
            _spec.OpticalFovKickDeg = degrees;
            return this;
        }
    }

    [Serializable]
    public struct ActHitEventSpec {
        public float Timestamp;
        public float HitStopDuration;
        public float CameraShakeAmp;
        public float KnockbackDistance;
        public string Label;
    }

    [Serializable]
    public sealed class ActCueSpec {
        public ActPreset Preset;
        public float WindupDuration;
        public float HitTimestamp;
        public float HitStopDuration;
        public float RecoveryDuration;
        public float CameraShakeAmp;
        public float KnockbackDistance;
        public List<ActHitEventSpec> AdditionalHits = new List<ActHitEventSpec>();
        public float OpticalChromaticAmp;
        public float OpticalVignettePulse;
        public float OpticalExposureFlash;
        public float OpticalPunchDuration;
        public float OpticalRadialSpeedlinesAmp;
        public float OpticalInvertFlashDuration;
        public float OpticalRadialBlurAmp;
        public float OpticalChromaticSplitAmp;
        public float OpticalAnamorphicFlareAmp;
        public float OpticalSlashSplitAngleDeg;
        public float OpticalSlashSplitOffset;
        public float OpticalBloomBoost;
        public float OpticalBloomThresholdDrop;
        public float OpticalFovKickDeg;

        public int TotalHitCount => 1 + (AdditionalHits != null ? AdditionalHits.Count : 0);

        public ActHitEventSpec GetHitEvent(int index) {
            if (index == 0) {
                return new ActHitEventSpec {
                    Timestamp = Mathf.Max(0f, HitTimestamp),
                    HitStopDuration = Mathf.Max(0f, HitStopDuration),
                    CameraShakeAmp = Mathf.Max(0f, CameraShakeAmp),
                    KnockbackDistance = Mathf.Max(0f, KnockbackDistance),
                    Label = "Primary"
                };
            }

            if (AdditionalHits == null || index < 0 || index - 1 >= AdditionalHits.Count) {
                throw new FxStudioBuildException($"ActCueSpec hit index {index} is out of range (TotalHitCount={TotalHitCount}).");
            }

            return AdditionalHits[index - 1];
        }

        public ActHitEventSpec GetChronologicalHitEvent(int orderedIndex) {
            int total = TotalHitCount;
            if (orderedIndex < 0 || orderedIndex >= total) {
                throw new FxStudioBuildException($"ActCueSpec chronological hit index {orderedIndex} is out of range (TotalHitCount={total}).");
            }

            if (AdditionalHits == null || AdditionalHits.Count == 0) {
                return GetHitEvent(0);
            }

            bool extraSorted = true;
            for (int i = 1; i < AdditionalHits.Count; i++) {
                if (AdditionalHits[i].Timestamp < AdditionalHits[i - 1].Timestamp) {
                    extraSorted = false;
                    break;
                }
            }

            if (!extraSorted) {
                AdditionalHits.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
            }

            float primaryTime = Mathf.Max(0f, HitTimestamp);
            int primaryPos = 0;
            while (primaryPos < AdditionalHits.Count && AdditionalHits[primaryPos].Timestamp < primaryTime) {
                primaryPos++;
            }

            if (orderedIndex < primaryPos) {
                return AdditionalHits[orderedIndex];
            }

            if (orderedIndex == primaryPos) {
                return GetHitEvent(0);
            }

            return AdditionalHits[orderedIndex - 1];
        }

        public float GetTotalHitStopDuration() {
            float total = 0f;
            int count = TotalHitCount;
            for (int i = 0; i < count; i++) {
                total += Mathf.Max(0f, GetHitEvent(i).HitStopDuration);
            }

            return total;
        }

        public float GetLatestHitTimestamp() {
            float latest = 0f;
            int count = TotalHitCount;
            for (int i = 0; i < count; i++) {
                float t = Mathf.Max(0f, GetHitEvent(i).Timestamp);
                if (t > latest) {
                    latest = t;
                }
            }

            return latest;
        }

        public float GetTotalTimelineEndTime() {
            float cumulativePriorHitStop = 0f;
            float maxEnd = 0f;
            float recovery = Mathf.Max(0f, RecoveryDuration);
            int count = TotalHitCount;

            for (int i = 0; i < count; i++) {
                ActHitEventSpec hit = GetChronologicalHitEvent(i);
                float hitT = Mathf.Max(0f, hit.Timestamp);
                float hitStop = Mathf.Max(0f, hit.HitStopDuration);
                float hitWallStart = hitT + cumulativePriorHitStop;
                float end = hitWallStart + hitStop + recovery;
                if (end > maxEnd) {
                    maxEnd = end;
                }

                cumulativePriorHitStop += hitStop;
            }

            return maxEnd;
        }

        public void EvaluateMultiHitTime(float wallTimeSeconds, out float effectiveFxTime, out bool isInHitStop) {
            if (wallTimeSeconds <= 0f) {
                effectiveFxTime = 0f;
                isInHitStop = false;
                return;
            }

            float priorHitStop = 0f;
            int count = TotalHitCount;
            for (int i = 0; i < count; i++) {
                ActHitEventSpec hit = GetChronologicalHitEvent(i);
                float hitFxT = Mathf.Max(0f, hit.Timestamp);
                float hitStop = Mathf.Max(0f, hit.HitStopDuration);
                float hitWallStart = hitFxT + priorHitStop;

                if (wallTimeSeconds < hitWallStart) {
                    effectiveFxTime = Mathf.Max(0f, wallTimeSeconds - priorHitStop);
                    isInHitStop = false;
                    return;
                }

                if (hitStop > 0f && wallTimeSeconds <= hitWallStart + hitStop) {
                    effectiveFxTime = hitFxT;
                    isInHitStop = true;
                    return;
                }

                priorHitStop += hitStop;
            }

            effectiveFxTime = Mathf.Max(0f, wallTimeSeconds - priorHitStop);
            isInHitStop = false;
        }

        public static ActCueSpec CreatePreset(ActPreset preset, in FxMeta meta) {
            return preset switch {
                ActPreset.MeleeStrike => new ActCueSpec {
                    Preset = preset,
                    WindupDuration = 0.16f,
                    HitTimestamp = 0.18f,
                    HitStopDuration = 0.045f,
                    RecoveryDuration = 0.26f,
                    CameraShakeAmp = 0.18f,
                    KnockbackDistance = 0.65f
                },
                ActPreset.CastSpell => new ActCueSpec {
                    Preset = preset,
                    WindupDuration = 0.28f,
                    HitTimestamp = 0.30f,
                    HitStopDuration = 0.02f,
                    RecoveryDuration = 0.25f,
                    CameraShakeAmp = 0.12f,
                    KnockbackDistance = 0.35f
                },
                ActPreset.ProjectileHit => new ActCueSpec {
                    Preset = preset,
                    WindupDuration = 0.0f,
                    HitTimestamp = 0.04f,
                    HitStopDuration = 0.03f,
                    RecoveryDuration = 0.22f,
                    CameraShakeAmp = 0.15f,
                    KnockbackDistance = 0.5f
                },
                ActPreset.GroundSlam => new ActCueSpec {
                    Preset = preset,
                    WindupDuration = 0.24f,
                    HitTimestamp = 0.26f,
                    HitStopDuration = 0.055f,
                    RecoveryDuration = 0.35f,
                    CameraShakeAmp = 0.32f,
                    KnockbackDistance = 1.1f
                },
                ActPreset.AuraLoop => new ActCueSpec {
                    Preset = preset,
                    WindupDuration = 0.0f,
                    HitTimestamp = meta.Duration * 0.5f,
                    HitStopDuration = 0f,
                    RecoveryDuration = 0f,
                    CameraShakeAmp = 0f,
                    KnockbackDistance = 0f
                },
                ActPreset.SpinSlash => new ActCueSpec {
                    Preset = preset,
                    WindupDuration = 0.24f,
                    HitTimestamp = 0.72f,
                    HitStopDuration = 0.055f,
                    RecoveryDuration = 0.35f,
                    CameraShakeAmp = 0.28f,
                    KnockbackDistance = 0.95f
                },
                _ => throw new FxStudioBuildException($"Unsupported ActPreset '{preset}'.")
            };
        }

        public OpticalPunchSample EvaluateOpticalPunch(float actTimeSeconds) {
            OpticalPunchSample best = EvaluateOpticalPunchAtOffset(
                actTimeSeconds - HitTimestamp,
                OpticalChromaticAmp,
                OpticalVignettePulse,
                OpticalExposureFlash,
                OpticalPunchDuration,
                OpticalRadialSpeedlinesAmp,
                OpticalInvertFlashDuration,
                OpticalRadialBlurAmp,
                OpticalChromaticSplitAmp,
                OpticalAnamorphicFlareAmp,
                OpticalSlashSplitAngleDeg,
                OpticalSlashSplitOffset,
                OpticalBloomBoost,
                OpticalBloomThresholdDrop,
                OpticalFovKickDeg);

            if (AdditionalHits == null || AdditionalHits.Count == 0) {
                return best;
            }

            float chromatic = best.Chromatic;
            float vignette = best.Vignette;
            float exposure = best.Exposure;
            float fovKickDeg = best.FovKickDeg;
            float radialSpeedlines = best.RadialSpeedlines;
            float invertFlash = best.InvertFlash;
            float radialBlur = best.RadialBlur;
            float chromaticSplit = best.ChromaticSplit;
            float anamorphicFlare = best.AnamorphicFlare;
            float slashSplitAngleDeg = best.SlashSplitAngleDeg;
            float slashSplitOffset = best.SlashSplitOffset;
            float bloomBoost = best.BloomBoost;
            float bloomThresholdDrop = best.BloomThresholdDrop;
            bool isActive = best.IsActive;

            for (int i = 0; i < AdditionalHits.Count; i++) {
                OpticalPunchSample hitSample = EvaluateOpticalPunchAtOffset(
                    actTimeSeconds - AdditionalHits[i].Timestamp,
                    OpticalChromaticAmp,
                    OpticalVignettePulse,
                    OpticalExposureFlash,
                    OpticalPunchDuration,
                    OpticalRadialSpeedlinesAmp,
                    OpticalInvertFlashDuration,
                    OpticalRadialBlurAmp,
                    OpticalChromaticSplitAmp,
                    OpticalAnamorphicFlareAmp,
                    OpticalSlashSplitAngleDeg,
                    OpticalSlashSplitOffset,
                    OpticalBloomBoost,
                    OpticalBloomThresholdDrop,
                    OpticalFovKickDeg);
                if (!hitSample.IsActive) {
                    continue;
                }

                isActive = true;
                if (hitSample.Chromatic > chromatic) chromatic = hitSample.Chromatic;
                if (hitSample.Vignette > vignette) vignette = hitSample.Vignette;
                if (hitSample.Exposure > exposure) exposure = hitSample.Exposure;
                if (Mathf.Abs(hitSample.FovKickDeg) > Mathf.Abs(fovKickDeg)) fovKickDeg = hitSample.FovKickDeg;
                if (hitSample.RadialSpeedlines > radialSpeedlines) radialSpeedlines = hitSample.RadialSpeedlines;
                if (hitSample.InvertFlash > invertFlash) invertFlash = hitSample.InvertFlash;
                if (hitSample.RadialBlur > radialBlur) radialBlur = hitSample.RadialBlur;
                if (hitSample.ChromaticSplit > chromaticSplit) chromaticSplit = hitSample.ChromaticSplit;
                if (hitSample.AnamorphicFlare > anamorphicFlare) anamorphicFlare = hitSample.AnamorphicFlare;
                if (hitSample.SlashSplitOffset > slashSplitOffset) {
                    slashSplitOffset = hitSample.SlashSplitOffset;
                    slashSplitAngleDeg = hitSample.SlashSplitAngleDeg;
                }
                if (hitSample.BloomBoost > bloomBoost) bloomBoost = hitSample.BloomBoost;
                if (hitSample.BloomThresholdDrop > bloomThresholdDrop) bloomThresholdDrop = hitSample.BloomThresholdDrop;
            }

            return new OpticalPunchSample(
                chromatic,
                vignette,
                exposure,
                fovKickDeg,
                radialSpeedlines,
                invertFlash,
                radialBlur,
                chromaticSplit,
                anamorphicFlare,
                slashSplitAngleDeg,
                slashSplitOffset,
                bloomBoost,
                bloomThresholdDrop,
                isActive);
        }

        public static OpticalPunchSample EvaluateOpticalPunch(float actTimeSeconds, ActCueSpec cue) {
            return cue != null ? cue.EvaluateOpticalPunch(actTimeSeconds) : OpticalPunchSample.None;
        }

        public static OpticalPunchSample EvaluateOpticalPunchAtOffset(
            float elapsedSinceHit,
            float chromaticAmp,
            float vignettePulse,
            float exposureFlash,
            float duration,
            float radialSpeedlinesAmp = 0f,
            float invertFlashDuration = 0f,
            float radialBlurAmp = 0f,
            float chromaticSplitAmp = 0f,
            float anamorphicFlareAmp = 0f,
            float slashSplitAngleDegParam = 0f,
            float slashSplitOffsetAmp = 0f,
            float bloomBoostAmp = 0f,
            float bloomThresholdDropAmp = 0f,
            float fovKickDegAmp = 0f) {
            float chromatic = 0f;
            float vignette = 0f;
            float exposure = 0f;
            float fovKickDeg = 0f;
            float radialSpeedlines = 0f;
            float invertFlash = 0f;
            float radialBlur = 0f;
            float chromaticSplit = 0f;
            float anamorphicFlare = 0f;
            float slashSplitAngleDeg = slashSplitAngleDegParam;
            float slashSplitOffset = 0f;
            float bloomBoost = 0f;
            float bloomThresholdDrop = 0f;
            bool isActive = false;

            if (duration > 1e-4f && elapsedSinceHit >= -1e-4f && elapsedSinceHit < duration) {
                float t = Mathf.Clamp01(Mathf.Max(0f, elapsedSinceHit) / duration);
                float inv = 1f - t;
                float envelope = inv * inv;
                float sharpEnvelope = envelope * inv;

                chromatic = chromaticAmp * envelope;
                vignette = vignettePulse * envelope;
                exposure = exposureFlash * envelope;
                fovKickDeg = fovKickDegAmp * envelope;
                radialSpeedlines = radialSpeedlinesAmp * envelope;
                radialBlur = radialBlurAmp * envelope;
                chromaticSplit = chromaticSplitAmp * envelope;
                anamorphicFlare = anamorphicFlareAmp * sharpEnvelope;
                slashSplitOffset = slashSplitOffsetAmp * envelope;
                bloomBoost = bloomBoostAmp * envelope;
                bloomThresholdDrop = bloomThresholdDropAmp * envelope;
                isActive = chromatic > 1e-4f ||
                           vignette > 1e-4f ||
                           exposure > 1e-4f ||
                           Mathf.Abs(fovKickDeg) > 1e-4f ||
                           radialSpeedlines > 1e-4f ||
                           radialBlur > 1e-4f ||
                           chromaticSplit > 1e-4f ||
                           anamorphicFlare > 1e-4f ||
                           slashSplitOffset > 1e-4f ||
                           bloomBoost > 1e-4f ||
                           bloomThresholdDrop > 1e-4f;
            }

            if (invertFlashDuration > 1e-4f && elapsedSinceHit >= -1e-4f && elapsedSinceHit < invertFlashDuration) {
                float invT = Mathf.Clamp01(Mathf.Max(0f, elapsedSinceHit) / invertFlashDuration);
                invertFlash = invT < 0.72f ? 1f : Mathf.Clamp01((1f - invT) / 0.28f);
                if (invertFlash > 1e-4f) {
                    isActive = true;
                }
            }

            return new OpticalPunchSample(
                chromatic,
                vignette,
                exposure,
                fovKickDeg,
                radialSpeedlines,
                invertFlash,
                radialBlur,
                chromaticSplit,
                anamorphicFlare,
                slashSplitAngleDeg,
                slashSplitOffset,
                bloomBoost,
                bloomThresholdDrop,
                isActive);
        }
    }
}
