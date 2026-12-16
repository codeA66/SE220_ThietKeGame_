# 2D Platformer Spatial Metric Kit (`SE220_ThietKeGame_`)

**Source of Truth:** Derived directly from [PlayerMovementConfig.asset](../../Assets/_Project/Features/Player/Data/PlayerMovementConfig.asset), `Player.prefab`, and `NhaGiamGiengChuongBuilder.cs` (v8).  
**Unit System:** `1.0 Unity unit (u) = 1.0 grid tile` (`24 px` in Prison masonry, `32 px` on Player/Enemy sprites).

---

## 1. Player Physical Envelope & Movement Kinematics

| Metric | Verified Value | Source / Rule |
| :--- | :--- | :--- |
| **Standing Collider** | `0.80 u` wide × `1.60 u` tall (pivot at feet, offset `y = +0.80 u`) | `Player.prefab` |
| **Crouching Collider** | `0.80 u` wide × `0.90 u` tall | `_crouchShrinkCollider: 1`, `_crouchColliderHeight: 0.9` |
| **Run Speed (Ground / Air)** | `8.6 u/s` ground · `7.4 u/s` air | `_runSpeed`, `_airSpeed` |
| **Gravity / Fall Gravity** | `3.5x` base (`-34.335 u/s²`) · `1.5x` fall mult (`-51.5 u/s²`) · terminal `-20.0 u/s` | `_gravityScale`, `_fallGravityMultiplier`, `_maxFallSpeed` |
| **Single Jump (Hold)** | `_jumpBaseVelocity: 7.6`, `_jumpHoldBoost: 6.4` (`0.05s`) -> `~2.85–3.0 u` vertical apex | Comfortably clears `2.0 u` steps with `0.85 u` margin |
| **Double Jump (Air Jump)** | `1` air jump at `_airJumpVelocity: 13.8` (`+2.77 u` additional climb -> `~5.6 u` combined) | `_maxAirJumps: 1` |
| **Wall Cling & Wall Jump** | Slide max `2.8 u/s`; jump `(9.5, 13.2) u/s`; up to `3` wall jumps per air (`0.12s` horiz lock, `0.14s` regrab CD) | `_wallClingEnabled: 1` |
| **Coyote Time & Jump Buffer** | `120 ms` (`0.12s`) coyote · `120 ms` (`0.12s`) input buffer | `.ags/rules/animation-3cs.md` floor (`80–150 ms`) |
| **Dodge Roll** | `0.40s` duration, `14.0 -> 6.0 u/s` (`~4.0 u` horizontal span), `0.37s` CD, `0.25s` perfect-dodge window | `_rollDuration`, `_rollStartSpeed`, `_rollEndSpeed` |
| **Ledge Climb** | Chest check `0.90 u`, head clearance `1.70 u`, probe `0.25 u`, one-way tolerance `0.42 u` | `_ledgeClimbEnabled: 1` |
| **Chain Climb** | `4.0 u/s` vertical, hand offset `0.24 u`, trigger width `0.50 u` (`Climbable` layer) | `_climbSpeed`, `NhaGiamGiengChuongBuilder` |
| **Air Stomp** | Dive speed `25.0 u/s`, `0.15s` land recovery, `2.5 x 1.0 u` AoE, `1.0s` stun | `_stompSpeed`, `_stompArea` |

---

## 2. Architectural Clearance & Modular Kit Standards

| Architectural Element | Metric Standard | Design Rationale |
| :--- | :--- | :--- |
| **Standard Doorway / Archway** | `4.0 u` height (clear above floor) | `2.5x` standing player height (`1.6 u`); zero head-bonk on approach jump |
| **Minimum Walk-Under Platform** | Bottom soffit `>= 1.75 u` (`y = 2.0 u` top, `0.25 u` thick) | Standing collider (`1.6 u`) passes underneath with `0.15 u` margin |
| **Standard Corridor Ceiling** | `5.5 u – 7.0 u` clear height | Accommodates full single jump (`3.0 u`) + overhead sightlines & lanterns |
| **Tall Vault / Multi-Tier Room** | `14.5 u – 22.5 u` clear height | Multi-platform combat arenas (`N`, `O`, `P`, `R`, `S`, `T`, `VaultA`) |
| **Solid Floor Slab Thickness** | `1.0 u` (`-1.0..0.0`, `7.0..8.0`, etc.) | Prevents tunneling & aligns on native `1.0 u` Tilemap grid |
| **One-Way Platform Thickness** | `0.25 u` (`PlatformEffector2D`, `OneWay` layer) | Visually thin timber planks signaling drop-through (`S + Space`, `0.25s`) |
| **Staircase Rhythm (Room H)** | `2.0 u` vertical rise, `>= 3.0 u` horizontal tread | Single held jump per riser; missed jump lands cleanly on prior tread |
| **Staggered Platform Tower (Room L)** | `2.0 u` vertical rise, `>= 2.0 u` horizontal overlap strip | Player jumps straight up through overlapping one-way plank bands |
| **Vertical Climb Shafts** | `6.0 u` horizontal shaft opening capped by `OneWay` bridge (`I1`, `I6`, `I7`, `I8`, `I9`, `I10`) | Allows clean chain ascent/drop-through without snagging walls |
| **Exterior Bedrock Skirt** | `>= 6–10 u` solid fill past room walls/floors | Prevents void exposure at `orthoSize = 7.0` (`16:9` half-width `12.44 u`) |

---

## 3. Stage Envelopes & Combat Ranges

| Stage / Scene | Envelope (`W x H`) | Rooms / Zones | Enemies / Boss | Key Landmarks |
| :--- | :---: | :---: | :---: | :--- |
| **Stage 1 (`NhaGiamGiengChuong.unity`, v8)** | `337 x 80 u` (`X: -102.5..234.5`, `Y: -17..63`) | `10` room prefabs (`AB`, `CD`, `ELF`, `G`, `HJK`, `W1`, `W2`, `W3`, `U1`, `VaultA`) | `34` mob instances (`Zombie`, `Rat`, `Shield`, `Archer`, `Grenadier`) | Bell Shaft C, VaultA Sunlit Sanctuary, Sewer Exit P, Rooftop Exit F |
| **Stage 2 (`Main_Level.unity`)** | Gothic Dungeon corridor run | Multi-wing gothic dungeon | Mob gauntlet + Exit-to-Death portal | 4x painted GothicDungeon masonry, Scroll pedestals |
| **Stage 3 (`DeathArena.unity`)** | Boss Arena (`FloorY = 0.0`) | `DAEntrance` -> `DAMiddle` -> `DAExit` | `Boss_Death` (Adele Phase 1) | Open nocturnal sky vortex, 2 wooden one-way platforms, closable arena walls |
