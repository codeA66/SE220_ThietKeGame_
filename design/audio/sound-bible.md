# Sound Bible: SE220_ThietKeGame_ (Prisoners' Quarters & VaultA Sanctuary)

- **Framework:** Agents Game Studio (AGS v4.0.0 — `ags-audio`)
- **Engine:** Unity `6000.6.9f1` (Native `AudioSource` + `AudioSettings.dspTime` hardware DSP clock)
- **Genre:** `roguelike-arpg` (Dead Cells-inspired 2D gothic pixel-art dungeon)
- **Style Bible Reference:** `design/art/style-bible.yaml` (`audio.*`)
- **Gate Status:** Reviewed by independent read-only Audio Director (`AU-SOUND-BIBLE`: VaultA fixes applied; project-wide `AudioMixer` / `CombatAudioHub` global bus refactor & `accessibility-requirements.md` explicitly tracked as deferred beyond VaultA scope)

---

## Audio Vision

### Sonic Identity
The prison corridors sound cold, damp, metallic, and taut — echoing with steel blades, distant chains, and damp bedrock. Crossing the cracked western breach into **`Room_VaultA`** (*"Bức Họa Không Đề Tên"*) flips the entire acoustic world into a timeless, sunlit gothic sanctuary: intimate felt-damped grand piano, weeping solo cello, crystalline orchestral harp & celesta, whispered cathedral choir, soft stone vault air, and gently crackling brass candelabra flames.

### Audio Pillars
1. **Sacred Contrast (Prison vs. Sanctuary):** Exiting the damp prison corridor immediately ducks `CombatAudioHub` dungeon ambience (`0.5s`) into breathless stone-cathedral quiet before the emotional musical reveal blooms.
2. **Sample-Accurate Cinematic Emotion (`AudioSettings.dspTime`):** The first encounter with `WallTapestry_04` plays a bespoke 4-bar (`10.000s`) Intro Reveal synchronized to `ChamberFramingSequence` (piano whisper -> solo cello rise -> sunlit choir/strings apex at portrait hold -> tender dominant cadence) that chains sample-accurately on the hardware DSP clock into a 28-bar (`70.000s`) reverb-wrapped Sanctuary Loop with zero click, gap, or loudness jump.
3. **Zero Silent Verbs (Diegetic & Tactile Polish):** Every sanctuary discovery, threshold crossing, candelabra proximity, and lore-tablet inspection carries subtle, non-fatiguing acoustic feedback matching the pixel-art gothic tone.

### Reference Games / Media
| Reference | What to Take From It | What to Avoid |
|---|---|---|
| *Hollow Knight* (*Resting Grounds / City of Tears*) | Spacious 3/4 felt piano phrasing, weeping solo cello counter-melodies, generous rests & cathedral reverberation | Overly dense busy ostinatos that compete with stillness |
| *Dark Souls* (*Firelink Shrine / Majula*) | Bittersweet harmonic longing, gentle room-tone silence on entry, iconic discovery resonance | Muddy sub-bass drone or abrupt 30s loop resets |
| *Dead Cells* (*Prisoners' Quarters / High Peak Castle*) | Crisp combat/sanctuary bus separation, immediate ducking on special transitions, zero clipping | Harsh metallic synth leads inside an intimate tribute room |

---

## Music Direction

### Style and Genre
- **VaultA Sanctuary Theme — *"An Untitled Portrait (Bức Họa Không Đề Tên)"*:** Gothic chamber nocturne / slow sarabande waltz in **D Minor / D Dorian**, `3/4` meter at **`72 BPM`** (`2.500s / bar`).
- **Structure:**
  - `music_vaulta_sanctuary_intro.ogg` (`4 bars = 10.000s`): Synced to `ChamberFramingSequence` (`Bar 0` arrival `Dm9` -> `Bar 1` camera rise `Bbmaj7` + Solo Cello -> `Bar 2` sunlit apex hold on `WallTapestry_04` `Fmaj7->C/E` + Strings/Choir/Celesta -> `Bar 3` settling cadence `Gm9->Asus4->A7`).
  - `music_vaulta_sanctuary_loop.ogg` (`28 bars = 70.000s`, 2-cycle cathedral-reverb-wrapped render):
    - **Section A (0–20s):** Intimate Felt Piano + sparse Harp + warm Cello roots.
    - **Section A' (20–40s):** Upper Piano melody + singing Solo Cello counter-melody + `pp` Strings.
    - **Section B (40–60s):** Sunlit stained-glass bloom (full Felt Piano + soaring tenor Cello + Strings + Ethereal Choir Aahs + Celesta droplets).
    - **Section C (60–70s):** Gentle ebb with descending Harp arpeggio resolving via `Asus4->A7` into `Bar 0` (`Dm9`) with natural reverb tail carryover.

### Instrumentation Palette & Provenance (Streamer/DMCA-Safe)
- **Core Instruments:**
  - **Felt-Shaped Grand Piano:** Rendered from **Salamander Grand Piano V3** (Yamaha C5 multi-velocity acoustic samples, Alexander Holm, **CC-BY-3.0**) or **MuseScore General** Grand Piano (MIT/CC0), shaped with studio felt-warmth EQ (`-2.0 dB @ 260 Hz`, `+2.4 dB @ 2.2 kHz`, `-2.6 dB` shelf `> 6.8 kHz`) and 2.85s stereo stone-cathedral convolution reverb.
  - **Solo Cello:** Rendered from **MuseScore General** (MIT/CC0) with per-note interpolated `CC11` bowing arcs and delayed `CC1` vibrato.
- **Accent Instruments:** Orchestral Harp, Celesta, Warm Slow Strings, Ethereal Choir Aahs (**MuseScore General**, MIT/CC0) — used sparingly for emotional contrast and discovery shimmer.
- **Composition Provenance:** Original composition authored for `SE220_ThietKeGame_` (zero copyrighted third-party recordings; 100% Streamer/DMCA-safe).
- **Avoid:** Dry sine-wave synthesizers, brickwalled compression, distorted percussion, or short `< 45s` music loops.

### Adaptive Music System (Unity `AudioSettings.dspTime` Hardware Clock)
| Game State | Music Behavior | Transition |
|---|---|---|
| Prison Corridor (`Room_AB..W3`) | `CombatAudioHub` dungeon ambient (`AmbientVolume = 0.18`) | Ducks to `0.0` over `0.5s` on entering `Room_VaultA` |
| VaultA First Entry (Pre-Framing) | Cathedral room-tone (`amb_vaulta_cathedral_loop.ogg`) + twin 3D spatial candle crackle (`amb_vaulta_candle_crackle_loop.ogg`); music silent for sacred anticipation | Triggers `ChamberFramingSequence` at `x = 183.85` |
| VaultA Framing Reveal (One-Shot) | `VaultA_IntroAudio` (`music_vaulta_sanctuary_intro.ogg`) starts via `PlayScheduled(dspStart)` while `VaultA_ChamberAudio` (`music_vaulta_sanctuary_loop.ogg`) is sample-accurately chained via `PlayScheduled(dspStart + introDuration)` | Seamless sample-accurate DSP handoff at `10.000s` (zero `Time.deltaTime` drift!) |
| VaultA Free Exploration / Re-Visit | `VaultA_ChamberAudio` loops `music_vaulta_sanctuary_loop.ogg` (`70.0s`) + cathedral ambience + spatial candle crackle | Re-entry fades loop in over `0.6s`; exit fades all VaultA stems to `0.0` over `0.5s` and restores dungeon ambient over `0.6s` |
| Run End / Disable | Immediate stop & cleanup of all VaultA music sources | Restores `CombatAudioHub` ambient multiplier cleanly |

### Music Rules
- Sanctuary main loop is `70.0s` (`28 bars`) with natural cathedral reverb carryover from Bar 28 into Bar 1 (near-zero seam jump, zero loudness dip).
- Intro and Loop share an identical mastering gain reference (`-16.0 LUFS` on loop, `-1.2 dBTP` ceiling) so the DSP handoff has `0.0 dB` level step.
- Zero `Time.deltaTime` beat accumulation: `Intro -> Loop` chaining uses `AudioSettings.dspTime` + `PlayScheduled`.

---

## Sound Effects & Silent-Action Audit (VaultA)

### VaultA Interactive SFX & Spatial Ambience Sheet
| Event / Verb | Asset File | Format / LoadType | Target Level | Spatial / Polyphony |
|---|---|---|---|---|
| Secret Wall Break (`CrackedMasonry`) | `sfx_vaulta_secret_reveal_01.wav` (+ `SfxId.StompImpact`) | 44.1kHz 16-bit Stereo WAV / `DecompressOnLoad` | `-3.2 dBFS` peak | 2D one-shot (max 1 voice, one-shot wall) |
| Enter Sanctuary (`PassageTransition` enter) | `sfx_vaulta_passage_enter_01.wav` | 44.1kHz 16-bit Stereo WAV / `DecompressOnLoad` | `-4.0 dBFS` peak | 2D one-shot (guarded by `IsTransitioning`) |
| Exit Sanctuary (`PassageTransition` exit) | `sfx_vaulta_passage_exit_01.wav` | 44.1kHz 16-bit Stereo WAV / `DecompressOnLoad` | `-4.5 dBFS` peak | 2D one-shot (guarded by `IsTransitioning`) |
| Open Lore Banner (`WallInscription` open) | `sfx_vaulta_inscription_open_01.wav` | 44.1kHz 16-bit Stereo WAV / `DecompressOnLoad` | `-6.2 dBFS` peak | 2D UI one-shot (`min_retrigger_ms >= 80ms`, `±3%` pitch jitter) |
| Close Lore Banner (`WallInscription` close) | `sfx_vaulta_inscription_close_01.wav` | 44.1kHz 16-bit Stereo WAV / `DecompressOnLoad` | `-6.2 dBFS` peak | 2D UI one-shot (`min_retrigger_ms >= 80ms`, `±3%` pitch jitter) |
| Sanctuary Cathedral Air (`Room_VaultA`) | `amb_vaulta_cathedral_loop.ogg` | 44.1kHz Stereo OGG / `Streaming` | `-22.5 LUFS` | 2D ambient bed (active only while `Room_VaultA` active) |
| Twin Brass Candelabras (`Candelabra_W/E`) | `amb_vaulta_candle_crackle_loop.ogg` | 44.1kHz Mono OGG / `CompressedInMemory` | `-22.0 LUFS` | **3D Spatial** (`spatialBlend=1.0`, Logarithmic rolloff `min=0.9u, max=5.8u`, staggered phase) |

### Audio Feedback Priority & Voice-Stealing Contract
1. **Critical (Never Stolen, Priority `0–32`):** Player Hurt, Boss Telegraphs, Parry.
2. **High (Priority `64`):** Combat Attacks, `sfx_vaulta_secret_reveal_01`, `sfx_vaulta_passage_*`, UI Confirm (`sfx_vaulta_inscription_*`).
3. **Normal (Priority `128`):** Sanctuary Music (`VaultA_IntroAudio`, `VaultA_ChamberAudio`), Enemy Hits, Pickups.
4. **Low (Priority `192–220`, steal quietest first):** `amb_vaulta_cathedral_loop`, `amb_vaulta_candle_crackle_loop` (max 2 voices), Footsteps.
- **Anti-Machine-Gun Guard:** Per-event polyphony capped at `<= 4` (`WallInscription` enforces `>= 80ms` retrigger cooldown and `±3%` pitch variation).

---

## Mixing

### Mix Bus Structure (Logical Native Routing — Project-Wide `AudioMixer` Deferred)
| Bus | Content | Target Integrated / Peak | Runtime Gain |
|---|---|---|---|
| Master | Full mix | `<= -1.0 dBTP` ceiling | `1.0` |
| Music | `music_vaulta_sanctuary_intro/loop` (`VaultA_IntroAudio`, `VaultA_ChamberAudio`) | `-16.0 LUFS` / `-1.15 dBTP` | `0.62` (faded smoothly) |
| SFX_Gameplay | `sfx_vaulta_secret_reveal`, `sfx_vaulta_passage_*` (`VaultA_SfxAudio`) | `-3.0` to `-4.5 dBFS` peak | `0.78–0.85` |
| SFX_UI | `sfx_vaulta_inscription_open/close` (isolated `VaultA_UiAudio` — prevents pitch mutation leaking onto gameplay SFX) | `-6.0 dBFS` peak | `0.68` |
| VO | Reserved for future spoken dialogue / narrator cues (silent in VaultA sanctuary) | `-16.0 LUFS` / `-1.0 dBTP` | N/A (reserved) |
| Ambience | `amb_vaulta_cathedral_loop`, `amb_vaulta_candle_crackle_loop` | `-22.0 LUFS` / `-1.2 dBTP` | `0.34` (room-tone), `0.42` (3D candles) |

### Mixing Rules
- Dungeon `CombatAudioHub` ambient is ducked to `0.0` while inside `Room_VaultA` and restored smoothly on exit (`0.6s`) or on run end/disable.
- Music preserves wide acoustic dynamic range (`~12–13 dB` bar-to-bar emotional range from quiet Section A to sunlit Section B bloom) using a transparent soft-knee peak guard (`-3.0 dBFS -> -1.15 dBTP`) to achieve `-16.0 LUFS` integrated loudness cleanly.
- Decaying transient one-shot SFX (`sfx_vaulta_*`, including the `2.45s` decaying harp/celesta secret-reveal chime) use peak normalization (`-3.2` to `-6.2 dBFS`) + `60 Hz` HPF + `6ms` anti-click tail fade rather than gated EBU R128 `loudnorm`, while all sustained music & ambience beds use EBU R128 integrated loudness.
- **Deferred Project-Wide Audio Scope:** Authoring a unified Unity `AudioMixer` asset (wiring all non-VaultA gameplay/boss/enemy sources and sidechain compressors), adding `max_event_polyphony` / `min_retrigger_ms` guards inside `CombatAudioHub.cs`, and authoring `design/accessibility-requirements.md` are tracked outside the isolated `Room_VaultA` polish branch to avoid touching shared core systems while Boss Death is active.

---

## Technical Specifications

### Format Requirements & Memory Budget
| Type | Format | Sample Rate | Channels | Unity `AudioClipLoadType` | Budget |
|---|---|---|---|---|---|
| Music (`> 10s`) | OGG Vorbis (`q7`) | `44100 Hz` | Stereo | `Streaming` | `< 2.5 MB` disk / negligible RAM |
| Ambience Loops (`12–24s`) | OGG Vorbis (`q7`) | `44100 Hz` | Stereo (bed) / Mono (3D) | `Streaming` / `CompressedInMemory` | `< 0.8 MB` |
| Short SFX (`< 2.5s`) | PCM16 WAV | `44100 Hz` | Stereo | `DecompressOnLoad` | `< 1.2 MB` total RAM |
| Legacy Compatibility | `RoomAmbient_VaultA.wav` | `44100 Hz` | Stereo | `CompressedInMemory` | Upgraded in-place (GUID preserved) |

### Naming Convention
All new VaultA audio assets strictly follow AGS 4-segment studio naming:
- `music_vaulta_sanctuary_intro.ogg`, `music_vaulta_sanctuary_loop.ogg`
- `amb_vaulta_cathedral_loop.ogg`, `amb_vaulta_candle_crackle_loop.ogg`
- `sfx_vaulta_secret_reveal_01.wav`, `sfx_vaulta_passage_enter_01.wav`, `sfx_vaulta_passage_exit_01.wav`, `sfx_vaulta_inscription_open_01.wav`, `sfx_vaulta_inscription_close_01.wav`

---

## Accessibility
- Every VaultA audio event has a clear synchronized visual counterpart:
  - `sfx_vaulta_secret_reveal_01` -> cracked wall debris burst + fissure reveal + `[E] Vào` 9-slice badge.
  - `sfx_vaulta_passage_enter/exit` -> smooth `ScreenFadeOverlay` curtain transition.
  - `music_vaulta_sanctuary_intro` -> letterbox bars + camera pan/zoom onto `WallTapestry_04` + dust motes/petals.
  - `sfx_vaulta_inscription_open/close` -> fade-in/out of `Bức Họa Không Đề Tên` 9-slice lore banner.
- `design/accessibility-requirements.md` is not yet authored project-wide (audio caption hooks / per-bus volume UI sliders remain tracked for future Settings UI work).
