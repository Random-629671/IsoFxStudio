import fs from "node:fs";
import path from "node:path";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";
import {
    compactAuditReport,
    compactCaptureTelemetry,
    compactGetFxStatus,
    compactSyncCustomAssets,
    compactWriteBatchResponse,
    DetailMode
} from "./compact.js";
import { CaptureResponse } from "./types.js";
import { BridgeCallOptions, BridgeProgressInfo, UnityBridge } from "./unityBridge.js";

const KEEP_ALIVE_HEARTBEAT_MS = 2_500;
const DEFAULT_MAX_INLINE_JSON_BYTES = 40_000;
const DEFAULT_MAX_CATALOG_INLINE_BYTES = 160_000;

const DETAIL_SCHEMA = z
    .enum(["compact", "full"])
    .optional()
    .default("compact")
    .describe("Response verbosity: 'compact' (default, deduped summary) or 'full' (raw JSON, spilled to disk if oversized).");

function resolveMaxInlineJsonBytes(): number {
    const raw = process.env.ISOFX_MAX_INLINE_JSON_BYTES?.trim();
    if (raw && /^\d+$/.test(raw)) {
        const parsed = Number.parseInt(raw, 10);
        if (Number.isFinite(parsed) && parsed >= 4_000) {
            return parsed;
        }
    }

    return DEFAULT_MAX_INLINE_JSON_BYTES;
}

const bridge = new UnityBridge();

const server = new McpServer(
    {
        name: "isofx-studio",
        version: "2.3.1"
    },
    {
        capabilities: {
            tools: {},
            logging: {}
        }
    }
);

const PALETTE_ENUM = z.enum([
    "Fire",
    "Frost",
    "Arcane",
    "Poison",
    "Lightning",
    "Holy",
    "Void",
    "Physical"
]);

const LIGHTING_ENUM = z.enum([
    "Auto",
    "NeutralStudio",
    "DarkDungeon",
    "BrightDaylight",
    "CinematicArena",
    "VoidShowcase",
    "StylizedGlow",
    "MatteStoneArena"
]);

const DIAGNOSTIC_MODE_ENUM = z.enum([
    "Beauty",
    "OverdrawHeatmap",
    "BoundsWireframe",
    "TrackAttribution"
]);

const FX_CATEGORY_ENUM = z.enum([
    "GroundAoe",
    "Telegraph",
    "MeleeSlash",
    "Projectile",
    "Impact",
    "StatusAura"
]);

const SCAFFOLD_TEMPLATE_ENUM = z.enum([
    "Auto",
    "Standard",
    "PureLoop",
    "GroundAoe",
    "MeleeSlash",
    "Projectile",
    "StatusAura",
    "LightningBeam",
    "Volume3D",
    "Rigged3DBossSpell",
    "ArrayCorridor",
    "ConeBreath",
    "RibbonSwarm",
    "MicroCombat"
]);

const AA_MODE_ENUM = z.enum(["None", "Msaa4x", "Smaa", "Ssaa2x"]);
const VIDEO_MODE_ENUM = z.enum(["DebugComparison", "CleanBeauty"]);

const SINGLE_PERSPECTIVE_ENUM = z.enum([
    "TopDownIso",
    "Player",
    "SideElevation",
    "OrthoTop",
    "CinematicShowcase",
    "EWNS_East",
    "EWNS_West",
    "EWNS_North",
    "EWNS_South"
]);

const EXPORT_PERSPECTIVE_ENUM = z.enum([
    "TopDownIso",
    "EWNS",
    "Isometric4Corners",
    "Player",
    "SideElevation",
    "OrthoTop",
    "CinematicShowcase",
    "EWNS_East",
    "EWNS_West",
    "EWNS_North",
    "EWNS_South"
]);

const FOV_OVERRIDE_SCHEMA = z
    .number()
    .min(0)
    .max(120)
    .optional()
    .describe("Optional vertical camera FOV override in degrees (0 = perspective preset default).");

const PALETTE_SCHEMA = PALETTE_ENUM
    .optional()
    .describe("Optional FxPalette override (Fire, Frost, Arcane, Poison, Lightning, Holy, Void, Physical).");

interface ToolExtraContext {
    _meta?: {
        progressToken?: string | number;
    };
    signal: AbortSignal;
    sendNotification: (notification: {
        method: string;
        params: Record<string, unknown>;
    }) => Promise<void>;
}

async function runWithKeepAlive<T>(
    toolName: string,
    extra: ToolExtraContext,
    exec: (callOpts: BridgeCallOptions) => Promise<T>
): Promise<T> {
    const progressToken = extra._meta?.progressToken;
    let progressTick = 0;
    let lastPhase: BridgeProgressInfo = {
        phase: "running",
        message: `${toolName} running.`
    };
    let timer: NodeJS.Timeout | null = null;
    const startMs = Date.now();

    const emitKeepAlive = (forceLog: boolean) => {
        progressTick = Math.min(99, progressTick + 1);
        if (progressToken !== undefined) {
            extra
                .sendNotification({
                    method: "notifications/progress",
                    params: {
                        progressToken,
                        progress: progressTick,
                        total: 100,
                        message: `[${lastPhase.phase}] ${lastPhase.message}`
                    }
                })
                .catch(() => undefined);
            return;
        }

        if (forceLog || Date.now() - startMs >= KEEP_ALIVE_HEARTBEAT_MS) {
            extra
                .sendNotification({
                    method: "notifications/message",
                    params: {
                        level: "info",
                        logger: "isofx-studio",
                        data: {
                            tool: toolName,
                            phase: lastPhase.phase,
                            message: lastPhase.message,
                            elapsedMs: Date.now() - startMs
                        }
                    }
                })
                .catch(() => undefined);
        }
    };

    timer = setInterval(() => {
        emitKeepAlive(false);
    }, KEEP_ALIVE_HEARTBEAT_MS);
    timer.unref();

    try {
        return await exec({
            signal: extra.signal,
            onProgress: info => {
                const phaseChanged = info.phase !== lastPhase.phase;
                lastPhase = info;
                if (phaseChanged) {
                    emitKeepAlive(true);
                }
            }
        });
    } finally {
        if (timer) {
            clearInterval(timer);
        }
    }
}

server.registerTool(
    "compile_and_audit",
    {
        title: "Compile and Audit FX",
        description:
            "Refreshes assets (optional), compiles C#, waits across Domain Reload, and runs static/sim/mesh audits. Prefer a specific fxId over '*' for large projects.",
        inputSchema: {
            fxId: z
                .string()
                .min(1)
                .describe("FX Meta.Id, class name, or '*' (slow on large repos)."),
            seed: z
                .number()
                .int()
                .positive()
                .optional()
                .default(1234)
                .describe("Deterministic PRNG seed."),
            refreshAssets: z
                .boolean()
                .optional()
                .default(true)
                .describe("Trigger AssetDatabase.Refresh before auditing."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const report = await runWithKeepAlive("compile_and_audit", extra as ToolExtraContext, callOpts =>
                bridge.compileAndAudit(
                    {
                        fxId: args.fxId,
                        seed: args.seed,
                        refreshAssets: args.refreshAssets
                    },
                    callOpts
                )
            );
            return buildJsonToolResponse(
                "compile_and_audit",
                compactAuditReport(report, args.detail),
                report,
                args.detail
            );
        } catch (err) {
            return buildErrorToolResponse("compile_and_audit", err);
        }
    }
);

server.registerTool(
    "get_fx_status",
    {
        title: "Get Daemon Health, FX List, or FX Status Snapshot",
        description:
            "Returns daemon health/compile state. Omit fxId to list compiled FX definitions; pass fxId for status snapshot (set includeSimMetrics=true for 60Hz sim metrics).",
        inputSchema: {
            fxId: z
                .string()
                .optional()
                .describe("Optional FX Meta.Id or class name."),
            includeSimMetrics: z
                .boolean()
                .optional()
                .default(false)
                .describe("Include 60Hz sim metrics when fxId is set."),
            seed: z
                .number()
                .int()
                .positive()
                .optional()
                .default(1234)
                .describe("Deterministic PRNG seed when includeSimMetrics=true."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("get_fx_status", extra as ToolExtraContext, callOpts =>
                bridge.getFxStatus(args, callOpts)
            );
            return buildJsonToolResponse(
                "get_fx_status",
                compactGetFxStatus(res, args.detail),
                res,
                args.detail
            );
        } catch (err) {
            return buildErrorToolResponse("get_fx_status", err);
        }
    }
);

server.registerTool(
    "list_fx_assets",
    {
        title: "List FX Definition Folder Assets",
        description:
            "Lists .cs, .hlsl, *.fxshader.hlsl, *.fxshaders.hlsl, *.svg, and optionally generated files inside Assets/External/FxStudio/Definitions/<FxClassName>/ (or across all folders when fxClassName is omitted).",
        inputSchema: {
            fxClassName: z
                .string()
                .optional()
                .describe("Optional FX class/folder name or fxId. Omit or pass '*' to list all folders and flat files in Definitions/."),
            includeGenerated: z
                .boolean()
                .optional()
                .default(true)
                .describe("Include auto-generated .Generated.cs and Generated/*.shader files.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("list_fx_assets", extra as ToolExtraContext, callOpts =>
                bridge.listFxAssets(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("list_fx_assets", err);
        }
    }
);

server.registerTool(
    "read_fx_asset",
    {
        title: "Read FX C#, HLSL, or SVG Asset",
        description:
            "Reads the text content of a .cs, .hlsl, .fxshader.hlsl, .fxshaders.hlsl, .svg, or generated .shader file inside Assets/External/FxStudio/Definitions/.",
        inputSchema: {
            relativePath: z
                .string()
                .optional()
                .describe("Path relative to Definitions/ or Assets/."),
            fxClassName: z
                .string()
                .optional()
                .describe("FX folder/class name or fxId (paired with fileName when relativePath is omitted)."),
            fileName: z
                .string()
                .optional()
                .describe("File name inside Definitions/<fxClassName>/ (paired with fxClassName when relativePath is omitted).")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("read_fx_asset", extra as ToolExtraContext, callOpts =>
                bridge.readFxAsset(args, callOpts)
            );
            return buildJsonToolResponse(
                "read_fx_asset",
                res,
                res,
                "compact",
                Math.max(resolveMaxInlineJsonBytes(), DEFAULT_MAX_CATALOG_INLINE_BYTES)
            );
        } catch (err) {
            return buildErrorToolResponse("read_fx_asset", err);
        }
    }
);

server.registerTool(
    "write_fx_asset",
    {
        title: "Write Single FX C#, HLSL Include, Custom Shader, or SVG Asset",
        description:
            "Writes a single .cs, .hlsl include, .fxshader.hlsl/.fxshaders.hlsl shader snippet, or .svg file inside Assets/External/FxStudio/Definitions/<FxClassName>/, running static validation (.cs), include validation + dependent shader compilation (.hlsl), URP template shader compilation (.fxshader.hlsl/.fxshaders.hlsl), or SVG bundle generation (.svg).",
        inputSchema: {
            relativePath: z
                .string()
                .optional()
                .describe("Path relative to Definitions/ or Assets/."),
            fxClassName: z
                .string()
                .optional()
                .describe("Target FX folder/class name under Definitions/ (paired with fileName when relativePath is omitted)."),
            fileName: z
                .string()
                .optional()
                .describe("File name inside Definitions/<fxClassName>/ (paired with fxClassName when relativePath is omitted)."),
            content: z
                .string()
                .min(1)
                .describe("UTF-8 file contents (.cs, .hlsl, .fxshader.hlsl, or .svg)."),
            overwrite: z
                .boolean()
                .optional()
                .default(true)
                .describe("Overwrite existing file if present."),
            refreshAssets: z
                .boolean()
                .optional()
                .default(true)
                .describe("Import/refresh Unity AssetDatabase after writing.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("write_fx_asset", extra as ToolExtraContext, callOpts =>
                bridge.writeFxAsset(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("write_fx_asset", err);
        }
    }
);

server.registerTool(
    "write_fx_assets_batch",
    {
        title: "Write Multiple FX Folder Assets in One Batch",
        description:
            "Writes multiple files (.cs, .hlsl, *.fxshader.hlsl, *.svg) inside Definitions/ with postprocessor auto-sync suppression, executing SVG bundle sync, custom shader compilation, FxCustomShaderCatalog rebuild, multi-file static audit, and AssetDatabase.Refresh.",
        inputSchema: {
            fxClassName: z
                .string()
                .optional()
                .describe("Default FX folder/class name under Definitions/ for items specifying fileName."),
            files: z
                .array(
                    z.object({
                        fileName: z
                            .string()
                            .optional()
                            .describe("File name inside Definitions/<fxClassName>/."),
                        relativePath: z
                            .string()
                            .optional()
                            .describe("Path relative to Definitions/ or Assets/ when fxClassName is omitted."),
                        content: z
                            .string()
                            .min(1)
                            .describe("UTF-8 file contents.")
                    })
                )
                .min(1)
                .describe("List of files to write."),
            overwrite: z
                .boolean()
                .optional()
                .default(true)
                .describe("Overwrite existing files if present."),
            refreshAssets: z
                .boolean()
                .optional()
                .default(true)
                .describe("Trigger AssetDatabase.Refresh at the end of the batch."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("write_fx_assets_batch", extra as ToolExtraContext, callOpts =>
                bridge.writeFxAssetsBatch(args, callOpts)
            );
            return buildJsonToolResponse(
                "write_fx_assets_batch",
                compactWriteBatchResponse(res, args.detail),
                res,
                args.detail
            );
        } catch (err) {
            return buildErrorToolResponse("write_fx_assets_batch", err);
        }
    }
);

server.registerTool(
    "delete_fx_asset",
    {
        title: "Delete FX Asset",
        description:
            "Deletes an authored .cs, .hlsl, .fxshader.hlsl, or .svg file inside Assets/External/FxStudio/Definitions/, cleans orphan Generated/*.shader files, updates .Generated.cs SVG bundles, removes empty FX folders, and rebuilds FxCustomShaderCatalog.asset.",
        inputSchema: {
            relativePath: z
                .string()
                .optional()
                .describe("Path relative to Definitions/ or Assets/."),
            fxClassName: z
                .string()
                .optional()
                .describe("FX folder/class name under Definitions/ (paired with fileName when relativePath is omitted)."),
            fileName: z
                .string()
                .optional()
                .describe("File name inside Definitions/<fxClassName>/ (paired with fxClassName when relativePath is omitted)."),
            refreshAssets: z
                .boolean()
                .optional()
                .default(true)
                .describe("Trigger AssetDatabase.Refresh after cleanup.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("delete_fx_asset", extra as ToolExtraContext, callOpts =>
                bridge.deleteFxAsset(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("delete_fx_asset", err);
        }
    }
);

server.registerTool(
    "sync_custom_assets",
    {
        title: "Synchronize Custom FX Shaders, Includes, SVGs & Catalog",
        description:
            "Syncs custom FX shaders, SVGs, and FxCustomShaderCatalog. Prefer a specific fxClassName over '*' on large projects.",
        inputSchema: {
            fxClassName: z
                .string()
                .optional()
                .describe("Optional FX folder/class name or fxId. Omit or pass '*' to sync all folders (slow)."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("sync_custom_assets", extra as ToolExtraContext, callOpts =>
                bridge.syncCustomAssets(args, callOpts)
            );
            return buildJsonToolResponse(
                "sync_custom_assets",
                compactSyncCustomAssets(res, args.detail),
                res,
                args.detail
            );
        } catch (err) {
            return buildErrorToolResponse("sync_custom_assets", err);
        }
    }
);

server.registerTool(
    "generate_custom_shader",
    {
        title: "Generate & Compile Custom FX HLSL Shader",
        description:
            "Compiles a Definitions/<FxClassName>/*.fxshader.hlsl snippet into the URP FxStudio template, imports the generated shader, updates FxCustomShaderCatalog, and returns compilation status and line-mapped diagnostics.",
        inputSchema: {
            fxClassName: z
                .string()
                .optional()
                .describe("FX folder/class name under Definitions/. Syncs all snippets in that folder when snippetName and snippetPath are omitted."),
            snippetName: z
                .string()
                .optional()
                .describe("Snippet name without extension (or filename ending in .fxshader.hlsl)."),
            snippetPath: z
                .string()
                .optional()
                .describe("Path to the .fxshader.hlsl file relative to Definitions/ or Assets/."),
            hlslCode: z
                .string()
                .optional()
                .describe("Optional HLSL snippet source written before compilation.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("generate_custom_shader", extra as ToolExtraContext, callOpts =>
                bridge.generateCustomShader(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("generate_custom_shader", err);
        }
    }
);

server.registerTool(
    "inspect_definition_source",
    {
        title: "Inspect FX Definition C# & Companion Source Files",
        description:
            "Reads the source file(s) of an FX definition under Assets/External/FxStudio/Definitions/ by fxId or className.",
        inputSchema: {
            fxId: z
                .string()
                .optional()
                .describe("FX Meta.Id. Requires fxId or className."),
            className: z
                .string()
                .optional()
                .describe("C# class name. Requires fxId or className."),
            fileName: z
                .string()
                .optional()
                .describe("Optional file name inside Definitions/<ClassName>/."),
            includeAllFiles: z
                .boolean()
                .optional()
                .default(false)
                .describe("When true, returns a 'files' array containing every authored .cs, .hlsl, .fxshader.hlsl, and .svg file in the FX folder.")
        }
    },
    async (args, extra) => {
        try {
            if (!args.fxId?.trim() && !args.className?.trim()) {
                throw new Error("inspect_definition_source requires at least one identifier ('fxId' or 'className').");
            }

            const res = await runWithKeepAlive("inspect_definition_source", extra as ToolExtraContext, callOpts =>
                bridge.inspectDefinitionSource(args, callOpts)
            );
            return buildJsonToolResponse(
                "inspect_definition_source",
                res,
                res,
                "compact",
                Math.max(resolveMaxInlineJsonBytes(), DEFAULT_MAX_CATALOG_INLINE_BYTES)
            );
        } catch (err) {
            return buildErrorToolResponse("inspect_definition_source", err);
        }
    }
);

server.registerTool(
    "captureAll",
    {
        title: "Capture Multi-Angle Contact Sheet",
        description:
            "Renders the FX on the Isometric Staging Rig across views or keyframes and returns the Contact Sheet directly as an inline base64 MCP ImageContent block plus JSON telemetry (appliedCameraDistance, tracks[], anomalies[], trackLifecycles[], filePath).",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            perspective: EXPORT_PERSPECTIVE_ENUM
                .optional()
                .default("EWNS")
                .describe("Camera perspective or multi-angle group."),
            distance: z
                .number()
                .positive()
                .optional()
                .default(8.0)
                .describe("Camera distance from stage focus in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z
                .boolean()
                .optional()
                .default(false)
                .describe("Frame camera distance and focus target to fit FX bounds."),
            frames: z
                .array(z.number().int().nonnegative())
                .optional()
                .describe("Optional explicit frame indices."),
            fps: z
                .number()
                .min(0.05)
                .max(120)
                .optional()
                .default(30)
                .describe("Frame rate for converting frame indices to seconds."),
            showStage: z
                .boolean()
                .optional()
                .default(true)
                .describe("Show 1m floor grid and neutral grey dummies."),
            lighting: LIGHTING_ENUM
                .optional()
                .default("Auto")
                .describe("Stage lighting and post-processing preset."),
            palette: PALETTE_SCHEMA,
            seed: z
                .number()
                .int()
                .positive()
                .optional()
                .default(1234)
                .describe("Deterministic PRNG seed."),
            tileSize: z
                .number()
                .int()
                .min(192)
                .max(1024)
                .optional()
                .default(512)
                .describe("Tile resolution in pixels for each panel."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("captureAll", extra as ToolExtraContext, callOpts =>
                bridge.captureAll(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("captureAll", err);
        }
    }
);

server.registerTool(
    "captureAtFrame",
    {
        title: "Capture Single Frame / Diagnostic Mode",
        description:
            "Evaluates the FX at a frame index and captures an image in Beauty, OverdrawHeatmap, BoundsWireframe, or TrackAttribution mode, returning the image directly via inline base64 MCP ImageContent plus telemetry (tracks[], anomalies[], trackLifecycles[], appliedCameraDistance, aliveParticles, boundsSize, filePath).",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            frame: z
                .number()
                .int()
                .nonnegative()
                .describe("Zero-based frame index at the specified fps."),
            fps: z
                .number()
                .min(0.05)
                .max(120)
                .optional()
                .default(30)
                .describe("Timeline frame rate."),
            perspective: EXPORT_PERSPECTIVE_ENUM
                .optional()
                .default("TopDownIso")
                .describe("Camera angle (diagnostic modes other than Beauty accept a single camera view)."),
            distance: z
                .number()
                .positive()
                .optional()
                .default(8.0)
                .describe("Camera distance in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z
                .boolean()
                .optional()
                .default(false)
                .describe("Frame camera to fit FX bounds."),
            diagnosticMode: DIAGNOSTIC_MODE_ENUM
                .optional()
                .default("Beauty")
                .describe("Render mode: Beauty, OverdrawHeatmap, BoundsWireframe, or TrackAttribution."),
            showStage: z.boolean().optional().default(true),
            lighting: LIGHTING_ENUM.optional().default("Auto"),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234),
            resolution: z.number().int().min(256).max(2048).optional().default(1024),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("captureAtFrame", extra as ToolExtraContext, callOpts =>
                bridge.captureAtFrame(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("captureAtFrame", err);
        }
    }
);

server.registerTool(
    "captureTimelineStrip",
    {
        title: "Capture Timeline Filmstrip",
        description:
            "Renders sequential frames from startFrame to endFrame in steps (up to maxTiles, max 36; evenly resampled if exceeded) into a contact sheet and returns it directly via inline base64 MCP ImageContent plus tracks[], anomalies[], trackLifecycles[], and appliedCameraDistance.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            startFrame: z.number().int().nonnegative().optional().default(0),
            endFrame: z.number().int().positive().optional(),
            step: z.number().int().positive().optional().default(3),
            fps: z.number().min(0.05).max(120).optional().default(30),
            maxTiles: z.number().int().min(2).max(36).optional().default(16).describe("Maximum number of sampled tiles (2..36)."),
            perspective: SINGLE_PERSPECTIVE_ENUM
                .optional()
                .default("TopDownIso"),
            distance: z.number().positive().optional().default(8.0),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(false),
            showStage: z.boolean().optional().default(true),
            lighting: LIGHTING_ENUM.optional().default("Auto"),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234),
            tileSize: z.number().int().min(192).max(1024).optional().default(384),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("captureTimelineStrip", extra as ToolExtraContext, callOpts =>
                bridge.captureTimelineStrip(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("captureTimelineStrip", err);
        }
    }
);

server.registerTool(
    "captureAct",
    {
        title: "Capture Combat Act Sequence",
        description:
            "Stages Caster and Target dummies performing the specified act preset synchronized with the FX and returns an 8-panel Contact Sheet directly via inline base64 MCP ImageContent along with tracks[], anomalies[], trackLifecycles[], and appliedCameraDistance.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            actPreset: z
                .enum(["MeleeStrike", "CastSpell", "ProjectileHit", "GroundSlam", "AuraLoop"])
                .describe("Dummy acting sequence preset."),
            perspective: SINGLE_PERSPECTIVE_ENUM
                .optional()
                .default("TopDownIso"),
            distance: z.number().positive().optional().default(8.0),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(false),
            fps: z.number().min(0.05).max(120).optional().default(30),
            showStage: z.boolean().optional().default(true),
            lighting: LIGHTING_ENUM.optional().default("Auto"),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234),
            tileSize: z.number().int().min(192).max(768).optional().default(448),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("captureAct", extra as ToolExtraContext, callOpts =>
                bridge.captureAct(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("captureAct", err);
        }
    }
);

server.registerTool(
    "capture_custom_shapes",
    {
        title: "Capture Custom 2D Shapes & 3D Meshes Diagnostics",
        description:
            "Renders diagnostic sheets for CustomShape2D / DefineRamp2D (R, G, B, RGBA/Palette) and CustomMesh3D / RawMesh (Wireframe ISO, Normals ISO, Silhouette SIDE|TOP) and returns the sheet directly via inline base64 MCP ImageContent along with mesh sanity metrics.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234),
            tileSize: z.number().int().min(128).max(512).optional().default(320),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("capture_custom_shapes", extra as ToolExtraContext, callOpts =>
                bridge.captureCustomShapes(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("capture_custom_shapes", err);
        }
    }
);

server.registerTool(
    "live_update_uniforms",
    {
        title: "Live Update Mounted Preview Shader Uniforms",
        description:
            "Updates float, color, or vector shader uniforms directly on the mounted IsoFxPreviewWindow FX instance via FxCompiledInstance.ApplyLiveUniformFloat/Color/Vector without C# recompilation or domain reload.",
        inputSchema: {
            fxId: z
                .string()
                .optional()
                .describe("Optional FX Meta.Id or class name to match against the mounted preview instance."),
            trackName: z
                .string()
                .optional()
                .describe("Optional track name filter; omit to apply across matching tracks."),
            name: z
                .string()
                .optional()
                .describe("Single uniform name (shortcut alternative to uniforms[]/values)."),
            uniformName: z
                .string()
                .optional()
                .describe("Alias for 'name' when updating a single uniform."),
            type: z
                .enum(["float", "color", "vector"])
                .optional()
                .describe("Uniform type for single-uniform mode (inferred when omitted)."),
            value: z
                .union([z.number(), z.string(), z.array(z.number()), z.record(z.string(), z.number())])
                .optional()
                .describe("Uniform value for single-uniform mode (number, hex string, [r,g,b,a]/[x,y,z,w], or {r,g,b,a}/{x,y,z,w})."),
            uniforms: z
                .array(
                    z.object({
                        name: z.string().optional(),
                        uniformName: z.string().optional(),
                        type: z.enum(["float", "color", "vector"]).optional(),
                        trackName: z.string().optional(),
                        value: z.union([z.number(), z.string(), z.array(z.number()), z.record(z.string(), z.number())])
                    })
                )
                .optional()
                .describe("Batch list of uniform updates."),
            values: z
                .record(
                    z.string(),
                    z.union([z.number(), z.string(), z.array(z.number()), z.record(z.string(), z.number())])
                )
                .optional()
                .describe("Map of uniformName -> value for batch updates.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("live_update_uniforms", extra as ToolExtraContext, callOpts =>
                bridge.liveUpdateUniforms(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("live_update_uniforms", err);
        }
    }
);

server.registerTool(
    "inspect_api_and_catalog",
    {
        title: "Inspect IsoFx DSL API & Asset Catalog",
        description:
            "Returns the FxStudio API surface, dslBuilders, archetypeHelpers, authoringGuidelines, customShaderSandbox, customShape2DBuilder, svgPathSubset, customMesh3DBuilder, scripting, stageProfiles, enums, quickRecipes, budgetPolicies, and fxMetricsBudgets.",
        inputSchema: {
            query: z
                .string()
                .optional()
                .describe("Optional case-insensitive substring filter applied across returned catalog entries."),
            section: z
                .string()
                .optional()
                .describe("Optional section filter: 'all', 'builders', 'shaders', 'meshes', 'shapes', 'scripting', 'budgets', 'stage', 'recipes', or comma-separated sections. Omit for lightweight index."),
            includeLegacyRecipes: z
                .boolean()
                .optional()
                .default(false)
                .describe("Include legacy shaderRecipes key in the 'shaders' section.")
        }
    },
    async (args, extra) => {
        try {
            const catalog = await runWithKeepAlive("inspect_api_and_catalog", extra as ToolExtraContext, callOpts =>
                bridge.inspectApiAndCatalog(
                    args.query,
                    args.section,
                    args.includeLegacyRecipes,
                    callOpts
                )
            );
            return buildJsonToolResponse(
                "inspect_api_and_catalog",
                catalog,
                catalog,
                "compact",
                Math.max(resolveMaxInlineJsonBytes(), DEFAULT_MAX_CATALOG_INLINE_BYTES)
            );
        } catch (err) {
            return buildErrorToolResponse("inspect_api_and_catalog", err);
        }
    }
);

server.registerTool(
    "capture_window",
    {
        title: "Capture Time Window Contact Sheet",
        description:
            "Primary frame-by-frame sub-window inspection tool: renders frames within [startTime, endTime] seconds at the specified fps (up to 32 tiles) in Beauty, OverdrawHeatmap, BoundsWireframe, or TrackAttribution mode, returning the contact sheet directly via inline base64 MCP ImageContent plus tracks[], anomalies[], trackLifecycles[], and appliedCameraDistance.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            startTime: z.number().nonnegative().optional().default(0).describe("Window start time in seconds."),
            endTime: z.number().positive().optional().describe("Optional window end time in seconds."),
            fps: z.number().min(0.05).max(120).optional().default(60).describe("Sampling frame rate."),
            perspective: SINGLE_PERSPECTIVE_ENUM.optional().default("TopDownIso").describe("Camera angle."),
            distance: z.number().positive().optional().default(8.0).describe("Camera distance in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(false).describe("Frame camera to fit FX bounds."),
            diagnosticMode: DIAGNOSTIC_MODE_ENUM.optional().default("Beauty").describe("Render mode: Beauty, OverdrawHeatmap, BoundsWireframe, or TrackAttribution."),
            showStage: z.boolean().optional().default(true).describe("Show 1m floor grid and neutral grey dummies."),
            lighting: LIGHTING_ENUM.optional().default("Auto").describe("Stage lighting and post-processing preset."),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234).describe("Deterministic PRNG seed."),
            tileSize: z.number().int().min(192).max(1024).optional().default(384).describe("Tile resolution in pixels."),
            maxTiles: z.number().int().min(2).max(32).optional().default(24).describe("Maximum number of sampled tiles."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("capture_window", extra as ToolExtraContext, callOpts =>
                bridge.captureWindow(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("capture_window", err);
        }
    }
);

server.registerTool(
    "capture_anomalies",
    {
        title: "Capture Anomaly Diagnostics Contact Sheet",
        description:
            "Renders BEFORE, AT, and AFTER diagnostic frames around simulation anomalies and returns the annotated sheet directly via inline base64 MCP ImageContent with tracks[], anomalies[], trackLifecycles[], and appliedCameraDistance.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            perspective: SINGLE_PERSPECTIVE_ENUM.optional().default("TopDownIso").describe("Camera angle."),
            distance: z.number().positive().optional().default(8.0).describe("Camera distance in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(false).describe("Frame camera to fit FX bounds."),
            showStage: z.boolean().optional().default(true).describe("Show 1m floor grid and neutral grey dummies."),
            lighting: LIGHTING_ENUM.optional().default("Auto").describe("Stage lighting and post-processing preset."),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234).describe("Deterministic PRNG seed."),
            tileSize: z.number().int().min(256).max(768).optional().default(384).describe("Tile resolution in pixels."),
            maxAnomalies: z.number().int().min(1).max(8).optional().default(5).describe("Maximum number of anomaly windows to capture."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("capture_anomalies", extra as ToolExtraContext, callOpts =>
                bridge.captureAnomalies(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("capture_anomalies", err);
        }
    }
);

server.registerTool(
    "export_contact_sheet",
    {
        title: "Export Contact Sheet PNG",
        description:
            "Primary 1-2 fps full-timeline contact sheet tool (default fps=2.0, up to 36 tiles, autoFrameBounds=true): exports an annotated contact sheet across the FX timeline using uniform fps sampling or normalized milestones and returns it directly via inline base64 MCP ImageContent along with full tracks[], anomalies[], and trackLifecycles[] telemetry.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            perspective: EXPORT_PERSPECTIVE_ENUM.optional().default("TopDownIso").describe("Camera perspective or multi-view group."),
            distance: z.number().positive().optional().default(8.0).describe("Camera distance in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(true).describe("Fit camera to FX bounds."),
            fps: z.number().min(0.05).max(120).optional().default(2.0).describe("Sampling rate in fps (e.g. 1.0 or 2.0 for 1-2 fps sheets)."),
            milestones: z.array(z.number().min(0).max(1)).optional().describe("Optional normalized [0..1] milestones instead of uniform fps."),
            columns: z.number().int().min(0).max(12).optional().default(0).describe("Optional grid column count (0 = automatic)."),
            tileSize: z.number().int().min(192).max(1024).optional().default(512).describe("Tile size in pixels."),
            maxTiles: z.number().int().min(1).max(64).optional().default(36).describe("Maximum number of tiles."),
            includeDebugOverlays: z.boolean().optional().default(false).describe("Include bounds/telemetry overlays."),
            showStage: z.boolean().optional().default(true),
            lighting: LIGHTING_ENUM.optional().default("Auto"),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234),
            outputPath: z.string().optional().describe("Optional custom output PNG file path."),
            outputDirectory: z.string().optional().describe("Optional custom output directory."),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("export_contact_sheet", extra as ToolExtraContext, callOpts =>
                bridge.exportContactSheet(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("export_contact_sheet", err);
        }
    }
);

server.registerTool(
    "export_debug",
    {
        title: "Export Debug Bundle",
        description:
            "Exports a <= 1fps debug contact sheet with optional 4-panel diagnostic quad PNG, telemetry JSON, and low-fps MP4. Returns both the contact sheet and diagnostic quad directly via inline base64 MCP ImageContent blocks plus telemetryJsonPath and trackLifecycles[].",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            perspective: EXPORT_PERSPECTIVE_ENUM.optional().default("TopDownIso").describe("Camera perspective or multi-view group."),
            distance: z.number().positive().optional().default(8.0).describe("Camera distance in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(true).describe("Fit camera to FX bounds."),
            fps: z.number().min(0.1).max(1.0).optional().default(1.0).describe("Debug sampling rate (clamped <= 1.0 fps)."),
            tileSize: z.number().int().min(512).max(1024).optional().default(768).describe("Sheet tile size in pixels."),
            maxTiles: z.number().int().min(1).max(64).optional().default(36),
            columns: z.number().int().min(0).max(12).optional().default(0),
            includeDebugOverlays: z.boolean().optional().default(true),
            includeDiagnosticQuad: z.boolean().optional().default(true),
            includeTelemetryJson: z.boolean().optional().default(true),
            includeLowFpsVideo: z.boolean().optional().default(false),
            speeds: z.array(z.number().positive()).optional().describe("Optional playback speed multipliers when includeLowFpsVideo is true."),
            showStage: z.boolean().optional().default(true),
            lighting: LIGHTING_ENUM.optional().default("Auto"),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234),
            outputDirectory: z.string().optional(),
            detail: DETAIL_SCHEMA
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("export_debug", extra as ToolExtraContext, callOpts =>
                bridge.exportDebug(args, callOpts)
            );
            return await buildImageToolResponse(res, args.detail);
        } catch (err) {
            return buildErrorToolResponse("export_debug", err);
        }
    }
);

server.registerTool(
    "export_comparison_video",
    {
        title: "Export Diagnostic or Clean Comparison Video",
        description:
            "Exports an MP4 video in DebugComparison or CleanBeauty mode with optional playback speeds and overlays. CleanBeauty renders a single realtime pass and ignores includeHalfSpeedDebugPass and includeDebug* flags.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            perspective: EXPORT_PERSPECTIVE_ENUM.optional().default("TopDownIso").describe("Camera angle or multi-view group."),
            distance: z.number().positive().optional().default(8.0).describe("Camera distance in meters."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            autoFrameBounds: z.boolean().optional().default(false).describe("Fit camera to FX bounds."),
            fps: z.number().min(0.25).max(60).optional().describe("Video frame rate (defaults to 60 in CleanBeauty, 1.0 in DebugComparison)."),
            speeds: z.array(z.number().positive()).optional().describe("Optional array of playback speed multipliers."),
            videoMode: VIDEO_MODE_ENUM.optional().default("DebugComparison").describe("Video mode."),
            showCleanWatermark: z.boolean().optional().default(true).describe("Show clean watermark label in CleanBeauty mode."),
            resolution: z.number().int().min(256).max(1920).optional().default(768).describe("Panel resolution in pixels."),
            includeRealtimePass: z.boolean().optional().default(true).describe("Include full-speed beauty pass."),
            includeHalfSpeedDebugPass: z.boolean().optional().default(true).describe("Include half-speed debug pass (ignored in CleanBeauty mode)."),
            includeDebugBounds: z.boolean().optional().default(true).describe("Include 3D AABB wireframe overlay (ignored in CleanBeauty mode)."),
            includeDebugTrackBoxes: z.boolean().optional().default(true).describe("Include per-track attribution boxes (ignored in CleanBeauty mode)."),
            includeDebugOverdraw: z.boolean().optional().default(true).describe("Include overdraw heatmap overlay (ignored in CleanBeauty mode)."),
            showStage: z.boolean().optional().default(true).describe("Show 1m floor grid and neutral grey dummies."),
            lighting: LIGHTING_ENUM.optional().default("Auto").describe("Stage lighting and post-processing preset."),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234).describe("Deterministic PRNG seed."),
            outputPath: z.string().optional().describe("Optional custom output MP4 file path."),
            outputDirectory: z.string().optional().describe("Optional custom output directory.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("export_comparison_video", extra as ToolExtraContext, callOpts =>
                bridge.exportComparisonVideo(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("export_comparison_video", err);
        }
    }
);

server.registerTool(
    "export_showcase_reel",
    {
        title: "Export 16:9 Showcase Reel Video",
        description:
            "Renders one or more FX definitions into a 16:9 MP4 reel with optional lower-third labels, camera dynamics, Auto-Fit bounds, anti-aliasing, speed variants, and synthesized audio cues.",
        inputSchema: {
            fxIds: z.array(z.string().min(1)).optional().describe("Optional ordered list of FX IDs to include in the reel."),
            width: z.number().int().min(640).max(1920).optional().default(1920).describe("Video width in pixels."),
            height: z.number().int().min(360).max(1080).optional().default(1080).describe("Video height in pixels."),
            fps: z.number().min(0.25).max(60).optional().default(60).describe("Video frame rate."),
            speeds: z.array(z.number().positive()).optional().describe("Optional playback speed multipliers."),
            lighting: LIGHTING_ENUM.optional().default("CinematicArena").describe("Stage lighting and post-processing preset."),
            antiAliasing: AA_MODE_ENUM.optional().default("Msaa4x").describe("Anti-aliasing mode."),
            transitionSeconds: z.number().min(0).max(2).optional().default(0.25).describe("Transition duration between FX segments in seconds."),
            showLowerThirdLabel: z.boolean().optional().default(true).describe("Show lower-third title overlay."),
            includeAudioTrack: z.boolean().optional().default(true).describe("Include synthesized cue audio track."),
            enableShowcaseCameraDynamics: z.boolean().optional().default(true).describe("Enable dynamic showcase camera framing."),
            autoFrameBounds: z.boolean().optional().default(true).describe("Fit camera bounds."),
            fovOverride: FOV_OVERRIDE_SCHEMA,
            showStage: z.boolean().optional().default(true).describe("Show stage floor and reference dummies."),
            palette: PALETTE_SCHEMA,
            seed: z.number().int().positive().optional().default(1234).describe("Deterministic PRNG seed."),
            outputPath: z.string().optional().describe("Optional custom output MP4 file path."),
            outputDirectory: z.string().optional().describe("Optional custom output directory.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("export_showcase_reel", extra as ToolExtraContext, callOpts =>
                bridge.exportShowcaseReel(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("export_showcase_reel", err);
        }
    }
);

server.registerTool(
    "scaffold_fx",
    {
        title: "Scaffold FX Definition Folder",
        description:
            "Creates an FX folder under Assets/External/FxStudio/Definitions/<ClassName>/ with <ClassName>.cs, Common.hlsl (when applicable to the template), and compiled *.fxshader.hlsl shaders registered in FxCustomShaderCatalog.asset.",
        inputSchema: {
            name: z.string().min(1).describe("FX class or definition name."),
            category: FX_CATEGORY_ENUM.optional().default("GroundAoe").describe("FX category."),
            templateType: SCAFFOLD_TEMPLATE_ENUM.optional().default("Standard").describe("Scaffold template type."),
            palette: PALETTE_SCHEMA,
            overwrite: z.boolean().optional().default(false).describe("Overwrite existing definition files if present."),
            refreshAssets: z.boolean().optional().default(true).describe("Trigger AssetDatabase.Refresh after writing and compiling starter shaders.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("scaffold_fx", extra as ToolExtraContext, callOpts =>
                bridge.scaffoldFx(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("scaffold_fx", err);
        }
    }
);

server.registerTool(
    "bake_prefab",
    {
        title: "Bake FX to Unity Prefab",
        description:
            "Bakes an FX definition into a Unity prefab asset with generated textures, meshes, materials, and IsoFxBakedAnimator runtime components. Per-frame C# callbacks (IFxScriptedFx.EvaluateScript and IPureFx.EvaluatePure) do not execute inside baked prefabs; compatibility is reported in fxStatus.runtimeParity.bakeCompatible.",
        inputSchema: {
            fxId: z.string().min(1).describe("FX Meta.Id or class name."),
            outputFolder: z.string().optional().describe("Optional Assets-relative target folder for the baked prefab."),
            palette: PALETTE_SCHEMA,
            scale: z.number().positive().optional().default(1.0).describe("Uniform scale factor applied to the baked prefab."),
            requireAuditPass: z.boolean().optional().default(true).describe("Require passing static and simulation audits before baking.")
        }
    },
    async (args, extra) => {
        try {
            const res = await runWithKeepAlive("bake_prefab", extra as ToolExtraContext, callOpts =>
                bridge.bakePrefab(args, callOpts)
            );
            return buildJsonToolResponse(res);
        } catch (err) {
            return buildErrorToolResponse("bake_prefab", err);
        }
    }
);

function spillJsonToDisk(toolName: string, rawData: unknown): string | null {
    try {
        const spillDir = path.join(bridge.projectRoot, ".isofx", "responses");
        fs.mkdirSync(spillDir, { recursive: true });
        const safeTool = toolName.replace(/[^a-z0-9_-]/gi, "_");
        const fileName = `${safeTool}_${Date.now()}.json`;
        const fullPath = path.join(spillDir, fileName);
        fs.writeFileSync(fullPath, JSON.stringify(rawData, null, 2), "utf8");
        return fullPath;
    } catch {
        return null;
    }
}

function buildJsonToolResponse(
    toolNameOrData: string | unknown,
    compactData?: unknown,
    rawData?: unknown,
    detail: DetailMode = "compact",
    maxBytesOverride?: number
) {
    const isSimple = arguments.length === 1;
    const toolName = isSimple ? "response" : String(toolNameOrData);
    const primary = isSimple ? toolNameOrData : compactData;
    const full = isSimple ? toolNameOrData : (rawData ?? compactData);

    const maxBytes = maxBytesOverride ?? resolveMaxInlineJsonBytes();
    const serialized = JSON.stringify(primary);
    const byteLen = Buffer.byteLength(serialized, "utf8");

    if (byteLen <= maxBytes) {
        return {
            content: [
                {
                    type: "text" as const,
                    text: serialized
                }
            ]
        };
    }

    const spillPath = spillJsonToDisk(toolName, detail === "full" ? full : primary);
    const primaryRecord =
        primary && typeof primary === "object" && !Array.isArray(primary)
            ? (primary as Record<string, unknown>)
            : null;
    const dataRecord =
        primaryRecord?.data && typeof primaryRecord.data === "object" && !Array.isArray(primaryRecord.data)
            ? (primaryRecord.data as Record<string, unknown>)
            : null;
    const fallbackObj = primaryRecord
        ? {
              truncated: true,
              inlineBytes: byteLen,
              maxInlineBytes: maxBytes,
              fullOutputPath: spillPath,
              availableKeys: Object.keys(primaryRecord).slice(0, 24),
              dataKeys: dataRecord ? Object.keys(dataRecord).slice(0, 24) : undefined,
              note: "Output exceeded inline JSON budget. Narrow your query (e.g. pass a single section, query filter, or fxId). If you have local file access, you can also read fullOutputPath with bounded slices/search.",
              summary: primaryRecord.summary,
              status: primaryRecord.status,
              passed: primaryRecord.passed,
              fxId: primaryRecord.fxId,
              count: primaryRecord.count,
              errorCount: primaryRecord.errorCount,
              warningCount: primaryRecord.warningCount,
              compilerErrors: primaryRecord.compilerErrors,
              issues: Array.isArray(primaryRecord.issues)
                  ? primaryRecord.issues.slice(0, 12)
                  : undefined
          }
        : {
              truncated: true,
              inlineBytes: byteLen,
              maxInlineBytes: maxBytes,
              fullOutputPath: spillPath,
              preview: serialized.slice(0, Math.min(2000, maxBytes))
          };

    return {
        content: [
            {
                type: "text" as const,
                text: JSON.stringify(fallbackObj)
            }
        ]
    };
}

function buildErrorToolResponse(toolName: string, err: unknown) {
    return {
        isError: true,
        content: [
            {
                type: "text" as const,
                text: formatToolError(toolName, err)
            }
        ]
    };
}

async function buildImageToolResponse(res: CaptureResponse, detail: DetailMode = "compact") {
    const primaryPath =
        (typeof res.mcpPreviewPath === "string" && res.mcpPreviewPath.trim()) ||
        (typeof res.filePath === "string" && res.filePath.trim()) ||
        "";
    if (!primaryPath) {
        throw new Error(`Capture '${res.action}' completed without a valid filePath/mcpPreviewPath.`);
    }

    const primaryImg = await bridge.readImageAsBase64(primaryPath, res.mcpPreviewMimeType);
    const content: Array<
        | {
              type: "image";
              data: string;
              mimeType: "image/png" | "image/jpeg";
          }
        | { type: "text"; text: string }
    > = [
        {
            type: "image" as const,
            data: primaryImg.data,
            mimeType: primaryImg.mimeType
        }
    ];

    const extraMeta = res.extraMetadata as Record<string, unknown> | undefined;
    const quadPreviewPath =
        (typeof res.diagnosticQuadPreviewPath === "string" && res.diagnosticQuadPreviewPath.trim()) ||
        (typeof extraMeta?.diagnosticQuadPreviewPath === "string" && String(extraMeta.diagnosticQuadPreviewPath).trim()) ||
        (typeof res.diagnosticQuadPath === "string" && res.diagnosticQuadPath.trim()) ||
        (typeof extraMeta?.diagnosticQuadPath === "string" && String(extraMeta.diagnosticQuadPath).trim()) ||
        "";
    const quadPreviewMime =
        res.diagnosticQuadPreviewMimeType ||
        (typeof extraMeta?.diagnosticQuadPreviewMimeType === "string"
            ? String(extraMeta.diagnosticQuadPreviewMimeType)
            : undefined);

    if (quadPreviewPath && quadPreviewPath !== primaryPath) {
        try {
            const quadImg = await bridge.readImageAsBase64(quadPreviewPath, quadPreviewMime);
            content.push({
                type: "image" as const,
                data: quadImg.data,
                mimeType: quadImg.mimeType
            });
        } catch {
            // Secondary quad image is optional if disabled or absent on disk.
        }
    }

    const telemetry = compactCaptureTelemetry(res, detail);
    const enrichedPayload = {
        ...telemetry,
        _mcpImage: {
            attached: true,
            images: content.length,
            mime: primaryImg.mimeType,
            bytes: primaryImg.byteLength,
            path: primaryImg.sourcePath
        }
    };

    content.push({
        type: "text" as const,
        text: JSON.stringify(enrichedPayload)
    });

    return { content };
}

function formatToolError(toolName: string, err: unknown): string {
    const msg = err instanceof Error ? err.message : String(err);
    return JSON.stringify({ error: true, tool: toolName, message: msg });
}

function installProcessGuards(): void {
    process.on("uncaughtException", err => {
        console.error("[IsoFx.MCP] Uncaught exception (server kept alive):", err);
    });

    process.on("unhandledRejection", reason => {
        console.error("[IsoFx.MCP] Unhandled rejection (server kept alive):", reason);
    });

    const shutdown = () => {
        bridge.stopKeepAlive();
        process.exit(0);
    };

    process.on("SIGINT", shutdown);
    process.on("SIGTERM", shutdown);
    process.stdin.on("close", () => {
        bridge.stopKeepAlive();
    });
}

async function main(): Promise<void> {
    installProcessGuards();
    bridge.startKeepAlive();
    const transport = new StdioServerTransport();
    await server.connect(transport);
}

main().catch(err => {
    bridge.stopKeepAlive();
    console.error("[IsoFx.MCP] Fatal server error:", err);
    process.exit(1);
});
