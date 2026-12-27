using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.Baker;
using FxStudio.Editor.Export;
using FxStudio.Editor.Mcp;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Staging {
    public sealed partial class IsoFxPreviewWindow {
        private void DrawInspectorPane(float paneWidth) {
            bool busy = IsEditorBusyForPreview();
            EditorGUILayout.BeginVertical(GUILayout.Width(paneWidth));
            _rightScroll = EditorGUILayout.BeginScrollView(_rightScroll);
            float prevLabelWidth = EditorGUIUtility.labelWidth;
            float prevFieldWidth = EditorGUIUtility.fieldWidth;
            EditorGUIUtility.labelWidth = Mathf.Clamp(paneWidth * 0.36f, 62f, 96f);
            EditorGUIUtility.fieldWidth = 42f;
            try {

            EditorGUILayout.LabelField("Runtime", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            EditorGUI.BeginChangeCheck();
            _scale = Mathf.Clamp(EditorGUILayout.Slider("Scale", _scale, 0.25f, 3.0f), 0.1f, 5.0f);
            bool scaleChanged = EditorGUI.EndChangeCheck();

            EditorGUI.BeginChangeCheck();
            bool seedButtonClicked = false;
            EditorGUILayout.BeginHorizontal();
            long rawSeed = EditorGUILayout.LongField("Seed", _seed, GUILayout.MinWidth(70f));
            _seed = (uint)Mathf.Clamp(rawSeed, 1, int.MaxValue);
            if (GUILayout.Button("Rand", GUILayout.Width(38f))) {
                _seed = (uint)UnityEngine.Random.Range(1, 999999);
                seedButtonClicked = true;
            }

            EditorGUILayout.EndHorizontal();
            bool seedChanged = EditorGUI.EndChangeCheck() || seedButtonClicked;

            if (scaleChanged || seedChanged) {
                _incrementalSimReady = false;
                _needsMount = true;
                _needsSimulate = true;
                _needsRender = true;
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("Camera & Stage", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            EditorGUI.BeginChangeCheck();
            StagePerspective nextPersp = (StagePerspective)EditorGUILayout.EnumPopup("Perspective", _perspective);
            if (EditorGUI.EndChangeCheck()) {
                _perspective = nextPersp;
                _useCustomOrbit = false;
                SyncOrbitAnglesFromPerspective(_perspective);
                _needsRender = true;
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Iso", EditorStyles.miniButton, GUILayout.MinWidth(24f))) {
                _perspective = StagePerspective.TopDownIso;
                _useCustomOrbit = false;
                SyncOrbitAnglesFromPerspective(_perspective);
                _needsRender = true;
            }

            if (GUILayout.Button("N", EditorStyles.miniButton, GUILayout.MinWidth(24f))) {
                _perspective = StagePerspective.EWNS_North;
                _useCustomOrbit = false;
                SyncOrbitAnglesFromPerspective(_perspective);
                _needsRender = true;
            }

            if (GUILayout.Button("S", EditorStyles.miniButton, GUILayout.MinWidth(24f))) {
                _perspective = StagePerspective.EWNS_South;
                _useCustomOrbit = false;
                SyncOrbitAnglesFromPerspective(_perspective);
                _needsRender = true;
            }

            if (GUILayout.Button("E", EditorStyles.miniButton, GUILayout.MinWidth(24f))) {
                _perspective = StagePerspective.EWNS_East;
                _useCustomOrbit = false;
                SyncOrbitAnglesFromPerspective(_perspective);
                _needsRender = true;
            }

            if (GUILayout.Button("W", EditorStyles.miniButton, GUILayout.MinWidth(24f))) {
                _perspective = StagePerspective.EWNS_West;
                _useCustomOrbit = false;
                SyncOrbitAnglesFromPerspective(_perspective);
                _needsRender = true;
            }

            EditorGUILayout.EndHorizontal();

            EditorGUI.BeginChangeCheck();
            _lighting = (StageLightingPreset)EditorGUILayout.EnumPopup("Lighting", _lighting);
            _framingMode = (FxCameraFramingMode)EditorGUILayout.EnumPopup("Framing", _framingMode);
            using (new EditorGUI.DisabledScope(_framingMode == FxCameraFramingMode.AutoFitBounds)) {
                _cameraDistance = EditorGUILayout.Slider("Distance", _cameraDistance, MinCameraDistance, MaxCameraDistance);
            }

            if (_framingMode == FxCameraFramingMode.AutoFitBounds && _rig != null && !_rig.IsDisposed) {
                EditorGUILayout.LabelField(
                    "Applied Dist",
                    string.Format(CultureInfo.InvariantCulture, "{0:0.00} m (Y={1:0.00})", _rig.LastAppliedCameraDistance, _rig.LastAppliedFocusWorld.y),
                    EditorStyles.miniLabel);
            }

            float prevFacing = _fxFacingYaw;
            _fxFacingYaw = EditorGUILayout.Slider("Facing Yaw", _fxFacingYaw, -180f, 180f);

            EditorGUILayout.BeginHorizontal();
            _showFloor = EditorGUILayout.ToggleLeft("Floor", _showFloor, GUILayout.MinWidth(44f), GUILayout.ExpandWidth(true));
            _showCaster = EditorGUILayout.ToggleLeft("Caster", _showCaster, GUILayout.MinWidth(44f), GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            _showTarget = EditorGUILayout.ToggleLeft("Target", _showTarget, GUILayout.MinWidth(44f), GUILayout.ExpandWidth(true));
            _showTargetRing = EditorGUILayout.ToggleLeft("Target Ring", _showTargetRing, GUILayout.MinWidth(44f), GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();

            _autoTargetByCategory = EditorGUILayout.ToggleLeft("Auto Stage By Meta", _autoTargetByCategory);

            if (EditorGUI.EndChangeCheck()) {
                ApplyStageSettings();
                if (!Mathf.Approximately(prevFacing, _fxFacingYaw)) {
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                }

                _needsRender = true;
            }

            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("Tracks & Bounds", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");
            if (_rig != null && _rig.MountedFx != null) {
                FxCompiledInstance inst = _rig.MountedFx;
                if (_snapshot.HasValidBounds) {
                    Bounds b = _snapshot.WorldBounds;
                    EditorGUILayout.LabelField(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Alive: {0}  |  Y: {1:0.00}..{2:0.00}m",
                            _snapshot.AliveParticleCount,
                            b.min.y,
                            b.max.y),
                        EditorStyles.miniLabel);
                    EditorGUILayout.LabelField(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Size: ({0:0.00}, {1:0.00}, {2:0.00})m",
                            b.size.x,
                            b.size.y,
                            b.size.z),
                        EditorStyles.miniLabel);
                } else {
                    EditorGUILayout.LabelField($"Alive: {_snapshot.AliveParticleCount}  |  Bounds: <inactive>", EditorStyles.miniLabel);
                }

                DrawPerTrackIsolationList(inst, paneWidth);
            } else {
                EditorGUILayout.LabelField("Status", busy ? "Compiling / Reloading..." : "No FX mounted");
            }

            EditorGUILayout.EndVertical();

            if (_cachedShape2DPreviews.Count > 0 || _cachedMesh3DInfos.Count > 0) {
                DrawCustomShapesAndMeshesSection(busy);
            }

            if (!string.IsNullOrEmpty(_lastExportSummary)) {
                EditorGUILayout.Space(5f);
                EditorGUILayout.HelpBox(_lastExportSummary, MessageType.Info);
                if (!string.IsNullOrEmpty(_lastExportPath) && GUILayout.Button("Reveal Last Export", EditorStyles.miniButton)) {
                    EditorUtility.RevealInFinder(_lastExportPath);
                }
            }

            EditorGUILayout.Space(5f);
            EditorGUILayout.LabelField("Audit & Bake", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical("box");

            using (new EditorGUI.DisabledScope(busy || _activeDefinition == null)) {
                bool stackActions = paneWidth < 210f;
                if (!stackActions) {
                    EditorGUILayout.BeginHorizontal();
                }

                if (GUILayout.Button("Run Audit", GUILayout.MinWidth(60f))) {
                    RunAuditForSelected();
                }

                using (new EditorGUI.DisabledScope(Application.isPlaying)) {
                    if (GUILayout.Button("Bake Prefab", GUILayout.MinWidth(60f))) {
                        BakeSelectedDefinition();
                    }
                }

                if (!stackActions) {
                    EditorGUILayout.EndHorizontal();
                }
            }

            if (_lastAuditReport != null && _activeDefinition != null &&
                string.Equals(_lastAuditReport.FxId, _activeDefinition.Meta.Id, StringComparison.Ordinal)) {
                DrawAuditReportSummary(_lastAuditReport);
            }

            EditorGUILayout.EndVertical();

            } finally {
                EditorGUIUtility.labelWidth = prevLabelWidth;
                EditorGUIUtility.fieldWidth = prevFieldWidth;
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        internal static void DrawSpeedArrayEditor(List<float> speeds) {
            if (speeds == null) {
                return;
            }

            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(
                speeds.Count == 0 ? "MP4 Speeds (0 = 1 default)" : $"MP4 Speeds ({speeds.Count} exports)",
                EditorStyles.miniBoldLabel);
            if (GUILayout.Button("+", EditorStyles.miniButton, GUILayout.Width(22f))) {
                speeds.Add(1.0f);
            }

            if (speeds.Count > 0 && GUILayout.Button("Clear", EditorStyles.miniButton, GUILayout.Width(42f))) {
                speeds.Clear();
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+0.25x", EditorStyles.miniButton)) speeds.Add(0.25f);
            if (GUILayout.Button("+0.5x", EditorStyles.miniButton)) speeds.Add(0.5f);
            if (GUILayout.Button("+1x", EditorStyles.miniButton)) speeds.Add(1.0f);
            if (GUILayout.Button("+2x", EditorStyles.miniButton)) speeds.Add(2.0f);
            EditorGUILayout.EndHorizontal();

            for (int i = 0; i < speeds.Count; i++) {
                EditorGUILayout.BeginHorizontal();
                float next = Mathf.Clamp(EditorGUILayout.FloatField($"Speed [{i}]", speeds[i]), 0.05f, 10f);
                speeds[i] = next;
                if (GUILayout.Button("x", EditorStyles.miniButton, GUILayout.Width(20f))) {
                    speeds.RemoveAt(i);
                    EditorGUILayout.EndHorizontal();
                    break;
                }

                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawPerTrackIsolationList(FxCompiledInstance inst, float paneWidth) {
            if (_trackToggles.Count == 0) {
                return;
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Track Isolation", EditorStyles.miniBoldLabel);
            if (_mutedTrackKeys.Count > 0 && GUILayout.Button("All On", EditorStyles.miniButton, GUILayout.Width(52f))) {
                _mutedTrackKeys.Clear();
                _mutedTracksDirty = true;
                ApplyMutedTracks(inst);
                _mutedTracksDirty = false;
                _incrementalSimReady = false;
                _needsSimulate = true;
                _needsRender = true;
            }

            EditorGUILayout.EndHorizontal();

            for (int i = 0; i < _trackToggles.Count; i++) {
                TrackToggleItem item = _trackToggles[i];
                bool enabled = !_mutedTrackKeys.Contains(item.Key);
                bool isClippingFloor = _cachedFloorClipMinYByTag.TryGetValue(item.Tag, out float clipMinY);

                EditorGUILayout.BeginHorizontal();
                bool nextEnabled = EditorGUILayout.ToggleLeft(
                    $"[{item.Tag}] {item.Name}",
                    enabled,
                    EditorStyles.miniLabel,
                    GUILayout.MinWidth(60f),
                    GUILayout.ExpandWidth(true));

                if (nextEnabled != enabled) {
                    if (nextEnabled) {
                        _mutedTrackKeys.Remove(item.Key);
                    } else {
                        _mutedTrackKeys.Add(item.Key);
                    }

                    _mutedTracksDirty = true;
                    ApplyMutedTracks(inst);
                    _mutedTracksDirty = false;
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                    _needsRender = true;
                }

                if (isClippingFloor) {
                    Color prevColor = GUI.contentColor;
                    GUI.contentColor = new Color(1f, 0.42f, 0.38f, 1f);
                    GUILayout.Label($"Y:{clipMinY:0.00}", EditorStyles.miniLabel, GUILayout.Width(44f));
                    GUI.contentColor = prevColor;
                } else if (paneWidth >= 225f) {
                    GUILayout.Label(item.Kind, EditorStyles.miniLabel, GUILayout.Width(50f));
                }

                if (GUILayout.Button("S", EditorStyles.miniButton, GUILayout.Width(20f))) {
                    bool alreadySoloed = enabled && _mutedTrackKeys.Count == _trackToggles.Count - 1;
                    _mutedTrackKeys.Clear();
                    if (!alreadySoloed) {
                        for (int k = 0; k < _trackToggles.Count; k++) {
                            if (!string.Equals(_trackToggles[k].Key, item.Key, StringComparison.Ordinal)) {
                                _mutedTrackKeys.Add(_trackToggles[k].Key);
                            }
                        }
                    }

                    _mutedTracksDirty = true;
                    ApplyMutedTracks(inst);
                    _mutedTracksDirty = false;
                    _incrementalSimReady = false;
                    _needsSimulate = true;
                    _needsRender = true;
                }

                EditorGUILayout.EndHorizontal();
            }
        }

        private void DrawCustomShapesAndMeshesSection(bool busy) {
            EditorGUILayout.Space(5f);
            string header = $"Custom Assets ({_cachedShape2DPreviews.Count} 2D, {_cachedMesh3DInfos.Count} 3D)";
            _showCustomAssetsFoldout = EditorGUILayout.Foldout(_showCustomAssetsFoldout, header, toggleOnLabelClick: true, EditorStyles.foldoutHeader);
            if (!_showCustomAssetsFoldout) {
                return;
            }

            EditorGUILayout.BeginVertical("box");

            for (int i = 0; i < _cachedShape2DPreviews.Count; i++) {
                CachedShape2DPreview entry = _cachedShape2DPreviews[i];
                EditorGUILayout.BeginHorizontal("box");

                Rect thumbRect = GUILayoutUtility.GetRect(40f, 40f, GUILayout.Width(40f), GUILayout.Height(40f));
                EditorGUI.DrawRect(thumbRect, new Color(0.11f, 0.12f, 0.15f, 1f));
                if (entry.Handle.IsValid && entry.Handle.Texture != null) {
                    GUI.DrawTexture(thumbRect, entry.Handle.Texture, ScaleMode.ScaleToFit, alphaBlend: true);
                }

                EditorGUILayout.BeginVertical();
                EditorGUILayout.LabelField(entry.Name, EditorStyles.miniBoldLabel);
                string gridLabel = entry.IsFlipbook ? $"{entry.GridCols}x{entry.GridRows}" : "1x1";
                EditorGUILayout.LabelField(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}px ({1}) | Occ: {2:0.0}%",
                        entry.Resolution,
                        gridLabel,
                        entry.Handle.Metrics.OccupancyRatio * 100f),
                    EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(busy)) {
                    if (GUILayout.Button("Export PNG", EditorStyles.miniButton, GUILayout.Width(76f))) {
                        ExportShape2DPng(entry.Name);
                    }
                }

                EditorGUILayout.EndVertical();
                EditorGUILayout.EndHorizontal();
            }

            for (int i = 0; i < _cachedMesh3DInfos.Count; i++) {
                CachedMesh3DInfo info = _cachedMesh3DInfos[i];
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.LabelField($"Mesh3D: {info.Name}", EditorStyles.miniBoldLabel);
                EditorGUILayout.LabelField(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "V={0} T={1} | ({2:0.00},{3:0.00},{4:0.00})",
                        info.Metrics.VertexCount,
                        info.Metrics.TriangleCount,
                        info.Metrics.BoundsSize.x,
                        info.Metrics.BoundsSize.y,
                        info.Metrics.BoundsSize.z),
                    EditorStyles.miniLabel);

                using (new EditorGUI.DisabledScope(busy)) {
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button(".obj", EditorStyles.miniButton)) {
                        ExportMesh3D(info.Name, FxMeshExportFormat.WavefrontObj);
                    }

                    if (GUILayout.Button(".asset", EditorStyles.miniButton)) {
                        ExportMesh3D(info.Name, FxMeshExportFormat.UnityMeshAsset);
                    }

                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndVertical();
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawAuditReportSummary(FxAuditReport report) {
            int errorCount = 0;
            int advisoryCount = 0;
            for (int i = 0; i < report.Issues.Count; i++) {
                if (report.Issues[i] == null) {
                    continue;
                }

                if (report.Issues[i].Severity == FxAuditSeverity.Error) {
                    errorCount++;
                } else {
                    advisoryCount++;
                }
            }

            MessageType msgType = report.Passed ? MessageType.Info : MessageType.Error;
            string statusLine = report.Passed ? "AUDIT PASSED" : "AUDIT FAILED";
            string metricsLine = string.Format(
                CultureInfo.InvariantCulture,
                "{0} | Errors={1} | Advisories={2} | PeakP={3} | Draws={4} | Y=[{5:0.00}, {6:0.00}] | Overdraw={7:0.0}x",
                statusLine,
                errorCount,
                advisoryCount,
                report.Metrics.PeakAliveParticles,
                report.Metrics.EstimatedDrawCalls,
                report.Metrics.MinY,
                report.Metrics.MaxY,
                report.Metrics.PeakOverdrawLayers);
            EditorGUILayout.HelpBox(metricsLine, msgType);

            if (errorCount > 0) {
                EditorGUILayout.LabelField($"Errors ({errorCount}) - Required Fixes", EditorStyles.miniBoldLabel);
                for (int i = 0; i < report.Issues.Count; i++) {
                    FxAuditIssue issue = report.Issues[i];
                    if (issue == null || issue.Severity != FxAuditSeverity.Error) {
                        continue;
                    }

                    string lineSuffix = issue.Line > 0 ? $" (L{issue.Line})" : string.Empty;
                    EditorGUILayout.HelpBox($"[{issue.Code}{lineSuffix}] {issue.Message}", MessageType.Error);
                }
            }

            if (advisoryCount > 0) {
                EditorGUILayout.LabelField($"Advisories ({advisoryCount}) - Aesthetic & Soft Budget", EditorStyles.miniBoldLabel);
                for (int i = 0; i < report.Issues.Count; i++) {
                    FxAuditIssue issue = report.Issues[i];
                    if (issue == null || issue.Severity == FxAuditSeverity.Error) {
                        continue;
                    }

                    MessageType issueType = issue.Severity == FxAuditSeverity.Warning
                        ? MessageType.Warning
                        : MessageType.Info;
                    string category = FxAuditReport.ResolveIssueCategory(issue);
                    string lineSuffix = issue.Line > 0 ? $" (L{issue.Line})" : string.Empty;
                    EditorGUILayout.HelpBox($"[{category}: {issue.Code}{lineSuffix}] {issue.Message}", issueType);
                }
            }
        }

        private FxRigViewSettings BuildCurrentViewSettings(bool forExport = true) {
            bool useCustomOrbit = forExport && _exportDirectionMode == FxExportDirectionMode.CustomOrbit
                ? true
                : _useCustomOrbit;
            float orbitPitch = forExport && _exportDirectionMode == FxExportDirectionMode.CustomOrbit
                ? _exportCustomPitch
                : _orbitPitch;
            float orbitYaw = forExport && _exportDirectionMode == FxExportDirectionMode.CustomOrbit
                ? _exportCustomYaw
                : _orbitYaw;

            return new FxRigViewSettings {
                Definition = _activeDefinition,
                Scale = _scale,
                Seed = _seed,
                Perspective = _perspective,
                DirectionMode = forExport ? _exportDirectionMode : FxExportDirectionMode.UseCurrentView,
                UseCustomOrbit = useCustomOrbit,
                OrbitPitchDegrees = orbitPitch,
                OrbitYawDegrees = orbitYaw,
                CameraDistance = _cameraDistance,
                FramingMode = _framingMode,
                FxFacingYawDegrees = _fxFacingYaw,
                DummyDistanceOverride = PreviewStageProfile.ResolveDummySpacingDistance(_dummySpacing),
                AntiAliasing = _antiAliasing,
                Lighting = _lighting,
                ShowFloor = _showFloor,
                ShowCaster = _showCaster,
                ShowTarget = _showTarget,
                ShowTargetRing = _showTargetRing,
                EnableActPlayback = _enableActPlayback,
                EnableShowcaseCameraDynamics = _enableShowcaseCameraDynamics,
                MutedTrackKeys = _mutedTrackKeys
            };
        }

        private void ExportActiveFramePng() {
            if (IsEditorBusyForPreview()) {
                return;
            }

            FxExportImageMode mode = _viewportMode switch {
                PreviewViewportMode.OverdrawHeatmap => FxExportImageMode.OverdrawHeatmap,
                PreviewViewportMode.BoundsWireframe => FxExportImageMode.BoundsWireframe,
                PreviewViewportMode.TrackAttribution => FxExportImageMode.TrackAttribution,
                _ => FxExportImageMode.Beauty
            };
            ExportFramePngWithMode(mode, _exportCleanPng && mode == FxExportImageMode.Beauty);
        }

        private void ExportFramePngWithMode(FxExportImageMode mode, bool cleanOutput) {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportResolutionUtility.ResolvePresetDimensions(
                _exportResolutionPreset,
                out int width,
                out int height,
                out FxAspectPreset aspect);

            FxExportResult res = FxEditorExportService.ExportFramePng(new FxFrameExportRequest {
                View = BuildCurrentViewSettings(forExport: true),
                TimeSeconds = _currentTime,
                Fps = _fps,
                Width = width,
                Height = height,
                Resolution = width,
                AspectPreset = aspect,
                Mode = mode,
                CleanOutput = cleanOutput,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportActiveContactSheetPng() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportResolutionUtility.ResolvePresetDimensions(
                _exportResolutionPreset,
                out int width,
                out int height,
                out FxAspectPreset aspect);

            int tileW = aspect == FxAspectPreset.Widescreen_16_9
                ? Mathf.Clamp(width / 3, 384, 640)
                : Mathf.Clamp(width / 2, 256, 512);
            int tileH = aspect == FxAspectPreset.Widescreen_16_9
                ? Mathf.RoundToInt(tileW * (9f / 16f))
                : tileW;

            FxExportResult res = FxEditorExportService.ExportContactSheetPng(new FxContactSheetExportRequest {
                View = BuildCurrentViewSettings(forExport: true),
                SampleByFps = true,
                NormalizedMilestones = null,
                TileWidth = tileW,
                TileHeight = tileH,
                TileSize = tileW,
                AspectPreset = aspect,
                Fps = Mathf.Clamp(_contactSheetFps, 0.05f, 120f),
                IncludeDebugOverlays = _contactSheetDebugOverlays,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportActiveVideoMp4() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportResolutionUtility.ResolvePresetDimensions(
                _exportResolutionPreset,
                out int width,
                out int height,
                out FxAspectPreset aspect);

            float[] speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null;
            FxExportResult res = FxEditorExportService.ExportComparisonMp4(new FxVideoExportRequest {
                View = BuildCurrentViewSettings(forExport: true),
                Fps = Mathf.Clamp(_exportVideoFps, 0.25f, 60f),
                Speeds = speeds,
                Width = width,
                Height = height,
                Resolution = width,
                AspectPreset = aspect,
                VideoMode = _exportVideoMode,
                ShowCleanWatermark = _exportCleanWatermark,
                IncludeRealtimePass = true,
                IncludeHalfSpeedDebugPass = _exportVideoMode == FxVideoExportMode.DebugComparison,
                IncludeDebugBounds = true,
                IncludeDebugTrackBoxes = true,
                IncludeDebugOverdraw = _videoIncludeOverdraw,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportCleanBeauty1080pMp4() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxRigViewSettings view = BuildCurrentViewSettings(forExport: true);
            view.FramingMode = FxCameraFramingMode.AutoFitBounds;

            float[] speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null;
            FxExportResult res = FxEditorExportService.ExportCleanBeautyMp4(new FxVideoExportRequest {
                View = view,
                Fps = 60f,
                Speeds = speeds,
                Width = 1920,
                Height = 1080,
                Resolution = 1920,
                AspectPreset = FxAspectPreset.Widescreen_16_9,
                VideoMode = FxVideoExportMode.CleanBeauty,
                ShowCleanWatermark = _exportCleanWatermark,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportActiveDebugForModel() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            float[] speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null;
            FxExportResult res = FxEditorExportService.ExportDebugForModel(new FxDebugModelExportRequest {
                View = BuildCurrentViewSettings(forExport: true),
                Fps = Mathf.Clamp(_debugModelFps, 0.1f, 1.0f),
                EnforceLowFps = true,
                TileSize = Mathf.Clamp(_debugModelTileSize, 512, 1024),
                PrioritizeHighResSheet = true,
                IncludeDebugOverlays = true,
                IncludeDiagnosticQuad = _debugModelIncludeQuad,
                IncludeTelemetryJson = _debugModelIncludeJson,
                IncludeLowFpsVideo = _debugModelIncludeVideo,
                Speeds = speeds,
                ShowProgressBar = true,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportShowcaseReel1080pMp4() {
            if (IsEditorBusyForPreview()) {
                return;
            }

            IFxDefinition[] playlist = BuildShowcaseReelPlaylist();
            if (playlist.Length == 0) {
                ShowNotification(new GUIContent("No matching FX for Showcase Reel"));
                return;
            }

            float[] speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null;
            FxExportResult res = FxEditorExportService.ExportShowcaseReelMp4(new FxShowcaseReelExportRequest {
                Playlist = playlist,
                Scale = _scale,
                Seed = _seed,
                Fps = 60f,
                Speeds = speeds,
                Width = 1920,
                Height = 1080,
                AspectPreset = FxAspectPreset.Widescreen_16_9,
                Lighting = (_lighting == StageLightingPreset.NeutralStudio || _lighting == StageLightingPreset.Auto) ? StageLightingPreset.CinematicArena : _lighting,
                AntiAliasing = _antiAliasing,
                DirectionMode = _exportDirectionMode,
                OrbitPitchDegrees = _exportDirectionMode == FxExportDirectionMode.CustomOrbit ? _exportCustomPitch : _orbitPitch,
                OrbitYawDegrees = _exportDirectionMode == FxExportDirectionMode.CustomOrbit ? _exportCustomYaw : _orbitYaw,
                FxFacingYawDegrees = _fxFacingYaw,
                DummyDistanceOverride = PreviewStageProfile.ResolveDummySpacingDistance(_dummySpacing),
                ShowFloor = _showFloor,
                ShowCaster = _showCaster,
                ShowTargetAuto = _autoTargetByCategory,
                ShowTargetFallback = _showTarget,
                EnableActPlayback = _enableActPlayback,
                EnableShowcaseCameraDynamics = true,
                TransitionSeconds = 0.25f,
                ShowLowerThirdLabel = _reelShowLowerThirdLabel,
                IncludeAudioTrack = _reelIncludeAudio,
                ExportAudioCuesJson = true,
                ShowProgressBar = true,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private IFxDefinition[] BuildShowcaseReelPlaylist() {
            var list = new List<IFxDefinition>(_definitions.Count);
            for (int i = 0; i < _definitions.Count; i++) {
                IFxDefinition def = _definitions[i];
                FxMeta meta = def.Meta;
                if (_reelScope == ShowcaseReelScope.ShowcaseTier) {
                    if (meta.BudgetTier == FxBudgetTier.Showcase) {
                        list.Add(def);
                    }
                } else if (_reelScope == ShowcaseReelScope.FilteredList) {
                    if (_categoryFilterIndex >= 0 && (int)meta.Category != _categoryFilterIndex) {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(_searchQuery)) {
                        bool matchesId = meta.Id.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0;
                        bool matchesDisplay = meta.DisplayName.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!matchesId && !matchesDisplay) {
                            continue;
                        }
                    }

                    list.Add(def);
                } else {
                    list.Add(def);
                }
            }

            if (list.Count == 0 && _activeDefinition != null) {
                list.Add(_activeDefinition);
            }

            return list.ToArray();
        }

        private void ExportDebugComparisonMp4() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportResolutionUtility.ResolvePresetDimensions(
                _exportResolutionPreset,
                out int width,
                out int height,
                out FxAspectPreset aspect);

            float[] speeds = _exportVideoSpeeds.Count > 0 ? _exportVideoSpeeds.ToArray() : null;
            float debugFps = _exportVideoFps < 1.0f ? _exportVideoFps : 1.0f;
            FxExportResult res = FxEditorExportService.ExportComparisonMp4(new FxVideoExportRequest {
                View = BuildCurrentViewSettings(forExport: true),
                Fps = Mathf.Clamp(debugFps, 0.25f, 60f),
                Speeds = speeds,
                Width = width,
                Height = height,
                Resolution = width,
                AspectPreset = aspect,
                VideoMode = FxVideoExportMode.DebugComparison,
                IncludeRealtimePass = true,
                IncludeHalfSpeedDebugPass = true,
                IncludeDebugBounds = true,
                IncludeDebugTrackBoxes = true,
                IncludeDebugOverdraw = _videoIncludeOverdraw,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportActivePngSequence() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportImageMode mode = _viewportMode switch {
                PreviewViewportMode.OverdrawHeatmap => FxExportImageMode.OverdrawHeatmap,
                PreviewViewportMode.BoundsWireframe => FxExportImageMode.BoundsWireframe,
                PreviewViewportMode.TrackAttribution => FxExportImageMode.TrackAttribution,
                _ => FxExportImageMode.Beauty
            };

            FxExportResolutionUtility.ResolvePresetDimensions(
                _exportResolutionPreset,
                out int width,
                out int height,
                out FxAspectPreset aspect);

            FxExportResult res = FxEditorExportService.ExportPngSequence(new FxPngSequenceExportRequest {
                View = BuildCurrentViewSettings(forExport: true),
                Fps = _sequenceExportFps,
                Width = width,
                Height = height,
                Resolution = width,
                AspectPreset = aspect,
                Mode = mode,
                CleanOutput = _exportCleanPng && mode == FxExportImageMode.Beauty,
                OutputDirectory = _exportDirectory
            });
            RecordExportResult(res);
        }

        private void ExportActiveAuditAndTelemetryJson() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportResult res = FxEditorExportService.ExportAuditAndTelemetryJson(
                _activeDefinition,
                _seed,
                _exportDirectory);
            RecordExportResult(res);
        }

        private void ExportProceduralAtlas() {
            if (IsEditorBusyForPreview()) {
                return;
            }

            FxExportResult res = FxEditorExportService.ExportProceduralTextureAtlas(_exportDirectory);
            RecordExportResult(res);
        }

        private void ExportShape2DPng(string shapeName) {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxExportResult res = FxEditorExportService.ExportCustomShape2DPng(
                _activeDefinition,
                shapeName,
                _seed,
                _exportDirectory,
                includeDiagnosticSheet: true);
            RecordExportResult(res);
        }

        private void ExportMesh3D(string meshName, FxMeshExportFormat format) {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            string targetDir = format == FxMeshExportFormat.UnityMeshAsset
                ? _unityAssetExportFolder
                : _exportDirectory;

            FxExportResult res = FxEditorExportService.ExportCustomMesh3D(
                _activeDefinition,
                meshName,
                format,
                targetDir,
                _seed);
            RecordExportResult(res);

            if (res.Success && format == FxMeshExportFormat.UnityMeshAsset) {
                Mesh meshAsset = AssetDatabase.LoadAssetAtPath<Mesh>(res.PrimaryFilePath);
                if (meshAsset != null) {
                    EditorGUIUtility.PingObject(meshAsset);
                }
            }
        }

        private void BakeSelectedWithThumbnail() {
            if (IsEditorBusyForPreview() || _activeDefinition == null || Application.isPlaying) {
                return;
            }

            FxExportResult res = FxEditorExportService.BakePrefabWithThumbnail(
                _activeDefinition,
                new FxBakeOptions {
                    OutputRootFolder = IsoFxPrefabBaker.DefaultOutputRoot,
                    Scale = _scale,
                    Seed = _seed,
                    RequireAuditPass = true,
                    OverwriteExisting = true
                },
                string.IsNullOrWhiteSpace(_exportDirectory)
                    ? null
                    : FxEditorExportService.GetDefinitionExportDirectory(_exportDirectory, _activeDefinition.Meta.Id),
                _perspective,
                _cameraDistance,
                _lighting,
                thumbnailSize: 768);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(res.PrimaryFilePath);
            if (prefab != null) {
                EditorGUIUtility.PingObject(prefab);
                Selection.activeObject = prefab;
            }

            RecordExportResult(res);
        }

        private void OpenExportsFolder() {
            string dir = string.IsNullOrWhiteSpace(_exportDirectory)
                ? FxEditorExportService.GetDefaultExportsDirectory()
                : _exportDirectory;
            if (!System.IO.Directory.Exists(dir)) {
                System.IO.Directory.CreateDirectory(dir);
            }

            EditorUtility.RevealInFinder(dir);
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

        private void RebuildTrackToggles(FxCompiledInstance inst) {
            _trackToggles.Clear();
            if (inst == null) {
                return;
            }

            for (int i = 0; i < inst.CompiledDecals.Count; i++) {
                GroundDecalSpec s = inst.CompiledDecals[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Decal:{i}:{s.Name}",
                    Tag = $"D{i + 1}",
                    Name = s.Name,
                    Kind = s.Shape == DecalShape.CircleRing ? "Ring" : "Decal"
                });
            }

            for (int i = 0; i < inst.CompiledEmitters.Count; i++) {
                EmitterSpec s = inst.CompiledEmitters[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Emitter:{i}:{s.Name}",
                    Tag = $"E{i + 1}",
                    Name = s.Name,
                    Kind = "Emit"
                });
            }

            for (int i = 0; i < inst.CompiledSlashes.Count; i++) {
                SlashSpec s = inst.CompiledSlashes[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Slash:{i}:{s.Name}",
                    Tag = $"S{i + 1}",
                    Name = s.Name,
                    Kind = "Slash"
                });
            }

            for (int i = 0; i < inst.CompiledTrails.Count; i++) {
                TrailSpec s = inst.CompiledTrails[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Trail:{i}:{s.Name}",
                    Tag = $"T{i + 1}",
                    Name = s.Name,
                    Kind = "Trail"
                });
            }

            for (int i = 0; i < inst.CompiledRibbonTrails.Count; i++) {
                RibbonTrailSpec s = inst.CompiledRibbonTrails[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Ribbon:{i}:{s.Name}",
                    Tag = $"RB{i + 1}",
                    Name = s.Name,
                    Kind = "Ribbon"
                });
            }

            for (int i = 0; i < inst.CompiledBeams.Count; i++) {
                BeamSpec s = inst.CompiledBeams[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Beam:{i}:{s.Name}",
                    Tag = $"B{i + 1}",
                    Name = s.Name,
                    Kind = "Beam"
                });
            }

            for (int i = 0; i < inst.CompiledMeshes3D.Count; i++) {
                Mesh3DSpec s = inst.CompiledMeshes3D[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Mesh3D:{i}:{s.Name}",
                    Tag = $"M{i + 1}",
                    Name = s.Name,
                    Kind = "Mesh3D"
                });
            }

            for (int i = 0; i < inst.CompiledMeshArrays.Count; i++) {
                TrackArraySpec s = inst.CompiledMeshArrays[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"MeshArray:{i}:{s.Name}",
                    Tag = $"MA{i + 1}",
                    Name = s.Name,
                    Kind = "Array"
                });
            }

            for (int i = 0; i < inst.CompiledShields.Count; i++) {
                ShieldSpec s = inst.CompiledShields[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Shield:{i}:{s.Name}",
                    Tag = $"SH{i + 1}",
                    Name = s.Name,
                    Kind = "Shield"
                });
            }

            for (int i = 0; i < inst.CompiledBoundMeshShells.Count; i++) {
                BoundMeshShellSpec s = inst.CompiledBoundMeshShells[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"BoundMesh:{i}:{s.Name}",
                    Tag = $"BS{i + 1}",
                    Name = s.Name,
                    Kind = "Bound"
                });
            }

            for (int i = 0; i < inst.CompiledGpuFields.Count; i++) {
                GpuFieldSpec s = inst.CompiledGpuFields[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"GpuField:{i}:{s.Name}",
                    Tag = $"GF{i + 1}",
                    Name = s.Name,
                    Kind = "Gpu"
                });
            }

            for (int i = 0; i < inst.CompiledOuterShells.Count; i++) {
                FxCompiledOuterShell os = inst.CompiledOuterShells[i];
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"OuterShell:{i}:{os.Name}",
                    Tag = $"OS{i + 1}",
                    Name = os.Name,
                    Kind = os.IsEcho ? "Echo" : "Shell"
                });
            }

            for (int i = 0; i < inst.CompiledLights.Count; i++) {
                LightSpec s = inst.CompiledLights[i].Spec;
                _trackToggles.Add(new TrackToggleItem {
                    Key = $"Light:{i}:{s.Name}",
                    Tag = $"L{i + 1}",
                    Name = s.Name,
                    Kind = "Light"
                });
            }
        }

        private void ApplyMutedTracks(FxCompiledInstance inst) {
            FxEditorExportService.ApplyMutedTracks(inst, _mutedTrackKeys);
        }

        private void CacheCustomShapePreviews(FxBlueprint bp) {
            if (bp == null) {
                return;
            }

            for (int i = 0; i < bp.CustomShapes2D.Count; i++) {
                CustomShape2DSpec spec = bp.CustomShapes2D[i];
                ShapeTextureHandle handle = FxShapeCache.Acquire2D(spec);
                _cachedShape2DPreviews.Add(new CachedShape2DPreview {
                    Name = spec.Name,
                    Resolution = spec.Resolution,
                    GridCols = spec.GridCols,
                    GridRows = spec.GridRows,
                    IsFlipbook = spec.IsFlipbook,
                    Handle = handle
                });
            }

            for (int i = 0; i < bp.CustomMeshes3D.Count; i++) {
                CustomMesh3DSpec meshSpec = bp.CustomMeshes3D[i];
                ShapeMeshHandle handle = default;
                try {
                    handle = FxShapeCache.AcquireMesh3D(meshSpec);
                    _cachedMesh3DInfos.Add(new CachedMesh3DInfo {
                        Name = meshSpec.Name,
                        Metrics = handle.Metrics
                    });
                } finally {
                    if (handle.IsValid) {
                        FxShapeCache.ReleaseMesh3D(handle.ContentHash);
                    }
                }
            }
        }

        private void ClearCachedCustomShapePreviews() {
            for (int i = 0; i < _cachedShape2DPreviews.Count; i++) {
                ShapeTextureHandle handle = _cachedShape2DPreviews[i].Handle;
                if (handle.IsValid) {
                    FxShapeCache.Release2D(handle.ContentHash);
                }
            }

            _cachedShape2DPreviews.Clear();
            _cachedMesh3DInfos.Clear();
        }

        private void RunAuditForSelected() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            FxAuditReport rawReport = FxAuditorRunner.AuditDefinitionFull(
                _activeDefinition,
                sourceFilePath: null,
                new SimAuditOptions { Seed = _seed },
                existingRig: null);
            _lastAuditReport = FxAuditPreferences.FilterReportForOutput(rawReport);
        }

        private void BakeSelectedDefinition() {
            if (IsEditorBusyForPreview() || _activeDefinition == null || Application.isPlaying) {
                return;
            }

            FxBakeResult res = IsoFxPrefabBaker.BakeDefinition(_activeDefinition, new FxBakeOptions {
                OutputRootFolder = IsoFxPrefabBaker.DefaultOutputRoot,
                Scale = _scale,
                Seed = _seed,
                RequireAuditPass = true,
                OverwriteExisting = true
            });

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(res.PrefabAssetPath);
            if (prefab != null) {
                EditorGUIUtility.PingObject(prefab);
                Selection.activeObject = prefab;
            }

            Debug.Log($"[IsoFx Preview] Baked '{res.FxId}' -> {res.PrefabAssetPath}");
        }

        private void PingActiveDefinitionSource() {
            if (IsEditorBusyForPreview() || _activeDefinition == null) {
                return;
            }

            string path = FxAuditorRunner.FindSourceFileForDefinition(_activeDefinition);
            if (string.IsNullOrEmpty(path)) {
                ShowNotification(new GUIContent("Source file not found in Definitions directory."));
                return;
            }

            string normalized = path.Replace('\\', '/');
            int assetsIdx = normalized.IndexOf("Assets/", StringComparison.OrdinalIgnoreCase);
            if (assetsIdx >= 0) {
                normalized = normalized.Substring(assetsIdx);
            }

            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<MonoScript>(normalized);
            if (asset != null) {
                EditorGUIUtility.PingObject(asset);
            }
        }
    }
}
