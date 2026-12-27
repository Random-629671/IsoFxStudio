using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Editor.Mcp;
using FxStudio.Editor.Staging;
using FxStudio.Shaders;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Editor.Auditor {
    public static partial class IsoFxSimAuditor {
        private const float DeadTrackMinAlpha = 0.03f;
        private const int FrozenTrackMinVisibleFrames = 15;
        private const float FrozenTrackMinActiveSpanSeconds = 0.30f;
        private const float FrozenTrackAlphaEpsilon = 0.01f;
        private const float FrozenTrackPosEpsilon = 0.01f;
        private const float FrozenTrackSizeEpsilon = 0.01f;
        private const float FrozenTrackRotEpsilonDeg = 0.5f;
        private const float FrozenTrackScaleEpsilon = 0.01f;
        private const float BlowoutErrorThreshold = 0.75f;

        internal readonly struct TrackFrameSample {
            public float WallTime { get; }
            public float FxTime { get; }
            public bool IsVisible { get; }
            public float Alpha { get; }
            public bool HasBounds { get; }
            public Vector3 BoundsMin { get; }
            public Vector3 BoundsMax { get; }
            public Vector3 Centroid { get; }

            public TrackFrameSample(
                float wallTime,
                float fxTime,
                bool isVisible,
                float alpha,
                bool hasBounds,
                Vector3 boundsMin,
                Vector3 boundsMax,
                Vector3 centroid) {
                WallTime = wallTime;
                FxTime = fxTime;
                IsVisible = isVisible;
                Alpha = alpha;
                HasBounds = hasBounds;
                BoundsMin = boundsMin;
                BoundsMax = boundsMax;
                Centroid = centroid;
            }
        }

        internal sealed class TrackContinuityHistory {
            public string Tag;
            public string Name;
            public string Kind;
            public string DslMethod;
            public string SourceFile;
            public string SourceLocation;
            public int SourceLine;
            public int SourceEndLine;
            public string ShaderSource;
            public string CustomShaderId;
            public string RecipeId;
            public string BlendMode;
            public string CustomShapeName;
            public string CustomMeshName;
            public int VertexCount;
            public int TriangleCount;
            public float ScheduledDuration;
            public bool IsLoopingTrack;
            public float EndCurveAlpha;
            public bool HasAlphaCurve;
            public float AlphaFadeTailRatio;
            public bool HasAbruptPop;
            public float PeakTime;
            public float PeakAlpha = -1f;
            public float MinVisibleAlpha = float.PositiveInfinity;
            public int PeakParticles;
            public int MinVisibleParticles = int.MaxValue;
            public int PeakTrailPoints;
            public int MinVisibleTrailPoints = int.MaxValue;
            public float MinY = float.PositiveInfinity;
            public float MaxY = float.NegativeInfinity;
            public bool HasAccumulatedBounds;
            public Vector3 BoundsMin;
            public Vector3 BoundsMax;
            public float MaxRadialExtentXZ;
            public bool HasFirstVisibleState;
            public Vector3 FirstVisibleCentroid;
            public Vector3 FirstVisibleBoundsSize;
            public bool HasFirstVisibleTransform;
            public Quaternion FirstVisibleRotation = Quaternion.identity;
            public Vector3 FirstVisibleScale = Vector3.one;
            public float MaxCentroidDrift;
            public float MaxBoundsSizeDrift;
            public float MaxRotationAngleDriftDeg;
            public float MaxScaleDrift;
            public float FirstVisibleFxTime = -1f;
            public float LastVisibleFxTime = -1f;
            public bool HasScreenBBox;
            public float ScreenMinX = float.PositiveInfinity;
            public float ScreenMinY = float.PositiveInfinity;
            public float ScreenMaxX = float.NegativeInfinity;
            public float ScreenMaxY = float.NegativeInfinity;
            public int VisibleFrames;
            public int OffscreenFrames;
            public float FirstOffscreenTime = -1f;
            public bool IsClippingFloor;
            public float MeanSaturation;
            public float PeakRadialSpeedMps;
            public float InitialAccelRatio;
            public string DecalSilhouetteKind;
            public int DecalRadialPeakCount;
            public float DecalOuterRingRatio;
            public float DecalAngularFillRatio;
            public float DecalAngularUniformity;
            public float DecalFloorLumaLift;
            public float DecalOrphanAftermathSeconds;
            public readonly List<TrackFrameSample> Samples = new List<TrackFrameSample>(128);
        }

        internal sealed class ContinuityRecorder {
            private readonly Dictionary<string, TrackContinuityHistory> _byTag =
                new Dictionary<string, TrackContinuityHistory>(StringComparer.Ordinal);
            private readonly List<string> _orderedTags = new List<string>(16);
            private readonly Dictionary<int, List<(int IndexA, int IndexB, float BiasDiff, float Time, Vector2 CenterXZ)>> _zFightEvents =
                new Dictionary<int, List<(int, int, float, float, Vector2)>>();
            private readonly TrackSourceMap _sourceMap;
            private readonly FxCompiledInstance _instance;
            private readonly float _scanWallDuration;
            private readonly float _decalZFightMinBiasDelta;

            public IReadOnlyList<string> OrderedTags => _orderedTags;
            public float ScanWallDuration => _scanWallDuration;

            public ContinuityRecorder(
                FxCompiledInstance instance,
                TrackSourceMap sourceMap,
                float scanWallDuration,
                float decalZFightMinBiasDelta = 0.003f) {
                _instance = instance;
                _sourceMap = sourceMap;
                _scanWallDuration = scanWallDuration;
                _decalZFightMinBiasDelta = decalZFightMinBiasDelta;
            }

            public TrackContinuityHistory GetHistory(string tag) {
                return _byTag.TryGetValue(tag, out TrackContinuityHistory h) ? h : null;
            }

            public bool RecordSample(
                IsoStagingRig rig,
                FxCompiledInstance instance,
                float wallTime,
                float fxTime,
                int stepIndex,
                ref bool hasSweptBounds,
                ref Vector3 sweptMin,
                ref Vector3 sweptMax) {
                List<TrackTelemetryEntry> entries = FxTrackTelemetryCollector.CollectFromCompiledInstance(
                    instance,
                    _sourceMap,
                    fxTime,
                    rig.StageCamera);

                Vector3 rootPos = instance != null && instance.RootTransform != null
                    ? instance.RootTransform.position
                    : Vector3.zero;
                Vector2 rootOriginXZ = new Vector2(rootPos.x, rootPos.z);

                bool anyTrackVisible = false;
                for (int i = 0; i < entries.Count; i++) {
                    TrackTelemetryEntry e = entries[i];
                    if (!_byTag.TryGetValue(e.Tag, out TrackContinuityHistory hist)) {
                        hist = CreateTrackHistory(e, instance);
                        _byTag[e.Tag] = hist;
                        _orderedTags.Add(e.Tag);
                    }

                    hist.Samples.Add(new TrackFrameSample(
                        wallTime,
                        fxTime,
                        e.IsVisible,
                        e.EvaluatedAlpha,
                        e.HasValidBounds,
                        e.WorldBoundsMin,
                        e.WorldBoundsMax,
                        e.WorldCentroid));

                    if (e.VertexCount > hist.VertexCount) {
                        hist.VertexCount = e.VertexCount;
                    }

                    if (e.TriangleCount > hist.TriangleCount) {
                        hist.TriangleCount = e.TriangleCount;
                    }

                    if (e.AliveParticles > hist.PeakParticles) {
                        hist.PeakParticles = e.AliveParticles;
                    }

                    if (e.TrailPoints > hist.PeakTrailPoints) {
                        hist.PeakTrailPoints = e.TrailPoints;
                    }

                    if (e.IsVisible) {
                        anyTrackVisible = true;
                        hist.VisibleFrames++;

                        if (hist.FirstVisibleFxTime < 0f) {
                            hist.FirstVisibleFxTime = fxTime;
                        }

                        hist.LastVisibleFxTime = fxTime;

                        if (e.EvaluatedAlpha > hist.PeakAlpha) {
                            hist.PeakAlpha = e.EvaluatedAlpha;
                            hist.PeakTime = fxTime;
                        }

                        if (e.EvaluatedAlpha < hist.MinVisibleAlpha) {
                            hist.MinVisibleAlpha = e.EvaluatedAlpha;
                        }

                        if (e.AliveParticles < hist.MinVisibleParticles) {
                            hist.MinVisibleParticles = e.AliveParticles;
                        }

                        if (e.TrailPoints < hist.MinVisibleTrailPoints) {
                            hist.MinVisibleTrailPoints = e.TrailPoints;
                        }

                        if (e.IsClippingFloor) {
                            hist.IsClippingFloor = true;
                        }

                        if (e.HasValidBounds) {
                            Vector3 size = e.WorldBoundsMax - e.WorldBoundsMin;
                            if (!hist.HasFirstVisibleState) {
                                hist.HasFirstVisibleState = true;
                                hist.FirstVisibleCentroid = e.WorldCentroid;
                                hist.FirstVisibleBoundsSize = size;
                            } else {
                                float cDrift = Vector3.Distance(e.WorldCentroid, hist.FirstVisibleCentroid);
                                if (cDrift > hist.MaxCentroidDrift) {
                                    hist.MaxCentroidDrift = cDrift;
                                }

                                float sDrift = Vector3.Distance(size, hist.FirstVisibleBoundsSize);
                                if (sDrift > hist.MaxBoundsSizeDrift) {
                                    hist.MaxBoundsSizeDrift = sDrift;
                                }
                            }

                            if (e.WorldBoundsMin.y < hist.MinY) hist.MinY = e.WorldBoundsMin.y;
                            if (e.WorldBoundsMax.y > hist.MaxY) hist.MaxY = e.WorldBoundsMax.y;

                            float dxMin = e.WorldBoundsMin.x - rootOriginXZ.x;
                            float dzMin = e.WorldBoundsMin.z - rootOriginXZ.y;
                            float dxMax = e.WorldBoundsMax.x - rootOriginXZ.x;
                            float dzMax = e.WorldBoundsMax.z - rootOriginXZ.y;
                            float r0 = Mathf.Sqrt(dxMin * dxMin + dzMin * dzMin);
                            float r1 = Mathf.Sqrt(dxMax * dxMax + dzMin * dzMin);
                            float r2 = Mathf.Sqrt(dxMin * dxMin + dzMax * dzMax);
                            float r3 = Mathf.Sqrt(dxMax * dxMax + dzMax * dzMax);
                            float cornerR = Mathf.Max(Mathf.Max(r0, r1), Mathf.Max(r2, r3));
                            if (cornerR > hist.MaxRadialExtentXZ) {
                                hist.MaxRadialExtentXZ = cornerR;
                            }

                            if (!hist.HasAccumulatedBounds) {
                                hist.HasAccumulatedBounds = true;
                                hist.BoundsMin = e.WorldBoundsMin;
                                hist.BoundsMax = e.WorldBoundsMax;
                            } else {
                                hist.BoundsMin = Vector3.Min(hist.BoundsMin, e.WorldBoundsMin);
                                hist.BoundsMax = Vector3.Max(hist.BoundsMax, e.WorldBoundsMax);
                            }

                            if (!hasSweptBounds) {
                                hasSweptBounds = true;
                                sweptMin = e.WorldBoundsMin;
                                sweptMax = e.WorldBoundsMax;
                            } else {
                                sweptMin = Vector3.Min(sweptMin, e.WorldBoundsMin);
                                sweptMax = Vector3.Max(sweptMax, e.WorldBoundsMax);
                            }

                            if (!e.IsOnScreen) {
                                hist.OffscreenFrames++;
                                if (hist.FirstOffscreenTime < 0f) {
                                    hist.FirstOffscreenTime = wallTime;
                                }
                            }
                        }

                        if (TryGetTrackTransform(instance, e.Tag, out Transform tr)) {
                            Quaternion rot = tr.rotation;
                            Vector3 lossyScale = tr.lossyScale;
                            if (!hist.HasFirstVisibleTransform) {
                                hist.HasFirstVisibleTransform = true;
                                hist.FirstVisibleRotation = rot;
                                hist.FirstVisibleScale = lossyScale;
                            } else {
                                float angDrift = Quaternion.Angle(rot, hist.FirstVisibleRotation);
                                if (angDrift > hist.MaxRotationAngleDriftDeg) {
                                    hist.MaxRotationAngleDriftDeg = angDrift;
                                }

                                float scaleDrift = Vector3.Distance(lossyScale, hist.FirstVisibleScale);
                                if (scaleDrift > hist.MaxScaleDrift) {
                                    hist.MaxScaleDrift = scaleDrift;
                                }
                            }
                        }

                        if (e.HasScreenBBox) {
                            hist.HasScreenBBox = true;
                            if (e.ScreenBBoxMinX < hist.ScreenMinX) hist.ScreenMinX = e.ScreenBBoxMinX;
                            if (e.ScreenBBoxMinY < hist.ScreenMinY) hist.ScreenMinY = e.ScreenBBoxMinY;
                            if (e.ScreenBBoxMaxX > hist.ScreenMaxX) hist.ScreenMaxX = e.ScreenBBoxMaxX;
                            if (e.ScreenBBoxMaxY > hist.ScreenMaxY) hist.ScreenMaxY = e.ScreenBBoxMaxY;
                        }
                    }
                }

                CheckDecalOverlapAtStep(instance, wallTime);
                return anyTrackVisible;
            }

            public void RecordSample(
                IsoStagingRig rig,
                FxCompiledInstance instance,
                float wallTime,
                float fxTime,
                int stepIndex) {
                bool dummyHas = false;
                Vector3 dummyMin = Vector3.zero;
                Vector3 dummyMax = Vector3.zero;
                RecordSample(rig, instance, wallTime, fxTime, stepIndex, ref dummyHas, ref dummyMin, ref dummyMax);
            }

            private static bool TryGetTrackTransform(FxCompiledInstance instance, string tag, out Transform tr) {
                tr = null;
                if (instance == null || string.IsNullOrEmpty(tag)) {
                    return false;
                }

                if (TryParseTrackTag(tag, "RB", out int rbIdx) && rbIdx < instance.CompiledRibbonTrails.Count) {
                    tr = instance.CompiledRibbonTrails[rbIdx].Renderer != null ? instance.CompiledRibbonTrails[rbIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "MA", out int maIdx) && maIdx < instance.CompiledMeshArrays.Count) {
                    MeshRenderer[] renderers = instance.CompiledMeshArrays[maIdx].PreviewRenderers;
                    if (renderers != null) {
                        for (int k = 0; k < renderers.Length; k++) {
                            if (renderers[k] != null && renderers[k].enabled) {
                                tr = renderers[k].transform;
                                return true;
                            }
                        }
                    }

                    return false;
                }

                if (TryParseTrackTag(tag, "SH", out int shIdx) && shIdx < instance.CompiledShields.Count) {
                    tr = instance.CompiledShields[shIdx].Renderer != null ? instance.CompiledShields[shIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "BS", out int bsIdx) && bsIdx < instance.CompiledBoundMeshShells.Count) {
                    tr = instance.CompiledBoundMeshShells[bsIdx].Renderer != null ? instance.CompiledBoundMeshShells[bsIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "GF", out int gfIdx) && gfIdx < instance.CompiledGpuFields.Count) {
                    tr = instance.CompiledGpuFields[gfIdx].Renderer != null ? instance.CompiledGpuFields[gfIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "OS", out int osIdx) && osIdx < instance.CompiledOuterShells.Count) {
                    tr = instance.CompiledOuterShells[osIdx].Renderer != null ? instance.CompiledOuterShells[osIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "D", out int dIdx) && dIdx < instance.CompiledDecals.Count) {
                    tr = instance.CompiledDecals[dIdx].Renderer != null ? instance.CompiledDecals[dIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "S", out int sIdx) && sIdx < instance.CompiledSlashes.Count) {
                    tr = instance.CompiledSlashes[sIdx].Renderer != null ? instance.CompiledSlashes[sIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "B", out int bIdx) && bIdx < instance.CompiledBeams.Count) {
                    tr = instance.CompiledBeams[bIdx].Renderer != null ? instance.CompiledBeams[bIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "M", out int mIdx) && mIdx < instance.CompiledMeshes3D.Count) {
                    tr = instance.CompiledMeshes3D[mIdx].Renderer != null ? instance.CompiledMeshes3D[mIdx].Renderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "E", out int eIdx) && eIdx < instance.CompiledEmitters.Count) {
                    tr = instance.CompiledEmitters[eIdx].ParticleSystem != null ? instance.CompiledEmitters[eIdx].ParticleSystem.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "T", out int tIdx) && tIdx < instance.CompiledTrails.Count) {
                    tr = instance.CompiledTrails[tIdx].TrailRenderer != null ? instance.CompiledTrails[tIdx].TrailRenderer.transform : null;
                    return tr != null;
                }

                if (TryParseTrackTag(tag, "L", out int lIdx) && lIdx < instance.CompiledLights.Count) {
                    tr = instance.CompiledLights[lIdx].Light != null ? instance.CompiledLights[lIdx].Light.transform : null;
                    return tr != null;
                }

                return false;
            }

            private void CheckDecalOverlapAtStep(
                FxCompiledInstance instance,
                float wallTime) {
                var decals = instance.CompiledDecals;
                if (decals.Count < 2) {
                    return;
                }

                for (int a = 0; a < decals.Count; a++) {
                    FxCompiledDecal da = decals[a];
                    if (da.IsMuted || da.Renderer == null || !da.Renderer.enabled) {
                        continue;
                    }

                    if (Mathf.Abs(da.Spec.LocalRotationEuler.x) > 15f ||
                        Mathf.Abs(da.Spec.LocalRotationEuler.z) > 15f) {
                        continue;
                    }

                    Bounds ba = da.Renderer.bounds;
                    for (int b = a + 1; b < decals.Count; b++) {
                        FxCompiledDecal db = decals[b];
                        if (db.IsMuted || db.Renderer == null || !db.Renderer.enabled) {
                            continue;
                        }

                        if (Mathf.Abs(db.Spec.LocalRotationEuler.x) > 15f ||
                            Mathf.Abs(db.Spec.LocalRotationEuler.z) > 15f) {
                            continue;
                        }

                        float biasDiff = Mathf.Abs(da.Spec.ElevationBias - db.Spec.ElevationBias);
                        if (biasDiff >= _decalZFightMinBiasDelta) {
                            continue;
                        }

                        Bounds bb = db.Renderer.bounds;
                        if (Mathf.Abs(ba.center.y - bb.center.y) >= 0.05f) {
                            continue;
                        }

                        bool xzOverlap = ba.min.x < bb.max.x && ba.max.x > bb.min.x &&
                                         ba.min.z < bb.max.z && ba.max.z > bb.min.z;
                        if (!xzOverlap) {
                            continue;
                        }

                        if (AreConcentricNonOverlappingRings(da.Spec, ba, db.Spec, bb)) {
                            continue;
                        }

                        int pairKey = (a << 12) | b;
                        if (!_zFightEvents.ContainsKey(pairKey)) {
                            var list = new List<(int, int, float, float, Vector2)> {
                                (a, b, biasDiff, wallTime, new Vector2((ba.center.x + bb.center.x) * 0.5f, (ba.center.z + bb.center.z) * 0.5f))
                            };
                            _zFightEvents[pairKey] = list;
                        }
                    }
                }
            }

            public IEnumerable<KeyValuePair<int, List<(int IndexA, int IndexB, float BiasDiff, float Time, Vector2 CenterXZ)>>> ZFightEvents => _zFightEvents;

            private static bool AreConcentricNonOverlappingRings(
                GroundDecalSpec sa,
                Bounds ba,
                GroundDecalSpec sb,
                Bounds bb) {
                if (sa.Shape != DecalShape.CircleRing || sb.Shape != DecalShape.CircleRing) {
                    return false;
                }

                float dx = ba.center.x - bb.center.x;
                float dz = ba.center.z - bb.center.z;
                float centerDist = Mathf.Sqrt(dx * dx + dz * dz);

                float rOuterA = Mathf.Max(ba.extents.x, ba.extents.z);
                float rOuterB = Mathf.Max(bb.extents.x, bb.extents.z);
                float rInnerA = rOuterA * Mathf.Clamp01(1f - Mathf.Clamp01(sa.RingThickness * 2.5f));
                float rInnerB = rOuterB * Mathf.Clamp01(1f - Mathf.Clamp01(sb.RingThickness * 2.5f));

                if (centerDist + rOuterA < rInnerB - 0.04f) {
                    return true;
                }

                if (centerDist + rOuterB < rInnerA - 0.04f) {
                    return true;
                }

                return false;
            }

            private static TrackContinuityHistory CreateTrackHistory(TrackTelemetryEntry e, FxCompiledInstance instance) {
                ResolveTrackTimingMetadata(
                    instance,
                    e.Tag,
                    out float scheduledDur,
                    out bool isLoopingTrack,
                    out float endCurveAlpha,
                    out bool hasAlphaCurve,
                    out float fadeTailRatio);

                return new TrackContinuityHistory {
                    Tag = e.Tag,
                    Name = e.Name,
                    Kind = e.Kind,
                    DslMethod = e.DslMethod,
                    SourceFile = e.SourceFile ?? string.Empty,
                    SourceLocation = e.SourceLocation,
                    SourceLine = e.SourceLine,
                    SourceEndLine = e.SourceEndLine,
                    ShaderSource = e.ShaderSource ?? "Custom",
                    CustomShaderId = e.CustomShaderId ?? string.Empty,
                    RecipeId = e.RecipeId ?? string.Empty,
                    BlendMode = e.BlendMode ?? string.Empty,
                    CustomShapeName = e.CustomShapeName ?? string.Empty,
                    CustomMeshName = e.CustomMeshName ?? string.Empty,
                    VertexCount = e.VertexCount,
                    TriangleCount = e.TriangleCount,
                    ScheduledDuration = scheduledDur,
                    IsLoopingTrack = isLoopingTrack,
                    EndCurveAlpha = endCurveAlpha,
                    HasAlphaCurve = hasAlphaCurve,
                    AlphaFadeTailRatio = fadeTailRatio
                };
            }
        }

        private static void CheckDeadAndFrozenTracks(
            ContinuityRecorder recorder,
            FxCompiledInstance instance,
            FxBlueprint bp,
            TrackSourceMap sourceMap,
            FxAuditReport report) {
            if (recorder == null || instance == null || bp == null || report == null) {
                return;
            }

            IReadOnlyList<string> tags = recorder.OrderedTags;
            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null) {
                    continue;
                }

                string loc = hist.SourceLocation ?? string.Empty;
                int line = hist.SourceLine;
                if (string.IsNullOrEmpty(loc)) {
                    ResolveSourceLocationAndLine(sourceMap, hist.Name, hist.Tag, out loc, out line);
                }

                float maxAlpha = hist.VisibleFrames > 0 ? Mathf.Max(0f, hist.PeakAlpha) : 0f;
                if (hist.VisibleFrames == 0 || maxAlpha < DeadTrackMinAlpha) {
                    bool isSubEmitter = string.Equals(hist.Kind, "SubEmitter", StringComparison.Ordinal);
                    FxAuditSeverity deadSev = isSubEmitter ? FxAuditSeverity.Info : FxAuditSeverity.Warning;
                    string deadFix = isSubEmitter
                        ? "Verify parent emitter triggers collision/death during the preview window or remove this unused sub-emitter."
                        : "Check StartTime/Duration, AlphaCurve, emission count, and shader alpha output — or remove this invisible track.";
                    report.AddIssue(
                        deadSev,
                        "FX_SIM_DEAD_TRACK",
                        FormatCriticIssueMessage(
                            hist.Tag,
                            hist.Name,
                            loc,
                            $"VisibleFrames={hist.VisibleFrames}, MaxAlpha={maxAlpha:0.000} ({hist.Kind})",
                            $"VisibleFrames>0, MaxAlpha>={DeadTrackMinAlpha:0.000}",
                            deadFix),
                        filePath: loc,
                        line: line,
                        trackName: hist.Name,
                        trackTag: hist.Tag,
                        timestamp: 0f,
                        fixHint: deadFix);
                    continue;
                }

                // Frozen track detection with calibrated exemptions for GPU-VS/ambient looping tracks.
                float activeSpan = (hist.FirstVisibleFxTime >= 0f && hist.LastVisibleFxTime >= hist.FirstVisibleFxTime)
                    ? (hist.LastVisibleFxTime - hist.FirstVisibleFxTime)
                    : 0f;
                if (hist.VisibleFrames < FrozenTrackMinVisibleFrames || activeSpan < FrozenTrackMinActiveSpanSeconds) {
                    continue;
                }

                if (string.Equals(hist.Kind, "GpuField", StringComparison.Ordinal)) {
                    continue;
                }

                if (bp.Meta.IsLooping &&
                    hist.IsLoopingTrack &&
                    (bp.Meta.Category == FxCategory.StatusAura ||
                     string.Equals(hist.Kind, "ShieldSphere", StringComparison.Ordinal) ||
                     string.Equals(hist.Kind, "PulseLight", StringComparison.Ordinal))) {
                    continue;
                }

                if (string.Equals(hist.Kind, "Beam", StringComparison.Ordinal) &&
                    TryParseTrackTag(hist.Tag, "B", out int bIdx) &&
                    bIdx < instance.CompiledBeams.Count &&
                    instance.CompiledBeams[bIdx].Spec.FlickerHz > 0.01f) {
                    continue;
                }

                float alphaDelta = float.IsPositiveInfinity(hist.MinVisibleAlpha)
                    ? 0f
                    : Mathf.Max(0f, hist.PeakAlpha - hist.MinVisibleAlpha);
                int particleDelta = hist.MinVisibleParticles == int.MaxValue
                    ? 0
                    : Mathf.Max(0, hist.PeakParticles - hist.MinVisibleParticles);
                int trailDelta = hist.MinVisibleTrailPoints == int.MaxValue
                    ? 0
                    : Mathf.Max(0, hist.PeakTrailPoints - hist.MinVisibleTrailPoints);

                bool isFrozen = alphaDelta <= FrozenTrackAlphaEpsilon &&
                                hist.MaxCentroidDrift <= FrozenTrackPosEpsilon &&
                                hist.MaxBoundsSizeDrift <= FrozenTrackSizeEpsilon &&
                                hist.MaxRotationAngleDriftDeg <= FrozenTrackRotEpsilonDeg &&
                                hist.MaxScaleDrift <= FrozenTrackScaleEpsilon &&
                                particleDelta == 0 &&
                                trailDelta == 0;
                if (!isFrozen) {
                    continue;
                }

                string frozenFix = (string.Equals(hist.Kind, "GroundDecal", StringComparison.Ordinal) ||
                                    string.Equals(hist.Kind, "GroundRing", StringComparison.Ordinal))
                    ? "Add an AlphaCurve fade/pulse, ScaleCurve pop, or AftermathTail so the decal reads as alive rather than static."
                    : "Add motion, rotation, scale curve, or alpha fade/pulse across the track lifecycle so it does not appear frozen.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_SIM_FROZEN_TRACK",
                    FormatCriticIssueMessage(
                        hist.Tag,
                        hist.Name,
                        loc,
                        $"Static for {activeSpan:0.00}s ({hist.VisibleFrames} frames; dAlpha={alphaDelta:0.000}, dPos={hist.MaxCentroidDrift:0.000}m, dSize={hist.MaxBoundsSizeDrift:0.000}m, dRot={hist.MaxRotationAngleDriftDeg:0.0}deg)",
                        "Transform/scale/alpha/count variation over active span",
                        frozenFix),
                    filePath: loc,
                    line: line,
                    trackName: hist.Name,
                    trackTag: hist.Tag,
                    timestamp: hist.FirstVisibleFxTime,
                    fixHint: frozenFix);
            }
        }

        private static void ResolveTrackTimingMetadata(
            FxCompiledInstance instance,
            string tag,
            out float scheduledDuration,
            out bool isLoopingTrack,
            out float endCurveAlpha,
            out bool hasAlphaCurve,
            out float fadeTailRatio) {
            float defaultDur = Mathf.Max(0.01f, instance.EffectiveDuration);
            scheduledDuration = defaultDur;
            isLoopingTrack = instance.Blueprint.Meta.IsLooping;
            endCurveAlpha = 0f;
            hasAlphaCurve = false;
            fadeTailRatio = 1f;

            if (TryParseTrackTag(tag, "D", out int dIdx) && dIdx < instance.CompiledDecals.Count) {
                GroundDecalSpec s = instance.CompiledDecals[dIdx].Spec;
                float baseDur = Mathf.Max(0.01f, s.Duration > 0f ? s.Duration : defaultDur);
                float tail = s.Looping ? 0f : Mathf.Max(0f, s.AftermathTailDuration);
                scheduledDuration = baseDur + tail;
                isLoopingTrack = s.Looping;
                if (tail > 0f) {
                    endCurveAlpha = 0f;
                    hasAlphaCurve = true;
                    fadeTailRatio = tail / scheduledDuration;
                } else {
                    EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                }

                return;
            }

            if (TryParseTrackTag(tag, "S", out int sIdx) && sIdx < instance.CompiledSlashes.Count) {
                SlashSpec s = instance.CompiledSlashes[sIdx].Spec;
                scheduledDuration = Mathf.Max(0.01f, s.Duration > 0f ? s.Duration : defaultDur);
                isLoopingTrack = false;
                EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                return;
            }

            if (TryParseTrackTag(tag, "B", out int bIdx) && bIdx < instance.CompiledBeams.Count) {
                BeamSpec s = instance.CompiledBeams[bIdx].Spec;
                scheduledDuration = Mathf.Max(0.01f, s.Duration > 0f ? s.Duration : defaultDur);
                isLoopingTrack = s.Looping;
                EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                return;
            }

            if (TryParseTrackTag(tag, "M", out int mIdx) && mIdx < instance.CompiledMeshes3D.Count) {
                Mesh3DSpec s = instance.CompiledMeshes3D[mIdx].Spec;
                float baseDur = Mathf.Max(0.01f, s.Duration > 0f ? s.Duration : defaultDur);
                float tail = s.Looping ? 0f : Mathf.Max(0f, s.AftermathTailDuration);
                scheduledDuration = baseDur + tail;
                isLoopingTrack = s.Looping;
                if (tail > 0f) {
                    endCurveAlpha = 0f;
                    hasAlphaCurve = true;
                    fadeTailRatio = tail / scheduledDuration;
                } else {
                    EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                }

                return;
            }

            if (TryParseTrackTag(tag, "MA", out int maIdx) && maIdx < instance.CompiledMeshArrays.Count) {
                TrackArraySpec s = instance.CompiledMeshArrays[maIdx].Spec;
                float baseDur = Mathf.Max(0.01f, s.ItemDuration > 0f ? s.ItemDuration : (s.Duration > 0f ? s.Duration : defaultDur));
                float tail = s.Looping ? 0f : Mathf.Max(0f, s.AftermathTailDuration);
                scheduledDuration = baseDur + tail;
                isLoopingTrack = s.Looping;
                if (tail > 0f) {
                    endCurveAlpha = 0f;
                    hasAlphaCurve = true;
                    fadeTailRatio = tail / scheduledDuration;
                } else {
                    EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                }

                return;
            }

            if (TryParseTrackTag(tag, "SH", out int shIdx) && shIdx < instance.CompiledShields.Count) {
                ShieldSpec s = instance.CompiledShields[shIdx].Spec;
                scheduledDuration = s.Duration > 0f ? s.Duration : defaultDur;
                isLoopingTrack = s.Duration <= 0f && instance.Blueprint.Meta.IsLooping;
                EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                return;
            }

            if (TryParseTrackTag(tag, "GF", out int gfIdx) && gfIdx < instance.CompiledGpuFields.Count) {
                GpuFieldSpec s = instance.CompiledGpuFields[gfIdx].Spec;
                float baseDur = Mathf.Max(0.01f, s.Duration > 0f ? s.Duration : defaultDur);
                float tail = s.Looping ? 0f : Mathf.Max(0f, s.AftermathTailDuration);
                scheduledDuration = baseDur + tail;
                isLoopingTrack = s.Looping;
                if (tail > 0f) {
                    endCurveAlpha = 0f;
                    hasAlphaCurve = true;
                    fadeTailRatio = tail / scheduledDuration;
                } else {
                    EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                }

                return;
            }

            if (TryParseTrackTag(tag, "BS", out int bsIdx) && bsIdx < instance.CompiledBoundMeshShells.Count) {
                BoundMeshShellSpec s = instance.CompiledBoundMeshShells[bsIdx].Spec;
                float baseDur = Mathf.Max(0.01f, s.Duration > 0f ? s.Duration : defaultDur);
                float tail = s.Looping ? 0f : Mathf.Max(0f, s.AftermathTailDuration);
                scheduledDuration = baseDur + tail;
                isLoopingTrack = s.Looping;
                if (tail > 0f) {
                    endCurveAlpha = 0f;
                    hasAlphaCurve = true;
                    fadeTailRatio = tail / scheduledDuration;
                } else {
                    EvaluateCurveEndStats(s.AlphaCurve, s.Alpha, out endCurveAlpha, out hasAlphaCurve, out fadeTailRatio);
                }
            }
        }

        private static void EvaluateCurveEndStats(
            AnimationCurve curve,
            float baseAlpha,
            out float endAlpha,
            out bool hasCurve,
            out float fadeTailRatio) {
            if (curve == null || curve.length == 0) {
                hasCurve = false;
                endAlpha = baseAlpha;
                fadeTailRatio = 0f;
                return;
            }

            hasCurve = true;
            endAlpha = baseAlpha * curve.Evaluate(1f);

            float peak = 0f;
            const int probes = 20;
            for (int i = 0; i <= probes; i++) {
                float u = i / (float)probes;
                float v = Mathf.Max(0f, curve.Evaluate(u));
                if (v > peak) {
                    peak = v;
                }
            }

            if (peak <= 1e-4f) {
                fadeTailRatio = 1f;
                return;
            }

            float highThresh = peak * 0.65f;
            float lowThresh = peak * 0.15f;
            float lastHighU = 0f;
            for (int i = probes; i >= 0; i--) {
                float u = i / (float)probes;
                if (curve.Evaluate(u) >= highThresh) {
                    lastHighU = u;
                    break;
                }
            }

            float firstLowU = 1f;
            for (int i = Mathf.RoundToInt(lastHighU * probes); i <= probes; i++) {
                float u = i / (float)probes;
                if (curve.Evaluate(u) <= lowThresh) {
                    firstLowU = u;
                    break;
                }
            }

            fadeTailRatio = Mathf.Max(0f, firstLowU - lastHighU);
        }

        private static bool TryParseTrackTag(string tag, string prefix, out int zeroBasedIndex) {
            zeroBasedIndex = -1;
            if (string.IsNullOrEmpty(tag) || !tag.StartsWith(prefix, StringComparison.Ordinal)) {
                return false;
            }

            if (!int.TryParse(tag.Substring(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int oneBased) || oneBased <= 0) {
                return false;
            }

            zeroBasedIndex = oneBased - 1;
            return true;
        }

        private static void CheckContinuity60Hz(
            ContinuityRecorder recorder,
            FxCompiledInstance instance,
            FxBlueprint bp,
            SimAuditOptions options,
            FxAuditReport report) {
            int abruptPopCount = 0;
            int flickerCount = 0;
            int teleportCount = 0;
            int zFightCount = 0;

            bool fxLooping = bp.Meta.IsLooping;
            string ownerTypeName = bp.OwnerDefinitionTypeName;
            IReadOnlyList<string> tags = recorder.OrderedTags;

            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null || hist.Samples.Count < 2) {
                    continue;
                }

                bool exemptAbruptPop = IsAbruptPopExemptKind(hist.Kind, instance, hist.Tag) ||
                                       hist.ScheduledDuration < 0.10f;
                bool isFastShortSlash = string.Equals(hist.Kind, "SlashArc", StringComparison.Ordinal) &&
                                        hist.ScheduledDuration < 0.22f &&
                                        hist.EndCurveAlpha <= 0.05f &&
                                        hist.AlphaFadeTailRatio >= 0.18f;
                bool isSnappyImpactFlash = bp.Meta.Category == FxCategory.Impact &&
                                           hist.ScheduledDuration <= 0.22f &&
                                           hist.HasAlphaCurve &&
                                           hist.EndCurveAlpha <= 0.15f;
                bool exemptFlicker = IsFlickerExemptKind(hist.Kind, instance, hist.Tag);
                bool exemptTeleport = IsTeleportExemptKind(hist.Kind, instance, hist.Tag);

                int n = hist.Samples.Count;
                int visibleRunLen = 0;
                int invisibleGapLen = 0;
                float lastVisibleWallTime = 0f;
                bool hasBeenVisible = false;
                bool reportedPop = false;
                bool reportedFlicker = false;
                bool reportedTeleport = false;

                for (int s = 0; s < n; s++) {
                    TrackFrameSample curr = hist.Samples[s];

                    if (curr.IsVisible) {
                        if (hasBeenVisible && invisibleGapLen > 0 && invisibleGapLen < 2 && !exemptFlicker && !reportedFlicker) {
                            reportedFlicker = true;
                            flickerCount++;
                            float gapMs = Mathf.Max(0f, (curr.WallTime - lastVisibleWallTime) * 1000f);
                            string flickerFix = "Smooth track visibility/alpha gating so it does not drop out for a single frame.";
                            report.AddIssue(
                                FxAuditSeverity.Warning,
                                "FX_SIM_MICRO_FLICKER",
                                FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"Gap={gapMs:0.0}ms (<2 frames) at t={curr.WallTime:0.000}s", "Gap>=2 frames or continuous visibility", flickerFix),
                                filePath: hist.SourceLocation,
                                line: hist.SourceLine,
                                trackName: hist.Name,
                                trackTag: hist.Tag,
                                timestamp: curr.WallTime,
                                fixHint: flickerFix);
                        }

                        hasBeenVisible = true;
                        lastVisibleWallTime = curr.WallTime;
                        invisibleGapLen = 0;
                        visibleRunLen++;

                        if (s >= 2 &&
                            !exemptTeleport &&
                            !reportedTeleport &&
                            curr.FxTime > hist.Samples[s - 1].FxTime + 1e-5f &&
                            hist.Samples[s - 1].FxTime > hist.Samples[s - 2].FxTime + 1e-5f &&
                            hist.Samples[s - 1].IsVisible &&
                            hist.Samples[s - 2].IsVisible &&
                            curr.HasBounds &&
                            hist.Samples[s - 1].HasBounds &&
                            hist.Samples[s - 2].HasBounds) {
                            Vector3 stepCurr = curr.Centroid - hist.Samples[s - 1].Centroid;
                            Vector3 stepPrev = hist.Samples[s - 1].Centroid - hist.Samples[s - 2].Centroid;
                            float accelJump = Vector3.Distance(stepCurr, stepPrev);
                            float jumpLimit = Mathf.Max(1.0f, stepPrev.magnitude * 2.5f);

                            if (stepCurr.magnitude > 0.80f && accelJump > jumpLimit) {
                                reportedTeleport = true;
                                teleportCount++;
                                string tpFix = "Smooth motion rig curves or reset velocity/socket transitions so centroid moves continuously.";
                                report.AddIssue(
                                    FxAuditSeverity.Warning,
                                    "FX_SIM_TELEPORT_DISCONTINUITY",
                                    FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"StepJump={stepCurr.magnitude:0.00}m (accelDelta={accelJump:0.00}m) at t={curr.WallTime:0.000}s", $"AccelDelta<={jumpLimit:0.00}m", tpFix),
                                    filePath: hist.SourceLocation,
                                    line: hist.SourceLine,
                                    trackName: hist.Name,
                                    trackTag: hist.Tag,
                                    timestamp: curr.WallTime,
                                    fixHint: tpFix);
                            }
                        }
                    } else {
                        if (visibleRunLen == 1 && !exemptFlicker && !reportedFlicker && !exemptAbruptPop) {
                            reportedFlicker = true;
                            flickerCount++;
                            string flickerFix = "Extend Duration or add a short fade tail so the track stays visible for at least 2 frames.";
                            report.AddIssue(
                                FxAuditSeverity.Warning,
                                "FX_SIM_MICRO_FLICKER",
                                FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"VisibleDuration=1 frame at t={hist.Samples[s - 1].WallTime:0.000}s", "VisibleDuration>=2 frames", flickerFix),
                                filePath: hist.SourceLocation,
                                line: hist.SourceLine,
                                trackName: hist.Name,
                                trackTag: hist.Tag,
                                timestamp: hist.Samples[s - 1].WallTime,
                                fixHint: flickerFix);
                        }

                        if (s > 0 &&
                            hist.Samples[s - 1].IsVisible &&
                            !exemptAbruptPop &&
                            !isFastShortSlash &&
                            !isSnappyImpactFlash &&
                            !reportedPop) {
                            TrackFrameSample prev = hist.Samples[s - 1];
                            bool isShortTailExempt = hist.ScheduledDuration <= 0.35f &&
                                                     (!hist.HasAlphaCurve || hist.EndCurveAlpha <= 0.25f || prev.Alpha <= 0.35f);
                            if (!isShortTailExempt) {
                                float actualFadeTailSeconds = hist.ScheduledDuration * hist.AlphaFadeTailRatio;
                                bool abruptAlphaOff = prev.Alpha > options.AbruptPopAlphaThreshold &&
                                                      (!hist.HasAlphaCurve || hist.EndCurveAlpha > 0.15f || actualFadeTailSeconds < 0.035f);

                                float dropInWindow = ComputeRecentMaxAlphaDrop(hist.Samples, s - 1, options.AbruptPopSteepDropWindowSeconds);
                                bool steepDropAtEnd = dropInWindow > options.AbruptPopSteepDropDelta &&
                                                      (hist.AlphaFadeTailRatio < 0.20f && hist.ScheduledDuration >= 0.18f);

                                if (abruptAlphaOff || steepDropAtEnd) {
                                    reportedPop = true;
                                    hist.HasAbruptPop = true;
                                    abruptPopCount++;
                                    FxAuditSeverity popSev = (hist.ScheduledDuration > 0.40f && prev.Alpha > 0.45f)
                                        ? FxAuditSeverity.Error
                                        : FxAuditSeverity.Info;
                                    string metric = abruptAlphaOff
                                        ? $"CutOffAlpha={prev.Alpha:0.00} at t={prev.FxTime:0.000}s"
                                        : $"AlphaDrop={dropInWindow:0.00} in <{options.AbruptPopSteepDropWindowSeconds * 1000f:0}ms at t={prev.FxTime:0.000}s";
                                    string popFix = "Fade AlphaCurve smoothly to 0 over the final >=40ms or add AftermathTailDuration.";
                                    report.AddIssue(
                                        popSev,
                                        "FX_SIM_ABRUPT_TRACK_POP",
                                        FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, metric, $"EndAlpha<={options.AbruptPopAlphaThreshold:0.00}", popFix),
                                        filePath: hist.SourceLocation,
                                        line: hist.SourceLine,
                                        trackName: hist.Name,
                                        trackTag: hist.Tag,
                                        timestamp: prev.WallTime,
                                        fixHint: popFix);
                                }
                            }
                        }

                        visibleRunLen = 0;
                        if (hasBeenVisible) {
                            invisibleGapLen++;
                        }
                    }
                }

                if (!fxLooping &&
                    !hist.IsLoopingTrack &&
                    !exemptAbruptPop &&
                    !isFastShortSlash &&
                    !isSnappyImpactFlash &&
                    !reportedPop) {
                    TrackFrameSample last = hist.Samples[n - 1];
                    bool isEndShortTailExempt = hist.ScheduledDuration <= 0.35f &&
                                                (!hist.HasAlphaCurve || hist.EndCurveAlpha <= 0.25f || last.Alpha <= 0.35f);
                    if (last.IsVisible && last.Alpha > options.AbruptPopAlphaThreshold && !isEndShortTailExempt) {
                        hist.HasAbruptPop = true;
                        abruptPopCount++;
                        FxAuditSeverity endPopSev = (hist.ScheduledDuration > 0.40f && last.Alpha > 0.45f)
                            ? FxAuditSeverity.Error
                            : FxAuditSeverity.Info;
                        string endPopFix = "Fade AlphaCurve to 0 before Meta.Duration ends or extend Meta.Duration / AftermathTailDuration.";
                        report.AddIssue(
                            endPopSev,
                            "FX_SIM_ABRUPT_TRACK_POP",
                            FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"EndAlpha={last.Alpha:0.00} at t={last.FxTime:0.000}s", $"EndAlpha<={options.AbruptPopAlphaThreshold:0.00}", endPopFix),
                            filePath: hist.SourceLocation,
                            line: hist.SourceLine,
                            trackName: hist.Name,
                            trackTag: hist.Tag,
                            timestamp: last.WallTime,
                            fixHint: endPopFix);
                    }
                }
            }

            foreach (var kv in recorder.ZFightEvents) {
                var list = kv.Value;
                if (list == null || list.Count == 0) {
                    continue;
                }

                var ev = list[0];
                GroundDecalSpec da = instance.CompiledDecals[ev.IndexA].Spec;
                GroundDecalSpec db = instance.CompiledDecals[ev.IndexB].Spec;

                bool bothAlphaBlend = IsAlphaBlendDecal(ownerTypeName, da) && IsAlphaBlendDecal(ownerTypeName, db);
                FxAuditSeverity sev = (bothAlphaBlend && ev.BiasDiff < 0.0005f)
                    ? FxAuditSeverity.Error
                    : FxAuditSeverity.Warning;

                zFightCount++;
                string tagB = $"D{ev.IndexB + 1}";
                TrackContinuityHistory histB = recorder.GetHistory(tagB);
                string loc = histB != null ? histB.SourceLocation : string.Empty;
                int line = histB != null ? histB.SourceLine : 0;
                string zFix = $"Separate ElevationBias between '{da.Name}' and '{db.Name}' by >= {options.DecalZFightMinBiasDelta:0.000}m.";

                report.AddIssue(
                    sev,
                    "FX_SIM_DECAL_ZFIGHT",
                    FormatCriticIssueMessage(tagB, db.Name, loc, $"Overlaps '{da.Name}' at t={ev.Time:0.000}s with BiasDelta={ev.BiasDiff:0.0000}m", $"BiasDelta>={options.DecalZFightMinBiasDelta:0.000}m", zFix),
                    filePath: loc,
                    line: line,
                    trackName: db.Name,
                    trackTag: tagB,
                    timestamp: ev.Time,
                    fixHint: zFix);
            }

            report.Metrics.AbruptPopCount = abruptPopCount;
            report.Metrics.FlickerCount = flickerCount;
            report.Metrics.TeleportDiscontinuityCount = teleportCount;
            report.Metrics.ZFightPairCount = zFightCount;
        }

        private static float ComputeRecentMaxAlphaDrop(
            List<TrackFrameSample> samples,
            int lastVisibleIdx,
            float windowSeconds) {
            if (lastVisibleIdx < 0 || lastVisibleIdx >= samples.Count) {
                return 0f;
            }

            float endT = samples[lastVisibleIdx].FxTime;
            float minWindowT = endT - windowSeconds;
            float peakRecent = samples[lastVisibleIdx].Alpha;

            for (int k = lastVisibleIdx; k >= 0; k--) {
                TrackFrameSample s = samples[k];
                if (!s.IsVisible || s.FxTime < minWindowT) {
                    break;
                }

                if (s.Alpha > peakRecent) {
                    peakRecent = s.Alpha;
                }
            }

            return peakRecent;
        }

        private static bool IsAbruptPopExemptKind(string kind) {
            return kind == "Emitter" ||
                   kind == "SubEmitter" ||
                   kind == "GpuField" ||
                   kind == "Trail" ||
                   kind == "RibbonTrail" ||
                   kind == "PulseEcho" ||
                   kind == "OuterShell" ||
                   kind == "PulseLight";
        }

        private static bool IsAbruptPopExemptKind(string kind, FxCompiledInstance instance, string tag) {
            if (IsAbruptPopExemptKind(kind)) {
                return true;
            }

            if (kind == "MeshArray" &&
                instance != null &&
                TryParseTrackTag(tag, "MA", out int maIdx) &&
                maIdx < instance.CompiledMeshArrays.Count &&
                instance.CompiledMeshArrays[maIdx].Spec.HasTargetConverge) {
                return true;
            }

            return false;
        }

        private static bool IsFlickerExemptKind(string kind, FxCompiledInstance instance, string tag) {
            if (kind == "Emitter" ||
                kind == "SubEmitter" ||
                kind == "GpuField" ||
                kind == "PulseEcho" ||
                kind == "OuterShell") {
                return true;
            }

            if (kind == "Beam" &&
                TryParseTrackTag(tag, "B", out int bIdx) &&
                bIdx < instance.CompiledBeams.Count &&
                instance.CompiledBeams[bIdx].Spec.FlickerHz > 0.01f) {
                return true;
            }

            return false;
        }

        private static bool IsTeleportExemptKind(string kind, FxCompiledInstance instance, string tag) {
            if (kind == "Emitter" ||
                kind == "SubEmitter" ||
                kind == "GpuField" ||
                kind == "Trail" ||
                kind == "RibbonTrail" ||
                kind == "MeshArray" ||
                kind == "PulseEcho" ||
                kind == "OuterShell") {
                return true;
            }

            if (kind == "Beam" &&
                TryParseTrackTag(tag, "B", out int bIdx) &&
                bIdx < instance.CompiledBeams.Count &&
                instance.CompiledBeams[bIdx].Spec.FlickerHz > 0.01f) {
                return true;
            }

            return false;
        }

        private static bool IsAlphaBlendDecal(string ownerTypeName, GroundDecalSpec spec) {
            if (spec == null) {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(spec.CustomShaderName)) {
                string snippetBlend = FxCustomShaderGenerator.TryResolveSnippetBlendName(ownerTypeName, spec.CustomShaderName);
                if (!string.IsNullOrEmpty(snippetBlend)) {
                    return string.Equals(snippetBlend, "Alpha", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(snippetBlend, "AlphaBlend", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(snippetBlend, "Premultiply", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(snippetBlend, "Premultiplied", StringComparison.OrdinalIgnoreCase);
                }
            }

            CustomShaderRegistry.ResolveBlendModes(spec.CustomShaderBlendMode, out _, out BlendMode dst);
            return dst != BlendMode.One && dst != BlendMode.Zero;
        }

        private static bool IsPremultipliedDecal(string ownerTypeName, GroundDecalSpec spec) {
            if (spec == null) {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(spec.CustomShaderName)) {
                string snippetBlend = FxCustomShaderGenerator.TryResolveSnippetBlendName(ownerTypeName, spec.CustomShaderName);
                if (!string.IsNullOrEmpty(snippetBlend)) {
                    return string.Equals(snippetBlend, "Premultiply", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(snippetBlend, "Premultiplied", StringComparison.OrdinalIgnoreCase);
                }
            }

            return spec.CustomShaderBlendMode == BlendModeKind.Premultiplied;
        }

        private static bool IsAdditiveDecal(string ownerTypeName, GroundDecalSpec spec) {
            if (spec == null || IsAlphaBlendDecal(ownerTypeName, spec) || IsPremultipliedDecal(ownerTypeName, spec)) {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(spec.CustomShaderName)) {
                string snippetBlend = FxCustomShaderGenerator.TryResolveSnippetBlendName(ownerTypeName, spec.CustomShaderName);
                if (!string.IsNullOrEmpty(snippetBlend)) {
                    return string.Equals(snippetBlend, "Additive", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(snippetBlend, "SoftAdditive", StringComparison.OrdinalIgnoreCase);
                }
            }

            return spec.CustomShaderBlendMode == BlendModeKind.Additive;
        }

        private static void CheckMultiLightingColorAndContrast(
            IsoStagingRig rig,
            FxCompiledInstance instance,
            FxBlueprint bp,
            FxTimeDriver driver,
            SimAuditOptions options,
            uint safeSeed,
            TrackSourceMap sourceMap,
            IReadOnlyList<EnergySample> energySamples,
            float peakParticleTime,
            FxAuditReport report) {
            FxMeta meta = bp.Meta;
            var evalTimes = ResolvePhasePeakSampleTimes(bp, energySamples, peakParticleTime);
            if (evalTimes.Count == 0) {
                return;
            }

            float primaryPeakTime = evalTimes[0].Time;
            bool isShortCombatBurst = !meta.IsLooping &&
                                      (meta.Category == FxCategory.MeleeSlash || meta.Category == FxCategory.Impact) &&
                                      meta.Duration <= 0.75f;
            float effectiveMaxBlowout = Mathf.Clamp01(options.MaxBlowoutWhiteRatio);
            StageLightingPreset fxStagePreset = rig.ResolveAutoLighting();
            bool hasDistinctShowcaseStage =
                fxStagePreset == StageLightingPreset.CinematicArena ||
                fxStagePreset == StageLightingPreset.VoidShowcase ||
                fxStagePreset == StageLightingPreset.StylizedGlow;

            BeautyColorMetricsMeasurement primaryNeutral = default;
            BeautyColorMetricsMeasurement primaryDaylight = default;
            BeautyColorMetricsMeasurement primaryDark = default;
            bool hasPrimary = false;

            float worstWashedSat = float.MaxValue;
            float worstWashedBlowout = 0f;
            float worstWashedTime = primaryPeakTime;
            StageLightingPreset worstWashedStage = StageLightingPreset.NeutralStudio;
            bool foundBlowout = false;

            float worstDaylightContrast = float.MaxValue;
            float worstContrastTime = primaryPeakTime;
            bool foundLowContrast = false;

            ActCueSpec primaryCue = bp.ActCues.Count > 0 ? bp.ActCues[0] : null;
            const int sampleRes = 96;
            for (int p = 0; p < evalTimes.Count; p++) {
                float t = evalTimes[p].Time;
                float effT = rig.EvaluateActRigForAudit(t, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, effT, outSnapshot: null, rig.PreviewSubstepCallback);

                BeautyColorMetricsMeasurement mNeutral = rig.MeasureBeautyColorAndContrast(
                    sampleRes,
                    sampleRes,
                    StagePerspective.TopDownIso,
                    StageLightingPreset.NeutralStudio);

                BeautyColorMetricsMeasurement mDaylight = rig.MeasureBeautyColorAndContrast(
                    sampleRes,
                    sampleRes,
                    StagePerspective.TopDownIso,
                    StageLightingPreset.BrightDaylight);

                BeautyColorMetricsMeasurement mDark = rig.MeasureBeautyColorAndContrast(
                    sampleRes,
                    sampleRes,
                    StagePerspective.TopDownIso,
                    StageLightingPreset.DarkDungeon);

                BeautyColorMetricsMeasurement mShowcase = hasDistinctShowcaseStage
                    ? rig.MeasureBeautyColorAndContrast(
                        sampleRes,
                        sampleRes,
                        StagePerspective.TopDownIso,
                        fxStagePreset)
                    : default;

                if (p == 0 || mNeutral.BodyPixelCount > primaryNeutral.BodyPixelCount) {
                    primaryNeutral = mNeutral;
                    primaryDaylight = mDaylight;
                    primaryDark = mDark;
                    primaryPeakTime = t;
                    hasPrimary = true;
                }

                if (evalTimes[p].IsPrimaryPhase) {
                    EvaluateBlowoutSample(
                        mNeutral,
                        StageLightingPreset.NeutralStudio,
                        t,
                        effectiveMaxBlowout,
                        ref foundBlowout,
                        ref worstWashedSat,
                        ref worstWashedBlowout,
                        ref worstWashedTime,
                        ref worstWashedStage);

                    if (hasDistinctShowcaseStage) {
                        EvaluateBlowoutSample(
                            mShowcase,
                            fxStagePreset,
                            t,
                            effectiveMaxBlowout,
                            ref foundBlowout,
                            ref worstWashedSat,
                            ref worstWashedBlowout,
                            ref worstWashedTime,
                            ref worstWashedStage);
                    } else if (fxStagePreset == StageLightingPreset.DarkDungeon) {
                        EvaluateBlowoutSample(
                            mDark,
                            StageLightingPreset.DarkDungeon,
                            t,
                            effectiveMaxBlowout,
                            ref foundBlowout,
                            ref worstWashedSat,
                            ref worstWashedBlowout,
                            ref worstWashedTime,
                            ref worstWashedStage);
                    }

                    if (mDaylight.ChangedPixelCount >= 8 &&
                        mDaylight.MeanLuminanceContrastDelta < options.MinDaylightContrastDelta) {
                        foundLowContrast = true;
                        if (mDaylight.MeanLuminanceContrastDelta < worstDaylightContrast) {
                            worstDaylightContrast = mDaylight.MeanLuminanceContrastDelta;
                            worstContrastTime = t;
                        }
                    }
                }
            }

            if (hasPrimary) {
                report.Metrics.MeanLuminance = primaryNeutral.MeanLuminance;
                report.Metrics.PeakLuminance = primaryNeutral.PeakLuminance;
                report.Metrics.NeutralMeanSaturation = primaryNeutral.MeanSaturation;
                report.Metrics.NeutralBlowoutWhiteRatio = primaryNeutral.BlowoutWhiteRatio;
                report.Metrics.DaylightMeanSaturation = primaryDaylight.MeanSaturation;
                report.Metrics.DaylightContrastDelta = primaryDaylight.MeanLuminanceContrastDelta;
                report.Metrics.DarkMeanSaturation = primaryDark.MeanSaturation;
            }

            bool foundLowSaturation = hasPrimary &&
                                      primaryNeutral.BodyPixelCount >= 16 &&
                                      primaryNeutral.MeanSaturation < options.MinChromaticSaturation;

            if (foundBlowout || foundLowSaturation) {
                float diagTime = foundBlowout ? worstWashedTime : primaryPeakTime;
                float effDiagTime = rig.EvaluateActRigForAudit(diagTime, primaryCue);
                driver.EvaluateAtTime(instance, safeSeed, effDiagTime, outSnapshot: null, rig.PreviewSubstepCallback);
                rig.SetCameraPerspective(StagePerspective.TopDownIso, -1f, default, 1f, useAutoFrame: true);
                List<TrackContribution> topWash = CollectTopScreenContributors(
                    instance,
                    sourceMap,
                    rig.StageCamera,
                    effDiagTime,
                    ContributorRankingMode.Blowout,
                    maxCount: 2);
                string topWashStr = FormatTopContributors(topWash);

                FxAuditSeverity washSev = (foundBlowout && worstWashedBlowout > BlowoutErrorThreshold)
                    ? FxAuditSeverity.Error
                    : FxAuditSeverity.Warning;

                string metricSummary;
                string limitSummary;
                if (foundBlowout && foundLowSaturation) {
                    metricSummary = $"Blowout={worstWashedBlowout * 100f:0.0}% ({worstWashedStage}), MeanSat={primaryNeutral.MeanSaturation:0.00}";
                    limitSummary = $"Blowout<={effectiveMaxBlowout * 100f:0.0}% (Err>{BlowoutErrorThreshold * 100f:0.0}%), Sat>={options.MinChromaticSaturation:0.00}";
                } else if (foundBlowout) {
                    metricSummary = $"Blowout={worstWashedBlowout * 100f:0.0}% ({worstWashedStage}), MeanSat={worstWashedSat:0.00}";
                    limitSummary = $"Blowout<={effectiveMaxBlowout * 100f:0.0}% (Err>{BlowoutErrorThreshold * 100f:0.0}%)";
                } else {
                    metricSummary = $"MeanSat={primaryNeutral.MeanSaturation:0.00} (NeutralStudio, Blowout={primaryNeutral.BlowoutWhiteRatio * 100f:0.0}%)";
                    limitSummary = $"Sat>={options.MinChromaticSaturation:0.00}";
                }

                if (!string.IsNullOrEmpty(topWashStr)) {
                    metricSummary = $"{metricSummary} ({topWashStr})";
                }

                string washFix = foundBlowout
                    ? $"Apply FxSoftClamp/FxPreserveHueHdr, lower HDR intensity, or switch stacked shells from Additive to Premultiply/Alpha{(string.IsNullOrEmpty(topWashStr) ? string.Empty : $" ({topWashStr})")}."
                    : $"Increase chromatic saturation in core/mid colors or reduce desaturating white flash{(string.IsNullOrEmpty(topWashStr) ? string.Empty : $" ({topWashStr})")}.";

                report.AddIssue(
                    washSev,
                    "FX_SIM_WASHED_OUT_COLOR",
                    FormatCriticIssueMessage("GLOBAL", meta.Id, string.Empty, metricSummary, limitSummary, washFix),
                    timestamp: diagTime,
                    fixHint: washFix);
            }

            if (foundLowContrast) {
                bool isExplicitDarkStage = meta.PreviewStage == FxPreviewStage.DarkDungeon ||
                                           meta.PreviewStage == FxPreviewStage.CinematicArena ||
                                           meta.PreviewStage == FxPreviewStage.VoidShowcase ||
                                           meta.PreviewStage == FxPreviewStage.StylizedGlow;
                FxAuditSeverity contrastSev;
                if (isExplicitDarkStage) {
                    contrastSev = FxAuditSeverity.Info;
                } else if (isShortCombatBurst) {
                    if (worstDaylightContrast < 0.03f) {
                        contrastSev = FxAuditSeverity.Error;
                    } else if (worstDaylightContrast < 0.06f) {
                        contrastSev = FxAuditSeverity.Warning;
                    } else {
                        contrastSev = FxAuditSeverity.Info;
                    }
                } else {
                    contrastSev = worstDaylightContrast < 0.05f
                        ? FxAuditSeverity.Error
                        : FxAuditSeverity.Warning;
                }

                string contrastFix = "Add a dark silhouette outline, shadow decal, or higher-value contrast rim so the FX reads on BrightDaylight.";
                report.AddIssue(
                    contrastSev,
                    "FX_SIM_LOW_CONTRAST",
                    FormatCriticIssueMessage(
                        "GLOBAL",
                        meta.Id,
                        string.Empty,
                        $"DaylightContrastDelta={worstDaylightContrast:0.000}",
                        $"Limit>={options.MinDaylightContrastDelta:0.000}",
                        contrastFix),
                    timestamp: worstContrastTime,
                    fixHint: contrastFix);
            }
        }

        private static void EvaluateBlowoutSample(
            in BeautyColorMetricsMeasurement sample,
            StageLightingPreset stage,
            float time,
            float maxBlowoutWhiteRatio,
            ref bool foundBlowout,
            ref float worstSat,
            ref float worstBlowout,
            ref float worstTime,
            ref StageLightingPreset worstStage) {
            if (sample.ChangedPixelCount < 8) {
                return;
            }

            if (sample.BlowoutWhiteRatio <= maxBlowoutWhiteRatio) {
                return;
            }

            bool isWorse = !foundBlowout ||
                           sample.BlowoutWhiteRatio > worstBlowout + 0.02f ||
                           (Mathf.Abs(sample.BlowoutWhiteRatio - worstBlowout) <= 0.02f && sample.MeanSaturation < worstSat);
            foundBlowout = true;
            if (isWorse) {
                worstSat = sample.MeanSaturation;
                worstBlowout = sample.BlowoutWhiteRatio;
                worstTime = time;
                worstStage = stage;
            }
        }

        private static List<(string Label, float Time, bool IsPrimaryPhase)> ResolvePhasePeakSampleTimes(
            FxBlueprint bp,
            IReadOnlyList<EnergySample> energySamples,
            float peakParticleTime) {
            float dur = Mathf.Max(0.05f, bp.Meta.Duration);
            var list = new List<(string Label, float Time, bool IsPrimaryPhase)>(12);

            float fallbackPeakTime = Mathf.Clamp(peakParticleTime, 0.01f, dur * 0.96f);
            if (energySamples != null && energySamples.Count > 0) {
                float bestE = -1f;
                for (int i = 0; i < energySamples.Count; i++) {
                    EnergySample s = energySamples[i];
                    float e = s.ParticleEnergy + s.MeshEnergy + s.LightEnergy * 0.5f;
                    if (e > bestE) {
                        bestE = e;
                        fallbackPeakTime = s.Time;
                    }
                }
            }

            bool addedAnyHitCue = false;
            for (int i = 0; i < bp.ActCues.Count; i++) {
                ActCueSpec cue = bp.ActCues[i];
                if (cue == null || cue.Preset == ActPreset.AuraLoop) {
                    continue;
                }

                addedAnyHitCue = true;
                float hitTime = cue.HitTimestamp > 0.01f && cue.HitTimestamp <= dur
                    ? cue.HitTimestamp
                    : fallbackPeakTime;
                hitTime = Mathf.Clamp(hitTime, 0.01f, dur * 0.95f);
                AddPhaseSampleIfDistinct(list, $"HitPeak_{i}", hitTime, isPrimaryPhase: true);

                float postHitA = Mathf.Clamp(hitTime + 0.08f, 0.01f, dur * 0.96f);
                AddPhaseSampleIfDistinct(list, $"PostHitPeakA_{i}", postHitA, isPrimaryPhase: true);

                float postHitB = Mathf.Clamp(hitTime + 0.18f, 0.01f, dur * 0.96f);
                AddPhaseSampleIfDistinct(list, $"PostHitPeakB_{i}", postHitB, isPrimaryPhase: true);

                if (cue.WindupDuration >= 0.08f) {
                    float windupPeak = Mathf.Clamp(cue.HitTimestamp - cue.WindupDuration * 0.35f, 0.01f, hitTime);
                    AddPhaseSampleIfDistinct(list, $"WindupPeak_{i}", windupPeak, isPrimaryPhase: false);
                }

                if (cue.AdditionalHits != null) {
                    for (int h = 0; h < cue.AdditionalHits.Count; h++) {
                        float extraRaw = cue.AdditionalHits[h].Timestamp;
                        float extraTime = extraRaw > 0.01f && extraRaw <= dur
                            ? extraRaw
                            : fallbackPeakTime;
                        extraTime = Mathf.Clamp(extraTime, 0.01f, dur * 0.95f);
                        AddPhaseSampleIfDistinct(list, $"HitPeak_{i}_Extra_{h}", extraTime, isPrimaryPhase: true);
                    }
                }
            }

            AddPhaseSampleIfDistinct(list, "EnergyPeak", Mathf.Clamp(fallbackPeakTime, 0.01f, dur * 0.96f), isPrimaryPhase: true);
            if (!addedAnyHitCue) {
                AddPhaseSampleIfDistinct(list, "HitPeak", Mathf.Clamp(fallbackPeakTime, 0.01f, dur * 0.95f), isPrimaryPhase: true);
            }

            float dissipationTime = Mathf.Clamp(dur * 0.72f, 0.05f, dur * 0.90f);
            AddPhaseSampleIfDistinct(list, "Dissipation", dissipationTime, isPrimaryPhase: false);
            return list;
        }

        private static void AddPhaseSampleIfDistinct(
            List<(string Label, float Time, bool IsPrimaryPhase)> list,
            string label,
            float time,
            bool isPrimaryPhase) {
            for (int i = 0; i < list.Count; i++) {
                if (Mathf.Abs(list[i].Time - time) <= 0.03f) {
                    if (isPrimaryPhase && !list[i].IsPrimaryPhase) {
                        list[i] = (list[i].Label, list[i].Time, true);
                    }

                    return;
                }
            }

            list.Add((label, time, isPrimaryPhase));
        }

        private static void BuildTrackLifecyclesAndAttachHints(
            IsoStagingRig rig,
            FxCompiledInstance instance,
            FxTimeDriver driver,
            ContinuityRecorder recorder,
            TrackSourceMap sourceMap,
            SimAuditOptions options,
            uint safeSeed,
            bool runOptionalChecks,
            FxAuditReport report) {
            report.TrackLifecycles.Clear();
            IReadOnlyList<string> tags = recorder.OrderedTags;

            float latestPrimaryCombatEnd = 0f;
            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory h = recorder.GetHistory(tags[i]);
                if (h == null || h.Samples.Count == 0 || !IsPrimaryCombatTrackKind(h.Kind)) {
                    continue;
                }

                int lastCombatVis = -1;
                for (int s = h.Samples.Count - 1; s >= 0; s--) {
                    if (h.Samples[s].IsVisible) {
                        lastCombatVis = s;
                        break;
                    }
                }

                if (lastCombatVis >= 0) {
                    float trackEnd = lastCombatVis + 1 < h.Samples.Count
                        ? h.Samples[lastCombatVis + 1].FxTime
                        : h.Samples[lastCombatVis].FxTime;
                    if (trackEnd > latestPrimaryCombatEnd) {
                        latestPrimaryCombatEnd = trackEnd;
                    }
                }
            }

            bool hasNonAuraActCue = false;
            float latestActImpactTime = 0f;
            IReadOnlyList<ActCueSpec> actCues = instance.Blueprint.ActCues;
            for (int c = 0; c < actCues.Count; c++) {
                ActCueSpec cue = actCues[c];
                if (cue == null || cue.Preset == ActPreset.AuraLoop) {
                    continue;
                }

                hasNonAuraActCue = true;
                float latestCueHit = cue.GetLatestHitTimestamp();
                if (latestCueHit > latestActImpactTime) {
                    latestActImpactTime = latestCueHit;
                }
            }

            for (int i = 0; i < tags.Count; i++) {
                TrackContinuityHistory hist = recorder.GetHistory(tags[i]);
                if (hist == null || hist.Samples.Count == 0) {
                    continue;
                }

                int firstVis = -1;
                int lastVis = -1;
                for (int s = 0; s < hist.Samples.Count; s++) {
                    if (hist.Samples[s].IsVisible) {
                        if (firstVis < 0) firstVis = s;
                        lastVis = s;
                    }
                }

                float startTime = firstVis >= 0 ? hist.Samples[firstVis].FxTime : 0f;
                float endTime = lastVis >= 0
                    ? (lastVis + 1 < hist.Samples.Count ? hist.Samples[lastVis + 1].FxTime : hist.Samples[lastVis].FxTime)
                    : 0f;
                float activeDuration = Mathf.Max(0f, endTime - startTime);
                float alphaStart = firstVis >= 0 ? hist.Samples[firstVis].Alpha : 0f;
                float alphaPeak = Mathf.Max(0f, hist.PeakAlpha);
                float lastVisibleAlpha = lastVis >= 0 ? hist.Samples[lastVis].Alpha : 0f;

                float alphaPreEnd;
                float alphaEnd;
                if (lastVis < 0) {
                    alphaPreEnd = 0f;
                    alphaEnd = 0f;
                } else if (lastVis + 1 < hist.Samples.Count) {
                    alphaPreEnd = lastVisibleAlpha;
                    alphaEnd = 0f;
                } else {
                    alphaPreEnd = lastVis > 0 ? hist.Samples[lastVis - 1].Alpha : lastVisibleAlpha;
                    alphaEnd = lastVisibleAlpha;
                }

                float fadeOutMs = ComputeFadeOutDurationMs(hist.Samples, firstVis, lastVis, alphaPeak);
                ComputeRadialExpansionMetrics(
                    hist.Samples,
                    firstVis,
                    lastVis,
                    out float peakRadialSpeedMps,
                    out float initialAccelRatio);
                hist.PeakRadialSpeedMps = peakRadialSpeedMps;
                hist.InitialAccelRatio = initialAccelRatio;

                BeautyColorMetricsMeasurement trackColor = default;
                float meanSaturation = 0f;
                bool evaluatedAtPeak = false;
                ActCueSpec primaryCue = instance.Blueprint.ActCues.Count > 0 ? instance.Blueprint.ActCues[0] : null;
                if (runOptionalChecks && options.MeasurePerTrackSaturation && firstVis >= 0) {
                    float effPeakT = rig.EvaluateActRigForAudit(hist.PeakTime, primaryCue);
                    driver.EvaluateAtTime(instance, safeSeed, effPeakT, outSnapshot: null, rig.PreviewSubstepCallback);
                    evaluatedAtPeak = true;
                    trackColor = rig.MeasureIsolatedTrackColorMetrics(hist.Tag, width: 48, height: 48);
                    meanSaturation = trackColor.MeanSaturation;
                }

                hist.MeanSaturation = meanSaturation;

                if (runOptionalChecks &&
                    TryParseTrackTag(hist.Tag, "D", out int dIdx) &&
                    dIdx >= 0 &&
                    dIdx < instance.CompiledDecals.Count) {
                    string ownerTypeName = instance.Blueprint.OwnerDefinitionTypeName;
                    GroundDecalSpec spec = instance.CompiledDecals[dIdx].Spec;
                    if (spec != null && IsAlphaBlendDecal(ownerTypeName, spec)) {
                        if (alphaPeak > 1.03f) {
                            string fix = "Use FxCurves.Monotone or FxCurves.ClampedSmooth on AlphaCurve to eliminate tangent overshoot.";
                            report.AddIssue(
                                FxAuditSeverity.Info,
                                "FX_SIM_CURVE_OVERSHOOT",
                                FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"AlphaCurvePeak={alphaPeak:0.00}", "Limit<=1.03", fix),
                                filePath: hist.SourceLocation,
                                line: hist.SourceLine,
                                trackName: hist.Name,
                                trackTag: hist.Tag,
                                timestamp: hist.PeakTime,
                                fixHint: fix);
                        }
                    }

                    if (spec != null &&
                        IsAdditiveDecal(ownerTypeName, spec) &&
                        options.MeasurePerTrackSaturation &&
                        firstVis >= 0 &&
                        trackColor.ChangedPixelRatio >= 0.03f &&
                        trackColor.BodyPixelCount >= 24) {
                        float flatnessRatio = trackColor.PeakLuminance > 1e-4f
                            ? (trackColor.MeanLuminance / trackColor.PeakLuminance)
                            : 0f;
                        if (trackColor.MeanSaturation < 0.16f &&
                            trackColor.MeanLuminance >= 0.10f &&
                            trackColor.MeanLuminance <= 0.42f &&
                            trackColor.PeakLuminance < 0.58f &&
                            flatnessRatio > 0.52f) {
                            string fix = "Increase color saturation or switch additive grey dust/wash to AlphaBlend or Premultiply.";
                            report.AddIssue(
                                FxAuditSeverity.Info,
                                "FX_SIM_ADDITIVE_GREY_MUD",
                                FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"MeanSat={trackColor.MeanSaturation:0.00}, MeanLuma={trackColor.MeanLuminance:0.00}, PeakLuma={trackColor.PeakLuminance:0.00}", "Avoid flat low-saturation additive fill", fix),
                                filePath: hist.SourceLocation,
                                line: hist.SourceLine,
                                trackName: hist.Name,
                                trackTag: hist.Tag,
                                timestamp: hist.PeakTime,
                                fixHint: fix);
                        }
                    }

                    if (spec != null && !instance.Blueprint.Meta.IsLooping && IsAdditiveDecal(ownerTypeName, spec)) {
                        float impactTime = hasNonAuraActCue ? latestActImpactTime : hist.PeakTime;
                        float lastHighAlphaTime = float.NegativeInfinity;
                        for (int s = 0; s < hist.Samples.Count; s++) {
                            TrackFrameSample sample = hist.Samples[s];
                            if (sample.IsVisible && sample.Alpha > 0.50f && sample.FxTime >= impactTime) {
                                lastHighAlphaTime = sample.FxTime;
                            }
                        }

                        if (!float.IsNegativeInfinity(lastHighAlphaTime) &&
                            (lastHighAlphaTime - impactTime) > 0.35f) {
                            string fix = "Shorten additive decal hold time or decay alpha rapidly after impact.";
                            report.AddIssue(
                                FxAuditSeverity.Info,
                                "FX_SIM_DECAL_STICKY_ADDITIVE",
                                FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, FormattableString.Invariant($"HoldAbove0.50={(lastHighAlphaTime - impactTime):0.00}s post-impact"), "Limit<=0.35s", fix),
                                filePath: hist.SourceLocation,
                                line: hist.SourceLine,
                                trackName: hist.Name,
                                trackTag: hist.Tag,
                                timestamp: lastHighAlphaTime,
                                fixHint: fix);
                        }
                    }

                    if (spec != null &&
                        firstVis >= 0 &&
                        Mathf.Abs(spec.LocalRotationEuler.x) <= 15f &&
                        Mathf.Abs(spec.LocalRotationEuler.z) <= 15f) {
                        float orphanAftermathSec = 0f;
                        float lastVisible15 = -1f;
                        for (int s = hist.Samples.Count - 1; s >= 0; s--) {
                            TrackFrameSample sample = hist.Samples[s];
                            if (sample.IsVisible && sample.Alpha > 0.15f) {
                                lastVisible15 = sample.FxTime;
                                break;
                            }
                        }

                        if (latestPrimaryCombatEnd > 0f && lastVisible15 > latestPrimaryCombatEnd) {
                            orphanAftermathSec = lastVisible15 - latestPrimaryCombatEnd;
                        }

                        if (!evaluatedAtPeak) {
                            float effPeakT = rig.EvaluateActRigForAudit(hist.PeakTime, primaryCue);
                            driver.EvaluateAtTime(instance, safeSeed, effPeakT, outSnapshot: null, rig.PreviewSubstepCallback);
                        }

                        bool isAlphaDecal = IsAlphaBlendDecal(ownerTypeName, spec) && !IsPremultipliedDecal(ownerTypeName, spec);
                        DecalSilhouetteMeasurement sil = rig.MeasureIsolatedDecalSilhouette(dIdx, isAlphaDecal, resolution: 64);

                        hist.DecalSilhouetteKind = sil.SilhouetteKind ?? string.Empty;
                        hist.DecalRadialPeakCount = sil.RadialPeakCount;
                        hist.DecalOuterRingRatio = sil.OuterRingRatio;
                        hist.DecalAngularFillRatio = sil.AngularFillRatio;
                        hist.DecalAngularUniformity = sil.AngularUniformity;
                        hist.DecalFloorLumaLift = sil.FloorLumaLift;
                        hist.DecalOrphanAftermathSeconds = orphanAftermathSec;

                        FxMeta meta = instance.Blueprint.Meta;
                        bool isCombatCategory = meta.Category == FxCategory.MeleeSlash || meta.Category == FxCategory.Impact;
                        bool isExemptTheme = HasGearPeriodicityExemptToken(spec.Name) ||
                                             HasGearPeriodicityExemptToken(spec.CustomShaderName) ||
                                             HasGearPeriodicityExemptToken(spec.CustomShapeName);

                        if (isCombatCategory && !isExemptTheme) {
                            if (sil.ActivePixelCount >= 24 &&
                                (sil.RadialPeakCount >= 2 ||
                                 (sil.OuterRingRatio > 1.35f &&
                                  sil.AngularFillRatio >= 0.88f &&
                                  sil.AngularUniformity >= 0.78f &&
                                  spec.Duration > 0.30f))) {
                                string fix = "Break angular uniformity with radial cracks/directional noise or shorten shockwave ring duration <= 0.30s.";
                                report.AddIssue(
                                    FxAuditSeverity.Warning,
                                    "FX_SIM_DECAL_CONCENTRIC_BULLSEYE",
                                    FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"Silhouette={sil.SilhouetteKind}, Peaks={sil.RadialPeakCount}, OuterRatio={sil.OuterRingRatio:0.00}, Fill={sil.AngularFillRatio:0.00}, Unif={sil.AngularUniformity:0.00}", "Organic non-bullseye combat decal", fix),
                                    filePath: hist.SourceLocation,
                                    line: hist.SourceLine,
                                    trackName: hist.Name,
                                    trackTag: hist.Tag,
                                    timestamp: hist.PeakTime,
                                    fixHint: fix);
                            }

                            if (isAlphaDecal &&
                                sil.ActivePixelCount >= 24 &&
                                sil.FloorLumaLift > 0.06f &&
                                (sil.OuterRingRatio > 1.15f ||
                                 sil.RadialPeakCount >= 2 ||
                                 IsStaticFractureOrScorchDecal(spec) ||
                                 (!string.IsNullOrEmpty(spec.Name) && spec.Name.IndexOf("dark", StringComparison.OrdinalIgnoreCase) >= 0))) {
                                string fix = "Lower RGB luminance below stage floor albedo or switch blend mode to Multiply/Premultiply for dark scorches.";
                                report.AddIssue(
                                    FxAuditSeverity.Warning,
                                    "FX_SIM_DECAL_DARK_FLOOR_INVERSION",
                                    FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"FloorLumaLift={sil.FloorLumaLift:0.000} (mean={sil.MeanDecalLuma:0.000} vs floor={sil.FloorBaseLuma:0.000})", "FloorLumaLift<=0.060", fix),
                                    filePath: hist.SourceLocation,
                                    line: hist.SourceLine,
                                    trackName: hist.Name,
                                    trackTag: hist.Tag,
                                    timestamp: hist.PeakTime,
                                    fixHint: fix);
                            }

                            if (orphanAftermathSec > 0.15f &&
                                sil.OuterRingRatio > 1.25f &&
                                sil.AngularFillRatio >= 0.80f) {
                                string fix = "Fade outer shockwave ring out with or shortly after primary combat tracks end.";
                                report.AddIssue(
                                    FxAuditSeverity.Warning,
                                    "FX_SIM_DECAL_ORPHAN_RING_AFTERMATH",
                                    FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"OrphanRingAftermath={orphanAftermathSec:0.00}s (primaryEnd={latestPrimaryCombatEnd:0.00}s, outerRatio={sil.OuterRingRatio:0.00})", "Limit<=0.15s", fix),
                                    filePath: hist.SourceLocation,
                                    line: hist.SourceLine,
                                    trackName: hist.Name,
                                    trackTag: hist.Tag,
                                    timestamp: lastVisible15,
                                    fixHint: fix);
                            }

                            if (sil.ActivePixelCount >= 32 && sil.NegativeXSeamRatio > 2.8f) {
                                string fix = "Use FxPolarNoise / periodic angular harmonics (sin/cos of angle) to eliminate the atan2 -X seam.";
                                report.AddIssue(
                                    FxAuditSeverity.Info,
                                    "FX_SIM_DECAL_POLAR_SEAM",
                                    FormatCriticIssueMessage(hist.Tag, hist.Name, hist.SourceLocation, $"NegativeXSeamRatio={sil.NegativeXSeamRatio:0.00}", "Limit<=2.80", fix),
                                    filePath: hist.SourceLocation,
                                    line: hist.SourceLine,
                                    trackName: hist.Name,
                                    trackTag: hist.Tag,
                                    timestamp: hist.PeakTime,
                                    fixHint: fix);
                            }
                        }
                    }
                }

                report.TrackLifecycles.Add(new FxTrackLifecycleSummary {
                    Tag = hist.Tag,
                    Name = hist.Name,
                    Kind = hist.Kind,
                    DslMethod = hist.DslMethod,
                    SourceLocation = hist.SourceLocation,
                    SourceFile = hist.SourceFile,
                    SourceLine = hist.SourceLine,
                    SourceEndLine = hist.SourceEndLine,
                    StartTime = startTime,
                    EndTime = endTime,
                    ActiveDuration = activeDuration,
                    AlphaStart = alphaStart,
                    AlphaPeak = alphaPeak,
                    AlphaPreEnd = alphaPreEnd,
                    AlphaEnd = alphaEnd,
                    LastVisibleAlpha = lastVisibleAlpha,
                    FadeOutDurationMs = fadeOutMs,
                    MinY = float.IsPositiveInfinity(hist.MinY) ? 0f : hist.MinY,
                    MaxY = float.IsNegativeInfinity(hist.MaxY) ? 0f : hist.MaxY,
                    MeanSaturation = meanSaturation,
                    PeakRadialSpeedMps = peakRadialSpeedMps,
                    InitialAccelRatio = initialAccelRatio,
                    DecalSilhouetteKind = hist.DecalSilhouetteKind ?? string.Empty,
                    DecalRadialPeakCount = hist.DecalRadialPeakCount,
                    DecalOuterRingRatio = hist.DecalOuterRingRatio,
                    DecalAngularFillRatio = hist.DecalAngularFillRatio,
                    DecalAngularUniformity = hist.DecalAngularUniformity,
                    DecalFloorLumaLift = hist.DecalFloorLumaLift,
                    DecalOrphanAftermathSeconds = hist.DecalOrphanAftermathSeconds,
                    HasAbruptPop = hist.HasAbruptPop,
                    FixHint = string.Empty
                });
            }

            for (int i = 0; i < report.Issues.Count; i++) {
                FxAuditIssue issue = report.Issues[i];
                if (string.IsNullOrEmpty(issue.FilePath) && !string.IsNullOrEmpty(issue.TrackName)) {
                    ResolveSourceLocationAndLine(sourceMap, issue.TrackName, issue.TrackTag, out string loc, out int line);
                    if (!string.IsNullOrEmpty(loc)) {
                        issue.FilePath = loc;
                        issue.Line = line;
                    }
                }
            }
        }

        private static bool IsPrimaryCombatTrackKind(string kind) {
            return string.Equals(kind, "SlashArc", StringComparison.Ordinal) ||
                   string.Equals(kind, "Mesh3D", StringComparison.Ordinal) ||
                   string.Equals(kind, "RibbonTrail", StringComparison.Ordinal) ||
                   string.Equals(kind, "Beam", StringComparison.Ordinal) ||
                   string.Equals(kind, "MeshArray", StringComparison.Ordinal);
        }

        private static void ComputeRadialExpansionMetrics(
            List<TrackFrameSample> samples,
            int firstVis,
            int lastVis,
            out float peakRadialSpeedMps,
            out float initialAccelRatio) {
            peakRadialSpeedMps = 0f;
            initialAccelRatio = 0f;
            if (samples == null || firstVis < 0 || lastVis < firstVis || lastVis >= samples.Count) {
                return;
            }

            bool hasFirst = false;
            float firstRadius = 0f;
            float firstTime = 0f;
            float lastTime = 0f;
            float maxRadius = 0f;
            float prevRadius = 0f;
            float prevTime = 0f;

            for (int i = firstVis; i <= lastVis; i++) {
                TrackFrameSample s = samples[i];
                if (!s.IsVisible || !s.HasBounds) {
                    continue;
                }

                float r = 0.5f * Mathf.Max(s.BoundsMax.x - s.BoundsMin.x, s.BoundsMax.z - s.BoundsMin.z);
                if (!hasFirst) {
                    hasFirst = true;
                    firstRadius = r;
                    firstTime = s.FxTime;
                    maxRadius = r;
                } else {
                    if (r > maxRadius) {
                        maxRadius = r;
                    }

                    float dt = s.FxTime - prevTime;
                    if (dt > 1e-4f) {
                        float instSpeed = (r - prevRadius) / dt;
                        if (instSpeed > peakRadialSpeedMps) {
                            peakRadialSpeedMps = instSpeed;
                        }
                    }
                }

                lastTime = s.FxTime;
                prevRadius = r;
                prevTime = s.FxTime;
            }

            peakRadialSpeedMps = Mathf.Max(0f, peakRadialSpeedMps);
            float totalExpansion = maxRadius - firstRadius;
            float activeSpan = lastTime - firstTime;
            if (!hasFirst || totalExpansion <= 0.02f || activeSpan <= 1e-3f) {
                initialAccelRatio = 0f;
                return;
            }

            float t25 = firstTime + activeSpan * 0.25f;
            float maxRadiusBy25 = firstRadius;
            bool hasPre = false;
            float preTime = 0f;
            float preR = 0f;
            bool hasPost = false;
            float postTime = 0f;
            float postR = 0f;

            for (int i = firstVis; i <= lastVis; i++) {
                TrackFrameSample s = samples[i];
                if (!s.IsVisible || !s.HasBounds) {
                    continue;
                }

                float r = 0.5f * Mathf.Max(s.BoundsMax.x - s.BoundsMin.x, s.BoundsMax.z - s.BoundsMin.z);
                if (s.FxTime <= t25) {
                    if (r > maxRadiusBy25) {
                        maxRadiusBy25 = r;
                    }

                    hasPre = true;
                    preTime = s.FxTime;
                    preR = r;
                } else if (!hasPost) {
                    hasPost = true;
                    postTime = s.FxTime;
                    postR = r;
                }
            }

            if (hasPre && hasPost && (postTime - preTime) > 1e-5f) {
                float frac = Mathf.Clamp01((t25 - preTime) / (postTime - preTime));
                float interpR = Mathf.Lerp(preR, postR, frac);
                maxRadiusBy25 = Mathf.Max(maxRadiusBy25, interpR);
            }

            initialAccelRatio = Mathf.Clamp01((maxRadiusBy25 - firstRadius) / totalExpansion);
        }

        private static float ComputeFadeOutDurationMs(
            List<TrackFrameSample> samples,
            int firstVis,
            int lastVis,
            float alphaPeak) {
            if (firstVis < 0 || lastVis < firstVis || alphaPeak <= 1e-4f) {
                return 0f;
            }

            float highThresh = alphaPeak * 0.70f;
            float lowThresh = alphaPeak * 0.15f;

            int lastHighIdx = firstVis;
            for (int i = lastVis; i >= firstVis; i--) {
                if (samples[i].Alpha >= highThresh) {
                    lastHighIdx = i;
                    break;
                }
            }

            int endFadeIdx = lastVis;
            for (int i = lastHighIdx; i <= lastVis; i++) {
                if (samples[i].Alpha <= lowThresh) {
                    endFadeIdx = i;
                    break;
                }
            }

            float startFadeT = samples[lastHighIdx].FxTime;
            float endFadeT = (endFadeIdx == lastVis && lastVis + 1 < samples.Count && samples[lastVis].Alpha > lowThresh)
                ? samples[lastVis + 1].FxTime
                : samples[endFadeIdx].FxTime;

            return Mathf.Max(0f, (endFadeT - startFadeT) * 1000f);
        }

        public static void CollectTrackLifecyclesForMountedRig(
            IsoStagingRig rig,
            IFxDefinition definition,
            uint seed,
            bool measurePerTrackSaturation,
            out List<FxTrackLifecycleSummary> lifecycles) {
            CollectTrackLifecyclesForMountedRig(
                rig,
                definition,
                seed,
                measurePerTrackSaturation,
                measurePerTrackSaturation ? FxAuditProfile.Strict : FxAuditProfile.PreviewPreference,
                out lifecycles);
        }

        public static void CollectTrackLifecyclesForMountedRig(
            IsoStagingRig rig,
            IFxDefinition definition,
            uint seed,
            bool measurePerTrackSaturation,
            FxAuditProfile profile,
            out List<FxTrackLifecycleSummary> lifecycles) {
            lifecycles = new List<FxTrackLifecycleSummary>(8);
            if (rig == null || rig.MountedFx == null || definition == null) {
                return;
            }

            FxCompiledInstance instance = rig.MountedFx;
            FxBlueprint bp = instance.Blueprint;
            FxMeta meta = bp.Meta;

            TrackSourceMap sourceMap = FxTrackSourceLocator.LocateForDefinition(definition);

            float effectiveTotalDur = Mathf.Max(0.05f, instance.EffectiveTotalDuration);
            ActCueSpec activeCue = bp.ActCues.Count > 0 ? bp.ActCues[0] : null;
            float hitStopTotal = (!meta.IsLooping && activeCue != null) ? Mathf.Max(0f, activeCue.GetTotalHitStopDuration()) : 0f;
            float maxActEnd = 0f;
            if (!meta.IsLooping) {
                for (int i = 0; i < bp.ActCues.Count; i++) {
                    ActCueSpec cue = bp.ActCues[i];
                    if (cue == null) {
                        continue;
                    }

                    float cueEnd = cue.GetTotalTimelineEndTime();
                    if (cueEnd > maxActEnd) {
                        maxActEnd = cueEnd;
                    }
                }
            }

            float scanWallDuration = meta.IsLooping
                ? Mathf.Max(0.05f, meta.Duration)
                : Mathf.Max(effectiveTotalDur + hitStopTotal, maxActEnd);

            int steps = Mathf.Max(2, Mathf.CeilToInt(scanWallDuration * 60f));
            float stepDt = scanWallDuration / steps;

            var driver = new FxTimeDriver();
            var recorder = new ContinuityRecorder(instance, sourceMap, scanWallDuration);
            uint safeSeed = seed == 0u ? 1234u : seed;

            float effFxT0 = rig.EvaluateActRigForAudit(0f, activeCue);
            driver.EvaluateAtTime(instance, safeSeed, effFxT0, outSnapshot: null, rig.PreviewSubstepCallback);
            rig.SetCameraPerspective(StagePerspective.TopDownIso, rig.Profile.DefaultCameraDistance, rig.ActRig.CurrentCameraShakeOffset);
            recorder.RecordSample(rig, instance, 0f, effFxT0, 0);

            float prevEffFxT = effFxT0;
            for (int s = 1; s <= steps; s++) {
                float wallT = s * stepDt;
                float effFxT = rig.EvaluateActRigForAudit(wallT, activeCue);
                float deltaFx = effFxT - prevEffFxT;

                if (deltaFx > 1e-6f) {
                    driver.StepIncremental(instance, deltaFx, prevEffFxT);
                } else {
                    float evalDur = Mathf.Max(0.01f, instance.EffectiveDuration);
                    float norm = meta.IsLooping
                        ? Mathf.Repeat(Mathf.Max(0f, effFxT), evalDur) / evalDur
                        : Mathf.Clamp01(effFxT / evalDur);
                    rig.SyncSocketsAndBeamsForAudit();
                    instance.EvaluateNonParticleTracks(effFxT, norm);
                }

                prevEffFxT = effFxT;
                rig.SetCameraPerspective(StagePerspective.TopDownIso, rig.Profile.DefaultCameraDistance, rig.ActRig.CurrentCameraShakeOffset);
                recorder.RecordSample(rig, instance, wallT, effFxT, s);
            }

            var tempReport = new FxAuditReport { FxId = meta.Id, Passed = true };
            var tempOpts = new SimAuditOptions {
                Seed = safeSeed,
                MeasurePerTrackSaturation = measurePerTrackSaturation
            };
            bool runOptional = FxAuditPreferences.ShouldRunOptionalChecks(profile) && measurePerTrackSaturation;
            CheckContinuity60Hz(recorder, instance, bp, tempOpts, tempReport);
            BuildTrackLifecyclesAndAttachHints(rig, instance, driver, recorder, sourceMap, tempOpts, safeSeed, runOptionalChecks: runOptional, tempReport);
            lifecycles.AddRange(tempReport.TrackLifecycles);
        }
    }
}
