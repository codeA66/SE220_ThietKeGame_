# Unity 6.3 LTS — Physics Module Reference

**Last verified:** 2026-12-05

## Unity 6 API Renames (Mandatory)
- Use `rb.linearVelocity` (NOT `rb.velocity`) and `rb.linearDamping` / `rb.angularDamping` (NOT `drag` / `angularDrag`) on both `Rigidbody` and `Rigidbody2D`.
- Mutate physics state inside `FixedUpdate()` (`Time.fixedDeltaTime`), enabling `RigidbodyInterpolation.Interpolate` on player/camera targets so high-refresh monitors (`120Hz+`) render smoothly.

## Zero-Allocation Queries (`Physics.Raycast` & `RaycastCommand`)
```csharp
// Single hit: zero-GC out parameter (do NOT use [Obsolete] Physics.RaycastNonAlloc)
private bool ProbeGround(Vector3 origin, float dist, LayerMask mask, out RaycastHit hit)
{
    return Physics.Raycast(origin, Vector3.down, out hit, dist, mask, QueryTriggerInteraction.Ignore);
}
```
- Never call `Physics.RaycastAll()` in `Update`/`FixedUpdate` (allocates `RaycastHit[]` every tick) and avoid `[Obsolete]` `Physics.*NonAlloc` methods; for multi-hit or large batches (`100+` queries/tick), schedule `RaycastCommand.ScheduleBatch` / `OverlapSphereCommand.ScheduleBatch` with persistent `NativeArray` buffers via the C# Job System + Burst.
- Configure the **Layer Collision Matrix** in `ProjectSettings/DynamicsManager.asset` so VFX/UI/trigger layers never evaluate unnecessary broadphase pairs.

**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/PhysicsSection.html
