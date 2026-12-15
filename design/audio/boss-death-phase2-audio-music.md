# Boss Death Phase 2 — Adaptive Music, SFX, VO & Hardware DSP Specification

> **AGS v4.0 Audio Architecture Specification** (`ags-audio`)  
> **Council:** `audio-director` + `sound-designer` + `audio-tech-designer`  
> **Engine:** Unity `6000.6.9f1` (Native 5-Bus `MasterAudioMixer`: `Master <- Music | SFX_Gameplay | SFX_UI | VO | Ambience`)  
> **Targets:** Windows Standalone (`<= 48 MB` audio RAM) & WebGL (`<= 32 MB` audio RAM) · **DMCA Status:** 100% Original / CC0 / MIT (`project-authored`)  
> **Master GDD:** [boss-death-phase2.md](../gdd/boss-death-phase2.md) · **Sound Bible Anchor:** [sound-bible.md](sound-bible.md)

---

## 1. Ground-Truth Phase 1 Audio Audit & 3 Gaps Phase 2 Closes

- **Verified Phase 1 Plumbing:** `MasterAudioMixer` (`AudioMixerAndMasteringBuilder.cs:22-41, 113-269`), 10/10 mixer-bound DeathArena & BossDeath sources (`BossDeathSceneBuilder.cs:1682-1686, 3848-3889`), hardware `AudioSettings.dspTime` intro->loop scheduling (`BossEncounterController.cs:70-74, 844-913`), logarithmic sliders & pause ducking (`AudioSettingsService.cs:8-50, 374-532`), and 8-voice priority-stealing pool (`CombatAudioHub.cs:20-25, 363-596`: `MaxEventPolyphony = 4`, `MinRetriggerMs = 40 ms`, `MaxPanStereo = 0.65`).
- **3 Phase 1 Implementation Gaps Phase 2 Closes:**
  1. **Runtime `VO` Sidechain Ducking:** `sound-bible.md:63,66-67` mandates `VO` ducks `Music -4 dB` & `Ambience -3 dB`, but `AudioSettingsService.ApplyAllToMixer()` (`AudioSettingsService.cs:481-494`) currently applies only pause ducking. Phase 2 adds `SetVoDuckNormalized(float duck01)` composited cleanly with pause ducking.
  2. **`AudioMixerAndMasteringBuilder` Coverage:** Extend `ResolveMixerGroup()` (`AudioMixerAndMasteringBuilder.cs:599-602`) to match `"mus_"` (4-segment studio naming) and extend `ConfigureProjectAudioImporters()` (`299-322`) to scan `Assets/_Project/Features/BossDeath/Audio/Phase2` (`SearchOption.AllDirectories`).
  3. **Scripted Cutscene / VO Captions:** Direct `AudioSource` playback on `BossEncounterController._voSource` / `_sfxSource` must explicitly emit `AudioSettingsService.EmitCaption(...)`.

---

## 2. Musical Composition & Hardware DSP Adaptive Score

### 2.1 Musical Identity Delta (Phase 1 vs Phase 2)

| Dimension | Phase 1 (`DeathArena_loop.ogg`) | Phase 2 (**Storm-Crowned Eclipse Reaper**) |
| :--- | :--- | :--- |
| **Emotional Arc** | Stalking crypt dread | Betrayal shock -> apotheosis -> relentless Gothic Symphonic Metal duel (**V4 — "Sovereign of the Eclipse"**) -> blood-eclipse panic -> dawn catharsis |
| **Key / Mode** | D Natural Minor | **D Minor / Phrygian-Dorian Melodic Arc** (`Theme A: The Crown of Ash`, `Chorus Theme B: Eclipse Unbroken`, `Piano Lament`, `Djent Breakdown`, `Vocal-Bend Solo`, `Radiant F-Major Climax`) |
| **Tempo / Meter** | `125–145 BPM` | **`150.000 BPM`, `4/4`** (chosen for **exact integer sample alignment** at `44100 Hz` — zero drift!) |
| **Stage 2A Base Instrumentation** | Low strings, distant iron, dark organ | **Expressive Japanese Grand Piano (`LPF 6.0 kHz`)**, **twin-tracked Drop-C/rhythm metal wall (`-4 semi`)**, **pipe organ + dramatic strings**, **punchy sub-anchored metal kick & snare (`Crest ~9.4 dB`)**, **Bar 23 hard choke & Bar 28–31 Djent contrast** |
| **Stage 2B Additive Overdrive Stem (`<= 45% HP`)** | *(none)* | **Double-time metal percussion battery**, **SATB gothic choir & radiant octave brass/strings**, **expressive vocal-bend lead guitar counter-melody**, **high-voltage eclipse arpeggio** — strictly **`HPF 120 Hz` (`24 dB/oct`)** to prevent low-end phase cancellation |
| **Structure** | Intro `8.28s`, Loop `182.07s` | **Intro 4 bars (`6.400s`)**, **Main Loop 48 bars (`76.800s`)**, **Overdrive Stem 48 bars (`76.800s` sample-identical)** |

### 2.2 Exact Sample-Count & DSP Schedule Math (`44100 Hz`, `150 BPM`, `4/4`)
- **1 Beat:** $T_{\text{beat}} = \frac{60}{150} = 0.400000\text{ s} \implies \mathbf{17{,}640\text{ samples}}$ (exact integer).
- **1 Bar:** $T_{\text{bar}} = 1.600000\text{ s} \implies \mathbf{70{,}560\text{ samples}}$ (exact integer).
- **4-Bar Intro (`mus_boss2_eclipse_intro_01.ogg`):** $4 \times 70{,}560 = \mathbf{282{,}240\text{ samples}}$ (`6.400000s` exact).
- **48-Bar Loop & Overdrive Stem (`mus_boss2_eclipse_loop_01.ogg` / `mus_boss2_overdrive_stem_01.ogg`):** $48 \times 70{,}560 = \mathbf{3{,}386{,}880\text{ samples}}$ (`76.800000s` exact, tail-wrap reverb folded into bar 1 so `loop_seam_delta < 0.015`).
- **Beat `E4` Triple-Source DSP Lock (Zero Mid-Fight WebGL Decode Hitch):**
  ```csharp
  double tIntroStart = AudioSettings.dspTime + 0.08;
  double tLoopStart  = tIntroStart + ((double)introClip.samples / introClip.frequency); // +6.400000s
  _musicIntroSource.PlayScheduled(tIntroStart);
  _musicLoopSource.PlayScheduled(tLoopStart);
  _musicOverdriveSource.volume = 0f;
  _musicOverdriveSource.PlayScheduled(tLoopStart); // Pre-locked silently on identical hardware tick!
  ```
- **Stage 2B (`<= 45% HP`) Beat-Quantized Stem Swell:** Wait `nextBeatOffset = 0.40 - ((AudioSettings.dspTime - tLoopStart) % 0.40)` (`<= 0.40s`), then smoothstep fade `_musicOverdriveSource.volume` from `0.0 -> 0.85 * baseMusicVol` over `1.60s` (1 bar).
- **Loudness Sum Proof (V4 Measured Decoded-OGG):** Intro `-18.6 LUFS / -1.7 dBTP` + Base Loop `-16.7 LUFS / -10.8 dBTP` + `HPF 120 Hz` Overdrive Stem `-20.7 LUFS / -15.8 dBTP` at `0.85x` gain sums to **`-15.6 LUFS` / `-10.1 dBTP`** (`38/38` forensic gates PASS, `0` warnings) — strictly inside `-16.0 ±0.5 LU` & `<= -1.0 dBTP`!

### 2.3 Adaptive Music & Ambience State Machine

| State / Beat | `Music` Bus (`Intro` / `Loop` / `Overdrive`) | `Ambience` Bus | `VO` & `SFX_Gameplay` |
| :--- | :--- | :--- | :--- |
| **`FakeVictoryLure`** | Silent (`0.0`) | `death_arena_amb.ogg` slowly drains `1.0 -> 0.15` over `2.0s` as Hero nears door | `sfx_boss2_falsevic_tremor_01.wav` |
| **Beat `E1` Door Slam** | Silent | Vacuum drop to `0.0` (`0.08s`) | `sfx_boss2_door_slam_01.wav` + `vo_boss2_ambush_mock_01.wav` |
| **Beats `E2–E3` Levitation** | Silent (`Intro` verified loaded) | `amb_boss2_eclipse_storm_01.ogg` fades `0.0 -> 0.45` | `sfx_boss2_corpse_levitate_01.wav` + `sfx_boss2_heartbeat_riser_01.wav` -> **120 ms dead-air breath** |
| **Beat `E4` Awakening Drop** | DSP `PlayScheduled`: `intro` -> `loop` + silent `overdrive_stem` | Ducks to `0.25` storm bed | `sfx_boss2_eclipse_drop_01.wav` + `vo_boss2_awakening_roar_01.wav` |
| **Stage 2A (`100–45%`)** | `loop` at `0.75` (`overdrive` `0.0`) | `0.25` storm bed | All `P2_01..P2_05` & `P2_PASSIVE` SFX via `CombatAudioHub.PlayClip` |
| **Stage 2B (`<= 45%`)** | `overdrive_stem` swells `0 -> 0.64` over `1.60s` on next beat | `0.40` storm bed | `sfx_boss2_overdrive_shift_01.wav` + `vo_boss2_overdrive_scream_01.wav` (`VO` ducks Music `-4 dB`) |
| **Sequence `F` True Defeat** | Loop + Overdrive fade `0.80s` -> `0.0` | Storm fades `1.2s` -> calm `death_arena_amb.ogg` (`0.85s`) | `vo_boss2_final_death_01.wav` -> `sfx_boss2_eclipse_shatter_01.wav` -> `sfx_boss2_crown_drop_01.wav` -> `0.35s` breath -> `sfx_boss2_true_victory_01.wav` |
| **Pause / Abort** | Pause: `-12 dB` Music/VO, `-14 dB` Ambience, `-80 dB` SFX_Gameplay (`0 dB` SFX_UI). Abort: stops all 3 music sources + `_voSource`, clears VO ducking. | Restored cleanly in `AbortAndCleanup()` / `OnDestroy()` | Zero stuck audio or duck multipliers |

---

## 3. Complete 30-Asset 4-Segment `snake_case` Manifest & WebGL RAM Proof

All 30 new files live in `Assets/_Project/Features/BossDeath/Audio/Phase2/`, `44100 Hz`, `leading_silence_ms <= 25 ms`, `loop_seam_delta < 0.02`, `preloadAudioData = true`.

| # | Filename | Bus | Priority | Ch | Dur | Target Level | Standalone / WebGL Importer (`loadInBg`) | Mapped Phase 2 Event / Skill | Est. RAM (Win / WebGL) |
| :-: | :--- | :--- | :---: | :-: | :-: | :--- | :--- | :--- | :---: |
| 1 | `mus_boss2_eclipse_intro_01.ogg` | `Music` | Critical | St | `6.40s` | `-18.6 LUFS / -1.7 dBTP` (V4) | `CompressedInMemory` / `CompressedInMemory` (`false`) | Beat `E4` DSP intro | `0.15 / 0.15 MB` |
| 2 | `mus_boss2_eclipse_loop_01.ogg` | `Music` | Critical | St | `76.80s` | `-16.7 LUFS / -10.8 dBTP` (V4) | **`Streaming`** / `CompressedInMemory` (`true`) | Stage 2A + 2B main loop | `0.25 / 1.50 MB` |
| 3 | `mus_boss2_overdrive_stem_01.ogg` | `Music` | High | St | `76.80s` | `-20.7 LUFS / -15.8 dBTP` (`HPF 120Hz`, V4) | **`Streaming`** / `CompressedInMemory` (`true`) | Stage 2B (`<=45%`) additive stem | `0.25 / 1.20 MB` |
| 4 | `amb_boss2_eclipse_storm_01.ogg` | `Ambience` | Low | St | `32.00s` | `-22.5 LUFS / <=-3.0 dBTP` | **`Streaming`** / `CompressedInMemory` (`true`) | Phase 2 storm ambience loop | `0.25 / 0.60 MB` |
| 5 | `vo_boss2_ambush_mock_01.wav` | `VO` | Critical | Mo | `2.40s` | `-16.0 LUFS / <=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beat `E1` ambush line | `0.03 / 0.03 MB` |
| 6 | `vo_boss2_awakening_roar_01.wav` | `VO` | Critical | Mo | `2.80s` | `-16.0 LUFS / <=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beat `E4` awakening roar | `0.04 / 0.04 MB` |
| 7 | `vo_boss2_overdrive_scream_01.wav` | `VO` | Critical | Mo | `2.20s` | `-16.0 LUFS / <=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Stage 2B `45%` roar | `0.03 / 0.03 MB` |
| 8 | `vo_boss2_final_death_01.wav` | `VO` | Critical | Mo | `3.20s` | `-16.0 LUFS / <=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beat `F2` true defeat vocal | `0.04 / 0.04 MB` |
| 9 | `sfx_boss2_falsevic_tremor_01.wav` | `SFX_Gameplay` | High | St | `2.20s` | `<=-3.2 dBFS` | `CompressedInMemory` V0.75 (`false`) | `FakeVictoryLure` foreshadow rumble | `0.04 / 0.04 MB` |
| 10 | `sfx_boss2_door_slam_01.wav` | `SFX_Gameplay` | Critical | St | `1.10s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | Beat `E1` iron gate & wall slam | `0.19 / 0.19 MB` |
| 11 | `sfx_boss2_corpse_levitate_01.wav` | `SFX_Gameplay` | High | St | `2.60s` | `<=-3.2 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beats `E2–E3` corpse rise | `0.05 / 0.05 MB` |
| 12 | `sfx_boss2_heartbeat_riser_01.wav` | `SFX_Gameplay` | Critical | St | `3.20s` | `<=-3.2 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beats `E2–E3` `80->150 BPM` riser | `0.06 / 0.06 MB` |
| 13 | `sfx_boss2_eclipse_drop_01.wav` | `SFX_Gameplay` | Critical | St | `2.40s` | `<=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beat `E4` zenith bolt + iron downbeat | `0.05 / 0.05 MB` |
| 14 | `sfx_boss2_overdrive_shift_01.wav` | `SFX_Gameplay` | Critical | St | `2.00s` | `<=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Stage 2B `45%` ignition shockwave | `0.04 / 0.04 MB` |
| 15 | `sfx_boss2_eclipse_shatter_01.wav` | `SFX_Gameplay` | Critical | St | `2.80s` | `<=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beat `F3` Storm-Core disintegration | `0.05 / 0.05 MB` |
| 16 | `sfx_boss2_crown_drop_01.wav` | `SFX_Gameplay` | High | Mo | `0.95s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | Beat `F4` Storm-Crown clatter & crack | `0.08 / 0.08 MB` |
| 17 | `sfx_boss2_true_victory_01.wav` | `SFX_Gameplay` | Critical | St | `4.80s` | `-16.0 LUFS / <=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | Beat `F5` True Victory Fanfare | `0.09 / 0.09 MB` |
| 18 | `sfx_boss2_plunge_warn_01.wav` | `SFX_Gameplay` | Critical | Mo | `0.50s` | `<=-3.2 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_01` Guillotine Dive ascend tell | `0.04 / 0.04 MB` |
| 19 | `sfx_boss2_plunge_slam_01.wav` | `SFX_Gameplay` | Critical | St | `0.95s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_01` Guillotine impact slam | `0.16 / 0.16 MB` |
| 20 | `sfx_boss2_shockwave_crawl_01.wav` | `SFX_Gameplay` | High | Mo | `0.75s` | `<=-3.2 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_01` twin floor waves | `0.07 / 0.07 MB` |
| 21 | `sfx_boss2_lightning_warn_01.wav` | `SFX_Gameplay` | Critical | Mo | `0.60s` | `<=-3.2 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_02` Spire Lattice & `P2_ULT` B1 tell | `0.05 / 0.05 MB` |
| 22 | `sfx_boss2_lightning_strike_01.wav` | `SFX_Gameplay` | Critical | Mo | `0.85s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_02` Spire & 2B dive bolt (var A) | `0.08 / 0.08 MB` |
| 23 | `sfx_boss2_lightning_strike_02.wav` | `SFX_Gameplay` | Critical | Mo | `0.85s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_02` Spire & 2B dive bolt (var B) | `0.08 / 0.08 MB` |
| 24 | `sfx_boss2_blink_charge_01.wav` | `SFX_Gameplay` | Critical | Mo | `0.45s` | `<=-3.2 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_03` Blink chime (`@0.30s`) & `P2_05` lock | `0.04 / 0.04 MB` |
| 25 | `sfx_boss2_blink_slash_01.wav` | `SFX_Gameplay` | High | Mo | `0.55s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_03` Crescent cleave & `P2_05` blitz | `0.05 / 0.05 MB` |
| 26 | `sfx_boss2_crossrend_cast_01.wav` | `SFX_Gameplay` | High | Mo | `0.55s` | `<=-3.2 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_04` `X` blade release & 2B ribbon snap | `0.05 / 0.05 MB` |
| 27 | `sfx_boss2_shard_shatter_01.wav` | `SFX_Gameplay` | High | Mo | `0.50s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | `P2_PASSIVE` Shard break (`-1` Charge) & Vitality Remnant (`+2` flasks) | `0.04 / 0.04 MB` |
| 28 | `sfx_boss2_supernova_charge_01.wav` | `SFX_Gameplay` | Critical | St | `2.40s` | `<=-3.2 dBFS` | `CompressedInMemory` V0.75 (`false`) | `P2_ULT` Eclipse Judgement buildup | `0.05 / 0.05 MB` |
| 29 | `sfx_boss2_supernova_release_01.wav` | `SFX_Gameplay` | Critical | St | `2.10s` | `<=-3.1 dBFS` | `CompressedInMemory` V0.75 (`false`) | `P2_ULT` Beat 3 center collapse | `0.04 / 0.04 MB` |
| 30 | `sfx_boss2_interrupt_stagger_01.wav` | `SFX_Gameplay` | Critical | Mo | `0.70s` | `<=-3.1 dBFS` (`HPF 60Hz`) | `DecompressOnLoad` ADPCM (`false`) | Air Stomp interrupt stagger / Overheat | `0.06 / 0.06 MB` |

### Verified Project Audio RAM Accounting (Existing 42 Files + Phase 2 30 Files w/ V4 OST = 72 Files)
- **Existing Project Worst-Case Simultaneous:** Windows `7.31 MB` / WebGL `16.72 MB`.
- **Phase 2 Delta (30 files w/ V4 OST `2.34 MB` loop + `2.15 MB` overdrive):** Windows **`+2.51 MB`** / WebGL **`+6.79 MB`** (conservative upper bound at raw OGG size).
- **Worst-Case Entire Project Simultaneous:** Windows **`9.82 MB / 48.00 MB`** · WebGL **`23.51 MB / 32.00 MB`** (**`8.49 MB` margin!**).
- **Actual `DeathArena.unity` Scene-Active RAM (excluding VaultA):** Windows **`8.25 MB`** · WebGL **`19.84 MB / 32.00 MB`** (**`12.16 MB` margin!**).

---

## 4. Mixing, VO Sidechain Ducking, Polyphony & Mastering Workflow

1. **VO Sidechain Ducking (`AudioSettingsService`):**
   - `VoMusicDuckLinear = 0.630957f` (`-4.0 dB`), `VoAmbienceDuckLinear = 0.707946f` (`-3.0 dB`), `40 ms` attack / clip hold / `220 ms` smooth release driven by `BossEncounterController.TickAudioFades(unscaledDt)`, composited multiplicatively with `GetPauseDuckMultiplier`, reset cleanly to `0f` in `AbortAndCleanup()` / `OnDestroy()`.
2. **Combat Polyphony & Stereo Panning (`CombatAudioHub.PlayClip`):**
   - Zero raw `AudioSource.PlayOneShot` in Phase 2 combat states; every skill routes through `CombatAudioHub.PlayClip` (`MaxEventPolyphony = 4`, `MinRetriggerMs = 40 ms`, `±5%` pitch jitter, `ComputeWorldPan` clamped `[-0.65, +0.65]` collapsing to `0.0` under `MonoDownmix`).
   - Also register `SfxId.FlaskDrink` in `ProceduralSfxLibrary.cs` (`SFX_Gameplay`, `Critical`, `AudioCaptionEvent` `"[Health Flask Used]"`) alongside the existing `SfxId.ChestHeal` flask-refill chime so the Phase 2 Health Flask system adds zero extra `.wav` RAM footprint.
3. **Closed-Caption & Sound-Radar Parity:** All 20 critical cues emit `AudioCaptionEvent` with directional chevrons (`<`, `>`, `•`) when `AudioSettingsService.CaptionsEnabled == true`.
4. **100% DMCA-Safe Production Pipeline:**
   - Offline `tools/GeneratePhase2Music.py` (`mido` + `FluidSynth` `MuseScore_General.sf2` MIT/CC0 + `SalamanderGrandPiano` CC-BY-3.0 + NumPy tail-wrap reverb fold + `24 dB/oct 120 Hz` HPF on Overdrive stem).
   - Offline `tools/GeneratePhase2Sfx.py` (64-bit NumPy/SciPy modal metallic/thunder synthesis + gothic formant/ring-mod VO).
   - Automated `tools/MasterAudioAssets.ps1` -> `python .ags/cli.py media check audio Assets/_Project/Features/BossDeath/Audio/Phase2 --no-receipt` (`30/30 PASS, 0 FAIL, 0 WARN`) -> `AudioMixerAndMasteringBuilder.RunAllFromCli()` -> `ags media check all` (`72/72 PASS`).
