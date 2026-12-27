using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FxStudio.Editor.Mcp {
    [InitializeOnLoad]
    public static partial class IsoFxPreviewDaemon {
        public const string AutoStartEditorPrefKey = "FxStudio.MCP.AutoStartDaemon";
        public const int ReloadRetryAfterMs = 1500;
        private const string AutoStartMenuPath = "FxStudio/MCP/Auto-Start Preview Daemon";
        private const string LastBoundPortSessionKey = "IsoFx_Mcp_LastBoundPort";

        private const int DefaultBasePort = 17890;
        private const int PortScanSpan = 10;
        private const int MaxBodyBytes = 1024 * 1024;
        private const int MainThreadWaitTimeoutMs = 120000;
        private const double WatchdogIntervalSeconds = 0.5;
        private const int MaxFxIdLength = 128;

        private sealed class QueuedHttpTask {
            public string Method;
            public string Path;
            public string Body;
            public int StatusCode = 200;
            public string ResponseJson = "{}";
            public bool IsCompleted;
            public bool IsTimedOut;
            public readonly object SyncRoot = new object();
        }

        private static readonly ConcurrentQueue<QueuedHttpTask> TaskQueue = new ConcurrentQueue<QueuedHttpTask>();
        private static readonly object LifecycleLock = new object();
        private static readonly object QueueGate = new object();
        private static readonly SynchronizationContext s_mainSyncContext;
        private static readonly SendOrPostCallback s_wakeMainThreadCallback = _ => {
            s_mainThreadWakePending = false;
            IsoFxCompileStateTracker.PumpEditorLoopOnce();
            ProcessQueuedTasksOnMainThread();
        };
        private static readonly string s_cachedUnityVersion;
        private static readonly int s_cachedProcessId;

        private static HttpListener s_listener;
        private static Thread s_listenerThread;
        private static volatile bool s_running;
        private static volatile bool s_explicitlyStopped;
        private static volatile int s_activePort;
        private static volatile int s_lastBoundPort;
        private static volatile string s_lastWrittenStateStatus = string.Empty;
        private static double s_nextWatchdogTime;
        private static volatile bool s_mainThreadWakePending;
        private static volatile QueuedHttpTask s_inFlightTask;
        private static int s_pendingResponses;
        private static volatile bool s_isProcessingQueue;

        public static bool IsRunning => s_running && s_listener != null && s_listener.IsListening;
        public static int ActivePort => s_activePort;
        public static string ActiveUrl => s_activePort > 0 ? $"http://127.0.0.1:{s_activePort}" : string.Empty;

        public static bool AutoStartEnabled {
            get => EditorPrefs.GetBool(AutoStartEditorPrefKey, true);
            set => EditorPrefs.SetBool(AutoStartEditorPrefKey, value);
        }

        static IsoFxPreviewDaemon() {
            s_mainSyncContext = SynchronizationContext.Current;
            s_cachedUnityVersion = Application.unityVersion;
            s_cachedProcessId = Process.GetCurrentProcess().Id;
            s_lastBoundPort = SessionState.GetInt(LastBoundPortSessionKey, 0);

            _ = IsoFxCompileStateTracker.CachedProjectRoot;

            if (Application.isBatchMode) {
                return;
            }

            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            AssemblyReloadEvents.afterAssemblyReload += OnAfterAssemblyReload;
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
            IsoFxCompileStateTracker.OnCompileStateChanged += OnTrackerStateChanged;
            EditorApplication.quitting += OnEditorQuitting;
            EditorApplication.update += ProcessQueuedTasksOnMainThread;

            if (AutoStartEnabled) {
                StartDaemon();
            } else {
                WriteDaemonStateFile("stopped");
            }
        }

        [MenuItem(AutoStartMenuPath, priority = 5)]
        public static void ToggleAutoStartDaemonMenu() {
            bool next = !AutoStartEnabled;
            AutoStartEnabled = next;
            Menu.SetChecked(AutoStartMenuPath, next);

            if (next) {
                StartDaemon();
                Debug.Log($"[IsoFx.MCP] Auto-Start Preview Daemon enabled. Listening at {ActiveUrl}");
            } else {
                s_explicitlyStopped = true;
                StopDaemon("stopped");
                Debug.Log("[IsoFx.MCP] Auto-Start Preview Daemon disabled and daemon stopped.");
            }
        }

        [MenuItem(AutoStartMenuPath, validate = true, priority = 5)]
        public static bool ValidateToggleAutoStartDaemonMenu() {
            Menu.SetChecked(AutoStartMenuPath, AutoStartEnabled);
            return true;
        }

        [MenuItem("FxStudio/MCP/Start Preview Daemon", priority = 20)]
        public static void StartDaemonMenu() {
            StartDaemon();
            Debug.Log($"[IsoFx.MCP] Preview Daemon listening at {ActiveUrl}");
        }

        [MenuItem("FxStudio/MCP/Stop Preview Daemon", priority = 21)]
        public static void StopDaemonMenu() {
            s_explicitlyStopped = true;
            StopDaemon("stopped");
            Debug.Log("[IsoFx.MCP] Preview Daemon stopped.");
        }

        [MenuItem("FxStudio/MCP/Print Daemon Status", priority = 40)]
        public static void PrintDaemonStatusMenu() {
            Debug.Log(
                $"[IsoFx.MCP] Running={IsRunning} | AutoStart={AutoStartEnabled} | Url={ActiveUrl} | " +
                $"Compiling={IsoFxCompileStateTracker.IsCompiling} | AwaitingReload={IsoFxCompileStateTracker.IsAwaitingAssemblyReload} | " +
                $"EditorReady={IsoFxCompileStateTracker.IsEditorReadyAfterReload} | LastCompileFailed={IsoFxCompileStateTracker.LastCompileFailed} | RendersDir={IsoFxCompileStateTracker.CachedRendersDir}");
        }

        [MenuItem("FxStudio/MCP/Open Renders Folder", priority = 41)]
        public static void OpenRendersFolderMenu() {
            string dir = IsoFxOffscreenRenderer.GetRendersDirectory();
            EditorUtility.RevealInFinder(dir);
        }

        public static void StartDaemon() {
            lock (LifecycleLock) {
                s_explicitlyStopped = false;
                if (IsRunning) {
                    return;
                }

                int preferredPort = ResolvePreferredPort();
                HttpListener boundListener = null;
                int boundPort = -1;
                string lastError = string.Empty;

                var candidatePorts = new List<int>(PortScanSpan + 1);
                if (s_lastBoundPort > 1024 && s_lastBoundPort < 65535 && s_lastBoundPort != preferredPort) {
                    candidatePorts.Add(s_lastBoundPort);
                }

                for (int i = 0; i < PortScanSpan; i++) {
                    int p = preferredPort + i;
                    if (!candidatePorts.Contains(p)) {
                        candidatePorts.Add(p);
                    }
                }

                for (int i = 0; i < candidatePorts.Count; i++) {
                    int candidatePort = candidatePorts[i];
                    HttpListener candidateListener = null;
                    try {
                        candidateListener = new HttpListener();
                        candidateListener.Prefixes.Add($"http://127.0.0.1:{candidatePort}/");
                        candidateListener.Start();
                        boundListener = candidateListener;
                        boundPort = candidatePort;
                        break;
                    } catch (HttpListenerException ex) {
                        lastError = ex.Message;
                        try {
                            candidateListener?.Abort();
                        } catch (Exception abortEx) {
                            Debug.LogWarning($"[IsoFx.MCP] Failed to abort listener on port {candidatePort}: {abortEx.Message}");
                        }
                    } catch (SocketException ex) {
                        lastError = ex.Message;
                        try {
                            candidateListener?.Abort();
                        } catch (Exception abortEx) {
                            Debug.LogWarning($"[IsoFx.MCP] Failed to abort listener on port {candidatePort}: {abortEx.Message}");
                        }
                    }
                }

                if (boundListener == null || boundPort <= 0) {
                    string detail = string.IsNullOrEmpty(lastError) ? "all candidate ports occupied" : lastError;
                    Debug.LogError(
                        $"[IsoFx.MCP] Unable to bind local HTTP port in range {preferredPort}..{preferredPort + PortScanSpan - 1} ({detail}).");
                    WriteDaemonStateFile("stopped");
                    return;
                }

                if (boundPort != preferredPort && s_lastBoundPort != boundPort) {
                    Debug.Log(
                        $"[IsoFx.MCP] Preferred port {preferredPort} was in use; Preview Daemon bound to fallback port {boundPort}.");
                }

                lock (QueueGate) {
                    s_listener = boundListener;
                    s_activePort = boundPort;
                    s_lastBoundPort = boundPort;
                    s_running = true;
                }

                SessionState.SetInt(LastBoundPortSessionKey, boundPort);

                s_listenerThread = new Thread(ListenLoop) {
                    Name = "IsoFxPreviewDaemon_Http",
                    IsBackground = true
                };
                s_listenerThread.Start(boundListener);

                WriteDaemonStateFile(ResolveHealthyDaemonStatus());
            }
        }

        public static void StopDaemon(string finalStatus = "stopped") {
            lock (LifecycleLock) {
                lock (QueueGate) {
                    s_running = false;
                }

                string stopPayload = BuildReloadingEnvelopeJson(finalStatus, jobId: null, retryAction: "get_job_status", reason: $"Unity Editor is {finalStatus}.");
                QueuedHttpTask inFlight = s_inFlightTask;
                if (inFlight != null) {
                    lock (inFlight.SyncRoot) {
                        if (!inFlight.IsCompleted) {
                            inFlight.StatusCode = 503;
                            inFlight.ResponseJson = stopPayload;
                            inFlight.IsCompleted = true;
                            Monitor.PulseAll(inFlight.SyncRoot);
                        }
                    }
                }

                DrainQueueOnStop(stopPayload);

                for (int i = 0; i < 16 && Volatile.Read(ref s_pendingResponses) > 0; i++) {
                    Thread.Sleep(5);
                }

                if (s_listener != null) {
                    try {
                        s_listener.Stop();
                    } catch (ObjectDisposedException) {
                        // Already disposed during teardown.
                    } catch (HttpListenerException) {
                        // Listener already stopped during teardown.
                    }

                    try {
                        s_listener.Abort();
                    } catch (ObjectDisposedException) {
                        // Already closed during teardown.
                    } catch (HttpListenerException) {
                        // Listener already aborted during teardown.
                    }

                    s_listener = null;
                }

                s_activePort = 0;
                WriteDaemonStateFile(finalStatus);
            }
        }

        public static void ReconcileDaemonState() {
            if (Application.isBatchMode || s_explicitlyStopped || !AutoStartEnabled) {
                return;
            }

            if (EditorApplication.isCompiling) {
                if (IsRunning && !string.Equals(s_lastWrittenStateStatus, "compiling", StringComparison.Ordinal)) {
                    WriteDaemonStateFile("compiling");
                }

                return;
            }

            if (IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                return;
            }

            if (!IsRunning) {
                StartDaemon();
                return;
            }

            string expected = ResolveHealthyDaemonStatus();
            if (!string.Equals(s_lastWrittenStateStatus, expected, StringComparison.Ordinal)) {
                WriteDaemonStateFile(expected);
            }
        }

        private static string ResolveHealthyDaemonStatus() {
            return IsoFxCompileStateTracker.LastCompileFailed ? "compile_failed" : "ready";
        }

        private static void DrainQueueOnStop(string stopPayload) {
            while (TaskQueue.TryDequeue(out QueuedHttpTask pending)) {
                lock (pending.SyncRoot) {
                    if (!pending.IsCompleted) {
                        pending.StatusCode = 503;
                        pending.ResponseJson = stopPayload;
                        pending.IsCompleted = true;
                        Monitor.PulseAll(pending.SyncRoot);
                    }
                }
            }
        }

        private static void OnBeforeAssemblyReload() {
            StopDaemon("reloading");
        }

        private static void OnAfterAssemblyReload() {
            ReconcileDaemonState();
        }

        private static void OnCompilationStarted(object _) {
            if (IsRunning && !string.Equals(s_lastWrittenStateStatus, "compiling", StringComparison.Ordinal)) {
                WriteDaemonStateFile("compiling");
            }
        }

        private static void OnCompilationFinished(object _) {
            ReconcileDaemonState();
        }

        private static void OnTrackerStateChanged(string trackerStatus) {
            if (string.Equals(trackerStatus, "ready", StringComparison.Ordinal) ||
                string.Equals(trackerStatus, "compile_failed", StringComparison.Ordinal)) {
                ReconcileDaemonState();
            }
        }

        private static void OnEditorQuitting() {
            s_explicitlyStopped = true;
            StopDaemon("stopped");
        }

        private static void ListenLoop(object state) {
            var listener = (HttpListener)state;
            while (s_running && listener != null && listener.IsListening) {
                HttpListenerContext ctx;
                try {
                    ctx = listener.GetContext();
                } catch (HttpListenerException) {
                    break;
                } catch (ObjectDisposedException) {
                    break;
                } catch (InvalidOperationException) {
                    break;
                }

                ThreadPool.QueueUserWorkItem(_ => HandleHttpRequest(ctx));
            }
        }

        private static void HandleHttpRequest(HttpListenerContext ctx) {
            HttpListenerRequest req = ctx.Request;
            HttpListenerResponse res = ctx.Response;
            int statusCode = 200;
            string responseJson = "{}";
            bool countedPendingResponse = false;

            try {
                string path = req.Url != null ? req.Url.AbsolutePath : "/";
                if (string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase)) {
                    responseJson = BuildHealthJsonThreadSafe();
                } else if (string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) &&
                           string.Equals(path, "/rpc/job", StringComparison.OrdinalIgnoreCase)) {
                    string jobId = req.QueryString["jobId"];
                    if (string.IsNullOrWhiteSpace(jobId)) {
                        jobId = req.QueryString["id"];
                    }

                    string rawJobJson = IsoFxCompileStateTracker.ReadJobStatusJsonThreadSafe(jobId, out statusCode);
                    responseJson = WrapJobStatusResponseEnvelope(rawJobJson, jobId, statusCode);
                } else if ((string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase)) &&
                           string.Equals(path, "/rpc/get_job_status", StringComparison.OrdinalIgnoreCase)) {
                    string jobId = string.Empty;
                    var warnings = new List<string>(1);
                    if (string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)) {
                        string statusBody = ReadRequestBody(req);
                        if (!string.IsNullOrWhiteSpace(statusBody)) {
                            Dictionary<string, object> statusArgs = FxJson.ParseObject(statusBody);
                            if (statusArgs == null) {
                                statusCode = 400;
                                responseJson = BuildErrorEnvelopeJson(
                                    status: "invalid_json",
                                    summary: "Request body is not a valid JSON object.",
                                    code: "FX_INVALID_JSON",
                                    message: "Failed to parse JSON body for /rpc/get_job_status.",
                                    fix: "Send a valid JSON object such as { \"jobId\": \"...\" }.");
                                return;
                            }

                            jobId = GetString(statusArgs, "jobId", string.Empty);
                            if (string.IsNullOrWhiteSpace(jobId)) {
                                string aliasId = GetString(statusArgs, "id", string.Empty);
                                if (!string.IsNullOrWhiteSpace(aliasId)) {
                                    AddDeprecationWarning(warnings, "id", "jobId");
                                    jobId = aliasId;
                                }
                            }
                        }
                    }

                    if (string.IsNullOrWhiteSpace(jobId)) {
                        jobId = req.QueryString["jobId"];
                    }

                    if (string.IsNullOrWhiteSpace(jobId)) {
                        jobId = req.QueryString["id"];
                    }

                    string rawJobJson = IsoFxCompileStateTracker.ReadJobStatusJsonThreadSafe(jobId, out statusCode);
                    responseJson = WrapJobStatusResponseEnvelope(rawJobJson, jobId, statusCode, warnings);
                } else {
                    string body = ReadRequestBody(req);
                    if ((string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase)) &&
                        string.Equals(path, "/rpc/list_fx_assets", StringComparison.OrdinalIgnoreCase)) {
                        Dictionary<string, object> listArgs = ParseArgsOrNull(body, out bool badJson);
                        if (badJson) {
                            statusCode = 400;
                            responseJson = BuildInvalidJsonEnvelope("/rpc/list_fx_assets");
                            return;
                        }

                        if (TryExecuteListFxAssetsThreadSafe(listArgs, out string listJson, out int listStatus)) {
                            statusCode = listStatus;
                            responseJson = listJson;
                            return;
                        }
                    }

                    if ((string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(req.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase)) &&
                        string.Equals(path, "/rpc/read_fx_asset", StringComparison.OrdinalIgnoreCase)) {
                        Dictionary<string, object> readArgs = ParseArgsOrNull(body, out bool badJson);
                        if (badJson) {
                            statusCode = 400;
                            responseJson = BuildInvalidJsonEnvelope("/rpc/read_fx_asset");
                            return;
                        }

                        if (TryExecuteReadFxAssetThreadSafe(readArgs, out string readJson, out int readStatus)) {
                            statusCode = readStatus;
                            responseJson = readJson;
                            return;
                        }
                    }

                    bool isCompileAndAudit =
                        string.Equals(req.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(path, "/rpc/compile_and_audit", StringComparison.OrdinalIgnoreCase);

                    if (isCompileAndAudit) {
                        Dictionary<string, object> compileArgs = ParseArgsOrNull(body, out bool badJson);
                        if (badJson) {
                            statusCode = 400;
                            responseJson = BuildInvalidJsonEnvelope("/rpc/compile_and_audit");
                            return;
                        }

                        var warnings = new List<string>(2);
                        string fxId = GetFxIdCanonical(compileArgs, warnings, allowClassNameFallback: true);
                        if (!ValidateCompileAndAuditFxIdFormat(fxId, out int fmtStatus, out string fmtCode, out string fmtErr, out string fmtFix)) {
                            statusCode = fmtStatus;
                            responseJson = BuildErrorEnvelopeJson(
                                status: "validation_failed",
                                summary: fmtErr,
                                code: fmtCode,
                                message: fmtErr,
                                fix: fmtFix,
                                warnings: warnings,
                                nextSteps: new List<object> {
                                    MakeNextStep("list_fx_assets", "List valid FX definitions before running compile_and_audit.", new Dictionary<string, object>(StringComparer.Ordinal))
                                });
                            return;
                        }

                        bool isWildcard = string.Equals(fxId, "*", StringComparison.Ordinal);
                        bool hasCandidateFile = isWildcard || !string.IsNullOrEmpty(IsoFxCompileStateTracker.FindCandidateDefinitionFile(fxId));
                        bool busyReloading = IsoFxCompileStateTracker.IsCompilingThreadSafe || IsoFxCompileStateTracker.IsAwaitingAssemblyReload;

                        if (hasCandidateFile) {
                            string jobId = GetString(compileArgs, "jobId", string.Empty);
                            if (string.IsNullOrWhiteSpace(jobId)) {
                                jobId = Guid.NewGuid().ToString("N");
                            }

                            uint seed = GetUInt(compileArgs, "seed", 1234u);
                            bool refreshAssets = GetBool(compileArgs, "refreshAssets", true);
                            bool includeMilestoneStrip = GetBool(compileArgs, "includeMilestoneStrip", false);
                            bool autoCaptureIsolatedTracks = GetBool(compileArgs, "autoCaptureIsolatedTracks", false);
                            FxAuditProfile auditProfile = ParseAuditProfile(compileArgs, warnings, FxAuditProfile.Strict);

                            IsoFxCompileStateTracker.EnqueuePendingAuditJobThreadSafe(
                                jobId,
                                fxId,
                                seed,
                                includeMilestoneStrip: includeMilestoneStrip,
                                autoCaptureIsolatedTracks: autoCaptureIsolatedTracks,
                                needsRefresh: refreshAssets,
                                jobStatus: "queued");

                            if (s_running) {
                                RequestMainThreadPump(force: true);
                            }

                            statusCode = 202;
                            var data = new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "jobId", jobId },
                                { "fxId", fxId },
                                { "seed", seed },
                                { "auditProfile", auditProfile.ToString() },
                                { "pollEndpoint", "POST /rpc/get_job_status" }
                            };
                            var topExtras = new Dictionary<string, object>(StringComparer.Ordinal) {
                                { "jobId", jobId },
                                { "fxId", fxId },
                                { "auditProfile", auditProfile.ToString() },
                                { "pollEndpoint", "POST /rpc/get_job_status" }
                            };
                            var nextSteps = new List<object> {
                                MakeNextStep(
                                    "get_job_status",
                                    "Poll until compile and audit complete.",
                                    new Dictionary<string, object>(StringComparer.Ordinal) { { "jobId", jobId } })
                            };
                            responseJson = BuildAciEnvelopeJson(
                                ok: true,
                                status: "queued",
                                summary: $"Queued compile_and_audit job '{jobId}' for '{fxId}' (profile={auditProfile}).",
                                data: data,
                                errorsWithFix: null,
                                warnings: warnings,
                                nextSteps: nextSteps,
                                topLevelExtras: topExtras);
                            return;
                        }

                        if (busyReloading) {
                            statusCode = 503;
                            responseJson = BuildReloadingEnvelopeJson(
                                status: "reloading",
                                jobId: null,
                                retryAction: "compile_and_audit",
                                reason: $"Unity Editor is compiling/reloading; cannot verify existence of fxId '{fxId}' yet.");
                            return;
                        }
                        // Candidate file not found while idle: forward to main thread so ExecuteCompileAndAudit can verify compiled Meta.Id or return 404 (never 202).
                    }

                    var task = new QueuedHttpTask {
                        Method = req.HttpMethod,
                        Path = req.Url != null ? req.Url.PathAndQuery : path,
                        Body = body
                    };

                    bool enqueued = false;
                    lock (QueueGate) {
                        if (s_running) {
                            Interlocked.Increment(ref s_pendingResponses);
                            countedPendingResponse = true;
                            TaskQueue.Enqueue(task);
                            enqueued = true;
                        }
                    }

                    if (!enqueued) {
                        statusCode = 503;
                        responseJson = BuildReloadingEnvelopeJson(
                            status: "reloading",
                            jobId: null,
                            retryAction: "get_job_status",
                            reason: "Unity Editor daemon is reloading or stopping.");
                    } else {
                        RequestMainThreadPump();

                        bool completed = WaitForTaskCompletion(task, MainThreadWaitTimeoutMs);
                        if (!completed) {
                            statusCode = 504;
                            responseJson = BuildErrorEnvelopeJson(
                                status: "timeout",
                                summary: "Timed out waiting for Unity Editor Main Thread.",
                                code: "FX_MAIN_THREAD_TIMEOUT",
                                message: "Timed out waiting for Unity Editor Main Thread.",
                                fix: "Check if Unity Editor has a modal dialog open or is busy importing assets, then retry.",
                                nextSteps: new List<object> {
                                    MakeNextStep("health", "Check daemon readiness before retrying.", new Dictionary<string, object>(StringComparer.Ordinal))
                                });
                        } else {
                            statusCode = task.StatusCode;
                            responseJson = task.ResponseJson;
                        }
                    }
                }
            } catch (Exception ex) when (ex is FxStudioBuildException || ex is FormatException || ex is InvalidCastException || ex is OverflowException || ex is ArgumentException) {
                statusCode = 400;
                responseJson = BuildErrorEnvelopeJson(
                    status: "bad_request",
                    summary: ex.Message,
                    code: "FX_BAD_REQUEST",
                    message: ex.Message,
                    fix: "Fix the request payload parameters and retry.");
            } catch (Exception ex) {
                statusCode = 500;
                responseJson = BuildErrorEnvelopeJson(
                    status: "error",
                    summary: ex.Message,
                    code: ex.GetType().Name,
                    message: ex.Message,
                    fix: "Inspect the Unity Console log for the full stack trace.");
            } finally {
                try {
                    byte[] bytes = Encoding.UTF8.GetBytes(responseJson ?? "{}");
                    res.KeepAlive = false;
                    res.StatusCode = statusCode;
                    res.ContentType = "application/json; charset=utf-8";
                    res.ContentLength64 = bytes.Length;
                    res.OutputStream.Write(bytes, 0, bytes.Length);
                    res.OutputStream.Close();
                } catch (IOException) {
                    // Client disconnected before reading response.
                } catch (ObjectDisposedException) {
                    // Listener already disposed.
                } catch (HttpListenerException) {
                    // Client aborted connection before response completed.
                } finally {
                    if (countedPendingResponse) {
                        Interlocked.Decrement(ref s_pendingResponses);
                    }
                }
            }
        }

        private static Dictionary<string, object> ParseArgsOrNull(string body, out bool invalidJson) {
            invalidJson = false;
            if (string.IsNullOrWhiteSpace(body)) {
                return new Dictionary<string, object>(StringComparer.Ordinal);
            }

            Dictionary<string, object> parsed = FxJson.ParseObject(body);
            if (parsed == null) {
                invalidJson = true;
                return null;
            }

            return parsed;
        }

        internal static bool ValidateCompileAndAuditFxIdFormat(
            string rawFxId,
            out int statusCode,
            out string errorCode,
            out string errorMessage,
            out string fixHint) {
            statusCode = 200;
            errorCode = string.Empty;
            errorMessage = string.Empty;
            fixHint = string.Empty;

            if (string.IsNullOrWhiteSpace(rawFxId)) {
                statusCode = 400;
                errorCode = "FX_INVALID_FX_ID";
                errorMessage = "Missing or empty 'fxId'.";
                fixHint = "Provide a valid FX id (e.g. 'aoe_nova_burst'), class name, or '*'.";
                return false;
            }

            string trimmed = rawFxId.Trim();
            if (string.Equals(trimmed, "*", StringComparison.Ordinal)) {
                return true;
            }

            if (trimmed.Length > MaxFxIdLength ||
                trimmed.IndexOf("..", StringComparison.Ordinal) >= 0) {
                statusCode = 400;
                errorCode = "FX_INVALID_FX_ID";
                errorMessage = $"Invalid fxId '{trimmed}': must be <= {MaxFxIdLength} characters with no path traversal.";
                fixHint = "Use only letters, digits, underscores, or hyphens matching an existing FX Meta.Id or class name.";
                return false;
            }

            for (int i = 0; i < trimmed.Length; i++) {
                char c = trimmed[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) {
                    statusCode = 400;
                    errorCode = "FX_INVALID_FX_ID";
                    errorMessage = $"Invalid character '{c}' in fxId '{trimmed}'.";
                    fixHint = "Use only letters, digits, underscores, hyphens, or '*'.";
                    return false;
                }
            }

            return true;
        }

        internal static string BuildAciEnvelopeJson(
            bool ok,
            string status,
            string summary,
            Dictionary<string, object> data = null,
            List<object> errorsWithFix = null,
            List<string> warnings = null,
            List<object> nextSteps = null,
            Dictionary<string, object> topLevelExtras = null,
            bool pretty = true) {
            var warningsOut = new List<object>(warnings != null ? warnings.Count : 0);
            if (warnings != null) {
                for (int i = 0; i < warnings.Count; i++) {
                    if (!string.IsNullOrEmpty(warnings[i])) {
                        warningsOut.Add(warnings[i]);
                    }
                }
            }

            var envelope = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "ok", ok },
                { "success", ok },
                { "status", status ?? (ok ? "completed" : "failed") },
                { "summary", summary ?? string.Empty },
                { "data", data ?? new Dictionary<string, object>(StringComparer.Ordinal) },
                { "errorsWithFix", errorsWithFix ?? new List<object>(0) },
                { "warnings", warningsOut },
                { "nextSteps", nextSteps ?? new List<object>(0) }
            };

            if (topLevelExtras != null) {
                foreach (KeyValuePair<string, object> kv in topLevelExtras) {
                    if (!envelope.ContainsKey(kv.Key)) {
                        envelope[kv.Key] = kv.Value;
                    }
                }
            }

            return FxJson.Stringify(envelope, pretty: pretty);
        }

        internal static string BuildErrorEnvelopeJson(
            string status,
            string summary,
            string code,
            string message,
            string fix,
            string track = "",
            string file = "",
            int line = 0,
            List<string> warnings = null,
            List<object> nextSteps = null,
            Dictionary<string, object> data = null,
            Dictionary<string, object> topLevelExtras = null) {
            var errors = new List<object>(1) {
                MakeErrorWithFix(code, message, fix, track, file, line)
            };
            var extras = topLevelExtras != null
                ? new Dictionary<string, object>(topLevelExtras, StringComparer.Ordinal)
                : new Dictionary<string, object>(StringComparer.Ordinal);
            if (!extras.ContainsKey("error")) {
                extras["error"] = message ?? summary ?? string.Empty;
            }

            return BuildAciEnvelopeJson(
                ok: false,
                status: status,
                summary: summary ?? message ?? string.Empty,
                data: data,
                errorsWithFix: errors,
                warnings: warnings,
                nextSteps: nextSteps,
                topLevelExtras: extras);
        }

        internal static string BuildInvalidJsonEnvelope(string endpoint) {
            return BuildErrorEnvelopeJson(
                status: "invalid_json",
                summary: $"Invalid JSON request body for {endpoint}.",
                code: "FX_INVALID_JSON",
                message: $"Request body for {endpoint} could not be parsed as a JSON object.",
                fix: "Send a valid UTF-8 JSON object payload.");
        }

        internal static string BuildReloadingEnvelopeJson(
            string status,
            string jobId,
            string retryAction,
            string reason,
            Dictionary<string, object> retryPayload = null) {
            string effectiveStatus = string.IsNullOrWhiteSpace(status) ? "reloading" : status;
            string effectiveReason = !string.IsNullOrWhiteSpace(reason)
                ? reason
                : "Unity Editor is currently compiling or reloading assemblies.";
            var examplePayload = !string.IsNullOrWhiteSpace(jobId)
                ? new Dictionary<string, object>(StringComparer.Ordinal) { { "jobId", jobId } }
                : (retryPayload ?? new Dictionary<string, object>(StringComparer.Ordinal));

            var data = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "retryAfterMs", ReloadRetryAfterMs }
            };
            if (!string.IsNullOrWhiteSpace(jobId)) {
                data["jobId"] = jobId;
            }

            var topExtras = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "retryAfterMs", ReloadRetryAfterMs },
                { "error", effectiveReason }
            };
            if (!string.IsNullOrWhiteSpace(jobId)) {
                topExtras["jobId"] = jobId;
            }

            var nextSteps = new List<object> {
                MakeNextStep(
                    "get_job_status",
                    $"Wait {ReloadRetryAfterMs}ms while Unity finishes reloading, then poll job status or retry '{retryAction ?? "get_job_status"}'.",
                    examplePayload)
            };

            return BuildAciEnvelopeJson(
                ok: false,
                status: effectiveStatus,
                summary: effectiveReason,
                data: data,
                errorsWithFix: new List<object> {
                    MakeErrorWithFix(
                        "FX_EDITOR_RELOADING",
                        effectiveReason,
                        $"Wait {ReloadRetryAfterMs}ms and call get_job_status (or retry '{retryAction ?? "request"}').")
                },
                warnings: null,
                nextSteps: nextSteps,
                topLevelExtras: topExtras);
        }

        internal static Dictionary<string, object> MakeErrorWithFix(
            string code,
            string message,
            string fix,
            string track = "",
            string file = "",
            int line = 0) {
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "code", code ?? string.Empty },
                { "track", track ?? string.Empty },
                { "file", file ?? string.Empty },
                { "line", line },
                { "message", message ?? string.Empty },
                { "fix", !string.IsNullOrWhiteSpace(fix) ? fix : "Review the error message and apply the indicated fix, then re-verify." }
            };
        }

        internal static Dictionary<string, object> MakeNextStep(
            string action,
            string reason,
            Dictionary<string, object> examplePayload = null) {
            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "action", action ?? string.Empty },
                { "reason", reason ?? string.Empty },
                { "examplePayload", examplePayload ?? new Dictionary<string, object>(StringComparer.Ordinal) }
            };
        }

        internal static List<object> MapAuditReportErrorsWithFix(FxAuditReport report) {
            var list = new List<object>();
            if (report == null) {
                return list;
            }

            if (report.CompilerErrors != null) {
                for (int i = 0; i < report.CompilerErrors.Count; i++) {
                    string ce = report.CompilerErrors[i];
                    if (string.IsNullOrWhiteSpace(ce)) {
                        continue;
                    }

                    list.Add(MakeErrorWithFix(
                        code: "FX_COMPILE_FAILED",
                        message: ce,
                        fix: "Fix the reported C# compiler error and run apply_and_verify or compile_and_audit again."));
                }
            }

            if (report.Issues != null) {
                for (int i = 0; i < report.Issues.Count; i++) {
                    FxAuditIssue issue = report.Issues[i];
                    if (issue == null || issue.Severity != FxAuditSeverity.Error) {
                        continue;
                    }

                    string track = !string.IsNullOrEmpty(issue.TrackName)
                        ? issue.TrackName
                        : (issue.TrackTag ?? string.Empty);
                    string file = IsoFxSimAuditor.StripLineSuffix(issue.FilePath);
                    list.Add(MakeErrorWithFix(
                        code: issue.Code ?? "FX_AUDIT_ERROR",
                        message: issue.Message ?? string.Empty,
                        fix: !string.IsNullOrWhiteSpace(issue.FixHint)
                            ? issue.FixHint
                            : "Resolve this audit error and re-run verification.",
                        track: track,
                        file: file,
                        line: issue.Line));
                }
            }

            return list;
        }

        internal static void AppendAuditReportWarnings(FxAuditReport report, List<string> targetWarnings) {
            if (report == null || report.Issues == null || targetWarnings == null) {
                return;
            }

            for (int i = 0; i < report.Issues.Count; i++) {
                FxAuditIssue issue = report.Issues[i];
                if (issue == null || issue.Severity == FxAuditSeverity.Error) {
                    continue;
                }

                string prefix = !string.IsNullOrEmpty(issue.Code) ? $"[{issue.Severity}:{issue.Code}] " : $"[{issue.Severity}] ";
                targetWarnings.Add(prefix + (issue.Message ?? string.Empty));
            }
        }

        internal static void AddDeprecationWarning(List<string> warnings, string legacyKey, string canonicalKey) {
            if (warnings == null || string.IsNullOrEmpty(legacyKey) || string.IsNullOrEmpty(canonicalKey)) {
                return;
            }

            string msg = $"Deprecated key '{legacyKey}' used; prefer canonical key '{canonicalKey}'.";
            for (int i = 0; i < warnings.Count; i++) {
                if (string.Equals(warnings[i], msg, StringComparison.Ordinal)) {
                    return;
                }
            }

            warnings.Add(msg);
        }

        private static string WrapJobStatusResponseEnvelope(
            string rawJobJson,
            string jobId,
            int statusCode,
            List<string> warnings = null) {
            Dictionary<string, object> parsed = !string.IsNullOrWhiteSpace(rawJobJson)
                ? FxJson.ParseObject(rawJobJson)
                : null;
            if (parsed == null) {
                bool okFallback = statusCode >= 200 && statusCode < 300;
                return BuildAciEnvelopeJson(
                    ok: okFallback,
                    status: okFallback ? "completed" : "error",
                    summary: okFallback ? $"Job '{jobId}' status retrieved." : $"Failed to read job '{jobId}'.",
                    data: new Dictionary<string, object>(StringComparer.Ordinal) { { "jobId", jobId ?? string.Empty } },
                    warnings: warnings);
            }

            string jobStatus = GetString(parsed, "status", statusCode == 404 ? "not_found" : "unknown");
            bool isRunningOrQueued =
                string.Equals(jobStatus, "queued", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(jobStatus, "pending", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(jobStatus, "running", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(jobStatus, "compiling", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(jobStatus, "reloading", StringComparison.OrdinalIgnoreCase);

            bool hasPassedField = parsed.TryGetValue("passed", out object passedObj) && passedObj is bool;
            bool passedValue = hasPassedField && (bool)passedObj;
            bool hasSuccessField = parsed.TryGetValue("success", out object successObj) && successObj is bool;
            bool successValue = !hasSuccessField || (bool)successObj;

            bool ok;
            if (statusCode >= 400 ||
                string.Equals(jobStatus, "failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(jobStatus, "compile_failed", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(jobStatus, "not_found", StringComparison.OrdinalIgnoreCase)) {
                ok = false;
            } else if (isRunningOrQueued) {
                ok = true;
            } else if (hasPassedField) {
                ok = passedValue && successValue;
            } else {
                ok = successValue;
            }

            var errorsWithFix = new List<object>();
            var combinedWarnings = warnings != null ? new List<string>(warnings) : new List<string>();
            if (parsed.TryGetValue("compilerErrors", out object ceObj) && ceObj is List<object> ceList) {
                for (int i = 0; i < ceList.Count; i++) {
                    string ce = ceList[i]?.ToString() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(ce)) {
                        errorsWithFix.Add(MakeErrorWithFix(
                            "FX_COMPILE_FAILED",
                            ce,
                            "Fix the C# compiler error and re-run apply_and_verify or compile_and_audit."));
                    }
                }
            }

            if (parsed.TryGetValue("issues", out object issuesObj) && issuesObj is List<object> issueList) {
                for (int i = 0; i < issueList.Count; i++) {
                    if (!(issueList[i] is Dictionary<string, object> imap)) {
                        continue;
                    }

                    string sev = GetString(imap, "severity", string.Empty);
                    string code = GetString(imap, "code", "FX_AUDIT_ISSUE");
                    string msg = GetString(imap, "message", string.Empty);
                    if (string.Equals(sev, "Error", StringComparison.OrdinalIgnoreCase)) {
                        string track = GetString(imap, "trackName", string.Empty);
                        if (string.IsNullOrEmpty(track)) {
                            track = GetString(imap, "trackTag", string.Empty);
                        }

                        errorsWithFix.Add(MakeErrorWithFix(
                            code: code,
                            message: msg,
                            fix: GetString(imap, "fixHint", "Resolve the reported audit issue and re-verify."),
                            track: track,
                            file: GetString(imap, "filePath", string.Empty),
                            line: GetInt(imap, "line", 0)));
                    } else if (!string.IsNullOrEmpty(msg)) {
                        combinedWarnings.Add($"[{sev}:{code}] {msg}");
                    }
                }
            }

            if (errorsWithFix.Count == 0 && !ok && parsed.TryGetValue("error", out object errObj) && errObj != null) {
                string errText = errObj.ToString();
                if (!string.IsNullOrWhiteSpace(errText)) {
                    errorsWithFix.Add(MakeErrorWithFix(
                        statusCode == 404 ? "FX_JOB_NOT_FOUND" : "FX_JOB_FAILED",
                        errText,
                        statusCode == 404
                            ? "Call compile_and_audit or apply_and_verify to create a job first."
                            : "Inspect error details and re-run verification."));
                }
            }

            string resolvedFxId = GetString(parsed, "fxId", string.Empty);
            string resolvedJobId = GetString(parsed, "jobId", jobId ?? string.Empty);
            var nextSteps = new List<object>();
            if (isRunningOrQueued) {
                nextSteps.Add(MakeNextStep(
                    "get_job_status",
                    "Job is still in progress; poll again after a short wait.",
                    new Dictionary<string, object>(StringComparer.Ordinal) { { "jobId", resolvedJobId } }));
            } else if (ok && !string.IsNullOrWhiteSpace(resolvedFxId) && !string.Equals(resolvedFxId, "*", StringComparison.Ordinal)) {
                nextSteps.Add(MakeNextStep(
                    "render",
                    "Render visual verification contact sheet for the verified FX.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", resolvedFxId },
                        { "mode", "contact_sheet" },
                        { "autoFrameBounds", true },
                        { "auditProfile", "Strict" }
                    }));
            } else if (!ok && !string.IsNullOrWhiteSpace(resolvedFxId)) {
                nextSteps.Add(MakeNextStep(
                    "apply_and_verify",
                    "Fix the reported errorsWithFix and re-apply atomically.",
                    new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxId", resolvedFxId },
                        { "auditProfile", "Strict" }
                    }));
            }

            string summary = ok
                ? $"Job '{resolvedJobId}' status is '{jobStatus}'."
                : $"Job '{resolvedJobId}' ended with status '{jobStatus}' ({errorsWithFix.Count} error(s)).";

            return BuildAciEnvelopeJson(
                ok: ok,
                status: jobStatus,
                summary: summary,
                data: parsed,
                errorsWithFix: errorsWithFix,
                warnings: combinedWarnings,
                nextSteps: nextSteps,
                topLevelExtras: parsed);
        }

        private static void RequestMainThreadPump(bool force = false) {
            if (s_mainSyncContext == null) {
                return;
            }

            if (!force && s_mainThreadWakePending) {
                return;
            }

            s_mainThreadWakePending = true;
            s_mainSyncContext.Post(s_wakeMainThreadCallback, null);
        }

        private static bool WaitForTaskCompletion(QueuedHttpTask task, int timeoutMs) {
            long deadlineTicks = DateTime.UtcNow.Ticks + timeoutMs * TimeSpan.TicksPerMillisecond;
            lock (task.SyncRoot) {
                while (!task.IsCompleted) {
                    if (!s_running) {
                        task.StatusCode = 503;
                        task.ResponseJson = BuildReloadingEnvelopeJson(
                            status: "reloading",
                            jobId: null,
                            retryAction: "get_job_status",
                            reason: "Unity Editor daemon stopped while waiting for Main Thread.");
                        task.IsTimedOut = true;
                        return true;
                    }

                    long remainingMs = (deadlineTicks - DateTime.UtcNow.Ticks) / TimeSpan.TicksPerMillisecond;
                    if (remainingMs <= 0) {
                        task.IsTimedOut = true;
                        return false;
                    }

                    int waitSlice = (int)Math.Min(remainingMs, 150L);
                    bool pulsed = Monitor.Wait(task.SyncRoot, waitSlice);
                    if (!pulsed && !task.IsCompleted && s_running && !s_isProcessingQueue) {
                        RequestMainThreadPump(force: true);
                    }
                }

                return true;
            }
        }

        private static void ProcessQueuedTasksOnMainThread() {
            if (s_isProcessingQueue) {
                return;
            }

            s_isProcessingQueue = true;
            try {
                double now = EditorApplication.timeSinceStartup;
                if (now >= s_nextWatchdogTime) {
                    s_nextWatchdogTime = now + WatchdogIntervalSeconds;
                    ReconcileDaemonState();
                }

                if (!IsoFxCompileStateTracker.IsEditorReadyAfterReload) {
                    IsoFxCompileStateTracker.PumpEditorLoopOnce();
                    return;
                }

                int processed = 0;
                Stopwatch batchSw = Stopwatch.StartNew();
                while (processed < 4 && TaskQueue.TryDequeue(out QueuedHttpTask task)) {
                    lock (task.SyncRoot) {
                        if (task.IsTimedOut) {
                            continue;
                        }
                    }

                    processed++;
                    s_inFlightTask = task;
                    try {
                        ExecuteMainThreadTask(task);
                    } catch (Exception ex) when (ex is FxStudioBuildException || ex is FormatException || ex is InvalidCastException || ex is OverflowException || ex is ArgumentException) {
                        task.StatusCode = 400;
                        task.ResponseJson = BuildErrorEnvelopeJson(
                            status: "bad_request",
                            summary: ex.Message,
                            code: "FX_BAD_REQUEST",
                            message: ex.Message,
                            fix: "Fix the invalid argument or FX specification and retry.");
                    } catch (Exception ex) {
                        task.StatusCode = 500;
                        task.ResponseJson = BuildErrorEnvelopeJson(
                            status: "error",
                            summary: ex.Message,
                            code: ex.GetType().Name,
                            message: ex.Message,
                            fix: "Inspect the Unity Console log for the full stack trace.");
                    } finally {
                        s_inFlightTask = null;
                        lock (task.SyncRoot) {
                            if (!task.IsCompleted) {
                                task.IsCompleted = true;
                                Monitor.PulseAll(task.SyncRoot);
                            }
                        }
                    }

                    if (batchSw.ElapsedMilliseconds >= 16) {
                        break;
                    }
                }
            } finally {
                s_isProcessingQueue = false;
                if (!TaskQueue.IsEmpty ||
                    IsoFxCompileStateTracker.HasPendingAuditJob ||
                    !IsoFxCompileStateTracker.IsEditorReadyAfterReload) {
                    IsoFxCompileStateTracker.PumpEditorLoopOnce();
                }
            }
        }

        private static string ReadRequestBody(HttpListenerRequest req) {
            if (!req.HasEntityBody) {
                return string.Empty;
            }

            if (req.ContentLength64 > MaxBodyBytes) {
                throw new FxStudioBuildException("HTTP request body exceeded 1MB limit.");
            }

            byte[] buffer = new byte[4096];
            using (var ms = new MemoryStream()) {
                Stream input = req.InputStream;
                int totalRead = 0;
                int bytesRead;
                while ((bytesRead = input.Read(buffer, 0, buffer.Length)) > 0) {
                    totalRead += bytesRead;
                    if (totalRead > MaxBodyBytes) {
                        throw new FxStudioBuildException("HTTP request body exceeded 1MB limit.");
                    }

                    ms.Write(buffer, 0, bytesRead);
                }

                Encoding enc = req.ContentEncoding ?? Encoding.UTF8;
                return enc.GetString(ms.ToArray());
            }
        }

        private static int ResolvePreferredPort() {
            string raw = Environment.GetEnvironmentVariable("ISOFX_MCP_PORT");
            if (!string.IsNullOrWhiteSpace(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port)) {
                if (port > 1024 && port < 65535) {
                    return port;
                }
            }

            return DefaultBasePort;
        }
    }
}
