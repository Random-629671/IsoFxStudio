using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FxStudio.Shaders {
    public static class CustomShaderRegistry {
        public const string CatalogResourceName = FxStudioPaths.CustomShaderCatalogResourceName;
        public const string CustomShaderPrefix = "FxStudio/Custom/";
        private const string CustomShaderBundleExtension = ".fxshaders.hlsl";

        private readonly struct MaterialCacheKey : IEquatable<MaterialCacheKey> {
            public readonly string ShaderKey;
            public readonly BlendModeKind BlendMode;

            public MaterialCacheKey(string shaderKey, BlendModeKind blendMode) {
                ShaderKey = shaderKey;
                BlendMode = blendMode;
            }

            public bool Equals(MaterialCacheKey other) {
                return BlendMode == other.BlendMode &&
                       string.Equals(ShaderKey, other.ShaderKey, StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj) {
                return obj is MaterialCacheKey other && Equals(other);
            }

            public override int GetHashCode() {
                unchecked {
                    int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(ShaderKey ?? string.Empty);
                    return (hash * 397) ^ (int)BlendMode;
                }
            }
        }

        private static readonly Dictionary<string, Shader> ShadersByKey =
            new Dictionary<string, Shader>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> CompileFailureReasonByKey =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<MaterialCacheKey, Material> SharedMaterials =
            new Dictionary<MaterialCacheKey, Material>(16);

        private static bool s_catalogLoaded;

        public static int CachedMaterialCount => SharedMaterials.Count;
        public static int RegisteredShaderCount {
            get {
                EnsureCatalogLoaded();
                return ShadersByKey.Count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration() {
            ResetAll();
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        private static void RegisterEditorCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= ResetAll;
            AssemblyReloadEvents.beforeAssemblyReload += ResetAll;
        }
#endif

        public static void InvalidateCatalog() {
            s_catalogLoaded = false;
            ShadersByKey.Clear();
            CompileFailureReasonByKey.Clear();
        }

        public static void RegisterShader(string customShaderKey, Shader shader) {
            if (string.IsNullOrWhiteSpace(customShaderKey)) {
                throw new FxStudioBuildException("customShaderKey cannot be null or empty.");
            }

            if (shader == null) {
                throw new FxStudioBuildException($"Cannot register null Shader for key '{customShaderKey}'.");
            }

            string normalizedKey = NormalizeKey(customShaderKey);
            ShadersByKey[normalizedKey] = shader;
            CompileFailureReasonByKey.Remove(normalizedKey);

            if (!string.IsNullOrEmpty(shader.name)) {
                ShadersByKey[shader.name] = shader;
            }
        }

        public static string ResolveShaderKey(string ownerDefinitionTypeName, string customShaderName) {
            if (string.IsNullOrWhiteSpace(customShaderName)) {
                throw new FxStudioBuildException("CustomShader name cannot be null or empty.");
            }

            EnsureCatalogLoaded();

            string cleaned = NormalizeKey(customShaderName);
            if (cleaned.StartsWith(CustomShaderPrefix, StringComparison.OrdinalIgnoreCase)) {
                cleaned = NormalizeKey(cleaned.Substring(CustomShaderPrefix.Length));
            }

            if (cleaned.EndsWith(CustomShaderBundleExtension, StringComparison.OrdinalIgnoreCase)) {
                cleaned = cleaned.Substring(0, cleaned.Length - CustomShaderBundleExtension.Length);
            } else if (cleaned.EndsWith(FxStudioPaths.CustomShaderSnippetExtension, StringComparison.OrdinalIgnoreCase)) {
                cleaned = cleaned.Substring(0, cleaned.Length - FxStudioPaths.CustomShaderSnippetExtension.Length);
            } else if (cleaned.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                cleaned = cleaned.Substring(0, cleaned.Length - ".hlsl".Length);
            }

            cleaned = NormalizeKey(cleaned);
            if (cleaned.IndexOf('/') >= 0) {
                return cleaned;
            }

            if (!string.IsNullOrWhiteSpace(ownerDefinitionTypeName)) {
                string ownerNamespace = ownerDefinitionTypeName.Trim();
                string scopedKey = $"{ownerNamespace}/{cleaned}";
                if (IsRegisteredOrKnownKey(scopedKey)) {
                    return scopedKey;
                }

                return scopedKey;
            }

            return cleaned;
        }

        public static Shader ResolveShaderOrThrow(string customShaderKey) {
            if (string.IsNullOrWhiteSpace(customShaderKey)) {
                throw new FxStudioBuildException("CustomShader key cannot be null or empty.");
            }

            EnsureCatalogLoaded();

            string normalized = NormalizeKey(customShaderKey);
            if (CompileFailureReasonByKey.TryGetValue(normalized, out string compileErr) &&
                !string.IsNullOrEmpty(compileErr)) {
                throw new FxStudioBuildException(
                    $"Custom shader '{normalized}' failed URP compilation: {compileErr}");
            }

            if (ShadersByKey.TryGetValue(normalized, out Shader cached) && cached != null) {
                return cached;
            }

            string candidateShaderName = normalized.StartsWith(CustomShaderPrefix, StringComparison.OrdinalIgnoreCase)
                ? normalized
                : CustomShaderPrefix + normalized;

            Shader found = Shader.Find(candidateShaderName);
            if (found != null) {
                RegisterShader(normalized, found);
                return found;
            }

            string registered = ShadersByKey.Count > 0
                ? string.Join(", ", ShadersByKey.Keys)
                : "<none>";

            throw new FxStudioBuildException(
                $"Custom shader '{customShaderKey}' ('{candidateShaderName}') could not be resolved. " +
                $"Ensure the corresponding .fxshader.hlsl or .fxshaders.hlsl compiled cleanly inside Definitions/<FxClassName>/ and is listed in {CatalogResourceName}. " +
                $"Registered custom shaders: {registered}.");
        }

        public static Material GetSharedMaterial(string customShaderKey, BlendModeKind blendMode) {
            FxProceduralTextureAtlas.EnsureBound();

            string normalized = NormalizeKey(customShaderKey);
            Shader shader = ResolveShaderOrThrow(normalized);
            var cacheKey = new MaterialCacheKey(normalized, blendMode);
            if (SharedMaterials.TryGetValue(cacheKey, out Material cached) && cached != null) {
                if (cached.shader == shader) {
                    return cached;
                }

                if (Application.isPlaying) {
                    UnityEngine.Object.Destroy(cached);
                } else {
                    UnityEngine.Object.DestroyImmediate(cached);
                }

                SharedMaterials.Remove(cacheKey);
            }

            var mat = BuildConfiguredMaterial(shader, blendMode, $"FxStudio_CustomShared_{normalized}_{blendMode}");
            SharedMaterials[cacheKey] = mat;
            return mat;
        }

        public static Material CreateInstancedMaterial(
            string customShaderKey,
            BlendModeKind blendMode,
            string materialName) {
            FxProceduralTextureAtlas.EnsureBound();

            string normalized = NormalizeKey(customShaderKey);
            Shader shader = ResolveShaderOrThrow(normalized);
            string resolvedName = string.IsNullOrWhiteSpace(materialName)
                ? $"FxStudio_CustomInstanced_{normalized}_{blendMode}"
                : materialName;
            return BuildConfiguredMaterial(shader, blendMode, resolvedName);
        }

        public static void ResolveBlendModes(BlendModeKind blendMode, out BlendMode srcBlend, out BlendMode dstBlend) {
            switch (blendMode) {
                case BlendModeKind.Additive:
                    srcBlend = BlendMode.SrcAlpha;
                    dstBlend = BlendMode.One;
                    break;
                case BlendModeKind.Premultiplied:
                    srcBlend = BlendMode.One;
                    dstBlend = BlendMode.OneMinusSrcAlpha;
                    break;
                case BlendModeKind.Multiply:
                    srcBlend = BlendMode.DstColor;
                    dstBlend = BlendMode.Zero;
                    break;
                case BlendModeKind.Opaque:
                    srcBlend = BlendMode.One;
                    dstBlend = BlendMode.Zero;
                    break;
                default:
                    srcBlend = BlendMode.SrcAlpha;
                    dstBlend = BlendMode.OneMinusSrcAlpha;
                    break;
            }
        }

        public static void CleanupCachedMaterials() {
            foreach (KeyValuePair<MaterialCacheKey, Material> kv in SharedMaterials) {
                if (kv.Value != null) {
                    if (Application.isPlaying) {
                        UnityEngine.Object.Destroy(kv.Value);
                    } else {
                        UnityEngine.Object.DestroyImmediate(kv.Value);
                    }
                }
            }

            SharedMaterials.Clear();
        }

        public static void ResetAll() {
            CleanupCachedMaterials();
            InvalidateCatalog();
        }

        private static bool IsRegisteredOrKnownKey(string scopedKey) {
            return ShadersByKey.ContainsKey(scopedKey) ||
                   CompileFailureReasonByKey.ContainsKey(scopedKey) ||
                   Shader.Find(CustomShaderPrefix + scopedKey) != null;
        }

        private static void EnsureCatalogLoaded() {
            if (s_catalogLoaded) {
                return;
            }

            s_catalogLoaded = true;
            FxCustomShaderCatalogSO catalog = Resources.Load<FxCustomShaderCatalogSO>(CatalogResourceName);
            if (catalog == null || catalog.Entries == null) {
                return;
            }

            IReadOnlyList<FxCustomShaderEntry> entries = catalog.Entries;
            for (int i = 0; i < entries.Count; i++) {
                FxCustomShaderEntry entry = entries[i];
                if (entry.CompileFailed) {
                    if (!string.IsNullOrWhiteSpace(entry.CustomShaderId)) {
                        string normId = NormalizeKey(entry.CustomShaderId);
                        CompileFailureReasonByKey[normId] = string.IsNullOrWhiteSpace(entry.LastCompileError)
                            ? "Shader compile error."
                            : entry.LastCompileError;
                    }

                    continue;
                }

                if (entry.ShaderAsset == null) {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(entry.CustomShaderId)) {
                    RegisterShader(entry.CustomShaderId, entry.ShaderAsset);
                }

                if (!string.IsNullOrWhiteSpace(entry.ShaderName)) {
                    ShadersByKey[entry.ShaderName] = entry.ShaderAsset;
                }
            }
        }

        private static Material BuildConfiguredMaterial(Shader shader, BlendModeKind blendMode, string matName) {
            ResolveBlendModes(blendMode, out BlendMode srcBlend, out BlendMode dstBlend);
            var mat = new Material(shader) {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = true
            };

            bool isLit = string.Equals(
                mat.GetTag("UniversalMaterialType", false, string.Empty),
                "Lit",
                StringComparison.OrdinalIgnoreCase);

            if (isLit && blendMode == BlendModeKind.Opaque) {
                if (mat.renderQueue < (int)RenderQueue.Background || mat.renderQueue >= (int)RenderQueue.AlphaTest) {
                    mat.renderQueue = (int)RenderQueue.Geometry;
                }
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropSrcBlend)) {
                mat.SetFloat(ShaderRecipeRegistry.PropSrcBlend, (float)srcBlend);
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropDstBlend)) {
                mat.SetFloat(ShaderRecipeRegistry.PropDstBlend, (float)dstBlend);
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropZWrite) && blendMode == BlendModeKind.Opaque) {
                mat.SetFloat(ShaderRecipeRegistry.PropZWrite, 1f);
            }

            return mat;
        }

        private static string NormalizeKey(string key) {
            return key.Trim().Replace('\\', '/').Trim('/');
        }
    }
}
