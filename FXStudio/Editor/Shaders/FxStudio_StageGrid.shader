Shader "FxStudio/Editor/StageGrid" {
    Properties {
        _BaseColor ("Base Floor Color", Color) = (0.050, 0.056, 0.072, 1.0)
        _EdgeFadeColor ("Horizon Blend Color", Color) = (0.035, 0.040, 0.052, 1.0)
        _GridColor ("1m Grid Color", Color) = (0.125, 0.140, 0.175, 1.0)
        _SubGridColor ("0.5m SubGrid Color", Color) = (0.078, 0.088, 0.110, 1.0)
        _AxisColor ("Axis Line Color", Color) = (0.180, 0.205, 0.255, 1.0)
        _RingColor ("Radius Ring Color (1/2/3/5m)", Color) = (0.220, 0.275, 0.360, 1.0)
        _FadeRadius ("Edge Fade Radius", Float) = 11.5

        _FloorReflectivity ("Floor Reflectivity", Range(0.0, 1.0)) = 0.0
        _FloorSmoothness ("Floor Smoothness", Range(0.05, 1.0)) = 0.35
        _GridOpacity ("Grid Opacity", Range(0.0, 1.0)) = 0.38
        _FloorStonePattern ("Floor Stone Pattern", Range(0.0, 1.0)) = 0.0
        _ReceiveShadows ("Receive Realtime Shadows", Range(0.0, 1.0)) = 1.0
        _ArenaCircleRadius ("Arena Circle Radius", Float) = 0.0
        _FxCharge ("FX Charge", Range(0.0, 1.0)) = 0.0
        _FloorChargeColor ("Floor Charge Color", Color) = (0.45, 0.35, 1.0, 1.0)

        _FxBounceColor ("FX Bounce Color", Color) = (0, 0, 0, 0)
        _FxBouncePos ("FX Bounce Pos + Radius", Vector) = (0, 0.75, 0, 3.5)
        _PulseLightPos0 ("Pulse Light Pos 0", Vector) = (0, 1, 0, 4)
        _PulseLightCol0 ("Pulse Light Col 0", Color) = (0, 0, 0, 0)
        _PulseLightPos1 ("Pulse Light Pos 1", Vector) = (0, 1, 0, 4)
        _PulseLightCol1 ("Pulse Light Col 1", Color) = (0, 0, 0, 0)
        _PulseLightPos2 ("Pulse Light Pos 2", Vector) = (0, 1, 0, 4)
        _PulseLightCol2 ("Pulse Light Col 2", Color) = (0, 0, 0, 0)
        _PulseLightPos3 ("Pulse Light Pos 3", Vector) = (0, 1, 0, 4)
        _PulseLightCol3 ("Pulse Light Col 3", Color) = (0, 0, 0, 0)
    }

    SubShader {
        Tags {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass {
            Name "StageGridForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes {
                float4 positionOS : POSITION;
            };

            struct Varyings {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord : TEXCOORD1;
                #endif
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EdgeFadeColor;
                half4 _GridColor;
                half4 _SubGridColor;
                half4 _AxisColor;
                half4 _RingColor;
                float _FadeRadius;

                float _FloorReflectivity;
                float _FloorSmoothness;
                float _GridOpacity;
                float _FloorStonePattern;
                float _ReceiveShadows;
                float _ArenaCircleRadius;
                half _FxCharge;
                half4 _FloorChargeColor;

                half4 _FxBounceColor;
                float4 _FxBouncePos;
                float4 _PulseLightPos0;
                half4 _PulseLightCol0;
                float4 _PulseLightPos1;
                half4 _PulseLightCol1;
                float4 _PulseLightPos2;
                half4 _PulseLightCol2;
                float4 _PulseLightPos3;
                half4 _PulseLightCol3;
            CBUFFER_END

            Varyings Vert(Attributes input) {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    output.shadowCoord = GetShadowCoord(posInputs);
                #endif
                return output;
            }

            float GridLineMask(float2 coord, float thicknessScale) {
                float2 derivative = max(fwidth(coord), float2(1e-5, 1e-5));
                float2 grid = abs(frac(coord - 0.5) - 0.5) / (derivative * thicknessScale);
                float lineDist = min(grid.x, grid.y);
                return 1.0 - saturate(lineDist);
            }

            float CircleRingMask(float dist, float radius, float thicknessScale) {
                float derivative = max(fwidth(dist), 1e-5);
                float d = abs(dist - radius) / (derivative * thicknessScale);
                return 1.0 - saturate(d);
            }

            float Hash21(float2 p) {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 p) {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            half3 EvaluateSlateReflectionFast(
                float3 posWS,
                float3 N,
                float3 V,
                float3 lightPos,
                float lightRange,
                half3 lightCol,
                float specPower,
                float specScale) {
                float3 delta = lightPos - posWS;
                float distSq = dot(delta, delta) + 0.06;
                float invDist = rsqrt(distSq);
                float dist = distSq * invDist;
                float atten = saturate(1.0 - dist / max(lightRange, 0.5));
                atten *= atten;

                float3 L = delta * invDist;
                float NdotL = saturate(dot(N, L));
                float3 H = normalize(L + V);
                float NdotH = saturate(dot(N, H));

                float spec = pow(NdotH, specPower) * specScale;
                float diff = NdotL * 0.20;
                return lightCol * (half)(atten * (diff + spec));
            }

            half3 ApplyFlagstonePattern(half3 baseCol, float2 xz, float edgeFade, float strength) {
                // Running-bond ashlar flagstones (1.25m x 0.85m)
                float2 tileCoord = xz * float2(0.80, 1.18);
                float rowIndex = floor(tileCoord.y);
                float rowStagger = (rowIndex - floor(rowIndex * 0.5) * 2.0) * 0.5;
                float2 cell = float2(tileCoord.x + rowStagger, tileCoord.y);
                float2 tileId = floor(cell);
                float2 tileUv = frac(cell);

                // Anti-aliased mortar joints
                float2 deriv = max(fwidth(cell), float2(1e-4, 1e-4));
                float2 edgeDist = min(tileUv, 1.0 - tileUv);
                float jointWidth = 0.028;
                float2 jointMask2 = 1.0 - smoothstep(jointWidth - deriv * 1.1, jointWidth + deriv * 1.1, edgeDist);
                float mortar = max(jointMask2.x, jointMask2.y);

                // Subtle beveled stone lip adjacent to mortar
                float innerLip = max(
                    1.0 - smoothstep(jointWidth, jointWidth + 0.08, edgeDist.x),
                    1.0 - smoothstep(jointWidth, jointWidth + 0.08, edgeDist.y));
                float bevelDir = ((1.0 - tileUv.y) - 0.5) * 0.045 + (tileUv.x - 0.5) * 0.025;

                // Single-tap per-tile shade variation + distant-faded micro-speckle
                float tileRand = Hash21(tileId) - 0.5;
                float speckleFade = saturate(1.0 - length(xz) * 0.075) * edgeFade;
                float speckle = (Hash21(floor(xz * 24.0)) - 0.5) * 0.07 * speckleFade;

                float slabShade = 1.0 + tileRand * 0.22 + bevelDir * innerLip + speckle;
                half3 stoneCol = baseCol * (half)slabShade;
                half3 mortarCol = baseCol * 0.42h;
                stoneCol = lerp(stoneCol, mortarCol, (half)(mortar * 0.88));
                return lerp(baseCol, stoneCol, (half)strength);
            }

            half4 Frag(Varyings input) : SV_Target {
                float2 xz = input.positionWS.xz;
                float radialDist = length(xz);
                float edgeFade = 1.0 - smoothstep(_FadeRadius * 0.82, _FadeRadius * 1.15, radialDist);

                half3 col = _BaseColor.rgb;
                if (_FloorStonePattern > 0.001) {
                    col = ApplyFlagstonePattern(col, xz, edgeFade, saturate(_FloorStonePattern));
                }

                float subGrid = GridLineMask(xz * 2.0, 1.0) * 0.35;
                float majorGrid = GridLineMask(xz, 1.25) * 0.78;

                float2 axisDeriv = max(fwidth(xz), float2(1e-5, 1e-5));
                float axisX = 1.0 - saturate(abs(xz.y) / (axisDeriv.y * 1.6));
                float axisZ = 1.0 - saturate(abs(xz.x) / (axisDeriv.x * 1.6));
                float axisMask = max(axisX, axisZ);

                float ring1 = CircleRingMask(radialDist, 1.0, 1.45);
                float ring2 = CircleRingMask(radialDist, 2.0, 1.35);
                float ring3 = CircleRingMask(radialDist, 3.0, 1.50);
                float ring5 = CircleRingMask(radialDist, 5.0, 1.65);
                float ringMask = max(max(ring1, ring2), max(ring3, ring5));

                float gridOp = saturate(_GridOpacity);
                col = lerp(col, _SubGridColor.rgb, (half)(subGrid * edgeFade * gridOp));
                col = lerp(col, _GridColor.rgb, (half)(majorGrid * edgeFade * gridOp));
                col = lerp(col, _AxisColor.rgb, (half)(axisMask * 0.55 * edgeFade * gridOp));
                col = lerp(col, _RingColor.rgb, (half)(ringMask * 0.68 * edgeFade * gridOp));

                float centerDot = 1.0 - smoothstep(0.05, 0.10, radialDist);
                float centerOpacity = gridOp > 0.01 ? max(gridOp * 0.65, 0.14) : 0.0;
                col = lerp(col, _RingColor.rgb * 1.08h, (half)(centerDot * centerOpacity * edgeFade));

                if (_ArenaCircleRadius > 0.1) {
                    float outerRing = CircleRingMask(radialDist, _ArenaCircleRadius, 1.45);
                    float innerRing = CircleRingMask(radialDist, _ArenaCircleRadius * 0.965, 1.00);
                    col = lerp(col, _RingColor.rgb * 1.05h, (half)(outerRing * 0.62 * edgeFade));
                    col = lerp(col, _AxisColor.rgb, (half)(innerRing * 0.24 * edgeFade));

                    float outsideArena = smoothstep(_ArenaCircleRadius * 0.98, _FadeRadius * 0.95, radialDist);
                    col *= (half)(1.0 - outsideArena * 0.45);
                }

                // Real-time main light shadow receiving
                if (_ReceiveShadows > 0.001) {
                    #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                        float4 shadowCoord = input.shadowCoord;
                    #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                        float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                    #else
                        float4 shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
                    #endif
                    float mainShadow = MainLightRealtimeShadow(shadowCoord);
                    float shadowFactor = lerp(1.0, lerp(0.20, 1.0, mainShadow), saturate(_ReceiveShadows));
                    col *= (half)shadowFactor;
                }

                if (_FloorReflectivity > 0.001) {
                    // Fast 2-tap roughness & normal variation (replaces 7x ValueNoise2D / 28 hashes per pixel)
                    float nMacro = ValueNoise2D(xz * 1.45) - 0.5;
                    float nMicro = Hash21(floor(xz * 14.0)) - 0.5;
                    float microTilt = nMacro * 0.78 + nMicro * 0.22;
                    float3 N = normalize(float3(nMacro * 0.11, 1.0, (nMacro * 0.08 - nMicro * 0.05)));
                    float3 V = normalize(_WorldSpaceCameraPos - input.positionWS);
                    float localSmooth = clamp(_FloorSmoothness + microTilt * 0.10, 0.08, 0.96);
                    float specPower = exp2(localSmooth * 7.5 + 2.2);
                    float specScale = 0.15 + localSmooth * 0.55;

                    half3 refl = (half3)0.0;
                    if (_PulseLightCol0.a > 0.01h) {
                        refl += EvaluateSlateReflectionFast(input.positionWS, N, V, _PulseLightPos0.xyz, _PulseLightPos0.w, _PulseLightCol0.rgb, specPower, specScale);
                    }
                    if (_PulseLightCol1.a > 0.01h) {
                        refl += EvaluateSlateReflectionFast(input.positionWS, N, V, _PulseLightPos1.xyz, _PulseLightPos1.w, _PulseLightCol1.rgb, specPower, specScale);
                    }
                    if (_PulseLightCol2.a > 0.01h) {
                        refl += EvaluateSlateReflectionFast(input.positionWS, N, V, _PulseLightPos2.xyz, _PulseLightPos2.w, _PulseLightCol2.rgb, specPower, specScale);
                    }
                    if (_PulseLightCol3.a > 0.01h) {
                        refl += EvaluateSlateReflectionFast(input.positionWS, N, V, _PulseLightPos3.xyz, _PulseLightPos3.w, _PulseLightCol3.rgb, specPower, specScale);
                    }
                    if (_FxBounceColor.a > 0.01h) {
                        float bounceSmooth = localSmooth * 0.85;
                        refl += EvaluateSlateReflectionFast(input.positionWS, N, V, _FxBouncePos.xyz, _FxBouncePos.w, _FxBounceColor.rgb, exp2(bounceSmooth * 7.5 + 2.2), 0.15 + bounceSmooth * 0.55);
                    }

                    float fresnel = pow(1.0 - saturate(dot(N, V)), 4.0);
                    refl += _RingColor.rgb * (half)(fresnel * 0.05);
                    if (_FxCharge > 0.001h) {
                        half chargeGlow = _FxCharge * (half)(exp(-radialDist * 0.14) * (0.20 + saturate(nMacro + 0.5) * 0.35 + fresnel * 0.45));
                        refl += _FloorChargeColor.rgb * chargeGlow;
                    }

                    half reflPeak = max(refl.r, max(refl.g, refl.b));
                    refl *= 1.0h / (1.0h + reflPeak * 0.75h);
                    col += refl * (half)(_FloorReflectivity * edgeFade);
                }

                col = lerp(_EdgeFadeColor.rgb, col, (half)edgeFade);
                return half4(col, 1.0);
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
