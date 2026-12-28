# IsoFx Studio MCP

**`isofx-mcp-server` (`v2.3.1`)** — an open-source Model Context Protocol server and Unity 6 URP **FxStudio** authoring bridge for AI coding agents (Antigravity, Claude Code, Cursor, Codex).

![IsoFxPreviewWindow — Live Unity 6 URP FX Preview, Timeline & Inspector](docs/fx-preview-window.png)
*Live `IsoFxPreviewWindow` running inside Unity 6 URP: searchable FX library, interactive 3D orbit viewport, scrubbable timeline with hit-stop markers, resizable Inspector, compact toolbar, and one-click audit/export.*

---

## Why This Exists

Ask an LLM for a single-file Three.js/GLSL effect and it will routinely one-shot something convincing. Ask the same model to build a production Unity VFX asset and the loop falls apart for three concrete reasons:

1. **Opaque YAML is hostile to code reasoning.** Unity `ParticleSystem` prefabs bury timing, curves, and sub-emitters in thousands of lines of serialized GUIDs that models cannot diff or reason about reliably.
2. **Unlit shaders break scene grounding.** Pure unlit custom shaders drop directional lighting and shadow casting/receiving, leaving crater rocks, pillars, and debris looking pasted onto the arena floor.
3. **Blind edit loops burn tokens and wall-clock time.** Dumping raw Unity state JSON fills context windows fast, and waiting on full Domain Reloads just to nudge a glow color or ring width kills iteration velocity.

IsoFx Studio MCP replaces that loop with pure-code C# definitions, single-file HLSL shader bundles with first-class URP Lit PBR shadows, deterministic 60Hz text-first simulation audits, compact JSON payloads, and live zero-reload uniform tuning.

---

## Architecture

The MCP server runs on Node 18+ (TypeScript 5.7, `@modelcontextprotocol/sdk` `^1.25.0`, Zod `^3.25.0`) and routes every tool call to a live Unity 6 URP Editor daemon when available, falling back automatically to headless batchmode when no Editor is open.

```mermaid
flowchart LR
    Agent["AI Coding Agent<br/>(Antigravity / Claude Code / Cursor / Codex)"]
    MCP["isofx-mcp-server v2.3.1<br/>(Compact JSON · Disk Spill over 40 KB)"]
    Router["Daemon Discovery<br/>(.isofx/daemon-state.json · 127.0.0.1:17890..17899)"]
    Daemon["Live Unity 6 URP Editor<br/>(IsoFxPreviewDaemon + IsoFxPreviewWindow)"]
    Batch["Headless Unity Batchmode<br/>(FxStudio.Editor.Mcp.IsoFxBatchmodeEntry.Execute)"]

    Agent <-->|"25 MCP Tools"| MCP
    MCP --> Router
    Router -->|"/health projectRoot Match"| Daemon
    Router -.->|"Auto-Fallback (ProjectVersion.txt / ISOFX_UNITY_EXE)"| Batch
    Daemon -->|"Zero-Reload Uniforms · 60Hz Audit · Captures"| MCP
    Batch -->|"Compile · 60Hz Audit · Captures"| MCP
```

- **Multi-Editor isolation:** Discovery probes `.isofx/daemon-state.json` and scans `127.0.0.1:17890..17899`, verifying `projectRoot` on `/health` so multiple open Unity Editors never collide.
- **Unattended fallback:** If no matching live daemon is running, the bridge resolves the Unity Editor binary via `ProjectSettings/ProjectVersion.txt` (or `ISOFX_UNITY_EXE`) and executes `FxStudio.Editor.Mcp.IsoFxBatchmodeEntry.Execute` headlessly.

---

## Core Design Pillars

### 1. Custom-Shader-First + Real URP Lit PBR

Every effect is strictly self-contained inside `Assets/External/FxStudio/Definitions/<FxClassName>/` with explicit colors (`DefaultPalette => null`) and zero cross-FX shader coupling. A single `<FxClassName>.fxshaders.hlsl` bundle drives both additive/unlit VFX (`EvaluateCustomFx`) and shadow-casting/receiving URP Lit PBR solid geometry (`EvaluateCustomFxPbr` paired with `.Shadows(true, true)` on the C# track).

**`FxFragInput` contract** (common LLM traps: use `i.vertexColor` and `i.viewDir`, never `i.color` or `i.viewDirWS`):

- `i.vertexColor`, `i.viewDir`, `i.uv`, `i.uv2` (`x = AgePercent`, `yz = StableRandomXY`, `w = Speed`)
- `i.positionOS`, `i.positionWS`, `i.positionCS`, `i.screenUV`
- `i.normalOS`, `i.normalWS`, `i.fxTime`, `i.progress`

```hlsl
// @SharedCommon
half FresnelRim(FxFragInput i, half power) {
    return FxSafePow(saturate(1.0h - abs(dot(normalize(i.normalWS), normalize(i.viewDir)))), power);
}

// @Shader CraterRockPbr
// @Lighting Lit
// @SurfaceMode PBR
// @FlatShading On
// @VertexColor Manual
void EvaluateCustomFxPbr(FxFragInput i, inout FxPbrSurface s) {
    half h = i.vertexColor.r; // baked via BakeHeightVertexColor
    half3 rock = lerp(half3(0.08, 0.07, 0.10), half3(0.20, 0.18, 0.24), h);
    half3 glow = half3(1.6, 0.35, 2.2) * (smoothstep(0.55h, 0.05h, h) + 0.35h * FresnelRim(i, 2.5h));
    s = FxInitPbrSurface(rock, 0.05h, 0.22h, glow * (1.0h - i.progress));
}

// @Shader ShockwaveRing
// @Blend Additive
// @Cull Off
// @ZWrite Off
half4 EvaluateCustomFx(FxFragInput i) {
    float r = length(i.uv * 2.0 - 1.0);
    float ring = exp(-FxSafePow((r - i.progress) * 14.0, 2.0));
    half mask = saturate((half)(ring * (1.0 - i.progress)));
    half3 hdr = FxPreserveHueHdr(half3(0.85, 0.30, 1.0) * 2.0h, 2.4h) * (0.85h + 0.15h * (half)sin(i.fxTime * 12.0));
    return FxComposeBlendOutput(hdr, mask);
}
```

*See [`AUTHORING.md`](AUTHORING.md) for full helper signatures, header directives, and C# `.Shadows(true, true)` track wiring.*

### 2. Deformable Procedural 3D & Multi-Channel 2D

Effects build real silhouette geometry and packed utility maps in code instead of leaning on generic billboard spam:

- **Procedural 3D (`DefineMesh3D`):** `Cylinder`, `Cone`, `Box`, `Polyhedron`, `Plane`, `Lathe`, `Extrude2D`, `SweepTube`, `Loft`, and `RawMesh`, shaped with `TaperProfile`, `NoiseWarp`, `BuryBase`, `FlatNormals`, and `BakeHeightVertexColor`.
- **Scattering & Motion:** Multi-variant `MeshArray` scattering (`AddCraterRockRing`) alongside ballistic, buoyant, and spark archetypes.
- **Packed 2D Maps (`DefineCraterCrackMap`):** Packs four independent masks into one RGBA texture (`R` = radial cracks, `G` = concentric cracks, `B` = cavity bowl, `A` = `+V` streak).

### 3. Text-First 60Hz Deterministic Sim Audit + Visual Capture

Smaller coding models read structured diagnostics far better than they judge rendered pixels. Running a deterministic 60Hz simulation audit catches geometric, orientation, depth, and timing failures in text before spending turns on visual review:

| Audit Code | Failure Mode Caught |
| :--- | :--- |
| `FX_SIM_GROUND_RING_PARTIAL_ARC` | Partial ring gaps on ground rings |
| `FX_SIM_RIG_VERTICAL_UPY_AXIS` | Sideways vertical rigs oriented off the Y-up axis |
| `FX_SIM_CUSTOM_SHAPE_SATURATED` | Over-saturated / blown-out crack maps and custom shapes |
| `FX_SIM_SHAPE2D_REPEAT_RADIAL_ORDER` | `RepeatRadial` placed before the target primitive (postfix trap) |
| `FX_SIM_IMPACT_FRAME_WEAK` | Weak or invisible impact frames |
| `FX_SIM_DECAL_ZFIGHT` | Ground decal Z-fighting |
| `FX_SIM_FLOOR_CLIPPING` | Geometry clipping unintentionally through the arena floor |
| Overdraw checks | Runaway transparent fill-rate spikes |

Once simulation checks pass, visual captures render across configurable presets:

- **Stages:** `MatteStoneArena` (matte flagstone + crisp Lit PBR shadows), `CinematicArena`, `VoidShowcase`, `NeutralStudio`, `DarkDungeon`, `BrightDaylight`, `StylizedGlow`, `Auto`.
- **Views:** `TopDownIso`, `EWNS`, `Isometric4Corners`, `Player`, `SideElevation`, `OrthoTop`, `CinematicShowcase` (with optional `fovOverride`).
- **Modes & Acts:** `Beauty`, `OverdrawHeatmap`, `BoundsWireframe`, `TrackAttribution`, plus targeted Combat Act captures via `captureAct`.

### 4. Token-Lean Bridge & Zero-Reload Tuning

- **Compact by default:** `detail: "compact"` cuts status and audit JSON payloads by **87%–98.9%**. Heavy diagnostics exceeding `40000` bytes spill pretty-printed JSON to `.isofx/responses/`, while catalog/source read tools (`inspect_api_and_catalog`, `read_fx_asset`, `inspect_definition_source`) allow up to `160000` bytes inline so web-only agents never get stuck on local file paths.
- **Zero-reload shader tuning:** `live_update_uniforms` pushes `float`, `int`, `color`, and `vector` edits straight to the mounted `IsoFxPreviewWindow` without triggering a Unity Domain Reload.
- **Stress-tested transport:** Passes **50/50** stress cycles across both mock and live Unity bridges (`npm run stress:mock`, `npm run stress:live`).

---

## Repository Layout

```text
IsoFxStudio/
├── FXStudio/          # Unity 6 URP FxStudio Runtime, Editor & clean Definitions/ asmdef
├── mcp/               # Node 18+ TypeScript MCP server (isofx-mcp-server)
├── docs/              # Screenshots & benchmark media
├── references/        # Modular agent authoring guides (01..04.md)
├── SKILL.md           # Concise agent authoring skill
├── AUTHORING.md       # Complete technical reference
└── README.md
```

## Quick Start

1. Import **`IsoFxStudio-v2.3.1.unitypackage`** from [GitHub Releases](../../releases/latest) into your Unity 6 URP project (or copy `FXStudio/` into `Assets/External/FxStudio/`).
2. Install dependencies and build the MCP server (Node 18+):

```bash
cd mcp
npm install
npm run build
```

3. Register `isofx-mcp-server` in your MCP client (Antigravity, Claude Code, Cursor, or Codex) and point `ISOFX_PROJECT_ROOT` at your Unity 6 URP project containing `Assets/` and `ProjectSettings/`:

```json
{
  "mcpServers": {
    "isofx-studio": {
      "command": "node",
      "args": ["<path-to-repo>/mcp/dist/index.js"],
      "env": {
        "ISOFX_PROJECT_ROOT": "/path/to/your/unity-project"
      }
    }
  }
}
```

4. Verify the transport loop against the mock harness or a running Unity Editor (from inside `mcp/`):

```bash
cd mcp
npm run stress:mock
npm run stress:live
```

5. Give your agent [`SKILL.md`](SKILL.md) (with `references/01..04.md`) for concise authoring guidance, or [`AUTHORING.md`](AUTHORING.md) for the complete technical reference.

---

## Benchmark Showcase

All 16 FxStudio runs below follow a **strict one-shot protocol**: a single prompt per run, retries allowed *only* if a compile or FX audit error occurs, zero manual tuning, zero follow-up prompts, and zero inspection of existing definitions or shaders.

### Grid A — Simple FX (`HealSanctuaryPulseFx1..8`, 8 One-Shots): `Model × Skill × Prompt`

| Model Tier × Skill | Simple Prompt (Zero-Info) | Detailed Prompt (Visual Only) |
| :--- | :--- | :--- |
| **Small** (`Helium Low` / `Haiku 5.5 High` tier) · Skill Off | **#1** `HealSanctuaryPulseFx1`<br/>![HealSanctuaryPulseFx1](docs/benchmarks/heal_sanctuary_pulse_1.gif) | **#2** `HealSanctuaryPulseFx2`<br/>![HealSanctuaryPulseFx2](docs/benchmarks/heal_sanctuary_pulse_2.gif) |
| **Small** (`Helium Low` / `Haiku 5.5 High` tier) · Skill On | **#3** `HealSanctuaryPulseFx3`<br/>![HealSanctuaryPulseFx3](docs/benchmarks/heal_sanctuary_pulse_3.gif) | **#4** `HealSanctuaryPulseFx4`<br/>![HealSanctuaryPulseFx4](docs/benchmarks/heal_sanctuary_pulse_4.gif) |
| **Frontier** (`Neon High`) · Skill Off | **#5** `HealSanctuaryPulseFx5`<br/>![HealSanctuaryPulseFx5](docs/benchmarks/heal_sanctuary_pulse_5.gif) | **#6** `HealSanctuaryPulseFx6`<br/>![HealSanctuaryPulseFx6](docs/benchmarks/heal_sanctuary_pulse_6.gif) |
| **Frontier** (`Neon High`) · Skill On | **#7** `HealSanctuaryPulseFx7`<br/>![HealSanctuaryPulseFx7](docs/benchmarks/heal_sanctuary_pulse_7.gif) | **#8** `HealSanctuaryPulseFx8`<br/>![HealSanctuaryPulseFx8](docs/benchmarks/heal_sanctuary_pulse_8.gif) |

### Grid B — Complex FX (`VoidMeteorCataclysmFx1..8`, 8 One-Shots): `Model × Skill × Prompt`

| Model Tier × Skill | Simple Prompt (Zero-Info) | Detailed Prompt (Visual Only) |
| :--- | :--- | :--- |
| **Small** (`Helium Low` / `Haiku 5.5 High` tier) · Skill Off | **#1** `VoidMeteorCataclysmFx1`<br/>![VoidMeteorCataclysmFx1](docs/benchmarks/void_meteor_cataclysm_1.gif) | **#2** `VoidMeteorCataclysmFx2`<br/>![VoidMeteorCataclysmFx2](docs/benchmarks/void_meteor_cataclysm_2.gif) |
| **Small** (`Helium Low` / `Haiku 5.5 High` tier) · Skill On | **#3** `VoidMeteorCataclysmFx3`<br/>![VoidMeteorCataclysmFx3](docs/benchmarks/void_meteor_cataclysm_3.gif) | **#4** `VoidMeteorCataclysmFx4`<br/>![VoidMeteorCataclysmFx4](docs/benchmarks/void_meteor_cataclysm_4.gif) |
| **Frontier** (`Neon High`) · Skill Off | **#5** `VoidMeteorCataclysmFx5`<br/>![VoidMeteorCataclysmFx5](docs/benchmarks/void_meteor_cataclysm_5.gif) | **#6** `VoidMeteorCataclysmFx6`<br/>![VoidMeteorCataclysmFx6](docs/benchmarks/void_meteor_cataclysm_6.gif) |
| **Frontier** (`Neon High`) · Skill On | **#7** `VoidMeteorCataclysmFx7`<br/>![VoidMeteorCataclysmFx7](docs/benchmarks/void_meteor_cataclysm_7.gif) | **#8** `VoidMeteorCataclysmFx8`<br/>![VoidMeteorCataclysmFx8](docs/benchmarks/void_meteor_cataclysm_8.gif) |

### Grid C — External Three.js → FxStudio Ports (Clean-Room MCP-Only)

Both ports below were generated by isolated clean-room agents (`Gemini Helium High`) using **only `isofxstudio` MCP tools** (zero workspace file reads, zero existing FX references, zero manual edits).

| FX Port | Original Three.js Credit | Preview |
| :--- | :--- | :--- |
| **Xianxia Sword Rain** (`xianxia_sword_rain_c_h` · 8.5s · 18 custom shaders) | Original `xianxia-sword-rain.js` by **00GameDevs (`@00vchannel`)** (MIT License) · Three.js authors (MIT) | ![Xianxia Sword Rain](docs/benchmarks/xianxia_sword_rain_c_h.gif) |
| **Energy Tornado** (`energy_tornado_c_h` · 6.5s · 17 custom shaders) | Original `energy-tornado.js` by **00GameDevs (`@00vchannel`)** (MIT License) · Three.js authors (MIT) | ![Energy Tornado](docs/benchmarks/energy_tornado_c_h.gif) |

<details>
<summary><strong>Benchmark Prompt Pack (Exact Verbatim Prompts)</strong></summary>

#### 1. `fx_heal_sanctuary_pulse` (`HealSanctuaryPulseFx`)

- **Simple Prompt (Zero-Info):**
  > Create the effect fx_heal_sanctuary_pulse (HealSanctuaryPulseFx). No extra description — design it yourself. Do not inspect existing definitions or shaders.

- **Detailed Prompt (Visual Description Only — strictly zero numbers, parameters, or API names):**
  > Create the effect fx_heal_sanctuary_pulse (HealSanctuaryPulseFx). It is a serene, radiant healing sanctuary pulse blooming across stone ground. It opens with a soft, warm burst of light that immediately reveals a luminous ring of emerald green and warm gold expanding smoothly outward from the center. Inside the sanctuary circle, delicate sacred botanical filigree glows gently along the ground as faint wisps of restorative mist curl upward and drift away. Tiny sparkling motes of golden-mint light float peacefully upward through the warmth before everything softens into a tranquil, lingering afterglow that fades cleanly away. Do not inspect existing definitions or shaders.

#### 2. `fx_void_meteor_cataclysm` (`VoidMeteorCataclysmFx`)

- **Simple Prompt (Zero-Info):**
  > Create the effect fx_void_meteor_cataclysm (VoidMeteorCataclysmFx). No extra description — design it yourself. Do not inspect existing definitions or shaders.

- **Detailed Prompt (Visual Description Only — strictly zero numbers, parameters, or API names):**
  > Create the effect fx_void_meteor_cataclysm (VoidMeteorCataclysmFx). It is a catastrophic void-infused meteor crashing down from the sky onto a rough stone arena. An ominous shadowy violet omen gathers and tightens across the ground as a blazing obsidian-and-amethyst meteor tears steeply downward with a violent comet trail. The moment it strikes, a blinding white-violet impact flash erupts with a sharp sense of crushing weight. Jagged chunks of dark basalt streaked with glowing amethyst fissures burst upward out of the ground in uneven, layered rings that catch the light and cast crisp shadows onto the stone. Scattered dark rock debris rockets outward, bounces across the ground, and skids to a stop. Twin expanding shockwave ripples race across the arena floor while a subtle warped gravity-rift shimmer distorts the air around the blast. Billowing smoky plumes of charcoal and bruised violet dust surge outward and curl upward as sharp magenta-white sparks whip violently away through the smoke. After the dust begins to clear, the shattered crater rocks tremble slightly and slowly sink back down into the cooling, scorched earth. Do not inspect existing definitions or shaders.

</details>

---

## Reference

<details>
<summary><strong>MCP Tools Reference (25 Tools)</strong></summary>

#### Audit, Status & Catalog (4)

| Tool | Purpose |
| :--- | :--- |
| `compile_and_audit` | Compile C#/HLSL assets and run the 60Hz deterministic simulation audit. |
| `get_fx_status` | Return daemon, compile, and FX status (`detail: "compact"` by default). |
| `inspect_api_and_catalog` | Inspect available FxStudio APIs, procedural primitives, archetypes, and catalog entries. |
| `inspect_definition_source` | Inspect an FX definition's C# source structure. |

#### Asset & Shader Authoring (7)

| Tool | Purpose |
| :--- | :--- |
| `list_fx_assets` | List files inside an FX definition folder. |
| `read_fx_asset` | Read an FX C# definition or `.fxshaders.hlsl` file. |
| `write_fx_asset` | Write or update a single FX asset file. |
| `write_fx_assets_batch` | Write multiple FX assets in one batch to minimize reload churn. |
| `delete_fx_asset` | Delete a file from an FX definition folder. |
| `sync_custom_assets` | Sync generated procedural meshes, crack maps, and custom assets into Unity. |
| `generate_custom_shader` | Generate and compile URP shaders from `<FxClassName>.fxshaders.hlsl`. |

#### Live Tuning & Visual Capture (8)

| Tool | Purpose |
| :--- | :--- |
| `live_update_uniforms` | Push `float`, `int`, `color`, and `vector` uniform edits live on `IsoFxPreviewWindow` with zero Domain Reload. |
| `captureAll` | Capture a full visual sweep across configured views and stages. |
| `captureAtFrame` | Capture the effect at a specific frame or timestamp. |
| `captureTimelineStrip` | Capture a sequential timeline strip across the FX lifecycle. |
| `captureAct` | Capture targeted Combat Act moments. |
| `capture_custom_shapes` | Render isolated previews of custom 2D maps and procedural shapes. |
| `capture_window` | Capture the currently mounted `IsoFxPreviewWindow` directly. |
| `capture_anomalies` | Capture diagnostic frames flagged during simulation audit. |

#### Scaffold, Export & Baking (6)

| Tool | Purpose |
| :--- | :--- |
| `scaffold_fx` | Scaffold a self-contained `Assets/External/FxStudio/Definitions/<FxClassName>/` directory. |
| `export_contact_sheet` | Export a combined contact sheet image for visual inspection. |
| `export_debug` | Export diagnostic modes (`OverdrawHeatmap`, `BoundsWireframe`, `TrackAttribution`) and debug payloads. |
| `export_comparison_video` | Export a side-by-side comparison video across variants or iterations. |
| `export_showcase_reel` | Export a showcase reel using configured stage and camera presets. |
| `bake_prefab` | Bake the authored FxStudio effect into a standalone Unity prefab. |

</details>

<details>
<summary><strong>Environment Variables (7)</strong></summary>

| Variable | Default | Description |
| :--- | :--- | :--- |
| `ISOFX_PROJECT_ROOT` | Auto-detected | Unity project root containing `Assets/` and `ProjectSettings/`. |
| `ISOFX_MCP_PORT` | Auto-scan `17890..17899` | Pin a specific `IsoFxPreviewDaemon` port. |
| `ISOFX_MCP_URL` | Unset | Explicit daemon base URL (e.g. `http://127.0.0.1:17891`). |
| `ISOFX_UNITY_EXE` | Auto-discovered (`UNITY_EDITOR_EXE` also accepted) | Unity Editor binary used for headless batchmode fallback. |
| `ISOFX_MAX_INLINE_JSON_BYTES` | `40000` (min `4000`) | Byte threshold before responses auto-spill to `.isofx/responses/`. |
| `ISOFX_RELOAD_TIMEOUT_MS` | `180000` (min `10000`) | Maximum wait time across Unity Domain Reloads. |
| `ISOFX_AUDIT_WAIT_MS` | `150000` (min `10000`) | Maximum wait time for 60Hz simulation audits. |

</details>

---

## Documentation

- [`SKILL.md`](SKILL.md) — Concise agent authoring skill and modular guides (`references/01..04.md`).
- [`AUTHORING.md`](AUTHORING.md) — Complete technical reference for FxStudio C# definitions, HLSL shader bundles, procedural meshes, and simulation audits.

---

## Credits & Third-Party Licenses

The two Grid C port previews (**Xianxia Sword Rain** and **Energy Tornado**) are Unity 6 URP FxStudio ports recreated from original Three.js VFX assets:

- **Original VFX (`xianxia-sword-rain.js`, `energy-tornado.js`)**: **00GameDevs (`@00vchannel`)** — Copyright (c) 2026 00GameDevs (`@00vchannel`), licensed under the **MIT License**.
- **Third-party dependency (`three`)**: **Three.js authors** — Copyright © 2010–2026 three.js authors, licensed under the **MIT License**.
