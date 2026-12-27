using System;

namespace FxStudio.Core {
    public static class FxStudioPaths {
        public const string RootFolder = "Assets/External/FxStudio";
        public const string DefinitionsFolder = RootFolder + "/Definitions";
        public const string ResourcesFolder = RootFolder + "/Resources";
        public const string RuntimeShadersFolder = RootFolder + "/Runtime/Shaders";
        public const string CustomShaderTypesIncludePath = RuntimeShadersFolder + "/FxStudio_CustomTypes.hlsl";
        public const string CustomShaderStdLibIncludePath = RuntimeShadersFolder + "/FxStudio_CustomStdLib.hlsl";
        public const string EditorShadersFolder = RootFolder + "/Editor/Shaders";
        public const string EditorAssetsFolder = RootFolder + "/Editor/Assets";

        public const string CustomShaderCatalogResourceName = "FxCustomShaderCatalog";
        public const string CustomShaderCatalogAssetPath = ResourcesFolder + "/" + CustomShaderCatalogResourceName + ".asset";
        public const string CustomShaderTemplateAssetPath = EditorShadersFolder + "/FxStudio_CustomTemplate.shader.txt";
        public const string CustomShaderSnippetExtension = ".fxshader.hlsl";
        public const string GeneratedSubfolderName = "Generated";

        public const string PreviewStageProfileAssetPath = EditorAssetsFolder + "/PreviewStageProfile.asset";
        public const string DefaultDummyRigPrefabPath = EditorAssetsFolder + "/DummyRig.prefab";

        public const string DefaultPrefabOutputRoot = "Assets/Prefabs/VFX";
        public const string DefaultUnityAssetExportFolder = DefaultPrefabOutputRoot + "/ExportedMeshes";

        public const float FloorPlaneAnchorBias = 0.02f;
        public const float ShaderFloorClipEpsilon = 0.005f;
        public const float DisabledFloorClipWorldY = -1000.0f;
    }
}
