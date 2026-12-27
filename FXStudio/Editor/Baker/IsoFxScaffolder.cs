using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.CustomAssets;
using FxStudio.Shaders;
using UnityEditor;

namespace FxStudio.Editor.Baker {
    public enum FxScaffoldTemplateType {
        Minimal = 0
    }

    public sealed class FxScaffoldRequest {
        public FxCategory Category = FxCategory.GroundAoe;
        public string Name;
        public string TemplateType = "Minimal";
        public string OutputDirectory = IsoFxStaticAuditor.DefaultDefinitionsDirectory;
        public bool Overwrite;
    }

    public sealed class FxScaffoldResult {
        public bool Success;
        public string FxId;
        public string ClassName;
        public string FolderPath;
        public string FilePath;
        public string CommonHlslPath;
        public string ShaderBundlePath;
        public string TemplateType;
        public bool StaticAuditPassed;
        public bool ShadersCompiled;
        public bool RolledBack;
        public string GeneratedSource;
        public string CommonHlslSource;
        public string ShaderBundleSource;
        public readonly List<string> GeneratedFiles = new List<string>();
        public readonly List<string> ShaderSnippetPaths = new List<string>();
        public readonly Dictionary<string, string> ShaderSnippetSources =
            new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly List<string> ShaderCompileErrors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
    }

    public static partial class IsoFxScaffolder {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static readonly string[] RequiredStarterUsings = {
            "FxStudio.Builders",
            "FxStudio.Core",
            "UnityEngine"
        };

        private readonly struct FileSnapshot {
            public readonly string FullPath;
            public readonly bool ExistedBefore;
            public readonly byte[] BackupBytes;

            public FileSnapshot(string fullPath, bool existedBefore, byte[] backupBytes) {
                FullPath = fullPath;
                ExistedBefore = existedBefore;
                BackupBytes = backupBytes;
            }
        }

        public static FxScaffoldResult ScaffoldToFile(FxScaffoldRequest request) {
            FxScaffoldResult generated = GenerateSource(request);
            string baseDir = string.IsNullOrWhiteSpace(request.OutputDirectory)
                ? IsoFxStaticAuditor.DefaultDefinitionsDirectory
                : request.OutputDirectory;
            string normalizedBaseDir = baseDir.Replace('\\', '/').TrimEnd('/');
            string folderRelPath = $"{normalizedBaseDir}/{generated.ClassName}";
            string fullFolder = Path.GetFullPath(folderRelPath);

            string bundleFileName = generated.ClassName + FxCustomShaderGenerator.BundleExtension;
            string bundleRel = $"{folderRelPath}/{bundleFileName}";
            string fullBundlePath = Path.Combine(fullFolder, bundleFileName);

            string csRel = $"{folderRelPath}/{generated.ClassName}.cs";
            string fullCsPath = Path.Combine(fullFolder, generated.ClassName + ".cs");

            var plannedFiles = new List<(string RelPath, string FullPath, string Content)>(2) {
                (bundleRel, fullBundlePath, generated.ShaderBundleSource),
                (csRel, fullCsPath, generated.GeneratedSource)
            };

            if (!request.Overwrite) {
                for (int i = 0; i < plannedFiles.Count; i++) {
                    if (File.Exists(plannedFiles[i].FullPath)) {
                        throw new FxStudioBuildException(
                            $"Scaffold target '{plannedFiles[i].FullPath}' already exists. Pass overwrite: true to replace it.");
                    }
                }
            }

            bool folderExistedBefore = Directory.Exists(fullFolder);
            var snapshots = new List<FileSnapshot>(plannedFiles.Count);
            var generatedAssetPathsToClean = new List<string>(4);
            bool isUnderDefaultDefinitions = IsUnderDefinitionsAssetsDirectory(folderRelPath);

            for (int i = 0; i < plannedFiles.Count; i++) {
                string fullPath = plannedFiles[i].FullPath;
                bool existed = File.Exists(fullPath);
                byte[] backup = existed ? File.ReadAllBytes(fullPath) : null;
                snapshots.Add(new FileSnapshot(fullPath, existed, backup));
            }

            try {
                Directory.CreateDirectory(fullFolder);

                generated.FolderPath = folderRelPath;
                generated.CommonHlslPath = string.Empty;
                generated.ShaderBundlePath = bundleRel;
                generated.FilePath = csRel;
                generated.GeneratedFiles.Clear();
                generated.ShaderSnippetPaths.Clear();

                for (int i = 0; i < plannedFiles.Count; i++) {
                    string normalizedText = (plannedFiles[i].Content ?? string.Empty).Replace("\r\n", "\n");
                    File.WriteAllText(plannedFiles[i].FullPath, normalizedText, Utf8NoBom);
                    generated.GeneratedFiles.Add(plannedFiles[i].RelPath);
                }

                generated.ShaderSnippetPaths.Add(bundleRel);

                if (isUnderDefaultDefinitions) {
                    AssetDatabase.ImportAsset(
                        bundleRel,
                        ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                    List<FxCustomShaderCompileResult> compileResults = FxCustomShaderGenerator.SyncFolderSnippets(
                        generated.ClassName,
                        folderRelPath,
                        updateCatalog: true);

                    bool allShadersCompiled = compileResults.Count > 0;
                    if (compileResults.Count == 0) {
                        generated.ShaderCompileErrors.Add(
                            $"No shader sections were discovered in bundle '{bundleRel}'.");
                    }

                    for (int i = 0; i < compileResults.Count; i++) {
                        FxCustomShaderCompileResult r = compileResults[i];
                        if (!string.IsNullOrEmpty(r.GeneratedShaderAssetPath)) {
                            generated.GeneratedFiles.Add(r.GeneratedShaderAssetPath);
                            generatedAssetPathsToClean.Add(r.GeneratedShaderAssetPath);
                        }

                        if (!r.Success) {
                            allShadersCompiled = false;
                            generated.ShaderCompileErrors.AddRange(r.Errors);
                        }
                    }

                    generated.ShadersCompiled = allShadersCompiled;
                    if (!allShadersCompiled) {
                        throw new FxStudioBuildException(
                            $"Scaffolded starter shader bundle for '{generated.ClassName}' failed URP compilation:\n{string.Join("\n", generated.ShaderCompileErrors)}");
                    }
                } else {
                    generated.ShadersCompiled = true;
                }

                FxAuditReport diskAudit = IsoFxStaticAuditor.AuditFile(fullCsPath);
                generated.StaticAuditPassed = diskAudit.Passed;
                if (!diskAudit.Passed) {
                    throw new FxStudioBuildException(
                        $"Scaffolded FX folder '{folderRelPath}' failed static audit:\n{FxJson.SerializeAuditReport(diskAudit)}");
                }

                if (isUnderDefaultDefinitions) {
                    AssetDatabase.ImportAsset(
                        csRel,
                        ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }

                return generated;
            } catch (Exception ex) {
                string rollbackDetail = RollbackScaffold(
                    fullFolder,
                    folderExistedBefore,
                    snapshots,
                    generatedAssetPathsToClean,
                    isUnderDefaultDefinitions);
                generated.Success = false;
                generated.RolledBack = true;

                if (string.IsNullOrEmpty(rollbackDetail)) {
                    throw;
                }

                throw new FxStudioBuildException(
                    $"{ex.Message}\nRollback cleanup warning: {rollbackDetail}",
                    ex);
            }
        }

        public static FxScaffoldResult GenerateSource(FxScaffoldRequest request) {
            if (request == null) {
                throw new FxStudioBuildException("FxScaffoldRequest cannot be null.");
            }

            if (string.IsNullOrWhiteSpace(request.Name)) {
                throw new FxStudioBuildException("FX Name cannot be null or empty.");
            }

            var warnings = new List<string>(2);
            string className = ToPascalClassName(request.Name);
            string fxId = ToSnakeId(className);
            string displayName = ToDisplayName(className);
            FxScaffoldTemplateType template = ParseTemplateType(request.TemplateType, warnings);

            string bundleSource = BuildShaderBundleSource(request.Category, template);
            Dictionary<string, string> shaderSections = BuildShaderSectionKeysForCategory(request.Category);
            string source = BuildTemplateSource(className, fxId, displayName, request.Category, template);

            ValidateInMemoryScaffoldAssets(className, bundleSource, shaderSections, source);

            var result = new FxScaffoldResult {
                Success = true,
                FxId = fxId,
                ClassName = className,
                TemplateType = template.ToString(),
                StaticAuditPassed = true,
                ShadersCompiled = shaderSections.Count == 0,
                GeneratedSource = source,
                CommonHlslSource = string.Empty,
                ShaderBundleSource = bundleSource
            };

            result.Warnings.AddRange(warnings);
            foreach (KeyValuePair<string, string> kv in shaderSections) {
                result.ShaderSnippetSources[kv.Key] = kv.Value;
            }

            return result;
        }

        private static string RollbackScaffold(
            string fullFolder,
            bool folderExistedBefore,
            List<FileSnapshot> snapshots,
            List<string> generatedAssetPaths,
            bool isUnderDefaultDefinitions) {
            var errors = new List<string>(4);

            try {
                if (!folderExistedBefore) {
                    if (Directory.Exists(fullFolder)) {
                        Directory.Delete(fullFolder, recursive: true);
                    }

                    string folderMeta = fullFolder + ".meta";
                    if (File.Exists(folderMeta)) {
                        File.Delete(folderMeta);
                    }
                } else {
                    for (int i = 0; i < snapshots.Count; i++) {
                        FileSnapshot snap = snapshots[i];
                        if (snap.ExistedBefore) {
                            File.WriteAllBytes(snap.FullPath, snap.BackupBytes);
                        } else {
                            if (File.Exists(snap.FullPath)) {
                                File.Delete(snap.FullPath);
                            }

                            string fileMeta = snap.FullPath + ".meta";
                            if (File.Exists(fileMeta)) {
                                File.Delete(fileMeta);
                            }
                        }
                    }

                    for (int i = 0; i < generatedAssetPaths.Count; i++) {
                        string genFull = Path.GetFullPath(generatedAssetPaths[i]);
                        if (File.Exists(genFull)) {
                            File.Delete(genFull);
                        }

                        string genMeta = genFull + ".meta";
                        if (File.Exists(genMeta)) {
                            File.Delete(genMeta);
                        }
                    }

                    string genDir = Path.Combine(fullFolder, FxCustomShaderGenerator.GeneratedSubfolderName);
                    if (Directory.Exists(genDir) && Directory.GetFileSystemEntries(genDir).Length == 0) {
                        Directory.Delete(genDir, recursive: false);
                        string genDirMeta = genDir + ".meta";
                        if (File.Exists(genDirMeta)) {
                            File.Delete(genDirMeta);
                        }
                    }
                }

                if (isUnderDefaultDefinitions) {
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                }
            } catch (Exception cleanupEx) {
                errors.Add(cleanupEx.Message);
            }

            return errors.Count == 0 ? string.Empty : string.Join("; ", errors);
        }

        private static void ValidateInMemoryScaffoldAssets(
            string className,
            string bundleSource,
            Dictionary<string, string> shaderSections,
            string csharpSource) {
            string virtualBundlePath = $"{className}/{className}{FxCustomShaderGenerator.BundleExtension}";
            var parseErrors = new List<string>(4);
            var parseMsgs = new List<FxShaderCompileMessage>(4);
            List<FxCustomShaderGenerator.ShaderBundleSection> sections =
                FxCustomShaderGenerator.ParseShaderSections(bundleSource, virtualBundlePath, parseErrors, parseMsgs);

            if (parseErrors.Count > 0) {
                throw new FxStudioBuildException(
                    $"Generated shader bundle for '{className}' failed parsing:\n{string.Join("\n", parseErrors)}");
            }

            if (sections.Count == 0) {
                throw new FxStudioBuildException(
                    $"Generated shader bundle for '{className}' contains no '// @Shader' sections.");
            }

            for (int s = 0; s < sections.Count; s++) {
                var sb = new StringBuilder(1024);
                List<(string Text, int SourceLine)> lines = sections[s].Lines;
                for (int l = 0; l < lines.Count; l++) {
                    if (l > 0) {
                        sb.Append('\n');
                    }

                    sb.Append(lines[l].Text);
                }

                var snippetErrors = new List<string>(4);
                FxCustomShaderGenerator.ValidateSnippetSource(
                    sb.ToString(),
                    $"{virtualBundlePath}#{sections[s].SnippetName}",
                    snippetErrors);

                if (snippetErrors.Count > 0) {
                    throw new FxStudioBuildException(
                        $"Generated shader section '{sections[s].SnippetName}' for '{className}' failed validation:\n{string.Join("\n", snippetErrors)}");
                }
            }

            FxAuditReport auditReport = IsoFxStaticAuditor.AuditSource(csharpSource, $"{className}.cs");
            var unexpectedErrors = new List<FxAuditIssue>(4);
            for (int i = 0; i < auditReport.Issues.Count; i++) {
                FxAuditIssue issue = auditReport.Issues[i];
                if (issue.Severity != FxAuditSeverity.Error) {
                    continue;
                }

                if (string.Equals(issue.Code, "FX_STATIC_CUSTOM_SHADER_NOT_WHITELISTED", StringComparison.Ordinal) &&
                    MentionsAnyGeneratedShader(issue.Message, shaderSections)) {
                    continue;
                }

                unexpectedErrors.Add(issue);
            }

            if (unexpectedErrors.Count > 0) {
                var filteredReport = new FxAuditReport {
                    FxId = className,
                    Passed = false,
                    Issues = unexpectedErrors
                };
                throw new FxStudioBuildException(
                    $"Generated scaffold for '{className}' failed static audit:\n{FxJson.SerializeAuditReport(filteredReport)}");
            }
        }

        private static bool MentionsAnyGeneratedShader(string message, Dictionary<string, string> shaderSections) {
            if (string.IsNullOrEmpty(message)) {
                return false;
            }

            foreach (string shaderKey in shaderSections.Keys) {
                if (message.IndexOf($"'{shaderKey}'", StringComparison.OrdinalIgnoreCase) >= 0) {
                    return true;
                }
            }

            return false;
        }

        private static bool IsUnderDefinitionsAssetsDirectory(string folderRelPath) {
            string norm = (folderRelPath ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            string prefix = IsoFxStaticAuditor.DefaultDefinitionsDirectory.Replace('\\', '/').TrimEnd('/') + "/";
            return norm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static FxScaffoldTemplateType ParseTemplateType(string raw, List<string> warnings) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return FxScaffoldTemplateType.Minimal;
            }

            string trimmed = raw.Trim();
            if (Enum.TryParse(trimmed, ignoreCase: true, out FxScaffoldTemplateType parsed) &&
                Enum.IsDefined(typeof(FxScaffoldTemplateType), parsed)) {
                return parsed;
            }

            warnings?.Add(
                $"Unknown templateType '{raw}'; falling back to '{FxScaffoldTemplateType.Minimal}'.");
            return FxScaffoldTemplateType.Minimal;
        }

        private static string BuildTemplateSource(
            string className,
            string fxId,
            string displayName,
            FxCategory category,
            FxScaffoldTemplateType template) {
            bool isLoop = category == FxCategory.StatusAura;
            bool isProjectile = category == FxCategory.Projectile;
            float duration = GetDefaultDuration(category);
            float boundsRadius = GetDefaultBoundsRadius(category);
            FxAnchorMode anchorMode = FxMeta.GetDefaultAnchorMode(category);

            string durationLiteral = duration.ToString("0.00", CultureInfo.InvariantCulture);
            string boundsRadiusLiteral = boundsRadius.ToString("0.0", CultureInfo.InvariantCulture);
            string anchorArg = $",\n            anchorMode: FxAnchorMode.{anchorMode}";
            string projectileArg = isProjectile ? ",\n            isProjectile: true" : string.Empty;

            var sb = new StringBuilder(1536);
            for (int i = 0; i < RequiredStarterUsings.Length; i++) {
                sb.AppendLine($"using {RequiredStarterUsings[i]};");
            }

            sb.AppendLine();
            sb.AppendLine("namespace FxStudio.Definitions {");
            sb.AppendLine($"    public sealed class {className} : FxDefinitionBase, ISimulatedFx {{");
            AppendShaderKeyConstants(sb, category);
            sb.AppendLine();
            sb.AppendLine("        public override FxPalette? DefaultPalette => null;");
            sb.AppendLine();
            sb.AppendLine("        public override FxMeta Meta => new FxMeta(");
            sb.AppendLine($"            id: \"{fxId}\",");
            sb.AppendLine($"            displayName: \"{displayName}\",");
            sb.AppendLine($"            category: FxCategory.{category},");
            sb.AppendLine($"            duration: {durationLiteral}f,");
            sb.AppendLine($"            isLooping: {(isLoop ? "true" : "false")},");
            sb.AppendLine("            budgetTier: FxBudgetTier.Standard,");
            sb.AppendLine($"            boundsHintRadius: {boundsRadiusLiteral}f{anchorArg}{projectileArg});");
            sb.AppendLine();
            sb.AppendLine("        public override void Build(FxBlueprint bp, FxContext ctx) {");
            AppendTemplateBody(sb, template, category, durationLiteral);
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string ToPascalClassName(string rawName) {
            var sb = new StringBuilder();
            bool capitalizeNext = true;
            for (int i = 0; i < rawName.Length; i++) {
                char c = rawName[i];
                if (!char.IsLetterOrDigit(c)) {
                    capitalizeNext = true;
                    continue;
                }

                if (sb.Length == 0 && char.IsDigit(c)) {
                    sb.Append("Fx");
                }

                sb.Append(capitalizeNext ? char.ToUpperInvariant(c) : c);
                capitalizeNext = false;
            }

            if (sb.Length == 0) {
                throw new FxStudioBuildException($"Cannot derive valid C# class name from '{rawName}'.");
            }

            string result = sb.ToString();
            if (!Regex.IsMatch(result, @"Fx\d*$", RegexOptions.IgnoreCase)) {
                result += "Fx";
            }

            return result;
        }

        private static string StripFxSuffixPreservingTrailingDigits(string className) {
            if (string.IsNullOrEmpty(className)) {
                return className;
            }

            if (className.EndsWith("Fx", StringComparison.Ordinal) && className.Length > 2) {
                return className.Substring(0, className.Length - 2);
            }

            Match m = Regex.Match(className, @"^(.+?)Fx(\d+)$", RegexOptions.None);
            if (m.Success) {
                return m.Groups[1].Value + m.Groups[2].Value;
            }

            return className;
        }

        private static string ToSnakeId(string className) {
            string stem = StripFxSuffixPreservingTrailingDigits(className);

            var sb = new StringBuilder(stem.Length + 6);
            for (int i = 0; i < stem.Length; i++) {
                char c = stem[i];
                if (i > 0) {
                    char prev = stem[i - 1];
                    if (char.IsUpper(c)) {
                        bool prevLowerOrDigit = char.IsLower(prev) || char.IsDigit(prev);
                        bool nextLower = i + 1 < stem.Length && char.IsLower(stem[i + 1]);
                        if (prevLowerOrDigit || (char.IsUpper(prev) && nextLower)) {
                            sb.Append('_');
                        }
                    } else if (char.IsDigit(c) && !char.IsDigit(prev)) {
                        sb.Append('_');
                    }
                }

                sb.Append(char.ToLowerInvariant(c));
            }

            return sb.ToString();
        }

        private static string ToDisplayName(string className) {
            string stem = StripFxSuffixPreservingTrailingDigits(className);

            var sb = new StringBuilder(stem.Length + 6);
            for (int i = 0; i < stem.Length; i++) {
                char c = stem[i];
                if (i > 0) {
                    char prev = stem[i - 1];
                    if (char.IsUpper(c)) {
                        bool prevLowerOrDigit = char.IsLower(prev) || char.IsDigit(prev);
                        bool nextLower = i + 1 < stem.Length && char.IsLower(stem[i + 1]);
                        if (prevLowerOrDigit || (char.IsUpper(prev) && nextLower)) {
                            sb.Append(' ');
                        }
                    } else if (char.IsDigit(c) && !char.IsDigit(prev)) {
                        sb.Append(' ');
                    }
                }

                sb.Append(c);
            }

            return sb.ToString();
        }
    }
}
