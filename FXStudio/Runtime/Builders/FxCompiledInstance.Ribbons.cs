using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed class FxCompiledRibbonTrail {
        public RibbonTrailSpec Spec;
        public Transform HeadSamplerTransform;
        public Transform MeshTransform;
        public MeshFilter MeshFilter;
        public MeshRenderer Renderer;
        public Mesh Mesh;
        public FxRibbonTrailBuffer Buffer;
        public Texture2D CustomShapeTexture;
        public Texture2D CustomShape2Texture;
        public string ResolvedCustomShaderKey;
        public int ParentMotionIndex = -1;
        public float MonotonicClock;
        public bool IsMuted;
    }

    public sealed partial class FxCompiledInstance {
        public void AdvanceRibbonTrails(
            float deltaTime,
            float evalTimeSeconds,
            bool allowEmit,
            bool rebuildMeshes = true) {
            if (_disposed || _ribbonTrails.Count == 0) {
                return;
            }

            float dt = Mathf.Max(0f, deltaTime);
            float scale = Blueprint.Scale * _runtimeScale;

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = _ribbonTrails[i];
                if (rt.Buffer == null || rt.HeadSamplerTransform == null) {
                    continue;
                }

                if (rt.IsMuted) {
                    if (rt.Renderer != null) {
                        rt.Renderer.enabled = false;
                    }

                    continue;
                }

                RibbonTrailSpec spec = rt.Spec;
                if (rt.ParentMotionIndex < 0 && spec.Socket != FxTrackSocket.DefaultRoot) {
                    rt.HeadSamplerTransform.localPosition =
                        ResolveSocketLocalPosition(spec.Socket) + spec.LocalOffset * Blueprint.Scale;
                }

                rt.MonotonicClock += dt;

                bool withinWindow = true;
                if (spec.HasWindow && !spec.Looping) {
                    withinWindow = evalTimeSeconds >= spec.StartTime &&
                                   evalTimeSeconds <= spec.StartTime + Mathf.Max(0.02f, spec.Duration);
                }

                bool emitNow = allowEmit && !_isEmittingStopped && withinWindow;
                rt.Buffer.RecordSample(
                    rt.HeadSamplerTransform.position,
                    rt.MonotonicClock,
                    spec.TrailTime,
                    spec.MinVertexDistance * scale,
                    emitNow);

                if (rebuildMeshes) {
                    EvaluateRibbonTrail(rt, evalTimeSeconds, _stopFadeAlphaMultiplier);
                }
            }
        }

        public bool HasAnyAliveRibbonTrails() {
            if (_disposed) {
                return false;
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = _ribbonTrails[i];
                if (!rt.IsMuted && rt.Buffer != null && rt.Buffer.HasActivePoints) {
                    return true;
                }
            }

            return false;
        }

        private void StopRibbonTrailsEmitting() {
            for (int i = 0; i < _ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = _ribbonTrails[i];
                if (rt.Buffer != null && rt.HeadSamplerTransform != null) {
                    rt.Buffer.RecordSample(
                        rt.HeadSamplerTransform.position,
                        rt.MonotonicClock,
                        rt.Spec.TrailTime,
                        rt.Spec.MinVertexDistance * Blueprint.Scale * _runtimeScale,
                        allowEmit: false);
                }
            }
        }

        private void ResetRibbonTrails() {
            for (int i = 0; i < _ribbonTrails.Count; i++) {
                FxCompiledRibbonTrail rt = _ribbonTrails[i];
                rt.MonotonicClock = 0f;
                rt.Buffer?.Clear();
                if (rt.Renderer != null) {
                    rt.Renderer.enabled = false;
                }
            }
        }

        private void EvaluateRibbonTrail(
            FxCompiledRibbonTrail rt,
            float elapsedSeconds,
            float fadeMultiplier) {
            if (rt.Renderer == null || rt.Mesh == null || rt.Buffer == null || rt.MeshTransform == null) {
                return;
            }

            EnsureTrackSharedMaterialBound(
                rt.Renderer,
                rt.ResolvedCustomShaderKey,
                rt.Spec.CustomShaderBlendMode);

            if (rt.IsMuted || (!rt.Buffer.HasActivePoints && _isEmittingStopped)) {
                rt.Renderer.enabled = false;
                return;
            }

            RibbonTrailSpec spec = rt.Spec;
            if (spec.HasWindow && !spec.Looping) {
                float winEnd = spec.StartTime + Mathf.Max(0.02f, spec.Duration) + spec.TrailTime;
                if (elapsedSeconds < spec.StartTime || (elapsedSeconds > winEnd && !rt.Buffer.HasActivePoints)) {
                    rt.Renderer.enabled = false;
                    return;
                }
            }

            if (rt.ParentMotionIndex < 0 && spec.Socket != FxTrackSocket.DefaultRoot && rt.HeadSamplerTransform != null) {
                rt.HeadSamplerTransform.localPosition =
                    ResolveSocketLocalPosition(spec.Socket) + spec.LocalOffset * Blueprint.Scale;
            }

            bool hasMesh = FxRibbonTrailGenerator.RebuildMesh(
                rt.Mesh,
                rt.Buffer,
                rt.MeshTransform,
                spec,
                rt.MonotonicClock,
                Blueprint.Scale * _runtimeScale,
                _variantScale,
                fadeMultiplier,
                Blueprint.Scale > 0f && _isPreviewBuild);

            rt.Renderer.enabled = hasMesh;
            if (!hasMesh) {
                return;
            }

            float trackHdrMul = spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier;
            float hdrBoost = trackHdrMul * Mathf.Lerp(1f, _variantScale, 0.30f);
            float baseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float hdrIntensity = baseHdr * hdrBoost;
            float finalAlpha = spec.Alpha * fadeMultiplier;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                } else if (spec.ColorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(spec.ColorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, hdrIntensity, finalAlpha);
                if (spec.HasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, spec.ExplicitColor);
                }
            }

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, spec.ScrollSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, spec.NoiseScale);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropErosion, spec.ErosionAmount);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, spec.FlowStrength);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, spec.FlowSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, spec.DarkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, hdrIntensity);

            if (rt.CustomShapeTexture != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, rt.CustomShapeTexture);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, spec.ShapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, rt.CustomShape2Texture, spec.Shape2AccentStrength);
            ApplyCustomShaderCommonBlock(_sharedMpb, spec.Name, rt.ResolvedCustomShaderKey, spec.CustomShaderParams, GetFloorSurfaceWorldY(), spec.ZWriteOverride);
            rt.Renderer.SetPropertyBlock(_sharedMpb);
        }
    }
}
