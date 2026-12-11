# Boss Death Phase 2 — Unity 6 Technical Architecture, Boss AI Director & Verification Blueprint

> **AGS v4.0 Technical Architecture & Engineering Spec** (`ags-architect` + `technical-director` + `unity-specialist` + `ai-programmer`)  
> **Engine:** Unity `6000.6.9f1` · URP 2D `17.6.0` · Input System `1.20.1` · UGUI · Windows Standalone & WebGL2  
> **Assembly Lock:** `Assets/_Project/Features/BossDeath/Scripts/BossDeath.asmdef` remains strictly at **9 references** (`Core`, `Combat`, `Player`, `CameraSystem`, `VFX`, `RunFlow`, `HUD`, `UnityEngine.UI`, `Unity.RenderPipelines.Universal.2D.Runtime`)  
> **Master GDD:** [boss-death-phase2.md](../../design/gdd/boss-death-phase2.md)

---

## 1. Zero-Regression Encounter Orchestration (`BossEncounterController` + `IBossPhase`)

### 1.1 Additive Enums & Serialized Fields (Zero Breaking Changes)
- **`DeathEnums.cs` (append only; preserves `0..7`):**
  - `BossEncounterState.FakeVictoryLure = 8` (Phase 1 corpse on floor, walls & `BossDoor` open, `DAExit` disabled, `Phase2AmbushTrigger` armed).
  - `BossEncounterState.Phase2Awakening = 9` (walls & `BossDoor` slammed shut, `Phase2AwakeningSequence` running).
  - `EncounterPhaseHandoffMode`: `Immediate = 0` *(default — keeps 100% existing `BossEncounterPhaseContractTests` unchanged)*, `FakeVictoryExitAmbush = 1` *(wired on `DeathArena.unity` when Phase 2 is registered)*.
- **`BossEncounterController.cs` (trailing default-null params on `Configure(...)`):**
  - `_phaseHandoffMode` (`Immediate` default), `_phase2AmbushTrigger` (at `(11.25, 7.50)`, size `2.50u × 15.00u`, disabled on `Awake`/`Start`), `_musicOverdriveSource` (`Music` bus), `_voSource` (`VO` bus), `_skyRig` (`DeathArenaSkyRig`), `_phase2Data` (`BossDeathPhase2Data`).
  - Expose `BossEncounterState State`, `bool IsFakeVictoryDoorUnlocked`, `AudioSource VoSource`, and `event Action FakeVictoryLureEntered`.
- **`IBossDefeatSequenceInfo` (Phase-Agnostic Final Defeat):** Optional interface (`bool PlayedWinJingle`, `bool WasSkipped`) implemented by both `DeathBossController` and `DeathPhase2Controller` so `BossEncounterController.RunFinalDefeatAsync()` has zero Phase-1-only casts.
- **Hard Door/Exit Split:**
  - `UnlockFakeVictoryDoor()`: opens `_leftArenaWall`, `_rightArenaWall`, `_bossDoorWall`/`_bossDoorCollider`/`_bossDoorVisual`, spawns/arms the between-phase **Spectral Vitality Remnant** (**up to `+2` Flask charges + `+30% MaxHP` heal** + `PlayerBow.ResetShots()`), enables `_phase2AmbushTrigger`, and **explicitly keeps `_exitTrigger` `Collider2D.enabled = false`** (`IsExitUnlocked = false`).
  - `UnlockTrueVictoryExit()` (`UnlockExit()` delegates directly): disables `_phase2AmbushTrigger`, opens walls & `BossDoor`, enables `_exitTrigger` `Collider2D` (`IsExitUnlocked = true`).
- **Anti-Tunneling Fallback:** In `BossEncounterController.Update()`, while `State == FakeVictoryLure && !IsSequenceRunning && !_isAborted`, check both trigger overlap AND X-sweep (`player.transform.position.x >= ambushTrigger.bounds.min.x`) before clamping Hero `x <= +11.60u`, applying the Vitality Remnant (`+2` flasks + `+30% MaxHP`) + `PlayerBow.ResetShots()` if uncollected, slamming barriers shut, and running `Phase2AwakeningSequence`.

### 1.2 `AbortAndCleanup()` & `RunSession` Retry Matrix
Every termination path (`Player.Health.Died`, `RunSession.Defeated`, `OnDisable`, `OnDestroy`, `RunSceneRestart`) flows through `AbortAndCleanup()`:
1. Cancel/dispose `_sequenceCts`; `State = Aborted`; disarm `_phase2AmbushTrigger`; lock `DAExit`.
2. Call `AbortAndCleanup()` on **all** `_phases[i]` (releases all `BossSubEntityPools` cleanly).
3. Stop `_musicIntroSource`, `_musicLoopSource`, `_musicOverdriveSource`, `_voSource`; call `AudioSettingsService.SetVoDuckNormalized(0f)`.
4. Call `_skyRig?.ResetEclipseImmediate()`; restore baseline `Global Light 2D`, `Light_MoonlitArenaKey`, 6 `Brasero_*` sconces, and `CameraFollow2D.SetCombatOrthoMultiplier(1f, 0f)`.
5. Call `ResetNonMenuHitStop(_hitStop)` (**never** clobbers `Time.timeScale = 0f` when `HitStop.IsMenuPaused == true`), `CameraFollow2D.EndFocusOverride(0f)` + `SnapToTarget()`, hide/unbind `BossHealthBarHud`, clear `UltiDarkness` & `BossDamagePopup`.

---

## 2. Phase 2 Run-Wide Health Flask Architecture & Boss AI FSM

### 2.1 Health Flask (*Bình Máu*) System *(Deferred Strictly to `feat/boss-death-phase2`)*
- **`PlayerFlaskInventory` (`Player/Scripts/Progression/PlayerFlaskInventory.cs`):** Owns `MaxFlasks` (`2` default, upgradable to `3`), `CurrentFlasks` (`2` default), `DrinkDurationSeconds = 0.35f`, `UseFlask` input action (`[F]` / `[Q]` / Gamepad `LB`), and events `Changed(int current, int max)`. Calls `Health.RestoreFull()` on successful drink; blocks if `CurrentFlasks <= 0`, `Health.Current >= Health.Max` (`"Đầy máu"`), dead, or locked.
- **`RunProgress` Continuation (`PlayerController.cs` + `RunSession.cs`):** Extends `PlayerController.RunProgress` with `CurrentFlasks` and `MaxFlasks` (backward-compatible default `(2, 2)`) across Stage 1 -> `Main_Level` -> `DeathArena`.
- **`HealingChest` Rework (`NhaGiamGiengChuong/Scripts/HealingChest.cs`):** Removes `actorHealth.RestoreFull()`; instead invokes `playerFlasks.RefillToFull()`, emits `"Bình máu đã đầy"` when `CurrentFlasks >= MaxFlasks`, and preserves `HasSupplyReserve` (`1 -> 2` free uses) + `25` gold extra refill.
- **`FlaskCapacityPickup` (`NhaGiamGiengChuong/Scripts/FlaskCapacityPickup.cs` + `NhaGiamGiengChuongBuilder.cs`):** Placed in `NhaGiamGiengChuong.unity` as `I28_FlaskCapacityPickup` in **`Room S` Alchemy Lore Room (`U1_UpperPromenade`, `(54.25, 24.0)`, framed between `Art_S_AlchemyBibli1` at `46.0` and `Art_S_AlchemyBibli2` at `62.5` beneath Arch Bay #14, outside `VaultA`)**, reusing `fioleA_00.png` + `fioleAliquidGreen_00.png`; sets `MaxFlasks = 3` and `CurrentFlasks = 3` (full on claim).
- **`PlayerFlaskHud` (`HUD/Scripts/` + `DarkFantasyHud.cs`):** Renders flask charge icons (`fioleB_00.png` + `fioleBliquidGreen_00.png`) + `[F]`/`[Q]` glyph (`jetbrains_mono_regular.ttf` >= 16px, zero `LegacyRuntime.ttf`).

### 2.2 Class & Data Boundaries (`Assets/_Project/Features/BossDeath/Scripts/Phase2/`)
- **`BossDeathPhase2Data : ScriptableObject`:** All combat knobs (`MaxHealth = 1750`, `Stage2BHpThresholdRatio = 0.45f`, `BetweenPhaseFlaskRefill = 2`, `BetweenPhaseHealRatio = 0.30f`, `Stage2ASpeedMultiplier = 1.15f`, `Stage2BSpeedMultiplier = 1.32f`, `BaseStunResist = 0.90f`, `StormChargeRequiredForUlt = 5`, `RhythmPairChanceStage2B = 0.40f`, `RhythmPairBreathGapSeconds = 0.38f`, 6 `Phase2SkillConfig` blocks for `P2_01..P2_05` + `P2_ULT`, 3 `RhythmPairEntry` configs, audio/VFX/tint refs). Zero hardcoded gameplay numbers in C#.
- **`DeathPhase2Context`:** Zero-allocation blackboard holding `DeathPhase2Controller`, `BossDeathPhase2Data`, `Health`, reused `DeathMovementMotor` (30 Hz exponential flight physics), `DeathAnimatorBridge` (extended with `SetDissolve(float amount, float verticalBias)` MPB), `BossSubEntityPools`, `DeathArenaSkyRig`, `BossRimLight`, `BossCoreLight`, `IGameRandom`, `float[] _skillReadyAt`, `Collider2D[16] _overlapScratch`, `HashSet<Health> _hitDedupScratch`, cached `ContactFilter2D`.
- **`DeathPhase2Controller : MonoBehaviour, IBossPhase, IBossDefeatSequenceInfo`:**
  - Uses existing `DeadCells.Core.StateMachine.StateMachine` + `IDeathPhase2State : IState` (`ActionId`, `GrantsSuperArmor`, `OnInterrupted()`).
  - Concrete States (`11`): `P2DormantState`, `P2ActionSelectState`, `P2OverdriveScreamState`, `P2StunnedState`, `P2GuillotineDiveState` (`P2_01`), `P2SpireLatticeState` (`P2_02`), `P2BlinkReapState` (`P2_03`), `P2CrossRendState` (`P2_04`), `P2VoltaicLanceState` (`P2_05`), `P2EclipseJudgementState` (`P2_ULT`), `P2TrueDefeatState`.
  - Invariants: `invulnerabilityAfterHit = 0f`, **0** calls to `BypassDamageFilter` / `BypassInvulnerability`, `LethalInterceptor` clamps HP to `1` and defers `PhaseCompleted` until after `Health.Changed(1, Max)`, `HitImpactSfxSource` routed to `AudioBus.SfxGameplay`, `Health.Heal(int)` added cleanly to `Assets/_Project/Features/Combat/Scripts/Health.cs`.

### 2.3 Deterministic `DeathPhase2AiDirector` (Pure C#, 10k-Tick EditMode Testable)
- **Injectable RNG:** `IGameRandom` (`SeededGameRandom` Xorshift32 zero-alloc for deterministic EditMode proofs; `UnityGameRandom` runtime).
- **Decision Pipeline (`ChooseNextDecision(in AiPerceptionSnapshot snap)`):**
  1. **Ult Check:** If `StormCharge >= 5` and `P2_ULT` off cooldown -> dispatch `P2_ULT` (resets `StormCharge = 0`).
  2. **Queued Rhythm-Pair Follow-Up:** If `_pendingFollowUp != None` -> enforce `0.35–0.40s` breath gap (`> 0.37s` Player Roll CD), dispatch follow-up with Super-Armor, then force `0.60–0.75s` Exhaustion Lock (hard chain cap = 2).
  3. **Range Band Gating:** `Close <= 4.5u`, `Mid 4.5–10.5u`, `Far > 10.5u` (fallback to all ready skills at `0.5x` weight if band empty -> Boss never stalls).
  4. **Corner Guard:** Within `2.0u` of `ArenaLeftX`/`ArenaRightX` under Hero pressure -> boost `P2_03` Blink-Reap & `P2_01` Guillotine Dive `1.5x`.
  5. **Anti-Repeat Decay (Zero-Alloc `Candidate[8]`):** Hard `0` weight on `_recentHistory[0]` when `>= 2` skills ready; `0.25x` decay on `_recentHistory[1]`; max `2` casts per `5`-action sliding window.
  6. **Stage 2B Rhythm-Pair Scheduler (`<= 45% HP`):** If `!_lastTurnWasRhythmPair` and `rng < 0.40f`, queue eligible canonical pair (`P2_02 -> P2_05`, `P2_04 -> P2_03`, or `P2_03 -> P2_01`).
- **Stun Diminishing Returns (`10s` window):** `1.0x -> 0.5x -> 0.0x` (3rd hit does NOT extend window); blocked during `HasSuperArmor` / `P2OverdriveScream` / `P2_ULT`; non-Super-Armor Air Stomp interrupt clears `_pendingFollowUp` and triggers `0.45s` `P2StunnedState`.

---

## 3. `BossSubEntityPools`, Unity `6000.6.9f1` & WebGL2 Budgets

### 3.1 Zero-GC Prewarmed Pools (`BossSubEntityPools.cs`)

| Pooled Sub-Entity (`IPooledBossSubEntity`) | Prewarm | Hard Cap | Hygiene & Cleanup Guarantee |
| :--- | :---: | :---: | :--- |
| `StormShardEntity` (`P2_PASSIVE`) | `4` | `4` | `1 HP` destructible `Hurtbox`, zero contact damage; on shatter refunds arrow (`ExtractArrowsFrom`) + `-1` Storm Charge; `TrailRenderer.Clear()` on return |
| `SkyLightningPillarEntity` (`P2_01` 2B, `P2_02`, `P2_ULT`) | `6` | `8` | Telegraph dashed rails + `StormLightningArc2D` strike; preallocated `Vector3[16]` buffer; disables `Light2D`/collider immediately on `ReturnToPool()` |
| `EclipseBladeProjectile` (`P2_04`, `P2_01` waves) | `6` | `8` | Position snap + `TrailRenderer.Clear()` before `SetActive(true)` & in `OnDisable()` (prevents pooled laser smear) |
| `EclipseAfterimageEntity` (`P2_03`, `P2_05`) | `6` | `8` | Fade via cached `MaterialPropertyBlock` (never clones `renderer.material`) |
| `EclipseSafeRingOverlay` (`P2_05` 2B, `P2_ULT` B3) | `2` | `2` | Static 64-seg ring buffer + hatched/hollow pattern quads; hidden on `AbortAndCleanup()` |

### 3.2 Unity `6000.6.9f1` URP 2D & WebGL2 Budgets
- **Modern APIs Only:** `Rigidbody2D.linearVelocity` / `linearDamping`; `Physics2D.Overlap*(..., ContactFilter2D, Collider2D[])`; native `Awaitable` (`BossUnscaledWait`, zero `Task.Run`).
- **URP 2D SRP Batcher:** `Core2D.hlsl` + identical `UnityPerMaterial` CBUFFER across all passes + `GetDimensions()` (zero `_MainTex_TexelSize`, `0` SRP Batcher warnings); `AlwaysIncludedShaders` + `PrewarmShaders.shadervariants`.
- **Budgets:** CPU `< 2.0 ms/frame` (`0 B/frame` steady-state GC); simultaneous active particles `<= 96`; Phase 2 textures tight-packed `<= 32 MB` VRAM; total project WebGL audio RAM `21.68 MB / 32.00 MB` (`18.01 MB` scene-active).
- **Idempotent Builders:** `BossDeathAssetImporter.ImportPhase2Assets()` additive without clobbering Phase 1 tuned data; `BossDeathSceneBuilder` wires `EncounterVoSource` (`VO`), `MusicOverdriveSource` (`Music`), `Phase2AmbushTrigger`, `BossCoreLight`, and Phase 2 boss prefab deterministically.

---

## 4. Proposed Stackpowers 8-Node DAG & Verification Matrix (Checkpoint #1 Blueprint)

| Wave | Node & Branch | Disjoint File Ownership | Depends On | Primary Proof |
| :--- | :--- | :--- | :---: | :--- |
| **W1** | `T01` `boss-death-p2/T01-data-flask-core` | `BossDeathPhase2Data.cs`, `DeathPhase2Enums.cs`, `DeathEnums.cs`, `IBossDefeatSequenceInfo.cs`, `Health.cs` (`Heal(int)`), `PlayerFlaskInventory.cs`, `InputSystem_Actions.inputactions` (`UseFlask`) | — | EditMode data, `Heal(int)`, `PlayerFlaskInventory` (`2/2` start, drink, `3/3` upgrade), & `BossDeath.asmdef` 9-ref guard |
| **W1** | `T02` `boss-death-p2/T02-encounter-chest-hud-cam` | `BossEncounterController.cs`, `DeathArenaBounds.cs`, `DeathArenaSkyRig.cs`, `HealingChest.cs` (flask refill), `FlaskCapacityPickup.cs`, `PlayerRunStats.cs`/`RunSession.cs` (`RunProgress` flasks), `AudioSettingsService.cs` (VO duck + `FlaskDrink` caption), `CameraFollow2D.cs`, `BossHealthBarHud.cs`, `DarkFantasyHud.cs`/`PlayerFlaskHud.cs` | `T01` | EditMode `FakeVictoryExitAmbush` + `Immediate` zero-regression + `HealingChest` flask-refill tests (`HealingChestTests`) + VO duck math |
| **W2** | `T03` `boss-death-p2/T03-ai-director` | `Phase2/IGameRandom.cs`, `Phase2/DeathPhase2AiDirector.cs` | `T01` | EditMode 10k-tick deterministic RNG, anti-repeat, range bands, Stage 2B Rhythm Pairs |
| **W2** | `T04` `boss-death-p2/T04-subentity-pools` | `Phase2/BossSubEntityPools.cs`, `StormShardEntity.cs`, `SkyLightningPillarEntity.cs`, `EclipseBladeProjectile.cs`, `EclipseAfterimageEntity.cs`, `EclipseSafeRingOverlay.cs` | `T01` | EditMode pool cap, zero-smear TrailRenderer, `1 HP` shard arrow-refund & `-1` Charge |
| **W3** | `T05` `boss-death-p2/T05-controller-states` | `DeathPhase2Context.cs`, `DeathPhase2Controller.cs`, `IDeathPhase2State.cs` + 11 concrete states | `T01, T03, T04` | EditMode FSM, stun DR, `0` `BypassInvulnerability`, Stage 2B scream, lethal clamp |
| **W3** | `T06` `boss-death-p2/T06-sequences-shaders-audio` | `Phase2AwakeningSequence.cs`, `Phase2TrueDefeatSequence.cs`, `BossMetamorphosisDissolve2D.shader`, `StormLightningArc2D.shader`, Phase 2 audio/sprite assets | `T01, T02, T05` | EditMode sequence skip/pause tests + `ags media check shader` & `audio` (`0 FAIL`) |
| **W4** | `T07` `boss-death-p2/T07-editor-wiring` | `BossDeathAssetImporter.cs` (imports bespoke `Death/Phase2` sprite/anim suite), `BossDeathSceneBuilder.cs`, `NhaGiamGiengChuongBuilder.cs` (`FlaskCapacityPickup` + `HealingChest` prompt), `AudioMixerAndMasteringBuilder.cs`, `VisualStyleLockAndLightingAuditFixer.cs`, `DeathArena.unity`, `NhaGiamGiengChuong.unity` *(sequential Unity CLI)* | `T02, T05, T06` | `BossDeathSceneWiringTests` + `MapWiringTests` (VO/Overdrive mixer buses, `FlaskCapacityPickup`, ambush trigger, `0` missing scripts, `<=96` particles) |
| **W4** | `T08` `boss-death-p2/T08-playmode-sim-qa` | `Tests/EditMode/BossDeathPhase2*Tests.cs`, `ChestPlayTests.cs` / `RunPlayTests.cs` (updated for flask refill), `Tests/PlayMode/DeathArenaPlayModeQaTests.cs` (`08..12` captures), `sim-combat-ttk-boss-death-phase2.json` | `T07` | Full unfiltered EditMode + PlayMode + Visual QA + `ags simulate combat-ttk` + 4-Step Hash Lock |

### Positive + Negative Control Matrix (`feature-map.json`)
- **Encounter Handoff & Flask Economy:** **(+)** `2/2` starting flasks, `[F]`/`[Q]` full-HP drink, `I3_HealingChest` refills flasks, `FlaskCapacityPickup` grants `3/3` full, Phase 1 defeat -> `FakeVictoryLure` -> Vitality Remnant grants `+2` flasks + `+30% MaxHP` -> crossing `x=+11.25u` runs Sequence E -> Phase 2 combat -> Sequence F unlocks `DAExit` -> `CompleteRun()`. **(-)** Reaching `x=21.2u` during `FakeVictoryLure` NEVER completes run (`DAExit` disabled); drinking at full HP or opening `I3_HealingChest` with full flasks never wastes charges; duplicate lethal hits never double-fire `PhaseCompleted`.
- **Phase 1 Parity:** **(+)** `_phases.Count == 1` & `Immediate` pass `342/342` EditMode + `21/21` PlayMode untouched. **(-)** Zero 10th ref in `BossDeath.asmdef`; zero `BypassInvulnerability` in Phase 2.
- **AI, Pools & Audio:** **(+)** 10k-tick zero back-to-back repeat, Rhythm Pair breath `>= 0.35s`, `0 B/frame` steady-state GC, `72/72` audio `0 FAIL`, `0` SRP Batcher warnings. **(-)** 3rd stun in `10s` does NOT reset window; `AbortAndCleanup()` while `IsMenuPaused` NEVER unpauses `Time.timeScale`; unrouted `AudioSource` or `LegacyRuntime.ttf` fails wiring tests.
