using UnityEngine;

namespace FxStudio.Core {
    public sealed class FxRng {
        private const uint DefaultFallbackSeed = 0x9E3779B9u;
        private uint _state;

        public uint InitialSeed { get; }
        public uint CurrentState => _state;

        public FxRng(uint seed) {
            InitialSeed = seed == 0u ? DefaultFallbackSeed : seed;
            _state = InitialSeed;
        }

        public void Reset() {
            _state = InitialSeed;
        }

        public uint NextUInt() {
            return NextUInt(ref _state);
        }

        public float NextFloat() {
            return NextFloat(ref _state);
        }

        public float Range(float minInclusive, float maxInclusive) {
            return Range(ref _state, minInclusive, maxInclusive);
        }

        public int RangeInt(int minInclusive, int maxExclusive) {
            return RangeInt(ref _state, minInclusive, maxExclusive);
        }

        public bool Chance(float probability) {
            if (probability <= 0f) {
                return false;
            }

            if (probability >= 1f) {
                return true;
            }

            return NextFloat() < probability;
        }

        public Vector2 OnUnitCircle() {
            float angle = NextFloat() * (Mathf.PI * 2f);
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        public Vector2 InsideUnitCircle() {
            float angle = NextFloat() * (Mathf.PI * 2f);
            float radius = Mathf.Sqrt(NextFloat());
            return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        public Vector3 OnUnitSphere() {
            float z = NextFloat() * 2f - 1f;
            float angle = NextFloat() * (Mathf.PI * 2f);
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(angle), z, r * Mathf.Sin(angle));
        }

        public Vector3 InsideUnitSphere() {
            Vector3 dir = OnUnitSphere();
            float r = Mathf.Pow(NextFloat(), 1f / 3f);
            return dir * r;
        }

        public Vector3 OnPlanarCircle(float radius = 1f) {
            Vector2 p = OnUnitCircle();
            return new Vector3(p.x * radius, 0f, p.y * radius);
        }

        public Vector3 InsidePlanarCircle(float radius = 1f) {
            Vector2 p = InsideUnitCircle();
            return new Vector3(p.x * radius, 0f, p.y * radius);
        }

        public uint ForkSeed(uint salt) {
            return ForkSeed(InitialSeed, salt);
        }

        public FxRng Fork(uint salt) {
            return new FxRng(ForkSeed(salt));
        }

        public static uint NextUInt(ref uint state) {
            if (state == 0u) {
                state = DefaultFallbackSeed;
            }

            uint z = (state += 0x6D2B79F5u);
            z = (z ^ (z >> 15)) * (z | 1u);
            z ^= z + (z ^ (z >> 7)) * (z | 61u);
            uint result = z ^ (z >> 14);
            return result == 0u ? 1u : result;
        }

        public static float NextFloat(ref uint state) {
            return (NextUInt(ref state) & 0x00FFFFFFu) / 16777216.0f;
        }

        public static float Range(ref uint state, float minInclusive, float maxInclusive) {
            if (maxInclusive <= minInclusive) {
                return minInclusive;
            }

            return minInclusive + (maxInclusive - minInclusive) * NextFloat(ref state);
        }

        public static int RangeInt(ref uint state, int minInclusive, int maxExclusive) {
            if (maxExclusive <= minInclusive) {
                return minInclusive;
            }

            uint span = (uint)(maxExclusive - minInclusive);
            return minInclusive + (int)(NextUInt(ref state) % span);
        }

        public static uint ForkSeed(uint baseSeed, uint salt) {
            uint normalized = baseSeed == 0u ? DefaultFallbackSeed : baseSeed;
            uint x = normalized ^ (salt * 0x85EBCA6Bu);
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x == 0u ? DefaultFallbackSeed : x;
        }

        public static uint HashString(string text) {
            if (string.IsNullOrEmpty(text)) {
                return DefaultFallbackSeed;
            }

            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++) {
                hash ^= text[i];
                hash *= 16777619u;
            }

            return hash == 0u ? DefaultFallbackSeed : hash;
        }
    }
}
