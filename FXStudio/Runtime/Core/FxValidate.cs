using UnityEngine;

namespace FxStudio.Core {
    internal static class FxValidate {
        public static void NotNullOrWhiteSpace(
            string value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!string.IsNullOrWhiteSpace(value)) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' cannot be null or empty. Fix: pass a non-empty identifier.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Finite(
            float value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!float.IsNaN(value) && !float.IsInfinity(value)) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be finite (got {value}). Fix: guard divisions and pass a finite float.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Finite(
            Vector2 value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value.x) && !IsNonFinite(value.y)) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' components must be finite (got {value}). Fix: remove NaN/Infinity values from '{paramName}'.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Finite(
            Vector3 value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value.x) && !IsNonFinite(value.y) && !IsNonFinite(value.z)) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' components must be finite (got {value}). Fix: remove NaN/Infinity values from '{paramName}'.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Finite(
            Vector4 value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value.x) && !IsNonFinite(value.y) && !IsNonFinite(value.z) && !IsNonFinite(value.w)) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' components must be finite (got {value}). Fix: remove NaN/Infinity values from '{paramName}'.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Finite(
            Color value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value.r) && !IsNonFinite(value.g) && !IsNonFinite(value.b) && !IsNonFinite(value.a)) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Color '{paramName}' components must be finite (got {value}). Fix: remove NaN/Infinity values from color channels.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Positive(
            float value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value) && value > 0f) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be finite and > 0 (got {value}). Fix: pass a strictly positive value.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Positive(
            int value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (value > 0) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be > 0 (got {value}). Fix: pass an integer >= 1.",
                trackName,
                trackKind,
                paramName);
        }

        public static void NonNegative(
            float value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value) && value >= 0f) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be finite and >= 0 (got {value}). Fix: pass zero or a positive value.",
                trackName,
                trackKind,
                paramName);
        }

        public static void NonNegative(
            int value,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (value >= 0) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be >= 0 (got {value}). Fix: pass zero or a positive integer.",
                trackName,
                trackKind,
                paramName);
        }

        public static void Range(
            float value,
            float min,
            float max,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(value) && value >= min && value <= max) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be in [{min}..{max}] (got {value}). Fix: pass a finite value within [{min}..{max}].",
                trackName,
                trackKind,
                paramName);
        }

        public static void Range(
            int value,
            int min,
            int max,
            string paramName,
            string trackName = null,
            string trackKind = null) {
            if (value >= min && value <= max) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Parameter '{paramName}' must be in [{min}..{max}] (got {value}). Fix: pass an integer within [{min}..{max}].",
                trackName,
                trackKind,
                paramName);
        }

        public static void OrderedMinMax(
            float min,
            float max,
            string minName,
            string maxName,
            string trackName = null,
            string trackKind = null) {
            if (!IsNonFinite(min) && !IsNonFinite(max) && min <= max) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}Range '{minName}..{maxName}' is invalid (got min={min}, max={max}). Fix: ensure both bounds are finite and {minName} <= {maxName}.",
                trackName,
                trackKind,
                $"{minName}/{maxName}");
        }

        public static void RequirePalette(
            FxBlueprint blueprint,
            string trackName,
            string trackKind,
            string callerName) {
            if (blueprint != null && blueprint.HasPalette) {
                return;
            }

            throw BuildException(
                $"{FormatPrefix(trackName, trackKind)}'{callerName}' requires an explicit palette on the FX definition. Fix: use .Color(Color, hdr) instead or define DefaultPalette.",
                trackName,
                trackKind,
                callerName);
        }

        private static bool IsNonFinite(float value) {
            return float.IsNaN(value) || float.IsInfinity(value);
        }

        private static string FormatPrefix(string trackName, string trackKind) {
            if (!string.IsNullOrEmpty(trackKind) && !string.IsNullOrEmpty(trackName)) {
                return $"[{trackKind} '{trackName}'] ";
            }

            if (!string.IsNullOrEmpty(trackKind)) {
                return $"[{trackKind}] ";
            }

            if (!string.IsNullOrEmpty(trackName)) {
                return $"['{trackName}'] ";
            }

            return string.Empty;
        }

        private static FxStudioBuildException BuildException(
            string message,
            string trackName,
            string trackKind,
            string buildStep) {
            return new FxStudioBuildException(message, trackName, trackKind, buildStep);
        }
    }
}
