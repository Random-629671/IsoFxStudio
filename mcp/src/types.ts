export interface DaemonState {
    status: string;
    port: number;
    lastPort?: number;
    url: string;
    pid: number;
    unityVersion: string;
    projectRoot: string;
    rendersDir: string;
    updatedAtUtc: string;
}

export interface CompileStatus {
    status: "ready" | "compiling" | "reloading" | "compile_failed";
    isCompiling: boolean;
    isAwaitingReload?: boolean;
    isEditorReady?: boolean;
    lastCompileFailed: boolean;
    compilationGeneration?: number;
    pendingJobId?: string;
    lastCompletedJobId?: string;
    errors?: string[];
    updatedAtUtc: string;
}

export interface DaemonHealth {
    ok: boolean;
    status: string;
    port: number;
    url: string;
    daemonPid?: number;
    unityVersion: string;
    projectRoot: string;
    isCompiling: boolean;
    isAwaitingReload?: boolean;
    isEditorReady?: boolean;
    lastCompileFailed: boolean;
    compilationGeneration?: number;
    queuedTasks?: number;
    compilerErrors: string[];
    rendersDir: string;
}

export interface AuditIssue {
    severity: string;
    code: string;
    filePath: string;
    line: number;
    trackName?: string;
    trackTag?: string;
    timestamp?: number;
    message: string;
    fixHint?: string;
}

export interface TrackLifecycleSummary {
    tag: string;
    name: string;
    kind: string;
    dslMethod: string;
    sourceLocation: string;
    sourceFile: string;
    sourceLine: number;
    sourceEndLine: number;
    startTime: number;
    endTime: number;
    activeDuration: number;
    alphaStart: number;
    alphaPeak: number;
    alphaPreEnd: number;
    alphaEnd: number;
    lastVisibleAlpha: number;
    fadeOutDurationMs: number;
    minY: number;
    maxY: number;
    meanSaturation: number;
    hasAbruptPop: boolean;
    fixHint: string;
}

export interface ActionableFixStatus {
    severity: string;
    code: string;
    trackTag: string;
    trackName: string;
    sourceFile: string;
    line: number;
    timestamp: number;
    message: string;
    fixHint: string;
}

export interface HealthVerdictStatus {
    status: "Ready" | "PassWithWarnings" | "NeedsVisualTuning" | "FailedAudit" | "CompileFailed" | string;
    errorCount: number;
    warningCount: number;
    topActionableFixes: ActionableFixStatus[];
}

export interface FxMetadataStatus {
    fxId: string;
    displayName: string;
    className: string;
    category: string;
    budgetTier: string;
    executionMode: "Compiled" | "Pure" | "Scripted" | string;
    duration: number;
    effectiveTotalDuration: number;
    isLooping: boolean;
    previewStage: string;
    previewFraming: string;
    usesLegacySharedShaders: boolean;
    sourceFiles: string[];
}

export interface ShaderDirectiveStatus {
    blend: string;
    blendOp: string;
    offset: string;
    colorMask: string;
    zWrite: string;
    zTest: string;
    queue: string;
    renderType: string;
    cull: string;
    alphaMode: string;
    normalSpace: string;
    requireDepth: boolean;
    requireOpaque: boolean;
    darkCoreContrast: string;
    vertexColor: string;
    floorClip: string;
}

export interface ShaderUniformStatus {
    name: string;
    type: string;
    defaultValue: string;
}

export interface CustomShaderStatus {
    customShaderId: string;
    shaderName: string;
    snippetPath: string;
    generatedShaderPath: string;
    compiledOk: boolean;
    isStale: boolean;
    inCatalog: boolean;
    includes: string[];
    directives: ShaderDirectiveStatus;
    uniforms: ShaderUniformStatus[];
    errors: string[];
    warnings: string[];
}

export interface CustomIncludeStatus {
    assetPath: string;
    valid: boolean;
    errors: string[];
}

export interface CustomSvgStatus {
    relativePath: string;
    assetPath: string;
    generatedCsPath: string;
    embeddedInGeneratedCs: boolean;
    isStale: boolean;
    valid: boolean;
    errors: string[];
}

export interface Shape2DStatus {
    name: string;
    resolution: number;
    width: number;
    height: number;
    gridCols: number;
    gridRows: number;
    isFlipbook: boolean;
    isRamp: boolean;
    activePixelCount: number;
    occupancyRatio: number;
    tightUvBounds: [number, number, number, number];
}

export interface Mesh3DStatus {
    name: string;
    vertices: number;
    triangles: number;
    boundsSize: [number, number, number];
    degenerateTriangleCount: number;
    degenerateRatio: number;
    maxSpineKinkAngleDeg: number;
    hasTangledSpine: boolean;
    silhouetteSolidity: number;
    meanSilhouetteOverlap: number;
    hasBlobSilhouette: boolean;
    uvStretchRatio: number;
    hasUvStretch: boolean;
    hasNormalAnomaly: boolean;
    isClosedInverted: boolean;
    hasAnyError: boolean;
    hasAnyIssue: boolean;
}

export interface CustomAssetsStatus {
    shaders: CustomShaderStatus[];
    includes: CustomIncludeStatus[];
    svgs: CustomSvgStatus[];
    shapes2D: Shape2DStatus[];
    meshes3D: Mesh3DStatus[];
}

export interface BudgetMetricStatus {
    actual: number;
    limit: number;
    utilizationPercent: number;
    exceeded: boolean;
}

export interface FloorBudgetMetricStatus {
    actual: number;
    limit: number;
    clippingDepthMeters: number;
    exceeded: boolean;
}

export interface BudgetUtilizationStatus {
    emitters: BudgetMetricStatus;
    peakAliveParticles: BudgetMetricStatus;
    drawCalls: BudgetMetricStatus;
    p95HardOverdraw: BudgetMetricStatus;
    maxHeightY: BudgetMetricStatus;
    minFloorY: FloorBudgetMetricStatus;
    customShapes2D: BudgetMetricStatus;
    customMeshVertices: BudgetMetricStatus;
    customMeshTriangles: BudgetMetricStatus;
    peakDistortionTracks: BudgetMetricStatus;
}

export interface OffscreenTrackStatus {
    tag: string;
    name: string;
    kind: string;
    offscreenFrames: number;
    visibleFrames: number;
    firstOffscreenTime: number;
}

export interface SpatialAndFramingStatus {
    hasValidBounds: boolean;
    boundsMin: [number, number, number] | null;
    boundsMax: [number, number, number] | null;
    boundsSize: [number, number, number] | null;
    boundsRadius: number;
    appliedCameraDistance: number;
    peakViewportCoverage: number;
    offscreenTrackCount: number;
    offscreenTracks: OffscreenTrackStatus[];
    framingStatus: "Fit" | "ClippedTop" | "ClippedEdges" | "TooSmall" | string;
}

export interface OverdrawStatus {
    peakHardLayers: number;
    p95HardLayers: number;
    meanHardLayers: number;
    peakSoftHaloLayers: number;
    meanSoftHaloLayers: number;
    rawGeometryPeakLayers: number;
    elevatedCoverageRatio: number;
    peakCoverageRatio: number;
    sustainedCameraOcclusionSeconds: number;
}

export interface ContinuityStatus {
    abruptPopCount: number;
    flickerCount: number;
    teleportDiscontinuityCount: number;
    zFightPairCount: number;
    loopSeamParticleDelta: number;
    loopSeamPositionDelta: number;
}

export interface AoeFootprintStatus {
    evaluated: boolean;
    centroidOffset: number;
    maxRadius: number;
    symmetryRatio: number;
}

export interface VisualHealthStatus {
    meanLuminance: number;
    peakLuminance: number;
    neutralMeanSaturation: number;
    neutralBlowoutWhiteRatio: number;
    daylightMeanSaturation: number;
    daylightContrastDelta: number;
    darkMeanSaturation: number;
    deadFrameCount: number;
    deadFrameTimestamps: number[];
    overdraw: OverdrawStatus;
    continuity: ContinuityStatus;
    aoeFootprint: AoeFootprintStatus;
}

export interface ActStatus {
    index: number;
    preset: string;
    windupDuration: number;
    hitTimestamp: number;
    hitStopDuration: number;
    recoveryDuration: number;
    cameraShakeAmp: number;
    knockbackDistance: number;
    hasOpticalPunch: boolean;
    particleCountAtHit: number;
    hasValidBoundsAtHit: boolean;
    activeTracksAtHit: string[];
}

export interface TrackStatus {
    tag: string;
    name: string;
    kind: string;
    dslMethod: string;
    shaderSource: "Custom" | "LegacyRecipe" | "Light" | string;
    customShaderId: string;
    recipeId: string;
    blendMode: string;
    customShapeName: string;
    customMeshName: string;
    vertexCount: number;
    triangleCount: number;
    peakParticles: number;
    peakTrailPoints: number;
    hasValidBounds: boolean;
    worldBoundsMin: [number, number, number] | null;
    worldBoundsMax: [number, number, number] | null;
    hasScreenBBox: boolean;
    screenBBoxNorm: [number, number, number, number] | null;
    offscreenFrames: number;
    visibleFrames: number;
    isClippingFloor: boolean;
    isPreviewOnly: boolean;
    sourceFile: string;
    sourceLine: number;
    sourceEndLine: number;
    startTime: number;
    endTime: number;
    activeDuration: number;
    alphaStart: number;
    alphaPeak: number;
    alphaPreEnd: number;
    alphaEnd: number;
    fadeOutDurationMs: number;
    meanSaturation: number;
    hasAbruptPop: boolean;
    fixHint: string;
}

export interface RuntimeParityStatus {
    compiledOk: boolean;
    previewTrackCount: number;
    runtimeTrackCount: number;
    trackCountDelta: number;
    boundsDelta: number;
    bakeCompatible: boolean;
    bakeWarnings: string[];
}

export interface FxStatusSnapshot {
    healthVerdict: HealthVerdictStatus;
    metadata: FxMetadataStatus;
    customAssets: CustomAssetsStatus;
    budgetUtilization: BudgetUtilizationStatus;
    spatialAndFraming: SpatialAndFramingStatus;
    visualHealth: VisualHealthStatus;
    acts: ActStatus[];
    tracks: TrackStatus[];
    runtimeParity: RuntimeParityStatus;
}

export interface AuditReportResponse {
    status?: string;
    jobId?: string;
    fxId: string;
    passed: boolean;
    metrics?: Record<string, unknown>;
    issues?: AuditIssue[];
    trackLifecycles?: TrackLifecycleSummary[];
    compilerErrors?: string[];
    fxStatus?: FxStatusSnapshot;
    reports?: AuditReportResponse[];
    error?: string;
}

export interface CaptureResponse {
    success: boolean;
    action: string;
    fxId: string;
    filePath: string;
    mcpPreviewPath?: string;
    mcpPreviewMimeType?: string;
    width: number;
    height: number;
    perspective: string;
    diagnosticMode: string;
    lighting: string;
    palette: string;
    seed: number;
    duration: number;
    frameCount: number;
    appliedCameraDistance?: number;
    diagnosticQuadPath?: string;
    diagnosticQuadPreviewPath?: string;
    diagnosticQuadPreviewMimeType?: string;
    tracks?: Array<Record<string, unknown>>;
    anomalies?: Array<Record<string, unknown>>;
    trackLifecycles?: TrackLifecycleSummary[];
    extraMetadata?: Record<string, unknown>;
    error?: string;
    [key: string]: unknown;
}

export interface ExportDebugResponse extends CaptureResponse {
    fps?: number;
    tileSize?: number;
    prioritizeHighResSheet?: boolean;
    diagnosticQuadPath?: string;
    diagnosticQuadPreviewPath?: string;
    diagnosticQuadPreviewMimeType?: string;
    telemetryJsonPath?: string;
    videoPaths?: string[];
    generatedFiles?: string[];
    summary?: string;
}

export interface ScaffoldFxResponse {
    success: boolean;
    fxId: string;
    className: string;
    folderPath?: string;
    filePath: string;
    commonHlslPath?: string;
    shaderSnippetPaths?: string[];
    generatedFiles?: string[];
    templateType: string;
    staticAuditPassed: boolean;
    shadersCompiled?: boolean;
    shaderCompileErrors?: string[];
    error?: string;
}

export interface BakePrefabResponse {
    success: boolean;
    fxId: string;
    prefabPath: string;
    materialPaths: string[];
    meshPaths: string[];
    texturePaths: string[];
    error?: string;
}

export interface VideoExportResponse extends CaptureResponse {
    fps?: number;
    playlistCount?: number;
    generatedFiles?: string[];
    summary?: string;
}

export interface ShaderCompileMessageDto {
    severity: string;
    line: number;
    snippetLine: number;
    message: string;
    details: string;
}

export interface WriteFxAssetResponse {
    success: boolean;
    assetType?: "csharp" | "svg" | "customShader" | "hlslInclude" | string;
    filePath?: string;
    assetPath?: string;
    fxClassName?: string;
    staticAuditPassed?: boolean;
    staticIssues?: Array<{
        severity: string;
        code: string;
        line: number;
        filePath: string;
        message: string;
        fixHint?: string;
    }>;
    parsedSvgCount?: number;
    generatedFilePath?: string;
    generatedFileUpdated?: boolean;
    shaderCompiled?: boolean;
    customShaderId?: string;
    shaderName?: string;
    snippetPath?: string;
    generatedShaderPath?: string;
    errors?: string[];
    warnings?: string[];
    shaderMessages?: ShaderCompileMessageDto[];
    isCompiling?: boolean;
    error?: string;
    [key: string]: unknown;
}

export interface WriteFxAssetsBatchResponse {
    success: boolean;
    fxClassName?: string;
    writtenCount?: number;
    files?: Array<{
        assetPath: string;
        filePath: string;
        assetType: string;
    }>;
    syncedSvgs?: number;
    compiledShaders?: number;
    catalogUpdated?: boolean;
    staticAuditPassed?: boolean;
    staticIssues?: Array<Record<string, unknown>>;
    shaders?: Array<Record<string, unknown>>;
    errors?: string[];
    warnings?: string[];
    refreshTriggered?: boolean;
    isCompiling?: boolean;
    error?: string;
    [key: string]: unknown;
}

export interface DeleteFxAssetResponse {
    success: boolean;
    deletedAssetPath?: string;
    deletedFilePath?: string;
    deletedAssetType?: string;
    fxClassName?: string;
    orphanShadersCleaned?: boolean;
    generatedSvgBundleUpdated?: boolean;
    folderRemoved?: boolean;
    catalogUpdated?: boolean;
    refreshTriggered?: boolean;
    isCompiling?: boolean;
    error?: string;
}

export interface ListFxAssetsResponse {
    success: boolean;
    fxClassName?: string;
    folderPath?: string;
    isFolderDefinition?: boolean;
    fileCount?: number;
    files?: Array<{
        fileName: string;
        relativePath: string;
        assetPath: string;
        assetType: string;
        isGenerated: boolean;
        sizeBytes: number;
        lastModifiedUtc: string;
    }>;
    folderCount?: number;
    folders?: Array<Record<string, unknown>>;
    flatFileCount?: number;
    flatFiles?: Array<Record<string, unknown>>;
    error?: string;
}

export interface ReadFxAssetResponse {
    success: boolean;
    fxClassName?: string;
    fileName?: string;
    relativePath?: string;
    assetPath?: string;
    filePath?: string;
    assetType?: string;
    sizeBytes?: number;
    content?: string;
    error?: string;
}

export interface SyncCustomAssetsResponse {
    success: boolean;
    syncedFolders?: number;
    syncedSvgs?: number;
    compiledShaders?: number;
    errors?: string[];
    warnings?: string[];
    folders?: Array<Record<string, unknown>>;
    isCompiling?: boolean;
    error?: string;
}

export interface GetFxStatusResponse {
    success: boolean;
    fxId?: string;
    className?: string;
    includeSimMetrics?: boolean;
    passed?: boolean;
    daemon?: Record<string, unknown>;
    definitionCount?: number;
    definitions?: Array<Record<string, unknown>>;
    issues?: AuditIssue[];
    fxStatus?: FxStatusSnapshot;
    error?: string;
}

export interface GenerateCustomShaderResponse {
    success: boolean;
    assetType?: string;
    fxClassName?: string;
    compiledCount?: number;
    written?: boolean;
    shaderCompiled?: boolean;
    customShaderId?: string;
    shaderName?: string;
    filePath?: string;
    snippetPath?: string;
    generatedShaderPath?: string;
    errors?: string[];
    warnings?: string[];
    shaderMessages?: ShaderCompileMessageDto[];
    shaders?: Array<Record<string, unknown>>;
    error?: string;
    [key: string]: unknown;
}

export interface InspectDefinitionSourceResponse {
    success: boolean;
    fxId?: string;
    className?: string;
    fileName?: string;
    assetPath?: string;
    filePath?: string;
    assetType?: string;
    sourceCode?: string;
    files?: Array<{
        fileName: string;
        assetPath: string;
        filePath: string;
        assetType: string;
        content: string;
    }>;
    error?: string;
}
