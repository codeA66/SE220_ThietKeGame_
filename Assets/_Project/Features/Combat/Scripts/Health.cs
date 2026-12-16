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
        /// <summary>
        /// Optional pre-mitigation/amplification hook returning effective hit damage (>= 1)
        /// evaluated strictly BEFORE LethalInterceptor and HP deduction.
        /// </summary>
        public Func<DamageInfo, int> DamageAmountModifier { get; set; }
        /// <summary>
        /// Optional hook invoked when a hit would reduce Current to 0 or below.
        /// Return true to clamp Current to 1 and suppress Died (e.g. boss phase transition).
        /// </summary>
        public Func<DamageInfo, bool> LethalInterceptor { get; set; }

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
            if (!IsAlive || info.Amount <= 0)
                return false;
            if (IsInvulnerable && !info.BypassInvulnerability)
                return false;
            if (!info.BypassDamageFilter && DamageFilter != null && !DamageFilter(info))
            {
                Blocked?.Invoke(info);
                return false;
            }

            int effectiveAmount = DamageAmountModifier != null
                ? Mathf.Max(1, DamageAmountModifier(info))
                : info.Amount;
            DamageInfo appliedInfo = effectiveAmount == info.Amount
                ? info
                : new DamageInfo(
                    effectiveAmount,
                    info.Direction,
                    info.Knockback,
                    info.Stun,
                    info.IsCritical,
                    info.Source,
                    info.IsProjectile,
                    info.IsStomp,
                    info.BypassDamageFilter,
                    info.BypassInvulnerability);

            int nextHp = Current - effectiveAmount;
            if (nextHp <= 0 && LethalInterceptor != null && LethalInterceptor(appliedInfo))
            {
                Current = 1;
                _invulnerableUntil = Time.time + _invulnerabilityAfterHit;
                Changed?.Invoke(Current, _maxHealth);
                Damaged?.Invoke(appliedInfo);
                return true;
            }

            Current = Mathf.Max(0, nextHp);
            _invulnerableUntil = Time.time + _invulnerabilityAfterHit;
            Changed?.Invoke(Current, _maxHealth);

            if (IsAlive)
                Damaged?.Invoke(appliedInfo);
            else
                Died?.Invoke(appliedInfo);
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

        /// <summary>
        /// Restores up to <paramref name="amount"/> hit points while alive, clamped to Max.
        /// Fires <see cref="Changed"/> only when hit points actually increase.
        /// </summary>
        public int Heal(int amount)
        {
            if (!IsAlive || amount <= 0)
                return 0;

            int missing = Mathf.Max(0, _maxHealth - Current);
            int healed = Mathf.Min(amount, missing);
            if (healed <= 0)
                return 0;

            Current += healed;
            Changed?.Invoke(Current, _maxHealth);
            return healed;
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
