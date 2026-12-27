using System;
using System.Collections.Generic;
using System.Reflection;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class FxEmbeddedAssetBundleAttribute : Attribute {
        public Type DefinitionType { get; }

        public FxEmbeddedAssetBundleAttribute(Type definitionType) {
            DefinitionType = definitionType;
        }
    }

    public static class FxEmbeddedSvgRegistry {
        public delegate bool EditorSvgFallbackDelegate(
            string ownerDefinitionTypeName,
            string svgRelativePath,
            out FxSvgDocumentData document);

        private readonly struct SvgKey : IEquatable<SvgKey> {
            public readonly string OwnerTypeName;
            public readonly string RelativePath;

            public SvgKey(string ownerTypeName, string relativePath) {
                OwnerTypeName = ownerTypeName ?? string.Empty;
                RelativePath = NormalizeRelativePath(relativePath);
            }

            public bool Equals(SvgKey other) {
                return string.Equals(OwnerTypeName, other.OwnerTypeName, StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(RelativePath, other.RelativePath, StringComparison.OrdinalIgnoreCase);
            }

            public override bool Equals(object obj) {
                return obj is SvgKey other && Equals(other);
            }

            public override int GetHashCode() {
                unchecked {
                    int h1 = StringComparer.OrdinalIgnoreCase.GetHashCode(OwnerTypeName);
                    int h2 = StringComparer.OrdinalIgnoreCase.GetHashCode(RelativePath);
                    return (h1 * 397) ^ h2;
                }
            }
        }

        private static readonly Dictionary<SvgKey, FxSvgDocumentData> DocumentsByKey =
            new Dictionary<SvgKey, FxSvgDocumentData>(32);

        private static readonly HashSet<Assembly> ScannedAssemblies = new HashSet<Assembly>();
        private static EditorSvgFallbackDelegate s_editorFallbackLoader;

        public static int RegisteredCount => DocumentsByKey.Count;

        public static void SetEditorFallbackLoader(EditorSvgFallbackDelegate loader) {
            s_editorFallbackLoader = loader;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnSubsystemRegistration() {
            DocumentsByKey.Clear();
            ScannedAssemblies.Clear();
        }

        public static void Register(string ownerDefinitionTypeName, string relativePath, FxSvgDocumentData document) {
            if (string.IsNullOrWhiteSpace(ownerDefinitionTypeName)) {
                throw new FxStudioBuildException("ownerDefinitionTypeName cannot be null or empty.");
            }

            if (string.IsNullOrWhiteSpace(relativePath)) {
                throw new FxStudioBuildException("relativePath cannot be null or empty.");
            }

            if (document == null) {
                throw new FxStudioBuildException($"Cannot register null FxSvgDocumentData for '{ownerDefinitionTypeName}/{relativePath}'.");
            }

            var key = new SvgKey(ownerDefinitionTypeName.Trim(), relativePath);
            DocumentsByKey[key] = document;
        }

        public static void EnsureRegisteredForAssembly(Assembly assembly) {
            if (assembly == null || !ScannedAssemblies.Add(assembly)) {
                return;
            }

            Type[] types;
            try {
                types = assembly.GetTypes();
            } catch (ReflectionTypeLoadException ex) {
                types = ex.Types;
            }

            if (types == null) {
                return;
            }

            for (int i = 0; i < types.Length; i++) {
                Type type = types[i];
                if (type == null || !type.IsDefined(typeof(FxEmbeddedAssetBundleAttribute), inherit: false)) {
                    continue;
                }

                MethodInfo regMethod = type.GetMethod("Register", BindingFlags.Public | BindingFlags.Static);
                if (regMethod != null && regMethod.GetParameters().Length == 0) {
                    regMethod.Invoke(null, null);
                }
            }
        }

        public static bool TryGet(
            string ownerDefinitionTypeName,
            string svgRelativePath,
            out FxSvgDocumentData document) {
            document = null;
            if (string.IsNullOrWhiteSpace(svgRelativePath)) {
                return false;
            }

            EnsureAllLoadedDefinitionAssembliesScanned();

            string normalized = NormalizeRelativePath(svgRelativePath);
            string owner = ResolveOwnerFromArgs(ownerDefinitionTypeName, ref normalized);

            if (!string.IsNullOrEmpty(owner) && TryGetExactOrStem(owner, normalized, out document)) {
                return true;
            }

            if (s_editorFallbackLoader != null &&
                s_editorFallbackLoader(owner, normalized, out document) &&
                document != null) {
                if (!string.IsNullOrEmpty(owner)) {
                    Register(owner, normalized, document);
                }

                return true;
            }

            return false;
        }

        public static FxSvgDocumentData ResolveOrThrow(string ownerDefinitionTypeName, string svgRelativePath) {
            if (TryGet(ownerDefinitionTypeName, svgRelativePath, out FxSvgDocumentData doc)) {
                return doc;
            }

            string ownerDisplay = string.IsNullOrWhiteSpace(ownerDefinitionTypeName) ? "<unknown>" : ownerDefinitionTypeName;
            throw new FxStudioBuildException(
                $"Embedded SVG '{svgRelativePath}' for FX '{ownerDisplay}' could not be resolved. " +
                $"Ensure the file exists inside Assets/External/FxStudio/Definitions/{ownerDisplay}/ and its generated C# bundle is compiled.");
        }

        private static bool TryGetExactOrStem(string owner, string normalizedPath, out FxSvgDocumentData document) {
            if (DocumentsByKey.TryGetValue(new SvgKey(owner, normalizedPath), out document) && document != null) {
                return true;
            }

            if (!normalizedPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) &&
                DocumentsByKey.TryGetValue(new SvgKey(owner, normalizedPath + ".svg"), out document) &&
                document != null) {
                return true;
            }

            string fileNameMatch = null;
            FxSvgDocumentData foundDoc = null;
            int matchCount = 0;

            foreach (KeyValuePair<SvgKey, FxSvgDocumentData> kv in DocumentsByKey) {
                if (!string.Equals(kv.Key.OwnerTypeName, owner, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                string stored = kv.Key.RelativePath;
                int slash = stored.LastIndexOf('/');
                string storedFile = slash >= 0 ? stored.Substring(slash + 1) : stored;
                string storedStem = storedFile.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
                    ? storedFile.Substring(0, storedFile.Length - 4)
                    : storedFile;

                if (string.Equals(storedFile, normalizedPath, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(storedStem, normalizedPath, StringComparison.OrdinalIgnoreCase)) {
                    fileNameMatch = stored;
                    foundDoc = kv.Value;
                    matchCount++;
                }
            }

            if (matchCount == 1 && !string.IsNullOrEmpty(fileNameMatch) && foundDoc != null) {
                document = foundDoc;
                return true;
            }

            document = null;
            return false;
        }

        private static void EnsureAllLoadedDefinitionAssembliesScanned() {
            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loaded.Length; i++) {
                Assembly asm = loaded[i];
                if (asm == null || ScannedAssemblies.Contains(asm)) {
                    continue;
                }

                string name = asm.GetName().Name;
                if (string.Equals(name, "FxStudio.Definitions", StringComparison.Ordinal) ||
                    name.StartsWith("FxStudio.Tests", StringComparison.Ordinal)) {
                    EnsureRegisteredForAssembly(asm);
                }
            }
        }

        private static string ResolveOwnerFromArgs(string ownerDefinitionTypeName, ref string normalizedPath) {
            if (!string.IsNullOrWhiteSpace(ownerDefinitionTypeName)) {
                return ownerDefinitionTypeName.Trim();
            }

            int slash = normalizedPath.IndexOf('/');
            if (slash > 0 && slash + 1 < normalizedPath.Length) {
                string extractedOwner = normalizedPath.Substring(0, slash);
                normalizedPath = normalizedPath.Substring(slash + 1);
                return extractedOwner;
            }

            return string.Empty;
        }

        private static string NormalizeRelativePath(string path) {
            return (path ?? string.Empty).Trim().Replace('\\', '/').TrimStart('/');
        }
    }
}
