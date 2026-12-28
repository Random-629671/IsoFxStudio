using System;
using System.Collections.Generic;
using System.IO;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Runtime;
using FxStudio.Shaders;
using FxStudio.Shapes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FxStudio.Editor.Baker {
    public static partial class IsoFxPrefabBaker {
        private const int ScriptedBakeMaxSamples = 1200;
        private const float ScriptedBakeSampleRateHz = 60f;

        private struct ParentShellBakeParams {
            public Mesh MeshAsset;
            public UvWrapMode UvWrapMode;
            public Vector2 UvTiling;
            public Vector2 UvScrollSpeed;
            public float UvSwirlOrWarp;
            public float ShapeAccentStrength;
            public float Shape2AccentStrength;
            public Texture2D CustomShape2Texture;
            public float HdrMultiplier;
            public bool TwoSided;
            public float FresnelPower;
            public float ScrollSpeedU;
            public float ScrollSpeedV;
            public float NoiseScale;
            public float ErosionAmount;
            public float DepthFadeDistance;
            public float FlowStrength;
            public float FlowSpeed;
            public float DarkCoreContrast;
            public float SweepSoftness;
            public MeshRevealAxis RevealClipAxis;
            public bool HasCustomShader;
            public BlendModeKind CustomShaderBlendMode;
            public Vector4 CustomShaderParams;
            public string ResolvedCustomShaderKey;
            public bool? ZWriteOverride;
        }

        private static FxBakeResult ExecuteBakePipeline(IFxDefinition definition, FxBakeOptions options) {
            FxMeta meta = definition.Meta;
            string safeId = SanitizeAssetToken(meta.Id);
            string fxRootFolder = $"{options.OutputRootFolder.TrimEnd('/')}/{safeId}";
            string materialsFolder = $"{fxRootFolder}/Materials";
            string meshesFolder = $"{fxRootFolder}/Meshes";
            string texturesFolder = $"{fxRootFolder}/Textures";
            string prefabPath = $"{fxRootFolder}/{safeId}.prefab";
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            EnsureCanWriteAssetPath(prefabPath, options.OverwriteExisting, "Prefab", projectRoot);

            EnsureAssetFolderExists(options.OutputRootFolder.TrimEnd('/'));
            EnsureAssetFolderExists(fxRootFolder);
            EnsureAssetFolderExists(materialsFolder);
            EnsureAssetFolderExists(meshesFolder);

            FxPalette? palette = options.PaletteOverride ?? definition.DefaultPalette;
            uint seed = options.Seed == 0u ? 1234u : options.Seed;
            var context = new FxContext(seed, palette, options.Scale, isPreview: false);

            var result = new FxBakeResult {
                Success = false,
                FxId = meta.Id,
                PrefabAssetPath = prefabPath
            };

            Scene previewScene = EditorSceneManager.NewPreviewScene();
            if (!previewScene.IsValid()) {
                throw new FxStudioBuildException("Failed to create PreviewScene for IsoFxPrefabBaker.");
            }

            FxCompiledInstance compiled = null;
            try {
                compiled = FxBlueprintCompiler.Compile(definition, context, parent: null);
                SceneManager.MoveGameObjectToScene(compiled.RootObject, previewScene);

                CollectBakeCompatibilityWarnings(
                    definition,
                    compiled.Blueprint,
                    result.Warnings,
                    out result.BakeCompatible);

                for (int w = 0; w < result.Warnings.Count; w++) {
                    Debug.LogWarning($"[FxStudio.Baker] ({meta.Id}) {result.Warnings[w]}");
                }

                Dictionary<string, Texture2D> bakedShapeTextures = BakeCustomShapeTextures(
                    compiled,
                    safeId,
                    texturesFolder,
                    options.OverwriteExisting,
                    result);

                var animator = compiled.RootObject.AddComponent<IsoFxBakedAnimator>();
                animator.ConfigureMetadata(
                    meta.Id,
                    meta.Duration,
                    meta.IsLooping,
                    options.Scale,
                    palette,
                    compiled.EffectiveTotalDuration,
                    meta.AnchorMode);

                BakeMotions(compiled, animator);
                BakeEmitters(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                BakeDecals(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                BakeSlashes(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                BakeTrails(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, options.OverwriteExisting, result);
                List<Mesh> ribbonMeshAssets = BakeRibbonTrails(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                List<Mesh> shieldMeshAssets = BakeShields(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                List<Mesh> beamMeshAssets = BakeBeams(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                List<Mesh> mesh3DAssets = BakeMeshes3D(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                List<Mesh> arrayRibbonMeshAssets = BakeMeshArrays(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                List<Mesh> boundMeshAssets = BakeBoundMeshShells(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                BakeGpuFields(compiled, animator, bakedShapeTextures, in palette, safeId, materialsFolder, meshesFolder, options.OverwriteExisting, result);
                BakeOuterShells(compiled, animator, bakedShapeTextures, shieldMeshAssets, mesh3DAssets, boundMeshAssets, in palette, safeId, materialsFolder, options.OverwriteExisting, result);
                BakeLights(compiled, animator);
                BakeActCues(compiled, animator);
                BakeEventCues(compiled, animator);
                BakeAudioCues(compiled, animator);
                BakeActorStatusTints(compiled, animator);
                animator.ConfigureChannelsAndBloom(
                    compiled.Blueprint.ChannelCurves,
                    compiled.Blueprint.ChargeDecay,
                    compiled.Blueprint.BloomTracks,
                    compiled.Blueprint.ChargeBloomIntensityBoost,
                    compiled.Blueprint.ChargeBloomThresholdDrop);
                animator.ConfigureUniformBindings(compiled.Blueprint.UniformBindings);
                BakeScriptedUniformsAndBloom(compiled, animator, result);

                animator.EvaluateNonParticleTracks(0f);
                animator.RestoreBakedStaticMeshesAndCleanRuntimeState(beamMeshAssets, ribbonMeshAssets, arrayRibbonMeshAssets);

                EnsureCanWriteAssetPath(prefabPath, options.OverwriteExisting, "Prefab", projectRoot);
                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(compiled.RootObject, prefabPath, out bool savedOk);
                if (!savedOk || savedPrefab == null) {
                    throw new FxStudioBuildException($"Failed to save baked prefab at '{prefabPath}'.");
                }

                AssetDatabase.SaveAssets();
                result.Success = true;
                return result;
            } finally {
                if (compiled != null) {
                    compiled.Dispose();
                }

                if (previewScene.IsValid()) {
                    EditorSceneManager.ClosePreviewScene(previewScene);
                }
            }
        }

        private static Dictionary<string, Texture2D> BakeCustomShapeTextures(
            FxCompiledInstance compiled,
            string fxToken,
            string texturesFolder,
            bool overwrite,
            FxBakeResult result) {
            var shapes = compiled.Blueprint.CustomShapes2D;
            var map = new Dictionary<string, Texture2D>(shapes.Count, StringComparer.Ordinal);
            if (shapes.Count == 0) {
                return map;
            }

            EnsureAssetFolderExists(texturesFolder);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            for (int i = 0; i < shapes.Count; i++) {
                CustomShape2DSpec spec = shapes[i];
                string shapeToken = SanitizeAssetToken(spec.Name);
                string texAssetPath = $"{texturesFolder}/{fxToken}_shape_{i}_{shapeToken}.png";
                string fullDiskPath = Path.Combine(projectRoot, texAssetPath);

                EnsureCanWriteAssetPath(texAssetPath, overwrite, "CustomShape2D Texture", projectRoot);

                ShapeTextureHandle handle = default;
                byte[] pngBytes;
                try {
                    handle = FxShapeCache.Acquire2D(spec);
                    pngBytes = handle.Texture.EncodeToPNG();
                } finally {
                    if (handle.IsValid) {
                        FxShapeCache.Release2D(handle.ContentHash);
                    }
                }

                if (pngBytes == null || pngBytes.Length == 0) {
                    throw new FxStudioBuildException(
                        $"Failed to encode PNG bytes for CustomShape2D '{spec.Name}' in FX '{compiled.Blueprint.Meta.Id}'.");
                }

                string diskDir = Path.GetDirectoryName(fullDiskPath);
                if (!string.IsNullOrEmpty(diskDir)) {
                    Directory.CreateDirectory(diskDir);
                }

                File.WriteAllBytes(fullDiskPath, pngBytes);
                AssetDatabase.ImportAsset(
                    texAssetPath,
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

                var importer = AssetImporter.GetAtPath(texAssetPath) as TextureImporter;
                if (importer == null) {
                    throw new FxStudioBuildException(
                        $"Failed to resolve TextureImporter for baked shape texture '{texAssetPath}'.");
                }

                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = !spec.IsRamp;
                importer.wrapMode = spec.IsSeamlessTile ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                bool useMips = !spec.IsFlipbook && !spec.IsRamp;
                importer.filterMode = useMips ? FilterMode.Trilinear : FilterMode.Bilinear;
                importer.mipmapEnabled = useMips;
                importer.anisoLevel = useMips ? 8 : 1;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.isReadable = false;
                importer.SaveAndReimport();

                Texture2D importedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texAssetPath);
                if (importedTex == null) {
                    throw new FxStudioBuildException(
                        $"Failed to load baked Texture2D asset at '{texAssetPath}'.");
                }

                map[spec.Name] = importedTex;
                result.TextureAssetPaths.Add(texAssetPath);
            }

            return map;
        }

        private static Texture2D ResolveBakedShapeTexture(
            string shapeName,
            Dictionary<string, Texture2D> bakedTextures,
            string ownerKind,
            string ownerName) {
            if (string.IsNullOrEmpty(shapeName)) {
                return null;
            }

            if (bakedTextures.TryGetValue(shapeName, out Texture2D tex) && tex != null) {
                return tex;
            }

            throw new FxStudioBuildException(
                $"{ownerKind} '{ownerName}' references CustomShape2D '{shapeName}', but no baked texture asset was produced.");
        }

        private static void BakeMotions(FxCompiledInstance compiled, IsoFxBakedAnimator animator) {
            var motions = compiled.CompiledMotions;
            for (int i = 0; i < motions.Count; i++) {
                FxCompiledMotion cm = motions[i];
                MotionSpec spec = cm.Spec;
                animator.AddMotionTrack(new BakedMotionTrack {
                    Name = spec.Name,
                    Transform = cm.Transform,
                    Socket = spec.Socket,
                    PathKind = spec.PathKind,
                    StartOffset = spec.StartOffset,
                    Direction = spec.Direction,
                    Distance = spec.Distance,
                    Radius = spec.Radius,
                    ArcHeight = spec.ArcHeight,
                    HelixTurns = spec.HelixTurns,
                    StartAngleDegrees = spec.StartAngleDegrees,
                    ArcSpanDegrees = spec.ArcSpanDegrees,
                    AngularSpeed = spec.AngularSpeed,
                    LocalRotationEuler = spec.LocalRotationEuler,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    OrientAlongVelocity = spec.OrientAlongVelocity,
                    ProgressCurve = CloneCurve(spec.ProgressCurve),
                    SpinAngleCurve = CloneCurveOrNull(spec.SpinAngleCurve),
                    AngularSpeedCurve = CloneCurveOrNull(spec.AngularSpeedCurve),
                    SplineWaypoints = spec.SplineWaypoints != null ? (Vector3[])spec.SplineWaypoints.Clone() : null,
                    SplineClosed = spec.SplineClosed
                });
            }
        }

        private static void BakeEmitters(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var emitters = compiled.CompiledEmitters;
            for (int i = 0; i < emitters.Count; i++) {
                FxCompiledEmitter ce = emitters[i];
                EmitterSpec spec = ce.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_emitter_{i}_{itemToken}.mat";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "Emitter", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "Emitter", spec.Name);
                bool isMesh3D = spec.AlignMode == IsometricAlignMode.Mesh3D ||
                                spec.AlignMode == IsometricAlignMode.Mesh3DAlignedToVelocity;
                bool hasCustomShader = !string.IsNullOrEmpty(ce.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    ce.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.AlphaScale,
                    spec.HdrMultiplier,
                    overwrite);
                SetFloatIfExists(mat, "_Softness", spec.Softness);
                SetFloatIfExists(mat, "_DepthFadeDistance", spec.DepthFadeDistance);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeed);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                SetFloatIfExists(mat, "_AlphaCutoff", spec.AlphaCutoff);
                SetVectorIfExists(mat, "_TightUvBounds", ce.TightUvBounds);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);

                if (isMesh3D) {
                    SetFloatIfExists(mat, "_FresnelPower", 1.8f);
                    SetFloatIfExists(mat, "_CullMode", spec.TwoSided ? 0.0f : 2.0f);

                    if (ce.Renderer != null && ce.Renderer.mesh != null) {
                        string meshPath = $"{meshesFolder}/{fxToken}_emitter_{i}_{itemToken}_mesh.asset";
                        Mesh particleMeshAsset = SaveClonedMeshAsset(ce.Renderer.mesh, meshPath, overwrite);
                        ce.Renderer.mesh = particleMeshAsset;
                        result.MeshAssetPaths.Add(meshPath);
                    }
                }

                Mesh savedTargetMeshFallback = null;
                if (spec.EmissionShape == EmissionShapeKind.TargetMesh && ce.TargetMeshFallback != null && ce.ParticleSystem != null) {
                    string fallbackPath = $"{meshesFolder}/{fxToken}_emitter_{i}_{itemToken}_targetfallback.asset";
                    savedTargetMeshFallback = SaveClonedMeshAsset(ce.TargetMeshFallback, fallbackPath, overwrite);
                    ParticleSystem.ShapeModule psShape = ce.ParticleSystem.shape;
                    psShape.mesh = savedTargetMeshFallback;
                    result.MeshAssetPaths.Add(fallbackPath);
                }

                EditorUtility.SetDirty(mat);

                if (ce.Renderer != null) {
                    ce.Renderer.sharedMaterial = mat;
                    ce.Renderer.shadowCastingMode = spec.ShadowCasting;
                    ce.Renderer.receiveShadows = spec.ReceiveShadows;
                }

                if (ce.ParticleSystem != null) {
                    ParticleSystem.MainModule main = ce.ParticleSystem.main;
                    main.playOnAwake = !ce.IsSubEmitterChild;
                    if (ce.IsSubEmitterChild) {
                        main.loop = false;
                    }

                    if (spec.MultiColorGradient != null) {
                        var randomGrad = new ParticleSystem.MinMaxGradient(spec.MultiColorGradient) {
                            mode = ParticleSystemGradientMode.RandomColor
                        };
                        main.startColor = randomGrad;
                    } else {
                        bool hasColorGradient = spec.UseTemperatureRamp || spec.ColorOverLifeGradient != null;
                        if (hasColorGradient) {
                            main.startColor = Color.white;
                        } else if (spec.HasExplicitColor) {
                            main.startColor = spec.ExplicitColor;
                        } else if (palette.HasValue) {
                            main.startColor = palette.Value.GetRoleColor(spec.ColorRole);
                        } else {
                            main.startColor = Color.white;
                        }
                    }
                }

                result.MaterialAssetPaths.Add(matPath);
                animator.AddEmitterTrack(new BakedEmitterTrack {
                    Name = spec.Name,
                    ParticleSystem = ce.ParticleSystem,
                    Renderer = ce.Renderer,
                    InitialSeed = ce.InitialSeed,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    UseTemperatureRamp = spec.UseTemperatureRamp,
                    MultiColorGradient = CloneGradientOrNull(spec.MultiColorGradient),
                    AlphaScale = spec.AlphaScale,
                    HdrMultiplier = spec.HdrMultiplier,
                    Softness = spec.Softness,
                    DepthFadeDistance = spec.DepthFadeDistance,
                    NoiseScale = spec.NoiseScale,
                    ScrollSpeed = spec.ScrollSpeed,
                    ErosionAmount = spec.ErosionAmount,
                    FlowStrength = spec.FlowStrength,
                    FlowSpeed = spec.FlowSpeed,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    AlignMode = spec.AlignMode,
                    ParentMotionIndex = ce.ParentMotionIndex,
                    IsSubEmitterChild = ce.IsSubEmitterChild,
                    HasSubEmitters = ce.HasSubEmitters,
                    CollisionSubEmitterName = spec.CollisionSubEmitterName,
                    DeathSubEmitterName = spec.DeathSubEmitterName,
                    TargetMeshFallback = savedTargetMeshFallback,
                    SpawnMode = spec.SpawnMode,
                    EmissionShape = spec.EmissionShape,
                    BurstCount = spec.BurstCount,
                    BurstTime = spec.BurstTime,
                    Bursts = ce.ResolvedBursts != null && ce.ResolvedBursts.Length > 0
                        ? (EmitterBurstSpec[])ce.ResolvedBursts.Clone()
                        : Array.Empty<EmitterBurstSpec>(),
                    RateOverTime = spec.RateOverTime,
                    StartDelay = spec.StartDelay,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    LifetimeRange = spec.LifetimeRange,
                    SpeedRange = spec.SpeedRange,
                    SizeRange = spec.SizeRange,
                    StartRotationDegRange = spec.StartRotationDegRange,
                    AngularVelocityDegRange = spec.AngularVelocityDegRange,
                    EmissionRadius = spec.EmissionRadius,
                    ShapeRadiusThickness = spec.ShapeRadiusThickness,
                    SweepStartAngleDeg = spec.SweepStartAngleDeg,
                    SweepAngleDeg = spec.SweepAngleDeg,
                    SweepSpeedDegPerSec = spec.SweepSpeedDegPerSec,
                    RadialBias = spec.RadialBias,
                    TangentSwirl = spec.TangentSwirl,
                    SpiralStep = spec.SpiralStep,
                    ConvergeMinRadius = spec.ConvergeMinRadius,
                    ConvergeMaxRadius = spec.ConvergeMaxRadius,
                    ConvergeSpherical = spec.ConvergeSpherical,
                    Drag = spec.Drag,
                    OrbitVelocityY = spec.OrbitVelocityY,
                    OrbitVelocityX = spec.OrbitVelocityX,
                    OrbitVelocityZ = spec.OrbitVelocityZ,
                    RadialVelocity = spec.RadialVelocity,
                    ChargeOrbitBoost = spec.ChargeOrbitBoost,
                    ChargeHdrBoost = spec.ChargeHdrBoost,
                    InheritMotionVelocityFactor = spec.InheritMotionVelocityFactor,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false,
                    LocalOffset = spec.LocalOffset,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    AlphaCutoff = spec.AlphaCutoff,
                    TightUvBounds = ce.TightUvBounds,
                    TwoSided = spec.TwoSided,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    UseAnalyticFloorBounce = ce.UseAnalyticFloorBounce,
                    BounceFactor = spec.BounceFactor,
                    DampenFactor = spec.DampenFactor,
                    AngularDampenFactor = spec.AngularDampenFactor,
                    FloorRadiusScale = spec.FloorRadiusScale
                });
            }
        }

        private static void BakeDecals(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var decals = compiled.CompiledDecals;
            float baseScale = compiled.Blueprint.Scale;
            for (int i = 0; i < decals.Count; i++) {
                FxCompiledDecal d = decals[i];
                GroundDecalSpec spec = d.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_decal_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_decal_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "GroundDecal", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "GroundDecal", spec.Name);

                float dimX = spec.Radius * 2f * baseScale;
                float dimZ = spec.Shape == DecalShape.LineStrip ? spec.Length * baseScale : dimX;
                bool hasCustomShader = !string.IsNullOrEmpty(d.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    d.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_GroundTint", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.GroundTint) {
                    SetColorIfExists(mat, "_GroundTint", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetVectorIfExists(mat, "_FxDimensions", new Vector4(dimX, dimZ, dimX / Mathf.Max(0.01f, dimZ), 0f));
                SetFloatIfExists(mat, "_ShapeType", (float)spec.Shape);
                SetFloatIfExists(mat, "_WipeMode", (float)spec.WipeMode);
                SetFloatIfExists(mat, "_RingRadius", 0.90f);
                SetFloatIfExists(mat, "_RingThickness", spec.RingThickness);
                SetFloatIfExists(mat, "_ConeAngleRad", spec.ConeAngleDegrees * 0.5f * Mathf.Deg2Rad);
                SetFloatIfExists(mat, "_FxProgress", 0.5f);
                SetFloatIfExists(mat, "_Softness", spec.Softness);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                SetFloatIfExists(mat, "_AlphaCutoff", spec.AlphaCutoff);
                SetVectorIfExists(mat, "_TightUvBounds", d.TightUvBounds);
                SetFloatIfExists(mat, "_UvWrapMode", (float)spec.UvWrapMode);
                Vector2 tiling = spec.UvTiling.sqrMagnitude > 1e-6f ? spec.UvTiling : Vector2.one;
                SetVectorIfExists(
                    mat,
                    "_UvTilingScroll",
                    new Vector4(tiling.x, tiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
                SetFloatIfExists(mat, "_UvSwirlWarp", spec.UvSwirlOrWarp);
                SetFloatIfExists(mat, "_CullMode", 0f);

                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(d.MeshFilter.sharedMesh, meshPath, overwrite);
                d.MeshFilter.sharedMesh = meshAsset;
                d.Renderer.sharedMaterial = mat;

                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddDecalTrack(new BakedDecalTrack {
                    Name = spec.Name,
                    Transform = d.Transform,
                    Renderer = d.Renderer,
                    Socket = spec.Socket,
                    Shape = spec.Shape,
                    WipeMode = spec.WipeMode,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    LocalOffset = spec.LocalOffset,
                    LocalRotationEuler = spec.LocalRotationEuler,
                    SpinDegPerSec = spec.SpinDegPerSec,
                    UvWrapMode = spec.UvWrapMode,
                    UvTiling = spec.UvTiling,
                    UvScrollSpeed = spec.UvScrollSpeed,
                    UvSwirlOrWarp = spec.UvSwirlOrWarp,
                    Radius = spec.Radius,
                    Length = spec.Length,
                    RingThickness = spec.RingThickness,
                    ConeAngleDegrees = spec.ConeAngleDegrees,
                    ElevationBias = spec.ElevationBias,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    AftermathTailDuration = spec.AftermathTailDuration,
                    AftermathSinkIntoGround = spec.AftermathSinkIntoGround,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    Softness = spec.Softness,
                    NoiseScale = spec.NoiseScale,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    SnapToFloor = spec.SnapToFloor,
                    ScaleCurve = CloneCurve(spec.ScaleCurve),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    ProgressCurve = CloneCurve(spec.ProgressCurve),
                    ParentMotionIndex = d.ParentMotionIndex,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    AlphaCutoff = spec.AlphaCutoff,
                    TightUvBounds = d.TightUvBounds,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false,
                    ChargeSpinBoost = spec.ChargeSpinBoost,
                    ChargeScaleBoost = spec.ChargeScaleBoost,
                    ChargeHdrBoost = spec.ChargeHdrBoost
                });
            }
        }

        private static void BakeSlashes(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var slashes = compiled.CompiledSlashes;
            for (int i = 0; i < slashes.Count; i++) {
                FxCompiledSlash s = slashes[i];
                SlashSpec spec = s.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_slash_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_slash_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "SlashArc", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "SlashArc", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(s.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    s.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeed);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", spec.SweepSoftness);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(s.MeshFilter.sharedMesh, meshPath, overwrite);
                s.MeshFilter.sharedMesh = meshAsset;
                s.Renderer.sharedMaterial = mat;

                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddSlashTrack(new BakedSlashTrack {
                    Name = spec.Name,
                    Transform = s.Transform,
                    Renderer = s.Renderer,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    LocalOffset = spec.LocalOffset,
                    HeightOffset = spec.HeightOffset,
                    TiltAngleDegrees = spec.TiltAngleDegrees,
                    YawDegrees = spec.YawDegrees,
                    RollDegrees = spec.RollDegrees,
                    AngularVelocityEuler = spec.AngularVelocityEuler,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    ScrollSpeed = spec.ScrollSpeed,
                    ErosionAmount = spec.ErosionAmount,
                    SweepTrailWidth = spec.SweepTrailWidth,
                    SweepSoftness = spec.SweepSoftness,
                    FlowStrength = spec.FlowStrength,
                    FlowSpeed = spec.FlowSpeed,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    SweepProgressCurve = CloneCurve(spec.SweepProgressCurve),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    ScaleCurve = CloneCurve(spec.ScaleCurve),
                    RotationCurveX = CloneCurveOrNull(spec.RotationCurveX),
                    RotationCurveY = CloneCurveOrNull(spec.RotationCurveY),
                    RotationCurveZ = CloneCurveOrNull(spec.RotationCurveZ),
                    SpinAngleCurveY = CloneCurveOrNull(spec.SpinAngleCurveY),
                    AngularSpeedCurveY = CloneCurveOrNull(spec.AngularSpeedCurveY),
                    ParentMotionIndex = s.ParentMotionIndex,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false
                });
            }
        }

        private static void BakeTrails(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            bool overwrite,
            FxBakeResult result) {
            var trails = compiled.CompiledTrails;
            for (int i = 0; i < trails.Count; i++) {
                FxCompiledTrail t = trails[i];
                TrailSpec spec = t.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_trail_{i}_{itemToken}.mat";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "Trail", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "Trail", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(t.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    t.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", 0.12f);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                if (t.TrailRenderer != null) {
                    t.TrailRenderer.sharedMaterial = mat;
                }

                result.MaterialAssetPaths.Add(matPath);

                animator.AddTrailTrack(new BakedTrailTrack {
                    Name = spec.Name,
                    Transform = t.Transform,
                    TrailRenderer = t.TrailRenderer,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    MotionKind = spec.MotionKind,
                    TrailTime = spec.TrailTime,
                    MotionRadius = spec.MotionRadius,
                    MotionSpeed = spec.MotionSpeed,
                    HeightOffset = spec.HeightOffset,
                    LocalOffset = spec.LocalOffset,
                    LocalRotationEuler = spec.LocalRotationEuler,
                    ArcSpanDegrees = spec.ArcSpanDegrees,
                    ForwardDistance = spec.ForwardDistance,
                    DeterministicSampleCount = spec.DeterministicSampleCount,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    HasWindow = spec.HasWindow,
                    FlowStrength = spec.FlowStrength,
                    FlowSpeed = spec.FlowSpeed,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    ParentMotionIndex = t.ParentMotionIndex,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false
                });
            }
        }

        private static List<Mesh> BakeRibbonTrails(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var ribbons = compiled.CompiledRibbonTrails;
            var savedMeshes = new List<Mesh>(ribbons.Count);
            for (int i = 0; i < ribbons.Count; i++) {
                FxCompiledRibbonTrail rt = ribbons[i];
                RibbonTrailSpec spec = rt.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_ribbon_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_ribbon_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "RibbonTrail", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "RibbonTrail", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(rt.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    rt.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeed);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(rt.MeshFilter.sharedMesh, meshPath, overwrite);
                rt.MeshFilter.sharedMesh = meshAsset;
                rt.Renderer.sharedMaterial = mat;

                savedMeshes.Add(meshAsset);
                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddRibbonTrailTrack(new BakedRibbonTrailTrack {
                    Name = spec.Name,
                    HeadSamplerTransform = rt.HeadSamplerTransform,
                    MeshTransform = rt.MeshTransform,
                    MeshFilter = rt.MeshFilter,
                    Renderer = rt.Renderer,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    GeometryMode = spec.GeometryMode,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    LocalOffset = spec.LocalOffset,
                    HeadWidth = spec.HeadWidth,
                    TailWidth = spec.TailWidth,
                    WidthCurve = CloneCurve(spec.WidthCurve),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    TrailTime = spec.TrailTime,
                    MinVertexDistance = spec.MinVertexDistance,
                    MaxSamples = spec.MaxSamples,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    HasWindow = spec.HasWindow,
                    Looping = spec.Looping,
                    SpiralAmplitude = spec.SpiralAmplitude,
                    SpiralFrequency = spec.SpiralFrequency,
                    SpiralSpeed = spec.SpiralSpeed,
                    SpiralPhaseOffset = spec.SpiralPhaseOffset,
                    TurbulenceAmplitude = spec.TurbulenceAmplitude,
                    TurbulenceFrequency = spec.TurbulenceFrequency,
                    TurbulenceSpeed = spec.TurbulenceSpeed,
                    UvWorldTiling = spec.UvWorldTiling,
                    ScrollSpeed = spec.ScrollSpeed,
                    NoiseScale = spec.NoiseScale,
                    ErosionAmount = spec.ErosionAmount,
                    FlowStrength = spec.FlowStrength,
                    FlowSpeed = spec.FlowSpeed,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    ParentMotionIndex = rt.ParentMotionIndex,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false
                });
            }

            return savedMeshes;
        }

        private static List<Mesh> BakeShields(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var shields = compiled.CompiledShields;
            var savedMeshes = new List<Mesh>(shields.Count);
            for (int i = 0; i < shields.Count; i++) {
                FxCompiledShield sh = shields[i];
                ShieldSpec spec = sh.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_shield_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_shield_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "Shield", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "Shield", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(sh.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    sh.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetFloatIfExists(mat, "_FresnelPower", spec.FresnelPower);
                SetFloatIfExists(mat, "_ScrollSpeed", spec.PulseSpeed);
                SetFloatIfExists(mat, "_DepthFadeDistance", spec.ContactRimWidth);
                SetFloatIfExists(mat, "_CullMode", 2f);
                SetFloatIfExists(mat, "_UvWrapMode", (float)spec.UvWrapMode);
                SetVectorIfExists(
                    mat,
                    "_UvTilingScroll",
                    new Vector4(spec.UvTiling.x, spec.UvTiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
                SetFloatIfExists(mat, "_UvSwirlWarp", spec.UvSwirlOrWarp);

                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(sh.MeshFilter.sharedMesh, meshPath, overwrite);
                sh.MeshFilter.sharedMesh = meshAsset;
                sh.Renderer.sharedMaterial = mat;

                savedMeshes.Add(meshAsset);
                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddShieldTrack(new BakedShieldTrack {
                    Name = spec.Name,
                    Transform = sh.Transform,
                    Renderer = sh.Renderer,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    UvWrapMode = spec.UvWrapMode,
                    UvTiling = spec.UvTiling,
                    UvScrollSpeed = spec.UvScrollSpeed,
                    UvSwirlOrWarp = spec.UvSwirlOrWarp,
                    LocalOffset = spec.LocalOffset,
                    Radius = spec.Radius,
                    FresnelPower = spec.FresnelPower,
                    PulseSpeed = spec.PulseSpeed,
                    ContactRimWidth = spec.ContactRimWidth,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    HideOnStopEmitting = spec.HideOnStopEmitting,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false,
                    ScaleCurve = CloneCurve(spec.ScaleCurve),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    ParentMotionIndex = sh.ParentMotionIndex,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams
                });
            }

            return savedMeshes;
        }

        private static List<Mesh> BakeBeams(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var beams = compiled.CompiledBeams;
            var savedMeshes = new List<Mesh>(beams.Count);
            for (int i = 0; i < beams.Count; i++) {
                FxCompiledBeam b = beams[i];
                BeamSpec spec = b.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_beam_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_beam_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "Beam", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "Beam", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(b.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    b.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeed);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", spec.SweepSoftness);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(b.MeshFilter.sharedMesh, meshPath, overwrite);
                b.MeshFilter.sharedMesh = meshAsset;
                b.Renderer.sharedMaterial = mat;

                savedMeshes.Add(meshAsset);
                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddBeamTrack(new BakedBeamTrack {
                    Name = spec.Name,
                    Transform = b.Transform,
                    MeshFilter = b.MeshFilter,
                    Renderer = b.Renderer,
                    Socket = spec.Socket,
                    TrackSalt = b.TrackSalt,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    GeometryMode = spec.GeometryMode,
                    StartPoint = spec.StartPoint,
                    EndPoint = spec.EndPoint,
                    UseCubicBezier = spec.UseCubicBezier,
                    BezierControlA = spec.BezierControlA,
                    BezierControlB = spec.BezierControlB,
                    WaveSineAmp = spec.WaveSineAmp,
                    WaveSineFreq = spec.WaveSineFreq,
                    WaveSineSpeed = spec.WaveSineSpeed,
                    Segments = spec.Segments,
                    RadialSegments = spec.RadialSegments,
                    JitterRadius = spec.JitterRadius,
                    Jaggedness = spec.Jaggedness,
                    ArcHeight = spec.ArcHeight,
                    PinEnds = spec.PinEnds,
                    RadiusEnvelopeCurve = CloneCurveOrNull(spec.RadiusEnvelopeCurve),
                    StartWidth = spec.StartWidth,
                    EndWidth = spec.EndWidth,
                    WidthCurve = CloneCurve(spec.WidthCurve),
                    FlickerHz = spec.FlickerHz,
                    ScrollSpeed = spec.ScrollSpeed,
                    NoiseScale = spec.NoiseScale,
                    ErosionAmount = spec.ErosionAmount,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    BranchCount = spec.BranchCount,
                    BranchSegments = spec.BranchSegments,
                    BranchLengthRatio = spec.BranchLengthRatio,
                    BranchRadiusScale = spec.BranchRadiusScale,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    SweepProgressCurve = CloneCurve(spec.SweepProgressCurve),
                    TailProgressCurve = CloneCurve(spec.TailProgressCurve),
                    SweepSoftness = spec.SweepSoftness,
                    ParentMotionIndex = b.ParentMotionIndex,
                    HasAttachedStart = b.HasAttachedStart,
                    StartMotionIndex = b.StartMotionIndex,
                    StartSocket = b.StartSocket,
                    HasAttachedEnd = b.HasAttachedEnd,
                    EndMotionIndex = b.EndMotionIndex,
                    EndSocket = b.EndSocket,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false
                });
            }

            return savedMeshes;
        }

        private static List<Mesh> BakeMeshes3D(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var meshes3D = compiled.CompiledMeshes3D;
            var savedMeshes = new List<Mesh>(meshes3D.Count);
            for (int i = 0; i < meshes3D.Count; i++) {
                FxCompiledMesh3D m3 = meshes3D[i];
                Mesh3DSpec spec = m3.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_mesh3d_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_mesh3d_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "Mesh3D", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "Mesh3D", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(m3.ResolvedCustomShaderKey);
                bool effectiveTwoSided = spec.TwoSided;
                bool hasCustomMesh3D = !string.IsNullOrEmpty(spec.CustomMesh3DName);
                float billboardMode = !spec.Billboard
                    ? 0f
                    : (spec.Shape == Mesh3DShape.PlanarDisc && !hasCustomMesh3D ? 2f : 1f);
                float billboardRollRad = spec.Billboard ? spec.LocalRotationEuler.z * Mathf.Deg2Rad : 0f;

                Material mat = CreateAndSaveBakedMaterial(
                    m3.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                    SetColorIfExists(mat, "_GroundTint", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    Color roleColor = palette.Value.GetRoleColor(spec.ColorRole);
                    SetColorIfExists(mat, "_MidColor", roleColor);
                    if (spec.ColorRole != PaletteColorRole.GroundTint) {
                        SetColorIfExists(mat, "_GroundTint", roleColor);
                    }
                }

                SetFloatIfExists(mat, "_FresnelPower", spec.FresnelPower);
                SetFloatIfExists(mat, "_ScrollSpeedU", spec.ScrollSpeedU);
                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeedV);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_DepthFadeDistance", spec.DepthFadeDistance);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                SetFloatIfExists(mat, "_CullMode", effectiveTwoSided ? 0f : 2f);
                SetFloatIfExists(mat, "_BillboardMode", billboardMode);
                SetFloatIfExists(mat, "_BillboardRoll", billboardRollRad);
                SetFloatIfExists(mat, "_UvWrapMode", (float)spec.UvWrapMode);
                SetVectorIfExists(
                    mat,
                    "_UvTilingScroll",
                    new Vector4(spec.UvTiling.x, spec.UvTiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
                SetFloatIfExists(mat, "_UvSwirlWarp", spec.UvSwirlOrWarp);
                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f);
                SetFloatIfExists(mat, "_UvClipAxis", (float)spec.RevealClipAxis);

                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(m3.MeshFilter.sharedMesh, meshPath, overwrite);
                m3.MeshFilter.sharedMesh = meshAsset;
                m3.Renderer.sharedMaterial = mat;

                if (m3.Renderer != null) {
                    m3.Renderer.shadowCastingMode = spec.ShadowCasting;
                    m3.Renderer.receiveShadows = spec.ReceiveShadows;
                }

                savedMeshes.Add(meshAsset);
                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddMesh3DTrack(new BakedMesh3DTrack {
                    Name = spec.Name,
                    Transform = m3.Transform,
                    Renderer = m3.Renderer,
                    Socket = spec.Socket,
                    Shape = spec.Shape,
                    HasCustomMesh3D = hasCustomMesh3D,
                    Billboard = spec.Billboard,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    UvWrapMode = spec.UvWrapMode,
                    UvTiling = spec.UvTiling,
                    UvScrollSpeed = spec.UvScrollSpeed,
                    UvSwirlOrWarp = spec.UvSwirlOrWarp,
                    LocalOffset = spec.LocalOffset,
                    LocalRotationEuler = spec.LocalRotationEuler,
                    AngularVelocityEuler = spec.AngularVelocityEuler,
                    BaseScale3D = spec.BaseScale3D,
                    PivotOffset = spec.PivotOffset,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    AftermathTailDuration = spec.AftermathTailDuration,
                    AftermathSinkIntoGround = spec.AftermathSinkIntoGround,
                    FresnelPower = spec.FresnelPower,
                    ScrollSpeedU = spec.ScrollSpeedU,
                    ScrollSpeedV = spec.ScrollSpeedV,
                    NoiseScale = spec.NoiseScale,
                    ErosionAmount = spec.ErosionAmount,
                    DepthFadeDistance = spec.DepthFadeDistance,
                    FlowStrength = spec.FlowStrength,
                    FlowSpeed = spec.FlowSpeed,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    TwoSided = spec.TwoSided,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    HideOnStopEmitting = spec.HideOnStopEmitting,
                    ScaleCurve = CloneCurve(spec.ScaleCurve),
                    ScaleCurveX = CloneCurveOrNull(spec.ScaleCurveX),
                    ScaleCurveY = CloneCurveOrNull(spec.ScaleCurveY),
                    ScaleCurveZ = CloneCurveOrNull(spec.ScaleCurveZ),
                    RotationCurveX = CloneCurveOrNull(spec.RotationCurveX),
                    RotationCurveY = CloneCurveOrNull(spec.RotationCurveY),
                    RotationCurveZ = CloneCurveOrNull(spec.RotationCurveZ),
                    SpinAngleCurveY = CloneCurveOrNull(spec.SpinAngleCurveY),
                    AngularSpeedCurveY = CloneCurveOrNull(spec.AngularSpeedCurveY),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    SweepProgressCurve = CloneCurveOrNull(spec.SweepProgressCurve),
                    TailProgressCurve = CloneCurveOrNull(spec.TailProgressCurve),
                    SweepSoftness = spec.SweepSoftness,
                    RevealClipAxis = spec.RevealClipAxis,
                    ParentMotionIndex = m3.ParentMotionIndex,
                    HasParentMesh = m3.ParentMeshIndex >= 0,
                    ParentMeshIndex = m3.ParentMeshIndex,
                    HasMeshChildren = m3.HasMeshChildren,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false,
                    ChargeSpinBoost = spec.ChargeSpinBoost,
                    ChargeScaleBoost = spec.ChargeScaleBoost,
                    ChargeHdrBoost = spec.ChargeHdrBoost
                });
            }

            IReadOnlyList<int> evalOrder = compiled.Mesh3DEvaluationOrder;
            if (evalOrder != null && evalOrder.Count > 0) {
                var copiedOrder = new int[evalOrder.Count];
                for (int i = 0; i < evalOrder.Count; i++) {
                    copiedOrder[i] = evalOrder[i];
                }

                animator.SetMesh3DEvaluationOrder(copiedOrder);
            }

            return savedMeshes;
        }

        private static List<Mesh> BakeMeshArrays(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var arrays = compiled.CompiledMeshArrays;
            var savedRibbonMeshes = new List<Mesh>(arrays.Count);
            for (int i = 0; i < arrays.Count; i++) {
                FxCompiledMeshArray ma = arrays[i];
                TrackArraySpec spec = ma.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_mesharray_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_mesharray_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "MeshArray", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "MeshArray", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(ma.ResolvedCustomShaderKey);
                bool effectiveTwoSided = spec.TwoSided;

                Material mat = CreateAndSaveBakedMaterial(
                    ma.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    1f,
                    spec.HdrMultiplier,
                    overwrite);
                mat.enableInstancing = true;
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                    SetColorIfExists(mat, "_GroundTint", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    Color roleColor = palette.Value.GetRoleColor(spec.ColorRole);
                    SetColorIfExists(mat, "_MidColor", roleColor);
                    if (spec.ColorRole != PaletteColorRole.GroundTint) {
                        SetColorIfExists(mat, "_GroundTint", roleColor);
                    }
                }

                SetFloatIfExists(mat, "_FresnelPower", spec.FresnelPower);
                SetFloatIfExists(mat, "_ScrollSpeedU", spec.ScrollSpeedU);
                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeedV);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_DepthFadeDistance", spec.DepthFadeDistance);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                SetFloatIfExists(mat, "_CullMode", effectiveTwoSided ? 0f : 2f);
                SetFloatIfExists(mat, "_UvWrapMode", (float)spec.UvWrapMode);
                Vector2 tiling = spec.UvTiling.sqrMagnitude > 1e-6f ? spec.UvTiling : Vector2.one;
                SetVectorIfExists(
                    mat,
                    "_UvTilingScroll",
                    new Vector4(tiling.x, tiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
                SetFloatIfExists(mat, "_UvSwirlWarp", spec.UvSwirlOrWarp);
                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f);
                SetFloatIfExists(mat, "_UvClipAxis", (float)spec.RevealClipAxis);

                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(ma.SharedMesh, meshPath, overwrite);
                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                Mesh[] savedVariantMeshes = null;
                Bounds[] variantLocalBounds = null;
                if (ma.VariantMeshes != null && ma.VariantMeshes.Length > 1) {
                    int vCount = ma.VariantMeshes.Length;
                    savedVariantMeshes = new Mesh[vCount];
                    variantLocalBounds = new Bounds[vCount];
                    savedVariantMeshes[0] = meshAsset;
                    variantLocalBounds[0] = meshAsset.bounds;
                    for (int v = 1; v < vCount; v++) {
                        string vMeshPath = $"{meshesFolder}/{fxToken}_mesharray_{i}_{itemToken}_v{v}.asset";
                        Mesh vMeshAsset = SaveClonedMeshAsset(ma.VariantMeshes[v], vMeshPath, overwrite);
                        savedVariantMeshes[v] = vMeshAsset;
                        variantLocalBounds[v] = vMeshAsset.bounds;
                        result.MeshAssetPaths.Add(vMeshPath);
                    }
                }

                int count = Mathf.Clamp(spec.Count, 1, TrackArraySpec.MaxInstanceCount);
                var containerGo = new GameObject($"MeshArray_{spec.Name}");
                Transform parentTrans = ma.ParentTransform != null ? ma.ParentTransform : compiled.RootTransform;
                containerGo.transform.SetParent(parentTrans, worldPositionStays: false);
                containerGo.transform.localPosition = Vector3.zero;
                containerGo.transform.localRotation = Quaternion.identity;
                containerGo.transform.localScale = Vector3.one;

                var elemTransforms = new Transform[count];
                var elemRenderers = new MeshRenderer[count];
                for (int k = 0; k < count; k++) {
                    var elemGo = new GameObject($"Item_{k}");
                    elemGo.transform.SetParent(containerGo.transform, worldPositionStays: false);

                    Mesh itemMesh = meshAsset;
                    if (savedVariantMeshes != null && savedVariantMeshes.Length > 1) {
                        int vIdx = FxCompiledInstance.GetItemVariantIndex(
                            in spec,
                            k,
                            savedVariantMeshes.Length,
                            compiled.CurrentSeed,
                            ma.TrackSalt);
                        itemMesh = savedVariantMeshes[vIdx];
                    }

                    var mf = elemGo.AddComponent<MeshFilter>();
                    mf.sharedMesh = itemMesh;

                    var mr = elemGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = spec.ShadowCasting;
                    mr.receiveShadows = spec.ReceiveShadows;
                    mr.enabled = false;

                    elemTransforms[k] = elemGo.transform;
                    elemRenderers[k] = mr;
                }

                Material capMat = null;
                Transform[] capTransforms = null;
                MeshRenderer[] capRenderers = null;
                bool capHasCustomShader = false;
                if (spec.HasPeakHoldCap && ma.CapMesh != null) {
                    string capMatPath = $"{materialsFolder}/{fxToken}_mesharraycap_{i}_{itemToken}.mat";
                    string capMeshPath = $"{meshesFolder}/{fxToken}_mesharraycap_{i}_{itemToken}.asset";
                    string capShaderName = !string.IsNullOrWhiteSpace(spec.PeakHoldCapCustomShaderName)
                        ? spec.PeakHoldCapCustomShaderName
                        : spec.CustomShaderName;
                    BlendModeKind capBlend = !string.IsNullOrWhiteSpace(spec.PeakHoldCapCustomShaderName)
                        ? spec.PeakHoldCapCustomBlendMode
                        : spec.CustomShaderBlendMode;
                    string resolvedCapKey = !string.IsNullOrWhiteSpace(capShaderName)
                        ? CustomShaderRegistry.ResolveShaderKey(compiled.Blueprint.OwnerDefinitionTypeName, capShaderName)
                        : ma.ResolvedCustomShaderKey;
                    capHasCustomShader = !string.IsNullOrEmpty(resolvedCapKey);

                    float capTrackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
                    capMat = CreateAndSaveBakedMaterial(
                        resolvedCapKey,
                        capBlend,
                        spec.CustomShaderParams,
                        capMatPath,
                        in palette,
                        1f,
                        capTrackHdrMul * 1.15f,
                        overwrite);
                    capMat.enableInstancing = true;
                    SetColorIfExists(capMat, "_CoreColor", Color.Lerp(spec.PeakHoldCapColor, Color.white, 0.45f));
                    SetColorIfExists(capMat, "_MidColor", spec.PeakHoldCapColor);
                    SetColorIfExists(capMat, "_EdgeColor", spec.PeakHoldCapColor * 0.45f);
                    SetFloatIfExists(capMat, "_FresnelPower", 1.25f);
                    SetFloatIfExists(capMat, "_ErosionAmount", 0f);
                    SetFloatIfExists(capMat, "_DepthFadeDistance", 0f);
                    SetFloatIfExists(capMat, "_CullMode", 2f);
                    if (spec.ZWriteOverride.HasValue) {
                        SetFloatIfExists(capMat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                    }

                    float capBaseHdr = palette.HasValue ? palette.Value.HdrIntensity : 1f;
                    SetFloatIfExists(capMat, "_HdrIntensity", Mathf.Max(1.6f, capBaseHdr * capTrackHdrMul * 1.15f));
                    EditorUtility.SetDirty(capMat);

                    Mesh capMeshAsset = SaveClonedMeshAsset(ma.CapMesh, capMeshPath, overwrite);
                    result.MaterialAssetPaths.Add(capMatPath);
                    result.MeshAssetPaths.Add(capMeshPath);

                    capTransforms = new Transform[count];
                    capRenderers = new MeshRenderer[count];
                    for (int k = 0; k < count; k++) {
                        var capGo = new GameObject($"PeakCap_{k}");
                        capGo.transform.SetParent(containerGo.transform, worldPositionStays: false);

                        var capMf = capGo.AddComponent<MeshFilter>();
                        capMf.sharedMesh = capMeshAsset;

                        var capMr = capGo.AddComponent<MeshRenderer>();
                        capMr.sharedMaterial = capMat;
                        capMr.shadowCastingMode = ShadowCastingMode.Off;
                        capMr.receiveShadows = false;
                        capMr.enabled = false;

                        capTransforms[k] = capGo.transform;
                        capRenderers[k] = capMr;
                    }
                }

                Transform ribbonTransform = null;
                MeshFilter ribbonMeshFilter = null;
                MeshRenderer ribbonRenderer = null;
                Mesh savedRibbonMesh = null;
                bool ribbonHasCustomShader = !string.IsNullOrEmpty(ma.ResolvedItemRibbonCustomShaderKey);
                if (spec.HasItemRibbonTrail && ma.RibbonMesh != null) {
                    string ribbonMatPath = $"{materialsFolder}/{fxToken}_mesharrayribbon_{i}_{itemToken}.mat";
                    string ribbonMeshPath = $"{meshesFolder}/{fxToken}_mesharrayribbon_{i}_{itemToken}.asset";
                    float ribbonHdrMul = spec.HasItemRibbonExplicitColor
                        ? spec.ItemRibbonExplicitHdrMultiplier
                        : spec.ItemRibbonHdrMultiplier;

                    Material ribbonMat = CreateAndSaveBakedMaterial(
                        ma.ResolvedItemRibbonCustomShaderKey,
                        spec.ItemRibbonCustomBlendMode,
                        spec.ItemRibbonCustomShaderParams,
                        ribbonMatPath,
                        in palette,
                        spec.ItemRibbonAlpha,
                        ribbonHdrMul,
                        overwrite);
                    if (spec.HasItemRibbonExplicitColor) {
                        SetColorIfExists(ribbonMat, "_MidColor", spec.ItemRibbonExplicitColor);
                    } else if (palette.HasValue && spec.ItemRibbonColorRole != PaletteColorRole.White) {
                        SetColorIfExists(ribbonMat, "_MidColor", palette.Value.GetRoleColor(spec.ItemRibbonColorRole));
                    }

                    SetFloatIfExists(ribbonMat, "_ScrollSpeed", spec.ItemRibbonScrollSpeed);
                    SetFloatIfExists(ribbonMat, "_NoiseScale", spec.ItemRibbonNoiseScale);
                    SetFloatIfExists(ribbonMat, "_ErosionAmount", spec.ItemRibbonErosion);
                    EditorUtility.SetDirty(ribbonMat);

                    savedRibbonMesh = SaveClonedMeshAsset(ma.RibbonMesh, ribbonMeshPath, overwrite);
                    result.MaterialAssetPaths.Add(ribbonMatPath);
                    result.MeshAssetPaths.Add(ribbonMeshPath);

                    var ribbonGo = new GameObject($"MeshArrayRibbon_{spec.Name}");
                    ribbonGo.transform.SetParent(parentTrans, worldPositionStays: false);
                    ribbonGo.transform.localPosition = Vector3.zero;
                    ribbonGo.transform.localRotation = Quaternion.identity;
                    ribbonGo.transform.localScale = Vector3.one;

                    ribbonTransform = ribbonGo.transform;
                    ribbonMeshFilter = ribbonGo.AddComponent<MeshFilter>();
                    ribbonMeshFilter.sharedMesh = savedRibbonMesh;

                    ribbonRenderer = ribbonGo.AddComponent<MeshRenderer>();
                    ribbonRenderer.sharedMaterial = ribbonMat;
                    ribbonRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    ribbonRenderer.receiveShadows = false;
                    ribbonRenderer.enabled = false;
                }

                Transform[] impactShockTransforms = null;
                MeshRenderer[] impactShockRenderers = null;
                bool impactShockHasCustomShader = !string.IsNullOrEmpty(ma.ResolvedImpactShockwaveCustomShaderKey);
                bool impactSparkHasCustomShader = false;
                Vector4 impactSparkCustomParams = Vector4.zero;
                Material impactShockMat = null;
                ArrayItemImpactSpec impactSpec = spec.ItemImpact;
                if (impactSpec != null && impactSpec.Enabled) {
                    if (impactSpec.SpawnShockwave && ma.ImpactShockMesh != null) {
                        string shockMatPath = $"{materialsFolder}/{fxToken}_mesharray_shock_{i}_{itemToken}.mat";
                        string shockMeshPath = $"{meshesFolder}/{fxToken}_mesharray_shock_{i}_{itemToken}.asset";
                        float shockHdrMul = impactSpec.HasShockwaveExplicitColor
                            ? impactSpec.ShockwaveExplicitHdrMultiplier
                            : impactSpec.ShockwaveHdrMultiplier;

                        impactShockMat = CreateAndSaveBakedMaterial(
                            ma.ResolvedImpactShockwaveCustomShaderKey,
                            impactSpec.ShockwaveCustomBlendMode,
                            impactSpec.ShockwaveCustomParams,
                            shockMatPath,
                            in palette,
                            1f,
                            shockHdrMul,
                            overwrite);
                        impactShockMat.enableInstancing = true;
                        if (impactSpec.HasShockwaveExplicitColor) {
                            SetColorIfExists(impactShockMat, "_GroundTint", impactSpec.ShockwaveExplicitColor);
                            SetColorIfExists(impactShockMat, "_MidColor", impactSpec.ShockwaveExplicitColor);
                        } else if (palette.HasValue) {
                            Color shockCol = palette.Value.GetRoleColor(impactSpec.ShockwaveColorRole);
                            SetColorIfExists(impactShockMat, "_GroundTint", shockCol);
                            SetColorIfExists(impactShockMat, "_MidColor", shockCol);
                        }

                        SetFloatIfExists(impactShockMat, "_ShapeType", 0f);
                        SetFloatIfExists(impactShockMat, "_RingRadius", 0.90f);
                        SetFloatIfExists(impactShockMat, "_RingThickness", 0.11f);
                        SetFloatIfExists(impactShockMat, "_Softness", 0.08f);
                        SetFloatIfExists(impactShockMat, "_CullMode", 0f);
                        EditorUtility.SetDirty(impactShockMat);

                        Mesh shockMeshAsset = SaveClonedMeshAsset(ma.ImpactShockMesh, shockMeshPath, overwrite);
                        result.MaterialAssetPaths.Add(shockMatPath);
                        result.MeshAssetPaths.Add(shockMeshPath);

                        impactShockTransforms = new Transform[count];
                        impactShockRenderers = new MeshRenderer[count];
                        for (int k = 0; k < count; k++) {
                            var shockGo = new GameObject($"ImpactShock_{spec.Name}_{k}");
                            shockGo.transform.SetParent(containerGo.transform, worldPositionStays: false);

                            var smf = shockGo.AddComponent<MeshFilter>();
                            smf.sharedMesh = shockMeshAsset;

                            var smr = shockGo.AddComponent<MeshRenderer>();
                            smr.sharedMaterial = impactShockMat;
                            smr.shadowCastingMode = ShadowCastingMode.Off;
                            smr.receiveShadows = false;
                            smr.enabled = false;

                            impactShockTransforms[k] = shockGo.transform;
                            impactShockRenderers[k] = smr;
                        }
                    }

                    if (impactSpec.SpawnSparks && ma.ImpactSparkRenderer != null) {
                        string sparkMatPath = $"{materialsFolder}/{fxToken}_mesharray_sparks_{i}_{itemToken}.mat";
                        float sparkHdrMul = impactSpec.HasSparkExplicitColor
                            ? impactSpec.SparkExplicitHdrMultiplier
                            : impactSpec.SparkHdrMultiplier;
                        impactSparkCustomParams = !string.IsNullOrWhiteSpace(impactSpec.SparkCustomShaderName)
                            ? spec.CustomShaderParams
                            : (!string.IsNullOrEmpty(ma.ResolvedImpactShockwaveCustomShaderKey)
                                ? impactSpec.ShockwaveCustomParams
                                : spec.CustomShaderParams);
                        impactSparkHasCustomShader = !string.IsNullOrWhiteSpace(impactSpec.SparkCustomShaderName) ||
                                                     !string.IsNullOrEmpty(ma.ResolvedImpactShockwaveCustomShaderKey) ||
                                                     hasCustomShader;

                        Material sparkMat;
                        if (!string.IsNullOrWhiteSpace(impactSpec.SparkCustomShaderName)) {
                            string resolvedSparkKey = CustomShaderRegistry.ResolveShaderKey(
                                compiled.Blueprint.OwnerDefinitionTypeName,
                                impactSpec.SparkCustomShaderName);
                            sparkMat = CreateAndSaveBakedMaterial(
                                resolvedSparkKey,
                                impactSpec.SparkCustomBlendMode,
                                impactSparkCustomParams,
                                sparkMatPath,
                                in palette,
                                1f,
                                sparkHdrMul,
                                overwrite);
                        } else if (ma.ImpactSparkRenderer.sharedMaterial != null) {
                            sparkMat = SaveOrUpdateMaterialCopy(ma.ImpactSparkRenderer.sharedMaterial, sparkMatPath, overwrite);
                            float sparkBaseHdr = palette.HasValue ? palette.Value.HdrIntensity : 1f;
                            SetFloatIfExists(sparkMat, "_HdrIntensity", sparkBaseHdr * sparkHdrMul);
                            SetVectorIfExists(sparkMat, "_CustomParams", impactSparkCustomParams);
                        } else {
                            string sparkShaderKey = !string.IsNullOrEmpty(ma.ResolvedImpactShockwaveCustomShaderKey)
                                ? ma.ResolvedImpactShockwaveCustomShaderKey
                                : ma.ResolvedCustomShaderKey;
                            sparkMat = CreateAndSaveBakedMaterial(
                                sparkShaderKey,
                                BlendModeKind.Additive,
                                impactSparkCustomParams,
                                sparkMatPath,
                                in palette,
                                1f,
                                sparkHdrMul,
                                overwrite);
                        }

                        if (impactSpec.HasSparkExplicitColor) {
                            SetColorIfExists(sparkMat, "_MidColor", impactSpec.SparkExplicitColor);
                        } else if (palette.HasValue) {
                            SetColorIfExists(sparkMat, "_MidColor", palette.Value.GetRoleColor(impactSpec.SparkColorRole));
                        }

                        SetFloatIfExists(sparkMat, "_Softness", 1.4f);
                        SetFloatIfExists(sparkMat, "_DepthFadeDistance", 0.2f);
                        EditorUtility.SetDirty(sparkMat);
                        ma.ImpactSparkRenderer.sharedMaterial = sparkMat;
                        result.MaterialAssetPaths.Add(sparkMatPath);
                    }
                }

                savedRibbonMeshes.Add(savedRibbonMesh);

                TrackArraySpec clonedSpec = CloneTrackArraySpec(spec);
                animator.AddMeshArrayTrack(new BakedMeshArrayTrack {
                    Name = spec.Name,
                    ContainerTransform = containerGo.transform,
                    SharedMaterial = mat,
                    HasCustomShader = hasCustomShader,
                    ElementTransforms = elemTransforms,
                    ElementRenderers = elemRenderers,
                    CapSharedMaterial = capMat,
                    CapHasCustomShader = capHasCustomShader,
                    CapElementTransforms = capTransforms,
                    CapElementRenderers = capRenderers,
                    RibbonTransform = ribbonTransform,
                    RibbonMeshFilter = ribbonMeshFilter,
                    RibbonRenderer = ribbonRenderer,
                    ItemRibbonHasCustomShader = ribbonHasCustomShader,
                    ImpactEvents = ma.ImpactEvents != null ? (ArrayItemImpactEvent[])ma.ImpactEvents.Clone() : null,
                    ImpactShockwaveTransforms = impactShockTransforms,
                    ImpactShockwaveRenderers = impactShockRenderers,
                    ImpactShockwaveHasCustomShader = impactShockHasCustomShader,
                    ImpactShockwaveSharedMaterial = impactShockMat,
                    ImpactSparkSystem = ma.ImpactSparkSystem,
                    ImpactSparkRenderer = ma.ImpactSparkRenderer,
                    ImpactSparkHasCustomShader = impactSparkHasCustomShader,
                    ImpactSparkCustomShaderParams = impactSparkCustomParams,
                    ImpactLightPool = ma.ImpactLightPool,
                    LocalMeshBounds = meshAsset.bounds,
                    VariantLocalMeshBounds = variantLocalBounds,
                    TrackSalt = ma.TrackSalt,
                    ParentMotionIndex = ma.ParentMotionIndex,
                    CustomShapeTexture = customShapeTex,
                    CustomShape2Texture = customShape2Tex,
                    Spec = clonedSpec
                });
            }

            return savedRibbonMeshes;
        }

        private static TrackArraySpec CloneTrackArraySpec(TrackArraySpec src) {
            return new TrackArraySpec {
                Name = src.Name,
                ParentMotionName = src.ParentMotionName,
                Socket = src.Socket,
                Count = src.Count,
                Shape = src.Shape,
                CustomMesh3DName = src.CustomMesh3DName,
                CustomMesh3DVariants = src.CustomMesh3DVariants != null
                    ? (string[])src.CustomMesh3DVariants.Clone()
                    : null,
                MeshVariantMode = src.MeshVariantMode,
                SourceMeshAxis = src.SourceMeshAxis,
                HasExplicitSourceMeshAxis = src.HasExplicitSourceMeshAxis,
                UsePlanarQuad = src.UsePlanarQuad,
                UseVerticalQuad = src.UseVerticalQuad,
                RequireCustomMesh3D = src.RequireCustomMesh3D,
                CustomShapeName = src.CustomShapeName,
                ShapeAccentStrength = src.ShapeAccentStrength,
                CustomShape2Name = src.CustomShape2Name,
                Shape2AccentStrength = src.Shape2AccentStrength,
                UvWrapMode = src.UvWrapMode,
                UvTiling = src.UvTiling,
                UvScrollSpeed = src.UvScrollSpeed,
                UvSwirlOrWarp = src.UvSwirlOrWarp,
                CustomShaderName = src.CustomShaderName,
                CustomShaderBlendMode = src.CustomShaderBlendMode,
                CustomShaderParams = src.CustomShaderParams,
                ColorRole = src.ColorRole,
                HasExplicitColor = src.HasExplicitColor,
                ExplicitColor = src.ExplicitColor,
                ColorHdrMultiplier = src.ColorHdrMultiplier,
                HasExplicitColorRole = src.HasExplicitColorRole,
                PerItemColorMode = src.PerItemColorMode,
                PerItemColorGradient = CloneGradientOrNull(src.PerItemColorGradient),
                PerItemPaletteStops = src.PerItemPaletteStops != null
                    ? (PaletteColorRole[])src.PerItemPaletteStops.Clone()
                    : null,
                LayoutKind = src.LayoutKind,
                LineStart = src.LineStart,
                LineEnd = src.LineEnd,
                BilateralPairs = src.BilateralPairs,
                BilateralHalfWidth = src.BilateralHalfWidth,
                BilateralOutwardYawDeg = src.BilateralOutwardYawDeg,
                BilateralOutwardRollDeg = src.BilateralOutwardRollDeg,
                LayoutCenter = src.LayoutCenter,
                LayoutRadius = src.LayoutRadius,
                ArcStartDegrees = src.ArcStartDegrees,
                ArcSweepDegrees = src.ArcSweepDegrees,
                ShellRadiusMin = src.ShellRadiusMin,
                ShellRadiusMax = src.ShellRadiusMax,
                ShellHeightMin = src.ShellHeightMin,
                ShellHeightMax = src.ShellHeightMax,
                ShellAzimuthJitterRad = src.ShellAzimuthJitterRad,
                ShellMinElevationDeg = src.ShellMinElevationDeg,
                ShellMaxElevationDeg = src.ShellMaxElevationDeg,
                GridCols = src.GridCols,
                GridRows = src.GridRows,
                GridSizeXZ = src.GridSizeXZ,
                RingRadii = src.RingRadii != null ? (float[])src.RingRadii.Clone() : null,
                RingCounts = src.RingCounts != null ? (int[])src.RingCounts.Clone() : null,
                RingStaggerPerRingDeg = src.RingStaggerPerRingDeg,
                ScatterMinRadius = src.ScatterMinRadius,
                ScatterMaxRadius = src.ScatterMaxRadius,
                ScatterMinSpacing = src.ScatterMinSpacing,
                SplineWaypoints = src.SplineWaypoints != null ? (Vector3[])src.SplineWaypoints.Clone() : null,
                SplineClosed = src.SplineClosed,
                FlowAlongSplineEnabled = src.FlowAlongSplineEnabled,
                FlowAlongSplineSpeed = src.FlowAlongSplineSpeed,
                FlowAlignToTangent = src.FlowAlignToTangent,
                OrientationMode = src.OrientationMode,
                FaceTargetPoint = src.FaceTargetPoint,
                FacePointFlattenY = src.FacePointFlattenY,
                StaggerDelay = src.StaggerDelay,
                ItemDuration = src.ItemDuration,
                ReverseStagger = src.ReverseStagger,
                StaggerTotalSpan = src.StaggerTotalSpan,
                StaggerPower = src.StaggerPower,
                HasCustomStaggerPower = src.HasCustomStaggerPower,
                StaggerDistributionCurve = CloneCurveOrNull(src.StaggerDistributionCurve),
                HasPhaseWave = src.HasPhaseWave,
                PhaseWaveFreq = src.PhaseWaveFreq,
                PhaseWaveAmp = src.PhaseWaveAmp,
                PhaseWaveAxis = src.PhaseWaveAxis,
                PhaseWaveModulateScale = src.PhaseWaveModulateScale,
                PhaseWaveSpatialCycles = src.PhaseWaveSpatialCycles,
                PhaseWaveOffsetRad = src.PhaseWaveOffsetRad,
                HasPeakHoldCap = src.HasPeakHoldCap,
                PeakHoldCapHeightOffset = src.PeakHoldCapHeightOffset,
                PeakHoldCapFallSpeed = src.PeakHoldCapFallSpeed,
                PeakHoldCapColor = src.PeakHoldCapColor,
                PeakHoldCapThickness = src.PeakHoldCapThickness,
                PeakHoldCapCustomShaderName = src.PeakHoldCapCustomShaderName,
                PeakHoldCapCustomBlendMode = src.PeakHoldCapCustomBlendMode,
                HasTargetConverge = src.HasTargetConverge,
                TargetConvergePoint = src.TargetConvergePoint,
                TargetConvergeSpreadRadius = src.TargetConvergeSpreadRadius,
                TargetConvergeCurve = CloneCurveOrNull(src.TargetConvergeCurve),
                TargetConvergeAlignToFlight = src.TargetConvergeAlignToFlight,
                HasBezierConverge = src.HasBezierConverge,
                BezierArcLateralSpread = src.BezierArcLateralSpread,
                BezierArcVerticalLift = src.BezierArcVerticalLift,
                MatchBezierLaunchOrientation = src.MatchBezierLaunchOrientation,
                RngSeedSourceTrackName = src.RngSeedSourceTrackName,
                HasItemRibbonTrail = src.HasItemRibbonTrail,
                ItemRibbonHeadWidth = src.ItemRibbonHeadWidth,
                ItemRibbonTailWidth = src.ItemRibbonTailWidth,
                ItemRibbonTrailFraction = src.ItemRibbonTrailFraction,
                ItemRibbonColorRole = src.ItemRibbonColorRole,
                HasItemRibbonExplicitColor = src.HasItemRibbonExplicitColor,
                ItemRibbonExplicitColor = src.ItemRibbonExplicitColor,
                ItemRibbonExplicitHdrMultiplier = src.ItemRibbonExplicitHdrMultiplier,
                ItemRibbonHdrMultiplier = src.ItemRibbonHdrMultiplier,
                ItemRibbonAlpha = src.ItemRibbonAlpha,
                ItemRibbonTailFadePower = src.ItemRibbonTailFadePower,
                ItemRibbonGeometryMode = src.ItemRibbonGeometryMode,
                ItemRibbonSamplesPerItem = src.ItemRibbonSamplesPerItem,
                ItemRibbonScrollSpeed = src.ItemRibbonScrollSpeed,
                ItemRibbonNoiseScale = src.ItemRibbonNoiseScale,
                ItemRibbonErosion = src.ItemRibbonErosion,
                ItemRibbonCustomShaderName = src.ItemRibbonCustomShaderName,
                ItemRibbonCustomBlendMode = src.ItemRibbonCustomBlendMode,
                ItemRibbonCustomShaderParams = src.ItemRibbonCustomShaderParams,
                ItemImpact = CloneItemImpactSpec(src.ItemImpact),
                PerItemJitterPos = src.PerItemJitterPos,
                PerItemJitterRot = src.PerItemJitterRot,
                PerItemRotationOffset = src.PerItemRotationOffset,
                PerItemRotationStep = src.PerItemRotationStep,
                PerItemScaleRampCurve = CloneCurveOrNull(src.PerItemScaleRampCurve),
                HasPerItemScaleRange = src.HasPerItemScaleRange,
                PerItemScaleMin = src.PerItemScaleMin,
                PerItemScaleMax = src.PerItemScaleMax,
                PerItemHeroEveryN = src.PerItemHeroEveryN,
                PerItemHeroScaleMult = src.PerItemHeroScaleMult,
                HasPerItemPitchTiltRange = src.HasPerItemPitchTiltRange,
                PerItemPitchTiltMinDeg = src.PerItemPitchTiltMinDeg,
                PerItemPitchTiltMaxDeg = src.PerItemPitchTiltMaxDeg,
                PerItemTravelOffset = src.PerItemTravelOffset,
                PerItemTravelCurve = CloneCurveOrNull(src.PerItemTravelCurve),
                PerItemTravelSpace = src.PerItemTravelSpace,
                LocalOffset = src.LocalOffset,
                LocalRotationEuler = src.LocalRotationEuler,
                AngularVelocityEuler = src.AngularVelocityEuler,
                BaseScale3D = src.BaseScale3D,
                PivotOffset = src.PivotOffset,
                ConeTopRatio = src.ConeTopRatio,
                TorusTubeRatio = src.TorusTubeRatio,
                StartTime = src.StartTime,
                Duration = src.Duration,
                Looping = src.Looping,
                AftermathTailDuration = src.AftermathTailDuration,
                AftermathSinkIntoGround = src.AftermathSinkIntoGround,
                AftermathRumbleLeadInSeconds = src.AftermathRumbleLeadInSeconds,
                AftermathRumbleAmplitudeXZ = src.AftermathRumbleAmplitudeXZ,
                AftermathRumbleFrequencyHz = src.AftermathRumbleFrequencyHz,
                SnapToFloor = src.SnapToFloor,
                HideOnStopEmitting = src.HideOnStopEmitting,
                ShadowCasting = src.ShadowCasting,
                ReceiveShadows = src.ReceiveShadows,
                FresnelPower = src.FresnelPower,
                ScrollSpeedU = src.ScrollSpeedU,
                ScrollSpeedV = src.ScrollSpeedV,
                NoiseScale = src.NoiseScale,
                ErosionAmount = src.ErosionAmount,
                DepthFadeDistance = src.DepthFadeDistance,
                FlowStrength = src.FlowStrength,
                FlowSpeed = src.FlowSpeed,
                DarkCoreContrast = src.DarkCoreContrast,
                TwoSided = src.TwoSided,
                ZWriteOverride = src.ZWriteOverride,
                ChargeSpinBoost = src.ChargeSpinBoost,
                ChargeScaleBoost = src.ChargeScaleBoost,
                ChargeHdrBoost = src.ChargeHdrBoost,
                Alpha = src.Alpha,
                HdrMultiplier = src.HdrMultiplier,
                ScaleCurve = CloneCurve(src.ScaleCurve),
                ScaleCurveX = CloneCurveOrNull(src.ScaleCurveX),
                ScaleCurveY = CloneCurveOrNull(src.ScaleCurveY),
                ScaleCurveZ = CloneCurveOrNull(src.ScaleCurveZ),
                RotationCurveX = CloneCurveOrNull(src.RotationCurveX),
                RotationCurveY = CloneCurveOrNull(src.RotationCurveY),
                RotationCurveZ = CloneCurveOrNull(src.RotationCurveZ),
                AlphaCurve = CloneCurve(src.AlphaCurve),
                SweepProgressCurve = CloneCurveOrNull(src.SweepProgressCurve),
                TailProgressCurve = CloneCurveOrNull(src.TailProgressCurve),
                SweepSoftness = src.SweepSoftness,
                RevealClipAxis = src.RevealClipAxis
            };
        }

        private static ArrayItemImpactSpec CloneItemImpactSpec(ArrayItemImpactSpec src) {
            if (src == null) {
                return null;
            }

            return new ArrayItemImpactSpec {
                Enabled = src.Enabled,
                ChargePerImpact = src.ChargePerImpact,
                ChargeRiseSeconds = src.ChargeRiseSeconds,
                SpawnShockwave = src.SpawnShockwave,
                ShockwaveRadius = src.ShockwaveRadius,
                ShockwaveStartScale = src.ShockwaveStartScale,
                ShockwaveDuration = src.ShockwaveDuration,
                ShockwaveElevation = src.ShockwaveElevation,
                ShockwaveCustomShaderName = src.ShockwaveCustomShaderName,
                ShockwaveCustomBlendMode = src.ShockwaveCustomBlendMode,
                ShockwaveCustomParams = src.ShockwaveCustomParams,
                ShockwaveColorRole = src.ShockwaveColorRole,
                HasShockwaveExplicitColor = src.HasShockwaveExplicitColor,
                ShockwaveExplicitColor = src.ShockwaveExplicitColor,
                ShockwaveExplicitHdrMultiplier = src.ShockwaveExplicitHdrMultiplier,
                ShockwaveHdrMultiplier = src.ShockwaveHdrMultiplier,
                ShockwaveAlpha = src.ShockwaveAlpha,
                SpawnSparks = src.SpawnSparks,
                SparksPerImpact = src.SparksPerImpact,
                SparkSpeedMin = src.SparkSpeedMin,
                SparkSpeedMax = src.SparkSpeedMax,
                SparkLifetimeMin = src.SparkLifetimeMin,
                SparkLifetimeMax = src.SparkLifetimeMax,
                SparkSizeMin = src.SparkSizeMin,
                SparkSizeMax = src.SparkSizeMax,
                SparkGravity = src.SparkGravity,
                SparkDrag = src.SparkDrag,
                SparkFloorBounce = src.SparkFloorBounce,
                SparkBounceFactor = src.SparkBounceFactor,
                SparkDampenFactor = src.SparkDampenFactor,
                SparkColorRole = src.SparkColorRole,
                HasSparkExplicitColor = src.HasSparkExplicitColor,
                SparkExplicitColor = src.SparkExplicitColor,
                SparkExplicitHdrMultiplier = src.SparkExplicitHdrMultiplier,
                SparkHdrMultiplier = src.SparkHdrMultiplier,
                SparkCustomShaderName = src.SparkCustomShaderName,
                SparkCustomBlendMode = src.SparkCustomBlendMode,
                PulseLight = src.PulseLight,
                LightPeakIntensity = src.LightPeakIntensity,
                LightRange = src.LightRange,
                LightDuration = src.LightDuration,
                LightHeightOffset = src.LightHeightOffset,
                LightColorRole = src.LightColorRole,
                HasLightExplicitColor = src.HasLightExplicitColor,
                LightExplicitColor = src.LightExplicitColor,
                CameraShakeAmplitude = src.CameraShakeAmplitude,
                CameraShakeDuration = src.CameraShakeDuration,
                BloomIntensityBoost = src.BloomIntensityBoost,
                BloomDuration = src.BloomDuration,
                EmitAudioCue = src.EmitAudioCue,
                AudioCategory = src.AudioCategory,
                AudioVolume = src.AudioVolume,
                EventTag = src.EventTag
            };
        }

        private static List<Mesh> BakeBoundMeshShells(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var shells = compiled.CompiledBoundMeshShells;
            var savedMeshes = new List<Mesh>(shells.Count);
            for (int i = 0; i < shells.Count; i++) {
                FxCompiledBoundMeshShell sh = shells[i];
                BoundMeshShellSpec spec = sh.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_boundshell_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_boundshell_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "BoundMeshShell", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "BoundMeshShell", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(sh.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    sh.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(spec.ColorRole));
                }

                SetFloatIfExists(mat, "_FresnelPower", spec.FresnelPower);
                SetFloatIfExists(mat, "_ScrollSpeedU", spec.ScrollSpeedU);
                SetFloatIfExists(mat, "_ScrollSpeed", spec.ScrollSpeedV);
                SetFloatIfExists(mat, "_NoiseScale", spec.NoiseScale);
                SetFloatIfExists(mat, "_ErosionAmount", spec.ErosionAmount);
                SetFloatIfExists(mat, "_DepthFadeDistance", spec.DepthFadeDistance);
                SetFloatIfExists(mat, "_FlowStrength", spec.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", spec.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                SetFloatIfExists(mat, "_CullMode", spec.TwoSided ? 0f : 2f);
                SetFloatIfExists(mat, "_UvWrapMode", (float)spec.UvWrapMode);
                SetVectorIfExists(
                    mat,
                    "_UvTilingScroll",
                    new Vector4(spec.UvTiling.x, spec.UvTiling.y, spec.UvScrollSpeed.x, spec.UvScrollSpeed.y));
                SetFloatIfExists(mat, "_UvSwirlWarp", spec.UvSwirlOrWarp);
                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f);
                SetFloatIfExists(mat, "_UvClipAxis", (float)spec.RevealClipAxis);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh fallbackAsset = SaveClonedMeshAsset(sh.FallbackMesh, meshPath, overwrite);
                sh.MeshFilter.sharedMesh = fallbackAsset;
                sh.Renderer.sharedMaterial = mat;
                sh.Renderer.shadowCastingMode = spec.ShadowCasting;
                sh.Renderer.receiveShadows = spec.ReceiveShadows;

                savedMeshes.Add(fallbackAsset);
                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddBoundMeshShellTrack(new BakedBoundMeshShellTrack {
                    Name = spec.Name,
                    Transform = sh.Transform,
                    MeshFilter = sh.MeshFilter,
                    Renderer = sh.Renderer,
                    FallbackMesh = fallbackAsset,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    UvWrapMode = spec.UvWrapMode,
                    UvTiling = spec.UvTiling,
                    UvScrollSpeed = spec.UvScrollSpeed,
                    UvSwirlOrWarp = spec.UvSwirlOrWarp,
                    ShellExtrude = spec.ShellExtrude,
                    ExtrudeCurve = CloneCurveOrNull(spec.ExtrudeCurve),
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    AftermathTailDuration = spec.AftermathTailDuration,
                    AftermathSinkIntoGround = spec.AftermathSinkIntoGround,
                    FresnelPower = spec.FresnelPower,
                    ScrollSpeedU = spec.ScrollSpeedU,
                    ScrollSpeedV = spec.ScrollSpeedV,
                    NoiseScale = spec.NoiseScale,
                    ErosionAmount = spec.ErosionAmount,
                    DepthFadeDistance = spec.DepthFadeDistance,
                    FlowStrength = spec.FlowStrength,
                    FlowSpeed = spec.FlowSpeed,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    TwoSided = spec.TwoSided,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    PivotOffset = spec.PivotOffset,
                    ScaleCurve = CloneCurve(spec.ScaleCurve),
                    ScaleCurveX = CloneCurveOrNull(spec.ScaleCurveX),
                    ScaleCurveY = CloneCurveOrNull(spec.ScaleCurveY),
                    ScaleCurveZ = CloneCurveOrNull(spec.ScaleCurveZ),
                    RotationCurveX = CloneCurveOrNull(spec.RotationCurveX),
                    RotationCurveY = CloneCurveOrNull(spec.RotationCurveY),
                    RotationCurveZ = CloneCurveOrNull(spec.RotationCurveZ),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    SweepProgressCurve = CloneCurveOrNull(spec.SweepProgressCurve),
                    TailProgressCurve = CloneCurveOrNull(spec.TailProgressCurve),
                    SweepSoftness = spec.SweepSoftness,
                    RevealClipAxis = spec.RevealClipAxis,
                    ParentMotionIndex = sh.ParentMotionIndex,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false
                });
            }

            return savedMeshes;
        }

        private static void BakeGpuFields(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            string meshesFolder,
            bool overwrite,
            FxBakeResult result) {
            var gpuFields = compiled.CompiledGpuFields;
            for (int i = 0; i < gpuFields.Count; i++) {
                FxCompiledGpuField gf = gpuFields[i];
                GpuFieldSpec spec = gf.Spec;
                string itemToken = SanitizeAssetToken(spec.Name);
                string matPath = $"{materialsFolder}/{fxToken}_gpufield_{i}_{itemToken}.mat";
                string meshPath = $"{meshesFolder}/{fxToken}_gpufield_{i}_{itemToken}.asset";
                Texture2D customShapeTex = ResolveBakedShapeTexture(spec.CustomShapeName, bakedTextures, "GpuField", spec.Name);
                Texture2D customShape2Tex = ResolveBakedShapeTexture(spec.CustomShape2Name, bakedTextures, "GpuField", spec.Name);
                bool hasCustomShader = !string.IsNullOrEmpty(gf.ResolvedCustomShaderKey);

                Material mat = CreateAndSaveBakedMaterial(
                    gf.ResolvedCustomShaderKey,
                    spec.CustomShaderBlendMode,
                    spec.CustomShaderParams,
                    matPath,
                    in palette,
                    spec.Alpha,
                    spec.HdrMultiplier,
                    overwrite);
                if (spec.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", spec.ExplicitColor);
                    SetColorIfExists(mat, "_GroundTint", spec.ExplicitColor);
                } else if (palette.HasValue && spec.ColorRole != PaletteColorRole.White) {
                    Color roleColor = palette.Value.GetRoleColor(spec.ColorRole);
                    SetColorIfExists(mat, "_MidColor", roleColor);
                    if (spec.ColorRole != PaletteColorRole.GroundTint) {
                        SetColorIfExists(mat, "_GroundTint", roleColor);
                    }
                }

                float safeDur = Mathf.Max(0.01f, spec.Duration);
                SetVectorIfExists(mat, "_FxDimensions", new Vector4(spec.StartTime, safeDur, spec.Count, compiled.Blueprint.Scale));
                SetFloatIfExists(mat, "_Softness", spec.Softness);
                SetFloatIfExists(mat, "_DepthFadeDistance", spec.DepthFadeDistance);
                SetFloatIfExists(mat, "_DarkCoreContrast", spec.DarkCoreContrast);
                SetFloatIfExists(mat, "_AlphaCutoff", spec.AlphaCutoff);
                SetFloatIfExists(mat, "_CullMode", spec.TwoSided ? 0f : 2f);
                if (spec.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", spec.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, spec.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, customShape2Tex, spec.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                Mesh meshAsset = SaveClonedMeshAsset(gf.MeshFilter.sharedMesh, meshPath, overwrite);
                gf.MeshFilter.sharedMesh = meshAsset;
                gf.Renderer.sharedMaterial = mat;
                gf.Renderer.localBounds = gf.LocalBounds;

                result.MaterialAssetPaths.Add(matPath);
                result.MeshAssetPaths.Add(meshPath);

                animator.AddGpuFieldTrack(new BakedGpuFieldTrack {
                    Name = spec.Name,
                    Transform = gf.Transform,
                    MeshFilter = gf.MeshFilter,
                    Renderer = gf.Renderer,
                    Socket = spec.Socket,
                    ColorRole = spec.ColorRole,
                    HasExplicitColor = spec.HasExplicitColor,
                    ExplicitColor = spec.ExplicitColor,
                    ColorHdrMultiplier = spec.ColorHdrMultiplier,
                    ParticleCount = spec.Count,
                    LocalBounds = gf.LocalBounds,
                    LocalOffset = spec.LocalOffset,
                    LocalRotationEuler = spec.LocalRotationEuler,
                    StartTime = spec.StartTime,
                    Duration = spec.Duration,
                    Looping = spec.Looping,
                    AftermathTailDuration = spec.AftermathTailDuration,
                    HideOnStopEmitting = spec.HideOnStopEmitting,
                    AllowSubGround = spec.AllowSubGround,
                    Alpha = spec.Alpha,
                    HdrMultiplier = spec.HdrMultiplier,
                    Softness = spec.Softness,
                    DepthFadeDistance = spec.DepthFadeDistance,
                    DarkCoreContrast = spec.DarkCoreContrast,
                    AlphaCutoff = spec.AlphaCutoff,
                    TwoSided = spec.TwoSided,
                    ChargeHdrBoost = spec.ChargeHdrBoost,
                    ScaleCurve = CloneCurve(spec.ScaleCurve),
                    AlphaCurve = CloneCurve(spec.AlphaCurve),
                    ParentMotionIndex = gf.ParentMotionIndex,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = spec.ShapeAccentStrength,
                    CustomShape2Texture = customShape2Tex,
                    Shape2AccentStrength = spec.Shape2AccentStrength,
                    HasCustomShader = hasCustomShader,
                    CustomShaderParams = spec.CustomShaderParams,
                    HasZWriteOverride = spec.ZWriteOverride.HasValue,
                    ZWrite = spec.ZWriteOverride ?? false
                });
            }
        }

        private static void BakeOuterShells(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            Dictionary<string, Texture2D> bakedTextures,
            List<Mesh> shieldMeshes,
            List<Mesh> mesh3DMeshes,
            List<Mesh> boundMeshAssets,
            in FxPalette? palette,
            string fxToken,
            string materialsFolder,
            bool overwrite,
            FxBakeResult result) {
            var shells = compiled.CompiledOuterShells;
            for (int i = 0; i < shells.Count; i++) {
                FxCompiledOuterShell os = shells[i];
                string itemToken = SanitizeAssetToken(os.Name);
                string matPath = $"{materialsFolder}/{fxToken}_outershell_{i}_{itemToken}.mat";
                Texture2D customShapeTex = ResolveBakedShapeTexture(os.CustomShapeName, bakedTextures, "OuterShell", os.Name);

                ParentShellBakeParams p = ResolveParentShellSettings(
                    compiled,
                    os,
                    shieldMeshes,
                    mesh3DMeshes,
                    boundMeshAssets,
                    bakedTextures);

                float alphaMul = os.IsEcho && os.EchoSpec != null
                    ? os.EchoSpec.StartAlpha
                    : (os.ShellSpec != null ? os.ShellSpec.AlphaMultiplier : 0.35f);
                float shellFresnel = !os.IsEcho && os.ShellSpec != null
                    ? os.ShellSpec.FresnelPower
                    : p.FresnelPower;
                float shellExtrude = !os.IsEcho && os.ShellSpec != null
                    ? os.ShellSpec.ExtrudeMeters
                    : 0f;

                Material mat = CreateAndSaveBakedMaterial(
                    p.ResolvedCustomShaderKey,
                    p.CustomShaderBlendMode,
                    p.CustomShaderParams,
                    matPath,
                    in palette,
                    alphaMul,
                    p.HdrMultiplier,
                    overwrite);
                if (os.HasExplicitColor) {
                    SetColorIfExists(mat, "_MidColor", os.ExplicitColor);
                } else if (palette.HasValue && os.ColorRole != PaletteColorRole.White) {
                    SetColorIfExists(mat, "_MidColor", palette.Value.GetRoleColor(os.ColorRole));
                }

                SetFloatIfExists(mat, "_FresnelPower", shellFresnel);
                SetFloatIfExists(mat, "_ScrollSpeedU", p.ScrollSpeedU);
                SetFloatIfExists(mat, "_ScrollSpeed", p.ScrollSpeedV);
                SetFloatIfExists(mat, "_NoiseScale", p.NoiseScale);
                SetFloatIfExists(mat, "_ErosionAmount", p.ErosionAmount);
                SetFloatIfExists(mat, "_DepthFadeDistance", p.DepthFadeDistance);
                SetFloatIfExists(mat, "_FlowStrength", p.FlowStrength);
                SetFloatIfExists(mat, "_FlowSpeed", p.FlowSpeed);
                SetFloatIfExists(mat, "_DarkCoreContrast", p.DarkCoreContrast);
                SetFloatIfExists(mat, "_CullMode", p.TwoSided ? 0f : 2f);
                SetFloatIfExists(mat, "_UvWrapMode", (float)p.UvWrapMode);
                SetVectorIfExists(
                    mat,
                    "_UvTilingScroll",
                    new Vector4(p.UvTiling.x, p.UvTiling.y, p.UvScrollSpeed.x, p.UvScrollSpeed.y));
                SetFloatIfExists(mat, "_UvSwirlWarp", p.UvSwirlOrWarp);
                SetFloatIfExists(mat, "_SweepStart", 0f);
                SetFloatIfExists(mat, "_SweepEnd", 1f);
                SetFloatIfExists(mat, "_SweepSoftness", p.SweepSoftness > 1e-4f ? p.SweepSoftness : 0.06f);
                SetFloatIfExists(mat, "_UvClipAxis", (float)p.RevealClipAxis);
                if (p.ZWriteOverride.HasValue) {
                    SetFloatIfExists(mat, "_ZWrite", p.ZWriteOverride.Value ? 1f : 0f);
                }

                ApplyCustomShapeToMaterial(mat, customShapeTex, p.ShapeAccentStrength);
                ApplyCustomShape2ToMaterial(mat, p.CustomShape2Texture, p.Shape2AccentStrength);
                EditorUtility.SetDirty(mat);

                if (os.MeshFilter != null && p.MeshAsset != null) {
                    os.MeshFilter.sharedMesh = p.MeshAsset;
                }

                if (os.Renderer != null) {
                    os.Renderer.sharedMaterial = mat;
                }

                result.MaterialAssetPaths.Add(matPath);
                animator.AddOuterShellTrack(new BakedOuterShellTrack {
                    Name = os.Name,
                    Transform = os.Transform,
                    MeshFilter = os.MeshFilter,
                    Renderer = os.Renderer,
                    ParentKind = os.ParentKind,
                    ParentIndex = os.ParentIndex,
                    IsEcho = os.IsEcho,
                    EchoIndex = os.EchoIndex,
                    ScaleMultiplier = os.ShellSpec != null ? os.ShellSpec.ScaleMultiplier : 1f,
                    AlphaMultiplier = os.ShellSpec != null ? os.ShellSpec.AlphaMultiplier : 1f,
                    FresnelPower = shellFresnel,
                    ExtrudeMeters = shellExtrude,
                    EchoCount = os.EchoSpec != null ? os.EchoSpec.EchoCount : 0,
                    EchoIntervalSeconds = os.EchoSpec != null ? os.EchoSpec.IntervalSeconds : 0.35f,
                    EchoEndScaleMultiplier = os.EchoSpec != null ? os.EchoSpec.EndScaleMultiplier : 1.35f,
                    EchoStartAlpha = os.EchoSpec != null ? os.EchoSpec.StartAlpha : 0.45f,
                    ColorRole = os.ColorRole,
                    HasExplicitColor = os.HasExplicitColor,
                    ExplicitColor = os.ExplicitColor,
                    ColorHdrMultiplier = os.ColorHdrMultiplier,
                    UvWrapMode = p.UvWrapMode,
                    UvTiling = p.UvTiling,
                    UvScrollSpeed = p.UvScrollSpeed,
                    UvSwirlOrWarp = p.UvSwirlOrWarp,
                    CustomShapeTexture = customShapeTex,
                    ShapeAccentStrength = p.ShapeAccentStrength,
                    CustomShape2Texture = p.CustomShape2Texture,
                    Shape2AccentStrength = p.Shape2AccentStrength,
                    HdrMultiplier = p.HdrMultiplier,
                    TwoSided = p.TwoSided,
                    HasCustomShader = p.HasCustomShader,
                    CustomShaderParams = p.CustomShaderParams,
                    HasZWriteOverride = p.ZWriteOverride.HasValue,
                    ZWrite = p.ZWriteOverride ?? false
                });
            }
        }

        private static ParentShellBakeParams ResolveParentShellSettings(
            FxCompiledInstance compiled,
            FxCompiledOuterShell os,
            List<Mesh> shieldMeshes,
            List<Mesh> mesh3DMeshes,
            List<Mesh> boundMeshAssets,
            Dictionary<string, Texture2D> bakedTextures) {
            if (os.ParentKind == FxOuterShellParentKind.Shield &&
                os.ParentIndex >= 0 && os.ParentIndex < compiled.CompiledShields.Count) {
                FxCompiledShield sh = compiled.CompiledShields[os.ParentIndex];
                ShieldSpec s = sh.Spec;
                return new ParentShellBakeParams {
                    MeshAsset = os.ParentIndex < shieldMeshes.Count ? shieldMeshes[os.ParentIndex] : null,
                    UvWrapMode = s.UvWrapMode,
                    UvTiling = s.UvTiling,
                    UvScrollSpeed = s.UvScrollSpeed,
                    UvSwirlOrWarp = s.UvSwirlOrWarp,
                    ShapeAccentStrength = s.ShapeAccentStrength,
                    CustomShape2Texture = ResolveBakedShapeTexture(s.CustomShape2Name, bakedTextures, "OuterShell", os.Name),
                    Shape2AccentStrength = s.Shape2AccentStrength,
                    HdrMultiplier = s.HdrMultiplier,
                    TwoSided = false,
                    FresnelPower = s.FresnelPower,
                    ScrollSpeedU = 0.35f,
                    ScrollSpeedV = s.PulseSpeed,
                    NoiseScale = 4.0f,
                    ErosionAmount = 0.2f,
                    DepthFadeDistance = s.ContactRimWidth,
                    FlowStrength = 0f,
                    FlowSpeed = 1f,
                    DarkCoreContrast = 0f,
                    SweepSoftness = 0.06f,
                    RevealClipAxis = MeshRevealAxis.UvY,
                    HasCustomShader = !string.IsNullOrEmpty(sh.ResolvedCustomShaderKey),
                    CustomShaderBlendMode = s.CustomShaderBlendMode,
                    CustomShaderParams = s.CustomShaderParams,
                    ResolvedCustomShaderKey = sh.ResolvedCustomShaderKey,
                    ZWriteOverride = s.ZWriteOverride
                };
            }

            if (os.ParentKind == FxOuterShellParentKind.Mesh3D &&
                os.ParentIndex >= 0 && os.ParentIndex < compiled.CompiledMeshes3D.Count) {
                FxCompiledMesh3D cm = compiled.CompiledMeshes3D[os.ParentIndex];
                Mesh3DSpec m = cm.Spec;
                return new ParentShellBakeParams {
                    MeshAsset = os.ParentIndex < mesh3DMeshes.Count ? mesh3DMeshes[os.ParentIndex] : null,
                    UvWrapMode = m.UvWrapMode,
                    UvTiling = m.UvTiling,
                    UvScrollSpeed = m.UvScrollSpeed,
                    UvSwirlOrWarp = m.UvSwirlOrWarp,
                    ShapeAccentStrength = m.ShapeAccentStrength,
                    CustomShape2Texture = ResolveBakedShapeTexture(m.CustomShape2Name, bakedTextures, "OuterShell", os.Name),
                    Shape2AccentStrength = m.Shape2AccentStrength,
                    HdrMultiplier = m.HdrMultiplier,
                    TwoSided = m.TwoSided,
                    FresnelPower = m.FresnelPower,
                    ScrollSpeedU = m.ScrollSpeedU,
                    ScrollSpeedV = m.ScrollSpeedV,
                    NoiseScale = m.NoiseScale,
                    ErosionAmount = m.ErosionAmount,
                    DepthFadeDistance = m.DepthFadeDistance,
                    FlowStrength = m.FlowStrength,
                    FlowSpeed = m.FlowSpeed,
                    DarkCoreContrast = m.DarkCoreContrast,
                    SweepSoftness = m.SweepSoftness,
                    RevealClipAxis = m.RevealClipAxis,
                    HasCustomShader = !string.IsNullOrEmpty(cm.ResolvedCustomShaderKey),
                    CustomShaderBlendMode = m.CustomShaderBlendMode,
                    CustomShaderParams = m.CustomShaderParams,
                    ResolvedCustomShaderKey = cm.ResolvedCustomShaderKey,
                    ZWriteOverride = m.ZWriteOverride
                };
            }

            if (os.ParentKind == FxOuterShellParentKind.BoundMeshShell &&
                os.ParentIndex >= 0 && os.ParentIndex < compiled.CompiledBoundMeshShells.Count) {
                FxCompiledBoundMeshShell cb = compiled.CompiledBoundMeshShells[os.ParentIndex];
                BoundMeshShellSpec b = cb.Spec;
                return new ParentShellBakeParams {
                    MeshAsset = os.ParentIndex < boundMeshAssets.Count ? boundMeshAssets[os.ParentIndex] : null,
                    UvWrapMode = b.UvWrapMode,
                    UvTiling = b.UvTiling,
                    UvScrollSpeed = b.UvScrollSpeed,
                    UvSwirlOrWarp = b.UvSwirlOrWarp,
                    ShapeAccentStrength = b.ShapeAccentStrength,
                    CustomShape2Texture = ResolveBakedShapeTexture(b.CustomShape2Name, bakedTextures, "OuterShell", os.Name),
                    Shape2AccentStrength = b.Shape2AccentStrength,
                    HdrMultiplier = b.HdrMultiplier,
                    TwoSided = b.TwoSided,
                    FresnelPower = b.FresnelPower,
                    ScrollSpeedU = b.ScrollSpeedU,
                    ScrollSpeedV = b.ScrollSpeedV,
                    NoiseScale = b.NoiseScale,
                    ErosionAmount = b.ErosionAmount,
                    DepthFadeDistance = b.DepthFadeDistance,
                    FlowStrength = b.FlowStrength,
                    FlowSpeed = b.FlowSpeed,
                    DarkCoreContrast = b.DarkCoreContrast,
                    SweepSoftness = b.SweepSoftness,
                    RevealClipAxis = b.RevealClipAxis,
                    HasCustomShader = !string.IsNullOrEmpty(cb.ResolvedCustomShaderKey),
                    CustomShaderBlendMode = b.CustomShaderBlendMode,
                    CustomShaderParams = b.CustomShaderParams,
                    ResolvedCustomShaderKey = cb.ResolvedCustomShaderKey,
                    ZWriteOverride = b.ZWriteOverride
                };
            }

            return new ParentShellBakeParams {
                UvWrapMode = UvWrapMode.UvRepeat,
                UvTiling = Vector2.one,
                UvScrollSpeed = Vector2.zero,
                ShapeAccentStrength = 0.5f,
                Shape2AccentStrength = 0.5f,
                HdrMultiplier = 1f,
                FresnelPower = 2.5f,
                SweepSoftness = 0.06f,
                RevealClipAxis = MeshRevealAxis.UvY
            };
        }

        private static void BakeLights(FxCompiledInstance compiled, IsoFxBakedAnimator animator) {
            var lights = compiled.CompiledLights;
            for (int i = 0; i < lights.Count; i++) {
                FxCompiledLight l = lights[i];
                if (l.Light != null) {
                    l.Light.shadows = l.Spec.ShadowType;
                    l.Light.shadowStrength = Mathf.Clamp01(l.Spec.ShadowStrength);
                    l.Light.shadowBias = l.Spec.ShadowBias;
                    l.Light.shadowNormalBias = l.Spec.ShadowNormalBias;
                }

                animator.AddLightTrack(new BakedLightTrack {
                    Name = l.Spec.Name,
                    Light = l.Light,
                    Socket = l.Spec.Socket,
                    LocalOffset = l.Spec.LocalOffset,
                    ColorRole = l.Spec.ColorRole,
                    HasExplicitColor = l.Spec.HasExplicitColor,
                    ExplicitColor = l.Spec.ExplicitColor,
                    ColorHdrMultiplier = l.Spec.ColorHdrMultiplier,
                    PeakIntensity = l.Spec.PeakIntensity,
                    Range = l.Spec.Range,
                    StartTime = l.Spec.StartTime,
                    Duration = l.Spec.Duration,
                    HideOnStopEmitting = l.Spec.HideOnStopEmitting,
                    ChargeHdrBoost = l.Spec.ChargeHdrBoost,
                    IntensityCurve = CloneCurve(l.Spec.IntensityCurve),
                    ParentMotionIndex = l.ParentMotionIndex
                });
            }
        }

        private static void BakeActCues(FxCompiledInstance compiled, IsoFxBakedAnimator animator) {
            var cues = compiled.Blueprint.ActCues;
            for (int i = 0; i < cues.Count; i++) {
                ActCueSpec c = cues[i];
                List<ActHitEventSpec> copiedHits = null;
                if (c.AdditionalHits != null && c.AdditionalHits.Count > 0) {
                    copiedHits = new List<ActHitEventSpec>(c.AdditionalHits.Count);
                    for (int h = 0; h < c.AdditionalHits.Count; h++) {
                        copiedHits.Add(c.AdditionalHits[h]);
                    }
                }

                animator.AddActCue(new ActCueSpec {
                    Preset = c.Preset,
                    WindupDuration = c.WindupDuration,
                    HitTimestamp = c.HitTimestamp,
                    HitStopDuration = c.HitStopDuration,
                    RecoveryDuration = c.RecoveryDuration,
                    CameraShakeAmp = c.CameraShakeAmp,
                    KnockbackDistance = c.KnockbackDistance,
                    AdditionalHits = copiedHits ?? new List<ActHitEventSpec>(),
                    OpticalChromaticAmp = c.OpticalChromaticAmp,
                    OpticalVignettePulse = c.OpticalVignettePulse,
                    OpticalExposureFlash = c.OpticalExposureFlash,
                    OpticalPunchDuration = c.OpticalPunchDuration,
                    OpticalRadialSpeedlinesAmp = c.OpticalRadialSpeedlinesAmp,
                    OpticalInvertFlashDuration = c.OpticalInvertFlashDuration,
                    OpticalRadialBlurAmp = c.OpticalRadialBlurAmp,
                    OpticalChromaticSplitAmp = c.OpticalChromaticSplitAmp,
                    OpticalAnamorphicFlareAmp = c.OpticalAnamorphicFlareAmp,
                    OpticalSlashSplitAngleDeg = c.OpticalSlashSplitAngleDeg,
                    OpticalSlashSplitOffset = c.OpticalSlashSplitOffset,
                    OpticalBloomBoost = c.OpticalBloomBoost,
                    OpticalBloomThresholdDrop = c.OpticalBloomThresholdDrop,
                    OpticalFovKickDeg = c.OpticalFovKickDeg
                });
            }
        }

        private static void BakeEventCues(FxCompiledInstance compiled, IsoFxBakedAnimator animator) {
            var cues = compiled.SortedEventCues;
            for (int i = 0; i < cues.Count; i++) {
                FxEventCueSpec c = cues[i];
                animator.AddEventCue(new FxEventCueSpec {
                    Timestamp = c.Timestamp,
                    Tag = c.Tag
                });
            }
        }

        private static void BakeAudioCues(FxCompiledInstance compiled, IsoFxBakedAnimator animator) {
            var cues = compiled.SortedAudioCues;
            for (int i = 0; i < cues.Count; i++) {
                FxAudioCueSpec c = cues[i];
                animator.AddAudioCue(new FxAudioCueSpec {
                    TimeSeconds = c.TimeSeconds,
                    SfxCategory = c.SfxCategory,
                    Pitch = c.Pitch,
                    Volume = c.Volume
                });
            }
        }

        private static void BakeActorStatusTints(FxCompiledInstance compiled, IsoFxBakedAnimator animator) {
            var tints = compiled.Blueprint.ActorStatusTints;
            for (int i = 0; i < tints.Count; i++) {
                ActorStatusTintSpec t = tints[i];
                if (t == null) {
                    continue;
                }

                animator.AddActorStatusTint(new ActorStatusTintSpec {
                    TargetSocket = t.TargetSocket,
                    Role = t.Role,
                    TintColor = t.TintColor,
                    StartTime = t.StartTime,
                    Duration = t.Duration,
                    Mode = t.Mode,
                    Intensity = t.Intensity
                });
            }
        }

        private static Material CreateAndSaveBakedMaterial(
            string customShaderKey,
            BlendModeKind customBlendMode,
            Vector4 customShaderParams,
            string assetPath,
            in FxPalette? palette,
            float alpha,
            float hdrMultiplier,
            bool overwrite) {
            if (string.IsNullOrEmpty(customShaderKey)) {
                throw new FxStudioBuildException(
                    $"Cannot bake material '{assetPath}' without a resolved custom shader key.");
            }

            EnsureCanWriteAssetPath(assetPath, overwrite, "Material", projectRoot: null);

            Shader shader = CustomShaderRegistry.ResolveShaderOrThrow(customShaderKey);
            CustomShaderRegistry.ResolveBlendModes(customBlendMode, out BlendMode srcBlend, out BlendMode dstBlend);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            bool isNew = mat == null;
            if (isNew) {
                mat = new Material(shader) {
                    name = Path.GetFileNameWithoutExtension(assetPath),
                    enableInstancing = true
                };
            } else {
                var fresh = new Material(shader);
                mat.shader = shader;
                mat.CopyPropertiesFromMaterial(fresh);
                UnityEngine.Object.DestroyImmediate(fresh);
                mat.name = Path.GetFileNameWithoutExtension(assetPath);
                mat.enableInstancing = true;
            }

            SetFloatIfExists(mat, "_SrcBlend", (float)srcBlend);
            SetFloatIfExists(mat, "_DstBlend", (float)dstBlend);
            if (palette.HasValue) {
                FxPalette pal = palette.Value;
                SetColorIfExists(mat, "_CoreColor", pal.CoreHot);
                SetColorIfExists(mat, "_MidColor", pal.MidBody);
                SetColorIfExists(mat, "_EdgeColor", pal.EdgeShadow);
                SetColorIfExists(mat, "_GroundTint", pal.GroundTint);
                SetColorIfExists(mat, "_AccentCoolColor", pal.AccentCool);
                SetColorIfExists(mat, "_AccentHotColor", pal.AccentHot);
                SetFloatIfExists(mat, "_HdrIntensity", pal.HdrIntensity * hdrMultiplier);
                SetFloatIfExists(mat, "_Alpha", alpha);
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToMaterial(mat, hdrMultiplier, alpha);
            }

            SetFloatIfExists(mat, "_FloorWorldY", FxStudioPaths.DisabledFloorClipWorldY);
            SetVectorIfExists(mat, "_CustomParams", customShaderParams);
            if (customBlendMode == BlendModeKind.Opaque) {
                SetFloatIfExists(mat, "_ZWrite", 1f);
            }

            if (isNew) {
                AssetDatabase.CreateAsset(mat, assetPath);
            } else {
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

        private static Material SaveOrUpdateMaterialCopy(Material sourceMaterial, string assetPath, bool overwrite) {
            EnsureCanWriteAssetPath(assetPath, overwrite, "Material", projectRoot: null);

            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing == null) {
                var created = new Material(sourceMaterial) {
                    name = Path.GetFileNameWithoutExtension(assetPath),
                    enableInstancing = true
                };
                AssetDatabase.CreateAsset(created, assetPath);
                return created;
            }

            existing.shader = sourceMaterial.shader;
            existing.CopyPropertiesFromMaterial(sourceMaterial);
            existing.name = Path.GetFileNameWithoutExtension(assetPath);
            existing.enableInstancing = true;
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh SaveClonedMeshAsset(Mesh sourceMesh, string assetPath, bool overwrite) {
            if (sourceMesh == null) {
                throw new FxStudioBuildException($"Source procedural mesh is null for '{assetPath}'.");
            }

            EnsureCanWriteAssetPath(assetPath, overwrite, "Mesh", projectRoot: null);

            Mesh copy = UnityEngine.Object.Instantiate(sourceMesh);
            copy.hideFlags = HideFlags.None;
            copy.name = Path.GetFileNameWithoutExtension(assetPath);

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing == null) {
                AssetDatabase.CreateAsset(copy, assetPath);
                return copy;
            }

            EditorUtility.CopySerialized(copy, existing);
            existing.name = Path.GetFileNameWithoutExtension(assetPath);
            UnityEngine.Object.DestroyImmediate(copy);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void EnsureCanWriteAssetPath(string assetPath, bool overwrite, string assetKind, string projectRoot) {
            if (overwrite) {
                return;
            }

            string resolvedRoot = string.IsNullOrEmpty(projectRoot)
                ? Path.GetFullPath(Path.Combine(Application.dataPath, ".."))
                : projectRoot;
            string fullDiskPath = Path.Combine(resolvedRoot, assetPath);
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null || File.Exists(fullDiskPath)) {
                throw new FxStudioBuildException(
                    $"Cannot bake {assetKind} at '{assetPath}' because it already exists and OverwriteExisting is false.");
            }
        }

        private static void ApplyCustomShapeToMaterial(Material mat, Texture2D shapeTex, float accentStrength) {
            if (mat == null || shapeTex == null) {
                return;
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropShapeTex)) {
                mat.SetTexture(ShaderRecipeRegistry.PropShapeTex, shapeTex);
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropUseCustomShape)) {
                mat.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1.0f);
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropShapeAccentStrength)) {
                mat.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, accentStrength);
            }
        }

        private static void ApplyCustomShape2ToMaterial(Material mat, Texture2D shape2Tex, float accentStrength) {
            if (mat == null || shape2Tex == null) {
                return;
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropShapeTex2)) {
                mat.SetTexture(ShaderRecipeRegistry.PropShapeTex2, shape2Tex);
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropUseCustomShape2)) {
                mat.SetFloat(ShaderRecipeRegistry.PropUseCustomShape2, 1.0f);
            }

            if (mat.HasProperty(ShaderRecipeRegistry.PropShape2AccentStrength)) {
                mat.SetFloat(ShaderRecipeRegistry.PropShape2AccentStrength, accentStrength);
            }
        }

        private static AnimationCurve CloneCurve(AnimationCurve src) {
            return src != null ? new AnimationCurve(src.keys) : AnimationCurve.Constant(0f, 1f, 1f);
        }

        private static AnimationCurve CloneCurveOrNull(AnimationCurve src) {
            return src != null ? new AnimationCurve(src.keys) : null;
        }

        private static Gradient CloneGradientOrNull(Gradient src) {
            if (src == null) {
                return null;
            }

            var copy = new Gradient {
                mode = src.mode
            };
            copy.SetKeys(src.colorKeys, src.alphaKeys);
            return copy;
        }

        private static void SetColorIfExists(Material mat, string propName, Color val) {
            int id = Shader.PropertyToID(propName);
            if (mat.HasProperty(id)) {
                mat.SetColor(id, val);
            }
        }

        private sealed class ScriptedUniformSampleBuffer {
            public string TrackName;
            public string PropName;
            public byte Kind;
            public bool[] Seen;
            public Vector4[] Values;
            public int[] IntValues;
        }

        private static void BakeScriptedUniformsAndBloom(
            FxCompiledInstance compiled,
            IsoFxBakedAnimator animator,
            FxBakeResult result) {
            if (compiled == null || animator == null || compiled.ScriptedDefinition == null) {
                return;
            }

            float totalDur = Mathf.Max(0.05f, compiled.EffectiveTotalDuration);
            float baseDur = Mathf.Max(0.01f, compiled.EffectiveDuration);
            float rawFrameCount = totalDur * ScriptedBakeSampleRateHz;
            int desiredSamples = Mathf.CeilToInt(rawFrameCount) + 1;
            if (rawFrameCount > ScriptedBakeMaxSamples) {
                float effectiveHz = (ScriptedBakeMaxSamples - 1) / totalDur;
                string warning =
                    $"IFxScriptedFx '{compiled.Blueprint.Meta.Id}' duration ({totalDur:F2}s) exceeds the 1200-sample 60Hz bake cap ({desiredSamples} samples requested); scripted uniforms and bloom curves are downsampled to {ScriptedBakeMaxSamples} samples (~{effectiveHz:F1}Hz effective rate) and high-frequency pulses or tail detail may be clipped.";
                if (result != null) {
                    result.Warnings.Add(warning);
                }

                Debug.LogWarning($"[FxStudio.Baker] ({compiled.Blueprint.Meta.Id}) {warning}");
            }

            int sampleCount = Mathf.Clamp(desiredSamples, 2, ScriptedBakeMaxSamples);
            float[] times01 = new float[sampleCount];
            float[] bloomBoostSamples = new float[sampleCount];
            float[] thresholdDropSamples = new float[sampleCount];
            float maxBloomBoost = 0f;
            float maxThresholdDrop = 0f;
            var channels = new List<ScriptedUniformSampleBuffer>();

            for (int s = 0; s < sampleCount; s++) {
                float u01 = s / (float)(sampleCount - 1);
                times01[s] = u01;
                float elapsed = u01 * totalDur;
                float norm = Mathf.Clamp01(elapsed / baseDur);
                compiled.EvaluateNonParticleTracks(elapsed, norm);

                FxScriptContext ctx = compiled.ScriptContext;
                float boost = Mathf.Max(0f, ctx.BloomBoost);
                float drop = Mathf.Max(0f, ctx.BloomThresholdDrop);
                bloomBoostSamples[s] = boost;
                thresholdDropSamples[s] = drop;
                if (boost > maxBloomBoost) {
                    maxBloomBoost = boost;
                }

                if (drop > maxThresholdDrop) {
                    maxThresholdDrop = drop;
                }

                int writeCount = ctx.Count;
                for (int w = 0; w < writeCount; w++) {
                    string propName = ctx.PropNames[w];
                    if (string.IsNullOrEmpty(propName)) {
                        continue;
                    }

                    string trackName = ctx.TrackNames[w] ?? string.Empty;
                    byte kind = ctx.Kinds[w];
                    ScriptedUniformSampleBuffer buf = FindOrCreateUniformSampleBuffer(channels, trackName, propName, kind, sampleCount);
                    buf.Kind = kind;
                    buf.Seen[s] = true;
                    buf.Values[s] = ctx.Values[w];
                    buf.IntValues[s] = ctx.IntValues[w];
                }
            }

            compiled.EvaluateNonParticleTracks(0f, 0f);

            float[] chanX = new float[sampleCount];
            float[] chanY = channels.Count > 0 ? new float[sampleCount] : null;
            float[] chanZ = channels.Count > 0 ? new float[sampleCount] : null;
            float[] chanW = channels.Count > 0 ? new float[sampleCount] : null;

            for (int i = 0; i < channels.Count; i++) {
                ScriptedUniformSampleBuffer buf = channels[i];
                FillUnseenScriptedSamples(buf, sampleCount);

                if (buf.Kind == FxScriptContext.KindInt) {
                    AnimationCurve intCurve = BuildSteppedIntCurve(times01, buf.IntValues, sampleCount);
                    animator.AddBakedUniformBinding(new BakedUniformBinding {
                        TrackName = buf.TrackName,
                        UniformName = buf.PropName,
                        Kind = FxScriptContext.KindInt,
                        HasCurve = intCurve != null,
                        Curve = intCurve,
                        Constant = new Vector4(buf.IntValues[0], 0f, 0f, 0f),
                        IntConstant = buf.IntValues[0],
                        StartTime = 0f,
                        Duration = totalDur,
                        Multiplier = 1f
                    });
                    continue;
                }

                if (buf.Kind == FxScriptContext.KindFloat) {
                    for (int s = 0; s < sampleCount; s++) {
                        chanX[s] = buf.Values[s].x;
                    }

                    AnimationCurve floatCurve = BuildSimplifiedLinearCurve(times01, chanX, sampleCount);
                    animator.AddBakedUniformBinding(new BakedUniformBinding {
                        TrackName = buf.TrackName,
                        UniformName = buf.PropName,
                        Kind = FxScriptContext.KindFloat,
                        HasCurve = floatCurve != null,
                        Curve = floatCurve,
                        Constant = new Vector4(chanX[0], 0f, 0f, 0f),
                        StartTime = 0f,
                        Duration = totalDur,
                        Multiplier = 1f
                    });
                    continue;
                }

                for (int s = 0; s < sampleCount; s++) {
                    Vector4 v = buf.Values[s];
                    chanX[s] = v.x;
                    chanY[s] = v.y;
                    chanZ[s] = v.z;
                    chanW[s] = v.w;
                }

                AnimationCurve cx = BuildSimplifiedLinearCurve(times01, chanX, sampleCount);
                AnimationCurve cy = BuildSimplifiedLinearCurve(times01, chanY, sampleCount);
                AnimationCurve cz = BuildSimplifiedLinearCurve(times01, chanZ, sampleCount);
                AnimationCurve cw = BuildSimplifiedLinearCurve(times01, chanW, sampleCount);
                bool hasVectorCurves = cx != null || cy != null || cz != null || cw != null;

                animator.AddBakedUniformBinding(new BakedUniformBinding {
                    TrackName = buf.TrackName,
                    UniformName = buf.PropName,
                    Kind = buf.Kind,
                    HasVectorCurves = hasVectorCurves,
                    CurveX = cx,
                    CurveY = cy,
                    CurveZ = cz,
                    CurveW = cw,
                    Constant = buf.Values[0],
                    StartTime = 0f,
                    Duration = totalDur,
                    Multiplier = 1f
                });
            }

            if (maxBloomBoost > 1e-4f || maxThresholdDrop > 1e-4f) {
                AnimationCurve boostCurve = BuildSimplifiedLinearCurve(times01, bloomBoostSamples, sampleCount);
                if (boostCurve == null && maxBloomBoost > 1e-4f) {
                    boostCurve = AnimationCurve.Constant(0f, 1f, bloomBoostSamples[0]);
                }

                AnimationCurve thresholdDropCurve = BuildSimplifiedLinearCurve(times01, thresholdDropSamples, sampleCount);
                if (thresholdDropCurve == null && maxThresholdDrop > 1e-4f) {
                    thresholdDropCurve = AnimationCurve.Constant(0f, 1f, thresholdDropSamples[0]);
                }

                animator.AddBakedBloomTrack(new FxBloomTrackSpec {
                    StartTime = 0f,
                    Duration = totalDur,
                    ThresholdDrop = maxThresholdDrop,
                    IntensityBoostCurve = boostCurve,
                    ThresholdDropCurve = thresholdDropCurve
                });
            }
        }

        private static ScriptedUniformSampleBuffer FindOrCreateUniformSampleBuffer(
            List<ScriptedUniformSampleBuffer> channels,
            string trackName,
            string propName,
            byte kind,
            int sampleCount) {
            for (int i = 0; i < channels.Count; i++) {
                ScriptedUniformSampleBuffer existing = channels[i];
                if (string.Equals(existing.TrackName, trackName, StringComparison.Ordinal) &&
                    string.Equals(existing.PropName, propName, StringComparison.Ordinal)) {
                    return existing;
                }
            }

            var created = new ScriptedUniformSampleBuffer {
                TrackName = trackName,
                PropName = propName,
                Kind = kind,
                Seen = new bool[sampleCount],
                Values = new Vector4[sampleCount],
                IntValues = new int[sampleCount]
            };
            channels.Add(created);
            return created;
        }

        private static void FillUnseenScriptedSamples(ScriptedUniformSampleBuffer buf, int sampleCount) {
            // Leave unseen samples at their default zero value so conditional pulses do not back-fill or hold forever.
            for (int s = 0; s < sampleCount; s++) {
                if (!buf.Seen[s]) {
                    buf.Values[s] = Vector4.zero;
                    buf.IntValues[s] = 0;
                }
            }
        }

        private static AnimationCurve BuildSimplifiedLinearCurve(float[] times01, float[] values, int sampleCount) {
            if (sampleCount < 2) {
                return null;
            }

            float minVal = values[0];
            float maxVal = values[0];
            for (int s = 1; s < sampleCount; s++) {
                float v = values[s];
                if (v < minVal) {
                    minVal = v;
                }

                if (v > maxVal) {
                    maxVal = v;
                }
            }

            if (maxVal - minVal <= 1e-5f) {
                return null;
            }

            bool[] keep = new bool[sampleCount];
            keep[0] = true;
            keep[sampleCount - 1] = true;

            var stack = new Stack<(int start, int end)>();
            stack.Push((0, sampleCount - 1));
            while (stack.Count > 0) {
                (int start, int end) = stack.Pop();
                if (end - start <= 1) {
                    continue;
                }

                float t0 = times01[start];
                float dt = Mathf.Max(1e-6f, times01[end] - t0);
                float v0 = values[start];
                float v1 = values[end];
                float maxErr = 0f;
                int splitIdx = -1;

                for (int i = start + 1; i < end; i++) {
                    float lerpU = (times01[i] - t0) / dt;
                    float expected = Mathf.Lerp(v0, v1, lerpU);
                    float err = Mathf.Abs(values[i] - expected);
                    if (err > maxErr) {
                        maxErr = err;
                        splitIdx = i;
                    }
                }

                if (splitIdx > start && maxErr > 1e-5f) {
                    keep[splitIdx] = true;
                    stack.Push((start, splitIdx));
                    stack.Push((splitIdx, end));
                }
            }

            var kept = new List<int>(sampleCount);
            for (int s = 0; s < sampleCount; s++) {
                if (keep[s]) {
                    kept.Add(s);
                }
            }

            var keys = new Keyframe[kept.Count];
            for (int k = 0; k < kept.Count; k++) {
                int idx = kept[k];
                float inTan = 0f;
                float outTan = 0f;
                if (k > 0) {
                    int prevIdx = kept[k - 1];
                    inTan = (values[idx] - values[prevIdx]) / Mathf.Max(1e-6f, times01[idx] - times01[prevIdx]);
                }

                if (k < kept.Count - 1) {
                    int nextIdx = kept[k + 1];
                    outTan = (values[nextIdx] - values[idx]) / Mathf.Max(1e-6f, times01[nextIdx] - times01[idx]);
                }

                keys[k] = new Keyframe(times01[idx], values[idx], inTan, outTan);
            }

            return new AnimationCurve(keys);
        }

        private static AnimationCurve BuildSteppedIntCurve(float[] times01, int[] intValues, int sampleCount) {
            if (sampleCount < 2) {
                return null;
            }

            int first = intValues[0];
            bool allEqual = true;
            for (int s = 1; s < sampleCount; s++) {
                if (intValues[s] != first) {
                    allEqual = false;
                    break;
                }
            }

            if (allEqual) {
                return null;
            }

            var keys = new List<Keyframe>(sampleCount);
            int prev = first;
            keys.Add(new Keyframe(times01[0], prev, float.PositiveInfinity, float.PositiveInfinity));
            for (int s = 1; s < sampleCount; s++) {
                if (intValues[s] != prev) {
                    prev = intValues[s];
                    keys.Add(new Keyframe(times01[s], prev, float.PositiveInfinity, float.PositiveInfinity));
                }
            }

            return new AnimationCurve(keys.ToArray());
        }

        private static void SetFloatIfExists(Material mat, string propName, float val) {
            int id = Shader.PropertyToID(propName);
            if (mat.HasProperty(id)) {
                mat.SetFloat(id, val);
            }
        }

        private static void SetVectorIfExists(Material mat, string propName, Vector4 val) {
            int id = Shader.PropertyToID(propName);
            if (mat.HasProperty(id)) {
                mat.SetVector(id, val);
            }
        }

        private static void EnsureAssetFolderExists(string folderPath) {
            string clean = folderPath.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(clean)) {
                return;
            }

            string[] parts = clean.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++) {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next)) {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static string SanitizeAssetToken(string raw) {
            if (string.IsNullOrWhiteSpace(raw)) {
                return "fx";
            }

            char[] chars = raw.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++) {
                char c = chars[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) {
                    chars[i] = '_';
                }
            }

            return new string(chars);
        }
    }
}
