# Story: Bellwell — Studio Polish Program (Non-BossDeath, SE220 Academic)

- **Status:** In Progress
- **Branch:** `feat/bellwell-studio-polish` (branched from `origin/main` @ `327edc17`; immutable backup at `backup/main-pre-bellwell-327edc17`)
- **Contract:** `.stackpowers/contract.json` (`bellwell-studio-polish`, rev 2)
- **Task Graph:** `.stackpowers/task-graph.json` (`bellwell-studio-polish-wave1-dag`)
- **Authorization:** User explicitly approved Checkpoint #1 (Title: `Bellwell`, Keep `WallTapestry_04.png`, Execute Wave 0 & Wave 1 via `/swarm` using `D:\decompile\DeadCellsDecomp\deadcells\src` as trusted reference, branched from latest `origin/main`).
- **Hard Exclusion:** Boss Death (`Assets/_Project/Features/BossDeath/**`, `DeathArena.unity`, `Assets/_Project/Art/Characters/Bosses/Death/**`) is strictly excluded.

## Program Waves
- **Wave 0 (MERGED @ `327a25ea` — Prep, Governance, Decomp Blueprint & VRAM Ratchet):**
  - `W0-T01..W0-T04` all `MERGED` and independently verified (`489/489` EditMode, `verify_guardrails.py` 0 errors, `sp gate evaluate` PASS, `media check` 0 FAIL).
- **Wave 1 (VERIFIED — Menus, MainMenu & In-Game GUI Nuclear Rebuild):**
  - `W1-T00` (`ui-chrome-core`, `MERGED` @ `65a10f8d`): Shared `HudFontCatalog.LoadUiFrame9Slice()`, `GothicUiChrome` (zero double-tint + `AudioSettingsService` UI pane), `InputPromptGlyphProvider` (dynamic KBM/Gamepad + `LastUiCancelFrame`), `MenuFocusGuard`, and `RunFlow -> HUD` asmdef.
  - `W1-T01` (`menu-builder`, `MERGED` @ `a5fa95a7`): Bellwell `MainMenu` + `MainMenuSceneBuilder`, unified Stage 1/2 `PauseMenuController` (Controls + Audio/Accessibility tabs), unified `ResultPanel` & `DefeatScreen`.
  - `W1-T02` (`hud-minimap`, `MERGED` @ `fe248258`): `1920×1080` `DarkFantasyHud`, `HealthBarView` (Rally + WCAG-safe low-HP rim), `PlayerFlaskHud` (dynamic width + backlit empty bottles), `PlayerEquipmentHud`/`WeaponSlotView`/`BowAmmoView`, `GoldHud`, lag-free localized `MinimapHud`/`MinimapOverlayView`/`MinimapWorldScanner`, `ScrollUpgradeMenu`/`StatUpgradeOption`/`ScrollPickupPresentation`, and crisp outlined `DamagePopup`/`EnemyDamageNumbers`.
  - `W1-T03` (`world-ux-tests`, `MERGED` @ `12ca2e05`): VaultA 9-slice world prompts & `LoreTablet` banners, `VisualStyleLockAndLightingAuditFixer.RunWave1UiRemediationFromCli()`, `+6` Wave 1 Studio UI EditMode tests in `RunFlowAndHudTests.cs`, and extended `Stage1And2VisualQaTests.cs` (`12` live D3D11 `16:9` + `4:3` GPU captures for all 5 menus + HUD).
  - `W1-T04` (`coordinator` + `wave1-verifier` + read-only `code-reviewer` + read-only `visual-critic`): Serial Unity CLI asset/prefab/scene remediation (`PlayerHUD.prefab`, `HudFontCatalog.asset`, `MainMenu.unity`, `Main_Level.unity`, `NhaGiamGiengChuong.unity`), Pass 2–4 code/visual polish, `495/495` unfiltered EditMode (`0` fail/skip), `12/12` live GPU PlayMode captures (`9.0/10` avg, `LP-CODE-REVIEW: APPROVE`, `UX-FLOW: APPROVE`, `VC-VISUAL-QA`), `verify_guardrails.py` (`0` errors), and 4-step dual hash lock.
- **Wave 2 (Planned):** Visuals, Look-Dev, Hero Flame-Head, Stage 1 Cleanup & Stage 2 GothicDungeon Overhaul.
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
