using System;
using UnityEngine;

namespace DeadCells.Player
{
    /// <summary>
    /// Health flask charges. DC data: FlaskLife 0.6 (heals 60% of max life), FlaskSkill cooldown 0.5 s.
    /// The run starts with one charge (project choice; DC StartFlaskCount is 0 before meta upgrades).
    /// </summary>
    public sealed class PlayerFlask
    {
        public const float HealFraction = 0.6f;
        public const float DrinkDuration = 0.67f;
        public const float Cooldown = 0.5f;

        private float _readyAt;

        public PlayerFlask(int maxCharges)
        {
            MaxCharges = Mathf.Max(0, maxCharges);
            Charges = MaxCharges;
        }

        /// <summary>Arguments: charges, maxCharges.</summary>
        public event Action<int, int> Changed;

        public int Charges { get; private set; }
        public int MaxCharges { get; }
        public bool IsReady => Charges > 0 && Time.time >= _readyAt;

        /// <summary>Spends one charge and starts the cooldown. Returns false if none is ready.</summary>
        public bool TryConsume()
        {
            if (!IsReady)
                return false;
            Charges--;
            _readyAt = Time.time + Cooldown;
            Changed?.Invoke(Charges, MaxCharges);
            return true;
        }

        public void Refill()
        {
            if (Charges == MaxCharges)
                return;
            Charges = MaxCharges;
            Changed?.Invoke(Charges, MaxCharges);
        }

        public static int HealAmount(int maxHealth) => Mathf.Max(1, Mathf.RoundToInt(maxHealth * HealFraction));
    }
}
