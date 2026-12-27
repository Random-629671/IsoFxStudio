using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using FxStudio.Editor.Staging;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        private static readonly string[] ValidCatalogSections = {
            "builders",
            "shaders",
            "meshes",
            "shapes",
            "scripting",
            "budgets",
            "stage",
            "recipes"
        };

        public static string InspectApiAndCatalog(
            string query = null,
            string section = null) {
            string filter = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim();
            HashSet<string> requestedSections = ParseRequestedSections(
                section,
                out string normalizedSection,
                out bool isIndexOnly,
                out bool includeAll);

            var availableSections = new List<object>(ValidCatalogSections.Length);
            for (int i = 0; i < ValidCatalogSections.Length; i++) {
                availableSections.Add(ValidCatalogSections[i]);
            }

            var requiredUsings = new List<object>(IsoFxScaffolder.RequiredStarterUsings.Length);
            for (int i = 0; i < IsoFxScaffolder.RequiredStarterUsings.Length; i++) {
                requiredUsings.Add(IsoFxScaffolder.RequiredStarterUsings[i]);
            }

            var root = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "section", normalizedSection },
                { "sections", availableSections },
                { "definitionsDirectory", IsoFxStaticAuditor.DefaultDefinitionsDirectory },
                {
                    "shaderPolicy",
                    "Local .fxshader.hlsl (single) or .fxshaders.hlsl (multi-shader: '// @SharedCommon' + '// @Shader <Name>') in Definitions/<FxClassName>/. Bind via .CustomShader(\"<SnippetName>\", BlendModeKind.<Mode>). Unlit: half4 EvaluateCustomFx(FxFragInput i). Lit PBR ('// @Lighting Lit' + '// @SurfaceMode PBR'): void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) using FxInitPbrSurface(...). Prefer FxComposeBlendOutput(hdrRgb, mask)."
                },
                { "requiredUsings", requiredUsings }
            };

            if (!string.IsNullOrEmpty(filter)) {
                root["query"] = filter;
            }

            if (isIndexOnly && string.IsNullOrEmpty(filter)) {
                Dictionary<string, object> enumCatalog = BuildEnumsCatalog(string.Empty);
                if (enumCatalog.TryGetValue("dslEnumNamespaces", out object nsMap)) {
                    root["dslEnumNamespaces"] = nsMap;
                }

                root["toolGroups"] = BuildToolGroupsCatalog(string.Empty);
                root["workflow"] = new List<object> {
                    "1. scaffold_fx { name, category?, templateType?, overwrite? }",
                    "2. write_fx_assets_batch (atomic edit) -> compile_and_audit { fxId }",
                    "3. captureTimelineStrip / captureAll / capture_window { fxId, autoFrameBounds: true } (inspect with get_fx_status { fxId, auditProfile: 'Strict' })",
                    "4. bake_prefab { fxId } (or export_comparison_video / export_debug / export_showcase_reel)"
                };
                root["hint"] = "Pass section='builders'|'shaders'|'meshes'|'shapes'|'scripting'|'budgets'|'stage'|'recipes' (comma-separated or 'all') or query='<term>'. section='builders' returns only DSL builders + ergonomic archetype helpers.";
                return FxJson.Stringify(root, pretty: false);
            }

            bool isQuerySearchWithoutSection = isIndexOnly && !string.IsNullOrEmpty(filter);
            bool includeBuilders = includeAll || requestedSections.Contains("builders") || isQuerySearchWithoutSection;
            bool includeShaders = includeAll || requestedSections.Contains("shaders") || isQuerySearchWithoutSection;
            bool includeMeshes = includeAll || requestedSections.Contains("meshes") || isQuerySearchWithoutSection;
            bool includeShapes = includeAll || requestedSections.Contains("shapes") || isQuerySearchWithoutSection;
            bool includeScripting = includeAll || requestedSections.Contains("scripting") || isQuerySearchWithoutSection;
            bool includeStage = includeAll || requestedSections.Contains("stage") || isQuerySearchWithoutSection;
            bool includeRecipes = includeAll || requestedSections.Contains("recipes") || isQuerySearchWithoutSection;
            bool attachAudit = FxAuditPreferences.AttachAuditMessages;
            bool includeBudgets = requestedSections.Contains("budgets") ||
                                  (includeAll && attachAudit) ||
                                  (isQuerySearchWithoutSection && MatchesBudgetQuery(filter));

            if (includeBuilders) {
                root["dslBuilders"] = BuildDslBuildersCatalog(filter);
                root["archetypeHelpers"] = BuildArchetypeHelpersCatalog(filter);
            }

            if (includeAll || isQuerySearchWithoutSection) {
                root["endpoints"] = BuildCustomDirectoryInfoCatalog(filter);
                root["toolGroups"] = BuildToolGroupsCatalog(filter);
            } else if (includeStage) {
                root["toolGroups"] = BuildToolGroupsCatalog(filter);
            }

            if (includeStage || includeShaders || includeAll) {
                root["authoringGuidelines"] = BuildAuthoringGuidelinesCatalog(filter);
            }

            if (includeScripting) {
                root["scripting"] = BuildScriptingCatalog(filter);
            }

            if (includeShaders) {
                root["customShaderSandbox"] = BuildCustomShaderSandboxCatalog(filter);
            }

            if (includeShapes) {
                root["customShape2DBuilder"] = BuildCustomShape2DBuilderCatalog(filter);
                root["svgPathSubset"] = BuildSvgPathSubsetCatalog(filter);
            }

            if (includeMeshes) {
                root["customMesh3DBuilder"] = BuildCustomMesh3DBuilderCatalog(filter);
            }

            if (includeStage) {
                root["stageProfiles"] = BuildStageProfilesCatalog(filter);
            }

            if (includeAll || isQuerySearchWithoutSection) {
                root["enums"] = BuildEnumsCatalog(filter);
            }

            if (includeBudgets) {
                root["budgetPolicies"] = BuildBudgetPoliciesCatalog(filter);
                root["fxMetricsBudgets"] = BuildMetricsBudgetsCatalog(filter);
            }

            if (includeRecipes) {
                root["quickRecipes"] = BuildQuickRecipesCatalog(filter);
            }

            return FxJson.Stringify(root, pretty: false);
        }

        private static HashSet<string> ParseRequestedSections(
            string rawSection,
            out string normalizedSection,
            out bool isIndexOnly,
            out bool includeAll) {
            var requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(rawSection)) {
                isIndexOnly = true;
                includeAll = false;
                normalizedSection = "index";
                return requested;
            }

            var validSet = new HashSet<string>(ValidCatalogSections, StringComparer.OrdinalIgnoreCase);
            var orderedTokens = new List<string>();
            bool sawAll = false;

            string[] tokens = rawSection.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++) {
                string trimmed = tokens[i].Trim();
                if (trimmed.Length == 0) {
                    continue;
                }

                string lower = trimmed.ToLowerInvariant();
                if (string.Equals(lower, "all", StringComparison.Ordinal)) {
                    sawAll = true;
                    continue;
                }

                string canonical = lower switch {
                    "stageprofiles" => "stage",
                    "stage_profiles" => "stage",
                    "fxmetricsbudgets" => "budgets",
                    "metricsbudgets" => "budgets",
                    "quickrecipes" => "recipes",
                    "quick_recipes" => "recipes",
                    "presets" => "builders",
                    "examples" => "recipes",
                    _ => lower
                };

                if (!validSet.Contains(canonical)) {
                    throw new FxStudioBuildException(
                        $"Unknown catalog section '{trimmed}'. Valid sections: all, {string.Join(", ", ValidCatalogSections)}.");
                }

                if (requested.Add(canonical)) {
                    orderedTokens.Add(canonical);
                }
            }

            if (sawAll) {
                isIndexOnly = false;
                includeAll = true;
                normalizedSection = "all";
                return requested;
            }

            if (orderedTokens.Count == 0) {
                isIndexOnly = true;
                includeAll = false;
                normalizedSection = "index";
                return requested;
            }

            isIndexOnly = false;
            includeAll = false;
            normalizedSection = string.Join(",", orderedTokens);
            return requested;
        }

        private static bool MatchesBudgetQuery(string filter) {
            if (string.IsNullOrWhiteSpace(filter)) {
                return false;
            }

            return filter.IndexOf("budget", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   filter.IndexOf("overdraw", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   filter.IndexOf("drawcall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   filter.IndexOf("tier", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   filter.IndexOf("strict", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   filter.IndexOf("fx_sim_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static List<object> BuildQuickRecipesCatalog(string filter) {
            var recipes = new List<object>(3);

            const string groundAoeCSharp =
                "using FxStudio.Builders;\n" +
                "using FxStudio.Core;\n" +
                "using UnityEngine;\n" +
                "namespace FxStudio.Definitions {\n" +
                "    public sealed class ShockwaveAoeFx : FxDefinitionBase, ISimulatedFx {\n" +
                "        public override FxMeta Meta => new FxMeta(\n" +
                "            id: \"shockwave_aoe\", displayName: \"Shockwave AoE\",\n" +
                "            category: FxCategory.GroundAoe, duration: 1.50f,\n" +
                "            budgetTier: FxBudgetTier.Standard, boundsHintRadius: 3.0f,\n" +
                "            anchorMode: FxAnchorMode.OriginGround);\n" +
                "        public override void Build(FxBlueprint bp, FxContext ctx) {\n" +
                "            bp.AddShaderRingDecal(\"Ring\", 2.8f, 0.0f, 0.70f,\n" +
                "                new Color(1.0f, 0.65f, 0.2f), hdrMultiplier: 1.6f,\n" +
                "                customShaderName: \"ShockRing\", blendMode: BlendModeKind.Additive);\n" +
                "            bp.AddBuoyantDustEmitter(\"Dust\", 28, 0.04f,\n" +
                "                new Color(0.55f, 0.50f, 0.44f), emissionRadius: 1.6f,\n" +
                "                liftGravity: -0.35f, customShaderName: \"SoftDust\",\n" +
                "                blendMode: BlendModeKind.AlphaBlend);\n" +
                "        }\n" +
                "    }\n" +
                "}";
            const string groundAoeHlsl =
                "// @SharedCommon\n" +
                "// @Uniform color uTint = (1.0, 0.65, 0.2, 1.0)\n" +
                "// @Shader ShockRing\n" +
                "// @Blend Additive\n" +
                "// @Cull Off\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float r = length(i.uv * 2.0 - 1.0);\n" +
                "    float ring = FxRingMask(r, lerp(0.1, 0.88, saturate(i.progress)), 0.09, 0.05);\n" +
                "    float fade = (1.0 - smoothstep(0.84, 0.99, r)) * (1.0 - saturate(i.progress));\n" +
                "    return FxComposeBlendOutput(FxPreserveHueHdr(uTint.rgb * 1.8h, 2.0h), (half)(ring * fade));\n" +
                "}\n" +
                "// @Shader SoftDust\n" +
                "// @Blend AlphaBlend\n" +
                "// @RequireDepth On\n" +
                "// @VertexColor Manual\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float d = length(i.uv * 2.0 - 1.0);\n" +
                "    half mask = (half)((1.0 - smoothstep(0.25, 0.95, d)) * i.vertexColor.a);\n" +
                "    return FxComposeBlendOutput(i.vertexColor.rgb, mask * FxSoftDepthFade(GetNormalizedScreenSpaceUV(i.positionCS.xy), i.positionCS, 0.45));\n" +
                "}";
            AddRecipeIfMatched(
                recipes,
                "ground_aoe_shockwave_dust",
                "GroundAoE Shockwave + Buoyant Dust",
                "GroundAoe",
                "Explicit-color GroundAoE using AddShaderRingDecal, AddBuoyantDustEmitter, .fxshaders.hlsl, @RequireDepth On + FxSoftDepthFade, and FxComposeBlendOutput.",
                groundAoeCSharp,
                groundAoeHlsl,
                filter);

            const string litPbrCSharp =
                "using FxStudio.Builders;\n" +
                "using FxStudio.Core;\n" +
                "using UnityEngine;\n" +
                "namespace FxStudio.Definitions {\n" +
                "    public sealed class CraterDebrisFx : FxDefinitionBase, ISimulatedFx {\n" +
                "        public override FxMeta Meta => new FxMeta(\n" +
                "            id: \"crater_debris\", displayName: \"Crater Debris\",\n" +
                "            category: FxCategory.Impact, duration: 1.80f,\n" +
                "            budgetTier: FxBudgetTier.Standard, boundsHintRadius: 2.8f,\n" +
                "            anchorMode: FxAnchorMode.OriginGround);\n" +
                "        public override void Build(FxBlueprint bp, FxContext ctx) {\n" +
                "            bp.DefineCraterCrackMap(\"CrackMap\", 256, 12, ctx.Seed);\n" +
                "            // Define \"BasaltChunk\" via bp.DefineMesh3D(...) (see section='meshes').\n" +
                "            bp.AddCraterRockRing(\"CraterRocks\", 8, new[] { \"BasaltChunk\" },\n" +
                "                1.8f, 0.0f, 1.2f, 0.45f, new Color(0.42f, 0.40f, 0.38f),\n" +
                "                customShaderName: \"BasaltPbr\", blendMode: BlendModeKind.Opaque);\n" +
                "            bp.AddBallisticDebrisEmitter(\"Debris\", 14, 0.0f,\n" +
                "                new Color(0.48f, 0.44f, 0.40f), customMesh3DName: \"BasaltChunk\",\n" +
                "                customShaderName: \"BasaltPbr\", blendMode: BlendModeKind.Opaque);\n" +
                "        }\n" +
                "    }\n" +
                "}";
            const string litPbrHlsl =
                "// @Shader BasaltPbr\n" +
                "// @Lighting Lit\n" +
                "// @FlatShading On\n" +
                "// @SurfaceMode PBR\n" +
                "// @VertexColor Manual\n" +
                "// @Uniform color uBaseColor = (0.38, 0.36, 0.34, 1.0)\n" +
                "// @Uniform color uRimColor = (1.0, 0.55, 0.2, 1.0)\n" +
                "void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) {\n" +
                "    half h = saturate(i.vertexColor.r);\n" +
                "    s = FxInitPbrSurface(lerp(uBaseColor.rgb * 0.45h, uBaseColor.rgb, h), 0.05h, 0.22h, uRimColor.rgb * (1.0h - h) * 0.4h);\n" +
                "    s.occlusion = lerp(0.55h, 1.0h, h);\n" +
                "}";
            AddRecipeIfMatched(
                recipes,
                "lit_pbr_crater_debris",
                "Lit PBR Crater Debris",
                "Impact",
                "Opaque Lit PBR crater ring + ballistic debris using DefineCraterCrackMap, AddCraterRockRing, AddBallisticDebrisEmitter, and void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s).",
                litPbrCSharp,
                litPbrHlsl,
                filter);

            const string sparksCSharp =
                "using FxStudio.Builders;\n" +
                "using FxStudio.Core;\n" +
                "using UnityEngine;\n" +
                "namespace FxStudio.Definitions {\n" +
                "    public sealed class ImpactSparksFx : FxDefinitionBase, ISimulatedFx {\n" +
                "        public override FxMeta Meta => new FxMeta(\n" +
                "            id: \"impact_sparks\", displayName: \"Impact Sparks\",\n" +
                "            category: FxCategory.Impact, duration: 0.90f,\n" +
                "            budgetTier: FxBudgetTier.Light, boundsHintRadius: 2.0f,\n" +
                "            anchorMode: FxAnchorMode.OriginGround);\n" +
                "        public override void Build(FxBlueprint bp, FxContext ctx) {\n" +
                "            bp.AddVelocitySparkEmitter(\"Sparks\", 24, 0.0f,\n" +
                "                new Color(1.0f, 0.78f, 0.30f), gravity: 1.4f, drag: 1.6f,\n" +
                "                bounce: 0.45f, dampen: 0.25f, hdrMultiplier: 2.0f);\n" +
                "            bp.AddShaderRingDecal(\"ImpactFlash\", 1.2f, 0.0f, 0.20f,\n" +
                "                new Color(1.0f, 0.82f, 0.40f), hdrMultiplier: 1.6f,\n" +
                "                blendMode: BlendModeKind.Additive);\n" +
                "        }\n" +
                "    }\n" +
                "}";
            AddRecipeIfMatched(
                recipes,
                "velocity_sparks_impact",
                "Velocity Sparks Impact",
                "Impact",
                "Light-tier impact sparks aligned along velocity with floor bounce and a short Additive ground flash.",
                sparksCSharp,
                string.Empty,
                filter);

            return recipes;
        }

        private static void AddRecipeIfMatched(
            List<object> dest,
            string id,
            string title,
            string category,
            string summary,
            string csharp,
            string hlsl,
            string filter) {
            if (!MatchesFilter(id, filter) &&
                !MatchesFilter(title, filter) &&
                !MatchesFilter(category, filter) &&
                !MatchesFilter(summary, filter) &&
                !MatchesFilter(csharp, filter) &&
                !MatchesFilter(hlsl, filter)) {
                return;
            }

            int lineCount = CountLines(csharp) + CountLines(hlsl);
            var entry = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "id", id },
                { "title", title },
                { "category", category },
                { "summary", summary },
                { "lineCount", lineCount },
                { "csharp", csharp }
            };
            if (!string.IsNullOrEmpty(hlsl)) {
                entry["hlsl"] = hlsl;
            }

            dest.Add(entry);
        }

        private static int CountLines(string text) {
            if (string.IsNullOrEmpty(text)) {
                return 0;
            }

            int lines = 1;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\n') {
                    lines++;
                }
            }

            return lines;
        }

        private static Dictionary<string, object> BuildAuthoringGuidelinesCatalog(string filter) {
            var spatialNotes = new[] {
                "AnchorMode world Y heights in staging: OriginGround=0.00m, CasterCenter=0.95m, CasterWeaponTip=0.86m, TargetFeet=0.00m, TargetCenter=0.95m, CasterToTargetRay=0.00m (dummy head top is 1.80m; CombatCompact target Z=1.90m, ShowcaseWide Z=3.00m).",
                "CRITICAL: Never stack .Offset(0, 0.95f, 0) onto tracks when AnchorMode is CasterCenter, TargetCenter, or isProjectile=true — _fxMount is ALREADY at Y=0.95m! Use LocalOffset.y=0f (or AnchorMode.OriginGround when placing both ground decals and torso FX).",
                "Angular handedness (top-down +Y view, Unity left-handed): SlashArc, MotionRig.ArcSweep, and Emitter.AngularSweep start at +Z (0deg) and sweep clockwise for positive angles (uv.x 0->1 along sweep; use SlashArc.FlipSweepDirection() to reverse); MotionRig.Orbit starts at +X (0deg) and orbits counter-clockwise for positive angularSpeed (use negative angularSpeed for clockwise). Use OrbitDegPerSec / AngularSpeedDegCurve for degree-based motion."
            };
            var builderDefaultGotchas = new[] {
                "AddSlashArc defaults HeightOffset=0.95f (0 if .Ring() called); AddTrail defaults HeightOffset=0.9f; AddPulseLight defaults LocalOffset.y=1.1f; AddShieldSphere defaults LocalOffset.y=0.95f.",
                "Always pass explicit heightOffset=0f / .Offset(0,0,0) on those builders when AnchorMode is CasterCenter, TargetCenter, or isProjectile=true.",
                "AddEmitter(name) starts neutral (BurstCount=0, RateOverTime=0, Color=white). Use Burst(count, time) to replace bursts or AddBurst(count, time) to append; prefer AddEmitterBurst / AddBuoyantDustEmitter / AddBallisticDebrisEmitter / AddVelocitySparkEmitter archetypes.",
                "MotionRig defaults OrientAlongVelocity = true (aligns local +Z to velocity): when attaching +Y-axis meshes (Lathe, Cylinder, Cone) to vertical rays (Vector3.down/Vector3.up), call .OrientAlongVelocity(false) or rotate the mesh .RotationEuler(90f, 0f, 0f)."
            };
            var mesh3DPivots = new[] {
                "Auto-axis: CustomMesh3D Cylinder, Cone, and Lathe align along MeshAxis.UpY unless overridden via .Axis(...).",
                "Bottom-pivoted (y in [0..1]): Mesh3DShape.Cylinder, Mesh3DShape.Cone. Offset(0, 0, 0) rests cleanly on the floor/anchor.",
                "Hemisphere dome (y in [0..0.5]): Mesh3DShape.Hemisphere.",
                "Center-pivoted (y in [-0.5..+0.5]): Sphere, GeodesicSphere, Torus, PlanarDisc, BillboardQuad, VerticalQuad."
            };
            var groundDecalRules = new[] {
                "CircleRing, FilledDisc, Scorch, and Mesh3DShape.PlanarDisc use circular radial disc geometry; LineStrip, ConeSector, and PlanarQuad use a 1x1 XZ square quad.",
                "Prefer AddShaderRingDecal (forces FilledDisc with constant scale 1.0) so shader-driven rings never clip against CircleRing geometry.",
                "For any quad-based decal or soft shader, always attenuate alpha smoothly to 0 before UV edges (r=1.0 / box edge) to avoid rectangular ground patches.",
                "Never set @ZWrite On on transparent ground shaders without clip(alpha - 0.01); prefer FxComposeBlendOutput(hdrRgb, mask) for consistent Additive/Premultiplied/AlphaBlend output.",
                "Separate stacked ground decals' ElevationBias by >= 0.005m (e.g., 0.012f base, 0.020f main, 0.028f ring) to avoid Z-fighting; RotationEuler with non-zero X/Z disables SnapToFloor.",
                "GroundDecal and AddShaderRingDecal default AlphaCurve starts at 0f (t=0) — for an immediate impact flash at t=hit, pass an explicit .AlphaCurve(FxCurves.ClampedSmooth((0f, 1f), ...)) and pair GroundAoe slams with AddActCue(ActPreset.GroundSlam) + a 3D core mesh (AddMesh3D).",
                "AddGroundRing 5th parameter is sweepDeg (angular span in degrees — use 360f for a closed ring, NOT 360 - startDeg)."
            };
            var previewAndAuditRules = new[] {
                "MCP get_fx_status defaults to auditProfile: 'Strict'; render defaults to autoFrameBounds: true.",
                "Automated Critic codes include FX_SIM_DEAD_TRACK, FX_SIM_FROZEN_TRACK, FX_SIM_BOUNDS_MISMATCH, FX_SIM_OVERDRAW_SHADER_UNSUPPORTED, and FX_SIM_AOE_ASYMMETRIC_FOOTPRINT.",
                "Projectiles with isProjectile: true (or Category.Projectile without beams/target sockets) hide dummies and fly along a deterministic scrub-safe path in preview; world-space FX can set previewMode: FxPreviewMode.WorldSpace."
            };
            var shaderPolicy = new[] {
                "Local .fxshader.hlsl (single) or .fxshaders.hlsl (multi-shader with '// @SharedCommon' + '// @Shader <Name>') snippets in Definitions/<FxClassName>/ bind via .CustomShader(\"<SnippetName>\", BlendModeKind.<Mode>). No Shared/ folder exists.",
                "Unlit entrypoint: half4 EvaluateCustomFx(FxFragInput i). Lit PBR entrypoint ('// @Lighting Lit', '// @SurfaceMode PBR'): void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) initialized via FxInitPbrSurface(albedo, metallic, smoothness, emission).",
                "Always declare '// @RequireDepth On' when calling FxSoftDepthFade / FxSampleSceneDepthRaw / FxSampleSceneEyeDepth; avoid GLSLisms (atan(y,x), mat3, texture()) and built-in @Uniform collisions.",
                "Declare explicit colors with '// @Uniform color uMyColor = (r, g, b, a)' and override in C# via bp.SetUniformColor, bp.SetTrackUniformColor, bp.SetSharedColors(params (string, Color)[]), or builder .Color(Color, hdrMultiplier)."
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "spatialConventions", FilterStringList(spatialNotes, filter) },
                { "builderDefaultOffsetGotchas", FilterStringList(builderDefaultGotchas, filter) },
                { "mesh3DPivots", FilterStringList(mesh3DPivots, filter) },
                { "groundDecalAndPatchPrevention", FilterStringList(groundDecalRules, filter) },
                { "previewAndAuditRules", FilterStringList(previewAndAuditRules, filter) },
                { "customShaderPolicy", FilterStringList(shaderPolicy, filter) }
            };
        }

        private static bool MatchesDescriptorFilter(
            string id,
            string category,
            string description,
            IReadOnlyList<string> tags,
            string filter) {
            if (string.IsNullOrEmpty(filter)) {
                return true;
            }

            if (MatchesFilter(id, filter) || MatchesFilter(category, filter) || MatchesFilter(description, filter)) {
                return true;
            }

            if (tags != null) {
                for (int i = 0; i < tags.Count; i++) {
                    if (MatchesFilter(tags[i], filter)) {
                        return true;
                    }
                }
            }

            return false;
        }

        private static List<object> FilterStringList(IReadOnlyList<string> items, string filter) {
            var result = new List<object>(items.Count);
            for (int i = 0; i < items.Count; i++) {
                if (MatchesFilter(items[i], filter)) {
                    result.Add(items[i]);
                }
            }

            return result;
        }

        private static void ValidateCameraDistance(float distance, bool autoFrameBounds = false) {
            if (float.IsNaN(distance) || float.IsInfinity(distance)) {
                throw new FxStudioBuildException($"Camera distance must be finite, got {distance}.");
            }

            if (!autoFrameBounds && distance <= 0f) {
                throw new FxStudioBuildException(
                    $"Camera distance must be finite and positive when autoFrameBounds is false, got {distance}.");
            }
        }

        private static void ValidateFps(float fps) {
            if (float.IsNaN(fps) || float.IsInfinity(fps) || fps <= 0f) {
                throw new FxStudioBuildException($"fps must be finite and positive, got {fps}.");
            }
        }

        private static int[] ResolveFramesForCaptureAll(
            int[] requestedFrames,
            IFxDefinition definition,
            FxBlueprint blueprint,
            CapturePerspectiveGroup persp,
            float fps) {
            if (requestedFrames != null && requestedFrames.Length > 0) {
                var clean = new int[requestedFrames.Length];
                for (int i = 0; i < requestedFrames.Length; i++) {
                    if (requestedFrames[i] < 0) {
                        throw new FxStudioBuildException(
                            $"CaptureAll frame index at position {i} must be non-negative, got {requestedFrames[i]}.");
                    }

                    clean[i] = requestedFrames[i];
                }

                return clean;
            }

            float duration = UnityEngine.Mathf.Max(0.05f, definition.Meta.Duration);
            int totalFrames = UnityEngine.Mathf.Max(2, UnityEngine.Mathf.RoundToInt(duration * fps));
            float hitTime;
            if (blueprint != null &&
                blueprint.ActCues.Count > 0 &&
                blueprint.ActCues[0].Preset != ActPreset.AuraLoop &&
                blueprint.ActCues[0].HitTimestamp > 0f) {
                hitTime = UnityEngine.Mathf.Clamp(blueprint.ActCues[0].HitTimestamp, 0.01f, duration);
            } else {
                hitTime = duration * 0.25f;
            }

            int windupFrame = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(totalFrames * 0.08f), 1, totalFrames);
            int hitFrame = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(hitTime * fps), 1, totalFrames);
            int postHitFrame = UnityEngine.Mathf.Clamp(
                UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Min(duration, hitTime + 0.12f) * fps),
                1,
                totalFrames);
            if (postHitFrame == hitFrame && hitFrame < totalFrames) {
                postHitFrame = hitFrame + 1;
            }

            int midDecayFrame = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(totalFrames * 0.55f), 1, totalFrames);
            int lateDecayFrame = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(totalFrames * 0.85f), 1, totalFrames);

            List<int> resolved;
            if (persp == CapturePerspectiveGroup.EWNS || persp == CapturePerspectiveGroup.Isometric4Corners) {
                resolved = new List<int>(4) {
                    windupFrame,
                    hitFrame,
                    postHitFrame,
                    lateDecayFrame
                };
            } else {
                resolved = new List<int>(5) {
                    windupFrame,
                    hitFrame,
                    postHitFrame,
                    midDecayFrame,
                    lateDecayFrame
                };
            }

            resolved.Sort();
            for (int i = resolved.Count - 1; i > 0; i--) {
                if (resolved[i] == resolved[i - 1]) {
                    resolved.RemoveAt(i);
                }
            }

            return resolved.ToArray();
        }

        private static ActCueSpec ResolveActCue(FxBlueprint blueprint, ActPreset requestedPreset, FxMeta meta) {
            if (blueprint != null && blueprint.ActCues.Count > 0 && blueprint.ActCues[0].Preset == requestedPreset) {
                return blueprint.ActCues[0];
            }

            return ActCueSpec.CreatePreset(requestedPreset, meta);
        }

        private static CapturePerspectiveGroup ParsePerspective(string raw, CapturePerspectiveGroup defaultValue) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return defaultValue;
            }

            switch (raw.Trim().ToLowerInvariant()) {
                case "ewns":
                    return CapturePerspectiveGroup.EWNS;
                case "topdowniso":
                case "topdown":
                case "iso":
                    return CapturePerspectiveGroup.TopDownIso;
                case "player":
                case "playerpov":
                    return CapturePerspectiveGroup.Player;
                case "isometric4corners":
                case "iso4":
                case "4corners":
                    return CapturePerspectiveGroup.Isometric4Corners;
                case "orthotop":
                case "toporthographic":
                case "ortho":
                    return CapturePerspectiveGroup.OrthoTop;
                case "sideelevation":
                case "side":
                    return CapturePerspectiveGroup.SideElevation;
                case "ewns_east":
                case "east":
                    return CapturePerspectiveGroup.EWNS_East;
                case "ewns_west":
                case "west":
                    return CapturePerspectiveGroup.EWNS_West;
                case "ewns_north":
                case "north":
                    return CapturePerspectiveGroup.EWNS_North;
                case "ewns_south":
                case "south":
                    return CapturePerspectiveGroup.EWNS_South;
                case "cinematicshowcase":
                case "showcase":
                    return CapturePerspectiveGroup.CinematicShowcase;
                default:
                    throw new FxStudioBuildException(
                        $"Unsupported perspective '{raw}'. Valid options: EWNS, TopDownIso, Player, Isometric4Corners, OrthoTop, SideElevation, EWNS_East, EWNS_West, EWNS_North, EWNS_South, CinematicShowcase.");
            }
        }

        private static StagePerspective ToStagePerspective(CapturePerspectiveGroup p) {
            return p switch {
                CapturePerspectiveGroup.TopDownIso => StagePerspective.TopDownIso,
                CapturePerspectiveGroup.Player => StagePerspective.PlayerPOV,
                CapturePerspectiveGroup.OrthoTop => StagePerspective.TopOrthographic,
                CapturePerspectiveGroup.SideElevation => StagePerspective.SideElevation,
                CapturePerspectiveGroup.EWNS_East => StagePerspective.EWNS_East,
                CapturePerspectiveGroup.EWNS_West => StagePerspective.EWNS_West,
                CapturePerspectiveGroup.EWNS_North => StagePerspective.EWNS_North,
                CapturePerspectiveGroup.EWNS_South => StagePerspective.EWNS_South,
                CapturePerspectiveGroup.CinematicShowcase => StagePerspective.CinematicShowcase,
                _ => throw new FxStudioBuildException($"Perspective '{p}' cannot be mapped to a single camera view.")
            };
        }

        private static StageLightingPreset ParseLighting(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return StageLightingPreset.Auto;
            }

            switch (raw.Trim().ToLowerInvariant()) {
                case "auto":
                    return StageLightingPreset.Auto;
                case "neutral":
                case "neutralstudio":
                    return StageLightingPreset.NeutralStudio;
                case "darkdungeon":
                case "dark":
                case "dungeon":
                    return StageLightingPreset.DarkDungeon;
                case "brightdaylight":
                case "bright":
                case "daylight":
                    return StageLightingPreset.BrightDaylight;
                case "cinematicarena":
                case "cinematic":
                case "arena":
                    return StageLightingPreset.CinematicArena;
                case "voidshowcase":
                case "void":
                case "showcase":
                    return StageLightingPreset.VoidShowcase;
                case "stylizedglow":
                case "stylized":
                    return StageLightingPreset.StylizedGlow;
                case "mattestonearena":
                case "mattestone":
                case "matte":
                case "stonearena":
                    return StageLightingPreset.MatteStoneArena;
                default:
                    throw new FxStudioBuildException(
                        $"Unsupported lighting '{raw}'. Valid options: Auto, NeutralStudio, DarkDungeon, BrightDaylight, CinematicArena, VoidShowcase, StylizedGlow, MatteStoneArena.");
            }
        }

        private static StageDiagnosticMode ParseDiagnosticMode(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return StageDiagnosticMode.Beauty;
            }

            switch (raw.Trim().ToLowerInvariant()) {
                case "beauty":
                    return StageDiagnosticMode.Beauty;
                case "overdrawheatmap":
                case "overdraw":
                    return StageDiagnosticMode.OverdrawHeatmap;
                case "boundswireframe":
                case "wireframe":
                case "bounds":
                    return StageDiagnosticMode.BoundsWireframe;
                case "trackattribution":
                case "tracks":
                case "attribution":
                    return StageDiagnosticMode.TrackAttribution;
                default:
                    throw new FxStudioBuildException(
                        $"Unsupported diagnosticMode '{raw}'. Valid options: Beauty, OverdrawHeatmap, BoundsWireframe, TrackAttribution.");
            }
        }

        private static ActPreset ParseActPreset(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return ActPreset.MeleeStrike;
            }

            if (Enum.TryParse(raw.Trim(), ignoreCase: true, out ActPreset preset)) {
                return preset;
            }

            throw new FxStudioBuildException(
                $"Unsupported ActPreset '{raw}'. Valid options: {string.Join(", ", Enum.GetNames(typeof(ActPreset)))}.");
        }

        private static bool MatchesFilter(string candidate, string filter) {
            if (string.IsNullOrEmpty(filter)) {
                return true;
            }

            return candidate != null && candidate.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string ColorToHex(UnityEngine.Color c) {
            UnityEngine.Color32 c32 = c;
            return $"#{c32.r:X2}{c32.g:X2}{c32.b:X2}";
        }

        private static string SanitizeFileToken(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return "fx";
            }

            char[] chars = raw.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++) {
                char c = chars[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) {
                    chars[i] = '_';
                }
            }

            return new string(chars);
        }
    }
}
