using System;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed class GpuFieldBuilder {
        private readonly GpuFieldSpec _spec;
        private readonly FxBlueprint _blueprint;
        private bool _hasCustomAlphaCurve;

        internal GpuFieldBuilder(GpuFieldSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public GpuFieldBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "GpuField");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public GpuFieldBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "GpuField", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public GpuFieldBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "GpuField");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "GpuField", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public GpuFieldBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "GpuField");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public GpuFieldBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public GpuFieldBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "GpuField", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public GpuFieldBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "GpuField");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "GpuField");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public GpuFieldBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "GpuField");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "GpuField");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public GpuFieldBuilder Color(Color color, float hdrMultiplier = 1.15f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "GpuField");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "GpuField");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public GpuFieldBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1.15f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "GpuField", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "GpuField");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public GpuFieldBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "GpuField");
            _spec.LocalOffset = v;
            return this;
        }

        public GpuFieldBuilder RotationEuler(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(RotationEuler), _spec.Name, "GpuField");
            _spec.LocalRotationEuler = v;
            return this;
        }

        public GpuFieldBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "GpuField");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "GpuField");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            return this;
        }

        public GpuFieldBuilder Looping(bool looping = true) {
            _spec.Looping = looping;
            return this;
        }

        public GpuFieldBuilder HideOnStopEmitting(bool hide = true) {
            _spec.HideOnStopEmitting = hide;
            return this;
        }

        public GpuFieldBuilder AllowSubGround(bool allow = true) {
            _spec.AllowSubGround = allow;
            return this;
        }

        public GpuFieldBuilder AftermathTail(float extraSeconds) {
            FxValidate.NonNegative(extraSeconds, nameof(extraSeconds), _spec.Name, "GpuField");
            _spec.AftermathTailDuration = extraSeconds;
            if (!_hasCustomAlphaCurve && extraSeconds > 0f) {
                _spec.AlphaCurve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.10f, 1f),
                    new Keyframe(1f, 0.85f));
            }

            return this;
        }

        public GpuFieldBuilder Alpha(float alpha, float hdrMultiplier = 1.15f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "GpuField");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "GpuField");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public GpuFieldBuilder AlphaCutout(float cutoff = 0.15f) {
            FxValidate.Range(cutoff, 0f, 0.95f, nameof(cutoff), _spec.Name, "GpuField");
            _spec.AlphaCutoff = cutoff;
            return this;
        }

        public GpuFieldBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
                _hasCustomAlphaCurve = true;
            }

            return this;
        }

        public GpuFieldBuilder ScaleCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.ScaleCurve = curve;
            }

            return this;
        }

        public GpuFieldBuilder ShaderTuning(float softness = 1.4f, float depthFadeDistance = 0.25f) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "GpuField");
            FxValidate.NonNegative(depthFadeDistance, nameof(depthFadeDistance), _spec.Name, "GpuField");
            _spec.Softness = Mathf.Clamp(softness, 0.05f, 6.0f);
            _spec.DepthFadeDistance = Mathf.Clamp(depthFadeDistance, 0f, 2.0f);
            return this;
        }

        public GpuFieldBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "GpuField");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public GpuFieldBuilder TwoSided(bool enabled = true) {
            _spec.TwoSided = enabled;
            return this;
        }

        public GpuFieldBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public GpuFieldBuilder ChargeReactivity(float hdrBoost = 0f) {
            FxValidate.Finite(hdrBoost, nameof(hdrBoost), _spec.Name, "GpuField");
            _spec.ChargeHdrBoost = Mathf.Clamp(hdrBoost, -0.8f, 4.0f);
            return this;
        }

        public GpuFieldBuilder BoundsHint(Vector3 center, Vector3 size) {
            FxValidate.Finite(center, nameof(center), _spec.Name, "GpuField");
            FxValidate.Positive(size.x, "size.x", _spec.Name, "GpuField");
            FxValidate.Positive(size.y, "size.y", _spec.Name, "GpuField");
            FxValidate.Positive(size.z, "size.z", _spec.Name, "GpuField");

            _spec.HasExplicitBounds = true;
            _spec.ExplicitBoundsCenter = center;
            _spec.ExplicitBoundsSize = size;
            return this;
        }

        public GpuFieldBuilder BoundsHint(float radius, float height) {
            FxValidate.Positive(radius, nameof(radius), _spec.Name, "GpuField");
            FxValidate.Positive(height, nameof(height), _spec.Name, "GpuField");
            return BoundsHint(
                new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height, radius * 2f));
        }

        public GpuFieldBuilder FillCustom(Func<int, GpuFieldParticleSample> sampler) {
            if (sampler == null) {
                throw new FxStudioBuildException("GpuField FillCustom sampler cannot be null.", _spec.Name, "GpuField", nameof(FillCustom));
            }

            _spec.FillMode = GpuFieldFillMode.Custom;
            _spec.CustomSampler = sampler;
            return this;
        }
    }
}
