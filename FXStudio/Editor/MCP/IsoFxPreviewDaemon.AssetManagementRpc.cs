using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.CustomAssets;
using UnityEditor;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxPreviewDaemon {
        private sealed class PlannedBatchFileWrite {
            public string FullPath;
            public string AssetRelPath;
            public string ExtKind;
            public string Content;
        }

        private sealed class BatchExecutionSummary {
            public bool AllSuccess = true;
            public bool StaticAuditPassed = true;
            public bool TouchedCSharp;
            public bool GeneratedSvgUpdated;
            public bool CatalogUpdated;
            public int SyncedSvgCount;
            public int CompiledShaderCount;
            public readonly List<object> WrittenFilesOut = new List<object>();
            public readonly List<object> ShaderResultsOut = new List<object>();
            public readonly List<object> StaticIssuesOut = new List<object>();
            public readonly List<object> RawErrors = new List<object>();
            public readonly List<object> RawWarnings = new List<object>();
            public readonly List<object> ErrorsWithFix = new List<object>();
            public readonly List<string> Warnings = new List<string>();
            public readonly Dictionary<string, string> AffectedFolders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> TouchedCsFullPaths = new List<string>();
        }

        private static void ExecuteGetFxStatus(Dictionary<string, object> args, QueuedHttpTask task) {
            task.ResponseJson = ExecuteGetFxStatusJson(args, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteListFxAssets(Dictionary<string, object> args, QueuedHttpTask task) {
            task.ResponseJson = ExecuteListFxAssetsJson(args, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteReadFxAsset(Dictionary<string, object> args, QueuedHttpTask task) {
            task.ResponseJson = ExecuteReadFxAssetJson(args, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteWriteFxAssetsBatch(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "write_fx_assets_batch",
                    reason: "Unity Editor is currently compiling or reloading assemblies. Retry write_fx_assets_batch once ready.",
                    retryPayload: args);
                return;
            }

            task.ResponseJson = ExecuteWriteFxAssetsBatchJson(args, defaultRefreshAssets: true, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteApplyAndVerify(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "apply_and_verify",
                    reason: "Unity Editor is currently compiling or reloading assemblies. Retry apply_and_verify once ready.",
                    retryPayload: args);
                return;
            }

            task.ResponseJson = ExecuteApplyAndVerifyJson(args, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteDeleteFxAsset(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "delete_fx_asset",
                    reason: "Unity Editor is currently compiling or reloading assemblies. Retry delete_fx_asset once ready.",
                    retryPayload: args);
                return;
            }

            task.ResponseJson = ExecuteDeleteFxAssetJson(args, defaultRefreshAssets: true, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteSyncCustomAssets(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "sync_custom_assets",
                    reason: "Unity Editor is currently compiling or reloading assemblies. Retry sync_custom_assets once ready.",
                    retryPayload: args);
                return;
            }

            task.ResponseJson = ExecuteSyncCustomAssetsJson(args, out int statusCode);
            task.StatusCode = statusCode;
        }

        internal static string ExecuteGetFxStatusJson(Dictionary<string, object> args, out int statusCode) {
            statusCode = 200;
            var warnings = new List<string>(2);
            FxAuditProfile auditProfile = ParseAuditProfile(args, warnings, FxAuditProfile.Strict);
            string fxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: true);
            bool includeSimMetrics = GetBool(args, "includeSimMetrics", false);
            uint seed = GetUInt(args, "seed", 1234u);

            List<string> compileErrors = IsoFxCompileStateTracker.GetLastCompileErrors();
            var compileErrorList = new List<object>(compileErrors.Count);
            for (int i = 0; i < compileErrors.Count; i++) {
                compileErrorList.Add(compileErrors[i]);
            }

            bool isCompiling = IsoFxCompileStateTracker.IsCompiling;
            bool isAwaitingReload = IsoFxCompileStateTracker.IsAwaitingAssemblyReload;
            string daemonStatus = (isCompiling || isAwaitingReload)
                ? "compiling"
                : (IsoFxCompileStateTracker.LastCompileFailed ? "compile_failed" : "ready");

            var daemonInfo = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "status", daemonStatus },
                { "port", s_activePort },
                { "url", ActiveUrl },
                { "unityVersion", s_cachedUnityVersion },
                { "projectRoot", IsoFxCompileStateTracker.CachedProjectRoot },
                { "rendersDir", IsoFxCompileStateTracker.CachedRendersDir },
                { "isCompiling", isCompiling },
                { "isAwaitingReload", isAwaitingReload },
                { "lastCompileFailed", IsoFxCompileStateTracker.LastCompileFailed },
                { "compilationGeneration", IsoFxCompileStateTracker.CompilationGeneration },
                { "attachAuditMessages", FxAuditPreferences.AttachAuditMessages },
                { "auditProfile", auditProfile.ToString() },
                { "compilerErrors", compileErrorList }
            };

            if (string.IsNullOrWhiteSpace(fxId)) {
                List<IFxDefinition> allDefs = FxAuditorRunner.DiscoverAllDefinitions();
                var summaries = new List<object>(allDefs.Count);
                for (int i = 0; i < allDefs.Count; i++) {
                    IFxDefinition d = allDefs[i];
                    FxMeta m = d.Meta;
                    string src = FxAuditorRunner.FindSourceFileForDefinition(d);
                    string relSrc = ToProjectAssetPath(src);
                    bool isFolderFx = FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(relSrc, out _, out string folderPath);

                    summaries.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", m.Id },
                        { "displayName", m.DisplayName },
                        { "className", d.GetType().Name },
                        { "category", m.Category.ToString() },
                        { "budgetTier", m.BudgetTier.ToString() },
                        { "executionMode", d is IFxScriptedFx ? "Scripted" : d.ExecutionMode.ToString() },
                        { "duration", m.Duration },
                        { "isLooping", m.IsLooping },
                        { "folderPath", isFolderFx ? folderPath : string.Empty },
                        { "sourceFile", relSrc }
                    });
                }

                var listPayload = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "daemon", daemonInfo },
                    { "definitionCount", allDefs.Count },
                    { "definitions", summaries },
                    { "auditProfile", auditProfile.ToString() }
                };

                return BuildAciEnvelopeJson(
                    ok: true,
                    status: daemonStatus,
                    summary: $"Listed {allDefs.Count} compiled FX definition(s); daemon status='{daemonStatus}'.",
                    data: listPayload,
                    warnings: warnings,
                    topLevelExtras: listPayload);
            }

            string trimmedFxId = fxId.Trim();
            IFxDefinition def = FxAuditorRunner.FindDefinitionById(trimmedFxId);
            bool runFullSim = def != null && includeSimMetrics && !IsoFxCompileStateTracker.LastCompileFailed && !isCompiling && !isAwaitingReload;

            FxAuditReport rawReport = runFullSim
                ? BuildFullStatusReport(def, seed, auditProfile)
                : BuildFastStatusReport(trimmedFxId, def, seed, compileErrors);

            FxAuditReport outputReport = FxAuditPreferences.FilterReportForOutput(rawReport, auditProfile);
            var issuesOut = SerializeAuditIssues(outputReport);
            List<object> errorsWithFix = MapAuditReportErrorsWithFix(outputReport);
            AppendAuditReportWarnings(outputReport, warnings);

            bool foundDefOrFile = def != null || !string.IsNullOrEmpty(IsoFxCompileStateTracker.FindCandidateDefinitionFile(trimmedFxId));
            string resultStatus = !foundDefOrFile
                ? "not_found"
                : (IsoFxCompileStateTracker.LastCompileFailed
                    ? "compile_failed"
                    : (outputReport.Passed ? "ready" : "audit_failed"));

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", def != null ? def.Meta.Id : outputReport.FxId },
                { "className", def != null ? def.GetType().Name : (outputReport.FxStatus?.Metadata?.ClassName ?? string.Empty) },
                { "includeSimMetrics", runFullSim },
                { "auditProfile", auditProfile.ToString() },
                { "passed", outputReport.Passed },
                { "daemon", daemonInfo },
                { "issues", issuesOut },
                { "fxStatus", FxJson.SerializeStatusSnapshot(outputReport.FxStatus) }
            };

            var nextSteps = new List<object>();
            if (!outputReport.Passed && foundDefOrFile) {
                nextSteps.Add(MakeNextStep(
                    "apply_and_verify",
                    "Fix the issues in errorsWithFix and re-verify atomically.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", def != null ? def.Meta.Id : trimmedFxId },
                        { "auditProfile", auditProfile.ToString() }
                    }));
            } else if (outputReport.Passed && def != null) {
                nextSteps.Add(MakeNextStep(
                    "render",
                    "Capture visual verification contact sheet.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", def.Meta.Id },
                        { "mode", "contact_sheet" },
                        { "autoFrameBounds", true },
                        { "auditProfile", auditProfile.ToString() }
                    }));
            }

            return BuildAciEnvelopeJson(
                ok: foundDefOrFile && outputReport.Passed,
                status: resultStatus,
                summary: $"Status for '{trimmedFxId}': {resultStatus} (sim={runFullSim}, profile={auditProfile}, errors={errorsWithFix.Count}).",
                data: payload,
                errorsWithFix: errorsWithFix,
                warnings: warnings,
                nextSteps: nextSteps,
                topLevelExtras: payload);
        }

        private static FxAuditReport BuildFullStatusReport(IFxDefinition def, uint seed, FxAuditProfile auditProfile) {
            var report = new FxAuditReport {
                FxId = def.Meta.Id,
                Passed = true
            };

            List<string> sourceFiles = FxAuditorRunner.FindAllSourceFilesForDefinition(def, includeGeneratedFiles: true);
            if (sourceFiles.Count > 0) {
                IsoFxStaticAuditor.AuditFiles(sourceFiles, report);
            }

            string typeName = def.GetType().Name;
            string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{typeName}";
            FxCustomAssetsStatus customAssets = Directory.Exists(Path.GetFullPath(folderAssetPath))
                ? FxCustomAssetAuditBridge.AuditDefinitionFolder(
                    typeName,
                    folderAssetPath,
                    report,
                    includeStaticSourceValidation: sourceFiles.Count == 0)
                : new FxCustomAssetsStatus();

            List<string> normalizedSources = BuildNormalizedSourceList(sourceFiles, customAssets);
            uint safeSeed = seed == 0u ? 1234u : seed;
            return IsoFxSimAuditor.AuditInternal(
                def,
                new SimAuditOptions { Seed = safeSeed },
                existingRig: null,
                targetReport: report,
                customAssetsFromDisk: customAssets,
                sourceFiles: normalizedSources,
                profile: auditProfile);
        }

        private static FxAuditReport BuildFastStatusReport(
            string fxId,
            IFxDefinition def,
            uint seed,
            IReadOnlyList<string> compileErrors) {
            var report = new FxAuditReport {
                FxId = def != null ? def.Meta.Id : fxId,
                Passed = true
            };

            if (IsoFxCompileStateTracker.LastCompileFailed && compileErrors != null && compileErrors.Count > 0) {
                report.Passed = false;
                for (int i = 0; i < compileErrors.Count; i++) {
                    report.CompilerErrors.Add(compileErrors[i]);
                }

                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_COMPILE_FAILED",
                    $"Unity C# compilation failed with {compileErrors.Count} error(s).",
                    fixHint: "Fix the reported C# compiler errors and re-run compile_and_audit or apply_and_verify.");
            }

            if (def == null) {
                string candidate = IsoFxCompileStateTracker.FindCandidateDefinitionFile(fxId);
                if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate)) {
                    IsoFxStaticAuditor.AuditFile(candidate, report);
                } else {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_DEFINITION_NOT_FOUND",
                        $"No compiled IFxDefinition or source file matched '{fxId}'.",
                        fixHint: "Call list_fx_assets to inspect available FX definitions.");
                }

                FxAuditorRunner.EnsureStatusSnapshotForNonCompiledReport(report, fxId, candidate);
                return report;
            }

            List<string> sourceFiles = FxAuditorRunner.FindAllSourceFilesForDefinition(def, includeGeneratedFiles: true);
            if (sourceFiles.Count > 0) {
                IsoFxStaticAuditor.AuditFiles(sourceFiles, report);
            }

            string typeName = def.GetType().Name;
            string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{typeName}";
            FxCustomAssetsStatus customAssets = Directory.Exists(Path.GetFullPath(folderAssetPath))
                ? FxCustomAssetAuditBridge.AuditDefinitionFolder(
                    typeName,
                    folderAssetPath,
                    report,
                    includeStaticSourceValidation: sourceFiles.Count == 0)
                : new FxCustomAssetsStatus();

            uint safeSeed = seed == 0u ? 1234u : seed;
            FxBlueprint previewBp = null;
            FxBlueprint runtimeBp = null;
            bool runtimeCompiledOk = true;

            try {
                previewBp = FxBlueprintCompiler.BuildBlueprint(def, new FxContext(safeSeed, palette: null, scale: 1f, isPreview: true));
                report.Metrics.Duration = def.Meta.Duration;
                report.Metrics.EffectiveTotalDuration = previewBp.ComputeTotalDurationWithAftermath();
                report.Metrics.IsLooping = def.Meta.IsLooping;
                report.Metrics.EmitterCount = previewBp.Emitters.Count;
                report.Metrics.CustomShape2DCount = previewBp.CustomShapes2D.Count;
                report.Metrics.CustomMesh3DCount = previewBp.CustomMeshes3D.Count;
            } catch (FxStudioBuildException bEx) {
                report.AddIssue(FxAuditSeverity.Error, "FX_BUILD_ERROR", bEx.Message, trackName: bEx.TrackName, fixHint: "Fix the FxStudioBuildException raised while compiling the preview blueprint.");
            } catch (Exception ex) {
                report.AddIssue(FxAuditSeverity.Error, "FX_BUILD_ERROR", ex.Message, fixHint: "Fix the exception thrown while building the preview blueprint.");
            }

            try {
                runtimeBp = FxBlueprintCompiler.BuildBlueprint(def, new FxContext(safeSeed, palette: null, scale: 1f, isPreview: false));
                report.Metrics.RuntimeBranchCompiledOk = true;
            } catch (Exception ex) {
                runtimeCompiledOk = false;
                report.Metrics.RuntimeBranchCompiledOk = false;
                report.AddIssue(FxAuditSeverity.Error, "FX_SIM_RUNTIME_BRANCH_ERROR", ex.Message, fixHint: "Fix the exception thrown when building the runtime (isPreview=false) blueprint.");
            }

            List<string> normalizedSources = BuildNormalizedSourceList(sourceFiles, customAssets);
            IsoFxSimAuditor.PopulateEarlyStatusSnapshot(
                report,
                def,
                customAssets,
                normalizedSources,
                previewBp,
                shapes2D: null,
                meshes3D: null,
                runtimeCompiledOk: runtimeCompiledOk,
                runtimeBp: runtimeBp);

            if (previewBp != null && report.FxStatus != null) {
                for (int i = 0; i < previewBp.ActCues.Count; i++) {
                    ActCueSpec cue = previewBp.ActCues[i];
                    report.FxStatus.Acts.Add(new FxActStatus {
                        Index = i,
                        Preset = cue.Preset.ToString(),
                        WindupDuration = cue.WindupDuration,
                        HitTimestamp = cue.HitTimestamp,
                        HitStopDuration = cue.HitStopDuration,
                        RecoveryDuration = cue.RecoveryDuration,
                        CameraShakeAmp = cue.CameraShakeAmp,
                        KnockbackDistance = cue.KnockbackDistance,
                        HasOpticalPunch = cue.OpticalPunchDuration > 0f || cue.OpticalBloomBoost > 0f
                    });
                }
            }

            return report;
        }

        private static List<string> BuildNormalizedSourceList(List<string> sourceFiles, FxCustomAssetsStatus customAssets) {
            var normalizedSources = new List<string>((sourceFiles != null ? sourceFiles.Count : 0) + 4);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (sourceFiles != null) {
                for (int i = 0; i < sourceFiles.Count; i++) {
                    string rel = ToProjectAssetPath(sourceFiles[i]);
                    if (seen.Add(rel)) {
                        normalizedSources.Add(rel);
                    }
                }
            }

            if (customAssets != null) {
                for (int i = 0; i < customAssets.Shaders.Count; i++) {
                    string p = customAssets.Shaders[i].SnippetPath;
                    if (!string.IsNullOrEmpty(p) && seen.Add(p)) {
                        normalizedSources.Add(p);
                    }
                }

                for (int i = 0; i < customAssets.Includes.Count; i++) {
                    string p = customAssets.Includes[i].AssetPath;
                    if (!string.IsNullOrEmpty(p) && seen.Add(p)) {
                        normalizedSources.Add(p);
                    }
                }

                for (int i = 0; i < customAssets.Svgs.Count; i++) {
                    string p = customAssets.Svgs[i].AssetPath;
                    if (!string.IsNullOrEmpty(p) && seen.Add(p)) {
                        normalizedSources.Add(p);
                    }
                }
            }

            return normalizedSources;
        }

        private static List<object> SerializeAuditIssues(FxAuditReport report) {
            var list = new List<object>(report != null && report.Issues != null ? report.Issues.Count : 0);
            if (report == null || report.Issues == null) {
                return list;
            }

            for (int i = 0; i < report.Issues.Count; i++) {
                FxAuditIssue issue = report.Issues[i];
                list.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "severity", issue.Severity.ToString() },
                    { "code", issue.Code ?? string.Empty },
                    { "filePath", issue.FilePath ?? string.Empty },
                    { "line", issue.Line },
                    { "trackName", issue.TrackName ?? string.Empty },
                    { "trackTag", issue.TrackTag ?? string.Empty },
                    { "timestamp", issue.Timestamp },
                    { "message", issue.Message ?? string.Empty },
                    { "fixHint", issue.FixHint ?? string.Empty }
                });
            }

            return list;
        }

        internal static string ExecuteListFxAssetsJson(Dictionary<string, object> args, out int statusCode) {
            var warnings = new List<string>(2);
            string rawLookup = GetString(args, "fxClassName", string.Empty);
            if (string.IsNullOrWhiteSpace(rawLookup)) {
                rawLookup = GetString(args, "className", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(rawLookup)) {
                rawLookup = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            }

            bool includeGenerated = GetBool(args, "includeGenerated", true);
            string defsRootFull = GetNormalizedDefinitionsRootFull();

            if (!string.IsNullOrWhiteSpace(rawLookup) && !string.Equals(rawLookup.Trim(), "*", StringComparison.Ordinal)) {
                string folderName = ResolveFxFolderOrClassName(rawLookup);
                if (!IsSafeSinglePathSegment(folderName)) {
                    statusCode = 403;
                    string msg = $"Access denied: invalid fxClassName '{rawLookup}'.";
                    return BuildErrorEnvelopeJson("access_denied", msg, "FX_PATH_FORBIDDEN", msg, "Provide a valid single-segment FX class name or Meta.Id.", warnings: warnings);
                }

                string fullFolder = Path.Combine(defsRootFull, folderName);
                if (Directory.Exists(fullFolder)) {
                    List<object> files = CollectFolderAssetDescriptors(fullFolder, defsRootFull, includeGenerated);
                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxClassName", folderName },
                        { "folderPath", $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{folderName}" },
                        { "isFolderDefinition", true },
                        { "fileCount", files.Count },
                        { "files", files }
                    };
                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: true,
                        status: "completed",
                        summary: $"Listed {files.Count} file(s) in '{folderName}'.",
                        data: payload,
                        warnings: warnings,
                        topLevelExtras: payload);
                }

                string flatFile = Path.Combine(defsRootFull, folderName + ".cs");
                if (File.Exists(flatFile)) {
                    var singleList = new List<object>(1) {
                        BuildAssetDescriptor(flatFile, defsRootFull)
                    };
                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxClassName", folderName },
                        { "folderPath", IsoFxStaticAuditor.DefaultDefinitionsDirectory },
                        { "isFolderDefinition", false },
                        { "fileCount", 1 },
                        { "files", singleList }
                    };
                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: true,
                        status: "completed",
                        summary: $"Found flat definition file '{folderName}.cs'.",
                        data: payload,
                        warnings: warnings,
                        topLevelExtras: payload);
                }

                statusCode = 404;
                string notFoundMsg = $"No FX definition folder or file matched '{rawLookup}'.";
                return BuildErrorEnvelopeJson("not_found", notFoundMsg, "FX_DEFINITION_NOT_FOUND", notFoundMsg, "Call list_fx_assets without a filter to enumerate all definitions.", warnings: warnings);
            }

            var foldersOut = new List<object>();
            if (Directory.Exists(defsRootFull)) {
                string[] subDirs = Directory.GetDirectories(defsRootFull, "*", SearchOption.TopDirectoryOnly);
                Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < subDirs.Length; i++) {
                    string folderName = Path.GetFileName(subDirs[i]);
                    if (string.IsNullOrWhiteSpace(folderName) ||
                        string.Equals(folderName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    List<object> files = CollectFolderAssetDescriptors(subDirs[i], defsRootFull, includeGenerated);
                    foldersOut.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxClassName", folderName },
                        { "folderPath", $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{folderName}" },
                        { "fileCount", files.Count },
                        { "files", files }
                    });
                }
            }

            var flatFilesOut = new List<object>();
            if (Directory.Exists(defsRootFull)) {
                string[] rootCs = Directory.GetFiles(defsRootFull, "*.cs", SearchOption.TopDirectoryOnly);
                Array.Sort(rootCs, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < rootCs.Length; i++) {
                    flatFilesOut.Add(BuildAssetDescriptor(rootCs[i], defsRootFull));
                }
            }

            var allPayload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "definitionsDirectory", IsoFxStaticAuditor.DefaultDefinitionsDirectory },
                { "folderCount", foldersOut.Count },
                { "folders", foldersOut },
                { "flatFileCount", flatFilesOut.Count },
                { "flatFiles", flatFilesOut }
            };
            statusCode = 200;
            return BuildAciEnvelopeJson(
                ok: true,
                status: "completed",
                summary: $"Listed {foldersOut.Count} FX folder(s) and {flatFilesOut.Count} flat definition file(s).",
                data: allPayload,
                warnings: warnings,
                topLevelExtras: allPayload);
        }

        private static List<object> CollectFolderAssetDescriptors(
            string fullFolder,
            string defsRootFull,
            bool includeGenerated) {
            string[] allFiles = Directory.GetFiles(fullFolder, "*", SearchOption.AllDirectories);
            Array.Sort(allFiles, StringComparer.OrdinalIgnoreCase);

            var list = new List<object>(allFiles.Length);
            for (int i = 0; i < allFiles.Length; i++) {
                string relAssetPath = ToProjectAssetPath(allFiles[i]);
                string kind = ClassifyReadableDefinitionExtension(relAssetPath);
                if (string.IsNullOrEmpty(kind)) {
                    continue;
                }

                bool isGen = string.Equals(kind, "generatedCSharp", StringComparison.Ordinal) ||
                             string.Equals(kind, "generatedShader", StringComparison.Ordinal);
                if (!includeGenerated && isGen) {
                    continue;
                }

                list.Add(BuildAssetDescriptor(allFiles[i], defsRootFull));
            }

            return list;
        }

        private static Dictionary<string, object> BuildAssetDescriptor(string fullFilePath, string defsRootFull) {
            var info = new FileInfo(fullFilePath);
            string assetPath = ToProjectAssetPath(fullFilePath);
            string normFull = fullFilePath.Replace('\\', '/');
            string normDefs = defsRootFull.Replace('\\', '/').TrimEnd('/') + "/";
            string relPath = normFull.StartsWith(normDefs, StringComparison.OrdinalIgnoreCase)
                ? normFull.Substring(normDefs.Length)
                : Path.GetFileName(fullFilePath);
            string kind = ClassifyReadableDefinitionExtension(assetPath);
            bool isGen = string.Equals(kind, "generatedCSharp", StringComparison.Ordinal) ||
                         string.Equals(kind, "generatedShader", StringComparison.Ordinal);

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fileName", Path.GetFileName(fullFilePath) },
                { "relativePath", relPath },
                { "assetPath", assetPath },
                { "assetType", kind },
                { "isGenerated", isGen },
                { "sizeBytes", info.Exists ? info.Length : 0L },
                { "lastModifiedUtc", info.Exists ? info.LastWriteTimeUtc.ToString("O", CultureInfo.InvariantCulture) : string.Empty }
            };
        }

        internal static bool TryExecuteListFxAssetsThreadSafe(
            Dictionary<string, object> args,
            out string responseJson,
            out int statusCode) {
            responseJson = string.Empty;
            statusCode = 200;

            var warnings = new List<string>(2);
            string rawLookup = GetString(args, "fxClassName", string.Empty);
            if (string.IsNullOrWhiteSpace(rawLookup)) {
                rawLookup = GetString(args, "className", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(rawLookup)) {
                rawLookup = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            }

            bool includeGenerated = GetBool(args, "includeGenerated", true);
            string defsRootFull = GetNormalizedDefinitionsRootFull();

            if (!string.IsNullOrWhiteSpace(rawLookup) && !string.Equals(rawLookup.Trim(), "*", StringComparison.Ordinal)) {
                string trimmed = rawLookup.Trim();
                if (!IsSafeSinglePathSegment(trimmed)) {
                    statusCode = 403;
                    string msg = $"Access denied: invalid fxClassName '{rawLookup}'.";
                    responseJson = BuildErrorEnvelopeJson("access_denied", msg, "FX_PATH_FORBIDDEN", msg, "Provide a valid single-segment FX class name or Meta.Id.", warnings: warnings);
                    return true;
                }

                string fullFolder = Path.Combine(defsRootFull, trimmed);
                if (Directory.Exists(fullFolder)) {
                    List<object> files = CollectFolderAssetDescriptors(fullFolder, defsRootFull, includeGenerated);
                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxClassName", trimmed },
                        { "folderPath", $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{trimmed}" },
                        { "isFolderDefinition", true },
                        { "fileCount", files.Count },
                        { "files", files }
                    };
                    statusCode = 200;
                    responseJson = BuildAciEnvelopeJson(
                        ok: true,
                        status: "completed",
                        summary: $"Listed {files.Count} file(s) in '{trimmed}'.",
                        data: payload,
                        warnings: warnings,
                        topLevelExtras: payload);
                    return true;
                }

                string flatFile = Path.Combine(defsRootFull, trimmed + ".cs");
                if (File.Exists(flatFile)) {
                    var singleList = new List<object>(1) {
                        BuildAssetDescriptor(flatFile, defsRootFull)
                    };
                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxClassName", trimmed },
                        { "folderPath", IsoFxStaticAuditor.DefaultDefinitionsDirectory },
                        { "isFolderDefinition", false },
                        { "fileCount", 1 },
                        { "files", singleList }
                    };
                    statusCode = 200;
                    responseJson = BuildAciEnvelopeJson(
                        ok: true,
                        status: "completed",
                        summary: $"Found flat definition file '{trimmed}.cs'.",
                        data: payload,
                        warnings: warnings,
                        topLevelExtras: payload);
                    return true;
                }

                // Unknown lookup may be a Meta.Id requiring compiled definition resolution on main thread.
                return false;
            }

            responseJson = ExecuteListFxAssetsJson(args, out statusCode);
            return true;
        }

        internal static bool TryExecuteReadFxAssetThreadSafe(
            Dictionary<string, object> args,
            out string responseJson,
            out int statusCode) {
            responseJson = string.Empty;
            statusCode = 200;

            if (!TryResolveTargetPathInsideDefinitionsThreadSafe(
                    args,
                    out string fullTargetPath,
                    out string assetRelPath,
                    out int errCode,
                    out string errMsg,
                    out bool needsMainThreadLookup)) {
                if (needsMainThreadLookup) {
                    return false;
                }

                statusCode = errCode;
                responseJson = BuildErrorEnvelopeJson(
                    status: errCode == 403 ? "access_denied" : "validation_failed",
                    summary: errMsg,
                    code: errCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                    message: errMsg,
                    fix: "Provide a valid path inside Assets/External/FxStudio/Definitions/.");
                return true;
            }

            responseJson = FormatReadFxAssetResponse(fullTargetPath, assetRelPath, out statusCode);
            return true;
        }

        internal static string ExecuteReadFxAssetJson(Dictionary<string, object> args, out int statusCode) {
            if (!TryResolveTargetPathInsideDefinitions(
                    args,
                    out string fullTargetPath,
                    out string assetRelPath,
                    out int errCode,
                    out string errMsg)) {
                statusCode = errCode;
                return BuildErrorEnvelopeJson(
                    status: errCode == 403 ? "access_denied" : "validation_failed",
                    summary: errMsg,
                    code: errCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                    message: errMsg,
                    fix: "Provide a valid path inside Assets/External/FxStudio/Definitions/.");
            }

            return FormatReadFxAssetResponse(fullTargetPath, assetRelPath, out statusCode);
        }

        private static string FormatReadFxAssetResponse(string fullTargetPath, string assetRelPath, out int statusCode) {
            string assetType = ClassifyReadableDefinitionExtension(assetRelPath);
            if (string.IsNullOrEmpty(assetType)) {
                statusCode = 403;
                string msg = $"Reading '{assetRelPath}' is forbidden. Only .cs, .hlsl, {FxCustomShaderGenerator.SnippetExtension}, {FxCustomShaderGenerator.BundleExtension}, .svg, and generated .shader files inside Definitions/ may be read.";
                return BuildErrorEnvelopeJson("access_denied", msg, "FX_EXTENSION_FORBIDDEN", msg, "Request only allowed source file types inside Definitions/.");
            }

            if (!File.Exists(fullTargetPath)) {
                statusCode = 404;
                string msg = $"Asset not found at '{assetRelPath}'.";
                return BuildErrorEnvelopeJson("not_found", msg, "FX_ASSET_NOT_FOUND", msg, "Call list_fx_assets to confirm the exact file path.");
            }

            string defsRootFull = GetNormalizedDefinitionsRootFull();
            string normFull = fullTargetPath.Replace('\\', '/');
            string normDefs = defsRootFull.Replace('\\', '/').TrimEnd('/') + "/";
            string relPath = normFull.StartsWith(normDefs, StringComparison.OrdinalIgnoreCase)
                ? normFull.Substring(normDefs.Length)
                : Path.GetFileName(fullTargetPath);

            FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(assetRelPath, out string fxClassName, out _);
            var info = new FileInfo(fullTargetPath);

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxClassName", fxClassName ?? string.Empty },
                { "fileName", Path.GetFileName(fullTargetPath) },
                { "relativePath", relPath },
                { "assetPath", assetRelPath },
                { "filePath", fullTargetPath },
                { "assetType", assetType },
                { "sizeBytes", info.Length },
                { "content", File.ReadAllText(fullTargetPath, Encoding.UTF8) }
            };

            statusCode = 200;
            return BuildAciEnvelopeJson(
                ok: true,
                status: "completed",
                summary: $"Read '{assetRelPath}' ({info.Length} byte(s)).",
                data: payload,
                topLevelExtras: payload);
        }

        private static bool ValidateBatchWritesInMemory(
            Dictionary<string, object> args,
            List<string> warnings,
            out string resolvedDefaultFxClass,
            out bool overwrite,
            out List<PlannedBatchFileWrite> planned,
            out List<object> validationErrors,
            out int firstErrorStatusCode) {
            resolvedDefaultFxClass = string.Empty;
            overwrite = GetBool(args, "overwrite", true);
            planned = new List<PlannedBatchFileWrite>();
            var localValidationErrors = new List<object>();
            int localFirstErrorStatusCode = 200;

            void RecordError(int httpCode, string errorCode, string fileRef, string message, string fix) {
                if (localFirstErrorStatusCode == 200) {
                    localFirstErrorStatusCode = httpCode;
                }

                localValidationErrors.Add(MakeErrorWithFix(errorCode, message, fix, file: fileRef ?? string.Empty));
            }

            List<object> rawFiles = null;
            if (args != null) {
                if (args.TryGetValue("files", out object filesObj) && filesObj is List<object> canonicalFiles) {
                    rawFiles = canonicalFiles;
                } else if (args.TryGetValue("assets", out object assetsObj) && assetsObj is List<object> legacyAssets) {
                    AddDeprecationWarning(warnings, "assets", "files");
                    rawFiles = legacyAssets;
                }
            }

            if (rawFiles == null || rawFiles.Count == 0) {
                RecordError(
                    400,
                    "FX_EMPTY_FILE_BATCH",
                    string.Empty,
                    "Provide a non-empty 'files' array of { path, content } objects.",
                    "Pass at least one file object with 'path' (or 'fileName'/'relativePath') and non-null 'content'.");
                validationErrors = localValidationErrors;
                firstErrorStatusCode = localFirstErrorStatusCode;
                return false;
            }

            string rawDefaultLookup = GetString(args, "className", string.Empty);
            if (string.IsNullOrWhiteSpace(rawDefaultLookup)) {
                rawDefaultLookup = GetString(args, "fxClassName", string.Empty);
                if (!string.IsNullOrWhiteSpace(rawDefaultLookup)) {
                    AddDeprecationWarning(warnings, "fxClassName", "className");
                }
            }

            if (string.IsNullOrWhiteSpace(rawDefaultLookup)) {
                rawDefaultLookup = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            }

            if (!string.IsNullOrWhiteSpace(rawDefaultLookup)) {
                resolvedDefaultFxClass = ResolveFxFolderOrClassName(rawDefaultLookup);
                if (!IsSafeSinglePathSegment(resolvedDefaultFxClass)) {
                    RecordError(
                        403,
                        "FX_PATH_FORBIDDEN",
                        rawDefaultLookup,
                        $"Invalid target folder/class name '{rawDefaultLookup}'.",
                        "Use only letters, digits, underscores, or hyphens for fxId/className.");
                    validationErrors = localValidationErrors;
                    firstErrorStatusCode = localFirstErrorStatusCode;
                    return false;
                }
            }

            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            char[] invalidFileNameChars = Path.GetInvalidFileNameChars();

            for (int i = 0; i < rawFiles.Count; i++) {
                if (!(rawFiles[i] is Dictionary<string, object> itemMap)) {
                    RecordError(
                        400,
                        "FX_INVALID_FILE_ITEM",
                        $"files[{i}]",
                        $"files[{i}] must be a JSON object.",
                        "Use { path, content } for every entry in 'files'.");
                    continue;
                }

                var resolveMap = new Dictionary<string, object>(itemMap, StringComparer.Ordinal);
                if (!resolveMap.ContainsKey("fxClassName") &&
                    !resolveMap.ContainsKey("className") &&
                    !resolveMap.ContainsKey("fxId") &&
                    !string.IsNullOrWhiteSpace(resolvedDefaultFxClass)) {
                    resolveMap["fxClassName"] = resolvedDefaultFxClass;
                }

                string rawItemPath = GetString(itemMap, "path", string.Empty);
                if (string.IsNullOrWhiteSpace(rawItemPath)) {
                    rawItemPath = GetString(itemMap, "relativePath", string.Empty);
                }

                if (string.IsNullOrWhiteSpace(rawItemPath)) {
                    rawItemPath = GetString(itemMap, "fileName", string.Empty);
                }

                if (!TryResolveTargetPathInsideDefinitions(
                        resolveMap,
                        out string fullPath,
                        out string assetRelPath,
                        out int resolveCode,
                        out string resolveErr)) {
                    RecordError(
                        resolveCode,
                        resolveCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                        rawItemPath,
                        $"files[{i}]: {resolveErr}",
                        "Target files must stay strictly inside Assets/External/FxStudio/Definitions/ without '..' path traversal.");
                    continue;
                }

                string fileNameOnly = Path.GetFileName(fullPath);
                if (string.IsNullOrWhiteSpace(fileNameOnly) ||
                    string.Equals(fileNameOnly, ".", StringComparison.Ordinal) ||
                    string.Equals(fileNameOnly, "..", StringComparison.Ordinal) ||
                    fileNameOnly.IndexOfAny(invalidFileNameChars) >= 0 ||
                    assetRelPath.EndsWith("/", StringComparison.Ordinal)) {
                    RecordError(
                        400,
                        "FX_INVALID_FILE_NAME",
                        assetRelPath,
                        $"files[{i}]: Invalid target file name '{fileNameOnly}'.",
                        "Provide a valid file name with an allowed extension (.cs, .svg, .hlsl, .fxshader.hlsl, .fxshaders.hlsl).");
                    continue;
                }

                string extKind = ClassifyAllowedDefinitionExtension(assetRelPath);
                if (string.IsNullOrEmpty(extKind)) {
                    RecordError(
                        403,
                        "FX_EXTENSION_FORBIDDEN",
                        assetRelPath,
                        $"files[{i}]: Forbidden asset path or extension '{assetRelPath}'. Only .cs, .svg, .hlsl include helpers, {FxCustomShaderGenerator.SnippetExtension}, and {FxCustomShaderGenerator.BundleExtension} inside Definitions/<FxClassName>/ are permitted.",
                        $"Rename the file to use an allowed extension (.cs, .svg, .hlsl, {FxCustomShaderGenerator.SnippetExtension}, {FxCustomShaderGenerator.BundleExtension}) outside Generated/.");
                    continue;
                }

                if ((string.Equals(extKind, "hlsl", StringComparison.Ordinal) ||
                     string.Equals(extKind, "hlsl_include", StringComparison.Ordinal) ||
                     string.Equals(extKind, "svg", StringComparison.Ordinal)) &&
                    !FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(assetRelPath, out _, out _)) {
                    RecordError(
                        400,
                        "FX_SUBFOLDER_REQUIRED",
                        assetRelPath,
                        $"files[{i}]: Custom asset '{assetRelPath}' must reside inside a subfolder Definitions/<FxClassName>/.",
                        "Place custom shader/include/SVG files inside Assets/External/FxStudio/Definitions/<FxClassName>/.");
                    continue;
                }

                if (!TryExtractContentString(itemMap, warnings, out string itemContent)) {
                    RecordError(
                        400,
                        "FX_MISSING_CONTENT",
                        assetRelPath,
                        $"files[{i}] ('{assetRelPath}'): missing non-null 'content'.",
                        "Include a string 'content' field for every file in the batch.");
                    continue;
                }

                if (!seenTargets.Add(fullPath)) {
                    RecordError(
                        400,
                        "FX_DUPLICATE_BATCH_TARGET",
                        assetRelPath,
                        $"files[{i}]: duplicate target path '{assetRelPath}' in the same batch.",
                        "Ensure each file in 'files' targets a unique destination path.");
                    continue;
                }

                if (!overwrite && File.Exists(fullPath)) {
                    RecordError(
                        409,
                        "FX_FILE_EXISTS",
                        assetRelPath,
                        $"files[{i}]: asset already exists at '{assetRelPath}' and overwrite is false.",
                        "Set overwrite=true to replace existing files or remove the duplicate target.");
                    continue;
                }

                planned.Add(new PlannedBatchFileWrite {
                    FullPath = fullPath,
                    AssetRelPath = assetRelPath,
                    ExtKind = extKind,
                    Content = itemContent.Replace("\r\n", "\n")
                });
            }

            validationErrors = localValidationErrors;
            firstErrorStatusCode = localFirstErrorStatusCode;
            if (localValidationErrors.Count > 0) {
                planned.Clear();
                return false;
            }

            return true;
        }

        private static BatchExecutionSummary WriteSyncAndStaticAuditBatch(List<PlannedBatchFileWrite> planned, List<string> warnings) {
            FxCustomShaderGenerator.InvalidateSnippetMetadataCache();
            var summary = new BatchExecutionSummary();
            if (warnings != null) {
                summary.Warnings.AddRange(warnings);
            }

            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                for (int i = 0; i < planned.Count; i++) {
                    PlannedBatchFileWrite item = planned[i];
                    string parentDir = Path.GetDirectoryName(item.FullPath);
                    if (!string.IsNullOrEmpty(parentDir)) {
                        Directory.CreateDirectory(parentDir);
                    }

                    File.WriteAllText(item.FullPath, item.Content, utf8NoBom);
                    summary.WrittenFilesOut.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "assetPath", item.AssetRelPath },
                        { "filePath", item.FullPath },
                        { "assetType", item.ExtKind }
                    });

                    if (string.Equals(item.ExtKind, "cs", StringComparison.Ordinal)) {
                        summary.TouchedCSharp = true;
                    }

                    if (FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(item.AssetRelPath, out string folderClass, out string folderAsset)) {
                        summary.AffectedFolders[folderClass] = folderAsset;
                    } else if (string.Equals(item.ExtKind, "cs", StringComparison.Ordinal)) {
                        summary.TouchedCsFullPaths.Add(item.FullPath);
                    }

                    if (string.Equals(item.ExtKind, "hlsl_include", StringComparison.Ordinal)) {
                        var incErrors = new List<string>(4);
                        var incMsgs = new List<FxShaderCompileMessage>(4);
                        FxCustomShaderGenerator.ValidateIncludeSource(item.Content, item.AssetRelPath, incErrors, incMsgs);
                        if (incErrors.Count > 0) {
                            summary.AllSuccess = false;
                            for (int e = 0; e < incErrors.Count; e++) {
                                summary.RawErrors.Add(incErrors[e]);
                            }

                            AppendShaderMessagesToErrorsWithFix(
                                incMsgs,
                                incErrors,
                                item.AssetRelPath,
                                "FX_HLSL_INCLUDE_INVALID",
                                "Fix the HLSL include directive/syntax error and re-apply.",
                                summary.ErrorsWithFix);
                        }
                    }
                }

                foreach (KeyValuePair<string, string> kv in summary.AffectedFolders) {
                    string folderClass = kv.Key;
                    string folderAsset = kv.Value;

                    FxSvgSyncResult svgRes = FxSvgCodeGenerator.SyncFolderSvgs(
                        folderClass,
                        folderAsset,
                        importIfChanged: false);
                    summary.SyncedSvgCount += svgRes.ParsedSvgCount;
                    if (svgRes.GeneratedFileUpdated) {
                        summary.GeneratedSvgUpdated = true;
                    }

                    if (!svgRes.Success) {
                        summary.AllSuccess = false;
                        for (int e = 0; e < svgRes.Errors.Count; e++) {
                            summary.RawErrors.Add(svgRes.Errors[e]);
                            summary.ErrorsWithFix.Add(MakeErrorWithFix(
                                "FX_SVG_INVALID",
                                svgRes.Errors[e],
                                "Fix the SVG markup inside the FX folder and re-apply.",
                                file: folderAsset));
                        }
                    }

                    List<FxCustomShaderCompileResult> folderShaders = FxCustomShaderGenerator.SyncFolderSnippets(
                        folderClass,
                        folderAsset,
                        updateCatalog: false);
                    summary.CompiledShaderCount += folderShaders.Count;
                    for (int s = 0; s < folderShaders.Count; s++) {
                        FxCustomShaderCompileResult sr = folderShaders[s];
                        if (!sr.Success) {
                            summary.AllSuccess = false;
                            for (int e = 0; e < sr.Errors.Count; e++) {
                                summary.RawErrors.Add(sr.Errors[e]);
                            }

                            AppendShaderMessagesToErrorsWithFix(
                                sr.ShaderMessages,
                                sr.Errors,
                                sr.SnippetAssetPath ?? string.Empty,
                                "FX_SHADER_COMPILE_FAILED",
                                "Fix the HLSL shader error at the reported line and re-apply.",
                                summary.ErrorsWithFix);
                        }

                        for (int w = 0; w < sr.Warnings.Count; w++) {
                            summary.RawWarnings.Add(sr.Warnings[w]);
                            summary.Warnings.Add(sr.Warnings[w]);
                        }

                        summary.ShaderResultsOut.Add(BuildShaderCompileResponseDictionary(
                            sr,
                            !string.IsNullOrEmpty(sr.SnippetAssetPath) ? Path.GetFullPath(sr.SnippetAssetPath) : string.Empty,
                            sr.SnippetAssetPath ?? string.Empty,
                            written: true));
                    }
                }

                if (summary.AffectedFolders.Count > 0) {
                    FxCustomShaderGenerator.RebuildCatalogAsset(out summary.CatalogUpdated);
                }

                var staticReport = new FxAuditReport { Passed = true };
                foreach (KeyValuePair<string, string> kv in summary.AffectedFolders) {
                    string fullFolder = Path.GetFullPath(kv.Value);
                    if (!Directory.Exists(fullFolder)) {
                        continue;
                    }

                    string[] csFiles = Directory.GetFiles(fullFolder, "*.cs", SearchOption.AllDirectories);
                    Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);
                    var auditGroup = new List<string>(csFiles.Length);
                    for (int c = 0; c < csFiles.Length; c++) {
                        string norm = csFiles[c].Replace('\\', '/');
                        if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                            continue;
                        }

                        auditGroup.Add(csFiles[c]);
                    }

                    if (auditGroup.Count > 0) {
                        IsoFxStaticAuditor.AuditFiles(auditGroup, staticReport);
                    }
                }

                for (int i = 0; i < summary.TouchedCsFullPaths.Count; i++) {
                    IsoFxStaticAuditor.AuditFile(summary.TouchedCsFullPaths[i], staticReport);
                }

                summary.StaticAuditPassed = staticReport.Passed;
                if (!staticReport.Passed) {
                    summary.AllSuccess = false;
                }

                for (int i = 0; i < staticReport.Issues.Count; i++) {
                    FxAuditIssue issue = staticReport.Issues[i];
                    summary.StaticIssuesOut.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "severity", issue.Severity.ToString() },
                        { "code", issue.Code ?? string.Empty },
                        { "line", issue.Line },
                        { "filePath", issue.FilePath ?? string.Empty },
                        { "message", issue.Message ?? string.Empty },
                        { "fixHint", issue.FixHint ?? string.Empty }
                    });
                }

                summary.ErrorsWithFix.AddRange(MapAuditReportErrorsWithFix(staticReport));
                AppendAuditReportWarnings(staticReport, summary.Warnings);
            }

            return summary;
        }

        internal static string ExecuteWriteFxAssetsBatchJson(
            Dictionary<string, object> args,
            bool defaultRefreshAssets,
            out int statusCode) {
            var warnings = new List<string>(2);
            if (!ValidateBatchWritesInMemory(
                    args,
                    warnings,
                    out string defaultFxClass,
                    out _,
                    out List<PlannedBatchFileWrite> planned,
                    out List<object> validationErrors,
                    out int errStatusCode)) {
                statusCode = errStatusCode;
                return BuildAciEnvelopeJson(
                    ok: false,
                    status: "validation_failed",
                    summary: $"Atomic batch rejected before writing any files ({validationErrors.Count} validation error(s)). 0 bytes written.",
                    data: new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "writtenCount", 0 },
                        { "files", new List<object>(0) }
                    },
                    errorsWithFix: validationErrors,
                    warnings: warnings,
                    topLevelExtras: new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "writtenCount", 0 },
                        { "error", "Batch validation failed atomically; no files were written." }
                    });
            }

            bool refreshAssets = GetBool(args, "refreshAssets", defaultRefreshAssets);
            BatchExecutionSummary batch = WriteSyncAndStaticAuditBatch(planned, warnings);

            if (refreshAssets) {
                AssetDatabase.Refresh(ImportAssetOptions.Default);
                IsoFxCompileStateTracker.RecordAssetRefreshCompleted();
            }

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxClassName", defaultFxClass ?? string.Empty },
                { "writtenCount", planned.Count },
                { "files", batch.WrittenFilesOut },
                { "syncedSvgs", batch.SyncedSvgCount },
                { "compiledShaders", batch.CompiledShaderCount },
                { "catalogUpdated", batch.CatalogUpdated },
                { "staticAuditPassed", batch.StaticAuditPassed },
                { "staticIssues", batch.StaticIssuesOut },
                { "shaders", batch.ShaderResultsOut },
                { "errors", batch.RawErrors },
                { "refreshTriggered", refreshAssets },
                { "isCompiling", EditorApplication.isCompiling || IsoFxCompileStateTracker.IsCompiling }
            };

            string status = batch.AllSuccess
                ? "completed"
                : (!batch.StaticAuditPassed ? "static_audit_failed" : "shader_compile_failed");

            var nextSteps = new List<object>();
            if (batch.AllSuccess && !string.IsNullOrWhiteSpace(defaultFxClass)) {
                nextSteps.Add(MakeNextStep(
                    "compile_and_audit",
                    "Run full compile and strict simulation audit.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", defaultFxClass },
                        { "auditProfile", "Strict" }
                    }));
            }

            statusCode = 200;
            return BuildAciEnvelopeJson(
                ok: batch.AllSuccess,
                status: status,
                summary: batch.AllSuccess
                    ? $"Wrote {planned.Count} file(s), compiled {batch.CompiledShaderCount} shader(s), static audit passed."
                    : $"Wrote {planned.Count} file(s) with status '{status}' ({batch.ErrorsWithFix.Count} error(s)).",
                data: payload,
                errorsWithFix: batch.ErrorsWithFix,
                warnings: batch.Warnings,
                nextSteps: nextSteps,
                topLevelExtras: payload);
        }

        internal static string ExecuteApplyAndVerifyJson(Dictionary<string, object> args, out int statusCode) {
            var warnings = new List<string>(4);
            FxAuditProfile auditProfile = ParseAuditProfile(args, warnings, FxAuditProfile.Strict);
            bool captureContactSheet = GetBool(args, "captureContactSheet", true);
            uint seed = GetUInt(args, "seed", 1234u);
            string requestedFxId = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);

            if (!ValidateBatchWritesInMemory(
                    args,
                    warnings,
                    out string defaultFxClass,
                    out _,
                    out List<PlannedBatchFileWrite> planned,
                    out List<object> validationErrors,
                    out int errStatusCode)) {
                statusCode = errStatusCode;
                return BuildAciEnvelopeJson(
                    ok: false,
                    status: "validation_failed",
                    summary: $"apply_and_verify aborted atomically before writing ({validationErrors.Count} validation error(s)). 0 bytes written.",
                    data: new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "writtenCount", 0 },
                        { "auditProfile", auditProfile.ToString() }
                    },
                    errorsWithFix: validationErrors,
                    warnings: warnings,
                    topLevelExtras: new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "writtenCount", 0 },
                        { "auditProfile", auditProfile.ToString() },
                        { "error", "Atomic validation failed; no files were written." }
                    });
            }

            BatchExecutionSummary batch = WriteSyncAndStaticAuditBatch(planned, warnings);
            bool needsDomainReload = batch.TouchedCSharp || batch.GeneratedSvgUpdated;

            string verifyFxId = requestedFxId;
            if (string.IsNullOrWhiteSpace(verifyFxId)) {
                if (!string.IsNullOrWhiteSpace(defaultFxClass)) {
                    IFxDefinition d = FxAuditorRunner.FindDefinitionById(defaultFxClass);
                    verifyFxId = d != null ? d.Meta.Id : defaultFxClass;
                } else if (batch.AffectedFolders.Count == 1) {
                    foreach (string folderClass in batch.AffectedFolders.Keys) {
                        IFxDefinition d = FxAuditorRunner.FindDefinitionById(folderClass);
                        verifyFxId = d != null ? d.Meta.Id : folderClass;
                    }
                }
            }

            var basePayload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", verifyFxId ?? string.Empty },
                { "className", defaultFxClass ?? string.Empty },
                { "writtenCount", planned.Count },
                { "files", batch.WrittenFilesOut },
                { "syncedSvgs", batch.SyncedSvgCount },
                { "compiledShaders", batch.CompiledShaderCount },
                { "catalogUpdated", batch.CatalogUpdated },
                { "staticAuditPassed", batch.StaticAuditPassed },
                { "staticIssues", batch.StaticIssuesOut },
                { "shaders", batch.ShaderResultsOut },
                { "needsDomainReload", needsDomainReload },
                { "auditProfile", auditProfile.ToString() },
                { "captureContactSheet", captureContactSheet }
            };

            if (!batch.AllSuccess) {
                string failStatus = !batch.StaticAuditPassed ? "static_audit_failed" : "shader_compile_failed";
                statusCode = 200;
                return BuildAciEnvelopeJson(
                    ok: false,
                    status: failStatus,
                    summary: $"apply_and_verify stopped at '{failStatus}' ({batch.ErrorsWithFix.Count} error(s)).",
                    data: basePayload,
                    errorsWithFix: batch.ErrorsWithFix,
                    warnings: batch.Warnings,
                    nextSteps: new List<object> {
                        MakeNextStep(
                            "apply_and_verify",
                            "Fix the reported shader/static errors and re-run apply_and_verify.",
                            new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "fxId", verifyFxId ?? string.Empty },
                                { "auditProfile", auditProfile.ToString() }
                            })
                    },
                    topLevelExtras: basePayload);
            }

            if (needsDomainReload) {
                if (string.IsNullOrWhiteSpace(verifyFxId)) {
                    AssetDatabase.Refresh(ImportAssetOptions.Default);
                    IsoFxCompileStateTracker.RecordAssetRefreshCompleted();
                    batch.Warnings.Add("No fxId/className could be resolved; triggered AssetDatabase.Refresh without queuing a simulation audit job.");
                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: true,
                        status: "completed",
                        summary: $"Wrote {planned.Count} file(s) and triggered asset refresh; pass fxId to run simulation audit.",
                        data: basePayload,
                        warnings: batch.Warnings,
                        nextSteps: new List<object> {
                            MakeNextStep("list_fx_assets", "Identify the fxId to run compile_and_audit.", new Dictionary<string, object>(StringComparer.Ordinal))
                        },
                        topLevelExtras: basePayload);
                }

                string jobId = Guid.NewGuid().ToString("N");
                IsoFxCompileStateTracker.QueueAsyncAuditJob(
                    jobId,
                    verifyFxId,
                    seed,
                    refreshAssets: true,
                    includeMilestoneStrip: captureContactSheet,
                    autoCaptureIsolatedTracks: false);

                basePayload["jobId"] = jobId;
                basePayload["pollEndpoint"] = "POST /rpc/get_job_status";
                statusCode = 202;
                return BuildAciEnvelopeJson(
                    ok: true,
                    status: "queued",
                    summary: $"Applied {planned.Count} file(s) (shader+static passed); queued C# compile & verify job '{jobId}' for '{verifyFxId}'.",
                    data: basePayload,
                    warnings: batch.Warnings,
                    nextSteps: new List<object> {
                        MakeNextStep(
                            "get_job_status",
                            "Poll compile, simulation audit, and optional contact sheet result.",
                            new Dictionary<string, object>(StringComparer.Ordinal) { { "jobId", jobId } })
                    },
                    topLevelExtras: basePayload);
            }

            // HLSL/SVG-only path: no C# domain reload needed; verify immediately with selected auditProfile!
            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                for (int i = 0; i < planned.Count; i++) {
                    AssetDatabase.ImportAsset(
                        planned[i].AssetRelPath,
                        ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
            }

            IFxDefinition compiledDef = !string.IsNullOrWhiteSpace(verifyFxId)
                ? FxAuditorRunner.FindDefinitionById(verifyFxId)
                : null;

            if (compiledDef == null && !string.IsNullOrWhiteSpace(defaultFxClass)) {
                compiledDef = FxAuditorRunner.FindDefinitionById(defaultFxClass);
            }

            if (compiledDef == null || IsoFxCompileStateTracker.LastCompileFailed) {
                if (IsoFxCompileStateTracker.LastCompileFailed) {
                    List<string> ce = IsoFxCompileStateTracker.GetLastCompileErrors();
                    var ceErrors = new List<object>(ce.Count);
                    for (int i = 0; i < ce.Count; i++) {
                        ceErrors.Add(MakeErrorWithFix(
                            "FX_COMPILE_FAILED",
                            ce[i],
                            "Fix the existing C# compiler errors before simulation audit can run."));
                    }

                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: false,
                        status: "compile_failed",
                        summary: "Shaders compiled cleanly, but Unity still has unresolved C# compiler errors.",
                        data: basePayload,
                        errorsWithFix: ceErrors,
                        warnings: batch.Warnings,
                        topLevelExtras: basePayload);
                }

                batch.Warnings.Add($"No compiled IFxDefinition matched '{verifyFxId}'; skipped immediate simulation audit.");
                statusCode = 200;
                return BuildAciEnvelopeJson(
                    ok: true,
                    status: "completed",
                    summary: $"Applied {planned.Count} shader/asset file(s) without domain reload (no compiled FX matched '{verifyFxId}').",
                    data: basePayload,
                    warnings: batch.Warnings,
                    nextSteps: new List<object> {
                        MakeNextStep(
                            "compile_and_audit",
                            "Compile and audit once the matching C# definition exists.",
                            new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "fxId", verifyFxId ?? "<fx_id>" },
                                { "auditProfile", auditProfile.ToString() }
                            })
                    },
                    topLevelExtras: basePayload);
            }

            FxAuditReport rawSimReport = BuildFullStatusReport(compiledDef, seed, auditProfile);
            FxAuditReport outputReport = FxAuditPreferences.FilterReportForOutput(rawSimReport, auditProfile);
            List<object> simErrorsWithFix = MapAuditReportErrorsWithFix(outputReport);
            AppendAuditReportWarnings(outputReport, batch.Warnings);

            basePayload["fxId"] = compiledDef.Meta.Id;
            basePayload["passed"] = outputReport.Passed;
            basePayload["simAuditPassed"] = outputReport.Passed;
            basePayload["report"] = FxJson.ToAuditReportDictionary(outputReport);
            basePayload["fxStatus"] = FxJson.SerializeStatusSnapshot(outputReport.FxStatus);

            if (captureContactSheet && outputReport.Passed) {
                try {
                    CaptureOutput sheet = IsoFxOffscreenRenderer.ExportContactSheet(new ExportContactSheetRequest {
                        FxId = compiledDef.Meta.Id,
                        Seed = seed,
                        AutoFrameBounds = true,
                        AuditProfile = auditProfile
                    });
                    if (sheet != null) {
                        basePayload["contactSheet"] = sheet.ToJsonDictionary();
                        if (!string.IsNullOrEmpty(sheet.FilePath)) {
                            basePayload["outputPath"] = sheet.FilePath;
                        }
                    }
                } catch (Exception ex) {
                    batch.Warnings.Add($"Contact sheet capture failed: {ex.Message}");
                }
            }

            var verifyNextSteps = new List<object>();
            if (outputReport.Passed) {
                verifyNextSteps.Add(MakeNextStep(
                    "render",
                    "Inspect additional angles, isolated tracks, or video.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", compiledDef.Meta.Id },
                        { "mode", "all" },
                        { "autoFrameBounds", true },
                        { "auditProfile", auditProfile.ToString() }
                    }));
                verifyNextSteps.Add(MakeNextStep(
                    "bake_prefab",
                    "Bake the verified FX into a production prefab.",
                    new Dictionary<string, object>(StringComparer.Ordinal) { { "fxId", compiledDef.Meta.Id } }));
            } else {
                verifyNextSteps.Add(MakeNextStep(
                    "apply_and_verify",
                    "Fix the errorsWithFix from the strict audit and re-apply.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", compiledDef.Meta.Id },
                        { "auditProfile", auditProfile.ToString() }
                    }));
            }

            statusCode = 200;
            return BuildAciEnvelopeJson(
                ok: outputReport.Passed,
                status: outputReport.Passed ? "completed" : "audit_failed",
                summary: outputReport.Passed
                    ? $"Applied {planned.Count} shader/asset file(s) without C# reload; strict audit passed for '{compiledDef.Meta.Id}'."
                    : $"Applied {planned.Count} shader/asset file(s), but audit failed with {simErrorsWithFix.Count} error(s).",
                data: basePayload,
                errorsWithFix: simErrorsWithFix,
                warnings: batch.Warnings,
                nextSteps: verifyNextSteps,
                topLevelExtras: basePayload);
        }

        internal static string ExecuteDeleteFxAssetJson(
            Dictionary<string, object> args,
            bool defaultRefreshAssets,
            out int statusCode) {
            if (!TryResolveTargetPathInsideDefinitions(
                    args,
                    out string fullTargetPath,
                    out string assetRelPath,
                    out int errCode,
                    out string errMsg)) {
                statusCode = errCode;
                return BuildErrorEnvelopeJson(
                    status: errCode == 403 ? "access_denied" : "validation_failed",
                    summary: errMsg,
                    code: errCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                    message: errMsg,
                    fix: "Specify a valid authored asset path inside Assets/External/FxStudio/Definitions/.");
            }

            string extKind = ClassifyAllowedDefinitionExtension(assetRelPath);
            if (string.IsNullOrEmpty(extKind)) {
                statusCode = 403;
                string msg = $"Deleting '{assetRelPath}' is forbidden. Only authored .cs, .svg, .hlsl include helpers, {FxCustomShaderGenerator.SnippetExtension}, and {FxCustomShaderGenerator.BundleExtension} inside Assets/External/FxStudio/Definitions/ may be deleted.";
                return BuildErrorEnvelopeJson("access_denied", msg, "FX_EXTENSION_FORBIDDEN", msg, "Delete only authored FX source files outside Generated/.");
            }

            if (!File.Exists(fullTargetPath)) {
                statusCode = 404;
                string msg = $"Asset not found at '{assetRelPath}'.";
                return BuildErrorEnvelopeJson("not_found", msg, "FX_ASSET_NOT_FOUND", msg, "Call list_fx_assets to confirm the target asset exists.");
            }

            bool refreshAssets = GetBool(args, "refreshAssets", defaultRefreshAssets);
            bool inSubfolder = FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(
                assetRelPath,
                out string fxClassName,
                out string fxFolderAssetPath);

            bool orphanShadersCleaned = false;
            bool generatedSvgUpdated = false;
            bool folderRemoved = false;
            bool catalogUpdated = false;

            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                if (!AssetDatabase.DeleteAsset(assetRelPath)) {
                    File.Delete(fullTargetPath);
                    string metaPath = fullTargetPath + ".meta";
                    if (File.Exists(metaPath)) {
                        File.Delete(metaPath);
                    }
                }

                FxCustomShaderGenerator.InvalidateSnippetMetadataCache();

                if (inSubfolder) {
                    if (string.Equals(extKind, "hlsl", StringComparison.Ordinal) ||
                        string.Equals(extKind, "hlsl_include", StringComparison.Ordinal)) {
                        FxCustomShaderGenerator.SyncFolderSnippets(fxClassName, fxFolderAssetPath, updateCatalog: false);
                        orphanShadersCleaned = true;
                    }

                    if (string.Equals(extKind, "svg", StringComparison.Ordinal)) {
                        FxSvgSyncResult svgRes = FxSvgCodeGenerator.SyncFolderSvgs(
                            fxClassName,
                            fxFolderAssetPath,
                            importIfChanged: refreshAssets);
                        generatedSvgUpdated = svgRes.GeneratedFileUpdated;
                    }

                    string fullFolder = Path.GetFullPath(fxFolderAssetPath);
                    if (Directory.Exists(fullFolder) && !FolderHasAuthoredSourceFiles(fullFolder)) {
                        if (!AssetDatabase.DeleteAsset(fxFolderAssetPath) && Directory.Exists(fullFolder)) {
                            Directory.Delete(fullFolder, recursive: true);
                            string folderMeta = fullFolder + ".meta";
                            if (File.Exists(folderMeta)) {
                                File.Delete(folderMeta);
                            }
                        }

                        folderRemoved = true;
                        orphanShadersCleaned = true;
                    }

                    FxCustomShaderGenerator.RebuildCatalogAsset(out catalogUpdated);
                }

                FxAuditorRunner.ClearSourceFileCache();
                FxTrackSourceLocator.ClearCache();

                if (refreshAssets) {
                    AssetDatabase.Refresh(ImportAssetOptions.Default);
                    IsoFxCompileStateTracker.RecordAssetRefreshCompleted();
                }

                var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "deletedAssetPath", assetRelPath },
                    { "deletedFilePath", fullTargetPath },
                    { "deletedAssetType", extKind },
                    { "fxClassName", fxClassName ?? string.Empty },
                    { "orphanShadersCleaned", orphanShadersCleaned },
                    { "generatedSvgBundleUpdated", generatedSvgUpdated },
                    { "folderRemoved", folderRemoved },
                    { "catalogUpdated", catalogUpdated },
                    { "refreshTriggered", refreshAssets },
                    { "isCompiling", EditorApplication.isCompiling || IsoFxCompileStateTracker.IsCompiling }
                };

                statusCode = 200;
                return BuildAciEnvelopeJson(
                    ok: true,
                    status: "completed",
                    summary: $"Deleted '{assetRelPath}'{(folderRemoved ? " and removed empty FX folder" : string.Empty)}.",
                    data: payload,
                    topLevelExtras: payload);
            }
        }

        private static bool FolderHasAuthoredSourceFiles(string fullFolder) {
            if (!Directory.Exists(fullFolder)) {
                return false;
            }

            string[] allFiles = Directory.GetFiles(fullFolder, "*", SearchOption.AllDirectories);
            for (int i = 0; i < allFiles.Length; i++) {
                string norm = allFiles[i].Replace('\\', '/');
                if (norm.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                    norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string extKind = ClassifyAllowedDefinitionExtension(ToProjectAssetPath(norm));
                if (!string.IsNullOrEmpty(extKind)) {
                    return true;
                }
            }

            return false;
        }

        internal static string ExecuteSyncCustomAssetsJson(Dictionary<string, object> args, out int statusCode) {
            var warnings = new List<string>(2);
            string rawLookup = GetString(args, "fxClassName", string.Empty);
            if (string.IsNullOrWhiteSpace(rawLookup)) {
                rawLookup = GetString(args, "className", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(rawLookup)) {
                rawLookup = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            }

            string defsRootFull = GetNormalizedDefinitionsRootFull();

            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                if (!string.IsNullOrWhiteSpace(rawLookup) && !string.Equals(rawLookup.Trim(), "*", StringComparison.Ordinal)) {
                    string folderName = ResolveFxFolderOrClassName(rawLookup);
                    if (!IsSafeSinglePathSegment(folderName)) {
                        statusCode = 403;
                        string msg = $"Access denied: invalid fxClassName '{rawLookup}'.";
                        return BuildErrorEnvelopeJson("access_denied", msg, "FX_PATH_FORBIDDEN", msg, "Provide a valid single-segment FX class name or Meta.Id.", warnings: warnings);
                    }

                    string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{folderName}";
                    string fullFolder = Path.Combine(defsRootFull, folderName);
                    if (!Directory.Exists(fullFolder)) {
                        statusCode = 404;
                        string msg = $"Custom FX folder '{folderAssetPath}' does not exist.";
                        return BuildErrorEnvelopeJson("not_found", msg, "FX_FOLDER_NOT_FOUND", msg, "Call list_fx_assets to confirm existing FX folders.", warnings: warnings);
                    }

                    var report = new FxCustomAssetSyncReport { Success = true };
                    FxCustomAssetSyncService.SyncDefinitionFolder(
                        folderName,
                        folderAssetPath,
                        report,
                        updateCatalog: true,
                        importChanges: true);

                    FxCustomAssetsStatus folderStatus = FxCustomAssetAuditBridge.AuditDefinitionFolder(
                        folderName,
                        folderAssetPath,
                        report: null,
                        includeStaticSourceValidation: false);

                    statusCode = 200;
                    return BuildSyncReportJson(
                        report,
                        new List<(string FolderName, FxCustomAssetsStatus Assets)> { (folderName, folderStatus) },
                        warnings);
                }

                FxCustomAssetSyncReport allReport = FxCustomAssetSyncService.SyncAllDefinitions(importChanges: true);
                var folderMatrices = new List<(string FolderName, FxCustomAssetsStatus Assets)>();

                if (Directory.Exists(defsRootFull)) {
                    string[] subDirs = Directory.GetDirectories(defsRootFull, "*", SearchOption.TopDirectoryOnly);
                    Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < subDirs.Length; i++) {
                        string folderName = Path.GetFileName(subDirs[i]);
                        if (string.IsNullOrWhiteSpace(folderName) ||
                            string.Equals(folderName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                            continue;
                        }

                        string folderAssetPath = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{folderName}";
                        FxCustomAssetsStatus folderStatus = FxCustomAssetAuditBridge.AuditDefinitionFolder(
                            folderName,
                            folderAssetPath,
                            report: null,
                            includeStaticSourceValidation: false);
                        folderMatrices.Add((folderName, folderStatus));
                    }
                }

                statusCode = 200;
                return BuildSyncReportJson(allReport, folderMatrices, warnings);
            }
        }

        private static string BuildSyncReportJson(
            FxCustomAssetSyncReport report,
            List<(string FolderName, FxCustomAssetsStatus Assets)> folderMatrices,
            List<string> extraWarnings = null) {
            var errors = new List<object>(report.Errors.Count);
            var errorsWithFix = new List<object>(report.Errors.Count);
            for (int i = 0; i < report.Errors.Count; i++) {
                errors.Add(report.Errors[i]);
                errorsWithFix.Add(MakeErrorWithFix(
                    "FX_CUSTOM_ASSET_SYNC_FAILED",
                    report.Errors[i],
                    "Fix the reported shader/include/SVG error and re-run sync_custom_assets or apply_and_verify."));
            }

            var combinedWarnings = new List<string>(report.Warnings.Count + (extraWarnings != null ? extraWarnings.Count : 0));
            if (extraWarnings != null) {
                combinedWarnings.AddRange(extraWarnings);
            }

            for (int i = 0; i < report.Warnings.Count; i++) {
                combinedWarnings.Add(report.Warnings[i]);
            }

            var foldersOut = new List<object>(folderMatrices.Count);
            for (int i = 0; i < folderMatrices.Count; i++) {
                (string folderName, FxCustomAssetsStatus assets) = folderMatrices[i];

                var shaders = new List<object>(assets.Shaders.Count);
                for (int s = 0; s < assets.Shaders.Count; s++) {
                    FxCustomShaderStatus sh = assets.Shaders[s];
                    shaders.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "customShaderId", sh.CustomShaderId ?? string.Empty },
                        { "shaderName", sh.ShaderName ?? string.Empty },
                        { "snippetPath", sh.SnippetPath ?? string.Empty },
                        { "generatedShaderPath", sh.GeneratedShaderPath ?? string.Empty },
                        { "compiledOk", sh.CompiledOk },
                        { "isStale", sh.IsStale },
                        { "inCatalog", sh.InCatalog },
                        { "errors", ToObjectList(sh.Errors) },
                        { "warnings", ToObjectList(sh.Warnings) }
                    });
                }

                var includes = new List<object>(assets.Includes.Count);
                for (int k = 0; k < assets.Includes.Count; k++) {
                    FxCustomIncludeStatus inc = assets.Includes[k];
                    includes.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "assetPath", inc.AssetPath ?? string.Empty },
                        { "valid", inc.Valid },
                        { "errors", ToObjectList(inc.Errors) }
                    });
                }

                var svgs = new List<object>(assets.Svgs.Count);
                for (int k = 0; k < assets.Svgs.Count; k++) {
                    FxCustomSvgStatus svg = assets.Svgs[k];
                    svgs.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "relativePath", svg.RelativePath ?? string.Empty },
                        { "assetPath", svg.AssetPath ?? string.Empty },
                        { "generatedCsPath", svg.GeneratedCsPath ?? string.Empty },
                        { "embeddedInGeneratedCs", svg.EmbeddedInGeneratedCs },
                        { "isStale", svg.IsStale },
                        { "valid", svg.Valid },
                        { "errors", ToObjectList(svg.Errors) }
                    });
                }

                foldersOut.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "fxClassName", folderName },
                    { "folderPath", $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{folderName}" },
                    { "shaders", shaders },
                    { "includes", includes },
                    { "svgs", svgs }
                });
            }

            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "syncedFolders", report.SyncedFolders },
                { "syncedSvgs", report.SyncedSvgs },
                { "compiledShaders", report.CompiledShaders },
                { "errors", errors },
                { "folders", foldersOut },
                { "isCompiling", EditorApplication.isCompiling || IsoFxCompileStateTracker.IsCompiling }
            };

            return BuildAciEnvelopeJson(
                ok: report.Success,
                status: report.Success ? "completed" : "shader_compile_failed",
                summary: report.Success
                    ? $"Synced {report.SyncedFolders} folder(s): {report.SyncedSvgs} SVG(s), {report.CompiledShaders} shader(s)."
                    : $"Custom asset sync completed with {errorsWithFix.Count} error(s).",
                data: payload,
                errorsWithFix: errorsWithFix,
                warnings: combinedWarnings,
                topLevelExtras: payload);
        }

        private static List<object> ToObjectList(IReadOnlyList<string> items) {
            var list = new List<object>(items != null ? items.Count : 0);
            if (items != null) {
                for (int i = 0; i < items.Count; i++) {
                    list.Add(items[i] ?? string.Empty);
                }
            }

            return list;
        }

        private static string ToProjectAssetPath(string path) {
            if (string.IsNullOrEmpty(path)) {
                return string.Empty;
            }

            string norm = path.Replace('\\', '/');
            if (norm.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) {
                return norm;
            }

            try {
                string dataPath = Path.GetFullPath(Path.Combine(IsoFxCompileStateTracker.CachedProjectRoot, "Assets")).TrimEnd('/', '\\');
                string canonical = Path.GetFullPath(path);
                if (canonical.StartsWith(dataPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, dataPath, StringComparison.OrdinalIgnoreCase)) {
                    return ("Assets" + canonical.Substring(dataPath.Length)).Replace('\\', '/');
                }
            } catch (Exception ex) {
                UnityEngine.Debug.LogWarning($"[IsoFx.MCP] Could not map path '{path}' to Assets/: {ex.Message}");
            }

            return norm;
        }
    }
}
