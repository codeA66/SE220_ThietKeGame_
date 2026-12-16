# Story: VRAM & Commercial Shipping Optimization

- **Story ID:** `story-vram-shipping-optimization`
- **Status:** In Progress
- **Branch:** `perf/vram-and-shipping-optimization` (from `main` @ `763ecdc5`)
- **Backup Branch:** `backup/main-pre-vram-763ecdc5`
- **Stackpowers Contract:** `.stackpowers/contract.json` (`vram-and-shipping-optimization`, rev 1)

## Goal & Measured Baseline
Reduce StandaloneWindows64 build texture footprint from **`854.0 MB`** (`97.2%` of `971.1 MB` build) to **`<= 180.0 MB`** and eliminate D3D12 per-resource VRAM bloat/OOM on 4 GB GPUs without visual regression, pivot drift, palette corruption, or manual `.meta` edits.

## Scope
1. Lossless tight-crop + mathematical pivot preservation (`Adele/`, `FxAdele/`, `DeathArena/FxGhost/`, `Enemies/` character frames) via Python cropper + Unity `VramTextureOptimizer.cs` `AssetImporter` pass.
2. Lossless RGBA32 tight-packed `Atlas_Player_IndexSprites.spriteatlasv2` for palette-indexed `Player/Sprites` + `Weapons/Bows/PlayerFrames`.
3. Standalone BC7/BC5 High Quality (`forceMaximumCompressionQuality_BC6H_BC7 = true`) + WebGL compression overrides on `Atlas_BossDeath_Phase2.spriteatlasv2`, Boss Death P1/P2, `DeathArena`, `Enemies`, `GothicDungeon`, `Art/VFX`, and oversized `Prison` sprites (preserving Default `Uncompressed` assertions and all LUT/palette textures).
4. Explicit Windows `Direct3D 11` primary Graphics API + `ManagedStrippingLevel.Low` in `ProjectSettings.asset`.
5. `VramAndShippingBudgetTests.cs` EditMode regression suite + full unfiltered EditMode & GPU PlayMode runs + independent read-only `visual-critic` BEFORE vs AFTER audit + fresh playable Windows `.exe` Build Report verification.

## Acceptance Criteria
- [ ] Build Report `Textures <= 180.0 MB` (baseline `854.0 MB`) and `Complete build size <= 320.0 MB` (baseline `971.1 MB`).
- [ ] Windows Standalone Graphics API explicitly set to `Direct3D11`.
- [ ] All EditMode (`481+`) and runnable GPU PlayMode (`26/26`) tests pass with `0` failures and `0` runtime exceptions.
- [ ] Independent `visual-critic` approves BEFORE vs AFTER GPU screenshots (`0` magenta GlowKey artifacts, `0` normal-map flips, `0` pivot drift).
- [ ] `verify_guardrails.py` PASS, `ags verify` FULL PASS, `ags media check all` `0 FAIL`, and Stackpowers `gate evaluate` PASS.
- [ ] Playable Windows `.exe` delivered at `Builds/VramOptimized_Playtest/DeadCells.exe` for Checkpoint #2 user playtest.
