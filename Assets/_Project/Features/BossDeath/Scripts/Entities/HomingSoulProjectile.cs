using System;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Homing soul projectile sub-entity (HomingSoul.hx).
    /// Launches at 9.0 u/s (0.4 cells/30Hz tick) with 0.225u radius (7.2 px), accelerates at 32.4 u/s^2,
    /// applies exact 30 Hz drag Pow(0.95, dt * 30), clamps turn angle to +/-120 deg relative to initialAngleRad,
    /// ignores walls, uses preallocated OverlapCircle scratch buffer, and expires at lifetime using accumulated dt.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomingSoulProjectile : MonoBehaviour
    {
        public const float DefaultRadiusUnits = 0.225f;
        public const float DefaultInitialSpeedUnitsPerSec = 9.0f;
        public const float DefaultAccelUnitsPerSecSq = 32.4f;
        public const float DefaultDragPer30HzTick = 0.95f;
        public const float MaxTurnAngleDeg = 120f;
        public const float DefaultLifetimeSeconds = 2.0f;

        private const float MaxTurnAngleRad = MaxTurnAngleDeg * Mathf.Deg2Rad;
        private const float DeadCellsTickHz = 30f;
        private const float HomingAccelSpeedRatio = 0.12f;
        private const float CometTrailDurationSeconds = 0.18f;

        private static readonly Color CometTrailStartColor = new Color32(0, 119, 255, 242); // #0077FF crisp cyan
        private static readonly Color CometTrailEndColor = new Color32(0, 119, 255, 0);
        private static readonly Color DissipateCyanColor = new Color32(0, 174, 255, 255);   // #00AEFF electric cyan

        [Header("Defaults & Feedback")]
        [SerializeField] private float _radiusUnits = DefaultRadiusUnits;
        [SerializeField] private float _dragPer30HzTick = DefaultDragPer30HzTick;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioClip _hitSfx;
        [SerializeField] private VfxDefinition _hitVfx;

        private readonly Collider2D[] _hitScratch = new Collider2D[8];

        private Transform _target;
        private Health _targetHealth;
        private Vector2 _targetOffset;
        private Vector2 _position;
        private Vector2 _velocity;
        private float _initialAngleRad;
        private float _initialSpeedUnitsPerSec = DefaultInitialSpeedUnitsPerSec;
        private float _accelUnitsPerSecSq = DefaultAccelUnitsPerSecSq;
        private float _lifetimeSeconds = DefaultLifetimeSeconds;
        private float _elapsedLifetime;
        private int _damage = 16;
        private LayerMask _targetMask;
        private ContactFilter2D _contactFilter;
        private Action<HomingSoulProjectile> _onExpiredOrHit;
        private Action<Health, DamageInfo> _onHitTarget;
        private Action<HomingSoulProjectile> _poolRelease;
        private Action<AudioClip> _externalSfxPlayer;
        private VfxSpawner _vfxSpawner;
        private TrailRenderer _trailRenderer;
        private bool _initialized;

        public bool AutoTickInUnityLifecycle { get; set; } = true;
        public bool DestroyGameObjectOnFinish { get; set; } = true;
        public Action<AudioClip> ExternalSfxPlayer { get => _externalSfxPlayer; set => _externalSfxPlayer = value; }
        public bool IsPooled => _poolRelease != null;

        public Vector2 Position => _position;
        public Vector2 Velocity => _velocity;
        public float InitialAngleRad => _initialAngleRad;
        public float RadiusUnits => _radiusUnits;
        public float ElapsedLifetime => _elapsedLifetime;
        public float LifetimeSeconds => _lifetimeSeconds;
        public int Damage => _damage;
        public bool IsExpired { get; private set; }
        public bool HasHitTarget { get; private set; }

        public static float NormalizeAngleRad(float angleRad)
        {
            while (angleRad > Mathf.PI)
            {
                angleRad -= Mathf.PI * 2f;
            }

            while (angleRad <= -Mathf.PI)
            {
                angleRad += Mathf.PI * 2f;
            }

            return angleRad;
        }

        public void SetPoolRelease(Action<HomingSoulProjectile> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        private void OnDisable()
        {
            ResolveTrailRenderer()?.Clear();
        }

        public void ReturnToPool()
        {
            _initialized = false;
            _target = null;
            _targetHealth = null;
            _onExpiredOrHit = null;
            _onHitTarget = null;
            IsExpired = true;
            HasHitTarget = false;
            ResolveTrailRenderer()?.Clear();

            if (this != null && gameObject != null)
            {
                gameObject.SetActive(false);
            }

            _poolRelease?.Invoke(this);
        }

        public void Initialize(
            Vector2 originPos,
            float initialAngleRad,
            float initialSpeedUnitsPerSec,
            float lifetime,
            int damage,
            Transform target,
            LayerMask targetMask,
            Action<HomingSoulProjectile> onExpiredOrHit = null,
            Vector2 targetOffset = default,
            AudioClip hitSfx = null,
            VfxSpawner vfxSpawner = null,
            VfxDefinition hitVfx = null,
            Action<AudioClip> playSfx = null,
            Action<Health, DamageInfo> onHitTarget = null)
        {
            _position = originPos;
            _initialAngleRad = NormalizeAngleRad(initialAngleRad);
            _initialSpeedUnitsPerSec = Mathf.Max(0.01f, initialSpeedUnitsPerSec);
            _accelUnitsPerSecSq = _initialSpeedUnitsPerSec * HomingAccelSpeedRatio * DeadCellsTickHz;
            _velocity = new Vector2(Mathf.Cos(_initialAngleRad), Mathf.Sin(_initialAngleRad)) * _initialSpeedUnitsPerSec;

            _lifetimeSeconds = Mathf.Max(0.01f, lifetime);
            _elapsedLifetime = 0f;
            _damage = Mathf.Max(1, damage);
            _target = target;
            _targetHealth = target != null ? target.GetComponentInParent<Health>() : null;
            _targetOffset = targetOffset;
            _targetMask = targetMask;
            _onExpiredOrHit = onExpiredOrHit;
            _onHitTarget = onHitTarget;

            if (hitSfx != null) _hitSfx = hitSfx;
            if (vfxSpawner != null) _vfxSpawner = vfxSpawner;
            if (hitVfx != null) _hitVfx = hitVfx;
            if (playSfx != null) _externalSfxPlayer = playSfx;

            _contactFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = _targetMask,
                useTriggers = true
            };

            IsExpired = false;
            HasHitTarget = false;
            _initialized = true;

            // Sync transform to originPos and flush any pooled trail points BEFORE enabling the GameObject
            // so pooled TrailRenderers never draw a full-arena streak from the previous death position.
            SyncTransform();
            TrailRenderer trail = ResolveTrailRenderer();
            ConfigureCometTrail(trail);
            trail?.Clear();

            if (gameObject != null && !gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            trail?.Clear();
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _initialized && !IsExpired && !HasHitTarget)
            {
                Tick(Time.deltaTime);
            }
        }

        public void Tick(float dt)
        {
            if (!_initialized || IsExpired || HasHitTarget || dt <= 0f)
            {
                return;
            }

            _elapsedLifetime += dt;

            // Exact 30 Hz exponential drag: 0.95^(dt * 30)
            float dragFactor = Mathf.Pow(Mathf.Clamp(_dragPer30HzTick, 0.01f, 1f), dt * DeadCellsTickHz);
            _velocity *= dragFactor;

            // Homing steering with +/-120 deg clamp relative to both current heading and initialAngleRad
            if (_target != null && (_targetHealth == null || _targetHealth.IsAlive))
            {
                Vector2 targetWorld = (Vector2)_target.position + _targetOffset;
                Vector2 toTarget = targetWorld - _position;
                if (toTarget.sqrMagnitude > 1e-6f)
                {
                    float curAng = _velocity.sqrMagnitude > 1e-6f
                        ? Mathf.Atan2(_velocity.y, _velocity.x)
                        : _initialAngleRad;
                    float targetAng = Mathf.Atan2(toTarget.y, toTarget.x);

                    float diffFromCur = NormalizeAngleRad(targetAng - curAng);
                    float steerAng = NormalizeAngleRad(curAng + Mathf.Clamp(diffFromCur, -MaxTurnAngleRad, MaxTurnAngleRad));

                    float diffFromInitial = NormalizeAngleRad(steerAng - _initialAngleRad);
                    steerAng = NormalizeAngleRad(_initialAngleRad + Mathf.Clamp(diffFromInitial, -MaxTurnAngleRad, MaxTurnAngleRad));

                    _velocity += new Vector2(Mathf.Cos(steerAng), Mathf.Sin(steerAng)) * (_accelUnitsPerSecSq * dt);
                    ClampVelocityHeadingToInitialCone();
                }
            }

            // Ignores walls: directly integrate world position and sweep prev->cur segment against targets
            Vector2 prevPos = _position;
            _position += _velocity * dt;
            SyncTransform();

            if (EvaluateHit(prevPos, _position))
            {
                return;
            }

            if (_elapsedLifetime + 1e-5f >= _lifetimeSeconds)
            {
                Finish(hitTarget: false);
            }
        }

        private void ClampVelocityHeadingToInitialCone()
        {
            float speed = _velocity.magnitude;
            if (speed <= 1e-6f)
            {
                return;
            }

            float velAng = Mathf.Atan2(_velocity.y, _velocity.x);
            float diffFromInitial = NormalizeAngleRad(velAng - _initialAngleRad);
            if (Mathf.Abs(diffFromInitial) > MaxTurnAngleRad)
            {
                float clampedAng = NormalizeAngleRad(
                    _initialAngleRad + Mathf.Clamp(diffFromInitial, -MaxTurnAngleRad, MaxTurnAngleRad));
                _velocity = new Vector2(Mathf.Cos(clampedAng), Mathf.Sin(clampedAng)) * speed;
            }
        }

        private bool EvaluateHit(Vector2 prevPos, Vector2 curPos)
        {
            Vector2 seg = curPos - prevPos;
            float segLen = seg.magnitude;
            int count;
            if (segLen <= 1e-4f)
            {
                count = Physics2D.OverlapCircle(curPos, _radiusUnits, _contactFilter, _hitScratch);
            }
            else
            {
                Vector2 mid = (prevPos + curPos) * 0.5f;
                float angleDeg = Mathf.Atan2(seg.y, seg.x) * Mathf.Rad2Deg;
                Vector2 capsuleSize = new Vector2(segLen + _radiusUnits * 2f, _radiusUnits * 2f);
                count = Physics2D.OverlapCapsule(mid, capsuleSize, CapsuleDirection2D.Horizontal, angleDeg, _contactFilter, _hitScratch);
            }

            for (int i = 0; i < count; i++)
            {
                Collider2D col = _hitScratch[i];
                _hitScratch[i] = null;
                if (col == null)
                {
                    continue;
                }

                Health targetHealth = ResolveHealth(col);
                if (targetHealth == null || !targetHealth.IsAlive)
                {
                    continue;
                }

                int pushDir = col.bounds.center.x >= _position.x ? 1 : -1;
                var info = new DamageInfo(
                    _damage,
                    pushDir,
                    knockback: 2.5f,
                    stun: 0f,
                    isCritical: false,
                    source: gameObject,
                    isProjectile: true);

                if (targetHealth.TakeDamage(info))
                {
                    ClearRemainingScratch(i + 1, count);
                    _onHitTarget?.Invoke(targetHealth, info);
                    PlayHitFeedback();
                    Finish(hitTarget: true);
                    return true;
                }
            }

            return false;
        }

        private void ClearRemainingScratch(int startIndex, int count)
        {
            for (int j = startIndex; j < count; j++)
            {
                _hitScratch[j] = null;
            }
        }

        private void PlayHitFeedback()
        {
            if (_hitSfx != null)
            {
                if (_externalSfxPlayer != null)
                {
                    _externalSfxPlayer(_hitSfx);
                }
                else if (_sfxSource != null && _sfxSource.isActiveAndEnabled)
                {
                    _sfxSource.PlayOneShot(_hitSfx);
                }
            }

            SpawnDissipateVfx();
        }

        private void SpawnDissipateVfx()
        {
            if (_vfxSpawner == null || _hitVfx == null)
            {
                return;
            }

            PooledVfx vfx = _vfxSpawner.PlayHandle(_hitVfx, _position, flipX: false, scale: 0.95f);
            vfx?.SetTintOverride(DissipateCyanColor);
        }

        private void Finish(bool hitTarget)
        {
            if (IsExpired || HasHitTarget)
            {
                return;
            }

            HasHitTarget = hitTarget;
            IsExpired = !hitTarget;
            _initialized = false;

            if (!hitTarget)
            {
                SpawnDissipateVfx();
            }

            Action<HomingSoulProjectile> callback = _onExpiredOrHit;
            _onExpiredOrHit = null;
            callback?.Invoke(this);

            if (_poolRelease != null)
            {
                _target = null;
                _targetHealth = null;
                ResolveTrailRenderer()?.Clear();
                if (this != null && gameObject != null)
                {
                    gameObject.SetActive(false);
                }

                _poolRelease(this);
                return;
            }

            if (DestroyGameObjectOnFinish && this != null && gameObject != null)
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

        private static Health ResolveHealth(Collider2D col)
        {
            if (col.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target is Health hurtHealth)
            {
                return hurtHealth;
            }

            return col.GetComponentInParent<Health>();
        }

        private static void ConfigureCometTrail(TrailRenderer trail)
        {
            if (trail == null)
            {
                return;
            }

            trail.time = CometTrailDurationSeconds;
            trail.startColor = CometTrailStartColor;
            trail.endColor = CometTrailEndColor;
            trail.widthCurve = new AnimationCurve(
                new Keyframe(0f, 0.20f),
                new Keyframe(0.45f, 0.11f),
                new Keyframe(1f, 0.0f));
            trail.widthMultiplier = 1f;
        }

        private TrailRenderer ResolveTrailRenderer()
        {
            if (_trailRenderer == null && this != null)
            {
                _trailRenderer = GetComponent<TrailRenderer>();
                if (_trailRenderer == null)
                {
                    _trailRenderer = GetComponentInChildren<TrailRenderer>(true);
                }
            }

            return _trailRenderer;
        }

        private void SyncTransform()
        {
            transform.position = new Vector3(_position.x, _position.y, transform.position.z);
            if (_velocity.sqrMagnitude > 1e-6f)
            {
                float angleDeg = Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            }
        }
    }
}
