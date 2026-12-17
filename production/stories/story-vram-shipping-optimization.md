# Story: VRAM & Commercial Shipping Optimization

- **Story ID:** `story-vram-shipping-optimization`
- **Status:** Complete
- **Branch:** `perf/vram-and-shipping-optimization` (from `main` @ `763ecdc5`)
- **Backup Branch:** `backup/main-pre-vram-763ecdc5`
- **Stackpowers Contract:** `.stackpowers/contract.json` (`vram-and-shipping-optimization`, rev 1)
- **User Checkpoint #2 Sign-off:** Accepted via Option 2 (`2026-12-17`) + user-authorized integration of approved Boss Death Phase 1 prone corpse Option B v2 directly into PR #51 with rebuilt `DeadCells.exe`.

## Goal & Measured Result
Reduced StandaloneWindows64 build texture footprint from **`854.0 MB`** (`97.2%` of `971.1 MB` build) to **`160.8 MB`** (**`-81.2%` / `-693.2 MB`**) and complete build size from **`971.1 MB`** to **`257.3 MB`** (**`-73.5%` / `-713.8 MB`**), switching Windows Standalone primary Graphics API to explicit **`Direct3D 11`** + **`ManagedStrippingLevel.Low`** with zero 1× visual degradation on characters, bosses, enemies, VFX, normals, palettes, or observed UI — plus integrated the approved Boss Death Phase 1 prone corpse Option B v2 (`248×60`, 6 frames + 6 DirectX `-Y` normal maps) with zero VRAM regression.

## Scope Delivered
1. Lossless tight-crop + mathematical pivot preservation (`Adele/`, `FxAdele/`, `DeathArena/FxGhost/`, `Enemies/` character frames, plus `Player/Sprites` + `Weapons/Bows/PlayerFrames` in Round 2; `5,447` PNGs verified bit-for-bit with `0` lost opaque pixels) via [tight_crop_sprites.py](../../tools/vram/tight_crop_sprites.py), [tight_crop_r2.py](../../tools/vram/tight_crop_r2.py), and Unity [VramTextureOptimizer.cs](../../Assets/_Project/Tools/Editor/VramTextureOptimizer.cs) `AssetImporter` pass.
2. Loose tight-cropped Linear (`sRGBTexture = false`) Uncompressed RGBA32 sprites for palette-indexed `Player/Sprites` + `Weapons/Bows/PlayerFrames` (replacing Round 1 `Atlas_Player_IndexSprites.spriteatlasv2` so Unity strips ~900 unused frames: `28.81 MB -> 2.86 MB`, `0` palette corruption).
3. Standalone BC7/BC5 High Quality (`compressionQuality = 100`) + WebGL `CompressedHQ` platform overrides on `Atlas_BossDeath_Phase2.spriteatlasv2` (`64.2 -> 16.2 MB`), Boss Death P1/P2, `DeathArena`, `Enemies`, `GothicDungeon`, `Art/VFX`, and oversized `Prison` sprites (preserving Default `Uncompressed` assertions and all Linear/LUT/palette textures).
4. Explicit Windows `Direct3D 11` primary Graphics API + `ManagedStrippingLevel.Low` in `ProjectSettings/ProjectSettings.asset`.
5. Boss Death Phase 1 prone corpse Option B v2 integration (`spr_bossdeath_p1_corpse_prone_00..05.png` + `spr_bossdeath_p1_corpse_prone_00_normal..05_normal.png`, `248×60` mult-4 @ `32 PPU`, exact 8-color `Adele` palette, `0px` outline, DirectX `-Y` normal maps): upgraded [BossDeathAssetImporter.cs](../../Assets/_Project/Features/BossDeath/Editor/BossDeathAssetImporter.cs) to configure `*_normal.png` (`NormalMap`, `Point`, Standalone/WebGL HQ) and bind `_NormalMap` secondary textures on diffuse frames, lifted `VitalityRemnantOrb` spawn (`corpseX + 1.20f`, `floorY + 1.38f`) in [BossEncounterController.cs](../../Assets/_Project/Features/BossDeath/Scripts/Encounter/BossEncounterController.cs) & [BossDeathSceneBuilder.cs](../../Assets/_Project/Features/BossDeath/Editor/BossDeathSceneBuilder.cs) to clear skull/ribcage tangents while keeping walk-through floor pickup intact, and refreshed `production/qa/evidence/story-boss-death-phase2/` live D3D11 captures (`visual-critic` `AD-VISUAL: APPROVE` & `VC-VISUAL-QA: APPROVE`, `9.5/10`).
6. [VramAndShippingBudgetTests.cs](../../Assets/_Project/Core/Tests/EditMode/VramAndShippingBudgetTests.cs) (`6` EditMode tests including `Phase1ProneCorpseSprites_HaveMatchedNormals_SecondaryBinding_AndStandaloneBc7Hq`) + full unfiltered EditMode (`487/487 PASS`) & GPU PlayMode (`0` failures) + playable Windows `.exe` rebuilt at `Builds/VramOptimized_Playtest/DeadCells.exe` (`257.3 MB`, `Textures: 160.8 MB`, `0` build warnings).

## Deferred Follow-ups (Accepted under Option 2)
- `VramTextureOptimizer.cs:302` raised `DeathArena/FxGhost` (`512 -> 2048`, `+15.53 MB` VRAM, crisper sky wisps) and clamped unused `T_GothicDungeon_TerrainAndRuins_4x.png` (`8192 -> 4096`); `BossDeathAssetImporter.ConfigureDiffuseSpriteImporter` still resets `SpriteAlignment.Center` if `ImportAll()` is re-run; `sky.png`/`parallax_fogBG.png` + 15 small 9-slice UI sprites can be excluded from BC7/padding; `[Preserve]` recommended on `HudFontCatalog.DisplayFont` before raising stripping or moving to IL2CPP; WebGL DXT5 vs `#FF00FF` GlowKey needs audit before a WebGL release.

## Acceptance Criteria
- [x] Build Report `Textures <= 180.0 MB` (`160.8 MB`, down from `854.0 MB`) and `Complete build size <= 320.0 MB` (`257.2 MB`, down from `971.1 MB`).
- [x] Windows Standalone Graphics API explicitly set to `Direct3D11` (`ManagedStrippingLevel.Low`).
- [x] All EditMode (`486/486`) and runnable GPU PlayMode (`26/26`) tests pass with `0` failures and `0` runtime exceptions.
- [x] Independent `visual-critic` verified 1× visual fidelity across Stage 1, Stage 2, and Boss Death Phase 1 + Phase 2 + Dawn (`0 S1` defects, `0` magenta GlowKey artifacts, `0` normal-map flips, `0` actor pivot drift).
- [x] `verify_guardrails.py` PASS, `ags verify` FULL PASS, `ags media check all` `0 FAIL`, and Stackpowers `gate evaluate` PASS.
- [x] Playable Windows `.exe` delivered at `Builds/VramOptimized_Playtest/DeadCells.exe` and accepted by user at Checkpoint #2.
