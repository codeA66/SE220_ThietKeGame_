using System;

namespace DeadCells.Core
{
    /// <summary>
    /// Enemies the player has killed this run. Static like Wallet so the enemy code can report a kill
    /// and the HUD can show it without scene wiring; call Reset when a new run starts.
    /// </summary>
    public static class KillCounter
    {
        public static int Kills { get; private set; }

        public static event Action<int> Changed;

        // Statics survive between Play sessions when domain reload is off, so a new session starts at zero.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Kills = 0;
            Changed = null;
        }

        public static void AddKill()
        {
            Kills++;
            Changed?.Invoke(Kills);
        }

        public static void Reset()
        {
            Kills = 0;
            Changed?.Invoke(Kills);
        }
    }

    /// <summary>
    /// Zero-dependency static combat feedback bridge shared across Core, Combat, Player, Enemies, and Audio
    /// without introducing circular asmdef references. Cleared cleanly on SubsystemRegistration domain reload.
    /// </summary>
    public static class CombatFeedbackBus
    {
        /// <summary>Arguments: worldPosition, amount, pushDirection.</summary>
        public static event Action<UnityEngine.Vector3, int, int> PlayerDamagePopupRequested;

        /// <summary>Arguments: worldPosition, isFatal.</summary>
        public static event Action<UnityEngine.Vector3, bool> PlayerCritLanded;

        /// <summary>Arguments: worldPosition, healedAmount.</summary>
        public static event Action<UnityEngine.Vector3, int> PlayerRallyHealed;

        /// <summary>Arguments: enemyDcId, attackKindInt, worldPosition.</summary>
        public static event Action<string, int, UnityEngine.Vector3> EnemyTelegraphTriggered;

        /// <summary>Arguments: enemyDcId, attackKindInt, worldPosition.</summary>
        public static event Action<string, int, UnityEngine.Vector3> EnemyAttackExecuted;

        /// <summary>Arguments: enemyDcId, worldPosition.</summary>
        public static event Action<string, UnityEngine.Vector3> EnemyDefeated;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetForDomainReload()
        {
            PlayerDamagePopupRequested = null;
            PlayerCritLanded = null;
            PlayerRallyHealed = null;
            EnemyTelegraphTriggered = null;
            EnemyAttackExecuted = null;
            EnemyDefeated = null;
        }

        public static void EmitPlayerDamagePopup(UnityEngine.Vector3 worldPosition, int amount, int direction)
        {
            if (amount <= 0)
                return;
            PlayerDamagePopupRequested?.Invoke(worldPosition, amount, direction);
        }

        public static void EmitPlayerCrit(UnityEngine.Vector3 worldPosition, bool isFatal)
        {
            PlayerCritLanded?.Invoke(worldPosition, isFatal);
        }

        public static void EmitPlayerRallyHealed(UnityEngine.Vector3 worldPosition, int healedAmount)
        {
            if (healedAmount <= 0)
                return;
            PlayerRallyHealed?.Invoke(worldPosition, healedAmount);
        }

        public static void EmitEnemyTelegraph(string enemyDcId, int attackKindInt, UnityEngine.Vector3 worldPosition)
        {
            EnemyTelegraphTriggered?.Invoke(enemyDcId ?? string.Empty, attackKindInt, worldPosition);
        }

        public static void EmitEnemyAttack(string enemyDcId, int attackKindInt, UnityEngine.Vector3 worldPosition)
        {
            EnemyAttackExecuted?.Invoke(enemyDcId ?? string.Empty, attackKindInt, worldPosition);
        }

        public static void EmitEnemyDefeated(string enemyDcId, UnityEngine.Vector3 worldPosition)
        {
            EnemyDefeated?.Invoke(enemyDcId ?? string.Empty, worldPosition);
        }
    }
}
