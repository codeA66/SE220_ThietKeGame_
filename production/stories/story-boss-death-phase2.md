# Story 002: Boss Death (Adele) — Encounter Phase 2 & Health Flask Economy (Umbrella Story)

- **Epic**: `boss-death-phase2` *(orchestrated via `.stackpowers/task-graph.json` `T01`–`T08`)*
- **Layer**: `Feature`
- **Type**: `Visual/Feel`
- **Status**: `Complete`
- **Story Approval**: `Approved (Checkpoint #1 approved; Checkpoint #2 Human Playtest ACCEPTED 2026-12-16 alongside Story 003 Phase 2 Overhaul)`
- **Handoff Class**: `Player-facing`
- **Estimate**: `L` *(8 DAG nodes + T09 Visual Overhaul + V4 OST + Unified 3-Way Merge)*
- **Manifest Version**: `2026-12-16`
- **Last Updated**: `2026-12-16`

---

## Context

- **Goal**: Implement Boss Death (Adele) Encounter Phase 2 — **Storm-Crowned Eclipse Reaper** (*Tử Thần — Lôi Thực*) — with a bespoke, Phase-1-faithful boss sprite/normal/animation/VFX pack, playable False-Victory exit ambush (`Sequence E`), `1750 HP` Stage 2A/2B combat (5 brand-new active skills, destructible `1 HP` Storm Shards, 3-beat interactive `P2_ULT` Eclipse Judgement, zero 1-shots), True Final Disintegration dawn finale (`Sequence F`), `150 BPM` DSP adaptive score + 30 audio assets, AND the run-wide **Health Flask (*Bình Máu*)** progression system (`2/2` start, `[F]`/`[Q]` full-HP drink, `I3_HealingChest` flask refill rework, `I28_FlaskCapacityPickup` `+1 -> 3/3` full upgrade in `NhaGiamGiengChuong` `Room S` Alchemy Lore Room `(54.25, 24.0)`, and post-Phase-1 Spectral Vitality Remnant granting up to `+2` flasks + `+30% MaxHP` + Bow arrow recall).
- **GDD & Companion Specs**:
  - `design/gdd/boss-death-phase2.md` *(master GDD — verified `ags check gdd` 8/8 sections)*
  - `design/art/boss-death-phase2-lookdev-vfx-anim.md` *(silhouette, 2 URP 2D shaders, lighting, 30 FPS clips, `<= 96` particles, 6-channel juice)*
  - `design/narrative/cutscenes/boss-death-phase2-shotlist.md` *(Sequence E `6.00s` & Sequence F `7.00s`, Title `Tử Thần — Lôi Thực`, Blink camera & HUD refill)*
  - `design/audio/boss-death-phase2-audio-music.md` *(150 BPM V4 "Sovereign of the Eclipse" DSP score, 30 audio assets, VO `-4/-3 dB` ducking, `23.51/32 MB` WebGL RAM)*
  - `docs/architecture/boss-death-phase2-architecture.md` *(Unity 6 architecture, `DeathPhase2AiDirector`, `BossSubEntityPools`, 8-node DAG)*
  - `design/balance/sim-combat-ttk-boss-death-phase2.json` *(`ags simulate combat-ttk --seed 42` PASS, `0 warnings`, `2683d45a`)*
- **Contract & DAG**: `.stackpowers/contract.json` (`id: boss-death-unified-merge`, rev `1`, `endpoint: implement-and-verify`, `authority.allow_write: true`) | Unified local integration on `plan/new-boss-death` combining `fix/boss-death-phase1-vfx-parity` (`fb3cf8f5`) + `feat/boss-death-phase2` (`67e9a7b0`, `T01`–`T09`) + OST V4 stems (`output_v4/`) | Backup `backup/plan-new-boss-death-pre-merge-33c46179`.
- **Art / Style Bible**: `design/art/style-bible.yaml` *(synced with 4 canonical Phase 2 anchors `#261420`, `#36101C`, `#D9A74A`, `#D12F3F`; `32 PPU Point`, `max_delta_e: 28`, `bloom_threshold: 1.05`, `ACES`, `crimson_pro_bold.ttf` / `crimson_pro_regular.ttf` / `jetbrains_mono_regular.ttf`, zero `LegacyRuntime.ttf`)*
- **Engine | Risk**: `Unity 6000.6.9f1 (URP 2D 17.6.0)` | `HIGH`
- **Engine Notes**: Follow `docs/engine-reference/unity/VERSION.md` — Unity 6 URP 2D (`Rigidbody2D.linearVelocity`, `Physics2D.Overlap*` with `ContactFilter2D` + scratch array, `Core2D.hlsl` + `GetDimensions()` + identical `UnityPerMaterial` CBUFFER); zero `Awaitable.WaitForSecondsAsync` (use pause-safe `BossUnscaledWait`); zero manual `.meta` edits outside Unity; all Unity CLI runs (`unity test`, asset import, scene building) execute sequentially on one workspace.

## Acceptance Criteria

1. **[AC-1 / Zero Phase 1 Regression]**: `_phases.Count == 1` and `EncounterPhaseHandoffMode.Immediate` pass all existing EditMode (`342+`) and unfiltered PlayMode (`21+`) tests with `0` failures, `0` errors, and `0` skips; `BossDeath.asmdef` remains strictly locked at 9 references.
2. **[AC-2 / False-Victory Ambush & Anti-Bypass]**: After Phase 1 defeat, arena walls and `BossDoor` open while `DAExit` collider stays hard-disabled (`IsExitUnlocked == false`); Vitality Remnant grants up to `+2` Flask charges + `+30% MaxHP` direct heal + `PlayerBow.ResetShots()` (auto-applied on ambush if missed); crossing `Phase2AmbushTrigger` (`(11.25, 7.50)`, `2.50u x 15.00u`, backed by X-sweep `heroX >= 10.50u`) clamps Hero `<= +11.60u` without pinching and executes `Sequence E` (`6.00s`, Title Card `DEATH, STORM-CROWNED` / `Tử Thần — Lôi Thực`) with `0.6s` Hold-to-Skip single-frame atomic snap.
3. **[AC-3 / Run-Wide Health Flask Economy]**: Runs start at `2/2` flasks; `[F]`/`[Q]`/LB executes `0.35s` committed sip calling `Health.RestoreFull()` (blocked cleanly at Full HP `"Đầy máu"`, `0` flasks, dead, or locked); `I3_HealingChest` refills flasks to `MaxFlasks` (`"Bình máu đã đầy"` when full, preserving `HasSupplyReserve` & `25g` paid refill); `I28_FlaskCapacityPickup` in `NhaGiamGiengChuong` `Room S` Alchemy Lore Room `(54.25, 24.0)` upgrades `MaxFlasks` `2 -> 3` and fills `CurrentFlasks = 3`; `RunSession` carries flask state across Stages `1 -> 2 -> 3`; `PlayerFlaskHud` renders flask icons cleanly without `LegacyRuntime.ttf`.
4. **[AC-4 / Fair High-Tempo Phase 2 Combat]**: `DeathPhase2Controller` (`1750 HP`, `0f` post-hit i-frames) executes `P2_01..P2_05`, `1 HP` destructible `P2_PASSIVE` Storm Shards (arrow refund + `-1` Storm Charge), Stage 2B (`<= 45%`) Overdrive + 3 non-overlapping Rhythm Pairs (`breath >= 0.35s > 0.37s` Roll CD), and 3-beat interactive `P2_ULT` Eclipse Judgement (max `48` dmg, `1.60s` Overheat `1.25x`) with **0** `BypassDamageFilter`/`BypassInvulnerability` callsites and `ags simulate combat-ttk` `PASS`.
5. **[AC-5 / True Disintegration Dawn Finale]**: Defeating Phase 2 executes `Sequence F` (`7.00s`) dissolving Boss upward (zero corpse on `FloorY`), dropping/shattering the Storm-Crown to ash, slowing `DeathArenaSkyRig` to moonbreak dawn, and unlocking real `DAExit` -> `RunSession.CompleteRun()` with `0.6s` Hold-to-Skip atomic snap.
6. **[AC-6 / Visual, Shader, Lighting & WCAG Gates]**: Dedicated bespoke Phase 2 Boss sprites (`Assets/_Project/Art/Characters/Bosses/Death/Phase2/`, `176 x 312 px` @ `32 PPU Point`, tight `SpriteAtlas <= 32 MB` WebGL2) strictly extend Phase 1 `Adele` silhouette/ink lineage; `BossMetamorphosisDissolve2D` & `StormLightningArc2D` pass `ags media check shader` (`0 FAIL`, `0` SRP Batcher warnings); `Delta-E <= 28`, focal-luma delta `>= 0.30`, `m_ShadowsEnabled: 0` on decorative lights, `<= 96` active particles, `<= 3 Hz` flash cap.
7. **[AC-7 / Audio & WebGL Budgets]**: All 30 Phase 2 audio assets pass `ags media check audio` (`0 FAIL`, `0 WARN`); `150 BPM` DSP intro->loop+overdrive schedule stays sample-exact; runtime VO sidechain ducking (`-4 dB` Music / `-3 dB` Ambience) & 20 critical captions verified; total project WebGL audio RAM `<= 32 MB` (`21.68 MB` projected).
8. **[AC-8 / Performance, Data-Driven & Dual T0 Receipts]**: Phase 2 AI/FSM/Pools tick `< 2.0 ms/frame` with `0 B/frame` steady-state GC allocation; zero hardcoded combat constants outside `BossDeathPhase2Data`; fresh SHA-bound independent Stackpowers receipt (`sp gate evaluate`) + `ags verify` (`FULL`) + `ags media check all` (`0 FAIL`) + 5 PlayMode `1280x720` screenshots (`08..12`) + Playtest & Game Feel Tuning Card at Checkpoint #2.

## Implementation Notes

- **Thin Umbrella Structure**: Per `.agents/rules/stackpowers-ags-interlock.md`, this single story tracks the entire `boss-death-phase2` feature. Per-node ownership, isolated branches (`boss-death-p2/T01-*` .. `T08-*`), and waves live in `.stackpowers/task-graph.json`:
  - **Wave 1**: `T01` (Phase 2 Data Schema, Enums, `Health.Heal(int)`, `PlayerFlaskInventory`, `UseFlask` Input) -> `T02` (`BossEncounterController` `FakeVictoryExitAmbush`, `HealingChest` rework, `FlaskCapacityPickup`, `RunProgress`, VO duck, `CameraFollow2D`, `BossHealthBarHud`, `PlayerFlaskHud`).
  - **Wave 2 (Parallel C#)**: `T03` (`DeathPhase2AiDirector`, `IGameRandom`, Stage 2B Rhythm Pairs) || `T04` (`BossSubEntityPools` & 5 pooled hazard/shard entities).
  - **Wave 3**: `T05` (`DeathPhase2Context`, `DeathPhase2Controller`, 11 FSM states) -> `T06` (`Phase2AwakeningSequence`, `Phase2TrueDefeatSequence`, 2 URP 2D shaders, bespoke Phase 2 sprite assets, 30 audio assets — serial Unity lock).
  - **Wave 4 (Serial Unity lock)**: `T07` (Idempotent importers/builders, tight `SpriteAtlas`, `DeathArena.unity`, `NhaGiamGiengChuong.unity` `I28_FlaskCapacityPickup` at `Room S` `(54.25, 24.0)`, Mixer & PSO prewarm) -> `T08` (Full unfiltered EditMode/PlayMode regression, captures `08..12`, combat-TTK sim, Studio Panel + PO Gate, 4-Step Hash Lock, Playtest Card).
- **In-Scope Paths**: Strictly bounded by `.stackpowers/contract.json` `scope.allowed_paths`.

## Out of Scope

- Legacy Phase 1 `DeathArena` WebGL texture compression (`675.99 MB`) — explicitly split into a separate branch post-PR #45 merge (`DW-P2-001` in `.stackpowers/deferred-work.md`).
- Modifying Phase 1 PR #45 (`plan/new-boss-death`) or standalone Phase 1 behavior (`_phases.Count == 1` / `Immediate`).
- Lazy shader/palette recolor over Phase 1 `Adele` frames instead of bespoke Phase 2 sprites.
- Parry/Shield system, Boss Cells `1BC–5BC`, Boss Rush, Training Room, elemental status ailments, or unlockable blueprint drops.
- External skeletal/tween/DI middleware or a 5th HUD Canvas.

## QA Test Cases

- **[TC-1]** (`Unit / EditMode`): Full unfiltered `unity test --mode EditMode` covering `T01`–`T07` positive + negative controls (`PlayerFlaskInventoryTests`, `HealingChestTests`, `RunFlowAndHudTests`, `BossEncounterPhaseContractTests`, `DeathPhase2AiDirectorTests`, `DeathPhase2PoolsAndShardsTests`, `DeathPhase2ControllerStatesTests`, `Phase2SequencesTests`, `BossDeathSceneWiringTests`, `MapWiringTests`, plus all 342+ Phase 1 tests).
- **[TC-2]** (`Integration / PlayMode`): Full unfiltered `unity test --mode PlayMode` including updated `ChestPlayTests`, `RunPlayTests`, and `DeathArenaPlayModeQaTests` capturing `1280x720` PNGs `08..12` (Ambush door slam, Awakening & Title Card `Tử Thần — Lôi Thực`, Stage 2A combat, Stage 2B/P2_ULT wide zoom, True Dawn finale + Room S Flask pickup).
- **[TC-3]** (`Media / Sim / Visual / Audio QA`): `ags simulate combat-ttk --seed 42` (`PASS`, `0 warnings`), `ags media check shader`, `ags media check audio` (`30/30` Phase 2, `72/72` total `0 FAIL`), `ags media check all` (`0 FAIL`), read-only Studio Panel (`LP-CODE-REVIEW`, `QL-TEST-COVERAGE`, `VC-VISUAL-QA`, `LF-LOOKDEV-JUICE`, `UX-FLOW`, `AU-SOUND-BIBLE`, `LD-LEVEL-FLOW`, `PF-PERF-PSO`), and cross-vendor PO Gate (`codex-council`).

## Test Evidence

- **Verification Method**: `dotnet build thietkegame.slnx -m:1` + unfiltered `unity test --mode EditMode` & `--mode PlayMode` + `python .ags/cli.py simulate combat-ttk` + `python .ags/cli.py verify` + `python .ags/cli.py media check all` + Stackpowers independent verifier (`sp evidence create/validate` & `sp gate evaluate`) + Checkpoint #2 Playtest Card.
- **Story Type**: `Visual/Feel`
- **Required evidence**: `EditMode & PlayMode NUnit XMLs + Stackpowers independent SHA receipt + .ags/state/receipt.json (FULL) + 5 viewport PNGs (>=320x180) + .ags/state/media-receipt.json (0 FAIL) + 8 AGS Studio Panel gates + PO Gate APPROVE + media_hash[:8]`
- **Status**: `Complete — Checkpoint #2 Human Playtest ACCEPTED 2026-12-16; superseded and completed by Story 003 (production/stories/story-boss-death-phase2-overhaul.md)`
- **Automated Tests**: `Unified 3-Way Merge + AGS Studio Mode Deep Review Remediation (2026-12-16): dotnet build thietkegame.slnx -nologo -m:1 --disable-build-servers EXIT_CODE=0 (0 errors); FULL unfiltered headless EditMode (.stackpowers/evidence/remed-editmode-full.xml) 468/468 PASS (0 failed, 0 skipped, 0 inconclusive — includes 6 new cross-branch seam tests covering V4 OST 150 BPM sample counts, orthogonal pixel lightning, DeathAnimatorBridge p2_* + MPB coexistence, SuppressPhase1LingeringFx Vfx.ReleaseAllActive, Health.DamageAmountModifier DR-vs-Lethal + BossArenaContactShadow Phase 2 tracking, SwapArenaAmbience, and PlayerHUD/Main_Level); FULL unfiltered GPU PlayMode (.stackpowers/evidence/remed-playmode-full.xml, D3D12) 23/23 active PASS (0 failed, 6 [Explicit] pilot tests skipped, 0 SRP/Shader/NRE log issues, 0 OOM); ags media check shader 15/15 PASS, audio 56/56 BossDeath (incl. 3 V4 OST stems) PASS (0 FAIL, 0 WARN), font 3/3 PASS; ags simulate combat-ttk --seed 42 PASS (Input Hash 4c98f1061007).`
- **Run & Visual Observation**: `2026-12-16 Wave D Multimodal Visual Critic Signoff (VC-VISUAL-QA, LF-LOOKDEV-JUICE, UX-FLOW) — 12/12 PASS (0 WARN, 0 FAIL, 0.0% highlight clip): canonical production/qa/evidence/story-boss-death-phase2/08..13.png (08 ambush 61.86% shadow, 09 E5 Title Card "DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực" + Boss HP refill 62.68% shadow zero letterbox/skip overlap, 10 Stage 2A Cross-Rend + shards 59.17% shadow, 11 Stage 2B Ult 4 ground-hitting crimson-gold lightning pillars to exact FloorY 61.90% shadow, 12 Sequence F moonbreak dawn + feathered god-rays + golden DAExit + zero corpse 44.90% shadow, 13 Room S flask pickup 62.93% shadow) AND 6 archived Wave C2 strips in production/qa/evidence/story-boss-death-phase2/t09_pilots/ (pilot1_strip_720, pilot2_spire_strip_720, pilot2_ult_strip_720, pilot3_seqE_strip_720, pilot3_seqF_strip_720, pilot3_seqE_strip_480). Giant Phase 1 cyan orb & untextured yellow confetti eliminated; F4 upright metallic gold-crimson Storm-Crown drop/bounce/split/ash verified on FloorY. Pending Wave E 4-Step Hash Lock & Checkpoint #2 manual Play Mode Accept.`

## Completion Notes

- `Accepted by user at Checkpoint #2 Playtest on StandaloneWindows64 BossDeathP2.exe (2026-12-16) together with Story 003 (story-boss-death-phase2-overhaul.md): AGS verify FULL PASS (42f77d8d215c), EditMode 481/481 PASS, GPU PlayMode 26/26 runnable PASS (0 runtime errors), verify_guardrails.py PASS, visual-critic LF-LOOKDEV-JUICE & VC-VISUAL-QA APPROVE, Stackpowers independent receipt PASS. Ready for PR into main.`

## Dependencies

- **Phase 1 PR #45 + Phase 1 VFX Parity (`fb3cf8f5`) + OST V4 (`output_v4/`)** — all integrated cleanly on local `plan/new-boss-death` (rollback backup preserved at `backup/plan-new-boss-death-pre-merge-33c46179`).
- **Checkpoint #2 Playtest Acceptance** — Stories remain `Status: In Progress` until the game maker plays `DeathArena.unity` / `NhaGiamGiengChuong.unity` and confirms `Accept`.
