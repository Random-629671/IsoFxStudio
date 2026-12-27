using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    [Serializable]
    public sealed class OuterShellSpec {
        public float ScaleMultiplier = 1.12f;
        public float AlphaMultiplier = 0.35f;
        public float FresnelPower = 3.5f;
        public float ExtrudeMeters;
    }

    [Serializable]
    public sealed class PulseEchoSpec {
        public int EchoCount = 2;
        public float IntervalSeconds = 0.35f;
        public float EndScaleMultiplier = 1.35f;
        public float StartAlpha = 0.45f;
    }

    [Serializable]
    public sealed class FxEventCueSpec {
        public float Timestamp;
        public string Tag;
    }

    [Serializable]
    public sealed class FxAudioCueSpec {
        public float TimeSeconds;
        public string SfxCategory;
        public float Pitch = 1.0f;
        public float Volume = 1.0f;
    }

    [Serializable]
    public sealed class ActorStatusTintSpec {
        public FxTrackSocket TargetSocket;
        public FxActorFeedbackRole Role;
        public Color TintColor;
        public float StartTime;
        public float Duration;
        public string Mode;
        public float Intensity = 1.0f;

        public static FxActorFeedbackRole ResolveRole(FxTrackSocket targetSocket) {
            return targetSocket == FxTrackSocket.TargetFeet || targetSocket == FxTrackSocket.TargetCenter
                ? FxActorFeedbackRole.Target
                : FxActorFeedbackRole.Caster;
        }
    }

    [Serializable]
    public sealed class BoundMeshShellSpec {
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
        public float ShellExtrude;
        public AnimationCurve ExtrudeCurve;
        public float FresnelPower;
        public float PulseSpeed;
        public float DepthFadeDistance;
        public float ScrollSpeedU;
        public float ScrollSpeedV;
        public float NoiseScale;
        public float ErosionAmount;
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
        public float StartTime;
        public float Duration;
        public bool Looping;
        public float AftermathTailDuration;
        public bool AftermathSinkIntoGround;
        public float Alpha;
        public float HdrMultiplier;
        public Vector3 PivotOffset;
        public AnimationCurve ScaleCurve;
        public AnimationCurve ScaleCurveX;
        public AnimationCurve ScaleCurveY;
        public AnimationCurve ScaleCurveZ;
        public AnimationCurve RotationCurveX;
        public AnimationCurve RotationCurveY;
        public AnimationCurve RotationCurveZ;
        public AnimationCurve AlphaCurve;
        public AnimationCurve SweepProgressCurve;
        public AnimationCurve TailProgressCurve;
        public float SweepSoftness;
        public MeshRevealAxis RevealClipAxis;
        public List<OuterShellSpec> OuterShells;
        public PulseEchoSpec PulseEcho;

        public static BoundMeshShellSpec CreateDefault(string name, in FxMeta meta) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("BoundMeshShell name cannot be null or empty.");
            }

            AnimationCurve defaultAlpha = meta.IsLooping
                ? AnimationCurve.Constant(0f, 1f, 1f)
                : new AnimationCurve(
                    new Keyframe(0f, 0.9f),
                    new Keyframe(0.35f, 0.85f),
                    new Keyframe(1f, 0f));

            return new BoundMeshShellSpec {
                Name = name,
                ParentMotionName = string.Empty,
                Socket = FxTrackSocket.DefaultRoot,
                CustomShaderName = string.Empty,
                CustomShaderBlendMode = BlendModeKind.Additive,
                CustomShaderParams = Vector4.zero,
                ColorRole = PaletteColorRole.MidBody,
                HasExplicitColor = false,
                ExplicitColor = Color.white,
                ColorHdrMultiplier = 1.15f,
                HasExplicitColorRole = false,
                CustomShapeName = string.Empty,
                ShapeAccentStrength = 0.5f,
                CustomShape2Name = string.Empty,
                Shape2AccentStrength = 0.5f,
                UvWrapMode = UvWrapMode.TriplanarLocal,
                UvTiling = Vector2.one,
                UvScrollSpeed = Vector2.zero,
                UvSwirlOrWarp = 0f,
                ShellExtrude = 0.025f,
                ExtrudeCurve = null,
                FresnelPower = 2.2f,
                PulseSpeed = 1.2f,
                DepthFadeDistance = 0.35f,
                ScrollSpeedU = 0.35f,
                ScrollSpeedV = 1.2f,
                NoiseScale = 4.0f,
                ErosionAmount = 0.15f,
                FlowStrength = 0f,
                FlowSpeed = 1.0f,
                DarkCoreContrast = 0f,
                TwoSided = false,
                ShadowCasting = ShadowCastingMode.Off,
                ReceiveShadows = false,
                StartTime = 0f,
                Duration = meta.Duration,
                Looping = meta.IsLooping,
                AftermathTailDuration = 0f,
                AftermathSinkIntoGround = false,
                Alpha = 0.85f,
                HdrMultiplier = 1.15f,
                PivotOffset = Vector3.zero,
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
}
