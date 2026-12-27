using System;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Editor.Staging {
    public enum StageLightingPreset {
        NeutralStudio = 0,
        DarkDungeon = 1,
        BrightDaylight = 2,
        CinematicArena = 3,
        VoidShowcase = 4,
        StylizedGlow = 5,
        MatteStoneArena = 6,
        Auto = 100
    }

    public enum StagePerspective {
        TopDownIso = 0,
        EWNS_East = 1,
        EWNS_West = 2,
        EWNS_North = 3,
        EWNS_South = 4,
        PlayerPOV = 5,
        TopOrthographic = 6,
        SideElevation = 7,
        CinematicShowcase = 8
    }

    public enum StageDiagnosticMode {
        Beauty = 0,
        OverdrawHeatmap = 1,
        BoundsWireframe = 2,
        TrackAttribution = 3
    }

    public enum FxCameraFramingMode {
        AutoFitBounds = 0,
        FixedDistance = 1
    }

    public enum DummySpacingPreset {
        CombatCompact = 0,
        ShowcaseWide = 1
    }

    public enum StageAntiAliasingMode {
        None = 0,
        Msaa4x = 1,
        Smaa = 2,
        Ssaa2x = 3
    }

    [Serializable]
    public struct StageLightingSettings {
        public Color BackgroundColor;
        public Color FloorBaseColor;
        public Color FloorGridColor;
        public Color FloorSubGridColor;
        public Color FloorAxisColor;
        public Color FloorRingColor;
        public Color KeyLightColor;
        public float KeyLightIntensity;
        public Vector3 KeyLightEuler;
        public Color FillLightColor;
        public float FillLightIntensity;
        public Color AmbientLightColor;
        public float BloomIntensity;
        public float BloomThreshold;
        public float BloomScatter;
        public float FloorReflectivity;
        public float FloorSmoothness;
        public float FloorGridOpacity;
        public float ArenaCircleRadius;
        public float VignetteIntensity;
        public float FloorStonePattern;
        public bool ReceiveRealtimeShadows;
        public float PreferredFov;
        public Color AmbientSkyColor;
        public Color AmbientGroundColor;
    }

    [CreateAssetMenu(menuName = "FxStudio/Preview Stage Profile", fileName = "PreviewStageProfile")]
    public sealed class PreviewStageProfile : ScriptableObject {
        public const string DefaultAssetPath = "Assets/External/FxStudio/Editor/Assets/PreviewStageProfile.asset";
        public const string DefaultDummyPrefabPath = "Assets/External/FxStudio/Editor/Assets/DummyRig.prefab";
        public const float CombatCompactDummyDistance = 1.90f;
        public const float ShowcaseWideDummyDistance = 3.00f;

        [Header("Stage Geometry")]
        [Min(8f)]
        public float FloorSizeMeters = 24f;

        [Header("Camera Defaults")]
        [Range(25f, 75f)]
        public float TopDownIsoPitchDegrees = 48f;
        public float TopDownIsoYawDegrees = 45f;
        [Range(15f, 65f)]
        public float EwnsPitchDegrees = 32f;
        [Range(10f, 50f)]
        public float PlayerPovPitchDegrees = 24f;
        [Range(10f, 60f)]
        public float ShowcasePitchDegrees = 28f;
        public float ShowcaseYawDegrees = 38f;
        [Range(24f, 68f)]
        public float ShowcaseFov = 46f;
        [Min(2f)]
        public float DefaultCameraDistance = 8.0f;
        [Range(20f, 60f)]
        public float PerspectiveFov = 34f;
        [Min(1f)]
        public float OrthoHalfHeight = 4.5f;
        public Vector3 FocusOffset = new Vector3(0f, 0.75f, 0f);

        [Header("Auto-Framing & Anti-Aliasing")]
        public FxCameraFramingMode DefaultFramingMode = FxCameraFramingMode.AutoFitBounds;
        [Range(0.05f, 0.40f)]
        public float AutoFrameSafetyMargin = 0.18f;
        [Min(2.5f)]
        public float AutoFrameMinDistance = 3.5f;
        [Min(6.0f)]
        public float AutoFrameMaxDistance = 32.0f;
        public bool AutoFrameAllowVerticalSkyPierce = true;
        [Min(2.5f)]
        public float AutoFrameMaxVerticalFitHeight = 4.2f;
        public StageAntiAliasingMode DefaultAntiAliasing = StageAntiAliasingMode.Msaa4x;

        [Header("URP Post-Processing")]
        public bool EnablePostProcessing = true;
        public bool EnableBloom = true;
        public bool EnableAcesTonemapping = true;
        [Range(0.20f, 0.85f)]
        public float DefaultBloomScatter = 0.52f;

        [Header("Dummy Rig")]
        public Vector3 CasterLocalPosition = Vector3.zero;
        public Vector3 TargetLocalPosition = new Vector3(0f, 0f, CombatCompactDummyDistance);
        public Color CasterMatteColor = new Color(0.54f, 0.57f, 0.61f, 1f);
        public Color TargetMatteColor = new Color(0.44f, 0.42f, 0.46f, 1f);

        [Header("Lighting Presets")]
        public StageLightingSettings NeutralStudio = CreateDefaultNeutralStudioSettings();
        public StageLightingSettings DarkDungeon = CreateDefaultDarkDungeonSettings();
        public StageLightingSettings BrightDaylight = CreateDefaultBrightDaylightSettings();
        public StageLightingSettings CinematicArena = CreateDefaultCinematicArenaSettings();
        public StageLightingSettings VoidShowcase = CreateDefaultVoidShowcaseSettings();
        public StageLightingSettings StylizedGlow = CreateDefaultStylizedGlowSettings();
        public StageLightingSettings MatteStoneArena = CreateDefaultMatteStoneArenaSettings();

        public static StageLightingSettings CreateDefaultNeutralStudioSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.030f, 0.034f, 0.045f, 1f),
                FloorBaseColor = new Color(0.044f, 0.049f, 0.064f, 1f),
                FloorGridColor = new Color(0.110f, 0.124f, 0.156f, 1f),
                FloorSubGridColor = new Color(0.068f, 0.078f, 0.098f, 1f),
                FloorAxisColor = new Color(0.155f, 0.178f, 0.222f, 1f),
                FloorRingColor = new Color(0.190f, 0.238f, 0.312f, 1f),
                KeyLightColor = new Color(0.98f, 0.96f, 0.94f, 1f),
                KeyLightIntensity = 1.05f,
                KeyLightEuler = new Vector3(52f, 32f, 0f),
                FillLightColor = new Color(0.56f, 0.68f, 0.88f, 1f),
                FillLightIntensity = 0.38f,
                AmbientLightColor = new Color(0.11f, 0.125f, 0.16f, 1f),
                BloomIntensity = 0.44f,
                BloomThreshold = 0.90f,
                BloomScatter = 0.52f,
                FloorReflectivity = 0f,
                FloorSmoothness = 0.28f,
                FloorGridOpacity = 0.34f,
                ArenaCircleRadius = 0f,
                VignetteIntensity = 0f,
                FloorStonePattern = 0f,
                ReceiveRealtimeShadows = true,
                PreferredFov = 0f
            };
        }

        public static StageLightingSettings CreateDefaultDarkDungeonSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.024f, 0.028f, 0.040f, 1f),
                FloorBaseColor = new Color(0.038f, 0.044f, 0.060f, 1f),
                FloorGridColor = new Color(0.105f, 0.120f, 0.155f, 1f),
                FloorSubGridColor = new Color(0.062f, 0.072f, 0.095f, 1f),
                FloorAxisColor = new Color(0.155f, 0.180f, 0.230f, 1f),
                FloorRingColor = new Color(0.205f, 0.260f, 0.345f, 1f),
                KeyLightColor = new Color(0.84f, 0.88f, 1.0f, 1f),
                KeyLightIntensity = 0.75f,
                KeyLightEuler = new Vector3(58f, 25f, 0f),
                FillLightColor = new Color(0.42f, 0.52f, 0.76f, 1f),
                FillLightIntensity = 0.28f,
                AmbientLightColor = new Color(0.08f, 0.09f, 0.13f, 1f),
                BloomIntensity = 0.48f,
                BloomThreshold = 0.86f,
                BloomScatter = 0.54f,
                FloorReflectivity = 0f,
                FloorSmoothness = 0.28f,
                FloorGridOpacity = 0.32f,
                ArenaCircleRadius = 0f,
                VignetteIntensity = 0f
            };
        }

        public static StageLightingSettings CreateDefaultBrightDaylightSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.42f, 0.50f, 0.60f, 1f),
                FloorBaseColor = new Color(0.34f, 0.35f, 0.36f, 1f),
                FloorGridColor = new Color(0.46f, 0.48f, 0.50f, 1f),
                FloorSubGridColor = new Color(0.38f, 0.39f, 0.41f, 1f),
                FloorAxisColor = new Color(0.56f, 0.58f, 0.60f, 1f),
                FloorRingColor = new Color(0.65f, 0.70f, 0.76f, 1f),
                KeyLightColor = new Color(1.0f, 0.96f, 0.88f, 1f),
                KeyLightIntensity = 2.0f,
                KeyLightEuler = new Vector3(48f, 40f, 0f),
                FillLightColor = new Color(0.75f, 0.86f, 1.0f, 1f),
                FillLightIntensity = 0.80f,
                AmbientLightColor = new Color(0.40f, 0.44f, 0.48f, 1f),
                BloomIntensity = 0.30f,
                BloomThreshold = 1.05f,
                BloomScatter = 0.50f,
                FloorReflectivity = 0f,
                FloorSmoothness = 0.25f,
                FloorGridOpacity = 0.65f,
                ArenaCircleRadius = 0f,
                VignetteIntensity = 0f
            };
        }

        public static StageLightingSettings CreateDefaultCinematicArenaSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.018f, 0.022f, 0.032f, 1f),
                FloorBaseColor = new Color(0.034f, 0.040f, 0.054f, 1f),
                FloorGridColor = new Color(0.090f, 0.106f, 0.140f, 1f),
                FloorSubGridColor = new Color(0.054f, 0.064f, 0.085f, 1f),
                FloorAxisColor = new Color(0.140f, 0.165f, 0.215f, 1f),
                FloorRingColor = new Color(0.240f, 0.310f, 0.420f, 1f),
                KeyLightColor = new Color(0.88f, 0.92f, 1.0f, 1f),
                KeyLightIntensity = 0.92f,
                KeyLightEuler = new Vector3(54f, 28f, 0f),
                FillLightColor = new Color(0.36f, 0.48f, 0.72f, 1f),
                FillLightIntensity = 0.38f,
                AmbientLightColor = new Color(0.07f, 0.085f, 0.12f, 1f),
                BloomIntensity = 0.46f,
                BloomThreshold = 0.88f,
                BloomScatter = 0.54f,
                FloorReflectivity = 0.48f,
                FloorSmoothness = 0.68f,
                FloorGridOpacity = 0.22f,
                ArenaCircleRadius = 4.2f,
                VignetteIntensity = 0.22f,
                FloorStonePattern = 0f,
                ReceiveRealtimeShadows = true,
                PreferredFov = 0f
            };
        }

        public static StageLightingSettings CreateDefaultVoidShowcaseSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.012f, 0.020f, 0.047f, 1f),
                FloorBaseColor = new Color(0.016f, 0.022f, 0.040f, 1f),
                FloorGridColor = new Color(0.04f, 0.06f, 0.11f, 1f),
                FloorSubGridColor = new Color(0.025f, 0.036f, 0.068f, 1f),
                FloorAxisColor = new Color(0.06f, 0.09f, 0.16f, 1f),
                FloorRingColor = new Color(0.11f, 0.16f, 0.28f, 1f),
                KeyLightColor = new Color(0.70f, 0.78f, 0.96f, 1f),
                KeyLightIntensity = 0.35f,
                KeyLightEuler = new Vector3(54f, 28f, 0f),
                FillLightColor = new Color(0.32f, 0.42f, 0.68f, 1f),
                FillLightIntensity = 0.14f,
                AmbientLightColor = new Color(0.04f, 0.05f, 0.09f, 1f),
                BloomIntensity = 0.46f,
                BloomThreshold = 0.85f,
                BloomScatter = 0.56f,
                FloorReflectivity = 0.55f,
                FloorSmoothness = 0.78f,
                FloorGridOpacity = 0f,
                ArenaCircleRadius = 0f,
                VignetteIntensity = 0.26f
            };
        }

        public static StageLightingSettings CreateDefaultStylizedGlowSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.039f, 0.051f, 0.078f, 1f),
                FloorBaseColor = new Color(0.063f, 0.075f, 0.110f, 1f),
                FloorGridColor = new Color(0.110f, 0.130f, 0.180f, 1f),
                FloorSubGridColor = new Color(0.078f, 0.092f, 0.130f, 1f),
                FloorAxisColor = new Color(0.165f, 0.195f, 0.265f, 1f),
                FloorRingColor = new Color(0.240f, 0.300f, 0.420f, 1f),
                KeyLightColor = new Color(0.86f, 0.90f, 1.0f, 1f),
                KeyLightIntensity = 0.65f,
                KeyLightEuler = new Vector3(52f, 32f, 0f),
                FillLightColor = new Color(0.45f, 0.56f, 0.82f, 1f),
                FillLightIntensity = 0.30f,
                AmbientLightColor = new Color(0.06f, 0.075f, 0.11f, 1f),
                BloomIntensity = 0.72f,
                BloomThreshold = 0.50f,
                BloomScatter = 0.48f,
                FloorReflectivity = 0.18f,
                FloorSmoothness = 0.46f,
                FloorGridOpacity = 0.24f,
                ArenaCircleRadius = 0f,
                VignetteIntensity = 0.16f
            };
        }

        public static StageLightingSettings CreateDefaultMatteStoneArenaSettings() {
            return new StageLightingSettings {
                BackgroundColor = new Color(0.0627f, 0.0745f, 0.0980f, 1f),
                FloorBaseColor = new Color(0.1216f, 0.1373f, 0.1725f, 1f),
                FloorGridColor = new Color(0.180f, 0.204f, 0.259f, 1f),
                FloorSubGridColor = new Color(0.149f, 0.169f, 0.212f, 1f),
                FloorAxisColor = new Color(0.220f, 0.251f, 0.314f, 1f),
                FloorRingColor = new Color(0.275f, 0.322f, 0.408f, 1f),
                KeyLightColor = new Color(1.000f, 0.9451f, 0.8627f, 1f),
                KeyLightIntensity = 2.1f,
                KeyLightEuler = new Vector3(52f, 32f, 0f),
                FillLightColor = new Color(0.3333f, 0.5333f, 0.8000f, 1f),
                FillLightIntensity = 0.85f,
                AmbientLightColor = new Color(0.28f, 0.30f, 0.34f, 1f),
                AmbientSkyColor = new Color(0.5333f, 0.6588f, 0.8000f, 1f),
                AmbientGroundColor = new Color(0.1490f, 0.1255f, 0.1020f, 1f),
                BloomIntensity = 0.08f,
                BloomThreshold = 1.25f,
                BloomScatter = 0.42f,
                FloorReflectivity = 0.0f,
                FloorSmoothness = 0.08f,
                FloorGridOpacity = 0.25f,
                FloorStonePattern = 1.0f,
                ReceiveRealtimeShadows = true,
                PreferredFov = 44f,
                ArenaCircleRadius = 0f,
                VignetteIntensity = 0.08f
            };
        }

        public float ActiveDummyDistance {
            get {
                Vector2 delta = new Vector2(
                    TargetLocalPosition.x - CasterLocalPosition.x,
                    TargetLocalPosition.z - CasterLocalPosition.z);
                return delta.magnitude;
            }
        }

        public static float ResolveDummySpacingDistance(DummySpacingPreset preset) {
            return preset switch {
                DummySpacingPreset.CombatCompact => CombatCompactDummyDistance,
                DummySpacingPreset.ShowcaseWide => ShowcaseWideDummyDistance,
                _ => throw new FxStudioBuildException($"Unsupported DummySpacingPreset '{preset}'.")
            };
        }

        public void ResetToDefaults() {
            FloorSizeMeters = 24f;
            TopDownIsoPitchDegrees = 48f;
            TopDownIsoYawDegrees = 45f;
            EwnsPitchDegrees = 32f;
            PlayerPovPitchDegrees = 24f;
            ShowcasePitchDegrees = 28f;
            ShowcaseYawDegrees = 38f;
            ShowcaseFov = 46f;
            DefaultCameraDistance = 8.0f;
            PerspectiveFov = 34f;
            OrthoHalfHeight = 4.5f;
            FocusOffset = new Vector3(0f, 0.75f, 0f);
            DefaultFramingMode = FxCameraFramingMode.AutoFitBounds;
            AutoFrameSafetyMargin = 0.18f;
            AutoFrameMinDistance = 3.5f;
            AutoFrameMaxDistance = 32.0f;
            AutoFrameAllowVerticalSkyPierce = true;
            AutoFrameMaxVerticalFitHeight = 4.2f;
            DefaultAntiAliasing = StageAntiAliasingMode.Msaa4x;
            EnablePostProcessing = true;
            EnableBloom = true;
            EnableAcesTonemapping = true;
            DefaultBloomScatter = 0.52f;
            CasterLocalPosition = Vector3.zero;
            TargetLocalPosition = new Vector3(0f, 0f, CombatCompactDummyDistance);
            CasterMatteColor = new Color(0.54f, 0.57f, 0.61f, 1f);
            TargetMatteColor = new Color(0.44f, 0.42f, 0.46f, 1f);
            NeutralStudio = CreateDefaultNeutralStudioSettings();
            DarkDungeon = CreateDefaultDarkDungeonSettings();
            BrightDaylight = CreateDefaultBrightDaylightSettings();
            CinematicArena = CreateDefaultCinematicArenaSettings();
            VoidShowcase = CreateDefaultVoidShowcaseSettings();
            StylizedGlow = CreateDefaultStylizedGlowSettings();
            MatteStoneArena = CreateDefaultMatteStoneArenaSettings();
        }

        public StageLightingSettings GetLightingSettings(StageLightingPreset preset) {
            StageLightingSettings s;
            switch (preset) {
                case StageLightingPreset.Auto:
                case StageLightingPreset.NeutralStudio:
                    s = NeutralStudio;
                    break;
                case StageLightingPreset.DarkDungeon:
                    s = DarkDungeon;
                    break;
                case StageLightingPreset.BrightDaylight:
                    s = BrightDaylight;
                    break;
                case StageLightingPreset.CinematicArena:
                    s = CinematicArena;
                    if (s.FloorBaseColor.a <= 0.001f && s.KeyLightIntensity <= 0.001f) {
                        s = CreateDefaultCinematicArenaSettings();
                    }

                    break;
                case StageLightingPreset.VoidShowcase:
                    s = VoidShowcase;
                    if (s.FloorBaseColor.a <= 0.001f && s.KeyLightIntensity <= 0.001f) {
                        s = CreateDefaultVoidShowcaseSettings();
                    }

                    break;
                case StageLightingPreset.StylizedGlow:
                    s = StylizedGlow;
                    if (s.FloorBaseColor.a <= 0.001f && s.KeyLightIntensity <= 0.001f) {
                        s = CreateDefaultStylizedGlowSettings();
                    }

                    break;
                case StageLightingPreset.MatteStoneArena:
                    s = MatteStoneArena;
                    if (s.FloorBaseColor.a <= 0.001f && s.KeyLightIntensity <= 0.001f) {
                        s = CreateDefaultMatteStoneArenaSettings();
                    }

                    break;
                default:
                    throw new FxStudioBuildException(
                        $"Unknown StageLightingPreset '{preset}'. Valid presets: NeutralStudio, DarkDungeon, BrightDaylight, CinematicArena, VoidShowcase, StylizedGlow, MatteStoneArena.");
            }

            if (s.BloomScatter <= 0.001f) {
                s.BloomScatter = DefaultBloomScatter > 0.001f ? Mathf.Clamp(DefaultBloomScatter, 0.20f, 0.85f) : 0.52f;
            }

            if (s.BloomThreshold <= 0.001f) {
                s.BloomThreshold = 0.86f;
            }

            if (s.FloorGridOpacity <= 0.001f && s.ArenaCircleRadius <= 0.001f && s.FloorReflectivity <= 0.001f) {
                s.FloorGridOpacity = 0.38f;
                if (s.FloorSmoothness <= 0.001f) {
                    s.FloorSmoothness = 0.30f;
                }
            }

            return s;
        }

        public static PreviewStageProfile CreateDefaultTransient() {
            var profile = CreateInstance<PreviewStageProfile>();
            profile.name = "PreviewStageProfile_Transient";
            profile.hideFlags = HideFlags.HideAndDontSave;
            return profile;
        }
    }
}
