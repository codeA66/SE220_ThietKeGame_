using System;
using System.Collections.Generic;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using UnityEngine;
using UnityEngine.Pool;

namespace DeadCells.Player
{
    /// <summary>Owns the bow's ammunition, shot sequence and pooled arrows. Charging lives in the FSM.</summary>
    public class PlayerBow : MonoBehaviour
    {
        private const float UpwardAimRangeX = 9.6f;
        private const float UpwardAimCeilingY = 6.0f;
        private const float UpwardAimMaxAngleDeg = 50f;
        private static readonly Vector2 PointBlankBoxSize = new Vector2(0.24f, 0.28f);

        [SerializeField] private BowWeaponData _data;
        [SerializeField] private RecoverableArrow _arrowPrefab;

        private readonly List<RecoverableArrow> _activeArrows = new();
        private readonly Collider2D[] _aimResults = new Collider2D[16];
        private readonly RaycastHit2D[] _losHits = new RaycastHit2D[4];
        private readonly RaycastHit2D[] _pointBlankHits = new RaycastHit2D[8];
        private ContactFilter2D _aimFilter;
        private ContactFilter2D _solidGroundFilter;
        private ObjectPool<RecoverableArrow> _pool;
        private PlayerRunStats _stats;
        private LayerMask _targets;
        private LayerMask _ground;
        private LayerMask _solidGround;
        private int _nextShot;
        private float _comboExpiresAt = float.NegativeInfinity;
        private float _readyAt = float.NegativeInfinity;

        public BowWeaponData Data => _data;
        public int Ammo { get; private set; }
        public float TempoMultiplier => _stats != null ? _stats.TacticsDrawSpeedMultiplier : 1f;
        public bool CanShoot => _pool != null && Ammo > 0 && Time.time >= _readyAt;
        public event Action<int, int> AmmoChanged;
        public event Action<DamageInfo> HitDealt;
        /// <summary>An arrow left the bow. Arguments: muzzle position, facing, combo finisher.</summary>
        public event Action<Vector2, int, bool> Fired;
        /// <summary>An arrow hit a wall or floor. Arguments: impact point, flight direction, combo finisher.</summary>
        public event Action<Vector2, int, bool> ArrowWorldHit;

        public void Initialize(LayerMask targets, LayerMask ground, PlayerRunStats stats)
        {
            if (_pool != null)
                throw new InvalidOperationException("PlayerBow is already initialized.");
            if (_data == null || !_data.IsValid || _arrowPrefab == null)
                throw new InvalidOperationException("PlayerBow requires valid bow data and an arrow prefab.");
            _targets = targets;
            _ground = ground;
            int oneWayLayer = LayerMask.NameToLayer("OneWayPlatform");
            int oneWayBit = oneWayLayer >= 0 ? (1 << oneWayLayer) : (1 << 9);
            _solidGround = ground.value & ~oneWayBit;
            _solidGroundFilter = new ContactFilter2D { useTriggers = false };
            _solidGroundFilter.SetLayerMask(_solidGround);
            _aimFilter = new ContactFilter2D { useTriggers = true };
            _aimFilter.SetLayerMask(targets);
            _stats = stats;
            _pool = new ObjectPool<RecoverableArrow>(CreateArrow, null, ReleaseArrow, DestroyArrow,
                collectionCheck: true, defaultCapacity: _data.AmmoCapacity, maxSize: _data.AmmoCapacity);
            Ammo = _data.AmmoCapacity;
            // Prewarm without firing or reserving ammunition.
            var arrows = new RecoverableArrow[_data.AmmoCapacity];
            for (int i = 0; i < arrows.Length; i++)
                arrows[i] = _pool.Get();
            foreach (var arrow in arrows)
                _pool.Release(arrow);
        }

        public BowWeaponData.Shot GetNextShot(RangedVariant variant = RangedVariant.Standard)
        {
            if (Time.time > _comboExpiresAt)
                _nextShot = 0;
            return _data.GetShot(_nextShot, variant);
        }

        public bool TryFire(Vector2 feet, int facing, bool crouching, BowWeaponData.Shot shot, bool isCritical = false)
        {
            if (!CanShoot)
                return false;
            Vector2 offset = _data.GetMuzzleOffset(crouching);
            offset.x *= facing;
            Vector2 origin = feet + offset;
            Vector2 bodyOrigin = new Vector2(feet.x, origin.y);
            if (TryLinecastSolid(bodyOrigin, origin, out RaycastHit2D wallHit))
                origin = wallHit.point - new Vector2(facing * 0.02f, 0f);
            Vector2 spawnOrigin = ResolvePointBlankSpawnOrigin(bodyOrigin, origin, feet, facing, crouching);
            Vector2 aimDir = ResolveAimDirection(spawnOrigin, feet, facing, crouching);
            // The last shot of the combo is the heavy finisher (DC: 60 damage vs 35 and 40).
            bool heavy = _data.ShotCount > 1 && _nextShot == _data.ShotCount - 1;
            var arrow = _pool.Get();
            _activeArrows.Add(arrow);
            Ammo--;
            _nextShot = (_nextShot + 1) % _data.ShotCount;
            _comboExpiresAt = Time.time + _data.ComboResetTime;
            _readyAt = Time.time + shot.Cooldown * TempoMultiplier;
            int damage = _stats.ScaleDamage(shot.Damage, _data.ScalingStat);
            if (isCritical)
                damage = Mathf.Max(1, Mathf.RoundToInt(damage * WeaponData.DefaultCritMultiplier));
            arrow.Launch(spawnOrigin, aimDir, _data, damage, _targets, _ground, gameObject, heavy, isCritical);
            CombatAudioHub.Play(SfxId.BowRelease, 0.80f);
            Fired?.Invoke(spawnOrigin, facing, heavy);
            AmmoChanged?.Invoke(Ammo, _data.AmmoCapacity);
            return true;
        }

        private Vector2 ResolvePointBlankSpawnOrigin(Vector2 bodyOrigin, Vector2 muzzleOrigin, Vector2 feet, int facing, bool crouching)
        {
            Vector2 delta = muzzleOrigin - bodyOrigin;
            float dist = delta.magnitude;
            if (dist <= 0.001f)
                return muzzleOrigin;

            Vector2 dir = delta / dist;
            int sweepCount = Physics2D.BoxCast(bodyOrigin, PointBlankBoxSize, 0f, dir, _aimFilter, _pointBlankHits, dist);
            for (int i = 0; i < sweepCount; i++)
            {
                var col = _pointBlankHits[i].collider;
                if (col == null || col.gameObject == gameObject)
                    continue;
                if (!col.TryGetComponent<Hurtbox>(out var hurtbox) || hurtbox.Target is not Health health || !health.IsAlive)
                    continue;
                Vector2 checkPoint = _pointBlankHits[i].distance > 0f ? _pointBlankHits[i].point : bodyOrigin;
                if (TryLinecastSolid(bodyOrigin, checkPoint, out _))
                    continue;
                return bodyOrigin;
            }

            if (!crouching)
            {
                float spanX = Mathf.Abs(muzzleOrigin.x - feet.x);
                float spanY = Mathf.Max(PointBlankBoxSize.y, bodyOrigin.y - feet.y);
                var boxCenter = new Vector2((feet.x + muzzleOrigin.x) * 0.5f, feet.y + spanY * 0.5f);
                int lowCount = Physics2D.OverlapBox(boxCenter, new Vector2(spanX, spanY), 0f, _aimFilter, _aimResults);
                for (int i = 0; i < lowCount; i++)
                {
                    var col = _aimResults[i];
                    if (col == null || col.gameObject == gameObject)
                        continue;
                    if (!col.TryGetComponent<Hurtbox>(out var hurtbox) || hurtbox.Target is not Health health || !health.IsAlive)
                        continue;
                    var bounds = col.bounds;
                    if ((bounds.center.x - feet.x) * facing < 0f)
                        continue;
                    if (TryLinecastSolid(bodyOrigin, bounds.center, out _))
                        continue;
                    return bodyOrigin;
                }
            }

            return muzzleOrigin;
        }

        private bool TryLinecastSolid(Vector2 from, Vector2 to, out RaycastHit2D nearestHit)
        {
            int count = Physics2D.Linecast(from, to, _solidGroundFilter, _losHits);
            nearestHit = default;
            float bestDist = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (_losHits[i].collider == null || _losHits[i].distance >= bestDist)
                    continue;
                bestDist = _losHits[i].distance;
                nearestHit = _losHits[i];
                found = true;
            }
            return found;
        }

        public Vector2 ResolveAimDirection(Vector2 origin, Vector2 feet, int facing, bool crouching)
        {
            Vector2 straight = Vector2.right * facing;
            if (crouching)
                return straight;

            int count = Physics2D.OverlapBox(
                new Vector2(feet.x + facing * 5.0f, feet.y + 0.65f),
                new Vector2(9.6f, 1.3f),
                0f,
                _aimFilter,
                _aimResults);

            Collider2D bestLowTarget = null;
            float bestDistSq = float.PositiveInfinity;
            float minY = origin.y - 0.14f;
            float maxY = origin.y + 0.14f;

            for (int i = 0; i < count; i++)
            {
                var col = _aimResults[i];
                if (col == null || !col.TryGetComponent<Hurtbox>(out var hurtbox) || hurtbox.Target == null || !hurtbox.Target.IsAlive)
                    continue;

                var bounds = col.bounds;
                if ((bounds.center.x - origin.x) * facing <= 0f)
                    continue;

                if (TryLinecastSolid(origin, bounds.center, out _))
                    continue;

                if (bounds.max.y >= minY && bounds.min.y <= maxY)
                    return straight;

                if (bounds.max.y < minY)
                {
                    float distSq = ((Vector2)bounds.center - origin).sqrMagnitude;
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestLowTarget = col;
                    }
                }
            }

            if (bestLowTarget != null)
                return ((Vector2)bestLowTarget.bounds.center - origin).normalized;

            int highCount = Physics2D.OverlapBox(
                new Vector2(origin.x + facing * (UpwardAimRangeX * 0.5f), origin.y + UpwardAimCeilingY * 0.5f),
                new Vector2(UpwardAimRangeX, UpwardAimCeilingY),
                0f,
                _aimFilter,
                _aimResults);

            Collider2D bestHighTarget = null;
            float bestHighDistSq = float.PositiveInfinity;

            for (int i = 0; i < highCount; i++)
            {
                var col = _aimResults[i];
                if (col == null || !col.TryGetComponent<Hurtbox>(out var hurtbox) || hurtbox.Target == null || !hurtbox.Target.IsAlive)
                    continue;

                var bounds = col.bounds;
                float dx = bounds.center.x - origin.x;
                if (dx * facing <= 0.2f)
                    continue;

                if (bounds.center.y <= maxY || bounds.center.y > origin.y + UpwardAimCeilingY)
                    continue;

                float dy = bounds.center.y - origin.y;
                if (Mathf.Atan2(dy, Mathf.Abs(dx)) * Mathf.Rad2Deg > UpwardAimMaxAngleDeg)
                    continue;

                if (TryLinecastSolid(origin, bounds.center, out _))
                    continue;

                float distSq = dx * dx + dy * dy;
                if (distSq < bestHighDistSq)
                {
                    bestHighDistSq = distSq;
                    bestHighTarget = col;
                }
            }

            if (bestHighTarget != null)
                return ((Vector2)bestHighTarget.bounds.center - origin).normalized;

            return straight;
        }

        public void ResetShots()
        {
            if (_pool == null)
                return;
            while (_activeArrows.Count > 0)
            {
                int last = _activeArrows.Count - 1;
                // Flying arrows live at the scene root, so on scene unload they can be destroyed before this runs.
                if (_activeArrows[last] == null)
                {
                    _activeArrows.RemoveAt(last);
                    continue;
                }
                _activeArrows[last].Recall();
            }
            _nextShot = 0;
            _comboExpiresAt = float.NegativeInfinity;
            _readyAt = float.NegativeInfinity;
            Ammo = _data.AmmoCapacity;
            AmmoChanged?.Invoke(Ammo, _data.AmmoCapacity);
        }

        public int ExtractArrowsFrom(Health victim)
        {
            if (victim == null || _activeArrows.Count == 0)
                return 0;
            int extracted = 0;
            for (int i = _activeArrows.Count - 1; i >= 0; i--)
            {
                var arrow = _activeArrows[i];
                if (arrow != null && arrow.IsEmbeddedIn(victim))
                {
                    arrow.Recall();
                    extracted++;
                }
            }
            return extracted;
        }

        private void OnDisable() => ResetShots();

        private void OnDestroy() => _pool?.Dispose();

        private RecoverableArrow CreateArrow()
        {
            var arrow = Instantiate(_arrowPrefab, transform);
            arrow.gameObject.SetActive(false);
            arrow.Initialize(OnArrowReturned);
            arrow.HitDealt += damage => OnArrowHit(arrow, damage);
            arrow.WorldHit += OnArrowWorldHit;
            return arrow;
        }

        private void OnArrowHit(RecoverableArrow arrow, DamageInfo damage)
        {
            if (damage.IsCritical)
            {
                Vector3 hitPos = arrow != null ? arrow.transform.position : transform.position;
                bool isFatal = arrow != null && arrow.LastHitWasFatal;
                CombatFeedbackBus.EmitPlayerCrit(hitPos, isFatal);
            }
            HitDealt?.Invoke(damage);
        }

        private void OnArrowWorldHit(Vector2 point, int direction, bool heavy) => ArrowWorldHit?.Invoke(point, direction, heavy);

        private void OnArrowReturned(RecoverableArrow arrow)
        {
            if (!_activeArrows.Remove(arrow))
                return;
            Ammo++;
            _pool.Release(arrow);
            AmmoChanged?.Invoke(Ammo, _data.AmmoCapacity);
        }

        private void ReleaseArrow(RecoverableArrow arrow)
        {
            arrow.gameObject.SetActive(false);
            // Unity forbids re-parenting while this object is being deactivated (OnDisable -> ResetShots).
            // The arrow stays hidden at the root; Launch detaches it from any parent anyway.
            if (gameObject.activeInHierarchy)
                arrow.transform.SetParent(transform, false);
        }

        private void DestroyArrow(RecoverableArrow arrow) => Destroy(arrow.gameObject);
    }
}
