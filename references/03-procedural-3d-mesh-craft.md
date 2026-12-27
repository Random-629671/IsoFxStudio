# 03 — Procedural 3D Mesh Craft & Multi-Variant Props

## 1. Deformable Primitives & Builders (`FxCustomMesh3DBuilder`)
Define procedural 3D meshes directly inside `Build(FxBlueprint bp, FxContext ctx)` via `bp.DefineMesh3D(name, m => ...)` — no hand-typed vertex arrays required for rocks, slabs, crowns, spears, or debris:

### Primitives & Extrusions
- `.Cylinder(bottomRadius, topRadius, height, radialSegs, heightSegs, capBottom, capTop)` — ideal base for basalt slabs, pillars, and chiseled rock chunks.
- `.Cone(radius, height, radialSegs, heightSegs, capBottom)` — spikes, nosecones, sharp shards.
- `.Box(size, segX, segY, segZ)` & `.Plane(width, height, segW, segH)`.
- `.Polyhedron(PolyhedronKind kind, radius, detail)` — organic chunks, crystals, faceted boulders, debris.
- `.Lathe(profilePoints, radialSegments, capEnds)` — radial domes, shockwave crowns, spears, bells, vessels.
- `.Extrude2D(contour2D, depth, bevel, bevelSegments)` & `.ExtrudeContours2D(...)` — custom planar silhouettes.
- `.ExtrudeSvgPath(svgPathData, ...)` & `.ExtrudeSvgFile(svgRelativePath, ...)`.
- `.SweepTube(spinePoints3D, startRadius, endRadius, radiusCurve, radialSegments, capTip, capStart)` — curved horns, arcs, tendrils, lightning tubes.
- `.Loft(spine, crossSection2D, scaleX, scaleY, twistDeg, capEnds, flatShading)` — tapered twisted blades and ribbons.
- `.RawMesh(vertices, triangles, normals, uvs, uv2, colors, tangents)` — custom vertex/triangle buffers (auto-computes normals and tangents if omitted).

### Deformation, Grounding & Baking Modifiers
- `.TaperProfile(profileCurve, scaleX, scaleZ, slantX, slantZ)` — sculpt silhouette width and forward/backward lean.
- `.NoiseWarp(amplitude, frequency, seedSalt, axisWeights, midHeightBoost)` — break geometric perfection into organic stone or energy shapes.
- `.BuryBase(depth, baseThresholdY)` — anchor bottom vertices below `y = 0` so tilted rocks sit solidly in the ground without floating gaps or `FX_SIM_FLOOR_CLIPPING`.
- `.FlatNormals()` — crisp faceted shading (pairs naturally with `// @FlatShading On` in Lit PBR shaders).
- `.BakeHeightVertexColor(minY, maxY, ...)` — pack normalized height into `i.vertexColor.r` for base-to-tip magma veins, AO, and albedo gradients.
- `.CylindricalHeightUvs()` / `.BoxProjectUvs(uvScale)` — clean UVs for noise and strata.
- `.PaintRegion(color, emissiveMask)` — pack explicit region colors/emission into vertex color.
- `.WithTransform(offset, eulerDeg, scale)` & `.RepeatRadial(count, axis, center, startDeg)`.
- `.Axis(MeshAxis)` — override the default `MeshAxis.UpY` orientation when needed.

## 2. Multi-Variant Rock Rings & Debris
Avoid repeating one identical mesh around a crater. Build 2–4 distinct warped variants and pass them as an array to `AddCraterRockRing`:

```csharp
string[] variants = { "basalt_slab_a", "basalt_slab_b", "basalt_slab_c" };

bp.AddCraterRockRing(
    name: "crater_rocks_inner",
    count: 12,
    customMeshVariants: variants,
    ringRadius: 1.65f,
    startTime: impactTime - 0.01f,
    activeDuration: 1.42f,
    aftermathTailSeconds: 0.88f,
    color: basaltLight,
    customShaderName: "BasaltCraterPbr",
    blendMode: BlendModeKind.Opaque,
    rumbleLeadInSeconds: 0.28f,
    rumbleAmplitudeXZ: 0.045f,
    rumbleFrequencyHz: 46f,
    baseScale: new Vector3(0.95f, 1.05f, 0.95f),
    startDeg: 10f,
    snapToFloor: true)
  .PerItemScaleRange(0.75f, 1.32f, heroEveryN: 4, heroScaleMult: 1.28f)
  .PerItemPitchTiltRange(22f, 38f)
  .Shadows(cast: true, receive: true)
  .ZWrite(true);
```
- `AddCraterRockRing` already includes an eruption Y-rise curve ending at `1.0` so rocks burst upward cleanly and sink smoothly during `AftermathTail(sinkIntoGround: true)`.
- `AddBallisticDebrisEmitter` already includes a smooth `SizeCurve` fade-in/out (keeps `endSizeScale: 1f`) so debris chunks do not pop in or vanish abruptly.

## 3. Built-In Pivots & `MotionRig` Axis Trap
- **Bottom-pivoted (`y in [0..1]`):** `Mesh3DShape.Cylinder`, `Mesh3DShape.Cone`, and `CustomMesh3D` `Cylinder`/`Cone`/`Lathe` default to `MeshAxis.UpY`.
- **Dome (`y in [0..0.5]`):** `Mesh3DShape.Hemisphere`.
- **Center-pivoted (`y in [-0.5..+0.5]`):** `Sphere`, `GeodesicSphere`, `Torus`, `PlanarDisc`, `BillboardQuad`.
- **CRITICAL — Vertical `MotionRig.Ray` Trap:** `MotionRig` defaults **`OrientAlongVelocity = true`**, which points local **`+Z`** along velocity via `Quaternion.LookRotation(tangent, Vector3.up)`. Attaching a `+Y`-axis `Lathe`/`Cylinder`/`Cone` mesh to a vertical ray (`Vector3.down` or `Vector3.up`) rotates it **90° sideways (horizontal)**!
  - Fix: Call `.OrientAlongVelocity(false)` on the `MotionRig`, **or** rotate the mesh `.RotationEuler(90f, 0f, 0f)`.
  - Caught automatically by `FX_SIM_RIG_VERTICAL_UPY_AXIS`.

## 4. Topology Guardrails & Inspection (`capture_custom_shapes`)
`FxMesh3DSanityAuditor` checks every custom mesh during `compile_and_audit` and `get_fx_status`:
- `FX_MESH_DEGENERATE_TRIS` — keep degenerate triangle ratio `<= 5%` (avoid zero-radius tips or duplicate vertices).
- `FX_MESH_NORMAL_ANOMALY` — maintain CCW outward winding (`isClosedInverted == false`, no NaN/zero normals).
- `FX_MESH_TANGLED_SPINE` — on `SweepTube`, keep consecutive bend angles `< 75°` (`> 110°` hard error) and `radius / segmentLength <= 0.85`.
- `FX_MESH_BLOB_SILHOUETTE` — keep `.RepeatRadial(count)` separated with negative space (3–7 branches reads cleanest).
- `FX_MESH_UV_STRETCH` — keep UV stretch uniform across segments.

Run `capture_custom_shapes(fxId)` (default `tileSize: 320`) after creating or modifying custom meshes to inspect **WIREFRAME**, **NORMALS** (confirm zero magenta inverted faces), and **SILHOUETTE**.
