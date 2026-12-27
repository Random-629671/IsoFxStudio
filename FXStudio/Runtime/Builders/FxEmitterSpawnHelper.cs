using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Builders {
    public struct EmitterSpawnState {
        public float SpawnAccumulator;
        public uint RngState;
        public int NextBurstIndex;
        public int LastBurstCycle;

        public bool BurstTriggered {
            get => NextBurstIndex > 0;
            set => NextBurstIndex = value ? System.Math.Max(1, NextBurstIndex) : 0;
        }

        public void Reset(uint seed) {
            SpawnAccumulator = 0f;
            RngState = seed == 0u ? 0xA5A5A5A5u : (seed ^ 0xA5A5A5A5u);
            if (RngState == 0u) {
                RngState = 1u;
            }

            NextBurstIndex = 0;
            LastBurstCycle = -1;
        }
    }

    public readonly struct EmitterSpawnParams {
        public readonly EmitterSpawnMode SpawnMode;
        public readonly EmissionShapeKind EmissionShape;
        public readonly IsometricAlignMode AlignMode;
        public readonly int BurstCount;
        public readonly float BurstTime;
        public readonly EmitterBurstSpec[] Bursts;
        public readonly float RateOverTime;
        public readonly float StartDelay;
        public readonly float Duration;
        public readonly bool Looping;
        public readonly Vector2 LifetimeRange;
        public readonly Vector2 SpeedRange;
        public readonly Vector2 SizeRange;
        public readonly Vector2 StartRotationDegRange;
        public readonly Vector2 AngularVelocityDegRange;
        public readonly float EmissionRadius;
        public readonly float ShapeRadiusThickness;
        public readonly float SweepStartAngleDeg;
        public readonly float SweepAngleDeg;
        public readonly float SweepSpeedDegPerSec;
        public readonly float RadialBias;
        public readonly float TangentSwirl;
        public readonly float SpiralStep;
        public readonly float ConvergeMinRadius;
        public readonly float ConvergeMaxRadius;
        public readonly bool ConvergeSpherical;
        public readonly Gradient MultiColorGradient;

        public EmitterSpawnParams(EmitterSpec spec)
            : this(spec, spec != null ? spec.BuildSortedBurstArray() : null) {
        }

        public EmitterSpawnParams(EmitterSpec spec, EmitterBurstSpec[] prebuiltBursts) {
            SpawnMode = spec.SpawnMode;
            EmissionShape = spec.EmissionShape;
            AlignMode = spec.AlignMode;
            BurstCount = spec.BurstCount;
            BurstTime = spec.BurstTime;
            Bursts = prebuiltBursts;
            RateOverTime = spec.RateOverTime;
            StartDelay = spec.StartDelay;
            Duration = spec.Duration;
            Looping = spec.Looping;
            LifetimeRange = spec.LifetimeRange;
            SpeedRange = spec.SpeedRange;
            SizeRange = spec.SizeRange;
            StartRotationDegRange = spec.StartRotationDegRange;
            AngularVelocityDegRange = spec.AngularVelocityDegRange;
            EmissionRadius = spec.EmissionRadius;
            ShapeRadiusThickness = spec.ShapeRadiusThickness;
            SweepStartAngleDeg = spec.SweepStartAngleDeg;
            SweepAngleDeg = spec.SweepAngleDeg;
            SweepSpeedDegPerSec = spec.SweepSpeedDegPerSec;
            RadialBias = spec.RadialBias;
            TangentSwirl = spec.TangentSwirl;
            SpiralStep = spec.SpiralStep;
            ConvergeMinRadius = spec.ConvergeMinRadius;
            ConvergeMaxRadius = spec.ConvergeMaxRadius;
            ConvergeSpherical = spec.ConvergeSpherical;
            MultiColorGradient = spec.MultiColorGradient;
        }

        public EmitterSpawnParams(
            EmitterSpawnMode spawnMode,
            EmissionShapeKind emissionShape,
            IsometricAlignMode alignMode,
            int burstCount,
            float burstTime,
            float rateOverTime,
            float startDelay,
            float duration,
            bool looping,
            Vector2 lifetimeRange,
            Vector2 speedRange,
            Vector2 sizeRange,
            Vector2 startRotationDegRange,
            Vector2 angularVelocityDegRange,
            float emissionRadius,
            float shapeRadiusThickness,
            float sweepStartAngleDeg,
            float sweepAngleDeg,
            float sweepSpeedDegPerSec,
            float radialBias,
            float tangentSwirl,
            float spiralStep,
            float convergeMinRadius,
            float convergeMaxRadius,
            bool convergeSpherical,
            Gradient multiColorGradient = null,
            EmitterBurstSpec[] bursts = null) {
            SpawnMode = spawnMode;
            EmissionShape = emissionShape;
            AlignMode = alignMode;
            BurstCount = burstCount;
            BurstTime = burstTime;
            Bursts = bursts;
            RateOverTime = rateOverTime;
            StartDelay = startDelay;
            Duration = duration;
            Looping = looping;
            LifetimeRange = lifetimeRange;
            SpeedRange = speedRange;
            SizeRange = sizeRange;
            StartRotationDegRange = startRotationDegRange;
            AngularVelocityDegRange = angularVelocityDegRange;
            EmissionRadius = emissionRadius;
            ShapeRadiusThickness = shapeRadiusThickness;
            SweepStartAngleDeg = sweepStartAngleDeg;
            SweepAngleDeg = sweepAngleDeg;
            SweepSpeedDegPerSec = sweepSpeedDegPerSec;
            RadialBias = radialBias;
            TangentSwirl = tangentSwirl;
            SpiralStep = spiralStep;
            ConvergeMinRadius = convergeMinRadius;
            ConvergeMaxRadius = convergeMaxRadius;
            ConvergeSpherical = convergeSpherical;
            MultiColorGradient = multiColorGradient;
        }
    }

    public static class FxEmitterSpawnHelper {
        public static void EmitForStep(
            ParticleSystem ps,
            ref EmitterSpawnState state,
            in EmitterSpawnParams p,
            float prevSimTime,
            float nextSimTime,
            float blueprintScale,
            Vector3 inheritedSimVelocity = default) {
            if (ps == null || p.SpawnMode == EmitterSpawnMode.Default || nextSimTime <= prevSimTime) {
                return;
            }

            float localPrev = prevSimTime - p.StartDelay;
            float localNext = nextSimTime - p.StartDelay;
            if (localNext < 0f) {
                return;
            }

            float safeDur = Mathf.Max(0.05f, p.Duration);

            if (p.Looping) {
                int startCycle = localPrev < 0f ? 0 : Mathf.Max(0, Mathf.FloorToInt(localPrev / safeDur));
                int endCycle = Mathf.Max(startCycle, Mathf.FloorToInt(localNext / safeDur));
                for (int cycle = startCycle; cycle <= endCycle; cycle++) {
                    if (cycle != state.LastBurstCycle) {
                        state.LastBurstCycle = cycle;
                        state.NextBurstIndex = 0;
                    }

                    float cycleEnd = cycle < endCycle ? safeDur : (localNext - cycle * safeDur);
                    if (p.Bursts != null && p.Bursts.Length > 0) {
                        while (state.NextBurstIndex < p.Bursts.Length && cycleEnd >= p.Bursts[state.NextBurstIndex].Time) {
                            EmitterBurstSpec burst = p.Bursts[state.NextBurstIndex];
                            state.NextBurstIndex++;
                            int count = burst.Count;
                            for (int i = 0; i < count; i++) {
                                float u = count > 1 ? i / (float)(count - 1) : 0f;
                                EmitSingleParticle(ps, ref state, in p, u, burst.Time, blueprintScale, inheritedSimVelocity);
                            }
                        }
                    } else if (!state.BurstTriggered && p.BurstCount > 0 && cycleEnd >= p.BurstTime) {
                        state.NextBurstIndex = 1;
                        int count = p.BurstCount;
                        for (int i = 0; i < count; i++) {
                            float u = count > 1 ? i / (float)(count - 1) : 0f;
                            EmitSingleParticle(ps, ref state, in p, u, p.BurstTime, blueprintScale, inheritedSimVelocity);
                        }
                    }
                }
            } else if (p.Bursts != null && p.Bursts.Length > 0) {
                while (state.NextBurstIndex < p.Bursts.Length && localNext >= p.Bursts[state.NextBurstIndex].Time) {
                    EmitterBurstSpec burst = p.Bursts[state.NextBurstIndex];
                    state.NextBurstIndex++;
                    int count = burst.Count;
                    for (int i = 0; i < count; i++) {
                        float u = count > 1 ? i / (float)(count - 1) : 0f;
                        EmitSingleParticle(ps, ref state, in p, u, burst.Time, blueprintScale, inheritedSimVelocity);
                    }
                }
            } else if (!state.BurstTriggered && p.BurstCount > 0 && localNext >= p.BurstTime) {
                state.NextBurstIndex = 1;
                int count = p.BurstCount;
                for (int i = 0; i < count; i++) {
                    float u = count > 1 ? i / (float)(count - 1) : 0f;
                    EmitSingleParticle(ps, ref state, in p, u, p.BurstTime, blueprintScale, inheritedSimVelocity);
                }
            }

            if (p.RateOverTime <= 0f) {
                return;
            }

            float activeStart = Mathf.Max(0f, localPrev);
            float activeEnd = p.Looping ? localNext : Mathf.Min(safeDur, localNext);
            float activeDt = activeEnd - activeStart;
            if (activeDt <= 0f) {
                return;
            }

            state.SpawnAccumulator += p.RateOverTime * activeDt;
            int toEmit = Mathf.FloorToInt(state.SpawnAccumulator);
            if (toEmit <= 0) {
                return;
            }

            state.SpawnAccumulator -= toEmit;
            for (int i = 0; i < toEmit; i++) {
                float frac = (i + 0.5f) / toEmit;
                float spawnTime = Mathf.Lerp(activeStart, activeEnd, frac);
                float u = ComputeNormalizedSweepProgress(in p, spawnTime, safeDur);
                EmitSingleParticle(ps, ref state, in p, u, spawnTime, blueprintScale, inheritedSimVelocity);
            }
        }

        private static float ComputeNormalizedSweepProgress(in EmitterSpawnParams p, float localTime, float safeDuration) {
            if (p.SweepSpeedDegPerSec > 0f) {
                float span = Mathf.Max(1f, Mathf.Abs(p.SweepAngleDeg));
                float travelled = localTime * p.SweepSpeedDegPerSec;
                float wrapped = p.Looping ? Mathf.Repeat(travelled, span) : Mathf.Min(span, travelled);
                return wrapped / span;
            }

            return p.Looping
                ? Mathf.Repeat(Mathf.Max(0f, localTime), safeDuration) / safeDuration
                : Mathf.Clamp01(localTime / safeDuration);
        }

        private static void EmitSingleParticle(
            ParticleSystem ps,
            ref EmitterSpawnState state,
            in EmitterSpawnParams p,
            float normalizedProgress,
            float localTime,
            float scale,
            Vector3 inheritedSimVelocity = default) {
            Vector3 localPos;
            Vector3 localVel;

            if (p.SpawnMode == EmitterSpawnMode.AngularSweep) {
                float angleDeg = p.SweepStartAngleDeg + p.SweepAngleDeg * normalizedProgress;
                float rad = angleDeg * Mathf.Deg2Rad;
                float sin = Mathf.Sin(rad);
                float cos = Mathf.Cos(rad);

                Vector3 radialDir = new Vector3(sin, 0f, cos);
                float dirSign = p.SweepAngleDeg >= 0f ? 1f : -1f;
                Vector3 tangentDir = new Vector3(cos * dirSign, 0f, -sin * dirSign);

                float r = Mathf.Max(0.01f, p.EmissionRadius + p.SpiralStep * normalizedProgress);
                if (p.EmissionShape == EmissionShapeKind.Ring && p.ShapeRadiusThickness > 0.001f) {
                    float jitter = 1f - FxRng.NextFloat(ref state.RngState) * p.ShapeRadiusThickness * 0.5f;
                    r = Mathf.Max(0.01f, r * jitter);
                }

                localPos = radialDir * (r * scale);
                float speed = FxRng.Range(ref state.RngState, p.SpeedRange.x, p.SpeedRange.y) * scale;
                Vector3 velDir = radialDir * p.RadialBias + tangentDir * p.TangentSwirl;
                localVel = velDir.sqrMagnitude > 1e-6f ? velDir * speed : Vector3.up * speed;
            } else {
                float r = FxRng.Range(ref state.RngState, p.ConvergeMinRadius, p.ConvergeMaxRadius) * scale;
                if (p.ConvergeSpherical) {
                    Vector3 unitDir = SampleOnUnitSphere(ref state.RngState);
                    localPos = unitDir * r;
                    Vector3 inwardDir = -unitDir;
                    Vector3 swirlAxis = Vector3.Cross(Vector3.up, inwardDir);
                    if (swirlAxis.sqrMagnitude < 1e-5f) {
                        swirlAxis = Vector3.Cross(Vector3.forward, inwardDir);
                    }

                    swirlAxis.Normalize();
                    float speed = FxRng.Range(ref state.RngState, p.SpeedRange.x, p.SpeedRange.y) * scale;
                    localVel = inwardDir * speed + swirlAxis * (p.TangentSwirl * scale);
                } else {
                    float angleRad = FxRng.NextFloat(ref state.RngState) * (Mathf.PI * 2f);
                    float sin = Mathf.Sin(angleRad);
                    float cos = Mathf.Cos(angleRad);
                    Vector3 outwardDir = new Vector3(sin, 0f, cos);
                    Vector3 inwardDir = -outwardDir;
                    Vector3 tangentDir = new Vector3(cos, 0f, -sin);

                    localPos = outwardDir * r;
                    float speed = FxRng.Range(ref state.RngState, p.SpeedRange.x, p.SpeedRange.y) * scale;
                    localVel = inwardDir * speed + tangentDir * (p.TangentSwirl * scale);
                }
            }

            ParticleSystem.MainModule main = ps.main;
            Vector3 simPos = localPos;
            Vector3 simVel = localVel;

            if (main.simulationSpace == ParticleSystemSimulationSpace.Custom && main.customSimulationSpace != null) {
                Transform customSpace = main.customSimulationSpace;
                simPos = customSpace.InverseTransformPoint(ps.transform.TransformPoint(localPos));
                simVel = customSpace.InverseTransformDirection(ps.transform.TransformDirection(localVel));
            } else if (main.simulationSpace == ParticleSystemSimulationSpace.World) {
                simPos = ps.transform.TransformPoint(localPos);
                simVel = ps.transform.TransformDirection(localVel);
            }

            simVel += inheritedSimVelocity;

            ParticleSystem.EmitParams emitParams = default;
            emitParams.position = simPos;
            emitParams.velocity = simVel;
            emitParams.startLifetime = FxRng.Range(ref state.RngState, p.LifetimeRange.x, p.LifetimeRange.y);
            emitParams.startSize = FxRng.Range(ref state.RngState, p.SizeRange.x, p.SizeRange.y) * scale;
            emitParams.applyShapeToPosition = false;

            if (p.MultiColorGradient != null) {
                emitParams.startColor = p.MultiColorGradient.Evaluate(FxRng.NextFloat(ref state.RngState));
            }

            if (p.AlignMode == IsometricAlignMode.Mesh3D) {
                float rx = FxRng.Range(ref state.RngState, p.StartRotationDegRange.x, p.StartRotationDegRange.y);
                float ry = FxRng.Range(ref state.RngState, 0f, 360f);
                float rz = rx * 0.5f;
                emitParams.rotation3D = new Vector3(rx, ry, rz);

                if (p.AngularVelocityDegRange.sqrMagnitude > 1e-6f) {
                    float wx = FxRng.Range(ref state.RngState, p.AngularVelocityDegRange.x, p.AngularVelocityDegRange.y);
                    emitParams.angularVelocity3D = new Vector3(wx, wx, wx * 0.5f);
                }
            } else if (p.AlignMode == IsometricAlignMode.Mesh3DAlignedToVelocity) {
                if (p.StartRotationDegRange.sqrMagnitude > 1e-6f) {
                    float rz = FxRng.Range(ref state.RngState, p.StartRotationDegRange.x, p.StartRotationDegRange.y);
                    emitParams.rotation3D = new Vector3(0f, 0f, rz);
                }

                if (p.AngularVelocityDegRange.sqrMagnitude > 1e-6f) {
                    float wz = FxRng.Range(ref state.RngState, p.AngularVelocityDegRange.x, p.AngularVelocityDegRange.y);
                    emitParams.angularVelocity3D = new Vector3(0f, 0f, wz);
                }
            } else {
                if (p.StartRotationDegRange.sqrMagnitude > 1e-6f) {
                    emitParams.rotation = FxRng.Range(ref state.RngState, p.StartRotationDegRange.x, p.StartRotationDegRange.y);
                }

                if (p.AngularVelocityDegRange.sqrMagnitude > 1e-6f) {
                    emitParams.angularVelocity = FxRng.Range(ref state.RngState, p.AngularVelocityDegRange.x, p.AngularVelocityDegRange.y);
                }
            }

            ps.Emit(emitParams, 1);
        }

        public static void ApplyAnalyticFloorBounce(
            ParticleSystem ps,
            ref ParticleSystem.Particle[] scratchBuffer,
            float floorWorldY,
            float bounceFactor,
            float dampenFactor,
            float angularDampen = 0.65f,
            float floorRadiusScale = 0.35f) {
            ApplyAnalyticFloorBounceWithCount(
                ps,
                ref scratchBuffer,
                floorWorldY,
                bounceFactor,
                dampenFactor,
                angularDampen,
                floorRadiusScale,
                out _);
        }

        public static void ApplyAnalyticFloorBounceWithCount(
            ParticleSystem ps,
            ref ParticleSystem.Particle[] scratchBuffer,
            float floorWorldY,
            float bounceFactor,
            float dampenFactor,
            float angularDampen,
            float floorRadiusScale,
            out int outParticleCount) {
            outParticleCount = -1;
            if (ps == null) {
                return;
            }

            int alive = ps.particleCount;
            if (alive == 0) {
                outParticleCount = 0;
                return;
            }

            if (scratchBuffer == null || scratchBuffer.Length < alive) {
                int nextSize = scratchBuffer != null && scratchBuffer.Length > 0 ? scratchBuffer.Length : 64;
                while (nextSize < alive) {
                    nextSize *= 2;
                }

                scratchBuffer = new ParticleSystem.Particle[nextSize];
            }

            int count = ps.GetParticles(scratchBuffer, alive);
            outParticleCount = count;
            if (count <= 0) {
                return;
            }

            ParticleSystemSimulationSpace space = ps.main.simulationSpace;
            bool isWorld = space == ParticleSystemSimulationSpace.World;
            Transform simTransform = isWorld
                ? null
                : (space == ParticleSystemSimulationSpace.Custom && ps.main.customSimulationSpace != null
                    ? ps.main.customSimulationSpace
                    : ps.transform);
            float bounce = Mathf.Clamp01(bounceFactor);
            float xzRetention = 1f - Mathf.Clamp01(dampenFactor);
            float angRetention = 1f - Mathf.Clamp01(angularDampen);
            float rScale = Mathf.Max(0f, floorRadiusScale);
            bool anyModified = false;
            const float AngularStopThresholdDegPerSec = 5f;

            if (isWorld || simTransform == null) {
                for (int i = 0; i < count; i++) {
                    float effFloorY = rScale > 1e-5f
                        ? floorWorldY + scratchBuffer[i].GetCurrentSize(ps) * rScale
                        : floorWorldY;
                    Vector3 pos = scratchBuffer[i].position;
                    if (pos.y < effFloorY) {
                        pos.y = effFloorY;
                        scratchBuffer[i].position = pos;

                        Vector3 vel = scratchBuffer[i].velocity;
                        if (vel.y < 0f) {
                            float reflectedY = -vel.y * bounce;
                            vel.y = reflectedY < 0.08f ? 0f : reflectedY;
                            vel.x *= xzRetention;
                            vel.z *= xzRetention;
                            scratchBuffer[i].velocity = vel;
                        }

                        DampenParticleAngularVelocity(ref scratchBuffer[i], angRetention, AngularStopThresholdDegPerSec);
                        anyModified = true;
                    }
                }
            } else {
                for (int i = 0; i < count; i++) {
                    float effFloorY = rScale > 1e-5f
                        ? floorWorldY + scratchBuffer[i].GetCurrentSize(ps) * rScale
                        : floorWorldY;
                    Vector3 worldPos = simTransform.TransformPoint(scratchBuffer[i].position);
                    if (worldPos.y < effFloorY) {
                        worldPos.y = effFloorY;
                        scratchBuffer[i].position = simTransform.InverseTransformPoint(worldPos);

                        Vector3 worldVel = simTransform.TransformVector(scratchBuffer[i].velocity);
                        if (worldVel.y < 0f) {
                            float reflectedY = -worldVel.y * bounce;
                            worldVel.y = reflectedY < 0.08f ? 0f : reflectedY;
                            worldVel.x *= xzRetention;
                            worldVel.z *= xzRetention;
                            scratchBuffer[i].velocity = simTransform.InverseTransformVector(worldVel);
                        }

                        DampenParticleAngularVelocity(ref scratchBuffer[i], angRetention, AngularStopThresholdDegPerSec);
                        anyModified = true;
                    }
                }
            }

            if (anyModified) {
                ps.SetParticles(scratchBuffer, count);
            }
        }

        private static void DampenParticleAngularVelocity(
            ref ParticleSystem.Particle p,
            float angRetention,
            float stopThresholdDegPerSec) {
            float angVel = p.angularVelocity * angRetention;
            p.angularVelocity = Mathf.Abs(angVel) < stopThresholdDegPerSec ? 0f : angVel;

            Vector3 angVel3D = p.angularVelocity3D * angRetention;
            if (Mathf.Abs(angVel3D.x) < stopThresholdDegPerSec) {
                angVel3D.x = 0f;
            }

            if (Mathf.Abs(angVel3D.y) < stopThresholdDegPerSec) {
                angVel3D.y = 0f;
            }

            if (Mathf.Abs(angVel3D.z) < stopThresholdDegPerSec) {
                angVel3D.z = 0f;
            }

            p.angularVelocity3D = angVel3D;
        }

        private static Vector3 SampleOnUnitSphere(ref uint rngState) {
            float z = FxRng.NextFloat(ref rngState) * 2f - 1f;
            float angle = FxRng.NextFloat(ref rngState) * (Mathf.PI * 2f);
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(angle), z, r * Mathf.Sin(angle));
        }
    }
}
