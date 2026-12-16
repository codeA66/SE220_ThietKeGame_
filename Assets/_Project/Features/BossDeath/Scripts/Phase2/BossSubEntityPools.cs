using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Zero-GC prewarmed pool coordinator for all 5 Phase 2 Boss sub-entities:
    /// StormShards (4/4), SkyLightningPillars (6/8), EclipseBlades (6/8), Afterimages (6/8),
    /// and SafeRingOverlays (2/2). Lives at scene root when Prewarm(null) is called, enforces
    /// hard caps by recycling oldest active entities, drives 5-layer pixel VFX assets, and
    /// clears every active instance cleanly on ReturnAllToPool().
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

        private const float EntityHitStopCooldownSeconds = 0.25f;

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
            public IReadOnlyList<T> AllCreatedItems => _allCreated;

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
        private readonly Action<float> _cachedTriggerHitStop;

        private Transform _poolRoot;
        private bool _ownsPoolRoot;
        private BossDeathPhase2Data _data;
        private VfxSpawner _vfxSpawner;
        private HitStop _hitStop;
        private DeathPhase2Controller _ownerController;
        private DeathPhase2Stage _currentStage = DeathPhase2Stage.Stage2A;
        private float _lastEntityHitStopTime = -1f;

        private Material _sharedAdditiveMaterial;
        private Material _darkBackingMaterial;
        private Material _dashedRailMaterial;
        private Material _lightningArcMaterial;
        private Material _fxAlphaMaterial;
        private int _vfxSortingLayerId;
        private bool _vfxSortingResolved;

        public StormShardEntity StormShardPrefab { get; set; }
        public SkyLightningPillarEntity LightningPillarPrefab { get; set; }
        public EclipseBladeProjectile EclipseBladePrefab { get; set; }
        public EclipseAfterimageEntity AfterimagePrefab { get; set; }
        public EclipseSafeRingOverlay SafeRingPrefab { get; set; }

        public Transform PoolRoot => _poolRoot;
        public BossDeathPhase2Data Data => _data;
        public VfxSpawner VfxSpawner => _vfxSpawner;
        public HitStop HitStop => _hitStop;
        public DeathPhase2Stage CurrentStage => _currentStage;

        internal event Action RecallingAll;
        internal CrossReturnWire ReturnCue { get; private set; }
        internal CombatBurstVfxPool BurstVfx { get; private set; }
        internal EclipseFloorSweepVfx FloorSweepVfx { get; private set; }
        internal DiveSightlineVfx DiveVfx { get; private set; }
        internal LanceSightlineVfx LanceVfx { get; private set; }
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
            _cachedTriggerHitStop = TriggerEntityPlayerHitStop;

            _shardLane = new PoolLane<StormShardEntity>(
                StormShardPrewarm,
                StormShardHardCap,
                CreateStormShard,
                BindStormShard);

            _pillarLane = new PoolLane<SkyLightningPillarEntity>(
                LightningPillarPrewarm,
                LightningPillarHardCap,
                CreateLightningPillar,
                BindLightningPillar);

            _bladeLane = new PoolLane<EclipseBladeProjectile>(
                EclipseBladePrewarm,
                EclipseBladeHardCap,
                CreateEclipseBlade,
                BindEclipseBlade);

            _afterimageLane = new PoolLane<EclipseAfterimageEntity>(
                AfterimagePrewarm,
                AfterimageHardCap,
                CreateAfterimage,
                (item, release) => item.SetPoolRelease(release));

            _ringLane = new PoolLane<EclipseSafeRingOverlay>(
                SafeRingPrewarm,
                SafeRingHardCap,
                CreateSafeRing,
                BindSafeRing);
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

        public void ConfigureRuntimeServices(
            BossDeathPhase2Data data,
            VfxSpawner vfxSpawner = null,
            HitStop hitStop = null)
        {
            if (data != null) _data = data;
            if (vfxSpawner != null) _vfxSpawner = vfxSpawner;
            if (hitStop != null) _hitStop = hitStop;

            Phase2VfxProceduralSprites.ConfigureFromData(_data);
            ResolveSharedVfxStyle();
            RefreshPresentationAndEntities();
        }

        public void ApplyStageVisuals(DeathPhase2Stage stage)
        {
            _currentStage = stage;
            float row = ResolveShardPaletteRow(stage);
            IReadOnlyList<StormShardEntity> activeShards = _shardLane.ActiveItems;
            for (int i = 0; i < activeShards.Count; i++)
            {
                StormShardEntity shard = activeShards[i];
                if (shard != null)
                {
                    shard.SetPaletteRow(row);
                }
            }
        }

        public void Prewarm(Transform parent = null)
        {
            Prewarm(parent, default);
        }

        public void Prewarm(Transform parent, Scene ownerScene)
        {
            EnsurePoolRoot(parent, ownerScene, applyParentChange: true);
            ResolveRuntimeServicesOnce();
            Phase2VfxProceduralSprites.ConfigureFromData(_data);
            Phase2VfxProceduralSprites.WarmAll();
            ResolveSharedVfxStyle();
            EnsurePresentationHelpers();
            _shardLane.Prewarm();
            _pillarLane.Prewarm();
            _bladeLane.Prewarm();
            _afterimageLane.Prewarm();
            _ringLane.Prewarm();
            RefreshPresentationAndEntities();
            IsPrewarmed = true;
        }

        public StormShardEntity RentStormShard()
        {
            EnsurePoolRoot(null, default);
            StormShardEntity shard = _shardLane.Rent();
            if (shard != null)
            {
                shard.SetPaletteRow(ResolveShardPaletteRow(_currentStage));
            }

            return shard;
        }

        public SkyLightningPillarEntity RentLightningPillar()
        {
            EnsurePoolRoot(null, default);
            return _pillarLane.Rent();
        }

        public EclipseBladeProjectile RentEclipseBlade()
        {
            EnsurePoolRoot(null, default);
            return _bladeLane.Rent();
        }

        public EclipseAfterimageEntity RentAfterimage()
        {
            EnsurePoolRoot(null, default);
            return _afterimageLane.Rent();
        }

        public EclipseSafeRingOverlay RentSafeRing()
        {
            EnsurePoolRoot(null, default);
            return _ringLane.Rent();
        }

        public void TickAll(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            if (_ownerController != null &&
                _ownerController.Context != null &&
                _ownerController.Context.CurrentStage != _currentStage)
            {
                ApplyStageVisuals(_ownerController.Context.CurrentStage);
            }

            _shardLane.TickAll(dt);
            _pillarLane.TickAll(dt);
            _bladeLane.TickAll(dt);
            _afterimageLane.TickAll(dt);
            _ringLane.TickAll(dt);
            BurstVfx?.Tick(dt);
            FloorSweepVfx?.Tick(dt);
        }

        public void ReturnAllToPool()
        {
            RecallingAll?.Invoke();
            BurstVfx?.HideAll();
            FloorSweepVfx?.Hide();
            DiveVfx?.Hide();
            LanceVfx?.Hide();
            _shardLane.ReturnAll();
            _pillarLane.ReturnAll();
            _bladeLane.ReturnAll();
            _afterimageLane.ReturnAll();
            _ringLane.ReturnAll();
        }

        public void Dispose()
        {
            RecallingAll?.Invoke();
            RecallingAll = null;
            ReturnCue = null;
            BurstVfx?.HideAll();
            BurstVfx = null;
            FloorSweepVfx?.Hide();
            FloorSweepVfx = null;
            DiveVfx?.Hide();
            DiveVfx = null;
            LanceVfx?.Hide();
            LanceVfx = null;
            _sharedAdditiveMaterial = null;
            _darkBackingMaterial = null;
            _dashedRailMaterial = null;
            _lightningArcMaterial = null;
            _fxAlphaMaterial = null;
            _vfxSortingResolved = false;
            _ownerController = null;
            _data = null;
            _vfxSpawner = null;
            _hitStop = null;
            _currentStage = DeathPhase2Stage.Stage2A;
            _lastEntityHitStopTime = -1f;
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

        internal void TriggerEntityPlayerHitStop(float durationSeconds)
        {
            if (durationSeconds <= 0f || _hitStop == null || BossUnscaledWait.IsMenuPaused(_hitStop))
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastEntityHitStopTime < EntityHitStopCooldownSeconds)
            {
                return;
            }

            _lastEntityHitStopTime = now;
            _hitStop.Trigger(durationSeconds);
        }

        private static float ResolveShardPaletteRow(DeathPhase2Stage stage) =>
            stage == DeathPhase2Stage.Stage2B
                ? StormShardEntity.Stage2BPaletteRow
                : StormShardEntity.Stage2APaletteRow;

        private void EnsurePoolRoot(Transform parent, Scene ownerScene, bool applyParentChange = false)
        {
            if (_poolRoot != null)
            {
                if (applyParentChange && _ownsPoolRoot)
                {
                    if (parent != null)
                    {
                        if (_poolRoot.parent != parent)
                        {
                            _poolRoot.SetParent(parent, false);
                        }
                    }
                    else
                    {
                        if (_poolRoot.parent != null)
                        {
                            _poolRoot.SetParent(null, false);
                        }

                        MoveRootToTargetScene(_poolRoot.gameObject, ownerScene);
                    }
                }

                return;
            }

            var rootGo = new GameObject("BossPhase2SubEntityPools");
            if (parent != null)
            {
                rootGo.transform.SetParent(parent, false);
            }
            else
            {
                rootGo.transform.SetParent(null, false);
                MoveRootToTargetScene(rootGo, ownerScene);
            }

            _poolRoot = rootGo.transform;
            _ownsPoolRoot = true;
        }

        private static void MoveRootToTargetScene(GameObject rootGo, Scene ownerScene)
        {
            if (rootGo == null || rootGo.transform.parent != null)
            {
                return;
            }

            Scene targetScene = ownerScene.IsValid() && ownerScene.isLoaded
                ? ownerScene
                : SceneManager.GetActiveScene();
            if (targetScene.IsValid() && targetScene.isLoaded && rootGo.scene != targetScene)
            {
                SceneManager.MoveGameObjectToScene(rootGo, targetScene);
            }
        }

        private void ResolveRuntimeServicesOnce()
        {
            if (_ownerController == null && (_data == null || _vfxSpawner == null || _hitStop == null))
            {
                DeathPhase2Controller[] controllers = UnityEngine.Object.FindObjectsByType<DeathPhase2Controller>(
                    FindObjectsInactive.Include);
                for (int i = 0; i < controllers.Length; i++)
                {
                    DeathPhase2Controller candidate = controllers[i];
                    if (candidate != null && candidate.Context != null && ReferenceEquals(candidate.Context.Pools, this))
                    {
                        _ownerController = candidate;
                        break;
                    }
                }
            }

            if (_ownerController != null && _ownerController.Context != null)
            {
                _data ??= _ownerController.Context.Data;
                _vfxSpawner ??= _ownerController.Context.Vfx;
                _hitStop ??= _ownerController.Context.HitStop;
                _currentStage = _ownerController.Context.CurrentStage;
            }

            if (_hitStop == null)
            {
                _hitStop = UnityEngine.Object.FindAnyObjectByType<HitStop>();
            }
        }

        private void RefreshPresentationAndEntities()
        {
            Sprite chevron = Phase2VfxProceduralSprites.TelegraphChevron;
            Sprite starburst = Phase2VfxProceduralSprites.TelegraphStarburst;
            Sprite hatchedDisc = Phase2VfxProceduralSprites.TelegraphHatchedDisc;
            Sprite safeRing = Phase2VfxProceduralSprites.TelegraphSafeRing;

            BurstVfx?.ApplyServices(
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                starburst,
                safeRing,
                _data,
                _vfxSpawner);

            FloorSweepVfx?.ApplyMaterials(
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _lightningArcMaterial,
                starburst);

            DiveVfx?.ApplyAssets(
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                chevron,
                starburst);

            LanceVfx?.ApplyAssets(
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                chevron,
                starburst);

            ReturnCue?.ApplyMaterials(_darkBackingMaterial, _lightningArcMaterial);

            float shardRow = ResolveShardPaletteRow(_currentStage);
            IReadOnlyList<StormShardEntity> allShards = _shardLane.AllCreatedItems;
            for (int i = 0; i < allShards.Count; i++)
            {
                StormShardEntity shard = allShards[i];
                if (shard != null)
                {
                    shard.ConfigureAudio(_data);
                    shard.SetPaletteRow(shardRow);
                }
            }

            IReadOnlyList<SkyLightningPillarEntity> allPillars = _pillarLane.AllCreatedItems;
            for (int i = 0; i < allPillars.Count; i++)
            {
                SkyLightningPillarEntity pillar = allPillars[i];
                if (pillar != null)
                {
                    pillar.ConfigureVfxServices(
                        _cachedTriggerHitStop,
                        _data,
                        _vfxSpawner,
                        _hitStop,
                        _lightningArcMaterial,
                        _darkBackingMaterial,
                        _dashedRailMaterial,
                        _fxAlphaMaterial,
                        _sharedAdditiveMaterial,
                        chevron,
                        starburst);
                }
            }

            IReadOnlyList<EclipseBladeProjectile> allBlades = _bladeLane.AllCreatedItems;
            for (int i = 0; i < allBlades.Count; i++)
            {
                EclipseBladeProjectile blade = allBlades[i];
                if (blade != null)
                {
                    blade.ConfigureVfxServices(
                        _data,
                        _hitStop,
                        _cachedTriggerHitStop,
                        _fxAlphaMaterial,
                        _darkBackingMaterial,
                        _lightningArcMaterial);
                }
            }

            IReadOnlyList<EclipseSafeRingOverlay> allRings = _ringLane.AllCreatedItems;
            for (int i = 0; i < allRings.Count; i++)
            {
                EclipseSafeRingOverlay ring = allRings[i];
                if (ring != null)
                {
                    ring.ConfigureVfxAssets(
                        hatchedDisc,
                        safeRing,
                        starburst,
                        _lightningArcMaterial,
                        _fxAlphaMaterial,
                        _dashedRailMaterial,
                        _sharedAdditiveMaterial);
                }
            }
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

        private void BindStormShard(StormShardEntity shard, Action<StormShardEntity> release)
        {
            shard.SetPoolRelease(release);
            shard.ConfigureAudio(_data);
            shard.SetPaletteRow(ResolveShardPaletteRow(_currentStage));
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

        private void BindLightningPillar(SkyLightningPillarEntity pillar, Action<SkyLightningPillarEntity> release)
        {
            pillar.SetPoolRelease(release);
            ResolveSharedVfxStyle();
            pillar.ConfigureVfxServices(
                _cachedTriggerHitStop,
                _data,
                _vfxSpawner,
                _hitStop,
                _lightningArcMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _fxAlphaMaterial,
                _sharedAdditiveMaterial,
                Phase2VfxProceduralSprites.TelegraphChevron,
                Phase2VfxProceduralSprites.TelegraphStarburst);
        }

        private void BindEclipseBlade(EclipseBladeProjectile blade, Action<EclipseBladeProjectile> release)
        {
            blade.SetPoolRelease(release);
            blade.SetPoolsPresentation(this);
            ResolveSharedVfxStyle();
            var style = blade.GetComponent<SpriteRenderer>();
            if (style != null)
            {
                ReturnCue ??= new CrossReturnWire(_poolRoot, style, true, _darkBackingMaterial, _lightningArcMaterial);
                blade.PrewarmReturnWire(style, _darkBackingMaterial, _lightningArcMaterial);
            }

            blade.ConfigureVfxServices(
                _data,
                _hitStop,
                _cachedTriggerHitStop,
                _fxAlphaMaterial,
                _darkBackingMaterial,
                _lightningArcMaterial);
        }

        private void BindSafeRing(EclipseSafeRingOverlay ring, Action<EclipseSafeRingOverlay> release)
        {
            ring.SetPoolRelease(release);
            ResolveSharedVfxStyle();
            ring.ConfigureVfxAssets(
                Phase2VfxProceduralSprites.TelegraphHatchedDisc,
                Phase2VfxProceduralSprites.TelegraphSafeRing,
                Phase2VfxProceduralSprites.TelegraphStarburst,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                _dashedRailMaterial,
                _sharedAdditiveMaterial);
        }

        internal Material ResolveSharedVfxStyle()
        {
            if (_data != null && _data.Vfx != null)
            {
                if (_data.Vfx.AdditiveMaterial != null) _sharedAdditiveMaterial = _data.Vfx.AdditiveMaterial;
                if (_data.Vfx.DarkBackingMaterial != null) _darkBackingMaterial = _data.Vfx.DarkBackingMaterial;
                if (_data.Vfx.DashedRailMaterial != null) _dashedRailMaterial = _data.Vfx.DashedRailMaterial;
                if (_data.Vfx.LightningArcMaterial != null) _lightningArcMaterial = _data.Vfx.LightningArcMaterial;
                if (_data.Vfx.FxAlphaMaterial != null) _fxAlphaMaterial = _data.Vfx.FxAlphaMaterial;
            }

            if (_lightningArcMaterial == null && LightningPillarPrefab != null)
            {
                LineRenderer[] lines = LightningPillarPrefab.GetComponentsInChildren<LineRenderer>(true);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i] != null && lines[i].sharedMaterial != null)
                    {
                        _lightningArcMaterial = lines[i].sharedMaterial;
                        if (!_vfxSortingResolved)
                        {
                            _vfxSortingLayerId = lines[i].sortingLayerID;
                            _vfxSortingResolved = true;
                        }
                        break;
                    }
                }
            }

            if (_sharedAdditiveMaterial == null)
            {
                if (SafeRingPrefab != null)
                {
                    var lr = SafeRingPrefab.GetComponent<LineRenderer>();
                    if (lr != null && lr.sharedMaterial != null)
                    {
                        _sharedAdditiveMaterial = lr.sharedMaterial;
                        _vfxSortingLayerId = lr.sortingLayerID;
                        _vfxSortingResolved = true;
                    }
                }

                if (_sharedAdditiveMaterial == null && EclipseBladePrefab != null)
                {
                    var sr = EclipseBladePrefab.GetComponent<SpriteRenderer>();
                    if (sr != null && sr.sharedMaterial != null)
                    {
                        _sharedAdditiveMaterial = sr.sharedMaterial;
                        _vfxSortingLayerId = sr.sortingLayerID;
                        _vfxSortingResolved = true;
                    }
                }

                if (_sharedAdditiveMaterial == null && AfterimagePrefab != null)
                {
                    var sr = AfterimagePrefab.GetComponent<SpriteRenderer>();
                    if (sr != null && sr.sharedMaterial != null)
                    {
                        _sharedAdditiveMaterial = sr.sharedMaterial;
                    }
                }
            }

            if (!_vfxSortingResolved)
            {
                _vfxSortingLayerId = SortingLayer.NameToID("VFX");
                _vfxSortingResolved = true;
            }

            return _sharedAdditiveMaterial;
        }

        internal void EnsurePresentationHelpers()
        {
            EnsurePoolRoot(null, default);
            ResolveSharedVfxStyle();
            Sprite chevron = Phase2VfxProceduralSprites.TelegraphChevron;
            Sprite starburst = Phase2VfxProceduralSprites.TelegraphStarburst;
            Sprite safeRing = Phase2VfxProceduralSprites.TelegraphSafeRing;

            BurstVfx ??= new CombatBurstVfxPool(
                _poolRoot,
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                starburst,
                safeRing,
                _data,
                _vfxSpawner,
                _vfxSortingLayerId);
            FloorSweepVfx ??= new EclipseFloorSweepVfx(
                _poolRoot,
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _lightningArcMaterial,
                starburst,
                _vfxSortingLayerId);
            DiveVfx ??= new DiveSightlineVfx(
                _poolRoot,
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                chevron,
                starburst,
                _vfxSortingLayerId);
            LanceVfx ??= new LanceSightlineVfx(
                _poolRoot,
                _sharedAdditiveMaterial,
                _darkBackingMaterial,
                _dashedRailMaterial,
                _lightningArcMaterial,
                _fxAlphaMaterial,
                chevron,
                starburst,
                _vfxSortingLayerId);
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

    /// <summary>
    /// Backward-compatible pixel-art VFX sprite provider. Prefers wired Data.Vfx 32 PPU Point sprites
    /// and falls back exclusively to 100% FilterMode.Point 1-bit pixel sprites (zero soft gradients).
    /// </summary>
    internal static class Phase2VfxProceduralSprites
    {
        private static BossDeathPhase2Data _data;
        private static Sprite _pixelStarburst;
        private static Sprite _pixelSafeRing;
        private static Sprite _pixelHatchedDisc;
        private static Sprite _pixelChevron;
        private static Sprite _pixelColumn;
        private static Sprite _pixelCrescent;
        private static Sprite _pixelScorch;

        internal static void ConfigureFromData(BossDeathPhase2Data data)
        {
            if (data != null)
            {
                _data = data;
            }
        }

        internal static Sprite TelegraphChevron =>
            (_data != null && _data.Vfx != null && _data.Vfx.TelegraphChevronSprite != null)
                ? _data.Vfx.TelegraphChevronSprite
                : (_pixelChevron != null ? _pixelChevron : (_pixelChevron = BuildPixelChevron()));

        internal static Sprite TelegraphStarburst =>
            (_data != null && _data.Vfx != null && _data.Vfx.TelegraphStarburstSprite != null)
                ? _data.Vfx.TelegraphStarburstSprite
                : (_pixelStarburst != null ? _pixelStarburst : (_pixelStarburst = BuildPixelStarburst()));

        internal static Sprite TelegraphHatchedDisc =>
            (_data != null && _data.Vfx != null && _data.Vfx.TelegraphHatchedDiscSprite != null)
                ? _data.Vfx.TelegraphHatchedDiscSprite
                : (_pixelHatchedDisc != null ? _pixelHatchedDisc : (_pixelHatchedDisc = BuildPixelHatchedDisc()));

        internal static Sprite TelegraphSafeRing =>
            (_data != null && _data.Vfx != null && _data.Vfx.TelegraphSafeRingSprite != null)
                ? _data.Vfx.TelegraphSafeRingSprite
                : (_pixelSafeRing != null ? _pixelSafeRing : (_pixelSafeRing = BuildPixelSafeRing()));

        internal static Sprite SoftGlow => TelegraphStarburst;
        internal static Sprite SoftRing => TelegraphSafeRing;
        internal static Sprite SoftColumn => _pixelColumn != null ? _pixelColumn : (_pixelColumn = BuildPixelColumn());
        internal static Sprite GroundScorch => _pixelScorch != null ? _pixelScorch : (_pixelScorch = BuildPixelScorch());

        internal static Sprite CrescentBlade
        {
            get
            {
                if (_data != null && _data.Vfx != null &&
                    _data.Vfx.PlasmaCrescentFrames != null &&
                    _data.Vfx.PlasmaCrescentFrames.Length > 0 &&
                    _data.Vfx.PlasmaCrescentFrames[0] != null)
                {
                    return _data.Vfx.PlasmaCrescentFrames[0];
                }

                return _pixelCrescent != null ? _pixelCrescent : (_pixelCrescent = BuildPixelCrescent());
            }
        }

        internal static void WarmAll()
        {
            _ = TelegraphChevron;
            _ = TelegraphStarburst;
            _ = TelegraphHatchedDisc;
            _ = TelegraphSafeRing;
            _ = SoftColumn;
            _ = CrescentBlade;
            _ = GroundScorch;
        }

        private static Sprite BuildPixelStarburst()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            int c = size / 2;
            for (int y = 0; y < size; y++)
            {
                int dy = y - c;
                int ady = Mathf.Abs(dy);
                for (int x = 0; x < size; x++)
                {
                    int dx = x - c;
                    int adx = Mathf.Abs(dx);
                    int r2 = dx * dx + dy * dy;
                    bool onCore = r2 <= 20;
                    bool onCardinal = (adx <= 1 && ady <= 14) || (ady <= 1 && adx <= 14);
                    bool onDiagonal = Mathf.Abs(adx - ady) <= 1 && adx <= 10;
                    bool lit = onCore || onCardinal || onDiagonal;
                    pixels[y * size + x] = lit ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelStarburst", size, pixels);
        }

        private static Sprite BuildPixelSafeRing()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = y - c;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    int sector = Mathf.FloorToInt((ang + Mathf.PI) / (Mathf.PI / 8f));
                    bool dashOn = (sector & 1) == 0;
                    bool outerRing = r >= 13.5f && r <= 15.2f && dashOn;
                    bool innerRing = r >= 10.5f && r <= 11.7f && !dashOn;
                    pixels[y * size + x] = (outerRing || innerRing)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelSafeRing", size, pixels);
        }

        private static Sprite BuildPixelHatchedDisc()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = y - c;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    bool onRim = r >= 11.5f && r <= 13.0f;
                    bool onHatch = r < 11.5f && (((x + y) % 4) == 0);
                    bool onSpike = r > 13.0f && r <= 15.2f && (Mathf.Abs(dx) <= 1.2f || Mathf.Abs(dy) <= 1.2f || Mathf.Abs(Mathf.Abs(dx) - Mathf.Abs(dy)) <= 1.1f);
                    pixels[y * size + x] = (onRim || onHatch || onSpike)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelHatchedDisc", size, pixels);
        }

        private static Sprite BuildPixelChevron()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            int cx = size / 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int adx = Mathf.Abs(x - cx);
                    int upperArm = y - 16;
                    int lowerArm = y - 6;
                    bool topChevron = upperArm >= 0 && upperArm <= 12 && Mathf.Abs(adx - upperArm) <= 2;
                    bool botChevron = lowerArm >= 0 && lowerArm <= 10 && Mathf.Abs(adx - lowerArm) <= 2;
                    pixels[y * size + x] = (topChevron || botChevron)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelChevron", size, pixels);
        }

        private static Sprite BuildPixelColumn()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool core = x >= 12 && x <= 19;
                    bool flank = (x == 9 || x == 22) && ((y & 1) == 0);
                    pixels[y * size + x] = (core || flank)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelColumn", size, pixels);
        }

        private static Sprite BuildPixelCrescent()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv * 2f - 1f;
                float outerX = 0.86f - 0.88f * ny * ny;
                float innerX = 0.24f - 0.96f * ny * ny;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv * 2f - 1f;
                    bool inside = Mathf.Abs(ny) <= 0.90f && nx <= outerX && nx >= innerX;
                    pixels[y * size + x] = inside
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelCrescent", size, pixels);
        }

        private static Sprite BuildPixelScorch()
        {
            const int size = 32;
            var pixels = new Color32[size * size];
            float cx = (size - 1) * 0.5f;
            float cy = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y - cy) / 14.5f;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - cx) / 14.5f;
                    float r2 = dx * dx + dy * dy;
                    int hash = ((x * 73) ^ (y * 151)) & 7;
                    bool innerCore = r2 <= 0.42f;
                    bool crackedMid = r2 <= 0.78f && hash >= 2;
                    bool scorchEdge = r2 <= 0.96f && hash >= 5;
                    bool lit = innerCore || crackedMid || scorchEdge;
                    pixels[y * size + x] = lit ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }

            return CreatePointSprite("P2_PixelScorch", size, pixels);
        }

        private static Sprite CreatePointSprite(string name, int size, Color32[] pixels)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            sprite.name = name + "_Spr";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC combat impact sparks, muzzle flash, dive slam burst, lingering ground scorch
    /// with rising molten embers, and Cross-Rend wall-embedded crimson crackle arcs.
    /// Uses 100% FilterMode.Point pixel sprites and VfxSpawner pixel definitions when wired.
    /// </summary>
    internal sealed class CombatBurstVfxPool
    {
        private const int SlotCount = 6;
        private const int SparksPerSlot = 6;
        private const int ScorchSlotCount = 4;
        private const int EmbersPerScorch = 6;
        private const int WallArcPointCount = 4;

        private sealed class BurstSlot
        {
            public SpriteRenderer Flash;
            public SpriteRenderer Ring;
            public LineRenderer[] Sparks;
            public Vector2 Origin;
            public Vector2[] SparkDirs;
            public float[] SparkLengths;
            public Color CoreColor;
            public Color RimColor;
            public float Radius;
            public float Duration;
            public float Elapsed;
            public float AspectY;
            public bool Active;
        }

        private sealed class ScorchSlot
        {
            public SpriteRenderer ScorchMark;
            public SpriteRenderer ScorchGlow;
            public LineRenderer[] Embers;
            public Vector2 Origin;
            public Vector2[] EmberOffsets;
            public float[] EmberRiseSpeeds;
            public float[] EmberDriftX;
            public float Width;
            public float Duration;
            public float Elapsed;
            public bool VerticalWall;
            public bool Active;
        }

        private readonly BurstSlot[] _slots = new BurstSlot[SlotCount];
        private readonly ScorchSlot[] _scorchSlots = new ScorchSlot[ScorchSlotCount];
        private readonly Vector3[] _wallArcScratch = new Vector3[WallArcPointCount];
        private int _nextSlot;
        private int _nextScorchSlot;

        private readonly SpriteRenderer _wallAnchorGlow;
        private readonly SpriteRenderer _wallAnchorRing;
        private readonly LineRenderer _wallAnchorSpikeUp;
        private readonly LineRenderer _wallAnchorSpikeDown;

        private BossDeathPhase2Data _data;
        private VfxSpawner _vfxSpawner;

        internal CombatBurstVfxPool(
            Transform parent,
            Material additiveMat,
            Material darkBackingMat,
            Material lightningArcMat,
            Material fxAlphaMat,
            Sprite starburstSprite,
            Sprite safeRingSprite,
            BossDeathPhase2Data data,
            VfxSpawner vfxSpawner,
            int sortingLayerId)
        {
            _data = data;
            _vfxSpawner = vfxSpawner;

            var root = new GameObject("P2_CombatBurstVfx");
            root.transform.SetParent(parent, false);

            Material spriteMat = fxAlphaMat != null ? fxAlphaMat : additiveMat;
            Material scorchMat = darkBackingMat != null ? darkBackingMat : spriteMat;
            Material sparkMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            Sprite flashSprite = starburstSprite != null ? starburstSprite : Phase2VfxProceduralSprites.TelegraphStarburst;
            Sprite ringSprite = safeRingSprite != null ? safeRingSprite : Phase2VfxProceduralSprites.TelegraphSafeRing;
            Sprite scorchSprite = Phase2VfxProceduralSprites.GroundScorch;

            for (int i = 0; i < SlotCount; i++)
            {
                var slot = new BurstSlot
                {
                    Sparks = new LineRenderer[SparksPerSlot],
                    SparkDirs = new Vector2[SparksPerSlot],
                    SparkLengths = new float[SparksPerSlot]
                };

                slot.Flash = CreateSprite(root.transform, $"P2_BurstFlash_{i}", flashSprite, spriteMat, sortingLayerId, 18);
                slot.Ring = CreateSprite(root.transform, $"P2_BurstRing_{i}", ringSprite, spriteMat, sortingLayerId, 19);

                for (int s = 0; s < SparksPerSlot; s++)
                {
                    slot.Sparks[s] = CreateLine(root.transform, $"P2_BurstSpark_{i}_{s}", sparkMat, sortingLayerId, 20, 2);
                }

                _slots[i] = slot;
            }

            for (int i = 0; i < ScorchSlotCount; i++)
            {
                var scorch = new ScorchSlot
                {
                    Embers = new LineRenderer[EmbersPerScorch],
                    EmberOffsets = new Vector2[EmbersPerScorch],
                    EmberRiseSpeeds = new float[EmbersPerScorch],
                    EmberDriftX = new float[EmbersPerScorch]
                };

                scorch.ScorchMark = CreateSprite(root.transform, $"P2_GroundScorchMark_{i}", scorchSprite, scorchMat, sortingLayerId, 11);
                scorch.ScorchGlow = CreateSprite(root.transform, $"P2_GroundScorchGlow_{i}", scorchSprite, additiveMat != null ? additiveMat : spriteMat, sortingLayerId, 12);

                for (int e = 0; e < EmbersPerScorch; e++)
                {
                    scorch.Embers[e] = CreateLine(root.transform, $"P2_ScorchEmber_{i}_{e}", sparkMat, sortingLayerId, 17, 2);
                }

                _scorchSlots[i] = scorch;
            }

            _wallAnchorGlow = CreateSprite(root.transform, "P2_WallAnchorGlow", flashSprite, spriteMat, sortingLayerId, 17);
            _wallAnchorRing = CreateSprite(root.transform, "P2_WallAnchorRing", ringSprite, spriteMat, sortingLayerId, 18);
            _wallAnchorSpikeUp = CreateLine(root.transform, "P2_WallAnchorSpikeUp", sparkMat, sortingLayerId, 19, WallArcPointCount);
            _wallAnchorSpikeDown = CreateLine(root.transform, "P2_WallAnchorSpikeDown", sparkMat, sortingLayerId, 19, WallArcPointCount);
        }

        internal void ApplyServices(
            Material additiveMat,
            Material darkBackingMat,
            Material lightningArcMat,
            Material fxAlphaMat,
            Sprite starburstSprite,
            Sprite safeRingSprite,
            BossDeathPhase2Data data,
            VfxSpawner vfxSpawner)
        {
            _data = data;
            _vfxSpawner = vfxSpawner;

            Material spriteMat = fxAlphaMat != null ? fxAlphaMat : additiveMat;
            Material scorchMat = darkBackingMat != null ? darkBackingMat : spriteMat;
            Material glowMat = additiveMat != null ? additiveMat : spriteMat;
            Material sparkMat = lightningArcMat != null ? lightningArcMat : additiveMat;

            for (int i = 0; i < SlotCount; i++)
            {
                BurstSlot slot = _slots[i];
                if (slot.Flash != null)
                {
                    if (starburstSprite != null) slot.Flash.sprite = starburstSprite;
                    if (spriteMat != null) slot.Flash.sharedMaterial = spriteMat;
                }

                if (slot.Ring != null)
                {
                    if (safeRingSprite != null) slot.Ring.sprite = safeRingSprite;
                    if (spriteMat != null) slot.Ring.sharedMaterial = spriteMat;
                }

                for (int s = 0; s < SparksPerSlot; s++)
                {
                    if (slot.Sparks[s] != null && sparkMat != null)
                    {
                        slot.Sparks[s].sharedMaterial = sparkMat;
                    }
                }
            }

            for (int i = 0; i < ScorchSlotCount; i++)
            {
                ScorchSlot scorch = _scorchSlots[i];
                if (scorch.ScorchMark != null && scorchMat != null)
                {
                    scorch.ScorchMark.sharedMaterial = scorchMat;
                }

                if (scorch.ScorchGlow != null && glowMat != null)
                {
                    scorch.ScorchGlow.sharedMaterial = glowMat;
                }

                for (int e = 0; e < EmbersPerScorch; e++)
                {
                    if (scorch.Embers[e] != null && sparkMat != null)
                    {
                        scorch.Embers[e].sharedMaterial = sparkMat;
                    }
                }
            }

            if (_wallAnchorGlow != null)
            {
                if (starburstSprite != null) _wallAnchorGlow.sprite = starburstSprite;
                if (spriteMat != null) _wallAnchorGlow.sharedMaterial = spriteMat;
            }

            if (_wallAnchorRing != null)
            {
                if (safeRingSprite != null) _wallAnchorRing.sprite = safeRingSprite;
                if (spriteMat != null) _wallAnchorRing.sharedMaterial = spriteMat;
            }

            if (_wallAnchorSpikeUp != null && sparkMat != null) _wallAnchorSpikeUp.sharedMaterial = sparkMat;
            if (_wallAnchorSpikeDown != null && sparkMat != null) _wallAnchorSpikeDown.sharedMaterial = sparkMat;
        }

        internal void PlayMuzzleBurst(Vector2 origin, Vector2 direction)
        {
            if (_vfxSpawner != null && _data != null && _data.Vfx != null)
            {
                if (_data.Vfx.LightningSparksVfx != null)
                {
                    _vfxSpawner.Play(
                        _data.Vfx.LightningSparksVfx,
                        new Vector3(origin.x, origin.y, 0f),
                        flipX: direction.x < 0f,
                        scale: 1.45f);
                }
                else if (_data.Vfx.SlashesVfx != null)
                {
                    _vfxSpawner.Play(
                        _data.Vfx.SlashesVfx,
                        new Vector3(origin.x, origin.y, 0f),
                        flipX: direction.x < 0f,
                        scale: 1.35f);
                }
            }

            PlayBurst(
                origin,
                direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right,
                new Color(1.0f, 0.96f, 0.82f, 0.95f),
                new Color(0.92f, 0.24f, 0.28f, 0.88f),
                radius: 1.45f,
                duration: 0.20f,
                spreadDeg: 68f,
                aspectY: 0.85f);
        }

        internal void PlayWallImpactBurst(Vector2 hitPos, Vector2 inwardNormal)
        {
            if (_vfxSpawner != null && _data != null && _data.Vfx != null)
            {
                if (_data.Vfx.LightningSparksVfx != null)
                {
                    _vfxSpawner.Play(
                        _data.Vfx.LightningSparksVfx,
                        new Vector3(hitPos.x, hitPos.y, 0f),
                        flipX: inwardNormal.x < 0f,
                        scale: 1.55f);
                }

                if (_data.Vfx.DissolveAshVfx != null)
                {
                    _vfxSpawner.Play(
                        _data.Vfx.DissolveAshVfx,
                        new Vector3(hitPos.x, hitPos.y, 0f),
                        flipX: inwardNormal.x < 0f,
                        scale: 1.35f);
                }
            }

            PlayBurst(
                hitPos,
                inwardNormal.sqrMagnitude > 0.001f ? inwardNormal.normalized : Vector2.left,
                new Color(1.0f, 0.94f, 0.72f, 0.96f),
                new Color(0.90f, 0.22f, 0.28f, 0.90f),
                radius: 1.75f,
                duration: 0.26f,
                spreadDeg: 120f,
                aspectY: 1.0f);

            PlayGroundScorch(hitPos, widthUnits: 1.85f, durationSeconds: 1.45f, verticalWall: true);
        }

        internal void PlayDiveImpactBurst(Vector2 floorPos, float impactWidth, bool spawnAuthoredVfx = true)
        {
            if (spawnAuthoredVfx && _vfxSpawner != null && _data != null && _data.Vfx != null)
            {
                if (_data.Vfx.DiveSlamVfx != null)
                {
                    _vfxSpawner.Play(_data.Vfx.DiveSlamVfx, new Vector3(floorPos.x, floorPos.y, 0f), scale: 1.65f);
                }

                if (_data.Vfx.LightningSparksVfx != null)
                {
                    _vfxSpawner.Play(_data.Vfx.LightningSparksVfx, new Vector3(floorPos.x, floorPos.y, 0f), scale: 1.50f);
                }
            }

            PlayBurst(
                new Vector2(floorPos.x, floorPos.y + 0.10f),
                Vector2.up,
                new Color(1.0f, 0.97f, 0.84f, 0.98f),
                new Color(0.92f, 0.24f, 0.26f, 0.94f),
                radius: Mathf.Max(2.8f, impactWidth * 1.08f),
                duration: 0.40f,
                spreadDeg: 164f,
                aspectY: 0.30f);

            PlayGroundScorch(floorPos, Mathf.Max(2.6f, impactWidth * 1.15f), durationSeconds: 1.75f, verticalWall: false);
        }

        internal void PlayGroundScorch(Vector2 pos, float widthUnits, float durationSeconds = 1.65f, bool verticalWall = false)
        {
            ScorchSlot scorch = _scorchSlots[_nextScorchSlot];
            _nextScorchSlot = (_nextScorchSlot + 1) % ScorchSlotCount;

            scorch.Origin = pos;
            scorch.Width = Mathf.Clamp(widthUnits, 1.0f, 6.5f);
            scorch.Duration = Mathf.Max(0.45f, durationSeconds);
            scorch.Elapsed = 0f;
            scorch.VerticalWall = verticalWall;
            scorch.Active = true;

            float halfW = scorch.Width * 0.44f;
            for (int e = 0; e < EmbersPerScorch; e++)
            {
                float frac = EmbersPerScorch > 1 ? ((float)e / (EmbersPerScorch - 1)) * 2f - 1f : 0f;
                scorch.EmberOffsets[e] = verticalWall
                    ? new Vector2((e % 2 == 0 ? 0.08f : -0.08f), frac * halfW)
                    : new Vector2(frac * halfW, 0.06f + (e % 3) * 0.05f);
                scorch.EmberRiseSpeeds[e] = 0.75f + (e % 3) * 0.42f;
                scorch.EmberDriftX[e] = ((e & 1) == 0 ? 1f : -1f) * (0.22f + (e % 3) * 0.14f);
            }

            ApplyScorchVisual(scorch, 0f);
        }

        internal void PlayBurst(
            Vector2 origin,
            Vector2 direction,
            Color coreColor,
            Color rimColor,
            float radius,
            float duration,
            float spreadDeg,
            float aspectY)
        {
            BurstSlot slot = _slots[_nextSlot];
            _nextSlot = (_nextSlot + 1) % SlotCount;

            slot.Origin = origin;
            slot.CoreColor = coreColor;
            slot.RimColor = rimColor;
            slot.Radius = Mathf.Max(0.35f, radius);
            slot.Duration = Mathf.Max(0.06f, duration);
            slot.Elapsed = 0f;
            slot.AspectY = Mathf.Clamp(aspectY, 0.22f, 1.2f);
            slot.Active = true;

            float baseAngle = Mathf.Atan2(direction.y, direction.x);
            float halfRad = spreadDeg * 0.5f * Mathf.Deg2Rad;
            for (int s = 0; s < SparksPerSlot; s++)
            {
                float frac = SparksPerSlot > 1 ? (float)s / (SparksPerSlot - 1) : 0.5f;
                float angle = baseAngle + Mathf.Lerp(-halfRad, halfRad, frac);
                slot.SparkDirs[s] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                slot.SparkLengths[s] = slot.Radius * ((s % 2 == 0) ? 0.95f : 0.72f);
            }

            ApplySlotVisual(slot, 0f);
        }

        internal void ShowWallAnchorCharge(Vector2 wallPos, int inwardDir, float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float glare = Mathf.Lerp(0.45f, 1f, flashScale);

            // Diegetic wall-embedded blade vibration + tight crimson crackle arcs (NO contracting countdown ring).
            if (_wallAnchorRing != null)
            {
                _wallAnchorRing.enabled = false;
            }

            float jitterY = Mathf.Sin(p * 42f) * Mathf.Lerp(0.03f, 0.11f, p);
            Vector2 vibratedPos = new Vector2(wallPos.x + inwardDir * 0.08f, wallPos.y + jitterY);

            if (_wallAnchorGlow != null)
            {
                _wallAnchorGlow.transform.position = new Vector3(vibratedPos.x, vibratedPos.y, 0f);
                float gScale = Mathf.Lerp(0.42f, 0.78f, p);
                ApplySpriteScale(_wallAnchorGlow, gScale * 0.70f, gScale * 0.95f);
                _wallAnchorGlow.color = new Color(1.0f, 0.42f, 0.30f, Mathf.Lerp(0.28f, 0.76f, p) * glare);
                _wallAnchorGlow.enabled = true;
            }

            float arcLen = Mathf.Lerp(0.26f, 0.56f, p);
            UpdateAnchorCrackleArc(_wallAnchorSpikeUp, vibratedPos, new Vector2(inwardDir * 0.65f, 0.76f).normalized, arcLen, p, glare, phaseSign: 1f);
            UpdateAnchorCrackleArc(_wallAnchorSpikeDown, vibratedPos, new Vector2(inwardDir * 0.65f, -0.76f).normalized, arcLen, p, glare, phaseSign: -1f);
        }

        internal void HideWallAnchorCharge()
        {
            if (_wallAnchorGlow != null) _wallAnchorGlow.enabled = false;
            if (_wallAnchorRing != null) _wallAnchorRing.enabled = false;
            if (_wallAnchorSpikeUp != null) _wallAnchorSpikeUp.enabled = false;
            if (_wallAnchorSpikeDown != null) _wallAnchorSpikeDown.enabled = false;
        }

        internal void Tick(float dt)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                BurstSlot slot = _slots[i];
                if (!slot.Active)
                {
                    continue;
                }

                slot.Elapsed += dt;
                float t = slot.Elapsed / slot.Duration;
                if (t >= 1f)
                {
                    DisableSlot(slot);
                }
                else
                {
                    ApplySlotVisual(slot, t);
                }
            }

            for (int i = 0; i < ScorchSlotCount; i++)
            {
                ScorchSlot scorch = _scorchSlots[i];
                if (!scorch.Active)
                {
                    continue;
                }

                scorch.Elapsed += dt;
                float t = scorch.Elapsed / scorch.Duration;
                if (t >= 1f)
                {
                    DisableScorchSlot(scorch);
                }
                else
                {
                    ApplyScorchVisual(scorch, t);
                }
            }
        }

        internal void HideAll()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                DisableSlot(_slots[i]);
            }

            for (int i = 0; i < ScorchSlotCount; i++)
            {
                DisableScorchSlot(_scorchSlots[i]);
            }

            HideWallAnchorCharge();
        }

        private void UpdateAnchorCrackleArc(LineRenderer lr, Vector2 origin, Vector2 dir, float len, float p, float glare, float phaseSign)
        {
            if (lr == null) return;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            float jag = Mathf.Lerp(0.05f, 0.13f, p) * ((Mathf.Sin(p * 31f * phaseSign) >= 0f) ? 1f : -1f);
            for (int i = 0; i < WallArcPointCount; i++)
            {
                float f = (float)i / (WallArcPointCount - 1);
                float offset = (i == 0 || i == WallArcPointCount - 1) ? 0f : ((i == 1 ? 1f : -0.85f) * jag);
                Vector2 pt = origin + dir * (len * f) + perp * offset;
                _wallArcScratch[i] = new Vector3(pt.x, pt.y, 0f);
            }

            lr.positionCount = WallArcPointCount;
            lr.SetPositions(_wallArcScratch);
            lr.startWidth = Mathf.Lerp(0.05f, 0.10f, p);
            lr.endWidth = 0.015f;
            lr.startColor = new Color(1.0f, 0.92f, 0.68f, Mathf.Lerp(0.45f, 0.95f, p) * glare);
            lr.endColor = new Color(0.92f, 0.20f, 0.26f, 0f);
            lr.enabled = true;
        }

        private static void ApplyScorchVisual(ScorchSlot scorch, float t)
        {
            float decay = (1f - t) * (1f - t);
            float emberDecay = Mathf.Clamp01(1f - t * 1.15f);
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float glare = Mathf.Lerp(0.50f, 1f, flashScale);

            float markW = scorch.VerticalWall ? scorch.Width * 0.28f : scorch.Width;
            float markH = scorch.VerticalWall ? scorch.Width : scorch.Width * 0.22f;
            Vector3 anchor = new Vector3(scorch.Origin.x, scorch.Origin.y + (scorch.VerticalWall ? 0f : 0.06f), 0f);

            if (scorch.ScorchMark != null)
            {
                scorch.ScorchMark.transform.position = anchor;
                ApplySpriteScale(scorch.ScorchMark, markW, markH);
                scorch.ScorchMark.color = new Color(0.06f, 0.03f, 0.07f, 0.68f * decay);
                scorch.ScorchMark.enabled = decay > 0.01f;
            }

            if (scorch.ScorchGlow != null)
            {
                scorch.ScorchGlow.transform.position = anchor;
                ApplySpriteScale(scorch.ScorchGlow, markW * 0.78f, markH * 0.74f);
                scorch.ScorchGlow.color = new Color(0.96f, 0.34f, 0.18f, 0.56f * decay * decay * glare);
                scorch.ScorchGlow.enabled = decay > 0.02f;
            }

            for (int e = 0; e < EmbersPerScorch; e++)
            {
                LineRenderer lr = scorch.Embers[e];
                if (lr == null) continue;
                if (emberDecay <= 0.02f)
                {
                    lr.enabled = false;
                    continue;
                }

                float age = scorch.Elapsed;
                Vector2 baseOff = scorch.EmberOffsets[e];
                float x = scorch.Origin.x + baseOff.x + scorch.EmberDriftX[e] * age + Mathf.Sin(age * 5.5f + e) * 0.08f;
                float y = scorch.Origin.y + baseOff.y + scorch.EmberRiseSpeeds[e] * age;
                float streak = 0.09f + 0.07f * emberDecay;
                lr.SetPosition(0, new Vector3(x, y, 0f));
                lr.SetPosition(1, new Vector3(x + scorch.EmberDriftX[e] * 0.04f, y + streak, 0f));
                lr.startWidth = 0.055f * emberDecay;
                lr.endWidth = 0.02f;
                lr.startColor = new Color(1.0f, 0.86f, 0.42f, 0.90f * emberDecay * glare);
                lr.endColor = new Color(0.95f, 0.28f, 0.20f, 0.30f * emberDecay * glare);
                lr.enabled = true;
            }
        }

        private static void DisableScorchSlot(ScorchSlot scorch)
        {
            scorch.Active = false;
            if (scorch.ScorchMark != null) scorch.ScorchMark.enabled = false;
            if (scorch.ScorchGlow != null) scorch.ScorchGlow.enabled = false;
            for (int e = 0; e < EmbersPerScorch; e++)
            {
                if (scorch.Embers[e] != null) scorch.Embers[e].enabled = false;
            }
        }

        private static void ApplySlotVisual(BurstSlot slot, float t)
        {
            float decay = (1f - t) * (1f - t);
            float expand = 1f - decay;
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float glare = Mathf.Lerp(0.45f, 1f, flashScale);

            if (slot.Flash != null)
            {
                slot.Flash.transform.position = new Vector3(slot.Origin.x, slot.Origin.y, 0f);
                float fSize = slot.Radius * Mathf.Lerp(0.55f, 1.35f, expand);
                ApplySpriteScale(slot.Flash, fSize, fSize * slot.AspectY);
                Color c = slot.CoreColor;
                c.a = Mathf.Min(0.62f, c.a * 0.65f) * decay * glare;
                slot.Flash.color = c;
                slot.Flash.enabled = c.a > 0.01f;
            }

            if (slot.Ring != null)
            {
                slot.Ring.transform.position = new Vector3(slot.Origin.x, slot.Origin.y, 0f);
                float rSize = slot.Radius * Mathf.Lerp(0.45f, 2.05f, expand);
                ApplySpriteScale(slot.Ring, rSize, rSize * slot.AspectY);
                Color c = Color.Lerp(slot.CoreColor, slot.RimColor, expand);
                c.a = Mathf.Min(0.86f, c.a) * decay * glare;
                slot.Ring.color = c;
                slot.Ring.enabled = c.a > 0.01f;
            }

            for (int s = 0; s < SparksPerSlot; s++)
            {
                LineRenderer lr = slot.Sparks[s];
                if (lr == null) continue;
                Vector2 dir = slot.SparkDirs[s];
                float len = slot.SparkLengths[s];
                float headDist = len * Mathf.Lerp(0.28f, 1.15f, expand);
                float tailDist = len * Mathf.Lerp(0.02f, 0.72f, expand);
                lr.SetPosition(0, new Vector3(slot.Origin.x + dir.x * tailDist, slot.Origin.y + dir.y * tailDist, 0f));
                lr.SetPosition(1, new Vector3(slot.Origin.x + dir.x * headDist, slot.Origin.y + dir.y * headDist, 0f));
                lr.startWidth = 0.02f;
                lr.endWidth = Mathf.Lerp(0.11f, 0.03f, expand);
                Color tailCol = slot.RimColor;
                tailCol.a = 0f;
                Color headCol = slot.CoreColor;
                headCol.a *= decay * glare;
                lr.startColor = tailCol;
                lr.endColor = headCol;
                lr.enabled = decay > 0.02f;
            }
        }

        private static void DisableSlot(BurstSlot slot)
        {
            slot.Active = false;
            if (slot.Flash != null) slot.Flash.enabled = false;
            if (slot.Ring != null) slot.Ring.enabled = false;
            for (int s = 0; s < SparksPerSlot; s++)
            {
                if (slot.Sparks[s] != null) slot.Sparks[s].enabled = false;
            }
        }

        internal static void ApplySpriteScale(SpriteRenderer sr, float targetWidth, float targetHeight)
        {
            if (sr == null) return;
            Sprite sprite = sr.sprite;
            float sw = sprite != null ? sprite.bounds.size.x : 1f;
            float sh = sprite != null ? sprite.bounds.size.y : 1f;
            float sx = sw > 1e-4f ? targetWidth / sw : targetWidth;
            float sy = sh > 1e-4f ? targetHeight / sh : targetHeight;
            sr.transform.localScale = new Vector3(sx, sy, 1f);
        }

        internal static SpriteRenderer CreateSprite(Transform parent, string name, Sprite sprite, Material mat, int sortingLayerId, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            if (mat != null) sr.sharedMaterial = mat;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        internal static LineRenderer CreateLine(Transform parent, string name, Material mat, int sortingLayerId, int order, int count)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            if (mat != null) lr.sharedMaterial = mat;
            lr.sortingLayerID = sortingLayerId;
            lr.sortingOrder = order;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.useWorldSpace = true;
            lr.textureMode = LineTextureMode.Stretch;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.positionCount = count;
            lr.enabled = false;
            return lr;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC horizontal plasma floor wave visual for Eclipse Judgement Beat 2 (FloorY..FloorY+2.5u).
    /// Renders a #07040C void-backed horizontal StormLightningArc2D plasma beam, tiled dashed telegraph rail,
    /// crackling crest arcs, and FloorY skim sparks with zero soft-gradient blobs.
    /// </summary>
    internal sealed class EclipseFloorSweepVfx
    {
        private const int WavePointCount = 18;
        private const int SkimSparkCount = 4;

        private static readonly Color DarkBackingColor = new Color32(7, 4, 12, 224); // #07040C void backing
        private static readonly float[] JaggedOffsetsA =
        {
            0f, 0.18f, -0.22f, 0.26f, -0.16f, 0.28f, -0.24f, 0.19f, -0.27f,
            0.22f, -0.18f, 0.25f, -0.21f, 0.17f, -0.24f, 0.19f, -0.12f, 0f
        };
        private static readonly float[] JaggedOffsetsB =
        {
            0f, -0.16f, 0.24f, -0.20f, 0.26f, -0.22f, 0.18f, -0.28f, 0.21f,
            -0.25f, 0.23f, -0.19f, 0.27f, -0.15f, 0.20f, -0.18f, 0.10f, 0f
        };
        private static readonly float[] SkimSparkFracX = { 0.18f, 0.39f, 0.61f, 0.82f };

        private readonly LineRenderer _darkBackingLine;
        private readonly LineRenderer _topBoundLine;
        private readonly LineRenderer _floorScorchLine;
        private readonly LineRenderer _coreBeamLine;
        private readonly LineRenderer _crestArcUpper;
        private readonly LineRenderer _crestArcLower;
        private readonly LineRenderer[] _skimSparks = new LineRenderer[SkimSparkCount];
        private readonly Vector3[] _upperPts = new Vector3[WavePointCount];
        private readonly Vector3[] _lowerPts = new Vector3[WavePointCount];

        private bool _hasDashedRailMat;
        private bool _isTelegraph;
        private bool _isSweeping;
        private bool _useAltJagged;
        private float _leftX;
        private float _rightX;
        private float _floorY;
        private float _height;
        private float _duration;
        private float _elapsed;

        internal bool IsActive => _isTelegraph || _isSweeping;

        internal EclipseFloorSweepVfx(
            Transform parent,
            Material additiveMat,
            Material darkBackingMat,
            Material dashedRailMat,
            Material lightningArcMat,
            Sprite starburstSprite,
            int sortingLayerId)
        {
            var root = new GameObject("P2_EclipseFloorSweepVfx");
            root.transform.SetParent(parent, false);

            Material backingMat = darkBackingMat != null ? darkBackingMat : additiveMat;
            Material railMat = dashedRailMat != null ? dashedRailMat : additiveMat;
            Material arcMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            _hasDashedRailMat = dashedRailMat != null;

            _darkBackingLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepBacking", backingMat, sortingLayerId, 14, 2);
            _topBoundLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepTopEdge", railMat, sortingLayerId, 15, 2);
            _topBoundLine.textureMode = _hasDashedRailMat ? LineTextureMode.Tile : LineTextureMode.Stretch;
            _floorScorchLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepFloorSeam", arcMat, sortingLayerId, 15, WavePointCount);
            _crestArcUpper = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCrestUp", additiveMat, sortingLayerId, 17, WavePointCount);
            _crestArcLower = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCrestLow", additiveMat, sortingLayerId, 17, WavePointCount);
            _coreBeamLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCore", arcMat, sortingLayerId, 18, 2);
            _coreBeamLine.textureMode = LineTextureMode.Stretch;

            for (int i = 0; i < SkimSparkCount; i++)
            {
                _skimSparks[i] = CombatBurstVfxPool.CreateLine(root.transform, $"P2_FloorSkimSpark_{i}", arcMat, sortingLayerId, 19, 2);
            }
        }

        internal void ApplyMaterials(
            Material additiveMat,
            Material darkBackingMat,
            Material dashedRailMat,
            Material lightningArcMat,
            Sprite starburstSprite)
        {
            Material backingMat = darkBackingMat != null ? darkBackingMat : additiveMat;
            Material railMat = dashedRailMat != null ? dashedRailMat : additiveMat;
            Material arcMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            _hasDashedRailMat = dashedRailMat != null;

            if (_darkBackingLine != null && backingMat != null) _darkBackingLine.sharedMaterial = backingMat;
            if (_topBoundLine != null)
            {
                if (railMat != null) _topBoundLine.sharedMaterial = railMat;
                _topBoundLine.textureMode = _hasDashedRailMat ? LineTextureMode.Tile : LineTextureMode.Stretch;
            }

            if (_floorScorchLine != null && arcMat != null) _floorScorchLine.sharedMaterial = arcMat;
            if (_coreBeamLine != null && arcMat != null)
            {
                _coreBeamLine.sharedMaterial = arcMat;
                _coreBeamLine.textureMode = LineTextureMode.Stretch;
            }

            if (_crestArcUpper != null && additiveMat != null) _crestArcUpper.sharedMaterial = additiveMat;
            if (_crestArcLower != null && additiveMat != null) _crestArcLower.sharedMaterial = additiveMat;
            for (int i = 0; i < SkimSparkCount; i++)
            {
                if (_skimSparks[i] != null && arcMat != null) _skimSparks[i].sharedMaterial = arcMat;
            }
        }

        internal void BeginTelegraph(float leftX, float rightX, float floorY, float height, float durationSeconds)
        {
            _leftX = Mathf.Min(leftX, rightX);
            _rightX = Mathf.Max(leftX, rightX);
            _floorY = floorY;
            _height = Mathf.Max(0.5f, height);
            _duration = Mathf.Max(0.05f, durationSeconds);
            _elapsed = 0f;
            _useAltJagged = false;
            _isTelegraph = true;
            _isSweeping = false;
            ApplyTelegraph(0f);
        }

        internal void FireSweep(float leftX, float rightX, float floorY, float height, float durationSeconds)
        {
            _leftX = Mathf.Min(leftX, rightX);
            _rightX = Mathf.Max(leftX, rightX);
            _floorY = floorY;
            _height = Mathf.Max(0.5f, height);
            _duration = Mathf.Max(0.08f, durationSeconds);
            _elapsed = 0f;
            _useAltJagged = false;
            _isTelegraph = false;
            _isSweeping = true;
            RebuildSweepGeometry(useAlt: false);
            ApplySweep(0f);
        }

        internal void Tick(float dt)
        {
            if (!_isTelegraph && !_isSweeping)
            {
                return;
            }

            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / _duration);
            if (_isTelegraph)
            {
                if (t >= 1f)
                {
                    _isTelegraph = false;
                    Hide();
                }
                else
                {
                    ApplyTelegraph(t);
                }
            }
            else if (_isSweeping)
            {
                if (t >= 1f)
                {
                    Hide();
                }
                else
                {
                    // Single mid-sweep jagged step shift (photosafe <= 2 Hz)
                    if (!_useAltJagged && t >= 0.44f)
                    {
                        _useAltJagged = true;
                        RebuildSweepGeometry(useAlt: true);
                    }

                    ApplySweep(t);
                }
            }
        }

        internal void Hide()
        {
            _isTelegraph = false;
            _isSweeping = false;
            if (_darkBackingLine != null) _darkBackingLine.enabled = false;
            if (_topBoundLine != null) _topBoundLine.enabled = false;
            if (_floorScorchLine != null) _floorScorchLine.enabled = false;
            if (_coreBeamLine != null) _coreBeamLine.enabled = false;
            if (_crestArcUpper != null) _crestArcUpper.enabled = false;
            if (_crestArcLower != null) _crestArcLower.enabled = false;
            for (int i = 0; i < SkimSparkCount; i++)
            {
                if (_skimSparks[i] != null) _skimSparks[i].enabled = false;
            }
        }

        private void RebuildSweepGeometry(bool useAlt)
        {
            float[] jagB = useAlt ? JaggedOffsetsA : JaggedOffsetsB;
            float midY = _floorY + _height * 0.48f;
            float upperY = _floorY + _height * 0.80f;
            float lowerY = _floorY + _height * 0.16f;

            if (_coreBeamLine != null)
            {
                _coreBeamLine.positionCount = 2;
                _coreBeamLine.SetPosition(0, new Vector3(_leftX, midY, 0f));
                _coreBeamLine.SetPosition(1, new Vector3(_rightX, midY, 0f));
            }

            if (_darkBackingLine != null)
            {
                _darkBackingLine.positionCount = 2;
                _darkBackingLine.SetPosition(0, new Vector3(_leftX, midY, 0f));
                _darkBackingLine.SetPosition(1, new Vector3(_rightX, midY, 0f));
            }

            for (int i = 0; i < WavePointCount; i++)
            {
                float u = (float)i / (WavePointCount - 1);
                float x = Mathf.Lerp(_leftX, _rightX, u);
                float env = Mathf.Sin(u * Mathf.PI);
                float centerCrest = env * 0.18f;
                _upperPts[i] = new Vector3(x, Mathf.Min(_floorY + _height, upperY + centerCrest + jagB[i] * 1.10f), 0f);
                _lowerPts[i] = new Vector3(x, Mathf.Max(_floorY + 0.08f, lowerY + jagB[i] * 0.72f), 0f);
            }

            if (_crestArcUpper != null) _crestArcUpper.SetPositions(_upperPts);
            if (_crestArcLower != null) _crestArcLower.SetPositions(_lowerPts);
            if (_floorScorchLine != null) _floorScorchLine.SetPositions(_lowerPts);
        }

        private void ApplyTelegraph(float t)
        {
            // Pure diegetic telegraph: NO jump-ceiling rail (_topBoundLine) and NO painted warning lane (_darkBackingLine).
            if (_darkBackingLine != null) _darkBackingLine.enabled = false;
            if (_topBoundLine != null) _topBoundLine.enabled = false;
            if (_coreBeamLine != null) _coreBeamLine.enabled = false;
            if (_crestArcUpper != null) _crestArcUpper.enabled = false;

            // Strictly 2.0 Hz smooth breathing (WCAG <= 3 Hz)
            float pulse = 0.82f + 0.18f * Mathf.Sin(_elapsed * (Mathf.PI * 4.0f));
            float ramp = Mathf.Lerp(0.45f, 1.0f, t) * pulse;
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
            bool altStep = ((int)(_elapsed * 4.0f) & 1) == 1;
            float[] primaryJag = altStep ? JaggedOffsetsB : JaggedOffsetsA;
            float[] secondaryJag = altStep ? JaggedOffsetsA : JaggedOffsetsB;

            for (int i = 0; i < WavePointCount; i++)
            {
                float u = (float)i / (WavePointCount - 1);
                float x = Mathf.Lerp(_leftX, _rightX, u);
                float jag1 = primaryJag[i] * Mathf.Lerp(0.16f, 0.36f, t);
                float jag2 = secondaryJag[i] * Mathf.Lerp(0.12f, 0.28f, t);
                _lowerPts[i] = new Vector3(x, Mathf.Clamp(_floorY + 0.15f + jag1, _floorY + 0.04f, _floorY + 0.38f), 0f);
                _upperPts[i] = new Vector3(x, Mathf.Clamp(_floorY + 0.22f + jag2, _floorY + 0.06f, _floorY + 0.44f), 0f);
            }

            if (_floorScorchLine != null)
            {
                _floorScorchLine.SetPositions(_lowerPts);
                _floorScorchLine.startWidth = Mathf.Lerp(0.10f, 0.22f, t);
                _floorScorchLine.endWidth = Mathf.Lerp(0.10f, 0.22f, t);
                _floorScorchLine.startColor = new Color(1.0f, 0.78f, 0.34f, 0.86f * ramp * glare);
                _floorScorchLine.endColor = new Color(0.86f, 0.22f, 0.24f, 0.86f * ramp * glare);
                _floorScorchLine.enabled = true;
            }

            if (_crestArcLower != null)
            {
                _crestArcLower.SetPositions(_upperPts);
                _crestArcLower.startWidth = Mathf.Lerp(0.05f, 0.13f, t);
                _crestArcLower.endWidth = Mathf.Lerp(0.05f, 0.13f, t);
                _crestArcLower.startColor = new Color(0.95f, 0.62f, 0.20f, 0.72f * ramp * glare);
                _crestArcLower.endColor = new Color(1.0f, 0.90f, 0.56f, 0.72f * ramp * glare);
                _crestArcLower.enabled = t >= 0.22f;
            }

            for (int i = 0; i < SkimSparkCount; i++)
            {
                LineRenderer sp = _skimSparks[i];
                if (sp == null) continue;
                if (t < 0.30f)
                {
                    sp.enabled = false;
                    continue;
                }

                float sx = Mathf.Lerp(_leftX, _rightX, SkimSparkFracX[i]);
                float dirX = ((i + (altStep ? 1 : 0)) % 2 == 0) ? 1f : -1f;
                float sparkT = Mathf.Clamp01((t - 0.30f) / 0.70f);
                float len = Mathf.Lerp(0.14f, 0.36f, sparkT);
                sp.SetPosition(0, new Vector3(sx, _floorY + 0.06f, 0f));
                sp.SetPosition(1, new Vector3(sx + dirX * len * 0.75f, _floorY + 0.08f + len * 0.85f, 0f));
                sp.startWidth = 0.03f;
                sp.endWidth = 0.08f * sparkT;
                sp.startColor = new Color(0.90f, 0.24f, 0.22f, 0.18f * glare);
                sp.endColor = new Color(1.0f, 0.90f, 0.52f, 0.85f * sparkT * glare);
                sp.enabled = true;
            }
        }

        private void ApplySweep(float t)
        {
            float decay = (1f - t) * (1f - t);
            float expand = 1f - decay;
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float coreAlpha = decay * Mathf.Lerp(0.55f, 1f, flashScale);
            float glareAlpha = decay * flashScale;

            if (_topBoundLine != null) _topBoundLine.enabled = false;
            if (_floorScorchLine != null) _floorScorchLine.enabled = false;

            if (_darkBackingLine != null)
            {
                float backW = _height * Mathf.Lerp(0.32f, 0.86f, decay);
                _darkBackingLine.startWidth = backW;
                _darkBackingLine.endWidth = backW;
                Color backing = DarkBackingColor;
                backing.a *= coreAlpha;
                _darkBackingLine.startColor = backing;
                _darkBackingLine.endColor = backing;
                _darkBackingLine.enabled = coreAlpha > 0.01f;
            }

            // Horizontal StormLightningArc2D plasma beam
            if (_coreBeamLine != null)
            {
                float beamW = _height * Mathf.Lerp(0.35f, 0.92f, decay);
                _coreBeamLine.startWidth = beamW;
                _coreBeamLine.endWidth = beamW;
                _coreBeamLine.startColor = new Color(1.0f, 0.98f, 0.90f, 0.98f * coreAlpha);
                _coreBeamLine.endColor = new Color(1.0f, 0.82f, 0.40f, 0.98f * coreAlpha);
                _coreBeamLine.enabled = coreAlpha > 0.01f;
            }

            ApplyWaveLine(_crestArcUpper, Mathf.Lerp(0.03f, 0.14f, decay),
                new Color(1.0f, 0.86f, 0.44f, 0.86f * coreAlpha),
                new Color(0.86f, 0.20f, 0.28f, 0.78f * glareAlpha));
            ApplyWaveLine(_crestArcLower, Mathf.Lerp(0.035f, 0.14f, decay),
                new Color(1.0f, 0.95f, 0.80f, 0.90f * coreAlpha),
                new Color(0.92f, 0.30f, 0.26f, 0.82f * glareAlpha));

            for (int i = 0; i < SkimSparkCount; i++)
            {
                LineRenderer sp = _skimSparks[i];
                if (sp == null) continue;
                float sx = Mathf.Lerp(_leftX, _rightX, SkimSparkFracX[i]);
                float dirX = (i % 2 == 0) ? 1f : -1f;
                float dist = Mathf.Lerp(0.25f, 1.35f, expand);
                float tail = Mathf.Lerp(0.02f, 0.68f, expand);
                sp.SetPosition(0, new Vector3(sx + dirX * tail, _floorY + 0.06f + tail * 0.42f, 0f));
                sp.SetPosition(1, new Vector3(sx + dirX * dist, _floorY + 0.12f + dist * 0.58f, 0f));
                sp.startWidth = 0.025f;
                sp.endWidth = Mathf.Lerp(0.12f, 0.03f, expand);
                sp.startColor = new Color(0.88f, 0.22f, 0.26f, 0f);
                sp.endColor = new Color(1.0f, 0.94f, 0.74f, 0.92f * coreAlpha);
                sp.enabled = coreAlpha > 0.02f;
            }
        }

        private static void ApplyWaveLine(LineRenderer lr, float width, Color startCol, Color endCol)
        {
            if (lr == null) return;
            lr.startWidth = width;
            lr.endWidth = width * 0.85f;
            lr.startColor = startCol;
            lr.endColor = endCol;
            lr.enabled = startCol.a > 0.01f || endCol.a > 0.01f;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC diegetic floor static crackle (&lt;= 0.55u during final lock window)
    /// and StormLightningArc2D plunge wake for P2GuillotineDiveState. Zero painted vertical rails or reticles.
    /// </summary>
    internal sealed class DiveSightlineVfx
    {
        private const int StaticPointCount = 5;
        private const float MaxFloorStaticHalfSpan = 0.26f; // <= 0.52u total width (< 0.55u)
        private static readonly Color DarkBackingColor = new Color32(7, 4, 12, 224);

        private readonly LineRenderer _plumbBacking;
        private readonly LineRenderer _plumbLine;
        private readonly LineRenderer _railLeft;
        private readonly LineRenderer _railRight;
        private readonly LineRenderer _wakeBacking;
        private readonly LineRenderer _wakeCore;
        private readonly LineRenderer _floorStaticA;
        private readonly LineRenderer _floorStaticB;
        private readonly SpriteRenderer _zenithChevron;
        private readonly SpriteRenderer _floorReticle;
        private readonly Vector3[] _staticPtsA = new Vector3[StaticPointCount];
        private readonly Vector3[] _staticPtsB = new Vector3[StaticPointCount];

        internal DiveSightlineVfx(
            Transform parent,
            Material additiveMat,
            Material darkBackingMat,
            Material dashedRailMat,
            Material lightningArcMat,
            Material fxAlphaMat,
            Sprite chevronSprite,
            Sprite starburstSprite,
            int sortingLayerId)
        {
            var root = new GameObject("P2_DiveSightlineVfx");
            root.transform.SetParent(parent, false);

            Material backingMat = darkBackingMat != null ? darkBackingMat : additiveMat;
            Material railMat = dashedRailMat != null ? dashedRailMat : additiveMat;
            Material arcMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            Material spriteMat = fxAlphaMat != null ? fxAlphaMat : additiveMat;

            _plumbBacking = CombatBurstVfxPool.CreateLine(root.transform, "P2_DivePlumbBacking", backingMat, sortingLayerId, 13, 2);
            _plumbLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_DivePlumbLine", additiveMat, sortingLayerId, 14, 2);
            _railLeft = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveRailLeft", railMat, sortingLayerId, 15, 2);
            _railRight = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveRailRight", railMat, sortingLayerId, 15, 2);
            _railLeft.textureMode = dashedRailMat != null ? LineTextureMode.Tile : LineTextureMode.Stretch;
            _railRight.textureMode = dashedRailMat != null ? LineTextureMode.Tile : LineTextureMode.Stretch;
            _wakeBacking = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveWakeBacking", backingMat, sortingLayerId, 15, 2);
            _wakeCore = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveWakeCore", arcMat, sortingLayerId, 17, 2);
            _wakeCore.textureMode = LineTextureMode.Stretch;
            _floorStaticA = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveFloorStaticA", arcMat, sortingLayerId, 16, StaticPointCount);
            _floorStaticB = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveFloorStaticB", arcMat, sortingLayerId, 17, StaticPointCount);

            Sprite chev = chevronSprite != null ? chevronSprite : Phase2VfxProceduralSprites.TelegraphChevron;
            Sprite star = starburstSprite != null ? starburstSprite : Phase2VfxProceduralSprites.TelegraphStarburst;
            _zenithChevron = CombatBurstVfxPool.CreateSprite(root.transform, "P2_DiveChevron", chev, spriteMat, sortingLayerId, 18);
            _floorReticle = CombatBurstVfxPool.CreateSprite(root.transform, "P2_DiveFloorReticle", star, spriteMat, sortingLayerId, 16);
        }

        internal void ApplyAssets(
            Material additiveMat,
            Material darkBackingMat,
            Material dashedRailMat,
            Material lightningArcMat,
            Material fxAlphaMat,
            Sprite chevronSprite,
            Sprite starburstSprite)
        {
            Material backingMat = darkBackingMat != null ? darkBackingMat : additiveMat;
            Material railMat = dashedRailMat != null ? dashedRailMat : additiveMat;
            Material arcMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            Material spriteMat = fxAlphaMat != null ? fxAlphaMat : additiveMat;

            if (_plumbBacking != null && backingMat != null) _plumbBacking.sharedMaterial = backingMat;
            if (_plumbLine != null && additiveMat != null) _plumbLine.sharedMaterial = additiveMat;
            if (_railLeft != null)
            {
                if (railMat != null) _railLeft.sharedMaterial = railMat;
                _railLeft.textureMode = dashedRailMat != null ? LineTextureMode.Tile : LineTextureMode.Stretch;
            }

            if (_railRight != null)
            {
                if (railMat != null) _railRight.sharedMaterial = railMat;
                _railRight.textureMode = dashedRailMat != null ? LineTextureMode.Tile : LineTextureMode.Stretch;
            }

            if (_wakeBacking != null && backingMat != null) _wakeBacking.sharedMaterial = backingMat;
            if (_wakeCore != null && arcMat != null)
            {
                _wakeCore.sharedMaterial = arcMat;
                _wakeCore.textureMode = LineTextureMode.Stretch;
            }

            if (_floorStaticA != null && arcMat != null) _floorStaticA.sharedMaterial = arcMat;
            if (_floorStaticB != null && arcMat != null) _floorStaticB.sharedMaterial = arcMat;

            if (_zenithChevron != null)
            {
                if (chevronSprite != null) _zenithChevron.sprite = chevronSprite;
                if (spriteMat != null) _zenithChevron.sharedMaterial = spriteMat;
            }

            if (_floorReticle != null)
            {
                if (starburstSprite != null) _floorReticle.sprite = starburstSprite;
                if (spriteMat != null) _floorReticle.sharedMaterial = spriteMat;
            }
        }

        internal void UpdateTelegraph(Vector2 bossPos, float targetX, float floorY, float impactWidth, float progress01)
        {
            UpdateTelegraph(bossPos, targetX, floorY, impactWidth, progress01, isLocked: false);
        }

        internal void UpdateTelegraph(Vector2 bossPos, float targetX, float floorY, float impactWidth, float progress01, bool isLocked)
        {
            // Pure diegetic telegraph: keep all vertical rails, plumb lines, zenith chevron, and giant floor reticle OFF.
            if (_plumbBacking != null) _plumbBacking.enabled = false;
            if (_plumbLine != null) _plumbLine.enabled = false;
            if (_railLeft != null) _railLeft.enabled = false;
            if (_railRight != null) _railRight.enabled = false;
            if (_zenithChevron != null) _zenithChevron.enabled = false;
            if (_floorReticle != null) _floorReticle.enabled = false;
            if (_wakeCore != null) _wakeCore.enabled = false;
            if (_wakeBacking != null) _wakeBacking.enabled = false;

            float p = Mathf.Clamp01(progress01);
            bool showStatic = isLocked || p >= 0.55f;
            if (!showStatic)
            {
                if (_floorStaticA != null) _floorStaticA.enabled = false;
                if (_floorStaticB != null) _floorStaticB.enabled = false;
                return;
            }

            float lockFrac = Mathf.Clamp01((p - 0.55f) / 0.45f);
            float intensity = isLocked ? Mathf.Max(0.55f, lockFrac) : lockFrac;
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
            float halfSpan = Mathf.Lerp(0.14f, MaxFloorStaticHalfSpan, intensity);
            float phaseSign = ((int)(p * 18f) & 1) == 0 ? 1f : -1f;

            for (int i = 0; i < StaticPointCount; i++)
            {
                float f = (float)i / (StaticPointCount - 1);
                float x = Mathf.Lerp(targetX - halfSpan, targetX + halfSpan, f);
                float env = Mathf.Sin(f * Mathf.PI);
                float jagA = (i == 0 || i == StaticPointCount - 1) ? 0f : ((i % 2 == 0 ? 0.10f : -0.05f) * phaseSign * env);
                float jagB = (i == 0 || i == StaticPointCount - 1) ? 0f : ((i % 2 == 0 ? -0.06f : 0.14f) * phaseSign * env);
                _staticPtsA[i] = new Vector3(x, floorY + 0.07f + Mathf.Max(0f, jagA + 0.05f * env), 0f);
                _staticPtsB[i] = new Vector3(
                    Mathf.Lerp(targetX - halfSpan * 0.72f, targetX + halfSpan * 0.72f, f),
                    floorY + 0.05f + Mathf.Max(0f, 0.16f * env + jagB),
                    0f);
            }

            if (_floorStaticA != null)
            {
                _floorStaticA.SetPositions(_staticPtsA);
                _floorStaticA.startWidth = Mathf.Lerp(0.035f, 0.075f, intensity);
                _floorStaticA.endWidth = Mathf.Lerp(0.035f, 0.075f, intensity);
                _floorStaticA.startColor = new Color(1.0f, 0.90f, 0.56f, Mathf.Lerp(0.45f, 0.92f, intensity) * glare);
                _floorStaticA.endColor = new Color(0.92f, 0.24f, 0.28f, Mathf.Lerp(0.45f, 0.92f, intensity) * glare);
                _floorStaticA.enabled = true;
            }

            if (_floorStaticB != null)
            {
                _floorStaticB.SetPositions(_staticPtsB);
                _floorStaticB.startWidth = Mathf.Lerp(0.025f, 0.055f, intensity);
                _floorStaticB.endWidth = Mathf.Lerp(0.025f, 0.055f, intensity);
                _floorStaticB.startColor = new Color(1.0f, 0.97f, 0.84f, Mathf.Lerp(0.35f, 0.85f, intensity) * glare);
                _floorStaticB.endColor = new Color(1.0f, 0.76f, 0.34f, Mathf.Lerp(0.35f, 0.85f, intensity) * glare);
                _floorStaticB.enabled = true;
            }
        }

        internal void UpdatePlungeWake(float targetX, float startY, float currentY)
        {
            if (_plumbBacking != null) _plumbBacking.enabled = false;
            if (_plumbLine != null) _plumbLine.enabled = false;
            if (_railLeft != null) _railLeft.enabled = false;
            if (_railRight != null) _railRight.enabled = false;
            if (_zenithChevron != null) _zenithChevron.enabled = false;
            if (_floorReticle != null) _floorReticle.enabled = false;
            if (_floorStaticA != null) _floorStaticA.enabled = false;
            if (_floorStaticB != null) _floorStaticB.enabled = false;

            float topY = Mathf.Max(startY, currentY + 0.4f);
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_wakeBacking != null)
            {
                _wakeBacking.SetPosition(0, new Vector3(targetX, topY, 0f));
                _wakeBacking.SetPosition(1, new Vector3(targetX, currentY, 0f));
                _wakeBacking.startWidth = 0.16f;
                _wakeBacking.endWidth = 0.85f;
                Color backing = DarkBackingColor;
                backing.a *= 0.78f * glare;
                _wakeBacking.startColor = new Color(backing.r, backing.g, backing.b, 0.08f);
                _wakeBacking.endColor = backing;
                _wakeBacking.enabled = true;
            }

            if (_wakeCore != null)
            {
                _wakeCore.SetPosition(0, new Vector3(targetX, topY, 0f));
                _wakeCore.SetPosition(1, new Vector3(targetX, currentY, 0f));
                _wakeCore.startWidth = 0.24f;
                _wakeCore.endWidth = 1.10f;
                _wakeCore.startColor = new Color(1.0f, 0.85f, 0.46f, 0.18f);
                _wakeCore.endColor = new Color(1.0f, 0.96f, 0.84f, 0.96f * glare);
                _wakeCore.enabled = true;
            }
        }

        internal void Hide()
        {
            if (_plumbBacking != null) _plumbBacking.enabled = false;
            if (_plumbLine != null) _plumbLine.enabled = false;
            if (_railLeft != null) _railLeft.enabled = false;
            if (_railRight != null) _railRight.enabled = false;
            if (_wakeBacking != null) _wakeBacking.enabled = false;
            if (_wakeCore != null) _wakeCore.enabled = false;
            if (_floorStaticA != null) _floorStaticA.enabled = false;
            if (_floorStaticB != null) _floorStaticB.enabled = false;
            if (_zenithChevron != null) _zenithChevron.enabled = false;
            if (_floorReticle != null) _floorReticle.enabled = false;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC diegetic weapon-tip charge flare + sparks (zero long dash lane rails)
    /// and StormLightningArc2D high-speed dash wake for P2VoltaicLanceState.
    /// </summary>
    internal sealed class LanceSightlineVfx
    {
        private const int ChargeSparkCount = 3;
        private static readonly Color DarkBackingColor = new Color32(7, 4, 12, 224);

        private readonly LineRenderer _railBacking;
        private readonly LineRenderer _railDashed;
        private readonly LineRenderer _dashArcWake;
        private readonly LineRenderer[] _chargeSparks = new LineRenderer[ChargeSparkCount];
        private readonly SpriteRenderer _originFlare;

        private bool _hasDashedRailMat;

        internal LanceSightlineVfx(
            Transform parent,
            Material additiveMat,
            Material darkBackingMat,
            Material dashedRailMat,
            Material lightningArcMat,
            Material fxAlphaMat,
            Sprite chevronSprite,
            Sprite starburstSprite,
            int sortingLayerId)
        {
            var root = new GameObject("P2_LanceSightlineVfx");
            root.transform.SetParent(parent, false);

            Material backingMat = darkBackingMat != null ? darkBackingMat : additiveMat;
            Material railMat = dashedRailMat != null ? dashedRailMat : additiveMat;
            Material arcMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            Material spriteMat = fxAlphaMat != null ? fxAlphaMat : additiveMat;
            _hasDashedRailMat = dashedRailMat != null;

            _railBacking = CombatBurstVfxPool.CreateLine(root.transform, "P2_LanceRailBacking", backingMat, sortingLayerId, 14, 2);
            _railDashed = CombatBurstVfxPool.CreateLine(root.transform, "P2_LanceRailDashed", railMat, sortingLayerId, 16, 2);
            _railDashed.textureMode = _hasDashedRailMat ? LineTextureMode.Tile : LineTextureMode.Stretch;
            _dashArcWake = CombatBurstVfxPool.CreateLine(root.transform, "P2_LanceDashArcWake", arcMat, sortingLayerId, 17, 2);
            _dashArcWake.textureMode = LineTextureMode.Stretch;

            for (int i = 0; i < ChargeSparkCount; i++)
            {
                _chargeSparks[i] = CombatBurstVfxPool.CreateLine(root.transform, $"P2_LanceTipSpark_{i}", arcMat, sortingLayerId, 19, 2);
            }

            Sprite flare = starburstSprite != null ? starburstSprite : Phase2VfxProceduralSprites.TelegraphStarburst;
            _originFlare = CombatBurstVfxPool.CreateSprite(root.transform, "P2_LanceOriginFlare", flare, spriteMat, sortingLayerId, 18);
        }

        internal void ApplyAssets(
            Material additiveMat,
            Material darkBackingMat,
            Material dashedRailMat,
            Material lightningArcMat,
            Material fxAlphaMat,
            Sprite chevronSprite,
            Sprite starburstSprite)
        {
            Material backingMat = darkBackingMat != null ? darkBackingMat : additiveMat;
            Material railMat = dashedRailMat != null ? dashedRailMat : additiveMat;
            Material arcMat = lightningArcMat != null ? lightningArcMat : additiveMat;
            Material spriteMat = fxAlphaMat != null ? fxAlphaMat : additiveMat;
            _hasDashedRailMat = dashedRailMat != null;

            if (_railBacking != null && backingMat != null) _railBacking.sharedMaterial = backingMat;
            if (_railDashed != null)
            {
                if (railMat != null) _railDashed.sharedMaterial = railMat;
                _railDashed.textureMode = _hasDashedRailMat ? LineTextureMode.Tile : LineTextureMode.Stretch;
            }

            if (_dashArcWake != null && arcMat != null)
            {
                _dashArcWake.sharedMaterial = arcMat;
                _dashArcWake.textureMode = LineTextureMode.Stretch;
            }

            for (int i = 0; i < ChargeSparkCount; i++)
            {
                if (_chargeSparks[i] != null && arcMat != null)
                {
                    _chargeSparks[i].sharedMaterial = arcMat;
                }
            }

            if (_originFlare != null)
            {
                if (starburstSprite != null) _originFlare.sprite = starburstSprite;
                if (spriteMat != null) _originFlare.sharedMaterial = spriteMat;
            }
        }

        internal void UpdateTelegraph(Vector2 origin, Vector2 dir, float length, bool locked, float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
            Vector2 aimDir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            Vector2 tipPos = origin + aimDir * 0.72f;

            // Pure diegetic telegraph: NO 13.5u painted dash lane rail!
            if (_railBacking != null) _railBacking.enabled = false;
            if (_railDashed != null) _railDashed.enabled = false;
            if (_dashArcWake != null) _dashArcWake.enabled = false;

            if (_originFlare != null)
            {
                _originFlare.transform.position = new Vector3(tipPos.x, tipPos.y, 0f);
                _originFlare.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg + p * 45f);
                float size = locked ? 1.55f : Mathf.Lerp(0.65f, 1.25f, p);
                CombatBurstVfxPool.ApplySpriteScale(_originFlare, size, size);
                _originFlare.color = locked
                    ? new Color(1.0f, 0.95f, 0.68f, 0.96f * glare)
                    : new Color(0.98f, 0.36f, 0.24f, Mathf.Lerp(0.45f, 0.84f, p) * glare);
                _originFlare.enabled = true;
            }

            float baseAngle = Mathf.Atan2(aimDir.y, aimDir.x);
            for (int i = 0; i < ChargeSparkCount; i++)
            {
                LineRenderer sp = _chargeSparks[i];
                if (sp == null) continue;
                float spread = (i - 1) * (locked ? 0.42f : 0.68f) + Mathf.Sin(p * 16f + i * 2.1f) * 0.14f;
                float ang = baseAngle + spread;
                Vector2 sDir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float len = (locked ? 0.78f : Mathf.Lerp(0.28f, 0.62f, p)) * (i == 1 ? 1.15f : 0.82f);
                sp.SetPosition(0, new Vector3(tipPos.x, tipPos.y, 0f));
                sp.SetPosition(1, new Vector3(tipPos.x + sDir.x * len, tipPos.y + sDir.y * len, 0f));
                sp.startWidth = locked ? 0.11f : Mathf.Lerp(0.05f, 0.085f, p);
                sp.endWidth = 0.015f;
                sp.startColor = locked
                    ? new Color(1.0f, 0.98f, 0.86f, 0.96f * glare)
                    : new Color(1.0f, 0.80f, 0.38f, Mathf.Lerp(0.45f, 0.86f, p) * glare);
                sp.endColor = new Color(0.92f, 0.22f, 0.26f, 0f);
                sp.enabled = true;
            }
        }

        internal void UpdateDashWake(Vector2 startPos, Vector2 currentPos)
        {
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_railDashed != null) _railDashed.enabled = false;
            if (_originFlare != null) _originFlare.enabled = false;
            for (int i = 0; i < ChargeSparkCount; i++)
            {
                if (_chargeSparks[i] != null) _chargeSparks[i].enabled = false;
            }

            if (_railBacking != null)
            {
                _railBacking.SetPosition(0, new Vector3(startPos.x, startPos.y, 0f));
                _railBacking.SetPosition(1, new Vector3(currentPos.x, currentPos.y, 0f));
                _railBacking.startWidth = 0.20f;
                _railBacking.endWidth = 0.96f;
                Color backing = DarkBackingColor;
                _railBacking.startColor = new Color(backing.r, backing.g, backing.b, 0.12f);
                _railBacking.endColor = new Color(backing.r, backing.g, backing.b, 0.86f * glare);
                _railBacking.enabled = true;
            }

            if (_dashArcWake != null)
            {
                _dashArcWake.SetPosition(0, new Vector3(startPos.x, startPos.y, 0f));
                _dashArcWake.SetPosition(1, new Vector3(currentPos.x, currentPos.y, 0f));
                _dashArcWake.startWidth = 0.28f;
                _dashArcWake.endWidth = 1.30f;
                _dashArcWake.startColor = new Color(1.0f, 0.86f, 0.46f, 0.20f);
                _dashArcWake.endColor = new Color(1.0f, 0.97f, 0.86f, 0.98f * glare);
                _dashArcWake.enabled = true;
            }
        }

        internal void Hide()
        {
            if (_railBacking != null) _railBacking.enabled = false;
            if (_railDashed != null) _railDashed.enabled = false;
            if (_dashArcWake != null) _dashArcWake.enabled = false;
            if (_originFlare != null) _originFlare.enabled = false;
            for (int i = 0; i < ChargeSparkCount; i++)
            {
                if (_chargeSparks[i] != null) _chargeSparks[i].enabled = false;
            }
        }
    }
}
