# VaultA Hidden Sanctuary — Look-Dev, Lighting & Shader Spec (AGS v4.0)

- **Document Type**: AGS v4.0 Look-Dev & Shader Spec (`ags-vfx` `lookdev-lighting` / `shader-recipe`)
- **Status**: `Approved for Production`
- **Date**: `2026-12-10`
- **Worktree / Branch**: `D:\thietkegame\.fortress-workspaces\vaulta-pixel-polish` (`feat/vaulta-pixel-ui-polish`)
- **Engine / Pipeline**: Unity `6000.6.9f1` (URP 2D HDR, ACES Tonemapping, `DeadCells_PostProcessProfile.asset`: `postExposure=+0.55`, `Bloom threshold=1.05, intensity=0.42`, `SplitToning` cool navy shadows / warm gold highlights)
- **Sacred Anchor**: `Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png` (`1082x1454 @ 135 PPU`, unmodified; measured `mean_lum=0.164`, `p10=0.039`, `p50=0.117`, `p90=0.363`, `p99=0.587`)

---

## 1. Live GPU BEFORE Audit (Evidence from `production/qa/evidence/vaulta-polish/before_*.png`)

Captured 5 real URP 2D GPU frames (`1280x720`, `-force-d3d11`) exposing the root causes behind the user's review:

1. **Inverted Value Hierarchy (Background 3x Brighter Than Hero Portrait)**:
   - `WallTapestry_04.png` is a moody candlelit Gothic oil portrait (`mean_lum=0.164`, dominant `#0B090C`..`#685447`), whereas the prior `VaultA_CathedralBackdrop.png` and `VaultA_SandstoneColumn.png` used loud bright yellow-tan bricks (`lum ~ 0.50`) with high-contrast black mortar grids — starving the portrait and drowning out figure-ground separation.
2. **Stray Green Prison Decals Floating Over the Cathedral Backdrop**:
   - `TM_VaultDecals` rendered at `sortingOrder = -18` (in front of `VaultA_CathedralBackdrop` at `-19`), scattering random Prison moss blobs across the arches, pilasters, and tapestry frame.
3. **Flat Cardboard Lighting & Zero Normal Maps**:
   - Zero `_NormalMap` secondary textures bound on any VaultA sprite (`Light2D.NormalMapQuality.Fast` had nothing to sculpt).
   - Six flat overlapping warm lights (`1.38 + 0.75 + 0.95 + 0.98 + 1.15 + 1.15`) lacked Warm-Key vs Cool-Fill polarity, crushing the outer Gothic bays to dead `#000000` voids while flat-washing the center.
4. **Zero Custom Shaders & Static Environment**:
   - `VaultA_SunbeamShaft` used alpha-blended `Sprite-Unlit-Default` instead of additive shimmering godrays -> sunbeams were nearly invisible.
   - `VaultA_RoyalBanner` and `VaultA_HangingIvy` were frozen static sprites (`Sprite-Lit-Default`) instead of `VertexSway2D`.
   - Candle flames and stained-glass rose window had zero selective HDR bloom emission.
   - No drifting sanctuary floor mist (`GroundMist2D`), and default unshaped pop-in/pop-out particles.
5. **Procedural Masonry & Garish Accent Saturation**:
   - Rigid 8px brick grid on backdrop, striped tan columns, neon fire-engine red banners/carpet, cartoon lime-green ivy, lemon-yellow skylight, and orphan-wrapped 3-line text in `InscriptionBanner`.

---

## 2. VaultA Sanctuary Color Script (Harmonized to `WallTapestry_04.png` + `style-bible.yaml`)

| Band | Screen Budget | Emotional Role | Locked Hex Ramp (100% `dE <= 22` vs `style-bible.yaml`) |
|---|---:|---|---|
| **Background (60%)** | Cathedral walls, vaulted side bays, twilight lancets | Quiet, monumental, sacred awe — frames portrait without noise | `#0A0D14`, `#121620`, `#1D2330`, `#2B303C`, `#3A383E`, `#4D4747`, `#223E5E`, `#3B688A` |
| **Midground (30%)** | Clustered gothic piers, carved shrine surround, altar dais, aged burgundy banners, cascading pine-emerald ivy | Sculptural normal-mapped relief catching warm key & cool twilight rim | Stone `#382B28`..`#63534A`..`#8C7A68`..`#B8A894` (rim `#C9B38C`); Velvet `#220910`..`#3E0A12`..`#581018`..`#851C24`; Ivy `#0F1C1E`..`#1B302C`..`#2E4A42`..`#4F6B50`; Bronze `#382B28`..`#7A5940`..`#B08A40`..`#D4A86A` |
| **Focal / Accent (10%)** | Sacred `WallTapestry_04`, glowing rose skylight glass, additive golden sunbeams, HDR dancing candle flames, rose petals, player, relic scrolls | Luminous emotional heart of the sanctuary | `#ECBE56`, `#FFCC7A`, `#FFDB59`, `#FFF1C4`, `#96101A`, `#E8DFD1` |

- **Lighting Polarity**: **Warm Celestial/Candle Key (`3200K–3500K`)** down the central nave vs **Cool Twilight Cathedral Fill (`7800K`)** in the outer vaulted side bays + **Cold Prison Teal Spill (`8200K`)** leaking through the West Return Fissure.

---

## 3. Sculpted 9-Light URP 2D Sanctuary Rig (Calibrated for `postExposure=+0.55` & ACES)

| Light Name | Position | Color | Intensity | Inner / Outer | Falloff | Volumetric / Flicker | Role |
|---|---|---|---:|---|---:|---|---|
| `VaultA_SkylightSunKey` | `(190.0, 45.2)` | `#FFE4B0` | `0.86` | `2.0 / 14.5` | `0.55` | Vol `0.08` / Static | Celestial daylight pouring through rose skylight (`<= 0.10f` A12 cap) |
| `VaultA_TapestrySpotlight` | `(190.0, 37.8)` | `#FFF4E2` | `0.90` | `3.2 / 7.2` | `0.64` | Off / Static | Focused gallery key making `WallTapestry_04` glow as hero |
| `VaultA_DaisSunPool` | `(190.0, 31.0)` | `#FFD996` | `0.78` | `2.4 / 9.0` | `0.55` | Off / Static | Warm sunlight pool on crimson altar steps & player silhouette |
| `VaultA_CandleLight_W` | `(184.6, 33.4)` | `#FFA844` | `0.84` | `0.6 / 6.2` | `0.62` | Vol `0.07` / Flicker | Warm flickering bronze candelabra bounce (West) |
| `VaultA_CandleLight_E` | `(195.4, 33.4)` | `#FFA844` | `0.84` | `0.6 / 6.2` | `0.62` | Vol `0.07` / Flicker | Warm flickering bronze candelabra bounce (East) |
| `VaultA_WingTwilight_W` | `(179.4, 41.0)` | `#5285B8` | `0.58` | `2.2 / 11.5` | `0.50` | Off / Static | Cool twilight moonlight fill in West Gothic arcade bay |
| `VaultA_WingTwilight_E` | `(200.6, 41.0)` | `#5285B8` | `0.58` | `2.2 / 11.5` | `0.50` | Off / Static | Cool twilight moonlight fill in East Gothic arcade bay |
| `VaultA_ReturnFissureSpill` | `(178.2, 30.65)` | `#52B8CC` | `1.24` | `1.2 / 6.2` | `0.56` | Vol `0.08` / Static | Cold dungeon teal passage light + mist motes illuminating West Return Fissure & exit prompt (`<= 0.10f` A12 cap) |
| `VaultA_RelicAlcoveGlow` | `(201.0, 30.2)` | `#EBBD73` | `0.36` | `0.7 / 4.8` | `0.60` | Off / Static | Restrained warm plinth highlight preserving readable Power Scrolls |

Plus in Room A (`I22_WallA_Masonry`): `WallA_SecretLeakLight` at `(0.60, 1.32)` (`#FFCA70`, `intensity=0.76`, `outer=2.7`, `vol=0.08`, subtle flicker) and `WallA_BreachWarmGlow` (`intensity=0.82`, `vol=0.08`) — all volumetric lights strictly `<= 0.10f` (`A12` compliance).

---

## 4. Custom Sanctuary Shaders, Normal Maps & Materials

All custom shaders enforce `[MainColor]`/`[HDR]` linear tags, `saturate()` + `max(0.001h, ...)` before `pow()`, cross-API `sampler_MainTex` (backed by `FilterMode.Point` + `TextureWrapMode.Clamp` sprite importers, verified on both D3D11 and `GLES3x / WebGL`), `"CanUseSpriteAtlas" = "False"` on full-rect UV shaders (`"DisableBatching" = "True"` on `VaultACandleFlame2D`), zero hot-loop texture fetches, SRP Batcher CBUFFER parity, and explicit PSO warmup notes (`0 errors, 0 warnings` under `ags media check shader` and Unity `ShaderData.Pass.CompileVariant` for `GLES3x / BuildTarget.WebGL`).

1. **`DeadCells/VaultASanctuaryGodRay2D`** (`Assets/_Project/Art/Shaders/VaultASanctuaryGodRay2D.shader`) -> `Mat_VaultA_GodRay.mat`:
   - Additive (`Blend SrcAlpha One`) animated diagonal cathedral sunbeam shafts with dual-harmonic dust shimmer + material-configurable rounded-box portrait SDF clearance (`_PortraitBounds = (190.0, 37.5, 3.65, 4.95)`, `_TapestryClearance = 0.84`) so golden light pours dramatically from the skylight while keeping `WallTapestry_04` museum-sharp and haze-free.
2. **`DeadCells/VaultAStainedGlass2D`** (`Assets/_Project/Art/Shaders/VaultAStainedGlass2D.shader`) -> `Mat_VaultA_StainedGlass.mat` (Mode 0) & `Mat_VaultA_CathedralBackdrop.mat` (Mode 1):
   - Multi-pass (`Universal2D` + `NormalsRendering`) built on official URP `Lit2DCommon.hlsl` & `Normals2DCommon.hlsl` with perceptual-space chroma classification so Linear HDR gold panes, deep ruby medallions, AND twilight sapphire side-bay lancets & oculi emit selective backlit stained-glass glow while carved stone arches, piers, and lead tracery stay 100% normal-mapped 2D-lit stone.
3. **`DeadCells/VaultACandleFlame2D`** (`Assets/_Project/Art/Shaders/VaultACandleFlame2D.shader`) -> `Mat_VaultA_CandleFlame.mat`:
   - Unlit HDR emissive pixel-flame shader (`_EmissionColor = (1.92, 1.32, 0.56, 1.0)`) using exact arched wick-baseline pinning (`_CenterWickV = 0.893, _ArchDrop = 0.340, _FlameHeightV = 0.072`) and per-object world-origin seed (`TransformObjectToWorld(float3(0.0, 0.0, 0.0)).x` in `Vert`) so all 5 flame bases stay 0.00-sway pinned to their wicks with zero intra-flame phase discontinuity while only the unclipped teardrop tips dance (`<= 1.6 Hz`) on exact-aligned `VaultA_CandleFlames.png` (`60x112 @ 24 PPU Point`, `>= 4px` top headroom).
4. **Sanctuary Living Environment Materials & 9-Slice Pixel-Art UI** (reusing existing verified shaders + bespoke 9-slice Gothic frame):
   - `Mat_VaultA_BannerSway.mat` (`DeadCells/VertexSway2D`, gentle `amp=0.045, freq=1.15`; negative-X-scale compensated in both `Universal2D` & `NormalsRendering` passes for unified wind direction across mirrored sprites)
   - `Mat_VaultA_IvySway.mat` (`DeadCells/VertexSway2D`, gentle `amp=0.055, freq=0.95`)
   - `Mat_VaultA_SanctuaryMist.mat` (`DeadCells/GroundMist2D`, warm golden-amber sanctuary floor mist `alpha=0.15`, `Background/-8` strictly behind `Actors`)
   - `Mat_VaultA_PrisonMistSpill.mat` (`DeadCells/GroundMist2D`, cool dungeon teal mist ribbon at West Return Fissure `alpha=0.30`, `Background/-8` strictly behind `Actors`, paired with `VaultA_ReturnFissureMotes`)
   - `VaultA_UiFrame9Slice.png` (`48x48 @ 24 PPU Point`, `14px` 9-slice borders): carved gold/iron/ruby Gothic pixel-art UI frame wired onto `InscriptionBanner` (`pixelsPerUnitMultiplier=2.78`, `DismissHint fontSize=16`) and all 3 VaultA world-space prompt badges (`pixelsPerUnitMultiplier=4.85`).
5. **Paired `_NormalMap` Secondary Textures (11 Lit VaultA Sprites + Skylight)**:
   - Generated via Unity Editor Sobel normal generator into `Assets/_Project/Art/Environment/Prison/Normals/VaultA_*_n.png` (`TextureImporterType.NormalMap`, `FilterMode.Point`, `Uncompressed`, `mipmapEnabled=false`) and bound as `_NormalMap` secondary texture on all 12 lit/glass sprites (`CathedralBackdrop`, `SunArchWindow`, `SandstoneColumn`, `RoyalBanner`, `Candelabra`, `AltarDais`, `HangingIvy`, `StonePlinth`, `RoyalCarpet`, `MossFlowers`, `CrackedWallPatch`, `DarkFissure`).
