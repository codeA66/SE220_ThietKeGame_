# Boss Death Phase 2 — Adaptive Music, SFX, VO & Hardware DSP Specification (V5)

> **AGS v4.0 Audio Architecture Specification** (`ags-audio`)  
> **Council:** `audio-director` + `sound-designer` + `audio-tech-designer` (`tech-artist`)  
> **Engine:** Unity `6000.6.9f1` (Native 5-Bus `MasterAudioMixer`: `Master <- Music | SFX_Gameplay | SFX_UI | VO | Ambience`)  
> **Targets:** Windows Standalone (`<= 48 MB` audio RAM) & WebGL (`<= 32 MB` audio RAM)  
> **Licensing & Attribution:** 100% Original Composition & DMCA-Safe (`project-authored`). Local synthesis libraries: `MuseScore_General.sf3` (**MIT License**), **AVL-Drumkits (`Black_Pearl_5pc` & `Red_Zeppelin_5pc` by Glen MacArthur / Bandshed, CC-BY-SA 3.0 — attribution required in game credits/LICENSE)**, `LesPaul_Bridge_SM.sf3` / `LesPaul_Neck_SM.sf3`, and cabinet IRs (`Mesa_OS_4x12_V30`, `Fredman_Angled`, `Sneap_Edge`, `Ampeg_V4B_Beta52`).  
> **Master GDD:** [boss-death-phase2.md](../gdd/boss-death-phase2.md) · **Sound Bible Anchor:** [sound-bible.md](sound-bible.md) · **Machine Telemetry:** [phase2_audio_manifest.json](../../tools/phase2_audio_manifest.json)

---

## 1. Ground-Truth Phase 1 Audio Audit & V5 Studio Overhaul Summary

- **Verified Phase 1 Plumbing:** `MasterAudioMixer` (`AudioMixerAndMasteringBuilder.cs`), 10/10 mixer-bound DeathArena & BossDeath sources (`BossDeathSceneBuilder.cs`), hardware `AudioSettings.dspTime` intro->loop scheduling (`BossEncounterController.cs`), logarithmic sliders + pause/VO/HDR ducking (`AudioSettingsService.cs`), and 8-voice priority-stealing pool (`CombatAudioHub.cs`: `MaxEventPolyphony = 4`, `MinRetriggerMs = 40 ms`, `MaxPanStereo = 0.65`, bus-scoped `eventKey` + `pitchBase`).
- **V5 Overhaul Upgrades over Legacy V4:**
  1. **Direct F-Minor Phase 1 Musical Continuity (*"Requiem of the Eclipse"*):** Replaces legacy anime D-Minor / pop F-Major V4 with dark gothic **F Natural/Harmonic Minor (`150.000 BPM`)** inheriting Phase 1 `DeathArena_loop.ogg`'s leitmotif (`F4–Bb4–C5–Db5–F5–C5–Bb4–Ab4–G4–F4`), core harmony (`Fm -> Eb -> Db -> C7`), and dark cathedral centroid (`847.0 Hz`, inside `720–920 Hz`).
  2. **Zero-Drift `0 ms` *Ma* -> Combat Drop Sync:** Intro shortened from 4 bars (`6.400s`, which dropped `+3.15s` late into combat) to **exact 2 bars = `3.200000s` (`141,120 samples`)**, so `E4 (2.75s) + 0.05s DSP lead + 3.200s Intro = 6.000s` drops Loop Bar 0 Beat 1 at exact combat start (`0 ms` phase offset), preceded by `0.40s` *Ma* vacuum (`E3b: 2.35–2.75s`).
  3. **Transparent Mastering & Peak Parity:** Eliminated V3/V4 brickwall `pre_lufs_metal_bus_clipper(target_crest_db=8.15)` and `9.04 dB` intro-to-loop peak cliff (`|intro_peak - loop_peak| = 0.38 dB <= 1.0 dB`). Removed Overdrive `-5.0 dB @ 540 Hz` cut; Stage 2B Overdrive delivers rich **SATB Choir + Epic Brass + Tubular Bells** (`centroid 1252.7 Hz`, `sub_20_90 = 0.00%`) yielding **`+2.24 dB` decoded RMS lift** (`+2.2–2.7 dB` target) at **`-3.3 dBTP`** combined peak (`<= -1.2 dBTP`).
  4. **Offline WebGL-Safe EQ/HPF & Clarity Pocketing:** Because Unity WebGL ignores runtime `AudioMixerGroup` DSP effects, all critical EQ/HPF/limiting is **baked offline** into the 30 delivered files:
     - **Music Intro/Loop/Overdrive:** `-1.5 dB @ 2.4 kHz` (`Q=1.2`) combat clarity pocket + transparent `2.2:1` bus glue + lookahead true-peak limiter.
     - **Overdrive Stem:** `140 Hz` `48 dB/oct` zero-phase Butterworth HPF (`sub_20_90 = 0.00% / -62.26 dB`).
     - **3-Layer Storm Bed (`amb_boss2_eclipse_storm_01.ogg`):** Eliminated `52 Hz` sine hum; baked `92 Hz` zero-phase `48 dB/oct` HPF (`>= 85 Hz 24 dB/oct` spec, `sub_20_90 = -48.16 dB <= -20 dB`) + `-2.8 dB @ 2.2 kHz` combat clarity scoop.
     - **All 26 WAVs:** `60 Hz` zero-phase HPF on `< 1.5s` clips; `30 Hz` zero-phase HPF on `>= 1.5s` clips.
  5. **4-Zone Phase-Aligned Acoustic Rebuild of ALL 26 WAVs (`0 AUDIO_THIN_PURE_TONE`):** Replaced all 5 toy NumPy sine/noise templates with real 4-Zone layering (`AVL-Drumkits` transients + `FluidSynth / MuseScore_General.sf3` & `Mesa_OS_4x12_V30` acoustic body + polarity-aligned `Ludwig26Kick` `tanh(1.8x)` sub + `180–6200 Hz` Cathedral Hall IR tail), exact overlap-free cutscene durations, physics-timed 3-bounce + crystal-crack `crown_drop`, real `80->150 BPM` lub-dub `heartbeat_riser`, and **F-Major Picardy Dawn Cadence** `true_victory`.

---

## 2. Musical Composition & Hardware DSP Adaptive Score (V5)

### 2.1 Musical Identity Continuity (Phase 1 -> Phase 2 V5)

| Dimension | Phase 1 (`DeathArena_loop.ogg`) | Phase 2 V5 (**"Requiem of the Eclipse"**) |
| :--- | :--- | :--- |
| **Emotional Arc** | Stalking crypt dread (`~694 Hz` centroid) | Betrayal shock -> `0.40s` *Ma* vacuum -> relentless Gothic Cathedral Metal duel (`847.0 Hz` centroid) -> Stage 2B SATB/Brass Blood-Eclipse fury (`+2.24 dB` bar-quantized lift) -> F-Major Picardy Dawn catharsis |
| **Key / Mode** | F Natural/Harmonic Minor | **F Natural / Harmonic Minor** (`Fm -> Eb -> Db -> C7`; Phrygian `Gb` strictly quarantined to Act V Doom Breakdown & Act VII Twist — ZERO anime D-Minor / pop F-Major) |
| **Leitmotif** | `F4–Bb4–C5–Db5–F5–C5–Bb4–Ab4–G4–F4` | Direct 7-Act metamorphosis across Intro Horns, Act I/VII Baritone Lead, Act III Baroque Harpsichord counterpoint, and Act IV Solo Cello Lament |
| **Tempo / Meter** | `~116 BPM` | **`150.000 BPM`, `4/4`** (exact integer sample alignment at `44100 Hz` — zero DSP drift) |
| **Stage 2A Base Instrumentation** | Low strings, distant iron, dark organ | **Cathedral Pipe Organ + Tubular Bells**, **Twin Gothic Rhythm Guitars** (`LesPaul` -> `Mesa_OS_4x12_V30`, `LPF 7.2 kHz`), **Dark Baritone Lead** (`LPF 6.4 kHz`), **Baroque Harpsichord** 16th filigree, **Act IV Solo Cello Lament** (`LRA = 5.6 LU`), **Ampeg V4-B Gothic Bass**, **AVL `GothicMetalKit`** |
| **Stage 2B Additive Overdrive Stem (`<= 45% HP`)** | *(none)* | **Full SATB Gothic Choir (`Choir Aahs + Voice Oohs`)**, **Epic Gothic Brass (`Brass Section + French Horns`)**, **Cathedral Tubular Bells**, **Tremolo Strings**, **Double-Time RideBell/Paiste China** — strictly **`140 Hz` zero-phase HPF** (`sub_20_90 = 0.00%`) |
| **Structure** | Intro `8.28s`, Loop `182.07s` | **Intro 2 bars (`3.200s`)**, **Main Loop 48 bars (`76.800s`)**, **Overdrive Stem 48 bars (`76.800s`, sample-identical)** |

### 2.2 Exact Sample-Count & DSP Schedule Math (`44100 Hz`, `150.000 BPM`, `4/4`)

- **1 Beat:** `T_beat = 0.400000s = 17,640 samples` (exact integer).
- **1 Bar:** `T_bar = 1.600000s = 70,560 samples` (exact integer).
- **2-Bar Intro (`mus_boss2_eclipse_intro_01.ogg`):** `2 × 70,560 = 141,120 samples` (`3.200000s` exact).
- **48-Bar Loop & Overdrive Stem (`mus_boss2_eclipse_loop_01.ogg` / `mus_boss2_overdrive_stem_01.ogg`):** `48 × 70,560 = 3,386,880 samples` (`76.800000s` exact, `loop_seam = 0.00301` & `0.00087 < 0.004`).
- **20-Bar Storm Bed (`amb_boss2_eclipse_storm_01.ogg`):** `20 × 70,560 = 1,411,200 samples` (`32.000000s` exact, `loop_seam = 0.00082 < 0.006`).
- **Beat `E4` Triple-Source DSP Lock (`0 ms` Combat Drop at `t = 6.000s`):**
  ```csharp
  double tIntroStart = AudioSettings.dspTime + 0.05; // E4 t=2.75s + 0.05s = 2.80s
  double tLoopStart  = tIntroStart + ((double)introClip.samples / introClip.frequency); // +3.200000s => 6.000s exact!
  _musicIntroSource.PlayScheduled(tIntroStart);
  _musicLoopSource.PlayScheduled(tLoopStart);
  _musicOverdriveSource.volume = 0f;
  _musicOverdriveSource.PlayScheduled(tLoopStart);
  ```
- **Stage 2B (`<= 45% HP`) Bar-Quantized Stem Swell:** Quantized to 1 bar (`OverdriveQuantizeBarSeconds = 1.60s`), smoothstep fade `_musicOverdriveSource.volume` from `0.0 -> 0.85 * baseMusicVol` over `1.60s`.
- **Verified Decoded-OGG Loudness & Peak Proof (`tools/phase2_audio_manifest.json`):**
  - Intro: **`-17.30 LUFS`**, **`-5.70 dBTP`**, Peak **`-5.70 dBFS`**, Crest **`14.13 dB`** (`13–15 dB`).
  - Base Loop: **`-16.90 LUFS`**, **`-6.10 dBTP`**, Peak **`-6.08 dBFS`**, Crest **`14.10 dB`** (`12.5–14.5 dB`), LRA **`5.6 LU`** (`>= 5.0 LU`), Centroid **`847.0 Hz`** (`720–920 Hz`).
  - Intro–Loop Peak Parity: **`|(-5.70) - (-6.08)| = 0.38 dB <= 1.0 dB`**.
  - Overdrive Stem: **`-17.00 LUFS`**, **`-5.10 dBTP`** (`<= -4.0 dBTP`), Centroid **`1252.7 Hz`** (`1100–1650 Hz`), `sub_20_90 = 0.00% (-62.26 dB)`.
  - Decoded Unity Stage 2B Sum (`Loop + 0.85 * Overdrive`): **`+2.24 dB` RMS lift** (`2.2395 dB` inside `+2.2–2.7 dB`), **`-14.8 LUFS`**, Combined True Peak **`-3.30 dBTP <= -1.2 dBTP`**.

### 2.3 Adaptive Music & Ambience State Machine (Zero Overlap + `0.40s` *Ma*)

| State / Beat | `Music` Bus (`Intro` / `Loop` / `Overdrive`) | `Ambience` Bus | `VO` & `SFX_Gameplay` |
| :--- | :--- | :--- | :--- |
| **`FakeVictoryLure`** | Silent (`0.0`) | `death_arena_amb.ogg` slowly drains `1.0 -> 0.15` | `sfx_boss2_falsevic_tremor_01.wav` (`2.00s`) |
| **Beat `E1` (`0.00–0.65s`)** | Silent | Cuts `death_arena_amb.ogg` (`0.06s`) | `sfx_boss2_door_slam_01.wav` (`1.05s`) + `vo_boss2_ambush_mock_01.wav` (`1.40s`, ends before `E3b`) |
| **Beats `E2–E3` (`0.65–2.35s`)** | Silent (`Intro/Loop/OD` preloaded) | Storm fades softly under risers | `sfx_boss2_corpse_levitate_01.wav` (`1.55s`) + `sfx_boss2_heartbeat_riser_01.wav` (`1.60s`, `80->150 BPM` lub-dub) — **BOTH finish by `2.25s`** |
| **★ Beat `E3b` *Ma* (`2.35–2.75s`)** | Silent (`0.40s` vacuum!) | Ducks to `0.02` | `SfxSource.Stop()` — total cinematic breath before ignition |
| **Beat `E4` (`2.75–3.65s`)** | DSP `PlayScheduled` (`+0.05s` lead -> `3.200s` Intro -> `6.000s` Loop Drop) | Swaps to `amb_boss2_eclipse_storm_01.ogg` (`85Hz` HPF) | `sfx_boss2_eclipse_drop_01.wav` (`1.85s`) + `vo_boss2_awakening_roar_01.wav` (`2.25s`) |
| **Stage 2A (`100–45%`)** | `loop` (`overdrive = 0.0`) | `0.25` storm bed + probabilistic distant thunder (`6.5–14s`, `AudioBus.Ambience`) | All `P2_01..P2_05` & `P2_PASSIVE` SFX via `CombatAudioHub.PlayClip` + DICE HDR `-2.0 dB` duck on `Critical` |
| **Stage 2B (`<= 45%`)** | `overdrive_stem` swells `0 -> 0.85 * base` bar-quantized (`1.60s`) | `0.40` storm bed + probabilistic thunder (`4–9s`) | `sfx_boss2_overdrive_shift_01.wav` (`1.70s`) + `vo_boss2_overdrive_scream_01.wav` (`1.75s`) |
| **Sequence `F` True Defeat (`7.00s`)** | Loop + Overdrive fade `0.80s -> 0.0` | Storm fades to `0.0` by `3.10s`; `death_arena_amb.ogg` restores at `F5` (`4.50s`) | `vo_boss2_final_death_01.wav` (`1.35s`, ends `100 ms` before `F3`) -> `sfx_boss2_eclipse_shatter_01.wav` (`1.90s`) -> `sfx_boss2_crown_drop_01.wav` (`1.05s` @ `t=3.65s` floor hit) -> `0.35s` *Ma* -> `sfx_boss2_true_victory_01.wav` (`4.80s` F-Major Picardy Dawn) |

---

## 3. Complete 30-Asset 4-Segment `snake_case` Manifest & Verified Telemetry

All 30 files reside in `Assets/_Project/Features/BossDeath/Audio/Phase2/` (0 `.meta` changes, `44100 Hz`, `30/30 PASS` on `ags media check audio --no-receipt`, `3/3 PASS` on `--loop --no-receipt`, `0 AUDIO_THIN_PURE_TONE`).

| # | Filename | Bus | Ch | Samples | Dur | Verified Level (LUFS / Peak / Crest / Tail) | Acoustic Craft & Event Mapping |
| :-: | :--- | :--- | :-: | --: | :-: | :--- | :--- |
| 1 | `mus_boss2_eclipse_intro_01.ogg` | `Music` | St | `141,120` | `3.20s` | `-17.30 LUFS / -5.70 dBTP / Cr 14.13 dB` | V5 F-Minor 2-bar Organ/Horns/Mesa Ignition (`0 ms` Loop sync) |
| 2 | `mus_boss2_eclipse_loop_01.ogg` | `Music` | St | `3,386,880` | `76.80s` | `-16.90 LUFS / -6.10 dBTP / Cr 14.10 dB / LRA 5.6 LU` | V5 48-bar 7-Act F-Minor Loop (`cent 847.0 Hz`, `seam 0.00301`) |
| 3 | `mus_boss2_overdrive_stem_01.ogg` | `Music` | St | `3,386,880` | `76.80s` | `-17.00 LUFS / -5.10 dBTP / sub 0.00%` | Stage 2B SATB Choir + Brass + Bells (`140Hz HPF`, `cent 1252.7 Hz`, `+2.24 dB` lift) |
| 4 | `amb_boss2_eclipse_storm_01.ogg` | `Ambience` | St | `1,411,200` | `32.00s` | `-23.50 LUFS / -13.50 dBTP / sub -48.16 dB` | 3-Layer Gothic Storm Bed (`85Hz+ HPF`, `-2.8dB@2.2k`, `seam 0.00082`, 0 hum) |
| 5 | `vo_boss2_ambush_mock_01.wav` | `VO` | Mo | `61,740` | `1.40s` | `-3.20 dBFS / lead 0.39 ms / tail 99.2% / hi 14.8%` | Non-verbal Choir/Contrabass/Ampeg IR mocking tritone descend (`E1`) |
| 6 | `vo_boss2_awakening_roar_01.wav` | `VO` | Mo | `99,225` | `2.25s` | `-3.20 dBFS / lead 0.82 ms / tail 99.6% / hi 13.7%` | Non-verbal apocalyptic Choir/Contrabass/Ampeg IR eclipse roar (`E4`) |
| 7 | `vo_boss2_overdrive_scream_01.wav` | `VO` | Mo | `77,175` | `1.75s` | `-3.20 dBFS / lead 0.41 ms / tail 99.9% / hi 15.2%` | Non-verbal blood-eclipse tritone shriek + tremolo/Ampeg grit (`45%`) |
| 8 | `vo_boss2_final_death_01.wav` | `VO` | Mo | `59,535` | `1.35s` | `-3.20 dBFS / lead 0.14 ms / tail 99.5% / hi 13.1%` | Non-verbal collapsing hollow wail (`F2`, finishes `100 ms` before `F3`) |
| 9 | `sfx_boss2_falsevic_tremor_01.wav` | `SFX_Gameplay` | St | `88,200` | `2.00s` | `-3.20 dBFS / lead 0.14 ms / tail 99.8%` | 4-Zone Timpani/Contrabass/FloorTom/debris subterranean tremor |
| 10 | `sfx_boss2_door_slam_01.wav` | `SFX_Gameplay` | St | `46,305` | `1.05s` | `-3.20 dBFS / lead 0.11 ms / tail 99.7%` | 4-Zone Iron Gate slam (`60Hz HPF`, Taiko/Tubular Bell/Kick/Cathedral) |
| 11 | `sfx_boss2_corpse_levitate_01.wav` | `SFX_Gameplay` | St | `68,355` | `1.55s` | `-3.20 dBFS / lead 0.14 ms / tail 99.9%` | 4-Zone Tremolo Strings/Pipe Organ/Reverse Splash/Arcs (ends by `2.25s`) |
| 12 | `sfx_boss2_heartbeat_riser_01.wav` | `SFX_Gameplay` | St | `70,560` | `1.60s` | `-3.20 dBFS / lead 0.18 ms / tail 99.8%` | Real 5-pair accelerating `80->150 BPM` lub-dub (`Ludwig26Kick` + Contrabass) |
| 13 | `sfx_boss2_eclipse_drop_01.wav` | `SFX_Gameplay` | St | `81,585` | `1.85s` | `-3.20 dBFS / lead 0.16 ms / tail 99.8%` | 4-Zone Zenith Bolt + Iron Downbeat (`Timpani/Tubular/Taiko/Mesa/Kick`) |
| 14 | `sfx_boss2_overdrive_shift_01.wav` | `SFX_Gameplay` | St | `74,970` | `1.70s` | `-3.20 dBFS / lead 0.59 ms / tail 99.8%` | 4-Zone Stage 2B Ignition (`Organ/Brass/Mesa/Splash/Paiste/Kick`) |
| 15 | `sfx_boss2_eclipse_shatter_01.wav` | `SFX_Gameplay` | St | `83,790` | `1.90s` | `-3.20 dBFS / lead 0.11 ms / tail 99.1%` | 4-Zone Storm-Core crystal shatter (`RideBell/Splash/Tubular/Celesta/Kick`) |
| 16 | `sfx_boss2_crown_drop_01.wav` | `SFX_Gameplay` | Mo | `46,305` | `1.05s` | `-3.20 dBFS / lead 0.05 ms / tail 98.9%` | Physics 3-bounce iron/gold (`0.00/0.22/0.38s`) + crystal crack (`0.30s`) |
| 17 | `sfx_boss2_true_victory_01.wav` | `SFX_Gameplay` | St | `211,680` | `4.80s` | `-3.20 dBFS / lead 1.09 ms / tail 100.0%` | **F-Major Picardy Dawn Cadence** (`Tubular F4` + Horns/Strings `DbMaj7->Eb->F` + Harp/Celesta) |
| 18 | `sfx_boss2_plunge_warn_01.wav` | `SFX_Gameplay` | Mo | `22,050` | `0.50s` | `-3.20 dBFS / lead 0.11 ms / tail 99.6%` | `P2_01` Guillotine Dive ascend tell (`60Hz HPF`) |
| 19 | `sfx_boss2_plunge_slam_01.wav` | `SFX_Gameplay` | St | `41,895` | `0.95s` | `-3.20 dBFS / lead 0.11 ms / tail 98.9%` | `P2_01` Guillotine impact slam (`60Hz HPF`) |
| 20 | `sfx_boss2_shockwave_crawl_01.wav` | `SFX_Gameplay` | Mo | `33,075` | `0.75s` | `-3.20 dBFS / lead 0.09 ms / tail 99.4%` | `P2_01` Twin floor shockwave crawl (`60Hz HPF`) |
| 21 | `sfx_boss2_lightning_warn_01.wav` | `SFX_Gameplay` | Mo | `26,460` | `0.60s` | `-3.20 dBFS / lead 0.07 ms / tail 99.6%` | `P2_02` / `P2_ULT` ionization leader tell (`60Hz HPF`) |
| 22 | `sfx_boss2_lightning_strike_01.wav` | `SFX_Gameplay` | Mo | `37,485` | `0.85s` | `-3.20 dBFS / lead 0.11 ms / tail 99.0%` | `P2_02` Lightning strike Var A plasma clap (`60Hz HPF`) |
| 23 | `sfx_boss2_lightning_strike_02.wav` | `SFX_Gameplay` | Mo | `37,485` | `0.85s` | `-3.20 dBFS / lead 0.11 ms / tail 99.0%` | `P2_02` Lightning strike Var B twin-leader fork (`60Hz HPF`) |
| 24 | `sfx_boss2_blink_charge_01.wav` | `SFX_Gameplay` | Mo | `19,845` | `0.45s` | `-3.20 dBFS / lead 0.09 ms / tail 99.0%` | `P2_03` / `P2_05` parry-read chime (`RideBell/Glock/Celesta`, `60Hz HPF`) |
| 25 | `sfx_boss2_blink_slash_01.wav` | `SFX_Gameplay` | Mo | `24,255` | `0.55s` | `-3.20 dBFS / lead 0.11 ms / tail 98.9%` | `P2_03` / `P2_05` crescent cleave (`Splash/Mesa/Kick`, `60Hz HPF`) |
| 26 | `sfx_boss2_crossrend_cast_01.wav` | `SFX_Gameplay` | Mo | `24,255` | `0.55s` | `-3.20 dBFS / lead 0.11 ms / tail 99.4%` | `P2_04` Twin-blade `X` shear (`0.00/0.055s`, `60Hz HPF`) |
| 27 | `sfx_boss2_shard_shatter_01.wav` | `SFX_Gameplay` | Mo | `22,050` | `0.50s` | `-3.20 dBFS / lead 0.05 ms / tail 99.1%` | `P2_PASSIVE` Storm Shard crystal shatter & Vitality Remnant (`60Hz HPF`) |
| 28 | `sfx_boss2_supernova_charge_01.wav` | `SFX_Gameplay` | St | `105,840` | `2.40s` | `-3.20 dBFS / lead 0.16 ms / tail 100.0%` | `P2_ULT` Eclipse Judgement buildup (`Organ/Horns/Timpani/Arcs`, `30Hz HPF`) |
| 29 | `sfx_boss2_supernova_release_01.wav` | `SFX_Gameplay` | St | `92,610` | `2.10s` | `-3.20 dBFS / lead 0.14 ms / tail 99.7%` | `P2_ULT` Beat 3 center detonation (`Taiko/Tubular/Mesa/Kick`, `30Hz HPF`) |
| 30 | `sfx_boss2_interrupt_stagger_01.wav` | `SFX_Gameplay` | Mo | `30,870` | `0.70s` | `-3.20 dBFS / lead 0.14 ms / tail 99.6%` | Air Stomp stagger / Overheat armor crack (`60Hz HPF`) |

### Verified Phase 2 Disk & WebGL RAM Footprint (V5 Leaner than V4!)
- **Phase 2 OGGs (4 files):** `intro 0.06 MB` + `loop 1.34 MB` + `overdrive 1.70 MB` + `storm 0.66 MB` = **`3.76 MB`** total compressed (saves **`1.22 MB`** vs V4's `4.98 MB`!).
- **Phase 2 WAVs (26 files):** `4.87 MB` raw PCM16 on disk (`~1.0–1.5 MB` Unity ADPCM/Vorbis runtime footprint).
- **Total Project Simultaneous Audio RAM:** Well under Windows `48.0 MB` and WebGL `32.0 MB` caps (`> 10 MB` WebGL headroom!).

---

## 4. Production Pipeline, OOM Hygiene & Verification Commands

1. **Single-Threaded Acoustic Pipeline (`tools/`):**
   - `tools/dsp_studio_v5.py`: Single-threaded (`-o synth.cpu-cores=1`), `float32` long-buffer storage, `gc.collect()` between stems, real IR convolution (`Mesa_OS_4x12_V30`, `Fredman_Angled`, `Sneap_Edge`, `Ampeg_V4B_Beta52`), `Cathedral Hall IR` (`180–6200 Hz`), `GothicMetalKit` (AVL-Drumkits CC-BY-SA 3.0), transparent `2.2:1` bus glue + lookahead true-peak limiter + offline `-1.5 dB @ 2.4 kHz` combat pocket.
   - `tools/GeneratePhase2Sfx.py`: Builds all 26 4-Zone WAVs one at a time in-place.
   - `tools/score_boss_phase2_v5.py` + `tools/GeneratePhase2Music.py`: Composes and masters V5 F-Minor Intro (`141,120`), Loop (`3,386,880`), Overdrive (`3,386,880`), and 3-Layer Storm Bed (`1,411,200`).
   - `tools/MasterAudioAssets.ps1`: Offline verification & safety mastering aligned to V5 EBU R128 ceilings (`-17.2 / -2.5`, `-16.5 / -2.5`, `-17.5 / -4.0`, `-23.5 / -4.0`).
   - `tools/phase2_audio_manifest.json`: Full machine-readable DSP proof ledger for all 30 files.
2. **Third-Party Attribution (Required in Ship Credits / Third-Party Notices):**
   - **AVL-Drumkits (`Black_Pearl_5pc` & `Red_Zeppelin_5pc`)** by Glen MacArthur / Bandshed Audio — licensed under **Creative Commons Attribution-ShareAlike 3.0 Unported (CC-BY-SA 3.0)**.
   - **MuseScore General SoundFont (`MuseScore_General.sf3`)** — licensed under **MIT License**.
3. **Verification Commands:**
   - `python -B .ags/cli.py media check audio Assets/_Project/Features/BossDeath/Audio/Phase2 --no-receipt` -> `30/30 PASS (0 FAIL, 0 WARN)`
   - `python -B .ags/cli.py media check audio Assets/_Project/Features/BossDeath/Audio/Phase2/{mus_boss2_eclipse_loop_01,mus_boss2_overdrive_stem_01,amb_boss2_eclipse_storm_01}.ogg --loop --no-receipt` -> `3/3 PASS`
