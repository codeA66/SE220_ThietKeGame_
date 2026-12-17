# Story: Bellwell — Studio Polish Program (Non-BossDeath, SE220 Academic)

- **Status:** In Progress
- **Branch:** `feat/bellwell-studio-polish` (branched from `origin/main` @ `327edc17`; immutable backup at `backup/main-pre-bellwell-327edc17`)
- **Contract:** `.stackpowers/contract.json` (`bellwell-studio-polish`, rev 3)
- **Task Graph:** `.stackpowers/task-graph.json` (`bellwell-studio-polish-wave2-dag`)
- **Authorization:** User explicitly approved Checkpoint #1 (Title: `Bellwell`, Keep `WallTapestry_04.png`, Execute Wave 0 -> Wave 1 -> Wave 2 via `/swarm` using `D:\decompile\DeadCellsDecomp\deadcells\src` as trusted reference, branched from latest `origin/main`).
- **Hard Exclusion:** Boss Death (`Assets/_Project/Features/BossDeath/**`, `DeathArena.unity`, `Assets/_Project/Art/Characters/Bosses/Death/**`, `Assets/_Project/Art/Environment/DeathArena/**`) is strictly excluded.

## Program Waves
- **Wave 0 (MERGED @ `327a25ea` — Prep, Governance, Decomp Blueprint & VRAM Ratchet):**
  - `W0-T01..W0-T04` all `MERGED` and independently verified (`489/489` EditMode, `verify_guardrails.py` 0 errors, `sp gate evaluate` PASS, `media check` 0 FAIL).
- **Wave 1 (MERGED & VERIFIED @ `b169e7b2` — Menus, MainMenu & In-Game GUI Nuclear Rebuild):**
  - `W1-T00..W1-T04` all `MERGED` and independently verified (`495/495` EditMode, `1/1` GPU PlayMode `12` screens @ `9.0/10` avg, `LP-CODE-REVIEW: APPROVE`, `UX-FLOW` + `VC-VISUAL-QA: APPROVE`, `sp gate evaluate PASS`, `AGS Verify PASS FULL`, `media-receipt` `0 FAIL` `ac68e63a`).
- **Wave 2 (COMPLETE — Visuals, Look-Dev, Hero Flame-Head, Stage 1 Cleanup + VRAM Padding & Stage 2 GothicDungeon Overhaul):**
  - `W2-T01` (`hero-vfx-lookdev`, `MERGED` @ `f614f181` + `e301c140`): Persistent `PlayerFlameHead` + foot-lift visual alignment, zero-GC `GroundedContactShadow2D`, Unlit HDR combat VFX + gold-hot `CritSpark` + organic sculpted `BuildAscendBeam()` + `GeneratedVfx.PrewarmCommon()`, zero-ReadPixels `VfxRecolor` + `VfxBlueRamp2D.shader`, and WCAG `<= 2.2 Hz` strobe fix (`EnemyAttackStateBase`, `PaletteSwapGlow2D`).
  - `W2-T02` (`stage1-vram-cleanup`, `MERGED` @ `9373283c`): Stage 1 `GroundMist_R5` -> `Background/-8`, `VramTextureOptimizer` non-BossDeath BC7 mult-4 padding CLI (`74` PNGs -> `0` non-BossDeath offenders) + Stage 1 Prison mult-4 Standalone BC7/BC5, `VisualStyleLockAndLightingAuditFixer.RunWave2VisualRemediationFromCli()`, and updated `VramAndShippingBudgetTests`.
  - `W2-T03` (`stage2-gothic-overhaul`, `MERGED` @ `efd4f818`): `GothicDungeonImporter` `Sprite-Lit-Default` + Sobel `_n.png` normal maps, Wave 2 Gothic/VFX/Moonlight materials in `EnvironmentMaterialBuilder`, full Stage 2 `Main_Level.unity` GothicDungeon Ossuary Cathedral overhaul + `Bellwell_GothicDungeon_PostProcessProfile`, and strengthened `MainLevelIntegrityTests`.
  - `W2-T04` (`wave2-qa-tests`, `MERGED` @ `476a3d71`): `Wave2LookDevTests.cs` EditMode invariants + live D3D11 GPU PlayMode captures under `production/qa/evidence/wave2-lookdev/`.
  - `W2-T05` (`coordinator` + independent `wave2-verifier` + read-only `code-reviewer` + read-only `visual-critic`): Serial Unity CLI remediation/padding/normals/prefabs/scenes (`DENIED_HITS=0`), unfiltered EditMode `504/504 Passed`, live D3D11 GPU PlayMode `4/4 Passed` (`7/7` captures @ `8.9/10` avg, `0` P0/P1), `LP-CODE-REVIEW: APPROVE`, `LF-LOOKDEV-JUICE` + `VC-VISUAL-QA: APPROVE`, `verify_guardrails.py` (`0` errors), full `media check all` (`0 FAIL`), and 4-step dual hash lock.
- **Wave 3 (Planned):** Combat/Economy Rebalance, Audio Polish, Final QA & Windows x64 D3D11 Release Verification.

## Wave 2 Acceptance Criteria
1. Persistent `PlayerFlameHead` attaches to `Player.prefab` (hides unconditionally during `PlayerSpawnState`, roll, choke, death; zero physics/collider edits) with backlit flame crown, HDR wisps, dark-socketed `#FFBE00` eye, and visual foot-lift alignment.
2. Zero-GC `GroundedContactShadow2D` (cached 8-slot raycast buffer, pause-freeze, dead-hide) grounds Player and all 5 regular Enemies on `Ground/+5`.
3. `GeneratedVfx` delivers gold/ember HDR `CritSpark`, Unlit combat sparks, organic tapered `BuildAscendBeam()` (eliminating the Wave 1 white rectangle), and `PrewarmCommon()` startup prewarm; `VfxRecolor` eliminates `RenderTexture`/`ReadPixels` via `DeadCells/VfxBlueRamp2D`.
4. All looping attack telegraphs and outline pulses run strictly `<= 2.5 Hz` smooth sine modulation (WCAG safe).
5. Stage 1 `GroundMist_R5` sorts on `Background/-8`; all `74` non-BossDeath legacy non-mult-4 BC7 PNGs are padded cleanly to `0` non-BossDeath offenders while preserving `276` excluded BossDeath/DeathArena allowlist entries; Stage 1 Prison mult-4 sprites/normals join Standalone BC7/BC5.
6. Stage 2 `Main_Level.unity` delivers a distinct Lit + Normal-Mapped `GothicDungeon` Ossuary Cathedral biome (5 Sobel `_n.png` matched `4096` maxTextureSize, `Bellwell_GothicDungeon_PostProcessProfile`, `Mat_GodRay_Moonlight`, grounded arches, lit golden exit doorway, `0` BossDeath/`WallTapestry_04` touches).
7. Unfiltered EditMode (`504/504`) + live D3D11 GPU PlayMode (`4/4`, `7/7` captures @ `8.9/10` avg, `0` P0/P1) pass independent `LP-CODE-REVIEW`, `LF-LOOKDEV-JUICE`, `VC-VISUAL-QA`, `wave2-verifier` `sp gate evaluate`, `media check all` (`0 FAIL`), and `ags verify` (`FULL`).

## Wave 1 Acceptance Criteria
1. Shared Gothic UI chrome (`VaultA_UiFrame9Slice.png`) and zero double-tint rule (`targetGraphic.color = Color.white`, contrast `>= 3.0:1` UI / `>= 4.5:1` text) enforced across all 5 menus and HUD.
2. `MainMenu` shows Bellwell title over live atmospheric backdrop with Play + Settings (Audio/Captions/Mono) + Quit, `AudioListener`, and `InputSystem_Actions`.
3. Stage 1 & Stage 2 `PauseMenu`, `ResultPanel`, and `DefeatScreen` share cohesive gothic chrome, real run stats, working Settings (`AudioSettingsService`), Main Menu navigation, and `MenuFocusGuard`.
4. `PlayerHUD` runs at `1920×1080` matching `MinimapCanvas`, fixing Gold icon overlap, Stage 2 empty weapon slots, empty flask readability, Rally recover visual, `4:3`-safe `ControlsHintBadge` in both stages, localized lag-free Minimap (`%` + 2-row legend), `ScrollUpgradeMenu` (`1.15^n` cumulative, valid glyphs, `Esc` guard, skippable presentation), and crisp outlined `#FFBE00` `DamagePopup`.
5. Non-VaultA world prompts and `LoreTablet` use VaultA 9-slice framing with `[E]` keycap plate and dynamic KBM/Gamepad prompts.
6. Full EditMode suite (`Wave1UiStudioTests` + all existing 489 tests) passes `0` fail, GPU PlayMode captures (`16:9` + `4:3`) pass read-only `visual-critic` `UX-FLOW` + `VC-VISUAL-QA`, and independent `wave1-verifier` passes `sp gate evaluate` + `ags verify` + `media check` (`0 FAIL`).

## Wave 0 Acceptance Criteria
1. `backup/main-pre-bellwell-327edc17` immutable at `327edc17`; active work on `feat/bellwell-studio-polish`.
2. `design/reference/deadcells-decomp-blueprint.md` provides exact `file:line` citations mapping `D:\decompile\DeadCellsDecomp\deadcells\src\game` to existing `Assets/_Project` scripts/shaders/UI.
3. `THIRD_PARTY_NOTICES.md`, `design/assets/asset-manifest.md`, `design/art/art-bible.md`, `docs/ProjectConfig.yaml` (`[Windows]`), and `.github/workflows/cd-release.yml` (Win64 manual only) are updated and clean.
4. `ProjectSettings/ProjectSettings.asset` reflects `Bellwell` / `SE220 Studio` / `com.se220.bellwell` / `submitAnalytics: 0` while preserving D3D11 + Low stripping.
5. `VramAndShippingBudgetTests.cs` enforces a repo-wide non-mult-4 BC7 regression ratchet with 100% EditMode pass (487+ tests, 0 failures).
6. `Assets/Scenes/SampleScene.unity` removed cleanly via Unity API (`Assets/_Recovery/` untouched, zero manual `.meta` edits).
7. Independent `wave0-verifier` signs fresh HEAD-bound Stackpowers receipt (`sp gate evaluate` PASS) and `python -B .ags/cli.py verify` passes `FULL` (`media check` 0 FAIL).
