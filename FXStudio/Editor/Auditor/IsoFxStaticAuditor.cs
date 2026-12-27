using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;
using FxStudio.Shaders;

namespace FxStudio.Editor.Auditor {
    public static partial class IsoFxStaticAuditor {
        public const string DefaultDefinitionsDirectory = FxStudioPaths.DefinitionsFolder;

        private enum ShaderArgExtractionResult {
            NotProvided = 0,
            ConstantString = 1,
            DynamicOrInvalid = 2
        }

        private sealed class SourceFileEntry {
            public string Path;
            public string Source;
            public ScannedCSharpSyntax Syntax;
            public Dictionary<string, string> Aliases;
        }

        private static readonly HashSet<string> ForbiddenRawTypes = new HashSet<string>(StringComparer.Ordinal) {
            "ParticleSystem",
            "ParticleSystemRenderer",
            "UnityEngine.ParticleSystem",
            "UnityEngine.ParticleSystemRenderer",
            "GameObject",
            "UnityEngine.GameObject",
            "Transform",
            "UnityEngine.Transform",
            "RectTransform",
            "UnityEngine.RectTransform",
            "Material",
            "UnityEngine.Material",
            "Shader",
            "UnityEngine.Shader",
            "Mesh",
            "UnityEngine.Mesh",
            "Texture2D",
            "UnityEngine.Texture2D",
            "RenderTexture",
            "UnityEngine.RenderTexture",
            "MeshFilter",
            "UnityEngine.MeshFilter",
            "MeshRenderer",
            "UnityEngine.MeshRenderer",
            "TrailRenderer",
            "LineRenderer",
            "Light",
            "UnityEngine.Light",
            "Camera",
            "UnityEngine.Camera",
            "MonoBehaviour",
            "UnityEngine.MonoBehaviour",
            "ScriptableObject",
            "UnityEngine.ScriptableObject",
            "AssetDatabase",
            "UnityEditor.AssetDatabase",
            "PrefabUtility",
            "UnityEditor.PrefabUtility",
            "EditorSceneManager",
            "SceneManager",
            "UnityEngine.SceneManagement.SceneManager",
            "Resources",
            "UnityEngine.Resources",
            "BlendMode",
            "UnityEngine.Rendering.BlendMode",
            "BlendOp",
            "UnityEngine.Rendering.BlendOp",
            "CullMode",
            "UnityEngine.Rendering.CullMode",
            "CompareFunction",
            "UnityEngine.Rendering.CompareFunction",
            "Graphics",
            "UnityEngine.Graphics",
            "CommandBuffer",
            "UnityEngine.Rendering.CommandBuffer"
        };

        private static readonly HashSet<string> ForbiddenStaticRoots = new HashSet<string>(StringComparer.Ordinal) {
            "Resources",
            "UnityEngine.Resources",
            "AssetDatabase",
            "UnityEditor.AssetDatabase",
            "GameObject",
            "UnityEngine.GameObject",
            "ParticleSystem",
            "UnityEngine.ParticleSystem",
            "Shader",
            "UnityEngine.Shader",
            "Material",
            "UnityEngine.Material",
            "Mesh",
            "UnityEngine.Mesh",
            "Texture2D",
            "UnityEngine.Texture2D",
            "RenderTexture",
            "UnityEngine.RenderTexture",
            "FxShapeCache",
            "FxStudio.Shapes.FxShapeCache",
            "FxShape2DRasterizer",
            "FxStudio.Shapes.FxShape2DRasterizer",
            "FxCustomMesh3DGenerator",
            "FxStudio.Shapes.FxCustomMesh3DGenerator",
            "Camera",
            "UnityEngine.Camera",
            "PrefabUtility",
            "UnityEditor.PrefabUtility",
            "EditorSceneManager",
            "SceneManager",
            "UnityEngine.SceneManagement.SceneManager",
            "Object",
            "UnityEngine.Object",
            "BlendMode",
            "UnityEngine.Rendering.BlendMode",
            "BlendOp",
            "UnityEngine.Rendering.BlendOp",
            "CullMode",
            "UnityEngine.Rendering.CullMode",
            "CompareFunction",
            "UnityEngine.Rendering.CompareFunction",
            "Graphics",
            "UnityEngine.Graphics",
            "CommandBuffer",
            "UnityEngine.Rendering.CommandBuffer"
        };

        private static readonly HashSet<string> ForbiddenBareInvocations = new HashSet<string>(StringComparer.Ordinal) {
            "Instantiate",
            "Destroy",
            "DestroyImmediate",
            "DontDestroyOnLoad",
            "FindObjectOfType",
            "FindFirstObjectByType",
            "FindAnyObjectByType",
            "FindObjectsOfType",
            "FindObjectsByType",
            "GetComponent",
            "GetComponents",
            "GetComponentInChildren",
            "AddComponent"
        };

        private static readonly HashSet<string> ForbiddenInstanceRoots = new HashSet<string>(StringComparer.Ordinal) {
            "gameObject",
            "transform"
        };

        private static readonly HashSet<string> ForbiddenDeterministicTypesAndRoots = new HashSet<string>(StringComparer.Ordinal) {
            "Random",
            "UnityEngine.Random",
            "System.Random",
            "Guid",
            "System.Guid",
            "Time",
            "UnityEngine.Time",
            "DateTime",
            "System.DateTime",
            "Stopwatch",
            "System.Diagnostics.Stopwatch",
            "Environment",
            "System.Environment"
        };

        private static readonly HashSet<string> ForbiddenObjectCreationTypes = new HashSet<string>(StringComparer.Ordinal) {
            "Material",
            "UnityEngine.Material",
            "GameObject",
            "UnityEngine.GameObject",
            "Mesh",
            "UnityEngine.Mesh",
            "Texture2D",
            "UnityEngine.Texture2D",
            "RenderTexture",
            "UnityEngine.RenderTexture",
            "CommandBuffer",
            "UnityEngine.Rendering.CommandBuffer",
            "Random",
            "System.Random",
            "UnityEngine.Random"
        };

        private static readonly HashSet<string> ForbiddenUsingNamespaces = new HashSet<string>(StringComparer.Ordinal) {
            "UnityEditor",
            "UnityEditor.SceneManagement",
            "UnityEngine.SceneManagement"
        };

        private static readonly string[] ForbiddenCustomShaderPrefixes = {
            "Standard",
            "Hidden/",
            "Unlit/",
            "Sprites/",
            "UI/",
            "Legacy Shaders/",
            "Universal Render Pipeline/",
            "Shader Graphs/",
            "FxStudio/URP/",
            "FxStudio/Editor/"
        };

        public static double LastAuditDurationMilliseconds { get; private set; }

        public static FxAuditReport AuditFile(string filePath, FxAuditReport targetReport = null) {
            FxAuditReport report = targetReport ?? new FxAuditReport { Passed = true };
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_FILE_NOT_FOUND",
                    $"Definition source file not found: '{filePath}'.",
                    filePath);
                return report;
            }

            if (filePath.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase)) {
                var hlslSw = Stopwatch.StartNew();
                AuditSingleHlslSnippetFile(filePath, report, auditedHlslPaths: null);
                hlslSw.Stop();
                LastAuditDurationMilliseconds = hlslSw.Elapsed.TotalMilliseconds;
                return report;
            }

            if (filePath.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                var incSw = Stopwatch.StartNew();
                AuditSingleHlslIncludeFile(filePath, report);
                incSw.Stop();
                LastAuditDurationMilliseconds = incSw.Elapsed.TotalMilliseconds;
                return report;
            }

            string source = File.ReadAllText(filePath);
            ScannedCSharpSyntax syntax = CSharpSyntaxScanner.Scan(source);
            Dictionary<string, string> aliases = ExtractAliases(syntax);

            var sw = Stopwatch.StartNew();

            if (IsGeneratedEmbeddedBundleFile(filePath, syntax)) {
                AuditForbiddenRulesOnly(syntax, aliases, source, filePath, report, null, string.Empty, null);
                sw.Stop();
                LastAuditDurationMilliseconds = sw.Elapsed.TotalMilliseconds;
                return report;
            }

            List<string> folderPeers = CollectFolderCsPeersOnDisk(filePath);
            bool hasPartialGroup = TryCollectPartialPeerGroupOnDisk(filePath, syntax, out List<string> partialPeers);
            List<string> contextFiles = MergeUniquePaths(partialPeers, folderPeers, filePath);

            var mergedContext = new ScannedCSharpSyntax();
            var mergedAliases = new Dictionary<string, string>(StringComparer.Ordinal);
            var constantSources = new List<string>(contextFiles.Count);
            string primaryPath = filePath;
            string primarySource = source;
            bool foundPrimary = false;

            for (int i = 0; i < contextFiles.Count; i++) {
                string peerPath = contextFiles[i];
                bool isSelf = string.Equals(peerPath, Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(peerPath, filePath, StringComparison.OrdinalIgnoreCase);
                string peerSrc = isSelf ? source : File.ReadAllText(peerPath);
                ScannedCSharpSyntax peerSyntax = isSelf ? syntax : CSharpSyntaxScanner.Scan(peerSrc);
                Dictionary<string, string> peerAliases = isSelf ? aliases : ExtractAliases(peerSyntax);

                MergeSyntaxForContract(peerSyntax, mergedContext, mergedAliases);
                constantSources.Add(peerSrc);

                if (!foundPrimary && HasDefinitionBaseType(peerSyntax, peerAliases)) {
                    primaryPath = peerPath;
                    primarySource = peerSrc;
                    foundPrimary = true;
                }
            }

            Dictionary<string, string> mergedConstants = CollectStringConstantsAcrossSources(constantSources);
            string ownerTypeName = ResolveOwnerDefinitionName(mergedContext, mergedAliases, primaryPath);

            AuditForbiddenRulesOnly(
                syntax,
                aliases,
                source,
                filePath,
                report,
                mergedConstants,
                ownerTypeName,
                mergedContext.DeclaredValueIdentifiers);

            if (hasPartialGroup) {
                var partialMerged = new ScannedCSharpSyntax();
                var partialMergedAliases = new Dictionary<string, string>(StringComparer.Ordinal);
                string partialPrimary = filePath;
                string partialPrimarySource = source;
                for (int i = 0; i < partialPeers.Count; i++) {
                    string p = partialPeers[i];
                    bool isSelf = string.Equals(p, Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase);
                    string pSrc = isSelf ? source : File.ReadAllText(p);
                    ScannedCSharpSyntax pSyntax = isSelf ? syntax : CSharpSyntaxScanner.Scan(pSrc);
                    Dictionary<string, string> pAliases = isSelf ? aliases : ExtractAliases(pSyntax);
                    MergeSyntaxForContract(pSyntax, partialMerged, partialMergedAliases);
                    if (HasDefinitionBaseType(pSyntax, pAliases)) {
                        partialPrimary = p;
                        partialPrimarySource = pSrc;
                    }
                }

                ValidateDefinitionContract(partialMerged, partialMergedAliases, partialPrimary, report, partialPrimarySource);
                AuditCompanionShaderSnippetsInFolder(partialPrimary, report);
                sw.Stop();
                LastAuditDurationMilliseconds = sw.Elapsed.TotalMilliseconds;
                return report;
            }

            if (IsCompanionHelperInsideValidFxFolder(filePath, syntax, aliases, report)) {
                sw.Stop();
                LastAuditDurationMilliseconds = sw.Elapsed.TotalMilliseconds;
                return report;
            }

            ValidateDefinitionContract(syntax, aliases, filePath, report, source);
            AuditCompanionShaderSnippetsInFolder(filePath, report);
            sw.Stop();
            LastAuditDurationMilliseconds = sw.Elapsed.TotalMilliseconds;
            return report;
        }

        public static FxAuditReport AuditFiles(IReadOnlyList<string> filePaths, FxAuditReport targetReport = null) {
            FxAuditReport report = targetReport ?? new FxAuditReport { Passed = true };
            if (filePaths == null || filePaths.Count == 0) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_FILE_NOT_FOUND",
                    "No source files provided for static audit.");
                return report;
            }

            var sw = Stopwatch.StartNew();
            var mergedSyntax = new ScannedCSharpSyntax();
            var mergedAliases = new Dictionary<string, string>(StringComparer.Ordinal);
            var csEntries = new List<SourceFileEntry>(filePaths.Count);
            var constantSources = new List<string>(filePaths.Count);
            var auditedHlslPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var standaloneIncludeCandidates = new List<string>(4);

            string primaryPath = filePaths[0];
            string primarySource = string.Empty;
            bool foundPrimary = false;
            bool anyContractEligibleFile = false;

            for (int i = 0; i < filePaths.Count; i++) {
                string path = filePaths[i];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_FILE_NOT_FOUND",
                        $"Definition source file not found: '{path}'.",
                        path);
                    continue;
                }

                string fullPath = Path.GetFullPath(path);
                if (path.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase)) {
                    if (auditedHlslPaths.Add(fullPath)) {
                        AuditSingleHlslSnippetFile(path, report, auditedHlslPaths);
                    }

                    continue;
                }

                if (path.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                    standaloneIncludeCandidates.Add(path);
                    continue;
                }

                string source = File.ReadAllText(path);
                ScannedCSharpSyntax syntax = CSharpSyntaxScanner.Scan(source);
                Dictionary<string, string> aliases = ExtractAliases(syntax);

                csEntries.Add(new SourceFileEntry {
                    Path = path,
                    Source = source,
                    Syntax = syntax,
                    Aliases = aliases
                });

                if (IsGeneratedEmbeddedBundleFile(path, syntax)) {
                    continue;
                }

                anyContractEligibleFile = true;
                constantSources.Add(source);
                MergeSyntaxForContract(syntax, mergedSyntax, mergedAliases);
                if (!foundPrimary && HasDefinitionBaseType(syntax, aliases)) {
                    primaryPath = path;
                    primarySource = source;
                    foundPrimary = true;
                }
            }

            for (int i = 0; i < standaloneIncludeCandidates.Count; i++) {
                string incPath = standaloneIncludeCandidates[i];
                string fullInc = Path.GetFullPath(incPath);
                if (auditedHlslPaths.Add(fullInc)) {
                    AuditSingleHlslIncludeFile(incPath, report);
                }
            }

            Dictionary<string, string> mergedConstants = CollectStringConstantsAcrossSources(constantSources);
            string ownerTypeName = ResolveOwnerDefinitionName(mergedSyntax, mergedAliases, primaryPath);
            string fxFolderFull = ResolveOwningFxSubfolderFullPath(primaryPath);

            for (int i = 0; i < csEntries.Count; i++) {
                SourceFileEntry entry = csEntries[i];
                bool isGenerated = IsGeneratedEmbeddedBundleFile(entry.Path, entry.Syntax);
                AuditForbiddenRulesOnly(
                    entry.Syntax,
                    entry.Aliases,
                    entry.Source,
                    entry.Path,
                    report,
                    isGenerated ? null : mergedConstants,
                    isGenerated ? string.Empty : ownerTypeName,
                    isGenerated ? null : mergedSyntax.DeclaredValueIdentifiers);

                if (!isGenerated &&
                    !string.IsNullOrEmpty(fxFolderFull) &&
                    foundPrimary &&
                    !HasDefinitionBaseType(entry.Syntax, entry.Aliases)) {
                    ValidateCompanionEntryHelpers(entry.Syntax, entry.Aliases, entry.Path, ownerTypeName, report);
                }
            }

            if (anyContractEligibleFile) {
                ValidateDefinitionContract(mergedSyntax, mergedAliases, primaryPath, report, primarySource);
                AuditCompanionShaderSnippetsInFolder(primaryPath, report, auditedHlslPaths);
            }

            sw.Stop();
            LastAuditDurationMilliseconds = sw.Elapsed.TotalMilliseconds;
            return report;
        }

        public static List<FxAuditReport> AuditDirectory(string directoryRelativePath = DefaultDefinitionsDirectory) {
            var reports = new List<FxAuditReport>();
            string fullDir = Path.GetFullPath(directoryRelativePath);
            if (!Directory.Exists(fullDir)) {
                return reports;
            }

            string[] files = Directory.GetFiles(fullDir, "*.cs", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            var folderGroups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var scannedByPath = new Dictionary<string, ScannedCSharpSyntax>(files.Length, StringComparer.OrdinalIgnoreCase);
            var sourceByPath = new Dictionary<string, string>(files.Length, StringComparer.OrdinalIgnoreCase);
            var partialGroups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var handledPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < files.Length; i++) {
                string path = files[i];
                string norm = path.Replace('\\', '/');
                if (norm.IndexOf("/Generated/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    handledPaths.Add(path);
                    continue;
                }

                string src = File.ReadAllText(path);
                ScannedCSharpSyntax syntax = CSharpSyntaxScanner.Scan(src);
                scannedByPath[path] = syntax;
                sourceByPath[path] = src;

                if (IsGeneratedEmbeddedBundleFile(path, syntax)) {
                    var genReport = new FxAuditReport { Passed = true };
                    AuditForbiddenRulesOnly(syntax, ExtractAliases(syntax), src, path, genReport, null, string.Empty, null);
                    reports.Add(genReport);
                    handledPaths.Add(path);
                    continue;
                }

                string fxSubfolder = ResolveOwningFxSubfolderFullPath(path, fullDir);
                if (!string.IsNullOrEmpty(fxSubfolder)) {
                    if (!folderGroups.TryGetValue(fxSubfolder, out List<string> fBucket)) {
                        fBucket = new List<string>(4);
                        folderGroups[fxSubfolder] = fBucket;
                    }

                    fBucket.Add(path);
                    handledPaths.Add(path);
                    continue;
                }

                for (int t = 0; t < syntax.Types.Count; t++) {
                    TypeDeclInfo td = syntax.Types[t];
                    if (td.IsPartial && !string.IsNullOrEmpty(td.Name)) {
                        if (!partialGroups.TryGetValue(td.Name, out List<string> bucket)) {
                            bucket = new List<string>(2);
                            partialGroups[td.Name] = bucket;
                        }

                        if (!bucket.Contains(path)) {
                            bucket.Add(path);
                        }
                    }
                }
            }

            foreach (KeyValuePair<string, List<string>> kv in folderGroups) {
                var folderReport = new FxAuditReport { Passed = true };
                AuditFiles(kv.Value, folderReport);
                reports.Add(folderReport);
            }

            foreach (KeyValuePair<string, List<string>> kv in partialGroups) {
                var groupReport = new FxAuditReport { Passed = true };
                AuditFiles(kv.Value, groupReport);
                reports.Add(groupReport);
                for (int i = 0; i < kv.Value.Count; i++) {
                    handledPaths.Add(kv.Value[i]);
                }
            }

            for (int i = 0; i < files.Length; i++) {
                string path = files[i];
                if (handledPaths.Contains(path)) {
                    continue;
                }

                ScannedCSharpSyntax syntax = scannedByPath[path];
                string src = sourceByPath[path];
                Dictionary<string, string> aliases = ExtractAliases(syntax);
                var singleReport = new FxAuditReport { Passed = true };
                Dictionary<string, string> constants = CollectStringConstantsAcrossSources(new[] { src });
                string ownerName = ResolveOwnerDefinitionName(syntax, aliases, path);
                AuditForbiddenRulesOnly(
                    syntax,
                    aliases,
                    src,
                    path,
                    singleReport,
                    constants,
                    ownerName,
                    syntax.DeclaredValueIdentifiers);

                if (!IsCompanionHelperInsideValidFxFolder(path, syntax, aliases, singleReport)) {
                    ValidateDefinitionContract(syntax, aliases, path, singleReport, src);
                    AuditCompanionShaderSnippetsInFolder(path, singleReport);
                }

                reports.Add(singleReport);
            }

            return reports;
        }

        public static FxAuditReport AuditSource(string source, string filePath = "<in-memory>", FxAuditReport targetReport = null) {
            var sw = Stopwatch.StartNew();
            FxAuditReport report = targetReport ?? new FxAuditReport { Passed = true };
            ScannedCSharpSyntax syntax = CSharpSyntaxScanner.Scan(source);
            Dictionary<string, string> aliases = ExtractAliases(syntax);
            Dictionary<string, string> constants = CollectStringConstantsAcrossSources(new[] { source });
            string ownerName = ResolveOwnerDefinitionName(syntax, aliases, filePath);

            AuditForbiddenRulesOnly(
                syntax,
                aliases,
                source,
                filePath,
                report,
                constants,
                ownerName,
                syntax.DeclaredValueIdentifiers);

            if (!IsGeneratedEmbeddedBundleFile(filePath, syntax)) {
                ValidateDefinitionContract(syntax, aliases, filePath, report, source);
            }

            sw.Stop();
            LastAuditDurationMilliseconds = sw.Elapsed.TotalMilliseconds;
            return report;
        }

        private static Dictionary<string, string> ExtractAliases(ScannedCSharpSyntax syntax) {
            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < syntax.Usings.Count; i++) {
                UsingDirectiveInfo u = syntax.Usings[i];
                if (!string.IsNullOrEmpty(u.Alias)) {
                    aliases[u.Alias] = NormalizeGlobalPrefix(u.Target);
                }
            }

            return aliases;
        }

        private static void AuditForbiddenRulesOnly(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            string source,
            string filePath,
            FxAuditReport report,
            Dictionary<string, string> resolvedConstants,
            string ownerTypeName,
            IReadOnlyList<DeclaredValueIdentifierInfo> peerDeclaredIdentifiers) {
            for (int i = 0; i < syntax.Usings.Count; i++) {
                UsingDirectiveInfo u = syntax.Usings[i];
                string normalizedTarget = NormalizeGlobalPrefix(u.Target);

                if (ForbiddenUsingNamespaces.Contains(normalizedTarget)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_FORBIDDEN_NAMESPACE",
                        $"Namespace '{normalizedTarget}' is forbidden inside FX definitions.",
                        filePath,
                        u.Line);
                }

                if (u.IsStatic) {
                    if (ForbiddenRawTypes.Contains(normalizedTarget) ||
                        ForbiddenDeterministicTypesAndRoots.Contains(normalizedTarget) ||
                        normalizedTarget == "UnityEngine.Object") {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_FORBIDDEN_USING_STATIC",
                            $"'using static {normalizedTarget}' is forbidden in FX definitions.",
                            filePath,
                            u.Line);
                    }
                } else if (!string.IsNullOrEmpty(u.Alias)) {
                    if (ForbiddenRawTypes.Contains(normalizedTarget) ||
                        ForbiddenDeterministicTypesAndRoots.Contains(normalizedTarget) ||
                        normalizedTarget == "UnityEngine.Object") {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_FORBIDDEN_ALIAS",
                            $"Alias '{u.Alias} = {normalizedTarget}' points to a forbidden type.",
                            filePath,
                            u.Line);
                    }
                }
            }

            for (int i = 0; i < syntax.ObjectCreations.Count; i++) {
                ObjectCreationInfo creation = syntax.ObjectCreations[i];
                string resolvedType = ResolveAlias(creation.TypeName, aliases);

                if (ForbiddenObjectCreationTypes.Contains(resolvedType) || ForbiddenRawTypes.Contains(resolvedType)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_FORBIDDEN_ALLOCATION",
                        $"Direct instantiation 'new {creation.TypeName}(...)' is forbidden in FX definitions.",
                        filePath,
                        creation.Line);
                }
            }

            for (int i = 0; i < syntax.TypeReferences.Count; i++) {
                TypeRefInfo tref = syntax.TypeReferences[i];
                string resolved = ResolveAlias(tref.TypeName, aliases);
                if (ForbiddenRawTypes.Contains(resolved) || ForbiddenDeterministicTypesAndRoots.Contains(resolved)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_FORBIDDEN_TYPE",
                        $"Raw or non-deterministic type '{tref.TypeName}' is forbidden in FX definitions.",
                        filePath,
                        tref.Line);
                }
            }

            bool hasCustomShaderCall = false;
            for (int i = 0; i < syntax.MemberChains.Count; i++) {
                MemberChainInfo mc = syntax.MemberChains[i];
                string chain = NormalizeGlobalPrefix(mc.FullChain);
                bool hasAliasOrExplicitPrefix = aliases.ContainsKey(mc.RootIdentifier);
                string root = ResolveAlias(mc.RootIdentifier, aliases);
                string resolvedChain = ReplaceRootWithResolved(chain, mc.RootIdentifier, root);

                if (mc.IsInvocation) {
                    int dotIdx = resolvedChain.LastIndexOf('.');
                    string leafMethod = dotIdx >= 0 ? resolvedChain.Substring(dotIdx + 1) : resolvedChain;

                    if (IsCustomShaderBuilderMethod(leafMethod)) {
                        hasCustomShaderCall = true;
                    }

                    if (dotIdx < 0 && ForbiddenBareInvocations.Contains(leafMethod)) {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_FORBIDDEN_CALL",
                            $"Direct Unity call '{mc.FullChain}(...)' is forbidden inside FX definitions.",
                            filePath,
                            mc.Line);
                        continue;
                    }

                    if (resolvedChain.StartsWith("UnityEngine.Object.", StringComparison.Ordinal) ||
                        resolvedChain.StartsWith("Object.", StringComparison.Ordinal)) {
                        if (ForbiddenBareInvocations.Contains(leafMethod)) {
                            report.AddIssue(
                                FxAuditSeverity.Error,
                                "FX_STATIC_FORBIDDEN_CALL",
                                $"Direct Unity Object lifecycle call '{mc.FullChain}(...)' is forbidden.",
                                filePath,
                                mc.Line);
                            continue;
                        }

                        if (string.Equals(leafMethod, "Equals", StringComparison.Ordinal) ||
                            string.Equals(leafMethod, "ReferenceEquals", StringComparison.Ordinal)) {
                            continue;
                        }
                    }

                    if (resolvedChain == "System.Object.Equals" ||
                        resolvedChain == "System.Object.ReferenceEquals") {
                        continue;
                    }

                    if (resolvedChain == "Resources.Load" ||
                        resolvedChain == "Resources.LoadAll" ||
                        resolvedChain == "Resources.LoadAsync" ||
                        resolvedChain == "Resources.FindObjectsOfTypeAll" ||
                        resolvedChain == "UnityEngine.Resources.Load" ||
                        resolvedChain == "UnityEngine.Resources.LoadAll" ||
                        resolvedChain == "UnityEngine.Resources.LoadAsync" ||
                        resolvedChain == "UnityEngine.Resources.FindObjectsOfTypeAll") {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_FORBIDDEN_RESOURCES",
                            $"'{mc.FullChain}' is forbidden in FX definitions.",
                            filePath,
                            mc.Line);
                        continue;
                    }

                    if (resolvedChain == "Shader.Find" || resolvedChain == "UnityEngine.Shader.Find") {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_FORBIDDEN_SHADER_FIND",
                            "Direct Shader.Find is forbidden in FX definitions.",
                            filePath,
                            mc.Line);
                        continue;
                    }
                }

                bool shadowedBySafeDeclaredIdentifier =
                    !hasAliasOrExplicitPrefix &&
                    IsSafeDeclaredValueIdentifierInScope(
                        mc,
                        syntax.DeclaredValueIdentifiers,
                        peerDeclaredIdentifiers,
                        aliases);

                if (shadowedBySafeDeclaredIdentifier) {
                    continue;
                }

                if (ForbiddenDeterministicTypesAndRoots.Contains(root) ||
                    resolvedChain.StartsWith("UnityEngine.Random.", StringComparison.Ordinal) ||
                    resolvedChain.StartsWith("System.Random.", StringComparison.Ordinal) ||
                    resolvedChain == "Guid.NewGuid" ||
                    resolvedChain == "System.Guid.NewGuid" ||
                    resolvedChain.StartsWith("Guid.", StringComparison.Ordinal) ||
                    resolvedChain.StartsWith("System.Guid.", StringComparison.Ordinal) ||
                    resolvedChain.StartsWith("UnityEngine.Time.", StringComparison.Ordinal) ||
                    resolvedChain.StartsWith("System.DateTime.", StringComparison.Ordinal) ||
                    resolvedChain.StartsWith("System.Diagnostics.Stopwatch.", StringComparison.Ordinal) ||
                    resolvedChain == "Environment.TickCount" ||
                    resolvedChain == "System.Environment.TickCount") {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_NONDETERMINISTIC",
                        $"Non-deterministic API '{mc.FullChain}' is forbidden in FX definitions.",
                        filePath,
                        mc.Line,
                        fixHint: "Use ctx.Rng / FxRng.ForkSeed / FxEase / deterministic time-based math instead.");
                    continue;
                }

                if (ForbiddenStaticRoots.Contains(root) ||
                    ForbiddenInstanceRoots.Contains(root) ||
                    MatchesForbiddenQualifiedChain(resolvedChain)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_FORBIDDEN_RAW_API",
                        $"Raw Unity/Editor API '{mc.FullChain}' is forbidden in FX definitions.",
                        filePath,
                        mc.Line);
                }
            }

            if (hasCustomShaderCall && !string.IsNullOrEmpty(source)) {
                ValidateCustomShaderCalls(syntax, aliases, source, filePath, resolvedConstants, ownerTypeName, report);
            }
        }

        private static bool IsCustomShaderBuilderMethod(string methodName) {
            return string.Equals(methodName, "CustomShader", StringComparison.Ordinal) ||
                   string.Equals(methodName, "ItemRibbonCustomShader", StringComparison.Ordinal) ||
                   string.Equals(methodName, "PeakHoldCap", StringComparison.Ordinal) ||
                   string.Equals(methodName, "SpawnShockwaveRing", StringComparison.Ordinal) ||
                   string.Equals(methodName, "SpawnImpactSparks", StringComparison.Ordinal);
        }

        private static bool IsSafeDeclaredValueIdentifierInScope(
            MemberChainInfo mc,
            IReadOnlyList<DeclaredValueIdentifierInfo> localDeclared,
            IReadOnlyList<DeclaredValueIdentifierInfo> peerDeclared,
            Dictionary<string, string> aliases) {
            string root = mc.RootIdentifier;
            if (string.IsNullOrEmpty(root)) {
                return false;
            }

            for (int i = 0; i < localDeclared.Count; i++) {
                DeclaredValueIdentifierInfo d = localDeclared[i];
                if (!string.Equals(d.Identifier, root, StringComparison.Ordinal)) {
                    continue;
                }

                if (IsForbiddenDeclaredType(d.DeclaredType, aliases)) {
                    continue;
                }

                if (d.IsTypeMember) {
                    if (string.IsNullOrEmpty(d.OwnerTypeName) ||
                        string.Equals(d.OwnerTypeName, mc.EnclosingTypeName, StringComparison.Ordinal)) {
                        return true;
                    }
                } else if (mc.TokenIndex >= d.ScopeStartTokenIndex && mc.TokenIndex <= d.ScopeEndTokenIndex) {
                    return true;
                }
            }

            if (peerDeclared != null && !string.IsNullOrEmpty(mc.EnclosingTypeName)) {
                for (int i = 0; i < peerDeclared.Count; i++) {
                    DeclaredValueIdentifierInfo d = peerDeclared[i];
                    if (!d.IsTypeMember ||
                        !string.Equals(d.Identifier, root, StringComparison.Ordinal) ||
                        !string.Equals(d.OwnerTypeName, mc.EnclosingTypeName, StringComparison.Ordinal)) {
                        continue;
                    }

                    if (!IsForbiddenDeclaredType(d.DeclaredType, aliases)) {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsForbiddenDeclaredType(string declaredType, Dictionary<string, string> aliases) {
            if (string.IsNullOrEmpty(declaredType) || string.Equals(declaredType, "var", StringComparison.Ordinal)) {
                return false;
            }

            string resolved = ResolveAlias(declaredType, aliases);
            return ForbiddenRawTypes.Contains(resolved) ||
                   ForbiddenDeterministicTypesAndRoots.Contains(resolved) ||
                   string.Equals(resolved, "UnityEngine.Object", StringComparison.Ordinal);
        }

        private static void ValidateCustomShaderCalls(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            string source,
            string filePath,
            Dictionary<string, string> resolvedConstants,
            string resolvedOwnerTypeName,
            FxAuditReport report) {
            List<CsToken> tokens = CSharpSyntaxScanner.Tokenize(source);
            Dictionary<string, string> constants = resolvedConstants ?? CollectStringConstantsAcrossSources(new[] { source });
            string ownerTypeName = !string.IsNullOrEmpty(resolvedOwnerTypeName)
                ? resolvedOwnerTypeName
                : ResolveOwnerDefinitionName(syntax, aliases, filePath);

            HashSet<string> diskScopedKeys = CollectWhitelistCustomShaderKeys(ownerTypeName);

            int count = tokens.Count - 1;
            for (int i = 1; i < count - 1; i++) {
                if (tokens[i - 1].Text != "." ||
                    tokens[i].Kind != CsTokenKind.Identifier ||
                    !IsCustomShaderBuilderMethod(tokens[i].Text) ||
                    tokens[i + 1].Text != "(") {
                    continue;
                }

                string methodName = tokens[i].Text;
                int callLine = tokens[i].Line;
                string rawShaderArg;
                if (string.Equals(methodName, "CustomShader", StringComparison.Ordinal) ||
                    string.Equals(methodName, "ItemRibbonCustomShader", StringComparison.Ordinal)) {
                    if (!TryExtractFirstArgString(tokens, i + 1, constants, out rawShaderArg)) {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_CUSTOM_SHADER_INVALID",
                            $".{methodName}(...) requires a constant string literal.",
                            filePath,
                            callLine,
                            fixHint: "Replace interpolated or dynamic expressions with a static constant string literal pointing to a local shader snippet.");
                        continue;
                    }
                } else {
                    int posIndex = string.Equals(methodName, "PeakHoldCap", StringComparison.Ordinal)
                        ? 4
                        : (string.Equals(methodName, "SpawnShockwaveRing", StringComparison.Ordinal) ? 5 : 12);
                    ShaderArgExtractionResult extractResult = TryExtractOptionalShaderArgString(
                        tokens,
                        i + 1,
                        posIndex,
                        "customShader",
                        constants,
                        out rawShaderArg);

                    if (extractResult == ShaderArgExtractionResult.NotProvided) {
                        continue;
                    }

                    if (extractResult == ShaderArgExtractionResult.DynamicOrInvalid) {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_CUSTOM_SHADER_INVALID",
                            $".{methodName}(...) customShader argument must be a static constant string literal (interpolated or dynamic expressions are forbidden).",
                            filePath,
                            callLine,
                            fixHint: "Use a static constant string literal (e.g. \"SnippetName\" or a const string) referencing a local shader inside this FX folder.");
                        continue;
                    }
                }

                string normalized = rawShaderArg.Trim().Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(normalized)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_INVALID",
                        $".{methodName}(...) shader name cannot be empty.",
                        filePath,
                        callLine,
                        fixHint: "Provide a valid local snippet name inside this FX folder.");
                    continue;
                }

                if (normalized.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                    rawShaderArg.IndexOf('\\') >= 0 ||
                    rawShaderArg.IndexOf(':') >= 0) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                        $".{methodName}('{rawShaderArg}') contains forbidden path traversal or illegal characters.",
                        filePath,
                        callLine);
                    continue;
                }

                bool matchesForbiddenPrefix = false;
                for (int p = 0; p < ForbiddenCustomShaderPrefixes.Length; p++) {
                    if (normalized.StartsWith(ForbiddenCustomShaderPrefixes[p], StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(normalized, ForbiddenCustomShaderPrefixes[p].TrimEnd('/'), StringComparison.OrdinalIgnoreCase)) {
                        matchesForbiddenPrefix = true;
                        break;
                    }
                }

                if (matchesForbiddenPrefix) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                        $".{methodName}('{rawShaderArg}') references a disallowed external/built-in shader prefix.",
                        filePath,
                        callLine);
                    continue;
                }

                string cleanKey = normalized.Trim('/');
                if (cleanKey.StartsWith(CustomShaderRegistry.CustomShaderPrefix, StringComparison.OrdinalIgnoreCase)) {
                    cleanKey = cleanKey.Substring(CustomShaderRegistry.CustomShaderPrefix.Length);
                }

                if (cleanKey.EndsWith(FxCustomShaderGenerator.SnippetExtension, StringComparison.OrdinalIgnoreCase)) {
                    cleanKey = cleanKey.Substring(0, cleanKey.Length - FxCustomShaderGenerator.SnippetExtension.Length);
                } else if (cleanKey.EndsWith(FxCustomShaderGenerator.BundleExtension, StringComparison.OrdinalIgnoreCase)) {
                    cleanKey = cleanKey.Substring(0, cleanKey.Length - FxCustomShaderGenerator.BundleExtension.Length);
                } else if (cleanKey.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase)) {
                    cleanKey = cleanKey.Substring(0, cleanKey.Length - ".hlsl".Length);
                }

                if (!IsSafeCustomShaderKeyFormat(cleanKey)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_INVALID",
                        $".{methodName}('{rawShaderArg}') format is invalid (expected '<SnippetName>' or '<FxClassName>/<SnippetName>').",
                        filePath,
                        callLine);
                    continue;
                }

                bool isWhitelisted;
                int slashIdx = cleanKey.IndexOf('/');
                if (slashIdx >= 0) {
                    string keyOwner = cleanKey.Substring(0, slashIdx);
                    if (!string.IsNullOrEmpty(ownerTypeName) &&
                        !string.Equals(keyOwner, ownerTypeName, StringComparison.Ordinal)) {
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_CUSTOM_SHADER_CROSS_FX",
                            $".{methodName}('{rawShaderArg}') references shader owner '{keyOwner}', which does not match owning FX '{ownerTypeName}'. Cross-FX shader references violate Local-Only Shader isolation.",
                            filePath,
                            callLine,
                            fixHint: $"Copy or author the shader locally under '{DefaultDefinitionsDirectory}/{ownerTypeName}/' and reference it by its local snippet name.");
                        continue;
                    }

                    isWhitelisted = diskScopedKeys.Contains(cleanKey);
                } else {
                    isWhitelisted = !string.IsNullOrEmpty(ownerTypeName) &&
                                    diskScopedKeys.Contains($"{ownerTypeName}/{cleanKey}");
                }

                if (!isWhitelisted) {
                    string expectedFolder = string.IsNullOrEmpty(ownerTypeName) ? "<FxClassName>" : ownerTypeName;
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_NOT_WHITELISTED",
                        $".{methodName}('{rawShaderArg}') was not found at '{DefaultDefinitionsDirectory}/{expectedFolder}/{cleanKey}{FxCustomShaderGenerator.SnippetExtension}' or as '// @Shader {cleanKey}' in a '{FxCustomShaderGenerator.BundleExtension}' bundle.",
                        filePath,
                        callLine);
                }
            }
        }

        private static void AuditCompanionShaderSnippetsInFolder(
            string csFilePath,
            FxAuditReport report,
            HashSet<string> alreadyAuditedHlsl = null) {
            if (string.IsNullOrWhiteSpace(csFilePath) || !File.Exists(csFilePath)) {
                return;
            }

            string fxDir = ResolveOwningFxSubfolderFullPath(csFilePath);
            if (string.IsNullOrEmpty(fxDir) || !Directory.Exists(fxDir)) {
                return;
            }

            HashSet<string> visited = alreadyAuditedHlsl ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] snippetFiles = Directory.GetFiles(fxDir, $"*{FxCustomShaderGenerator.SnippetExtension}", SearchOption.AllDirectories);
            Array.Sort(snippetFiles, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < snippetFiles.Length; i++) {
                string fullHlsl = Path.GetFullPath(snippetFiles[i]);
                string norm = fullHlsl.Replace('\\', '/');
                if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                if (visited.Add(fullHlsl)) {
                    AuditSingleHlslSnippetFile(snippetFiles[i], report, visited);
                }
            }

            string[] bundleFiles = Directory.GetFiles(fxDir, $"*{FxCustomShaderGenerator.BundleExtension}", SearchOption.AllDirectories);
            Array.Sort(bundleFiles, StringComparer.OrdinalIgnoreCase);

            for (int b = 0; b < bundleFiles.Length; b++) {
                string fullBundle = Path.GetFullPath(bundleFiles[b]);
                string norm = fullBundle.Replace('\\', '/');
                if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                if (visited.Add(fullBundle)) {
                    string bundleSrc = File.ReadAllText(bundleFiles[b]);
                    var parseErrors = new List<string>(4);
                    var parseMsgs = new List<FxShaderCompileMessage>(4);
                    List<FxCustomShaderGenerator.ShaderBundleSection> sections =
                        FxCustomShaderGenerator.ParseShaderSections(bundleSrc, bundleFiles[b], parseErrors, parseMsgs);
                    for (int m = 0; m < parseMsgs.Count; m++) {
                        FxShaderCompileMessage msg = parseMsgs[m];
                        report.AddIssue(
                            FxAuditSeverity.Error,
                            "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                            msg.Message,
                            bundleFiles[b],
                            msg.SnippetLine > 0 ? msg.SnippetLine : msg.Line);
                    }

                    if (parseMsgs.Count == 0 && parseErrors.Count > 0) {
                        for (int e = 0; e < parseErrors.Count; e++) {
                            report.AddIssue(FxAuditSeverity.Error, "FX_STATIC_CUSTOM_SHADER_FORBIDDEN", parseErrors[e], bundleFiles[b]);
                        }
                    }

                    for (int s = 0; s < sections.Count; s++) {
                        var secErrors = new List<string>(4);
                        var secMsgs = new List<FxShaderCompileMessage>(4);
                        FxCustomShaderGenerator.ValidateBundleSectionWithIncludes(
                            sections[s],
                            bundleFiles[b],
                            secErrors,
                            secMsgs,
                            visited);
                        for (int m = 0; m < secMsgs.Count; m++) {
                            FxShaderCompileMessage msg = secMsgs[m];
                            report.AddIssue(
                                FxAuditSeverity.Error,
                                "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                                msg.Message,
                                string.IsNullOrEmpty(msg.Details) || msg.Details.IndexOf('/') < 0 ? bundleFiles[b] : msg.Details,
                                msg.SnippetLine > 0 ? msg.SnippetLine : msg.Line);
                        }

                        if (secMsgs.Count == 0 && secErrors.Count > 0) {
                            for (int e = 0; e < secErrors.Count; e++) {
                                report.AddIssue(FxAuditSeverity.Error, "FX_STATIC_CUSTOM_SHADER_FORBIDDEN", secErrors[e], bundleFiles[b]);
                            }
                        }
                    }
                }
            }

            string[] hlslFiles = Directory.GetFiles(fxDir, "*.hlsl", SearchOption.AllDirectories);
            Array.Sort(hlslFiles, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < hlslFiles.Length; i++) {
                string fullHlsl = Path.GetFullPath(hlslFiles[i]);
                string norm = fullHlsl.Replace('\\', '/');
                if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    FxCustomShaderGenerator.IsCustomShaderSourcePath(norm)) {
                    continue;
                }

                if (visited.Add(fullHlsl)) {
                    AuditSingleHlslIncludeFile(hlslFiles[i], report);
                }
            }
        }

        private static void AuditSingleHlslSnippetFile(
            string hlslPath,
            FxAuditReport report,
            HashSet<string> auditedHlslPaths) {
            string snippetSrc = File.ReadAllText(hlslPath);
            var errors = new List<string>(4);
            var structured = new List<FxShaderCompileMessage>(4);
            FxCustomShaderGenerator.ValidateSnippetSourceWithIncludes(
                snippetSrc,
                hlslPath,
                errors,
                structured,
                auditedHlslPaths);

            for (int i = 0; i < structured.Count; i++) {
                FxShaderCompileMessage m = structured[i];
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                    m.Message,
                    string.IsNullOrEmpty(m.Details) || m.Details.IndexOf('/') < 0 ? hlslPath : m.Details,
                    m.SnippetLine > 0 ? m.SnippetLine : m.Line);
            }

            if (structured.Count == 0 && errors.Count > 0) {
                for (int i = 0; i < errors.Count; i++) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                        errors[i],
                        hlslPath);
                }
            }
        }

        private static void AuditSingleHlslIncludeFile(string hlslPath, FxAuditReport report) {
            string includeSrc = File.ReadAllText(hlslPath);
            var errors = new List<string>(4);
            var structured = new List<FxShaderCompileMessage>(4);
            FxCustomShaderGenerator.ValidateIncludeSource(includeSrc, hlslPath, errors, structured);

            for (int i = 0; i < structured.Count; i++) {
                FxShaderCompileMessage m = structured[i];
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                    m.Message,
                    hlslPath,
                    m.SnippetLine > 0 ? m.SnippetLine : m.Line);
            }

            if (structured.Count == 0 && errors.Count > 0) {
                for (int i = 0; i < errors.Count; i++) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_CUSTOM_SHADER_FORBIDDEN",
                        errors[i],
                        hlslPath);
                }
            }
        }

        private static HashSet<string> CollectWhitelistCustomShaderKeys(string ownerTypeName = null) {
            var scopedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string defsFull = Path.GetFullPath(DefaultDefinitionsDirectory);
            if (!Directory.Exists(defsFull)) {
                return scopedKeys;
            }

            if (!string.IsNullOrWhiteSpace(ownerTypeName)) {
                string ownerDir = Path.Combine(defsFull, ownerTypeName);
                if (Directory.Exists(ownerDir)) {
                    List<FxCustomShaderGenerator.DiscoveredSnippetSource> owned =
                        FxCustomShaderGenerator.DiscoverFolderSnippets(ownerTypeName, $"{DefaultDefinitionsDirectory}/{ownerTypeName}");
                    for (int s = 0; s < owned.Count; s++) {
                        scopedKeys.Add(owned[s].CustomShaderId);
                    }
                }

                return scopedKeys;
            }

            string[] subDirs = Directory.GetDirectories(defsFull, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

            for (int d = 0; d < subDirs.Length; d++) {
                string folderName = Path.GetFileName(subDirs[d]);
                if (string.IsNullOrWhiteSpace(folderName) ||
                    string.Equals(folderName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                List<FxCustomShaderGenerator.DiscoveredSnippetSource> discovered =
                    FxCustomShaderGenerator.DiscoverFolderSnippets(folderName, $"{DefaultDefinitionsDirectory}/{folderName}");
                for (int s = 0; s < discovered.Count; s++) {
                    scopedKeys.Add(discovered[s].CustomShaderId);
                }
            }

            return scopedKeys;
        }

        private static string ResolveOwnerDefinitionName(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            string filePath) {
            if (syntax != null) {
                for (int i = 0; i < syntax.Types.Count; i++) {
                    TypeDeclInfo td = syntax.Types[i];
                    if (IsDefinitionType(td, aliases)) {
                        return td.Name;
                    }
                }
            }

            string fxFolderFull = ResolveOwningFxSubfolderFullPath(filePath);
            if (!string.IsNullOrEmpty(fxFolderFull)) {
                return Path.GetFileName(fxFolderFull);
            }

            if (syntax != null) {
                for (int i = 0; i < syntax.Types.Count; i++) {
                    TypeDeclInfo td = syntax.Types[i];
                    if (td.IsPartial && !string.IsNullOrEmpty(td.Name)) {
                        return td.Name;
                    }
                }

                for (int i = 0; i < syntax.Types.Count; i++) {
                    TypeDeclInfo td = syntax.Types[i];
                    if (td.TypeKind == CsTypeKind.Class && !td.IsNested && !string.IsNullOrEmpty(td.Name)) {
                        return td.Name;
                    }
                }

                if (syntax.Types.Count > 0 && !string.IsNullOrEmpty(syntax.Types[0].Name)) {
                    return syntax.Types[0].Name;
                }
            }

            if (!string.IsNullOrEmpty(filePath) && !string.Equals(filePath, "<in-memory>", StringComparison.Ordinal)) {
                return Path.GetFileNameWithoutExtension(filePath);
            }

            return string.Empty;
        }

        private static Dictionary<string, string> CollectStringConstantsAcrossSources(IReadOnlyList<string> sources) {
            var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
            var pendingAliases = new List<(string Key, string TargetKey, string QualifiedPrefix)>(8);
            if (sources == null) {
                return resolved;
            }

            for (int s = 0; s < sources.Count; s++) {
                string src = sources[s];
                if (string.IsNullOrEmpty(src)) {
                    continue;
                }

                CollectStringConstantsFromTokens(CSharpSyntaxScanner.Tokenize(src), resolved, pendingAliases);
            }

            for (int pass = 0; pass < 4 && pendingAliases.Count > 0; pass++) {
                bool anyProgress = false;
                for (int i = pendingAliases.Count - 1; i >= 0; i--) {
                    (string key, string targetKey, string prefix) = pendingAliases[i];
                    string val = null;
                    if (!string.IsNullOrEmpty(prefix) && resolved.TryGetValue(prefix + "." + targetKey, out string scopedVal)) {
                        val = scopedVal;
                    } else if (resolved.TryGetValue(targetKey, out string bareVal)) {
                        val = bareVal;
                    }

                    if (val != null) {
                        resolved[key] = val;
                        pendingAliases.RemoveAt(i);
                        anyProgress = true;
                    }
                }

                if (!anyProgress) {
                    break;
                }
            }

            return resolved;
        }

        private static void CollectStringConstantsFromTokens(
            List<CsToken> tokens,
            Dictionary<string, string> map,
            List<(string Key, string TargetKey, string QualifiedPrefix)> pendingAliases) {
            int count = tokens.Count - 1;
            var typeBraceStack = new Stack<string>(4);
            var braceIsType = new Stack<bool>(8);

            for (int i = 0; i < count; i++) {
                CsToken tok = tokens[i];
                if (tok.Text == "{") {
                    braceIsType.Push(false);
                    continue;
                }

                if (tok.Text == "}") {
                    if (braceIsType.Count > 0 && braceIsType.Pop() && typeBraceStack.Count > 0) {
                        typeBraceStack.Pop();
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword &&
                    (tok.Text == "class" || tok.Text == "struct" || tok.Text == "record")) {
                    int next = i + 1;
                    if (tok.Text == "record" && next < count &&
                        (tokens[next].Text == "class" || tokens[next].Text == "struct")) {
                        next++;
                    }

                    if (next < count && tokens[next].Kind == CsTokenKind.Identifier) {
                        int scan = next + 1;
                        while (scan < count && tokens[scan].Text != "{" && tokens[scan].Text != ";") {
                            scan++;
                        }

                        if (scan < count && tokens[scan].Text == "{") {
                            typeBraceStack.Push(tokens[next].Text);
                            braceIsType.Push(true);
                            i = scan;
                            continue;
                        }
                    }
                }

                bool isDeclKeyword = tok.Kind == CsTokenKind.Keyword && (tok.Text == "string" || tok.Text == "var");
                if (!isDeclKeyword) {
                    continue;
                }

                int declScan = i + 1;
                if (declScan < count && tokens[declScan].Text == "?") {
                    declScan++;
                }

                string enclosingType = typeBraceStack.Count > 0 ? typeBraceStack.Peek() : string.Empty;

                while (declScan + 2 < count) {
                    CsToken nameTok = tokens[declScan];
                    CsToken eqTok = tokens[declScan + 1];
                    if (nameTok.Kind != CsTokenKind.Identifier || eqTok.Text != "=") {
                        break;
                    }

                    int rhsIdx = declScan + 2;
                    if (tokens[rhsIdx].Kind == CsTokenKind.StringLiteral && tokens[rhsIdx].StringValue != null) {
                        string val = tokens[rhsIdx].StringValue;
                        if (rhsIdx + 1 >= count || tokens[rhsIdx + 1].Text == ";" || tokens[rhsIdx + 1].Text == ",") {
                            map[nameTok.Text] = val;
                            if (!string.IsNullOrEmpty(enclosingType)) {
                                map[$"{enclosingType}.{nameTok.Text}"] = val;
                            }
                        }

                        declScan = rhsIdx + 1;
                    } else if (TryReadConstantChainAt(tokens, ref rhsIdx, count, out string targetChain)) {
                        if (rhsIdx >= count || tokens[rhsIdx].Text == ";" || tokens[rhsIdx].Text == ",") {
                            pendingAliases.Add((nameTok.Text, targetChain, enclosingType));
                            if (!string.IsNullOrEmpty(enclosingType)) {
                                pendingAliases.Add(($"{enclosingType}.{nameTok.Text}", targetChain, enclosingType));
                            }
                        }

                        declScan = rhsIdx;
                    } else {
                        break;
                    }

                    if (declScan < count && tokens[declScan].Text == ",") {
                        declScan++;
                        continue;
                    }

                    break;
                }
            }
        }

        private static bool TryReadConstantChainAt(
            List<CsToken> tokens,
            ref int index,
            int count,
            out string chain) {
            var sb = new StringBuilder();
            int start = index;
            while (index < count) {
                CsToken tok = tokens[index];
                if (tok.Kind != CsTokenKind.Identifier) {
                    index = start;
                    chain = string.Empty;
                    return false;
                }

                sb.Append(tok.Text);
                index++;
                if (index < count && tokens[index].Text == ".") {
                    sb.Append('.');
                    index++;
                    continue;
                }

                break;
            }

            chain = sb.ToString();
            return chain.Length > 0;
        }

        private static ShaderArgExtractionResult TryExtractOptionalShaderArgString(
            List<CsToken> tokens,
            int openParenIdx,
            int targetPositionalIndex,
            string targetNamedArg,
            Dictionary<string, string> constants,
            out string value) {
            value = string.Empty;
            int count = tokens.Count - 1;
            int depth = 1;
            int argIndex = 0;
            int argStart = openParenIdx + 1;

            for (int idx = openParenIdx + 1; idx < count && depth > 0; idx++) {
                string t = tokens[idx].Text;
                if (t == "(" || t == "[" || t == "{") {
                    depth++;
                    continue;
                }

                if (t == ")" || t == "]" || t == "}") {
                    depth--;
                    if (depth == 0) {
                        if (idx > argStart) {
                            ShaderArgExtractionResult res = TryMatchArg(
                                tokens,
                                argStart,
                                idx,
                                argIndex,
                                targetPositionalIndex,
                                targetNamedArg,
                                constants,
                                out value);
                            if (res != ShaderArgExtractionResult.NotProvided) {
                                return res;
                            }
                        }

                        break;
                    }

                    continue;
                }

                if (t == "," && depth == 1) {
                    ShaderArgExtractionResult res = TryMatchArg(
                        tokens,
                        argStart,
                        idx,
                        argIndex,
                        targetPositionalIndex,
                        targetNamedArg,
                        constants,
                        out value);
                    if (res != ShaderArgExtractionResult.NotProvided) {
                        return res;
                    }

                    argIndex++;
                    argStart = idx + 1;
                }
            }

            return ShaderArgExtractionResult.NotProvided;
        }

        private static ShaderArgExtractionResult TryMatchArg(
            List<CsToken> tokens,
            int start,
            int endExclusive,
            int positionalIndex,
            int targetPositionalIndex,
            string targetNamedArg,
            Dictionary<string, string> constants,
            out string value) {
            value = string.Empty;
            if (start >= endExclusive) {
                return ShaderArgExtractionResult.NotProvided;
            }

            int exprStart = start;
            if (start + 1 < endExclusive &&
                tokens[start].Kind == CsTokenKind.Identifier &&
                tokens[start + 1].Text == ":") {
                if (!string.Equals(tokens[start].Text, targetNamedArg, StringComparison.Ordinal)) {
                    return ShaderArgExtractionResult.NotProvided;
                }

                exprStart = start + 2;
            } else if (positionalIndex != targetPositionalIndex) {
                return ShaderArgExtractionResult.NotProvided;
            }

            if (exprStart >= endExclusive) {
                return ShaderArgExtractionResult.DynamicOrInvalid;
            }

            if (exprStart + 1 == endExclusive && tokens[exprStart].Text == "null") {
                return ShaderArgExtractionResult.NotProvided;
            }

            var sb = new StringBuilder();
            bool expectingOperand = true;
            for (int k = exprStart; k < endExclusive; k++) {
                CsToken tok = tokens[k];
                if (expectingOperand) {
                    if (tok.Kind == CsTokenKind.StringLiteral && tok.StringValue != null) {
                        sb.Append(tok.StringValue);
                        expectingOperand = false;
                        continue;
                    }

                    int tmp = k;
                    if (TryReadConstantChainAt(tokens, ref tmp, endExclusive, out string chain) &&
                        TryLookupConstant(constants, chain, out string resolved)) {
                        sb.Append(resolved);
                        k = tmp - 1;
                        expectingOperand = false;
                        continue;
                    }

                    return ShaderArgExtractionResult.DynamicOrInvalid;
                }

                if (tok.Text == "+") {
                    expectingOperand = true;
                    continue;
                }

                return ShaderArgExtractionResult.DynamicOrInvalid;
            }

            if (expectingOperand) {
                return ShaderArgExtractionResult.DynamicOrInvalid;
            }

            value = sb.ToString();
            return ShaderArgExtractionResult.ConstantString;
        }

        private static bool TryExtractFirstArgString(
            List<CsToken> tokens,
            int openParenIdx,
            Dictionary<string, string> constants,
            out string value) {
            value = string.Empty;
            int count = tokens.Count - 1;
            int idx = openParenIdx + 1;
            if (idx >= count || tokens[idx].Text == ")") {
                return false;
            }

            if (idx + 1 < count &&
                tokens[idx].Kind == CsTokenKind.Identifier &&
                tokens[idx + 1].Text == ":") {
                idx += 2;
            }

            if (idx >= count) {
                return false;
            }

            var sb = new StringBuilder();
            bool expectingOperand = true;
            while (idx < count) {
                CsToken tok = tokens[idx];
                if (tok.Text == "," || tok.Text == ")") {
                    if (expectingOperand) {
                        return false;
                    }

                    value = sb.ToString();
                    return true;
                }

                if (expectingOperand) {
                    if (tok.Kind == CsTokenKind.StringLiteral) {
                        if (tok.StringValue == null) {
                            return false;
                        }

                        sb.Append(tok.StringValue);
                        idx++;
                        expectingOperand = false;
                        continue;
                    }

                    if (TryReadConstantChainAt(tokens, ref idx, count, out string chain) &&
                        TryLookupConstant(constants, chain, out string resolved)) {
                        sb.Append(resolved);
                        expectingOperand = false;
                        continue;
                    }

                    return false;
                }

                if (tok.Text == "+") {
                    idx++;
                    expectingOperand = true;
                    continue;
                }

                return false;
            }

            return false;
        }

        private static bool TryLookupConstant(
            Dictionary<string, string> constants,
            string chain,
            out string resolved) {
            if (constants.TryGetValue(chain, out resolved)) {
                return true;
            }

            int lastDot = chain.LastIndexOf('.');
            if (lastDot > 0) {
                string twoPart = chain.Substring(chain.LastIndexOf('.', lastDot - 1) + 1);
                if (constants.TryGetValue(twoPart, out resolved)) {
                    return true;
                }

                string leaf = chain.Substring(lastDot + 1);
                if (constants.TryGetValue(leaf, out resolved)) {
                    return true;
                }
            }

            resolved = null;
            return false;
        }

        private static bool IsSafeCustomShaderKeyFormat(string cleanKey) {
            if (string.IsNullOrWhiteSpace(cleanKey)) {
                return false;
            }

            int slashIdx = cleanKey.IndexOf('/');
            if (slashIdx >= 0) {
                if (cleanKey.IndexOf('/', slashIdx + 1) >= 0) {
                    return false;
                }

                string scope = cleanKey.Substring(0, slashIdx);
                string name = cleanKey.Substring(slashIdx + 1);
                return IsSafeTokenSegment(scope) && IsSafeTokenSegment(name);
            }

            return IsSafeTokenSegment(cleanKey);
        }

        private static bool IsSafeTokenSegment(string seg) {
            if (string.IsNullOrWhiteSpace(seg)) {
                return false;
            }

            for (int i = 0; i < seg.Length; i++) {
                char c = seg[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-')) {
                    return false;
                }
            }

            return true;
        }
    }
}
