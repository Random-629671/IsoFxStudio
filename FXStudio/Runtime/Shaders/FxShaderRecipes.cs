using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shaders {
    public static class ShaderRecipeRegistry {
        public static readonly int PropCoreColor = Shader.PropertyToID("_CoreColor");
        public static readonly int PropMidColor = Shader.PropertyToID("_MidColor");
        public static readonly int PropEdgeColor = Shader.PropertyToID("_EdgeColor");
        public static readonly int PropGroundTint = Shader.PropertyToID("_GroundTint");
        public static readonly int PropAccentCoolColor = Shader.PropertyToID("_AccentCoolColor");
        public static readonly int PropAccentHotColor = Shader.PropertyToID("_AccentHotColor");
        public static readonly int PropFxCharge = Shader.PropertyToID("_FxCharge");
        public static readonly int PropFxChannels = Shader.PropertyToID("_FxChannels");
        public static readonly int PropZWrite = Shader.PropertyToID("_ZWrite");
        public static readonly int PropHdrIntensity = Shader.PropertyToID("_HdrIntensity");
        public static readonly int PropFxTime = Shader.PropertyToID("_FxTime");
        public static readonly int PropFxProgress = Shader.PropertyToID("_FxProgress");
        public static readonly int PropDimensions = Shader.PropertyToID("_FxDimensions");
        public static readonly int PropSoftness = Shader.PropertyToID("_Softness");
        public static readonly int PropDepthFade = Shader.PropertyToID("_DepthFadeDistance");
        public static readonly int PropScrollSpeed = Shader.PropertyToID("_ScrollSpeed");
        public static readonly int PropScrollSpeedU = Shader.PropertyToID("_ScrollSpeedU");
        public static readonly int PropNoiseScale = Shader.PropertyToID("_NoiseScale");
        public static readonly int PropErosion = Shader.PropertyToID("_ErosionAmount");
        public static readonly int PropFresnelPower = Shader.PropertyToID("_FresnelPower");
        public static readonly int PropCullMode = Shader.PropertyToID("_CullMode");
        public static readonly int PropRingRadius = Shader.PropertyToID("_RingRadius");
        public static readonly int PropRingThickness = Shader.PropertyToID("_RingThickness");
        public static readonly int PropShapeType = Shader.PropertyToID("_ShapeType");
        public static readonly int PropWipeMode = Shader.PropertyToID("_WipeMode");
        public static readonly int PropConeAngle = Shader.PropertyToID("_ConeAngleRad");
        public static readonly int PropSweepStart = Shader.PropertyToID("_SweepStart");
        public static readonly int PropSweepEnd = Shader.PropertyToID("_SweepEnd");
        public static readonly int PropSweepSoftness = Shader.PropertyToID("_SweepSoftness");
        public static readonly int PropUvClipAxis = Shader.PropertyToID("_UvClipAxis");
        public static readonly int PropAlpha = Shader.PropertyToID("_Alpha");
        public static readonly int PropShapeTex = Shader.PropertyToID("_ShapeTex");
        public static readonly int PropUseCustomShape = Shader.PropertyToID("_UseCustomShape");
        public static readonly int PropShapeAccentStrength = Shader.PropertyToID("_ShapeAccentStrength");
        public static readonly int PropShapeTex2 = Shader.PropertyToID("_ShapeTex2");
        public static readonly int PropUseCustomShape2 = Shader.PropertyToID("_UseCustomShape2");
        public static readonly int PropShape2AccentStrength = Shader.PropertyToID("_Shape2AccentStrength");
        public static readonly int PropUvWrapMode = Shader.PropertyToID("_UvWrapMode");
        public static readonly int PropUvTilingScroll = Shader.PropertyToID("_UvTilingScroll");
        public static readonly int PropUvSwirlWarp = Shader.PropertyToID("_UvSwirlWarp");
        public static readonly int PropFlowStrength = Shader.PropertyToID("_FlowStrength");
        public static readonly int PropFlowSpeed = Shader.PropertyToID("_FlowSpeed");
        public static readonly int PropDarkCoreContrast = Shader.PropertyToID("_DarkCoreContrast");
        public static readonly int PropFloorWorldY = Shader.PropertyToID("_FloorWorldY");
        public static readonly int PropFloorFadeHeight = Shader.PropertyToID("_FloorFadeHeight");
        public static readonly int PropInstanceColor = Shader.PropertyToID("_InstanceColor");
        public static readonly int PropInstanceData = Shader.PropertyToID("_InstanceData");
        public static readonly int PropAlphaCutoff = Shader.PropertyToID("_AlphaCutoff");
        public static readonly int PropTightUvBounds = Shader.PropertyToID("_TightUvBounds");
        public static readonly int PropCustomParams = Shader.PropertyToID("_CustomParams");
        public static readonly int PropSrcBlend = Shader.PropertyToID("_SrcBlend");
        public static readonly int PropDstBlend = Shader.PropertyToID("_DstBlend");
        public static readonly int PropBillboardMode = Shader.PropertyToID("_BillboardMode");
        public static readonly int PropBillboardRoll = Shader.PropertyToID("_BillboardRoll");
        public static readonly int PropMetallic = Shader.PropertyToID("_Metallic");
        public static readonly int PropSmoothness = Shader.PropertyToID("_Smoothness");
        public static readonly int PropOcclusionStrength = Shader.PropertyToID("_OcclusionStrength");
        public static readonly int PropEmissionColor = Shader.PropertyToID("_EmissionColor");
        public static readonly int PropRimColor = Shader.PropertyToID("_RimColor");
        public static readonly int PropRimPower = Shader.PropertyToID("_RimPower");
        public static readonly int PropRimStrength = Shader.PropertyToID("_RimStrength");
        public static readonly int PropReceiveShadows = Shader.PropertyToID("_ReceiveShadows");

        public static int CachedMaterialCount => CustomShaderRegistry.CachedMaterialCount;

        public static void ApplyPaletteToBlock(MaterialPropertyBlock mpb, in FxPalette palette, float alpha = 1f) {
            if (mpb == null) {
                throw new FxStudioBuildException("MaterialPropertyBlock cannot be null.");
            }

            FxProceduralTextureAtlas.EnsureBound();

            mpb.SetColor(PropCoreColor, palette.CoreHot);
            mpb.SetColor(PropMidColor, palette.MidBody);
            mpb.SetColor(PropEdgeColor, palette.EdgeShadow);
            mpb.SetColor(PropGroundTint, palette.GroundTint);
            mpb.SetColor(PropAccentCoolColor, palette.AccentCool);
            mpb.SetColor(PropAccentHotColor, palette.AccentHot);
            mpb.SetFloat(PropHdrIntensity, palette.HdrIntensity);
            mpb.SetFloat(PropAlpha, alpha);
        }

        public static void ApplyNoPaletteToBlock(MaterialPropertyBlock mpb, float hdrIntensity = 1f, float alpha = 1f) {
            if (mpb == null) {
                throw new FxStudioBuildException("MaterialPropertyBlock cannot be null.");
            }

            FxProceduralTextureAtlas.EnsureBound();

            mpb.SetFloat(PropHdrIntensity, hdrIntensity);
            mpb.SetFloat(PropAlpha, alpha);
        }

        public static void ApplyPaletteToMaterial(Material mat, in FxPalette palette, float alpha = 1f) {
            if (mat == null) {
                throw new FxStudioBuildException("Material cannot be null.");
            }

            FxProceduralTextureAtlas.EnsureBound();

            if (mat.HasProperty(PropCoreColor)) mat.SetColor(PropCoreColor, palette.CoreHot);
            if (mat.HasProperty(PropMidColor)) mat.SetColor(PropMidColor, palette.MidBody);
            if (mat.HasProperty(PropEdgeColor)) mat.SetColor(PropEdgeColor, palette.EdgeShadow);
            if (mat.HasProperty(PropGroundTint)) mat.SetColor(PropGroundTint, palette.GroundTint);
            if (mat.HasProperty(PropAccentCoolColor)) mat.SetColor(PropAccentCoolColor, palette.AccentCool);
            if (mat.HasProperty(PropAccentHotColor)) mat.SetColor(PropAccentHotColor, palette.AccentHot);
            if (mat.HasProperty(PropHdrIntensity)) mat.SetFloat(PropHdrIntensity, palette.HdrIntensity);
            if (mat.HasProperty(PropAlpha)) mat.SetFloat(PropAlpha, alpha);
        }

        public static void ApplyNoPaletteToMaterial(Material mat, float hdrIntensity = 1f, float alpha = 1f) {
            if (mat == null) {
                throw new FxStudioBuildException("Material cannot be null.");
            }

            FxProceduralTextureAtlas.EnsureBound();

            if (mat.HasProperty(PropHdrIntensity)) mat.SetFloat(PropHdrIntensity, hdrIntensity);
            if (mat.HasProperty(PropAlpha)) mat.SetFloat(PropAlpha, alpha);
        }

        public static void ApplyChannelsToBlock(MaterialPropertyBlock mpb, Vector4 channels) {
            if (mpb == null) {
                return;
            }

            mpb.SetFloat(PropFxCharge, channels.x);
            mpb.SetVector(PropFxChannels, channels);
        }

        public static void ApplyChannelsToMaterial(Material mat, Vector4 channels) {
            if (mat == null) {
                return;
            }

            if (mat.HasProperty(PropFxCharge)) {
                mat.SetFloat(PropFxCharge, channels.x);
            }

            if (mat.HasProperty(PropFxChannels)) {
                mat.SetVector(PropFxChannels, channels);
            }
        }

        public static void CleanupCachedMaterials() {
            CustomShaderRegistry.CleanupCachedMaterials();
            FxProceduralTextureAtlas.Cleanup();
        }
    }
}
