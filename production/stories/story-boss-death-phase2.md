# Story 002: Boss Death (Adele) — Encounter Phase 2 & Health Flask Economy (Umbrella Story)

- **Epic**: `boss-death-phase2` *(orchestrated via `.stackpowers/task-graph.json` `T01`–`T08`)*
- **Layer**: `Feature`
- **Type**: `Visual/Feel`
- **Status**: `In Progress`
- **Story Approval**: `Approved (Checkpoint #1 — Wave 3 Complete, Wave 4 T07 Ready)`
- **Handoff Class**: `Player-facing`
- **Estimate**: `L` *(8 DAG nodes across 4 waves in `.stackpowers/task-graph.json`)*
- **Manifest Version**: `2026-12-11`
- **Last Updated**: `2026-12-12`

---

## Context

- **Goal**: Implement Boss Death (Adele) Encounter Phase 2 — **Storm-Crowned Eclipse Reaper** (*Tử Thần — Lôi Thực*) — with a bespoke, Phase-1-faithful boss sprite/normal/animation/VFX pack, playable False-Victory exit ambush (`Sequence E`), `1750 HP` Stage 2A/2B combat (5 brand-new active skills, destructible `1 HP` Storm Shards, 3-beat interactive `P2_ULT` Eclipse Judgement, zero 1-shots), True Final Disintegration dawn finale (`Sequence F`), `150 BPM` DSP adaptive score + 30 audio assets, AND the run-wide **Health Flask (*Bình Máu*)** progression system (`2/2` start, `[F]`/`[Q]` full-HP drink, `I3_HealingChest` flask refill rework, `I28_FlaskCapacityPickup` `+1 -> 3/3` full upgrade in `NhaGiamGiengChuong` `Room S` Alchemy Lore Room `(54.25, 24.0)`, and post-Phase-1 Spectral Vitality Remnant granting up to `+2` flasks + `+30% MaxHP` + Bow arrow recall).
- **GDD & Companion Specs**:
  - `design/gdd/boss-death-phase2.md` *(master GDD — verified `ags check gdd` 8/8 sections)*
  - `design/art/boss-death-phase2-lookdev-vfx-anim.md` *(silhouette, 2 URP 2D shaders, lighting, 30 FPS clips, `<= 96` particles, 6-channel juice)*
  - `design/narrative/cutscenes/boss-death-phase2-shotlist.md` *(Sequence E `6.00s` & Sequence F `7.00s`, Title `Tử Thần — Lôi Thực`, Blink camera & HUD refill)*
  - `design/audio/boss-death-phase2-audio-music.md` *(150 BPM DSP score, 30 audio assets, VO `-4/-3 dB` ducking, `21.68/32 MB` WebGL RAM)*
  - `docs/architecture/boss-death-phase2-architecture.md` *(Unity 6 architecture, `DeathPhase2AiDirector`, `BossSubEntityPools`, 8-node DAG)*
  - `design/balance/sim-combat-ttk-boss-death-phase2.json` *(`ags simulate combat-ttk --seed 42` PASS, `0 warnings`, `2683d45a`)*
- **Contract & DAG**: `.stackpowers/contract.json` (`id: boss-death-phase2`, rev `3`, `endpoint: implement-and-verify`, `authority.allow_write: true`) | `.stackpowers/task-graph.json` (`graph_id: boss-death-phase2-dag`, nodes `T01`–`T08`, `hold.active: false`, integration branch `feat/boss-death-phase2`, `T01`–`T06` `MERGED`, `ready=["T07"]`) | `.stackpowers/feature-map.json` | `.stackpowers/deferred-work.md`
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
- **Status**: `In Progress — Wave 1 (T01 + T02), Wave 2 (T03 + T04) & Wave 3 (T05 + T06) Merged & Verified; Wave 4 (T07) Ready`
- **Automated Tests**: `Wave 1 T01 (17/17 PASS @ a086a927) + T02 (54/54 filtered, 362/362 full @ 150aa8de) | Wave 2 T03 (cb1e5b5b) + T04 (bf44a06b) + remediation (c3b21d9e, 381/381 full) | Wave 3 T05 (81d280c2, t05-controller-states.xml 16/16 PASS, t05-receipt.json PASS) + T06 (12df6f4c -> 5dbae5a8 -> c5a977a3, t06-sequences.xml 20/20 PASS, FULL unfiltered EditMode 393/393 PASS in .stackpowers/evidence/wave3-editmode-full.xml, 0 failed / 0 inconclusive / 0 skipped); ags media check all (6,565 items, 0 FAIL, 0 Phase 2 warnings, 58/58 Phase 2 sprites/normals/VFX/LUT/shaders/audio PASS, media_hash[:8]=62476af8); sp scope review PASS (extra=[], threshold_weakening=[]); independent wave3-verifier receipts t05-receipt.json & t06-receipt.json (sp gate evaluate PASS, 0 violations); Studio Panel APPROVE (code-reviewer, unity-shader-specialist, visual-critic VC-VISUAL-QA, qa-lead QL-TEST-COVERAGE); Codex PO Gate (gpt-6.3-astra xhigh) APPROVE — Wave 4 T07 cleared`
- **Run & Visual Observation**: `Wave 1 (T01+T02) + Wave 2 (T03+T04) + Wave 3 (T05 DeathPhase2Controller/Context/11 FSM states + T06 Sequence E/F, BossEncounterController Phase 2 music/VO ducking, 2 URP 2D shaders, 26 bespoke Phase 2 PNGs with SpriteImportMode.Multiple/_NormalMap/Linear-sRGB parity, 30 DMCA-safe 150 BPM audio assets) verified & locally integrated on feat/boss-death-phase2 @ c5a977a3; Wave 4 (T07) ready. Live PlayMode captures 08..12 & full regression scheduled in Wave 4 T08.`

## Completion Notes

- `Pending implementation.`

## Dependencies

- **Phase 1 PR #45** (`plan/new-boss-death` @ `33c46179`, OPEN -> `main`) — `feat/boss-death-phase2` is branched cleanly atop `33c46179` (`IBossPhase` + fallen Beat 7 corpse baseline).
- **Checkpoint #1 Authorization** — User approval required to flip `.stackpowers/contract.json` (`endpoint: "implement-and-verify"`, `authority.allow_write: true`, `scope.forbidden_writes: false`), release `.stackpowers/task-graph.json` `hold`, and transition this Umbrella Story to `Status: In Progress`.
