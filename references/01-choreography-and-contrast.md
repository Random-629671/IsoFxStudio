# 01 — Staging, Contrast & Impact Readability

## 1. Pacing & Impact Readability (No Fixed Formula)
Shape timing to suit the specific FX — a quick slash, a sustained aura, and a heavy slam all need different rhythms. Regardless of pacing, make key visual moments clear:

- **Contact / Impact Frame:** Align `AddActCue(...).Timing(windup, hitTimestamp, hitStop, recovery)` with the primary visual spike, `PulseLight`, spark burst, and optional `.OpticalPunch(...)` / `.OpticalBloom(...)`.
- **Immediate Visibility at `t = hit`:** Remember that `GroundDecal` and `AddShaderRingDecal` default `AlphaCurve` starts at **`0f`**. When a flash or shockwave should appear on the impact frame itself, pass an explicit `.AlphaCurve(FxCurves.ClampedSmooth((0f, 1f), ...))` (or start the track slightly before `hitTimestamp` with a sharp rise).
- **Audio & Event Markers:** Pair major transitions with `bp.AddEventCue(time, tag)` and `bp.AddAudioCue(time, FxSfxCategory.*, pitch, volume)`.
- **Smooth Dissipation & Aftermath:** Overlap fading layers so mid-effect blank frames (`FX_SIM_DEAD_FRAMES`) never appear. Use `.AftermathTail(extraSeconds, sinkIntoGround)` on decals, `Mesh3D`, `MeshArray`, or `BoundMeshShell` so scorch marks linger or grounded props sink cleanly into the floor (keep `Scale3DCurves(curveY)` ending at `1.0` when `sinkIntoGround: true` to avoid double-exit).
- **Window Sync:** Keep `TrailBuilder.Window(start, dur)` aligned with the paired `SlashMeshBuilder.Timing(start, dur)` (`FX_SIM_TRAIL_WINDOW_DESYNC`).

## 2. Multi-Socket Staging & 3-Float Signatures
Use `FxTrackSocket` on builders to decouple track placement from a single origin:
- `FxTrackSocket.OriginGround` — caster feet on floor (`y = 0.00m`).
- `FxTrackSocket.CasterCenter` — caster torso center (`y = 0.95m`).
- `FxTrackSocket.CasterWeaponTip` — weapon / staff tip (`y = 0.86m`).
- `FxTrackSocket.TargetFeet` — target ground plane (`y = 0.00m`).
- `FxTrackSocket.TargetCenter` — target torso center (`y = 0.95m`).

**Never double-stack heights:** When `FxMeta.AnchorMode` is `CasterCenter`, `TargetCenter`, or `isProjectile: true`, the FX root is already elevated to `y = 0.95m` — keep `LocalOffset.y` near `0f`. Check builder defaults (`AddSlashArc` `0.95f`, `AddTrail` `0.9f`, `AddPulseLight` `1.1f`, `AddShieldSphere` `0.95f`) and override explicitly when needed.

**Signature rule:** Transform methods take three separate `float` arguments (`x, y, z`), **not** a `Vector3`:
- `.Offset(float x, float y, float z)`
- `.RotationEuler(float x, float y, float z)`
- `.Scale3D(float x, float y, float z)`
- `.Spin(float degPerSecX, float degPerSecY, float degPerSecZ)`
- `.PivotOffset(float x, float y, float z)`

For `BeamBuilder`, pair `.Anchors(BeamAnchorEndpoint.CasterWeaponTip, BeamAnchorEndpoint.TargetCenter)` (or `.AttachEndpoints(motionA, motionB)`) with `.CubicBezier(ctrlA, ctrlB)` or `.WaveSine(amp, freq, speed)`.

## 3. Value Contrast & Grounded Staging
Pure `Additive` FX wash out on bright floors and lack silhouette weight:
- **Stage Choice:** Use `FxPreviewStage.MatteStoneArena` when grounded contact shadows and Lit PBR rock/metal readability matter most, or `FxPreviewStage.CinematicArena` / `VoidShowcase` for moody dark reflective showcases.
- **Explicit Contrast Layers:**
  - Place a dark `AlphaBlend` or `Multiply` ground scorch (`ElevationBias(0.012f)`) underneath brighter `Additive` rings or cracks (`ElevationBias(0.020f)`, `0.028f` — always separated by **`>= 0.005m`** to avoid `FX_SIM_DECAL_ZFIGHT`).
  - Use **Lit PBR `Opaque`** shaders (`.Shadows(true, true)`) for solid rocks, debris, shards, and armor props so they cast real shadows and reflect `PulseLight`.
  - Pair bright `Additive` slashes, ribbons, or beams with a slightly wider dark `AlphaBlend` backing sheath when extra silhouette separation is needed.
- **Restrained Bloom & Light:** Avoid stacking full-strength `AddBloomBoostCurve` + `ActCue.OpticalBloom` + `BindChargeToBloom` simultaneously on reflective floors.
- **Framing:** For tall vertical columns/pillars, set `previewFraming: FxPreviewFraming.GroundFootprint` so `autoFrameBounds` frames the ground combat zone instead of pulling the camera far back.

## 4. Loop Continuity Rules (`Meta.IsLooping == true`)
- Use `RateOverTime(...)` instead of one-shot non-overlapping bursts.
- Match `AlphaCurve` and `ScaleCurve` endpoints (`|v(0) - v(1)| <= 0.15`), such as `AnimationCurve.Constant(0f, 1f, 1f)` or `FxCurves.Pulse(min, max)` (`FX_SIM_LOOP_SEAM`).
- Enable `.FloorBounce(true, 0.25f, 0.35f)` and lift emitter `.Offset(0f, 0.18f, 0f)` when turbulence is active to prevent `FX_SIM_FLOOR_CLIPPING`.
