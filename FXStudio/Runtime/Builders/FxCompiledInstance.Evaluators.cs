using System;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed partial class FxCompiledInstance {
        private const float MinAxisScale = 0.001f;

        internal static float CompressBloomBoost(
            float trackBloomBoost,
            float cueBloomBoost,
            float chargeBloomBoost,
            float impactBloomBoost) {
            float rawBloomBoost = Mathf.Max(
                Mathf.Max(trackBloomBoost, cueBloomBoost),
                Mathf.Max(chargeBloomBoost, impactBloomBoost));
            return Mathf.Clamp(rawBloomBoost / (1f + rawBloomBoost * 0.85f), 0f, 0.75f);
        }

        internal static float ClampBloomThresholdDrop(float rawThresholdDrop) {
            return Mathf.Clamp(rawThresholdDrop, 0f, 0.18f);
        }

        private float GetFloorSurfaceWorldY() {
            return _floorCollisionPlane != null
                ? _floorCollisionPlane.position.y - FxStudioPaths.FloorPlaneAnchorBias
                : RootTransform.position.y;
        }

        private static void EnsureTrackSharedMaterialBound(
            Renderer renderer,
            string resolvedCustomShaderKey,
            BlendModeKind customBlendMode) {
            if (renderer == null || renderer.sharedMaterial != null) {
                return;
            }

            if (string.IsNullOrEmpty(resolvedCustomShaderKey)) {
                throw new FxStudioBuildException(
                    $"Renderer '{renderer.name}' cannot bind shared material without a resolved custom shader key.");
            }

            renderer.sharedMaterial = CustomShaderRegistry.GetSharedMaterial(resolvedCustomShaderKey, customBlendMode);
        }

        private static void ApplySecondaryShapeToBlock(
            MaterialPropertyBlock mpb,
            Texture2D shape2Tex,
            float accentStrength) {
            if (shape2Tex == null) {
                return;
            }

            mpb.SetTexture(ShaderRecipeRegistry.PropShapeTex2, shape2Tex);
            mpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape2, 1f);
            mpb.SetFloat(ShaderRecipeRegistry.PropShape2AccentStrength, accentStrength);
        }

        private void ApplyCustomShaderCommonBlock(
            MaterialPropertyBlock mpb,
            string trackName,
            string resolvedCustomShaderKey,
            Vector4 customParams,
            float floorSurfaceWorldY,
            bool? zWriteOverride = null) {
            ShaderRecipeRegistry.ApplyChannelsToBlock(mpb, CurrentChannels);
            mpb.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
            if (zWriteOverride.HasValue) {
                mpb.SetFloat(ShaderRecipeRegistry.PropZWrite, zWriteOverride.Value ? 1f : 0f);
            }

            if (string.IsNullOrEmpty(resolvedCustomShaderKey)) {
                return;
            }

            mpb.SetVector(ShaderRecipeRegistry.PropCustomParams, customParams);
            ApplyUserUniformsToBlock(mpb, trackName);
        }

        private void EvaluateUniformBindingsAtTime(float elapsedSeconds) {
            var bindings = Blueprint.UniformBindings;
            if (bindings == null || bindings.Count == 0 || _uniformValues.Length < bindings.Count) {
                return;
            }

            float defaultDur = Mathf.Max(0.01f, EffectiveDuration);
            float t = Mathf.Max(0f, elapsedSeconds);
            for (int i = 0; i < bindings.Count; i++) {
                FxUniformBindingSpec b = bindings[i];
                if (b == null) {
                    _uniformActive[i] = false;
                    continue;
                }

                if (b.Curve != null) {
                    if (t < b.StartTime) {
                        _uniformActive[i] = false;
                        continue;
                    }

                    float dur = b.Duration > 0.001f ? b.Duration : defaultDur;
                    float u = Mathf.Clamp01((t - b.StartTime) / dur);
                    float val = b.Curve.Evaluate(u) * b.Multiplier;
                    _uniformValues[i] = new Vector4(val, 0f, 0f, 0f);
                    if (b.Kind == FxScriptContext.KindInt) {
                        _uniformIntValues[i] = Mathf.RoundToInt(val);
                    }
                    _uniformActive[i] = true;
                } else if (b.Gradient != null) {
                    if (t < b.StartTime) {
                        _uniformActive[i] = false;
                        continue;
                    }

                    float dur = b.Duration > 0.001f ? b.Duration : defaultDur;
                    float u = Mathf.Clamp01((t - b.StartTime) / dur);
                    Color col = b.Gradient.Evaluate(u);
                    float mul = b.Multiplier;
                    _uniformValues[i] = new Vector4(col.r * mul, col.g * mul, col.b * mul, col.a);
                    _uniformActive[i] = true;
                } else {
                    _uniformValues[i] = b.Constant;
                    _uniformIntValues[i] = b.IntConstant;
                    _uniformActive[i] = true;
                }
            }
        }

        private void EvaluateScriptAtTime(float elapsedSeconds, float effectiveProgress) {
            if (ScriptedDefinition == null) {
                return;
            }

            _scriptCtx.ResetFrame();
            _scriptCtx.ElapsedSeconds = elapsedSeconds;
            _scriptCtx.NormalizedTime = effectiveProgress;
            _scriptCtx.Duration = EffectiveDuration;
            _scriptCtx.Scale = Blueprint.Scale * _runtimeScale;
            _scriptCtx.HasPalette = HasPalette;
            _scriptCtx.Palette = _activePalette;
            _scriptCtx.Channels = CurrentChannels;
            ScriptedDefinition.EvaluateScript(_scriptCtx);

            if (_scriptCtx.BloomBoost > 0f) {
                float combined = CurrentBloomBoost + _scriptCtx.BloomBoost;
                CurrentBloomBoost = Mathf.Clamp(combined / (1f + combined * 0.45f), 0f, 0.75f);
            }

            if (_scriptCtx.BloomThresholdDrop > 0f) {
                CurrentBloomThresholdDrop = ClampBloomThresholdDrop(
                    Mathf.Max(CurrentBloomThresholdDrop, _scriptCtx.BloomThresholdDrop));
            }
        }

        private void ApplyUserUniformsToBlock(MaterialPropertyBlock mpb, string trackName) {
            var bindings = Blueprint.UniformBindings;
            if (bindings != null) {
                for (int i = 0; i < bindings.Count; i++) {
                    if (!_uniformActive[i]) {
                        continue;
                    }

                    FxUniformBindingSpec b = bindings[i];
                    if (b.TrackName != null && !string.Equals(b.TrackName, trackName, StringComparison.Ordinal)) {
                        continue;
                    }

                    SetUniformOnBlock(mpb, b.PropertyId, b.Kind, _uniformValues[i], _uniformIntValues[i]);
                }
            }

            if (ScriptedDefinition != null) {
                int count = _scriptCtx.Count;
                for (int i = 0; i < count; i++) {
                    string target = _scriptCtx.TrackNames[i];
                    if (target != null && !string.Equals(target, trackName, StringComparison.Ordinal)) {
                        continue;
                    }

                    SetUniformOnBlock(mpb, _scriptCtx.PropIds[i], _scriptCtx.Kinds[i], _scriptCtx.Values[i], _scriptCtx.IntValues[i]);
                }
            }
        }

        private void ApplyUserUniformsToMaterial(Material mat, string trackName) {
            if (mat == null) {
                return;
            }

            var bindings = Blueprint.UniformBindings;
            if (bindings != null) {
                for (int i = 0; i < bindings.Count; i++) {
                    if (!_uniformActive[i]) {
                        continue;
                    }

                    FxUniformBindingSpec b = bindings[i];
                    if (b.TrackName != null && !string.Equals(b.TrackName, trackName, StringComparison.Ordinal)) {
                        continue;
                    }

                    SetUniformOnMaterial(mat, b.PropertyId, b.Kind, _uniformValues[i], _uniformIntValues[i]);
                }
            }

            if (ScriptedDefinition != null) {
                int count = _scriptCtx.Count;
                for (int i = 0; i < count; i++) {
                    string target = _scriptCtx.TrackNames[i];
                    if (target != null && !string.Equals(target, trackName, StringComparison.Ordinal)) {
                        continue;
                    }

                    SetUniformOnMaterial(mat, _scriptCtx.PropIds[i], _scriptCtx.Kinds[i], _scriptCtx.Values[i], _scriptCtx.IntValues[i]);
                }
            }
        }

        private static void SetUniformOnBlock(MaterialPropertyBlock mpb, int propId, byte kind, Vector4 value, int intValue) {
            switch (kind) {
                case FxScriptContext.KindFloat:
                    mpb.SetFloat(propId, value.x);
                    break;
                case FxScriptContext.KindInt:
                    mpb.SetInteger(propId, intValue);
                    break;
                case FxScriptContext.KindColor:
                    mpb.SetColor(propId, new Color(value.x, value.y, value.z, value.w));
                    break;
                default:
                    mpb.SetVector(propId, value);
                    break;
            }
        }

        private static void SetUniformOnMaterial(Material mat, int propId, byte kind, Vector4 value, int intValue) {
            if (!mat.HasProperty(propId)) {
                return;
            }

            switch (kind) {
                case FxScriptContext.KindFloat:
                    mat.SetFloat(propId, value.x);
                    break;
                case FxScriptContext.KindInt:
                    mat.SetInteger(propId, intValue);
                    break;
                case FxScriptContext.KindColor:
                    mat.SetColor(propId, new Color(value.x, value.y, value.z, value.w));
                    break;
                default:
                    mat.SetVector(propId, value);
                    break;
            }
        }

        private float EvaluateChargeAtTime(float elapsedSeconds) {
            float defaultDur = Mathf.Max(0.01f, EffectiveDuration);
            float t = Mathf.Max(0f, elapsedSeconds);
            float charge = 0f;

            var curves = Blueprint.ChannelCurves;
            for (int i = 0; i < curves.Count; i++) {
                FxChannelCurveSpec spec = curves[i];
                if (spec == null || spec.Curve == null || spec.Channel != FxChannelId.Charge || t < spec.StartTime) {
                    continue;
                }

                float dur = spec.Duration > 0.001f ? spec.Duration : defaultDur;
                float u = Mathf.Clamp01((t - spec.StartTime) / dur);
                float val = spec.Curve.Evaluate(u);
                charge = spec.Additive ? (charge + val) : val;
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                ArrayItemImpactSpec impact = ma.Spec.ItemImpact;
                if (ma.IsMuted || impact == null || !impact.Enabled || impact.ChargePerImpact <= 0f || ma.ImpactEvents == null) {
                    continue;
                }

                float riseDur = Mathf.Max(0.005f, impact.ChargeRiseSeconds);
                for (int e = 0; e < ma.ImpactEvents.Length; e++) {
                    float age = t - ma.ImpactEvents[e].TimeSeconds;
                    if (age < 0f) {
                        break;
                    }

                    charge += impact.ChargePerImpact * Mathf.Clamp01(age / riseDur);
                }
            }

            FxChargeDecaySpec decay = Blueprint.ChargeDecay;
            if (decay != null && decay.Enabled && t > decay.DecayStartTime) {
                float du = Mathf.Clamp01((t - decay.DecayStartTime) / Mathf.Max(0.01f, decay.DecayDuration));
                float mul = decay.DecayCurve != null
                    ? Mathf.Clamp01(decay.DecayCurve.Evaluate(du))
                    : (1f - du * du * (3f - 2f * du));
                charge *= mul;
            }

            return Mathf.Clamp01(charge);
        }

        private float IntegrateChargeOverInterval(float startSeconds, float endSeconds, int steps = 16) {
            float a = Mathf.Max(0f, startSeconds);
            float b = Mathf.Max(0f, endSeconds);
            if (b <= a + 1e-6f) {
                return 0f;
            }

            int n = Mathf.Clamp(steps, 1, 64);
            float dt = (b - a) / n;
            float sum = 0f;
            for (int i = 0; i < n; i++) {
                sum += EvaluateChargeAtTime(a + (i + 0.5f) * dt);
            }

            return sum * dt;
        }

        private void EvaluateChannelsAndBloomAtTime(float elapsedSeconds) {
            Vector4 channels = Vector4.zero;
            float defaultDur = Mathf.Max(0.01f, EffectiveDuration);
            float t = Mathf.Max(0f, elapsedSeconds);

            var curves = Blueprint.ChannelCurves;
            for (int i = 0; i < curves.Count; i++) {
                FxChannelCurveSpec spec = curves[i];
                if (spec == null || spec.Curve == null || t < spec.StartTime) {
                    continue;
                }

                float dur = spec.Duration > 0.001f ? spec.Duration : defaultDur;
                float u = Mathf.Clamp01((t - spec.StartTime) / dur);
                float val = spec.Curve.Evaluate(u);
                int idx = (int)spec.Channel;
                if (idx >= 0 && idx < 4) {
                    channels[idx] = spec.Additive ? (channels[idx] + val) : val;
                }
            }

            float impactCharge = 0f;
            float impactBloomBoost = 0f;
            float bloomThreshDrop = 0f;

            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                ArrayItemImpactSpec impact = ma.Spec.ItemImpact;
                if (ma.IsMuted || impact == null || !impact.Enabled || ma.ImpactEvents == null) {
                    continue;
                }

                float riseDur = Mathf.Max(0.005f, impact.ChargeRiseSeconds);
                float bloomDur = Mathf.Max(0.02f, impact.BloomDuration);

                for (int e = 0; e < ma.ImpactEvents.Length; e++) {
                    ArrayItemImpactEvent evt = ma.ImpactEvents[e];
                    float age = t - evt.TimeSeconds;
                    if (age < 0f) {
                        break;
                    }

                    if (impact.ChargePerImpact > 0f) {
                        impactCharge += impact.ChargePerImpact * Mathf.Clamp01(age / riseDur);
                    }

                    if (impact.BloomIntensityBoost > 0f && age < bloomDur) {
                        float inv = 1f - Mathf.Clamp01(age / bloomDur);
                        float env = inv * inv;
                        impactBloomBoost += impact.BloomIntensityBoost * env;
                        channels.z = Mathf.Max(channels.z, env);
                    }
                }
            }

            channels.x += impactCharge;
            FxChargeDecaySpec decay = Blueprint.ChargeDecay;
            if (decay != null && decay.Enabled && t > decay.DecayStartTime) {
                float du = Mathf.Clamp01((t - decay.DecayStartTime) / Mathf.Max(0.01f, decay.DecayDuration));
                float mul = decay.DecayCurve != null
                    ? Mathf.Clamp01(decay.DecayCurve.Evaluate(du))
                    : (1f - du * du * (3f - 2f * du));
                channels.x *= mul;
            }

            channels.x = Mathf.Clamp01(channels.x);
            channels.y = Mathf.Clamp01(channels.y);
            channels.z = Mathf.Clamp01(channels.z);

            CurrentCharge = channels.x;
            CurrentChannels = channels;

            float chargeBloomBoost = channels.x * Blueprint.ChargeBloomIntensityBoost;
            bloomThreshDrop += channels.x * Blueprint.ChargeBloomThresholdDrop;

            float trackBloomBoost = 0f;
            var bloomTracks = Blueprint.BloomTracks;
            for (int i = 0; i < bloomTracks.Count; i++) {
                FxBloomTrackSpec bt = bloomTracks[i];
                if (bt == null || (bt.IntensityBoostCurve == null && bt.ThresholdDropCurve == null) || t < bt.StartTime) {
                    continue;
                }

                float dur = bt.Duration > 0.001f ? bt.Duration : defaultDur;
                float u = Mathf.Clamp01((t - bt.StartTime) / dur);
                float val = bt.IntensityBoostCurve != null ? Mathf.Max(0f, bt.IntensityBoostCurve.Evaluate(u)) : 0f;
                trackBloomBoost += val;
                if (bt.ThresholdDropCurve != null) {
                    bloomThreshDrop = Mathf.Max(bloomThreshDrop, Mathf.Max(0f, bt.ThresholdDropCurve.Evaluate(u)));
                } else if (bt.ThresholdDrop > 0f && val > 1e-4f) {
                    bloomThreshDrop = Mathf.Max(bloomThreshDrop, bt.ThresholdDrop * Mathf.Clamp01(val));
                }
            }

            float cueBloomBoost = 0f;
            var actCues = Blueprint.ActCues;
            for (int i = 0; i < actCues.Count; i++) {
                ActCueSpec cue = actCues[i];
                if (cue == null || (cue.OpticalBloomBoost <= 0f && cue.OpticalBloomThresholdDrop <= 0f)) {
                    continue;
                }

                OpticalPunchSample punch = cue.EvaluateOpticalPunch(t);
                cueBloomBoost += punch.BloomBoost;
                bloomThreshDrop = Mathf.Max(bloomThreshDrop, punch.BloomThresholdDrop);
            }

            CurrentBloomBoost = CompressBloomBoost(trackBloomBoost, cueBloomBoost, chargeBloomBoost, impactBloomBoost);
            CurrentBloomThresholdDrop = ClampBloomThresholdDrop(bloomThreshDrop);
        }

        public Vector3 EvaluateImpactCameraShake(float elapsedSeconds) {
            if (_disposed || _meshArrays.Count == 0) {
                return Vector3.zero;
            }

            Vector3 totalShake = Vector3.zero;
            for (int i = 0; i < _meshArrays.Count; i++) {
                FxCompiledMeshArray ma = _meshArrays[i];
                ArrayItemImpactSpec impact = ma.Spec.ItemImpact;
                if (ma.IsMuted || impact == null || !impact.Enabled ||
                    impact.CameraShakeAmplitude <= 1e-4f || ma.ImpactEvents == null) {
                    continue;
                }

                float win = Mathf.Max(0.02f, impact.CameraShakeDuration);
                for (int e = 0; e < ma.ImpactEvents.Length; e++) {
                    ArrayItemImpactEvent evt = ma.ImpactEvents[e];
                    float age = elapsedSeconds - evt.TimeSeconds;
                    if (age < 0f) {
                        break;
                    }

                    if (age <= win) {
                        float decay = 1f - (age / win);
                        float amp = impact.CameraShakeAmplitude * decay * decay;
                        float phase = evt.ItemIndex * 1.73f;
                        totalShake += new Vector3(
                            Mathf.Sin(age * 95f + phase) * amp,
                            Mathf.Cos(age * 112f + phase * 1.3f) * amp * 0.65f,
                            Mathf.Sin(age * 78f + phase * 0.7f) * amp * 0.5f);
                    }
                }
            }

            return totalShake;
        }

        public void GatherActiveImpactLights(
            System.Collections.Generic.List<(Vector3 worldPos, float range, Color linearColor)> outLights,
            int maxCount) {
            if (outLights == null || maxCount <= 0 || _disposed) {
                return;
            }

            for (int i = 0; i < _meshArrays.Count && outLights.Count < maxCount; i++) {
                Light[] pool = _meshArrays[i].ImpactLightPool;
                if (pool == null) {
                    continue;
                }

                for (int l = 0; l < pool.Length && outLights.Count < maxCount; l++) {
                    Light pt = pool[l];
                    if (pt == null || !pt.enabled || pt.intensity <= 0.01f) {
                        continue;
                    }

                    float rawI = Mathf.Max(0f, pt.intensity);
                    float iBoost = rawI / (1f + rawI * 0.42f);
                    Color linearCol = pt.color.linear * iBoost;
                    linearCol.a = 1f;
                    outLights.Add((pt.transform.position, Mathf.Max(0.5f, pt.range), linearCol));
                }
            }
        }

        public void EvaluateMotionsAtTime(float elapsedSeconds) {
            if (_disposed || _motions.Count == 0) {
                return;
            }

            float defaultDur = EffectiveDuration;
            float scale = Blueprint.Scale;

            for (int i = 0; i < _motions.Count; i++) {
                FxCompiledMotion cm = _motions[i];
                if (cm.Transform == null) {
                    continue;
                }

                MotionSpec spec = cm.Spec;
                Vector3 socketOffset = ResolveSocketLocalPosition(spec.Socket);
                Vector3 pos = socketOffset + MotionSpec.EvaluatePosition(
                    spec.PathKind,
                    spec.StartOffset,
                    spec.Direction,
                    spec.Distance,
                    spec.Radius,
                    spec.ArcHeight,
                    spec.StartAngleDegrees,
                    spec.ArcSpanDegrees,
                    spec.AngularSpeed,
                    spec.LocalRotationEuler,
                    spec.StartTime,
                    spec.Duration,
                    spec.Looping,
                    spec.ProgressCurve,
                    elapsedSeconds,
                    scale,
                    defaultDur,
                    out Vector3 tangent,
                    spec.HelixTurns,
                    spec.SplineWaypoints,
                    spec.SplineClosed,
                    spec.SpinAngleCurve,
                    spec.AngularSpeedCurve);

                cm.Transform.localPosition = pos;
                cm.LastVelocity = MotionSpec.EvaluateVelocity(
                    spec.PathKind,
                    spec.StartOffset,
                    spec.Direction,
                    spec.Distance,
                    spec.Radius,
                    spec.ArcHeight,
                    spec.StartAngleDegrees,
                    spec.ArcSpanDegrees,
                    spec.AngularSpeed,
                    spec.LocalRotationEuler,
                    spec.StartTime,
                    spec.Duration,
                    spec.Looping,
                    spec.ProgressCurve,
                    elapsedSeconds,
                    scale,
                    defaultDur,
                    spec.HelixTurns,
                    spec.SplineWaypoints,
                    spec.SplineClosed,
                    spec.SpinAngleCurve,
                    spec.AngularSpeedCurve);
                if (spec.OrientAlongVelocity && tangent.sqrMagnitude > 1e-6f) {
                    cm.Transform.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
                }
            }
        }

        public void EvaluateNonParticleTracks(float elapsedSeconds, float normalizedTime) {
            if (_disposed) {
                return;
            }

            _lastEvaluatedElapsed = elapsedSeconds;
            _lastEvaluatedNorm = normalizedTime;
            float effectiveProgress = _hasProgressOverride ? _overrideProgress01 : normalizedTime;

            EvaluateChannelsAndBloomAtTime(elapsedSeconds);
            EvaluateUniformBindingsAtTime(elapsedSeconds);
            EvaluateScriptAtTime(elapsedSeconds, effectiveProgress);
            EvaluateMotionsAtTime(elapsedSeconds);
            SyncBoundTargetTransform();
            EvaluateEmittersAtTime(elapsedSeconds, effectiveProgress);

            for (int i = 0; i < _decals.Count; i++) {
                EvaluateDecal(_decals[i], elapsedSeconds);
            }

            for (int i = 0; i < _slashes.Count; i++) {
                EvaluateSlash(_slashes[i], elapsedSeconds);
            }

            for (int i = 0; i < _trails.Count; i++) {
                EvaluateTrail(_trails[i], elapsedSeconds);
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                EvaluateRibbonTrail(_ribbonTrails[i], elapsedSeconds, _stopFadeAlphaMultiplier);
            }

            for (int i = 0; i < _shields.Count; i++) {
                EvaluateShield(_shields[i], elapsedSeconds, effectiveProgress);
            }

            for (int i = 0; i < _beams.Count; i++) {
                EvaluateBeam(_beams[i], elapsedSeconds);
            }

            EvaluateAllMeshes3D(elapsedSeconds);

            for (int i = 0; i < _meshArrays.Count; i++) {
                EvaluateMeshArray(_meshArrays[i], elapsedSeconds);
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                EvaluateBoundMeshShell(_boundMeshShells[i], elapsedSeconds, effectiveProgress);
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                EvaluateOuterShell(_outerShells[i], elapsedSeconds, effectiveProgress);
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                EvaluateGpuField(_gpuFields[i], elapsedSeconds);
            }

            for (int i = 0; i < _lights.Count; i++) {
                EvaluateLight(_lights[i], elapsedSeconds);
            }

            if (PureDefinition != null) {
                _pureEvalState.ElapsedSeconds = elapsedSeconds;
                _pureEvalState.NormalizedTime = effectiveProgress;
                _pureEvalState.Duration = EffectiveDuration;
                _pureEvalState.Scale = Blueprint.Scale * _runtimeScale;
                _pureEvalState.HasPalette = HasPalette;
                _pureEvalState.Palette = _activePalette;
                PureDefinition.EvaluatePure(_pureEvalState);
            }
        }

        private void EvaluateEmittersAtTime(float elapsedSeconds, float effectiveProgress) {
            if (_emitters.Count == 0) {
                return;
            }

            float hdrVariantBoost = Mathf.Lerp(1f, _variantScale, 0.25f);
            float floorSurfaceWorldY = GetFloorSurfaceWorldY();
            float baseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;

            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                if (ce.Renderer == null) {
                    continue;
                }

                if (ce.IsMuted) {
                    ce.Renderer.enabled = false;
                    continue;
                }

                EnsureTrackSharedMaterialBound(
                    ce.Renderer,
                    ce.ResolvedCustomShaderKey,
                    ce.Spec.CustomShaderBlendMode);

                if (ce.ParentMotionIndex < 0 && !ce.IsSubEmitterChild && ce.Spec.Socket != FxTrackSocket.DefaultRoot) {
                    ce.ParticleSystem.transform.localPosition =
                        ResolveSocketLocalPosition(ce.Spec.Socket) + ce.Spec.LocalOffset * Blueprint.Scale;
                }

                bool isMesh3D = IsMesh3DAlign(ce.Spec.AlignMode);
                ce.Renderer.enabled = true;
                if (ce.ParticleSystem != null && Mathf.Abs(ce.Spec.ChargeOrbitBoost) > 1e-4f) {
                    ParticleSystem.VelocityOverLifetimeModule velMod = ce.ParticleSystem.velocityOverLifetime;
                    velMod.enabled = true;
                    velMod.orbitalY = ce.Spec.OrbitVelocityY + CurrentCharge * ce.Spec.ChargeOrbitBoost;
                }

                float chargeHdrMul = Mathf.Max(0.05f, 1f + CurrentCharge * ce.Spec.ChargeHdrBoost);
                float trackHdrMul = ce.Spec.HasExplicitColor ? ce.Spec.ColorHdrMultiplier : ce.Spec.HdrMultiplier;
                float hdrIntensity = baseHdr * trackHdrMul * hdrVariantBoost * chargeHdrMul;

                _sharedMpb.Clear();
                if (HasPalette) {
                    ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, ce.Spec.AlphaScale);
                    if (ce.Spec.HasExplicitColor) {
                        _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, ce.Spec.ExplicitColor);
                    }
                } else {
                    ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, hdrIntensity, ce.Spec.AlphaScale);
                    if (ce.Spec.HasExplicitColor) {
                        _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, ce.Spec.ExplicitColor);
                    }
                }

                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, effectiveProgress);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSoftness, ce.Spec.Softness);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, ce.Spec.DepthFadeDistance);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, ce.Spec.NoiseScale);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, ce.Spec.ScrollSpeed);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropErosion, ce.Spec.ErosionAmount);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, hdrIntensity);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, ce.Spec.FlowStrength);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, ce.Spec.FlowSpeed);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, ce.Spec.DarkCoreContrast);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropAlphaCutoff, ce.Spec.AlphaCutoff);
                _sharedMpb.SetVector(ShaderRecipeRegistry.PropTightUvBounds, ce.TightUvBounds);

                if (ce.CustomShapeTexture != null) {
                    _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, ce.CustomShapeTexture);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, ce.Spec.ShapeAccentStrength);
                }

                ApplySecondaryShapeToBlock(_sharedMpb, ce.CustomShape2Texture, ce.Spec.Shape2AccentStrength);

                if (isMesh3D) {
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, 1.8f);
                    _sharedMpb.SetFloat(ShaderRecipeRegistry.PropCullMode, ce.Spec.TwoSided ? 0.0f : 2.0f);
                }

                ApplyCustomShaderCommonBlock(_sharedMpb, ce.Spec.Name, ce.ResolvedCustomShaderKey, ce.Spec.CustomShaderParams, floorSurfaceWorldY, ce.Spec.ZWriteOverride);
                ce.Renderer.SetPropertyBlock(_sharedMpb);
            }
        }

        public void EvaluateStopFadeTracks(float elapsedSeconds, float fadeAlphaMultiplier) {
            if (_disposed) {
                return;
            }

            _stopFadeAlphaMultiplier = Mathf.Clamp01(fadeAlphaMultiplier);
            float duration = Mathf.Max(0.01f, EffectiveDuration);
            float norm = Blueprint.Meta.IsLooping
                ? Mathf.Repeat(Mathf.Max(0f, elapsedSeconds), duration) / duration
                : Mathf.Clamp01(elapsedSeconds / duration);

            _lastEvaluatedElapsed = elapsedSeconds;
            _lastEvaluatedNorm = norm;
            float effectiveProgress = _hasProgressOverride ? _overrideProgress01 : norm;

            EvaluateChannelsAndBloomAtTime(elapsedSeconds);
            EvaluateUniformBindingsAtTime(elapsedSeconds);
            EvaluateScriptAtTime(elapsedSeconds, effectiveProgress);
            EvaluateMotionsAtTime(elapsedSeconds);
            SyncBoundTargetTransform();
            EvaluateEmittersAtTime(elapsedSeconds, effectiveProgress);

            for (int i = 0; i < _decals.Count; i++) {
                EvaluateDecal(_decals[i], elapsedSeconds);
            }

            for (int i = 0; i < _slashes.Count; i++) {
                EvaluateSlash(_slashes[i], elapsedSeconds);
            }

            for (int i = 0; i < _trails.Count; i++) {
                FadeTrailInPlace(_trails[i], elapsedSeconds, _stopFadeAlphaMultiplier);
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                EvaluateRibbonTrail(_ribbonTrails[i], elapsedSeconds, _stopFadeAlphaMultiplier);
            }

            for (int i = 0; i < _shields.Count; i++) {
                EvaluateShield(_shields[i], elapsedSeconds, effectiveProgress);
            }

            for (int i = 0; i < _beams.Count; i++) {
                EvaluateBeam(_beams[i], elapsedSeconds);
            }

            EvaluateAllMeshes3D(elapsedSeconds);

            for (int i = 0; i < _meshArrays.Count; i++) {
                EvaluateMeshArray(_meshArrays[i], elapsedSeconds);
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                EvaluateBoundMeshShell(_boundMeshShells[i], elapsedSeconds, effectiveProgress);
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                EvaluateOuterShell(_outerShells[i], elapsedSeconds, effectiveProgress);
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                EvaluateGpuField(_gpuFields[i], elapsedSeconds);
            }

            for (int i = 0; i < _lights.Count; i++) {
                EvaluateLight(_lights[i], elapsedSeconds);
            }

            if (PureDefinition != null) {
                _pureEvalState.ElapsedSeconds = elapsedSeconds;
                _pureEvalState.NormalizedTime = effectiveProgress;
                _pureEvalState.Duration = EffectiveDuration;
                _pureEvalState.Scale = Blueprint.Scale * _runtimeScale;
                _pureEvalState.HasPalette = HasPalette;
                _pureEvalState.Palette = _activePalette;
                PureDefinition.EvaluatePure(_pureEvalState);
            }
        }

        private void EvaluateAllMeshes3D(float elapsedSeconds) {
            int count = _meshes3D.Count;
            if (count == 0) {
                return;
            }

            if (_mesh3DEvalOrder != null && _mesh3DEvalOrder.Length == count) {
                for (int k = 0; k < count; k++) {
                    EvaluateMesh3D(_meshes3D[_mesh3DEvalOrder[k]], elapsedSeconds);
                }

                return;
            }

            for (int i = 0; i < count; i++) {
                EvaluateMesh3D(_meshes3D[i], elapsedSeconds);
            }
        }

        public Vector3 SampleTrailLocalPositionAt(int trailIndex, float timeSeconds) {
            if (trailIndex < 0 || trailIndex >= _trails.Count) {
                throw new FxStudioBuildException($"Trail index {trailIndex} is out of range [0, {_trails.Count}).");
            }

            FxCompiledTrail trail = _trails[trailIndex];
            return SampleTrailPointInRootSpace(trail, timeSeconds);
        }

        private static bool IsMesh3DAlign(IsometricAlignMode mode) {
            return mode == IsometricAlignMode.Mesh3D ||
                   mode == IsometricAlignMode.Mesh3DAlignedToVelocity;
        }

        private void ApplyEmitterPalette(FxCompiledEmitter ce) {
            if (ce.ParticleSystem == null) {
                return;
            }

            ParticleSystem.MainModule main = ce.ParticleSystem.main;
            if (ce.Spec.MultiColorGradient != null) {
                var randomGrad = new ParticleSystem.MinMaxGradient(ce.Spec.MultiColorGradient) {
                    mode = ParticleSystemGradientMode.RandomColor
                };
                main.startColor = randomGrad;
            } else {
                bool hasColorGradient = (HasPalette && ce.Spec.UseTemperatureRamp) || ce.Spec.ColorOverLifeGradient != null;
                if (hasColorGradient) {
                    main.startColor = Color.white;
                } else if (ce.Spec.HasExplicitColor) {
                    main.startColor = ce.Spec.ExplicitColor;
                } else if (HasPalette) {
                    main.startColor = _activePalette.GetRoleColor(ce.Spec.ColorRole);
                } else {
                    main.startColor = Color.white;
                }
            }

            if (HasPalette && ce.Spec.UseTemperatureRamp && ce.Spec.ColorOverLifeGradient == null) {
                if (!_hasCachedTempRamp ||
                    _cachedTempRampGradient == null ||
                    _cachedTempRampCore != _activePalette.CoreHot ||
                    _cachedTempRampMid != _activePalette.MidBody ||
                    _cachedTempRampEdge != _activePalette.EdgeShadow) {
                    _cachedTempRampCore = _activePalette.CoreHot;
                    _cachedTempRampMid = _activePalette.MidBody;
                    _cachedTempRampEdge = _activePalette.EdgeShadow;
                    _cachedTempRampGradient = BuildPaletteThreeStopGradient(in _activePalette);
                    _hasCachedTempRamp = true;
                }

                ParticleSystem.ColorOverLifetimeModule col = ce.ParticleSystem.colorOverLifetime;
                col.enabled = true;
                col.color = _cachedTempRampGradient;
            }
        }

        private static Gradient BuildPaletteThreeStopGradient(in FxPalette palette) {
            var grad = new Gradient();
            grad.SetKeys(
                new[] {
                    new GradientColorKey(palette.CoreHot, 0.0f),
                    new GradientColorKey(palette.MidBody, 0.45f),
                    new GradientColorKey(palette.EdgeShadow, 1.0f)
                },
                new[] {
                    new GradientAlphaKey(0.0f, 0.0f),
                    new GradientAlphaKey(1.0f, 0.12f),
                    new GradientAlphaKey(1.0f, 0.72f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            return grad;
        }

        private void EvaluateDecal(FxCompiledDecal decal, float elapsedSeconds) {
            if (decal.Renderer == null) {
                return;
            }

            if (decal.IsMuted) {
                decal.Renderer.enabled = false;
                return;
            }

            GroundDecalSpec spec = decal.Spec;
            EnsureTrackSharedMaterialBound(
                decal.Renderer,
                decal.ResolvedCustomShaderKey,
                spec.CustomShaderBlendMode);

            DecalShape shape = spec.Shape;
            float effectiveDur = _durationOverride > 0f ? _durationOverride : spec.Duration;
            float safeDur = Mathf.Max(0.01f, effectiveDur);
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalDur = safeDur + aftermathDur;
            float localTime = elapsedSeconds - spec.StartTime;

            bool withinTime = spec.Looping || (localTime >= 0f && localTime <= totalDur);
            bool active = !_isEmittingStopped
                ? withinTime
                : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);

            decal.Renderer.enabled = active;
            if (!active) {
                return;
            }

            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            float progressVal;
            float sinkOffsetY = 0f;

            if (!spec.Looping && aftermathDur > 0f && localTime > safeDur) {
                float aftermathU = Mathf.Clamp01((localTime - safeDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = ComputeAftermathFadeAlpha(spec.AlphaCurve, aftermathU);
                progressVal = _hasProgressOverride
                    ? _overrideProgress01
                    : (spec.ProgressCurve != null ? spec.ProgressCurve.Evaluate(1f) : 1f);
                if (spec.AftermathSinkIntoGround) {
                    sinkOffsetY = -0.18f * Blueprint.Scale * (aftermathU * aftermathU);
                }
            } else {
                norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), safeDur) / safeDur
                    : Mathf.Clamp01(localTime / safeDur);

                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
                progressVal = _hasProgressOverride
                    ? _overrideProgress01
                    : (spec.ProgressCurve != null ? spec.ProgressCurve.Evaluate(norm) : norm);
            }

            float chargeScaleMul = Mathf.Max(MinAxisScale, 1f + CurrentCharge * spec.ChargeScaleBoost);
            float worldScale = Blueprint.Scale * scaleCurveVal * chargeScaleMul;
            float dimX;
            float dimZ;
            if (_hasDimensionsOverride) {
                if (shape == DecalShape.LineStrip || shape == DecalShape.FilledDisc) {
                    dimX = _overrideWidth * worldScale;
                    dimZ = _overrideLength * worldScale;
                } else if (shape == DecalShape.CircleRing) {
                    float ringSize = _overrideWidth * worldScale;
                    dimX = ringSize;
                    dimZ = ringSize;
                } else {
                    float squareSize = Mathf.Max(_overrideWidth, _overrideLength) * worldScale;
                    dimX = squareSize;
                    dimZ = squareSize;
                }
            } else if (shape == DecalShape.LineStrip) {
                dimX = spec.Radius * 2f * worldScale;
                dimZ = spec.Length * worldScale;
            } else {
                float diameter = spec.Radius * 2f * worldScale;
                dimX = diameter;
                dimZ = diameter;
            }

            const float projDepth = 1f;

            if (decal.ParentMotionIndex < 0) {
                bool tilted = Mathf.Abs(spec.LocalRotationEuler.x) > 1e-3f || Mathf.Abs(spec.LocalRotationEuler.z) > 1e-3f;
                Vector3 socketOffset = ResolveSocketLocalPosition(spec.Socket);
                float floorLocalY = _floorCollisionPlane != null
                    ? _floorCollisionPlane.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias
                    : 0f;
                float baseY = spec.SnapToFloor && !tilted ? floorLocalY : socketOffset.y;
                float yPos = baseY + spec.LocalOffset.y * Blueprint.Scale + (tilted ? 0f : spec.ElevationBias) + sinkOffsetY;
                decal.Transform.localPosition = new Vector3(
                    socketOffset.x + spec.LocalOffset.x * Blueprint.Scale,
                    yPos,
                    socketOffset.z + spec.LocalOffset.z * Blueprint.Scale);
            }

            decal.Transform.localScale = new Vector3(
                Mathf.Max(MinAxisScale, dimX),
                projDepth,
                Mathf.Max(MinAxisScale, dimZ));
            Quaternion baseDecalRot = Quaternion.Euler(spec.LocalRotationEuler);
            float decalSpinAngleDeg = spec.SpinDegPerSec * elapsedSeconds;
            if (Mathf.Abs(spec.ChargeSpinBoost) > 1e-4f) {
                decalSpinAngleDeg += spec.ChargeSpinBoost * IntegrateChargeOverInterval(0f, elapsedSeconds);
            }

            decal.Transform.localRotation = Mathf.Abs(decalSpinAngleDeg) > 1e-5f
                ? baseDecalRot * Quaternion.Euler(0f, decalSpinAngleDeg, 0f)
                : baseDecalRot;

            float effectiveConeDeg = _hasArcAngleOverride ? _overrideConeAngleDeg : spec.ConeAngleDegrees;
            float finalAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            float floorSurfaceWorldY = GetFloorSurfaceWorldY();
            float decalChargeHdr = Mathf.Max(0.05f, 1f + CurrentCharge * spec.ChargeHdrBoost);
            float decalBaseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float decalTrackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float decalHdrIntensity = decalBaseHdr * decalTrackHdrMul * decalChargeHdr;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                } else if (spec.ColorRole != PaletteColorRole.GroundTint) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, _activePalette.GetRoleColor(spec.ColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, decalHdrIntensity, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, progressVal);
            _sharedMpb.SetVector(
                ShaderRecipeRegistry.PropDimensions,
                new Vector4(dimX, dimZ, dimX / Mathf.Max(0.01f, dimZ), 0f));
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeType, (float)shape);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropWipeMode, (float)spec.WipeMode);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropRingRadius, 0.90f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropRingThickness, spec.RingThickness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropConeAngle, effectiveConeDeg * 0.5f * Mathf.Deg2Rad);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSoftness, spec.Softness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, spec.NoiseScale);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropAlphaCutoff, spec.AlphaCutoff);
            _sharedMpb.SetVector(ShaderRecipeRegistry.PropTightUvBounds, decal.TightUvBounds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)spec.UvWrapMode);
            Vector2 uvTiling = spec.UvTiling.sqrMagnitude > 1e-6f ? spec.UvTiling : Vector2.one;
            _sharedMpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(uvTiling.x, uvTiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, spec.UvSwirlOrWarp);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, decalHdrIntensity);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropCullMode, 0f);

            if (decal.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, decal.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, decal.CustomShape2Texture, spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, spec.Name, decal.ResolvedCustomShaderKey, spec.CustomShaderParams, floorSurfaceWorldY, spec.ZWriteOverride);
            decal.Renderer.SetPropertyBlock(_sharedMpb);
        }

        private void EvaluateSlash(FxCompiledSlash slash, float elapsedSeconds) {
            if (slash.Renderer == null) {
                return;
            }

            if (slash.IsMuted) {
                slash.Renderer.enabled = false;
                return;
            }

            EnsureTrackSharedMaterialBound(
                slash.Renderer,
                slash.ResolvedCustomShaderKey,
                slash.Spec.CustomShaderBlendMode);

            float localTime = elapsedSeconds - slash.Spec.StartTime;
            bool active = !_isEmittingStopped
                ? (localTime >= 0f && localTime <= slash.Spec.Duration)
                : (_stopFadeAlphaMultiplier > 1e-4f && localTime >= 0f && localTime <= slash.Spec.Duration);

            slash.Renderer.enabled = active;
            if (!active) {
                return;
            }

            float norm = Mathf.Clamp01(localTime / Mathf.Max(0.01f, slash.Spec.Duration));
            float sweepEnd = slash.Spec.SweepProgressCurve != null
                ? Mathf.Clamp01(slash.Spec.SweepProgressCurve.Evaluate(norm))
                : norm;
            float trailSpan = Mathf.Clamp(slash.Spec.SweepTrailWidth, 0.05f, 0.95f);
            float sweepStart = Mathf.Clamp01(sweepEnd - trailSpan);
            float alphaCurve = slash.Spec.AlphaCurve != null ? slash.Spec.AlphaCurve.Evaluate(norm) : 1f;
            float scaleCurve = slash.Spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, slash.Spec.ScaleCurve.Evaluate(norm)) : 1f;

            if (slash.ParentMotionIndex < 0 && slash.Spec.Socket != FxTrackSocket.DefaultRoot) {
                slash.Transform.localPosition = ResolveSocketLocalPosition(slash.Spec.Socket) + new Vector3(
                    slash.Spec.LocalOffset.x * Blueprint.Scale,
                    (slash.Spec.HeightOffset + slash.Spec.LocalOffset.y) * Blueprint.Scale,
                    slash.Spec.LocalOffset.z * Blueprint.Scale);
            }

            slash.Transform.localScale = Vector3.one * (Blueprint.Scale * scaleCurve);

            Quaternion baseRot = Quaternion.Euler(
                slash.Spec.TiltAngleDegrees,
                slash.Spec.YawDegrees,
                slash.Spec.RollDegrees);
            float rx = slash.Spec.RotationCurveX != null ? slash.Spec.RotationCurveX.Evaluate(norm) : 0f;
            float ry = slash.Spec.RotationCurveY != null ? slash.Spec.RotationCurveY.Evaluate(norm) : 0f;
            float rz = slash.Spec.RotationCurveZ != null ? slash.Spec.RotationCurveZ.Evaluate(norm) : 0f;
            float slashDuration = Mathf.Max(0.01f, slash.Spec.Duration);
            float spinY = (slash.Spec.SpinAngleCurveY != null ? slash.Spec.SpinAngleCurveY.Evaluate(norm) : 0f) +
                          (slash.Spec.AngularSpeedCurveY != null
                              ? MotionSpec.IntegrateCurveNormalized(slash.Spec.AngularSpeedCurveY, norm) * slashDuration
                              : 0f);
            Vector3 dynamicEuler = new Vector3(rx, ry + spinY, rz) + slash.Spec.AngularVelocityEuler * Mathf.Max(0f, localTime);
            slash.Transform.localRotation = dynamicEuler.sqrMagnitude > 1e-8f
                ? baseRot * Quaternion.Euler(dynamicEuler)
                : baseRot;

            float slashAlpha = slash.Spec.Alpha * alphaCurve * _stopFadeAlphaMultiplier;
            float slashBaseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float slashTrackHdrMul = slash.Spec.HasExplicitColor ? slash.Spec.ColorHdrMultiplier : slash.Spec.HdrMultiplier;
            float slashHdrIntensity = slashBaseHdr * slashTrackHdrMul;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, slashAlpha);
                if (slash.Spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, slash.Spec.ExplicitColor);
                } else if (slash.Spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(slash.Spec.ColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, slashHdrIntensity, slashAlpha);
                if (slash.Spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, slash.Spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, slash.Spec.ScrollSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropErosion, slash.Spec.ErosionAmount);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, slash.Spec.SweepSoftness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, slash.Spec.FlowStrength);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, slash.Spec.FlowSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, slash.Spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, slashHdrIntensity);

            if (slash.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, slash.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, slash.Spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, slash.CustomShape2Texture, slash.Spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, slash.Spec.Name, slash.ResolvedCustomShaderKey, slash.Spec.CustomShaderParams, GetFloorSurfaceWorldY(), slash.Spec.ZWriteOverride);
            slash.Renderer.SetPropertyBlock(_sharedMpb);
        }

        private void EvaluateTrail(FxCompiledTrail trail, float elapsedSeconds) {
            TrailRenderer tr = trail.TrailRenderer;
            if (tr == null) {
                return;
            }

            if (trail.IsMuted) {
                tr.enabled = false;
                tr.Clear();
                return;
            }

            EnsureTrackSharedMaterialBound(
                tr,
                trail.ResolvedCustomShaderKey,
                trail.Spec.CustomShaderBlendMode);

            TrailSpec spec = trail.Spec;
            int samples = Mathf.Clamp(spec.DeterministicSampleCount, 4, 48);
            float trailWindow = Mathf.Max(0.02f, spec.TrailTime);

            float tTail;
            float tHead;
            if (spec.HasWindow && !Blueprint.Meta.IsLooping) {
                float winStart = spec.StartTime;
                float winEnd = spec.StartTime + Mathf.Max(0.02f, spec.Duration);
                if (elapsedSeconds < winStart || elapsedSeconds > winEnd + trailWindow) {
                    tr.enabled = false;
                    tr.Clear();
                    return;
                }

                tHead = Mathf.Min(elapsedSeconds, winEnd);
                tTail = Mathf.Max(winStart, elapsedSeconds - trailWindow);
                if (tHead - tTail <= 1e-4f) {
                    tr.enabled = false;
                    tr.Clear();
                    return;
                }
            } else {
                bool loopOrbit = Blueprint.Meta.IsLooping &&
                                 (spec.MotionKind == TrailMotionKind.Orbit || trail.ParentMotionIndex >= 0);
                tHead = elapsedSeconds;
                tTail = loopOrbit ? (elapsedSeconds - trailWindow) : Mathf.Max(0f, elapsedSeconds - trailWindow);
            }

            tr.enabled = true;
            tr.Clear();
            Vector3 latestRootLocalPos = Vector3.zero;
            for (int i = 0; i < samples; i++) {
                float frac = i / (float)(samples - 1);
                float sampleT = Mathf.Lerp(tTail, tHead, frac);
                latestRootLocalPos = SampleTrailPointInRootSpace(trail, sampleT);
                tr.AddPosition(RootTransform.TransformPoint(latestRootLocalPos));
            }

            if (trail.ParentMotionIndex < 0) {
                trail.Transform.localPosition = latestRootLocalPos;
            } else {
                trail.Transform.localPosition = spec.LocalOffset * Blueprint.Scale;
            }

            ApplyTrailMpb(tr, trail, elapsedSeconds, _stopFadeAlphaMultiplier);
        }

        private void FadeTrailInPlace(FxCompiledTrail trail, float elapsedSeconds, float fadeMultiplier) {
            TrailRenderer tr = trail.TrailRenderer;
            if (tr == null || !tr.enabled) {
                return;
            }

            if (trail.IsMuted || fadeMultiplier <= 1e-4f) {
                tr.Clear();
                tr.enabled = false;
                return;
            }

            EnsureTrackSharedMaterialBound(
                tr,
                trail.ResolvedCustomShaderKey,
                trail.Spec.CustomShaderBlendMode);
            ApplyTrailMpb(tr, trail, elapsedSeconds, fadeMultiplier);
        }

        private void ApplyTrailMpb(
            TrailRenderer tr,
            FxCompiledTrail trail,
            float elapsedSeconds,
            float fadeMultiplier) {
            TrailSpec spec = trail.Spec;
            float trailAlpha = spec.Alpha * fadeMultiplier;
            float trailBaseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float trailTrackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float trailHdrIntensity = trailBaseHdr * trailTrackHdrMul;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, trailAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                } else if (spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(spec.ColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, trailHdrIntensity, trailAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, 0f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, 1f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, 0.12f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, spec.FlowStrength);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, spec.FlowSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, trailHdrIntensity);

            if (trail.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, trail.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, trail.CustomShape2Texture, spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, spec.Name, trail.ResolvedCustomShaderKey, spec.CustomShaderParams, GetFloorSurfaceWorldY(), spec.ZWriteOverride);
            tr.SetPropertyBlock(_sharedMpb);
        }

        private Vector3 SampleTrailPointInRootSpace(FxCompiledTrail trail, float t) {
            if (trail.ParentMotionIndex >= 0 && trail.ParentMotionIndex < _motions.Count) {
                MotionSpec ms = _motions[trail.ParentMotionIndex].Spec;
                Vector3 motionSocketOffset = ResolveSocketLocalPosition(ms.Socket);
                Vector3 mPos = motionSocketOffset + MotionSpec.EvaluatePosition(
                    ms.PathKind,
                    ms.StartOffset,
                    ms.Direction,
                    ms.Distance,
                    ms.Radius,
                    ms.ArcHeight,
                    ms.StartAngleDegrees,
                    ms.ArcSpanDegrees,
                    ms.AngularSpeed,
                    ms.LocalRotationEuler,
                    ms.StartTime,
                    ms.Duration,
                    ms.Looping,
                    ms.ProgressCurve,
                    t,
                    Blueprint.Scale,
                    EffectiveDuration,
                    out Vector3 tangent,
                    ms.HelixTurns,
                    ms.SplineWaypoints,
                    ms.SplineClosed,
                    ms.SpinAngleCurve,
                    ms.AngularSpeedCurve);

                if (trail.Spec.LocalOffset.sqrMagnitude > 1e-8f) {
                    Quaternion mRot = ms.OrientAlongVelocity && tangent.sqrMagnitude > 1e-6f
                        ? Quaternion.LookRotation(tangent, Vector3.up)
                        : Quaternion.identity;
                    mPos += mRot * (trail.Spec.LocalOffset * Blueprint.Scale);
                }

                return mPos;
            }

            return ResolveSocketLocalPosition(trail.Spec.Socket) + SampleTrailMotion(trail.Spec, t);
        }

        private Vector3 SampleTrailMotion(TrailSpec spec, float t) {
            float scale = Blueprint.Scale;
            float radius = spec.MotionRadius * scale;
            float y = spec.HeightOffset * scale;
            float winStart = spec.HasWindow ? spec.StartTime : 0f;
            float winDur = spec.HasWindow ? Mathf.Max(0.01f, spec.Duration) : Mathf.Max(0.01f, EffectiveDuration);
            Quaternion tiltRot = spec.LocalRotationEuler.sqrMagnitude > 1e-6f
                ? Quaternion.Euler(spec.LocalRotationEuler)
                : Quaternion.identity;

            switch (spec.MotionKind) {
                case TrailMotionKind.Orbit: {
                    float angle = t * spec.MotionSpeed;
                    Vector3 rel = tiltRot * new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    return new Vector3(rel.x, y + rel.y, rel.z);
                }
                case TrailMotionKind.SpiralUp: {
                    float angle = t * spec.MotionSpeed;
                    float progress = Mathf.Clamp01((t - winStart) / winDur);
                    return new Vector3(
                        Mathf.Cos(angle) * radius * (1f - progress * 0.4f),
                        y + progress * 1.4f * scale,
                        Mathf.Sin(angle) * radius * (1f - progress * 0.4f));
                }
                case TrailMotionKind.ArcSweep: {
                    float progress = Mathf.Clamp01((t - winStart) / winDur);
                    float halfArc = spec.ArcSpanDegrees * 0.5f;
                    float deg = Mathf.Lerp(-halfArc, halfArc, progress);
                    float rad = deg * Mathf.Deg2Rad;
                    Vector3 rel = tiltRot * new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
                    return new Vector3(rel.x, y + rel.y, rel.z);
                }
                case TrailMotionKind.ForwardRay: {
                    float progress = Mathf.Clamp01((t - winStart) / winDur);
                    return new Vector3(0f, y, progress * spec.ForwardDistance * scale);
                }
                default:
                    throw new FxStudioBuildException($"Unsupported TrailMotionKind '{spec.MotionKind}'.");
            }
        }

        private void EvaluateShield(FxCompiledShield shield, float elapsedSeconds, float normalizedTime) {
            if (shield.Renderer == null) {
                return;
            }

            if (shield.IsMuted || (_isEmittingStopped && shield.Spec.HideOnStopEmitting)) {
                shield.Renderer.enabled = false;
                shield.LastEvaluatedActive = false;
                return;
            }

            EnsureTrackSharedMaterialBound(
                shield.Renderer,
                shield.ResolvedCustomShaderKey,
                shield.Spec.CustomShaderBlendMode);

            bool hasWindow = shield.Spec.Duration > 0f;
            float localTime = hasWindow ? (elapsedSeconds - shield.Spec.StartTime) : elapsedSeconds;
            float trackDur = hasWindow ? Mathf.Max(0.01f, shield.Spec.Duration) : EffectiveDuration;
            bool inWindow = !hasWindow || Blueprint.Meta.IsLooping || (localTime >= 0f && localTime <= trackDur);
            bool active = !_isEmittingStopped ? inWindow : (_stopFadeAlphaMultiplier > 1e-4f && inWindow);
            shield.Renderer.enabled = active;
            shield.LastEvaluatedActive = active;
            if (!active) {
                return;
            }

            float progress = hasWindow
                ? (Blueprint.Meta.IsLooping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                    : Mathf.Clamp01(localTime / trackDur))
                : normalizedTime;

            float scaleCurve = shield.Spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, shield.Spec.ScaleCurve.Evaluate(progress)) : 1f;
            float alphaCurve = shield.Spec.AlphaCurve != null ? shield.Spec.AlphaCurve.Evaluate(progress) : 1f;
            float finalAlpha = shield.Spec.Alpha * alphaCurve * _stopFadeAlphaMultiplier;

            if (shield.ParentMotionIndex < 0 && shield.Spec.Socket != FxTrackSocket.DefaultRoot) {
                shield.Transform.localPosition = ResolveSocketLocalPosition(shield.Spec.Socket) + shield.Spec.LocalOffset * Blueprint.Scale;
            }

            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float diameter = Mathf.Max(MinAxisScale, shield.Spec.Radius * 2f * Blueprint.Scale * scaleCurve * sizeVariantMul);
            shield.Transform.localScale = new Vector3(diameter, diameter, diameter);

            shield.LastEvaluatedAlpha = finalAlpha;
            shield.LastEvaluatedScale = scaleCurve;
            shield.LastEvaluatedLocalTime = localTime;
            shield.LastEvaluatedDuration = trackDur;

            float floorSurfaceWorldY = GetFloorSurfaceWorldY();
            float shieldBaseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float shieldTrackHdrMul = shield.Spec.HasExplicitColor ? shield.Spec.ColorHdrMultiplier : shield.Spec.HdrMultiplier;
            float shieldHdrIntensity = shieldBaseHdr * shieldTrackHdrMul * Mathf.Lerp(1f, _variantScale, 0.25f);

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, finalAlpha);
                if (shield.Spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, shield.Spec.ExplicitColor);
                } else if (shield.Spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(shield.Spec.ColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, shieldHdrIntensity, finalAlpha);
                if (shield.Spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, shield.Spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, progress);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, shield.Spec.FresnelPower);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, shield.Spec.PulseSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, shield.Spec.ContactRimWidth);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropCullMode, 2f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)shield.Spec.UvWrapMode);
            _sharedMpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(shield.Spec.UvTiling.x, shield.Spec.UvTiling.y, shield.Spec.UvScrollSpeed.x, shield.Spec.UvScrollSpeed.y));
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, shield.Spec.UvSwirlOrWarp);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, shieldHdrIntensity);

            if (shield.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, shield.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, shield.Spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, shield.CustomShape2Texture, shield.Spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, shield.Spec.Name, shield.ResolvedCustomShaderKey, shield.Spec.CustomShaderParams, floorSurfaceWorldY, shield.Spec.ZWriteOverride);
            shield.Renderer.SetPropertyBlock(_sharedMpb);
        }

        private void EvaluateBeam(FxCompiledBeam beam, float elapsedSeconds) {
            if (beam.Renderer == null || beam.Mesh == null || beam.Buffer == null) {
                return;
            }

            if (beam.IsMuted) {
                beam.Renderer.enabled = false;
                return;
            }

            EnsureTrackSharedMaterialBound(
                beam.Renderer,
                beam.ResolvedCustomShaderKey,
                beam.Spec.CustomShaderBlendMode);

            BeamSpec spec = beam.Spec;
            float localTime = elapsedSeconds - spec.StartTime;
            bool withinTime = spec.Looping || (localTime >= 0f && localTime <= spec.Duration);
            bool active = !_isEmittingStopped
                ? withinTime
                : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);

            beam.Renderer.enabled = active;
            if (!active) {
                return;
            }

            float trackDur = Mathf.Max(0.01f, spec.Duration);
            float norm = spec.Looping
                ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                : Mathf.Clamp01(localTime / trackDur);

            Vector3 localA;
            Vector3 localB;
            Transform beamParent = beam.Transform.parent;
            if (beam.HasEndpointOverride && beamParent != null) {
                localA = beamParent.InverseTransformPoint(beam.OverrideWorldStart);
                localB = beamParent.InverseTransformPoint(beam.OverrideWorldEnd);
            } else {
                Vector3 defaultSocketOffset = beam.ParentMotionIndex < 0 ? ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
                localA = beam.HasAttachedStart
                    ? ResolveAttachedBeamEndpointLocal(beam.StartMotionIndex, beam.StartSocket, beam.ParentMotionIndex, beamParent)
                    : (defaultSocketOffset + spec.StartPoint * Blueprint.Scale);
                localB = beam.HasAttachedEnd
                    ? ResolveAttachedBeamEndpointLocal(beam.EndMotionIndex, beam.EndSocket, beam.ParentMotionIndex, beamParent)
                    : (defaultSocketOffset + spec.EndPoint * Blueprint.Scale);
            }

            uint flickerStep = spec.FlickerHz > 0.01f
                ? (uint)Mathf.FloorToInt(Mathf.Max(0f, elapsedSeconds) * spec.FlickerHz)
                : 0u;
            uint stepSeed = FxRng.ForkSeed(_currentSeed, beam.TrackSalt ^ (flickerStep * 0x9E3779B9u));

            FxBeamMeshGenerator.GenerateIntoMesh(
                beam.Mesh,
                beam.Buffer,
                localA,
                localB,
                spec.JitterRadius,
                spec.Jaggedness,
                spec.ArcHeight,
                spec.PinEnds,
                spec.RadiusEnvelopeCurve,
                spec.StartWidth,
                spec.EndWidth,
                spec.WidthCurve,
                spec.BranchLengthRatio,
                spec.BranchRadiusScale,
                Blueprint.Scale,
                stepSeed,
                uploadTopology: false,
                useCubicBezier: spec.UseCubicBezier,
                bezierControlA: spec.BezierControlA,
                bezierControlB: spec.BezierControlB,
                waveSineAmp: spec.WaveSineAmp,
                waveSineFreq: spec.WaveSineFreq,
                waveSineSpeed: spec.WaveSineSpeed,
                elapsedSeconds: elapsedSeconds);

            float alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
            float sweepEnd = spec.SweepProgressCurve != null ? Mathf.Clamp01(spec.SweepProgressCurve.Evaluate(norm)) : 1f;
            float sweepStart = spec.TailProgressCurve != null ? Mathf.Clamp01(spec.TailProgressCurve.Evaluate(norm)) : 0f;

            float beamAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            float beamBaseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float beamTrackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float beamHdrIntensity = beamBaseHdr * beamTrackHdrMul;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, beamAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                } else if (spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(spec.ColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, beamHdrIntensity, beamAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, spec.ScrollSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, spec.NoiseScale);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropErosion, spec.ErosionAmount);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, spec.SweepSoftness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, beamHdrIntensity);

            if (beam.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, beam.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, beam.CustomShape2Texture, spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, spec.Name, beam.ResolvedCustomShaderKey, spec.CustomShaderParams, GetFloorSurfaceWorldY(), spec.ZWriteOverride);
            beam.Renderer.SetPropertyBlock(_sharedMpb);
        }

        private Vector3 ResolveAttachedBeamEndpointLocal(
            int motionIndex,
            FxTrackSocket socket,
            int parentMotionIndex,
            Transform beamParent) {
            if (motionIndex >= 0 && motionIndex < _motions.Count && _motions[motionIndex].Transform != null) {
                Transform target = _motions[motionIndex].Transform;
                return beamParent != null
                    ? beamParent.InverseTransformPoint(target.position)
                    : target.localPosition;
            }

            Vector3 rootLocal = ResolveSocketLocalPosition(socket);
            if (parentMotionIndex >= 0 && beamParent != null) {
                return beamParent.InverseTransformPoint(RootTransform.TransformPoint(rootLocal));
            }

            return rootLocal;
        }

        private void EvaluateMesh3D(FxCompiledMesh3D mesh3D, float elapsedSeconds) {
            if (mesh3D.Renderer == null || mesh3D.Transform == null) {
                return;
            }

            Mesh3DSpec spec = mesh3D.Spec;
            EnsureTrackSharedMaterialBound(
                mesh3D.Renderer,
                mesh3D.ResolvedCustomShaderKey,
                spec.CustomShaderBlendMode);

            float trackDur = Mathf.Max(0.01f, spec.Duration);
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalDur = trackDur + aftermathDur;
            float localTime = elapsedSeconds - spec.StartTime;
            bool withinTime = spec.Looping || (localTime >= 0f && localTime <= totalDur);
            bool visible = !mesh3D.IsMuted &&
                           !(_isEmittingStopped && spec.HideOnStopEmitting) &&
                           (!_isEmittingStopped
                               ? withinTime
                               : (_stopFadeAlphaMultiplier > 1e-4f && withinTime));

            mesh3D.Renderer.enabled = visible;
            mesh3D.LastEvaluatedActive = visible;
            if (!visible && !mesh3D.HasMeshChildren) {
                return;
            }

            bool isChildMesh = mesh3D.ParentMeshIndex >= 0;
            float evalLocalTime = visible ? localTime : Mathf.Clamp(localTime, 0f, totalDur);
            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            float sinkOffsetY = 0f;

            if (!spec.Looping && aftermathDur > 0f && evalLocalTime > trackDur) {
                float aftermathU = Mathf.Clamp01((evalLocalTime - trackDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = ComputeAftermathFadeAlpha(spec.AlphaCurve, aftermathU);
                if (spec.AftermathSinkIntoGround) {
                    float sinkScale = isChildMesh ? 1f : Blueprint.Scale;
                    float sinkDepth = Mathf.Max(0.5f, spec.BaseScale3D.y) * sinkScale * 1.15f;
                    sinkOffsetY = -sinkDepth * (aftermathU * aftermathU);
                }
            } else {
                norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, evalLocalTime), trackDur) / trackDur
                    : Mathf.Clamp01(evalLocalTime / trackDur);
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
            }

            float sx = spec.ScaleCurveX != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveX.Evaluate(norm)) : 1f;
            float sy = spec.ScaleCurveY != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveY.Evaluate(norm)) : 1f;
            float sz = spec.ScaleCurveZ != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveZ.Evaluate(norm)) : 1f;
            var curveScale3D = new Vector3(sx, sy, sz);

            float rx = spec.RotationCurveX != null ? spec.RotationCurveX.Evaluate(norm) : 0f;
            float ry = spec.RotationCurveY != null ? spec.RotationCurveY.Evaluate(norm) : 0f;
            float rz = spec.RotationCurveZ != null ? spec.RotationCurveZ.Evaluate(norm) : 0f;
            var curveRotEuler = new Vector3(rx, ry, rz);

            float spinVariantMul = Mathf.Lerp(1f, _variantScale, 0.55f);
            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float chargeScaleMul = Mathf.Max(MinAxisScale, 1f + CurrentCharge * spec.ChargeScaleBoost);
            float inheritedScaleFactor = isChildMesh ? 1f : (Blueprint.Scale * sizeVariantMul);
            float offsetScaleFactor = isChildMesh ? 1f : Blueprint.Scale;

            Vector3 baseScaleForPivot = spec.BaseScale3D * inheritedScaleFactor;
            Vector3 finalScale = Vector3.Scale(spec.BaseScale3D, curveScale3D) * (inheritedScaleFactor * scaleCurveVal * chargeScaleMul);
            finalScale.x = Mathf.Max(MinAxisScale, finalScale.x);
            finalScale.y = Mathf.Max(MinAxisScale, finalScale.y);
            finalScale.z = Mathf.Max(MinAxisScale, finalScale.z);

            float spinLocalTime = Mathf.Max(0f, evalLocalTime);
            float spinY = (spec.SpinAngleCurveY != null ? spec.SpinAngleCurveY.Evaluate(norm) : 0f) +
                          (spec.AngularSpeedCurveY != null
                              ? MotionSpec.IntegrateCurveNormalized(spec.AngularSpeedCurveY, norm) * trackDur
                              : 0f);
            Vector3 finalEuler = spec.LocalRotationEuler +
                                 new Vector3(curveRotEuler.x, curveRotEuler.y + spinY, curveRotEuler.z) +
                                 spec.AngularVelocityEuler * (spinLocalTime * spinVariantMul);
            if (Mathf.Abs(spec.ChargeSpinBoost) > 1e-4f) {
                float chargeIntegral = IntegrateChargeOverInterval(spec.StartTime, spec.StartTime + spinLocalTime);
                if (spec.Billboard) {
                    finalEuler.z += spec.ChargeSpinBoost * chargeIntegral;
                } else {
                    finalEuler.y += spec.ChargeSpinBoost * chargeIntegral;
                }
            }

            Quaternion finalRot = spec.Billboard ? Quaternion.identity : Quaternion.Euler(finalEuler);

            Vector3 socketOffset = (!isChildMesh && mesh3D.ParentMotionIndex < 0)
                ? ResolveSocketLocalPosition(spec.Socket)
                : Vector3.zero;
            Vector3 anchorPos = socketOffset + spec.LocalOffset * offsetScaleFactor + new Vector3(0f, sinkOffsetY, 0f);
            if (spec.PivotOffset.sqrMagnitude > 1e-8f) {
                Quaternion baseRot = spec.Billboard ? Quaternion.identity : Quaternion.Euler(spec.LocalRotationEuler);
                Vector3 pivotLocal = anchorPos + baseRot * Vector3.Scale(spec.PivotOffset, baseScaleForPivot);
                mesh3D.Transform.localPosition = pivotLocal + finalRot * Vector3.Scale(-spec.PivotOffset, finalScale);
            } else {
                mesh3D.Transform.localPosition = anchorPos;
            }

            mesh3D.Transform.localRotation = finalRot;
            mesh3D.Transform.localScale = finalScale;

            if (!visible) {
                return;
            }

            float finalAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            mesh3D.LastEvaluatedAlpha = finalAlpha;
            mesh3D.LastEvaluatedScale = scaleCurveVal * sizeVariantMul;
            mesh3D.LastEvaluatedLocalTime = localTime;
            mesh3D.LastEvaluatedDuration = trackDur;

            float sweepEnd = spec.SweepProgressCurve != null ? Mathf.Clamp01(spec.SweepProgressCurve.Evaluate(norm)) : 1f;
            float sweepStart = spec.TailProgressCurve != null ? Mathf.Clamp01(spec.TailProgressCurve.Evaluate(norm)) : 0f;
            float sweepSoftness = spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f;
            float floorSurfaceWorldY = GetFloorSurfaceWorldY();
            float billboardMode = !spec.Billboard
                ? 0f
                : (spec.Shape == Mesh3DShape.PlanarDisc && string.IsNullOrEmpty(spec.CustomMesh3DName) ? 2f : 1f);
            float billboardRollRad = spec.Billboard ? finalEuler.z * Mathf.Deg2Rad : 0f;
            float meshChargeHdr = Mathf.Max(0.05f, 1f + CurrentCharge * spec.ChargeHdrBoost);
            float meshBaseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float meshTrackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float meshHdrIntensity = meshBaseHdr * meshTrackHdrMul * Mathf.Lerp(1f, _variantScale, 0.25f) * meshChargeHdr;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                } else if (spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(spec.ColorRole));
                    if (spec.ColorRole != PaletteColorRole.GroundTint) {
                        _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, _activePalette.GetRoleColor(spec.ColorRole));
                    }
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, meshHdrIntensity, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, _hasProgressOverride ? _overrideProgress01 : norm);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, spec.FresnelPower);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeedU, spec.ScrollSpeedU);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, spec.ScrollSpeedV);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, spec.NoiseScale);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropErosion, spec.ErosionAmount);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, spec.DepthFadeDistance);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, spec.FlowStrength);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, spec.FlowSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropCullMode, spec.TwoSided ? 0f : 2f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropBillboardMode, billboardMode);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropBillboardRoll, billboardRollRad);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)spec.UvWrapMode);
            _sharedMpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(spec.UvTiling.x, spec.UvTiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, spec.UvSwirlOrWarp);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoftness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, (float)spec.RevealClipAxis);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, meshHdrIntensity);

            if (mesh3D.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, mesh3D.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, mesh3D.CustomShape2Texture, spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, spec.Name, mesh3D.ResolvedCustomShaderKey, spec.CustomShaderParams, floorSurfaceWorldY, spec.ZWriteOverride);
            mesh3D.Renderer.SetPropertyBlock(_sharedMpb);
        }

        private void EvaluateLight(FxCompiledLight lightEntry, float elapsedSeconds) {
            Light light = lightEntry.Light;
            if (light == null) {
                return;
            }

            if (lightEntry.IsMuted || (_isEmittingStopped && lightEntry.Spec.HideOnStopEmitting)) {
                light.enabled = false;
                return;
            }

            float localTime = elapsedSeconds - lightEntry.Spec.StartTime;
            bool withinTime = Blueprint.Meta.IsLooping || (localTime >= 0f && localTime <= lightEntry.Spec.Duration);
            bool active = !_isEmittingStopped
                ? withinTime
                : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);

            light.enabled = active;
            if (!active) {
                return;
            }

            if (lightEntry.ParentMotionIndex < 0 && lightEntry.Spec.Socket != FxTrackSocket.DefaultRoot) {
                light.transform.localPosition =
                    ResolveSocketLocalPosition(lightEntry.Spec.Socket) + lightEntry.Spec.LocalOffset * Blueprint.Scale;
            }

            float trackDur = Mathf.Max(0.01f, lightEntry.Spec.Duration);
            float norm = Blueprint.Meta.IsLooping
                ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                : Mathf.Clamp01(localTime / trackDur);

            float curveVal = lightEntry.Spec.IntensityCurve != null
                ? lightEntry.Spec.IntensityCurve.Evaluate(norm)
                : 1f;

            light.color = lightEntry.Spec.HasExplicitColor
                ? lightEntry.Spec.ExplicitColor
                : (HasPalette ? _activePalette.GetRoleColor(lightEntry.Spec.ColorRole) : Color.white);
            float lightChargeMul = Mathf.Max(0.05f, 1f + CurrentCharge * lightEntry.Spec.ChargeHdrBoost);
            light.intensity = Mathf.Max(0f, lightEntry.Spec.PeakIntensity * curveVal * lightChargeMul * _stopFadeAlphaMultiplier * Mathf.Lerp(1f, _variantScale, 0.35f));
            light.range = lightEntry.Spec.Range * Blueprint.Scale * _runtimeScale;
        }

        public static float ComputeAftermathFadeAlpha(AnimationCurve alphaCurve, float aftermathU) {
            float endBaseAlpha = 0.85f;
            if (alphaCurve != null && alphaCurve.length > 0) {
                float endVal = alphaCurve.Evaluate(1f);
                endBaseAlpha = endVal > 0.05f ? endVal : Mathf.Max(0.35f, alphaCurve.Evaluate(0.7f));
            }

            float smoothOut = 1f - aftermathU * aftermathU * (3f - 2f * aftermathU);
            return endBaseAlpha * smoothOut;
        }
    }
}
