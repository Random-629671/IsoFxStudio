using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using UnityEditor;

namespace FxStudio.Editor.Mcp {
    public sealed class TrackSourceOrigin {
        public string TrackName { get; }
        public string DslMethod { get; }
        public string FilePath { get; }
        public int StartLine { get; }
        public int EndLine { get; }
        public string SummarySnippet { get; }

        public string SourceLocation => StartLine > 0 && !string.IsNullOrEmpty(FilePath)
            ? $"{FilePath}:{StartLine}"
            : (FilePath ?? string.Empty);

        public TrackSourceOrigin(
            string trackName,
            string dslMethod,
            string filePath,
            int startLine,
            int endLine,
            string summarySnippet) {
            TrackName = trackName ?? string.Empty;
            DslMethod = dslMethod ?? string.Empty;
            FilePath = filePath ?? string.Empty;
            StartLine = startLine;
            EndLine = endLine;
            SummarySnippet = summarySnippet ?? string.Empty;
        }
    }

    public sealed class TrackSourceMap {
        private readonly List<TrackSourceOrigin> _origins;

        public string FilePath { get; }
        public IReadOnlyList<TrackSourceOrigin> Origins => _origins;

        internal TrackSourceMap(string filePath, List<TrackSourceOrigin> origins) {
            FilePath = filePath ?? string.Empty;
            _origins = origins ?? new List<TrackSourceOrigin>(0);
        }

        public TrackSourceOrigin FindOrigin(string trackName, string preferredCategoryPrefix = null) {
            if (string.IsNullOrEmpty(trackName) || _origins.Count == 0) {
                return null;
            }

            if (!string.IsNullOrEmpty(preferredCategoryPrefix)) {
                for (int i = 0; i < _origins.Count; i++) {
                    TrackSourceOrigin origin = _origins[i];
                    if (string.Equals(origin.TrackName, trackName, StringComparison.Ordinal) &&
                        IsMethodCompatibleWithCategory(origin.DslMethod, preferredCategoryPrefix)) {
                        return origin;
                    }
                }
            }

            for (int i = 0; i < _origins.Count; i++) {
                if (string.Equals(_origins[i].TrackName, trackName, StringComparison.Ordinal)) {
                    return _origins[i];
                }
            }

            return null;
        }

        private static bool IsMethodCompatibleWithCategory(string dslMethod, string category) {
            return category switch {
                "Emitter" => dslMethod == "AddEmitter",
                "Decal" => dslMethod == "AddGroundDecal" || dslMethod == "AddGroundRing",
                "Slash" => dslMethod == "AddSlashArc" || dslMethod == "AddRingArc",
                "Trail" => dslMethod == "AddTrail",
                "RibbonTrail" => dslMethod == "AddRibbonTrail",
                "Beam" => dslMethod == "AddBeam",
                "Mesh3D" => dslMethod == "AddMesh3D",
                "MeshArray" => dslMethod == "AddMeshArray",
                "Shield" => dslMethod == "AddShieldSphere",
                "BoundMeshShell" => dslMethod == "AddBoundMeshShell",
                "GpuField" => dslMethod == "AddGpuField",
                "Light" => dslMethod == "AddPulseLight",
                "Motion" => dslMethod == "AddMotionRig",
                "ActCue" => dslMethod == "AddActCue",
                "Shape2D" => dslMethod == "DefineShape2D" || dslMethod == "DefineFlipbook2D" || dslMethod == "LoadSvgShape2D" || dslMethod == "DefineRamp2D",
                "CustomMesh3D" => dslMethod == "DefineMesh3D",
                _ => true
            };
        }
    }

    public static class FxTrackSourceLocator {
        private sealed class CachedSourceMap {
            public long LastWriteTicks;
            public TrackSourceMap Map;
        }

        private sealed class CachedMergedSourceMap {
            public string[] FullPaths;
            public long[] LastWriteTicks;
            public TrackSourceMap Map;
        }

        private static readonly HashSet<string> TrackDslMethods = new HashSet<string>(StringComparer.Ordinal) {
            "AddEmitter",
            "AddGroundDecal",
            "AddGroundRing",
            "AddSlashArc",
            "AddRingArc",
            "AddTrail",
            "AddRibbonTrail",
            "AddBeam",
            "AddMesh3D",
            "AddMeshArray",
            "AddShieldSphere",
            "AddBoundMeshShell",
            "AddGpuField",
            "AddPulseLight",
            "AddMotionRig",
            "AddActCue",
            "DefineShape2D",
            "DefineFlipbook2D",
            "DefineRamp2D",
            "LoadSvgShape2D",
            "DefineMesh3D"
        };

        private static readonly Dictionary<string, CachedSourceMap> Cache =
            new Dictionary<string, CachedSourceMap>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, CachedMergedSourceMap> MergedCache =
            new Dictionary<string, CachedMergedSourceMap>(StringComparer.OrdinalIgnoreCase);

        [InitializeOnLoadMethod]
        private static void RegisterSourceMapCacheCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= ClearCache;
            AssemblyReloadEvents.beforeAssemblyReload += ClearCache;
        }

        public static void ClearCache() {
            Cache.Clear();
            MergedCache.Clear();
        }

        public static TrackSourceMap LocateForDefinition(IFxDefinition definition) {
            if (definition == null) {
                return new TrackSourceMap(string.Empty, new List<TrackSourceOrigin>(0));
            }

            List<string> sourcePaths = FxAuditorRunner.FindAllSourceFilesForDefinition(definition, includeGeneratedFiles: false);
            if (sourcePaths.Count == 0) {
                return new TrackSourceMap(string.Empty, new List<TrackSourceOrigin>(0));
            }

            if (sourcePaths.Count == 1) {
                return LocateForFile(sourcePaths[0]);
            }

            return LocateForFiles(sourcePaths);
        }

        public static TrackSourceMap LocateForFiles(IReadOnlyList<string> filePaths) {
            if (filePaths == null || filePaths.Count == 0) {
                return new TrackSourceMap(string.Empty, new List<TrackSourceOrigin>(0));
            }

            var resolvedFullPaths = new List<string>(filePaths.Count);
            var keyBuilder = new StringBuilder(filePaths.Count * 64);
            for (int i = 0; i < filePaths.Count; i++) {
                string path = filePaths[i];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) {
                    continue;
                }

                string full = Path.GetFullPath(path);
                resolvedFullPaths.Add(full);
                if (keyBuilder.Length > 0) {
                    keyBuilder.Append('|');
                }

                keyBuilder.Append(full);
            }

            if (resolvedFullPaths.Count == 0) {
                return new TrackSourceMap(string.Empty, new List<TrackSourceOrigin>(0));
            }

            string cacheKey = keyBuilder.ToString();
            if (MergedCache.TryGetValue(cacheKey, out CachedMergedSourceMap cached) &&
                cached.FullPaths != null &&
                cached.LastWriteTicks != null &&
                cached.FullPaths.Length == resolvedFullPaths.Count) {
                bool unchanged = true;
                for (int i = 0; i < cached.FullPaths.Length; i++) {
                    if (!File.Exists(cached.FullPaths[i]) ||
                        File.GetLastWriteTimeUtc(cached.FullPaths[i]).Ticks != cached.LastWriteTicks[i]) {
                        unchanged = false;
                        break;
                    }
                }

                if (unchanged) {
                    return cached.Map;
                }
            }

            string primaryPath = string.Empty;
            var mergedOrigins = new List<TrackSourceOrigin>(24);
            var ticksSnapshot = new long[resolvedFullPaths.Count];
            for (int i = 0; i < resolvedFullPaths.Count; i++) {
                string full = resolvedFullPaths[i];
                ticksSnapshot[i] = File.GetLastWriteTimeUtc(full).Ticks;

                TrackSourceMap subMap = LocateForFile(full);
                if (string.IsNullOrEmpty(primaryPath)) {
                    primaryPath = subMap.FilePath;
                }

                for (int o = 0; o < subMap.Origins.Count; o++) {
                    mergedOrigins.Add(subMap.Origins[o]);
                }
            }

            var merged = new TrackSourceMap(primaryPath, mergedOrigins);
            MergedCache[cacheKey] = new CachedMergedSourceMap {
                FullPaths = resolvedFullPaths.ToArray(),
                LastWriteTicks = ticksSnapshot,
                Map = merged
            };
            return merged;
        }

        public static TrackSourceMap LocateForFile(string filePath) {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) {
                return new TrackSourceMap(string.Empty, new List<TrackSourceOrigin>(0));
            }

            string fullPath = Path.GetFullPath(filePath);
            long ticks = File.GetLastWriteTimeUtc(fullPath).Ticks;
            if (Cache.TryGetValue(fullPath, out CachedSourceMap cached) && cached.LastWriteTicks == ticks) {
                return cached.Map;
            }

            string source = File.ReadAllText(fullPath);
            string projectRelPath = NormalizeToProjectPath(fullPath);
            TrackSourceMap map = ScanSource(source, projectRelPath);
            Cache[fullPath] = new CachedSourceMap {
                LastWriteTicks = ticks,
                Map = map
            };
            return map;
        }

        public static TrackSourceMap ScanSource(string source, string normalizedFilePath) {
            var origins = new List<TrackSourceOrigin>(16);
            if (string.IsNullOrEmpty(source)) {
                return new TrackSourceMap(normalizedFilePath, origins);
            }

            List<CsToken> tokens = CSharpSyntaxScanner.Tokenize(source);
            string[] lines = SplitLines(source);
            var localStringConstants = CollectLocalStringConstants(tokens);

            int count = tokens.Count - 1;
            for (int i = 1; i < count - 1; i++) {
                CsToken prev = tokens[i - 1];
                CsToken methodTok = tokens[i];
                CsToken openParen = tokens[i + 1];

                if (prev.Text != "." ||
                    methodTok.Kind != CsTokenKind.Identifier ||
                    openParen.Text != "(" ||
                    !TrackDslMethods.Contains(methodTok.Text)) {
                    continue;
                }

                string trackName = ExtractFirstStringArg(tokens, i + 1, localStringConstants);
                int startLine = methodTok.Line;
                int endLine = FindStatementEndLine(tokens, i + 1);
                string snippet = BuildSummarySnippet(lines, startLine, endLine);

                origins.Add(new TrackSourceOrigin(
                    trackName,
                    methodTok.Text,
                    normalizedFilePath,
                    startLine,
                    endLine,
                    snippet));
            }

            return new TrackSourceMap(normalizedFilePath, origins);
        }

        private static Dictionary<string, string> CollectLocalStringConstants(List<CsToken> tokens) {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            int count = tokens.Count - 1;
            for (int i = 0; i < count - 3; i++) {
                CsToken t0 = tokens[i];
                bool isStringDecl =
                    (t0.Kind == CsTokenKind.Keyword && t0.Text == "string") ||
                    (t0.Kind == CsTokenKind.Keyword && t0.Text == "var");
                if (!isStringDecl) {
                    continue;
                }

                CsToken nameTok = tokens[i + 1];
                CsToken eqTok = tokens[i + 2];
                CsToken valTok = tokens[i + 3];
                if (nameTok.Kind == CsTokenKind.Identifier &&
                    eqTok.Text == "=" &&
                    valTok.Kind == CsTokenKind.StringLiteral &&
                    !string.IsNullOrEmpty(valTok.StringValue)) {
                    map[nameTok.Text] = valTok.StringValue;
                }
            }

            return map;
        }

        private static string ExtractFirstStringArg(
            List<CsToken> tokens,
            int openParenIdx,
            Dictionary<string, string> localStrings) {
            int count = tokens.Count - 1;
            int idx = openParenIdx + 1;
            if (idx >= count || tokens[idx].Text == ")") {
                return string.Empty;
            }

            if (idx + 1 < count &&
                tokens[idx].Kind == CsTokenKind.Identifier &&
                tokens[idx + 1].Text == ":") {
                idx += 2;
            }

            if (idx >= count) {
                return string.Empty;
            }

            CsToken argTok = tokens[idx];
            if (argTok.Kind == CsTokenKind.StringLiteral) {
                if (!string.IsNullOrEmpty(argTok.StringValue)) {
                    return argTok.StringValue;
                }

                return argTok.RawText ?? string.Empty;
            }

            if (argTok.Kind == CsTokenKind.Identifier &&
                (idx + 1 >= count || tokens[idx + 1].Text == "," || tokens[idx + 1].Text == ")") &&
                localStrings.TryGetValue(argTok.Text, out string resolved)) {
                return resolved;
            }

            return string.Empty;
        }

        private static int FindStatementEndLine(List<CsToken> tokens, int openParenIdx) {
            int count = tokens.Count - 1;
            int parenDepth = 0;
            int braceDepth = 0;
            int bracketDepth = 0;
            int lastCallCloseLine = tokens[openParenIdx].Line;

            for (int i = openParenIdx; i < count; i++) {
                string t = tokens[i].Text;
                if (t == "(") {
                    parenDepth++;
                } else if (t == ")") {
                    parenDepth = Math.Max(0, parenDepth - 1);
                    if (parenDepth == 0 && braceDepth == 0 && bracketDepth == 0) {
                        lastCallCloseLine = tokens[i].Line;
                        if (i + 1 < count && tokens[i + 1].Text != "." && tokens[i + 1].Text != ";") {
                            return lastCallCloseLine;
                        }
                    }
                } else if (t == "{") {
                    braceDepth++;
                } else if (t == "}") {
                    if (braceDepth == 0 && parenDepth == 0) {
                        return lastCallCloseLine;
                    }

                    braceDepth = Math.Max(0, braceDepth - 1);
                } else if (t == "[") {
                    bracketDepth++;
                } else if (t == "]") {
                    bracketDepth = Math.Max(0, bracketDepth - 1);
                } else if (t == ";" && parenDepth == 0 && braceDepth == 0 && bracketDepth == 0) {
                    return tokens[i].Line;
                }
            }

            return lastCallCloseLine;
        }

        private static string BuildSummarySnippet(string[] lines, int startLine, int endLine) {
            if (lines == null || lines.Length == 0 || startLine <= 0) {
                return string.Empty;
            }

            int sIdx = Math.Clamp(startLine - 1, 0, lines.Length - 1);
            int eIdx = Math.Clamp(Math.Min(endLine - 1, sIdx + 3), sIdx, lines.Length - 1);

            var sb = new StringBuilder(160);
            for (int l = sIdx; l <= eIdx; l++) {
                string trimmed = lines[l].Trim();
                if (trimmed.Length == 0) {
                    continue;
                }

                if (sb.Length > 0) {
                    sb.Append(' ');
                }

                sb.Append(trimmed);
                if (sb.Length >= 136) {
                    break;
                }
            }

            string result = sb.ToString();
            if (result.Length > 140) {
                return result.Substring(0, 137) + "...";
            }

            return result;
        }

        private static string[] SplitLines(string source) {
            return source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        }

        private static string NormalizeToProjectPath(string fullPath) {
            if (string.IsNullOrEmpty(fullPath)) {
                return string.Empty;
            }

            string normalized = fullPath.Replace('\\', '/');
            if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) {
                return normalized;
            }

            try {
                string dataPath = Path.GetFullPath(UnityEngine.Application.dataPath).TrimEnd('/', '\\');
                string canonical = Path.GetFullPath(fullPath);
                if (canonical.StartsWith(dataPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, dataPath, StringComparison.OrdinalIgnoreCase)) {
                    return ("Assets" + canonical.Substring(dataPath.Length)).Replace('\\', '/');
                }
            } catch (Exception) {
                // Fall back to slash-normalized path for synthetic non-filesystem strings.
            }

            return normalized;
        }
    }
}
