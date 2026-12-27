using System;
using System.Collections.Generic;
using System.Text;
using FxStudio.Core;

namespace FxStudio.Editor.Baker {
    public static partial class IsoFxScaffolder {
        private const string ShaderGroundRing = "GroundRing";
        private const string ShaderCoreOrb = "CoreOrb";
        private const string ShaderTrailRibbon = "TrailRibbon";
        private const string ShaderSlashArc = "SlashArc";
        private const string ShaderAuraRing = "AuraRing";
        private const string ShaderImpactFlash = "ImpactFlash";
        private const string ShaderTelegraphZone = "TelegraphZone";

        private static float GetDefaultDuration(FxCategory category) {
            return category switch {
                FxCategory.MeleeSlash => 0.55f,
                FxCategory.Impact => 0.55f,
                FxCategory.Projectile => 0.70f,
                FxCategory.GroundAoe => 1.00f,
                FxCategory.Telegraph => 1.20f,
                FxCategory.StatusAura => 1.50f,
                _ => 1.00f
            };
        }

        private static float GetDefaultBoundsRadius(FxCategory category) {
            return category switch {
                FxCategory.Projectile => 3.5f,
                FxCategory.StatusAura => 2.2f,
                FxCategory.Impact => 2.2f,
                _ => 2.5f
            };
        }

        private static Dictionary<string, string> BuildShaderSectionKeysForCategory(FxCategory category) {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            switch (category) {
                case FxCategory.GroundAoe:
                    map[ShaderGroundRing] = ShaderGroundRing;
                    break;
                case FxCategory.Projectile:
                    map[ShaderCoreOrb] = ShaderCoreOrb;
                    map[ShaderTrailRibbon] = ShaderTrailRibbon;
                    break;
                case FxCategory.MeleeSlash:
                    map[ShaderSlashArc] = ShaderSlashArc;
                    break;
                case FxCategory.StatusAura:
                    map[ShaderAuraRing] = ShaderAuraRing;
                    break;
                case FxCategory.Impact:
                    map[ShaderImpactFlash] = ShaderImpactFlash;
                    break;
                case FxCategory.Telegraph:
                    map[ShaderTelegraphZone] = ShaderTelegraphZone;
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported FxCategory '{category}' for scaffolding.");
            }

            return map;
        }

        private static void AppendShaderKeyConstants(StringBuilder sb, FxCategory category) {
            switch (category) {
                case FxCategory.GroundAoe:
                    sb.AppendLine($"        private const string ShaderGroundRing = \"{ShaderGroundRing}\";");
                    break;
                case FxCategory.Projectile:
                    sb.AppendLine($"        private const string ShaderCoreOrb = \"{ShaderCoreOrb}\";");
                    sb.AppendLine($"        private const string ShaderTrailRibbon = \"{ShaderTrailRibbon}\";");
                    break;
                case FxCategory.MeleeSlash:
                    sb.AppendLine($"        private const string ShaderSlashArc = \"{ShaderSlashArc}\";");
                    break;
                case FxCategory.StatusAura:
                    sb.AppendLine($"        private const string ShaderAuraRing = \"{ShaderAuraRing}\";");
                    break;
                case FxCategory.Impact:
                    sb.AppendLine($"        private const string ShaderImpactFlash = \"{ShaderImpactFlash}\";");
                    break;
                case FxCategory.Telegraph:
                    sb.AppendLine($"        private const string ShaderTelegraphZone = \"{ShaderTelegraphZone}\";");
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported FxCategory '{category}' for scaffolding.");
            }
        }

        private static string BuildShaderBundleSource(FxCategory category, FxScaffoldTemplateType template) {
            var sb = new StringBuilder(2048);
            sb.AppendLine("// @SharedCommon");
            sb.AppendLine("float FxStarterSoftDisc(float r, float outerEdge, float softness) {");
            sb.AppendLine("    return 1.0 - smoothstep(max(outerEdge - softness, 0.0), outerEdge, r);");
            sb.AppendLine("}");
            sb.AppendLine();
            sb.AppendLine("float FxStarterRingBand(float r, float radius, float width, float softness) {");
            sb.AppendLine("    return FxRingMask(r, radius, width, softness);");
            sb.AppendLine("}");
            sb.AppendLine();

            switch (category) {
                case FxCategory.GroundAoe:
                    sb.Append(BuildGroundAoeShaderSection());
                    break;
                case FxCategory.Projectile:
                    sb.Append(BuildProjectileCoreShaderSection());
                    sb.AppendLine();
                    sb.Append(BuildProjectileTrailShaderSection());
                    break;
                case FxCategory.MeleeSlash:
                    sb.Append(BuildMeleeSlashShaderSection());
                    break;
                case FxCategory.StatusAura:
                    sb.Append(BuildStatusAuraShaderSection());
                    break;
                case FxCategory.Impact:
                    sb.Append(BuildImpactFlashShaderSection());
                    break;
                case FxCategory.Telegraph:
                    sb.Append(BuildTelegraphZoneShaderSection());
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported FxCategory '{category}' for scaffolding.");
            }

            return sb.ToString();
        }

        private static string BuildGroundAoeShaderSection() {
            return
                $"// @Shader {ShaderGroundRing}\n" +
                "// @Blend Additive\n" +
                "// @Cull Off\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @FloorClip Auto\n" +
                "// @Uniform color uCoreColor = (1.00, 0.86, 0.56, 1.00)\n" +
                "// @Uniform color uEdgeColor = (0.96, 0.42, 0.14, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float2 p = i.uv * 2.0 - 1.0;\n" +
                "    float r = length(p);\n" +
                "    float outerMask = 1.0 - FxAntiAliasStep(0.96, r);\n" +
                "    float ring = FxStarterRingBand(r, 0.82, 0.09, 0.06);\n" +
                "    float fill = FxStarterSoftDisc(r, 0.90, 0.42) * 0.45;\n" +
                "    half mask = saturate((half)((ring + fill) * outerMask));\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, (half)saturate(ring));\n" +
                "    rgb *= max(_HdrIntensity, 0.5h);\n" +
                "    rgb = FxPreserveHueHdr(rgb, 2.20h);\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static string BuildProjectileCoreShaderSection() {
            return
                $"// @Shader {ShaderCoreOrb}\n" +
                "// @Blend Additive\n" +
                "// @Cull Back\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @Uniform color uCoreColor = (0.94, 0.98, 1.00, 1.00)\n" +
                "// @Uniform color uEdgeColor = (0.20, 0.68, 1.00, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float rim = FxHollowRim(i.normalWS, i.viewDir, 0.15, 0.85, 0.35);\n" +
                "    half core = (half)saturate(1.0 - rim * 0.6);\n" +
                "    half mask = saturate((half)rim);\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, core);\n" +
                "    rgb *= max(_HdrIntensity, 0.5h);\n" +
                "    rgb = FxPreserveHueHdr(rgb, 2.20h);\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static string BuildProjectileTrailShaderSection() {
            return
                $"// @Shader {ShaderTrailRibbon}\n" +
                "// @Blend Additive\n" +
                "// @Cull Off\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @Uniform color uCoreColor = (0.86, 0.96, 1.00, 1.00)\n" +
                "// @Uniform color uEdgeColor = (0.14, 0.56, 0.98, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float across = abs(i.uv.y * 2.0 - 1.0);\n" +
                "    float widthMask = 1.0 - smoothstep(0.15, 0.95, across);\n" +
                "    float alongMask = smoothstep(0.0, 0.18, i.uv.x) * (1.0 - smoothstep(0.65, 1.0, i.uv.x));\n" +
                "    half mask = saturate((half)(widthMask * alongMask));\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, (half)(1.0 - across));\n" +
                "    rgb *= max(_HdrIntensity, 0.5h);\n" +
                "    rgb = FxPreserveHueHdr(rgb, 2.00h);\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static string BuildMeleeSlashShaderSection() {
            return
                $"// @Shader {ShaderSlashArc}\n" +
                "// @Blend Additive\n" +
                "// @Cull Off\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @Uniform color uCoreColor = (0.98, 0.99, 1.00, 1.00)\n" +
                "// @Uniform color uEdgeColor = (0.28, 0.72, 1.00, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float u = saturate(i.uv.x);\n" +
                "    float v = saturate(i.uv.y);\n" +
                "    float bladeEdge = smoothstep(0.55, 0.96, v);\n" +
                "    float radialMask = smoothstep(0.08, 0.52, v) * (1.0 - FxAntiAliasStep(0.98, v));\n" +
                "    float arcFade = smoothstep(0.0, 0.22, u) * (1.0 - smoothstep(0.72, 1.0, u));\n" +
                "    half mask = saturate((half)(radialMask * arcFade));\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, (half)bladeEdge);\n" +
                "    rgb *= max(_HdrIntensity, 0.5h);\n" +
                "    rgb = FxPreserveHueHdr(rgb, 2.40h);\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static string BuildStatusAuraShaderSection() {
            return
                $"// @Shader {ShaderAuraRing}\n" +
                "// @Blend Additive\n" +
                "// @Cull Off\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @FloorClip Auto\n" +
                "// @Uniform color uCoreColor = (0.76, 1.00, 0.88, 1.00)\n" +
                "// @Uniform color uEdgeColor = (0.12, 0.76, 0.58, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float2 p = i.uv * 2.0 - 1.0;\n" +
                "    float r = length(p);\n" +
                "    float outerMask = 1.0 - FxAntiAliasStep(0.96, r);\n" +
                "    float pulse = 0.82 + 0.18 * sin(_Time.y * 3.14159);\n" +
                "    float ring = FxStarterRingBand(r, 0.76, 0.10, 0.08);\n" +
                "    float innerGlow = FxStarterSoftDisc(r, 0.78, 0.55) * 0.28;\n" +
                "    half mask = saturate((half)((ring + innerGlow) * outerMask * pulse));\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, (half)saturate(ring));\n" +
                "    rgb *= max(_HdrIntensity, 0.5h);\n" +
                "    rgb = FxPreserveHueHdr(rgb, 1.80h);\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static string BuildImpactFlashShaderSection() {
            return
                $"// @Shader {ShaderImpactFlash}\n" +
                "// @Blend Additive\n" +
                "// @Cull Off\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @Uniform color uCoreColor = (1.00, 0.96, 0.82, 1.00)\n" +
                "// @Uniform color uEdgeColor = (1.00, 0.52, 0.16, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float2 p = i.uv * 2.0 - 1.0;\n" +
                "    float r = length(p);\n" +
                "    float outerMask = 1.0 - FxAntiAliasStep(0.96, r);\n" +
                "    float core = FxStarterSoftDisc(r, 0.48, 0.42);\n" +
                "    float ring = FxStarterRingBand(r, 0.72, 0.10, 0.08) * 0.8;\n" +
                "    half mask = saturate((half)((core + ring) * outerMask));\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, (half)core);\n" +
                "    rgb *= max(_HdrIntensity, 0.5h);\n" +
                "    rgb = FxPreserveHueHdr(rgb, 2.40h);\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static string BuildTelegraphZoneShaderSection() {
            return
                $"// @Shader {ShaderTelegraphZone}\n" +
                "// @Blend AlphaBlend\n" +
                "// @Cull Off\n" +
                "// @ZWrite Off\n" +
                "// @AlphaMode Auto\n" +
                "// @FloorClip Auto\n" +
                "// @Uniform color uCoreColor = (1.00, 0.34, 0.24, 1.00)\n" +
                "// @Uniform color uEdgeColor = (0.78, 0.10, 0.08, 1.00)\n\n" +
                "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                "    float2 p = i.uv * 2.0 - 1.0;\n" +
                "    float r = length(p);\n" +
                "    float outerMask = 1.0 - FxAntiAliasStep(0.96, r);\n" +
                "    float rim = FxStarterRingBand(r, 0.88, 0.06, 0.03);\n" +
                "    float fill = FxStarterSoftDisc(r, 0.88, 0.06) * 0.30;\n" +
                "    half mask = saturate((half)((rim + fill) * outerMask));\n" +
                "    half3 rgb = lerp((half3)uEdgeColor.rgb, (half3)uCoreColor.rgb, (half)saturate(rim));\n" +
                "    return FxComposeBlendOutput(rgb, mask);\n" +
                "}\n";
        }

        private static void AppendTemplateBody(
            StringBuilder sb,
            FxScaffoldTemplateType template,
            FxCategory category,
            string durationLiteral) {
            sb.AppendLine("            // Explicit Three.js-style procedural setup (DefaultPalette => null, local .fxshaders.hlsl bundle).");

            switch (category) {
                case FxCategory.GroundAoe:
                    sb.AppendLine("            bp.SetUniformColor(\"uCoreColor\", new Color(1.00f, 0.86f, 0.56f, 1.00f));");
                    sb.AppendLine("            bp.SetUniformColor(\"uEdgeColor\", new Color(0.96f, 0.42f, 0.14f, 1.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            AnimationCurve ringFade = FxCurves.ClampedSmooth(");
                    sb.AppendLine("                (0.00f, 0.00f), (0.08f, 1.00f), (0.55f, 0.85f), (1.00f, 0.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddGroundDecal(\"ground_ring\", DecalShape.FilledDisc)");
                    sb.AppendLine("                .CustomShader(ShaderGroundRing, BlendModeKind.Additive)");
                    sb.AppendLine("                .Color(Color.white, 1.0f)");
                    sb.AppendLine("                .Radius(2.2f)");
                    sb.AppendLine("                .AlphaCurve(ringFade);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddEmitter(\"shock_dust\")");
                    sb.AppendLine("                .Burst(18, 0.05f)");
                    sb.AppendLine("                .Lifetime(0.35f, 0.55f)");
                    sb.AppendLine("                .Speed(2.0f, 3.2f)");
                    sb.AppendLine("                .Size(0.22f, 0.34f, 0.4f)");
                    sb.AppendLine("                .Forces(1.2f, 0.8f)");
                    sb.AppendLine("                .Shape(EmissionShapeKind.CircleEdge, 0.9f)");
                    sb.AppendLine("                .MaxParticles(32)");
                    sb.AppendLine("                .Color(new Color(0.96f, 0.52f, 0.22f, 0.85f), 1.0f)");
                    sb.AppendLine("                .Blend(BlendModeKind.Additive);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddActCue(ActPreset.GroundSlam);");
                    break;

                case FxCategory.Projectile:
                    sb.AppendLine("            bp.SetUniformColor(\"uCoreColor\", new Color(0.94f, 0.98f, 1.00f, 1.00f));");
                    sb.AppendLine("            bp.SetUniformColor(\"uEdgeColor\", new Color(0.20f, 0.68f, 1.00f, 1.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            AnimationCurve orbFade = FxCurves.ClampedSmooth(");
                    sb.AppendLine("                (0.00f, 0.00f), (0.10f, 1.00f), (0.85f, 1.00f), (1.00f, 0.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddMesh3D(\"core_orb\", Mesh3DShape.Sphere)");
                    sb.AppendLine("                .CustomShader(ShaderCoreOrb, BlendModeKind.Additive)");
                    sb.AppendLine("                .Color(Color.white, 1.15f)");
                    sb.AppendLine("                .Scale3D(0.45f, 0.45f, 0.45f)");
                    sb.AppendLine("                .AlphaCurve(orbFade);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddRibbonTrail(\"projectile_trail\")");
                    sb.AppendLine("                .CustomShader(ShaderTrailRibbon, BlendModeKind.Additive)");
                    sb.AppendLine("                .Color(Color.white, 1.1f)");
                    sb.AppendLine("                .Width(0.35f, 0.05f);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddEmitter(\"flight_sparks\")");
                    sb.AppendLine("                .RateOverTime(28f)");
                    sb.AppendLine("                .Lifetime(0.25f, 0.40f)");
                    sb.AppendLine("                .Speed(0.8f, 1.6f)");
                    sb.AppendLine("                .Size(0.10f, 0.18f, 0.3f)");
                    sb.AppendLine("                .Shape(EmissionShapeKind.Sphere, 0.18f)");
                    sb.AppendLine("                .MaxParticles(48)");
                    sb.AppendLine("                .Color(new Color(0.45f, 0.84f, 1.00f, 1.00f), 1.1f)");
                    sb.AppendLine("                .Blend(BlendModeKind.Additive);");
                    break;

                case FxCategory.MeleeSlash:
                    sb.AppendLine("            bp.SetUniformColor(\"uCoreColor\", new Color(0.98f, 0.99f, 1.00f, 1.00f));");
                    sb.AppendLine("            bp.SetUniformColor(\"uEdgeColor\", new Color(0.28f, 0.72f, 1.00f, 1.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            AnimationCurve slashFade = FxCurves.ClampedSmooth(");
                    sb.AppendLine("                (0.00f, 0.00f), (0.12f, 1.00f), (0.45f, 0.90f), (1.00f, 0.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddSlashArc(\"main_slash\")");
                    sb.AppendLine("                .CustomShader(ShaderSlashArc, BlendModeKind.Additive)");
                    sb.AppendLine("                .Arc(140f, -70f)");
                    sb.AppendLine("                .Color(Color.white, 1.15f)");
                    sb.AppendLine("                .AlphaCurve(slashFade);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddEmitter(\"slash_sparks\")");
                    sb.AppendLine("                .Burst(16, 0.06f)");
                    sb.AppendLine("                .Lifetime(0.22f, 0.38f)");
                    sb.AppendLine("                .Speed(2.6f, 4.2f)");
                    sb.AppendLine("                .Size(0.12f, 0.20f, 0.3f)");
                    sb.AppendLine("                .Shape(EmissionShapeKind.Cone, 0.4f, 45f)");
                    sb.AppendLine("                .MaxParticles(32)");
                    sb.AppendLine("                .Color(new Color(0.55f, 0.86f, 1.00f, 1.00f), 1.15f)");
                    sb.AppendLine("                .Blend(BlendModeKind.Additive);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddActCue(ActPreset.MeleeStrike);");
                    break;

                case FxCategory.StatusAura:
                    sb.AppendLine("            bp.SetUniformColor(\"uCoreColor\", new Color(0.76f, 1.00f, 0.88f, 1.00f));");
                    sb.AppendLine("            bp.SetUniformColor(\"uEdgeColor\", new Color(0.12f, 0.76f, 0.58f, 1.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            AnimationCurve auraFade = FxCurves.ClampedSmooth(");
                    sb.AppendLine("                (0.00f, 0.00f), (0.18f, 1.00f), (0.82f, 1.00f), (1.00f, 0.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddGroundDecal(\"aura_ring\", DecalShape.FilledDisc)");
                    sb.AppendLine("                .CustomShader(ShaderAuraRing, BlendModeKind.Additive)");
                    sb.AppendLine("                .Color(Color.white, 0.95f)");
                    sb.AppendLine("                .Radius(1.8f)");
                    sb.AppendLine("                .AlphaCurve(auraFade);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddEmitter(\"aura_motes\")");
                    sb.AppendLine("                .RateOverTime(14f)");
                    sb.AppendLine("                .Lifetime(0.75f, 1.15f)");
                    sb.AppendLine("                .Speed(0.45f, 0.85f)");
                    sb.AppendLine("                .Size(0.09f, 0.16f, 0.4f)");
                    sb.AppendLine("                .Forces(-0.35f, 0.8f)");
                    sb.AppendLine("                .Shape(EmissionShapeKind.CircleEdge, 0.85f)");
                    sb.AppendLine("                .MaxParticles(32)");
                    sb.AppendLine("                .Color(new Color(0.45f, 0.96f, 0.78f, 0.90f), 1.0f)");
                    sb.AppendLine("                .Blend(BlendModeKind.Additive);");
                    break;

                case FxCategory.Impact:
                    sb.AppendLine("            bp.SetUniformColor(\"uCoreColor\", new Color(1.00f, 0.96f, 0.82f, 1.00f));");
                    sb.AppendLine("            bp.SetUniformColor(\"uEdgeColor\", new Color(1.00f, 0.52f, 0.16f, 1.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            AnimationCurve flashFade = FxCurves.ClampedSmooth(");
                    sb.AppendLine("                (0.00f, 0.00f), (0.06f, 1.00f), (0.30f, 0.75f), (1.00f, 0.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddMesh3D(\"impact_flash\", Mesh3DShape.BillboardQuad)");
                    sb.AppendLine("                .CustomShader(ShaderImpactFlash, BlendModeKind.Additive)");
                    sb.AppendLine("                .Color(Color.white, 1.15f)");
                    sb.AppendLine("                .Scale3D(1.4f, 1.4f, 1.4f)");
                    sb.AppendLine("                .AlphaCurve(flashFade);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddEmitter(\"impact_sparks\")");
                    sb.AppendLine("                .Burst(22, 0.00f)");
                    sb.AppendLine("                .Lifetime(0.28f, 0.48f)");
                    sb.AppendLine("                .Speed(2.8f, 4.8f)");
                    sb.AppendLine("                .Size(0.10f, 0.20f, 0.3f)");
                    sb.AppendLine("                .Forces(2.4f, 0.6f)");
                    sb.AppendLine("                .Shape(EmissionShapeKind.Sphere, 0.25f)");
                    sb.AppendLine("                .MaxParticles(40)");
                    sb.AppendLine("                .Color(new Color(1.00f, 0.74f, 0.32f, 1.00f), 1.15f)");
                    sb.AppendLine("                .Blend(BlendModeKind.Additive);");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddActCue(ActPreset.ProjectileHit);");
                    break;

                case FxCategory.Telegraph:
                    sb.AppendLine("            bp.SetUniformColor(\"uCoreColor\", new Color(1.00f, 0.34f, 0.24f, 1.00f));");
                    sb.AppendLine("            bp.SetUniformColor(\"uEdgeColor\", new Color(0.78f, 0.10f, 0.08f, 1.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            AnimationCurve telegraphPulse = FxCurves.ClampedSmooth(");
                    sb.AppendLine("                (0.00f, 0.00f), (0.10f, 0.85f), (0.35f, 0.55f), (0.60f, 0.92f), (0.85f, 1.00f), (1.00f, 0.00f));");
                    sb.AppendLine();
                    sb.AppendLine("            bp.AddGroundDecal(\"telegraph_zone\", DecalShape.FilledDisc)");
                    sb.AppendLine("                .CustomShader(ShaderTelegraphZone, BlendModeKind.AlphaBlend)");
                    sb.AppendLine("                .Color(Color.white, 1.0f)");
                    sb.AppendLine("                .Radius(2.2f)");
                    sb.AppendLine("                .AlphaCurve(telegraphPulse);");
                    break;

                default:
                    throw new FxStudioBuildException($"Unsupported FxCategory '{category}' for scaffolding.");
            }

            sb.AppendLine($"            // Starter duration: {durationLiteral}s (override in Meta and curves as needed).");
        }
    }
}
