import { spawn } from "node:child_process";
import crypto from "node:crypto";
import fs from "node:fs";
import fsp from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
    AuditReportResponse,
    BakePrefabResponse,
    CaptureResponse,
    CompileStatus,
    DaemonHealth,
    DaemonState,
    DeleteFxAssetResponse,
    ExportDebugResponse,
    GenerateCustomShaderResponse,
    GetFxStatusResponse,
    InspectDefinitionSourceResponse,
    ListFxAssetsResponse,
    ReadFxAssetResponse,
    ScaffoldFxResponse,
    SyncCustomAssetsResponse,
    VideoExportResponse,
    WriteFxAssetResponse,
    WriteFxAssetsBatchResponse
} from "./types.js";

const DEFAULT_PORT = 17890;
const PORT_SCAN_SPAN = 10;
const PORT_SCAN_TIMEOUT_MS = 450;
const DEFAULT_DOMAIN_RELOAD_TIMEOUT_MS = 180_000;
const AUDIT_WAIT_BUDGET_MS = 150_000;
const HTTP_TIMEOUT_MS = 90_000;
const SYNC_TIMEOUT_MS = 150_000;
const VIDEO_EXPORT_TIMEOUT_MS = 240_000;
const POLL_INTERVAL_MS = 300;
const TRANSITION_GRACE_MS = 12_000;
const MAX_RELOAD_RETRIES = 6;
const KEEPALIVE_POLL_MS = 4_000;

export interface BridgeProgressInfo {
    phase: string;
    message: string;
}

export interface BridgeCallOptions {
    onProgress?: (info: BridgeProgressInfo) => void;
    signal?: AbortSignal;
}

class DaemonHttpError extends Error {
    public readonly statusCode: number;
    public readonly bodyText: string;

    constructor(statusCode: number, message: string, bodyText = "") {
        super(message);
        this.statusCode = statusCode;
        this.bodyText = bodyText;
    }
}

interface HealthProbeResult {
    health: DaemonHealth | null;
    url: string;
    error: string | null;
    fatalHttpError: boolean;
}

interface DomainReadyResult {
    ready: boolean;
    url: string;
    error: string | null;
    fatalHttpError: boolean;
    health: DaemonHealth | null;
}

export class UnityBridge {
    public readonly projectRoot: string;
    private readonly stateDir: string;
    private readonly reloadTimeoutMs: number;
    private mutexChain: Promise<unknown> = Promise.resolve();
    private cachedHealthyUrl: string | null = null;
    private keepAliveTimer: NodeJS.Timeout | null = null;
    private keepAliveInFlight = false;

    constructor(explicitProjectRoot?: string) {
        this.projectRoot = resolveUnityProjectRoot(explicitProjectRoot);
        this.stateDir = path.join(this.projectRoot, ".isofx");
        this.reloadTimeoutMs = resolveReloadTimeoutMs();
    }

    public startKeepAlive(intervalMs = KEEPALIVE_POLL_MS): void {
        if (this.keepAliveTimer) {
            return;
        }

        const safeInterval = Math.max(1_000, intervalMs);
        this.keepAliveTimer = setInterval(() => {
            if (this.keepAliveInFlight) {
                return;
            }

            this.keepAliveInFlight = true;
            this.probeHealth()
                .catch(() => undefined)
                .finally(() => {
                    this.keepAliveInFlight = false;
                });
        }, safeInterval);
        this.keepAliveTimer.unref();
    }

    public stopKeepAlive(): void {
        if (this.keepAliveTimer) {
            clearInterval(this.keepAliveTimer);
            this.keepAliveTimer = null;
        }
    }

    public async compileAndAudit(
        args: {
            fxId: string;
            seed?: number;
            refreshAssets?: boolean;
        },
        callOpts?: BridgeCallOptions
    ): Promise<AuditReportResponse> {
        return this.serialized(async () => {
            const jobId = crypto.randomUUID().replace(/-/g, "");
            const requestStartMs = Date.now();
            const deadline = requestStartMs + this.reloadTimeoutMs;
            const payload = {
                fxId: args.fxId,
                seed: args.seed ?? 1234,
                refreshAssets: args.refreshAssets ?? true,
                jobId
            };

            let lastProbeError: string | null = null;
            let lastProbeUrl = this.cachedHealthyUrl ?? (await this.resolveDaemonUrl());

            for (let attempt = 0; attempt < MAX_RELOAD_RETRIES; attempt++) {
                throwIfAborted(callOpts?.signal);

                const remainingMs = Math.max(1_000, deadline - Date.now());
                let probe = await this.probeHealth(callOpts?.signal);
                lastProbeUrl = probe.url;
                lastProbeError = probe.error;

                if (probe.fatalHttpError) {
                    throw new Error(probe.error ?? `Unity Daemon health check failed at ${probe.url}`);
                }

                if (!isProbeEditorReady(probe.health)) {
                    const ready = await this.waitForUnityDomainReady(
                        remainingMs,
                        /*allowCompileFailure*/ true,
                        callOpts
                    );
                    if (ready.fatalHttpError) {
                        throw new Error(ready.error ?? `Unity Daemon health check failed at ${ready.url}`);
                    }

                    probe = {
                        health: ready.health,
                        url: ready.url,
                        error: ready.error,
                        fatalHttpError: ready.fatalHttpError
                    };
                    lastProbeUrl = ready.url;
                    lastProbeError = ready.error;
                }

                if (!isProbeEditorReady(probe.health)) {
                    if (await this.isLiveEditorHoldingProject()) {
                        if (Date.now() < deadline && attempt + 1 < MAX_RELOAD_RETRIES) {
                            callOpts?.onProgress?.({
                                phase: "reloading",
                                message: "Unity Editor holds project lock; waiting for reload completion."
                            });
                            await delay(POLL_INTERVAL_MS, callOpts?.signal);
                            continue;
                        }

                        throw new Error(this.buildOfflineErrorMessage(lastProbeUrl, lastProbeError));
                    }

                    const batchExe = this.getBatchmodeUnityExe();
                    if (batchExe) {
                        return await this.runViaBatchmode<AuditReportResponse>(
                            "compile_and_audit",
                            payload,
                            batchExe,
                            false,
                            Math.max(this.reloadTimeoutMs, HTTP_TIMEOUT_MS),
                            callOpts?.signal
                        );
                    }

                    const compileErrorFallback = await this.tryReadCompileFailureFallback(args.fxId);
                    if (compileErrorFallback) {
                        return compileErrorFallback;
                    }

                    throw new Error(this.buildOfflineErrorMessage(lastProbeUrl, lastProbeError));
                }

                try {
                    callOpts?.onProgress?.({
                        phase: "auditing",
                        message: `Executing compile_and_audit for '${args.fxId}'.`
                    });
                    const res = await this.postJson<AuditReportResponse & { status?: string }>(
                        "/rpc/compile_and_audit",
                        payload,
                        HTTP_TIMEOUT_MS,
                        callOpts?.signal
                    );

                    if (isInFlightJobStatus(res.status)) {
                        return await this.waitForCompileJob(
                            res.jobId ?? jobId,
                            args.fxId,
                            requestStartMs,
                            callOpts
                        );
                    }

                    return res;
                } catch (err) {
                    if (isAbortSignalError(err, callOpts?.signal)) {
                        throw err;
                    }

                    // If connection was refused before HTTP request could be sent, retry once daemon is back.
                    if (isConnectionRefusedError(err) && Date.now() < deadline && attempt + 1 < MAX_RELOAD_RETRIES) {
                        this.cachedHealthyUrl = null;
                        callOpts?.onProgress?.({
                            phase: "reloading",
                            message: "Unity Daemon temporarily unavailable during reload; retrying audit submission."
                        });
                        await delay(POLL_INTERVAL_MS, callOpts?.signal);
                        continue;
                    }

                    // For AbortError / timeout / socket reset / 503 / 504, never re-POST a duplicate audit;
                    // poll the existing jobId until completion or reload timeout.
                    if (isTransientReloadNetworkError(err)) {
                        this.cachedHealthyUrl = null;
                        return await this.waitForCompileJob(
                            jobId,
                            args.fxId,
                            requestStartMs,
                            callOpts
                        );
                    }

                    throw err;
                }
            }

            throw new Error(this.buildOfflineErrorMessage(lastProbeUrl, lastProbeError));
        });
    }

    public async getFxStatus(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<GetFxStatusResponse> {
        const useSim = Boolean(args.includeSimMetrics);
        return this.serialized(() =>
            this.executeRpcWithFallback<GetFxStatusResponse>({
                endpoint: "/rpc/get_fx_status",
                batchAction: "get_fx_status",
                args,
                allowCompileFailure: true,
                useNoGraphics: !useSim,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                useShortOfflineGrace: true,
                callOpts
            })
        );
    }

    public async listFxAssets(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<ListFxAssetsResponse> {
        // Read-only filesystem endpoint: exempt from mutexChain so reads never stall behind audits/captures.
        return this.executeRpcWithFallback<ListFxAssetsResponse>({
            endpoint: "/rpc/list_fx_assets",
            batchAction: "list_fx_assets",
            args,
            allowCompileFailure: true,
            useNoGraphics: true,
            httpTimeoutMs: HTTP_TIMEOUT_MS,
            checkCompileFailureFallback: false,
            useShortOfflineGrace: true,
            callOpts
        });
    }

    public async readFxAsset(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<ReadFxAssetResponse> {
        // Read-only filesystem endpoint: exempt from mutexChain so reads never stall behind audits/captures.
        return this.executeRpcWithFallback<ReadFxAssetResponse>({
            endpoint: "/rpc/read_fx_asset",
            batchAction: "read_fx_asset",
            args,
            allowCompileFailure: true,
            useNoGraphics: true,
            httpTimeoutMs: HTTP_TIMEOUT_MS,
            checkCompileFailureFallback: false,
            useShortOfflineGrace: true,
            callOpts
        });
    }

    public async writeFxAsset(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<WriteFxAssetResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<WriteFxAssetResponse>({
                endpoint: "/rpc/write_fx_asset",
                batchAction: "write_fx_asset",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async writeFxAssetsBatch(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<WriteFxAssetsBatchResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<WriteFxAssetsBatchResponse>({
                endpoint: "/rpc/write_fx_assets_batch",
                batchAction: "write_fx_assets_batch",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: SYNC_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async deleteFxAsset(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<DeleteFxAssetResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<DeleteFxAssetResponse>({
                endpoint: "/rpc/delete_fx_asset",
                batchAction: "delete_fx_asset",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async syncCustomAssets(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<SyncCustomAssetsResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<SyncCustomAssetsResponse>({
                endpoint: "/rpc/sync_custom_assets",
                batchAction: "sync_custom_assets",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: SYNC_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async generateCustomShader(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<GenerateCustomShaderResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<GenerateCustomShaderResponse>({
                endpoint: "/rpc/generate_custom_shader",
                batchAction: "generate_custom_shader",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async inspectDefinitionSource(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<InspectDefinitionSourceResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<InspectDefinitionSourceResponse>({
                endpoint: "/rpc/inspect_definition_source",
                batchAction: "inspect_definition_source",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                useShortOfflineGrace: true,
                callOpts
            })
        );
    }

    public async captureAll(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_all", "capture_all", args, callOpts)
        );
    }

    public async captureAtFrame(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_at_frame", "capture_at_frame", args, callOpts)
        );
    }

    public async captureTimelineStrip(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_timeline_strip", "capture_timeline_strip", args, callOpts)
        );
    }

    public async captureAct(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_act", "capture_act", args, callOpts)
        );
    }

    public async captureCustomShapes(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_custom_shapes", "capture_custom_shapes", args, callOpts)
        );
    }

    public async captureWindow(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_window", "capture_window", args, callOpts)
        );
    }

    public async captureAnomalies(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/capture_anomalies", "capture_anomalies", args, callOpts)
        );
    }

    public async exportContactSheet(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return this.serialized(() =>
            this.callCaptureEndpoint("/rpc/export_contact_sheet", "export_contact_sheet", args, callOpts)
        );
    }

    public async exportDebug(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<ExportDebugResponse> {
        return this.serialized(() =>
            this.callVideoEndpoint("/rpc/export_debug", "export_debug", args, callOpts)
        );
    }

    public async exportComparisonVideo(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<VideoExportResponse> {
        return this.serialized(() =>
            this.callVideoEndpoint("/rpc/export_comparison_video", "export_comparison_video", args, callOpts)
        );
    }

    public async exportShowcaseReel(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<VideoExportResponse> {
        return this.serialized(() =>
            this.callVideoEndpoint("/rpc/export_showcase_reel", "export_showcase_reel", args, callOpts)
        );
    }

    public async scaffoldFx(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<ScaffoldFxResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<ScaffoldFxResponse>({
                endpoint: "/rpc/scaffold_fx",
                batchAction: "scaffold_fx",
                args,
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async bakePrefab(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<BakePrefabResponse> {
        return this.serialized(() =>
            this.executeRpcWithFallback<BakePrefabResponse>({
                endpoint: "/rpc/bake_prefab",
                batchAction: "bake_prefab",
                args,
                allowCompileFailure: false,
                useNoGraphics: false,
                httpTimeoutMs: VIDEO_EXPORT_TIMEOUT_MS,
                checkCompileFailureFallback: true,
                noDuplicateRetryOnTimeout: true,
                callOpts
            })
        );
    }

    public async liveUpdateUniforms(
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<Record<string, unknown>> {
        return this.serialized(() =>
            this.executeRpcWithFallback<Record<string, unknown>>({
                endpoint: "/rpc/live_update_uniforms",
                batchAction: "live_update_uniforms",
                args,
                allowCompileFailure: false,
                useNoGraphics: false,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                useShortOfflineGrace: true,
                callOpts
            })
        );
    }

    public async inspectApiAndCatalog(
        query?: string,
        section?: string,
        includeLegacyRecipes = false,
        callOpts?: BridgeCallOptions
    ): Promise<Record<string, unknown>> {
        return this.serialized(() =>
            this.executeRpcWithFallback<Record<string, unknown>>({
                endpoint: "/rpc/inspect_api_and_catalog",
                batchAction: "inspect_api_and_catalog",
                args: {
                    query: query ?? "",
                    section: section ?? "",
                    includeLegacyRecipes
                },
                allowCompileFailure: true,
                useNoGraphics: true,
                httpTimeoutMs: HTTP_TIMEOUT_MS,
                checkCompileFailureFallback: false,
                useShortOfflineGrace: true,
                callOpts
            })
        );
    }

    public async readImageAsBase64(
        filePath: string,
        mimeHint?: string
    ): Promise<{ data: string; mimeType: "image/png" | "image/jpeg"; byteLength: number; sourcePath: string }> {
        const trimmed = typeof filePath === "string" ? filePath.trim() : "";
        if (!trimmed) {
            throw new Error("Capture succeeded on Unity side but returned an empty image path.");
        }

        const buf = await fsp.readFile(trimmed);
        if (!buf || buf.length === 0) {
            throw new Error(`Captured image file is empty: ${trimmed}`);
        }

        const lower = trimmed.toLowerCase();
        const isJpeg =
            mimeHint === "image/jpeg" ||
            lower.endsWith(".jpg") ||
            lower.endsWith(".jpeg");

        return {
            data: buf.toString("base64"),
            mimeType: isJpeg ? "image/jpeg" : "image/png",
            byteLength: buf.length,
            sourcePath: trimmed
        };
    }

    public async readPngAsBase64(filePath: string): Promise<string> {
        const img = await this.readImageAsBase64(filePath, "image/png");
        return img.data;
    }

    private async callCaptureEndpoint(
        endpoint: string,
        batchAction: string,
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<CaptureResponse> {
        return await this.callRenderEndpoint<CaptureResponse>(
            endpoint,
            batchAction,
            args,
            HTTP_TIMEOUT_MS,
            callOpts
        );
    }

    private async callVideoEndpoint(
        endpoint: string,
        batchAction: string,
        args: Record<string, unknown>,
        callOpts?: BridgeCallOptions
    ): Promise<VideoExportResponse> {
        return await this.callRenderEndpoint<VideoExportResponse>(
            endpoint,
            batchAction,
            args,
            VIDEO_EXPORT_TIMEOUT_MS,
            callOpts
        );
    }

    private async callRenderEndpoint<T extends CaptureResponse>(
        endpoint: string,
        batchAction: string,
        args: Record<string, unknown>,
        httpTimeoutMs: number,
        callOpts?: BridgeCallOptions
    ): Promise<T> {
        const res = await this.executeRpcWithFallback<T>({
            endpoint,
            batchAction,
            args,
            allowCompileFailure: false,
            useNoGraphics: false,
            httpTimeoutMs,
            checkCompileFailureFallback: true,
            callOpts
        });
        this.assertCaptureSuccess(res);
        return res;
    }

    private async executeRpcWithFallback<T>(options: {
        endpoint: string;
        batchAction: string;
        args: Record<string, unknown>;
        allowCompileFailure: boolean;
        useNoGraphics: boolean;
        httpTimeoutMs: number;
        checkCompileFailureFallback: boolean;
        useShortOfflineGrace?: boolean;
        noDuplicateRetryOnTimeout?: boolean;
        callOpts?: BridgeCallOptions;
    }): Promise<T> {
        const overallDeadline = Date.now() + Math.max(this.reloadTimeoutMs, options.httpTimeoutMs);
        let lastTransientErr: unknown = null;

        for (let attempt = 0; attempt < MAX_RELOAD_RETRIES; attempt++) {
            throwIfAborted(options.callOpts?.signal);

            const remainingTotalMs = Math.max(1_000, overallDeadline - Date.now());
            let waitBudgetMs = Math.min(this.reloadTimeoutMs, remainingTotalMs);

            if (options.useShortOfflineGrace && attempt === 0) {
                const initialProbe = await this.probeHealth(options.callOpts?.signal);
                if (initialProbe.fatalHttpError) {
                    throw new Error(initialProbe.error ?? `Unity Daemon error at ${initialProbe.url}`);
                }

                const isTransitioning =
                    !isProbeEditorReady(initialProbe.health) &&
                    ((Boolean(initialProbe.health?.isCompiling || initialProbe.health?.isAwaitingReload)) ||
                     (await this.isUnityReloadOrCompileInFlight()) ||
                     (await this.isLiveEditorHoldingProject()));
                waitBudgetMs = isTransitioning ? Math.min(this.reloadTimeoutMs, remainingTotalMs) : Math.min(6_000, remainingTotalMs);
            }

            const readyProbe = await this.waitForUnityDomainReady(
                waitBudgetMs,
                options.allowCompileFailure,
                options.callOpts
            );

            if (!readyProbe.ready) {
                if (readyProbe.fatalHttpError) {
                    throw new Error(readyProbe.error ?? `Unity Daemon error at ${readyProbe.url}`);
                }

                if (!options.allowCompileFailure && readyProbe.health?.lastCompileFailed) {
                    throw new Error(
                        `Unity compilation failed; '${options.batchAction}' blocked:\n` +
                        (readyProbe.health.compilerErrors ?? []).join("\n")
                    );
                }

                if (await this.isLiveEditorHoldingProject()) {
                    if (Date.now() < overallDeadline && attempt + 1 < MAX_RELOAD_RETRIES) {
                        options.callOpts?.onProgress?.({
                            phase: "reloading",
                            message: "Unity Editor holds project lock; waiting for domain reload."
                        });
                        await delay(POLL_INTERVAL_MS, options.callOpts?.signal);
                        continue;
                    }

                    throw new Error(this.buildOfflineErrorMessage(readyProbe.url, readyProbe.error));
                }

                const batchExe = this.getBatchmodeUnityExe();
                if (batchExe) {
                    return await this.runViaBatchmode<T>(
                        options.batchAction,
                        options.args,
                        batchExe,
                        options.useNoGraphics,
                        Math.max(this.reloadTimeoutMs, options.httpTimeoutMs),
                        options.callOpts?.signal
                    );
                }

                if (options.checkCompileFailureFallback) {
                    const compileFailure = await this.tryReadCompileFailureFallback(
                        String(options.args.fxId ?? "")
                    );
                    if (compileFailure) {
                        throw new Error(
                            `Unity compilation failed; '${options.batchAction}' blocked:\n` +
                            (compileFailure.compilerErrors ?? []).join("\n")
                        );
                    }
                }

                throw new Error(this.buildOfflineErrorMessage(readyProbe.url, readyProbe.error));
            }

            try {
                options.callOpts?.onProgress?.({
                    phase: "executing",
                    message: `Executing ${options.batchAction}.`
                });
                return await this.postJson<T>(
                    options.endpoint,
                    options.args,
                    options.httpTimeoutMs,
                    options.callOpts?.signal
                );
            } catch (err) {
                if (isAbortSignalError(err, options.callOpts?.signal)) {
                    throw err;
                }

                if (options.noDuplicateRetryOnTimeout && !isConnectionRefusedError(err) && isTransientReloadNetworkError(err)) {
                    this.cachedHealthyUrl = null;
                    throw new Error(
                        `Request '${options.batchAction}' timed out or lost connection after dispatch (${err instanceof Error ? err.message : String(err)}). ` +
                        `Unity may still be finishing this operation on the main thread; it was NOT retried to avoid duplicate work. ` +
                        `Check get_fx_status before re-running, or target a single fxClassName/fxId.`
                    );
                }

                if (isTransientReloadNetworkError(err) && Date.now() < overallDeadline && attempt + 1 < MAX_RELOAD_RETRIES) {
                    lastTransientErr = err;
                    this.cachedHealthyUrl = null;
                    options.callOpts?.onProgress?.({
                        phase: "reloading",
                        message: "Unity recompile/reload interrupted request; reconnecting."
                    });
                    await delay(POLL_INTERVAL_MS, options.callOpts?.signal);
                    continue;
                }

                throw err;
            }
        }

        if (lastTransientErr instanceof Error) {
            throw lastTransientErr;
        }

        throw new Error(`Endpoint '${options.endpoint}' failed after domain reload retries.`);
    }

    private assertCaptureSuccess(res: CaptureResponse): void {
        if (!res.success || !res.filePath) {
            throw new Error(res.error ?? "Unity offscreen renderer returned an unsuccessful result.");
        }

        if (!fs.existsSync(res.filePath)) {
            throw new Error(`Rendered output file was not found on disk: ${res.filePath}`);
        }
    }

    private async waitForCompileJob(
        jobId: string,
        fxId: string,
        requestStartMs: number,
        callOpts?: BridgeCallOptions
    ): Promise<AuditReportResponse> {
        const jobPath = path.join(this.stateDir, "jobs", `${jobId}.json`);
        const waitBudgetMs = resolveAuditWaitBudgetMs(this.reloadTimeoutMs);
        const deadline = requestStartMs + waitBudgetMs;
        let sawReloadOrCompile = false;

        while (Date.now() < deadline) {
            throwIfAborted(callOpts?.signal);

            const diskJob = await tryReadJsonFile<AuditReportResponse>(jobPath);
            if (diskJob && !isInFlightJobStatus(diskJob.status)) {
                return diskJob;
            }

            if (diskJob && isInFlightJobStatus(diskJob.status)) {
                callOpts?.onProgress?.({
                    phase: diskJob.status ?? "running",
                    message: `Audit job '${jobId}' is ${diskJob.status}.`
                });
            }

            const compileStatus = await this.readCompileStatusFile();
            if (compileStatus) {
                if (compileStatus.status === "compiling" || compileStatus.status === "reloading") {
                    sawReloadOrCompile = true;
                    callOpts?.onProgress?.({
                        phase: compileStatus.status,
                        message: `Unity ${compileStatus.status} in progress.`
                    });
                }

                const updatedAtMs = Date.parse(compileStatus.updatedAtUtc);
                const isFreshFailure = !Number.isNaN(updatedAtMs) && updatedAtMs >= requestStartMs - 1500;
                const matchesJob =
                    compileStatus.pendingJobId === jobId ||
                    compileStatus.lastCompletedJobId === jobId ||
                    (sawReloadOrCompile && isFreshFailure);

                if (compileStatus.status === "compile_failed" && matchesJob) {
                    const retryDiskJob = await tryReadJsonFile<AuditReportResponse>(jobPath);
                    if (retryDiskJob && !isInFlightJobStatus(retryDiskJob.status)) {
                        return retryDiskJob;
                    }

                    return {
                        status: "compile_failed",
                        jobId,
                        fxId,
                        passed: false,
                        compilerErrors: compileStatus.errors ?? [],
                        issues: [
                            {
                                severity: "Error",
                                code: "FX_COMPILE_FAILED",
                                filePath: "",
                                line: 0,
                                message: "Unity compilation failed during domain reload."
                            }
                        ]
                    };
                }
            }

            const probe = await this.probeHealth(callOpts?.signal);
            if (probe.health?.ok) {
                if (!isProbeEditorReady(probe.health)) {
                    sawReloadOrCompile = true;
                    const phase = probe.health.isCompiling
                        ? "compiling"
                        : probe.health.isAwaitingReload
                            ? "reloading"
                            : "initializing";
                    callOpts?.onProgress?.({
                        phase,
                        message: `Unity Editor ${phase} during audit job.`
                    });
                } else {
                    try {
                        const jobRes = await this.fetchJson<AuditReportResponse & { status?: string }>(
                            `${probe.url}/rpc/job?id=${encodeURIComponent(jobId)}`,
                            "GET",
                            undefined,
                            3_000,
                            callOpts?.signal
                        );
                        if (!isInFlightJobStatus(jobRes.status)) {
                            return jobRes;
                        }
                    } catch (err) {
                        if (isAbortSignalError(err, callOpts?.signal)) {
                            throw err;
                        }
                    }
                }
            } else {
                sawReloadOrCompile = true;
                callOpts?.onProgress?.({
                    phase: "reloading",
                    message: "Waiting for Unity Domain Reload."
                });
            }

            await delay(POLL_INTERVAL_MS, callOpts?.signal);
        }

        return {
            status: "in_progress",
            jobId,
            fxId,
            passed: false,
            error:
                `Audit job '${jobId}' is still running on Unity after ${Math.round(waitBudgetMs / 1000)}s. ` +
                `Call get_fx_status (or re-run compile_and_audit with a specific fxId instead of '*').`
        };
    }

    private async waitForUnityDomainReady(
        timeoutMs: number,
        allowCompileFailure: boolean,
        callOpts?: BridgeCallOptions
    ): Promise<DomainReadyResult> {
        const deadline = Date.now() + timeoutMs;
        let lastUrl = this.cachedHealthyUrl ?? (await this.resolveDaemonUrl());
        let lastError: string | null = null;
        let lastHealth: DaemonHealth | null = null;
        let sawOfflineWithoutTransitionSinceMs: number | null = null;

        while (Date.now() < deadline) {
            throwIfAborted(callOpts?.signal);

            const probe = await this.probeHealth(callOpts?.signal);
            lastUrl = probe.url;
            lastError = probe.error;
            lastHealth = probe.health;

            if (probe.fatalHttpError) {
                return { ready: false, url: lastUrl, error: lastError, fatalHttpError: true, health: null };
            }

            if (probe.health?.ok) {
                sawOfflineWithoutTransitionSinceMs = null;
                if (isProbeEditorReady(probe.health)) {
                    if (probe.health.lastCompileFailed && !allowCompileFailure) {
                        return {
                            ready: false,
                            url: lastUrl,
                            error: "Unity C# compilation failed.",
                            fatalHttpError: false,
                            health: probe.health
                        };
                    }

                    return { ready: true, url: lastUrl, error: null, fatalHttpError: false, health: probe.health };
                }

                const phase = probe.health.isCompiling
                    ? "compiling"
                    : probe.health.isAwaitingReload
                        ? "reloading"
                        : "initializing";
                callOpts?.onProgress?.({
                    phase,
                    message: `Unity Editor is ${phase}.`
                });
            } else {
                const transitioning = await this.isUnityReloadOrCompileInFlight();
                if (transitioning) {
                    sawOfflineWithoutTransitionSinceMs = null;
                    callOpts?.onProgress?.({
                        phase: "reloading",
                        message: "Unity Editor is compiling or reloading assemblies."
                    });
                } else {
                    if (sawOfflineWithoutTransitionSinceMs === null) {
                        sawOfflineWithoutTransitionSinceMs = Date.now();
                    } else if (Date.now() - sawOfflineWithoutTransitionSinceMs >= TRANSITION_GRACE_MS) {
                        return { ready: false, url: lastUrl, error: lastError, fatalHttpError: false, health: null };
                    }
                }
            }

            await delay(POLL_INTERVAL_MS, callOpts?.signal);
        }

        return { ready: false, url: lastUrl, error: lastError, fatalHttpError: false, health: lastHealth };
    }

    private async isUnityReloadOrCompileInFlight(): Promise<boolean> {
        const daemonState = await this.readDaemonStateFile();
        if (daemonState) {
            if (daemonState.status === "stopped") {
                return false;
            }

            if ((daemonState.status === "reloading" || daemonState.status === "compiling") &&
                isPidAlive(daemonState.pid)) {
                return true;
            }
        }

        const compileStatus = await this.readCompileStatusFile();
        if (compileStatus &&
            (compileStatus.status === "compiling" ||
             compileStatus.status === "reloading" ||
             compileStatus.isEditorReady === false)) {
            const updatedAtMs = Date.parse(compileStatus.updatedAtUtc);
            if (!Number.isNaN(updatedAtMs) && Date.now() - updatedAtMs < this.reloadTimeoutMs) {
                if (!daemonState?.pid || isPidAlive(daemonState.pid)) {
                    return true;
                }
            }
        }

        return await this.isLiveEditorHoldingProject();
    }

    private async isLiveEditorHoldingProject(): Promise<boolean> {
        const daemonState = await this.readDaemonStateFile();
        if (daemonState && daemonState.status !== "stopped" && isPidAlive(daemonState.pid)) {
            return true;
        }

        const lockPath = path.join(this.projectRoot, "Temp", "UnityLockfile");
        if (fs.existsSync(lockPath)) {
            try {
                const fd = fs.openSync(lockPath, "r+");
                fs.closeSync(fd);
            } catch (err) {
                const code = (err as NodeJS.ErrnoException)?.code;
                if (code === "EBUSY" || code === "EPERM" || code === "EACCES") {
                    return true;
                }
            }
        }

        return false;
    }

    private isHealthMatchingProject(health: DaemonHealth | null): boolean {
        return (
            Boolean(health?.ok) &&
            (!health?.projectRoot ||
                normalizePathForCompare(health.projectRoot) ===
                    normalizePathForCompare(this.projectRoot))
        );
    }

    private getExplicitDaemonUrl(): string | null {
        const envUrl = process.env.ISOFX_MCP_URL?.trim();
        if (envUrl) {
            return envUrl.replace(/\/+$/, "");
        }

        const envPort = process.env.ISOFX_MCP_PORT?.trim();
        if (envPort && /^\d+$/.test(envPort)) {
            return `http://127.0.0.1:${envPort}`;
        }

        return null;
    }

    private async probeSingleUrl(
        url: string,
        timeoutMs: number,
        signal?: AbortSignal
    ): Promise<HealthProbeResult> {
        try {
            const health = await this.fetchJson<DaemonHealth>(
                `${url}/health`,
                "GET",
                undefined,
                timeoutMs,
                signal
            );
            if (!this.isHealthMatchingProject(health)) {
                const reason = !health?.ok
                    ? `Unity Daemon at ${url} reported non-ready status (${health?.status ?? "unknown"}).`
                    : `Unity Daemon at ${url} serves project '${health.projectRoot}', expected '${this.projectRoot}'.`;
                return { health: null, url, error: reason, fatalHttpError: false };
            }

            return { health, url, error: null, fatalHttpError: false };
        } catch (err) {
            if (isAbortSignalError(err, signal)) {
                throw err;
            }

            const msg = err instanceof Error ? err.message : String(err);
            const isFatalHttp =
                err instanceof DaemonHttpError &&
                err.statusCode !== 503 &&
                err.bodyText.trim().length > 0;
            return { health: null, url, error: msg, fatalHttpError: isFatalHttp };
        }
    }

    private async probeHealth(signal?: AbortSignal): Promise<HealthProbeResult> {
        const explicitUrl = this.getExplicitDaemonUrl();
        if (explicitUrl) {
            const result = await this.probeSingleUrl(explicitUrl, 2_000, signal);
            this.cachedHealthyUrl = result.health ? explicitUrl : null;
            return result;
        }

        const primaryCandidates: string[] = [];
        if (this.cachedHealthyUrl) {
            primaryCandidates.push(this.cachedHealthyUrl);
        }

        const resolvedUrl = await this.resolveDaemonUrl();
        if (!primaryCandidates.includes(resolvedUrl)) {
            primaryCandidates.push(resolvedUrl);
        }

        let primaryError: string | null = null;
        const probed = new Set<string>();

        for (const candidate of primaryCandidates) {
            probed.add(candidate);
            const result = await this.probeSingleUrl(candidate, 2_000, signal);
            if (result.health) {
                this.cachedHealthyUrl = candidate;
                return result;
            }

            if (candidate === this.cachedHealthyUrl) {
                this.cachedHealthyUrl = null;
            }

            if (result.fatalHttpError) {
                return result;
            }

            if (primaryError === null) {
                primaryError = result.error;
            }
        }

        const scanUrls: string[] = [];
        for (let offset = 0; offset < PORT_SCAN_SPAN; offset++) {
            const url = `http://127.0.0.1:${DEFAULT_PORT + offset}`;
            if (!probed.has(url)) {
                scanUrls.push(url);
            }
        }

        if (scanUrls.length > 0) {
            const scanResults = await Promise.all(
                scanUrls.map(url => this.probeSingleUrl(url, PORT_SCAN_TIMEOUT_MS, signal))
            );

            for (const result of scanResults) {
                if (result.health) {
                    this.cachedHealthyUrl = result.url;
                    return result;
                }
            }

            for (const result of scanResults) {
                if (result.fatalHttpError) {
                    return result;
                }
            }
        }

        return {
            health: null,
            url: resolvedUrl,
            error: primaryError,
            fatalHttpError: false
        };
    }

    private async resolveDaemonUrl(): Promise<string> {
        const explicitUrl = this.getExplicitDaemonUrl();
        if (explicitUrl) {
            return explicitUrl;
        }

        const state = await this.readDaemonStateFile();
        if (state?.url && state.port > 0) {
            return state.url.replace(/\/+$/, "");
        }

        if (state?.lastPort && state.lastPort > 0) {
            return `http://127.0.0.1:${state.lastPort}`;
        }

        return `http://127.0.0.1:${DEFAULT_PORT}`;
    }

    private async readDaemonStateFile(): Promise<DaemonState | null> {
        const stateFile = path.join(this.stateDir, "daemon-state.json");
        return await tryReadJsonFile<DaemonState>(stateFile);
    }

    private async readCompileStatusFile(): Promise<CompileStatus | null> {
        const statusFile = path.join(this.stateDir, "compile-status.json");
        return await tryReadJsonFile<CompileStatus>(statusFile);
    }

    private async tryReadCompileFailureFallback(fxId: string): Promise<AuditReportResponse | null> {
        const compileStatus = await this.readCompileStatusFile();
        if (compileStatus?.status === "compile_failed" && (compileStatus.errors?.length ?? 0) > 0) {
            return {
                status: "compile_failed",
                fxId,
                passed: false,
                compilerErrors: compileStatus.errors,
                issues: [
                    {
                        severity: "Error",
                        code: "FX_COMPILE_FAILED",
                        filePath: "",
                        line: 0,
                        message: "Unity compilation failed."
                    }
                ]
            };
        }

        const editorLogErrors = await readRecentEditorLogCompileErrors();
        if (editorLogErrors.length > 0) {
            return {
                status: "compile_failed",
                fxId,
                passed: false,
                compilerErrors: editorLogErrors,
                issues: [
                    {
                        severity: "Error",
                        code: "FX_COMPILE_FAILED",
                        filePath: "",
                        line: 0,
                        message: "Unity C# compiler errors detected in Editor.log."
                    }
                ]
            };
        }

        return null;
    }

    private async postJson<T>(
        endpoint: string,
        body: unknown,
        timeoutMs = HTTP_TIMEOUT_MS,
        signal?: AbortSignal
    ): Promise<T> {
        const baseUrl =
            this.getExplicitDaemonUrl() ??
            this.cachedHealthyUrl ??
            (await this.resolveDaemonUrl());
        try {
            return await this.fetchJson<T>(`${baseUrl}${endpoint}`, "POST", body, timeoutMs, signal);
        } catch (err) {
            if (isTransientReloadNetworkError(err)) {
                this.cachedHealthyUrl = null;
            }

            throw err;
        }
    }

    private async fetchJson<T>(
        fullUrl: string,
        method: "GET" | "POST",
        body: unknown,
        timeoutMs: number,
        externalSignal?: AbortSignal
    ): Promise<T> {
        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), timeoutMs);
        const onExternalAbort = () => controller.abort();

        if (externalSignal) {
            if (externalSignal.aborted) {
                clearTimeout(timer);
                throw new Error("Operation aborted by MCP client.");
            }

            externalSignal.addEventListener("abort", onExternalAbort, { once: true });
        }

        try {
            const headers: Record<string, string> = {
                Connection: "close"
            };
            if (body !== undefined) {
                headers["Content-Type"] = "application/json";
            }

            const res = await fetch(fullUrl, {
                method,
                headers,
                body: body !== undefined ? JSON.stringify(body) : undefined,
                signal: controller.signal
            });

            const text = await res.text();
            if (res.status < 400 && !text.trim()) {
                throw new DaemonHttpError(
                    503,
                    "Unity Daemon returned an empty response during reload.",
                    text
                );
            }

            let parsed: unknown;
            try {
                parsed = text ? JSON.parse(text) : {};
            } catch {
                throw new DaemonHttpError(
                    res.status,
                    `Invalid JSON from Unity Daemon (${res.status}): ${text.slice(0, 300)}`,
                    text
                );
            }

            if (res.status >= 400) {
                const errObj = parsed as { error?: string; compilerErrors?: string[] };
                const compilerTail =
                    Array.isArray(errObj.compilerErrors) && errObj.compilerErrors.length > 0
                        ? `\n${errObj.compilerErrors.join("\n")}`
                        : "";
                throw new DaemonHttpError(
                    res.status,
                    `Unity Daemon HTTP ${res.status}: ${errObj.error ?? text.slice(0, 300)}${compilerTail}`,
                    text
                );
            }

            return parsed as T;
        } finally {
            clearTimeout(timer);
            externalSignal?.removeEventListener("abort", onExternalAbort);
        }
    }

    private getBatchmodeUnityExe(): string | null {
        const exe = (process.env.ISOFX_UNITY_EXE || process.env.UNITY_EDITOR_EXE || "").trim();
        if (exe) {
            return isExistingFile(exe) ? exe : null;
        }

        const editorVersion = readProjectUnityVersion(this.projectRoot);
        for (const candidate of collectUnityEditorCandidates(editorVersion)) {
            if (candidate && isExistingFile(candidate)) {
                return candidate;
            }
        }

        return null;
    }

    private async assertBatchmodeProjectNotLocked(): Promise<void> {
        if (await this.isLiveEditorHoldingProject()) {
            throw new Error(
                `Unity Editor holds the project lock on '${this.projectRoot}'.`
            );
        }
    }

    private async runViaBatchmode<T>(
        action: string,
        args: Record<string, unknown>,
        unityExe: string,
        useNoGraphics: boolean,
        timeoutMs = this.reloadTimeoutMs,
        signal?: AbortSignal
    ): Promise<T> {
        await this.assertBatchmodeProjectNotLocked();

        const batchDir = path.join(this.stateDir, "batch");
        await fsp.mkdir(batchDir, { recursive: true });

        const id = crypto.randomUUID().replace(/-/g, "");
        const reqFile = path.join(batchDir, `req_${id}.json`);
        const resFile = path.join(batchDir, `res_${id}.json`);
        const logFile = path.join(batchDir, `unity_${id}.log`);

        await fsp.writeFile(reqFile, JSON.stringify({ action, args }, null, 2), "utf8");

        const cliArgs = [
            "-batchmode",
            "-quit",
            "-projectPath",
            this.projectRoot,
            "-executeMethod",
            "FxStudio.Editor.Mcp.IsoFxBatchmodeEntry.Execute",
            "-isofxRequestFile",
            reqFile,
            "-isofxResponseFile",
            resFile,
            "-logFile",
            logFile
        ];

        if (useNoGraphics) {
            cliArgs.unshift("-nographics");
        }

        try {
            const exitCode = await spawnAsync(unityExe, cliArgs, this.projectRoot, timeoutMs, signal);

            if (fs.existsSync(resFile)) {
                const raw = await fsp.readFile(resFile, "utf8");
                return JSON.parse(raw) as T;
            }

            const logTail = fs.existsSync(logFile)
                ? (await fsp.readFile(logFile, "utf8")).slice(-2500)
                : "";
            throw new Error(
                `Unity batchmode exited (${exitCode}) without producing response file '${resFile}'. Log tail:\n${logTail}`
            );
        } finally {
            await safeUnlink(reqFile);
            await safeUnlink(resFile);
        }
    }

    private buildOfflineErrorMessage(probeUrl: string, probeError: string | null): string {
        const detail = probeError ? ` Last probe error (${probeUrl}): ${probeError}.` : "";
        return (
            `Unity IsoFx Preview Daemon is not reachable for project '${this.projectRoot}'.${detail} ` +
            `Unity Editor daemon menu: FxStudio -> MCP -> Start Preview Daemon.`
        );
    }

    private serialized<T>(fn: () => Promise<T>): Promise<T> {
        const next = this.mutexChain.then(fn, fn);
        this.mutexChain = next.then(
            () => undefined,
            () => undefined
        );
        return next;
    }
}

function isInFlightJobStatus(status: string | undefined): boolean {
    if (!status) {
        return false;
    }

    const s = status.toLowerCase();
    return s === "queued" || s === "running" || s === "compiling" || s === "pending" || s === "reloading";
}

function isConnectionRefusedError(err: unknown): boolean {
    let current: unknown = err;
    for (let depth = 0; depth < 5 && current !== null && current !== undefined; depth++) {
        if (typeof current === "object") {
            const obj = current as { code?: unknown; cause?: unknown; message?: unknown };
            if (typeof obj.code === "string" && obj.code.toLowerCase() === "econnrefused") {
                return true;
            }

            if (typeof obj.message === "string" && obj.message.toLowerCase().includes("econnrefused")) {
                return true;
            }

            current = obj.cause;
            continue;
        }

        break;
    }

    return false;
}

function isProbeEditorReady(health: DaemonHealth | null): boolean {
    if (!health?.ok) {
        return false;
    }

    if (health.isCompiling || health.isAwaitingReload) {
        return false;
    }

    return health.isEditorReady !== false;
}

function resolveReloadTimeoutMs(): number {
    const raw = process.env.ISOFX_RELOAD_TIMEOUT_MS?.trim();
    if (raw && /^\d+$/.test(raw)) {
        const parsed = Number.parseInt(raw, 10);
        if (Number.isFinite(parsed) && parsed >= 10_000) {
            return parsed;
        }
    }

    return DEFAULT_DOMAIN_RELOAD_TIMEOUT_MS;
}

function resolveAuditWaitBudgetMs(reloadTimeoutMs: number): number {
    const raw = process.env.ISOFX_AUDIT_WAIT_MS?.trim();
    if (raw && /^\d+$/.test(raw)) {
        const parsed = Number.parseInt(raw, 10);
        if (Number.isFinite(parsed) && parsed >= 10_000) {
            return parsed;
        }
    }

    return Math.min(reloadTimeoutMs, AUDIT_WAIT_BUDGET_MS);
}

function normalizePathForCompare(p: string): string {
    const trimmed = p.trim();
    if (!trimmed) {
        return "";
    }

    const resolved = path.resolve(trimmed).replace(/([^:\\/])[\\/]+$/, "$1");
    return os.platform() === "win32" ? resolved.toLowerCase() : resolved;
}

function readProjectUnityVersion(projectRoot: string): string | null {
    const versionFile = path.join(projectRoot, "ProjectSettings", "ProjectVersion.txt");
    if (!fs.existsSync(versionFile)) {
        return null;
    }

    try {
        const content = fs.readFileSync(versionFile, "utf8");
        const match = /^m_EditorVersion:\s*(\S+)/m.exec(content);
        return match ? match[1].trim() : null;
    } catch {
        return null;
    }
}

function getUnityHubConfigDir(platform: NodeJS.Platform): string | null {
    if (platform === "win32") {
        const appData = process.env.APPDATA;
        return appData ? path.join(appData, "UnityHub") : null;
    }

    if (platform === "darwin") {
        return path.join(os.homedir(), "Library", "Application Support", "UnityHub");
    }

    return path.join(os.homedir(), ".config", "UnityHub");
}

function isExistingFile(filePath: string): boolean {
    try {
        return fs.statSync(filePath).isFile();
    } catch {
        return false;
    }
}

function expandEditorLocationCandidate(loc: string, platform: NodeJS.Platform): string[] {
    const trimmed = loc.trim();
    if (!trimmed) {
        return [];
    }

    if (platform === "win32") {
        return trimmed.toLowerCase().endsWith(".exe")
            ? [trimmed]
            : [path.join(trimmed, "Editor", "Unity.exe"), trimmed];
    }

    if (platform === "darwin") {
        if (trimmed.endsWith(".app")) {
            return [path.join(trimmed, "Contents", "MacOS", "Unity")];
        }

        return trimmed.endsWith("/Unity")
            ? [trimmed]
            : [path.join(trimmed, "Unity.app", "Contents", "MacOS", "Unity"), trimmed];
    }

    return trimmed.endsWith("/Unity")
        ? [trimmed]
        : [path.join(trimmed, "Editor", "Unity"), trimmed];
}

function readUnityHubSecondaryPath(hubDir: string): string | null {
    const file = path.join(hubDir, "secondaryInstallPath.json");
    if (!fs.existsSync(file)) {
        return null;
    }

    try {
        const parsed = JSON.parse(fs.readFileSync(file, "utf8")) as unknown;
        if (typeof parsed === "string" && parsed.trim()) {
            return parsed.trim();
        }

        if (parsed && typeof parsed === "object") {
            const obj = parsed as { path?: unknown; installPath?: unknown };
            const value = typeof obj.path === "string" ? obj.path : obj.installPath;
            if (typeof value === "string" && value.trim()) {
                return value.trim();
            }
        }
    } catch {
        // Ignore malformed Unity Hub config.
    }

    return null;
}

function readUnityHubEditorsV2(
    hubDir: string,
    editorVersion: string | null,
    platform: NodeJS.Platform
): string[] {
    const file = path.join(hubDir, "editors-v2.json");
    if (!fs.existsSync(file)) {
        return [];
    }

    const results: string[] = [];
    try {
        const parsed = JSON.parse(fs.readFileSync(file, "utf8")) as unknown;
        const rawEntries: Array<[string | null, unknown]> = [];

        if (parsed && typeof parsed === "object" && !Array.isArray(parsed)) {
            const dataField = (parsed as { data?: unknown }).data;
            if (Array.isArray(dataField)) {
                for (const item of dataField) {
                    rawEntries.push([null, item]);
                }
            } else {
                for (const [key, value] of Object.entries(parsed as Record<string, unknown>)) {
                    rawEntries.push([key, value]);
                }
            }
        } else if (Array.isArray(parsed)) {
            for (const item of parsed) {
                rawEntries.push([null, item]);
            }
        }

        for (const [key, entry] of rawEntries) {
            if (!entry || typeof entry !== "object") {
                continue;
            }

            const obj = entry as {
                version?: unknown;
                location?: unknown;
                path?: unknown;
                installPath?: unknown;
                editorPath?: unknown;
            };
            const entryVersion = typeof obj.version === "string" ? obj.version.trim() : key;
            if (editorVersion && entryVersion && entryVersion !== editorVersion) {
                continue;
            }

            const rawLocs: string[] = [];
            if (typeof obj.location === "string") {
                rawLocs.push(obj.location);
            } else if (Array.isArray(obj.location)) {
                for (const item of obj.location) {
                    if (typeof item === "string") {
                        rawLocs.push(item);
                    }
                }
            }

            for (const fallbackField of [obj.editorPath, obj.installPath, obj.path]) {
                if (typeof fallbackField === "string") {
                    rawLocs.push(fallbackField);
                }
            }

            for (const loc of rawLocs) {
                results.push(...expandEditorLocationCandidate(loc, platform));
            }
        }
    } catch {
        // Ignore malformed Unity Hub config.
    }

    return results;
}

function collectUnityEditorCandidates(editorVersion: string | null): string[] {
    const platform = os.platform();
    const candidates: string[] = [];
    const hubDir = getUnityHubConfigDir(platform);

    if (platform === "win32") {
        if (editorVersion) {
            candidates.push(
                path.join("L:\\Unity\\Editor", editorVersion, "Editor", "Unity.exe"),
                path.join("C:\\Program Files\\Unity\\Hub\\Editor", editorVersion, "Editor", "Unity.exe"),
                path.join("D:\\Unity\\Hub\\Editor", editorVersion, "Editor", "Unity.exe"),
                path.join("E:\\Unity\\Hub\\Editor", editorVersion, "Editor", "Unity.exe")
            );
        }

        if (hubDir) {
            const secondary = readUnityHubSecondaryPath(hubDir);
            if (secondary && editorVersion) {
                candidates.push(path.join(secondary, editorVersion, "Editor", "Unity.exe"));
            }

            candidates.push(...readUnityHubEditorsV2(hubDir, editorVersion, platform));
        }

        candidates.push("C:\\Program Files\\Unity\\Editor\\Unity.exe");
    } else if (platform === "darwin") {
        if (editorVersion) {
            candidates.push(
                path.join(
                    "/Applications/Unity/Hub/Editor",
                    editorVersion,
                    "Unity.app",
                    "Contents",
                    "MacOS",
                    "Unity"
                )
            );
        }

        if (hubDir) {
            candidates.push(...readUnityHubEditorsV2(hubDir, editorVersion, platform));
        }
    } else {
        if (editorVersion) {
            candidates.push(
                path.join(os.homedir(), "Unity", "Hub", "Editor", editorVersion, "Editor", "Unity")
            );
        }

        if (hubDir) {
            candidates.push(...readUnityHubEditorsV2(hubDir, editorVersion, platform));
        }

        candidates.push("/opt/unity/Editor/Unity");
    }

    return candidates;
}

function resolveUnityProjectRoot(explicit?: string): string {
    const candidates: string[] = [];
    if (explicit?.trim()) {
        candidates.push(path.resolve(explicit.trim()));
    }

    if (process.env.ISOFX_PROJECT_ROOT?.trim()) {
        candidates.push(path.resolve(process.env.ISOFX_PROJECT_ROOT.trim()));
    }

    candidates.push(process.cwd());
    const moduleDir = path.dirname(fileURLToPath(import.meta.url));
    candidates.push(moduleDir);

    for (const start of candidates) {
        let current = start;
        for (let depth = 0; depth < 8; depth++) {
            const hasAssets = fs.existsSync(path.join(current, "Assets"));
            const hasSettings = fs.existsSync(path.join(current, "ProjectSettings"));
            if (hasAssets && hasSettings) {
                return current;
            }

            const parent = path.dirname(current);
            if (parent === current) {
                break;
            }

            current = parent;
        }
    }

    throw new Error(
        "Unable to locate Unity Project Root containing 'Assets/' and 'ProjectSettings/'. " +
        "Set ISOFX_PROJECT_ROOT environment variable explicitly."
    );
}

function isPidAlive(pid: number | undefined): boolean {
    if (!pid || pid <= 0) {
        return false;
    }

    try {
        process.kill(pid, 0);
        return true;
    } catch {
        return false;
    }
}

function isAbortSignalError(err: unknown, signal?: AbortSignal): boolean {
    if (!signal?.aborted) {
        return false;
    }

    if (err instanceof Error) {
        const msg = err.message.toLowerCase();
        return msg.includes("abort");
    }

    return false;
}

function isTransientReloadNetworkError(err: unknown): boolean {
    if (err instanceof DaemonHttpError) {
        return err.statusCode === 503 || err.statusCode === 504;
    }

    const tokens = [
        "econnreset",
        "econnrefused",
        "epipe",
        "etimedout",
        "und_err_socket",
        "und_err_connect_timeout",
        "und_err_headers_timeout",
        "und_err_body_timeout",
        "fetch failed",
        "other side closed",
        "socket hang up",
        "socket closed",
        "terminated",
        "reloading",
        "aborterror"
    ];

    let current: unknown = err;
    for (let depth = 0; depth < 5 && current !== null && current !== undefined; depth++) {
        if (current instanceof Error) {
            const msg = `${current.name} ${current.message}`.toLowerCase();
            if (tokens.some(token => msg.includes(token))) {
                return true;
            }
        }

        if (typeof current === "object") {
            const obj = current as { code?: unknown; cause?: unknown };
            if (typeof obj.code === "string") {
                const code = obj.code.toLowerCase();
                if (tokens.some(token => code.includes(token))) {
                    return true;
                }
            }

            current = obj.cause;
            continue;
        }

        break;
    }

    return false;
}

async function tryReadJsonFile<T>(filePath: string): Promise<T | null> {
    if (!fs.existsSync(filePath)) {
        return null;
    }

    for (let attempt = 0; attempt < 3; attempt++) {
        try {
            const raw = await fsp.readFile(filePath, "utf8");
            if (raw.trim().length === 0) {
                return null;
            }

            return JSON.parse(raw) as T;
        } catch {
            if (attempt < 2) {
                await delay(15);
            }
        }
    }

    return null;
}

async function readRecentEditorLogCompileErrors(): Promise<string[]> {
    const logPath = getUnityEditorLogPath();
    if (!logPath || !fs.existsSync(logPath)) {
        return [];
    }

    try {
        const stat = await fsp.stat(logPath);
        const readBytes = Math.min(stat.size, 128 * 1024);
        const handle = await fsp.open(logPath, "r");
        try {
            const buf = Buffer.alloc(readBytes);
            await handle.read(buf, 0, readBytes, stat.size - readBytes);
            const text = buf.toString("utf8");
            const lines = text.split(/\r?\n/);

            let lastCompileStartIdx = -1;
            let lastSuccessMarkerIdx = -1;

            for (let i = 0; i < lines.length; i++) {
                const line = lines[i];
                if (
                    line.includes("- Starting manual script compilation") ||
                    line.includes("- Starting script compilation") ||
                    line.includes("Refresh: detecting if any assets need to be imported") ||
                    line.includes("-----CompilerOutput:")
                ) {
                    lastCompileStartIdx = i;
                }

                if (
                    line.includes("Mono: successfully reloaded assembly") ||
                    line.includes("Domain Reload Profiling") ||
                    line.includes("Reloading assemblies") ||
                    line.includes("Exiting batchmode successfully")
                ) {
                    lastSuccessMarkerIdx = i;
                }
            }

            if (lastSuccessMarkerIdx > lastCompileStartIdx) {
                return [];
            }

            const scanFrom = Math.max(0, lastCompileStartIdx);
            const csErrors: string[] = [];
            for (let i = scanFrom; i < lines.length; i++) {
                const line = lines[i];
                if (/\(\d+,\d+\):\s*error\s+CS\d+/i.test(line)) {
                    csErrors.push(line.trim());
                }
            }

            return csErrors.slice(-25);
        } finally {
            await handle.close();
        }
    } catch {
        return [];
    }
}

function getUnityEditorLogPath(): string | null {
    const platform = os.platform();
    if (platform === "win32") {
        const localAppData = process.env.LOCALAPPDATA;
        return localAppData ? path.join(localAppData, "Unity", "Editor", "Editor.log") : null;
    }

    if (platform === "darwin") {
        return path.join(os.homedir(), "Library", "Logs", "Unity", "Editor.log");
    }

    return path.join(os.homedir(), ".config", "unity3d", "Editor.log");
}

function spawnAsync(
    exe: string,
    args: string[],
    cwd: string,
    timeoutMs: number,
    signal?: AbortSignal
): Promise<number> {
    return new Promise((resolve, reject) => {
        if (signal?.aborted) {
            reject(new Error("Unity batchmode aborted."));
            return;
        }

        const child = spawn(exe, args, { cwd, windowsHide: true });
        const timer = setTimeout(() => {
            child.kill();
            reject(new Error(`Unity batchmode timed out after ${timeoutMs / 1000}s.`));
        }, timeoutMs);

        const onAbort = () => {
            clearTimeout(timer);
            child.kill();
            reject(new Error("Unity batchmode aborted."));
        };

        signal?.addEventListener("abort", onAbort, { once: true });

        child.on("error", err => {
            clearTimeout(timer);
            signal?.removeEventListener("abort", onAbort);
            reject(err);
        });

        child.on("close", code => {
            clearTimeout(timer);
            signal?.removeEventListener("abort", onAbort);
            resolve(code ?? -1);
        });
    });
}

async function safeUnlink(filePath: string): Promise<void> {
    try {
        if (fs.existsSync(filePath)) {
            await fsp.unlink(filePath);
        }
    } catch {
        // Ignore temp file cleanup errors.
    }
}

function throwIfAborted(signal?: AbortSignal): void {
    if (signal?.aborted) {
        throw new Error("Operation aborted by MCP client.");
    }
}

function delay(ms: number, signal?: AbortSignal): Promise<void> {
    if (!signal) {
        return new Promise(resolve => setTimeout(resolve, ms));
    }

    if (signal.aborted) {
        return Promise.reject(new Error("Operation aborted by MCP client."));
    }

    return new Promise((resolve, reject) => {
        const onAbort = () => {
            clearTimeout(timer);
            reject(new Error("Operation aborted by MCP client."));
        };
        const timer = setTimeout(() => {
            signal.removeEventListener("abort", onAbort);
            resolve();
        }, ms);
        signal.addEventListener("abort", onAbort, { once: true });
    });
}
