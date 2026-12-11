using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Zero-GC prewarmed pool coordinator for all 5 Phase 2 Boss sub-entities:
    /// StormShards (4/4), SkyLightningPillars (6/8), EclipseBlades (6/8), Afterimages (6/8),
    /// and SafeRingOverlays (2/2). Enforces hard caps by recycling oldest active entities and
    /// clears every active instance cleanly on AbortAndCleanup().
    /// </summary>
    public sealed class BossSubEntityPools
    {
        public const int StormShardPrewarm = 4;
        public const int StormShardHardCap = 4;

        public const int LightningPillarPrewarm = 6;
        public const int LightningPillarHardCap = 8;

        public const int EclipseBladePrewarm = 6;
        public const int EclipseBladeHardCap = 8;

        public const int AfterimagePrewarm = 6;
        public const int AfterimageHardCap = 8;

        public const int SafeRingPrewarm = 2;
        public const int SafeRingHardCap = 2;

        private sealed class PoolLane<T> where T : MonoBehaviour, IPooledBossSubEntity
        {
            private readonly Stack<T> _available;
            private readonly List<T> _active;
            private readonly List<T> _allCreated;
            private readonly int _prewarmCount;
            private readonly int _hardCap;
            private readonly Func<T> _factory;
            private readonly Action<T, Action<T>> _bindRelease;
            private readonly Action<T> _cachedReleaseDelegate;

            public PoolLane(
                int prewarmCount,
                int hardCap,
                Func<T> factory,
                Action<T, Action<T>> bindRelease)
            {
                _prewarmCount = prewarmCount;
                _hardCap = hardCap;
                _factory = factory;
                _bindRelease = bindRelease;
                _available = new Stack<T>(hardCap);
                _active = new List<T>(hardCap);
                _allCreated = new List<T>(hardCap);
                _cachedReleaseDelegate = OnItemReleased;
            }

            public int ActiveCount => _active.Count;
            public int PooledCount => _available.Count;
            public int TotalCreated => _allCreated.Count;
            public IReadOnlyList<T> ActiveItems => _active;

            public void Prewarm()
            {
                while (_allCreated.Count < _prewarmCount && _allCreated.Count < _hardCap)
                {
                    T item = CreateInstance();
                    _available.Push(item);
                }
            }

            public T Rent()
            {
                T item = null;
                while (_available.Count > 0 && item == null)
                {
                    item = _available.Pop();
                }

                if (item == null)
                {
                    if (_allCreated.Count < _hardCap)
                    {
                        item = CreateInstance();
                    }
                    else if (_active.Count > 0)
                    {
                        T oldest = _active[0];
                        oldest.ReturnToPool();
                        while (_available.Count > 0 && item == null)
                        {
                            item = _available.Pop();
                        }

                        if (item == null)
                        {
                            // Caller rented oldest without calling Activate(); maintain FIFO ordering cleanly.
                            _active.Remove(oldest);
                            item = oldest;
                        }
                    }
                }

                if (item != null && !_active.Contains(item))
                {
                    _active.Add(item);
                }

                return item;
            }

            public void TickAll(float dt)
            {
                for (int i = _active.Count - 1; i >= 0; i--)
                {
                    if (i < _active.Count && _active[i] != null)
                    {
                        _active[i].Tick(dt);
                    }
                }
            }

            public void ReturnAll()
            {
                for (int i = _active.Count - 1; i >= 0; i--)
                {
                    if (i < _active.Count && _active[i] != null)
                    {
                        _active[i].ReturnToPool();
                    }
                }

                _active.Clear();
            }

            public void Dispose()
            {
                ReturnAll();
                for (int i = _allCreated.Count - 1; i >= 0; i--)
                {
                    T item = _allCreated[i];
                    if (item != null)
                    {
                        item.SetPoolReleaseSafe();
                        if (Application.isPlaying)
                        {
                            UnityEngine.Object.Destroy(item.gameObject);
                        }
                        else
                        {
                            UnityEngine.Object.DestroyImmediate(item.gameObject);
                        }
                    }
                }

                _available.Clear();
                _allCreated.Clear();
            }

            private T CreateInstance()
            {
                T item = _factory();
                _bindRelease(item, _cachedReleaseDelegate);
                if (item.gameObject.activeSelf)
                {
                    item.gameObject.SetActive(false);
                }

                _allCreated.Add(item);
                return item;
            }

            private void OnItemReleased(T item)
            {
                if (item == null)
                {
                    return;
                }

                _active.Remove(item);
                if (!_available.Contains(item))
                {
                    _available.Push(item);
                }
            }
        }

        private readonly PoolLane<StormShardEntity> _shardLane;
        private readonly PoolLane<SkyLightningPillarEntity> _pillarLane;
        private readonly PoolLane<EclipseBladeProjectile> _bladeLane;
        private readonly PoolLane<EclipseAfterimageEntity> _afterimageLane;
        private readonly PoolLane<EclipseSafeRingOverlay> _ringLane;

        private Transform _poolRoot;
        private bool _ownsPoolRoot;

        public StormShardEntity StormShardPrefab { get; set; }
        public SkyLightningPillarEntity LightningPillarPrefab { get; set; }
        public EclipseBladeProjectile EclipseBladePrefab { get; set; }
        public EclipseAfterimageEntity AfterimagePrefab { get; set; }
        public EclipseSafeRingOverlay SafeRingPrefab { get; set; }

        public bool IsPrewarmed { get; private set; }
        public IReadOnlyList<StormShardEntity> ActiveStormShards => _shardLane.ActiveItems;
        public IReadOnlyList<SkyLightningPillarEntity> ActiveLightningPillars => _pillarLane.ActiveItems;
        public IReadOnlyList<EclipseBladeProjectile> ActiveEclipseBlades => _bladeLane.ActiveItems;
        public IReadOnlyList<EclipseAfterimageEntity> ActiveAfterimages => _afterimageLane.ActiveItems;
        public IReadOnlyList<EclipseSafeRingOverlay> ActiveSafeRings => _ringLane.ActiveItems;

        public int ActiveStormShardCount => _shardLane.ActiveCount;
        public int ActiveLightningPillarCount => _pillarLane.ActiveCount;
        public int ActiveEclipseBladeCount => _bladeLane.ActiveCount;
        public int ActiveAfterimageCount => _afterimageLane.ActiveCount;
        public int ActiveSafeRingCount => _ringLane.ActiveCount;

        public int PooledStormShardCount => _shardLane.PooledCount;
        public int PooledLightningPillarCount => _pillarLane.PooledCount;
        public int PooledEclipseBladeCount => _bladeLane.PooledCount;
        public int PooledAfterimageCount => _afterimageLane.PooledCount;
        public int PooledSafeRingCount => _ringLane.PooledCount;

        public int TotalStormShardsCreated => _shardLane.TotalCreated;
        public int TotalLightningPillarsCreated => _pillarLane.TotalCreated;
        public int TotalEclipseBladesCreated => _bladeLane.TotalCreated;
        public int TotalAfterimagesCreated => _afterimageLane.TotalCreated;
        public int TotalSafeRingsCreated => _ringLane.TotalCreated;

        public int TotalActiveCount =>
            ActiveStormShardCount +
            ActiveLightningPillarCount +
            ActiveEclipseBladeCount +
            ActiveAfterimageCount +
            ActiveSafeRingCount;

        public BossSubEntityPools()
        {
            _shardLane = new PoolLane<StormShardEntity>(
                StormShardPrewarm,
                StormShardHardCap,
                CreateStormShard,
                (item, release) => item.SetPoolRelease(release));

            _pillarLane = new PoolLane<SkyLightningPillarEntity>(
                LightningPillarPrewarm,
                LightningPillarHardCap,
                CreateLightningPillar,
                (item, release) => item.SetPoolRelease(release));

            _bladeLane = new PoolLane<EclipseBladeProjectile>(
                EclipseBladePrewarm,
                EclipseBladeHardCap,
                CreateEclipseBlade,
                (item, release) => item.SetPoolRelease(release));

            _afterimageLane = new PoolLane<EclipseAfterimageEntity>(
                AfterimagePrewarm,
                AfterimageHardCap,
                CreateAfterimage,
                (item, release) => item.SetPoolRelease(release));

            _ringLane = new PoolLane<EclipseSafeRingOverlay>(
                SafeRingPrewarm,
                SafeRingHardCap,
                CreateSafeRing,
                (item, release) => item.SetPoolRelease(release));
        }

        public void ConfigurePrefabs(
            StormShardEntity stormShardPrefab = null,
            SkyLightningPillarEntity lightningPillarPrefab = null,
            EclipseBladeProjectile eclipseBladePrefab = null,
            EclipseAfterimageEntity afterimagePrefab = null,
            EclipseSafeRingOverlay safeRingPrefab = null)
        {
            if (stormShardPrefab != null) StormShardPrefab = stormShardPrefab;
            if (lightningPillarPrefab != null) LightningPillarPrefab = lightningPillarPrefab;
            if (eclipseBladePrefab != null) EclipseBladePrefab = eclipseBladePrefab;
            if (afterimagePrefab != null) AfterimagePrefab = afterimagePrefab;
            if (safeRingPrefab != null) SafeRingPrefab = safeRingPrefab;
        }

        public void Prewarm(Transform parent = null)
        {
            EnsurePoolRoot(parent);
            _shardLane.Prewarm();
            _pillarLane.Prewarm();
            _bladeLane.Prewarm();
            _afterimageLane.Prewarm();
            _ringLane.Prewarm();
            IsPrewarmed = true;
        }

        public StormShardEntity RentStormShard()
        {
            EnsurePoolRoot(null);
            return _shardLane.Rent();
        }

        public SkyLightningPillarEntity RentLightningPillar()
        {
            EnsurePoolRoot(null);
            return _pillarLane.Rent();
        }

        public EclipseBladeProjectile RentEclipseBlade()
        {
            EnsurePoolRoot(null);
            return _bladeLane.Rent();
        }

        public EclipseAfterimageEntity RentAfterimage()
        {
            EnsurePoolRoot(null);
            return _afterimageLane.Rent();
        }

        public EclipseSafeRingOverlay RentSafeRing()
        {
            EnsurePoolRoot(null);
            return _ringLane.Rent();
        }

        public void TickAll(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            _shardLane.TickAll(dt);
            _pillarLane.TickAll(dt);
            _bladeLane.TickAll(dt);
            _afterimageLane.TickAll(dt);
            _ringLane.TickAll(dt);
        }

        public void ReturnAllToPool()
        {
            _shardLane.ReturnAll();
            _pillarLane.ReturnAll();
            _bladeLane.ReturnAll();
            _afterimageLane.ReturnAll();
            _ringLane.ReturnAll();
        }

        public void Dispose()
        {
            _shardLane.Dispose();
            _pillarLane.Dispose();
            _bladeLane.Dispose();
            _afterimageLane.Dispose();
            _ringLane.Dispose();
            IsPrewarmed = false;

            if (_ownsPoolRoot && _poolRoot != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_poolRoot.gameObject);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_poolRoot.gameObject);
                }
            }

            _poolRoot = null;
            _ownsPoolRoot = false;
        }

        private void EnsurePoolRoot(Transform parent)
        {
            if (_poolRoot != null)
            {
                if (parent != null && _ownsPoolRoot && _poolRoot.parent != parent)
                {
                    _poolRoot.SetParent(parent, false);
                }

                return;
            }

            var rootGo = new GameObject("BossPhase2SubEntityPools");
            if (parent != null)
            {
                rootGo.transform.SetParent(parent, false);
            }

            _poolRoot = rootGo.transform;
            _ownsPoolRoot = true;
        }

        private StormShardEntity CreateStormShard()
        {
            if (StormShardPrefab != null)
            {
                return UnityEngine.Object.Instantiate(StormShardPrefab, _poolRoot);
            }

            var go = new GameObject("Pooled_StormShard");
            go.transform.SetParent(_poolRoot, false);
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<TrailRenderer>();
            go.AddComponent<LineRenderer>();
            var shard = go.AddComponent<StormShardEntity>();
            shard.AutoTickInUnityLifecycle = false;
            return shard;
        }

        private SkyLightningPillarEntity CreateLightningPillar()
        {
            if (LightningPillarPrefab != null)
            {
                return UnityEngine.Object.Instantiate(LightningPillarPrefab, _poolRoot);
            }

            var go = new GameObject("Pooled_SkyLightningPillar");
            go.transform.SetParent(_poolRoot, false);
            go.AddComponent<LineRenderer>();
            var telegraphGo = new GameObject("Telegraph");
            telegraphGo.transform.SetParent(go.transform, false);
            telegraphGo.AddComponent<LineRenderer>();
            var pillar = go.AddComponent<SkyLightningPillarEntity>();
            pillar.AutoTickInUnityLifecycle = false;
            return pillar;
        }

        private EclipseBladeProjectile CreateEclipseBlade()
        {
            if (EclipseBladePrefab != null)
            {
                return UnityEngine.Object.Instantiate(EclipseBladePrefab, _poolRoot);
            }

            var go = new GameObject("Pooled_EclipseBlade");
            go.transform.SetParent(_poolRoot, false);
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<TrailRenderer>();
            var blade = go.AddComponent<EclipseBladeProjectile>();
            blade.AutoTickInUnityLifecycle = false;
            return blade;
        }

        private EclipseAfterimageEntity CreateAfterimage()
        {
            if (AfterimagePrefab != null)
            {
                return UnityEngine.Object.Instantiate(AfterimagePrefab, _poolRoot);
            }

            var go = new GameObject("Pooled_EclipseAfterimage");
            go.transform.SetParent(_poolRoot, false);
            go.AddComponent<SpriteRenderer>();
            var afterimage = go.AddComponent<EclipseAfterimageEntity>();
            afterimage.AutoTickInUnityLifecycle = false;
            return afterimage;
        }

        private EclipseSafeRingOverlay CreateSafeRing()
        {
            if (SafeRingPrefab != null)
            {
                return UnityEngine.Object.Instantiate(SafeRingPrefab, _poolRoot);
            }

            var go = new GameObject("Pooled_EclipseSafeRing");
            go.transform.SetParent(_poolRoot, false);
            go.AddComponent<LineRenderer>();
            var ring = go.AddComponent<EclipseSafeRingOverlay>();
            ring.AutoTickInUnityLifecycle = false;
            return ring;
        }
    }

    internal static class PooledSubEntityReleaseExtensions
    {
        internal static void SetPoolReleaseSafe(this IPooledBossSubEntity entity)
        {
            if (entity is StormShardEntity shard) shard.SetPoolRelease(null);
            else if (entity is SkyLightningPillarEntity pillar) pillar.SetPoolRelease(null);
            else if (entity is EclipseBladeProjectile blade) blade.SetPoolRelease(null);
            else if (entity is EclipseAfterimageEntity afterimage) afterimage.SetPoolRelease(null);
            else if (entity is EclipseSafeRingOverlay ring) ring.SetPoolRelease(null);
        }
    }
}
