#ifndef FXSTUDIO_CUSTOM_TYPES_HLSL
#define FXSTUDIO_CUSTOM_TYPES_HLSL

struct Attributes {
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float4 tangentOS : TANGENT;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float4 uv2 : TEXCOORD1;
    float4 uv3 : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings {
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float4 uv2 : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 positionOS : TEXCOORD3;
    float3 normalOS : TEXCOORD4;
    float3 normalWS : TEXCOORD5;
    float3 tangentWS : TEXCOORD6;
    float4 custom0 : TEXCOORD7;
    float4 custom1 : TEXCOORD8;
    float4 uv3 : TEXCOORD9;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

struct FxLitVaryings {
    float4 positionCS : SV_POSITION;
    float4 color : COLOR;
    float2 uv : TEXCOORD0;
    float4 uv2 : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 positionOS : TEXCOORD3;
    float3 normalOS : TEXCOORD4;
    float3 normalWS : TEXCOORD5;
    float3 tangentWS : TEXCOORD6;
    float4 custom0 : TEXCOORD7;
    float4 custom1 : TEXCOORD8;
    float4 uv3 : TEXCOORD9;
    half fogFactor : TEXCOORD10;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

struct FxVertInput {
    float3 positionOS;
    float3 positionWS;
    float3 normalOS;
    float3 normalWS;
    float4 tangentOS;
    float3 tangentWS;
    float2 uv;
    float4 uv2;
    float4 uv3;
    half4 vertexColor;
    half4 instColor;
    half4 instData;
    float fxTime;
    float progress;
    float4 custom0;
    float4 custom1;
};

struct FxFragInput {
    float3 positionOS;
    float3 positionWS;
    float4 positionCS;
    float2 screenUV;
    float3 normalOS;
    float3 normalWS;
    float3 tangentWS;
    float2 uv;
    float4 uv2;
    float4 uv3;
    half4 vertexColor;
    half4 instColor;
    half4 instData;
    bool isFrontFace;
    float3 viewDir;
    float fxTime;
    float progress;
    float4 custom0;
    float4 custom1;
};

struct FxPbrSurface {
    half3 albedo;
    half alpha;
    half metallic;
    half smoothness;
    half occlusion;
    half3 emission;
    float3 normalWS;
};

TEXTURE2D(_ShapeTex);
SAMPLER(sampler_ShapeTex);
TEXTURE2D(_ShapeTex2);
SAMPLER(sampler_ShapeTex2);
TEXTURE2D(_FxNoiseAtlasTex);
SAMPLER(sampler_FxNoiseAtlasTex);
TEXTURE2D(_FxFlowmapTex);
SAMPLER(sampler_FxFlowmapTex);

#define FX_STANDARD_MATERIAL_CBUFFER_FIELDS \
    half4 _CoreColor; \
    half4 _MidColor; \
    half4 _EdgeColor; \
    half4 _GroundTint; \
    half4 _AccentCoolColor; \
    half4 _AccentHotColor; \
    half _HdrIntensity; \
    half _Alpha; \
    half _AlphaCutoff; \
    float _FxTime; \
    half _FxProgress; \
    half _FxCharge; \
    float4 _FxChannels; \
    float4 _FxDimensions; \
    float _FloorWorldY; \
    half _FloorFadeHeight; \
    half _UseCustomShape; \
    half _ShapeAccentStrength; \
    half _UseCustomShape2; \
    half _Shape2AccentStrength; \
    float4 _TightUvBounds; \
    float _NoiseScale; \
    float _ScrollSpeedU; \
    float _ScrollSpeed; \
    half _ErosionAmount; \
    float _Softness; \
    float _FlowStrength; \
    float _FlowSpeed; \
    float _DepthFadeDistance; \
    half _ShapeType; \
    half _WipeMode; \
    half _RingRadius; \
    half _RingThickness; \
    float _ConeAngleRad; \
    half _FresnelPower; \
    half _DarkCoreContrast; \
    half _SweepStart; \
    half _SweepEnd; \
    half _SweepSoftness; \
    half _UvClipAxis; \
    half _UvWrapMode; \
    float4 _UvTilingScroll; \
    half _UvSwirlWarp; \
    float4 _CustomParams; \
    half _BillboardMode; \
    float _BillboardRoll; \
    half _CullMode; \
    half _SrcBlend; \
    half _DstBlend; \
    half _ZWrite;

#define FX_LIT_MATERIAL_CBUFFER_FIELDS \
    half _Metallic; \
    half _Smoothness; \
    half _OcclusionStrength; \
    half4 _EmissionColor; \
    half4 _RimColor; \
    half _RimPower; \
    half _RimStrength; \
    half _ReceiveShadows;

#endif
