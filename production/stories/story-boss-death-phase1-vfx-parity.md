# Story: Boss Death Phase 1 — Visual & VFX Parity Fix (Original Dead Cells Alignment)

- **Status:** In Progress — Merged onto `plan/new-boss-death` & Deep-Reviewed (Checkpoint #2 Playtest Pending `Accept`)
- **Worktree:** `D:/thietkegame` (merged from `D:/thietkegame/.fortress-workspaces/boss-death-phase1-vfx-fix`)
- **Branch:** `plan/new-boss-death` (merged `fix/boss-death-phase1-vfx-parity` @ `fb3cf8f5` + `feat/boss-death-phase2` @ `67e9a7b0` + OST V4 stems; backup preserved at `backup/plan-new-boss-death-pre-merge-33c46179`)
- **Authorization:** User explicitly authorized worktree creation and full visual/VFX parity remediation via `/goal` + `/swarm`.
- **Ground Truth References:**
  - Decompiled Dead Cells source: `D:\decompile\DeadCellsDecomp\deadcells\src\game` (`scratch/original_death_vfx_spec.md`)
  - Reference video (`ERiPMOFptKI`): 16 verified keyframes (`scratch/video_ref_lookdev.md`)
  - Unity forensic audit: 23 ranked defects (`scratch/unity_phase1_vfx_audit.md`, `scratch/unity_phase1_contracts_and_pivots.md`)

## Scope (Defect Remediation Checklist)
1. **Shaders & Blend Parity:** Extend `MobFleshSwapLit2D.shader` with `#FF00FF` -> `#FFFFFF` inner + `#1300FF` HDR outer GlowKey bloom; add `BossDeathFxAlpha2D.shader` (`Mat_BossDeath_FxAlpha.mat`) for Alpha-blended + GlowKey `FxAdele` attack FX preserving pitch-black `#07040C` void crescents; add URP 2D `Mat_BossDeath_Particle2D.mat`; quantize & recolor `GroundMist2D.shader` (`Mat_GroundMist_DeathArena.mat`) to chartreuse-lime `#CDEE1A` with smooth bottom fade and `UltiDarkness` sync fade; register `BossDeathFxAlpha2D` in `PrewarmShaders.shadervariants`.
2. **Pivot, Flip, Timing & Lifecycle:** Anchor all FootY-pivoted `FxAdele` VFX to `FootWorldPosition`; fix `FXAtkDrain_end` `flipX` + follow + abort cleanup; split `FXAtkExplosion` (`0007..0033` charge at `2x` vs `0034..0045` translucent shockwave detonation); fix `SoulShot` double-flip muzzle; add `PooledVfx` handle/monotonic `PlaybackToken`/attach/velocity/loop/unscaled API and `VfxSpawner.ReleaseAllActive()`; make `ScytheComboSwing` follow Boss; replace blinking 3x overlapping `BigScythePreshotBeam` with ground-anchored 3 looping preshot bubbles + cascading `1.0/0.6/0.3` bursts + single framed vertical gradient column (preserving normal exit playback) + `DownEndFollowThrough`/`UpEndFollowThrough` + official `BigScytheDeleteDown/Up`; make `SoulScatter`/`BoneWisp` fly head-first (`flipX: true`); replace `InterphaseScream` placeholder with 8 staggered expanding `160x160` crisp additive rings; fix `HitStop.Slow(0.25f, 0.1f)`.
3. **Animator State Machine:** Add exit-time transitions in `Boss_Death.controller` with unified `m_Speed = 1` (single speed authority in `DeathAnimatorBridge.PlayState`); eliminate same-frame clobbering of `*_end` / `*_deleteSythe` in `ActionSelectState`; drive `walk`/`walkBack`/`walk_flipSide` locomotion.
4. **Sub-Entities & Arena Parity:** Unparent `BossSubEntityPools` to scene root; remove double-spin `Transform.Rotate` on `Death_Scythe` & `Death_Sickle`; add `FXAtkCharge_Faux` backing aura on `Death_Scythe` & `#476283` break burst on `Death_Sickle`; eliminate `SoulOrb` geometric purple ring & `DeathChain` triple-additive player blowout + fix double-ticked pulses & right-side `flipY`; move `UltiDarknessBackdrop` to `Actors -20` & swap `ChestVortexHalo` to subtle pixel `fxStar`; restore visibility of all 6 `DeathArena_*FX` spectral sky layers; clamp `DAExit_PortalHalo`; restyle `DeathDefeatLightningFx` to 32-PPU pixel-stepped electric-violet staircase + anchor `fx_adeleDeath` to `FootWorldPosition`; fix `SetBossCorpseOnGround` (`CorpseVisualLocalOffsetY = +0.50f`, `sortingOrder = 10`, zero `-82°` hack, Phase 2 hooks preserved); add `DeathArenaWall` retract animation.
5. **Dual Verification:** Refresh EditMode & PlayMode tests + 11 live GPU PlayMode PNG captures (verified against original video keyframes), `media check all` 0 FAIL, independent code & visual review.

## Verified Evidence (2026-12-16)
- **Batch Rebuild (`ApplyPhase1PlaytestPolishFromCli`):** Exit `0`, `0` CS errors, `0` shader/SRP warnings, `0` exceptions, `7/7` skill `_sfxCharge` wired, `0` broken `m_Script` (`Logs/vfx-parity-rebuild-v2.log`).
- **Full UNFILTERED EditMode:** **351/351 PASS** (`0` failed, `0` skipped, `0` inconclusive, `0` CS/shader/SRP warnings; BossDeath filtered: **82/82 PASS**) (`Logs/vfx-parity-editmode-full.xml`).
- **Full UNFILTERED PlayMode (GPU D3D12 `NVIDIA GeForce RTX 2050`):** **21/21 PASS** (`0` failed, `0` skipped, `0` inconclusive, `0` CS/shader/SRP warnings, `0` asserts/exceptions; BossDeath filtered: **3/3 PASS**) (`Logs/vfx-parity-playmode-full.xml`).
- **AGS Media Gate (`media check all`):** **0 FAIL** (`6,512` checks: `6,460 PASS`, `52 WARN`, `0 FAIL`; `shader: 14/14 PASS`, `audio: 42/42 PASS`, `font: 3/3 PASS`, `contact_sheet: 5/5 PASS`; BossDeath QA PNGs: `10 PASS`, `1 WARN` expected dark-mode blackout on `03_soul_ultimate_chains.png`, `0 FAIL`; `media_hash: 565e349898420e570319a18c3c2f3df19ec2fa6d14f2fb01e1e92566c2c8674c`).
- **Independent Reviews:**
  - `code-verifier`: **APPROVE** (`0` P0/P1 open, `13/13` shaders lint PASS, zero combat/hitbox/balance regressions, main checkout `D:/thietkegame` 100% clean).
  - `video-ref` (`VC-VISUAL-QA` / `LF-LOOKDEV-JUICE`): **PASS (11/11)** fresh 1280x720 GPU captures (`01_da_entrance.png` .. `11_vfx_sickles_and_scream.png`, `0` P0, `0` P1, `0` `#FF00FF` chroma-key leaks).

## Playtest & Game Feel Tuning Card (Checkpoint #2)
- **Scene to open:** `Assets/_Project/Scenes/DeathArena.unity` (or full flow from `Assets/_Project/Scenes/Main_Level.unity` Exit Door).
- **Controls:** Move `A/D`, Jump `Space`, Roll `Shift`, Melee `J` / LMB, Bow `K` / RMB.
- **Visual Parity Checklist:**
  1. Arena entrance: pixel-snapped chartreuse `Mist_ArenaFloor` (smooth bottom fade) + 6 `DeathArena_*FX` emerald spectral sky layers + matte idle Death with `#1300FF` GlowKey eyes/scythe and zero `#FF00FF` leaks.
  2. Big Scythe Sweep & Combo/Throw: opaque `#07040C` void crescents + razor `#FFFFFF` arcs + `#1300FF` GlowKey rims + ground preshot spikes + thrown scythe `FXAtkCharge_Faux` backing disk.
  3. Soul Blast & Soul Shot: translucent shockwave (Death clearly readable inside), head-first flying `SoulScatter` ghosts, crisp `HomingSoul` skulls with `#0077FF` cyan trails.
  4. Stage Scream & Sickles: crisp S-shaped sickles + razor-thin `160x160` concentric white/mint-cyan scream rings.
  5. Soul Ultimate: `UltiDarknessBackdrop` darkens sky/floor/ribcages and fades ground mist; subtle violet pixel `fxStar` chest cue; 6 tangential `SoulOrb`s; readable Hero inside `Death_Chain` grab.
  6. Defeat & Corpse: 32-PPU pixel-stepped electric-violet lightning + dripping `fx_adeleDeath` skull anchored at `FootWorldPosition`, settling into `death_loop` resting cleanly on `FloorY` above grass with `DAExit_PortalHalo` clamped inside exit arch.
- **Live Tuning Knobs:** `Assets/_Project/Features/BossDeath/Data/BossDeathData.asset`, `Mat_BossDeath_FxAlpha.mat` (`_GlowKeyThreshold`, `_WhiteHdrBoost`), `Mat_GroundMist_DeathArena.mat`, `DeathContext.CorpseVisualLocalOffsetY`.
