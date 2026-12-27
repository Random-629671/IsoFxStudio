import assert from "node:assert/strict";
import fs from "node:fs";
import fsp from "node:fs/promises";
import http from "node:http";
import os from "node:os";
import path from "node:path";
import { UnityBridge } from "./unityBridge.js";

const VALID_PNG_BYTES = Buffer.from([
    0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a,
    0x00, 0x00, 0x00, 0x0d, 0x49, 0x48, 0x44, 0x52,
    0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
    0x08, 0x06, 0x00, 0x00, 0x00, 0x1f, 0x15, 0xc4,
    0x89, 0x00, 0x00, 0x00, 0x0a, 0x49, 0x44, 0x41,
    0x54, 0x78, 0x9c, 0x63, 0x00, 0x01, 0x00, 0x00,
    0x05, 0x00, 0x01, 0x0d, 0x0a, 0x2d, 0xb4, 0x00,
    0x00, 0x00, 0x00, 0x49, 0x45, 0x4e, 0x44, 0xae,
    0x42, 0x60, 0x82
]);

interface CliOptions {
    mode: "mock" | "live";
    cycles: number;
}

function parseCliOptions(argv: string[]): CliOptions {
    let mode: "mock" | "live" = "mock";
    let cycles = 200;

    for (let i = 0; i < argv.length; i++) {
        const arg = argv[i];
        if (arg === "--live") {
            mode = "live";
        } else if (arg === "--mock") {
            mode = "mock";
        } else if (arg === "--cycles" && i + 1 < argv.length) {
            const parsed = Number.parseInt(argv[i + 1], 10);
            if (!Number.isFinite(parsed) || parsed <= 0) {
                throw new Error(`Invalid --cycles value: ${argv[i + 1]}`);
            }

            cycles = parsed;
            i++;
        }
    }

    return { mode, cycles };
}

async function runMockStressTest(cycles: number): Promise<void> {
    const tempRoot = await fsp.mkdtemp(path.join(os.tmpdir(), "isofx_mock_stress_"));
    const assetsDir = path.join(tempRoot, "Assets", "External", "FxStudio", "Definitions");
    const settingsDir = path.join(tempRoot, "ProjectSettings");
    const stateDir = path.join(tempRoot, ".isofx");
    const jobsDir = path.join(stateDir, "jobs");
    const rendersDir = path.join(stateDir, "renders");

    await fsp.mkdir(assetsDir, { recursive: true });
    await fsp.mkdir(settingsDir, { recursive: true });
    await fsp.mkdir(jobsDir, { recursive: true });
    await fsp.mkdir(rendersDir, { recursive: true });

    const probeCsPath = path.join(assetsDir, "_MockStressFx.cs");

    let isCompiling = false;
    let isAwaitingReload = false;
    let lastCompileFailed = false;
    let compilerErrors: string[] = [];
    let simulateReloadDrop = false;
    let simulateEmpty200CaptureOnce = true;
    let inFlightCaptures = 0;
    let maxConcurrentCaptures = 0;

    const writeDaemonState = (status: string, port: number) => {
        fs.writeFileSync(
            path.join(stateDir, "daemon-state.json"),
            JSON.stringify({
                status,
                port,
                url: `http://127.0.0.1:${port}`,
                pid: process.pid,
                unityVersion: "6000.3.26f1-mock",
                projectRoot: tempRoot,
                rendersDir,
                updatedAtUtc: new Date().toISOString()
            }),
            "utf8"
        );
    };

    const writeCompileStatus = (status: string, pendingJobId = "", errors: string[] = []) => {
        fs.writeFileSync(
            path.join(stateDir, "compile-status.json"),
            JSON.stringify({
                status,
                isCompiling,
                isAwaitingReload,
                lastCompileFailed,
                pendingJobId,
                errors,
                updatedAtUtc: new Date().toISOString()
            }),
            "utf8"
        );
    };

    const server = http.createServer((req, res) => {
        const url = req.url ?? "/";
        if (req.method === "GET" && url === "/health") {
            if (simulateReloadDrop) {
                res.statusCode = 503;
                res.end(JSON.stringify({ ok: false, status: "reloading" }));
                return;
            }

            res.statusCode = 200;
            res.setHeader("Content-Type", "application/json");
            res.end(
                JSON.stringify({
                    ok: true,
                    status: isCompiling || isAwaitingReload ? "compiling" : "ready",
                    port: actualPort,
                    url: `http://127.0.0.1:${actualPort}`,
                    daemonPid: process.pid,
                    unityVersion: "6000.3.26f1-mock",
                    projectRoot: tempRoot,
                    isCompiling,
                    isAwaitingReload,
                    lastCompileFailed,
                    compilerErrors,
                    rendersDir
                })
            );
            return;
        }

        if (req.method === "GET" && url.startsWith("/rpc/job")) {
            const parsedUrl = new URL(url, `http://127.0.0.1:${actualPort}`);
            const jobId = parsedUrl.searchParams.get("id") ?? "";
            const jobFile = path.join(jobsDir, `${jobId}.json`);
            if (fs.existsSync(jobFile)) {
                res.statusCode = 200;
                res.setHeader("Content-Type", "application/json");
                res.end(fs.readFileSync(jobFile, "utf8"));
                return;
            }

            res.statusCode = 202;
            res.setHeader("Content-Type", "application/json");
            res.end(JSON.stringify({ status: isCompiling ? "compiling" : "pending", jobId }));
            return;
        }

        const chunks: Buffer[] = [];
        req.on("data", chunk => chunks.push(chunk));
        req.on("end", () => {
            const bodyRaw = Buffer.concat(chunks).toString("utf8");
            const body = bodyRaw ? (JSON.parse(bodyRaw) as Record<string, unknown>) : {};

            if (url === "/rpc/compile_and_audit") {
                const jobId = String(body.jobId ?? "job");
                const fxId = String(body.fxId ?? "stress_probe_fx");
                const sourceText = fs.existsSync(probeCsPath) ? fs.readFileSync(probeCsPath, "utf8") : "";
                const hasSyntaxBug = sourceText.includes("SYNTAX_ERROR_TOKEN");

                isCompiling = true;
                writeCompileStatus("compiling", jobId, []);

                if (hasSyntaxBug) {
                    setTimeout(() => {
                        isCompiling = false;
                        isAwaitingReload = false;
                        lastCompileFailed = true;
                        compilerErrors = [`${probeCsPath}(12,1): error CS1002: ; expected`];
                        const report = {
                            status: "compile_failed",
                            jobId,
                            fxId,
                            passed: false,
                            compilerErrors,
                            issues: [
                                {
                                    severity: "Error",
                                    code: "FX_COMPILE_FAILED",
                                    filePath: probeCsPath,
                                    line: 12,
                                    message: "Mock compile failure"
                                }
                            ]
                        };
                        fs.writeFileSync(path.join(jobsDir, `${jobId}.json`), JSON.stringify(report), "utf8");
                        writeCompileStatus("compile_failed", "", compilerErrors);
                    }, 10);

                    res.statusCode = 202;
                    res.setHeader("Content-Type", "application/json");
                    res.end(JSON.stringify({ status: "compiling", jobId, fxId }));
                    return;
                }

                // Simulate full Domain Reload cycle on valid fix: compiling -> 503 reloading -> ready
                simulateReloadDrop = true;
                writeDaemonState("reloading", actualPort);
                setTimeout(() => {
                    isCompiling = false;
                    isAwaitingReload = false;
                    lastCompileFailed = false;
                    compilerErrors = [];
                    simulateReloadDrop = false;
                    writeDaemonState("ready", actualPort);

                    const report = {
                        status: "completed",
                        jobId,
                        fxId,
                        passed: true,
                        compilerErrors: [],
                        issues: []
                    };
                    fs.writeFileSync(path.join(jobsDir, `${jobId}.json`), JSON.stringify(report), "utf8");
                    writeCompileStatus("ready", "", []);
                }, 25);

                res.statusCode = 202;
                res.setHeader("Content-Type", "application/json");
                res.end(JSON.stringify({ status: "compiling", jobId, fxId }));
                return;
            }

            if (url === "/rpc/inspect_api_and_catalog") {
                const query = String(body.query ?? "");
                const section = String(body.section ?? "");
                res.statusCode = 200;
                res.setHeader("Content-Type", "application/json");
                if (section === "shaders") {
                    res.end(
                        JSON.stringify({
                            query,
                            section: "shaders",
                            availableSections: ["builders", "shaders", "meshes", "shapes", "presets", "examples"],
                            shaderRecipes: [{ id: "WaterCausticSurface" }]
                        })
                    );
                    return;
                }

                res.end(
                    JSON.stringify({
                        query,
                        section: section || "all",
                        availableSections: ["builders", "shaders", "meshes", "shapes", "presets", "examples"],
                        dslBuilders: [{ id: "AddEmitter" }],
                        shaderRecipes: [{ id: "WaterCausticSurface" }]
                    })
                );
                return;
            }

            if (url === "/rpc/scaffold_fx") {
                res.statusCode = 200;
                res.setHeader("Content-Type", "application/json");
                res.end(
                    JSON.stringify({
                        success: true,
                        fxId: "mock_fx",
                        className: "MockFx",
                        filePath: "Assets/External/FxStudio/Definitions/MockFx.cs",
                        templateType: String(body.templateType ?? "Standard"),
                        staticAuditPassed: true
                    })
                );
                return;
            }

            if (url === "/rpc/capture_all") {
                if (lastCompileFailed) {
                    res.statusCode = 409;
                    res.setHeader("Content-Type", "application/json");
                    res.end(JSON.stringify({ success: false, status: "compile_failed", compilerErrors }));
                    return;
                }

                if (simulateEmpty200CaptureOnce) {
                    simulateEmpty200CaptureOnce = false;
                    res.statusCode = 200;
                    res.setHeader("Content-Type", "application/json");
                    res.end("");
                    return;
                }

                inFlightCaptures++;
                if (inFlightCaptures > maxConcurrentCaptures) {
                    maxConcurrentCaptures = inFlightCaptures;
                }

                setTimeout(() => {
                    inFlightCaptures--;
                    const pngPath = path.join(rendersDir, `mock_${Date.now()}_${Math.random().toString(16).slice(2)}.png`);
                    fs.writeFileSync(pngPath, VALID_PNG_BYTES);

                    res.statusCode = 200;
                    res.setHeader("Content-Type", "application/json");
                    res.end(
                        JSON.stringify({
                            success: true,
                            action: "captureAll",
                            fxId: String(body.fxId ?? "stress_probe_fx"),
                            filePath: pngPath,
                            width: 512,
                            height: 512,
                            perspective: String(body.perspective ?? "EWNS"),
                            diagnosticMode: "Beauty",
                            lighting: "Neutral",
                            palette: "Fire",
                            seed: Number(body.seed ?? 1234),
                            duration: 1.0,
                            frameCount: 4
                        })
                    );
                }, 8);
                return;
            }

            res.statusCode = 404;
            res.end(JSON.stringify({ success: false, error: `Unknown route ${url}` }));
        });
    });

    await new Promise<void>(resolve => server.listen(0, "127.0.0.1", () => resolve()));
    const address = server.address();
    assert.ok(address && typeof address === "object");
    const actualPort = address.port;

    const prevEnvUrl = process.env.ISOFX_MCP_URL;
    const prevEnvPort = process.env.ISOFX_MCP_PORT;
    delete process.env.ISOFX_MCP_URL;
    delete process.env.ISOFX_MCP_PORT;

    try {
        writeDaemonState("ready", actualPort);
        writeCompileStatus("ready", "", []);

        const bridge = new UnityBridge(tempRoot);
        const startMs = Date.now();

        const shaderCatalog = await bridge.inspectApiAndCatalog("", "shaders");
        assert.equal(shaderCatalog.section, "shaders");
        assert.ok(
            Array.isArray(shaderCatalog.shaderRecipes) && shaderCatalog.shaderRecipes.length > 0,
            "Expected shaderRecipes when inspecting 'shaders' section."
        );
        assert.equal(
            "dslBuilders" in shaderCatalog,
            false,
            "Expected dslBuilders to be absent when inspecting 'shaders' section."
        );

        const scaffoldRes = await bridge.scaffoldFx({
            name: "MockTest",
            templateType: "Rigged3DBossSpell",
            refreshAssets: false
        });
        assert.equal(scaffoldRes.success, true);
        assert.equal(scaffoldRes.fxId, "mock_fx");
        assert.equal(scaffoldRes.templateType, "Rigged3DBossSpell");
        assert.equal(scaffoldRes.staticAuditPassed, true);

        for (let i = 1; i <= cycles; i++) {
            // 1. Edit C# -> Introduce syntax error
            await fsp.writeFile(probeCsPath, `// cycle ${i}\nSYNTAX_ERROR_TOKEN\n`, "utf8");
            const failReport = await bridge.compileAndAudit({ fxId: "stress_probe_fx", seed: 1000 + i });
            assert.equal(failReport.passed, false, `Cycle ${i}: expected compile failure.`);
            assert.ok((failReport.compilerErrors?.length ?? 0) > 0, `Cycle ${i}: missing compilerErrors.`);

            // Verify Fail-Fast: captureAll must reject while compile error is active
            await assert.rejects(
                () => bridge.captureAll({ fxId: "stress_probe_fx", perspective: "EWNS" }),
                /compilation failed/i,
                `Cycle ${i}: captureAll should fail-fast during compile error.`
            );

            // 2. Fix C# -> Domain Reload -> Audit PASS
            await fsp.writeFile(probeCsPath, `// cycle ${i} fixed\npublic class _MockStressFx {}\n`, "utf8");
            const passReport = await bridge.compileAndAudit({ fxId: "stress_probe_fx", seed: 1000 + i });
            assert.equal(passReport.passed, true, `Cycle ${i}: expected audit pass after fix.`);

            // 3. Concurrent CaptureAll x2 -> Verify Mutex Serialization + valid PNG
            const [capA, capB] = await Promise.all([
                bridge.captureAll({ fxId: "stress_probe_fx", perspective: "EWNS", seed: 1000 + i }),
                bridge.captureAll({ fxId: "stress_probe_fx", perspective: "TopDownIso", seed: 2000 + i })
            ]);
            assert.equal(capA.success, true);
            assert.equal(capB.success, true);
            assert.ok(fs.existsSync(capA.filePath));
            assert.ok(fs.existsSync(capB.filePath));

            const b64 = await bridge.readPngAsBase64(capA.filePath);
            assert.ok(Buffer.from(b64, "base64").subarray(0, 4).equals(Buffer.from([0x89, 0x50, 0x4e, 0x47])));

            if (i % 50 === 0 || i === cycles) {
                console.log(`[MockStress] Completed cycle ${i}/${cycles} (maxConcurrentCaptures=${maxConcurrentCaptures})`);
            }
        }

        assert.equal(
            simulateEmpty200CaptureOnce,
            false,
            "Expected empty HTTP 200 retry guard to be exercised during Cycle 1."
        );
        assert.equal(
            maxConcurrentCaptures,
            1,
            `UnityBridge mutex failed to serialize concurrent captures (observed ${maxConcurrentCaptures}).`
        );

        const elapsedSec = ((Date.now() - startMs) / 1000).toFixed(2);
        console.log(`[MockStress] PASS: ${cycles} cycles completed in ${elapsedSec}s with zero deadlocks or dropped sessions.`);
    } finally {
        if (prevEnvUrl !== undefined) {
            process.env.ISOFX_MCP_URL = prevEnvUrl;
        }

        if (prevEnvPort !== undefined) {
            process.env.ISOFX_MCP_PORT = prevEnvPort;
        }

        server.close();
        await fsp.rm(tempRoot, { recursive: true, force: true });
    }
}

async function runLiveStressTest(cycles: number): Promise<void> {
    const bridge = new UnityBridge();
    const defsDir = path.join(bridge.projectRoot, "Assets", "External", "FxStudio", "Definitions");
    const probeFile = path.join(defsDir, "_StressProbeFx.cs");
    const probeMetaFile = `${probeFile}.meta`;
    const fxId = "stress_probe_fx";

    if (!fs.existsSync(defsDir)) {
        throw new Error(`Definitions directory not found: ${defsDir}`);
    }

    const buildBrokenSource = (cycle: number) => `using FxStudio.Builders;
using FxStudio.Core;

namespace FxStudio.Definitions {
    public sealed class _StressProbeFx : FxDefinitionBase, ISimulatedFx {
        public override FxMeta Meta => new FxMeta(
            id: "${fxId}",
            displayName: "Stress Probe ${cycle}",
            category: FxCategory.Impact,
            duration: 0.6f,
            isLooping: false,
            budgetTier: FxBudgetTier.Light);

        public override void Build(FxBlueprint bp, FxContext ctx) {
            broken_syntax_cycle_${cycle}
        }
    }
}
`;

    const buildValidSource = (cycle: number) => {
        const burst = 12 + (cycle % 8);
        return `using FxStudio.Builders;
using FxStudio.Core;

namespace FxStudio.Definitions {
    public sealed class _StressProbeFx : FxDefinitionBase, ISimulatedFx {
        public override FxMeta Meta => new FxMeta(
            id: "${fxId}",
            displayName: "Stress Probe ${cycle}",
            category: FxCategory.Impact,
            duration: 0.6f,
            isLooping: false,
            budgetTier: FxBudgetTier.Light,
            boundsHintRadius: 2.2f);

        public override FxPalette DefaultPalette => FxPalette.Fire;

        public override void Build(FxBlueprint bp, FxContext ctx) {
            bp.AddEmitter("probe_sparks", EmitterPreset.SparkBurst)
                .Burst(${burst}, 0f)
                .FloorBounce(true, 0.35f, 0.25f);

            bp.AddPulseLight("probe_light")
                .ColorRole(PaletteColorRole.LightColor)
                .Window(0f, 0.4f);
        }
    }
}
`;
    };

    const startMs = Date.now();
    try {
        for (let i = 1; i <= cycles; i++) {
            await fsp.writeFile(probeFile, buildBrokenSource(i), "utf8");
            const failReport = await bridge.compileAndAudit({ fxId, seed: 1234 + i, refreshAssets: true });
            assert.equal(failReport.passed, false, `Live cycle ${i}: expected compile failure.`);
            assert.ok((failReport.compilerErrors?.length ?? 0) > 0, `Live cycle ${i}: missing compilerErrors.`);

            await fsp.writeFile(probeFile, buildValidSource(i), "utf8");
            const passReport = await bridge.compileAndAudit({ fxId, seed: 1234 + i, refreshAssets: true });
            assert.equal(passReport.passed, true, `Live cycle ${i}: expected audit pass, got ${JSON.stringify(passReport)}`);

            const [capA, capB] = await Promise.all([
                bridge.captureAll({ fxId, perspective: "TopDownIso", frames: [6], seed: 1234 + i, tileSize: 256 }),
                bridge.captureAll({ fxId, perspective: "EWNS", frames: [6], seed: 1234 + i, tileSize: 256 })
            ]);
            assert.equal(capA.success, true);
            assert.equal(capB.success, true);
            assert.ok(fs.existsSync(capA.filePath));
            assert.ok(fs.existsSync(capB.filePath));

            console.log(`[LiveStress] Cycle ${i}/${cycles} passed (PNG: ${path.basename(capA.filePath)}).`);
        }

        const elapsedSec = ((Date.now() - startMs) / 1000).toFixed(2);
        console.log(`[LiveStress] PASS: ${cycles} live Unity cycles completed in ${elapsedSec}s.`);
    } finally {
        await safeUnlink(probeFile);
        await safeUnlink(probeMetaFile);
        try {
            await bridge.compileAndAudit({ fxId: "fire_nova", refreshAssets: true });
        } catch {
            // Best-effort project state cleanup after deleting temporary probe file.
        }
    }
}

async function safeUnlink(target: string): Promise<void> {
    try {
        if (fs.existsSync(target)) {
            await fsp.unlink(target);
        }
    } catch {
        // Ignore cleanup failure.
    }
}

async function main(): Promise<void> {
    const opts = parseCliOptions(process.argv.slice(2));
    if (opts.mode === "live") {
        await runLiveStressTest(opts.cycles);
    } else {
        await runMockStressTest(opts.cycles);
    }
}

main().catch(err => {
    console.error("[IsoFx.StressTest] FAILED:", err);
    process.exit(1);
});
