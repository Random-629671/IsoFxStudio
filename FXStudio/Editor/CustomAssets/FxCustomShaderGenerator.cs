using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.CustomAssets {
    public sealed class FxShaderCompileMessage {
        public string Severity;
        public int Line;
        public int SnippetLine;
        public string Message;
        public string Details;
    }

    public sealed class FxCustomShaderCompileResult {
        public bool Success;
        public string CustomShaderId;
        public string ShaderName;
        public string SnippetAssetPath;
        public string GeneratedShaderAssetPath;
        public Shader CompiledShader;
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<FxShaderCompileMessage> ShaderMessages = new List<FxShaderCompileMessage>();
    }

    public static partial class FxCustomShaderGenerator {
        private sealed class PreparedSnippetShader {
            public FxCustomShaderCompileResult Result;
            public bool ReadyForImport;
            public bool NeedsImport;
            public string GeneratedShaderAssetPath;
            public string UnityShaderName;
            public string CustomShaderId;
            public int InsertLine1;
            public int InsertLine2;
            public List<SourceLineOrigin> LineOrigins;
        }

        public const string TemplateAssetPath = FxStudioPaths.CustomShaderTemplateAssetPath;
        public const string LitTemplateAssetPath = FxStudioPaths.EditorShadersFolder + "/FxStudio_CustomTemplateLit.shader.txt";
        public const string CatalogAssetPath = FxStudioPaths.CustomShaderCatalogAssetPath;
        public const string SnippetExtension = FxStudioPaths.CustomShaderSnippetExtension;
        public const string BundleExtension = ".fxshaders.hlsl";
        public const string GeneratedSubfolderName = FxStudioPaths.GeneratedSubfolderName;
        private const string ShaderTemplateVersion = "v2.5-lit-lod100-linter";

        private const string ShaderNamePlaceholder = "__FX_SHADER_NAME__";
        private const string SubShaderLodPlaceholder = "__FX_SUBSHADER_LOD__";
        private const string OverdrawSubShaderPlaceholder = "__FX_OVERDRAW_SUBSHADER__";
        private const string DefaultCullPlaceholder = "__FX_DEFAULT_CULL__";
        private const string DefaultSrcBlendPlaceholder = "__FX_DEFAULT_SRC_BLEND__";
        private const string DefaultDstBlendPlaceholder = "__FX_DEFAULT_DST_BLEND__";
        private const string DefaultZWritePlaceholder = "__FX_DEFAULT_ZWRITE__";
        private const string DefaultFloorFadeHeightPlaceholder = "__FX_DEFAULT_FLOOR_FADE_HEIGHT__";
        private const string CustomHlslPlaceholder = "__FX_CUSTOM_HLSL__";
        private const string UserAliasMacrosPlaceholder = "__FX_USER_ALIAS_MACROS__";
        private const string UserAliasUndefsPlaceholder = "__FX_USER_ALIAS_UNDEFS__";
        private const string ShaderDefinesPlaceholder = "__FX_SHADER_DEFINES__";
        private const string DepthOpaqueIncludesPlaceholder = "__FX_DEPTH_OPAQUE_INCLUDES__";
        private const string VertCallPlaceholder = "__FX_VERT_CALL__";
        private const string FloorClipEvalPlaceholder = "__FX_FLOOR_CLIP_EVAL__";
        private const string FragEvalCallPlaceholder = "__FX_FRAG_EVAL_CALL__";
        private const string FragColorAlphaPlaceholder = "__FX_FRAG_COLOR_ALPHA_EXPR__";
        private const string FragReturnExprPlaceholder = "__FX_FRAG_RETURN_EXPR__";
        private const string LitOutputAlphaPlaceholder = "__FX_LIT_OUTPUT_ALPHA_EXPR__";
        private const string DarkCoreContrastPlaceholder = "__FX_DARK_CORE_CONTRAST_EXPR__";
        private const string RenderTypePlaceholder = "__FX_RENDER_TYPE__";
        private const string RenderQueuePlaceholder = "__FX_RENDER_QUEUE__";
        private const string BlendStatePlaceholder = "__FX_BLEND_STATE__";
        private const string BlendOpStatePlaceholder = "__FX_BLEND_OP_STATE__";
        private const string ColorMaskStatePlaceholder = "__FX_COLOR_MASK_STATE__";
        private const string OffsetStatePlaceholder = "__FX_OFFSET_STATE__";
        private const string ZWriteStatePlaceholder = "__FX_ZWRITE_STATE__";
        private const string ZTestStatePlaceholder = "__FX_ZTEST_STATE__";
        private const string CullStatePlaceholder = "__FX_CULL_STATE__";
        private const string UserPropertiesPlaceholder = "__FX_USER_PROPERTIES__";
        private const string UserCbufferPlaceholder = "__FX_USER_CBUFFER__";

        private const int MaxIncludeDepth = 8;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        private struct SourceLineOrigin {
            public string SourcePath;
            public int SourceLine;
        }

        internal sealed class ShaderBundleSection {
            public string SnippetName;
            public int HeaderLine;
            public int FirstSectionHeaderLine;
            public readonly List<(string Text, int SourceLine)> Lines = new List<(string Text, int SourceLine)>(64);
        }

        internal struct DiscoveredSnippetSource {
            public string FolderName;
            public string SnippetName;
            public string CustomShaderId;
            public string SourceAssetPath;
            public bool IsFromBundle;
            public int SectionStartLine;
        }

        private static readonly System.Text.RegularExpressions.Regex BundleShaderHeaderRegex = new System.Text.RegularExpressions.Regex(
            @"^\s*//\s*@Shader\s+(\S.*?)\s*$",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static readonly System.Text.RegularExpressions.Regex BundleShaderNameValidRegex = new System.Text.RegularExpressions.Regex(
            @"^[A-Za-z][A-Za-z0-9_-]{0,63}$",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        public static bool IsCustomShaderSourcePath(string assetPath) {
            if (string.IsNullOrWhiteSpace(assetPath)) {
                return false;
            }

            string norm = assetPath.Replace('\\', '/');
            return norm.EndsWith(SnippetExtension, StringComparison.OrdinalIgnoreCase) ||
                   norm.EndsWith(BundleExtension, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsBundleSourcePath(string assetPath) {
            if (string.IsNullOrWhiteSpace(assetPath)) {
                return false;
            }

            return assetPath.Replace('\\', '/').EndsWith(BundleExtension, StringComparison.OrdinalIgnoreCase);
        }

        public static string LoadTemplateSource() {
            string fullPath = Path.GetFullPath(TemplateAssetPath);
            if (!File.Exists(fullPath)) {
                throw new FxStudioBuildException(
                    $"Custom FX shader template missing at '{TemplateAssetPath}'.");
            }

            return File.ReadAllText(fullPath);
        }

        public static string LoadLitTemplateSource() {
            string fullPath = Path.GetFullPath(LitTemplateAssetPath);
            if (!File.Exists(fullPath)) {
                throw new FxStudioBuildException(
                    $"Custom FX Lit shader template missing at '{LitTemplateAssetPath}'.");
            }

            return File.ReadAllText(fullPath);
        }

        internal static List<ShaderBundleSection> ParseShaderSections(
            string bundleSource,
            string sourceLabel,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            var sections = new List<ShaderBundleSection>(4);
            string norm = NormalizeLineEndings(bundleSource);
            string[] lines = norm.Split('\n');

            var preludeLines = new List<(string Text, int SourceLine)>(32);
            ShaderBundleSection current = null;
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int firstSectionHeaderLine = int.MaxValue;

            for (int i = 0; i < lines.Length; i++) {
                int lineNum = i + 1;
                string line = lines[i];

                if (SharedCommonLineRegex.IsMatch(line)) {
                    if (current != null) {
                        AddCompileError(
                            sourceLabel,
                            lineNum,
                            "Directive '@SharedCommon' may only appear in the prelude before the first '// @Shader <Name>'.",
                            outErrors,
                            outStructuredMessages);
                    }

                    continue;
                }

                System.Text.RegularExpressions.Match headerMatch = BundleShaderHeaderRegex.Match(line);
                if (headerMatch.Success) {
                    if (firstSectionHeaderLine == int.MaxValue) {
                        firstSectionHeaderLine = lineNum;
                    }

                    string rawName = headerMatch.Groups[1].Value.Trim();
                    if (!BundleShaderNameValidRegex.IsMatch(rawName)) {
                        AddCompileError(
                            sourceLabel,
                            lineNum,
                            $"Invalid '@Shader' name '{rawName}'. Expected identifier matching ^[A-Za-z][A-Za-z0-9_-]{{0,63}}$.",
                            outErrors,
                            outStructuredMessages);
                        current = null;
                        continue;
                    }

                    if (!seenNames.Add(rawName)) {
                        AddCompileError(
                            sourceLabel,
                            lineNum,
                            $"Duplicate '// @Shader {rawName}' section in bundle '{sourceLabel}'.",
                            outErrors,
                            outStructuredMessages);
                        current = null;
                        continue;
                    }

                    current = new ShaderBundleSection {
                        SnippetName = rawName,
                        HeaderLine = lineNum,
                        FirstSectionHeaderLine = firstSectionHeaderLine
                    };
                    for (int p = 0; p < preludeLines.Count; p++) {
                        current.Lines.Add(preludeLines[p]);
                    }

                    sections.Add(current);
                    continue;
                }

                if (current == null) {
                    preludeLines.Add((line, lineNum));
                } else {
                    current.Lines.Add((line, lineNum));
                }
            }

            if (outErrors != null && preludeLines.Count > 0) {
                var preludeSb = new StringBuilder(preludeLines.Count * 32);
                int prevLine = 0;
                for (int p = 0; p < preludeLines.Count; p++) {
                    int targetLine = preludeLines[p].SourceLine;
                    while (prevLine + 1 < targetLine) {
                        preludeSb.Append('\n');
                        prevLine++;
                    }

                    preludeSb.Append(preludeLines[p].Text);
                    if (p + 1 < preludeLines.Count) {
                        preludeSb.Append('\n');
                        prevLine = targetLine;
                    }
                }

                ValidateSourcePatterns(preludeSb.ToString(), sourceLabel, outErrors, outStructuredMessages);
            }

            if (firstSectionHeaderLine != int.MaxValue) {
                for (int s = 0; s < sections.Count; s++) {
                    sections[s].FirstSectionHeaderLine = firstSectionHeaderLine;
                }
            }

            if (sections.Count == 0 && (outErrors == null || outErrors.Count == 0)) {
                AddCompileError(
                    sourceLabel,
                    1,
                    $"Shader bundle '{sourceLabel}' must declare at least one '// @Shader <SnippetName>' section.",
                    outErrors,
                    outStructuredMessages);
            }

            return sections;
        }

        private static ShaderBundleSection FindBundleSection(List<ShaderBundleSection> sections, string snippetName) {
            if (sections == null || string.IsNullOrWhiteSpace(snippetName)) {
                return null;
            }

            for (int i = 0; i < sections.Count; i++) {
                if (string.Equals(sections[i].SnippetName, snippetName, StringComparison.OrdinalIgnoreCase)) {
                    return sections[i];
                }
            }

            return null;
        }

        internal static List<DiscoveredSnippetSource> DiscoverFolderSnippets(
            string fxClassName,
            string fxFolderAssetPath,
            List<string> outErrors = null) {
            var discovered = new List<DiscoveredSnippetSource>(8);
            if (string.IsNullOrWhiteSpace(fxClassName) || string.IsNullOrWhiteSpace(fxFolderAssetPath)) {
                return discovered;
            }

            string fullFolder = Path.GetFullPath(fxFolderAssetPath);
            if (!Directory.Exists(fullFolder)) {
                return discovered;
            }

            string folderName = fxClassName.Trim();
            var seenIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string[] singleFiles = Directory.GetFiles(fullFolder, $"*{SnippetExtension}", SearchOption.AllDirectories);
            Array.Sort(singleFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < singleFiles.Length; i++) {
                string normFull = singleFiles[i].Replace('\\', '/');
                if (normFull.IndexOf($"/{GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                string fileName = Path.GetFileName(normFull);
                string snippetName = fileName.Substring(0, fileName.Length - SnippetExtension.Length);
                if (string.IsNullOrWhiteSpace(snippetName)) {
                    continue;
                }

                string assetPath = ToAssetRelativePath(normFull);
                string id = $"{folderName}/{snippetName}";
                if (seenIds.TryGetValue(id, out string existingPath)) {
                    outErrors?.Add($"Duplicate custom shader id '{id}' defined in both '{existingPath}' and '{assetPath}'.");
                    continue;
                }

                seenIds[id] = assetPath;
                discovered.Add(new DiscoveredSnippetSource {
                    FolderName = folderName,
                    SnippetName = snippetName,
                    CustomShaderId = id,
                    SourceAssetPath = assetPath,
                    IsFromBundle = false,
                    SectionStartLine = 1
                });
            }

            string[] bundleFiles = Directory.GetFiles(fullFolder, $"*{BundleExtension}", SearchOption.AllDirectories);
            Array.Sort(bundleFiles, StringComparer.OrdinalIgnoreCase);
            for (int b = 0; b < bundleFiles.Length; b++) {
                string normFull = bundleFiles[b].Replace('\\', '/');
                if (normFull.IndexOf($"/{GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                string assetPath = ToAssetRelativePath(normFull);
                string bundleSource = File.ReadAllText(bundleFiles[b]);
                var parseErrors = new List<string>();
                List<ShaderBundleSection> sections = ParseShaderSections(bundleSource, assetPath, parseErrors, outStructuredMessages: null);
                if (parseErrors.Count > 0) {
                    outErrors?.AddRange(parseErrors);
                }

                for (int s = 0; s < sections.Count; s++) {
                    ShaderBundleSection sec = sections[s];
                    string id = $"{folderName}/{sec.SnippetName}";
                    if (seenIds.TryGetValue(id, out string existingPath)) {
                        outErrors?.Add($"Duplicate custom shader id '{id}' defined in both '{existingPath}' and '{assetPath}' (line {sec.HeaderLine}).");
                        continue;
                    }

                    seenIds[id] = assetPath;
                    discovered.Add(new DiscoveredSnippetSource {
                        FolderName = folderName,
                        SnippetName = sec.SnippetName,
                        CustomShaderId = id,
                        SourceAssetPath = assetPath,
                        IsFromBundle = true,
                        SectionStartLine = sec.HeaderLine
                    });
                }
            }

            discovered.Sort((a, b) => string.Compare(a.CustomShaderId, b.CustomShaderId, StringComparison.OrdinalIgnoreCase));
            return discovered;
        }

        public static List<FxCustomShaderCompileResult> GenerateAndVerifyBundle(
            string fxClassName,
            string bundleAssetPath,
            bool updateCatalog = true) {
            InvalidateSnippetMetadataCache();
            var results = new List<FxCustomShaderCompileResult>();
            string normPath = (bundleAssetPath ?? string.Empty).Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(fxClassName)) {
                var errRes = new FxCustomShaderCompileResult { SnippetAssetPath = normPath };
                errRes.Errors.Add("fxClassName cannot be null or empty.");
                results.Add(errRes);
                return results;
            }

            string fullPath = Path.GetFullPath(normPath);
            if (!File.Exists(fullPath)) {
                var errRes = new FxCustomShaderCompileResult { SnippetAssetPath = normPath };
                errRes.Errors.Add($"Shader bundle file not found: '{normPath}'.");
                results.Add(errRes);
                return results;
            }

            string rawSource = File.ReadAllText(fullPath);
            var parseErrors = new List<string>();
            var parseMsgs = new List<FxShaderCompileMessage>();
            List<ShaderBundleSection> sections = ParseShaderSections(rawSource, normPath, parseErrors, parseMsgs);
            if (parseErrors.Count > 0 || sections.Count == 0) {
                var errRes = new FxCustomShaderCompileResult { SnippetAssetPath = normPath };
                errRes.Errors.AddRange(parseErrors);
                errRes.ShaderMessages.AddRange(parseMsgs);
                results.Add(errRes);
                if (updateCatalog) {
                    RebuildCatalogAsset(out _);
                }

                return results;
            }

            int firstHeaderLine = sections[0].FirstSectionHeaderLine;
            var prepared = new List<PreparedSnippetShader>(sections.Count);
            var toImport = new List<string>(sections.Count);
            for (int i = 0; i < sections.Count; i++) {
                ShaderBundleSection sec = sections[i];
                PreparedSnippetShader prep = PrepareAndWriteSnippetShader(
                    fxClassName,
                    normPath,
                    sec.SnippetName,
                    sec.Lines,
                    bundlePreludeEndLine: firstHeaderLine - 1);
                prepared.Add(prep);
                if (prep.ReadyForImport && prep.NeedsImport && !string.IsNullOrEmpty(prep.GeneratedShaderAssetPath)) {
                    toImport.Add(prep.GeneratedShaderAssetPath);
                }
            }

            if (toImport.Count > 0) {
                AssetDatabase.StartAssetEditing();
                try {
                    for (int i = 0; i < toImport.Count; i++) {
                        AssetDatabase.ImportAsset(toImport[i], ImportAssetOptions.ForceUpdate);
                    }
                } finally {
                    AssetDatabase.StopAssetEditing();
                }
            }

            for (int i = 0; i < prepared.Count; i++) {
                PreparedSnippetShader prep = prepared[i];
                if (prep.ReadyForImport) {
                    FinalizePreparedSnippetShader(prep, updateCatalog: false);
                }

                results.Add(prep.Result);
            }

            DeduplicateBundlePreludeDiagnostics(results, normPath, firstHeaderLine);

            if (updateCatalog) {
                RebuildCatalogAsset(out _);
            }

            return results;
        }

        private static void DeduplicateBundlePreludeDiagnostics(
            List<FxCustomShaderCompileResult> bundleResults,
            string bundleAssetPath,
            int firstSectionHeaderLine) {
            if (bundleResults == null || bundleResults.Count <= 1) {
                return;
            }

            var seenMsgKeys = new HashSet<string>(StringComparer.Ordinal);
            var seenErrorText = new HashSet<string>(StringComparer.Ordinal);
            var seenWarningText = new HashSet<string>(StringComparer.Ordinal);
            string normBundle = (bundleAssetPath ?? string.Empty).Replace('\\', '/');

            for (int r = 0; r < bundleResults.Count; r++) {
                FxCustomShaderCompileResult res = bundleResults[r];
                if (res == null || !string.Equals((res.SnippetAssetPath ?? string.Empty).Replace('\\', '/'), normBundle, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                for (int m = res.ShaderMessages.Count - 1; m >= 0; m--) {
                    FxShaderCompileMessage msg = res.ShaderMessages[m];
                    if (IsPreludeOrSharedMessage(msg, normBundle, firstSectionHeaderLine)) {
                        string key = $"{msg.Severity}|{msg.SnippetLine}|{msg.Details}|{msg.Message}";
                        if (!seenMsgKeys.Add(key)) {
                            res.ShaderMessages.RemoveAt(m);
                        }
                    }
                }

                for (int e = res.Errors.Count - 1; e >= 0; e--) {
                    string err = res.Errors[e];
                    if (IsPreludeOrSharedFormattedText(err, normBundle, firstSectionHeaderLine) &&
                        !seenErrorText.Add(err)) {
                        res.Errors.RemoveAt(e);
                    }
                }

                for (int w = res.Warnings.Count - 1; w >= 0; w--) {
                    string warn = res.Warnings[w];
                    if (IsPreludeOrSharedFormattedText(warn, normBundle, firstSectionHeaderLine) &&
                        !seenWarningText.Add(warn)) {
                        res.Warnings.RemoveAt(w);
                    }
                }
            }
        }

        private static bool IsPreludeOrSharedMessage(
            FxShaderCompileMessage msg,
            string normBundlePath,
            int firstSectionHeaderLine) {
            if (msg == null || msg.SnippetLine <= 0) {
                return false;
            }

            string details = (msg.Details ?? string.Empty).Replace('\\', '/');
            int pipeIdx = details.IndexOf(" | ", StringComparison.Ordinal);
            string srcPath = pipeIdx >= 0 ? details.Substring(0, pipeIdx) : details;
            bool isMainBundle = string.Equals(srcPath, normBundlePath, StringComparison.OrdinalIgnoreCase);
            if (!isMainBundle && srcPath.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                return true;
            }

            return isMainBundle && firstSectionHeaderLine > 0 && msg.SnippetLine < firstSectionHeaderLine;
        }

        private static bool IsPreludeOrSharedFormattedText(
            string text,
            string normBundlePath,
            int firstSectionHeaderLine) {
            if (string.IsNullOrEmpty(text)) {
                return false;
            }

            string needle = $"'{normBundlePath}' line ";
            int idx = text.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) {
                int start = idx + needle.Length;
                int end = start;
                while (end < text.Length && char.IsDigit(text[end])) {
                    end++;
                }

                if (end > start &&
                    int.TryParse(text.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out int lineNum)) {
                    return firstSectionHeaderLine > 0 && lineNum < firstSectionHeaderLine;
                }
            }

            int incIdx = text.IndexOf("snippet line ", StringComparison.OrdinalIgnoreCase);
            if (incIdx >= 0) {
                int start = incIdx + "snippet line ".Length;
                int end = start;
                while (end < text.Length && char.IsDigit(text[end])) {
                    end++;
                }

                if (end > start &&
                    int.TryParse(text.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out int lineNum)) {
                    return firstSectionHeaderLine > 0 && lineNum < firstSectionHeaderLine;
                }
            }

            return false;
        }

        public static FxCustomShaderCompileResult GenerateAndVerifySnippet(
            string fxClassName,
            string snippetAssetPath,
            bool updateCatalog = true) {
            string normPath = (snippetAssetPath ?? string.Empty).Replace('\\', '/');
            if (IsBundleSourcePath(normPath)) {
                List<FxCustomShaderCompileResult> bundleResults = GenerateAndVerifyBundle(fxClassName, normPath, updateCatalog);
                if (bundleResults.Count > 0) {
                    return bundleResults[0];
                }

                var emptyBundleRes = new FxCustomShaderCompileResult { SnippetAssetPath = normPath };
                emptyBundleRes.Errors.Add($"Shader bundle '{normPath}' contains no '// @Shader <Name>' sections.");
                return emptyBundleRes;
            }

            return GenerateAndVerifySnippetInternal(
                fxClassName,
                normPath,
                snippetNameOverride: null,
                bundleSectionLines: null,
                updateCatalog: updateCatalog,
                bundlePreludeEndLine: 0);
        }

        private static FxCustomShaderCompileResult GenerateAndVerifySnippetInternal(
            string fxClassName,
            string snippetAssetPath,
            string snippetNameOverride,
            List<(string Text, int SourceLine)> bundleSectionLines,
            bool updateCatalog,
            int bundlePreludeEndLine = 0) {
            InvalidateSnippetMetadataCache();
            PreparedSnippetShader prep = PrepareAndWriteSnippetShader(
                fxClassName,
                snippetAssetPath,
                snippetNameOverride,
                bundleSectionLines,
                bundlePreludeEndLine);

            if (!prep.ReadyForImport) {
                if (updateCatalog) {
                    RebuildCatalogAsset(out _);
                }

                return prep.Result;
            }

            if (prep.NeedsImport) {
                AssetDatabase.ImportAsset(
                    prep.GeneratedShaderAssetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }

            FinalizePreparedSnippetShader(prep, updateCatalog);
            return prep.Result;
        }

        private static PreparedSnippetShader PrepareAndWriteSnippetShader(
            string fxClassName,
            string snippetAssetPath,
            string snippetNameOverride,
            List<(string Text, int SourceLine)> bundleSectionLines,
            int bundlePreludeEndLine = 0) {
            var result = new FxCustomShaderCompileResult {
                SnippetAssetPath = (snippetAssetPath ?? string.Empty).Replace('\\', '/')
            };
            var prep = new PreparedSnippetShader {
                Result = result
            };

            if (string.IsNullOrWhiteSpace(fxClassName)) {
                result.Errors.Add("fxClassName cannot be null or empty.");
                return prep;
            }

            string fullSnippetPath = Path.GetFullPath(snippetAssetPath);
            if (!File.Exists(fullSnippetPath)) {
                result.Errors.Add($"Snippet file not found: '{snippetAssetPath}'.");
                return prep;
            }

            string fileName = Path.GetFileName(fullSnippetPath);
            string snippetName;
            if (!string.IsNullOrWhiteSpace(snippetNameOverride)) {
                snippetName = snippetNameOverride.Trim();
            } else {
                if (!fileName.EndsWith(SnippetExtension, StringComparison.OrdinalIgnoreCase)) {
                    result.Errors.Add($"Custom shader snippet '{snippetAssetPath}' must use extension '{SnippetExtension}' or '{BundleExtension}'.");
                    return prep;
                }

                snippetName = fileName.Substring(0, fileName.Length - SnippetExtension.Length);
            }

            if (string.IsNullOrWhiteSpace(snippetName)) {
                result.Errors.Add($"Invalid custom shader snippet name in '{snippetAssetPath}'.");
                return prep;
            }

            string folderName = fxClassName.Trim();
            string customShaderId = $"{folderName}/{snippetName}";
            string unityShaderName = $"{CustomShaderRegistry.CustomShaderPrefix}{customShaderId}";
            string generatedShaderAssetPath = GetGeneratedShaderAssetPath(folderName, snippetName);

            result.CustomShaderId = customShaderId;
            result.ShaderName = unityShaderName;
            result.GeneratedShaderAssetPath = generatedShaderAssetPath;

            List<string> expandedLines;
            List<SourceLineOrigin> lineOrigins;
            if (bundleSectionLines != null) {
                ExpandIncludesFromLines(
                    bundleSectionLines,
                    result.SnippetAssetPath,
                    out expandedLines,
                    out lineOrigins,
                    result.Errors,
                    result.ShaderMessages);
            } else {
                string snippetSource = File.ReadAllText(fullSnippetPath);
                ExpandIncludes(
                    snippetSource,
                    result.SnippetAssetPath,
                    out expandedLines,
                    out lineOrigins,
                    result.Errors,
                    result.ShaderMessages);
            }

            string expandedSource = string.Join("\n", expandedLines);
            SnippetDirectives directives = ValidateExpandedSourceInternal(
                expandedLines,
                lineOrigins,
                expandedSource,
                result.SnippetAssetPath,
                result.Errors,
                result.ShaderMessages,
                out string strippedExpanded,
                outWarnings: result.Warnings,
                snippetNameOverride: snippetName,
                bundlePreludeEndLine: bundlePreludeEndLine);

            if (result.Errors.Count > 0) {
                return prep;
            }

            string templateSource = directives.IsLit ? LoadLitTemplateSource() : LoadTemplateSource();
            string preparedTemplate = BuildPreparedTemplate(templateSource, unityShaderName, snippetName, in directives, strippedExpanded);
            int insertLine1 = FindSnippetInsertLine(preparedTemplate);
            int insertLine2Raw = FindSecondSnippetInsertLine(preparedTemplate, insertLine1);
            int insertLine2 = insertLine2Raw > 0
                ? insertLine2Raw + Math.Max(0, expandedLines.Count - 1)
                : 0;

            string shaderSource = preparedTemplate.Replace(CustomHlslPlaceholder, expandedSource);
            string sourceHash = ComputeSourceHash(expandedSource, templateSource, directives.Lighting, directives.FlatShading, directives.SurfaceMode);
            shaderSource = $"{NormalizeLineEndings(shaderSource).TrimEnd()}\n// fx_source_hash: {sourceHash}\n";
            string fullGeneratedPath = Path.GetFullPath(generatedShaderAssetPath);
            string generatedDir = Path.GetDirectoryName(fullGeneratedPath);
            if (!string.IsNullOrEmpty(generatedDir)) {
                Directory.CreateDirectory(generatedDir);
            }

            bool wroteFile = WriteTextIfChanged(fullGeneratedPath, shaderSource);
            prep.ReadyForImport = true;
            prep.NeedsImport = wroteFile || AssetDatabase.LoadAssetAtPath<Shader>(generatedShaderAssetPath) == null;
            prep.GeneratedShaderAssetPath = generatedShaderAssetPath;
            prep.UnityShaderName = unityShaderName;
            prep.CustomShaderId = customShaderId;
            prep.InsertLine1 = insertLine1;
            prep.InsertLine2 = insertLine2;
            prep.LineOrigins = lineOrigins;
            return prep;
        }

        private static void FinalizePreparedSnippetShader(PreparedSnippetShader prep, bool updateCatalog) {
            FxCustomShaderCompileResult result = prep.Result;
            string generatedShaderAssetPath = prep.GeneratedShaderAssetPath;
            string unityShaderName = prep.UnityShaderName;
            string customShaderId = prep.CustomShaderId;
            int insertLine1 = prep.InsertLine1;
            int insertLine2 = prep.InsertLine2;
            List<SourceLineOrigin> lineOrigins = prep.LineOrigins;

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(generatedShaderAssetPath);
            if (shader == null) {
                AssetDatabase.ImportAsset(
                    generatedShaderAssetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                shader = AssetDatabase.LoadAssetAtPath<Shader>(generatedShaderAssetPath);
            }

            if (shader == null) {
                string importFail = $"Unity failed to import generated shader at '{generatedShaderAssetPath}'.";
                result.Errors.Add(importFail);
                result.ShaderMessages.Add(new FxShaderCompileMessage {
                    Severity = "Error",
                    Line = 0,
                    SnippetLine = 0,
                    Message = importFail,
                    Details = generatedShaderAssetPath
                });
                if (updateCatalog) {
                    RebuildCatalogAsset(out _);
                }

                return;
            }

            ShaderMessage[] messages = ShaderUtil.GetShaderMessages(shader);
            if (messages != null) {
                var seenKeys = new HashSet<string>(StringComparer.Ordinal);
                for (int m = 0; m < messages.Length; m++) {
                    ShaderMessage msg = messages[m];
                    int snippetLine = 0;
                    string mappedSourcePath = result.SnippetAssetPath;
                    if (insertLine1 > 0 && msg.line >= insertLine1 && msg.line < insertLine1 + lineOrigins.Count) {
                        SourceLineOrigin origin = lineOrigins[msg.line - insertLine1];
                        snippetLine = origin.SourceLine;
                        mappedSourcePath = origin.SourcePath ?? result.SnippetAssetPath;
                    } else if (insertLine2 > 0 && msg.line >= insertLine2 && msg.line < insertLine2 + lineOrigins.Count) {
                        SourceLineOrigin origin = lineOrigins[msg.line - insertLine2];
                        snippetLine = origin.SourceLine;
                        mappedSourcePath = origin.SourcePath ?? result.SnippetAssetPath;
                    }

                    string dedupKey = $"{msg.severity}:{snippetLine}:{mappedSourcePath}:{msg.message}";
                    if (!seenKeys.Add(dedupKey)) {
                        continue;
                    }

                    string lineInfo;
                    if (snippetLine > 0) {
                        string originName = string.Equals(mappedSourcePath, result.SnippetAssetPath, StringComparison.OrdinalIgnoreCase)
                            ? "snippet"
                            : Path.GetFileName(mappedSourcePath);
                        lineInfo = $"{originName} line {snippetLine} (generated line {msg.line}): ";
                    } else if (msg.line > 0) {
                        lineInfo = $"line {msg.line}: ";
                    } else {
                        lineInfo = string.Empty;
                    }

                    string formatted = $"[{unityShaderName}] {lineInfo}{msg.message}";
                    if (!string.IsNullOrEmpty(msg.messageDetails)) {
                        formatted += $" ({msg.messageDetails})";
                    }

                    string severityStr = msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error
                        ? "Error"
                        : "Warning";

                    string details = !string.IsNullOrEmpty(msg.messageDetails)
                        ? $"{mappedSourcePath} | {msg.messageDetails}"
                        : mappedSourcePath;

                    result.ShaderMessages.Add(new FxShaderCompileMessage {
                        Severity = severityStr,
                        Line = msg.line,
                        SnippetLine = snippetLine,
                        Message = msg.message ?? string.Empty,
                        Details = details
                    });

                    if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) {
                        result.Errors.Add(formatted);
                    } else if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Warning) {
                        result.Warnings.Add(formatted);
                    }
                }
            }

            if (ShaderUtil.ShaderHasError(shader) && result.Errors.Count == 0) {
                string genericErr = $"Shader '{unityShaderName}' reported compilation errors.";
                result.Errors.Add(genericErr);
                result.ShaderMessages.Add(new FxShaderCompileMessage {
                    Severity = "Error",
                    Line = 0,
                    SnippetLine = 0,
                    Message = genericErr,
                    Details = generatedShaderAssetPath
                });
            }

            result.CompiledShader = shader;
            result.Success = result.Errors.Count == 0;

            if (result.Success) {
                CustomShaderRegistry.RegisterShader(customShaderId, shader);
            }

            if (updateCatalog) {
                RebuildCatalogAsset(out _);
            }
        }

        private static string BuildPreparedTemplate(
            string templateSource,
            string unityShaderName,
            string snippetName,
            in SnippetDirectives directives,
            string strippedExpanded) {
            bool hasVertV2 = EvaluateVertV2Regex.IsMatch(strippedExpanded);
            bool isPremultiplied = directives.IsSrcBlendOne && !directives.IsBlendOpaque;

            string zWriteState;
            string defaultZWrite;
            if (string.Equals(directives.ZWrite, "On", StringComparison.OrdinalIgnoreCase)) {
                zWriteState = "On";
                defaultZWrite = "1";
            } else if (string.Equals(directives.ZWrite, "Off", StringComparison.OrdinalIgnoreCase)) {
                zWriteState = "Off";
                defaultZWrite = "0";
            } else if (directives.IsBlendOpaque) {
                zWriteState = "On";
                defaultZWrite = "1";
            } else {
                zWriteState = "[_ZWrite]";
                defaultZWrite = "0";
            }

            string cullState = string.Equals(directives.Cull, "Auto", StringComparison.OrdinalIgnoreCase)
                ? "[_CullMode]"
                : directives.Cull;

            string defaultCull;
            if (string.Equals(directives.Cull, "Back", StringComparison.OrdinalIgnoreCase)) {
                defaultCull = "2";
            } else if (string.Equals(directives.Cull, "Front", StringComparison.OrdinalIgnoreCase)) {
                defaultCull = "1";
            } else if (string.Equals(directives.Cull, "Off", StringComparison.OrdinalIgnoreCase)) {
                defaultCull = "0";
            } else if (directives.IsLit || directives.IsBlendOpaque || IsVolumetric3DSnippetName(snippetName)) {
                defaultCull = "2";
            } else {
                defaultCull = "0";
            }

            string offsetState = string.Format(
                CultureInfo.InvariantCulture,
                "{0}, {1}",
                FormatShaderFloat(directives.OffsetFactor),
                FormatShaderFloat(directives.OffsetUnits));

            var definesSb = new StringBuilder(256);
            definesSb.Append("#define FX_IS_ADDITIVE ").Append(directives.IsBlendAdditive ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_IS_MULTIPLY ").Append(directives.IsBlendMultiply ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_BLEND_IS_AUTO ").Append(directives.IsBlendAuto ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_SRC_BLEND_ONE ").Append(isPremultiplied ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_REQUIRE_DEPTH ").Append(directives.RequireDepth ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_REQUIRE_OPAQUE ").Append(directives.RequireOpaque ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_LIT_MODE ").Append(directives.IsLit ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_LIT_OPAQUE ").Append(directives.IsLit && directives.IsBlendOpaque ? "1" : "0").Append('\n');
            definesSb.Append("            #define FX_SURFACE_MODE_PBR ").Append(directives.IsSurfacePbr ? "1" : "0");
            if (directives.IsFlatShading) {
                definesSb.Append("\n            #define FX_FLAT_SHADING 1");
            }

            var depthOpaqueSb = new StringBuilder(128);
            if (directives.RequireDepth) {
                depthOpaqueSb.Append("#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl\"");
            }

            if (directives.RequireOpaque) {
                if (depthOpaqueSb.Length > 0) {
                    depthOpaqueSb.Append("\n            ");
                }

                depthOpaqueSb.Append("#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl\"");
            }

            string vertCall;
            if (!hasVertV2) {
                vertCall = string.Empty;
            } else {
                vertCall =
                    "half4 instColorV = (half4)UNITY_ACCESS_INSTANCED_PROP(FxPerInstance, _InstanceColor);\n" +
                    "                half4 instDataV = (half4)UNITY_ACCESS_INSTANCED_PROP(FxPerInstance, _InstanceData);\n" +
                    "                half isArrayInstV = step(0.5h, instDataV.w);\n" +
                    "                float vertProgress = lerp((float)_FxProgress, (float)instDataV.x, (float)isArrayInstV);\n" +
                    "                float3 origPosOSV = posOS;\n" +
                    "                float3 origPosWSV = TransformObjectToWorld(posOS);\n" +
                    "                float3 origNormalWSV = TransformObjectToWorldNormal(safeNormalOS);\n" +
                    "                float3 origTangentWSV = FxSafeNormalize(TransformObjectToWorldDir(tangentOS.xyz), float3(1.0, 0.0, 0.0));\n" +
                    "                FxVertInput fxVertIn;\n" +
                    "                fxVertIn.positionOS = posOS;\n" +
                    "                fxVertIn.positionWS = origPosWSV;\n" +
                    "                fxVertIn.normalOS = safeNormalOS;\n" +
                    "                fxVertIn.normalWS = origNormalWSV;\n" +
                    "                fxVertIn.tangentOS = tangentOS;\n" +
                    "                fxVertIn.tangentWS = origTangentWSV;\n" +
                    "                fxVertIn.uv = vertUv;\n" +
                    "                fxVertIn.uv2 = vertUv2;\n" +
                    "                fxVertIn.uv3 = vertUv3;\n" +
                    "                fxVertIn.vertexColor = vertColor;\n" +
                    "                fxVertIn.instColor = instColorV;\n" +
                    "                fxVertIn.instData = instDataV;\n" +
                    "                fxVertIn.fxTime = _FxTime;\n" +
                    "                fxVertIn.progress = vertProgress;\n" +
                    "                fxVertIn.custom0 = custom0;\n" +
                    "                fxVertIn.custom1 = custom1;\n" +
                    "                EvaluateCustomFxVert(fxVertIn);\n" +
                    "                if (length(fxVertIn.positionOS - origPosOSV) > 1e-4) {\n" +
                    "                    posOS = fxVertIn.positionOS;\n" +
                    "                }\n" +
                    "                if (length(fxVertIn.positionWS - origPosWSV) > 1e-4) {\n" +
                    "                    fxWsPosEdited = true;\n" +
                    "                    fxVertPosWS = fxVertIn.positionWS;\n" +
                    "                }\n" +
                    "                safeNormalOS = FxSafeNormalize(fxVertIn.normalOS, float3(0.0, 1.0, 0.0));\n" +
                    "                if (length(fxVertIn.normalWS - origNormalWSV) > 1e-4) {\n" +
                    "                    fxWsNormalEdited = true;\n" +
                    "                    fxVertNormalWS = fxVertIn.normalWS;\n" +
                    "                }\n" +
                    "                tangentOS = fxVertIn.tangentOS;\n" +
                    "                if (length(fxVertIn.tangentWS - origTangentWSV) > 1e-4) {\n" +
                    "                    fxWsTangentEdited = true;\n" +
                    "                    fxVertTangentWS = fxVertIn.tangentWS;\n" +
                    "                }\n" +
                    "                vertUv = fxVertIn.uv;\n" +
                    "                vertUv2 = fxVertIn.uv2;\n" +
                    "                vertUv3 = fxVertIn.uv3;\n" +
                    "                vertColor = fxVertIn.vertexColor;\n" +
                    "                custom0 = fxVertIn.custom0;\n" +
                    "                custom1 = fxVertIn.custom1;";
            }

            bool effectiveSoftFloor = directives.ResolveEffectiveSoftFloorClip(snippetName);
            string floorClipEval = effectiveSoftFloor
                ? "float fxFloorDelta = input.positionWS.y - _FloorWorldY;\n                clip(fxFloorDelta);\n                half floorFade = saturate(smoothstep(0.0h, max(_FloorFadeHeight, 0.001h), (half)fxFloorDelta));"
                : "clip(input.positionWS.y - _FloorWorldY);\n                half floorFade = 1.0h;";

            bool manualVertexColor = !string.Equals(directives.VertexColor, "Auto", StringComparison.OrdinalIgnoreCase);
            bool manualAlphaMode = string.Equals(directives.AlphaMode, "Manual", StringComparison.OrdinalIgnoreCase);

            string fragEvalCall;
            string fragColorAlphaExpr;
            string darkCoreContrastExpr;

            if (directives.IsLit) {
                string fragInputInit =
                    "FxFragInput fxIn;\n" +
                    "                fxIn.positionOS = input.positionOS;\n" +
                    "                fxIn.positionWS = input.positionWS;\n" +
                    "                fxIn.positionCS = input.positionCS;\n" +
                    "                fxIn.screenUV = GetNormalizedScreenSpaceUV(input.positionCS);\n" +
                    "                fxIn.normalOS = localNormal;\n" +
                    "                fxIn.normalWS = worldNormal;\n" +
                    "                fxIn.tangentWS = worldTangent;\n" +
                    "                fxIn.uv = input.uv;\n" +
                    "                fxIn.uv2 = input.uv2;\n" +
                    "                fxIn.uv3 = input.uv3;\n" +
                    "                fxIn.vertexColor = (half4)input.color;\n" +
                    "                fxIn.instColor = instColor;\n" +
                    "                fxIn.instData = instData;\n" +
                    "                fxIn.isFrontFace = IS_FRONT_VFACE(facing, true, false);\n" +
                    "                fxIn.viewDir = viewDir;\n" +
                    "                fxIn.fxTime = _FxTime;\n" +
                    "                fxIn.progress = effectiveProgress;\n" +
                    "                fxIn.custom0 = input.custom0;\n" +
                    "                fxIn.custom1 = input.custom1;\n";

                if (directives.IsSurfacePbr) {
                    fragEvalCall =
                        fragInputInit +
                        "                FxPbrSurface fxPbr;\n" +
                        "                fxPbr.albedo = _MidColor.rgb;\n" +
                        "                fxPbr.alpha = 1.0h;\n" +
                        "                fxPbr.metallic = _Metallic;\n" +
                        "                fxPbr.smoothness = _Smoothness;\n" +
                        "                fxPbr.occlusion = _OcclusionStrength;\n" +
                        "                fxPbr.emission = _EmissionColor.rgb;\n" +
                        "                fxPbr.normalWS = worldNormal;\n" +
                        "                EvaluateCustomFxPbr(fxIn, fxPbr);\n" +
                        "                half3 pbrAlbedo = max(fxPbr.albedo, (half3)0.0h);\n" +
                        "                half pbrAlpha = saturate(fxPbr.alpha);\n" +
                        "                half pbrMetallic = fxPbr.metallic;\n" +
                        "                half pbrSmoothness = fxPbr.smoothness;\n" +
                        "                half pbrOcclusion = fxPbr.occlusion;\n" +
                        "                half3 pbrEmission = fxPbr.emission;\n" +
                        "                float3 pbrNormalWS = fxPbr.normalWS;";
                } else {
                    fragEvalCall =
                        fragInputInit +
                        "                half4 customOut = EvaluateCustomFx(fxIn);\n" +
                        "                half3 pbrAlbedo = max(customOut.rgb, (half3)0.0h);\n" +
                        "                half pbrAlpha = saturate(customOut.a);\n" +
                        "                half pbrMetallic = _Metallic;\n" +
                        "                half pbrSmoothness = _Smoothness;\n" +
                        "                half pbrOcclusion = _OcclusionStrength;\n" +
                        "                half3 pbrEmission = _EmissionColor.rgb;\n" +
                        "                float3 pbrNormalWS = worldNormal;";
                }

                string litRgbExpr = manualVertexColor
                    ? string.Empty
                    : "pbrAlbedo *= (half3)input.color.rgb;\n                ";
                string litAlphaExpr;
                if (directives.IsBlendOpaque || (manualVertexColor && manualAlphaMode)) {
                    litAlphaExpr = "half finalAlpha = pbrAlpha;";
                } else if (manualVertexColor) {
                    litAlphaExpr = "half finalAlpha = saturate(pbrAlpha * effectiveAlpha);";
                } else if (manualAlphaMode) {
                    litAlphaExpr = "half finalAlpha = saturate(pbrAlpha * (half)input.color.a);";
                } else {
                    litAlphaExpr = "half finalAlpha = saturate(pbrAlpha * (half)input.color.a * effectiveAlpha);";
                }

                fragColorAlphaExpr = litRgbExpr + litAlphaExpr;
                darkCoreContrastExpr = string.Empty;
            } else {
                fragEvalCall =
                    "FxFragInput fxIn;\n" +
                    "                fxIn.positionOS = input.positionOS;\n" +
                    "                fxIn.positionWS = input.positionWS;\n" +
                    "                fxIn.positionCS = input.positionCS;\n" +
                    "                fxIn.screenUV = GetNormalizedScreenSpaceUV(input.positionCS);\n" +
                    "                fxIn.normalOS = localNormal;\n" +
                    "                fxIn.normalWS = worldNormal;\n" +
                    "                fxIn.tangentWS = worldTangent;\n" +
                    "                fxIn.uv = input.uv;\n" +
                    "                fxIn.uv2 = input.uv2;\n" +
                    "                fxIn.uv3 = input.uv3;\n" +
                    "                fxIn.vertexColor = (half4)input.color;\n" +
                    "                fxIn.instColor = instColor;\n" +
                    "                fxIn.instData = instData;\n" +
                    "                fxIn.isFrontFace = IS_FRONT_VFACE(facing, true, false);\n" +
                    "                fxIn.viewDir = viewDir;\n" +
                    "                fxIn.fxTime = _FxTime;\n" +
                    "                fxIn.progress = effectiveProgress;\n" +
                    "                fxIn.custom0 = input.custom0;\n" +
                    "                fxIn.custom1 = input.custom1;\n" +
                    "                half4 customOut = EvaluateCustomFx(fxIn);";

                if (isPremultiplied) {
                    if (manualVertexColor && manualAlphaMode) {
                        fragColorAlphaExpr =
                            "half3 finalRgb = max(customOut.rgb, (half3)0.0h);\n" +
                            "                half finalAlpha = saturate(customOut.a);";
                    } else if (manualVertexColor) {
                        fragColorAlphaExpr =
                            "half3 finalRgb = max(customOut.rgb, (half3)0.0h) * effectiveAlpha;\n" +
                            "                half finalAlpha = saturate(customOut.a * effectiveAlpha);";
                    } else if (manualAlphaMode) {
                        fragColorAlphaExpr =
                            "half3 finalRgb = max(customOut.rgb, (half3)0.0h) * (half3)input.color.rgb * (half)input.color.a;\n" +
                            "                half finalAlpha = saturate(customOut.a * (half)input.color.a);";
                    } else {
                        fragColorAlphaExpr =
                            "half premulScale = (half)input.color.a * effectiveAlpha;\n" +
                            "                half3 finalRgb = max(customOut.rgb, (half3)0.0h) * (half3)input.color.rgb * premulScale;\n" +
                            "                half finalAlpha = saturate(customOut.a * premulScale);";
                    }
                } else {
                    string rgbLine = manualVertexColor
                        ? "half3 finalRgb = max(customOut.rgb, (half3)0.0h);"
                        : "half3 finalRgb = max(customOut.rgb, (half3)0.0h) * (half3)input.color.rgb;";

                    string alphaLine;
                    if (manualVertexColor && manualAlphaMode) {
                        alphaLine = "half finalAlpha = saturate(customOut.a);";
                    } else if (manualVertexColor) {
                        alphaLine = "half finalAlpha = saturate(customOut.a * effectiveAlpha);";
                    } else if (manualAlphaMode) {
                        alphaLine = "half finalAlpha = saturate(customOut.a * (half)input.color.a);";
                    } else {
                        alphaLine = "half finalAlpha = saturate(customOut.a * (half)input.color.a * effectiveAlpha);";
                    }

                    fragColorAlphaExpr = rgbLine + "\n                " + alphaLine;
                    if (directives.IsBlendAuto && !(manualVertexColor && manualAlphaMode)) {
                        string runtimePremulFactor;
                        if (manualVertexColor) {
                            runtimePremulFactor = "effectiveAlpha";
                        } else if (manualAlphaMode) {
                            runtimePremulFactor = "(half)input.color.a";
                        } else {
                            runtimePremulFactor = "((half)input.color.a * effectiveAlpha)";
                        }

                        fragColorAlphaExpr +=
                            "\n                if (FxIsPremultipliedBlend()) {\n" +
                            $"                    finalRgb *= {runtimePremulFactor};\n" +
                            "                }";
                    }
                }

                if (directives.IsBlendMultiply || string.Equals(directives.DarkCoreContrast, "Off", StringComparison.OrdinalIgnoreCase)) {
                    darkCoreContrastExpr = string.Empty;
                } else {
                    darkCoreContrastExpr =
                        "if (!FxIsAdditiveBlend() && !FxIsMultiplyBlend() && _DarkCoreContrast > 0.001h) {\n" +
                        "                    half3 deepEdge = _EdgeColor.rgb * (1.0h - _DarkCoreContrast * 0.65h);\n" +
                        "                    half3 contrastBaseRgb = finalRgb;\n" +
                        "#if FX_SRC_BLEND_ONE\n" +
                        "                    contrastBaseRgb = finalAlpha > 0.001h ? (finalRgb / finalAlpha) : half3(0.0h, 0.0h, 0.0h);\n" +
                        "                    deepEdge *= finalAlpha;\n" +
                        "#else\n" +
                        "                    if (FxIsPremultipliedBlend()) {\n" +
                        "                        contrastBaseRgb = finalAlpha > 0.001h ? (finalRgb / finalAlpha) : half3(0.0h, 0.0h, 0.0h);\n" +
                        "                        deepEdge *= finalAlpha;\n" +
                        "                    }\n" +
                        "#endif\n" +
                        "                    half lum = dot(contrastBaseRgb, half3(0.299h, 0.587h, 0.114h));\n" +
                        "                    half coreApprox = saturate(lum / max(_HdrIntensity, 0.5h));\n" +
                        "                    finalRgb = lerp(finalRgb, deepEdge, _DarkCoreContrast * (1.0h - coreApprox) * 0.45h);\n" +
                        "                }";
                }
            }

            BuildUserUniformBlocks(
                directives.Uniforms,
                out string userPropsText,
                out string userCbufferText,
                out string userAliasMacrosText,
                out string userAliasUndefsText);

            string prepared = templateSource
                .Replace(ShaderNamePlaceholder, unityShaderName)
                .Replace(DefaultCullPlaceholder, defaultCull)
                .Replace(DefaultSrcBlendPlaceholder, ((int)directives.DefaultSrcBlend).ToString(CultureInfo.InvariantCulture))
                .Replace(DefaultDstBlendPlaceholder, ((int)directives.DefaultDstBlend).ToString(CultureInfo.InvariantCulture))
                .Replace(DefaultZWritePlaceholder, defaultZWrite)
                .Replace(DefaultFloorFadeHeightPlaceholder, FormatShaderFloat(directives.FloorFadeHeight))
                .Replace(RenderTypePlaceholder, directives.RenderType)
                .Replace(RenderQueuePlaceholder, directives.Queue)
                .Replace(BlendStatePlaceholder, directives.BlendState)
                .Replace(BlendOpStatePlaceholder, directives.BlendOp)
                .Replace(ColorMaskStatePlaceholder, directives.ColorMask)
                .Replace(OffsetStatePlaceholder, offsetState)
                .Replace(ZWriteStatePlaceholder, zWriteState)
                .Replace(ZTestStatePlaceholder, directives.ZTest)
                .Replace(CullStatePlaceholder, cullState)
                .Replace(ShaderDefinesPlaceholder, definesSb.ToString())
                .Replace(DepthOpaqueIncludesPlaceholder, depthOpaqueSb.ToString())
                .Replace(VertCallPlaceholder, vertCall)
                .Replace(FloorClipEvalPlaceholder, floorClipEval)
                .Replace(FragEvalCallPlaceholder, fragEvalCall)
                .Replace(FragColorAlphaPlaceholder, fragColorAlphaExpr)
                .Replace(DarkCoreContrastPlaceholder, darkCoreContrastExpr)
                .Replace(UserPropertiesPlaceholder, userPropsText)
                .Replace(UserCbufferPlaceholder, userCbufferText)
                .Replace(UserAliasMacrosPlaceholder, userAliasMacrosText)
                .Replace(UserAliasUndefsPlaceholder, userAliasUndefsText);

            string overdrawSubShader = directives.IsLit
                ? BuildLitOverdrawSubShaderFromPrepared(in directives, cullState, offsetState)
                : BuildOverdrawSubShaderFromPrepared(prepared, in directives, zWriteState, isPremultiplied);

            string beautyReturnExpr;
            if (directives.IsBlendMultiply) {
                beautyReturnExpr =
                    "half3 mulRgb = lerp(half3(1.0h, 1.0h, 1.0h), saturate(finalRgb), saturate(finalAlpha));\n" +
                    "                return half4(mulRgb, 1.0h);";
            } else if (directives.IsBlendAuto) {
                beautyReturnExpr =
                    "if (FxIsMultiplyBlend()) {\n" +
                    "                    half3 mulRgb = lerp(half3(1.0h, 1.0h, 1.0h), saturate(finalRgb), saturate(finalAlpha));\n" +
                    "                    return half4(mulRgb, 1.0h);\n" +
                    "                }\n" +
                    "                return half4(finalRgb, finalAlpha);";
            } else {
                beautyReturnExpr = "return half4(finalRgb, finalAlpha);";
            }

            string litOutputAlphaExpr = directives.IsBlendOpaque ? "1.0h" : "finalAlpha";

            return prepared
                .Replace(SubShaderLodPlaceholder, "LOD 200")
                .Replace(FragReturnExprPlaceholder, beautyReturnExpr)
                .Replace(LitOutputAlphaPlaceholder, litOutputAlphaExpr)
                .Replace(OverdrawSubShaderPlaceholder, overdrawSubShader);
        }

        private static string BuildLitOverdrawSubShaderFromPrepared(
            in SnippetDirectives directives,
            string cullState,
            string offsetState) {
            bool isOpaque = directives.IsBlendOpaque;
            string renderType = isOpaque ? "Opaque" : "Transparent";
            string queue = isOpaque ? "Geometry" : "Transparent";
            string blend = isOpaque ? "One Zero" : "One One";
            string zWrite = isOpaque ? "On" : "Off";

            string returnExpr;
            if (isOpaque) {
                returnExpr = "return half4(0.0h, 0.0h, 0.0h, 1.0h);";
            } else if (directives.IsBlendMultiply) {
                returnExpr = "return half4(0.0h, 0.0h, 0.0h, 0.0h);";
            } else if (directives.IsBlendAuto) {
                returnExpr =
                    "if (FxIsMultiplyBlend() || (_SrcBlend > 0.5h && _SrcBlend < 1.5h && _DstBlend < 0.5h)) {\n" +
                    "                    return half4(0.0h, 0.0h, 0.0h, 0.0h);\n" +
                    "                }\n" +
                    "                return half4((half)(1.0 / 32.0), (half)(1.0 / 32.0), (half)(1.0 / 32.0), 0.0h);";
            } else {
                returnExpr = "return half4((half)(1.0 / 32.0), (half)(1.0 / 32.0), (half)(1.0 / 32.0), 0.0h);";
            }

            var sb = new StringBuilder(1024);
            sb.Append("\n    SubShader {\n");
            sb.Append("        LOD 100\n");
            sb.Append("        Tags {\n");
            sb.Append("            \"RenderType\" = \"").Append(renderType).Append("\"\n");
            sb.Append("            \"Queue\" = \"").Append(queue).Append("\"\n");
            sb.Append("            \"RenderPipeline\" = \"UniversalPipeline\"\n");
            sb.Append("            \"UniversalMaterialType\" = \"Lit\"\n");
            sb.Append("            \"IgnoreProjector\" = \"True\"\n");
            sb.Append("        }\n\n");
            sb.Append("        Pass {\n");
            sb.Append("            Name \"FxStudioCustomOverdraw\"\n");
            sb.Append("            Blend ").Append(blend).Append('\n');
            sb.Append("            BlendOp Add\n");
            sb.Append("            ColorMask RGBA\n");
            sb.Append("            Offset ").Append(offsetState).Append('\n');
            sb.Append("            ZWrite ").Append(zWrite).Append('\n');
            sb.Append("            ZTest LEqual\n");
            sb.Append("            Cull ").Append(cullState).Append("\n\n");
            sb.Append("            HLSLPROGRAM\n");
            sb.Append("            #pragma vertex Vert\n");
            sb.Append("            #pragma fragment Frag\n");
            sb.Append("            #pragma multi_compile_instancing\n");
            // Shader-scope HLSLINCLUDE provides defines, URP includes, UnityPerMaterial CBUFFER,
            // CustomTypes, CustomStdLib, user HLSL, and FxEvaluateLitVertexTransform to all SubShaders.
            sb.Append("            Varyings Vert(Attributes input) {\n");
            sb.Append("                Varyings output = (Varyings)0;\n");
            sb.Append("                UNITY_SETUP_INSTANCE_ID(input);\n");
            sb.Append("                UNITY_TRANSFER_INSTANCE_ID(input, output);\n");
            sb.Append("                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);\n");
            sb.Append("                float3 posOS;\n");
            sb.Append("                float3 posWS;\n");
            sb.Append("                float4 posCS;\n");
            sb.Append("                float3 safeNormalOS;\n");
            sb.Append("                float3 normalWS;\n");
            sb.Append("                float3 safeTangentWS;\n");
            sb.Append("                float2 vertUv;\n");
            sb.Append("                float4 vertUv2;\n");
            sb.Append("                float4 vertUv3;\n");
            sb.Append("                half4 vertColor;\n");
            sb.Append("                float4 custom0;\n");
            sb.Append("                float4 custom1;\n");
            sb.Append("                FxEvaluateLitVertexTransform(\n");
            sb.Append("                    input,\n");
            sb.Append("                    posOS,\n");
            sb.Append("                    posWS,\n");
            sb.Append("                    posCS,\n");
            sb.Append("                    safeNormalOS,\n");
            sb.Append("                    normalWS,\n");
            sb.Append("                    safeTangentWS,\n");
            sb.Append("                    vertUv,\n");
            sb.Append("                    vertUv2,\n");
            sb.Append("                    vertUv3,\n");
            sb.Append("                    vertColor,\n");
            sb.Append("                    custom0,\n");
            sb.Append("                    custom1);\n");
            sb.Append("                output.positionCS = posCS;\n");
            sb.Append("                output.positionWS = posWS;\n");
            sb.Append("                return output;\n");
            sb.Append("            }\n\n");
            sb.Append("            half4 Frag(Varyings input) : SV_Target {\n");
            sb.Append("                UNITY_SETUP_INSTANCE_ID(input);\n");
            sb.Append("                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);\n");
            sb.Append("                clip(input.positionWS.y - _FloorWorldY);\n");
            sb.Append("                ").Append(returnExpr).Append('\n');
            sb.Append("            }\n");
            sb.Append("            ENDHLSL\n");
            sb.Append("        }\n");
            sb.Append("    }");
            return sb.ToString();
        }

        private static string BuildOverdrawSubShaderFromPrepared(
            string preparedWithSubPlaceholders,
            in SnippetDirectives directives,
            string zWriteState,
            bool isPremultiplied) {
            int subStart = preparedWithSubPlaceholders.IndexOf("    SubShader {", StringComparison.Ordinal);
            int markerIdx = preparedWithSubPlaceholders.IndexOf("    " + OverdrawSubShaderPlaceholder, StringComparison.Ordinal);
            if (subStart < 0 || markerIdx <= subStart) {
                return string.Empty;
            }

            string subBlock = preparedWithSubPlaceholders.Substring(subStart, markerIdx - subStart).TrimEnd();
            int hlslIdx = subBlock.IndexOf("            HLSLPROGRAM", StringComparison.Ordinal);
            if (hlslIdx < 0) {
                return string.Empty;
            }

            string headerPart;
            if (directives.IsBlendOpaque) {
                headerPart = subBlock.Substring(0, hlslIdx)
                    .Replace(SubShaderLodPlaceholder, "LOD 100")
                    .Replace($"\"RenderType\" = \"{directives.RenderType}\"", "\"RenderType\" = \"Opaque\"")
                    .Replace($"\"Queue\" = \"{directives.Queue}\"", "\"Queue\" = \"Geometry\"")
                    .Replace("Name \"FxStudioCustomForward\"", "Name \"FxStudioCustomOverdraw\"")
                    .Replace($"Blend {directives.BlendState}", "Blend One Zero")
                    .Replace($"BlendOp {directives.BlendOp}", "BlendOp Add")
                    .Replace($"ColorMask {directives.ColorMask}", "ColorMask RGBA")
                    .Replace($"ZWrite {zWriteState}", "ZWrite On")
                    .Replace($"ZTest {directives.ZTest}", "ZTest LEqual");
            } else {
                headerPart = subBlock.Substring(0, hlslIdx)
                    .Replace(SubShaderLodPlaceholder, "LOD 100")
                    .Replace($"\"RenderType\" = \"{directives.RenderType}\"", "\"RenderType\" = \"Transparent\"")
                    .Replace($"\"Queue\" = \"{directives.Queue}\"", "\"Queue\" = \"Transparent\"")
                    .Replace("Name \"FxStudioCustomForward\"", "Name \"FxStudioCustomOverdraw\"")
                    .Replace($"Blend {directives.BlendState}", "Blend One One")
                    .Replace($"BlendOp {directives.BlendOp}", "BlendOp Add")
                    .Replace($"ColorMask {directives.ColorMask}", "ColorMask RGBA")
                    .Replace($"ZWrite {zWriteState}", "ZWrite Off")
                    .Replace($"ZTest {directives.ZTest}", "ZTest LEqual");
            }

            string overdrawReturnExpr;
            if (directives.IsBlendOpaque) {
                overdrawReturnExpr = "return half4(0.0h, 0.0h, 0.0h, 1.0h);";
            } else if (directives.IsBlendMultiply) {
                overdrawReturnExpr = "return half4(0.0h, 0.0h, 0.0h, 0.0h);";
            } else if (isPremultiplied) {
                overdrawReturnExpr =
                    "half fxOdCov = max(finalAlpha, saturate(max(finalRgb.r, max(finalRgb.g, finalRgb.b))));\n" +
                    "                if (fxOdCov <= 0.005h) {\n" +
                    "                    discard;\n" +
                    "                }\n" +
                    "                half fxOdHard = fxOdCov >= 0.25h ? (half)(1.0 / 32.0) : 0.0h;\n" +
                    "                half fxOdSoft = (fxOdCov >= 0.02h && fxOdCov < 0.25h) ? (half)(1.0 / 32.0) : 0.0h;\n" +
                    "                half fxOdRaw = (half)(1.0 / 32.0);\n" +
                    "                return half4(fxOdHard, fxOdSoft, fxOdRaw, 0.0h);";
            } else if (directives.IsBlendAuto) {
                overdrawReturnExpr =
                    "if (FxIsMultiplyBlend() || (_SrcBlend > 0.5h && _SrcBlend < 1.5h && _DstBlend < 0.5h)) {\n" +
                    "                    return half4(0.0h, 0.0h, 0.0h, 0.0h);\n" +
                    "                }\n" +
                    "                half fxOdCov = FxIsPremultipliedBlend()\n" +
                    "                    ? max(finalAlpha, saturate(max(finalRgb.r, max(finalRgb.g, finalRgb.b))))\n" +
                    "                    : finalAlpha;\n" +
                    "                if (fxOdCov <= 0.005h) {\n" +
                    "                    discard;\n" +
                    "                }\n" +
                    "                half fxOdHard = fxOdCov >= 0.25h ? (half)(1.0 / 32.0) : 0.0h;\n" +
                    "                half fxOdSoft = (fxOdCov >= 0.02h && fxOdCov < 0.25h) ? (half)(1.0 / 32.0) : 0.0h;\n" +
                    "                half fxOdRaw = (half)(1.0 / 32.0);\n" +
                    "                return half4(fxOdHard, fxOdSoft, fxOdRaw, 0.0h);";
            } else {
                overdrawReturnExpr =
                    "if (finalAlpha <= 0.005h) {\n" +
                    "                    discard;\n" +
                    "                }\n" +
                    "                half fxOdHard = finalAlpha >= 0.25h ? (half)(1.0 / 32.0) : 0.0h;\n" +
                    "                half fxOdSoft = (finalAlpha >= 0.02h && finalAlpha < 0.25h) ? (half)(1.0 / 32.0) : 0.0h;\n" +
                    "                half fxOdRaw = (half)(1.0 / 32.0);\n" +
                    "                return half4(fxOdHard, fxOdSoft, fxOdRaw, 0.0h);";
            }

            string bodyPart = subBlock.Substring(hlslIdx)
                .Replace(FragReturnExprPlaceholder, overdrawReturnExpr);

            return "\n" + headerPart + bodyPart;
        }

        private static void ExpandIncludes(
            string rootSource,
            string rootLabel,
            out List<string> expandedLines,
            out List<SourceLineOrigin> lineOrigins,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            string norm = NormalizeLineEndings(rootSource);
            string[] lines = norm.Split('\n');
            var sourceLines = new List<(string Text, int SourceLine)>(lines.Length);
            for (int i = 0; i < lines.Length; i++) {
                sourceLines.Add((lines[i], i + 1));
            }

            ExpandIncludesFromLines(
                sourceLines,
                rootLabel,
                out expandedLines,
                out lineOrigins,
                outErrors,
                outStructuredMessages);
        }

        private static void ExpandIncludesFromLines(
            List<(string Text, int SourceLine)> rootLines,
            string rootLabel,
            out List<string> expandedLines,
            out List<SourceLineOrigin> lineOrigins,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            expandedLines = new List<string>(128);
            lineOrigins = new List<SourceLineOrigin>(128);

            string ownerFxRootFull = ResolveOwnerFxFolderFullPath(rootLabel);
            var activeStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var alreadyIncluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(rootLabel) && !string.Equals(rootLabel, "<in-memory>", StringComparison.Ordinal)) {
                activeStack.Add(Path.GetFullPath(rootLabel));
            }

            ExpandIncludesRecursiveFromLines(
                rootLines,
                rootLabel,
                ownerFxRootFull,
                depth: 0,
                activeStack,
                alreadyIncluded,
                expandedLines,
                lineOrigins,
                outErrors,
                outStructuredMessages);
        }

        private static void ExpandIncludesRecursive(
            string source,
            string currentLabel,
            string ownerFxRootFull,
            int depth,
            HashSet<string> activeStack,
            HashSet<string> alreadyIncluded,
            List<string> expandedLines,
            List<SourceLineOrigin> lineOrigins,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            string norm = NormalizeLineEndings(source);
            string[] lines = norm.Split('\n');
            var sourceLines = new List<(string Text, int SourceLine)>(lines.Length);
            for (int i = 0; i < lines.Length; i++) {
                sourceLines.Add((lines[i], i + 1));
            }

            ExpandIncludesRecursiveFromLines(
                sourceLines,
                currentLabel,
                ownerFxRootFull,
                depth,
                activeStack,
                alreadyIncluded,
                expandedLines,
                lineOrigins,
                outErrors,
                outStructuredMessages);
        }

        private static void ExpandIncludesRecursiveFromLines(
            List<(string Text, int SourceLine)> lines,
            string currentLabel,
            string ownerFxRootFull,
            int depth,
            HashSet<string> activeStack,
            HashSet<string> alreadyIncluded,
            List<string> expandedLines,
            List<SourceLineOrigin> lineOrigins,
            List<string> outErrors,
            List<FxShaderCompileMessage> outStructuredMessages) {
            for (int i = 0; i < lines.Count; i++) {
                int lineNum = lines[i].SourceLine;
                string line = lines[i].Text;
                var m = DirectiveLineRegex.Match(line);
                if (m.Success && string.Equals(m.Groups[1].Value.Trim(), "Include", StringComparison.OrdinalIgnoreCase)) {
                    string rawTarget = m.Groups[2].Value.Trim().Trim('"', '\'').Replace('\\', '/');
                    if (string.IsNullOrWhiteSpace(rawTarget)) {
                        AddCompileError(currentLabel, lineNum, "Directive '@Include' requires a local .hlsl file path.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (depth >= MaxIncludeDepth) {
                        AddCompileError(currentLabel, lineNum, $"@Include depth exceeded limit ({MaxIncludeDepth}) while including '{rawTarget}'.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (string.IsNullOrEmpty(ownerFxRootFull)) {
                        AddCompileError(currentLabel, lineNum, $"@Include '{rawTarget}' requires a file inside Definitions/<FxName>/.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (rawTarget.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                        rawTarget.IndexOf(':') >= 0 ||
                        Path.IsPathRooted(rawTarget)) {
                        AddCompileError(currentLabel, lineNum, $"@Include '{rawTarget}' cannot escape Definitions/<FxName>/.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (!rawTarget.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase) ||
                        IsCustomShaderSourcePath(rawTarget)) {
                        AddCompileError(currentLabel, lineNum, $"@Include '{rawTarget}' must target a .hlsl helper file (not {SnippetExtension} or {BundleExtension}).", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    string currentDir = Path.GetDirectoryName(Path.GetFullPath(currentLabel)) ?? ownerFxRootFull;
                    string candidateRel = Path.GetFullPath(Path.Combine(currentDir, rawTarget));
                    string candidateRoot = Path.GetFullPath(Path.Combine(ownerFxRootFull, rawTarget.TrimStart('/')));
                    string resolvedFull = File.Exists(candidateRel) ? candidateRel : candidateRoot;
                    string ownerPrefix = ownerFxRootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

                    if (!resolvedFull.StartsWith(ownerPrefix, StringComparison.OrdinalIgnoreCase)) {
                        AddCompileError(currentLabel, lineNum, $"@Include '{rawTarget}' resolved outside the owning FX directory.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (resolvedFull.Replace('\\', '/').IndexOf($"/{GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                        AddCompileError(currentLabel, lineNum, $"@Include '{rawTarget}' cannot reference files inside Generated/.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (!File.Exists(resolvedFull)) {
                        AddCompileError(currentLabel, lineNum, $"Included HLSL file '{rawTarget}' not found in '{ToAssetRelativePath(ownerFxRootFull)}'.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (activeStack.Contains(resolvedFull)) {
                        AddCompileError(currentLabel, lineNum, $"Circular @Include detected for '{rawTarget}'.", outErrors, outStructuredMessages);
                        expandedLines.Add(string.Empty);
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    if (!alreadyIncluded.Add(resolvedFull)) {
                        expandedLines.Add($"// @Include deduplicated: {rawTarget}");
                        lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
                        continue;
                    }

                    string includeAssetPath = ToAssetRelativePath(resolvedFull);
                    string includeSrc = File.ReadAllText(resolvedFull);
                    activeStack.Add(resolvedFull);
                    try {
                        ExpandIncludesRecursive(
                            includeSrc,
                            includeAssetPath,
                            ownerFxRootFull,
                            depth + 1,
                            activeStack,
                            alreadyIncluded,
                            expandedLines,
                            lineOrigins,
                            outErrors,
                            outStructuredMessages);
                    } finally {
                        activeStack.Remove(resolvedFull);
                    }

                    continue;
                }

                expandedLines.Add(line);
                lineOrigins.Add(new SourceLineOrigin { SourcePath = currentLabel, SourceLine = lineNum });
            }
        }

        private static string ResolveOwnerFxFolderFullPath(string filePath) {
            if (string.IsNullOrWhiteSpace(filePath) || string.Equals(filePath, "<in-memory>", StringComparison.Ordinal)) {
                return string.Empty;
            }

            string norm = Path.GetFullPath(filePath).Replace('\\', '/');
            string defsMarker = "/" + FxStudioPaths.DefinitionsFolder + "/";
            int idx = norm.IndexOf(defsMarker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) {
                return string.Empty;
            }

            string remainder = norm.Substring(idx + defsMarker.Length);
            int slash = remainder.IndexOf('/');
            if (slash <= 0) {
                return string.Empty;
            }

            string fxFolderName = remainder.Substring(0, slash);
            if (string.Equals(fxFolderName, GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }

            string rootPrefix = norm.Substring(0, idx + defsMarker.Length) + fxFolderName;
            return Path.GetFullPath(rootPrefix);
        }

        private static void ResolveOriginLine(
            List<SourceLineOrigin> origins,
            int expandedOneBasedLine,
            string fallbackLabel,
            out string sourcePath,
            out int sourceLine) {
            int idx = expandedOneBasedLine - 1;
            if (origins != null && idx >= 0 && idx < origins.Count) {
                sourcePath = origins[idx].SourcePath ?? fallbackLabel;
                sourceLine = origins[idx].SourceLine;
                return;
            }

            sourcePath = fallbackLabel;
            sourceLine = expandedOneBasedLine;
        }

        public static List<FxCustomShaderCompileResult> SyncFolderSnippets(
            string fxClassName,
            string fxFolderAssetPath,
            bool updateCatalog = true) {
            InvalidateSnippetMetadataCache();
            var results = new List<FxCustomShaderCompileResult>();
            string fullFolder = Path.GetFullPath(fxFolderAssetPath);
            if (!Directory.Exists(fullFolder)) {
                return results;
            }

            var discoveryErrors = new List<string>();
            List<DiscoveredSnippetSource> discovered = DiscoverFolderSnippets(fxClassName, fxFolderAssetPath, discoveryErrors);
            if (discoveryErrors.Count > 0) {
                for (int e = 0; e < discoveryErrors.Count; e++) {
                    var errRes = new FxCustomShaderCompileResult {
                        SnippetAssetPath = fxFolderAssetPath
                    };
                    errRes.Errors.Add(discoveryErrors[e]);
                    results.Add(errRes);
                }
            }

            var expectedShaderAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bundleCache = new Dictionary<string, List<ShaderBundleSection>>(StringComparer.OrdinalIgnoreCase);
            var bundleFirstHeaderLines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var prepared = new List<PreparedSnippetShader>(discovered.Count);
            var toImport = new List<string>(discovered.Count);
            for (int i = 0; i < discovered.Count; i++) {
                DiscoveredSnippetSource item = discovered[i];
                PreparedSnippetShader prep;
                if (item.IsFromBundle) {
                    if (!bundleCache.TryGetValue(item.SourceAssetPath, out List<ShaderBundleSection> sections)) {
                        string fullBundlePath = Path.GetFullPath(item.SourceAssetPath);
                        var parseErrs = new List<string>();
                        sections = ParseShaderSections(File.ReadAllText(fullBundlePath), item.SourceAssetPath, parseErrs, outStructuredMessages: null);
                        bundleCache[item.SourceAssetPath] = sections;
                        if (sections.Count > 0) {
                            bundleFirstHeaderLines[item.SourceAssetPath] = sections[0].FirstSectionHeaderLine;
                        }
                    }

                    ShaderBundleSection sec = FindBundleSection(sections, item.SnippetName);
                    int preludeEnd = bundleFirstHeaderLines.TryGetValue(item.SourceAssetPath, out int firstHdr)
                        ? firstHdr - 1
                        : 0;
                    prep = PrepareAndWriteSnippetShader(
                        fxClassName,
                        item.SourceAssetPath,
                        item.SnippetName,
                        sec != null ? sec.Lines : new List<(string Text, int SourceLine)>(),
                        bundlePreludeEndLine: preludeEnd);
                } else {
                    prep = PrepareAndWriteSnippetShader(
                        fxClassName,
                        item.SourceAssetPath,
                        snippetNameOverride: null,
                        bundleSectionLines: null,
                        bundlePreludeEndLine: 0);
                }

                prepared.Add(prep);
                if (prep.ReadyForImport && prep.NeedsImport && !string.IsNullOrEmpty(prep.GeneratedShaderAssetPath)) {
                    toImport.Add(prep.GeneratedShaderAssetPath);
                }
            }

            if (toImport.Count > 0) {
                AssetDatabase.StartAssetEditing();
                try {
                    for (int i = 0; i < toImport.Count; i++) {
                        AssetDatabase.ImportAsset(toImport[i], ImportAssetOptions.ForceUpdate);
                    }
                } finally {
                    AssetDatabase.StopAssetEditing();
                }
            }

            for (int i = 0; i < prepared.Count; i++) {
                PreparedSnippetShader prep = prepared[i];
                if (prep.ReadyForImport) {
                    FinalizePreparedSnippetShader(prep, updateCatalog: false);
                }

                FxCustomShaderCompileResult res = prep.Result;
                results.Add(res);
                if (!string.IsNullOrEmpty(res.GeneratedShaderAssetPath)) {
                    expectedShaderAssetPaths.Add(res.GeneratedShaderAssetPath);
                }
            }

            foreach (KeyValuePair<string, int> kv in bundleFirstHeaderLines) {
                DeduplicateBundlePreludeDiagnostics(results, kv.Key, kv.Value);
            }

            CleanupOrphanGeneratedShaders(fxClassName, expectedShaderAssetPaths);

            if (updateCatalog) {
                RebuildCatalogAsset(out _);
            }

            return results;
        }

        public static void RebuildCatalogAsset(out bool changed) {
            changed = false;
            string defsFull = Path.GetFullPath(FxStudioPaths.DefinitionsFolder);
            var entries = new List<FxCustomShaderEntry>(16);

            if (Directory.Exists(defsFull)) {
                string[] subDirs = Directory.GetDirectories(defsFull, "*", SearchOption.TopDirectoryOnly);
                Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

                for (int d = 0; d < subDirs.Length; d++) {
                    string folderName = Path.GetFileName(subDirs[d]);
                    if (string.IsNullOrWhiteSpace(folderName) ||
                        string.Equals(folderName, GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    string folderAssetPath = $"{FxStudioPaths.DefinitionsFolder}/{folderName}";
                    List<DiscoveredSnippetSource> discovered = DiscoverFolderSnippets(folderName, folderAssetPath);

                    for (int s = 0; s < discovered.Count; s++) {
                        DiscoveredSnippetSource item = discovered[s];
                        string snippetName = item.SnippetName;
                        string snippetAssetPath = item.SourceAssetPath;
                        string shaderAssetPath = GetGeneratedShaderAssetPath(folderName, snippetName);
                        string customShaderId = item.CustomShaderId;
                        string shaderName = $"{CustomShaderRegistry.CustomShaderPrefix}{customShaderId}";

                        Shader shaderAsset = AssetDatabase.LoadAssetAtPath<Shader>(shaderAssetPath);
                        FxInspectedSnippetMetadata meta = InspectSnippetMetadata(folderName, snippetAssetPath, snippetName);
                        bool hasValidationErrors = !meta.IsValid && meta.Errors.Count > 0;
                        bool hasShaderErrors = shaderAsset == null || ShaderUtil.ShaderHasError(shaderAsset);
                        bool compileFailed = hasValidationErrors || hasShaderErrors;
                        string diagnosticError = string.Empty;

                        if (compileFailed) {
                            if (hasValidationErrors) {
                                diagnosticError = string.Join(" | ", meta.Errors);
                            } else if (shaderAsset == null) {
                                diagnosticError = $"Missing generated shader asset '{shaderAssetPath}'.";
                            } else {
                                ShaderMessage[] messages = ShaderUtil.GetShaderMessages(shaderAsset);
                                if (messages != null && messages.Length > 0) {
                                    var errSb = new StringBuilder();
                                    for (int m = 0; m < messages.Length; m++) {
                                        if (messages[m].severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) {
                                            if (errSb.Length > 0) {
                                                errSb.Append(" | ");
                                            }

                                            errSb.Append($"line {messages[m].line}: {messages[m].message}");
                                        }
                                    }

                                    diagnosticError = errSb.Length > 0 ? errSb.ToString() : "URP shader compilation failed.";
                                } else {
                                    diagnosticError = "URP shader compilation failed.";
                                }
                            }
                        }

                        entries.Add(new FxCustomShaderEntry {
                            CustomShaderId = customShaderId,
                            OwnerTypeName = folderName,
                            SnippetName = snippetName,
                            ShaderName = shaderName,
                            ShaderAsset = shaderAsset,
                            CompileFailed = compileFailed,
                            LastCompileError = diagnosticError
                        });

                        if (!compileFailed && shaderAsset != null) {
                            CustomShaderRegistry.RegisterShader(customShaderId, shaderAsset);
                        }
                    }
                }
            }

            if (entries.Count == 0 && AssetDatabase.LoadAssetAtPath<FxCustomShaderCatalogSO>(CatalogAssetPath) == null) {
                return;
            }

            EnsureAssetFolderExists(FxStudioPaths.ResourcesFolder);
            FxCustomShaderCatalogSO catalog = AssetDatabase.LoadAssetAtPath<FxCustomShaderCatalogSO>(CatalogAssetPath);
            if (catalog == null) {
                catalog = ScriptableObject.CreateInstance<FxCustomShaderCatalogSO>();
                catalog.SetEntriesIfChanged(entries);
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
                AssetDatabase.SaveAssets();
                changed = true;
                CustomShaderRegistry.InvalidateCatalog();
                FxCustomAssetSyncService.NotifyCustomAssetsChanged();
                return;
            }

            if (catalog.SetEntriesIfChanged(entries)) {
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
                changed = true;
                CustomShaderRegistry.InvalidateCatalog();
                FxCustomAssetSyncService.NotifyCustomAssetsChanged();
            }
        }

        internal static string GetGeneratedShaderAssetPath(string folderName, string snippetName) {
            return $"{FxStudioPaths.DefinitionsFolder}/{folderName}/{GeneratedSubfolderName}/{SanitizeToken(folderName)}_{SanitizeToken(snippetName)}.shader";
        }

        internal static bool IsGeneratedShaderStale(string snippetAssetPath, string generatedShaderAssetPath, string snippetName = null) {
            string fullGenPath = Path.GetFullPath(generatedShaderAssetPath);
            if (!File.Exists(fullGenPath)) {
                return true;
            }

            string fullSnippetPath = Path.GetFullPath(snippetAssetPath);
            if (!File.Exists(fullSnippetPath)) {
                return true;
            }

            string genText = File.ReadAllText(fullGenPath);
            string marker = "// fx_source_hash: ";
            int markerIdx = genText.LastIndexOf(marker, StringComparison.Ordinal);
            if (markerIdx < 0) {
                return true;
            }

            string recordedHash = genText.Substring(markerIdx + marker.Length).Trim();
            string snippetSource = File.ReadAllText(fullSnippetPath);
            var errs = new List<string>();
            var msgs = new List<FxShaderCompileMessage>();
            List<string> expandedLines;
            List<SourceLineOrigin> lineOrigins;
            if (IsBundleSourcePath(snippetAssetPath)) {
                List<ShaderBundleSection> sections = ParseShaderSections(snippetSource, snippetAssetPath, errs, msgs);
                ShaderBundleSection targetSection = FindBundleSection(sections, snippetName);
                if (targetSection == null || errs.Count > 0) {
                    return true;
                }

                ExpandIncludesFromLines(targetSection.Lines, snippetAssetPath, out expandedLines, out lineOrigins, errs, msgs);
            } else {
                ExpandIncludes(snippetSource, snippetAssetPath, out expandedLines, out lineOrigins, errs, msgs);
            }

            if (errs.Count > 0) {
                return true;
            }

            string expandedSource = string.Join("\n", expandedLines);
            SnippetDirectives d = ParseDirectives(expandedLines, lineOrigins, snippetAssetPath, errs, msgs);
            if (errs.Count > 0) {
                return true;
            }

            string templateSource = d.IsLit ? LoadLitTemplateSource() : LoadTemplateSource();
            string currentHash = ComputeSourceHash(expandedSource, templateSource, d.Lighting, d.FlatShading, d.SurfaceMode);
            return !string.Equals(recordedHash, currentHash, StringComparison.Ordinal);
        }

        private static string ComputeSourceHash(
            string expandedSource,
            string templateSource,
            string lightingMode = "Unlit",
            string flatShading = "Off",
            string surfaceMode = "Color") {
            string typesPath = Path.GetFullPath(FxStudioPaths.CustomShaderTypesIncludePath);
            string stdLibPath = Path.GetFullPath(FxStudioPaths.CustomShaderStdLibIncludePath);
            string typesSrc = File.Exists(typesPath) ? File.ReadAllText(typesPath) : string.Empty;
            string stdLibSrc = File.Exists(stdLibPath) ? File.ReadAllText(stdLibPath) : string.Empty;

            ulong hash = 14695981039346656037UL;
            hash = MixFnv1a(hash, ShaderTemplateVersion);
            hash = MixFnv1a(hash, "\n|L|\n");
            hash = MixFnv1a(hash, lightingMode ?? "Unlit");
            hash = MixFnv1a(hash, "|");
            hash = MixFnv1a(hash, flatShading ?? "Off");
            hash = MixFnv1a(hash, "|");
            hash = MixFnv1a(hash, surfaceMode ?? "Color");
            hash = MixFnv1a(hash, "\n|E|\n");
            hash = MixFnv1a(hash, NormalizeLineEndings(expandedSource));
            hash = MixFnv1a(hash, "\n|T|\n");
            hash = MixFnv1a(hash, NormalizeLineEndings(templateSource));
            hash = MixFnv1a(hash, "\n|Y|\n");
            hash = MixFnv1a(hash, NormalizeLineEndings(typesSrc));
            hash = MixFnv1a(hash, "\n|S|\n");
            hash = MixFnv1a(hash, NormalizeLineEndings(stdLibSrc));
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        private static ulong MixFnv1a(ulong hash, string text) {
            if (string.IsNullOrEmpty(text)) {
                return hash;
            }

            for (int i = 0; i < text.Length; i++) {
                hash ^= text[i];
                hash *= 1099511628211UL;
            }

            return hash;
        }

        private static void CleanupOrphanGeneratedShaders(
            string fxClassName,
            HashSet<string> expectedShaderAssetPaths) {
            string folderName = fxClassName.Trim();
            string generatedFolderAsset = $"{FxStudioPaths.DefinitionsFolder}/{folderName}/{GeneratedSubfolderName}";
            string fullGenDir = Path.GetFullPath(generatedFolderAsset);
            if (!Directory.Exists(fullGenDir)) {
                return;
            }

            string[] existingShaders = Directory.GetFiles(fullGenDir, "*.shader", SearchOption.TopDirectoryOnly);
            bool deletedAny = false;
            for (int i = 0; i < existingShaders.Length; i++) {
                string assetPath = ToAssetRelativePath(existingShaders[i].Replace('\\', '/'));
                if (!expectedShaderAssetPaths.Contains(assetPath)) {
                    AssetDatabase.DeleteAsset(assetPath);
                    deletedAny = true;
                }
            }

            if (deletedAny && Directory.Exists(fullGenDir) &&
                Directory.GetFileSystemEntries(fullGenDir).Length == 0) {
                AssetDatabase.DeleteAsset(generatedFolderAsset);
            }
        }

        private static string StripCommentsAndStringsPreservingLines(string src) {
            string norm = NormalizeLineEndings(src);
            var sb = new StringBuilder(norm.Length);
            int i = 0;
            int len = norm.Length;
            while (i < len) {
                char c = norm[i];
                if (c == '/' && i + 1 < len && norm[i + 1] == '/') {
                    i += 2;
                    while (i < len && norm[i] != '\n') {
                        i++;
                    }

                    continue;
                }

                if (c == '/' && i + 1 < len && norm[i + 1] == '*') {
                    i += 2;
                    while (i < len) {
                        if (norm[i] == '\n') {
                            sb.Append('\n');
                        } else if (norm[i] == '*' && i + 1 < len && norm[i + 1] == '/') {
                            i += 2;
                            break;
                        }

                        i++;
                    }

                    continue;
                }

                if (c == '"') {
                    sb.Append("\"\"");
                    i++;
                    while (i < len) {
                        if (norm[i] == '\\') {
                            if (i + 1 < len && norm[i + 1] == '\n') {
                                sb.Append('\n');
                            }

                            i += 2;
                            continue;
                        }

                        if (norm[i] == '\n') {
                            sb.Append('\n');
                        }

                        if (norm[i] == '"') {
                            i++;
                            break;
                        }

                        i++;
                    }

                    continue;
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static int FindSnippetInsertLine(string templateSource) {
            string norm = NormalizeLineEndings(templateSource);
            int idx = norm.IndexOf(CustomHlslPlaceholder, StringComparison.Ordinal);
            return idx >= 0 ? ComputeLineNumber(norm, idx) : 0;
        }

        private static int FindSecondSnippetInsertLine(string templateSource, int firstInsertLine) {
            if (firstInsertLine <= 0) {
                return 0;
            }

            string norm = NormalizeLineEndings(templateSource);
            int firstIdx = norm.IndexOf(CustomHlslPlaceholder, StringComparison.Ordinal);
            if (firstIdx < 0) {
                return 0;
            }

            int secondIdx = norm.IndexOf(CustomHlslPlaceholder, firstIdx + CustomHlslPlaceholder.Length, StringComparison.Ordinal);
            return secondIdx >= 0 ? ComputeLineNumber(norm, secondIdx) : 0;
        }

        private static int ComputeLineNumber(string normalizedText, int charIndex) {
            int line = 1;
            int limit = Math.Min(charIndex, normalizedText.Length);
            for (int i = 0; i < limit; i++) {
                if (normalizedText[i] == '\n') {
                    line++;
                }
            }

            return line;
        }

        private static bool WriteTextIfChanged(string fullPath, string newContent) {
            string normalizedNew = NormalizeLineEndings(newContent);
            if (File.Exists(fullPath)) {
                string existing = NormalizeLineEndings(File.ReadAllText(fullPath));
                if (string.Equals(existing, normalizedNew, StringComparison.Ordinal)) {
                    return false;
                }
            }

            File.WriteAllText(fullPath, normalizedNew, Utf8NoBom);
            return true;
        }

        private static string NormalizeLineEndings(string text) {
            return (text ?? string.Empty).Replace("\r\n", "\n");
        }

        private static string ToAssetRelativePath(string fullPath) {
            string norm = fullPath.Replace('\\', '/');
            int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) {
                return norm.Substring(idx + 1);
            }

            return norm;
        }

        private static void EnsureAssetFolderExists(string folderPath) {
            string clean = folderPath.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(clean)) {
                return;
            }

            string[] parts = clean.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++) {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next)) {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static string SanitizeToken(string raw) {
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++) {
                char c = raw[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }

            return sb.ToString();
        }
    }
}
