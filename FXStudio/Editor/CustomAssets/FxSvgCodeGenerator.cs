using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.CustomAssets {
    public sealed class FxSvgSyncResult {
        public bool Success;
        public bool GeneratedFileUpdated;
        public int ParsedSvgCount;
        public string GeneratedAssetPath;
        public readonly List<string> Errors = new List<string>();
    }

    public static class FxSvgCodeGenerator {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public static string GetGeneratedAssetPath(string fxClassName) {
            return $"{FxStudioPaths.DefinitionsFolder}/{fxClassName}/{fxClassName}.Generated.cs";
        }

        public static FxSvgSyncResult SyncFolderSvgs(
            string fxClassName,
            string fxFolderAssetPath,
            bool importIfChanged = true) {
            var result = new FxSvgSyncResult {
                GeneratedAssetPath = GetGeneratedAssetPath(fxClassName)
            };

            string fullFolder = Path.GetFullPath(fxFolderAssetPath);
            if (!Directory.Exists(fullFolder)) {
                result.Success = true;
                return result;
            }

            string[] svgFiles = Directory.GetFiles(fullFolder, "*.svg", SearchOption.AllDirectories);
            Array.Sort(svgFiles, StringComparer.OrdinalIgnoreCase);

            var parsedDocs = new List<(string RelPath, FxSvgDocumentData Doc)>(svgFiles.Length);
            for (int i = 0; i < svgFiles.Length; i++) {
                string normFull = svgFiles[i].Replace('\\', '/');
                if (normFull.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0) {
                    continue;
                }

                string relPath = MakeRelativePath(fullFolder, normFull);
                try {
                    string svgXml = File.ReadAllText(normFull);
                    FxSvgDocumentData doc = FxSvgDocumentParser.ParseSvgXml(svgXml, relPath);
                    parsedDocs.Add((relPath, doc));
                    FxEmbeddedSvgRegistry.Register(fxClassName, relPath, doc);
                } catch (Exception ex) {
                    result.Errors.Add($"SVG '{ToAssetRelativePath(normFull)}': {ex.Message}");
                }
            }

            result.ParsedSvgCount = parsedDocs.Count;
            if (result.Errors.Count > 0) {
                result.Success = false;
                return result;
            }

            string fullGenPath = Path.GetFullPath(result.GeneratedAssetPath);
            if (parsedDocs.Count == 0) {
                if (File.Exists(fullGenPath)) {
                    AssetDatabase.DeleteAsset(result.GeneratedAssetPath);
                    result.GeneratedFileUpdated = true;
                }

                result.Success = true;
                return result;
            }

            string ownerQualifiedType = ResolveOwnerQualifiedTypeName(fxClassName, fxFolderAssetPath);
            string generatedSource = BuildGeneratedSource(fxClassName, parsedDocs, ownerQualifiedType);
            bool wrote = WriteTextIfChanged(fullGenPath, generatedSource);
            result.GeneratedFileUpdated = wrote;
            if (wrote && importIfChanged) {
                AssetDatabase.ImportAsset(result.GeneratedAssetPath, ImportAssetOptions.ForceSynchronousImport);
            }

            result.Success = true;
            return result;
        }

        public static string ResolveOwnerQualifiedTypeName(
            string fxClassName,
            string fxFolderAssetPath = null) {
            if (string.IsNullOrWhiteSpace(fxClassName)) {
                return "global::FxStudio.Definitions.UnknownFx";
            }

            string safeClassToken = SanitizeIdentifier(fxClassName);
            string searchFolder = string.IsNullOrWhiteSpace(fxFolderAssetPath)
                ? $"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{fxClassName}"
                : fxFolderAssetPath;

            string fullFolder = Path.GetFullPath(searchFolder);
            if (Directory.Exists(fullFolder)) {
                string[] csFiles = Directory.GetFiles(fullFolder, "*.cs", SearchOption.AllDirectories);
                Array.Sort(csFiles, StringComparer.OrdinalIgnoreCase);

                string primaryFile = Path.Combine(fullFolder, fxClassName + ".cs");
                if (File.Exists(primaryFile) &&
                    TryFindTypeQualifiedNameInFile(primaryFile, safeClassToken, out string primaryQualified)) {
                    return primaryQualified;
                }

                for (int i = 0; i < csFiles.Length; i++) {
                    string norm = csFiles[i].Replace('\\', '/');
                    if (norm.IndexOf($"/{FxCustomShaderGenerator.GeneratedSubfolderName}/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        norm.EndsWith(".Generated.cs", StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    if (TryFindTypeQualifiedNameInFile(csFiles[i], safeClassToken, out string foundQualified)) {
                        return foundQualified;
                    }
                }
            }

            string rootCandidate = Path.GetFullPath($"{IsoFxStaticAuditor.DefaultDefinitionsDirectory}/{fxClassName}.cs");
            if (File.Exists(rootCandidate) &&
                TryFindTypeQualifiedNameInFile(rootCandidate, safeClassToken, out string rootQualified)) {
                return rootQualified;
            }

            TypeCache.TypeCollection compiledTypes = TypeCache.GetTypesDerivedFrom<IFxDefinition>();
            for (int i = 0; i < compiledTypes.Count; i++) {
                Type t = compiledTypes[i];
                if (t == null || t.IsAbstract || t.IsInterface) {
                    continue;
                }

                if (string.Equals(t.Name, safeClassToken, StringComparison.Ordinal) &&
                    !string.IsNullOrEmpty(t.FullName)) {
                    return "global::" + t.FullName.Replace('+', '.');
                }
            }

            return $"global::FxStudio.Definitions.{safeClassToken}";
        }

        public static string BuildGeneratedSource(
            string fxClassName,
            IReadOnlyList<(string RelPath, FxSvgDocumentData Doc)> docs) {
            return BuildGeneratedSource(fxClassName, docs, ownerQualifiedTypeName: null);
        }

        public static string BuildGeneratedSource(
            string fxClassName,
            IReadOnlyList<(string RelPath, FxSvgDocumentData Doc)> docs,
            string ownerQualifiedTypeName) {
            string safeClassToken = SanitizeIdentifier(fxClassName);
            string resolvedOwnerType = string.IsNullOrWhiteSpace(ownerQualifiedTypeName)
                ? ResolveOwnerQualifiedTypeName(fxClassName)
                : ownerQualifiedTypeName;

            var sb = new StringBuilder(4096);
            sb.AppendLine("// Auto-generated Zero-IO SVG vector bundle. Do not edit manually.");
            sb.AppendLine("using FxStudio.Shapes;");
            sb.AppendLine("using UnityEngine;");
            sb.AppendLine("using UnityEngine.Scripting;");
            sb.AppendLine();
            sb.AppendLine("namespace FxStudio.Definitions.Generated {");
            sb.AppendLine("    [Preserve]");
            sb.AppendLine($"    [FxEmbeddedAssetBundle(typeof({resolvedOwnerType}))]");
            sb.AppendLine($"    internal static class {safeClassToken}_GeneratedAssets {{");
            sb.AppendLine("        [Preserve]");
            sb.AppendLine("        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]");
            sb.AppendLine("        private static void RegisterOnLoad() {");
            sb.AppendLine("            Register();");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        [Preserve]");
            sb.AppendLine("        public static void Register() {");

            for (int d = 0; d < docs.Count; d++) {
                (string relPath, FxSvgDocumentData doc) = docs[d];
                sb.AppendLine("            FxEmbeddedSvgRegistry.Register(");
                sb.AppendLine($"                \"{EscapeString(fxClassName)}\",");
                sb.AppendLine($"                \"{EscapeString(relPath)}\",");
                sb.AppendLine("                new FxSvgDocumentData(");
                sb.AppendLine($"                    {FormatFloat(doc.ViewBoxWidth)},");
                sb.AppendLine($"                    {FormatFloat(doc.ViewBoxHeight)},");
                sb.AppendLine("                    new FxSvgLayerData[] {");

                for (int l = 0; l < doc.Layers.Length; l++) {
                    FxSvgLayerData layer = doc.Layers[l];
                    string layerSuffix = l == doc.Layers.Length - 1 ? string.Empty : ",";
                    sb.AppendLine("                        new FxSvgLayerData(");
                    sb.AppendLine($"                            {FormatVector2Array(layer.Points)},");
                    sb.AppendLine($"                            {FormatIntArray(layer.SubpathPointCounts)},");
                    sb.AppendLine($"                            hasFill: {(layer.HasFill ? "true" : "false")},");
                    sb.AppendLine($"                            hasStroke: {(layer.HasStroke ? "true" : "false")},");
                    sb.AppendLine($"                            strokeWidth: {FormatFloat(layer.StrokeWidth)},");
                    sb.AppendLine($"                            isAccent: {(layer.IsAccent ? "true" : "false")},");
                    sb.AppendLine($"                            accentOnly: {(layer.AccentOnly ? "true" : "false")},");
                    sb.AppendLine($"                            accentStrength: {FormatFloat(layer.AccentStrength)}){layerSuffix}");
                }

                sb.AppendLine("                    }));");
            }

            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static bool TryFindTypeQualifiedNameInFile(
            string csFilePath,
            string targetTypeName,
            out string qualifiedGlobalType) {
            qualifiedGlobalType = string.Empty;
            string source = File.ReadAllText(csFilePath);
            if (string.IsNullOrEmpty(source)) {
                return false;
            }

            List<CsToken> tokens = CSharpSyntaxScanner.Tokenize(source);
            int count = tokens.Count - 1;
            int braceDepth = 0;
            string fileScopedNamespace = string.Empty;
            var namespaceStack = new List<(int Depth, string Segment)>(4);
            var typeStack = new List<(int Depth, string Name)>(4);

            for (int i = 0; i < count; i++) {
                CsToken tok = tokens[i];
                if (tok.Kind == CsTokenKind.Symbol) {
                    if (tok.Text == "{") {
                        braceDepth++;
                    } else if (tok.Text == "}") {
                        braceDepth = Math.Max(0, braceDepth - 1);
                        while (namespaceStack.Count > 0 && namespaceStack[namespaceStack.Count - 1].Depth >= braceDepth) {
                            namespaceStack.RemoveAt(namespaceStack.Count - 1);
                        }

                        while (typeStack.Count > 0 && typeStack[typeStack.Count - 1].Depth >= braceDepth) {
                            typeStack.RemoveAt(typeStack.Count - 1);
                        }
                    }

                    continue;
                }

                if (tok.Kind == CsTokenKind.Keyword && tok.Text == "namespace") {
                    int scan = i + 1;
                    if (TryReadDottedIdentifier(tokens, ref scan, count, out string nsName) && scan < count) {
                        if (tokens[scan].Text == ";") {
                            fileScopedNamespace = nsName;
                            i = scan;
                            continue;
                        }

                        if (tokens[scan].Text == "{") {
                            namespaceStack.Add((braceDepth, nsName));
                            braceDepth++;
                            i = scan;
                            continue;
                        }
                    }
                }

                if (tok.Kind == CsTokenKind.Keyword &&
                    (tok.Text == "class" || tok.Text == "struct" || tok.Text == "record")) {
                    if (i > 0 && tokens[i - 1].Text == ":") {
                        continue;
                    }

                    int next = i + 1;
                    if (tok.Text == "record" && next < count &&
                        (tokens[next].Text == "class" || tokens[next].Text == "struct")) {
                        next++;
                    }

                    if (next < count && tokens[next].Kind == CsTokenKind.Identifier) {
                        string typeName = tokens[next].Text;
                        if (string.Equals(typeName, targetTypeName, StringComparison.Ordinal)) {
                            qualifiedGlobalType = FormatGlobalQualifiedName(
                                fileScopedNamespace,
                                namespaceStack,
                                typeStack,
                                typeName);
                            return true;
                        }

                        int scan = next + 1;
                        int parenDepth = 0;
                        while (scan < count) {
                            string t = tokens[scan].Text;
                            if (t == "(") {
                                parenDepth++;
                            } else if (t == ")") {
                                parenDepth = Math.Max(0, parenDepth - 1);
                            } else if (parenDepth == 0 && (t == "{" || t == ";")) {
                                break;
                            }

                            scan++;
                        }

                        if (scan < count && tokens[scan].Text == "{") {
                            typeStack.Add((braceDepth, typeName));
                            braceDepth++;
                            i = scan;
                        }
                    }
                }
            }

            return false;
        }

        private static bool TryReadDottedIdentifier(
            List<CsToken> tokens,
            ref int index,
            int count,
            out string result) {
            var sb = new StringBuilder(32);
            int start = index;
            while (index < count) {
                if (tokens[index].Kind != CsTokenKind.Identifier) {
                    index = start;
                    result = string.Empty;
                    return false;
                }

                sb.Append(tokens[index].Text);
                index++;
                if (index < count && tokens[index].Text == ".") {
                    sb.Append('.');
                    index++;
                    continue;
                }

                break;
            }

            result = sb.ToString();
            return result.Length > 0;
        }

        private static string FormatGlobalQualifiedName(
            string fileScopedNamespace,
            List<(int Depth, string Segment)> namespaceStack,
            List<(int Depth, string Name)> typeStack,
            string typeName) {
            var parts = new List<string>(8);
            if (!string.IsNullOrEmpty(fileScopedNamespace)) {
                parts.Add(fileScopedNamespace);
            }

            for (int i = 0; i < namespaceStack.Count; i++) {
                if (!string.IsNullOrEmpty(namespaceStack[i].Segment)) {
                    parts.Add(namespaceStack[i].Segment);
                }
            }

            for (int i = 0; i < typeStack.Count; i++) {
                if (!string.IsNullOrEmpty(typeStack[i].Name)) {
                    parts.Add(typeStack[i].Name);
                }
            }

            parts.Add(typeName);
            return "global::" + string.Join(".", parts);
        }

        private static string FormatVector2Array(Vector2[] points) {
            if (points == null || points.Length == 0) {
                return "System.Array.Empty<Vector2>()";
            }

            var sb = new StringBuilder(points.Length * 28);
            sb.Append("new Vector2[] { ");
            for (int i = 0; i < points.Length; i++) {
                if (i > 0) {
                    sb.Append(", ");
                }

                sb.Append("new Vector2(")
                  .Append(FormatFloat(points[i].x))
                  .Append(", ")
                  .Append(FormatFloat(points[i].y))
                  .Append(')');
            }

            sb.Append(" }");
            return sb.ToString();
        }

        private static string FormatIntArray(int[] counts) {
            if (counts == null || counts.Length == 0) {
                return "System.Array.Empty<int>()";
            }

            var sb = new StringBuilder(counts.Length * 6);
            sb.Append("new int[] { ");
            for (int i = 0; i < counts.Length; i++) {
                if (i > 0) {
                    sb.Append(", ");
                }

                sb.Append(counts[i].ToString(CultureInfo.InvariantCulture));
            }

            sb.Append(" }");
            return sb.ToString();
        }

        private static string FormatFloat(float v) {
            float norm = v == 0f ? 0f : v;
            string s = norm.ToString("R", CultureInfo.InvariantCulture);
            if (s.IndexOf('.') < 0 && s.IndexOf('e') < 0 && s.IndexOf('E') < 0) {
                s += ".0";
            }

            return s + "f";
        }

        private static string EscapeString(string s) {
            return (s ?? string.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");
        }

        private static string SanitizeIdentifier(string raw) {
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++) {
                char c = raw[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            }

            return sb.ToString();
        }

        private static bool WriteTextIfChanged(string fullPath, string newContent) {
            string normalizedNew = (newContent ?? string.Empty).Replace("\r\n", "\n");
            if (File.Exists(fullPath)) {
                string existing = File.ReadAllText(fullPath).Replace("\r\n", "\n");
                if (string.Equals(existing, normalizedNew, StringComparison.Ordinal)) {
                    return false;
                }
            }

            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir)) {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(fullPath, normalizedNew, Utf8NoBom);
            return true;
        }

        private static string MakeRelativePath(string rootDirFull, string targetFull) {
            string rootNorm = rootDirFull.Replace('\\', '/').TrimEnd('/') + "/";
            string targetNorm = targetFull.Replace('\\', '/');
            if (targetNorm.StartsWith(rootNorm, StringComparison.OrdinalIgnoreCase)) {
                return targetNorm.Substring(rootNorm.Length);
            }

            return Path.GetFileName(targetNorm);
        }

        private static string ToAssetRelativePath(string fullPath) {
            string norm = fullPath.Replace('\\', '/');
            int idx = norm.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) {
                return norm.Substring(idx + 1);
            }

            return norm;
        }
    }
}
