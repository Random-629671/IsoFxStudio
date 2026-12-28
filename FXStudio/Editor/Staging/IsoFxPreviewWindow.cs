using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using FxStudio.Editor.CustomAssets;
using FxStudio.Editor.Export;
using FxStudio.Editor.Mcp;
using FxStudio.Shapes;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace FxStudio.Editor.Staging {
    public enum PreviewViewportMode {
        Beauty = 0,
        OverdrawHeatmap = 1,
        BoundsWireframe = 2,
        TrackAttribution = 3
    }

    public enum ShowcaseReelScope {
        ShowcaseTier = 0,
        FilteredList = 1,
        AllDefinitions = 2
    }

    public sealed partial class IsoFxPreviewWindow : EditorWindow {
        private sealed class CachedShape2DPreview {
            public string Name;
            public int Resolution;
            public int GridCols;
            public int GridRows;
            public bool IsFlipbook;
            public ShapeTextureHandle Handle;
        }

        private sealed class CachedMesh3DInfo {
            public string Name;
            public CustomMesh3DMetrics Metrics;
        }

        private struct TrackToggleItem {
            public string Key;
            public string Tag;
            public string Name;
            public string Kind;
        }

        private sealed class DefinitionListEntry {
            public IFxDefinition Definition;
            public string Id;
            public string DisplayName;
            public string CategoryLabel;
            public string DurationLong;
            public string DurationShort;
            public string SubLineWide;
            public string Tooltip;
            public string CachedTitleText;
            public string CachedSubText;
            public int CachedTitleWidth = -1;
            public int CachedSubWidth = -1;
            public int CachedSubMode = -1;
        }

        private const float MinCameraDistance = 2.0f;
        private const float MaxCameraDistance = 96.0f;
        private const int MinViewportPixels = 128;
        private const int MaxInteractiveViewportPixels = 1280;
        private const float DefaultLeftPaneWidth = 240f;
        private const float MinLeftPaneWidth = 150f;
        private const float MaxLeftPaneWidth = 460f;
        private const float DefaultRightPaneWidth = 276f;
        private const float MinRightPaneWidth = 190f;
        private const float MaxRightPaneWidth = 440f;
        private const float MinCenterPaneWidth = 240f;
        private const float SplitterWidth = 5f;
        private const string LeftPaneWidthPrefKey = "FxStudio.PreviewWindow.LeftPaneWidth";
        private const string RightPaneWidthPrefKey = "FxStudio.PreviewWindow.RightPaneWidth";

        private static readonly string[] ViewportModeLabels = {
            "Beauty",
            "Overdraw",
            "Bounds",
            "Tracks"
        };

        private static readonly string[] SpeedLabels = { "0.25x", "0.5x", "1x", "2x" };
        private static readonly float[] SpeedValues = { 0.25f, 0.5f, 1.0f, 2.0f };
        private static readonly string[] TimelineFpsLabels = { "30", "60" };
        private static readonly int[] TimelineFpsValues = { 30, 60 };
        private static readonly string[] SequenceFpsLabels = { "15", "30", "60" };
        private static readonly int[] SequenceFpsValues = { 15, 30, 60 };
        private static readonly string[] DebugTileResLabels = { "512", "640", "768", "1024" };
        private static readonly int[] DebugTileResValues = { 512, 640, 768, 1024 };
        private static readonly string[] CategoryFilterLabels = BuildCategoryFilterLabelsStatic();

        [SerializeField] private string _selectedFxId = string.Empty;
        [SerializeField] private string _searchQuery = string.Empty;
        [SerializeField] private int _categoryFilterIndex = -1;
        [SerializeField] private float _scale = 1.0f;
        [SerializeField] private float _variantScale = 1.0f;
        [SerializeField] private uint _seed = 1234u;

        [SerializeField] private StagePerspective _perspective = StagePerspective.TopDownIso;
        [SerializeField] private StageLightingPreset _lighting = StageLightingPreset.Auto;
        [SerializeField] private PreviewViewportMode _viewportMode = PreviewViewportMode.Beauty;
        [SerializeField] private FxCameraFramingMode _framingMode = FxCameraFramingMode.AutoFitBounds;
        [SerializeField] private StageAntiAliasingMode _antiAliasing = StageAntiAliasingMode.Msaa4x;
        [SerializeField] private DummySpacingPreset _dummySpacing = DummySpacingPreset.CombatCompact;
        [SerializeField] private float _fxFacingYaw;
        [SerializeField] private bool _useCustomOrbit;
        [SerializeField] private float _orbitPitch = 48f;
        [SerializeField] private float _orbitYaw = 45f;
        [SerializeField] private float _cameraDistance = 8.0f;

        [SerializeField] private bool _showFloor = true;
        [SerializeField] private bool _showCaster = true;
        [SerializeField] private bool _showTarget = true;
        [SerializeField] private bool _showTargetRing;
        [SerializeField] private bool _autoTargetByCategory = true;
        [SerializeField] private bool _enableProjectileFlight = true;
        [SerializeField] private bool _enableActPlayback = true;
        [SerializeField] private bool _enableShowcaseCameraDynamics;
        [SerializeField] private bool _showBoundsOverlay = true;

        [SerializeField] private float _currentTime;
        [SerializeField] private int _fps = 60;
        [SerializeField] private int _speedIndex = 2;
        [SerializeField] private bool _isPlaying;
        [SerializeField] private bool _loopOverride = true;

        [SerializeField] private FxResolutionPreset _exportResolutionPreset = FxResolutionPreset.FHD_1080p;
        [SerializeField] private FxExportDirectionMode _exportDirectionMode = FxExportDirectionMode.UseCurrentView;
        [SerializeField] private FxVideoExportMode _exportVideoMode = FxVideoExportMode.CleanBeauty;
        [SerializeField] private float _exportCustomPitch = 48f;
        [SerializeField] private float _exportCustomYaw = 45f;
        [SerializeField] private bool _exportCleanWatermark = true;
        [SerializeField] private bool _exportCleanPng = true;
        [SerializeField] private int _sequenceExportFps = 30;
        [SerializeField] private float _contactSheetFps = 2.0f;
        [SerializeField] private bool _contactSheetDebugOverlays;
        [SerializeField] private float _exportVideoFps = 60.0f;
        [SerializeField] private List<float> _exportVideoSpeeds = new List<float>();
        [SerializeField] private bool _videoIncludeOverdraw = true;
        [SerializeField] private float _debugModelFps = 1.0f;
        [SerializeField] private int _debugModelTileSize = 768;
        [SerializeField] private bool _debugModelIncludeQuad = true;
        [SerializeField] private bool _debugModelIncludeJson = true;
        [SerializeField] private bool _debugModelIncludeVideo;
        [SerializeField] private ShowcaseReelScope _reelScope = ShowcaseReelScope.ShowcaseTier;
        [SerializeField] private bool _reelShowLowerThirdLabel = true;
        [SerializeField] private bool _reelIncludeAudio = true;
        [SerializeField] private string _exportDirectory = string.Empty;
        [SerializeField] private string _unityAssetExportFolder = FxEditorExportService.DefaultUnityAssetExportFolder;
        [SerializeField] private float _leftPaneWidth = DefaultLeftPaneWidth;
        [SerializeField] private float _rightPaneWidth = DefaultRightPaneWidth;
        [SerializeField] private bool _showCustomAssetsFoldout;

        private readonly List<IFxDefinition> _definitions = new List<IFxDefinition>(32);
        private readonly List<DefinitionListEntry> _definitionEntries = new List<DefinitionListEntry>(32);
        private readonly List<DefinitionListEntry> _filteredEntries = new List<DefinitionListEntry>(64);
        private string _filteredSearchCache;
        private int _filteredCatCache = int.MinValue;
        private int _filteredSourceCount = -1;
        private float _leftScrollViewHeight = 420f;
        private readonly List<CachedShape2DPreview> _cachedShape2DPreviews = new List<CachedShape2DPreview>(4);
        private readonly List<CachedMesh3DInfo> _cachedMesh3DInfos = new List<CachedMesh3DInfo>(4);
        private readonly List<TrackToggleItem> _trackToggles = new List<TrackToggleItem>(16);
        private readonly HashSet<string> _mutedTrackKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<TrackTelemetryEntry> _cachedTrackTelemetry = new List<TrackTelemetryEntry>(16);
        private readonly Dictionary<string, float> _cachedFloorClipMinYByTag =
            new Dictionary<string, float>(16, StringComparer.Ordinal);
        private readonly FxFrameSnapshot _snapshot = new FxFrameSnapshot();

        private IsoStagingRig _rig;
        private IFxDefinition _activeDefinition;
        private RenderTexture _previewRt;
        private RenderTexture _heatmapRt;
        private Texture2D _diagnosticTex;
        private FxAuditReport _lastAuditReport;
        private string _lastExportSummary = string.Empty;
        private string _lastExportPath = string.Empty;
        private string _mountErrorMessage = string.Empty;
        private string _renderErrorMessage = string.Empty;

        private Vector2 _leftScroll;
        private Vector2 _rightScroll;
        private Rect _lastViewportRect;
        private int _desiredWidth = 512;
        private int _desiredHeight = 512;
        private double _lastEditorTickTime;
        private double _nextPlaybackRenderTime;
        private double _lastBusyRepaintTime;
        private double _lastRenderWallTime;
        private double _lastScrubSimTime;
        private double _lastFloorClipCheckTime;
        private float _measuredPreviewFps;
        private float _lastPreviewFrameMs;
        private bool _scrubPending;
        private float _pendingStepDeltaWall;
        private bool _incrementalSimReady;
        private bool _readyAfterEnable;
        private bool _needsRefreshDefinitions = true;
        private bool _needsRender = true;
        private bool _needsSimulate = true;
        private bool _needsMount = true;
        private bool _inEditorUpdate;

        private bool _isDraggingLeftSplitter;
        private bool _isDraggingRightSplitter;
        private bool _mutedTracksDirty = true;
        private volatile bool _isReloading;
        private bool _wantsBackgroundTick;

        private GUIStyle _hudLabelStyle;
        private GUIStyle _badgeHitStopStyle;
        private GUIStyle _statusBannerStyle;
        private GUIStyle _toolbarStatusStyle;
        private GUIStyle _listTitleStyle;
        private GUIStyle _listMetaStyle;
        private GUIStyle _listDurationStyle;

        [MenuItem("FxStudio/FX Preview Window", priority = 10)]
        public static void OpenWindow() {
            var win = GetWindow<IsoFxPreviewWindow>("FX Preview");
            win.minSize = new Vector2(820f, 540f);
            win.Show();
        }

        public static void OpenWithFx(string fxId) {
            var win = GetWindow<IsoFxPreviewWindow>("FX Preview");
            win.minSize = new Vector2(820f, 540f);
            win.SelectDefinitionById(fxId);
            win.Show();
            win.Focus();
        }

        public static IsoFxPreviewWindow FindOpenWindowForFx(string fxId) {
            IsoFxPreviewWindow[] windows = Resources.FindObjectsOfTypeAll<IsoFxPreviewWindow>();
            string trimmed = !string.IsNullOrWhiteSpace(fxId) ? fxId.Trim() : string.Empty;

            for (int i = 0; i < windows.Length; i++) {
                IsoFxPreviewWindow win = windows[i];
                if (win == null || win._rig == null || win._rig.IsDisposed || win._rig.MountedFx == null || win._rig.MountedFx.IsDisposed) {
                    continue;
                }

                if (trimmed.Length == 0) {
                    return win;
                }

                FxCompiledInstance inst = win._rig.MountedFx;
                string candidateId = inst.Blueprint?.Meta.Id ?? string.Empty;
                string candidateClass = inst.Definition != null ? inst.Definition.GetType().Name : string.Empty;
                if (string.Equals(candidateId, trimmed, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidateClass, trimmed, StringComparison.OrdinalIgnoreCase)) {
                    return win;
                }
            }

            return null;
        }

        public bool ApplyLiveUniformOverride(
            string propertyName,
            string trackName,
            string valueType,
            float floatValue,
            int intValue,
            Vector4 vectorValue,
            Color colorValue,
            out string error) {
            error = null;
            if (string.IsNullOrWhiteSpace(propertyName)) {
                error = "Uniform propertyName cannot be null or empty.";
                return false;
            }

            if (_rig == null || _rig.IsDisposed || _rig.MountedFx == null || _rig.MountedFx.IsDisposed) {
                error = "No mounted FX instance is active in this IsoFxPreviewWindow.";
                return false;
            }

            string trimmedName = propertyName.Trim();
            string resolvedTrack = !string.IsNullOrWhiteSpace(trackName) ? trackName.Trim() : null;
            string normalizedType = (valueType ?? string.Empty).Trim().ToLowerInvariant();

            try {
                FxCompiledInstance targetInstance = _rig.MountedFx;
                switch (normalizedType) {
                    case "float":
                        targetInstance.ApplyLiveUniformFloat(trimmedName, floatValue, resolvedTrack);
                        break;

                    case "int":
                        targetInstance.ApplyLiveUniformFloat(trimmedName, intValue, resolvedTrack);
                        break;

                    case "vector":
                    case "vector2":
                    case "vec2":
                    case "vector3":
                    case "vec3":
                    case "vector4":
                    case "vec4":
                        targetInstance.ApplyLiveUniformVector(trimmedName, vectorValue, resolvedTrack);
                        break;

                    case "color":
                    case "col":
                        targetInstance.ApplyLiveUniformColor(trimmedName, colorValue, resolvedTrack);
                        break;

                    default:
                        error = $"Unsupported uniform valueType '{valueType}' for '{trimmedName}'. Use 'float', 'int', 'vector2', 'vector3', 'vector4', or 'color'.";
                        return false;
                }
            } catch (Exception ex) {
                error = $"Failed to apply uniform '{trimmedName}': {ex.Message}";
                return false;
            }

            _needsRender = true;
            UpdateBackgroundWakeState();
            Repaint();
            return true;
        }

        public void SelectDefinitionById(string fxId) {
            if (string.IsNullOrWhiteSpace(fxId)) {
                return;
            }

            _selectedFxId = fxId;
            if (IsEditorBusyForPreview()) {
                _needsRefreshDefinitions = true;
                _needsMount = true;
                _needsSimulate = true;
                _needsRender = true;
                UpdateBackgroundWakeState();
                PumpEditorLoop();
                return;
            }

            if (_definitions.Count == 0) {
                RefreshDefinitions();
            }

            for (int i = 0; i < _definitions.Count; i++) {
                if (string.Equals(_definitions[i].Meta.Id, fxId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(_definitions[i].GetType().Name, fxId, StringComparison.OrdinalIgnoreCase)) {
                    SelectDefinition(_definitions[i]);
                    UpdateBackgroundWakeState();
                    PumpEditorLoop();
                    return;
                }
            }
        }

        private static void PumpEditorLoop() {
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private bool IsEditorBusyForPreview() {
            return _isReloading ||
                   !_readyAfterEnable ||
                   EditorApplication.isCompiling ||
                   EditorApplication.isUpdating ||
                   IsoFxCompileStateTracker.IsCompiling ||
                   IsoFxCompileStateTracker.IsAwaitingAssemblyReload ||
                   !IsoFxCompileStateTracker.IsEditorReadyAfterReload;
        }

        private void OnEnable() {
            _lastEditorTickTime = EditorApplication.timeSinceStartup;
            _nextPlaybackRenderTime = _lastEditorTickTime;
            _lastBusyRepaintTime = 0.0;
            _readyAfterEnable = false;
            _isReloading = false;
            _needsRefreshDefinitions = true;
            _needsMount = true;
            _needsSimulate = true;
            _needsRender = true;
            _mountErrorMessage = string.Empty;
            _renderErrorMessage = string.Empty;

            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            CompilationPipeline.compilationStarted -= OnCompilationStarted;
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.compilationFinished -= OnCompilationFinished;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            FxCustomAssetSyncService.OnCustomAssetsChanged -= OnCustomAssetsChanged;
            FxCustomAssetSyncService.OnCustomAssetsChanged += OnCustomAssetsChanged;

            if (string.IsNullOrWhiteSpace(_exportDirectory)) {
                _exportDirectory = FxEditorExportService.GetDefaultExportsDirectory();
            }

            if (EditorPrefs.HasKey(LeftPaneWidthPrefKey)) {
                _leftPaneWidth = EditorPrefs.GetFloat(LeftPaneWidthPrefKey, DefaultLeftPaneWidth);
            }

            _leftPaneWidth = Mathf.Clamp(_leftPaneWidth, MinLeftPaneWidth, MaxLeftPaneWidth);

            if (EditorPrefs.HasKey(RightPaneWidthPrefKey)) {
                _rightPaneWidth = EditorPrefs.GetFloat(RightPaneWidthPrefKey, DefaultRightPaneWidth);
            }

            _rightPaneWidth = Mathf.Clamp(_rightPaneWidth, MinRightPaneWidth, MaxRightPaneWidth);

            UpdateBackgroundWakeState();
            PumpEditorLoop();
            EditorApplication.delayCall += MarkReadyAfterEnable;
        }

        private void OnBecameVisible() {
            if (_isReloading) {
                return;
            }

            UpdateBackgroundWakeState();
            PumpEditorLoop();
        }

        private void OnDisable() {
            EditorApplication.update -= OnEditorUpdate;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            CompilationPipeline.compilationStarted -= OnCompilationStarted;
            CompilationPipeline.compilationFinished -= OnCompilationFinished;
            FxCustomAssetSyncService.OnCustomAssetsChanged -= OnCustomAssetsChanged;
            _readyAfterEnable = false;
            _wantsBackgroundTick = false;
            DisposePreviewResources();
        }

        private void OnDestroy() {
            _wantsBackgroundTick = false;
            DisposePreviewResources();
        }

        private void UpdateBackgroundWakeState() {
            _wantsBackgroundTick = !_isReloading && (
                IsEditorBusyForPreview() ||
                _needsRefreshDefinitions ||
                _needsMount ||
                _needsSimulate ||
                _needsRender ||
                (_isPlaying && _activeDefinition != null && string.IsNullOrEmpty(_mountErrorMessage)));
        }

        private void MarkReadyAfterEnable() {
            if (this == null || _isReloading) {
                return;
            }

            if (EditorApplication.isCompiling ||
                EditorApplication.isUpdating ||
                !IsoFxCompileStateTracker.IsEditorReadyAfterReload) {
                UpdateBackgroundWakeState();
                PumpEditorLoop();
                EditorApplication.delayCall += MarkReadyAfterEnable;
                return;
            }

            if (!_readyAfterEnable) {
                _readyAfterEnable = true;
                _needsRefreshDefinitions = true;
                _needsMount = true;
                _needsSimulate = true;
                _needsRender = true;
            }

            UpdateBackgroundWakeState();
            PumpEditorLoop();
            Repaint();
        }

        private void OnBeforeAssemblyReload() {
            _isReloading = true;
            _readyAfterEnable = false;
            _wantsBackgroundTick = false;
            DisposePreviewResources();
        }

        private void OnCompilationStarted(object _) {
            _needsRefreshDefinitions = true;
            _needsMount = true;
            _needsSimulate = true;
            _needsRender = true;
            UpdateBackgroundWakeState();
            PumpEditorLoop();
            Repaint();
        }

        private void OnCompilationFinished(object _) {
            _needsRefreshDefinitions = true;
            _needsMount = true;
            _needsSimulate = true;
            _needsRender = true;
            UpdateBackgroundWakeState();
            PumpEditorLoop();
            Repaint();
        }

        private void OnCustomAssetsChanged() {
            if (this == null || _isReloading) {
                return;
            }

            _needsRefreshDefinitions = true;
            _needsMount = true;
            _needsSimulate = true;
            _needsRender = true;
            UpdateBackgroundWakeState();
            PumpEditorLoop();
            Repaint();
        }

        private void OnEditorUpdate() {
            if (_inEditorUpdate || this == null || _isReloading) {
                return;
            }

            _inEditorUpdate = true;
            try {
                if (!_readyAfterEnable &&
                    !EditorApplication.isCompiling &&
                    !EditorApplication.isUpdating &&
                    !IsoFxCompileStateTracker.IsCompiling &&
                    !IsoFxCompileStateTracker.IsAwaitingAssemblyReload &&
                    IsoFxCompileStateTracker.IsEditorReadyAfterReload) {
                    _readyAfterEnable = true;
                    _needsRefreshDefinitions = true;
                    _needsMount = true;
                    _needsSimulate = true;
                    _needsRender = true;
                }

                if (IsEditorBusyForPreview()) {
                    _lastEditorTickTime = EditorApplication.timeSinceStartup;
                    UpdateBackgroundWakeState();
                    PumpEditorLoop();
                    if (_lastEditorTickTime - _lastBusyRepaintTime >= 0.2) {
                        _lastBusyRepaintTime = _lastEditorTickTime;
                        Repaint();
                    }

                    return;
                }

                if (_needsRefreshDefinitions) {
                    _needsRefreshDefinitions = false;
                    RefreshDefinitions();
                    _needsMount = true;
                    _needsSimulate = true;
                    _needsRender = true;
                }

                if (_rig == null || _rig.IsDisposed) {
                    EnsureRigInitialized();
                    _needsMount = true;
                    _needsSimulate = true;
                    _needsRender = true;
                }

                if (_rig == null || _rig.IsDisposed) {
                    UpdateBackgroundWakeState();
                    return;
                }

                double now = EditorApplication.timeSinceStartup;
                if (_needsMount) {
                    MountSelectedDefinition();
                    _needsSimulate = true;
                    _needsRender = true;
                }

                if (_scrubPending && now - _lastScrubSimTime >= (1.0 / 30.0)) {
                    _scrubPending = false;
                    _lastScrubSimTime = now;
                    _needsSimulate = true;
                    _needsRender = true;
                }

                if (_isPlaying && _activeDefinition != null && string.IsNullOrEmpty(_mountErrorMessage)) {
                    double frameInterval = 1.0 / Mathf.Clamp(_fps, 30, 60);
                    double tolerance = frameInterval * 0.35;
                    if (now + tolerance < _nextPlaybackRenderTime && !_needsRender) {
                        UpdateBackgroundWakeState();
                        return;
                    }

                    if (_nextPlaybackRenderTime <= 0.0 || now - _nextPlaybackRenderTime > frameInterval * 2.0) {
                        _nextPlaybackRenderTime = now + frameInterval;
                    } else {
                        _nextPlaybackRenderTime = Math.Max(now, _nextPlaybackRenderTime + frameInterval);
                    }

                    float dt = (float)Math.Clamp(now - _lastEditorTickTime, 0.0, 0.1);
                    _lastEditorTickTime = now;

                    if (dt > 1e-5f) {
                        float speed = SpeedValues[Mathf.Clamp(_speedIndex, 0, SpeedValues.Length - 1)];
                        float deltaWall = dt * speed;
                        float maxTime = ComputeTimelineMaxSeconds(_activeDefinition);
                        bool isNativeLoop = _activeDefinition.Meta.IsLooping;
                        bool shouldLoop = isNativeLoop || _loopOverride;

                        _currentTime += deltaWall;
                        if (_currentTime >= maxTime) {
                            if (shouldLoop) {
                                if (!isNativeLoop) {
                                    // Reset cleanly at t=0f (0 substeps) instead of triggering full-duration resimulation
                                    _currentTime = 0f;
                                    _incrementalSimReady = false;
                                } else {
                                    _currentTime = Mathf.Repeat(_currentTime, Mathf.Max(0.01f, maxTime));
                                }
                            } else {
                                _currentTime = maxTime;
                                _isPlaying = false;
                            }
                        }

                        _pendingStepDeltaWall = deltaWall;
                        _needsSimulate = true;
                        _needsRender = true;
                    }
                } else {
                    _lastEditorTickTime = now;
                }

                if (_needsRender) {
                    RenderPreviewNow();
                    Repaint();
                }

                UpdateBackgroundWakeState();
                double targetInterval = 1.0 / Mathf.Clamp(_fps, 30, 60);
                if (IsEditorBusyForPreview() || _needsMount) {
                    PumpEditorLoop();
                } else if (_wantsBackgroundTick &&
                           EditorWindow.focusedWindow != this &&
                           (now - _lastRenderWallTime) >= targetInterval) {
                    PumpEditorLoop();
                } else if (_isPlaying && (now - _lastRenderWallTime) >= targetInterval * 1.45) {
                    PumpEditorLoop();
                }
            } finally {
                _inEditorUpdate = false;
            }
        }

        private void ComputeEffectivePaneWidths(out float leftW, out float centerW, out float rightW) {
            float usable = Mathf.Max(MinLeftPaneWidth + MinCenterPaneWidth + MinRightPaneWidth, position.width - SplitterWidth * 2f - 4f);
            leftW = Mathf.Clamp(_leftPaneWidth, MinLeftPaneWidth, MaxLeftPaneWidth);
            rightW = Mathf.Clamp(_rightPaneWidth, MinRightPaneWidth, MaxRightPaneWidth);

            float maxSideBudget = Mathf.Max(MinLeftPaneWidth + MinRightPaneWidth, usable - MinCenterPaneWidth);
            float sideTotal = leftW + rightW;
            if (sideTotal > maxSideBudget) {
                float excess = sideTotal - maxSideBudget;
                float leftSlack = leftW - MinLeftPaneWidth;
                float rightSlack = rightW - MinRightPaneWidth;
                float totalSlack = leftSlack + rightSlack;
                if (totalSlack > 0.01f) {
                    leftW -= excess * (leftSlack / totalSlack);
                    rightW -= excess * (rightSlack / totalSlack);
                }

                leftW = Mathf.Max(MinLeftPaneWidth, leftW);
                rightW = Mathf.Max(MinRightPaneWidth, rightW);
            }

            centerW = Mathf.Max(MinCenterPaneWidth, usable - leftW - rightW);
        }

        private void OnGUI() {
            EnsureStyles();

            DrawTopToolbar();

            ComputeEffectivePaneWidths(out float leftW, out float centerW, out float rightW);
            EditorGUILayout.BeginHorizontal();
            DrawDefinitionListPane(leftW);
            DrawLeftPaneSplitter(rightW);
            DrawCenterViewportAndTimeline(centerW);
            DrawRightPaneSplitter(leftW);
            DrawInspectorPane(rightW);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawTopToolbar() {
            bool busy = IsEditorBusyForPreview();
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

            using (new EditorGUI.DisabledScope(busy)) {
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(52f))) {
                    _needsRefreshDefinitions = true;
                    _needsMount = true;
                    _needsSimulate = true;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                    PumpEditorLoop();
                }

                if (_activeDefinition != null && GUILayout.Button("Ping", EditorStyles.toolbarButton, GUILayout.Width(38f))) {
                    PingActiveDefinitionSource();
                }
            }

            GUILayout.Space(4f);
            float modeToolbarW = position.width < 920f ? 204f : 228f;
            EditorGUI.BeginChangeCheck();
            _viewportMode = (PreviewViewportMode)GUILayout.Toolbar(
                (int)_viewportMode,
                ViewportModeLabels,
                EditorStyles.toolbarButton,
                GUILayout.Width(modeToolbarW));
            if (EditorGUI.EndChangeCheck()) {
                _needsRender = true;
                UpdateBackgroundWakeState();
            }

            GUILayout.Space(3f);
            _showBoundsOverlay = GUILayout.Toggle(
                _showBoundsOverlay,
                new GUIContent("Wire", "Toggle 3D Bounds Wireframe overlay on Beauty viewport"),
                EditorStyles.toolbarButton,
                GUILayout.Width(42f));

            EditorGUI.BeginChangeCheck();
            bool autoFrameToggle = GUILayout.Toggle(
                _framingMode == FxCameraFramingMode.AutoFitBounds,
                new GUIContent("Auto-Fit", "Toggle automatic camera framing to fit FX bounds"),
                EditorStyles.toolbarButton,
                GUILayout.Width(54f));
            if (EditorGUI.EndChangeCheck()) {
                _framingMode = autoFrameToggle ? FxCameraFramingMode.AutoFitBounds : FxCameraFramingMode.FixedDistance;
                _needsRender = true;
                UpdateBackgroundWakeState();
            }

            bool attachAudit = FxAuditPreferences.AttachAuditMessages;
            bool nextAttachAudit = GUILayout.Toggle(
                attachAudit,
                new GUIContent(
                    "Audit Msg",
                    "Attach Audit Messages: when OFF, warnings and advisories are suppressed in Preview (PreviewPreference profile). MCP endpoints default to Strict."),
                EditorStyles.toolbarButton,
                GUILayout.Width(68f));
            if (nextAttachAudit != attachAudit) {
                FxAuditPreferences.AttachAuditMessages = nextAttachAudit;
                Repaint();
            }

            GUILayout.Space(4f);
            using (new EditorGUI.DisabledScope(busy || _activeDefinition == null)) {
                if (EditorGUILayout.DropdownButton(
                    new GUIContent("Export", "Export PNG frame, Contact Sheet, MP4 video, Debug package, or Prefab"),
                    FocusType.Passive,
                    EditorStyles.toolbarDropDown,
                    GUILayout.Width(64f))) {
                    ShowExportDropdownMenu();
                }
            }

            GUILayout.Space(4f);
            if (busy) {
                GUILayout.Label(
                    new GUIContent("Updating / Compiling...", "Updating / Compiling FX assets"),
                    _toolbarStatusStyle,
                    GUILayout.MinWidth(40f),
                    GUILayout.ExpandWidth(true));
            } else if (_activeDefinition != null) {
                FxMeta meta = _activeDefinition.Meta;
                string perfSuffix = _measuredPreviewFps > 0.1f
                    ? string.Format(CultureInfo.InvariantCulture, " | {0:0} fps ({1:0.0}ms)", _measuredPreviewFps, _lastPreviewFrameMs)
                    : string.Empty;
                string fullStatus = $"{meta.Id} | {meta.Category} | {meta.BudgetTier} | {meta.Duration:0.00}s{(meta.IsLooping ? " (Loop)" : string.Empty)}{perfSuffix}";
                GUILayout.Label(
                    new GUIContent(fullStatus, fullStatus),
                    _toolbarStatusStyle,
                    GUILayout.MinWidth(40f),
                    GUILayout.ExpandWidth(true));
            } else {
                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.EndHorizontal();
        }

        private void ShowExportDropdownMenu() {
            if (IsEditorBusyForPreview()) {
                return;
            }

            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Export Current Frame PNG (Active Mode)"), false, ExportActiveFramePng);
            menu.AddItem(new GUIContent("Export Frame PNG (Clean Beauty)"), false, () => ExportFramePngWithMode(FxExportImageMode.Beauty, cleanOutput: true));
            menu.AddItem(new GUIContent("Export Frame PNG (Annotated Beauty)"), false, () => ExportFramePngWithMode(FxExportImageMode.Beauty, cleanOutput: false));
            menu.AddItem(new GUIContent("Export Frame PNG (Overdraw Heatmap)"), false, () => ExportFramePngWithMode(FxExportImageMode.OverdrawHeatmap, cleanOutput: false));
            menu.AddItem(new GUIContent("Export Frame PNG (Bounds Wireframe)"), false, () => ExportFramePngWithMode(FxExportImageMode.BoundsWireframe, cleanOutput: false));
            menu.AddItem(new GUIContent("Export Frame PNG (Track Attribution)"), false, () => ExportFramePngWithMode(FxExportImageMode.TrackAttribution, cleanOutput: false));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent($"Export Debug for Model (High-Res Sheet <= 1fps: {_debugModelFps:0.##}fps)"), false, ExportActiveDebugForModel);
            menu.AddItem(new GUIContent($"Export Contact Sheet PNG ({_contactSheetFps:0.##} fps)"), false, ExportActiveContactSheetPng);
            menu.AddItem(new GUIContent("Export Clean Beauty MP4 (16:9 1080p 60fps)"), false, ExportCleanBeauty1080pMp4);
            menu.AddItem(new GUIContent("Export Debug Comparison MP4"), false, ExportDebugComparisonMp4);
            menu.AddItem(new GUIContent("Export Showcase Reel MP4 (1080p + SFX)"), false, ExportShowcaseReel1080pMp4);
            menu.AddItem(new GUIContent($"Export PNG Sequence ({_sequenceExportFps} fps)"), false, ExportActivePngSequence);
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Export Audit & Telemetry JSON"), false, ExportActiveAuditAndTelemetryJson);
            menu.AddItem(new GUIContent("Export ProceduralTextureAtlas PNG + JSON"), false, ExportProceduralAtlas);
            if (!Application.isPlaying) {
                menu.AddItem(new GUIContent("Bake Prefab + Thumbnail PNG"), false, BakeSelectedWithThumbnail);
            } else {
                menu.AddDisabledItem(new GUIContent("Bake Prefab + Thumbnail PNG (Stop Play Mode)"));
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Open Exports Folder"), false, OpenExportsFolder);
            menu.ShowAsContext();
        }

        private void DrawDefinitionListPane(float paneWidth) {
            EditorGUILayout.BeginVertical(GUILayout.Width(paneWidth));

            bool hasSearch = !string.IsNullOrWhiteSpace(_searchQuery);
            if (_filteredSearchCache != _searchQuery ||
                _filteredCatCache != _categoryFilterIndex ||
                _filteredSourceCount != _definitionEntries.Count) {
                _filteredSearchCache = _searchQuery;
                _filteredCatCache = _categoryFilterIndex;
                _filteredSourceCount = _definitionEntries.Count;
                _filteredEntries.Clear();

                for (int i = 0; i < _definitionEntries.Count; i++) {
                    DefinitionListEntry entry = _definitionEntries[i];
                    if (_categoryFilterIndex >= 0 && (int)entry.Definition.Meta.Category != _categoryFilterIndex) {
                        continue;
                    }

                    if (hasSearch &&
                        entry.Id.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0 &&
                        entry.DisplayName.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0) {
                        continue;
                    }

                    _filteredEntries.Add(entry);
                }
            }

            int matchedCount = _filteredEntries.Count;
            EditorGUILayout.LabelField($"FX Library ({matchedCount}/{_definitionEntries.Count})", EditorStyles.boldLabel);

            _searchQuery = EditorGUILayout.TextField(_searchQuery, EditorStyles.toolbarSearchField);

            bool compactRow = _leftPaneWidth < 185f;
            float prevLabelWidth = EditorGUIUtility.labelWidth;
            int popupIdx = _categoryFilterIndex + 1;
            int nextPopupIdx;
            if (compactRow) {
                nextPopupIdx = EditorGUILayout.Popup(popupIdx, CategoryFilterLabels);
            } else {
                EditorGUIUtility.labelWidth = Mathf.Clamp(_leftPaneWidth * 0.30f, 44f, 66f);
                nextPopupIdx = EditorGUILayout.Popup("Category", popupIdx, CategoryFilterLabels);
            }

            _categoryFilterIndex = nextPopupIdx - 1;
            EditorGUIUtility.labelWidth = prevLabelWidth;

            EditorGUILayout.Space(3f);
            _leftScroll = EditorGUILayout.BeginScrollView(_leftScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, "box");

            bool showWideSubline = _leftPaneWidth >= 205f;
            int subMode = showWideSubline ? 2 : (compactRow ? 0 : 1);
            float rowHeight = compactRow ? 32f : 38f;
            float rowPitch = rowHeight + 1f;
            float durWidth = compactRow ? 32f : 38f;
            Vector2 mousePos = Event.current.mousePosition;
            bool isRepaint = Event.current.type == EventType.Repaint;
            bool isClick = Event.current.type == EventType.MouseDown && Event.current.button == 0;
            string activeId = _activeDefinition != null ? _activeDefinition.Meta.Id : string.Empty;

            if (matchedCount > 0) {
                int firstVisible = Mathf.Max(0, Mathf.FloorToInt(_leftScroll.y / rowPitch) - 1);
                int lastVisible = Mathf.Min(matchedCount - 1, Mathf.CeilToInt((_leftScroll.y + _leftScrollViewHeight) / rowPitch) + 1);

                if (firstVisible > 0) {
                    GUILayout.Space(firstVisible * rowPitch);
                }

                for (int i = firstVisible; i <= lastVisible; i++) {
                    DefinitionListEntry entry = _filteredEntries[i];
                    Rect rowRect = GUILayoutUtility.GetRect(0f, rowHeight, GUILayout.ExpandWidth(true));
                    bool selected = activeId.Length > 0 && string.Equals(activeId, entry.Id, StringComparison.Ordinal);
                    bool hovered = rowRect.Contains(mousePos);

                    if (isClick && hovered) {
                        SelectDefinition(entry.Definition);
                        Event.current.Use();
                        Repaint();
                    }

                    if (isRepaint) {
                        Color cardColor;
                        if (selected) {
                            cardColor = new Color(0.20f, 0.39f, 0.62f, 0.92f);
                        } else if (hovered) {
                            cardColor = new Color(0.26f, 0.28f, 0.32f, 0.85f);
                        } else {
                            cardColor = EditorGUIUtility.isProSkin
                                ? new Color(0.20f, 0.21f, 0.23f, 0.55f)
                                : new Color(0.84f, 0.85f, 0.87f, 0.65f);
                        }

                        EditorGUI.DrawRect(rowRect, cardColor);
                        if (selected) {
                            EditorGUI.DrawRect(
                                new Rect(rowRect.x, rowRect.y, 3f, rowRect.height),
                                new Color(0.45f, 0.78f, 1.0f, 1.0f));
                        }

                        EditorGUI.DrawRect(
                            new Rect(rowRect.x, rowRect.yMax - 1f, rowRect.width, 1f),
                            new Color(0f, 0f, 0f, 0.22f));

                        float padL = selected ? 7f : 5f;
                        float contentW = Mathf.Max(40f, rowRect.width - padL - 6f);
                        float titleW = Mathf.Max(20f, contentW - durWidth - 4f);
                        float lineH = compactRow ? 14f : 16f;
                        float topY = rowRect.y + (compactRow ? 2f : 3f);

                        int titleWInt = Mathf.RoundToInt(titleW);
                        if (entry.CachedTitleText == null || entry.CachedTitleWidth != titleWInt) {
                            entry.CachedTitleText = TruncateWithEllipsis(entry.DisplayName, _listTitleStyle, titleW);
                            entry.CachedTitleWidth = titleWInt;
                        }

                        GUI.Label(new Rect(rowRect.x + padL, topY, titleW, lineH), entry.CachedTitleText, _listTitleStyle);

                        string durText = compactRow ? entry.DurationShort : entry.DurationLong;
                        GUI.Label(new Rect(rowRect.xMax - durWidth - 4f, topY, durWidth, lineH), durText, _listDurationStyle);

                        int subWInt = Mathf.RoundToInt(contentW);
                        if (entry.CachedSubText == null || entry.CachedSubWidth != subWInt || entry.CachedSubMode != subMode) {
                            string rawSub = showWideSubline ? entry.SubLineWide : (compactRow ? entry.CategoryLabel : entry.Id);
                            entry.CachedSubText = TruncateWithEllipsis(rawSub, _listMetaStyle, contentW);
                            entry.CachedSubWidth = subWInt;
                            entry.CachedSubMode = subMode;
                        }

                        GUI.Label(new Rect(rowRect.x + padL, topY + (compactRow ? 13f : 16f), contentW, 14f), entry.CachedSubText, _listMetaStyle);
                    }

                    GUI.Label(rowRect, new GUIContent(string.Empty, entry.Tooltip));
                    GUILayout.Space(1f);
                }

                if (lastVisible < matchedCount - 1) {
                    GUILayout.Space((matchedCount - 1 - lastVisible) * rowPitch);
                }
            }

            EditorGUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint) {
                float viewH = GUILayoutUtility.GetLastRect().height;
                if (viewH > 40f) {
                    _leftScrollViewHeight = viewH;
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawLeftPaneSplitter(float currentRightW) {
            Rect splitterRect = GUILayoutUtility.GetRect(
                SplitterWidth,
                SplitterWidth,
                0f,
                10000f,
                GUILayout.Width(SplitterWidth),
                GUILayout.ExpandHeight(true));

            EditorGUIUtility.AddCursorRect(splitterRect, MouseCursor.ResizeHorizontal);

            Event evt = Event.current;
            bool isHovered = splitterRect.Contains(evt.mousePosition);
            if (evt.type == EventType.Repaint) {
                Color lineColor = (_isDraggingLeftSplitter || isHovered)
                    ? new Color(0.38f, 0.70f, 1.0f, 0.90f)
                    : (EditorGUIUtility.isProSkin
                        ? new Color(0.11f, 0.11f, 0.12f, 0.90f)
                        : new Color(0.62f, 0.62f, 0.64f, 0.90f));
                float lineX = splitterRect.x + Mathf.Floor((splitterRect.width - 1f) * 0.5f);
                EditorGUI.DrawRect(new Rect(lineX, splitterRect.y, (_isDraggingLeftSplitter || isHovered) ? 2f : 1f, splitterRect.height), lineColor);
            }

            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            switch (evt.GetTypeForControl(controlId)) {
                case EventType.MouseDown:
                    if (evt.button == 0 && isHovered) {
                        _isDraggingLeftSplitter = true;
                        GUIUtility.hotControl = controlId;
                        evt.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (_isDraggingLeftSplitter && GUIUtility.hotControl == controlId) {
                        float maxAllowed = Mathf.Max(MinLeftPaneWidth, Mathf.Min(MaxLeftPaneWidth, position.width - currentRightW - MinCenterPaneWidth - SplitterWidth * 2f));
                        _leftPaneWidth = Mathf.Clamp(evt.mousePosition.x, MinLeftPaneWidth, maxAllowed);
                        evt.Use();
                        Repaint();
                    }
                    break;
                case EventType.MouseUp:
                    if (_isDraggingLeftSplitter && GUIUtility.hotControl == controlId) {
                        _isDraggingLeftSplitter = false;
                        GUIUtility.hotControl = 0;
                        EditorPrefs.SetFloat(LeftPaneWidthPrefKey, _leftPaneWidth);
                        evt.Use();
                        Repaint();
                    }
                    break;
            }
        }

        private void DrawRightPaneSplitter(float currentLeftW) {
            Rect splitterRect = GUILayoutUtility.GetRect(
                SplitterWidth,
                SplitterWidth,
                0f,
                10000f,
                GUILayout.Width(SplitterWidth),
                GUILayout.ExpandHeight(true));

            EditorGUIUtility.AddCursorRect(splitterRect, MouseCursor.ResizeHorizontal);

            Event evt = Event.current;
            bool isHovered = splitterRect.Contains(evt.mousePosition);
            if (evt.type == EventType.Repaint) {
                Color lineColor = (_isDraggingRightSplitter || isHovered)
                    ? new Color(0.38f, 0.70f, 1.0f, 0.90f)
                    : (EditorGUIUtility.isProSkin
                        ? new Color(0.11f, 0.11f, 0.12f, 0.90f)
                        : new Color(0.62f, 0.62f, 0.64f, 0.90f));
                float lineX = splitterRect.x + Mathf.Floor((splitterRect.width - 1f) * 0.5f);
                EditorGUI.DrawRect(new Rect(lineX, splitterRect.y, (_isDraggingRightSplitter || isHovered) ? 2f : 1f, splitterRect.height), lineColor);
            }

            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            switch (evt.GetTypeForControl(controlId)) {
                case EventType.MouseDown:
                    if (evt.button == 0 && isHovered) {
                        _isDraggingRightSplitter = true;
                        GUIUtility.hotControl = controlId;
                        evt.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (_isDraggingRightSplitter && GUIUtility.hotControl == controlId) {
                        float maxAllowed = Mathf.Max(MinRightPaneWidth, Mathf.Min(MaxRightPaneWidth, position.width - currentLeftW - MinCenterPaneWidth - SplitterWidth * 2f));
                        _rightPaneWidth = Mathf.Clamp(position.width - evt.mousePosition.x, MinRightPaneWidth, maxAllowed);
                        evt.Use();
                        Repaint();
                    }
                    break;
                case EventType.MouseUp:
                    if (_isDraggingRightSplitter && GUIUtility.hotControl == controlId) {
                        _isDraggingRightSplitter = false;
                        GUIUtility.hotControl = 0;
                        EditorPrefs.SetFloat(RightPaneWidthPrefKey, _rightPaneWidth);
                        evt.Use();
                        Repaint();
                    }
                    break;
            }
        }

        private static string TruncateWithEllipsis(string text, GUIStyle style, float maxWidth) {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f || style == null) {
                return text ?? string.Empty;
            }

            var content = new GUIContent(text);
            if (style.CalcSize(content).x <= maxWidth) {
                return text;
            }

            const string ellipsis = "…";
            float ellW = style.CalcSize(new GUIContent(ellipsis)).x;
            float targetW = Mathf.Max(0f, maxWidth - ellW);

            int lo = 0;
            int hi = text.Length;
            while (lo < hi) {
                int mid = (lo + hi + 1) >> 1;
                content.text = text.Substring(0, mid);
                if (style.CalcSize(content).x <= targetW) {
                    lo = mid;
                } else {
                    hi = mid - 1;
                }
            }

            return lo > 0 ? text.Substring(0, lo) + ellipsis : ellipsis;
        }

        private void DrawCenterViewportAndTimeline(float centerWidth) {
            EditorGUILayout.BeginVertical(GUILayout.Width(centerWidth), GUILayout.ExpandHeight(true));

            Rect viewportRect = GUILayoutUtility.GetRect(
                180f,
                180f,
                GUILayout.ExpandWidth(true),
                GUILayout.ExpandHeight(true));

            if (Event.current.type == EventType.Repaint) {
                _lastViewportRect = viewportRect;
                float ppp = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
                int rawW = Mathf.RoundToInt(viewportRect.width * ppp);
                int rawH = Mathf.RoundToInt(viewportRect.height * ppp);
                if (rawW > MaxInteractiveViewportPixels || rawH > MaxInteractiveViewportPixels) {
                    float downscale = MaxInteractiveViewportPixels / (float)Mathf.Max(rawW, rawH);
                    rawW = Mathf.RoundToInt(rawW * downscale);
                    rawH = Mathf.RoundToInt(rawH * downscale);
                }

                int w = Mathf.Clamp(rawW, MinViewportPixels, MaxInteractiveViewportPixels);
                int h = Mathf.Clamp(rawH, MinViewportPixels, MaxInteractiveViewportPixels);
                if (w != _desiredWidth || h != _desiredHeight) {
                    _desiredWidth = w;
                    _desiredHeight = h;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                }
            }

            HandleViewportInput(viewportRect);
            DrawViewportTextureAndOverlays(viewportRect);
            DrawTimelineTransportBar(centerWidth);

            EditorGUILayout.EndVertical();
        }

        private void DrawViewportTextureAndOverlays(Rect viewportRect) {
            EditorGUI.DrawRect(viewportRect, new Color(0.03f, 0.035f, 0.045f, 1f));

            if (IsEditorBusyForPreview()) {
                if (Event.current.type == EventType.Repaint) {
                    GUI.Label(viewportRect, "Compiling / Reloading FX assets...", _statusBannerStyle);
                }

                return;
            }

            Texture displayTex = _viewportMode switch {
                PreviewViewportMode.OverdrawHeatmap => _heatmapRt,
                PreviewViewportMode.TrackAttribution => _diagnosticTex,
                _ => _previewRt
            };

            if (displayTex != null) {
                GUI.DrawTexture(viewportRect, displayTex, ScaleMode.ScaleToFit, alphaBlend: false);
            }

            bool drawWireframe = (_showBoundsOverlay && _viewportMode == PreviewViewportMode.Beauty) ||
                                 _viewportMode == PreviewViewportMode.BoundsWireframe;
            if (drawWireframe) {
                Rect fittedRect = ComputeFittedTextureRect(viewportRect, displayTex);
                DrawBoundsWireframeOverlay(fittedRect);
            }

            if (Event.current.type == EventType.Repaint) {
                string activeErr = !string.IsNullOrEmpty(_mountErrorMessage)
                    ? _mountErrorMessage
                    : _renderErrorMessage;
                if (!string.IsNullOrEmpty(activeErr)) {
                    Rect errRect = new Rect(
                        viewportRect.x + 16f,
                        viewportRect.y + 34f,
                        Mathf.Max(120f, viewportRect.width - 32f),
                        Mathf.Min(110f, Mathf.Max(48f, viewportRect.height - 68f)));
                    EditorGUI.HelpBox(errRect, activeErr, MessageType.Error);
                }
            }

            if (Event.current.type == EventType.Repaint && _activeDefinition != null) {
                FxMeta meta = _activeDefinition.Meta;
                int currentFrame = Mathf.RoundToInt(_currentTime * _fps);
                float maxTime = ComputeTimelineMaxSeconds(_activeDefinition);
                string camTag = _useCustomOrbit
                    ? $"Orbit ({_orbitPitch:0}deg, {_orbitYaw:0}deg)"
                    : _perspective.ToString();
                float shownDist = _rig != null ? _rig.LastAppliedCameraDistance : _cameraDistance;

                if (_viewportMode == PreviewViewportMode.Beauty ||
                    _viewportMode == PreviewViewportMode.OverdrawHeatmap ||
                    _viewportMode == PreviewViewportMode.BoundsWireframe) {
                    ActCueSpec hudCue = (_rig != null && _rig.MountedFx != null && _rig.MountedFx.Blueprint.ActCues.Count > 0)
                        ? _rig.MountedFx.Blueprint.ActCues[0]
                        : null;
                    string timeSummary;
                    if (_enableActPlayback && hudCue != null && hudCue.GetTotalHitStopDuration() > 1e-4f) {
                        hudCue.EvaluateMultiHitTime(_currentTime, out float hudFxSimTime, out _);
                        timeSummary = string.Format(
                            CultureInfo.InvariantCulture,
                            "Stage={0:0.00}s/{1:0.00}s (FX={2:0.00}s)",
                            _currentTime,
                            maxTime,
                            hudFxSimTime);
                    } else {
                        timeSummary = string.Format(
                            CultureInfo.InvariantCulture,
                            "t={0:0.00}s / {1:0.00}s",
                            _currentTime,
                            maxTime);
                    }

                    string topHud = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} | {1} (F{2} @ {3}fps) | P={4} | {5} Dist={6:0.0}m{7} | Facing={8:0}deg",
                        meta.Id,
                        timeSummary,
                        currentFrame,
                        _fps,
                        _snapshot.AliveParticleCount,
                        camTag,
                        shownDist,
                        _framingMode == FxCameraFramingMode.AutoFitBounds ? " (Auto)" : string.Empty,
                        _fxFacingYaw);

                    Rect topHudRect = new Rect(viewportRect.x + 8f, viewportRect.y + 6f, viewportRect.width - 16f, 22f);
                    GUI.Label(topHudRect, topHud, _hudLabelStyle);

                    if (_enableActPlayback && _rig != null && _rig.ActRig != null && _rig.ActRig.IsInHitStop) {
                        Rect hitStopRect = new Rect(viewportRect.xMax - 104f, viewportRect.y + 6f, 96f, 22f);
                        EditorGUI.DrawRect(hitStopRect, new Color(0.82f, 0.26f, 0.08f, 0.94f));
                        GUI.Label(hitStopRect, "HIT-STOP", _badgeHitStopStyle);
                    }

                    string bottomHud;
                    if (_viewportMode == PreviewViewportMode.OverdrawHeatmap) {
                        bottomHud = string.Format(
                            CultureInfo.InvariantCulture,
                            "Overdraw Heatmap (GPU live) | Tier Limit {0:0.0}x | Blue=Low Cyan/Green=Mid Yellow=Limit Red/Magenta=Over",
                            FxMetricsBudget.ForTier(meta.BudgetTier).MaxOverdrawLayers);
                    } else if (_viewportMode == PreviewViewportMode.BoundsWireframe && _snapshot.HasValidBounds) {
                        Bounds b = _snapshot.WorldBounds;
                        bottomHud = string.Format(
                            CultureInfo.InvariantCulture,
                            "AABB MinY={0:0.00}m MaxY={1:0.00}m Size=({2:0.00},{3:0.00},{4:0.00}) | HintR={5:0.0}m | Alive={6}",
                            b.min.y,
                            b.max.y,
                            b.size.x,
                            b.size.y,
                            b.size.z,
                            meta.BoundsHintRadius,
                            _snapshot.AliveParticleCount);
                    } else {
                        bottomHud = "Drag: Orbit Camera  |  Scroll: Zoom (Fixed)  |  Double-Click: Reset & Auto-Fit";
                    }

                    Rect bottomHudRect = new Rect(viewportRect.x + 8f, viewportRect.yMax - 24f, viewportRect.width - 16f, 20f);
                    GUI.Label(bottomHudRect, bottomHud, _hudLabelStyle);
                }
            }
        }

        private static Rect ComputeFittedTextureRect(Rect container, Texture tex) {
            if (tex == null || tex.width <= 0 || tex.height <= 0 || container.width <= 0f || container.height <= 0f) {
                return container;
            }

            float texAspect = tex.width / (float)tex.height;
            float boxAspect = container.width / container.height;
            if (boxAspect > texAspect) {
                float w = container.height * texAspect;
                return new Rect(container.x + (container.width - w) * 0.5f, container.y, w, container.height);
            }

            float h = container.width / texAspect;
            return new Rect(container.x, container.y + (container.height - h) * 0.5f, container.width, h);
        }

        private void DrawBoundsWireframeOverlay(Rect viewportRect) {
            if (Event.current.type != EventType.Repaint ||
                !_snapshot.HasValidBounds ||
                _rig == null ||
                _rig.IsDisposed ||
                _rig.StageCamera == null) {
                return;
            }

            Camera cam = _rig.StageCamera;
            Bounds b = _snapshot.WorldBounds;
            Vector3 min = b.min;
            Vector3 max = b.max;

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

            var guiPoints = new Vector2[8];
            for (int i = 0; i < 8; i++) {
                Vector3 vp = cam.WorldToViewportPoint(corners[i]);
                if (vp.z <= 0.01f) {
                    return;
                }

                guiPoints[i] = new Vector2(
                    vp.x * viewportRect.width,
                    (1f - vp.y) * viewportRect.height);
            }

            GUI.BeginClip(viewportRect);
            try {
                Handles.BeginGUI();
                Color prevColor = Handles.color;
                Handles.color = new Color(0.25f, 0.92f, 0.70f, 0.85f);

                DrawEdge(guiPoints, 0, 1);
                DrawEdge(guiPoints, 1, 2);
                DrawEdge(guiPoints, 2, 3);
                DrawEdge(guiPoints, 3, 0);

                DrawEdge(guiPoints, 4, 5);
                DrawEdge(guiPoints, 5, 6);
                DrawEdge(guiPoints, 6, 7);
                DrawEdge(guiPoints, 7, 4);

                DrawEdge(guiPoints, 0, 4);
                DrawEdge(guiPoints, 1, 5);
                DrawEdge(guiPoints, 2, 6);
                DrawEdge(guiPoints, 3, 7);

                Handles.color = prevColor;
                Handles.EndGUI();
            } finally {
                GUI.EndClip();
            }
        }

        private static void DrawEdge(Vector2[] pts, int a, int b) {
            Handles.DrawLine(pts[a], pts[b]);
        }

        private void HandleViewportInput(Rect viewportRect) {
            if (IsEditorBusyForPreview()) {
                return;
            }

            Event evt = Event.current;
            if (!viewportRect.Contains(evt.mousePosition)) {
                return;
            }

            if (evt.type == EventType.MouseDown && evt.button == 0 && evt.clickCount == 2) {
                ResetToPresetCamera();
                evt.Use();
                return;
            }

            if (evt.type == EventType.MouseDrag && (evt.button == 0 || evt.button == 1)) {
                if (!_useCustomOrbit) {
                    SyncOrbitAnglesFromPerspective(_perspective);
                    _useCustomOrbit = true;
                }

                _orbitYaw += evt.delta.x * 0.45f;
                _orbitPitch = Mathf.Clamp(_orbitPitch + evt.delta.y * 0.35f, 5f, 89f);
                _needsRender = true;
                UpdateBackgroundWakeState();
                evt.Use();
                return;
            }

            if (evt.type == EventType.ScrollWheel) {
                if (_framingMode == FxCameraFramingMode.AutoFitBounds && _rig != null) {
                    _cameraDistance = Mathf.Clamp(_rig.LastAppliedCameraDistance, MinCameraDistance, MaxCameraDistance);
                    _framingMode = FxCameraFramingMode.FixedDistance;
                }

                float zoomStep = Mathf.Max(0.35f, _cameraDistance * 0.05f);
                _cameraDistance = Mathf.Clamp(_cameraDistance + evt.delta.y * zoomStep, MinCameraDistance, MaxCameraDistance);
                _needsRender = true;
                UpdateBackgroundWakeState();
                evt.Use();
            }
        }

        private void DrawTimelineTransportBar(float centerWidth) {
            using (new EditorGUI.DisabledScope(IsEditorBusyForPreview())) {
                EditorGUILayout.BeginVertical("box");

                float maxTime = _activeDefinition != null ? ComputeTimelineMaxSeconds(_activeDefinition) : 1.0f;
                bool compactTransport = centerWidth < 530f;

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button(_isPlaying ? "Pause" : "Play", GUILayout.Width(48f))) {
                    if (!_isPlaying && _activeDefinition != null && !(_activeDefinition.Meta.IsLooping || _loopOverride)) {
                        if (_currentTime >= maxTime - 1e-4f) {
                            _currentTime = 0f;
                            _incrementalSimReady = false;
                            _needsSimulate = true;
                        }
                    }

                    _isPlaying = !_isPlaying;
                    _lastEditorTickTime = EditorApplication.timeSinceStartup;
                    _nextPlaybackRenderTime = _lastEditorTickTime;
                    _lastRenderWallTime = 0.0;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                    if (_wantsBackgroundTick) {
                        PumpEditorLoop();
                    }
                }

                if (GUILayout.Button("|<", GUILayout.Width(26f))) {
                    _isPlaying = false;
                    _currentTime = 0f;
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                }

                if (GUILayout.Button("< F", GUILayout.Width(30f))) {
                    _isPlaying = false;
                    float step = 1f / Mathf.Max(10, _fps);
                    _currentTime = Mathf.Max(0f, _currentTime - step);
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                }

                if (GUILayout.Button("F >", GUILayout.Width(30f))) {
                    _isPlaying = false;
                    float step = 1f / Mathf.Max(10, _fps);
                    _currentTime = Mathf.Min(maxTime, _currentTime + step);
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                }

                _loopOverride = GUILayout.Toggle(_loopOverride, "Loop", "Button", GUILayout.Width(42f));

                GUILayout.Space(compactTransport ? 2f : 6f);
                string actLabel = centerWidth < 340f ? "ACT" : "ACT Rig";
                EditorGUI.BeginChangeCheck();
                _enableActPlayback = GUILayout.Toggle(_enableActPlayback, actLabel, "Button", GUILayout.Width(compactTransport ? 50f : 60f));
                if (EditorGUI.EndChangeCheck()) {
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                }

                if (compactTransport) {
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField("Speed", GUILayout.Width(38f));
                    _speedIndex = GUILayout.Toolbar(_speedIndex, SpeedLabels, GUILayout.MinWidth(116f), GUILayout.ExpandWidth(true));
                    EditorGUILayout.LabelField("FPS", GUILayout.Width(26f));
                    int newFpsCompact = EditorGUILayout.IntPopup(_fps, TimelineFpsLabels, TimelineFpsValues, GUILayout.Width(44f));
                    if (newFpsCompact != _fps) {
                        _fps = newFpsCompact;
                    }

                    EditorGUILayout.EndHorizontal();
                } else {
                    GUILayout.FlexibleSpace();
                    EditorGUILayout.LabelField("Speed", GUILayout.Width(38f));
                    _speedIndex = GUILayout.Toolbar(_speedIndex, SpeedLabels, GUILayout.Width(152f));
                    EditorGUILayout.LabelField("FPS", GUILayout.Width(26f));
                    int newFps = EditorGUILayout.IntPopup(_fps, TimelineFpsLabels, TimelineFpsValues, GUILayout.Width(44f));
                    if (newFps != _fps) {
                        _fps = newFps;
                    }

                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Time", GUILayout.Width(32f));

                Rect sliderRect = GUILayoutUtility.GetRect(48f, 18f, GUILayout.ExpandWidth(true));
                float nextTime = GUI.HorizontalSlider(sliderRect, _currentTime, 0f, maxTime);
                if (!Mathf.Approximately(nextTime, _currentTime)) {
                    _isPlaying = false;
                    _currentTime = nextTime;
                    _incrementalSimReady = false;
                    double now = EditorApplication.timeSinceStartup;
                    bool forceImmediate = Event.current.type == EventType.MouseUp ||
                                          Mathf.Approximately(nextTime, 0f) ||
                                          Mathf.Approximately(nextTime, maxTime);
                    if (forceImmediate || now - _lastScrubSimTime >= (1.0 / 30.0)) {
                        _lastScrubSimTime = now;
                        _scrubPending = false;
                        _needsSimulate = true;
                        _needsRender = true;
                    } else {
                        _scrubPending = true;
                    }

                    UpdateBackgroundWakeState();
                } else if (_scrubPending && Event.current.type == EventType.MouseUp) {
                    _scrubPending = false;
                    _lastScrubSimTime = EditorApplication.timeSinceStartup;
                    _needsSimulate = true;
                    _needsRender = true;
                    UpdateBackgroundWakeState();
                }

                ActCueSpec cue = (_rig != null && _rig.MountedFx != null && _rig.MountedFx.Blueprint.ActCues.Count > 0)
                    ? _rig.MountedFx.Blueprint.ActCues[0]
                    : null;

                if (Event.current.type == EventType.Repaint && cue != null) {
                    float safeMax = Mathf.Max(0.01f, maxTime);
                    float trackLeft = sliderRect.x + 6f;
                    float trackRight = sliderRect.xMax - 6f;
                    float priorHitStop = 0f;
                    int hitCount = cue.TotalHitCount;

                    for (int h = 0; h < hitCount; h++) {
                        ActHitEventSpec he = cue.GetChronologicalHitEvent(h);
                        float hitStopDur = Mathf.Max(0f, he.HitStopDuration);
                        float wallStart = Mathf.Max(0f, he.Timestamp) + (_enableActPlayback ? priorHitStop : 0f);
                        float wallEnd = wallStart + (_enableActPlayback ? hitStopDur : 0f);
                        if (_enableActPlayback) {
                            priorHitStop += hitStopDur;
                        }

                        if (_enableActPlayback && hitStopDur > 1e-4f && wallStart <= maxTime) {
                            float fracStart = Mathf.Clamp01(wallStart / safeMax);
                            float fracEnd = Mathf.Clamp01(Mathf.Min(wallEnd, maxTime) / safeMax);
                            float xStart = Mathf.Lerp(trackLeft, trackRight, fracStart);
                            float xEnd = Mathf.Lerp(trackLeft, trackRight, fracEnd);
                            float bandWidth = Mathf.Max(3f, xEnd - xStart);
                            EditorGUI.DrawRect(
                                new Rect(xStart, sliderRect.y + 2f, bandWidth, sliderRect.height - 4f),
                                new Color(0.95f, 0.24f, 0.20f, 0.45f));
                        }

                        if (wallStart > 0f && wallStart <= maxTime) {
                            float frac = Mathf.Clamp01(wallStart / safeMax);
                            float markerX = Mathf.Lerp(trackLeft, trackRight, frac);
                            EditorGUI.DrawRect(
                                new Rect(markerX - 1f, sliderRect.y + 2f, 2f, sliderRect.height - 4f),
                                new Color(1f, 0.55f, 0.15f, 0.95f));
                        }
                    }
                }

                float fxSimTime = _currentTime;
                bool inHitStop = false;
                if (_enableActPlayback && cue != null) {
                    cue.EvaluateMultiHitTime(_currentTime, out fxSimTime, out inHitStop);
                }

                if (_enableActPlayback && cue != null && cue.GetTotalHitStopDuration() > 1e-4f) {
                    Color prevColor = GUI.contentColor;
                    if (inHitStop) {
                        GUI.contentColor = new Color(1f, 0.55f, 0.35f, 1f);
                    }

                    bool shortReadout = centerWidth < 400f;
                    var timeContent = new GUIContent(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            shortReadout ? "{0:0.00}/{1:0.00}s (FX {2:0.00}s)" : "Stage {0:0.00}s/{1:0.00}s | FX {2:0.00}s",
                            _currentTime,
                            maxTime,
                            fxSimTime),
                        "Stage time (wall) advances during Hit-Stop freeze frames; FX Sim time pauses until Hit-Stop ends.");
                    EditorGUILayout.LabelField(timeContent, GUILayout.Width(shortReadout ? 134f : 188f));
                    GUI.contentColor = prevColor;
                } else {
                    EditorGUILayout.LabelField(
                        string.Format(CultureInfo.InvariantCulture, "{0:0.00}s / {1:0.00}s", _currentTime, maxTime),
                        GUILayout.Width(84f));
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.EndVertical();
            }
        }

        private void RefreshDefinitions() {
            _definitions.Clear();
            _definitionEntries.Clear();
            _filteredSourceCount = -1;
            List<IFxDefinition> found = FxAuditorRunner.DiscoverAllDefinitions();
            _definitions.AddRange(found);

            for (int i = 0; i < _definitions.Count; i++) {
                IFxDefinition def = _definitions[i];
                FxMeta meta = def.Meta;
                string catLabel = meta.Category.ToString();
                string durLong = string.Format(CultureInfo.InvariantCulture, "{0:0.00}s", meta.Duration);
                string durShort = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", meta.Duration);
                _definitionEntries.Add(new DefinitionListEntry {
                    Definition = def,
                    Id = meta.Id,
                    DisplayName = meta.DisplayName,
                    CategoryLabel = catLabel,
                    DurationLong = durLong,
                    DurationShort = durShort,
                    SubLineWide = $"[{meta.Id}] • {catLabel}",
                    Tooltip = $"{meta.DisplayName}\nID: {meta.Id}\nCategory: {catLabel} | Tier: {meta.BudgetTier} | Duration: {durLong}"
                });
            }

            if (_definitions.Count == 0) {
                _activeDefinition = null;
                return;
            }

            if (!string.IsNullOrEmpty(_selectedFxId)) {
                for (int i = 0; i < _definitions.Count; i++) {
                    if (string.Equals(_definitions[i].Meta.Id, _selectedFxId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(_definitions[i].GetType().Name, _selectedFxId, StringComparison.OrdinalIgnoreCase)) {
                        _activeDefinition = _definitions[i];
                        _selectedFxId = _activeDefinition.Meta.Id;
                        return;
                    }
                }
            }

            _activeDefinition = _definitions[0];
            _selectedFxId = _activeDefinition.Meta.Id;
        }

        private void SelectDefinition(IFxDefinition def) {
            _activeDefinition = def;
            _selectedFxId = def != null ? def.Meta.Id : string.Empty;
            _currentTime = 0f;
            _lastAuditReport = null;
            _mountErrorMessage = string.Empty;
            _renderErrorMessage = string.Empty;
            _mutedTrackKeys.Clear();
            _mutedTracksDirty = true;
            _lastRenderWallTime = 0.0;

            if (def != null && _autoTargetByCategory) {
                PreviewPresentation pres = IsoStagingRig.ResolvePreviewPresentation(def.Meta, null);
                _showCaster = pres.ShowCaster;
                _showTarget = pres.ShowTarget;
                _showTargetRing = pres.ShowTargetRing;
            }

            _incrementalSimReady = false;
            _needsMount = true;
            _needsSimulate = true;
            _needsRender = true;
            UpdateBackgroundWakeState();
        }

        private void EnsureRigInitialized() {
            if (_rig != null && !_rig.IsDisposed) {
                return;
            }

            try {
                _rig = new IsoStagingRig {
                    InteractivePreviewMode = true
                };
                ApplyStageSettings();
                if (!_useCustomOrbit) {
                    SyncOrbitAnglesFromPerspective(_perspective);
                }
            } catch (Exception ex) {
                _mountErrorMessage = $"Failed to initialize staging rig: {ex.Message}";
                Debug.LogError($"[IsoFx Preview] {_mountErrorMessage}");
            }
        }

        private void MountSelectedDefinition() {
            _needsMount = false;
            _incrementalSimReady = false;
            _mountErrorMessage = string.Empty;
            _renderErrorMessage = string.Empty;
            ClearCachedCustomShapePreviews();
            _trackToggles.Clear();
            _cachedTrackTelemetry.Clear();
            _cachedFloorClipMinYByTag.Clear();
            _lastFloorClipCheckTime = 0.0;
            _scrubPending = false;
            if (_rig == null || _rig.IsDisposed) {
                return;
            }

            if (_activeDefinition == null) {
                _rig.UnmountFx();
                _snapshot.Clear();
                return;
            }

            _rig.InteractivePreviewMode = true;
            _rig.SetAntiAliasingMode(_antiAliasing);
            _rig.SetDummyDistance(PreviewStageProfile.ResolveDummySpacingDistance(_dummySpacing));
            _rig.SetFxFacingYaw(_fxFacingYaw);

            try {
                FxCompiledInstance compiled = _rig.MountDefinition(_activeDefinition, _seed, null, _scale);
                if (_autoTargetByCategory && compiled != null) {
                    PreviewPresentation pres = IsoStagingRig.ResolvePreviewPresentation(_activeDefinition.Meta, compiled.Blueprint);
                    _showCaster = pres.ShowCaster;
                    _showTarget = pres.ShowTarget;
                    _showTargetRing = pres.ShowTargetRing;
                }

                if (compiled != null) {
                    compiled.SetVariantScale(_variantScale);
                    CacheCustomShapePreviews(compiled.Blueprint);
                    RebuildTrackToggles(compiled);
                    ApplyMutedTracks(compiled);
                    _mutedTracksDirty = false;
                }

                ApplyStageSettings();
                _needsSimulate = true;
            } catch (Exception ex) {
                _rig.UnmountFx();
                _snapshot.Clear();
                _isPlaying = false;
                _mountErrorMessage = $"Failed to mount FX '{_activeDefinition.Meta.Id}': {ex.Message}";
                Debug.LogError($"[IsoFx Preview] {_mountErrorMessage}");
            }
        }

        private void ApplyStageSettings() {
            if (_rig == null || _rig.IsDisposed) {
                return;
            }

            _rig.InteractivePreviewMode = true;
            _rig.SetAntiAliasingMode(_antiAliasing);
            _rig.SetDummyDistance(PreviewStageProfile.ResolveDummySpacingDistance(_dummySpacing));
            _rig.SetFxFacingYaw(_fxFacingYaw);
            _rig.EnableShowcaseCameraDynamics = _enableShowcaseCameraDynamics;
            _rig.EnableProjectileFlightPreview = _enableProjectileFlight;
            _rig.ApplyLightingPreset(_lighting);
            _rig.SetStageVisibility(_showFloor, _showCaster, _showTarget, _showTargetRing);
        }

        private void RenderPreviewNow() {
            _needsRender = false;
            if (IsEditorBusyForPreview() || _rig == null || _rig.IsDisposed || _rig.StageCamera == null) {
                return;
            }

            try {
                bool didSimulate = _needsSimulate;
                if (_needsSimulate) {
                    _needsSimulate = false;
                    float stepDelta = _pendingStepDeltaWall;
                    _pendingStepDeltaWall = 0f;

                    if (_activeDefinition != null && _rig.MountedFx != null) {
                        _rig.MountedFx.SetVariantScale(_variantScale);
                        if (_mutedTracksDirty) {
                            ApplyMutedTracks(_rig.MountedFx);
                            _mutedTracksDirty = false;
                        }

                        if (_isPlaying && _incrementalSimReady && stepDelta >= 0f) {
                            _rig.AdvancePlaybackIncremental(stepDelta, _currentTime, _seed, _enableActPlayback, _snapshot);
                        } else {
                            _rig.EvaluateAtTime(_currentTime, _seed, _enableActPlayback, _snapshot);
                            _incrementalSimReady = true;
                        }
                    } else {
                        _snapshot.Clear();
                    }
                }

                EnsureRenderTargets(_desiredWidth, _desiredHeight);

                float aspect = _desiredWidth / (float)Mathf.Max(1, _desiredHeight);
                bool useAutoFrame = _framingMode == FxCameraFramingMode.AutoFitBounds;
                Vector3 shake = _enableActPlayback && _rig.ActRig != null
                    ? _rig.ActRig.CurrentCameraShakeOffset
                    : Vector3.zero;

                if (_useCustomOrbit) {
                    _rig.SetCameraCustomAngles(_orbitPitch, _orbitYaw, _cameraDistance, shake, aspect, useAutoFrame, _enableShowcaseCameraDynamics);
                } else {
                    _rig.SetCameraPerspective(_perspective, _cameraDistance, shake, aspect, useAutoFrame, _enableShowcaseCameraDynamics);
                }

                double renderNow = EditorApplication.timeSinceStartup;
                if (didSimulate) {
                    if (_rig.MountedFx != null) {
                        bool shouldCheckFloorClip = !_isPlaying || (renderNow - _lastFloorClipCheckTime >= 0.5);
                        if (shouldCheckFloorClip) {
                            _lastFloorClipCheckTime = renderNow;
                            FxTrackTelemetryCollector.CollectFloorClippingOnly(
                                _rig.MountedFx,
                                _rig.LastEvaluatedFxTime,
                                _cachedFloorClipMinYByTag);
                        }
                    } else {
                        _cachedFloorClipMinYByTag.Clear();
                    }
                }

                if (_viewportMode == PreviewViewportMode.OverdrawHeatmap && _heatmapRt != null) {
                    float budgetMax = _activeDefinition != null
                        ? Mathf.Max(1f, FxMetricsBudget.ForTier(_activeDefinition.Meta.BudgetTier).MaxOverdrawLayers)
                        : 6.0f;
                    _rig.RenderOverdrawHeatmapToTarget(
                        _heatmapRt,
                        budgetMax,
                        excludeFlatGroundDecalsFromCoverage: false);
                } else if ((_viewportMode == PreviewViewportMode.Beauty ||
                            _viewportMode == PreviewViewportMode.BoundsWireframe) &&
                           _previewRt != null) {
                    _rig.RenderBeautyToTarget(_previewRt);
                } else if (_viewportMode == PreviewViewportMode.TrackAttribution &&
                           _activeDefinition != null &&
                           _previewRt != null) {
                    RenderTrackAttributionTexture();
                }

                float frameMs = _rig.LastPreviewRenderMs;
                if (frameMs > 0.001f) {
                    _lastPreviewFrameMs = _lastPreviewFrameMs > 0.001f
                        ? Mathf.Lerp(_lastPreviewFrameMs, frameMs, 0.2f)
                        : frameMs;
                }

                if (_isPlaying && didSimulate) {
                    if (_lastRenderWallTime > 0.0) {
                        double elapsedWall = renderNow - _lastRenderWallTime;
                        if (elapsedWall > 0.001 && elapsedWall < 1.0) {
                            float instFps = (float)(1.0 / elapsedWall);
                            _measuredPreviewFps = _measuredPreviewFps > 0.1f
                                ? Mathf.Lerp(_measuredPreviewFps, instFps, 0.2f)
                                : instFps;
                        }
                    } else if (_lastPreviewFrameMs > 0.001f) {
                        _measuredPreviewFps = Mathf.Min(120f, 1000f / _lastPreviewFrameMs);
                    }

                    _lastRenderWallTime = renderNow;
                }

                _renderErrorMessage = string.Empty;
            } catch (Exception ex) {
                _isPlaying = false;
                _renderErrorMessage = $"Preview render failed: {ex.Message}";
                Debug.LogError($"[IsoFx Preview] {_renderErrorMessage}");
            }
        }

        private void RefreshCachedTrackTelemetry() {
            _cachedTrackTelemetry.Clear();
            if (_rig == null || _rig.IsDisposed || _rig.MountedFx == null || _rig.StageCamera == null) {
                return;
            }

            List<TrackTelemetryEntry> frameEntries = FxTrackTelemetryCollector.CollectFrame(_rig, _rig.StageCamera);
            for (int i = 0; i < frameEntries.Count; i++) {
                _cachedTrackTelemetry.Add(frameEntries[i]);
            }
        }

        private void RenderTrackAttributionTexture() {
            _rig.RenderBeautyToTarget(_previewRt);

            if (_diagnosticTex == null || _diagnosticTex.width != _desiredWidth || _diagnosticTex.height != _desiredHeight) {
                if (_diagnosticTex != null) {
                    DestroyImmediate(_diagnosticTex);
                }

                _diagnosticTex = new Texture2D(_desiredWidth, _desiredHeight, TextureFormat.RGBA32, mipChain: false, linear: false) {
                    name = "FxStudio_PreviewDiagnosticTex",
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            RenderTexture prevActive = RenderTexture.active;
            try {
                RenderTexture.active = _previewRt;
                _diagnosticTex.ReadPixels(new Rect(0, 0, _desiredWidth, _desiredHeight), 0, 0);
                _diagnosticTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            } finally {
                RenderTexture.active = prevActive;
            }

            RefreshCachedTrackTelemetry();
            ContactSheetStitcher.OverlayTrackAttribution(_diagnosticTex, _cachedTrackTelemetry, topHeader: null);
        }

        private void EnsureRenderTargets(int width, int height) {
            int w = Mathf.Clamp(width, MinViewportPixels, MaxInteractiveViewportPixels);
            int h = Mathf.Clamp(height, MinViewportPixels, MaxInteractiveViewportPixels);

            if (_previewRt == null || _previewRt.width != w || _previewRt.height != h) {
                if (_previewRt != null) {
                    _previewRt.Release();
                    DestroyImmediate(_previewRt);
                }

                _previewRt = IsoStagingRig.CreateBeautyRenderTexture(w, h);
                _previewRt.hideFlags = HideFlags.HideAndDontSave;
            }

            if (_heatmapRt == null || _heatmapRt.width != w || _heatmapRt.height != h) {
                if (_heatmapRt != null) {
                    _heatmapRt.Release();
                    DestroyImmediate(_heatmapRt);
                }

                _heatmapRt = IsoStagingRig.CreateBeautyRenderTexture(w, h);
                _heatmapRt.name = "FxStudio_PreviewHeatmapRT";
                _heatmapRt.filterMode = FilterMode.Point;
                _heatmapRt.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        private void ResetToPresetCamera() {
            _useCustomOrbit = false;
            _framingMode = FxCameraFramingMode.AutoFitBounds;
            if (_rig != null && !_rig.IsDisposed) {
                _cameraDistance = _rig.Profile.DefaultCameraDistance;
            }

            SyncOrbitAnglesFromPerspective(_perspective);
            _needsRender = true;
            UpdateBackgroundWakeState();
        }

        private void SyncOrbitAnglesFromPerspective(StagePerspective persp) {
            PreviewStageProfile profile = _rig != null && !_rig.IsDisposed ? _rig.Profile : null;
            float isoPitch = profile != null ? profile.TopDownIsoPitchDegrees : 48f;
            float isoYaw = profile != null ? profile.TopDownIsoYawDegrees : 45f;
            float ewnsPitch = profile != null ? profile.EwnsPitchDegrees : 32f;
            float povPitch = profile != null ? profile.PlayerPovPitchDegrees : 24f;

            switch (persp) {
                case StagePerspective.TopDownIso:
                    _orbitPitch = isoPitch;
                    _orbitYaw = isoYaw;
                    break;
                case StagePerspective.EWNS_East:
                    _orbitPitch = ewnsPitch;
                    _orbitYaw = -90f;
                    break;
                case StagePerspective.EWNS_West:
                    _orbitPitch = ewnsPitch;
                    _orbitYaw = 90f;
                    break;
                case StagePerspective.EWNS_North:
                    _orbitPitch = ewnsPitch;
                    _orbitYaw = 180f;
                    break;
                case StagePerspective.EWNS_South:
                    _orbitPitch = ewnsPitch;
                    _orbitYaw = 0f;
                    break;
                case StagePerspective.PlayerPOV:
                    _orbitPitch = povPitch;
                    _orbitYaw = _fxFacingYaw;
                    break;
                case StagePerspective.TopOrthographic:
                    _orbitPitch = 89f;
                    _orbitYaw = 0f;
                    break;
                case StagePerspective.SideElevation:
                    _orbitPitch = 6f;
                    _orbitYaw = -90f;
                    break;
                case StagePerspective.CinematicShowcase:
                    _orbitPitch = profile != null ? profile.ShowcasePitchDegrees : 28f;
                    _orbitYaw = profile != null ? profile.ShowcaseYawDegrees : 38f;
                    break;
            }
        }

        private float ComputeTimelineMaxSeconds(IFxDefinition def) {
            return FxEditorExportService.ComputeMaxTimelineSeconds(
                def,
                _rig != null ? _rig.MountedFx : null,
                _enableActPlayback);
        }

        private static string[] BuildCategoryFilterLabelsStatic() {
            string[] enumNames = Enum.GetNames(typeof(FxCategory));
            var labels = new string[enumNames.Length + 1];
            labels[0] = "All";
            for (int i = 0; i < enumNames.Length; i++) {
                labels[i + 1] = enumNames[i];
            }

            return labels;
        }

        private void DisposePreviewResources() {
            ClearCachedCustomShapePreviews();
            _cachedTrackTelemetry.Clear();
            _cachedFloorClipMinYByTag.Clear();

            if (_rig != null) {
                _rig.Dispose();
                _rig = null;
            }

            if (_previewRt != null) {
                _previewRt.Release();
                DestroyImmediate(_previewRt);
                _previewRt = null;
            }

            if (_heatmapRt != null) {
                _heatmapRt.Release();
                DestroyImmediate(_heatmapRt);
                _heatmapRt = null;
            }

            if (_diagnosticTex != null) {
                DestroyImmediate(_diagnosticTex);
                _diagnosticTex = null;
            }
        }

        private void EnsureStyles() {
            if (_hudLabelStyle == null) {
                _hudLabelStyle = new GUIStyle(EditorStyles.miniLabel) {
                    normal = { textColor = new Color(0.92f, 0.94f, 0.97f, 1f) },
                    fontStyle = FontStyle.Bold
                };
            }

            if (_badgeHitStopStyle == null) {
                _badgeHitStopStyle = new GUIStyle(EditorStyles.miniBoldLabel) {
                    alignment = TextAnchor.MiddleCenter,
                    normal = {
                        textColor = Color.white,
                        background = null
                    }
                };
            }

            if (_statusBannerStyle == null) {
                _statusBannerStyle = new GUIStyle(EditorStyles.boldLabel) {
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.84f, 0.88f, 0.94f, 1f) }
                };
            }

            if (_toolbarStatusStyle == null) {
                _toolbarStatusStyle = new GUIStyle(EditorStyles.miniLabel) {
                    alignment = TextAnchor.MiddleRight,
                    clipping = TextClipping.Clip,
                    wordWrap = false
                };
            }

            if (_listTitleStyle == null) {
                _listTitleStyle = new GUIStyle(EditorStyles.miniBoldLabel) {
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0)
                };
            }

            if (_listMetaStyle == null) {
                _listMetaStyle = new GUIStyle(EditorStyles.miniLabel) {
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.72f, 0.75f, 0.80f, 1f) : new Color(0.30f, 0.32f, 0.36f, 1f) }
                };
            }

            if (_listDurationStyle == null) {
                _listDurationStyle = new GUIStyle(EditorStyles.miniLabel) {
                    alignment = TextAnchor.MiddleRight,
                    clipping = TextClipping.Clip,
                    wordWrap = false,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.78f, 0.83f, 0.90f, 1f) : new Color(0.25f, 0.28f, 0.34f, 1f) }
                };
            }
        }
    }
}
