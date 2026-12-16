using System;
using System.Collections.Generic;
using DeadCells.Combat;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Thrown giant scythe sub-entity (DeathScythe.hx).
    /// Flies linearly at 27.0 u/s (1.2 cells/30Hz tick), ignores walls, is undamageable,
    /// deals damage across a 7.5u x 3.0u hitbox with a dt-tracked 1.0s per-target cooldown,
    /// and remains spinning at its target point until retrieved or destroyed by Boss Death.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathScytheEntity : MonoBehaviour
    {
        public const float DefaultSpeedUnitsPerSec = 27.0f;
        public const float DefaultHitboxWidthUnits = 7.5f;
        public const float DefaultHitboxHeightUnits = 3.0f;
        public const float DefaultPerTargetCooldownSeconds = 1.0f;

        private struct TargetCooldown
        {
            public Health Target;
            public float Remaining;
        }

        [Header("Visual & Hitbox Defaults")]
        [SerializeField] private Transform _visualTransform;
        [SerializeField] private SpriteRenderer _visualSpriteRenderer;
        [SerializeField] private SpriteRenderer _backingAuraRenderer;
        [SerializeField] private float _hitboxWidthUnits = DefaultHitboxWidthUnits;
        [SerializeField] private float _hitboxHeightUnits = DefaultHitboxHeightUnits;
        [SerializeField] private float _perTargetCooldownSeconds = DefaultPerTargetCooldownSeconds;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];
        private readonly List<TargetCooldown> _cooldowns = new List<TargetCooldown>(4);

        private Vector2 _position;
        private Vector2 _targetPosition;
        private Vector2 _velocity;
        private float _speedUnitsPerSec = DefaultSpeedUnitsPerSec;
        private int _damage = 20;
        private int _facingDirection = 1;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;
        private Action<Health, DamageInfo> _onHit;
        private bool _initialized;

        public bool AutoTickInUnityLifecycle { get; set; } = true;
        public Vector2 Position => _position;
        public Vector2 TargetPosition => _targetPosition;
        public Vector2 Velocity => _velocity;
        public float SpeedUnitsPerSec => _speedUnitsPerSec;
        public float HitboxWidthUnits => _hitboxWidthUnits;
        public float HitboxHeightUnits => _hitboxHeightUnits;
        public bool HasReachedTarget { get; private set; }
        public int Damage => _damage;
        public SpriteRenderer VisualSpriteRenderer => _visualSpriteRenderer;
        public SpriteRenderer BackingAuraRenderer => _backingAuraRenderer;

        private void Awake()
        {
            ResolveVisualRenderers();
        }

        public void Initialize(
            Vector2 startPos,
            Vector2 targetPos,
            float speedUnitsPerSec,
            int damage,
            LayerMask targetMask,
            Action<Health, DamageInfo> onHit = null,
            float? hitboxWidthUnits = null,
            float? hitboxHeightUnits = null)
        {
            _position = startPos;
            _targetPosition = targetPos;
            _speedUnitsPerSec = Mathf.Max(0.01f, speedUnitsPerSec);
            _damage = Mathf.Max(1, damage);
            _targetMask = targetMask;
            _onHit = onHit;
            if (hitboxWidthUnits.HasValue)
            {
                _hitboxWidthUnits = Mathf.Max(0.1f, hitboxWidthUnits.Value);
            }

            if (hitboxHeightUnits.HasValue)
            {
                _hitboxHeightUnits = Mathf.Max(0.1f, hitboxHeightUnits.Value);
            }

            _contactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            _cooldowns.Clear();
            HasReachedTarget = false;

            Vector2 toTarget = _targetPosition - _position;
            float dist = toTarget.magnitude;
            if (dist <= 1e-4f)
            {
                _velocity = Vector2.zero;
                HasReachedTarget = true;
            }
            else
            {
                _facingDirection = toTarget.x < 0f ? -1 : 1;
                _velocity = (toTarget / dist) * _speedUnitsPerSec;
            }

            ResolveVisualRenderers();
            ResetVisualRotationAndSyncFacing();
            SyncTransform();
            _initialized = true;
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _initialized)
            {
                Tick(Time.deltaTime);
            }
        }

        public void Tick(float dt)
        {
            if (!_initialized || dt <= 0f)
            {
                return;
            }

            TickCooldowns(dt);

            if (!HasReachedTarget)
            {
                Vector2 toTarget = _targetPosition - _position;
                float dist = toTarget.magnitude;
                float step = _speedUnitsPerSec * dt;
                if (dist <= Mathf.Max(0.05f, step))
                {
                    _position = _targetPosition;
                    _velocity = Vector2.zero;
                    HasReachedTarget = true;
                }
                else
                {
                    _velocity = (toTarget / dist) * _speedUnitsPerSec;
                    _position += _velocity * dt;
                }

                SyncTransform();
            }

            SyncVisualFlipAndVisibility();
            EvaluateHitbox();
        }

        private void ResolveVisualRenderers()
        {
            if (_backingAuraRenderer == null)
            {
                Transform auraTr = transform.Find("BackingAura");
                if (auraTr != null)
                {
                    auraTr.TryGetComponent(out _backingAuraRenderer);
                }
            }

            if (_visualSpriteRenderer == null && _visualTransform != null)
            {
                _visualTransform.TryGetComponent(out _visualSpriteRenderer);
            }

            if (_visualSpriteRenderer == null)
            {
                SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null && renderers[i] != _backingAuraRenderer)
                    {
                        _visualSpriteRenderer = renderers[i];
                        if (_visualTransform == null)
                        {
                            _visualTransform = _visualSpriteRenderer.transform;
                        }

                        break;
                    }
                }
            }
        }

        private void ResetVisualRotationAndSyncFacing()
        {
            if (_visualTransform != null)
            {
                _visualTransform.localRotation = Quaternion.identity;
            }

            if (_backingAuraRenderer != null)
            {
                _backingAuraRenderer.transform.localRotation = Quaternion.identity;
            }

            SyncVisualFlipAndVisibility();
        }

        private void SyncVisualFlipAndVisibility()
        {
            bool flipX = _facingDirection < 0;
            if (_visualSpriteRenderer != null)
            {
                _visualSpriteRenderer.flipX = flipX;
            }

            if (_backingAuraRenderer != null)
            {
                _backingAuraRenderer.flipX = flipX;
                _backingAuraRenderer.enabled = _visualSpriteRenderer == null || _visualSpriteRenderer.enabled;
            }
        }

        public bool IsTargetOnCooldown(Health target)
        {
            if (target == null)
            {
                return false;
            }

            for (int i = 0; i < _cooldowns.Count; i++)
            {
                if (_cooldowns[i].Target == target && _cooldowns[i].Remaining > 0f)
                {
                    return true;
                }
            }

            return false;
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

        private void EvaluateHitbox()
        {
            int count = Physics2D.OverlapBox(
                _position,
                new Vector2(_hitboxWidthUnits, _hitboxHeightUnits),
                0f,
                _contactFilter,
                _hitScratch);

            for (int i = 0; i < count; i++)
            {
                Collider2D col = _hitScratch[i];
                _hitScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveHealth(col);
                if (targetHealth == null || !targetHealth.IsAlive || IsTargetOnCooldown(targetHealth))
                {
                    continue;
                }

                int pushDir = col.bounds.center.x >= _position.x ? 1 : -1;
                var info = new DamageInfo(
                    _damage,
                    pushDir,
                    knockback: 4.5f,
                    stun: 0f,
                    isCritical: false,
                    source: gameObject,
                    isProjectile: false);

                if (targetHealth.TakeDamage(info))
                {
                    SetTargetCooldown(targetHealth, _perTargetCooldownSeconds);
                    _onHit?.Invoke(targetHealth, info);
                }
            }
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
