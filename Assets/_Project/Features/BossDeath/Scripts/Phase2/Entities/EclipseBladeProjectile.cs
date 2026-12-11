using System;
using System.Collections.Generic;
using DeadCells.Combat;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Prewarmed linear plasma blade, guillotine shockwave, or Stage 2B return voltage ribbon.
    /// Guarantees zero pooled TrailRenderer laser smears by snapping position and clearing trails
    /// strictly before GameObject activation and during deactivation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EclipseBladeProjectile : MonoBehaviour, IPooledBossSubEntity
    {
        [SerializeField] private BoxCollider2D _hitboxCollider;
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private TrailRenderer _trailRenderer;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly HashSet<Health> _hitDedup = new HashSet<Health>(8);

        private Action<EclipseBladeProjectile> _poolRelease;
        private Action<Health, DamageInfo> _onHitTarget;
        private Action<EclipseBladeProjectile, Vector2> _onWallHit;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;

        private Vector2 _position;
        private Vector2 _velocity;
        private Vector2 _hitboxSize = new Vector2(1.8f, 0.9f);
        private float _remainingLifetime;
        private int _damage = 22;
        private bool _hasArenaXBounds;
        private float _arenaLeftX;
        private float _arenaRightX;
        private bool _isActiveInPool;
        private bool _isReturning;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public Vector2 Position => _position;
        public Vector2 Velocity => _velocity;
        public Vector2 HitboxSize => _hitboxSize;
        public TrailRenderer TrailRenderer => _trailRenderer;
        public int TrailClearCount { get; private set; }
        public Vector3 PositionAtLastPreEnableClear { get; private set; }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            ClearTrail();
            if (_isActiveInPool && !_isReturning)
            {
                ReturnToPool();
            }
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _isActiveInPool)
            {
                Tick(Time.deltaTime);
            }
        }

        public void SetPoolRelease(Action<EclipseBladeProjectile> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void Activate(
            Vector2 origin,
            Vector2 velocity,
            Vector2 hitboxSize,
            float lifetimeSeconds,
            int damage,
            LayerMask targetMask,
            Action<Health, DamageInfo> onHitTarget = null,
            bool clampToArenaXBounds = false,
            float arenaLeftX = -12.75f,
            float arenaRightX = 12.75f,
            Action<EclipseBladeProjectile, Vector2> onWallHit = null)
        {
            EnsureComponents();

            _isReturning = false;
            _position = origin;
            _velocity = velocity;
            _hitboxSize = new Vector2(Mathf.Max(0.2f, hitboxSize.x), Mathf.Max(0.2f, hitboxSize.y));
            _remainingLifetime = Mathf.Max(0.02f, lifetimeSeconds);
            _damage = Mathf.Max(1, damage);
            _onHitTarget = onHitTarget;
            _hasArenaXBounds = clampToArenaXBounds;
            _arenaLeftX = Mathf.Min(arenaLeftX, arenaRightX);
            _arenaRightX = Mathf.Max(arenaLeftX, arenaRightX);
            _onWallHit = onWallHit;
            _hitDedup.Clear();

            _targetMask = targetMask.value != 0 ? targetMask : (1 << 7);
            _contactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            if (_hitboxCollider != null)
            {
                _hitboxCollider.size = _hitboxSize;
                _hitboxCollider.isTrigger = true;
                _hitboxCollider.enabled = true;
            }

            if (_spriteRenderer != null)
            {
                _spriteRenderer.flipX = velocity.x < 0f;
                _spriteRenderer.enabled = true;
            }

            // Snap transform & reset rotation BEFORE clearing trail and enabling GameObject to eliminate pooled smears.
            transform.SetPositionAndRotation(
                new Vector3(_position.x, _position.y, transform.position.z),
                Quaternion.identity);
            ClearTrail();

            _isActiveInPool = true;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            ClearTrail();
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            _position += _velocity * dt;
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);

            EvaluateOverlapHit();

            if (_hasArenaXBounds && (_position.x <= _arenaLeftX || _position.x >= _arenaRightX))
            {
                _position.x = Mathf.Clamp(_position.x, _arenaLeftX, _arenaRightX);
                Vector2 hitPoint = _position;
                Action<EclipseBladeProjectile, Vector2> wallCb = _onWallHit;
                ReturnToPool();
                wallCb?.Invoke(this, hitPoint);
                return;
            }

            _remainingLifetime -= dt;
            if (_remainingLifetime <= 0f)
            {
                ReturnToPool();
            }
        }

        public void ReturnToPool()
        {
            if (_isReturning)
            {
                return;
            }

            bool wasActive = _isActiveInPool;
            _isReturning = true;
            _isActiveInPool = false;
            _onHitTarget = null;
            _onWallHit = null;
            _hitDedup.Clear();

            if (_hitboxCollider != null)
            {
                _hitboxCollider.enabled = false;
            }

            if (_spriteRenderer != null)
            {
                _spriteRenderer.enabled = false;
            }

            ClearTrail();

            if (this != null && gameObject != null && gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }

            if (wasActive)
            {
                _poolRelease?.Invoke(this);
            }

            _isReturning = false;
        }

        private void ClearTrail()
        {
            if (_trailRenderer != null)
            {
                _trailRenderer.Clear();
            }

            TrailClearCount++;
            if (!_isActiveInPool)
            {
                PositionAtLastPreEnableClear = transform.position;
            }
        }

        private void EvaluateOverlapHit()
        {
            int hitCount = Physics2D.OverlapBox(_position, _hitboxSize, 0f, _contactFilter, _hitScratch);
            int pushDir = _velocity.x >= 0f ? 1 : -1;

            for (int i = 0; i < hitCount; i++)
            {
                Collider2D col = _hitScratch[i];
                _hitScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = col.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target is Health h
                    ? h
                    : col.GetComponentInParent<Health>();

                if (targetHealth == null || !targetHealth.IsAlive || !_hitDedup.Add(targetHealth))
                {
                    continue;
                }

                var info = new DamageInfo(
                    amount: _damage,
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
                    _onHitTarget?.Invoke(targetHealth, info);
                }
            }
        }

        private void EnsureComponents()
        {
            if (_hitboxCollider == null)
            {
                _hitboxCollider = GetComponent<BoxCollider2D>();
                if (_hitboxCollider == null)
                {
                    _hitboxCollider = gameObject.AddComponent<BoxCollider2D>();
                }
            }

            _hitboxCollider.isTrigger = true;

            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponent<SpriteRenderer>();
            }

            if (_trailRenderer == null)
            {
                _trailRenderer = GetComponent<TrailRenderer>();
            }
        }
    }
}
