using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FxStudio.Editor.Staging {
    public sealed class DummyActorRig {
        public GameObject Root { get; }
        public Transform CasterRoot { get; }
        public Transform CasterBodyPivot { get; }
        public Transform CasterRightArmPivot { get; }
        public Transform CasterLeftArmPivot { get; }
        public Transform CasterCenterSocket { get; }
        public Transform CasterWeaponTipSocket { get; }
        public Transform TargetRoot { get; }
        public Transform TargetBodyPivot { get; }
        public Transform TargetFeetSocket { get; }
        public Transform TargetCenterSocket { get; }
        public Renderer CasterShadowRenderer { get; }
        public Renderer TargetShadowRenderer { get; }
        public Renderer CasterWeaponRenderer { get; }
        public Renderer CasterBodyRenderer { get; }
        public Renderer TargetBodyRenderer { get; }
        public IReadOnlyList<Renderer> CasterRenderers { get; }
        public IReadOnlyList<Renderer> TargetRenderers { get; }
        public Transform TargetRingRoot { get; }
        public IReadOnlyList<Transform> RingTargetRoots { get; }
        public IReadOnlyList<Renderer> RingTargetRenderers { get; }
        public IReadOnlyList<Renderer> RingTargetShadowRenderers { get; }
        public IReadOnlyList<Transform> RingTargetBodyPivots { get; }
        public Transform TelegraphRingRoot { get; }
        public Renderer TelegraphRingRenderer { get; }
        public float ActiveTargetRingRadius { get; private set; } = DummyRigBuilder.TargetRingRadius;

        public void SetTargetRingRadius(float radius) {
            ActiveTargetRingRadius = Mathf.Clamp(radius, 1.5f, 5.5f);
        }

        public DummyActorRig(
            GameObject root,
            Transform casterRoot,
            Transform casterBodyPivot,
            Transform casterRightArmPivot,
            Transform casterLeftArmPivot,
            Transform casterCenterSocket,
            Transform casterWeaponTipSocket,
            Transform targetRoot,
            Transform targetBodyPivot,
            Transform targetFeetSocket,
            Transform targetCenterSocket,
            Renderer casterShadowRenderer,
            Renderer targetShadowRenderer,
            Renderer casterWeaponRenderer,
            Renderer casterBodyRenderer,
            Renderer targetBodyRenderer,
            List<Renderer> casterRenderers,
            List<Renderer> targetRenderers,
            Transform targetRingRoot,
            IReadOnlyList<Transform> ringTargetRoots,
            IReadOnlyList<Renderer> ringTargetRenderers,
            IReadOnlyList<Renderer> ringTargetShadowRenderers,
            IReadOnlyList<Transform> ringTargetBodyPivots,
            Transform telegraphRingRoot = null,
            Renderer telegraphRingRenderer = null) {
            Root = root;
            CasterRoot = casterRoot;
            CasterBodyPivot = casterBodyPivot;
            CasterRightArmPivot = casterRightArmPivot;
            CasterLeftArmPivot = casterLeftArmPivot;
            CasterCenterSocket = casterCenterSocket;
            CasterWeaponTipSocket = casterWeaponTipSocket;
            TargetRoot = targetRoot;
            TargetBodyPivot = targetBodyPivot;
            TargetFeetSocket = targetFeetSocket;
            TargetCenterSocket = targetCenterSocket;
            CasterShadowRenderer = casterShadowRenderer;
            TargetShadowRenderer = targetShadowRenderer;
            CasterWeaponRenderer = casterWeaponRenderer;
            CasterBodyRenderer = casterBodyRenderer;
            TargetBodyRenderer = targetBodyRenderer;
            CasterRenderers = casterRenderers;
            TargetRenderers = targetRenderers;
            TargetRingRoot = targetRingRoot;
            RingTargetRoots = ringTargetRoots ?? Array.Empty<Transform>();
            RingTargetRenderers = ringTargetRenderers ?? Array.Empty<Renderer>();
            RingTargetShadowRenderers = ringTargetShadowRenderers ?? Array.Empty<Renderer>();
            RingTargetBodyPivots = ringTargetBodyPivots ?? Array.Empty<Transform>();
            TelegraphRingRoot = telegraphRingRoot;
            TelegraphRingRenderer = telegraphRingRenderer;
        }

        public void SetVisibility(bool showCaster, bool showTarget, bool showTargetRing = false) {
            if (CasterRoot != null) {
                CasterRoot.gameObject.SetActive(showCaster);
            }

            if (TargetRoot != null) {
                TargetRoot.gameObject.SetActive(showTarget);
            }

            if (TargetRingRoot != null) {
                TargetRingRoot.gameObject.SetActive(showTargetRing);
            }
        }

        public void SetShadowVisibility(bool showCasterShadow, bool showTargetShadow, bool showTargetRingShadow = false) {
            if (CasterShadowRenderer != null) {
                CasterShadowRenderer.enabled = showCasterShadow;
            }

            if (TargetShadowRenderer != null) {
                TargetShadowRenderer.enabled = showTargetShadow;
            }

            if (RingTargetShadowRenderers != null) {
                for (int i = 0; i < RingTargetShadowRenderers.Count; i++) {
                    if (RingTargetShadowRenderers[i] != null) {
                        RingTargetShadowRenderers[i].enabled = showTargetRingShadow;
                    }
                }
            }
        }

        public void ResetRestPoses(Vector3 casterPos, Vector3 targetPos) {
            if (CasterRoot != null) {
                CasterRoot.localPosition = casterPos;
                CasterRoot.localRotation = Quaternion.identity;
            }

            if (CasterBodyPivot != null) {
                CasterBodyPivot.localPosition = Vector3.zero;
                CasterBodyPivot.localRotation = Quaternion.identity;
                CasterBodyPivot.localScale = Vector3.one;
            }

            if (CasterShadowRenderer != null) {
                Transform st = CasterShadowRenderer.transform;
                st.localPosition = new Vector3(0f, 0.004f, 0f);
                st.localScale = new Vector3(1.15f, 1.15f, 1f);
                CasterShadowRenderer.SetPropertyBlock(null);
            }

            if (CasterRightArmPivot != null) {
                CasterRightArmPivot.localRotation = Quaternion.Euler(10f, 0f, -12f);
            }

            if (CasterLeftArmPivot != null) {
                CasterLeftArmPivot.localRotation = Quaternion.Euler(10f, 0f, 12f);
            }

            if (TargetRoot != null) {
                TargetRoot.localPosition = targetPos;
                TargetRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            if (TargetBodyPivot != null) {
                TargetBodyPivot.localPosition = Vector3.zero;
                TargetBodyPivot.localRotation = Quaternion.identity;
                TargetBodyPivot.localScale = Vector3.one;
            }

            if (TelegraphRingRoot != null) {
                TelegraphRingRoot.gameObject.SetActive(false);
            }

            if (TargetRingRoot != null && RingTargetRoots != null && RingTargetRoots.Count > 0) {
                TargetRingRoot.localPosition = Vector3.zero;
                TargetRingRoot.localRotation = Quaternion.identity;
                int count = RingTargetRoots.Count;
                float angleStep = 360f / count;
                float radius = ActiveTargetRingRadius;
                for (int i = 0; i < count; i++) {
                    Transform ringTarget = RingTargetRoots[i];
                    if (ringTarget == null) {
                        continue;
                    }

                    float yawDeg = DummyRigBuilder.TargetRingBaseYawDeg + i * angleStep;
                    Vector3 dir = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
                    ringTarget.localPosition = casterPos + dir * radius;
                    ringTarget.localRotation = Quaternion.Euler(0f, yawDeg + 180f, 0f);
                    Transform bodyPivot = i < RingTargetBodyPivots.Count ? RingTargetBodyPivots[i] : null;
                    if (bodyPivot != null) {
                        bodyPivot.localPosition = Vector3.zero;
                        bodyPivot.localRotation = Quaternion.identity;
                        bodyPivot.localScale = Vector3.one;
                    }
                }
            }
        }
    }

    public sealed class ActPlaybackRig {
        private static readonly int PropRimColor = Shader.PropertyToID("_RimColor");
        private static readonly int PropRimStrength = Shader.PropertyToID("_RimStrength");
        private static readonly int PropHitFlashColor = Shader.PropertyToID("_HitFlashColor");
        private static readonly int PropHitFlashAmount = Shader.PropertyToID("_HitFlashAmount");
        private static readonly int PropStatusTintColor = Shader.PropertyToID("_StatusTintColor");
        private static readonly int PropStatusTintAmount = Shader.PropertyToID("_StatusTintAmount");
        private static readonly int PropStatusMode = Shader.PropertyToID("_StatusMode");
        private static readonly int PropStatusTime = Shader.PropertyToID("_StatusTime");
        private static readonly int PropStatusRimStrength = Shader.PropertyToID("_StatusRimStrength");
        private static readonly int PropShadowColor = Shader.PropertyToID("_Color");
        private static readonly int PropShadowAlpha = Shader.PropertyToID("_Alpha");
        private static readonly Color GroundSlamTelegraphColor = new Color(1.0f, 0.36f, 0.12f, 1.0f);

        private readonly DummyActorRig _rig;
        private readonly PreviewStageProfile _profile;
        private readonly MaterialPropertyBlock _casterShadowMpb = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock _telegraphMpb = new MaterialPropertyBlock();
        private Material _casterMaterial;
        private Material _targetMaterial;

        public Vector3 CurrentCameraShakeOffset { get; private set; }
        public float CurrentCameraPunchZoomFovDelta { get; private set; }
        public Vector3 CurrentCameraMicroTiltEuler { get; private set; }
        public bool IsInHitStop { get; private set; }
        public float EffectiveFxTime { get; private set; }

        public ActPlaybackRig(DummyActorRig rig, PreviewStageProfile profile) {
            _rig = rig;
            _profile = profile;
        }

        public void SetActorMaterials(Material casterMaterial, Material targetMaterial) {
            _casterMaterial = casterMaterial;
            _targetMaterial = targetMaterial;
        }

        private static readonly Color NeutralWindupRimColor = new Color(1.0f, 0.96f, 0.88f, 1.0f);
        private static readonly Color NeutralHitFlashColor = Color.white;

        public void EvaluateAtTime(
            float elapsedSeconds,
            ActCueSpec cue,
            IReadOnlyList<ActorStatusTintSpec> statusTints = null) {
            if (_rig == null) {
                return;
            }

            _rig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
            CurrentCameraShakeOffset = Vector3.zero;
            CurrentCameraPunchZoomFovDelta = 0f;
            CurrentCameraMicroTiltEuler = Vector3.zero;
            IsInHitStop = false;
            ResetActorMaterialFeedback();

            if (cue == null) {
                EffectiveFxTime = Mathf.Max(0f, elapsedSeconds);
                EvaluateStatusTintOverlays(EffectiveFxTime, statusTints);
                return;
            }

            cue.EvaluateMultiHitTime(elapsedSeconds, out float effFxTime, out bool inHitStop);
            IsInHitStop = inHitStop;
            EffectiveFxTime = effFxTime;

            if (cue.Preset == ActPreset.AuraLoop) {
                float idleBreath = Mathf.Sin(elapsedSeconds * Mathf.PI * 2f) * 0.025f;
                if (_rig.CasterBodyPivot != null) {
                    _rig.CasterBodyPivot.localPosition = new Vector3(0f, idleBreath, 0f);
                }

                EvaluateStatusTintOverlays(EffectiveFxTime, statusTints);
                return;
            }

            float hitTime = Mathf.Max(0f, cue.HitTimestamp);
            float hitStopEnd = hitTime + Mathf.Max(0f, cue.HitStopDuration);
            float recoveryEnd = hitStopEnd + Mathf.Max(0.05f, cue.RecoveryDuration);

            EvaluateCasterActPose(elapsedSeconds, cue, hitTime, hitStopEnd, recoveryEnd);
            EvaluateTargetReactionPose(elapsedSeconds, cue, useWallTime: true);
            UpdateGroundSlamTelegraphRing(elapsedSeconds, cue, hitTime);
            EvaluateCameraShake(elapsedSeconds, cue);
            EvaluateActorMaterialFeedback(elapsedSeconds, cue, hitTime, hitStopEnd);
            EvaluateStatusTintOverlays(EffectiveFxTime, statusTints);
        }

        public void EvaluatePoseOnlyAtFxTime(float fxTime, ActCueSpec cue) {
            if (_rig == null) {
                return;
            }

            _rig.ResetRestPoses(_profile.CasterLocalPosition, _profile.TargetLocalPosition);
            if (cue == null) {
                return;
            }

            if (cue.Preset == ActPreset.AuraLoop) {
                float idleBreath = Mathf.Sin(fxTime * Mathf.PI * 2f) * 0.025f;
                if (_rig.CasterBodyPivot != null) {
                    _rig.CasterBodyPivot.localPosition = new Vector3(0f, idleBreath, 0f);
                }

                return;
            }

            float clampedT = Mathf.Max(0f, fxTime);
            float hitTime = Mathf.Max(0f, cue.HitTimestamp);
            float recoveryEnd = hitTime + Mathf.Max(0.05f, cue.RecoveryDuration);
            EvaluateCasterActPose(clampedT, cue, hitTime, hitTime, recoveryEnd);
            EvaluateTargetReactionPose(clampedT, cue, useWallTime: false);
        }

        public void ResetActorMaterialFeedback() {
            ApplyMaterialFeedback(_casterMaterial, Color.white, 0f, Color.white, 0f);
            ApplyMaterialFeedback(_targetMaterial, Color.white, 0f, Color.white, 0f);
            ApplyStatusOverlay(_casterMaterial, Color.white, 0f, 0f, 0f, 0f);
            ApplyStatusOverlay(_targetMaterial, Color.white, 0f, 0f, 0f, 0f);
        }

        private void EvaluateStatusTintOverlays(float evalTime, IReadOnlyList<ActorStatusTintSpec> statusTints) {
            if (statusTints == null || statusTints.Count == 0) {
                return;
            }

            for (int i = 0; i < statusTints.Count; i++) {
                ActorStatusTintSpec spec = statusTints[i];
                if (spec == null) {
                    continue;
                }

                float endTime = spec.StartTime + Mathf.Max(0.01f, spec.Duration);
                if (evalTime < spec.StartTime || evalTime > endTime) {
                    continue;
                }

                float localT = evalTime - spec.StartTime;
                float norm = Mathf.Clamp01(localT / Mathf.Max(0.01f, spec.Duration));
                float fadeIn = Mathf.Clamp01(localT / 0.08f);
                float fadeOut = norm > 0.85f ? Mathf.Clamp01((1f - norm) / 0.15f) : 1f;
                float env = Mathf.Min(fadeIn, fadeOut);

                float modeId = ResolveStatusModeFloat(spec.Mode);
                float tintAmount = Mathf.Clamp01(0.78f * spec.Intensity * env);
                float rimStrength = Mathf.Clamp(1.55f * spec.Intensity * env, 0f, 4f);
                Material mat = spec.Role == FxActorFeedbackRole.Target ? _targetMaterial : _casterMaterial;

                ApplyStatusOverlay(mat, spec.TintColor, tintAmount, modeId, evalTime, rimStrength);
            }
        }

        private static float ResolveStatusModeFloat(string mode) {
            if (string.IsNullOrWhiteSpace(mode)) {
                return 0f;
            }

            string normalized = mode.Trim().ToLowerInvariant();
            if (normalized.Contains("freeze") || normalized.Contains("frost") || normalized.Contains("ice")) {
                return 1f;
            }

            if (normalized.Contains("glitch") || normalized.Contains("cyber") || normalized.Contains("error")) {
                return 2f;
            }

            if (normalized.Contains("armor") || normalized.Contains("shield") || normalized.Contains("coat")) {
                return 3f;
            }

            return 0f;
        }

        private void EvaluateActorMaterialFeedback(
            float t,
            ActCueSpec cue,
            float hitTime,
            float hitStopEnd) {
            float windupStart = Mathf.Max(0f, hitTime - Mathf.Max(0f, cue.WindupDuration));
            if (cue.WindupDuration > 0.005f && t >= windupStart && t < hitTime) {
                float windupT = Mathf.Clamp01((t - windupStart) / Mathf.Max(0.01f, hitTime - windupStart));
                float rimStrength = Mathf.Lerp(0.55f, 1.95f, SmoothEaseOut(windupT));
                ApplyMaterialFeedback(_casterMaterial, NeutralWindupRimColor, rimStrength, NeutralWindupRimColor, 0f);
            } else if (t >= hitTime && t <= hitStopEnd && cue.WindupDuration > 0.005f) {
                float fade = cue.HitStopDuration > 0.001f
                    ? 1f - Mathf.Clamp01((t - hitTime) / cue.HitStopDuration)
                    : 0.35f;
                ApplyMaterialFeedback(_casterMaterial, NeutralWindupRimColor, 0.75f * fade, NeutralWindupRimColor, 0f);
            }

            float maxFlashEnv = 0f;
            float priorHitStop = 0f;
            int totalHits = cue.TotalHitCount;
            for (int k = 0; k < totalHits; k++) {
                ActHitEventSpec h = cue.GetChronologicalHitEvent(k);
                float hitStart = Mathf.Max(0f, h.Timestamp) + priorHitStop;
                float hitStopDur = Mathf.Max(0f, h.HitStopDuration);
                priorHitStop += hitStopDur;

                float flashEnd = hitStopDur > 0.001f ? (hitStart + hitStopDur) : (hitStart + 0.045f);
                if (t >= hitStart && t <= flashEnd) {
                    float flashNorm = flashEnd > hitStart ? Mathf.Clamp01((t - hitStart) / (flashEnd - hitStart)) : 0f;
                    float flashEnv = 1f - flashNorm * 0.35f;
                    if (flashEnv > maxFlashEnv) {
                        maxFlashEnv = flashEnv;
                    }
                }
            }

            if (maxFlashEnv > 0f) {
                ApplyMaterialFeedback(
                    _targetMaterial,
                    NeutralHitFlashColor,
                    2.15f * maxFlashEnv,
                    NeutralHitFlashColor,
                    0.78f * maxFlashEnv);
            }
        }

        private static void ApplyMaterialFeedback(
            Material mat,
            Color rimColor,
            float rimStrength,
            Color flashColor,
            float flashAmount) {
            if (mat == null) {
                return;
            }

            if (mat.HasProperty(PropRimColor)) {
                mat.SetColor(PropRimColor, rimColor);
            }

            if (mat.HasProperty(PropRimStrength)) {
                mat.SetFloat(PropRimStrength, rimStrength);
            }

            if (mat.HasProperty(PropHitFlashColor)) {
                mat.SetColor(PropHitFlashColor, flashColor);
            }

            if (mat.HasProperty(PropHitFlashAmount)) {
                mat.SetFloat(PropHitFlashAmount, flashAmount);
            }
        }

        private static void ApplyStatusOverlay(
            Material mat,
            Color statusColor,
            float statusAmount,
            float statusMode,
            float statusTime,
            float statusRimStrength) {
            if (mat == null) {
                return;
            }

            if (mat.HasProperty(PropStatusTintColor)) {
                mat.SetColor(PropStatusTintColor, statusColor);
            }

            if (mat.HasProperty(PropStatusTintAmount)) {
                mat.SetFloat(PropStatusTintAmount, statusAmount);
            }

            if (mat.HasProperty(PropStatusMode)) {
                mat.SetFloat(PropStatusMode, statusMode);
            }

            if (mat.HasProperty(PropStatusTime)) {
                mat.SetFloat(PropStatusTime, statusTime);
            }

            if (mat.HasProperty(PropStatusRimStrength)) {
                mat.SetFloat(PropStatusRimStrength, statusRimStrength);
            }
        }

        private void EvaluateCasterActPose(
            float t,
            ActCueSpec cue,
            float hitTime,
            float hitStopEnd,
            float recoveryEnd) {
            float windupStart = Mathf.Max(0f, hitTime - Mathf.Max(0.02f, cue.WindupDuration));
            float windupT = hitTime > windupStart
                ? Mathf.Clamp01((t - windupStart) / (hitTime - windupStart))
                : 1f;

            switch (cue.Preset) {
                case ActPreset.MeleeStrike: {
                    if (t < hitTime) {
                        float yaw = Mathf.Lerp(0f, 55f, SmoothEaseOut(windupT));
                        float armPitch = Mathf.Lerp(10f, -75f, SmoothEaseOut(windupT));
                        ApplyCasterPose(new Vector3(0f, 0f, -0.12f * windupT), new Vector3(-6f * windupT, yaw, 0f), new Vector3(armPitch, 40f * windupT, -25f), new Vector3(20f, 0f, 18f));
                    } else if (t <= hitStopEnd) {
                        ApplyCasterPose(new Vector3(0f, 0f, 0.22f), new Vector3(12f, -45f, 0f), new Vector3(68f, -55f, -35f), new Vector3(25f, 10f, 22f));
                    } else {
                        float recT = Mathf.Clamp01((t - hitStopEnd) / Mathf.Max(0.05f, recoveryEnd - hitStopEnd));
                        float ease = 1f - SmoothEaseOut(recT);
                        ApplyCasterPose(new Vector3(0f, 0f, 0.22f * ease), new Vector3(12f * ease, -45f * ease, 0f), new Vector3(Mathf.Lerp(10f, 68f, ease), -55f * ease, Mathf.Lerp(-12f, -35f, ease)), new Vector3(Mathf.Lerp(10f, 25f, ease), 10f * ease, Mathf.Lerp(12f, 22f, ease)));
                    }

                    break;
                }

                case ActPreset.GroundSlam: {
                    if (cue.WindupDuration >= 0.20f) {
                        if (t < hitTime) {
                            float u = windupT;
                            if (u < 0.20f) {
                                // Phase 1: anticipation crouch squash at start point
                                float p = SmoothEaseOut(u / 0.20f);
                                Vector3 s = Vector3.Lerp(Vector3.one, new Vector3(1.16f, 0.80f, 1.16f), p);
                                float armPitch = Mathf.Lerp(10f, 42f, p);
                                ApplyCasterPose(
                                    new Vector3(0f, -0.18f * p, -2.6f),
                                    new Vector3(18f * p, 0f, 0f),
                                    new Vector3(armPitch, 0f, -18f),
                                    new Vector3(armPitch, 0f, 18f),
                                    s);
                            } else if (u < 0.72f) {
                                // Phase 2: parabolic leap arc to y=3.8m + forward lunge + overhead raise + stretch
                                float p = (u - 0.20f) / 0.52f;
                                float arc = 1f - (1f - p) * (1f - p);
                                float y = Mathf.Lerp(-0.18f, 3.8f, arc);
                                float z = Mathf.Lerp(-2.6f, -0.45f, p);
                                float takeoffStretch = Mathf.Sin(p * Mathf.PI);
                                Vector3 s = Vector3.Lerp(
                                    new Vector3(0.94f, 1.08f, 0.94f),
                                    new Vector3(0.86f, 1.24f, 0.86f),
                                    takeoffStretch);
                                float bodyPitch = Mathf.Lerp(18f, -26f, SmoothEaseOut(p));
                                float armPitch = Mathf.Lerp(42f, -162f, SmoothEaseOut(p));
                                ApplyCasterPose(
                                    new Vector3(0f, y, z),
                                    new Vector3(bodyPitch, 0f, 0f),
                                    new Vector3(armPitch, 0f, -16f),
                                    new Vector3(armPitch, 0f, 16f),
                                    s);
                            } else {
                                // Phase 3: violent dive into impact
                                float p = (u - 0.72f) / 0.28f;
                                float accel = p * p;
                                float y = Mathf.Lerp(3.8f, 0f, accel);
                                float z = Mathf.Lerp(-0.45f, 0f, p);
                                Vector3 s = Vector3.Lerp(
                                    new Vector3(0.94f, 1.08f, 0.94f),
                                    new Vector3(0.82f, 1.28f, 0.82f),
                                    Mathf.Sin(p * Mathf.PI));
                                float bodyPitch = Mathf.Lerp(-26f, 26f, accel);
                                float armPitch = Mathf.Lerp(-162f, 62f, accel);
                                ApplyCasterPose(
                                    new Vector3(0f, y, z),
                                    new Vector3(bodyPitch, 0f, 0f),
                                    new Vector3(armPitch, 0f, -14f),
                                    new Vector3(armPitch, 0f, 14f),
                                    s);
                            }
                        } else if (t <= hitStopEnd) {
                            // Phase 4: heavy superhero crouch landing squash
                            ApplyCasterPose(
                                new Vector3(0f, -0.24f, 0f),
                                new Vector3(30f, 0f, 0f),
                                new Vector3(66f, 0f, -14f),
                                new Vector3(66f, 0f, 14f),
                                new Vector3(1.22f, 0.76f, 1.22f));
                        } else {
                            // Damped spring recovery
                            float recT = Mathf.Clamp01((t - hitStopEnd) / Mathf.Max(0.05f, recoveryEnd - hitStopEnd));
                            float env = 1f - SmoothEaseOut(recT);
                            float bounce = Mathf.Sin(recT * Mathf.PI * 2.0f) * Mathf.Exp(-3.5f * recT) * 0.10f * env;
                            Vector3 recScale = Vector3.Lerp(Vector3.one, new Vector3(1.22f, 0.76f, 1.22f), env) +
                                               new Vector3(-bounce * 0.5f, bounce, -bounce * 0.5f);
                            ApplyCasterPose(
                                new Vector3(0f, -0.24f * env, 0f),
                                new Vector3(30f * env, 0f, 0f),
                                new Vector3(Mathf.Lerp(10f, 66f, env), 0f, Mathf.Lerp(-12f, -14f, env)),
                                new Vector3(Mathf.Lerp(10f, 66f, env), 0f, Mathf.Lerp(12f, 14f, env)),
                                recScale);
                        }
                    } else {
                        // Crisp hop-slam for short windups (< 0.20s)
                        if (t < hitTime) {
                            float lift = Mathf.Sin(windupT * Mathf.PI) * 0.65f;
                            float z = Mathf.Lerp(-0.25f, 0f, windupT);
                            float armLift = Mathf.Lerp(10f, -145f, SmoothEaseOut(windupT));
                            Vector3 hopScale = Vector3.Lerp(Vector3.one, new Vector3(0.92f, 1.12f, 0.92f), Mathf.Sin(windupT * Mathf.PI));
                            ApplyCasterPose(new Vector3(0f, lift, z), new Vector3(-14f * windupT, 0f, 0f), new Vector3(armLift, 0f, -18f), new Vector3(armLift, 0f, 18f), hopScale);
                        } else if (t <= hitStopEnd) {
                            ApplyCasterPose(new Vector3(0f, -0.18f, 0f), new Vector3(24f, 0f, 0f), new Vector3(58f, 0f, -10f), new Vector3(58f, 0f, 10f), new Vector3(1.12f, 0.86f, 1.12f));
                        } else {
                            float recT = Mathf.Clamp01((t - hitStopEnd) / Mathf.Max(0.05f, recoveryEnd - hitStopEnd));
                            float ease = 1f - SmoothEaseOut(recT);
                            Vector3 recScale = Vector3.Lerp(Vector3.one, new Vector3(1.12f, 0.86f, 1.12f), ease);
                            ApplyCasterPose(new Vector3(0f, -0.18f * ease, 0f), new Vector3(24f * ease, 0f, 0f), new Vector3(Mathf.Lerp(10f, 58f, ease), 0f, -12f), new Vector3(Mathf.Lerp(10f, 58f, ease), 0f, 12f), recScale);
                        }
                    }

                    break;
                }

                case ActPreset.CastSpell: {
                    if (t < hitTime) {
                        float raise = Mathf.Lerp(10f, -85f, SmoothEaseOut(windupT));
                        ApplyCasterPose(new Vector3(0f, 0.04f * windupT, -0.06f * windupT), new Vector3(-8f * windupT, 0f, 0f), new Vector3(raise, -15f, -20f), new Vector3(raise, 15f, 20f));
                    } else if (t <= hitStopEnd) {
                        ApplyCasterPose(new Vector3(0f, 0.02f, 0.12f), new Vector3(10f, 0f, 0f), new Vector3(72f, 8f, -14f), new Vector3(72f, -8f, 14f));
                    } else {
                        float recT = Mathf.Clamp01((t - hitStopEnd) / Mathf.Max(0.05f, recoveryEnd - hitStopEnd));
                        float ease = 1f - SmoothEaseOut(recT);
                        ApplyCasterPose(new Vector3(0f, 0.02f * ease, 0.12f * ease), new Vector3(10f * ease, 0f, 0f), new Vector3(Mathf.Lerp(10f, 72f, ease), 8f * ease, -12f), new Vector3(Mathf.Lerp(10f, 72f, ease), -8f * ease, 12f));
                    }

                    break;
                }

                case ActPreset.SpinSlash: {
                    float windupEnd = hitTime > 0.001f
                        ? Mathf.Min(Mathf.Clamp(cue.WindupDuration, 0.02f, hitTime * 0.45f), hitTime)
                        : 0f;
                    if (windupEnd > 1e-4f && t < windupEnd) {
                        float coilU = SmoothEaseOut(Mathf.Clamp01(t / windupEnd));
                        ApplyCasterPose(
                            new Vector3(0f, -0.05f * coilU, -0.08f * coilU),
                            new Vector3(4f * coilU, -52f * coilU, 0f),
                            new Vector3(Mathf.Lerp(10f, -35f, coilU), 55f * coilU, Mathf.Lerp(-12f, -28f, coilU)),
                            new Vector3(Mathf.Lerp(10f, 22f, coilU), -15f * coilU, Mathf.Lerp(12f, 28f, coilU)));
                    } else if (t < hitTime) {
                        float spinDur = Mathf.Max(1e-4f, hitTime - windupEnd);
                        float spinU = Mathf.Clamp01((t - windupEnd) / spinDur);
                        float spinRevs = Mathf.Max(1f, Mathf.Round(spinDur / 0.27f));
                        float totalSpinDeg = spinRevs * 360f + 90f;
                        float yaw = Mathf.Lerp(-52f, -52f + totalSpinDeg, Mathf.Pow(spinU, 1.48f));
                        float blendIn = SmoothEaseOut(Mathf.Clamp01(spinU / 0.15f));
                        ApplyCasterPose(
                            new Vector3(0f, Mathf.Lerp(-0.05f, 0.03f, blendIn), Mathf.Lerp(-0.08f, 0.14f, blendIn)),
                            new Vector3(Mathf.Lerp(4f, 14f, blendIn), yaw, 0f),
                            new Vector3(Mathf.Lerp(-35f, 78f, blendIn), Mathf.Lerp(55f, -40f, blendIn), Mathf.Lerp(-28f, -72f, blendIn)),
                            new Vector3(Mathf.Lerp(22f, 38f, blendIn), Mathf.Lerp(-15f, 35f, blendIn), Mathf.Lerp(28f, 52f, blendIn)));
                    } else if (t <= hitStopEnd) {
                        ApplyCasterPose(
                            new Vector3(0f, 0.02f, 0.20f),
                            new Vector3(14f, 38f, 0f),
                            new Vector3(78f, -45f, -72f),
                            new Vector3(38f, 35f, 52f));
                    } else {
                        float recT = Mathf.Clamp01((t - hitStopEnd) / Mathf.Max(0.05f, recoveryEnd - hitStopEnd));
                        float ease = 1f - SmoothEaseOut(recT);
                        ApplyCasterPose(
                            new Vector3(0f, 0.02f * ease, 0.20f * ease),
                            new Vector3(14f * ease, 38f * ease, 0f),
                            new Vector3(Mathf.Lerp(10f, 78f, ease), -45f * ease, Mathf.Lerp(-12f, -72f, ease)),
                            new Vector3(Mathf.Lerp(10f, 38f, ease), 35f * ease, Mathf.Lerp(12f, 52f, ease)));
                    }

                    break;
                }

                case ActPreset.ProjectileHit:
                default: {
                    float breath = Mathf.Sin(t * 4f) * 0.015f;
                    ApplyCasterPose(new Vector3(0f, breath, 0f), new Vector3(4f, 0f, 0f), new Vector3(35f, 0f, -15f), new Vector3(15f, 0f, 12f));
                    break;
                }
            }
        }

        private void EvaluateTargetReactionPose(
            float t,
            ActCueSpec cue,
            bool useWallTime) {
            float totalPush = 0f;
            float totalTilt = 0f;
            float totalJitter = 0f;
            float totalRoll = 0f;
            float recWindow = Mathf.Max(0.08f, cue.RecoveryDuration);
            float priorHitStop = 0f;
            int totalHits = cue.TotalHitCount;

            for (int k = 0; k < totalHits; k++) {
                ActHitEventSpec h = cue.GetChronologicalHitEvent(k);
                float hitStart = Mathf.Max(0f, h.Timestamp) + (useWallTime ? priorHitStop : 0f);
                float hitStopDur = Mathf.Max(0f, h.HitStopDuration);
                if (useWallTime) {
                    priorHitStop += hitStopDur;
                }

                if (t < hitStart) {
                    continue;
                }

                float knockback = Mathf.Max(0f, h.KnockbackDistance);
                float hitStopEnd = useWallTime ? (hitStart + hitStopDur) : hitStart;
                if (useWallTime && hitStopDur > 0.001f && t <= hitStopEnd) {
                    float hitPhase = (t - hitStart) / hitStopDur;
                    float jitter = Mathf.Sin(hitPhase * Mathf.PI * 6f) * 0.04f;
                    totalJitter += jitter;
                    totalPush += knockback * 0.25f;
                    totalTilt += -18f;
                    totalRoll += jitter * 60f;
                } else {
                    float postT = Mathf.Clamp01((t - hitStopEnd) / recWindow);
                    float pushEnvelope = Mathf.Sin(Mathf.Min(1f, postT * 1.4f) * Mathf.PI * 0.5f) * (1f - SmoothEaseIn(postT));
                    totalPush += knockback * pushEnvelope;
                    totalTilt += -22f * (1f - SmoothEaseOut(postT));
                }
            }

            if (totalPush <= 0f && Mathf.Abs(totalTilt) <= 1e-5f && Mathf.Abs(totalJitter) <= 1e-5f) {
                return;
            }

            totalTilt = Mathf.Clamp(totalTilt, -38f, 15f);
            totalRoll = Mathf.Clamp(totalRoll, -18f, 18f);

            Vector3 baseTargetPos = _profile.TargetLocalPosition;
            if (_rig.TargetRoot != null && _rig.TargetBodyPivot != null) {
                _rig.TargetRoot.localPosition = baseTargetPos + new Vector3(totalJitter, 0f, totalPush);
                _rig.TargetBodyPivot.localRotation = Quaternion.Euler(totalTilt, 0f, totalRoll);
            }

            if (_rig.TargetRingRoot != null &&
                _rig.TargetRingRoot.gameObject.activeSelf &&
                _rig.RingTargetRoots.Count > 0) {
                Vector3 casterPos = _profile.CasterLocalPosition;
                int count = _rig.RingTargetRoots.Count;
                float angleStep = 360f / count;
                float radius = _rig.ActiveTargetRingRadius;
                for (int i = 0; i < count; i++) {
                    Transform ringRoot = _rig.RingTargetRoots[i];
                    if (ringRoot != null) {
                        float yawDeg = DummyRigBuilder.TargetRingBaseYawDeg + i * angleStep;
                        Vector3 radialDir = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
                        Vector3 tangentDir = new Vector3(radialDir.z, 0f, -radialDir.x);
                        ringRoot.localPosition =
                            casterPos +
                            radialDir * (radius + totalPush) +
                            tangentDir * totalJitter;
                    }

                    if (i < _rig.RingTargetBodyPivots.Count && _rig.RingTargetBodyPivots[i] != null) {
                        _rig.RingTargetBodyPivots[i].localRotation = Quaternion.Euler(totalTilt, 0f, totalRoll);
                    }
                }
            }
        }

        private void EvaluateCameraShake(float t, ActCueSpec cue) {
            Vector3 shakeOffset = Vector3.zero;
            float punchFov = 0f;
            Vector3 microTilt = Vector3.zero;
            float priorHitStop = 0f;
            int totalHits = cue.TotalHitCount;

            for (int k = 0; k < totalHits; k++) {
                ActHitEventSpec h = cue.GetChronologicalHitEvent(k);
                float hitStart = Mathf.Max(0f, h.Timestamp) + priorHitStop;
                float hitStopDur = Mathf.Max(0f, h.HitStopDuration);
                priorHitStop += hitStopDur;

                if (t < hitStart) {
                    continue;
                }

                float postHit = t - hitStart;
                if (h.CameraShakeAmp > 0.001f) {
                    float shakeWindow = Mathf.Max(0.18f, hitStopDur + 0.16f);
                    if (postHit <= shakeWindow) {
                        float decay = 1f - (postHit / shakeWindow);
                        float amp = h.CameraShakeAmp * decay * decay;
                        shakeOffset += new Vector3(
                            Mathf.Sin(postHit * 75f) * amp,
                            Mathf.Cos(postHit * 92f) * amp * 0.65f,
                            Mathf.Sin(postHit * 58f + 1.1f) * amp * 0.5f);
                    }

                    float dynWindow = Mathf.Max(0.28f, hitStopDur + 0.28f);
                    if (postHit <= dynWindow) {
                        float u = postHit / dynWindow;
                        float attack = Mathf.Clamp01(postHit / 0.045f);
                        float dynDecay = (1f - u) * (1f - u);
                        float env = attack * dynDecay;
                        float strength = Mathf.Clamp(h.CameraShakeAmp / 0.28f, 0.25f, 1.35f);
                        if (Mathf.Abs(cue.OpticalFovKickDeg) <= 0.01f) {
                            punchFov += -2.4f * strength * env;
                        }

                        microTilt += new Vector3(-0.85f * strength * env, 0f, 1.15f * strength * env);
                    }
                }
            }

            if (Mathf.Abs(cue.OpticalFovKickDeg) > 0.01f) {
                float primaryHitStart = Mathf.Max(0f, cue.HitTimestamp);
                if (t >= primaryHitStart) {
                    float postPrimary = t - primaryHitStart;
                    float kickDur = Mathf.Max(0.18f, cue.OpticalPunchDuration > 0f ? cue.OpticalPunchDuration : 0.24f);
                    if (postPrimary <= kickDur) {
                        float u = postPrimary / kickDur;
                        float attack = Mathf.Clamp01(postPrimary / 0.035f);
                        float env = attack * (1f - u) * (1f - u);
                        punchFov += cue.OpticalFovKickDeg * env;
                    }
                }
            }

            CurrentCameraShakeOffset = shakeOffset;
            CurrentCameraPunchZoomFovDelta = Mathf.Clamp(punchFov, -12.0f, 12.0f);
            CurrentCameraMicroTiltEuler = microTilt;
        }

        private void UpdateGroundSlamTelegraphRing(float t, ActCueSpec cue, float hitTime) {
            if (_rig.TelegraphRingRoot == null) {
                return;
            }

            if (cue == null || cue.Preset != ActPreset.GroundSlam || cue.WindupDuration < 0.15f) {
                _rig.TelegraphRingRoot.gameObject.SetActive(false);
                return;
            }

            float windupStart = Mathf.Max(0f, hitTime - cue.WindupDuration);
            bool visible = t >= windupStart && t < hitTime;
            _rig.TelegraphRingRoot.gameObject.SetActive(visible);
            if (!visible) {
                return;
            }

            float u = Mathf.Clamp01((t - windupStart) / Mathf.Max(0.01f, hitTime - windupStart));
            float radiusScale = Mathf.Lerp(1.80f, 0.75f, SmoothEaseOut(u));
            _rig.TelegraphRingRoot.localPosition = _profile.CasterLocalPosition + new Vector3(0f, 0.012f, 0f);
            _rig.TelegraphRingRoot.localScale = new Vector3(radiusScale, radiusScale, 1f);

            if (_rig.TelegraphRingRenderer != null) {
                _telegraphMpb.Clear();
                _telegraphMpb.SetColor(PropShadowColor, GroundSlamTelegraphColor);
                _telegraphMpb.SetFloat(PropShadowAlpha, Mathf.Lerp(0.28f, 0.90f, u));
                _rig.TelegraphRingRenderer.SetPropertyBlock(_telegraphMpb);
            }
        }

        private void ApplyCasterPose(
            Vector3 bodyOffset,
            Vector3 bodyEuler,
            Vector3 rightArmEuler,
            Vector3 leftArmEuler,
            Vector3? bodyScale = null) {
            if (_rig.CasterBodyPivot != null) {
                _rig.CasterBodyPivot.localPosition = bodyOffset;
                _rig.CasterBodyPivot.localRotation = Quaternion.Euler(bodyEuler);
                _rig.CasterBodyPivot.localScale = bodyScale ?? Vector3.one;
            }

            if (_rig.CasterShadowRenderer != null) {
                float height = Mathf.Max(0f, bodyOffset.y);
                float h01 = Mathf.Clamp01(height / 4.0f);
                float shadowScale = Mathf.Lerp(1.15f, 0.42f, h01);
                float shadowAlpha = Mathf.Lerp(0.62f, 0.12f, h01);
                Transform st = _rig.CasterShadowRenderer.transform;
                st.localPosition = new Vector3(bodyOffset.x, 0.004f, bodyOffset.z);
                st.localScale = new Vector3(shadowScale, shadowScale, 1f);
                _casterShadowMpb.Clear();
                _casterShadowMpb.SetFloat(PropShadowAlpha, shadowAlpha);
                _rig.CasterShadowRenderer.SetPropertyBlock(_casterShadowMpb);
            }

            if (_rig.CasterRightArmPivot != null) {
                _rig.CasterRightArmPivot.localRotation = Quaternion.Euler(rightArmEuler);
            }

            if (_rig.CasterLeftArmPivot != null) {
                _rig.CasterLeftArmPivot.localRotation = Quaternion.Euler(leftArmEuler);
            }
        }

        private static float SmoothEaseOut(float x) {
            float inv = 1f - Mathf.Clamp01(x);
            return 1f - inv * inv;
        }

        private static float SmoothEaseIn(float x) {
            float c = Mathf.Clamp01(x);
            return c * c;
        }
    }

    public static class DummyRigBuilder {
        private const string ContactShadowName = "ContactShadow";
        public const float TargetRingRadius = 2.80f;
        public const float TargetRingBaseYawDeg = 20f;
        private const int TargetRingActorCount = 4;

        public static GameObject CreateDummyHierarchy(
            Material casterMaterial,
            Material targetMaterial,
            PreviewStageProfile profile,
            Scene targetScene = default) {
            var root = new GameObject("DummyRig");
            if (targetScene.IsValid()) {
                SceneManager.MoveGameObjectToScene(root, targetScene);
            }

            try {
                CreateHumanoidActor("Caster", root.transform, profile.CasterLocalPosition, Quaternion.identity, casterMaterial, includeWeaponMarker: true);
                CreateHumanoidActor("Target", root.transform, profile.TargetLocalPosition, Quaternion.Euler(0f, 180f, 0f), targetMaterial, includeWeaponMarker: false);
                return root;
            } catch {
                UnityEngine.Object.DestroyImmediate(root);
                throw;
            }
        }

        public static DummyActorRig BindFromHierarchy(GameObject root, PreviewStageProfile profile) {
            if (root == null) {
                throw new ArgumentNullException(nameof(root));
            }

            Transform casterRoot = root.transform.Find("Caster");
            Transform casterBody = casterRoot != null ? casterRoot.Find("BodyPivot") : null;
            Transform casterRightArm = casterBody != null ? casterBody.Find("RightArmPivot") : null;
            Transform casterLeftArm = casterBody != null ? casterBody.Find("LeftArmPivot") : null;

            Transform targetRoot = root.transform.Find("Target");
            Transform targetBody = targetRoot != null ? targetRoot.Find("BodyPivot") : null;

            Transform casterCenterSocket = EnsureSocket(casterBody, "CasterCenterSocket", new Vector3(0f, 0.95f, 0f));
            Transform casterWeaponTipSocket = EnsureSocket(casterRightArm, "WeaponTipSocket", new Vector3(0f, -0.52f, 1.65f));
            Transform targetFeetSocket = EnsureSocket(targetRoot, "TargetFeetSocket", Vector3.zero);
            Transform targetCenterSocket = EnsureSocket(targetBody, "TargetCenterSocket", new Vector3(0f, 0.95f, 0f));

            Renderer casterShadow = EnsureContactShadow(casterRoot);
            Renderer targetShadow = EnsureContactShadow(targetRoot);

            Transform weaponAnchorTrans = casterRightArm != null ? casterRightArm.Find("WeaponAnchor") : null;
            Transform weaponBladeTrans = weaponAnchorTrans != null ? weaponAnchorTrans.Find("WeaponBlade") : null;
            Renderer casterWeaponRenderer = weaponBladeTrans != null
                ? weaponBladeTrans.GetComponent<Renderer>()
                : (weaponAnchorTrans != null ? weaponAnchorTrans.GetComponentInChildren<Renderer>() : null);
            Transform casterTorsoTrans = casterBody != null ? casterBody.Find("Torso") : null;
            Renderer casterBodyRenderer = casterTorsoTrans != null ? casterTorsoTrans.GetComponent<Renderer>() : null;
            Transform targetTorsoTrans = targetBody != null ? targetBody.Find("Torso") : null;
            Renderer targetBodyRenderer = targetTorsoTrans != null ? targetTorsoTrans.GetComponent<Renderer>() : null;

            var casterRenderers = CollectBodyRenderers(casterRoot, casterShadow);
            var targetRenderers = CollectBodyRenderers(targetRoot, targetShadow);

            Transform targetRingRoot = EnsureTargetRing(
                root.transform,
                profile.CasterLocalPosition,
                out List<Transform> ringTargetRoots,
                out List<Renderer> ringTargetRenderers,
                out List<Renderer> ringTargetShadowRenderers,
                out List<Transform> ringTargetBodyPivots);

            Transform telegraphRingRoot = EnsureGroundSlamTelegraphRing(
                root.transform,
                profile.CasterLocalPosition,
                out Renderer telegraphRingRenderer);

            var rig = new DummyActorRig(
                root,
                casterRoot,
                casterBody,
                casterRightArm,
                casterLeftArm,
                casterCenterSocket,
                casterWeaponTipSocket,
                targetRoot,
                targetBody,
                targetFeetSocket,
                targetCenterSocket,
                casterShadow,
                targetShadow,
                casterWeaponRenderer,
                casterBodyRenderer,
                targetBodyRenderer,
                casterRenderers,
                targetRenderers,
                targetRingRoot,
                ringTargetRoots,
                ringTargetRenderers,
                ringTargetShadowRenderers,
                ringTargetBodyPivots,
                telegraphRingRoot,
                telegraphRingRenderer);
            rig.ResetRestPoses(profile.CasterLocalPosition, profile.TargetLocalPosition);
            return rig;
        }

        private static Transform EnsureTargetRing(
            Transform rootTransform,
            Vector3 casterPos,
            out List<Transform> ringTargetRoots,
            out List<Renderer> ringTargetRenderers,
            out List<Renderer> ringTargetShadowRenderers,
            out List<Transform> ringTargetBodyPivots) {
            ringTargetRoots = new List<Transform>(TargetRingActorCount);
            ringTargetRenderers = new List<Renderer>(TargetRingActorCount * 10);
            ringTargetShadowRenderers = new List<Renderer>(TargetRingActorCount);
            ringTargetBodyPivots = new List<Transform>(TargetRingActorCount);

            Transform targetRingRoot = rootTransform.Find("TargetRing");
            if (targetRingRoot == null) {
                var ringGo = new GameObject("TargetRing");
                targetRingRoot = ringGo.transform;
                targetRingRoot.SetParent(rootTransform, worldPositionStays: false);
                ringGo.SetActive(false);
            }

            float angleStep = 360f / TargetRingActorCount;
            for (int i = 0; i < TargetRingActorCount; i++) {
                string actorName = $"RingTarget_{i}";
                Transform actorRoot = targetRingRoot.Find(actorName);
                if (actorRoot == null) {
                    float yawDeg = TargetRingBaseYawDeg + i * angleStep;
                    Vector3 dir = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
                    Vector3 pos = casterPos + dir * TargetRingRadius;
                    Quaternion rot = Quaternion.Euler(0f, yawDeg + 180f, 0f);
                    CreateHumanoidActor(actorName, targetRingRoot, pos, rot, material: null, includeWeaponMarker: false);
                    actorRoot = targetRingRoot.Find(actorName);
                }

                if (actorRoot == null) {
                    continue;
                }

                ringTargetRoots.Add(actorRoot);
                ringTargetBodyPivots.Add(actorRoot.Find("BodyPivot"));
                Renderer shadow = EnsureContactShadow(actorRoot);
                ringTargetShadowRenderers.Add(shadow);
                ringTargetRenderers.AddRange(CollectBodyRenderers(actorRoot, shadow));
            }

            return targetRingRoot;
        }

        public static void ApplyMatteMaterials(
            DummyActorRig rig,
            Material casterMat,
            Material targetMat) {
            if (rig == null) {
                return;
            }

            if (casterMat != null) {
                for (int i = 0; i < rig.CasterRenderers.Count; i++) {
                    if (rig.CasterRenderers[i] != null) {
                        rig.CasterRenderers[i].sharedMaterial = casterMat;
                    }
                }
            }

            if (targetMat != null) {
                for (int i = 0; i < rig.TargetRenderers.Count; i++) {
                    if (rig.TargetRenderers[i] != null) {
                        rig.TargetRenderers[i].sharedMaterial = targetMat;
                    }
                }

                for (int i = 0; i < rig.RingTargetRenderers.Count; i++) {
                    if (rig.RingTargetRenderers[i] != null) {
                        rig.RingTargetRenderers[i].sharedMaterial = targetMat;
                    }
                }
            }
        }

        public static void ApplyContactShadowMaterial(DummyActorRig rig, Material contactShadowMat) {
            if (rig == null || contactShadowMat == null) {
                return;
            }

            if (rig.CasterShadowRenderer != null) {
                rig.CasterShadowRenderer.sharedMaterial = contactShadowMat;
            }

            if (rig.TargetShadowRenderer != null) {
                rig.TargetShadowRenderer.sharedMaterial = contactShadowMat;
            }

            for (int i = 0; i < rig.RingTargetShadowRenderers.Count; i++) {
                if (rig.RingTargetShadowRenderers[i] != null) {
                    rig.RingTargetShadowRenderers[i].sharedMaterial = contactShadowMat;
                }
            }

            if (rig.TelegraphRingRenderer != null) {
                rig.TelegraphRingRenderer.sharedMaterial = contactShadowMat;
            }
        }

        private static Transform EnsureGroundSlamTelegraphRing(
            Transform rootTransform,
            Vector3 casterPos,
            out Renderer telegraphRenderer) {
            const string ringName = "GroundSlamTelegraphRing";
            Transform existing = rootTransform.Find(ringName);
            if (existing != null) {
                telegraphRenderer = existing.GetComponent<MeshRenderer>();
                return existing;
            }

            var go = new GameObject(ringName);
            go.transform.SetParent(rootTransform, worldPositionStays: false);
            go.transform.localPosition = casterPos + new Vector3(0f, 0.012f, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = Vector3.one;
            go.SetActive(false);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = BuildTelegraphRingMesh(segments: 36, innerRadius: 1.08f, outerRadius: 1.24f);

            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            telegraphRenderer = mr;
            return go.transform;
        }

        private static Mesh BuildTelegraphRingMesh(int segments, float innerRadius, float outerRadius) {
            int ringSteps = Mathf.Max(12, segments);
            int vertCount = (ringSteps + 1) * 3;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var colors = new Color[vertCount];
            var tris = new int[ringSteps * 12];

            float midRadius = (innerRadius + outerRadius) * 0.5f;
            for (int i = 0; i <= ringSteps; i++) {
                float ang = (i / (float)ringSteps) * Mathf.PI * 2f;
                float cx = Mathf.Cos(ang);
                float sy = Mathf.Sin(ang);
                int b = i * 3;

                verts[b] = new Vector3(cx * innerRadius, sy * innerRadius, 0f);
                verts[b + 1] = new Vector3(cx * midRadius, sy * midRadius, 0f);
                verts[b + 2] = new Vector3(cx * outerRadius, sy * outerRadius, 0f);

                // UVs drive ContactShadow radial mask: 0.04/0.96 -> soft edges, 0.5 -> solid core
                uvs[b] = new Vector2(0.04f, 0.5f);
                uvs[b + 1] = new Vector2(0.5f, 0.5f);
                uvs[b + 2] = new Vector2(0.96f, 0.5f);

                colors[b] = Color.white;
                colors[b + 1] = Color.white;
                colors[b + 2] = Color.white;
            }

            int ti = 0;
            for (int i = 0; i < ringSteps; i++) {
                int c0 = i * 3;
                int n0 = (i + 1) * 3;

                tris[ti++] = c0;
                tris[ti++] = n0;
                tris[ti++] = c0 + 1;
                tris[ti++] = c0 + 1;
                tris[ti++] = n0;
                tris[ti++] = n0 + 1;

                tris[ti++] = c0 + 1;
                tris[ti++] = n0 + 1;
                tris[ti++] = c0 + 2;
                tris[ti++] = c0 + 2;
                tris[ti++] = n0 + 1;
                tris[ti++] = n0 + 2;
            }

            var mesh = new Mesh {
                name = "FxStudio_GroundSlamTelegraphRingMesh",
                hideFlags = HideFlags.HideAndDontSave
            };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static List<Renderer> CollectBodyRenderers(Transform actorRoot, Renderer excludedShadow) {
            var renderers = new List<Renderer>(12);
            if (actorRoot == null) {
                return renderers;
            }

            var all = new List<Renderer>(14);
            actorRoot.GetComponentsInChildren(true, all);
            for (int i = 0; i < all.Count; i++) {
                Renderer r = all[i];
                if (r != null && r != excludedShadow) {
                    renderers.Add(r);
                }
            }

            return renderers;
        }

        private static Transform EnsureSocket(Transform parent, string socketName, Vector3 localPos) {
            if (parent == null) {
                return null;
            }

            Transform existing = parent.Find(socketName);
            if (existing != null) {
                return existing;
            }

            var socket = new GameObject(socketName);
            socket.transform.SetParent(parent, worldPositionStays: false);
            socket.transform.localPosition = localPos;
            socket.transform.localRotation = Quaternion.identity;
            return socket.transform;
        }

        private static Renderer EnsureContactShadow(Transform actorRoot) {
            if (actorRoot == null) {
                return null;
            }

            Transform existing = actorRoot.Find(ContactShadowName);
            if (existing != null) {
                return existing.GetComponent<MeshRenderer>();
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = ContactShadowName;
            quad.transform.SetParent(actorRoot, worldPositionStays: false);
            quad.transform.localPosition = new Vector3(0f, 0.004f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(1.15f, 1.15f, 1f);

            Collider col = quad.GetComponent<Collider>();
            if (col != null) {
                UnityEngine.Object.DestroyImmediate(col);
            }

            var renderer = quad.GetComponent<MeshRenderer>();
            if (renderer != null) {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            return renderer;
        }

        private static void CreateHumanoidActor(
            string actorName,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Material material,
            bool includeWeaponMarker) {
            var actorRoot = new GameObject(actorName);
            actorRoot.transform.SetParent(parent, worldPositionStays: false);
            actorRoot.transform.localPosition = localPos;
            actorRoot.transform.localRotation = localRot;

            var bodyPivot = new GameObject("BodyPivot");
            bodyPivot.transform.SetParent(actorRoot.transform, worldPositionStays: false);

            CreateLimbPrimitive("LeftLeg", PrimitiveType.Capsule, bodyPivot.transform, new Vector3(-0.14f, 0.43f, 0f), Vector3.zero, new Vector3(0.20f, 0.43f, 0.20f), material);
            CreateLimbPrimitive("RightLeg", PrimitiveType.Capsule, bodyPivot.transform, new Vector3(0.14f, 0.43f, 0f), Vector3.zero, new Vector3(0.20f, 0.43f, 0.20f), material);
            CreateLimbPrimitive("Pelvis", PrimitiveType.Cube, bodyPivot.transform, new Vector3(0f, 0.88f, 0f), Vector3.zero, new Vector3(0.38f, 0.16f, 0.24f), material);
            CreateLimbPrimitive("Torso", PrimitiveType.Capsule, bodyPivot.transform, new Vector3(0f, 1.18f, 0f), Vector3.zero, new Vector3(0.46f, 0.30f, 0.28f), material);
            CreateLimbPrimitive("Head", PrimitiveType.Sphere, bodyPivot.transform, new Vector3(0f, 1.65f, 0f), Vector3.zero, new Vector3(0.28f, 0.30f, 0.28f), material);
            CreateLimbPrimitive("FacingVisor", PrimitiveType.Cube, bodyPivot.transform, new Vector3(0f, 1.66f, 0.12f), Vector3.zero, new Vector3(0.18f, 0.06f, 0.08f), material);

            var rightArmPivot = new GameObject("RightArmPivot");
            rightArmPivot.transform.SetParent(bodyPivot.transform, worldPositionStays: false);
            rightArmPivot.transform.localPosition = new Vector3(0.30f, 1.38f, 0f);
            CreateLimbPrimitive("RightArmMesh", PrimitiveType.Capsule, rightArmPivot.transform, new Vector3(0f, -0.26f, 0f), Vector3.zero, new Vector3(0.14f, 0.28f, 0.14f), material);

            if (includeWeaponMarker) {
                var weaponAnchor = new GameObject("WeaponAnchor");
                weaponAnchor.transform.SetParent(rightArmPivot.transform, worldPositionStays: false);
                weaponAnchor.transform.localPosition = new Vector3(0f, -0.52f, 0f);
                weaponAnchor.transform.localRotation = Quaternion.identity;

                CreateLimbPrimitive("WeaponHilt", PrimitiveType.Cube, weaponAnchor.transform, new Vector3(0f, 0f, 0.06f), Vector3.zero, new Vector3(0.045f, 0.045f, 0.24f), material);
                CreateLimbPrimitive("WeaponGuard", PrimitiveType.Cube, weaponAnchor.transform, new Vector3(0f, 0f, 0.20f), Vector3.zero, new Vector3(0.24f, 0.045f, 0.045f), material);
                CreateLimbPrimitive("WeaponBlade", PrimitiveType.Cube, weaponAnchor.transform, new Vector3(0f, 0f, 0.92f), Vector3.zero, new Vector3(0.055f, 0.024f, 1.42f), material);

                EnsureSocket(rightArmPivot.transform, "WeaponTipSocket", new Vector3(0f, -0.52f, 1.65f));
                EnsureSocket(bodyPivot.transform, "CasterCenterSocket", new Vector3(0f, 0.95f, 0f));
            } else {
                EnsureSocket(actorRoot.transform, "TargetFeetSocket", Vector3.zero);
                EnsureSocket(bodyPivot.transform, "TargetCenterSocket", new Vector3(0f, 0.95f, 0f));
            }

            var leftArmPivot = new GameObject("LeftArmPivot");
            leftArmPivot.transform.SetParent(bodyPivot.transform, worldPositionStays: false);
            leftArmPivot.transform.localPosition = new Vector3(-0.30f, 1.38f, 0f);
            CreateLimbPrimitive("LeftArmMesh", PrimitiveType.Capsule, leftArmPivot.transform, new Vector3(0f, -0.26f, 0f), Vector3.zero, new Vector3(0.14f, 0.28f, 0.14f), material);

            EnsureContactShadow(actorRoot.transform);
        }

        private static void CreateLimbPrimitive(
            string name,
            PrimitiveType primitiveType,
            Transform parent,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material material) {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.transform.SetParent(parent, worldPositionStays: false);
            part.name = name;

            Collider col = part.GetComponent<Collider>();
            if (col != null) {
                UnityEngine.Object.DestroyImmediate(col);
            }

            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;

            var renderer = part.GetComponent<MeshRenderer>();
            if (renderer != null) {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (material != null) {
                    renderer.sharedMaterial = material;
                }
            }
        }
    }
}
