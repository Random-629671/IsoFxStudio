using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.CustomAssets;
using FxStudio.Editor.Staging;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public sealed class TrackTelemetryEntry {
        public string Tag;
        public string Name;
        public string Kind;
        public string SourceFile;
        public string SourceLocation;
        public int SourceLine;
        public int SourceEndLine;
        public string DslMethod;
        public string SummarySnippet;
        public string ShaderSource;
        public string CustomShaderId;
        public string RecipeId;
        public string BlendMode;
        public string CustomShapeName;
        public string CustomMeshName;
        public int VertexCount;
        public int TriangleCount;

        public bool IsVisible;
        public float LocalTime;
        public float NormalizedProgress;
        public float EvaluatedAlpha;
        public float EvaluatedScale;
        public int AliveParticles;
        public int TrailPoints;

        public bool HasValidBounds;
        public Vector3 WorldBoundsMin;
        public Vector3 WorldBoundsMax;
        public Vector3 WorldCentroid;
        public bool IsClippingFloor;

        public bool IsOnScreen;
        public bool HasScreenBBox;
        public float ScreenBBoxMinX;
        public float ScreenBBoxMinY;
        public float ScreenBBoxMaxX;
        public float ScreenBBoxMaxY;
        public float ScreenCentroidX;
        public float ScreenCentroidY;

        public Dictionary<string, object> KeyParams = new Dictionary<string, object>(StringComparer.Ordinal);

        public Dictionary<string, object> ToJsonDictionary() {
            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "tag", Tag ?? string.Empty },
                { "name", Name ?? string.Empty },
                { "kind", Kind ?? string.Empty },
                { "sourceFile", SourceFile ?? string.Empty },
                { "sourceLocation", SourceLocation ?? string.Empty },
                { "sourceLine", SourceLine },
                { "sourceEndLine", SourceEndLine },
                { "dslMethod", DslMethod ?? string.Empty },
                { "summarySnippet", SummarySnippet ?? string.Empty },
                { "shaderSource", ShaderSource ?? "Custom" },
                { "customShaderId", CustomShaderId ?? string.Empty },
                { "recipeId", RecipeId ?? string.Empty },
                { "blendMode", BlendMode ?? string.Empty },
                { "customShapeName", CustomShapeName ?? string.Empty },
                { "customMeshName", CustomMeshName ?? string.Empty },
                { "vertexCount", VertexCount },
                { "triangleCount", TriangleCount },
                { "isVisible", IsVisible },
                { "localTime", LocalTime },
                { "normalizedProgress", NormalizedProgress },
                { "evaluatedAlpha", EvaluatedAlpha },
                { "evaluatedScale", EvaluatedScale },
                { "aliveParticles", AliveParticles },
                { "trailPoints", TrailPoints },
                { "hasValidBounds", HasValidBounds },
                { "worldBoundsMin", HasValidBounds ? VectorToList(WorldBoundsMin) : null },
                { "worldBoundsMax", HasValidBounds ? VectorToList(WorldBoundsMax) : null },
                { "isClippingFloor", IsClippingFloor },
                { "isOnScreen", IsOnScreen },
                {
                    "screenBBoxNorm",
                    HasScreenBBox
                        ? new List<object> { ScreenBBoxMinX, ScreenBBoxMinY, ScreenBBoxMaxX, ScreenBBoxMaxY }
                        : null
                },
                {
                    "screenCentroidNorm",
                    IsOnScreen
                        ? new List<object> { ScreenCentroidX, ScreenCentroidY }
                        : null
                },
                { "keyParams", KeyParams }
            };

            return map;
        }

        internal static List<object> VectorToList(Vector3 v) {
            return new List<object>(3) { v.x, v.y, v.z };
        }
    }

    public sealed class TrackAnomalyEntry {
        public string Code;
        public string Severity;
        public string TrackTag;
        public string TrackName;
        public string SourceLocation;
        public int Frame;
        public float Value;
        public string Message;
        public string FixHint;

        public Dictionary<string, object> ToJsonDictionary() {
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "code", Code ?? string.Empty },
                { "severity", Severity ?? "Warning" },
                { "trackTag", TrackTag ?? string.Empty },
                { "trackName", TrackName ?? string.Empty },
                { "sourceLocation", SourceLocation ?? string.Empty },
                { "frame", Frame },
                { "value", Value },
                { "message", Message ?? string.Empty },
                { "fixHint", FixHint ?? string.Empty }
            };
        }
    }

    public sealed class TrackTelemetryAccumulator {
        private sealed class AggregatedTrack {
            public TrackTelemetryEntry Representative;
            public int ActiveFrameCount;
            public int FirstActiveFrame = -1;
            public int LastActiveFrame = -1;
            public int PeakAliveParticles;
            public int PeakTrailPoints;
            public bool EverVisible;
            public bool EverClippingFloor;
            public bool HasAccumulatedBounds;
            public Vector3 BoundsMin;
            public Vector3 BoundsMax;
            public float PeakAlpha = -1f;
        }

        private readonly Dictionary<string, AggregatedTrack> _byTag =
            new Dictionary<string, AggregatedTrack>(StringComparer.Ordinal);
        private readonly List<string> _orderedTags = new List<string>(16);
        private readonly Dictionary<string, TrackAnomalyEntry> _anomalies =
            new Dictionary<string, TrackAnomalyEntry>(StringComparer.Ordinal);
        private readonly List<string> _orderedAnomalyKeys = new List<string>(8);

        public void RecordSample(IsoStagingRig rig, int frame, Camera stageCamera) {
            if (rig == null || rig.MountedFx == null) {
                return;
            }

            List<TrackTelemetryEntry> frameTracks = FxTrackTelemetryCollector.CollectFrame(rig, stageCamera);
            FxMeta meta = rig.MountedFx.Blueprint.Meta;
            RecordEntries(frameTracks, meta, frame);
        }

        public void RecordEntries(IReadOnlyList<TrackTelemetryEntry> frameTracks, FxMeta meta, int frame) {
            if (frameTracks == null) {
                return;
            }

            List<TrackAnomalyEntry> frameAnomalies = FxTrackTelemetryCollector.DetectAnomalies(frameTracks, meta, frame);

            for (int i = 0; i < frameTracks.Count; i++) {
                TrackTelemetryEntry t = frameTracks[i];
                if (!_byTag.TryGetValue(t.Tag, out AggregatedTrack agg)) {
                    agg = new AggregatedTrack { Representative = t };
                    _byTag[t.Tag] = agg;
                    _orderedTags.Add(t.Tag);
                }

                if (t.IsVisible) {
                    agg.EverVisible = true;
                    agg.ActiveFrameCount++;
                    if (agg.FirstActiveFrame < 0 || frame < agg.FirstActiveFrame) {
                        agg.FirstActiveFrame = frame;
                    }

                    if (frame > agg.LastActiveFrame) {
                        agg.LastActiveFrame = frame;
                    }
                }

                if (t.AliveParticles > agg.PeakAliveParticles) {
                    agg.PeakAliveParticles = t.AliveParticles;
                }

                if (t.TrailPoints > agg.PeakTrailPoints) {
                    agg.PeakTrailPoints = t.TrailPoints;
                }

                if (t.IsClippingFloor) {
                    agg.EverClippingFloor = true;
                }

                if (t.HasValidBounds) {
                    if (!agg.HasAccumulatedBounds) {
                        agg.HasAccumulatedBounds = true;
                        agg.BoundsMin = t.WorldBoundsMin;
                        agg.BoundsMax = t.WorldBoundsMax;
                    } else {
                        agg.BoundsMin = Vector3.Min(agg.BoundsMin, t.WorldBoundsMin);
                        agg.BoundsMax = Vector3.Max(agg.BoundsMax, t.WorldBoundsMax);
                    }
                }

                if (t.IsVisible && (t.EvaluatedAlpha > agg.PeakAlpha || !agg.Representative.IsVisible)) {
                    agg.PeakAlpha = t.EvaluatedAlpha;
                    agg.Representative = t;
                }
            }

            for (int i = 0; i < frameAnomalies.Count; i++) {
                TrackAnomalyEntry a = frameAnomalies[i];
                string key = $"{a.Code}:{a.TrackTag}";
                if (!_anomalies.TryGetValue(key, out TrackAnomalyEntry existing)) {
                    _anomalies[key] = a;
                    _orderedAnomalyKeys.Add(key);
                } else if (string.Equals(a.Code, "FX_SIM_FLOOR_CLIPPING", StringComparison.Ordinal) && a.Value < existing.Value) {
                    _anomalies[key] = a;
                } else if (!string.Equals(a.Code, "FX_SIM_FLOOR_CLIPPING", StringComparison.Ordinal) && a.Value > existing.Value) {
                    _anomalies[key] = a;
                }
            }
        }

        public void BuildMetadata(out List<object> tracksOut, out List<object> anomaliesOut) {
            tracksOut = new List<object>(_orderedTags.Count);
            for (int i = 0; i < _orderedTags.Count; i++) {
                AggregatedTrack agg = _byTag[_orderedTags[i]];
                TrackTelemetryEntry rep = agg.Representative;
                Dictionary<string, object> dict = rep.ToJsonDictionary();
                dict["isVisible"] = agg.EverVisible;
                dict["activeFrameCount"] = agg.ActiveFrameCount;
                dict["firstActiveFrame"] = agg.FirstActiveFrame;
                dict["lastActiveFrame"] = agg.LastActiveFrame;
                dict["aliveParticles"] = agg.PeakAliveParticles;
                dict["trailPoints"] = agg.PeakTrailPoints;
                dict["hasValidBounds"] = agg.HasAccumulatedBounds;
                dict["worldBoundsMin"] = agg.HasAccumulatedBounds
                    ? TrackTelemetryEntry.VectorToList(agg.BoundsMin)
                    : null;
                dict["worldBoundsMax"] = agg.HasAccumulatedBounds
                    ? TrackTelemetryEntry.VectorToList(agg.BoundsMax)
                    : null;
                dict["isClippingFloor"] = agg.EverClippingFloor;
                tracksOut.Add(dict);
            }

            anomaliesOut = new List<object>(_orderedAnomalyKeys.Count);
            for (int i = 0; i < _orderedAnomalyKeys.Count; i++) {
                anomaliesOut.Add(_anomalies[_orderedAnomalyKeys[i]].ToJsonDictionary());
            }
        }
    }

    public static class FxTrackTelemetryCollector {
        private const float FloorClipThresholdY = -0.05f;
        private static ParticleSystem.Particle[] s_particleScratch = new ParticleSystem.Particle[2048];

        public static List<TrackTelemetryEntry> CollectFrame(IsoStagingRig rig, Camera stageCamera) {
            if (rig == null || rig.MountedFx == null) {
                return new List<TrackTelemetryEntry>(0);
            }

            FxCompiledInstance compiled = rig.MountedFx;
            TrackSourceMap sourceMap = FxTrackSourceLocator.LocateForDefinition(compiled.Definition);
            float elapsed = rig.LastEvaluatedFxTime;
            return CollectFromCompiledInstance(compiled, sourceMap, elapsed, stageCamera);
        }

        public static void CollectFloorClippingOnly(
            FxCompiledInstance compiled,
            float elapsedSeconds,
            Dictionary<string, float> outClippingMinYByTag) {
            if (outClippingMinYByTag == null) {
                return;
            }

            outClippingMinYByTag.Clear();
            if (compiled == null || compiled.IsDisposed) {
                return;
            }

            float scale = compiled.Blueprint.Scale * compiled.RuntimeScale;
            float defaultDur = Mathf.Max(0.01f, compiled.EffectiveDuration);
            string ownerTypeName = compiled.Blueprint.OwnerDefinitionTypeName;

            var decals = compiled.CompiledDecals;
            for (int i = 0; i < decals.Count; i++) {
                FxCompiledDecal decal = decals[i];
                if (decal.IsMuted || decal.Renderer == null || !decal.Renderer.enabled || !decal.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                GroundDecalSpec spec = decal.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
                float localTime = elapsedSeconds - spec.StartTime;
                bool inAftermathSink = !spec.Looping && aftermathDur > 0f && localTime > effDur && spec.AftermathSinkIntoGround;
                if (inAftermathSink) {
                    continue;
                }

                Bounds b = decal.Renderer.bounds;
                if (IsFiniteBounds(b) && b.min.y < FloorClipThresholdY) {
                    outClippingMinYByTag[$"D{i + 1}"] = b.min.y;
                }
            }

            var emitters = compiled.CompiledEmitters;
            for (int i = 0; i < emitters.Count; i++) {
                FxCompiledEmitter ce = emitters[i];
                if (ce.IsMuted ||
                    ce.Spec.AllowSubGround ||
                    ce.ParticleSystem == null ||
                    ce.Renderer == null ||
                    !ce.Renderer.enabled ||
                    !ce.Renderer.gameObject.activeInHierarchy ||
                    ce.ParticleSystem.particleCount <= 0) {
                    continue;
                }

                if (TryComputeEmitterParticleBounds(ce.ParticleSystem, out _, out Bounds particleBounds, out float minCenterY) &&
                    IsFiniteBounds(particleBounds) &&
                    particleBounds.min.y < FloorClipThresholdY) {
                    bool isBillboard = ce.Spec.AlignMode != IsometricAlignMode.Mesh3D &&
                                       ce.Spec.AlignMode != IsometricAlignMode.Mesh3DAlignedToVelocity;
                    if (!IsTrackExemptFromFloorClip(ownerTypeName, ce.Spec.CustomShaderName, isBillboard, minCenterY)) {
                        outClippingMinYByTag[$"E{i + 1}"] = particleBounds.min.y;
                    }
                }
            }

            var slashes = compiled.CompiledSlashes;
            for (int i = 0; i < slashes.Count; i++) {
                FxCompiledSlash slash = slashes[i];
                if (slash.IsMuted || slash.Renderer == null || !slash.Renderer.enabled || !slash.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = slash.Renderer.bounds;
                if (IsFiniteBounds(b) &&
                    b.min.y < FloorClipThresholdY &&
                    !IsTrackExemptFromFloorClip(ownerTypeName, slash.Spec.CustomShaderName, isBillboard: false, b.center.y)) {
                    outClippingMinYByTag[$"S{i + 1}"] = b.min.y;
                }
            }

            var trails = compiled.CompiledTrails;
            for (int i = 0; i < trails.Count; i++) {
                FxCompiledTrail ct = trails[i];
                TrailRenderer tr = ct.TrailRenderer;
                if (ct.IsMuted || tr == null || !tr.enabled || !tr.gameObject.activeInHierarchy || tr.positionCount <= 0) {
                    continue;
                }

                if (TryComputeTrailBounds(tr, ct.Spec, scale, out Bounds tb) &&
                    IsFiniteBounds(tb) &&
                    tb.min.y < FloorClipThresholdY) {
                    outClippingMinYByTag[$"T{i + 1}"] = tb.min.y;
                }
            }

            var ribbonTrails = compiled.CompiledRibbonTrails;
            for (int i = 0; i < ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = ribbonTrails[i];
                int pointCount = rt.Buffer != null ? rt.Buffer.ActivePointCount : 0;
                if (rt.IsMuted || rt.Renderer == null || !rt.Renderer.enabled || !rt.Renderer.gameObject.activeInHierarchy || pointCount < 2) {
                    continue;
                }

                Bounds b = rt.Renderer.bounds;
                if (IsFiniteBounds(b) && b.min.y < FloorClipThresholdY) {
                    outClippingMinYByTag[$"RB{i + 1}"] = b.min.y;
                }
            }

            var beams = compiled.CompiledBeams;
            for (int i = 0; i < beams.Count; i++) {
                FxCompiledBeam cb = beams[i];
                if (cb.IsMuted || cb.Renderer == null || !cb.Renderer.enabled || !cb.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = cb.Renderer.bounds;
                if (IsFiniteBounds(b) && b.min.y < FloorClipThresholdY) {
                    outClippingMinYByTag[$"B{i + 1}"] = b.min.y;
                }
            }

            var meshes3D = compiled.CompiledMeshes3D;
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D cm = meshes3D[i];
                if (cm.IsMuted || cm.Renderer == null || !cm.Renderer.enabled || !cm.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Mesh3DSpec spec = cm.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                bool inAftermathSink = !spec.Looping && spec.AftermathSinkIntoGround && spec.AftermathTailDuration > 0f && localTime > effDur;
                if (inAftermathSink) {
                    continue;
                }

                Bounds b = cm.Renderer.bounds;
                bool isBillboard = spec.Shape == Mesh3DShape.BillboardQuad || spec.Billboard;
                if (IsFiniteBounds(b) &&
                    b.min.y < FloorClipThresholdY &&
                    !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, b.center.y)) {
                    outClippingMinYByTag[$"M{i + 1}"] = b.min.y;
                }
            }

            var meshArrays = compiled.CompiledMeshArrays;
            for (int i = 0; i < meshArrays.Count; i++) {
                FxCompiledMeshArray ma = meshArrays[i];
                if (ma.IsMuted || !ma.LastEvaluatedActive || ma.ActiveInstanceCount <= 0) {
                    continue;
                }

                TrackArraySpec spec = ma.Spec;
                bool isBillboard = spec.Shape == Mesh3DShape.BillboardQuad;
                float effDur = Mathf.Max(0.01f, spec.ItemDuration > 0f ? spec.ItemDuration : (spec.Duration > 0f ? spec.Duration : defaultDur));
                if (ma.PreviewRenderers != null && ma.PreviewRenderers.Length > 0) {
                    bool anyClipping = false;
                    float combinedMinY = float.PositiveInfinity;
                    for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                        MeshRenderer elemRend = ma.PreviewRenderers[k];
                        if (elemRend == null || !elemRend.enabled || !elemRend.gameObject.activeInHierarchy) {
                            continue;
                        }

                        Bounds eb = elemRend.bounds;
                        if (!IsFiniteBounds(eb)) {
                            continue;
                        }

                        bool inElemAftermathSink = !spec.Looping &&
                                                   spec.AftermathSinkIntoGround &&
                                                   spec.AftermathTailDuration > 0f &&
                                                   ma.ElementLocalTimes != null &&
                                                   k < ma.ElementLocalTimes.Length &&
                                                   ma.ElementLocalTimes[k] > effDur;
                        if (!inElemAftermathSink &&
                            eb.min.y < FloorClipThresholdY &&
                            !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, eb.center.y)) {
                            anyClipping = true;
                            if (eb.min.y < combinedMinY) {
                                combinedMinY = eb.min.y;
                            }
                        }
                    }

                    if (anyClipping) {
                        outClippingMinYByTag[$"MA{i + 1}"] = combinedMinY;
                    }
                } else if (ma.HasValidWorldBounds &&
                           IsFiniteBounds(ma.WorldBounds) &&
                           ma.WorldBounds.min.y < FloorClipThresholdY &&
                           !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, ma.WorldBounds.center.y)) {
                    outClippingMinYByTag[$"MA{i + 1}"] = ma.WorldBounds.min.y;
                }
            }

            var shields = compiled.CompiledShields;
            for (int i = 0; i < shields.Count; i++) {
                FxCompiledShield cs = shields[i];
                if (cs.IsMuted || cs.Renderer == null || !cs.Renderer.enabled || !cs.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = cs.Renderer.bounds;
                if (IsFiniteBounds(b) &&
                    b.min.y < FloorClipThresholdY &&
                    !IsTrackExemptFromFloorClip(ownerTypeName, cs.Spec.CustomShaderName, isBillboard: false, b.center.y)) {
                    outClippingMinYByTag[$"SH{i + 1}"] = b.min.y;
                }
            }

            var boundShells = compiled.CompiledBoundMeshShells;
            for (int i = 0; i < boundShells.Count; i++) {
                FxCompiledBoundMeshShell bs = boundShells[i];
                if (bs.IsMuted || bs.Renderer == null || !bs.Renderer.enabled || !bs.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = bs.Renderer.bounds;
                if (IsFiniteBounds(b) &&
                    b.min.y < FloorClipThresholdY &&
                    !IsTrackExemptFromFloorClip(ownerTypeName, bs.Spec.CustomShaderName, isBillboard: false, b.center.y)) {
                    outClippingMinYByTag[$"BS{i + 1}"] = b.min.y;
                }
            }

            var gpuFields = compiled.CompiledGpuFields;
            for (int i = 0; i < gpuFields.Count; i++) {
                FxCompiledGpuField gf = gpuFields[i];
                if (gf.IsMuted || gf.Spec.AllowSubGround || gf.Renderer == null || !gf.Renderer.enabled || !gf.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = gf.Renderer.bounds;
                if (IsFiniteBounds(b) && b.min.y < FloorClipThresholdY) {
                    outClippingMinYByTag[$"GF{i + 1}"] = b.min.y;
                }
            }

            var outerShells = compiled.CompiledOuterShells;
            for (int i = 0; i < outerShells.Count; i++) {
                FxCompiledOuterShell os = outerShells[i];
                if (os.IsMuted || os.Renderer == null || !os.Renderer.enabled || !os.Renderer.gameObject.activeInHierarchy) {
                    continue;
                }

                Bounds b = os.Renderer.bounds;
                if (IsFiniteBounds(b) && b.min.y < FloorClipThresholdY) {
                    outClippingMinYByTag[$"OS{i + 1}"] = b.min.y;
                }
            }
        }

        public static List<TrackTelemetryEntry> CollectFromCompiledInstance(
            FxCompiledInstance compiled,
            TrackSourceMap sourceMap,
            float elapsedSeconds,
            Camera camera) {
            var results = new List<TrackTelemetryEntry>(20);
            if (compiled == null || compiled.IsDisposed) {
                return results;
            }

            float scale = compiled.Blueprint.Scale * compiled.RuntimeScale;
            float defaultDur = Mathf.Max(0.01f, compiled.EffectiveDuration);
            string ownerTypeName = compiled.Blueprint.OwnerDefinitionTypeName;

            var decals = compiled.CompiledDecals;
            for (int i = 0; i < decals.Count; i++) {
                FxCompiledDecal decal = decals[i];
                GroundDecalSpec spec = decal.Spec;
                string kind = spec.Shape == DecalShape.CircleRing ? "GroundRing" : "GroundDecal";
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
                float localTime = elapsedSeconds - spec.StartTime;
                bool inAftermath = !spec.Looping && aftermathDur > 0f && localTime > effDur;

                float norm;
                float alphaCurveVal;
                if (inAftermath) {
                    float aftermathU = Mathf.Clamp01((localTime - effDur) / aftermathDur);
                    norm = 1f;
                    alphaCurveVal = FxCompiledInstance.ComputeAftermathFadeAlpha(spec.AlphaCurve, aftermathU);
                } else {
                    norm = spec.Looping
                        ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                        : Mathf.Clamp01(localTime / effDur);
                    alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
                }

                bool isVisible = !decal.IsMuted &&
                                 decal.Renderer != null &&
                                 decal.Renderer.enabled &&
                                 decal.Renderer.gameObject.activeInHierarchy;

                float alphaVal = isVisible ? spec.Alpha * alphaCurveVal : 0f;
                float scaleVal = (spec.ScaleCurve != null ? spec.ScaleCurve.Evaluate(norm) : 1f) * scale;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    decal.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    decal.MeshFilter != null ? decal.MeshFilter.sharedMesh : null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"D{i + 1}",
                    name: spec.Name,
                    kind: kind,
                    sourceMap: sourceMap,
                    categoryPrefix: "Decal",
                    fallbackDslMethod: spec.Shape == DecalShape.CircleRing ? "AddGroundRing" : "AddGroundDecal",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: string.Empty,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = alphaVal;
                entry.EvaluatedScale = scaleVal;

                bool inAftermathSink = inAftermath && spec.AftermathSinkIntoGround;
                if (isVisible) {
                    Bounds b = decal.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = !inAftermathSink && b.min.y < FloorClipThresholdY;
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["shape"] = spec.Shape.ToString();
                entry.KeyParams["radius"] = spec.Radius;
                entry.KeyParams["length"] = spec.Length;
                entry.KeyParams["startDeg"] = spec.StartAngleDegrees;
                entry.KeyParams["sweepDeg"] = spec.SweepAngleDegrees;
                entry.KeyParams["coneAngleDeg"] = spec.ConeAngleDegrees;
                entry.KeyParams["rotationEuler"] = TrackTelemetryEntry.VectorToList(spec.LocalRotationEuler);
                entry.KeyParams["offset"] = TrackTelemetryEntry.VectorToList(spec.LocalOffset);
                entry.KeyParams["thickness"] = spec.RingThickness;
                entry.KeyParams["snapToFloor"] = spec.SnapToFloor;
                entry.KeyParams["elevationBias"] = spec.ElevationBias;
                entry.KeyParams["aftermathTail"] = spec.AftermathTailDuration;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var emitters = compiled.CompiledEmitters;
            for (int i = 0; i < emitters.Count; i++) {
                FxCompiledEmitter ce = emitters[i];
                EmitterSpec spec = ce.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartDelay;
                float norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                int aliveCount = 0;
                bool hasParticleBounds = false;
                Bounds particleBounds = default;
                float minCenterY = 0f;

                if (!ce.IsMuted && ce.ParticleSystem != null && ce.Renderer != null && ce.Renderer.enabled && ce.Renderer.gameObject.activeInHierarchy) {
                    hasParticleBounds = TryComputeEmitterParticleBounds(ce.ParticleSystem, out aliveCount, out particleBounds, out minCenterY);
                }

                bool isVisible = aliveCount > 0;
                string resolvedCustomId = !string.IsNullOrEmpty(ce.ResolvedCustomShaderKey)
                    ? ce.ResolvedCustomShaderKey
                    : (spec.CustomShaderName ?? string.Empty);
                string shaderSrc = "Custom";
                string recipeStr = string.Empty;
                string blendStr = ResolveCustomShaderBlendLabel(
                    ownerTypeName,
                    !string.IsNullOrEmpty(spec.CustomShaderName) ? spec.CustomShaderName : resolvedCustomId,
                    spec.CustomShaderBlendMode);

                int vertCount = 4;
                int triCount = 2;
                if ((spec.AlignMode == IsometricAlignMode.Mesh3D || spec.AlignMode == IsometricAlignMode.Mesh3DAlignedToVelocity) &&
                    ce.Renderer != null &&
                    ce.Renderer.mesh != null) {
                    ReadMeshCountsZeroGc(ce.Renderer.mesh, out vertCount, out triCount);
                }

                var entry = CreateBaseEntry(
                    tag: $"E{i + 1}",
                    name: spec.Name,
                    kind: ce.IsSubEmitterChild ? "SubEmitter" : "Emitter",
                    sourceMap: sourceMap,
                    categoryPrefix: "Emitter",
                    fallbackDslMethod: "AddEmitter",
                    shaderSource: shaderSrc,
                    customShaderId: resolvedCustomId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: spec.CustomMesh3DName,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? spec.AlphaScale : 0f;
                entry.EvaluatedScale = scale;
                entry.AliveParticles = aliveCount;

                if (hasParticleBounds && IsFiniteBounds(particleBounds)) {
                    entry.HasValidBounds = true;
                    entry.WorldBoundsMin = particleBounds.min;
                    entry.WorldBoundsMax = particleBounds.max;
                    entry.WorldCentroid = particleBounds.center;
                    bool isBillboard = spec.AlignMode != IsometricAlignMode.Mesh3D &&
                                       spec.AlignMode != IsometricAlignMode.Mesh3DAlignedToVelocity;
                    entry.IsClippingFloor = !spec.AllowSubGround &&
                                            particleBounds.min.y < FloorClipThresholdY &&
                                            !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, minCenterY);
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["spawnMode"] = spec.SpawnMode.ToString();
                entry.KeyParams["shape"] = spec.EmissionShape.ToString();
                entry.KeyParams["alignMode"] = spec.AlignMode.ToString();
                entry.KeyParams["offset"] = TrackTelemetryEntry.VectorToList(spec.LocalOffset);
                entry.KeyParams["floorBounce"] = spec.FloorBounce;
                entry.KeyParams["allowSubGround"] = spec.AllowSubGround;
                entry.KeyParams["burstCount"] = spec.BurstCount;
                entry.KeyParams["rateOverTime"] = spec.RateOverTime;
                entry.KeyParams["emissionRadius"] = spec.EmissionRadius;
                entry.KeyParams["isSubEmitterChild"] = ce.IsSubEmitterChild;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var slashes = compiled.CompiledSlashes;
            for (int i = 0; i < slashes.Count; i++) {
                FxCompiledSlash slash = slashes[i];
                SlashSpec spec = slash.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = Mathf.Clamp01(localTime / effDur);

                bool isVisible = !slash.IsMuted &&
                                 slash.Renderer != null &&
                                 slash.Renderer.enabled &&
                                 slash.Renderer.gameObject.activeInHierarchy;

                float alphaVal = isVisible
                    ? spec.Alpha * (spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f)
                    : 0f;
                float scaleVal = (spec.ScaleCurve != null ? spec.ScaleCurve.Evaluate(norm) : 1f) * scale;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    slash.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    slash.MeshFilter != null ? slash.MeshFilter.sharedMesh : null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"S{i + 1}",
                    name: spec.Name,
                    kind: "SlashArc",
                    sourceMap: sourceMap,
                    categoryPrefix: "Slash",
                    fallbackDslMethod: "AddSlashArc",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: string.Empty,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = alphaVal;
                entry.EvaluatedScale = scaleVal;

                if (isVisible) {
                    Bounds b = slash.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = b.min.y < FloorClipThresholdY &&
                                                !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard: false, b.center.y);
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["innerRadius"] = spec.InnerRadius;
                entry.KeyParams["outerRadius"] = spec.OuterRadius;
                entry.KeyParams["arcDeg"] = spec.ArcDegrees;
                entry.KeyParams["startDeg"] = spec.StartAngleDegrees;
                entry.KeyParams["tiltDeg"] = spec.TiltAngleDegrees;
                entry.KeyParams["heightOffset"] = spec.HeightOffset;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var trails = compiled.CompiledTrails;
            for (int i = 0; i < trails.Count; i++) {
                FxCompiledTrail ct = trails[i];
                TrailSpec spec = ct.Spec;
                float effDur = spec.HasWindow ? Mathf.Max(0.01f, spec.Duration) : defaultDur;
                float localTime = spec.HasWindow ? (elapsedSeconds - spec.StartTime) : elapsedSeconds;
                float norm = Mathf.Clamp01(localTime / effDur);

                TrailRenderer tr = ct.TrailRenderer;
                int pointCount = tr != null && tr.enabled ? tr.positionCount : 0;
                bool isVisible = !ct.IsMuted &&
                                 tr != null &&
                                 tr.enabled &&
                                 tr.gameObject.activeInHierarchy &&
                                 pointCount > 0;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    ct.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    mesh: null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out _,
                    out _);

                int vertCount = pointCount > 0 ? pointCount * 2 : 0;
                int triCount = pointCount > 1 ? (pointCount - 1) * 2 : 0;

                var entry = CreateBaseEntry(
                    tag: $"T{i + 1}",
                    name: spec.Name,
                    kind: "Trail",
                    sourceMap: sourceMap,
                    categoryPrefix: "Trail",
                    fallbackDslMethod: "AddTrail",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: string.Empty,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? spec.Alpha : 0f;
                entry.EvaluatedScale = scale;
                entry.TrailPoints = pointCount;

                if (isVisible && TryComputeTrailBounds(tr, spec, scale, out Bounds tb) && IsFiniteBounds(tb)) {
                    entry.HasValidBounds = true;
                    entry.WorldBoundsMin = tb.min;
                    entry.WorldBoundsMax = tb.max;
                    entry.WorldCentroid = tb.center;
                    entry.IsClippingFloor = tb.min.y < FloorClipThresholdY;
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["motionKind"] = spec.MotionKind.ToString();
                entry.KeyParams["trailTime"] = spec.TrailTime;
                entry.KeyParams["startWidth"] = spec.StartWidth;
                entry.KeyParams["endWidth"] = spec.EndWidth;
                entry.KeyParams["motionRadius"] = spec.MotionRadius;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var ribbonTrails = compiled.CompiledRibbonTrails;
            for (int i = 0; i < ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = ribbonTrails[i];
                RibbonTrailSpec spec = rt.Spec;
                float effDur = spec.HasWindow ? Mathf.Max(0.01f, spec.Duration) : defaultDur;
                float localTime = spec.HasWindow ? (elapsedSeconds - spec.StartTime) : elapsedSeconds;
                float norm = Mathf.Clamp01(localTime / effDur);

                int pointCount = rt.Buffer != null ? rt.Buffer.ActivePointCount : 0;
                bool isVisible = !rt.IsMuted &&
                                 rt.Renderer != null &&
                                 rt.Renderer.enabled &&
                                 rt.Renderer.gameObject.activeInHierarchy &&
                                 pointCount >= 2;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    rt.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    rt.Mesh,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"RB{i + 1}",
                    name: spec.Name,
                    kind: "RibbonTrail",
                    sourceMap: sourceMap,
                    categoryPrefix: "RibbonTrail",
                    fallbackDslMethod: "AddRibbonTrail",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: string.Empty,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? spec.Alpha : 0f;
                entry.EvaluatedScale = scale;
                entry.TrailPoints = pointCount;

                if (isVisible) {
                    Bounds b = rt.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = b.min.y < FloorClipThresholdY;
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["geometryMode"] = spec.GeometryMode.ToString();
                entry.KeyParams["trailTime"] = spec.TrailTime;
                entry.KeyParams["headWidth"] = spec.HeadWidth;
                entry.KeyParams["tailWidth"] = spec.TailWidth;
                entry.KeyParams["spiralAmp"] = spec.SpiralAmplitude;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var beams = compiled.CompiledBeams;
            for (int i = 0; i < beams.Count; i++) {
                FxCompiledBeam cb = beams[i];
                BeamSpec spec = cb.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                bool isVisible = !cb.IsMuted &&
                                 cb.Renderer != null &&
                                 cb.Renderer.enabled &&
                                 cb.Renderer.gameObject.activeInHierarchy;
                float alphaVal = isVisible
                    ? spec.Alpha * (spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f)
                    : 0f;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    cb.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    cb.Mesh,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"B{i + 1}",
                    name: spec.Name,
                    kind: "Beam",
                    sourceMap: sourceMap,
                    categoryPrefix: "Beam",
                    fallbackDslMethod: "AddBeam",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: string.Empty,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = alphaVal;
                entry.EvaluatedScale = scale;

                if (isVisible) {
                    Bounds b = cb.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = b.min.y < FloorClipThresholdY;
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["geometryMode"] = spec.GeometryMode.ToString();
                entry.KeyParams["startAnchor"] = spec.StartAnchor.ToString();
                entry.KeyParams["endAnchor"] = spec.EndAnchor.ToString();
                entry.KeyParams["useCubicBezier"] = spec.UseCubicBezier;
                entry.KeyParams["waveSineAmp"] = spec.WaveSineAmp;
                entry.KeyParams["startWidth"] = spec.StartWidth;
                entry.KeyParams["endWidth"] = spec.EndWidth;
                entry.KeyParams["jitterRadius"] = spec.JitterRadius;
                entry.KeyParams["branchCount"] = spec.BranchCount;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var meshes3D = compiled.CompiledMeshes3D;
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D cm = meshes3D[i];
                Mesh3DSpec spec = cm.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                bool isVisible = !cm.IsMuted &&
                                 cm.Renderer != null &&
                                 cm.Renderer.enabled &&
                                 cm.Renderer.gameObject.activeInHierarchy;
                float alphaVal = isVisible ? cm.LastEvaluatedAlpha : 0f;
                float scaleVal = (cm.LastEvaluatedScale > 0f ? cm.LastEvaluatedScale : 1f) * scale;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    cm.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    cm.MeshFilter != null ? cm.MeshFilter.sharedMesh : null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"M{i + 1}",
                    name: spec.Name,
                    kind: "Mesh3D",
                    sourceMap: sourceMap,
                    categoryPrefix: "Mesh3D",
                    fallbackDslMethod: "AddMesh3D",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: !string.IsNullOrEmpty(spec.CustomMesh3DName) ? spec.CustomMesh3DName : spec.Shape.ToString(),
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = alphaVal;
                entry.EvaluatedScale = scaleVal;

                bool inAftermathSink = !spec.Looping && spec.AftermathSinkIntoGround && spec.AftermathTailDuration > 0f && localTime > effDur;
                if (isVisible) {
                    Bounds b = cm.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        bool isBillboard = spec.Shape == Mesh3DShape.BillboardQuad || spec.Billboard;
                        entry.IsClippingFloor = !inAftermathSink &&
                                                b.min.y < FloorClipThresholdY &&
                                                !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, b.center.y);
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["shape"] = spec.Shape.ToString();
                entry.KeyParams["offset"] = TrackTelemetryEntry.VectorToList(spec.LocalOffset);
                entry.KeyParams["rotationEuler"] = TrackTelemetryEntry.VectorToList(spec.LocalRotationEuler);
                entry.KeyParams["baseScale3D"] = TrackTelemetryEntry.VectorToList(spec.BaseScale3D);
                entry.KeyParams["twoSided"] = spec.TwoSided;
                entry.KeyParams["uvWrapMode"] = spec.UvWrapMode.ToString();
                entry.KeyParams["aftermathTail"] = spec.AftermathTailDuration;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var meshArrays = compiled.CompiledMeshArrays;
            for (int i = 0; i < meshArrays.Count; i++) {
                FxCompiledMeshArray ma = meshArrays[i];
                TrackArraySpec spec = ma.Spec;
                float effDur = Mathf.Max(0.01f, spec.ItemDuration > 0f ? spec.ItemDuration : (spec.Duration > 0f ? spec.Duration : defaultDur));
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                bool isVisible = !ma.IsMuted && ma.LastEvaluatedActive && ma.ActiveInstanceCount > 0;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    ma.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    ma.SharedMesh,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"MA{i + 1}",
                    name: spec.Name,
                    kind: "MeshArray",
                    sourceMap: sourceMap,
                    categoryPrefix: "MeshArray",
                    fallbackDslMethod: "AddMeshArray",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: !string.IsNullOrEmpty(spec.CustomMesh3DName)
                        ? spec.CustomMesh3DName
                        : (spec.UseVerticalQuad ? "VerticalQuad" : (spec.UsePlanarQuad ? "PlanarQuad" : spec.Shape.ToString())),
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? ma.LastEvaluatedAlpha : 0f;
                entry.EvaluatedScale = scale;

                var clippingIndices = new List<object>();
                float worstClipMinY = float.PositiveInfinity;

                if (isVisible) {
                    bool isBillboard = spec.Shape == Mesh3DShape.BillboardQuad;
                    if (ma.PreviewRenderers != null && ma.PreviewRenderers.Length > 0) {
                        Bounds combined = default;
                        bool hasBounds = false;
                        for (int k = 0; k < ma.PreviewRenderers.Length; k++) {
                            MeshRenderer elemRend = ma.PreviewRenderers[k];
                            if (elemRend == null || !elemRend.enabled || !elemRend.gameObject.activeInHierarchy) {
                                continue;
                            }

                            Bounds eb = elemRend.bounds;
                            if (!IsFiniteBounds(eb)) {
                                continue;
                            }

                            if (!hasBounds) {
                                combined = eb;
                                hasBounds = true;
                            } else {
                                combined.Encapsulate(eb);
                            }

                            bool inElemAftermathSink = !spec.Looping &&
                                                       spec.AftermathSinkIntoGround &&
                                                       spec.AftermathTailDuration > 0f &&
                                                       ma.ElementLocalTimes != null &&
                                                       k < ma.ElementLocalTimes.Length &&
                                                       ma.ElementLocalTimes[k] > effDur;
                            if (!inElemAftermathSink &&
                                eb.min.y < FloorClipThresholdY &&
                                !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, eb.center.y)) {
                                clippingIndices.Add(k);
                                if (eb.min.y < worstClipMinY) {
                                    worstClipMinY = eb.min.y;
                                }
                            }
                        }

                        if (hasBounds) {
                            entry.HasValidBounds = true;
                            entry.WorldBoundsMin = combined.min;
                            entry.WorldBoundsMax = combined.max;
                            entry.WorldCentroid = combined.center;
                            entry.IsClippingFloor = clippingIndices.Count > 0;
                        }
                    } else if (ma.HasValidWorldBounds && IsFiniteBounds(ma.WorldBounds)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = ma.WorldBounds.min;
                        entry.WorldBoundsMax = ma.WorldBounds.max;
                        entry.WorldCentroid = ma.WorldBounds.center;
                        entry.IsClippingFloor = ma.WorldBounds.min.y < FloorClipThresholdY &&
                                                !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard, ma.WorldBounds.center.y);
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["layoutKind"] = spec.LayoutKind.ToString();
                entry.KeyParams["totalElementCount"] = spec.Count;
                entry.KeyParams["activeElementCount"] = ma.ActiveInstanceCount;
                entry.KeyParams["bilateralPairs"] = spec.BilateralPairs;
                entry.KeyParams["staggerDelay"] = spec.StaggerDelay;
                entry.KeyParams["hasPhaseWave"] = spec.HasPhaseWave;
                if (clippingIndices.Count > 0) {
                    entry.KeyParams["clippingElementIndices"] = clippingIndices;
                    if (FxAuditPreferences.AttachAuditMessages) {
                        entry.KeyParams["clippingElementMinY"] = worstClipMinY;
                    }
                }

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var shields = compiled.CompiledShields;
            for (int i = 0; i < shields.Count; i++) {
                FxCompiledShield cs = shields[i];
                ShieldSpec spec = cs.Spec;
                float norm = compiled.Blueprint.Meta.IsLooping
                    ? Mathf.Repeat(Mathf.Max(0f, elapsedSeconds), defaultDur) / defaultDur
                    : Mathf.Clamp01(elapsedSeconds / defaultDur);

                bool isVisible = !cs.IsMuted &&
                                 cs.Renderer != null &&
                                 cs.Renderer.enabled &&
                                 cs.Renderer.gameObject.activeInHierarchy;
                float alphaVal = isVisible
                    ? spec.Alpha * (spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f)
                    : 0f;
                float scaleVal = (spec.ScaleCurve != null ? spec.ScaleCurve.Evaluate(norm) : 1f) * scale;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    cs.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    cs.MeshFilter != null ? cs.MeshFilter.sharedMesh : null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"SH{i + 1}",
                    name: spec.Name,
                    kind: "ShieldSphere",
                    sourceMap: sourceMap,
                    categoryPrefix: "Shield",
                    fallbackDslMethod: "AddShieldSphere",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: spec.UvWrapMode == UvWrapMode.TriplanarLocal ? "GeodesicSphere" : "UvSphere",
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = elapsedSeconds;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = alphaVal;
                entry.EvaluatedScale = scaleVal;

                if (isVisible) {
                    Bounds b = cs.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = b.min.y < FloorClipThresholdY &&
                                                !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard: false, b.center.y);
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["radius"] = spec.Radius;
                entry.KeyParams["offset"] = TrackTelemetryEntry.VectorToList(spec.LocalOffset);
                entry.KeyParams["fresnelPower"] = spec.FresnelPower;
                entry.KeyParams["pulseSpeed"] = spec.PulseSpeed;
                entry.KeyParams["uvWrapMode"] = spec.UvWrapMode.ToString();

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var boundShells = compiled.CompiledBoundMeshShells;
            for (int i = 0; i < boundShells.Count; i++) {
                FxCompiledBoundMeshShell bs = boundShells[i];
                BoundMeshShellSpec spec = bs.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                bool isVisible = !bs.IsMuted &&
                                 bs.Renderer != null &&
                                 bs.Renderer.enabled &&
                                 bs.Renderer.gameObject.activeInHierarchy;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    bs.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    bs.MeshFilter != null ? bs.MeshFilter.sharedMesh : null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"BS{i + 1}",
                    name: spec.Name,
                    kind: "BoundMeshShell",
                    sourceMap: sourceMap,
                    categoryPrefix: "BoundMeshShell",
                    fallbackDslMethod: "AddBoundMeshShell",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: bs.MeshFilter != null && bs.MeshFilter.sharedMesh != null ? bs.MeshFilter.sharedMesh.name : "BoundMesh",
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? bs.LastEvaluatedAlpha : 0f;
                entry.EvaluatedScale = bs.LastEvaluatedScale * scale;

                if (isVisible) {
                    Bounds b = bs.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = b.min.y < FloorClipThresholdY &&
                                                !IsTrackExemptFromFloorClip(ownerTypeName, spec.CustomShaderName, isBillboard: false, b.center.y);
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["shellExtrude"] = spec.ShellExtrude;
                entry.KeyParams["fresnelPower"] = spec.FresnelPower;
                entry.KeyParams["uvWrapMode"] = spec.UvWrapMode.ToString();

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var gpuFields = compiled.CompiledGpuFields;
            for (int i = 0; i < gpuFields.Count; i++) {
                FxCompiledGpuField gf = gpuFields[i];
                GpuFieldSpec spec = gf.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                bool isVisible = !gf.IsMuted &&
                                 gf.Renderer != null &&
                                 gf.Renderer.enabled &&
                                 gf.Renderer.gameObject.activeInHierarchy;

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    spec.CustomShaderName,
                    gf.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    gf.Mesh,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"GF{i + 1}",
                    name: spec.Name,
                    kind: "GpuField",
                    sourceMap: sourceMap,
                    categoryPrefix: "GpuField",
                    fallbackDslMethod: "AddGpuField",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: spec.CustomShapeName,
                    customMeshName: spec.FillMode.ToString(),
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? gf.LastEvaluatedAlpha : 0f;
                entry.EvaluatedScale = gf.LastEvaluatedScale * scale;
                entry.AliveParticles = isVisible ? spec.Count : 0;

                if (isVisible) {
                    Bounds b = gf.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = !spec.AllowSubGround && b.min.y < FloorClipThresholdY;
                    }
                }

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["fillMode"] = spec.FillMode.ToString();
                entry.KeyParams["particleCount"] = spec.Count;
                entry.KeyParams["allowSubGround"] = spec.AllowSubGround;
                entry.KeyParams["offset"] = TrackTelemetryEntry.VectorToList(spec.LocalOffset);

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var outerShells = compiled.CompiledOuterShells;
            for (int i = 0; i < outerShells.Count; i++) {
                FxCompiledOuterShell os = outerShells[i];
                bool isVisible = !os.IsMuted &&
                                 os.Renderer != null &&
                                 os.Renderer.enabled &&
                                 os.Renderer.gameObject.activeInHierarchy;

                string fallbackCategory = os.ParentKind switch {
                    FxOuterShellParentKind.Shield => "Shield",
                    FxOuterShellParentKind.Mesh3D => "Mesh3D",
                    _ => "BoundMeshShell"
                };

                ResolveShaderAndMeshCounts(
                    ownerTypeName,
                    os.ResolvedCustomShaderKey,
                    os.ResolvedCustomShaderKey,
                    os.CustomShaderBlendMode,
                    os.MeshFilter != null ? os.MeshFilter.sharedMesh : null,
                    out string shaderSrc,
                    out string customShaderId,
                    out string recipeStr,
                    out string blendStr,
                    out int vertCount,
                    out int triCount);

                var entry = CreateBaseEntry(
                    tag: $"OS{i + 1}",
                    name: os.Name,
                    kind: os.IsEcho ? "PulseEcho" : "OuterShell",
                    sourceMap: sourceMap,
                    categoryPrefix: fallbackCategory,
                    fallbackDslMethod: os.IsEcho ? "PulseEcho" : "AddOuterShell",
                    shaderSource: shaderSrc,
                    customShaderId: customShaderId,
                    recipeId: recipeStr,
                    blendMode: blendStr,
                    customShapeName: os.CustomShapeName,
                    customMeshName: os.ParentTrackName,
                    vertexCount: vertCount,
                    triangleCount: triCount);

                entry.IsVisible = isVisible;
                entry.LocalTime = elapsedSeconds;
                entry.NormalizedProgress = Mathf.Clamp01(elapsedSeconds / defaultDur);
                entry.EvaluatedAlpha = isVisible ? 1f : 0f;
                entry.EvaluatedScale = os.Transform != null ? os.Transform.localScale.x : scale;

                if (isVisible) {
                    Bounds b = os.Renderer.bounds;
                    if (IsFiniteBounds(b)) {
                        entry.HasValidBounds = true;
                        entry.WorldBoundsMin = b.min;
                        entry.WorldBoundsMax = b.max;
                        entry.WorldCentroid = b.center;
                        entry.IsClippingFloor = b.min.y < FloorClipThresholdY;
                    }
                }

                entry.KeyParams["parentTrack"] = os.ParentTrackName ?? string.Empty;
                entry.KeyParams["isEcho"] = os.IsEcho;
                entry.KeyParams["echoIndex"] = os.EchoIndex;

                ProjectBoundsToScreen(entry, camera);
                results.Add(entry);
            }

            var lights = compiled.CompiledLights;
            for (int i = 0; i < lights.Count; i++) {
                FxCompiledLight cl = lights[i];
                LightSpec spec = cl.Spec;
                float effDur = Mathf.Max(0.01f, spec.Duration > 0f ? spec.Duration : defaultDur);
                float localTime = elapsedSeconds - spec.StartTime;
                float norm = compiled.Blueprint.Meta.IsLooping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), effDur) / effDur
                    : Mathf.Clamp01(localTime / effDur);

                bool isVisible = !cl.IsMuted &&
                                 cl.Light != null &&
                                 cl.Light.enabled &&
                                 cl.Light.gameObject.activeInHierarchy &&
                                 cl.Light.intensity > 1e-4f;

                var entry = CreateBaseEntry(
                    tag: $"L{i + 1}",
                    name: spec.Name,
                    kind: "PulseLight",
                    sourceMap: sourceMap,
                    categoryPrefix: "Light",
                    fallbackDslMethod: "AddPulseLight",
                    shaderSource: "Light",
                    customShaderId: string.Empty,
                    recipeId: string.Empty,
                    blendMode: "Light",
                    customShapeName: string.Empty,
                    customMeshName: string.Empty,
                    vertexCount: 0,
                    triangleCount: 0);

                entry.IsVisible = isVisible;
                entry.LocalTime = localTime;
                entry.NormalizedProgress = norm;
                entry.EvaluatedAlpha = isVisible ? cl.Light.intensity : 0f;
                entry.EvaluatedScale = scale;
                entry.WorldCentroid = cl.Light != null ? cl.Light.transform.position : compiled.RootTransform.position;

                entry.KeyParams["socket"] = spec.Socket.ToString();
                entry.KeyParams["peakIntensity"] = spec.PeakIntensity;
                entry.KeyParams["range"] = spec.Range;
                entry.KeyParams["offset"] = TrackTelemetryEntry.VectorToList(spec.LocalOffset);

                if (isVisible) {
                    ProjectPointToScreen(entry, entry.WorldCentroid, camera);
                }

                results.Add(entry);
            }

            return results;
        }

        public static List<TrackAnomalyEntry> DetectAnomalies(
            IReadOnlyList<TrackTelemetryEntry> tracks,
            FxMeta meta,
            int frame) {
            var anomalies = new List<TrackAnomalyEntry>(4);
            if (tracks == null || tracks.Count == 0) {
                return anomalies;
            }

            FxMetricsBudget budget = FxMetricsBudget.Resolve(in meta);
            int totalParticles = 0;

            for (int i = 0; i < tracks.Count; i++) {
                TrackTelemetryEntry t = tracks[i];
                totalParticles += t.AliveParticles;

                if (!t.IsVisible) {
                    continue;
                }

                if (t.HasValidBounds && t.IsClippingFloor) {
                    string elemDetail = t.KeyParams != null &&
                                        t.KeyParams.TryGetValue("clippingElementIndices", out object idxObj) &&
                                        idxObj is List<object> idxList &&
                                        idxList.Count > 0
                        ? $" (clipping elements: [{string.Join(", ", idxList)}])"
                        : string.Empty;

                    anomalies.Add(new TrackAnomalyEntry {
                        Code = "FX_SIM_FLOOR_CLIPPING",
                        Severity = "Error",
                        TrackTag = t.Tag,
                        TrackName = t.Name,
                        SourceLocation = t.SourceLocation,
                        Frame = frame,
                        Value = t.WorldBoundsMin.y,
                        Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "Track [{0}] '{1}'{5} clips below floor (MinY={2:0.00}m < {3:0.00}m) at {4}.",
                            t.Tag,
                            t.Name,
                            t.WorldBoundsMin.y,
                            FloorClipThresholdY,
                            string.IsNullOrEmpty(t.SourceLocation) ? "<unknown>" : t.SourceLocation,
                            elemDetail),
                        FixHint = string.Empty
                    });
                }

                if (t.HasValidBounds && t.WorldBoundsMax.y > budget.MaxHeightY) {
                    anomalies.Add(new TrackAnomalyEntry {
                        Code = "FX_SIM_HEIGHT_OCCLUSION",
                        Severity = "Warning",
                        TrackTag = t.Tag,
                        TrackName = t.Name,
                        SourceLocation = t.SourceLocation,
                        Frame = frame,
                        Value = t.WorldBoundsMax.y,
                        Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "Track [{0}] '{1}' exceeds tier height limit ({2:0.00}m > {3:0.00}m) at {4}.",
                            t.Tag,
                            t.Name,
                            t.WorldBoundsMax.y,
                            budget.MaxHeightY,
                            string.IsNullOrEmpty(t.SourceLocation) ? "<unknown>" : t.SourceLocation),
                        FixHint = string.Empty
                    });
                }

                if (t.HasValidBounds && !t.IsOnScreen) {
                    anomalies.Add(new TrackAnomalyEntry {
                        Code = "FX_SIM_OFFSCREEN_TRACK",
                        Severity = "Warning",
                        TrackTag = t.Tag,
                        TrackName = t.Name,
                        SourceLocation = t.SourceLocation,
                        Frame = frame,
                        Value = 0f,
                        Message = $"Track [{t.Tag}] '{t.Name}' is active outside the camera frustum at frame {frame}.",
                        FixHint = string.Empty
                    });
                }
            }

            if (totalParticles > budget.MaxAliveParticles) {
                anomalies.Add(new TrackAnomalyEntry {
                    Code = "FX_SIM_PARTICLE_BUDGET",
                    Severity = "Error",
                    TrackTag = "ALL",
                    TrackName = meta.Id,
                    SourceLocation = string.Empty,
                    Frame = frame,
                    Value = totalParticles,
                    Message = $"Total alive particles ({totalParticles}) exceeds {meta.BudgetTier} budget ({budget.MaxAliveParticles}) at frame {frame}.",
                    FixHint = string.Empty
                });
            }

            return anomalies;
        }

        public static List<object> SerializeTracks(IReadOnlyList<TrackTelemetryEntry> tracks) {
            if (tracks == null) {
                return new List<object>(0);
            }

            var list = new List<object>(tracks.Count);
            for (int i = 0; i < tracks.Count; i++) {
                list.Add(tracks[i].ToJsonDictionary());
            }

            return list;
        }

        public static List<object> SerializeAnomalies(IReadOnlyList<TrackAnomalyEntry> anomalies) {
            if (anomalies == null) {
                return new List<object>(0);
            }

            var list = new List<object>(anomalies.Count);
            for (int i = 0; i < anomalies.Count; i++) {
                list.Add(anomalies[i].ToJsonDictionary());
            }

            return list;
        }

        private static TrackTelemetryEntry CreateBaseEntry(
            string tag,
            string name,
            string kind,
            TrackSourceMap sourceMap,
            string categoryPrefix,
            string fallbackDslMethod,
            string shaderSource,
            string customShaderId,
            string recipeId,
            string blendMode,
            string customShapeName,
            string customMeshName,
            int vertexCount,
            int triangleCount) {
            TrackSourceOrigin origin = sourceMap?.FindOrigin(name, categoryPrefix);
            string resolvedFile = origin != null ? origin.FilePath : (sourceMap?.FilePath ?? string.Empty);
            int startLine = origin != null ? origin.StartLine : 0;
            int endLine = origin != null ? origin.EndLine : 0;
            string sourceLoc = origin != null ? origin.SourceLocation : resolvedFile;

            return new TrackTelemetryEntry {
                Tag = tag,
                Name = name ?? string.Empty,
                Kind = kind,
                SourceFile = resolvedFile ?? string.Empty,
                SourceLocation = sourceLoc,
                SourceLine = startLine,
                SourceEndLine = endLine,
                DslMethod = origin != null ? origin.DslMethod : fallbackDslMethod,
                SummarySnippet = origin != null ? origin.SummarySnippet : string.Empty,
                ShaderSource = shaderSource ?? "Custom",
                CustomShaderId = customShaderId ?? string.Empty,
                RecipeId = recipeId ?? string.Empty,
                BlendMode = blendMode ?? string.Empty,
                CustomShapeName = customShapeName ?? string.Empty,
                CustomMeshName = customMeshName ?? string.Empty,
                VertexCount = vertexCount,
                TriangleCount = triangleCount
            };
        }

        private static void ResolveShaderAndMeshCounts(
            string ownerTypeName,
            string customShaderName,
            string resolvedCustomKey,
            BlendModeKind customBlendMode,
            Mesh mesh,
            out string shaderSource,
            out string customShaderId,
            out string recipeStr,
            out string blendMode,
            out int vertexCount,
            out int triangleCount) {
            shaderSource = "Custom";
            customShaderId = !string.IsNullOrEmpty(resolvedCustomKey)
                ? resolvedCustomKey
                : (customShaderName ?? string.Empty);
            recipeStr = string.Empty;
            blendMode = ResolveCustomShaderBlendLabel(
                ownerTypeName,
                !string.IsNullOrEmpty(customShaderName) ? customShaderName : resolvedCustomKey,
                customBlendMode);

            ReadMeshCountsZeroGc(mesh, out vertexCount, out triangleCount);
        }

        private static string ResolveCustomShaderBlendLabel(
            string ownerTypeName,
            string customShaderName,
            BlendModeKind fallbackBlend) {
            string snippetBlend = FxCustomShaderGenerator.TryResolveSnippetBlendName(ownerTypeName, customShaderName);
            return !string.IsNullOrEmpty(snippetBlend) ? snippetBlend : fallbackBlend.ToString();
        }

        private static void ReadMeshCountsZeroGc(Mesh mesh, out int vertexCount, out int triangleCount) {
            if (mesh == null) {
                vertexCount = 0;
                triangleCount = 0;
                return;
            }

            vertexCount = mesh.vertexCount;
            uint totalIndices = 0;
            int subCount = mesh.subMeshCount;
            for (int s = 0; s < subCount; s++) {
                totalIndices += mesh.GetIndexCount(s);
            }

            triangleCount = (int)(totalIndices / 3u);
        }

        private static bool IsTrackExemptFromFloorClip(
            string ownerTypeName,
            string customShaderName,
            bool isBillboard,
            float centerY) {
            if (!FxCustomShaderGenerator.TryResolveSnippetFloorClipInfo(
                    ownerTypeName,
                    customShaderName,
                    out bool hasGpuFloorClip,
                    out bool isSoftFloorClip,
                    out float fadeMeters)) {
                return false;
            }

            if ((isBillboard && hasGpuFloorClip) || isSoftFloorClip) {
                return centerY >= -Mathf.Max(fadeMeters, 0.05f);
            }

            return false;
        }

        private static bool TryComputeEmitterParticleBounds(
            ParticleSystem ps,
            out int aliveCount,
            out Bounds bounds,
            out float minCenterY) {
            aliveCount = 0;
            bounds = default;
            minCenterY = 0f;

            ParticleSystem.MainModule main = ps.main;
            int maxParticles = Mathf.Max(1, main.maxParticles);
            if (maxParticles > s_particleScratch.Length) {
                int nextSize = s_particleScratch.Length;
                while (nextSize < maxParticles) {
                    nextSize *= 2;
                }

                s_particleScratch = new ParticleSystem.Particle[nextSize];
            }

            int count = ps.GetParticles(s_particleScratch);
            aliveCount = count;
            if (count <= 0) {
                return false;
            }

            ParticleSystemSimulationSpace simSpace = main.simulationSpace;
            Transform spaceTransform = simSpace == ParticleSystemSimulationSpace.Local
                ? ps.transform
                : (simSpace == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null);

            bool hasBounds = false;
            minCenterY = float.PositiveInfinity;
            for (int i = 0; i < count; i++) {
                Vector3 pos = s_particleScratch[i].position;
                if (spaceTransform != null) {
                    pos = spaceTransform.TransformPoint(pos);
                }

                if (pos.y < minCenterY) {
                    minCenterY = pos.y;
                }

                float size = Mathf.Max(0f, s_particleScratch[i].GetCurrentSize(ps));
                Vector3 extent = new Vector3(size * 0.5f, size * 0.5f, size * 0.5f);

                if (!hasBounds) {
                    bounds = new Bounds(pos, extent * 2f);
                    hasBounds = true;
                } else {
                    bounds.Encapsulate(pos - extent);
                    bounds.Encapsulate(pos + extent);
                }
            }

            return hasBounds;
        }

        private static bool TryComputeTrailBounds(
            TrailRenderer tr,
            TrailSpec spec,
            float scale,
            out Bounds bounds) {
            bounds = default;
            int count = tr.positionCount;
            if (count <= 0) {
                return false;
            }

            float halfWidth = Mathf.Max(spec.StartWidth, spec.EndWidth) * 0.5f * scale;
            Vector3 extent = new Vector3(halfWidth, halfWidth, halfWidth);
            Vector3 first = tr.GetPosition(0);
            bounds = new Bounds(first, extent * 2f);

            for (int i = 1; i < count; i++) {
                Vector3 p = tr.GetPosition(i);
                bounds.Encapsulate(p - extent);
                bounds.Encapsulate(p + extent);
            }

            return true;
        }

        private static bool IsFiniteBounds(Bounds b) {
            return IsFiniteVec(b.min) && IsFiniteVec(b.max);
        }

        private static bool IsFiniteVec(Vector3 v) {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
                   !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
                   !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }

        private static void ProjectBoundsToScreen(TrackTelemetryEntry entry, Camera camera) {
            if (camera == null || !entry.IsVisible || !entry.HasValidBounds) {
                return;
            }

            Matrix4x4 viewMat = camera.worldToCameraMatrix;
            Matrix4x4 projMat = camera.projectionMatrix;
            float nearClipZ = -(camera.nearClipPlane + 0.01f);

            Vector3 min = entry.WorldBoundsMin;
            Vector3 max = entry.WorldBoundsMax;
            Vector3[] corners = {
                new Vector3(min.x, min.y, min.z),
                new Vector3(max.x, min.y, min.z),
                new Vector3(max.x, min.y, max.z),
                new Vector3(min.x, min.y, max.z),
                new Vector3(min.x, max.y, min.z),
                new Vector3(max.x, max.y, min.z),
                new Vector3(max.x, max.y, max.z),
                new Vector3(min.x, max.y, max.z)
            };

            float sMinX = float.MaxValue;
            float sMinY = float.MaxValue;
            float sMaxX = float.MinValue;
            float sMaxY = float.MinValue;
            int validCornerCount = 0;

            for (int i = 0; i < corners.Length; i++) {
                Vector3 viewPos = viewMat.MultiplyPoint3x4(corners[i]);
                if (viewPos.z > nearClipZ) {
                    continue;
                }

                Vector2 normPt = ViewPosToTopDownNorm(projMat, viewPos);
                if (float.IsNaN(normPt.x) || float.IsInfinity(normPt.x) ||
                    float.IsNaN(normPt.y) || float.IsInfinity(normPt.y)) {
                    continue;
                }

                validCornerCount++;
                if (normPt.x < sMinX) sMinX = normPt.x;
                if (normPt.y < sMinY) sMinY = normPt.y;
                if (normPt.x > sMaxX) sMaxX = normPt.x;
                if (normPt.y > sMaxY) sMaxY = normPt.y;
            }

            if (validCornerCount == 0) {
                entry.IsOnScreen = false;
                entry.HasScreenBBox = false;
                return;
            }

            bool intersectsViewport = sMaxX >= 0f && sMinX <= 1f && sMaxY >= 0f && sMinY <= 1f;
            entry.IsOnScreen = intersectsViewport;
            entry.HasScreenBBox = true;
            entry.ScreenBBoxMinX = Mathf.Clamp(sMinX, -0.5f, 1.5f);
            entry.ScreenBBoxMinY = Mathf.Clamp(sMinY, -0.5f, 1.5f);
            entry.ScreenBBoxMaxX = Mathf.Clamp(sMaxX, -0.5f, 1.5f);
            entry.ScreenBBoxMaxY = Mathf.Clamp(sMaxY, -0.5f, 1.5f);

            Vector3 centroidView = viewMat.MultiplyPoint3x4(entry.WorldCentroid);
            if (centroidView.z <= nearClipZ) {
                Vector2 cNorm = ViewPosToTopDownNorm(projMat, centroidView);
                entry.ScreenCentroidX = Mathf.Clamp01(cNorm.x);
                entry.ScreenCentroidY = Mathf.Clamp01(cNorm.y);
            } else {
                entry.ScreenCentroidX = Mathf.Clamp01((entry.ScreenBBoxMinX + entry.ScreenBBoxMaxX) * 0.5f);
                entry.ScreenCentroidY = Mathf.Clamp01((entry.ScreenBBoxMinY + entry.ScreenBBoxMaxY) * 0.5f);
            }
        }

        private static void ProjectPointToScreen(TrackTelemetryEntry entry, Vector3 worldPos, Camera camera) {
            if (camera == null) {
                return;
            }

            Matrix4x4 viewMat = camera.worldToCameraMatrix;
            Matrix4x4 projMat = camera.projectionMatrix;
            float nearClipZ = -(camera.nearClipPlane + 0.01f);

            Vector3 viewPos = viewMat.MultiplyPoint3x4(worldPos);
            if (viewPos.z > nearClipZ) {
                entry.IsOnScreen = false;
                return;
            }

            Vector2 norm = ViewPosToTopDownNorm(projMat, viewPos);
            if (float.IsNaN(norm.x) || float.IsInfinity(norm.x) ||
                float.IsNaN(norm.y) || float.IsInfinity(norm.y)) {
                entry.IsOnScreen = false;
                return;
            }

            entry.IsOnScreen = norm.x >= 0f && norm.x <= 1f && norm.y >= 0f && norm.y <= 1f;
            entry.ScreenCentroidX = Mathf.Clamp01(norm.x);
            entry.ScreenCentroidY = Mathf.Clamp01(norm.y);
        }

        private static Vector2 ViewPosToTopDownNorm(Matrix4x4 projMat, Vector3 viewPos) {
            Vector4 clip = projMat * new Vector4(viewPos.x, viewPos.y, viewPos.z, 1f);
            float invW = Mathf.Abs(clip.w) > 1e-6f ? 1f / clip.w : 1f;
            float ndcX = clip.x * invW;
            float ndcY = clip.y * invW;
            return new Vector2(ndcX * 0.5f + 0.5f, 1f - (ndcY * 0.5f + 0.5f));
        }
    }
}
