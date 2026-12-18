using System;
using DeadCells.Combat;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.Player
{
    public sealed class PlayerRunStats
    {
        public readonly struct Progress
        {
            public readonly int Brutality;
            public readonly int Tactics;
            public readonly int Survival;
            public readonly int CurrentHealth;

            public Progress(int brutality, int tactics, int survival, int currentHealth)
            {
                Brutality = brutality;
                Tactics = tactics;
                Survival = survival;
                CurrentHealth = currentHealth;
            }
        }

        public const float DamageGainPerLevel = 0.15f;
        public const float BrutalityFirstHpGain = 0.55f;
        public const float TacticsFirstHpGain = 0.38f;
        public const float SurvivalFirstHpGain = 0.75f;
        public const float TacticsTempoBonusPerLevel = 0.08f;
        public const float MaxTacticsTempoBonus = 0.32f;
        public const float SurvivalDamageReductionPerLevel = 0.06f;
        public const float MaxSurvivalDamageReduction = 0.36f;
        public const float SurvivalRecoveryBonusPerLevel = 0.20f;
        public const float MaxSurvivalRecoveryBonus = 1.00f;

        private readonly Health _health;
        private readonly int _baseHealth;
        private readonly int[] _invested = new int[4];
        private PowerScrollPickup _pendingScroll;
        private int _closedFrame = -1;
        private bool _committingChoice;

        public PlayerRunStats(Health health)
        {
            _health = health;
            _baseHealth = health.Max;
            ApplyDerivedStatEffects();
        }

        public event Action<PowerScrollPickup> ChoiceOpened;
        public event Action Changed;

        public bool IsChoosing => _pendingScroll != null;
        public bool BlocksGameplayInput => IsChoosing || _closedFrame == Time.frameCount;

        /// <summary>Tactics ranged tempo reduction (0% at L1, -8% per level above 1, capped at -32%).</summary>
        public float TacticsTempoBonus => CalculateTacticsTempoBonus(_invested[(int)CombatStat.Tactics]);

        /// <summary>Multiplier applied to bow draw/cooldown tempo (1.0 at L1 down to 0.68 at cap).</summary>
        public float TacticsDrawSpeedMultiplier => 1f - TacticsTempoBonus;

        /// <summary>Survival incoming damage reduction (0% at L1, +6% per level above 1, capped at 36%).</summary>
        public float SurvivalDamageReduction => CalculateSurvivalDamageReduction(_invested[(int)CombatStat.Survival]);

        /// <summary>Survival Flask &amp; Rally recovery bonus (+0% at L1, +20% per level above 1, capped at +100%).</summary>
        public float SurvivalRecoveryBonus => CalculateSurvivalRecoveryBonus(_invested[(int)CombatStat.Survival]);

        /// <summary>Survival Flask &amp; Rally recovery multiplier (1.0 at L1 up to 2.0 at cap).</summary>
        public float SurvivalRecoveryMultiplier => 1f + SurvivalRecoveryBonus;

        public int Level(CombatStat stat) => _invested[(int)stat] + 1;

        public int ScaleDamage(int baseDamage, CombatStat stat)
        {
            int invested = _invested[(int)stat];
            return invested == 0 ? baseDamage : Mathf.RoundToInt(baseDamage * Mathf.Pow(1f + DamageGainPerLevel, invested));
        }

        public int PreviewMaxHealth(CombatStat stat) => CalculateMaxHealth(stat);

        public float PreviewTacticsTempoBonus(CombatStat preview) =>
            CalculateTacticsTempoBonus(Invested(CombatStat.Tactics, preview));

        public float PreviewSurvivalDamageReduction(CombatStat preview) =>
            CalculateSurvivalDamageReduction(Invested(CombatStat.Survival, preview));

        public float PreviewSurvivalRecoveryBonus(CombatStat preview) =>
            CalculateSurvivalRecoveryBonus(Invested(CombatStat.Survival, preview));

        public Progress CaptureProgress() => new Progress(
            _invested[(int)CombatStat.Brutality],
            _invested[(int)CombatStat.Tactics],
            _invested[(int)CombatStat.Survival],
            _health.Current);

        public void RestoreProgress(Progress progress)
        {
            _invested[(int)CombatStat.Brutality] = Mathf.Max(0, progress.Brutality);
            _invested[(int)CombatStat.Tactics] = Mathf.Max(0, progress.Tactics);
            _invested[(int)CombatStat.Survival] = Mathf.Max(0, progress.Survival);
            ApplyDerivedStatEffects();
            _health.RestoreLivingHealth(CalculateMaxHealth(CombatStat.None), progress.CurrentHealth);
            Changed?.Invoke();
        }

        internal bool TryBeginChoice(PowerScrollPickup scroll)
        {
            if (_committingChoice || _pendingScroll != null || !scroll.IsAvailable || ChoiceOpened == null)
                return false;

            _pendingScroll = scroll;
            ChoiceOpened.Invoke(scroll);
            return true;
        }

        public bool TryChoose(CombatStat stat)
        {
            if (_committingChoice || _pendingScroll == null || !_pendingScroll.IsAvailable || !_health.IsAlive ||
                stat < CombatStat.Brutality || stat > CombatStat.Survival)
                return false;

            _committingChoice = true;
            try
            {
                int price = _pendingScroll.GoldCost;
                if (price > 0 && !Wallet.TrySpendGold(price))
                    return false;

                _pendingScroll.Consume();
                CloseChoice();
                _invested[(int)stat]++;
                ApplyDerivedStatEffects();
                _health.SetMaxPreservingHealthRatio(CalculateMaxHealth(CombatStat.None));
                Changed?.Invoke();
                return true;
            }
            finally
            {
                _committingChoice = false;
            }
        }

        public bool CancelChoice()
        {
            if (_pendingScroll == null || _committingChoice)
                return false;

            CloseChoice();
            return true;
        }

        private void CloseChoice()
        {
            _pendingScroll = null;
            _closedFrame = Time.frameCount;
        }

        private void ApplyDerivedStatEffects()
        {
            if (_health == null)
                return;

            _health.SetDamageReduction(SurvivalDamageReduction);
            _health.SetRallyHealMultiplier(SurvivalRecoveryMultiplier);
        }

        private int CalculateMaxHealth(CombatStat preview)
        {
            float brutality = HealthMultiplier(Invested(CombatStat.Brutality, preview), BrutalityFirstHpGain, 32);
            float tactics = HealthMultiplier(Invested(CombatStat.Tactics, preview), TacticsFirstHpGain, 24);
            float survival = HealthMultiplier(Invested(CombatStat.Survival, preview), SurvivalFirstHpGain, 59);
            return Mathf.RoundToInt(_baseHealth * brutality * tactics * survival);
        }

        private int Invested(CombatStat stat, CombatStat preview) => _invested[(int)stat] + (stat == preview ? 1 : 0);

        private static float CalculateTacticsTempoBonus(int invested) =>
            Mathf.Min(MaxTacticsTempoBonus, Mathf.Max(0, invested) * TacticsTempoBonusPerLevel);

        private static float CalculateSurvivalDamageReduction(int invested) =>
            Mathf.Min(MaxSurvivalDamageReduction, Mathf.Max(0, invested) * SurvivalDamageReductionPerLevel);

        private static float CalculateSurvivalRecoveryBonus(int invested) =>
            Mathf.Min(MaxSurvivalRecoveryBonus, Mathf.Max(0, invested) * SurvivalRecoveryBonusPerLevel);

        // Each colour has its own diminishing health curve. Add the decreasing increments within a colour.
        private static float HealthMultiplier(int invested, float firstGain, int plateau)
        {
            int levels = Mathf.Min(invested, plateau);
            return 1f + firstGain * levels * (1f - (levels - 1f) / (2f * plateau));
        }
    }
}
