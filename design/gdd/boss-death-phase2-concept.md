# Boss Death (Adele) — Encounter Phase 2 Concept & Director Ideation

> **AGS v4.0 Ideation & Concept Specification** (`ags-ideate` / `modes.rigor: full` / `review_mode: full`)  
> **Project:** `SE220_ThietKeGame_` (`Unity 6000.6.9f1`, URP 2D, `roguelike-arpg`, `Windows / WebGL`)  
> **Branch Strategy:** Phase 1 closes, merges, and pushes on `plan/new-boss-death` **first**; Phase 2 opens on a dedicated branch (`feat/boss-death-phase2`) **after** the user selects a Shape-Shift Candidate below.  
> **Phase 1 Dependency:** `production/stories/story-boss-death-phase1.md` + `IBossPhase` handoff contract + Phase 1 fallen-corpse end-state (`DeathDefeatState`).

---

## 1. High-Concept Pitch & Narrative Hook

**"The False Triumph" (*Chiến Thắng Giả Tạo*):**  
After felling Death (Adele) in Phase 1, a cathedral sky-vortex lightning bolt strikes the reaper out of the air. His scorched corpse crashes to the stone floor, the spectral arena walls retract, the victory jingle chimes, and `BossDoor` opens wide toward `DAExit`. Believing the trial is over, the Prisoner exhales and runs toward the exit — only for the iron door to **slam violently shut inches from their face**. The camera drags backward across the darkened cathedral to the corpse on the floor: the lightning scar flares violently, the broken shell slowly levitates off the flagstones, and Death **sheds his Phase 1 cloak to shape-shift into his true Second Form**.

### Target Experience & Emotional Arc (Kishotenketsu)
1. **Ki (Setup — Phase 1 Climax):** High-tempo Dead Cells duel culminating in the sky-lightning strike and the visible fallen corpse on the floor.
2. **Sho (False Relief — 3–6s playable walk):** Player controls the Hero freely, walks past the still corpse toward the open `BossDoor` under quiet cathedral ambience.
3. **Ten (Twist — The Ambush Cutscene):** Door slams shut, camera pans back, corpse levitates and undergoes full visual/silhouette metamorphosis.
4. **Ketsu (Climax — Phase 2 Duel):** Shorter, deadlier, higher-tempo climax duel (`~35–50s` live TTK, aggressive shape-shifted moveset, crimson-eclipse cathedral lighting, zero dead downtime) ending in a **true** disintegration + genuine victory unlock.

---

## 2. Design Pillars & Anti-Pillars

### Core Pillars (Must Hold for Every Phase 2 Decision)
1. **Earned Betrayal, Never Cheap Damage:** The fake-victory ambush is a pure theatrical adrenaline spike — never a cheap hit. Entering the ambush trigger locks both actors under the **Cutscene Sandbox Contract** (`0.6s` Hold-to-Skip, `0.5s` post-cutscene grace invulnerability) and restores player agency cleanly before Attack 1.
   - *Design Pass/Fail Test:* A player standing idle for `0.45s` after cutscene handoff takes `0` damage; holding skip at any frame exits with Dynamic physics, restored HUD, and `0` stray projectiles.
2. **Instant Silhouette & Palette Readability:** Phase 2 MUST look unmistakably transformed at a 200ms squint test — new silhouette/scale/weapon profile, lighting shift from Phase 1 icy cyan-violet (`#7EEFFF / #583078`) to Phase 2 **Blood-Eclipse Crimson & Amber-Gold** (`#D12F3F / #D9A74A` mapped inside `style-bible.yaml`), and additive HDR telegraphs with colorblind-safe shape language.
   - *Design Pass/Fail Test:* In greyscale/deuteranopia squint capture (`ags media check value`), Phase 2 boss silhouette focal-luma delta `>= 0.30` against cathedral backdrop and every attack telegraph is distinguishable by geometry/motion alone (beam vs cone vs ring).
3. **Zero-Downtime Escalation:** Phase 1 teaches Death's base verbs (scythe arcs, homing souls, chains). Phase 2 compresses idle locks (`0.35–0.70s`), combines two threats into readable rhythm pairs (e.g., lane denial + dash slash), and rewards aggressive rolls/parries and upward bow punishes.
   - *Design Pass/Fail Test:* Boss idle downtime never exceeds `0.75s` between attacks, while every lethal strike exposes a `>= 0.65s` telegraph and `>= 0.45s` punish window (`ags simulate combat-ttk` `PASS`).
4. **The Arena Remembers (Diegetic Phase 1 Payoff):** Every Phase 2 theatrical beat pays off an object already in the room from Phase 1 — the scorched corpse lying on `FloorY`, the open `BossDoor` slamming shut, and the cathedral sky vortex accelerating into eclipse.
   - *Design Pass/Fail Test:* Zero disconnected teleport cuts; the camera tracks continuously from the slammed exit door straight back to the exact `(BossSpotX, FloorY)` corpse position where Phase 1 ended.

### Anti-Pillars (Explicitly Forbidden)
- **No Unfair Mid-Cutscene Death / Softlock:** Never allow stray Phase 1 sickles, arrows, or `BossDoor` colliders to trap or kill the player during the fake-out transition.
- **No Bullet-Hell Visual Clutter:** Never flood the `25.5u x 15u` arena with overlapping opaque FX or >3 Hz screen flashes (`WCAG 2.3.1` ceiling remains non-negotiable).
- **No Bullet-Sponge Padding:** Phase 2 HP (`1650–1950 HP` target, validated via `ags simulate combat-ttk` before coding) must feel fierce and lethal — NOT a 3-minute HP wall after an already intense Phase 1.
- **No Un-Skippable Repeat Drag:** On retry after dying in Phase 2 (or re-runs), Hold-to-Skip (`0.6s`) snaps atomically to Phase 2 combat start with zero leftover camera/HUD glitches.

---

## 3. Three Shape-Shift Form Candidates *(User Choice Required Before Phase 2 Branch)*

Per `ags-ideate` (Phase 2 unconditional user selection), the Director Team proposes **3 distinct Phase 2 forms**. Each directly honors the sky-lightning corpse resurrection beat while offering a distinct visual silhouette, combat verb, and production scope:

| Dimension | Option A: **Eclipse Sovereign** *(Twin-Scythe Executioner)* | Option B: **The Unbound Warden** *(Abyssal Chain Colossus)* | Option C: **Storm-Crowned Reaper** *(Lightning-Core Avatar)* *(Recommended)* |
| :--- | :--- | :--- | :--- |
| **Metamorphosis Lore Link** | Corpse's torn cloak ignites into obsidian wings; single scythe splits into **twin crescent blades**. | Phase 1's 4 abyssal chains burst from the floor and fuse into a towering crowned wraith tethered to the cathedral arches. | The **Phase 1 sky-lightning bolt does not kill him — it fuses inside his ribcage** as a crackling storm-core, reshaping him into a floating storm-wraith wielding a jagged thunder-scythe. |
| **Silhouette & Visual Hook** | Sleek, wider winged silhouette, dual glowing crimson crescent trails, phantom afterimage dashes. | Taller skeletal torso suspended by 4 luminous anchor chains spanning walls/ceiling, swinging guillotine chain-scythe. | Jagged crackling halo crown + glowing ribcage core + levitating storm shards orbiting where Soul Orbs used to spin. |
| **Signature Verbs (4 Skills)** | 1. **Twin-Cross Blink Slash** (2-beat roll check)<br>2. **Eclipse X-Cleave** (diagonal arena cut)<br>3. **Shadow Echo Rush** (boss + 1 delayed clone)<br>4. **Blood Moon Cyclone** (center pull + outward burst) | 1. **Chain Cage Grid** (2 glowing trip-lines across arena)<br>2. **Anchor Slam** (vertical chain-whip smash)<br>3. **Reel-In Guillotine** (telegraphed yank -> close cleave)<br>4. **Cathedral Lockdown** (4-corner chain sweep) | 1. **Thunder-Step Flash Slash** (lightning telegraph pillar -> instant blink cleave)<br>2. **Sky-Vortex Bolt Barrage** (3 sequential staggered ceiling bolts mirroring Phase 1 finale)<br>3. **Magnetic Storm Scythe** (thrown electrified scythe arcing lightning back to boss)<br>4. **Cataclysm Nova** (levitation gather -> safe-zone ring + outer lightning crash) |
| **One-Line Visual Rule** | *Sharp twin crimson crescents carving wide X-arcs from a lean obsidian silhouette.* | *Four luminous iron chains anchoring a towering crowned torso to the cathedral frame.* | *Crackling amber-crimson storm crown & ribcage core radiating jagged sky-arcs.* |
| **Asset / Art Scope** | High (needs full new twin-scythe & wing animation set or custom shader + procedural blade trails). | Medium-High (reuses existing `DeathChainEntity` + bone/wall motifs heavily, needs new crowned torso sprites). | **Optimal Medium** (reuses & upgrades `DeathDefeatLightningFx`, `Mat_BossDeath_Additive`, `PaletteSwapLit2D` crimson/gold swap + storm-crown/wing VFX rig + dedicated Phase 2 sprites). |
| **Combat Fantasy** | Pure agile duel (Lady Maria / Hollow Knight Grimm). | Spatial arena control & chain mastery. | **Seamless narrative payoff** directly weaponizing the sky-lightning that "killed" him in Phase 1. |

> **Director Recommendation:** **Option C — Storm-Crowned Reaper** (or hybrid **Option C + Option B** chain-tethered storm finisher) gives the strongest 1-to-1 narrative payoff to the Phase 1 sky-lightning strike AND maximizes reuse of hardened Phase 1 tech (`DeathDefeatLightningFx`, `BossSubEntityPools`, `MobFleshSwapLit2D` palette swap, `DeathChainEntity`). **Final choice belongs strictly to the user before cutting `feat/boss-death-phase2`.**

---

## 4. Core Loops, Tension Pacing & Quantitative Targets

- **30-Second Micro Loop:** Read crisp HDR telegraph (`0.65–1.10s`) -> Commit dodge roll / jump / reposition -> Exploit `0.45–0.75s` recovery window with 2–3 sword hits or upward bow volley -> Reset spacing as Boss shifts lane.
- **Full Phase 1 + Phase 2 Encounter Budget:**
  - Phase 1 (`2250 HP`): ~`40–55s` active fight + `~6.5s` defeat lightning -> corpse fall.
  - Fake-Victory Walk: `3–5s` player-controlled walk to `Phase2AmbushTrigger`.
  - Phase 2 Transition Cutscene: `~5.8s` (`0.6s` Hold-to-Skip).
  - Phase 2 (`1750 HP` initial target, pending `ags simulate combat-ttk` lock): ~`35–48s` high-intensity climax.
  - **Total Full Boss Encounter:** ~`1m 30s – 2m 00s` (authentic Dead Cells climax pacing — intense, zero fatigue).
- **Player Survival Consideration (Single-Run 100 HP Economy):**
  - Check during Phase 2 GDD whether Phase 1 corpse drop grants a **minor spectral heal (+25–30 HP flask/soul surge)** or relies on player's existing potion/HP pool so Phase 2 feels brutal yet fair without mandatory full-reset frustration.

---

## 5. Technical Feasibility, Production Tiers (`PR-SCOPE`) & Clean Handoff Architecture

1. **Zero Phase 1 Regression (Verified by `TD-FEASIBILITY`):**
   - Phase 1 (`DeathBossController`) ends with `Boss_Death` lying visibly on `FloorY` (`IsBossCorpseOnGround == true`), hurtbox disabled, `BossDoor` open, and `PhaseCompleted` fired cleanly.
   - All Phase 2 ambush behavior is gated strictly on `_phases.Count > 1` so `_phases.Count == 1` stays a clean graceful fallback & cut point.
2. **Phase 2 Engine Hook Points (Implemented ONLY on `feat/boss-death-phase2`):**
   - `BossEncounterController`: add `EncounterPhaseHandoffMode` (`Immediate`, `FakeVictoryExitAmbush`). In `FakeVictoryExitAmbush`: run Phase 1's `RunDefeatSequenceAsync` -> call `UnlockFakeVictoryDoor()` (opens `_leftArenaWall`, `_rightArenaWall`, `_bossDoorWall`/`_bossDoorVisual` while keeping `DAExit` collider **disabled**) -> clear `IsSequenceRunning` & `MinimapHud` lock so Hero walks freely -> arm `Phase2AmbushTrigger` (`x = +11.25u`, full `15.0u` ceiling height inside `RightArenaWall` at `+13.5u`).
   - `BossHealthBarHud`: add `BindWithFillAnimation(Health, title, fillColor, duration)` so Beat E4 smoothly animates the crimson-gold bar `0 -> 100%` without modifying cached Phase 1 color.
   - `DeathArenaSkyRig`: add `SetPhase2EclipseMood(float speedMul, Color tint, float transitionSeconds)` + reset in `AbortAndCleanup()`.
   - Shaders & Audio: use `PaletteSwapLit2D.shader` (not magenta-only `MobFleshSwapLit2D`) or bespoke `32 PPU Point` sprites for Phase 2; add dedicated `VO`-bus `AudioSource` on `BossEncounterController` + support Phase 2 music clips while keeping total WebGL audio RAM `<= 32 MB`.
   - Keep `BossDeath.asmdef` strictly at its **9 allowed assembly references** (zero new dependencies).
3. **Production Scope Tiers, Sizing & 20% Buffer (`PR-SCOPE`):**
   - **MVP Tier (Required to Ship `feat/boss-death-phase2` — ~7–9 dev-days + 20% buffer = 9–11d):**
     - `WP1 (1–2d)`: `BossEncounterController` `FakeVictoryExitAmbush` state + `Phase2AmbushTrigger` (`x=+11.25u, h=15u`) + `AbortAndCleanup` retry resets + EditMode tests.
     - `WP2 (1–2d)`: `Phase2AwakeningSequence` 5-beat cutscene + `BossHealthBarHud` animated fill + `0.6s` Hold-to-Skip atomic snap + PlayMode verification.
     - `WP3 (2–3d)`: `DeathPhase2Controller` (`IBossPhase`) + `BossDeathPhase2Data` + 4 Option-selected combat skills reusing `DeathDefeatLightningFx`, `BossSubEntityPools`, and `PaletteSwapLit2D`.
     - `WP4 (1–2d)`: Combined Phase 1+2 `ags simulate combat-ttk` tuning (`~4000` combined HP vs `100 HP` economy), full EditMode/PlayMode regression, `ags verify` + `media check all`, Director Panel + PO sign-off.
   - **Stretch Tier (Optional Polish — cut cleanly without blocking ship):**
     - `S1 (1d)`: Custom `BossMetamorphosisDissolve2D.shader` (URP 2D `Universal2D` pass + `AlwaysIncludedShaders` + `PrewarmShaders`).
     - `S2 (1–2d)`: Bespoke `mus_boss2_eclipse_intro/loop.ogg` + `vo_boss2_awakening_roar_01.wav` mastered stems (fallback: pitch-shifted/layered existing `DeathArena_loop` + `InterphaseScream`).
     - `S3 (0.5d)`: `DeathArenaSkyRig` live Blood-Eclipse tint/speed tween.
   - **Graceful Cut Point:** `_phases.Count == 1` keeps Phase 1 100% shippable at every commit.
4. **Checkpoint & Retry Rule (Phase 2 Design Question to Confirm):**
   - Preserve exact `RunSession` retry matrix (`AC-6`: Stage 1->2->3 retries Stage 1, Stage 2->3 retries `Main_Level`, direct `DeathArena` retries `DeathArena`), with `AbortAndCleanup()` resetting `Phase2AmbushTrigger`, sky tint, and Phase 2 state, and `0.6s` Hold-to-Skip on both Intro and Awakening.

---

## 6. Readiness Checklist for Next Branch (`feat/boss-death-phase2`)

- [ ] Phase 1 Playtest `Accept` + Push & Merge `plan/new-boss-death` -> `main`.
- [ ] User selects Shape-Shift Form (**Option A**, **Option B**, **Option C**, or hybrid) + optional +25 HP between-phase heal policy.
- [ ] Cut branch `feat/boss-death-phase2` from updated `main`.
- [ ] Run `ags-gdd` (`design/gdd/boss-death-phase2-gdd.md`) + `ags-simulate combat-ttk` (Phase 1+2 combined EHP/TTK) -> `.stackpowers/contract.json` + `.stackpowers/task-graph.json` -> Checkpoint #1 approval -> Wave Build!
