# Unity 6.3 LTS — Animation Module Reference

**Last verified:** 2026-12-05

## Animator & Playables Rules
- Cache parameter hashes once via `static readonly int SpeedHash = Animator.StringToHash("Speed");` — never pass raw strings to `SetFloat`/`SetTrigger` per frame.
- Set `Culling Mode = Cull Update Transforms` on off-screen enemies; use **Animation Rigging** (`com.unity.animation.rigging` Burst constraints) for two-bone foot/hand IK and aim look-at.
- Never rely on `AnimationEvent` callbacks alone for authoritative damage/ammo deduction (low-FPS blend transitions can skip events) — drive gameplay authority from deterministic state timers.

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/AnimationSection.html
