using System;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public enum GpuFieldFillMode {
        Custom = 3
    }

    public struct GpuFieldParticleSample {
        public Vector3 Position;
        public Vector3 Velocity;
        public float Size;
        public float Lifetime;
        public float RandomSeed01;
        public float TierId;

        private Color _color;
        private bool _hasColor;

        public Color Color {
            get => _hasColor ? _color : Color.white;
            set {
                _color = value;
                _hasColor = true;
            }
        }

        public static GpuFieldParticleSample Create(
            Vector3 position,
            Vector3 velocity,
            float size,
            float lifetime,
            float randomSeed01 = 0f,
            float tierId = 0f,
            Color? color = null) {
            FxValidate.Finite(position, nameof(position), null, "GpuFieldParticleSample");
            FxValidate.Finite(velocity, nameof(velocity), null, "GpuFieldParticleSample");
            FxValidate.NonNegative(size, nameof(size), null, "GpuFieldParticleSample");
            FxValidate.NonNegative(lifetime, nameof(lifetime), null, "GpuFieldParticleSample");
            FxValidate.Finite(randomSeed01, nameof(randomSeed01), null, "GpuFieldParticleSample");
            FxValidate.Finite(tierId, nameof(tierId), null, "GpuFieldParticleSample");

            var sample = new GpuFieldParticleSample {
                Position = position,
                Velocity = velocity,
                Size = size,
                Lifetime = lifetime,
                RandomSeed01 = randomSeed01,
                TierId = tierId
            };
            if (color.HasValue) {
                FxValidate.Finite(color.Value, nameof(color), null, "GpuFieldParticleSample");
                sample.Color = color.Value;
            }

            return sample;
        }
    }

    [Serializable]
    public sealed class GpuFieldSpec {
        public const int MaxParticleCount = 4000;

        public string Name;
        public string ParentMotionName;
        public FxTrackSocket Socket;
        public int Count;

        public GpuFieldFillMode FillMode;

        [NonSerialized] public Func<int, GpuFieldParticleSample> CustomSampler;

        public string CustomShaderName;
        public BlendModeKind CustomShaderBlendMode;
        public Vector4 CustomShaderParams;
        public string CustomShapeName;
        public float ShapeAccentStrength;
        public string CustomShape2Name;
        public float Shape2AccentStrength;
        public PaletteColorRole ColorRole;
        public bool HasExplicitColor;
        public Color ExplicitColor;
        public float ColorHdrMultiplier;
        public bool HasExplicitColorRole;

        public Vector3 LocalOffset;
        public Vector3 LocalRotationEuler;

        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool HideOnStopEmitting;
        public bool AllowSubGround;

        public float Alpha;
        public float HdrMultiplier;
        public float Softness;
        public float DepthFadeDistance;
        public float DarkCoreContrast;
        public float AlphaCutoff;
        public bool TwoSided;

        [SerializeField, HideInInspector] private bool _hasZWriteOverride;
        [SerializeField, HideInInspector] private bool _zWriteOverrideValue;
        public bool? ZWriteOverride {
            get => _hasZWriteOverride ? _zWriteOverrideValue : (bool?)null;
            set {
                _hasZWriteOverride = value.HasValue;
                _zWriteOverrideValue = value ?? false;
            }
        }

        public float ChargeHdrBoost;
        public AnimationCurve ScaleCurve;
        public AnimationCurve AlphaCurve;

        public bool HasExplicitBounds;
        public Vector3 ExplicitBoundsCenter;
        public Vector3 ExplicitBoundsSize;

        public static GpuFieldSpec CreateDefault(string name, int count, in FxMeta meta) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "GpuField");
            FxValidate.Range(count, 1, MaxParticleCount, nameof(count), name, "GpuField");

            AnimationCurve defaultAlpha = meta.IsLooping
                ? AnimationCurve.Constant(0f, 1f, 1f)
                : new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.08f, 1f),
                    new Keyframe(0.82f, 0.90f),
                    new Keyframe(1f, 0f));

            return new GpuFieldSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                Count = count,
                FillMode = GpuFieldFillMode.Custom,
                CustomSampler = null,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                ColorRole = PaletteColorRole.White,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.15f,
                HasExplicitColorRole = false,
                LocalOffset = Vector3.zero,
                LocalRotationEuler = Vector3.zero,
                StartTime = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                AftermathTailDuration = 0f,
                HideOnStopEmitting = false,
                AllowSubGround = false,
                Alpha = 1f,
                HdrMultiplier = 1.15f,
                Softness = 1.4f,
                DepthFadeDistance = 0.25f,
                DarkCoreContrast = 0f,
                AlphaCutoff = 0f,
                TwoSided = true,
                ChargeHdrBoost = 0f,
                ScaleCurve = AnimationCurve.Constant(0f, 1f, 1f),
                AlphaCurve = defaultAlpha,
                HasExplicitBounds = false,
                ExplicitBoundsCenter = Vector3.zero,
                ExplicitBoundsSize = Vector3.one
            };
        }
    }
}
