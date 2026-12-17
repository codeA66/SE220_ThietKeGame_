# Unity 6.3 LTS — AI Navigation Reference (`com.unity.ai.navigation` 2.0+)

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## Component-Based NavMeshSurface Architecture
- **Legacy Static Window Removed**: Global `Window -> AI -> Navigation (Obsolete)` scene baking is replaced by `com.unity.ai.navigation` 2.0+ components (`NavMeshSurface`, `NavMeshModifier`, `NavMeshModifierVolume`, `NavMeshLink`).
- **Multi-Agent Sizes & Prefab Baking**: Attach one `NavMeshSurface` per Agent Type (`Humanoid`, `BossLarge`, `SmallCritter`) configured in `AI -> Navigation -> Agents`, and bake directly inside modular dungeon/room prefabs so procedural levels stream ready-to-use `NavMeshData`.
- **Collect Objects Mode**: Prefer `CollectObjects.Children` or `CollectObjects.Volume` (with explicit `LayerMask`) rather than `CollectObjects.All` so VFX, triggers, and distant background vistas never bloat bake time or carve false holes.

## Current API Patterns

### Staggered Repathing & Async Procedural Rebake
```csharp
public sealed class StaggeredNavChaser : MonoBehaviour
{
    [SerializeField] private NavMeshAgent agent;
    [SerializeField] private float repathInterval = 0.2f;
    [SerializeField] private float targetMoveThresholdSq = 0.25f;

    private Vector3 _lastTargetPos;
    private float _nextRepathTime;

    public void UpdateChase(Vector3 targetPos)
    {
        if (!agent.isOnNavMesh || Time.time < _nextRepathTime) return;
        if ((targetPos - _lastTargetPos).sqrMagnitude < targetMoveThresholdSq && agent.hasPath) return;

        _lastTargetPos = targetPos;
        _nextRepathTime = Time.time + repathInterval;
        agent.SetDestination(targetPos);
    }
}
```
```csharp
// Async non-blocking runtime rebuild after opening/destroying procedural geometry
AsyncOperation op = surface.UpdateNavMesh(surface.navMeshData);
// Await op.isDone before unlocking doors or spawning fresh NavMeshAgents
```

## Avoidance, Carving & Performance Budgets
| Subsystem | Production Guideline | Gotcha |
|---|---|---|
| Repath Cadence | Stagger `SetDestination()` across `0.15–0.30s` intervals with randomized phase offset | Calling `SetDestination()` every `Update()` for 50+ mobs spikes main thread |
| `NavMeshObstacle` Carving | Enable `Carve = true` ONLY on stationary/slow props (`Move Threshold >= 0.25m`, `Time To Stationary >= 0.5s`) | Carving on fast-moving enemies or doors every frame triggers constant NavMesh tile rebuilds |
| `NavMeshLink` Traversal | Disable `autoTraverseOffMeshLink` and run custom jump/climb coroutine (`agent.CompleteOffMeshLink()`) | Default linear lerp floats actors awkwardly across gaps and ladders |
| Avoidance Quality | Use `ObstacleAvoidanceType.LowQuality` or `MedQuality` on crowds; disable avoidance (`None`) on distant/idle mobs | RVO local avoidance scales poorly past ~60 dense overlapping agents |
| `NavMesh.SamplePosition` | Always validate spawn points with bounded `maxDistance <= 2.0f` and `NavMesh.AllAreas` (or specific area mask) | Large sample radii (`50f+`) scan massive tile regions synchronously |

## Common Mistakes & Gotchas
- Calling `agent.SetDestination()` before the agent is placed on a valid NavMesh (`!agent.isOnNavMesh` logs runtime errors; snap spawn via `NavMesh.SamplePosition` first and use `agent.Warp(pos)` instead of mutating `transform.position`).
- Relying on `agent.remainingDistance` on the same frame as `SetDestination()` — check `!agent.pathPending` first (`remainingDistance` reads `0` while async path calculation is pending!).
- Combining `Rigidbody` (`isKinematic = false`) with an active `NavMeshAgent` without decoupling (`updatePosition = false`), causing physics/NavMesh fighting jitter.
- Calling synchronous `surface.BuildNavMesh()` during gameplay instead of `surface.UpdateNavMesh(surface.navMeshData)` (freezes frame for `50–300ms`).

**Sources:** https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/index.html
