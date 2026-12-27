using System;
using System.Collections.Generic;

namespace FxStudio.Core {
    public static partial class FxJson {
        public static Dictionary<string, object> SerializeStatusSnapshot(FxStatusSnapshot status) {
            status ??= new FxStatusSnapshot();
            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "healthVerdict", SerializeHealthVerdict(status.HealthVerdict) },
                { "metadata", SerializeMetadata(status.Metadata) },
                { "customAssets", SerializeCustomAssets(status.CustomAssets) }
            };
            if (status.BudgetUtilization != null) {
                map["budgetUtilization"] = SerializeBudgetUtilization(status.BudgetUtilization);
            }

            map["spatialAndFraming"] = SerializeSpatialAndFraming(status.SpatialAndFraming);
            map["visualHealth"] = SerializeVisualHealth(status.VisualHealth);
            map["acts"] = SerializeActs(status.Acts);
            map["tracks"] = SerializeStatusTracks(status.Tracks);
            map["runtimeParity"] = SerializeRuntimeParity(status.RuntimeParity);
            return map;
        }

        private static Dictionary<string, object> SerializeHealthVerdict(FxHealthVerdictStatus hv) {
            hv ??= new FxHealthVerdictStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "status", hv.Status ?? "FailedAudit" },
                { "errorCount", hv.ErrorCount },
                { "warningCount", hv.WarningCount },
                { "advisoryCount", hv.AdvisoryCount },
                { "topActionableFixes", SerializeActionableFixList(hv.TopActionableFixes) },
                { "errors", SerializeActionableFixList(hv.Errors) },
                { "advisories", SerializeActionableFixList(hv.Advisories) }
            };
        }

        private static List<object> SerializeActionableFixList(List<FxActionableFixStatus> source) {
            var list = new List<object>(source != null ? source.Count : 0);
            if (source == null) {
                return list;
            }

            for (int i = 0; i < source.Count; i++) {
                FxActionableFixStatus f = source[i];
                if (f == null) {
                    continue;
                }

                list.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "severity", f.Severity ?? string.Empty },
                    { "code", f.Code ?? string.Empty },
                    { "trackTag", f.TrackTag ?? string.Empty },
                    { "trackName", f.TrackName ?? string.Empty },
                    { "sourceFile", f.SourceFile ?? string.Empty },
                    { "line", f.Line },
                    { "timestamp", f.Timestamp },
                    { "message", f.Message ?? string.Empty },
                    { "fixHint", f.FixHint ?? string.Empty }
                });
            }

            return list;
        }

        private static Dictionary<string, object> SerializeMetadata(FxMetadataStatus meta) {
            meta ??= new FxMetadataStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", meta.FxId ?? string.Empty },
                { "displayName", meta.DisplayName ?? string.Empty },
                { "className", meta.ClassName ?? string.Empty },
                { "category", meta.Category ?? string.Empty },
                { "budgetTier", meta.BudgetTier ?? string.Empty },
                { "executionMode", meta.ExecutionMode ?? "Compiled" },
                { "duration", meta.Duration },
                { "effectiveTotalDuration", meta.EffectiveTotalDuration },
                { "isLooping", meta.IsLooping },
                { "previewStage", meta.PreviewStage ?? string.Empty },
                { "previewFraming", meta.PreviewFraming ?? string.Empty },
                { "sourceFiles", ToStringObjectList(meta.SourceFiles) }
            };
        }

        private static Dictionary<string, object> SerializeCustomAssets(FxCustomAssetsStatus ca) {
            ca ??= new FxCustomAssetsStatus();

            var shaders = new List<object>(ca.Shaders != null ? ca.Shaders.Count : 0);
            if (ca.Shaders != null) {
                for (int i = 0; i < ca.Shaders.Count; i++) {
                    FxCustomShaderStatus s = ca.Shaders[i];
                    if (s == null) {
                        continue;
                    }

                    FxShaderDirectiveStatus dir = s.Directives ?? new FxShaderDirectiveStatus();
                    var dirMap = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "blend", dir.Blend ?? "Auto" },
                        { "blendOp", dir.BlendOp ?? "Add" },
                        { "offset", dir.Offset ?? "0, 0" },
                        { "colorMask", dir.ColorMask ?? "RGBA" },
                        { "zWrite", dir.ZWrite ?? "Auto" },
                        { "zTest", dir.ZTest ?? "LEqual" },
                        { "queue", dir.Queue ?? "Transparent" },
                        { "renderType", dir.RenderType ?? "Transparent" },
                        { "cull", dir.Cull ?? "Auto" },
                        { "alphaMode", dir.AlphaMode ?? "Auto" },
                        { "normalSpace", dir.NormalSpace ?? "World" },
                        { "requireDepth", dir.RequireDepth },
                        { "requireOpaque", dir.RequireOpaque },
                        { "darkCoreContrast", dir.DarkCoreContrast ?? "Auto" },
                        { "vertexColor", dir.VertexColor ?? "Auto" },
                        { "floorClip", dir.FloorClip ?? "Hard" }
                    };

                    var uniforms = new List<object>(s.Uniforms != null ? s.Uniforms.Count : 0);
                    if (s.Uniforms != null) {
                        for (int u = 0; u < s.Uniforms.Count; u++) {
                            FxShaderUniformStatus uni = s.Uniforms[u];
                            if (uni == null) {
                                continue;
                            }

                            uniforms.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "name", uni.Name ?? string.Empty },
                                { "type", uni.Type ?? string.Empty },
                                { "defaultValue", uni.DefaultValue ?? string.Empty }
                            });
                        }
                    }

                    shaders.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "customShaderId", s.CustomShaderId ?? string.Empty },
                        { "shaderName", s.ShaderName ?? string.Empty },
                        { "snippetPath", s.SnippetPath ?? string.Empty },
                        { "generatedShaderPath", s.GeneratedShaderPath ?? string.Empty },
                        { "compiledOk", s.CompiledOk },
                        { "isStale", s.IsStale },
                        { "inCatalog", s.InCatalog },
                        { "includes", ToStringObjectList(s.Includes) },
                        { "directives", dirMap },
                        { "uniforms", uniforms },
                        { "errors", ToStringObjectList(s.Errors) },
                        { "warnings", ToStringObjectList(s.Warnings) }
                    });
                }
            }

            var includes = new List<object>(ca.Includes != null ? ca.Includes.Count : 0);
            if (ca.Includes != null) {
                for (int i = 0; i < ca.Includes.Count; i++) {
                    FxCustomIncludeStatus inc = ca.Includes[i];
                    if (inc == null) {
                        continue;
                    }

                    includes.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "assetPath", inc.AssetPath ?? string.Empty },
                        { "valid", inc.Valid },
                        { "errors", ToStringObjectList(inc.Errors) }
                    });
                }
            }

            var svgs = new List<object>(ca.Svgs != null ? ca.Svgs.Count : 0);
            if (ca.Svgs != null) {
                for (int i = 0; i < ca.Svgs.Count; i++) {
                    FxCustomSvgStatus svg = ca.Svgs[i];
                    if (svg == null) {
                        continue;
                    }

                    svgs.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "relativePath", svg.RelativePath ?? string.Empty },
                        { "assetPath", svg.AssetPath ?? string.Empty },
                        { "generatedCsPath", svg.GeneratedCsPath ?? string.Empty },
                        { "embeddedInGeneratedCs", svg.EmbeddedInGeneratedCs },
                        { "isStale", svg.IsStale },
                        { "valid", svg.Valid },
                        { "errors", ToStringObjectList(svg.Errors) }
                    });
                }
            }

            var shapes2D = new List<object>(ca.Shapes2D != null ? ca.Shapes2D.Count : 0);
            if (ca.Shapes2D != null) {
                for (int i = 0; i < ca.Shapes2D.Count; i++) {
                    FxShape2DStatus s2 = ca.Shapes2D[i];
                    if (s2 == null) {
                        continue;
                    }

                    shapes2D.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "name", s2.Name ?? string.Empty },
                        { "resolution", s2.Resolution },
                        { "width", s2.Width },
                        { "height", s2.Height },
                        { "gridCols", s2.GridCols },
                        { "gridRows", s2.GridRows },
                        { "isFlipbook", s2.IsFlipbook },
                        { "isRamp", s2.IsRamp },
                        { "activePixelCount", s2.ActivePixelCount },
                        { "occupancyRatio", s2.OccupancyRatio },
                        { "tightUvBounds", ToFloatArrayList(s2.TightUvBounds, 4) }
                    });
                }
            }

            var meshes3D = new List<object>(ca.Meshes3D != null ? ca.Meshes3D.Count : 0);
            if (ca.Meshes3D != null) {
                for (int i = 0; i < ca.Meshes3D.Count; i++) {
                    FxMesh3DStatus m3 = ca.Meshes3D[i];
                    if (m3 == null) {
                        continue;
                    }

                    meshes3D.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "name", m3.Name ?? string.Empty },
                        { "vertices", m3.Vertices },
                        { "triangles", m3.Triangles },
                        { "boundsSize", ToFloatArrayList(m3.BoundsSize, 3) },
                        { "degenerateTriangleCount", m3.DegenerateTriangleCount },
                        { "degenerateRatio", m3.DegenerateRatio },
                        { "maxSpineKinkAngleDeg", m3.MaxSpineKinkAngleDeg },
                        { "hasTangledSpine", m3.HasTangledSpine },
                        { "silhouetteSolidity", m3.SilhouetteSolidity },
                        { "meanSilhouetteOverlap", m3.MeanSilhouetteOverlap },
                        { "hasBlobSilhouette", m3.HasBlobSilhouette },
                        { "uvStretchRatio", m3.UvStretchRatio },
                        { "hasUvStretch", m3.HasUvStretch },
                        { "hasNormalAnomaly", m3.HasNormalAnomaly },
                        { "isClosedInverted", m3.IsClosedInverted },
                        { "hasAnyError", m3.HasAnyError },
                        { "hasAnyIssue", m3.HasAnyIssue }
                    });
                }
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "shaders", shaders },
                { "includes", includes },
                { "svgs", svgs },
                { "shapes2D", shapes2D },
                { "meshes3D", meshes3D }
            };
        }

        private static Dictionary<string, object> SerializeBudgetUtilization(FxBudgetUtilizationStatus bu) {
            bu ??= new FxBudgetUtilizationStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "emitters", SerializeIntBudgetMetric(bu.Emitters) },
                { "peakAliveParticles", SerializeIntBudgetMetric(bu.PeakAliveParticles) },
                { "drawCalls", SerializeIntBudgetMetric(bu.DrawCalls) },
                { "p95HardOverdraw", SerializeFloatBudgetMetric(bu.P95HardOverdraw) },
                { "maxHeightY", SerializeFloatBudgetMetric(bu.MaxHeightY) },
                { "minFloorY", SerializeFloorBudgetMetric(bu.MinFloorY) },
                { "customShapes2D", SerializeIntBudgetMetric(bu.CustomShapes2D) },
                { "customMeshVertices", SerializeIntBudgetMetric(bu.CustomMeshVertices) },
                { "customMeshTriangles", SerializeIntBudgetMetric(bu.CustomMeshTriangles) },
                { "peakDistortionTracks", SerializeIntBudgetMetric(bu.PeakDistortionTracks) }
            };
        }

        private static Dictionary<string, object> SerializeIntBudgetMetric(FxBudgetMetricStatus m) {
            m ??= new FxBudgetMetricStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "actual", m.Actual },
                { "limit", m.Limit },
                { "utilizationPercent", m.UtilizationPercent },
                { "exceeded", m.Exceeded }
            };
        }

        private static Dictionary<string, object> SerializeFloatBudgetMetric(FxBudgetFloatMetricStatus m) {
            m ??= new FxBudgetFloatMetricStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "actual", m.Actual },
                { "limit", m.Limit },
                { "utilizationPercent", m.UtilizationPercent },
                { "exceeded", m.Exceeded }
            };
        }

        private static Dictionary<string, object> SerializeFloorBudgetMetric(FxFloorBudgetMetricStatus m) {
            m ??= new FxFloorBudgetMetricStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "actual", m.Actual },
                { "limit", m.Limit },
                { "clippingDepthMeters", m.ClippingDepthMeters },
                { "exceeded", m.Exceeded }
            };
        }

        private static Dictionary<string, object> SerializeSpatialAndFraming(FxSpatialAndFramingStatus sf) {
            sf ??= new FxSpatialAndFramingStatus();
            var offscreen = new List<object>(sf.OffscreenTracks != null ? sf.OffscreenTracks.Count : 0);
            if (sf.OffscreenTracks != null) {
                for (int i = 0; i < sf.OffscreenTracks.Count; i++) {
                    FxOffscreenTrackStatus o = sf.OffscreenTracks[i];
                    if (o == null) {
                        continue;
                    }

                    offscreen.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "tag", o.Tag ?? string.Empty },
                        { "name", o.Name ?? string.Empty },
                        { "kind", o.Kind ?? string.Empty },
                        { "offscreenFrames", o.OffscreenFrames },
                        { "visibleFrames", o.VisibleFrames },
                        { "firstOffscreenTime", o.FirstOffscreenTime }
                    });
                }
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "hasValidBounds", sf.HasValidBounds },
                { "boundsMin", sf.HasValidBounds ? ToFloatArrayList(sf.BoundsMin, 3) : null },
                { "boundsMax", sf.HasValidBounds ? ToFloatArrayList(sf.BoundsMax, 3) : null },
                { "boundsSize", sf.HasValidBounds ? ToFloatArrayList(sf.BoundsSize, 3) : null },
                { "boundsRadius", sf.BoundsRadius },
                { "appliedCameraDistance", sf.AppliedCameraDistance },
                { "peakViewportCoverage", sf.PeakViewportCoverage },
                { "offscreenTrackCount", sf.OffscreenTrackCount },
                { "offscreenTracks", offscreen },
                { "framingStatus", sf.FramingStatus ?? "Fit" }
            };
        }

        private static Dictionary<string, object> SerializeVisualHealth(FxVisualHealthStatus vh) {
            vh ??= new FxVisualHealthStatus();
            FxOverdrawStatus od = vh.Overdraw ?? new FxOverdrawStatus();
            FxContinuityStatus cont = vh.Continuity ?? new FxContinuityStatus();
            FxAoeFootprintStatus aoe = vh.AoeFootprint ?? new FxAoeFootprintStatus();

            var deadTimes = new List<object>(vh.DeadFrameTimestamps != null ? vh.DeadFrameTimestamps.Count : 0);
            if (vh.DeadFrameTimestamps != null) {
                for (int i = 0; i < vh.DeadFrameTimestamps.Count; i++) {
                    deadTimes.Add(vh.DeadFrameTimestamps[i]);
                }
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "meanLuminance", vh.MeanLuminance },
                { "peakLuminance", vh.PeakLuminance },
                { "neutralMeanSaturation", vh.NeutralMeanSaturation },
                { "neutralBlowoutWhiteRatio", vh.NeutralBlowoutWhiteRatio },
                { "daylightMeanSaturation", vh.DaylightMeanSaturation },
                { "daylightContrastDelta", vh.DaylightContrastDelta },
                { "darkMeanSaturation", vh.DarkMeanSaturation },
                { "deadFrameCount", vh.DeadFrameCount },
                { "deadFrameTimestamps", deadTimes },
                {
                    "overdraw",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "peakHardLayers", od.PeakHardLayers },
                        { "p95HardLayers", od.P95HardLayers },
                        { "meanHardLayers", od.MeanHardLayers },
                        { "peakSoftHaloLayers", od.PeakSoftHaloLayers },
                        { "meanSoftHaloLayers", od.MeanSoftHaloLayers },
                        { "rawGeometryPeakLayers", od.RawGeometryPeakLayers },
                        { "elevatedCoverageRatio", od.ElevatedCoverageRatio },
                        { "peakCoverageRatio", od.PeakCoverageRatio },
                        { "sustainedCameraOcclusionSeconds", od.SustainedCameraOcclusionSeconds }
                    }
                },
                {
                    "continuity",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "abruptPopCount", cont.AbruptPopCount },
                        { "flickerCount", cont.FlickerCount },
                        { "teleportDiscontinuityCount", cont.TeleportDiscontinuityCount },
                        { "zFightPairCount", cont.ZFightPairCount },
                        { "loopSeamParticleDelta", cont.LoopSeamParticleDelta },
                        { "loopSeamPositionDelta", cont.LoopSeamPositionDelta }
                    }
                },
                {
                    "aoeFootprint",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "evaluated", aoe.Evaluated },
                        { "centroidOffset", aoe.CentroidOffset },
                        { "maxRadius", aoe.MaxRadius },
                        { "symmetryRatio", aoe.SymmetryRatio }
                    }
                }
            };
        }

        private static List<object> SerializeActs(List<FxActStatus> acts) {
            var list = new List<object>(acts != null ? acts.Count : 0);
            if (acts == null) {
                return list;
            }

            for (int i = 0; i < acts.Count; i++) {
                FxActStatus a = acts[i];
                if (a == null) {
                    continue;
                }

                list.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "index", a.Index },
                    { "preset", a.Preset ?? string.Empty },
                    { "windupDuration", a.WindupDuration },
                    { "hitTimestamp", a.HitTimestamp },
                    { "hitStopDuration", a.HitStopDuration },
                    { "recoveryDuration", a.RecoveryDuration },
                    { "cameraShakeAmp", a.CameraShakeAmp },
                    { "knockbackDistance", a.KnockbackDistance },
                    { "hasOpticalPunch", a.HasOpticalPunch },
                    { "particleCountAtHit", a.ParticleCountAtHit },
                    { "hasValidBoundsAtHit", a.HasValidBoundsAtHit },
                    { "activeTracksAtHit", ToStringObjectList(a.ActiveTracksAtHit) }
                });
            }

            return list;
        }

        private static List<object> SerializeStatusTracks(List<FxTrackStatus> tracks) {
            var list = new List<object>(tracks != null ? tracks.Count : 0);
            if (tracks == null) {
                return list;
            }

            for (int i = 0; i < tracks.Count; i++) {
                FxTrackStatus t = tracks[i];
                if (t == null) {
                    continue;
                }

                list.Add(SerializeTrackStatus(t));
            }

            return list;
        }

        public static Dictionary<string, object> SerializeTrackStatus(FxTrackStatus t) {
            if (t == null) {
                return new Dictionary<string, object>(StringComparer.Ordinal);
            }

            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "tag", t.Tag ?? string.Empty },
                { "name", t.Name ?? string.Empty },
                { "kind", t.Kind ?? string.Empty },
                { "dslMethod", t.DslMethod ?? string.Empty },
                { "shaderSource", t.ShaderSource ?? "LegacyRecipe" },
                { "customShaderId", t.CustomShaderId ?? string.Empty },
                { "recipeId", t.RecipeId ?? string.Empty },
                { "blendMode", t.BlendMode ?? string.Empty },
                { "customShapeName", t.CustomShapeName ?? string.Empty },
                { "customMeshName", t.CustomMeshName ?? string.Empty },
                { "vertexCount", t.VertexCount },
                { "triangleCount", t.TriangleCount },
                { "peakParticles", t.PeakParticles },
                { "peakTrailPoints", t.PeakTrailPoints },
                { "hasValidBounds", t.HasValidBounds },
                { "worldBoundsMin", t.HasValidBounds ? ToFloatArrayList(t.WorldBoundsMin, 3) : null },
                { "worldBoundsMax", t.HasValidBounds ? ToFloatArrayList(t.WorldBoundsMax, 3) : null },
                { "hasScreenBBox", t.HasScreenBBox },
                { "screenBBoxNorm", t.HasScreenBBox ? ToFloatArrayList(t.ScreenBBoxNorm, 4) : null },
                { "offscreenFrames", t.OffscreenFrames },
                { "visibleFrames", t.VisibleFrames },
                { "isClippingFloor", t.IsClippingFloor },
                { "isPreviewOnly", t.IsPreviewOnly },
                { "sourceFile", t.SourceFile ?? string.Empty },
                { "sourceLine", t.SourceLine },
                { "sourceEndLine", t.SourceEndLine },
                { "startTime", t.StartTime },
                { "endTime", t.EndTime },
                { "activeDuration", t.ActiveDuration },
                { "alphaStart", t.AlphaStart },
                { "alphaPeak", t.AlphaPeak },
                { "alphaPreEnd", t.AlphaPreEnd },
                { "alphaEnd", t.AlphaEnd },
                { "fadeOutDurationMs", t.FadeOutDurationMs },
                { "meanSaturation", t.MeanSaturation },
                { "peakRadialSpeedMps", t.PeakRadialSpeedMps },
                { "initialAccelRatio", t.InitialAccelRatio },
                { "hasAbruptPop", t.HasAbruptPop },
                { "fixHint", t.FixHint ?? string.Empty }
            };
            if (!string.IsNullOrEmpty(t.DecalSilhouetteKind)) {
                map["decalSilhouetteKind"] = t.DecalSilhouetteKind;
                map["decalRadialPeakCount"] = t.DecalRadialPeakCount;
                map["decalOuterRingRatio"] = t.DecalOuterRingRatio;
                map["decalAngularFillRatio"] = t.DecalAngularFillRatio;
                map["decalAngularUniformity"] = t.DecalAngularUniformity;
                map["decalFloorLumaLift"] = t.DecalFloorLumaLift;
                map["decalOrphanAftermathSeconds"] = t.DecalOrphanAftermathSeconds;
            }

            return map;
        }

        private static Dictionary<string, object> SerializeRuntimeParity(FxRuntimeParityStatus rp) {
            rp ??= new FxRuntimeParityStatus();
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "compiledOk", rp.CompiledOk },
                { "previewTrackCount", rp.PreviewTrackCount },
                { "runtimeTrackCount", rp.RuntimeTrackCount },
                { "trackCountDelta", rp.TrackCountDelta },
                { "boundsDelta", rp.BoundsDelta },
                { "bakeCompatible", rp.BakeCompatible },
                { "bakeWarnings", ToStringObjectList(rp.BakeWarnings) }
            };
        }

        private static List<object> ToStringObjectList(IReadOnlyList<string> source) {
            var list = new List<object>(source != null ? source.Count : 0);
            if (source != null) {
                for (int i = 0; i < source.Count; i++) {
                    list.Add(source[i] ?? string.Empty);
                }
            }

            return list;
        }

        private static List<object> ToFloatArrayList(float[] values, int expectedLength) {
            var list = new List<object>(expectedLength);
            for (int i = 0; i < expectedLength; i++) {
                float v = values != null && i < values.Length ? values[i] : 0f;
                list.Add(v);
            }

            return list;
        }
    }
}
