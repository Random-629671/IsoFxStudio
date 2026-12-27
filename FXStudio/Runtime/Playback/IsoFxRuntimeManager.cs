using System;
using System.Collections.Generic;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Runtime {
    public sealed partial class IsoFxRuntimeManager : MonoBehaviour {
        private const float MaxFrameStepSeconds = 0.05f;

        private static IsoFxRuntimeManager s_instance;
        private static bool s_isQuitting;
        private static int s_liveManagerCount;

        private readonly List<IsoFxInstance> _activeInstances = new List<IsoFxInstance>(64);
        private readonly List<IsoFxInstance> _pendingReturns = new List<IsoFxInstance>(32);

        [SerializeField] private bool _autoTickInUpdate = true;

        private Transform _poolRoot;
        private uint _playSequence;
        private uint _seedCursor = 1000u;
        private bool _isTicking;
        private bool _ownsHostGameObject;
        private bool _isRegisteredLive;

        public static bool HasInstance => s_instance != null;

        public static IsoFxRuntimeManager Instance {
            get {
                if (s_instance == null) {
                    if (s_isQuitting && Application.isPlaying) {
                        throw new FxStudioBuildException("Cannot access IsoFxRuntimeManager while application is quitting.");
                    }

                    var go = new GameObject("IsoFxRuntimeManager");
                    if (Application.isPlaying) {
                        DontDestroyOnLoad(go);
                    }

                    s_instance = go.AddComponent<IsoFxRuntimeManager>();
                    s_instance._ownsHostGameObject = true;
                    s_instance.EnsurePoolRoot();
                }

                return s_instance;
            }
        }

        public bool AutoTickInUpdate {
            get => _autoTickInUpdate;
            set => _autoTickInUpdate = value;
        }

        public int ActiveCount => _activeInstances.Count;
        internal IReadOnlyList<IsoFxInstance> ActiveInstances => _activeInstances;

        public event Action<IsoFxActCueEvent> OnHitFrame;
        public event Action<IsoFxActCueEvent> OnHitStop;
        public event Action<IsoFxActCueEvent> OnCameraImpulse;
        public event Action<IsoFxEventCue> OnEventCue;
        public event Action<IsoFxAudioCue> OnAudioCue;
        public event Action<IsoFxActorVisualFeedbackEvent> OnActorVisualFeedback;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsOnDomainReload() {
            if (s_instance != null) {
                s_instance.Shutdown();
            }

            s_instance = null;
            s_isQuitting = false;
            s_liveManagerCount = 0;
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditorPlayModeStateReset() {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleEditorPlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandleEditorPlayModeStateChanged;
        }

        private static void HandleEditorPlayModeStateChanged(UnityEditor.PlayModeStateChange state) {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode ||
                state == UnityEditor.PlayModeStateChange.EnteredPlayMode) {
                s_isQuitting = false;
            }
        }
#endif

        public static IsoFxRuntimeManager CreateStandalone(Transform parent = null) {
            var go = new GameObject("IsoFxRuntimeManager_Standalone");
            if (parent != null) {
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            var mgr = go.AddComponent<IsoFxRuntimeManager>();
            mgr._ownsHostGameObject = true;
            mgr.EnsurePoolRoot();
            return mgr;
        }

        private void Awake() {
            if (!_isRegisteredLive) {
                _isRegisteredLive = true;
                s_liveManagerCount++;
            }

            FxProceduralTextureAtlas.EnsureBound();
            EnsurePoolRoot();
            if (s_instance == null && gameObject.name == "IsoFxRuntimeManager") {
                s_instance = this;
                if (Application.isPlaying) {
                    DontDestroyOnLoad(gameObject);
                }
            }
        }

        private void OnApplicationQuit() {
            s_isQuitting = true;
        }

        private void OnDestroy() {
            UnregisterLiveManager();
            ClearPools();
            if (ReferenceEquals(s_instance, this)) {
                s_instance = null;
            }
        }

        private void Update() {
            if (!Application.isPlaying || !_autoTickInUpdate) {
                return;
            }

            Tick(Time.deltaTime);
        }

        private void LateUpdate() {
            if (!Application.isPlaying || _activeInstances.Count == 0) {
                return;
            }

            SubmitAllInstancedDraws();
        }

        public void SubmitAllInstancedDraws() {
            for (int i = 0; i < _activeInstances.Count; i++) {
                IsoFxInstance inst = _activeInstances[i];
                if (inst != null && !inst.IsPendingStop && inst.IsActive) {
                    inst.Compiled.SubmitInstancedDraws();
                }
            }
        }

        public void Tick(float deltaTime) {
            if (deltaTime <= 0f || _activeInstances.Count == 0) {
                return;
            }

            float stepDt = deltaTime > MaxFrameStepSeconds ? MaxFrameStepSeconds : deltaTime;
            _isTicking = true;
            try {
                for (int i = _activeInstances.Count - 1; i >= 0; i--) {
                    IsoFxInstance inst = _activeInstances[i];
                    if (inst == null) {
                        _activeInstances.RemoveAt(i);
                        continue;
                    }

                    if (inst.IsPendingStop) {
                        _activeInstances.RemoveAt(i);
                        ReturnToPoolInternal(inst);
                        continue;
                    }

                    if (!inst.Step(stepDt, this) || inst.IsPendingStop) {
                        _activeInstances.RemoveAt(i);
                        ReturnToPoolInternal(inst);
                    }
                }
            } finally {
                _isTicking = false;
            }

            if (_pendingReturns.Count > 0) {
                for (int i = 0; i < _pendingReturns.Count; i++) {
                    IsoFxInstance pending = _pendingReturns[i];
                    if (pending == null || pending.IsInPool || !pending.IsPendingStop) {
                        continue;
                    }

                    _activeInstances.Remove(pending);
                    ReturnToPoolInternal(pending);
                }

                _pendingReturns.Clear();
            }
        }

        public void Shutdown() {
            UnregisterLiveManager();
            ClearPools();
            if (ReferenceEquals(s_instance, this)) {
                s_instance = null;
            }

            if (_ownsHostGameObject && gameObject != null) {
                if (Application.isPlaying) {
                    Destroy(gameObject);
                } else {
                    DestroyImmediate(gameObject);
                }
            }
        }

        private void UnregisterLiveManager() {
            if (_isRegisteredLive) {
                _isRegisteredLive = false;
                if (s_liveManagerCount > 0) {
                    s_liveManagerCount--;
                }
            }
        }

        internal void DispatchHitFrame(in IsoFxActCueEvent evt) {
            OnHitFrame?.Invoke(evt);
            IsoFx.RaiseHitFrame(in evt);
        }

        internal void DispatchHitStop(in IsoFxActCueEvent evt) {
            OnHitStop?.Invoke(evt);
            IsoFx.RaiseHitStop(in evt);
        }

        internal void DispatchCameraImpulse(in IsoFxActCueEvent evt) {
            OnCameraImpulse?.Invoke(evt);
            IsoFx.RaiseCameraImpulse(in evt);
        }

        internal void DispatchEventCue(in IsoFxEventCue evt) {
            OnEventCue?.Invoke(evt);
            IsoFx.RaiseEventCue(in evt);
        }

        internal void DispatchAudioCue(in IsoFxAudioCue evt) {
            OnAudioCue?.Invoke(evt);
            IsoFx.RaiseAudioCue(in evt);
        }

        internal void DispatchActorVisualFeedback(in IsoFxActorVisualFeedbackEvent evt) {
            OnActorVisualFeedback?.Invoke(evt);
            IsoFx.RaiseActorVisualFeedback(in evt);
        }

        private void EnsurePoolRoot() {
            if (_poolRoot != null) {
                return;
            }

            var rootGo = new GameObject("PooledInstances");
            rootGo.transform.SetParent(transform, worldPositionStays: false);
            _poolRoot = rootGo.transform;
        }
    }
}
