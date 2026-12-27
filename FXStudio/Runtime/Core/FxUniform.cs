using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FxStudio.Core {
    public sealed class FxUniform {
        private static readonly Regex ValidNameRegex = new Regex(
            @"^[A-Za-z][A-Za-z0-9_]{0,31}$",
            RegexOptions.CultureInvariant);

        private static readonly HashSet<string> ReservedNames = new HashSet<string>(StringComparer.Ordinal) {
            "vec2",
            "vec3",
            "vec4",
            "mix",
            "fract",
            "mod",
            "inversesqrt",
            "Vert",
            "Frag",
            "EvaluateCustomFx",
            "EvaluateCustomFxVert",
            "FxVertInput",
            "FxFragInput"
        };

        public string Name { get; }

        private int _id;
        private bool _resolved;

        private FxUniform(string name) {
            ValidateName(name);
            Name = name;
        }

        public static FxUniform Of(string name) => new FxUniform(name);

        public int PropertyId {
            get {
                if (!_resolved) {
                    _id = Shader.PropertyToID(Name);
                    _resolved = true;
                }

                return _id;
            }
        }

        public static bool TryValidateName(string name, out string errorReason) {
            if (string.IsNullOrWhiteSpace(name)) {
                errorReason = "Uniform name cannot be null or empty.";
                return false;
            }

            if (name[0] == '_') {
                errorReason = $"Uniform name '{name}' cannot start with '_' (reserved for built-in template properties).";
                return false;
            }

            if (!ValidNameRegex.IsMatch(name)) {
                errorReason = $"Uniform name '{name}' must match ^[A-Za-z][A-Za-z0-9_]{{0,31}}$ (alphanumeric/underscore, max 32 chars, starting with a letter).";
                return false;
            }

            if (ReservedNames.Contains(name)) {
                errorReason = $"Uniform name '{name}' is a reserved template/GLSL identifier.";
                return false;
            }

            errorReason = string.Empty;
            return true;
        }

        public static void ValidateName(string name) {
            if (!TryValidateName(name, out string errorReason)) {
                throw new FxStudioBuildException(errorReason);
            }
        }
    }
}
