using System;
using UnityEngine;

namespace DeadCells.Combat
{
    /// <summary>
    /// Hit points with a short invulnerability window after each hit (DC: OnHitGlobalShield 0.5 s).
    /// Owners can veto hits through DamageFilter (rolling, perfect dodge, shields...).
    /// </summary>
    public class Health : MonoBehaviour, IDamageable
    {
        [Tooltip("Starting and maximum hit points. DC hero: HeroLife 100.")]
        [Min(1)]
        [SerializeField] private int _maxHealth = 100;
        [Tooltip("Seconds of invulnerability after taking a hit. DC: OnHitGlobalShield 0.5.")]
        [SerializeField] private float _invulnerabilityAfterHit = 0.5f;

        private float _invulnerableUntil = float.NegativeInfinity;

        /// <summary>Return false to ignore a hit before it is applied.</summary>
        public Func<DamageInfo, bool> DamageFilter { get; set; }

        public event Action<DamageInfo> Damaged;
        public event Action<DamageInfo> Died;
        /// <summary>A hit was vetoed by DamageFilter (a shield, a roll, a perfect dodge...).</summary>
        public event Action<DamageInfo> Blocked;
        /// <summary>Arguments: current, max.</summary>
        public event Action<int, int> Changed;

        public int Current { get; private set; }
        public int Max => _maxHealth;
        public bool IsAlive => Current > 0;
        public bool IsInvulnerable => Time.time < _invulnerableUntil;

        private void Awake() => Current = _maxHealth;

        /// <summary>Sets max health (e.g. from enemy data) and fills it.</summary>
        public void Initialize(int maxHealth, float invulnerabilityAfterHit)
        {
            _maxHealth = Mathf.Max(1, maxHealth);
            _invulnerabilityAfterHit = invulnerabilityAfterHit;
            RestoreFull();
        }

        public bool TakeDamage(in DamageInfo info)
        {
            if (!IsAlive || IsInvulnerable || info.Amount <= 0)
                return false;
            if (DamageFilter != null && !DamageFilter(info))
            {
                Blocked?.Invoke(info);
                return false;
            }

            Current = Mathf.Max(0, Current - info.Amount);
            _invulnerableUntil = Time.time + _invulnerabilityAfterHit;
            Changed?.Invoke(Current, _maxHealth);

            if (IsAlive)
                Damaged?.Invoke(info);
            else
                Died?.Invoke(info);
            return true;
        }

        public void SetMaxPreservingHealthRatio(int max)
        {
            if (max == _maxHealth)
                return;

            float ratio = (float)Current / _maxHealth;
            _maxHealth = Mathf.Max(1, max);
            Current = IsAlive ? Mathf.Clamp(Mathf.RoundToInt(ratio * _maxHealth), 1, _maxHealth) : 0;
            Changed?.Invoke(Current, _maxHealth);
        }

        public void RestoreFull()
        {
            Current = _maxHealth;
            _invulnerableUntil = float.NegativeInfinity;
            Changed?.Invoke(Current, _maxHealth);
        }

        public void RestoreLivingHealth(int max, int current)
        {
            _maxHealth = Mathf.Max(1, max);
            Current = Mathf.Clamp(current, 1, _maxHealth);
            _invulnerableUntil = float.NegativeInfinity;
            Changed?.Invoke(Current, _maxHealth);
        }
    }
}
