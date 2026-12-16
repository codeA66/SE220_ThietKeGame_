using System;
using System.Collections.Generic;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Destructible 1 HP floating Storm Shard (P2_PASSIVE) spawned after Phase 2 active skills.
    /// Deals zero contact damage, refunds embedded Bow arrows when shattered, drains -1 Storm Charge
    /// via its deactivation callback, and pulses white-gold with orbiting sparks for 0.24s before
    /// discharging a conductive arc when excited by Spire Lattice or Cross-Rend.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class StormShardEntity : MonoBehaviour, IPooledBossSubEntity
    {
        public const float DefaultRadiusUnits = 0.55f;
        public const float DefaultLifetimeSeconds = 8.0f;
        public const float DefaultArcTelegraphSeconds = 0.24f;
        public const float DefaultArcWidthUnits = 0.45f;
        public const float Stage2APaletteRow = 2f;
        public const float Stage2BPaletteRow = 3f;
        private const float DefaultArcPostFlashSeconds = 0.10f;
        private const int OrbitSparkCount = 3;
        private const int DischargePointCount = 5;

        private static readonly int PaletteRowPropId = Shader.PropertyToID("_PaletteRow");
        private static readonly FieldInfo HurtboxHealthField =
            typeof(Hurtbox).GetField("_health", BindingFlags.Instance | BindingFlags.NonPublic);

        [SerializeField] private Health _health;
        [SerializeField] private Hurtbox _hurtbox;
        [SerializeField] private CircleCollider2D _hurtboxCollider;
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private TrailRenderer _trailRenderer;
        [SerializeField] private LineRenderer _arcRenderer;
        [SerializeField] private Light2D _shardLight;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly HashSet<Health> _arcHitDedup = new HashSet<Health>(8);
        private readonly LineRenderer[] _orbitSparks = new LineRenderer[OrbitSparkCount];
        private readonly Vector3[] _dischargePoints = new Vector3[DischargePointCount];

        private bool _orbitSparksBuilt;
        private bool _baseVisualsCaptured;
        private Vector3 _baseLocalScale = Vector3.one;
        private Color _baseSpriteColor = Color.white;
        private Color _baseLightColor = new Color(1.0f, 0.78f, 0.34f, 1f);
        private float _baseLightIntensity = 0.9f;

        private MaterialPropertyBlock _paletteMpb;
        private BossDeathPhase2Data _data;
        private float _paletteRow = Stage2APaletteRow;
        private Action<DamageInfo> _cachedOnShardDied;
        private Action<StormShardEntity> _poolRelease;
        private Action<StormShardEntity, bool> _onDeactivated;
        private Action<Health, DamageInfo> _onArcHitPlayer;
        private PlayerBow _playerBow;
        private LayerMask _arcPlayerMask;
        private ContactFilter2D _arcContactFilter;

        private float _radiusUnits = DefaultRadiusUnits;
        private float _lifetimeSeconds = DefaultLifetimeSeconds;
        private float _elapsedLifetime;
        private bool _isActiveInPool;
        private bool _isReturning;
        private bool _healthHooked;

        private bool _isArcTelegraphing;
        private bool _isArcLingering;
        private float _arcTelegraphTotal;
        private float _arcTimer;
        private Vector2 _arcTargetPoint;
        private int _arcDamage;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public Health Health => _health;
        public Hurtbox Hurtbox => _hurtbox;
        public CircleCollider2D HurtboxCollider => _hurtboxCollider;
        public Vector2 Position => transform.position;
        public float ElapsedLifetime => _elapsedLifetime;
        public float LifetimeSeconds => _lifetimeSeconds;
        public int LastRefundedArrows { get; private set; }
        public bool IsArcTelegraphing => _isArcTelegraphing;
        public bool IsArcLingering => _isArcLingering;
        public float PaletteRow => _paletteRow;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            _trailRenderer?.Clear();
            if (_isActiveInPool && !_isReturning)
            {
                ReturnToPoolInternal(shattered: false, suppressDeactivatedCallback: true);
            }
        }

        private void OnDestroy()
        {
            UnhookHealth();
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _isActiveInPool)
            {
                Tick(Time.deltaTime);
            }
        }

        public void SetPoolRelease(Action<StormShardEntity> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void ConfigureAudio(BossDeathPhase2Data data)
        {
            _data = data;
        }

        public void SetPaletteRow(float row)
        {
            EnsureComponents();
            _paletteRow = Mathf.Clamp(row, 0f, 3f);
            ApplyPaletteRow();
        }

        public void Activate(
            Vector2 spawnPos,
            float radiusUnits = DefaultRadiusUnits,
            float lifetimeSeconds = DefaultLifetimeSeconds,
            PlayerBow playerBow = null,
            Action<StormShardEntity, bool> onDeactivated = null)
        {
            EnsureComponents();
            UnhookHealth();

            _isReturning = false;
            _radiusUnits = Mathf.Max(0.1f, radiusUnits);
            _lifetimeSeconds = Mathf.Max(0.1f, lifetimeSeconds);
            _elapsedLifetime = 0f;
            _playerBow = playerBow;
            _onDeactivated = onDeactivated;
            LastRefundedArrows = 0;

            CancelArc();

            transform.position = new Vector3(spawnPos.x, spawnPos.y, transform.position.z);
            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }

            if (_hurtboxCollider != null)
            {
                _hurtboxCollider.radius = _radiusUnits;
                _hurtboxCollider.isTrigger = true;
                _hurtboxCollider.enabled = true;
            }

            if (_spriteRenderer != null)
            {
                _spriteRenderer.enabled = true;
                ApplyPaletteRow();
            }

            if (_shardLight != null)
            {
                _shardLight.enabled = true;
            }

            _health.Initialize(maxHealth: 1, invulnerabilityAfterHit: 0f);
            HookHealth();

            _isActiveInPool = true;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }
        }

        public void IgniteConductiveArc(
            Vector2 targetPoint,
            float telegraphSeconds = DefaultArcTelegraphSeconds,
            int damage = 12,
            LayerMask playerMask = default,
            Action<Health, DamageInfo> onHitPlayer = null)
        {
            if (!_isActiveInPool || _isReturning)
            {
                return;
            }

            EnsureComponents();
            _isArcTelegraphing = true;
            _isArcLingering = false;
            _arcTelegraphTotal = Mathf.Max(0.01f, telegraphSeconds);
            _arcTimer = _arcTelegraphTotal;
            _arcTargetPoint = targetPoint;
            _arcDamage = Mathf.Max(1, damage);
            _arcPlayerMask = playerMask.value != 0 ? playerMask : (1 << 7);
            _onArcHitPlayer = onHitPlayer;
            _arcContactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _arcPlayerMask,
                useTriggers = true
            };

            // Pure diegetic telegraph: keep laser target line OFF during charge — pulse crystal & orbiting sparks instead!
            if (_arcRenderer != null)
            {
                _arcRenderer.enabled = false;
            }

            ApplyArcChargeVisuals(0f);
            PlayArcTelegraphSfx();
        }

        public void CancelArc()
        {
            _isArcTelegraphing = false;
            _isArcLingering = false;
            _arcTelegraphTotal = 0f;
            _arcTimer = 0f;
            _onArcHitPlayer = null;
            _arcHitDedup.Clear();
            if (_arcRenderer != null)
            {
                _arcRenderer.enabled = false;
            }

            DisableOrbitSparks();
            RestoreChargeVisuals();
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            if (_isArcTelegraphing)
            {
                _arcTimer -= dt;
                if (_arcTimer <= 0f)
                {
                    ExecuteConductiveArcStrike();
                }
                else
                {
                    float progress = Mathf.Clamp01(1f - (_arcTimer / Mathf.Max(0.01f, _arcTelegraphTotal)));
                    ApplyArcChargeVisuals(progress);
                }
            }
            else if (_isArcLingering)
            {
                _arcTimer -= dt;
                if (_arcTimer <= 0f)
                {
                    CancelArc();
                }
            }

            if (!_isActiveInPool || _isReturning)
            {
                return;
            }

            _elapsedLifetime += dt;
            if (_elapsedLifetime + 1e-5f >= _lifetimeSeconds)
            {
                ReturnToPoolInternal(shattered: false, suppressDeactivatedCallback: false);
            }
        }

        public void ReturnToPool()
        {
            ReturnToPoolInternal(shattered: false, suppressDeactivatedCallback: true);
        }

        private void ExecuteConductiveArcStrike()
        {
            _isArcTelegraphing = false;
            _isArcLingering = true;
            _arcTimer = DefaultArcPostFlashSeconds;
            _arcHitDedup.Clear();

            DisableOrbitSparks();
            RestoreChargeVisuals();

            if (_shardLight != null)
            {
                _shardLight.color = new Color(1.0f, 0.96f, 0.80f, 1f);
                _shardLight.intensity = 2.60f;
                _shardLight.enabled = true;
            }

            Vector2 origin = Position;
            Vector2 delta = _arcTargetPoint - origin;
            float length = delta.magnitude;

            if (_arcRenderer != null)
            {
                Vector2 dir = length > 1e-4f ? delta / length : Vector2.right;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float z = transform.position.z;
                for (int i = 0; i < DischargePointCount; i++)
                {
                    float f = (float)i / (DischargePointCount - 1);
                    float jag = (i == 0 || i == DischargePointCount - 1) ? 0f : ((i % 2 == 0 ? 0.16f : -0.15f) * Mathf.Sin(f * Mathf.PI));
                    Vector2 p = origin + delta * f + perp * jag;
                    _dischargePoints[i] = new Vector3(p.x, p.y, z);
                }

                _arcRenderer.useWorldSpace = true;
                _arcRenderer.textureMode = LineTextureMode.Stretch;
                _arcRenderer.positionCount = DischargePointCount;
                _arcRenderer.SetPositions(_dischargePoints);
                _arcRenderer.startWidth = 0.26f;
                _arcRenderer.endWidth = 0.18f;
                _arcRenderer.startColor = new Color(1.0f, 0.98f, 0.88f, 0.98f);
                _arcRenderer.endColor = new Color(1.0f, 0.78f, 0.34f, 0.96f);
                _arcRenderer.enabled = true;
            }

            PlayArcStrikeSfx();

            if (length > 1e-4f)
            {
                Vector2 center = (origin + _arcTargetPoint) * 0.5f;
                float angleDeg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                Vector2 boxSize = new Vector2(length, DefaultArcWidthUnits);

                int hitCount = Physics2D.OverlapBox(center, boxSize, angleDeg, _arcContactFilter, _hitScratch);
                int pushDir = delta.x >= 0f ? 1 : -1;

                for (int i = 0; i < hitCount; i++)
                {
                    Collider2D col = _hitScratch[i];
                    _hitScratch[i] = null;
                    if (col == null)
                    {
                        continue;
                    }

                    Health targetHealth = null;
                    if (col.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target is Health hurtHealth)
                    {
                        targetHealth = hurtHealth;
                    }
                    else
                    {
                        targetHealth = col.GetComponentInParent<Health>();
                    }

                    if (targetHealth == null || targetHealth == _health || !targetHealth.IsAlive || !_arcHitDedup.Add(targetHealth))
                    {
                        continue;
                    }

                    var info = new DamageInfo(
                        amount: _arcDamage,
                        direction: pushDir,
                        knockback: 0f,
                        stun: 0f,
                        isCritical: false,
                        source: gameObject,
                        isProjectile: true,
                        isStomp: false,
                        bypassDamageFilter: false,
                        bypassInvulnerability: false);

                    if (targetHealth.TakeDamage(in info))
                    {
                        _onArcHitPlayer?.Invoke(targetHealth, info);
                    }
                }
            }
        }

        private void OnShardDied(DamageInfo _)
        {
            if (!_isActiveInPool || _isReturning)
            {
                return;
            }

            if (_playerBow != null && _health != null)
            {
                LastRefundedArrows = _playerBow.ExtractArrowsFrom(_health);
            }

            ReturnToPoolInternal(shattered: true, suppressDeactivatedCallback: false);
        }

        private void ReturnToPoolInternal(bool shattered, bool suppressDeactivatedCallback)
        {
            if (_isReturning)
            {
                return;
            }

            bool wasActive = _isActiveInPool;
            _isReturning = true;
            _isActiveInPool = false;

            UnhookHealth();
            CancelArc();

            Action<StormShardEntity, bool> deactivatedCb = _onDeactivated;
            _onDeactivated = null;
            _playerBow = null;

            if (_hurtboxCollider != null)
            {
                _hurtboxCollider.enabled = false;
            }

            if (_spriteRenderer != null)
            {
                _spriteRenderer.enabled = false;
            }

            if (_shardLight != null)
            {
                _shardLight.enabled = false;
            }

            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }

            if (this != null && gameObject != null && gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }

            if (wasActive && !suppressDeactivatedCallback)
            {
                deactivatedCb?.Invoke(this, shattered);
            }

            if (wasActive)
            {
                _poolRelease?.Invoke(this);
            }

            _isReturning = false;
        }

        private void HookHealth()
        {
            if (_health != null && !_healthHooked)
            {
                _cachedOnShardDied ??= OnShardDied;
                _health.Died += _cachedOnShardDied;
                _healthHooked = true;
            }
        }

        private void UnhookHealth()
        {
            if (_health != null && _healthHooked && _cachedOnShardDied != null)
            {
                _health.Died -= _cachedOnShardDied;
                _healthHooked = false;
            }
        }

        private void ApplyPaletteRow()
        {
            if (_spriteRenderer == null)
            {
                return;
            }

            _paletteMpb ??= new MaterialPropertyBlock();
            _spriteRenderer.GetPropertyBlock(_paletteMpb);
            _paletteMpb.SetFloat(PaletteRowPropId, _paletteRow);
            _spriteRenderer.SetPropertyBlock(_paletteMpb);
        }

        private void PlayArcTelegraphSfx()
        {
            if (_data == null || _data.Audio == null || !CombatAudioHub.HasInstance)
            {
                return;
            }

            AudioClip warnClip = _data.Audio.LightningWarnSfx;
            if (warnClip == null)
            {
                return;
            }

            CombatAudioHub.PlayClip(
                warnClip,
                volume: 0.55f,
                pitchJitter: 0.04f,
                panStereo: CombatAudioHub.ComputeWorldPan(transform.position),
                priority: AudioPriority.High,
                bus: AudioBus.SfxGameplay,
                captionKey: "sfx_boss2_shard_arc_warn",
                captionText: null);
        }

        private void PlayArcStrikeSfx()
        {
            if (_data == null || _data.Audio == null || !CombatAudioHub.HasInstance)
            {
                return;
            }

            AudioClip zapClip = _data.Audio.LightningStrikeSfxB;
            if (zapClip == null)
            {
                return;
            }

            CombatAudioHub.PlayClip(
                zapClip,
                volume: 0.68f,
                pitchJitter: 0.05f,
                panStereo: CombatAudioHub.ComputeWorldPan(transform.position),
                priority: AudioPriority.High,
                bus: AudioBus.SfxGameplay,
                captionKey: "sfx_boss2_shard_arc_strike",
                captionText: "[Tia sét Mảnh Bão!]");
        }

        private void EnsureComponents()
        {
            _cachedOnShardDied ??= OnShardDied;
            _paletteMpb ??= new MaterialPropertyBlock();
            if (_health == null)
            {
                _health = GetComponent<Health>();
                if (_health == null)
                {
                    _health = gameObject.AddComponent<Health>();
                }
            }

            if (_hurtboxCollider == null)
            {
                _hurtboxCollider = GetComponent<CircleCollider2D>();
                if (_hurtboxCollider == null)
                {
                    _hurtboxCollider = gameObject.AddComponent<CircleCollider2D>();
                }
            }

            _hurtboxCollider.isTrigger = true;
            _hurtboxCollider.radius = _radiusUnits;

            if (_hurtbox == null)
            {
                _hurtbox = GetComponent<Hurtbox>();
                if (_hurtbox == null)
                {
                    _hurtbox = gameObject.AddComponent<Hurtbox>();
                }
            }

            if (_hurtbox != null && _hurtbox.Target == null && HurtboxHealthField != null)
            {
                HurtboxHealthField.SetValue(_hurtbox, _health);
            }

            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponent<SpriteRenderer>();
            }

            if (_trailRenderer == null)
            {
                _trailRenderer = GetComponent<TrailRenderer>();
            }

            if (_arcRenderer == null)
            {
                _arcRenderer = GetComponent<LineRenderer>();
            }

            if (_shardLight == null)
            {
                _shardLight = GetComponent<Light2D>();
                if (_shardLight == null)
                {
                    _shardLight = GetComponentInChildren<Light2D>(true);
                }
            }

            if (gameObject.layer == 0)
            {
                int enemyLayer = LayerMask.NameToLayer("Enemy");
                gameObject.layer = enemyLayer >= 0 ? enemyLayer : 8;
            }

            if (!_baseVisualsCaptured)
            {
                _baseVisualsCaptured = true;
                _baseLocalScale = transform.localScale;
                if (_spriteRenderer != null)
                {
                    _baseSpriteColor = _spriteRenderer.color;
                }

                if (_shardLight != null)
                {
                    _baseLightColor = _shardLight.color;
                    _baseLightIntensity = _shardLight.intensity > 0.01f ? _shardLight.intensity : 0.9f;
                }
            }

            EnsureOrbitSparks();
        }

        private void EnsureOrbitSparks()
        {
            if (_orbitSparksBuilt)
            {
                return;
            }

            _orbitSparksBuilt = true;
            Material sparkMat = _arcRenderer != null ? _arcRenderer.sharedMaterial : null;
            int sortingLayerId = _arcRenderer != null
                ? _arcRenderer.sortingLayerID
                : (_spriteRenderer != null ? _spriteRenderer.sortingLayerID : SortingLayer.NameToID("VFX"));
            int baseOrder = (_spriteRenderer != null ? _spriteRenderer.sortingOrder : 12) + 2;

            for (int i = 0; i < OrbitSparkCount; i++)
            {
                var go = new GameObject($"ShardOrbitSpark_{i}") { layer = gameObject.layer };
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                if (sparkMat != null) lr.sharedMaterial = sparkMat;
                lr.sortingLayerID = sortingLayerId;
                lr.sortingOrder = baseOrder;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.useWorldSpace = true;
                lr.textureMode = LineTextureMode.Stretch;
                lr.numCapVertices = 2;
                lr.positionCount = 2;
                lr.enabled = false;
                _orbitSparks[i] = lr;
            }
        }

        private void ApplyArcChargeVisuals(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float pulse = 0.85f + 0.15f * Mathf.Sin(p * Mathf.PI * 4f);
            float glare = Mathf.Lerp(0.55f, 1.0f, Mathf.Clamp01(BossScreenFlashOverlay.ReducedFlashScale));

            if (_baseVisualsCaptured)
            {
                float scaleBoost = Mathf.Lerp(1.04f, 1.34f, p) * (0.96f + 0.06f * pulse);
                transform.localScale = _baseLocalScale * scaleBoost;
            }

            if (_spriteRenderer != null)
            {
                _spriteRenderer.color = Color.Lerp(_baseSpriteColor, new Color(1.0f, 0.97f, 0.82f, 1.0f), Mathf.Lerp(0.55f, 1.0f, p));
            }

            if (_shardLight != null)
            {
                _shardLight.color = new Color(1.0f, 0.95f, 0.74f, 1.0f);
                _shardLight.intensity = Mathf.Lerp(1.45f, 2.75f, p) * pulse * glare;
                _shardLight.enabled = true;
            }

            Vector3 origin = transform.position;
            float orbitRadius = Mathf.Lerp(0.56f, 0.22f, p);
            float spin = p * 8.5f;
            float step = (Mathf.PI * 2f) / OrbitSparkCount;
            float streakLen = Mathf.Lerp(0.18f, 0.30f, p);

            for (int i = 0; i < OrbitSparkCount; i++)
            {
                LineRenderer lr = _orbitSparks[i];
                if (lr == null) continue;
                float ang = spin + i * step;
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                Vector3 head = new Vector3(origin.x + cos * orbitRadius, origin.y + sin * orbitRadius, origin.z);
                Vector3 tail = new Vector3(head.x + sin * streakLen, head.y - cos * streakLen, origin.z);
                lr.SetPosition(0, tail);
                lr.SetPosition(1, head);
                lr.startWidth = 0.02f;
                lr.endWidth = Mathf.Lerp(0.055f, 0.095f, p);
                lr.startColor = new Color(0.95f, 0.42f, 0.24f, 0.10f * glare);
                lr.endColor = new Color(1.0f, 0.98f, 0.84f, 0.96f * glare);
                lr.enabled = true;
            }
        }

        private void DisableOrbitSparks()
        {
            for (int i = 0; i < OrbitSparkCount; i++)
            {
                if (_orbitSparks[i] != null)
                {
                    _orbitSparks[i].enabled = false;
                }
            }
        }

        private void RestoreChargeVisuals()
        {
            if (!_baseVisualsCaptured)
            {
                return;
            }

            transform.localScale = _baseLocalScale;
            if (_spriteRenderer != null)
            {
                _spriteRenderer.color = _baseSpriteColor;
            }

            if (_shardLight != null)
            {
                _shardLight.color = _baseLightColor;
                _shardLight.intensity = _baseLightIntensity;
            }
        }
    }
}
