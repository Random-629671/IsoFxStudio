using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Runtime {
    public sealed partial class IsoFxRuntimeManager {
        public const int DefaultMaxPooledInstancesPerType = 32;
        public const int DefaultMaxPooledBakedMeshes = 32;
        public const int DefaultMaxPooledRibbonBuffersPerKey = 16;

        private readonly Dictionary<Type, IFxDefinition> _definitionByType = new Dictionary<Type, IFxDefinition>(16);
        private readonly Dictionary<string, IFxDefinition> _definitionById = new Dictionary<string, IFxDefinition>(16, StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Type, Stack<IsoFxInstance>> _poolsByType = new Dictionary<Type, Stack<IsoFxInstance>>(16);
        private readonly Stack<Mesh> _bakedMeshPool = new Stack<Mesh>(16);
        private readonly Dictionary<int, Stack<FxRibbonTrailBuffer>> _ribbonBufferPool = new Dictionary<int, Stack<FxRibbonTrailBuffer>>(8);

        private int _maxPooledInstancesPerType = DefaultMaxPooledInstancesPerType;
        private int _maxPooledBakedMeshes = DefaultMaxPooledBakedMeshes;
        private int _maxPooledRibbonBuffersPerKey = DefaultMaxPooledRibbonBuffersPerKey;

        public int MaxPooledInstancesPerType => _maxPooledInstancesPerType;
        public int MaxPooledBakedMeshes => _maxPooledBakedMeshes;
        public int MaxPooledRibbonBuffersPerKey => _maxPooledRibbonBuffersPerKey;
        public int PooledBakedMeshCount => _bakedMeshPool.Count;

        public int PooledCount<TFx>() where TFx : class, IFxDefinition {
            return _poolsByType.TryGetValue(typeof(TFx), out Stack<IsoFxInstance> stack) ? stack.Count : 0;
        }

        public bool HasDefinition(string fxId) {
            return !string.IsNullOrWhiteSpace(fxId) && _definitionById.ContainsKey(fxId);
        }

        public void ConfigurePoolCapacities(
            int maxInstancesPerType = DefaultMaxPooledInstancesPerType,
            int maxBakedMeshes = DefaultMaxPooledBakedMeshes,
            int maxRibbonBuffersPerKey = DefaultMaxPooledRibbonBuffersPerKey) {
            if (maxInstancesPerType < 1 || maxBakedMeshes < 1 || maxRibbonBuffersPerKey < 1) {
                throw new FxStudioBuildException(
                    $"Pool capacities must be >= 1, got instances={maxInstancesPerType}, meshes={maxBakedMeshes}, ribbons={maxRibbonBuffersPerKey}.");
            }

            _maxPooledInstancesPerType = maxInstancesPerType;
            _maxPooledBakedMeshes = maxBakedMeshes;
            _maxPooledRibbonBuffersPerKey = maxRibbonBuffersPerKey;
            EvictPoolsToConfiguredCapacities();
        }

        public void RegisterDefinition(IFxDefinition definition) {
            if (definition == null) {
                throw new FxStudioBuildException("Cannot register null IFxDefinition.");
            }

            Type defType = definition.GetType();
            _definitionByType[defType] = definition;
            _definitionById[definition.Meta.Id] = definition;
        }

        public void Prewarm<TFx>(int count) where TFx : class, IFxDefinition, new() {
            IFxDefinition def = GetOrCreateDefinition<TFx>();
            Prewarm(def, count);
        }

        public bool TryPrewarmById(string fxId, int count) {
            if (string.IsNullOrWhiteSpace(fxId) || !_definitionById.TryGetValue(fxId, out IFxDefinition def)) {
                return false;
            }

            Prewarm(def, count);
            return true;
        }

        public void Prewarm(IFxDefinition definition, int count) {
            if (definition == null) {
                throw new FxStudioBuildException("Cannot prewarm null IFxDefinition.");
            }

            if (count <= 0) {
                return;
            }

            EnsurePoolRoot();
            RegisterDefinition(definition);
            Type defType = definition.GetType();
            Stack<IsoFxInstance> stack = GetOrCreatePoolStack(defType);

            int targetCount = Mathf.Min(count, _maxPooledInstancesPerType);
            int needed = targetCount - stack.Count;
            for (int i = 0; i < needed; i++) {
                IsoFxInstance inst = CompilePoolInstance(definition, defType);
                inst.ResetForPool(_poolRoot);
                stack.Push(inst);
            }
        }

        public IsoFxInstance Play<TFx>(
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            IFxDefinition def = GetOrCreateDefinition<TFx>();
            return Play(def, position, rotation, paletteOverride, scale, seed);
        }

        public IsoFxInstance PlayBeam<TFx>(
            Vector3 startWorld,
            Vector3 endWorld,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            IFxDefinition def = GetOrCreateDefinition<TFx>();
            return PlayBeam(def, startWorld, endWorld, paletteOverride, scale, seed);
        }

        public IsoFxInstance PlayBeam(
            IFxDefinition definition,
            Vector3 startWorld,
            Vector3 endWorld,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            Vector3 delta = endWorld - startWorld;
            Quaternion rot = delta.sqrMagnitude > 1e-6f
                ? Quaternion.LookRotation(delta.normalized, Vector3.up)
                : Quaternion.identity;

            IsoFxInstance instance = PlayInternal(definition, startWorld, rot, paletteOverride, scale, seed, executeInitialStep: false);
            try {
                instance.SetEndpoints(startWorld, endWorld);
                instance.ExecuteInitialStep();
                return instance;
            } catch {
                Stop(instance);
                throw;
            }
        }

        public IsoFxInstance PlayBeamById(
            string fxId,
            Vector3 startWorld,
            Vector3 endWorld,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            IFxDefinition def = ResolveDefinitionByIdOrThrow(fxId);
            return PlayBeam(def, startWorld, endWorld, paletteOverride, scale, seed);
        }

        public bool TryPlayBeamById(
            string fxId,
            Vector3 startWorld,
            Vector3 endWorld,
            out IsoFxInstance instance,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            if (string.IsNullOrWhiteSpace(fxId) || !_definitionById.TryGetValue(fxId, out IFxDefinition def)) {
                instance = null;
                return false;
            }

            instance = PlayBeam(def, startWorld, endWorld, paletteOverride, scale, seed);
            return true;
        }

        public IsoFxInstance PlayOnRenderer<TFx>(
            Renderer targetRenderer,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            IFxDefinition def = GetOrCreateDefinition<TFx>();
            return PlayOnRenderer(def, targetRenderer, paletteOverride, scale, seed);
        }

        public IsoFxInstance PlayOnRendererById(
            string fxId,
            Renderer targetRenderer,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            IFxDefinition def = ResolveDefinitionByIdOrThrow(fxId);
            return PlayOnRenderer(def, targetRenderer, paletteOverride, scale, seed);
        }

        public IsoFxInstance PlayOnRenderer(
            IFxDefinition definition,
            Renderer targetRenderer,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            if (targetRenderer == null) {
                throw new FxStudioBuildException("PlayOnRenderer targetRenderer cannot be null.");
            }

            Transform targetTrans = targetRenderer.transform;
            if (targetRenderer is MeshRenderer meshRenderer) {
                IsoFxInstance instance = PlayInternal(
                    definition,
                    targetTrans.position,
                    targetTrans.rotation,
                    paletteOverride,
                    scale,
                    seed,
                    executeInitialStep: false);
                try {
                    instance.AttachLiveMeshRenderer(meshRenderer);
                    return instance;
                } catch {
                    Stop(instance);
                    throw;
                }
            }

            if (targetRenderer is SkinnedMeshRenderer skinnedRenderer) {
                IsoFxInstance instance = PlayInternal(
                    definition,
                    targetTrans.position,
                    targetTrans.rotation,
                    paletteOverride,
                    scale,
                    seed,
                    executeInitialStep: false);
                Mesh poseMesh = AcquireBakedMesh();
                try {
                    instance.AttachLiveSkinnedRenderer(skinnedRenderer, poseMesh);
                    return instance;
                } catch {
                    if (!instance.IsActive) {
                        ReleaseBakedMesh(poseMesh);
                    }

                    Stop(instance);
                    throw;
                }
            }

            throw new FxStudioBuildException(
                $"PlayOnRenderer supports MeshRenderer or SkinnedMeshRenderer, got '{targetRenderer.GetType().Name}'.");
        }

        public IsoFxInstance PlayAfterimage<TFx>(
            SkinnedMeshRenderer sourceSkinned,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            IFxDefinition def = GetOrCreateDefinition<TFx>();
            return PlayAfterimage(def, sourceSkinned, paletteOverride, scale, seed);
        }

        public IsoFxInstance PlayAfterimageById(
            string fxId,
            SkinnedMeshRenderer sourceSkinned,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            IFxDefinition def = ResolveDefinitionByIdOrThrow(fxId);
            return PlayAfterimage(def, sourceSkinned, paletteOverride, scale, seed);
        }

        public IsoFxInstance PlayAfterimage(
            IFxDefinition definition,
            SkinnedMeshRenderer sourceSkinned,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            if (sourceSkinned == null) {
                throw new FxStudioBuildException("PlayAfterimage sourceSkinned cannot be null.");
            }

            Transform sourceTrans = sourceSkinned.transform;
            IsoFxInstance instance = PlayInternal(
                definition,
                sourceTrans.position,
                sourceTrans.rotation,
                paletteOverride,
                scale,
                seed,
                executeInitialStep: false);
            Mesh snapshotMesh = AcquireBakedMesh();
            try {
                instance.AttachAfterimageSnapshot(sourceSkinned, snapshotMesh);
                return instance;
            } catch {
                if (!instance.IsActive) {
                    ReleaseBakedMesh(snapshotMesh);
                }

                Stop(instance);
                throw;
            }
        }

        public IsoFxInstance PlayById(
            string fxId,
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            IFxDefinition def = ResolveDefinitionByIdOrThrow(fxId);
            return Play(def, position, rotation, paletteOverride, scale, seed);
        }

        public bool TryPlayById(
            string fxId,
            Vector3 position,
            Quaternion rotation,
            out IsoFxInstance instance,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            if (string.IsNullOrWhiteSpace(fxId) || !_definitionById.TryGetValue(fxId, out IFxDefinition def)) {
                instance = null;
                return false;
            }

            instance = Play(def, position, rotation, paletteOverride, scale, seed);
            return true;
        }

        public IsoFxInstance Play(
            IFxDefinition definition,
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return PlayInternal(definition, position, rotation, paletteOverride, scale, seed, executeInitialStep: true);
        }

        private IsoFxInstance PlayInternal(
            IFxDefinition definition,
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride,
            float scale,
            uint seed,
            bool executeInitialStep) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) {
                throw new FxStudioBuildException($"Play scale must be finite and positive, got {scale}.");
            }

            EnsurePoolRoot();
            RegisterDefinition(definition);

            Type defType = definition.GetType();
            Stack<IsoFxInstance> stack = GetOrCreatePoolStack(defType);

            IsoFxInstance instance = null;
            while (stack.Count > 0) {
                IsoFxInstance candidate = stack.Pop();
                if (!candidate.Compiled.IsDisposed) {
                    instance = candidate;
                    break;
                }
            }

            if (instance == null) {
                instance = CompilePoolInstance(definition, defType);
            }

            FxPalette? palette = paletteOverride ?? definition.DefaultPalette;
            uint actualSeed = seed == 0u ? (++_seedCursor == 0u ? ++_seedCursor : _seedCursor) : seed;
            uint playId = ++_playSequence;

            instance.BeginPlayback(playId, position, rotation, palette, scale, actualSeed, executeInitialStep);
            _activeInstances.Add(instance);
            return instance;
        }

        public void StopEmitting(IsoFxInstance instance, float maxFadeTailSeconds = 2.0f) {
            if (instance == null || !ReferenceEquals(instance.Owner, this) || instance.IsInPool || !instance.IsPlaying) {
                return;
            }

            instance.BeginStopEmitting(maxFadeTailSeconds);
        }

        public void Stop(IsoFxInstance instance) {
            if (instance == null || !ReferenceEquals(instance.Owner, this) || instance.IsInPool || !instance.IsActive || instance.IsPendingStop) {
                return;
            }

            if (_isTicking) {
                instance.MarkPendingStop();
                if (!_pendingReturns.Contains(instance)) {
                    _pendingReturns.Add(instance);
                }

                return;
            }

            _activeInstances.Remove(instance);
            ReturnToPoolInternal(instance);
        }

        public void StopAll() {
            if (_isTicking) {
                for (int i = 0; i < _activeInstances.Count; i++) {
                    IsoFxInstance inst = _activeInstances[i];
                    if (inst == null || inst.IsInPool || inst.IsPendingStop) {
                        continue;
                    }

                    inst.MarkPendingStop();
                    if (!_pendingReturns.Contains(inst)) {
                        _pendingReturns.Add(inst);
                    }
                }

                return;
            }

            for (int i = _activeInstances.Count - 1; i >= 0; i--) {
                IsoFxInstance inst = _activeInstances[i];
                _activeInstances.RemoveAt(i);
                ReturnToPoolInternal(inst);
            }
        }

        public void ClearPools() {
            for (int i = _activeInstances.Count - 1; i >= 0; i--) {
                _activeInstances[i].DisposeCompiled();
            }

            _activeInstances.Clear();
            _pendingReturns.Clear();

            foreach (KeyValuePair<Type, Stack<IsoFxInstance>> kv in _poolsByType) {
                Stack<IsoFxInstance> stack = kv.Value;
                while (stack.Count > 0) {
                    stack.Pop().DisposeCompiled();
                }
            }

            _poolsByType.Clear();

            while (_bakedMeshPool.Count > 0) {
                Mesh m = _bakedMeshPool.Pop();
                if (m != null) {
                    if (Application.isPlaying) {
                        Destroy(m);
                    } else {
                        DestroyImmediate(m);
                    }
                }
            }

            foreach (KeyValuePair<int, Stack<FxRibbonTrailBuffer>> kv in _ribbonBufferPool) {
                kv.Value.Clear();
            }

            _ribbonBufferPool.Clear();
            if (s_liveManagerCount <= 0) {
                ShaderRecipeRegistry.CleanupCachedMaterials();
            }
        }

        public FxRibbonTrailBuffer AcquireRibbonTrailBuffer(int maxNodes, RibbonGeometryMode geometryMode) {
            int clampedNodes = Mathf.Clamp(maxNodes, 8, 128);
            int key = ((int)geometryMode << 12) | clampedNodes;
            if (_ribbonBufferPool.TryGetValue(key, out Stack<FxRibbonTrailBuffer> stack) && stack.Count > 0) {
                FxRibbonTrailBuffer reused = stack.Pop();
                reused.Clear();
                return reused;
            }

            return new FxRibbonTrailBuffer(clampedNodes, geometryMode);
        }

        public void ReleaseRibbonTrailBuffer(FxRibbonTrailBuffer buffer) {
            if (buffer == null) {
                return;
            }

            buffer.Clear();
            int key = ((int)buffer.GeometryMode << 12) | buffer.MaxNodes;
            if (!_ribbonBufferPool.TryGetValue(key, out Stack<FxRibbonTrailBuffer> stack)) {
                stack = new Stack<FxRibbonTrailBuffer>(Mathf.Min(8, _maxPooledRibbonBuffersPerKey));
                _ribbonBufferPool.Add(key, stack);
            }

            if (stack.Count < _maxPooledRibbonBuffersPerKey) {
                stack.Push(buffer);
            }
        }

        internal Mesh AcquireBakedMesh() {
            while (_bakedMeshPool.Count > 0) {
                Mesh pooled = _bakedMeshPool.Pop();
                if (pooled != null) {
                    return pooled;
                }
            }

            var created = new Mesh { name = "FxStudio_PooledBakedPoseMesh" };
            created.MarkDynamic();
            return created;
        }

        internal void ReleaseBakedMesh(Mesh mesh) {
            if (mesh == null) {
                return;
            }

            if (_bakedMeshPool.Count >= _maxPooledBakedMeshes) {
                if (Application.isPlaying) {
                    Destroy(mesh);
                } else {
                    DestroyImmediate(mesh);
                }

                return;
            }

            mesh.Clear(keepVertexLayout: false);
            _bakedMeshPool.Push(mesh);
        }

        private void EvictPoolsToConfiguredCapacities() {
            foreach (KeyValuePair<Type, Stack<IsoFxInstance>> kv in _poolsByType) {
                Stack<IsoFxInstance> stack = kv.Value;
                while (stack.Count > _maxPooledInstancesPerType) {
                    stack.Pop().DisposeCompiled();
                }
            }

            while (_bakedMeshPool.Count > _maxPooledBakedMeshes) {
                Mesh m = _bakedMeshPool.Pop();
                if (m != null) {
                    if (Application.isPlaying) {
                        Destroy(m);
                    } else {
                        DestroyImmediate(m);
                    }
                }
            }

            foreach (KeyValuePair<int, Stack<FxRibbonTrailBuffer>> kv in _ribbonBufferPool) {
                Stack<FxRibbonTrailBuffer> stack = kv.Value;
                while (stack.Count > _maxPooledRibbonBuffersPerKey) {
                    stack.Pop().Clear();
                }
            }
        }

        private IFxDefinition ResolveDefinitionByIdOrThrow(string fxId) {
            if (string.IsNullOrWhiteSpace(fxId)) {
                throw new FxStudioBuildException("fxId cannot be null or empty.");
            }

            if (!_definitionById.TryGetValue(fxId, out IFxDefinition def)) {
                throw new FxStudioBuildException(
                    $"FX ID '{fxId}' is not registered with IsoFxRuntimeManager. Call IsoFx.RegisterDefinition or Play<T>() first.");
            }

            return def;
        }

        private IFxDefinition GetOrCreateDefinition<TFx>() where TFx : class, IFxDefinition, new() {
            Type t = typeof(TFx);
            if (_definitionByType.TryGetValue(t, out IFxDefinition cached)) {
                return cached;
            }

            var created = new TFx();
            RegisterDefinition(created);
            return created;
        }

        private Stack<IsoFxInstance> GetOrCreatePoolStack(Type defType) {
            if (!_poolsByType.TryGetValue(defType, out Stack<IsoFxInstance> stack)) {
                stack = new Stack<IsoFxInstance>(Mathf.Min(8, _maxPooledInstancesPerType));
                _poolsByType.Add(defType, stack);
            }

            return stack;
        }

        private IsoFxInstance CompilePoolInstance(IFxDefinition definition, Type defType) {
            var context = new FxContext(seed: 1u, palette: definition.DefaultPalette, scale: 1f, isPreview: false);
            FxCompiledInstance compiled = FxBlueprintCompiler.Compile(definition, context, _poolRoot);
            return new IsoFxInstance(this, defType, compiled);
        }

        private void ReturnToPoolInternal(IsoFxInstance instance) {
            if (instance == null || instance.IsInPool || instance.Compiled.IsDisposed) {
                return;
            }

            Stack<IsoFxInstance> stack = GetOrCreatePoolStack(instance.DefinitionType);
            if (stack.Count >= _maxPooledInstancesPerType) {
                instance.DisposeCompiled();
                return;
            }

            instance.ResetForPool(_poolRoot);
            stack.Push(instance);
        }
    }
}
