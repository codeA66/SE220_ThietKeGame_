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
    /// and gathers live/static level markers without per-frame reflection or frequent full-scene scans.
    /// </summary>
    public sealed class MinimapWorldScanner
    {
        private const float EnemyRescanInterval = 1.5f;
        private const float LandmarkMergeDistanceSq = 2.25f;
        private const int DefaultEstimatedOpenCells = 1200;
        private const int MinEstimatedOpenCells = 400;
        private const int MaxEstimatedOpenCells = 14000;

        private readonly float _cellSize;
        private readonly Vector2 _probeSize;
        private readonly int _oneWayLayer;
        private readonly int _terrainLayerMask;
        private readonly ContactFilter2D _terrainFilter;
        private readonly ContactFilter2D _climbableFilter;
        private readonly Collider2D[] _hits = new Collider2D[12];
        private readonly List<MinimapMarker> _staticLandmarks = new();
        private readonly List<(MonoBehaviour Owner, IMinimapMarkerSource Source)> _markerSources = new();
        private readonly List<Health> _enemyHealths = new();
        private readonly List<MonoBehaviour> _behaviourScratch = new();
        private readonly Type _healingChestType;
        private readonly Func<object, bool> _isHealingChestConsumed;

        private PowerScrollPickup[] _scrolls = Array.Empty<PowerScrollPickup>();
        private StarterWeaponPickup[] _weaponPickups = Array.Empty<StarterWeaponPickup>();
        private MonoBehaviour[] _healingChests = Array.Empty<MonoBehaviour>();
        private bool _staticCachesPopulated;
        private float _nextEnemyScan = -1f;

        public int EstimatedTotalOpenCells { get; private set; } = DefaultEstimatedOpenCells;

        public MinimapWorldScanner(float cellSize)
        {
            _cellSize = cellSize;
            _probeSize = Vector2.one * (cellSize * 0.86f);
            _oneWayLayer = LayerMask.NameToLayer("OneWayPlatform");
            _healingChestType = Type.GetType("DeadCells.NhaGiamGiengChuong.HealingChest, NhaGiamGiengChuong", throwOnError: false);
            _isHealingChestConsumed = CreateCompiledBoolGetter(_healingChestType, "IsConsumed");

            int terrainMask = LayerMask.GetMask("Ground", "OneWayPlatform");
            if (terrainMask == 0)
                terrainMask = (1 << 6) | (1 << 9);
            _terrainLayerMask = terrainMask;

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
        /// Collects static landmarks, caches pickups/chests/enemies once, and estimates total explorable area.
        /// </summary>
        public void ScanStaticLandmarks()
        {
            _staticLandmarks.Clear();
            _markerSources.Clear();

            Transform[] allTransforms = UnityEngine.Object.FindObjectsByType<Transform>();
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || !t.gameObject.activeInHierarchy)
                    continue;

                _behaviourScratch.Clear();
                t.GetComponents(_behaviourScratch);
                for (int j = 0; j < _behaviourScratch.Count; j++)
                {
                    MonoBehaviour behaviour = _behaviourScratch[j];
                    if (behaviour is IMinimapMarkerSource source)
                        _markerSources.Add((behaviour, source));
                }

                if (TryClassifyLandmark(t.gameObject, _behaviourScratch, out MinimapMarkerKind kind))
                    AddUniqueLandmark(t.position, kind);
            }

            CacheStaticPickupsAndChests();
            RefreshEnemyHealthCache();
            EstimateExplorableCells();
        }

        public void CollectMarkers(PlayerController player, List<MinimapMarker> output, float now)
        {
            output.Clear();

            if (!_staticCachesPopulated)
                CacheStaticPickupsAndChests();

            if (now >= _nextEnemyScan)
            {
                _nextEnemyScan = now + EnemyRescanInterval;
                RefreshEnemyHealthCache();
            }

            for (int i = 0; i < _staticLandmarks.Count; i++)
                output.Add(_staticLandmarks[i]);

            for (int i = 0; i < _markerSources.Count; i++)
            {
                var (owner, source) = _markerSources[i];
                if (owner != null && owner.isActiveAndEnabled && source.TryGetMarker(out var marker))
                    output.Add(marker);
            }

            for (int i = 0; i < _healingChests.Length; i++)
            {
                MonoBehaviour chest = _healingChests[i];
                if (chest == null || !chest.gameObject.activeInHierarchy)
                    continue;
                if (_isHealingChestConsumed != null && _isHealingChestConsumed(chest))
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

            for (int i = 0; i < _weaponPickups.Length; i++)
            {
                StarterWeaponPickup weapon = _weaponPickups[i];
                if (weapon == null || !weapon.IsVariant || !weapon.IsAvailable)
                    continue;
                Vector2 position = (Vector2)weapon.transform.position + Vector2.up * 0.6f;
                output.Add(new MinimapMarker(position, MinimapMarkerKind.Weapon));
            }

            Health playerHealth = player != null ? player.Health : null;
            for (int i = _enemyHealths.Count - 1; i >= 0; i--)
            {
                Health health = _enemyHealths[i];
                if (health == null || !health.IsAlive)
                {
                    int last = _enemyHealths.Count - 1;
                    _enemyHealths[i] = _enemyHealths[last];
                    _enemyHealths.RemoveAt(last);
                    continue;
                }

                if (health == playerHealth || !health.gameObject.activeInHierarchy)
                    continue;

                output.Add(new MinimapMarker((Vector2)health.transform.position + Vector2.up * 0.6f, MinimapMarkerKind.Enemy));
            }

            if (player != null)
                output.Add(new MinimapMarker((Vector2)player.transform.position + Vector2.up * 0.75f, MinimapMarkerKind.Player));
        }

        private void CacheStaticPickupsAndChests()
        {
            _staticCachesPopulated = true;
            _scrolls = UnityEngine.Object.FindObjectsByType<PowerScrollPickup>(FindObjectsInactive.Include);
            _weaponPickups = UnityEngine.Object.FindObjectsByType<StarterWeaponPickup>(FindObjectsInactive.Include);

            if (_healingChestType != null)
            {
                UnityEngine.Object[] found = UnityEngine.Object.FindObjectsByType(_healingChestType, FindObjectsInactive.Include);
                var list = new List<MonoBehaviour>(found.Length);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] is MonoBehaviour mb)
                        list.Add(mb);
                }
                _healingChests = list.ToArray();
            }
            else
            {
                _healingChests = Array.Empty<MonoBehaviour>();
            }
        }

        private void RefreshEnemyHealthCache()
        {
            _enemyHealths.Clear();
            Health[] allHealths = UnityEngine.Object.FindObjectsByType<Health>();
            for (int i = 0; i < allHealths.Length; i++)
            {
                Health health = allHealths[i];
                if (health != null && health.IsAlive && HasComponentType(health.gameObject, "EnemyController"))
                    _enemyHealths.Add(health);
            }
        }

        private void EstimateExplorableCells()
        {
            Collider2D[] colliders = UnityEngine.Object.FindObjectsByType<Collider2D>();
            bool hasBounds = false;
            Bounds totalBounds = default;

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D col = colliders[i];
                if (col == null || !col.enabled || col.isTrigger)
                    continue;
                if (((1 << col.gameObject.layer) & _terrainLayerMask) == 0)
                    continue;

                if (!hasBounds)
                {
                    totalBounds = col.bounds;
                    hasBounds = true;
                }
                else
                {
                    totalBounds.Encapsulate(col.bounds);
                }
            }

            if (!hasBounds || totalBounds.size.x < 4f || totalBounds.size.y < 4f)
            {
                EstimatedTotalOpenCells = DefaultEstimatedOpenCells;
                return;
            }

            float areaCells = (totalBounds.size.x / _cellSize) * (totalBounds.size.y / _cellSize);
            // ~28% of a multi-room dungeon bounding rectangle is navigable open air.
            EstimatedTotalOpenCells = Mathf.Clamp(Mathf.RoundToInt(areaCells * 0.28f), MinEstimatedOpenCells, MaxEstimatedOpenCells);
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
            for (int i = 0; i < behaviours.Count; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour == null)
                    continue;
                if (behaviour.GetType().Name == "LevelExitTrigger")
                {
                    kind = MinimapMarkerKind.Exit;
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

        private static Func<object, bool> CreateCompiledBoolGetter(Type targetType, string propertyName)
        {
            if (targetType == null)
                return null;

            PropertyInfo prop = targetType.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getter = prop?.GetGetMethod(false);
            if (getter == null || getter.ReturnType != typeof(bool))
                return null;

            try
            {
                MethodInfo builder = typeof(MinimapWorldScanner)
                    .GetMethod(nameof(CreateTypedBoolGetter), BindingFlags.Static | BindingFlags.NonPublic)
                    ?.MakeGenericMethod(targetType);
                if (builder != null)
                    return (Func<object, bool>)builder.Invoke(null, new object[] { getter });
            }
            catch (Exception)
            {
                // Fallback safely if AOT/IL2CPP disallows dynamic generic instantiation.
            }

            return instance => instance != null && (bool)getter.Invoke(instance, null);
        }

        private static Func<object, bool> CreateTypedBoolGetter<TTarget>(MethodInfo getter) where TTarget : class
        {
            var typedDelegate = (Func<TTarget, bool>)Delegate.CreateDelegate(typeof(Func<TTarget, bool>), getter);
            return instance => instance is TTarget typed && typedDelegate(typed);
        }
    }
}
