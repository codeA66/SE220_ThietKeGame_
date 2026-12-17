# Art Bible — Bellwell

- **Official Game Title:** **Bellwell** (`SE220_ThietKeGame_`, SE220 Academic Game Design Course Project — non-commercial / educational)
- **Engine & Pipeline:** Unity `6000.6.9f1` · URP 2D `17.6.0` · Linear Color Space · HDR + ACES Tonemapping (`DeadCells_PostProcessProfile.asset`)
- **Target Platform:** **Windows x64 (`StandaloneWindows64`, Direct3D 11) ONLY**
- **Machine-Readable Style Lock:** [design/art/style-bible.yaml](style-bible.yaml) (`style_bible_version: 1`)
- **Asset Inventory & Provenance:** [design/assets/asset-manifest.md](../assets/asset-manifest.md)
- **Companion Technical Specs:** [lookdev-shader-spec.md](lookdev-shader-spec.md) · [vaulta-lookdev-shader-spec.md](vaulta-lookdev-shader-spec.md) · [juice-matrix.md](juice-matrix.md) · [sound-bible.md](../audio/sound-bible.md) · [metric-kit.md](../levels/metric-kit.md)
- **Scope Boundary:** Governs Bellwell core gameplay, UI/HUD, Stage 1 (`NhaGiamGiengChuong` + `VaultA`), Stage 2 (`Main_Level` GothicDungeon overhaul), Player, Enemies, and VFX. Boss Death (`DeathArena.unity`, `Assets/_Project/Features/BossDeath/**`) is governed by its completed Phase 1/2 specs and excluded from Waves 1–3 rewrites.

---

## 1. Visual Identity Statement & Core Visual Pillars

> **One-Line Visual Rule:** *Bellwell reads as a razor-crisp gothic subterranean dungeon where warm torchlit focal accents and a blazing hero silhouette carve instant figure-ground clarity out of cold, normal-mapped slate shadows.*

### Core Visual Pillars
1. **Value-First Silhouette Clarity (*Framed Ink*):** Every gameplay frame MUST read cleanly in 3–4 grayscale value steps in `< 1s` before hue enters. Backgrounds stay quiet and low-contrast (`60%` dominant canvas); solid platforms and architectural piers define clean `30%` midground frames; hero, enemy windups, interactive shrines, and lethal projectiles claim the `10%` peak-luminance focal budget (`min_fg_bg_luma_delta >= 0.14`).
2. **Zero-Mixel Texel Discipline:** Pixel density is strictly locked by tier — **`24 PPU`** for Prison & VaultA architecture/props (`FilterMode.Point`, `localScale = (±1, 1, 1)`) and **`32 PPU`** for actors, enemies, and combat VFX (`FilterMode.Point`). Never apply arbitrary non-uniform transform stretches or mixed-PPU Bilinear props alongside crisp pixel masonry (single documented exception: `WallTapestry_04.png` in Section 6.3).
3. **Chiaroscuro Temperature Polarity:** Cool subterranean dungeon fills (`~7600 K`, slate/teal/indigo `#080C12`..`#1D2E42`) oppose warm amber torchlight, sunlit sandstone, and gilded bronze (`~3400 K`, `#FFCC7A` / `#F69F00`) sculpted across normal-mapped surfaces (`Universal2D` + `NormalsRendering`), with selective HDR bloom strictly above `threshold = 1.05`.
4. **Diegetic Gothic Craft Over Generic UI Slop:** Every menu, HUD frame, prompt badge, and lore banner speaks the same obsidian-iron-tarnished-gold pixel-gothic visual grammar (`VaultA_UiFrame9Slice.png` + curated SIL OFL 1.1 `Crimson Pro` & `JetBrains Mono`) — zero untextured SaaS boxes, zero banned system fonts, zero unreadable tint crushing.

---

## 2. Mood, Atmosphere, Lighting & VFX Contract

### 2.1 URP 2D Lighting & Post-Processing Baseline
Locked to [style-bible.yaml](style-bible.yaml) (`lighting.*`) and `DeadCells_PostProcessProfile.asset`:
- **Tonemapper & HDR:** Linear HDR (`m_ColorGradingMode: 1`), **ACES Tonemapping**, Bloom `threshold = 1.05` (`intensity = 0.42` in VaultA/Stage 1 baseline).
- **Color Temperature Polarity:** Key `3400 K` (warm amber torches, braziers, sunlit shafts) vs Fill `7600 K` (cool abyssal slate/teal/twilight).
- **Exposure & Contrast Guardrails:** `min_fg_bg_luma_delta >= 0.14`, `max_clipped_highlight_pct <= 5.0%`, `max_crushed_shadow_pct <= 70.0%`.
- **2D Shadow RenderTexture Cap:** `Renderer2D.asset` caps `m_MaxShadowRenderTextureCount = 2` (`m_LightRenderTextureScale = 0.5`). Decorative torches, ambient fills, and rim lights MUST keep `m_ShadowsEnabled: 0`.

### 2.2 Stage 1 vs Stage 2 Lighting, Palette & Mist Contract

| Dimension | Stage 1: `NhaGiamGiengChuong` (Prison) | Stage 1 Oasis: `VaultA` Sanctuary | Stage 2: `Main_Level` (**Wave 2 GothicDungeon Overhaul Target**) |
| :--- | :--- | :--- | :--- |
| **Emotional Target** | Claustrophobic, damp subterranean descent; cold moss-slate stone broken by warm iron torches and bell-shaft light | Sacred, sunlit warmth and sudden architectural awe framing `WallTapestry_04.png` | Escalating ruined cathedral bastion; deeper nocturnal violet-indigo sky & shadowed colonnades leading toward the Boss descent |
| **Dominant Gamut (60%)** | Cold moss-slate & wet stone (`#080C12`, `#0F1C1E`, `#1B302C`, `#2E4A42`) | Warm shadowed cathedral stone & twilight bays (`#0A0D14`, `#1D2330`, `#382B28`, `#4D4747`) | Nocturnal indigo-plum masonry & ruined arches (`#080C12`, `#182060`, `#262030`, `#3B4C5A`) — lift crushed black voids via cool twilight fill lights |
| **Secondary Form (30%)** | Course-block walls, chains, grates, weathered banners (`#3B4C5A`, `#4D5C54`, `#6E7A85`) | Normal-mapped sandstone piers, crimson velvet banners, pine ivy (`#63534A`..`#B8A894`, `#581018`, `#2E4A42`) | `GothicDungeon` painted stone & carved stonework re-balanced to read clearly against darker parallax backplates (`delta_luma >= 0.14`) |
| **Focal Accents (10%)** | Amber torches `#FFCC7A`, scrolls `#73F2FF`/`#00F828`, enemy telegraphs `#DE282C`, Hero flame-head | Skylight gold `#FFDB59`/`#FFF1C4`, HDR candle tips, `WallTapestry_04`, relic scrolls | Warm amber navigation braziers (`3400 K`) marking vertical routes & exits, bright cyan/crimson combat VFX, Hero flame-head |
| **Ground Mist (`GroundMist2D`)** | **STRICT RULE:** Render exclusively on `Background` sorting layer at **`sortingOrder = -8`** with **low alpha (`0.15–0.35`)** so mist hugs behind terrain/actors and NEVER washes out combat readability *(Wave 2 cleanup: dial down current `Mat_GroundMist_Prison.mat` alpha from `0.62` into `[0.20..0.35]`)* | Warm sanctuary floor mist (`alpha = 0.15`) + West Fissure cool prison spill (`alpha = 0.30`), both locked on **`Background / -8`** | Restrained low-alpha twilight floor mist (`alpha = 0.18–0.28`, cool slate-indigo tint) strictly on **`Background / -8`** — zero mist on `Actors`, `VFX`, or `Foreground` |

### 2.3 Combat VFX & Photosensitivity Contract (`WCAG 2.3.1`)
- **Unlit HDR Combat VFX:** All combat flashes, weapon arcs, hit sparks, arrow trails, explosion cores, and dodge afterimages MUST render **Unlit** (`DeadCells/EmissiveHdr2D`, `DeadCells/SpawnSpark2D`, or `RuntimeSprites` unlit path) on the **`VFX`** sorting layer so dynamic room lighting never dims lethal combat tells. Selective linear HDR emission (`[1.5..3.0]`) drives crisp bloom strictly above `1.05` without white-clipping the frame (`<= 5.0%`).
- **Hard Flash Ceiling (`<= 3 Hz`):** No full-screen flash, emissive pulse, hit-flash strobe, or flame-head modulation may exceed **`3.0 Hz`** (`WCAG 2.3.1`). `Player_SpawnHeadGlow.mat` is locked at `_PulseSpeed = 2.2 Hz`.
- **Single-Owner `_Flash` & Motion Comfort:** `PlayerFeedback.cs` is the sole writer of Player `_Flash` (unscaled `t * t` decay); `CameraFollow2D.ScreenShakeScale` (`[0.0..1.0]`) scales both shake and directional punch for motion-sensitive players.

---

## 3. Shape Language, Sorting Stack & Texel Scale Contract (Zero Mixels)

### 3.1 Scale Tier Contract (Synchronized to `style-bible.yaml`)

| Scale Tier (`style-bible.yaml`) | PPU | FilterMode | Transform Scale Rule | Usage & Examples |
| :--- | :---: | :---: | :--- | :--- |
| **`prison_masonry_and_props`** | **`24 PPU`** | `Point` | `localScale = (1, 1, 1)` or `(-1, 1, 1)` mirror only | Stage 1 (`NhaGiamGiengChuong`) modular walls, floors, arches, chains, banners, weapons/items pickups (`1.0 u = 24 px`) |
| **`vaulta_sanctuary_tier`** | **`24 PPU`** | `Point` | `localScale = (±1, 1, 1)` strictly | All `15` `VaultA_*.png` props & `VaultA_UiFrame9Slice.png`, plus `12` Sobel normal maps (`1:1` match with Prison masonry) |
| **`actors_and_combat_vfx`** | **`32 PPU`** | `Point` | Uniform scale (`1.0` default); zero aspect warping | Hero (`Player/Sprites`, `Weapons/Bows/PlayerFrames`), 5 enemy families (`Rat`, `zombie`, `zombieShield`, `deadArcher`, `grenadier`), projectiles, combat VFX (`1.0 u = 32 px`) |
| **`gothic_dungeon_4x_atlas`** | **`32 PPU` / `128 PPU`** | `Point` | Uniform grid-locked tile placement | Stage 2 (`Main_Level`) `GothicDungeon` sheets (`4` sheets @ `32 PPU`; `TerrainAndRuins_4x` @ `128 PPU` capped `4096`). **Wave 2 Rule:** Never stretch non-uniformly; pad non-mult-4 sheets (`1448×1086 -> 1448×1088`) for clean BC7 blocks |
| **`WallTapestry_04.png` Exception** | **`135 PPU`** | `Bilinear` | `(1, 1, 1)` at `(190.0, 37.6)` | **Intentional Easter Egg** — explicitly exempted (Section 6.3) |

### 3.2 Canonical URP 2D Sorting Layer Stack (`ProjectSettings/TagManager.asset`)
Every sprite, tilemap, mist quad, and particle system MUST respect the exact back-to-front layer contract:

1. `ParallaxFar` — Distant dungeon sky/horizon grayscale silhouettes (`ParallaxGradientMap2D`).
2. `ParallaxMid` — Mid-distance arches, towers, chains.
3. `Background` — Room back walls (`-19..-10`), recessed props, `WallTapestry_04` (`-12`), **Ground Mist strictly at `Background / -8`**.
4. `Ground` — Solid walkable tilemaps, carpets/flora (`-2..-1`), ledges, platforms.
5. `Actors` — Enemies, interactables, Hero body & persistent flame-head (always strictly in front of `Background / -8` mist).
6. `VFX` — Unlit HDR hit sparks, weapon slashes, projectiles, world-space prompts (`order 25–26`), floating damage numbers.
7. `Foreground` — Optional framing silhouette overhang beams (low-frequency rest planes only, never blocking combat sightlines).

### 3.3 Shape Grammar
- **Hero:** Compact vertical silhouette (`0.80u × 1.60u` collider), dark sweeping cloak/scarf with razor-readable glowing flame-head crown; fast triangular slash arcs extending clearly past body width.
- **Enemies:** Distinct thumbnail silhouettes at 1× zoom — low horizontal sprint (`Rat`), hunched lunger (`Zombie`), towering rectangular shield wall (`Shield`), upright bow draw (`Archer`), squat barrel silhouette with lobbed arc (`Grenadier`).
- **Architecture vs Platforms:** Solid walls use thick `1.0u` beveled stone courses with dark `1px` structural outlines; drop-through `OneWay` platforms (`0.25u` thick) use visually thin timber beams so traversal affordance is instant.

---

## 4. Color System & Gamut Masking

All swatches below are locked verbatim to [design/art/style-bible.yaml](style-bible.yaml) (`max_delta_e <= 28`):

| Band (Proportion) | Hex Palette (`style-bible.yaml`) | Functional Role |
| :--- | :--- | :--- |
| **Background (60%)** | `#080C12`, `#070D11`, `#0F1C1E`, `#1B302C`, `#1D2E42`, `#2E4A42`, `#182060`, `#262030`, `#382B28`, `#261420`, `#36101C` | Quiet atmospheric depth; low chroma, unified shadow shapes (`soft/lost edges`) |
| **Midground (30%)** | `#3B4C5A`, `#4D5C54`, `#63534A`, `#6E7A85`, `#8C7A68`, `#85CCC2`, `#4F6B50`, `#7A5940`, `#583078`, `#2E5A88` | Playable masonry, columns, banners, ivy, interactive stone architecture |
| **Foreground (10% structural)** | `#B8A894`, `#E8DFD1`, `#C9B38C`, `#4B7B8C`, `#5C8F52`, `#9E785B`, `#D4A86A`, `#8A648C`, `#D8DCE6` | Walkable rim highlights, sunlit stone caps, readable prop rims |
| **Accent (Focal Apex)** | `#FFCC7A`, `#FFDB59`, `#F5C07A`, `#F69F00`, `#73F2FF`, `#2030E8`, `#401098`, `#00F828`, `#B0F828`, `#2DD4BF`, `#0A9970`, `#4BDA6C`, `#F898C8`, `#D9A74A` | Hero flame-head, torches, scroll upgrades (Brutality/Tactics/Survival), gold, parry/dodge glints |
| **Danger (Combat Tells)** | `#581018`, `#601830`, `#96101A`, `#DE282C`, `#C4581E`, `#F24747`, `#D9468F`, `#FF00FF`, `#D12F3F` | Lethal enemy windups, player health loss/blood, grenades, critical hit flashes |
| **UI (Gothic Kit)** | `#0D0A0E` (Obsidian), `#2E2830` (Iron), `#B08A40` (Tarnished Gold), `#ECBE56` (Bright Gold), `#E2D4B8` (Bone), `#8C94A0` (Muted Ash) | Unified dark-fantasy HUD, menus, prompts, tooltips |

- **Colorblind-Safe Redundancy:** Every semantic color cue (scroll stats, enemy parry/unblockable windups, low-HP alert, key prompts) MUST pair hue with a distinct **icon silhouette, shape border, or audio caption** (`AudioSettingsService.OnAudioCaptionEvent`).

---

## 5. Character Direction & Hero Persistent Flame-Head Readability

### 5.1 Hero (The Prisoner) & Persistent Flame-Head Contract
- **Palette-Swap Body Pipeline:** Hero frames (`391` core + `800` bow frames @ `32 PPU Point`, Linear Uncompressed RGBA32) render through `Player_PaletteSwap.mat` (`DeadCells/PaletteSwapLit2D`) using 256-entry LUT textures (`Player_Palette_French.png`, `Player_Palette_HollowKnight.png`). `_SelfLitWeight = 0.52` guarantees the hero silhouette stays readable even inside unlit corridors (`min_fg_bg_luma_delta >= 0.14`).
- **Persistent Flame-Head Readability (Wave 2 Visual Pillar):**
  - Currently `PlayerSpawnHead.cs` + `Player_SpawnHeadGlow.mat` (`DeadCells/PaletteSwapGlow2D`, `_PulseSpeed = 2.2 Hz`) only showcase the glowing head during the spawn-intro crawl sequence, leaving the hero's head visually subdued during active dungeon combat.
  - **Wave 2 Contract:** Implement a persistent, animated **Hero Flame-Head** visual beacon anchored to the hero's head socket across idle, run, jump, fall, climb, roll, and attack poses:
    - **Luminance & Palette:** Bright luminous core (`#FFF1C4` / `#FFDB59` or cyan-ember `#73F2FF` synchronized to active palette LUT row) with soft warm/cyan ember trail sparks (`SpawnSpark2D` / Unlit HDR above `1.05` bloom threshold), creating an instant `< 0.2s` eye-lock against both Stage 1 moss-slate and Stage 2 dark-indigo ruins.
    - **Strict Restraint & Readability:** Flame trail stays compact (`<= 0.45u` height above head, trailing opposite velocity), pulses strictly **`<= 2.5 Hz`** (`< 3.0 Hz` WCAG ceiling), fades cleanly during invulnerable dodge-roll/death shatter, and NEVER obstructs overhead platform edges or enemy attack telegraphs.

### 5.2 Enemies
- All 5 non-boss enemies (`Rat`, `zombie`, `zombieShield`, `deadArcher`, `grenadier`, `32 PPU Point`, Standalone `BC7 HQ`) render via `DeadCells/MobFleshSwapLit2D` (`_SelfLitWeight` + exact `#FF00FF` flesh replacement + crisp post-lit `_FlashColor` on hit). Enemy attack telegraphs MUST read against dark backdrops via high-contrast Unlit danger flashes (`#FFDB59` / `#DE282C`) paired with frame-accurate audio cues (`<= 25 ms` onset).

---

## 6. Environment Design Language & Easter Egg Exception

### 6.1 Stage 1 — `NhaGiamGiengChuong` (Prison & `VaultA`)
- **Modular 24-PPU Architecture:** `10` room prefabs (`AB`, `CD`, `ELF`, `G`, `HJK`, `U1_UpperPromenade`, `VaultA`, `W1_EastCourtyard`, `W2_SewerCistern`, `W3_WestBastion`) built on `1.0u = 24px` solid tile courses, paired with `50` Prison + `12` VaultA Sobel normal maps (`_NormalMap` secondary textures), top-pinned `VertexSway2D` hanging banners/vines, and `ParallaxGradientMap2D` far backdrops.
- **Wave 2 Stage 1 Polish Targets:** Normalize `Mat_GroundMist_Prison.mat` alpha into `[0.20..0.35]` strictly on `Background / -8`, verify zero stray `LegacyRuntime.ttf` prompts outside VaultA, and keep all `94` room torches flicker-throttled (`~12 Hz` mesh radius updates, off-screen culled).

### 6.2 Stage 2 — `Main_Level` (GothicDungeon Overhaul Target — Wave 2)
- **Current Gaps:** `Main_Level.unity` mixes 4x AI-painted `GothicDungeon` sheets (`5` PNGs, `3` non-mult-4 BC7 offenders at `1448×1086`) with flatter lighting and weak foreground/background value separation compared to Stage 1's polished `VaultA` sanctuary.
- **Wave 2 Overhaul Contract:**
  1. Pad the `3` non-mult-4 `GothicDungeon` sheets (`1448×1086 -> 1448×1088`) so 100% of Stage 2 Standalone BC7 sheets are mult-4 clean.
  2. Establish explicit **3-plane depth separation** (`ParallaxFar` cool nocturnal silhouette -> `Background` recessed arches + `Background / -8` low-alpha mist -> `Ground` crisp high-value walkable caps).
  3. Apply sculpted **Warm-Key (`3400 K`) vs Cool-Twilight-Fill (`7600 K`)** `Light2D` navigation breadcrumbs guiding the player toward Scroll pedestals, vertical shafts, and the East Wing Boss Death exit without exceeding `2` shadow RenderTextures.

### 6.3 Documented Easter Egg Exception — `WallTapestry_04.png` (KEEP AS-IS)
- **File:** `Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png` (`1084 × 1456`, `135 PPU`, `FilterMode.Bilinear`, Standalone `BC7 HQ`, `maxTextureSize = 2048`).
- **Governance Rule:** **USER-LOCKED INTENTIONAL EASTER EGG TRIBUTE — KEEP AS-IS (READ-ONLY).**
- **Art Integration:** Rather than altering or pixelating `WallTapestry_04.png`, `VaultA_CathedralBackdrop.png` (`672×480 @ 24 PPU Point`) constructs a carved Gothic sandstone sanctuary niche (`x=[240..432], y=[144..403]`) with `#0D0A0E` shadow recess and brass bosses framing the portrait at `(190.0, 37.6)` (`BG / -12`), lit by `VaultA_TapestrySpotlight` (`#FFF4E2`, `0.90`) while `VaultASanctuaryGodRay2D`'s SDF clearance (`_TapestryClearance = 0.84`) keeps the portrait haze-free. `InscriptionBanner` renders strictly below the tapestry bottom (`Y <= 32.01` vs tapestry bottom `32.215`).

---

## 7. UI & HUD Visual Direction (Wave 1 Nuclear Unification Contract)

Wave 1 unifies `MainMenu`, `PlayerHUD`, `PauseMenu`, `DefeatScreen`, `ScrollUpgradeMenu`, `MinimapHud`, and world-space prompts under one studio UI system:

1. **Unified Reference Resolution (`1920 × 1080`):** Every screen-space `CanvasScaler` across MainMenu, HUD, Pause, Defeat, and Modals MUST lock to `ScaleMode.ScaleWithScreenSize`, **`referenceResolution = (1920, 1080)`**, **`matchWidthOrHeight = 0.5f`** (migrating legacy `PlayerHUD.prefab` from `1280×720` to `1920×1080` so font sizes, stroke weights, and 9-slice borders stay 100% consistent across screens).
2. **Shared VaultA 9-Slice Pixel-Art UI Kit:** Standardize frames, modal plates, button borders, and tooltips on `Assets/_Project/Art/Environment/Prison/Sprites/VaultA_UiFrame9Slice.png` (`48×48 @ 24 PPU Point`, `spriteBorder = (14, 14, 14, 14)`, `Image.Type.Sliced`) paired with obsidian fill (`#0D0A0E` @ `92%–96%` alpha), iron inner bevel (`#2E2830`), tarnished/bright gold trim (`#B08A40` / `#ECBE56`), and crimson-cored diamond ornaments (`#96101A`).
3. **Zero Double-Tint `Image.color * ColorBlock` Multiplication (HARD RULE):**
   - Unity UGUI `Selectable` with `Transition.ColorTint` multiplies `targetGraphic.color * ColorBlock.<stateColor>` per channel. Multiplying a pre-darkened `Image.color` (e.g., `#2E2830` or `#786034`) by a dark `ColorBlock.normalColor` crushes UI buttons into illegible muddy silhouettes!
   - **Mandatory Pattern:** Every `Button` / `Toggle` / `Slider` using `ColorTint` MUST set **`targetGraphic.color = Color.white`** (`#FFFFFF`) and express all Normal / Highlighted / Selected / Pressed / Disabled states exclusively through `ColorBlock` (matching `MainMenu.cs:120-131`), OR keep static tint on a non-target child plate while `ColorBlock` drives a white-base 9-slice frame.
4. **Curated Vietnamese-Capable OFL Typography:**
   - Display / Titles / Headers: `Assets/_Project/Art/Fonts/crimson_pro_bold.ttf`
   - Body / Descriptions / Prompts (`>= 16 px` floor at `1920×1080`): `Assets/_Project/Art/Fonts/crimson_pro_regular.ttf` (`lineSpacing >= 1.20f` for stacked Vietnamese diacritics)
   - Keycaps / Numeric Counters / Timers: `Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf`
   - **Zero Banned Defaults:** `LegacyRuntime.ttf`, `Arial`, `Roboto`, `Inter`, `Helvetica`, etc. are strictly banned (`ags media check font` = `0 FAIL`).
5. **WCAG Contrast, Safe Areas & Navigation:**
   - Minimum **`4.5:1` contrast ratio** for normal text and **`3.0:1`** for large headings/keycaps (e.g., `#E2D4B8` Bone on `#0D0A0E` Obsidian yields `> 13:1`; `#ECBE56` Bright Gold on `#0D0A0E` yields `> 11:1`; `#8C94A0` Muted Ash on `#0D0A0E` yields `> 6.2:1`).
   - Enforce **`3.5%–5%` viewport safe margins** (`>= 68 px` horizontal, `>= 38 px` vertical at `1920×1080`) on all pinned HUD corners and menu frames.
   - Every menu/modal (`MainMenu`, `PauseMenu`, `DefeatScreen`, `ScrollUpgradeMenu`) MUST set a valid initial `EventSystem.current.SetSelectedGameObject(...)` focus on open and support full Keyboard + Gamepad navigation (`WASD`/Arrows/D-Pad + `Enter`/`Space`/South confirm + `Esc`/East cancel).

---

## 8. Asset Standards, Compression & Performance Budgets (Windows x64 D3D11)

- **Shipping Baseline (PR #51 Verified on `StandaloneWindows64`, D3D11, `ManagedStrippingLevel.Low`):**
  - Build Report Textures: **`160.8 MB`** (Hard Budget Ceiling: **`<= 180.0 MB`**).
  - Complete Build Size: **`257.3 MB`** (Hard Budget Ceiling: **`<= 320.0 MB`**).
- **Texture Format Rules:**
  - Palette-indexed hero/bow sprites, palette LUTs, and grayscale parallax strips: strictly **`Uncompressed RGBA32`** (`sRGBTexture = false` on index sprites).
  - Small `24 PPU` Prison/VaultA props & normal maps: **`Uncompressed`**, `FilterMode.Point`, `mipmapEnabled = false`.
  - Large/sheet assets (Enemies, GothicDungeon, VFX, `VaultA_CathedralBackdrop`, `WallTapestry_04`): Standalone **`BC7 HQ`** (`textureFormat: 25`, `compressionQuality: 100`). **Zero new non-mult-4 BC7 textures permitted** (`width % 4 == 0 && height % 4 == 0`, enforced by `VramAndShippingBudgetTests.cs`).
- **Naming Convention (All New Assets):** `[category]_[context]_[name]_[variant].[ext]` (e.g., `spr_ui_frame_9slice_01.png`, `vfx_hero_flamehead_01.png`). Existing pre-v4 filenames remain untouched to preserve `.meta` GUID stability. Never manually create, edit, or delete `.meta` files outside Unity.
- **Audio Technical Targets:** `44.1 kHz`, SFX peak `<= -3.0 dBFS`, Music `-16.0 LUFS`, Ambience `-22.0 LUFS`, True Peak `<= -1.0 dBTP`, leading silence `<= 25 ms`, `max_event_polyphony <= 4`, `min_retrigger_ms >= 40 ms` ([sound-bible.md](../audio/sound-bible.md)).

---

## 9. Reference Direction

| Reference | Exact Technique to Borrow | What to Explicitly Avoid |
| :--- | :--- | :--- |
| ***Dead Cells*** (Motion Twin) | Normal-mapped pixel architecture lit by warm/cool URP-equivalent 2D lights, crisp `1px` dark silhouettes, ultra-readable Unlit HDR combat trails, luminous prisoner head focal anchor | High-frequency noise on far background walls competing with enemy windups |
| ***Hollow Knight*** (Team Cherry) | Disciplined per-zone color scripting (cold subterranean gloom vs warm sanctuary relief), clean foreground/background value separation (`>= 0.14` luma delta), atmospheric low-alpha floor mist behind actors | Soft airbrushed vector sprites clashing with pixel-grid world tiles |
| ***Blasphemous*** (The Game Kitchen) | Ornate gilded-iron & obsidian gothic UI framing, serif/monospaced typographic gravitas, monumental vertical cathedral stonework | Over-detailed thin-line UI ornament that breaks below `1080p` or fails `4.5:1` contrast |
| ***Castlevania: Symphony of the Night*** (Konami) | Expressive warm candlelit architectural sanctuaries (`VaultA`) contrasting cold stone prisons, dramatic diagonal stained-glass shafts, unmistakable hero cape/trail readability | Unthrottled screen-wide white strobing above `3 Hz` |
