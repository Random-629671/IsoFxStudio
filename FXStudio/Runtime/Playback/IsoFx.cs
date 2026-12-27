using System;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Runtime {
    public readonly struct IsoFxActCueEvent {
        public string FxId { get; }
        public IsoFxInstance Instance { get; }
        public ActCueSpec Cue { get; }
        public Vector3 WorldPosition { get; }
        public Quaternion WorldRotation { get; }
        public Vector3 ImpactWorldPosition { get; }
        public int HitIndex { get; }
        public string HitLabel { get; }
        public float HitTimestamp { get; }
        public float HitStopDuration { get; }
        public float CameraShakeAmp { get; }
        public float KnockbackDistance { get; }
        public float OpticalChromaticAmp { get; }
        public float OpticalVignettePulse { get; }
        public float OpticalExposureFlash { get; }
        public float OpticalPunchDuration { get; }
        public float OpticalRadialSpeedlinesAmp { get; }
        public float OpticalInvertFlashDuration { get; }
        public float OpticalRadialBlurAmp { get; }
        public float OpticalChromaticSplitAmp { get; }
        public float OpticalAnamorphicFlareAmp { get; }
        public float OpticalSlashSplitAngleDeg { get; }
        public float OpticalSlashSplitOffset { get; }
        public float OpticalBloomBoost { get; }
        public float OpticalBloomThresholdDrop { get; }
        public float OpticalFovKickDeg { get; }

        public IsoFxActCueEvent(
            string fxId,
            IsoFxInstance instance,
            ActCueSpec cue,
            Vector3 worldPosition,
            Quaternion worldRotation)
            : this(fxId, instance, cue, worldPosition, worldRotation, worldPosition, 0, null) {
        }

        public IsoFxActCueEvent(
            string fxId,
            IsoFxInstance instance,
            ActCueSpec cue,
            Vector3 worldPosition,
            Quaternion worldRotation,
            Vector3 impactWorldPosition)
            : this(fxId, instance, cue, worldPosition, worldRotation, impactWorldPosition, 0, null) {
        }

        public IsoFxActCueEvent(
            string fxId,
            IsoFxInstance instance,
            ActCueSpec cue,
            Vector3 worldPosition,
            Quaternion worldRotation,
            Vector3 impactWorldPosition,
            int hitIndex,
            string hitLabel = null) {
            FxId = fxId;
            Instance = instance;
            Cue = cue;
            WorldPosition = worldPosition;
            WorldRotation = worldRotation;
            ImpactWorldPosition = impactWorldPosition;
            HitIndex = hitIndex;
            if (cue != null) {
                ActHitEventSpec hit = cue.GetHitEvent(hitIndex);
                HitTimestamp = hit.Timestamp;
                HitStopDuration = hit.HitStopDuration;
                CameraShakeAmp = hit.CameraShakeAmp;
                KnockbackDistance = hit.KnockbackDistance;
                HitLabel = string.IsNullOrEmpty(hitLabel) ? hit.Label : hitLabel;
            } else {
                HitTimestamp = 0f;
                HitStopDuration = 0f;
                CameraShakeAmp = 0f;
                KnockbackDistance = 0f;
                HitLabel = string.IsNullOrEmpty(hitLabel) ? "Primary" : hitLabel;
            }

            OpticalChromaticAmp = cue != null ? cue.OpticalChromaticAmp : 0f;
            OpticalVignettePulse = cue != null ? cue.OpticalVignettePulse : 0f;
            OpticalExposureFlash = cue != null ? cue.OpticalExposureFlash : 0f;
            OpticalPunchDuration = cue != null ? cue.OpticalPunchDuration : 0f;
            OpticalRadialSpeedlinesAmp = cue != null ? cue.OpticalRadialSpeedlinesAmp : 0f;
            OpticalInvertFlashDuration = cue != null ? cue.OpticalInvertFlashDuration : 0f;
            OpticalRadialBlurAmp = cue != null ? cue.OpticalRadialBlurAmp : 0f;
            OpticalChromaticSplitAmp = cue != null ? cue.OpticalChromaticSplitAmp : 0f;
            OpticalAnamorphicFlareAmp = cue != null ? cue.OpticalAnamorphicFlareAmp : 0f;
            OpticalSlashSplitAngleDeg = cue != null ? cue.OpticalSlashSplitAngleDeg : 0f;
            OpticalSlashSplitOffset = cue != null ? cue.OpticalSlashSplitOffset : 0f;
            OpticalBloomBoost = cue != null ? cue.OpticalBloomBoost : 0f;
            OpticalBloomThresholdDrop = cue != null ? cue.OpticalBloomThresholdDrop : 0f;
            OpticalFovKickDeg = cue != null ? cue.OpticalFovKickDeg : 0f;
        }

        public IsoFxActCueEvent(
            string fxId,
            IsoFxInstance instance,
            Vector3 worldPosition,
            Quaternion worldRotation,
            Vector3 impactWorldPosition,
            float hitTimestamp,
            float cameraShakeAmp,
            float opticalBloomBoost = 0f,
            float opticalPunchDuration = 0f,
            int hitIndex = 0,
            string hitLabel = "ArrayImpact") {
            FxId = fxId;
            Instance = instance;
            Cue = null;
            WorldPosition = worldPosition;
            WorldRotation = worldRotation;
            ImpactWorldPosition = impactWorldPosition;
            HitIndex = hitIndex;
            HitLabel = string.IsNullOrEmpty(hitLabel) ? "ArrayImpact" : hitLabel;
            HitTimestamp = hitTimestamp;
            HitStopDuration = 0f;
            CameraShakeAmp = cameraShakeAmp;
            KnockbackDistance = 0f;
            OpticalChromaticAmp = 0f;
            OpticalVignettePulse = 0f;
            OpticalExposureFlash = 0f;
            OpticalPunchDuration = opticalPunchDuration;
            OpticalRadialSpeedlinesAmp = 0f;
            OpticalInvertFlashDuration = 0f;
            OpticalRadialBlurAmp = 0f;
            OpticalChromaticSplitAmp = 0f;
            OpticalAnamorphicFlareAmp = 0f;
            OpticalSlashSplitAngleDeg = 0f;
            OpticalSlashSplitOffset = 0f;
            OpticalBloomBoost = opticalBloomBoost;
            OpticalBloomThresholdDrop = 0f;
            OpticalFovKickDeg = 0f;
        }
    }

    public readonly struct IsoFxEventCue {
        public string FxId { get; }
        public IsoFxInstance Instance { get; }
        public float Timestamp { get; }
        public string Tag { get; }
        public Vector3 WorldPosition { get; }
        public Quaternion WorldRotation { get; }

        public IsoFxEventCue(
            string fxId,
            IsoFxInstance instance,
            float timestamp,
            string tag,
            Vector3 worldPosition,
            Quaternion worldRotation) {
            FxId = fxId ?? string.Empty;
            Instance = instance;
            Timestamp = timestamp;
            Tag = tag ?? string.Empty;
            WorldPosition = worldPosition;
            WorldRotation = worldRotation;
        }
    }

    public readonly struct IsoFxAudioCue {
        public string FxId { get; }
        public IsoFxInstance Instance { get; }
        public float TimeSeconds { get; }
        public string SfxCategory { get; }
        public float Pitch { get; }
        public float Volume { get; }
        public Vector3 WorldPosition { get; }
        public Quaternion WorldRotation { get; }

        public IsoFxAudioCue(
            string fxId,
            IsoFxInstance instance,
            float timeSeconds,
            string sfxCategory,
            float pitch,
            float volume,
            Vector3 worldPosition,
            Quaternion worldRotation) {
            FxId = fxId ?? string.Empty;
            Instance = instance;
            TimeSeconds = timeSeconds;
            SfxCategory = sfxCategory ?? string.Empty;
            Pitch = pitch;
            Volume = volume;
            WorldPosition = worldPosition;
            WorldRotation = worldRotation;
        }
    }

    public readonly struct IsoFxActorVisualFeedbackEvent {
        public string FxId { get; }
        public IsoFxInstance Instance { get; }
        public FxActorFeedbackRole Role { get; }
        public FxActorFeedbackPhase Phase { get; }
        public Color Color { get; }
        public float RimStrength { get; }
        public float HitFlashAmount { get; }
        public float DurationSeconds { get; }
        public string Mode { get; }
        public FxTrackSocket TargetSocket { get; }

        public IsoFxActorVisualFeedbackEvent(
            string fxId,
            IsoFxInstance instance,
            FxActorFeedbackRole role,
            FxActorFeedbackPhase phase,
            Color color,
            float rimStrength,
            float hitFlashAmount,
            float durationSeconds)
            : this(
                fxId,
                instance,
                role,
                phase,
                color,
                rimStrength,
                hitFlashAmount,
                durationSeconds,
                string.Empty,
                role == FxActorFeedbackRole.Target ? FxTrackSocket.TargetCenter : FxTrackSocket.CasterCenter) {
        }

        public IsoFxActorVisualFeedbackEvent(
            string fxId,
            IsoFxInstance instance,
            FxActorFeedbackRole role,
            FxActorFeedbackPhase phase,
            Color color,
            float rimStrength,
            float hitFlashAmount,
            float durationSeconds,
            string mode,
            FxTrackSocket targetSocket) {
            FxId = fxId ?? string.Empty;
            Instance = instance;
            Role = role;
            Phase = phase;
            Color = color;
            RimStrength = rimStrength;
            HitFlashAmount = hitFlashAmount;
            DurationSeconds = durationSeconds;
            Mode = mode ?? string.Empty;
            TargetSocket = targetSocket;
        }
    }

    public static class IsoFx {
        public static event Action<IsoFxActCueEvent> OnHitFrame;
        public static event Action<IsoFxActCueEvent> OnHitStop;
        public static event Action<IsoFxActCueEvent> OnCameraImpulse;
        public static event Action<IsoFxEventCue> OnEventCue;
        public static event Action<IsoFxAudioCue> OnAudioCue;
        public static event Action<IsoFxActorVisualFeedbackEvent> OnActorVisualFeedback;

        public static bool AutoTickInUpdate {
            get => IsoFxRuntimeManager.Instance.AutoTickInUpdate;
            set => IsoFxRuntimeManager.Instance.AutoTickInUpdate = value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() {
            OnHitFrame = null;
            OnHitStop = null;
            OnCameraImpulse = null;
            OnEventCue = null;
            OnAudioCue = null;
            OnActorVisualFeedback = null;
        }

        public static void Tick(float deltaTime) {
            if (IsoFxRuntimeManager.HasInstance) {
                IsoFxRuntimeManager.Instance.Tick(deltaTime);
            }
        }

        public static void CleanupCustomShaderCache() {
            CustomShaderRegistry.CleanupCachedMaterials();
        }

        public static bool HasDefinition(string fxId) {
            return IsoFxRuntimeManager.HasInstance && IsoFxRuntimeManager.Instance.HasDefinition(fxId);
        }

        public static IsoFxInstance Play<TFx>(
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            return IsoFxRuntimeManager.Instance.Play<TFx>(position, rotation, paletteOverride, scale, seed);
        }

        public static IsoFxInstance Play<TFx>(Vector3 position) where TFx : class, IFxDefinition, new() {
            return IsoFxRuntimeManager.Instance.Play<TFx>(position, Quaternion.identity);
        }

        public static IsoFxInstance Play(
            IFxDefinition definition,
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.Play(definition, position, rotation, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayById(
            string fxId,
            Vector3 position,
            Quaternion rotation,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayById(fxId, position, rotation, paletteOverride, scale, seed);
        }

        public static bool TryPlayById(
            string fxId,
            Vector3 position,
            Quaternion rotation,
            out IsoFxInstance instance,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.TryPlayById(fxId, position, rotation, out instance, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayBeam<TFx>(
            Vector3 startWorld,
            Vector3 endWorld,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            return IsoFxRuntimeManager.Instance.PlayBeam<TFx>(startWorld, endWorld, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayBeam(
            IFxDefinition definition,
            Vector3 startWorld,
            Vector3 endWorld,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayBeam(definition, startWorld, endWorld, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayBeamById(
            string fxId,
            Vector3 startWorld,
            Vector3 endWorld,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayBeamById(fxId, startWorld, endWorld, paletteOverride, scale, seed);
        }

        public static bool TryPlayBeamById(
            string fxId,
            Vector3 startWorld,
            Vector3 endWorld,
            out IsoFxInstance instance,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.TryPlayBeamById(fxId, startWorld, endWorld, out instance, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayOnRenderer<TFx>(
            Renderer targetRenderer,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            return IsoFxRuntimeManager.Instance.PlayOnRenderer<TFx>(targetRenderer, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayOnRenderer(
            IFxDefinition definition,
            Renderer targetRenderer,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayOnRenderer(definition, targetRenderer, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayOnRendererById(
            string fxId,
            Renderer targetRenderer,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayOnRendererById(fxId, targetRenderer, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayAfterimage<TFx>(
            SkinnedMeshRenderer sourceSkinned,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) where TFx : class, IFxDefinition, new() {
            return IsoFxRuntimeManager.Instance.PlayAfterimage<TFx>(sourceSkinned, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayAfterimage(
            IFxDefinition definition,
            SkinnedMeshRenderer sourceSkinned,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayAfterimage(definition, sourceSkinned, paletteOverride, scale, seed);
        }

        public static IsoFxInstance PlayAfterimageById(
            string fxId,
            SkinnedMeshRenderer sourceSkinned,
            FxPalette? paletteOverride = null,
            float scale = 1f,
            uint seed = 0u) {
            return IsoFxRuntimeManager.Instance.PlayAfterimageById(fxId, sourceSkinned, paletteOverride, scale, seed);
        }

        public static void Prewarm<TFx>(int count) where TFx : class, IFxDefinition, new() {
            IsoFxRuntimeManager.Instance.Prewarm<TFx>(count);
        }

        public static void Prewarm(IFxDefinition definition, int count) {
            IsoFxRuntimeManager.Instance.Prewarm(definition, count);
        }

        public static bool TryPrewarmById(string fxId, int count) {
            return IsoFxRuntimeManager.Instance.TryPrewarmById(fxId, count);
        }

        public static void RegisterDefinition(IFxDefinition definition) {
            IsoFxRuntimeManager.Instance.RegisterDefinition(definition);
        }

        public static void StopEmitting(IsoFxInstance instance, float maxFadeTailSeconds = 2.0f) {
            if (IsoFxRuntimeManager.HasInstance) {
                IsoFxRuntimeManager.Instance.StopEmitting(instance, maxFadeTailSeconds);
            }
        }

        public static void Stop(IsoFxInstance instance) {
            if (IsoFxRuntimeManager.HasInstance) {
                IsoFxRuntimeManager.Instance.Stop(instance);
            }
        }

        public static void StopAll() {
            if (IsoFxRuntimeManager.HasInstance) {
                IsoFxRuntimeManager.Instance.StopAll();
            }
        }

        internal static void RaiseHitFrame(in IsoFxActCueEvent evt) => OnHitFrame?.Invoke(evt);
        internal static void RaiseHitStop(in IsoFxActCueEvent evt) => OnHitStop?.Invoke(evt);
        internal static void RaiseCameraImpulse(in IsoFxActCueEvent evt) => OnCameraImpulse?.Invoke(evt);
        internal static void RaiseEventCue(in IsoFxEventCue evt) => OnEventCue?.Invoke(evt);
        internal static void RaiseAudioCue(in IsoFxAudioCue evt) => OnAudioCue?.Invoke(evt);
        internal static void RaiseActorVisualFeedback(in IsoFxActorVisualFeedbackEvent evt) => OnActorVisualFeedback?.Invoke(evt);
    }
}
