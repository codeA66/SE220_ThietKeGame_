# Unity 6.3 LTS (`6000.3`) — Deprecated & Superseded APIs

**Last verified:** 2026-12-05

## Core Scripting & Object Lookup
| Deprecated / Legacy | Unity 6.3 Replacement | Notes |
|---|---|---|
| `Object.FindObjectOfType<T>()` | `Object.FindFirstObjectByType<T>()` / `FindAnyObjectByType<T>()` | Explicit deterministic vs fastest lookup; never call in `Update()` |
| `Object.FindObjectsOfType<T>()` | `Object.FindObjectsByType<T>(FindObjectsSortMode.None)` | Avoids expensive instance-ID sorting |
| Heavy `IEnumerator` async chains | `async Awaitable` (`Awaitable.NextFrameAsync()`, `FixedUpdateAsync()`) | Native zero-alloc Unity 6 async/await |
| `WWW` | `UnityWebRequest` | Modern async HTTP/download handler |
| `Application.LoadLevel()` | `SceneManager.LoadSceneAsync()` | Async scene loading |
| `.NET BinaryFormatter` | `JsonUtility` / `System.Text.Json` / `MemoryPack` | `BinaryFormatter` is an RCE security vulnerability |

## Physics (3D & 2D)
| Deprecated | Unity 6.3 Replacement | Notes |
|---|---|---|
| `Rigidbody.velocity` | `Rigidbody.linearVelocity` | Renamed in Unity 6 (`6000.0+`) for clarity alongside `angularVelocity` |
| `Rigidbody2D.velocity` | `Rigidbody2D.linearVelocity` | Renamed in Unity 6 (`6000.0+`) |
| `Rigidbody.drag` / `angularDrag` | `Rigidbody.linearDamping` / `angularDamping` | Renamed in Unity 6 |
| `Physics.RaycastAll()` / `Physics.RaycastNonAlloc()` | `Physics.Raycast(..., out hit, ...)` (single) / `RaycastCommand.ScheduleBatch()` (multi/batch) | `RaycastAll` allocates GC; `*NonAlloc` is `[Obsolete]` in Unity 6 |

## Input, UI, Particles & Rendering
| Legacy / Superseded | Unity 6.3 Replacement | Notes |
|---|---|---|
| `UnityEngine.Input.GetKey/GetAxis` | `UnityEngine.InputSystem` (`InputAction`) | Action-map rebinding + multi-device hot-swap |
| `UnityEngine.UI.Text` (legacy font) | `TextMeshProUGUI` (uGUI) or UI Toolkit `Label` | **Note**: `Canvas` (uGUI) and `ParticleSystem` (Shuriken) are **NOT** deprecated — both remain fully supported alongside UI Toolkit and VFX Graph |
| URP `ScriptableRenderPass.Execute()` | `ScriptableRenderPass.RecordRenderGraph()` | RenderGraph is the default URP 17+ pipeline in Unity 6 |
| `ComponentSystem` / `Entities.ForEach` | Unmanaged `ISystem` + `IJobEntity` (`[BurstCompile]`) | Entities 1.3+ DOTS standard |
| `Resources.Load()` in production | `Addressables.LoadAssetAsync<T>()` | Explicit memory lifecycle & bundle streaming |

## Quick Unity 6 Migration Example
```csharp
using System.Threading;
using UnityEngine;

public class PlayerDash : MonoBehaviour
{
    [SerializeField] private Rigidbody _rb;

    public async Awaitable DashAsync(Vector3 dir, float speed, CancellationToken ct)
    {
        _rb.linearVelocity = dir * speed;
        await Awaitable.WaitForSecondsAsync(0.2f, ct);
        _rb.linearVelocity = Vector3.zero;
    }
}
```
**Sources:** https://docs.unity3d.com/6000.0/Documentation/Manual/UpgradeGuideUnity6.html
