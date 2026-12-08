# Unity 6.3 LTS — Breaking Changes

**Last verified:** 2026-02-13

This document tracks breaking API changes and behavioral differences between Unity 2022 LTS
(likely in model training) and Unity 6.3 LTS (current version). Organized by risk level.

## HIGH RISK — Will Break Existing Code

### Entities/DOTS API Complete Overhaul
**Versions:** Entities 1.0+ (Unity 6.0+)

```csharp
// ❌ OLD (pre-Unity 6, GameObjectEntity pattern)
public class HealthComponent : ComponentData {
    public float Value;
}

// ✅ NEW (Unity 6+, IComponentData)
public struct HealthComponent : IComponentData {
    public float Value;
}

// ❌ OLD: ComponentSystem
public class DamageSystem : ComponentSystem { }

// ✅ NEW: ISystem (unmanaged, Burst-compatible)
public partial struct DamageSystem : ISystem {
    public void OnCreate(ref SystemState state) { }
    public void OnUpdate(ref SystemState state) { }
}
```

**Migration:** Follow Unity's ECS migration guide. Major architectural changes required.

---

### Input System — Legacy Input Deprecated
**Versions:** Unity 6.0+

```csharp
// ❌ OLD: Input class (deprecated)
if (Input.GetKeyDown(KeyCode.Space)) { }

// ✅ NEW: Input System package
using UnityEngine.InputSystem;
if (Keyboard.current.spaceKey.wasPressedThisFrame) { }
```

**Migration:** Install Input System package, replace all `Input.*` calls with new API.

---

### URP/HDRP Renderer Feature API Changes
**Versions:** Unity 6.0+

```csharp
// ❌ OLD: ScriptableRenderPass.Execute signature
public override void Execute(ScriptableRenderContext context, ref RenderingData data)

// ✅ NEW: Uses RenderGraph API
public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
```

**Migration:** Update custom render passes to use RenderGraph API.

---

## MEDIUM RISK — Behavioral Changes

### Addressables — Async Handle Awaiters & Error Checking
**Versions:** Addressables 2.x (Unity 6.0+)

Await `AsyncOperationHandle<T>` directly (`await handle;`) with Unity 6 `Awaitable` methods instead of `await handle.Task` (which breaks on single-threaded WebGL builds), and always verify `handle.Status == AsyncOperationStatus.Succeeded` before consuming `handle.Result`.

```csharp
// ❌ OLD: Blocking or Task-based awaiting (WebGL-hostile) & unchecked Result
var handle = Addressables.LoadAssetAsync<Sprite>("key");
var sprite = await handle.Task;

// ✅ NEW: Native handle awaiter + Awaitable + explicit status check
public async Awaitable<Sprite> LoadSpriteAsync(string key) {
    AsyncOperationHandle<Sprite> handle = Addressables.LoadAssetAsync<Sprite>(key);
    await handle;
    if (handle.Status != AsyncOperationStatus.Succeeded) {
        Debug.LogError($"Failed to load '{key}': {handle.OperationException}");
        Addressables.Release(handle);
        return null;
    }
    return handle.Result;
}
```

---

### Physics — Default Solver Iterations Changed
**Versions:** Unity 6.0+

Default solver iterations increased for better stability.
Check `Physics.defaultSolverIterations` if you rely on old behavior.

---

## LOW RISK — Superseded APIs & Framework Selection Notes

### UI Toolkit vs UGUI (`Canvas`)
**Status:** Both actively supported (**UGUI is NOT deprecated**)
**Guidance:** Prefer **UI Toolkit** for scalable screen/HUD layouts; prefer **UGUI (`Canvas` + `TextMeshProUGUI`)** for world-space/diegetic 3D canvases and custom shader/mesh widget effects. Legacy `UnityEngine.UI.Text` is superseded by `TextMeshProUGUI`.

---

### VFX Graph vs Shuriken (`ParticleSystem`)
**Status:** Both actively supported (**`ParticleSystem` is NOT deprecated**)
**Guidance:** Use **Visual Effect Graph (VFX Graph)** for high-count GPU compute-shader effects; use **Shuriken (`ParticleSystem`)** for CPU-driven, mobile, or physics-collision particles. (Only the pre-Shuriken `ParticleEmitter` was removed.)

---

### Legacy `Animation` Component
**Status:** Deprecated (Still Functional)
**Replacement:** Animator Controller (Mecanim) / Playables API

---

## Platform-Specific Breaking Changes

### WebGL
- **Unity 6.0+**: WebGPU is now the default (WebGL 2.0 fallback available)
- Update shaders for WebGPU compatibility

### Android
- **Unity 6.0+**: Minimum API level raised to 24 (Android 7.0)

### iOS
- **Unity 6.0+**: Minimum deployment target raised to iOS 13

---

## Migration Checklist

When upgrading from 2022 LTS to Unity 6.3 LTS:

- [ ] Audit all DOTS/ECS code (complete rewrite likely needed)
- [ ] Replace `Input` class with Input System package
- [ ] Update custom render passes to RenderGraph API
- [ ] Replace `await handle.Task` in Addressables calls with `await handle` (`Awaitable`) + `AsyncOperationStatus` checks
- [ ] Test physics behavior (solver iterations changed; replace `Rigidbody.velocity` with `linearVelocity` and `RaycastNonAlloc` with `Physics.Raycast` / `RaycastCommand`)
- [ ] Choose UI Toolkit (screen/HUD) vs UGUI + TextMeshProUGUI (world-space UI); replace legacy `UnityEngine.UI.Text`
- [ ] Update WebGL shaders for WebGPU
- [ ] Verify minimum platform versions (Android/iOS)

---

**Sources:**
- https://docs.unity3d.com/6000.0/Documentation/Manual/upgrade-guides.html
- https://docs.unity3d.com/Packages/com.unity.entities@1.3/manual/upgrade-guide.html

## Unity 6 (`6000.x`) Core Runtime API Shifts
- **`Rigidbody.linearVelocity` & `linearDamping`**: Replaces `.velocity` and `.drag` across 3D `Rigidbody` and `Rigidbody2D`.
- **Native `Awaitable` Async**: Built-in allocation-pooled async return type (`NextFrameAsync`, `FixedUpdateAsync`, `WaitForSecondsAsync`, `BackgroundThreadAsync`, `MainThreadAsync`) replacing boilerplate coroutines.
- **URP `RenderGraph` Default**: Custom render passes implement `RecordRenderGraph(RenderGraph, ContextContainer)`; Compatibility Mode is legacy fallback only.
- **GPU Resident Drawer & STP**: Batch rendering requires `SRP Batcher`-compatible shaders (`UnityPerMaterial` CBUFFER).
