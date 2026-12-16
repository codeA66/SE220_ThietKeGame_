using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stage 0 roaming sickle sub-entity (DeathSickle.hx).
    /// Linearly dashes at 4.5 u/s (0.2 cells/30Hz tick) with 0.6u radius, overshooting the target by 2.5-3.5 cells
    /// (1.875-2.625u). Untargetable and harmless during its 1.0s fade-in; destroyable in 1 hit afterwards.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    public sealed class DeathSickleEntity : MonoBehaviour
    {
        public const float DefaultSpeedUnitsPerSec = 4.5f;
        public const float DefaultRadiusUnits = 0.6f;
        public const float DefaultFadeInSeconds = 1.0f;
        public const float FirstDashDelayMinSeconds = 1.1f;
        public const float FirstDashDelayMaxSeconds = 1.3f;
        public const float SubsequentPauseMinSeconds = 0.8f;
        public const float SubsequentPauseMaxSeconds = 1.6f;
        public const float MinOvershootUnits = 1.875f;
        public const float MaxOvershootUnits = 2.625f;
        public const float DefaultPerTargetCooldownSeconds = 1.0f;
        private const int BreakShardCount = 6;
        private static readonly Color SickleBreakSlateBlue = new Color32(71, 98, 131, 255); // #476283

        private struct TargetCooldown
        {
            public Health Target;
            public float Remaining;
        }

        [Header("Components & Defaults")]
        [SerializeField] private Health _health;
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private Collider2D _hurtboxCollider;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioClip _spawnSfx;
        [SerializeField] private AudioClip _breakSfx;
        [SerializeField] private VfxDefinition _breakVfx;
        [SerializeField] private float _radiusUnits = DefaultRadiusUnits;
        [SerializeField] private float _fadeInSeconds = DefaultFadeInSeconds;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly List<TargetCooldown> _cooldowns = new List<TargetCooldown>(4);

        private Transform _target;
        private Vector2 _position;
        private Vector2 _dashTarget;
        private Vector2 _velocity;
        private float _speedUnitsPerSec = DefaultSpeedUnitsPerSec;
        private int _damage = 14;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;
        private Action<DeathSickleEntity> _onDestroyed;
        private Action<Health, DamageInfo> _onHitTarget;
        private Action<DeathSickleEntity> _poolRelease;
        private Action<AudioClip> _externalSfxPlayer;
        private VfxSpawner _vfxSpawner;

        private float _fadeElapsed;
        private float _waitTimer;
        private bool _isDashing;
        private bool _hasDashedOnce;
        private bool _initialized;
        private bool _isDead;
        private bool _hasArenaClamp;
        private float _arenaMinX;
        private float _arenaMaxX;
        private float _arenaMinY;
        private float _arenaMaxY;

        public Func<float, float, float> RandomRange { get; set; }
        public bool AutoTickInUnityLifecycle { get; set; } = true;
        public bool DestroyGameObjectOnDeath { get; set; } = true;
        public Action<AudioClip> ExternalSfxPlayer { get => _externalSfxPlayer; set => _externalSfxPlayer = value; }
        public bool IsPooled => _poolRelease != null;

        public Health Health => _health;
        public Vector2 Position => _position;
        public Vector2 DashTarget => _dashTarget;
        public Vector2 Velocity => _velocity;
        public float RadiusUnits => _radiusUnits;
        public bool IsFadingIn => _fadeElapsed < _fadeInSeconds;
        public bool IsDashing => _isDashing;
        public bool IsDead => _isDead;
        public float LastOvershootUnits { get; private set; }

        private void Awake()
        {
            if (_health == null)
            {
                _health = GetComponent<Health>();
            }

            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (_hurtboxCollider == null)
            {
                _hurtboxCollider = GetComponent<Collider2D>() ?? GetComponentInChildren<Collider2D>();
            }
        }

        private void OnDestroy()
        {
            UnhookHealth();
        }

        public void SetPoolRelease(Action<DeathSickleEntity> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void ReturnToPool()
        {
            UnhookHealth();
            _isDead = true;
            _initialized = false;
            _isDashing = false;
            _velocity = Vector2.zero;
            _target = null;
            _onDestroyed = null;
            _onHitTarget = null;
            _cooldowns.Clear();
            SetHurtboxEnabled(false);

            if (this != null && gameObject != null)
            {
                gameObject.SetActive(false);
            }

            _poolRelease?.Invoke(this);
        }

        public void Initialize(
            Vector2 spawnPos,
            Transform target,
            float speedUnitsPerSec,
            int damage,
            LayerMask targetMask,
            Action<DeathSickleEntity> onDestroyed = null,
            AudioClip spawnSfx = null,
            AudioClip breakSfx = null,
            VfxSpawner vfxSpawner = null,
            VfxDefinition breakVfx = null,
            Action<AudioClip> playSfx = null,
            Action<Health, DamageInfo> onHitTarget = null)
        {
            if (gameObject != null && !gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            if (_health == null)
            {
                _health = GetComponent<Health>();
            }

            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (_hurtboxCollider == null)
            {
                _hurtboxCollider = GetComponent<Collider2D>() ?? GetComponentInChildren<Collider2D>();
            }

            UnhookHealth();

            _position = spawnPos;
            _dashTarget = spawnPos;
            _velocity = Vector2.zero;
            _target = target;
            _speedUnitsPerSec = Mathf.Max(0.01f, speedUnitsPerSec);
            _damage = Mathf.Max(1, damage);
            _targetMask = targetMask;
            _onDestroyed = onDestroyed;
            _onHitTarget = onHitTarget;
            if (playSfx != null) _externalSfxPlayer = playSfx;
            if (spawnSfx != null) _spawnSfx = spawnSfx;
            if (breakSfx != null) _breakSfx = breakSfx;
            if (vfxSpawner != null) _vfxSpawner = vfxSpawner;
            if (breakVfx != null) _breakVfx = breakVfx;

            _contactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            _cooldowns.Clear();
            _fadeElapsed = 0f;
            _waitTimer = NextRandom(FirstDashDelayMinSeconds, FirstDashDelayMaxSeconds);
            _isDashing = false;
            _hasDashedOnce = false;
            _isDead = false;
            LastOvershootUnits = 0f;

            _health.Initialize(maxHealth: 1, invulnerabilityAfterHit: 0f);
            _health.DamageFilter = FilterIncomingDamage;
            _health.Died += OnSickleDied;

            SetHurtboxEnabled(false);
            if (_spriteRenderer != null)
            {
                _spriteRenderer.transform.localRotation = Quaternion.identity;
                _spriteRenderer.flipX = false;
            }

            ApplyFadeAlpha(0f);
            SyncTransform();
            PlaySfx(_spawnSfx);
            _initialized = true;
        }

        public void SetArenaClamp(float minX, float maxX, float minY, float maxY)
        {
            _hasArenaClamp = true;
            _arenaMinX = Mathf.Min(minX, maxX);
            _arenaMaxX = Mathf.Max(minX, maxX);
            _arenaMinY = Mathf.Min(minY, maxY);
            _arenaMaxY = Mathf.Max(minY, maxY);
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _initialized && !_isDead)
            {
                Tick(Time.deltaTime);
            }
        }

        public void Tick(float dt)
        {
            if (!_initialized || _isDead || dt <= 0f)
            {
                return;
            }

            TickCooldowns(dt);

            if (IsFadingIn)
            {
                _fadeElapsed = Mathf.Min(_fadeInSeconds, _fadeElapsed + dt);
                float alpha = _fadeInSeconds > 0f ? Mathf.Clamp01(_fadeElapsed / _fadeInSeconds) : 1f;
                ApplyFadeAlpha(alpha);
                if (!IsFadingIn)
                {
                    SetHurtboxEnabled(true);
                }

                SyncTransform();

                // Untargetable and harmless during the 1.0s fade-in window
                return;
            }

            if (_isDashing)
            {
                Vector2 toTarget = _dashTarget - _position;
                float dist = toTarget.magnitude;
                float step = _speedUnitsPerSec * dt;
                if (dist <= Mathf.Max(0.05f, step))
                {
                    _position = _dashTarget;
                    _velocity = Vector2.zero;
                    _isDashing = false;
                    _waitTimer = NextRandom(SubsequentPauseMinSeconds, SubsequentPauseMaxSeconds);
                }
                else
                {
                    _velocity = (toTarget / dist) * _speedUnitsPerSec;
                    _position += _velocity * dt;
                    if (_spriteRenderer != null && Mathf.Abs(_velocity.x) > 0.05f)
                    {
                        _spriteRenderer.flipX = _velocity.x < 0f;
                    }
                }
            }
            else
            {
                _waitTimer -= dt;
                if (_waitTimer <= 0f)
                {
                    BeginDashTowardTarget();
                }
            }

            SyncTransform();
            EvaluateHitbox();
        }

        private void BeginDashTowardTarget()
        {
            Vector2 targetPos = _target != null ? (Vector2)_target.position : _position + Vector2.right;
            Vector2 delta = targetPos - _position;
            Vector2 dir = delta.sqrMagnitude > 1e-6f ? delta.normalized : Vector2.right;
            float overshoot = NextRandom(MinOvershootUnits, MaxOvershootUnits);
            LastOvershootUnits = overshoot;

            Vector2 dest = targetPos + dir * overshoot;
            if (_hasArenaClamp)
            {
                dest.x = Mathf.Clamp(dest.x, _arenaMinX, _arenaMaxX);
                dest.y = Mathf.Clamp(dest.y, _arenaMinY, _arenaMaxY);
            }

            _dashTarget = dest;
            _isDashing = true;
            _hasDashedOnce = true;
        }

        private bool FilterIncomingDamage(DamageInfo info)
        {
            return !_isDead && !IsFadingIn;
        }

        private void OnSickleDied(DamageInfo info)
        {
            if (_isDead)
            {
                return;
            }

            _isDead = true;
            _isDashing = false;
            _velocity = Vector2.zero;
            SetHurtboxEnabled(false);
            PlaySfx(_breakSfx);

            if (_vfxSpawner != null && _breakVfx != null)
            {
                Vector2 breakPos = _position;
                PooledVfx centerBurst = _vfxSpawner.PlayHandle(_breakVfx, breakPos, flipX: false, scale: 0.55f);
                centerBurst?.SetTintOverride(SickleBreakSlateBlue);

                float stepDeg = 360f / BreakShardCount;
                for (int i = 0; i < BreakShardCount; i++)
                {
                    float angleDeg = i * stepDeg;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                    PooledVfx shard = _vfxSpawner.PlayHandle(_breakVfx, breakPos, flipX: false, angle: angleDeg, scale: 0.30f);
                    if (shard != null)
                    {
                        shard.SetTintOverride(SickleBreakSlateBlue);
                        shard.SetVelocity(dir * 9.5f, drag: 0.28f, orientToVelocity: true);
                    }
                }
            }

            _onDestroyed?.Invoke(this);

            if (_poolRelease != null)
            {
                ReturnToPool();
                return;
            }

            if (DestroyGameObjectOnDeath)
            {
                if (Application.isPlaying)
                {
                    Destroy(gameObject);
                }
                else
                {
                    DestroyImmediate(gameObject);
                }
            }
        }

        private void EvaluateHitbox()
        {
            int count = Physics2D.OverlapCircle(_position, _radiusUnits, _contactFilter, _hitScratch);
            for (int i = 0; i < count; i++)
            {
                Collider2D col = _hitScratch[i];
                _hitScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveHealth(col);
                if (targetHealth == null || targetHealth == _health || !targetHealth.IsAlive || IsTargetOnCooldown(targetHealth))
                {
                    continue;
                }

                int pushDir = col.bounds.center.x >= _position.x ? 1 : -1;
                var info = new DamageInfo(
                    _damage,
                    pushDir,
                    knockback: 3.0f,
                    stun: 0f,
                    isCritical: false,
                    source: gameObject,
                    isProjectile: true);

                if (targetHealth.TakeDamage(info))
                {
                    SetTargetCooldown(targetHealth, DefaultPerTargetCooldownSeconds);
                    _onHitTarget?.Invoke(targetHealth, info);
                }
            }
        }

        private bool IsTargetOnCooldown(Health target)
        {
            for (int i = 0; i < _cooldowns.Count; i++)
            {
                if (_cooldowns[i].Target == target && _cooldowns[i].Remaining > 0f)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetTargetCooldown(Health target, float duration)
        {
            for (int i = 0; i < _cooldowns.Count; i++)
            {
                if (_cooldowns[i].Target == target)
                {
                    _cooldowns[i] = new TargetCooldown { Target = target, Remaining = duration };
                    return;
                }
            }

            _cooldowns.Add(new TargetCooldown { Target = target, Remaining = duration });
        }

        private void TickCooldowns(float dt)
        {
            for (int i = _cooldowns.Count - 1; i >= 0; i--)
            {
                TargetCooldown entry = _cooldowns[i];
                entry.Remaining -= dt;
                if (entry.Target == null || entry.Remaining <= 0f)
                {
                    _cooldowns.RemoveAt(i);
                }
                else
                {
                    _cooldowns[i] = entry;
                }
            }
        }

        private void SetHurtboxEnabled(bool enabledState)
        {
            if (_hurtboxCollider != null)
            {
                _hurtboxCollider.enabled = enabledState;
            }
        }

        private void ApplyFadeAlpha(float alpha)
        {
            if (_spriteRenderer != null)
            {
                Color c = _spriteRenderer.color;
                c.a = Mathf.Clamp01(alpha);
                _spriteRenderer.color = c;
            }
        }

        private void PlaySfx(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }

            if (_externalSfxPlayer != null)
            {
                _externalSfxPlayer(clip);
                return;
            }

            if (_sfxSource != null && _sfxSource.isActiveAndEnabled)
            {
                _sfxSource.PlayOneShot(clip);
            }
        }

        private float NextRandom(float minInclusive, float maxInclusive)
        {
            float lo = Mathf.Min(minInclusive, maxInclusive);
            float hi = Mathf.Max(minInclusive, maxInclusive);
            if (RandomRange != null)
            {
                return Mathf.Clamp(RandomRange(lo, hi), lo, hi);
            }

            return UnityEngine.Random.Range(lo, hi);
        }

        private void UnhookHealth()
        {
            if (_health != null)
            {
                _health.Died -= OnSickleDied;
                if (_health.DamageFilter == FilterIncomingDamage)
                {
                    _health.DamageFilter = null;
                }
            }
        }

        private static Health ResolveHealth(Collider2D col)
        {
            if (col.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target is Health hurtHealth)
            {
                return hurtHealth;
            }

            return col.GetComponentInParent<Health>();
        }

        private void SyncTransform()
        {
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);
        }
    }
}
