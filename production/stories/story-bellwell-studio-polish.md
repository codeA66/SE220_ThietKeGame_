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
- **Wave 2 (IN PROGRESS — Visuals, Look-Dev, Hero Flame-Head, Stage 1 Cleanup + VRAM Padding & Stage 2 GothicDungeon Overhaul):**
  - `W2-T01` (`hero-vfx-lookdev`): Persistent `PlayerFlameHead` + foot-lift visual alignment, zero-GC `GroundedContactShadow2D`, Unlit HDR combat VFX + gold-hot `CritSpark` + organic sculpted `BuildAscendBeam()` + `GeneratedVfx.PrewarmCommon()`, zero-ReadPixels `VfxRecolor` + `VfxBlueRamp2D.shader`, and WCAG `<= 2.2 Hz` strobe fix (`EnemyAttackStateBase`, `PaletteSwapGlow2D`).
  - `W2-T02` (`stage1-vram-cleanup`): Stage 1 `GroundMist_R5` -> `Background/-8`, `VramTextureOptimizer` non-BossDeath BC7 mult-4 padding CLI (`74` PNGs -> `0` non-BossDeath offenders) + Stage 1 Prison mult-4 Standalone BC7/BC5, `VisualStyleLockAndLightingAuditFixer.RunWave2VisualRemediationFromCli()`, and updated `VramAndShippingBudgetTests`.
  - `W2-T03` (`stage2-gothic-overhaul`): `GothicDungeonImporter` `Sprite-Lit-Default` + Sobel `_n.png` normal maps, 6 new Wave 2 Gothic/VFX materials in `EnvironmentMaterialBuilder`, full Stage 2 `Main_Level.unity` GothicDungeon Ossuary Cathedral overhaul + `Bellwell_GothicDungeon_PostProcessProfile`, and strengthened `MainLevelIntegrityTests`.
  - `W2-T04` (`wave2-qa-tests`): `Wave2LookDevTests.cs` EditMode invariants + live D3D11 GPU PlayMode captures under `production/qa/evidence/wave2-lookdev/`.
  - `W2-T05` (`coordinator` + independent `wave2-verifier` + read-only `code-reviewer` + read-only `visual-critic`): Serial Unity CLI remediation/padding/normals/prefabs/scenes, full EditMode + GPU PlayMode captures, `LP-CODE-REVIEW` + `LF-LOOKDEV-JUICE` + `VC-VISUAL-QA` sign-off, `verify_guardrails.py`, `media check all` (`0 FAIL`), and 4-step dual hash lock.
- **Wave 3 (Planned):** Combat/Economy Rebalance, Audio Polish, Final QA & Windows x64 D3D11 Release Verification.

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
