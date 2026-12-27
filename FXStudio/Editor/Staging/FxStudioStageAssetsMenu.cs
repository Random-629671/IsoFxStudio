using System.Collections.Generic;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Staging {
    public static class FxStudioStageAssetsMenu {
        private const string EditorAssetsFolder = FxStudioPaths.EditorAssetsFolder;

        [MenuItem("FxStudio/Staging/Initialize Profile & DummyRig Assets")]
        public static void InitializeStagingAssetsMenu() {
            EnsureStagingAssetsExist();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[FxStudio] Initialized PreviewStageProfile.asset and DummyRig.prefab.");
        }

        [MenuItem("FxStudio/Staging/Reset Stage Profile To Defaults")]
        public static void ResetStageProfileToDefaultsMenu() {
            EnsureFolderExists(EditorAssetsFolder);
            PreviewStageProfile profile = AssetDatabase.LoadAssetAtPath<PreviewStageProfile>(PreviewStageProfile.DefaultAssetPath);
            if (profile == null) {
                profile = ScriptableObject.CreateInstance<PreviewStageProfile>();
                AssetDatabase.CreateAsset(profile, PreviewStageProfile.DefaultAssetPath);
            } else {
                profile.ResetToDefaults();
                EditorUtility.SetDirty(profile);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[FxStudio] Reset PreviewStageProfile.asset to default obsidian contrast, URP Bloom/ACES, and auto-framing settings.");
        }

        [MenuItem("FxStudio/Auditor/Audit All Definitions")]
        public static void AuditAllDefinitionsMenu() {
            List<FxAuditReport> reports = FxAuditorRunner.AuditAllDefinitions();
            int passedCount = 0;

            for (int i = 0; i < reports.Count; i++) {
                FxAuditReport report = reports[i];
                if (report.Passed) {
                    passedCount++;
                    Debug.Log(
                        $"[FxStudio Audit PASS] {report.FxId} | PeakParticles={report.Metrics.PeakAliveParticles} | " +
                        $"DrawCalls={report.Metrics.EstimatedDrawCalls} | Overdraw={report.Metrics.PeakOverdrawLayers:0.0}x | " +
                        $"BoundsR={report.Metrics.BoundsRadius:0.00}m | MinY={report.Metrics.MinY:0.00}m");
                } else {
                    Debug.LogError($"[FxStudio Audit FAIL] {report.FxId}\n{FxJson.SerializeAuditReport(report)}");
                }
            }

            Debug.Log($"[FxStudio] Completed auditing {reports.Count} definitions: {passedCount}/{reports.Count} passed.");
        }

        [MenuItem("FxStudio/Baker/Bake All Verified Definitions")]
        public static void BakeAllVerifiedDefinitionsMenu() {
            List<FxBakeResult> results = IsoFxPrefabBaker.BakeAllVerifiedDefinitions();
            Debug.Log($"[FxStudio Baker] Baked {results.Count} verified FX prefabs into '{IsoFxPrefabBaker.DefaultOutputRoot}'.");
        }

        public static void EnsureStagingAssetsExist() {
            EnsureFolderExists(EditorAssetsFolder);

            PreviewStageProfile profile = AssetDatabase.LoadAssetAtPath<PreviewStageProfile>(PreviewStageProfile.DefaultAssetPath);
            if (profile == null) {
                profile = ScriptableObject.CreateInstance<PreviewStageProfile>();
                AssetDatabase.CreateAsset(profile, PreviewStageProfile.DefaultAssetPath);
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PreviewStageProfile.DefaultDummyPrefabPath) == null) {
                Shader matteShader = Shader.Find("FxStudio/Editor/DummyMatte");
                if (matteShader == null) {
                    throw new FxStudioBuildException(
                        $"Missing editor staging shader 'FxStudio/Editor/DummyMatte'. Ensure {FxStudioPaths.EditorShadersFolder}/*.shader compiled cleanly.");
                }

                string casterMatPath = $"{EditorAssetsFolder}/DummyCaster.mat";
                string targetMatPath = $"{EditorAssetsFolder}/DummyTarget.mat";
                Material casterMat = AssetDatabase.LoadAssetAtPath<Material>(casterMatPath);
                if (casterMat == null) {
                    casterMat = new Material(matteShader) { name = "DummyCaster" };
                    AssetDatabase.CreateAsset(casterMat, casterMatPath);
                }

                Material targetMat = AssetDatabase.LoadAssetAtPath<Material>(targetMatPath);
                if (targetMat == null) {
                    targetMat = new Material(matteShader) { name = "DummyTarget" };
                    AssetDatabase.CreateAsset(targetMat, targetMatPath);
                }

                GameObject tempDummy = null;
                try {
                    tempDummy = DummyRigBuilder.CreateDummyHierarchy(casterMat, targetMat, profile);
                    PrefabUtility.SaveAsPrefabAsset(tempDummy, PreviewStageProfile.DefaultDummyPrefabPath);
                } finally {
                    if (tempDummy != null) {
                        Object.DestroyImmediate(tempDummy);
                    }
                }
            }
        }

        private static void EnsureFolderExists(string assetFolderPath) {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++) {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next)) {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
