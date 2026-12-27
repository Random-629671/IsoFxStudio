using System;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Runtime {
    public sealed partial class IsoFxBakedAnimator {
        private const float MinBakedAxisScale = 0.001f;
        private static readonly int s_propShellExtrude = Shader.PropertyToID("_ShellExtrude");

        private float EffectivePaletteHdr => _hasPalette && _palette.HdrIntensity > 0f ? _palette.HdrIntensity : 1f;

        private void ApplyBakedTrackColorBlock(
            MaterialPropertyBlock mpb,
            bool hasExplicitColor,
            Color explicitColor,
            float colorHdrMultiplier,
            PaletteColorRole colorRole,
            float hdrMultiplier,
            float alpha,
            float extraHdrMul = 1f,
            bool setGroundTint = false,
            bool decalGroundRoleDefault = false,
            bool applyColorRole = true) {
            if (hasExplicitColor) {
                float baseHdr = colorHdrMultiplier > 0f ? colorHdrMultiplier : hdrMultiplier;
                Color edgeColor = new Color(explicitColor.r * 0.35f, explicitColor.g * 0.35f, explicitColor.b * 0.35f, explicitColor.a);
                mpb.SetColor(ShaderRecipeRegistry.PropCoreColor, explicitColor);
                mpb.SetColor(ShaderRecipeRegistry.PropMidColor, explicitColor);
                mpb.SetColor(ShaderRecipeRegistry.PropEdgeColor, edgeColor);
                mpb.SetColor(ShaderRecipeRegistry.PropGroundTint, explicitColor);
                mpb.SetColor(ShaderRecipeRegistry.PropAccentCoolColor, explicitColor);
                mpb.SetColor(ShaderRecipeRegistry.PropAccentHotColor, explicitColor);
                mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, baseHdr * extraHdrMul);
                mpb.SetFloat(ShaderRecipeRegistry.PropAlpha, alpha);
                return;
            }

            if (_hasPalette && _drivePaletteFromAnimator) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(mpb, in _palette, alpha);
                if (applyColorRole) {
                    if (decalGroundRoleDefault) {
                        if (colorRole != PaletteColorRole.GroundTint) {
                            mpb.SetColor(ShaderRecipeRegistry.PropGroundTint, _palette.GetRoleColor(colorRole));
                        }
                    } else if (colorRole != PaletteColorRole.White) {
                        Color roleColor = _palette.GetRoleColor(colorRole);
                        mpb.SetColor(ShaderRecipeRegistry.PropMidColor, roleColor);
                        if (setGroundTint && colorRole != PaletteColorRole.GroundTint) {
                            mpb.SetColor(ShaderRecipeRegistry.PropGroundTint, roleColor);
                        }
                    }
                }

                mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, EffectivePaletteHdr * hdrMultiplier * extraHdrMul);
                return;
            }

            if (!_hasPalette) {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(mpb, hdrMultiplier * extraHdrMul, alpha);
                return;
            }

            mpb.SetFloat(ShaderRecipeRegistry.PropAlpha, alpha);
            if (Mathf.Abs(extraHdrMul - 1f) > 1e-4f) {
                mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, EffectivePaletteHdr * hdrMultiplier * extraHdrMul);
            }
        }

        private float EvaluateChargeScalarAtTime(float timeSeconds) {
            float defaultDur = Mathf.Max(0.01f, _duration);
            float t = Mathf.Max(0f, timeSeconds);
            float charge = 0f;

            for (int i = 0; i < _channelCurves.Count; i++) {
                FxChannelCurveSpec spec = _channelCurves[i];
                if (spec == null || spec.Curve == null || spec.Channel != FxChannelId.Charge || t < spec.StartTime) {
                    continue;
                }

                float dur = spec.Duration > 0.001f ? spec.Duration : defaultDur;
                float u = Mathf.Clamp01((t - spec.StartTime) / dur);
                float val = spec.Curve.Evaluate(u);
                charge = spec.Additive ? (charge + val) : val;
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                BakedMeshArrayTrack ma = _meshArrays[i];
                ArrayItemImpactSpec impact = ma.Spec != null ? ma.Spec.ItemImpact : null;
                if (impact == null || !impact.Enabled || impact.ChargePerImpact <= 0f || ma.ImpactEvents == null) {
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

            if (_chargeDecay != null && _chargeDecay.Enabled && t > _chargeDecay.DecayStartTime) {
                float du = Mathf.Clamp01((t - _chargeDecay.DecayStartTime) / Mathf.Max(0.01f, _chargeDecay.DecayDuration));
                float mul = _chargeDecay.DecayCurve != null
                    ? Mathf.Clamp01(_chargeDecay.DecayCurve.Evaluate(du))
                    : (1f - du * du * (3f - 2f * du));
                charge *= mul;
            }

            return Mathf.Clamp01(charge);
        }

        private float IntegrateChargeOverInterval(float startTime, float endTime) {
            float a = Mathf.Max(0f, startTime);
            float b = Mathf.Max(a, endTime);
            float span = b - a;
            if (span <= 1e-6f) {
                return 0f;
            }

            const int steps = 16;
            float dt = span / steps;
            float sum = 0f;
            for (int s = 0; s < steps; s++) {
                float mid = a + (s + 0.5f) * dt;
                sum += EvaluateChargeScalarAtTime(mid);
            }

            return sum * dt;
        }

        private void ApplyChargeOrbitBoostToEmitters() {
            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack e = _emitters[i];
                if (e.ParticleSystem != null && Mathf.Abs(e.ChargeOrbitBoost) > 1e-4f) {
                    ParticleSystem.VelocityOverLifetimeModule velMod = e.ParticleSystem.velocityOverLifetime;
                    velMod.enabled = true;
                    velMod.orbitalY = e.OrbitVelocityY + CurrentCharge * e.ChargeOrbitBoost;
                }
            }
        }

        private float GetBakedFloorSurfaceWorldY() {
            Transform floorAnchor = ResolveFloorPlaneAnchor();
            return floorAnchor != null ? floorAnchor.position.y - FxStudioPaths.FloorPlaneAnchorBias : transform.position.y;
        }

        private void EnsureBakedUniformBuffers() {
            int count = _uniformBindings != null ? _uniformBindings.Count : 0;
            if (count == 0) {
                return;
            }

            if (_uniformPropIds == null || _uniformPropIds.Length != count) {
                _uniformPropIds = new int[count];
                _uniformValues = new Vector4[count];
                _uniformIntValues = new int[count];
                _uniformActive = new bool[count];

                for (int i = 0; i < count; i++) {
                    string name = _uniformBindings[i].UniformName;
                    _uniformPropIds[i] = !string.IsNullOrEmpty(name) ? Shader.PropertyToID(name) : 0;
                }
            }
        }

        private void EvaluateBakedUniformBindingsAtTime(float elapsedSeconds) {
            if (_uniformBindings == null || _uniformBindings.Count == 0) {
                return;
            }

            EnsureBakedUniformBuffers();
            float defaultDur = Mathf.Max(0.01f, _duration);
            float t = Mathf.Max(0f, elapsedSeconds);

            for (int i = 0; i < _uniformBindings.Count; i++) {
                BakedUniformBinding b = _uniformBindings[i];
                if (_uniformPropIds[i] == 0) {
                    _uniformActive[i] = false;
                    continue;
                }

                if (b.HasVectorCurves) {
                    if (t < b.StartTime) {
                        _uniformActive[i] = false;
                        continue;
                    }

                    float dur = b.Duration > 0.001f ? b.Duration : defaultDur;
                    float u = Mathf.Clamp01((t - b.StartTime) / dur);
                    float mul = b.Multiplier;
                    float x = b.CurveX != null ? b.CurveX.Evaluate(u) * mul : b.Constant.x;
                    float y = b.CurveY != null ? b.CurveY.Evaluate(u) * mul : b.Constant.y;
                    float z = b.CurveZ != null ? b.CurveZ.Evaluate(u) * mul : b.Constant.z;
                    float w = b.CurveW != null ? b.CurveW.Evaluate(u) * mul : b.Constant.w;
                    _uniformValues[i] = new Vector4(x, y, z, w);
                    _uniformActive[i] = true;
                } else if (b.HasCurve && b.Curve != null) {
                    if (t < b.StartTime) {
                        _uniformActive[i] = false;
                        continue;
                    }

                    float dur = b.Duration > 0.001f ? b.Duration : defaultDur;
                    float u = Mathf.Clamp01((t - b.StartTime) / dur);
                    float val = b.Curve.Evaluate(u) * b.Multiplier;
                    if (b.Kind == FxScriptContext.KindInt) {
                        _uniformIntValues[i] = Mathf.RoundToInt(val);
                    } else {
                        _uniformValues[i] = new Vector4(val, 0f, 0f, 0f);
                    }

                    _uniformActive[i] = true;
                } else if (b.HasGradient && b.Gradient != null) {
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

        private void ApplyBakedUserUniformsToBlock(MaterialPropertyBlock mpb, string trackName) {
            if (_uniformBindings == null || _uniformBindings.Count == 0 || _uniformActive == null) {
                return;
            }

            for (int i = 0; i < _uniformBindings.Count; i++) {
                if (!_uniformActive[i]) {
                    continue;
                }

                BakedUniformBinding b = _uniformBindings[i];
                if (!string.IsNullOrEmpty(b.TrackName) && !string.Equals(b.TrackName, trackName, StringComparison.Ordinal)) {
                    continue;
                }

                int propId = _uniformPropIds[i];
                Vector4 value = _uniformValues[i];
                switch (b.Kind) {
                    case FxScriptContext.KindFloat:
                        mpb.SetFloat(propId, value.x);
                        break;
                    case FxScriptContext.KindInt:
                        mpb.SetInteger(propId, _uniformIntValues[i]);
                        break;
                    case FxScriptContext.KindColor:
                        mpb.SetColor(propId, new Color(value.x, value.y, value.z, value.w));
                        break;
                    default:
                        mpb.SetVector(propId, value);
                        break;
                }
            }
        }

        private void ApplyBakedCustomShaderProps(
            MaterialPropertyBlock mpb,
            string trackName,
            bool hasCustomShader,
            Vector4 customParams,
            float floorSurfaceWorldY,
            bool hasZWriteOverride = false,
            bool zWriteValue = false) {
            ShaderRecipeRegistry.ApplyChannelsToBlock(mpb, CurrentChannels);
            mpb.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
            if (hasZWriteOverride) {
                mpb.SetFloat(ShaderRecipeRegistry.PropZWrite, zWriteValue ? 1f : 0f);
            }

            if (!hasCustomShader) {
                return;
            }

            mpb.SetVector(ShaderRecipeRegistry.PropCustomParams, customParams);
            ApplyBakedUserUniformsToBlock(mpb, trackName);
        }

        private void EvaluateBakedChannelsAndBloomAtTime(float elapsedSeconds) {
            Vector4 channels = Vector4.zero;
            float defaultDur = Mathf.Max(0.01f, _duration);
            float t = Mathf.Max(0f, elapsedSeconds);

            for (int i = 0; i < _channelCurves.Count; i++) {
                FxChannelCurveSpec spec = _channelCurves[i];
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
                BakedMeshArrayTrack ma = _meshArrays[i];
                ArrayItemImpactSpec impact = ma.Spec != null ? ma.Spec.ItemImpact : null;
                if (impact == null || !impact.Enabled || ma.ImpactEvents == null) {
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
            if (_chargeDecay != null && _chargeDecay.Enabled && t > _chargeDecay.DecayStartTime) {
                float du = Mathf.Clamp01((t - _chargeDecay.DecayStartTime) / Mathf.Max(0.01f, _chargeDecay.DecayDuration));
                float mul = _chargeDecay.DecayCurve != null
                    ? Mathf.Clamp01(_chargeDecay.DecayCurve.Evaluate(du))
                    : (1f - du * du * (3f - 2f * du));
                channels.x *= mul;
            }

            channels.x = Mathf.Clamp01(channels.x);
            channels.y = Mathf.Clamp01(channels.y);
            channels.z = Mathf.Clamp01(channels.z);
            channels.w = Mathf.Clamp01(channels.w);

            CurrentCharge = channels.x;
            CurrentChannels = channels;

            float chargeBloomBoost = channels.x * _chargeBloomIntensityBoost;
            bloomThreshDrop += channels.x * _chargeBloomThresholdDrop;

            float trackBloomBoost = 0f;
            for (int i = 0; i < _bloomTracks.Count; i++) {
                FxBloomTrackSpec bt = _bloomTracks[i];
                if (bt == null || t < bt.StartTime) {
                    continue;
                }

                float dur = bt.Duration > 0.001f ? bt.Duration : defaultDur;
                float u = Mathf.Clamp01((t - bt.StartTime) / dur);
                float val = bt.IntensityBoostCurve != null ? Mathf.Max(0f, bt.IntensityBoostCurve.Evaluate(u)) : 0f;
                trackBloomBoost += val;
                if (bt.ThresholdDropCurve != null) {
                    float dropVal = Mathf.Max(0f, bt.ThresholdDropCurve.Evaluate(u));
                    if (dropVal > 1e-4f) {
                        bloomThreshDrop = Mathf.Max(bloomThreshDrop, dropVal);
                    }
                } else if (bt.ThresholdDrop > 0f && val > 1e-4f) {
                    bloomThreshDrop = Mathf.Max(bloomThreshDrop, bt.ThresholdDrop * Mathf.Clamp01(val));
                }
            }

            float cueBloomBoost = 0f;
            for (int i = 0; i < _actCues.Count; i++) {
                ActCueSpec cue = _actCues[i];
                if (cue == null || (cue.OpticalBloomBoost <= 0f && cue.OpticalBloomThresholdDrop <= 0f)) {
                    continue;
                }

                OpticalPunchSample sample = ActCueSpec.EvaluateOpticalPunch(t, cue);
                cueBloomBoost += sample.BloomBoost;
                bloomThreshDrop = Mathf.Max(bloomThreshDrop, sample.BloomThresholdDrop);
            }

            CurrentBloomBoost = FxCompiledInstance.CompressBloomBoost(
                trackBloomBoost,
                cueBloomBoost,
                chargeBloomBoost,
                impactBloomBoost);
            CurrentBloomThresholdDrop = FxCompiledInstance.ClampBloomThresholdDrop(bloomThreshDrop);
        }

        public void EvaluateAtTime(float targetSeconds, uint seedOverride = 0u) {
            float duration = Mathf.Max(0.01f, _duration);
            float clampedTime = Mathf.Max(0f, targetSeconds);
            if (_isLooping) {
                clampedTime = Mathf.Repeat(clampedTime, duration);
            }

            _isStopping = false;
            _stopElapsed = 0f;
            _stopFadeAlphaMultiplier = 1f;
            _activeSeed = seedOverride != 0u ? seedOverride : 1234u;
            _elapsed = clampedTime;
            _simTimeCursor = 0f;
            ResetArrayImpactCursors();
            EnsureEmitterSpawnStatesReset(seedOverride);
            ResetRuntimeRibbonBuffers();
            EvaluateMotionsAtTime(0f);

            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack track = _emitters[i];
                ParticleSystem ps = track.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.Clear(true);
                ps.useAutoRandomSeed = false;
                uint seed = seedOverride != 0u
                    ? FxRng.ForkSeed(seedOverride, (uint)(i + 1) * 7919u)
                    : (track.InitialSeed == 0u ? 1u : track.InitialSeed);
                ps.randomSeed = seed;

                ParticleSystem.MainModule main = ps.main;
                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                bool hasColorGradient = track.UseTemperatureRamp || col.enabled;

                if (track.MultiColorGradient != null) {
                    var randomGrad = new ParticleSystem.MinMaxGradient(track.MultiColorGradient) {
                        mode = ParticleSystemGradientMode.RandomColor
                    };
                    main.startColor = randomGrad;
                } else if (hasColorGradient) {
                    main.startColor = Color.white;
                } else if (track.HasExplicitColor) {
                    main.startColor = track.ExplicitColor;
                } else if (_hasPalette && _drivePaletteFromAnimator) {
                    main.startColor = _palette.GetRoleColor(track.ColorRole);
                }

                if (track.UseTemperatureRamp && _hasPalette && _drivePaletteFromAnimator) {
                    col.enabled = true;
                    col.color = BuildPaletteThreeStopGradient(in _palette);
                }

                if (!track.IsSubEmitterChild &&
                    (track.ParentMotionIndex >= 0 || track.Socket != FxTrackSocket.DefaultRoot) &&
                    track.SpawnMode == EmitterSpawnMode.Default &&
                    Mathf.Abs(track.InheritMotionVelocityFactor) > 1e-5f) {
                    if (track.ParentMotionIndex < 0 && track.Socket != FxTrackSocket.DefaultRoot) {
                        ps.transform.localPosition = ResolveSocketLocalPosition(track.Socket) + track.LocalOffset * _scale;
                    }

                    ps.Simulate(0f, withChildren: track.HasSubEmitters, restart: true, fixedTimeStep: false);
                    _emitterInheritVelocityPrimed[i] = true;
                } else {
                    _emitterInheritVelocityPrimed[i] = false;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                ParticleSystem sparkPs = _meshArrays[i].ImpactSparkSystem;
                if (sparkPs != null) {
                    sparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    sparkPs.Clear(true);
                    sparkPs.useAutoRandomSeed = false;
                }
            }

            float totalSim = _isLooping ? duration + clampedTime : clampedTime;
            bool hasMotions = _motions.Count > 0;
            bool hasRibbons = _ribbonTrails.Count > 0;

            if (totalSim > 0f) {
                int fullSteps = Mathf.FloorToInt(totalSim / FxTimeDriver.FixedStepSeconds);
                float remainder = totalSim - fullSteps * FxTimeDriver.FixedStepSeconds;
                float simTime = 0f;

                for (int s = 0; s < fullSteps; s++) {
                    simTime += FxTimeDriver.FixedStepSeconds;
                    float evalStep = _isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                    EvaluateBakedChannelsAndBloomAtTime(evalStep);
                    ApplyChargeOrbitBoostToEmitters();
                    if (hasMotions) {
                        EvaluateMotionsAtTime(evalStep);
                    }

                    SimulateAllBakedEmitters(FxTimeDriver.FixedStepSeconds, restart: s == 0, fixedTimeStep: true);
                    if (hasRibbons) {
                        StepRuntimeRibbonBuffers(FxTimeDriver.FixedStepSeconds, evalStep, allowEmit: true);
                    }
                }

                if (remainder > 1e-6f || fullSteps == 0) {
                    float dt = Mathf.Max(1e-5f, remainder);
                    simTime += dt;
                    float evalStep = _isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                    EvaluateBakedChannelsAndBloomAtTime(evalStep);
                    ApplyChargeOrbitBoostToEmitters();
                    if (hasMotions) {
                        EvaluateMotionsAtTime(evalStep);
                    }

                    SimulateAllBakedEmitters(dt, restart: fullSteps == 0, fixedTimeStep: false);
                    if (hasRibbons) {
                        StepRuntimeRibbonBuffers(dt, evalStep, allowEmit: true);
                    }
                }
            } else {
                EvaluateBakedChannelsAndBloomAtTime(0f);
                ApplyChargeOrbitBoostToEmitters();
                if (hasMotions) {
                    EvaluateMotionsAtTime(0f);
                }

                SimulateAllBakedEmitters(0.0001f, restart: true, fixedTimeStep: false);
                if (hasRibbons) {
                    StepRuntimeRibbonBuffers(0.0001f, 0f, allowEmit: true);
                }
            }

            EvaluateNonParticleTracks(clampedTime);
        }

        public void EvaluateMotionsAtTime(float elapsedSeconds) {
            if (_motions.Count == 0) {
                return;
            }

            EnsureMotionVelocitiesInitialized();
            for (int i = 0; i < _motions.Count; i++) {
                BakedMotionTrack m = _motions[i];
                if (m.Transform == null) {
                    _motionVelocities[i] = Vector3.zero;
                    continue;
                }

                Vector3 socketOffset = ResolveSocketLocalPosition(m.Socket);
                Vector3 pos = socketOffset + MotionSpec.EvaluatePosition(
                    m.PathKind,
                    m.StartOffset,
                    m.Direction,
                    m.Distance,
                    m.Radius,
                    m.ArcHeight,
                    m.StartAngleDegrees,
                    m.ArcSpanDegrees,
                    m.AngularSpeed,
                    m.LocalRotationEuler,
                    m.StartTime,
                    m.Duration,
                    m.Looping,
                    m.ProgressCurve,
                    elapsedSeconds,
                    _scale,
                    _duration,
                    out Vector3 tangent,
                    m.HelixTurns,
                    m.SplineWaypoints,
                    m.SplineClosed,
                    m.SpinAngleCurve,
                    m.AngularSpeedCurve);

                _motionVelocities[i] = MotionSpec.EvaluateVelocity(
                    m.PathKind,
                    m.StartOffset,
                    m.Direction,
                    m.Distance,
                    m.Radius,
                    m.ArcHeight,
                    m.StartAngleDegrees,
                    m.ArcSpanDegrees,
                    m.AngularSpeed,
                    m.LocalRotationEuler,
                    m.StartTime,
                    m.Duration,
                    m.Looping,
                    m.ProgressCurve,
                    elapsedSeconds,
                    _scale,
                    _duration,
                    m.HelixTurns,
                    m.SplineWaypoints,
                    m.SplineClosed,
                    m.SpinAngleCurve,
                    m.AngularSpeedCurve);

                m.Transform.localPosition = pos;
                if (m.OrientAlongVelocity && tangent.sqrMagnitude > 1e-6f) {
                    m.Transform.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
                }
            }
        }

        public void EvaluateNonParticleTracks(float elapsedSeconds) {
            FxProceduralTextureAtlas.EnsureBound();
            EvaluateBakedChannelsAndBloomAtTime(elapsedSeconds);
            EvaluateBakedUniformBindingsAtTime(elapsedSeconds);
            EvaluateMotionsAtTime(elapsedSeconds);
            SyncBoundTargetMeshReference();

            MaterialPropertyBlock mpb = EnsureMpb();
            float duration = Mathf.Max(0.01f, _duration);
            float normalizedTime = _isLooping
                ? Mathf.Repeat(Mathf.Max(0f, elapsedSeconds), duration) / duration
                : Mathf.Clamp01(elapsedSeconds / duration);
            float floorSurfaceWorldY = GetBakedFloorSurfaceWorldY();

            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack e = _emitters[i];
                if (e.Renderer == null) {
                    continue;
                }

                if (e.ParentMotionIndex < 0 && !e.IsSubEmitterChild && e.Socket != FxTrackSocket.DefaultRoot && e.ParticleSystem != null) {
                    e.ParticleSystem.transform.localPosition = ResolveSocketLocalPosition(e.Socket) + e.LocalOffset * _scale;
                }

                bool isMesh3D = IsMesh3DAlign(e.AlignMode);
                if (e.ParticleSystem != null && Mathf.Abs(e.ChargeOrbitBoost) > 1e-4f) {
                    ParticleSystem.VelocityOverLifetimeModule velMod = e.ParticleSystem.velocityOverLifetime;
                    velMod.enabled = true;
                    velMod.orbitalY = e.OrbitVelocityY + CurrentCharge * e.ChargeOrbitBoost;
                }

                float emitterChargeHdrMul = Mathf.Max(0.05f, 1f + CurrentCharge * e.ChargeHdrBoost);
                mpb.Clear();
                ApplyBakedTrackColorBlock(
                    mpb,
                    e.HasExplicitColor,
                    e.ExplicitColor,
                    e.ColorHdrMultiplier,
                    e.ColorRole,
                    e.HdrMultiplier,
                    e.AlphaScale,
                    emitterChargeHdrMul,
                    applyColorRole: false);

                mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, normalizedTime);
                mpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, e.FlowStrength);
                mpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, e.FlowSpeed);
                mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, e.DarkCoreContrast);
                mpb.SetFloat(ShaderRecipeRegistry.PropAlphaCutoff, e.AlphaCutoff);
                mpb.SetVector(ShaderRecipeRegistry.PropTightUvBounds, ResolveSafeTightUvBounds(e.TightUvBounds));
                ApplyCustomShapeBlockIfPresent(mpb, e.CustomShapeTexture, e.ShapeAccentStrength);
                ApplyCustomShape2BlockIfPresent(mpb, e.CustomShape2Texture, e.Shape2AccentStrength);
                if (isMesh3D) {
                    mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, e.TwoSided ? 0.0f : 2.0f);
                }

                ApplyBakedCustomShaderProps(mpb, e.Name, e.HasCustomShader, e.CustomShaderParams, floorSurfaceWorldY, e.HasZWriteOverride, e.ZWrite);
                e.Renderer.SetPropertyBlock(mpb);
            }

            for (int i = 0; i < _decals.Count; i++) {
                EvaluateDecalTrack(_decals[i], elapsedSeconds, mpb);
            }

            for (int i = 0; i < _slashes.Count; i++) {
                EvaluateSlashTrack(_slashes[i], elapsedSeconds, mpb);
            }

            for (int i = 0; i < _trails.Count; i++) {
                EvaluateTrailTrack(_trails[i], elapsedSeconds, mpb);
            }

            if (_ribbonTrails.Count > 0) {
                EnsureRuntimeRibbonBuffers();
                for (int i = 0; i < _ribbonTrails.Count; i++) {
                    EvaluateRibbonTrailTrack(i, _ribbonTrails[i], elapsedSeconds, mpb);
                }
            }

            EnsureParentEvalBuffers();

            for (int i = 0; i < _shields.Count; i++) {
                EvaluateShieldTrack(i, _shields[i], elapsedSeconds, normalizedTime, mpb);
            }

            if (_beams.Count > 0) {
                EnsureRuntimeBeamBuffers();
                for (int i = 0; i < _beams.Count; i++) {
                    EvaluateBeamTrack(_beams[i], i, elapsedSeconds, mpb);
                }
            }

            EvaluateAllBakedMeshes3D(elapsedSeconds, mpb);

            if (_meshArrays.Count > 0) {
                EnsureRuntimeArrayRibbonBuffers();
                for (int i = 0; i < _meshArrays.Count; i++) {
                    EvaluateMeshArrayTrack(i, _meshArrays[i], elapsedSeconds, mpb);
                }
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                EvaluateBoundMeshShellTrack(i, _boundMeshShells[i], elapsedSeconds, mpb);
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                EvaluateGpuFieldTrack(_gpuFields[i], elapsedSeconds, mpb);
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                EvaluateOuterShellTrack(_outerShells[i], elapsedSeconds, normalizedTime, mpb);
            }

            for (int i = 0; i < _lights.Count; i++) {
                EvaluateLightTrack(_lights[i], elapsedSeconds);
            }
        }

        private void EvaluateAllBakedMeshes3D(float elapsedSeconds, MaterialPropertyBlock mpb) {
            int count = _meshes3D.Count;
            if (count == 0) {
                return;
            }

            if (_mesh3DEvalOrder != null && _mesh3DEvalOrder.Length == count) {
                for (int k = 0; k < count; k++) {
                    int idx = _mesh3DEvalOrder[k];
                    if (idx >= 0 && idx < count) {
                        EvaluateMesh3DTrack(idx, _meshes3D[idx], elapsedSeconds, mpb);
                    }
                }

                return;
            }

            for (int i = 0; i < count; i++) {
                EvaluateMesh3DTrack(i, _meshes3D[i], elapsedSeconds, mpb);
            }
        }

        private static bool IsMesh3DAlign(IsometricAlignMode mode) {
            return mode == IsometricAlignMode.Mesh3D ||
                   mode == IsometricAlignMode.Mesh3DAlignedToVelocity;
        }

        private void EnsureParentEvalBuffers() {
            if (_shieldEvalActive == null || _shieldEvalActive.Length != _shields.Count) {
                _shieldEvalActive = new bool[_shields.Count];
                _shieldEvalAlpha = new float[_shields.Count];
                _shieldEvalLocalTime = new float[_shields.Count];
            }

            if (_mesh3DEvalActive == null || _mesh3DEvalActive.Length != _meshes3D.Count) {
                _mesh3DEvalActive = new bool[_meshes3D.Count];
                _mesh3DEvalAlpha = new float[_meshes3D.Count];
                _mesh3DEvalLocalTime = new float[_meshes3D.Count];
            }

            if (_boundEvalActive == null || _boundEvalActive.Length != _boundMeshShells.Count) {
                _boundEvalActive = new bool[_boundMeshShells.Count];
                _boundEvalAlpha = new float[_boundMeshShells.Count];
                _boundEvalLocalTime = new float[_boundMeshShells.Count];
                _boundEvalExtrude = new float[_boundMeshShells.Count];
            }
        }

        private void EnsureRuntimeBeamBuffers() {
            int count = _beams.Count;
            if (_beamBuffers != null && _beamBuffers.Length == count) {
                return;
            }

            _beamBuffers = new FxBeamBuffer[count];
            _runtimeBeamMeshes = new Mesh[count];

            for (int i = 0; i < count; i++) {
                BakedBeamTrack track = _beams[i];
                var buffer = new FxBeamBuffer(
                    track.GeometryMode,
                    track.Segments,
                    track.RadialSegments,
                    track.BranchCount,
                    track.BranchSegments);
                _beamBuffers[i] = buffer;

                Mesh runtimeMesh = FxBeamMeshGenerator.CreateInitializedMesh($"BakedRuntimeBeam_{track.Name}", buffer);
                _runtimeBeamMeshes[i] = runtimeMesh;
                if (track.MeshFilter != null) {
                    track.MeshFilter.sharedMesh = runtimeMesh;
                }
            }
        }

        private void EnsureRuntimeRibbonBuffers() {
            int count = _ribbonTrails.Count;
            if (_ribbonBuffers != null && _ribbonBuffers.Length == count) {
                return;
            }

            _ribbonBuffers = new FxRibbonTrailBuffer[count];
            _runtimeRibbonMeshes = new Mesh[count];
            _ribbonClocks = new float[count];

            for (int i = 0; i < count; i++) {
                BakedRibbonTrailTrack track = _ribbonTrails[i];
                FxRibbonTrailBuffer buffer = Application.isPlaying && IsoFxRuntimeManager.HasInstance
                    ? IsoFxRuntimeManager.Instance.AcquireRibbonTrailBuffer(track.MaxSamples, track.GeometryMode)
                    : new FxRibbonTrailBuffer(track.MaxSamples, track.GeometryMode);
                _ribbonBuffers[i] = buffer;

                Mesh runtimeMesh = FxRibbonTrailGenerator.CreateInitializedMesh($"BakedRuntimeRibbon_{track.Name}", buffer);
                _runtimeRibbonMeshes[i] = runtimeMesh;
                if (track.MeshFilter != null) {
                    track.MeshFilter.sharedMesh = runtimeMesh;
                }
            }
        }

        private void EnsureRuntimeArrayRibbonBuffers() {
            int count = _meshArrays.Count;
            if (_arrayRibbonBuffers != null && _arrayRibbonBuffers.Length == count) {
                if (_arrayRibbonWasActive == null || _arrayRibbonWasActive.Length != count) {
                    _arrayRibbonWasActive = new bool[count];
                }

                return;
            }

            _arrayRibbonBuffers = new FxArrayRibbonBatchBuffer[count];
            _runtimeArrayRibbonMeshes = new Mesh[count];
            _arrayRibbonWasActive = new bool[count];

            for (int i = 0; i < count; i++) {
                BakedMeshArrayTrack track = _meshArrays[i];
                if (track.Spec == null || !track.Spec.HasItemRibbonTrail || track.RibbonMeshFilter == null) {
                    continue;
                }

                var buffer = new FxArrayRibbonBatchBuffer(
                    track.Spec.Count,
                    track.Spec.ItemRibbonGeometryMode,
                    track.Spec.ItemRibbonSamplesPerItem);
                _arrayRibbonBuffers[i] = buffer;

                Mesh runtimeMesh = FxArrayRibbonBatchBuffer.CreateInitializedMesh($"BakedRuntimeArrayRibbon_{track.Name}", buffer);
                _runtimeArrayRibbonMeshes[i] = runtimeMesh;
                track.RibbonMeshFilter.sharedMesh = runtimeMesh;
            }
        }

        private void ResetRuntimeRibbonBuffers() {
            if (_ribbonTrails.Count > 0) {
                EnsureRuntimeRibbonBuffers();
                for (int i = 0; i < _ribbonTrails.Count; i++) {
                    _ribbonClocks[i] = 0f;
                    _ribbonBuffers[i]?.Clear();
                    if (_ribbonTrails[i].Renderer != null) {
                        _ribbonTrails[i].Renderer.enabled = false;
                    }
                }
            }

            if (_arrayRibbonBuffers != null) {
                for (int i = 0; i < _arrayRibbonBuffers.Length; i++) {
                    _arrayRibbonBuffers[i]?.Clear();
                    if (_arrayRibbonWasActive != null && i < _arrayRibbonWasActive.Length) {
                        _arrayRibbonWasActive[i] = false;
                    }

                    if (i < _meshArrays.Count && _meshArrays[i].RibbonRenderer != null) {
                        _meshArrays[i].RibbonRenderer.enabled = false;
                    }
                }
            }
        }

        private void StepRuntimeRibbonBuffers(float deltaTime, float evalTime, bool allowEmit) {
            if (_ribbonTrails.Count == 0) {
                return;
            }

            EnsureRuntimeRibbonBuffers();
            float dt = Mathf.Max(0f, deltaTime);

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                BakedRibbonTrailTrack track = _ribbonTrails[i];
                if (track.HeadSamplerTransform == null || _ribbonBuffers[i] == null) {
                    continue;
                }

                if (track.ParentMotionIndex < 0 && track.Socket != FxTrackSocket.DefaultRoot) {
                    track.HeadSamplerTransform.localPosition = ResolveSocketLocalPosition(track.Socket) + track.LocalOffset * _scale;
                }

                _ribbonClocks[i] += dt;
                bool trackLoops = track.Looping || _isLooping;
                bool withinWindow = true;
                if (track.HasWindow && !trackLoops) {
                    withinWindow = evalTime >= track.StartTime &&
                                   evalTime <= track.StartTime + Mathf.Max(0.02f, track.Duration);
                }

                float effectiveTrailTime = Mathf.Max(0.02f, track.TrailTime * _variantScale);
                _ribbonBuffers[i].RecordSample(
                    track.HeadSamplerTransform.position,
                    _ribbonClocks[i],
                    effectiveTrailTime,
                    track.MinVertexDistance * _scale,
                    allowEmit && withinWindow);
            }
        }

        private void EvaluateRibbonTrailTrack(
            int index,
            in BakedRibbonTrailTrack track,
            float elapsedSeconds,
            MaterialPropertyBlock mpb) {
            if (track.Renderer == null ||
                track.MeshTransform == null ||
                _ribbonBuffers == null ||
                _runtimeRibbonMeshes == null) {
                return;
            }

            FxRibbonTrailBuffer buffer = _ribbonBuffers[index];
            Mesh mesh = _runtimeRibbonMeshes[index];
            if (buffer == null || mesh == null) {
                return;
            }

            float effectiveTrailTime = Mathf.Max(0.02f, track.TrailTime * _variantScale);
            bool trackLoops = track.Looping || _isLooping;
            if (track.HasWindow && !trackLoops) {
                float winEnd = track.StartTime + Mathf.Max(0.02f, track.Duration) + effectiveTrailTime;
                if (elapsedSeconds < track.StartTime || (elapsedSeconds > winEnd && !buffer.HasActivePoints)) {
                    track.Renderer.enabled = false;
                    return;
                }
            }

            if (_ribbonSpecScratch == null) {
                _ribbonSpecScratch = new RibbonTrailSpec();
            }

            _ribbonSpecScratch.Name = track.Name;
            _ribbonSpecScratch.GeometryMode = track.GeometryMode;
            _ribbonSpecScratch.HeadWidth = track.HeadWidth;
            _ribbonSpecScratch.TailWidth = track.TailWidth;
            _ribbonSpecScratch.WidthCurve = track.WidthCurve;
            _ribbonSpecScratch.AlphaCurve = track.AlphaCurve;
            _ribbonSpecScratch.TrailTime = effectiveTrailTime;
            _ribbonSpecScratch.SpiralAmplitude = track.SpiralAmplitude;
            _ribbonSpecScratch.SpiralFrequency = track.SpiralFrequency;
            _ribbonSpecScratch.SpiralSpeed = track.SpiralSpeed;
            _ribbonSpecScratch.SpiralPhaseOffset = track.SpiralPhaseOffset;
            _ribbonSpecScratch.TurbulenceAmplitude = track.TurbulenceAmplitude;
            _ribbonSpecScratch.TurbulenceFrequency = track.TurbulenceFrequency;
            _ribbonSpecScratch.TurbulenceSpeed = track.TurbulenceSpeed;
            _ribbonSpecScratch.UvWorldTiling = track.UvWorldTiling;

            bool hasMesh = FxRibbonTrailGenerator.RebuildMesh(
                mesh,
                buffer,
                track.MeshTransform,
                _ribbonSpecScratch,
                _ribbonClocks[index],
                _scale,
                _variantScale,
                fadeMultiplier: _stopFadeAlphaMultiplier,
                isPreviewMode: !Application.isPlaying);

            track.Renderer.enabled = hasMesh;
            if (!hasMesh) {
                return;
            }

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                track.HasExplicitColor,
                track.ExplicitColor,
                track.ColorHdrMultiplier,
                track.ColorRole,
                track.HdrMultiplier,
                track.Alpha * _stopFadeAlphaMultiplier);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, track.ScrollSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, track.NoiseScale);
            mpb.SetFloat(ShaderRecipeRegistry.PropErosion, track.ErosionAmount);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, track.FlowStrength);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, track.FlowSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, track.DarkCoreContrast);
            ApplyCustomShapeBlockIfPresent(mpb, track.CustomShapeTexture, track.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, track.CustomShape2Texture, track.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, track.Name, track.HasCustomShader, track.CustomShaderParams, GetBakedFloorSurfaceWorldY(), track.HasZWriteOverride, track.ZWrite);
            track.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateDecalTrack(in BakedDecalTrack decal, float elapsedSeconds, MaterialPropertyBlock mpb) {
            if (decal.Renderer == null || decal.Transform == null) {
                return;
            }

            float trackDur = Mathf.Max(0.01f, decal.Duration);
            float aftermathDur = decal.Looping ? 0f : Mathf.Max(0f, decal.AftermathTailDuration);
            float totalDur = trackDur + aftermathDur;
            float localTime = elapsedSeconds - decal.StartTime;
            bool withinTime = decal.Looping || (localTime >= 0f && localTime <= totalDur);
            bool active = !_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);
            decal.Renderer.enabled = active;
            if (!active) {
                return;
            }

            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            float progressVal;

            if (!decal.Looping && aftermathDur > 0f && localTime > trackDur) {
                float aftermathU = Mathf.Clamp01((localTime - trackDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = decal.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, decal.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = FxCompiledInstance.ComputeAftermathFadeAlpha(decal.AlphaCurve, aftermathU);
                progressVal = decal.ProgressCurve != null ? decal.ProgressCurve.Evaluate(1f) : 1f;
            } else {
                norm = decal.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                    : Mathf.Clamp01(localTime / trackDur);

                scaleCurveVal = decal.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, decal.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = decal.AlphaCurve != null ? decal.AlphaCurve.Evaluate(norm) : 1f;
                progressVal = decal.ProgressCurve != null ? decal.ProgressCurve.Evaluate(norm) : norm;
            }

            float chargeScaleMul = Mathf.Max(MinBakedAxisScale, 1f + CurrentCharge * decal.ChargeScaleBoost);
            float worldScale = _scale * scaleCurveVal * chargeScaleMul;
            float dimX;
            float dimZ;
            if (decal.Shape == DecalShape.LineStrip) {
                dimX = decal.Radius * 2f * worldScale;
                dimZ = decal.Length * worldScale;
            } else {
                float diameter = decal.Radius * 2f * worldScale;
                dimX = diameter;
                dimZ = diameter;
            }

            const float projDepth = 1f;

            Transform floorAnchor = ResolveFloorPlaneAnchor();
            float floorLocalY = floorAnchor != null ? floorAnchor.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias : 0f;
            float floorSurfaceWorldY = floorAnchor != null ? floorAnchor.position.y - FxStudioPaths.FloorPlaneAnchorBias : transform.position.y;

            if (decal.ParentMotionIndex < 0) {
                bool tilted = Mathf.Abs(decal.LocalRotationEuler.x) > 1e-3f || Mathf.Abs(decal.LocalRotationEuler.z) > 1e-3f;
                Vector3 socketOffset = ResolveSocketLocalPosition(decal.Socket);
                float baseY = decal.SnapToFloor && !tilted ? floorLocalY : socketOffset.y;
                float yPos = baseY + decal.LocalOffset.y * _scale + (tilted ? 0f : decal.ElevationBias);
                decal.Transform.localPosition = new Vector3(
                    socketOffset.x + decal.LocalOffset.x * _scale,
                    yPos,
                    socketOffset.z + decal.LocalOffset.z * _scale);
            }

            decal.Transform.localScale = new Vector3(
                Mathf.Max(MinBakedAxisScale, dimX),
                projDepth,
                Mathf.Max(MinBakedAxisScale, dimZ));
            Quaternion baseDecalRot = Quaternion.Euler(decal.LocalRotationEuler);
            float spinLocalTime = Mathf.Max(0f, localTime);
            float decalSpinAngleY = decal.SpinDegPerSec * spinLocalTime;
            if (Mathf.Abs(decal.ChargeSpinBoost) > 1e-4f) {
                decalSpinAngleY += decal.ChargeSpinBoost * IntegrateChargeOverInterval(decal.StartTime, decal.StartTime + spinLocalTime);
            }

            decal.Transform.localRotation = Mathf.Abs(decalSpinAngleY) > 1e-5f
                ? baseDecalRot * Quaternion.Euler(0f, decalSpinAngleY, 0f)
                : baseDecalRot;

            float decalChargeHdr = Mathf.Max(0.05f, 1f + CurrentCharge * decal.ChargeHdrBoost);
            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                decal.HasExplicitColor,
                decal.ExplicitColor,
                decal.ColorHdrMultiplier,
                decal.ColorRole,
                decal.HdrMultiplier,
                decal.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier,
                decalChargeHdr,
                decalGroundRoleDefault: true);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, progressVal);
            mpb.SetVector(
                ShaderRecipeRegistry.PropDimensions,
                new Vector4(dimX, dimZ, dimX / Mathf.Max(0.01f, dimZ), 0f));
            mpb.SetFloat(ShaderRecipeRegistry.PropShapeType, (float)decal.Shape);
            mpb.SetFloat(ShaderRecipeRegistry.PropWipeMode, (float)decal.WipeMode);
            mpb.SetFloat(ShaderRecipeRegistry.PropRingRadius, 0.90f);
            mpb.SetFloat(ShaderRecipeRegistry.PropRingThickness, decal.RingThickness);
            mpb.SetFloat(ShaderRecipeRegistry.PropConeAngle, decal.ConeAngleDegrees * 0.5f * Mathf.Deg2Rad);
            mpb.SetFloat(ShaderRecipeRegistry.PropSoftness, decal.Softness);
            mpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, decal.NoiseScale);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, decal.DarkCoreContrast);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)decal.UvWrapMode);
            Vector2 tiling = decal.UvTiling.sqrMagnitude > 1e-6f ? decal.UvTiling : Vector2.one;
            mpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(tiling.x, tiling.y, decal.UvScrollSpeed.x, decal.UvScrollSpeed.y));
            mpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, decal.UvSwirlOrWarp);
            mpb.SetFloat(ShaderRecipeRegistry.PropAlphaCutoff, decal.AlphaCutoff);
            mpb.SetVector(ShaderRecipeRegistry.PropTightUvBounds, ResolveSafeTightUvBounds(decal.TightUvBounds));
            mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, 0f);

            ApplyCustomShapeBlockIfPresent(mpb, decal.CustomShapeTexture, decal.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, decal.CustomShape2Texture, decal.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, decal.Name, decal.HasCustomShader, decal.CustomShaderParams, floorSurfaceWorldY, decal.HasZWriteOverride, decal.ZWrite);
            decal.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateSlashTrack(in BakedSlashTrack slash, float elapsedSeconds, MaterialPropertyBlock mpb) {
            if (slash.Renderer == null || slash.Transform == null) {
                return;
            }

            float localTime = elapsedSeconds - slash.StartTime;
            bool withinTime = localTime >= 0f && localTime <= slash.Duration;
            bool active = !_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);
            slash.Renderer.enabled = active;
            if (!active) {
                return;
            }

            if (slash.ParentMotionIndex < 0 && slash.Socket != FxTrackSocket.DefaultRoot) {
                slash.Transform.localPosition = ResolveSocketLocalPosition(slash.Socket) + new Vector3(
                    slash.LocalOffset.x * _scale,
                    (slash.HeightOffset + slash.LocalOffset.y) * _scale,
                    slash.LocalOffset.z * _scale);
            }

            float norm = Mathf.Clamp01(localTime / Mathf.Max(0.01f, slash.Duration));
            float sweepEnd = slash.SweepProgressCurve != null
                ? Mathf.Clamp01(slash.SweepProgressCurve.Evaluate(norm))
                : norm;
            float trailSpan = Mathf.Clamp(slash.SweepTrailWidth > 0f ? slash.SweepTrailWidth : 0.55f, 0.05f, 0.95f);
            float sweepStart = Mathf.Clamp01(sweepEnd - trailSpan);
            float alphaCurve = slash.AlphaCurve != null ? slash.AlphaCurve.Evaluate(norm) : 1f;
            float scaleCurve = slash.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, slash.ScaleCurve.Evaluate(norm)) : 1f;

            slash.Transform.localScale = Vector3.one * (_scale * scaleCurve);

            Quaternion baseRot = Quaternion.Euler(
                slash.TiltAngleDegrees,
                slash.YawDegrees,
                slash.RollDegrees);
            float rx = slash.RotationCurveX != null ? slash.RotationCurveX.Evaluate(norm) : 0f;
            float ry = slash.RotationCurveY != null ? slash.RotationCurveY.Evaluate(norm) : 0f;
            float rz = slash.RotationCurveZ != null ? slash.RotationCurveZ.Evaluate(norm) : 0f;
            float slashDuration = Mathf.Max(0.01f, slash.Duration);
            float spinY = (slash.SpinAngleCurveY != null ? slash.SpinAngleCurveY.Evaluate(norm) : 0f) +
                          (slash.AngularSpeedCurveY != null
                              ? MotionSpec.IntegrateCurveNormalized(slash.AngularSpeedCurveY, norm) * slashDuration
                              : 0f);
            Vector3 dynamicEuler = new Vector3(rx, ry + spinY, rz) + slash.AngularVelocityEuler * Mathf.Max(0f, localTime);
            slash.Transform.localRotation = dynamicEuler.sqrMagnitude > 1e-8f
                ? baseRot * Quaternion.Euler(dynamicEuler)
                : baseRot;

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                slash.HasExplicitColor,
                slash.ExplicitColor,
                slash.ColorHdrMultiplier,
                slash.ColorRole,
                slash.HdrMultiplier,
                slash.Alpha * alphaCurve * _stopFadeAlphaMultiplier);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, slash.ScrollSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropErosion, slash.ErosionAmount);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, slash.SweepSoftness);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, slash.FlowStrength);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, slash.FlowSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, slash.DarkCoreContrast);
            ApplyCustomShapeBlockIfPresent(mpb, slash.CustomShapeTexture, slash.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, slash.CustomShape2Texture, slash.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, slash.Name, slash.HasCustomShader, slash.CustomShaderParams, GetBakedFloorSurfaceWorldY(), slash.HasZWriteOverride, slash.ZWrite);
            slash.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateTrailTrack(in BakedTrailTrack trail, float elapsedSeconds, MaterialPropertyBlock mpb) {
            TrailRenderer tr = trail.TrailRenderer;
            if (tr == null || trail.Transform == null) {
                return;
            }

            if (_isStopping && _stopFadeAlphaMultiplier <= 1e-4f) {
                tr.enabled = false;
                tr.Clear();
                return;
            }

            int samples = Mathf.Clamp(trail.DeterministicSampleCount, 4, 48);
            float trailWindow = Mathf.Max(0.02f, trail.TrailTime);

            float tTail;
            float tHead;
            if (trail.HasWindow && !_isLooping) {
                float winStart = trail.StartTime;
                float winEnd = trail.StartTime + Mathf.Max(0.02f, trail.Duration);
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
                bool loopOrbit = _isLooping &&
                                 (trail.MotionKind == TrailMotionKind.Orbit || trail.ParentMotionIndex >= 0);
                tHead = elapsedSeconds;
                tTail = loopOrbit ? (elapsedSeconds - trailWindow) : Mathf.Max(0f, elapsedSeconds - trailWindow);
            }

            tr.enabled = true;
            tr.Clear();
            Vector3 latestRootLocalPos = Vector3.zero;
            for (int i = 0; i < samples; i++) {
                float frac = i / (float)(samples - 1);
                float sampleT = Mathf.Lerp(tTail, tHead, frac);
                latestRootLocalPos = SampleBakedTrailPointInRootSpace(in trail, sampleT);
                tr.AddPosition(transform.TransformPoint(latestRootLocalPos));
            }

            if (trail.ParentMotionIndex < 0) {
                trail.Transform.localPosition = latestRootLocalPos;
            } else {
                trail.Transform.localPosition = trail.LocalOffset * _scale;
            }

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                trail.HasExplicitColor,
                trail.ExplicitColor,
                trail.ColorHdrMultiplier,
                trail.ColorRole,
                trail.HdrMultiplier,
                trail.Alpha * _stopFadeAlphaMultiplier);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, 0f);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, 1f);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, 0.12f);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, trail.FlowStrength);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, trail.FlowSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, trail.DarkCoreContrast);
            ApplyCustomShapeBlockIfPresent(mpb, trail.CustomShapeTexture, trail.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, trail.CustomShape2Texture, trail.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, trail.Name, trail.HasCustomShader, trail.CustomShaderParams, GetBakedFloorSurfaceWorldY(), trail.HasZWriteOverride, trail.ZWrite);
            tr.SetPropertyBlock(mpb);
        }

        private Vector3 SampleBakedTrailPointInRootSpace(in BakedTrailTrack track, float t) {
            if (track.ParentMotionIndex >= 0 && track.ParentMotionIndex < _motions.Count) {
                BakedMotionTrack m = _motions[track.ParentMotionIndex];
                Vector3 motionSocketOffset = ResolveSocketLocalPosition(m.Socket);
                Vector3 mPos = motionSocketOffset + MotionSpec.EvaluatePosition(
                    m.PathKind,
                    m.StartOffset,
                    m.Direction,
                    m.Distance,
                    m.Radius,
                    m.ArcHeight,
                    m.StartAngleDegrees,
                    m.ArcSpanDegrees,
                    m.AngularSpeed,
                    m.LocalRotationEuler,
                    m.StartTime,
                    m.Duration,
                    m.Looping,
                    m.ProgressCurve,
                    t,
                    _scale,
                    _duration,
                    out Vector3 tangent,
                    m.HelixTurns,
                    m.SplineWaypoints,
                    m.SplineClosed,
                    m.SpinAngleCurve,
                    m.AngularSpeedCurve);

                if (track.LocalOffset.sqrMagnitude > 1e-8f) {
                    Quaternion mRot = m.OrientAlongVelocity && tangent.sqrMagnitude > 1e-6f
                        ? Quaternion.LookRotation(tangent, Vector3.up)
                        : Quaternion.identity;
                    mPos += mRot * (track.LocalOffset * _scale);
                }

                return mPos;
            }

            return ResolveSocketLocalPosition(track.Socket) + SampleBakedTrailMotion(in track, t);
        }

        private Vector3 SampleBakedTrailMotion(in BakedTrailTrack track, float t) {
            float radius = track.MotionRadius * _scale;
            float y = track.HeightOffset * _scale;
            float winStart = track.HasWindow ? track.StartTime : 0f;
            float winDur = track.HasWindow ? Mathf.Max(0.01f, track.Duration) : Mathf.Max(0.01f, _duration);
            Quaternion tiltRot = track.LocalRotationEuler.sqrMagnitude > 1e-6f
                ? Quaternion.Euler(track.LocalRotationEuler)
                : Quaternion.identity;

            switch (track.MotionKind) {
                case TrailMotionKind.Orbit: {
                    float angle = t * track.MotionSpeed;
                    Vector3 rel = tiltRot * new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                    return new Vector3(rel.x, y + rel.y, rel.z);
                }
                case TrailMotionKind.SpiralUp: {
                    float angle = t * track.MotionSpeed;
                    float progress = Mathf.Clamp01((t - winStart) / winDur);
                    return new Vector3(
                        Mathf.Cos(angle) * radius * (1f - progress * 0.4f),
                        y + progress * 1.4f * _scale,
                        Mathf.Sin(angle) * radius * (1f - progress * 0.4f));
                }
                case TrailMotionKind.ArcSweep: {
                    float progress = Mathf.Clamp01((t - winStart) / winDur);
                    float halfArc = track.ArcSpanDegrees * 0.5f;
                    float deg = Mathf.Lerp(-halfArc, halfArc, progress);
                    float rad = deg * Mathf.Deg2Rad;
                    Vector3 rel = tiltRot * new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
                    return new Vector3(rel.x, y + rel.y, rel.z);
                }
                case TrailMotionKind.ForwardRay: {
                    float progress = Mathf.Clamp01((t - winStart) / winDur);
                    return new Vector3(0f, y, progress * track.ForwardDistance * _scale);
                }
                default:
                    return Vector3.zero;
            }
        }

        private void EvaluateShieldTrack(
            int index,
            in BakedShieldTrack shield,
            float elapsedSeconds,
            float normalizedTime,
            MaterialPropertyBlock mpb) {
            if (shield.Renderer == null || shield.Transform == null) {
                _shieldEvalActive[index] = false;
                return;
            }

            if (_isStopping && shield.HideOnStopEmitting) {
                shield.Renderer.enabled = false;
                _shieldEvalActive[index] = false;
                return;
            }

            bool hasWindow = shield.Duration > 0f;
            float localTime = hasWindow ? (elapsedSeconds - shield.StartTime) : elapsedSeconds;
            float trackDur = hasWindow ? Mathf.Max(0.01f, shield.Duration) : _duration;
            bool inWindow = !hasWindow || _isLooping || (localTime >= 0f && localTime <= trackDur);
            bool active = !_isStopping ? inWindow : (_stopFadeAlphaMultiplier > 1e-4f && inWindow);
            if (!active) {
                shield.Renderer.enabled = false;
                _shieldEvalActive[index] = false;
                return;
            }

            float progress = hasWindow
                ? (_isLooping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                    : Mathf.Clamp01(localTime / trackDur))
                : normalizedTime;

            shield.Renderer.enabled = true;
            float scaleCurve = shield.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, shield.ScaleCurve.Evaluate(progress)) : 1f;
            float alphaCurve = shield.AlphaCurve != null ? shield.AlphaCurve.Evaluate(progress) : 1f;
            float finalAlpha = shield.Alpha * alphaCurve * _stopFadeAlphaMultiplier;

            _shieldEvalActive[index] = true;
            _shieldEvalAlpha[index] = finalAlpha;
            _shieldEvalLocalTime[index] = localTime;

            if (shield.ParentMotionIndex < 0 && shield.Socket != FxTrackSocket.DefaultRoot) {
                shield.Transform.localPosition = ResolveSocketLocalPosition(shield.Socket) + shield.LocalOffset * _scale;
            }

            float diameter = Mathf.Max(MinBakedAxisScale, shield.Radius * 2f * _scale * scaleCurve);
            shield.Transform.localScale = new Vector3(diameter, diameter, diameter);

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                shield.HasExplicitColor,
                shield.ExplicitColor,
                shield.ColorHdrMultiplier,
                shield.ColorRole,
                shield.HdrMultiplier,
                finalAlpha);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, progress);
            mpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, shield.FresnelPower);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, shield.PulseSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, shield.ContactRimWidth);
            mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, 2f);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)shield.UvWrapMode);
            Vector2 tiling = shield.UvTiling.sqrMagnitude > 1e-6f ? shield.UvTiling : Vector2.one;
            mpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(tiling.x, tiling.y, shield.UvScrollSpeed.x, shield.UvScrollSpeed.y));
            mpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, shield.UvSwirlOrWarp);

            float floorSurfaceY = GetBakedFloorSurfaceWorldY();
            ApplyCustomShapeBlockIfPresent(mpb, shield.CustomShapeTexture, shield.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, shield.CustomShape2Texture, shield.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, shield.Name, shield.HasCustomShader, shield.CustomShaderParams, floorSurfaceY, shield.HasZWriteOverride, shield.ZWrite);
            shield.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateBeamTrack(in BakedBeamTrack beam, int index, float elapsedSeconds, MaterialPropertyBlock mpb) {
            if (beam.Renderer == null || beam.Transform == null || _beamBuffers == null || _runtimeBeamMeshes == null) {
                return;
            }

            float localTime = elapsedSeconds - beam.StartTime;
            bool withinTime = beam.Looping || (localTime >= 0f && localTime <= beam.Duration);
            bool active = !_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);
            beam.Renderer.enabled = active;
            if (!active) {
                return;
            }

            float trackDur = Mathf.Max(0.01f, beam.Duration);
            float norm = beam.Looping
                ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                : Mathf.Clamp01(localTime / trackDur);

            Vector3 localA;
            Vector3 localB;
            Transform beamParent = beam.Transform.parent;
            if (_hasEndpointOverride && beamParent != null) {
                localA = beamParent.InverseTransformPoint(_overrideWorldStart);
                localB = beamParent.InverseTransformPoint(_overrideWorldEnd);
            } else {
                Vector3 defaultSocketOffset = beam.ParentMotionIndex < 0 ? ResolveSocketLocalPosition(beam.Socket) : Vector3.zero;
                localA = beam.HasAttachedStart
                    ? ResolveAttachedBakedBeamEndpointLocal(beam.StartMotionIndex, beam.StartSocket, beam.ParentMotionIndex, beamParent)
                    : (defaultSocketOffset + beam.StartPoint * _scale);
                localB = beam.HasAttachedEnd
                    ? ResolveAttachedBakedBeamEndpointLocal(beam.EndMotionIndex, beam.EndSocket, beam.ParentMotionIndex, beamParent)
                    : (defaultSocketOffset + beam.EndPoint * _scale);
            }

            uint flickerStep = beam.FlickerHz > 0.01f
                ? (uint)Mathf.FloorToInt(Mathf.Max(0f, elapsedSeconds) * beam.FlickerHz)
                : 0u;
            uint stepSeed = FxRng.ForkSeed(_activeSeed, beam.TrackSalt ^ (flickerStep * 0x9E3779B9u));

            FxBeamMeshGenerator.GenerateIntoMesh(
                _runtimeBeamMeshes[index],
                _beamBuffers[index],
                localA,
                localB,
                beam.JitterRadius,
                beam.Jaggedness,
                beam.ArcHeight,
                beam.PinEnds,
                beam.RadiusEnvelopeCurve,
                beam.StartWidth,
                beam.EndWidth,
                beam.WidthCurve,
                beam.BranchLengthRatio,
                beam.BranchRadiusScale,
                _scale,
                stepSeed,
                uploadTopology: false,
                useCubicBezier: beam.UseCubicBezier,
                bezierControlA: beam.BezierControlA,
                bezierControlB: beam.BezierControlB,
                waveSineAmp: beam.WaveSineAmp,
                waveSineFreq: beam.WaveSineFreq,
                waveSineSpeed: beam.WaveSineSpeed,
                elapsedSeconds: elapsedSeconds);

            float alphaCurveVal = beam.AlphaCurve != null ? beam.AlphaCurve.Evaluate(norm) : 1f;
            float sweepEnd = beam.SweepProgressCurve != null ? Mathf.Clamp01(beam.SweepProgressCurve.Evaluate(norm)) : 1f;
            float sweepStart = beam.TailProgressCurve != null ? Mathf.Clamp01(beam.TailProgressCurve.Evaluate(norm)) : 0f;

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                beam.HasExplicitColor,
                beam.ExplicitColor,
                beam.ColorHdrMultiplier,
                beam.ColorRole,
                beam.HdrMultiplier,
                beam.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, beam.SweepSoftness);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, beam.DarkCoreContrast);
            ApplyCustomShapeBlockIfPresent(mpb, beam.CustomShapeTexture, beam.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, beam.CustomShape2Texture, beam.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, beam.Name, beam.HasCustomShader, beam.CustomShaderParams, GetBakedFloorSurfaceWorldY(), beam.HasZWriteOverride, beam.ZWrite);
            beam.Renderer.SetPropertyBlock(mpb);
        }

        private Vector3 ResolveAttachedBakedBeamEndpointLocal(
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
                return beamParent.InverseTransformPoint(transform.TransformPoint(rootLocal));
            }

            return rootLocal;
        }

        private void EvaluateMesh3DTrack(
            int index,
            in BakedMesh3DTrack mesh3D,
            float elapsedSeconds,
            MaterialPropertyBlock mpb) {
            if (mesh3D.Renderer == null || mesh3D.Transform == null) {
                _mesh3DEvalActive[index] = false;
                return;
            }

            float trackDur = Mathf.Max(0.01f, mesh3D.Duration);
            float aftermathDur = mesh3D.Looping ? 0f : Mathf.Max(0f, mesh3D.AftermathTailDuration);
            float totalDur = trackDur + aftermathDur;
            float localTime = elapsedSeconds - mesh3D.StartTime;
            bool withinTime = mesh3D.Looping || (localTime >= 0f && localTime <= totalDur);
            bool active = !(_isStopping && mesh3D.HideOnStopEmitting) &&
                          (!_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime));
            mesh3D.Renderer.enabled = active;
            _mesh3DEvalActive[index] = active;
            if (!active && !mesh3D.HasMeshChildren) {
                return;
            }

            bool isChildMesh = mesh3D.HasParentMesh && mesh3D.ParentMeshIndex >= 0;
            float evalLocalTime = active ? localTime : Mathf.Clamp(localTime, 0f, totalDur);
            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            float sinkOffsetY = 0f;

            if (!mesh3D.Looping && aftermathDur > 0f && evalLocalTime > trackDur) {
                float aftermathU = Mathf.Clamp01((evalLocalTime - trackDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = mesh3D.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, mesh3D.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = FxCompiledInstance.ComputeAftermathFadeAlpha(mesh3D.AlphaCurve, aftermathU);
                if (mesh3D.AftermathSinkIntoGround) {
                    float sinkScale = isChildMesh ? 1f : _scale;
                    float sinkDepth = Mathf.Max(0.5f, mesh3D.BaseScale3D.y) * sinkScale * 1.15f;
                    sinkOffsetY = -sinkDepth * (aftermathU * aftermathU);
                }
            } else {
                norm = mesh3D.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, evalLocalTime), trackDur) / trackDur
                    : Mathf.Clamp01(evalLocalTime / trackDur);
                scaleCurveVal = mesh3D.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, mesh3D.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = mesh3D.AlphaCurve != null ? mesh3D.AlphaCurve.Evaluate(norm) : 1f;
            }

            float sx = mesh3D.ScaleCurveX != null ? Mathf.Max(MinBakedAxisScale, mesh3D.ScaleCurveX.Evaluate(norm)) : 1f;
            float sy = mesh3D.ScaleCurveY != null ? Mathf.Max(MinBakedAxisScale, mesh3D.ScaleCurveY.Evaluate(norm)) : 1f;
            float sz = mesh3D.ScaleCurveZ != null ? Mathf.Max(MinBakedAxisScale, mesh3D.ScaleCurveZ.Evaluate(norm)) : 1f;
            var curveScale3D = new Vector3(sx, sy, sz);

            float rx = mesh3D.RotationCurveX != null ? mesh3D.RotationCurveX.Evaluate(norm) : 0f;
            float ry = mesh3D.RotationCurveY != null ? mesh3D.RotationCurveY.Evaluate(norm) : 0f;
            float rz = mesh3D.RotationCurveZ != null ? mesh3D.RotationCurveZ.Evaluate(norm) : 0f;
            var curveRotEuler = new Vector3(rx, ry, rz);

            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float spinVariantMul = Mathf.Lerp(1f, _variantScale, 0.55f);
            float chargeScaleMul = Mathf.Max(MinBakedAxisScale, 1f + CurrentCharge * mesh3D.ChargeScaleBoost);
            float inheritedScaleFactor = isChildMesh ? 1f : (_scale * sizeVariantMul);
            float offsetScaleFactor = isChildMesh ? 1f : _scale;

            Vector3 baseScaleForPivot = mesh3D.BaseScale3D * inheritedScaleFactor;
            Vector3 finalScale = Vector3.Scale(mesh3D.BaseScale3D, curveScale3D) * (inheritedScaleFactor * scaleCurveVal * chargeScaleMul);
            finalScale.x = Mathf.Max(MinBakedAxisScale, finalScale.x);
            finalScale.y = Mathf.Max(MinBakedAxisScale, finalScale.y);
            finalScale.z = Mathf.Max(MinBakedAxisScale, finalScale.z);

            float spinLocalTime = Mathf.Max(0f, evalLocalTime);
            float spinY = (mesh3D.SpinAngleCurveY != null ? mesh3D.SpinAngleCurveY.Evaluate(norm) : 0f) +
                          (mesh3D.AngularSpeedCurveY != null
                              ? MotionSpec.IntegrateCurveNormalized(mesh3D.AngularSpeedCurveY, norm) * trackDur
                              : 0f);
            Vector3 meshEuler = mesh3D.LocalRotationEuler +
                                new Vector3(curveRotEuler.x, curveRotEuler.y + spinY, curveRotEuler.z) +
                                mesh3D.AngularVelocityEuler * (spinLocalTime * spinVariantMul);
            if (Mathf.Abs(mesh3D.ChargeSpinBoost) > 1e-4f) {
                float chargeSpinDeg = mesh3D.ChargeSpinBoost * IntegrateChargeOverInterval(mesh3D.StartTime, mesh3D.StartTime + spinLocalTime);
                if (mesh3D.Billboard) {
                    meshEuler.z += chargeSpinDeg;
                } else {
                    meshEuler.y += chargeSpinDeg;
                }
            }

            Quaternion finalRot = mesh3D.Billboard ? Quaternion.identity : Quaternion.Euler(meshEuler);

            Vector3 socketOffset = (!isChildMesh && mesh3D.ParentMotionIndex < 0)
                ? ResolveSocketLocalPosition(mesh3D.Socket)
                : Vector3.zero;
            Vector3 anchorPos = socketOffset + mesh3D.LocalOffset * offsetScaleFactor + new Vector3(0f, sinkOffsetY, 0f);
            if (mesh3D.PivotOffset.sqrMagnitude > 1e-8f) {
                Quaternion baseRot = mesh3D.Billboard ? Quaternion.identity : Quaternion.Euler(mesh3D.LocalRotationEuler);
                Vector3 pivotLocal = anchorPos + baseRot * Vector3.Scale(mesh3D.PivotOffset, baseScaleForPivot);
                mesh3D.Transform.localPosition = pivotLocal + finalRot * Vector3.Scale(-mesh3D.PivotOffset, finalScale);
            } else {
                mesh3D.Transform.localPosition = anchorPos;
            }

            mesh3D.Transform.localRotation = finalRot;
            mesh3D.Transform.localScale = finalScale;

            if (!active) {
                return;
            }

            float finalAlpha = mesh3D.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            _mesh3DEvalAlpha[index] = finalAlpha;
            _mesh3DEvalLocalTime[index] = localTime;

            float sweepEnd = mesh3D.SweepProgressCurve != null ? Mathf.Clamp01(mesh3D.SweepProgressCurve.Evaluate(norm)) : 1f;
            float sweepStart = mesh3D.TailProgressCurve != null ? Mathf.Clamp01(mesh3D.TailProgressCurve.Evaluate(norm)) : 0f;
            float sweepSoftness = mesh3D.SweepSoftness > 1e-4f ? mesh3D.SweepSoftness : 0.06f;

            float floorSurfaceWorldY = GetBakedFloorSurfaceWorldY();
            bool effectiveTwoSided = mesh3D.TwoSided;
            float billboardMode = !mesh3D.Billboard
                ? 0f
                : (mesh3D.Shape == Mesh3DShape.PlanarDisc && !mesh3D.HasCustomMesh3D ? 2f : 1f);
            float billboardRollRad = mesh3D.Billboard ? meshEuler.z * Mathf.Deg2Rad : 0f;

            float meshChargeHdr = Mathf.Max(0.05f, 1f + CurrentCharge * mesh3D.ChargeHdrBoost);
            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                mesh3D.HasExplicitColor,
                mesh3D.ExplicitColor,
                mesh3D.ColorHdrMultiplier,
                mesh3D.ColorRole,
                mesh3D.HdrMultiplier,
                finalAlpha,
                meshChargeHdr,
                setGroundTint: true);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            mpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, mesh3D.FresnelPower);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeedU, mesh3D.ScrollSpeedU);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, mesh3D.ScrollSpeedV);
            mpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, mesh3D.NoiseScale);
            mpb.SetFloat(ShaderRecipeRegistry.PropErosion, mesh3D.ErosionAmount);
            mpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, mesh3D.DepthFadeDistance);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, mesh3D.FlowStrength);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, mesh3D.FlowSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, mesh3D.DarkCoreContrast);
            mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, effectiveTwoSided ? 0f : 2f);
            mpb.SetFloat(ShaderRecipeRegistry.PropBillboardMode, billboardMode);
            mpb.SetFloat(ShaderRecipeRegistry.PropBillboardRoll, billboardRollRad);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)mesh3D.UvWrapMode);
            Vector2 tiling = mesh3D.UvTiling.sqrMagnitude > 1e-6f ? mesh3D.UvTiling : Vector2.one;
            mpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(tiling.x, tiling.y, mesh3D.UvScrollSpeed.x, mesh3D.UvScrollSpeed.y));
            mpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, mesh3D.UvSwirlOrWarp);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoftness);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, (float)mesh3D.RevealClipAxis);

            ApplyCustomShapeBlockIfPresent(mpb, mesh3D.CustomShapeTexture, mesh3D.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, mesh3D.CustomShape2Texture, mesh3D.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, mesh3D.Name, mesh3D.HasCustomShader, mesh3D.CustomShaderParams, floorSurfaceWorldY, mesh3D.HasZWriteOverride, mesh3D.ZWrite);
            mesh3D.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateMeshArrayTrack(
            int arrayIndex,
            in BakedMeshArrayTrack array,
            float elapsedSeconds,
            MaterialPropertyBlock mpb) {
            TrackArraySpec spec = array.Spec;
            if (spec == null || array.ElementTransforms == null || array.ElementRenderers == null) {
                return;
            }

            if (_isStopping && spec.HideOnStopEmitting) {
                DisableBakedMeshArrayRenderers(in array);
                return;
            }

            int count = Mathf.Clamp(
                spec.Count,
                1,
                Mathf.Min(array.ElementTransforms.Length, array.ElementRenderers.Length));
            float defaultDur = Mathf.Max(0.01f, _duration);
            float itemDur = Mathf.Max(
                0.01f,
                spec.ItemDuration > 0f ? spec.ItemDuration : (spec.Duration > 0f ? spec.Duration : defaultDur));
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalItemDur = itemDur + aftermathDur;

            float spinVariantMul = Mathf.Lerp(1f, _variantScale, 0.55f);
            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float hdrVariantBoost = Mathf.Lerp(1f, _variantScale, 0.25f);

            Vector3 socketOffset = array.ParentMotionIndex < 0
                ? ResolveSocketLocalPosition(spec.Socket)
                : Vector3.zero;
            Transform floorAnchor = ResolveFloorPlaneAnchor();
            float floorLocalY = floorAnchor != null ? floorAnchor.localPosition.y - FxStudioPaths.FloorPlaneAnchorBias : 0f;
            float floorSurfaceWorldY = floorAnchor != null ? floorAnchor.position.y - FxStudioPaths.FloorPlaneAnchorBias : transform.position.y;

            Bounds localMeshBounds = array.LocalMeshBounds.size.sqrMagnitude > 1e-8f
                ? array.LocalMeshBounds
                : new Bounds(Vector3.zero, Vector3.one);
            bool hasVariantBounds = array.VariantLocalMeshBounds != null && array.VariantLocalMeshBounds.Length > 1;
            int variantCount = hasVariantBounds ? array.VariantLocalMeshBounds.Length : 1;

            Vector3[] scatterPositions = null;
            if (spec.LayoutKind == ArrayLayoutKind.ScatterDisc) {
                if (_arrayScatterPositions == null || _arrayScatterPositions.Length != _meshArrays.Count) {
                    _arrayScatterPositions = new Vector3[_meshArrays.Count][];
                    _arrayScatterSeeds = new uint[_meshArrays.Count];
                }

                if (_arrayScatterPositions[arrayIndex] == null ||
                    _arrayScatterPositions[arrayIndex].Length != count ||
                    _arrayScatterSeeds[arrayIndex] != _activeSeed) {
                    _arrayScatterPositions[arrayIndex] = FxCompiledInstance.ComputeScatterDiscPositions(
                        in spec,
                        count,
                        _activeSeed,
                        array.TrackSalt);
                    _arrayScatterSeeds[arrayIndex] = _activeSeed;
                }

                scatterPositions = _arrayScatterPositions[arrayIndex];
            }

            bool isBilateralLine = spec.LayoutKind == ArrayLayoutKind.Line && spec.BilateralPairs;
            int pairCount = isBilateralLine ? Mathf.Max(1, (count + 1) / 2) : count;
            int staggerCount = isBilateralLine ? pairCount : count;
            float sweepSoft = spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f;
            bool hasCaps = spec.HasPeakHoldCap &&
                           array.CapElementTransforms != null &&
                           array.CapElementRenderers != null;
            bool hasCustomShader = array.HasCustomShader || !string.IsNullOrEmpty(spec.CustomShaderName);
            bool capHasCustomShader = array.CapHasCustomShader || hasCustomShader || !string.IsNullOrEmpty(spec.PeakHoldCapCustomShaderName);
            bool effectiveTwoSided = spec.TwoSided;
            bool? zWriteOverride = spec.ZWriteOverride;
            float capTrackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;

            for (int i = 0; i < count; i++) {
                Transform elemTrans = array.ElementTransforms[i];
                MeshRenderer elemRend = array.ElementRenderers[i];
                if (elemTrans == null || elemRend == null) {
                    continue;
                }

                int layoutIdx = isBilateralLine ? (i / 2) : i;
                int staggerIdx = spec.ReverseStagger ? (staggerCount - 1 - layoutIdx) : layoutIdx;
                float itemStart = FxCompiledInstance.ComputeArrayItemStartTime(in spec, staggerIdx, staggerCount);
                float localTime = elapsedSeconds - itemStart;

                bool withinItemTime = spec.Looping
                    ? localTime >= 0f
                    : (localTime >= 0f && localTime <= totalItemDur);
                bool itemActive = !_isStopping
                    ? withinItemTime
                    : (_stopFadeAlphaMultiplier > 1e-4f && withinItemTime);

                if (!itemActive) {
                    elemRend.enabled = false;
                    if (hasCaps && i < array.CapElementRenderers.Length && array.CapElementRenderers[i] != null) {
                        array.CapElementRenderers[i].enabled = false;
                    }

                    continue;
                }

                FxCompiledInstance.EvaluateArrayElementTiming(
                    in spec,
                    localTime,
                    itemDur,
                    aftermathDur,
                    _scale,
                    out float norm,
                    out float scaleCurveVal,
                    out float alphaCurveVal,
                    out float sinkOffsetY);

                int variantIdx = hasVariantBounds
                    ? FxCompiledInstance.GetItemVariantIndex(in spec, i, variantCount, _activeSeed, array.TrackSalt)
                    : 0;
                Bounds elemLocalBounds = hasVariantBounds
                    ? array.VariantLocalMeshBounds[variantIdx]
                    : localMeshBounds;

                float itemNormU = count > 1 ? i / (float)(count - 1) : 0f;
                FxCompiledInstance.EvaluateArrayElementTransform(
                    in spec,
                    i,
                    count,
                    layoutIdx,
                    pairCount,
                    itemNormU,
                    isBilateralLine,
                    norm,
                    localTime,
                    elapsedSeconds,
                    scaleCurveVal * Mathf.Max(MinBakedAxisScale, 1f + CurrentCharge * spec.ChargeScaleBoost),
                    sinkOffsetY,
                    _scale,
                    sizeVariantMul,
                    spinVariantMul,
                    _activeSeed,
                    array.TrackSalt,
                    socketOffset,
                    floorLocalY,
                    in elemLocalBounds,
                    out Vector3 localPos,
                    out Quaternion localRot,
                    out Vector3 localScale,
                    scatterPositions);

                if (spec.AftermathRumbleLeadInSeconds > 1e-5f) {
                    localPos += FxCompiledInstance.EvaluateArrayAftermathRumble(
                        in spec,
                        i,
                        localTime,
                        itemDur,
                        elapsedSeconds,
                        _scale,
                        _activeSeed,
                        array.TrackSalt);
                }

                if (Mathf.Abs(spec.ChargeSpinBoost) > 1e-4f) {
                    float chargeSpinDeg = spec.ChargeSpinBoost * IntegrateChargeOverInterval(itemStart, elapsedSeconds);
                    localRot *= Quaternion.Euler(0f, chargeSpinDeg, 0f);
                }

                FxPalette effectivePalette = _hasPalette ? _palette : FxContext.NeutralPalette;
                Color elemTint = FxCompiledInstance.EvaluateArrayPerItemColor(in spec, in effectivePalette, itemNormU, out bool usesPerItemColor);
                float finalAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
                var packedColor = new Vector4(elemTint.r, elemTint.g, elemTint.b, elemTint.a * finalAlpha);
                var packedData = new Vector4(norm, usesPerItemColor ? 1f : 0f, itemNormU, 1f);

                elemTrans.localPosition = localPos;
                elemTrans.localRotation = localRot;
                elemTrans.localScale = localScale;
                elemRend.enabled = true;

                float arrayChargeHdr = Mathf.Max(0.05f, 1f + CurrentCharge * spec.ChargeHdrBoost);
                mpb.Clear();
                ApplyBakedTrackColorBlock(
                    mpb,
                    spec.HasExplicitColor,
                    spec.ExplicitColor,
                    spec.ColorHdrMultiplier,
                    spec.ColorRole,
                    spec.HdrMultiplier,
                    1f,
                    hdrVariantBoost * arrayChargeHdr,
                    setGroundTint: true);

                mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, effectiveTwoSided ? 0f : 2f);
                mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
                mpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, packedColor);
                mpb.SetVector(ShaderRecipeRegistry.PropInstanceData, packedData);

                if (spec.SweepProgressCurve != null || spec.TailProgressCurve != null) {
                    float sweepEnd = spec.SweepProgressCurve != null ? Mathf.Clamp01(spec.SweepProgressCurve.Evaluate(norm)) : 1f;
                    float sweepStart = spec.TailProgressCurve != null ? Mathf.Clamp01(spec.TailProgressCurve.Evaluate(norm)) : 0f;
                    mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
                    mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
                    mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoft);
                    mpb.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, (float)spec.RevealClipAxis);
                }

                ApplyCustomShapeBlockIfPresent(mpb, array.CustomShapeTexture, spec.ShapeAccentStrength);
                ApplyCustomShape2BlockIfPresent(mpb, array.CustomShape2Texture, spec.Shape2AccentStrength);
                ApplyBakedCustomShaderProps(mpb, spec.Name, hasCustomShader, spec.CustomShaderParams, floorSurfaceWorldY, zWriteOverride.HasValue, zWriteOverride ?? false);
                elemRend.SetPropertyBlock(mpb);

                if (hasCaps && i < array.CapElementTransforms.Length && i < array.CapElementRenderers.Length) {
                    Transform capTrans = array.CapElementTransforms[i];
                    MeshRenderer capRend = array.CapElementRenderers[i];
                    if (capTrans != null && capRend != null) {
                        EvaluateBakedPeakHoldCapTransform(
                            in spec,
                            i,
                            count,
                            layoutIdx,
                            pairCount,
                            itemNormU,
                            isBilateralLine,
                            itemDur,
                            aftermathDur,
                            localTime,
                            elapsedSeconds,
                            _scale,
                            sizeVariantMul,
                            spinVariantMul,
                            _activeSeed,
                            array.TrackSalt,
                            socketOffset,
                            floorLocalY,
                            in elemLocalBounds,
                            localPos,
                            localRot,
                            localScale,
                            scatterPositions,
                            out Vector3 capLocalPos,
                            out Quaternion capLocalRot,
                            out Vector3 capLocalScale);

                        capTrans.localPosition = capLocalPos;
                        capTrans.localRotation = capLocalRot;
                        capTrans.localScale = capLocalScale;
                        capRend.enabled = true;

                        Color capCol = spec.PeakHoldCapColor;
                        float capHdr = Mathf.Max(1.6f, EffectivePaletteHdr * capTrackHdrMul * 1.15f * hdrVariantBoost);
                        mpb.Clear();
                        if (_hasPalette && _drivePaletteFromAnimator) {
                            ShaderRecipeRegistry.ApplyPaletteToBlock(mpb, in _palette, 1f);
                        } else if (!_hasPalette) {
                            ShaderRecipeRegistry.ApplyNoPaletteToBlock(mpb, capHdr, 1f);
                        } else {
                            mpb.SetFloat(ShaderRecipeRegistry.PropAlpha, 1f);
                        }

                        mpb.SetColor(ShaderRecipeRegistry.PropCoreColor, Color.Lerp(capCol, Color.white, 0.45f));
                        mpb.SetColor(ShaderRecipeRegistry.PropMidColor, capCol);
                        mpb.SetColor(ShaderRecipeRegistry.PropEdgeColor, capCol * 0.45f);
                        mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                        mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, capHdr);
                        mpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, new Vector4(capCol.r, capCol.g, capCol.b, capCol.a * finalAlpha));
                        mpb.SetVector(ShaderRecipeRegistry.PropInstanceData, new Vector4(norm, 1f, itemNormU, 1f));
                        ApplyBakedCustomShaderProps(
                            mpb,
                            spec.Name,
                            capHasCustomShader,
                            spec.CustomShaderParams,
                            floorSurfaceWorldY,
                            zWriteOverride.HasValue,
                            zWriteOverride ?? false);
                        capRend.SetPropertyBlock(mpb);
                    }
                }
            }

            if (spec.HasItemRibbonTrail &&
                array.RibbonRenderer != null &&
                array.RibbonTransform != null &&
                _arrayRibbonBuffers != null &&
                _runtimeArrayRibbonMeshes != null &&
                arrayIndex >= 0 &&
                arrayIndex < _arrayRibbonBuffers.Length) {
                FxArrayRibbonBatchBuffer ribbonBuffer = _arrayRibbonBuffers[arrayIndex];
                Mesh ribbonMesh = _runtimeArrayRibbonMeshes[arrayIndex];
                if (ribbonBuffer != null && ribbonMesh != null) {
                    FxPalette ribbonPalette = _hasPalette ? _palette : FxContext.NeutralPalette;
                    bool ribbonVisible = ribbonBuffer.RebuildBatchMesh(
                        ribbonMesh,
                        array.RibbonTransform,
                        in spec,
                        in ribbonPalette,
                        elapsedSeconds,
                        defaultDur,
                        _scale,
                        sizeVariantMul,
                        spinVariantMul,
                        _activeSeed,
                        array.TrackSalt,
                        socketOffset,
                        floorLocalY,
                        in localMeshBounds,
                        stopFadeAlphaMultiplier: _stopFadeAlphaMultiplier,
                        isPreviewMode: !Application.isPlaying,
                        precomputedScatterPositions: scatterPositions);

                    array.RibbonRenderer.enabled = ribbonVisible;
                    if (ribbonVisible) {
                        FxCompiledInstance.ApplyArrayItemRibbonMpb(
                            array.RibbonRenderer,
                            mpb,
                            in spec,
                            in ribbonPalette,
                            elapsedSeconds,
                            hdrVariantBoost,
                            stopFadeAlphaMultiplier: _stopFadeAlphaMultiplier,
                            array.ItemRibbonHasCustomShader ? spec.ItemRibbonCustomShaderName : string.Empty,
                            floorSurfaceWorldY,
                            CurrentChannels,
                            hasPalette: _hasPalette);
                        if (array.ItemRibbonHasCustomShader && _uniformBindings != null && _uniformBindings.Count > 0) {
                            ApplyBakedUserUniformsToBlock(mpb, spec.Name);
                            array.RibbonRenderer.SetPropertyBlock(mpb);
                        }
                    }
                }
            }

            EvaluateBakedArrayImpactEffects(in array, elapsedSeconds, hdrVariantBoost, floorLocalY, floorSurfaceWorldY, mpb);
        }

        private static void DisableBakedMeshArrayRenderers(in BakedMeshArrayTrack array) {
            if (array.ElementRenderers != null) {
                for (int i = 0; i < array.ElementRenderers.Length; i++) {
                    if (array.ElementRenderers[i] != null) {
                        array.ElementRenderers[i].enabled = false;
                    }
                }
            }

            if (array.CapElementRenderers != null) {
                for (int i = 0; i < array.CapElementRenderers.Length; i++) {
                    if (array.CapElementRenderers[i] != null) {
                        array.CapElementRenderers[i].enabled = false;
                    }
                }
            }

            if (array.RibbonRenderer != null) {
                array.RibbonRenderer.enabled = false;
            }

            if (array.ImpactShockwaveRenderers != null) {
                for (int i = 0; i < array.ImpactShockwaveRenderers.Length; i++) {
                    if (array.ImpactShockwaveRenderers[i] != null) {
                        array.ImpactShockwaveRenderers[i].enabled = false;
                    }
                }
            }

            if (array.ImpactLightPool != null) {
                for (int l = 0; l < array.ImpactLightPool.Length; l++) {
                    if (array.ImpactLightPool[l] != null) {
                        array.ImpactLightPool[l].enabled = false;
                    }
                }
            }
        }

        private static void EvaluateBakedPeakHoldCapTransform(
            in TrackArraySpec spec,
            int index,
            int count,
            int layoutIdx,
            int pairCount,
            float itemNormU,
            bool isBilateralLine,
            float itemDur,
            float aftermathDur,
            float localTime,
            float elapsedSeconds,
            float blueprintScale,
            float sizeVariantMul,
            float spinVariantMul,
            uint baseSeed,
            uint trackSalt,
            Vector3 socketOffset,
            float floorLocalY,
            in Bounds localMeshBounds,
            Vector3 currentElemLocalPos,
            Quaternion currentElemLocalRot,
            Vector3 currentElemLocalScale,
            Vector3[] scatterPositions,
            out Vector3 outCapLocalPos,
            out Quaternion outCapLocalRot,
            out Vector3 outCapLocalScale) {
            Matrix4x4 currMat = Matrix4x4.TRS(currentElemLocalPos, currentElemLocalRot, currentElemLocalScale);
            Bounds currBounds = TransformBakedLocalBounds(in localMeshBounds, in currMat);
            float bestTopY = currBounds.max.y;

            float fallSpeed = Mathf.Max(0f, spec.PeakHoldCapFallSpeed) * blueprintScale;
            if (localTime > 1e-4f) {
                float lookback = fallSpeed > 1e-4f
                    ? Mathf.Min(localTime, Mathf.Clamp(3.0f * blueprintScale / Mathf.Max(0.25f, fallSpeed), 0.25f, 1.8f))
                    : Mathf.Min(localTime, 1.2f);
                const int sampleSteps = 12;

                for (int s = 1; s <= sampleSteps; s++) {
                    float age = lookback * (s / (float)sampleSteps);
                    float pastLocalTime = localTime - age;
                    if (pastLocalTime < 0f) {
                        continue;
                    }

                    float pastElapsed = elapsedSeconds - age;
                    FxCompiledInstance.EvaluateArrayElementTiming(
                        in spec,
                        pastLocalTime,
                        itemDur,
                        aftermathDur,
                        blueprintScale,
                        out float pastNorm,
                        out float pastScaleCurveVal,
                        out _,
                        out float pastSinkOffsetY);

                    FxCompiledInstance.EvaluateArrayElementTransform(
                        in spec,
                        index,
                        count,
                        layoutIdx,
                        pairCount,
                        itemNormU,
                        isBilateralLine,
                        pastNorm,
                        pastLocalTime,
                        pastElapsed,
                        pastScaleCurveVal,
                        pastSinkOffsetY,
                        blueprintScale,
                        sizeVariantMul,
                        spinVariantMul,
                        baseSeed,
                        trackSalt,
                        socketOffset,
                        floorLocalY,
                        in localMeshBounds,
                        out Vector3 pastPos,
                        out Quaternion pastRot,
                        out Vector3 pastScale,
                        scatterPositions);

                    Matrix4x4 pastMat = Matrix4x4.TRS(pastPos, pastRot, pastScale);
                    Bounds pastBounds = TransformBakedLocalBounds(in localMeshBounds, in pastMat);
                    float decayedTopY = pastBounds.max.y - fallSpeed * age;
                    if (decayedTopY > bestTopY) {
                        bestTopY = decayedTopY;
                    }
                }
            }

            float capThickness = Mathf.Max(0.01f, spec.PeakHoldCapThickness) * blueprintScale * sizeVariantMul;
            float capHeightOffset = Mathf.Max(0f, spec.PeakHoldCapHeightOffset) * blueprintScale;
            float capWidthX = Mathf.Max(0.02f, localMeshBounds.size.x * currentElemLocalScale.x);
            float capWidthZ = Mathf.Max(0.02f, localMeshBounds.size.z * currentElemLocalScale.z);

            Vector3 euler = currentElemLocalRot.eulerAngles;
            outCapLocalRot = Quaternion.Euler(0f, euler.y, 0f);
            outCapLocalScale = new Vector3(capWidthX, capThickness, capWidthZ);
            outCapLocalPos = new Vector3(
                currBounds.center.x,
                bestTopY + capHeightOffset + capThickness * 0.5f,
                currBounds.center.z);
        }

        private static Bounds TransformBakedLocalBounds(in Bounds localBounds, in Matrix4x4 matrix) {
            Vector3 center = matrix.MultiplyPoint3x4(localBounds.center);
            Vector3 extents = localBounds.extents;

            Vector3 axisX = new Vector3(matrix.m00, matrix.m10, matrix.m20) * extents.x;
            Vector3 axisY = new Vector3(matrix.m01, matrix.m11, matrix.m21) * extents.y;
            Vector3 axisZ = new Vector3(matrix.m02, matrix.m12, matrix.m22) * extents.z;

            Vector3 worldExtents = new Vector3(
                Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
                Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
                Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z));

            return new Bounds(center, worldExtents * 2f);
        }

        private void EvaluateBakedArrayImpactEffects(
            in BakedMeshArrayTrack array,
            float elapsedSeconds,
            float hdrVariantBoost,
            float floorLocalY,
            float floorSurfaceWorldY,
            MaterialPropertyBlock mpb) {
            ArrayItemImpactSpec impact = array.Spec != null ? array.Spec.ItemImpact : null;
            if (impact == null || !impact.Enabled || array.ImpactEvents == null || array.ImpactEvents.Length == 0) {
                return;
            }

            if (array.ImpactSparkRenderer != null) {
                bool sparksActive = array.ImpactSparkSystem != null && array.ImpactSparkSystem.particleCount > 0;
                array.ImpactSparkRenderer.enabled = sparksActive;
                if (sparksActive) {
                    float sparkHdrMul = impact.HasSparkExplicitColor
                        ? impact.SparkExplicitHdrMultiplier
                        : impact.SparkHdrMultiplier;
                    mpb.Clear();
                    if (_hasPalette && _drivePaletteFromAnimator) {
                        ShaderRecipeRegistry.ApplyPaletteToBlock(mpb, in _palette, 1f);
                        Color sparkCol = impact.HasSparkExplicitColor
                            ? impact.SparkExplicitColor
                            : _palette.GetRoleColor(impact.SparkColorRole);
                        mpb.SetColor(ShaderRecipeRegistry.PropMidColor, sparkCol);
                    } else if (!_hasPalette) {
                        ShaderRecipeRegistry.ApplyNoPaletteToBlock(mpb, sparkHdrMul * hdrVariantBoost, 1f);
                        if (impact.HasSparkExplicitColor) {
                            mpb.SetColor(ShaderRecipeRegistry.PropMidColor, impact.SparkExplicitColor);
                        }
                    } else if (impact.HasSparkExplicitColor) {
                        mpb.SetColor(ShaderRecipeRegistry.PropMidColor, impact.SparkExplicitColor);
                    }

                    ShaderRecipeRegistry.ApplyChannelsToBlock(mpb, CurrentChannels);
                    mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                    mpb.SetFloat(ShaderRecipeRegistry.PropSoftness, 1.4f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, 0.2f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropFloorWorldY, floorSurfaceWorldY - FxStudioPaths.ShaderFloorClipEpsilon);
                    mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, EffectivePaletteHdr * sparkHdrMul * hdrVariantBoost);
                    if (array.ImpactSparkHasCustomShader) {
                        mpb.SetVector(ShaderRecipeRegistry.PropCustomParams, array.ImpactSparkCustomShaderParams);
                    }

                    array.ImpactSparkRenderer.SetPropertyBlock(mpb);
                }
            }

            if (impact.SpawnShockwave && array.ImpactShockwaveTransforms != null && array.ImpactShockwaveRenderers != null) {
                float shockDur = Mathf.Max(0.04f, impact.ShockwaveDuration);
                float shockHdrMul = impact.HasShockwaveExplicitColor
                    ? impact.ShockwaveExplicitHdrMultiplier
                    : impact.ShockwaveHdrMultiplier;
                Color shockCol = impact.HasShockwaveExplicitColor
                    ? impact.ShockwaveExplicitColor
                    : (_hasPalette ? _palette.GetRoleColor(impact.ShockwaveColorRole) : Color.white);

                for (int e = 0; e < array.ImpactEvents.Length && e < array.ImpactShockwaveRenderers.Length; e++) {
                    Transform st = array.ImpactShockwaveTransforms[e];
                    MeshRenderer sr = array.ImpactShockwaveRenderers[e];
                    if (st == null || sr == null) {
                        continue;
                    }

                    ArrayItemImpactEvent evt = array.ImpactEvents[e];
                    float age = elapsedSeconds - evt.TimeSeconds;
                    if (age < 0f || age > shockDur || (_isStopping && _stopFadeAlphaMultiplier <= 1e-4f)) {
                        sr.enabled = false;
                        continue;
                    }

                    float u = Mathf.Clamp01(age / shockDur);
                    float easeOut = 1f - (1f - u) * (1f - u);
                    float diameter = Mathf.Lerp(impact.ShockwaveStartScale, impact.ShockwaveRadius * 2f, easeOut) * _scale;
                    float alpha = (1f - u * u) * impact.ShockwaveAlpha * _stopFadeAlphaMultiplier;

                    Vector3 ringPos = evt.LocalPos;
                    ringPos.y = Mathf.Max(ringPos.y, floorLocalY) + impact.ShockwaveElevation * _scale;
                    st.localPosition = ringPos;
                    st.localRotation = Quaternion.Euler(0f, (evt.ItemIndex * 47.5f) % 360f, 0f);
                    st.localScale = new Vector3(Mathf.Max(MinBakedAxisScale, diameter), 1f, Mathf.Max(MinBakedAxisScale, diameter));
                    sr.enabled = true;

                    mpb.Clear();
                    if (_hasPalette && _drivePaletteFromAnimator) {
                        ShaderRecipeRegistry.ApplyPaletteToBlock(mpb, in _palette, 1f);
                        mpb.SetColor(ShaderRecipeRegistry.PropGroundTint, shockCol);
                        mpb.SetColor(ShaderRecipeRegistry.PropMidColor, shockCol);
                    } else if (!_hasPalette) {
                        ShaderRecipeRegistry.ApplyNoPaletteToBlock(mpb, shockHdrMul * hdrVariantBoost, 1f);
                        if (impact.HasShockwaveExplicitColor) {
                            mpb.SetColor(ShaderRecipeRegistry.PropGroundTint, impact.ShockwaveExplicitColor);
                            mpb.SetColor(ShaderRecipeRegistry.PropMidColor, impact.ShockwaveExplicitColor);
                        }
                    } else if (impact.HasShockwaveExplicitColor) {
                        mpb.SetColor(ShaderRecipeRegistry.PropGroundTint, impact.ShockwaveExplicitColor);
                        mpb.SetColor(ShaderRecipeRegistry.PropMidColor, impact.ShockwaveExplicitColor);
                    }

                    ShaderRecipeRegistry.ApplyChannelsToBlock(mpb, CurrentChannels);
                    mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
                    mpb.SetFloat(ShaderRecipeRegistry.PropShapeType, 0f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropRingRadius, 0.90f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropRingThickness, 0.11f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropSoftness, 0.08f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, 0f);
                    mpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, EffectivePaletteHdr * shockHdrMul * hdrVariantBoost);
                    mpb.SetVector(ShaderRecipeRegistry.PropInstanceColor, new Vector4(1f, 1f, 1f, alpha));
                    mpb.SetVector(ShaderRecipeRegistry.PropInstanceData, new Vector4(u, 0f, evt.ItemIndex / (float)Mathf.Max(1, array.ImpactEvents.Length - 1), 1f));
                    ApplyBakedCustomShaderProps(mpb, array.Name, array.ImpactShockwaveHasCustomShader, impact.ShockwaveCustomParams, floorSurfaceWorldY);
                    sr.SetPropertyBlock(mpb);
                }
            }

            if (impact.PulseLight && array.ImpactLightPool != null) {
                float lightDur = Mathf.Max(0.02f, impact.LightDuration);
                int slot = 0;
                Color lightCol = impact.HasLightExplicitColor
                    ? impact.LightExplicitColor
                    : (_hasPalette ? _palette.GetRoleColor(impact.LightColorRole) : Color.white);
                float chargeMul = Mathf.Max(0.05f, 1f + CurrentCharge * array.Spec.ChargeHdrBoost);

                for (int e = array.ImpactEvents.Length - 1; e >= 0 && slot < array.ImpactLightPool.Length; e--) {
                    ArrayItemImpactEvent evt = array.ImpactEvents[e];
                    float age = elapsedSeconds - evt.TimeSeconds;
                    if (age < 0f || age > lightDur) {
                        continue;
                    }

                    Light pt = array.ImpactLightPool[slot++];
                    if (pt == null) {
                        continue;
                    }

                    float inv = 1f - Mathf.Clamp01(age / lightDur);
                    float env = inv * inv;
                    Vector3 pos = evt.LocalPos;
                    pos.y = Mathf.Max(pos.y, floorLocalY) + impact.LightHeightOffset * _scale;
                    pt.transform.localPosition = pos;
                    pt.color = lightCol;
                    pt.intensity = Mathf.Max(0f, impact.LightPeakIntensity * env * chargeMul * _stopFadeAlphaMultiplier);
                    pt.range = impact.LightRange * _scale;
                    pt.enabled = pt.intensity > 0.01f;
                }

                for (int l = slot; l < array.ImpactLightPool.Length; l++) {
                    if (array.ImpactLightPool[l] != null) {
                        array.ImpactLightPool[l].enabled = false;
                    }
                }
            }
        }

        private void EvaluateBoundMeshShellTrack(
            int index,
            in BakedBoundMeshShellTrack shell,
            float elapsedSeconds,
            MaterialPropertyBlock mpb) {
            if (shell.Renderer == null || shell.Transform == null) {
                _boundEvalActive[index] = false;
                return;
            }

            float trackDur = Mathf.Max(0.01f, shell.Duration);
            float aftermathDur = shell.Looping ? 0f : Mathf.Max(0f, shell.AftermathTailDuration);
            float totalDur = trackDur + aftermathDur;
            float localTime = elapsedSeconds - shell.StartTime;
            bool withinTime = shell.Looping || (localTime >= 0f && localTime <= totalDur);
            bool active = !_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);
            shell.Renderer.enabled = active;
            _boundEvalActive[index] = active;
            if (!active) {
                return;
            }

            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            float extrudeMul = 1f;
            float sinkProgress = 0f;

            if (!shell.Looping && aftermathDur > 0f && localTime > trackDur) {
                float aftermathU = Mathf.Clamp01((localTime - trackDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = shell.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, shell.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = FxCompiledInstance.ComputeAftermathFadeAlpha(shell.AlphaCurve, aftermathU);
                if (shell.ExtrudeCurve != null) {
                    extrudeMul = shell.ExtrudeCurve.Evaluate(1f);
                }

                if (shell.AftermathSinkIntoGround) {
                    sinkProgress = aftermathU * aftermathU;
                }
            } else {
                norm = shell.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                    : Mathf.Clamp01(localTime / trackDur);
                scaleCurveVal = shell.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, shell.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = shell.AlphaCurve != null ? shell.AlphaCurve.Evaluate(norm) : 1f;
                if (shell.ExtrudeCurve != null) {
                    extrudeMul = shell.ExtrudeCurve.Evaluate(norm);
                }
            }

            float sx = shell.ScaleCurveX != null ? Mathf.Max(MinBakedAxisScale, shell.ScaleCurveX.Evaluate(norm)) : 1f;
            float sy = shell.ScaleCurveY != null ? Mathf.Max(MinBakedAxisScale, shell.ScaleCurveY.Evaluate(norm)) : 1f;
            float sz = shell.ScaleCurveZ != null ? Mathf.Max(MinBakedAxisScale, shell.ScaleCurveZ.Evaluate(norm)) : 1f;
            var curveScale3D = new Vector3(sx, sy, sz);

            float rx = shell.RotationCurveX != null ? shell.RotationCurveX.Evaluate(norm) : 0f;
            float ry = shell.RotationCurveY != null ? shell.RotationCurveY.Evaluate(norm) : 0f;
            float rz = shell.RotationCurveZ != null ? shell.RotationCurveZ.Evaluate(norm) : 0f;
            Quaternion curveRot = Quaternion.Euler(rx, ry, rz);

            float finalAlpha = shell.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            float effExtrude = shell.ShellExtrude * extrudeMul * _scale;
            _boundEvalAlpha[index] = finalAlpha;
            _boundEvalLocalTime[index] = localTime;
            _boundEvalExtrude[index] = effExtrude;

            if (shell.ParentMotionIndex >= 0) {
                Vector3 baseScale = Vector3.one * _scale;
                Vector3 finalScale = curveScale3D * (_scale * scaleCurveVal);
                finalScale.x = Mathf.Max(MinBakedAxisScale, finalScale.x);
                finalScale.y = Mathf.Max(MinBakedAxisScale, finalScale.y);
                finalScale.z = Mathf.Max(MinBakedAxisScale, finalScale.z);

                float localSinkY = -0.55f * _scale * sinkProgress;
                Vector3 anchorLocal = new Vector3(0f, localSinkY, 0f);
                if (shell.PivotOffset.sqrMagnitude > 1e-8f) {
                    Vector3 pivotLocal = anchorLocal + Vector3.Scale(shell.PivotOffset, baseScale);
                    shell.Transform.localPosition = pivotLocal + curveRot * Vector3.Scale(-shell.PivotOffset, finalScale);
                } else {
                    shell.Transform.localPosition = anchorLocal;
                }

                shell.Transform.localRotation = curveRot;
                shell.Transform.localScale = finalScale;
            } else if (TryGetBoundTargetTransform(
                out Vector3 worldPos,
                out Quaternion worldRot,
                out Vector3 baseCompensatedScale)) {
                float worldSinkY = -0.55f * _scale * sinkProgress;
                Vector3 anchorWorld = worldPos + new Vector3(0f, worldSinkY, 0f);
                Vector3 finalScale = Vector3.Scale(baseCompensatedScale, curveScale3D) * Mathf.Max(MinBakedAxisScale, scaleCurveVal);
                finalScale.x = Mathf.Max(MinBakedAxisScale, finalScale.x);
                finalScale.y = Mathf.Max(MinBakedAxisScale, finalScale.y);
                finalScale.z = Mathf.Max(MinBakedAxisScale, finalScale.z);
                Quaternion finalRot = worldRot * curveRot;
                if (shell.PivotOffset.sqrMagnitude > 1e-8f) {
                    Vector3 pivotWorld = anchorWorld + worldRot * Vector3.Scale(shell.PivotOffset, baseCompensatedScale);
                    shell.Transform.SetPositionAndRotation(
                        pivotWorld + finalRot * Vector3.Scale(-shell.PivotOffset, finalScale),
                        finalRot);
                } else {
                    shell.Transform.SetPositionAndRotation(anchorWorld, finalRot);
                }

                shell.Transform.localScale = finalScale;
            } else {
                Vector3 baseScale = Vector3.one * _scale;
                Vector3 finalScale = curveScale3D * (_scale * scaleCurveVal);
                finalScale.x = Mathf.Max(MinBakedAxisScale, finalScale.x);
                finalScale.y = Mathf.Max(MinBakedAxisScale, finalScale.y);
                finalScale.z = Mathf.Max(MinBakedAxisScale, finalScale.z);
                float localSinkY = -0.55f * _scale * sinkProgress;
                Vector3 anchorPos = ResolveSocketLocalPosition(shell.Socket) + new Vector3(0f, localSinkY, 0f);
                if (shell.PivotOffset.sqrMagnitude > 1e-8f) {
                    Vector3 pivotLocal = anchorPos + Vector3.Scale(shell.PivotOffset, baseScale);
                    shell.Transform.localPosition = pivotLocal + curveRot * Vector3.Scale(-shell.PivotOffset, finalScale);
                } else {
                    shell.Transform.localPosition = anchorPos;
                }

                shell.Transform.localRotation = curveRot;
                shell.Transform.localScale = finalScale;
            }

            float sweepEnd = shell.SweepProgressCurve != null ? Mathf.Clamp01(shell.SweepProgressCurve.Evaluate(norm)) : 1f;
            float sweepStart = shell.TailProgressCurve != null ? Mathf.Clamp01(shell.TailProgressCurve.Evaluate(norm)) : 0f;
            float sweepSoftness = shell.SweepSoftness > 1e-4f ? shell.SweepSoftness : 0.06f;

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                shell.HasExplicitColor,
                shell.ExplicitColor,
                shell.ColorHdrMultiplier,
                shell.ColorRole,
                shell.HdrMultiplier,
                finalAlpha);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            mpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, shell.FresnelPower);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeedU, shell.ScrollSpeedU);
            mpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, shell.ScrollSpeedV);
            mpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, shell.NoiseScale);
            mpb.SetFloat(ShaderRecipeRegistry.PropErosion, shell.ErosionAmount);
            mpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, shell.DepthFadeDistance);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, shell.FlowStrength);
            mpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, shell.FlowSpeed);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, shell.DarkCoreContrast);
            mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, shell.TwoSided ? 0f : 2f);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)shell.UvWrapMode);
            Vector2 tiling = shell.UvTiling.sqrMagnitude > 1e-6f ? shell.UvTiling : Vector2.one;
            mpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(tiling.x, tiling.y, shell.UvScrollSpeed.x, shell.UvScrollSpeed.y));
            mpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, shell.UvSwirlOrWarp);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoftness);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, (float)shell.RevealClipAxis);
            mpb.SetFloat(s_propShellExtrude, effExtrude);
            ApplyCustomShapeBlockIfPresent(mpb, shell.CustomShapeTexture, shell.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, shell.CustomShape2Texture, shell.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, shell.Name, shell.HasCustomShader, shell.CustomShaderParams, GetBakedFloorSurfaceWorldY(), shell.HasZWriteOverride, shell.ZWrite);
            shell.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateGpuFieldTrack(
            in BakedGpuFieldTrack gf,
            float elapsedSeconds,
            MaterialPropertyBlock mpb) {
            if (gf.Renderer == null || gf.Transform == null) {
                return;
            }

            if (_isStopping && gf.HideOnStopEmitting) {
                gf.Renderer.enabled = false;
                return;
            }

            float trackDur = Mathf.Max(0.01f, gf.Duration);
            float aftermathDur = gf.Looping ? 0f : Mathf.Max(0f, gf.AftermathTailDuration);
            float totalDur = trackDur + aftermathDur;
            float localTime = elapsedSeconds - gf.StartTime;
            bool withinTime = gf.Looping || (localTime >= 0f && localTime <= totalDur);
            bool active = !_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);
            gf.Renderer.enabled = active;
            if (!active) {
                return;
            }

            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            if (!gf.Looping && aftermathDur > 0f && localTime > trackDur) {
                float aftermathU = Mathf.Clamp01((localTime - trackDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = gf.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, gf.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = FxCompiledInstance.ComputeAftermathFadeAlpha(gf.AlphaCurve, aftermathU);
            } else {
                norm = gf.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                    : Mathf.Clamp01(localTime / trackDur);
                scaleCurveVal = gf.ScaleCurve != null ? Mathf.Max(MinBakedAxisScale, gf.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = gf.AlphaCurve != null ? gf.AlphaCurve.Evaluate(norm) : 1f;
            }

            if (gf.ParentMotionIndex < 0 && gf.Socket != FxTrackSocket.DefaultRoot) {
                gf.Transform.localPosition = ResolveSocketLocalPosition(gf.Socket) + gf.LocalOffset * _scale;
            }

            gf.Transform.localRotation = gf.LocalRotationEuler.sqrMagnitude > 1e-8f
                ? Quaternion.Euler(gf.LocalRotationEuler)
                : Quaternion.identity;
            gf.Transform.localScale = Vector3.one * scaleCurveVal;
            gf.Renderer.localBounds = gf.LocalBounds;

            float finalAlpha = gf.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            float sizeVariantMul = Mathf.Lerp(1f, _variantScale, 0.25f);
            float chargeHdrMul = Mathf.Max(0.05f, 1f + CurrentCharge * gf.ChargeHdrBoost);
            float floorSurfaceWorldY = GetBakedFloorSurfaceWorldY();

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                gf.HasExplicitColor,
                gf.ExplicitColor,
                gf.ColorHdrMultiplier,
                gf.ColorRole,
                gf.HdrMultiplier,
                finalAlpha,
                sizeVariantMul * chargeHdrMul,
                setGroundTint: true);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, norm);
            mpb.SetVector(
                ShaderRecipeRegistry.PropDimensions,
                new Vector4(gf.StartTime, trackDur, gf.ParticleCount, _scale));
            mpb.SetFloat(ShaderRecipeRegistry.PropSoftness, gf.Softness);
            mpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, gf.DepthFadeDistance);
            mpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, gf.DarkCoreContrast);
            mpb.SetFloat(ShaderRecipeRegistry.PropAlphaCutoff, gf.AlphaCutoff);
            mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, gf.TwoSided ? 0f : 2f);

            ApplyCustomShapeBlockIfPresent(mpb, gf.CustomShapeTexture, gf.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, gf.CustomShape2Texture, gf.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, gf.Name, gf.HasCustomShader, gf.CustomShaderParams, floorSurfaceWorldY, gf.HasZWriteOverride, gf.ZWrite);
            gf.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateOuterShellTrack(
            in BakedOuterShellTrack os,
            float elapsedSeconds,
            float normalizedTime,
            MaterialPropertyBlock mpb) {
            if (os.Renderer == null || os.Transform == null) {
                return;
            }

            bool parentActive = false;
            float parentAlpha = 0f;
            float parentLocalTime = 0f;
            float parentDuration = Mathf.Max(0.01f, _duration);
            bool parentLooping = _isLooping;
            float parentExtrude = 0f;
            float sweepStart = 0f;
            float sweepEnd = 1f;
            float sweepSoft = 0.06f;
            float uvClipAxis = 0f;
            string parentTrackName = os.Name;

            switch (os.ParentKind) {
                case FxOuterShellParentKind.Shield:
                    if (os.ParentIndex >= 0 && os.ParentIndex < _shields.Count) {
                        BakedShieldTrack s = _shields[os.ParentIndex];
                        parentActive = _shieldEvalActive[os.ParentIndex];
                        parentAlpha = _shieldEvalAlpha[os.ParentIndex];
                        parentLocalTime = _shieldEvalLocalTime[os.ParentIndex];
                        parentDuration = s.Duration > 0f ? Mathf.Max(0.01f, s.Duration) : Mathf.Max(0.01f, _duration);
                        parentTrackName = s.Name;
                    }

                    break;
                case FxOuterShellParentKind.Mesh3D:
                    if (os.ParentIndex >= 0 && os.ParentIndex < _meshes3D.Count) {
                        BakedMesh3DTrack m = _meshes3D[os.ParentIndex];
                        parentActive = _mesh3DEvalActive[os.ParentIndex];
                        parentAlpha = _mesh3DEvalAlpha[os.ParentIndex];
                        parentLocalTime = _mesh3DEvalLocalTime[os.ParentIndex];
                        parentDuration = Mathf.Max(0.01f, m.Duration);
                        parentLooping = m.Looping;
                        parentTrackName = m.Name;
                        float norm = parentLooping
                            ? Mathf.Repeat(Mathf.Max(0f, parentLocalTime), parentDuration) / parentDuration
                            : Mathf.Clamp01(parentLocalTime / parentDuration);
                        sweepEnd = m.SweepProgressCurve != null ? Mathf.Clamp01(m.SweepProgressCurve.Evaluate(norm)) : 1f;
                        sweepStart = m.TailProgressCurve != null ? Mathf.Clamp01(m.TailProgressCurve.Evaluate(norm)) : 0f;
                        sweepSoft = m.SweepSoftness > 1e-4f ? m.SweepSoftness : 0.06f;
                        uvClipAxis = (float)m.RevealClipAxis;
                    }

                    break;
                case FxOuterShellParentKind.BoundMeshShell:
                    if (os.ParentIndex >= 0 && os.ParentIndex < _boundMeshShells.Count) {
                        BakedBoundMeshShellTrack b = _boundMeshShells[os.ParentIndex];
                        parentActive = _boundEvalActive[os.ParentIndex];
                        parentAlpha = _boundEvalAlpha[os.ParentIndex];
                        parentLocalTime = _boundEvalLocalTime[os.ParentIndex];
                        parentDuration = Mathf.Max(0.01f, b.Duration);
                        parentLooping = b.Looping;
                        parentExtrude = _boundEvalExtrude[os.ParentIndex];
                        parentTrackName = b.Name;
                        float norm = parentLooping
                            ? Mathf.Repeat(Mathf.Max(0f, parentLocalTime), parentDuration) / parentDuration
                            : Mathf.Clamp01(parentLocalTime / parentDuration);
                        sweepEnd = b.SweepProgressCurve != null ? Mathf.Clamp01(b.SweepProgressCurve.Evaluate(norm)) : 1f;
                        sweepStart = b.TailProgressCurve != null ? Mathf.Clamp01(b.TailProgressCurve.Evaluate(norm)) : 0f;
                        sweepSoft = b.SweepSoftness > 1e-4f ? b.SweepSoftness : 0.06f;
                        uvClipAxis = (float)b.RevealClipAxis;
                    }

                    break;
            }

            if (!parentActive || parentAlpha <= 1e-4f) {
                os.Renderer.enabled = false;
                return;
            }

            float shellAlpha;
            float shellScaleMul;
            float shellExtrude;

            if (os.IsEcho) {
                if (!FxCompiledInstance.EvaluatePulseEchoWave(
                    Mathf.Max(1, os.EchoCount),
                    Mathf.Max(0.02f, os.EchoIntervalSeconds),
                    Mathf.Max(1.01f, os.EchoEndScaleMultiplier),
                    Mathf.Max(0f, os.EchoStartAlpha),
                    os.EchoIndex,
                    parentLocalTime,
                    parentDuration,
                    parentLooping,
                    os.ParentKind == FxOuterShellParentKind.BoundMeshShell,
                    parentExtrude,
                    _scale,
                    out shellScaleMul,
                    out float echoAlphaMul,
                    out shellExtrude)) {
                    os.Renderer.enabled = false;
                    return;
                }

                shellAlpha = parentAlpha * echoAlphaMul;
            } else {
                shellScaleMul = os.ScaleMultiplier;
                shellAlpha = parentAlpha * os.AlphaMultiplier;
                shellExtrude = parentExtrude + os.ExtrudeMeters * _scale;
            }

            if (shellAlpha <= 1e-4f) {
                os.Renderer.enabled = false;
                return;
            }

            os.Renderer.enabled = true;
            os.Transform.localScale = Vector3.one * Mathf.Max(MinBakedAxisScale, shellScaleMul);

            mpb.Clear();
            ApplyBakedTrackColorBlock(
                mpb,
                os.HasExplicitColor,
                os.ExplicitColor,
                os.ColorHdrMultiplier,
                os.ColorRole,
                os.HdrMultiplier,
                shellAlpha);

            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, normalizedTime);
            mpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, os.FresnelPower);
            mpb.SetFloat(ShaderRecipeRegistry.PropCullMode, os.TwoSided ? 0f : 2f);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)os.UvWrapMode);
            Vector2 tiling = os.UvTiling.sqrMagnitude > 1e-6f ? os.UvTiling : Vector2.one;
            mpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(tiling.x, tiling.y, os.UvScrollSpeed.x, os.UvScrollSpeed.y));
            mpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, os.UvSwirlOrWarp);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            mpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoft);
            mpb.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, uvClipAxis);
            mpb.SetFloat(s_propShellExtrude, shellExtrude);
            ApplyCustomShapeBlockIfPresent(mpb, os.CustomShapeTexture, os.ShapeAccentStrength);
            ApplyCustomShape2BlockIfPresent(mpb, os.CustomShape2Texture, os.Shape2AccentStrength);
            ApplyBakedCustomShaderProps(mpb, parentTrackName, os.HasCustomShader, os.CustomShaderParams, GetBakedFloorSurfaceWorldY(), os.HasZWriteOverride, os.ZWrite);
            if (os.HasCustomShader && !string.Equals(parentTrackName, os.Name, StringComparison.Ordinal)) {
                ApplyBakedUserUniformsToBlock(mpb, os.Name);
            }

            os.Renderer.SetPropertyBlock(mpb);
        }

        private void EvaluateLightTrack(in BakedLightTrack lightEntry, float elapsedSeconds) {
            Light light = lightEntry.Light;
            if (light == null) {
                return;
            }

            if (_isStopping && lightEntry.HideOnStopEmitting) {
                light.enabled = false;
                return;
            }

            float localTime = elapsedSeconds - lightEntry.StartTime;
            bool withinTime = _isLooping || (localTime >= 0f && localTime <= lightEntry.Duration);
            bool active = !_isStopping ? withinTime : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);
            light.enabled = active;
            if (!active) {
                return;
            }

            if (lightEntry.ParentMotionIndex < 0 && lightEntry.Socket != FxTrackSocket.DefaultRoot) {
                light.transform.localPosition = ResolveSocketLocalPosition(lightEntry.Socket) + lightEntry.LocalOffset * _scale;
            }

            float trackDur = Mathf.Max(0.01f, lightEntry.Duration);
            float norm = _isLooping
                ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                : Mathf.Clamp01(localTime / trackDur);

            float curveVal = lightEntry.IntensityCurve != null
                ? lightEntry.IntensityCurve.Evaluate(norm)
                : 1f;

            if (lightEntry.HasExplicitColor) {
                light.color = lightEntry.ExplicitColor;
            } else if (_hasPalette && _drivePaletteFromAnimator) {
                light.color = _palette.GetRoleColor(lightEntry.ColorRole);
            }

            float lightChargeMul = Mathf.Max(0.05f, 1f + CurrentCharge * lightEntry.ChargeHdrBoost);
            light.intensity = Mathf.Max(0f, lightEntry.PeakIntensity * curveVal * lightChargeMul * _stopFadeAlphaMultiplier);
            light.range = lightEntry.Range * _scale;
        }

        private void SyncBoundTargetMeshReference() {
            if (_boundMeshRenderer != null &&
                _boundMeshRenderer.TryGetComponent(out MeshFilter mf) &&
                mf.sharedMesh != null) {
                ApplyBoundMeshToBakedShells(mf.sharedMesh);
            }
        }

        private void SyncBoundTargetTransform() {
            SyncBoundTargetMeshReference();
            if (!TryGetBoundTargetTransform(
                out Vector3 worldPos,
                out Quaternion worldRot,
                out Vector3 baseCompensatedScale)) {
                return;
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                BakedBoundMeshShellTrack s = _boundMeshShells[i];
                if (s.Transform == null || s.ParentMotionIndex >= 0) {
                    continue;
                }

                s.Transform.SetPositionAndRotation(worldPos, worldRot);
                s.Transform.localScale = baseCompensatedScale;
            }
        }

        private bool TryGetBoundTargetTransform(
            out Vector3 worldPos,
            out Quaternion worldRot,
            out Vector3 baseCompensatedScale) {
            Vector3 rootLossy = transform.lossyScale;

            if (_boundMeshRenderer != null) {
                Transform targetTrans = _boundMeshRenderer.transform;
                Vector3 worldLossy = targetTrans.lossyScale;
                worldPos = targetTrans.position;
                worldRot = targetTrans.rotation;
                baseCompensatedScale = new Vector3(
                    Mathf.Abs(rootLossy.x) > 1e-5f ? worldLossy.x / rootLossy.x : worldLossy.x,
                    Mathf.Abs(rootLossy.y) > 1e-5f ? worldLossy.y / rootLossy.y : worldLossy.y,
                    Mathf.Abs(rootLossy.z) > 1e-5f ? worldLossy.z / rootLossy.z : worldLossy.z);
                return true;
            }

            if (_boundSkinnedRenderer != null) {
                Transform targetTrans = _boundSkinnedRenderer.transform;
                worldPos = targetTrans.position;
                worldRot = targetTrans.rotation;
                baseCompensatedScale = new Vector3(
                    Mathf.Abs(rootLossy.x) > 1e-5f ? 1f / rootLossy.x : 1f,
                    Mathf.Abs(rootLossy.y) > 1e-5f ? 1f / rootLossy.y : 1f,
                    Mathf.Abs(rootLossy.z) > 1e-5f ? 1f / rootLossy.z : 1f);
                return true;
            }

            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            baseCompensatedScale = Vector3.one;
            return false;
        }

        private void ApplyBoundMeshToBakedShells(Mesh mesh) {
            for (int i = 0; i < _boundMeshShells.Count; i++) {
                if (_boundMeshShells[i].MeshFilter != null) {
                    _boundMeshShells[i].MeshFilter.sharedMesh = mesh;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                if (_outerShells[i].ParentKind == FxOuterShellParentKind.BoundMeshShell &&
                    _outerShells[i].MeshFilter != null) {
                    _outerShells[i].MeshFilter.sharedMesh = mesh;
                }
            }
        }

        private void ApplyTargetRendererToBakedEmitters(MeshRenderer mr, SkinnedMeshRenderer smr) {
            for (int i = 0; i < _emitters.Count; i++) {
                BakedEmitterTrack e = _emitters[i];
                if (e.EmissionShape != EmissionShapeKind.TargetMesh || e.ParticleSystem == null) {
                    continue;
                }

                ParticleSystem.ShapeModule shape = e.ParticleSystem.shape;
                shape.meshRenderer = null;
                shape.skinnedMeshRenderer = null;
                if (mr != null) {
                    shape.shapeType = ParticleSystemShapeType.MeshRenderer;
                    shape.meshRenderer = mr;
                } else if (smr != null) {
                    shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
                    shape.skinnedMeshRenderer = smr;
                }
            }
        }

        private Vector3 ResolveImpactWorldPosition() {
            int targetCenterIdx = (int)FxTrackSocket.TargetCenter;
            if (_boundSocketTransforms[targetCenterIdx] != null) {
                return _boundSocketTransforms[targetCenterIdx].position;
            }

            if (_hasSocketWorldOverride[targetCenterIdx]) {
                return _socketWorldOverrides[targetCenterIdx];
            }

            int targetFeetIdx = (int)FxTrackSocket.TargetFeet;
            if (_boundSocketTransforms[targetFeetIdx] != null) {
                return _boundSocketTransforms[targetFeetIdx].position + new Vector3(0f, 0.90f * _scale, 0f);
            }

            if (_hasSocketWorldOverride[targetFeetIdx]) {
                return _socketWorldOverrides[targetFeetIdx] + new Vector3(0f, 0.90f * _scale, 0f);
            }

            if (_anchorMode == FxAnchorMode.TargetCenter || _anchorMode == FxAnchorMode.CasterCenter) {
                return transform.position;
            }

            return transform.TransformPoint(new Vector3(0f, 0.90f * _scale, 0f));
        }

        private Vector3 ResolveSocketLocalPosition(FxTrackSocket socket) {
            if (socket == FxTrackSocket.DefaultRoot) {
                return Vector3.zero;
            }

            int idx = (int)socket;
            if (idx > 0 && idx < SocketCount) {
                Transform boundTrans = _boundSocketTransforms[idx];
                if (boundTrans != null) {
                    return transform.InverseTransformPoint(boundTrans.position);
                }

                if (_hasSocketWorldOverride[idx]) {
                    return transform.InverseTransformPoint(_socketWorldOverrides[idx]);
                }
            }

            Vector3 origin = _anchorMode switch {
                FxAnchorMode.CasterCenter => new Vector3(0f, 0.95f, 0f),
                FxAnchorMode.CasterWeaponTip => new Vector3(0.30f, 0.86f, 0.55f),
                FxAnchorMode.TargetFeet => new Vector3(0f, 0f, 1.9f),
                FxAnchorMode.TargetCenter => new Vector3(0f, 0.95f, 1.9f),
                _ => Vector3.zero
            };
            Vector3 target = socket switch {
                FxTrackSocket.CasterCenter => new Vector3(0f, 0.95f, 0f),
                FxTrackSocket.CasterWeaponTip => new Vector3(0.30f, 0.86f, 0.55f),
                FxTrackSocket.TargetFeet => new Vector3(0f, 0f, 1.9f),
                FxTrackSocket.TargetCenter => new Vector3(0f, 0.95f, 1.9f),
                _ => Vector3.zero
            };
            return (target - origin) * _scale;
        }

        private static void ApplyCustomShapeBlockIfPresent(
            MaterialPropertyBlock mpb,
            Texture2D customShapeTex,
            float accentStrength) {
            if (customShapeTex == null) {
                return;
            }

            mpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, customShapeTex);
            mpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
            mpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, accentStrength);
        }

        private static void ApplyCustomShape2BlockIfPresent(
            MaterialPropertyBlock mpb,
            Texture2D customShape2Tex,
            float accentStrength) {
            if (customShape2Tex == null) {
                return;
            }

            mpb.SetTexture(ShaderRecipeRegistry.PropShapeTex2, customShape2Tex);
            mpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape2, 1f);
            mpb.SetFloat(ShaderRecipeRegistry.PropShape2AccentStrength, accentStrength);
        }

        private static Vector4 ResolveSafeTightUvBounds(Vector4 bounds) {
            return (bounds.z > bounds.x && bounds.w > bounds.y)
                ? bounds
                : new Vector4(0f, 0f, 1f, 1f);
        }
    }
}
