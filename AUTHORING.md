# FxStudio — Custom-Shader-First Authoring Guide (`AUTHORING.md`)

Technical reference for authoring isometric Unity VFX directly inside `Assets/External/FxStudio/Definitions/<FxClassName>/` using the C# DSL, single-bundle HLSL shaders (`*.fxshaders.hlsl`), Lit PBR solid meshes, deformable procedural 3D geometry, runtime pooling (`IsoFx`), and prefab baking (`IsoFxPrefabBaker`).

---

## 1. Per-FX Folder Architecture (`Definitions/<FxClassName>/`)

Every effect lives in a self-contained folder under `Assets/External/FxStudio/Definitions/<FxClassName>/`. There is no `Shared/` shader folder and no built-in default color palette — each effect owns its own explicit colors, shaders, meshes, and textures.

```text
Assets/External/FxStudio/Definitions/<FxClassName>/
├── <FxClassName>.cs                  # Main class inheriting FxDefinitionBase (+ optional ISimulatedFx / IFxScriptedFx)
├── <FxClassName>.Meshes.cs           # (Optional) Partial class for custom 3D meshes / 2D shapes
├── <FxClassName>.fxshaders.hlsl      # Preferred single-file shader bundle (// @SharedCommon + // @Shader <Name>)
├── Common.hlsl                       # (Optional) Extra local HLSL helpers included via // @Include Common.hlsl
├── IndividualPass.fxshader.hlsl      # (Optional) Standalone shader snippet if not using a bundle
├── sigil.svg                         # (Optional) Vector SVG compiled to <FxClassName>.Generated.cs
└── Generated/                        # Auto-generated URP .shader assets (do not edit manually)
```

### Authoring Workflow via MCP
1. `inspect_api_and_catalog(section="builders,shaders,meshes,shapes")` — inspect current DSL signatures (skip `section="budgets"` during initial creative design).
2. `scaffold_fx(name: "AstralSealBurst", category: "GroundAoe", templateType: "GroundAoe")` — creates the folder, starter `.cs`, and compiled starter shader bundle (`DefaultPalette => null`).
3. `write_fx_assets_batch(fxClassName: "AstralSealBurstFx", files: [...])` — atomically writes C#, `.fxshaders.hlsl`, `Common.hlsl`, and `.svg` with a **single** shader compile and `AssetDatabase.Refresh`.
4. `live_update_uniforms(...)` — tweak float, color, or vector uniforms on the mounted preview instance with zero domain reload.
5. `compile_and_audit(fxId, detail: "compact")` or `get_fx_status(fxId, includeSimMetrics: true, detail: "compact")` — run static, custom-asset, mesh-sanity, and 60Hz simulation checks with compact JSON output.
6. Visually inspect via `captureTimelineStrip`, `captureAtFrame`, `captureAct`, and `capture_custom_shapes`.

---

## 2. Shader Bundles (`*.fxshaders.hlsl`), Lit PBR & `FxFragInput`

### 2.1. Preferred Single-File Bundle Format
Put shared helpers and explicit color uniforms under `// @SharedCommon`, then declare each pass with `// @Shader <SnippetName>` and bind from C# via `.CustomShader("<SnippetName>", BlendModeKind.<Mode>)`:

```hlsl
// @SharedCommon
// @Uniform color uPrimaryColor = (0.35, 0.72, 1.0, 1.0)
// @Uniform color uCoreColor    = (1.0, 0.96, 0.85, 1.0)

half3 EvalEnergyTint(half heat) {
    return lerp(uPrimaryColor.rgb, uCoreColor.rgb, saturate(heat));
}

// @Shader SealDecal
// @Blend Additive
// @Cull Off
// @ZWrite Off
// @AlphaMode Auto
// @Uniform float uRingSharpness = 0.05
// @Uniform float uRuneSpin      = 0.85

half4 EvaluateCustomFx(FxFragInput i) {
    float2 p = i.uv * 2.0 - 1.0;
    float r = length(p);
    float outerClip = 1.0 - smoothstep(0.92, 0.99, r);

    float2 rotP = FxRotate2D(p, i.fxTime * uRuneSpin);
    float ang = FxPolarAngle01(rotP);
    float outerRing = FxRingMask(r, 0.80, uRingSharpness, max(_Softness, 0.02));
    float innerRing = FxRingMask(r, 0.44, uRingSharpness * 0.75, max(_Softness, 0.02));
    float spokes = smoothstep(0.65, 0.95, sin(ang * 6.2831853 * 8.0)) * FxRingMask(r, 0.62, 0.24, 0.04);

    half mask = saturate((half)(outerRing + innerRing * 0.85 + spokes * 0.55));
    if (_UseCustomShape > 0.5h) {
        half4 s1 = SAMPLE_TEXTURE2D(_ShapeTex, sampler_ShapeTex, i.uv);
        mask = saturate(s1.r * (0.4h + mask * 0.8h));
    }

    half3 col = EvalEnergyTint(mask) * max(_HdrIntensity, 1.0h);
    return FxComposeBlendOutput(FxPreserveHueHdr(col, 2.3h), saturate(mask * (half)outerClip));
}
```

### 2.2. Lit PBR Shaders for Solid 3D Geometry
Use real URP PBR lighting and shadows for rocks, debris, shards, crystals, and metal so they ground naturally with `PulseLight` and stage shadows (especially under `FxPreviewStage.MatteStoneArena` or `CinematicArena`):

```hlsl
// @Shader BasaltRockPbr
// @Lighting Lit
// @SurfaceMode PBR
// @FlatShading On
// @Cull Back
// @ZWrite On
// @VertexColor Manual
// @Uniform color uStoneDark  = (0.11, 0.11, 0.13, 1.0)
// @Uniform color uStoneLight = (0.31, 0.29, 0.28, 1.0)
// @Uniform color uVeinHot    = (1.0, 0.62, 0.16, 1.0)
// @Uniform float uVeinGlow   = 2.2

void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) {
    half h = saturate(i.vertexColor.r);
    float grain = FxFbm4(i.positionOS.xz * 7.5 + i.positionOS.y * 5.0);
    half3 albedo = lerp(uStoneDark.rgb, uStoneLight.rgb, saturate((half)(h * 0.72 + grain * 0.28)));

    float vein = (1.0 - smoothstep(0.02, 0.14, abs(grain - 0.48))) * (1.0 - smoothstep(0.05, 0.62, h));
    float heatLife = saturate(1.0 - smoothstep(0.18, 0.90, i.progress));
    half3 emission = uVeinHot.rgb * (half)(vein * heatLife * uVeinGlow);

    s = FxInitPbrSurface(albedo, 0.06h, lerp(0.12h, 0.28h, (half)grain), emission);
    s.occlusion = lerp(0.45h, 1.0h, h);
}
```

Pair with `.Shadows(true, true)` on the C# `Mesh3D`, `MeshArray`, or `Emitter` track.

### 2.3. `FxFragInput` Fields

| Field | Type | Description |
| :--- | :--- | :--- |
| `i.positionOS` / `i.positionWS` | `float3` | Object-space and world-space positions. |
| `i.positionCS` / `i.screenUV` | `float4` / `float2` | Clip-space position and normalized screen UV `[0..1]`. |
| `i.normalOS` / `i.normalWS` / `i.tangentWS` | `float3` | Normalized object/world normals and world tangent. |
| `i.uv` | `float2` | Primary `TEXCOORD0` UV `[0..1]`. |
| `i.uv2` | `float4` | `TEXCOORD1`: on particle emitters using `.CustomShader(...)`, automatically provides `x = AgePercent [0..1]`, `yz = StableRandomXY [0..1]`, `w = Speed`. |
| `i.uv3` | `float4` | Optional extra UV stream. |
| `i.vertexColor` | `half4` | Vertex color (`COLOR`) — e.g. height/region baked by `.BakeHeightVertexColor()` or `RawMesh`. **Never use `i.color`.** |
| `i.instColor` / `i.instData` | `half4` | Per-instance data for `MeshArray` (`instData.x = progress`, `instData.y = hasPerItemColor`, `instData.w = isArrayInstance`). |
| `i.isFrontFace` | `bool` | `true` for front faces (`SV_IsFrontFace`). |
| `i.viewDir` | `float3` | Normalized view direction from surface toward camera. **Never use `i.viewDirWS`.** |
| `i.fxTime` / `i.progress` | `float` | Elapsed effect time (seconds) and normalized progress `[0..1]`. |
| `i.custom0` / `i.custom1` | `float4` | Custom interpolators written in `EvaluateCustomFxVert(inout FxVertInput v)`. |

### 2.4. Key Header Directives (`// @...`)

| Directive | Values | Notes |
| :--- | :--- | :--- |
| `@SharedCommon` / `@Shader <Name>` | Bundle delimiters | Split multiple shaders in one `.fxshaders.hlsl` file. |
| `@Include` | `// @Include Common.hlsl` | Include local helper file from the same FX folder. |
| `@Lighting` / `@SurfaceMode` / `@FlatShading` | `Lit` / `PBR` / `On\|Off` | Enable URP lighting, shadows, `PulseLight`, and flat-shaded facets. |
| `@Blend` | `Auto \| Additive \| AlphaBlend \| Premultiplied \| Multiply \| Opaque \| Custom:<Src> <Dst>` | Defaults to C# `BlendModeKind`. |
| `@BlendOp` | `Add \| Sub \| RevSub \| Min \| Max` | Defaults to `Add`. |
| `@Cull` | `Auto \| Off \| Back \| Front` | Use `Back` on closed additive 3D shells; `Off` on decals/ribbons/billboards. |
| `@ZWrite` / `@ZTest` | `Auto \| On \| Off` / `LEqual \| Less \| Always \| ...` | `On` for opaque PBR; `Off` for transparent VFX. |
| `@AlphaMode` | `Auto \| Manual` | `Auto` multiplies track alpha automatically — do **not** multiply `_Alpha` manually. |
| `@VertexColor` | `Auto \| Manual` | `Auto` multiplies vertex color automatically; use `Manual` when reading `i.vertexColor` as data. |
| `@RequireDepth` | `On \| Off` | Unlocks `FxSoftDepthFade(i.screenUV, i.positionCS, dist)` and `FxSampleSceneEyeDepth(screenUV)`. |
| `@RequireOpaque` | `On \| Off` | Unlocks `FxSampleSceneColor(screenUV)` for refraction/distortion. |
| `@DarkCoreContrast` | `Auto \| Off` | Optional dark-core contrast boost for non-additive passes. |
| `@FloorClip` | `Hard \| Soft:<meters>` | Hard clip or soft fade above `_FloorWorldY`. |
| `@Uniform` | `float\|float2\|float3\|float4\|color\|int <Name> [= <default>]` | Up to **32** uniforms per shader. |

### 2.5. Common HLSL & DSL Pitfalls
- **Avoid GLSLisms & NaN `pow`:** Use `FxSafePow(x, e)` instead of raw `pow(x, e)`, `atan2(y, x)` instead of `atan(y, x)`, and `float2/3/4` instead of `vec2/3/4`.
- **Default `GroundDecal` Fade-In:** `GroundDecal` and `AddShaderRingDecal` inherit `AlphaCurve` starting at `0f` at `t = 0`. Override `.AlphaCurve(FxCurves.ClampedSmooth((0f, 1f), ...))` for immediate impact flashes/rings.
- **Closed `AddGroundRing`:** The 5th parameter is `sweepDeg` (angular span, not end angle). Pass `360f` for a full circle, or use `bp.AddShaderRingDecal(...)`.
- **Vertical `MotionRig`:** `MotionRig` defaults `OrientAlongVelocity = true`, aligning `+Z` along travel. Call `.OrientAlongVelocity(false)` or rotate `(90f, 0f, 0f)` for `+Y` meshes (`Lathe`, `Cylinder`, `Cone`).
- **Decal Elevation Separation:** Keep stacked ground decals separated by `>= 0.005m` (`ElevationBias`) to prevent Z-fighting.
- **Shape2D Modifiers Are POSTFIX:** `.RepeatRadial(...)`, `.RepeatGrid(...)`, `.MirrorX()`, `.MirrorY()`, `.AsAccent()`, and `.ToChannel()` mutate the PREVIOUS drawing command, never the next one. Write `s.Petal(...).RepeatRadial(8, 0.5f, 0.5f)`, NEVER `s.Ring(...).RepeatRadial(8, ...).Petal(...)`.

---

## 3. Procedural 3D Geometry, 2D Textures & Archetypes

### 3.1. Deformable 3D Mesh Builder (`bp.DefineMesh3D`)
Build varied organic props without hand-typing vertex arrays:
- **Primitives:** `Cylinder`, `Cone`, `Box`, `Polyhedron`, `Plane`, `Lathe`, `Extrude2D`, `SweepTube`, `Loft`, `RawMesh`.
- **Modifiers:** `.TaperProfile(...)`, `.NoiseWarp(...)`, `.BuryBase(depth)`, `.FlatNormals()`, `.BakeHeightVertexColor()`, `.CylindricalHeightUvs()`.
- **Multi-variant scattering:** Pass `string[] customMeshVariants` into `MeshArrayBuilder.CustomMeshes3D(...)` or `bp.AddCraterRockRing(...)`.

### 3.2. Procedural 2D Textures & Crack Maps
- `bp.DefineShape2D(name, res, s => ...)` and `bp.DefineRamp2D(name, w, h, r => ...)`, bound to `_ShapeTex` (`.CustomShape(...)`) and `_ShapeTex2` (`.CustomShape2(...)`).
- `bp.DefineCraterCrackMap(...)` — packs **R** = radial cracks, **G** = concentric cracks, **B** = cavity bowl, **A** = `+V` streak.

### 3.3. Ergonomic Archetypes (`FxBlueprintArchetypes`)

| Helper | Purpose |
| :--- | :--- |
| `bp.AddShaderRingDecal(...)` | Shader-driven ground ring/flash on `FilledDisc` at scale `1.0`. |
| `bp.AddCraterRockRing(...)` | Multi-variant Lit PBR `Opaque` rock ring with shadows, eruption rise, `AftermathRumble`, and ground sink. |
| `bp.AddBallisticDebrisEmitter(...)` | Ballistic 3D debris with gravity, `FloorBounce`, custom mesh, and smooth `SizeCurve`. |
| `bp.AddBuoyantDustEmitter(...)` | Soft rising dust cloud emitter (pair with `@RequireDepth On` + `FxSoftDepthFade`). |
| `bp.AddVelocitySparkEmitter(...)` | Velocity-stretched sparks with floor bounce reading `i.uv2`. |
| `bp.AddEmitterBurst(...)` | Explicit-count particle burst. |

---

## 4. Complete Minimal Example (`Definitions/AstralSealBurstFx/`)

`AstralSealBurstFx.cs` paired with `AstralSealBurstFx.fxshaders.hlsl` (shown in Section 2.1):

```csharp
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Shapes;
using UnityEngine;

namespace FxStudio.Definitions {
    public sealed class AstralSealBurstFx : FxDefinitionBase, ISimulatedFx, IFxScriptedFx {
        private static readonly FxUniform URingSharpness = FxUniform.Of("uRingSharpness");

        private static readonly Color PrimaryBlue = new Color(0.32f, 0.72f, 1.00f, 1f);
        private static readonly Color CoreWhite   = new Color(0.95f, 0.98f, 1.00f, 1f);
        private static readonly Color DarkIndigo  = new Color(0.08f, 0.12f, 0.24f, 1f);

        public override FxMeta Meta => new FxMeta(
            id: "astral_seal_burst",
            displayName: "Astral Seal Burst",
            category: FxCategory.GroundAoe,
            duration: 1.25f,
            isLooping: false,
            budgetTier: FxBudgetTier.Showcase,
            boundsHintRadius: 3.0f,
            anchorMode: FxAnchorMode.OriginGround,
            previewStage: FxPreviewStage.MatteStoneArena);

        public override FxPalette DefaultPalette => null;

        public override void Build(FxBlueprint bp, FxContext ctx) {
            bp.SetSharedColors(
                ("uPrimaryColor", PrimaryBlue),
                ("uCoreColor", CoreWhite));

            bp.DefineShape2D("seal_star", 256, s => s
                .Ring(0.5f, 0.5f, 0.42f, 0.04f)
                .Star(0.5f, 0.5f, 0.34f, 0.14f, 8, 0f, ShapeCombineOp.PaintAccent)
                .AutoFit(0.06f));

            bp.AddGroundDecal("seal_shadow", DecalShape.FilledDisc)
                .CustomShader("SealDecal", BlendModeKind.AlphaBlend)
                .CustomShape("seal_star", 0.65f)
                .Color(DarkIndigo, 0.9f)
                .Radius(2.8f)
                .ElevationBias(0.014f)
                .Window(0.02f, 1.15f)
                .Expand(0.25f, 1.0f)
                .AlphaCurve(FxCurves.ClampedSmooth((0f, 0.85f), (0.65f, 0.75f), (1f, 0f)));

            bp.AddShaderRingDecal("seal_glow", "SealDecal", BlendModeKind.Additive, 2.75f)
                .CustomShape("seal_star", 0.85f)
                .Color(CoreWhite, 1.4f)
                .ElevationBias(0.024f)
                .Window(0.0f, 1.05f)
                .AlphaCurve(FxCurves.ClampedSmooth((0f, 1.0f), (0.20f, 0.80f), (1f, 0f)));

            bp.AddPulseLight("seal_flash")
                .Color(PrimaryBlue)
                .IntensityAndRange(6.5f, 6.8f)
                .Offset(0f, 1.2f, 0f)
                .Window(0.0f, 0.55f);

            bp.AddActCue(ActPreset.GroundSlam)
                .Timing(0.22f, 0.25f, 0.045f, 0.35f)
                .Impulse(0.24f, 0.75f);
        }

        public void EvaluateScript(FxScriptContext ctx) {
            float pulse = Mathf.Lerp(0.04f, 0.09f, Mathf.Sin(ctx.NormalizedTime * Mathf.PI));
            ctx.SetGlobal(URingSharpness, pulse);
        }
    }
}
```

---

## 5. Runtime Pooling (`IsoFx`) & Prefab Baking (`bake_prefab`)

### 5.1. Runtime Playback
- `IsoFxGameplayDriver.EnsureAllStandardDefinitionsRegistered()` auto-registers all `IFxDefinition` types in `FxStudio.Definitions` and loads `Resources/FxCustomShaderCatalog.asset`.
- **Spawn / Play:**
  - `IsoFxInstance fx = IsoFx.Play<AstralSealBurstFx>(worldPos, worldRot, null, scale, seed);`
  - `IsoFxInstance fx = IsoFx.PlayById("astral_seal_burst", worldPos, worldRot);`
  - `IsoFxInstance beam = IsoFx.PlayBeam<MyBeamFx>(startWorld, endWorld, null);`
- **Multi-floor grounding:** Call `fx.SyncFloorWorldY(floorWorldY + 0.02f);` so `_FloorWorldY`, `FloorBounce`, and grounded decals snap to the active floor height.
- **Return to pool:** Call `fx.StopEmitting(maxFadeTailSeconds);` for a smooth tail fade, or `fx.Stop();` for immediate teardown.

### 5.2. Prefab Baking (`bake_prefab`)
- Call `bake_prefab(fxId)` (or `IsoFxPrefabBaker.BakeDefinition`) to export a standalone prefab under `Assets/Prefabs/VFX/<fxId>/`.
- Check `fxStatus.runtimeParity.bakeCompatible` before baking; effects implementing `IFxScriptedFx` or `IPureFx` sample scripts statically during bake or are played directly via `IsoFx.Play<TFx>()` at runtime.
