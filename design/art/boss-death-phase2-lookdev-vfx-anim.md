# Boss Death Phase 2 ("Storm-Crowned Eclipse Reaper") — Look-Dev, Art, Shader, Lighting, Asset, Animation & VFX Specification

> **AGS v4.0 Technical Art & Visual Production Blueprint** (`ags-art-ux` + `ags-vfx`)  
> **Council:** `art-director` + `tech-artist` + `unity-shader-specialist` + `lighting-artist` + `tech-animator` + `vfx-specialist`  
> **Target:** Unity `6000.6.9f1` · URP 2D `17.6.0` · Linear HDR + ACES Tonemapper · Bloom Threshold `1.05` (`style-bible.yaml:25-28`) · Windows D3D11 + WebGL2 · `WCAG 2.3.1` Flash Cap `<= 3 Hz` (`juice-matrix.md:37`)  
> **Master GDD:** [boss-death-phase2.md](../gdd/boss-death-phase2.md)

---

## 1. Ground-Truth Phase 1 Visual Baseline

- **Style & Scale Contract:** `design/art/style-bible.yaml:5-12` (`max_delta_e: 28`), `:22-31` (`key_temp_k: 3400`, `fill_temp_k: 7600`, `ACES`, `bloom_threshold: 1.05`, `min_fg_bg_luma_delta: 0.14`, `max_clipped_highlight_pct: 5.0`), `:36-42` (`32 PPU, FilterMode.Point, Uncompressed, bottom_center`).
- **Look-Dev & PSO Warmup:** `design/art/lookdev-shader-spec.md:9-52` (`Renderer2D.asset` `m_MaxShadowRenderTextureCount: 2`, `m_ShadowsEnabled: 0` on decorative lights); `VisualStyleLockAndLightingAuditFixer.cs:64-80`; `PrewarmShaders.shadervariants`.
- **Existing Shaders & Materials:** `PaletteSwapLit2D.shader`, `MobFleshSwapLit2D.shader` (Phase 1 `Mat_BossDeath_Lit2D.mat`, `_FleshColor = #EDFBFD`, `_SelfLitWeight = 0.45`), `EmissiveHdr2D.shader` (`Mat_BossDeath_Additive.mat`, `_DstBlend = 1`), `PaletteSwapGlow2D.shader` (`GetDimensions()` texel-size pattern, zero SRP Batcher warnings).
- **Existing Scene Lighting & Rigs:** `BossDeathSceneBuilder.cs` (`Boss_Death.prefab` `HitboxHalfHeightUnits = 2.0625u`, `Global Light 2D` `0.43f #8EA8D8`, `Light_MoonlitArenaKey`, 6 `Brasero_*` sconces `#4AD4FF`, `Sky_Skeleton` 10 Spine layers on `DeathArenaSkyRig`, `BossArenaContactShadow`, `DeathDefeatLightningFx` `StrikeLight` peak `3.2f`).

---

## 2. Silhouette, Anatomy & Visual Evolution Sheet

### 2.1 Bespoke Asset Suite & Strict Visual Lineage Lock (*Storm-Crowned Eclipse Reaper*)
**Explicit Asset Policy:** Because Boss Death shape-shifts into a new second form, Phase 2 MUST ship its **own dedicated, bespoke sprite/normal/animation/VFX pack** (`Assets/_Project/Art/Characters/Bosses/Death/Phase2/`, separate `Boss_Death_Phase2.prefab` & `BossDeathP2.controller`) — **never** a lazy shader/palette recolor over Phase 1's `Adele` sprite frames.

**Strict Phase 1 Visual Lineage Constraint (*Bám sát Death Phase 1 — không biến thành quái lạ*):**
- Phase 1 `Adele/idle_00.png` measures **`152 x 288 px`** (`4.75u x 9.0u` at `32 PPU`) and `AdeleSythe/lanceFaux_00.png` measures **`240 x 104 px`** (`7.50u x 3.25u`), anchored at `HitboxHalfHeightUnits = 2.0625u` (`BossDeathAssetImporter.cs:29`).
- Phase 2 uses a **conservative, faithful proportion envelope** — **`176 x 312 px`** (`5.50u x 9.75u` at `32 PPU`, `bottom_center` pivot, only `+15%` width & `+8%` crown height over Phase 1 `Adele`) and **`264 x 116 px`** for the Voltaic Scythe — so the silhouette reads immediately as **Death himself evolved**, never a hulking or unrecognizable creature.
- **Lineage Anchors Retained 1:1 from Phase 1 `Adele`:**
  1. Same `#0D0A0E` `1px` crisp pixel-art ink contour + `_normal.png` beveled normal-map discipline (`32 PPU Point Uncompressed`).
  2. Identical floating vertical reaper posture (`bottom_center` foot anchor, slender elongated skeletal hands, pale cracked skull face + glowing eye sockets).
  3. Identical tattered vertical lower cloak ribbon taper and single long curved grim-reaper scythe grammar (plus subtle **`#73F2FF` Beat 7 residual lightning cyan** highlights inside the ribcage core and sky-bolt tips bridging Phase 1's palette into Phase 2's crimson-gold `#D12F3F` / `#D9A74A`).

| Anatomical Zone | Phase 1 (*Spectral Harvester* — `152 x 288`) | Phase 2 (*Storm-Crowned Eclipse Reaper* — `176 x 312`) | Pixel / Normal / Emissive Treatment |
| :--- | :--- | :--- | :--- |
| **1. Head & Storm Crown** | Hooded pale skull (`#EDFBFD`), rounded cowl, cyan eyes. | Same pale cracked Death skull & glowing eyes (`#E8DFD1`), cowl burned jaggedly back to shoulders by Beat 7 lightning, crowned by **5 asymmetrical levitating obsidian-gold lightning prongs** (`10–18 px` above skull) bridged by thin crackling gold/cyan arcs (`#FFDB59`/`#73F2FF`). | `1px` `#0D0A0E` ink outline, crisp `_normal.png` normals matching Phase 1 `Adele*_n.png`. |
| **2. Exposed Ribcage Core** | Closed dark-violet robe chest; `ChestVortexHalo` only during `SoulUltimate`. | Ribcage cloak parting slightly along sternum to reveal the **captured Beat 7 Storm-Core** nestled inside Death's ribs — molten amber-gold (`#F69F00`/`#FFDB59`) with crimson corona (`#D12F3F`) and faint `#73F2FF` electric filaments. | Dedicated `BossCoreLight` at `ChestAnchor (0, +0.85u)`; `1.5 Hz` Stage 2A -> `2.4 Hz` Stage 2B heartbeat (`<= 3 Hz`). |
| **3. Tattered Obsidian Mantle** | Narrow vertical violet-slate cloak hugging silhouette (`~96 px`). | **Identical vertical reaper cloak cadence** evolved into forked obsidian-slate cloth (`#1C1420` outer matching Phase 1 ink depth, `#581018` inner crimson lining, `#D9A74A` scorched gold filigree hem, `~118 px` shoulder span) with lower hem dissolving into storm ash. | Lit via `BossMetamorphosisDissolve2D` with directional `_normal.png` folds matching `BossRimLight` & `BossCoreLight`. |
| **4. Twin-Mode Voltaic Scythe** | Smooth silver-cyan curved scythe (`240 x 104 px`). | **Voltaic Eclipse Scythe (`264 x 116 px` @ `32 PPU`)**: retains exact Phase 1 scythe curvature & dark bone haft, upgraded with scorched-gold lightning coils and a crimson-to-molten-gold plasma edge (`#D12F3F -> #FFCC7A`) that straightens during `P2_05` Skewer. | Lit spine + additive `Mat_BossDeathP2_Additive` plasma edge overlay (`HDR 1.8x`). |
| **5. Orbiting Storm Shards (`P2_PASSIVE`)** | Cyan `SoulOrbEntity` spheres orbiting shoulders. | **Angular obsidian-gold storm obelisks (`32 x 48 px`)** — direct evolution of Phase 1's floating Soul Orbs; `2` max in Stage 2A, `3` max in Stage 2B. | Rendered via `PaletteSwapLit2D` LUT (`Row 2` in 2A, `Row 3` in 2B) + `1 HP` break sparks. |

> **Plus Phase 2 HUD & Prison Flask Assets (Reusing Authentic Prison `fiole*` Art):** The Stage 1–3 Health Flask system reuses verified `Assets/_Project/Art/Environment/Prison/Sprites/fioleA_00.png` + `fioleAliquidGreen_00.png` for the `NhaGiamGiengChuong` `+1 -> 3/3` upgrade pickup (`FlaskCapacityPickup`) and `fioleB_00.png` + `fioleBliquidGreen_00.png` inside `PlayerHUD` Flask Charge Slots (`crimson_pro_bold.ttf` / `jetbrains_mono_regular.ttf`).

### 2.2 200ms Squint Test & Silhouette Delta
- **Phase 1 Silhouette:** Narrow vertical teardrop (cool cyan-violet, rounded hood, closed chest).
- **Phase 2 Silhouette:** Wide inverted-triangle crowned trident (5 jagged crown prongs + flaring wing-pauldrons + bright hollow chest core + jagged molten-gold scythe edge).
- **Value Anchor Hierarchy:** Brightest three-point triangle (`Luma 0.85–0.92`: Crown + Ribcage Core + Scythe Edge) over dark obsidian mass (`Luma 0.09–0.14`) separated from blood-eclipse sky (`Luma 0.097`) by `BossRimLight` (`Actors` layer only). Readable in `<120ms` even in monochrome.

### 2.3 Colorblind-Safe Telegraph Geometry Language (WCAG / Deuteranopia / Protanopia Safe)

| Mechanic Archetype | Primary Geometric Signature | Motion / Pattern Cue | Safe vs Danger Contrast |
| :--- | :--- | :--- | :--- |
| **Vertical Sky Strike (`P2_01` dive plumb, `P2_02` spires, `P2_ULT` B1)** | **Twin parallel vertical dashed rails** + downward **zenith chevron (`v`)** + starburst ground crack decal on `FloorY`. | Rails contract inward during anticipation; crack flashes solid white-gold `0.12s` pre-impact. | Hollow dashed corridor = warning; solid HDR bolt = active hit. |
| **Vector Rail / Blink (`P2_03` blink tether, `P2_05` lance rail)** | **Tapered double-edged spear-ribbon** with **3 forward-scrolling chevrons (`>>>`)** + diamond target anchor behind Hero (`P2_03`) or locked rail (`P2_05`). | Chevrons scroll along vector (`12 u/s`); ribbon snaps thin `0.10s` pre-release; distinct audio chime. | Bright `#FFDB59` centerline + dark `#581018` outer edge. |
| **Altitude / Crouch Ribbon (`P2_04` Cross-Rend & 2B Return-Snap)** | **Glowing `X` crossing reticle** for diagonal blades; **horizontal twin-bar serrated wire** at `y = 2.4u` (`0.65u` tall) with clear open air underneath (`0.0–1.75u`). | Wire vibrates vertically `0.15s` before snapping across arena. | Crisp horizontal band clearly above crouched Hero (`0.9u`). |
| **Concentric Safe-Ring (`P2_05` 2B static ring, `P2_ULT` B3 Collapse)** | **Inverted pattern polarity:** Lethal center/band = **diagonal-hatched solid fill** with outward spikes; Safe zone = **clean hollow dashed double-circle**. | Inner timing ring expands linearly to kiss outer boundary on exact detonation frame. | Reads identically in 100% grayscale. |

---

## 3. 5-Beat Cathedral Color Script & `style-bible.yaml` Palette Delta

All CIE76 `Delta-E` values verified mathematically against `design/art/style-bible.yaml:6-11` (`max_delta_e: 28`). Every focal-luma delta satisfies `>= 0.30` (well above `min_fg_bg_luma_delta: 0.14`).

| Act / Beat | 60% Sky & Backdrop | 30% Cathedral Masonry | 10% Boss & Emissives | UI Accents (HUD / Bar / Ribbon) | Focal-Luma Delta (`>=0.30`) | Max CIE76 `dE` (`<=28`) |
| :--- | :--- | :--- | :--- | :--- | :---: | :---: |
| **(a) False-Victory Interlude** | `#0A101B` (`L=0.061`) ash-navy sky; vortex dimmed `45%` | `#3E4E5E` (`L=0.297`) cool moonlit slate stone | `#6E6684` (`L=0.415`) scorched corpse + `#D9A74A` (`L=0.670`) rogue chest ember + `#2DD4BF` Vitality Remnant | Boss HUD hidden; `DAExit` amber beacon `#FFCC7A` | `0.354–0.609` | `13.10` (**PASS**) |
| **(b) Awakening Beats `E3–E4`** | `#1E1120` (`L=0.082`) bruised plum-void sky | `#543A40` (`L=0.251`) ash-rose stone catching warm bounce | `#F69F00` (`L=0.651`) core, `#FFDB59` (`L=0.852`) crown bolt, `#D12F3F` (`L=0.324`) dissolve rim | `#ECBE56` title ribbon + `#D12F3F` -> `#D9A74A` bar refill | `0.569–0.770` | `12.00` (**PASS**) |
| **(c) Phase 2 Stage 2A (`100–45%`)** | `#261420` (`L=0.097`) blood-eclipse wine + `#382B28` horizon smog | `#63534A` (`L=0.336`) warm basalt + `#7A5940` amber stone edges | `#1C1420` obsidian mantle, `#E8DFD1` (`L=0.878`) skull/ribs, `#D12F3F` crimson aura, `#D9A74A` molten-gold crown/core | `#D12F3F` bar fill, `#D9A74A` leading shimmer & frame trim, `#0D0A0E` backing | `0.573–0.781` | `12.00` (**PASS**) |
| **(d) Stage 2B Overdrive (`<=45%`)** | `#36101C` (`L=0.098`) abyssal crimson eclipse sky | `#581018` blood shadow + `#8E3E36` (`L=0.308`) ember-raked arches | `#FFCC7A` (`L=0.819`) solar-gold corona, `#DE282C` danger core, `#F24747` storm arcs | `#F69F00` overdrive border (`2.0 Hz`), `#DE282C` low-HP pulse | `0.323–0.721` | `19.94` (**PASS**) |
| **(e) True Dawn Victory (`Sequence F`)** | `#1D2E42` (`L=0.172`) clear dawn-indigo + `#4B7B8C` moonbreak horizon | `#6E7A85` (`L=0.472`) clean silver-lit cathedral stone | `#FFCC7A` (`L=0.819`) rising golden ash motes; zero boss corpse/danger hues | `#E2D4B8` victory parchment + `#ECBE56` crest | `0.647` / `0.300` | `0.00` (**PASS**) |

### Canonical `design/art/style-bible.yaml` Additions (Checkpoint #1)
Add 4 exact primary anchors so Phase 2 swatches verify at `dE = 0.00`:
- `palette.background`: `"#261420"`, `"#36101C"`
- `palette.accent`: `"#D9A74A"`
- `palette.danger`: `"#D12F3F"`

---

## 4. Production Shader Recipes (URP 2D `17.6.0` · SRP Batcher · WebGL2 · `ags media check shader`)

Both shaders enforce pure HLSL (`Core2D.hlsl`, zero `CGPROGRAM`/`UnityCG.cginc`), identical `CBUFFER_START(UnityPerMaterial)` across all passes, `GetDimensions()` instead of `_MainTex_TexelSize`, zero texture-fetch loops, NaN-safe `pow(saturate(x), max(0.001h, p))`, and `MaterialPropertyBlock` runtime updates.

### 4.1 `DeadCells/BossMetamorphosisDissolve2D`
- **Path:** `Assets/_Project/Art/Shaders/BossMetamorphosisDissolve2D.shader`
- **Passes:** `Pass 0: LightMode = Universal2D` (lit-hybrid dissolve + HDR molten burn rim + `_Flash`), `Pass 1: LightMode = NormalsRendering` (synchronized `clip(edgeDist)` so 2D normal lighting vanishes identically on dissolved pixels).
- **Tags:** `"Queue"="Transparent"`, `"RenderType"="Transparent"`, `"RenderPipeline"="UniversalPipeline"`, `"CanUseSpriteAtlas"="True"`.
- **Shared `UnityPerMaterial` CBUFFER:**
  ```hlsl
  CBUFFER_START(UnityPerMaterial)
      half4 _FleshColor;       // [MainColor] Core accent replacing pure magenta (0.851, 0.655, 0.290, 1)
      half4 _EdgeColorInner;   // [HDR] (2.10, 1.48, 0.42, 1) molten gold inner burn
      half4 _EdgeColorOuter;   // [HDR] (1.65, 0.28, 0.34, 1) blood-crimson outer burn
      half  _DissolveAmount;   // Range(0, 1): 0 = Solid, 1 = Gone
      half  _EdgeWidth;        // Range(0.01, 0.35), default 0.12
      float _NoiseScale;       // Pixel grid scale, default 24.0
      half  _VerticalBias;     // Range(0, 1), default 0.35 (bottom-up or top-down sweep)
      half  _SelfLitWeight;    // Range(0, 1), default 0.48
      half  _Flash;            // Range(0, 1), hit flash
      half4 _FlashColor;       // Default (1, 1, 1, 1)
  CBUFFER_END
  ```
- **Core Math (Zero Extra Texture Fetches):**
  ```hlsl
  float2 cell = floor(input.uv * max(_NoiseScale, 1.0));
  float n = frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
  half dissolveField = saturate(lerp(n, (n * 0.65 + (1.0 - input.uv.y) * 0.35), _VerticalBias));
  half threshold = _DissolveAmount * (1.0h + max(_EdgeWidth, 0.01h));
  half edgeDist = dissolveField - threshold;
  clip(edgeDist);
  half edgeT = 1.0h - saturate(edgeDist / max(_EdgeWidth, 0.01h));
  half edgePow = pow(saturate(edgeT), max(0.001h, 1.6h));
  half isEdge = step(0.001h, _DissolveAmount) * step(0.001h, edgeT);
  half3 edgeHdr = lerp(_EdgeColorOuter.rgb, _EdgeColorInner.rgb, edgePow);
  ```
- **Usage:** Beat `E3` (Phase 1 corpse dissolves `0 -> 1`), Beat `E4` (Phase 2 form materializes `1 -> 0`), Beat `F3` (True Final Disintegration bottom-up `0 -> 1` over `1.6s`).

### 4.2 `DeadCells/StormLightningArc2D`
- **Path:** `Assets/_Project/Art/Shaders/StormLightningArc2D.shader`
- **Pass:** Single `Universal2D`, `Blend SrcAlpha One` (Additive HDR), `Cull Off`, `ZWrite Off`, `"CanUseSpriteAtlas"="False"`.
- **Shared `UnityPerMaterial` CBUFFER:**
  ```hlsl
  CBUFFER_START(UnityPerMaterial)
      half4 _CoreColor;    // [MainColor][HDR] (2.15, 1.92, 1.15, 1)
      half4 _CoronaColor;  // [HDR] (1.60, 0.34, 0.42, 1)
      half  _Amplitude;    // Range(0, 0.35), default 0.14
      float _Segments;     // Default 14.0
      half  _CoreWidth;    // Range(0.01, 0.25), default 0.055
      half  _CoronaWidth;  // Range(0.05, 0.48), default 0.24
      float _JitterHz;     // Hard clamped [0.5, 3.0] inside shader (WCAG 2.3.1!)
      half  _Intensity;    // Range(0, 1), multiplied by ReducedFlashScale
  CBUFFER_END
  ```
- **Core Math (Zero Loops, Hard `<= 3 Hz` Guard):**
  ```hlsl
  float stepSeed = floor(_Time.y * clamp(_JitterHz, 0.5, 3.0));
  float ySeg = input.uv.y * max(_Segments, 2.0);
  float idx0 = floor(ySeg);
  float h0 = frac(sin(idx0 * 91.3 + stepSeed * 17.7) * 43758.5453) * 2.0 - 1.0;
  float h1 = frac(sin((idx0 + 1.0) * 91.3 + stepSeed * 17.7) * 43758.5453) * 2.0 - 1.0;
  float centerX = 0.5 + lerp(h0, h1, frac(ySeg)) * _Amplitude * sin(saturate(input.uv.y) * 3.14159265);
  half dist = abs((half)input.uv.x - (half)centerX);
  half coreMask = 1.0h - smoothstep(max(_CoreWidth * 0.45h, 0.005h), max(_CoreWidth, 0.01h), dist);
  half coronaMask = pow(saturate(1.0h - dist / max(_CoronaWidth, 0.05h)), max(0.001h, 2.2h));
  ```

### 4.3 Materials, LUT & PSO Prewarm
- **`Pal_BossDeathP2_LUT.png` (`256 x 4 px`, Point, Uncompressed):** Drives `Mat_BossDeathP2_Shards_LUT.mat` (`DeadCells/PaletteSwapLit2D`, `_PaletteRows = 4`): Row 0 Dormant Obsidian, Row 1 Awakening Ember, Row 2 Stage 2A Blood-Eclipse, Row 3 Stage 2B Overdrive.
- **Dedicated Phase 2 Materials (Zero Phase 1 Mutation):** `Mat_BossDeathP2_DissolveLit2D.mat`, `Mat_BossDeathP2_LightningArc.mat`, `Mat_BossDeathP2_Additive.mat` (`EmissiveHdr2D`, `_DstBlend = 1`, `_EmissionColor = (1.65, 1.35, 0.85, 1)`).
- **PSO Warmup:** Register `"DeadCells/BossMetamorphosisDissolve2D"` and `"DeadCells/StormLightningArc2D"` in `VisualStyleLockAndLightingAuditFixer.AlwaysIncludedShaderNames` and regenerate `PrewarmShaders.shadervariants` (`passType: 13`).

---

## 5. Lighting, `DeathArenaSkyRig` & Contact Shadow Spec

All decorative lights strictly enforce **`m_ShadowsEnabled: 0`** (`Renderer2D.asset` `m_MaxShadowRenderTextureCount: 2`).

| Light2D Object | Sorting Layers | `m_ShadowsEnabled` | Interlude | Awakening `E3–E4` | Stage 2A (`100–45%`) | Stage 2B (`<=45%`) | True Dawn (`F5`) |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- | :--- |
| **`Global Light 2D`** | All | `0` | `#748BB8` `I=0.34` | `#9E6E7A` `I=0.38` | `#B87A72` `I=0.40` | `#A85058` `I=0.36` | `#A6C8DC` `I=0.56` |
| **`Light_MoonlitArenaKey`** | `Background, Ground, Actors` | `0` | `#6E88B5` `I=0.45` | `#F69F00` `I=1.10` | `#D16A5A` `I=0.78` | `#DE282C` `I=0.92` | `#C8E6F5` `I=1.05` |
| **`BossRimLight`** | `Actors` ONLY | `0` | `#9D78FF` `I=0.35, R=2.8` | `#FFDB59` `I=1.85, R=5.2` | `#D12F3F` `I=1.35, R=4.6` | `#F24747` `I=1.65, R=5.0` | Off (`I=0`) |
| **`BossCoreLight`** *(NEW on `ChestAnchor`)* | `Actors, VFX` ONLY | `0` | `#D9A74A` `I=0.25–0.55` (`1.2 Hz`) | Ramp `0.55->2.10` `#FFDB59` | `#F69F00` `I=1.25` (`1.5 Hz`) | `#FFCC7A` `I=1.60` (`2.4 Hz`) | `2.2->0` (`0.8s`) |
| **`StrikeLight`** | `Background..VFX` | `0` | Off | `#FFDB59` peak `3.4` | `#FFCC7A` peak `2.6` | `#F24747` peak `3.0` | `#FFCC7A` peak `2.8` |
| **6 `Brasero_*` Sconces** | `Default..VFX` | `0` | `#3A88A8` `I=1.20` | L->R sweep `#4AD4FF->#F69F00` (`0.9s`) | `#F69F00` `I=1.80` | `#DE282C/#F69F00` `I=1.95` | `#FFCC7A` `I=1.70` |

### `DeathArenaSkyRig` Speed & Tint Curves (`SetStormProfile(...)`, Zero Allocation)
- **Interlude:** `0.55x`, `Sky_vortex` `#5A7A99 a=0.42`, clouds dimmed.
- **Awakening `E3–E4`:** `0.55x -> 1.80x` (`1.6s`), `Sky_vortex` `#FFDB59 a=0.95`.
- **Stage 2A (`100–45%`):** **`1.80x`** (`-12.15` / `+4.05 deg/s`), `Sky_vortex` `#D12F3F a=0.92`, inner clouds `#7A3442`.
- **Stage 2B (`<=45%`):** **`2.30x`** (`-15.53` / `+5.18 deg/s`), `Sky_vortex` `#F69F00 a=1.00`, inner clouds `#96101A`.
- **True Dawn (`Sequence F`):** **`2.30x -> 0.05x`** (`2.2s`), `Sky_vortex` `#FFCC7A a=0.35`, clouds `#6E8FA8`, moonbreak shafts fade in `a=0.42`.
- **`BossArenaContactShadow`:** Suppressed during Interlude corpse; re-enables `#D9A74A` at `E3`, shifts to `#D12F3F` (`1.4 Hz`) in 2A and `#F69F00` (`2.2 Hz`) in 2B; disabled permanently in `F4` (zero corpse).

---

## 6. Asset, 30 FPS Animation & Pooled VFX Manifest (1:1 Aligned to Canonical Combat Moveset)

### 6.1 Sprite Sheets (`32 PPU · FilterMode.Point · Uncompressed · bottom_center · mipmapEnabled = false`)

| Asset Path (`Assets/_Project/Art/Characters/Bosses/Death/Phase2/...`) | Content (Aligned to Canonical Skills) | Frame Dims (`px`) | Sheet Grid | `_normal.png`? | Raw / Tight-Atlas WebGL2 RAM |
| :--- | :--- | :---: | :---: | :---: | :---: |
| `spr_bossdeath_p2_idle_01.png` | Storm-Crowned floating idle + crown crackle (Phase 1 `Adele` posture lineage) | `176 x 312` | `8 x 1` | Yes | `3.35 MB` / `~1.3 MB` |
| `spr_bossdeath_p2_move_01.png` | Forward glide (`8f`) + Backdrift (`6f`) + Flip (`4f`) | `176 x 312` | `9 x 2` | Yes | `7.54 MB` / `~2.8 MB` |
| `spr_bossdeath_p2_awaken_01.png` | Levitation arch -> ribcage split -> crown ignition | `176 x 312` | `8 x 2` | Yes | `6.70 MB` / `~2.5 MB` |
| `spr_bossdeath_p2_dive_01.png` | **`P2_01` Voltaic Guillotine Dive** (ascend, plumb plunge, impact, recover) | `240 x 312` | `7 x 2` | Yes | `8.00 MB` / `~2.9 MB` |
| `spr_bossdeath_p2_spire_01.png` | **`P2_02` Fulminant Spire Lattice** (scythe raised to sky + slam) | `176 x 312` | `7 x 2` | Yes | `5.86 MB` / `~2.2 MB` |
| `spr_bossdeath_p2_blinkreap_01.png` | **`P2_03` Blink-Reap Crescent** (vanish coil, cross-up crescent cleave) | `264 x 312` | `8 x 2` | Yes | `10.05 MB` / `~3.6 MB` |
| `spr_bossdeath_p2_crossrend_01.png` | **`P2_04` Eclipse Cross-Rend** (`X` blade stance, twin release, 2B ribbon snap) | `208 x 312` | `7 x 2` | Yes | `6.93 MB` / `~2.5 MB` |
| `spr_bossdeath_p2_lance_01.png` | **`P2_05` Voltaic Lance Skewer** (aim lock, lance-form rail blitz, skid-halt) | `240 x 312` | `6 x 2` | Yes | `6.86 MB` / `~2.5 MB` |
| `spr_bossdeath_p2_ult_overdrive_01.png` | **`P2_ULT` Eclipse Judgement** (`charge/conduct/overheat`) + **Stage 2B Scream** | `208 x 312` | `8 x 2` | Yes | `7.92 MB` / `~2.9 MB` |
| `spr_bossdeath_p2_stun_defeat_01.png` | Stun (`6f`) + True Final Disintegration (`12f`) + falling Storm-Crown prop (`4f`) | `176 x 312` | `9 x 2` | Yes | `7.54 MB` / `~2.7 MB` |
| `spr_bossdeath_p2_shards_01.png` | **`P2_PASSIVE` Storm Shards** (index-coded for `Pal_BossDeathP2_LUT.png`) | `32 x 48` | `6 x 1` | Yes | `0.08 MB` / `0.08 MB` |
| `vfx_bossdeath_p2_slashes_01.png` | Additive crescents, `X` blades, dive shockwaves, lance streak | `256 x 160` | `6 x 2` | No | `1.88 MB` / `~1.0 MB` |
| `vfx_bossdeath_p2_telegraphs_01.png` | Dashed pillar rails, chevrons (`v`/`>>>`), hatched danger ring, hollow safe ring | `128 x 128` | `4 x 2` | No | `0.50 MB` / `0.50 MB` |
| `vfx_bossdeath_p2_judgement_01.png` | Floor beam sweep, center collapse shockwave, true shatter burst | `256 x 256` | `6 x 2` | No | `3.00 MB` / `~1.6 MB` |
| `Pal_BossDeathP2_LUT.png` | 4-row `PaletteSwapLit2D` LUT (`256 x 4`) | `256 x 4` | `1` | No | `<0.01 MB` |
| **TOTAL PHASE 2 TEXTURES** | **11 Bespoke Character/Prop Sheets + 3 VFX Sheets + 1 LUT** | — | — | 11 paired | **Tight SpriteAtlas: `~29.6 MB` (`<= 32 MB` WebGL2 cap!)** |

### 6.2 Master `30 FPS` Animation Clips (`Assets/_Project/Features/BossDeath/Animations/Phase2/`)
*(Hitboxes are 100% C# timer-authoritative per `.ags/rules/animation-3cs.md:16`, synchronized to these clip indices.)*

| Animation Clip | FPS | Frames | Loop | Anticipation | Active / Hit | Recovery | Animator State |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| `BossDeathP2_Idle.anim` | `30` | `8` | Yes | — | — | — | `p2_idle` |
| `BossDeathP2_MoveFwd.anim` / `MoveBack.anim` | `30` | `8` / `6` | Yes | — | — | — | `p2_walk` / `p2_walkBack` |
| `BossDeathP2_Awaken.anim` | `30` | `16` | No | `0–6` (levitate) | `7–11` (bolt absorb/morph) | `12–15` (roar settle) | `p2_awaken` |
| `BossDeathP2_DivePlunge.anim` (`P2_01`) | `30` | `14` | No | `0–5` (ascend/plumb) | `6–9` (slam + waves) | `10–13` (grounded lock) | `p2_dive` |
| `BossDeathP2_SpireCast.anim` (`P2_02`) | `30` | `14` | No | `0–7` (raise scythe) | `8–10` (summon pillars) | `11–13` (descent) | `p2_spire` |
| `BossDeathP2_BlinkReap.anim` (`P2_03`) | `30` | `16` | No | `0–7` (vanish/tether) | `8–10` (crescent cleave) | `11–15` (follow-through) | `p2_blink_reap` |
| `BossDeathP2_CrossRend.anim` (`P2_04`) | `30` | `14` | No | `0–6` (`X` blade coil) | `7–9` (release / ribbon) | `10–13` (recover) | `p2_cross_rend` |
| `BossDeathP2_LanceLoad.anim` / `Strike.anim` (`P2_05`) | `30` | `6` / `12` | Y / N | `0–5` (rail aim/lock) | `2–6` (`28 u/s` dash) | `7–11` (skid-halt) | `p2_lance_load` / `strike` |
| `BossDeathP2_OverdriveScream.anim` (`<=45%`) | `30` | `16` | No | `0–5` (hunch) | `6–11` (eclipse roar) | `12–15` (flare) | `p2_overdrive_scream` |
| `BossDeathP2_UltConduct.anim` / `Overheat.anim` (`P2_ULT`) | `30` | `8` / `8` | Y / Y | Conduct loop (`6.2s`) | — | Overheat droop (`1.60s`) | `p2_ult_conduct` / `overheat` |
| `BossDeathP2_Stun.anim` | `30` | `6` | Yes | — | — | — | `p2_stun` |
| `BossDeathP2_TrueDefeat.anim` | `30` | `12` | No | `0–3` (core fracture) | `4–9` (upward dissolve) | `10–11` (ash vanish) | `p2_true_defeat` |

### 6.3 Pooled Particle Budget (`<= 96` Simultaneous Active Particles Hard Cap)
| Pooled Emitter | Max Active | Pool | Material | Sorting Layer / Order | Role |
| :--- | :---: | :---: | :--- | :--- | :--- |
| `BossP2_CloakEmbers` *(reconfigured `CloakWisps`)* | **`22`** | `1` | `ParticlesUnlit` | `Actors / 9` | Rising crimson-gold embers (`8/s` 2A, `14/s` 2B) |
| `CathedralStormMotes` *(retinted `CathedralSoulMotes`)* | **`20`** | `1` | `ParticlesUnlit` | `Background / -3` | Wind-swept storm ash |
| `Brasero_SpectralEmbers` *(6 sconces x 3 max)* | **`18`** | `6` | `ParticlesUnlit` | `Background / -4` | Throttled in Phase 2 to protect combat budget |
| `Vfx_P2_LightningSparks` *(Pooled Burst PS)* | **`20`** | `4` (`5/ea`) | `Mat_BossDeathP2_Additive` | `VFX / 24` | Spire impacts, dive slams, blink arcs, shard shatters |
| `Vfx_P2_DissolveAsh` *(Pooled Burst PS)* | **`16`** | `2` (`8/ea`) | `ParticlesUnlit` | `VFX / 22` | Awakening dissolve, `P2_ULT` collapse, True Defeat ash |
| **WORST-CASE PEAK ACTIVE PARTICLES** | **`96 / 96`** | **14** | **0 runtime `Instantiate`** | — | **Strictly within `<= 96` cap** |

---

## 7. Complete 6-Channel Kinesthetic Juice Matrix (Phase 2)

| Event | Ch.1 HitStop / Slow | Ch.2 Camera (`ScreenShakeScale`) | Ch.3 Sprite `_Flash` / Shader MPB | Ch.4 Particles & Shader VFX | Ch.5 Audio Trigger | Ch.6 Pose / Physics |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Awakening `E1–E4`** | `E4`: `0.28s @ 0.25x` slow | `E1` Punch L `0.34u`; `E4` Punch Down `0.38u` + Shake `0.42u` | `E3` P1 dissolve `0->1`; `E4` P2 morph `1->0` + 1 flash (`a=0.52`) | Braziers cyan->amber; zenith `StormLightningArc2D`; `SkyRig` `1.80x`; `16` ash | Door slam -> heartbeat riser -> thunder + `vo_boss2_awakening_roar` + DSP `150 BPM` | Hero safely inside `x<=11.6u`; Boss rises `(3.5, 4.2)` facing `+1` |
| **`P2_01` Guillotine Dive** | `0.065s` on slam hit | Punch Down `0.24u` + Shake `0.26u / 0.22s` | Ground dust + `_Flash` on hit | Vertical plumb rail -> impact burst + twin `1.25u` additive floor waves (`+2` 2B bolts) | `sfx_boss2_plunge_warn` -> `plunge_slam` + `shockwave_crawl` | `32 u/s` plunge -> grounded `0.62s/0.48s` melee punish |
| **`P2_02` Spire Lattice** | `0.045s` on hit | Vertical Shake `0.22u / 0.20s` (staggered `>=0.38s` -> `<=2.6 Hz`) | Ground runes flash `#FFDB59`; `StrikeLight` `2.6->0` | 4 dashed rails -> `StormLightningArc2D` (`_JitterHz=2.5`) + `5` sparks/pillar + shard arcs | `sfx_boss2_lightning_warn` -> rotating `lightning_strike_01/02` | `0.78s` tell, `>=3.6u` safe lanes; 2B 2-wave weave |
| **`P2_03` Blink-Reap** | `0.060s` on hit/Perfect Dodge | Directional Punch `0.18u` + Shake `0.14u` | 3 pooled `EclipseAfterimage` ghosts (`#D12F3F` MPB fade `0.22s`) | Gold destination tether -> additive plasma crescent + `6` sparks | `sfx_boss2_blink_charge` (chime `@0.30s`) -> `blink_slash` | Cross-up `±2.2u` behind Hero; 2B `0.38s` breath -> 2nd blink |
| **`P2_04` Cross-Rend** | `0.045s` on hit | Micro Shake `0.10u / 0.10s` | Weapon HDR `1.8x` | Glowing `X` reticle -> twin `15.5 u/s` blades; 2B `y=2.4u` serrated return ribbon | `sfx_boss2_crossrend_cast_01` -> `sfx_boss2_blink_slash_01` | Rewards floor<->platform swaps & crouching under 2B ribbon |
| **`P2_05` Lance Skewer** | `0.070s` on hit | Punch `0.26u` along rail + Shake `0.18u` | 3 afterimage echoes + Super-Armor gold rim during dash | Tracking rail locks `@0.48s` (`>>>`) -> `28 u/s` blitz -> 2B `2.6u` static ring | `sfx_boss2_blink_charge_01` -> `sfx_boss2_blink_slash_01` + `sfx_boss2_lightning_strike_01` | Skid-halt `0.65s/0.50s` punish window |
| **`P2_PASSIVE` Shard Shatter** | `0.030s` crisp pop | None (keeps aim crisp) | Shard `_Flash` -> instant shatter | `5` gold sparks + flying energy wisp back to Hero/off Boss meter | Crisp glass/metal snap (`sfx_boss2_shard_shatter_01`) | `1 HP` hurtbox; refunds arrow + `-1` Storm Charge |
| **Stage 2B Overdrive (`<=45%`)** | `0.085s` + `0.22s @ 0.45x` | Zoom `1.00->0.90->1.00x` + Shake `0.40u` | Shards LUT Row 2->3; `BossRimLight` `#F24747`; `BossCoreLight` `2.4 Hz` | `SkyRig` `1.80x->2.30x`; double crimson shockwave ring | `sfx_boss2_overdrive_shift` + `vo_boss2_overdrive_scream` + stem fade-in | `0.95s` (`35%` DR), non-damaging `3.0u` pushback, `+2` Storm Charge |
| **`P2_ULT` Eclipse Judgement** | `0.080s` on Beat 3 detonation | **`1.12x` live combat zoom** (`0.45s` out / `0.55s` in) + Beat 3 Shake `0.36u` | `BossCoreLight` `2.40`; `0.38` eclipse veil (HUD stays visible) | B1 4 pillars -> B2 floor beam + center-platform bolts -> B3 hatched collapse + hollow outer safe zone | `sfx_boss2_supernova_charge` -> staggered strikes -> `supernova_release` | `6.2s` playable gauntlet -> `1.60s` Overheat (`1.25x` dmg taken) |
| **`Player Flask Drink` (`[F]`/`[Q]`)** | None | None | Player green heal `_Flash` (`0.12s` `#4BDA6C`) | Emerald heal spiral (`10` particles) + Flask HUD drain glow | `SfxId.FlaskDrink` (`Critical`) | `0.35s` committed sip -> `Health.RestoreFull()` |
| **True Final Disintegration (`F1–F6`)** | `F1`: `0.35s @ 0.20x`; `F3`: `0.95s @ 0.35x` | `F3` Punch Up `0.36u` + Shake `0.46u`; `F4` crown bounce Punch Down `0.14u` | `F3` upward dissolve `0->1` (`1.6s`) + 1 dawn flash (`a=0.68`) | Zero corpse; falling Storm-Crown cracks to ash; `SkyRig` `0.05x`; moonbreak shafts `a=0.42` | `vo_boss2_final_death` + `eclipse_shatter` + `crown_drop` + `true_victory` | Real `BossDoor` + `DAExit` unlock -> Hero walks out to Victory |
