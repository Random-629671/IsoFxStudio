using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Editor.CustomAssets;

namespace FxStudio.Editor.Auditor {
    public static partial class IsoFxStaticAuditor {
        private const string ExpectedDefinitionsNamespace = "FxStudio.Definitions";

        private static readonly HashSet<string> ForbiddenHelperBaseTypes = new HashSet<string>(StringComparer.Ordinal) {
            "Object",
            "UnityEngine.Object",
            "Component",
            "UnityEngine.Component",
            "Behaviour",
            "UnityEngine.Behaviour",
            "MonoBehaviour",
            "UnityEngine.MonoBehaviour",
            "ScriptableObject",
            "UnityEngine.ScriptableObject",
            "Editor",
            "UnityEditor.Editor",
            "EditorWindow",
            "UnityEditor.EditorWindow",
            "AssetPostprocessor",
            "UnityEditor.AssetPostprocessor"
        };

        private static bool IsGeneratedEmbeddedBundleFile(string filePath, ScannedCSharpSyntax syntax) {
            if (string.IsNullOrEmpty(filePath) ||
                !filePath.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                return false;
            }

            for (int i = 0; i < syntax.MemberChains.Count; i++) {
                if (string.Equals(syntax.MemberChains[i].RootIdentifier, "FxEmbeddedSvgRegistry", StringComparison.Ordinal)) {
                    return true;
                }
            }

            return false;
        }

        private static bool IsDefinitionType(TypeDeclInfo typeInfo, Dictionary<string, string> aliases) {
            for (int b = 0; b < typeInfo.BaseTypes.Count; b++) {
                string bt = ResolveAlias(typeInfo.BaseTypes[b], aliases);
                if (MatchesContractType(bt, "FxDefinitionBase", "FxStudio.Core.FxDefinitionBase") ||
                    MatchesContractType(bt, "IFxDefinition", "FxStudio.Core.IFxDefinition") ||
                    MatchesContractType(bt, "IPureFx", "FxStudio.Core.IPureFx") ||
                    MatchesContractType(bt, "ISimulatedFx", "FxStudio.Core.ISimulatedFx")) {
                    return true;
                }
            }

            return false;
        }

        private static bool HasDefinitionBaseType(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases) {
            for (int i = 0; i < syntax.Types.Count; i++) {
                if (IsDefinitionType(syntax.Types[i], aliases)) {
                    return true;
                }
            }

            return false;
        }

        private static string ResolveOwningFxSubfolderFullPath(
            string filePath,
            string definitionsDir = DefaultDefinitionsDirectory) {
            if (string.IsNullOrWhiteSpace(filePath) ||
                string.Equals(filePath, "<in-memory>", StringComparison.Ordinal)) {
                return string.Empty;
            }

            string fullPath = Path.GetFullPath(filePath).Replace('\\', '/');
            string defsFull = Path.GetFullPath(definitionsDir).Replace('\\', '/').TrimEnd('/') + "/";
            if (!fullPath.StartsWith(defsFull, StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }

            string remainder = fullPath.Substring(defsFull.Length);
            int slash = remainder.IndexOf('/');
            if (slash <= 0) {
                return string.Empty;
            }

            string fxFolderName = remainder.Substring(0, slash);
            if (string.Equals(fxFolderName, FxCustomShaderGenerator.GeneratedSubfolderName, StringComparison.OrdinalIgnoreCase)) {
                return string.Empty;
            }

            return Path.GetFullPath(defsFull + fxFolderName);
        }

        private static List<string> CollectFolderCsPeersOnDisk(string filePath) {
            var peers = new List<string>(4);
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) {
                return peers;
            }

            string fxFolderFull = ResolveOwningFxSubfolderFullPath(filePath);
            if (string.IsNullOrEmpty(fxFolderFull) || !Directory.Exists(fxFolderFull)) {
                return peers;
            }

            string[] csFiles = Directory.GetFiles(fxFolderFull, "*.cs", SearchOption.AllDirectories);
            Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < csFiles.Length; i++) {
                string norm = csFiles[i].Replace('\\', '/');
                if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                peers.Add(csFiles[i]);
            }

            return peers;
        }

        private static List<string> MergeUniquePaths(
            List<string> listA,
            List<string> listB,
            string requiredPath) {
            var merged = new List<string>(8);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(requiredPath) && File.Exists(requiredPath)) {
                string fullReq = Path.GetFullPath(requiredPath);
                if (seen.Add(fullReq)) {
                    merged.Add(fullReq);
                }
            }

            if (listA != null) {
                for (int i = 0; i < listA.Count; i++) {
                    string full = Path.GetFullPath(listA[i]);
                    if (seen.Add(full)) {
                        merged.Add(full);
                    }
                }
            }

            if (listB != null) {
                for (int i = 0; i < listB.Count; i++) {
                    string full = Path.GetFullPath(listB[i]);
                    if (seen.Add(full)) {
                        merged.Add(full);
                    }
                }
            }

            return merged;
        }

        private static bool TryCollectPartialPeerGroupOnDisk(
            string filePath,
            ScannedCSharpSyntax syntax,
            out List<string> peerPaths) {
            peerPaths = null;
            string partialTypeName = null;
            for (int i = 0; i < syntax.Types.Count; i++) {
                if (syntax.Types[i].IsPartial && !string.IsNullOrEmpty(syntax.Types[i].Name)) {
                    partialTypeName = syntax.Types[i].Name;
                    break;
                }
            }

            if (string.IsNullOrEmpty(partialTypeName) || !File.Exists(filePath)) {
                return false;
            }

            string fxFolder = ResolveOwningFxSubfolderFullPath(filePath);
            string searchDir = !string.IsNullOrEmpty(fxFolder)
                ? fxFolder
                : Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (string.IsNullOrEmpty(searchDir) || !Directory.Exists(searchDir)) {
                return false;
            }

            SearchOption opt = !string.IsNullOrEmpty(fxFolder) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            string[] candidates = Directory.GetFiles(searchDir, "*.cs", opt);
            Array.Sort(candidates, StringComparer.OrdinalIgnoreCase);

            var found = new List<string>(candidates.Length);
            string fullSelf = Path.GetFullPath(filePath);
            for (int i = 0; i < candidates.Length; i++) {
                string cand = candidates[i];
                string norm = cand.Replace('\\', '/');
                if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                ScannedCSharpSyntax candSyntax = string.Equals(Path.GetFullPath(cand), fullSelf, StringComparison.OrdinalIgnoreCase)
                    ? syntax
                    : CSharpSyntaxScanner.Scan(File.ReadAllText(cand));

                for (int t = 0; t < candSyntax.Types.Count; t++) {
                    if (candSyntax.Types[t].IsPartial &&
                        string.Equals(candSyntax.Types[t].Name, partialTypeName, StringComparison.Ordinal)) {
                        found.Add(cand);
                        break;
                    }
                }
            }

            if (found.Count <= 1) {
                return false;
            }

            peerPaths = found;
            return true;
        }

        private static bool IsCompanionHelperInsideValidFxFolder(
            string filePath,
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            FxAuditReport report) {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) {
                return false;
            }

            string fxFolderFull = ResolveOwningFxSubfolderFullPath(filePath);
            if (string.IsNullOrEmpty(fxFolderFull) || !Directory.Exists(fxFolderFull)) {
                return false;
            }

            string fullPath = Path.GetFullPath(filePath);
            if (syntax.Types.Count == 0) {
                return false;
            }

            if (!FolderContainsDefinitionType(fxFolderFull, fullPath, out string definitionTypeName)) {
                return false;
            }

            for (int i = 0; i < syntax.Types.Count; i++) {
                if (!IsAllowedCompanionType(syntax.Types[i], aliases, definitionTypeName)) {
                    return false;
                }
            }

            return true;
        }

        private static bool FolderContainsDefinitionType(
            string fxFolderFull,
            string excludedFullPath,
            out string definitionTypeName) {
            definitionTypeName = string.Empty;
            string folderName = Path.GetFileName(fxFolderFull);
            string preferredPrimary = Path.Combine(fxFolderFull, folderName + ".cs");
            if (File.Exists(preferredPrimary) &&
                !string.Equals(Path.GetFullPath(preferredPrimary), excludedFullPath, StringComparison.OrdinalIgnoreCase)) {
                ScannedCSharpSyntax pSyntax = CSharpSyntaxScanner.Scan(File.ReadAllText(preferredPrimary));
                Dictionary<string, string> pAliases = ExtractAliases(pSyntax);
                for (int t = 0; t < pSyntax.Types.Count; t++) {
                    if (IsDefinitionType(pSyntax.Types[t], pAliases)) {
                        definitionTypeName = pSyntax.Types[t].Name;
                        return true;
                    }
                }
            }

            string[] candidates = Directory.GetFiles(fxFolderFull, "*.cs", SearchOption.AllDirectories);
            Array.Sort(candidates, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < candidates.Length; i++) {
                string cand = candidates[i];
                string norm = cand.Replace('\\', '/');
                if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFullPath(cand), excludedFullPath, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                ScannedCSharpSyntax candSyntax = CSharpSyntaxScanner.Scan(File.ReadAllText(cand));
                Dictionary<string, string> candAliases = ExtractAliases(candSyntax);
                for (int t = 0; t < candSyntax.Types.Count; t++) {
                    if (IsDefinitionType(candSyntax.Types[t], candAliases)) {
                        definitionTypeName = candSyntax.Types[t].Name;
                        return true;
                    }
                }
            }

            return false;
        }

        private static void ValidateCompanionEntryHelpers(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            string filePath,
            string definitionTypeName,
            FxAuditReport report) {
            for (int i = 0; i < syntax.Types.Count; i++) {
                TypeDeclInfo td = syntax.Types[i];
                if (!IsAllowedCompanionType(td, aliases, definitionTypeName)) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_MISSING_DEFINITION_BASE",
                        $"Companion type '{td.Name}' inside Definitions/{definitionTypeName}/ must be a struct, readonly struct, enum, static class, partial of '{definitionTypeName}', or private/internal class not inheriting UnityEngine.Object.",
                        filePath,
                        td.Line);
                }
            }
        }

        private static bool IsAllowedCompanionType(
            TypeDeclInfo td,
            Dictionary<string, string> aliases,
            string definitionTypeName) {
            for (int b = 0; b < td.BaseTypes.Count; b++) {
                string resolvedBase = ResolveAlias(td.BaseTypes[b], aliases);
                if (ForbiddenHelperBaseTypes.Contains(resolvedBase)) {
                    return false;
                }
            }

            if (IsDefinitionType(td, aliases)) {
                return true;
            }

            if (td.IsPartial &&
                !string.IsNullOrEmpty(definitionTypeName) &&
                string.Equals(td.Name, definitionTypeName, StringComparison.Ordinal)) {
                return true;
            }

            if (td.TypeKind == CsTypeKind.Struct || td.TypeKind == CsTypeKind.Enum) {
                return true;
            }

            if (td.IsStatic) {
                return true;
            }

            if (td.TypeKind == CsTypeKind.Interface) {
                return td.AccessModifier != CsAccessModifier.Public;
            }

            return td.AccessModifier == CsAccessModifier.Private ||
                   td.AccessModifier == CsAccessModifier.Internal ||
                   td.AccessModifier == CsAccessModifier.PrivateProtected ||
                   td.AccessModifier == CsAccessModifier.File ||
                   td.AccessModifier == CsAccessModifier.Default;
        }

        private static void MergeSyntaxForContract(
            ScannedCSharpSyntax src,
            ScannedCSharpSyntax dst,
            Dictionary<string, string> mergedAliases) {
            for (int i = 0; i < src.Usings.Count; i++) {
                UsingDirectiveInfo u = src.Usings[i];
                dst.Usings.Add(u);
                if (!string.IsNullOrEmpty(u.Alias)) {
                    mergedAliases[u.Alias] = NormalizeGlobalPrefix(u.Target);
                }
            }

            dst.Types.AddRange(src.Types);
            dst.ObjectCreations.AddRange(src.ObjectCreations);
            dst.MemberChains.AddRange(src.MemberChains);
            dst.TypeReferences.AddRange(src.TypeReferences);
            dst.DeclaredValueIdentifiers.AddRange(src.DeclaredValueIdentifiers);
            dst.MethodNames.AddRange(src.MethodNames);
            dst.PropertyNames.AddRange(src.PropertyNames);
            if (src.HasMetaProperty) {
                if (!dst.HasMetaProperty) {
                    dst.MetaPropertyLine = src.MetaPropertyLine;
                }

                dst.HasMetaProperty = true;
            }

            if (src.MetaReturnsDefault) {
                dst.MetaReturnsDefault = true;
            }
        }

        private static void ValidateDefinitionContract(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            string filePath,
            FxAuditReport report,
            string primarySource = null) {
            bool foundDefinitionType = false;
            bool isPureFx = false;
            var definitionTypeNames = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < syntax.Types.Count; i++) {
                TypeDeclInfo typeInfo = syntax.Types[i];
                for (int b = 0; b < typeInfo.BaseTypes.Count; b++) {
                    string bt = ResolveAlias(typeInfo.BaseTypes[b], aliases);
                    if (MatchesContractType(bt, "FxDefinitionBase", "FxStudio.Core.FxDefinitionBase") ||
                        MatchesContractType(bt, "IFxDefinition", "FxStudio.Core.IFxDefinition") ||
                        MatchesContractType(bt, "IPureFx", "FxStudio.Core.IPureFx") ||
                        MatchesContractType(bt, "ISimulatedFx", "FxStudio.Core.ISimulatedFx")) {
                        foundDefinitionType = true;
                        if (!string.IsNullOrEmpty(typeInfo.Name)) {
                            definitionTypeNames.Add(typeInfo.Name);
                        }
                    }

                    if (MatchesContractType(bt, "IPureFx", "FxStudio.Core.IPureFx")) {
                        isPureFx = true;
                    }
                }
            }

            if (!foundDefinitionType) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_MISSING_DEFINITION_BASE",
                    "File must declare a class inheriting from FxDefinitionBase or implementing IFxDefinition / ISimulatedFx / IPureFx.",
                    filePath);
                return;
            }

            ValidateDefinitionsNamespace(primarySource, filePath, report);

            bool defHasMeta = false;
            int defMetaLine = syntax.MetaPropertyLine;
            bool defHasBuild = false;
            bool defHasEvaluatePure = false;

            if (definitionTypeNames.Count > 0 && syntax.Types.Count > 0) {
                for (int i = 0; i < syntax.Types.Count; i++) {
                    TypeDeclInfo td = syntax.Types[i];
                    if (!definitionTypeNames.Contains(td.Name)) {
                        continue;
                    }

                    if (td.HasMetaProperty) {
                        defHasMeta = true;
                        if (td.MetaPropertyLine > 0) {
                            defMetaLine = td.MetaPropertyLine;
                        }
                    }

                    for (int m = 0; m < td.MethodNames.Count; m++) {
                        string mName = td.MethodNames[m];
                        if (string.Equals(mName, "Build", StringComparison.Ordinal)) {
                            defHasBuild = true;
                        } else if (string.Equals(mName, "EvaluatePure", StringComparison.Ordinal)) {
                            defHasEvaluatePure = true;
                        }
                    }
                }
            } else {
                defHasMeta = syntax.HasMetaProperty;
                defHasBuild = syntax.MethodNames.Contains("Build");
                defHasEvaluatePure = syntax.MethodNames.Contains("EvaluatePure");
            }

            if (!defHasMeta) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_MISSING_META",
                    "FX definition must declare 'public override FxMeta Meta' with Id, DisplayName, Category, Duration, and IsLooping.",
                    filePath);
            } else {
                ValidateFxMetaArguments(syntax, aliases, defMetaLine, filePath, report);
            }

            if (!defHasBuild) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_MISSING_BUILD",
                    "FX definition must implement 'Build(FxBlueprint bp, FxContext ctx)'.",
                    filePath);
            }

            if (isPureFx && !defHasEvaluatePure) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_MISSING_EVALUATE_PURE",
                    "Pure FX implementing IPureFx must implement 'EvaluatePure(FxPureEvalState state)'.",
                    filePath);
            }
        }

        private static void ValidateDefinitionsNamespace(
            string primarySource,
            string filePath,
            FxAuditReport report) {
            if (string.IsNullOrEmpty(primarySource) ||
                string.IsNullOrEmpty(filePath) ||
                string.Equals(filePath, "<in-memory>", StringComparison.Ordinal) ||
                string.IsNullOrEmpty(ResolveOwningFxSubfolderFullPath(filePath))) {
                return;
            }

            List<CsToken> tokens = CSharpSyntaxScanner.Tokenize(primarySource);
            int count = tokens.Count - 1;
            bool foundAnyNamespace = false;
            bool foundExpectedNamespace = false;
            string firstFoundNamespace = string.Empty;
            int firstFoundLine = 1;

            for (int i = 0; i < count; i++) {
                if (tokens[i].Kind != CsTokenKind.Keyword || tokens[i].Text != "namespace") {
                    continue;
                }

                int idx = i + 1;
                var sb = new StringBuilder();
                while (idx < count && tokens[idx].Kind == CsTokenKind.Identifier) {
                    sb.Append(tokens[idx].Text);
                    idx++;
                    if (idx < count && tokens[idx].Text == ".") {
                        sb.Append('.');
                        idx++;
                        continue;
                    }

                    break;
                }

                if (sb.Length == 0 || idx >= count || (tokens[idx].Text != "{" && tokens[idx].Text != ";")) {
                    continue;
                }

                string ns = sb.ToString();
                if (!foundAnyNamespace) {
                    foundAnyNamespace = true;
                    firstFoundNamespace = ns;
                    firstFoundLine = tokens[i].Line;
                }

                if (string.Equals(ns, ExpectedDefinitionsNamespace, StringComparison.Ordinal) ||
                    ns.StartsWith(ExpectedDefinitionsNamespace + ".", StringComparison.Ordinal)) {
                    foundExpectedNamespace = true;
                    break;
                }
            }

            if (!foundExpectedNamespace) {
                string msg = foundAnyNamespace
                    ? $"FX definition namespace '{firstFoundNamespace}' must be '{ExpectedDefinitionsNamespace}' (or a sub-namespace under it)."
                    : $"FX definition inside '{DefaultDefinitionsDirectory}/' must be declared in 'namespace {ExpectedDefinitionsNamespace}'.";
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_INVALID_NAMESPACE",
                    msg,
                    filePath,
                    firstFoundLine,
                    fixHint: $"Wrap the FX definition class in 'namespace {ExpectedDefinitionsNamespace} {{ ... }}'.");
            }
        }

        private static void ValidateFxMetaArguments(
            ScannedCSharpSyntax syntax,
            Dictionary<string, string> aliases,
            int metaLine,
            string filePath,
            FxAuditReport report) {
            ObjectCreationInfo? metaCtor = null;
            for (int i = 0; i < syntax.ObjectCreations.Count; i++) {
                string resolvedType = ResolveAlias(syntax.ObjectCreations[i].TypeName, aliases);
                if (MatchesContractType(resolvedType, "FxMeta", "FxStudio.Core.FxMeta")) {
                    if (!metaCtor.HasValue || (metaLine > 0 && syntax.ObjectCreations[i].Line == metaLine)) {
                        metaCtor = syntax.ObjectCreations[i];
                        if (metaLine > 0 && syntax.ObjectCreations[i].Line == metaLine) {
                            break;
                        }
                    }
                }
            }

            if (!metaCtor.HasValue) {
                if (syntax.MetaReturnsDefault) {
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_STATIC_INCOMPLETE_META",
                        "FxMeta declaration cannot return default(FxMeta). Explicitly construct FxMeta with Id, DisplayName, Category, Duration, and IsLooping.",
                        filePath,
                        metaLine);
                }

                return;
            }

            List<ArgumentInfo> args = metaCtor.Value.Arguments;
            int positionalCount = 0;
            bool hasNamedId = false;
            bool hasNamedDisplayName = false;
            bool hasNamedCategory = false;
            bool hasNamedDuration = false;
            bool hasNamedIsLooping = false;

            for (int i = 0; i < args.Count; i++) {
                string argName = args[i].Name;
                if (string.IsNullOrEmpty(argName)) {
                    positionalCount++;
                    continue;
                }

                switch (argName) {
                    case "id":
                        hasNamedId = true;
                        break;
                    case "displayName":
                        hasNamedDisplayName = true;
                        break;
                    case "category":
                        hasNamedCategory = true;
                        break;
                    case "duration":
                        hasNamedDuration = true;
                        break;
                    case "isLooping":
                        hasNamedIsLooping = true;
                        break;
                }
            }

            bool hasId = positionalCount >= 1 || hasNamedId;
            bool hasDisplayName = positionalCount >= 2 || hasNamedDisplayName;
            bool hasCategory = positionalCount >= 3 || hasNamedCategory;
            bool hasDuration = positionalCount >= 4 || hasNamedDuration;
            bool hasIsLooping = positionalCount >= 5 || hasNamedIsLooping;

            if (!hasId || !hasDisplayName || !hasCategory || !hasDuration || !hasIsLooping) {
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_STATIC_INCOMPLETE_META",
                    "FxMeta declaration must specify Id, DisplayName, Category, Duration, and IsLooping.",
                    filePath,
                    metaCtor.Value.Line);
            }
        }

        private static bool MatchesContractType(string normalizedType, string shortName, string fullName) {
            return string.Equals(normalizedType, shortName, StringComparison.Ordinal) ||
                   string.Equals(normalizedType, fullName, StringComparison.Ordinal);
        }

        private static bool MatchesForbiddenQualifiedChain(string resolvedChain) {
            if (string.IsNullOrEmpty(resolvedChain)) {
                return false;
            }

            int dotIdx = resolvedChain.IndexOf('.');
            if (dotIdx < 0) {
                return false;
            }

            foreach (string forbidden in ForbiddenStaticRoots) {
                if (string.Equals(resolvedChain, forbidden, StringComparison.Ordinal) ||
                    resolvedChain.StartsWith(forbidden + ".", StringComparison.Ordinal)) {
                    return true;
                }
            }

            foreach (string forbiddenType in ForbiddenRawTypes) {
                if (string.Equals(resolvedChain, forbiddenType, StringComparison.Ordinal) ||
                    resolvedChain.StartsWith(forbiddenType + ".", StringComparison.Ordinal)) {
                    return true;
                }
            }

            return false;
        }

        private static string NormalizeGlobalPrefix(string identifier) {
            if (string.IsNullOrEmpty(identifier)) {
                return string.Empty;
            }

            return identifier.StartsWith("global::", StringComparison.Ordinal)
                ? identifier.Substring("global::".Length)
                : identifier;
        }

        private static string ResolveAlias(string identifier, Dictionary<string, string> aliases) {
            string clean = NormalizeGlobalPrefix(identifier);
            if (aliases.TryGetValue(clean, out string target)) {
                return target;
            }

            return clean;
        }

        private static string ReplaceRootWithResolved(string fullChain, string originalRoot, string resolvedRoot) {
            if (string.IsNullOrEmpty(originalRoot) || originalRoot == resolvedRoot) {
                return fullChain;
            }

            if (fullChain == originalRoot) {
                return resolvedRoot;
            }

            if (fullChain.StartsWith(originalRoot + ".", StringComparison.Ordinal)) {
                return resolvedRoot + fullChain.Substring(originalRoot.Length);
            }

            return fullChain;
        }
    }
}
