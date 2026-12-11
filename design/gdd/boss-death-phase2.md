---
system_type: combat
---

# Boss Death (Adele) — Phase 2: Storm-Crowned Eclipse Reaper (*Tử Thần — Lôi Thực*)

> **Status**: Locked — Checkpoint #1 Package Ready (Awaiting Execution Go-Ahead on `feat/boss-death-phase2`)  
> **Author**: AGS v4 Multi-Persona Studio Council (`creative-director`, `game-designer`, `combat-feel-designer`, `balance-simulator`, `art-director`, `tech-artist`, `unity-shader-specialist`, `lighting-artist`, `tech-animator`, `vfx-specialist`, `narrative-director`, `cinematic-director`, `camera-designer`, `audio-director`, `sound-designer`, `audio-tech-designer`, `technical-director`, `unity-specialist`, `ai-programmer`)  
> **Last Updated**: 2026-12-11  
> **Last Verified**: 2026-12-11 (grounded against `plan/new-boss-death` `HEAD` `33c46179`, PR #45, Unity `6000.6.9f1`, URP 2D `17.6.0`)  
> **Implements Pillar**: Earned Betrayal (Never Cheap Damage) · Instant Silhouette & Palette Transformation · Zero-Downtime Readable Escalation · Diegetic Arena Continuity

## Summary

Phase 2 transforms Boss Death (Adele) from a defeated, lightning-struck corpse lying on `DeathArena`'s flagstones into the **Storm-Crowned Eclipse Reaper** (*Tử Thần — Lôi Thực*) through a playable "False Triumph" exit-door ambush. This specification covers BOTH the complete Phase 2 Boss suite (bespoke Phase 2 boss sprite/normal/animation/VFX assets strictly honoring Phase 1 `Adele`'s silhouette and ink lineage, `1750 HP` climax duel, 5 brand-new spatial skills, 1 destructible Storm-Shard passive, 1 interactive 3-beat Eclipse Judgement ultimate up to `48%` HP, and a distinct dawn-sky true disintegration finale) AND the **run-wide Health Flask (*Bình Máu*) progression rework** (`2/2` starting flasks, `[F]`/`[Q]` full-HP drink, `HealingChest` flask-refill rework, `+1` MaxFlask upgrade pickup to `3/3` full in `NhaGiamGiengChuong` `Room S` Alchemy Lore Room `(54.25, 24.0)`, and the post-Phase-1 Spectral Vitality Remnant granting **up to `+2` flask charges + `+30% MaxHP`**). *(Note: All code/assets in this document ship strictly on branch `feat/boss-death-phase2`; Phase 1 PR #45 on `plan/new-boss-death` remains untouched, and legacy Phase 1 `DeathArena` WebGL texture compression is deferred to a separate branch.)*

> **Quick reference** — Layer: `Feature` · Priority: `MVP` · Key deps: `BossDeath Phase 1 (IBossPhase)`, `Combat (Health/Hurtbox)`, `Player (PlayerController/PlayerBow)`, `CameraSystem (CameraFollow2D)`, `Audio (MasterAudioMixer/CombatAudioHub)`, `RunFlow (RunSession/LevelExitTrigger)`

---

## Overview

When the player defeats Boss Death in Phase 1 (`1950 HP`), a cathedral sky-lightning bolt fells the reaper onto `FloorY = 0.0u`, retracts both arena barriers, and opens `BossDoor`. Believing the run is over, the player walks right toward `DAExit` while collecting the corpse's **Spectral Vitality Remnant** (auto-collected cleanly if missed on `Phase2AmbushTrigger`), refilling **up to `+2` Health Flasks** (`Min(Current + 2, Max)`) and healing **`+30% MaxHP`** directly. Crossing `Phase2AmbushTrigger` (`x = +11.25u`, safely inside `RightArenaWall` at `+13.50u`) slams `BossDoor` and both arena walls shut, drags the camera back onto the corpse, and triggers a `6.00s` metamorphosis cutscene (`Sequence E`): the captured sky-lightning bolt ignites inside Death's ribcage as an amber-crimson Storm-Core, burning away his Phase 1 cloak into a bespoke, Phase-1-faithful **Storm-Crowned Eclipse Reaper** asset suite and kicking off a `150 BPM` D Phrygian Dominant climax fight split into Stage 2A (*Storm Awakening*, `100%–45%`) and Stage 2B (*Blood-Eclipse Overdrive*, `45%–0%`). Defeating Phase 2 shatters the Storm-Core upward into golden ash (zero corpse left behind), parts the storm sky into cold cathedral moonbreak (`Sequence F`), and unlocks the real `DAExit` to complete the run.

### Companion Discipline Specifications (Same Worktree)
- **Visuals, Silhouette, Shaders, Lighting, Assets, 30 FPS Animations & VFX (`<=96` particles):** [boss-death-phase2-lookdev-vfx-anim.md](../art/boss-death-phase2-lookdev-vfx-anim.md)
- **Narrative, Sequence E (`6.00s`) + Sequence F (`7.00s`) Shotlists, Camera & HUD Refill:** [boss-death-phase2-shotlist.md](../narrative/cutscenes/boss-death-phase2-shotlist.md)
- **150 BPM Adaptive Music Score, DSP Math, 30 Audio Assets & WebGL RAM Proof:** [boss-death-phase2-audio-music.md](../audio/boss-death-phase2-audio-music.md)
- **Unity 6 Technical Architecture, `DeathPhase2AiDirector`, Pools & 8-Node DAG:** [boss-death-phase2-architecture.md](../../docs/architecture/boss-death-phase2-architecture.md)
- **Quantitative Combat-TTK Simulation Payload:** [sim-combat-ttk-boss-death-phase2.json](../balance/sim-combat-ttk-boss-death-phase2.json)

---

## Player Fantasy

The player should experience the iconic *Dead Cells / Hollow Knight / Blasphemous* emotional whiplash: **3 to 6 seconds of genuine relief** walking past a fallen titan toward the glowing exit, shattered in a single heartbeat by an iron door slamming inches from their face. Once combat resumes, the fantasy shifts from surviving a slow spectral caster (Phase 1) to **dancing inside a lightning storm** — threading safe lanes between fulminant spires, ducking voltage ribbons, shattering floating Storm Shards mid-air to starve the boss's ultimate charge, Perfect-Dodging cross-up blink cleaves, and turning every cleanly read telegraph into a lethal melee or upward-bow punish. When the Storm-Crown finally falls to the flagstones and cracks into ash under a breaking moonlit sky, victory feels 100% earned.

### Shape-Shift Candidate Selection Matrix (Director Council Recommendation)

| Candidate Form | Causal Link to Phase 1 Beat 7 | Silhouette Readability (`200ms` Squint) | Mechanical Variety (`25.5u` 2-Platform Arena) | Tech Reuse | Verdict |
| :--- | :--- | :--- | :--- | :---: | :---: |
| **Storm-Crowned Eclipse Reaper** *(Tử Thần — Lôi Thực)* | **Direct 1:1 payoff** — Beat 7 sky-lightning fuses inside ribcage as his Phase 2 Storm-Core. | **Highest** — wide crowned trident silhouette, exposed glowing ribcage, forked obsidian mantle, crimson-gold Voltaic Scythe. | **Highest** — vertical dives, safe-lane pillar grids, crouch ribbons, omnidirectional rail-dash, destructible shards. | High (`DeathDefeatLightningFx`, `PaletteSwapLit2D`, `EmissiveHdr2D`, `IBossPhase`) | **RECOMMENDED (Canonical)** |
| **Eclipse Sovereign** *(Chúa Tể Nhật Thực)* | Lunar/void escalation, disconnects from Beat 7 sky-lightning strike. | Medium — risks visual overlap with Phase 1 Stage 2/3 violet caster silhouette. | Medium — skews heavy projectile zoning; weaker melee rhythm contrast. | High | Runner-up |
| **Unbound Warden** *(Cai Ngục Phá Xiềng)* | Breaks soul chains into heavy melee bruiser. | Medium — overlaps Phase 1 `DeathChainEntity` motif. | Lower — cramped grounded brawling is punishing without a live Parry/Shield system. | Medium | Rejected |

---

## Detailed Design

### Core Rules

1. **Player Kit & Phase 2 Health Flask (*Bình Máu*) System *(Scoped for `feat/boss-death-phase2` Only — Not in Phase 1 PR)*:**
   - **Live Movement & Weapons (`metric-kit.md:12-23`, `PlayerBow.cs:13-15`):** Every Phase 2 attack remains 100% dodgeable without taking chip damage using Dodge Roll (`0.40s`, `~4.0u`, `0.37s` CD, `0.25s` perfect-dodge window), Crouch (`0.8 x 0.9u`), Single/Double Jump (`~3.0u / ~5.6u`), One-Way Platform drop-through (`0.25s`, `y = 3.75u` platforms at `X ∈ [-8.5, -2.5]` and `[+2.5, +8.5]`), Wall Jump (3/air), Air Stomp (`25 u/s`, `1.0s` stun), Sword (`25/30/45`), and Upward-Aim Bow (`6` arrows, `35/40/60`, auto-aim `<= 50°`).
   - **Starting Capacity & Active Drink (`UseFlask`):** Player begins each run with **`MaxFlasks = 2`**, **`CurrentFlasks = 2`**. Pressing **`[F]` / `[Q]`** (Gamepad `LB`) executes a `0.35s` committed sip that **restores Health to 100% (`Health.RestoreFull()`)** and spends `1` flask charge (blocked when `CurrentFlasks <= 0`, `Health.Current >= Health.Max` showing `"Đầy máu"`, dead, or locked in cutscene/menu). The `0.35s` sip window preserves tension: players must earn a `>= 0.45s` punish/reposition opening rather than face-tanking mid-combo.
   - **`HealingChest` Rework (`I3_HealingChest`, Room `G` `(72, 0)` in `NhaGiamGiengChuong`):** Interacting (`[E]`) **no longer heals HP directly**; instead it refills **`CurrentFlasks -> MaxFlasks`** (`2/2` or `3/3`), showing `"Bình máu đã đầy"` if already at cap while keeping `HasSupplyReserve` (`1 -> 2` free chest uses) and `_paidHealGoldCost = 25` extra refill intact.
   - **`NhaGiamGiengChuong` Flask Capacity Upgrade Pickup (`I28_FlaskCapacityPickup`):** One discoverable alchemy shrine pickup (`fioleA_00.png` + `fioleAliquidGreen_00.png`) in `NhaGiamGiengChuong.unity` at **`Room S` Alchemy Lore Room (`U1_UpperPromenade`, `(54.25, 24.0)`, framed between `Art_S_AlchemyBibli1` at `46.0` and `Art_S_AlchemyBibli2` at `62.5` beneath Arch Bay #14, outside `VaultA`)** permanently upgrades **`MaxFlasks` from `2 -> 3` for the run AND immediately fills the player's flasks (`CurrentFlasks = 3`, tính là bình full!)**.
   - **Multi-Stage Carry-Over (`RunSession`):** `PlayerController.RunProgress` carries `CurrentFlasks` and `MaxFlasks` from Stage 1 -> `Main_Level` -> `DeathArena` (direct `DeathArena` launches default cleanly to `2/2` flasks).
2. **Boss Asset Lineage & Zero Invulnerability Bypass / Zero 1-Shot Rule:**
   - **Bespoke Yet Phase-1-Faithful Assets:** Phase 2 deploys a **full bespoke sprite, `_n.png` normal map, animation (`30 FPS`), and VFX suite** (`Assets/_Project/Art/Characters/Bosses/Death/Phase2/`, strict `176 x 312 px` frame scale anchored conservatively to Phase 1 `Adele` `152 x 288 px` at `32 PPU Point`, preserving skull, ribcage, skeletal arms, tattered vertical robe flow, and curved crescent scythe silhouette so he unmistakably reads as *Death evolved*).
   - **Zero Bypass / Zero 1-Shot:** Phase 2 NEVER calls `BypassDamageFilter` or `BypassInvulnerability`. Calibrated against the 2–3 full-heal Flask economy (`~300–400` effective run HP in Phase 2), normal hits deal **`22–32` dmg** (`3–4` hits per `100 HP` bar) and `P2_ULT` Beat 3 Collapse deals **`48` dmg** (`48%` of `100 HP`, honoring roll i-frames — NEVER a 1-shot).
3. **Between-Phase Spectral Vitality Remnant (Flask Refill + Direct Heal + Arrow Recall):** Upon Phase 1 corpse slam (`FloorY = 0.0u`), Death sheds a Teal-Gold Spectral Vitality Remnant near `(4.50, 0.55)`. Touching it—OR automatically when `Phase2AmbushTrigger` fires so it is unmissable—grants **ALL THREE**:
   - **Up to `+2` Health Flask Charges** (`CurrentFlasks = Mathf.Min(CurrentFlasks + 2, MaxFlasks)` — e.g. `0/2 -> 2/2`, `0/3 -> 2/3`, `1/3 -> 3/3`),
   - **`+30% MaxHP` Direct Heal** (`Health.Heal(Mathf.RoundToInt(Max * 0.30f))`, clamped to `MaxHP`), AND
   - **`PlayerBow.ResetShots()`** so lodged arrows on the Phase 1 corpse return immediately.
4. **Two-Stage Escalation (`1750 HP` Total, `0` Boss I-Frames):**
   - **Stage 2A — *Storm Awakening* (`100% – 45% HP` / `1750 – 788 HP`):** `SpeedMultiplier = 1.15x`, solo AI lock `0.45s – 0.65s`, neutral hover `[FloorY + 2.2u, FloorY + 4.4u]`, Storm-Shard cap = `2`, Rhythm Pairs disabled (teaches every solo telegraph cleanly).
   - **Stage 2B — *Blood-Eclipse Overdrive* (`45% – 0% HP` / `787 – 0 HP`):** Triggers `0.95s` **Eclipse Ignition Scream** (`35%` damage reduction during scream, non-damaging `3.0u` pushback, grants `+2` Storm Charge, accelerates `DeathArenaSkyRig` `1.80x -> 2.30x`, fades in `mus_boss2_overdrive_stem_01.ogg` quantized to the next musical beat). `SpeedMultiplier = 1.32x`, solo AI lock `0.30s – 0.50s`, Storm-Shard cap = `3`, unlocks **Stage 2B Skill Mutations** and **2-Move Rhythm Pairs** (`40%` chain chance, capped at 2 moves, never back-to-back pairs, mandatory `0.60s – 0.75s` Exhaustion Lock after each pair).
5. **Interactive Passive — `P2_PASSIVE`: Storm-Shard Resonance (*Hào Quang Mảnh Lôi*):**
   - Every completed active skill spawns `1` floating Storm Shard (`0.55u` radius, `8.0s` lifetime, `y = 1.6u` or `5.0u`, `>= 3.0u` from Hero, max `2` in 2A / `3` in 2B).
   - Shards deal **zero contact damage**. When `P2_02` (Fulminant Spire Lattice) or `P2_04` (Eclipse Cross-Rend) executes, any shard within `7.5u` ignites a `0.42s` (`25f`) laser-telegraphed conductive arc (`0.45u` wide, `12` damage) to the nearest shard or floor.
   - Each shard has a **`1 HP` destructible Hurtbox**: 1 Sword swing or 1 Bow arrow shatters it, refunds the arrow, cancels its conductive arc, and **drains `-1` Storm Charge** from Death's Ultimate meter.

### Brand-New Phase 2 Active Skills & Climactic Ultimate Roster

| ID & Name (EN / VI) | Role & Arena Intent | Range (`cells` / `u`) | Telegraph (`s` / `60Hz f`) | Active Hitbox (`W x H` or `R`) | Damage (`Flat` / `% 100HP`) | CD (`s`) | Wt | Punish Lock `2A / 2B` | Live-Kit Counterplay | Stage 2B (`<=45%`) Mutation |
| :--- | :--- | :--- | :--- | :--- | :--- | :---: | :---: | :---: | :--- | :--- |
| **`P2_01` Voltaic Guillotine Dive**<br>*Trảm Lôi Bổ Thiên* | Vertical dive-slam + twin floor shockwaves; brings Boss to `FloorY` for melee punish | `0–16c`<br>(`0–12.0u`, prefers `>=3.0u`) | **`0.62s`** (`37f`)<br>Ascends to `(heroX, 7.6u)` w/ vertical plumb rail | Dive `3.0 x 2.6u` (`32 u/s`);<br>2 floor waves `1.4 x 1.25u` (`13.5 u/s`) | Dive **`28`** (`28%`)<br>Wave **`20`** (`20%`) | `5.5` | `4` | **`0.62s` / `0.48s`** (grounded) | Roll sideways (`4.0u`) + single jump over `1.25u` wave, OR stand on `3.75u` platform & drop-punish | Spawns **2 delayed sky-bolts** (`0.50s` ground glyph) at `impactX ± 4.5u` (`1.6 x 14.0u`, `20 dmg`), preserving `2.9u` melee pockets beside Boss |
| **`P2_02` Fulminant Spire Lattice**<br>*Lưới Cột Sét Phán Quyết* | Arena-wide safe-lane zoning puzzle; breaks corner-camping | `0–34c`<br>(`0–25.5u`) | **`0.78s`** (`47f`)<br>4 vertical lane rails + zenith chevrons; **`>= 3.6u`** safe gaps | 4 pillars `2.2 x 15.0u` (`0.22s` active); arcs nearby shards (`<=7.5u`) | **`26`** (`26%`)<br>(Shard arc `14`) | `7.0` | `3` | **`0.55s` / `0.42s`** (`y=3.8u`) | Run or roll into `>=3.6u` safe lane; shoot **Upward Bow** (`+6.0u`) or platform-slash on descent | **2-Wave Alternating Weave:** Wave A (`3` odd lanes) -> `0.65s` offset -> Wave B (`3` shifted `+3.2u`); step into just-struck lane |
| **`P2_03` Blink-Reap Crescent**<br>*Chớp Ảnh Trảm Nguyệt* | Close-mid anti-kite cross-up blink; rewards Perfect Dodge | `0–22c`<br>(`0–16.5u`) | **`0.52s`** (`31f`)<br>Gold afterimage tether behind Hero (`±2.2u`) + chime `@ 0.30s` | Crescent `4.2 x 2.4u` (`0.08s` / `5f` active) | **`24`** (`24%`) | `4.8` | `4` | **`0.55s` / `0.42s`** (Hero `Y`) | **Perfect Dodge** (`0.25s`) through blink destination OR single-jump over `2.4u` arc -> 3-hit Sword punish | **Double Blink-Reap:** `0.38s` breath (`>0.37s` roll CD) -> reverse-flank blink (`0.34s` chime tell, `4.2 x 2.6u`, `24 dmg`) -> `0.68s` lock |
| **`P2_04` Eclipse Cross-Rend**<br>*Thập Tự Nhật Thực* | Diagonal + altitude-targeted twin plasma blades; rewards platforms & crouch | `4–28c`<br>(`3.0–21.0u`) | **`0.68s`** (`41f`)<br>Anchors at `y=3.9u`, twin blades form glowing `X` reticle | 2 linear blades `1.8 x 0.9u` (`15.5 u/s`): `±18°` diag + 1 level at Hero `Y` | **`22`** (`22%`) | `5.8` | `3` | **`0.58s` / `0.45s`** (`y=3.9u`) | Switch altitude (floor <-> `3.75u` platform drop-through) OR roll through `1.8u` blade; Upward Bow punish | **3rd Return-Snap Ribbon:** `0.45s` after wall hit, horizontal voltage ribbon sweeps at `y = 2.4u` (`0.65u` tall, `18 dmg`) — **Crouch (`0.9u`) underneath** OR hop on platforms |
| **`P2_05` Voltaic Lance Skewer**<br>*Thương Lôi Xuyên Phá* | High-speed omnidirectional rail-dash tracking platform elevation | `5–30c`<br>(`3.75–22.5u`) | **`0.70s`** (`42f`)<br>Tracks until `0.48s`, then **hard-locks rail `0.22s`** w/ `>>>` chevrons | Lance `3.2 L x 1.35 H u` (`28.0 u/s`, max `0.55s` dash); Super-Armor during dash only | **`32`** (`32%`) | `6.2` | `3` | **`0.65s` / `0.50s`** (skid-halt) | Jump (`3.0u`), drop-through platform, or perpendicular roll once rail locks at `0.48s`; chase skid-halt | Skid-halt discharges **`2.6u` static ring** (`0.40s` tell after halt, `18 dmg`) — jump rail to land outside ring, then dash in |
| **`P2_ULT` Eclipse Judgement**<br>*Thiên Lôi Nhật Thực* | **Zero-choke 3-beat interactive gauntlet** (`5/5` Storm Charge: `+1`/cast, `+2` at 45%, `-1`/shattered shard) | Arena-wide (`25.5u`) | **`6.2s` 3-Beat Gauntlet** (veil `0.38`, HUD stays ON, Boss takes `50%` dmg throughout) | **B1 (`0–2.2s`):** 4 pillars `2.0x15u` (`0.75s` tell)<br>**B2 (`2.2–4.4s`):** Floor beam `0..2.5u` (`0.80s` tell) + 2 center-platform bolts `1.8u`<br>**B3 (`4.4–6.2s`):** Center collapse `R=6.5u` (`0.85s` tell) | B1: **`24`** (`24%`)<br>B2: **`24`** (`24%`)<br>B3: **`48`** (`48%`, **NEVER 1-shot**) | `22.0` | `0` | **`1.60s` Overheat Exhaustion** (`1.25x` dmg taken at `FloorY+1.5u`) | **B1:** Safe lanes `>=5.0u` + Upward Bow.<br>**B2:** `3.75u` platform outer rims (`2.1u` safe).<br>**B3:** Outer wings `|x|>6.5u` OR Perfect Dodge rim -> sprint in for `1.60s` `1.25x` burst! | Faster charge pace via `+2` Storm Charge on Stage 2B transition guarantees 1 climatic Ult unless player actively shatters Storm Shards |

### Stage 2B Rhythm Pairs (Non-Overlapping 2-Move Chains)
Every pair inserts a **`0.35s – 0.40s` breath gap** after Move 1's active frame (exceeding Player's `0.37s` Roll CD), never overlaps lethal hitboxes simultaneously, caps at 2 moves, and ends with a `0.60s – 0.75s` Exhaustion Lock:
1. **Pair A — *Sky-Trap Cross* (`P2_02` Wave A -> `0.38s` breath -> `P2_05` Voltaic Lance):** Spire funnels Hero into a safe lane; Lance locks that lane `0.22s` before firing -> jump/roll perpendicularly to punish skid-halt.
2. **Pair B — *Reaper's Shadow* (`P2_04` Cross-Rend -> `0.35s` breath -> `P2_03` Blink-Reap):** Cross-Rend forces altitude switch (floor <-> platform); Blink-Reap tests the landing with a `0.52s` chime tell -> Perfect Dodge through the cleave.
3. **Pair C — *Thunderdrop Ambush* (`P2_03` Blink-Reap -> `0.40s` breath -> `P2_01` Guillotine Dive):** Close cleave baits a roll; Boss ascends to `y = 7.6u` for Guillotine Dive -> vault onto `3.75u` platform (immune to floor waves) and drop-punish.

### States and Transitions

| State | Entry Condition | Exit Condition | Behavior |
| :--- | :--- | :--- | :--- |
| `FakeVictoryLure` *(Encounter)* | Phase 1 `DeathDefeatState` ends (`_phases.Count >= 2`) | Hero enters `Phase2AmbushTrigger` (`x >= +10.50u`) or Player dies | Phase 1 corpse on `FloorY`, walls & `BossDoor` open, `DAExit` collider **hard-disabled**, Vitality Remnant spawned, player walks freely `3–6s`. |
| `Phase2Awakening` *(Encounter)* | Hero triggers `Phase2AmbushTrigger` | Sequence E completes (`6.00s`) or `0.6s` Hold-to-Skip snap | Slams walls & `BossDoor` shut, pans to corpse, levitates & dissolves into Phase 2 form, refills `BossHealthBarHud` `0->100%`, starts `150 BPM` DSP music. |
| `P2Dormant` | Scene init before Awakening | `BeginCombat()` called after Sequence E | Inactive visual/hurtbox, zero AI ticks, prewarmed `BossSubEntityPools`. |
| `P2ActionSelect` | After skill recovery / combat start | Weighted AI Director picks next ready skill, Rhythm Pair, `P2_ULT`, or `P2OverdriveScream` | Hover-tracks Hero within `[2.2u, 4.4u]` (`[2.0u, 4.2u]` in 2B) using `DeathMovementMotor`; enforces range bands, corner guard, and zero back-to-back repeats. |
| `P2SkillStates` (`P2_01..P2_05`, `P2_ULT`) | Selected by `DeathPhase2AiDirector` | Recovery timer expires -> `P2ActionSelect`, OR interrupted during non-Super-Armor charge -> `P2Stunned` | Executes telegraph -> active hitbox -> spawns `1` Storm Shard (on `P2_01..P2_05`) -> recovery lock. |
| `P2OverdriveScream` | `HP <= 45%` (`788 HP`) while not charging/cinematic | `0.95s` timer expires -> `P2ActionSelect` | `35%` damage reduction, Super-Armor, `3.0u` non-damaging pushback, `+2` Storm Charge, Stage 2B music stem & `2.30x` sky shift. |
| `P2Stunned` | Effective stun > `0` during non-Super-Armor window | Effective stun duration expires -> `P2ActionSelect` | Cancels pending Rhythm Pair follow-up, zeros motor velocity, `BossDeathP2_Stun.anim`. |
| `P2TrueDefeat` | `LethalInterceptor` clamps Phase 2 HP to `1` | Sequence F completes (`7.00s`) or `0.6s` Hold-to-Skip snap -> `UnlockTrueVictoryExit()` | Destroys all pools/shards, dissolves Boss upward to zero corpse, drops cracking Storm-Crown to ash, parts storm sky to dawn, enables real `DAExit`. |

### Interactions with Other Systems
- **`BossEncounterController` (`IBossPhase`):** Registers `[Phase1, Phase2]` in `_phaseBehaviours[]` with `EncounterPhaseHandoffMode.FakeVictoryExitAmbush` (Phase 1 standalone `_phases.Count == 1` & `Immediate` mode remain 100% unchanged).
- **`Combat` (`Health`, `Hurtbox`):** Adds `Health.Heal(int amount)` for the `+30% MaxHP` between-phase heal and `Health.RestoreFull()` on Flask sip; Phase 2 `DamageFilter` blocks damage during cinematics and applies `35%` DR in `P2OverdriveScream` / `50%` DR in `P2_ULT` / `1.25x` bonus damage in `P2_ULT` Overheat Exhaustion.
- **`Player` & `NhaGiamGiengChuong` (`PlayerFlaskInventory`, `HealingChest`, `FlaskCapacityPickup`, `PlayerBow`):** `PlayerFlaskInventory` manages `MaxFlasks` (`2` default, `3` after Prison pickup), `CurrentFlasks`, `[F]`/`[Q]` drink action (`0.35s` sip -> `Health.RestoreFull()`), and `RefillCharges(int)` / `RefillFull()`; `HealingChest` (`I3_HealingChest`, Room `G`) reworks from direct HP heal to **refilling flasks to max** (`"Bình máu đã đầy"` when full); `PlayerController.RunProgress` carries `CurrentFlasks` & `MaxFlasks` across Stage 1 -> 2 -> 3; `EnterTransitionLock()` / `RestorePlayerControlAndPhysics()` / `GrantBriefInvulnerability(0.5f)` bracket Sequences E & F; `PlayerBow.ResetShots()` refunds lodged arrows between phases.
- **`CameraSystem` (`CameraFollow2D`):** Adds `0.22s` Blink Cross-Up look-ahead hysteresis and `SetCombatOrthoMultiplier(1.12f, 0.45f)` for `P2_ULT` Eclipse Judgement while keeping `_enableGroundLatchY = true`.
- **`Audio` (`MasterAudioMixer`, `AudioSettingsService`, `CombatAudioHub`):** Adds `MusicOverdriveSource` (`Music`), `BossVoSource` (`VO`), runtime VO sidechain ducking (`-4 dB` Music, `-3 dB` Ambience), and `AudioCaptionEvent` emission for all 20 critical cues.

---

## Formulas

### 1. Between-Phase Spectral Vitality Remnant & Flask Ledger
```
new_flasks   = min(current_flasks + 2, max_flasks)           // max_flasks in {2, 3}
heal_amount  = round(player_max_hp * 0.30)
post_heal_hp = clamp(player_current_hp + heal_amount, 1, player_max_hp)
```

| Variable | Type | Range | Source | Description |
| :--- | :--- | :--- | :--- | :--- |
| `max_flasks` | int | `2–3` | `PlayerFlaskInventory.MaxFlasks` | `2` default; `3` after claiming `FlaskCapacityPickup` in `NhaGiamGiengChuong` |
| `current_flasks` | int | `0–max_flasks` | `PlayerFlaskInventory.CurrentFlasks` | Remaining charges carried from Stage 1/2 + Phase 1 |
| `player_max_hp` | int | `100–373` | `Health.MaxHealth` | Current run MaxHP (100 base, up to 373 with 4 Survival scrolls) |
| `player_current_hp` | int | `1–player_max_hp` | `Health.CurrentHealth` | Remaining player HP at end of Phase 1 |
| `heal_amount` | int | `30–112` | calculated | `+30% MaxHP` direct heal alongside up to `+2` restored flasks |

**Expected output range:** `new_flasks` restores up to `2` spent flasks (`0/2 -> 2/2`, `0/3 -> 2/3`, `1/3 -> 3/3`); `post_heal_hp` gains `+30% MaxHP` (capped at `player_max_hp`).  
**Edge case:** If flasks are already full AND `player_current_hp == player_max_hp`, both clamp cleanly at `max_flasks` / `player_max_hp` with zero overflow. Note: Health Flask active drink always restores **100% MaxHP** (`Health.RestoreFull()`).

### 2. Combined Phase 1 + Phase 2 Combat TTK (Verified via `ags simulate combat-ttk`)
```
effective_dps = base_damage * (1 + additive_bonus) * mult_bonus * (1 + crit_chance * (crit_mult - 1)) * attack_rate
dummy_ttk_sec = ceil(boss_hp / avg_hit_damage - 1) / attack_rate
real_fight_sec = dummy_ttk_sec / combat_uptime_ratio
```

| Variable | Type | Range | Source | Description |
| :--- | :--- | :--- | :--- | :--- |
| `boss_hp` | int | `1750` (P2) / `3700` (P1+P2) | `BossDeathPhase2Data` | Tuned Phase 2 HP (`1750`) and combined encounter HP (`1950 + 1750`) |
| `effective_dps` | float | `60.75–135.78` | `sim-combat-ttk-boss-death-phase2.json` | Verified starter & 4-scroll Sword/Bow DPS profiles |
| `combat_uptime_ratio` | float | `0.40–0.50` | design target | Fraction of active combat spent landing hits between dodges |

**Verified `ags simulate combat-ttk --seed 42` Output (`PASS`, `0 warnings`):**
- `hero_sword_0scrolls` (`77.59 DPS`): P2 **`22.50s`** (`46` hits) · Combined P1+P2 **`47.50s`** (`96` hits) -> `~50s` P2 / `~117s` total live.
- `hero_sword_4scrolls` (`135.78 DPS`): P2 **`12.50s`** (`26` hits) · Combined P1+P2 **`27.00s`** (`55` hits) -> `~28s` P2 / `~72s` total live.
- `hero_bow_0scrolls` (`60.75 DPS`): P2 **`28.15s`** (`39` hits) · Combined P1+P2 **`60.74s`** (`83` hits) -> `~62s` P2 / `~145s` total live.
- `hero_bow_4scrolls` (`106.31 DPS`): P2 **`16.30s`** (`23` hits) · Combined P1+P2 **`34.07s`** (`47` hits) -> `~36s` P2 / `~88s` total live.

### 3. Stun Diminishing Returns (`Entity.hx` Parity)
```
diminishing_factor = (hit_index == 1) ? 1.0 : (hit_index == 2 ? 0.5 : 0.0)
effective_stun_sec = (has_super_armor || is_cinematic) ? 0.0 : raw_stun_sec * (1.0 - base_stun_resist) * diminishing_factor
```

| Variable | Type | Range | Source | Description |
| :--- | :--- | :--- | :--- | :--- |
| `raw_stun_sec` | float | `0.1–2.0` | incoming hit (e.g. Air Stomp `1.0s`) | Base stun duration applied by player ability |
| `base_stun_resist` | float | `0.90` | `BossDeathPhase2Data` | Matches Phase 1 `BossDeathData.asset:46` |
| `hit_index` | int | `1–N` | runtime `10.0s` sliding window | 3rd+ hit returns `0.0` WITHOUT extending the `10.0s` expiry window |

**Expected output range:** `0.0s` to `0.20s` base (`0.45s` scripted interrupt stagger when Air Stomp hits during non-Super-Armor charge).  
**Edge case:** Interrupting a skill immediately clears any queued Stage 2B Rhythm Pair follow-up.

### 4. Hardware DSP 150 BPM Sample-Exact Music Scheduling
```
samples_per_beat = 44100 * (60 / 150) = 17640 (exact integer)
samples_per_bar  = 4 * 17640          = 70560 (exact integer)
t_loop_start     = (dsp_time + 0.08) + (282240 / 44100.0)   // exact 6.400000s 4-bar intro
fade_start_dsp   = dsp_time + (0.40 - ((dsp_time - t_loop_start) % 0.40))
```

| Variable | Type | Range | Source | Description |
| :--- | :--- | :--- | :--- | :--- |
| `dsp_time` | double | `> 0.0` | `AudioSettings.dspTime` | Hardware audio clock (immune to frame-rate jitter) |
| `t_loop_start` | double | `> dsp_time` | calculated | Synchronized start tick for both `mus_boss2_eclipse_loop_01.ogg` and silent `mus_boss2_overdrive_stem_01.ogg` |

**Expected output range:** `0` sample drift across 48-bar (`76.800s`, `3,386,880`-sample) loop seams (`loop_seam_delta < 0.015`).

---

## Edge Cases

| Scenario | Expected Behavior | Rationale |
| :--- | :--- | :--- |
| **Player dashes/jumps fast toward `DAExit` during `FakeVictoryLure`** | `Phase2AmbushTrigger` spans full ceiling height (`15.0u`) at `x = +11.25u` (`w = 2.5u`) + `Update()` X-sweep fallback (`heroX >= 10.50u`) + `DAExit` collider stays hard-disabled. Hero X clamps `<= +11.60u` before `RightArenaWall` (`+13.50u`) slams shut. | Eliminates tunneling, jumping over the trigger, collider pinching, or premature `RunSession.CompleteRun()`. |
| **Player misses Vitality Remnant orb on floor** | Crossing `Phase2AmbushTrigger` automatically grants the **up to `+2` Flask charges + `+30% MaxHP` heal** and recalls Bow arrows before `Sequence E` locks control. | Guarantees fair Phase 2 survival budget without forcing players to backtrack onto the corpse. |
| **Player uses Health Flask (`[F]`/`[Q]`) at Full HP, `0` Flasks, or during Cutscene Lock** | Blocked with zero charge loss (shows `"Đầy máu"` at Full HP; silent/amber flash at `0` flasks; ignores input during `EnterTransitionLock` / `IsChoosing` / `HitStop.IsMenuPaused`). | Prevents wasted Flask charges and mid-cutscene state conflicts. |
| **Player opens `I3_HealingChest` with Full Flasks (`CurrentFlasks == MaxFlasks`)** | Shows `"Bình máu đã đầy"` without spending chest charge or gold; only consumes 1 use/gold when `CurrentFlasks < MaxFlasks`. | Mirrors existing `U05` anti-waste chest discipline for the new Flask economy. |
| **Player picks up `FlaskCapacityPickup` in `NhaGiamGiengChuong` while holding `< 2` Flasks (e.g. `1/2` or `0/2`)** | Sets `MaxFlasks = 3` AND sets `CurrentFlasks = 3` immediately (*tính là bình full*). | Honors explicit design contract (`3/3` full on upgrade pickup) and rewards exploration. |
| **Player holds `[E]` / `[Space]` (`0.6s`) to skip Sequence E or F** | Single-frame atomic snap (`ApplySnapToPhase2Combat` / `ApplySnapToTrueVictory`) sets exact walls, boss visibility, `BossHealthBarHud`, `DeathArenaSkyRig`, camera, music (`skipIntro: true`), and `0.5s` grace invulnerability. | Prevents retry fatigue and guarantees zero stuck letterboxes, invulnerability leaks, or silent BGM. |
| **Player opens Pause Menu mid-cutscene or mid-VO** | `BossUnscaledWait` freezes on `HitStop.IsMenuPaused`; `ResetNonMenuHitStop` preserves `Time.timeScale = 0f`; `AudioSettingsService` composes Pause ducking with active VO ducking cleanly. | Zero timeScale clobbering or desynced cutscene/audio playback on unpause. |
| **Player dies in Phase 2 or during Lure/Awakening** | `AbortAndCleanup()` cancels `_sequenceCts`, releases all `BossSubEntityPools`, stops all 3 music sources + `_voSource`, clears VO ducking, resets `DeathArenaSkyRig` & lights, disables `Phase2AmbushTrigger`, and locks `DAExit`. | Zero stale Phase 2 hazards, crimson lighting, or lingering triggers on `RunSession` retry. |
| **Boss hits `<= 45% HP` mid-skill charge or mid-`P2_ULT`** | Stage 2B `P2OverdriveScream` defers until current skill returns to `P2ActionSelect` (`!IsChargingSkill && !IsCinematicActive`). | Prevents broken hitboxes, orphaned projectiles, or cut-off Ultimate gauntlets. |
| **Standalone Phase 1 regression (`_phases.Count == 1`)** | `EncounterPhaseHandoffMode` defaults to `Immediate`; `Phase2AmbushTrigger` stays disabled; `UnlockExit()` unlocks `DAExit` identically to Phase 1. | Preserves `342/342` EditMode + `21/21` PlayMode Phase 1 guarantees at every commit. |

---

## Dependencies

| System | Direction | Nature of Dependency |
| :--- | :--- | :--- |
| `BossDeath Phase 1` (`IBossPhase`, `BossEncounterController`, `DeathDefeatState`, `DeathMovementMotor`, `DeathDefeatLightningFx`, `DeathArenaSkyRig`) | This depends on Phase 1 | Extends encounter handoff, reuses 30 Hz flight physics, lightning renderer, sky rig, and `BossDeath.asmdef` (strictly 9 refs). |
| `Combat` (`Health`, `Hurtbox`) | Bidirectional | Consumes `Health` damage filtering/lethal interception; adds `Health.Heal(int)` for Vitality Remnant `+30%` heal and uses `RestoreFull()` on Flask sip. |
| `Player` & `NhaGiamGiengChuong` (`PlayerController`, `PlayerFlaskInventory`, `HealingChest`, `FlaskCapacityPickup`, `PlayerBow`, `PlayerInputReader`) | Bidirectional | Adds Phase 2 Health Flask system (`2/2` start, `[F]`/`[Q]` drink, `HealingChest` flask-refill rework, `+1` MaxFlask pickup -> `3/3` full); uses transition locks, `0.5s` grace, `IsSkipHeld`, and `ResetShots()`. |
| `CameraSystem` (`CameraFollow2D`) | This depends on Camera | Uses `BeginFocusOverride`/`EndFocusOverride`, `Shake`/`Punch`, `ScreenShakeScale`; adds Blink hysteresis + `1.12x` combat ortho zoom. |
| `HUD` (`BossHealthBarHud`, `BossCinematicLetterboxOverlay`, `DarkFantasyHud`, `MinimapHud`) | This depends on HUD | Adds `PlayEclipseRefill(0->100%)` on `BossHealthBarHud`; reuses 4-Canvas overlay hierarchy without adding a 5th Canvas. |
| `Audio` (`MasterAudioMixer`, `AudioSettingsService`, `CombatAudioHub`) | This depends on Audio | Adds `MusicOverdriveSource`, `BossVoSource` (`VO`), runtime VO ducking (`-4 dB` / `-3 dB`), and `AudioCaptionEvent` hooks. |
| `RunFlow` (`RunSession`, `LevelExitTrigger`) | This feeds RunFlow | Holds `DAExit` locked during `FakeVictoryLure`; triggers true `RunSession.CompleteRun()` strictly after Phase 2 `Sequence F`. |

---

## Tuning Knobs

| Parameter | Current Value | Safe Range | Effect of Increase | Effect of Decrease |
| :--- | :---: | :---: | :--- | :--- |
| `MaxFlaskStart` / `MaxFlaskUpgraded` | `2` / `3` | `1–2` / `3–4` | Deeper healing stamina across Stages 1–3 | Harsher single-run attrition |
| `BetweenPhaseFlaskRefill` / `HealRatio` | `+2` / `0.30` | `1–3` / `0.20–0.45` | Full flask recharge guaranteed even from `0/3` | Lower recovery between Phase 1 and Phase 2 |
| `MaxHealth` (Phase 2) | `1750` | `1550–1950` | Longer climax (`>150s` combined bow risk) | Shorter burst (`<12s` 4-scroll sword floor risk) |
| `Stage2BHpThresholdRatio` | `0.45` | `0.35–0.55` | Longer Overdrive with more Rhythm Pairs | Shorter Overdrive finale |
| `Stage2ASpeedMultiplier` / `Stage2BSpeedMultiplier` | `1.15x` / `1.32x` | `1.05–1.25x` / `1.20–1.40x` | Tighter dodge windows, faster pace | Slower, closer to Phase 1 tempo |
| `RhythmPairChanceStage2B` | `0.40` | `0.25–0.55` | More 2-move combos and exhaustion punishes | Mostly solo attacks in Stage 2B |
| `RhythmPairBreathGapSeconds` | `0.38s` | `0.35–0.45s` | Easier roll recovery between moves | Risks overlapping `0.37s` Roll CD (UNFAIR below `0.35s`) |
| `StormChargeRequiredForUlt` | `5` | `4–7` | Fewer `P2_ULT` casts; rewards shard breaks less | More frequent `P2_ULT` gauntlets |
| `UltCenterCollapseDamage` | `48` | `40–55` | Harsher center-zone punishment (`48%` max) | Low stakes vs 2–3 full-heal flasks |
| `MaxActiveStormShards2A` / `2B` | `2` / `3` | `1–3` / `2–4` | Denser conductive arcs; more Bow targets | Simpler arena floor/air sightlines |

---

## Visual/Audio Requirements

| Event | Visual Feedback | Audio Feedback | Priority |
| :--- | :--- | :--- | :---: |
| **Ambush Door Slam (`E1`)** | `RightArenaWall` + `BossDoor` slam, `WallSlamDust`, amber exit occluded, 2.35:1 letterbox | Ambience vacuum cut + `sfx_boss2_door_slam_01.wav` + `vo_boss2_ambush_mock_01.wav` (`VO`) | Critical |
| **Metamorphosis Strike (`E4`)** | `BossMetamorphosisDissolve2D` (`0->1` P1, `1->0` P2), zenith bolt, 1 photosafe flash (`a=0.52`), crimson-gold `BossRimLight` + `BossCoreLight`, `SkyRig` `1.80x` | `sfx_boss2_eclipse_drop_01.wav` + `vo_boss2_awakening_roar_01.wav` + DSP `mus_boss2_eclipse_intro_01.ogg` -> `loop_01.ogg` | Critical |
| **Skill Telegraphs (`P2_01..P2_05`)** | Colorblind-safe geometric tells: dashed rails + chevron (`P2_02`), plumb rail (`P2_01`), gold tether (`P2_03`), `X` reticle (`P2_04`), `>>>` locked rail (`P2_05`) | Distinct `<0.6s` `Critical` cues routed via `CombatAudioHub.PlayClip` (`panStereo` + `AudioCaptionEvent`) | Critical |
| **Stage 2B Overdrive (`<=45%`)** | `SkyRig` `2.30x`, Shards LUT Row 2->3, `BossCoreLight` `2.4 Hz`, crimson double shockwave | `sfx_boss2_overdrive_shift_01.wav` + `vo_boss2_overdrive_scream_01.wav` + beat-quantized `mus_boss2_overdrive_stem_01.ogg` | Critical |
| **`P2_ULT` Eclipse Judgement** | `1.12x` wide combat zoom, hatched danger band vs hollow dashed safe rings, `0.38` eclipse veil (HUD stays visible) | `sfx_boss2_supernova_charge_01.wav` -> staggered thunder -> `sfx_boss2_supernova_release_01.wav` | Critical |
| **True Final Disintegration (`Sequence F`)** | Upward `BossMetamorphosisDissolve2D` (`0->1`), zero corpse, falling cracking Storm-Crown -> ash, sky parts to dawn `#1D2E42` + moonbreak rays | `vo_boss2_final_death_01.wav` + `sfx_boss2_eclipse_shatter_01.wav` + `sfx_boss2_crown_drop_01.wav` + `sfx_boss2_true_victory_01.wav` | Critical |

---

## Game Feel

### Feel Reference
- **Target Feel:** *Hollow Knight*'s **Nightmare King Grimm** (crisp `0.52–0.78s` unmistakable visual/audio tells followed by razor-sharp execution and clean `0.45–0.65s` punish windows) fused with *Dead Cells*' **Queen / Conjunctivius** multi-altitude platform rhythm and crunchy hit-stop.
- **Anti-Reference:** Unreadable bullet-hell clutter, instant-frame untelegraphed teleports, or unskippable cutscene choke locks that bypass Dodge Roll i-frames.

### Input Responsiveness

| Action | Max Input-to-Response Latency (ms) | Frame Budget (at 60fps) | Notes |
| :--- | :---: | :---: | :--- |
| Dodge Roll / Perfect Dodge vs Phase 2 hitboxes | `<= 16.7 ms` | `1 frame` | Strictly honors `PlayerController` live i-frames (`0.25s` Perfect Dodge) |
| Jump / Platform Drop-Through (`S+Space`) / Crouch | `<= 16.7 ms` | `1 frame` | Grounded Y-latch prevents vertical camera jerk during rapid altitude swaps |
| Sword / Upward Bow vs Boss & `1 HP` Storm Shards | `<= 33.3 ms` | `<= 2 frames` | `0s` Boss hit i-frames; immediate shard shatter + arrow refund feedback |
| Hold-to-Skip (`[E]`/`[Space]`) progress & snap | `<= 16.7 ms` (`600 ms` hold) | `1 frame` | Unscaled clock; pauses cleanly under `HitStop.IsMenuPaused` |

### Animation Feel Targets (`30 FPS` Master Clips Mapped to `60 Hz` Combat Timers)

| Animation / Skill | Startup (`60Hz` frames / `s`) | Active (`60Hz` frames / `s`) | Recovery (`60Hz` frames / `s`) | Feel Goal | Notes |
| :--- | :---: | :---: | :---: | :--- | :--- |
| `P2_01` Voltaic Guillotine Dive | `37f` (`0.62s`) | `14f` (`0.23s` dive) + waves | `37f` / `29f` (`0.62s` / `0.48s`) | Heavy meteor slam + juicy grounded punish | Platform safe from waves |
| `P2_02` Fulminant Spire Lattice | `47f` (`0.78s`) | `13f` (`0.22s` strike) | `33f` / `25f` (`0.55s` / `0.42s`) | Tactical safe-lane snap + bow opening | `>= 3.6u` guaranteed safe lanes |
| `P2_03` Blink-Reap Crescent | `31f` (`0.52s`) | `5f` (`0.08s` slash) | `33f` / `25f` (`0.55s` / `0.42s`) | Razor cross-up Perfect Dodge rush | Audio chime at `0.30s` |
| `P2_04` Eclipse Cross-Rend | `41f` (`0.68s`) | Projectile travel (`15.5 u/s`) | `35f` / `27f` (`0.58s` / `0.45s`) | Multi-level spatial dance (platform + crouch) | 2B ribbon at `y=2.4u` rewards crouch |
| `P2_05` Voltaic Lance Skewer | `42f` (`0.70s`; locks `@0.48s`) | `33f` (`0.55s` max dash) | `39f` / `30f` (`0.65s` / `0.50s`) | High-velocity rail commit + skid-halt punish | Super-Armor during dash only |
| `P2_ULT` Eclipse Judgement | `45–51f` per beat (`0.75–0.85s`) | 3 rhythmic beats (`6.2s` total) | `96f` (`1.60s` Overheat, `1.25x` dmg) | Climactic spectacle with full player agency | Zero choke lock; HUD stays active |

### Impact Moments

| Impact Type | Duration (ms) | Effect Description | Configurable? |
| :--- | :---: | :--- | :---: |
| Hit-stop (freeze frames) | `50–110 ms` | `50–70ms` on skills, `85ms` Overdrive scream, `110ms` True Defeat lethal freeze | Yes (`BossDeathPhase2Data`) |
| Screen shake & directional punch | `120–480 ms` | Scaled by `CameraFollow2D.ScreenShakeScale` (`[0..1]`); `0.0` eliminates all motion | Yes (Accessibility) |
| Camera zoom punch / combat wide | `350–550 ms` | `0.84x` Awakening impact; `1.12x` live combat zoom during `P2_ULT` | Yes |
| Photosafe screen flash | `220–320 ms` | Hard `<= 3 Hz` ceiling via `BossScreenFlashOverlay.TryPulse` + `ReducedFlashScale` | Yes (WCAG 2.3.1) |
| Time-scale slowdown | `220–450 ms` | `0.25x` Awakening bolt, `0.45x` Overdrive scream, `0.30x` True Shatter (never `0.0`!) | Yes |

### Weight and Responsiveness Profile
- **Weight:** Boss feels sovereign and electric — crisp stillness during telegraphs exploding into high-velocity bolts/dashes, contrasted with weighty grounded skid-halts and dive impacts.
- **Player control:** Maximum player control at every active combat frame — zero stun-lock chains, zero forced camera hijack during combat, instant roll/jump/crouch agency.
- **Snap quality:** Binary, unmistakable transition from anticipation (dashed/chevron/chime tell) to active strike (additive HDR flash + thunder transient).
- **Failure texture:** Every hit reads instantaneously as a clear player mistake ("I rolled early before the chime", "I didn't duck the `y=2.4u` return ribbon", "I stayed inside the `6.5u` center ring") — never RNG or visual mud.

### Feel Acceptance Criteria
- [ ] Playtesters experience genuine surprise at the `BossDoor` false-victory ambush and zero frustration from unfair mid-cutscene hits.
- [ ] Every Phase 2 attack is readable and dodgeable cleanly on a `0`-scroll `100 HP` starter kit without needing flasks or parries.
- [ ] Shattering Storm Shards feels snappy and rewarding (instant arrow refund + visible `-1` Storm Charge feedback).
- [ ] `P2_ULT` Eclipse Judgement reads as an exciting playable climax rather than an unavoidable cutscene 1-shot.

---

## UI Requirements

| Information | Display Location | Update Frequency | Condition |
| :--- | :--- | :--- | :--- |
| **Player Health Flask HUD** | `PlayerHUD` beside Health Bar (`fioleB_00.png` + `fioleBliquidGreen_00.png`, `[F]`/`[Q]` badge in `jetbrains_mono_regular.ttf` >= 16px) | On flask drink / chest refill / upgrade pickup / remnant claim | Visible across all 3 stages whenever `DarkFantasyHud.IsVisible == true` |
| **Phase 2 Boss Health Bar (`0->100%` Eclipse Refill)** | Top-center `BossHealthBarHud` (`crimson_pro_bold.ttf` >= 20px, `jetbrains_mono_regular.ttf` >= 18px) | Continuous on `Health.Changed` (`0.85s` refill in Beat E5) | Visible from Beat E5 (`t=3.95s`) through `Sequence F` Beat `F1` |
| **Phase 2 Title Card** | Upper-center `BossTitleCard` (`DEATH, STORM-CROWNED` / `Tử Thần — Lôi Thực`) | One-shot `1.30s` animation (`0.20s` in / `0.90s` hold / `0.20s` out) | Beat E5 (`t=3.65s`), snapped to `0` on skip |
| **Storm Charge Indicator (`0–5` pips)** | Diegetic orbiting Storm Shards around Boss + subtle 5-pip gold arc beneath `BossHealthBarHud` | On skill end, `45%` scream (`+2`), or shard shatter (`-1`) | Active throughout Phase 2 combat |
| **Hold-to-Skip Progress Pill** | Bottom-right inside bottom letterbox (`"Giữ [E] / [Space] để bỏ qua"`, `crimson_pro_regular.ttf` >= 18px) | Every frame while `IsSkipHeld` (`0 -> 1` over `0.6s` unscaled) | Active during Sequence E and Sequence F |
| **Closed Captions & Sound-Radar** | Bottom safe area above HUD (`>= 18px` `crimson_pro_regular.ttf`, `[L]`/`[R]`/`[C]` chevron) | Event-driven via `AudioSettingsService.OnAudioCaptionEvent` | Active whenever `Audio.CaptionsEnabled == true` |

---

## Cross-References

| This Document References | Target GDD / Spec | Specific Element Referenced | Nature |
| :--- | :--- | :--- | :--- |
| Phase 1 fallen-corpse end-state & `IBossPhase` handoff | `design/narrative/cutscenes/boss-death-shotlist.md` | Sequence D Beat `D5` fallen corpse on `FloorY` | State trigger |
| Arena coordinates & Player movement kinematics | `design/levels/metric-kit.md` | `Player` jump (`3.0u/5.6u`), roll (`4.0u / 0.37s CD`), crouch (`0.9u`), `DeathArena` `25.5u` envelope | Rule dependency |
| Palette, PPU, Bloom & Audio ceilings | `design/art/style-bible.yaml` | `max_delta_e: 28`, `32 PPU Point`, `bloom_threshold: 1.05`, `-16 LUFS / -3 dBFS` | Rule dependency |
| 5-Bus Mixer, Polyphony & WebGL RAM caps | `design/audio/sound-bible.md` | `MasterAudioMixer` 5-bus topology, `VO` ducking (`-4/-3 dB`), `<= 32 MB` WebGL audio budget | Rule dependency |
| Phase 1 `1950 HP` baseline & 4 attacker profiles | `design/balance/sim-combat-ttk-boss-death-phase1.json` | Starter & 4-scroll Sword/Bow DPS inputs | Data dependency |
| Visual, Shader, Lighting & Animation blueprint | `design/art/boss-death-phase2-lookdev-vfx-anim.md` | `BossMetamorphosisDissolve2D`, `StormLightningArc2D`, `<= 96` particles, 14 `30 FPS` clips | Ownership handoff |
| Sequence E & F cutscenes & Blink camera rules | `design/narrative/cutscenes/boss-death-phase2-shotlist.md` | `Phase2AwakeningSequence`, `Phase2TrueDefeatSequence`, `ApplySnap*` contracts | Ownership handoff |
| Phase 2 Music & 30-asset Audio blueprint | `design/audio/boss-death-phase2-audio-music.md` | `150 BPM` DSP schedule, Stage 2B additive stem, `21.63/32 MB` WebGL budget | Ownership handoff |
| Unity 6 C# Architecture & 8-Node DAG | `docs/architecture/boss-death-phase2-architecture.md` | `DeathPhase2Controller`, `DeathPhase2AiDirector`, `BossSubEntityPools`, `BossDeath.asmdef` 9-ref lock | Ownership handoff |

---

## Acceptance Criteria

- [ ] **AC-1 (Zero Phase 1 Regression):** `_phases.Count == 1` and `EncounterPhaseHandoffMode.Immediate` pass all `342/342` EditMode + `21/21` PlayMode tests unchanged; `BossDeath.asmdef` stays strictly at 9 references.
- [ ] **AC-2 (False-Victory Ambush & Anti-Bypass):** After Phase 1 defeat, walls + `BossDoor` open while `DAExit` collider stays disabled; Vitality Remnant grants **up to `+2` Flask charges + `+30% MaxHP` heal** and resets Bow arrows; crossing `Phase2AmbushTrigger` (`x=+11.25u, h=15u`) slams barriers without pinching Hero and runs `Sequence E` (`6.00s`) with `0.6s` Hold-to-Skip atomic snap.
- [ ] **AC-3 (Health Flask Economy — Scoped to Phase 2 Branch):** Player starts runs with `2/2` flasks (`[F]`/`[Q]` restores 100% HP over `0.35s` sip, blocked at full HP/cutscene), `I3_HealingChest` refills flasks instead of healing HP (`"Bình máu đã đầy"` when full), `FlaskCapacityPickup` in `NhaGiamGiengChuong` upgrades capacity `2 -> 3` full (`3/3`), and `RunSession` carries flask state across Stages 1–3.
- [ ] **AC-4 (Fair High-Tempo Phase 2 Combat):** `DeathPhase2Controller` (`1750 HP`) executes all 5 active skills (`P2_01..P2_05`), destructible `P2_PASSIVE` Storm Shards, Stage 2B (`<=45%`) Overdrive + 3 non-overlapping Rhythm Pairs (`>=0.35s` breath gap), and 3-beat `P2_ULT` Eclipse Judgement with **0** `BypassInvulnerability` callsites and `ags simulate combat-ttk` **`PASS`**.
- [ ] **AC-5 (True Disintegration Finale):** Defeating Phase 2 executes `Sequence F` (`7.00s`) leaving zero corpse on `FloorY`, dropping/shattering the Storm-Crown, shifting sky to moonbreak dawn, and unlocking real `DAExit` -> `RunSession.CompleteRun()`.
- [ ] **AC-6 (Visual, Shader, Lighting & WCAG Gates):** Dedicated bespoke Phase 2 Boss sprites (`Assets/_Project/Art/Characters/Bosses/Death/Phase2/`) faithfully extend Phase 1 `Adele` silhouette/outline lineage; `BossMetamorphosisDissolve2D` + `StormLightningArc2D` pass `ags media check shader` (`0 FAIL`, `0` URP 2D SRP Batcher warnings); all swatches `Delta-E <= 28`, focal-luma delta `>= 0.30`, `m_ShadowsEnabled: 0` on decorative lights, `<= 96` active particles, and `<= 3 Hz` flash ceiling.
- [ ] **AC-7 (Audio & WebGL Budgets):** All 30 Phase 2 audio assets pass `ags media check audio` (`0 FAIL, 0 WARN`); `150 BPM` DSP intro->loop+overdrive stem schedule stays sample-exact; VO sidechain ducking (`-4 dB / -3 dB`) verified; total WebGL audio RAM `<= 32 MB` (`21.68 MB` projected).
- [ ] **AC-8 (Performance & Data-Driven Discipline):** Phase 2 AI + FSM + Pools tick `< 2.0 ms/frame` with `0 B/frame` steady-state GC allocation; zero hardcoded combat constants outside `BossDeathPhase2Data`.

---

## Open Questions

| Question | Owner | Deadline | Resolution |
| :--- | :--- | :--- | :--- |
| Canonical Shape-Shift Form (**Storm-Crowned Eclipse Reaper**) & Bespoke Phase-1-Faithful Asset Line | User (Senpai) | 2026-12-11 | **LOCKED by user** — bespoke Phase 2 sprites strictly preserving Phase 1 `Adele` silhouette/reaper lineage |
| Run-Wide **Health Flask (*Bình Máu*) System** + Between-Phase (`+2` Flasks & `+30% MaxHP`) | User (Senpai) | 2026-12-11 | **LOCKED by user** for `feat/boss-death-phase2` implementation (`2/2` start, Chest refill, `NhaGiamGiengChuong` `+1 -> 3/3` full pickup, Remnant `+2` flasks + `+30% MaxHP`) |
| Confirm `FlaskCapacityPickup` exact Prison room slot in `NhaGiamGiengChuong` + confirm Vietnamese Title Card subtitle | User (Senpai) | 2026-12-11 | **LOCKED (2026-12-11):** Placed in **`Room S` Alchemy Lore Room (`U1_UpperPromenade`, `(54.25, 24.0)`, `I28_FlaskCapacityPickup`)**; Vietnamese Title Card subtitle locked to **`Tử Thần — Lôi Thực`** |
| Phase 2 tight `SpriteAtlas` packing vs deferred Phase 1 `DeathArena` WebGL texture compression (`675.99 MB`) | Technical Director + User | 2026-12-11 | **LOCKED (2026-12-11):** Phase 2 new sprites ship with tight `SpriteAtlas` packing (`<= 32 MB` WebGL2 budget in `T07`); legacy Phase 1 `DeathArena` WebGL texture compression is **explicitly split into a separate branch** after PR #45 merges (logged in `.stackpowers/deferred-work.md`) |
