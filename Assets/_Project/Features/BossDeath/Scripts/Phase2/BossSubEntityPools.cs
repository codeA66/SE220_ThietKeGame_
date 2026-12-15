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

        internal event Action RecallingAll;
        internal CrossReturnWire ReturnCue { get; private set; }
        internal CombatBurstVfxPool BurstVfx { get; private set; }
        internal EclipseFloorSweepVfx FloorSweepVfx { get; private set; }
        internal DiveSightlineVfx DiveVfx { get; private set; }
        internal LanceSightlineVfx LanceVfx { get; private set; }
        private Material _sharedAdditiveMaterial;
        private int _vfxSortingLayerId;
        private bool _vfxSortingResolved;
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
            Phase2VfxProceduralSprites.WarmAll();
            ResolveSharedVfxStyle();
            EnsurePresentationHelpers();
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
            _vfxSortingResolved = false;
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

        private void BindLightningPillar(SkyLightningPillarEntity pillar, Action<SkyLightningPillarEntity> release)
        {
            pillar.SetPoolRelease(release);
            ResolveSharedVfxStyle();
            if (_sharedAdditiveMaterial != null)
            {
                pillar.SetSharedAdditiveMaterial(_sharedAdditiveMaterial);
            }
        }

        private void BindEclipseBlade(EclipseBladeProjectile blade, Action<EclipseBladeProjectile> release)
        {
            blade.SetPoolRelease(release);
            blade.SetPoolsPresentation(this);
            var style = blade.GetComponent<SpriteRenderer>();
            if (style == null) return;
            ReturnCue ??= new CrossReturnWire(_poolRoot, style, true);
            blade.PrewarmReturnWire(style);
        }

        internal Material ResolveSharedVfxStyle()
        {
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
            EnsurePoolRoot(null);
            ResolveSharedVfxStyle();
            BurstVfx ??= new CombatBurstVfxPool(_poolRoot, _sharedAdditiveMaterial, _vfxSortingLayerId);
            FloorSweepVfx ??= new EclipseFloorSweepVfx(_poolRoot, _sharedAdditiveMaterial, _vfxSortingLayerId);
            DiveVfx ??= new DiveSightlineVfx(_poolRoot, _sharedAdditiveMaterial, _vfxSortingLayerId);
            LanceVfx ??= new LanceSightlineVfx(_poolRoot, _sharedAdditiveMaterial, _vfxSortingLayerId);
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

    internal static class Phase2VfxProceduralSprites
    {
        private static Sprite _softGlow;
        private static Sprite _softRing;
        private static Sprite _softColumn;
        private static Sprite _crescentBlade;

        internal static Sprite SoftGlow => _softGlow != null ? _softGlow : (_softGlow = BuildSoftGlow());
        internal static Sprite SoftRing => _softRing != null ? _softRing : (_softRing = BuildSoftRing());
        internal static Sprite SoftColumn => _softColumn != null ? _softColumn : (_softColumn = BuildSoftColumn());
        internal static Sprite CrescentBlade => _crescentBlade != null ? _crescentBlade : (_crescentBlade = BuildCrescentBlade());

        internal static void WarmAll()
        {
            _ = SoftGlow;
            _ = SoftRing;
            _ = SoftColumn;
            _ = CrescentBlade;
        }

        private static Sprite BuildSoftGlow()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "P2_ProcSoftGlow",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 2.2f);
                    byte ab = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            sprite.name = "P2_ProcSoftGlow_Spr";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static Sprite BuildSoftRing()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "P2_ProcSoftRing",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 1f)
                    {
                        pixels[y * size + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float band = (r - 0.78f) / 0.095f;
                    float ring = Mathf.Exp(-(band * band));
                    float innerWash = r < 0.84f ? Mathf.Clamp01((r - 0.10f) / 0.74f) * 0.16f : 0f;
                    float outerFade = Mathf.Clamp01((1f - r) / 0.12f);
                    float a = Mathf.Clamp01((ring + innerWash) * outerFade);
                    byte ab = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            sprite.name = "P2_ProcSoftRing_Spr";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static Sprite BuildSoftColumn()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "P2_ProcSoftColumn",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float v = y * inv;
                float bottomFeather = Mathf.Clamp01(v / 0.06f);
                float topFade = v > 0.68f ? Mathf.Clamp01((1f - v) / 0.32f) : 1f;
                float vMask = bottomFeather * topFade;
                for (int x = 0; x < size; x++)
                {
                    float u = x * inv;
                    float hMask = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2.1f);
                    byte ab = (byte)Mathf.RoundToInt(Mathf.Clamp01(hMask * vMask) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            sprite.name = "P2_ProcSoftColumn_Spr";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static Sprite BuildCrescentBlade()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "P2_ProcCrescentBlade",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = y * inv * 2f - 1f;
                float absY = Mathf.Abs(ny);
                float tipMask = Mathf.Clamp01((0.96f - absY) / 0.14f);
                float outerX = 0.88f - 0.86f * ny * ny;
                float innerX = 0.16f - 0.96f * ny * ny;
                for (int x = 0; x < size; x++)
                {
                    float nx = x * inv * 2f - 1f;
                    if (tipMask <= 0f || nx > outerX + 0.08f || nx < innerX - 0.08f)
                    {
                        pixels[y * size + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float leadEdge = Mathf.Clamp01((outerX - nx) / 0.10f + 0.5f);
                    float backEdge = Mathf.Clamp01((nx - innerX) / 0.24f);
                    float edgeBoost = Mathf.Clamp01((nx - innerX) / Mathf.Max(0.08f, outerX - innerX));
                    float alpha = Mathf.Clamp01(leadEdge * backEdge * tipMask * (0.45f + 0.55f * edgeBoost));
                    byte rgb = (byte)Mathf.RoundToInt(Mathf.Lerp(215f, 255f, edgeBoost));
                    byte ab = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * size + x] = new Color32(rgb, rgb, rgb, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            sprite.name = "P2_ProcCrescentBlade_Spr";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC combat impact sparks, muzzle flash, dive slam ring, and Cross-Rend wall-anchor charge flare.
    /// Lives under the pool root (never adds LineRenderers under EclipseBladeProjectile or counts toward PoolLane caps).
    /// </summary>
    internal sealed class CombatBurstVfxPool
    {
        private const int SlotCount = 6;
        private const int SparksPerSlot = 6;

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

        private readonly BurstSlot[] _slots = new BurstSlot[SlotCount];
        private int _nextSlot;

        private readonly SpriteRenderer _wallAnchorGlow;
        private readonly SpriteRenderer _wallAnchorRing;
        private readonly LineRenderer _wallAnchorSpikeUp;
        private readonly LineRenderer _wallAnchorSpikeDown;

        internal CombatBurstVfxPool(Transform parent, Material additiveMat, int sortingLayerId)
        {
            var root = new GameObject("P2_CombatBurstVfx");
            root.transform.SetParent(parent, false);

            for (int i = 0; i < SlotCount; i++)
            {
                var slot = new BurstSlot
                {
                    Sparks = new LineRenderer[SparksPerSlot],
                    SparkDirs = new Vector2[SparksPerSlot],
                    SparkLengths = new float[SparksPerSlot]
                };

                slot.Flash = CreateSprite(root.transform, $"P2_BurstFlash_{i}", Phase2VfxProceduralSprites.SoftGlow, additiveMat, sortingLayerId, 18);
                slot.Ring = CreateSprite(root.transform, $"P2_BurstRing_{i}", Phase2VfxProceduralSprites.SoftRing, additiveMat, sortingLayerId, 19);

                for (int s = 0; s < SparksPerSlot; s++)
                {
                    slot.Sparks[s] = CreateLine(root.transform, $"P2_BurstSpark_{i}_{s}", additiveMat, sortingLayerId, 20, 2);
                }

                _slots[i] = slot;
            }

            _wallAnchorGlow = CreateSprite(root.transform, "P2_WallAnchorGlow", Phase2VfxProceduralSprites.SoftGlow, additiveMat, sortingLayerId, 17);
            _wallAnchorRing = CreateSprite(root.transform, "P2_WallAnchorRing", Phase2VfxProceduralSprites.SoftRing, additiveMat, sortingLayerId, 18);
            _wallAnchorSpikeUp = CreateLine(root.transform, "P2_WallAnchorSpikeUp", additiveMat, sortingLayerId, 19, 2);
            _wallAnchorSpikeDown = CreateLine(root.transform, "P2_WallAnchorSpikeDown", additiveMat, sortingLayerId, 19, 2);
        }

        internal void PlayMuzzleBurst(Vector2 origin, Vector2 direction)
        {
            PlayBurst(
                origin,
                direction.sqrMagnitude > 0.001f ? direction.normalized : Vector2.right,
                new Color(1.0f, 0.96f, 0.84f, 0.90f),
                new Color(0.88f, 0.22f, 0.30f, 0.82f),
                radius: 1.15f,
                duration: 0.16f,
                spreadDeg: 58f,
                aspectY: 0.85f);
        }

        internal void PlayWallImpactBurst(Vector2 hitPos, Vector2 inwardNormal)
        {
            PlayBurst(
                hitPos,
                inwardNormal.sqrMagnitude > 0.001f ? inwardNormal.normalized : Vector2.left,
                new Color(1.0f, 0.92f, 0.68f, 0.92f),
                new Color(0.85f, 0.20f, 0.28f, 0.85f),
                radius: 1.35f,
                duration: 0.22f,
                spreadDeg: 110f,
                aspectY: 1.0f);
        }

        internal void PlayDiveImpactBurst(Vector2 floorPos, float impactWidth)
        {
            PlayBurst(
                new Vector2(floorPos.x, floorPos.y + 0.10f),
                Vector2.up,
                new Color(1.0f, 0.96f, 0.82f, 0.96f),
                new Color(0.88f, 0.22f, 0.26f, 0.92f),
                radius: Mathf.Max(2.4f, impactWidth * 0.96f),
                duration: 0.36f,
                spreadDeg: 160f,
                aspectY: 0.30f);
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

            if (_wallAnchorGlow != null)
            {
                _wallAnchorGlow.transform.position = new Vector3(wallPos.x, wallPos.y, 0f);
                float gScale = Mathf.Lerp(0.75f, 1.65f, p);
                _wallAnchorGlow.transform.localScale = new Vector3(gScale * 0.80f, gScale * 1.15f, 1f);
                _wallAnchorGlow.color = new Color(0.92f, 0.28f, 0.32f, Mathf.Lerp(0.14f, 0.36f, p) * glare);
                _wallAnchorGlow.enabled = true;
            }

            if (_wallAnchorRing != null)
            {
                _wallAnchorRing.transform.position = new Vector3(wallPos.x, wallPos.y, 0f);
                float rScale = Mathf.Lerp(1.35f, 0.52f, p);
                _wallAnchorRing.transform.localScale = new Vector3(rScale * 0.55f, rScale * 1.25f, 1f);
                _wallAnchorRing.color = new Color(1.0f, 0.82f, 0.42f, Mathf.Lerp(0.32f, 0.84f, p) * glare);
                _wallAnchorRing.enabled = true;
            }

            float spikeLen = Mathf.Lerp(0.35f, 0.95f, p);
            UpdateAnchorSpike(_wallAnchorSpikeUp, wallPos, new Vector2(inwardDir * 0.55f, 0.82f).normalized, spikeLen, p, glare);
            UpdateAnchorSpike(_wallAnchorSpikeDown, wallPos, new Vector2(inwardDir * 0.55f, -0.82f).normalized, spikeLen, p, glare);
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
        }

        internal void HideAll()
        {
            for (int i = 0; i < SlotCount; i++)
            {
                DisableSlot(_slots[i]);
            }

            HideWallAnchorCharge();
        }

        private static void UpdateAnchorSpike(LineRenderer lr, Vector2 origin, Vector2 dir, float len, float p, float glare)
        {
            if (lr == null) return;
            lr.SetPosition(0, new Vector3(origin.x, origin.y, 0f));
            lr.SetPosition(1, new Vector3(origin.x + dir.x * len, origin.y + dir.y * len, 0f));
            lr.startWidth = Mathf.Lerp(0.05f, 0.11f, p);
            lr.endWidth = 0.015f;
            lr.startColor = new Color(1.0f, 0.94f, 0.72f, Mathf.Lerp(0.35f, 0.90f, p) * glare);
            lr.endColor = new Color(0.88f, 0.22f, 0.28f, 0f);
            lr.enabled = true;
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
                slot.Flash.transform.localScale = new Vector3(fSize, fSize * slot.AspectY, 1f);
                Color c = slot.CoreColor;
                c.a = Mathf.Min(0.38f, c.a * 0.42f) * decay * glare;
                slot.Flash.color = c;
                slot.Flash.enabled = c.a > 0.01f;
            }

            if (slot.Ring != null)
            {
                slot.Ring.transform.position = new Vector3(slot.Origin.x, slot.Origin.y, 0f);
                float rSize = slot.Radius * Mathf.Lerp(0.45f, 2.05f, expand);
                slot.Ring.transform.localScale = new Vector3(rSize, rSize * slot.AspectY, 1f);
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
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.positionCount = count;
            lr.enabled = false;
            return lr;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC horizontal plasma floor wave visual for Eclipse Judgement Beat 2 (FloorY..FloorY+2.5u).
    /// Renders feathered additive crimson-gold plasma haze + 3 crackling jagged horizontal lightning arcs + FloorY skim sparks.
    /// Zero hard progress-bar boxes; preserves Hero silhouette legibility cleanly.
    /// </summary>
    internal sealed class EclipseFloorSweepVfx
    {
        private const int WavePointCount = 18;
        private const int SkimSparkCount = 4;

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

        private readonly SpriteRenderer _bandGlow;
        private readonly SpriteRenderer _floorSkimGlow;
        private readonly LineRenderer _topBoundLine;
        private readonly LineRenderer _floorScorchLine;
        private readonly LineRenderer _coreBeamLine;
        private readonly LineRenderer _coronaBeamLine;
        private readonly LineRenderer _crestArcUpper;
        private readonly LineRenderer _crestArcLower;
        private readonly LineRenderer[] _skimSparks = new LineRenderer[SkimSparkCount];
        private readonly Vector3[] _corePts = new Vector3[WavePointCount];
        private readonly Vector3[] _upperPts = new Vector3[WavePointCount];
        private readonly Vector3[] _lowerPts = new Vector3[WavePointCount];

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

        internal EclipseFloorSweepVfx(Transform parent, Material additiveMat, int sortingLayerId)
        {
            var root = new GameObject("P2_EclipseFloorSweepVfx");
            root.transform.SetParent(parent, false);

            _bandGlow = CombatBurstVfxPool.CreateSprite(root.transform, "P2_FloorSweepBand", Phase2VfxProceduralSprites.SoftGlow, additiveMat, sortingLayerId, 13);
            _floorSkimGlow = CombatBurstVfxPool.CreateSprite(root.transform, "P2_FloorSweepSkimGlow", Phase2VfxProceduralSprites.SoftGlow, additiveMat, sortingLayerId, 14);
            _topBoundLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepTopEdge", additiveMat, sortingLayerId, 15, 2);
            _floorScorchLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepFloorSeam", additiveMat, sortingLayerId, 15, WavePointCount);
            _coronaBeamLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCorona", additiveMat, sortingLayerId, 16, WavePointCount);
            _crestArcUpper = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCrestUp", additiveMat, sortingLayerId, 17, WavePointCount);
            _crestArcLower = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCrestLow", additiveMat, sortingLayerId, 17, WavePointCount);
            _coreBeamLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_FloorSweepCore", additiveMat, sortingLayerId, 18, WavePointCount);

            for (int i = 0; i < SkimSparkCount; i++)
            {
                _skimSparks[i] = CombatBurstVfxPool.CreateLine(root.transform, $"P2_FloorSkimSpark_{i}", additiveMat, sortingLayerId, 19, 2);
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
            if (_bandGlow != null) _bandGlow.enabled = false;
            if (_floorSkimGlow != null) _floorSkimGlow.enabled = false;
            if (_topBoundLine != null) _topBoundLine.enabled = false;
            if (_floorScorchLine != null) _floorScorchLine.enabled = false;
            if (_coronaBeamLine != null) _coronaBeamLine.enabled = false;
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
            float[] jagA = useAlt ? JaggedOffsetsB : JaggedOffsetsA;
            float[] jagB = useAlt ? JaggedOffsetsA : JaggedOffsetsB;
            float midY = _floorY + _height * 0.46f;
            float upperY = _floorY + _height * 0.80f;
            float lowerY = _floorY + _height * 0.16f;

            for (int i = 0; i < WavePointCount; i++)
            {
                float u = (float)i / (WavePointCount - 1);
                float x = Mathf.Lerp(_leftX, _rightX, u);
                float env = Mathf.Sin(u * Mathf.PI);
                float centerCrest = env * 0.18f;
                _corePts[i] = new Vector3(x, midY + centerCrest + jagA[i] * 0.95f, 0f);
                _upperPts[i] = new Vector3(x, Mathf.Min(_floorY + _height, upperY + centerCrest + jagB[i] * 1.15f), 0f);
                _lowerPts[i] = new Vector3(x, Mathf.Max(_floorY + 0.08f, lowerY + jagB[i] * 0.72f), 0f);
            }

            if (_coreBeamLine != null) _coreBeamLine.SetPositions(_corePts);
            if (_coronaBeamLine != null) _coronaBeamLine.SetPositions(_corePts);
            if (_crestArcUpper != null) _crestArcUpper.SetPositions(_upperPts);
            if (_crestArcLower != null) _crestArcLower.SetPositions(_lowerPts);
            if (_floorScorchLine != null) _floorScorchLine.SetPositions(_lowerPts);
        }

        private void ApplyTelegraph(float t)
        {
            float span = Mathf.Max(2f, _rightX - _leftX);
            float centerX = (_leftX + _rightX) * 0.5f;
            // Strictly 2.0 Hz smooth breathing (WCAG <= 3 Hz)
            float pulse = 0.82f + 0.18f * Mathf.Sin(_elapsed * (Mathf.PI * 4.0f));
            float ramp = Mathf.Lerp(0.45f, 1.0f, t) * pulse;
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_bandGlow != null)
            {
                _bandGlow.transform.position = new Vector3(centerX, _floorY + _height * 0.45f, 0f);
                _bandGlow.transform.rotation = Quaternion.identity;
                _bandGlow.transform.localScale = new Vector3(span * 1.06f, _height * 1.10f, 1f);
                _bandGlow.color = new Color(0.86f, 0.22f, 0.28f, Mathf.Lerp(0.06f, 0.16f, t) * pulse * glare);
                _bandGlow.enabled = true;
            }

            if (_floorSkimGlow != null)
            {
                _floorSkimGlow.transform.position = new Vector3(centerX, _floorY + 0.28f, 0f);
                _floorSkimGlow.transform.rotation = Quaternion.identity;
                _floorSkimGlow.transform.localScale = new Vector3(span * 1.04f, 0.95f, 1f);
                _floorSkimGlow.color = new Color(1.0f, 0.68f, 0.28f, Mathf.Lerp(0.10f, 0.24f, t) * pulse * glare);
                _floorSkimGlow.enabled = true;
            }

            // Thin height-boundary warning wire + floor-skim crackle guide (no boxy progress bar)
            SetHorizontalLine(_topBoundLine, _leftX, _rightX, _floorY + _height, Mathf.Lerp(0.045f, 0.085f, t),
                new Color(0.95f, 0.26f, 0.28f, 0.56f * ramp), new Color(1.0f, 0.72f, 0.34f, 0.56f * ramp));

            for (int i = 0; i < WavePointCount; i++)
            {
                float u = (float)i / (WavePointCount - 1);
                float x = Mathf.Lerp(_leftX, _rightX, u);
                float jag = JaggedOffsetsA[i] * Mathf.Lerp(0.18f, 0.42f, t);
                _lowerPts[i] = new Vector3(x, Mathf.Max(_floorY + 0.08f, _floorY + 0.22f + jag), 0f);
            }

            if (_floorScorchLine != null)
            {
                _floorScorchLine.SetPositions(_lowerPts);
                _floorScorchLine.startWidth = Mathf.Lerp(0.06f, 0.12f, t);
                _floorScorchLine.endWidth = Mathf.Lerp(0.06f, 0.12f, t);
                _floorScorchLine.startColor = new Color(1.0f, 0.78f, 0.36f, 0.80f * ramp);
                _floorScorchLine.endColor = new Color(0.92f, 0.24f, 0.28f, 0.80f * ramp);
                _floorScorchLine.enabled = true;
            }

            if (_coreBeamLine != null) _coreBeamLine.enabled = false;
            if (_coronaBeamLine != null) _coronaBeamLine.enabled = false;
            if (_crestArcUpper != null) _crestArcUpper.enabled = false;
            if (_crestArcLower != null) _crestArcLower.enabled = false;
            for (int i = 0; i < SkimSparkCount; i++)
            {
                if (_skimSparks[i] != null) _skimSparks[i].enabled = false;
            }
        }

        private void ApplySweep(float t)
        {
            float decay = (1f - t) * (1f - t);
            float expand = 1f - decay;
            float span = Mathf.Max(2f, _rightX - _leftX);
            float centerX = (_leftX + _rightX) * 0.5f;
            float flashScale = Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale);
            float coreAlpha = decay * Mathf.Lerp(0.55f, 1f, flashScale);
            float glareAlpha = decay * flashScale;

            // Hide straight top guide line so sweep reads as pure organic plasma energy with zero box outline
            if (_topBoundLine != null) _topBoundLine.enabled = false;
            if (_floorScorchLine != null) _floorScorchLine.enabled = false;

            if (_bandGlow != null)
            {
                _bandGlow.transform.position = new Vector3(centerX, _floorY + _height * 0.50f, 0f);
                _bandGlow.transform.rotation = Quaternion.identity;
                _bandGlow.transform.localScale = new Vector3(span * 1.08f, _height * 1.18f, 1f);
                _bandGlow.color = new Color(0.88f, 0.22f, 0.26f, 0.22f * glareAlpha);
                _bandGlow.enabled = glareAlpha > 0.01f;
            }

            if (_floorSkimGlow != null)
            {
                _floorSkimGlow.transform.position = new Vector3(centerX, _floorY + 0.34f, 0f);
                _floorSkimGlow.transform.rotation = Quaternion.identity;
                _floorSkimGlow.transform.localScale = new Vector3(span * 1.06f, 1.25f, 1f);
                _floorSkimGlow.color = new Color(1.0f, 0.66f, 0.26f, 0.28f * glareAlpha);
                _floorSkimGlow.enabled = glareAlpha > 0.01f;
            }

            // Jagged crimson-gold corona following the central crackling arc (NOT a flat bar!)
            if (_coronaBeamLine != null)
            {
                _coronaBeamLine.startWidth = Mathf.Lerp(0.14f, 0.56f, decay);
                _coronaBeamLine.endWidth = Mathf.Lerp(0.14f, 0.56f, decay);
                _coronaBeamLine.startColor = new Color(0.84f, 0.18f, 0.26f, 0.48f * glareAlpha);
                _coronaBeamLine.endColor = new Color(0.88f, 0.58f, 0.24f, 0.48f * glareAlpha);
                _coronaBeamLine.enabled = glareAlpha > 0.01f;
            }

            // Razor-sharp white-gold crackling core bolt
            if (_coreBeamLine != null)
            {
                _coreBeamLine.startWidth = Mathf.Lerp(0.04f, 0.17f, decay);
                _coreBeamLine.endWidth = Mathf.Lerp(0.04f, 0.17f, decay);
                _coreBeamLine.startColor = new Color(1.0f, 0.98f, 0.90f, 0.96f * coreAlpha);
                _coreBeamLine.endColor = new Color(1.0f, 0.82f, 0.40f, 0.96f * coreAlpha);
                _coreBeamLine.enabled = coreAlpha > 0.01f;
            }

            // Upper & lower jagged crackling plasma crest arcs
            ApplyWaveLine(_crestArcUpper, Mathf.Lerp(0.025f, 0.12f, decay),
                new Color(1.0f, 0.86f, 0.44f, 0.86f * coreAlpha),
                new Color(0.86f, 0.20f, 0.28f, 0.78f * coreAlpha));
            ApplyWaveLine(_crestArcLower, Mathf.Lerp(0.03f, 0.13f, decay),
                new Color(1.0f, 0.95f, 0.80f, 0.90f * coreAlpha),
                new Color(0.92f, 0.30f, 0.26f, 0.82f * coreAlpha));

            // Grounded FloorY skim sparks kicking up along the floor sweep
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
                sp.startWidth = 0.02f;
                sp.endWidth = Mathf.Lerp(0.10f, 0.025f, expand);
                sp.startColor = new Color(0.88f, 0.22f, 0.26f, 0f);
                sp.endColor = new Color(1.0f, 0.94f, 0.74f, 0.92f * coreAlpha);
                sp.enabled = coreAlpha > 0.02f;
            }
        }

        private static void SetHorizontalLine(LineRenderer lr, float x0, float x1, float y, float width, Color startCol, Color endCol)
        {
            if (lr == null) return;
            lr.SetPosition(0, new Vector3(x0, y, 0f));
            lr.SetPosition(1, new Vector3(x1, y, 0f));
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = startCol;
            lr.endColor = endCol;
            lr.enabled = startCol.a > 0.01f || endCol.a > 0.01f;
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
    /// Prewarmed zero-GC vertical plumb sightline, grounded floor reticle, and downward plunge wake for P2GuillotineDiveState.
    /// </summary>
    internal sealed class DiveSightlineVfx
    {
        private readonly LineRenderer _plumbLine;
        private readonly LineRenderer _wakeCore;
        private readonly LineRenderer _wakeCorona;
        private readonly SpriteRenderer _floorReticle;

        internal DiveSightlineVfx(Transform parent, Material additiveMat, int sortingLayerId)
        {
            var root = new GameObject("P2_DiveSightlineVfx");
            root.transform.SetParent(parent, false);

            _plumbLine = CombatBurstVfxPool.CreateLine(root.transform, "P2_DivePlumbLine", additiveMat, sortingLayerId, 14, 2);
            _wakeCorona = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveWakeCorona", additiveMat, sortingLayerId, 15, 2);
            _wakeCore = CombatBurstVfxPool.CreateLine(root.transform, "P2_DiveWakeCore", additiveMat, sortingLayerId, 17, 2);
            _floorReticle = CombatBurstVfxPool.CreateSprite(root.transform, "P2_DiveFloorReticle", Phase2VfxProceduralSprites.SoftRing, additiveMat, sortingLayerId, 15);
        }

        internal void UpdateTelegraph(Vector2 bossPos, float targetX, float floorY, float impactWidth, float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_plumbLine != null)
            {
                _plumbLine.SetPosition(0, new Vector3(targetX, Mathf.Max(floorY + 2.0f, bossPos.y), 0f));
                _plumbLine.SetPosition(1, new Vector3(targetX, floorY + 0.06f, 0f));
                _plumbLine.startWidth = Mathf.Lerp(0.05f, 0.10f, p);
                _plumbLine.endWidth = Mathf.Lerp(0.08f, 0.16f, p);
                _plumbLine.startColor = new Color(0.88f, 0.22f, 0.28f, Mathf.Lerp(0.28f, 0.72f, p) * glare);
                _plumbLine.endColor = new Color(1.0f, 0.80f, 0.36f, Mathf.Lerp(0.42f, 0.88f, p) * glare);
                _plumbLine.enabled = true;
            }

            if (_floorReticle != null)
            {
                _floorReticle.transform.position = new Vector3(targetX, floorY + 0.08f, 0f);
                float w = Mathf.Lerp(impactWidth * 1.12f, impactWidth * 0.92f, p);
                _floorReticle.transform.localScale = new Vector3(w, w * 0.28f, 1f);
                _floorReticle.color = new Color(0.95f, 0.28f, 0.30f, Mathf.Lerp(0.32f, 0.82f, p) * glare);
                _floorReticle.enabled = true;
            }

            if (_wakeCore != null) _wakeCore.enabled = false;
            if (_wakeCorona != null) _wakeCorona.enabled = false;
        }

        internal void UpdatePlungeWake(float targetX, float startY, float currentY)
        {
            if (_plumbLine != null) _plumbLine.enabled = false;
            if (_floorReticle != null) _floorReticle.enabled = false;

            float topY = Mathf.Max(startY, currentY + 0.4f);
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_wakeCorona != null)
            {
                _wakeCorona.SetPosition(0, new Vector3(targetX, topY, 0f));
                _wakeCorona.SetPosition(1, new Vector3(targetX, currentY, 0f));
                _wakeCorona.startWidth = 0.08f;
                _wakeCorona.endWidth = 0.78f;
                _wakeCorona.startColor = new Color(0.85f, 0.18f, 0.26f, 0.05f);
                _wakeCorona.endColor = new Color(0.90f, 0.26f, 0.28f, 0.48f * glare);
                _wakeCorona.enabled = true;
            }

            if (_wakeCore != null)
            {
                _wakeCore.SetPosition(0, new Vector3(targetX, topY, 0f));
                _wakeCore.SetPosition(1, new Vector3(targetX, currentY, 0f));
                _wakeCore.startWidth = 0.03f;
                _wakeCore.endWidth = 0.24f;
                _wakeCore.startColor = new Color(1.0f, 0.85f, 0.46f, 0.08f);
                _wakeCore.endColor = new Color(1.0f, 0.96f, 0.84f, 0.86f * glare);
                _wakeCore.enabled = true;
            }
        }

        internal void Hide()
        {
            if (_plumbLine != null) _plumbLine.enabled = false;
            if (_wakeCore != null) _wakeCore.enabled = false;
            if (_wakeCorona != null) _wakeCorona.enabled = false;
            if (_floorReticle != null) _floorReticle.enabled = false;
        }
    }

    /// <summary>
    /// Prewarmed zero-GC directional targeting rail and high-speed dash wake for P2VoltaicLanceState.
    /// </summary>
    internal sealed class LanceSightlineVfx
    {
        private readonly LineRenderer _railCore;
        private readonly LineRenderer _railCorona;
        private readonly SpriteRenderer _originFlare;

        internal LanceSightlineVfx(Transform parent, Material additiveMat, int sortingLayerId)
        {
            var root = new GameObject("P2_LanceSightlineVfx");
            root.transform.SetParent(parent, false);

            _railCorona = CombatBurstVfxPool.CreateLine(root.transform, "P2_LanceRailCorona", additiveMat, sortingLayerId, 14, 2);
            _railCore = CombatBurstVfxPool.CreateLine(root.transform, "P2_LanceRailCore", additiveMat, sortingLayerId, 16, 2);
            _originFlare = CombatBurstVfxPool.CreateSprite(root.transform, "P2_LanceOriginFlare", Phase2VfxProceduralSprites.SoftGlow, additiveMat, sortingLayerId, 17);
        }

        internal void UpdateTelegraph(Vector2 origin, Vector2 dir, float length, bool locked, float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));
            Vector2 end = origin + dir * Mathf.Max(2f, length);

            if (_railCorona != null)
            {
                _railCorona.SetPosition(0, new Vector3(origin.x, origin.y, 0f));
                _railCorona.SetPosition(1, new Vector3(end.x, end.y, 0f));
                _railCorona.startWidth = locked ? 0.34f : Mathf.Lerp(0.18f, 0.28f, p);
                _railCorona.endWidth = locked ? 0.16f : 0.08f;
                _railCorona.startColor = locked
                    ? new Color(0.95f, 0.24f, 0.28f, 0.68f * glare)
                    : new Color(0.88f, 0.42f, 0.20f, Mathf.Lerp(0.24f, 0.48f, p) * glare);
                _railCorona.endColor = new Color(0.88f, 0.20f, 0.28f, 0.06f);
                _railCorona.enabled = true;
            }

            if (_railCore != null)
            {
                _railCore.SetPosition(0, new Vector3(origin.x, origin.y, 0f));
                _railCore.SetPosition(1, new Vector3(end.x, end.y, 0f));
                _railCore.startWidth = locked ? 0.11f : 0.055f;
                _railCore.endWidth = locked ? 0.06f : 0.025f;
                _railCore.startColor = locked
                    ? new Color(1.0f, 0.97f, 0.86f, 0.94f * glare)
                    : new Color(1.0f, 0.80f, 0.40f, Mathf.Lerp(0.45f, 0.78f, p) * glare);
                _railCore.endColor = new Color(1.0f, 0.76f, 0.34f, locked ? 0.42f * glare : 0.12f);
                _railCore.enabled = true;
            }

            if (_originFlare != null)
            {
                _originFlare.transform.position = new Vector3(origin.x, origin.y, 0f);
                float size = locked ? 1.45f : Mathf.Lerp(0.65f, 1.15f, p);
                _originFlare.transform.localScale = new Vector3(size, size, 1f);
                _originFlare.color = locked
                    ? new Color(1.0f, 0.86f, 0.48f, 0.38f * glare)
                    : new Color(0.92f, 0.34f, 0.24f, Mathf.Lerp(0.14f, 0.28f, p) * glare);
                _originFlare.enabled = true;
            }
        }

        internal void UpdateDashWake(Vector2 startPos, Vector2 currentPos)
        {
            float glare = Mathf.Lerp(0.50f, 1f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_railCorona != null)
            {
                _railCorona.SetPosition(0, new Vector3(startPos.x, startPos.y, 0f));
                _railCorona.SetPosition(1, new Vector3(currentPos.x, currentPos.y, 0f));
                _railCorona.startWidth = 0.12f;
                _railCorona.endWidth = 0.82f;
                _railCorona.startColor = new Color(0.86f, 0.18f, 0.26f, 0.06f);
                _railCorona.endColor = new Color(0.94f, 0.32f, 0.26f, 0.50f * glare);
                _railCorona.enabled = true;
            }

            if (_railCore != null)
            {
                _railCore.SetPosition(0, new Vector3(startPos.x, startPos.y, 0f));
                _railCore.SetPosition(1, new Vector3(currentPos.x, currentPos.y, 0f));
                _railCore.startWidth = 0.04f;
                _railCore.endWidth = 0.24f;
                _railCore.startColor = new Color(1.0f, 0.84f, 0.44f, 0.08f);
                _railCore.endColor = new Color(1.0f, 0.96f, 0.86f, 0.88f * glare);
                _railCore.enabled = true;
            }

            if (_originFlare != null)
            {
                _originFlare.enabled = false;
            }
        }

        internal void Hide()
        {
            if (_railCore != null) _railCore.enabled = false;
            if (_railCorona != null) _railCorona.enabled = false;
            if (_originFlare != null) _originFlare.enabled = false;
        }
    }
}
