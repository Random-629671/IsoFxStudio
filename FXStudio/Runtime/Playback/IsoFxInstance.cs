using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Runtime {
    public enum IsoFxPlaybackState {
        Idle = 0,
        Playing = 1,
        Stopping = 2
    }

    public sealed class IsoFxInstance {
        private const float DefaultMaxFadeTailSeconds = 2.0f;
        private const float DefaultTrackFadeOutSeconds = 0.25f;
        private static readonly string[] s_sfxCategoryNames = BuildSfxCategoryNames();

        private readonly IsoFxRuntimeManager _owner;
        private readonly Type _definitionType;
        private readonly FxCompiledInstance _compiled;

        private uint _playId;
        private uint _seed;
        private float _elapsed;
        private float _scale = 1f;
        private uint[] _triggeredCueHitMasks;
        private uint _windupFeedbackActiveMask;
        private uint[] _hitFeedbackActiveMasks;
        private uint _statusTintActiveMask;
        private int _nextEventCueIndex;
        private int _nextAudioCueIndex;
        private int[] _nextArrayImpactIndices;
        private IsoFxPlaybackState _playbackState = IsoFxPlaybackState.Idle;
        private bool _isInPool;
        private bool _pendingStop;
        private float _stopElapsed;
        private float _stopFadeDuration = DefaultTrackFadeOutSeconds;
        private float _maxFadeTailSeconds = DefaultMaxFadeTailSeconds;
        private Mesh _ownedPoseMesh;
        private bool _isLiveSkinnedFollow;
        private bool _followBoundMeshRoot;
        private Transform _boundTargetRootTransform;

        public uint PlayId => _playId;
        public Type DefinitionType => _definitionType;
        public FxCompiledInstance Compiled => _compiled;
        public IFxDefinition Definition => _compiled.Definition;
        public FxMeta Meta => _compiled.Blueprint.Meta;
        public float ElapsedSeconds => _elapsed;
        public float Scale => _scale;
        public uint Seed => _seed;
        public IsoFxPlaybackState PlaybackState => _playbackState;
        public float CurrentCharge => !_compiled.IsDisposed ? _compiled.CurrentCharge : 0f;
        public Vector4 CurrentChannels => !_compiled.IsDisposed ? _compiled.CurrentChannels : Vector4.zero;
        public float CurrentBloomBoost => !_compiled.IsDisposed ? _compiled.CurrentBloomBoost : 0f;
        public float CurrentBloomThresholdDrop => !_compiled.IsDisposed ? _compiled.CurrentBloomThresholdDrop : 0f;
        public bool IsPlaying => _playbackState == IsoFxPlaybackState.Playing && !_compiled.IsDisposed;
        public bool IsStopping => _playbackState == IsoFxPlaybackState.Stopping && !_compiled.IsDisposed;
        public bool IsActive => _playbackState != IsoFxPlaybackState.Idle && !_compiled.IsDisposed;
        public bool HasPalette => !_compiled.IsDisposed && _compiled.HasPalette;
        internal IsoFxRuntimeManager Owner => _owner;
        internal bool IsInPool => _isInPool;

        public event Action<IsoFxActCueEvent> OnHitFrame;
        public event Action<IsoFxActCueEvent> OnHitStop;
        public event Action<IsoFxActCueEvent> OnCameraImpulse;
        public event Action<IsoFxEventCue> OnEventCue;
        public event Action<IsoFxAudioCue> OnAudioCue;
        public event Action<IsoFxActorVisualFeedbackEvent> OnActorVisualFeedback;

        internal IsoFxInstance(
            IsoFxRuntimeManager owner,
            Type definitionType,
            FxCompiledInstance compiled) {
            _owner = owner;
            _definitionType = definitionType;
            _compiled = compiled;
        }

        public void SetPalette(in FxPalette palette) {
            if (!_compiled.IsDisposed) {
                _compiled.SetPalette(palette);
            }
        }

        public void SetPalette(FxPalette? palette) {
            if (!_compiled.IsDisposed) {
                _compiled.SetPalette(palette);
            }
        }

        public void SetPositionAndRotation(Vector3 position, Quaternion rotation) {
            if (!_compiled.IsDisposed) {
                _compiled.RootTransform.SetPositionAndRotation(position, rotation);
            }
        }

        public void SetSocketWorldPosition(FxTrackSocket socket, Vector3 worldPosition) {
            if (!_compiled.IsDisposed) {
                _compiled.SetSocketWorldPosition(socket, worldPosition);
            }
        }

        public void BindSocketTransform(FxTrackSocket socket, Transform targetTransform) {
            if (!_compiled.IsDisposed) {
                _compiled.BindSocketTransform(socket, targetTransform);
            }
        }

        public void ClearSocketOverrides() {
            if (!_compiled.IsDisposed) {
                _compiled.ClearSocketOverrides();
            }
        }

        public void SetEndpoints(Vector3 worldStart, Vector3 worldEnd) {
            if (!_compiled.IsDisposed) {
                _compiled.SetEndpoints(worldStart, worldEnd);
            }
        }

        public void ClearEndpointsOverride() {
            if (!_compiled.IsDisposed) {
                _compiled.ClearEndpointsOverride();
            }
        }

        public void SetDimensions(float width, float length) {
            if (!_compiled.IsDisposed) {
                _compiled.SetDimensions(width, length);
            }
        }

        public void SetArcAngle(float coneAngleDeg) {
            if (!_compiled.IsDisposed) {
                _compiled.SetArcAngle(coneAngleDeg);
            }
        }

        public void SetProgress(float normalized01) {
            if (!_compiled.IsDisposed) {
                _compiled.SetProgress(normalized01);
            }
        }

        public void SyncDuration(float targetDurationSeconds) {
            if (!_compiled.IsDisposed) {
                _compiled.SyncDuration(targetDurationSeconds);
            }
        }

        public void SetVariantScale(float variantScale) {
            if (!_compiled.IsDisposed) {
                _compiled.SetVariantScale(variantScale);
            }
        }

        public void SyncFloorWorldY(float floorWorldY = FxStudioPaths.FloorPlaneAnchorBias) {
            if (!_compiled.IsDisposed) {
                _compiled.SyncFloorCollisionPlaneToWorldFloor(floorWorldY);
            }
        }

        public void NotifyImpact(Vector3 worldPos, Vector3 worldNormal, float intensity = 1f) {
            if (!_compiled.IsDisposed) {
                _compiled.NotifyShieldImpact(worldPos, worldNormal, intensity);
            }
        }

        public void Stop() {
            if (_playbackState != IsoFxPlaybackState.Idle) {
                _owner.Stop(this);
            }
        }

        public void StopEmitting(float maxFadeTailSeconds = DefaultMaxFadeTailSeconds) {
            if (_playbackState == IsoFxPlaybackState.Playing) {
                _owner.StopEmitting(this, maxFadeTailSeconds);
            }
        }

        internal void BeginPlayback(
            uint playId,
            Vector3 position,
            Quaternion rotation,
            FxPalette? palette,
            float scale,
            uint seed,
            bool executeInitialStep = true) {
            ReleaseOwnedPoseMesh();

            _playId = playId;
            _seed = seed == 0u ? 1u : seed;
            _scale = scale;
            _elapsed = 0f;
            EnsureCueHitMaskCapacity(_compiled != null ? _compiled.Blueprint.ActCues.Count : 0);
            ClearCueHitMasks();
            _windupFeedbackActiveMask = 0u;
            _statusTintActiveMask = 0u;
            _nextEventCueIndex = 0;
            _nextAudioCueIndex = 0;
            ResetArrayImpactCursors();
            _isInPool = false;
            _pendingStop = false;
            _stopElapsed = 0f;
            _stopFadeDuration = DefaultTrackFadeOutSeconds;
            _maxFadeTailSeconds = DefaultMaxFadeTailSeconds;
            _isLiveSkinnedFollow = false;
            _followBoundMeshRoot = false;
            _boundTargetRootTransform = null;
            _playbackState = IsoFxPlaybackState.Playing;

            _compiled.ClearTargetRendererBinding();
            _compiled.ClearSocketOverrides();
            _compiled.ClearTrackMutes();
            _compiled.ClearEndpointsOverride();
            _compiled.ClearDynamicOverrides();
            _compiled.RootTransform.SetPositionAndRotation(position, rotation);
            _compiled.SetRuntimeScale(scale);
            _compiled.SetPalette(palette);
            _compiled.RootObject.SetActive(true);
            _compiled.ResetForDeterministicEval(_seed);

            if (executeInitialStep) {
                ExecuteInitialStep();
            }
        }

        internal void ExecuteInitialStep() {
            if (_compiled.IsDisposed) {
                return;
            }

            if (_compiled.HasSimulatedSystems) {
                _compiled.SimulateParticleStep(0.0001f, restart: true, fixedTimeStep: false);
            }

            if (_compiled.HasRibbonTrails) {
                _compiled.AdvanceRibbonTrails(0.0001f, 0f, allowEmit: true, rebuildMeshes: false);
            }

            _compiled.EvaluateNonParticleTracks(0f, 0f);
            DispatchActCuesForStep(0f, _owner);
            EvaluateActorVisualFeedback(0f);
            DispatchEventCuesUpTo(0f);
            DispatchAudioCuesUpTo(0f);
            DispatchArrayImpactCuesUpTo(0f, _owner);
        }

        internal void AttachLiveMeshRenderer(MeshRenderer meshRenderer) {
            _boundTargetRootTransform = meshRenderer.transform;
            _followBoundMeshRoot = true;
            _isLiveSkinnedFollow = false;
            _compiled.BindMeshRenderer(meshRenderer, followTransform: true);
            ExecuteInitialStep();
        }

        internal void AttachLiveSkinnedRenderer(SkinnedMeshRenderer skinnedRenderer, Mesh pooledPoseMesh) {
            _ownedPoseMesh = pooledPoseMesh;
            _boundTargetRootTransform = skinnedRenderer.transform;
            _followBoundMeshRoot = true;
            _isLiveSkinnedFollow = true;
            _compiled.BindSkinnedMeshLive(skinnedRenderer, pooledPoseMesh, followTransform: true);
            ExecuteInitialStep();
        }

        internal void AttachAfterimageSnapshot(SkinnedMeshRenderer sourceSkinned, Mesh pooledSnapshotMesh) {
            _ownedPoseMesh = pooledSnapshotMesh;
            _boundTargetRootTransform = null;
            _followBoundMeshRoot = false;
            _isLiveSkinnedFollow = false;
            _compiled.BindSkinnedAfterimageSnapshot(sourceSkinned, pooledSnapshotMesh);
            ExecuteInitialStep();
        }

        internal void BeginStopEmitting(float maxFadeTailSeconds) {
            if (_playbackState != IsoFxPlaybackState.Playing || _compiled.IsDisposed) {
                return;
            }

            float safeTail = Mathf.Max(0.05f, float.IsNaN(maxFadeTailSeconds) || float.IsInfinity(maxFadeTailSeconds)
                ? DefaultMaxFadeTailSeconds
                : maxFadeTailSeconds);
            _playbackState = IsoFxPlaybackState.Stopping;
            _stopElapsed = 0f;
            _maxFadeTailSeconds = safeTail;
            _stopFadeDuration = Mathf.Min(DefaultTrackFadeOutSeconds, safeTail);
            _compiled.StopEmittingAll();
        }

        internal bool Step(float deltaTime, IsoFxRuntimeManager manager) {
            if (_playbackState == IsoFxPlaybackState.Idle || _pendingStop || _compiled.IsDisposed) {
                return false;
            }

            if (_followBoundMeshRoot && _boundTargetRootTransform != null) {
                _compiled.RootTransform.SetPositionAndRotation(
                    _boundTargetRootTransform.position,
                    _boundTargetRootTransform.rotation);
            }

            if (_isLiveSkinnedFollow) {
                _compiled.RefreshLiveSkinnedPose();
            }

            if (_playbackState == IsoFxPlaybackState.Stopping) {
                return StepStoppingTail(deltaTime);
            }

            float prevElapsed = _elapsed;
            float baseDuration = Mathf.Max(0.01f, _compiled.EffectiveDuration);
            float totalDuration = Mathf.Max(baseDuration, _compiled.EffectiveTotalDuration);
            bool isLooping = _compiled.Blueprint.Meta.IsLooping;

            if (_compiled.HasSimulatedSystems) {
                float simTime = prevElapsed;
                bool hasMotions = _compiled.CompiledMotions.Count > 0;
                float maxFixedWindow = FxTimeDriver.FixedStepSeconds * FxTimeDriver.MaxIncrementalSubstepsPerFrame;

                if (deltaTime > maxFixedWindow + 1e-6f) {
                    float stepDt = deltaTime / FxTimeDriver.MaxIncrementalSubstepsPerFrame;
                    for (int s = 0; s < FxTimeDriver.MaxIncrementalSubstepsPerFrame; s++) {
                        simTime += stepDt;
                        if (hasMotions) {
                            float motionEvalTime = isLooping ? Mathf.Repeat(simTime, baseDuration) : simTime;
                            _compiled.EvaluateMotionsAtTime(motionEvalTime);
                        }

                        _compiled.SimulateParticleStep(stepDt, restart: false, fixedTimeStep: false);
                    }
                } else {
                    float remaining = deltaTime;
                    int substeps = 0;

                    while (remaining > FxTimeDriver.FixedStepSeconds + 1e-6f && substeps < FxTimeDriver.MaxIncrementalSubstepsPerFrame) {
                        simTime += FxTimeDriver.FixedStepSeconds;
                        if (hasMotions) {
                            float motionEvalTime = isLooping ? Mathf.Repeat(simTime, baseDuration) : simTime;
                            _compiled.EvaluateMotionsAtTime(motionEvalTime);
                        }

                        _compiled.SimulateParticleStep(FxTimeDriver.FixedStepSeconds, restart: false, fixedTimeStep: true);
                        remaining -= FxTimeDriver.FixedStepSeconds;
                        substeps++;
                    }

                    if (remaining > 1e-6f) {
                        simTime += remaining;
                        if (hasMotions) {
                            float motionEvalTime = isLooping ? Mathf.Repeat(simTime, baseDuration) : simTime;
                            _compiled.EvaluateMotionsAtTime(motionEvalTime);
                        }

                        _compiled.SimulateParticleStep(remaining, restart: false, fixedTimeStep: false);
                    }
                }
            }

            _compiled.AdvanceShieldImpacts(deltaTime);

            float nextElapsed = prevElapsed + deltaTime;
            float evalTime = isLooping ? Mathf.Repeat(nextElapsed, baseDuration) : nextElapsed;
            float normalizedTime = Mathf.Clamp01(evalTime / baseDuration);

            if (_compiled.HasRibbonTrails) {
                _compiled.AdvanceRibbonTrails(deltaTime, evalTime, allowEmit: true, rebuildMeshes: false);
            }

            _compiled.EvaluateNonParticleTracks(evalTime, normalizedTime);

            DispatchActCuesForStep(nextElapsed, manager);
            EvaluateActorVisualFeedback(evalTime);
            DispatchEventCuesUpTo(nextElapsed);
            DispatchAudioCuesUpTo(nextElapsed);
            DispatchArrayImpactCuesUpTo(nextElapsed, manager);

            if (isLooping) {
                if (nextElapsed >= baseDuration) {
                    _elapsed = Mathf.Repeat(nextElapsed, baseDuration);
                    ClearTriggeredCueMasks();
                    _nextEventCueIndex = 0;
                    _nextAudioCueIndex = 0;
                    ResetArrayImpactCursors();
                    DispatchActCuesForStep(_elapsed, manager);
                    DispatchEventCuesUpTo(_elapsed);
                    DispatchAudioCuesUpTo(_elapsed);
                    DispatchArrayImpactCuesUpTo(_elapsed, manager);
                } else {
                    _elapsed = nextElapsed;
                }

                return true;
            }

            _elapsed = nextElapsed;
            if (_elapsed >= totalDuration) {
                EndAllActiveActorFeedback();
                return false;
            }

            return true;
        }

        private void DispatchActCuesForStep(float nextElapsed, IsoFxRuntimeManager manager) {
            IReadOnlyList<ActCueSpec> cues = _compiled.Blueprint.ActCues;
            int cueCount = cues.Count;
            EnsureCueHitMaskCapacity(cueCount);
            Transform root = _compiled.RootTransform;
            Vector3 impactWorldPos = _compiled.ResolveImpactWorldPosition();
            for (int c = 0; c < cueCount; c++) {
                ActCueSpec cue = cues[c];
                if (cue == null) {
                    continue;
                }

                int hitCount = cue.TotalHitCount < 32 ? cue.TotalHitCount : 32;
                uint mask = _triggeredCueHitMasks[c];
                for (int h = 0; h < hitCount; h++) {
                    uint bit = 1u << h;
                    if ((mask & bit) != 0u) {
                        continue;
                    }

                    ActHitEventSpec hit = cue.GetHitEvent(h);
                    if (nextElapsed >= hit.Timestamp) {
                        mask |= bit;
                        var cueEvent = new IsoFxActCueEvent(
                            _compiled.Blueprint.Meta.Id,
                            this,
                            cue,
                            root.position,
                            root.rotation,
                            impactWorldPos,
                            h,
                            hit.Label);

                        OnHitFrame?.Invoke(cueEvent);
                        manager.DispatchHitFrame(in cueEvent);

                        if (hit.HitStopDuration > 0f) {
                            OnHitStop?.Invoke(cueEvent);
                            manager.DispatchHitStop(in cueEvent);
                        }

                        if (hit.CameraShakeAmp > 0f || hit.KnockbackDistance > 0f) {
                            OnCameraImpulse?.Invoke(cueEvent);
                            manager.DispatchCameraImpulse(in cueEvent);
                        }
                    }
                }

                _triggeredCueHitMasks[c] = mask;
            }
        }

        private void DispatchEventCuesUpTo(float timeSeconds) {
            IReadOnlyList<FxEventCueSpec> eventCues = _compiled.SortedEventCues;
            if (eventCues.Count == 0) {
                return;
            }

            Transform root = _compiled.RootTransform;
            string fxId = _compiled.Blueprint.Meta.Id;
            while (_nextEventCueIndex < eventCues.Count && timeSeconds >= eventCues[_nextEventCueIndex].Timestamp) {
                FxEventCueSpec spec = eventCues[_nextEventCueIndex++];
                var evt = new IsoFxEventCue(
                    fxId,
                    this,
                    spec.Timestamp,
                    spec.Tag,
                    root.position,
                    root.rotation);
                OnEventCue?.Invoke(evt);
                _owner.DispatchEventCue(in evt);
            }
        }

        private void DispatchAudioCuesUpTo(float timeSeconds) {
            IReadOnlyList<FxAudioCueSpec> audioCues = _compiled.SortedAudioCues;
            if (audioCues.Count == 0) {
                return;
            }

            Transform root = _compiled.RootTransform;
            string fxId = _compiled.Blueprint.Meta.Id;
            while (_nextAudioCueIndex < audioCues.Count && timeSeconds >= audioCues[_nextAudioCueIndex].TimeSeconds) {
                FxAudioCueSpec spec = audioCues[_nextAudioCueIndex++];
                var evt = new IsoFxAudioCue(
                    fxId,
                    this,
                    spec.TimeSeconds,
                    spec.SfxCategory,
                    spec.Pitch,
                    spec.Volume,
                    root.position,
                    root.rotation);
                OnAudioCue?.Invoke(evt);
                _owner.DispatchAudioCue(in evt);
            }
        }

        private void ResetArrayImpactCursors() {
            int arrayCount = _compiled.CompiledMeshArrays.Count;
            if (arrayCount == 0) {
                _nextArrayImpactIndices = null;
                return;
            }

            if (_nextArrayImpactIndices == null || _nextArrayImpactIndices.Length != arrayCount) {
                _nextArrayImpactIndices = new int[arrayCount];
            } else {
                Array.Clear(_nextArrayImpactIndices, 0, arrayCount);
            }
        }

        private void DispatchArrayImpactCuesUpTo(float timeSeconds, IsoFxRuntimeManager manager) {
            var arrays = _compiled.CompiledMeshArrays;
            if (arrays.Count == 0) {
                return;
            }

            if (_nextArrayImpactIndices == null || _nextArrayImpactIndices.Length != arrays.Count) {
                ResetArrayImpactCursors();
            }

            Transform root = _compiled.RootTransform;
            string fxId = _compiled.Blueprint.Meta.Id;

            for (int a = 0; a < arrays.Count; a++) {
                FxCompiledMeshArray ma = arrays[a];
                ArrayItemImpactSpec impact = ma.Spec.ItemImpact;
                if (ma.IsMuted || impact == null || !impact.Enabled || ma.ImpactEvents == null) {
                    continue;
                }

                int cursor = _nextArrayImpactIndices[a];
                while (cursor < ma.ImpactEvents.Length && timeSeconds >= ma.ImpactEvents[cursor].TimeSeconds) {
                    ArrayItemImpactEvent evt = ma.ImpactEvents[cursor++];
                    Vector3 worldImpactPos = root.TransformPoint(evt.LocalPos);

                    if (impact.CameraShakeAmplitude > 1e-4f) {
                        var impulseEvt = new IsoFxActCueEvent(
                            fxId,
                            this,
                            root.position,
                            root.rotation,
                            worldImpactPos,
                            evt.TimeSeconds,
                            impact.CameraShakeAmplitude,
                            impact.BloomIntensityBoost,
                            impact.BloomDuration);
                        OnCameraImpulse?.Invoke(impulseEvt);
                        manager.DispatchCameraImpulse(in impulseEvt);
                    }

                    if (impact.EmitAudioCue) {
                        var audioEvt = new IsoFxAudioCue(
                            fxId,
                            this,
                            evt.TimeSeconds,
                            ResolveSfxCategoryName(impact.AudioCategory),
                            1.0f + (evt.ItemIndex % 5) * 0.04f,
                            impact.AudioVolume,
                            worldImpactPos,
                            root.rotation);
                        OnAudioCue?.Invoke(audioEvt);
                        _owner.DispatchAudioCue(in audioEvt);
                    }

                    if (!string.IsNullOrEmpty(impact.EventTag)) {
                        var tagEvt = new IsoFxEventCue(
                            fxId,
                            this,
                            evt.TimeSeconds,
                            impact.EventTag,
                            worldImpactPos,
                            root.rotation);
                        OnEventCue?.Invoke(tagEvt);
                        _owner.DispatchEventCue(in tagEvt);
                    }
                }

                _nextArrayImpactIndices[a] = cursor;
            }
        }

        private void EvaluateActorVisualFeedback(float evalTime) {
            Color windupColor = _compiled.HasPalette ? _compiled.ActivePalette.MidBody : Color.white;
            Color hitColor = _compiled.HasPalette ? _compiled.ActivePalette.CoreHot : Color.white;
            string fxId = _compiled.Blueprint.Meta.Id;

            IReadOnlyList<ActCueSpec> cues = _compiled.Blueprint.ActCues;
            int totalCues = cues.Count;
            EnsureCueHitMaskCapacity(totalCues);
            int windupCueCount = totalCues < 32 ? totalCues : 32;
            for (int c = 0; c < totalCues; c++) {
                ActCueSpec cue = cues[c];
                if (cue == null || cue.Preset == ActPreset.AuraLoop) {
                    continue;
                }

                if (c < windupCueCount) {
                    uint bit = 1u << c;
                    float hitTime = Mathf.Max(0f, cue.HitTimestamp);
                    float windupStart = Mathf.Max(0f, hitTime - Mathf.Max(0f, cue.WindupDuration));
                    bool inWindup = cue.WindupDuration > 0.005f && evalTime >= windupStart && evalTime < hitTime;

                    if (inWindup && (_windupFeedbackActiveMask & bit) == 0u) {
                        _windupFeedbackActiveMask |= bit;
                        var windupEvt = new IsoFxActorVisualFeedbackEvent(
                            fxId,
                            this,
                            FxActorFeedbackRole.Caster,
                            FxActorFeedbackPhase.WindupRim,
                            windupColor,
                            rimStrength: 1.6f,
                            hitFlashAmount: 0f,
                            durationSeconds: Mathf.Max(0.01f, hitTime - evalTime));
                        OnActorVisualFeedback?.Invoke(windupEvt);
                        _owner.DispatchActorVisualFeedback(in windupEvt);
                    } else if (!inWindup && (_windupFeedbackActiveMask & bit) != 0u) {
                        _windupFeedbackActiveMask &= ~bit;
                        var windupEndEvt = new IsoFxActorVisualFeedbackEvent(
                            fxId,
                            this,
                            FxActorFeedbackRole.Caster,
                            FxActorFeedbackPhase.Ended,
                            windupColor,
                            rimStrength: 0f,
                            hitFlashAmount: 0f,
                            durationSeconds: 0f);
                        OnActorVisualFeedback?.Invoke(windupEndEvt);
                        _owner.DispatchActorVisualFeedback(in windupEndEvt);
                    }
                }

                int hitCount = cue.TotalHitCount < 32 ? cue.TotalHitCount : 32;
                uint prevHitMask = _hitFeedbackActiveMasks[c];
                uint nextHitMask = prevHitMask;
                bool triggerHitFlash = false;
                float maxRemaining = 0f;

                for (int h = 0; h < hitCount; h++) {
                    uint hBit = 1u << h;
                    ActHitEventSpec hitData = cue.GetHitEvent(h);
                    float ht = Mathf.Max(0f, hitData.Timestamp);
                    float hitEnd = ht + (hitData.HitStopDuration > 0.001f ? hitData.HitStopDuration : 0.045f);
                    bool inHit = evalTime >= ht && evalTime <= hitEnd;
                    if (inHit) {
                        if ((prevHitMask & hBit) == 0u) {
                            triggerHitFlash = true;
                        }

                        nextHitMask |= hBit;
                        float rem = Mathf.Max(0.01f, hitEnd - evalTime);
                        if (rem > maxRemaining) {
                            maxRemaining = rem;
                        }
                    } else {
                        nextHitMask &= ~hBit;
                    }
                }

                _hitFeedbackActiveMasks[c] = nextHitMask;
                if (triggerHitFlash) {
                    var hitEvt = new IsoFxActorVisualFeedbackEvent(
                        fxId,
                        this,
                        FxActorFeedbackRole.Target,
                        FxActorFeedbackPhase.HitFlash,
                        hitColor,
                        rimStrength: 1.85f,
                        hitFlashAmount: 0.78f,
                        durationSeconds: maxRemaining);
                    OnActorVisualFeedback?.Invoke(hitEvt);
                    _owner.DispatchActorVisualFeedback(in hitEvt);
                } else if (nextHitMask == 0u && prevHitMask != 0u) {
                    var hitEndEvt = new IsoFxActorVisualFeedbackEvent(
                        fxId,
                        this,
                        FxActorFeedbackRole.Target,
                        FxActorFeedbackPhase.Ended,
                        hitColor,
                        rimStrength: 0f,
                        hitFlashAmount: 0f,
                        durationSeconds: 0f);
                    OnActorVisualFeedback?.Invoke(hitEndEvt);
                    _owner.DispatchActorVisualFeedback(in hitEndEvt);
                }
            }

            IReadOnlyList<ActorStatusTintSpec> tints = _compiled.Blueprint.ActorStatusTints;
            int tintCount = tints.Count < 32 ? tints.Count : 32;
            for (int t = 0; t < tintCount; t++) {
                ActorStatusTintSpec tint = tints[t];
                if (tint == null) {
                    continue;
                }

                uint bit = 1u << t;
                float endTime = tint.StartTime + Mathf.Max(0.01f, tint.Duration);
                bool active = evalTime >= tint.StartTime && evalTime < endTime;

                if (active && (_statusTintActiveMask & bit) == 0u) {
                    _statusTintActiveMask |= bit;
                    var statusEvt = new IsoFxActorVisualFeedbackEvent(
                        fxId,
                        this,
                        tint.Role,
                        FxActorFeedbackPhase.StatusOverlay,
                        tint.TintColor,
                        rimStrength: 1.45f * tint.Intensity,
                        hitFlashAmount: Mathf.Clamp01(0.75f * tint.Intensity),
                        durationSeconds: Mathf.Max(0.01f, endTime - evalTime),
                        tint.Mode,
                        tint.TargetSocket);
                    OnActorVisualFeedback?.Invoke(statusEvt);
                    _owner.DispatchActorVisualFeedback(in statusEvt);
                } else if (!active && (_statusTintActiveMask & bit) != 0u) {
                    _statusTintActiveMask &= ~bit;
                    var statusEndEvt = new IsoFxActorVisualFeedbackEvent(
                        fxId,
                        this,
                        tint.Role,
                        FxActorFeedbackPhase.Ended,
                        tint.TintColor,
                        rimStrength: 0f,
                        hitFlashAmount: 0f,
                        durationSeconds: 0f,
                        tint.Mode,
                        tint.TargetSocket);
                    OnActorVisualFeedback?.Invoke(statusEndEvt);
                    _owner.DispatchActorVisualFeedback(in statusEndEvt);
                }
            }
        }

        private void EnsureCueHitMaskCapacity(int cueCount) {
            if (cueCount <= 0) {
                return;
            }

            if (_triggeredCueHitMasks == null || _triggeredCueHitMasks.Length < cueCount) {
                int newLen = _triggeredCueHitMasks != null ? Math.Max(cueCount, _triggeredCueHitMasks.Length * 2) : Math.Max(cueCount, 4);
                _triggeredCueHitMasks = new uint[newLen];
                _hitFeedbackActiveMasks = new uint[newLen];
            }
        }

        private void ClearTriggeredCueMasks() {
            if (_triggeredCueHitMasks != null) {
                Array.Clear(_triggeredCueHitMasks, 0, _triggeredCueHitMasks.Length);
            }
        }

        private void ClearCueHitMasks() {
            ClearTriggeredCueMasks();
            if (_hitFeedbackActiveMasks != null) {
                Array.Clear(_hitFeedbackActiveMasks, 0, _hitFeedbackActiveMasks.Length);
            }
        }

        private bool HasAnyActiveHitFeedback() {
            if (_hitFeedbackActiveMasks == null) {
                return false;
            }

            for (int i = 0; i < _hitFeedbackActiveMasks.Length; i++) {
                if (_hitFeedbackActiveMasks[i] != 0u) {
                    return true;
                }
            }

            return false;
        }

        private void EndAllActiveActorFeedback() {
            bool anyHitFeedback = HasAnyActiveHitFeedback();
            if (_windupFeedbackActiveMask == 0u && !anyHitFeedback && _statusTintActiveMask == 0u) {
                return;
            }

            Color windupColor = _compiled.HasPalette ? _compiled.ActivePalette.MidBody : Color.white;
            Color hitColor = _compiled.HasPalette ? _compiled.ActivePalette.CoreHot : Color.white;
            string fxId = _compiled.Blueprint.Meta.Id;

            if (_windupFeedbackActiveMask != 0u) {
                _windupFeedbackActiveMask = 0u;
                var endCaster = new IsoFxActorVisualFeedbackEvent(
                    fxId,
                    this,
                    FxActorFeedbackRole.Caster,
                    FxActorFeedbackPhase.Ended,
                    windupColor,
                    0f,
                    0f,
                    0f);
                OnActorVisualFeedback?.Invoke(endCaster);
                _owner.DispatchActorVisualFeedback(in endCaster);
            }

            if (anyHitFeedback) {
                Array.Clear(_hitFeedbackActiveMasks, 0, _hitFeedbackActiveMasks.Length);
                var endTarget = new IsoFxActorVisualFeedbackEvent(
                    fxId,
                    this,
                    FxActorFeedbackRole.Target,
                    FxActorFeedbackPhase.Ended,
                    hitColor,
                    0f,
                    0f,
                    0f);
                OnActorVisualFeedback?.Invoke(endTarget);
                _owner.DispatchActorVisualFeedback(in endTarget);
            }

            if (_statusTintActiveMask != 0u) {
                IReadOnlyList<ActorStatusTintSpec> tints = _compiled.Blueprint.ActorStatusTints;
                int tintCount = tints.Count < 32 ? tints.Count : 32;
                for (int t = 0; t < tintCount; t++) {
                    uint bit = 1u << t;
                    if ((_statusTintActiveMask & bit) == 0u) {
                        continue;
                    }

                    ActorStatusTintSpec tint = tints[t];
                    var endTint = new IsoFxActorVisualFeedbackEvent(
                        fxId,
                        this,
                        tint.Role,
                        FxActorFeedbackPhase.Ended,
                        tint.TintColor,
                        0f,
                        0f,
                        0f,
                        tint.Mode,
                        tint.TargetSocket);
                    OnActorVisualFeedback?.Invoke(endTint);
                    _owner.DispatchActorVisualFeedback(in endTint);
                }

                _statusTintActiveMask = 0u;
            }
        }

        private bool StepStoppingTail(float deltaTime) {
            _stopElapsed += deltaTime;
            _elapsed += deltaTime;

            if (_compiled.HasSimulatedSystems) {
                float maxFixedWindow = FxTimeDriver.FixedStepSeconds * FxTimeDriver.MaxIncrementalSubstepsPerFrame;
                if (deltaTime > maxFixedWindow + 1e-6f) {
                    float stepDt = deltaTime / FxTimeDriver.MaxIncrementalSubstepsPerFrame;
                    for (int s = 0; s < FxTimeDriver.MaxIncrementalSubstepsPerFrame; s++) {
                        _compiled.SimulateParticleStep(stepDt, restart: false, fixedTimeStep: false);
                    }
                } else {
                    float remaining = deltaTime;
                    int substeps = 0;
                    while (remaining > FxTimeDriver.FixedStepSeconds + 1e-6f && substeps < FxTimeDriver.MaxIncrementalSubstepsPerFrame) {
                        _compiled.SimulateParticleStep(FxTimeDriver.FixedStepSeconds, restart: false, fixedTimeStep: true);
                        remaining -= FxTimeDriver.FixedStepSeconds;
                        substeps++;
                    }

                    if (remaining > 1e-6f) {
                        _compiled.SimulateParticleStep(remaining, restart: false, fixedTimeStep: false);
                    }
                }
            }

            _compiled.AdvanceShieldImpacts(deltaTime);

            if (_compiled.HasRibbonTrails) {
                _compiled.AdvanceRibbonTrails(deltaTime, _elapsed, allowEmit: false, rebuildMeshes: false);
            }

            float fadeFactor = _stopFadeDuration > 1e-4f
                ? Mathf.Clamp01(1f - (_stopElapsed / _stopFadeDuration))
                : 0f;
            _compiled.EvaluateStopFadeTracks(_elapsed, fadeFactor);

            if (_stopElapsed >= _maxFadeTailSeconds) {
                EndAllActiveActorFeedback();
                return false;
            }

            bool fadeRemaining = _stopElapsed < _stopFadeDuration;
            bool particlesAlive = _compiled.HasAnyAliveParticles();
            bool trailsAlive = _compiled.HasAnyAliveTrailPoints();
            bool stillAlive = fadeRemaining || particlesAlive || trailsAlive;
            if (!stillAlive) {
                EndAllActiveActorFeedback();
            }

            return stillAlive;
        }

        internal void MarkPendingStop() {
            _pendingStop = true;
        }

        internal bool IsPendingStop => _pendingStop;

        internal void ResetForPool(Transform poolParent) {
            _isInPool = true;
            _playbackState = IsoFxPlaybackState.Idle;
            _pendingStop = false;
            EndAllActiveActorFeedback();
            _elapsed = 0f;
            _stopElapsed = 0f;
            ClearCueHitMasks();
            _windupFeedbackActiveMask = 0u;
            _statusTintActiveMask = 0u;
            _nextEventCueIndex = 0;
            _nextAudioCueIndex = 0;
            _isLiveSkinnedFollow = false;
            _followBoundMeshRoot = false;
            _boundTargetRootTransform = null;

            OnHitFrame = null;
            OnHitStop = null;
            OnCameraImpulse = null;
            OnEventCue = null;
            OnAudioCue = null;
            OnActorVisualFeedback = null;

            if (!_compiled.IsDisposed) {
                _compiled.ClearTargetRendererBinding();
                _compiled.ClearSocketOverrides();
                _compiled.ClearTrackMutes();
                _compiled.ClearEndpointsOverride();
                _compiled.ClearDynamicOverrides();
                _compiled.ClearParticlesAndTrails();
                _compiled.RootObject.SetActive(false);
                if (poolParent != null) {
                    _compiled.RootTransform.SetParent(poolParent, worldPositionStays: false);
                }
            }

            ReleaseOwnedPoseMesh();
        }

        internal void DisposeCompiled() {
            _isInPool = false;
            _playbackState = IsoFxPlaybackState.Idle;
            _pendingStop = false;
            if (!_compiled.IsDisposed) {
                EndAllActiveActorFeedback();
            }

            _windupFeedbackActiveMask = 0u;
            ClearCueHitMasks();
            _statusTintActiveMask = 0u;
            OnHitFrame = null;
            OnHitStop = null;
            OnCameraImpulse = null;
            OnEventCue = null;
            OnAudioCue = null;
            OnActorVisualFeedback = null;
            _compiled.Dispose();
            ReleaseOwnedPoseMesh();
        }

        private void ReleaseOwnedPoseMesh() {
            if (_ownedPoseMesh != null) {
                _owner.ReleaseBakedMesh(_ownedPoseMesh);
                _ownedPoseMesh = null;
            }
        }

        private static string[] BuildSfxCategoryNames() {
            Array values = Enum.GetValues(typeof(FxSfxCategory));
            int maxVal = 0;
            for (int i = 0; i < values.Length; i++) {
                int v = (int)values.GetValue(i);
                if (v > maxVal) {
                    maxVal = v;
                }
            }

            var table = new string[maxVal + 1];
            for (int i = 0; i < values.Length; i++) {
                var val = (FxSfxCategory)values.GetValue(i);
                int idx = (int)val;
                if (idx >= 0) {
                    table[idx] = val.ToString();
                }
            }

            return table;
        }

        private static string ResolveSfxCategoryName(FxSfxCategory category) {
            int idx = (int)category;
            return (uint)idx < (uint)s_sfxCategoryNames.Length && s_sfxCategoryNames[idx] != null
                ? s_sfxCategoryNames[idx]
                : string.Empty;
        }
    }
}
