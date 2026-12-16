using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.Enemies
{
    /// <summary>
    /// Pooled enemy projectile. Straight: flies until it hits a target or a wall (arrow).
    /// Lob: ballistic with gravity, bounces, explodes when the fuse runs out (grenade).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class Projectile : MonoBehaviour
    {
        public enum Mode { Straight, Lob }

        [SerializeField] private Mode _mode;
        [SerializeField] private SpriteRenderer _renderer;
        [Tooltip("Lob: blink colour during the last part of the fuse.")]
        [SerializeField] private Color _warnColor = new Color(1f, 0.3f, 0.3f);
        [SerializeField] private float _maxLifetime = 4f;

        private const int MaxBlastResults = 16;
        private const float StraightSweepRadius = 0.06f;

        private Rigidbody2D _body;
        private Action<Projectile> _release;
        private VfxSpawner _vfx;
        private readonly Collider2D[] _blastResults = new Collider2D[MaxBlastResults];
        private readonly RaycastHit2D[] _sweepHits = new RaycastHit2D[MaxBlastResults];
        private readonly HashSet<IDamageable> _blastHitTargets = new();
        private ContactFilter2D _blastFilter;
        private ContactFilter2D _obstacleFilter;
        private LayerMask _targets;
        private LayerMask _ground;
        private LayerMask _straightObstacles;
        private GameObject _owner;
        private int _damage;
        private float _knockback;
        private float _blastRadius;
        private VfxDefinition _blastVfx;
        private float _timer;
        private float _fuse;
        private float _fuseTimer;
        private bool _landed;
        private bool _live;
        private Color _baseColor;
        private TrailRibbon _trail;

        public Mode Kind => _mode;
        public bool IsLive => _live;

        public void Setup(Action<Projectile> release, VfxSpawner vfx, LayerMask targets, LayerMask ground)
        {
            int oneWayLayer = LayerMask.NameToLayer("OneWayPlatform");
            int oneWayBit = oneWayLayer >= 0 ? (1 << oneWayLayer) : (1 << 9);
            LayerMask straightObstacles = ground.value & ~oneWayBit;
            Setup(release, vfx, targets, ground, straightObstacles);
        }

        public void Setup(Action<Projectile> release, VfxSpawner vfx, LayerMask targets, LayerMask ground, LayerMask straightObstacles)
        {
            _body = GetComponent<Rigidbody2D>();
            _release = release;
            _vfx = vfx;
            _targets = targets;
            _ground = ground;
            _straightObstacles = straightObstacles;
            _blastFilter = new ContactFilter2D { useTriggers = true };
            _blastFilter.SetLayerMask(targets);
            _obstacleFilter = new ContactFilter2D { useTriggers = false };
            _obstacleFilter.SetLayerMask(straightObstacles);
            _baseColor = _renderer != null ? _renderer.color : Color.white;
            if (_renderer != null && _renderer.sortingLayerID == 0)
            {
                int vfxLayerId = SortingLayer.NameToID("VFX");
                if (vfxLayerId != 0)
                    _renderer.sortingLayerID = vfxLayerId;
            }
            if (_mode == Mode.Straight && _renderer != null && _trail == null)
            {
                // Hostile arrows streak ember-to-red so they read apart from the player's cream ones.
                _trail = gameObject.AddComponent<TrailRibbon>();
                _trail.Setup(new Color32(255, 150, 70, 255), new Color32(190, 30, 30, 255), 2f / 32f, 0.1f, _renderer, unlit: true);
            }
        }

        public void LaunchStraight(Vector2 position, Vector2 velocity, int damage, float knockback, GameObject owner)
        {
            Begin(position, velocity, damage, knockback, owner);
            _body.gravityScale = 0f;
            AlignToVelocity(velocity);
        }

        public void LaunchLob(Vector2 position, Vector2 velocity, int damage, float fuse, float blastRadius,
            VfxDefinition blastVfx, GameObject owner)
        {
            Begin(position, velocity, damage, 0f, owner);
            _body.gravityScale = 1f;
            _fuse = fuse;
            _blastRadius = blastRadius;
            _blastVfx = blastVfx;
            transform.rotation = Quaternion.identity;
            if (_renderer != null)
                _renderer.flipY = false;
        }

        private void Begin(Vector2 position, Vector2 velocity, int damage, float knockback, GameObject owner)
        {
            transform.position = position;
            if (_body != null)
                _body.position = position;
            _damage = damage;
            _knockback = knockback;
            _owner = owner;
            _timer = 0f;
            _fuseTimer = 0f;
            _landed = false;
            _live = true;
            if (_renderer != null)
                _renderer.color = _baseColor;
            gameObject.SetActive(true);
            _body.linearVelocity = velocity;
            _body.angularVelocity = 0f;
            if (_trail != null)
            {
                _trail.Clear();
                _trail.Emitting = true;
            }
        }

        private void Update()
        {
            if (!_live)
                return;
            _timer += Time.deltaTime;

            if (_mode == Mode.Lob)
            {
                // Wiki: bombs "detonate after a delay upon landing". Blink while the fuse burns.
                if (_landed)
                {
                    _fuseTimer += Time.deltaTime;
                    if (_renderer != null)
                        _renderer.color = Mathf.Repeat(_fuseTimer * 8f, 1f) < 0.5f ? _warnColor : _baseColor;
                    if (_fuseTimer >= _fuse)
                        Explode();
                }
                else if (_timer >= _maxLifetime)
                {
                    Explode();
                }
            }
            else if (_timer >= _maxLifetime)
            {
                Finish();
            }
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (_live && _mode == Mode.Lob && (_ground.value & (1 << collision.gameObject.layer)) != 0)
            {
                _landed = true;
                CombatAudioHub.Play(SfxId.GrenadeBounce, 0.65f);
            }
        }

        private void FixedUpdate()
        {
            if (!_live || _mode != Mode.Straight)
                return;

            Vector2 velocity = _body != null ? _body.linearVelocity : Vector2.zero;
            if (velocity.sqrMagnitude > 0.01f)
                AlignToVelocity(velocity);

            Vector2 origin = _body != null ? _body.position : (Vector2)transform.position;
            Vector2 step = velocity * Time.fixedDeltaTime;
            float dist = step.magnitude;
            if (dist <= 0.00001f)
                return;

            Vector2 dir = step / dist;
            bool hasObstacle = false;
            RaycastHit2D nearestObstacle = default;
            float nearestObstacleDist = float.PositiveInfinity;

            if (_straightObstacles.value != 0)
            {
                int obstacleCount = Physics2D.Raycast(origin, dir, _obstacleFilter, _sweepHits, dist);
                for (int i = 0; i < obstacleCount; i++)
                {
                    var col = _sweepHits[i].collider;
                    if (col == null || col.gameObject == _owner || col.gameObject == gameObject || _sweepHits[i].distance >= nearestObstacleDist)
                        continue;
                    hasObstacle = true;
                    nearestObstacle = _sweepHits[i];
                    nearestObstacleDist = _sweepHits[i].distance;
                }
            }

            if (_targets.value != 0)
            {
                int targetCount = Physics2D.CircleCast(origin, StraightSweepRadius, dir, _blastFilter, _sweepHits, dist);
                Hurtbox nearestHurtbox = null;
                RaycastHit2D nearestTarget = default;
                float nearestTargetDist = nearestObstacleDist;
                for (int i = 0; i < targetCount; i++)
                {
                    var col = _sweepHits[i].collider;
                    if (col == null || col.gameObject == _owner || col.gameObject == gameObject)
                        continue;
                    float hitDist = _sweepHits[i].distance;
                    if (nearestHurtbox != null ? hitDist >= nearestTargetDist : hitDist > nearestObstacleDist)
                        continue;
                    if (!col.TryGetComponent<Hurtbox>(out var hurtbox) || hurtbox.Target == null || !hurtbox.Target.IsAlive)
                        continue;
                    nearestHurtbox = hurtbox;
                    nearestTarget = _sweepHits[i];
                    nearestTargetDist = hitDist;
                }

                if (nearestHurtbox != null)
                {
                    int hitDir = velocity.x >= 0f ? 1 : -1;
                    bool hit = nearestHurtbox.Target.TakeDamage(new DamageInfo(_damage, hitDir, _knockback, 0f, false, _owner, isProjectile: true));
                    if (hit)
                    {
                        transform.position = nearestTarget.distance > 0f ? nearestTarget.point : origin;
                        Finish();
                        return;
                    }
                }
            }

            if (hasObstacle)
            {
                Vector2 impactPoint = nearestObstacle.distance > 0f ? nearestObstacle.point : origin;
                transform.position = impactPoint;
                if (_vfx != null)
                    _vfx.Play(GeneratedVfx.ArrowImpact, impactPoint, velocity.x > 0f);
                Finish();
            }
        }

        private void AlignToVelocity(Vector2 velocity)
        {
            if (velocity.sqrMagnitude <= 1e-6f)
            {
                transform.rotation = Quaternion.identity;
                if (_renderer != null)
                    _renderer.flipY = false;
                return;
            }

            float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
            if (_renderer != null)
                _renderer.flipY = velocity.x < 0f;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!_live || _mode != Mode.Straight)
                return;

            int layerBit = 1 << other.gameObject.layer;
            if ((_targets.value & layerBit) != 0 && other.TryGetComponent<Hurtbox>(out var hurtbox) && hurtbox.Target != null && hurtbox.Target.IsAlive)
            {
                int dir = _body.linearVelocity.x >= 0f ? 1 : -1;
                bool hit = hurtbox.Target.TakeDamage(new DamageInfo(_damage, dir, _knockback, 0f, false, _owner, isProjectile: true));
                if (hit)
                    Finish();
            }
            else if (!other.isTrigger && (_straightObstacles.value & layerBit) != 0)
            {
                // Debris bursts back off the wall, against the arrow's flight.
                if (_vfx != null)
                    _vfx.Play(GeneratedVfx.ArrowImpact, transform.position, _body.linearVelocity.x > 0f);
                Finish();
            }
        }

        private void Explode()
        {
            _blastHitTargets.Clear();
            Vector2 center = transform.position;
            int count = Physics2D.OverlapCircle(center, _blastRadius, _blastFilter, _blastResults);
            for (int i = 0; i < count; i++)
            {
                if (!_blastResults[i].TryGetComponent<Hurtbox>(out var hurtbox))
                    continue;
                var target = hurtbox.Target;
                if (target == null || !target.IsAlive)
                    continue;
                Vector2 targetPos = _blastResults[i].bounds.center;
                if (Physics2D.Linecast(center, targetPos, _obstacleFilter, _sweepHits) > 0)
                    continue;
                if (!_blastHitTargets.Add(target))
                    continue;
                int dir = targetPos.x >= center.x ? 1 : -1;
                target.TakeDamage(new DamageInfo(_damage, dir, 5f, 0f, false, _owner, isProjectile: true));
            }
            if (_vfx != null)
                _vfx.Play(_blastVfx, center);
            CombatAudioHub.Play(SfxId.GrenadeExplode, 0.90f);
            Finish();
        }

        private void OnDisable()
        {
            if (_live)
                Finish();
        }

        private void Finish()
        {
            if (!_live)
                return;
            _live = false;
            if (_trail != null)
                _trail.Emitting = false;
            if (_body != null)
                _body.linearVelocity = Vector2.zero;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
            _release?.Invoke(this);
        }
    }
}
