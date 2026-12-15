# Master Visual Anchors (`SE220_ThietKeGame_`)

**Authority:** Locks visual style consistency across all three playable stages (`NhaGiamGiengChuong`, `Main_Level`, `DeathArena`) against [style-bible.yaml](../style-bible.yaml).

---

## 1. Locked Aesthetic Pillars

1. **Dark Gothic Dungeon Palette Polarity (`3400 K` Key vs `7600 K` Fill):**
   - **Background (60% visual weight):** Deep slate/teal/indigo shadows (`#080C12`, `#0F1C1E`, `#1D2E42`, `#262030`) with low-contrast parallax silhouettes. Never flat engine default clear blue (`#314D79`).
   - **Midground Architecture (30%):** Normal-mapped wet stone masonry, iron bars, timber planks, arches (`#3B4C5A`, `#4D5C54`, `#63534A`, `#7A5940`).
   - **Foreground Actors & Gameplay Signals (10%):** High-contrast warm parchment/ivory/steel actors (`#E8DFD1`, `#D4A86A`, `#8A648C`), amber torch beacons (`#FFCC7A`), cyan/emerald interactables (`#73F2FF`, `#2DD4BF`), and crimson/magenta danger telegraphs (`#DE282C`, `#F24747`, `#D9468F`).
2. **Value Separation & Squint Readability Targets:**
   - `min_fg_bg_luma_delta >= 0.14`
   - `max_clipped_highlight_pct <= 5.0%`
   - `max_crushed_shadow_pct <= 70.0%`
   - Character lit-hybrid self-lit floor `_SelfLitWeight` in `[0.35 .. 0.55]` guarantees readable player/enemy silhouettes inside unlit corners.
3. **Typography Lock (Zero System/Engine Defaults):**
   - **Display:** `Assets/_Project/Art/Fonts/crimson_pro_bold.ttf` (Vietnamese-capable OFL serif).
   - **Body:** `Assets/_Project/Art/Fonts/crimson_pro_regular.ttf`.
   - **Monospace / Counters / Hints:** `Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf`.
   - **Minimum Rendered Size:** `>= 16px` at `1280x720` (`>= 19-20px` on `1920x1080` CanvasScaler in `MinimapOverlayView.cs` and HUD panels).
   - **Banned Everywhere (Runtime + Scenes + Prefabs):** `LegacyRuntime.ttf`, `Arial`, `Segoe UI`, `Liberation Sans`, `Roboto`, `Inter`.

---

## 2. Verified Live PlayMode Visual Anchor References (`1280x720`)

### Stage 3 — `DeathArena.unity` (Verified `6/6` Live PlayMode PNGs, `0.00%` Clipped)
- [01_da_entrance.png](../../../production/qa/evidence/story-boss-death-phase1/01_da_entrance.png) — Nocturnal entrance framing, open sky vortex, Brasero sconces, GroundMist2D, live `DarkFantasyHud` + `MinimapOverlayView`.
- [02_da_middle_combat.png](../../../production/qa/evidence/story-boss-death-phase1/02_da_middle_combat.png) — Active Boss Death encounter silhouette, rim lighting, wooden one-way platforms, bottom-center Boss health bar.
- [03_soul_ultimate_chains.png](../../../production/qa/evidence/story-boss-death-phase1/03_soul_ultimate_chains.png) — `UltiDarknessBackdrop` atmosphere drop with magenta/violet soul chains telegraph readability.
- [04_da_exit_defeat.png](../../../production/qa/evidence/story-boss-death-phase1/04_da_exit_defeat.png) — Post-defeat sanctuary clear + Victory/Defeat modal typography anchor.
- [05_cutscene_boss_intro.png](../../../production/qa/evidence/story-boss-death-phase1/05_cutscene_boss_intro.png) — 2.35:1 gold-trimmed letterbox + Boss emergence composition.
- [06_cutscene_defeat_lightning.png](../../../production/qa/evidence/story-boss-death-phase1/06_cutscene_defeat_lightning.png) — Procedural plasma-corona defeat lightning burst with bloom discipline.

### Stage 1 & Stage 2 — `NhaGiamGiengChuong.unity` & `Main_Level.unity` (`Stage1And2VisualQaTests.cs`)
Generated into `production/qa/evidence/stage1-stage2/` during PlayMode visual QA:
- `01_stage1_entrance.png` — Starting Cell A (`x = 4.5, y = 0`), warm cell lantern lead-in, live HUD & corner minimap typography check.
- `02_stage1_corridor.png` — Corridor B (`x = 20.5, y = 0`), 24-PPU normal-mapped Prison masonry, standing torch pool, first Zombie silhouette.
- `03_stage1_vaulta_sanctuary.png` — `Room_VaultA` (`x = 187.5, y = 29`), sunlit royal sanctuary contrast tier (`WallTapestry_04`, `BC7 CompressedHQ` painted sandstone columns, sunbeam shafts).
- `04_stage2_main_level_entrance.png` — `Main_Level.unity` Gothic Dungeon 4x painted tileset (`BC7 CompressedHQ`), lighting & HUD readability anchor.

---

## 3. Scale Tier Boundary Contract

| Tier | Assets | PPU | Filter | Compression | Where Used |
| :--- | :--- | :---: | :---: | :---: | :--- |
| **Actors & Combat VFX** | `Player`, `Enemies`, `Boss_Death`, `GeneratedVfx` | `32` | `Point` | `Uncompressed` | All stages |
| **Prison Masonry** | `Assets/_Project/Art/Environment/Prison/Sprites` (core 36 + props) | `24` | `Point` | `Uncompressed` | Stage 1 (`NhaGiamGiengChuong`), Stage 3 (`DeathArena`) |
| **VaultA Sanctuary Tier** | `WallTapestry_04` + 9 `VaultA_*` props | `48–220` | `Bilinear` | `CompressedHQ` (`BC7`) | Strictly isolated inside sealed `Room_VaultA` (fade-separated) |
| **GothicDungeon 4x Sheet** | `T_GothicDungeon_TerrainAndRuins_4x.png` | `128` | `Bilinear` | `CompressedHQ` (`BC7`) | Stage 2 (`Main_Level`) |

---

## 4. Boss Death Phase 1 Hero Theme Lock & Phase 2 Master Anchor Contract

**Locked Baseline (`Assets/_Project/Art/Characters/Bosses/Death/Adele/`):**
- **Reference Sheet:** [anchor_death_phase1_hero_theme.png](anchor_death_phase1_hero_theme.png) (`idle_00.png`, `scream_00.png`, `fauchageDown_load_00.png`, `lanceFaux_charge_00.png`).
- **Measured Pixel Geometry (`32 PPU Point, Uncompressed`):**
  - `idle_00.png`: `152x288` canvas, opaque tight silhouette `132x150` px, **`uniq_rgb = 8`**, binary alpha (`0 / 255`).
  - `fauchageDown_load_00.png`: `360x464` canvas, opaque tight silhouette `203x262` px, **`uniq_rgb = 11`**, ornate twin-crescent bone pole-scythe.
- **Measured Phase 1 Palette DNA:**
  - Cloak faceted shadow/mid/rim: `#2B0B3D`, `#35104E`, `#4B1160`, `#69227F`
  - Bone & spine-tail highlight/shadow: `#D4DEFF`, `#6154A2`, `#554089`
  - Sockets / eyes: `#040219`, `#FF0000`
  - Twin-crescent scythe bone & plasma cutting edge: `#CAD7B5`, `#8E846D`, `#FF00FF`
- **Mandatory Rendering Discipline (Non-Negotiable for Phase 2):**
  1. Dead Cells 3D-to-pixel **flat cel-shaded sharp polygonal facets** (`8–14` clean tones max, zero soft painterly airbrushing, zero noisy dithering, zero thick black cartoon outlines).
  2. Slender exposed curved ribcage, bony claw hands, curved spine-tail peeking out through razor-sharp diagonal tattered cloak ribbons with clean **negative-space cutouts**.
  3. Phase 2 Ascension (*Tử Thần — Lôi Thực* / *DEATH, STORM-CROWNED*): pointed hood evolves into an angular **5-prong forged-gold & obsidian Storm-Crown** (`#D9A74A`, `#FFCC7A`, `#6E4B28`), molten **Eclipse Heart** (`#D12F3F`, `#FFCC7A`) blazing inside the ribcage, cloak evolved to **obsidian-crimson war-tatters** (`#1B0B14`, `#36101C`, `#5C1628`, `#8C2036`), and scythe edge evolved to **crimson-gold storm plasma** (`#F24747`, `#FFCC7A`) while preserving Phase 1 bone (`#D4DEFF` / `#CAD7B5`) readability.
  4. **Stage 1 Gate Rule:** No Phase 2 animation sheets enter production until [anchor_death_phase2_idle.png](anchor_death_phase2_idle.png) and [anchor_death_phase2_scythe.png](anchor_death_phase2_scythe.png) + [anchor_death_phase2_vs_phase1_compare.png](anchor_death_phase2_vs_phase1_compare.png) pass `ags media check sprite`, `VC-VISUAL-QA: APPROVE`, and explicit User approval.
