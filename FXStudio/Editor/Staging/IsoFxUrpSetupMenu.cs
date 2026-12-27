using System.Collections.Generic;
using FxStudio.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Editor.Staging {
    public static class IsoFxUrpSetupMenu {
        [MenuItem("FxStudio/Install URP Optical Punch Renderer Feature", priority = 50)]
        public static void InstallOpticalPunchFeatureOnAllRenderers() {
#if !FXSTUDIO_HAS_URP
            Debug.LogWarning("[FxStudio] URP package is not active; cannot install IsoFxOpticalPunchRendererFeature.");
#else
            string[] guids = AssetDatabase.FindAssets("t:ScriptableRendererData");
            int addedCount = 0;
            int inspectedCount = 0;

            for (int i = 0; i < guids.Length; i++) {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ScriptableRendererData rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
                if (rendererData == null) {
                    continue;
                }

                inspectedCount++;
                if (EnsureFeatureOnRendererData(rendererData)) {
                    addedCount++;
                    Debug.Log($"[FxStudio] Installed IsoFxOpticalPunchRendererFeature on '{path}'.");
                }
            }

            if (addedCount > 0) {
                AssetDatabase.SaveAssets();
            }

            if (inspectedCount == 0) {
                Debug.LogWarning("[FxStudio] No ScriptableRendererData assets found in project.");
            } else if (addedCount == 0) {
                Debug.Log($"[FxStudio] IsoFxOpticalPunchRendererFeature is already installed on all {inspectedCount} ScriptableRendererData asset(s).");
            }
#endif
        }

#if FXSTUDIO_HAS_URP
        public static bool EnsureFeatureOnRendererData(ScriptableRendererData rendererData) {
            if (rendererData == null) {
                return false;
            }

            IReadOnlyList<ScriptableRendererFeature> existing = rendererData.rendererFeatures;
            for (int i = 0; i < existing.Count; i++) {
                if (existing[i] is IsoFxOpticalPunchRendererFeature) {
                    return false;
                }
            }

            var feature = ScriptableObject.CreateInstance<IsoFxOpticalPunchRendererFeature>();
            feature.name = nameof(IsoFxOpticalPunchRendererFeature);
            AssetDatabase.AddObjectToAsset(feature, rendererData);
            feature.SetActive(true);
            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssets();

            var serialized = new SerializedObject(rendererData);
            SerializedProperty featuresProp = serialized.FindProperty("m_RendererFeatures");
            SerializedProperty mapProp = serialized.FindProperty("m_RendererFeatureMap");

            int newIdx = featuresProp.arraySize;
            featuresProp.InsertArrayElementAtIndex(newIdx);
            featuresProp.GetArrayElementAtIndex(newIdx).objectReferenceValue = feature;

            if (mapProp != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId)) {
                while (mapProp.arraySize < newIdx) {
                    int padIdx = mapProp.arraySize;
                    mapProp.InsertArrayElementAtIndex(padIdx);
                    mapProp.GetArrayElementAtIndex(padIdx).longValue = 0L;
                }

                mapProp.InsertArrayElementAtIndex(newIdx);
                mapProp.GetArrayElementAtIndex(newIdx).longValue = localId;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            rendererData.SetDirty();
            EditorUtility.SetDirty(rendererData);
            return true;
        }
#endif
    }
}
