# Story 003: Boss Death (Adele) — Phase 2 Full Studio Overhaul (Umbrella Story)

- **Epic**: `boss-death-phase2-overhaul` *(orchestrated via `.stackpowers/task-graph.json` `T01`–`T11`)*
- **Layer**: `Feature`
- **Type**: `Visual/Feel`
- **Status**: `In Progress`
- **Story Approval**: `Approved (Checkpoint #1 — User approved full T00->T11 overhaul under strict OOM hygiene + keep current working-tree DeathArena_loop.ogg + preserve & refine current Phase 2 Boss hero look; zero remote push)`
- **Handoff Class**: `Player-facing`
- **Estimate**: `L` *(4 Waves: T01–T03 -> T04–T06 -> T07–T08 -> T09–T11 Unity Root Serial)*
- **Manifest Version**: `2026-12-16`
- **Last Updated**: `2026-12-16`

---

## Context

- **Goal**: Elevate Boss Death Phase 2 (*Tử Thần — Lôi Thực*) from `5–6/10` to `>= 8.5–9.0/10` (matching or surpassing the `8.5/10` Phase 1 benchmark) across all 4 domains while preserving and refining the current Phase 2 Boss hero appearance (`design/art/anchors/anchor_death_phase2_idle.png`) and enforcing strict RAM/VRAM OOM hygiene.
- **Master Design Artifact**: `C:\Users\habayakka\.gemini\antigravity\brain\a6da4196-fe96-4925-aba9-935cfd035b71\boss-phase2-overhaul-master-design.md`
- **Brutal Studio Critique Baseline**: `C:\Users\habayakka\.gemini\antigravity\brain\a6da4196-fe96-4925-aba9-935cfd035b71\boss-phase2-brutal-studio-critique.md`
- **Contract & DAG**: `.stackpowers/contract.json` (`id: boss-death-phase2-overhaul`, rev `1`, `authority.allow_write: true`, `allow_deploy: false`) | `.stackpowers/task-graph.json` (`T01`–`T11`, isolated `boss-death-p2-overhaul/Txx-*` branches) | Rollback backup: `backup/plan-new-boss-death-pre-p2-overhaul-61ae269d`.

## Acceptance Criteria

1. **[AC-1 / Visual, Hero Preservation, Animation Fluency & `<= 32 MB` WebGL2]**: Preserve & refine Phase 2 Boss hero anchor (restored spiked crimson-gold pauldrons, crown crackle, scorched-gold hem, authentic `Adele` poses `lanceFauxDash`/`explosion`/`fauchageDown`/`hacheMenu`/`fauchageUp`/`stun`); 178 tight-cropped per-frame PNGs (`SpriteImportMode.Single`, `SpriteAlignment.Custom` `footY` pivots, `_normal.png` naming, WebGL `CompressedHQ` on normals only, total `<= 32.0 MB` WebGL2); 24-state non-uniform Sakurai `.anim` clips + Exit-Time transitions (`p2_true_defeat = 1.15s`, `AnimatorUpdateMode.UnscaledTime` in Seq E/F); `0` `FilterMode.Bilinear` or `Shader.Find("Sprites/Default")` in `Phase2/**` & `Sequences/**`; 8 `FxAdele`-remapped 5-layer pixel VFX packs (`Mat_BossDeathP2_FxAlpha`), restored world-X-seeded `StormLightningArc2D`, colorblind-safe `EclipseSafeRingOverlay`, `48x48` pixel Crown prop (`BottomCenter` + `Mat_BossDeathP2_CrownDissolveLit2D`), flipped `Data/Pal_BossDeathP2_LUT.png`, neutral-white Phase 2 `FogBand` & white `Mat_GroundMist_DeathArena` (`09` shadow `<= 65%`, `12` focal `>= 0.30`, zero olive/pea-green bleed), `CloakEmbers maxParticles = 22` (`<= 96` total), and `ags media check all` `0 FAIL`.
2. **[AC-2 / 4-Zone Acoustic Audio, V5 F-Minor OST & Zero Silent-Actions]**: Replace all 5 toy NumPy templates in `tools/GeneratePhase2Sfx.py` with 4-Zone Acoustic `FluidSynth + MuseScore_General.sf3 + AVL-Drumkits + LesPaul + Cabinet/Cathedral IR` pipeline (authentic non-verbal gothic VO, real 80->150 BPM heartbeat, 3-bounce iron crown drop, F-Major Picardy dawn fanfare); V5 OST (*"Requiem of the Eclipse"*, F-Minor `150 BPM`, 2-bar `3.200s / 141,120` samples intro, `|intro - loop peak| <= 1.0 dB`, Overdrive Choir/Brass/Bells `+2.2–2.7 dB` bar-quantized `1.60s`, offline-baked `-1.5 dB @ 2.4 kHz` + `85 Hz` storm HPF for Windows/WebGL parity); strict 30-file manifest (`26 WAV + 4 OGG`); `0` `AUDIO_THIN_PURE_TONE`; all 11 Silent-Actions wired with zero-GC cached delegates & bus-scoped `CombatAudioHub` `pitchBase`; `0.40s` *Ma* vacuum (`E3b`) & `0 ms` `E7` combat music drop.
3. **[AC-3 / Cutscene Cinema, Diegetic Storytelling, Camera & Combat Choreography]**: Full Boss + skip-safe Hero acting in Seq E & F (`AwakenAnchor = FloorY + 3.45f`, `HudLetterboxLiftAnchorY = 0.072f`, `CrownDropSfx` at `t=3.65s`, storm fade in `F3`, dawn ambience in `F5`); Hold-to-Skip stops VO/SFX/ducking & calls real `ClearAllStrayProjectiles()`; `VitalityRemnantOrb` (`<= +8.75u`), `x > +6.0u` corpse rim flicker, and 5-pip `StormChargeArc` + `Notch_45` inside `UI_BossHealthBar` (`<= 4` Canvases); `CameraFollow2D` unscaled focus/return + pause-safe HitStop-safe `Trauma²` Perlin shake + `0.85u` look-ahead + blink displacement unlock + dual-framing; calibrated HitStop matrix (no whiff-stutter), `P2_01` `0.20s` lock + vertical ascent, `P2OverdriveScream` velocity knockback + `0.90x` zoom, `_breathGapSeconds = 0.38f`, staggered 2B `P2_02` Wave B, Beat 2 `580ms` deduped floor beam, Circle-vs-AABB crouch honesty, and `±18°` blade OBB.
4. **[AC-4 / Concurrency, Pooling, Negative-Control Suite & 4-Step Hash Lock]**: `Core.MenuPauseState` + `CameraSystem` ref to `Core` (`BossDeath.asmdef` strictly locked at 9 refs); `S1-T2` 9-site dead-player HUD/input guard + `Respawn()` restore; `S1-T3` same-frame Pause vs Ambush & null-HitStop guard; `BossSubEntityPools.Prewarm(null, scene)` + `OnDisable -> ReturnAllToPool()` (`0` re-pinning hack); `EM-01..EM-11` & `PM-01..PM-03` + full unfiltered EditMode & PlayMode `0` fail, `0` SRP/Shader/NRE errors; independent Stackpowers SHA receipt + `ags verify FULL` + `media check all` `0 FAIL` + Studio Panel & Codex PO `APPROVE` -> Checkpoint #2 Playtest.

## Test Evidence

- **Status**: `In Progress (Awaiting Checkpoint #2 Play Mode Acceptance — T00..T10 complete, T11 Studio Panel & Codex PO audited, 4-Step Hash Lock in progress)`
- **Build (`dotnet build -m:1 --disable-build-servers`)**: `0 Error(s)` (`.stackpowers/runs/p2o-T11/dotnet-build.log`)
- **Unity EditMode (Unfiltered, `-batchmode -nographics`)**: `482 / 482 PASS`, `0` failed, `0` skipped, `0` inconclusive (`.stackpowers/evidence/p2o-editmode-full.xml`)
- **Unity PlayMode (Unfiltered, GPU D3D12)**: `26 / 26` runnable PASS, `6` `[Explicit]` manual pilots skipped, `0` failed, `0` inconclusive, `0` NRE/Shader/SRP/OOM errors (`.stackpowers/evidence/p2o-playmode-full.xml`)
- **Media, Visual, Audio & Shaders**:
  - `6/6` canonical Phase 2 GPU captures (`08..13_p2_*.png`): `PASS (0 WARN, 0 FAIL)` (`09` shadow `89.8% -> 65.8%`, `10` `80.8% -> 59.4%`, `11` `75.0% -> 62.8%`, `12` focal `0.246 -> 0.348`).
  - `30/30` Phase 2 audio manifest (`26 WAV + 4 OGG`, `0` `AUDIO_THIN_PURE_TONE`, `|V5 intro-loop peak| = 0.38 dB`, Overdrive `+2.24 dB`, combined `-3.30 dBTP`); `DeathArena_loop.ogg` untouched since `dbabedb0`.
  - `180` preserved/refined hero frames + `_normal.png` + `8` `FxAdele` 5-layer pixel VFX packs (`453/453` T02 media PASS); `StormLightningArc2D` & `BossDeathFxAlpha2D` shaders `PASS (0 errors, 0 warnings)`; `ags check creativity` `PASS (281 files, 0 errors, 0 warnings)`.
- **Read-Only T11 Studio Panel & Cross-Vendor PO (`gpt-6-astra xhigh`)**:
  - `visual-critic` (`VC-VISUAL-QA`/`LF-LOOKDEV-JUICE`/`UX-FLOW`): `0` visual S1 blockers (~95% hero fidelity, olive/green sky bleed 100% gone, crisp pixel VFX); held only for Step-4 `.ags/state/media-receipt.json` refresh.
  - `code-reviewer` (`LP-CODE-REVIEW`): `0` S1 blockers; 4 S2 items (`P2GuillotineDiveState` `isLocked`, `Phase2TrueDefeatSequence` static arrays, `PauseMenuController` lease guard, `DeathPhase2Controller` `gameObject.scene`) resolved before final SHA lock.
  - `unity-specialist` (`TD-UNITY-AUDIT`): `0` S1 blockers (`BossDeath.asmdef` 9 refs locked, SRP Batcher clean, 0 Bilinear/Shader.Find); 2 WebGL atlas S2 items logged to `.stackpowers/deferred-work.md`.
  - `qa-lead` (`QL-TEST-COVERAGE`): `0` S1 blockers, `0` weakened assertions (`E05` clean); held only for Step-4 dual receipt refresh.
  - `codex-council` PO (`gpt-6-astra xhigh`): `0` runtime S1 blockers; AC-1..AC-4 automated evidence verified, awaiting Step-4 `ags verify FULL` + `media check all` refresh and Checkpoint #2 human Playtest `Accept`.
