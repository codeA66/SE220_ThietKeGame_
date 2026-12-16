# Camera System & Cutscene Sandbox Specification (`SE220_ThietKeGame_`)

**Primary Implementation:** [CameraFollow2D.cs](../../Assets/_Project/Features/CameraSystem/Scripts/CameraFollow2D.cs), [ChamberFramingSequence.cs](../../Assets/_Project/Features/NhaGiamGiengChuong/Scripts/VaultA/ChamberFramingSequence.cs), and `BossDeath/Scripts/Cinematics/*`.  
**Authority:** Locked to `.ags/rules/animation-3cs.md`.

---

## 1. Gameplay Follow Camera (`CameraFollow2D`)

| Parameter | Default / Target | Behavior & Comfort Guarantee |
| :--- | :---: | :--- |
| **Baseline Orthographic Size** | `7.0 u` (`14.0 u` vertical × `24.89 u` horizontal @ 16:9) | Unified baseline across Stage 1 (`NhaGiamGiengChuong`) and Stage 3 (`DeathArena`); Stage 2 (`Main_Level`) uses tighter gothic corridor framing (`5.5 u`) — future balance passes should align transitions via smooth ortho damping rather than hard jumps. |
| **Target Framing Offset** | `(0.0, +1.5) u` | Lifts horizon above feet pivot so ceiling hazards and enemy telegraphs stay readable. |
| **Horizontal Deadzone** | `±1.0 u` | Absorbs micro-adjustments and turn-in-place attacks without jitter. |
| **Horizontal Look-Ahead** | `±1.5 u` (`smoothTime = 0.40s`, speed threshold `0.5 u/s`) | Opens sightlines ahead of sprints and bow/archer engagement ranges (`10.5 u`). |
| **Platformer Ground-Latch Y** | `_enableGroundLatchY = true`, `_airborneFollowThresholdY = 3.2 u`, `_groundedSpeedThresholdY = 0.08 u/s`, `_groundedSettleTime = 0.06s` | Routine single jumps (`2.85–3.0 u`) stay within `3.2 u` threshold, holding camera Y steady with **zero vertical jump-jerk**. Landing on a new ledge latches the new floor smoothly; deep falls or double-jump climbs (`> 3.2 u`) unlatch immediately so the player never leaves frame. |
| **Follow Smoothing** | `_smoothTime = 0.15s` (`Vector3.SmoothDamp`) | Responsive without harsh snapping; `SnapToTarget()` clears velocity on room/portal warps. |
| **Shake & Directional Punch** | Unscaled time (runs through `HitStop`); linear shake decay, quadratic punch decay | **Accessibility:** `CameraFollow2D.ScreenShakeScale` (`[0.0..1.0]`, default `1.0`) multiplies both `ShakeOffset()` and `PunchOffset()`. |
| **Parallax Sync Order** | `ParallaxLayer2D` runs strictly after `CameraFollow2D` | Snaps to `1/24 PPU` grid on `24 PPU` Prison backdrops to eliminate sub-pixel shimmer. |

---

## 2. Stage Bounds Matrix

| Scene / Zone | Camera Bounds (`Rect(x, y, w, h)`) | Focus Ortho Overrides |
| :--- | :--- | :--- |
| **Stage 1 Main Map (`NhaGiamGiengChuong`)** | `Rect(-104, -20, 340, 86)` | Default `7.0 u` |
| **Stage 1 `Room_VaultA` Sanctuary** | `Rect(176, 27, 28, 24)` | Framing sequence focus `(191.5, 37.2)` @ `orthoSize = 5.2 u` (`smooth = 1.5s`, return `0.9s`) |
| **Stage 3 `DeathArena`** | Arena-clamped bounds (`FloorY = 0.0`) | Intro / Defeat framing overrides via `BeginFocusOverride(...)` with `0.45s` / `1.0s` smooth gameplay handoff |

---

## 3. Cutscene Sandbox Contract (Mandatory Across All Sequences)

Every scripted sequence (`ChamberFramingSequence`, `EnterDeathArenaSequence`, `EnterRoomDeathBossSequence`, `ExitToAdeleSequence`, `DeathDefeatState`) enforces the following non-negotiable invariants:

1. **Unscaled & Pause-Safe Waits:** Sequence timers advance on `Time.unscaledDeltaTime` (gating physics waits cleanly while `Time.timeScale == 0`) so hit-stop or pause never deadlocks a cutscene.
2. **Hold-to-Skip (`0.6s`) + Atomic End-State Snap:** Holding `PlayerInputReader.IsSkipHeld` for `0.6s` immediately snaps player position, camera focus/ortho (`EndFocusOverride(0f)` + `SnapToTarget()`), letterbox (`0f`), and target audio level to the exact post-cutscene state.
3. **`try / finally` Restoration Guarantee:** Even if the sequence is skipped, interrupted by `OnDisable`, or ended by `LevelRunController.Finished`, `finally` unconditionally restores:
   - Letterbox to `0f`
   - Camera focus override off (`EndFocusOverride(0f)`)
   - `MinimapHud.SetSequenceBlocked(false)` (hiding the minimap during letterbox via `SetSequenceBlocked(true)` on entry)
   - Gameplay HUD visibility (when run is active)
   - `PlayerController.RestorePlayerControlAndPhysics()`
4. **Post-Cutscene Grace Ordering:** `PlayerController.GrantBriefInvulnerability(0.5f)` is invoked **strictly after** `RestorePlayerControlAndPhysics()` (which clears prior invulnerability timers), guaranteeing `0.5s` of spawn/exit protection without leaking invulnerability across state transitions.
