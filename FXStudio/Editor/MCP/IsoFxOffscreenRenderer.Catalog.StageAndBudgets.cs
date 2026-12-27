using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using FxStudio.Editor.Export;
using FxStudio.Editor.Staging;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        private static Dictionary<string, object> BuildBudgetPoliciesCatalog(string filter) {
            var hardErrors = new[] {
                "FX_SIM_WASHED_OUT_COLOR",
                "FX_SIM_ABRUPT_TRACK_POP",
                "FX_SIM_FLOOR_CLIPPING",
                "FX_SIM_DECAL_ZFIGHT",
                "FX_SIM_BEAUTY_INVISIBLE",
                "FX_SIM_HIT_SYNC_EMPTY",
                "FX_SIM_LOOP_SEAM",
                "FX_SIM_COMPILE_FAILED",
                "FX_SIM_DEAD_TRACK",
                "FX_SIM_FROZEN_TRACK",
                "FX_SIM_BOUNDS_MISMATCH",
                "FX_SIM_OVERDRAW_SHADER_UNSUPPORTED",
                "FX_SIM_AOE_ASYMMETRIC_FOOTPRINT"
            };

            var automatedCriticCodes = new[] {
                "FX_SIM_DEAD_TRACK: Track produces zero visible contribution across the entire FX lifetime.",
                "FX_SIM_FROZEN_TRACK: Non-looping dynamic track exhibits no meaningful visual/transform change over its active window.",
                "FX_SIM_BOUNDS_MISMATCH: Simulated FX bounds deviate significantly from Meta.BoundsHintRadius.",
                "FX_SIM_OVERDRAW_SHADER_UNSUPPORTED: Custom shader lacks a compatible Overdraw pass (SubShader LOD 100).",
                "FX_SIM_AOE_ASYMMETRIC_FOOTPRINT: GroundAoE footprint is asymmetric without Meta.AllowAsymmetricGroundFootprint."
            };

            var showcaseAdvisoryCodes = new[] {
                "FX_SIM_DRAWCALL_BUDGET",
                "FX_SIM_EMITTER_BUDGET",
                "FX_SIM_HEIGHT_OCCLUSION",
                "FX_SIM_OVERDRAW_BUDGET",
                "FX_SIM_SOFT_HALO_OVERDRAW",
                "FX_SIM_CUSTOM_SHAPE_BUDGET",
                "FX_SIM_CUSTOM_MESH_BUDGET"
            };

            var microFxExemptions = new[] {
                "Light tier permits up to 4 custom 2D shapes at 256px resolution for crisp combat silhouettes.",
                "Short Impact flash tracks (FxCategory.Impact, ScheduledDuration <= 0.22s, with an AlphaCurve ending at <= 0.15) are exempt from FX_SIM_ABRUPT_TRACK_POP.",
                "IsoStagingRig automatically applies compact measurement camera framing when BoundsHintRadius <= 2.2m so small combat FX are audited accurately at true gameplay scale."
            };

            bool attachAudit = FxAuditPreferences.AttachAuditMessages;
            string gameplayPolicy = attachAudit
                ? "Gameplay tiers enforce fill-rate, draw-call, particle, and height limits."
                : "Optional PreviewWindow audit messages disabled while AttachAuditMessages=false; MCP defaults to FxAuditProfile.Strict and always reports compile, build, and critical asset errors.";

            var auditProfiles = new List<object>();
            foreach (string profileName in Enum.GetNames(typeof(FxAuditProfile))) {
                auditProfiles.Add(profileName);
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "gameplayTiers", new List<object> { "Light", "Standard", "HeroSkill", "HeavyBoss" } },
                { "showcaseTier", "Showcase" },
                { "defaultAuditProfile", FxAuditProfile.Strict.ToString() },
                { "auditProfiles", auditProfiles },
                { "mcpDefaultAutoFrameBounds", true },
                { "attachAuditMessages", attachAudit },
                { "attachAuditMessagesDefault", false },
                { "budgetEnforcement", attachAudit ? "Enabled" : "StrictOnMcp" },
                { "limitsDisabled", !attachAudit },
                { "gameplayPolicy", gameplayPolicy },
                { "showcasePolicy", "Showcase tier provides expanded headroom for cinematic ultimates and classifies soft geometric/draw-call/overdraw thresholds as Info (advisory) rather than blocking errors." },
                { "microFxExemptions", FilterStringList(microFxExemptions, filter) },
                { "automatedCriticCodes", FilterStringList(automatedCriticCodes, filter) },
                {
                    "hardErrorsAlwaysEnforced",
                    FilterStringList(hardErrors, filter)
                },
                {
                    "showcaseSoftAdvisoryCodes",
                    attachAudit ? FilterStringList(showcaseAdvisoryCodes, filter) : new List<object>(0)
                }
            };
        }

        private static Dictionary<string, object> BuildMetricsBudgetsCatalog(string filter) {
            var tiers = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (FxBudgetTier tier in Enum.GetValues(typeof(FxBudgetTier))) {
                string tierName = tier.ToString();
                FxMetricsBudget b = FxMetricsBudget.ForTier(tier);
                bool isAdvisory = FxMetricsBudget.IsAdvisoryBudgetTier(tier);
                if (!string.IsNullOrEmpty(filter) &&
                    !MatchesFilter(tierName, filter) &&
                    !MatchesFilter(isAdvisory ? "Showcase" : "Gameplay", filter) &&
                    !MatchesFilter("budget", filter) &&
                    !MatchesFilter("particles", filter) &&
                    !MatchesFilter("overdraw", filter) &&
                    !MatchesFilter("distortion", filter) &&
                    !MatchesFilter("mesh", filter) &&
                    !MatchesFilter("shape", filter)) {
                    continue;
                }

                tiers[tierName] = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "tierGroup", isAdvisory ? "Showcase" : "Gameplay" },
                    { "softLimitsPolicy", isAdvisory ? "AdvisoryInfo" : "StandardBudget" },
                    { "maxAliveParticles", b.MaxAliveParticles },
                    { "maxEmitters", b.MaxEmitters },
                    { "maxDrawCalls", b.MaxDrawCalls },
                    { "maxOverdrawLayers", b.MaxOverdrawLayers },
                    { "maxHeightY", b.MaxHeightY },
                    { "minFloorY", b.MinFloorY },
                    { "maxCustomShapes2D", b.MaxCustomShapes2D },
                    { "maxCustomShapeResolution", b.MaxCustomShapeResolution },
                    { "maxCustomMeshVertices", b.MaxCustomMeshVertices },
                    { "maxCustomMeshTriangles", b.MaxCustomMeshTriangles },
                    { "maxConcurrentDistortionTracks", b.MaxConcurrentDistortionTracks }
                };
            }

            return tiers;
        }

        private static Dictionary<string, object> BuildStageProfilesCatalog(string filter) {
            PreviewStageProfile loaded = AssetDatabase.LoadAssetAtPath<PreviewStageProfile>(PreviewStageProfile.DefaultAssetPath);
            bool ownsTransient = loaded == null;
            PreviewStageProfile profile = ownsTransient ? PreviewStageProfile.CreateDefaultTransient() : loaded;

            try {
                StageLightingPreset[] presetList = {
                    StageLightingPreset.NeutralStudio,
                    StageLightingPreset.DarkDungeon,
                    StageLightingPreset.BrightDaylight,
                    StageLightingPreset.CinematicArena,
                    StageLightingPreset.VoidShowcase,
                    StageLightingPreset.StylizedGlow,
                    StageLightingPreset.MatteStoneArena
                };

                var lightingPresets = new Dictionary<string, object>(StringComparer.Ordinal);
                for (int i = 0; i < presetList.Length; i++) {
                    StageLightingPreset preset = presetList[i];
                    string name = preset.ToString();
                    if (!string.IsNullOrEmpty(filter) &&
                        !MatchesFilter(name, filter) &&
                        !MatchesFilter("lighting", filter) &&
                        !MatchesFilter("stage", filter)) {
                        continue;
                    }

                    StageLightingSettings s = profile.GetLightingSettings(preset);
                    lightingPresets[name] = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "backgroundColor", ColorToHex(s.BackgroundColor) },
                        { "floorBaseColor", ColorToHex(s.FloorBaseColor) },
                        { "keyLightColor", ColorToHex(s.KeyLightColor) },
                        { "keyLightIntensity", s.KeyLightIntensity },
                        { "keyLightEuler", new List<object> { s.KeyLightEuler.x, s.KeyLightEuler.y, s.KeyLightEuler.z } },
                        { "fillLightColor", ColorToHex(s.FillLightColor) },
                        { "fillLightIntensity", s.FillLightIntensity },
                        { "bloomIntensity", s.BloomIntensity },
                        { "bloomThreshold", s.BloomThreshold },
                        { "bloomScatter", s.BloomScatter },
                        { "floorReflectivity", s.FloorReflectivity },
                        { "floorSmoothness", s.FloorSmoothness },
                        { "floorGridOpacity", s.FloorGridOpacity },
                        { "arenaCircleRadius", s.ArenaCircleRadius },
                        { "vignetteIntensity", s.VignetteIntensity }
                    };
                }

                return new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "assetPath", PreviewStageProfile.DefaultAssetPath },
                    { "isAssetLoaded", !ownsTransient },
                    { "floorSizeMeters", profile.FloorSizeMeters },
                    { "mcpDefaultAutoFrameBounds", true },
                    { "mcpDefaultAuditProfile", FxAuditProfile.Strict.ToString() },
                    {
                        "cameraDefaults",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "topDownIsoPitchDegrees", profile.TopDownIsoPitchDegrees },
                            { "topDownIsoYawDegrees", profile.TopDownIsoYawDegrees },
                            { "ewnsPitchDegrees", profile.EwnsPitchDegrees },
                            { "playerPovPitchDegrees", profile.PlayerPovPitchDegrees },
                            { "showcasePitchDegrees", profile.ShowcasePitchDegrees },
                            { "showcaseYawDegrees", profile.ShowcaseYawDegrees },
                            { "showcaseFov", profile.ShowcaseFov },
                            { "perspectiveFov", profile.PerspectiveFov },
                            { "defaultCameraDistance", profile.DefaultCameraDistance },
                            { "orthoHalfHeight", profile.OrthoHalfHeight },
                            { "focusOffset", new List<object> { profile.FocusOffset.x, profile.FocusOffset.y, profile.FocusOffset.z } }
                        }
                    },
                    {
                        "dummySpacing",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "combatCompactMeters", PreviewStageProfile.CombatCompactDummyDistance },
                            { "showcaseWideMeters", PreviewStageProfile.ShowcaseWideDummyDistance },
                            { "activeDummyDistanceMeters", profile.ActiveDummyDistance },
                            { "casterLocalPosition", new List<object> { profile.CasterLocalPosition.x, profile.CasterLocalPosition.y, profile.CasterLocalPosition.z } },
                            { "targetLocalPosition", new List<object> { profile.TargetLocalPosition.x, profile.TargetLocalPosition.y, profile.TargetLocalPosition.z } }
                        }
                    },
                    {
                        "autoFrameLimits",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "mcpDefaultAutoFrameBounds", true },
                            { "defaultFramingMode", profile.DefaultFramingMode.ToString() },
                            { "safetyMargin", profile.AutoFrameSafetyMargin },
                            { "minDistance", profile.AutoFrameMinDistance },
                            { "maxDistance", profile.AutoFrameMaxDistance },
                            { "allowVerticalSkyPierce", profile.AutoFrameAllowVerticalSkyPierce },
                            { "maxVerticalFitHeight", profile.AutoFrameMaxVerticalFitHeight }
                        }
                    },
                    {
                        "postProcessing",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "enablePostProcessing", profile.EnablePostProcessing },
                            { "enableBloom", profile.EnableBloom },
                            { "enableAcesTonemapping", profile.EnableAcesTonemapping },
                            { "defaultBloomScatter", profile.DefaultBloomScatter },
                            { "defaultAntiAliasing", profile.DefaultAntiAliasing.ToString() }
                        }
                    },
                    { "lightingPresets", lightingPresets },
                    {
                        "presetNotes",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            {
                                "MatteStoneArena",
                                "FxPreviewStage.MatteStoneArena: matte flagstone arena floor, crisp directional shadows, 44deg FOV, and minimal bloom for lit/PBR VFX inspection."
                            }
                        }
                    }
                };
            } finally {
                if (ownsTransient && profile != null) {
                    UnityEngine.Object.DestroyImmediate(profile);
                }
            }
        }

        private static Dictionary<string, object> BuildEnumsCatalog(string filter) {
            var dslEnums = new Dictionary<string, object>(StringComparer.Ordinal);
            var dslEnumNamespaces = new Dictionary<string, object>(StringComparer.Ordinal);
            AddFilteredEnum(dslEnums, "FxCategory", typeof(FxCategory), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxAnchorMode", typeof(FxAnchorMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxTrackSocket", typeof(FxTrackSocket), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxActorFeedbackRole", typeof(FxActorFeedbackRole), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxActorFeedbackPhase", typeof(FxActorFeedbackPhase), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxBudgetTier", typeof(FxBudgetTier), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxPreviewStage", typeof(FxPreviewStage), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxPreviewMode", typeof(FxPreviewMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxPreviewFraming", typeof(FxPreviewFraming), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxSfxCategory", typeof(FxSfxCategory), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "PaletteColorRole", typeof(PaletteColorRole), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "IsometricAlignMode", typeof(IsometricAlignMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "EmissionShapeKind", typeof(EmissionShapeKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "EmitterSpawnMode", typeof(EmitterSpawnMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "MotionPathKind", typeof(MotionPathKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "BlendModeKind", typeof(BlendModeKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "DecalShape", typeof(DecalShape), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "DecalWipeMode", typeof(DecalWipeMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "TrailMotionKind", typeof(TrailMotionKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "RibbonGeometryMode", typeof(RibbonGeometryMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "BeamGeometryMode", typeof(BeamGeometryMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "BeamAnchorEndpoint", typeof(BeamAnchorEndpoint), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "Mesh3DShape", typeof(Mesh3DShape), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "MeshAxis", typeof(MeshAxis), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "MeshRevealAxis", typeof(MeshRevealAxis), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "UvWrapMode", typeof(UvWrapMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ActPreset", typeof(ActPreset), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "FxChannelId", typeof(FxChannelId), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ShapeCombineOp", typeof(ShapeCombineOp), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "Shape2DChannelMode", typeof(Shape2DChannelMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "Shape2DCommandKind", typeof(Shape2DCommandKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "CustomMesh3DCommandKind", typeof(CustomMesh3DCommandKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ArrayLayoutKind", typeof(ArrayLayoutKind), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ArrayMeshVariantMode", typeof(ArrayMeshVariantMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ArrayOrientationMode", typeof(ArrayOrientationMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ArrayTravelSpace", typeof(ArrayTravelSpace), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "ArrayPerItemColorMode", typeof(ArrayPerItemColorMode), filter, dslEnumNamespaces);
            AddFilteredEnum(dslEnums, "GpuFieldFillMode", typeof(GpuFieldFillMode), filter, dslEnumNamespaces);

            var mcpEnums = new Dictionary<string, object>(StringComparer.Ordinal);
            AddFilteredEnum(mcpEnums, "FxAuditProfile", typeof(FxAuditProfile), filter);
            AddFilteredEnum(mcpEnums, "CapturePerspectiveGroup", typeof(CapturePerspectiveGroup), filter);
            AddFilteredEnum(mcpEnums, "StageLightingPreset", typeof(StageLightingPreset), filter);
            AddFilteredEnum(mcpEnums, "StageDiagnosticMode", typeof(StageDiagnosticMode), filter);
            AddFilteredEnum(mcpEnums, "StageAntiAliasingMode", typeof(StageAntiAliasingMode), filter);
            AddFilteredEnum(mcpEnums, "FxVideoExportMode", typeof(FxVideoExportMode), filter);
            AddFilteredEnum(mcpEnums, "FxScaffoldTemplateType", typeof(FxScaffoldTemplateType), filter);

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "dslEnums", dslEnums },
                { "dslEnumNamespaces", dslEnumNamespaces },
                { "mcpEnums", mcpEnums }
            };
        }

        private static void AddFilteredEnum(
            Dictionary<string, object> dest,
            string enumName,
            Type enumType,
            string filter,
            Dictionary<string, object> enumNamespaces = null) {
            if (AddFilteredStringValues(dest, enumName, Enum.GetNames(enumType), filter) &&
                enumNamespaces != null) {
                enumNamespaces[enumName] = enumType.Namespace ?? string.Empty;
            }
        }

        private static bool AddFilteredStringValues(
            Dictionary<string, object> dest,
            string name,
            string[] values,
            string filter) {
            bool nameMatches = MatchesFilter(name, filter);
            var list = new List<object>(values.Length);
            for (int i = 0; i < values.Length; i++) {
                if (nameMatches || MatchesFilter(values[i], filter)) {
                    list.Add(values[i]);
                }
            }

            if (list.Count > 0) {
                dest[name] = list;
                return true;
            }

            return false;
        }
    }
}
