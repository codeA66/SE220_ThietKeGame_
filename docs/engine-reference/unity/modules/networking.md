# Unity 6.3 LTS — Networking Reference (`Netcode for GameObjects` 2.x)

**Last verified:** 2026-12-05 | **Engine:** Unity 6.3 LTS (`6000.3`)

## NGO 2.x Unified RPCs & Authority Architecture
- **Unified `[Rpc]` Attribute (NGO 2.x)**: Legacy `[ServerRpc]` / `[ClientRpc]` attributes are superseded by unified `[Rpc(SendTo.Server)]`, `[Rpc(SendTo.ClientsAndHost)]`, `[Rpc(SendTo.NotOwner)]`, and `[Rpc(SendTo.SpecifiedInParams)]` with `RpcParams` (method names must still end in `Rpc`).
- **Server Authority First**: Keep gameplay-critical state (`Health`, `Inventory`, `Currency`, `MatchPhase`) owned by `NetworkVariableWritePermission.Server`. Clients transmit **intent** (`RequestFireRpc(aimDir)`), never outcomes (`ApplyDamageRpc(target, 999)`).
- **Distributed Authority vs Client-Server**: Unity 6 + NGO 2.x adds optional **Distributed Authority** via Unity Multiplayer Services for casual co-op, but competitive or anti-cheat gameplay still requires Dedicated Server (`-batchmode -nographics` Linux headless build) or Server-Authoritative Host + Relay/Lobby.

## Current API Patterns

### Server-Authoritative `NetworkVariable` & Validated NGO 2.x `[Rpc]`
```csharp
public sealed class PlayerCombatNet : NetworkBehaviour
{
    public readonly NetworkVariable<int> Health = new(
        100, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private double _lastAttackServerTime;

    public override void OnNetworkSpawn()
    {
        Health.OnValueChanged += OnHealthChanged;
    }

    public override void OnNetworkDespawn()
    {
        Health.OnValueChanged -= OnHealthChanged;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestMeleeRpc(Vector3 aimDir, RpcParams rpcParams = default)
    {
        // Always validate sender identity, finite vectors, cooldowns, and range server-side
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (!float.IsFinite(aimDir.x) || !float.IsFinite(aimDir.y) || !float.IsFinite(aimDir.z)) return;
        if (NetworkManager.ServerTime.Time - _lastAttackServerTime < 0.35) return;

        _lastAttackServerTime = NetworkManager.ServerTime.Time;
        PerformAuthoritativeHitCheck(aimDir.normalized);
    }

    private void OnHealthChanged(int prev, int next) { /* update HUD / VFX */ }
}
```

## Bandwidth, Serialization & Replication Budgets
| Concern | Production Standard | Gotcha |
|---|---|---|
| Custom Structs | Implement `INetworkSerializable` + `IEquatable<T>` using `serializer.SerializeValue(ref field)` | Avoid serializing raw `string` or unbounded arrays in frequent RPCs (DoS / GC vector) |
| Transform Sync | `NetworkTransform` with `HalfFloatPrecision` + position/rotation thresholds (`0.01m`, `0.5 deg`) | Default full-precision transforms waste 2x bandwidth across 30+ actors |
| Tick Rate & Relevancy | Server tick `30–60 Hz` (`NetworkManager.NetworkConfig.TickRate`); implement `NetworkObject.CheckObjectVisibility` for spatial culling | Replicating every world pickup to distant players blows per-client bandwidth caps |
| Fixed Collections | Use `FixedString32Bytes` / `FixedString64Bytes` (`Unity.Collections`) inside `NetworkVariable` / `NetworkList` | `NetworkVariable<string>` does not exist (reference types unsupported) |

## Common Mistakes & Gotchas
- Mutating `NetworkVariable<T>.Value` inside `Awake()`/`Start()` before `OnNetworkSpawn()` completes (throws or fails to replicate to late joiners).
- Subscribing to `NetworkVariable.OnValueChanged` in `OnNetworkSpawn()` without unsubscribing in `OnNetworkDespawn()` (leaks callbacks across reconnects).
- Sending unbounded `RpcDelivery.Reliable` movement/aim updates every frame (triggers TCP-like head-of-line blocking under packet loss — use `RpcDelivery.Unreliable` for continuous streams).
- Trusting `OwnerClientId` or client-supplied damage/position floats without NaN/Infinity/range validation on the server.

**Sources:** https://docs-multiplayer.unity3d.com/netcode/current/about/
