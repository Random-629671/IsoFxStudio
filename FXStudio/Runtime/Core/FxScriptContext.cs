using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("FxStudio.Editor")]

namespace FxStudio.Core {
    public sealed class FxScriptContext {
        public const int MaxUniformWrites = 64;

        internal const byte KindFloat = 0;
        internal const byte KindVector = 1;
        internal const byte KindColor = 2;
        internal const byte KindInt = 3;

        internal readonly string[] TrackNames = new string[MaxUniformWrites];
        internal readonly string[] PropNames = new string[MaxUniformWrites];
        internal readonly int[] PropIds = new int[MaxUniformWrites];
        internal readonly Vector4[] Values = new Vector4[MaxUniformWrites];
        internal readonly int[] IntValues = new int[MaxUniformWrites];
        internal readonly byte[] Kinds = new byte[MaxUniformWrites];

        internal int Count { get; private set; }
        internal float BloomBoost { get; private set; }
        internal float BloomThresholdDrop { get; private set; }

        public float ElapsedSeconds { get; internal set; }
        public float NormalizedTime { get; internal set; }
        public float Duration { get; internal set; }
        public float Scale { get; internal set; }
        public bool HasPalette { get; internal set; }
        public FxPalette Palette { get; internal set; }
        public Vector4 Channels { get; internal set; }
        public float Charge => Channels.x;

        internal void ResetFrame() {
            if (Count > 0) {
                Array.Clear(TrackNames, 0, Count);
                Array.Clear(PropNames, 0, Count);
                Array.Clear(IntValues, 0, Count);
                Count = 0;
            }

            BloomBoost = 0f;
            BloomThresholdDrop = 0f;
        }

        public void SetGlobal(FxUniform u, float v) {
            if (float.IsNaN(v) || float.IsInfinity(v)) {
                throw new FxStudioBuildException($"SetGlobal float value for '{u?.Name}' must be finite.");
            }

            WriteEntry(null, u, KindFloat, new Vector4(v, 0f, 0f, 0f), 0);
        }

        public void SetGlobal(FxUniform u, int v) {
            WriteEntry(null, u, KindInt, new Vector4(v, 0f, 0f, 0f), v);
        }

        public void SetGlobal(FxUniform u, Vector2 v) {
            ValidateFiniteVector2(v, u?.Name);
            WriteEntry(null, u, KindVector, new Vector4(v.x, v.y, 0f, 0f), 0);
        }

        public void SetGlobal(FxUniform u, Vector3 v) {
            ValidateFiniteVector3(v, u?.Name);
            WriteEntry(null, u, KindVector, new Vector4(v.x, v.y, v.z, 0f), 0);
        }

        public void SetGlobal(FxUniform u, Vector4 v) {
            ValidateFiniteVector(v, u?.Name);
            WriteEntry(null, u, KindVector, v, 0);
        }

        public void SetGlobalColor(FxUniform u, Color c) {
            ValidateFiniteColor(c, u?.Name);
            WriteEntry(null, u, KindColor, new Vector4(c.r, c.g, c.b, c.a), 0);
        }

        public void SetTrack(string trackName, FxUniform u, float v) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrack trackName cannot be null or empty.");
            }

            if (float.IsNaN(v) || float.IsInfinity(v)) {
                throw new FxStudioBuildException($"SetTrack float value for '{trackName}.{u?.Name}' must be finite.");
            }

            WriteEntry(trackName, u, KindFloat, new Vector4(v, 0f, 0f, 0f), 0);
        }

        public void SetTrack(string trackName, FxUniform u, int v) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrack trackName cannot be null or empty.");
            }

            WriteEntry(trackName, u, KindInt, new Vector4(v, 0f, 0f, 0f), v);
        }

        public void SetTrack(string trackName, FxUniform u, Vector2 v) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrack trackName cannot be null or empty.");
            }

            ValidateFiniteVector2(v, u?.Name);
            WriteEntry(trackName, u, KindVector, new Vector4(v.x, v.y, 0f, 0f), 0);
        }

        public void SetTrack(string trackName, FxUniform u, Vector3 v) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrack trackName cannot be null or empty.");
            }

            ValidateFiniteVector3(v, u?.Name);
            WriteEntry(trackName, u, KindVector, new Vector4(v.x, v.y, v.z, 0f), 0);
        }

        public void SetTrack(string trackName, FxUniform u, Vector4 v) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrack trackName cannot be null or empty.");
            }

            ValidateFiniteVector(v, u?.Name);
            WriteEntry(trackName, u, KindVector, v, 0);
        }

        public void SetTrackColor(string trackName, FxUniform u, Color c) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackColor trackName cannot be null or empty.");
            }

            ValidateFiniteColor(c, u?.Name);
            WriteEntry(trackName, u, KindColor, new Vector4(c.r, c.g, c.b, c.a), 0);
        }

        public void AddBloom(float intensityBoost, float thresholdDrop = 0f) {
            if (float.IsNaN(intensityBoost) || float.IsInfinity(intensityBoost) ||
                float.IsNaN(thresholdDrop) || float.IsInfinity(thresholdDrop)) {
                throw new FxStudioBuildException("AddBloom parameters must be finite.");
            }

            BloomBoost += Mathf.Max(0f, intensityBoost);
            if (thresholdDrop > 0f) {
                BloomThresholdDrop = Mathf.Max(BloomThresholdDrop, Mathf.Clamp(thresholdDrop, 0f, 0.75f));
            }
        }

        private void WriteEntry(string trackName, FxUniform u, byte kind, Vector4 value, int intValue) {
            if (u == null) {
                throw new FxStudioBuildException("FxUniform cannot be null.");
            }

            int propId = u.PropertyId;
            for (int i = 0; i < Count; i++) {
                if (PropIds[i] == propId && string.Equals(TrackNames[i], trackName, StringComparison.Ordinal)) {
                    PropNames[i] = u.Name;
                    Values[i] = value;
                    IntValues[i] = intValue;
                    Kinds[i] = kind;
                    return;
                }
            }

            if (Count >= MaxUniformWrites) {
                throw new FxStudioBuildException(
                    $"FxScriptContext supports at most {MaxUniformWrites} uniform writes per frame.");
            }

            TrackNames[Count] = trackName;
            PropNames[Count] = u.Name;
            PropIds[Count] = propId;
            Values[Count] = value;
            IntValues[Count] = intValue;
            Kinds[Count] = kind;
            Count++;
        }

        private static void ValidateFiniteVector2(Vector2 v, string name) {
            if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                float.IsNaN(v.y) || float.IsInfinity(v.y)) {
                throw new FxStudioBuildException($"Vector2 value for uniform '{name}' must be finite.");
            }
        }

        private static void ValidateFiniteVector3(Vector3 v, string name) {
            if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                float.IsNaN(v.z) || float.IsInfinity(v.z)) {
                throw new FxStudioBuildException($"Vector3 value for uniform '{name}' must be finite.");
            }
        }

        private static void ValidateFiniteVector(Vector4 v, string name) {
            if (float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                float.IsNaN(v.z) || float.IsInfinity(v.z) ||
                float.IsNaN(v.w) || float.IsInfinity(v.w)) {
                throw new FxStudioBuildException($"Vector4 value for uniform '{name}' must be finite.");
            }
        }

        private static void ValidateFiniteColor(Color c, string name) {
            if (float.IsNaN(c.r) || float.IsInfinity(c.r) ||
                float.IsNaN(c.g) || float.IsInfinity(c.g) ||
                float.IsNaN(c.b) || float.IsInfinity(c.b) ||
                float.IsNaN(c.a) || float.IsInfinity(c.a)) {
                throw new FxStudioBuildException($"Color value for uniform '{name}' must be finite.");
            }
        }
    }
}
