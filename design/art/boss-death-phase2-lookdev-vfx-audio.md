# Boss Death Phase 2 — Look-Dev, VFX, Color Script & Audio Delta Spec

> **AGS v4.0 Art/VFX/Audio Pre-Production Blueprint** (`ags-vfx` + `ags-audio`)  
> **Anchors:** `design/art/style-bible.yaml` (2D Gothic Dark Fantasy, `32 PPU` Point Uncompressed `bottom_center` Boss/VFX, `24 PPU` Cathedral tiles, ACES tonemapper, Bloom threshold **`1.05`** locked per `style-bible.yaml:28`), `design/art/juice-matrix.md`, `design/audio/sound-bible.md`.  
> **Scope:** Locks the visual, shader, VFX, and audio delta separating Phase 2 from Phase 1 before `feat/boss-death-phase2` implementation begins.

---

## 1. Phase 1 -> Phase 2 Cathedral Color Script Shift & `style-bible.yaml` Compliance

> **Palette Gate Guardrail (`media check sprite`, `max_delta_e: 28`):** All Phase 2 sprite swatches MUST map within `Delta-E <= 28` of the locked `style-bible.yaml` crimson/amber/indigo accents (`#0E0D14`, `#3D1622`, `#D12F3F`, `#D9A74A`, `#F4EFE6`), OR formally register the Phase 2 eclipse sub-palette in `style-bible.yaml` at Checkpoint #1 of `feat/boss-death-phase2` before importing any Phase 2 PNGs.

| Zone / Layer | Phase 1: *Spectral Vigil* | False-Victory Interlude (Corpse on Floor) | Phase 2: *Blood-Eclipse Awakening* | Value / Contrast Guardrail |
| :--- | :--- | :--- | :--- | :--- |
| **60% Sky Vortex & Far Backdrop** | Deep Abyssal Indigo `#0B0A16` -> Cold Moon Teal `#1C3448` (`vortex` spin `1.0x`) | Darkened Slate `#090912` (calmer spin `0.55x`, exit beacon warm gold `#D9A74A`) | **Eclipse Plum-Charcoal `#0E0D14`** + Smoldering Rim `#3D1622` (`vortex` spin `1.8x`) | Background luma locked `<= 0.22` so bright VFX & actors pop cleanly |
| **30% Cathedral Masonry & Columns** | Cold Lit Stone `#2A2F42`, cool fill `#5078A0` | Subtle warm spill toward unlocked `BossDoor` | Warm-shifted Gothic Stone `#34242E` + crimson brazier rim bounce | Zero `m_ShadowsEnabled` decorative lights; contact shadows grounded |
| **10% Boss Silhouette & Emissives** | Icy Soul Cyan `#7EEFFF` + Spectral Violet `#9D78FF` (escalating to `#D868FF`) | Scorched Charcoal Corpse `(0.58, 0.56, 0.66)` + lone faint cyan-violet ember (`0.35`) | **HDR Eclipse Crimson `#D12F3F`** + **Amber-Lightning Core `#D9A74A`** (emissive `1.35–1.85` triggering selective Bloom `>= 1.05`!) | Focal actor-to-background luma delta `>= 0.30` |
| **UI (`BossHealthBarHud`)** | Crimson fill `#A61C2E` + silver-gold trim | Hidden during False-Victory walk | **Deep Eclipse Crimson `#D12F3F` + molten amber border glow `#D9A74A`** + animated `0->100%` bind fill | Curated `crimson_pro_bold.ttf` >= 18px, zero `LegacyRuntime.ttf` |

### Colorblind-Safe Telegraph Shape Language (`AD-CONCEPT-VISUAL`)
Every Phase 2 attack telegraph MUST remain 100% distinguishable without relying on red/green hue differences:
- **Vertical Sky Strike:** Tall narrow dashed sky-to-floor pillar beams + top downward chevrons.
- **Horizontal / Blink Slash:** Sharp horizontal vector streak + wide silhouette lean-back anticipation frame.
- **Radial Nova / AoE:** Expanding concentric circular ring + pulsing inner safe-zone ring border.
- **Chain / Tether Grab:** Segmented diagonal anchor chains coiling from corner bounds with bright tip sparks.

---

## 2. Sprite Import, Shader, Material & Particle VFX Contract (WebGL + Standalone Safe)

1. **Sprite Import Lock (`style-bible.yaml:36-42`):**
   - All Phase 2 Boss & VFX sprites import strictly at **`32 PPU`, `FilterMode.Point`, `Uncompressed`, `mipmapEnabled = false`, `bottom_center` pivot** (paired `_n.png` normal maps where lit).
   - Recoloring Phase 2 sprites uses **`PaletteSwapLit2D.shader`** (multi-swatch remap) or bespoke sprites — NEVER `MobFleshSwapLit2D.shader`, which only remaps pure magenta `(255, 0, 255)`.
2. **Additive HDR VFX Pipeline (Shared with Phase 1 Upgrade):**
   - All Boss Phase 2 attack FX, telegraphs, lightning arcs, and metamorphosis bursts use `Mat_BossDeath_Additive.mat` (`DeadCells/EmissiveHdr2D`, `_DstBlend: 1`) via `VfxDefinition._materialOverride` with HDR-boosted tints (`1.25–1.85x`) cleanly above Bloom threshold `1.05`.
   - All new shaders MUST pass `python .ags/cli.py media check shader`: `saturate()`/`max(x, 0.0001)` before every `pow()`, `[MainColor]` tags, URP 2D `Universal2D` pass, SRP Batcher `CBUFFER_START(UnityPerMaterial)`, zero loops with texture fetches, WebGL2/GLES3 safety, and registration in `AlwaysIncludedShaders` + `PrewarmShaders.shadervariants`.
3. **Corpse-to-Phase-2 Dissolve Shader (`BossMetamorphosisDissolve2D.shader` — Stretch Tier):**
   - URP 2D `Universal2D` sprite dissolve + glowing edge ramp (`_DissolveAmount` `0 -> 1`, `_EdgeColor` HDR `#D9A74A`, `_EdgeWidth` `0.08`) driven via `MaterialPropertyBlock` (acceptable 1 draw call during cutscene; zero material leaks).
4. **Particle & Performance Budgets:**
   - Max simultaneous Phase 2 particles `<= 96` (pooled via `BossSubEntityPools` + `VfxSpawner` prewarm).
   - Hard Photosensitivity Ceiling (`WCAG 2.3.1`): **strictly `<= 3 Hz`** (`BossScreenFlashOverlay.TryPulse` min interval `0.34s`), all screen shakes scaled by `CameraFollow2D.ScreenShakeScale` (`[0..1]`).

---

## 3. Six-Channel Kinesthetic Juice Matrix (Phase 2 Core Events)

| Event | Ch.1 HitStop / Slow-Mo | Ch.2 Camera | Ch.3 Sprite `_Flash` | Ch.4 Particles & VFX (Additive HDR) | Ch.5 Audio Trigger | Ch.6 Physics / Pose |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Ambush Door Slam (E1)** | `0.05s` freeze | Punch Left `0.44u / 0.24s` + Shake `0.38u / 0.30s` | None | `WallSlamDust` + iron sparks at `BossDoor` | Pitched `ArenaWallCloseSfx` + bronze bell toll | Hero halts & snaps facing `-1` |
| **Corpse Levitation (E3)** | None | Slow pull-in `0.96 -> 0.86x` + rising tremor `0.06..0.16` | Rim flare `0.35 -> 2.2` | Ground crack glow + rising soul embers | Reversed swell + cello riser + arc crackle | Smooth cubic ease-in-out lift (`0 -> 2.8u`) |
| **Metamorphosis Burst (E4)** | `0.18s @ 0.30x` slow | Punch-out `0.86 -> 0.94x` + Shake `0.46u / 0.40s` | Full silhouette reveal flash | `DeathDefeatLightningFx` radial surge + 36 `CloakWisps` + dissolve ash | Thunder-roar stinger + Phase 2 Music DSP downbeat | Phase 1 hidden -> Phase 2 poised at apex |
| **Phase 2 Heavy Telegraph** | None | Micro-zoom tension | Emissive weapon charge (`1.5x`) | Full-duration additive lane/pillar warning (never expires before strike!) | Crisp metallic/electric charge cue (`Critical` priority) | Unmistakable anticipation pose (`0.70–1.05s`) |
| **Phase 2 Signature Hit / Clash** | `0.065s` freeze | Directional punch `0.24u` + Shake `0.28u` | Target `_Flash` | Additive impact slash + spark scatter | Layered steel/thunder crunch (`<= 4` polyphony, `>= 40ms` cooldown) | Clean knockback + readable recovery window |

---

## 4. Adaptive Audio & Sound Bible Delta (`ags-audio`)

Extends `design/audio/sound-bible.md` §2 & §3 with zero mixer-topology changes (strictly reuses the 5-bus `MasterAudioMixer`: `Master <- Music | SFX_Gameplay | SFX_UI | VO | Ambience`):

| Cue / Stem | Proposed Studio Filename (`4-segment snake_case`) | Bus | Target Loudness / Peak | Import Policy (Standalone / WebGL) | Trigger Moment |
| :--- | :--- | :---: | :---: | :--- | :--- |
| **Ambush Door Slam + Bell** | `sfx_boss2_ambush_doorslam_01.wav` | `SFX_Gameplay` | `<= -3.1 dBFS`, `44.1 kHz` PCM16 | `DecompressOnLoad`, `preloadAudioData = true` | Beat E1 (`0.00s`) |
| **Corpse Levitation Riser** | `sfx_boss2_corpse_riser_01.wav` | `SFX_Gameplay` | `<= -3.1 dBFS`, `44.1 kHz` PCM16 | `CompressedInMemory`, `preloadAudioData = true` | Beat E3 (`1.95s`) |
| **Metamorphosis Roar / Burst** | `vo_boss2_awakening_roar_01.wav` | `VO` | `-16.0 LUFS` / `<= -3.1 dBFS` | `CompressedInMemory`, `preloadAudioData = true` | Beat E4 (`3.65s`, ducks `Music -4 dB`) |
| **Phase 2 Battle Intro Stem** | `mus_boss2_eclipse_intro.ogg` | `Music` | `-18.0 LUFS` / `<= -1.5 dBTP` | Default `CompressedInMemory` (WebGL) + Standalone `Streaming`, `loadInBackground = true` | Beat E4 (`PlayScheduled` DSP clock) |
| **Phase 2 Battle Loop (`145–152 BPM`)** | `mus_boss2_eclipse_loop.ogg` | `Music` | `-16.0 LUFS` / `<= -1.5 dBTP` | Default `CompressedInMemory` (WebGL) + Standalone `Streaming`, `loadInBackground = true` | Seamless DSP seam after `mus_boss2_eclipse_intro.ogg` |
| **True Final Victory Jingle** | Reuse `jingle_boss_win.wav` (or upgraded full-orchestra variant `sfx_boss2_true_victory_01.wav`) | `SFX_Gameplay` | `<= -3.1 dBFS` | `DecompressOnLoad`, `preloadAudioData = true` | Only after Phase 2 true defeat! |

- **Audio Caption Parity:** Emit `AudioSettingsService.OnAudioCaptionEvent` for `[Door Slams Shut]`, `[Arcane Surge]`, and `[Death Awakens]` when `CaptionsEnabled == true`.
- **Dedicated `VO` Bus Source:** Add a serialized `_voSource` on `BossEncounterController` routed explicitly to `MasterAudioMixer/VO` (and keep all Phase 2 `.ogg` streams `CompressedInMemory` default + `Standalone` `Streaming` inside the `32 MB` WebGL audio budget).
- **DMCA / Provenance:** All newly authored Phase 2 audio assets must be 100% original / CC0 synthesized & mastered through `python .ags/cli.py media check audio` (`0 FAIL`, `0 WARN`).
