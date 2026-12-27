Shader "FxStudio/Editor/MeshDiagnostic" {
    Properties {
        _DiagnosticMode ("Diagnostic Mode (0=NormalSpace, 1=Silhouette, 2=ShadedPreview)", Float) = 0
        _CoreColor ("Core Color", Color) = (1, 0.95, 0.85, 1)
        _MidColor ("Mid Color", Color) = (0.35, 0.72, 1, 1)
        _EdgeColor ("Edge Color", Color) = (0.12, 0.25, 0.55, 1)
        _FresnelPower ("Fresnel Power", Float) = 1.55
    }

    SubShader {
        Tags {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _DiagnosticMode;
            half4 _CoreColor;
            half4 _MidColor;
            half4 _EdgeColor;
            float _FresnelPower;
        CBUFFER_END
        ENDHLSL

        Pass {
            Name "DiagnosticFront"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN) {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                if (_DiagnosticMode > 1.5) {
                    float lenSq = dot(IN.normalWS, IN.normalWS);
                    float3 n = lenSq >= 1e-6 ? IN.normalWS * rsqrt(lenSq) : float3(0.0, 1.0, 0.0);
                    float3 toCam = _WorldSpaceCameraPos.xyz - IN.positionWS;
                    float toCamLenSq = dot(toCam, toCam);
                    float3 viewDir = toCamLenSq >= 1e-6 ? toCam * rsqrt(toCamLenSq) : float3(0.0, 0.0, 1.0);
                    float ndotv = saturate(dot(n, viewDir));
                    float keyNdotL = saturate(dot(n, normalize(float3(0.45, 0.78, -0.42))) * 0.5 + 0.5);
                    float fresnel = pow(max(1.0 - ndotv, 1e-4), max(_FresnelPower, 0.25));
                    half3 body = lerp(_EdgeColor.rgb, _MidColor.rgb, (half)saturate(keyNdotL * 0.72 + ndotv * 0.28));
                    half3 shaded = lerp(body, _CoreColor.rgb, (half)saturate(fresnel * 0.45 + pow(max(keyNdotL, 1e-4), 3.0) * 0.35));
                    return half4(shaded, 1.0h);
                }

                if (_DiagnosticMode > 0.5) {
                    return half4(1.0h, 1.0h, 1.0h, 1.0h);
                }

                float lenSq = dot(IN.normalWS, IN.normalWS);
                if (lenSq < 1e-6) {
                    return half4(1.0h, 0.0h, 1.0h, 1.0h);
                }

                float3 n = IN.normalWS * rsqrt(lenSq);
                return half4((half3)(n * 0.5 + 0.5), 1.0h);
            }
            ENDHLSL
        }

        Pass {
            Name "DiagnosticBackface"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vertBack
            #pragma fragment fragBack
            #pragma multi_compile_instancing

            struct Attributes {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vertBack(Attributes IN) {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 fragBack(Varyings IN) : SV_Target {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                if (_DiagnosticMode > 1.5) {
                    return half4(_EdgeColor.rgb * 0.55h, 1.0h);
                }

                if (_DiagnosticMode > 0.5) {
                    return half4(1.0h, 1.0h, 1.0h, 1.0h);
                }

                float lenSq = dot(IN.normalWS, IN.normalWS);
                float3 n = lenSq >= 1e-6 ? IN.normalWS * rsqrt(lenSq) : float3(0.0, 1.0, 0.0);
                half3 normalRgb = (half3)(n * 0.5 + 0.5);
                half3 invertedFlag = half3(0.95h, 0.10h, 0.35h);
                return half4(lerp(normalRgb, invertedFlag, 0.65h), 1.0h);
            }
            ENDHLSL
        }
    }
}
