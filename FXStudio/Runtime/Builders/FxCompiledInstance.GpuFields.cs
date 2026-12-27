using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed class FxCompiledGpuField {
        public GpuFieldSpec Spec;
        public Transform Transform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public Mesh Mesh;
        public Bounds LocalBounds;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public uint TrackSalt;
        public int ParentMotionIndex = -1;
        public bool IsMuted;
        public bool LastEvaluatedActive { get; internal set; }
        public float LastEvaluatedAlpha { get; internal set; }
        public float LastEvaluatedScale { get; internal set; }
    }

    public sealed partial class FxCompiledInstance {
        private void EvaluateGpuField(FxCompiledGpuField gf, float elapsedSeconds) {
            if (gf == null || gf.Renderer == null || gf.Transform == null) {
                return;
            }

            GpuFieldSpec spec = gf.Spec;
            if (gf.IsMuted || (_isEmittingStopped && spec.HideOnStopEmitting)) {
                gf.Renderer.enabled = false;
                gf.LastEvaluatedActive = false;
                gf.LastEvaluatedAlpha = 0f;
                return;
            }

            EnsureTrackSharedMaterialBound(
                gf.Renderer,
                gf.ResolvedCustomShaderKey,
                spec.CustomShaderBlendMode);

            float effectiveDur = _durationOverride > 0f ? _durationOverride : spec.Duration;
            float safeDur = Mathf.Max(0.01f, effectiveDur);
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalDur = safeDur + aftermathDur;
            float localTime = elapsedSeconds - spec.StartTime;

            bool withinTime = spec.Looping ? localTime >= 0f : (localTime >= 0f && localTime <= totalDur);
            bool active = !_isEmittingStopped
                ? withinTime
                : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);

            gf.Renderer.enabled = active;
            gf.LastEvaluatedActive = active;
            if (!active) {
                gf.LastEvaluatedAlpha = 0f;
                return;
            }

            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            if (!spec.Looping && aftermathDur > 0f && localTime > safeDur) {
                float aftermathU = Mathf.Clamp01((localTime - safeDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = ComputeAftermathFadeAlpha(spec.AlphaCurve, aftermathU);
            } else {
                norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), safeDur) / safeDur
                    : Mathf.Clamp01(localTime / safeDur);
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
            }

            if (gf.ParentMotionIndex < 0 && spec.Socket != FxTrackSocket.DefaultRoot) {
                gf.Transform.localPosition = ResolveSocketLocalPosition(spec.Socket) + spec.LocalOffset * Blueprint.Scale;
            }

            gf.Transform.localScale = Vector3.one * scaleCurveVal;
            gf.Renderer.localBounds = gf.LocalBounds;

            float finalAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            float effectiveProgress = _hasProgressOverride ? _overrideProgress01 : norm;
            gf.LastEvaluatedAlpha = finalAlpha;
            gf.LastEvaluatedScale = scaleCurveVal;

            float hdrVariantBoost = Mathf.Lerp(1f, _variantScale, 0.25f);
            float chargeHdrMul = Mathf.Max(0.05f, 1f + CurrentCharge * spec.ChargeHdrBoost);
            float floorSurfaceWorldY = GetFloorSurfaceWorldY();

            float baseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float trackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float hdrIntensity = baseHdr * trackHdrMul * hdrVariantBoost * chargeHdrMul;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                } else if (spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(spec.ColorRole));
                    if (spec.ColorRole != PaletteColorRole.GroundTint) {
                        _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, _activePalette.GetRoleColor(spec.ColorRole));
                    }
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, hdrIntensity, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropGroundTint, spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, effectiveProgress);
            _sharedMpb.SetVector(
                ShaderRecipeRegistry.PropDimensions,
                new Vector4(spec.StartTime, safeDur, spec.Count, Blueprint.Scale * _runtimeScale));
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSoftness, spec.Softness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, spec.DepthFadeDistance);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropAlphaCutoff, spec.AlphaCutoff);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropCullMode, spec.TwoSided ? 0f : 2f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, hdrIntensity);

            if (gf.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, gf.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, gf.CustomShape2Texture, spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(
                _sharedMpb,
                spec.Name,
                gf.ResolvedCustomShaderKey,
                spec.CustomShaderParams,
                floorSurfaceWorldY,
                spec.ZWriteOverride);
            gf.Renderer.SetPropertyBlock(_sharedMpb);
        }
    }
}
