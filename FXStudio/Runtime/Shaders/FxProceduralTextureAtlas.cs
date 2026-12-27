using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FxStudio.Shaders {
    public static class FxProceduralTextureAtlas {
        public const int AtlasResolution = 256;

        public static readonly int PropNoiseAtlasTex = Shader.PropertyToID("_FxNoiseAtlasTex");
        public static readonly int PropFlowmapTex = Shader.PropertyToID("_FxFlowmapTex");

        private static Texture2D s_noiseAtlasTex;
        private static Texture2D s_flowmapTex;
        private static bool s_isBound;

        public static Texture2D NoiseAtlasTexture {
            get {
                EnsureCreated();
                return s_noiseAtlasTex;
            }
        }

        public static Texture2D FlowmapTexture {
            get {
                EnsureCreated();
                return s_flowmapTex;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration() {
            Cleanup();
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        private static void RegisterEditorCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= Cleanup;
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
        }
#endif

        public static void EnsureBound() {
            EnsureCreated();
            if (!s_isBound) {
                Shader.SetGlobalTexture(PropNoiseAtlasTex, s_noiseAtlasTex);
                Shader.SetGlobalTexture(PropFlowmapTex, s_flowmapTex);
                s_isBound = true;
            }
        }

        public static void Cleanup() {
            s_isBound = false;

            if (s_noiseAtlasTex != null) {
                if (Application.isPlaying) {
                    Object.Destroy(s_noiseAtlasTex);
                } else {
                    Object.DestroyImmediate(s_noiseAtlasTex);
                }

                s_noiseAtlasTex = null;
            }

            if (s_flowmapTex != null) {
                if (Application.isPlaying) {
                    Object.Destroy(s_flowmapTex);
                } else {
                    Object.DestroyImmediate(s_flowmapTex);
                }

                s_flowmapTex = null;
            }
        }

        private static void EnsureCreated() {
            if (s_noiseAtlasTex != null && s_flowmapTex != null) {
                return;
            }

            if (s_noiseAtlasTex == null) {
                s_noiseAtlasTex = BuildNoiseAtlasTexture();
                s_isBound = false;
            }

            if (s_flowmapTex == null) {
                s_flowmapTex = BuildFlowmapTexture();
                s_isBound = false;
            }
        }

        private static Texture2D BuildNoiseAtlasTexture() {
            const int size = AtlasResolution;
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++) {
                float v = y / (float)size;
                for (int x = 0; x < size; x++) {
                    float u = x / (float)size;

                    float fbm = EvaluatePeriodicFbm(u, v);
                    float caustics = EvaluatePeriodicVoronoiCaustics(u, v, period: 8, seedOffset: 17u);
                    float worley = EvaluatePeriodicWorleyCloud(u, v);
                    float sparkle = EvaluatePeriodicSparkle(u, v);

                    pixels[y * size + x] = new Color32(
                        FloatToByte(fbm),
                        FloatToByte(caustics),
                        FloatToByte(worley),
                        FloatToByte(sparkle));
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: true) {
                name = "FxStudio_ProceduralNoiseAtlas",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D BuildFlowmapTexture() {
            const int size = AtlasResolution;
            var pixels = new Color32[size * size];
            const float eps = 1f / size;

            for (int y = 0; y < size; y++) {
                float v = y / (float)size;
                for (int x = 0; x < size; x++) {
                    float u = x / (float)size;

                    float psiUp = EvaluateFlowPotential(u, v + eps);
                    float psiDown = EvaluateFlowPotential(u, v - eps);
                    float psiRight = EvaluateFlowPotential(u + eps, v);
                    float psiLeft = EvaluateFlowPotential(u - eps, v);

                    float dPsiDv = (psiUp - psiDown) / (2f * eps);
                    float dPsiDu = (psiRight - psiLeft) / (2f * eps);

                    // Divergence-free 2D curl: (dPsi/dv, -dPsi/du)
                    float vx = dPsiDv * 0.14f;
                    float vy = -dPsiDu * 0.14f;
                    float mag = Mathf.Sqrt(vx * vx + vy * vy);
                    if (mag > 1f) {
                        float inv = 1f / mag;
                        vx *= inv;
                        vy *= inv;
                        mag = 1f;
                    }

                    pixels[y * size + x] = new Color32(
                        FloatToByte(vx * 0.5f + 0.5f),
                        FloatToByte(vy * 0.5f + 0.5f),
                        FloatToByte(mag),
                        255);
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: true) {
                name = "FxStudio_ProceduralCurlFlowmap",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static float EvaluateFlowPotential(float u, float v) {
            float p0 = PeriodicValueNoise(u * 4f, v * 4f, 4, 101u) * 0.62f;
            float p1 = PeriodicValueNoise(u * 8f + 1.37f, v * 8f + 2.91f, 8, 211u) * 0.30f;
            float p2 = PeriodicValueNoise(u * 16f + 4.13f, v * 16f + 0.73f, 16, 307u) * 0.12f;
            return p0 + p1 + p2;
        }

        private static float EvaluatePeriodicFbm(float u, float v) {
            float o1 = PeriodicValueNoise(u * 4f, v * 4f, 4, 11u);
            float o2 = PeriodicValueNoise(u * 8f, v * 8f, 8, 29u);
            float o3 = PeriodicValueNoise(u * 16f, v * 16f, 16, 53u);
            return Mathf.Clamp01(o1 * 0.54f + o2 * 0.31f + o3 * 0.15f);
        }

        private static float EvaluatePeriodicWorleyCloud(float u, float v) {
            float w1 = 1f - Mathf.Clamp01(EvaluatePeriodicVoronoiF1(u, v, period: 6, seedOffset: 71u) * 1.15f);
            float w2 = 1f - Mathf.Clamp01(EvaluatePeriodicVoronoiF1(u, v, period: 12, seedOffset: 139u) * 1.15f);
            return Mathf.Clamp01(w1 * 0.65f + w2 * 0.35f);
        }

        private static float EvaluatePeriodicSparkle(float u, float v) {
            float s1 = PeriodicValueNoise(u * 32f, v * 32f, 32, 409u);
            float s2 = PeriodicValueNoise(u * 64f, v * 64f, 64, 613u);
            float combined = s1 * 0.55f + s2 * 0.45f;
            return Mathf.Clamp01(Mathf.Pow(combined, 2.2f) * 1.45f);
        }

        private static float PeriodicValueNoise(float x, float y, int period, uint seedOffset) {
            int ix0 = WrapMod(Mathf.FloorToInt(x), period);
            int iy0 = WrapMod(Mathf.FloorToInt(y), period);
            int ix1 = WrapMod(ix0 + 1, period);
            int iy1 = WrapMod(iy0 + 1, period);

            float fx = x - Mathf.Floor(x);
            float fy = y - Mathf.Floor(y);
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float a = HashGrid01(ix0, iy0, seedOffset);
            float b = HashGrid01(ix1, iy0, seedOffset);
            float c = HashGrid01(ix0, iy1, seedOffset);
            float d = HashGrid01(ix1, iy1, seedOffset);

            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        private static float EvaluatePeriodicVoronoiF1(float u, float v, int period, uint seedOffset) {
            float gx = u * period;
            float gy = v * period;
            int cellX = Mathf.FloorToInt(gx);
            int cellY = Mathf.FloorToInt(gy);

            float minDistSq = 4f;
            for (int oy = -1; oy <= 1; oy++) {
                int ny = cellY + oy;
                int wy = WrapMod(ny, period);
                for (int ox = -1; ox <= 1; ox++) {
                    int nx = cellX + ox;
                    int wx = WrapMod(nx, period);

                    float jx = HashGrid01(wx, wy, seedOffset);
                    float jy = HashGrid01(wx, wy, seedOffset ^ 0x9E3779B9u);

                    float px = nx + jx - gx;
                    float py = ny + jy - gy;
                    float dSq = px * px + py * py;
                    if (dSq < minDistSq) {
                        minDistSq = dSq;
                    }
                }
            }

            return Mathf.Sqrt(minDistSq);
        }

        private static float EvaluatePeriodicVoronoiCaustics(float u, float v, int period, uint seedOffset) {
            float gx = u * period;
            float gy = v * period;
            int cellX = Mathf.FloorToInt(gx);
            int cellY = Mathf.FloorToInt(gy);

            float f1 = 8f;
            float f2 = 8f;
            for (int oy = -1; oy <= 1; oy++) {
                int ny = cellY + oy;
                int wy = WrapMod(ny, period);
                for (int ox = -1; ox <= 1; ox++) {
                    int nx = cellX + ox;
                    int wx = WrapMod(nx, period);

                    float jx = HashGrid01(wx, wy, seedOffset);
                    float jy = HashGrid01(wx, wy, seedOffset ^ 0x85EBCA6Bu);

                    float px = nx + jx - gx;
                    float py = ny + jy - gy;
                    float d = Mathf.Sqrt(px * px + py * py);
                    if (d < f1) {
                        f2 = f1;
                        f1 = d;
                    } else if (d < f2) {
                        f2 = d;
                    }
                }
            }

            float edge = Mathf.Clamp01(1f - Mathf.Clamp01((f2 - f1) * 2.4f));
            return edge * edge;
        }

        private static float HashGrid01(int x, int y, uint seedOffset) {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + seedOffset * 1442695041u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215f;
        }

        private static int WrapMod(int value, int period) {
            int m = value % period;
            return m < 0 ? m + period : m;
        }

        private static byte FloatToByte(float v) {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(v) * 255f), 0, 255);
        }
    }
}
