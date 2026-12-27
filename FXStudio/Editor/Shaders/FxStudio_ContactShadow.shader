Shader "FxStudio/Editor/ContactShadow" {
    Properties {
        _Color ("Shadow Color", Color) = (0.015, 0.02, 0.028, 1)
        _Softness ("Edge Softness", Float) = 1.85
        _Alpha ("Alpha", Float) = 0.62
    }

    SubShader {
        Tags {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-2"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass {
            Name "ContactShadow"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Softness;
                half _Alpha;
            CBUFFER_END

            Varyings Vert(Attributes input) {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = (half4)input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 centered = input.uv * 2.0 - 1.0;
                float dist = length(centered);
                half mask = pow(saturate(1.0h - (half)dist), max(_Softness, 0.05h));
                half alpha = saturate(mask * _Alpha * input.color.a);
                if (alpha <= 0.002h) {
                    discard;
                }

                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
