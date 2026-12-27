import type {
    AuditIssue,
    AuditReportResponse,
    CaptureResponse,
    FxStatusSnapshot,
    GetFxStatusResponse,
    SyncCustomAssetsResponse,
    WriteFxAssetsBatchResponse
} from "./types.js";

export type DetailMode = "compact" | "full";

const MAX_ISSUES_PER_FX_BATCH = 12;
const MAX_ISSUES_SINGLE_FX = 40;
const MAX_COMPILER_ERRORS = 20;

const DEFINITIONS_MARKER = "Assets/External/FxStudio/Definitions/";

function stripUndefined<T extends Record<string, unknown>>(obj: T): Partial<T> {
    const out: Record<string, unknown> = {};
    for (const [k, v] of Object.entries(obj)) {
        if (v === undefined || v === null) {
            continue;
        }
        if (Array.isArray(v) && v.length === 0) {
            continue;
        }
        out[k] = v;
    }
    return out as Partial<T>;
}

function roundNum(val: unknown, digits = 3): unknown {
    if (typeof val !== "number" || !Number.isFinite(val)) {
        return val;
    }
    const factor = 10 ** digits;
    return Math.round(val * factor) / factor;
}

function roundArray(arr: unknown, digits = 3): unknown {
    if (!Array.isArray(arr)) {
        return arr;
    }
    return arr.map(item => roundNum(item, digits));
}

export function shortenAssetPath(rawPath: string | undefined): string {
    if (!rawPath) {
        return "";
    }
    let norm = rawPath.replace(/\\/g, "/").trim();
    // Strip trailing ":line" or ":line:col" emitted by some Unity audit records so dedupe keys match.
    norm = norm.replace(/:\d+(?::\d+)?$/, "");
    const markerIdx = norm.toLowerCase().indexOf(DEFINITIONS_MARKER.toLowerCase());
    if (markerIdx >= 0) {
        return norm.slice(markerIdx + DEFINITIONS_MARKER.length);
    }
    const assetsIdx = norm.toLowerCase().indexOf("assets/");
    if (assetsIdx >= 0) {
        return norm.slice(assetsIdx);
    }
    return norm;
}

interface CompactIssue {
    sev: string;
    code: string;
    file?: string;
    line?: number;
    track?: string;
    t?: number;
    msg: string;
    fix?: string;
    count?: number;
}

function normalizeRawIssue(raw: Record<string, unknown>): CompactIssue | null {
    const code = typeof raw.code === "string" ? raw.code : "";
    const msg = typeof raw.message === "string" ? raw.message.trim() : "";
    if (!code && !msg) {
        return null;
    }

    const sev = typeof raw.severity === "string" ? raw.severity : "Error";
    const fileRaw =
        (typeof raw.filePath === "string" && raw.filePath) ||
        (typeof raw.sourceFile === "string" && raw.sourceFile) ||
        "";
    const file = shortenAssetPath(fileRaw);
    const lineFromPath = /:\d+(?::\d+)?$/.exec(fileRaw)?.[0];
    const parsedLineFromPath = lineFromPath ? Number.parseInt(lineFromPath.slice(1), 10) : 0;
    const line =
        typeof raw.line === "number" && raw.line > 0
            ? raw.line
            : parsedLineFromPath > 0
              ? parsedLineFromPath
              : undefined;
    const track =
        (typeof raw.trackName === "string" && raw.trackName) ||
        (typeof raw.trackTag === "string" && raw.trackTag) ||
        undefined;
    const t = typeof raw.timestamp === "number" && raw.timestamp >= 0 ? (roundNum(raw.timestamp, 3) as number) : undefined;
    const fix = typeof raw.fixHint === "string" && raw.fixHint.trim() ? raw.fixHint.trim() : undefined;

    const item: CompactIssue = { sev, code, msg };
    if (file) item.file = file;
    if (line !== undefined) item.line = line;
    if (track) item.track = track;
    if (t !== undefined) item.t = t;
    if (fix && !msg.includes(fix)) item.fix = fix;
    return item;
}

function collectAndDedupeIssues(
    report: Record<string, unknown>,
    maxItems: number
): {
    issues: CompactIssue[];
    totalUnique: number;
    totalRaw: number;
    omitted: number;
    errorCount: number;
    warningCount: number;
    byCode: Record<string, number>;
} {
    const sources: unknown[] = [];
    const seenSourceRefs = new Set<unknown>();
    const pushArray = (val: unknown) => {
        if (Array.isArray(val) && !seenSourceRefs.has(val)) {
            seenSourceRefs.add(val);
            sources.push(...val);
        }
    };

    const fxStatus = report.fxStatus as Record<string, unknown> | undefined;
    const hv = fxStatus?.healthVerdict as Record<string, unknown> | undefined;

    // Collect across all redundant locations Unity emits, then deduplicate once.
    pushArray(report.issues);
    pushArray(report.errors);
    pushArray(report.warnings);
    pushArray(report.advisories);
    if (hv) {
        pushArray(hv.errors);
        pushArray(hv.warnings);
        pushArray(hv.advisories);
        pushArray(hv.topActionableFixes);
    }

    const byKey = new Map<string, CompactIssue>();
    const byCode: Record<string, number> = {};
    let errorCount = 0;
    let warningCount = 0;

    // Guard against duplicate copies coming from errors[] + issues[] + healthVerdict.errors[].
    const exactSeen = new Set<string>();
    const groupedSeen = new Map<string, CompactIssue>();

    for (const rawEntry of sources) {
        if (!rawEntry || typeof rawEntry !== "object") {
            continue;
        }
        const norm = normalizeRawIssue(rawEntry as Record<string, unknown>);
        if (!norm) {
            continue;
        }
        const exactKey = `${norm.sev}|${norm.code}|${norm.file ?? ""}|${norm.line ?? 0}|${norm.msg}`;
        if (exactSeen.has(exactKey)) {
            continue;
        }
        exactSeen.add(exactKey);

        byCode[norm.code] = (byCode[norm.code] ?? 0) + 1;
        const sevLower = norm.sev.toLowerCase();
        if (sevLower === "error") {
            errorCount++;
        } else if (sevLower === "warning" || sevLower === "advisory") {
            warningCount++;
        }

        // Collapse repeated identical (sev, code, file, msg) across bundle sections / lines.
        const groupKey = `${norm.sev}|${norm.code}|${norm.file ?? ""}|${norm.msg}`;
        const existing = groupedSeen.get(groupKey);
        if (existing) {
            existing.count = (existing.count ?? 1) + 1;
            continue;
        }
        groupedSeen.set(groupKey, norm);
        byKey.set(groupKey, norm);
    }

    const allUnique = Array.from(byKey.values());
    allUnique.sort((a, b) => {
        const rank = (s: string) => (s.toLowerCase() === "error" ? 0 : s.toLowerCase() === "warning" ? 1 : 2);
        return rank(a.sev) - rank(b.sev);
    });

    const sliced = allUnique.slice(0, maxItems);
    return {
        issues: sliced,
        totalUnique: allUnique.length,
        totalRaw: exactSeen.size,
        omitted: Math.max(0, allUnique.length - sliced.length),
        errorCount,
        warningCount,
        byCode
    };
}

function compactFxStatusSnapshot(fxStatus: FxStatusSnapshot | Record<string, unknown> | undefined): Record<string, unknown> | undefined {
    if (!fxStatus || typeof fxStatus !== "object") {
        return undefined;
    }

    const s = fxStatus as Record<string, unknown>;
    const hv = s.healthVerdict as Record<string, unknown> | undefined;
    const meta = s.metadata as Record<string, unknown> | undefined;
    const custom = s.customAssets as Record<string, unknown> | undefined;
    const budget = s.budgetUtilization as Record<string, Record<string, unknown>> | undefined;
    const spatial = s.spatialAndFraming as Record<string, unknown> | undefined;
    const visual = s.visualHealth as Record<string, unknown> | undefined;
    const tracksRaw = Array.isArray(s.tracks) ? (s.tracks as Array<Record<string, unknown>>) : [];
    const actsRaw = Array.isArray(s.acts) ? (s.acts as Array<Record<string, unknown>>) : [];
    const parity = s.runtimeParity as Record<string, unknown> | undefined;

    const out: Record<string, unknown> = {};
    if (hv) {
        out.verdict = stripUndefined({
            status: hv.status,
            errors: hv.errorCount,
            warnings: hv.warningCount,
            advisories: hv.advisoryCount
        });
    }

    if (meta) {
        out.meta = stripUndefined({
            fxId: meta.fxId,
            cls: meta.className,
            cat: meta.category,
            tier: meta.budgetTier,
            mode: meta.executionMode,
            dur: roundNum(meta.effectiveTotalDuration ?? meta.duration, 3),
            loop: meta.isLooping || undefined,
            stage: meta.previewStage !== "Auto" ? meta.previewStage : undefined,
            framing: meta.previewFraming !== "Auto" ? meta.previewFraming : undefined
        });
    }

    if (custom) {
        const shaders = Array.isArray(custom.shaders) ? (custom.shaders as Array<Record<string, unknown>>) : [];
        const problemShaders = shaders
            .filter(sh => {
                const errs = Array.isArray(sh.errors) ? sh.errors.length : 0;
                const warns = Array.isArray(sh.warnings) ? sh.warnings.length : 0;
                return sh.compiledOk === false || sh.isStale === true || sh.inCatalog === false || errs > 0 || warns > 0;
            })
            .map(sh =>
                stripUndefined({
                    id: sh.customShaderId,
                    ok: sh.compiledOk,
                    stale: sh.isStale || undefined,
                    inCatalog: sh.inCatalog === false ? false : undefined,
                    errors: Array.isArray(sh.errors) && sh.errors.length > 0 ? sh.errors.slice(0, 5) : undefined,
                    warnings: Array.isArray(sh.warnings) && sh.warnings.length > 0 ? sh.warnings.slice(0, 5) : undefined
                })
            );

        const includes = Array.isArray(custom.includes) ? (custom.includes as Array<Record<string, unknown>>) : [];
        const badIncludes = includes
            .filter(inc => inc.valid === false || (Array.isArray(inc.errors) && inc.errors.length > 0))
            .map(inc => stripUndefined({ path: shortenAssetPath(String(inc.assetPath ?? "")), errors: inc.errors }));

        const svgs = Array.isArray(custom.svgs) ? (custom.svgs as Array<Record<string, unknown>>) : [];
        const badSvgs = svgs.filter(svg => svg.valid === false || svg.isStale === true);

        const shapes = Array.isArray(custom.shapes2D) ? (custom.shapes2D as Array<Record<string, unknown>>) : [];
        const meshes = Array.isArray(custom.meshes3D) ? (custom.meshes3D as Array<Record<string, unknown>>) : [];
        const badMeshes = meshes
            .filter(m => m.hasAnyError === true || m.hasAnyIssue === true)
            .map(m =>
                stripUndefined({
                    name: m.name,
                    v: m.vertices,
                    t: m.triangles,
                    degen: m.degenerateTriangleCount || undefined,
                    normalAnomaly: m.hasNormalAnomaly || undefined,
                    closedInv: m.isClosedInverted || undefined,
                    tangled: m.hasTangledSpine || undefined,
                    blob: m.hasBlobSilhouette || undefined,
                    uvStretch: m.hasUvStretch || undefined
                })
            );

        out.assets = stripUndefined({
            shaders: problemShaders.length > 0 ? problemShaders : { total: shaders.length, allOk: true },
            badIncludes: badIncludes.length > 0 ? badIncludes : undefined,
            badSvgs: badSvgs.length > 0 ? badSvgs.length : undefined,
            shapes2D: shapes.length || undefined,
            meshes3D: meshes.length || undefined,
            meshIssues: badMeshes.length > 0 ? badMeshes : undefined
        });
    }

    if (budget) {
        const pressure: Record<string, unknown> = {};
        let exceededCount = 0;
        for (const [k, v] of Object.entries(budget)) {
            if (!v || typeof v !== "object") continue;
            const exceeded = Boolean(v.exceeded);
            const util = typeof v.utilizationPercent === "number" ? v.utilizationPercent : 0;
            if (exceeded) exceededCount++;
            if (exceeded || util >= 75) {
                pressure[k] = exceeded
                    ? { actual: roundNum(v.actual, 3), limit: roundNum(v.limit, 3), exceeded: true }
                    : { actual: roundNum(v.actual, 3), limit: roundNum(v.limit, 3), pct: roundNum(util, 1) };
            }
        }
        out.budget =
            Object.keys(pressure).length > 0
                ? pressure
                : { allWithinBudget: true, exceededCount };
    }

    if (spatial && spatial.hasValidBounds) {
        out.spatial = stripUndefined({
            size: roundArray(spatial.boundsSize, 2),
            r: roundNum(spatial.boundsRadius, 2),
            camDist: roundNum(spatial.appliedCameraDistance, 2),
            cov: roundNum(spatial.peakViewportCoverage, 3),
            framing: spatial.framingStatus !== "Fit" ? spatial.framingStatus : undefined,
            offscreen: (spatial.offscreenTrackCount as number) > 0 ? spatial.offscreenTracks : undefined
        });
    }

    if (visual) {
        const ov = visual.overdraw as Record<string, unknown> | undefined;
        const cont = visual.continuity as Record<string, unknown> | undefined;
        const issuesOnly = stripUndefined({
            deadFrames: (visual.deadFrameCount as number) > 0 ? visual.deadFrameCount : undefined,
            overdrawPeak: ov?.peakHardLayers ? roundNum(ov.peakHardLayers, 2) : undefined,
            overdrawP95: ov?.p95HardLayers ? roundNum(ov.p95HardLayers, 2) : undefined,
            abruptPops: (cont?.abruptPopCount as number) > 0 ? cont?.abruptPopCount : undefined,
            flickers: (cont?.flickerCount as number) > 0 ? cont?.flickerCount : undefined,
            zFights: (cont?.zFightPairCount as number) > 0 ? cont?.zFightPairCount : undefined,
            teleports: (cont?.teleportDiscontinuityCount as number) > 0 ? cont?.teleportDiscontinuityCount : undefined
        });
        if (Object.keys(issuesOnly).length > 0) {
            out.visual = issuesOnly;
        }
    }

    if (actsRaw.length > 0) {
        out.acts = actsRaw.map(a =>
            stripUndefined({
                i: a.index,
                preset: a.preset,
                hit: roundNum(a.hitTimestamp, 3),
                pAtHit: a.particleCountAtHit
            })
        );
    }

    if (tracksRaw.length > 0) {
        out.tracks = tracksRaw.map(t =>
            stripUndefined({
                tag: t.tag,
                name: t.name,
                kind: t.kind,
                shader: t.customShaderId || t.recipeId || undefined,
                blend: t.blendMode !== "Auto" ? t.blendMode : undefined,
                win: [roundNum(t.startTime, 3), roundNum(t.endTime, 3)],
                peakP: (t.peakParticles as number) > 0 ? t.peakParticles : undefined,
                off: (t.offscreenFrames as number) > 0 ? t.offscreenFrames : undefined,
                clip: t.isClippingFloor ? true : undefined,
                pop: t.hasAbruptPop ? true : undefined,
                line: t.sourceLine || undefined
            })
        );
    }

    if (parity) {
        const clean =
            parity.compiledOk === true &&
            parity.trackCountDelta === 0 &&
            parity.bakeCompatible === true &&
            (!Array.isArray(parity.bakeWarnings) || parity.bakeWarnings.length === 0);
        out.parity = clean
            ? { ok: true, tracks: parity.runtimeTrackCount }
            : stripUndefined({
                  ok: parity.compiledOk,
                  previewTracks: parity.previewTrackCount,
                  runtimeTracks: parity.runtimeTrackCount,
                  delta: parity.trackCountDelta,
                  bakeOk: parity.bakeCompatible,
                  bakeWarnings: parity.bakeWarnings
              });
    }

    return out;
}

export function compactAuditReport(
    report: AuditReportResponse,
    detail: DetailMode = "compact"
): Record<string, unknown> | AuditReportResponse {
    if (detail === "full") {
        return report;
    }

    if (Array.isArray(report.reports)) {
        let passedCount = 0;
        let failedCount = 0;
        let totalErrors = 0;
        let totalWarnings = 0;
        const globalByCode: Record<string, number> = {};

        const compactReports = report.reports.map(sub => {
            const subObj = sub as unknown as Record<string, unknown>;
            const collected = collectAndDedupeIssues(subObj, MAX_ISSUES_PER_FX_BATCH);
            const passed = Boolean(sub.passed) && collected.errorCount === 0;
            if (passed) passedCount++;
            else failedCount++;

            totalErrors += collected.errorCount;
            totalWarnings += collected.warningCount;
            for (const [code, cnt] of Object.entries(collected.byCode)) {
                globalByCode[code] = (globalByCode[code] ?? 0) + cnt;
            }

            const metrics = (sub.metrics ?? {}) as Record<string, unknown>;
            if (passed && collected.warningCount === 0) {
                return stripUndefined({
                    fxId: sub.fxId,
                    ok: true,
                    dur: roundNum(metrics.effectiveTotalDuration ?? metrics.duration, 2),
                    emit: metrics.emitterCount || undefined,
                    peakP: metrics.peakAliveParticles || undefined,
                    dc: metrics.estimatedDrawCalls || undefined,
                    ov95: metrics.p95HardOverdrawLayers ? roundNum(metrics.p95HardOverdrawLayers, 1) : undefined,
                    r: metrics.boundsRadius ? roundNum(metrics.boundsRadius, 2) : undefined
                });
            }

            const compErrs = Array.isArray(sub.compilerErrors) && sub.compilerErrors.length > 0
                ? sub.compilerErrors.slice(0, MAX_COMPILER_ERRORS)
                : undefined;

            return stripUndefined({
                fxId: sub.fxId,
                ok: passed,
                errCount: collected.errorCount,
                warnCount: collected.warningCount || undefined,
                compilerErrors: compErrs,
                issues: collected.issues,
                omittedIssues: collected.omitted || undefined
            });
        });

        // Sort failing/warning FX first so the agent sees problems immediately.
        compactReports.sort((a, b) => Number(Boolean(a.ok)) - Number(Boolean(b.ok)));

        return stripUndefined({
            status: report.status,
            fxId: report.fxId,
            passed: report.passed,
            jobId: report.jobId,
            error: report.error,
            summary: {
                total: report.reports.length,
                passed: passedCount,
                failed: failedCount,
                errorCount: totalErrors,
                warningCount: totalWarnings,
                byCode: globalByCode
            },
            reports: compactReports
        });
    }

    const repObj = report as unknown as Record<string, unknown>;
    const collected = collectAndDedupeIssues(repObj, MAX_ISSUES_SINGLE_FX);
    const m = (report.metrics ?? {}) as Record<string, unknown>;
    const compactMetrics = report.passed || (m.duration as number) > 0
        ? stripUndefined({
              dur: roundNum(m.effectiveTotalDuration ?? m.duration, 3),
              loop: m.isLooping || undefined,
              emit: m.emitterCount,
              peakP: m.peakAliveParticles,
              dc: m.estimatedDrawCalls,
              minY: roundNum(m.minY, 3),
              maxY: roundNum(m.maxY, 3),
              r: roundNum(m.boundsRadius, 3),
              ovPeak: roundNum(m.peakHardOverdrawLayers, 2),
              ov95: roundNum(m.p95HardOverdrawLayers, 2),
              cov: roundNum(m.peakCoverageRatio, 3),
              shapes: m.customShape2DCount || undefined,
              meshes: m.customMesh3DCount || undefined,
              verts: m.totalCustomMeshVertices || undefined,
              tris: m.totalCustomMeshTriangles || undefined,
              runtimeOk: m.runtimeBranchCompiledOk
          })
        : undefined;

    return stripUndefined({
        status: report.status,
        jobId: report.jobId,
        fxId: report.fxId,
        passed: report.passed,
        error: report.error,
        errorCount: collected.errorCount,
        warningCount: collected.warningCount || undefined,
        compilerErrors:
            Array.isArray(report.compilerErrors) && report.compilerErrors.length > 0
                ? report.compilerErrors.slice(0, MAX_COMPILER_ERRORS)
                : undefined,
        issues: collected.issues.length > 0 ? collected.issues : undefined,
        omittedIssues: collected.omitted || undefined,
        metrics: compactMetrics,
        fxStatus: compactFxStatusSnapshot(report.fxStatus)
    });
}

export function compactGetFxStatus(
    res: GetFxStatusResponse,
    detail: DetailMode = "compact"
): Record<string, unknown> | GetFxStatusResponse {
    if (detail === "full") {
        return res;
    }

    const resObj = res as unknown as Record<string, unknown>;
    const daemonRaw = (res.daemon ?? (resObj.data as Record<string, unknown> | undefined)?.daemon) as
        | Record<string, unknown>
        | undefined;
    const daemon = daemonRaw
        ? stripUndefined({
              status: daemonRaw.status,
              port: daemonRaw.port,
              unity: daemonRaw.unityVersion,
              compiling: daemonRaw.isCompiling || undefined,
              reloading: daemonRaw.isAwaitingReload || undefined,
              compileFailed: daemonRaw.lastCompileFailed || undefined,
              auditProfile: daemonRaw.auditProfile,
              compilerErrors:
                  Array.isArray(daemonRaw.compilerErrors) && daemonRaw.compilerErrors.length > 0
                      ? daemonRaw.compilerErrors.slice(0, MAX_COMPILER_ERRORS)
                      : undefined
          })
        : undefined;

    const defsRaw = Array.isArray(res.definitions) ? res.definitions : undefined;
    if (defsRaw && !res.fxId) {
        return stripUndefined({
            ok: res.success,
            daemon,
            count: res.definitionCount ?? defsRaw.length,
            definitions: defsRaw.map(d =>
                stripUndefined({
                    id: d.fxId,
                    cls: d.className,
                    cat: d.category,
                    tier: d.budgetTier,
                    mode: d.executionMode,
                    dur: roundNum(d.duration, 2),
                    loop: d.isLooping || undefined
                })
            ),
            error: res.error
        });
    }

    const collected = collectAndDedupeIssues(resObj, MAX_ISSUES_SINGLE_FX);
    return stripUndefined({
        ok: res.success,
        fxId: res.fxId,
        cls: res.className,
        sim: res.includeSimMetrics || undefined,
        passed: res.passed,
        daemon,
        errorCount: collected.errorCount || undefined,
        warningCount: collected.warningCount || undefined,
        issues: collected.issues.length > 0 ? collected.issues : undefined,
        omittedIssues: collected.omitted || undefined,
        fxStatus: compactFxStatusSnapshot(res.fxStatus),
        error: res.error
    });
}

export function compactSyncCustomAssets(
    res: SyncCustomAssetsResponse,
    detail: DetailMode = "compact"
): Record<string, unknown> | SyncCustomAssetsResponse {
    if (detail === "full") {
        return res;
    }

    const folders = Array.isArray(res.folders) ? res.folders : [];
    const issueFolders = folders
        .filter(f => {
            const errs = Array.isArray(f.errors) ? f.errors.length : 0;
            const warns = Array.isArray(f.warnings) ? f.warnings.length : 0;
            return f.success === false || errs > 0 || warns > 0 || (f.staleCount as number) > 0;
        })
        .map(f =>
            stripUndefined({
                folder: f.fxClassName ?? f.folderName ?? f.folder,
                ok: f.success,
                compiled: f.compiledShaders,
                stale: f.staleCount || undefined,
                errors: Array.isArray(f.errors) && f.errors.length > 0 ? f.errors.slice(0, 10) : undefined,
                warnings: Array.isArray(f.warnings) && f.warnings.length > 0 ? f.warnings.slice(0, 10) : undefined
            })
        );

    const errors = Array.isArray(res.errors) ? res.errors : [];
    const warnings = Array.isArray(res.warnings) ? res.warnings : [];

    return stripUndefined({
        success: res.success,
        syncedFolders: res.syncedFolders,
        syncedSvgs: res.syncedSvgs,
        compiledShaders: res.compiledShaders,
        isCompiling: res.isCompiling || undefined,
        errorCount: errors.length || undefined,
        warningCount: warnings.length || undefined,
        errors: errors.length > 0 ? errors.slice(0, MAX_ISSUES_SINGLE_FX) : undefined,
        omittedErrors: errors.length > MAX_ISSUES_SINGLE_FX ? errors.length - MAX_ISSUES_SINGLE_FX : undefined,
        warnings: warnings.length > 0 ? warnings.slice(0, 20) : undefined,
        omittedWarnings: warnings.length > 20 ? warnings.length - 20 : undefined,
        issueFolders: issueFolders.length > 0 ? issueFolders : undefined,
        error: res.error
    });
}

export function compactWriteBatchResponse(
    res: WriteFxAssetsBatchResponse,
    detail: DetailMode = "compact"
): Record<string, unknown> | WriteFxAssetsBatchResponse {
    if (detail === "full") {
        return res;
    }

    const shaders = Array.isArray(res.shaders) ? res.shaders : [];
    const badShaders = shaders
        .filter(sh => {
            const errs = Array.isArray(sh.errors) ? sh.errors.length : 0;
            const warns = Array.isArray(sh.warnings) ? sh.warnings.length : 0;
            return sh.compiledOk === false || errs > 0 || warns > 0;
        })
        .map(sh =>
            stripUndefined({
                id: sh.customShaderId ?? sh.shaderName,
                ok: sh.compiledOk,
                errors: Array.isArray(sh.errors) && sh.errors.length > 0 ? sh.errors.slice(0, 8) : undefined,
                warnings: Array.isArray(sh.warnings) && sh.warnings.length > 0 ? sh.warnings.slice(0, 8) : undefined
            })
        );

    const staticIssues = Array.isArray(res.staticIssues)
        ? res.staticIssues
              .map(i => normalizeRawIssue(i))
              .filter((x): x is CompactIssue => x !== null)
              .slice(0, MAX_ISSUES_SINGLE_FX)
        : undefined;

    return stripUndefined({
        success: res.success,
        fxClassName: res.fxClassName,
        writtenCount: res.writtenCount,
        syncedSvgs: res.syncedSvgs || undefined,
        compiledShaders: res.compiledShaders,
        catalogUpdated: res.catalogUpdated,
        staticAuditPassed: res.staticAuditPassed,
        staticIssues,
        shaderIssues: badShaders.length > 0 ? badShaders : undefined,
        errors: Array.isArray(res.errors) && res.errors.length > 0 ? res.errors.slice(0, 20) : undefined,
        warnings: Array.isArray(res.warnings) && res.warnings.length > 0 ? res.warnings.slice(0, 20) : undefined,
        refreshTriggered: res.refreshTriggered || undefined,
        isCompiling: res.isCompiling || undefined,
        error: res.error
    });
}

export function compactCaptureTelemetry(
    res: CaptureResponse,
    detail: DetailMode = "compact"
): Record<string, unknown> {
    if (detail === "full") {
        return res;
    }

    const tracks = Array.isArray(res.tracks)
        ? res.tracks.map(t =>
              stripUndefined({
                  tag: t.tag,
                  name: t.name,
                  kind: t.kind,
                  vis: t.visibleFrames,
                  off: (t.offscreenFrames as number) > 0 ? t.offscreenFrames : undefined,
                  clip: t.isClippingFloor ? true : undefined,
                  bbox: Array.isArray(t.screenBBoxNorm) ? roundArray(t.screenBBoxNorm, 2) : undefined
              })
          )
        : undefined;

    const anomalies = Array.isArray(res.anomalies)
        ? res.anomalies.slice(0, 20).map(a =>
              stripUndefined({
                  code: a.code,
                  track: a.trackTag ?? a.trackName,
                  t: roundNum(a.timestamp, 3),
                  val: roundNum(a.value, 3),
                  msg: a.message
              })
          )
        : undefined;

    const extra = res.extraMetadata as Record<string, unknown> | undefined;
    return stripUndefined({
        success: res.success,
        action: res.action,
        fxId: res.fxId,
        filePath: res.filePath,
        size: [res.width, res.height],
        perspective: res.perspective,
        mode: res.diagnosticMode,
        lighting: res.lighting,
        seed: res.seed,
        dur: roundNum(res.duration, 3),
        frames: res.frameCount,
        camDist: roundNum(res.appliedCameraDistance, 2),
        aliveParticles: extra?.aliveParticles,
        boundsSize: roundArray(extra?.boundsSize, 2),
        diagnosticQuadPath: res.diagnosticQuadPath,
        telemetryJsonPath: res.telemetryJsonPath,
        tracks,
        anomalies,
        error: res.error
    });
}
