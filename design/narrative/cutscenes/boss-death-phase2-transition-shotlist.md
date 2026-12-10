# Cutscene Shotlist & Sandbox Contract: Boss Death — Phase 2 "False Victory" Awakening

> **AGS v4.0 Cutscene Director Spec** (`ags-world` `cutscene-director` + `camera-system`)  
> **Status:** `Draft — Ready for Director Panel Review (Pre-Phase 2 Branch)`  
> **Owner:** `art-ux-director` (`cinematic-director`) + `game-designer` (`camera-designer`)  
> **Review Gates:** `LD-LEVEL-FLOW` (`creative-director`), `AD-CONCEPT-VISUAL` (`art-ux-director`), `TD-FEASIBILITY` (`technical-director`)  
> **Continuity Anchor:** Picks up **directly** from the end of Phase 1 `DeathDefeatState` (`design/narrative/cutscenes/boss-death-shotlist.md` Sequence D), where Death's scorched corpse lies visibly on `FloorY` near `BossSpot`, arena walls are retracted, and `BossDoor` stands open.

---

## 1. Spatial Setup & Trigger Geometry (`DeathArena.unity` Verified Coordinates)

- **Arena Span (`hero = 1u`, verified in `BossDeathSceneBuilder.cs:1502-1506`):** `ArenaLeftX = -12.75u`, `BossSpotX = 0.0u` (corpse resting at `(BossSpotX, FloorY = 0.0u)`), `ArenaRightX = +12.75u`, `RightArenaWallX = +13.5u`, `BossDoorX = +16.5u`, `DAExitX = +21.2u`, `CeilingY = +15.0u`.
- **`Phase2AmbushTrigger` Placement (Zero Hero Pinch & Unjumpable):**
  - Trigger box centered at **`x = +11.25u`** (`2.25u` strictly **inside** `RightArenaWall` at `+13.5u` so slamming `RightArenaWall` + `BossDoor` NEVER pinches or clips the Hero outside the combat arena!), width `2.5u`, **full ceiling height `15.0u` (`y = [0.0, 15.0]`)** so the Hero cannot jump over it even from `WoodenPlatformTopY = 3.75u` + `5.6u` double-jump!
  - Armed **strictly** when `BossEncounterController` has `_phases.Count >= 2` and Phase 1 enters `AwaitingPhase2Ambush` (after `DeathDefeatState` completes and control/HUD return to Player for the 3–6s playable false-victory walk).
  - While `AwaitingPhase2Ambush` is active:
    - `UnlockFakeVictoryDoor()` opens `_leftArenaWall`, `_rightArenaWall`, and `_bossDoorWall`/`_bossDoorVisual` (convincing false victory!).
    - `DAExit` `LevelExitTrigger` collider remains **disabled** as a hard safety belt so even a speed-glitch cannot prematurely trigger run victory before Phase 2.
    - Boss corpse remains rendered on `FloorY` (`IsBossCorpseOnGround == true`) with faint slow-rising embers (`3/s`) and subtle low-intensity flickering rim (`0.35`, `<= 1.2 Hz`) — a diegetic foreshadowing tell for observant players.

---

## 2. Cutscene Sandbox Contract (Zero Softlock / Zero Mid-Cutscene Death)

- [ ] **Enter (`Phase2AmbushTrigger` hit):**
  - `PlayerController.EnterTransitionLock()` (invulnerable, zero horizontal velocity, grounded snap, gameplay inputs disabled while keeping Pause + `IsSkipHeld`).
  - `ClearStrayProjectiles()` removes any lingering player arrows.
  - `DarkFantasyHud.SetVisible(false)` and `MinimapHud.SetSequenceBlocked(true)`.
  - `BossCinematicLetterboxOverlay.Show(0.22f, showSkipPrompt: true)` (faster snappy slam than Phase 1 intro to emphasize the ambush shock!).
  - Active post-Phase-1 ambience ducks immediately to silence (`0.18s` unscaled) for dramatic dread beat.
- [ ] **Playback:**
  - **Pause-Safe Unscaled Clock:** 100% `BossUnscaledWait` (`Time.unscaledDeltaTime`, frozen when `HitStop.IsMenuPaused == true`; strictly zero `Awaitable.WaitForSecondsAsync`).
  - **Hold-to-Skip (`0.6s`):** Standard live progress pill (`"Giữ [E] / [Space] để bỏ qua"`, `crimson_pro_regular.ttf` >= 18px) wired to `PlayerInputReader.IsSkipHeld`.
  - **Photosensitivity Cap (`WCAG 2.3.1`):** All full-screen flash pulses routed exclusively through `BossScreenFlashOverlay.TryPulse` (`>= 0.34s` interval, strictly `<= 2.94 Hz`; maximum 2 flashes in the entire 5.8s cutscene: Beat E3 ignition + Beat E4 metamorphosis burst).
- [ ] **Exit / Skip (`finally` Atomic Cleanup Guard):**
  - Atomic snap of: `BossDoor` & `LeftArenaWall` & `RightArenaWall` **CLOSED**, Phase 1 corpse hidden/deactivated, Phase 2 Boss (`_phases[1]`) positioned at `BossSpot + (0, 2.8u)` facing Hero (`+1` if Hero is right of `BossSpot`, locking 180-deg axis cleanly!), cathedral sky & lighting snapped to Phase 2 Eclipse state, `BossHealthBarHud` bound to `_phases[1]` & visible, Phase 2 music loop started cleanly via hardware DSP clock, letterbox `0f`, non-menu `HitStop` cleared (`Time.timeScale = 1f`), `CameraFollow2D.EndFocusOverride(...)`, `DarkFantasyHud.SetVisible(true)`, `MinimapHud.SetSequenceBlocked(false)`, `PlayerController.RestorePlayerControlAndPhysics()`, and **`0.5s` unscaled post-cutscene grace invulnerability**.

---

## 3. Timecoded Shot Breakdown (`Sequence E: Phase2AwakeningSequence`, Total `~5.80s`)

> **180-Degree Axis Note:** Because the Hero walked right toward `BossDoor` (`x ≈ +10.2u`) past the corpse (`x ≈ 0.0u`), the framing naturally establishes **Boss Corpse Left (`-X`, facing right `+1`) vs Hero Right (`+X`, facing left `-1`)** and holds that axis cleanly through the entire sequence into combat handoff!

| Shot # | Timecode | Duration | Framing | Camera Move (`SmoothDamp`) | Subject / Action | Lighting / VFX Cue | Audio Cue |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- | :--- |
| **E1: The Slam Trap** | `0.00–0.70s` | `0.70s` | Medium-Tight on Hero + `RightArenaWall` & `BossDoor` | Snap-tighten (`0.22s`, `0.90x` ortho) + heavy `Punch(Vector2.left, 0.44, 0.24s)` + shake (`0.38`, `0.30s`) | Hero halts cleanly inside arena at `x <= +11.25u`; **`RightArenaWall` (`+13.5u`) & `BossDoor` (`+16.5u`) SLAM shut** directly ahead (`LeftArenaWall` closes off-screen); `0.28s` later Hero snaps facing left (`-1`) back toward the altar. | Letterbox slams in (`0.22s`); `WallSlamDust` + iron spark burst at `RightArenaWall` & `BossDoor`; warm exit beacon snuffs out abruptly (`intensity -> 0`). | Heavy iron slam (`ArenaWallCloseSfx` pitched `-8%`) + deep cathedral bell toll; ambience drops to dead vacuum. |
| **E2: The Pan of Dread** | `0.70–1.95s` | `1.25s` | Tracking Wide -> Medium on Corpse | Smooth deliberate glide (`1.15s`, `0.96x` ortho) from Hero (`+11.25u`) left across empty flagstones to fallen corpse at `(0, 0.0u)` | Camera crosses silent, ember-drifting arena floor and settles onto Death's motionless, scorched cloak lying on the stone. | Grounded dust motes freeze/slow; corpse's dim residual rim ember (`0.35`) gives 2 eerie slow thumps (`1.1 Hz`). | Low sub-bass heartbeat pulse (`42 Hz` thump x2) + distant metallic scrape. |
| **E3: Levitation & Awakening** | `1.95–3.65s` | `1.70s` | Medium-Low Rising Track | Track rising corpse (`0.30s` smooth) while slowly pulling in (`0.96x -> 0.86x` ortho) + rising tremor (`0.06 -> 0.16`) | Corpse **snaps violently with crimson-gold energy**, cracks ignite beneath it on `FloorY`, and **the body slowly levitates upward** (`FloorY -> BossSpot + (0, 2.8u)`, cubic ease-in-out) with cloak tendrils whipping downward. | 1st photosafe flash (`alpha 0.34`, crimson-cyan); `BossRimLight` shifts `#7EEFFF -> #FF3B5C` (`intensity 0.35 -> 2.2`); additive ground rift + spiraling embers rise from flagstones. | Reversed spectral inhale swell + rising bowed-cello screech + crackling storm arcs. |
| **E4: Shape-Shift Metamorphosis** | `3.65–5.25s` | `1.60s` | Heroic Center Stinger | Dramatic impact punch-out (`0.86x -> 0.94x` ortho) + `HitStop.Slow(0.18s, 0.30x)` + heavy shake (`0.46`, `0.40s`) | At apex (`y = 2.8u`), Phase 1 shell shatters into dark-violet ash -> **Phase 2 Form materializes** in full new silhouette, unleashing a cathedral-shaking roar; **Phase 2 Title Card** reveals (`0.20s` in, `0.85s` hold, `0.20s` out); `BossHealthBarHud` fills crimson-gold (`0 -> 100%` over `0.45s`). | 2nd photosafe flash (`alpha 0.68`, eclipse crimson-white, `>= 1.6s` after Beat E3); cathedral sky vortex accelerates (`1.8x` spin) & shifts tint to Blood-Eclipse; `BurstCloakWisps(36)` + `DeathDefeatLightningFx` radial surge. | Explosive thunder-roar stinger + **DSP-scheduled Phase 2 Battle Music** drops on the exact impact frame! |
| **E5: Combat Handoff** | `5.25–5.80s` | `0.55s` | Return to Gameplay | `EndFocusOverride(0.45f)` smooth glide back to Hero (`0.0s` snap if skipped) | Letterbox glides out (`0.30s`), `SkipPrompt` hides, `DarkFantasyHud` restores, Hero unlocks facing Boss (`-1`) with `0.5s` grace invulnerability; `_phases[1].BeginCombat()` starts immediately. | Arena fully settled in Phase 2 Eclipse color grade; full actor-to-background value separation locked (`>= 0.25` focal luma delta). | Phase 2 music hits full combat percussion groove. |

---

## 4. Atomic Skip End-State (`ApplySnapToPhase2Combat`)

If the player holds `[E]` or `[Space]` for `0.6s` at any beat (`E1`–`E5`), the sequence MUST snap atomically in a single frame:
1. `LeftArenaWall`, `RightArenaWall`, `BossDoor` all **Closed** (`SlideProgress == 1.0`, solid colliders enabled).
2. Phase 1 corpse visual disabled; Phase 2 Boss root active & visible at `(BossSpotX, FloorY + 2.8u)` facing Hero.
3. Cathedral sky/lighting snapped to Phase 2 Eclipse grade; `BossCinematicLetterboxOverlay` alpha `0`, `BossTitleCard` alpha `0`, flash/lightning cleared.
4. `BossHealthBarHud` bound to `_phases[1]` (`100%` HP, visible); `DarkFantasyHud` visible; `MinimapHud` unblocked.
5. Phase 2 combat music loop playing cleanly (intro skipped without overlap); `Time.timeScale == 1.0`; `CameraFollow2D.EndFocusOverride(0f)` + `SnapToTarget()`.
6. Hero unlocked at ambush position facing `-1` toward Boss with `0.5s` unscaled grace invulnerability; `_phases[1].BeginCombat()` active.
