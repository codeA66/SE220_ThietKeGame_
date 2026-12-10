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
| `VaultA_SkylightSunKey` | `(190.0, 45.2)` | `#FFE4B0` | `0.85` | `2.0 / 14.5` | `0.55` | Vol `0.14` / Static | Celestial daylight pouring through rose skylight |
| `VaultA_TapestrySpotlight` | `(190.0, 37.8)` | `#FFF4E2` | `0.78` | `3.2 / 7.2` | `0.64` | Off / Static | Focused gallery key making `WallTapestry_04` glow as hero |
| `VaultA_DaisSunPool` | `(190.0, 31.2)` | `#FFD996` | `0.54` | `1.8 / 7.8` | `0.58` | Off / Static | Warm sunlight pool on crimson altar steps & player |
| `VaultA_CandleLight_W` | `(184.6, 33.4)` | `#FFA844` | `0.86` | `0.6 / 6.2` | `0.62` | Vol `0.10` / Flicker | Warm flickering bronze candelabra bounce (West) |
| `VaultA_CandleLight_E` | `(195.4, 33.4)` | `#FFA844` | `0.86` | `0.6 / 6.2` | `0.62` | Vol `0.10` / Flicker | Warm flickering bronze candelabra bounce (East) |
| `VaultA_WingTwilight_W` | `(179.4, 39.6)` | `#4B7BA8` | `0.48` | `1.8 / 10.5` | `0.52` | Off / Static | Cool twilight moonlight fill in West Gothic arcade bay |
| `VaultA_WingTwilight_E` | `(200.6, 39.6)` | `#4B7BA8` | `0.48` | `1.8 / 10.5` | `0.52` | Off / Static | Cool twilight moonlight fill in East Gothic arcade bay |
| `VaultA_ReturnFissureSpill` | `(178.2, 30.4)` | `#3A7A88` | `0.46` | `0.4 / 4.4` | `0.65` | Off / Static | Cold dungeon mist bleed signaling exit back to Prison |
| `VaultA_RelicAlcoveGlow` | `(201.0, 31.4)` | `#F5C878` | `0.46` | `0.8 / 5.4` | `0.60` | Off / Static | Warm gilded highlight illuminating East relic plinths |

Plus in Room A (`I22_WallA_Masonry`): `WallA_SecretLeakLight` at `(0.45, 1.35)` (`#FFCA70`, `intensity=0.34`, `outer=2.6`, subtle flicker) giving observant players a warm hint behind the cracked moss-slate brick wall.

---

## 4. Custom Sanctuary Shaders, Normal Maps & Materials

All custom shaders enforce `[MainColor]`/`[HDR]` linear tags, `saturate()` + `max(0.001h, ...)` before `pow()`, `sampler_point_clamp` on pixel art, zero hot-loop texture fetches, SRP Batcher CBUFFER parity, and explicit PSO warmup notes (`0 errors, 0 warnings` under `ags media check shader`).

1. **`DeadCells/VaultASanctuaryGodRay2D`** (`Assets/_Project/Art/Shaders/VaultASanctuaryGodRay2D.shader`) -> `Mat_VaultA_GodRay.mat`:
   - Additive (`Blend SrcAlpha One`) animated diagonal cathedral sunbeam shafts with dual-harmonic dust shimmer + soft portrait-center attenuation (`_TapestryClearance`) so golden light sweeps across the sanctuary without muddying `WallTapestry_04`.
2. **`DeadCells/VaultAStainedGlass2D`** (`Assets/_Project/Art/Shaders/VaultAStainedGlass2D.shader`) -> `Mat_VaultA_StainedGlass.mat`:
   - Multi-pass (`Universal2D` + `NormalsRendering`) lit stone arch + selective HDR luminous stained-glass shader: stone voussoirs and wrought-iron tracery receive real 2D normal-mapped lighting while glass panes emit soft warm HDR glow (`> 1.05` Bloom threshold) with slow drifting sunlight shimmer.
3. **`DeadCells/VaultACandleFlame2D`** (`Assets/_Project/Art/Shaders/VaultACandleFlame2D.shader`) -> `Mat_VaultA_CandleFlame.mat`:
   - Unlit HDR emissive pixel-flame shader (`_EmissionColor = (1.85, 1.25, 0.52, 1.0)`) with world-X phase-offset wick-pinned tip sway and gentle irregular candle breath (`<= 1.6 Hz`, well below `3 Hz` flash safety cap) applied to exact-aligned `VaultA_CandleFlames.png` (`60x112 @ 24 PPU Point`) overlays on both candelabras.
4. **Sanctuary Living Environment Materials** (reusing existing verified shaders):
   - `Mat_VaultA_BannerSway.mat` (`DeadCells/VertexSway2D`, gentle `amp=0.045, freq=1.15`)
   - `Mat_VaultA_IvySway.mat` (`DeadCells/VertexSway2D`, gentle `amp=0.055, freq=0.95`)
   - `Mat_VaultA_SanctuaryMist.mat` (`DeadCells/GroundMist2D`, warm golden-amber sanctuary floor mist `alpha=0.22`)
   - `Mat_VaultA_PrisonMistSpill.mat` (`DeadCells/GroundMist2D`, cool dungeon teal mist ribbon at West Return Fissure `alpha=0.32`)
5. **Paired `_NormalMap` Secondary Textures (11 Lit VaultA Sprites + Skylight)**:
   - Generated via Unity Editor Sobel normal generator into `Assets/_Project/Art/Environment/Prison/Normals/VaultA_*_n.png` (`TextureImporterType.NormalMap`, `FilterMode.Point`, `Uncompressed`, `mipmapEnabled=false`) and bound as `_NormalMap` secondary texture on all 12 lit/glass sprites (`CathedralBackdrop`, `SunArchWindow`, `SandstoneColumn`, `RoyalBanner`, `Candelabra`, `AltarDais`, `HangingIvy`, `StonePlinth`, `RoyalCarpet`, `MossFlowers`, `CrackedWallPatch`, `DarkFissure`).
