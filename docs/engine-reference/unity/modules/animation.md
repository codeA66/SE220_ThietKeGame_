# Unity 6.3 LTS — Animation Module Reference

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## Animator, Playables & Rigging Patterns
- **Hash All Parameter IDs Once**: Cache `static readonly int` hashes via `Animator.StringToHash("Speed")` — never pass raw string names to `SetFloat`, `SetBool`, or `SetTrigger` in `Update()`.
- **Playables API for Dynamic Mixing**: For combat combos, weapon swaps, or runtime-loaded clips without bloating Animator state-machine webs, compose `PlayableGraph` (`AnimationMixerPlayable` + `AnimationClipPlayable`) directly and destroy the graph in `OnDestroy()`.
- **Animation Rigging (`com.unity.animation.rigging`)**: Drive foot IK, weapon aim look-at, and procedural recoil with Burst-compiled `TwoBoneIKConstraint` / `MultiAimConstraint` jobs (`RigBuilder`) instead of `OnAnimatorIK` main-thread callbacks.
- **Root Motion vs Gameplay Velocity**: Disable `applyRootMotion` for crisp platformers/action-RPGs where deterministic movement curves govern 3Cs; if root motion is enabled on melee lunges, apply `animator.deltaPosition` inside `OnAnimatorMove()` and clamp to collision sweeps.

## Current API Patterns

### Zero-String Animator Driver + Deterministic Combat Authority
```csharp
public sealed class CharacterAnimDriver : MonoBehaviour
{
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int GroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int AttackHash = Animator.StringToHash("Attack");

    [SerializeField] private Animator animator;

    public void SyncLocomotion(float normalizedSpeed, bool grounded)
    {
        animator.SetFloat(SpeedHash, normalizedSpeed, 0.08f, Time.deltaTime);
        animator.SetBool(GroundedHash, grounded);
    }

    public void TriggerAttack()
    {
        animator.ResetTrigger(AttackHash);
        animator.SetTrigger(AttackHash);
    }
}
```
- **Never Gate Gameplay Authority on `AnimationEvent`**: Low-FPS frame spikes or rapid state-machine interrupts/crossfades (`CrossFadeInFixedTime`) can silently drop `AnimationEvent` callbacks. Drive hitbox active windows, ammo deduction, and invulnerability frames from deterministic state timers; reserve `AnimationEvent` strictly for cosmetic VFX/footstep SFX.

## Culling, Compression & Frame Budgets
| Setting / Target | Production Default | Why |
|---|---|---|
| `Animator.cullingMode` (off-screen mobs) | `CullUpdateTransforms` (or `CullCompletely` for distant ambient) | Eliminates off-screen bone matrix & skinning CPU cost |
| `Animator.updateMode` | `Normal` (use `Fixed` only when driving physics colliders via bones; `UnscaledTime` for pause/UI) | Keeps interpolation smooth at 120Hz+ |
| Keyframe Compression | `Optimal` with `Rotation Error <= 0.5`, `Position Error <= 0.5` | Cuts clip RAM 40–65% without visible foot sliding |
| Skin Weights | `4 Bones` on hero/close-ups, `2 Bones` on crowds/mobile | Halves vertex skinning ALU on mobile GPUs |
| Crossfade Blend Time | `0.06–0.12s` for responsive combat/3Cs, `0.18–0.25s` for walk/run | Avoids sluggish input latency |

## Common Mistakes & Gotchas
- Leaving `Has Exit Time = true` on locomotion-to-attack or idle-to-jump transitions (adds accidental `100–400ms` input lag).
- Leaving `Write Defaults` mixed (`true` on some states, `false` on others) in the same `AnimatorController` — pick one policy (`Write Defaults = false` recommended for layered controllers) to prevent stuck additive poses.
- Spawning/destroying `AnimatorOverrideController` at runtime without pooling or caching — causes GC spikes and runtime controller rebinds.
- Forgetting `animator.keepAnimatorStateOnDisable = true` when pooling or temporarily disabling animated entities.

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/AnimationSection.html
