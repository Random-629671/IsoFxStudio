using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEditor;
using UnityEngine.Rendering;

namespace FxStudio.Editor.CustomAssets {
    public sealed class FxDirectiveDescriptor {
        public string Name;
        public string Syntax;
        public string DefaultValue;
        public string Description;
        public List<string> AllowedValues = new List<string>();
    }

    public sealed class FxCustomShaderDirectiveSchema {
        public int MaxUserUniforms;
        public readonly List<string> SupportedUniformTypes = new List<string>();
        public readonly List<FxDirectiveDescriptor> Directives = new List<FxDirectiveDescriptor>();
        public readonly List<string> SupportedBlendFactorNames = new List<string>();
        public readonly List<string> FragInputFields = new List<string>();
        public readonly List<string> VertInputFields = new List<string>();
        public readonly List<string> HelperFunctions = new List<string>();
        public readonly List<string> DepthHelperFunctions = new List<string>();
        public readonly List<string> OpaqueHelperFunctions = new List<string>();
    }

    internal sealed class FxInspectedUniform {
        public string Type;
        public string Name;
        public string DefaultValue;
    }

    internal sealed class FxInspectedSnippetMetadata {
        public string CustomShaderId;
        public string ShaderName;
        public string SnippetAssetPath;
        public string GeneratedShaderAssetPath;
        public bool IsValid;
        public string ExpandedSource;
        public string Blend;
        public string BlendOp;
        public string Offset;
        public string ColorMask;
        public string ZWrite;
        public string ZTest;
        public string Queue;
        public string RenderType;
        public string Cull;
        public string AlphaMode;
        public string Lighting;
        public string FlatShading;
        public string SurfaceMode;
        public bool RequireDepth;
        public bool RequireOpaque;
        public string DarkCoreContrast;
        public string VertexColor;
        public string FloorClip;
        public bool SoftFloorClip;
        public float FloorClipFadeMeters;
        public readonly List<string> IncludeAssetPaths = new List<string>();
        public readonly List<string> IncludeFullPaths = new List<string>();
        public readonly List<FxInspectedUniform> Uniforms = new List<FxInspectedUniform>();
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<FxShaderCompileMessage> Messages = new List<FxShaderCompileMessage>();
    }

    public static partial class FxCustomShaderGenerator {
        public const int MaxUserUniforms = 32;
        private const double MetadataCacheStatCoalesceSeconds = 0.25;

        private sealed class CachedSnippetPathEntry {
            public bool Found;
            public string FxFolder;
            public string SnippetAssetPath;
            public double VerifiedAtEditorTime;
        }

        private sealed class CachedInspectedMetadataEntry {
            public FxInspectedSnippetMetadata Metadata;
            public string FullSourcePath;
            public long SourceWriteTicks;
            public List<(string FullPath, long WriteTicks)> IncludeTicks;
            public double VerifiedAtEditorTime;
        }

        private static readonly Dictionary<string, CachedSnippetPathEntry> s_snippetPathCache =
            new Dictionary<string, CachedSnippetPathEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, CachedInspectedMetadataEntry> s_inspectedMetadataCache =
            new Dictionary<string, CachedInspectedMetadataEntry>(StringComparer.OrdinalIgnoreCase);

        [InitializeOnLoadMethod]
        private static void RegisterSnippetMetadataCacheCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= InvalidateSnippetMetadataCache;
            AssemblyReloadEvents.beforeAssemblyReload += InvalidateSnippetMetadataCache;
        }

        public static void InvalidateSnippetMetadataCache() {
            s_snippetPathCache.Clear();
            s_inspectedMetadataCache.Clear();
        }

        private static bool IsCachedMetadataFresh(CachedInspectedMetadataEntry entry, double now) {
            if (entry == null || entry.Metadata == null) {
                return false;
            }

            if (now >= 0.0 && (now - entry.VerifiedAtEditorTime) < MetadataCacheStatCoalesceSeconds) {
                return true;
            }

            if (string.IsNullOrEmpty(entry.FullSourcePath) || !File.Exists(entry.FullSourcePath)) {
                return false;
            }

            if (File.GetLastWriteTimeUtc(entry.FullSourcePath).Ticks != entry.SourceWriteTicks) {
                return false;
            }

            if (entry.IncludeTicks != null) {
                for (int i = 0; i < entry.IncludeTicks.Count; i++) {
                    (string incPath, long incTicks) = entry.IncludeTicks[i];
                    long currentTicks = File.Exists(incPath) ? File.GetLastWriteTimeUtc(incPath).Ticks : 0L;
                    if (currentTicks != incTicks) {
                        return false;
                    }
                }
            }

            entry.VerifiedAtEditorTime = now;
            return true;
        }

        private static readonly string[] Volumetric3DSnippetTokens = {
            "Column",
            "Pillar",
            "Dome",
            "Bell",
            "Shaft",
            "Cylinder",
            "Sphere",
            "Torus",
            "Volume",
            "Shell",
            "Orb"
        };

        private static readonly string[] Planar2DSnippetTokens = {
            "Circle",
            "Decal",
            "Ribbon",
            "Portal",
            "Seal",
            "Ring",
            "Wave",
            "Scorch",
            "Spark",
            "Trail",
            "Slash",
            "Quad",
            "Disc"
        };

        private static readonly string[] GroundDecalFloorClipTokens = {
            "Decal",
            "Ground",
            "Scorch",
            "Crack",
            "Seal",
            "Telegraph",
            "Crater",
            "Gouge",
            "Rune",
            "Floor",
            "Footprint",
            "Puddle",
            "FrostPatch"
        };

        private static readonly HashSet<string> BuiltInStandardCbufferFields = new HashSet<string>(StringComparer.Ordinal) {
            "_CoreColor",
            "_MidColor",
            "_EdgeColor",
            "_GroundTint",
            "_AccentCoolColor",
            "_AccentHotColor",
            "_HdrIntensity",
            "_Alpha",
            "_AlphaCutoff",
            "_FxTime",
            "_FxProgress",
            "_FxCharge",
            "_FxChannels",
            "_FxDimensions",
            "_FloorWorldY",
            "_FloorFadeHeight",
            "_UseCustomShape",
            "_ShapeAccentStrength",
            "_UseCustomShape2",
            "_Shape2AccentStrength",
            "_TightUvBounds",
            "_NoiseScale",
            "_ScrollSpeedU",
            "_ScrollSpeed",
            "_ErosionAmount",
            "_Softness",
            "_FlowStrength",
            "_FlowSpeed",
            "_DepthFadeDistance",
            "_ShapeType",
            "_WipeMode",
            "_RingRadius",
            "_RingThickness",
            "_ConeAngleRad",
            "_FresnelPower",
            "_DarkCoreContrast",
            "_SweepStart",
            "_SweepEnd",
            "_SweepSoftness",
            "_UvClipAxis",
            "_UvWrapMode",
            "_UvTilingScroll",
            "_UvSwirlWarp",
            "_CustomParams",
            "_BillboardMode",
            "_BillboardRoll",
            "_CullMode",
            "_SrcBlend",
            "_DstBlend",
            "_ZWrite"
        };

        private static readonly HashSet<string> BuiltInLitCbufferFields = new HashSet<string>(StringComparer.Ordinal) {
            "_Metallic",
            "_Smoothness",
            "_OcclusionStrength",
            "_EmissionColor",
            "_RimColor",
            "_RimPower",
            "_RimStrength",
            "_ReceiveShadows"
        };

        private static bool IsGroundDecalSnippetName(string snippetNameOrPath) {
            if (string.IsNullOrWhiteSpace(snippetNameOrPath)) {
                return false;
            }

            string stem = Path.GetFileNameWithoutExtension(snippetNameOrPath.Replace('\\', '/'));
            if (stem.EndsWith(".fxshader", StringComparison.OrdinalIgnoreCase)) {
                stem = stem.Substring(0, stem.Length - ".fxshader".Length);
            }

            for (int i = 0; i < GroundDecalFloorClipTokens.Length; i++) {
                if (stem.IndexOf(GroundDecalFloorClipTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        private struct UniformDecl {
            public string Type;
            public string Name;
            public float X;
            public float Y;
            public float Z;
            public float W;
            public int IntVal;
            public string SourcePath;
            public int SourceLine;
        }

        private struct SnippetDirectives {
            public string ZWrite;
            public bool HasExplicitZWrite;
            public string ZTest;
            public string Queue;
            public bool HasExplicitQueue;
            public string RenderType;
            public bool HasExplicitRenderType;
            public string Blend;
            public bool HasExplicitBlend;
            public string BlendState;
            public BlendMode DefaultSrcBlend;
            public BlendMode DefaultDstBlend;
            public bool IsBlendAuto;
            public bool IsBlendAdditive;
            public bool IsBlendOpaque;
            public bool IsSrcBlendOne;
            public bool IsBlendMultiply;
            public string BlendOp;
            public string ColorMask;
            public float OffsetFactor;
            public float OffsetUnits;
            public string Cull;
            public bool HasExplicitCull;
            public string AlphaMode;
            public string Lighting;
            public string FlatShading;
            public string SurfaceMode;
            public string SurfaceModeSourcePath;
            public int SurfaceModeLine;
            public bool RequireDepth;
            public bool RequireOpaque;
            public string DarkCoreContrast;
            public string VertexColor;
            public string FloorClipMode;
            public float FloorFadeHeight;
            public bool SoftFloorClip;
            public float FloorClipFadeMeters;
            public List<UniformDecl> Uniforms;

            public bool IsLit => string.Equals(Lighting, "Lit", StringComparison.OrdinalIgnoreCase);
            public bool IsFlatShading => string.Equals(FlatShading, "On", StringComparison.OrdinalIgnoreCase);
            public bool IsSurfacePbr => string.Equals(SurfaceMode, "PBR", StringComparison.OrdinalIgnoreCase);

            public bool ResolveEffectiveSoftFloorClip(string snippetNameOrPath) {
                if (string.Equals(FloorClipMode, "Hard", StringComparison.OrdinalIgnoreCase)) {
                    return false;
                }

                if (string.Equals(FloorClipMode, "Soft", StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }

                if (IsBlendOpaque || IsGroundDecalSnippetName(snippetNameOrPath)) {
                    return false;
                }

                return true;
            }

            public static SnippetDirectives CreateDefault() {
                return new SnippetDirectives {
                    ZWrite = "Auto",
                    HasExplicitZWrite = false,
                    ZTest = "LEqual",
                    Queue = "Transparent",
                    HasExplicitQueue = false,
                    RenderType = "Transparent",
                    HasExplicitRenderType = false,
                    Blend = "Auto",
                    HasExplicitBlend = false,
                    BlendState = "[_SrcBlend] [_DstBlend]",
                    DefaultSrcBlend = BlendMode.SrcAlpha,
                    DefaultDstBlend = BlendMode.One,
                    IsBlendAuto = true,
                    IsBlendAdditive = false,
                    IsBlendOpaque = false,
                    IsSrcBlendOne = false,
                    IsBlendMultiply = false,
                    BlendOp = "Add",
                    ColorMask = "RGBA",
                    OffsetFactor = 0f,
                    OffsetUnits = 0f,
                    Cull = "Auto",
                    HasExplicitCull = false,
                    AlphaMode = "Auto",
                    Lighting = "Unlit",
                    FlatShading = "Off",
                    SurfaceMode = "Color",
                    SurfaceModeSourcePath = string.Empty,
                    SurfaceModeLine = 0,
                    RequireDepth = false,
                    RequireOpaque = false,
                    DarkCoreContrast = "Auto",
                    VertexColor = "Auto",
                    FloorClipMode = "Auto",
                    FloorFadeHeight = 0.25f,
                    SoftFloorClip = false,
                    FloorClipFadeMeters = 0.25f,
                    Uniforms = new List<UniformDecl>(8)
                };
            }
        }

        private static readonly string[] ValidBlendFactors = {
            "Zero",
            "One",
            "DstColor",
            "SrcColor",
            "OneMinusDstColor",
            "SrcAlpha",
            "OneMinusSrcAlpha",
            "DstAlpha",
            "OneMinusDstAlpha",
            "SrcAlphaSaturate"
        };

        private static readonly string[] ValidUniformTypes = {
            "float",
            "float2",
            "float3",
            "float4",
            "color",
            "int"
        };

        private static readonly HashSet<string> SnippetOnlyDirectiveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "ZWrite",
            "ZTest",
            "Queue",
            "RenderType",
            "Blend",
            "BlendOp",
            "Offset",
            "ColorMask",
            "Cull",
            "AlphaMode",
            "RequireDepth",
            "RequireOpaque",
            "DarkCoreContrast",
            "VertexColor",
            "FloorClip",
            "Lighting",
            "FlatShading",
            "SurfaceMode",
            "Shader",
            "SharedCommon"
        };

        private static readonly Regex DirectiveLineRegex = new Regex(
            @"^\s*//\s*@([A-Za-z0-9_]+)\s+(.+?)\s*$",
            RegexOptions.CultureInvariant);

        private static readonly Regex QueueValueRegex = new Regex(
            @"^(?:Background|Geometry|AlphaTest|Transparent|Overlay)(?:[+-]\d{1,4})?$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex EvaluateFragV2Regex = new Regex(
            @"\b(?:half4|float4)\s+EvaluateCustomFx\s*\(\s*(?:in\s+)?FxFragInput\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex EvaluateFragPbrRegex = new Regex(
            @"\bvoid\s+EvaluateCustomFxPbr\s*\(\s*(?:in\s+)?FxFragInput\s+[A-Za-z_][A-Za-z0-9_]*\s*,\s*inout\s+FxPbrSurface\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex EvaluateFragPbrAnyRegex = new Regex(
            @"\bvoid\s+EvaluateCustomFxPbr\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex SharedCommonLineRegex = new Regex(
            @"^\s*//\s*@SharedCommon(?:\s+.*)?$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex EvaluateVertAnyRegex = new Regex(
            @"\bvoid\s+EvaluateCustomFxVert\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex EvaluateVertV2Regex = new Regex(
            @"\bvoid\s+EvaluateCustomFxVert\s*\(\s*inout\s+FxVertInput\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex AlphaReferenceRegex = new Regex(
            @"\b_Alpha\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex PreprocessorFxIsAdditiveRegex = new Regex(
            @"^\s*#\s*(?:if|ifdef|ifndef|elif)\b[^\n]*\bFX_IS_ADDITIVE\b",
            RegexOptions.CultureInvariant | RegexOptions.Multiline);

        private static readonly Regex UniformDeclRegex = new Regex(
            @"^([^\s=]+)\s+([^\s=]+)\s*(?:=\s*(.+))?$",
            RegexOptions.CultureInvariant);

        private static readonly Regex DepthHelperCallRegex = new Regex(
            @"\b(FxSoftDepthFade|FxSampleSceneDepthRaw|FxSampleSceneEyeDepth)\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex OpaqueHelperCallRegex = new Regex(
            @"\b(FxSampleSceneColor)\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex LitBuiltinRefRegex = new Regex(
            @"\b(_Metallic|_Smoothness|_OcclusionStrength|_EmissionColor|_RimColor|_RimPower|_RimStrength|_ReceiveShadows)\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex VertexColorMemberReadRegex = new Regex(
            @"\b([A-Za-z_][A-Za-z0-9_]*\.vertexColor)\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex GlslAtanCallRegex = new Regex(
            @"\batan\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex GlslMatTypeRegex = new Regex(
            @"\b(mat[234])\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex GlslDerivCallRegex = new Regex(
            @"\b(dFdx|dFdy)\b",
            RegexOptions.CultureInvariant);

        private static readonly Regex GlslTextureCallRegex = new Regex(
            @"\btexture\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex VectorCtorRegex = new Regex(
            @"\b((?:float|half|vec)[234])\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex PowCallRegex = new Regex(
            @"\bpow\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly Regex NumericScalarLiteralRegex = new Regex(
            @"^[+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?[hHfF]?$",
            RegexOptions.CultureInvariant);

        private static readonly Regex ScalarCallCtorArgRegex = new Regex(
            @"^(?:sin|cos|tan|abs|sqrt|rsqrt|length|dot|saturate|frac|floor|ceil|smoothstep|pow|exp|log|clamp|min|max|lerp|FxHash21|FxValueNoise|FxFbm4|FxFresnel|FxSoftClamp)\s*\(",
            RegexOptions.CultureInvariant);

        private static readonly (Regex Pattern, string Reason)[] ForbiddenSnippetPatterns = {
            (new Regex(@"\bShader\s*""", RegexOptions.CultureInvariant), "Snippet cannot declare a top-level 'Shader \"...\"' block."),
            (new Regex(@"\bSubShader\s*\{", RegexOptions.CultureInvariant), "Snippet cannot declare 'SubShader' blocks."),
            (new Regex(@"\bPass\s*\{", RegexOptions.CultureInvariant), "Snippet cannot declare custom 'Pass' blocks."),
            (new Regex(@"\bProperties\s*\{", RegexOptions.CultureInvariant), "Snippet cannot declare ShaderLab 'Properties' blocks."),
            (new Regex(@"\bTags\s*\{", RegexOptions.CultureInvariant), "Snippet cannot declare shader 'Tags' blocks."),
            (new Regex(@"\bCategory\s*\{", RegexOptions.CultureInvariant), "Snippet cannot declare 'Category' blocks."),
            (new Regex(@"\b(?:GrabPass|UsePass|Fallback|CustomEditor)\b", RegexOptions.CultureInvariant), "Snippet cannot declare GrabPass, UsePass, Fallback, or CustomEditor blocks."),
            (new Regex(@"\b(?:HLSLPROGRAM|ENDHLSL|CGPROGRAM|ENDCG)\b", RegexOptions.CultureInvariant), "Snippet cannot contain HLSLPROGRAM/CGPROGRAM block directives."),
            (new Regex(@"^\s*#\s*(?:pragma|include)\b", RegexOptions.CultureInvariant | RegexOptions.Multiline), "Snippet cannot declare '#pragma' or '#include' directives. Use '// @Include <File>.hlsl' for local shared HLSL helpers."),
            (new Regex(@"^\s*#\s*(?:define|undef)\s+(?:_FloorWorldY|_SrcBlend|_DstBlend|_ZWrite|_BillboardMode|_BillboardRoll|UnityPerMaterial|FxPerInstance|Vert|Frag|EvaluateCustomFx|EvaluateCustomFxPbr|EvaluateCustomFxVert|FxVertInput|FxFragInput|FxPbrSurface|FxIsAdditiveBlend|FxIsMultiplyBlend|clip|FX_IS_ADDITIVE|FX_IS_MULTIPLY|FX_BLEND_IS_AUTO|FX_SRC_BLEND_ONE|FX_REQUIRE_DEPTH|FX_REQUIRE_OPAQUE|FX_FLAT_SHADING|FX_LIT_MODE|FX_LIT_OPAQUE|FX_SURFACE_MODE_PBR)\b", RegexOptions.CultureInvariant | RegexOptions.Multiline), "Snippet cannot redefine reserved template symbols via preprocessor directives."),
            (new Regex(@"\b(?:CBUFFER_START|CBUFFER_END|UNITY_INSTANCING_BUFFER_START|UNITY_INSTANCING_BUFFER_END)\b", RegexOptions.CultureInvariant), "Snippet cannot redeclare CBUFFER or instancing buffers."),
            (new Regex(@"\b(?:Varyings\s+Vert|half4\s+Frag|float4\s+Frag)\s*\(", RegexOptions.CultureInvariant), "Snippet cannot redefine template 'Vert' or 'Frag' entrypoints.")
        };

        public static bool IsVolumetric3DSnippetName(string snippetNameOrPath) {
            if (string.IsNullOrWhiteSpace(snippetNameOrPath)) {
                return false;
            }

            string stem = Path.GetFileNameWithoutExtension(snippetNameOrPath.Replace('\\', '/'));
            if (stem.EndsWith(".fxshader", StringComparison.OrdinalIgnoreCase)) {
                stem = stem.Substring(0, stem.Length - ".fxshader".Length);
            }

            for (int i = 0; i < Planar2DSnippetTokens.Length; i++) {
                if (stem.IndexOf(Planar2DSnippetTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return false;
                }
            }

            for (int i = 0; i < Volumetric3DSnippetTokens.Length; i++) {
                if (stem.IndexOf(Volumetric3DSnippetTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        public static string ResolveRecommendedCullDirective(string snippetNameOrRole) {
            if (string.IsNullOrWhiteSpace(snippetNameOrRole)) {
                return "Auto";
            }

            string stem = Path.GetFileNameWithoutExtension(snippetNameOrRole.Replace('\\', '/'));
            if (stem.EndsWith(".fxshader", StringComparison.OrdinalIgnoreCase)) {
                stem = stem.Substring(0, stem.Length - ".fxshader".Length);
            }

            for (int i = 0; i < Planar2DSnippetTokens.Length; i++) {
                if (stem.IndexOf(Planar2DSnippetTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return "Off";
                }
            }

            for (int i = 0; i < Volumetric3DSnippetTokens.Length; i++) {
                if (stem.IndexOf(Volumetric3DSnippetTokens[i], StringComparison.OrdinalIgnoreCase) >= 0) {
                    return "Back";
                }
            }

            return "Auto";
        }

        public static FxCustomShaderDirectiveSchema GetDirectiveSchema() {
            var schema = new FxCustomShaderDirectiveSchema {
                MaxUserUniforms = MaxUserUniforms
            };
            schema.SupportedUniformTypes.AddRange(ValidUniformTypes);
            schema.SupportedBlendFactorNames.AddRange(ValidBlendFactors);

            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Include",
                Syntax = "// @Include <File>.hlsl",
                DefaultValue = "(none)",
                Description = "Inlines a local .hlsl helper file from the same Definitions/<FxName>/ directory with cycle and duplicate protection."
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Blend",
                Syntax = "// @Blend Auto | Additive | Alpha | AlphaBlend | Premultiply | Premultiplied | Multiply | Opaque | Custom:<Src> <Dst>",
                DefaultValue = "Auto",
                Description = "Sets blend state. With '@Blend Auto', branch at runtime with 'if (FxIsAdditiveBlend())' or 'if (FxIsMultiplyBlend())' (compile-time '#if FX_IS_ADDITIVE' is forbidden under '@Blend Auto').",
                AllowedValues = { "Auto", "Additive", "Alpha", "AlphaBlend", "Premultiply", "Premultiplied", "Multiply", "Opaque", "Custom:<Src> <Dst>" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@BlendOp",
                Syntax = "// @BlendOp Add | Sub | RevSub | Min | Max",
                DefaultValue = "Add",
                Description = "Sets the ShaderLab BlendOp state.",
                AllowedValues = { "Add", "Sub", "RevSub", "Min", "Max" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Offset",
                Syntax = "// @Offset <factor>, <units>",
                DefaultValue = "0, 0",
                Description = "Sets depth bias Offset factor and units."
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@ColorMask",
                Syntax = "// @ColorMask RGBA | RGB | R | G | B | A | 0",
                DefaultValue = "RGBA",
                Description = "Sets output channel write mask.",
                AllowedValues = { "RGBA", "RGB", "R", "G", "B", "A", "0" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@ZWrite",
                Syntax = "// @ZWrite Auto | On | Off",
                DefaultValue = "Auto",
                Description = "Auto resolves to On when @Blend Opaque, or [_ZWrite] driven by C# .ZWrite(...) / BlendModeKind.Opaque.",
                AllowedValues = { "Auto", "On", "Off" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@ZTest",
                Syntax = "// @ZTest LEqual | Less | Always | GEqual | Greater | Equal | NotEqual",
                DefaultValue = "LEqual",
                Description = "Sets depth comparison function.",
                AllowedValues = { "LEqual", "Less", "Always", "GEqual", "Greater", "Equal", "NotEqual" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Queue",
                Syntax = "// @Queue Background | Geometry | AlphaTest | Transparent | Overlay[+/-N]",
                DefaultValue = "Transparent (or Geometry when @Blend Opaque)",
                Description = "Sets render queue tag with optional +/- integer offset.",
                AllowedValues = { "Background", "Geometry", "AlphaTest", "Transparent", "Overlay" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@RenderType",
                Syntax = "// @RenderType Transparent | Opaque | TransparentCutout",
                DefaultValue = "Transparent (or Opaque when @Blend Opaque)",
                Description = "Sets SubShader RenderType tag.",
                AllowedValues = { "Transparent", "Opaque", "TransparentCutout" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Cull",
                Syntax = "// @Cull Auto | Off | Back | Front",
                DefaultValue = "Auto (_CullMode defaults to Back for Opaque and 3D Volumetric Column/Pillar/Dome/Bell snippets, Off for 2D planar Circle/Decal/Ribbon/Portal snippets)",
                Description = "Auto binds [_CullMode] from C# .TwoSided(...). Use explicit // @Cull Back on 3D volumetric Additive meshes (columns, pillars, domes, bells) to avoid 2x front+back whiteout, and // @Cull Off on 2D planar circles, decals, ribbons, and portals.",
                AllowedValues = { "Auto", "Off", "Back", "Front" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@AlphaMode",
                Syntax = "// @AlphaMode Auto | Manual",
                DefaultValue = "Auto",
                Description = "Auto multiplies customOut.a by effectiveAlpha (_Alpha/instColor.a) and flags redundant _Alpha usage.",
                AllowedValues = { "Auto", "Manual" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@RequireDepth",
                Syntax = "// @RequireDepth On | Off",
                DefaultValue = "Off",
                Description = "Includes URP DeclareDepthTexture.hlsl and enables FxSoftDepthFade / FxSampleSceneDepthRaw / FxSampleSceneEyeDepth.",
                AllowedValues = { "On", "Off" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@RequireOpaque",
                Syntax = "// @RequireOpaque On | Off",
                DefaultValue = "Off",
                Description = "Includes URP DeclareOpaqueTexture.hlsl and enables FxSampleSceneColor for screen distortion/refraction.",
                AllowedValues = { "On", "Off" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@DarkCoreContrast",
                Syntax = "// @DarkCoreContrast Auto | Off",
                DefaultValue = "Auto",
                Description = "Auto applies dark edge contrast on non-additive, non-multiply shaders; Off disables template dark-core darkening.",
                AllowedValues = { "Auto", "Off" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@VertexColor",
                Syntax = "// @VertexColor Auto | Manual | Off",
                DefaultValue = "Auto",
                Description = "Auto multiplies customOut/albedo by input.color; Manual or Off leaves input.color/vertexColor untouched for shader logic.",
                AllowedValues = { "Auto", "Manual", "Off" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Lighting",
                Syntax = "// @Lighting Unlit | Lit",
                DefaultValue = "Unlit",
                Description = "Unlit uses the lightweight custom unlit template. Lit uses the URP 17 Forward+ PBR template with real shadows, DepthOnly, DepthNormals (SSAO), and LOD 100 Overdraw via Shader-scope HLSLINCLUDE. When Lit, Blend defaults to Opaque, ZWrite to On, Cull to Back, Queue to Geometry, and RenderType to Opaque unless explicitly overridden.",
                AllowedValues = { "Unlit", "Lit" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@FlatShading",
                Syntax = "// @FlatShading Off | On",
                DefaultValue = "Off",
                Description = "When On, defines FX_FLAT_SHADING 1 and computes geometric face normals via screen-space derivatives in a platform-invariant way.",
                AllowedValues = { "Off", "On" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@SurfaceMode",
                Syntax = "// @SurfaceMode Color | PBR",
                DefaultValue = "Color",
                Description = "Color calls 'half4 EvaluateCustomFx(FxFragInput i)'. PBR (requires '@Lighting Lit') calls 'void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s)'.",
                AllowedValues = { "Color", "PBR" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Shader",
                Syntax = "// @Shader <SnippetName>",
                DefaultValue = "(bundle only)",
                Description = "Inside a multi-shader '*.fxshaders.hlsl' bundle within Definitions/<FxClassName>/, starts a virtual shader generating Generated/<FxClassName>_<SnippetName>.shader. Inherits prelude helpers, @Include, and @Uniform declarations."
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@SharedCommon",
                Syntax = "// @SharedCommon",
                DefaultValue = "(bundle only)",
                Description = "Optional marker comment header for the shared prelude section at the top of a '*.fxshaders.hlsl' bundle before the first '// @Shader <Name>'."
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@FloorClip",
                Syntax = "// @FloorClip Auto | Hard | Soft | Soft:<fadeMeters>",
                DefaultValue = "Auto",
                Description = "Auto | Hard | Soft | Soft:<fadeMeters> (0.01..4.0, default _FloorFadeHeight = 0.25).",
                AllowedValues = { "Auto", "Hard", "Soft", "Soft:<fadeMeters>" }
            });
            schema.Directives.Add(new FxDirectiveDescriptor {
                Name = "@Uniform",
                Syntax = "// @Uniform float|float2|float3|float4|color|int <Name> [= <default>]",
                DefaultValue = "(none)",
                Description = $"Declares a material property and SRP-Batcher-aligned CBUFFER uniform (max {MaxUserUniforms} per shader; float2/float3 backed by float4 with typed macros; name matches ^[A-Za-z][A-Za-z0-9_]{{0,31}}$)."
            });

            schema.FragInputFields.AddRange(new[] {
                "float3 positionOS",
                "float3 positionWS",
                "float4 positionCS",
                "float2 screenUV",
                "float3 normalOS",
                "float3 normalWS",
                "float3 tangentWS",
                "float2 uv (TEXCOORD0: quad corner [-0.5..+0.5] on GpuPointField)",
                "float4 uv2 (TEXCOORD1: Particle x=AgePercent, yz=StableRandomXY, w=Speed; GpuPointField xyz=InitialVelocity, w=Speed)",
                "float4 uv3 (TEXCOORD2: GpuPointField x=Scale, y=Lifetime, z=RandomSeed01, w=TierId)",
                "half4 vertexColor",
                "half4 instColor",
                "half4 instData",
                "bool isFrontFace (SV_IsFrontFace)",
                "float3 viewDir",
                "float fxTime",
                "float progress",
                "float4 custom0",
                "float4 custom1"
            });

            schema.VertInputFields.AddRange(new[] {
                "float3 positionOS",
                "float3 positionWS",
                "float3 normalOS",
                "float3 normalWS",
                "float4 tangentOS",
                "float3 tangentWS",
                "float2 uv (TEXCOORD0: quad corner [-0.5..+0.5] on GpuPointField)",
                "float4 uv2 (TEXCOORD1: GpuPointField xyz=InitialVelocity, w=Speed)",
                "float4 uv3 (TEXCOORD2: GpuPointField x=Scale, y=Lifetime, z=RandomSeed01, w=TierId)",
                "half4 vertexColor",
                "half4 instColor",
                "half4 instData",
                "float fxTime",
                "float progress",
                "float4 custom0",
                "float4 custom1"
            });

            schema.HelperFunctions.AddRange(new[] {
                "float3 FxSanitizeRgb(float3 rgb)",
                "float FxSafePow(float b, float e)",
                "half FxSafePow(half b, half e)",
                "float3 FxSafeNormalize(float3 v, float3 fallback)",
                "float2 FxSafeNormalize(float2 v, float2 fallback)",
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
                "float FxSdHexagram(float2 p, float r) // r = outer tip radius",
                "float FxSdRegularPolygon(float2 p, float r, float n)",
                "float2 FxDissolveEdge(float noiseVal, float dissolve01, float width) // returns (alphaMask, hotEdgeMask)",
                "float3 FxExpandBillboardClamped(float3 worldPos, float2 quadCornerUV, float worldSize, float minScreenFrac, float maxScreenFrac)"
            });

            schema.DepthHelperFunctions.AddRange(new[] {
                "float FxSampleSceneDepthRaw(float2 screenUV)",
                "float FxSampleSceneEyeDepth(float2 screenUV)",
                "half FxSoftDepthFade(float2 screenUV, float4 positionCS, float fadeDistance)"
            });

            schema.OpaqueHelperFunctions.Add("half3 FxSampleSceneColor(float2 screenUV)");
            return schema;
        }

        public static void ValidateIncludeSource(
            string hlslIncludeSource,
            string sourceLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages = null) {
            if (outErrors == null) {
                throw new FxStudioBuildException("outErrors list cannot be null.");
            }

            if (string.IsNullOrWhiteSpace(hlslIncludeSource)) {
                AddCompileError(sourceLabel, 1, $"Included HLSL helper '{sourceLabel}' is empty.", outErrors, outStructuredMessages);
                return;
            }

            ValidateSourcePatterns(hlslIncludeSource, sourceLabel, outErrors, outStructuredMessages);

            string norm = NormalizeLineEndings(hlslIncludeSource);
            string[] lines = norm.Split('\n');
            for (int i = 0; i < lines.Length; i++) {
                Match m = DirectiveLineRegex.Match(lines[i]);
                if (!m.Success) {
                    continue;
                }

                string key = m.Groups[1].Value.Trim();
                if (SnippetOnlyDirectiveKeys.Contains(key)) {
                    AddCompileError(
                        sourceLabel,
                        i + 1,
                        $"Shader state directive '@{key}' must be declared in the .fxshader.hlsl snippet rather than included .hlsl files.",
                        outErrors,
                        outStructuredMessages);
                }
            }
        }

        public static void ValidateSnippetSource(
            string hlslSnippet,
            string sourceLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages = null) {
            ValidateSnippetSourceWithIncludes(
                hlslSnippet,
                sourceLabel,
                outErrors,
                outStructuredMessages,
                outExpandedIncludeFullPaths: null);
        }

        internal static void ValidateSnippetSourceWithIncludes(
            string hlslSnippet,
            string sourceLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages,
            HashSet<string> outExpandedIncludeFullPaths,
            List<string> outWarnings = null) {
            if (outErrors == null) {
                throw new FxStudioBuildException("outErrors list cannot be null.");
            }

            if (string.IsNullOrWhiteSpace(hlslSnippet)) {
                string emptyMsg = $"Custom shader snippet '{sourceLabel}' is empty.";
                outErrors.Add(emptyMsg);
                outStructuredMessages?.Add(new FxShaderCompileMessage {
                    Severity = "Error",
                    Line = 1,
                    SnippetLine = 1,
                    Message = emptyMsg,
                    Details = sourceLabel ?? string.Empty
                });
                return;
            }

            ExpandIncludes(
                hlslSnippet,
                sourceLabel,
                out List<string> expandedLines,
                out List<SourceLineOrigin> lineOrigins,
                outErrors,
                outStructuredMessages);

            if (outExpandedIncludeFullPaths != null) {
                CollectUniqueIncludeFullPaths(lineOrigins, sourceLabel, outExpandedIncludeFullPaths);
            }

            string expandedSource = string.Join("\n", expandedLines);
            ValidateExpandedSourceInternal(
                expandedLines,
                lineOrigins,
                expandedSource,
                sourceLabel,
                outErrors,
                outStructuredMessages,
                out _,
                outWarnings: outWarnings);
        }

        internal static void ValidateBundleSectionWithIncludes(
            ShaderBundleSection section,
            string bundlePath,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages,
            HashSet<string> outExpandedIncludeFullPaths,
            List<string> outWarnings = null) {
            if (outErrors == null) {
                throw new FxStudioBuildException("outErrors list cannot be null.");
            }

            if (section == null || section.Lines == null || section.Lines.Count == 0) {
                string emptyMsg = $"Custom shader bundle section '{bundlePath}' is empty.";
                outErrors.Add(emptyMsg);
                outStructuredMessages?.Add(new FxShaderCompileMessage {
                    Severity = "Error",
                    Line = 1,
                    SnippetLine = 1,
                    Message = emptyMsg,
                    Details = bundlePath ?? string.Empty
                });
                return;
            }

            ExpandIncludesFromLines(
                section.Lines,
                bundlePath,
                out List<string> expandedLines,
                out List<SourceLineOrigin> lineOrigins,
                outErrors,
                outStructuredMessages);

            if (outExpandedIncludeFullPaths != null) {
                CollectUniqueIncludeFullPaths(lineOrigins, bundlePath, outExpandedIncludeFullPaths);
            }

            string expandedSource = string.Join("\n", expandedLines);
            int preludeEndLine = section.FirstSectionHeaderLine > 0 ? section.FirstSectionHeaderLine - 1 : 0;
            ValidateExpandedSourceInternal(
                expandedLines,
                lineOrigins,
                expandedSource,
                bundlePath,
                outErrors,
                outStructuredMessages,
                out _,
                outWarnings: outWarnings,
                snippetNameOverride: section.SnippetName,
                bundlePreludeEndLine: preludeEndLine);
        }

        internal static FxInspectedSnippetMetadata InspectSnippetMetadata(
            string fxClassName,
            string snippetAssetPath) {
            return InspectSnippetMetadata(fxClassName, snippetAssetPath, snippetNameOverride: null);
        }

        internal static FxInspectedSnippetMetadata InspectSnippetMetadata(
            string fxClassName,
            string snippetAssetPath,
            string snippetNameOverride) {
            string normAssetPath = (snippetAssetPath ?? string.Empty).Replace('\\', '/');
            string fileName = Path.GetFileName(normAssetPath);
            bool isBundleFile = IsBundleSourcePath(normAssetPath);
            string snippetName;
            if (!string.IsNullOrWhiteSpace(snippetNameOverride)) {
                snippetName = snippetNameOverride.Trim();
            } else if (fileName.EndsWith(SnippetExtension, StringComparison.OrdinalIgnoreCase)) {
                snippetName = fileName.Substring(0, fileName.Length - SnippetExtension.Length);
            } else if (fileName.EndsWith(BundleExtension, StringComparison.OrdinalIgnoreCase)) {
                snippetName = fileName.Substring(0, fileName.Length - BundleExtension.Length);
            } else {
                snippetName = Path.GetFileNameWithoutExtension(normAssetPath);
            }

            string folderName = (fxClassName ?? string.Empty).Trim();
            string cacheKey = $"{folderName}|{normAssetPath}|{snippetName}";
            double now = EditorApplication.timeSinceStartup;
            if (s_inspectedMetadataCache.TryGetValue(cacheKey, out CachedInspectedMetadataEntry cachedEntry) &&
                IsCachedMetadataFresh(cachedEntry, now)) {
                return cachedEntry.Metadata;
            }

            string customShaderId = string.IsNullOrEmpty(folderName) ? snippetName : $"{folderName}/{snippetName}";
            string shaderName = $"{CustomShaderRegistry.CustomShaderPrefix}{customShaderId}";
            string generatedShaderPath = string.IsNullOrEmpty(folderName)
                ? string.Empty
                : GetGeneratedShaderAssetPath(folderName, snippetName);

            var inspected = new FxInspectedSnippetMetadata {
                CustomShaderId = customShaderId,
                ShaderName = shaderName,
                SnippetAssetPath = normAssetPath,
                GeneratedShaderAssetPath = generatedShaderPath,
                Blend = "Auto",
                BlendOp = "Add",
                Offset = "0, 0",
                ColorMask = "RGBA",
                ZWrite = "Auto",
                ZTest = "LEqual",
                Queue = "Transparent",
                RenderType = "Transparent",
                Cull = "Auto",
                AlphaMode = "Auto",
                Lighting = "Unlit",
                FlatShading = "Off",
                SurfaceMode = "Color",
                DarkCoreContrast = "Auto",
                VertexColor = "Auto",
                FloorClip = "Auto"
            };

            string fullSnippetPath = Path.GetFullPath(normAssetPath);
            if (!File.Exists(fullSnippetPath)) {
                inspected.Errors.Add($"Snippet file not found: '{normAssetPath}'.");
                return inspected;
            }

            string rawSource = File.ReadAllText(fullSnippetPath);
            if (string.IsNullOrWhiteSpace(rawSource)) {
                inspected.Errors.Add($"Custom shader snippet '{normAssetPath}' is empty.");
                return inspected;
            }

            List<string> expandedLines;
            List<SourceLineOrigin> lineOrigins;
            int preludeEndLine = 0;
            if (isBundleFile) {
                List<ShaderBundleSection> sections = ParseShaderSections(
                    rawSource,
                    normAssetPath,
                    inspected.Errors,
                    inspected.Messages);
                ShaderBundleSection targetSection = FindBundleSection(sections, snippetName);
                if (targetSection == null) {
                    if (inspected.Errors.Count == 0) {
                        inspected.Errors.Add($"Shader section '// @Shader {snippetName}' was not found in bundle '{normAssetPath}'.");
                    }

                    return inspected;
                }

                preludeEndLine = targetSection.FirstSectionHeaderLine > 0 ? targetSection.FirstSectionHeaderLine - 1 : 0;
                ExpandIncludesFromLines(
                    targetSection.Lines,
                    normAssetPath,
                    out expandedLines,
                    out lineOrigins,
                    inspected.Errors,
                    inspected.Messages);
            } else {
                ExpandIncludes(
                    rawSource,
                    normAssetPath,
                    out expandedLines,
                    out lineOrigins,
                    inspected.Errors,
                    inspected.Messages);
            }

            string expandedSource = string.Join("\n", expandedLines);
            inspected.ExpandedSource = NormalizeLineEndings(expandedSource);

            var seenIncludes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lineOrigins.Count; i++) {
                string srcPath = (lineOrigins[i].SourcePath ?? string.Empty).Replace('\\', '/');
                if (string.IsNullOrEmpty(srcPath) ||
                    string.Equals(srcPath, normAssetPath, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                if (seenIncludes.Add(srcPath)) {
                    inspected.IncludeAssetPaths.Add(srcPath);
                    inspected.IncludeFullPaths.Add(Path.GetFullPath(srcPath));
                }
            }

            SnippetDirectives d = ValidateExpandedSourceInternal(
                expandedLines,
                lineOrigins,
                expandedSource,
                normAssetPath,
                inspected.Errors,
                inspected.Messages,
                out _,
                outWarnings: inspected.Warnings,
                snippetNameOverride: snippetName,
                bundlePreludeEndLine: preludeEndLine);

            inspected.Blend = d.Blend;
            inspected.BlendOp = d.BlendOp;
            inspected.Offset = string.Format(
                CultureInfo.InvariantCulture,
                "{0}, {1}",
                FormatShaderFloat(d.OffsetFactor),
                FormatShaderFloat(d.OffsetUnits));
            inspected.ColorMask = d.ColorMask;
            inspected.ZWrite = d.ZWrite;
            inspected.ZTest = d.ZTest;
            inspected.Queue = d.Queue;
            inspected.RenderType = d.RenderType;
            inspected.Cull = d.Cull;
            inspected.AlphaMode = d.AlphaMode;
            inspected.Lighting = d.Lighting;
            inspected.FlatShading = d.FlatShading;
            inspected.SurfaceMode = d.SurfaceMode;
            inspected.RequireDepth = d.RequireDepth;
            inspected.RequireOpaque = d.RequireOpaque;
            inspected.DarkCoreContrast = d.DarkCoreContrast;
            inspected.VertexColor = d.VertexColor;
            bool effectiveSoftFloor = d.ResolveEffectiveSoftFloorClip(snippetName);
            inspected.FloorClip = effectiveSoftFloor
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1}", d.FloorClipMode, FormatShaderFloat(d.FloorFadeHeight))
                : d.FloorClipMode;
            inspected.SoftFloorClip = effectiveSoftFloor;
            inspected.FloorClipFadeMeters = effectiveSoftFloor ? d.FloorFadeHeight : 0f;

            if (d.Uniforms != null) {
                for (int u = 0; u < d.Uniforms.Count; u++) {
                    UniformDecl ud = d.Uniforms[u];
                    inspected.Uniforms.Add(new FxInspectedUniform {
                        Type = ud.Type,
                        Name = ud.Name,
                        DefaultValue = FormatUniformDefault(in ud)
                    });
                }
            }

            inspected.IsValid = inspected.Errors.Count == 0;
            var includeTicks = new List<(string FullPath, long WriteTicks)>(inspected.IncludeFullPaths.Count);
            for (int i = 0; i < inspected.IncludeFullPaths.Count; i++) {
                string incFull = inspected.IncludeFullPaths[i];
                long incTicks = File.Exists(incFull) ? File.GetLastWriteTimeUtc(incFull).Ticks : 0L;
                includeTicks.Add((incFull, incTicks));
            }

            s_inspectedMetadataCache[cacheKey] = new CachedInspectedMetadataEntry {
                Metadata = inspected,
                FullSourcePath = fullSnippetPath,
                SourceWriteTicks = File.GetLastWriteTimeUtc(fullSnippetPath).Ticks,
                IncludeTicks = includeTicks,
                VerifiedAtEditorTime = now
            };
            return inspected;
        }

        internal static FxInspectedSnippetMetadata TryInspectTrackSnippet(string ownerTypeName, string customShaderName) {
            if (!TryResolveSnippetAssetPath(ownerTypeName, customShaderName, out string fxFolder, out string snippetAssetPath)) {
                return null;
            }

            string snippetNameOverride = null;
            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                string resolvedKey = CustomShaderRegistry.ResolveShaderKey(ownerTypeName ?? string.Empty, customShaderName);
                int slashIdx = resolvedKey.IndexOf('/');
                snippetNameOverride = slashIdx >= 0 && slashIdx + 1 < resolvedKey.Length
                    ? resolvedKey.Substring(slashIdx + 1)
                    : resolvedKey;
            }

            return InspectSnippetMetadata(fxFolder, snippetAssetPath, snippetNameOverride);
        }

        internal static bool DoesSnippetRequireOpaque(string ownerTypeName, string customShaderName) {
            FxInspectedSnippetMetadata meta = TryInspectTrackSnippet(ownerTypeName, customShaderName);
            return meta != null && meta.RequireOpaque;
        }

        internal static bool TryResolveSnippetSoftFloorClip(
            string ownerTypeName,
            string customShaderName,
            out float fadeMeters) {
            fadeMeters = 0f;
            FxInspectedSnippetMetadata meta = TryInspectTrackSnippet(ownerTypeName, customShaderName);
            if (meta == null || !meta.SoftFloorClip) {
                return false;
            }

            fadeMeters = meta.FloorClipFadeMeters;
            return true;
        }

        internal static bool TryResolveSnippetFloorClipInfo(
            string ownerTypeName,
            string customShaderName,
            out bool hasGpuFloorClip,
            out bool isSoftFloorClip,
            out float fadeMeters) {
            hasGpuFloorClip = false;
            isSoftFloorClip = false;
            fadeMeters = 0f;
            FxInspectedSnippetMetadata meta = TryInspectTrackSnippet(ownerTypeName, customShaderName);
            if (meta == null) {
                return false;
            }

            hasGpuFloorClip = true;
            isSoftFloorClip = meta.SoftFloorClip;
            fadeMeters = meta.FloorClipFadeMeters;
            return true;
        }

        internal static string TryResolveSnippetBlendName(string ownerTypeName, string customShaderName) {
            FxInspectedSnippetMetadata meta = TryInspectTrackSnippet(ownerTypeName, customShaderName);
            if (meta == null || string.IsNullOrEmpty(meta.Blend) ||
                string.Equals(meta.Blend, "Auto", StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }

            return meta.Blend;
        }

        internal static bool TryResolveSnippetAssetPath(
            string ownerTypeName,
            string customShaderName,
            out string resolvedFxFolder,
            out string snippetAssetPath) {
            resolvedFxFolder = string.Empty;
            snippetAssetPath = string.Empty;

            if (string.IsNullOrWhiteSpace(customShaderName)) {
                return false;
            }

            string resolvedKey = CustomShaderRegistry.ResolveShaderKey(ownerTypeName ?? string.Empty, customShaderName);
            if (string.IsNullOrWhiteSpace(resolvedKey)) {
                return false;
            }

            string pathCacheKey = $"{(ownerTypeName ?? string.Empty).Trim()}|{resolvedKey}";
            double now = EditorApplication.timeSinceStartup;
            if (s_snippetPathCache.TryGetValue(pathCacheKey, out CachedSnippetPathEntry cachedPath)) {
                bool withinCoalesce = now >= 0.0 && (now - cachedPath.VerifiedAtEditorTime) < MetadataCacheStatCoalesceSeconds;
                if (withinCoalesce || (cachedPath.Found && !string.IsNullOrEmpty(cachedPath.SnippetAssetPath) && File.Exists(Path.GetFullPath(cachedPath.SnippetAssetPath)))) {
                    cachedPath.VerifiedAtEditorTime = now;
                    resolvedFxFolder = cachedPath.FxFolder;
                    snippetAssetPath = cachedPath.SnippetAssetPath;
                    return cachedPath.Found;
                }
            }

            int slashIdx = resolvedKey.IndexOf('/');
            string scope;
            string snippetName;
            if (slashIdx > 0 && slashIdx + 1 < resolvedKey.Length) {
                scope = resolvedKey.Substring(0, slashIdx);
                snippetName = resolvedKey.Substring(slashIdx + 1);
            } else {
                scope = ownerTypeName ?? string.Empty;
                snippetName = resolvedKey;
            }

            resolvedFxFolder = (scope ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(resolvedFxFolder) || string.IsNullOrWhiteSpace(snippetName)) {
                s_snippetPathCache[pathCacheKey] = new CachedSnippetPathEntry {
                    Found = false,
                    FxFolder = resolvedFxFolder,
                    SnippetAssetPath = string.Empty,
                    VerifiedAtEditorTime = now
                };
                return false;
            }

            string directAssetPath = $"{FxStudioPaths.DefinitionsFolder}/{resolvedFxFolder}/{snippetName}{SnippetExtension}";
            if (File.Exists(Path.GetFullPath(directAssetPath))) {
                snippetAssetPath = directAssetPath;
                s_snippetPathCache[pathCacheKey] = new CachedSnippetPathEntry {
                    Found = true,
                    FxFolder = resolvedFxFolder,
                    SnippetAssetPath = snippetAssetPath,
                    VerifiedAtEditorTime = now
                };
                return true;
            }

            string folderFull = Path.GetFullPath($"{FxStudioPaths.DefinitionsFolder}/{resolvedFxFolder}");
            if (!Directory.Exists(folderFull)) {
                s_snippetPathCache[pathCacheKey] = new CachedSnippetPathEntry {
                    Found = false,
                    FxFolder = resolvedFxFolder,
                    SnippetAssetPath = string.Empty,
                    VerifiedAtEditorTime = now
                };
                return false;
            }

            string targetFile = snippetName + SnippetExtension;
            string[] matches = Directory.GetFiles(folderFull, targetFile, SearchOption.AllDirectories);
            for (int i = 0; i < matches.Length; i++) {
                string norm = matches[i].Replace('\\', '/');
                if (norm.IndexOf($"/{GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                snippetAssetPath = ToAssetRelativePath(norm);
                s_snippetPathCache[pathCacheKey] = new CachedSnippetPathEntry {
                    Found = true,
                    FxFolder = resolvedFxFolder,
                    SnippetAssetPath = snippetAssetPath,
                    VerifiedAtEditorTime = now
                };
                return true;
            }

            string[] bundleFiles = Directory.GetFiles(folderFull, $"*{BundleExtension}", SearchOption.AllDirectories);
            Array.Sort(bundleFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < bundleFiles.Length; i++) {
                string norm = bundleFiles[i].Replace('\\', '/');
                if (norm.IndexOf($"/{GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                string bundleAssetPath = ToAssetRelativePath(norm);
                var ignoreErrors = new List<string>();
                List<ShaderBundleSection> sections = ParseShaderSections(
                    File.ReadAllText(bundleFiles[i]),
                    bundleAssetPath,
                    ignoreErrors,
                    outStructuredMessages: null);
                if (FindBundleSection(sections, snippetName) != null) {
                    snippetAssetPath = bundleAssetPath;
                    s_snippetPathCache[pathCacheKey] = new CachedSnippetPathEntry {
                        Found = true,
                        FxFolder = resolvedFxFolder,
                        SnippetAssetPath = snippetAssetPath,
                        VerifiedAtEditorTime = now
                    };
                    return true;
                }
            }

            s_snippetPathCache[pathCacheKey] = new CachedSnippetPathEntry {
                Found = false,
                FxFolder = resolvedFxFolder,
                SnippetAssetPath = string.Empty,
                VerifiedAtEditorTime = now
            };
            return false;
        }

        private static string FormatUniformDefault(in UniformDecl u) {
            if (string.Equals(u.Type, "float", StringComparison.Ordinal)) {
                return FormatShaderFloat(u.X);
            }

            if (string.Equals(u.Type, "int", StringComparison.Ordinal)) {
                return u.IntVal.ToString(CultureInfo.InvariantCulture);
            }

            if (string.Equals(u.Type, "float2", StringComparison.Ordinal)) {
                return $"({FormatShaderFloat(u.X)}, {FormatShaderFloat(u.Y)})";
            }

            if (string.Equals(u.Type, "float3", StringComparison.Ordinal)) {
                return $"({FormatShaderFloat(u.X)}, {FormatShaderFloat(u.Y)}, {FormatShaderFloat(u.Z)})";
            }

            return $"({FormatShaderFloat(u.X)}, {FormatShaderFloat(u.Y)}, {FormatShaderFloat(u.Z)}, {FormatShaderFloat(u.W)})";
        }

        private static void CollectUniqueIncludeFullPaths(
            List<SourceLineOrigin> origins,
            string mainLabel,
            HashSet<string> outFullPaths) {
            if (origins == null || outFullPaths == null) {
                return;
            }

            string mainNorm = (mainLabel ?? string.Empty).Replace('\\', '/');
            for (int i = 0; i < origins.Count; i++) {
                string srcPath = (origins[i].SourcePath ?? string.Empty).Replace('\\', '/');
                if (string.IsNullOrEmpty(srcPath) ||
                    string.Equals(srcPath, mainNorm, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(srcPath, "<in-memory>", StringComparison.Ordinal)) {
                    continue;
                }

                outFullPaths.Add(Path.GetFullPath(srcPath));
            }
        }

        private static int ResolveMainSnippetAnchorLine(
            List<SourceLineOrigin> lineOrigins,
            string mainSnippetLabel,
            int bundlePreludeEndLine) {
            if (lineOrigins != null) {
                for (int i = 0; i < lineOrigins.Count; i++) {
                    SourceLineOrigin origin = lineOrigins[i];
                    if (string.Equals(origin.SourcePath, mainSnippetLabel, StringComparison.OrdinalIgnoreCase) &&
                        origin.SourceLine > bundlePreludeEndLine) {
                        return origin.SourceLine;
                    }
                }

                for (int i = 0; i < lineOrigins.Count; i++) {
                    SourceLineOrigin origin = lineOrigins[i];
                    if (string.Equals(origin.SourcePath, mainSnippetLabel, StringComparison.OrdinalIgnoreCase)) {
                        return origin.SourceLine;
                    }
                }
            }

            return 1;
        }

        private static SnippetDirectives ValidateExpandedSourceInternal(
            List<string> expandedLines,
            List<SourceLineOrigin> lineOrigins,
            string expandedSource,
            string mainSnippetLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages,
            out string strippedExpanded,
            List<string> outWarnings = null,
            string snippetNameOverride = null,
            int bundlePreludeEndLine = 0) {
            SnippetDirectives directives = ParseDirectives(
                expandedLines,
                lineOrigins,
                mainSnippetLabel,
                outErrors,
                outStructuredMessages);

            strippedExpanded = StripCommentsAndStringsPreservingLines(expandedSource);

            var validatedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lineOrigins.Count; i++) {
                string srcPath = lineOrigins[i].SourcePath ?? string.Empty;
                if (string.Equals(srcPath, mainSnippetLabel, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                if (validatedFiles.Add(srcPath) && File.Exists(srcPath)) {
                    ValidateIncludeSource(File.ReadAllText(srcPath), srcPath, outErrors, outStructuredMessages);
                }
            }

            ValidateSourcePatterns(
                ExtractMainSnippetOnlyStripped(strippedExpanded, lineOrigins, mainSnippetLabel),
                mainSnippetLabel,
                outErrors,
                outStructuredMessages,
                alreadyStripped: true);

            int anchorLine = ResolveMainSnippetAnchorLine(lineOrigins, mainSnippetLabel, bundlePreludeEndLine);

            if (directives.IsSurfacePbr) {
                if (!directives.IsLit) {
                    string pbrSrc = !string.IsNullOrEmpty(directives.SurfaceModeSourcePath)
                        ? directives.SurfaceModeSourcePath
                        : mainSnippetLabel;
                    int pbrLine = directives.SurfaceModeLine > 0 ? directives.SurfaceModeLine : anchorLine;
                    AddCompileError(
                        pbrSrc,
                        pbrLine,
                        "Directive '@SurfaceMode PBR' requires '// @Lighting Lit'. Fix: add '// @Lighting Lit' or set '// @SurfaceMode Color'.",
                        outErrors,
                        outStructuredMessages);
                }

                if (!EvaluateFragPbrRegex.IsMatch(strippedExpanded)) {
                    AddCompileError(
                        mainSnippetLabel,
                        anchorLine,
                        "Snippet with '@SurfaceMode PBR' must implement 'void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s)'.",
                        outErrors,
                        outStructuredMessages);
                }
            } else {
                Match strayPbrMatch = EvaluateFragPbrAnyRegex.Match(strippedExpanded);
                if (strayPbrMatch.Success) {
                    int expandedLineNum = ComputeLineNumber(strippedExpanded, strayPbrMatch.Index);
                    ResolveOriginLine(lineOrigins, expandedLineNum, mainSnippetLabel, out string errFile, out int errLine);
                    AddCompileError(
                        errFile,
                        errLine,
                        "Function 'EvaluateCustomFxPbr' is only valid under '// @Lighting Lit' and '// @SurfaceMode PBR'. Fix: add both directives or replace with 'half4 EvaluateCustomFx(FxFragInput i)'.",
                        outErrors,
                        outStructuredMessages,
                        "FX_LINT_PBR_MODE_MISMATCH");
                }

                if (!EvaluateFragV2Regex.IsMatch(strippedExpanded)) {
                    AddCompileError(
                        mainSnippetLabel,
                        anchorLine,
                        "Snippet must implement 'half4 EvaluateCustomFx(FxFragInput i)'.",
                        outErrors,
                        outStructuredMessages);
                }
            }

            Match vertAnyMatch = EvaluateVertAnyRegex.Match(strippedExpanded);
            if (vertAnyMatch.Success && !EvaluateVertV2Regex.IsMatch(strippedExpanded)) {
                int expandedLineNum = ComputeLineNumber(strippedExpanded, vertAnyMatch.Index);
                ResolveOriginLine(lineOrigins, expandedLineNum, mainSnippetLabel, out string errFile, out int errLine);
                AddCompileError(
                    errFile,
                    errLine,
                    "Vertex entrypoint must use the V2 signature: 'void EvaluateCustomFxVert(inout FxVertInput v)'.",
                    outErrors,
                    outStructuredMessages);
            }

            if (directives.IsBlendAuto) {
                Match additivePreprocMatch = PreprocessorFxIsAdditiveRegex.Match(strippedExpanded);
                if (additivePreprocMatch.Success) {
                    int expandedLineNum = ComputeLineNumber(strippedExpanded, additivePreprocMatch.Index);
                    ResolveOriginLine(lineOrigins, expandedLineNum, mainSnippetLabel, out string errFile, out int errLine);
                    string autoBlendErr =
                        "Snippet branches on compile-time preprocessor '#if FX_IS_ADDITIVE' while using '// @Blend Auto'. " +
                        "Under '@Blend Auto', FX_IS_ADDITIVE is always 0 at compile time and strips the Additive branch. " +
                        "Use runtime-safe 'if (FxIsAdditiveBlend())' instead, OR split into explicit '// @Blend Additive' and '// @Blend AlphaBlend' snippets.";
                    AddCompileError(errFile, errLine, autoBlendErr, outErrors, outStructuredMessages, "FX_SHADER_AUTO_BLEND_PREPROCESSOR");
                }
            }

            if (!string.Equals(directives.AlphaMode, "Manual", StringComparison.OrdinalIgnoreCase)) {
                Match alphaMatch = AlphaReferenceRegex.Match(strippedExpanded);
                if (alphaMatch.Success) {
                    int expandedLineNum = ComputeLineNumber(strippedExpanded, alphaMatch.Index);
                    ResolveOriginLine(lineOrigins, expandedLineNum, mainSnippetLabel, out string errFile, out int errLine);
                    string alphaMsg =
                        "Snippet references '_Alpha' while using default '@AlphaMode Auto'. " +
                        "The template already multiplies customOut.a by effectiveAlpha (_Alpha / instColor.a), causing _Alpha^2 double-attenuation. " +
                        "Remove '_Alpha' from EvaluateCustomFx, OR add '// @AlphaMode Manual' at the top of the snippet to manage _Alpha manually.";
                    AddCompileError(errFile, errLine, alphaMsg, outErrors, outStructuredMessages, "_Alpha");
                }
            }

            string effectiveSnippetName = !string.IsNullOrWhiteSpace(snippetNameOverride)
                ? snippetNameOverride
                : mainSnippetLabel;
            RunPreCompileLinter(
                strippedExpanded,
                lineOrigins,
                mainSnippetLabel,
                effectiveSnippetName,
                in directives,
                bundlePreludeEndLine,
                anchorLine,
                outErrors,
                outWarnings,
                outStructuredMessages);

            return directives;
        }

        private static void RunPreCompileLinter(
            string strippedExpanded,
            List<SourceLineOrigin> lineOrigins,
            string mainSnippetLabel,
            string effectiveSnippetName,
            in SnippetDirectives directives,
            int bundlePreludeEndLine,
            int anchorLine,
            List<string> outErrors,
            List<string> outWarnings,
            List<FxShaderCompileMessage> outStructuredMessages) {
            if (!directives.RequireDepth) {
                Match depthMatch = DepthHelperCallRegex.Match(strippedExpanded);
                if (depthMatch.Success) {
                    int expLine = ComputeLineNumber(strippedExpanded, depthMatch.Index);
                    ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                    AddCompileError(
                        errFile,
                        errLine,
                        $"Calling '{depthMatch.Groups[1].Value}(...)' requires '// @RequireDepth On'. Fix: add '// @RequireDepth On' at the top of the snippet.",
                        outErrors,
                        outStructuredMessages,
                        "FX_LINT_REQUIRE_DEPTH");
                }
            }

            if (!directives.RequireOpaque) {
                Match opaqueMatch = OpaqueHelperCallRegex.Match(strippedExpanded);
                if (opaqueMatch.Success) {
                    int expLine = ComputeLineNumber(strippedExpanded, opaqueMatch.Index);
                    ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                    AddCompileError(
                        errFile,
                        errLine,
                        $"Calling '{opaqueMatch.Groups[1].Value}(...)' requires '// @RequireOpaque On'. Fix: add '// @RequireOpaque On' at the top of the snippet.",
                        outErrors,
                        outStructuredMessages,
                        "FX_LINT_REQUIRE_OPAQUE");
                }
            }

            if (!directives.IsLit) {
                Match litMatch = LitBuiltinRefRegex.Match(strippedExpanded);
                if (litMatch.Success) {
                    int expLine = ComputeLineNumber(strippedExpanded, litMatch.Index);
                    ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                    AddCompileError(
                        errFile,
                        errLine,
                        $"Built-in Lit uniform '{litMatch.Groups[1].Value}' is unavailable under '// @Lighting Unlit'. Fix: add '// @Lighting Lit' or remove this reference.",
                        outErrors,
                        outStructuredMessages,
                        "FX_LINT_LIT_UNIFORM_IN_UNLIT");
                }
            }

            if (directives.Uniforms != null) {
                for (int u = 0; u < directives.Uniforms.Count; u++) {
                    UniformDecl ud = directives.Uniforms[u];
                    bool isLocalSnippetDecl = string.Equals(ud.SourcePath, mainSnippetLabel, StringComparison.OrdinalIgnoreCase) &&
                                              ud.SourceLine > bundlePreludeEndLine;
                    if (!isLocalSnippetDecl) {
                        continue;
                    }

                    if (!Regex.IsMatch(strippedExpanded, $@"\b{Regex.Escape(ud.Name)}\b", RegexOptions.CultureInvariant)) {
                        AddCompileWarning(
                            ud.SourcePath,
                            ud.SourceLine,
                            $"@Uniform '{ud.Name}' is declared but never referenced in the shader body. Fix: use '{ud.Name}' or remove the unused directive.",
                            outWarnings,
                            outStructuredMessages,
                            "FX_LINT_UNUSED_UNIFORM");
                    }
                }
            }

            if (string.Equals(directives.VertexColor, "Auto", StringComparison.OrdinalIgnoreCase)) {
                string fragOnly = MaskOutEvaluateVertBody(strippedExpanded);
                Match vcMatch = VertexColorMemberReadRegex.Match(fragOnly);
                if (vcMatch.Success) {
                    int expLine = ComputeLineNumber(fragOnly, vcMatch.Index);
                    ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string warnFile, out int warnLine);
                    AddCompileWarning(
                        warnFile,
                        warnLine,
                        $"Reading '{vcMatch.Groups[1].Value}' under '// @VertexColor Auto' can double-multiply vertex color. Fix: add '// @VertexColor Manual' (or '// @VertexColor Off') if the shader handles vertexColor manually.",
                        outWarnings,
                        outStructuredMessages,
                        "FX_LINT_VERTEX_COLOR_DOUBLE");
                }
            }

            MatchCollection atanMatches = GlslAtanCallRegex.Matches(strippedExpanded);
            for (int i = 0; i < atanMatches.Count; i++) {
                Match m = atanMatches[i];
                int openParen = m.Index + m.Length - 1;
                if (CountTopLevelArgs(strippedExpanded, openParen, out _) == 2) {
                    int expLine = ComputeLineNumber(strippedExpanded, m.Index);
                    ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                    AddCompileError(
                        errFile,
                        errLine,
                        "GLSL 'atan(y, x)' is invalid in HLSL. Fix: replace with 'atan2(y, x)'.",
                        outErrors,
                        outStructuredMessages,
                        "FX_LINT_GLSL_ATAN");
                }
            }

            Match matMatch = GlslMatTypeRegex.Match(strippedExpanded);
            if (matMatch.Success) {
                string matTok = matMatch.Groups[1].Value;
                string hlslMat = matTok == "mat2" ? "float2x2" : (matTok == "mat3" ? "float3x3" : "float4x4");
                int expLine = ComputeLineNumber(strippedExpanded, matMatch.Index);
                ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                AddCompileError(
                    errFile,
                    errLine,
                    $"GLSL type '{matTok}' is invalid in HLSL. Fix: replace with '{hlslMat}'.",
                    outErrors,
                    outStructuredMessages,
                    "FX_LINT_GLSL_MAT");
            }

            Match derivMatch = GlslDerivCallRegex.Match(strippedExpanded);
            if (derivMatch.Success) {
                string glslDeriv = derivMatch.Groups[1].Value;
                string hlslDeriv = glslDeriv == "dFdx" ? "ddx" : "ddy";
                int expLine = ComputeLineNumber(strippedExpanded, derivMatch.Index);
                ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                AddCompileError(
                    errFile,
                    errLine,
                    $"GLSL intrinsic '{glslDeriv}' is invalid in HLSL. Fix: replace with '{hlslDeriv}'.",
                    outErrors,
                    outStructuredMessages,
                    "FX_LINT_GLSL_DERIV");
            }

            Match texMatch = GlslTextureCallRegex.Match(strippedExpanded);
            if (texMatch.Success) {
                int expLine = ComputeLineNumber(strippedExpanded, texMatch.Index);
                ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                AddCompileError(
                    errFile,
                    errLine,
                    "GLSL 'texture(tex, uv)' is invalid in HLSL. Fix: replace with 'SAMPLE_TEXTURE2D(tex, sampler_tex, uv)'.",
                    outErrors,
                    outStructuredMessages,
                    "FX_LINT_GLSL_TEXTURE");
            }

            MatchCollection ctorMatches = VectorCtorRegex.Matches(strippedExpanded);
            for (int i = 0; i < ctorMatches.Count; i++) {
                Match m = ctorMatches[i];
                int openParen = m.Index + m.Length - 1;
                int argCount = CountTopLevelArgs(strippedExpanded, openParen, out string firstArg);
                if (argCount == 1 && !string.IsNullOrEmpty(firstArg)) {
                    string trimmed = firstArg.Trim();
                    if (NumericScalarLiteralRegex.IsMatch(trimmed) || ScalarCallCtorArgRegex.IsMatch(trimmed)) {
                        string vecType = m.Groups[1].Value;
                        int expLine = ComputeLineNumber(strippedExpanded, m.Index);
                        ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string errFile, out int errLine);
                        AddCompileError(
                            errFile,
                            errLine,
                            $"GLSL single-argument constructor '{vecType}({trimmed})' is invalid in HLSL. Fix: use '({vecType})({trimmed})' or explicit component arguments.",
                            outErrors,
                            outStructuredMessages,
                            "FX_LINT_GLSL_SCALAR_CTOR");
                    }
                }
            }

            MatchCollection powMatches = PowCallRegex.Matches(strippedExpanded);
            for (int i = 0; i < powMatches.Count; i++) {
                Match m = powMatches[i];
                int openParen = m.Index + m.Length - 1;
                int argCount = CountTopLevelArgs(strippedExpanded, openParen, out string firstArg);
                if (argCount >= 1 && !string.IsNullOrEmpty(firstArg)) {
                    string trimmed = firstArg.Trim();
                    bool isPositiveLiteral = NumericScalarLiteralRegex.IsMatch(trimmed) &&
                                             float.TryParse(
                                                 trimmed.TrimEnd('h', 'H', 'f', 'F'),
                                                 NumberStyles.Float,
                                                 CultureInfo.InvariantCulture,
                                                 out float litVal) &&
                                             litVal > 0f;
                    bool isGuarded = trimmed.IndexOf("max(", StringComparison.Ordinal) >= 0 ||
                                     trimmed.IndexOf("FxSafePow(", StringComparison.Ordinal) >= 0;
                    if (!isPositiveLiteral && !isGuarded) {
                        int expLine = ComputeLineNumber(strippedExpanded, m.Index);
                        ResolveOriginLine(lineOrigins, expLine, mainSnippetLabel, out string warnFile, out int warnLine);
                        AddCompileWarning(
                            warnFile,
                            warnLine,
                            "Unguarded 'pow(base, exp)' can produce NaN on zero/negative base. Fix: use 'FxSafePow(base, exp)' or 'pow(max(base, 1e-4), exp)'.",
                            outWarnings,
                            outStructuredMessages,
                            "FX_LINT_UNGUARDED_POW");
                    }
                }
            }

            if (string.Equals(directives.FloorClipMode, "Auto", StringComparison.OrdinalIgnoreCase) &&
                !directives.IsBlendOpaque &&
                !IsGroundDecalSnippetName(effectiveSnippetName)) {
                AddCompileWarning(
                    mainSnippetLabel,
                    anchorLine,
                    $"Snippet '{effectiveSnippetName}' uses implicit '// @FloorClip Auto' without matching a ground-decal token. Fix: declare '// @FloorClip Hard' or '// @FloorClip Soft:<meters>' explicitly.",
                    outWarnings,
                    outStructuredMessages,
                    "FX_LINT_IMPLICIT_FLOORCLIP");
            }

            if (string.Equals(directives.Cull, "Auto", StringComparison.OrdinalIgnoreCase) &&
                !directives.IsLit &&
                !directives.IsBlendOpaque &&
                string.Equals(ResolveRecommendedCullDirective(effectiveSnippetName), "Auto", StringComparison.OrdinalIgnoreCase)) {
                AddCompileWarning(
                    mainSnippetLabel,
                    anchorLine,
                    $"Snippet '{effectiveSnippetName}' uses implicit '// @Cull Auto' without matching a known 2D planar or 3D volumetric token. Fix: declare '// @Cull Back' (3D) or '// @Cull Off' (2D) explicitly.",
                    outWarnings,
                    outStructuredMessages,
                    "FX_LINT_IMPLICIT_CULL");
            }
        }

        private static string MaskOutEvaluateVertBody(string strippedExpanded) {
            Match m = EvaluateVertAnyRegex.Match(strippedExpanded);
            if (!m.Success) {
                return strippedExpanded;
            }

            int braceStart = strippedExpanded.IndexOf('{', m.Index);
            if (braceStart < 0) {
                return strippedExpanded;
            }

            int depth = 0;
            int braceEnd = -1;
            for (int i = braceStart; i < strippedExpanded.Length; i++) {
                char c = strippedExpanded[i];
                if (c == '{') {
                    depth++;
                } else if (c == '}') {
                    depth--;
                    if (depth == 0) {
                        braceEnd = i;
                        break;
                    }
                }
            }

            if (braceEnd < 0) {
                return strippedExpanded;
            }

            char[] chars = strippedExpanded.ToCharArray();
            for (int i = braceStart; i <= braceEnd; i++) {
                if (chars[i] != '\n') {
                    chars[i] = ' ';
                }
            }

            return new string(chars);
        }

        private static int CountTopLevelArgs(string text, int openParenIndex, out string firstArg) {
            firstArg = string.Empty;
            if (openParenIndex < 0 || openParenIndex >= text.Length || text[openParenIndex] != '(') {
                return 0;
            }

            int depth = 0;
            int count = 0;
            bool hasToken = false;
            int firstArgStart = openParenIndex + 1;
            int firstArgEnd = -1;

            for (int i = openParenIndex + 1; i < text.Length; i++) {
                char c = text[i];
                if (c == '(') {
                    depth++;
                    hasToken = true;
                } else if (c == ')') {
                    if (depth == 0) {
                        if (firstArgEnd < 0) {
                            firstArgEnd = i;
                        }

                        if (hasToken || count > 0) {
                            count++;
                        }

                        break;
                    }

                    depth--;
                } else if (c == ',' && depth == 0) {
                    if (firstArgEnd < 0) {
                        firstArgEnd = i;
                    }

                    count++;
                    hasToken = false;
                } else if (!char.IsWhiteSpace(c)) {
                    hasToken = true;
                }
            }

            if (firstArgEnd > firstArgStart) {
                firstArg = text.Substring(firstArgStart, firstArgEnd - firstArgStart);
            }

            return count;
        }

        private static string ExtractMainSnippetOnlyStripped(
            string strippedExpanded,
            List<SourceLineOrigin> lineOrigins,
            string mainLabel) {
            string[] lines = strippedExpanded.Split('\n');
            var sb = new StringBuilder(strippedExpanded.Length);
            for (int i = 0; i < lines.Length; i++) {
                bool isMain = i < lineOrigins.Count &&
                              string.Equals(lineOrigins[i].SourcePath, mainLabel, StringComparison.OrdinalIgnoreCase);
                if (i > 0) {
                    sb.Append('\n');
                }

                if (isMain) {
                    sb.Append(lines[i]);
                }
            }

            return sb.ToString();
        }

        private static void ValidateSourcePatterns(
            string sourceOrStripped,
            string sourceLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages,
            bool alreadyStripped = false) {
            string stripped = alreadyStripped ? sourceOrStripped : StripCommentsAndStringsPreservingLines(sourceOrStripped);
            for (int i = 0; i < ForbiddenSnippetPatterns.Length; i++) {
                Match m = ForbiddenSnippetPatterns[i].Pattern.Match(stripped);
                if (m.Success) {
                    int lineNum = ComputeLineNumber(stripped, m.Index);
                    AddCompileError(
                        sourceLabel,
                        lineNum,
                        ForbiddenSnippetPatterns[i].Reason,
                        outErrors,
                        outStructuredMessages,
                        $"Token: {m.Value.Trim()}");
                }
            }
        }

        private static SnippetDirectives ParseDirectives(
            List<string> expandedLines,
            List<SourceLineOrigin> lineOrigins,
            string mainSnippetLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            SnippetDirectives d = SnippetDirectives.CreateDefault();

            for (int i = 0; i < expandedLines.Count; i++) {
                if (SharedCommonLineRegex.IsMatch(expandedLines[i])) {
                    continue;
                }

                Match m = DirectiveLineRegex.Match(expandedLines[i]);
                if (!m.Success) {
                    continue;
                }

                SourceLineOrigin origin = i < lineOrigins.Count
                    ? lineOrigins[i]
                    : new SourceLineOrigin { SourcePath = mainSnippetLabel, SourceLine = i + 1 };
                bool isMainSnippet = string.Equals(origin.SourcePath, mainSnippetLabel, StringComparison.OrdinalIgnoreCase);
                string key = m.Groups[1].Value.Trim();
                string val = m.Groups[2].Value.Trim();

                if (string.Equals(key, "Uniform", StringComparison.OrdinalIgnoreCase)) {
                    ParseUniformDirective(val, origin.SourcePath, origin.SourceLine, ref d, outErrors, outStructuredMessages);
                    continue;
                }

                if (!isMainSnippet) {
                    continue;
                }

                if (string.Equals(key, "ZWrite", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "On", StringComparison.OrdinalIgnoreCase)) {
                        d.ZWrite = "On";
                        d.HasExplicitZWrite = true;
                    } else if (string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)) {
                        d.ZWrite = "Off";
                        d.HasExplicitZWrite = true;
                    } else if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase)) {
                        d.ZWrite = "Auto";
                        d.HasExplicitZWrite = false;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @ZWrite '{val}'. Allowed: On, Off, Auto.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "ZTest", StringComparison.OrdinalIgnoreCase)) {
                    if (TryNormalizeZTest(val, out string normalizedZTest)) {
                        d.ZTest = normalizedZTest;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @ZTest '{val}'. Allowed: LEqual, Less, Always, GEqual, Greater, Equal, NotEqual.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "Queue", StringComparison.OrdinalIgnoreCase)) {
                    if (TryNormalizeQueue(val, out string normalizedQueue)) {
                        d.Queue = normalizedQueue;
                        d.HasExplicitQueue = true;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @Queue '{val}'. Expected Background|Geometry|AlphaTest|Transparent|Overlay with optional +/-offset.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "RenderType", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Transparent", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "Opaque", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "TransparentCutout", StringComparison.OrdinalIgnoreCase)) {
                        d.RenderType = string.Equals(val, "Opaque", StringComparison.OrdinalIgnoreCase)
                            ? "Opaque"
                            : string.Equals(val, "TransparentCutout", StringComparison.OrdinalIgnoreCase)
                                ? "TransparentCutout"
                                : "Transparent";
                        d.HasExplicitRenderType = true;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @RenderType '{val}'. Allowed: Transparent, Opaque, TransparentCutout.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "Blend", StringComparison.OrdinalIgnoreCase)) {
                    if (!TryParseBlendDirective(
                            val,
                            out string normalizedBlend,
                            out string blendState,
                            out BlendMode defaultSrcBlend,
                            out BlendMode defaultDstBlend,
                            out bool isAuto,
                            out bool isAdditive,
                            out bool isOpaque,
                            out bool srcIsOne,
                            out bool isMultiply,
                            out string blendErr)) {
                        AddCompileError(origin.SourcePath, origin.SourceLine, blendErr, outErrors, outStructuredMessages);
                    } else {
                        d.Blend = normalizedBlend;
                        d.HasExplicitBlend = true;
                        d.BlendState = blendState;
                        d.DefaultSrcBlend = defaultSrcBlend;
                        d.DefaultDstBlend = defaultDstBlend;
                        d.IsBlendAuto = isAuto;
                        d.IsBlendAdditive = isAdditive;
                        d.IsBlendOpaque = isOpaque;
                        d.IsSrcBlendOne = srcIsOne;
                        d.IsBlendMultiply = isMultiply;
                    }
                } else if (string.Equals(key, "BlendOp", StringComparison.OrdinalIgnoreCase)) {
                    if (TryNormalizeBlendOp(val, out string normalizedOp)) {
                        d.BlendOp = normalizedOp;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @BlendOp '{val}'. Allowed: Add, Sub, RevSub, Min, Max.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "Offset", StringComparison.OrdinalIgnoreCase)) {
                    if (TryParseOffsetDirective(val, out float factor, out float units)) {
                        d.OffsetFactor = factor;
                        d.OffsetUnits = units;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @Offset '{val}'. Expected '// @Offset <factor>, <units>' with finite numbers.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "ColorMask", StringComparison.OrdinalIgnoreCase)) {
                    if (TryNormalizeColorMask(val, out string mask)) {
                        d.ColorMask = mask;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @ColorMask '{val}'. Allowed: RGBA, RGB, R, G, B, A, 0.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "Cull", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "Back", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "Front", StringComparison.OrdinalIgnoreCase)) {
                        d.Cull = char.ToUpperInvariant(val[0]) + val.Substring(1).ToLowerInvariant();
                        d.HasExplicitCull = true;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @Cull '{val}'. Allowed: Auto, Off, Back, Front.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "AlphaMode", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "Manual", StringComparison.OrdinalIgnoreCase)) {
                        d.AlphaMode = string.Equals(val, "Manual", StringComparison.OrdinalIgnoreCase) ? "Manual" : "Auto";
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @AlphaMode '{val}'. Allowed: Auto, Manual.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "RequireDepth", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "On", StringComparison.OrdinalIgnoreCase)) {
                        d.RequireDepth = true;
                    } else if (string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)) {
                        d.RequireDepth = false;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @RequireDepth '{val}'. Allowed: On, Off.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "RequireOpaque", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "On", StringComparison.OrdinalIgnoreCase)) {
                        d.RequireOpaque = true;
                    } else if (string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)) {
                        d.RequireOpaque = false;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @RequireOpaque '{val}'. Allowed: On, Off.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "DarkCoreContrast", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)) {
                        d.DarkCoreContrast = string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase) ? "Off" : "Auto";
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @DarkCoreContrast '{val}'. Allowed: Auto, Off.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "VertexColor", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase)) {
                        d.VertexColor = "Auto";
                    } else if (string.Equals(val, "Manual", StringComparison.OrdinalIgnoreCase)) {
                        d.VertexColor = "Manual";
                    } else if (string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)) {
                        d.VertexColor = "Off";
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @VertexColor '{val}'. Allowed: Auto, Manual, Off.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "Lighting", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Unlit", StringComparison.OrdinalIgnoreCase)) {
                        d.Lighting = "Unlit";
                    } else if (string.Equals(val, "Lit", StringComparison.OrdinalIgnoreCase)) {
                        d.Lighting = "Lit";
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @Lighting '{val}'. Allowed: Unlit, Lit.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "FlatShading", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Off", StringComparison.OrdinalIgnoreCase)) {
                        d.FlatShading = "Off";
                    } else if (string.Equals(val, "On", StringComparison.OrdinalIgnoreCase)) {
                        d.FlatShading = "On";
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @FlatShading '{val}'. Allowed: Off, On.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "SurfaceMode", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Color", StringComparison.OrdinalIgnoreCase)) {
                        d.SurfaceMode = "Color";
                        d.SurfaceModeSourcePath = origin.SourcePath;
                        d.SurfaceModeLine = origin.SourceLine;
                    } else if (string.Equals(val, "PBR", StringComparison.OrdinalIgnoreCase)) {
                        d.SurfaceMode = "PBR";
                        d.SurfaceModeSourcePath = origin.SourcePath;
                        d.SurfaceModeLine = origin.SourceLine;
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @SurfaceMode '{val}'. Allowed: Color, PBR.", outErrors, outStructuredMessages);
                    }
                } else if (string.Equals(key, "Shader", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(key, "SharedCommon", StringComparison.OrdinalIgnoreCase)) {
                    // Handled by bundle section splitter.
                } else if (string.Equals(key, "FloorClip", StringComparison.OrdinalIgnoreCase)) {
                    if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase)) {
                        d.FloorClipMode = "Auto";
                        d.FloorFadeHeight = 0.25f;
                        d.SoftFloorClip = false;
                        d.FloorClipFadeMeters = 0.25f;
                    } else if (string.Equals(val, "Hard", StringComparison.OrdinalIgnoreCase)) {
                        d.FloorClipMode = "Hard";
                        d.FloorFadeHeight = 0f;
                        d.SoftFloorClip = false;
                        d.FloorClipFadeMeters = 0f;
                    } else if (string.Equals(val, "Soft", StringComparison.OrdinalIgnoreCase)) {
                        d.FloorClipMode = "Soft";
                        d.FloorFadeHeight = 0.25f;
                        d.SoftFloorClip = true;
                        d.FloorClipFadeMeters = 0.25f;
                    } else if (val.StartsWith("Soft:", StringComparison.OrdinalIgnoreCase)) {
                        string rawFade = val.Substring("Soft:".Length).Trim();
                        if (TryParseFiniteFloat(rawFade, out float fadeMeters) && fadeMeters > 0f) {
                            float clampedFade = Math.Max(0.01f, Math.Min(4.0f, fadeMeters));
                            d.FloorClipMode = "Soft";
                            d.FloorFadeHeight = clampedFade;
                            d.SoftFloorClip = true;
                            d.FloorClipFadeMeters = clampedFade;
                        } else {
                            AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @FloorClip '{val}'. Expected 'Soft:<fadeMeters>' with fadeMeters > 0.", outErrors, outStructuredMessages);
                        }
                    } else {
                        AddCompileError(origin.SourcePath, origin.SourceLine, $"Invalid @FloorClip '{val}'. Allowed: Auto, Hard, Soft, Soft:<fadeMeters>.", outErrors, outStructuredMessages);
                    }
                }
            }

            if (d.IsLit) {
                if (!d.HasExplicitBlend) {
                    d.Blend = "Opaque";
                    d.BlendState = "One Zero";
                    d.DefaultSrcBlend = BlendMode.One;
                    d.DefaultDstBlend = BlendMode.Zero;
                    d.IsBlendAuto = false;
                    d.IsBlendAdditive = false;
                    d.IsBlendOpaque = true;
                    d.IsSrcBlendOne = true;
                    d.IsBlendMultiply = false;
                }

                if (!d.HasExplicitZWrite && d.IsBlendOpaque) {
                    d.ZWrite = "On";
                }

                if (!d.HasExplicitCull) {
                    d.Cull = "Back";
                }
            }

            if (d.IsBlendOpaque) {
                if (!d.HasExplicitQueue) {
                    d.Queue = "Geometry";
                }

                if (!d.HasExplicitRenderType) {
                    d.RenderType = "Opaque";
                }
            } else if (string.Equals(d.ZWrite, "On", StringComparison.OrdinalIgnoreCase) && !d.HasExplicitQueue) {
                d.Queue = "Transparent-10";
            }

            return d;
        }

        private static bool TryParseBlendDirective(
            string val,
            out string normalizedBlend,
            out string blendState,
            out BlendMode defaultSrcBlend,
            out BlendMode defaultDstBlend,
            out bool isAuto,
            out bool isAdditive,
            out bool isOpaque,
            out bool srcIsOne,
            out bool isMultiply,
            out string errorMessage) {
            normalizedBlend = "Auto";
            blendState = "[_SrcBlend] [_DstBlend]";
            defaultSrcBlend = BlendMode.SrcAlpha;
            defaultDstBlend = BlendMode.One;
            isAuto = false;
            isAdditive = false;
            isOpaque = false;
            srcIsOne = false;
            isMultiply = false;
            errorMessage = string.Empty;

            if (string.Equals(val, "Auto", StringComparison.OrdinalIgnoreCase)) {
                normalizedBlend = "Auto";
                blendState = "[_SrcBlend] [_DstBlend]";
                defaultSrcBlend = BlendMode.SrcAlpha;
                defaultDstBlend = BlendMode.One;
                isAuto = true;
                return true;
            }

            if (string.Equals(val, "Additive", StringComparison.OrdinalIgnoreCase)) {
                normalizedBlend = "Additive";
                blendState = "SrcAlpha One";
                defaultSrcBlend = BlendMode.SrcAlpha;
                defaultDstBlend = BlendMode.One;
                isAdditive = true;
                return true;
            }

            if (string.Equals(val, "Alpha", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "AlphaBlend", StringComparison.OrdinalIgnoreCase)) {
                normalizedBlend = "AlphaBlend";
                blendState = "SrcAlpha OneMinusSrcAlpha";
                defaultSrcBlend = BlendMode.SrcAlpha;
                defaultDstBlend = BlendMode.OneMinusSrcAlpha;
                return true;
            }

            if (string.Equals(val, "Premultiply", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "Premultiplied", StringComparison.OrdinalIgnoreCase)) {
                normalizedBlend = "Premultiplied";
                blendState = "One OneMinusSrcAlpha";
                defaultSrcBlend = BlendMode.One;
                defaultDstBlend = BlendMode.OneMinusSrcAlpha;
                srcIsOne = true;
                return true;
            }

            if (string.Equals(val, "Multiply", StringComparison.OrdinalIgnoreCase)) {
                normalizedBlend = "Multiply";
                blendState = "DstColor Zero";
                defaultSrcBlend = BlendMode.DstColor;
                defaultDstBlend = BlendMode.Zero;
                isMultiply = true;
                return true;
            }

            if (string.Equals(val, "Opaque", StringComparison.OrdinalIgnoreCase)) {
                normalizedBlend = "Opaque";
                blendState = "One Zero";
                defaultSrcBlend = BlendMode.One;
                defaultDstBlend = BlendMode.Zero;
                isOpaque = true;
                srcIsOne = true;
                return true;
            }

            if (val.StartsWith("Custom:", StringComparison.OrdinalIgnoreCase)) {
                string rest = val.Substring("Custom:".Length).Trim();
                string[] parts = rest.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 &&
                    TryNormalizeBlendFactor(parts[0], out string src) &&
                    TryNormalizeBlendFactor(parts[1], out string dst)) {
                    normalizedBlend = $"Custom:{src} {dst}";
                    blendState = $"{src} {dst}";
                    if (!Enum.TryParse(src, ignoreCase: true, out defaultSrcBlend)) {
                        defaultSrcBlend = BlendMode.SrcAlpha;
                    }

                    if (!Enum.TryParse(dst, ignoreCase: true, out defaultDstBlend)) {
                        defaultDstBlend = BlendMode.One;
                    }

                    isAdditive = string.Equals(dst, "One", StringComparison.OrdinalIgnoreCase);
                    isOpaque = string.Equals(src, "One", StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(dst, "Zero", StringComparison.OrdinalIgnoreCase);
                    srcIsOne = string.Equals(src, "One", StringComparison.OrdinalIgnoreCase);
                    isMultiply = string.Equals(src, "DstColor", StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(dst, "Zero", StringComparison.OrdinalIgnoreCase);
                    return true;
                }

                errorMessage = $"Invalid @Blend '{val}'. Expected Custom:<Src> <Dst> using Unity BlendMode names ({string.Join(", ", ValidBlendFactors)}).";
                return false;
            }

            errorMessage = $"Invalid @Blend '{val}'. Allowed: Auto, Additive, Alpha, AlphaBlend, Premultiply, Premultiplied, Multiply, Opaque, Custom:<Src> <Dst>.";
            return false;
        }

        private static bool TryNormalizeBlendFactor(string raw, out string normalized) {
            for (int i = 0; i < ValidBlendFactors.Length; i++) {
                if (string.Equals(raw, ValidBlendFactors[i], StringComparison.OrdinalIgnoreCase)) {
                    normalized = ValidBlendFactors[i];
                    return true;
                }
            }

            normalized = string.Empty;
            return false;
        }

        private static bool TryNormalizeBlendOp(string raw, out string normalized) {
            if (string.Equals(raw, "Add", StringComparison.OrdinalIgnoreCase)) { normalized = "Add"; return true; }
            if (string.Equals(raw, "Sub", StringComparison.OrdinalIgnoreCase)) { normalized = "Sub"; return true; }
            if (string.Equals(raw, "RevSub", StringComparison.OrdinalIgnoreCase)) { normalized = "RevSub"; return true; }
            if (string.Equals(raw, "Min", StringComparison.OrdinalIgnoreCase)) { normalized = "Min"; return true; }
            if (string.Equals(raw, "Max", StringComparison.OrdinalIgnoreCase)) { normalized = "Max"; return true; }
            normalized = string.Empty;
            return false;
        }

        private static bool TryParseOffsetDirective(string raw, out float factor, out float units) {
            factor = 0f;
            units = 0f;
            string[] parts = raw.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) {
                return false;
            }

            return TryParseFiniteFloat(parts[0], out factor) &&
                   TryParseFiniteFloat(parts[1], out units);
        }

        private static bool TryNormalizeColorMask(string raw, out string normalized) {
            if (string.Equals(raw, "RGBA", StringComparison.OrdinalIgnoreCase)) { normalized = "RGBA"; return true; }
            if (string.Equals(raw, "RGB", StringComparison.OrdinalIgnoreCase)) { normalized = "RGB"; return true; }
            if (string.Equals(raw, "R", StringComparison.OrdinalIgnoreCase)) { normalized = "R"; return true; }
            if (string.Equals(raw, "G", StringComparison.OrdinalIgnoreCase)) { normalized = "G"; return true; }
            if (string.Equals(raw, "B", StringComparison.OrdinalIgnoreCase)) { normalized = "B"; return true; }
            if (string.Equals(raw, "A", StringComparison.OrdinalIgnoreCase)) { normalized = "A"; return true; }
            if (string.Equals(raw, "0", StringComparison.OrdinalIgnoreCase)) { normalized = "0"; return true; }
            normalized = string.Empty;
            return false;
        }

        private static bool TryNormalizeZTest(string raw, out string normalized) {
            if (string.Equals(raw, "LEqual", StringComparison.OrdinalIgnoreCase)) { normalized = "LEqual"; return true; }
            if (string.Equals(raw, "Less", StringComparison.OrdinalIgnoreCase)) { normalized = "Less"; return true; }
            if (string.Equals(raw, "Always", StringComparison.OrdinalIgnoreCase)) { normalized = "Always"; return true; }
            if (string.Equals(raw, "GEqual", StringComparison.OrdinalIgnoreCase)) { normalized = "GEqual"; return true; }
            if (string.Equals(raw, "Greater", StringComparison.OrdinalIgnoreCase)) { normalized = "Greater"; return true; }
            if (string.Equals(raw, "Equal", StringComparison.OrdinalIgnoreCase)) { normalized = "Equal"; return true; }
            if (string.Equals(raw, "NotEqual", StringComparison.OrdinalIgnoreCase)) { normalized = "NotEqual"; return true; }
            normalized = string.Empty;
            return false;
        }

        private static bool TryNormalizeQueue(string raw, out string normalized) {
            normalized = string.Empty;
            if (!QueueValueRegex.IsMatch(raw)) {
                return false;
            }

            string lower = raw.ToLowerInvariant();
            if (lower.StartsWith("background", StringComparison.Ordinal)) {
                normalized = "Background" + raw.Substring("Background".Length);
                return true;
            }

            if (lower.StartsWith("geometry", StringComparison.Ordinal)) {
                normalized = "Geometry" + raw.Substring("Geometry".Length);
                return true;
            }

            if (lower.StartsWith("alphatest", StringComparison.Ordinal)) {
                normalized = "AlphaTest" + raw.Substring("AlphaTest".Length);
                return true;
            }

            if (lower.StartsWith("transparent", StringComparison.Ordinal)) {
                normalized = "Transparent" + raw.Substring("Transparent".Length);
                return true;
            }

            if (lower.StartsWith("overlay", StringComparison.Ordinal)) {
                normalized = "Overlay" + raw.Substring("Overlay".Length);
                return true;
            }

            return false;
        }

        private static void ParseUniformDirective(
            string val,
            string sourceLabel,
            int lineNum,
            ref SnippetDirectives directives,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            Match m = UniformDeclRegex.Match(val);
            if (!m.Success) {
                AddCompileError(
                    sourceLabel,
                    lineNum,
                    $"Invalid @Uniform syntax '{val}'. Expected: // @Uniform float|float2|float3|float4|color|int <Name> [= <default>].",
                    outErrors,
                    outStructuredMessages);
                return;
            }

            string type = m.Groups[1].Value.Trim();
            bool validType = false;
            for (int i = 0; i < ValidUniformTypes.Length; i++) {
                if (string.Equals(type, ValidUniformTypes[i], StringComparison.Ordinal)) {
                    validType = true;
                    break;
                }
            }

            if (!validType) {
                AddCompileError(
                    sourceLabel,
                    lineNum,
                    $"Invalid @Uniform type '{type}'. Allowed: {string.Join(", ", ValidUniformTypes)}.",
                    outErrors,
                    outStructuredMessages);
                return;
            }

            string name = m.Groups[2].Value.Trim();
            if (!FxUniform.TryValidateName(name, out string nameError)) {
                AddCompileError(sourceLabel, lineNum, nameError, outErrors, outStructuredMessages);
                return;
            }

            if (BuiltInStandardCbufferFields.Contains(name) || BuiltInLitCbufferFields.Contains(name)) {
                AddCompileError(
                    sourceLabel,
                    lineNum,
                    $"@Uniform '{name}' collides with a built-in material CBUFFER field. Fix: rename '{name}' to avoid shadowing template properties.",
                    outErrors,
                    outStructuredMessages,
                    "FX_LINT_UNIFORM_COLLISION");
                return;
            }

            List<UniformDecl> uniforms = directives.Uniforms;
            for (int i = 0; i < uniforms.Count; i++) {
                if (string.Equals(uniforms[i].Name, name, StringComparison.Ordinal)) {
                    AddCompileError(sourceLabel, lineNum, $"Duplicate @Uniform '{name}'.", outErrors, outStructuredMessages);
                    return;
                }
            }

            if (uniforms.Count >= MaxUserUniforms) {
                AddCompileError(
                    sourceLabel,
                    lineNum,
                    $"At most {MaxUserUniforms} @Uniform directives are allowed per shader snippet.",
                    outErrors,
                    outStructuredMessages);
                return;
            }

            float x = 0f;
            float y = 0f;
            float z = 0f;
            float w = 0f;
            int intVal = 0;
            if (string.Equals(type, "color", StringComparison.Ordinal)) {
                x = 1f;
                y = 1f;
                z = 1f;
                w = 1f;
            }

            if (m.Groups[3].Success) {
                string rawDef = m.Groups[3].Value.Trim();
                if (string.Equals(type, "float", StringComparison.Ordinal)) {
                    if (!TryParseFiniteFloat(rawDef, out x)) {
                        AddCompileError(sourceLabel, lineNum, $"Invalid default float value '{rawDef}' for @Uniform '{name}'.", outErrors, outStructuredMessages);
                        return;
                    }
                } else if (string.Equals(type, "int", StringComparison.Ordinal)) {
                    if (!int.TryParse(rawDef, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) {
                        AddCompileError(sourceLabel, lineNum, $"Invalid default int value '{rawDef}' for @Uniform '{name}'.", outErrors, outStructuredMessages);
                        return;
                    }
                } else if (string.Equals(type, "float2", StringComparison.Ordinal)) {
                    if (!TryParseVectorComponents(rawDef, 2, out x, out y, out z, out w)) {
                        AddCompileError(sourceLabel, lineNum, $"Invalid default float2 value '{rawDef}' for @Uniform '{name}'. Expected 2 numbers like (0, 1).", outErrors, outStructuredMessages);
                        return;
                    }
                } else if (string.Equals(type, "float3", StringComparison.Ordinal)) {
                    if (!TryParseVectorComponents(rawDef, 3, out x, out y, out z, out w)) {
                        AddCompileError(sourceLabel, lineNum, $"Invalid default float3 value '{rawDef}' for @Uniform '{name}'. Expected 3 numbers like (0, 1, 0).", outErrors, outStructuredMessages);
                        return;
                    }
                } else {
                    if (!TryParseVectorComponents(rawDef, 4, out x, out y, out z, out w)) {
                        AddCompileError(sourceLabel, lineNum, $"Invalid default {type} value '{rawDef}' for @Uniform '{name}'. Expected 4 numbers like (0, 0, 0, 1).", outErrors, outStructuredMessages);
                        return;
                    }
                }
            }

            uniforms.Add(new UniformDecl {
                Type = type,
                Name = name,
                X = x,
                Y = y,
                Z = z,
                W = w,
                IntVal = intVal,
                SourcePath = sourceLabel ?? string.Empty,
                SourceLine = lineNum
            });
        }

        private static bool TryParseFiniteFloat(string raw, out float value) {
            if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !float.IsNaN(value) &&
                !float.IsInfinity(value)) {
                return true;
            }

            value = 0f;
            return false;
        }

        private static bool TryParseVectorComponents(
            string raw,
            int expectedCount,
            out float x,
            out float y,
            out float z,
            out float w) {
            x = y = z = w = 0f;
            string s = raw.Trim();
            if (s.StartsWith("(", StringComparison.Ordinal) && s.EndsWith(")", StringComparison.Ordinal)) {
                s = s.Substring(1, s.Length - 2);
            }

            string[] parts = s.Split(',');
            if (parts.Length != expectedCount) {
                return false;
            }

            if (!TryParseFiniteFloat(parts[0].Trim(), out x) ||
                !TryParseFiniteFloat(parts[1].Trim(), out y)) {
                return false;
            }

            if (expectedCount >= 3 && !TryParseFiniteFloat(parts[2].Trim(), out z)) {
                return false;
            }

            if (expectedCount >= 4 && !TryParseFiniteFloat(parts[3].Trim(), out w)) {
                return false;
            }

            return true;
        }

        private static void BuildUserUniformBlocks(
            List<UniformDecl> uniforms,
            out string propsText,
            out string cbufferText,
            out string aliasMacrosText,
            out string aliasUndefsText) {
            if (uniforms == null || uniforms.Count == 0) {
                propsText = string.Empty;
                cbufferText = string.Empty;
                aliasMacrosText = string.Empty;
                aliasUndefsText = string.Empty;
                return;
            }

            var propsSb = new StringBuilder(512);
            var cbufSb = new StringBuilder(256);
            var macroSb = new StringBuilder(128);
            var undefSb = new StringBuilder(64);
            for (int i = 0; i < uniforms.Count; i++) {
                UniformDecl u = uniforms[i];
                if (i > 0) {
                    propsSb.Append("\n        ");
                    cbufSb.Append("\n                ");
                }

                if (string.Equals(u.Type, "float", StringComparison.Ordinal)) {
                    propsSb.Append(u.Name).Append(" (\"").Append(u.Name).Append("\", Float) = ")
                        .Append(FormatShaderFloat(u.X));
                    cbufSb.Append("float ").Append(u.Name).Append(';');
                } else if (string.Equals(u.Type, "int", StringComparison.Ordinal)) {
                    propsSb.Append(u.Name).Append(" (\"").Append(u.Name).Append("\", Integer) = ")
                        .Append(u.IntVal.ToString(CultureInfo.InvariantCulture));
                    cbufSb.Append("int ").Append(u.Name).Append(';');
                } else if (string.Equals(u.Type, "float2", StringComparison.Ordinal)) {
                    propsSb.Append(u.Name).Append(" (\"").Append(u.Name).Append("\", Vector) = (")
                        .Append(FormatShaderFloat(u.X)).Append(", ")
                        .Append(FormatShaderFloat(u.Y)).Append(", 0, 0)");
                    // SRP Batcher requires float4 backing for Vector properties; typed macro preserves float2 in user HLSL.
                    cbufSb.Append("float4 ").Append(u.Name).Append(';');
                    if (macroSb.Length > 0) {
                        macroSb.Append('\n');
                        undefSb.Append('\n');
                    }

                    macroSb.Append("#define ").Append(u.Name).Append(" (").Append(u.Name).Append(".xy)");
                    undefSb.Append("#undef ").Append(u.Name);
                } else if (string.Equals(u.Type, "float3", StringComparison.Ordinal)) {
                    propsSb.Append(u.Name).Append(" (\"").Append(u.Name).Append("\", Vector) = (")
                        .Append(FormatShaderFloat(u.X)).Append(", ")
                        .Append(FormatShaderFloat(u.Y)).Append(", ")
                        .Append(FormatShaderFloat(u.Z)).Append(", 0)");
                    // SRP Batcher requires float4 backing for Vector properties; typed macro preserves float3 in user HLSL.
                    cbufSb.Append("float4 ").Append(u.Name).Append(';');
                    if (macroSb.Length > 0) {
                        macroSb.Append('\n');
                        undefSb.Append('\n');
                    }

                    macroSb.Append("#define ").Append(u.Name).Append(" (").Append(u.Name).Append(".xyz)");
                    undefSb.Append("#undef ").Append(u.Name);
                } else if (string.Equals(u.Type, "float4", StringComparison.Ordinal)) {
                    propsSb.Append(u.Name).Append(" (\"").Append(u.Name).Append("\", Vector) = (")
                        .Append(FormatShaderFloat(u.X)).Append(", ")
                        .Append(FormatShaderFloat(u.Y)).Append(", ")
                        .Append(FormatShaderFloat(u.Z)).Append(", ")
                        .Append(FormatShaderFloat(u.W)).Append(')');
                    cbufSb.Append("float4 ").Append(u.Name).Append(';');
                } else {
                    propsSb.Append("[HDR] ").Append(u.Name).Append(" (\"").Append(u.Name).Append("\", Color) = (")
                        .Append(FormatShaderFloat(u.X)).Append(", ")
                        .Append(FormatShaderFloat(u.Y)).Append(", ")
                        .Append(FormatShaderFloat(u.Z)).Append(", ")
                        .Append(FormatShaderFloat(u.W)).Append(')');
                    cbufSb.Append("float4 ").Append(u.Name).Append(';');
                }
            }

            propsText = propsSb.ToString();
            cbufferText = cbufSb.ToString();
            aliasMacrosText = macroSb.ToString();
            aliasUndefsText = undefSb.ToString();
        }

        private static string FormatShaderFloat(float value) {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private static void AddCompileError(
            string sourceLabel,
            int lineNum,
            string msg,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages,
            string details = null) {
            string label = sourceLabel ?? string.Empty;
            string lineSuffix = lineNum > 0 ? $" line {lineNum}" : string.Empty;
            outErrors?.Add($"Custom shader '{label}'{lineSuffix}: {msg}");
            outStructuredMessages?.Add(new FxShaderCompileMessage {
                Severity = "Error",
                Line = lineNum,
                SnippetLine = lineNum,
                Message = msg,
                Details = string.IsNullOrEmpty(details) ? label : details
            });
        }

        private static void AddCompileWarning(
            string sourceLabel,
            int lineNum,
            string msg,
            List<string> outWarnings,
            List<FxShaderCompileMessage> outStructuredMessages,
            string details = null) {
            string label = sourceLabel ?? string.Empty;
            string lineSuffix = lineNum > 0 ? $" line {lineNum}" : string.Empty;
            outWarnings?.Add($"Custom shader '{label}'{lineSuffix}: {msg}");
            outStructuredMessages?.Add(new FxShaderCompileMessage {
                Severity = "Warning",
                Line = lineNum,
                SnippetLine = lineNum,
                Message = msg,
                Details = string.IsNullOrEmpty(details) ? label : details
            });
        }
    }
}
