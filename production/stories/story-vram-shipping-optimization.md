# Story: VRAM & Commercial Shipping Optimization

- **Story ID:** `story-vram-shipping-optimization`
- **Status:** Complete
- **Branch:** `perf/vram-and-shipping-optimization` (from `main` @ `763ecdc5`)
- **Backup Branch:** `backup/main-pre-vram-763ecdc5`
- **Stackpowers Contract:** `.stackpowers/contract.json` (`vram-and-shipping-optimization`, rev 1)
- **User Checkpoint #2 Sign-off:** Accepted via Option 2 (`2026-12-17`) after live playtest + deep read-only visual/code review.

## Goal & Measured Result
Reduced StandaloneWindows64 build texture footprint from **`854.0 MB`** (`97.2%` of `971.1 MB` build) to **`160.8 MB`** (**`-81.2%` / `-693.2 MB`**) and complete build size from **`971.1 MB`** to **`257.2 MB`** (**`-73.5%` / `-713.9 MB`**), switching Windows Standalone primary Graphics API to explicit **`Direct3D 11`** + **`ManagedStrippingLevel.Low`** with zero 1× visual degradation on characters, bosses, enemies, VFX, normals, palettes, or observed UI.

## Scope Delivered
1. Lossless tight-crop + mathematical pivot preservation (`Adele/`, `FxAdele/`, `DeathArena/FxGhost/`, `Enemies/` character frames, plus `Player/Sprites` + `Weapons/Bows/PlayerFrames` in Round 2; `5,447` PNGs verified bit-for-bit with `0` lost opaque pixels) via [tight_crop_sprites.py](../../tools/vram/tight_crop_sprites.py), [tight_crop_r2.py](../../tools/vram/tight_crop_r2.py), and Unity [VramTextureOptimizer.cs](../../Assets/_Project/Tools/Editor/VramTextureOptimizer.cs) `AssetImporter` pass.
2. Loose tight-cropped Linear (`sRGBTexture = false`) Uncompressed RGBA32 sprites for palette-indexed `Player/Sprites` + `Weapons/Bows/PlayerFrames` (replacing Round 1 `Atlas_Player_IndexSprites.spriteatlasv2` so Unity strips ~900 unused frames: `28.81 MB -> 2.86 MB`, `0` palette corruption).
3. Standalone BC7/BC5 High Quality (`compressionQuality = 100`) + WebGL `CompressedHQ` platform overrides on `Atlas_BossDeath_Phase2.spriteatlasv2` (`64.2 -> 16.2 MB`), Boss Death P1/P2, `DeathArena`, `Enemies`, `GothicDungeon`, `Art/VFX`, and oversized `Prison` sprites (preserving Default `Uncompressed` assertions and all Linear/LUT/palette textures).
4. Explicit Windows `Direct3D 11` primary Graphics API + `ManagedStrippingLevel.Low` in `ProjectSettings/ProjectSettings.asset`.
5. [VramAndShippingBudgetTests.cs](../../Assets/_Project/Core/Tests/EditMode/VramAndShippingBudgetTests.cs) (`5` new EditMode tests) + full unfiltered EditMode (`486/486 PASS`) & GPU PlayMode (`26/26 runnable PASS`) + read-only `visual-critic` & `code-reviewer` deep review + playable Windows `.exe` delivered at `Builds/VramOptimized_Playtest/DeadCells.exe`.

## Deferred Follow-ups (Accepted under Option 2)
- `VramTextureOptimizer.cs:302` raised `DeathArena/FxGhost` (`512 -> 2048`, `+15.53 MB` VRAM, crisper sky wisps) and clamped unused `T_GothicDungeon_TerrainAndRuins_4x.png` (`8192 -> 4096`); `BossDeathAssetImporter.ConfigureDiffuseSpriteImporter` still resets `SpriteAlignment.Center` if `ImportAll()` is re-run; `sky.png`/`parallax_fogBG.png` + 15 small 9-slice UI sprites can be excluded from BC7/padding; `[Preserve]` recommended on `HudFontCatalog.DisplayFont` before raising stripping or moving to IL2CPP; WebGL DXT5 vs `#FF00FF` GlowKey needs audit before a WebGL release.

## Acceptance Criteria
- [x] Build Report `Textures <= 180.0 MB` (`160.8 MB`, down from `854.0 MB`) and `Complete build size <= 320.0 MB` (`257.2 MB`, down from `971.1 MB`).
- [x] Windows Standalone Graphics API explicitly set to `Direct3D11` (`ManagedStrippingLevel.Low`).
- [x] All EditMode (`486/486`) and runnable GPU PlayMode (`26/26`) tests pass with `0` failures and `0` runtime exceptions.
- [x] Independent `visual-critic` verified 1× visual fidelity across Stage 1, Stage 2, and Boss Death Phase 1 + Phase 2 + Dawn (`0 S1` defects, `0` magenta GlowKey artifacts, `0` normal-map flips, `0` actor pivot drift).
- [x] `verify_guardrails.py` PASS, `ags verify` FULL PASS, `ags media check all` `0 FAIL`, and Stackpowers `gate evaluate` PASS.
- [x] Playable Windows `.exe` delivered at `Builds/VramOptimized_Playtest/DeadCells.exe` and accepted by user at Checkpoint #2.
