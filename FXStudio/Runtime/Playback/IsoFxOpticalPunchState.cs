using FxStudio.Builders;
using FxStudio.Shaders;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FxStudio.Runtime {
    public readonly struct IsoFxOpticalPunchSnapshot {
        public readonly float SpeedlinesAmp;
        public readonly float InvertFlash;
        public readonly float RadialBlurAmp;
        public readonly float ChromaticSplitAmp;
        public readonly float AnamorphicFlareAmp;
        public readonly float SlashSplitAngleRad;
        public readonly float SlashSplitOffset;
        public readonly float PunchTime;
        public readonly Vector2 CenterViewportUv;

        public IsoFxOpticalPunchSnapshot(
            float speedlinesAmp,
            float invertFlash,
            float radialBlurAmp,
            float chromaticSplitAmp,
            float anamorphicFlareAmp,
            float slashSplitAngleRad,
            float slashSplitOffset,
            float punchTime,
            Vector2 centerViewportUv) {
            SpeedlinesAmp = speedlinesAmp;
            InvertFlash = invertFlash;
            RadialBlurAmp = radialBlurAmp;
            ChromaticSplitAmp = chromaticSplitAmp;
            AnamorphicFlareAmp = anamorphicFlareAmp;
            SlashSplitAngleRad = slashSplitAngleRad;
            SlashSplitOffset = slashSplitOffset;
            PunchTime = punchTime;
            CenterViewportUv = centerViewportUv;
        }

        public void ApplyToPropertyBlock(MaterialPropertyBlock mpb) {
            if (mpb == null) {
                return;
            }

            mpb.SetFloat(IsoFxOpticalPunchState.PropSpeedlinesAmp, SpeedlinesAmp);
            mpb.SetFloat(IsoFxOpticalPunchState.PropInvertFlash, InvertFlash);
            mpb.SetFloat(IsoFxOpticalPunchState.PropRadialBlurAmp, RadialBlurAmp);
            mpb.SetFloat(IsoFxOpticalPunchState.PropChromaticSplitAmp, ChromaticSplitAmp);
            mpb.SetFloat(IsoFxOpticalPunchState.PropAnamorphicFlareAmp, AnamorphicFlareAmp);
            mpb.SetFloat(IsoFxOpticalPunchState.PropSlashSplitAngleRad, SlashSplitAngleRad);
            mpb.SetFloat(IsoFxOpticalPunchState.PropSlashSplitOffset, SlashSplitOffset);
            mpb.SetFloat(IsoFxOpticalPunchState.PropPunchTime, PunchTime);
            mpb.SetFloat(ShaderRecipeRegistry.PropFxTime, PunchTime);
            mpb.SetVector(IsoFxOpticalPunchState.PropPunchCenter, new Vector4(CenterViewportUv.x, CenterViewportUv.y, 0f, 0f));
        }

        public void ApplyToMaterial(Material mat) {
            if (mat == null) {
                return;
            }

            mat.SetFloat(IsoFxOpticalPunchState.PropSpeedlinesAmp, SpeedlinesAmp);
            mat.SetFloat(IsoFxOpticalPunchState.PropInvertFlash, InvertFlash);
            mat.SetFloat(IsoFxOpticalPunchState.PropRadialBlurAmp, RadialBlurAmp);
            mat.SetFloat(IsoFxOpticalPunchState.PropChromaticSplitAmp, ChromaticSplitAmp);
            mat.SetFloat(IsoFxOpticalPunchState.PropAnamorphicFlareAmp, AnamorphicFlareAmp);
            mat.SetFloat(IsoFxOpticalPunchState.PropSlashSplitAngleRad, SlashSplitAngleRad);
            mat.SetFloat(IsoFxOpticalPunchState.PropSlashSplitOffset, SlashSplitOffset);
            mat.SetFloat(IsoFxOpticalPunchState.PropPunchTime, PunchTime);
            mat.SetFloat(ShaderRecipeRegistry.PropFxTime, PunchTime);
            mat.SetVector(IsoFxOpticalPunchState.PropPunchCenter, new Vector4(CenterViewportUv.x, CenterViewportUv.y, 0f, 0f));
        }
    }

    public static class IsoFxOpticalPunchState {
        public static readonly int PropSpeedlinesAmp = Shader.PropertyToID("_SpeedlinesAmp");
        public static readonly int PropInvertFlash = Shader.PropertyToID("_InvertFlash");
        public static readonly int PropRadialBlurAmp = Shader.PropertyToID("_RadialBlurAmp");
        public static readonly int PropChromaticSplitAmp = Shader.PropertyToID("_ChromaticSplitAmp");
        public static readonly int PropAnamorphicFlareAmp = Shader.PropertyToID("_AnamorphicFlareAmp");
        public static readonly int PropSlashSplitAngleRad = Shader.PropertyToID("_SlashSplitAngleRad");
        public static readonly int PropSlashSplitOffset = Shader.PropertyToID("_SlashSplitOffset");
        public static readonly int PropPunchTime = Shader.PropertyToID("_PunchTime");
        public static readonly int PropPunchCenter = Shader.PropertyToID("_PunchCenter");

        private static float s_runtimeSpeedlinesAmp;
        private static float s_runtimeInvertFlash;
        private static float s_runtimeRadialBlurAmp;
        private static float s_runtimeChromaticSplitAmp;
        private static float s_runtimeAnamorphicFlareAmp;
        private static float s_runtimeSlashSplitAngleDeg;
        private static float s_runtimeSlashSplitOffset;
        private static float s_runtimePunchTime;
        private static bool s_runtimeHasWorldCenter;
        private static Vector3 s_runtimeWorldCenter;
        private static string s_defaultRuntimeFullscreenShaderKey;
        private static string s_runtimePunchFullscreenShaderKey;

        private static bool s_hasStagingOverride;
        private static float s_stagingSpeedlinesAmp;
        private static float s_stagingInvertFlash;
        private static float s_stagingRadialBlurAmp;
        private static float s_stagingChromaticSplitAmp;
        private static float s_stagingAnamorphicFlareAmp;
        private static float s_stagingSlashSplitAngleDeg;
        private static float s_stagingSlashSplitOffset;
        private static float s_stagingPunchTime;
        private static bool s_stagingHasWorldCenter;
        private static Vector3 s_stagingWorldCenter;
        private static string s_defaultStagingFullscreenShaderKey;
        private static string s_stagingPunchFullscreenShaderKey;

        private static bool s_wasPassApplied;

        public static string DefaultRuntimeFullscreenShaderKey => s_defaultRuntimeFullscreenShaderKey;

        public static string ActiveFullscreenShaderKey =>
            s_hasStagingOverride
                ? (s_stagingPunchFullscreenShaderKey ?? s_defaultStagingFullscreenShaderKey)
                : (s_runtimePunchFullscreenShaderKey ?? s_defaultRuntimeFullscreenShaderKey);

        public static bool HasActiveEffect =>
            !string.IsNullOrWhiteSpace(ActiveFullscreenShaderKey) &&
            (ActiveSpeedlinesAmp > 1e-4f ||
             ActiveInvertFlash > 1e-4f ||
             ActiveRadialBlurAmp > 1e-4f ||
             ActiveChromaticSplitAmp > 1e-4f ||
             ActiveAnamorphicFlareAmp > 1e-4f ||
             ActiveSlashSplitOffset > 1e-4f);

        public static float ActiveSpeedlinesAmp => s_hasStagingOverride ? s_stagingSpeedlinesAmp : s_runtimeSpeedlinesAmp;
        public static float ActiveInvertFlash => s_hasStagingOverride ? s_stagingInvertFlash : s_runtimeInvertFlash;
        public static float ActiveRadialBlurAmp => s_hasStagingOverride ? s_stagingRadialBlurAmp : s_runtimeRadialBlurAmp;
        public static float ActiveChromaticSplitAmp => s_hasStagingOverride ? s_stagingChromaticSplitAmp : s_runtimeChromaticSplitAmp;
        public static float ActiveAnamorphicFlareAmp => s_hasStagingOverride ? s_stagingAnamorphicFlareAmp : s_runtimeAnamorphicFlareAmp;
        public static float ActiveSlashSplitAngleDeg => s_hasStagingOverride ? s_stagingSlashSplitAngleDeg : s_runtimeSlashSplitAngleDeg;
        public static float ActiveSlashSplitOffset => s_hasStagingOverride ? s_stagingSlashSplitOffset : s_runtimeSlashSplitOffset;
        public static float ActivePunchTime => s_hasStagingOverride ? s_stagingPunchTime : s_runtimePunchTime;
        public static bool ActiveHasWorldCenter => s_hasStagingOverride ? s_stagingHasWorldCenter : s_runtimeHasWorldCenter;
        public static Vector3 ActiveWorldCenter => s_hasStagingOverride ? s_stagingWorldCenter : s_runtimeWorldCenter;
        public static bool WasPassApplied => s_wasPassApplied;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnSubsystemRegistration() {
            ResetAll();
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        private static void RegisterEditorCleanup() {
            AssemblyReloadEvents.beforeAssemblyReload -= ResetAll;
            AssemblyReloadEvents.beforeAssemblyReload += ResetAll;
        }
#endif

        public static void SetRuntimeFullscreenShader(string customShaderKey) {
            s_defaultRuntimeFullscreenShaderKey = string.IsNullOrWhiteSpace(customShaderKey) ? null : customShaderKey.Trim();
        }

        public static void SetStagingFullscreenShader(string customShaderKey) {
            s_defaultStagingFullscreenShaderKey = string.IsNullOrWhiteSpace(customShaderKey) ? null : customShaderKey.Trim();
        }

        public static void SetRuntimeValues(float speedlinesAmp, float invertFlash, float radialBlurAmp, float punchTime) {
            SetRuntimeValues(
                speedlinesAmp,
                invertFlash,
                radialBlurAmp,
                punchTime,
                chromaticSplitAmp: 0f,
                anamorphicFlareAmp: 0f,
                slashSplitAngleDeg: 0f,
                slashSplitOffset: 0f,
                hasWorldCenter: false,
                worldCenter: default,
                fullscreenShaderKey: null);
        }

        public static void SetRuntimeValues(
            float speedlinesAmp,
            float invertFlash,
            float radialBlurAmp,
            float punchTime,
            float chromaticSplitAmp,
            float anamorphicFlareAmp,
            float slashSplitAngleDeg,
            float slashSplitOffset,
            bool hasWorldCenter = false,
            Vector3 worldCenter = default,
            string fullscreenShaderKey = null) {
            s_runtimeSpeedlinesAmp = Mathf.Clamp01(speedlinesAmp);
            s_runtimeInvertFlash = Mathf.Clamp01(invertFlash);
            s_runtimeRadialBlurAmp = Mathf.Clamp01(radialBlurAmp);
            s_runtimeChromaticSplitAmp = Mathf.Clamp01(chromaticSplitAmp);
            s_runtimeAnamorphicFlareAmp = Mathf.Clamp01(anamorphicFlareAmp);
            s_runtimeSlashSplitAngleDeg = slashSplitAngleDeg;
            s_runtimeSlashSplitOffset = Mathf.Clamp(slashSplitOffset, 0f, 0.25f);
            s_runtimePunchTime = punchTime;
            s_runtimeHasWorldCenter = hasWorldCenter;
            s_runtimeWorldCenter = worldCenter;
            s_runtimePunchFullscreenShaderKey = string.IsNullOrWhiteSpace(fullscreenShaderKey)
                ? null
                : fullscreenShaderKey.Trim();
        }

        public static void ClearRuntimeValues(bool clearDefaultShaderKey = false) {
            s_runtimeSpeedlinesAmp = 0f;
            s_runtimeInvertFlash = 0f;
            s_runtimeRadialBlurAmp = 0f;
            s_runtimeChromaticSplitAmp = 0f;
            s_runtimeAnamorphicFlareAmp = 0f;
            s_runtimeSlashSplitAngleDeg = 0f;
            s_runtimeSlashSplitOffset = 0f;
            s_runtimePunchTime = 0f;
            s_runtimeHasWorldCenter = false;
            s_runtimeWorldCenter = Vector3.zero;
            s_runtimePunchFullscreenShaderKey = null;
            if (clearDefaultShaderKey) {
                s_defaultRuntimeFullscreenShaderKey = null;
            }
        }

        public static void SetStagingValues(float speedlinesAmp, float invertFlash, float radialBlurAmp, float punchTime) {
            SetStagingValues(
                speedlinesAmp,
                invertFlash,
                radialBlurAmp,
                punchTime,
                chromaticSplitAmp: 0f,
                anamorphicFlareAmp: 0f,
                slashSplitAngleDeg: 0f,
                slashSplitOffset: 0f,
                hasWorldCenter: false,
                worldCenter: default,
                fullscreenShaderKey: null);
        }

        public static void SetStagingValues(
            float speedlinesAmp,
            float invertFlash,
            float radialBlurAmp,
            float punchTime,
            float chromaticSplitAmp,
            float anamorphicFlareAmp,
            float slashSplitAngleDeg,
            float slashSplitOffset,
            bool hasWorldCenter = false,
            Vector3 worldCenter = default,
            string fullscreenShaderKey = null) {
            s_hasStagingOverride = true;
            s_stagingSpeedlinesAmp = Mathf.Clamp01(speedlinesAmp);
            s_stagingInvertFlash = Mathf.Clamp01(invertFlash);
            s_stagingRadialBlurAmp = Mathf.Clamp01(radialBlurAmp);
            s_stagingChromaticSplitAmp = Mathf.Clamp01(chromaticSplitAmp);
            s_stagingAnamorphicFlareAmp = Mathf.Clamp01(anamorphicFlareAmp);
            s_stagingSlashSplitAngleDeg = slashSplitAngleDeg;
            s_stagingSlashSplitOffset = Mathf.Clamp(slashSplitOffset, 0f, 0.25f);
            s_stagingPunchTime = punchTime;
            s_stagingHasWorldCenter = hasWorldCenter;
            s_stagingWorldCenter = worldCenter;
            s_stagingPunchFullscreenShaderKey = string.IsNullOrWhiteSpace(fullscreenShaderKey)
                ? null
                : fullscreenShaderKey.Trim();
        }

        public static void ClearStagingValues(bool clearDefaultShaderKey = false) {
            s_hasStagingOverride = false;
            s_stagingSpeedlinesAmp = 0f;
            s_stagingInvertFlash = 0f;
            s_stagingRadialBlurAmp = 0f;
            s_stagingChromaticSplitAmp = 0f;
            s_stagingAnamorphicFlareAmp = 0f;
            s_stagingSlashSplitAngleDeg = 0f;
            s_stagingSlashSplitOffset = 0f;
            s_stagingPunchTime = 0f;
            s_stagingHasWorldCenter = false;
            s_stagingWorldCenter = Vector3.zero;
            s_stagingPunchFullscreenShaderKey = null;
            if (clearDefaultShaderKey) {
                s_defaultStagingFullscreenShaderKey = null;
            }
        }

        public static void ClearPassAppliedFlag() {
            s_wasPassApplied = false;
        }

        public static void MarkPassApplied() {
            s_wasPassApplied = true;
        }

        public static Vector2 ResolvePunchCenterViewport(Camera camera) {
            if (!ActiveHasWorldCenter) {
                return new Vector2(0.5f, 0.5f);
            }

            Camera resolvedCam = camera != null ? camera : (!s_hasStagingOverride ? Camera.main : null);
            if (resolvedCam == null) {
                return new Vector2(0.5f, 0.5f);
            }

            Vector3 vp = resolvedCam.WorldToViewportPoint(ActiveWorldCenter);
            if (vp.z <= 0.001f ||
                float.IsNaN(vp.x) || float.IsInfinity(vp.x) ||
                float.IsNaN(vp.y) || float.IsInfinity(vp.y)) {
                return new Vector2(0.5f, 0.5f);
            }

            return new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));
        }

        public static bool TryCaptureSnapshot(Camera camera, out IsoFxOpticalPunchSnapshot snapshot) {
            if (!HasActiveEffect) {
                snapshot = default;
                return false;
            }

            Vector2 centerUv = ResolvePunchCenterViewport(camera);
            snapshot = new IsoFxOpticalPunchSnapshot(
                ActiveSpeedlinesAmp,
                ActiveInvertFlash,
                ActiveRadialBlurAmp,
                ActiveChromaticSplitAmp,
                ActiveAnamorphicFlareAmp,
                ActiveSlashSplitAngleDeg * Mathf.Deg2Rad,
                ActiveSlashSplitOffset,
                ActivePunchTime,
                centerUv);
            return true;
        }

        public static bool TryApplyToPropertyBlock(MaterialPropertyBlock mpb, Camera camera = null) {
            if (mpb == null || !TryCaptureSnapshot(camera, out IsoFxOpticalPunchSnapshot snapshot)) {
                return false;
            }

            snapshot.ApplyToPropertyBlock(mpb);
            return true;
        }

        public static bool TryApplyToMaterial(Material mat, Camera camera = null) {
            if (mat == null || !TryCaptureSnapshot(camera, out IsoFxOpticalPunchSnapshot snapshot)) {
                return false;
            }

            snapshot.ApplyToMaterial(mat);
            return true;
        }

        public static Material GetOrCreateSharedBlitMaterial() {
            string shaderKey = ActiveFullscreenShaderKey;
            if (string.IsNullOrWhiteSpace(shaderKey)) {
                return null;
            }

            return CustomShaderRegistry.GetSharedMaterial(shaderKey, BlendModeKind.Opaque);
        }

        public static void ResetAll() {
            ClearRuntimeValues(clearDefaultShaderKey: true);
            ClearStagingValues(clearDefaultShaderKey: true);
            s_wasPassApplied = false;
        }
    }
}
