using System;
using System.Collections.Generic;
using FxStudio.Core;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public static partial class FxBlueprintCompiler {
        private const float IsometricPitchBiasDegrees = 40f;

        private static readonly List<ParticleSystemVertexStream> s_customShaderParticleStreams =
            new List<ParticleSystemVertexStream>(8) {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AgePercent,
                ParticleSystemVertexStream.StableRandomXY,
                ParticleSystemVertexStream.Speed
            };

        public static FxBlueprint BuildBlueprint(IFxDefinition definition, FxContext context) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            if (context == null) {
                throw new FxStudioBuildException("FxContext cannot be null.");
            }

            context.Rng.Reset();
            var bp = new FxBlueprint(
                definition.Meta,
                definition.ExecutionMode,
                context.HasPalette ? context.Palette : (FxPalette?)null,
                context.Scale,
                definition.GetType().Name);
            definition.Build(bp, context);
            return bp;
        }

        public static FxCompiledInstance Compile(
            IFxDefinition definition,
            FxContext context,
            Transform parent = null) {
            FxBlueprint bp = BuildBlueprint(definition, context);
            return CompileBlueprint(definition, bp, context.Seed, parent, context.IsPreview);
        }

        public static FxCompiledInstance CompileBlueprint(
            IFxDefinition definition,
            FxBlueprint bp,
            uint seed,
            Transform parent = null,
            bool isPreview = false) {
            if (definition == null) {
                throw new FxStudioBuildException("IFxDefinition cannot be null.");
            }

            if (bp == null) {
                throw new FxStudioBuildException("FxBlueprint cannot be null.");
            }

            bp.ValidateAfterBuild();
            ValidateRibbonTrails(bp);
            ValidateNoPaletteTrackUsage(bp);

            var rootGo = new GameObject($"Fx_{bp.Meta.Id}");
            if (parent != null) {
                rootGo.transform.SetParent(parent, worldPositionStays: false);
            }

            var floorPlaneGo = new GameObject("FloorPlaneAnchor");
            floorPlaneGo.transform.SetParent(rootGo.transform, worldPositionStays: false);
            floorPlaneGo.transform.localPosition = new Vector3(0f, FxStudioPaths.FloorPlaneAnchorBias, 0f);
            floorPlaneGo.transform.localRotation = Quaternion.identity;

            var instance = new FxCompiledInstance(rootGo, bp, definition, floorPlaneGo.transform, isPreview);

            try {
                for (int i = 0; i < bp.Motions.Count; i++) {
                    MotionSpec motionSpec = bp.Motions[i];
                    string trackName = motionSpec != null ? motionSpec.Name : $"#{i}";
                    try {
                        if (motionSpec == null) {
                            throw new FxStudioBuildException($"MotionSpec at index {i} is null.");
                        }

                        FxCompiledMotion motion = BuildMotionObject(motionSpec, bp.Scale, rootGo.transform, instance);
                        instance.AddMotion(motion);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Motion", "Build");
                    }
                }

                for (int i = 0; i < bp.Emitters.Count; i++) {
                    EmitterSpec spec = bp.Emitters[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"EmitterSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledEmitter emitter = BuildEmitterObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            rootGo.transform,
                            floorPlaneGo.transform,
                            instance,
                            motionIdx);
                        instance.AddEmitter(emitter);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Emitter", "Build");
                    }
                }

                try {
                    WireEmitterSubEmitters(bp, instance, floorPlaneGo.transform);
                } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                    throw;
                } catch (Exception ex) {
                    throw WrapTrackBuildException(ex, bp.Meta.Id, "Emitter", "SubEmitterWiring");
                }

                for (int i = 0; i < bp.Decals.Count; i++) {
                    GroundDecalSpec spec = bp.Decals[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"GroundDecalSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledDecal decal = BuildDecalObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx);
                        instance.AddDecal(decal);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "GroundDecal", "Build");
                    }
                }

                for (int i = 0; i < bp.Slashes.Count; i++) {
                    SlashSpec spec = bp.Slashes[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"SlashSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledSlash slash = BuildSlashObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx);
                        instance.AddSlash(slash);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "SlashArc", "Build");
                    }
                }

                for (int i = 0; i < bp.Trails.Count; i++) {
                    TrailSpec spec = bp.Trails[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"TrailSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledTrail trail = BuildTrailObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx);
                        instance.AddTrail(trail);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Trail", "Build");
                    }
                }

                for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                    RibbonTrailSpec spec = bp.RibbonTrails[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"RibbonTrailSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledRibbonTrail ribbon = BuildRibbonTrailObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            rootGo.transform,
                            instance,
                            motionIdx);
                        instance.AddRibbonTrail(ribbon);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "RibbonTrail", "Build");
                    }
                }

                for (int i = 0; i < bp.Shields.Count; i++) {
                    ShieldSpec spec = bp.Shields[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"ShieldSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledShield shield = BuildShieldObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx);
                        instance.AddShield(shield);
                        BuildOuterShellsAndEchoes(
                            FxOuterShellParentKind.Shield,
                            i,
                            spec.Name,
                            shield.Transform,
                            shield.MeshFilter.sharedMesh,
                            shield.ResolvedCustomShaderKey,
                            spec.CustomShaderBlendMode,
                            spec.CustomShaderParams,
                            spec.ColorRole,
                            spec.HasExplicitColor,
                            spec.ExplicitColor,
                            spec.ColorHdrMultiplier,
                            spec.CustomShapeName,
                            shield.CustomShapeTexture,
                            spec.CustomShape2Name,
                            shield.CustomShape2Texture,
                            spec.Shape2AccentStrength,
                            spec.ZWriteOverride,
                            spec.OuterShells,
                            spec.PulseEcho,
                            instance);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Shield", "Build");
                    }
                }

                for (int i = 0; i < bp.Beams.Count; i++) {
                    BeamSpec spec = bp.Beams[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"BeamSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledBeam beam = BuildBeamObject(
                            spec,
                            bp,
                            parentTrans,
                            instance,
                            motionIdx,
                            i);
                        instance.AddBeam(beam);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Beam", "Build");
                    }
                }

                int[] mesh3DOrder;
                int[] mesh3DParentIndices;
                try {
                    mesh3DOrder = BuildMesh3DTopologicalOrder(bp.Meshes3D, bp.Meta.Id, out mesh3DParentIndices);
                } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                    throw;
                } catch (Exception ex) {
                    throw WrapTrackBuildException(ex, bp.Meta.Id, "Mesh3D", "TopologicalSort");
                }

                var builtMeshes3D = new FxCompiledMesh3D[bp.Meshes3D.Count];

                for (int k = 0; k < mesh3DOrder.Length; k++) {
                    int i = mesh3DOrder[k];
                    Mesh3DSpec spec = bp.Meshes3D[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        int parentMeshIdx = mesh3DParentIndices[i];
                        Transform parentTrans;
                        int motionIdx;

                        if (parentMeshIdx >= 0) {
                            parentTrans = builtMeshes3D[parentMeshIdx].Transform;
                            motionIdx = -1;
                            builtMeshes3D[parentMeshIdx].HasMeshChildren = true;
                        } else {
                            parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out motionIdx);
                        }

                        builtMeshes3D[i] = BuildMesh3DObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx,
                            parentMeshIdx);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Mesh3D", "Build");
                    }
                }

                for (int i = 0; i < builtMeshes3D.Length; i++) {
                    FxCompiledMesh3D mesh3D = builtMeshes3D[i];
                    Mesh3DSpec spec = mesh3D.Spec;
                    try {
                        instance.AddMesh3D(mesh3D);
                        BuildOuterShellsAndEchoes(
                            FxOuterShellParentKind.Mesh3D,
                            i,
                            spec.Name,
                            mesh3D.Transform,
                            mesh3D.MeshFilter.sharedMesh,
                            mesh3D.ResolvedCustomShaderKey,
                            spec.CustomShaderBlendMode,
                            spec.CustomShaderParams,
                            spec.ColorRole,
                            spec.HasExplicitColor,
                            spec.ExplicitColor,
                            spec.ColorHdrMultiplier,
                            spec.CustomShapeName,
                            mesh3D.CustomShapeTexture,
                            spec.CustomShape2Name,
                            mesh3D.CustomShape2Texture,
                            spec.Shape2AccentStrength,
                            spec.ZWriteOverride,
                            spec.OuterShells,
                            spec.PulseEcho,
                            instance);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, spec?.Name ?? $"#{i}", "Mesh3D", "OuterShells");
                    }
                }

                instance.SetMesh3DEvaluationOrder(mesh3DOrder);

                for (int i = 0; i < bp.MeshArrays.Count; i++) {
                    TrackArraySpec spec = bp.MeshArrays[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"TrackArraySpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledMeshArray meshArray = BuildMeshArrayObject(
                            spec,
                            bp,
                            parentTrans,
                            instance,
                            motionIdx,
                            i,
                            isPreview);
                        instance.AddMeshArray(meshArray);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "MeshArray", "Build");
                    }
                }

                for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                    BoundMeshShellSpec spec = bp.BoundMeshShells[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"BoundMeshShellSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledBoundMeshShell boundShell = BuildBoundMeshShellObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx);
                        instance.AddBoundMeshShell(boundShell);
                        BuildOuterShellsAndEchoes(
                            FxOuterShellParentKind.BoundMeshShell,
                            i,
                            spec.Name,
                            boundShell.Transform,
                            boundShell.FallbackMesh,
                            boundShell.ResolvedCustomShaderKey,
                            spec.CustomShaderBlendMode,
                            spec.CustomShaderParams,
                            spec.ColorRole,
                            spec.HasExplicitColor,
                            spec.ExplicitColor,
                            spec.ColorHdrMultiplier,
                            spec.CustomShapeName,
                            boundShell.CustomShapeTexture,
                            spec.CustomShape2Name,
                            boundShell.CustomShape2Texture,
                            spec.Shape2AccentStrength,
                            spec.ZWriteOverride,
                            spec.OuterShells,
                            spec.PulseEcho,
                            instance);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "BoundMeshShell", "Build");
                    }
                }

                for (int i = 0; i < bp.GpuFields.Count; i++) {
                    GpuFieldSpec spec = bp.GpuFields[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"GpuFieldSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledGpuField gpuField = BuildGpuFieldObject(
                            spec,
                            bp,
                            bp.Scale,
                            parentTrans,
                            instance,
                            motionIdx,
                            i,
                            seed);
                        instance.AddGpuField(gpuField);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "GpuField", "Build");
                    }
                }

                for (int i = 0; i < bp.Lights.Count; i++) {
                    LightSpec spec = bp.Lights[i];
                    string trackName = spec != null ? spec.Name : $"#{i}";
                    try {
                        if (spec == null) {
                            throw new FxStudioBuildException($"LightSpec at index {i} is null.");
                        }

                        Transform parentTrans = ResolveMotionOrRootParent(spec.ParentMotionName, rootGo.transform, instance, out int motionIdx);
                        FxCompiledLight light = BuildLightObject(
                            spec,
                            bp.Scale,
                            parentTrans,
                            motionIdx);
                        instance.AddLight(light);
                    } catch (FxStudioBuildException bEx) when (!string.IsNullOrEmpty(bEx.TrackName)) {
                        throw;
                    } catch (Exception ex) {
                        throw WrapTrackBuildException(ex, trackName, "Light", "Build");
                    }
                }

                ValidateUniformTrackNames(bp, instance);
                instance.BuildSortedEventCues();
                instance.BuildSortedAudioCues();
                instance.RefreshTextureRequirements();
                instance.ResetForDeterministicEval(seed);
                return instance;
            } catch {
                instance.Dispose();
                throw;
            }
        }

        private static void ValidateRibbonTrails(FxBlueprint bp) {
            if (bp.RibbonTrails == null || bp.RibbonTrails.Count == 0) {
                return;
            }

            HashSet<string> motionNames = null;
            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                RibbonTrailSpec s = bp.RibbonTrails[i];
                if (s == null) {
                    continue;
                }

                if (!string.IsNullOrEmpty(s.ParentMotionName)) {
                    if (motionNames == null) {
                        motionNames = new HashSet<string>(bp.Motions.Count, StringComparer.Ordinal);
                        for (int m = 0; m < bp.Motions.Count; m++) {
                            if (bp.Motions[m] != null) {
                                motionNames.Add(bp.Motions[m].Name);
                            }
                        }
                    }

                    if (!motionNames.Contains(s.ParentMotionName)) {
                        throw new FxStudioBuildException(
                            $"[RibbonTrail '{s.Name}'] AttachTo MotionRig '{s.ParentMotionName}' does not exist. Fix: add MotionRig '{s.ParentMotionName}' or fix AttachTo name.",
                            s.Name,
                            "RibbonTrail",
                            "ValidateAfterBuild.OrphanParentMotion");
                    }
                }

                if (s.HasExplicitColor) {
                    bool isAdditive = string.IsNullOrEmpty(s.CustomShaderName)
                        ? true
                        : s.CustomShaderBlendMode == BlendModeKind.Additive;
                    if (isAdditive && s.ExplicitColor.maxColorComponent <= 1e-4f) {
                        throw new FxStudioBuildException(
                            $"[RibbonTrail '{s.Name}'] ExplicitColor ({s.ExplicitColor}) is pure black on Additive blend and renders invisible. Fix: brighten ExplicitColor or switch blend mode to AlphaBlend / Multiply.",
                            s.Name,
                            "RibbonTrail",
                            "ValidateAfterBuild.BlackAdditiveColor");
                    }
                }
            }
        }

        private static void ValidateNoPaletteTrackUsage(FxBlueprint bp) {
            if (bp.HasPalette) {
                return;
            }

            for (int i = 0; i < bp.Emitters.Count; i++) {
                EmitterSpec s = bp.Emitters[i];
                if (s == null) {
                    continue;
                }

                if (s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"Emitter '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }

                if (s.UseTemperatureRamp && s.ColorOverLifeGradient == null) {
                    throw new FxStudioBuildException(
                        $"Emitter '{s.Name}' in FX '{bp.Meta.Id}' uses .TemperatureRamp() without an explicit ColorOverLife gradient, but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Decals.Count; i++) {
                GroundDecalSpec s = bp.Decals[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"GroundDecal '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Slashes.Count; i++) {
                SlashSpec s = bp.Slashes[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"SlashArc '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Trails.Count; i++) {
                TrailSpec s = bp.Trails[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"Trail '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.RibbonTrails.Count; i++) {
                RibbonTrailSpec s = bp.RibbonTrails[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"RibbonTrail '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Lights.Count; i++) {
                LightSpec s = bp.Lights[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"Light '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Shields.Count; i++) {
                ShieldSpec s = bp.Shields[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"Shield '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Beams.Count; i++) {
                BeamSpec s = bp.Beams[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"Beam '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.Meshes3D.Count; i++) {
                Mesh3DSpec s = bp.Meshes3D[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"Mesh3D '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.MeshArrays.Count; i++) {
                TrackArraySpec s = bp.MeshArrays[i];
                if (s == null) {
                    continue;
                }

                if (s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"MeshArray '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.",
                        s.Name,
                        "MeshArray",
                        "ValidateNoPaletteTrackUsage");
                }

                if (s.PerItemColorMode == ArrayPerItemColorMode.PaletteStops) {
                    throw new FxStudioBuildException(
                        $"MeshArray '{s.Name}' in FX '{bp.Meta.Id}' uses .PerItemColor(PaletteColorRole[]) without an FxPalette.",
                        s.Name,
                        "MeshArray",
                        "ValidateNoPaletteTrackUsage");
                }

                if (s.HasItemRibbonTrail && !s.HasItemRibbonExplicitColor) {
                    throw new FxStudioBuildException(
                        $"MeshArray '{s.Name}' in FX '{bp.Meta.Id}' uses AttachItemRibbonTrail with PaletteColorRole '{s.ItemRibbonColorRole}' without an explicit ribbon Color, but no FxPalette was supplied.",
                        s.Name,
                        "MeshArray",
                        "ValidateNoPaletteTrackUsage.ItemRibbon");
                }

                ArrayItemImpactSpec impact = s.ItemImpact;
                if (impact != null && impact.Enabled) {
                    if (impact.SpawnShockwave && !impact.HasShockwaveExplicitColor) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{s.Name}' OnItemImpact.SpawnShockwaveRing in FX '{bp.Meta.Id}' uses PaletteColorRole '{impact.ShockwaveColorRole}' without an explicit shockwave Color, but no FxPalette was supplied.",
                            s.Name,
                            "MeshArray",
                            "ValidateNoPaletteTrackUsage.ImpactShockwave");
                    }

                    if (impact.SpawnSparks && !impact.HasSparkExplicitColor) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{s.Name}' OnItemImpact.SpawnImpactSparks in FX '{bp.Meta.Id}' uses PaletteColorRole '{impact.SparkColorRole}' without an explicit spark Color, but no FxPalette was supplied.",
                            s.Name,
                            "MeshArray",
                            "ValidateNoPaletteTrackUsage.ImpactSparks");
                    }

                    if (impact.PulseLight && !impact.HasLightExplicitColor) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{s.Name}' OnItemImpact.PulseLocalLight in FX '{bp.Meta.Id}' uses PaletteColorRole '{impact.LightColorRole}' without an explicit light Color, but no FxPalette was supplied.",
                            s.Name,
                            "MeshArray",
                            "ValidateNoPaletteTrackUsage.ImpactLight");
                    }
                }
            }

            for (int i = 0; i < bp.BoundMeshShells.Count; i++) {
                BoundMeshShellSpec s = bp.BoundMeshShells[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"BoundMeshShell '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }

            for (int i = 0; i < bp.GpuFields.Count; i++) {
                GpuFieldSpec s = bp.GpuFields[i];
                if (s != null && s.HasExplicitColorRole && !s.HasExplicitColor) {
                    throw new FxStudioBuildException(
                        $"GpuField '{s.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.");
                }
            }
        }

        private static FxStudioBuildException WrapTrackBuildException(
            Exception ex,
            string trackName,
            string trackKind,
            string buildStep) {
            if (ex is FxStudioBuildException bEx && !string.IsNullOrEmpty(bEx.TrackName)) {
                return bEx;
            }

            string safeName = string.IsNullOrEmpty(trackName) ? "<unnamed>" : trackName;
            return new FxStudioBuildException(
                $"[{trackKind} '{safeName}' @ {buildStep}] {ex.Message}",
                safeName,
                trackKind,
                buildStep,
                ex);
        }

        private static void ValidateUniformTrackNames(FxBlueprint bp, FxCompiledInstance instance) {
            IReadOnlyList<FxUniformBindingSpec> bindings = bp.UniformBindings;
            if (bindings == null || bindings.Count == 0) {
                return;
            }

            HashSet<string> validTrackNames = null;
            for (int i = 0; i < bindings.Count; i++) {
                FxUniformBindingSpec binding = bindings[i];
                if (binding == null || string.IsNullOrEmpty(binding.TrackName)) {
                    continue;
                }

                if (validTrackNames == null) {
                    validTrackNames = CollectAllTrackNames(bp, instance);
                }

                if (!validTrackNames.Contains(binding.TrackName)) {
                    string validList = validTrackNames.Count > 0
                        ? string.Join(", ", validTrackNames)
                        : "<none>";
                    throw new FxStudioBuildException(
                        $"Uniform binding '{binding.UniformName}' targets unknown track '{binding.TrackName}' in FX '{bp.Meta.Id}'. Valid track names: {validList}.");
                }
            }
        }

        private static HashSet<string> CollectAllTrackNames(FxBlueprint bp, FxCompiledInstance instance) {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < bp.Emitters.Count; i++) names.Add(bp.Emitters[i].Name);
            for (int i = 0; i < bp.Decals.Count; i++) names.Add(bp.Decals[i].Name);
            for (int i = 0; i < bp.Slashes.Count; i++) names.Add(bp.Slashes[i].Name);
            for (int i = 0; i < bp.Trails.Count; i++) names.Add(bp.Trails[i].Name);
            for (int i = 0; i < bp.RibbonTrails.Count; i++) names.Add(bp.RibbonTrails[i].Name);
            for (int i = 0; i < bp.Shields.Count; i++) names.Add(bp.Shields[i].Name);
            for (int i = 0; i < bp.Beams.Count; i++) names.Add(bp.Beams[i].Name);
            for (int i = 0; i < bp.Meshes3D.Count; i++) names.Add(bp.Meshes3D[i].Name);
            for (int i = 0; i < bp.MeshArrays.Count; i++) names.Add(bp.MeshArrays[i].Name);
            for (int i = 0; i < bp.BoundMeshShells.Count; i++) names.Add(bp.BoundMeshShells[i].Name);
            for (int i = 0; i < bp.GpuFields.Count; i++) names.Add(bp.GpuFields[i].Name);
            for (int i = 0; i < instance.CompiledOuterShells.Count; i++) {
                if (!string.IsNullOrEmpty(instance.CompiledOuterShells[i].Name)) {
                    names.Add(instance.CompiledOuterShells[i].Name);
                }
            }

            return names;
        }

        private static Material ResolveTrackSharedMaterial(
            FxBlueprint bp,
            string trackKind,
            string trackName,
            string customShaderName,
            BlendModeKind customBlend,
            out string resolvedCustomShaderKey) {
            if (string.IsNullOrWhiteSpace(customShaderName)) {
                throw new FxStudioBuildException(
                    $"{trackKind} '{trackName}' in FX '{bp.Meta.Id}' must specify .CustomShader(shaderName, blendMode).");
            }

            resolvedCustomShaderKey = CustomShaderRegistry.ResolveShaderKey(
                bp != null ? bp.OwnerDefinitionTypeName : string.Empty,
                customShaderName);
            return CustomShaderRegistry.GetSharedMaterial(resolvedCustomShaderKey, customBlend);
        }

        internal static bool HasPaintedRegions(CustomMesh3DSpec meshSpec) {
            if (meshSpec == null || meshSpec.Commands == null) {
                return false;
            }

            for (int i = 0; i < meshSpec.Commands.Count; i++) {
                if (meshSpec.Commands[i].HasRegionColor) {
                    return true;
                }
            }

            return false;
        }

        private static void WireEmitterSubEmitters(
            FxBlueprint bp,
            FxCompiledInstance instance,
            Transform floorPlane) {
            var emitters = instance.CompiledEmitters;
            if (emitters.Count == 0) {
                return;
            }

            var indexByName = new Dictionary<string, int>(emitters.Count, StringComparer.Ordinal);
            for (int i = 0; i < emitters.Count; i++) {
                string eName = emitters[i].Spec.Name;
                if (!indexByName.ContainsKey(eName)) {
                    indexByName[eName] = i;
                }
            }

            for (int i = 0; i < emitters.Count; i++) {
                FxCompiledEmitter parentCe = emitters[i];
                EmitterSpec spec = parentCe.Spec;
                bool hasCol = !string.IsNullOrEmpty(spec.CollisionSubEmitterName);
                bool hasDeath = !string.IsNullOrEmpty(spec.DeathSubEmitterName);
                if (!hasCol && !hasDeath) {
                    continue;
                }

                ParticleSystem.SubEmittersModule subModule = parentCe.ParticleSystem.subEmitters;
                subModule.enabled = true;
                parentCe.HasSubEmitters = true;

                if (hasCol) {
                    AttachSubEmitterChild(
                        bp,
                        emitters,
                        indexByName,
                        i,
                        spec.CollisionSubEmitterName,
                        ParticleSystemSubEmitterType.Collision,
                        subModule);

                    if (!spec.FloorBounce && !spec.AllowSubGround && floorPlane != null) {
                        ParticleSystem.CollisionModule col = parentCe.ParticleSystem.collision;
                        col.enabled = true;
                        col.type = ParticleSystemCollisionType.Planes;
                        col.SetPlane(0, floorPlane);
                        col.bounce = 0f;
                        col.dampen = 1f;
                        col.lifetimeLoss = 1f;
                        col.radiusScale = 0.02f;
                        col.enableDynamicColliders = false;
                        col.colliderForce = 0f;
                    }
                }

                if (hasDeath) {
                    AttachSubEmitterChild(
                        bp,
                        emitters,
                        indexByName,
                        i,
                        spec.DeathSubEmitterName,
                        ParticleSystemSubEmitterType.Death,
                        subModule);
                }
            }

            ValidateNoSubEmitterCycles(emitters, indexByName, bp.Meta.Id);
        }

        private static void AttachSubEmitterChild(
            FxBlueprint bp,
            IReadOnlyList<FxCompiledEmitter> emitters,
            Dictionary<string, int> indexByName,
            int parentIndex,
            string childName,
            ParticleSystemSubEmitterType triggerType,
            ParticleSystem.SubEmittersModule subModule) {
            FxCompiledEmitter parentCe = emitters[parentIndex];
            if (!indexByName.TryGetValue(childName, out int childIndex)) {
                throw new FxStudioBuildException(
                    $"Emitter '{parentCe.Spec.Name}' in FX '{bp.Meta.Id}' references unknown Sub-Emitter '{childName}'.");
            }

            if (childIndex == parentIndex) {
                throw new FxStudioBuildException(
                    $"Emitter '{parentCe.Spec.Name}' in FX '{bp.Meta.Id}' cannot attach itself as a Sub-Emitter.");
            }

            FxCompiledEmitter childCe = emitters[childIndex];
            childCe.IsSubEmitterChild = true;

            Transform childTrans = childCe.ParticleSystem.transform;
            childTrans.SetParent(parentCe.ParticleSystem.transform, worldPositionStays: false);
            childTrans.localPosition = Vector3.zero;
            childTrans.localRotation = Quaternion.identity;
            childTrans.localScale = Vector3.one;

            ParticleSystem.MainModule childMain = childCe.ParticleSystem.main;
            childMain.playOnAwake = false;
            childMain.loop = false;

            ParticleSystem.MainModule parentMain = parentCe.ParticleSystem.main;
            if (parentMain.simulationSpace == ParticleSystemSimulationSpace.Custom && parentMain.customSimulationSpace != null) {
                childMain.simulationSpace = ParticleSystemSimulationSpace.Custom;
                childMain.customSimulationSpace = parentMain.customSimulationSpace;
            }

            subModule.AddSubEmitter(
                childCe.ParticleSystem,
                triggerType,
                ParticleSystemSubEmitterProperties.InheritNothing);
        }

        private static void ValidateNoSubEmitterCycles(
            IReadOnlyList<FxCompiledEmitter> emitters,
            Dictionary<string, int> indexByName,
            string fxId) {
            var state = new int[emitters.Count];
            for (int i = 0; i < emitters.Count; i++) {
                if (state[i] == 0) {
                    VisitSubEmitterGraph(i, emitters, indexByName, state, fxId);
                }
            }
        }

        private static void VisitSubEmitterGraph(
            int idx,
            IReadOnlyList<FxCompiledEmitter> emitters,
            Dictionary<string, int> indexByName,
            int[] state,
            string fxId) {
            state[idx] = 1;
            EmitterSpec spec = emitters[idx].Spec;

            if (!string.IsNullOrEmpty(spec.CollisionSubEmitterName) &&
                indexByName.TryGetValue(spec.CollisionSubEmitterName, out int colIdx)) {
                if (state[colIdx] == 1) {
                    throw new FxStudioBuildException(
                        $"Circular Sub-Emitter cycle detected involving '{spec.Name}' -> '{spec.CollisionSubEmitterName}' in FX '{fxId}'.");
                }

                if (state[colIdx] == 0) {
                    VisitSubEmitterGraph(colIdx, emitters, indexByName, state, fxId);
                }
            }

            if (!string.IsNullOrEmpty(spec.DeathSubEmitterName) &&
                indexByName.TryGetValue(spec.DeathSubEmitterName, out int deathIdx)) {
                if (state[deathIdx] == 1) {
                    throw new FxStudioBuildException(
                        $"Circular Sub-Emitter cycle detected involving '{spec.Name}' -> '{spec.DeathSubEmitterName}' in FX '{fxId}'.");
                }

                if (state[deathIdx] == 0) {
                    VisitSubEmitterGraph(deathIdx, emitters, indexByName, state, fxId);
                }
            }

            state[idx] = 2;
        }

        private static void BuildOuterShellsAndEchoes(
            FxOuterShellParentKind parentKind,
            int parentIndex,
            string parentName,
            Transform parentTransform,
            Mesh sharedMesh,
            string resolvedCustomShaderKey,
            BlendModeKind customShaderBlendMode,
            Vector4 customShaderParams,
            PaletteColorRole colorRole,
            bool hasExplicitColor,
            Color explicitColor,
            float colorHdrMultiplier,
            string customShapeName,
            Texture2D customShapeTexture,
            string customShape2Name,
            Texture2D customShape2Texture,
            float shape2AccentStrength,
            bool? zWriteOverride,
            List<OuterShellSpec> outerShells,
            PulseEchoSpec pulseEcho,
            FxCompiledInstance instance) {
            bool hasOuter = outerShells != null && outerShells.Count > 0;
            bool hasEcho = pulseEcho != null && pulseEcho.EchoCount > 0;
            if (!hasOuter && !hasEcho) {
                return;
            }

            if (string.IsNullOrEmpty(resolvedCustomShaderKey)) {
                throw new FxStudioBuildException(
                    $"Track '{parentName}' cannot build OuterShells/PulseEcho without a resolved custom shader.");
            }

            Material sharedMaterial = CustomShaderRegistry.GetSharedMaterial(resolvedCustomShaderKey, customShaderBlendMode);

            if (outerShells != null) {
                for (int s = 0; s < outerShells.Count; s++) {
                    OuterShellSpec shellSpec = outerShells[s];
                    if (shellSpec == null) {
                        continue;
                    }

                    var go = new GameObject($"OuterShell_{parentName}_{s}");
                    go.transform.SetParent(parentTransform, worldPositionStays: false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one * shellSpec.ScaleMultiplier;

                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = sharedMesh;

                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = sharedMaterial;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;

                    instance.AddOuterShell(new FxCompiledOuterShell {
                        Name = $"{parentName}_shell_{s}",
                        ParentKind = parentKind,
                        ParentIndex = parentIndex,
                        ParentTrackName = parentName,
                        IsEcho = false,
                        EchoIndex = 0,
                        ShellSpec = shellSpec,
                        EchoSpec = null,
                        ResolvedCustomShaderKey = resolvedCustomShaderKey,
                        CustomShaderBlendMode = customShaderBlendMode,
                        CustomShaderParams = customShaderParams,
                        ColorRole = colorRole,
                        HasExplicitColor = hasExplicitColor,
                        ExplicitColor = explicitColor,
                        ColorHdrMultiplier = colorHdrMultiplier,
                        CustomShapeName = customShapeName ?? string.Empty,
                        CustomShape2Name = customShape2Name ?? string.Empty,
                        Shape2AccentStrength = shape2AccentStrength,
                        ZWriteOverride = zWriteOverride,
                        Transform = go.transform,
                        MeshFilter = filter,
                        Renderer = renderer,
                        CustomShapeTexture = customShapeTexture,
                        CustomShape2Texture = customShape2Texture
                    });
                }
            }

            if (hasEcho) {
                for (int e = 0; e < pulseEcho.EchoCount; e++) {
                    var go = new GameObject($"PulseEcho_{parentName}_{e}");
                    go.transform.SetParent(parentTransform, worldPositionStays: false);
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;

                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = sharedMesh;

                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = sharedMaterial;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;

                    instance.AddOuterShell(new FxCompiledOuterShell {
                        Name = $"{parentName}_echo_{e}",
                        ParentKind = parentKind,
                        ParentIndex = parentIndex,
                        ParentTrackName = parentName,
                        IsEcho = true,
                        EchoIndex = e,
                        ShellSpec = null,
                        EchoSpec = pulseEcho,
                        ResolvedCustomShaderKey = resolvedCustomShaderKey,
                        CustomShaderBlendMode = customShaderBlendMode,
                        CustomShaderParams = customShaderParams,
                        ColorRole = colorRole,
                        HasExplicitColor = hasExplicitColor,
                        ExplicitColor = explicitColor,
                        ColorHdrMultiplier = colorHdrMultiplier,
                        CustomShapeName = customShapeName ?? string.Empty,
                        CustomShape2Name = customShape2Name ?? string.Empty,
                        Shape2AccentStrength = shape2AccentStrength,
                        ZWriteOverride = zWriteOverride,
                        Transform = go.transform,
                        MeshFilter = filter,
                        Renderer = renderer,
                        CustomShapeTexture = customShapeTexture,
                        CustomShape2Texture = customShape2Texture
                    });
                }
            }
        }

        private static FxCompiledBoundMeshShell BuildBoundMeshShellObject(
            BoundMeshShellSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "BoundMeshShell",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = shapeHandle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "BoundMeshShell",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "BoundMeshShell",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"BoundMeshShell_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;

            Mesh fallbackMesh = BuildGeodesicSphereMesh(2);
            fallbackMesh.name = $"FxStudio_BoundShellFallback_{spec.Name}";
            owner.RegisterOwnedMesh(fallbackMesh);

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = fallbackMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = spec.ShadowCasting;
            renderer.receiveShadows = spec.ReceiveShadows;

            return new FxCompiledBoundMeshShell {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                FallbackMesh = fallbackMesh,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static ShapeTextureHandle ResolveAndAcquireCustomShape2D(
            FxBlueprint bp,
            string shapeName,
            string ownerKind,
            string ownerName,
            FxCompiledInstance instance,
            out CustomShape2DSpec shapeSpec) {
            if (!bp.TryGetCustomShape2D(shapeName, out shapeSpec)) {
                string available = FormatAvailableShape2DNames(bp.CustomShapes2D);
                throw new FxStudioBuildException(
                    $"{ownerKind} '{ownerName}' in FX '{bp.Meta.Id}' references unknown CustomShape2D '{shapeName}'. " +
                    $"Defined shapes: {available}.");
            }

            ShapeTextureHandle handle = FxShapeCache.Acquire2D(shapeSpec);
            instance.RegisterAcquiredShape2D(handle);
            return handle;
        }

        private static ShapeMeshHandle ResolveAndAcquireCustomMesh3D(
            FxBlueprint bp,
            string meshName,
            string ownerKind,
            string ownerName,
            FxCompiledInstance instance,
            out CustomMesh3DSpec meshSpec) {
            if (!bp.TryGetCustomMesh3D(meshName, out meshSpec)) {
                string available = FormatAvailableMesh3DNames(bp.CustomMeshes3D);
                throw new FxStudioBuildException(
                    $"{ownerKind} '{ownerName}' in FX '{bp.Meta.Id}' references unknown CustomMesh3D '{meshName}'. " +
                    $"Defined meshes3D: {available}.");
            }

            ShapeMeshHandle handle = FxShapeCache.AcquireMesh3D(meshSpec);
            instance.RegisterAcquiredMesh3D(handle);
            return handle;
        }

        private static string FormatAvailableShape2DNames(IReadOnlyList<CustomShape2DSpec> shapes) {
            if (shapes == null || shapes.Count == 0) {
                return "<none>";
            }

            var names = new string[shapes.Count];
            for (int i = 0; i < shapes.Count; i++) {
                names[i] = shapes[i].Name;
            }

            return string.Join(", ", names);
        }

        private static string FormatAvailableMesh3DNames(IReadOnlyList<CustomMesh3DSpec> meshes) {
            if (meshes == null || meshes.Count == 0) {
                return "<none>";
            }

            var names = new string[meshes.Count];
            for (int i = 0; i < meshes.Count; i++) {
                names[i] = meshes[i].Name;
            }

            return string.Join(", ", names);
        }

        private static Transform ResolveMotionOrRootParent(
            string motionName,
            Transform rootTransform,
            FxCompiledInstance instance,
            out int motionIndex) {
            if (string.IsNullOrEmpty(motionName)) {
                motionIndex = -1;
                return rootTransform;
            }

            motionIndex = instance.FindMotionIndex(motionName);
            if (motionIndex < 0) {
                throw new FxStudioBuildException(
                    $"MotionRig '{motionName}' referenced via AttachTo() does not exist on blueprint '{instance.Blueprint.Meta.Id}'.");
            }

            return instance.CompiledMotions[motionIndex].Transform;
        }

        private static bool IsMesh3DAlignMode(IsometricAlignMode mode) {
            return mode == IsometricAlignMode.Mesh3D ||
                   mode == IsometricAlignMode.Mesh3DAlignedToVelocity;
        }

        private static FxCompiledMotion BuildMotionObject(
            MotionSpec spec,
            float scale,
            Transform rootTransform,
            FxCompiledInstance instance) {
            if (!Enum.IsDefined(typeof(MotionPathKind), spec.PathKind)) {
                throw new FxStudioBuildException($"Unsupported MotionPathKind '{spec.PathKind}'.");
            }

            var go = new GameObject($"Motion_{spec.Name}");
            go.transform.SetParent(rootTransform, worldPositionStays: false);

            Vector3 socketOffset = instance.ResolveSocketLocalPosition(spec.Socket);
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
                0f,
                scale,
                spec.Duration,
                out Vector3 tangent,
                spec.HelixTurns,
                spec.SplineWaypoints,
                spec.SplineClosed,
                spec.SpinAngleCurve,
                spec.AngularSpeedCurve);

            go.transform.localPosition = pos;
            if (spec.OrientAlongVelocity && tangent.sqrMagnitude > 1e-6f) {
                go.transform.localRotation = Quaternion.LookRotation(tangent, Vector3.up);
            } else {
                go.transform.localRotation = Quaternion.identity;
            }

            return new FxCompiledMotion {
                Spec = spec,
                Transform = go.transform
            };
        }

        private static FxCompiledEmitter BuildEmitterObject(
            EmitterSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            Transform rootTransform,
            Transform floorPlane,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            if (!string.IsNullOrEmpty(spec.CustomMesh3DName) && !IsMesh3DAlignMode(spec.AlignMode)) {
                throw new FxStudioBuildException(
                    $"Emitter '{spec.Name}' uses CustomMesh3D '{spec.CustomMesh3DName}' but AlignMode was changed to '{spec.AlignMode}'. " +
                    $"AlignMode must be IsometricAlignMode.Mesh3D or IsometricAlignMode.Mesh3DAlignedToVelocity.");
            }

            Texture2D customShapeTex = null;
            CustomShape2DSpec customShapeSpec = null;
            Vector4 tightUvBounds = new Vector4(0f, 0f, 1f, 1f);

            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "Emitter",
                    spec.Name,
                    owner,
                    out customShapeSpec);
                customShapeTex = handle.Texture;
                if (handle.IsValid && customShapeSpec != null &&
                    !customShapeSpec.IsFlipbook && !customShapeSpec.IsSeamlessTile && !customShapeSpec.IsRamp) {
                    tightUvBounds = FxShape2DRasterizer.ToShaderTightBoundsVector(handle.Metrics.PaddedTightUvBounds);
                }
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "Emitter",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material sharedMat = ResolveTrackSharedMaterial(
                bp,
                "Emitter",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"Emitter_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            Vector3 socketOffset = parentMotionIndex < 0 ? owner.ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
            go.transform.localPosition = socketOffset + spec.LocalOffset * scale;
            go.transform.localRotation = Quaternion.Euler(spec.LocalRotationEuler);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 1u;

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = spec.Looping;
            main.duration = Mathf.Max(0.05f, spec.Duration);
            main.startDelay = spec.SpawnMode == EmitterSpawnMode.Default ? spec.StartDelay : 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(spec.LifetimeRange.x, spec.LifetimeRange.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(spec.SpeedRange.x * scale, spec.SpeedRange.y * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(spec.SizeRange.x * scale, spec.SizeRange.y * scale);
            main.gravityModifier = spec.GravityModifier;
            main.maxParticles = spec.MaxParticles;

            bool usesSocketInheritVelocity = parentMotionIndex < 0 &&
                                             spec.Socket != FxTrackSocket.DefaultRoot &&
                                             Mathf.Abs(spec.InheritMotionVelocityFactor) > 1e-5f;
            if ((parentMotionIndex >= 0 || usesSocketInheritVelocity) && rootTransform != null) {
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
                main.customSimulationSpace = rootTransform;
            } else {
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
            }

            if ((parentMotionIndex >= 0 || usesSocketInheritVelocity) &&
                Mathf.Abs(spec.InheritMotionVelocityFactor) > 1e-5f) {
                ParticleSystem.InheritVelocityModule inheritVel = ps.inheritVelocity;
                inheritVel.enabled = true;
                inheritVel.mode = ParticleSystemInheritVelocityMode.Initial;
                inheritVel.curve = new ParticleSystem.MinMaxCurve(spec.InheritMotionVelocityFactor);
            }

            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            if (spec.AlignMode == IsometricAlignMode.Mesh3D) {
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(
                    spec.StartRotationDegRange.x * Mathf.Deg2Rad,
                    spec.StartRotationDegRange.y * Mathf.Deg2Rad);
                main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationZ = new ParticleSystem.MinMaxCurve(
                    spec.StartRotationDegRange.x * 0.5f * Mathf.Deg2Rad,
                    spec.StartRotationDegRange.y * 0.5f * Mathf.Deg2Rad);

                if (spec.AngularVelocityDegRange.sqrMagnitude > 1e-6f) {
                    ParticleSystem.RotationOverLifetimeModule rotOverLife = ps.rotationOverLifetime;
                    rotOverLife.enabled = true;
                    rotOverLife.separateAxes = true;
                    rotOverLife.x = new ParticleSystem.MinMaxCurve(
                        spec.AngularVelocityDegRange.x * Mathf.Deg2Rad,
                        spec.AngularVelocityDegRange.y * Mathf.Deg2Rad);
                    rotOverLife.y = new ParticleSystem.MinMaxCurve(
                        spec.AngularVelocityDegRange.x * Mathf.Deg2Rad,
                        spec.AngularVelocityDegRange.y * Mathf.Deg2Rad);
                    rotOverLife.z = new ParticleSystem.MinMaxCurve(
                        spec.AngularVelocityDegRange.x * 0.5f * Mathf.Deg2Rad,
                        spec.AngularVelocityDegRange.y * 0.5f * Mathf.Deg2Rad);
                }
            } else if (spec.AlignMode == IsometricAlignMode.Mesh3DAlignedToVelocity) {
                if (spec.StartRotationDegRange.sqrMagnitude > 1e-6f) {
                    main.startRotation3D = true;
                    main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 0f);
                    main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 0f);
                    main.startRotationZ = new ParticleSystem.MinMaxCurve(
                        spec.StartRotationDegRange.x * Mathf.Deg2Rad,
                        spec.StartRotationDegRange.y * Mathf.Deg2Rad);
                }

                if (spec.AngularVelocityDegRange.sqrMagnitude > 1e-6f) {
                    ParticleSystem.RotationOverLifetimeModule rotOverLife = ps.rotationOverLifetime;
                    rotOverLife.enabled = true;
                    rotOverLife.separateAxes = true;
                    rotOverLife.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                    rotOverLife.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                    rotOverLife.z = new ParticleSystem.MinMaxCurve(
                        spec.AngularVelocityDegRange.x * Mathf.Deg2Rad,
                        spec.AngularVelocityDegRange.y * Mathf.Deg2Rad);
                }
            } else {
                if (spec.StartRotationDegRange.sqrMagnitude > 1e-6f) {
                    main.startRotation = new ParticleSystem.MinMaxCurve(
                        spec.StartRotationDegRange.x * Mathf.Deg2Rad,
                        spec.StartRotationDegRange.y * Mathf.Deg2Rad);
                }

                if (spec.AngularVelocityDegRange.sqrMagnitude > 1e-6f) {
                    ParticleSystem.RotationOverLifetimeModule rotOverLife = ps.rotationOverLifetime;
                    rotOverLife.enabled = true;
                    rotOverLife.z = new ParticleSystem.MinMaxCurve(
                        spec.AngularVelocityDegRange.x * Mathf.Deg2Rad,
                        spec.AngularVelocityDegRange.y * Mathf.Deg2Rad);
                }
            }

            EmitterBurstSpec[] resolvedBursts = spec.BuildSortedBurstArray();
            ParticleSystem.Burst[] cachedBurstArray = resolvedBursts.Length > 0
                ? new ParticleSystem.Burst[resolvedBursts.Length]
                : null;
            ParticleSystem.EmissionModule emission = ps.emission;
            if (spec.SpawnMode == EmitterSpawnMode.Default) {
                emission.enabled = true;
                emission.rateOverTime = spec.RateOverTime;
                if (cachedBurstArray != null) {
                    for (int bi = 0; bi < resolvedBursts.Length; bi++) {
                        short count = (short)Mathf.Clamp(resolvedBursts[bi].Count, 1, short.MaxValue);
                        cachedBurstArray[bi] = new ParticleSystem.Burst(resolvedBursts[bi].Time, count);
                    }

                    emission.SetBursts(cachedBurstArray);
                } else {
                    emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
                }
            } else {
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(Array.Empty<ParticleSystem.Burst>());
            }

            Mesh targetMeshFallback = null;
            if (spec.EmissionShape == EmissionShapeKind.TargetMesh) {
                targetMeshFallback = BuildMesh3D(Mesh3DShape.Sphere);
                targetMeshFallback.name = $"FxStudio_TargetMeshFallback_{spec.Name}";
                owner.RegisterOwnedMesh(targetMeshFallback);
            }

            ApplyEmissionShape(ps.shape, spec, scale, targetMeshFallback);

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = spec.SizeOverLifeCurve ?? AnimationCurve.Linear(0f, 1f, 1f, Mathf.Max(0.02f, spec.EndSizeScale));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystem.ColorOverLifetimeModule colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            if (spec.ColorOverLifeGradient != null) {
                colorOverLife.color = spec.ColorOverLifeGradient;
            } else {
                var alphaFade = new Gradient();
                alphaFade.SetKeys(
                    new[] {
                        new GradientColorKey(Color.white, 0f),
                        new GradientColorKey(Color.white, 1f)
                    },
                    new[] {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(1f, 0.1f),
                        new GradientAlphaKey(0.8f, 0.65f),
                        new GradientAlphaKey(0f, 1f)
                    });
                colorOverLife.color = alphaFade;
            }

            if (spec.Drag > 0f) {
                ParticleSystem.LimitVelocityOverLifetimeModule limitVel = ps.limitVelocityOverLifetime;
                limitVel.enabled = true;
                limitVel.drag = spec.Drag;
                limitVel.multiplyDragByParticleSize = false;
                limitVel.multiplyDragByParticleVelocity = true;
            }

            if (spec.TurbulenceStrength > 0f) {
                ParticleSystem.NoiseModule noise = ps.noise;
                noise.enabled = true;
                noise.strength = spec.TurbulenceStrength * scale;
                noise.frequency = spec.TurbulenceFrequency;
                noise.quality = ParticleSystemNoiseQuality.Medium;
            }

            if (spec.OrbitEnabled ||
                Mathf.Abs(spec.RadialVelocity) > 1e-5f ||
                Mathf.Abs(spec.OrbitVelocityX) > 1e-5f ||
                Mathf.Abs(spec.OrbitVelocityZ) > 1e-5f) {
                ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.orbitalX = spec.OrbitVelocityX;
                vel.orbitalY = spec.OrbitVelocityY;
                vel.orbitalZ = spec.OrbitVelocityZ;
                vel.radial = spec.RadialVelocity * scale;
            }

            bool useAnalyticFloorBounce = false;
            if (spec.FloorBounce && !spec.AllowSubGround) {
                if (!string.IsNullOrEmpty(spec.CollisionSubEmitterName) && floorPlane != null) {
                    ParticleSystem.CollisionModule collision = ps.collision;
                    collision.enabled = true;
                    collision.type = ParticleSystemCollisionType.Planes;
                    collision.SetPlane(0, floorPlane);
                    collision.bounce = spec.BounceFactor;
                    collision.dampen = spec.DampenFactor;
                    collision.radiusScale = spec.FloorRadiusScale > 0f ? spec.FloorRadiusScale : 0.02f;
                    collision.enableDynamicColliders = false;
                    collision.colliderForce = 0f;
                } else {
                    useAnalyticFloorBounce = true;
                }
            }

            if (customShapeSpec != null && customShapeSpec.IsFlipbook) {
                ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                tsa.mode = ParticleSystemAnimationMode.Grid;
                tsa.numTilesX = customShapeSpec.GridCols;
                tsa.numTilesY = customShapeSpec.GridRows;
                tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.9999f));
                tsa.cycleCount = 1;
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = sharedMat;
            renderer.shadowCastingMode = spec.ShadowCasting;
            renderer.receiveShadows = spec.ReceiveShadows;
            ApplyIsometricAlignment(renderer, spec, bp, owner, spec.ElevationBias * scale);
            renderer.SetActiveVertexStreams(s_customShaderParticleStreams);

            return new FxCompiledEmitter {
                Spec = spec,
                ParticleSystem = ps,
                Renderer = renderer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                TightUvBounds = tightUvBounds,
                TargetMeshFallback = targetMeshFallback,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex,
                ResolvedBursts = resolvedBursts,
                ScaledBurstsScratch = resolvedBursts.Length > 0 ? new EmitterBurstSpec[resolvedBursts.Length] : null,
                CachedBurstArray = cachedBurstArray,
                UseAnalyticFloorBounce = useAnalyticFloorBounce
            };
        }

        private static void ApplyEmissionShape(
            ParticleSystem.ShapeModule shape,
            EmitterSpec spec,
            float scale,
            Mesh targetMeshFallback) {
            shape.enabled = true;
            float radius = Mathf.Max(0.01f, spec.EmissionRadius * scale);

            switch (spec.EmissionShape) {
                case EmissionShapeKind.Cone:
                    shape.shapeType = ParticleSystemShapeType.Cone;
                    shape.radius = radius;
                    shape.angle = spec.ConeAngleDegrees;
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;
                case EmissionShapeKind.Sphere:
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = radius;
                    shape.radiusThickness = Mathf.Clamp01(spec.ShapeRadiusThickness);
                    shape.rotation = Vector3.zero;
                    break;
                case EmissionShapeKind.Hemisphere:
                    shape.shapeType = ParticleSystemShapeType.Hemisphere;
                    shape.radius = radius;
                    shape.radiusThickness = Mathf.Clamp01(spec.ShapeRadiusThickness);
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;
                case EmissionShapeKind.CircleEdge:
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = radius;
                    shape.radiusThickness = 0f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;
                case EmissionShapeKind.Ring:
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = radius;
                    shape.radiusThickness = Mathf.Clamp(spec.ShapeRadiusThickness, 0.05f, 0.65f);
                    shape.rotation = new Vector3(-90f, 0f, 0f);
                    break;
                case EmissionShapeKind.Box:
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = spec.ShapeBoxSize * scale;
                    shape.rotation = Vector3.zero;
                    break;
                case EmissionShapeKind.TargetMesh:
                    shape.shapeType = ParticleSystemShapeType.Mesh;
                    shape.mesh = targetMeshFallback;
                    shape.meshShapeType = ParticleSystemMeshShapeType.Triangle;
                    shape.rotation = Vector3.zero;
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported EmissionShapeKind '{spec.EmissionShape}'.");
            }
        }

        private static void ApplyIsometricAlignment(
            ParticleSystemRenderer renderer,
            EmitterSpec spec,
            FxBlueprint bp,
            FxCompiledInstance owner,
            float elevationBias) {
            switch (spec.AlignMode) {
                case IsometricAlignMode.HorizontalBillboard:
                    renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
                    renderer.alignment = ParticleSystemRenderSpace.World;
                    renderer.pivot = Vector3.zero;
                    break;
                case IsometricAlignMode.VelocityStretched:
                    renderer.renderMode = ParticleSystemRenderMode.Stretch;
                    renderer.velocityScale = spec.StretchVelocityScale;
                    renderer.lengthScale = spec.StretchLengthScale;
                    renderer.pivot = Vector3.zero;
                    break;
                case IsometricAlignMode.VerticalBillboard:
                    renderer.renderMode = ParticleSystemRenderMode.VerticalBillboard;
                    renderer.pivot = new Vector3(0f, elevationBias, 0f);
                    break;
                case IsometricAlignMode.CameraFacingWithPitchBias:
                    renderer.renderMode = ParticleSystemRenderMode.Billboard;
                    float pitchNormalizedBias = Mathf.Sin(IsometricPitchBiasDegrees * Mathf.Deg2Rad) * 0.25f;
                    renderer.pivot = new Vector3(0f, pitchNormalizedBias + elevationBias, 0f);
                    break;
                case IsometricAlignMode.Mesh3D:
                    renderer.renderMode = ParticleSystemRenderMode.Mesh;
                    renderer.alignment = ParticleSystemRenderSpace.Local;
                    AssignEmitterMesh(renderer, spec, bp, owner);
                    renderer.pivot = Vector3.zero;
                    break;
                case IsometricAlignMode.Mesh3DAlignedToVelocity:
                    renderer.renderMode = ParticleSystemRenderMode.Mesh;
                    renderer.alignment = ParticleSystemRenderSpace.Velocity;
                    AssignEmitterMesh(renderer, spec, bp, owner);
                    renderer.pivot = Vector3.zero;
                    break;
                default:
                    throw new FxStudioBuildException($"Unsupported IsometricAlignMode '{spec.AlignMode}'.");
            }
        }

        private static void AssignEmitterMesh(
            ParticleSystemRenderer renderer,
            EmitterSpec spec,
            FxBlueprint bp,
            FxCompiledInstance owner) {
            if (!string.IsNullOrEmpty(spec.CustomMesh3DName)) {
                ShapeMeshHandle meshHandle = ResolveAndAcquireCustomMesh3D(
                    bp,
                    spec.CustomMesh3DName,
                    "Emitter",
                    spec.Name,
                    owner,
                    out _);
                renderer.mesh = meshHandle.Mesh;
            } else {
                Mesh particleMesh = BuildMesh3D(spec.ParticleMeshShape);
                owner.RegisterOwnedMesh(particleMesh);
                renderer.mesh = particleMesh;
            }
        }

        private static FxCompiledDecal BuildDecalObject(
            GroundDecalSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            if (!Enum.IsDefined(typeof(DecalShape), spec.Shape)) {
                throw new FxStudioBuildException($"Unsupported DecalShape '{spec.Shape}'.");
            }

            Texture2D customShapeTex = null;
            Vector4 tightUvBounds = new Vector4(0f, 0f, 1f, 1f);
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle customShapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "GroundDecal",
                    spec.Name,
                    owner,
                    out CustomShape2DSpec customShapeSpec);
                customShapeTex = customShapeHandle.Texture;
                if (customShapeHandle.IsValid && customShapeSpec != null &&
                    !customShapeSpec.IsFlipbook && !customShapeSpec.IsSeamlessTile && !customShapeSpec.IsRamp) {
                    tightUvBounds = FxShape2DRasterizer.ToShaderTightBoundsVector(customShapeHandle.Metrics.PaddedTightUvBounds);
                }
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "GroundDecal",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "GroundDecal",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"Decal_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            bool tilted = Mathf.Abs(spec.LocalRotationEuler.x) > 1e-3f || Mathf.Abs(spec.LocalRotationEuler.z) > 1e-3f;
            Vector3 socketOffset = parentMotionIndex < 0 ? owner.ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
            float baseY = spec.SnapToFloor && !tilted ? 0f : socketOffset.y;
            float yPos = baseY + spec.LocalOffset.y * scale + (tilted ? 0f : spec.ElevationBias);
            go.transform.localPosition = new Vector3(
                socketOffset.x + spec.LocalOffset.x * scale,
                yPos,
                socketOffset.z + spec.LocalOffset.z * scale);
            go.transform.localRotation = Quaternion.Euler(spec.LocalRotationEuler);

            var filter = go.AddComponent<MeshFilter>();
            bool isCircularDecal =
                spec.Shape == DecalShape.CircleRing ||
                spec.Shape == DecalShape.FilledDisc ||
                spec.Shape == DecalShape.Scorch;
            bool useSectorMesh = isCircularDecal && Mathf.Abs(spec.SweepAngleDegrees) < 359.9f;

            Mesh decalMesh = useSectorMesh
                ? BuildPlanarSectorMesh(spec.StartAngleDegrees, spec.SweepAngleDegrees, spec.ArcSegments)
                : (isCircularDecal ? BuildPlanarDiscMesh() : BuildPlanarQuadMesh());

            owner.RegisterOwnedMesh(decalMesh);
            filter.sharedMesh = decalMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return new FxCompiledDecal {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                TightUvBounds = tightUvBounds,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static FxCompiledSlash BuildSlashObject(
            SlashSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "SlashArc",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = handle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "SlashArc",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "SlashArc",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"Slash_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            Vector3 socketOffset = parentMotionIndex < 0 ? owner.ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
            go.transform.localPosition = socketOffset + new Vector3(
                spec.LocalOffset.x * scale,
                (spec.HeightOffset + spec.LocalOffset.y) * scale,
                spec.LocalOffset.z * scale);
            go.transform.localRotation = Quaternion.Euler(spec.TiltAngleDegrees, spec.YawDegrees, spec.RollDegrees);
            go.transform.localScale = Vector3.one * scale;

            var filter = go.AddComponent<MeshFilter>();
            Mesh arcMesh = BuildSlashArcMesh(spec);
            owner.RegisterOwnedMesh(arcMesh);
            filter.sharedMesh = arcMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return new FxCompiledSlash {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static FxCompiledTrail BuildTrailObject(
            TrailSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            if (!Enum.IsDefined(typeof(TrailMotionKind), spec.MotionKind)) {
                throw new FxStudioBuildException($"Unsupported TrailMotionKind '{spec.MotionKind}'.");
            }

            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "Trail",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = shapeHandle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "Trail",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "Trail",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"Trail_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            go.transform.localPosition = spec.LocalOffset * scale;

            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = mat;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.time = spec.TrailTime;
            tr.minVertexDistance = 0.05f;
            tr.emitting = false;
            tr.widthCurve = AnimationCurve.Linear(0f, spec.StartWidth * scale, 1f, spec.EndWidth * scale);

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = gradient;

            return new FxCompiledTrail {
                Spec = spec,
                Transform = go.transform,
                TrailRenderer = tr,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static FxCompiledRibbonTrail BuildRibbonTrailObject(
            RibbonTrailSpec spec,
            FxBlueprint bp,
            float scale,
            Transform headParent,
            Transform rootTransform,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "RibbonTrail",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = shapeHandle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "RibbonTrail",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "RibbonTrail",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var headGo = new GameObject($"RibbonHead_{spec.Name}");
            headGo.transform.SetParent(headParent, worldPositionStays: false);
            Vector3 socketOffset = parentMotionIndex < 0 ? owner.ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
            headGo.transform.localPosition = socketOffset + spec.LocalOffset * scale;
            headGo.transform.localRotation = Quaternion.identity;

            var meshGo = new GameObject($"Ribbon_{spec.Name}");
            meshGo.transform.SetParent(rootTransform, worldPositionStays: false);
            meshGo.transform.localPosition = Vector3.zero;
            meshGo.transform.localRotation = Quaternion.identity;
            meshGo.transform.localScale = Vector3.one;

            var buffer = new FxRibbonTrailBuffer(spec.MaxSamples, spec.GeometryMode);
            Mesh ribbonMesh = FxRibbonTrailGenerator.CreateInitializedMesh($"FxStudio_Ribbon_{spec.Name}", buffer);
            owner.RegisterOwnedMesh(ribbonMesh);

            var filter = meshGo.AddComponent<MeshFilter>();
            filter.sharedMesh = ribbonMesh;

            var renderer = meshGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;

            return new FxCompiledRibbonTrail {
                Spec = spec,
                HeadSamplerTransform = headGo.transform,
                MeshTransform = meshGo.transform,
                MeshFilter = filter,
                Renderer = renderer,
                Mesh = ribbonMesh,
                Buffer = buffer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static FxCompiledShield BuildShieldObject(
            ShieldSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex) {
            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "Shield",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = handle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "Shield",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "Shield",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"Shield_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            Vector3 socketOffset = parentMotionIndex < 0 ? owner.ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
            go.transform.localPosition = socketOffset + spec.LocalOffset * scale;

            var filter = go.AddComponent<MeshFilter>();
            Mesh sphereMesh = spec.UvWrapMode == UvWrapMode.TriplanarLocal
                ? BuildGeodesicSphereMesh(3)
                : BuildUvSphereMesh(16, 24);
            owner.RegisterOwnedMesh(sphereMesh);
            filter.sharedMesh = sphereMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return new FxCompiledShield {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static FxCompiledBeam BuildBeamObject(
            BeamSpec spec,
            FxBlueprint bp,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex,
            int beamOrderIndex) {
            if (!Enum.IsDefined(typeof(BeamGeometryMode), spec.GeometryMode)) {
                throw new FxStudioBuildException($"Unsupported BeamGeometryMode '{spec.GeometryMode}'.");
            }

            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "Beam",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = shapeHandle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "Beam",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "Beam",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            ResolveBeamEndpointReference(
                spec.StartEndpointRef,
                spec.StartAnchor,
                spec.Socket,
                spec.Name,
                owner,
                out bool hasAttachedStart,
                out int startMotionIndex,
                out FxTrackSocket startSocket);

            ResolveBeamEndpointReference(
                spec.EndEndpointRef,
                spec.EndAnchor,
                spec.Socket,
                spec.Name,
                owner,
                out bool hasAttachedEnd,
                out int endMotionIndex,
                out FxTrackSocket endSocket);

            var go = new GameObject($"Beam_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var buffer = new FxBeamBuffer(
                spec.GeometryMode,
                spec.Segments,
                spec.RadialSegments,
                spec.BranchCount,
                spec.BranchSegments);

            Mesh beamMesh = FxBeamMeshGenerator.CreateInitializedMesh($"FxStudio_Beam3D_{spec.Name}", buffer);
            owner.RegisterOwnedMesh(beamMesh);

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = beamMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return new FxCompiledBeam {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                Mesh = beamMesh,
                Buffer = buffer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                TrackSalt = FxRng.HashString(spec.Name) ^ (uint)((beamOrderIndex + 1) * 1597),
                ParentMotionIndex = parentMotionIndex,
                HasAttachedStart = hasAttachedStart,
                StartMotionIndex = startMotionIndex,
                StartSocket = startSocket,
                HasAttachedEnd = hasAttachedEnd,
                EndMotionIndex = endMotionIndex,
                EndSocket = endSocket
            };
        }

        private static void ResolveBeamEndpointReference(
            string endpointRef,
            BeamAnchorEndpoint legacyAnchor,
            FxTrackSocket defaultSocket,
            string beamName,
            FxCompiledInstance owner,
            out bool hasAttached,
            out int motionIndex,
            out FxTrackSocket socket) {
            if (!string.IsNullOrWhiteSpace(endpointRef)) {
                int mIdx = owner.FindMotionIndex(endpointRef);
                if (mIdx >= 0) {
                    hasAttached = true;
                    motionIndex = mIdx;
                    socket = FxTrackSocket.DefaultRoot;
                    return;
                }

                if (Enum.TryParse(endpointRef, ignoreCase: true, out FxTrackSocket parsedSocket) &&
                    Enum.IsDefined(typeof(FxTrackSocket), parsedSocket)) {
                    hasAttached = true;
                    motionIndex = -1;
                    socket = parsedSocket;
                    return;
                }

                throw new FxStudioBuildException(
                    $"Beam '{beamName}' AttachEndpoints references unknown MotionRig or FxTrackSocket '{endpointRef}' in FX '{owner.Blueprint.Meta.Id}'.");
            }

            if (legacyAnchor != BeamAnchorEndpoint.CustomLocal) {
                hasAttached = true;
                motionIndex = -1;
                socket = legacyAnchor switch {
                    BeamAnchorEndpoint.CasterCenter => FxTrackSocket.CasterCenter,
                    BeamAnchorEndpoint.CasterWeaponTip => FxTrackSocket.CasterWeaponTip,
                    BeamAnchorEndpoint.TargetFeet => FxTrackSocket.TargetFeet,
                    BeamAnchorEndpoint.TargetCenter => FxTrackSocket.TargetCenter,
                    _ => defaultSocket
                };
                return;
            }

            hasAttached = false;
            motionIndex = -1;
            socket = defaultSocket;
        }

        private static FxCompiledMesh3D BuildMesh3DObject(
            Mesh3DSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex,
            int parentMeshIndex) {
            bool hasCustomMesh = !string.IsNullOrEmpty(spec.CustomMesh3DName);
            if (spec.RequireCustomMesh3D && !hasCustomMesh) {
                throw new FxStudioBuildException(
                    $"Mesh3D '{spec.Name}' in FX '{bp.Meta.Id}' was added without a built-in Mesh3DShape and must call .CustomMesh3D(name).");
            }

            if (!hasCustomMesh && !Enum.IsDefined(typeof(Mesh3DShape), spec.Shape)) {
                throw new FxStudioBuildException($"Unsupported Mesh3DShape '{spec.Shape}'.");
            }

            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "Mesh3D",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = shapeHandle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "Mesh3D",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material mat = ResolveTrackSharedMaterial(
                bp,
                "Mesh3D",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            var go = new GameObject($"Mesh3D_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            if (parentMeshIndex >= 0) {
                go.transform.localPosition = spec.LocalOffset;
            } else {
                Vector3 socketOffset = parentMotionIndex < 0 ? owner.ResolveSocketLocalPosition(spec.Socket) : Vector3.zero;
                go.transform.localPosition = socketOffset + spec.LocalOffset * scale;
            }

            go.transform.localRotation = Quaternion.Euler(spec.LocalRotationEuler);

            var filter = go.AddComponent<MeshFilter>();
            bool hasPaintedRegions = false;
            if (hasCustomMesh) {
                ShapeMeshHandle meshHandle = ResolveAndAcquireCustomMesh3D(
                    bp,
                    spec.CustomMesh3DName,
                    "Mesh3D",
                    spec.Name,
                    owner,
                    out CustomMesh3DSpec meshSpec);
                filter.sharedMesh = meshHandle.Mesh;
                hasPaintedRegions = HasPaintedRegions(meshSpec);
            } else {
                Mesh mesh = BuildMesh3D(spec.Shape, spec.ConeTopRatio, spec.TorusTubeRatio);
                mesh.name = $"FxStudio_Mesh3D_{spec.Name}_{spec.Shape}";
                owner.RegisterOwnedMesh(mesh);
                filter.sharedMesh = mesh;
            }

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = spec.ShadowCasting;
            renderer.receiveShadows = spec.ReceiveShadows;

            return new FxCompiledMesh3D {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                HasPaintedRegions = hasPaintedRegions,
                ParentMotionIndex = parentMotionIndex,
                ParentMeshIndex = parentMeshIndex
            };
        }

        private static FxCompiledLight BuildLightObject(
            LightSpec spec,
            float scale,
            Transform parent,
            int parentMotionIndex) {
            var go = new GameObject($"Light_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            go.transform.localPosition = spec.LocalOffset * scale;

            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = spec.ShadowType;
            light.shadowStrength = Mathf.Clamp01(spec.ShadowStrength);
            light.shadowBias = spec.ShadowBias;
            light.shadowNormalBias = spec.ShadowNormalBias;
            light.range = spec.Range * scale;
            light.intensity = spec.PeakIntensity;

            return new FxCompiledLight {
                Spec = spec,
                Light = light,
                ParentMotionIndex = parentMotionIndex
            };
        }
    }
}
