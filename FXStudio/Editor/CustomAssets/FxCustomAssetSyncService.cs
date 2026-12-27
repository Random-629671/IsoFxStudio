using System;
using System.Collections.Generic;
using System.IO;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.CustomAssets {
    public sealed class FxCustomAssetSyncReport {
        public bool Success;
        public int SyncedFolders;
        public int SyncedSvgs;
        public int CompiledShaders;
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
    }

    [InitializeOnLoad]
    public static class FxCustomAssetSyncService {
        public static event Action OnCustomAssetsChanged;

        static FxCustomAssetSyncService() {
            FxEmbeddedSvgRegistry.SetEditorFallbackLoader(TryLoadSvgInEditorFallback);
            EditorApplication.delayCall += EnsureCustomShaderCatalogSynchronized;
        }

        internal static void NotifyCustomAssetsChanged() {
            OnCustomAssetsChanged?.Invoke();
        }

        [MenuItem("FxStudio/Rebuild Custom FX Assets (SVG & Shaders)", priority = 55)]
        public static void RebuildAllMenu() {
            FxCustomAssetSyncReport report = SyncAllDefinitions(importChanges: true);
            for (int i = 0; i < report.Warnings.Count; i++) {
                Debug.LogWarning($"[FxStudio.CustomAssets] {report.Warnings[i]}");
            }

            if (report.Success) {
                Debug.Log(
                    $"[FxStudio.CustomAssets] Rebuilt {report.SyncedFolders} custom FX directory(ies): " +
                    $"{report.SyncedSvgs} SVG(s), {report.CompiledShaders} custom shader(s).");
            } else {
                for (int i = 0; i < report.Errors.Count; i++) {
                    Debug.LogError($"[FxStudio.CustomAssets] {report.Errors[i]}");
                }
            }
        }

        public static void EnsureCustomShaderCatalogSynchronized() {
            if (AssetDatabase.IsAssetImportWorkerProcess() || Application.isBatchMode) {
                return;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating) {
                EditorApplication.delayCall += EnsureCustomShaderCatalogSynchronized;
                return;
            }

            if (!IsCustomShaderCatalogOutOfSync()) {
                return;
            }

            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                FxCustomShaderGenerator.RebuildCatalogAsset(out bool changed);
                if (changed) {
                    Debug.Log("[FxStudio.CustomAssets] Auto-synchronized FxCustomShaderCatalog from Definitions/.");
                }
            }
        }

        public static bool IsCustomShaderCatalogOutOfSync() {
            string defsFull = Path.GetFullPath(FxStudioPaths.DefinitionsFolder);
            var expectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var snippetPathsById = new Dictionary<string, (string FolderName, string SnippetName, string SnippetAssetPath, string GeneratedShaderAssetPath)>(StringComparer.OrdinalIgnoreCase);

            if (Directory.Exists(defsFull)) {
                string[] subDirs = Directory.GetDirectories(defsFull, "*", SearchOption.TopDirectoryOnly);
                for (int d = 0; d < subDirs.Length; d++) {
                    string folderName = Path.GetFileName(subDirs[d]);
                    if (string.IsNullOrWhiteSpace(folderName) ||
                        string.Equals(folderName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    string folderAssetPath = $"{FxStudioPaths.DefinitionsFolder}/{folderName}";
                    List<FxCustomShaderGenerator.DiscoveredSnippetSource> discovered =
                        FxCustomShaderGenerator.DiscoverFolderSnippets(folderName, folderAssetPath);
                    for (int s = 0; s < discovered.Count; s++) {
                        FxCustomShaderGenerator.DiscoveredSnippetSource item = discovered[s];
                        expectedIds.Add(item.CustomShaderId);
                        string genPath = FxCustomShaderGenerator.GetGeneratedShaderAssetPath(folderName, item.SnippetName);
                        snippetPathsById[item.CustomShaderId] = (folderName, item.SnippetName, item.SourceAssetPath, genPath);
                    }
                }
            }

            FxCustomShaderCatalogSO catalog = AssetDatabase.LoadAssetAtPath<FxCustomShaderCatalogSO>(FxCustomShaderGenerator.CatalogAssetPath);
            if (catalog == null) {
                return expectedIds.Count > 0;
            }

            if (catalog.Entries.Count != expectedIds.Count) {
                return true;
            }

            for (int i = 0; i < catalog.Entries.Count; i++) {
                FxCustomShaderEntry entry = catalog.Entries[i];
                if (string.IsNullOrWhiteSpace(entry.CustomShaderId) || !expectedIds.Contains(entry.CustomShaderId)) {
                    return true;
                }

                if (!entry.CompileFailed && entry.ShaderAsset == null) {
                    return true;
                }

                if (snippetPathsById.TryGetValue(entry.CustomShaderId, out var info) &&
                    FxCustomShaderGenerator.IsGeneratedShaderStale(info.SnippetAssetPath, info.GeneratedShaderAssetPath, info.SnippetName)) {
                    return true;
                }

                if (entry.ShaderAsset != null && ShaderUtil.ShaderHasError(entry.ShaderAsset) != entry.CompileFailed) {
                    return true;
                }
            }

            return false;
        }

        public static FxCustomAssetSyncReport SyncAllDefinitions(bool importChanges = true) {
            var report = new FxCustomAssetSyncReport { Success = true };
            string defsFull = Path.GetFullPath(IsoFxStaticAuditor.DefaultDefinitionsDirectory);
            if (!Directory.Exists(defsFull)) {
                return report;
            }

            string[] subDirs = Directory.GetDirectories(defsFull, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < subDirs.Length; i++) {
                string fxClassName = Path.GetFileName(subDirs[i]);
                if (string.IsNullOrWhiteSpace(fxClassName) ||
                    string.Equals(fxClassName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{fxClassName}";
                SyncDefinitionFolder(fxClassName, folderAssetPath, report, updateCatalog: false, importChanges: importChanges);
            }

            FxCustomShaderGenerator.RebuildCatalogAsset(out _);
            report.Success = report.Errors.Count == 0;
            NotifyCustomAssetsChanged();
            return report;
        }

        public static void SyncDefinitionFolder(
            string fxClassName,
            string fxFolderAssetPath,
            FxCustomAssetSyncReport report,
            bool updateCatalog = true,
            bool importChanges = true) {
            if (string.IsNullOrWhiteSpace(fxClassName) || string.IsNullOrWhiteSpace(fxFolderAssetPath)) {
                return;
            }

            report.SyncedFolders++;

            FxSvgSyncResult svgRes = FxSvgCodeGenerator.SyncFolderSvgs(fxClassName, fxFolderAssetPath, importChanges);
            report.SyncedSvgs += svgRes.ParsedSvgCount;
            if (!svgRes.Success) {
                report.Errors.AddRange(svgRes.Errors);
            }

            List<FxCustomShaderCompileResult> shaderResults = FxCustomShaderGenerator.SyncFolderSnippets(
                fxClassName,
                fxFolderAssetPath,
                updateCatalog);

            for (int s = 0; s < shaderResults.Count; s++) {
                FxCustomShaderCompileResult sr = shaderResults[s];
                report.CompiledShaders++;
                report.Warnings.AddRange(sr.Warnings);
                if (!sr.Success) {
                    report.Errors.AddRange(sr.Errors);
                }
            }

            report.Success = report.Errors.Count == 0;
            if (updateCatalog) {
                NotifyCustomAssetsChanged();
            }
        }

        public static bool TryExtractFxFolderFromAssetPath(
            string assetPath,
            out string fxClassName,
            out string fxFolderAssetPath) {
            fxClassName = string.Empty;
            fxFolderAssetPath = string.Empty;
            if (string.IsNullOrWhiteSpace(assetPath)) {
                return false;
            }

            string norm = assetPath.Replace('\\', '/');
            string prefix = IsoFxStaticAuditor.DefaultDefinitionsDirectory + "/";
            if (!norm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) {
                return false;
            }

            string remainder = norm.Substring(prefix.Length);
            int slash = remainder.IndexOf('/');
            if (slash <= 0) {
                return false;
            }

            fxClassName = remainder.Substring(0, slash);
            if (string.Equals(fxClassName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                fxClassName = string.Empty;
                return false;
            }

            fxFolderAssetPath = prefix + fxClassName;
            return true;
        }

        private static bool TryLoadSvgInEditorFallback(
            string ownerDefinitionTypeName,
            string svgRelativePath,
            out FxSvgDocumentData document) {
            document = null;
            if (string.IsNullOrWhiteSpace(ownerDefinitionTypeName) || string.IsNullOrWhiteSpace(svgRelativePath)) {
                return false;
            }

            string cleanRel = svgRelativePath.Trim().Replace('\\', '/').TrimStart('/');
            string fxDirFull = Path.GetFullPath($"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{ownerDefinitionTypeName}");
            if (!Directory.Exists(fxDirFull)) {
                return false;
            }

            string candidate = Path.Combine(fxDirFull, cleanRel);
            if (!File.Exists(candidate) && !cleanRel.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) {
                candidate = Path.Combine(fxDirFull, cleanRel + ".svg");
            }

            if (!File.Exists(candidate)) {
                string[] allSvgs = Directory.GetFiles(fxDirFull, "*.svg", SearchOption.AllDirectories);
                for (int i = 0; i < allSvgs.Length; i++) {
                    string name = Path.GetFileName(allSvgs[i]);
                    string stem = Path.GetFileNameWithoutExtension(allSvgs[i]);
                    if (string.Equals(name, cleanRel, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(stem, cleanRel, StringComparison.OrdinalIgnoreCase)) {
                        candidate = allSvgs[i];
                        break;
                    }
                }
            }

            if (!File.Exists(candidate)) {
                return false;
            }

            string xml = File.ReadAllText(candidate);
            document = FxSvgDocumentParser.ParseSvgXml(xml, candidate);
            return document != null;
        }
    }
}
