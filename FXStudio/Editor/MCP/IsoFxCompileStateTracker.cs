using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Shaders;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    [InitializeOnLoad]
    public static class IsoFxCompileStateTracker {
        private const string PendingJobSessionKey = "IsoFx_Mcp_PendingAuditJobJson";
        private const string LastCompileFailedSessionKey = "IsoFx_Mcp_LastCompileFailed";
        private const string LastCompileErrorsSessionKey = "IsoFx_Mcp_LastCompileErrorsJson";
        private const string LastCompileStartTicksSessionKey = "IsoFx_Mcp_LastCompileStartTicks";
        private const string LastCompletedJobIdSessionKey = "IsoFx_Mcp_LastCompletedJobId";
        private const int MaxCachedJobFiles = 50;
        private const double AwaitingReloadSafetyTimeoutSeconds = 20.0;
        private const int BackgroundPumpIntervalMs = 20;
        private static readonly int[] AtomicReplaceBackoffMs = { 8, 16, 24, 32, 48, 64 };
        private static readonly string[] StaleTempFilePatterns = { "*.tmp_*", "*~RF*.TMP" };

        private static readonly object SnapshotLock = new object();
        private static readonly object PendingJobFileLock = new object();
        private static readonly object CompileStatusFileLock = new object();
        private static readonly List<string> CurrentCompileErrors = new List<string>(16);
        private static readonly Action s_signalEditorTick = ResolveSignalTickDelegate();
        private static readonly SynchronizationContext s_mainSyncContext;
        private static readonly SendOrPostCallback s_wakeMainThreadCallback = _ => {
            Interlocked.Exchange(ref s_wakePostPending, 0);
            if (s_reloadShuttingDown) {
                return;
            }

            PumpEditorLoopOnce();
        };

        internal static event Action<string> OnCompileStateChanged;

        private static readonly string s_cachedProjectRoot;
        private static readonly string s_cachedStateDir;
        private static readonly string s_cachedJobsDir;
        private static readonly string s_cachedRendersDir;
        private static readonly string s_cachedFxStudioDir;
        private static readonly string s_pendingJobFilePath;

        private static volatile bool s_isCompiling;
        private static volatile bool s_awaitingAssemblyReload;
        private static volatile bool s_lastCompileFailed;
        private static volatile bool s_editorReadyAfterReload;
        private static volatile bool s_hasPendingAuditJob;
        private static volatile int s_compilationGeneration;
        private static volatile bool s_reloadShuttingDown;
        private static bool s_compilationHadAssemblies;
        private static long s_awaitingReloadSinceTicks;
        private static long s_lastCompileStartTicks;
        private static long s_lastRefreshUtcTicks;
        private static volatile string s_lastCompletedJobId = string.Empty;
        private static string[] s_lastCompileErrorsSnapshot = Array.Empty<string>();
        private static bool s_pendingResumeRegistered;
        private static bool s_asyncDelayScheduled;
        private static int s_wakePostPending;
        private static Timer s_reloadWakeTimer;

        public static string CachedProjectRoot => s_cachedProjectRoot;
        public static string CachedStateDir => s_cachedStateDir;
        public static string CachedJobsDir => s_cachedJobsDir;
        public static string CachedRendersDir => s_cachedRendersDir;

        public static bool IsCompiling => s_isCompiling || EditorApplication.isCompiling;
        public static bool IsCompilingThreadSafe => s_isCompiling;
        public static bool IsAwaitingAssemblyReload => IsAwaitingAssemblyReloadActive();
        public static bool IsEditorReadyAfterReload => s_editorReadyAfterReload;
        public static bool LastCompileFailed => s_lastCompileFailed;
        public static int CompilationGeneration => s_compilationGeneration;
        public static string LastCompletedJobId => s_lastCompletedJobId;
        public static bool HasPendingAuditJob => s_hasPendingAuditJob;

        static IsoFxCompileStateTracker() {
            s_mainSyncContext = SynchronizationContext.Current;
            s_cachedProjectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            s_cachedStateDir = Path.Combine(s_cachedProjectRoot, ".isofx");
            s_cachedJobsDir = Path.Combine(s_cachedStateDir, "jobs");
            s_cachedFxStudioDir = Path.Combine(s_cachedProjectRoot, "Assets", "External", "FxStudio");
            s_pendingJobFilePath = Path.Combine(s_cachedStateDir, "pending-audit-job.json");
            s_lastRefreshUtcTicks = DateTime.UtcNow.Ticks;
            string customRenderDir = Environment.GetEnvironmentVariable("ISOFX_RENDER_DIR");
            s_cachedRendersDir = !string.IsNullOrWhiteSpace(customRenderDir)
                ? Path.GetFullPath(customRenderDir)
                : Path.Combine(s_cachedStateDir, "renders");

            Directory.CreateDirectory(s_cachedStateDir);
            Directory.CreateDirectory(s_cachedJobsDir);
            Directory.CreateDirectory(s_cachedRendersDir);

            // AssetImportWorker and headless batchmode processes must not overwrite the live Editor's state files.
            if (Application.isBatchMode) {
                s_editorReadyAfterReload = true;
                return;
            }

            s_lastCompileStartTicks = ReadSessionLong(LastCompileStartTicksSessionKey, DateTime.UtcNow.Ticks);
            SessionState.SetString(LastCompileStartTicksSessionKey, s_lastCompileStartTicks.ToString(CultureInfo.InvariantCulture));
            s_lastCompletedJobId = SessionState.GetString(LastCompletedJobIdSessionKey, string.Empty);

            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompilationFinished;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            AssemblyReloadEvents.afterAssemblyReload += OnAfterAssemblyReload;
            EditorApplication.update += SyncCompileFlagOnMainThread;
            EditorApplication.quitting += StopWakeTimer;

            // Domain reload succeeded, so the loaded assemblies compiled cleanly.
            s_isCompiling = EditorApplication.isCompiling;
            s_awaitingAssemblyReload = false;
            s_lastCompileFailed = false;
            s_editorReadyAfterReload = false;
            s_reloadShuttingDown = false;
            lock (SnapshotLock) {
                s_lastCompileErrorsSnapshot = Array.Empty<string>();
            }

            SessionState.SetBool(LastCompileFailedSessionKey, false);
            SessionState.EraseString(LastCompileErrorsSessionKey);

            CleanupStaleTempFiles(0.0);

            s_hasPendingAuditJob = !string.IsNullOrEmpty(ReadPendingJobRaw());
            string pendingJobId = TryReadPendingJobField("jobId");
            WriteCompileStatusFile(s_isCompiling ? "compiling" : "ready", Array.Empty<string>(), pendingJobId);
            StartWakeTimer();
            PumpEditorLoopOnce();
            EditorApplication.delayCall += MarkEditorReadyAfterReload;
            SchedulePendingJobCompletion();
        }

        private static Action ResolveSignalTickDelegate() {
            try {
                MethodInfo mi = typeof(EditorApplication).GetMethod("SignalTick", BindingFlags.Static | BindingFlags.NonPublic);
                if (mi != null && mi.GetParameters().Length == 0) {
                    return (Action)Delegate.CreateDelegate(typeof(Action), mi);
                }
            } catch (Exception) {
                // Non-public SignalTick API unavailable on this Editor version; QueuePlayerLoopUpdate remains active.
            }

            return null;
        }

        internal static void PumpEditorLoopOnce() {
            EditorApplication.QueuePlayerLoopUpdate();
            s_signalEditorTick?.Invoke();
        }

        private static void StartWakeTimer() {
            if (Volatile.Read(ref s_reloadWakeTimer) != null || Application.isBatchMode || s_reloadShuttingDown) {
                return;
            }

            Interlocked.Exchange(ref s_wakePostPending, 0);
            var newTimer = new Timer(_ => {
                if (s_reloadShuttingDown) {
                    return;
                }

                if (s_editorReadyAfterReload && !s_hasPendingAuditJob && !s_isCompiling && !IsAwaitingAssemblyReloadActive()) {
                    return;
                }

                if (s_mainSyncContext != null && Interlocked.CompareExchange(ref s_wakePostPending, 1, 0) == 0) {
                    try {
                        s_mainSyncContext.Post(s_wakeMainThreadCallback, null);
                    } catch (Exception ex) when (ex is ObjectDisposedException || ex is InvalidOperationException) {
                        Interlocked.Exchange(ref s_wakePostPending, 0);
                    }
                }
            }, null, BackgroundPumpIntervalMs, BackgroundPumpIntervalMs);

            if (Interlocked.CompareExchange(ref s_reloadWakeTimer, newTimer, null) != null) {
                newTimer.Dispose();
            } else if (s_reloadShuttingDown) {
                Timer t = Interlocked.Exchange(ref s_reloadWakeTimer, null);
                t?.Dispose();
            }
        }

        private static void StopWakeTimer() {
            s_reloadShuttingDown = true;
            Timer t = Interlocked.Exchange(ref s_reloadWakeTimer, null);
            t?.Dispose();
        }

        private static void MarkEditorReadyAfterReload() {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) {
                PumpEditorLoopOnce();
                EditorApplication.delayCall += MarkEditorReadyAfterReload;
                return;
            }

            s_editorReadyAfterReload = true;
            PumpEditorLoopOnce();
        }

        public static string GetStateDirectory() {
            Directory.CreateDirectory(s_cachedStateDir);
            return s_cachedStateDir;
        }

        public static string GetJobsDirectory() {
            Directory.CreateDirectory(s_cachedJobsDir);
            return s_cachedJobsDir;
        }

        public static string GetJobFilePath(string jobId) {
            return Path.Combine(GetJobsDirectory(), SanitizeId(jobId) + ".json");
        }

        public static string ReadJobStatusJsonThreadSafe(string jobId, out int statusCode) {
            if (string.IsNullOrWhiteSpace(jobId)) {
                statusCode = 400;
                return FxJson.Stringify(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "success", false },
                    { "error", "Missing 'jobId' parameter." }
                });
            }

            string safeId = SanitizeId(jobId);
            string jobPath = Path.Combine(s_cachedJobsDir, safeId + ".json");
            if (File.Exists(jobPath)) {
                for (int attempt = 0; attempt < 2; attempt++) {
                    try {
                        statusCode = 200;
                        return File.ReadAllText(jobPath, Encoding.UTF8);
                    } catch (FileNotFoundException) {
                        break;
                    } catch (IOException) {
                        if (attempt == 0) {
                            Thread.Sleep(15);
                        }
                    } catch (UnauthorizedAccessException) {
                        if (attempt == 0) {
                            Thread.Sleep(15);
                        }
                    }
                }

                if (!File.Exists(jobPath)) {
                    statusCode = 404;
                    return FxJson.Stringify(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "success", false },
                        { "status", "not_found" },
                        { "jobId", jobId },
                        { "error", $"No job found for jobId '{jobId}'." }
                    });
                }

                statusCode = 200;
                return FxJson.Stringify(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "status", "pending" },
                    { "jobId", jobId },
                    { "message", "Job status file is temporarily busy." }
                });
            }

            statusCode = 404;
            return FxJson.Stringify(new Dictionary<string, object>(StringComparer.Ordinal) {
                { "success", false },
                { "status", "not_found" },
                { "jobId", jobId },
                { "error", $"No job found for jobId '{jobId}'." }
            });
        }

        public static void WriteJobStateFile(string jobId, string status, string fxId) {
            string safeJobId = SanitizeId(jobId);
            string payload = FxJson.Stringify(new Dictionary<string, object>(StringComparer.Ordinal) {
                { "status", status ?? "queued" },
                { "jobId", safeJobId },
                { "fxId", fxId ?? string.Empty },
                { "pollEndpoint", "POST /rpc/get_job_status" },
                { "updatedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) }
            }, pretty: true);
            AtomicWriteText(Path.Combine(s_cachedJobsDir, safeJobId + ".json"), payload);
        }

        public static List<string> GetLastCompileErrors() {
            lock (SnapshotLock) {
                return new List<string>(s_lastCompileErrorsSnapshot);
            }
        }

        public static void RecordAssetRefreshCompleted() {
            Interlocked.Exchange(ref s_lastRefreshUtcTicks, DateTime.UtcNow.Ticks);
        }

        public static bool HasModifiedFxStudioFilesSinceRefresh() {
            return HasModifiedFxStudioFilesSince(Interlocked.Read(ref s_lastRefreshUtcTicks));
        }

        public static bool HasModifiedFxStudioFilesSince(long utcTicks) {
            return HasModifiedFilesSince(utcTicks, "*.cs", "*.hlsl", "*.svg");
        }

        public static bool HasModifiedCsFilesSinceLastCompile() {
            return HasModifiedFilesSince(Interlocked.Read(ref s_lastCompileStartTicks), "*.cs");
        }

        private static bool HasModifiedFilesSince(long thresholdTicks, params string[] patterns) {
            if (!Directory.Exists(s_cachedFxStudioDir) || patterns == null || patterns.Length == 0) {
                return false;
            }

            for (int p = 0; p < patterns.Length; p++) {
                string[] files = Directory.GetFiles(s_cachedFxStudioDir, patterns[p], SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++) {
                    long writeTicks = File.GetLastWriteTimeUtc(files[i]).Ticks;
                    if (writeTicks > thresholdTicks) {
                        return true;
                    }
                }
            }

            return false;
        }

        public static void SetPendingAuditJob(
            string jobId,
            string fxId,
            uint seed,
            string sourceFilePath = "",
            bool includeMilestoneStrip = false,
            bool autoCaptureIsolatedTracks = false,
            bool needsRefresh = false,
            string compileStatus = "compiling") {
            string json = BuildPendingJobPayloadJson(
                jobId,
                fxId,
                seed,
                sourceFilePath,
                includeMilestoneStrip,
                autoCaptureIsolatedTracks,
                needsRefresh);
            AppendPendingAuditJobLocked(json, jobId);

            WriteCompileStatusFile(compileStatus, Array.Empty<string>(), jobId);
        }

        public static void QueueAsyncAuditJob(
            string jobId,
            string fxId,
            uint seed,
            bool refreshAssets,
            bool includeMilestoneStrip = false,
            bool autoCaptureIsolatedTracks = false) {
            WriteJobStateFile(jobId, "queued", fxId);
            SetPendingAuditJob(
                jobId,
                fxId,
                seed,
                includeMilestoneStrip: includeMilestoneStrip,
                autoCaptureIsolatedTracks: autoCaptureIsolatedTracks,
                needsRefresh: refreshAssets,
                compileStatus: "queued");

            if (!s_asyncDelayScheduled) {
                s_asyncDelayScheduled = true;
                EditorApplication.delayCall += SchedulePendingJobAfterDelay;
            }

            PumpEditorLoopOnce();
        }

        private static void SchedulePendingJobAfterDelay() {
            s_asyncDelayScheduled = false;
            SchedulePendingJobCompletion();
        }

        public static void EnqueuePendingAuditJobThreadSafe(
            string jobId,
            string fxId,
            uint seed,
            string sourceFilePath = "",
            bool includeMilestoneStrip = false,
            bool autoCaptureIsolatedTracks = false,
            bool needsRefresh = false,
            string jobStatus = "compiling") {
            WriteJobStateFile(jobId, jobStatus, fxId);
            string json = BuildPendingJobPayloadJson(
                jobId,
                fxId,
                seed,
                sourceFilePath,
                includeMilestoneStrip,
                autoCaptureIsolatedTracks,
                needsRefresh);
            AppendPendingAuditJobLocked(json, jobId);

            string status = s_isCompiling
                ? "compiling"
                : (IsAwaitingAssemblyReloadActive() ? "reloading" : (s_lastCompileFailed ? "compile_failed" : "ready"));
            WriteCompileStatusFile(status, s_lastCompileFailed ? GetLastCompileErrors() : Array.Empty<string>(), jobId, invokeEvent: false);
        }

        private static string BuildPendingJobPayloadJson(
            string jobId,
            string fxId,
            uint seed,
            string sourceFilePath,
            bool includeMilestoneStrip,
            bool autoCaptureIsolatedTracks,
            bool needsRefresh) {
            var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "jobId", jobId ?? string.Empty },
                { "fxId", fxId ?? string.Empty },
                { "seed", seed },
                { "sourceFilePath", sourceFilePath ?? string.Empty },
                { "includeMilestoneStrip", includeMilestoneStrip },
                { "autoCaptureIsolatedTracks", autoCaptureIsolatedTracks },
                { "needsRefresh", needsRefresh },
                { "requestedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) }
            };
            return FxJson.Stringify(payload, pretty: false);
        }

        private static void AppendPendingAuditJobLocked(string jobJson, string jobId) {
            lock (PendingJobFileLock) {
                List<object> jobs = ReadPendingJobsListNoLock();
                if (!string.IsNullOrEmpty(jobId)) {
                    for (int i = jobs.Count - 1; i >= 0; i--) {
                        if (jobs[i] is Dictionary<string, object> existing &&
                            existing.TryGetValue("jobId", out object idObj) &&
                            string.Equals(idObj?.ToString(), jobId, StringComparison.Ordinal)) {
                            jobs.RemoveAt(i);
                        }
                    }
                }

                Dictionary<string, object> parsed = FxJson.ParseObject(jobJson);
                if (parsed != null) {
                    jobs.Add(parsed);
                }

                WritePendingJobsListNoLock(jobs);
                s_hasPendingAuditJob = jobs.Count > 0;
            }
        }

        private static List<object> ReadPendingJobsListNoLock() {
            var list = new List<object>();
            if (!File.Exists(s_pendingJobFilePath)) {
                return list;
            }

            string raw;
            try {
                raw = File.ReadAllText(s_pendingJobFilePath, Encoding.UTF8);
            } catch (IOException) {
                return list;
            } catch (UnauthorizedAccessException) {
                return list;
            }

            if (string.IsNullOrWhiteSpace(raw)) {
                return list;
            }

            Dictionary<string, object> root = FxJson.ParseObject(raw);
            if (root == null) {
                return list;
            }

            if (root.TryGetValue("jobs", out object jobsObj) && jobsObj is List<object> arr) {
                for (int i = 0; i < arr.Count; i++) {
                    if (arr[i] is Dictionary<string, object>) {
                        list.Add(arr[i]);
                    }
                }

                return list;
            }

            if (root.ContainsKey("jobId")) {
                list.Add(root);
            }

            return list;
        }

        private static void WritePendingJobsListNoLock(List<object> jobs) {
            if (jobs == null || jobs.Count == 0) {
                if (File.Exists(s_pendingJobFilePath)) {
                    try {
                        File.Delete(s_pendingJobFilePath);
                    } catch (IOException) {
                        // Best-effort pending job file cleanup.
                    } catch (UnauthorizedAccessException) {
                        // Best-effort pending job file cleanup.
                    }
                }

                return;
            }

            var wrapper = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "jobs", jobs }
            };
            AtomicWriteText(s_pendingJobFilePath, FxJson.Stringify(wrapper, pretty: false));
        }

        private static Dictionary<string, object> DequeuePendingAuditJob(out bool hasMore) {
            lock (PendingJobFileLock) {
                List<object> jobs = ReadPendingJobsListNoLock();
                if (jobs.Count == 0) {
                    s_hasPendingAuditJob = false;
                    hasMore = false;
                    return null;
                }

                var first = jobs[0] as Dictionary<string, object>;
                jobs.RemoveAt(0);
                WritePendingJobsListNoLock(jobs);
                s_hasPendingAuditJob = jobs.Count > 0;
                hasMore = s_hasPendingAuditJob;
                return first;
            }
        }

        private static List<Dictionary<string, object>> DrainAllPendingAuditJobs() {
            lock (PendingJobFileLock) {
                List<object> raw = ReadPendingJobsListNoLock();
                var drained = new List<Dictionary<string, object>>(raw.Count);
                for (int i = 0; i < raw.Count; i++) {
                    if (raw[i] is Dictionary<string, object> dict) {
                        drained.Add(dict);
                    }
                }

                WritePendingJobsListNoLock(null);
                s_hasPendingAuditJob = false;
                return drained;
            }
        }

        public static void ClearPendingAuditJob() {
            SessionState.EraseString(PendingJobSessionKey);
            lock (PendingJobFileLock) {
                WritePendingJobsListNoLock(null);
                s_hasPendingAuditJob = false;
            }
        }

        private static void RemovePendingAuditJobById(string jobId) {
            if (string.IsNullOrEmpty(jobId)) {
                return;
            }

            lock (PendingJobFileLock) {
                List<object> jobs = ReadPendingJobsListNoLock();
                for (int i = jobs.Count - 1; i >= 0; i--) {
                    if (jobs[i] is Dictionary<string, object> existing &&
                        existing.TryGetValue("jobId", out object idObj) &&
                        string.Equals(idObj?.ToString(), jobId, StringComparison.Ordinal)) {
                        jobs.RemoveAt(i);
                    }
                }

                WritePendingJobsListNoLock(jobs);
                s_hasPendingAuditJob = jobs.Count > 0;
            }
        }

        private static string ReadPendingJobRaw() {
            lock (PendingJobFileLock) {
                List<object> jobs = ReadPendingJobsListNoLock();
                if (jobs.Count == 0) {
                    return string.Empty;
                }

                return FxJson.Stringify(jobs[0], pretty: false);
            }
        }

        public static void MarkJobCompleted(string jobId, string jsonResult) {
            string safeJobId = SanitizeId(jobId);
            s_lastCompletedJobId = safeJobId;
            SessionState.SetString(LastCompletedJobIdSessionKey, safeJobId);
            AtomicWriteText(GetJobFilePath(safeJobId), jsonResult);
            PruneOldJobFiles();
        }

        internal static bool TryRefreshAndCompileIfNeeded(
            string jobId,
            string fxId,
            uint seed,
            bool includeMilestoneStrip,
            bool autoCaptureIsolatedTracks) {
            bool hasUnloadedSourceCandidate =
                !string.IsNullOrWhiteSpace(fxId) &&
                !string.Equals(fxId, "*", StringComparison.Ordinal) &&
                FxAuditorRunner.FindDefinitionById(fxId) == null &&
                !string.IsNullOrEmpty(FindCandidateDefinitionFile(fxId));

            bool needsRefresh =
                LastCompileFailed ||
                HasModifiedFxStudioFilesSinceRefresh() ||
                hasUnloadedSourceCandidate;

            if (!needsRefresh) {
                return false;
            }

            int genBefore = CompilationGeneration;
            SetPendingAuditJob(
                jobId,
                fxId,
                seed,
                includeMilestoneStrip: includeMilestoneStrip,
                autoCaptureIsolatedTracks: autoCaptureIsolatedTracks,
                needsRefresh: false,
                compileStatus: "compiling");
            AssetDatabase.Refresh(ImportAssetOptions.Default);
            RecordAssetRefreshCompleted();

            bool compileActiveOrReloading =
                EditorApplication.isCompiling ||
                IsCompiling ||
                IsAwaitingAssemblyReload;

            if (!compileActiveOrReloading &&
                CompilationGeneration > genBefore &&
                LastCompileFailed) {
                RemovePendingAuditJobById(jobId);
                return false;
            }

            if (!compileActiveOrReloading &&
                CompilationGeneration == genBefore &&
                (HasModifiedCsFilesSinceLastCompile() ||
                 LastCompileFailed ||
                 hasUnloadedSourceCandidate)) {
                s_isCompiling = true;
                CompilationPipeline.RequestScriptCompilation();
                compileActiveOrReloading = true;
            }

            if (compileActiveOrReloading) {
                return true;
            }

            RemovePendingAuditJobById(jobId);
            return false;
        }

        public static string ExecuteAuditJsonForRequest(
            string fxId,
            uint seed,
            bool includeMilestoneStrip = false,
            bool autoCaptureIsolatedTracks = false) {
            if (LastCompileFailed) {
                List<string> compileErrors = GetLastCompileErrors();
                FxAuditReport failedReport = BuildCompileFailedAuditReport(fxId, compileErrors);
                return WrapAuditResultJson(failedReport, status: "compile_failed");
            }

            if (string.Equals(fxId, "*", StringComparison.Ordinal)) {
                List<FxAuditReport> reports = FxAuditorRunner.AuditAllDefinitions(new SimAuditOptions { Seed = seed });
                bool allPassed = true;
                var listJson = new List<object>(reports.Count);
                for (int i = 0; i < reports.Count; i++) {
                    FxAuditReport filtered = FxAuditPreferences.FilterReportForOutput(reports[i]);
                    if (!filtered.Passed) {
                        allPassed = false;
                    }

                    listJson.Add(FxJson.ToAuditReportDictionary(filtered));
                }

                var batchMap = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "status", "completed" },
                    { "fxId", "*" },
                    { "passed", allPassed },
                    { "attachAuditMessages", FxAuditPreferences.AttachAuditMessages },
                    { "reports", listJson }
                };
                return FxJson.Stringify(batchMap, pretty: true);
            }

            IFxDefinition def = FxAuditorRunner.FindDefinitionById(fxId);
            if (def == null) {
                var missingReport = new FxAuditReport {
                    FxId = fxId ?? string.Empty,
                    Passed = false
                };

                string candidatePath = FindCandidateDefinitionFile(fxId);
                if (!string.IsNullOrEmpty(candidatePath) && File.Exists(candidatePath)) {
                    IsoFxStaticAuditor.AuditFile(candidatePath, missingReport);
                }

                missingReport.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_DEFINITION_NOT_FOUND",
                    $"No compiled IFxDefinition matched fxId '{fxId}'.");
                FxAuditorRunner.EnsureStatusSnapshotForNonCompiledReport(missingReport, fxId, candidatePath);
                return WrapAuditResultJson(missingReport, status: "completed");
            }

            FxAuditReport report = FxAuditorRunner.AuditDefinitionFull(
                def,
                sourceFilePath: null,
                new SimAuditOptions { Seed = seed });
            return WrapAuditResultJson(
                report,
                status: "completed",
                compiledDef: def,
                seed: seed,
                includeMilestoneStrip: includeMilestoneStrip,
                autoCaptureIsolatedTracks: autoCaptureIsolatedTracks);
        }

        public static void AtomicWriteText(string filePath, string content) {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = filePath + ".tmp_" + Guid.NewGuid().ToString("N");
            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            File.WriteAllText(tmpPath, content ?? string.Empty, utf8NoBom);

            try {
                for (int attempt = 0; attempt < AtomicReplaceBackoffMs.Length; attempt++) {
                    try {
                        if (File.Exists(filePath)) {
                            File.Replace(tmpPath, filePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                        } else {
                            File.Move(tmpPath, filePath);
                        }

                        return;
                    } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                        Thread.Sleep(AtomicReplaceBackoffMs[attempt]);
                        if (attempt == AtomicReplaceBackoffMs.Length - 1) {
                            File.Copy(tmpPath, filePath, overwrite: true);
                            return;
                        }
                    }
                }
            } finally {
                if (File.Exists(tmpPath)) {
                    try {
                        File.Delete(tmpPath);
                    } catch (IOException) {
                        // Best-effort temp file cleanup.
                    } catch (UnauthorizedAccessException) {
                        // Best-effort temp file cleanup.
                    }
                }
            }
        }

        public static int CleanupStaleTempFiles(double minAgeSeconds = 0.0) {
            int deleted = 0;
            DateTime nowUtc = DateTime.UtcNow;
            string[] dirs = { s_cachedStateDir, s_cachedJobsDir };

            for (int d = 0; d < dirs.Length; d++) {
                string dir = dirs[d];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) {
                    continue;
                }

                for (int p = 0; p < StaleTempFilePatterns.Length; p++) {
                    string[] matches;
                    try {
                        matches = Directory.GetFiles(dir, StaleTempFilePatterns[p], SearchOption.TopDirectoryOnly);
                    } catch (IOException) {
                        continue;
                    } catch (UnauthorizedAccessException) {
                        continue;
                    }

                    for (int i = 0; i < matches.Length; i++) {
                        string path = matches[i];
                        try {
                            if (!File.Exists(path)) {
                                continue;
                            }

                            if (minAgeSeconds <= 0.0 || (nowUtc - File.GetLastWriteTimeUtc(path)).TotalSeconds >= minAgeSeconds) {
                                File.Delete(path);
                                deleted++;
                            }
                        } catch (IOException) {
                            // Skip locked temp file; next cleanup pass retries.
                        } catch (UnauthorizedAccessException) {
                            // Skip locked temp file; next cleanup pass retries.
                        }
                    }
                }
            }

            return deleted;
        }

        internal static string FindCandidateDefinitionFile(string fxId) {
            if (string.IsNullOrWhiteSpace(fxId)) {
                return null;
            }

            string defsDir = Path.GetFullPath(Path.Combine(s_cachedProjectRoot, IsoFxStaticAuditor.DefaultDefinitionsDirectory));
            if (!Directory.Exists(defsDir)) {
                return null;
            }

            string[] files = Directory.GetFiles(defsDir, "*.cs", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            string normalizedId = fxId.Replace("_", string.Empty);

            for (int i = 0; i < files.Length; i++) {
                string norm = files[i].Replace('\\', '/');
                if (norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase) ||
                    norm.IndexOf("/Generated/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(files[i]);
                if (string.Equals(stem, fxId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(stem, normalizedId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(stem, normalizedId + "Fx", StringComparison.OrdinalIgnoreCase)) {
                    return files[i];
                }
            }

            string idNeedle = $"\"{fxId}\"";
            for (int i = 0; i < files.Length; i++) {
                string norm = files[i].Replace('\\', '/');
                if (norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase) ||
                    norm.IndexOf("/Generated/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                if (!File.Exists(files[i])) {
                    continue;
                }

                string src = File.ReadAllText(files[i]);
                if (src.IndexOf(idNeedle, StringComparison.OrdinalIgnoreCase) >= 0) {
                    return files[i];
                }
            }

            return null;
        }

        private static void SyncCompileFlagOnMainThread() {
            if (EditorApplication.isCompiling) {
                s_isCompiling = true;
                PumpEditorLoopOnce();
            }

            if (s_awaitingAssemblyReload && !EditorApplication.isCompiling) {
                long startedTicks = Interlocked.Read(ref s_awaitingReloadSinceTicks);
                double elapsedSec = new TimeSpan(DateTime.UtcNow.Ticks - startedTicks).TotalSeconds;
                if (elapsedSec > AwaitingReloadSafetyTimeoutSeconds) {
                    s_awaitingAssemblyReload = false;
                    WriteCompileStatusFile(
                        s_lastCompileFailed ? "compile_failed" : "ready",
                        GetLastCompileErrors(),
                        TryReadPendingJobField("jobId"));
                    SchedulePendingJobCompletion();
                } else {
                    PumpEditorLoopOnce();
                }
            }

            if (!s_editorReadyAfterReload &&
                !EditorApplication.isCompiling &&
                !EditorApplication.isUpdating &&
                !IsAwaitingAssemblyReloadActive()) {
                s_editorReadyAfterReload = true;
                WriteCompileStatusFile(
                    s_lastCompileFailed ? "compile_failed" : "ready",
                    GetLastCompileErrors(),
                    TryReadPendingJobField("jobId"));
                PumpEditorLoopOnce();
            }

            if (HasPendingAuditJob) {
                SchedulePendingJobCompletion();
                PumpEditorLoopOnce();
            }
        }

        private static bool IsAwaitingAssemblyReloadActive() {
            if (!s_awaitingAssemblyReload) {
                return false;
            }

            long startedTicks = Interlocked.Read(ref s_awaitingReloadSinceTicks);
            double elapsedSec = new TimeSpan(DateTime.UtcNow.Ticks - startedTicks).TotalSeconds;
            return elapsedSec <= AwaitingReloadSafetyTimeoutSeconds;
        }

        private static void OnCompilationStarted(object context) {
            s_isCompiling = true;
            s_awaitingAssemblyReload = false;
            s_compilationHadAssemblies = false;
            s_lastCompileFailed = false;
            lock (SnapshotLock) {
                CurrentCompileErrors.Clear();
            }

            long startTicks = DateTime.UtcNow.Ticks;
            Interlocked.Exchange(ref s_lastCompileStartTicks, startTicks);
            SessionState.SetString(LastCompileStartTicksSessionKey, startTicks.ToString(CultureInfo.InvariantCulture));

            string pendingJobId = TryReadPendingJobField("jobId");
            WriteCompileStatusFile("compiling", Array.Empty<string>(), pendingJobId);
            PumpEditorLoopOnce();
        }

        private static void OnAssemblyCompilationFinished(string assemblyPath, CompilerMessage[] messages) {
            s_compilationHadAssemblies = true;
            if (messages == null) {
                return;
            }

            lock (SnapshotLock) {
                for (int i = 0; i < messages.Length; i++) {
                    CompilerMessage m = messages[i];
                    if (m.type == CompilerMessageType.Error) {
                        string formatted = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}({1},{2}): {3}",
                            m.file ?? "<unknown>",
                            m.line,
                            m.column,
                            m.message ?? string.Empty);
                        CurrentCompileErrors.Add(formatted);
                    }
                }
            }
        }

        private static void OnCompilationFinished(object context) {
            s_isCompiling = false;
            s_compilationGeneration++;
            bool hadAssemblies = s_compilationHadAssemblies;
            s_compilationHadAssemblies = false;

            string[] errorsSnapshot;
            lock (SnapshotLock) {
                errorsSnapshot = CurrentCompileErrors.Count > 0
                    ? CurrentCompileErrors.ToArray()
                    : Array.Empty<string>();
                s_lastCompileErrorsSnapshot = errorsSnapshot;
            }

            if (errorsSnapshot.Length > 0) {
                s_awaitingAssemblyReload = false;
                s_lastCompileFailed = true;

                SessionState.SetBool(LastCompileFailedSessionKey, true);
                SessionState.SetString(
                    LastCompileErrorsSessionKey,
                    FxJson.Stringify(new List<object>(errorsSnapshot), pretty: false));

                List<Dictionary<string, object>> pendingJobs = DrainAllPendingAuditJobs();
                string pendingJobId = string.Empty;
                for (int j = 0; j < pendingJobs.Count; j++) {
                    Dictionary<string, object> pending = pendingJobs[j];
                    if (pending != null && pending.TryGetValue("jobId", out object jObj) && jObj != null) {
                        pendingJobId = jObj.ToString();
                        string fxId = pending.TryGetValue("fxId", out object fObj) && fObj != null
                            ? fObj.ToString()
                            : string.Empty;

                        FxAuditReport failedReport = BuildCompileFailedAuditReport(fxId, errorsSnapshot);
                        string resultJson = WrapAuditResultJson(failedReport, status: "compile_failed", jobId: pendingJobId);
                        MarkJobCompleted(pendingJobId, resultJson);
                    }
                }

                WriteCompileStatusFile("compile_failed", errorsSnapshot, pendingJobId);
                PumpEditorLoopOnce();
                return;
            }

            s_lastCompileFailed = false;
            SessionState.SetBool(LastCompileFailedSessionKey, false);
            SessionState.EraseString(LastCompileErrorsSessionKey);

            string activePendingJobId = TryReadPendingJobField("jobId");
            if (hadAssemblies) {
                s_awaitingAssemblyReload = true;
                Interlocked.Exchange(ref s_awaitingReloadSinceTicks, DateTime.UtcNow.Ticks);
                WriteCompileStatusFile("reloading", Array.Empty<string>(), activePendingJobId);
            } else {
                s_awaitingAssemblyReload = false;
                WriteCompileStatusFile("ready", Array.Empty<string>(), activePendingJobId);
                SchedulePendingJobCompletion();
            }

            PumpEditorLoopOnce();
        }

        private static void OnBeforeAssemblyReload() {
            StopWakeTimer();
            s_editorReadyAfterReload = false;
            ShaderRecipeRegistry.CleanupCachedMaterials();
            string pendingJobId = TryReadPendingJobField("jobId");
            WriteCompileStatusFile("reloading", Array.Empty<string>(), pendingJobId);
        }

        private static void OnAfterAssemblyReload() {
            s_reloadShuttingDown = false;
            s_awaitingAssemblyReload = false;
            s_isCompiling = EditorApplication.isCompiling;
            s_hasPendingAuditJob = !string.IsNullOrEmpty(ReadPendingJobRaw());
            StartWakeTimer();
            string status = s_isCompiling
                ? "compiling"
                : (s_lastCompileFailed ? "compile_failed" : "ready");
            WriteCompileStatusFile(status, s_lastCompileFailed ? GetLastCompileErrors() : Array.Empty<string>(), TryReadPendingJobField("jobId"));
            EditorApplication.delayCall += MarkEditorReadyAfterReload;
            SchedulePendingJobCompletion();
            PumpEditorLoopOnce();
        }

        private static void SchedulePendingJobCompletion() {
            if (s_pendingResumeRegistered) {
                PumpEditorLoopOnce();
                return;
            }

            string pendingRaw = ReadPendingJobRaw();
            if (string.IsNullOrEmpty(pendingRaw)) {
                s_hasPendingAuditJob = false;
                return;
            }

            s_hasPendingAuditJob = true;
            s_pendingResumeRegistered = true;
            EditorApplication.update += ProcessPendingJobOnMainThread;
            PumpEditorLoopOnce();
        }

        private static void ProcessPendingJobOnMainThread() {
            if (!s_editorReadyAfterReload ||
                EditorApplication.isCompiling ||
                EditorApplication.isUpdating ||
                IsAwaitingAssemblyReload) {
                PumpEditorLoopOnce();
                return;
            }

            EditorApplication.update -= ProcessPendingJobOnMainThread;
            s_pendingResumeRegistered = false;

            Dictionary<string, object> pending = DequeuePendingAuditJob(out bool hasMorePending);
            if (pending == null) {
                return;
            }

            string jobId = pending.TryGetValue("jobId", out object jObj) && jObj != null ? jObj.ToString() : string.Empty;
            string fxId = pending.TryGetValue("fxId", out object fObj) && fObj != null ? fObj.ToString() : string.Empty;
            if (string.IsNullOrEmpty(jobId)) {
                if (hasMorePending) {
                    SchedulePendingJobCompletion();
                }

                return;
            }

            try {
                uint seed = pending.TryGetValue("seed", out object sObj) && sObj != null
                    ? Convert.ToUInt32(sObj, CultureInfo.InvariantCulture)
                    : 1234u;
                bool includeMilestoneStrip = pending.TryGetValue("includeMilestoneStrip", out object msObj) &&
                                             msObj != null &&
                                             Convert.ToBoolean(msObj, CultureInfo.InvariantCulture);
                bool autoCaptureIsolatedTracks = pending.TryGetValue("autoCaptureIsolatedTracks", out object isoObj) &&
                                                 isoObj != null &&
                                                 Convert.ToBoolean(isoObj, CultureInfo.InvariantCulture);
                bool needsRefresh = pending.TryGetValue("needsRefresh", out object rfObj) &&
                                    rfObj != null &&
                                    Convert.ToBoolean(rfObj, CultureInfo.InvariantCulture);

                if (needsRefresh && TryRefreshAndCompileIfNeeded(jobId, fxId, seed, includeMilestoneStrip, autoCaptureIsolatedTracks)) {
                    WriteJobStateFile(jobId, LastCompileFailed ? "compile_failed" : "compiling", fxId);
                    return;
                }

                WriteJobStateFile(jobId, "running", fxId);
                string json = ExecuteAuditJsonForRequest(fxId, seed, includeMilestoneStrip, autoCaptureIsolatedTracks);
                Dictionary<string, object> parsed = FxJson.ParseObject(json) ?? new Dictionary<string, object>(StringComparer.Ordinal);
                parsed["jobId"] = jobId;
                MarkJobCompleted(jobId, FxJson.Stringify(parsed, pretty: true));
            } catch (Exception ex) {
                var failedPayload = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "status", "failed" },
                    { "success", false },
                    { "passed", false },
                    { "jobId", jobId },
                    { "fxId", fxId },
                    { "error", ex.Message },
                    { "exceptionType", ex.GetType().Name },
                    { "updatedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) }
                };
                try {
                    MarkJobCompleted(jobId, FxJson.Stringify(failedPayload, pretty: true));
                } catch (Exception writeEx) {
                    Debug.LogError($"[IsoFx.MCP] Failed to record failed job '{jobId}': {writeEx.Message}");
                }
            } finally {
                WriteCompileStatusFile(
                    LastCompileFailed ? "compile_failed" : (IsCompiling ? "compiling" : "ready"),
                    GetLastCompileErrors(),
                    TryReadPendingJobField("jobId"));
                if (hasMorePending) {
                    SchedulePendingJobCompletion();
                }
            }
        }

        private static FxAuditReport BuildCompileFailedAuditReport(string fxId, IReadOnlyList<string> compileErrors) {
            var report = new FxAuditReport {
                FxId = fxId ?? string.Empty,
                Passed = false
            };

            for (int i = 0; i < compileErrors.Count; i++) {
                report.CompilerErrors.Add(compileErrors[i]);
            }

            report.AddIssue(
                FxAuditSeverity.Error,
                "FX_COMPILE_FAILED",
                $"Unity C# compilation failed with {compileErrors.Count} error(s).");

            string candidatePath = FindCandidateDefinitionFile(fxId);
            if (!string.IsNullOrEmpty(candidatePath) && File.Exists(candidatePath)) {
                IsoFxStaticAuditor.AuditFile(candidatePath, report);
            }

            FxAuditorRunner.EnsureStatusSnapshotForNonCompiledReport(report, fxId, candidatePath);
            return report;
        }

        private static int CountRenderableTracks(FxAuditReport report) {
            if (report == null || report.TrackLifecycles == null) {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < report.TrackLifecycles.Count; i++) {
                FxTrackLifecycleSummary lc = report.TrackLifecycles[i];
                if (!string.Equals(lc.Kind, "Light", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(lc.Kind, "MotionRig", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(lc.Kind, "ActCue", StringComparison.OrdinalIgnoreCase)) {
                    count++;
                }
            }

            return count;
        }

        private static string WrapAuditResultJson(
            FxAuditReport report,
            string status,
            string jobId = null,
            IFxDefinition compiledDef = null,
            uint seed = 1234u,
            bool includeMilestoneStrip = false,
            bool autoCaptureIsolatedTracks = false) {
            FxAuditReport outputReport = FxAuditPreferences.FilterReportForOutput(report);
            Dictionary<string, object> map = FxJson.ToAuditReportDictionary(outputReport);
            map["status"] = status;
            map["attachAuditMessages"] = FxAuditPreferences.AttachAuditMessages;
            if (!string.IsNullOrEmpty(jobId)) {
                map["jobId"] = jobId;
            }

            if (includeMilestoneStrip &&
                outputReport.Passed &&
                compiledDef != null &&
                !string.Equals(outputReport.FxId, "*", StringComparison.Ordinal)) {
                try {
                    CaptureOutput strip = IsoFxOffscreenRenderer.CaptureMilestoneStrip(compiledDef.Meta.Id, seed);
                    if (strip != null) {
                        map["milestoneStrip"] = strip.ToJsonDictionary();
                        if (!string.IsNullOrWhiteSpace(strip.McpPreviewPath)) {
                            map["mcpPreviewPath"] = strip.McpPreviewPath;
                            map["mcpPreviewMimeType"] = strip.McpPreviewMimeType ?? "image/png";
                        }
                    }
                } catch (Exception ex) {
                    map["milestoneStripError"] = ex.Message;
                }
            }

            if (autoCaptureIsolatedTracks &&
                outputReport.Passed &&
                compiledDef != null &&
                !string.Equals(outputReport.FxId, "*", StringComparison.Ordinal)) {
                int renderableTrackCount = CountRenderableTracks(outputReport);
                if (renderableTrackCount > 6) {
                    try {
                        CaptureOutput iso = IsoFxOffscreenRenderer.CaptureTracksIsolated(new CaptureTracksIsolatedRequest {
                            FxId = compiledDef.Meta.Id,
                            Seed = seed,
                            AttachInlineImage = false
                        });
                        if (iso != null) {
                            int tileCount = 0;
                            if (iso.ExtraMetadata != null && iso.ExtraMetadata.TryGetValue("tileCount", out object tcObj) && tcObj != null) {
                                tileCount = Convert.ToInt32(tcObj, CultureInfo.InvariantCulture);
                            }

                            var summary = new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "filePath", iso.FilePath ?? string.Empty },
                                { "mcpPreviewPath", iso.McpPreviewPath ?? string.Empty },
                                { "frameCount", iso.FrameCount },
                                { "tileCount", tileCount },
                                { "renderableTrackCount", renderableTrackCount }
                            };
                            if (iso.ExtraMetadata != null && iso.ExtraMetadata.TryGetValue("isolatedTrackTags", out object tagsObj)) {
                                summary["isolatedTrackTags"] = tagsObj;
                            }

                            if (iso.ExtraMetadata != null && iso.ExtraMetadata.TryGetValue("decalDiagnostics", out object decalObj)) {
                                summary["decalDiagnostics"] = decalObj;
                            }

                            map["isolatedTracks"] = summary;
                        }
                    } catch (Exception ex) {
                        map["isolatedTracksError"] = ex.Message;
                    }
                }
            }

            return FxJson.Stringify(map, pretty: true);
        }

        private static string TryReadPendingJobField(string key) {
            string pendingRaw = ReadPendingJobRaw();
            if (string.IsNullOrEmpty(pendingRaw)) {
                return string.Empty;
            }

            Dictionary<string, object> parsed = FxJson.ParseObject(pendingRaw);
            if (parsed != null && parsed.TryGetValue(key, out object val) && val != null) {
                return val.ToString();
            }

            return string.Empty;
        }

        public static void WriteCompileStatusFile(
            string status,
            IReadOnlyList<string> errors,
            string pendingJobId,
            bool invokeEvent = true) {
            lock (CompileStatusFileLock) {
                try {
                    var errorList = new List<object>(errors != null ? errors.Count : 0);
                    if (errors != null) {
                        for (int i = 0; i < errors.Count; i++) {
                            errorList.Add(errors[i]);
                        }
                    }

                    var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "status", status },
                        { "isCompiling", s_isCompiling },
                        { "isAwaitingReload", IsAwaitingAssemblyReloadActive() },
                        { "isEditorReady", s_editorReadyAfterReload },
                        { "lastCompileFailed", s_lastCompileFailed },
                        { "compilationGeneration", s_compilationGeneration },
                        { "pendingJobId", pendingJobId ?? string.Empty },
                        { "lastCompletedJobId", s_lastCompletedJobId ?? string.Empty },
                        { "errors", errorList },
                        { "updatedAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) }
                    };

                    string path = Path.Combine(GetStateDirectory(), "compile-status.json");
                    AtomicWriteText(path, FxJson.Stringify(map, pretty: true));
                } catch (IOException ex) {
                    Debug.LogWarning($"[IsoFx.MCP] Failed to update compile-status.json: {ex.Message}");
                } catch (UnauthorizedAccessException ex) {
                    Debug.LogWarning($"[IsoFx.MCP] Failed to update compile-status.json: {ex.Message}");
                }
            }

            if (invokeEvent) {
                OnCompileStateChanged?.Invoke(status);
            }
        }

        private static void PruneOldJobFiles() {
            CleanupStaleTempFiles(5.0);

            try {
                var dir = new DirectoryInfo(GetJobsDirectory());
                FileInfo[] files = dir.GetFiles("*.json");
                if (files.Length <= MaxCachedJobFiles) {
                    return;
                }

                Array.Sort(files, (a, b) => a.CreationTimeUtc.CompareTo(b.CreationTimeUtc));
                int toDelete = files.Length - MaxCachedJobFiles;
                for (int i = 0; i < toDelete; i++) {
                    files[i].Delete();
                }
            } catch (IOException) {
                // Non-fatal job cache cleanup race during concurrent reads.
            } catch (UnauthorizedAccessException) {
                // Non-fatal job cache cleanup race during concurrent reads.
            }
        }

        private static long ReadSessionLong(string key, long defaultValue) {
            string raw = SessionState.GetString(key, string.Empty);
            if (!string.IsNullOrEmpty(raw) && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)) {
                return parsed;
            }

            return defaultValue;
        }

        private static string SanitizeId(string id) {
            if (string.IsNullOrWhiteSpace(id)) {
                return "job";
            }

            char[] chars = id.Trim().ToCharArray();
            for (int i = 0; i < chars.Length; i++) {
                if (!(char.IsLetterOrDigit(chars[i]) || chars[i] == '_' || chars[i] == '-')) {
                    chars[i] = '_';
                }
            }

            return new string(chars);
        }
    }
}
