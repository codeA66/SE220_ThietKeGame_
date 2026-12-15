using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Authoritative world-space markers and spatial bounds for the 3-room DeathArena layout.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathArenaBounds : MonoBehaviour
    {
        public const float RightChainOffsetX = 11.25f;
        public const float LeftChainOffsetX = -12.0f;
        // Death.hx:3071 Y-down -> Unity Y-up fix: low ultimate chains anchor above the floor (cy = 16 vs floor cy = 17, +1+ tile above floor).
        public const float LowChainOffsetY = 1.25f;
        public const float HighChainOffsetY = 13.5f;

        [Header("Arena Boundaries")]
        [SerializeField] private Transform _arenaLeftMarker;
        [SerializeField] private Transform _arenaRightMarker;
        [SerializeField] private Transform _floorMarker;
        [SerializeField] private Transform _ceilingMarker;
        [SerializeField] private float _fallbackArenaLeftX = -12.75f;
        [SerializeField] private float _fallbackArenaRightX = 12.75f;
        [SerializeField] private float _fallbackFloorY;
        [SerializeField] private float _fallbackCeilingY = 15f;

        [Header("Encounter Markers")]
        [SerializeField] private Transform _bossSpot;
        [SerializeField] private Transform _entranceSpawn;
        [SerializeField] private Transform _entranceDropTop;
        [SerializeField] private Transform[] _deathDestinations = Array.Empty<Transform>();
        [SerializeField] private Collider2D _roomDeathTrigger;
        [SerializeField] private Collider2D _phase2AmbushTrigger;

        public float ArenaLeftX => _arenaLeftMarker != null ? _arenaLeftMarker.position.x : _fallbackArenaLeftX;
        public float ArenaRightX => _arenaRightMarker != null ? _arenaRightMarker.position.x : _fallbackArenaRightX;
        public float FloorY => _floorMarker != null ? _floorMarker.position.y : _fallbackFloorY;
        public float CeilingY => _ceilingMarker != null ? _ceilingMarker.position.y : _fallbackCeilingY;
        public float ArenaWidth => Mathf.Max(0f, ArenaRightX - ArenaLeftX);
        public float ArenaHeight => Mathf.Max(0f, CeilingY - FloorY);
        public float ArenaCenterX => (ArenaLeftX + ArenaRightX) * 0.5f;

        public Transform BossSpot => _bossSpot;
        public Transform EntranceSpawn => _entranceSpawn;
        public Transform EntranceDropTop => _entranceDropTop;
        public IReadOnlyList<Transform> DeathDestinations => _deathDestinations ?? Array.Empty<Transform>();
        public Collider2D RoomDeathTrigger => _roomDeathTrigger;
        public Collider2D Phase2AmbushTrigger => _phase2AmbushTrigger;

        public Vector2 BossSpotPosition =>
            _bossSpot != null
                ? (Vector2)_bossSpot.position
                : new Vector2(ArenaCenterX, FloorY + 3.5f);

        public Vector2 EntranceSpawnPosition =>
            _entranceSpawn != null
                ? (Vector2)_entranceSpawn.position
                : new Vector2(ArenaLeftX - 4f, FloorY);

        public Vector2 EntranceDropTopPosition =>
            _entranceDropTop != null
                ? (Vector2)_entranceDropTop.position
                : new Vector2(EntranceSpawnPosition.x, CeilingY - 1f);

        public void Configure(
            Transform arenaLeftMarker,
            Transform arenaRightMarker,
            Transform floorMarker,
            Transform ceilingMarker,
            Transform bossSpot,
            Transform entranceSpawn,
            Transform entranceDropTop,
            Transform[] deathDestinations,
            Collider2D roomDeathTrigger,
            Collider2D phase2AmbushTrigger = null)
        {
            _arenaLeftMarker = arenaLeftMarker;
            _arenaRightMarker = arenaRightMarker;
            _floorMarker = floorMarker;
            _ceilingMarker = ceilingMarker;
            _bossSpot = bossSpot;
            _entranceSpawn = entranceSpawn;
            _entranceDropTop = entranceDropTop;
            _deathDestinations = deathDestinations ?? Array.Empty<Transform>();
            _roomDeathTrigger = roomDeathTrigger;
            _phase2AmbushTrigger = phase2AmbushTrigger;
        }

        public void ConfigureFallbackBounds(float arenaLeftX, float arenaRightX, float floorY, float ceilingY)
        {
            _fallbackArenaLeftX = Mathf.Min(arenaLeftX, arenaRightX);
            _fallbackArenaRightX = Mathf.Max(arenaLeftX, arenaRightX);
            _fallbackFloorY = Mathf.Min(floorY, ceilingY);
            _fallbackCeilingY = Mathf.Max(floorY, ceilingY);
        }

        public float ClampX(float x, float margin = 0f)
        {
            float clampedMargin = Mathf.Max(0f, margin);
            float minX = ArenaLeftX + clampedMargin;
            float maxX = ArenaRightX - clampedMargin;
            if (minX > maxX)
            {
                return ArenaCenterX;
            }

            return Mathf.Clamp(x, minX, maxX);
        }

        public float ClampY(float y, float minOffsetFromFloor, float maxOffsetFromFloor)
        {
            float minY = FloorY + Mathf.Min(minOffsetFromFloor, maxOffsetFromFloor);
            float maxY = Mathf.Min(CeilingY, FloorY + Mathf.Max(minOffsetFromFloor, maxOffsetFromFloor));
            if (minY > maxY)
            {
                return minY;
            }

            return Mathf.Clamp(y, minY, maxY);
        }

        public bool IsInsideHorizontalBounds(float x, float margin = 0f)
        {
            float clampedMargin = Mathf.Max(0f, margin);
            return x >= ArenaLeftX + clampedMargin && x <= ArenaRightX - clampedMargin;
        }

        /// <summary>
        /// Returns the 4 outer anchor points used by SoulUltimate to summon DeathChain entities.
        /// </summary>
        public Vector2 GetUltimateChainOrigin(int index)
        {
            switch (index)
            {
                case 0:
                    return new Vector2(ArenaRightX + RightChainOffsetX, FloorY + LowChainOffsetY);
                case 1:
                    return new Vector2(ArenaLeftX + LeftChainOffsetX, FloorY + LowChainOffsetY);
                case 2:
                    return new Vector2(ArenaRightX + RightChainOffsetX, FloorY + HighChainOffsetY);
                default:
                    return new Vector2(ArenaLeftX + LeftChainOffsetX, FloorY + HighChainOffsetY);
            }
        }
    }
}
