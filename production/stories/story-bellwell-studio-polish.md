# Story: Bellwell — Studio Polish Program (Non-BossDeath, SE220 Academic)

- **Status:** In Progress
- **Branch:** `feat/bellwell-studio-polish` (branched from `origin/main` @ `327edc17`; immutable backup at `backup/main-pre-bellwell-327edc17`)
- **Contract:** `.stackpowers/contract.json` (`bellwell-studio-polish`, rev 1)
- **Task Graph:** `.stackpowers/task-graph.json` (`bellwell-studio-polish-wave0-dag`)
- **Authorization:** User explicitly approved Checkpoint #1 (Title: `Bellwell`, Keep `WallTapestry_04.png`, Execute Wave 0 via `/swarm` using `D:\decompile\DeadCellsDecomp\deadcells\src` as trusted reference, branched from latest `origin/main`).
- **Hard Exclusion:** Boss Death (`Assets/_Project/Features/BossDeath/**`, `DeathArena.unity`, `Assets/_Project/Art/Characters/Bosses/Death/**`) is strictly excluded.

## Program Waves
- **Wave 0 (Active — Prep, Governance, Decomp Blueprint & VRAM Ratchet):**
  - `W0-T01` (`decomp-scout`): Trusted Dead Cells Haxe decomp-to-Bellwell blueprint (`design/reference/deadcells-decomp-blueprint.md`) for Waves 1-3.
  - `W0-T02` (`governance-docs`): `THIRD_PARTY_NOTICES.md`, `design/assets/asset-manifest.md`, `design/art/art-bible.md`, Windows-only `docs/ProjectConfig.yaml` & `.github/workflows/cd-release.yml`, stale BossDeath Phase 1 story sync & `production/session-state/active.md`.
  - `W0-T03` (`settings-vram-guard`): `ProjectSettings/ProjectSettings.asset` (`Bellwell`, `SE220 Studio`, `com.se220.bellwell`, `submitAnalytics: 0`, safe Sentis handling, preserve D3D11 + Low stripping) & `VramAndShippingBudgetTests.cs` repo-wide non-mult-4 BC7 regression ratchet.
  - `W0-T04` (`coordinator` + `wave0-verifier`): Root serial merge, Unity CLI `AssetDatabase.DeleteAsset` for `Assets/Scenes/SampleScene.unity`, full EditMode suite, `verify_guardrails.py`, `sp gate evaluate`, and `ags verify`.
- **Wave 1 (Planned):** Menu, MainMenu & In-Game GUI Nuclear Rebuild.
- **Wave 2 (Planned):** Visuals, Look-Dev, Hero Flame-Head, Stage 1 Cleanup & Stage 2 GothicDungeon Overhaul.
- **Wave 3 (Planned):** Combat/Economy Rebalance, Audio Polish, Final QA & Windows x64 D3D11 Release Verification.

## Wave 0 Acceptance Criteria
1. `backup/main-pre-bellwell-327edc17` immutable at `327edc17`; active work on `feat/bellwell-studio-polish`.
2. `design/reference/deadcells-decomp-blueprint.md` provides exact `file:line` citations mapping `D:\decompile\DeadCellsDecomp\deadcells\src\game` to existing `Assets/_Project` scripts/shaders/UI.
3. `THIRD_PARTY_NOTICES.md`, `design/assets/asset-manifest.md`, `design/art/art-bible.md`, `docs/ProjectConfig.yaml` (`[Windows]`), and `.github/workflows/cd-release.yml` (Win64 manual only) are updated and clean.
4. `ProjectSettings/ProjectSettings.asset` reflects `Bellwell` / `SE220 Studio` / `com.se220.bellwell` / `submitAnalytics: 0` while preserving D3D11 + Low stripping.
5. `VramAndShippingBudgetTests.cs` enforces a repo-wide non-mult-4 BC7 regression ratchet with 100% EditMode pass (487+ tests, 0 failures).
6. `Assets/Scenes/SampleScene.unity` removed cleanly via Unity API (`Assets/_Recovery/` untouched, zero manual `.meta` edits).
7. Independent `wave0-verifier` signs fresh HEAD-bound Stackpowers receipt (`sp gate evaluate` PASS) and `python -B .ags/cli.py verify` passes `FULL` (`media check` 0 FAIL).
