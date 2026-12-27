using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Editor.CustomAssets;
using UnityEditor;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxPreviewDaemon {
        private static void ExecuteWriteFxAsset(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "write_fx_asset",
                    reason: "Unity Editor is currently compiling or reloading assemblies. Retry write_fx_asset once ready.",
                    retryPayload: args);
                return;
            }

            task.ResponseJson = ExecuteWriteFxAssetJson(args, defaultRefreshAssets: true, out int statusCode);
            task.StatusCode = statusCode;
        }

        private static void ExecuteGenerateCustomShader(Dictionary<string, object> args, QueuedHttpTask task) {
            if (IsoFxCompileStateTracker.IsCompiling || IsoFxCompileStateTracker.IsAwaitingAssemblyReload) {
                task.StatusCode = 503;
                task.ResponseJson = BuildReloadingEnvelopeJson(
                    "reloading",
                    jobId: null,
                    retryAction: "generate_custom_shader",
                    reason: "Unity Editor is currently compiling or reloading assemblies. Retry generate_custom_shader once ready.",
                    retryPayload: args);
                return;
            }

            task.ResponseJson = ExecuteGenerateCustomShaderJson(args, out int statusCode);
            task.StatusCode = statusCode;
        }

        internal static string ExecuteWriteFxAssetJson(
            Dictionary<string, object> args,
            bool defaultRefreshAssets,
            out int statusCode) {
            var warnings = new List<string>(2);
            if (!TryResolveTargetPathInsideDefinitions(
                    args,
                    out string fullTargetPath,
                    out string assetRelPath,
                    out int resolveErrorCode,
                    out string resolveErrorMsg)) {
                statusCode = resolveErrorCode;
                return BuildErrorEnvelopeJson(
                    status: resolveErrorCode == 403 ? "access_denied" : "validation_failed",
                    summary: resolveErrorMsg,
                    code: resolveErrorCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                    message: resolveErrorMsg,
                    fix: "Provide a valid file path inside Assets/External/FxStudio/Definitions/<FxClassName>/.",
                    warnings: warnings);
            }

            string extKind = ClassifyAllowedDefinitionExtension(assetRelPath);
            if (string.IsNullOrEmpty(extKind)) {
                statusCode = 403;
                string msg = $"Forbidden asset path or extension '{assetRelPath}'. Only .cs, .svg, .hlsl include helpers, {FxCustomShaderGenerator.SnippetExtension}, and {FxCustomShaderGenerator.BundleExtension} inside Assets/External/FxStudio/Definitions/<FxClassName>/ are permitted (Generated/ and .Generated.cs are managed automatically).";
                return BuildErrorEnvelopeJson(
                    status: "access_denied",
                    summary: msg,
                    code: "FX_EXTENSION_FORBIDDEN",
                    message: msg,
                    fix: $"Use an allowed extension (.cs, .svg, .hlsl, {FxCustomShaderGenerator.SnippetExtension}, {FxCustomShaderGenerator.BundleExtension}) outside Generated/.",
                    file: assetRelPath,
                    warnings: warnings);
            }

            if (!TryExtractContentString(args, warnings, out string content)) {
                statusCode = 400;
                const string msg = "Provide non-null 'content' to write.";
                return BuildErrorEnvelopeJson(
                    status: "validation_failed",
                    summary: msg,
                    code: "FX_MISSING_CONTENT",
                    message: msg,
                    fix: "Include a string 'content' field in the request body.",
                    file: assetRelPath,
                    warnings: warnings);
            }

            bool overwrite = GetBool(args, "overwrite", true);
            if (!overwrite && File.Exists(fullTargetPath)) {
                statusCode = 409;
                string msg = $"Asset already exists at '{assetRelPath}' and overwrite is false.";
                return BuildErrorEnvelopeJson(
                    status: "conflict",
                    summary: msg,
                    code: "FX_FILE_EXISTS",
                    message: msg,
                    fix: "Pass overwrite=true to replace the existing file.",
                    file: assetRelPath,
                    warnings: warnings);
            }

            string fxClassName = string.Empty;
            string fxFolderAssetPath = string.Empty;
            if (string.Equals(extKind, "hlsl", StringComparison.Ordinal) ||
                string.Equals(extKind, "hlsl_include", StringComparison.Ordinal) ||
                string.Equals(extKind, "svg", StringComparison.Ordinal)) {
                if (!FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(assetRelPath, out fxClassName, out fxFolderAssetPath)) {
                    statusCode = 400;
                    string msg = $"Asset '{assetRelPath}' must reside inside a subfolder Definitions/<FxClassName>/.";
                    return BuildErrorEnvelopeJson(
                        status: "validation_failed",
                        summary: msg,
                        code: "FX_SUBFOLDER_REQUIRED",
                        message: msg,
                        fix: "Write custom shaders/includes/SVGs inside Assets/External/FxStudio/Definitions/<FxClassName>/.",
                        file: assetRelPath,
                        warnings: warnings);
                }
            }

            bool refreshAssets = GetBool(args, "refreshAssets", defaultRefreshAssets);
            string normalizedContent = content.Replace("\r\n", "\n");
            string parentDir = Path.GetDirectoryName(fullTargetPath);
            if (!string.IsNullOrEmpty(parentDir)) {
                Directory.CreateDirectory(parentDir);
            }

            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                File.WriteAllText(fullTargetPath, normalizedContent, utf8NoBom);

                if (string.Equals(extKind, "hlsl", StringComparison.Ordinal)) {
                    if (refreshAssets) {
                        AssetDatabase.ImportAsset(
                            assetRelPath,
                            ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    }

                    FxCustomShaderCompileResult compileRes = FxCustomShaderGenerator.GenerateAndVerifySnippet(
                        fxClassName,
                        assetRelPath,
                        updateCatalog: true);

                    statusCode = 200;
                    return BuildShaderCompileResponseJson(compileRes, fullTargetPath, assetRelPath, written: true, warnings);
                }

                if (string.Equals(extKind, "hlsl_include", StringComparison.Ordinal)) {
                    if (refreshAssets) {
                        AssetDatabase.ImportAsset(
                            assetRelPath,
                            ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    }

                    var incErrors = new List<string>(4);
                    var incMsgs = new List<FxShaderCompileMessage>(4);
                    FxCustomShaderGenerator.ValidateIncludeSource(normalizedContent, assetRelPath, incErrors, incMsgs);

                    List<FxCustomShaderCompileResult> dependentRes = incErrors.Count == 0
                        ? FxCustomShaderGenerator.SyncFolderSnippets(fxClassName, fxFolderAssetPath, updateCatalog: true)
                        : new List<FxCustomShaderCompileResult>(0);

                    var errList = new List<object>(incErrors.Count);
                    var errorsWithFix = new List<object>(incErrors.Count);
                    for (int i = 0; i < incErrors.Count; i++) {
                        errList.Add(incErrors[i]);
                    }

                    AppendShaderMessagesToErrorsWithFix(
                        incMsgs,
                        incErrors,
                        assetRelPath,
                        "FX_HLSL_INCLUDE_INVALID",
                        "Fix the HLSL include directive or syntax error and retry.",
                        errorsWithFix);

                    bool allDependentsOk = incErrors.Count == 0;
                    var shaderList = new List<object>(dependentRes.Count);
                    for (int i = 0; i < dependentRes.Count; i++) {
                        FxCustomShaderCompileResult r = dependentRes[i];
                        if (!r.Success) {
                            allDependentsOk = false;
                            for (int e = 0; e < r.Errors.Count; e++) {
                                errList.Add(r.Errors[e]);
                            }

                            AppendShaderMessagesToErrorsWithFix(
                                r.ShaderMessages,
                                r.Errors,
                                r.SnippetAssetPath ?? assetRelPath,
                                "FX_SHADER_COMPILE_FAILED",
                                "Fix the dependent shader compilation error caused by this include.",
                                errorsWithFix);
                        }

                        warnings.AddRange(r.Warnings);
                        shaderList.Add(BuildShaderCompileResponseDictionary(
                            r,
                            !string.IsNullOrEmpty(r.SnippetAssetPath) ? Path.GetFullPath(r.SnippetAssetPath) : string.Empty,
                            r.SnippetAssetPath ?? string.Empty,
                            written: false));
                    }

                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "assetType", "hlslInclude" },
                        { "filePath", fullTargetPath },
                        { "assetPath", assetRelPath },
                        { "fxClassName", fxClassName },
                        { "recompiledShaders", dependentRes.Count },
                        { "errors", errList },
                        { "shaders", shaderList },
                        { "isCompiling", false }
                    };

                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: allDependentsOk,
                        status: allDependentsOk ? "completed" : "shader_compile_failed",
                        summary: allDependentsOk
                            ? $"Wrote HLSL include '{assetRelPath}' and recompiled {dependentRes.Count} dependent shader(s)."
                            : $"Wrote HLSL include '{assetRelPath}', but validation/recompilation failed ({errorsWithFix.Count} error(s)).",
                        data: payload,
                        errorsWithFix: errorsWithFix,
                        warnings: warnings,
                        topLevelExtras: payload);
                }

                if (string.Equals(extKind, "svg", StringComparison.Ordinal)) {
                    if (refreshAssets) {
                        AssetDatabase.ImportAsset(
                            assetRelPath,
                            ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    }

                    FxSvgSyncResult svgRes = FxSvgCodeGenerator.SyncFolderSvgs(
                        fxClassName,
                        fxFolderAssetPath,
                        importIfChanged: refreshAssets);

                    var svgErrors = new List<object>(svgRes.Errors.Count);
                    var errorsWithFix = new List<object>(svgRes.Errors.Count);
                    for (int i = 0; i < svgRes.Errors.Count; i++) {
                        svgErrors.Add(svgRes.Errors[i]);
                        errorsWithFix.Add(MakeErrorWithFix(
                            "FX_SVG_INVALID",
                            svgRes.Errors[i],
                            "Fix the SVG XML/path syntax and re-write the file.",
                            file: assetRelPath));
                    }

                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "assetType", "svg" },
                        { "filePath", fullTargetPath },
                        { "assetPath", assetRelPath },
                        { "fxClassName", fxClassName },
                        { "parsedSvgCount", svgRes.ParsedSvgCount },
                        { "generatedFilePath", svgRes.GeneratedAssetPath ?? string.Empty },
                        { "generatedFileUpdated", svgRes.GeneratedFileUpdated },
                        { "errors", svgErrors },
                        { "isCompiling", EditorApplication.isCompiling || IsoFxCompileStateTracker.IsCompiling }
                    };

                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: svgRes.Success,
                        status: svgRes.Success ? "completed" : "svg_invalid",
                        summary: svgRes.Success
                            ? $"Wrote SVG '{assetRelPath}' and synced {svgRes.ParsedSvgCount} SVG(s)."
                            : $"Wrote SVG '{assetRelPath}', but parsing failed ({errorsWithFix.Count} error(s)).",
                        data: payload,
                        errorsWithFix: errorsWithFix,
                        warnings: warnings,
                        topLevelExtras: payload);
                }

                if (FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(assetRelPath, out string csFxClass, out string csFxFolder)) {
                    string fullCsFolder = Path.GetFullPath(csFxFolder);
                    if (Directory.Exists(fullCsFolder) &&
                        Directory.GetFiles(fullCsFolder, "*.svg", SearchOption.AllDirectories).Length > 0) {
                        FxSvgCodeGenerator.SyncFolderSvgs(csFxClass, csFxFolder, importIfChanged: refreshAssets);
                    }
                }

                FxAuditReport staticReport = IsoFxStaticAuditor.AuditFile(fullTargetPath);
                if (refreshAssets) {
                    AssetDatabase.ImportAsset(assetRelPath, ImportAssetOptions.ForceUpdate);
                }

                var staticIssues = new List<object>(staticReport.Issues.Count);
                for (int i = 0; i < staticReport.Issues.Count; i++) {
                    FxAuditIssue issue = staticReport.Issues[i];
                    staticIssues.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "severity", issue.Severity.ToString() },
                        { "code", issue.Code ?? string.Empty },
                        { "line", issue.Line },
                        { "filePath", issue.FilePath ?? string.Empty },
                        { "message", issue.Message ?? string.Empty },
                        { "fixHint", issue.FixHint ?? string.Empty }
                    });
                }

                bool ok = staticReport.Passed;
                List<object> csErrorsWithFix = MapAuditReportErrorsWithFix(staticReport);
                AppendAuditReportWarnings(staticReport, warnings);

                var csPayload = new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "assetType", "csharp" },
                    { "filePath", fullTargetPath },
                    { "assetPath", assetRelPath },
                    { "staticAuditPassed", staticReport.Passed },
                    { "staticIssues", staticIssues },
                    { "refreshTriggered", refreshAssets },
                    { "isCompiling", EditorApplication.isCompiling || IsoFxCompileStateTracker.IsCompiling }
                };

                var nextSteps = new List<object>();
                if (ok) {
                    nextSteps.Add(MakeNextStep(
                        "compile_and_audit",
                        "Compile the C# file and run strict simulation audit.",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "fxId", !string.IsNullOrEmpty(csFxClass) ? csFxClass : Path.GetFileNameWithoutExtension(fullTargetPath) },
                            { "auditProfile", "Strict" }
                        }));
                } else {
                    nextSteps.Add(MakeNextStep(
                        "write_fx_asset",
                        "Fix the static audit errorsWithFix and re-write the file.",
                        new Dictionary<string, object>(StringComparer.Ordinal) {
                            { "path", assetRelPath }
                        }));
                }

                statusCode = 200;
                return BuildAciEnvelopeJson(
                    ok: ok,
                    status: ok ? "completed" : "static_audit_failed",
                    summary: ok
                        ? $"Wrote '{assetRelPath}' and passed static audit."
                        : $"Wrote '{assetRelPath}', but static audit failed with {csErrorsWithFix.Count} error(s).",
                    data: csPayload,
                    errorsWithFix: csErrorsWithFix,
                    warnings: warnings,
                    nextSteps: nextSteps,
                    topLevelExtras: csPayload);
            }
        }

        internal static string ExecuteGenerateCustomShaderJson(
            Dictionary<string, object> args,
            out int statusCode) {
            var warnings = new List<string>(2);
            string fxClassName = GetString(args, "fxClassName", string.Empty);
            if (string.IsNullOrWhiteSpace(fxClassName)) {
                fxClassName = GetString(args, "className", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(fxClassName)) {
                fxClassName = GetFxIdCanonical(args, warnings, allowClassNameFallback: false);
            }

            string snippetName = GetString(args, "snippetName", string.Empty);
            if (string.IsNullOrWhiteSpace(snippetName)) {
                snippetName = GetString(args, "fileName", string.Empty);
            }

            string rawPath = GetString(args, "snippetPath", string.Empty);
            if (string.IsNullOrWhiteSpace(rawPath)) {
                rawPath = GetString(args, "relativePath", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(rawPath)) {
                rawPath = GetString(args, "path", string.Empty);
            }

            using (FxCustomAssetPostprocessor.SuppressAutoSync()) {
                bool hasSnippetPathArgs = !string.IsNullOrWhiteSpace(rawPath) || !string.IsNullOrWhiteSpace(snippetName);
                if (!hasSnippetPathArgs && !string.IsNullOrWhiteSpace(fxClassName)) {
                    string resolvedFolder = ResolveFxFolderOrClassName(fxClassName);
                    if (!IsSafeSinglePathSegment(resolvedFolder)) {
                        statusCode = 403;
                        string msg = $"Access denied: invalid fxClassName '{fxClassName}'.";
                        return BuildErrorEnvelopeJson("access_denied", msg, "FX_PATH_FORBIDDEN", msg, "Provide a valid single-segment FX class name or Meta.Id.", warnings: warnings);
                    }

                    string folderAsset = $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{resolvedFolder}";
                    string fullFolder = Path.GetFullPath(Path.Combine(IsoFxCompileStateTracker.CachedProjectRoot, folderAsset));
                    string defsRootNorm = GetNormalizedDefinitionsRootFull();
                    if (!fullFolder.StartsWith(defsRootNorm, StringComparison.OrdinalIgnoreCase)) {
                        statusCode = 403;
                        const string msg = "Access denied: path must reside strictly inside Assets/External/FxStudio/Definitions/.";
                        return BuildErrorEnvelopeJson("access_denied", msg, "FX_PATH_FORBIDDEN", msg, "Target only folders under Assets/External/FxStudio/Definitions/.", warnings: warnings);
                    }

                    List<FxCustomShaderCompileResult> batch = FxCustomShaderGenerator.SyncFolderSnippets(
                        resolvedFolder,
                        folderAsset,
                        updateCatalog: true);

                    bool allOk = true;
                    var shaderList = new List<object>(batch.Count);
                    var allErrors = new List<object>();
                    var errorsWithFix = new List<object>();
                    for (int i = 0; i < batch.Count; i++) {
                        FxCustomShaderCompileResult r = batch[i];
                        if (!r.Success) {
                            allOk = false;
                            for (int e = 0; e < r.Errors.Count; e++) {
                                allErrors.Add(r.Errors[e]);
                            }

                            AppendShaderMessagesToErrorsWithFix(
                                r.ShaderMessages,
                                r.Errors,
                                r.SnippetAssetPath ?? folderAsset,
                                "FX_SHADER_COMPILE_FAILED",
                                "Fix the HLSL shader error at the reported line and retry.",
                                errorsWithFix);
                        }

                        warnings.AddRange(r.Warnings);
                        shaderList.Add(BuildShaderCompileResponseDictionary(
                            r,
                            !string.IsNullOrEmpty(r.SnippetAssetPath) ? Path.GetFullPath(r.SnippetAssetPath) : string.Empty,
                            r.SnippetAssetPath ?? string.Empty,
                            written: false));
                    }

                    var payload = new Dictionary<string, object>(StringComparer.Ordinal) {
                        { "fxClassName", resolvedFolder },
                        { "compiledCount", batch.Count },
                        { "errors", allErrors },
                        { "shaders", shaderList }
                    };

                    statusCode = 200;
                    return BuildAciEnvelopeJson(
                        ok: allOk,
                        status: allOk ? "completed" : "shader_compile_failed",
                        summary: allOk
                            ? $"Compiled {batch.Count} shader snippet(s)/section(s) in '{resolvedFolder}'."
                            : $"Shader compilation failed in '{resolvedFolder}' ({errorsWithFix.Count} error(s)).",
                        data: payload,
                        errorsWithFix: errorsWithFix,
                        warnings: warnings,
                        topLevelExtras: payload);
                }

                var pathResolveArgs = new Dictionary<string, object>(StringComparer.Ordinal);
                if (!string.IsNullOrWhiteSpace(rawPath)) {
                    string normalizedRaw = rawPath.Replace('\\', '/');
                    if (!normalizedRaw.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase) &&
                        !normalizedRaw.EndsWith(FxCustomShaderGenerator.BundleExtension, StringComparison.OrdinalIgnoreCase) &&
                        normalizedRaw.IndexOf('.') < 0) {
                        normalizedRaw += FxCustomShaderGenerator.SnippetExtension;
                    }

                    pathResolveArgs["relativePath"] = normalizedRaw;
                    if (!string.IsNullOrWhiteSpace(fxClassName)) {
                        pathResolveArgs["fxClassName"] = fxClassName;
                    }
                } else {
                    string fileName = snippetName.Trim();
                    if (!fileName.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase) &&
                        !fileName.EndsWith(FxCustomShaderGenerator.BundleExtension, StringComparison.OrdinalIgnoreCase)) {
                        fileName += FxCustomShaderGenerator.SnippetExtension;
                    }

                    pathResolveArgs["fxClassName"] = fxClassName;
                    pathResolveArgs["fileName"] = fileName;
                }

                if (!TryResolveTargetPathInsideDefinitions(
                        pathResolveArgs,
                        out string fullSnippetPath,
                        out string snippetRelAssetPath,
                        out int errCode,
                        out string errMsg)) {
                    statusCode = errCode;
                    return BuildErrorEnvelopeJson(
                        status: errCode == 403 ? "access_denied" : "validation_failed",
                        summary: errMsg,
                        code: errCode == 403 ? "FX_PATH_FORBIDDEN" : "FX_INVALID_PATH",
                        message: errMsg,
                        fix: "Provide a valid shader snippet or bundle path inside Assets/External/FxStudio/Definitions/<FxClassName>/.",
                        warnings: warnings);
                }

                if (!string.Equals(ClassifyAllowedDefinitionExtension(snippetRelAssetPath), "hlsl", StringComparison.Ordinal)) {
                    statusCode = 403;
                    string msg = $"Custom shader source must use '{FxCustomShaderGenerator.SnippetExtension}' or '{FxCustomShaderGenerator.BundleExtension}' inside Assets/External/FxStudio/Definitions/<FxClassName>/.";
                    return BuildErrorEnvelopeJson("access_denied", msg, "FX_EXTENSION_FORBIDDEN", msg, $"Use '{FxCustomShaderGenerator.SnippetExtension}' or '{FxCustomShaderGenerator.BundleExtension}'.", file: snippetRelAssetPath, warnings: warnings);
                }

                if (!FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(snippetRelAssetPath, out string resolvedFxClass, out _)) {
                    statusCode = 400;
                    string msg = $"Custom shader '{snippetRelAssetPath}' must reside inside Definitions/<FxClassName>/.";
                    return BuildErrorEnvelopeJson("validation_failed", msg, "FX_SUBFOLDER_REQUIRED", msg, "Move the shader file inside Assets/External/FxStudio/Definitions/<FxClassName>/.", file: snippetRelAssetPath, warnings: warnings);
                }

                bool wrote = false;
                if (TryExtractContentString(args, warnings, out string hlslContent)) {
                    string parentDir = Path.GetDirectoryName(fullSnippetPath);
                    if (!string.IsNullOrEmpty(parentDir)) {
                        Directory.CreateDirectory(parentDir);
                    }

                    var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                    File.WriteAllText(fullSnippetPath, hlslContent.Replace("\r\n", "\n"), utf8NoBom);
                    wrote = true;
                    AssetDatabase.ImportAsset(
                        snippetRelAssetPath,
                        ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                } else if (!File.Exists(fullSnippetPath)) {
                    statusCode = 404;
                    string msg = $"Custom shader snippet not found at '{snippetRelAssetPath}' and no 'content' was provided.";
                    return BuildErrorEnvelopeJson("not_found", msg, "FX_ASSET_NOT_FOUND", msg, "Provide 'content' or ensure the shader file exists before compiling.", file: snippetRelAssetPath, warnings: warnings);
                }

                FxCustomShaderCompileResult compileRes = FxCustomShaderGenerator.GenerateAndVerifySnippet(
                    resolvedFxClass,
                    snippetRelAssetPath,
                    updateCatalog: true);

                statusCode = 200;
                return BuildShaderCompileResponseJson(compileRes, fullSnippetPath, snippetRelAssetPath, wrote, warnings);
            }
        }

        private static void AppendShaderMessagesToErrorsWithFix(
            List<FxShaderCompileMessage> shaderMessages,
            List<string> fallbackErrors,
            string assetRelPath,
            string errorCode,
            string defaultFix,
            List<object> targetErrorsWithFix) {
            bool addedStructured = false;
            if (shaderMessages != null) {
                for (int i = 0; i < shaderMessages.Count; i++) {
                    FxShaderCompileMessage m = shaderMessages[i];
                    if (m == null || string.Equals(m.Severity, "Warning", StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    addedStructured = true;
                    string msg = !string.IsNullOrWhiteSpace(m.Details) ? $"{m.Message} ({m.Details})" : (m.Message ?? string.Empty);
                    int line = m.SnippetLine > 0 ? m.SnippetLine : m.Line;
                    targetErrorsWithFix.Add(MakeErrorWithFix(
                        code: errorCode,
                        message: msg,
                        fix: defaultFix,
                        file: assetRelPath ?? string.Empty,
                        line: line));
                }
            }

            if (!addedStructured && fallbackErrors != null) {
                for (int i = 0; i < fallbackErrors.Count; i++) {
                    if (string.IsNullOrWhiteSpace(fallbackErrors[i])) {
                        continue;
                    }

                    targetErrorsWithFix.Add(MakeErrorWithFix(
                        code: errorCode,
                        message: fallbackErrors[i],
                        fix: defaultFix,
                        file: assetRelPath ?? string.Empty));
                }
            }
        }

        private static string BuildShaderCompileResponseJson(
            FxCustomShaderCompileResult res,
            string fullSnippetPath,
            string assetRelPath,
            bool written,
            List<string> extraWarnings = null) {
            Dictionary<string, object> payload = BuildShaderCompileResponseDictionary(res, fullSnippetPath, assetRelPath, written);
            var combinedWarnings = new List<string>(res.Warnings.Count + (extraWarnings != null ? extraWarnings.Count : 0));
            if (extraWarnings != null) {
                combinedWarnings.AddRange(extraWarnings);
            }

            for (int i = 0; i < res.Warnings.Count; i++) {
                combinedWarnings.Add(res.Warnings[i]);
            }

            var errorsWithFix = new List<object>();
            if (!res.Success) {
                AppendShaderMessagesToErrorsWithFix(
                    res.ShaderMessages,
                    res.Errors,
                    assetRelPath,
                    "FX_SHADER_COMPILE_FAILED",
                    "Fix the HLSL shader error at the reported line and re-compile.",
                    errorsWithFix);
            }

            return BuildAciEnvelopeJson(
                ok: res.Success,
                status: res.Success ? "completed" : "shader_compile_failed",
                summary: res.Success
                    ? $"Compiled custom shader '{assetRelPath}' -> '{res.ShaderName}'."
                    : $"Custom shader '{assetRelPath}' failed compilation ({errorsWithFix.Count} error(s)).",
                data: payload,
                errorsWithFix: errorsWithFix,
                warnings: combinedWarnings,
                topLevelExtras: payload);
        }

        private static Dictionary<string, object> BuildShaderCompileResponseDictionary(
            FxCustomShaderCompileResult res,
            string fullSnippetPath,
            string assetRelPath,
            bool written) {
            var errors = new List<object>(res.Errors.Count);
            for (int i = 0; i < res.Errors.Count; i++) {
                errors.Add(res.Errors[i]);
            }

            var warnings = new List<object>(res.Warnings.Count);
            for (int i = 0; i < res.Warnings.Count; i++) {
                warnings.Add(res.Warnings[i]);
            }

            var shaderMessages = new List<object>(res.ShaderMessages.Count);
            for (int i = 0; i < res.ShaderMessages.Count; i++) {
                FxShaderCompileMessage msg = res.ShaderMessages[i];
                shaderMessages.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "severity", msg.Severity ?? "Error" },
                    { "line", msg.Line },
                    { "snippetLine", msg.SnippetLine },
                    { "message", msg.Message ?? string.Empty },
                    { "details", msg.Details ?? string.Empty }
                });
            }

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "assetType", "customShader" },
                { "written", written },
                { "shaderCompiled", res.Success },
                { "success", res.Success },
                { "customShaderId", res.CustomShaderId ?? string.Empty },
                { "shaderName", res.ShaderName ?? string.Empty },
                { "filePath", fullSnippetPath ?? string.Empty },
                { "snippetPath", assetRelPath ?? string.Empty },
                { "generatedShaderPath", res.GeneratedShaderAssetPath ?? string.Empty },
                { "errors", errors },
                { "warnings", warnings },
                { "shaderMessages", shaderMessages },
                { "isCompiling", false }
            };
        }

        private static bool TryResolveTargetPathInsideDefinitions(
            Dictionary<string, object> args,
            out string fullTargetPath,
            out string assetRelPath,
            out int errorStatusCode,
            out string errorMessage) {
            fullTargetPath = string.Empty;
            assetRelPath = string.Empty;
            errorStatusCode = 200;
            errorMessage = string.Empty;

            string defsRootFull = GetNormalizedDefinitionsRootFull();
            string projectRootFull = Path.GetFullPath(IsoFxCompileStateTracker.CachedProjectRoot);

            string rawPath = GetString(args, "relativePath", string.Empty);
            if (string.IsNullOrWhiteSpace(rawPath)) {
                rawPath = GetString(args, "path", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(rawPath)) {
                rawPath = GetString(args, "filePath", string.Empty);
            }

            string fxLookup = GetString(args, "fxClassName", string.Empty);
            if (string.IsNullOrWhiteSpace(fxLookup)) {
                fxLookup = GetString(args, "className", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(fxLookup)) {
                fxLookup = GetString(args, "fxId", string.Empty);
            }

            string candidateCombined;
            if (!string.IsNullOrWhiteSpace(rawPath)) {
                string trimmed = rawPath.Trim();
                string slashNorm = trimmed.Replace('\\', '/');
                if (slashNorm.IndexOf("..", StringComparison.Ordinal) >= 0) {
                    errorStatusCode = 403;
                    errorMessage = "Access denied: path traversal ('..') outside Definitions/ is forbidden.";
                    return false;
                }

                if (Path.IsPathRooted(trimmed)) {
                    candidateCombined = trimmed;
                } else if (slashNorm.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) {
                    candidateCombined = Path.Combine(projectRootFull, slashNorm);
                } else if (slashNorm.IndexOf('/') < 0 && !string.IsNullOrWhiteSpace(fxLookup)) {
                    string resolvedFolder = ResolveFxFolderOrClassName(fxLookup);
                    if (!IsSafeSinglePathSegment(resolvedFolder)) {
                        errorStatusCode = 403;
                        errorMessage = $"Access denied: invalid fxClassName '{fxLookup}'.";
                        return false;
                    }

                    candidateCombined = Path.Combine(defsRootFull, resolvedFolder, slashNorm);
                } else {
                    candidateCombined = Path.Combine(defsRootFull, slashNorm.TrimStart('/'));
                }
            } else {
                string fileName = GetString(args, "fileName", string.Empty);
                if (string.IsNullOrWhiteSpace(fxLookup) || string.IsNullOrWhiteSpace(fileName)) {
                    errorStatusCode = 400;
                    errorMessage = "Provide 'path' (or 'relativePath'/'filePath') or both 'fxClassName' and 'fileName'.";
                    return false;
                }

                string resolvedFolder = ResolveFxFolderOrClassName(fxLookup);
                if (!IsSafeSinglePathSegment(resolvedFolder)) {
                    errorStatusCode = 403;
                    errorMessage = $"Access denied: invalid fxClassName '{fxLookup}'.";
                    return false;
                }

                string cleanFile = fileName.Trim().Replace('\\', '/').TrimStart('/');
                if (cleanFile.IndexOf("..", StringComparison.Ordinal) >= 0 || Path.IsPathRooted(fileName)) {
                    errorStatusCode = 403;
                    errorMessage = "Access denied: path traversal outside Definitions/ is forbidden.";
                    return false;
                }

                candidateCombined = Path.Combine(defsRootFull, resolvedFolder, cleanFile);
            }

            try {
                fullTargetPath = Path.GetFullPath(candidateCombined);
            } catch (Exception ex) {
                errorStatusCode = 400;
                errorMessage = $"Invalid path syntax: {ex.Message}";
                return false;
            }

            if (!fullTargetPath.StartsWith(defsRootFull, StringComparison.OrdinalIgnoreCase)) {
                errorStatusCode = 403;
                errorMessage = "Access denied: target path must reside strictly inside Assets/External/FxStudio/Definitions/.";
                return false;
            }

            string dataPathFull = Path.GetFullPath(UnityEngine.Application.dataPath).TrimEnd('/', '\\');
            if (!fullTargetPath.StartsWith(dataPathFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                errorStatusCode = 403;
                errorMessage = "Access denied: unable to map target path inside Assets/External/FxStudio/Definitions/.";
                return false;
            }

            assetRelPath = ("Assets" + fullTargetPath.Substring(dataPathFull.Length)).Replace('\\', '/');
            if (!assetRelPath.StartsWith(IsoFxStaticAuditor.DefaultDefinitionsDirectory + "/", StringComparison.OrdinalIgnoreCase)) {
                errorStatusCode = 403;
                errorMessage = "Access denied: target path must reside strictly inside Assets/External/FxStudio/Definitions/.";
                return false;
            }

            return true;
        }

        private static string ResolveFxFolderOrClassName(string rawLookup) {
            if (string.IsNullOrWhiteSpace(rawLookup)) {
                return string.Empty;
            }

            string trimmed = rawLookup.Trim();
            string defsRoot = GetNormalizedDefinitionsRootFull();
            if (Directory.Exists(Path.Combine(defsRoot, trimmed))) {
                return trimmed;
            }

            IFxDefinition def = FxAuditorRunner.FindDefinitionById(trimmed);
            if (def != null) {
                string typeName = def.GetType().Name;
                if (Directory.Exists(Path.Combine(defsRoot, typeName))) {
                    return typeName;
                }

                string src = FxAuditorRunner.FindSourceFileForDefinition(def);
                if (!string.IsNullOrEmpty(src)) {
                    string norm = src.Replace('\\', '/');
                    int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
                    string rel = idx >= 0 ? norm.Substring(idx + 1) : norm;
                    if (FxCustomAssetSyncService.TryExtractFxFolderFromAssetPath(rel, out string folderClass, out _)) {
                        return folderClass;
                    }
                }

                return typeName;
            }

            return trimmed;
        }

        private static string GetNormalizedDefinitionsRootFull() {
            string defsRoot = Path.GetFullPath(Path.Combine(
                IsoFxCompileStateTracker.CachedProjectRoot,
                IsoFxStaticAuditor.DefaultDefinitionsDirectory));
            return defsRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
        }

        private static bool TryResolveTargetPathInsideDefinitionsThreadSafe(
            Dictionary<string, object> args,
            out string fullTargetPath,
            out string assetRelPath,
            out int errorStatusCode,
            out string errorMessage,
            out bool needsMainThreadLookup) {
            fullTargetPath = string.Empty;
            assetRelPath = string.Empty;
            errorStatusCode = 200;
            errorMessage = string.Empty;
            needsMainThreadLookup = false;

            string defsRootFull = GetNormalizedDefinitionsRootFull();
            string projectRootFull = Path.GetFullPath(IsoFxCompileStateTracker.CachedProjectRoot);
            string assetsRootFull = Path.GetFullPath(Path.Combine(projectRootFull, "Assets")).TrimEnd('/', '\\');

            string rawPath = GetString(args, "relativePath", string.Empty);
            if (string.IsNullOrWhiteSpace(rawPath)) {
                rawPath = GetString(args, "path", string.Empty);
            }

            if (string.IsNullOrWhiteSpace(rawPath)) {
                rawPath = GetString(args, "filePath", string.Empty);
            }

            string candidateCombined;
            if (!string.IsNullOrWhiteSpace(rawPath)) {
                string trimmed = rawPath.Trim();
                string slashNorm = trimmed.Replace('\\', '/');
                if (slashNorm.IndexOf("..", StringComparison.Ordinal) >= 0) {
                    errorStatusCode = 403;
                    errorMessage = "Access denied: path traversal ('..') outside Definitions/ is forbidden.";
                    return false;
                }

                if (Path.IsPathRooted(trimmed)) {
                    candidateCombined = trimmed;
                } else if (slashNorm.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) {
                    candidateCombined = Path.Combine(projectRootFull, slashNorm);
                } else {
                    candidateCombined = Path.Combine(defsRootFull, slashNorm.TrimStart('/'));
                }
            } else {
                string fxClassName = GetString(args, "fxClassName", string.Empty);
                if (string.IsNullOrWhiteSpace(fxClassName)) {
                    fxClassName = GetString(args, "className", string.Empty);
                }

                if (string.IsNullOrWhiteSpace(fxClassName)) {
                    fxClassName = GetString(args, "fxId", string.Empty);
                }

                string fileName = GetString(args, "fileName", string.Empty);
                if (string.IsNullOrWhiteSpace(fxClassName) || string.IsNullOrWhiteSpace(fileName)) {
                    errorStatusCode = 400;
                    errorMessage = "Provide 'path' (or 'relativePath'/'filePath') or both 'fxClassName' and 'fileName'.";
                    return false;
                }

                string trimmedFolder = fxClassName.Trim();
                if (!Directory.Exists(Path.Combine(defsRootFull, trimmedFolder))) {
                    needsMainThreadLookup = true;
                    return false;
                }

                if (!IsSafeSinglePathSegment(trimmedFolder)) {
                    errorStatusCode = 403;
                    errorMessage = $"Access denied: invalid fxClassName '{fxClassName}'.";
                    return false;
                }

                string cleanFile = fileName.Trim().Replace('\\', '/').TrimStart('/');
                if (cleanFile.IndexOf("..", StringComparison.Ordinal) >= 0 || Path.IsPathRooted(fileName)) {
                    errorStatusCode = 403;
                    errorMessage = "Access denied: path traversal outside Definitions/ is forbidden.";
                    return false;
                }

                candidateCombined = Path.Combine(defsRootFull, trimmedFolder, cleanFile);
            }

            try {
                fullTargetPath = Path.GetFullPath(candidateCombined);
            } catch (Exception ex) {
                errorStatusCode = 400;
                errorMessage = $"Invalid path syntax: {ex.Message}";
                return false;
            }

            if (!fullTargetPath.StartsWith(defsRootFull, StringComparison.OrdinalIgnoreCase)) {
                errorStatusCode = 403;
                errorMessage = "Access denied: target path must reside strictly inside Assets/External/FxStudio/Definitions/.";
                return false;
            }

            if (!fullTargetPath.StartsWith(assetsRootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                errorStatusCode = 403;
                errorMessage = "Access denied: unable to map target path inside Assets/External/FxStudio/Definitions/.";
                return false;
            }

            assetRelPath = ("Assets" + fullTargetPath.Substring(assetsRootFull.Length)).Replace('\\', '/');
            if (!assetRelPath.StartsWith(IsoFxStaticAuditor.DefaultDefinitionsDirectory + "/", StringComparison.OrdinalIgnoreCase)) {
                errorStatusCode = 403;
                errorMessage = "Access denied: target path must reside strictly inside Assets/External/FxStudio/Definitions/.";
                return false;
            }

            return true;
        }

        private static string ClassifyAllowedDefinitionExtension(string assetRelPath) {
            if (string.IsNullOrWhiteSpace(assetRelPath)) {
                return string.Empty;
            }

            string norm = assetRelPath.Replace('\\', '/');
            if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                return string.Empty;
            }

            if (norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase) ||
                norm.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase) ||
                norm.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }

            if (norm.EndsWith(FxCustomShaderGenerator.BundleExtension, StringComparison.OrdinalIgnoreCase) ||
                norm.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase) ||
                FxCustomShaderGenerator.IsCustomShaderSourcePath(norm)) {
                return "hlsl";
            }

            if (norm.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                return "hlsl_include";
            }

            if (norm.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) {
                return "svg";
            }

            if (norm.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) {
                return "cs";
            }

            return string.Empty;
        }

        private static string ClassifyReadableDefinitionExtension(string assetRelPath) {
            if (string.IsNullOrWhiteSpace(assetRelPath)) {
                return string.Empty;
            }

            string norm = assetRelPath.Replace('\\', '/');
            if (norm.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                norm.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }

            if (norm.EndsWith(FxCustomShaderGenerator.BundleExtension, StringComparison.OrdinalIgnoreCase) ||
                norm.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase) ||
                FxCustomShaderGenerator.IsCustomShaderSourcePath(norm)) {
                return "customShader";
            }

            if (norm.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                return "hlslInclude";
            }

            if (norm.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) {
                return "svg";
            }

            if (norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                return "generatedCSharp";
            }

            if (norm.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) {
                return "csharp";
            }

            if (norm.EndsWith(".shader", StringComparison.OrdinalIgnoreCase)) {
                return "generatedShader";
            }

            return string.Empty;
        }

        private static bool TryExtractContentString(
            Dictionary<string, object> args,
            List<string> warnings,
            out string content) {
            content = null;
            if (args == null) {
                return false;
            }

            if (args.TryGetValue("content", out object canonicalVal) && canonicalVal != null) {
                content = canonicalVal.ToString();
                return true;
            }

            string[] legacyKeys = { "source", "sourceCode", "hlslCode", "svgContent" };
            for (int i = 0; i < legacyKeys.Length; i++) {
                if (args.TryGetValue(legacyKeys[i], out object val) && val != null) {
                    AddDeprecationWarning(warnings, legacyKeys[i], "content");
                    content = val.ToString();
                    return true;
                }
            }

            return false;
        }

        private static bool IsSafeSinglePathSegment(string seg) {
            if (string.IsNullOrWhiteSpace(seg)) {
                return false;
            }

            string trimmed = seg.Trim();
            if (trimmed.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                trimmed.IndexOf('/') >= 0 ||
                trimmed.IndexOf('\\') >= 0 ||
                trimmed.IndexOf(':') >= 0) {
                return false;
            }

            for (int i = 0; i < trimmed.Length; i++) {
                char c = trimmed[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) {
                    return false;
                }
            }

            return true;
        }
    }
}
