using System;
using System.Collections.Generic;
using System.IO;
using FxStudio.Core;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.CustomAssets {
    public sealed class FxCustomAssetPostprocessor : AssetPostprocessor {
        private static readonly Dictionary<string, string> PendingDirtyFolders =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> PendingDirtySvgOnlyFolders =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static bool s_pendingTemplateChanged;
        private static bool s_pendingCatalogDirty;
        private static bool s_flushScheduled;
        private static bool s_isSyncing;
        private static int s_suppressionDepth;

        public readonly struct AutoSyncSuppressionScope : IDisposable {
            private readonly bool _active;

            internal AutoSyncSuppressionScope(bool active) {
                _active = active;
            }

            public void Dispose() {
                if (_active && s_suppressionDepth > 0) {
                    s_suppressionDepth--;
                }
            }
        }

        public static AutoSyncSuppressionScope SuppressAutoSync() {
            s_suppressionDepth++;
            return new AutoSyncSuppressionScope(active: true);
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths) {
            if (s_isSyncing || s_suppressionDepth > 0 || AssetDatabase.IsAssetImportWorkerProcess()) {
                return;
            }

            bool templateChanged = false;
            bool catalogDirty = false;
            var dirtyFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var dirtySvgOnlyFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            CollectAffectedFolders(importedAssets, dirtyFolders, dirtySvgOnlyFolders, ref templateChanged, ref catalogDirty);
            CollectAffectedFolders(deletedAssets, dirtyFolders, dirtySvgOnlyFolders, ref templateChanged, ref catalogDirty);
            CollectAffectedFolders(movedAssets, dirtyFolders, dirtySvgOnlyFolders, ref templateChanged, ref catalogDirty);
            CollectAffectedFolders(movedFromAssetPaths, dirtyFolders, dirtySvgOnlyFolders, ref templateChanged, ref catalogDirty);

            if (!templateChanged && !catalogDirty && dirtyFolders.Count == 0 && dirtySvgOnlyFolders.Count == 0) {
                return;
            }

            FxCustomShaderGenerator.InvalidateSnippetMetadataCache();

            if (templateChanged) {
                s_pendingTemplateChanged = true;
            }

            if (catalogDirty) {
                s_pendingCatalogDirty = true;
            }

            foreach (KeyValuePair<string, string> kv in dirtyFolders) {
                PendingDirtyFolders[kv.Key] = kv.Value;
            }

            foreach (KeyValuePair<string, string> kv in dirtySvgOnlyFolders) {
                PendingDirtySvgOnlyFolders[kv.Key] = kv.Value;
            }

            ScheduleDeferredSync();
        }

        private static void ScheduleDeferredSync() {
            if (s_flushScheduled) {
                return;
            }

            s_flushScheduled = true;
            EditorApplication.delayCall += FlushPendingSyncOnDelayCall;
        }

        private static void FlushPendingSyncOnDelayCall() {
            s_flushScheduled = false;

            if (AssetDatabase.IsAssetImportWorkerProcess()) {
                ClearPendingSyncState();
                return;
            }

            if (s_isSyncing || s_suppressionDepth > 0 || EditorApplication.isCompiling || EditorApplication.isUpdating) {
                if (HasPendingSyncWork()) {
                    ScheduleDeferredSync();
                }

                return;
            }

            if (!HasPendingSyncWork()) {
                return;
            }

            bool templateChanged = s_pendingTemplateChanged;
            bool catalogDirty = s_pendingCatalogDirty;
            var dirtyFolders = new Dictionary<string, string>(PendingDirtyFolders, StringComparer.OrdinalIgnoreCase);
            var dirtySvgOnlyFolders = new Dictionary<string, string>(PendingDirtySvgOnlyFolders, StringComparer.OrdinalIgnoreCase);
            ClearPendingSyncState();

            s_isSyncing = true;
            try {
                FxCustomAssetSyncReport report;
                if (templateChanged) {
                    report = FxCustomAssetSyncService.SyncAllDefinitions(importChanges: true);
                } else {
                    report = new FxCustomAssetSyncReport { Success = true };
                    foreach (KeyValuePair<string, string> kv in dirtyFolders) {
                        FxCustomAssetSyncService.SyncDefinitionFolder(
                            kv.Key,
                            kv.Value,
                            report,
                            updateCatalog: false,
                            importChanges: true);
                    }

                    foreach (KeyValuePair<string, string> kv in dirtySvgOnlyFolders) {
                        if (dirtyFolders.ContainsKey(kv.Key)) {
                            continue;
                        }

                        FxSvgSyncResult svgRes = FxSvgCodeGenerator.SyncFolderSvgs(kv.Key, kv.Value, importIfChanged: true);
                        report.SyncedSvgs += svgRes.ParsedSvgCount;
                        if (!svgRes.Success) {
                            report.Errors.AddRange(svgRes.Errors);
                            report.Success = false;
                        }
                    }

                    if (dirtyFolders.Count > 0 || catalogDirty) {
                        FxCustomShaderGenerator.RebuildCatalogAsset(out _);
                    }
                }

                for (int i = 0; i < report.Warnings.Count; i++) {
                    Debug.LogWarning($"[FxStudio.CustomAssets] {report.Warnings[i]}");
                }

                for (int i = 0; i < report.Errors.Count; i++) {
                    Debug.LogError($"[FxStudio.CustomAssets] {report.Errors[i]}");
                }

                FxCustomAssetSyncService.NotifyCustomAssetsChanged();
            } finally {
                s_isSyncing = false;
                if (HasPendingSyncWork()) {
                    ScheduleDeferredSync();
                }
            }
        }

        private static bool HasPendingSyncWork() {
            return s_pendingTemplateChanged ||
                   s_pendingCatalogDirty ||
                   PendingDirtyFolders.Count > 0 ||
                   PendingDirtySvgOnlyFolders.Count > 0;
        }

        private static void ClearPendingSyncState() {
            s_pendingTemplateChanged = false;
            s_pendingCatalogDirty = false;
            PendingDirtyFolders.Clear();
            PendingDirtySvgOnlyFolders.Clear();
        }

        private static void CollectAffectedFolders(
            string[] paths,
            Dictionary<string, string> dirtyFolders,
            Dictionary<string, string> dirtySvgOnlyFolders,
            ref bool templateChanged,
            ref bool catalogDirty) {
            if (paths == null) {
                return;
            }

            string defsPrefix = FxStudioPaths.DefinitionsFolder + "/";
            string generatedSegment = $"/{FxCustomShaderGenerator.GeneratedSubfolderName}/";

            for (int i = 0; i < paths.Length; i++) {
                string path = paths[i];
                if (string.IsNullOrEmpty(path)) {
                    continue;
                }

                string norm = path.Replace('\\', '/');
                if (string.Equals(norm, FxCustomShaderGenerator.TemplateAssetPath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(norm, FxCustomShaderGenerator.LitTemplateAssetPath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(norm, FxStudioPaths.CustomShaderTypesIncludePath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(norm, FxStudioPaths.CustomShaderStdLibIncludePath, StringComparison.OrdinalIgnoreCase)) {
                    templateChanged = true;
                    continue;
                }

                if (string.Equals(norm, FxCustomShaderGenerator.CatalogAssetPath, StringComparison.OrdinalIgnoreCase)) {
                    catalogDirty = true;
                    continue;
                }

                if (norm.IndexOf(generatedSegment, StringComparison.OrdinalIgnoreCase) >= 0) {
                    if (norm.StartsWith(defsPrefix, StringComparison.OrdinalIgnoreCase) &&
                        norm.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)) {
                        catalogDirty = true;
                    }

                    continue;
                }

                bool isSvg = norm.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
                bool isCustomHlsl = FxCustomShaderGenerator.IsCustomShaderSourcePath(norm);
                bool isLocalIncludeHlsl = !isCustomHlsl && norm.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase);
                if (isSvg || isCustomHlsl || isLocalIncludeHlsl) {
                    if (FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(norm, out string fxClassName, out string fxFolderPath)) {
                        dirtyFolders[fxClassName] = fxFolderPath;
                    }

                    continue;
                }

                if (norm.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                    !norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase) &&
                    FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(norm, out string csFxClass, out string csFxFolder)) {
                    string fullFolder = Path.GetFullPath(csFxFolder);
                    if (Directory.Exists(fullFolder) &&
                        Directory.GetFiles(fullFolder, "*.svg", SearchOption.AllDirectories).Length > 0) {
                        dirtySvgOnlyFolders[csFxClass] = csFxFolder;
                    }
                }
            }
        }
    }
}
