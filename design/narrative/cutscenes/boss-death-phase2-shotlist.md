# Cutscene Shotlist, Camera & HUD Spec: Boss Death — Phase 2 ("The False Triumph" & "True Disintegration")

> **AGS v4.0 Cutscene, Narrative & Camera Specification** (`ags-world` `cutscene-director` + `camera-system` + `narrative-voice`)  
> **Council:** `narrative-director` + `cinematic-director` + `camera-designer`  
> **Master GDD:** [boss-death-phase2.md](../../gdd/boss-death-phase2.md) · **Phase 1 Continuity Anchor:** [boss-death-shotlist.md](boss-death-shotlist.md) (Sequence D Beat `D5`)

---

## 1. Kishotenketsu Dramatic Arc & Ludonarrative Symmetry

**Core Thesis:** Phase 1 teaches the player that the cathedral's sky-lightning killed Death. Phase 2 shatters that expectation by weaponizing the victory walk itself — turning the lightning bolt that *felled* Death into the Storm-Core he *wears as a crown*, and paying it off in True Defeat when that stolen storm overloads and shatters the crown so the cathedral sky finally opens to cold dawn/moonbreak.

| Act | Beat & Duration | Player Agency | Diegetic Tells & Continuity |
| :--- | :--- | :--- | :--- |
| **Ki (False Relief)** | Post-Phase 1 Walk (`3.0–6.0s` playable after `DeathDefeatState`) | Full control; `LeftArenaWall`, `RightArenaWall`, `BossDoor` open; `DarkFantasyHud` visible; `BossHealthBarHud` hidden; `DAExit` collider **disabled**. | Scorched corpse rests at `(4.50, 0.55)` (`IsBossCorpseOnGround == true`, `3/s` wisps) and sheds the Teal-Gold **Spectral Vitality Remnant** (**up to `+2` Health Flask charges + `+30% MaxHP` heal** + Bow arrow recall). As Hero crosses `x > +6.0u`, corpse rim gives 1 faint `0.15s` static flicker (`0.35 -> 0.65 -> 0.35`) without locking control. |
| **Sho (Betrayal)** | Sequence E `E1–E2` (`0.00–1.55s`) | Crosses `Phase2AmbushTrigger` (`x = +11.25u`, safely inside `RightArenaWall` at `+13.50u`). Control locks cleanly (zero pinch). | `BossDoor` (`+16.5u`) and `RightArenaWall` (`+13.5u`) slam shut in front of Hero; amber exit light cuts off; camera whip-drags left back onto the fallen corpse. |
| **Ten (Awakening)** | Sequence E `E3–E7` (`1.55–6.00s`) | Locked in 2.35:1 widescreen letterbox (`0.6s` Hold-to-Skip active). | Corpse levitates `(4.50, 0.55) -> (3.50, 4.20)`, dissolves Phase 1 shell (`0->1`), catches a zenith bolt into its ribcage, shape-shifts into **Storm-Crowned Eclipse Reaper**, refills `BossHealthBarHud` `0->100%` in crimson-gold, and launches `150 BPM` music. |
| **Ten-2 (Overdrive)** | Mid-Fight Stage 2B (`45% HP`, `0.95s` live beat) | Full player control retained (`0.0s` input lock). | Non-damaging `3.0u` pushback, `SkyRig` `1.80x -> 2.30x`, Stage 2B music stem enters on next beat, 1 terse diegetic caption fires. |
| **Ketsu (True End)** | Sequence F `F1–F6` (`7.00s`) | Locked in 2.35:1 letterbox (`0.6s` Hold-to-Skip) -> returns control to walk through real `DAExit` -> `RunSession.CompleteRun()`. | **Zero corpse remains:** Boss dissolves upward into golden ash; cracked **Storm-Crown** drops to `FloorY`, bounces, splits, and crumbles; sky vortex slows (`0.05x`) and parts into moonbreak shafts; real `BossDoor` + `DAExit` unlock with True Victory Fanfare. |

---

## 2. Sequence E: `Phase2AwakeningSequence` (`6.00s` Exact Shotlist)

### Spatial Setup & 180-Degree Axis Lock (`DeathArena.unity`)
- **Verified Coordinates (`BossDeathSceneBuilder.cs:39-43, 1741-1763`):** `ArenaLeftX = -12.75u`, `ArenaRightX = +12.75u`, `FloorY = 0.00u`, `CeilingY = +15.00u`, `RightArenaWall = +13.50u`, `BossDoor = +16.50u`, `DAExit = (21.20, 1.75)`, `baseOrtho = 7.0u`.
- **`Phase2AmbushTrigger`:** Center `(11.25, 7.50)`, `BoxCollider2D` size `2.50u × 15.00u` (`X ∈ [+10.00, +12.50]`, `Y ∈ [0.00, 15.00]` — unjumpable even with `3.75u` platform + `5.6u` double jump, plus `Update()` sweep fallback `heroX >= 10.50u`). Clamps Hero X `<= +11.60u` before `RightArenaWall` (`+13.50u`) closes (zero pinch!).
- **180-Degree Axis Lock:** **Boss Left (`+4.50u -> +3.50u`, facing `+1`)** vs **Hero Right (`<= +11.60u`, facing `-1`)** — separation `~7.75u`, both actors cleanly framed inside one `7.0u` ortho viewport.

### Timecoded Shotlist (`0.00s – 6.00s`, Pause-Safe Unscaled Clock)

| Shot | Timecode | Framing | Camera Move (`CameraFollow2D`) | Subject / Action | Lighting / VFX Cue | Audio Cue |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- |
| **`E1`** | `0.00–0.65s` | Tight Trap Slam | `BeginFocusOverride((12.40, 2.20), 0.18s, 0.90x [6.30u])`; `Punch(left, 0.34, 0.22s)` + `Shake(0.32, 0.28s)` `@0.05s` | Auto-collect Vitality Remnant (`+2` flasks & `+30% MaxHP`) + arrow recall if missed; clamp Hero `x <= 11.60u`. **`BossDoor` & `RightArenaWall` slam shut** (`LeftArenaWall` locks behind). Letterbox slides in (`0.35s`, `10.5%` H + `#B08A40` trim); `SkipPrompt` active. | `WallSlamDust` at `+13.5u`; amber `DAExit` light cut off; `DarkFantasyHud` hides; `MinimapHud.SetSequenceBlocked(true)`. | Hard ambience cut (`0.08s`) -> `sfx_boss2_door_slam_01.wav` + `vo_boss2_ambush_mock_01.wav` (`VO` bus). |
| **`E2`** | `0.65–1.55s` | Whip-Drag Reveal | `BeginFocusOverride((4.50, 1.85), 0.42s, 0.88x [6.16u])`; dread tremor `Shake(0.08, 0.30s)` `@1.25s` | Hero snaps facing `-1` toward altar as camera **whip-drags left** onto scorched corpse `(4.50, 0.55)`. Corpse twitches (`-82° -> -68°`), ash pulls inward. | `BossCoreLight` wakes `#D9A74A` (`0.25->0.55`); `BossRimLight` shifts `#9D78FF -> #D9A74A` (`1.40`); `amb_boss2_eclipse_storm_01` enters. | `sfx_boss2_corpse_levitate_01.wav` + `sfx_boss2_heartbeat_riser_01.wav` (`80 -> 150 BPM`). |
| **`E3`** | `1.55–2.75s` | Vertical Levitation | `BeginFocusOverride((4.00, 3.30), 0.55s, 0.92x [6.44u])`; rising tremor `0.10 -> 0.16` | Corpse **levitates off `FloorY`** (`(4.50, 0.55) -> (3.50, 4.20)`, cubic ease-in-out), unrolling upright (`facing = +1`), Phase 1 shell dissolves (`_DissolveAmount 0 -> 1`). | 6 `Brasero_*` sconces sweep `#4AD4FF -> #F69F00` L->R (`0.9s`); `SkyRig` accelerates `0.55x -> 1.80x`; `BossArenaContactShadow` re-enables `#D9A74A` rim. | Heartbeat riser peaks and cuts to **120 ms dead-air vacuum** right before `E4`. |
| **`E4`** | `2.75–3.65s` | **Metamorphosis Strike (Climax)** | `BeginFocusOverride((3.50, 4.10), 0.16s, 0.84x [5.88u])`; `HitStop.Slow(0.28s, 0.25x)` `@2.85s`; `Punch(down, 0.38)` + `Shake(0.42, 0.38s)` | Sky-vortex fires a zenith storm bolt (`StormLightningArc2D` + `DeathDefeatLightningFx`) directly into Boss's chest. Boss **swallows the lightning and shape-shifts** `@3.00s` (Phase 2 materializes `_DissolveAmount 1 -> 0` with 5-prong Storm Crown, ribcage core & Voltaic Scythe). | **Sole photosafe flash** (`BossScreenFlashOverlay.TryPulse(#FFDB59, 0.24s, 0.52f)` `@2.85s`); `Vfx_P2_DissolveAsh` (`16`); `StrikeLight` `3.4 -> 0`. | `sfx_boss2_eclipse_drop_01.wav` + `vo_boss2_awakening_roar_01.wav` (`VO`) + **Hardware DSP `PlayScheduled` `mus_boss2_eclipse_intro_01.ogg`** (`6.400s` -> `loop_01.ogg` + silent `overdrive_stem_01.ogg`). |
| **`E5`** | `3.65–5.05s` | **Title & Eclipse Refill** | `BeginFocusOverride((5.80, 3.60), 0.50s, 1.02x [7.14u])` framing **both** Boss (`+3.50`) and Hero (`+11.25`) | Boss settles into `"p2_idle"` (`facing = +1`). **`BossTitleCard`** (`DEATH, STORM-CROWNED` / `Tử Thần — Vương Miện Lôi Thực`) reveals (`0.20s` in / `0.90s` hold / `0.20s` out). `@3.95s` **`BossHealthBarHud` animates `0% -> 100%` crimson-gold refill over `0.85s`**. | `BossRimLight` locks Stage 2A `#D12F3F` (`I=1.35`); `SkyRig` locks `1.80x` Blood-Eclipse wine; metallic sheen sweeps health bar `@4.80s`. | `mus_boss2_eclipse_intro_01.ogg` building toward downbeat; `SFX_UI` refill shimmer. |
| **`E6`** | `5.05–5.55s` | Duel Standoff | Hold `1.02x` (`0.25s`), start `EndFocusOverride(0.45f)` `@5.30s` | Boss lowers Voltaic Scythe into combat stance; Hero poised facing `-1`. | Letterbox retracts (`Hide(0.30f)` `@5.25s`); `SkipPrompt` hides immediately. | Music drops into full `150 BPM` main groove. |
| **`E7`** | `5.55–6.00s` | Gameplay Handoff | `EndFocusOverride(0.45f)` finishes (`ortho = 7.0u`) | `DarkFantasyHud.SetVisible(true)`, `MinimapHud.SetSequenceBlocked(false)`, `RestorePlayerControlAndPhysics()`, `GrantBriefInvulnerability(0.5f)`, `_phases[1].BeginCombat()`. | Full combat readability + `HurtboxCollider.enabled = true`. | Active Phase 2 mix. |

### Cutscene Sandbox Contract & Single-Frame `ApplySnapToPhase2Combat()` (On `0.6s` Skip)
- **Enter / Playback / `finally` Guard:** 100% `BossUnscaledWait` (pause-safe), `PlayerController.EnterTransitionLock()` + `ClearStrayProjectiles`, `Hold-to-Skip` (`0.6s`, `"Giữ [E] / [Space] để bỏ qua"`), `finally` unconditionally restores non-menu `HitStop`, HUD, `MinimapHud`, player physics, and `0.5s` grace invulnerability.
- **`ApplySnapToPhase2Combat()` Atomic State:**
  1. Hero clamped `x <= +11.60u` on `FloorY`, facing `-1`, Vitality Remnant (`+2` flasks & `+30% MaxHP`) + Bow arrows applied, physics restored + `0.5s` grace.
  2. Phase 1 corpse deactivated (`SetBossCorpseOnGround(false, FloorY)`); Phase 2 Boss active at `(3.50, 4.20)` facing `+1`, upright, `_DissolveAmount = 0`, `HurtboxCollider.enabled = true`, `p2_idle`, `BossRimLight` `#D12F3F` (`1.35`), `BossCoreLight` `#F69F00` (`1.25`).
  3. `LeftArenaWall`, `RightArenaWall`, `BossDoor` **Closed** (`SlideProgress == 1`, `animate: false`); `Phase2AmbushTrigger` & `DAExit` **Disabled**.
  4. `DeathArenaSkyRig` snapped to Stage 2A (`1.80x` Blood-Eclipse), 6 Braziers snapped to `#F69F00`, flash/lightning cleared.
  5. `BossCinematicLetterboxOverlay.ResetImmediate()`, `BossTitleCanvasGroup.alpha = 0`, `BossHealthBarHud.Bind(p2.Health, p2.DisplayName)` + `SetImmediateFill(1f)` + visible, `DarkFantasyHud` visible, `MinimapHud` unblocked.
  6. `ResetNonMenuHitStop()`, `CameraFollow2D.EndFocusOverride(0f)` + `SnapToTarget()`, VO/SFX one-shots stopped, Phase 2 music started `skipIntro: true` (`mus_boss2_eclipse_loop_01.ogg` + silent locked `overdrive_stem_01.ogg`).

---

## 3. Sequence F: `Phase2TrueDefeatSequence` (`7.00s` Exact Shotlist)

### Anti-Fakeout Visual Guarantee
1. **Zero corpse left on `FloorY`:** Storm-Core overloads from inside and dissolves Boss upward into golden ash (`BossMetamorphosisDissolve2D` `0 -> 1`).
2. **Fallen Storm-Crown Prop:** Only the iron crown falls to `(0.00, 0.00)`, bounces once, splits, and turns to ash.
3. **Sky Catharsis:** `DeathArenaSkyRig` decelerates `2.30x -> 0.05x` and shifts to cold moonbreak dawn (`#1D2E42` + moon rays), visibly unlocking `BossDoor` & `DAExit` with golden beacon.

| Shot | Timecode | Framing | Camera Move (`CameraFollow2D`) | Subject / Action | Lighting / VFX Cue | Audio Cue |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- |
| **`F1`** | `0.00–0.65s` | Lethal Core Fracture | `BeginFocusOverride(bossCenter, 0.25s, 0.86x [6.02u])`; `HitStop.Slow(0.35s, 0.20x)` + `Shake(0.36, 0.32s)` | Lethal intercept -> destroy all Phase 2 pools/shards, `EnterTransitionLock()`, hide `DarkFantasyHud` & `BossHealthBarHud`, slide letterbox in (`0.35s`, `SkipPrompt` active). Boss clutches cracking Storm-Core. | `BossCoreLight` spikes `2.6`; inward crack glow; `UltiDarkness` cleared. | Fade out Loop + Overdrive (`0.80s`); crystal-core fracture cue. |
| **`F2`** | `0.65–2.10s` | Altar Drift & Overload | Track Boss rising to `(0.00, 4.60)` while zooming out (`1.40s`, `1.08x [7.56u]`); rising tremor `0.08 -> 0.20` | Boss floats to altar center `(0.00, 4.60)`, arms thrown wide. `LeftArenaWall` & `RightArenaWall` retract open (`Open()`). | Radial crack beams flare; `SkyRig` whips `2.4x` then stutters; `CloakEmbers` max burst. | `vo_boss2_final_death_01.wav` (`VO` bus) + overload swell. |
| **`F3`** | `2.10–3.25s` | **True Upward Disintegration** | Hold `1.08x`; `@2.20s` `Punch(up, 0.36)` + `Shake(0.46, 0.45s)` + `HitStop.Slow(0.95s, 0.35x)` | **Storm-Core detonates outward `@2.20s`.** Boss dissolves completely upward (`_DissolveAmount 0 -> 1` bottom-up, `IsBossVisualHidden = true` by `2.95s` — **ZERO corpse!**). | **Sole photosafe flash** (`BossScreenFlashOverlay.TryPulse(#FFCC7A, 0.30s, 0.68f)` `@2.20s`); `Vfx_DeathP2_TrueShatter` + `16` rising golden ash motes; `BossRimLight` & `BossCoreLight` decay to `0`. | `sfx_boss2_eclipse_shatter_01.wav` thunderclap + gong tail. |
| **`F4`** | `3.25–4.50s` | **Fallen Crown & Ash** | `BeginFocusOverride((0.00, 1.45), 0.45s, 0.85x [5.95u])`; `Punch(down, 0.14)` on bounce `@3.65s` | Only the **Storm-Crown prop** drops `(0.00, 4.60) -> FloorY (0.00)` (`0.40s` fall + 1 bounce), sparks once, cracks in half, and crumbles to ash `@4.35s`. | Soft dim ember `#FFCC7A` (`0.8 -> 0`) on stone; `BossArenaContactShadow` disabled. | Iron clatter on stone + `0.35s` clean silence breath. |
| **`F5`** | `4.50–5.90s` | **Sky Break & Real Exit** | `BeginFocusOverride((9.50, 3.80), 0.90s, 1.10x [7.70u])` panning right to `DAExit` | `SkyRig` slows `2.30x -> 0.05x`, storm clouds part into cold moonbreak rays. **`BossDoor` unlocks permanently** & **`UnlockTrueVictoryExit()` enables `DAExit` collider**. | `Global Light` shifts to Dawn `#A6C8DC` (`I=0.56`); moonbreak shafts fade in (`a=0.42`); `DAExit` golden halo ramps `1.45x`. | **`sfx_boss2_true_victory_01.wav`** rings cleanly `@4.70s` -> calm `death_arena_amb.ogg` crossfade (`0.85s`). |
| **`F6`** | `5.90–7.00s` | Walk to Victory | `EndFocusOverride(0.95f)` smoothly returns to Hero (`ortho = 7.0u`) | Letterbox retracts (`Hide(0.45f)`), HUD & player physics restore + `0.5s` grace. Hero walks freely into `DAExit` (`+21.2u`) -> **`RunSession.CompleteRun()`**. | Post-battle dawn sanctuary atmosphere. | Calm cathedral wind (`-22 LUFS`). |

- **`ApplySnapToTrueVictory()` Atomic Skip State:** Boss & crown prop hidden (`IsBossVisualHidden = true`, `IsBossCorpseOnGround = false`), all pools released, `UnlockTrueVictoryExit()` active (`DAExit` collider enabled, `IsExitUnlocked = true`), `SkyRig` calm `0.05x` + dawn lighting, letterbox/title/health bar hidden, `DarkFantasyHud` & `MinimapHud` restored, `CameraFollow2D.EndFocusOverride(0f)` + `SnapToTarget()`, Phase 2 music stopped, `sfx_boss2_true_victory_01.wav` fired once, Hero unlocked with `0.5s` grace.

---

## 4. Phase 2 Dynamic Gameplay Camera, HUD Refill & Diegetic Captions

### 4.1 Dynamic Gameplay Camera (`CameraFollow2D.cs`)
1. **Blink Cross-Up Anti-Whip Hysteresis (`P2_03`):** When Hero reverses X input within `< 0.30s` of a Boss blink arrival, enforce a **`0.22s` direction-commit timer** (or `>= 1.8u` displacement) before flipping `_lookAheadGoal`, and tighten combat look-ahead amplitude from `1.5u -> 0.85u` (`smoothTime = 0.55s`). Optional soft dual-framing bias up to `±1.25u` toward `Lerp(Hero.x, Boss.x, 0.22f)` when `|Boss.x - Hero.x| <= 16.0u`.
2. **Live Combat Wide Zoom (`P2_ULT` Eclipse Judgement):** New `SetCombatOrthoMultiplier(float mult, float smoothTime)` scales `orthoSize` smoothly to **`1.12x` (`7.84u` -> `27.88u` wide @ 16:9, exposing the full `25.50u` arena!)** over `0.45s` while keeping Hero follow active, returning over `0.55s` on Overheat (instant `0.0s` reset on abort/defeat).
3. **Grounded Y-Latch & Accessibility:** Preserve `_enableGroundLatchY = true` (`CameraFollow2D.cs:28-34`) strictly on Hero; route all shakes/punches through `ScreenShakeScale` (`[0..1]`) and all flashes through `BossScreenFlashOverlay.TryPulse` (`<= 2.94 Hz`, `ReducedFlashScale`).

### 4.2 `BossTitleCard` & `BossHealthBarHud` Eclipse Refill
- **Title Card (`BossTitleCard` existing 9-slice ribbon, zero 5th Canvas):**
  - Primary (`crimson_pro_bold.ttf`, `52px`, `#F6ECD8`): **`DEATH, STORM-CROWNED`**
  - Subtitle (`crimson_pro_regular.ttf`, `24px`, `#D9A74A`): **`Tử Thần — Vương Miện Lôi Thực`**
- **Health Bar Refill (`BossHealthBarHud.PlayEclipseRefill(Health, displayName, 0.85f)`):**
  - Fonts: `_nameText` `crimson_pro_bold.ttf` (`>= 20px`), `_valueText` `jetbrains_mono_regular.ttf` (`>= 18px`, ticks `0 / 1750 -> 1750 / 1750`).
  - Palette: Base fill **Blood-Eclipse Crimson `#D12F3F`** with **Molten Gold `#D9A74A`** leading-edge shimmer (`cubic ease-out` `0 -> 100%` over `0.85s` pause-safe unscaled), metallic sweep on completion, and `#DE282C` low-HP pulse (`<= 30%`, `1.2 Hz`).
  - Diegetic **5-pip Storm Charge arc** tucked cleanly beneath the bar frame matching the active Storm Charge (`0–5`).

### 4.3 Diegetic VO Barks & Closed-Caption Parity (`<= 2` Lines, WCAG)

| Moment | EventKey | VI Caption (`<= 2` lines, `crimson_pro_regular.ttf` >= 18px) | EN Equivalent | Dur |
| :--- | :--- | :--- | :--- | :---: |
| **`E1` Ambush Mock** | `vo_boss2_ambush_mock` | *"[Cửa sắt sập] Ngươi tưởng mộ đá giữ nổi ta sao?"* | *"[Gate slams] Did you think stone could hold me?"* | `2.4s` |
| **`E4` Awakening Roar** | `vo_boss2_awakening_roar` | *"[Sấm nổ] CHIÊM NGƯỠNG NHẬT THỰC!"* | *"[Thunder roars] BEHOLD THE ECLIPSE!"* | `2.8s` |
| **Stage 2B (`45% HP`)** | `vo_boss2_overdrive_scream` | *"[Lõi bão nứt vỡ] Bão này... thuộc về ta!"* | *"[Storm-core cracks] This storm answers to me!"* | `2.2s` |
| **`P2_ULT` Telegraph** | `sfx_boss2_supernova_charge` | *"[Thiên Lôi Nhật Thực sắp giáng — Tìm vùng an toàn!]"* | *"[Eclipse Judgement charging — Find safe ground!]"* | `2.0s` |
| **`F2` True Defeat** | `vo_boss2_final_death` | *"[Vương miện vỡ tan] ...Tĩnh lặng... cuối cùng..."* | *"[Crown shatters] ...Silence... at last..."* | `2.6s` |
