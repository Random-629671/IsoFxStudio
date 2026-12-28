using FxStudio.Core;
using FxStudio.Shaders;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if FXSTUDIO_HAS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace FxStudio.Editor.Staging {
    public sealed partial class IsoStagingRig {
        private const string StageGridShaderName = "FxStudio/Editor/StageGrid";
        private const string DummyMatteShaderName = "FxStudio/Editor/DummyMatte";
        private const string ContactShadowShaderName = "FxStudio/Editor/ContactShadow";
        private const string OverdrawStageMaskShaderName = "FxStudio/Editor/OverdrawStageMask";
        private const string OverdrawHeatmapBlitShaderName = "FxStudio/Editor/OverdrawHeatmapBlit";

        private static readonly int PropColor = Shader.PropertyToID("_Color");
        private static readonly int PropSoftness = Shader.PropertyToID("_Softness");
        private static readonly int PropAlpha = Shader.PropertyToID("_Alpha");
        private static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int PropEdgeFadeColor = Shader.PropertyToID("_EdgeFadeColor");
        private static readonly int PropGridColor = Shader.PropertyToID("_GridColor");
        private static readonly int PropSubGridColor = Shader.PropertyToID("_SubGridColor");
        private static readonly int PropAxisColor = Shader.PropertyToID("_AxisColor");
        private static readonly int PropRingColor = Shader.PropertyToID("_RingColor");
        private static readonly int PropFadeRadius = Shader.PropertyToID("_FadeRadius");
        private static readonly int PropFloorReflectivity = Shader.PropertyToID("_FloorReflectivity");
        private static readonly int PropFloorSmoothness = Shader.PropertyToID("_FloorSmoothness");
        private static readonly int PropGridOpacity = Shader.PropertyToID("_GridOpacity");
        private static readonly int PropFloorStonePattern = Shader.PropertyToID("_FloorStonePattern");
        private static readonly int PropReceiveShadows = Shader.PropertyToID("_ReceiveShadows");
        private static readonly int PropArenaCircleRadius = Shader.PropertyToID("_ArenaCircleRadius");
        private static readonly int PropBudgetMax = Shader.PropertyToID("_BudgetMax");
        private static readonly int PropChannelMode = Shader.PropertyToID("_ChannelMode");
        private static readonly int PropFxCharge = Shader.PropertyToID("_FxCharge");
        private static readonly int PropFloorChargeColor = Shader.PropertyToID("_FloorChargeColor");
        private static readonly int PropFxBounceColor = Shader.PropertyToID("_FxBounceColor");
        private static readonly int PropFxBouncePos = Shader.PropertyToID("_FxBouncePos");
        private static readonly int[] PropPulseLightPos = {
            Shader.PropertyToID("_PulseLightPos0"),
            Shader.PropertyToID("_PulseLightPos1"),
            Shader.PropertyToID("_PulseLightPos2"),
            Shader.PropertyToID("_PulseLightPos3")
        };
        private static readonly int[] PropPulseLightCol = {
            Shader.PropertyToID("_PulseLightCol0"),
            Shader.PropertyToID("_PulseLightCol1"),
            Shader.PropertyToID("_PulseLightCol2"),
            Shader.PropertyToID("_PulseLightCol3")
        };
        private static readonly int PropShadowTint = Shader.PropertyToID("_ShadowTint");
        private static readonly int PropDstBlend = Shader.PropertyToID("_DstBlend");

        private void BuildMaterials() {
            FxProceduralTextureAtlas.EnsureBound();

            _floorMaterial = CreateEditorShaderMaterial(StageGridShaderName, "FxStudio_StageFloorMat");
            _casterMaterial = CreateEditorShaderMaterial(DummyMatteShaderName, "FxStudio_DummyCasterMat");
            _casterMaterial.SetColor(PropBaseColor, _profile.CasterMatteColor);
            _casterMaterial.SetColor(PropShadowTint, _profile.CasterMatteColor * 0.44f);

            _targetMaterial = CreateEditorShaderMaterial(DummyMatteShaderName, "FxStudio_DummyTargetMat");
            _targetMaterial.SetColor(PropBaseColor, _profile.TargetMatteColor);
            _targetMaterial.SetColor(PropShadowTint, _profile.TargetMatteColor * 0.44f);

            _contactShadowMaterial = BuildContactShadowMaterial();
            _overdrawStageMaskMaterial = CreateEditorShaderMaterial(OverdrawStageMaskShaderName, "FxStudio_OverdrawStageMaskMat");
            _overdrawHeatmapBlitMaterial = CreateEditorShaderMaterial(OverdrawHeatmapBlitShaderName, "FxStudio_OverdrawHeatmapBlitMat");
        }

        private Material BuildContactShadowMaterial() {
            Material mat = CreateEditorShaderMaterial(ContactShadowShaderName, "FxStudio_ContactShadowMat");
            mat.renderQueue = 2998;
            mat.SetColor(PropColor, new Color(0.015f, 0.02f, 0.028f, 1f));
            mat.SetFloat(PropSoftness, 1.85f);
            mat.SetFloat(PropAlpha, 0.62f);
            return mat;
        }

        private Material CreateEditorShaderMaterial(string shaderName, string matName) {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) {
                throw new FxStudioBuildException(
                    $"Missing editor staging shader '{shaderName}'. Ensure Assets/External/FxStudio/Editor/Shaders/*.shader compiled cleanly.");
            }

            var mat = new Material(shader) {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };
            _ownedAssets.Add(mat);
            return mat;
        }

        private void BuildStageHierarchy() {
            _stageRoot = new GameObject("IsoStagingRig_Root");
            SceneManager.MoveGameObjectToScene(_stageRoot, _previewScene);

            _floorObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _floorObject.transform.SetParent(_stageRoot.transform, worldPositionStays: false);
            _floorObject.name = "StageFloor_1mGrid";
            Collider floorCollider = _floorObject.GetComponent<Collider>();
            if (floorCollider != null) {
                UnityEngine.Object.DestroyImmediate(floorCollider);
            }

            _floorObject.transform.localPosition = Vector3.zero;
            _floorObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _floorObject.transform.localScale = new Vector3(_profile.FloorSizeMeters, _profile.FloorSizeMeters, 1f);

            _floorRenderer = _floorObject.GetComponent<MeshRenderer>();
            _floorRenderer.sharedMaterial = _floorMaterial;
            _floorRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _floorRenderer.receiveShadows = true;

            var contentPivotGo = new GameObject("StageContentPivot");
            contentPivotGo.transform.SetParent(_stageRoot.transform, worldPositionStays: false);
            contentPivotGo.transform.localPosition = _profile.CasterLocalPosition;
            contentPivotGo.transform.localRotation = Quaternion.Euler(0f, _fxFacingYawDegrees, 0f);
            _contentPivot = contentPivotGo.transform;

            GameObject dummyGo;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PreviewStageProfile.DefaultDummyPrefabPath);
            if (prefab != null) {
                dummyGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _previewScene);
                dummyGo.transform.SetParent(_contentPivot, worldPositionStays: false);
                dummyGo.transform.localPosition = -_profile.CasterLocalPosition;
                _dummyRig = DummyRigBuilder.BindFromHierarchy(dummyGo, _profile);
                DummyRigBuilder.ApplyMatteMaterials(_dummyRig, _casterMaterial, _targetMaterial);
            } else {
                dummyGo = DummyRigBuilder.CreateDummyHierarchy(_casterMaterial, _targetMaterial, _profile, _previewScene);
                dummyGo.transform.SetParent(_contentPivot, worldPositionStays: false);
                dummyGo.transform.localPosition = -_profile.CasterLocalPosition;
                _dummyRig = DummyRigBuilder.BindFromHierarchy(dummyGo, _profile);
            }

            DummyRigBuilder.ApplyContactShadowMaterial(_dummyRig, _contactShadowMaterial);
            _actRig = new ActPlaybackRig(_dummyRig, _profile);
            _actRig.SetActorMaterials(_casterMaterial, _targetMaterial);

            var fxMountGo = new GameObject("FxMount");
            fxMountGo.transform.SetParent(_contentPivot, worldPositionStays: false);
            _fxMount = fxMountGo.transform;

            var keyGo = new GameObject("StageKeyLight");
            keyGo.transform.SetParent(_stageRoot.transform, worldPositionStays: false);
            _keyLight = keyGo.AddComponent<Light>();
            _keyLight.type = LightType.Directional;
            _keyLight.shadows = LightShadows.Soft;
            _keyLight.shadowStrength = 0.78f;
            _keyLight.shadowBias = 0.04f;
            _keyLight.shadowNormalBias = 0.35f;

            var fillGo = new GameObject("StageFillLight");
            fillGo.transform.SetParent(_stageRoot.transform, worldPositionStays: false);
            fillGo.transform.rotation = Quaternion.Euler(25f, -135f, 0f);
            _fillLight = fillGo.AddComponent<Light>();
            _fillLight.type = LightType.Directional;
            _fillLight.shadows = LightShadows.None;

            var camGo = new GameObject("StageCamera");
            camGo.transform.SetParent(_stageRoot.transform, worldPositionStays: false);
            _camera = camGo.AddComponent<Camera>();
            _camera.scene = _previewScene;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.nearClipPlane = 0.2f;
            _camera.farClipPlane = 220f;
            _camera.allowHDR = true;
            _camera.allowMSAA = true;
            _camera.enabled = false;

#if FXSTUDIO_HAS_URP
            _urpCamData = camGo.AddComponent<UniversalAdditionalCameraData>();
            _urpCamData.renderPostProcessing = _profile.EnablePostProcessing;
            _urpCamData.requiresDepthOption = CameraOverrideOption.Off;
            _urpCamData.requiresColorOption = CameraOverrideOption.Off;
            _urpCamData.antialiasing = AntialiasingMode.None;
            _urpCamData.antialiasingQuality = AntialiasingQuality.High;
            _urpCamData.volumeLayerMask = -1;
            _urpCamData.volumeTrigger = camGo.transform;

            var volGo = new GameObject("StagePostVolume");
            volGo.transform.SetParent(_stageRoot.transform, worldPositionStays: false);
            _postVolume = volGo.AddComponent<Volume>();
            _postVolume.isGlobal = true;
            _postVolume.priority = 100f;
            _postVolume.enabled = false;

            _volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _volumeProfile.hideFlags = HideFlags.HideAndDontSave;
            _tonemappingEffect = _volumeProfile.Add<Tonemapping>(overrides: true);
            _tonemappingEffect.mode.Override(TonemappingMode.ACES);
            _tonemappingEffect.active = _profile.EnablePostProcessing && _profile.EnableAcesTonemapping;

            _bloomEffect = _volumeProfile.Add<Bloom>(overrides: true);
            _bloomEffect.threshold.Override(0.85f);
            _bloomEffect.intensity.Override(0.45f);
            _bloomEffect.scatter.Override(Mathf.Clamp(_profile.DefaultBloomScatter, 0.20f, 0.85f));
            _bloomEffect.highQualityFiltering.Override(true);
            _bloomEffect.active = _profile.EnablePostProcessing && _profile.EnableBloom;

            _chromaticAberrationEffect = _volumeProfile.Add<ChromaticAberration>(overrides: true);
            _chromaticAberrationEffect.intensity.Override(0f);

            _vignetteEffect = _volumeProfile.Add<Vignette>(overrides: true);
            _vignetteEffect.color.Override(Color.black);
            _vignetteEffect.intensity.Override(0f);
            _vignetteEffect.smoothness.Override(0.45f);
            _vignetteEffect.rounded.Override(true);

            _colorAdjustmentsEffect = _volumeProfile.Add<ColorAdjustments>(overrides: true);
            _colorAdjustmentsEffect.postExposure.Override(0f);

            _postVolume.sharedProfile = _volumeProfile;
#endif
        }

        private void ApplyCameraAntiAliasingSettings(StageAntiAliasingMode mode) {
            if (_interactivePreviewMode) {
                if (_camera != null) {
                    _camera.allowMSAA = false;
                }

#if FXSTUDIO_HAS_URP
                if (_urpCamData != null) {
                    _urpCamData.antialiasing = AntialiasingMode.None;
                }
#endif
                return;
            }

            if (_camera != null) {
                _camera.allowMSAA = mode == StageAntiAliasingMode.Msaa4x;
            }

#if FXSTUDIO_HAS_URP
            if (_urpCamData != null) {
                switch (mode) {
                    case StageAntiAliasingMode.Smaa:
                        _urpCamData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        _urpCamData.antialiasingQuality = AntialiasingQuality.High;
                        break;
                    case StageAntiAliasingMode.None:
                    case StageAntiAliasingMode.Msaa4x:
                    case StageAntiAliasingMode.Ssaa2x:
                        _urpCamData.antialiasing = AntialiasingMode.None;
                        break;
                }
            }
#endif
        }
    }
}
