using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FxStudio.Shapes {
    public readonly struct ShapeTextureHandle {
        public ulong ContentHash { get; }
        public Texture2D Texture { get; }
        public Shape2DMetrics Metrics { get; }
        public bool IsValid => Texture != null && ContentHash != 0UL;

        internal ShapeTextureHandle(ulong contentHash, Texture2D texture, Shape2DMetrics metrics) {
            ContentHash = contentHash;
            Texture = texture;
            Metrics = metrics;
        }
    }

    public readonly struct ShapeMeshHandle {
        public ulong ContentHash { get; }
        public Mesh Mesh { get; }
        public CustomMesh3DMetrics Metrics { get; }
        public bool IsValid => Mesh != null && ContentHash != 0UL;

        internal ShapeMeshHandle(ulong contentHash, Mesh mesh, CustomMesh3DMetrics metrics) {
            ContentHash = contentHash;
            Mesh = mesh;
            Metrics = metrics;
        }
    }

    public static class FxShapeCache {
        private sealed class CacheEntry {
            public Texture2D Texture;
            public Shape2DMetrics Metrics;
            public int RefCount;
            public bool CreatedInPlayMode;
        }

        private sealed class MeshCacheEntry {
            public Mesh Mesh;
            public CustomMesh3DMetrics Metrics;
            public int RefCount;
            public bool CreatedInPlayMode;
        }

        private static readonly Dictionary<ulong, CacheEntry> Entries = new Dictionary<ulong, CacheEntry>(32);
        private static readonly Dictionary<ulong, MeshCacheEntry> MeshEntries = new Dictionary<ulong, MeshCacheEntry>(32);
        private static readonly List<ulong> s_removeKeys = new List<ulong>(32);

        public static int ActiveTextureEntryCount => Entries.Count;
        public static int ActiveMeshEntryCount => MeshEntries.Count;
        public static int ActiveEntryCount => Entries.Count + MeshEntries.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnDomainReload() {
#if UNITY_EDITOR
            ClearPlayModeEntries();
#else
            ClearAll();
#endif
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        private static void RegisterEditorCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= ClearAll;
            AssemblyReloadEvents.beforeAssemblyReload += ClearAll;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state) {
            if (state == PlayModeStateChange.ExitingPlayMode) {
                ClearPlayModeEntries();
            }
        }

        private static void ClearPlayModeEntries() {
            s_removeKeys.Clear();
            foreach (KeyValuePair<ulong, CacheEntry> kv in Entries) {
                if (kv.Value.CreatedInPlayMode || kv.Value.Texture == null) {
                    DestroyUnityObjectImmediate(kv.Value.Texture);
                    s_removeKeys.Add(kv.Key);
                }
            }

            for (int i = 0; i < s_removeKeys.Count; i++) {
                Entries.Remove(s_removeKeys[i]);
            }

            s_removeKeys.Clear();
            foreach (KeyValuePair<ulong, MeshCacheEntry> kv in MeshEntries) {
                if (kv.Value.CreatedInPlayMode || kv.Value.Mesh == null) {
                    DestroyUnityObjectImmediate(kv.Value.Mesh);
                    s_removeKeys.Add(kv.Key);
                }
            }

            for (int i = 0; i < s_removeKeys.Count; i++) {
                MeshEntries.Remove(s_removeKeys[i]);
            }

            s_removeKeys.Clear();
        }
#endif

        public static ShapeTextureHandle Acquire2D(CustomShape2DSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("Cannot acquire CustomShape2DSpec that is null.");
            }

            ulong key = spec.ContentHash;
            if (Entries.TryGetValue(key, out CacheEntry existing)) {
                if (existing.Texture != null) {
                    existing.RefCount++;
                    return new ShapeTextureHandle(key, existing.Texture, existing.Metrics);
                }

                Entries.Remove(key);
            }

            Texture2D tex = FxShape2DRasterizer.Rasterize(spec, out Shape2DMetrics metrics);
            Entries[key] = new CacheEntry {
                Texture = tex,
                Metrics = metrics,
                RefCount = 1,
                CreatedInPlayMode = Application.isPlaying
            };

            return new ShapeTextureHandle(key, tex, metrics);
        }

        public static void Release2D(ulong contentHash) {
            if (contentHash == 0UL) {
                return;
            }

            if (!Entries.TryGetValue(contentHash, out CacheEntry entry)) {
                return;
            }

            entry.RefCount--;
            if (entry.RefCount > 0) {
                return;
            }

            Entries.Remove(contentHash);
            DestroyUnityObject(entry.Texture);
        }

        public static int GetRefCount(ulong contentHash) {
            return Entries.TryGetValue(contentHash, out CacheEntry entry) ? entry.RefCount : 0;
        }

        public static ShapeMeshHandle AcquireMesh3D(CustomMesh3DSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("Cannot acquire CustomMesh3DSpec that is null.");
            }

            ulong key = spec.ContentHash;
            if (MeshEntries.TryGetValue(key, out MeshCacheEntry existing)) {
                if (existing.Mesh != null) {
                    existing.RefCount++;
                    return new ShapeMeshHandle(key, existing.Mesh, existing.Metrics);
                }

                MeshEntries.Remove(key);
            }

            Mesh mesh = FxCustomMesh3DGenerator.Generate(spec, out CustomMesh3DMetrics metrics);
            MeshEntries[key] = new MeshCacheEntry {
                Mesh = mesh,
                Metrics = metrics,
                RefCount = 1,
                CreatedInPlayMode = Application.isPlaying
            };

            return new ShapeMeshHandle(key, mesh, metrics);
        }

        public static void ReleaseMesh3D(ulong contentHash) {
            if (contentHash == 0UL) {
                return;
            }

            if (!MeshEntries.TryGetValue(contentHash, out MeshCacheEntry entry)) {
                return;
            }

            entry.RefCount--;
            if (entry.RefCount > 0) {
                return;
            }

            MeshEntries.Remove(contentHash);
            DestroyUnityObject(entry.Mesh);
        }

        public static int GetMeshRefCount(ulong contentHash) {
            return MeshEntries.TryGetValue(contentHash, out MeshCacheEntry entry) ? entry.RefCount : 0;
        }

        public static void ClearAll() {
            foreach (KeyValuePair<ulong, CacheEntry> kv in Entries) {
                DestroyUnityObjectImmediate(kv.Value.Texture);
            }

            Entries.Clear();

            foreach (KeyValuePair<ulong, MeshCacheEntry> kv in MeshEntries) {
                DestroyUnityObjectImmediate(kv.Value.Mesh);
            }

            MeshEntries.Clear();
        }

        private static void DestroyUnityObject(UnityEngine.Object obj) {
            if (obj == null) {
                return;
            }

            if (Application.isPlaying) {
                UnityEngine.Object.Destroy(obj);
            } else {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        private static void DestroyUnityObjectImmediate(UnityEngine.Object obj) {
            if (obj == null) {
                return;
            }

            UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
