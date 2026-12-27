# 02 — Procedural 2D Shapes, Crack Maps & UV Wrapping

## 1. Procedural 2D Shapes (`bp.DefineShape2D`)
Author local procedural masks, decals, clouds, and patterns deterministically inside `Build(FxBlueprint bp, FxContext ctx)`:
- **Organic & Painterly:** `.MultiLobeCloud(lobes, seed, spread, minRadius, maxRadius, centerRadius)`, `.Petal(...)`, `.Crescent(...)`, `.Star(...)`, `.NoiseWarp(strength, scale, seedSalt)`, `.SoftEdge(feather)`.
- **Fractures & Energy:** `.JaggedPolyline(...)`, `.RadialGradient(...)`, `.Ring(...)`, `.Arc(...)`, `.RadialTicks(...)`, `.TaperedCapsule(...)`, `.AccentTaperedLine(...)`.
- **Geometric & Tiling Patterns:** `.Circle(...)`, `.Ellipse(...)`, `.Box(...)` / `.Rect(...)`, `.SubtractCircle(...)`, `.SubtractBox(...)`, `.Capsule(...)`, `.Polygon(...)`, `.RegularPolygon(...)`, `.HexGrid(...)`, `.VoronoiCells(...)`, `.GridLines(...)`, `.RepeatGrid(...)`, `.RepeatRadial(...)`, `.ScatterRandom(...)`.
- **Vector Paths & SVG Data:** `.MoveTo`, `.LineTo`, `.QuadTo`, `.CubicTo`, `.ClosePath`, `.FillPath`, `.StrokePath`, `.FillSvgPath`, `.StrokeSvgPath`, `.FillContours`, `.StrokeContours`.
- **Channel Packing:** Use `.ChannelMode(...)` and `.ToChannel(ShapeChannel.*, additive)` (or `.AsAccent(strength)`) to pack independent masks into `RGBA`:
  - `R`: Primary mask / outer silhouette (or radial cracks in `DefineCraterCrackMap`).
  - `G`: Secondary mask / interior depth (or concentric cracks in `DefineCraterCrackMap`).
  - `B`: Accent / veins / cavity bowl (or cell ID when encoded by `VoronoiCells`).
  - `A`: Alpha mask (or `+V` directional streak in `DefineCraterCrackMap`).
- **Resolution:** Power-of-2 in `32..1024`. For isolated non-tiling decals/particles, call `.AutoFit(0.06f)` so active pixel occupancy stays `>= 12%` (`FX_SIM_CUSTOM_SHAPE_SPARSE`).

> **Modifier Order (POSTFIX):** `.RepeatRadial(...)`, `.RepeatGrid(...)`, `.MirrorX()`, `.MirrorY()`, `.AsAccent()`, and `.ToChannel()` mutate the **previous** command, never the next one. Correct: `s.Petal(0.5f, 0.72f, 0.22f, 0.07f, 0f).RepeatRadial(8, 0.5f, 0.5f)`. Wrong: `s.Ring(...).RepeatRadial(8, 0.5f, 0.5f).Petal(...)` (repeats the ring and leaves one lone petal!).

## 2. Crater Crack Maps (`bp.DefineCraterCrackMap`)
Use `bp.DefineCraterCrackMap` when you need a crisp radial + concentric fracture texture with baked `+V` streak data instead of hand-coding SDF crack loops:
```csharp
bp.DefineCraterCrackMap(
    name: "crater_crack_map",
    resolution: 512,
    crackCount: 14,
    seed: 777u,
    crackWidth: 0.022f,
    radialReach: 0.90f);
```
Packed channels:
- **R:** Primary jagged radial fracture cracks.
- **G:** Concentric rim stress cracks.
- **B:** Crater cavity bowl falloff.
- **A:** Directional streak aligned along `+V`.

> **Check Saturation:** In text audit output, `FX_SIM_CUSTOM_SHAPE_SATURATED` warns when a fracture/crack texture has `meanR > 0.70 && meanG > 0.70` (renders as a solid blob instead of crisp lines over dark ground).

## 3. Dual Texture Slots (`_ShapeTex` + `_ShapeTex2`) & `DefineRamp2D` LUTs
Every track builder supports **two** simultaneous procedural texture slots in `.fxshader.hlsl` / `.fxshaders.hlsl`:
- **Slot 1 (`_ShapeTex`):** `.CustomShape(shapeName, accentStrength)` (sets `_UseCustomShape = 1.0`, `_ShapeAccentStrength`).
- **Slot 2 (`_ShapeTex2`):** `.CustomShape2(shape2Name, accentStrength)` (sets `_UseCustomShape2 = 1.0`, `_Shape2AccentStrength`).

Build multi-stop color gradient LUTs with `bp.DefineRamp2D`:
```csharp
bp.DefineRamp2D("heat_lut", 256, 4, r => r
    .Stop(0.00f, new Color(0.10f, 0.03f, 0.02f, 1f))
    .Stop(0.45f, new Color(0.88f, 0.24f, 0.05f, 1f))
    .Stop(0.80f, new Color(1.00f, 0.62f, 0.16f, 1f))
    .Stop(1.00f, new Color(1.00f, 0.95f, 0.78f, 1f)));
```
Bind with `.CustomShape2("heat_lut", 1.0f)` and sample `SAMPLE_TEXTURE2D(_ShapeTex2, sampler_ShapeTex2, float2(saturate(heat01), 0.5))`.

## 4. Seamless Tiling & 3D UV Wrapping
To tile a 2D canvas seamlessly around shells, shields, or ribbons:
1. Call `.SeamlessTile(true)` on `FxShape2DBuilder` (periodic 3x3 wrap + `TextureWrapMode.Repeat`).
2. Do **not** call `.AutoFit()` on seamless tiles — it rescales bounds and breaks periodic seams.

On `ShieldBuilder`, `Mesh3DBuilder`, `MeshArrayBuilder`, or `BoundMeshShellBuilder`, use `.WrapUv(mode, tiling, scrollSpeed, swirlOrWarp)` with `UvWrapMode.UvRepeat`, `UvWrapMode.TriplanarLocal` (zero polar pinching), `UvWrapMode.PolarSwirl`, or `UvWrapMode.FlowDistorted`.

## 5. Open vs Closed Ground Rings
- For shader-driven shockwaves, ripples, and flashes, prefer **`bp.AddShaderRingDecal(...)`** (forces `DecalShape.FilledDisc` at constant scale `1.0` so shader radii never clip against ring geometry).
- When using `bp.AddGroundRing(name, centerOffset, radius, startDeg, sweepDeg, localRotation, thickness, segments)`:
  - The 5th parameter `sweepDeg` is the **angular span in degrees**, NOT the end angle.
  - Pass `360f` for a closed circle (passing `360 - startDeg` creates a visible wedge gap caught by `FX_SIM_GROUND_RING_PARTIAL_ARC`).
  - Fade open-arc ends smoothly in your custom shader using `i.uv2.x` (normalized arc progress `[0..1]`).
