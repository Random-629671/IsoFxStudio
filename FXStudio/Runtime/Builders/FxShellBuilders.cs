using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public sealed class BoundMeshShellBuilder {
        private readonly BoundMeshShellSpec _spec;
        private readonly FxBlueprint _blueprint;
        private bool _hasCustomAlphaCurve;

        internal BoundMeshShellBuilder(BoundMeshShellSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public BoundMeshShellBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "BoundMeshShell");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public BoundMeshShellBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "BoundMeshShell", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public BoundMeshShellBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "BoundMeshShell");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "BoundMeshShell", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public BoundMeshShellBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "BoundMeshShell");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public BoundMeshShellBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public BoundMeshShellBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "BoundMeshShell", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public BoundMeshShellBuilder Reveal(
            AnimationCurve sweepEndCurve,
            AnimationCurve sweepStartCurve = null,
            float softness = 0.06f,
            MeshRevealAxis clipAxis = MeshRevealAxis.UvY) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "BoundMeshShell");
            if (!Enum.IsDefined(typeof(MeshRevealAxis), clipAxis)) {
                throw new FxStudioBuildException($"Unsupported MeshRevealAxis '{clipAxis}'.", _spec.Name, "BoundMeshShell", nameof(Reveal));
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

        public BoundMeshShellBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "BoundMeshShell");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "BoundMeshShell");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public BoundMeshShellBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "BoundMeshShell");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "BoundMeshShell");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public BoundMeshShellBuilder WrapUv(UvWrapMode mode) {
            return WrapUv(mode, Vector2.one, Vector2.zero, 0f);
        }

        public BoundMeshShellBuilder WrapUv(
            UvWrapMode mode,
            Vector2 tiling,
            Vector2 scrollSpeed,
            float swirlOrWarp = 0f) {
            if (!Enum.IsDefined(typeof(UvWrapMode), mode)) {
                throw new FxStudioBuildException($"Unsupported UvWrapMode '{mode}'.", _spec.Name, "BoundMeshShell", nameof(WrapUv));
            }

            FxValidate.Positive(tiling.x, "tiling.x", _spec.Name, "BoundMeshShell");
            FxValidate.Positive(tiling.y, "tiling.y", _spec.Name, "BoundMeshShell");
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "BoundMeshShell");
            FxValidate.Finite(swirlOrWarp, nameof(swirlOrWarp), _spec.Name, "BoundMeshShell");

            _spec.UvWrapMode = mode;
            _spec.UvTiling = tiling;
            _spec.UvScrollSpeed = scrollSpeed;
            _spec.UvSwirlOrWarp = swirlOrWarp;
            return this;
        }

        public BoundMeshShellBuilder Color(Color color, float hdrMultiplier = 1.15f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "BoundMeshShell");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "BoundMeshShell");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public BoundMeshShellBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1.15f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "BoundMeshShell", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "BoundMeshShell");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public BoundMeshShellBuilder Extrude(float extrudeMeters, AnimationCurve extrudeCurve = null) {
            FxValidate.Finite(extrudeMeters, nameof(extrudeMeters), _spec.Name, "BoundMeshShell");
            _spec.ShellExtrude = extrudeMeters;
            _spec.ExtrudeCurve = extrudeCurve;
            return this;
        }

        public BoundMeshShellBuilder ShellExtrude(float extrudeMeters, AnimationCurve extrudeCurve = null) {
            return Extrude(extrudeMeters, extrudeCurve);
        }

        public BoundMeshShellBuilder Fresnel(
            float power,
            float pulseSpeed = 1.2f,
            float alpha = 0.85f) {
            FxValidate.Positive(power, nameof(power), _spec.Name, "BoundMeshShell");
            FxValidate.Finite(pulseSpeed, nameof(pulseSpeed), _spec.Name, "BoundMeshShell");
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "BoundMeshShell");

            _spec.FresnelPower = Mathf.Clamp(power, 0.4f, 6f);
            _spec.PulseSpeed = pulseSpeed;
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            return this;
        }

        public BoundMeshShellBuilder TwoSided(bool enabled = true) {
            _spec.TwoSided = enabled;
            return this;
        }

        public BoundMeshShellBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public BoundMeshShellBuilder ShaderTuning(
            float scrollU = 0.35f,
            float scrollV = 1.2f,
            float noiseScale = 4.0f,
            float erosion = 0.15f,
            float depthFade = 0.35f) {
            FxValidate.Finite(scrollU, nameof(scrollU), _spec.Name, "BoundMeshShell");
            FxValidate.Finite(scrollV, nameof(scrollV), _spec.Name, "BoundMeshShell");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "BoundMeshShell");
            FxValidate.Range(erosion, 0f, 1f, nameof(erosion), _spec.Name, "BoundMeshShell");
            FxValidate.NonNegative(depthFade, nameof(depthFade), _spec.Name, "BoundMeshShell");

            _spec.ScrollSpeedU = scrollU;
            _spec.ScrollSpeedV = scrollV;
            _spec.NoiseScale = Mathf.Max(0.2f, noiseScale);
            _spec.ErosionAmount = erosion;
            _spec.DepthFadeDistance = Mathf.Clamp(depthFade, 0f, 2f);
            return this;
        }

        public BoundMeshShellBuilder Flowmap(float strength, float speed = 1.0f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "BoundMeshShell");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "BoundMeshShell");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public BoundMeshShellBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "BoundMeshShell");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public BoundMeshShellBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "BoundMeshShell");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "BoundMeshShell");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public BoundMeshShellBuilder Looping(bool looping = true) {
            _spec.Looping = looping;
            return this;
        }

        public BoundMeshShellBuilder Alpha(float alpha, float hdrMultiplier = 1.15f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "BoundMeshShell");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "BoundMeshShell");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public BoundMeshShellBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
                _hasCustomAlphaCurve = true;
            }

            return this;
        }

        public BoundMeshShellBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public BoundMeshShellBuilder Scale3DCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.ScaleCurveX = curveX;
            _spec.ScaleCurveY = curveY;
            _spec.ScaleCurveZ = curveZ;
            return this;
        }

        public BoundMeshShellBuilder RotationEulerCurves(
            AnimationCurve curveX = null,
            AnimationCurve curveY = null,
            AnimationCurve curveZ = null) {
            _spec.RotationCurveX = curveX;
            _spec.RotationCurveY = curveY;
            _spec.RotationCurveZ = curveZ;
            return this;
        }

        public BoundMeshShellBuilder PivotOffset(Vector3 pivotOffset) {
            FxValidate.Finite(pivotOffset, nameof(pivotOffset), _spec.Name, "BoundMeshShell");
            _spec.PivotOffset = pivotOffset;
            return this;
        }

        public BoundMeshShellBuilder PivotOffset(float x, float y, float z) {
            return PivotOffset(new Vector3(x, y, z));
        }

        public BoundMeshShellBuilder AftermathTail(float extraSeconds, bool sinkIntoGround = false) {
            FxValidate.NonNegative(extraSeconds, nameof(extraSeconds), _spec.Name, "BoundMeshShell");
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

        public BoundMeshShellBuilder AddOuterShell(
            float scaleMul = 1.0f,
            float alphaMul = 0.35f,
            float fresnelPower = 3.5f,
            float extrudeMeters = 0.04f) {
            ValidateOuterShellParams(scaleMul, alphaMul, fresnelPower, extrudeMeters);
            _spec.OuterShells ??= new List<OuterShellSpec>(2);
            _spec.OuterShells.Add(new OuterShellSpec {
                ScaleMultiplier = Mathf.Max(0.05f, scaleMul),
                AlphaMultiplier = Mathf.Clamp(alphaMul, 0f, 2f),
                FresnelPower = Mathf.Clamp(fresnelPower, 0.4f, 6f),
                ExtrudeMeters = extrudeMeters
            });
            return this;
        }

        public BoundMeshShellBuilder PulseEcho(
            int echoCount = 2,
            float intervalSec = 0.35f,
            float endScaleMul = 1.35f,
            float startAlpha = 0.45f) {
            ValidatePulseEchoParams(echoCount, intervalSec, endScaleMul, startAlpha);
            _spec.PulseEcho = new PulseEchoSpec {
                EchoCount = echoCount,
                IntervalSeconds = Mathf.Max(0.02f, intervalSec),
                EndScaleMultiplier = Mathf.Max(1.01f, endScaleMul),
                StartAlpha = Mathf.Clamp(startAlpha, 0f, 2f)
            };
            return this;
        }

        public BoundMeshShellBuilder Shadows(bool cast = true, bool receive = true) {
            _spec.ShadowCasting = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
            _spec.ReceiveShadows = receive;
            return this;
        }

        public BoundMeshShellBuilder CastShadows(ShadowCastingMode mode = ShadowCastingMode.On) {
            if (!Enum.IsDefined(typeof(ShadowCastingMode), mode)) {
                throw new FxStudioBuildException($"Unsupported ShadowCastingMode '{mode}'.", _spec.Name, "BoundMeshShell", nameof(CastShadows));
            }

            _spec.ShadowCasting = mode;
            return this;
        }

        public BoundMeshShellBuilder ReceiveShadows(bool enabled = true) {
            _spec.ReceiveShadows = enabled;
            return this;
        }

        internal static void ValidateOuterShellParams(float scaleMul, float alphaMul, float fresnelPower, float extrudeMeters) {
            FxValidate.Positive(scaleMul, nameof(scaleMul), null, "OuterShell");
            FxValidate.NonNegative(alphaMul, nameof(alphaMul), null, "OuterShell");
            FxValidate.Positive(fresnelPower, nameof(fresnelPower), null, "OuterShell");
            FxValidate.Finite(extrudeMeters, nameof(extrudeMeters), null, "OuterShell");
        }

        internal static void ValidatePulseEchoParams(int echoCount, float intervalSec, float endScaleMul, float startAlpha) {
            FxValidate.Range(echoCount, 1, 8, nameof(echoCount), null, "PulseEcho");
            FxValidate.Positive(intervalSec, nameof(intervalSec), null, "PulseEcho");
            FxValidate.Positive(endScaleMul, nameof(endScaleMul), null, "PulseEcho");
            FxValidate.NonNegative(startAlpha, nameof(startAlpha), null, "PulseEcho");
        }
    }
}
