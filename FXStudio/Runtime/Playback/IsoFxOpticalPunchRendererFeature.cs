using System;
using UnityEngine;
using UnityEngine.Rendering;
#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Runtime {
#if FXSTUDIO_HAS_URP
    public sealed class IsoFxOpticalPunchRendererFeature : ScriptableRendererFeature {
        private sealed class OpticalPunchRenderPass : ScriptableRenderPass {
            private const string PassName = "IsoFxOpticalPunchPass";
            private static readonly int PropBlitTexture = Shader.PropertyToID("_BlitTexture");
            private static readonly int PropBlitScaleBias = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int PropMainTex = Shader.PropertyToID("_MainTex");

            private sealed class PassData {
                public TextureHandle Source;
                public Material Material;
                public MaterialPropertyBlock Mpb;
                public IsoFxOpticalPunchSnapshot Snapshot;
            }

            private static readonly BaseRenderFunc<PassData, RasterGraphContext> s_ExecutePass = ExecutePass;

            private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
            private RTHandle _tempColorTarget;

            public OpticalPunchRenderPass() {
                profilingSampler = new ProfilingSampler(PassName);
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData) {
                if (!IsoFxOpticalPunchState.HasActiveEffect) {
                    return;
                }

                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                if (!cameraData.postProcessEnabled || cameraData.isPreviewCamera) {
                    return;
                }

                UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
                if (resourceData.isActiveTargetBackBuffer) {
                    return;
                }

                TextureHandle source = resourceData.activeColorTexture;
                if (!source.IsValid()) {
                    return;
                }

                if (!IsoFxOpticalPunchState.TryCaptureSnapshot(cameraData.camera, out IsoFxOpticalPunchSnapshot snapshot)) {
                    return;
                }

                Material mat = IsoFxOpticalPunchState.GetOrCreateSharedBlitMaterial();
                if (mat == null) {
                    return;
                }

                TextureDesc dstDesc = renderGraph.GetTextureDesc(source);
                dstDesc.name = "_IsoFxOpticalPunchColor";
                dstDesc.clearBuffer = false;
                TextureHandle destination = renderGraph.CreateTexture(dstDesc);

                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<PassData>(PassName, out PassData passData, profilingSampler)) {
                    passData.Source = source;
                    passData.Material = mat;
                    passData.Mpb = _mpb;
                    passData.Snapshot = snapshot;

                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                    builder.SetRenderFunc(s_ExecutePass);
                }

                resourceData.cameraColor = destination;
                IsoFxOpticalPunchState.MarkPassApplied();
            }

            private static void ExecutePass(PassData data, RasterGraphContext context) {
                Texture sourceTex = data.Source;
                if (sourceTex == null || data.Material == null || data.Mpb == null) {
                    return;
                }

                RTHandle sourceRt = data.Source;
                Vector4 scaleBias = sourceRt != null &&
                                    sourceRt.rtHandleProperties.rtHandleScale.x > 0f &&
                                    sourceRt.rtHandleProperties.rtHandleScale.y > 0f
                    ? new Vector4(sourceRt.rtHandleProperties.rtHandleScale.x, sourceRt.rtHandleProperties.rtHandleScale.y, 0f, 0f)
                    : new Vector4(1f, 1f, 0f, 0f);

                MaterialPropertyBlock mpb = data.Mpb;
                mpb.Clear();
                mpb.SetTexture(PropBlitTexture, sourceTex);
                mpb.SetTexture(PropMainTex, sourceTex);
                mpb.SetVector(PropBlitScaleBias, scaleBias);
                data.Snapshot.ApplyToPropertyBlock(mpb);
                context.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 0, MeshTopology.Triangles, 3, 1, mpb);
            }

#pragma warning disable CS0618
            [Obsolete("Compatibility Mode path for URP non-RenderGraph pipelines.")]
            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData) {
                if (!IsoFxOpticalPunchState.HasActiveEffect) {
                    return;
                }

                RenderTextureDescriptor desc = renderingData.cameraData.cameraTargetDescriptor;
                desc.depthBufferBits = 0;
                desc.msaaSamples = 1;
                RenderingUtils.ReAllocateHandleIfNeeded(ref _tempColorTarget, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_IsoFxOpticalPunchCompatRT");
            }

            [Obsolete("Compatibility Mode path for URP non-RenderGraph pipelines.")]
            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData) {
                if (!IsoFxOpticalPunchState.HasActiveEffect || _tempColorTarget == null) {
                    return;
                }

                ref CameraData camData = ref renderingData.cameraData;
                if (!camData.postProcessEnabled || camData.isPreviewCamera) {
                    return;
                }

                if (!IsoFxOpticalPunchState.TryCaptureSnapshot(camData.camera, out IsoFxOpticalPunchSnapshot snapshot)) {
                    return;
                }

                Material mat = IsoFxOpticalPunchState.GetOrCreateSharedBlitMaterial();
                if (mat == null) {
                    return;
                }

                RTHandle camTarget = camData.renderer.cameraColorTargetHandle;
                if (camTarget == null) {
                    return;
                }

                Vector4 scaleBias = camTarget.rtHandleProperties.rtHandleScale.x > 0f &&
                                    camTarget.rtHandleProperties.rtHandleScale.y > 0f
                    ? new Vector4(camTarget.rtHandleProperties.rtHandleScale.x, camTarget.rtHandleProperties.rtHandleScale.y, 0f, 0f)
                    : new Vector4(1f, 1f, 0f, 0f);

                _mpb.Clear();
                _mpb.SetTexture(PropBlitTexture, camTarget);
                _mpb.SetTexture(PropMainTex, camTarget);
                _mpb.SetVector(PropBlitScaleBias, scaleBias);
                snapshot.ApplyToPropertyBlock(_mpb);

                CommandBuffer cmd = CommandBufferPool.Get(PassName);
                cmd.SetRenderTarget(_tempColorTarget);
                cmd.DrawProcedural(Matrix4x4.identity, mat, 0, MeshTopology.Triangles, 3, 1, _mpb);
                Blitter.BlitCameraTexture(cmd, _tempColorTarget, camTarget);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
                IsoFxOpticalPunchState.MarkPassApplied();
            }
#pragma warning restore CS0618

            public void Dispose() {
                _tempColorTarget?.Release();
                _tempColorTarget = null;
            }
        }

        private OpticalPunchRenderPass _renderPass;

        public override void Create() {
            if (_renderPass == null) {
                _renderPass = new OpticalPunchRenderPass {
                    renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing
                };
            }
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData) {
            if (_renderPass == null || !IsoFxOpticalPunchState.HasActiveEffect) {
                return;
            }

            ref CameraData cameraData = ref renderingData.cameraData;
            if (!cameraData.postProcessEnabled || cameraData.isPreviewCamera) {
                return;
            }

            renderer.EnqueuePass(_renderPass);
        }

        protected override void Dispose(bool disposing) {
            _renderPass?.Dispose();
            _renderPass = null;
        }
    }
#else
    public sealed class IsoFxOpticalPunchRendererFeature : ScriptableObject {
    }
#endif
}
