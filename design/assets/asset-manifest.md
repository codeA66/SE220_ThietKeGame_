# Asset Manifest & Provenance Ledger — Bellwell

- **Official Title:** **Bellwell** (`SE220_ThietKeGame_`, SE220 Academic Game Design Course Project — non-commercial / educational)
- **Style Lock Authority:** [design/art/style-bible.yaml](../art/style-bible.yaml) (`style_bible_version: 1`)
- **Art Direction Authority:** [design/art/art-bible.md](../art/art-bible.md)
- **Audio Authority:** [design/audio/sound-bible.md](../audio/sound-bible.md)
- **Legal & Compliance:** [THIRD_PARTY_NOTICES.md](../../THIRD_PARTY_NOTICES.md)
- **Verification Date:** `2026-12-17` (all directory paths, file counts, pixel dimensions, PPU, FilterMode, and Standalone compression overrides measured directly from `Assets/_Project/` binaries and `.meta` files; `.meta` sidecars excluded from counts)
- **Hard Scope Exclusion:** Boss Death character & feature assets (`Assets/_Project/Art/Characters/Bosses/Death/**` — `2,936` files; `Assets/_Project/Features/BossDeath/**`) are excluded from Bellwell Waves 1–3 polish scope. Stage 3 arena textures under `Assets/_Project/Art/Environment/DeathArena/` (`929` PNGs) are reconciled in Section 2.5 strictly so total `Assets/_Project/Art/` accounting is exact.

---

## 1. Provenance Categories & Compression Policy

| Provenance Tag | Meaning & Policy |
| :--- | :--- |
| **`Custom/Procedural`** | Project-authored pixel art, normal maps, URP 2D shaders/materials, original VaultA audio stems, or deterministic C# procedural DSP/VFX (`DMCA-safe`). |
| **`Study Reference`** | Extracted *Dead Cells* (© Motion Twin) educational study assets used strictly inside SE220 non-commercial coursework; prohibited from commercial/public release (see [THIRD_PARTY_NOTICES.md](../../THIRD_PARTY_NOTICES.md)). |
| **`AI/Generated`** | External/AI-assisted painted sprite sheets (`GothicDungeon` Stage 2 architectural/terrain atlases) — Wave 2 overhaul target for lighting, PPU alignment, and mult-4 BC7 cleanup. |
| **`OFL Font`** | Open-source typography licensed under **SIL Open Font License 1.1** (`Assets/_Project/Art/Fonts/`). |
| **`Easter Egg Tribute (KEEP AS-IS)`** | User-locked singular centerpiece (`WallTapestry_04.png`); preserved byte-for-byte and exempted from the 24 PPU Point grid rule. |

### Windows x64 (`StandaloneWindows64`, Direct3D 11) Texture Compression Rules
1. **Strict Linear Uncompressed RGBA32 (`overridden = 0`, `textureCompression = 0`):** Palette-indexed `Characters/Player/Sprites/**`, `Characters/Player/Palettes/**`, `Weapons/Bows/PlayerFrames/**`, and `Environment/Prison/Parallax/**` MUST remain strictly Uncompressed RGBA32 so 256-entry palette index channels never suffer lossy block artifacts (`VramTextureOptimizer.StrictUncompressedExclusions`).
2. **24 PPU Modular Prison & Sanctuary Props:** Small crisp `24 PPU` `FilterMode.Point` tiles/props and normal maps stay `Uncompressed` (`Default`), except oversized `VaultA_CathedralBackdrop.png` (`672×480` BC7) and `VaultA_CathedralBackdrop_n.png` (`672×480` Standalone `CompressedHQ`).
3. **Standalone BC7 HQ (`textureFormat: 25`, `compressionQuality: 100`):** Enemies, GothicDungeon sheets, VFX sequences, and oversized painted backdrops (`WallTapestry_04.png`, `VaultA_CathedralBackdrop.png`). All **new** Standalone BC7 textures MUST have `width % 4 == 0 && height % 4 == 0` (enforced by Wave 0 `VramAndShippingBudgetTests.cs` ratchet; legacy non-mult-4 offenders documented below for Wave 2 cleanup).

---

## 2. Measured Art & Shader Inventory (`Assets/_Project/Art/` — Non-BossDeath: `4,668` files)

### 2.1 Characters, Enemies, Weapons, Items & Projectiles (`2,463` files)

| Directory / Asset Family | Measured Files | Provenance | `style-bible.yaml` Scale Tier | Importer Rule (PPU / Filter / Standalone Compression) | Notes |
| :--- | :---: | :--- | :--- | :--- | :--- |
| `Assets/_Project/Art/Characters/Player/Sprites/` | `391` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / `Uncompressed RGBA32` (`sRGB=false`) | Tight-cropped loose index-palette hero frames (`VramTextureOptimizer` Round 2) |
| `Assets/_Project/Art/Characters/Player/Palettes/` | `2` `.png` | `Custom/Procedural` | `actors_and_combat_vfx` | `100 PPU` / `Point` / `Uncompressed RGBA32` | `Player_Palette_French.png`, `Player_Palette_HollowKnight.png` 256-entry LUT strips |
| `Assets/_Project/Art/Characters/Player/` (materials) | `2` `.mat` | `Custom/Procedural` | `actors_and_combat_vfx` | Material assets | `Player_PaletteSwap.mat` (`_SelfLitWeight=0.52`), `Player_SpawnHeadGlow.mat` (`_PulseSpeed=2.2 Hz`) |
| `Assets/_Project/Art/Characters/Enemies/Rat/` | `241` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` (`0` non-mult-4) | Tight-cropped enemy animation frames |
| `Assets/_Project/Art/Characters/Enemies/deadArcher/` | `272` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` (`0` non-mult-4) | Tight-cropped enemy animation frames |
| `Assets/_Project/Art/Characters/Enemies/grenadier/` | `216` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` (`0` non-mult-4) | Tight-cropped enemy animation frames |
| `Assets/_Project/Art/Characters/Enemies/zombie/` | `236` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` (`0` non-mult-4) | Tight-cropped enemy animation frames |
| `Assets/_Project/Art/Characters/Enemies/zombieShield/` | `279` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` (`0` non-mult-4) | Tight-cropped enemy animation frames |
| `Assets/_Project/Art/Weapons/` | `1` `.png` | `Study Reference` | `prison_masonry_and_props` | `24 PPU` / `Point` / `Uncompressed` | `StartSword.png` |
| `Assets/_Project/Art/Weapons/Bows/` (manifest) | `1` `.json` | `Custom/Procedural` | N/A | Metadata | `source_manifest.json` |
| `Assets/_Project/Art/Weapons/Bows/Icons/` | `16` `.png` | `Study Reference` | `prison_masonry_and_props` | `24 PPU` / `Point` / `Uncompressed` | Bow inventory/pickup icons |
| `Assets/_Project/Art/Weapons/Bows/PlayerFrames/` | `800` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / `Uncompressed RGBA32` (`sRGB=false`) | Tight-cropped palette-indexed bow attack frames |
| `Assets/_Project/Art/Items/` | `2` `.png` | `Study Reference` | `prison_masonry_and_props` | `24 PPU` / `Point` / `Uncompressed` | `Gold.png`, `ScrollOfPower.png` |
| `Assets/_Project/Art/Projectiles/` | `4` `.png` | `Study Reference` / `Custom/Procedural` | `actors_and_combat_vfx` | `32 PPU` / `Point` / `Uncompressed` | `Arrow.png`, `Arrow_StartBow.png`, `Grenade.png`, `GrenadeGlow.png` |

### 2.2 Stage 1 Environment — Prison & Hidden VaultA Sanctuary (`527` files)

| Directory / Asset Family | Measured Files | Provenance | `style-bible.yaml` Scale Tier | Importer Rule (PPU / Filter / Standalone Compression) | Notes |
| :--- | :---: | :--- | :--- | :--- | :--- |
| `Assets/_Project/Art/Environment/Prison/Sprites/` (Prison core) | `387` `.png` | `Study Reference` | `prison_masonry_and_props` | `24 PPU` / `Point` / `Uncompressed` | Stage 1 (`NhaGiamGiengChuong`) modular masonry, alcoves, chains, torches, banners, decals |
| `Assets/_Project/Art/Environment/Prison/Sprites/VaultA_*.png` | `15` `.png` | `Custom/Procedural` | `vaulta_sanctuary_tier` | `24 PPU` / `Point` / `Uncompressed` (`VaultA_CathedralBackdrop.png` `672×480` uses Standalone `BC7 HQ`) | 14 sanctuary props + `VaultA_UiFrame9Slice.png` (`48×48`, `14px` 9-slice border — shared Gothic UI kit for Wave 1) |
| **`Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png`** | **`1` `.png`** | **`Easter Egg Tribute (KEEP AS-IS)`** | **`vaulta_sanctuary_tier` (explicit exception)** | **`135 PPU` / `Bilinear` / Standalone `BC7 HQ` (`1084×1456`, `2,988,802 B`, `maxTextureSize=2048`)** | **INTENTIONAL EASTER EGG — READ-ONLY.** Preserved unmodified inside `VaultA_CathedralBackdrop` recessed arch niche at `(190.0, 37.6)`; never replace or downsample |
| `Assets/_Project/Art/Environment/Prison/Normals/` | `62` `.png` (`50` Prison + `12` `VaultA_*_n`) | `Study Reference` (`50`) / `Custom/Procedural` (`12`) | `prison_masonry_and_props` / `vaulta_sanctuary_tier` | `NormalMap` (`100 PPU`) / `Point` / `Uncompressed` (`VaultA_CathedralBackdrop_n.png` `672×480` uses Standalone `CompressedHQ`) | Bound as `_NormalMap` secondary textures for URP 2D normal-mapped lighting |
| `Assets/_Project/Art/Environment/Prison/Parallax/` | `1` `.png` | `Custom/Procedural` | `prison_masonry_and_props` | `24 PPU` / `Point` / `Uncompressed` | `T_Prison_ParallaxFar_Grayscale.png` (driven by `ParallaxGradientMap2D`) |
| `Assets/_Project/Art/Environment/Prison/Tiles/` | `59` `.asset` | `Custom/Procedural` | `prison_masonry_and_props` | Unity Tile assets | Stage 1 tilemap palette tiles |
| `Assets/_Project/Art/Environment/Prison/Palettes/` + manifest | `1` `.prefab`, `1` `.json` | `Custom/Procedural` | `prison_masonry_and_props` | Tile Palette prefab + `source_manifest.json` | Stage 1 Tilemap palette & manifest |

### 2.3 Stage 2 Environment — GothicDungeon & Placeholder (`622` files)

| Directory / Asset Family | Measured Files | Provenance | `style-bible.yaml` Scale Tier | Importer Rule (PPU / Filter / Standalone Compression) | Notes |
| :--- | :---: | :--- | :--- | :--- | :--- |
| `Assets/_Project/Art/Environment/GothicDungeon/Textures/` | `5` `.png` | **`AI/Generated`** | `gothic_dungeon_4x_atlas` (and `32 PPU` sibling sheets) | `32 PPU` (`4` sheets: `Architecture` `1448×1086`, `DebrisAndEffects` `1448×1086`, `DungeonProps` `1448×1088`, `ElementalEffects` `1448×1086`); `128 PPU` (`TerrainAndRuins_4x` `5792×4344`, clamped `max=4096`); `Point` / Standalone `BC7 HQ` | **Wave 2 Overhaul Target:** `3` sheets have non-mult-4 height (`1086 % 4 = 2`); pad/clean in Wave 2 alongside Stage 2 lighting/parallax pass |
| `Assets/_Project/Art/Environment/GothicDungeon/Tiles/` | `612` `.asset` | `Custom/Procedural` (sliced from sheets) | `gothic_dungeon_4x_atlas` | Unity Tile assets | Sliced via `GothicDungeonImporter.cs` |
| `Assets/_Project/Art/Environment/GothicDungeon/Palettes/` | `4` `.prefab` | `Custom/Procedural` | `gothic_dungeon_4x_atlas` | Tile Palette prefabs | `Architecture`, `Nature`, `Props`, `Terrain` |
| `Assets/_Project/Art/Environment/Placeholder/` | `1` `.png` | `Custom/Procedural` | `actors_and_combat_vfx` | `32 PPU` / `Point` / `Uncompressed` | `Ground_White.png` (`Sandbox_Player` / fallback ground) |

### 2.4 Combat & Movement VFX, Fonts, Shaders & Environment Materials (`127` files)

| Directory / Asset Family | Measured Files | Provenance | `style-bible.yaml` Scale Tier | Importer Rule (PPU / Filter / Standalone Compression) | Notes |
| :--- | :---: | :--- | :--- | :--- | :--- |
| `Assets/_Project/Art/VFX/Explosion/` | `18` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` | `18` legacy non-mult-4 BC7 frames (Wave 2 pad/cleanup) |
| `Assets/_Project/Art/VFX/Movement/` | `12` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` | `6` legacy non-mult-4 BC7 frames (Wave 2 pad/cleanup) |
| `Assets/_Project/Art/VFX/ReferenceFeedback/` | `43` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` | `39` legacy non-mult-4 BC7 frames (Wave 2 pad/cleanup) |
| `Assets/_Project/Art/VFX/Spawn/` | `2` `.png`, `1` `.mat` | `Study Reference` (`2` PNG) / `Custom/Procedural` (`1` MAT) | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` (`2` non-mult-4) | `fxSlimeGround0.png`, `fxSlimeGround1.png`, `Mat_SpawnSpark.mat` |
| `Assets/_Project/Art/VFX/Weapon/` | `13` `.png` | `Study Reference` | `actors_and_combat_vfx` | `32 PPU` / `Point` / Standalone `BC7 HQ` | `6` legacy non-mult-4 BC7 frames (Wave 2 pad/cleanup) |
| `Assets/_Project/Art/Fonts/` | `3` `.ttf` | **`OFL Font`** | `typography` (`style-bible.yaml`) | Unity TrueType Font (`HudFontCatalog.asset`) | `crimson_pro_bold.ttf` (v1.003), `crimson_pro_regular.ttf` (v1.003), `jetbrains_mono_regular.ttf` (v2.211) — **SIL OFL 1.1** |
| `Assets/_Project/Art/Shaders/` | `15` `.shader` | `Custom/Procedural` | URP 2D HLSL | SRP Batcher compatible | `11` shared/Stage 1–2 shaders + `4` BossDeath-specific shaders (`BossDeathFxAlpha2D`, `BossMetamorphosisDissolve2D`, `StormLightningArc2D`, plus GlowKey mode in `MobFleshSwapLit2D`); note `Assets/_Project/Features/HUD/Shaders/ScrollFocusBlur.shader` adds `1` HUD shader (`16` project shaders total) |
| `Assets/_Project/Art/Materials/Environment/` | `20` `.mat` | `Custom/Procedural` | URP 2D Materials | Material assets | `Mat_Banner_Sway`, `Mat_Emissive_*` (`Exit`, `Flame`, `Mushroom`, `MushroomHalo`, `Scroll`), `Mat_GodRay_Additive`, `Mat_GroundMist_Prison`, `Mat_ParallaxFar/Mid_Prison`, `Mat_RoomBanner_Sway`, `Mat_Vine_Sway`, and `8` `Mat_VaultA_*` sanctuary materials |

### 2.5 Reconciliation Entry — Stage 3 Boss Arena (`929` files, Out of Waves 1–3 Polish Scope)

| Directory / Asset Family | Measured Files | Provenance | Importer Rule | Status |
| :--- | :---: | :--- | :--- | :--- |
| `Assets/_Project/Art/Environment/DeathArena/` (`skeleton.png`, `Background/`, `FxGhost/`, `Tiles/`) | `929` `.png` (`1 + 26 + 640 + 262`) | `Study Reference` | `24/32 PPU` diffuse Standalone `BC7 HQ`; paired normals Standalone `CompressedHQ` (`3` legacy non-mult-4 in `Tiles/`) | Frozen under Boss Death hard exclusion (reconciles `2,463 + 527 + 622 + 127 + 929 = 4,668` total non-`Characters/Bosses/Death` art files) |

---

## 3. Measured Non-BossDeath Audio Inventory (`Assets/_Project/Audio/` + Stage 1 Feature Audio)

All audio files conform to [design/art/style-bible.yaml](../art/style-bible.yaml) (`44.1 kHz`, SFX peak `<= -3.0 dBFS`, Music `-16.0 LUFS`, Ambience `-22.0 LUFS`, True Peak `<= -1.0 dBTP`, leading silence `<= 25 ms`) and verified `0 FAIL` under `ags media check audio` (see [design/audio/sound-bible.md](../audio/sound-bible.md) Section 6).

| Path / Asset Family | Measured Files | Provenance | Mix Bus | Windows Standalone `AudioImporter` Rule |
| :--- | :---: | :--- | :--- | :--- |
| `Assets/_Project/Audio/Resources/MasterAudioMixer.mixer` | `1` `.mixer` | `Custom/Procedural` | 6-Bus (`Master` + 5 sub-buses: `Music`, `SFX_Gameplay`, `SFX_UI`, `VO`, `Ambience`) | Native Unity `AudioMixer` |
| `Assets/_Project/Audio/ReferenceFeedback/` (`gold_1`, `hit_blood`, `hit_blood_stack`, `pick_power`, `pick_scroll_breakglass`, `pick_weapon`) | `6` `.wav` | `Study Reference` | `SFX_Gameplay` / `SFX_UI` | `DecompressOnLoad` (`preloadAudioData = true`), `44.1 kHz` PCM16, peaks `-12.77` to `-3.19 dBFS` |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/music_vaulta_sanctuary_*.ogg` (`intro`, `loop`) | `2` `.ogg` | `Custom/Procedural` (original composition; CC-BY-3.0 / MIT-CC0 soundfonts) | `Music` | `Streaming` (Vorbis `0.7`), `44.1 kHz`, `-16.0 LUFS` / `-1.2 dBTP` |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/amb_vaulta_*.ogg` (`cathedral_loop`, `candle_crackle_loop`) & `RoomAmbient_VaultA.wav` | `2` `.ogg`, `1` `.wav` | `Custom/Procedural` | `Ambience` | `Streaming` (`cathedral_loop`, `RoomAmbient_VaultA`) / `CompressedInMemory` (`candle_crackle_loop` 3D mono), `44.1 kHz` |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/sfx_vaulta_*.wav` (`secret_reveal_01`, `passage_enter_01`, `passage_exit_01`, `inscription_open_01`, `inscription_close_01`) | `5` `.wav` | `Custom/Procedural` | `SFX_Gameplay` / `SFX_UI` | `DecompressOnLoad` PCM16, `44.1 kHz`, peaks `-6.2` to `-3.2 dBFS` |
| `Assets/_Project/Core/Scripts/Audio/ProceduralSfxLibrary.cs` | `26` `SfxId` (`0..25`) + `1` drone (runtime DSP) | `Custom/Procedural` | `SFX_Gameplay` / `SFX_UI` / `Ambience` | Runtime mono `22050 Hz` PCM prewarmed via `PrewarmAll()` |

---

## 4. Documented Easter Egg Exception Record (`WallTapestry_04.png`)

- **Asset Path:** `Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png`
- **Status:** **USER-LOCKED KEEP AS-IS (READ-ONLY)** — explicitly authorized by project owner at Bellwell Checkpoint #1.
- **Measured Specs:** `1084 × 1456 px` (`2,988,802 B`), `135 PPU`, `FilterMode.Bilinear`, Standalone `BC7 HQ` (`maxTextureSize = 2048`), mult-4 aligned (`1084 % 4 == 0`, `1456 % 4 == 0`), rendered at `(190.0, 37.6)` inside `VaultA_CathedralBackdrop.png`'s recessed Gothic stone arch niche (`BG / -12`).
- **Audit Governance:** Exempted from the `24 PPU / FilterMode.Point` masonry rule. Any future asset audit, batch sprite resizer, or Wave 1–3 polish pass MUST treat `WallTapestry_04.png` and its `.meta` as immutable.
