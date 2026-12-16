# Story 001: Boss Death (Adele) — Encounter Phase 1 (Umbrella Story)

- **Epic**: `boss-death-phase1` *(orchestrated via `.stackpowers/task-graph.json` `T01`–`T12`)*
- **Layer**: `Feature`
- **Type**: `Visual/Feel`
- **Status**: `Complete`
- **Story Approval**: `2026-12-08` *(Checkpoint #1 approved by user to unlock Wave 1 `T01`–`T04`; Checkpoint #2 Playtest accepted & PR closure authorized `2026-12-11`)*
- **Handoff Class**: `Player-facing`
- **Estimate**: `L` *(12 DAG nodes across 7 waves in `.stackpowers/task-graph.json`)*
- **Manifest Version**: `2026-12-11`
- **Last Updated**: `2026-12-11`

---

## Context

- **Goal**: Replicate Dead Cells 0BC Boss Death (Adele) end-to-end as Encounter Phase 1 (boss AI, damage mechanics, 3-room `DeathArena`, `Main_Level` chain-pull exit, extracted `res.pak` assets/SFX, Boss HUD, 3-stage `RunFlow`) with a clean `IBossPhase` handoff so custom Encounter Phase 2 can plug in later without rewriting Phase 1.
- **GDD / Spec**: `docs/superpowers/specs/2026-12-06-boss-death-phase1-design.md` *(reference spec)* + `docs/superpowers/plans/2026-12-06-boss-death-phase1.md` *(12-task execution plan)*
- **Contract & DAG**: `.stackpowers/contract.json` (`id: boss-death-phase1`, rev `5`, `authority.allow_merge: true`) | `.stackpowers/task-graph.json` (`graph_id: boss-death-phase1-dag`, nodes `T01`–`T12`, integration branch `plan/new-boss-death`) | `.stackpowers/feature-map.json`
- **Art / Style Bible**: `design/art/style-bible.yaml` (2D dark fantasy gothic, `hd_hand_painted`, ACES tonemapper, 44.1 kHz PCM WAV audio, `crimson_pro_bold.ttf` Vietnamese OFL serif display typography)
- **Engine | Risk**: `Unity 6000.6.9f1 (URP 2D)` | `HIGH`
- **Engine Notes**: Follow `docs/engine-reference/unity/VERSION.md` — Unity 6 URP 2D; zero `Awaitable.WaitForSecondsAsync` (use `BossUnscaledWait.WaitForUnscaledSecondsAsync` so HitStop `Time.timeScale == 0` and EditMode tests never deadlock); zero manual `.meta` edits outside Unity; all Unity CLI operations (`unity test`, asset import, scene/prefab building) run sequentially on root workspace `d:/thietkegame`.

## Acceptance Criteria

1. **[AC-0 / Regression]**: All 9 EditMode automated test suites (`DeadCells.BossDeath.Tests` + existing suites: `MainLevelIntegrityTests`, `ArcherArrowTests`, `NhaGiamGiengChuong.Tests`, `RunFlowAndHudTests`, `DefeatScreen` defaults) and PlayMode `RunPlayTests` pass with 0 failures, 0 errors, and 0 skips.
2. **[AC-1 / Sword-Only]**: Flat middle arena floor (`24–27u` wide, `14–16u` ceiling) allows defeating Encounter Phase 1 using starter melee sword and single jump across stage 0 roam (center Y in `[floor + 2.5u, floor + 4.5u]`) and stage 1–3 hover (center Y in `[floor + 2.5u, floor + 4.8u]`).
3. **[AC-2 / Bow-Only]**: Upward bow auto-aim (elevation `<= 50 deg`, ceiling `+6.0u`, unobstructed solid-ground line of sight) hits airborne Boss Death without regressing horizontal, downward, or crouched shots.
4. **[AC-3 / Main_Level Exit]**: Chain-pull exit on `Main_Level` intercepts the exit door trigger and dives through the intact East Wing floor in kinematic noclip mode into `DeathArena` while preserving player stats, weapons, and wallet.
5. **[AC-4 / Full 0BC Boss Death & Ultimate]**: Intro shadow fly-by and arena wall lock, 4 escalation stages at `80% / 60% / 30%` HP (`1950 HP` rebalanced Phase 1 pool), 7 combat skills, 6 orbiting soul orbs triggering 4 chains into choke lock (blocking stray hits) and rebalanced fair `55%` MaxHP bypass detonation (`3.5s` dodge window, `1` soul on stage escalation, `18s` cooldown), full defeat sequence leaving Boss Death's scorched corpse visibly resting on `FloorY` (no Stage 3 floor rim under corpse), and victory only at the unlocked `DeathArena` exit door with Boss Death victory copy.
6. **[AC-5 / Interruption Recovery]**: Dying, aborting, skipping (`0.6s` Hold-to-Skip + `0.5s` unscaled exit grace), or reloading mid-choke or mid-dive restores player input, dynamic 2D physics (gravity `3.5`, default collision mask, standing collider), time scale `1.0`, follow camera snap, and Boss/Player HUD visibility with zero leaked sub-entities.
7. **[AC-6 / 3-Stage RunFlow Retry Matrix]**: Stage `1 -> 2 -> 3` retries to stage 1 prison scene, stage `2 -> 3` retries to `Main_Level`, and direct `DeathArena` play skips arrival drop-in and retries to `DeathArena`, clearing static continuation state every time.
8. **[AC-7 / Dual T0 Receipts & Studio Quality]**: Fresh SHA-bound Stackpowers receipt (`sp gate evaluate`) + clean AGS v4 `verify` (`FULL`) and `media check` receipts (0 FAIL on all Boss Death sprites/audio/fonts/shaders; `<= 3 Hz` flash guard; `crimson_pro_bold.ttf`, zero `LegacyRuntime.ttf`).

## Implementation Notes

- **Thin Umbrella Structure**: Per `.agents/rules/stackpowers-ags-interlock.md`, this single story tracks the entire `boss-death-phase1` feature. Per-node ownership, dedicated branches (`boss-death/T01-*` .. `boss-death/T12-*`), and dependency waves live in `.stackpowers/task-graph.json`:
  - **Wave 1 (Parallel C#)**: `T01` (Combat bypass & `Health.LethalInterceptor`), `T02` (`PlayerBow` upward aim), `T03` (3-stage `RunFlow`, `LevelExitTrigger`, `DefeatScreen`, `DarkFantasyHud.SetVisible`), `T04` (`BossDeath.asmdef`, data schema, `IBossPhase`, `BossUnscaledWait`, arena/UI primitives).
  - **Wave 2**: `T05` (Player forced states & recovery, parallel C#), `T06` (Offline asset extraction & Unity importer, serial Unity lock), `T07` (Boss motor/animator/soul tracker/escalation/action select, parallel C#).
  - **Wave 3**: `T08` (Boss sub-entities: Scythe, Sickle, Chain, HomingSoul, 60 Hz SoulOrb).
  - **Wave 4**: `T09` (7 combat skill states & `DeathDefeatState`).
  - **Wave 5**: `T10` (`BossEncounterController` & 3 cinematic sequences).
  - **Wave 6 (Serial Unity lock)**: `T11` (8 prefabs, `DeathArena.unity` builder, `Main_Level` exit wiring, `EditorBuildSettings`).
  - **Wave 7 (Serial Unity lock)**: `T12` (Full 9-suite regression, dual T0 receipts, read-only Studio Panel, PO gate, Playtest Card).
- **In-Scope Paths**: Strictly bounded by `.stackpowers/contract.json` `scope.allowed_paths` (`Assets/_Project/Features/BossDeath/**`, targeted hooks in `Combat`, `Player`, `RunFlow`, `HUD`, `Main_Level.unity`, `DeathArena.unity`, `EditorBuildSettings.asset`, `tools/ExtractDeathAssets.ps1`).
- **Key Constraints**: 1 Dead Cells cell = `0.75u` (`32 PPU` Boss/VFX, `24 PPU` GothicDungeon tiles); 30 Hz boss motor physics + 60 Hz SoulOrb spiral; strict 9-assembly `BossDeath.asmdef` boundary; `Health._invulnerabilityAfterHit == 0f` on `Boss_Death`; `BypassDamageFilter`/`BypassInvulnerability` set `true` at strictly 1 callsite (`SoulUltimate` rebalanced `55%` MaxHP bypass detonation).

## Out of Scope

- Custom Encounter Phase 2 moveset or transformation (only the `IBossPhase` handoff hook is in scope).
- Boss Cells `1BC–5BC`, Boss Rush (`BR_DeathArena`), or Training Room.
- Elemental status ailments (freeze/root/slow/bleed/poison/oil), rally healing, pets, or deployable traps.
- Unlockable drops (`AdeleScythe`/`AdeleScytheGhost`), `AlucardNpc`/lore, Steam achievements, or Dracula skin easter egg.
- External skeletal/tween/DI middleware; altering regular enemy AI or `Main_Level` East Wing tilemap/collider geometry.
- Pre-existing legacy repo debt tracked in `.stackpowers/deferred-work.md`.

## QA Test Cases

- **[TC-1]** (`Unit / EditMode`): `unity test d:/thietkegame --mode EditMode` — all 9 suites green (`HealthLethalAndBypassTests`, `PlayerBowUpwardAimTests`, `RunFlowAndHudTests`, `DeadCells.BossDeath.Tests`, plus existing regression suites) with Positive + Negative controls from `.stackpowers/feature-map.json`.
- **[TC-2]** (`Integration / PlayMode`): `RunPlayTests` + `AC-1`..`AC-6` interactive verification in `Main_Level` and `DeathArena` (sword-only defeat, bow-only aerial hit, chain-pull dive exit, full 0BC 4-stage fight + SoulUltimate choke/90% nuke, interruption/skip recovery, 3-stage retry matrix).
- **[TC-3]** (`Media / Visual / Audio QA`): Scoped `python .ags/cli.py media check` on all Boss Death sprites, audio, fonts, and shaders (`0 FAIL`) + captured gameplay viewport PNGs (`>=320x180`) reviewed by read-only `visual-critic` (`VC-VISUAL-QA` / `LF-LOOKDEV-JUICE`) and `AU-SOUND-BIBLE`.

## Test Evidence

- **Verification Method**: `dotnet build d:/thietkegame/thietkegame.slnx` + `unity test d:/thietkegame --mode EditMode` + `python d:/thietkegame/.ags/cli.py verify` + `python d:/thietkegame/.ags/cli.py media check` + Stackpowers independent verifier (`sp evidence create/validate` & `sp gate evaluate`) + Playtest & Game Feel Tuning Card at Checkpoint #2.
- **Story Type**: `Visual/Feel`
- **Required evidence**: `EditMode & PlayMode test logs + Stackpowers SHA receipt + .ags/state/receipt.json (FULL) + viewport PNG (>=320x180) + .ags/state/media-receipt.json + VC-VISUAL-QA/LF-LOOKDEV-JUICE + AU-SOUND-BIBLE + media_hash[:8]`
- **Status**: `Complete (Checkpoint #2 Playtest accepted & PR authorized 2026-12-11; all Waves 1–7 T01–T12, Overhaul, GOTY Polish, Cutscene Cinema, Playtest Polish & Pre-PR Fix verified on plan/new-boss-death)`
- **Automated Tests**: `dotnet build thietkegame.slnx -m:1 (0 errors) + EditMode 342/342 PASS (0 failed, 0 skipped, prepr-editmode.xml) + UNFILTERED PlayMode 21/21 PASS across all 9 fixtures (0 failed, 0 skipped, prepr-playmode.xml, 0 PaletteSwapGlow2D/SRP Batcher warnings) + verify_guardrails.py PASSED (15,924 files, 7,924 unique GUIDs) + ags simulate combat-ttk 1950 HP PASS (1b44063ab9b5) + ags verify FULL PASS (88ee3dac938f)`
- **Run & Visual Observation**: `7/7 real PlayMode 1280x720 screenshots PASS (0.00% clipped, 0 FAIL) in production/qa/evidence/story-boss-death-phase1/ (01_da_entrance .. 07_boss_corpse_ground); 17 Boss Death VFX on Mat_BossDeath_Additive.mat HDR emissive; 42/42 project audio files PASS (0 FAIL, 0 WARN) with 10/10 DeathArena & BossDeath AudioSources bound to MasterAudioMixer (Music/Ambience/SFX_Gameplay); Build/Windows/DeadCells.exe rebuilt Clean (ExitCode=0); Phase 2 docs stashed cleanly onto feat/boss-death-phase2.`

## Completion Notes

- `Phase 1 closed & shipped for PR into main (2026-12-11): 1950 HP Boss Death Phase 1 + fair SoulUltimate (0.55 ratio, 3.5s dodge window, 1 soul on escalation, 18s CD), 11 pre-PR visual/chain/cinema/shader/audio fixes, 10/10 MasterAudioMixer routing + EditMode guards, 342/342 EditMode + 21/21 unfiltered PlayMode PASS, Windows x64 build green. Stackpowers independent receipt (.stackpowers/runs/prepr-final/evidence.json) PASS; AGS verify FULL (88ee3dac938f) & media check (0 FAIL, c9542a80) locked.`

## Dependencies

- `T00` Workspace Hygiene & Studio Max-Quality Baseline (completed & verified on `plan/new-boss-death`).
- `.stackpowers/contract.json` (`boss-death-phase1`, rev `5`) & `.stackpowers/task-graph.json` (`T01`–`T12`) — Checkpoint #1 approved & Checkpoint #2 Playtest accepted (`Status: Complete`); ready for PR merge into `main`.
