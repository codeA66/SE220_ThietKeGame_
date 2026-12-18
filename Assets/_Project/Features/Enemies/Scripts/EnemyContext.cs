using System;
using DeadCells.Combat;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.Enemies
{
    /// <summary>
    /// Data and helpers shared by every enemy state: body, sensors, facing, cooldowns and hit tests.
    /// </summary>
    public class EnemyContext
    {
        private const float GroundProbe = 0.08f;
        private const float WallProbe = 0.15f;
        private const float LedgeProbeDepth = 0.6f;
        private const float PlayerChestHeight = 0.8f;

        public const float StunDecayWindowSeconds = 3.5f;
        public const int HeavyMobHealthThreshold = 80;
        public const float PoiseHyperArmorSeconds = 1.2f;
        public const float PoiseBreakKnockbackThreshold = 9.0f;

        private readonly Rigidbody2D _body;
        private readonly BoxCollider2D _collider;
        private readonly LayerMask _groundMask;
        private readonly LayerMask _solidWallMask;
        private readonly ContactFilter2D _groundFilter;
        private readonly ContactFilter2D _solidWallFilter;
        private readonly RaycastHit2D[] _probeHits = new RaycastHit2D[4];
        private readonly HitQuery _hits;
        private readonly float[] _skillReadyTime;
        private float _turnTimer;
        private int _recentStunCount;
        private float _lastStunTime = float.NegativeInfinity;
        private float _poiseHyperArmorUntil = float.NegativeInfinity;

        public EnemyContext(Rigidbody2D body, BoxCollider2D collider, EnemyAnimator animator, Health health,
            EnemyData data, LayerMask groundMask, LayerMask attackTargets)
        {
            _body = body;
            _collider = collider;
            Animator = animator;
            Health = health;
            Data = data;
            _groundMask = groundMask;
            int oneWayLayer = LayerMask.NameToLayer("OneWayPlatform");
            int oneWayBit = oneWayLayer >= 0 ? (1 << oneWayLayer) : (1 << 9);
            _solidWallMask = groundMask.value & ~oneWayBit;
            _groundFilter = new ContactFilter2D { useTriggers = false };
            _groundFilter.SetLayerMask(_groundMask);
            _solidWallFilter = new ContactFilter2D { useTriggers = false };
            _solidWallFilter.SetLayerMask(_solidWallMask);
            _hits = new HitQuery(attackTargets, _solidWallMask);
            _skillReadyTime = new float[data.Skills.Length];
        }

        public EnemyAnimator Animator { get; }
        public Health Health { get; }
        public EnemyData Data { get; }
        public GameObject Owner => _body.gameObject;
        public LayerMask GroundMask => _groundMask;

        public Transform Player { get; set; }
        public ProjectileSpawner Projectiles { get; set; }
        public VfxSpawner Vfx { get; set; }

        public int Facing { get; private set; } = 1;
        public bool IsGrounded { get; private set; }
        public DamageInfo LastDamage { get; set; }
        /// <summary>Index into Data.Skills of the skill being performed.</summary>
        public int CurrentSkill { get; set; }
        public float NextBackstepTime { get; set; }
        public float NextTeleportTime { get; set; }
        public float LastStunScale { get; set; } = 1f;
        public bool HasPoiseHyperArmor => Time.time < _poiseHyperArmorUntil;

        public Vector2 Position => _body.position;
        public Vector2 Velocity => _body.linearVelocity;
        public Bounds Bounds => _collider.bounds;

        public void RefreshFrame()
        {
            var b = _collider.bounds;
            LayerMask mask = _body.linearVelocity.y > 0.05f ? _solidWallMask : _groundMask;
            float width = Mathf.Max(0.05f, b.size.x - 0.02f);
            IsGrounded = Physics2D.BoxCast(new Vector2(b.center.x, b.min.y + 0.02f), new Vector2(width, 0.04f),
                0f, Vector2.down, GroundProbe, mask);
        }

        // ---------- Skills ----------

        public bool IsSkillReady(int index) => Time.time >= _skillReadyTime[index];

        public void StartSkillCooldown(int index) => _skillReadyTime[index] = Time.time + Data.Skills[index].Cooldown;

        public void StartPartialSkillCooldown(int index, float fraction, float minSeconds = 0.35f)
        {
            if (index < 0 || index >= _skillReadyTime.Length)
                return;
            float partial = Mathf.Max(minSeconds, Data.Skills[index].Cooldown * Mathf.Clamp01(fraction));
            _skillReadyTime[index] = Mathf.Max(_skillReadyTime[index], Time.time + partial);
        }

        public bool HasSolidWallBetween(Vector2 from, Vector2 to) =>
            Physics2D.Linecast(from, to, _solidWallFilter, _probeHits) > 0;

        /// <summary>
        /// Evaluates heavy-mob diminishing stun resistance and poise hyper-armor.
        /// Fragile mobs (&lt; 80 HP) always stagger; crits, explicit stuns, and heavy-knockback hits
        /// (&gt;= 9.0 u/s, e.g. Impact variant Hit 2/3) always shatter poise and clear hyper-armor.
        /// </summary>
        public bool TryConsumeHitStun(in DamageInfo info, out float stunScale) =>
            TryConsumeHitStun(info, Time.time, out stunScale);

        public bool TryConsumeHitStun(in DamageInfo info, float now, out float stunScale)
        {
            if (Data == null || Data.MaxHealth < HeavyMobHealthThreshold)
            {
                stunScale = 1f;
                LastStunScale = 1f;
                return true;
            }

            if (info.IsCritical || info.Stun > 0f || info.Knockback >= PoiseBreakKnockbackThreshold)
            {
                _poiseHyperArmorUntil = float.NegativeInfinity;
                _recentStunCount = 0;
                _lastStunTime = now;
                stunScale = 1f;
                LastStunScale = 1f;
                return true;
            }

            if (now < _poiseHyperArmorUntil)
            {
                stunScale = 0f;
                LastStunScale = 0f;
                return false;
            }

            if (now - _lastStunTime > StunDecayWindowSeconds)
                _recentStunCount = 0;

            _recentStunCount++;
            _lastStunTime = now;

            if (_recentStunCount == 1)
                stunScale = 1.0f;
            else if (_recentStunCount == 2)
                stunScale = 0.65f;
            else if (_recentStunCount == 3)
                stunScale = 0.35f;
            else
            {
                _recentStunCount = 0;
                _poiseHyperArmorUntil = now + PoiseHyperArmorSeconds;
                stunScale = 0f;
                LastStunScale = 0f;
                return false;
            }

            LastStunScale = stunScale;
            return true;
        }

        /// <summary>First skill whose range contains the player's distance and whose cooldown is over, or -1.</summary>
        public int PickSkill(float distance) => PickSkill(distance, Player == null ? 0f : VerticalDistanceToPlayer);

        public int PickSkill(float distance, float verticalDistance)
        {
            var skills = Data.Skills;
            for (int i = 0; i < skills.Length; i++)
            {
                var skill = skills[i];
                if (!IsSkillReady(i) || distance < skill.MinRange || distance > skill.MaxRange)
                    continue;
                if (RequiresVerticalAlignment(skill) && verticalDistance > GetVerticalReach(skill))
                    continue;
                return i;
            }
            return -1;
        }

        private static bool RequiresVerticalAlignment(EnemyData.Skill skill) =>
            skill.Kind == EnemyAttackKind.Melee || skill.Kind == EnemyAttackKind.Dash || skill.Kind == EnemyAttackKind.Lunge;

        private static float GetVerticalReach(EnemyData.Skill skill)
        {
            float baseHeight = skill.HitHeight > 0f ? skill.HitHeight : 1.5f;
            if (skill.Kind == EnemyAttackKind.Lunge && skill.LungeUpSpeed > 0f)
                return baseHeight + 0.5f;
            return baseHeight;
        }

        // ---------- Player sensing ----------

        public float DistanceToPlayer => Player == null ? float.PositiveInfinity : Mathf.Abs(Player.position.x - Position.x);

        public float VerticalDistanceToPlayer => Player == null ? float.PositiveInfinity : Mathf.Abs(Player.position.y - Position.y);

        public int DirectionToPlayer => Player == null || Player.position.x >= Position.x ? 1 : -1;

        /// <summary>Within range, roughly the same height, and (unless SeeThroughWalls) not behind a wall.</summary>
        public bool CanSeePlayer(float range)
        {
            if (Player == null || !Player.gameObject.activeInHierarchy)
                return false;
            Vector2 eye = new Vector2(Position.x, _collider.bounds.center.y);
            Vector2 target = new Vector2(Player.position.x, Player.position.y + PlayerChestHeight);
            if (Mathf.Abs(target.x - eye.x) > range || Mathf.Abs(Player.position.y - Position.y) > Data.MaxHeightDiff)
                return false;
            return Data.SeeThroughWalls || Physics2D.Linecast(eye, target, _solidWallFilter, _probeHits) == 0;
        }

        // ---------- Facing ----------

        public void Face(int direction)
        {
            if (direction == 0)
                return;
            Facing = direction;
            _turnTimer = 0f;
            Animator.Renderer.flipX = direction < 0;
        }

        /// <summary>
        /// Turns toward a direction after Data.TurnDelay seconds of wanting to (instant when 0).
        /// Returns true once facing that way.
        /// </summary>
        public bool TurnToward(int direction) => TurnToward(direction, Time.deltaTime);

        /// <summary>Deterministic overload for EditMode tests driving TurnDelay with explicit deltaTime.</summary>
        public bool TurnToward(int direction, float deltaTime)
        {
            if (direction == 0 || direction == Facing)
            {
                _turnTimer = 0f;
                return true;
            }
            _turnTimer += deltaTime;
            if (_turnTimer < Data.TurnDelay)
                return false;
            Face(direction);
            return true;
        }

        // ---------- Movement ----------

        public void SetHorizontalVelocity(float x) => _body.linearVelocity = new Vector2(x, _body.linearVelocity.y);

        public void SetVelocity(Vector2 v) => _body.linearVelocity = v;

        public void Teleport(Vector2 feet)
        {
            _body.position = feet;
            _body.linearVelocity = Vector2.zero;
        }

        public bool IsWallAhead(int dir)
        {
            var b = _collider.bounds;
            return Physics2D.BoxCast(b.center, new Vector2(0.05f, b.size.y * 0.8f), 0f, new Vector2(dir, 0f),
                b.extents.x + WallProbe, _solidWallMask);
        }

        public bool IsGroundAhead(int dir)
        {
            var b = _collider.bounds;
            var origin = new Vector2(b.center.x + dir * (b.extents.x + WallProbe), b.min.y + 0.05f);
            return Physics2D.Raycast(origin, Vector2.down, LedgeProbeDepth, _groundMask);
        }

        /// <summary>Checks whether non-trigger walkable ground exists ahead within maxDepth below the feet.</summary>
        public bool HasGroundAheadWithin(int dir, float maxDepth)
        {
            var b = _collider.bounds;
            var origin = new Vector2(b.center.x + dir * (b.extents.x + WallProbe), b.min.y + 0.05f);
            return Physics2D.Raycast(origin, Vector2.down, _groundFilter, _probeHits, maxDepth) > 0;
        }

        /// <summary>Can keep walking that way without hitting a wall or walking off a ledge.</summary>
        public bool CanWalk(int dir) => !IsWallAhead(dir) && IsGroundAhead(dir);

        /// <summary>Solid ground at a point and room for this body to stand there.</summary>
        public bool CanStandAt(Vector2 feet)
        {
            var size = _collider.size;
            if (!Physics2D.Raycast(feet + Vector2.up * 0.2f, Vector2.down, 0.6f, _groundMask))
                return false;
            return !Physics2D.OverlapBox(feet + new Vector2(0f, size.y * 0.5f + 0.05f), size * 0.9f, 0f, _solidWallMask);
        }

        public void SetPhysicsActive(bool active)
        {
            _body.simulated = active;
            _collider.enabled = active;
        }

        // Raised the moment a dead enemy disappears, just before its object is switched off.
        public event Action Vanished;

        public void Vanish()
        {
            Vanished?.Invoke();
            Owner.SetActive(false);
        }

        // ---------- Attacks ----------

        public void BeginSwing() => _hits.ResetSwing();

        /// <summary>Damages the player in a box in front of the enemy's centre. Returns hits.</summary>
        public int Strike(EnemyData.Skill skill)
        {
            var b = _collider.bounds;
            var center = new Vector2(b.center.x + Facing * skill.HitReach * 0.5f, b.min.y + skill.HitHeight * 0.5f);
            var info = new DamageInfo(skill.Damage, Facing, skill.Knockback, skill.StunDealt, false, Owner);
            return _hits.Strike(center, new Vector2(skill.HitReach, skill.HitHeight), info, lineOfSightOrigin: (Vector2)b.center);
        }
    }
}
