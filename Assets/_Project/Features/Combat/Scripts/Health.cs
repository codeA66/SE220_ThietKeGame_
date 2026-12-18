using System;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.Combat
{
    /// <summary>
    /// Hit points with a short invulnerability window after each hit (DC: OnHitGlobalShield 0.5 s)
    /// and an opt-in Dead Cells Rally recovery pool (enabled on the player only).
    /// Owners can veto hits through DamageFilter (rolling, perfect dodge, shields...).
    /// </summary>
    public class Health : MonoBehaviour, IDamageable
    {
        public const float UnrallyableDamageFraction = 0.20f;
        public const float RallyRecoverPerHitFraction = 0.12f;
        public const float RallyRecoverPerHitCapFraction = 0.20f;
        public const float RallyDecayGraceSeconds = 0.50f;
        public const float RallyLossPctPerTick = 0.08f;
        public const float RallyLossTickSeconds = 0.30f;
        public const float MaxDamageReduction = 0.80f;

        [Tooltip("Starting and maximum hit points. DC hero: HeroLife 100.")]
        [Min(1)]
        [SerializeField] private int _maxHealth = 100;
        [Tooltip("Seconds of invulnerability after taking a hit. DC: OnHitGlobalShield 0.5.")]
        [SerializeField] private float _invulnerabilityAfterHit = 0.5f;
        [Tooltip("Opt-in Dead Cells rally pool (enabled on Player only; enemies and walls stay false).")]
        [SerializeField] private bool _enableRally;

        private float _invulnerableUntil = float.NegativeInfinity;
        private float _rallyPool;
        private float _rallyGraceRemaining;
        private float _rallyTickAccumulator;
        private float _damageReduction;
        private float _rallyHealMultiplier = 1f;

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
        /// <summary>Argument: combined (Current + RallyPool) / Max fraction in [0..1], or 0 when inactive.</summary>
        public event Action<float> RallyChanged;

        public int Current { get; private set; }
        public int Max => _maxHealth;
        public bool IsAlive => Current > 0;
        public bool IsInvulnerable => Time.time < _invulnerableUntil;

        public bool RallyEnabled
        {
            get => _enableRally;
            set
            {
                _enableRally = value;
                if (!_enableRally)
                    ClearRally();
            }
        }

        public float RallyPool => _rallyPool;

        public float RallyFraction => _maxHealth > 0 && _rallyPool > 0.001f
            ? Mathf.Clamp01((Current + _rallyPool) / _maxHealth)
            : 0f;

        /// <summary>Opt-in fractional incoming damage mitigation in [0, MaxDamageReduction] (default 0).</summary>
        public float DamageReduction => _damageReduction;

        /// <summary>Opt-in multiplier for Rally hit recovery per strike (default 1).</summary>
        public float RallyHealMultiplier => _rallyHealMultiplier;

        public void SetDamageReduction(float reduction)
        {
            _damageReduction = Mathf.Clamp(reduction, 0f, MaxDamageReduction);
        }

        public void SetRallyHealMultiplier(float multiplier)
        {
            _rallyHealMultiplier = Mathf.Clamp(multiplier, 0.1f, 3f);
        }

        private void Awake() => Current = _maxHealth;

        private void Update() => TickRally(Time.deltaTime);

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
            if (_damageReduction > 0f)
                effectiveAmount = Mathf.Max(1, Mathf.RoundToInt(effectiveAmount * (1f - _damageReduction)));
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
                bool addedRally = TryAccumulateRally(effectiveAmount);
                Changed?.Invoke(Current, _maxHealth);
                if (addedRally)
                    RallyChanged?.Invoke(RallyFraction);
                Damaged?.Invoke(appliedInfo);
                return true;
            }

            Current = Mathf.Max(0, nextHp);
            _invulnerableUntil = Time.time + _invulnerabilityAfterHit;

            bool rallyUpdated = IsAlive
                ? TryAccumulateRally(effectiveAmount)
                : ResetRallyState();

            Changed?.Invoke(Current, _maxHealth);
            if (rallyUpdated)
                RallyChanged?.Invoke(RallyFraction);

            if (IsAlive)
                Damaged?.Invoke(appliedInfo);
            else
                Died?.Invoke(appliedInfo);
            return true;
        }

        /// <summary>
        /// Recovers hit points from the active Rally pool when the owner lands a hit.
        /// </summary>
        public int RecoverRallyFromHit(int dealtDamage, bool isCritical = false)
        {
            if (!IsAlive || !RallyEnabled || _rallyPool <= 0f || dealtDamage <= 0)
                return 0;

            float frac = isCritical ? RallyRecoverPerHitCapFraction : RallyRecoverPerHitFraction;
            float healMult = _rallyHealMultiplier > 0f ? _rallyHealMultiplier : 1f;
            int maxFromStat = Mathf.Max(1, Mathf.RoundToInt(_maxHealth * frac * healMult));
            int scaledDealt = healMult > 1f
                ? Mathf.Max(1, Mathf.RoundToInt(dealtDamage * healMult))
                : dealtDamage;
            int recover = Mathf.Min(scaledDealt, Mathf.Min(maxFromStat, Mathf.CeilToInt(_rallyPool)));
            int missing = Mathf.Max(0, _maxHealth - Current);
            int expectedHealed = Mathf.Min(recover, missing);
            if (expectedHealed <= 0)
                return 0;

            _rallyPool = Mathf.Max(0f, Mathf.Min(_rallyPool - expectedHealed, _maxHealth - (Current + expectedHealed)));
            if (_rallyPool <= 0f)
            {
                _rallyGraceRemaining = 0f;
                _rallyTickAccumulator = 0f;
            }

            int healed = HealInternal(expectedHealed, clampRally: false);
            RallyChanged?.Invoke(RallyFraction);
            return healed;
        }

        /// <summary>
        /// Extends the Rally decay grace timer while a Rally pool is active (e.g. on Perfect Dodge).
        /// </summary>
        public void ExtendRallyGrace(float seconds = RallyDecayGraceSeconds)
        {
            if (!IsAlive || !RallyEnabled || _rallyPool <= 0f || seconds <= 0f)
                return;

            _rallyGraceRemaining = Mathf.Max(_rallyGraceRemaining, seconds);
        }

        /// <summary>
        /// Advances Rally grace and decay timers deterministically; pauses while MenuPauseState.IsPaused.
        /// </summary>
        public void TickRally(float deltaTime)
        {
            if (MenuPauseState.IsPaused || !IsAlive || !RallyEnabled || _rallyPool <= 0f || deltaTime <= 0f)
                return;

            float remaining = deltaTime;
            if (_rallyGraceRemaining > 0f)
            {
                float consumed = Mathf.Min(_rallyGraceRemaining, remaining);
                _rallyGraceRemaining -= consumed;
                remaining -= consumed;
                if (remaining <= 0f)
                    return;
            }

            _rallyTickAccumulator += remaining;
            if (_rallyTickAccumulator < RallyLossTickSeconds)
                return;

            float lossPerTick = _maxHealth * RallyLossPctPerTick;
            bool changed = false;
            while (_rallyTickAccumulator >= RallyLossTickSeconds && _rallyPool > 0f)
            {
                _rallyTickAccumulator -= RallyLossTickSeconds;
                _rallyPool = Mathf.Max(0f, _rallyPool - lossPerTick);
                changed = true;
            }

            if (_rallyPool <= 0f)
                _rallyTickAccumulator = 0f;

            if (changed)
                RallyChanged?.Invoke(RallyFraction);
        }

        public void SetMaxPreservingHealthRatio(int max)
        {
            if (max == _maxHealth)
                return;

            float ratio = (float)Current / _maxHealth;
            _maxHealth = Mathf.Max(1, max);
            Current = IsAlive ? Mathf.Clamp(Mathf.RoundToInt(ratio * _maxHealth), 1, _maxHealth) : 0;

            bool hadRally = _rallyPool > 0f;
            float maxRally = IsAlive && RallyEnabled ? Mathf.Max(0f, _maxHealth - Current) : 0f;
            if (_rallyPool > maxRally)
            {
                _rallyPool = maxRally;
                if (_rallyPool <= 0f)
                {
                    _rallyGraceRemaining = 0f;
                    _rallyTickAccumulator = 0f;
                }
            }

            Changed?.Invoke(Current, _maxHealth);
            if (hadRally)
                RallyChanged?.Invoke(RallyFraction);
        }

        public void RestoreFull()
        {
            Current = _maxHealth;
            _invulnerableUntil = float.NegativeInfinity;
            bool hadRally = ResetRallyState();
            Changed?.Invoke(Current, _maxHealth);
            if (hadRally)
                RallyChanged?.Invoke(0f);
        }

        /// <summary>
        /// Restores up to <paramref name="amount"/> hit points while alive, clamped to Max.
        /// Fires <see cref="Changed"/> only when hit points actually increase.
        /// </summary>
        public int Heal(int amount) => HealInternal(amount, clampRally: true);

        public void RestoreLivingHealth(int max, int current)
        {
            _maxHealth = Mathf.Max(1, max);
            Current = Mathf.Clamp(current, 1, _maxHealth);
            _invulnerableUntil = float.NegativeInfinity;
            bool hadRally = ResetRallyState();
            Changed?.Invoke(Current, _maxHealth);
            if (hadRally)
                RallyChanged?.Invoke(0f);
        }

        private int HealInternal(int amount, bool clampRally)
        {
            if (!IsAlive || amount <= 0)
                return 0;

            int missing = Mathf.Max(0, _maxHealth - Current);
            int healed = Mathf.Min(amount, missing);
            if (healed <= 0)
                return 0;

            Current += healed;
            bool rallyClamped = false;
            if (clampRally && _rallyPool > 0f)
            {
                float maxRally = Mathf.Max(0f, _maxHealth - Current);
                if (_rallyPool > maxRally)
                {
                    _rallyPool = maxRally;
                    if (_rallyPool <= 0f)
                    {
                        _rallyGraceRemaining = 0f;
                        _rallyTickAccumulator = 0f;
                    }
                    rallyClamped = true;
                }
            }

            Changed?.Invoke(Current, _maxHealth);
            if (rallyClamped)
                RallyChanged?.Invoke(RallyFraction);
            return healed;
        }

        private bool TryAccumulateRally(int effectiveAmount)
        {
            if (!RallyEnabled || effectiveAmount <= 0)
                return false;

            float rallyAdded = effectiveAmount * (1f - UnrallyableDamageFraction);
            float maxRally = Mathf.Max(0f, _maxHealth - Current);
            _rallyPool = Mathf.Clamp(_rallyPool + rallyAdded, 0f, maxRally);
            _rallyGraceRemaining = RallyDecayGraceSeconds;
            _rallyTickAccumulator = 0f;
            return true;
        }

        private void ClearRally()
        {
            if (ResetRallyState())
                RallyChanged?.Invoke(0f);
        }

        private bool ResetRallyState()
        {
            bool hadRally = _rallyPool > 0f;
            _rallyPool = 0f;
            _rallyGraceRemaining = 0f;
            _rallyTickAccumulator = 0f;
            return hadRally;
        }
    }
}
