# VaultA Hidden Sanctuary — Pixel-Art & UI Polish Spec (AGS v4.0)

- **Document Type**: AGS v4.0 Asset & UX Audit + Production Spec (`ags-art-ux` `asset-audit` / `asset-spec` / `ux-review`)
- **Status**: `Approved for Production`
- **Author**: `auditor-2` (Art & UX Auditor / Spec Author)
- **Date**: `2026-12-09`
- **Worktree / Branch**: `D:\thietkegame\.fortress-workspaces\vaulta-pixel-polish` (`feat/vaulta-pixel-ui-polish`)
- **Umbrella Story**: `production/stories/story-vaulta-pixel-polish.md` (`Status: In Progress`)
- **Style Bible**: `design/art/style-bible.yaml` (`style_bible_version: 1`, 2D Dark Fantasy Gothic, URP 2D ACES, `max_delta_e: 28`)
- **BEFORE Evidence Sheet**: `C:\Users\habayakka\.gemini\antigravity\brain\e48b4697-0ad8-4bff-a053-d8e03ec6389f\vaulta_before_contact_sheet.png`

---

## 1. AGS v4.0 Preflight & Insufficient-Input Gate

Executed `python .ags/cli.py preflight ags-art-ux asset-audit` and `python .ags/cli.py media tools` inside the isolated worktree:

| Input / Tool | Status | Notes / Evidence |
|---|---|---|
| `project.yaml` | `FOUND` | `schema_version: 3`, Unity `6000.6.9f1`, `rigor: full`, `strict_visual_gate: true`, `code_root: Assets/_Project` |
| `design/art/style-bible.yaml` | `FOUND` | Locked palette (`max_delta_e: 28`), curated OFL fonts (`crimson_pro_bold.ttf`, `crimson_pro_regular.ttf`, `jetbrains_mono_regular.ttf`), banned defaults (`LegacyRuntime.ttf`, etc.) |
| `design/art/art-bible.md` | `ABSENT` | `NOT ASSESSED` — Art direction below derives strictly from `style-bible.yaml` + measured native Dead Cells Prison 24-PPU reference sprites |
| `design/accessibility-requirements.md` | `ABSENT` | `NOT ASSESSED` — Accessibility audit uses `ui-craft-and-typography.md` contrast (`>= 4.5:1`), safe-area (`3.5%–5%`), and keyboard/gamepad focus baselines |
| `Assets/_Project/Art/Environment/Prison/Sprites/` | `FOUND` | All 13 `VaultA_*.png`, sacred `WallTapestry_04.png`, and 8 native 24-PPU Prison reference sprites measured via Python/Pillow + `.meta` read-only inspection |
| `Assets/_Project/Features/NhaGiamGiengChuong/` | `FOUND` | Builder (`NhaGiamGiengChuongBuilder.cs`, `.VaultA.cs`), 5 VaultA scripts, `VaultA.prefab`, 4 EditMode test suites (`VaultA*Tests.cs`, `MapWiringTests.cs`) read in full |
| Local Media Tools (`media tools`) | `FOUND` | `pillow: true`, `ffmpeg: true`; `imagemagick: false`, `blender: false` (2D pixel pipeline unaffected) |

---

## 2. BEFORE Audit Findings (Measured Evidence)

### 2.1 Sprite Metrics & `.meta` Importer Audit (Read-Only Measurements)

All 14 VaultA-related sprites ran `python .ags/cli.py media check sprite <path> --no-receipt` (`14/14 rc=0 PASS` because `style-bible.yaml` sets `render_mode: hd_hand_painted` globally and `max_delta_e: 28`). Direct binary/meta/visual inspection on `vaulta_before_contact_sheet.png` exposed severe **pixel-density mixel clashes, Bilinear softness, bright alpha fringes, non-uniform scale warping, and 296–481 B programmer placeholders**:

#### A. Existing 13 `VaultA_*.png` Sprites + Sacred `WallTapestry_04.png`

| File | Pixels `(W×H)` | Size | `.meta` PPU / Filter / MaxSize | World Units `(W×H)` | Opaque Colors | Semi-Alpha % | Bright Fringe px | Tight BBox / Gap `(T,B)` | AGS `media check` | BEFORE Verdict |
|---|---:|---:|---|---:|---:|---:|---:|---|---|---|
| `VaultA_CathedralBackdrop.png` | `1344×750` | `1,723,752 B` | `48` / `Bilinear` / `2048` | `28.00×15.62u` | `109,968` | `0.0%` | `0` | `1344×750` `(0,0)` | `PASS (100%)` | **FAIL (Visual)**: Painterly HD render, smooth ruler-straight moldings, stretched `(1.02, 1.30)` |
| `VaultA_SunArchWindow.png` | `567×640` | `541,994 B` | `110` / `Bilinear` / `1024` | `5.15×5.82u` | `132,880` | `2.1%` | `2` | `565×639` `(1,0)` | `PASS (100%)` | **FAIL (Visual)**: 4.6× finer mixel density, smooth HD curves, black corner bleed |
| `VaultA_SunbeamShaft.png` | `512×512` | `25,230 B` | `48` / `Bilinear` / `1024` | `10.67×10.67u` | `0` | `100.0%` | `0` | `388×507` `(1,4)` | `PASS (100%)` | **FAIL (Visual)**: Soft airbrush Gaussian blur, stretched `(1.00, 1.55)` & `(0.92, 1.45)` |
| `VaultA_SandstoneColumn.png` | `247×768` | `228,556 B` | `50` / `Bilinear` / `1024` | `4.94×15.36u` | `60,581` | `7.4%` | `57` | `247×768` `(0,0)` | `PASS (100%)` | **FAIL (Visual)**: Smooth 3D pillar, `57` bright fringe px, stretched `(0.88, 1.12)`, stops 2.8u below ceiling |
| `VaultA_RoyalBanner.png` | `239×576` | `157,032 B` | `100` / `Bilinear` / `1024` | `2.39×5.76u` | `30,855` | `10.9%` | `14` | `239×576` `(0,0)` | `PASS (100%)` | **FAIL (Visual)**: 4.2× mixel clash, smooth painterly cloth, `10.9%` semi-alpha edges |
| `VaultA_Candelabra.png` | `272×512` | `117,086 B` | `110` / `Bilinear` / `1024` | `2.47×4.65u` | `19,873` | `35.4%` | `14` | `272×512` `(0,0)` | `PASS (100%)` | **FAIL (Visual)**: Massive `35.4%` fuzzy baked glow halo, 4.6× mixel clash |
| `VaultA_AltarDais.png` | `896×214` | `276,299 B` | `70` / `Bilinear` / `1024` | `12.80×3.06u` | `45,517` | `3.1%` | `4` | `896×213` `(0,1)` | `PASS (100%)` | **FAIL (Visual)**: Top-down 3D perspective skew clashes with 2D side-scroller floor |
| `VaultA_HangingIvy.png` | `768×345` | `391,758 B` | `100` / `Bilinear` / `1024` | `7.68×3.45u` | `73,170` | `22.3%` | `117` | `768×344` `(0,1)` | `PASS (99.97%)` | **FAIL (Visual)**: `117` bright fringe px, `22.3%` fuzzy edges, crushed `#000000` interior, scaled `0.96` |
| `VaultA_StonePlinth.png` | `315×384` | `195,384 B` | `220` / `Bilinear` / `512` | `1.43×1.75u` | `50,517` | `5.5%` | `16` | `315×384` `(0,0)` | `PASS (99.84%)` | **FAIL (Visual)**: Extreme **220 PPU** (9.17× finer than world!), unreadable micro-detail |
| `VaultA_RoyalCarpet.png` | `96×16` | `296 B` | `24` / `Point` / `512` | `4.00×0.67u` | `6` | `0.0%` | `0` | `92×8` `(8,0)` | `PASS (100%)` | **FAIL (Visual)**: 296 B flat 8px striped bar, zero woven texture/fringe/shading |
| `VaultA_MossFlowers.png` | `48×24` | `481 B` | `24` / `Point` / `512` | `2.00×1.00u` | `6` | `0.0%` | `0` | `42×14` `(10,0)` | `PASS (100%)` | **FAIL (Visual)**: 481 B blocky programmer blobs, no dark outlines, sunk 3px into floor (`y=29.38`) |
| `VaultA_CrackedWallPatch.png` | `36×60` | `396 B` | `24` / `Point` / `512` | `1.50×2.50u` | `0` | `100.0%` | `0` | `24×43` `(10,7)` | `PASS (100%)` | **FAIL (Visual)**: 396 B translucent squiggle line, `0` opaque pixels, zero Prison masonry match |
| `VaultA_DarkFissure.png` | `48×64` | `424 B` | `24` / `Point` / `512` | `2.00×2.67u` | `3` | `2.6%` | `0` | `29×60` `(4,0)` | `PASS (100%)` | **FAIL (Visual)**: 424 B 3-color flat black arch cutout, zero broken stone jambs or rubble |
| **`WallTapestry_04.png`** | `1082×1454` | `2,987,127 B` | `135` / `Bilinear` / `2048` | `8.01×10.77u` | `167,721` | `0.0%` | `0` | `1080×1454` `(0,0)` | `PASS (100%)` | **SACRED — READ-ONLY (DO NOT MODIFY)**; needs recessed pixel-art Gothic frame in backdrop |

#### B. Native Dead Cells Prison 24-PPU Reference Benchmark (8 Sprites Measured)

| Reference Sprite | Pixels `(W×H)` | Size | `.meta` PPU / Filter | World Units | Opaque Colors | Semi-Alpha % | Key Craft Signals Observed |
|---|---:|---:|---|---:|---:|---:|---|
| `backWall_0_00.png` | `24×24` | `500 B` | `24` / `Point` | `1.00×1.00u` | `20` | `0.0%` | Exact Room A brick scale (`#334934`, `#39523A`, `#2E422F`, `#1B2625`) |
| `bannerBig_00.png` | `72×216` | `6,637 B` | `24` / `Point` | `3.00×9.00u` | `448` | `0.3%` | Bold chunky gold emblem, stepped vertical folds, torn swallowtail, crisp 1px edge |
| `spawnerWindow_00.png` | `348×282` | `4,413 B` | `24` / `Point` | `14.50×11.75u` | `20` | `0.0%` | Chunky uneven pixel voussoirs framing glowing `#FFFF8C` vertical mullions |
| `alcovePillar_00.png` | `181×134` | `8,221 B` | `24` / `Point` | `7.54×5.58u` | `307` | `13.6%` | Deep `#0E0F18` recesses, beveled stone blocks, irregular chipped edges |
| `groundFoliage_0_00.png` | `48×57` | `704 B` | `24` / `Point` | `2.00×2.38u` | `7` | `0.0%` | Tight 7-color dark-to-bright clustered leaf clumps, zero bright fringes |
| `prisonBigAlcove_00.png` | `120×120` | `6,332 B` | `24` / `Point` | `5.00×5.00u` | `254` | `0.0%` | Recessed gothic arch shadow depth + chipped stone perimeter |
| `godraysArcheTriainingRoom_00.png` | `244×240` | `43,620 B` | `24` / `Point` | `10.17×10.00u` | `0` | `100.0%` | Angled diagonal golden shafts at 24 PPU Point (authentic Dead Cells daylight VFX) |
| `roofMoss_0_00.png` | `72×48` | `794 B` | `24` / `Point` | `3.00×2.00u` | `5` | `0.0%` | Hanging vine tendrils in tight 5-color organic clusters |

---

### 2.2 VaultA Scene Layout, Importer & UI Code Audit Findings

1. **CRITICAL — Mixed PPU + Bilinear Importer Clash (`NhaGiamGiengChuongBuilder.VaultA.cs:34-47`)**:
   - Nine architectural/prop sprites are forced to 6 incompatible PPUs (`48, 50, 70, 100, 110, 220`) with `FilterMode.Bilinear`, clashing directly against the `24 PPU / FilterMode.Point` `VaultVisualGrid` tilemaps (`TM_VaultBack`, `TM_VaultSolid`, `TM_VaultRim`) and the player sprite.
2. **CRITICAL — Non-Uniform Transform Stretching Warping Pixels (`NhaGiamGiengChuongBuilder.VaultA.cs:154, 161, 182-183, 209-210`)**:
   - `VaultA_CathedralBackdrop`: `scale = (1.02f, 1.30f, 1f)` (27% vertical elongation).
   - `VaultA_SandstoneColumn`: `scale = (0.88f, 1.12f, 1f)` (27% aspect distortion; stops at `Y=46.2`, floating `2.8u` below ceiling `Y=49.0`).
   - `VaultA_HangingIvy` ceiling copies: `scale = (±0.96f, 0.96f, 1f)`.
   - `VaultA_GodrayMain` / `Accent`: `scale = (1.00f, 1.55f, 1f)` and `(0.92f, 1.45f, 1f)`.
3. **CRITICAL — Banned Default Font `LegacyRuntime.ttf` (AGS Font Gate = FAIL)**:
   - `NhaGiamGiengChuongBuilder.cs:5350` (`BuildWorldPromptBadge`) and `:5400` (`BuildWorldLoreBanner`) assign `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")`.
   - `python .ags/cli.py media check font Assets/_Project/Features/NhaGiamGiengChuong/Editor/NhaGiamGiengChuongBuilder.cs --no-receipt` explicitly returns **`status: FAIL`** on lines `5350` and `5400` (plus pre-existing non-VaultA lines `1697, 1801, 1861` which are out of scope for this branch).
   - Meanwhile, the repo already ships Vietnamese-capable OFL fonts wired into `HudFontCatalog.cs`: `crimson_pro_bold.ttf`, `crimson_pro_regular.ttf`, and `jetbrains_mono_regular.ttf`.
4. **CRITICAL — `InscriptionBanner` Occludes `WallTapestry_04` & Lacks Typographic Hierarchy (`NhaGiamGiengChuongBuilder.VaultA.cs:405-409`, `WallInscription.cs:156-161`)**:
   - `WallTapestry_04` spans `X=[185.99..194.01], Y=[32.215..42.985]`.
   - Current `InscriptionBanner` (`sizeDelta = 560×165 @ 0.015 = 8.40u × 2.475u`) at `localPosition = (0, 3.65, 0)` (world `Y = 32.65`) spans `Y = [31.41 .. 33.89]`, covering the bottom **`1.68u`** of `WallTapestry_04`!
   - `WallInscription.ApplyBannerText()` (`:160`) concatenates `$"{_title}\n{_body}"` into a single `fontSize=18` `Text` component with no bold gold title styling, no divider ornament, no drop shadow, no `lineSpacing` breathing room for stacked Vietnamese diacritics (`Bức Họa Không Đề Tên`, `vương quốc đổ nát`, `thuần khiết và vĩnh hằng`), and no dismiss hint.
5. **HIGH — Flat Non-Pixel Generic UI Boxes (`NhaGiamGiengChuongBuilder.cs:5331-5406`)**:
   - VaultA prompts (`[E] Vào`, `[E] Quay lại`, `[E] Quan sát`) render as bare navy translucent rectangles (`0.08, 0.08, 0.12, 0.86`) with no border, no pixel bevel, no `[E]` keycap plate, no text shadow, and weak contrast over bright sunlit sandstone.
   - `InscriptionBanner` uses a flat 1-layer rectangle without `DarkFantasyHud.cs`'s signature obsidian/iron/tarnished-gold double border and diamond ornaments.
6. **HIGH — Runtime UI Polish & Edge-Case Gaps (`Scripts/VaultA/*.cs`)**:
   - `ScreenFadeOverlay` (`NhaGiamGiengChuongBuilder.VaultA.cs:336-339`, `ScreenFadeOverlay.cs:58-92`): `CanvasScaler.matchWidthOrHeight` defaults to `0` (width-only scaling distorts letterbox height on 16:10 / 21:9); `FadeTo` and `SlideLetterbox` use linear `Mathf.Lerp` instead of ease-in-out / ease-out; plain `#000000` bars lack subtle sanctuary framing hairline.
   - `WallInscription.cs:136-147` & `PassageTransition.cs:271-286`: `CanInteractNow()` does not check `MinimapHud.IsAnyFullMapOpen` or paused `Time.timeScale <= 0.001f`, allowing `[E]` presses during pause/fullmap to interact with VaultA triggers.
   - `WallInscription.cs:130-133`: `0ms` instant visibility pop without optional `CanvasGroup` ease-out fade during Play Mode.
   - `ChamberFramingSequence.cs:293-326`: Hides `_gameplayHud.enabled` and `_statsStrip`, but never explicitly calls `MinimapHud.SetSequenceBlocked(true/false)` (defensive lock needed if full map is open or `_gameplayHud` is absent).
   - `VaultA_MossFlowers` (`NhaGiamGiengChuongBuilder.VaultA.cs:198`): placed at `y = 29.38` instead of `29.50`, sinking 3 px into floor tiles.
   - `VaultA_CrackedWallPatch` (`NhaGiamGiengChuongBuilder.VaultA.cs:574`): tinted `(0.85, 0.88, 0.94, 0.85)` cool translucent gray instead of opaque Room A brick-matched pixel art at `Color.white`.

---

## 3. Chosen Art Direction — Sunlit Warm-Sandstone Gothic Pixel Art (24 PPU)

### 3.1 Core Visual Pillars
1. **Unified 24-PPU Dead Cells Texel Grid**: Every single one of the 13 `VaultA_*.png` sprites is authored natively at **24 pixels per Unity unit** (`FilterMode.Point`, `Uncompressed`, `mipmapEnabled = false`) and placed at `localScale = (1, 1, 1)` (or `(-1, 1, 1)` for clean horizontal mirror ONLY). Zero mixels, zero bilinear blur, zero non-uniform stretching.
2. **Authentic High-Craft Pixel Art (ZERO Smooth / Straight HD Lines)**:
   - Crisp `1px` dark structural outlines (`#0D0A0E` / `#1A141E` / `#080C12`) defining readable silhouettes against sunlit walls.
   - Deliberate pixel-clustered stone blocks, chipped/weathered masonry edges, vertical cloth folds, and Bayer/ordered dithering transitions — **zero** ruler-straight anti-aliased vector strokes, zero soft painterly gradients, zero pillow shading.
   - **Hard Binary Alpha (`a in {0, 255}`, `semi_alpha <= 0.5%`, `0` bright fringe px)** on all **12 solid props** (`CathedralBackdrop`, `SunArchWindow`, `SandstoneColumn`, `RoyalBanner`, `Candelabra`, `AltarDais`, `HangingIvy`, `StonePlinth`, `RoyalCarpet`, `MossFlowers`, `CrackedWallPatch`, `DarkFissure`).
   - **Pixel-Stepped Translucent VFX** ONLY on `VaultA_SunbeamShaft.png` (ordered-dithered diagonal golden shafts with gentle alpha `0..115`, inspired by `godraysArcheTriainingRoom_00.png`).
3. **Sacred Protection & Architectural Framing of `WallTapestry_04.png`**:
   - `WallTapestry_04.png` (`1082×1454 @ 135 PPU`, `8.01u × 10.77u`, centered at `(190.0, 37.6)`) remains **100% unmodified on disk and in `.meta`**.
   - `VaultA_CathedralBackdrop.png` (`672×480 @ 24 PPU`, `28.00u × 20.00u`, centered at `(190.0, 39.0)`) embeds a sculpted pixel-art Gothic Sandstone Sanctuary Niche framing the exact pixel rect **`x=[240..432], y=[144..403]`** (`192×259 px` = `8.00u × 10.79u`) with a dark `#0D0A0E`/`#262030` shadow recess directly behind the tapestry's border, carved stone voussoirs, pointed lancet crown rising to `y=96`, and gilded brass `#B08A40`/`#ECBE56` corner bosses — integrating the portrait harmoniously without creating any new PNG/meta file.
4. **Room A Environmental Blending**:
   - `VaultA_CrackedWallPatch.png` uses the exact sampled Room A `backWall_0..9` moss-slate masonry ramp (`#334934`, `#39523A`, `#2E422F`, `#1B2625`, `#080C12`) at `24×24` brick-course scale with a subtle `2–3 px` warm golden dust glint (`#FFCC7A`) inside the deep crack so observant players spot the secret wall organically.

### 3.2 Locked Master Palette (100% Verified `Delta-E <= 17.0` vs `style-bible.yaml` `max_delta_e: 28`)

| Material Ramp | Hex Swatches (Dark -> Mid -> Light -> Specular) | Max dE vs Style Bible | Usage |
|---|---|---:|---|
| **Outline & Recess Void** | `#080C12`, `#0D0A0E`, `#1A141E`, `#262030` | `7.4` | `1px` pixel outlines, arch recesses, tapestry niche shadow, fissure void |
| **Warm Sunlit Sandstone** | `#382B28`, `#63534A`, `#7A5940`, `#9E785B`, `#C9B38C`, `#D4A86A`, `#E8DFD1` | `0.0` | Cathedral backdrop, niche frame, columns, dais tiers, relic plinths, skylight voussoirs |
| **Gilded Brass & Daylight** | `#8A6628`, `#B08A40`, `#ECBE56`, `#FFCC7A`, `#FFDB59`, `#FFF1C4` | `14.9` | Candelabras, banner trim/emblem, skylight glass, godrays, plinth gilding, crack glint |
| **Royal Crimson Velvet** | `#3E0A12`, `#581018`, `#96101A`, `#C43034`, `#DE282C` | `14.0` | Royal banners, dais carpet drape, nave floor runner, ivy rosebuds |
| **Sunlit Ivy & Sanctuary Moss** | `#0F1C1E`, `#1B302C`, `#2E4A42`, `#4F6B50`, `#5C8F52`, `#84AE58` | `17.0` | Hanging ivy swags, column vines, floor moss cushions, plinth base moss |
| **Room A Moss-Slate Brick** | `#070D11`, `#1B2625`, `#2E422F`, `#334934`, `#39523A`, `#4D5C54`, `#6E7A85` | `10.2` | `VaultA_CrackedWallPatch` (exact match to `backWall_0..9`), `VaultA_DarkFissure` jambs |
| **Dark-Fantasy UI** | `#0D0A0E`, `#2E2830`, `#B08A40`, `#ECBE56`, `#E2D4B8`, `#8C94A0`, `#96101A` | `0.0` | VaultA prompts, `InscriptionBanner`, letterbox hairline accents |

---

## 4. Exact Per-Asset Production Table (13 `VaultA_*.png` @ 24 PPU Point + Tapestry Anchor)

**HARD RULES FOR `@artist`**:
- Overwrite the 13 existing files IN PLACE under `Assets/_Project/Art/Environment/Prison/Sprites/`. Stage raw intermediates in `design/assets/raw/vaulta/`.
- NEVER create/edit/delete `.meta` files. NEVER modify `WallTapestry_04.png`.
- All sprites use default center pivot `(0.5, 0.5)`. Grounded sprites MUST have `bottom_gap = 0 px` (lowest opaque pixel sits on `y = H - 1`) so `worldY = floorY + (H / 48.0f)` lands flush with zero floating or sinking!

| ID | Asset Filename | Target `(W×H)` @ 24 PPU | World Size `(W×H)` | Importer (`Filter` / `Max`) | Target Scene `(x, y)` & `Scale` | Sort (`Layer` / `Order`) | Alpha & Color Cap | Pixel-Art Craft & Integration Spec |
|---|---|---:|---:|---|---|---|---|---|
| `ASSET-VA-01` | `VaultA_CathedralBackdrop.png` | **`672 × 480`** | `28.00 × 20.00u` | `24` / `Point` / `1024` | `(190.0, 39.0)` `scale=(1,1,1)` | `BG / -19` | 100% opaque (`a=255`), `<= 32` cols | Full nave `X=[176..204], Y=[29..49]`. `24×24` coursed sunlit sandstone blocks, 2 tall pointed recessed side bays (`x=[36..184]`, `x=[488..636]`), central vaulted sanctuary alcove framing exact `WallTapestry_04` opening **`x=[240..432], y=[144..403]`** with `#0D0A0E` inner recess, chipped sandstone voussoirs (`14–20 px` rim), lancet apex to `y=96`, subtle `#B08A40` corner filigree bosses, warm top-down sunlit dithering + cool `#262030` deep bay shadows. |
| `ASSET-VA-02` | `VaultA_SunArchWindow.png` | **`128 × 136`** | `5.33 × 5.67u` | `24` / `Point` / `256` | `(190.0, 46.00)` `scale=(1,1,1)` | `BG / -16` (Unlit) | Binary `0/255`, `0` fringe, `<= 20` cols | Pointed gothic rose skylight crowning the tapestry (`Y=[43.17..48.83]`, `0.18u` above tapestry top `42.99`, `0.17u` below ceiling `49.0`). Chipped sandstone arch surround (`spawnerWindow_00` density), crisp `1px` `#1A141E` lead tracery/wheel spokes, glowing stepped pixel stained glass (`#FFF1C4`, `#FFDB59`, `#FFCC7A`, subtle `#DE282C` ruby corner gems). Zero black exterior halo. |
| `ASSET-VA-03` | `VaultA_SunbeamShaft.png` | **`240 × 384`** | `10.00 × 16.00u` | `24` / `Point` / `512` | Main `(188.8, 39.2)` `(1,1,1)`; Accent `(191.6, 39.2)` `(-1,1,1)` | `VFX / 2` (Unlit) | Translucent stepped (`a=0..115`), `<= 8` hues | Diagonal sunbeam shafts (`~18°` angle) cascading from skylight toward dais (`Y=[31.2..47.2]`). Ordered Bayer-dithered pixel alpha bands (`#FFF1C4` / `#FFCC7A`), crisp pixel stair-step edges matching `godraysArcheTriainingRoom_00.png`. Keep lower center subtle (`a <= 55`) so `WallTapestry_04` stays 100% sharp. |
| `ASSET-VA-04` | `VaultA_SandstoneColumn.png` | **`72 × 480`** | `3.00 × 20.00u` | `24` / `Point` / `512` | FarW `(176.5, 39.0)`, W `(182.2, 39.0)`, E `(197.8, 39.0)`, FarE `(203.5, 39.0)` `scale=(1,1,1)` | `BG / -14` | Binary `0/255`, `0` fringe, `<= 24` cols | Full floor-to-ceiling (`Y=[29..49]`, `gapT=0, gapB=0`) gothic fluted sandstone pillar! Flared stepped base (`72 px` wide, `y=432..479`), sculpted vertical shaft (`40 px` wide = `1.67u` so `FarW` clears `ReturnFissure` at `178.2`!), weathered horizontal drum seams + chipped edges, carved acanthus/gothic capital (`72 px` wide, `y=0..48`), spiraling 24-PPU dark-outlined ivy vine tendrils (`#1B302C`..`#5C8F52`). |
| `ASSET-VA-05` | `VaultA_RoyalBanner.png` | **`56 × 144`** | `2.33 × 6.00u` | `24` / `Point` / `256` | W `(184.4, 41.2)`, E `(195.6, 41.2)` `scale=(1,1,1)` | `BG / -13` | Binary `0/255`, `0` fringe, `<= 18` cols | Inspired by `bannerBig_00.png`: hanging iron chains & gilded crossbar at top (`y=0..18`), royal crimson velvet pennant (`#3E0A12`..`#DE282C`) with vertical stepped pixel drapery folds, `#B08A40`/`#ECBE56` geometric border & bold readable central pixel sunburst/crown crest, frayed gold-tasseled swallowtail bottom, `1px` `#0D0A0E` outline. |
| `ASSET-VA-06` | `VaultA_Candelabra.png` | **`60 × 112`** | `2.50 × 4.67u` | `24` / `Point` / `128` | W `(184.6, 31.333)`, E `(195.4, 31.333)` `scale=(1,1,1)` | `BG / -10` | Binary `0/255`, `0` fringe, `<= 20` cols | Grounded flush (`gapB=0`) ornate 5-branch tarnished-brass gothic candelabra (`#382B28`, `#8A6628`, `#B08A40`, `#ECBE56`). Clawed tripod base (`y=92..111`), central twisted stem, 5 symmetrical curved arms holding ivory dripped wax candles (`#E8DFD1`, `#C9B38C`) with crisp pixel teardrop flames (`#F69F00`, `#FFDB59`, `#FFF1C4`). **ZERO baked semi-alpha glow** (real `Light2D` + embers handle glow!). |
| `ASSET-VA-07` | `VaultA_AltarDais.png` | **`304 × 76`** | `12.67 × 3.17u` | `24` / `Point` / `512` | `(190.0, 30.583)` `scale=(1,1,1)` | `BG / -13` | Binary `0/255`, `0` fringe, `<= 24` cols | Grounded flush (`gapB=0`, spans `Y=[29.0..32.167]`, meeting tapestry bottom `32.215` cleanly!). True 2D side-view 3-tier stepped warm-sandstone altar dais (NO top-down 3D skew!). Crisp carved stone step risers with Gothic quatrefoil/trefoil pixel panels, chipped block edges, central royal crimson carpet runner (`#581018`..`#C43034` + `#ECBE56` trim) cascading straight down the middle steps, `1px` `#0D0A0E` outline. |
| `ASSET-VA-08` | `VaultA_HangingIvy.png` | **`168 × 84`** | `7.00 × 3.50u` | `24` / `Point` / `256` | TopL `(184.8, 45.0)` `(1,1,1)`; TopR `(195.2, 45.0)` `(-1,1,1)`; CeilW `(179.5, 47.25)` `(1,1,1)`; CeilE `(200.5, 47.25)` `(-1,1,1)` | `BG / -11` | Binary `0/255`, `0` fringe, `<= 16` cols | Arch-draping sunlit ivy garland (`gapT=0` so `CeilW/E` kiss ceiling `Y=49.0`). Chunky Dead Cells pixel leaf clusters (`#0F1C1E`, `#1B302C`, `#2E4A42`, `#4F6B50`, `#5C8F52`, `#84AE58`), hanging trailing vine tips with `1px` dark outlines, accented by small clustered ivory (`#E8DFD1`) and crimson (`#96101A`, `#DE282C`) rosebuds. Zero fuzzy edges, zero `#000000` crush. |
| `ASSET-VA-09` | `VaultA_StonePlinth.png` | **`36 × 44`** | `1.50 × 1.83u` | `24` / `Point` / `64` | P1 `(199.6, 29.917)`, P2 `(202.3, 29.917)` `scale=(1,1,1)` | `BG / -9` | Binary `0/255`, `0` fringe, `<= 18` cols | Grounded flush (`gapB=0`, cap top at `Y=30.833`, leaving clean `0.21u` hover gap under VaultA scroll icons at `Y=31.04`!). Chunky carved gothic sandstone pedestal (`32px` wide cap/base, `22px` paneled shaft), gilded brass `#B08A40`/`#ECBE56` collar molding, chipped corner bevel, tiny `3–5 px` sunlit moss tuft at base, `1px` `#0D0A0E` outline. |
| `ASSET-VA-10` | `VaultA_RoyalCarpet.png` | **`96 × 24`** | `4.00 × 1.00u` | `24` / `Point` / `128` | `cx=180.0, 184.0`, `y=29.417` `scale=(1,1,1)` | `Ground / -2` | Binary `0/255`, `0` fringe, `<= 14` cols | Seamlessly tileable horizontally across `96 px` (`4.00u`)! Occupies bottom `12 px` (`y=12..23`, `gapB=0`): lush pixel-woven crimson velvet runner (`#3E0A12`, `#581018`, `#96101A`, `#C43034`) with repeating diamond-and-key gold brocade (`#B08A40`, `#ECBE56`), subtle fabric wear/dithering, fringed lower hem + `2px` dark `#0D0A0E` contact shadow hugging floor line `Y=29.0`. |
| `ASSET-VA-11` | `VaultA_MossFlowers.png` | **`48 × 24`** | `2.00 × 1.00u` | `24` / `Point` / `64` | `mx=179.6, 183.4, 196.6, 200.9`, `y=29.500` `scale=(1,1,1)` | `Ground / -1` | Binary `0/255`, `0` fringe, `<= 16` cols | Grounded flush (`gapB=0`, `y=29.50` fixes 3px sink!). Organic pixel moss mound (`groundFoliage_0_00` craft standard): layered emerald-to-olive leaf clusters (`#0F1C1E`..`#84AE58`), curved grass tufts, 4–5 tiny sunlit ivory (`#E8DFD1`), gold (`#FFDB59`), and crimson (`#DE282C`) wildflower blossoms with dark `1px` shadowed bases. |
| `ASSET-VA-12` | `VaultA_CrackedWallPatch.png` | **`48 × 64`** | `2.00 × 2.67u` | `24` / `Point` / `128` | Room A `(0.45, 1.333)` `scale=(1,1,1)`, tint `Color.white` | `BG / -10` | Binary `0/255`, `0` fringe, `<= 16` cols | Grounded flush (`gapB=0`) on Room A west wall! Drawn in exact sampled Room A `backWall_0..9` moss-slate brick palette (`#070D11`, `#1B2625`, `#2E422F`, `#334934`, `#39523A`, `#4D5C54`, `#6E7A85`) at `24×24` brick-course proportion, organic staggered outer stone silhouette (NOT a rectangle!) split by a deep jagged structural fracture (`#080C12`) with chipped mortar rim highlights and a subtle `2–3 px` warm golden light leak (`#FFCC7A`) inside the crack hinting at the sunlit chamber behind. |
| `ASSET-VA-13` | `VaultA_DarkFissure.png` | **`48 × 64`** | `2.00 × 2.67u` | `24` / `Point` / `128` | Room A `(0.55, 1.333)`; VaultA `(178.2, 30.333)` `scale=(1,1,1)` | `BG / -9` | Binary `0/255`, `0` fringe, `<= 16` cols | Grounded flush (`gapB=0`) shattered masonry breach! Deep jagged passage void (`#080C12`, `#0D0A0E`, stepped `#1A141E` interior depth rings) framed by asymmetric broken weathered stone blocks (`#262030`, `#3B4C5A`, `#4D5C54`, `#63534A` neutral stone working seamlessly in both Room A and VaultA), scattered pixel rubble & pebbles across `y=58..63`, crisp `1px` dark outline. |
| `SACRED-00` | `WallTapestry_04.png` | **`1082 × 1454` (LOCKED)** | `8.01 × 10.77u` | `135` / `Bilinear` / `2048` | `(190.0, 37.6)` `scale=(1,1,1)` | `BG / -12` | **DO NOT TOUCH** | Sacred tribute centerpiece. Preserved byte-for-byte; recessed inside `VaultA_CathedralBackdrop.png`'s pixel-art Gothic sandstone arch niche (`x=[240..432], y=[144..403]`). |

---

## 5. Exact VaultA UI & Scene Builder Polish Spec (For `@ui-engineer`)

### 5.1 Importer & Layout Updates (`NhaGiamGiengChuongBuilder.VaultA.cs`)
1. **`ConfigureVaultASpriteImporters()`**:
   - Keep `WallTapestry_04.png` at `135f, FilterMode.Bilinear, 2048` (asserted by `MapWiringTests.cs:2899`).
   - Unify ALL **13 `VaultA_*.png` sprites** to `24f PPU, FilterMode.Point, Uncompressed, mipmapEnabled = false` with tight `maxTextureSize` caps (`1024` for `CathedralBackdrop`; `512` for `SunbeamShaft`, `SandstoneColumn`, `AltarDais`; `256` for `SunArchWindow`, `RoyalBanner`, `HangingIvy`; `128` for `Candelabra`, `RoyalCarpet`, `CrackedWallPatch`, `DarkFissure`; `64` for `StonePlinth`, `MossFlowers`).
2. **`BuildRoomVaultA()` & `CreateRoomACrackedMasonry()`**:
   - Eliminate ALL non-uniform scaling (`(1.02, 1.30)`, `(0.88, 1.12)`, `(0.96, 0.96)`, `(1.00, 1.55)`, `(0.92, 1.45)`). Every sprite uses `localScale = Vector3.one` (or `new Vector3(-1f, 1f, 1f)` strictly for horizontal flip on right ivy / accent godray).
   - Apply exact grounded positions from Section 4 (`CathedralBackdrop` `(190.0, 39.0)`, `Skylight` `(190.0, 46.0)`, 4 `Columns` at `y = 39.0` with `FarW=176.5, FarE=203.5`, `AltarDais` `(190.0, 30.583)`, `Candelabras` `y = 31.333`, `Plinths` `y = 29.917`, `Carpet` `y = 29.417`, `Flora` `y = 29.500`, `ReturnFissure` `(178.2, 30.333)`, Room A `IntactMasonry` `(0.45, 1.333)` with `Color.white`, Room A `WallFissure` `(0.55, 1.333)`).
   - Preserve `WallTapestry_04` at `(190.0, 37.6)` (`MapWiringTests.cs:2900-2901`), `I20/I21` scrolls at `(199.6, 29.0)` / `(202.3, 29.0)` (`:2947-2950`), `CameraFocusPoint = (190.0, 37.6)` and `FocusOrthoSize = 6.6f` (`:2931-2933`).

### 5.2 VaultA Curated Typography & Pixel-Gothic World-Space UI
- **Font Loading Helper (inside `NhaGiamGiengChuongBuilder.VaultA.cs`)**:
  - Load curated fonts directly via `AssetDatabase.LoadAssetAtPath<Font>`:
    - Display / Titles / Prompt Verb: `Assets/_Project/Art/Fonts/crimson_pro_bold.ttf`
    - Quote Body / Hints: `Assets/_Project/Art/Fonts/crimson_pro_regular.ttf`
    - Keycap `[E]`: `Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf`
  - **ZERO references to `LegacyRuntime.ttf`** or any banned font in `style-bible.yaml`. Throw a clear `InvalidOperationException` if any curated font asset is missing.
- **Dedicated `BuildVaultAPromptBadge(GameObject targetGo, string keyGlyph, string actionLabel, float width)`**:
  - Used for `I22_VaultA_Entry` (`"E"`, `"Vào"`, `184f`), `I23_VaultA_Exit` (`"E"`, `"Quay lại"`, `238f`), and `I24_VaultA_Inscription` (`"E"`, `"Quan sát"`, `246f`).
  - Canvas: `WorldSpace`, `VFX` layer, `sortingOrder = 25`, `sizeDelta = (width, 52f)`, `localScale = Vector3.one * 0.0125f` (`80 canvas px / unit`), plus `CanvasGroup` for smooth fade-in.
  - Pixel-gothic frame stack (matching `DarkFantasyHud.cs` & `style-bible.yaml` UI tokens):
    1. `DropShadow` (`#060408` @ `0.78` alpha, offset `+2, -2`).
    2. `OuterGoldFrame` (`#B08A40`, `2px`).
    3. `InnerIronBevel` (`#2E2830`, inset `2px`).
    4. `ObsidianFill` (`#0D0A0E` @ `0.95` alpha, inset `4px`, `>= 11:1` text contrast over sunlit sandstone).
    5. Left/right midpoint diamond ornaments (`8×8` `#ECBE56` rotated 45° with `4×4` `#96101A` crimson center).
    6. Left-docked `KeycapPlate` (`32×32`, `#2E2830` fill + `2px` `#ECBE56` rim) displaying `E` in `jetbrains_mono_regular.ttf` (`fontSize = 20`, `Bold`, `#ECBE56`, hard black `Shadow(1.2, -1.2)`).
    7. Right-aligned/centered `ActionLabel` (`crimson_pro_bold.ttf`, `fontSize = 23`, `#E2D4B8`, `HorizontalWrapMode.Overflow`, `VerticalWrapMode.Overflow`, hard black `Shadow(1.5, -1.5)`).
  - Placement: `I24_VaultA_Inscription` `PromptIndicator` at `localPosition = (0f, 2.35f, 0f)` (world `Y = 31.35`, strictly below `WallTapestry_04` bottom `32.215`).
- **Dedicated `BuildVaultAInscriptionBanner(GameObject targetGo, string title, string body, out Text titleText, out Text bodyText)`**:
  - Canvas: `WorldSpace`, `VFX` layer, `sortingOrder = 26`, `sizeDelta = (640f, 186f)`, `localScale = Vector3.one * 0.0125f` (`8.00u × 2.325u`, matching `WallTapestry_04`'s `8.01u` width!), plus `CanvasGroup` for smooth `0.16s` ease-out fade-in.
  - **Non-Occluding Placement**: `localPosition = (0f, 1.85f, 0f)` -> world center `(190.0, 30.85)`, spanning **`Y = [29.69 .. 32.01]`** — **`0.20u` strictly BELOW `WallTapestry_04`'s bottom (`32.215`)** and `2.69u` safely inside the `Y = [27..41]` camera viewport!
  - Pixel-gothic double-frame hierarchy:
    1. `DropShadow` (`#050407` @ `0.82` alpha, offset `+4, -4`).
    2. `OuterGoldFrame` (`#B08A40`, `3px`).
    3. `InnerIronBevel` (`#2E2830`, inset `3px`).
    4. `ObsidianFill` (`#0D0A0E` @ `0.96` alpha, inset `6px`).
    5. `InnerFiligreeLine` (`#B08A40` @ `0.48` alpha, `1px` inner hairline at inset `10px`).
    6. 4 corner gold diamonds (`10×10` `#ECBE56`, 45°, `#96101A` `4×4` core) + 1 top-center crest diamond (`12×12` `#ECBE56`).
    7. `TitleText`: `crimson_pro_bold.ttf`, `fontSize = 26`, `#ECBE56`, centered top band (`y` top inset `16px`), `Shadow(1.5, -1.5)`, `VerticalWrapMode.Overflow`.
    8. `DividerRule`: `2px` horizontal `#B08A40` rule (`380px` wide) with central `8×8` `#ECBE56` diamond between title and quote.
    9. `LoreText` (bound to `WallInscription._bannerText`): `crimson_pro_regular.ttf`, `fontSize = 20`, **`lineSpacing = 1.24f`** (prevents stacked Vietnamese diacritic collision), `#E2D4B8`, `HorizontalWrapMode.Wrap`, `VerticalWrapMode.Overflow`, `Shadow(1.2, -1.2)`, `26px` horizontal padding.
    10. `DismissHint`: `crimson_pro_regular.ttf`, `fontSize = 14`, `#8C94A0`, `"[E] Đóng  ·  Di chuyển để rời đi"` along bottom inset `10px`.

### 5.3 Runtime Script Fixes (`Scripts/VaultA/*.cs`) & Test Contract Preservation
1. **`WallInscription.cs`**:
   - Add optional `[SerializeField] private Text _titleText;` and optional `[SerializeField] private CanvasGroup _bannerCanvasGroup;` / `_promptCanvasGroup`.
   - Keep existing `Configure(...)` 12-arg signature 100% intact (add optional `Text titleText = null` at the end OR overload) so all existing `VaultAChamberTests` calls compile unchanged.
   - `ApplyBannerText()`: if `_titleText != null`, set `_titleText.text = _title` and `_bannerText.text = _body`; else preserve fallback `$"{_title}\n{_body}"` on `_bannerText` (`VaultAChamberTests:444` passes in both modes!).
   - `CanInteractNow()`: also return `false` when `MinimapHud.IsAnyFullMapOpen` or `Time.timeScale <= 0.001f`.
   - Keep `_bannerRoot.SetActive(_isReading)` and `_promptIndicator.SetActive(_promptVisible)` **synchronous** so EditMode tests stay deterministic; when `Application.isPlaying`, smoothly ease `_bannerCanvasGroup.alpha` (`0 -> 1` over `0.16s` unscaled ease-out) and `_promptCanvasGroup.alpha` (`0.14s`).
2. **`PassageTransition.cs`**:
   - `CanInteractNow()`: also return `false` when `MinimapHud.IsAnyFullMapOpen` or `Time.timeScale <= 0.001f`.
3. **`ChamberFramingSequence.cs`**:
   - Call `MinimapHud.SetSequenceBlocked(true)` in `CaptureAndHideHud()` and `MinimapHud.SetSequenceBlocked(false)` in `RestoreHud()` and `RestoreStateAfterInterrupt(...)` (ensuring `MinimapHud` cannot stay open during framing and always unlocks cleanly on completion, `OnDisable`, or `OnRunFinished`).
4. **`ScreenFadeOverlay.cs` + `CreateVaultAScreenFadeOverlay()`**:
   - Set `scaler.matchWidthOrHeight = 0.5f` so letterbox bars scale consistently across `16:9`, `16:10`, and `21:9`.
   - Use `#08060A` obsidian letterbox bars with a subtle `2px` inner tarnished-gold hairline (`#B08A40` @ `0.42` alpha) on the bottom edge of `LetterboxTop` and top edge of `LetterboxBottom`.
   - Replace linear `Mathf.Lerp` with smoothstep (`t * t * (3f - 2f * t)`) in `FadeTo` and cubic ease-out (`1f - (1f - t) * (1f - t) * (1f - t)`) in `SlideLetterbox` (while keeping `duration <= 0f` instant!).
5. **New EditMode Guard Tests (`VaultAChamberTests.cs`)**:
   - Verify all 13 `VaultA_*.png` `.meta`/importer configs specify `24f` PPU + `FilterMode.Point` and `WallTapestry_04.png` remains `135f` PPU untouched.
   - Verify `WallInscription` supports separate `_titleText` + `_bannerText` without breaking legacy single-text fallback, and blocks interaction when `Time.timeScale == 0f` or `MinimapHud.IsAnyFullMapOpen`.
   - Verify `ChamberFramingSequence` sets/clears `MinimapHud.IsSequenceBlocked` cleanly across normal completion, `OnDisable`, and run-end abort.
   - Verify `NhaGiamGiengChuongBuilder.VaultA.cs` contains zero `LegacyRuntime.ttf` references and loads curated `crimson_pro_*` / `jetbrains_mono_regular` fonts, and verify `InscriptionBanner` world top edge stays strictly below `WallTapestry_04` bottom edge (`32.215f`).

---

## 6. Verification & Sign-Off Gates (For `@critic`)

1. **AGS v4.0 Visual QA (`VC-VISUAL-QA` + `AD-VISUAL`)**:
   - All 13 `VaultA_*.png` match exact `(W×H)` table in Section 4 at 24 PPU Point, pass `python .ags/cli.py media check sprite <file> --no-receipt` with `0 FAIL`, exhibit crisp 1px dark outlines & pixel clusters (zero smooth straight HD lines, zero bright alpha fringes on 12 solid props).
   - `git diff -- Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png` is **empty** (100% unmodified).
   - AFTER contact sheet visually confirmed side-by-side against native Prison 24-PPU sprites + Room_VaultA composite around `WallTapestry_04.png`.
2. **AGS v4.0 UX & Code Review (`UX-FLOW` + `LP-CODE-REVIEW`)**:
   - Zero `LegacyRuntime.ttf` or banned fonts in VaultA builder/scripts (`ags media check font` = `PASS` on all VaultA files).
   - Zero non-uniform sprite scale distortion in `BuildRoomVaultA()`; `InscriptionBanner` top edge `< 32.215u` (zero tapestry occlusion); Vietnamese diacritics rendered cleanly with `lineSpacing >= 1.24f`.
   - `dotnet build D:\thietkegame\.fortress-workspaces\vaulta-pixel-polish\thietkegame.slnx` compiles with `0 errors`.
   - Zero manual `.meta` edits (`git diff -- "*.meta"` empty unless generated by Unity batch reimport inside the isolated worktree); `d:\thietkegame` completely untouched.
