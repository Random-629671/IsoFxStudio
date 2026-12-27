# FxStudio Direct Authoring Skill

## Core Authoring Principles

Author Unity isometric VFX directly inside `Assets/External/FxStudio/Definitions/<FxClassName>/` — no HTML/Three.js intermediate prototype and no `Shared/` shader folder.

1. **Single-Bundle Local Shaders:** Put custom shaders in `<FxClassName>.fxshaders.hlsl` (using `// @SharedCommon` + `// @Shader <Name>`) or individual `*.fxshader.hlsl` files in the same folder, and bind via `.CustomShader("<Name>", BlendModeKind.<Mode>)`.
2. **Explicit Colors Only (`DefaultPalette => null`):** Declare explicit `// @Uniform color u... = (r, g, b, a)` in HLSL and sync them from C# via `bp.SetSharedColors(...)`, `bp.SetUniformColor(...)`, `bp.SetTrackUniformColor(...)`, or builder `.Color(Color, hdrMultiplier)`.
3. **Lit PBR for Solid 3D, Unlit for Energy & Smoke:**
   - Solid 3D props (rocks, debris, shards, metal, crystals) use `// @Lighting Lit`, `// @SurfaceMode PBR`, `// @FlatShading On`, `void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s)` initialized with `FxInitPbrSurface(...)`, and `.Shadows(true, true)` so they cast/receive real URP shadows and react to `PulseLight`.
   - Energy, shockwaves, flames, decals, and smoke use `half4 EvaluateCustomFx(FxFragInput i)` returning `FxComposeBlendOutput(hdrRgb, mask)`.
4. **Design-First, Limits-Later:** Query `inspect_api_and_catalog(section="builders,shaders,meshes,shapes")` before writing code; skip `section="budgets"` during initial creative design. Use `FxBudgetTier.Showcase` for hero/cinematic abilities, `FxPreviewStage.MatteStoneArena` for crisp grounded shadows, or `FxPreviewStage.CinematicArena` for reflective dark arenas.
5. **Contrast & Impact Readability:** Shape pacing naturally to fit the requested effect — there is no required act or beat count. Anchor bright additive energy with non-additive dark or solid contrast (`AlphaBlend`/`Multiply` scorch, opaque Lit PBR geometry), preserve HDR hues with `FxPreserveHueHdr(rgb, knee)`, and make strike/impact FX immediately readable on the contact frame (bright flash + 3D silhouette + `AddActCue(...)` when staging combat actions).

---

## High-Signal API & HLSL Pitfalls (Checklist)

- **`FxFragInput` field names:** Use **`i.vertexColor`** (never `.color`), **`i.viewDir`** (never `.viewDirWS`), and **`i.uv2`** (`x = AgePercent`, `yz = StableRandomXY`, `w = Speed`). Other fields: `i.positionOS`, `i.positionWS`, `i.positionCS`, `i.screenUV`, `i.normalOS`, `i.normalWS`, `i.tangentWS`, `i.uv`, `i.uv3`, `i.instColor`, `i.instData`, `i.isFrontFace`, `i.fxTime`, `i.progress`, `i.custom0`, `i.custom1`.
- **`@AlphaMode Auto` & `@VertexColor Auto`:** Defaults multiply track alpha and vertex color automatically. Do **not** multiply `_Alpha` or `i.vertexColor` inside HLSL unless you declare `// @AlphaMode Manual` or `// @VertexColor Manual`.
- **Screen-Space Directives:** Declare `// @RequireDepth On` before calling `FxSoftDepthFade(i.screenUV, i.positionCS, dist)`. Declare `// @RequireOpaque On` before calling `FxSampleSceneColor(screenUV)`.
- **3D Shell Culling:** Closed additive 3D shells (spheres, domes, pillars, crowns) use `.TwoSided(false)` + `// @Cull Back` so interior faces do not double overdraw. Flat 2D decals, ribbons, and billboards use `// @Cull Off`.
- **Ground Decal Default Fade-In:** `GroundDecal` and `AddShaderRingDecal` inherit `AlphaCurve` starting at **`0f` at `t = 0`**. For an immediate impact flash or ring visible on the contact frame, pass an explicit `.AlphaCurve(FxCurves.ClampedSmooth((0f, 1f), ...))`.
- **Closed Ground Rings:** `AddGroundRing`'s 5th parameter is **`sweepDeg` (angular span in degrees, NOT end angle)**. Pass `360f` for a full circle (never `360 - startDeg`), or prefer `bp.AddShaderRingDecal(...)` (forces `FilledDisc` with constant scale `1.0`).
- **Vertical `MotionRig` + `+Y` Meshes:** `MotionRig` defaults **`OrientAlongVelocity = true`**, which aligns local `+Z` along travel direction. When attaching `+Y`-axis meshes (`Lathe`, `Cylinder`, `Cone`) to vertical rays (`Vector3.down` / `Vector3.up`), call `.OrientAlongVelocity(false)` or add `.RotationEuler(90f, 0f, 0f)` so the mesh does not rotate sideways.
- **Decal Elevation & Edge Fade:** Separate stacked ground decals' `ElevationBias` by **`>= 0.005m`** (e.g., `0.012f`, `0.020f`, `0.028f`) to prevent Z-fighting. Smoothly attenuate quad/disc alpha to `0` before `r = 1.0` to avoid rectangular patches, and avoid `@ZWrite On` on transparent ground decals without `clip(...)`.
- **Sockets & 3-Float Signatures:** `OriginGround = 0.00m`, `CasterCenter = 0.95m`, `CasterWeaponTip = 0.86m`, `TargetCenter = 0.95m`. Never stack `.Offset(0, 0.95f, 0)` when `AnchorMode` is already `CasterCenter`, `TargetCenter`, or `isProjectile: true`. Transform methods (`.Offset`, `.RotationEuler`, `.Scale3D`, `.Spin`, `.PivotOffset`) take 3 separate `float` arguments, not a `Vector3`.
- **Determinism:** Never call raw Unity `GameObject`, `Material`, `Random`, or `Time` inside definition classes. Use `ctx.Rng`, `FxBlueprint`, `FxCurves`, `FxEase`, and `FxPhaseClock` (and `if (ctx.IsPreview)` for preview-only rigs).
- **Avoid GLSLisms & NaN pow:** Use `FxSafePow(x, e)` instead of raw `pow(x, e)`, `atan2(y, x)` instead of `atan(y, x)`, and `float2/3/4` instead of `vec2/3/4`.
- **Shape2D Modifiers Are POSTFIX:** `.RepeatRadial(...)`, `.RepeatGrid(...)`, `.MirrorX()`, `.MirrorY()`, `.AsAccent()`, and `.ToChannel()` mutate the PREVIOUS command, never the next one. Write `s.Petal(...).RepeatRadial(8, 0.5f, 0.5f)`, NEVER `s.Ring(...).RepeatRadial(8, ...).Petal(...)`.

---

## Ergonomic Archetypes & Procedural Builders

| Purpose | API | Key Notes |
| :--- | :--- | :--- |
| Shader-driven ground ring/flash | `bp.AddShaderRingDecal(...)` | Uses `FilledDisc` at scale `1.0`; override `.AlphaCurve(...)` if visible at `t = 0`. |
| Multi-variant grounded rock ring | `bp.AddCraterRockRing(...)` | Accepts `string[] customMeshVariants`, Lit PBR `Opaque`, shadows, eruption Y-rise, `AftermathRumble`, `AftermathTail(sinkIntoGround: true)`. |
| Ballistic 3D debris | `bp.AddBallisticDebrisEmitter(...)` | Positive gravity, `FloorBounce`, custom 3D mesh, smooth `SizeCurve` fade-in/out. |
| Soft rising dust | `bp.AddBuoyantDustEmitter(...)` | Negative `liftGravity`; pair with `// @RequireDepth On` + `FxSoftDepthFade`. |
| Velocity-stretched sparks | `bp.AddVelocitySparkEmitter(...)` | Stretched along motion with floor bounce; reads particle age/seed from `i.uv2`. |
| Simple particle burst | `bp.AddEmitterBurst(...)` | Starts with explicit burst count and time. |
| Crater fracture texture (RGBA) | `bp.DefineCraterCrackMap(...)` | `R` = radial cracks, `G` = concentric cracks, `B` = cavity bowl, `A` = `+V` streak. |
| Procedural 3D meshes | `bp.DefineMesh3D(name, m => ...)` | `Cylinder`, `Cone`, `Box`, `Polyhedron`, `Plane`, `Lathe`, `Extrude2D`, `SweepTube`, `Loft`, `RawMesh` + `TaperProfile`, `NoiseWarp`, `BuryBase`, `FlatNormals`, `BakeHeightVertexColor`, `CylindricalHeightUvs`. |
| GPU analytic particles | `bp.AddGpuField(name, count)` | Single draw call; `FillAmbientColumn`, `FillMultiTierBurst`, `FillShellSwarm`, `FillCustom` + `EvaluateCustomFxVert(inout FxVertInput v)`. |

---

## Workflow & Text-First Debug Loop

1. **Author:** `inspect_api_and_catalog` $\rightarrow$ `scaffold_fx` $\rightarrow$ `write_fx_assets_batch` (atomic single refresh).
2. **Audit First (Especially Reliable for Smaller / Weaker-Vision Models):** Run `compile_and_audit(fxId)` or `get_fx_status(fxId, includeSimMetrics: true)` and fix every reported issue before fine-tuning visuals:
   - `FX_SIM_GROUND_RING_PARTIAL_ARC` — `CircleRing` `sweepDeg` left an unintended gap.
   - `FX_SIM_RIG_VERTICAL_UPY_AXIS` — `+Y` mesh flipped horizontal on vertical `MotionRig.Ray`.
   - `FX_SIM_CUSTOM_SHAPE_SATURATED` — fracture/crack texture saturated solid (`meanR`/`meanG > 0.70`).
   - `FX_SIM_SHAPE2D_REPEAT_RADIAL_ORDER` — `RepeatRadial` placed before the target primitive (repeats a centered `Ring`/`Star`/`RadialTicks` instead of the following `Petal`/`Line`).
   - `FX_SIM_IMPACT_FRAME_WEAK` — weak or missing impact frame at `t = hit` / `t = 0`.
   - `FX_SIM_DECAL_ZFIGHT` — stacked decals too close in `ElevationBias`.
   - `FX_SIM_FLOOR_CLIPPING` — track or particle drops below floor plane.
   - `FX_SIM_ADDITIVE_TWOSIDED_SHELL` — closed additive 3D shell using `TwoSided = true`.
   - `FX_SIM_HIT_SYNC_EMPTY`, `FX_SIM_DEAD_TRACK`, `FX_SIM_FROZEN_TRACK`, `FX_SIM_BOUNDS_MISMATCH`.
3. **Visual Check:** Inspect inline rendered images from `captureTimelineStrip`, `captureAtFrame` (`Beauty`, `OverdrawHeatmap`, `BoundsWireframe`), `captureAct`, and `capture_custom_shapes`.

---

## Reference Guides

- [01 — Staging, Contrast & Impact Readability](references/01-choreography-and-contrast.md)
- [02 — Procedural 2D Shapes, Crack Maps & UV Wrapping](references/02-uv-pattern-and-shield-wrap.md)
- [03 — Procedural 3D Mesh Craft & Multi-Variant Props](references/03-procedural-3d-mesh-craft.md)
- [04 — Custom HLSL Bundles, Lit PBR, Refraction & Scripting](references/04-shaders-distortion-juice.md)
