# Cutscene Shotlist & Sandbox Contract: Boss Death (Adele) — Encounter Phase 1

- **Status**: `Approved`
- **Owner**: `art-ux-director` (`cinematic-director`) + `game-designer` (`camera-designer`)
- **Review Gates**: `LD-LEVEL-FLOW` (`creative-director`), `VC-VISUAL-QA` (`visual-critic`), `LF-LOOKDEV-JUICE` (`visual-critic`)
- **Reference Sources**: `ExitToAdele.hx`, `EnterDeathArena.hx`, `EnterRoomDeathBoss.hx`, `Death.hx:2400-2541`, `design/art/style-bible.yaml`
- **Sequences Covered**:
  1. `ExitToAdeleSequence` (`Main_Level.unity` -> `DeathArena.unity`, ~`2.80s`)
  2. `EnterDeathArenaSequence` (`DeathArena.unity` Arrival Drop-In, ~`1.35s`)
  3. `EnterRoomDeathBossSequence` (`DeathArena.unity` Boss Intro Stinger, ~`4.25s`, Hold-to-Skip `0.6s`)
  4. `DeathDefeatState` (`DeathArena.unity` Cathedral Sky-Lightning & Fallen Corpse Finale, ~`7.2s–8.8s`, Hold-to-Skip `0.6s`)
- **Camera Blend In / Out**: `0.45–0.55s` smooth `SmoothDamp` blend into Shot 1 / `0.45–1.0s` smooth blend back to gameplay on normal finish (`0.0s` atomic snap on skip/abort).

---

## 1. Cutscene Sandbox Contract (Mandatory — Zero Mid-Cutscene Death / Softlock)

- [x] **Enter**:
  - `ExitToAdeleSequence` / `EnterRoomDeathBossSequence`: Player locked via `PlayerController.EnterTransitionLock()` (invulnerable, zero velocity, gameplay inputs disabled while preserving Pause & `IsSkipHeld`); stray Player arrows cleared (`ClearStrayProjectiles`); `DarkFantasyHud.SetVisible(false)` and `MinimapHud.SetSequenceBlocked(true)` enforced.
  - `EnterDeathArenaSequence`: `BossScreenFadeOverlay` set to `alpha = 1.0` on frame 0 (zero 1-frame pop), `MinimapHud.SetSequenceBlocked(true)`, Player enters `BeginForcedDive(16f, noclipGround: false)` while tethered in visible `ChainGrabHold`.
  - `DeathDefeatState`: `DeathContext` disables incoming combat damage (`IsCinematicActive = true`, `IsInvulnerable = true`, `HasSuperArmor = true`), locks Player via `PlayerController.EnterTransitionLock()` (so holding `[Space]` to skip never triggers jump and Player stays immune), destroys all sub-entities/orbs, releases any active Choke lock, hides `DarkFantasyHud` and `BossHealthBarHud`, and slides widescreen letterbox bars in smoothly (`0.35s` unscaled).
- [x] **Playback**:
  - **Pause-Safe Unscaled Clock**: Every timer uses `BossUnscaledWait` (`Time.unscaledDeltaTime`, frozen whenever `HitStop.IsMenuPaused == true`; strictly zero `Awaitable.WaitForSecondsAsync`).
  - **Widescreen Framing**: 2.35:1 gothic letterbox bars (`#050408` fill + `#B08A40` hairline trim, `10.5%` top/bottom height) inside `BossCinematicOverlays` (strictly preserving 4 distinct root Canvases).
  - **Hold-to-Skip (`0.6s` Live Progress Pill)**: Bottom-right inside the bottom letterbox safe-area (`crimson_pro_regular.ttf` >= 18px, `"Giữ [E] / [Space] để bỏ qua"` + gold fill bar driven `0 -> 1` over `0.6s` unscaled via `PlayerInputReader.IsSkipHeld`).
  - **Photosensitivity Cap (WCAG 2.3.1)**: Every full-screen flash routes through `BossScreenFlashOverlay.TryPulse` (`>= 0.34s` minimum interval, strictly `<= 2.94 Hz`).
- [x] **Exit / Skip (`finally` Cleanup Guard)**:
  - Atomic snap of Boss transform (`BossSpot` on intro, or scorched fallen corpse resting on `FloorY` post-defeat with Stage 3 floor rim cleared), `LeftArenaWall`/`RightArenaWall`/`BossDoor`, `BossHealthBarHud`, `BossCinematicLetterboxOverlay` (`0f`), `DeathDefeatLightningFx.ClearImmediate()`, `UltiDarknessBackdrop` (`0f`), and music state.
  - Grants **`0.5s` unscaled post-cutscene grace invulnerability** (`GrantBriefInvulnerability(0.5f)`).
  - Restores non-menu `HitStop` (`Time.timeScale = 1f` while preserving active menu pause), `CameraFollow2D`, `DarkFantasyHud`, `MinimapHud`, and `PlayerController.RestorePlayerControlAndPhysics()` inside `finally`.

---

## 2. Shot Breakdown (180-Degree Axis Locked — Hero Left `-X` Facing Right `+1`, Boss Right `+X` Facing Left `-1`)

### Sequence A: `ExitToAdeleSequence` (`Main_Level.unity` Exit Door)
| Shot # | Timecode | Framing | Camera Move | Subject / Action | Lighting / VFX Cue | Audio Cue |
|---|---|---|---|---|---|---|
| `A1` | `0.00–0.55s` | Medium-Close | Smooth dip-in (`0.55s`, `0.92x` ortho) + tremor shake `0.32` | Hero freezes at Exit Door as abyss cracks widen beneath floor | `ExitWhiteGradient` cyan floor beam ramps `alpha 0.0 -> 0.90` + expands vertically | Ambient duck |
| `A2` | `0.55–1.65s` | Medium-Tight Grab Hold | Chain ascends (`13.5 u/s`, `~0.48s`) -> `0.08s` HitStop + tight push-in (`0.84x` ortho) + `0.62s` visible struggle hold | `DeathChainEntity` erupts from `y - 6.5u`, latches visibly around Hero torso so player reads the rotting hand & chain before yank | `ChainGrabVfx` + `GrabAuraHalo` + `ChainGrabSparks` | `ChainGrabSfx` (single shot) |
| `A3` | `1.65–2.80s` | Tracking Dive | Heavy downward `Punch(down, 0.45, 0.28s)` + shake `0.45` -> smooth downward chase (`0.72s`) -> fade (`0.42s`) | Hero dragged into readable kinematic noclip dive (`14.5 u/s`) through intact East Wing masonry with `DeathChainEntity` anchored `24u` deep underground during the dive so zero chain stub remains on screen | `BossScreenFadeOverlay` `0 -> 1`; stage continuation `EnterDeathArena` -> `LoadSceneAsync(2)` | Chain loop tail |

### Sequence B: `EnterDeathArenaSequence` (`DeathArena.unity` Arrival Drop-In)
| Shot # | Timecode | Framing | Camera Move | Subject / Action | Lighting / VFX Cue | Audio Cue |
|---|---|---|---|---|---|---|
| `B1` | `0.00–0.35s` | Vertical Drop | Locked on falling Hero at `EntranceDropTop`; fade `1 -> 0` (`0.35s`) | Hero plummets (`16 u/s`, solid ground) held in visible `ChainGrabHold` by floor-anchored `DeathChainEntity` | Abyssal chain links & visible `ChainGrabHold` clasp readable against rotating cathedral sky vortex | Wind / chain tension |
| `B2` | `0.35–1.35s` | Landing Impact | Heavy `Punch(down, 0.40, 0.25s)` + shake `0.32` (`0.28s`) + `0.24s` post-landing settle | Hero slams `FloorY = 0.0u`; chain releases cleanly with soul-scatter burst; control returned with `0.5s` grace | `ChainGrabVfx` landing burst + soul-scatter release burst at Hero feet + grounded contact shadow snap | `ChainHookSfx` landing thud |

### Sequence C: `EnterRoomDeathBossSequence` (`DeathArena.unity` Boss Intro Stinger)
| Shot # | Timecode | Framing | Camera Move | Subject / Action | Lighting / VFX Cue | Audio Cue |
|---|---|---|---|---|---|---|
| `C1` | `0.00–0.45s` | Establishing Wide | `0.55s` glide from Hero to `BossSpot + (0, 0.6u)` (`1.04x` ortho) | Hero halts facing `+1`; arena starts ominously empty (`Boss_Death` hidden off-screen right) | Letterbox bars slide in (`0.35s`, `10.5%` H + `#B08A40` trim); `SkipPrompt` fades in; `BossDoor` locks (`shake 0.12`) | Ambient fade-down |
| `C2` | `0.45–1.00s` | Wide Deep | Subtle hold on gothic ruins (`1.04x -> 1.00x`) | `AdeleShadow_background` glides Left -> Right behind ruins with eerie vertical bob | Smooth edge-fade alpha envelope (`0 -> 0.88 -> 0`) on `Background / 2` | Spectral shadow whoosh |
| `C3` | `1.00–1.28s` | Suspense Beat | Tighten slightly (`0.96x` ortho) toward `BossSpot` | Silent dark beat across the candlelit cathedral | Brasero flicker + floating `CathedralSoulMotes` | Dread silence |
| `C4` | `1.28–1.76s` | Foreground Slash | Micro-jolt shake (`0.16`, `0.22s`) | `AdeleShadow_foreground` slashes Right -> Left across lens (`scale 1.15x`, `Foreground / 5`) | High-contrast dark-cyan phantom streak (`0 -> 0.94 -> 0`) | Aggressive swoosh |
| `C5` | `1.76–2.66s` | Medium Heroic | Glide focus onto `BossSpot` + punch-in (`0.88x` ortho) on arrival | `Boss_Death` materializes off-screen right (`ArenaRightX + 7.5u, bossSpot.y + 1.8u`), glides quintic ease-out into `BossSpot` facing Hero (`-1`), then unleashes arrival `"scream"` | `BossRimLight` & `CloakWisps` ignite; `BurstCloakWisps(22)`; 1 photosafe cyan rim flash (`0.22s`, `alpha 0.28`); shake `0.34` | `BossIntroSfx` + `DeathArena_intro -> DeathArena_loop` music |
| `C6` | `2.66–3.86s` | Title Stinger | Hold dramatic framing (`0.88x` -> `0.94x`) | `BossTitleCard` (`DEATH / Tử Thần`) scales `1.08 -> 1.00` (`0.22s` in, `0.72s` hold, `0.20s` out); `LeftArenaWall` & `RightArenaWall` slam shut (`shake 0.22`) | Ornate 9-slice ribbon + `WallSlamDust` + `SpectralRimGlow`; `BossHealthBarHud` binds & fades in | `ArenaWallCloseSfx` |
| `C7` | `3.86–4.26s` | Gameplay Handoff | Smooth `0.45s` `EndFocusOverride(0.45f)` glide back to Hero (`0.0s` snap if skipped) | Letterbox bars slide out (`0.30s`); `SkipPrompt` hides; `DarkFantasyHud` restores; combat begins with `0.5s` grace | Full combat readability restored | Boss combat loop |

### Sequence D: `DeathDefeatState` (`DeathArena.unity` Cathedral Sky-Lightning Finale)
| Shot # | Timecode | Framing | Camera Move | Subject / Action | Lighting / VFX Cue | Audio Cue |
|---|---|---|---|---|---|---|
| `D1` | `0.00–0.50s` | Impact Close | `0.40s` focus pull onto Boss + shake `0.30` | Lethal intercept -> Boss plays `"implosion"`, widescreen letterbox bars slide in (`0.35s`) + `SkipPrompt` active | `SoulBlastExplosionVfx` + `BurstCloakWisps(24)`; `DarkFantasyHud` & `BossHealthBarHud` hidden | `DieIntroSfx` |
| `D2` | `0.50–~1.8s` | Ascension Track | Track Boss rising linearly (`3.825 u/s`) to `BossSpot + (0, 2.25u)` + `0.5s` hover | Boss drifts toward cathedral altar center; both `DeathArenaWalls` retract open; Boss faces `+1` | `BossRimLight` pulses destabilized violet (`1.4x`) | Tension drone |
| `D3` | `~1.8–5.8s` | Epic Wide Zoom-Out | `4.0s` smooth zoom-out to `baseOrtho / 0.85f` revealing sky vortex + rising tremble (`0.08 -> 0.18`) | Boss plays `"death_start"` (`0.5s`) -> `"death_loop"` (`3.5s`) writhing in midair | `BossRimLight` crescendos (`1.4x -> 2.4x` spectral surge) | `DieLoopSfx` |
| `D4` | `~5.8–6.8s` | Climax Hold | Hold grand cathedral wide | Boss erupts in spectral collapse (`1.0s`) | `DeathDefeatVfx` (`fx_adeleDeath`) + `BurstCloakWisps(30)` | Energy buildup |
| `D5` | `~6.8–8.2s` | **Sky-Lightning & Fallen Corpse Climax** | Heavy impact shake (`0.45`, `0.45s`) + `HitStop.Slow(1.5s, 0.35x)` -> ground-slam punch (`0.30`) -> `EndFocusOverride(1.0s)` | **Jagged cyan-white sky lightning bolt + 2 branches + volumetric beam strikes Boss** (`0.18s` plasma hold) -> **Boss corpse plummets onto `FloorY` (`0.42s` gravity fall)** and stays visibly sprawled on the flagstones (scorched tint, hurtbox disabled, **no Stage 3 floor rim under corpse**, dim residual `3/s` wisps teasing Phase 2); `BossDoor` unlocks | `DeathDefeatLightningFx` (`0.95s` TEaseIn decay) + 1 photosafe flash (`0.30s`, `alpha 0.72`) + `BurstCloakWisps(28)` ground ash cloud; Stage 3 floor rim disabled on grounded corpse; letterbox slides out (`0.45s`) | `BossDieSfx` + ground thud (`ChainHookSfx`) -> **`0.35s` clean post-slam audio lead** -> `BossWinJingleSfx` |

---

## 3. Post-Cutscene End States (Atomic Skip Targets)

- **`EnterRoomDeathBossSequence` End State**:
  - **Player**: Unlocked, Dynamic 2D physics, `0.5s` grace invulnerability, `DarkFantasyHud` visible, `MinimapHud` unblocked.
  - **Boss Death**: `Position == Bounds.BossSpotPosition`, facing Hero (`-1`), visible (`SpriteRenderer`, `BossRimLight`, `CloakWisps` active), `BeginCombat()` active.
  - **World & UI**: `AdeleShadow_background/foreground` inactive, `BossTitleCard` alpha `0`, `BossCinematicLetterboxOverlay` `0` & `SkipPrompt` hidden, `LeftArenaWall` & `RightArenaWall` closed (`SlideProgress == 1`), `BossDoor` locked, `DAExit` collider disabled, `BossHealthBarHud` bound & visible (`alpha 1`), Boss music playing.
- **`DeathDefeatState` End State**:
  - **Player**: Dynamic 2D physics, `0.5s` grace invulnerability, `DarkFantasyHud` visible, `MinimapHud` unblocked.
  - **Boss Death**: Scorched corpse resting visibly on cathedral `FloorY` (`IsBossCorpseOnGround == true`, `IsBossVisualHidden == false`, hurtbox disabled, **no Stage 3 floor rim under corpse**, dim `3/s` residual wisps, zero sub-entities/orbs — ready for Phase 2 resurrection hook).
  - **World & UI**: `DeathDefeatLightningFx` cleared, `BossCinematicLetterboxOverlay` `0` & `SkipPrompt` hidden, `LeftArenaWall`, `RightArenaWall`, `BossDoor` ALL open, `DAExit` collider enabled, `BossHealthBarHud` hidden & unbound, non-menu `HitStop` canceled (`Time.timeScale == 1f`).
