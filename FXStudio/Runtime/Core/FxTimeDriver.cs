using System;
using FxStudio.Builders;
using UnityEngine;

namespace FxStudio.Core {
    public sealed class FxTimeDriver {
        public const float FixedStepSeconds = 1f / 60f;
        public const int MaxIncrementalSubstepsPerFrame = 3;
        public const float MaxIncrementalDeltaSeconds = 0.25f;

        public void EvaluateAtFrame(FxCompiledInstance instance, uint seed, int frame, int fps = 30, FxFrameSnapshot outSnapshot = null) {
            if (instance == null) {
                throw new FxStudioBuildException("FxCompiledInstance cannot be null.");
            }

            if (fps <= 0) {
                throw new FxStudioBuildException($"fps must be positive, got {fps}.");
            }

            int clampedFrame = Mathf.Max(0, frame);
            float targetSeconds = clampedFrame / (float)fps;
            EvaluateAtTime(instance, seed, targetSeconds, outSnapshot);
        }

        public void EvaluateAtTime(
            FxCompiledInstance instance,
            uint seed,
            float targetSeconds,
            FxFrameSnapshot outSnapshot = null,
            Action<float> onBeforeSubstep = null) {
            EvaluateAtTime(instance, seed, targetSeconds, outSnapshot, onBeforeSubstep, 0f);
        }

        public void EvaluateAtTime(
            FxCompiledInstance instance,
            uint seed,
            float targetSeconds,
            FxFrameSnapshot outSnapshot,
            Action<float> onBeforeSubstep,
            float stepOverrideSeconds) {
            if (instance == null) {
                throw new FxStudioBuildException("FxCompiledInstance cannot be null.");
            }

            float duration = Mathf.Max(0.01f, instance.Blueprint.Meta.Duration);
            float clampedTime = Mathf.Max(0f, targetSeconds);
            if (instance.Blueprint.Meta.IsLooping) {
                clampedTime = Mathf.Repeat(clampedTime, duration);
            }

            onBeforeSubstep?.Invoke(0f);
            instance.ResetForDeterministicEval(seed);

            if (instance.HasSimulatedSystems || instance.HasRibbonTrails) {
                if (instance.Blueprint.Meta.IsLooping) {
                    StepSimulatedSubsteps(instance, duration + clampedTime, onBeforeSubstep, stepOverrideSeconds);
                } else if (clampedTime > 1e-5f) {
                    StepSimulatedSubsteps(instance, clampedTime, onBeforeSubstep, stepOverrideSeconds);
                } else {
                    StepSingleTickZero(instance, onBeforeSubstep);
                }
            }

            onBeforeSubstep?.Invoke(clampedTime);
            float normalizedTime = Mathf.Clamp01(clampedTime / duration);
            instance.EvaluateNonParticleTracks(clampedTime, normalizedTime);

            if (outSnapshot != null) {
                CollectSnapshot(instance, clampedTime, outSnapshot);
            }
        }

        public void StepIncremental(
            FxCompiledInstance instance,
            float deltaSeconds,
            float currentElapsedSeconds,
            Action<float> onBeforeSubstep = null) {
            if (instance == null) {
                throw new FxStudioBuildException("FxCompiledInstance cannot be null.");
            }

            if (deltaSeconds <= 0f) {
                float durationOnly = Mathf.Max(0.01f, instance.Blueprint.Meta.Duration);
                float evalOnly = instance.Blueprint.Meta.IsLooping
                    ? Mathf.Repeat(currentElapsedSeconds, durationOnly)
                    : currentElapsedSeconds;
                onBeforeSubstep?.Invoke(evalOnly);
                float normOnly = Mathf.Clamp01(evalOnly / durationOnly);
                instance.EvaluateNonParticleTracks(evalOnly, normOnly);
                return;
            }

            float clampedDelta = Mathf.Min(deltaSeconds, MaxIncrementalDeltaSeconds);

            bool hasMotions = instance.CompiledMotions.Count > 0;
            bool hasParticles = instance.HasSimulatedSystems;
            bool hasRibbons = instance.HasRibbonTrails;
            float duration = Mathf.Max(0.01f, instance.Blueprint.Meta.Duration);
            bool isLooping = instance.Blueprint.Meta.IsLooping;

            if (hasParticles || hasRibbons) {
                float simTime = currentElapsedSeconds;
                float maxFixedWindow = FixedStepSeconds * MaxIncrementalSubstepsPerFrame;

                if (clampedDelta > maxFixedWindow + 1e-6f) {
                    float stepDt = clampedDelta / MaxIncrementalSubstepsPerFrame;
                    for (int s = 0; s < MaxIncrementalSubstepsPerFrame; s++) {
                        simTime += stepDt;
                        float evalStep = isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                        onBeforeSubstep?.Invoke(evalStep);
                        if (hasMotions) {
                            instance.EvaluateMotionsAtTime(evalStep);
                        }

                        if (hasParticles) {
                            instance.SimulateParticleStep(stepDt, restart: false, fixedTimeStep: false);
                        }

                        if (hasRibbons) {
                            instance.AdvanceRibbonTrails(stepDt, evalStep, allowEmit: true, rebuildMeshes: false);
                        }
                    }
                } else {
                    float remaining = clampedDelta;
                    int substeps = 0;

                    while (remaining > FixedStepSeconds + 1e-6f && substeps < MaxIncrementalSubstepsPerFrame) {
                        simTime += FixedStepSeconds;
                        float evalStep = isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                        onBeforeSubstep?.Invoke(evalStep);
                        if (hasMotions) {
                            instance.EvaluateMotionsAtTime(evalStep);
                        }

                        if (hasParticles) {
                            instance.SimulateParticleStep(FixedStepSeconds, restart: false, fixedTimeStep: true);
                        }

                        if (hasRibbons) {
                            instance.AdvanceRibbonTrails(FixedStepSeconds, evalStep, allowEmit: true, rebuildMeshes: false);
                        }

                        remaining -= FixedStepSeconds;
                        substeps++;
                    }

                    if (remaining > 1e-6f) {
                        simTime += remaining;
                        float evalStep = isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                        onBeforeSubstep?.Invoke(evalStep);
                        if (hasMotions) {
                            instance.EvaluateMotionsAtTime(evalStep);
                        }

                        if (hasParticles) {
                            instance.SimulateParticleStep(remaining, restart: false, fixedTimeStep: false);
                        }

                        if (hasRibbons) {
                            instance.AdvanceRibbonTrails(remaining, evalStep, allowEmit: true, rebuildMeshes: false);
                        }
                    }
                }
            }

            float newElapsed = currentElapsedSeconds + clampedDelta;
            float evalTime = isLooping
                ? Mathf.Repeat(newElapsed, duration)
                : newElapsed;
            onBeforeSubstep?.Invoke(evalTime);
            float normalizedTime = Mathf.Clamp01(evalTime / duration);
            instance.EvaluateNonParticleTracks(evalTime, normalizedTime);
        }

        public static void CollectSnapshot(FxCompiledInstance instance, float timeSeconds, FxFrameSnapshot outSnapshot) {
            if (instance == null || outSnapshot == null) {
                return;
            }

            outSnapshot.Clear();
            outSnapshot.TimeSeconds = timeSeconds;

            Bounds combined = default;
            bool hasBounds = false;
            int totalAlive = 0;

            var emitters = instance.CompiledEmitters;
            for (int e = 0; e < emitters.Count; e++) {
                FxCompiledEmitter ce = emitters[e];
                if (ce.IsMuted) {
                    continue;
                }

                ParticleSystem ps = ce.ParticleSystem;
                if (ps == null) {
                    continue;
                }

                ParticleSystem.MainModule main = ps.main;
                int count;
                ParticleSystem.Particle[] buffer;
                if (ce.CachedBounceParticleCount >= 0 &&
                    ce.ParticleScratch != null &&
                    Mathf.Abs(ce.CachedBounceSimTime - instance.SimTimeCursor) <= 1e-6f) {
                    count = ce.CachedBounceParticleCount;
                    buffer = ce.ParticleScratch;
                } else {
                    int alive = ps.particleCount;
                    if (alive <= 0) {
                        continue;
                    }

                    int needed = Mathf.Max(alive, main.maxParticles > 0 ? Mathf.Min(alive, main.maxParticles) : alive);
                    if (ce.ParticleScratch == null || ce.ParticleScratch.Length < needed) {
                        int nextSize = ce.ParticleScratch != null && ce.ParticleScratch.Length > 0
                            ? ce.ParticleScratch.Length
                            : 64;
                        while (nextSize < needed) {
                            nextSize *= 2;
                        }

                        ce.ParticleScratch = new ParticleSystem.Particle[nextSize];
                    }

                    buffer = ce.ParticleScratch;
                    count = ps.GetParticles(buffer, alive);
                }

                totalAlive += count;

                ParticleSystemSimulationSpace simSpace = main.simulationSpace;
                Transform spaceTransform = simSpace == ParticleSystemSimulationSpace.Local
                    ? ps.transform
                    : (simSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null);

                for (int i = 0; i < count; i++) {
                    Vector3 pos = buffer[i].position;
                    if (spaceTransform != null) {
                        pos = spaceTransform.TransformPoint(pos);
                    }

                    outSnapshot.ParticlePositions.Add(pos);
                    float size = buffer[i].GetCurrentSize(ps);
                    Vector3 extent = new Vector3(size * 0.5f, size * 0.5f, size * 0.5f);

                    if (!hasBounds) {
                        combined = new Bounds(pos, extent * 2f);
                        hasBounds = true;
                    } else {
                        combined.Encapsulate(pos - extent);
                        combined.Encapsulate(pos + extent);
                    }
                }
            }

            var gpuFields = instance.CompiledGpuFields;
            for (int g = 0; g < gpuFields.Count; g++) {
                FxCompiledGpuField gf = gpuFields[g];
                if (!gf.IsMuted &&
                    gf.LastEvaluatedActive &&
                    gf.LastEvaluatedAlpha > 1e-4f &&
                    gf.Renderer != null &&
                    gf.Renderer.enabled &&
                    gf.Renderer.gameObject.activeInHierarchy) {
                    totalAlive += gf.Spec.Count;
                }
            }

            var trails = instance.CompiledTrails;
            for (int t = 0; t < trails.Count; t++) {
                FxCompiledTrail ct = trails[t];
                if (ct.IsMuted) {
                    continue;
                }

                TrailRenderer tr = ct.TrailRenderer;
                if (tr == null) {
                    continue;
                }

                int posCount = tr.positionCount;
                if (posCount > 0) {
                    Vector3 tailPos = tr.GetPosition(0);
                    Vector3 prev = tailPos;
                    float pathLength = 0f;
                    for (int k = 1; k < posCount; k++) {
                        Vector3 cur = tr.GetPosition(k);
                        pathLength += Vector3.Distance(prev, cur);
                        prev = cur;
                    }

                    outSnapshot.TrailStates.Add(new FxTrailFrameState(
                        ct.Spec.Name,
                        prev,
                        tailPos,
                        posCount,
                        pathLength));
                } else {
                    Vector3 fallbackHead = ct.Transform != null
                        ? ct.Transform.position
                        : instance.RootTransform.position;
                    outSnapshot.TrailStates.Add(new FxTrailFrameState(
                        ct.Spec.Name,
                        fallbackHead,
                        fallbackHead,
                        0,
                        0f));
                }
            }

            var ribbonTrails = instance.CompiledRibbonTrails;
            for (int r = 0; r < ribbonTrails.Count; r++) {
                FxCompiledRibbonTrail rt = ribbonTrails[r];
                if (rt.IsMuted || rt.Buffer == null) {
                    continue;
                }

                int count = rt.Buffer.GatherOrderedNodes(out Vector3 headPos, out Vector3 tailPos, out float pathLength);
                if (count > 0) {
                    outSnapshot.TrailStates.Add(new FxTrailFrameState(
                        rt.Spec.Name,
                        headPos,
                        tailPos,
                        count,
                        pathLength));
                } else {
                    Vector3 fallbackHead = rt.HeadSamplerTransform != null
                        ? rt.HeadSamplerTransform.position
                        : instance.RootTransform.position;
                    outSnapshot.TrailStates.Add(new FxTrailFrameState(
                        rt.Spec.Name,
                        fallbackHead,
                        fallbackHead,
                        0,
                        0f));
                }
            }

            Bounds heroBounds = default;
            bool hasHeroBounds = false;
            var renderers = instance.NonParticleRenderers;
            for (int r = 0; r < renderers.Count; r++) {
                Renderer rend = renderers[r];
                if (rend == null || !rend.enabled || !rend.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds rb = rend.bounds;
                if (rb.size.sqrMagnitude <= 1e-8f) {
                    continue;
                }

                if (!hasBounds) {
                    combined = rb;
                    hasBounds = true;
                } else {
                    combined.Encapsulate(rb);
                }

                if (!hasHeroBounds) {
                    heroBounds = rb;
                    hasHeroBounds = true;
                } else {
                    heroBounds.Encapsulate(rb);
                }
            }

            var meshArrays = instance.CompiledMeshArrays;
            for (int m = 0; m < meshArrays.Count; m++) {
                FxCompiledMeshArray ma = meshArrays[m];
                if (ma == null || ma.IsMuted) {
                    continue;
                }

                if (ma.ImpactSparkSystem != null) {
                    totalAlive += ma.ImpactSparkSystem.particleCount;
                }

                if (!ma.HasValidWorldBounds || (!ma.LastEvaluatedActive && ma.ImpactShockActiveCount <= 0)) {
                    continue;
                }

                Bounds ab = ma.WorldBounds;
                if (ab.size.sqrMagnitude <= 1e-8f) {
                    continue;
                }

                if (!hasBounds) {
                    combined = ab;
                    hasBounds = true;
                } else {
                    combined.Encapsulate(ab);
                }

                if (!hasHeroBounds) {
                    heroBounds = ab;
                    hasHeroBounds = true;
                } else {
                    heroBounds.Encapsulate(ab);
                }
            }

            outSnapshot.AliveParticleCount = totalAlive;
            outSnapshot.HasValidBounds = hasBounds;
            outSnapshot.WorldBounds = hasBounds ? combined : new Bounds(instance.RootTransform.position, Vector3.zero);
            outSnapshot.HasHeroGeometryBounds = hasHeroBounds;
            outSnapshot.HeroGeometryBounds = hasHeroBounds ? heroBounds : new Bounds(instance.RootTransform.position, Vector3.zero);
        }

        private static void StepSingleTickZero(FxCompiledInstance instance, Action<float> onBeforeSubstep = null) {
            onBeforeSubstep?.Invoke(0f);
            if (instance.CompiledMotions.Count > 0) {
                instance.EvaluateMotionsAtTime(0f);
            }

            if (instance.HasSimulatedSystems) {
                instance.SimulateParticleStep(0.0001f, restart: true, fixedTimeStep: false);
            }

            if (instance.HasRibbonTrails) {
                instance.AdvanceRibbonTrails(0.0001f, 0f, allowEmit: true, rebuildMeshes: false);
            }
        }

        private static void StepSimulatedSubsteps(
            FxCompiledInstance instance,
            float totalSeconds,
            Action<float> onBeforeSubstep = null,
            float stepOverrideSeconds = 0f) {
            if (totalSeconds <= 1e-5f) {
                return;
            }

            float stepSeconds = stepOverrideSeconds > 1e-5f ? stepOverrideSeconds : FixedStepSeconds;
            int fullSteps = Mathf.FloorToInt(totalSeconds / stepSeconds);
            float remainder = totalSeconds - fullSteps * stepSeconds;
            bool hasMotions = instance.CompiledMotions.Count > 0;
            bool hasParticles = instance.HasSimulatedSystems;
            bool hasRibbons = instance.HasRibbonTrails;
            float duration = Mathf.Max(0.01f, instance.Blueprint.Meta.Duration);
            bool isLooping = instance.Blueprint.Meta.IsLooping;
            float simTime = 0f;

            for (int i = 0; i < fullSteps; i++) {
                simTime += stepSeconds;
                float evalStep = isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                onBeforeSubstep?.Invoke(evalStep);
                if (hasMotions) {
                    instance.EvaluateMotionsAtTime(evalStep);
                }

                if (hasParticles) {
                    instance.SimulateParticleStep(stepSeconds, restart: i == 0, fixedTimeStep: true);
                }

                if (hasRibbons) {
                    instance.AdvanceRibbonTrails(stepSeconds, evalStep, allowEmit: true, rebuildMeshes: false);
                }
            }

            if (remainder > 1e-6f || fullSteps == 0) {
                float dt = Mathf.Max(1e-5f, remainder);
                simTime += dt;
                float evalStep = isLooping ? Mathf.Repeat(simTime, duration) : simTime;
                onBeforeSubstep?.Invoke(evalStep);
                if (hasMotions) {
                    instance.EvaluateMotionsAtTime(evalStep);
                }

                if (hasParticles) {
                    instance.SimulateParticleStep(dt, restart: fullSteps == 0, fixedTimeStep: false);
                }

                if (hasRibbons) {
                    instance.AdvanceRibbonTrails(dt, evalStep, allowEmit: true, rebuildMeshes: false);
                }
            }
        }
    }
}
