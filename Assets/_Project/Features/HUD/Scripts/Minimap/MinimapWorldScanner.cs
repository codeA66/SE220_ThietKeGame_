using System;
using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Player;
using UnityEngine;

namespace DeadCells.HUD
{
    public interface IMinimapMarkerSource
    {
        bool TryGetMarker(out MinimapMarker marker);
    }

    /// <summary>
    /// Samples Physics2D world geometry (Ground, OneWayPlatform, Climbable) into MinimapCellKind values
    /// and gathers live/static level markers.
    /// </summary>
    public sealed class MinimapWorldScanner
    {
        private const float DynamicScanInterval = 0.5f;
        private const float LandmarkMergeDistanceSq = 2.25f;

        private readonly float _cellSize;
        private readonly Vector2 _probeSize;
        private readonly int _oneWayLayer;
        private readonly ContactFilter2D _terrainFilter;
        private readonly ContactFilter2D _climbableFilter;
        private readonly Collider2D[] _hits = new Collider2D[12];
        private readonly List<MinimapMarker> _staticLandmarks = new();
        private readonly List<(MonoBehaviour Owner, IMinimapMarkerSource Source)> _markerSources = new();
        private readonly List<Health> _enemyHealths = new();
        private readonly List<MonoBehaviour> _behaviourScratch = new();
        private readonly Type _healingChestType;
        private readonly PropertyInfo _healingChestIsConsumedProp;

        private PowerScrollPickup[] _scrolls = Array.Empty<PowerScrollPickup>();
        private StarterWeaponPickup[] _weaponPickups = Array.Empty<StarterWeaponPickup>();
        private UnityEngine.Object[] _healingChests = Array.Empty<UnityEngine.Object>();
        private float _nextDynamicScan = -1f;

        public MinimapWorldScanner(float cellSize)
        {
            _cellSize = cellSize;
            _probeSize = Vector2.one * (cellSize * 0.86f);
            _oneWayLayer = LayerMask.NameToLayer("OneWayPlatform");
            _healingChestType = Type.GetType("DeadCells.NhaGiamGiengChuong.HealingChest, NhaGiamGiengChuong", throwOnError: false);
            _healingChestIsConsumedProp = _healingChestType?.GetProperty("IsConsumed", BindingFlags.Public | BindingFlags.Instance);

            int terrainMask = LayerMask.GetMask("Ground", "OneWayPlatform");
            if (terrainMask == 0)
                terrainMask = (1 << 6) | (1 << 9);

            int climbableMask = LayerMask.GetMask("Climbable");
            if (climbableMask == 0)
                climbableMask = 1 << 10;

            _terrainFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = terrainMask,
                useTriggers = false,
            };

            _climbableFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = climbableMask,
                useTriggers = true,
            };
        }

        public MinimapCellKind SampleCell(int cellX, int cellY)
        {
            var center = new Vector2((cellX + 0.5f) * _cellSize, (cellY + 0.5f) * _cellSize);

            int terrainCount = Physics2D.OverlapBox(center, _probeSize, 0f, _terrainFilter, _hits);
            bool hasSolid = false;
            bool hasOneWay = false;
            for (int i = 0; i < terrainCount; i++)
            {
                Collider2D hit = _hits[i];
                if (hit == null)
                    continue;
                if (hit.usedByEffector || (_oneWayLayer >= 0 && hit.gameObject.layer == _oneWayLayer))
                    hasOneWay = true;
                else
                    hasSolid = true;
            }

            if (hasSolid)
                return MinimapCellKind.Solid;

            int climbCount = Physics2D.OverlapBox(center, _probeSize, 0f, _climbableFilter, _hits);
            if (climbCount > 0)
                return MinimapCellKind.Climbable;

            return hasOneWay ? MinimapCellKind.OneWay : MinimapCellKind.Empty;
        }

        /// <summary>
        /// Scans the active scene once for static landmarks (Exit doors, Teleporters, Chests)
        /// without requiring cross-feature assembly references or manual scene wiring.
        /// </summary>
        public void ScanStaticLandmarks()
        {
            _staticLandmarks.Clear();
            _markerSources.Clear();

            Transform[] allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || !t.gameObject.activeInHierarchy)
                    continue;

                _behaviourScratch.Clear();
                t.GetComponents(_behaviourScratch);
                foreach (var behaviour in _behaviourScratch)
                    if (behaviour is IMinimapMarkerSource source)
                        _markerSources.Add((behaviour, source));

                if (TryClassifyLandmark(t.gameObject, _behaviourScratch, out MinimapMarkerKind kind))
                    AddUniqueLandmark(t.position, kind);
            }
        }

        public void CollectMarkers(PlayerController player, List<MinimapMarker> output, float now)
        {
            output.Clear();

            if (now >= _nextDynamicScan)
            {
                _nextDynamicScan = now + DynamicScanInterval;
                RefreshEnemyHealthCache();
                _scrolls = UnityEngine.Object.FindObjectsByType<PowerScrollPickup>();
                _weaponPickups = UnityEngine.Object.FindObjectsByType<StarterWeaponPickup>();
                _healingChests = _healingChestType != null
                    ? UnityEngine.Object.FindObjectsByType(_healingChestType, FindObjectsInactive.Exclude)
                    : Array.Empty<UnityEngine.Object>();
            }

            for (int i = 0; i < _staticLandmarks.Count; i++)
                output.Add(_staticLandmarks[i]);

            foreach (var (owner, source) in _markerSources)
                if (owner != null && owner.isActiveAndEnabled && source.TryGetMarker(out var marker))
                    output.Add(marker);

            for (int i = 0; i < _healingChests.Length; i++)
            {
                MonoBehaviour chest = _healingChests[i] as MonoBehaviour;
                if (chest == null || !chest.gameObject.activeInHierarchy)
                    continue;
                if (_healingChestIsConsumedProp != null && (bool)_healingChestIsConsumedProp.GetValue(chest))
                    continue;
                output.Add(new MinimapMarker(chest.transform.position, MinimapMarkerKind.Chest));
            }

            for (int i = 0; i < _scrolls.Length; i++)
            {
                PowerScrollPickup scroll = _scrolls[i];
                if (scroll == null || !scroll.IsAvailable || !scroll.gameObject.activeInHierarchy)
                    continue;
                output.Add(new MinimapMarker(scroll.IconPosition, MinimapMarkerKind.Scroll));
            }

            foreach (var weapon in _weaponPickups)
            {
                if (weapon == null || !weapon.IsVariant || !weapon.IsAvailable)
                    continue;
                Vector2 position = (Vector2)weapon.transform.position + Vector2.up * 0.6f;
                output.Add(new MinimapMarker(position, MinimapMarkerKind.Weapon));
            }

            Health playerHealth = player != null ? player.Health : null;
            for (int i = 0; i < _enemyHealths.Count; i++)
            {
                Health health = _enemyHealths[i];
                if (health == null || !health.IsAlive || health == playerHealth || !health.gameObject.activeInHierarchy)
                    continue;
                output.Add(new MinimapMarker((Vector2)health.transform.position + Vector2.up * 0.6f, MinimapMarkerKind.Enemy));
            }

            if (player != null)
                output.Add(new MinimapMarker((Vector2)player.transform.position + Vector2.up * 0.75f, MinimapMarkerKind.Player));
        }

        private void RefreshEnemyHealthCache()
        {
            _enemyHealths.Clear();
            Health[] allHealths = UnityEngine.Object.FindObjectsByType<Health>();
            for (int i = 0; i < allHealths.Length; i++)
            {
                Health health = allHealths[i];
                if (health != null && HasComponentType(health.gameObject, "EnemyController"))
                    _enemyHealths.Add(health);
            }
        }

        private bool HasComponentType(GameObject go, string typeName)
        {
            _behaviourScratch.Clear();
            go.GetComponents(_behaviourScratch);
            for (int i = 0; i < _behaviourScratch.Count; i++)
            {
                MonoBehaviour behaviour = _behaviourScratch[i];
                if (behaviour != null && behaviour.GetType().Name == typeName)
                    return true;
            }
            return false;
        }

        private static bool TryClassifyLandmark(GameObject go, IReadOnlyList<MonoBehaviour> behaviours, out MinimapMarkerKind kind)
        {
            // Check component type names first for future/extended levels (e.g. NhaGiamGiengChuong).
            for (int i = 0; i < behaviours.Count; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null)
                    continue;
                string typeName = behaviour.GetType().Name;
                if (typeName == "ExitTrigger"
                    || typeName == "SecondaryBiomeExitTrigger"
                    || typeName == "LevelExitTrigger")
                {
                    kind = MinimapMarkerKind.Exit;
                    return true;
                }
                if (typeName == "TeleportGate")
                {
                    kind = MinimapMarkerKind.Teleport;
                    return true;
                }
            }

            string name = go.name;
            if (name.IndexOf("Exit Door", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                kind = MinimapMarkerKind.Exit;
                return true;
            }

            kind = default;
            return false;
        }

        private void AddUniqueLandmark(Vector2 position, MinimapMarkerKind kind)
        {
            for (int i = 0; i < _staticLandmarks.Count; i++)
            {
                if (_staticLandmarks[i].Kind == kind
                    && (_staticLandmarks[i].WorldPosition - position).sqrMagnitude <= LandmarkMergeDistanceSq)
                    return;
            }
            _staticLandmarks.Add(new MinimapMarker(position, kind));
        }
    }
}
