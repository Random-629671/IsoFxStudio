Shader "FxStudio/Editor/DummyMatte" {
    Properties {
        _BaseColor ("Neutral Matte Color", Color) = (0.46, 0.48, 0.51, 1.0)
        _ShadowTint ("Ambient Shadow Tint", Color) = (0.20, 0.22, 0.25, 1.0)
        _RimColor ("Rim Glow Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _RimStrength ("Rim Light Strength", Range(0.0, 4.0)) = 0.0
        _RimPower ("Rim Fresnel Power", Range(0.5, 6.0)) = 2.6
        _HitFlashColor ("Hit Flash Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _HitFlashAmount ("Hit Flash Amount", Range(0.0, 2.0)) = 0.0
        _StatusTintColor ("Status Tint Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _StatusTintAmount ("Status Tint Amount", Range(0.0, 1.0)) = 0.0
        _StatusMode ("Status Mode (0=Tint, 1=Freeze, 2=Glitch, 3=Armor)", Float) = 0.0
        _StatusTime ("Status Time", Float) = 0.0
        _StatusRimStrength ("Status Rim Strength", Range(0.0, 4.0)) = 0.0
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
            half4 _BaseColor;
            half4 _ShadowTint;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half4 _HitFlashColor;
            half _HitFlashAmount;
            half4 _StatusTintColor;
            half _StatusTintAmount;
            half _StatusMode;
            float _StatusTime;
            half _StatusRimStrength;
        CBUFFER_END
        ENDHLSL

        Pass {
            Name "DummyMatteForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord : TEXCOORD2;
                #endif
            };

            float Hash12(float2 p) {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            Varyings Vert(Attributes input) {
                Varyings output;
                float3 posOS = input.positionOS.xyz;
                if (_StatusTintAmount > 0.001h && _StatusMode >= 1.5h && _StatusMode < 2.5h) {
                    float tBucket = floor(_StatusTime * 16.0);
                    float yBand = floor(posOS.y * 8.0);
                    float chance = Hash12(float2(yBand, tBucket));
                    if (chance > 0.72) {
                        float dir = (Hash12(float2(yBand + 3.0, tBucket)) - 0.5) * 0.14 * (float)_StatusTintAmount;
                        posOS.x += dir;
                    }
                }

                VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    output.shadowCoord = GetShadowCoord(posInputs);
                #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target {
                half3 n = normalize(input.normalWS);
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    float4 shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                half shadowAtten = (half)mainLight.shadowAttenuation;
                half ndotl = saturate(dot(n, mainLight.direction));
                half halfLambert = ndotl * 0.5 + 0.5;
                half upRim = saturate(n.y * 0.5 + 0.5) * 0.22;

                half3 lightTerm = mainLight.color * (halfLambert * 0.85 * lerp(0.32h, 1.0h, shadowAtten));
                half3 diffuse = lerp(_ShadowTint.rgb, _BaseColor.rgb, saturate(halfLambert * lerp(0.55h, 1.0h, shadowAtten) + upRim));
                half3 finalColor = diffuse * (0.45 + lightTerm);

                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                half ndotv = saturate((half)abs(dot(n, viewDir)));
                half rim = pow(1.0h - ndotv, max(_RimPower, 0.5h));

                if (_StatusTintAmount > 0.001h || _StatusRimStrength > 0.001h) {
                    half amount = saturate(_StatusTintAmount);
                    if (_StatusMode >= 0.5h && _StatusMode < 1.5h) {
                        // Freeze crystalline ice shell
                        half crystalBand = smoothstep(0.35h, 0.85h, saturate(abs(n.x) * 0.45h + abs(n.y) * 0.65h + (half)frac(input.positionWS.y * 4.5) * 0.25h));
                        half3 iceBase = _StatusTintColor.rgb * (0.58h + halfLambert * 0.55h);
                        finalColor = lerp(finalColor, iceBase, amount * 0.76h);
                        half iceRim = pow(1.0h - ndotv, 1.8h);
                        finalColor += _StatusTintColor.rgb * (iceRim * _StatusRimStrength + crystalBand * amount * 0.38h);
                    } else if (_StatusMode >= 1.5h && _StatusMode < 2.5h) {
                        // Digital glitch scanlines & chromatic flicker
                        float tStep = floor(_StatusTime * 18.0);
                        float slice = floor(input.positionWS.y * 16.0 + tStep * 0.35);
                        float gate = step(0.55, Hash12(float2(slice, tStep)));
                        half scan = 0.5h + 0.5h * (half)sin(input.positionWS.y * 42.0 - _StatusTime * 22.0);
                        half3 glitchCol = lerp(_StatusTintColor.rgb, half3(1.0h, 0.35h, 0.92h), (half)gate * 0.55h);
                        finalColor = lerp(finalColor, glitchCol * (0.75h + scan * 0.45h), amount * (0.45h + 0.45h * (half)gate));
                        finalColor += glitchCol * (rim * _StatusRimStrength * (0.75h + (half)gate * 0.85h));
                    } else if (_StatusMode >= 2.5h) {
                        // Energy armor Fresnel coat + upward pulse wave
                        half wave = 0.65h + 0.35h * (half)sin(input.positionWS.y * 12.0 - _StatusTime * 5.5);
                        half armorRim = pow(1.0h - ndotv, 1.45h);
                        half3 coatCol = _StatusTintColor.rgb * (0.65h + wave * 0.55h);
                        finalColor = lerp(finalColor, finalColor * 0.65h + coatCol * 0.70h, amount * (0.35h + armorRim * 0.55h));
                        finalColor += _StatusTintColor.rgb * (armorRim * _StatusRimStrength * wave);
                    } else {
                        // General sustained status tint
                        finalColor = lerp(finalColor, _StatusTintColor.rgb * (0.55h + halfLambert * 0.55h), amount * 0.72h);
                        finalColor += _StatusTintColor.rgb * (rim * _StatusRimStrength);
                    }
                }

                if (_HitFlashAmount > 0.001h) {
                    finalColor = lerp(finalColor, _HitFlashColor.rgb * 1.45h, saturate(_HitFlashAmount));
                }

                if (_RimStrength > 0.001h) {
                    finalColor += _RimColor.rgb * (rim * _RimStrength);
                }

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        Pass {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes {
                float4 positionOS : POSITION;
            };

            struct Varyings {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthVert(Attributes input) {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target {
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
