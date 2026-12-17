# Unity 6.3 LTS — Physics Module Reference

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## Unity 6 API Renames (Mandatory)
- Use `rb.linearVelocity` (NOT `rb.velocity`) and `rb.linearDamping` / `rb.angularDamping` (NOT `drag` / `angularDrag`) on both `Rigidbody` and `Rigidbody2D`.
- Mutate physics velocity/forces strictly inside `FixedUpdate()` (`Time.fixedDeltaTime`), enabling `RigidbodyInterpolation.Interpolate` on player and camera-tracked bodies so `120Hz+` displays render smoothly without fixed-step stutter.
- Keep `Physics.autoSyncTransforms = false` (default) so moving non-physics transforms does not flush the entire PhysX broadphase tree before every query.

## Current API Patterns

### Zero-Allocation Single-Hit & Batched Job Queries
```csharp
// Single hit: zero-GC out parameter (do NOT use [Obsolete] Physics.RaycastNonAlloc)
private bool ProbeGround(Vector3 origin, float dist, LayerMask mask, out RaycastHit hit)
{
    return Physics.Raycast(origin, Vector3.down, out hit, dist, mask, QueryTriggerInteraction.Ignore);
}

// Multi-hit / high-volume (100+ rays/tick): schedule RaycastCommand with persistent NativeArrays
private void ScheduleBatchedProbes(NativeArray<RaycastCommand> cmds, NativeArray<RaycastHit> results)
{
    JobHandle handle = RaycastCommand.ScheduleBatch(cmds, results, minCommandsPerJob: 16);
    handle.Complete();
}
```
- Never call `Physics.RaycastAll()` or `Physics.OverlapSphere()` inside `Update`/`FixedUpdate` (allocates managed arrays every tick) and avoid `[Obsolete]` `Physics.*NonAlloc` overloads in favor of `RaycastCommand` / `OverlapSphereCommand` + Burst jobs or `Physics.OverlapSphereNonAlloc` only where legacy APIs remain unreplaced (check compiler deprecation warnings in 6.3).

### Character Controller vs Kinematic/Dynamic `Rigidbody`
- **`CharacterController`**: Deterministic, zero-tumble skin-width sweep for FPS/TPS/platformers; apply custom gravity, coyote time, and step-offset explicitly; note `controller.Move()` does NOT push dynamic `Rigidbody` objects unless handled in `OnControllerColliderHit()`.
- **`Rigidbody` (`ContinuousDynamic` / `ContinuousSpeculative`)**: Required for physics-driven vehicles, ragdolls, and knockback momentum; set `maxDepenetrationVelocity` (`<= 10f`) so intersecting actors never launch into orbit.

## Collision Layers, Sub-Stepping & Frame Budgets
| Setting | Production Default | Why |
|---|---|---|
| Layer Collision Matrix | Explicit opt-in in `ProjectSettings/DynamicsManager.asset` | Keeps VFX, triggers, debris, and enemy-vs-enemy pairs out of broadphase |
| `Time.fixedDeltaTime` | `0.016667f` (`60 Hz`) or `0.02f` (`50 Hz`), `maximumDeltaTime = 0.05f` | Caps spiral-of-death physics catch-up after hitches |
| Collision Detection Mode | `Discrete` on slow bodies; `ContinuousDynamic` only on fast projectiles/hero | High-cost CCD sweeps degrade frame time when enabled globally |
| Collider Primitives | Compound `Box`/`Capsule`/`Sphere` over `MeshCollider` | Non-convex `MeshCollider` cannot move dynamically; convex meshes cost 4–10x primitive tests |
| `Physics2D` (`Box2D`) | Use `ContactFilter2D` (`useLayerMask = true`) with `Physics2D.Raycast` / `OverlapCollider` | Prevents accidental trigger hits and hidden allocations |

## Common Mistakes & Gotchas
- Writing `rb.velocity` or `rb.drag` from pre-Unity-6 training data (compile warnings/errors in Unity 6.3 LTS — always use `linearVelocity` and `linearDamping`).
- Calling `rb.MovePosition()` inside `Update()` instead of `FixedUpdate()` (breaks interpolation and tunneling prevention).
- Scaling a `Rigidbody` parent non-uniformly (`(1, 2, 1)`) — breaks `SphereCollider`/`CapsuleCollider` inertia tensors and contact normals.
- Leaving `MeshCollider.cookingOptions` unoptimized on procedural meshes or mutating `Transform.position` directly on dynamic rigidbodies (teleports through walls and bypasses sweeps).

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/PhysicsSection.html
