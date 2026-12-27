#ifndef FXSTUDIO_CUSTOM_STDLIB_HLSL
#define FXSTUDIO_CUSTOM_STDLIB_HLSL

UNITY_INSTANCING_BUFFER_START(FxPerInstance)
    UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceColor)
    UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceData)
UNITY_INSTANCING_BUFFER_END(FxPerInstance)

float3 FxSanitizeRgb(float3 rgb) {
    float3 clean = float3(
        isfinite(rgb.r) ? rgb.r : 0.0,
        isfinite(rgb.g) ? rgb.g : 0.0,
        isfinite(rgb.b) ? rgb.b : 0.0);
    return clamp(clean, float3(0.0, 0.0, 0.0), float3(65000.0, 65000.0, 65000.0));
}

float FxSafePow(float b, float e) {
    return pow(max(b, 1e-4), e);
}

half FxSafePow(half b, half e) {
    return (half)pow(max((float)b, 1e-4), (float)e);
}

float3 FxSafeNormalize(float3 v, float3 fallback) {
    float lenSq = dot(v, v);
    return lenSq > 1e-8 ? v * rsqrt(lenSq) : fallback;
}

float2 FxSafeNormalize(float2 v, float2 fallback) {
    float lenSq = dot(v, v);
    return lenSq > 1e-8 ? v * rsqrt(lenSq) : fallback;
}

bool FxIsAdditiveBlend() {
#if FX_BLEND_IS_AUTO
    return (_DstBlend > 0.5h && _DstBlend < 1.5h);
#else
    return (FX_IS_ADDITIVE != 0);
#endif
}

bool FxIsPremultipliedBlend() {
    return (_SrcBlend > 0.5h && _SrcBlend < 1.5h && _DstBlend > 9.5h && _DstBlend < 10.5h);
}

bool FxIsMultiplyBlend() {
#if FX_BLEND_IS_AUTO
    return (_SrcBlend > 1.5h && _SrcBlend < 2.5h && _DstBlend < 0.5h);
#elif defined(FX_IS_MULTIPLY)
    return (FX_IS_MULTIPLY != 0);
#else
    return (_SrcBlend > 1.5h && _SrcBlend < 2.5h && _DstBlend < 0.5h);
#endif
}

half4 FxComposeBlendOutput(half3 hdrRgb, half mask) {
    half3 c = (half3)FxSanitizeRgb((float3)hdrRgb);
    half m = isfinite((float)mask) ? saturate(mask) : 0.0h;
    if (FxIsAdditiveBlend()) {
        return half4(c * m, 1.0h);
    }
    if (FxIsPremultipliedBlend()) {
        return half4(c * m, m);
    }
    return half4(c, m);
}

half4 FxAdditiveOut(half3 rgb, half mask) {
    return FxComposeBlendOutput(rgb, mask);
}

float FxParticleSeed(FxFragInput i) {
    return i.uv3.z;
}

float2 FxUv01FromCentered(float2 uv) {
    return uv + float2(0.5, 0.5);
}

FxPbrSurface FxInitPbrSurface(half3 albedo, half metallic, half smoothness, half3 emission) {
    FxPbrSurface s;
    s.albedo = (half3)FxSanitizeRgb((float3)albedo);
    s.alpha = 1.0h;
    s.metallic = saturate(metallic);
    s.smoothness = saturate(smoothness);
    s.occlusion = 1.0h;
    s.emission = (half3)FxSanitizeRgb((float3)emission);
    // Zero vector instructs the Lit template to fall back to the resolved mesh/flat worldNormal.
    s.normalWS = float3(0.0, 0.0, 0.0);
    return s;
}

float3 FxLinearSrgbToOklab(float3 c) {
    c = max(c, 0.0);
    float3 lms = float3(
        0.4122214708 * c.r + 0.5363325363 * c.g + 0.0514459929 * c.b,
        0.2119034982 * c.r + 0.6806995451 * c.g + 0.1073969566 * c.b,
        0.0883024619 * c.r + 0.2817188376 * c.g + 0.6299787005 * c.b
    );
    float3 lms_ = step(1e-7, lms) * pow(max(lms, 1e-7), (1.0 / 3.0));
    return float3(
        0.2104542553 * lms_.x + 0.7936177850 * lms_.y - 0.0040720468 * lms_.z,
        1.9779984951 * lms_.x - 2.4285922050 * lms_.y + 0.4505937099 * lms_.z,
        0.0259040371 * lms_.x + 0.7827717662 * lms_.y - 0.8086757660 * lms_.z
    );
}

float3 FxOklabToLinearSrgb(float3 lab) {
    float l_ = lab.x + 0.3963377774 * lab.y + 0.2158037573 * lab.z;
    float m_ = lab.x - 0.1055613458 * lab.y - 0.0638541728 * lab.z;
    float s_ = lab.x - 0.0894841775 * lab.y - 1.2914855480 * lab.z;

    float l = l_ * l_ * l_;
    float m = m_ * m_ * m_;
    float s = s_ * s_ * s_;

    float3 rgb = float3(
         4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
        -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
        -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s
    );
    return max(rgb, 0.0);
}

float3 FxLerpOklabChromaSafe(float3 c0, float3 c1, float t) {
    float3 lab0 = FxLinearSrgbToOklab(c0);
    float3 lab1 = FxLinearSrgbToOklab(c1);
    float C0 = length(lab0.yz);
    float C1 = length(lab1.yz);
    float3 lab;
    if (C0 > 0.015 && C1 > 0.015) {
        float L = lerp(lab0.x, lab1.x, t);
        float C = lerp(C0, C1, t);
        float h0 = atan2(lab0.z, lab0.y);
        float h1 = atan2(lab1.z, lab1.y);
        float dh = h1 - h0;
        const float FX_PI = 3.14159265359;
        if (dh > FX_PI) {
            dh -= 2.0 * FX_PI;
        } else if (dh < -FX_PI) {
            dh += 2.0 * FX_PI;
        }
        float h = h0 + dh * t;
        lab = float3(L, C * cos(h), C * sin(h));
    } else {
        lab = lerp(lab0, lab1, t);
    }
    return FxOklabToLinearSrgb(lab);
}

float FxAntiAliasStep(float edge, float val) {
    float fw = max(fwidth(val), 1e-4);
    return smoothstep(edge - fw, edge + fw, val);
}

float FxAntiAliasBand(float center, float halfWidth, float val) {
    float d = abs(val - center);
    float fw = max(fwidth(val), 1e-4);
    return 1.0 - smoothstep(max(halfWidth - fw, 0.0), halfWidth + fw, d);
}

half4 FxPremulHybrid(half3 darkRgb, half darkAlpha, half3 glowRgb, half glowAdditive) {
    half a = saturate(darkAlpha);
    half3 rgb = (half3)FxSanitizeRgb((float3)darkRgb) * a + (half3)FxSanitizeRgb((float3)glowRgb) * max(glowAdditive, 0.0h);
    return half4(rgb, a);
}

// ---- FxStudio GLSL compatibility layer ----
#define vec2 float2
#define vec3 float3
#define vec4 float4
#define mix(a, b, t) lerp((a), (b), (t))
#define fract(x) frac(x)
#define mod(x, y) ((x) - (y) * floor((x) / (y)))
#define inversesqrt(x) rsqrt(x)
// NOTE: GLSL atan(y, x) -> use atan2(y, x).

// ---- FxStudio helper library ----
float FxFresnel(float3 n, float3 v, float power) {
    float3 safeN = FxSafeNormalize(n, float3(0.0, 1.0, 0.0));
    float3 safeV = FxSafeNormalize(v, float3(0.0, 1.0, 0.0));
    float baseTerm = saturate(1.0 - saturate(abs(dot(safeN, safeV))));
    return baseTerm > 1e-6 ? FxSafePow(baseTerm, max(power, 1e-4)) : 0.0;
}

float FxHash21(float2 p) {
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float FxValueNoise(float2 p) {
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(FxHash21(i), FxHash21(i + float2(1, 0)), u.x),
        lerp(FxHash21(i + float2(0, 1)), FxHash21(i + float2(1, 1)), u.x),
        u.y);
}

float FxFbm4(float2 p) {
    float s = 0.0;
    float a = 0.5;
    [unroll]
    for (int k = 0; k < 4; k++) {
        s += a * FxValueNoise(p);
        p = p * 2.03 + 17.1;
        a *= 0.5;
    }
    return s;
}

float FxRemap01(float x, float a, float b) {
    return saturate((x - a) / max(b - a, 1e-5));
}

float2 FxRotate2D(float2 p, float ang) {
    float s = sin(ang);
    float c = cos(ang);
    return float2(c * p.x - s * p.y, s * p.x + c * p.y);
}

float FxPolarAngle01(float2 p) {
    return atan2(p.y, p.x) * 0.15915494 + 0.5;
}

float FxAngleDelta01(float a, float b) {
    return frac(a - b + 0.5) - 0.5;
}

float FxPolarNoise(float2 p, float radialScale, float angularFreq, float angleOffset) {
    float r = length(p);
    float ang = atan2(p.y, p.x) + angleOffset;
    float freq = max(angularFreq, 0.5);
    return FxValueNoise(float2(cos(ang), sin(ang)) * freq + float2(r * radialScale, r * radialScale * 0.73));
}

float FxFbmPolar(float2 p, float radialScale, float angularFreq, float angleOffset) {
    float s = 0.0;
    float a = 0.5;
    float rScale = radialScale;
    float aFreq = angularFreq;
    float aOff = angleOffset;
    [unroll]
    for (int k = 0; k < 4; k++) {
        s += a * FxPolarNoise(p, rScale, aFreq, aOff);
        rScale *= 2.03;
        aFreq *= 2.0;
        aOff += 1.37;
        a *= 0.5;
    }
    return s;
}

float FxRingMask(float r, float radius, float width, float softness) {
    return 1.0 - smoothstep(width * 0.5, width * 0.5 + max(softness, 1e-4), abs(r - radius));
}

float FxSoftClamp(float x, float knee) {
    float k = max(knee, 1e-4);
    float v = max(x, 0.0);
    float excess = max(v - k, 0.0);
    return min(v, k) + excess / (1.0 + excess / k);
}

half3 FxPreserveHueHdr(half3 rgb, half knee) {
    half3 safeRgb = (half3)FxSanitizeRgb((float3)rgb);
    float peak = (float)max(safeRgb.r, max(safeRgb.g, safeRgb.b));
    if (peak <= 1e-5) {
        return safeRgb;
    }
    float compressed = FxSoftClamp(peak, (float)knee);
    return safeRgb * (half)(compressed / peak);
}

float FxHollowRim(float3 n, float3 v, float edgeLow, float edgeHigh, float coreKeep) {
    float3 safeN = FxSafeNormalize(n, float3(0.0, 1.0, 0.0));
    float3 safeV = FxSafeNormalize(v, float3(0.0, 1.0, 0.0));
    float ndotv = saturate(abs(dot(safeN, safeV)));
    float rim = smoothstep(edgeLow, max(edgeHigh, edgeLow + 1e-4), 1.0 - ndotv);
    return lerp(saturate(coreKeep), 1.0, rim);
}

float FxSdEquilateralTriangle(float2 p, float r) {
    const float k = 1.73205080757;
    float safeR = max(r, 1e-5);
    p.x = abs(p.x) - safeR;
    p.y = p.y + safeR / k;
    if (p.x + k * p.y > 0.0) {
        p = float2(p.x - k * p.y, -k * p.x - p.y) * 0.5;
    }
    p.x -= clamp(p.x, -2.0 * safeR, 0.0);
    return -length(p) * sign(p.y);
}

float FxSdBox(float2 p, float2 b) {
    float2 d = abs(p) - max(b, float2(1e-5, 1e-5));
    return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
}

float FxSdHexagram(float2 p, float r) {
    const float4 k = float4(-0.5, 0.8660254038, 0.5773502692, 1.7320508076);
    float s = max(r, 1e-5) * 0.5;
    p = abs(p);
    p -= 2.0 * min(dot(k.xy, p), 0.0) * k.xy;
    p -= 2.0 * min(dot(k.yx, p), 0.0) * k.yx;
    p -= float2(clamp(p.x, s * k.z, s * k.w), s);
    return length(p) * sign(p.y);
}

float FxSdRegularPolygon(float2 p, float r, float n) {
    float safeR = max(r, 1e-5);
    float lenSq = dot(p, p);
    if (lenSq < 1e-10) {
        return -safeR;
    }
    float sides = max(n, 3.0);
    float a = atan2(p.y, p.x) + 3.14159265;
    float seg = 6.28318530 / sides;
    return cos(floor(0.5 + a / seg) * seg - a) * sqrt(lenSq) - safeR;
}

float2 FxDissolveEdge(float noiseVal, float dissolve01, float width) {
    float w = max(width, 0.005);
    float d = saturate(dissolve01);
    float threshold = lerp(-w, 1.0 + w, d);
    float feather = min(w * 0.35, 0.04);
    float alphaMask = smoothstep(threshold - feather, threshold + feather, noiseVal);
    float hotEdgeMask = smoothstep(threshold - w, threshold, noiseVal) * (1.0 - smoothstep(threshold, threshold + w * 1.15, noiseVal));
    float activeBand = smoothstep(0.0, 0.02, d) * (1.0 - smoothstep(0.98, 1.0, d));
    return float2(alphaMask, saturate(hotEdgeMask * activeBand));
}

float3 FxExpandBillboardClamped(
    float3 worldPos,
    float2 quadCornerUV,
    float worldSize,
    float minScreenFrac,
    float maxScreenFrac) {
    if (worldSize <= 1e-5) {
        return worldPos;
    }

    float3 posVS = TransformWorldToView(worldPos);
    float projY = max(abs(UNITY_MATRIX_P[1][1]), 0.05);
    float viewHeightWorld = IsPerspectiveProjection()
        ? (2.0 * max(-posVS.z, 0.25)) / projY
        : (2.0 / projY);
    float minSize = viewHeightWorld * max(minScreenFrac, 0.0);
    float maxSize = viewHeightWorld * max(maxScreenFrac, minScreenFrac);
    float safeSize = clamp(worldSize, minSize, maxSize);
    float3 camRightWS = UNITY_MATRIX_V[0].xyz;
    float3 camUpWS = UNITY_MATRIX_V[1].xyz;
    return worldPos + camRightWS * (quadCornerUV.x * safeSize) + camUpWS * (quadCornerUV.y * safeSize);
}

#if FX_REQUIRE_DEPTH
float FxSampleSceneDepthRaw(float2 screenUV) {
    return SampleSceneDepth(screenUV);
}

float FxSampleSceneEyeDepth(float2 screenUV) {
    float rawDepth = SampleSceneDepth(screenUV);
    return IsPerspectiveProjection() ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
}

half FxSoftDepthFade(float2 screenUV, float4 positionCS, float fadeDistance) {
    if (fadeDistance <= 0.001) {
        return 1.0h;
    }
    float rawDepth = SampleSceneDepth(screenUV);
    #if defined(UNITY_REVERSED_Z)
        if (rawDepth <= 0.00001) {
            return 1.0h;
        }
    #else
        if (rawDepth <= 0.00001 || rawDepth >= 0.99999) {
            return 1.0h;
        }
    #endif
    bool persp = IsPerspectiveProjection();
    float sceneEye = persp ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
    float fragEye = persp ? LinearEyeDepth(positionCS.z, _ZBufferParams) : LinearDepthToEyeDepth(positionCS.z);
    return saturate((half)((sceneEye - fragEye) / fadeDistance));
}
#endif

#if FX_REQUIRE_OPAQUE
half3 FxSampleSceneColor(float2 screenUV) {
    return SampleSceneColor(clamp(screenUV, float2(0.001, 0.001), float2(0.999, 0.999)));
}
#endif

void FxTransformVertexPositionAndBasis(
    float3 posOS,
    float3 safeNormalOS,
    float4 tangentOS,
    out float3 posWS,
    out float4 posCS,
    out float3 normalWS,
    out float3 safeTangentWS) {
    if (_BillboardMode > 0.5h) {
        float4x4 objToWorld = GetObjectToWorldMatrix();
        float3 objOriginWS = float3(objToWorld[0][3], objToWorld[1][3], objToWorld[2][3]);
        float3 mCol0 = float3(objToWorld[0][0], objToWorld[1][0], objToWorld[2][0]);
        float3 mCol1 = float3(objToWorld[0][1], objToWorld[1][1], objToWorld[2][1]);
        float3 mCol2 = float3(objToWorld[0][2], objToWorld[1][2], objToWorld[2][2]);
        float3 objScale = float3(length(mCol0), length(mCol1), length(mCol2));

        float bx = posOS.x * objScale.x;
        float by = (_BillboardMode > 1.5h ? posOS.z * objScale.z : posOS.y * objScale.y);
        float bz = (_BillboardMode > 1.5h ? posOS.y * objScale.y : posOS.z * objScale.z);

        float sRoll = sin(_BillboardRoll);
        float cRoll = cos(_BillboardRoll);
        float rx = bx * cRoll - by * sRoll;
        float ry = bx * sRoll + by * cRoll;

        float3 camRightWS = FxSafeNormalize(UNITY_MATRIX_V[0].xyz, float3(1.0, 0.0, 0.0));
        float3 camUpWS = FxSafeNormalize(UNITY_MATRIX_V[1].xyz, float3(0.0, 1.0, 0.0));
        float3 camBackWS = FxSafeNormalize(UNITY_MATRIX_V[2].xyz, float3(0.0, 0.0, 1.0));

        posWS = objOriginWS + camRightWS * rx + camUpWS * ry + camBackWS * bz;
        posCS = TransformWorldToHClip(posWS);
        normalWS = camBackWS;
        safeTangentWS = camRightWS * cRoll + camUpWS * sRoll;
    } else {
        VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
        posCS = posInputs.positionCS;
        posWS = posInputs.positionWS;
        normalWS = TransformObjectToWorldNormal(safeNormalOS);
        safeTangentWS = FxSafeNormalize(TransformObjectToWorldDir(tangentOS.xyz), float3(1.0, 0.0, 0.0));
    }
}

#endif
