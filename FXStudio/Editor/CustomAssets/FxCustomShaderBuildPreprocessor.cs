using System.Collections.Generic;
using FxStudio.Shaders;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace FxStudio.Editor.CustomAssets {
    public sealed class FxCustomShaderBuildPreprocessor : IPreprocessBuildWithReport {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report) {
            FxCustomAssetSyncReport syncReport;
            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                syncReport = FxCustomAssetSyncService.SyncAllDefinitions(importChanges: true);
                FxCustomShaderGenerator.RebuildCatalogAsset(out _);
            }

            var failures = new List<string>();
            if (syncReport != null && !syncReport.Success) {
                failures.AddRange(syncReport.Errors);
            }

            FxCustomShaderCatalogSO catalog = AssetDatabase.LoadAssetAtPath<FxCustomShaderCatalogSO>(
                FxCustomShaderGenerator.CatalogAssetPath);
            if (catalog != null) {
                IReadOnlyList<FxCustomShaderEntry> entries = catalog.Entries;
                for (int i = 0; i < entries.Count; i++) {
                    FxCustomShaderEntry entry = entries[i];
                    if (entry.CompileFailed) {
                        failures.Add($"'{entry.CustomShaderId}': {entry.LastCompileError}");
                    } else if (entry.ShaderAsset == null) {
                        failures.Add($"'{entry.CustomShaderId}': Missing generated Shader asset.");
                    }
                }
            }

            if (failures.Count > 0) {
                throw new BuildFailedException(
                    $"[FxStudio] Cannot build player with {failures.Count} broken custom shader(s):\n- " +
                    string.Join("\n- ", failures));
            }
        }
    }
}
