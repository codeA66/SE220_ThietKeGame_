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
    /// via its deactivation callback, and can fire a 0.42s laser-telegraphed conductive arc when excited
    /// by Spire Lattice or Cross-Rend.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class StormShardEntity : MonoBehaviour, IPooledBossSubEntity
    {
        public const float DefaultRadiusUnits = 0.55f;
        public const float DefaultLifetimeSeconds = 8.0f;
        public const float DefaultArcTelegraphSeconds = 0.42f;
        public const float DefaultArcWidthUnits = 0.45f;
        public const float Stage2APaletteRow = 2f;
        public const float Stage2BPaletteRow = 3f;
        private const float DefaultArcPostFlashSeconds = 0.08f;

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
            _arcTimer = Mathf.Max(0.01f, telegraphSeconds);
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

            if (_arcRenderer != null)
            {
                _arcRenderer.useWorldSpace = true;
                _arcRenderer.textureMode = LineTextureMode.Stretch;
                _arcRenderer.positionCount = 2;
                _arcRenderer.startWidth = 0.10f;
                _arcRenderer.endWidth = 0.08f;
                _arcRenderer.startColor = new Color(1.0f, 0.78f, 0.34f, 0.72f);
                _arcRenderer.endColor = new Color(0.92f, 0.24f, 0.28f, 0.72f);
                _arcRenderer.SetPosition(0, transform.position);
                _arcRenderer.SetPosition(1, new Vector3(targetPoint.x, targetPoint.y, transform.position.z));
                _arcRenderer.enabled = true;
            }

            PlayArcTelegraphSfx();
        }

        public void CancelArc()
        {
            _isArcTelegraphing = false;
            _isArcLingering = false;
            _arcTimer = 0f;
            _onArcHitPlayer = null;
            _arcHitDedup.Clear();
            if (_arcRenderer != null)
            {
                _arcRenderer.enabled = false;
            }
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

            if (_arcRenderer != null)
            {
                _arcRenderer.startWidth = 0.24f;
                _arcRenderer.endWidth = 0.18f;
                _arcRenderer.startColor = new Color(1.0f, 0.97f, 0.86f, 0.98f);
                _arcRenderer.endColor = new Color(1.0f, 0.78f, 0.34f, 0.95f);
                _arcRenderer.enabled = true;
            }

            PlayArcStrikeSfx();

            Vector2 origin = Position;
            Vector2 delta = _arcTargetPoint - origin;
            float length = delta.magnitude;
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
        }
    }
}
