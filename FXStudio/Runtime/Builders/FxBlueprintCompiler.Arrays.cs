using System;
using FxStudio.Core;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public static partial class FxBlueprintCompiler {
        private static FxCompiledMeshArray BuildMeshArrayObject(
            TrackArraySpec spec,
            FxBlueprint bp,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex,
            int arrayOrderIndex,
            bool isPreview) {
            bool hasVariants = spec.CustomMesh3DVariants != null && spec.CustomMesh3DVariants.Length > 0;
            bool hasCustomMesh = hasVariants || !string.IsNullOrEmpty(spec.CustomMesh3DName);
            if (spec.RequireCustomMesh3D && !hasCustomMesh && !spec.UsePlanarQuad && !spec.UseVerticalQuad) {
                throw new FxStudioBuildException(
                    $"MeshArray '{spec.Name}' in FX '{bp.Meta.Id}' was added without a built-in shape and must call .CustomMesh3D(name), .CustomMeshes3D(...), .Shape(...), .PlanarQuad(), or .VerticalQuad().",
                    spec.Name,
                    "MeshArray",
                    "Build");
            }

            if (!hasCustomMesh && !spec.UsePlanarQuad && !spec.UseVerticalQuad && !Enum.IsDefined(typeof(Mesh3DShape), spec.Shape)) {
                throw new FxStudioBuildException(
                    $"Unsupported Mesh3DShape '{spec.Shape}' in MeshArray '{spec.Name}'.",
                    spec.Name,
                    "MeshArray",
                    "Build");
            }

            if (string.IsNullOrWhiteSpace(spec.CustomShaderName)) {
                throw new FxStudioBuildException(
                    $"MeshArray '{spec.Name}' in FX '{bp.Meta.Id}' must specify .CustomShader(shaderName, blendMode).",
                    spec.Name,
                    "MeshArray",
                    "Build");
            }

            if (spec.HasItemRibbonTrail) {
                if (spec.HasItemRibbonExplicitColor) {
                    FxValidate.Finite(spec.ItemRibbonExplicitColor, nameof(spec.ItemRibbonExplicitColor), spec.Name, "MeshArray.ItemRibbon");
                    FxValidate.NonNegative(spec.ItemRibbonExplicitHdrMultiplier, nameof(spec.ItemRibbonExplicitHdrMultiplier), spec.Name, "MeshArray.ItemRibbon");
                } else if (!bp.HasPalette) {
                    throw new FxStudioBuildException(
                        $"MeshArray '{spec.Name}' in FX '{bp.Meta.Id}' uses AttachItemRibbonTrail with PaletteColorRole '{spec.ItemRibbonColorRole}' without an explicit ribbon Color, but no FxPalette was supplied.",
                        spec.Name,
                        "MeshArray",
                        "Build.ItemRibbon");
                }
            }

            uint resolvedTrackSalt = ResolveMeshArrayTrackSalt(spec, bp, arrayOrderIndex);

            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "MeshArray",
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
                    "MeshArray",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Mesh sharedMesh;
            Mesh[] variantMeshes = null;
            Bounds[] variantLocalBounds = null;
            bool hasPaintedRegions = false;
            if (hasVariants) {
                int variantCount = spec.CustomMesh3DVariants.Length;
                variantMeshes = new Mesh[variantCount];
                variantLocalBounds = new Bounds[variantCount];
                for (int v = 0; v < variantCount; v++) {
                    ShapeMeshHandle meshHandle = ResolveAndAcquireCustomMesh3D(
                        bp,
                        spec.CustomMesh3DVariants[v],
                        "MeshArray",
                        spec.Name,
                        owner,
                        out CustomMesh3DSpec meshSpec);
                    variantMeshes[v] = meshHandle.Mesh;
                    variantLocalBounds[v] = meshHandle.Mesh.bounds;
                    if (HasPaintedRegions(meshSpec)) {
                        hasPaintedRegions = true;
                    }

                    if (v == 0 && !spec.HasExplicitSourceMeshAxis && meshSpec != null && meshSpec.HasExplicitAxis) {
                        spec.SourceMeshAxis = meshSpec.PrimaryAxis;
                    }
                }

                sharedMesh = variantMeshes[0];
            } else if (hasCustomMesh) {
                ShapeMeshHandle meshHandle = ResolveAndAcquireCustomMesh3D(
                    bp,
                    spec.CustomMesh3DName,
                    "MeshArray",
                    spec.Name,
                    owner,
                    out CustomMesh3DSpec meshSpec);
                sharedMesh = meshHandle.Mesh;
                hasPaintedRegions = HasPaintedRegions(meshSpec);
                if (!spec.HasExplicitSourceMeshAxis && meshSpec != null && meshSpec.HasExplicitAxis) {
                    spec.SourceMeshAxis = meshSpec.PrimaryAxis;
                }
            } else if (spec.UseVerticalQuad) {
                sharedMesh = BuildVerticalQuadMesh($"FxStudio_MeshArrayVerticalQuad_{spec.Name}");
                owner.RegisterOwnedMesh(sharedMesh);
            } else if (spec.UsePlanarQuad) {
                sharedMesh = BuildPlanarQuadMesh();
                sharedMesh.name = $"FxStudio_MeshArrayQuad_{spec.Name}";
                owner.RegisterOwnedMesh(sharedMesh);
            } else {
                sharedMesh = BuildMesh3D(spec.Shape, spec.ConeTopRatio, spec.TorusTubeRatio);
                sharedMesh.name = $"FxStudio_MeshArray_{spec.Name}_{spec.Shape}";
                owner.RegisterOwnedMesh(sharedMesh);
            }

            string matName = $"FxStudio_ArrayMat_{bp.Meta.Id}_{spec.Name}_{arrayOrderIndex}";
            string resolvedCustomShaderKey = CustomShaderRegistry.ResolveShaderKey(
                bp.OwnerDefinitionTypeName,
                spec.CustomShaderName);
            Material instancedMat = CustomShaderRegistry.CreateInstancedMaterial(
                resolvedCustomShaderKey,
                spec.CustomShaderBlendMode,
                matName);
            owner.RegisterOwnedMaterial(instancedMat);

            int count = Mathf.Clamp(spec.Count, 1, TrackArraySpec.MaxInstanceCount);
            Transform container = null;
            MeshRenderer[] previewRenderers = null;
            Transform[] previewTransforms = null;
            MaterialPropertyBlock[] previewMpbs = null;

            Mesh capMesh = null;
            Material capMat = null;
            MeshRenderer[] capPreviewRenderers = null;
            Transform[] capPreviewTransforms = null;
            MaterialPropertyBlock[] capPreviewMpbs = null;
            Matrix4x4[] capLocalMatrices = null;
            Matrix4x4[] capRenderMatrices = null;
            Vector4[] capActiveColors = null;
            Vector4[] capActiveData = null;
            MaterialPropertyBlock capArrayMpb = null;

            if (spec.HasPeakHoldCap) {
                capMesh = BuildUnitCubeMesh();
                capMesh.name = $"FxStudio_MeshArrayPeakCap_{spec.Name}";
                owner.RegisterOwnedMesh(capMesh);

                string capShaderName = !string.IsNullOrWhiteSpace(spec.PeakHoldCapCustomShaderName)
                    ? spec.PeakHoldCapCustomShaderName
                    : spec.CustomShaderName;
                BlendModeKind capBlend = !string.IsNullOrWhiteSpace(spec.PeakHoldCapCustomShaderName)
                    ? spec.PeakHoldCapCustomBlendMode
                    : spec.CustomShaderBlendMode;
                string resolvedCapKey = CustomShaderRegistry.ResolveShaderKey(
                    bp.OwnerDefinitionTypeName,
                    capShaderName);
                capMat = CustomShaderRegistry.CreateInstancedMaterial(
                    resolvedCapKey,
                    capBlend,
                    $"FxStudio_ArrayCapMat_{bp.Meta.Id}_{spec.Name}_{arrayOrderIndex}");
                owner.RegisterOwnedMaterial(capMat);

                capLocalMatrices = new Matrix4x4[count];
                capRenderMatrices = new Matrix4x4[count];
                capActiveColors = new Vector4[count];
                capActiveData = new Vector4[count];
                capArrayMpb = new MaterialPropertyBlock();
            }

            FxArrayRibbonBatchBuffer ribbonBuffer = null;
            Transform ribbonTransform = null;
            MeshFilter ribbonMeshFilter = null;
            MeshRenderer ribbonRenderer = null;
            Mesh ribbonMesh = null;
            MaterialPropertyBlock ribbonMpb = null;
            string resolvedRibbonCustomShaderKey = string.Empty;

            if (spec.HasItemRibbonTrail) {
                ribbonBuffer = new FxArrayRibbonBatchBuffer(count, spec.ItemRibbonGeometryMode, spec.ItemRibbonSamplesPerItem);
                ribbonMesh = FxArrayRibbonBatchBuffer.CreateInitializedMesh(
                    $"FxStudio_MeshArrayRibbon_{spec.Name}",
                    ribbonBuffer);
                owner.RegisterOwnedMesh(ribbonMesh);

                var ribbonGo = new GameObject($"MeshArrayRibbon_{spec.Name}");
                ribbonGo.transform.SetParent(parent, worldPositionStays: false);
                ribbonGo.transform.localPosition = Vector3.zero;
                ribbonGo.transform.localRotation = Quaternion.identity;
                ribbonGo.transform.localScale = Vector3.one;

                ribbonTransform = ribbonGo.transform;
                ribbonMeshFilter = ribbonGo.AddComponent<MeshFilter>();
                ribbonMeshFilter.sharedMesh = ribbonMesh;

                ribbonRenderer = ribbonGo.AddComponent<MeshRenderer>();
                ribbonRenderer.sharedMaterial = ResolveTrackSharedMaterial(
                    bp,
                    "MeshArrayItemRibbon",
                    spec.Name,
                    spec.ItemRibbonCustomShaderName,
                    spec.ItemRibbonCustomBlendMode,
                    out resolvedRibbonCustomShaderKey);
                ribbonRenderer.shadowCastingMode = ShadowCastingMode.Off;
                ribbonRenderer.receiveShadows = false;
                ribbonRenderer.enabled = false;

                ribbonMpb = new MaterialPropertyBlock();
            }

            string resolvedShockCustomShaderKey = string.Empty;
            Mesh impactShockMesh = null;
            Material impactShockMat = null;
            Transform[] impactShockPreviewTransforms = null;
            MeshRenderer[] impactShockPreviewRenderers = null;
            MaterialPropertyBlock[] impactShockPreviewMpbs = null;
            Matrix4x4[] impactShockLocalMatrices = null;
            Matrix4x4[] impactShockRenderMatrices = null;
            Vector4[] impactShockActiveColors = null;
            Vector4[] impactShockActiveData = null;
            MaterialPropertyBlock impactShockMpb = null;
            ParticleSystem impactSparkSystem = null;
            ParticleSystemRenderer impactSparkRenderer = null;
            Light[] impactLightPool = null;

            ArrayItemImpactSpec impactSpec = spec.ItemImpact;
            if (impactSpec != null && impactSpec.Enabled) {
                if (impactSpec.SpawnShockwave) {
                    if (string.IsNullOrWhiteSpace(impactSpec.ShockwaveCustomShaderName)) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{spec.Name}' OnItemImpact.SpawnShockwaveRing in FX '{bp.Meta.Id}' must specify customShader.",
                            spec.Name,
                            "MeshArray",
                            "Build.ImpactShockwave");
                    }

                    if (impactSpec.HasShockwaveExplicitColor) {
                        FxValidate.Finite(impactSpec.ShockwaveExplicitColor, nameof(impactSpec.ShockwaveExplicitColor), spec.Name, "MeshArray.ImpactShockwave");
                        FxValidate.NonNegative(impactSpec.ShockwaveExplicitHdrMultiplier, nameof(impactSpec.ShockwaveExplicitHdrMultiplier), spec.Name, "MeshArray.ImpactShockwave");
                    } else if (!bp.HasPalette) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{spec.Name}' OnItemImpact.SpawnShockwaveRing in FX '{bp.Meta.Id}' uses PaletteColorRole '{impactSpec.ShockwaveColorRole}' without an explicit shockwave Color, but no FxPalette was supplied.",
                            spec.Name,
                            "MeshArray",
                            "Build.ImpactShockwave");
                    }

                    impactShockMesh = BuildPlanarDiscMesh();
                    impactShockMesh.name = $"FxStudio_ArrayImpactShock_{spec.Name}";
                    owner.RegisterOwnedMesh(impactShockMesh);

                    string shockMatName = $"FxStudio_ArrayImpactShockMat_{bp.Meta.Id}_{spec.Name}_{arrayOrderIndex}";
                    resolvedShockCustomShaderKey = CustomShaderRegistry.ResolveShaderKey(
                        bp.OwnerDefinitionTypeName,
                        impactSpec.ShockwaveCustomShaderName);
                    impactShockMat = CustomShaderRegistry.CreateInstancedMaterial(
                        resolvedShockCustomShaderKey,
                        impactSpec.ShockwaveCustomBlendMode,
                        shockMatName);

                    owner.RegisterOwnedMaterial(impactShockMat);

                    if (impactSpec.HasShockwaveExplicitColor) {
                        float baseHdr = bp.HasPalette ? bp.Palette.HdrIntensity : 1f;
                        if (impactShockMat.HasProperty(ShaderRecipeRegistry.PropMidColor)) {
                            impactShockMat.SetColor(ShaderRecipeRegistry.PropMidColor, impactSpec.ShockwaveExplicitColor);
                        }

                        if (impactShockMat.HasProperty(ShaderRecipeRegistry.PropGroundTint)) {
                            impactShockMat.SetColor(ShaderRecipeRegistry.PropGroundTint, impactSpec.ShockwaveExplicitColor);
                        }

                        if (impactShockMat.HasProperty(ShaderRecipeRegistry.PropHdrIntensity)) {
                            impactShockMat.SetFloat(
                                ShaderRecipeRegistry.PropHdrIntensity,
                                baseHdr * impactSpec.ShockwaveExplicitHdrMultiplier);
                        }
                    }

                    impactShockLocalMatrices = new Matrix4x4[count];
                    impactShockRenderMatrices = new Matrix4x4[count];
                    impactShockActiveColors = new Vector4[count];
                    impactShockActiveData = new Vector4[count];
                    impactShockMpb = new MaterialPropertyBlock();
                }

                if (impactSpec.SpawnSparks) {
                    if (string.IsNullOrWhiteSpace(impactSpec.SparkCustomShaderName)) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{spec.Name}' OnItemImpact.SpawnImpactSparks in FX '{bp.Meta.Id}' must specify customShader.",
                            spec.Name,
                            "MeshArray",
                            "Build.ImpactSparks");
                    }

                    if (impactSpec.HasSparkExplicitColor) {
                        FxValidate.Finite(impactSpec.SparkExplicitColor, nameof(impactSpec.SparkExplicitColor), spec.Name, "MeshArray.ImpactSparks");
                        FxValidate.NonNegative(impactSpec.SparkExplicitHdrMultiplier, nameof(impactSpec.SparkExplicitHdrMultiplier), spec.Name, "MeshArray.ImpactSparks");
                    } else if (!bp.HasPalette) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{spec.Name}' OnItemImpact.SpawnImpactSparks in FX '{bp.Meta.Id}' uses PaletteColorRole '{impactSpec.SparkColorRole}' without an explicit spark Color, but no FxPalette was supplied.",
                            spec.Name,
                            "MeshArray",
                            "Build.ImpactSparks");
                    }

                    var sparkGo = new GameObject($"MeshArrayImpactSparks_{spec.Name}");
                    sparkGo.transform.SetParent(parent, worldPositionStays: false);
                    sparkGo.transform.localPosition = Vector3.zero;
                    sparkGo.transform.localRotation = Quaternion.identity;
                    sparkGo.transform.localScale = Vector3.one;

                    impactSparkSystem = sparkGo.AddComponent<ParticleSystem>();
                    impactSparkSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    impactSparkSystem.useAutoRandomSeed = false;
                    impactSparkSystem.randomSeed = 1u;

                    ParticleSystem.MainModule sMain = impactSparkSystem.main;
                    sMain.playOnAwake = false;
                    sMain.loop = false;
                    sMain.duration = Mathf.Max(0.25f, bp.Meta.Duration + impactSpec.SparkLifetimeMax);
                    sMain.startLifetime = new ParticleSystem.MinMaxCurve(impactSpec.SparkLifetimeMin, impactSpec.SparkLifetimeMax);
                    sMain.startSpeed = new ParticleSystem.MinMaxCurve(impactSpec.SparkSpeedMin * bp.Scale, impactSpec.SparkSpeedMax * bp.Scale);
                    sMain.startSize = new ParticleSystem.MinMaxCurve(impactSpec.SparkSizeMin * bp.Scale, impactSpec.SparkSizeMax * bp.Scale);
                    sMain.gravityModifier = impactSpec.SparkGravity;
                    sMain.simulationSpace = ParticleSystemSimulationSpace.Local;
                    sMain.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    sMain.maxParticles = Mathf.Clamp(count * impactSpec.SparksPerImpact, 64, 4096);

                    ParticleSystem.EmissionModule sEmit = impactSparkSystem.emission;
                    sEmit.enabled = false;

                    ParticleSystem.SizeOverLifetimeModule sSize = impactSparkSystem.sizeOverLifetime;
                    sSize.enabled = true;
                    sSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));

                    ParticleSystem.ColorOverLifetimeModule sColor = impactSparkSystem.colorOverLifetime;
                    sColor.enabled = true;
                    var fadeGrad = new Gradient();
                    fadeGrad.SetKeys(
                        new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                        new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.45f), new GradientAlphaKey(0f, 1f) });
                    sColor.color = fadeGrad;

                    if (impactSpec.SparkDrag > 0f) {
                        ParticleSystem.LimitVelocityOverLifetimeModule sDrag = impactSparkSystem.limitVelocityOverLifetime;
                        sDrag.enabled = true;
                        sDrag.drag = impactSpec.SparkDrag;
                        sDrag.multiplyDragByParticleSize = false;
                        sDrag.multiplyDragByParticleVelocity = true;
                    }

                    if (impactSpec.SparkFloorBounce && owner.FloorCollisionPlane != null) {
                        ParticleSystem.CollisionModule sCol = impactSparkSystem.collision;
                        sCol.enabled = true;
                        sCol.type = ParticleSystemCollisionType.Planes;
                        sCol.SetPlane(0, owner.FloorCollisionPlane);
                        sCol.bounce = impactSpec.SparkBounceFactor;
                        sCol.dampen = impactSpec.SparkDampenFactor;
                        sCol.radiusScale = 0.02f;
                        sCol.enableDynamicColliders = false;
                        sCol.colliderForce = 0f;
                    }

                    string resolvedSparkShaderKey = CustomShaderRegistry.ResolveShaderKey(
                        bp.OwnerDefinitionTypeName,
                        impactSpec.SparkCustomShaderName);
                    impactSparkRenderer = sparkGo.GetComponent<ParticleSystemRenderer>();
                    impactSparkRenderer.sharedMaterial = CustomShaderRegistry.GetSharedMaterial(
                        resolvedSparkShaderKey,
                        impactSpec.SparkCustomBlendMode);
                    impactSparkRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    impactSparkRenderer.receiveShadows = false;
                    impactSparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
                    impactSparkRenderer.velocityScale = 0.08f;
                    impactSparkRenderer.lengthScale = 2.4f;
                    impactSparkRenderer.SetActiveVertexStreams(s_customShaderParticleStreams);
                }

                if (impactSpec.PulseLight) {
                    if (impactSpec.HasLightExplicitColor) {
                        FxValidate.Finite(impactSpec.LightExplicitColor, nameof(impactSpec.LightExplicitColor), spec.Name, "MeshArray.ImpactLight");
                    } else if (!bp.HasPalette) {
                        throw new FxStudioBuildException(
                            $"MeshArray '{spec.Name}' OnItemImpact.PulseLocalLight in FX '{bp.Meta.Id}' uses PaletteColorRole '{impactSpec.LightColorRole}' without an explicit light Color, but no FxPalette was supplied.",
                            spec.Name,
                            "MeshArray",
                            "Build.ImpactLight");
                    }

                    const int ImpactLightPoolSize = 4;
                    impactLightPool = new Light[ImpactLightPoolSize];
                    Color initialLightColor = impactSpec.HasLightExplicitColor
                        ? impactSpec.LightExplicitColor
                        : (bp.HasPalette ? bp.Palette.GetRoleColor(impactSpec.LightColorRole) : Color.white);
                    for (int l = 0; l < ImpactLightPoolSize; l++) {
                        var lightGo = new GameObject($"MeshArrayImpactLight_{spec.Name}_{l}");
                        lightGo.transform.SetParent(parent, worldPositionStays: false);
                        var ptLight = lightGo.AddComponent<Light>();
                        ptLight.type = LightType.Point;
                        ptLight.color = initialLightColor;
                        ptLight.shadows = LightShadows.None;
                        ptLight.enabled = false;
                        impactLightPool[l] = ptLight;
                    }
                }
            }

            bool hasSweepCurves = spec.SweepProgressCurve != null || spec.TailProgressCurve != null;
            bool usePreviewInstancing = isPreview && !hasSweepCurves;

            if (isPreview && !usePreviewInstancing) {
                var containerGo = new GameObject($"MeshArray_{spec.Name}");
                container = containerGo.transform;
                container.SetParent(parent, worldPositionStays: false);
                container.localPosition = Vector3.zero;
                container.localRotation = Quaternion.identity;
                container.localScale = Vector3.one;

                previewRenderers = new MeshRenderer[count];
                previewTransforms = new Transform[count];
                previewMpbs = new MaterialPropertyBlock[count];
                string prefix = (spec.UsePlanarQuad || spec.UseVerticalQuad) ? "Decal_" : "MeshArrayItem_";

                for (int i = 0; i < count; i++) {
                    var elemGo = new GameObject($"{prefix}{spec.Name}_{i}");
                    elemGo.transform.SetParent(container, worldPositionStays: false);

                    Mesh itemMesh = sharedMesh;
                    if (variantMeshes != null && variantMeshes.Length > 1) {
                        int vIdx = FxCompiledInstance.GetItemVariantIndex(in spec, i, variantMeshes.Length, 1u, resolvedTrackSalt);
                        itemMesh = variantMeshes[vIdx];
                    }

                    var filter = elemGo.AddComponent<MeshFilter>();
                    filter.sharedMesh = itemMesh;

                    var renderer = elemGo.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = instancedMat;
                    renderer.shadowCastingMode = spec.ShadowCasting;
                    renderer.receiveShadows = spec.ReceiveShadows;
                    renderer.enabled = false;

                    previewTransforms[i] = elemGo.transform;
                    previewRenderers[i] = renderer;
                    previewMpbs[i] = new MaterialPropertyBlock();
                }

                if (spec.HasPeakHoldCap) {
                    capPreviewRenderers = new MeshRenderer[count];
                    capPreviewTransforms = new Transform[count];
                    capPreviewMpbs = new MaterialPropertyBlock[count];

                    for (int i = 0; i < count; i++) {
                        var capGo = new GameObject($"MeshArrayPeakCap_{spec.Name}_{i}");
                        capGo.transform.SetParent(container, worldPositionStays: false);

                        var capFilter = capGo.AddComponent<MeshFilter>();
                        capFilter.sharedMesh = capMesh;

                        var capRenderer = capGo.AddComponent<MeshRenderer>();
                        capRenderer.sharedMaterial = capMat;
                        capRenderer.shadowCastingMode = ShadowCastingMode.Off;
                        capRenderer.receiveShadows = false;
                        capRenderer.enabled = false;

                        capPreviewTransforms[i] = capGo.transform;
                        capPreviewRenderers[i] = capRenderer;
                        capPreviewMpbs[i] = new MaterialPropertyBlock();
                    }
                }

                if (impactSpec != null && impactSpec.Enabled && impactSpec.SpawnShockwave && impactShockMesh != null) {
                    impactShockPreviewTransforms = new Transform[count];
                    impactShockPreviewRenderers = new MeshRenderer[count];
                    impactShockPreviewMpbs = new MaterialPropertyBlock[count];

                    for (int i = 0; i < count; i++) {
                        var shockGo = new GameObject($"MeshArrayImpactShock_{spec.Name}_{i}");
                        shockGo.transform.SetParent(container, worldPositionStays: false);

                        var shockFilter = shockGo.AddComponent<MeshFilter>();
                        shockFilter.sharedMesh = impactShockMesh;

                        var shockRend = shockGo.AddComponent<MeshRenderer>();
                        shockRend.sharedMaterial = impactShockMat;
                        shockRend.shadowCastingMode = ShadowCastingMode.Off;
                        shockRend.receiveShadows = false;
                        shockRend.enabled = false;

                        impactShockPreviewTransforms[i] = shockGo.transform;
                        impactShockPreviewRenderers[i] = shockRend;
                        impactShockPreviewMpbs[i] = new MaterialPropertyBlock();
                    }
                }
            }

            Matrix4x4[][] variantMatrices = null;
            Vector4[][] variantColors = null;
            Vector4[][] variantData = null;
            int[] variantActiveCounts = null;
            MaterialPropertyBlock[] variantMpbs = null;
            if (variantMeshes != null && variantMeshes.Length > 1) {
                int vCount = variantMeshes.Length;
                variantMatrices = new Matrix4x4[vCount][];
                variantColors = new Vector4[vCount][];
                variantData = new Vector4[vCount][];
                variantActiveCounts = new int[vCount];
                variantMpbs = new MaterialPropertyBlock[vCount];
                for (int v = 0; v < vCount; v++) {
                    variantMatrices[v] = new Matrix4x4[count];
                    variantColors[v] = new Vector4[count];
                    variantData[v] = new Vector4[count];
                    variantMpbs[v] = new MaterialPropertyBlock();
                }
            }

            return new FxCompiledMeshArray {
                Spec = spec,
                ParentTransform = parent,
                ContainerTransform = container,
                SharedMesh = sharedMesh,
                VariantMeshes = variantMeshes,
                VariantLocalBounds = variantLocalBounds,
                VariantMatrices = variantMatrices,
                VariantColors = variantColors,
                VariantData = variantData,
                VariantActiveCounts = variantActiveCounts,
                VariantMpbs = variantMpbs,
                ElementVariantIndices = variantMeshes != null && variantMeshes.Length > 1 ? new int[count] : null,
                InstancedMaterial = instancedMat,
                MainMatFlags = FxArrayMaterialPropertyFlags.FromMaterial(instancedMat),
                CapMatFlags = FxArrayMaterialPropertyFlags.FromMaterial(capMat),
                ImpactShockMatFlags = FxArrayMaterialPropertyFlags.FromMaterial(impactShockMat),
                UsePreviewInstancing = usePreviewInstancing,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                ResolvedItemRibbonCustomShaderKey = resolvedRibbonCustomShaderKey,
                ResolvedImpactShockwaveCustomShaderKey = resolvedShockCustomShaderKey,
                HasPaintedRegions = hasPaintedRegions,
                ParentMotionIndex = parentMotionIndex,
                TrackSalt = resolvedTrackSalt,
                PreviewTransforms = previewTransforms,
                PreviewRenderers = previewRenderers,
                PreviewMpbs = previewMpbs,
                LocalMatrices = new Matrix4x4[count],
                RenderMatrices = new Matrix4x4[count],
                ActiveColors = new Vector4[count],
                ActiveData = new Vector4[count],
                ElementActive = new bool[count],
                ElementLocalTimes = new float[count],
                ElementAlphas = new float[count],
                ArrayMpb = new MaterialPropertyBlock(),
                CapMesh = capMesh,
                CapInstancedMaterial = capMat,
                CapPreviewTransforms = capPreviewTransforms,
                CapPreviewRenderers = capPreviewRenderers,
                CapPreviewMpbs = capPreviewMpbs,
                CapLocalMatrices = capLocalMatrices,
                CapRenderMatrices = capRenderMatrices,
                CapActiveColors = capActiveColors,
                CapActiveData = capActiveData,
                CapArrayMpb = capArrayMpb,
                RibbonBuffer = ribbonBuffer,
                RibbonTransform = ribbonTransform,
                RibbonMeshFilter = ribbonMeshFilter,
                RibbonRenderer = ribbonRenderer,
                RibbonMesh = ribbonMesh,
                RibbonMpb = ribbonMpb,
                ImpactShockMesh = impactShockMesh,
                ImpactShockMaterial = impactShockMat,
                ImpactShockPreviewTransforms = impactShockPreviewTransforms,
                ImpactShockPreviewRenderers = impactShockPreviewRenderers,
                ImpactShockPreviewMpbs = impactShockPreviewMpbs,
                ImpactShockLocalMatrices = impactShockLocalMatrices,
                ImpactShockRenderMatrices = impactShockRenderMatrices,
                ImpactShockActiveColors = impactShockActiveColors,
                ImpactShockActiveData = impactShockActiveData,
                ImpactShockMpb = impactShockMpb,
                ImpactSparkSystem = impactSparkSystem,
                ImpactSparkRenderer = impactSparkRenderer,
                ImpactLightPool = impactLightPool
            };
        }

        private static uint ResolveMeshArrayTrackSalt(
            TrackArraySpec spec,
            FxBlueprint bp,
            int arrayOrderIndex) {
            if (string.IsNullOrWhiteSpace(spec.RngSeedSourceTrackName)) {
                return FxRng.HashString(spec.Name) ^ (uint)((arrayOrderIndex + 1) * 4099);
            }

            int currentIdx = arrayOrderIndex;
            TrackArraySpec currentSpec = spec;
            int maxHops = bp.MeshArrays.Count;

            for (int hop = 0; hop <= maxHops; hop++) {
                string targetName = currentSpec.RngSeedSourceTrackName;
                if (string.IsNullOrWhiteSpace(targetName)) {
                    return FxRng.HashString(currentSpec.Name) ^ (uint)((currentIdx + 1) * 4099);
                }

                int foundIdx = -1;
                for (int i = 0; i < bp.MeshArrays.Count; i++) {
                    if (string.Equals(bp.MeshArrays[i].Name, targetName, StringComparison.Ordinal)) {
                        foundIdx = i;
                        break;
                    }
                }

                if (foundIdx < 0) {
                    throw new FxStudioBuildException(
                        $"MeshArray '{currentSpec.Name}' in FX '{bp.Meta.Id}' references unknown track '{targetName}' in SyncRngSeedFrom/MatchBezierLaunchOrientation.",
                        currentSpec.Name,
                        "MeshArray",
                        "ResolveMeshArrayTrackSalt");
                }

                if (foundIdx == arrayOrderIndex) {
                    throw new FxStudioBuildException(
                        $"Circular SyncRngSeedFrom dependency detected involving MeshArray '{spec.Name}' in FX '{bp.Meta.Id}'.",
                        spec.Name,
                        "MeshArray",
                        "ResolveMeshArrayTrackSalt");
                }

                currentIdx = foundIdx;
                currentSpec = bp.MeshArrays[foundIdx];
            }

            throw new FxStudioBuildException(
                $"Circular SyncRngSeedFrom dependency detected involving MeshArray '{spec.Name}' in FX '{bp.Meta.Id}'.",
                spec.Name,
                "MeshArray",
                "ResolveMeshArrayTrackSalt");
        }
    }
}
