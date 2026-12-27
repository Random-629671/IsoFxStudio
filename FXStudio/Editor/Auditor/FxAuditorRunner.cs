using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Editor.Staging;
using UnityEditor;

namespace FxStudio.Editor.Auditor {
    public static class FxAuditorRunner {
        private const double DefaultDirCacheTtlSeconds = 1.0;

        private readonly struct TypeDeclEntry {
            public readonly string Name;
            public readonly bool HasBaseContract;

            public TypeDeclEntry(string name, bool hasBaseContract) {
                Name = name;
                HasBaseContract = hasBaseContract;
            }
        }

        private sealed class CachedFileTypeDecls {
            public long LastWriteTicks;
            public long FileLength;
            public List<TypeDeclEntry> Types;
        }

        private sealed class CachedDefinitionSources {
            public double CachedAtTime;
            public long RootDirTicks;
            public long SubDirTicks;
            public List<string> Files;
        }

        private static readonly Dictionary<string, CachedFileTypeDecls> FileTypeDeclCache =
            new Dictionary<string, CachedFileTypeDecls>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, CachedDefinitionSources> DefinitionSourcesCache =
            new Dictionary<string, CachedDefinitionSources>(StringComparer.OrdinalIgnoreCase);

        [InitializeOnLoadMethod]
        private static void RegisterSourceCacheCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= ClearSourceFileCache;
            AssemblyReloadEvents.beforeAssemblyReload += ClearSourceFileCache;
        }

        public static void ClearSourceFileCache() {
            FileTypeDeclCache.Clear();
            DefinitionSourcesCache.Clear();
        }

        public static List<IFxDefinition> DiscoverAllDefinitions() {
            var definitions = new List<IFxDefinition>();
            TypeCache.TypeCollection types = TypeCache.GetTypesDerivedFrom<IFxDefinition>();

            for (int i = 0; i < types.Count; i++) {
                Type t = types[i];
                if (t.IsAbstract || t.IsInterface || t.ContainsGenericParameters) {
                    continue;
                }

                if (t.GetConstructor(Type.EmptyTypes) == null) {
                    continue;
                }

                try {
                    if (Activator.CreateInstance(t) is IFxDefinition instance) {
                        definitions.Add(instance);
                    }
                } catch (ReflectionTypeLoadException rle) {
                    string loaderDetails = FormatLoaderExceptions(rle.LoaderExceptions);
                    UnityEngine.Debug.LogWarning($"[FxAuditorRunner] Failed to load types while instantiating IFxDefinition '{t.FullName}': {rle.Message}{loaderDetails}");
                } catch (Exception ex) {
                    Exception root = ex.InnerException ?? ex;
                    UnityEngine.Debug.LogWarning($"[FxAuditorRunner] Failed to instantiate IFxDefinition '{t.FullName}' ({ex.GetType().Name}): {root.Message}");
                }
            }

            definitions.Sort((a, b) => string.CompareOrdinal(a.Meta.Id, b.Meta.Id));
            return definitions;
        }

        private static string FormatLoaderExceptions(Exception[] loaderExceptions) {
            if (loaderExceptions == null || loaderExceptions.Length == 0) {
                return string.Empty;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < loaderExceptions.Length; i++) {
                Exception loaderEx = loaderExceptions[i];
                if (loaderEx == null) {
                    continue;
                }

                sb.Append(" | ");
                sb.Append(loaderEx.GetType().Name);
                sb.Append(": ");
                sb.Append(loaderEx.Message);
            }

            return sb.ToString();
        }

        public static IFxDefinition FindDefinitionById(string fxId) {
            if (string.IsNullOrWhiteSpace(fxId)) {
                return null;
            }

            List<IFxDefinition> all = DiscoverAllDefinitions();
            for (int i = 0; i < all.Count; i++) {
                if (string.Equals(all[i].Meta.Id, fxId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(all[i].GetType().Name, fxId, StringComparison.OrdinalIgnoreCase)) {
                    return all[i];
                }
            }

            return null;
        }

        public static string FindSourceFileForDefinition(
            IFxDefinition definition,
            string definitionsDir = IsoFxStaticAuditor.DefaultDefinitionsDirectory) {
            if (definition == null) {
                return null;
            }

            string fullDir = Path.GetFullPath(definitionsDir);
            if (!Directory.Exists(fullDir)) {
                return null;
            }

            string typeName = definition.GetType().Name;
            string expectedSubDirFile = Path.Combine(fullDir, typeName, typeName + ".cs");
            if (File.Exists(expectedSubDirFile)) {
                return expectedSubDirFile;
            }

            string expectedRootFile = Path.Combine(fullDir, typeName + ".cs");
            if (File.Exists(expectedRootFile)) {
                return expectedRootFile;
            }

            List<string> allFiles = FindAllSourceFilesForDefinition(definition, definitionsDir);
            return allFiles.Count > 0 ? allFiles[0] : null;
        }

        public static List<string> FindAllSourceFilesForDefinition(
            IFxDefinition definition,
            string definitionsDir = IsoFxStaticAuditor.DefaultDefinitionsDirectory,
            bool includeGeneratedFiles = false) {
            var results = new List<string>(4);
            if (definition == null) {
                return results;
            }

            string fullDir = Path.GetFullPath(definitionsDir);
            if (!Directory.Exists(fullDir)) {
                return results;
            }

            string typeName = definition.GetType().Name;
            string defaultFullDir = Path.GetFullPath(IsoFxStaticAuditor.DefaultDefinitionsDirectory);
            bool isDefaultDir = string.Equals(fullDir, defaultFullDir, StringComparison.OrdinalIgnoreCase);
            string subDirPath = Path.Combine(fullDir, typeName);
            string cacheKey = $"{fullDir}|{typeName}|{(includeGeneratedFiles ? 1 : 0)}";

            long rootDirTicks = isDefaultDir ? Directory.GetLastWriteTimeUtc(fullDir).Ticks : 0L;
            long subDirTicks = isDefaultDir ? ComputeSubDirMaxTicks(subDirPath) : 0L;

            if (isDefaultDir &&
                DefinitionSourcesCache.TryGetValue(cacheKey, out CachedDefinitionSources cached) &&
                cached.RootDirTicks == rootDirTicks &&
                cached.SubDirTicks == subDirTicks &&
                EditorApplication.timeSinceStartup - cached.CachedAtTime < DefaultDirCacheTtlSeconds &&
                AllFilesStillExist(cached.Files)) {
                return new List<string>(cached.Files);
            }

            string[] files = Directory.GetFiles(fullDir, "*.cs", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            string primaryCandidate = null;
            var partialMatches = new List<string>(4);
            var folderCompanions = new List<string>(4);
            string fxSubDirFull = subDirPath.Replace('\\', '/').TrimEnd('/') + "/";

            for (int i = 0; i < files.Length; i++) {
                string file = files[i];
                string norm = file.Replace('\\', '/');
                if (norm.IndexOf("/Generated/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                if (!includeGeneratedFiles && norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                List<TypeDeclEntry> typeDecls = GetOrScanFileTypeDecls(file);
                bool declaresTargetType = false;
                bool hasBaseContract = false;

                for (int t = 0; t < typeDecls.Count; t++) {
                    if (string.Equals(typeDecls[t].Name, typeName, StringComparison.Ordinal)) {
                        declaresTargetType = true;
                        if (typeDecls[t].HasBaseContract) {
                            hasBaseContract = true;
                        }
                    }
                }

                if (declaresTargetType) {
                    string fileName = Path.GetFileName(file);
                    if (string.Equals(fileName, typeName + ".cs", StringComparison.OrdinalIgnoreCase) || hasBaseContract) {
                        if (primaryCandidate == null) {
                            primaryCandidate = file;
                        } else {
                            partialMatches.Add(file);
                        }
                    } else {
                        partialMatches.Add(file);
                    }
                } else if (norm.StartsWith(fxSubDirFull, StringComparison.OrdinalIgnoreCase)) {
                    folderCompanions.Add(file);
                }
            }

            if (primaryCandidate != null) {
                results.Add(primaryCandidate);
            }

            results.AddRange(partialMatches);
            results.AddRange(folderCompanions);

            if (isDefaultDir) {
                DefinitionSourcesCache[cacheKey] = new CachedDefinitionSources {
                    CachedAtTime = EditorApplication.timeSinceStartup,
                    RootDirTicks = rootDirTicks,
                    SubDirTicks = subDirTicks,
                    Files = new List<string>(results)
                };
            }

            return results;
        }

        private static long ComputeSubDirMaxTicks(string subDirPath) {
            if (!Directory.Exists(subDirPath)) {
                return 0L;
            }

            long maxTicks = Directory.GetLastWriteTimeUtc(subDirPath).Ticks;
            string[] nestedDirs = Directory.GetDirectories(subDirPath, "*", SearchOption.AllDirectories);
            for (int i = 0; i < nestedDirs.Length; i++) {
                long ticks = Directory.GetLastWriteTimeUtc(nestedDirs[i]).Ticks;
                if (ticks > maxTicks) {
                    maxTicks = ticks;
                }
            }

            return maxTicks;
        }

        private static List<TypeDeclEntry> GetOrScanFileTypeDecls(string file) {
            var info = new FileInfo(file);
            if (!info.Exists) {
                FileTypeDeclCache.Remove(file);
                return new List<TypeDeclEntry>();
            }

            long ticks = info.LastWriteTimeUtc.Ticks;
            long len = info.Length;

            if (FileTypeDeclCache.TryGetValue(file, out CachedFileTypeDecls cached) &&
                cached.LastWriteTicks == ticks &&
                cached.FileLength == len) {
                return cached.Types;
            }

            string src = File.ReadAllText(file);
            ScannedCSharpSyntax syntax = CSharpSyntaxScanner.Scan(src);
            var types = new List<TypeDeclEntry>(syntax.Types.Count);
            for (int t = 0; t < syntax.Types.Count; t++) {
                types.Add(new TypeDeclEntry(syntax.Types[t].Name, syntax.Types[t].BaseTypes.Count > 0));
            }

            FileTypeDeclCache[file] = new CachedFileTypeDecls {
                LastWriteTicks = ticks,
                FileLength = len,
                Types = types
            };
            return types;
        }

        private static bool AllFilesStillExist(List<string> files) {
            if (files == null) {
                return false;
            }

            for (int i = 0; i < files.Count; i++) {
                if (!File.Exists(files[i])) {
                    return false;
                }
            }

            return true;
        }

        public static FxAuditReport AuditDefinitionFull(
            IFxDefinition definition,
            string sourceFilePath = null,
            SimAuditOptions simOptions = null,
            IsoStagingRig existingRig = null) {
            var report = new FxAuditReport {
                FxId = definition != null ? definition.Meta.Id : string.Empty,
                Passed = true
            };

            if (definition == null) {
                report.AddIssue(FxAuditSeverity.Error, "FX_RUNNER_NOT_FOUND", "Definition instance is null.");
                IsoFxSimAuditor.PopulateEarlyStatusSnapshot(report, null, null, null);
                return report;
            }

            List<string> sourceFiles;
            if (!string.IsNullOrEmpty(sourceFilePath) && File.Exists(sourceFilePath)) {
                sourceFiles = CollectFolderAndExplicitSources(definition, sourceFilePath);
                IsoFxStaticAuditor.AuditFiles(sourceFiles, report);
            } else {
                sourceFiles = FindAllSourceFilesForDefinition(definition, includeGeneratedFiles: true);
                if (sourceFiles.Count > 0) {
                    IsoFxStaticAuditor.AuditFiles(sourceFiles, report);
                }
            }

            FxCustomAssetsStatus customAssets = AuditCustomFolderForDefinition(
                definition.GetType().Name,
                sourceFiles,
                report,
                includeStaticSourceValidation: sourceFiles.Count == 0);

            List<string> normalizedSourceFiles = NormalizeAssetPaths(sourceFiles, customAssets);
            IsoFxSimAuditor.AuditInternal(definition, simOptions, existingRig, report, customAssets, normalizedSourceFiles);
            return report;
        }

        internal static void EnsureStatusSnapshotForNonCompiledReport(
            FxAuditReport report,
            string fxId,
            string candidateFilePath) {
            if (report == null) {
                return;
            }

            string folderName = ResolveFolderNameFromCandidate(fxId, candidateFilePath);
            var sourceFiles = new List<string>(4);
            string inferredClassName = folderName;
            string inferredExecMode = "Compiled";

            if (!string.IsNullOrEmpty(candidateFilePath) && File.Exists(candidateFilePath)) {
                sourceFiles.Add(candidateFilePath);
                try {
                    ScannedCSharpSyntax syntax = CSharpSyntaxScanner.Scan(File.ReadAllText(candidateFilePath));
                    for (int t = 0; t < syntax.Types.Count; t++) {
                        TypeDeclInfo td = syntax.Types[t];
                        for (int b = 0; b < td.BaseTypes.Count; b++) {
                            string bt = td.BaseTypes[b];
                            if (bt.IndexOf("IFxScriptedFx", StringComparison.Ordinal) >= 0) {
                                inferredExecMode = "Scripted";
                            } else if (bt.IndexOf("IPureFx", StringComparison.Ordinal) >= 0 && inferredExecMode != "Scripted") {
                                inferredExecMode = "Pure";
                            }

                            if (bt.IndexOf("FxDefinitionBase", StringComparison.Ordinal) >= 0 ||
                                bt.IndexOf("IFxDefinition", StringComparison.Ordinal) >= 0 ||
                                bt.IndexOf("IPureFx", StringComparison.Ordinal) >= 0) {
                                inferredClassName = td.Name;
                            }
                        }
                    }
                } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                    UnityEngine.Debug.LogWarning($"[FxAuditorRunner] Failed to scan candidate definition source '{candidateFilePath}' ({ex.GetType().Name}): {ex.Message}");
                }
            }

            FxCustomAssetsStatus customAssets = null;
            if (!string.IsNullOrEmpty(folderName)) {
                string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{folderName}";
                string fullFolder = Path.GetFullPath(folderAssetPath);
                if (Directory.Exists(fullFolder)) {
                    string[] csFiles = Directory.GetFiles(fullFolder, "*.cs", SearchOption.AllDirectories);
                    Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < csFiles.Length; i++) {
                        string norm = csFiles[i].Replace('\\', '/');
                        if (norm.IndexOf("/Generated/", StringComparison.OrdinalIgnoreCase) >= 0) {
                            continue;
                        }

                        if (!ContainsNormalizedPath(sourceFiles, csFiles[i])) {
                            sourceFiles.Add(csFiles[i]);
                        }
                    }

                    customAssets = FxCustomAssetAuditBridge.AuditDefinitionFolder(
                        folderName,
                        folderAssetPath,
                        report,
                        includeStaticSourceValidation: string.IsNullOrEmpty(candidateFilePath));
                }
            }

            List<string> normalizedSources = NormalizeAssetPaths(sourceFiles, customAssets);
            IsoFxSimAuditor.PopulateEarlyStatusSnapshot(
                report,
                definition: null,
                customAssetsFromDisk: customAssets,
                sourceFiles: normalizedSources,
                inferredClassName: inferredClassName,
                inferredExecutionMode: inferredExecMode);
        }

        public static List<FxAuditReport> AuditAllDefinitions(SimAuditOptions simOptions = null) {
            List<IFxDefinition> definitions = DiscoverAllDefinitions();
            var reports = new List<FxAuditReport>(definitions.Count);

            using (var rig = new IsoStagingRig()) {
                for (int i = 0; i < definitions.Count; i++) {
                    reports.Add(AuditDefinitionFull(definitions[i], sourceFilePath: null, simOptions, rig));
                }
            }

            return reports;
        }

        private static FxCustomAssetsStatus AuditCustomFolderForDefinition(
            string typeName,
            List<string> sourceFiles,
            FxAuditReport report,
            bool includeStaticSourceValidation) {
            string fxFolderAssetPath = string.Empty;
            string fxFolderName = typeName;

            if (sourceFiles != null) {
                for (int i = 0; i < sourceFiles.Count; i++) {
                    string norm = sourceFiles[i].Replace('\\', '/');
                    int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
                    string rel = idx >= 0 ? norm.Substring(idx + 1) : norm;
                    if (FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(rel, out string folderClass, out string folderPath)) {
                        fxFolderName = folderClass;
                        fxFolderAssetPath = folderPath;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(fxFolderAssetPath) && !string.IsNullOrWhiteSpace(typeName)) {
                string candidateAssetFolder = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{typeName}";
                if (Directory.Exists(Path.GetFullPath(candidateAssetFolder))) {
                    fxFolderAssetPath = candidateAssetFolder;
                }
            }

            if (string.IsNullOrEmpty(fxFolderAssetPath)) {
                return new FxCustomAssetsStatus();
            }

            return FxCustomAssetAuditBridge.AuditDefinitionFolder(
                fxFolderName,
                fxFolderAssetPath,
                report,
                includeStaticSourceValidation);
        }

        private static List<string> CollectFolderAndExplicitSources(IFxDefinition definition, string explicitSourcePath) {
            List<string> files = FindAllSourceFilesForDefinition(definition, includeGeneratedFiles: true);
            if (!string.IsNullOrEmpty(explicitSourcePath) && !ContainsNormalizedPath(files, explicitSourcePath)) {
                files.Insert(0, explicitSourcePath);
            }

            return files;
        }

        private static string ResolveFolderNameFromCandidate(string fxId, string candidateFilePath) {
            if (!string.IsNullOrEmpty(candidateFilePath)) {
                string norm = candidateFilePath.Replace('\\', '/');
                int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
                string rel = idx >= 0 ? norm.Substring(idx + 1) : norm;
                if (FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(rel, out string folderClass, out _)) {
                    return folderClass;
                }
            }

            if (!string.IsNullOrWhiteSpace(fxId) && !string.Equals(fxId, "*", StringComparison.Ordinal)) {
                string directFolder = Path.GetFullPath($"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{fxId}");
                if (Directory.Exists(directFolder)) {
                    return fxId;
                }

                string pascal = fxId.Replace("_", string.Empty);
                string pascalFolder = Path.GetFullPath($"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{pascal}");
                if (Directory.Exists(pascalFolder)) {
                    return pascal;
                }

                string fxSuffixFolder = Path.GetFullPath($"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{pascal}Fx");
                if (Directory.Exists(fxSuffixFolder)) {
                    return pascal + "Fx";
                }
            }

            return string.Empty;
        }

        private static bool ContainsNormalizedPath(List<string> list, string targetPath) {
            string targetFull = Path.GetFullPath(targetPath);
            for (int i = 0; i < list.Count; i++) {
                if (string.Equals(Path.GetFullPath(list[i]), targetFull, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }

            return false;
        }

        private static List<string> NormalizeAssetPaths(
            List<string> csFiles,
            FxCustomAssetsStatus customAssets) {
            var result = new List<string>(16);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (csFiles != null) {
                for (int i = 0; i < csFiles.Count; i++) {
                    string rel = ToAssetPath(csFiles[i]);
                    if (seen.Add(rel)) {
                        result.Add(rel);
                    }
                }
            }

            if (customAssets != null) {
                for (int i = 0; i < customAssets.Shaders.Count; i++) {
                    string p = customAssets.Shaders[i].SnippetPath;
                    if (!string.IsNullOrEmpty(p) && seen.Add(p)) {
                        result.Add(p);
                    }
                }

                for (int i = 0; i < customAssets.Includes.Count; i++) {
                    string p = customAssets.Includes[i].AssetPath;
                    if (!string.IsNullOrEmpty(p) && seen.Add(p)) {
                        result.Add(p);
                    }
                }

                for (int i = 0; i < customAssets.Svgs.Count; i++) {
                    string p = customAssets.Svgs[i].AssetPath;
                    if (!string.IsNullOrEmpty(p) && seen.Add(p)) {
                        result.Add(p);
                    }
                }
            }

            return result;
        }

        private static string ToAssetPath(string path) {
            string norm = (path ?? string.Empty).Replace('\\', '/');
            int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            return idx >= 0 ? norm.Substring(idx + 1) : norm;
        }
    }
}
