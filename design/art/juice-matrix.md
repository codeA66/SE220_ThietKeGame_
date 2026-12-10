# 6-Channel Kinesthetic Juice Matrix & Photosensitivity Contract

**Authority:** Locked to `.ags/rules/vfx-particles.md`, `.ags/rules/animation-3cs.md`, `PlayerFeedback.cs`, `PlayerVfx.cs`, `CameraFollow2D.cs`, and `HitStop.cs`.

---

## 1. Six-Channel Combat & Movement Juice Matrix

| Event | Ch.1 HitStop / Slow-Mo | Ch.2 Camera (Shake / Punch) | Ch.3 Sprite `_Flash` | Ch.4 Particles & VFX | Ch.5 Audio Trigger | Ch.6 Pose / Physics |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Melee Light Hit** | `0.045s` freeze | Punch `0.12u / 0.08s` (facing dir) + Shake `0.06u / 0.08s` | Target `_Flash` | `GeneratedVfx.HitSpark` + `BloodDrops` (Light) | Weapon impact | Combo chain window `0.42` |
| **Melee Crit Hit** | `0.075s` freeze + `0.25s @ 0.35x` slow | Punch `0.22u / 0.11s` + Shake `0.14u / 0.12s` | Target `_Flash` | `GeneratedVfx.CritSpark` + `BloodDrops` (Heavy) | Crit impact accent | Finisher knockback `10.5` |
| **Fatal Kill** | `0.095s` freeze (retains crit slow if crit) | Punch `0.26u / 0.13s` + Shake `0.18u / 0.14s` | Target `_Flash` | `GeneratedVfx.DeathPuff` + `BloodMist` + `BloodDrops` (Gore) | Enemy death | Ragdoll/gore burst |
| **Bow Arrow Hit / Crit** | `0.035s` / `0.065s` freeze | Punch `0.10u / 0.07s` (shot dir); heavy shot release shake `0.07u / 0.08s` | Target `_Flash` | `GeneratedVfx.MuzzleFlash` + `ArrowImpact` | `SfxId.ArrowHit` (`0.75`) | Arrow lodges / recoverable |
| **Shield Stagger** | `0.055s` freeze | Punch `0.18u / 0.10s` (pushback) + Shake `0.10u / 0.10s` | Player `_Flash` `0.08s` unscaled ease-out | `GeneratedVfx.ShieldClang` + `Sparks` (Shield) | `SfxId.ShieldClang` (`0.85`) | Brief recoil lock |
| **Perfect Dodge** | `0.055s` freeze | None (preserves dodge readability) | Player `_Flash` `0.06s` unscaled ease-out | `_dodgeGlintVfx` + `PlayerAfterimages` | Dodge chime | `0.25s` window (`BeginRoll`) |
| **Player Hurt** | `0.060s` freeze | Shake `0.24u / 0.18s` | Player `_Flash` `0.12s` unscaled ease-out (single owner) | `GeneratedVfx.PlayerHitSpark` + `BloodDrops` (Light) | `SfxId.PlayerHurt` (`0.85`) | `0.20s` hurt lock + knockback |
| **Player Death** | `0.060s` freeze | Shake `0.24u / 0.18s` + beam shake | Player `_Flash` `0.20s` unscaled ease-out | `BloodDrops` (Gore+Heavy) + `PlayerBloodMist` + tracked `DriftingScarf` / `ScarfShard` | `SfxId.PlayerDeath` (`0.85`) | Scarf lift -> beam shatter |
| **Air Stomp Land** | `0.060s` freeze | Shake `0.35u / 0.30s` | None | `Debris.Shockwave` (`MaxFlightTime = 3.5s`) + `1.8x` `_landVfx` + `TrailRibbon` fade | Stomp slam | `2.5x1.0u` AoE, `1.0s` stun |
| **Player Stunned** | None | None | None | `GeneratedVfx.PlayerHitSpark` (`0.8x`) + 3 pooled `StunStar` orbiters | Stun cue | Orbiting ellipse around `y + 1.75u` |

---

## 2. Single-Owner `_Flash` & Zero-Leak Pooling Rules

1. **Exclusive `_Flash` Ownership:** `PlayerFeedback.cs` is the **sole** writer of the `_Flash` shader property on the Player `SpriteRenderer`. It reuses a cached `MaterialPropertyBlock` (`_block`) and decays smoothly (`t * t`) on `Time.unscaledTime` so flashes never stutter during `HurtHitStop`. `PlayerVfx.cs` never touches `_Flash`.
2. **Tracked & Pooled VFX Lifecycles:**
   - `PlayerVfx.cs` pools its 3 `StunStar` renderers across repeated stuns and tracks `DriftingScarf` + `ScarfShard` GameObjects and runtime `Sprite` slices for deterministic destruction in `OnDisable` / `OnDestroy`.
   - `Debris.cs` enforces `MaxFlightTime = 3.5f` so airborne chunks that miss ground always recycle to `_free` and disable the mesh component when empty.
   - `GeneratedVfx.PrewarmCommon()` pre-rasterizes common procedural hit sparks, blood mists, dust variants, and stars up front.
   - `RuntimeSprites.cs` caches its unlit shader lookup once and reuses a static `MaterialPropertyBlock` in `Prepare(...)`.

---

## 3. Photosensitivity & Accessibility Guardrails (`WCAG 2.3.1`)

- **Hard Flash Frequency Ceiling (`<= 3 Hz`):** No full-screen flash or high-luminance emissive pulse exceeds `3 flashes/second`. `Player_SpawnHeadGlow.mat` is capped at `_PulseSpeed = 2.2 Hz`.
- **Screen Shake & Punch Accessibility Scale:** `CameraFollow2D.ScreenShakeScale` (`[0.0 .. 1.0]`, default `1.0`) scales **both** random `ShakeOffset()` and directional `PunchOffset()`. Setting `0.0` eliminates all camera kick/jitter while preserving gameplay framing and hit-stop cadence.
