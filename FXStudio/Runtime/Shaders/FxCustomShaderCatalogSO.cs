using System;
using System.Collections.Generic;
using UnityEngine;

namespace FxStudio.Shaders {
    [Serializable]
    public struct FxCustomShaderEntry {
        public string CustomShaderId;
        public string OwnerTypeName;
        public string SnippetName;
        public string ShaderName;
        public Shader ShaderAsset;
        public bool CompileFailed;
        public string LastCompileError;
    }

    public sealed class FxCustomShaderCatalogSO : ScriptableObject {
        [SerializeField] private List<FxCustomShaderEntry> _entries = new List<FxCustomShaderEntry>();

        public IReadOnlyList<FxCustomShaderEntry> Entries => _entries;

        public bool SetEntriesIfChanged(IReadOnlyList<FxCustomShaderEntry> entries) {
            int nextCount = entries != null ? entries.Count : 0;
            bool changed = _entries.Count != nextCount;

            if (!changed) {
                for (int i = 0; i < nextCount; i++) {
                    FxCustomShaderEntry a = _entries[i];
                    FxCustomShaderEntry b = entries[i];
                    if (!string.Equals(a.CustomShaderId, b.CustomShaderId, StringComparison.Ordinal) ||
                        !string.Equals(a.OwnerTypeName, b.OwnerTypeName, StringComparison.Ordinal) ||
                        !string.Equals(a.SnippetName, b.SnippetName, StringComparison.Ordinal) ||
                        !string.Equals(a.ShaderName, b.ShaderName, StringComparison.Ordinal) ||
                        a.ShaderAsset != b.ShaderAsset ||
                        a.CompileFailed != b.CompileFailed ||
                        !string.Equals(a.LastCompileError ?? string.Empty, b.LastCompileError ?? string.Empty, StringComparison.Ordinal)) {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed) {
                return false;
            }

            _entries.Clear();
            if (entries != null) {
                for (int i = 0; i < entries.Count; i++) {
                    _entries.Add(entries[i]);
                }
            }

            return true;
        }
    }
}
