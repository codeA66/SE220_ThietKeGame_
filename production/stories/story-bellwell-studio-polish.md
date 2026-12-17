# Story: Bellwell — Studio Polish Program (Non-BossDeath, SE220 Academic)

- **Status:** In Progress
- **Branch:** `feat/bellwell-studio-polish` (branched from `origin/main` @ `327edc17`; immutable backup at `backup/main-pre-bellwell-327edc17`)
- **Contract:** `.stackpowers/contract.json` (`bellwell-studio-polish`, rev 4)
- **Task Graph:** `.stackpowers/task-graph.json` (`bellwell-studio-polish-wave3-dag`)
- **Authorization:** User explicitly approved Checkpoint #1 (Title: `Bellwell`, Keep `WallTapestry_04.png`, Execute Waves 0–3 via `/swarm` using `D:\decompile\DeadCellsDecomp\deadcells\src` as trusted reference, with Codex PO gate on `gpt-6.3-astra max`).
- **Hard Exclusion:** Boss Death (`Assets/_Project/Features/BossDeath/**`, `DeathArena.unity`, `Assets/_Project/Art/Characters/Bosses/Death/**`, `Assets/_Project/Art/Environment/DeathArena/**`) is strictly excluded.

## Program Waves
- **Wave 0 (MERGED @ `327a25ea` — Prep, Governance, Decomp Blueprint & VRAM Ratchet):**
  - `W0-T01..W0-T04` all `MERGED` and independently verified (`489/489` EditMode, `verify_guardrails.py` 0 errors, `sp gate evaluate` PASS, `media check` 0 FAIL).
- **Wave 1 (MERGED & VERIFIED @ `b169e7b2` — Menus, MainMenu & In-Game GUI Nuclear Rebuild):**
  - `W1-T00..W1-T04` all `MERGED` and independently verified (`495/495` EditMode, `1/1` GPU PlayMode `12` screens @ `9.0/10` avg, `LP-CODE-REVIEW: APPROVE`, `UX-FLOW` + `VC-VISUAL-QA: APPROVE`, `sp gate evaluate PASS`, `AGS Verify PASS FULL`, `media-receipt` `0 FAIL` `ac68e63a`).
- **Wave 2 (MERGED & VERIFIED @ `d6d16226` — Visuals, Look-Dev, Hero Flame-Head, Stage 1 Cleanup + VRAM Padding & Stage 2 GothicDungeon Overhaul):**
  - `W2-T01..W2-T05` all `MERGED` and independently verified (`504/504` EditMode, `4/4` GPU PlayMode `7/7` captures @ `8.9/10` avg, `LP-CODE-REVIEW: APPROVE`, `LF-LOOKDEV-JUICE` + `VC-VISUAL-QA: APPROVE`, `sp gate evaluate PASS`, `media check all` `0 FAIL`, `AGS Verify PASS FULL`).
- **Wave 3 (IN PROGRESS — Combat/Economy Rebalance, Rally/PlayerDamage Producers, Audio Polish, Final QA & Windows x64 `Bellwell.exe` Release):**
  - Pre-wave AGS Simulations (`combat-ttk`, `economy`, `odds`, `graph-solver`): **4/4 PASS** (`design/balance/sim-*-bellwell.json`).
  - `W3-T01` (`combat-feel-balance`): Dead Cells Rally pool + `PlayerHealthHud`/`RenderRally` + `DamagePopup.SpawnPlayerDamage` bridge, `1.6x` Crit + Perfect Dodge counter payoff, Impact/Shortstring rebalance, Charge-interrupt partial CD + heavy-mob diminishing stun + Grenadier wall-LoS fix, Player `FootstepStone`, Wave 2 P2 parity.
  - `W3-T02` (`level-econ-prewarm`): Interconnected 6-gate `TeleportGate` network, `Wallet.TrySpendGems` + cyan Gem HUD + Stage 1/2 `SanctuaryShrine` sinks, `MenuPauseState` scene-load reset, `Sprite-Lit-Default` prewarm, `GothicDungeonImporter.Verify()` `4096` parity.
  - `W3-T03` (`audio-polish`): 14 mastered 4-segment studio-named Wave 3 audio assets (10 enemy/crit/rally SFX WAVs + 4 MainMenu/Stage1/Stage2 gothic BGM/ambience OGGs), `EnemyAudioFeedback`, `BiomeAudioDirector` (strict `DeathArena` no-op), `AudioMixerAndMasteringBuilder` streaming policy, updated `design/audio/sound-bible.md`.
  - `W3-T04` (`wave3-qa-tests`): `Wave3CombatEconomyAudioTests` (EditMode) + `Wave3MainMenuAndStage2PlayTests` (PlayMode).
  - `W3-T05` (`coordinator` + `wave3-verifier` + Studio Panel + Codex PO `gpt-6.3-astra max`): Serial Unity root integration, full EditMode/PlayMode suites, Windows x64 D3D11 `Build/Windows/Bellwell.exe` build, dual review + Codex PO gate, 4-step dual hash lock, and Checkpoint #2 Playtest & Game Feel Tuning Card.

## Wave 3 Acceptance Criteria
1. Dead Cells Rally pool (`unrallyableDamage=0.20`, `rallyPerHit=0.12`, `rallyPerHitCap=0.20`, decay `0.08/0.30s` pause-safe) runs live on Player `Health`, renders via `PlayerHealthHud` -> `HealthBarView.RenderRally`, and heals on Player melee/bow hits; `PlayerFeedback` pops red `DamagePopup.SpawnPlayerDamage` via `CombatFeedbackBus`.
2. `1.6x` Crit multiplier on `2.5s` Perfect Dodge counter guaranteed-crit payoff (Sword & Bow, plus roll CD reset) while preserving E05-locked unbuffed StartSword Hit 3 (`45` dmg, `Round9CombatPhysicsTests.T06`) and E05-locked Impact Sword (`0.80x`) / Shortstring Bow (`0.72x`) variants (`LevelRunTests:758-783`), plus Enemy Charge-interrupt partial cooldown (`35%`, min `0.35s`) + heavy-mob diminishing stun (Crit/explicit Stun poise bypass) + Grenadier solid-wall LoS fix all verified with 0 regressions to locked weapon/enemy assertions.
3. All 4 Wave 2 deferred P2 polish items (`PlayerFlameHead._eyeColor`/alpha `0.68f`, `GroundedContactShadow2D.Configure` `0.68f`, `VfxRecolor` CPU curve parity, `GothicDungeonImporter.Verify` `4096` cap) resolved cleanly.
4. Interconnected 6-gate `TeleportGate` network, `Wallet.TrySpendGems` + cyan Gem HUD + Stage 1/2 `SanctuaryShrine` Gold/Gem sinks, `MenuPauseState` `LoadSceneMode.Single` reset, and `Sprite-Lit-Default` `PrewarmShaders.shadervariants` prewarm all wired and tested.
5. `PlayerRunState` cadenced `FootstepStone` + 14 mastered 4-segment Wave 3 audio assets (`44100 Hz`, `<= -3.0 dBFS` SFX, `-16 LUFS` BGM, `-22 LUFS` Ambience, `<= -1.0 dBTP`, `0 FAIL` in `media check all`) wired via `EnemyAudioFeedback` + `BiomeAudioDirector` (`SfxId` stays exact `26`; `DeathArena` untouched) and documented in `design/audio/sound-bible.md`.
6. Unfiltered EditMode (`504 + Wave3`) + PlayMode (`Wave3MainMenuAndStage2PlayTests` + Stage 1/2 regression) pass `0` fail; `Build/Windows/Bellwell.exe` builds cleanly with `0` errors; independent `code-reviewer`, `qa-lead`, Codex PO (`gpt-6.3-astra max`), `wave3-verifier` (`sp gate evaluate PASS`), `media check all` (`0 FAIL`), and `ags verify` (`FULL`) all PASS; Checkpoint #2 Playtest & Game Feel Tuning Card delivered.
