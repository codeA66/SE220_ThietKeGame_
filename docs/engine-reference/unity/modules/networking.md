# Unity 6.3 LTS — Networking Reference (`Netcode for GameObjects` 2.x)

**Last verified:** 2026-12-05

## Authority, NetworkVariables & RPCs
- Keep gameplay state server-authoritative (`NetworkVariableWritePermission.Server`), synchronizing state changes via `NetworkVariable<T>` (`INetworkSerializable` structs) and `[Rpc(SendTo.Server)]` / `[Rpc(SendTo.ClientsAndHost)]` attributes in NGO 2.x.
- Validate all client `[Rpc(SendTo.Server)]` inputs (cooldowns, range, inventory ownership, finite `float` bounds) on the server before mutating `NetworkVariable`s; combine **Multiplayer Services / Relay / Lobby** or dedicated headless Linux Server builds per `network.topology`.

**Sources:** https://docs-multiplayer.unity3d.com/netcode/current/about/
