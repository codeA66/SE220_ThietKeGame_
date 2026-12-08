# Unity 6.3 LTS — AI Navigation Reference (`com.unity.ai.navigation` 2.0+)

**Last verified:** 2026-12-05

## Component-Based NavMeshSurface
- Bake navigation meshes per prefab/chunk using `NavMeshSurface`, `NavMeshModifierVolume`, and `NavMeshLink` (legacy global window baking is removed).
- Stagger `NavMeshAgent.SetDestination` calls (`0.1–0.25s` interval or distance threshold) rather than recalculating paths every `Update()` across dozens of agents; use async `UpdateNavMesh(navMeshData)` when streaming procedural rooms.

**Sources:** https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/index.html
