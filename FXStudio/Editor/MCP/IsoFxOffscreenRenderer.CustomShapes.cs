using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Staging;
using FxStudio.Shapes;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        private const string MeshDiagnosticShaderName = "FxStudio/Editor/MeshDiagnostic";
        private static readonly int PropDiagnosticMode = Shader.PropertyToID("_DiagnosticMode");
        private static readonly int PropDiagCoreColor = Shader.PropertyToID("_CoreColor");
        private static readonly int PropDiagMidColor = Shader.PropertyToID("_MidColor");
        private static readonly int PropDiagEdgeColor = Shader.PropertyToID("_EdgeColor");
        private static readonly int PropDiagFresnelPower = Shader.PropertyToID("_FresnelPower");

        private enum ShapeChannelMode {
            AlphaMask = 0,
            CoreHeatG = 1,
            AccentB = 2,
            PaletteTinted = 3
        }

        public static CaptureOutput CaptureCustomShapes(CaptureCustomShapesRequest req) {
            if (req == null) {
                throw new FxStudioBuildException("CaptureCustomShapesRequest cannot be null.");
            }

            IFxDefinition definition = ResolveDefinitionOrThrow(req.FxId);
            FxMeta meta = definition.Meta;
            uint seed = req.Seed == 0u ? 1234u : req.Seed;
            int tileSize = Mathf.Clamp(req.TileSize, 128, 512);

            var context = new FxContext(seed, palette: null, scale: 1f, isPreview: true);
            FxBlueprint bp = FxBlueprintCompiler.BuildBlueprint(definition, context);

            if (bp.CustomShapes2D.Count == 0 && bp.CustomMeshes3D.Count == 0) {
                throw new FxStudioBuildException(
                    $"FX '{meta.Id}' does not define any CustomShape2D or CustomMesh3D.");
            }

            int expectedTiles = bp.CustomShapes2D.Count * 4 + bp.CustomMeshes3D.Count * 3;
            var tiles = new List<ContactTile>(expectedTiles);
            var shapes2DMeta = new List<object>(bp.CustomShapes2D.Count);
            var meshes3DMeta = new List<object>(bp.CustomMeshes3D.Count);
            Texture2D stitched = null;

            try {
                for (int i = 0; i < bp.CustomShapes2D.Count; i++) {
                    CustomShape2DSpec shapeSpec = bp.CustomShapes2D[i];
                    AppendCustomShape2DTiles(shapeSpec, tileSize, tiles, shapes2DMeta);
                }

                if (bp.CustomMeshes3D.Count > 0) {
                    AppendCustomMesh3DTiles(bp.CustomMeshes3D, tileSize, tiles, meshes3DMeta);
                }

                int columns = bp.CustomShapes2D.Count > 0 ? 4 : 3;
                string headerTitle = $"{meta.Id}  CUSTOM SHAPES & MESHES";
                string headerSub = string.Format(
                    CultureInfo.InvariantCulture,
                    "Shapes2D={0} (Alpha / CoreHeat G / Accent B / Preview) | Meshes3D={1} (Shaded+Wire / Normals / Silhouette) | Tier={2}",
                    bp.CustomShapes2D.Count,
                    bp.CustomMeshes3D.Count,
                    meta.BudgetTier);

                stitched = ContactSheetStitcher.StitchGrid(tiles, columns, headerTitle, headerSub);
                string outPath = SavePngToRenders(stitched, meta.Id, "custom_shapes");
                string previewPath = string.Empty;
                string previewMime = string.Empty;
                if (req.AttachInlineImage) {
                    PrepareMcpPreviewImage(stitched, outPath, out previewPath, out previewMime);
                }

                return new CaptureOutput {
                    Success = true,
                    Action = "captureCustomShapes",
                    FxId = meta.Id,
                    FilePath = outPath,
                    McpPreviewPath = previewPath,
                    McpPreviewMimeType = previewMime,
                    Width = stitched.width,
                    Height = stitched.height,
                    Perspective = "DiagnosticGrid",
                    DiagnosticMode = "CustomShapes",
                    Lighting = "Studio",
                    Seed = seed,
                    Duration = meta.Duration,
                    FrameCount = tiles.Count,
                    ExtraMetadata = {
                        { "customShape2DCount", bp.CustomShapes2D.Count },
                        { "customMesh3DCount", bp.CustomMeshes3D.Count },
                        { "shapes2D", shapes2DMeta },
                        { "meshes3D", meshes3DMeta }
                    }
                };
            } finally {
                DisposeTileTextures(tiles);
                if (stitched != null) {
                    UnityEngine.Object.DestroyImmediate(stitched);
                }
            }
        }

        private static void AppendCustomShape2DTiles(
            CustomShape2DSpec spec,
            int tileSize,
            List<ContactTile> tiles,
            List<object> shapes2DMeta) {
            ShapeTextureHandle handle = default;
            try {
                handle = FxShapeCache.Acquire2D(spec);
                Shape2DMetrics metrics = handle.Metrics;
                Color32[] srcPixels = handle.Texture.GetPixels32();
                int srcW = handle.Texture.width;
                int srcH = handle.Texture.height;

                shapes2DMeta.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "name", spec.Name },
                    { "resolution", spec.Resolution },
                    { "width", spec.Width },
                    { "height", spec.Height },
                    { "isRamp", spec.IsRamp },
                    { "gridCols", spec.GridCols },
                    { "gridRows", spec.GridRows },
                    { "isFlipbook", spec.IsFlipbook },
                    { "activePixelCount", metrics.ActivePixelCount },
                    { "occupancyRatio", metrics.OccupancyRatio }
                });

                string gridText = spec.IsRamp ? "Ramp LUT" : (spec.IsFlipbook ? $"{spec.GridCols}x{spec.GridRows} Flip" : "1x1");
                string specSummary = spec.IsRamp
                    ? $"{spec.Width}x{spec.Height} | LUT"
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}px | Occ={1:0.0}% | {2}",
                        spec.Resolution,
                        metrics.OccupancyRatio * 100f,
                        gridText);
                bool sparseWarning = !spec.IsRamp && metrics.OccupancyRatio < 0.12f;

                Texture2D alphaTex = BuildShapeDiagnosticTile(
                    srcPixels,
                    srcW,
                    srcH,
                    tileSize,
                    spec.GridCols,
                    spec.GridRows,
                    ShapeChannelMode.AlphaMask,
                    spec.IsRamp);
                tiles.Add(new ContactTile {
                    Texture = alphaTex,
                    Title = spec.IsRamp ? $"{spec.Name} - RED (R)" : $"{spec.Name} - ALPHA",
                    Subtitle = specSummary,
                    HasAccentBorder = sparseWarning,
                    AccentBorderColor = new Color32(255, 180, 45, 255)
                });

                Texture2D coreHeatTex = BuildShapeDiagnosticTile(
                    srcPixels,
                    srcW,
                    srcH,
                    tileSize,
                    spec.GridCols,
                    spec.GridRows,
                    ShapeChannelMode.CoreHeatG,
                    spec.IsRamp);
                tiles.Add(new ContactTile {
                    Texture = coreHeatTex,
                    Title = spec.IsRamp ? $"{spec.Name} - GREEN (G)" : $"{spec.Name} - CORE HEAT (G)",
                    Subtitle = string.Format(
                        CultureInfo.InvariantCulture,
                        "Active={0}px | Atlas={1}x{2}",
                        metrics.ActivePixelCount,
                        metrics.Width,
                        metrics.Height)
                });

                Texture2D accentTex = BuildShapeDiagnosticTile(
                    srcPixels,
                    srcW,
                    srcH,
                    tileSize,
                    spec.GridCols,
                    spec.GridRows,
                    ShapeChannelMode.AccentB,
                    spec.IsRamp);
                tiles.Add(new ContactTile {
                    Texture = accentTex,
                    Title = spec.IsRamp ? $"{spec.Name} - BLUE (B)" : $"{spec.Name} - ACCENT (B)",
                    Subtitle = $"Grid={gridText} | Res={spec.Resolution}"
                });

                Texture2D tintedTex = BuildShapeDiagnosticTile(
                    srcPixels,
                    srcW,
                    srcH,
                    tileSize,
                    spec.GridCols,
                    spec.GridRows,
                    ShapeChannelMode.PaletteTinted,
                    spec.IsRamp);
                tiles.Add(new ContactTile {
                    Texture = tintedTex,
                    Title = spec.IsRamp ? $"{spec.Name} - RGBA LUT" : $"{spec.Name} - STUDIO",
                    Subtitle = string.Format(
                        CultureInfo.InvariantCulture,
                        "Occ={0:0.0}%",
                        metrics.OccupancyRatio * 100f)
                });
            } finally {
                if (handle.IsValid) {
                    FxShapeCache.Release2D(handle.ContentHash);
                }
            }
        }

        private static Texture2D BuildShapeDiagnosticTile(
            Color32[] srcPixels,
            int srcW,
            int srcH,
            int tileSize,
            int gridCols,
            int gridRows,
            ShapeChannelMode mode,
            bool isRamp = false) {
            var dst = new Color32[tileSize * tileSize];
            const float inv255 = 1f / 255f;

            for (int y = 0; y < tileSize; y++) {
                float v = (y + 0.5f) / tileSize;
                int checkY = (y >> 4) & 1;

                for (int x = 0; x < tileSize; x++) {
                    float u = (x + 0.5f) / tileSize;
                    Color32 sample = SampleShapeBilinear(srcPixels, srcW, srcH, u, v);
                    float alpha = sample.r * inv255;
                    float coreHeat = sample.g * inv255;
                    float accent = sample.b * inv255;
                    float lutAlpha = sample.a * inv255;

                    Color32 bg = ((x >> 4) & 1) == checkY
                        ? new Color32(20, 23, 28, 255)
                        : new Color32(28, 32, 40, 255);

                    if (isRamp) {
                        switch (mode) {
                            case ShapeChannelMode.AlphaMask:
                                dst[y * tileSize + x] = Color32.Lerp(bg, new Color32(255, 85, 85, 255), alpha);
                                break;
                            case ShapeChannelMode.CoreHeatG:
                                dst[y * tileSize + x] = Color32.Lerp(bg, new Color32(95, 245, 130, 255), coreHeat);
                                break;
                            case ShapeChannelMode.AccentB:
                                dst[y * tileSize + x] = Color32.Lerp(bg, new Color32(95, 200, 255, 255), accent);
                                break;
                            case ShapeChannelMode.PaletteTinted:
                            default: {
                                var lutRgb = new Color32(sample.r, sample.g, sample.b, 255);
                                dst[y * tileSize + x] = Color32.Lerp(bg, lutRgb, lutAlpha);
                                break;
                            }
                        }

                        continue;
                    }

                    switch (mode) {
                        case ShapeChannelMode.AlphaMask: {
                            var fg = new Color32(240, 244, 250, 255);
                            dst[y * tileSize + x] = Color32.Lerp(bg, fg, alpha);
                            break;
                        }
                        case ShapeChannelMode.CoreHeatG: {
                            Color32 heatColor = EvaluateCoreHeatRamp(coreHeat);
                            Color32 blended = Color32.Lerp(new Color32(18, 26, 46, 255), heatColor, Mathf.Clamp01(0.15f + coreHeat * 0.85f));
                            dst[y * tileSize + x] = Color32.Lerp(bg, blended, alpha);
                            break;
                        }
                        case ShapeChannelMode.AccentB: {
                            Color32 silhouette = Color32.Lerp(bg, new Color32(72, 86, 108, 255), alpha * 0.45f);
                            var accentColor = new Color32(95, 240, 255, 255);
                            dst[y * tileSize + x] = Color32.Lerp(silhouette, accentColor, Mathf.Clamp01(accent));
                            break;
                        }
                        case ShapeChannelMode.PaletteTinted:
                        default: {
                            Color studioEdge = new Color(0.20f, 0.25f, 0.34f, 1f);
                            Color studioMid = new Color(0.55f, 0.64f, 0.78f, 1f);
                            Color studioCore = new Color(0.95f, 0.97f, 1.00f, 1f);
                            Color body = coreHeat < 0.5f
                                ? Color.Lerp(studioEdge, studioMid, coreHeat * 2f)
                                : Color.Lerp(studioMid, studioCore, (coreHeat - 0.5f) * 2f);
                            Color combined = body + studioCore * (accent * 0.45f);
                            Color toned = new Color(
                                combined.r / (1f + combined.r * 0.25f),
                                combined.g / (1f + combined.g * 0.25f),
                                combined.b / (1f + combined.b * 0.25f),
                                1f);
                            Color32 tinted = toned;
                            dst[y * tileSize + x] = Color32.Lerp(new Color32(16, 18, 22, 255), tinted, alpha);
                            break;
                        }
                    }
                }
            }

            if (gridCols > 1 || gridRows > 1) {
                var gridLineColor = new Color32(185, 200, 225, 110);
                for (int c = 1; c < gridCols; c++) {
                    int gx = Mathf.Clamp(Mathf.RoundToInt((c / (float)gridCols) * tileSize), 1, tileSize - 2);
                    FxBitmapFont.FillRect(dst, tileSize, tileSize, gx, 0, 1, tileSize, gridLineColor, alphaBlend: true);
                }

                for (int r = 1; r < gridRows; r++) {
                    int gy = Mathf.Clamp(Mathf.RoundToInt((r / (float)gridRows) * tileSize), 1, tileSize - 2);
                    FxBitmapFont.FillRect(dst, tileSize, tileSize, 0, gy, tileSize, 1, gridLineColor, alphaBlend: true);
                }
            }

            var tex = new Texture2D(tileSize, tileSize, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                tex.SetPixels32(dst);
                tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return tex;
            } catch {
                UnityEngine.Object.DestroyImmediate(tex);
                throw;
            }
        }

        private static Color32 SampleShapeBilinear(Color32[] pixels, int w, int h, float u, float v) {
            float fx = Mathf.Clamp01(u) * (w - 1);
            float fy = Mathf.Clamp01(v) * (h - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, w - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, h - 1);
            int x1 = Mathf.Min(x0 + 1, w - 1);
            int y1 = Mathf.Min(y0 + 1, h - 1);
            float tx = fx - x0;
            float ty = fy - y0;

            Color32 c00 = pixels[y0 * w + x0];
            Color32 c10 = pixels[y0 * w + x1];
            Color32 c01 = pixels[y1 * w + x0];
            Color32 c11 = pixels[y1 * w + x1];

            Color32 top = Color32.Lerp(c00, c10, tx);
            Color32 bot = Color32.Lerp(c01, c11, tx);
            return Color32.Lerp(top, bot, ty);
        }

        private static Color32 EvaluateCoreHeatRamp(float t) {
            float c = Mathf.Clamp01(t);
            if (c < 0.33f) {
                return Color32.Lerp(new Color32(25, 65, 175, 255), new Color32(35, 200, 240, 255), c / 0.33f);
            }

            if (c < 0.66f) {
                return Color32.Lerp(new Color32(35, 200, 240, 255), new Color32(255, 218, 55, 255), (c - 0.33f) / 0.33f);
            }

            return Color32.Lerp(new Color32(255, 218, 55, 255), new Color32(255, 252, 235, 255), (c - 0.66f) / 0.34f);
        }

        private static void AppendCustomMesh3DTiles(
            IReadOnlyList<CustomMesh3DSpec> meshSpecs,
            int tileSize,
            List<ContactTile> tiles,
            List<object> meshes3DMeta) {
            Scene previewScene = EditorSceneManager.NewPreviewScene();
            if (!previewScene.IsValid()) {
                throw new FxStudioBuildException("Failed to create PreviewScene for CaptureCustomShapes 3D preview.");
            }

            GameObject rootGo = null;
            Material shadedMat = null;
            Material normalMat = null;
            Material silhouetteMat = null;
            RenderTexture fullRt = null;
            RenderTexture halfRt = null;
            RenderTexture prevActive = RenderTexture.active;

            try {
                Shader diagShader = Shader.Find(MeshDiagnosticShaderName);
                if (diagShader == null) {
                    throw new FxStudioBuildException(
                        $"Missing editor diagnostic shader '{MeshDiagnosticShaderName}'. Ensure Assets/External/FxStudio/Editor/Shaders/MeshDiagnostic.shader compiled cleanly.");
                }

                shadedMat = new Material(diagShader) {
                    name = "FxStudio_CustomMeshShadedMat",
                    hideFlags = HideFlags.HideAndDontSave
                };
                shadedMat.SetFloat(PropDiagnosticMode, 2f);
                shadedMat.SetColor(PropDiagCoreColor, new Color(0.95f, 0.97f, 1.00f, 1f));
                shadedMat.SetColor(PropDiagMidColor, new Color(0.62f, 0.68f, 0.78f, 1f));
                shadedMat.SetColor(PropDiagEdgeColor, new Color(0.24f, 0.28f, 0.36f, 1f));
                shadedMat.SetFloat(PropDiagFresnelPower, 1.55f);

                normalMat = new Material(diagShader) {
                    name = "FxStudio_CustomMeshNormalMat",
                    hideFlags = HideFlags.HideAndDontSave
                };
                normalMat.SetFloat(PropDiagnosticMode, 0f);

                silhouetteMat = new Material(diagShader) {
                    name = "FxStudio_CustomMeshSilhouetteMat",
                    hideFlags = HideFlags.HideAndDontSave
                };
                silhouetteMat.SetFloat(PropDiagnosticMode, 1f);

                rootGo = new GameObject("CustomMeshPreviewRoot");
                SceneManager.MoveGameObjectToScene(rootGo, previewScene);

                var meshGo = new GameObject("PreviewMesh");
                meshGo.transform.SetParent(rootGo.transform, worldPositionStays: false);
                var meshFilter = meshGo.AddComponent<MeshFilter>();
                var meshRenderer = meshGo.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = shadedMat;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;

                var keyGo = new GameObject("KeyLight");
                keyGo.transform.SetParent(rootGo.transform, worldPositionStays: false);
                keyGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
                var keyLight = keyGo.AddComponent<Light>();
                keyLight.type = LightType.Directional;
                keyLight.intensity = 1.2f;
                keyLight.shadows = LightShadows.None;

                var camGo = new GameObject("PreviewCamera");
                camGo.transform.SetParent(rootGo.transform, worldPositionStays: false);
                var cam = camGo.AddComponent<Camera>();
                cam.scene = previewScene;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f, 1f);
                cam.fieldOfView = 35f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 80f;
                cam.allowHDR = false;
                cam.enabled = false;

#if FXSTUDIO_HAS_URP
                UniversalAdditionalCameraData urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderPostProcessing = false;
                urpData.requiresDepthOption = CameraOverrideOption.Off;
                urpData.requiresColorOption = CameraOverrideOption.Off;
                urpData.antialiasing = AntialiasingMode.None;
#endif

                int halfW = Mathf.Max(64, tileSize / 2);
                fullRt = IsoStagingRig.CreateBeautyRenderTexture(tileSize, tileSize);
                if (!fullRt.IsCreated()) {
                    fullRt.Create();
                }

                halfRt = IsoStagingRig.CreateBeautyRenderTexture(halfW, tileSize);
                if (!halfRt.IsCreated()) {
                    halfRt.Create();
                }

                Quaternion isoRot = Quaternion.Euler(35f, 45f, 0f);
                Quaternion sideRot = Quaternion.Euler(6f, -90f, 0f);
                Quaternion topRot = Quaternion.Euler(88f, 0f, 0f);
                float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float halfWidthFovRad = Mathf.Atan(Mathf.Tan(halfFovRad) * (halfW / (float)tileSize));

                Color stageBg = new Color(0.08f, 0.09f, 0.12f, 1f);
                Color silhouetteBg = Color.black;

                for (int i = 0; i < meshSpecs.Count; i++) {
                    CustomMesh3DSpec meshSpec = meshSpecs[i];
                    ShapeMeshHandle meshHandle = default;

                    try {
                        meshHandle = FxShapeCache.AcquireMesh3D(meshSpec);
                        CustomMesh3DMetrics metrics = meshHandle.Metrics;
                        Mesh mesh = meshHandle.Mesh;
                        meshFilter.sharedMesh = mesh;

                        Mesh3DSanityReport sanity = FxMesh3DSanityAuditor.Analyze(meshSpec, mesh);
                        meshes3DMeta.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "name", meshSpec.Name },
                            { "vertexCount", metrics.VertexCount },
                            { "triangleCount", metrics.TriangleCount },
                            { "boundsSize", new List<object> { metrics.BoundsSize.x, metrics.BoundsSize.y, metrics.BoundsSize.z } },
                            { "degenerateRatio", sanity.DegenerateRatio },
                            { "hasNormalAnomaly", sanity.HasNormalAnomaly },
                            { "hasTangledSpine", sanity.HasTangledSpine },
                            { "maxSpineKinkDeg", sanity.MaxSpineKinkAngleDeg },
                            { "hasBlobSilhouette", sanity.HasBlobSilhouette },
                            { "silhouetteSolidity", sanity.SilhouetteSolidity },
                            { "hasUvStretch", sanity.HasUvStretch },
                            { "uvStretchRatio", sanity.UvStretchRatio }
                        });

                        Bounds bounds = mesh.bounds;
                        Vector3 center = bounds.center;
                        float radius = Mathf.Max(0.20f, bounds.extents.magnitude);
                        float distFull = (radius / Mathf.Sin(halfFovRad)) * 1.18f;
                        float distHalf = (radius / Mathf.Sin(halfWidthFovRad)) * 1.15f;

                        string healthLine = sanity.FormatDiagnosticSubtitle();
                        bool hasError = sanity.HasAnyError;
                        bool hasWarn = !hasError && sanity.HasAnyIssue;
                        Color32 alertColor = hasError
                            ? new Color32(255, 72, 72, 255)
                            : new Color32(255, 190, 50, 255);

                        meshRenderer.sharedMaterial = shadedMat;
                        cam.backgroundColor = stageBg;
                        cam.aspect = 1f;
                        Vector3 isoCamPos = center + (isoRot * (Vector3.back * distFull));
                        cam.transform.SetPositionAndRotation(isoCamPos, isoRot);
                        Texture2D wireTex = RenderToTexture(cam, fullRt, tileSize, tileSize);
                        try {
                            OverlayMeshWireframe(wireTex, cam, mesh, isoCamPos);
                            tiles.Add(new ContactTile {
                                Texture = wireTex,
                                Title = $"{meshSpec.Name} - WIREFRAME (ISO)",
                                Subtitle = healthLine,
                                HasAccentBorder = hasError || hasWarn,
                                AccentBorderColor = alertColor
                            });
                            wireTex = null;
                        } finally {
                            if (wireTex != null) {
                                UnityEngine.Object.DestroyImmediate(wireTex);
                            }
                        }

                        meshRenderer.sharedMaterial = normalMat;
                        cam.backgroundColor = stageBg;
                        cam.aspect = 1f;
                        cam.transform.SetPositionAndRotation(isoCamPos, isoRot);
                        Texture2D normTex = RenderToTexture(cam, fullRt, tileSize, tileSize);
                        tiles.Add(new ContactTile {
                            Texture = normTex,
                            Title = $"{meshSpec.Name} - NORMALS (ISO)",
                            Subtitle = sanity.HasNormalAnomaly
                                ? "Normal anomaly detected (backface/winding)!"
                                : "RGB=WorldNormal | Backface=Magenta",
                            HasAccentBorder = sanity.HasNormalAnomaly,
                            AccentBorderColor = new Color32(255, 72, 72, 255)
                        });

                        meshRenderer.sharedMaterial = silhouetteMat;
                        cam.backgroundColor = silhouetteBg;
                        cam.aspect = halfW / (float)tileSize;

                        Texture2D sideTex = null;
                        Texture2D topTex = null;
                        Texture2D silTex = null;
                        try {
                            Vector3 sideCamPos = center + (sideRot * (Vector3.back * distHalf));
                            cam.transform.SetPositionAndRotation(sideCamPos, sideRot);
                            sideTex = RenderToTexture(cam, halfRt, halfW, tileSize);

                            Vector3 topCamPos = center + (topRot * (Vector3.back * distHalf));
                            cam.transform.SetPositionAndRotation(topCamPos, topRot);
                            topTex = RenderToTexture(cam, halfRt, halfW, tileSize);

                            silTex = ComposeSplitSilhouetteTile(sideTex, topTex, tileSize);
                            tiles.Add(new ContactTile {
                                Texture = silTex,
                                Title = $"{meshSpec.Name} - SILHOUETTE",
                                Subtitle = string.Format(
                                    CultureInfo.InvariantCulture,
                                    "SIDE | TOP  Solidity={0:0}% Overlap={1:0.0}x",
                                    sanity.SilhouetteSolidity * 100f,
                                    sanity.MeanSilhouetteOverlap),
                                HasAccentBorder = sanity.HasBlobSilhouette,
                                AccentBorderColor = new Color32(255, 190, 50, 255)
                            });
                            silTex = null;
                        } finally {
                            if (sideTex != null) {
                                UnityEngine.Object.DestroyImmediate(sideTex);
                            }

                            if (topTex != null) {
                                UnityEngine.Object.DestroyImmediate(topTex);
                            }

                            if (silTex != null) {
                                UnityEngine.Object.DestroyImmediate(silTex);
                            }
                        }
                    } finally {
                        meshFilter.sharedMesh = null;
                        if (meshHandle.IsValid) {
                            FxShapeCache.ReleaseMesh3D(meshHandle.ContentHash);
                        }
                    }
                }
            } finally {
                RenderTexture.active = prevActive;

                if (fullRt != null) {
                    fullRt.Release();
                    UnityEngine.Object.DestroyImmediate(fullRt);
                }

                if (halfRt != null) {
                    halfRt.Release();
                    UnityEngine.Object.DestroyImmediate(halfRt);
                }

                if (rootGo != null) {
                    UnityEngine.Object.DestroyImmediate(rootGo);
                }

                if (shadedMat != null) {
                    UnityEngine.Object.DestroyImmediate(shadedMat);
                }

                if (normalMat != null) {
                    UnityEngine.Object.DestroyImmediate(normalMat);
                }

                if (silhouetteMat != null) {
                    UnityEngine.Object.DestroyImmediate(silhouetteMat);
                }

                if (previewScene.IsValid()) {
                    EditorSceneManager.ClosePreviewScene(previewScene);
                }
            }
        }

        private static Texture2D RenderToTexture(Camera cam, RenderTexture rt, int width, int height) {
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;
            try {
                cam.targetTexture = rt;
                cam.Render();
            } finally {
                cam.targetTexture = prevTarget;
            }

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                Texture2D result = tex;
                tex = null;
                return result;
            } finally {
                RenderTexture.active = prevActive;
                if (tex != null) {
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }
        }

        private static void OverlayMeshWireframe(Texture2D tex, Camera cam, Mesh mesh, Vector3 camWorldPos) {
            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            if (verts == null || tris == null || verts.Length == 0 || tris.Length < 3) {
                return;
            }

            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();

            Matrix4x4 viewMat = cam.worldToCameraMatrix;
            Matrix4x4 projMat = cam.projectionMatrix;
            float clipZ = -(cam.nearClipPlane + 0.01f);

            var screenPts = new Vector2[verts.Length];
            var visibleVert = new bool[verts.Length];
            for (int i = 0; i < verts.Length; i++) {
                Vector3 viewPos = viewMat.MultiplyPoint3x4(verts[i]);
                if (viewPos.z > clipZ) {
                    continue;
                }

                Vector4 clip = projMat * new Vector4(viewPos.x, viewPos.y, viewPos.z, 1f);
                float invW = Mathf.Abs(clip.w) > 1e-6f ? 1f / clip.w : 1f;
                float ndcX = clip.x * invW;
                float ndcY = clip.y * invW;
                screenPts[i] = new Vector2(
                    (ndcX * 0.5f + 0.5f) * (w - 1),
                    (1f - (ndcY * 0.5f + 0.5f)) * (h - 1));
                visibleVert[i] = true;
            }

            int triCount = tris.Length / 3;
            var backEdges = new HashSet<ulong>(triCount * 2);
            var frontEdges = new HashSet<ulong>(triCount * 2);

            for (int t = 0; t < triCount; t++) {
                int i0 = tris[t * 3];
                int i1 = tris[t * 3 + 1];
                int i2 = tris[t * 3 + 2];
                if (!visibleVert[i0] || !visibleVert[i1] || !visibleVert[i2]) {
                    continue;
                }

                Vector3 p0 = verts[i0];
                Vector3 p1 = verts[i1];
                Vector3 p2 = verts[i2];
                Vector3 faceN = Vector3.Cross(p1 - p0, p2 - p0);
                Vector3 toCam = camWorldPos - ((p0 + p1 + p2) * (1f / 3f));
                bool isFront = Vector3.Dot(faceN, toCam) >= 0f;

                HashSet<ulong> targetSet = isFront ? frontEdges : backEdges;
                targetSet.Add(PackUndirectedEdge(i0, i1));
                targetSet.Add(PackUndirectedEdge(i1, i2));
                targetSet.Add(PackUndirectedEdge(i2, i0));
            }

            var backWireColor = new Color32(48, 72, 98, 255);
            foreach (ulong edge in backEdges) {
                if (frontEdges.Contains(edge)) {
                    continue;
                }

                UnpackEdge(edge, out int a, out int b);
                FxBitmapFont.DrawLine(pixels, w, h, screenPts[a].x, screenPts[a].y, screenPts[b].x, screenPts[b].y, backWireColor, thickness: 1);
            }

            var frontWireColor = new Color32(105, 240, 255, 255);
            foreach (ulong edge in frontEdges) {
                UnpackEdge(edge, out int a, out int b);
                FxBitmapFont.DrawLine(pixels, w, h, screenPts[a].x, screenPts[a].y, screenPts[b].x, screenPts[b].y, frontWireColor, thickness: 1);
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static Texture2D ComposeSplitSilhouetteTile(Texture2D leftSideTex, Texture2D rightTopTex, int tileSize) {
            int halfW = leftSideTex.width;
            Color32[] leftPix = leftSideTex.GetPixels32();
            Color32[] rightPix = rightTopTex.GetPixels32();
            var dst = new Color32[tileSize * tileSize];

            for (int y = 0; y < tileSize; y++) {
                int dstRow = y * tileSize;
                int srcRow = y * halfW;
                for (int x = 0; x < halfW && x < tileSize; x++) {
                    dst[dstRow + x] = leftPix[srcRow + x];
                }

                int rightAvail = Mathf.Min(rightTopTex.width, tileSize - halfW);
                int rightSrcRow = y * rightTopTex.width;
                for (int x = 0; x < rightAvail; x++) {
                    dst[dstRow + halfW + x] = rightPix[rightSrcRow + x];
                }
            }

            var dividerColor = new Color32(72, 84, 102, 255);
            FxBitmapFont.FillRect(dst, tileSize, tileSize, halfW, 0, 1, tileSize, dividerColor);
            var tagColor = new Color32(140, 175, 210, 255);
            var tagBg = new Color32(10, 12, 16, 200);
            int labelY = Mathf.Max(8, tileSize - 22);
            FxBitmapFont.DrawTextWithBadge(dst, tileSize, tileSize, 8, labelY, "SIDE", tagColor, tagBg, scale: 1, padding: 3);
            FxBitmapFont.DrawTextWithBadge(dst, tileSize, tileSize, halfW + 8, labelY, "TOP", tagColor, tagBg, scale: 1, padding: 3);

            var outTex = new Texture2D(tileSize, tileSize, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                outTex.SetPixels32(dst);
                outTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return outTex;
            } catch {
                UnityEngine.Object.DestroyImmediate(outTex);
                throw;
            }
        }

        private static ulong PackUndirectedEdge(int a, int b) {
            uint lo = (uint)Mathf.Min(a, b);
            uint hi = (uint)Mathf.Max(a, b);
            return ((ulong)lo << 32) | hi;
        }

        private static void UnpackEdge(ulong edge, out int a, out int b) {
            a = unchecked((int)(edge >> 32));
            b = unchecked((int)(edge & 0xFFFFFFFFUL));
        }
    }
}
