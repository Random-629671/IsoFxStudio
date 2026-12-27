using System;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public enum RibbonGeometryMode {
        CrossedRibbon = 0,
        IsometricViewAligned = 1,
        HorizontalFlat = 2
    }

    [Serializable]
    public sealed class RibbonTrailSpec {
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
        public RibbonGeometryMode GeometryMode;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;

        public Vector3 LocalOffset;
        public float HeadWidth;
        public float TailWidth;
        public AnimationCurve WidthCurve;
        public AnimationCurve AlphaCurve;
        public float TrailTime;
        public float MinVertexDistance;
        public int MaxSamples;

        public float StartTime;
        public float Duration;
        public bool HasWindow;
        public bool Looping;

        public float SpiralAmplitude;
        public float SpiralFrequency;
        public float SpiralSpeed;
        public float SpiralPhaseOffset;
        public float TurbulenceAmplitude;
        public float TurbulenceFrequency;
        public float TurbulenceSpeed;

        public float UvWorldTiling;
        public float ScrollSpeed;
        public float NoiseScale;
        public float ErosionAmount;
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

        public static RibbonTrailSpec CreateDefault(string name, in FxMeta meta) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "RibbonTrail");

            return new RibbonTrailSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.MidBody,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.30f,
                HasExplicitColorRole = false,
                GeometryMode = RibbonGeometryMode.CrossedRibbon,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                LocalOffset = Vector3.zero,
                HeadWidth = 0.34f,
                TailWidth = 0.02f,
                WidthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.08f),
                AlphaCurve = new AnimationCurve(
                    new Keyframe(0f, 1f),
                    new Keyframe(0.65f, 0.78f),
                    new Keyframe(1f, 0f)),
                TrailTime = 0.32f,
                MinVertexDistance = 0.08f,
                MaxSamples = 48,
                StartTime = 0f,
                Duration = meta.Duration,
                HasWindow = false,
                Looping = meta.IsLooping,
                SpiralAmplitude = 0f,
                SpiralFrequency = 2.0f,
                SpiralSpeed = 2.5f,
                SpiralPhaseOffset = 0f,
                TurbulenceAmplitude = 0f,
                TurbulenceFrequency = 2.5f,
                TurbulenceSpeed = 2.0f,
                UvWorldTiling = 0.65f,
                ScrollSpeed = 2.6f,
                NoiseScale = 1.8f,
                ErosionAmount = 0.38f,
                FlowStrength = 0f,
                FlowSpeed = 1.2f,
                DarkCoreContrast = 0f,
                Alpha = 1f,
                HdrMultiplier = 1.30f
            };
        }
    }

    public sealed class RibbonTrailBuilder {
        private readonly RibbonTrailSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal RibbonTrailBuilder(RibbonTrailSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public RibbonTrailBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "RibbonTrail");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public RibbonTrailBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "RibbonTrail", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public RibbonTrailBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "RibbonTrail");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "RibbonTrail", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public RibbonTrailBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "RibbonTrail");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public RibbonTrailBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public RibbonTrailBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "RibbonTrail", nameof(Blend));
            }

            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public RibbonTrailBuilder Geometry(RibbonGeometryMode mode) {
            if (!Enum.IsDefined(typeof(RibbonGeometryMode), mode)) {
                throw new FxStudioBuildException($"Unsupported RibbonGeometryMode '{mode}'.", _spec.Name, "RibbonTrail", nameof(Geometry));
            }

            _spec.GeometryMode = mode;
            return this;
        }

        public RibbonTrailBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "RibbonTrail");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "RibbonTrail");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public RibbonTrailBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "RibbonTrail");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "RibbonTrail");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public RibbonTrailBuilder Color(Color color, float hdrMultiplier = 1.25f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "RibbonTrail");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "RibbonTrail");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public RibbonTrailBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1.25f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "RibbonTrail", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "RibbonTrail");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public RibbonTrailBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "RibbonTrail");
            _spec.LocalOffset = v;
            return this;
        }

        public RibbonTrailBuilder Width(float headWidth, float tailWidth) {
            FxValidate.Positive(headWidth, nameof(headWidth), _spec.Name, "RibbonTrail");
            FxValidate.NonNegative(tailWidth, nameof(tailWidth), _spec.Name, "RibbonTrail");
            _spec.HeadWidth = Mathf.Max(0.01f, headWidth);
            _spec.TailWidth = tailWidth;
            return this;
        }

        public RibbonTrailBuilder WidthCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.WidthCurve = curve;
            }

            return this;
        }

        public RibbonTrailBuilder AlphaCurve(AnimationCurve curve) {
            if (curve != null) {
                _spec.AlphaCurve = curve;
            }

            return this;
        }

        public RibbonTrailBuilder TrailTime(float seconds) {
            FxValidate.Positive(seconds, nameof(seconds), _spec.Name, "RibbonTrail");
            _spec.TrailTime = Mathf.Max(0.04f, seconds);
            return this;
        }

        public RibbonTrailBuilder MinVertexDistance(float meters) {
            FxValidate.Positive(meters, nameof(meters), _spec.Name, "RibbonTrail");
            _spec.MinVertexDistance = Mathf.Clamp(meters, 0.02f, 1.5f);
            return this;
        }

        public RibbonTrailBuilder MaxSamples(int maxNodes) {
            FxValidate.Positive(maxNodes, nameof(maxNodes), _spec.Name, "RibbonTrail");
            _spec.MaxSamples = Mathf.Clamp(maxNodes, 8, 128);
            return this;
        }

        public RibbonTrailBuilder Window(float startTime, float duration) {
            FxValidate.NonNegative(startTime, nameof(startTime), _spec.Name, "RibbonTrail");
            FxValidate.Positive(duration, nameof(duration), _spec.Name, "RibbonTrail");
            _spec.StartTime = startTime;
            _spec.Duration = Mathf.Max(0.02f, duration);
            _spec.HasWindow = true;
            return this;
        }

        public RibbonTrailBuilder Looping(bool looping = true) {
            _spec.Looping = looping;
            return this;
        }

        public RibbonTrailBuilder SpiralOffset(
            float amplitude,
            float frequency = 2.0f,
            float speed = 2.5f,
            float phaseRad = 0f) {
            FxValidate.NonNegative(amplitude, nameof(amplitude), _spec.Name, "RibbonTrail");
            FxValidate.Positive(frequency, nameof(frequency), _spec.Name, "RibbonTrail");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "RibbonTrail");
            FxValidate.Finite(phaseRad, nameof(phaseRad), _spec.Name, "RibbonTrail");

            _spec.SpiralAmplitude = Mathf.Clamp(amplitude, 0f, 1.5f);
            _spec.SpiralFrequency = Mathf.Max(0.1f, frequency);
            _spec.SpiralSpeed = speed;
            _spec.SpiralPhaseOffset = phaseRad;
            return this;
        }

        public RibbonTrailBuilder Turbulence(float amplitude, float frequency = 2.5f, float speed = 2.0f) {
            FxValidate.NonNegative(amplitude, nameof(amplitude), _spec.Name, "RibbonTrail");
            FxValidate.Positive(frequency, nameof(frequency), _spec.Name, "RibbonTrail");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "RibbonTrail");

            _spec.TurbulenceAmplitude = Mathf.Clamp(amplitude, 0f, 1.2f);
            _spec.TurbulenceFrequency = Mathf.Max(0.1f, frequency);
            _spec.TurbulenceSpeed = speed;
            return this;
        }

        public RibbonTrailBuilder UvWorldTiling(float tilesPerMeter) {
            FxValidate.Positive(tilesPerMeter, nameof(tilesPerMeter), _spec.Name, "RibbonTrail");
            _spec.UvWorldTiling = Mathf.Clamp(tilesPerMeter, 0.05f, 8.0f);
            return this;
        }

        public RibbonTrailBuilder ShaderTuning(
            float scrollSpeed = 2.6f,
            float noiseScale = 1.8f,
            float erosionAmount = 0.38f) {
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "RibbonTrail");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "RibbonTrail");
            FxValidate.Range(erosionAmount, 0f, 1f, nameof(erosionAmount), _spec.Name, "RibbonTrail");

            _spec.ScrollSpeed = scrollSpeed;
            _spec.NoiseScale = Mathf.Max(0.1f, noiseScale);
            _spec.ErosionAmount = erosionAmount;
            return this;
        }

        [Obsolete("unusedCoreSharpness, unusedCoreWidth, unusedEdgeFeather, and unusedDistortion are ignored. Use ShaderTuning(scrollSpeed, noiseScale, erosionAmount) instead.", false)]
        public RibbonTrailBuilder ShaderTuning(
            float scrollSpeed,
            float noiseScale,
            float erosionAmount,
            float unusedCoreSharpness,
            float unusedCoreWidth = 0.42f,
            float unusedEdgeFeather = 0.15f,
            float unusedDistortion = 0.08f) {
            return ShaderTuning(scrollSpeed, noiseScale, erosionAmount);
        }

        public RibbonTrailBuilder Flowmap(float strength, float speed = 1.2f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "RibbonTrail");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "RibbonTrail");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public RibbonTrailBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "RibbonTrail");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public RibbonTrailBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public RibbonTrailBuilder Alpha(float alpha, float hdrMultiplier = 1.25f) {
            FxValidate.NonNegative(alpha, nameof(alpha), _spec.Name, "RibbonTrail");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "RibbonTrail");
            _spec.Alpha = Mathf.Clamp(alpha, 0f, 2f);
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }
    }
}
