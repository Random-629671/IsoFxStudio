using System;
using System.Collections.Generic;
using System.IO;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Export;
using FxStudio.Editor.Staging;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Baker {
    public sealed class IsoFxToolsWindow : EditorWindow {
        private static readonly string[] ToolbarTabs = {
            "Scaffolder & Baker",
            "Export & Diagnostics"
        };

        private static readonly string[] ExportResLabels = { "512", "768", "1024" };
        private static readonly int[] ExportResValues = { 512, 768, 1024 };
        private static readonly string[] DebugTileResLabels = { "512", "640", "768", "1024" };
        private static readonly int[] DebugTileResValues = { 512, 640, 768, 1024 };

        private int _activeTab;
        private string _scaffoldName = "MeteorImpact";
        private FxCategory _scaffoldCategory = FxCategory.GroundAoe;
        private FxScaffoldTemplateType _scaffoldTemplate = FxScaffoldTemplateType.Minimal;
        private bool _scaffoldOverwrite;

        private string _bakeOutputRoot = IsoFxPrefabBaker.DefaultOutputRoot;
        private float _bakeScale = 1f;
        private bool _bakeRequireAudit = true;
        private bool _bakeExportThumbnail = true;
        private int _selectedDefIndex;

        private string _exportOutputDirectory = string.Empty;
        private string _unityAssetExportFolder = FxEditorExportService.DefaultUnityAssetExportFolder;
        private StagePerspective _exportPerspective = StagePerspective.TopDownIso;
        private StageLightingPreset _exportLighting = StageLightingPreset.Auto;
        private int _exportResolution = 768;
        private uint _exportSeed = 1234u;
        private bool _exportVideoOverdraw = true;
        private FxVideoExportMode _exportVideoMode = FxVideoExportMode.DebugComparison;
        private float _exportVideoFps = 1.0f;
        private readonly List<float> _exportVideoSpeeds = new List<float>();
        private float _exportContactSheetFps = 2.0f;
        private bool _exportContactSheetDebugOverlays;
        private float _debugModelFps = 1.0f;
        private int _debugModelTileSize = 768;
        private bool _debugModelIncludeQuad = true;
        private bool _debugModelIncludeJson = true;
        private bool _debugModelIncludeVideo;
        private Vector2 _exportScrollPos;
        private string _lastExportSummary = string.Empty;
        private string _lastExportPath = string.Empty;

        [MenuItem("FxStudio/Tools/Baker & Scaffolder Window")]
        public static void OpenWindow() {
            GetWindow<IsoFxToolsWindow>("IsoFx Studio Tools");
        }

        private void OnEnable() {
            if (string.IsNullOrWhiteSpace(_exportOutputDirectory)) {
                _exportOutputDirectory = FxEditorExportService.GetDefaultExportsDirectory();
            }
        }

        private void OnGUI() {
            _activeTab = GUILayout.Toolbar(_activeTab, ToolbarTabs);
            EditorGUILayout.Space(8f);

            if (_activeTab == 0) {
                DrawScaffolderAndBakerTab();
            } else {
                DrawExportAndDiagnosticsTab();
            }
        }

        private void DrawScaffolderAndBakerTab() {
            EditorGUILayout.LabelField("IsoFx Scaffolder", EditorStyles.boldLabel);
            _scaffoldName = EditorGUILayout.TextField("FX Name", _scaffoldName);
            _scaffoldCategory = (FxCategory)EditorGUILayout.EnumPopup("Category", _scaffoldCategory);
            _scaffoldTemplate = (FxScaffoldTemplateType)EditorGUILayout.EnumPopup("Template", _scaffoldTemplate);
            _scaffoldOverwrite = EditorGUILayout.Toggle("Overwrite Existing", _scaffoldOverwrite);

            if (GUILayout.Button("Scaffold Definition C# File")) {
                FxScaffoldResult res = IsoFxScaffolder.ScaffoldToFile(new FxScaffoldRequest {
                    Category = _scaffoldCategory,
                    Name = _scaffoldName,
                    TemplateType = _scaffoldTemplate.ToString(),
                    Overwrite = _scaffoldOverwrite
                });
                AssetDatabase.Refresh();
                Debug.Log($"[IsoFx] Scaffolded '{res.ClassName}' ({res.FxId}) -> {res.FilePath}");
            }

            EditorGUILayout.Space(12f);
            EditorGUILayout.LabelField("IsoFx Prefab Baker", EditorStyles.boldLabel);

            List<IFxDefinition> defs = FxAuditorRunner.DiscoverAllDefinitions();
            int selectedIdx = DrawDefinitionSelector(defs);

            _bakeOutputRoot = EditorGUILayout.TextField("Output Folder", _bakeOutputRoot);
            _bakeScale = EditorGUILayout.FloatField("Scale", _bakeScale);
            _bakeRequireAudit = EditorGUILayout.Toggle("Require Audit Pass", _bakeRequireAudit);
            _bakeExportThumbnail = EditorGUILayout.Toggle("Export Thumbnail PNG", _bakeExportThumbnail);

            using (new EditorGUI.DisabledScope(defs.Count == 0)) {
                if (GUILayout.Button(_bakeExportThumbnail ? "Bake Selected FX + Thumbnail PNG" : "Bake Selected FX to Prefab")) {
                    FxBakeOptions opts = BuildBakeOptions();
                    IFxDefinition targetDef = defs[selectedIdx];
                    if (_bakeExportThumbnail) {
                        string thumbDir = FxEditorExportService.GetDefinitionExportDirectory(_exportOutputDirectory, targetDef.Meta.Id);
                        FxExportResult exportRes = FxEditorExportService.BakePrefabWithThumbnail(
                            targetDef,
                            opts,
                            thumbDir,
                            _exportPerspective,
                            8.0f,
                            _exportLighting,
                            512);
                        RecordExportResult(exportRes);
                    } else {
                        FxBakeResult bakeRes = IsoFxPrefabBaker.BakeDefinition(targetDef, opts);
                        Debug.Log($"[IsoFx Baker] Baked '{bakeRes.FxId}' -> {bakeRes.PrefabAssetPath} (Materials={bakeRes.MaterialAssetPaths.Count}, Meshes={bakeRes.MeshAssetPaths.Count})");
                    }
                }
            }

            if (GUILayout.Button(_bakeExportThumbnail ? "Bake All Verified + Thumbnails" : "Bake All Verified Definitions")) {
                FxBakeOptions opts = BuildBakeOptions();
                if (_bakeExportThumbnail) {
                    for (int i = 0; i < defs.Count; i++) {
                        string thumbDir = FxEditorExportService.GetDefinitionExportDirectory(_exportOutputDirectory, defs[i].Meta.Id);
                        FxEditorExportService.BakePrefabWithThumbnail(
                            defs[i],
                            opts,
                            thumbDir,
                            _exportPerspective,
                            8.0f,
                            _exportLighting,
                            512);
                    }

                    AssetDatabase.SaveAssets();
                    AssetDatabase.Refresh();
                    Debug.Log($"[IsoFx Baker] Baked {defs.Count} FX definitions with preview thumbnails.");
                    ShowNotification(new GUIContent($"Baked {defs.Count} + Thumbnails"));
                } else {
                    List<FxBakeResult> allResults = IsoFxPrefabBaker.BakeAllVerifiedDefinitions(opts);
                    Debug.Log($"[IsoFx Baker] Successfully baked {allResults.Count} FX definitions into '{_bakeOutputRoot}'.");
                }
            }
        }

        private void DrawExportAndDiagnosticsTab() {
            _exportScrollPos = EditorGUILayout.BeginScrollView(_exportScrollPos);

            List<IFxDefinition> defs = FxAuditorRunner.DiscoverAllDefinitions();
            int selectedIdx = DrawDefinitionSelector(defs);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Output Paths & Render Settings", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            EditorGUILayout.BeginHorizontal();
            _exportOutputDirectory = EditorGUILayout.TextField("Exports Folder", _exportOutputDirectory);
            if (GUILayout.Button("...", GUILayout.Width(28f))) {
                string picked = EditorUtility.OpenFolderPanel("Select Export Output Folder", _exportOutputDirectory, string.Empty);
                if (!string.IsNullOrEmpty(picked)) {
                    _exportOutputDirectory = picked;
                }
            }

            if (GUILayout.Button("Open", GUILayout.Width(48f))) {
                if (!Directory.Exists(_exportOutputDirectory)) {
                    Directory.CreateDirectory(_exportOutputDirectory);
                }

                EditorUtility.RevealInFinder(_exportOutputDirectory);
            }

            EditorGUILayout.EndHorizontal();

            _unityAssetExportFolder = EditorGUILayout.TextField("Unity Mesh Folder", _unityAssetExportFolder);
            _bakeScale = EditorGUILayout.FloatField("Scale", _bakeScale);

            EditorGUILayout.BeginHorizontal();
            long rawSeed = EditorGUILayout.LongField("Seed", _exportSeed);
            _exportSeed = (uint)Mathf.Clamp(rawSeed, 1, int.MaxValue);
            if (GUILayout.Button("Rand", GUILayout.Width(48f))) {
                _exportSeed = (uint)UnityEngine.Random.Range(1, 999999);
            }

            EditorGUILayout.EndHorizontal();

            _exportPerspective = (StagePerspective)EditorGUILayout.EnumPopup("Perspective", _exportPerspective);
            _exportLighting = (StageLightingPreset)EditorGUILayout.EnumPopup("Lighting", _exportLighting);
            _exportResolution = EditorGUILayout.IntPopup("Resolution", _exportResolution, ExportResLabels, ExportResValues);
            _exportVideoOverdraw = EditorGUILayout.Toggle("Include Overdraw HUD", _exportVideoOverdraw);

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(8f);

            EditorGUILayout.LabelField("Selected FX Capture, Contact Sheet & MP4", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");
            using (new EditorGUI.DisabledScope(defs.Count == 0)) {
                IFxDefinition activeDef = defs.Count > 0 ? defs[selectedIdx] : null;
                var view = new FxRigViewSettings {
                    Definition = activeDef,
                    Scale = Mathf.Max(0.1f, _bakeScale),
                    Seed = _exportSeed,
                    Perspective = _exportPerspective,
                    CameraDistance = 8.0f,
                    Lighting = _exportLighting,
                    ShowFloor = true,
                    ShowCaster = true,
                    ShowTarget = activeDef != null && IsoStagingRig.ShouldShowTargetForCategory(activeDef.Meta.Category),
                    AutoStageDummiesFromMeta = true,
                    EnableActPlayback = true
                };

                EditorGUILayout.LabelField("Debug Export for Model (High-Res Sheet <= 1fps)", EditorStyles.miniBoldLabel);
                _debugModelFps = Mathf.Clamp(EditorGUILayout.FloatField("Debug FPS (<=1)", _debugModelFps), 0.1f, 1.0f);
                _debugModelTileSize = EditorGUILayout.IntPopup("Sheet Tile Res", _debugModelTileSize, DebugTileResLabels, DebugTileResValues);
                _debugModelIncludeQuad = EditorGUILayout.Toggle("Include Peak 4-Mode Quad", _debugModelIncludeQuad);
                _debugModelIncludeJson = EditorGUILayout.Toggle("Include Telemetry JSON", _debugModelIncludeJson);
                _debugModelIncludeVideo = EditorGUILayout.Toggle("Also Export <=1fps MP4", _debugModelIncludeVideo);
                if (GUILayout.Button($"Export Debug Bundle ({_debugModelFps:0.##}fps, {_debugModelTileSize}px High-Res Sheet)")) {
                    RecordExportResult(FxEditorExportService.ExportDebugForModel(new FxDebugModelExportRequest {
                        View = view,
                        Fps = _debugModelFps,
                        EnforceLowFps = true,
                        TileSize = _debugModelTileSize,
                        PrioritizeHighResSheet = true,
                        IncludeDebugOverlays = true,
                        IncludeDiagnosticQuad = _debugModelIncludeQuad,
                        IncludeTelemetryJson = _debugModelIncludeJson,
                        IncludeLowFpsVideo = _debugModelIncludeVideo,
                        Speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null,
                        OutputDirectory = _exportOutputDirectory
                    }));
                }

                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("Contact Sheet", EditorStyles.miniBoldLabel);
                _exportContactSheetFps = Mathf.Clamp(EditorGUILayout.FloatField("Contact Sheet FPS", _exportContactSheetFps), 0.05f, 120f);
                _exportContactSheetDebugOverlays = EditorGUILayout.Toggle("Include Bounds Overlay", _exportContactSheetDebugOverlays);
                if (GUILayout.Button($"Export Contact Sheet PNG ({_exportContactSheetFps:0.##} fps)")) {
                    RecordExportResult(FxEditorExportService.ExportContactSheetPng(new FxContactSheetExportRequest {
                        View = view,
                        SampleByFps = true,
                        NormalizedMilestones = null,
                        TileSize = Mathf.Clamp(_exportResolution / 2, 256, 768),
                        Fps = _exportContactSheetFps,
                        IncludeDebugOverlays = _exportContactSheetDebugOverlays,
                        OutputDirectory = _exportOutputDirectory
                    }));
                }

                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField("MP4 Export", EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                FxVideoExportMode nextVideoMode = (FxVideoExportMode)EditorGUILayout.EnumPopup("Video Mode", _exportVideoMode);
                if (EditorGUI.EndChangeCheck()) {
                    _exportVideoMode = nextVideoMode;
                    _exportVideoFps = _exportVideoMode == FxVideoExportMode.DebugComparison ? 1.0f : 60.0f;
                }

                _exportVideoFps = Mathf.Clamp(EditorGUILayout.FloatField("Video FPS", _exportVideoFps), 0.25f, 60f);
                IsoFxPreviewWindow.DrawSpeedArrayEditor(_exportVideoSpeeds);
                string speedLabel = _exportVideoSpeeds.Count > 0 ? $"{_exportVideoSpeeds.Count} Speeds" : "Default";
                if (GUILayout.Button($"Export MP4 ({_exportVideoMode}, {_exportVideoFps:0.##}fps, {speedLabel})")) {
                    RecordExportResult(FxEditorExportService.ExportComparisonMp4(new FxVideoExportRequest {
                        View = view,
                        Fps = _exportVideoFps,
                        Speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null,
                        Resolution = _exportResolution,
                        VideoMode = _exportVideoMode,
                        IncludeRealtimePass = true,
                        IncludeHalfSpeedDebugPass = _exportVideoMode == FxVideoExportMode.DebugComparison,
                        IncludeDebugBounds = true,
                        IncludeDebugTrackBoxes = true,
                        IncludeDebugOverdraw = _exportVideoOverdraw,
                        OutputDirectory = _exportOutputDirectory
                    }));
                }

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Export Peak Frame PNG")) {
                    float peakT = activeDef != null ? Mathf.Max(0.05f, activeDef.Meta.Duration * 0.35f) : 0f;
                    RecordExportResult(FxEditorExportService.ExportFramePng(new FxFrameExportRequest {
                        View = view,
                        TimeSeconds = peakT,
                        Fps = 60f,
                        Resolution = _exportResolution,
                        Mode = FxExportImageMode.Beauty,
                        OutputDirectory = _exportOutputDirectory
                    }));
                }

                if (GUILayout.Button("Export PNG Seq (60fps)")) {
                    RecordExportResult(FxEditorExportService.ExportPngSequence(new FxPngSequenceExportRequest {
                        View = view,
                        Fps = 60f,
                        Resolution = _exportResolution,
                        Mode = FxExportImageMode.Beauty,
                        OutputDirectory = _exportOutputDirectory
                    }));
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(8f);

            EditorGUILayout.LabelField("Procedural Assets & Audit Bundles", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            if (GUILayout.Button("Export ProceduralTextureAtlas (Noise + Flowmap PNG + JSON)")) {
                RecordExportResult(FxEditorExportService.ExportProceduralTextureAtlas(_exportOutputDirectory));
            }

            using (new EditorGUI.DisabledScope(defs.Count == 0)) {
                if (GUILayout.Button("Export Selected FX Custom Shapes & Meshes (PNG / .obj / .asset)")) {
                    RecordExportResult(FxEditorExportService.ExportAllCustomAssetsForDefinition(
                        defs[selectedIdx],
                        seed: _exportSeed,
                        outputDirectory: _exportOutputDirectory,
                        unityAssetExportFolder: _unityAssetExportFolder));
                }

                if (GUILayout.Button("Export Selected FX Audit + Telemetry JSON")) {
                    RecordExportResult(FxEditorExportService.ExportAuditAndTelemetryJson(
                        defs[selectedIdx],
                        _exportSeed,
                        _exportOutputDirectory));
                }
            }

            if (GUILayout.Button("Export Full Library Audit & Telemetry JSON")) {
                RecordExportResult(FxEditorExportService.ExportLibraryAuditAndTelemetryJson(
                    _exportSeed,
                    _exportOutputDirectory));
            }

            EditorGUILayout.EndVertical();

            if (!string.IsNullOrEmpty(_lastExportSummary)) {
                EditorGUILayout.Space(6f);
                EditorGUILayout.HelpBox(_lastExportSummary, MessageType.Info);
                if (!string.IsNullOrEmpty(_lastExportPath) && GUILayout.Button("Reveal Last Export")) {
                    EditorUtility.RevealInFinder(_lastExportPath);
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private int DrawDefinitionSelector(List<IFxDefinition> defs) {
            if (defs.Count == 0) {
                EditorGUILayout.HelpBox("No IFxDefinition classes found.", MessageType.Warning);
                return 0;
            }

            var labels = new string[defs.Count];
            for (int i = 0; i < defs.Count; i++) {
                labels[i] = $"{defs[i].Meta.Id} ({defs[i].Meta.Category})";
            }

            _selectedDefIndex = Mathf.Clamp(_selectedDefIndex, 0, defs.Count - 1);
            _selectedDefIndex = EditorGUILayout.Popup("Definition", _selectedDefIndex, labels);
            return _selectedDefIndex;
        }

        private void RecordExportResult(FxExportResult res) {
            if (res == null) {
                return;
            }

            _lastExportSummary = res.Summary;
            _lastExportPath = res.PrimaryFilePath;
            if (res.Success) {
                Debug.Log($"[IsoFx Export] {res.Summary}");
                ShowNotification(new GUIContent("Export complete"));
            } else if (res.Cancelled) {
                Debug.LogWarning($"[IsoFx Export] {res.Summary}");
                ShowNotification(new GUIContent("Export cancelled"));
            }
        }

        private FxBakeOptions BuildBakeOptions() {
            return new FxBakeOptions {
                OutputRootFolder = _bakeOutputRoot,
                Scale = Mathf.Max(0.05f, _bakeScale),
                RequireAuditPass = _bakeRequireAudit,
                OverwriteExisting = true
            };
        }
    }
}
