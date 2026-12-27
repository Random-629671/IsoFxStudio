# 04 — Custom HLSL Bundles, Lit PBR, Refraction & Scripting

## 1. Multi-Shader Bundle (`<FxClassName>.fxshaders.hlsl`)
Prefer a single `<FxClassName>.fxshaders.hlsl` bundle inside `Definitions/<FxClassName>/` over many tiny separate shader files:
- Start shared helpers and explicit color uniforms with `// @SharedCommon`.
- Separate each shader with `// @Shader <SnippetName>` and bind in C# via `.CustomShader("<SnippetName>", BlendModeKind.<Mode>)`.
- Single `*.fxshader.hlsl` files are also supported (with `// @Include Common.hlsl` if sharing helpers).
- **Explicit Colors Only:** Always declare `// @Uniform color uMyColor = (r, g, b, a)` and sync them from C# via `bp.SetSharedColors(...)` / `bp.SetUniformColor(...)`.

### Common Directives
- `// @Lighting Lit` + `// @SurfaceMode PBR` + `// @FlatShading On` — enables URP lighting, real-time shadows, `PulseLight` response, and SH ambient.
- `// @Blend Additive | AlphaBlend | Premultiplied | Multiply | Opaque | Auto`
- `// @Cull Back | Off | Front | Auto` — use `Back` on closed additive 3D shells; `Off` on flat 2D decals/particles/ribbons.
- `// @ZWrite On | Off | Auto` — `On` for opaque PBR meshes; `Off` for transparent VFX.
- `// @AlphaMode Auto | Manual` — `Auto` multiplies track alpha automatically (do not multiply `_Alpha` manually).
- `// @VertexColor Auto | Manual` — `Auto` multiplies vertex color automatically; declare `Manual` when reading `i.vertexColor` as height/region data.
- `// @FloorClip Hard | Soft:<meters>` — fades cleanly above `_FloorWorldY`.
- `// @RequireDepth On` — unlocks `FxSoftDepthFade(i.screenUV, i.positionCS, dist)`.
- `// @RequireOpaque On` — unlocks `FxSampleSceneColor(screenUV)`.

---

## 2. Valid V2 Shader Recipes

### A. Lit PBR Solid Prop (Rocks, Debris, Shards, Metal)
```hlsl
// @Shader BasaltCraterPbr
// @Lighting Lit
// @SurfaceMode PBR
// @FlatShading On
// @Cull Back
// @ZWrite On
// @VertexColor Manual
// @Uniform color uStoneDark = (0.11, 0.11, 0.13, 1.0)
// @Uniform color uStoneLight = (0.31, 0.29, 0.28, 1.0)
// @Uniform color uMagmaHot = (1.0, 0.60, 0.14, 1.0)
// @Uniform float uMagmaGlow = 2.2

void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) {
    half h = saturate(i.vertexColor.r);
    float grain = FxFbm4(i.positionOS.xz * 7.5 + i.positionOS.y * 5.0);
    half3 albedo = lerp(uStoneDark.rgb, uStoneLight.rgb, saturate((half)(h * 0.72 + grain * 0.28)));

    float vein = (1.0 - smoothstep(0.02, 0.14, abs(grain - 0.48))) * (1.0 - smoothstep(0.05, 0.62, h));
    float heatLife = saturate(1.0 - smoothstep(0.18, 0.90, i.progress));
    half3 emission = uMagmaHot.rgb * (half)(vein * heatLife * uMagmaGlow);

    s = FxInitPbrSurface(albedo, 0.06h, lerp(0.12h, 0.28h, (half)grain), emission);
    s.occlusion = lerp(0.45h, 1.0h, h);
}
```

### B. Soft Depth Dust / Spark Particle (`i.uv2` Streams + `@RequireDepth On`)
When an `Emitter` uses `.CustomShader(...)`, `i.uv2` supplies `x = AgePercent`, `yz = StableRandomXY`, `w = Speed`:
```hlsl
// @Shader SoftDust
// @Blend AlphaBlend
// @Cull Off
// @ZWrite Off
// @FloorClip Soft:0.25
// @RequireDepth On
// @DarkCoreContrast Off
// @AlphaMode Auto
// @Uniform color uDustLight = (0.56, 0.49, 0.43, 1.0)
// @Uniform color uDustDark = (0.21, 0.18, 0.17, 1.0)

half4 EvaluateCustomFx(FxFragInput i) {
    float2 p = i.uv * 2.0 - 1.0;
    float r = length(p);
    if (r > 0.99) discard;

    half4 shapeS = SAMPLE_TEXTURE2D(_ShapeTex, sampler_ShapeTex, i.uv);
    float baseDisc = 1.0 - smoothstep(0.28, 0.95, r);
    float maskShape = lerp(baseDisc, shapeS.r * baseDisc, _UseCustomShape);

    float age = saturate(i.uv2.x);
    float seed = FxParticleSeed(i);
    float n = FxFbm4(FxRotate2D(p, seed * 6.283) * 2.3 + float2(seed * 7.1, age * 1.4));
    float erode = smoothstep(lerp(0.12, 0.62, age), lerp(0.52, 0.92, age), maskShape * 0.72 + n * 0.56);
    float softDepth = FxSoftDepthFade(i.screenUV, i.positionCS, max(_DepthFadeDistance, 0.35));
    float env = smoothstep(0.0, 0.14, age) * FxSafePow(1.0 - age, 1.35);

    half3 col = lerp(uDustDark.rgb, uDustLight.rgb, (half)saturate(p.y * 0.55 + 0.58));
    return FxComposeBlendOutput(col, saturate((half)(erode * softDepth * env * 0.72)));
}
```

### C. Screen-Space Refraction (`// @RequireOpaque On`)
```hlsl
// @Shader ShockRefract
// @Blend AlphaBlend
// @Cull Off
// @ZWrite Off
// @FloorClip Hard
// @RequireOpaque On
// @DarkCoreContrast Off
// @AlphaMode Auto
// @Uniform color uRimColor = (0.72, 0.88, 1.0, 1.0)
// @Uniform float uRefractStrength = 0.045

half4 EvaluateCustomFx(FxFragInput i) {
    float2 p = i.uv * 2.0 - 1.0;
    float r = length(p);
    float ring = FxRingMask(r, lerp(0.18, 0.88, saturate(i.progress)), 0.12, 0.05);
    float2 dir = r > 1e-4 ? (p / r) : float2(0.0, 0.0);

    float2 uvOffset = dir * (uRefractStrength * ring * (1.0 - saturate(i.progress) * 0.5));
    half3 sceneCol = FxSampleSceneColor(clamp(i.screenUV + uvOffset, 0.001, 0.999));
    half3 rgb = sceneCol + uRimColor.rgb * (half)(ring * 0.35);
    return FxComposeBlendOutput(rgb, saturate((half)ring));
}
```

### D. Hollow Fresnel Shell / Pillar (`// @Cull Back` + `FxHollowRim`)
```hlsl
// @Shader EnergyDome
// @Blend Additive
// @Cull Back
// @ZWrite Off
// @FloorClip Soft:0.12
// @DarkCoreContrast Off
// @AlphaMode Auto
// @Uniform color uOuterColor = (0.48, 0.76, 1.0, 1.0)
// @Uniform color uHotColor = (1.0, 0.92, 0.76, 1.0)
// @Uniform float uIntensity = 1.6

half4 EvaluateCustomFx(FxFragInput i) {
    float t = saturate(i.progress);
    float h = saturate(i.uv.y);
    float rim = FxHollowRim(i.normalWS, i.viewDir, 0.12, 0.88, 0.35);
    float n = FxFbm4(float2(i.uv.x * 6.0, h * 3.0 - t * 2.5));
    float env = smoothstep(0.0, 0.10, t) * FxSafePow(1.0 - t, 1.35);

    half mask = saturate((half)((rim * (0.65 + n * 0.55)) * smoothstep(0.02, 0.14, h) * env));
    half3 col = lerp(uOuterColor.rgb, uHotColor.rgb, (half)(rim * 0.45 * (1.0 - t)));
    return FxComposeBlendOutput(FxPreserveHueHdr(col * (half)uIntensity, 2.2h), mask);
}
```

### E. Eroded Ribbon, Slash & Beam (`_SweepStart` / `_SweepEnd` & `_FxFlowmapTex`)
```hlsl
// @Shader EnergySlash
// @Blend Additive
// @Cull Off
// @ZWrite Off
// @AlphaMode Auto
// @Uniform color uEdgeColor = (0.95, 0.35, 0.08, 1.0)
// @Uniform color uCoreColor = (1.0, 0.94, 0.78, 1.0)
// @Uniform float uCoreSharpness = 2.2

half4 EvaluateCustomFx(FxFragInput i) {
    float2 flow = SAMPLE_TEXTURE2D(_FxFlowmapTex, sampler_FxFlowmapTex, i.uv * 2.0 - float2(i.fxTime, 0.0)).rg * 2.0 - 1.0;
    float2 warpedUv = i.uv + flow * 0.06;
    float n = FxFbm4(float2(warpedUv.x * max(_NoiseScale, 1.0) - i.fxTime * _ScrollSpeed, warpedUv.y * 3.0));

    half sSoft = max(_SweepSoftness, 0.01h);
    half sweepMask = smoothstep(_SweepStart - sSoft, _SweepStart + sSoft, (half)i.uv.x) *
                     (1.0h - smoothstep(_SweepEnd - sSoft, _SweepEnd + 0.01h, (half)i.uv.x));
    float crossProfile = sin(saturate(i.uv.y) * 3.14159265);
    float core = FxSafePow(crossProfile, uCoreSharpness);
    float eroded = smoothstep(_ErosionAmount, _ErosionAmount + 0.35, n * crossProfile);

    half3 col = lerp(uEdgeColor.rgb, uCoreColor.rgb, (half)saturate(core));
    return FxComposeBlendOutput(FxPreserveHueHdr(col * 1.8h, 2.3h), saturate((half)eroded * sweepMask));
}
```

---

## 3. Uniforms, Cross-Track Charge, Scripting & Juice
- **Uniforms (`<= 32` per shader):** Sync globally with `bp.SetSharedColors(...)`, `bp.SetUniform*`, or per-track with `bp.SetTrackUniform*` (`float`, `float2`, `float3`, `float4`, `color`, `int`).
- **Imperative Zero-GC Scripting (`IFxScriptedFx`):** Cache `static readonly FxUniform` handles and write values inside `EvaluateScript(FxScriptContext ctx)` using `FxEase` and `FxPhaseClock` (stateless & scrub-safe).
- **Cross-Track Charge & `OnItemImpact`:** Drive `_FxCharge`, bloom, shockwaves, sparks, lights, and camera shake via `bp.SetChannelCurve(FxChannelId.Charge, ...)`, `bp.BindChargeToBloom(...)`, and `MeshArrayBuilder.OnItemImpact(...)`.
- **Optical Punch & Shells:** Use `ActCueBuilder.OpticalPunch(...)` / `.OpticalBloom(...)` for camera-space hit punch. Add `.AddOuterShell(...)` or `.PulseEcho(...)` on `ShieldBuilder`, `Mesh3DBuilder`, or `BoundMeshShellBuilder`.
- **Mesh-Bound FX:** Use `bp.AddBoundMeshShell(name)` and trigger via `IsoFx.PlayOnRenderer<TFx>(targetRenderer)` or `IsoFx.PlayAfterimage<TFx>(skinnedMeshRenderer)`.
