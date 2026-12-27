using System;
using System.Collections.Generic;
using System.IO;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Auditor {
    public static class FxCustomAssetAuditBridge {
        public static FxCustomAssetsStatus AuditDefinitionFolder(
            string fxClassName,
            string fxFolderAssetPath,
            FxAuditReport report,
            bool includeStaticSourceValidation = false) {
            var status = new FxCustomAssetsStatus();
            if (string.IsNullOrWhiteSpace(fxClassName) || string.IsNullOrWhiteSpace(fxFolderAssetPath)) {
                return status;
            }

            string fullFolder = Path.GetFullPath(fxFolderAssetPath);
            if (!Directory.Exists(fullFolder)) {
                return status;
            }

            FxCustomShaderCatalogSO catalog = AssetDatabase.LoadAssetAtPath<FxCustomShaderCatalogSO>(
                FxCustomShaderGenerator.CatalogAssetPath);

            var includedFullPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var discoveryErrors = new List<string>();
            List<FxCustomShaderGenerator.DiscoveredSnippetSource> discovered =
                FxCustomShaderGenerator.DiscoverFolderSnippets(fxClassName, fxFolderAssetPath, discoveryErrors);

            for (int e = 0; e < discoveryErrors.Count; e++) {
                report?.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SHADER_VALIDATION_ERROR",
                    discoveryErrors[e],
                    fxFolderAssetPath);
            }

            for (int i = 0; i < discovered.Count; i++) {
                FxCustomShaderGenerator.DiscoveredSnippetSource item = discovered[i];
                string snippetAssetPath = item.SourceAssetPath;
                string fullSnippet = Path.GetFullPath(snippetAssetPath);
                FxCustomShaderStatus shaderStatus = InspectSingleSnippet(
                    fxClassName,
                    snippetAssetPath,
                    item.SnippetName,
                    fullSnippet,
                    catalog,
                    includedFullPaths,
                    report,
                    includeStaticSourceValidation);
                status.Shaders.Add(shaderStatus);
            }

            string[] hlslFiles = Directory.GetFiles(fullFolder, "*.hlsl", SearchOption.AllDirectories);
            Array.Sort(hlslFiles, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < hlslFiles.Length; i++) {
                string fullHlsl = Path.GetFullPath(hlslFiles[i]);
                string normHlsl = fullHlsl.Replace('\\', '/');
                if (normHlsl.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    FxCustomShaderGenerator.IsCustomShaderSourcePath(normHlsl)) {
                    continue;
                }

                string includeAssetPath = ToAssetRelativePath(normHlsl);
                var incErrors = new List<string>(4);
                var incMsgs = new List<FxShaderCompileMessage>(4);
                FxCustomShaderGenerator.ValidateIncludeSource(File.ReadAllText(fullHlsl), includeAssetPath, incErrors, incMsgs);

                status.Includes.Add(new FxCustomIncludeStatus {
                    AssetPath = includeAssetPath,
                    Valid = incErrors.Count == 0,
                    Errors = incErrors
                });

                if (includeStaticSourceValidation && !includedFullPaths.Contains(fullHlsl)) {
                    for (int m = 0; m < incMsgs.Count; m++) {
                        FxShaderCompileMessage msg = incMsgs[m];
                        report?.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_INCLUDE_INVALID",
                            msg.Message,
                            includeAssetPath,
                            msg.SnippetLine > 0 ? msg.SnippetLine : msg.Line);
                    }
                }
            }

            string[] svgFiles = Directory.GetFiles(fullFolder, "*.svg", SearchOption.AllDirectories);
            Array.Sort(svgFiles, StringComparer.OrdinalIgnoreCase);

            string generatedCsAssetPath = FxSvgCodeGenerator.GetGeneratedAssetPath(fxClassName);
            string generatedCsFullPath = Path.GetFullPath(generatedCsAssetPath);
            bool generatedCsExists = File.Exists(generatedCsFullPath);
            DateTime generatedCsUtc = generatedCsExists ? File.GetLastWriteTimeUtc(generatedCsFullPath) : DateTime.MinValue;
            string generatedCsContent = generatedCsExists ? File.ReadAllText(generatedCsFullPath) : string.Empty;

            for (int i = 0; i < svgFiles.Length; i++) {
                string fullSvg = Path.GetFullPath(svgFiles[i]);
                string normSvg = fullSvg.Replace('\\', '/');
                if (normSvg.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                string relSvg = MakeRelativePath(fullFolder, normSvg);
                string assetSvg = ToAssetRelativePath(normSvg);
                var svgErrors = new List<string>(2);
                bool svgValid = true;

                try {
                    string xml = File.ReadAllText(fullSvg);
                    FxSvgDocumentParser.ParseSvgXml(xml, relSvg);
                } catch (Exception ex) {
                    svgValid = false;
                    svgErrors.Add(ex.Message);
                    report?.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SVG_PARSE_ERROR",
                        $"Custom FX '{fxClassName}' SVG '{relSvg}' failed validation: {ex.Message}",
                        assetSvg,
                        trackName: relSvg);
                }

                bool embeddedInGenerated = generatedCsExists &&
                                           ContainsEmbeddedSvgRegistration(generatedCsContent, fxClassName, relSvg);
                bool isStale = !generatedCsExists ||
                               !embeddedInGenerated ||
                               File.GetLastWriteTimeUtc(fullSvg) > generatedCsUtc;

                if (!embeddedInGenerated) {
                    string msg = generatedCsExists
                        ? $"SVG '{relSvg}' is not embedded in '{generatedCsAssetPath}'."
                        : $"Custom FX '{fxClassName}' contains SVG '{relSvg}' without generated bundle '{generatedCsAssetPath}'.";
                    svgErrors.Add(msg);
                    report?.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SVG_NOT_EMBEDDED",
                        msg,
                        assetSvg,
                        trackName: relSvg);
                } else if (isStale) {
                    string staleMsg = $"Generated SVG bundle '{generatedCsAssetPath}' is stale relative to '{assetSvg}'.";
                    svgErrors.Add(staleMsg);
                    report?.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SVG_STALE",
                        staleMsg,
                        generatedCsAssetPath,
                        trackName: relSvg);
                }

                status.Svgs.Add(new FxCustomSvgStatus {
                    RelativePath = relSvg,
                    AssetPath = assetSvg,
                    GeneratedCsPath = generatedCsAssetPath,
                    EmbeddedInGeneratedCs = embeddedInGenerated,
                    IsStale = isStale,
                    Valid = svgValid,
                    Errors = svgErrors
                });
            }

            return status;
        }

        public static void ValidateAllDefinitionFolders(List<string> errors) {
            if (errors == null) {
                return;
            }

            string templateFullPath = Path.GetFullPath(FxCustomShaderGenerator.TemplateAssetPath);
            if (!File.Exists(templateFullPath)) {
                errors.Add($"Missing required FxStudio custom shader template at '{FxCustomShaderGenerator.TemplateAssetPath}'.");
            }

            string litTemplateFullPath = Path.GetFullPath(FxCustomShaderGenerator.LitTemplateAssetPath);
            if (!File.Exists(litTemplateFullPath)) {
                errors.Add($"Missing required FxStudio custom Lit shader template at '{FxCustomShaderGenerator.LitTemplateAssetPath}'.");
            }

            string defsFullPath = Path.GetFullPath(IsoFxStaticAuditor.DefaultDefinitionsDirectory);
            if (!Directory.Exists(defsFullPath)) {
                return;
            }

            string[] subDirs = Directory.GetDirectories(defsFullPath, "*", SearchOption.TopDirectoryOnly);
            if (subDirs.Length == 0) {
                return;
            }

            Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

            bool anyCustomShadersPresent = false;
            var expectedShaderEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int d = 0; d < subDirs.Length; d++) {
                string subDir = subDirs[d];
                string fxClassName = Path.GetFileName(subDir);
                if (string.IsNullOrWhiteSpace(fxClassName)) {
                    continue;
                }

                if (string.Equals(fxClassName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                    errors.Add($"Forbidden 'Generated' folder directly under '{IsoFxStaticAuditor.DefaultDefinitionsDirectory}'.");
                    continue;
                }

                string[] csFiles = Directory.GetFiles(subDir, "*.cs", SearchOption.AllDirectories);
                Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);

                var validCsFiles = new List<string>(csFiles.Length);
                for (int c = 0; c < csFiles.Length; c++) {
                    string norm = csFiles[c].Replace('\\', '/');
                    if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                        errors.Add($"C# file '{norm}' resides inside a 'Generated/' shader folder.");
                        continue;
                    }

                    validCsFiles.Add(csFiles[c]);
                }

                var folderReport = new FxAuditReport {
                    FxId = fxClassName,
                    Passed = true
                };

                if (validCsFiles.Count > 0) {
                    IsoFxStaticAuditor.AuditFiles(validCsFiles, folderReport);
                }

                string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{fxClassName}";
                FxCustomAssetsStatus assetStatus = AuditDefinitionFolder(
                    fxClassName,
                    folderAssetPath,
                    folderReport,
                    includeStaticSourceValidation: validCsFiles.Count == 0);

                for (int s = 0; s < assetStatus.Shaders.Count; s++) {
                    anyCustomShadersPresent = true;
                    FxCustomShaderStatus sh = assetStatus.Shaders[s];
                    if (!string.IsNullOrEmpty(sh.CustomShaderId)) {
                        expectedShaderEntries.Add(sh.CustomShaderId);
                    }
                }

                for (int i = 0; i < folderReport.Issues.Count; i++) {
                    FxAuditIssue issue = folderReport.Issues[i];
                    if (issue.Severity == FxAuditSeverity.Error) {
                        errors.Add($"Custom FX '{folderReport.FxId}' [{issue.Code}] ({issue.FilePath}:{issue.Line}): {issue.Message}");
                    }
                }
            }

            if (anyCustomShadersPresent) {
                FxCustomShaderCatalogSO catalog = AssetDatabase.LoadAssetAtPath<FxCustomShaderCatalogSO>(
                    FxCustomShaderGenerator.CatalogAssetPath);
                if (catalog == null) {
                    errors.Add(
                        $"Custom shader snippets exist in Definitions/, but catalog asset '{FxCustomShaderGenerator.CatalogAssetPath}' is missing.");
                    return;
                }

                var catalogIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IReadOnlyList<FxCustomShaderEntry> entries = catalog.Entries;
                for (int i = 0; i < entries.Count; i++) {
                    FxCustomShaderEntry entry = entries[i];
                    if (entry.CompileFailed) {
                        errors.Add(
                            $"FxCustomShaderCatalog entry '{entry.CustomShaderId}' is marked CompileFailed: {entry.LastCompileError}");
                        catalogIds.Add(entry.CustomShaderId);
                        continue;
                    }

                    if (entry.ShaderAsset == null) {
                        errors.Add($"FxCustomShaderCatalog entry '{entry.CustomShaderId}' has null ShaderAsset.");
                        continue;
                    }

                    catalogIds.Add(entry.CustomShaderId);
                }

                foreach (string expectedId in expectedShaderEntries) {
                    if (!catalogIds.Contains(expectedId)) {
                        errors.Add(
                            $"Custom shader '{expectedId}' is missing from '{FxCustomShaderGenerator.CatalogAssetPath}'.");
                    }
                }
            }
        }

        private static FxCustomShaderStatus InspectSingleSnippet(
            string fxClassName,
            string snippetAssetPath,
            string snippetName,
            string fullSnippetPath,
            FxCustomShaderCatalogSO catalog,
            HashSet<string> includedFullPaths,
            FxAuditReport report,
            bool includeStaticSourceValidation) {
            FxInspectedSnippetMetadata meta = FxCustomShaderGenerator.InspectSnippetMetadata(fxClassName, snippetAssetPath, snippetName);

            for (int i = 0; i < meta.IncludeFullPaths.Count; i++) {
                includedFullPaths.Add(meta.IncludeFullPaths[i]);
            }

            var status = new FxCustomShaderStatus {
                CustomShaderId = meta.CustomShaderId ?? string.Empty,
                ShaderName = meta.ShaderName ?? string.Empty,
                SnippetPath = snippetAssetPath ?? string.Empty,
                GeneratedShaderPath = meta.GeneratedShaderAssetPath ?? string.Empty,
                Includes = new List<string>(meta.IncludeAssetPaths),
                Directives = new FxShaderDirectiveStatus {
                    Blend = meta.Blend,
                    BlendOp = meta.BlendOp,
                    Offset = meta.Offset,
                    ColorMask = meta.ColorMask,
                    ZWrite = meta.ZWrite,
                    ZTest = meta.ZTest,
                    Queue = meta.Queue,
                    RenderType = meta.RenderType,
                    Cull = meta.Cull,
                    AlphaMode = meta.AlphaMode,
                    RequireDepth = meta.RequireDepth,
                    RequireOpaque = meta.RequireOpaque,
                    DarkCoreContrast = meta.DarkCoreContrast,
                    VertexColor = meta.VertexColor,
                    FloorClip = meta.FloorClip
                }
            };

            for (int u = 0; u < meta.Uniforms.Count; u++) {
                FxInspectedUniform uni = meta.Uniforms[u];
                status.Uniforms.Add(new FxShaderUniformStatus {
                    Name = uni.Name,
                    Type = uni.Type,
                    DefaultValue = uni.DefaultValue
                });
            }

            if (!meta.IsValid) {
                for (int e = 0; e < meta.Errors.Count; e++) {
                    status.Errors.Add(meta.Errors[e]);
                }

                if (includeStaticSourceValidation) {
                    for (int m = 0; m < meta.Messages.Count; m++) {
                        FxShaderCompileMessage msg = meta.Messages[m];
                        string errFile = string.IsNullOrEmpty(msg.Details) || msg.Details.IndexOf('/') < 0
                            ? snippetAssetPath
                            : msg.Details;
                        report?.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_SHADER_VALIDATION_ERROR",
                            msg.Message,
                            errFile,
                            msg.SnippetLine > 0 ? msg.SnippetLine : msg.Line,
                            trackName: meta.CustomShaderId);
                    }
                }
            }

            string genAssetPath = meta.GeneratedShaderAssetPath;
            string fullGenPath = !string.IsNullOrEmpty(genAssetPath) ? Path.GetFullPath(genAssetPath) : string.Empty;
            bool genFileExists = !string.IsNullOrEmpty(fullGenPath) && File.Exists(fullGenPath);
            Shader compiledShader = genFileExists ? AssetDatabase.LoadAssetAtPath<Shader>(genAssetPath) : null;

            bool contentStale = false;

            if (!genFileExists) {
                contentStale = true;
                string missingMsg = $"Missing generated URP shader '{genAssetPath}' for snippet '{snippetAssetPath}'.";
                status.Errors.Add(missingMsg);
                report?.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SHADER_MISSING",
                    missingMsg,
                    snippetAssetPath,
                    trackName: meta.CustomShaderId);
            } else {
                string genText = File.ReadAllText(fullGenPath).Replace("\r\n", "\n");
                bool headerMatches = genText.IndexOf($"Shader \"{meta.ShaderName}\"", StringComparison.Ordinal) >= 0;
                bool hlslMatches = string.IsNullOrEmpty(meta.ExpandedSource) ||
                                   genText.IndexOf(meta.ExpandedSource.Replace("\r\n", "\n"), StringComparison.Ordinal) >= 0;
                bool uniformsPresent = true;
                if (compiledShader != null) {
                    for (int u = 0; u < meta.Uniforms.Count; u++) {
                        if (compiledShader.FindPropertyIndex(meta.Uniforms[u].Name) < 0) {
                            uniformsPresent = false;
                            break;
                        }
                    }
                }

                if (!headerMatches || !hlslMatches || !uniformsPresent ||
                    FxCustomShaderGenerator.IsGeneratedShaderStale(snippetAssetPath, genAssetPath, snippetName)) {
                    contentStale = true;
                }

                if (compiledShader == null) {
                    string loadFail = $"Generated shader file '{genAssetPath}' could not be loaded as a Unity Shader asset.";
                    status.Errors.Add(loadFail);
                    report?.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_SHADER_COMPILE_ERROR",
                        loadFail,
                        genAssetPath,
                        trackName: meta.CustomShaderId);
                } else if (ShaderUtil.ShaderHasError(compiledShader)) {
                    ShaderMessage[] messages = ShaderUtil.GetShaderMessages(compiledShader);
                    bool addedMsg = false;
                    if (messages != null) {
                        for (int m = 0; m < messages.Length; m++) {
                            ShaderMessage msg = messages[m];
                            string text = $"[{meta.ShaderName}] line {msg.line}: {msg.message}";
                            if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error) {
                                status.Errors.Add(text);
                                report?.AddIssue(
                                    FxAuditSeverity.Error,
                                    "FX_SHADER_COMPILE_ERROR",
                                    $"Shader compile error in '{genAssetPath}' (line {msg.line}): {msg.message}",
                                    genAssetPath,
                                    msg.line,
                                    trackName: meta.CustomShaderId);
                                addedMsg = true;
                            } else if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Warning) {
                                status.Warnings.Add(text);
                            }
                        }
                    }

                    if (!addedMsg) {
                        string fallbackErr = $"Shader compile error in '{genAssetPath}'.";
                        status.Errors.Add(fallbackErr);
                        report?.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_SHADER_COMPILE_ERROR",
                            fallbackErr,
                            genAssetPath,
                            trackName: meta.CustomShaderId);
                    }
                }
            }

            status.IsStale = contentStale;
            bool compiledCleanly = meta.IsValid && compiledShader != null && !ShaderUtil.ShaderHasError(compiledShader);
            status.CompiledOk = compiledCleanly && !status.IsStale;

            if (status.IsStale && genFileExists && compiledShader != null) {
                string staleMsg = $"Generated shader '{genAssetPath}' is out of sync with '{snippetAssetPath}' or its @Include helpers.";
                status.Errors.Add(staleMsg);
                report?.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SHADER_STALE",
                    staleMsg,
                    genAssetPath,
                    trackName: meta.CustomShaderId);
            }

            bool inCatalog = IsShaderInCatalog(catalog, meta.CustomShaderId, compiledShader);
            status.InCatalog = inCatalog;

            if (compiledCleanly && !inCatalog) {
                string catMsg = $"Custom shader '{meta.CustomShaderId}' is missing from '{FxCustomShaderGenerator.CatalogAssetPath}'.";
                status.Errors.Add(catMsg);
                report?.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_SHADER_NOT_IN_CATALOG",
                    catMsg,
                    FxCustomShaderGenerator.CatalogAssetPath,
                    trackName: meta.CustomShaderId);
            }

            return status;
        }

        private static bool IsShaderInCatalog(
            FxCustomShaderCatalogSO catalog,
            string customShaderId,
            Shader expectedShader) {
            if (catalog == null || catalog.Entries == null || string.IsNullOrEmpty(customShaderId)) {
                return false;
            }

            IReadOnlyList<FxCustomShaderEntry> entries = catalog.Entries;
            for (int i = 0; i < entries.Count; i++) {
                FxCustomShaderEntry e = entries[i];
                if (string.Equals(e.CustomShaderId, customShaderId, StringComparison.OrdinalIgnoreCase)) {
                    return !e.CompileFailed &&
                           e.ShaderAsset != null &&
                           (expectedShader == null || e.ShaderAsset == expectedShader);
                }
            }

            return false;
        }

        private static bool ContainsEmbeddedSvgRegistration(
            string generatedCsContent,
            string fxClassName,
            string relSvgPath) {
            if (string.IsNullOrEmpty(generatedCsContent)) {
                return false;
            }

            string escapedRel = EscapeCSharpString(relSvgPath);
            string escapedOwner = EscapeCSharpString(fxClassName);
            return generatedCsContent.IndexOf($"\"{escapedOwner}\"", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   generatedCsContent.IndexOf($"\"{escapedRel}\"", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string EscapeCSharpString(string s) {
            return (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string MakeRelativePath(string rootDirFull, string targetFull) {
            string rootNorm = rootDirFull.Replace('\\', '/').TrimEnd('/') + "/";
            string targetNorm = targetFull.Replace('\\', '/');
            if (targetNorm.StartsWith(rootNorm, StringComparison.OrdinalIgnoreCase)) {
                return targetNorm.Substring(rootNorm.Length);
            }

            return Path.GetFileName(targetNorm);
        }

        private static string ToAssetRelativePath(string fullPath) {
            string norm = (fullPath ?? string.Empty).Replace('\\', '/');
            int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) {
                return norm.Substring(idx + 1);
            }

            if (norm.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) {
                return norm;
            }

            return norm;
        }
    }
}
