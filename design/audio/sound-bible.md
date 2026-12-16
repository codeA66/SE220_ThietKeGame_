# Sound Bible: SE220_ThietKeGame_

> **AGS v4.0 Audio Specification** · **Engine:** Unity `6000.6.9f1` (Native `AudioMixer` + `DeadCells.Core.Audio`) · **Genre:** `roguelike-arpg` (2D Gothic Action-Platformer) · **Target Platforms:** `Windows (Standalone)`, `WebGL` · **Style Bible Anchor:** [style-bible.yaml](../art/style-bible.yaml) (`audio.*`, lines 55–63)

---

## 1. Audio Vision

### Sonic Identity
`SE220_ThietKeGame_` sounds like cold gothic stonework under pressure: razor-crisp steel slashes, percussive parry rings, and damp subterranean resonance cut sharply against an ominous, dark-fantasy orchestral-synth score. Combat cues sit decisively in front of the mix so players read lethal enemy windups and hit confirmations within a single frame, while ambient room beds breathe quietly in the low-mid background without masking footsteps or boss telegraphs.

### Audio Pillars
1. **Frame-Accurate Combat Clarity**: Every player swing, parry, dodge, arrow release, and enemy telegraph resolves within `<= 25 ms` onset (`leading_silence_ms <= 25 ms`, preloaded `< 2s` SFX) and cuts cleanly through music via strict priority tiers and bus headroom.
2. **Gothic Spatial Restraint**: 2D combat remains crisp and centered (`spatialBlend = 0`) while subtle horizontal stereo panning (`panStereo` clamped `[-0.65, +0.65]`) gives immediate left/right awareness for impacts, pickups, and off-screen boss cues without disorienting headphone fatigue.
3. **Zero-Clip Mix Discipline**: Every asset conforms to `44.1 kHz` sample rate, `-3.0 dBFS` short SFX ceiling, `-16.0 LUFS` music / `-22.0 LUFS` ambience integrated targets, `-1.0 dBTP` true-peak ceiling, `max_event_polyphony <= 4`, and `min_retrigger_ms >= 40 ms`.
4. **Acoustic-to-Synthetic Ratio**: Approximately **65% foley/organic percussion & gothic orchestral** (stone, steel, chains, cloth, bowstrings, dark strings/brass in `DeathArena`) blended with **35% stylized dark-arcane synthesis** (soul energy, teleport warps, UI chimes, deterministic `ProceduralSfxLibrary` core combat verbs).

### Reference Games / Media
| Reference | What to Take From It | What to Avoid |
| :--- | :--- | :--- |
| **Dead Cells** (Motion Twin) | Ultra-punchy weapon transients, crisp metallic parry/crit feedback, tight silence around hitstop, high readability during dense mob fights. | Stacking identical unguarded one-shots on multi-target hits without cooldown/polyphony caps. |
| **Hollow Knight** (Team Cherry) | Distinct room-level ambient identity (quiet sanctuary vs damp prison vs oppressive boss arena) and clean boss-phase musical arcs. | Excessively long reverb tails on rapid melee strikes that blur combo rhythm. |
| **Blasphemous** (The Game Kitchen) | Heavy gothic iron, bell, and stone texture on doors, chains, and boss entrances. | Overly dense low-end ambience (`< 80 Hz`) competing with stomp/explosion sub-bass. |

---

## 2. Music Direction & Adaptive Music System

### Style and Genre
- **Primary Style:** Dark gothic baroque-industrial roguelite score combining low cello/contrabass ostinatos, distant iron percussion, mournful minor-key brass/organ swells, and sparse atmospheric drones.
- **Tempo Ranges:** Exploration/Prison (`80–105 BPM`, sparse pulse), Boss Death Encounter (`125–145 BPM`, relentless rhythmic drive).

### Instrumentation Palette
- **Core Instruments:** Bowed contrabass & cello ostinatos, dark liturgical organ/choir pads, resonant frame drums & anvil strikes, subterranean wind/stone beds.
- **Accent Instruments:** Bowed metal/scythe scrapes, tolling bronze bells, spectral reverse swells, crisp brass stingers for boss victory (`jingle_boss_win.wav`).
- **Avoid:** Bright major-key chiptune leads, modern EDM supersaws, or dense full-spectrum wall-of-sound mastering above `-14 LUFS`.

### Adaptive Music System
| Game State | Music / Bed Behavior | Transition Rule |
| :--- | :--- | :--- |
| **Stage 1 — NhaGiamGiengChuong (Exploration)** | Subtle dungeon ambient drone (`CombatAudioHub` procedural bed at `0.18` gain); `VaultA` sanctuary crossfades into bespoke `RoomAmbient_VaultA.wav` (`Ambience` bus) while suppressing procedural drone via `CombatAudioHub.SetProceduralAmbientEnabled(false)` / `FadeAmbient(0f, 0.5f)`. | Smooth `0.5s` unscaled crossfade on chamber entry/exit. |
| **Stage 2 — Main_Level (Traversal & Skirmish)** | Dungeon ambient bed (`Ambience` bus) supporting foreground combat SFX; future biome BGM track routes strictly to `Music` bus (`-16 LUFS`). | `1.5s` crossfade between exploration and high-tension states. |
| **Stage 3 — DeathArena (Pre-Boss Entrance)** | Bespoke `death_arena_amb.ogg` (`Ambience` bus, `-30.0 LUFS` measured atmospheric bed); procedural drone suppressed so zero double-bed mud occurs. | Ducks cleanly as boss intro cue (`rtc_death_intro.wav`) enters. |
| **Stage 3 — DeathArena (Boss Active Combat)** | Horizontal transition from `DeathArena_intro.ogg` (`8.28s`, `-22.7 LUFS` swell) into seamless `DeathArena_loop.ogg` (`182.07s`, `-16.1 LUFS`, `-2.6 dBTP`) scheduled on the hardware DSP clock (`AudioSettings.dspTime`). | Sample-accurate `PlayScheduled(dspStart + (double)introClip.samples / introClip.frequency)` — never frame-polled `Update()` float drift. |
| **Boss Defeat / Victory Cutscene** | Boss combat music fades out cleanly (`0.5s–0.8s`) as defeat begins; `rtc_death_die1/2.wav` and `jingle_boss_win.wav` play unobstructed without hard-cutting mid-beat. | Fade-out before defeat cues; return to quiet ambience post-modal. |
| **Pause Menu (`PauseMenuController`)** | `AudioSettingsService.SetPauseDucked(true)` attenuates `Music` (`-12 dB`, `0.25x`), `Ambience` (`-14 dB`, `0.20x`), `VO` (`-12 dB`), and pauses/mutes `SFX_Gameplay` while keeping `SFX_UI` at `0 dB` (`UiConfirm` / `UiCancel`). | Immediate state transition on pause open/resume + guaranteed `OnDestroy` restore. |

### Hardware DSP Clock & Rhythm Policy
- `project.yaml` sets `genres: [roguelike-arpg]` (`rhythm` genre is **inactive**).
- Even without beat-matching combat gameplay, all timed musical splices (such as `DeathArena_intro.ogg` -> `DeathArena_loop.ogg`) MUST use hardware `AudioSettings.dspTime` (`PlayScheduled` / `SetScheduledEndTime`) rather than accumulating `Time.deltaTime`.

---

## 3. Mixing & 5-Bus `MasterAudioMixer` Architecture

### Middleware Selection
- **Selected Middleware:** **Unity Native `AudioMixer`** (`Assets/_Project/Audio/Resources/MasterAudioMixer.mixer`, built deterministically by `DeadCells.Tools.Editor.AudioMixerAndMasteringBuilder.RunAllFromCli()`) paired with `DeadCells.Core.Audio.AudioSettingsService` and `DeadCells.Core.Audio.CombatAudioHub`.
- **Rationale:** Zero third-party licensing/WebGL WASM footprint while delivering full 5-bus routing, logarithmic dB sliders, pause ducking, polyphony caps, and EditMode unit-testability.

### Mix Bus Topology & Sidechain Ducking
```text
Master  [MasterVol | Ceiling: -1.0 dBTP]
 ├── Music        [MusicVol    | Target: -16.0 LUFS | Ducked -4 dB on VO, -12 dB on Pause]
 ├── SFX_Gameplay [SfxVol      | Peak:   -3.0 dBFS  | Paused/Muted (-80 dB) on Pause]
 ├── SFX_UI       [UiVol       | Peak: -6/-3 dBFS   | 0 dB unpaused during Pause/Menus]
 ├── VO           [VoVol       | Target: -16.0 LUFS | Priority voice; ducks Music (-4 dB) & Ambience (-3 dB)]
 └── Ambience     [AmbienceVol | Target: -22.0 LUFS | Ducked -3 dB on VO, -14 dB on Pause]
```

| Bus Group | Exposed Mixer Parameter | PlayerPrefs Key | Target Loudness / Peak | Pause Attenuation | Content Routed |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `Master` | `MasterVol` | `Audio.MasterVolume` | `-1.0 dBTP` ceiling | `0 dB` (global mute overrides all) | Sum of all 5 child buses |
| `Music` | `MusicVol` | `Audio.MusicVolume` | `-16.0 LUFS` integrated | `-12.0 dB` (`0.25x` linear) | `MusicIntroSource`, `MusicLoopSource`, future stage BGM |
| `SFX_Gameplay` | `SfxVol` | `Audio.SfxVolume` | `-3.0 dBFS` short peak | Paused / `-80 dB` (`0.0x`) | `CombatAudioHub` gameplay pool, Boss/Enemy/Trap/Door/Pickup `AudioSource`s, and `DeathBossController.HitImpactSfxSource` |
| `SFX_UI` | `UiVol` | `Audio.UiVolume` | `-6.0 dBFS` hover / `-3.0 dBFS` confirm | `0 dB` (`1.0x`, always responsive) | `UiHover`, `UiConfirm`, `UiCancel`, `Scroll cinematic` UI reveals |
| `VO` | `VoVol` | `Audio.VoVolume` | `-16.0 LUFS` integrated | `-12.0 dB` (`0.25x` linear) | Boss dialogue/screams/narration barks (reserved bus) |
| `Ambience` | `AmbienceVol` | `Audio.AmbienceVolume` | `-22.0 LUFS` integrated | `-14.0 dB` (`0.20x` linear) | `CombatAudioHub` AmbientLoop, `ArenaAmbienceSource`, `VaultA_ChamberAudio` |

### Logarithmic Volume Math & Runtime Binding
- All UI volume sliders (`linear` in `[0.0, 1.0]`) convert via:
  ```csharp
  float dB = linear <= 0.0001f ? -80f : Mathf.Log10(Mathf.Clamp(linear, 0.0001f, 1f)) * 20f;
  ```
- `AudioSettingsService` persists every bus volume, global mute (`Audio.Muted`), closed-captions toggle (`Audio.CaptionsEnabled`), and mono downmix (`Audio.MonoDownmix`) in `PlayerPrefs`.
- When `MasterAudioMixer` is loaded (`Resources.Load<AudioMixer>("MasterAudioMixer")`), bus attenuation runs in the Unity mixer (`SetFloat`) and `GetFallbackSourceMultiplier` returns `1.0` to prevent double-attenuation; when running headless in EditMode without a loaded mixer, `GetFallbackSourceMultiplier` seamlessly applies the exact effective linear gain directly to `AudioSource.volume`.

---

## 4. Sound Effects, Polyphony & Voice-Stealing Priority

### Anti-Machine-Gun & Polyphony Budget (`CombatAudioHub`)
- **Total Pooled 2D Voices:** `8` (`SFX_0`..`SFX_7`) + `1` dedicated toggleable `AmbientLoop`.
- **Per-Event Polyphony Cap:** `max_event_polyphony = 4` (`<= 4` simultaneous voices per `SfxId` or external `AudioClip`). Exceeding `4` reuses the oldest active voice of the same event rather than stacking a 5th coherent phase sum.
- **Retrigger Cooldown:** `min_retrigger_ms = 40 ms` (measured on unscaled time `Time.unscaledTimeAsDouble`), preventing same-frame multi-target clipping bursts (such as 3x coherent arena wall close or dense AoE hits).
- **Anti-Fatigue Variation:** Combat SFX apply `±5%` pitch randomization (`[0.95, 1.05]`); UI clicks apply tight `±2%` (`[0.98, 1.02]`).
- **Horizontal Stereo Pan:** Optional `panStereo` clamped to `[-0.65, +0.65]` via `CombatAudioHub.ComputeWorldPan(worldPos)` (collapsed to `0.0` when `AudioSettingsService.MonoDownmix` is active).
- **Zero Raw Clip Paths in Gameplay Logic:** Gameplay scripts trigger semantic `SfxId` values via `CombatAudioHub.Play` / `TryPlay` or serialized `AudioClip` references routed through `CombatAudioHub.PlayClip(...)` rather than unguarded local `AudioSource.PlayOneShot`.

### Voice-Stealing Priority Matrix (`Critical > High > Normal > Low`)
When all `8` pooled voices are simultaneously active, `CombatAudioHub.AcquireVoiceSlot` steals the **lowest-priority** active voice (tie-breaking by lowest `BaseVolume`, then oldest `StartTime`). A voice is **never** stolen by an incoming request of strictly lower priority.

| Priority Tier | Enum Value | Steal Policy | Assigned Events |
| :--- | :---: | :--- | :--- |
| **Critical** | `3` | **NEVER stolen** by lower tiers | `PlayerHurt`, `PlayerDeath`, `PerfectDodge`, `ShieldClang`, Boss Attack Telegraphs, VO |
| **High** | `2` | Steals `Normal`/`Low` or oldest `High` | `SwordSlash1/2/3`, `BowRelease`, `StompImpact`, `GrenadeExplode`, `UiConfirm`, `UiCancel`, Enemy Defeat, Weapon Equip |
| **Normal** | `1` | Steals `Low` or oldest `Normal` | `BowDraw`, `ArrowHit`, `Jump`, `AirJump`, `Roll`, `WallJump`, `ChestHeal`, `SwitchDoorOpen`, `TeleportWarp`, `GrenadeBounce`, Enemy Hit, Gold Pickup |
| **Low** | `0` | Stolen first (quietest/oldest) | `Land`, `FootstepStone`, `UiHover`, Debris / Environmental Folleys |

### Silent-Action Verb Coverage Audit
| Gameplay / UI Verb | Wired Trigger / Audio Event | Status |
| :--- | :--- | :--- |
| Player Melee (`SwordSlash1/2/3`) | `CombatAudioHub.Play(SfxId.SwordSlash*)` | Wired |
| Player Bow (`BowDraw`, `BowRelease`, `ArrowHit`) | `CombatAudioHub.Play(SfxId.Bow*)` / `ArrowHit` | Wired |
| Player Movement (`Jump`, `AirJump`, `WallJump`, `Land`, `Roll`, `StompImpact`) | `CombatAudioHub.Play(SfxId.*)` | Wired |
| Player Footsteps (`FootstepStone`) | `SfxId.FootstepStone` synthesized & prewarmed in `ProceduralSfxLibrary` | Available for locomotion hook |
| Player Damage / Defense (`PlayerHurt`, `PlayerDeath`, `ShieldClang`, `PerfectDodge`) | `CombatAudioHub.Play(SfxId.*)` (`Critical` priority) | Wired |
| Enemy Hit & Fatal Defeat | `EnemyImpactFeedback` -> `CombatAudioHub.PlayClip` (`hit_blood.wav` / `hit_blood_stack.wav`) | Wired (guarded) |
| Item / Gold / Weapon Pickup | `ItemPickupFeedback` -> `CombatAudioHub.PlayClip` (`gold_1.wav` / `pick_weapon.wav`) | Wired (guarded) |
| World Interactables (`ChestHeal`, `SwitchDoorOpen`, `TeleportWarp`, `Scroll`) | `CombatAudioHub.Play` + `ScrollPickupPresentation` (`SFX_UI`) | Wired |
| Pause / Menu UI (`UiConfirm`, `UiCancel`, `UiHover`) | `PauseMenuController` -> `CombatAudioHub.Play(SfxId.UiConfirm / UiCancel)`; `UiHover` ready | Wired |
| Boss Death Telegraphs, Cuts, Hit Impacts & Cinematics | `BossDeath` `AudioSource`s (including `DeathBossController.HitImpactSfxSource` -> `MasterAudioMixer` `SFX_Gameplay`) wired to `SFX_Gameplay` / `Music` / `Ambience` via `AudioMixerAndMasteringBuilder` & runtime mixer binding | Wired |

---

## 5. Technical Specifications, Mastering & Platform Streaming Policy

### Mastering & Container Rules (`tools/MasterAudioAssets.ps1`)
| Asset Class | Duration Rule | Mastering Pipeline | Target Level | Format & Rate |
| :--- | :--- | :--- | :--- | :--- |
| **Short One-Shot SFX** | `< 1.5s` (non-looping) | `60 Hz` high-pass filter (`highpass=f=60`) + peak normalization in 32-bit float -> 16-bit PCM | `<= -3.1 dBFS` peak (style-bible `<= -3.0 dBFS`), leading silence `<= 25 ms` | `.wav` PCM16, `44100 Hz` |
| **Long / Cinematic SFX** | `>= 1.5s` one-shots & loops | Linear peak attenuation preserving sub-bass & loop seam (`loop_seam_delta < 0.02`) | `<= -3.1 dBFS` peak, `44100 Hz` | `.wav` PCM16, `44100 Hz` |
| **Music Streams** | `>= 1.5s` (`Music` bus) | EBU R128 loudness alignment (`ebur128=peak=true`) without dynamic pumping | `-16.0 LUFS` integrated (`±0.5 LU`), `<= -1.0 dBTP` true peak | `.ogg` Vorbis `-q:a 6`, `44100 Hz` |
| **Ambience Beds** | `>= 10s` (`Ambience` bus) | EBU R128 loudness check, seamless loop boundary preserved | `-22.0 LUFS` target (or quieter atmospheric bed `<= -22 LUFS`), `<= -1.0 dBTP` | `.ogg` / `.wav`, `44100 Hz` |
| **Procedural Core SFX** | `< 0.4s` (`ProceduralSfxLibrary`) | Deterministic mono PCM synthesized & prewarmed via `PrewarmAll()`; static cache cleared on `SubsystemRegistration` | Non-silent, zero NaN/Inf, `< 0.95` linear (`<= 0.68` on new UI/footstep clips) | Runtime `AudioClip`, `22050 Hz` mono |

### Unity `AudioImporter` Streaming vs Memory Policy (Standalone vs WebGL)
Configured idempotently by `Assets/_Project/Tools/Editor/AudioMixerAndMasteringBuilder.cs`:

| Asset Group | Standalone (Windows) | WebGL | `loadInBackground` | Rationale |
| :--- | :--- | :--- | :---: | :--- |
| **Short Latency-Critical SFX (`< 2s`, `ReferenceFeedback/*.wav`, short Boss SFX, `sfx_vaulta_*.wav`)** | `DecompressOnLoad` (ADPCM / PCM), `preloadAudioData = true` | `DecompressOnLoad` / `CompressedInMemory`, `preloadAudioData = true` | `false` | Zero first-hit decode latency in combat (never `Streaming`) |
| **Medium Cues & Non-Streaming Boss SFX (`2s–12s`: Boss ability/cinematic WAVs incl. `LoopChain.wav`, `soulUltimate_release.wav`, `rtc_death_intro.wav`, `rtc_death_die2.wav`, `DeathArena_intro.ogg`, and mono 3D `amb_vaulta_candle_crackle_loop.ogg`)** | `CompressedInMemory` (Vorbis `0.75`), `preloadAudioData = true` | `CompressedInMemory` (Vorbis `0.75`), `preloadAudioData = true` | `false` | Keeps RAM low without disk-seek stalls on combat/cutscene SFX |
| **Long Music & Ambience Streams (strictly 6 files: `DeathArena_loop.ogg`, `death_arena_amb.ogg`, `RoomAmbient_VaultA.wav`, `amb_vaulta_cathedral_loop.ogg`, `music_vaulta_sanctuary_intro.ogg`, `music_vaulta_sanctuary_loop.ogg`)** | **`Streaming`** (Vorbis `0.7`), `preloadAudioData = true` | **`CompressedInMemory`** (Vorbis `0.7`), `preloadAudioData = true` | `true` | Standalone `Streaming` applies strictly to these 6 long music/ambience streams (not short/medium Boss SFX), preventing sync hitches on Windows while avoiding WebAudio streaming issues on WebGL |

### WebGL Autoplay Policy Unlock
Browsers suspend WebAudio `AudioContext` until the first user gesture. `CombatAudioHub.Update()` monitors the first key, mouse click, or touch via zero-dependency `Unity.InputSystem` reflection (with `#if ENABLE_LEGACY_INPUT_MANAGER` fallback) and invokes `AudioSettingsService.NotifyUserGesture()`, which reapplies mixer parameters and cleanly resumes any suspended looping ambient `AudioSource`.

### Memory Budget
- **Total Audio RAM Budget:** `<= 48 MB` (Windows Standalone), `<= 32 MB` (WebGL).
- **Preloaded Short/Medium SFX Pool:** `<= 8 MB` (35 project WAVs + 1 non-streaming OGG intro + 1 spatial crackle loop + 25 procedural clips combined in memory once the 6 long music/ambience streams use `Streaming` on Standalone).
- **Music & Ambience Streaming Buffers:** `<= 4 MB` streaming ring buffers on Windows (`<= 16 MB` compressed-in-memory on WebGL).

---

## 6. Asset Naming Convention, Verified Inventory & Provenance

### Studio Naming Convention (Mandatory for All New Assets)
All newly authored audio assets MUST follow 4-segment snake_case naming:
```text
[category]_[context]_[name]_[variant].[ext]
```
- **Categories:** `sfx`, `mus`, `amb`, `vo`, `ui`
- **Examples:** `sfx_combat_sword_01.wav`, `sfx_ui_pause_confirm_01.wav`, `mus_prison_explore_loop.ogg`, `amb_vaulta_sanctuary_loop.ogg`
- **Legacy Filename Preservation Rule:** Existing pre-v4 assets in `Assets/_Project/Audio/ReferenceFeedback/`, `Assets/_Project/Features/BossDeath/Audio/`, and `Assets/_Project/Features/NhaGiamGiengChuong/Audio/` retain their exact filenames so Unity `.meta` GUIDs remain untouched across serialized scenes and ScriptableObjects.

### Verified Post-Mastering Asset Telemetry (`ags media check audio Assets/_Project --no-receipt`)
> **Sweep Verdict:** `PASS` — **42/42 files checked (35 WAV + 7 OGG), 0 FAIL, 0 WARN** · **Sample Rate:** `42/42` at `44100 Hz` · **WAV Peak Range:** `-12.77 dBFS` to `-3.16 dBFS` (`0` files above `-3.0 dBFS`) · **Max Leading Silence:** `22.06 ms` (`<= 25.0 ms`) · **Max Loop Seam Delta:** `0.0172`

| Asset Path | Bus | Rate | Measured Loudness / Peak | Provenance |
| :--- | :--- | :---: | :--- | :--- |
| `Assets/_Project/Features/BossDeath/Audio/DeathArena_intro.ogg` | `Music` | `44100 Hz` | `-22.7 LUFS` (`LRA 0.5 LU`, `-13.1 dBTP`) | `prototype-reference` (study/academic; mastered via `MasterAudioAssets.ps1`) |
| `Assets/_Project/Features/BossDeath/Audio/DeathArena_loop.ogg` | `Music` | `44100 Hz` | `-16.1 LUFS` (`LRA 4.8 LU`, `-2.6 dBTP`) | `prototype-reference` (study/academic; mastered via `MasterAudioAssets.ps1`) |
| `Assets/_Project/Features/BossDeath/Audio/death_arena_amb.ogg` | `Ambience` | `44100 Hz` | `-30.0 LUFS` (`LRA 6.1 LU`, `-20.5 dBTP`) | `prototype-reference` (study/academic) |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/RoomAmbient_VaultA.wav` | `Ambience` | `44100 Hz` | `-7.76 dBFS` peak, `-22.82 dBFS` RMS, `seam 0.0172` | `project-authored` (20s stereo loop; `Streaming` on Standalone, `CompressedInMemory` on WebGL) |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/music_vaulta_sanctuary_intro.ogg` | `Music` | `44100 Hz` | 4-bar (`10.0s`, `72 BPM 3/4` D Minor) DSP-chained intro; scene playback gain calibrated to `0.34` (`-5.2 dB` vs old `0.62`) | `project-authored` (original composition, Salamander Piano CC-BY-3.0 / MuseScore General MIT/CC0, DMCA-safe) |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/music_vaulta_sanctuary_loop.ogg` | `Music` | `44100 Hz` | 28-bar (`70.0s`) `-16.0 LUFS` / `-1.2 dBTP`, `13.7 dB` dynamic range; scene playback gain calibrated to `0.34` | `project-authored` (original composition, DMCA-safe) |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/amb_vaulta_cathedral_loop.ogg` | `Ambience` | `44100 Hz` | `-22.5 LUFS` cathedral stone air; prefab source gain calibrated to `0.20` | `project-authored` (DMCA-safe) |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/amb_vaulta_candle_crackle_loop.ogg` | `Ambience` | `44100 Hz` | `-22.0 LUFS` mono 3D spatial candelabra (`min=0.9u, max=5.8u`, gain calibrated to `0.24`); `CompressedInMemory` (`preloadAudioData=true`) | `project-authored` (DMCA-safe) |
| `Assets/_Project/Features/NhaGiamGiengChuong/Audio/sfx_vaulta_*.wav` (5 files: `secret_reveal_01`, `passage_enter_01`, `passage_exit_01`, `inscription_open_01`, `inscription_close_01`) | `SFX_Gameplay` / `SFX_UI` | `44100 Hz` | Peaks `-6.2` to `-3.2 dBFS` (`0` > `-3.0 dBFS`); `DecompressOnLoad` PCM (`preloadAudioData=true`; playback gains `0.50–0.62`) | `project-authored` (DMCA-safe; `VaultA_SfxAudio` -> `SFX_Gameplay`, `VaultA_UiAudio` -> `SFX_UI`) |
| `Assets/_Project/Audio/ReferenceFeedback/*.wav` (6 files) | `SFX_Gameplay` / `SFX_UI` | `44100 Hz` | Peaks `-12.77` to `-3.19 dBFS` (`0` > `-3.0 dBFS`) | `prototype-reference` (study/academic; mastered via `MasterAudioAssets.ps1`) |
| `Assets/_Project/Features/BossDeath/Audio/*.wav` (23 files) | `SFX_Gameplay` / `VO` | `44100 Hz` | Peaks `-11.13` to `-3.16 dBFS` (`0` > `-3.0 dBFS`) | `prototype-reference` (study/academic; mastered via `MasterAudioAssets.ps1`) |
| `DeadCells.Core.Audio.ProceduralSfxLibrary` (25 `SfxId` + `Ambient_DungeonDrone`) | `SFX_Gameplay` / `SFX_UI` / `Ambience` | `22050 Hz` | Non-silent mono deterministic PCM, seamless 4s loop | `human-authored-procedural` (100% original DSP C#) |

---

## 7. Streamer / DMCA Compliance Policy

- **Current Status (`SE220` Course Production):** Reference assets derived from study repositories (noted `prototype-reference` above and git-ignored `Assets/_ThirdParty/DeadCells/`) are strictly for non-commercial academic study. They MUST NOT ship in any public commercial build or monetized stream.
- **Commercial / Streamer-Safe Replacement Rule:** Before public release or Steam/Itch distribution, replace all `prototype-reference` music and SFX with 100% original human/licensed royalty-free tracks (CC0 / commissioned stems recorded in `design/assets/asset-manifest.md`).
- **Streamer Mode Bus Contract:** Every copyrighted or music track routes exclusively through the `Music` bus (`MusicVol`), allowing a single Streamer Mode toggle to mute or swap to royalty-free procedural ambient beds without disturbing combat SFX or UI cues.

---

## 8. Accessibility: Closed-Captions, Sound-Radar & Controls

1. **Per-Bus Volume Sliders & Global Mute:** Independent `[0..1]` logarithmic sliders for `Master`, `Music`, `SFX_Gameplay`, `SFX_UI`, `VO`, and `Ambience`, plus instant global mute (`AudioSettingsService.SetMuted`), persisted across sessions in `PlayerPrefs`.
2. **Mono Downmix Mode:** `AudioSettingsService.MonoDownmix` collapses all runtime `panStereo` offsets in `CombatAudioHub` to `0.0f` for single-ear / mono listening setups.
3. **Closed-Caption & Directional Sound-Radar Event Spec:**
   - `CombatAudioHub` emits `AudioSettingsService.OnAudioCaptionEvent` (`AudioCaptionEvent`) for critical/high cues and explicitly captioned clips:
     - `EventKey`: semantic identifier (e.g., `"sfx_PlayerHurt"`, `"sfx_combat_enemy_defeat"`).
     - `DisplayText`: localized concise bracketed caption (e.g., `"[Player Hurt]"`, `"[Shield Parry]"`, `"[Explosion]"`).
     - `Priority`: drives caption tint/boldness (`Critical` danger red, `High` amber, `Normal` parchment).
     - `PanStereo`: drives left/right directional sound-radar chevron (`< -0.15` Left `<`, `> +0.15` Right `>`, otherwise Center `•`).
   - HUD caption widgets subscribe to `AudioSettingsService.OnAudioCaptionEvent` when `AudioSettingsService.CaptionsEnabled == true`, ensuring deaf/hard-of-hearing players receive visual parity for every lethal telegraph, hurt sting, and parry cue.
4. **Sudden-Loudness Protection:** Combined `-3.0 dBFS` asset mastering + `max_event_polyphony <= 4` + `min_retrigger_ms >= 40 ms` guarantees no unexpected clipping spikes on headphones.
