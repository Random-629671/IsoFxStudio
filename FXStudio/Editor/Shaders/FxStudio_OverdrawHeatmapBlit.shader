Shader "FxStudio/Editor/OverdrawHeatmapBlit" {
    Properties {
        _MainTex ("Overdraw Float Buffer", 2D) = "black" {}
        _BudgetMax ("Tier Overdraw Budget Max", Float) = 6.0
        _ChannelMode ("Channel (0=Hard, 1=Soft, 2=Total)", Float) = 0.0
    }

    SubShader {
        Tags {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass {
            Name "OverdrawHeatmapBlit"
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _BudgetMax;
                float _ChannelMode;
            CBUFFER_END

            struct Attributes {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input) {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half3 SrgbToLinearApprox(half3 c) {
                return c * (c * (c * 0.305306011h + 0.682171111h) + 0.012522878h);
            }

            half3 EvaluateOverdrawRampSrgb(float ratio) {
                if (ratio <= 0.25) {
                    return lerp(half3(0.08h, 0.22h, 0.72h), half3(0.10h, 0.78h, 0.85h), (half)(ratio / 0.25));
                }

                if (ratio <= 0.65) {
                    return lerp(half3(0.10h, 0.78h, 0.85h), half3(0.24h, 0.90h, 0.30h), (half)((ratio - 0.25) / 0.40));
                }

                if (ratio <= 1.0) {
                    return lerp(half3(0.24h, 0.90h, 0.30h), half3(1.00h, 0.78h, 0.12h), (half)((ratio - 0.65) / 0.35));
                }

                half over = (half)saturate((ratio - 1.0) * 1.5);
                return lerp(half3(1.00h, 0.22h, 0.12h), half3(1.00h, 0.20h, 0.85h), over);
            }

            half4 Frag(Varyings input) : SV_Target {
                float4 raw = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float layers;
                if (_ChannelMode >= 1.5) {
                    layers = max(0.0, raw.r + raw.g) * 32.0;
                } else if (_ChannelMode >= 0.5) {
                    layers = max(0.0, raw.g) * 32.0;
                } else {
                    layers = max(0.0, raw.r) * 32.0;
                }

                half3 srgbCol;
                if (layers <= 0.25) {
                    srgbCol = half3(0.1098h, 0.1216h, 0.1412h);
                } else {
                    float budgetMax = max(1.0, _BudgetMax);
                    srgbCol = EvaluateOverdrawRampSrgb(layers / budgetMax);
                }

                #if defined(UNITY_COLORSPACE_GAMMA)
                    return half4(srgbCol, 1.0h);
                #else
                    return half4(SrgbToLinearApprox(srgbCol), 1.0h);
                #endif
            }
            ENDHLSL
        }
    }
}
