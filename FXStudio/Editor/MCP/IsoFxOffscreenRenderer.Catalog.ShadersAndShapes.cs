using System;
using System.Collections.Generic;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Shapes;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        private static readonly string[] StdLibHelperSignatures = {
            "float3 FxSanitizeRgb(float3 rgb)",
            "float FxSafePow(float b, float e) | half FxSafePow(half b, half e)",
            "float3 FxSafeNormalize(float3 v, float3 fallback) | float2 FxSafeNormalize(float2 v, float2 fallback)",
            "bool FxIsAdditiveBlend()",
            "bool FxIsPremultipliedBlend()",
            "bool FxIsMultiplyBlend()",
            "half4 FxComposeBlendOutput(half3 hdrRgb, half mask)",
            "half4 FxAdditiveOut(half3 rgb, half mask)",
            "float FxParticleSeed(FxFragInput i)",
            "float2 FxUv01FromCentered(float2 uv)",
            "FxPbrSurface FxInitPbrSurface(half3 albedo, half metallic, half smoothness, half3 emission)",
            "float3 FxLinearSrgbToOklab(float3 c)",
            "float3 FxOklabToLinearSrgb(float3 lab)",
            "float3 FxLerpOklabChromaSafe(float3 c0, float3 c1, float t)",
            "float FxAntiAliasStep(float edge, float val)",
            "float FxAntiAliasBand(float center, float halfWidth, float val)",
            "half4 FxPremulHybrid(half3 darkRgb, half darkAlpha, half3 glowRgb, half glowAdditive)",
            "float FxFresnel(float3 n, float3 v, float power)",
            "float FxHash21(float2 p)",
            "float FxValueNoise(float2 p)",
            "float FxFbm4(float2 p)",
            "float FxRemap01(float x, float a, float b)",
            "float2 FxRotate2D(float2 p, float ang)",
            "float FxPolarAngle01(float2 p)",
            "float FxAngleDelta01(float a, float b)",
            "float FxPolarNoise(float2 p, float radialScale, float angularFreq, float angleOffset)",
            "float FxFbmPolar(float2 p, float radialScale, float angularFreq, float angleOffset)",
            "float FxRingMask(float r, float radius, float width, float softness)",
            "float FxSoftClamp(float x, float knee)",
            "half3 FxPreserveHueHdr(half3 rgb, half knee)",
            "float FxHollowRim(float3 n, float3 v, float edgeLow, float edgeHigh, float coreKeep)",
            "float FxSdEquilateralTriangle(float2 p, float r)",
            "float FxSdBox(float2 p, float2 b)",
            "float FxSdHexagram(float2 p, float r)",
            "float FxSdRegularPolygon(float2 p, float r, float n)",
            "float2 FxDissolveEdge(float noiseVal, float dissolve01, float width)",
            "float3 FxExpandBillboardClamped(float3 worldPos, float2 quadCornerUV, float worldSize, float minScreenFrac, float maxScreenFrac)",
            "void FxTransformVertexPositionAndBasis(float3 posOS, float3 safeNormalOS, float4 tangentOS, out float3 posWS, out float4 posCS, out float3 normalWS, out float3 safeTangentWS)"
        };

        private static readonly string[] StdLibDepthHelperSignatures = {
            "float FxSampleSceneDepthRaw(float2 screenUV)",
            "float FxSampleSceneEyeDepth(float2 screenUV)",
            "half FxSoftDepthFade(float2 screenUV, float4 positionCS, float fadeDistance)"
        };

        private static readonly string[] StdLibOpaqueHelperSignatures = {
            "half3 FxSampleSceneColor(float2 screenUV)"
        };

        private static readonly HashSet<string> Shape2DSettingMethods = new HashSet<string>(StringComparer.Ordinal) {
            "ViewBox",
            "SoftEdge",
            "AutoFit",
            "SeamlessTile",
            "NoiseWarp",
            "ChannelMode",
            "ToChannel"
        };

        private static readonly HashSet<string> Shape2DPathMethods = new HashSet<string>(StringComparer.Ordinal) {
            "MoveTo",
            "LineTo",
            "QuadTo",
            "CubicTo",
            "ClosePath",
            "FillPath",
            "StrokePath",
            "FillSvgPath",
            "StrokeSvgPath",
            "FillContours",
            "StrokeContours"
        };

        private static readonly HashSet<string> Shape2DModifierMethods = new HashSet<string>(StringComparer.Ordinal) {
            "Combine",
            "AsSmoothUnion",
            "AsSubtract",
            "AsSmoothSubtract",
            "AsIntersect",
            "AsAccent",
            "MirrorX",
            "MirrorY",
            "RepeatRadial",
            "RepeatGrid",
            "ScatterRandom"
        };

        private static readonly HashSet<string> Mesh3DManualGeneratorMethods = new HashSet<string>(StringComparer.Ordinal) {
            "RawMesh",
            "Lathe",
            "Extrude2D",
            "ExtrudeContours2D",
            "ExtrudeSvgPath",
            "ExtrudeSvgFile",
            "SweepTube",
            "Loft",
            "Cylinder",
            "Box",
            "Polyhedron",
            "Cone",
            "Plane"
        };

        private static readonly HashSet<string> Mesh3DTransformMethods = new HashSet<string>(StringComparer.Ordinal) {
            "PaintRegion",
            "WithTransform",
            "RepeatRadial",
            "TaperProfile",
            "NoiseWarp",
            "BuryBase",
            "FlatNormals",
            "BakeHeightVertexColor",
            "CylindricalHeightUvs",
            "BoxProjectUvs"
        };

        private static Dictionary<string, object> BuildCustomShaderSandboxCatalog(string filter) {
            FxCustomShaderDirectiveSchema schema = FxCustomShaderGenerator.GetDirectiveSchema();

            var directiveSchemaObjs = new List<object>(schema.Directives.Count);
            for (int i = 0; i < schema.Directives.Count; i++) {
                FxDirectiveDescriptor d = schema.Directives[i];
                bool matches = string.IsNullOrEmpty(filter) ||
                               MatchesFilter(d.Name, filter) ||
                               MatchesFilter(d.Syntax, filter) ||
                               MatchesFilter(d.Description, filter);
                if (!matches) {
                    continue;
                }

                var allowed = new List<object>(d.AllowedValues.Count);
                for (int a = 0; a < d.AllowedValues.Count; a++) {
                    allowed.Add(d.AllowedValues[a]);
                }

                var entry = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "name", d.Name },
                    { "syntax", d.Syntax },
                    { "description", d.Description },
                    { "allowedValues", allowed }
                };
                if (!string.IsNullOrEmpty(d.DefaultValue)) {
                    entry["defaultValue"] = d.DefaultValue;
                }

                directiveSchemaObjs.Add(entry);
            }

            var uniformTypes = FilterStringList(schema.SupportedUniformTypes, filter);
            var blendFactors = FilterStringList(schema.SupportedBlendFactorNames, filter);
            var fragFields = FilterStringList(schema.FragInputFields, filter);
            var vertFields = FilterStringList(schema.VertInputFields, filter);
            var coreHelpers = FilterStringList(StdLibHelperSignatures, filter);
            var depthHelpers = FilterStringList(StdLibDepthHelperSignatures, filter);
            var opaqueHelpers = FilterStringList(StdLibOpaqueHelperSignatures, filter);

            var providedUniforms = new[] {
                "half _HdrIntensity, _Alpha, _AlphaCutoff, _FxProgress, _FxCharge, _UseCustomShape, _ShapeAccentStrength, _UseCustomShape2, _Shape2AccentStrength",
                "float4 _FxChannels (_FxChannels.x=Charge, _FxChannels.y=Heat, _FxChannels.z=ImpactPulse, _FxChannels.w=Custom), _FxDimensions, _TightUvBounds, _UvTilingScroll, _CustomParams",
                "float _FxTime, _FloorWorldY, _NoiseScale, _ScrollSpeedU, _ScrollSpeed, _Softness, _FlowStrength, _FlowSpeed, _DepthFadeDistance, _RingRadius, _RingThickness, _ConeAngleRad, _WipeMode, _ShapeType",
                "half _ErosionAmount, _FresnelPower, _DarkCoreContrast, _SweepStart, _SweepEnd, _SweepSoftness",
                "TEXTURE2D(_ShapeTex), TEXTURE2D(_ShapeTex2), TEXTURE2D(_FxNoiseAtlasTex), TEXTURE2D(_FxFlowmapTex)",
                "Runtime blend queries: bool FxIsAdditiveBlend(), bool FxIsPremultipliedBlend(), bool FxIsMultiplyBlend()",
                "Compile-time defines: FX_IS_ADDITIVE, FX_BLEND_IS_AUTO, FX_SRC_BLEND_ONE, FX_REQUIRE_DEPTH, FX_REQUIRE_OPAQUE"
            };

            var validationConstraints = new[] {
                "Declare explicit colors with '// @Uniform color uMyColor = (r, g, b, a)'; override via bp.SetUniformColor, bp.SetTrackUniformColor, or bp.SetSharedColors(params (string, Color)[]).",
                "Multi-shader files (*.fxshaders.hlsl) are supported in Definitions/<FxClassName>/: put shared helpers/uniforms under '// @SharedCommon' and declare each shader section with '// @Shader <Name>'.",
                "Use FxComposeBlendOutput(hdrRgb, mask) to return blend-safe half4 for Additive, Premultiplied, and AlphaBlend without manual branching.",
                "Lit/PBR entrypoint ('// @Lighting Lit', '// @SurfaceMode PBR', optional '// @FlatShading On'): void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) — initialize s via FxInitPbrSurface(albedo, metallic, smoothness, emission). FxPbrSurface fields: albedo, alpha, metallic, smoothness, occlusion, emission, normalWS.",
                "Directive '// @Blend Auto' rejects compile-time '#if FX_IS_ADDITIVE' (FX_IS_ADDITIVE is always 0 under Auto); use FxIsAdditiveBlend() at runtime.",
                "Directive '// @AlphaMode Auto' multiplies customOut.a by effectiveAlpha and rejects direct references to _Alpha in snippet bodies."
            };

            var preCompileLinterRules = new[] {
                "Forbid GLSLisms: atan(y, x) (use atan2(y, x)), mat2/mat3/mat4 (use float2x2/float3x3/float4x4), and texture(tex, uv) (use SAMPLE_TEXTURE2D).",
                "Forbid '// @Uniform' declarations whose names collide with built-in shader uniforms/properties.",
                "Require '// @RequireDepth On' whenever calling FxSoftDepthFade, FxSampleSceneDepthRaw, or FxSampleSceneEyeDepth.",
                "Require '// @RequireOpaque On' whenever calling FxSampleSceneColor."
            };

            var examples = new Dictionary<string, object>(StringComparer.Ordinal) {
                {
                    "explicitColorSurface",
                    "// @Blend Additive\n" +
                    "// @Cull Off\n" +
                    "// @ZWrite Off\n" +
                    "// @DarkCoreContrast Off\n" +
                    "// @Uniform color uCoreColor = (1.0, 0.72, 0.25, 1.0)\n" +
                    "// @Uniform color uEdgeColor = (0.9, 0.18, 0.05, 1.0)\n" +
                    "// @Uniform float uIntensity = 2.0\n" +
                    "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                    "    float2 p = i.uv * 2.0 - 1.0;\n" +
                    "    float r = length(p);\n" +
                    "    float n = FxFbmPolar(FxRotate2D(p, i.fxTime * 1.4), 2.5, 4.0, 0.5);\n" +
                    "    float ring = FxRingMask(r + (n - 0.5) * 0.08, lerp(0.18, 0.84, saturate(i.progress)), 0.06, 0.03);\n" +
                    "    float outerFade = 1.0 - smoothstep(0.86, 0.98, r);\n" +
                    "    half mask = saturate((half)(ring * outerFade));\n" +
                    "    half3 col = lerp(uEdgeColor.rgb, uCoreColor.rgb, mask) * (half)uIntensity;\n" +
                    "    return FxComposeBlendOutput(FxPreserveHueHdr(col, 2.2h), mask);\n" +
                    "}"
                },
                {
                    "gpuPointFieldClamped",
                    "// @Blend Additive\n" +
                    "// @Cull Off\n" +
                    "// @Uniform color uSparkColor = (0.4, 0.85, 1.0, 1.0)\n" +
                    "// @Uniform float uGravity = 1.2\n" +
                    "void EvaluateCustomFxVert(inout FxVertInput v) {\n" +
                    "    float age = max(0.0, v.fxTime - _FxDimensions.x);\n" +
                    "    float life01 = saturate(age / max(v.uv3.y, 0.01));\n" +
                    "    float3 centerWS = v.positionWS + v.uv2.xyz * age;\n" +
                    "    centerWS.y -= 0.5 * uGravity * age * age;\n" +
                    "    float size = v.uv3.x * (1.0 - life01 * 0.65) * step(life01, 0.999);\n" +
                    "    v.positionWS = FxExpandBillboardClamped(centerWS, v.uv, size, 0.004, 0.08);\n" +
                    "    v.custom0 = float4(life01, v.uv3.z, v.uv3.w, 1.0);\n" +
                    "}\n" +
                    "half4 EvaluateCustomFx(FxFragInput i) {\n" +
                    "    float d = length(FxUv01FromCentered(i.uv) - 0.5);\n" +
                    "    if (d > 0.5) discard;\n" +
                    "    float life01 = saturate(i.custom0.x);\n" +
                    "    half a = (half)(exp(-d * d * 24.0) * (1.0 - life01));\n" +
                    "    return FxComposeBlendOutput(uSparkColor.rgb * 2.2h, a);\n" +
                    "}"
                },
                {
                    "pbrLitMultiShader",
                    "// @SharedCommon\n" +
                    "// @Uniform color uBaseColor = (0.36, 0.34, 0.32, 1.0)\n" +
                    "// @Uniform color uRimColor = (1.0, 0.65, 0.25, 1.0)\n" +
                    "// @Shader BasaltSpike\n" +
                    "// @Lighting Lit\n" +
                    "// @FlatShading On\n" +
                    "// @SurfaceMode PBR\n" +
                    "// @Cull Back\n" +
                    "// @ZWrite On\n" +
                    "// @VertexColor Manual\n" +
                    "void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) {\n" +
                    "    half height01 = saturate(i.vertexColor.r);\n" +
                    "    half3 albedo = lerp(uBaseColor.rgb * 0.45h, uBaseColor.rgb, height01);\n" +
                    "    half3 emission = uRimColor.rgb * (1.0h - height01) * 0.6h;\n" +
                    "    s = FxInitPbrSurface(albedo, 0.05h, 0.18h, emission);\n" +
                    "    s.occlusion = lerp(0.55h, 1.0h, height01);\n" +
                    "}"
                }
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "templateAssetPath", FxCustomShaderGenerator.TemplateAssetPath },
                { "snippetExtension", FxCustomShaderGenerator.SnippetExtension },
                { "multiShaderExtension", ".fxshaders.hlsl" },
                { "maxUserUniforms", schema.MaxUserUniforms },
                { "supportedUniformTypes", uniformTypes },
                { "supportedBlendFactorNames", blendFactors },
                { "validationConstraints", FilterStringList(validationConstraints, filter) },
                { "preCompileLinterRules", FilterStringList(preCompileLinterRules, filter) },
                { "requiredEntrypoint", "Unlit/Color: half4 EvaluateCustomFx(FxFragInput i) | Lit PBR (@Lighting Lit + @SurfaceMode PBR): void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s)" },
                { "optionalVertexEntrypoint", "void EvaluateCustomFxVert(inout FxVertInput v)" },
                { "blendOutputHelper", "half4 FxComposeBlendOutput(half3 hdrRgb, half mask)" },
                { "pbrSurfaceFields", "FxPbrSurface { half3 albedo; half alpha; half metallic; half smoothness; half occlusion; half3 emission; float3 normalWS; } (initialize via FxInitPbrSurface)" },
                { "fragInputFields", fragFields },
                { "vertInputFields", vertFields },
                { "directiveSchema", directiveSchemaObjs },
                { "particleVertexStreams", "Emitter: Position, Normal, Color, UV, UV2 (TEXCOORD1: x=AgePercent, yz=StableRandomXY, w=Speed). GpuPointField: Position=origin, uv=quadCorner [-0.5..+0.5], uv2=TEXCOORD1 (vx, vy, vz, speed), uv3=TEXCOORD2 (scale, lifetime, randomSeed01, tierId)." },
                { "helperFunctions", coreHelpers },
                { "depthHelperFunctions", depthHelpers },
                { "opaqueHelperFunctions", opaqueHelpers },
                { "providedUniforms", FilterStringList(providedUniforms, filter) },
                { "glslCompatLayer", new List<object> {
                    "vec2, vec3, vec4 -> float2, float3, float4",
                    "mix(a, b, t) -> lerp((a), (b), (t))",
                    "fract(x) -> frac(x), inversesqrt(x) -> rsqrt(x)",
                    "mod(x, y) -> ((x) - (y) * floor((x) / (y)))",
                    "Linter rejects atan(y, x), mat2/mat3/mat4, and texture(tex, uv) — use atan2(y, x), floatNxN, and SAMPLE_TEXTURE2D."
                } },
                { "forbiddenConstructs", new List<object> {
                    "ShaderLab block declarations: Shader \"...\", SubShader {, Pass {, Properties {, Tags {, Category {, GrabPass, UsePass, Fallback, CustomEditor",
                    "#pragma, #include, CBUFFER_START, UNITY_INSTANCING_BUFFER_START",
                    "GLSLisms rejected by pre-compile linter: atan(y, x), mat2/mat3/mat4, texture(...)",
                    "@Uniform names colliding with built-in shader uniforms/properties",
                    "Calling FxSoftDepthFade / FxSampleSceneDepthRaw / FxSampleSceneEyeDepth without '// @RequireDepth On'",
                    "Calling FxSampleSceneColor without '// @RequireOpaque On'",
                    "Preprocessor '#if FX_IS_ADDITIVE' under '// @Blend Auto'",
                    "Redefining Vert/Frag or reserved template symbols via #define"
                } },
                { "builderUsage", ".CustomShader(\"<SnippetName>\", BlendModeKind.*).CustomShaderParams(x, y, z, w).CustomShape(shape1, accent).CustomShape2(shape2, accent).ZWrite(bool)" },
                { "examples", examples }
            };
        }

        private static Dictionary<string, object> BuildCustomShape2DBuilderCatalog(string filter) {
            var settingsAndWarps = new List<object>();
            var analyticPrimitives = new List<object>();
            var vectorPathAndSvg = new List<object>();
            var modifiersAndSymmetry = new List<object>();

            List<string> methods = CollectMethodSignatures(typeof(FxShape2DBuilder), ".", includeStatic: false, includeInstance: true);
            for (int i = 0; i < methods.Count; i++) {
                string sig = methods[i];
                if (!MatchesFilter(sig, filter)) {
                    continue;
                }

                string methodName = ExtractMethodNameFromSignature(sig, ".");
                if (Shape2DSettingMethods.Contains(methodName)) {
                    settingsAndWarps.Add(sig);
                } else if (Shape2DPathMethods.Contains(methodName)) {
                    vectorPathAndSvg.Add(sig);
                } else if (Shape2DModifierMethods.Contains(methodName)) {
                    modifiersAndSymmetry.Add(sig);
                } else {
                    analyticPrimitives.Add(sig);
                }
            }

            List<string> rampRaw = CollectMethodSignatures(typeof(FxRamp2DBuilder), ".", includeStatic: false, includeInstance: true);
            var rampMethods = new List<object>(rampRaw.Count);
            for (int i = 0; i < rampRaw.Count; i++) {
                if (MatchesFilter(rampRaw[i], filter)) {
                    rampMethods.Add(rampRaw[i]);
                }
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "coordinateSpace", "Normalized [0..1] by default, or custom space via .ViewBox(width, height)." },
                { "aliases", "FxShape2DBuilder.Rect(...) is an alias for Box(...)." },
                { "modifierOrderRule", "CRITICAL: Modifiers (.RepeatRadial, .RepeatGrid, .MirrorX, .MirrorY, .AsAccent, .ToChannel) are POSTFIX — they modify the PREVIOUS drawing command, NEVER the next one. Correct: s.Petal(0.5f, 0.72f, ...).RepeatRadial(8, 0.5f, 0.5f). Wrong: s.Ring(...).RepeatRadial(8, ...).Petal(...)." },
                { "channelPackingRGBA32", "Default packed mode: R = Anti-aliased Mask, G = CoreHeat [0..1], B = Accent [0..1], A = Anti-aliased Mask. Call .ChannelMode(IndependentRgba) + .ToChannel(...) to author independent R/G/B/A masks (with RadialGradient, JaggedPolyline, MultiLobeCloud). DefineRamp2D stores direct RGBA color." },
                { "resolutionLimits", $"Power-of-2 in [{CustomShape2DSpec.MinResolution}..{CustomShape2DSpec.MaxResolution}], max flipbook atlas {CustomShape2DSpec.MaxAtlasDimension}px, max commands {CustomShape2DSpec.MaxCommandsPerFrame}." },
                { "settingsAndWarps", settingsAndWarps },
                { "analyticPrimitives", analyticPrimitives },
                { "vectorPathAndSvg", vectorPathAndSvg },
                { "modifiersAndSymmetry", modifiersAndSymmetry },
                { "ramp2DBuilder", rampMethods }
            };
        }

        private static Dictionary<string, object> BuildSvgPathSubsetCatalog(string filter) {
            var commands = new[] {
                "M / m (MoveTo)",
                "L / l (LineTo)",
                "H / h (Horizontal LineTo)",
                "V / v (Vertical LineTo)",
                "Q / q (Quadratic Bezier)",
                "T / t (Smooth Quadratic Bezier)",
                "C / c (Cubic Bezier)",
                "S / s (Smooth Cubic Bezier)",
                "A / a (Elliptical Arc)",
                "Z / z (ClosePath)"
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "supportedCommands", FilterStringList(commands, filter) },
                { "coordinateMapping", "svgYDown=true flips Y relative to ViewBoxHeight (0..ViewBoxHeight -> Unity bottom-up UV)." },
                { "numberParsing", "CultureInfo.InvariantCulture." },
                {
                    "limits",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "maxSubpaths", FxSvgPathParser.MaxSubpaths },
                        { "maxSegmentsPerPath", FxSvgPathParser.MaxSegmentsPerPath }
                    }
                }
            };
        }

        private static Dictionary<string, object> BuildCustomMesh3DBuilderCatalog(string filter) {
            var primitives = new List<object>();
            var manualGenerators = new List<object>();
            var transformsAndMerge = new List<object>();

            List<string> methods = CollectMethodSignatures(typeof(FxCustomMesh3DBuilder), ".", includeStatic: false, includeInstance: true);
            for (int i = 0; i < methods.Count; i++) {
                string sig = methods[i];
                if (!MatchesFilter(sig, filter)) {
                    continue;
                }

                string methodName = ExtractMethodNameFromSignature(sig, ".");
                if (Mesh3DManualGeneratorMethods.Contains(methodName)) {
                    manualGenerators.Add(sig);
                } else if (Mesh3DTransformMethods.Contains(methodName)) {
                    transformsAndMerge.Add(sig);
                } else {
                    primitives.Add(sig);
                }
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "autoAxis", "Cylinder, Cone, and Lathe auto-align along MeshAxis.UpY unless overridden via .Axis(...)." },
                { "manualGenerators", manualGenerators },
                { "primitives", primitives },
                { "transformsAndMerge", transformsAndMerge },
                {
                    "limits",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "maxCommands", CustomMesh3DSpec.MaxCommands },
                        { "maxRadialRepeats", CustomMesh3DSpec.MaxRadialRepeats },
                        { "maxVertices", 16000 },
                        { "hardMaxVertices", CustomMesh3DSpec.MaxVertices },
                        { "hardMaxTriangles", CustomMesh3DSpec.MaxTriangles }
                    }
                }
            };
        }
    }
}
