using System;
using DeadCells.Combat;
using UnityEngine;

namespace DeadCells.Player
{
    /// <summary>
    /// Run-wide Health Flask progression model: starts at 2/2, executes a 0.35s committed sip
    /// restoring 100% HP, supports HealingChest full refills, +2 between-phase Vitality Remnant
    /// charges, and the Prison +1 capacity upgrade (2 -> 3 full).
    /// </summary>
    public sealed class PlayerFlaskInventory
    {
        public const int DefaultStartingFlasks = 2;
        public const int UpgradedMaxFlasks = 3;
        public const float DrinkDurationSeconds = 0.35f;
        public const string FullHealthMessage = "Đầy máu";
        public const string EmptyFlaskMessage = "Hết bình máu";

        public readonly struct Progress
        {
            public readonly int CurrentFlasks;
            public readonly int MaxFlasks;

            public Progress(int currentFlasks, int maxFlasks)
            {
                CurrentFlasks = currentFlasks;
                MaxFlasks = maxFlasks;
            }
        }

        private readonly Health _health;

        public PlayerFlaskInventory(Health health, int maxFlasks = DefaultStartingFlasks, int? startingFlasks = null)
        {
            _health = health ?? throw new ArgumentNullException(nameof(health));
            MaxFlasks = Mathf.Max(1, maxFlasks);
            CurrentFlasks = Mathf.Clamp(startingFlasks ?? MaxFlasks, 0, MaxFlasks);
        }

        public int CurrentFlasks { get; private set; }
        public int MaxFlasks { get; private set; }
        public bool IsDrinking { get; private set; }
        public float DrinkElapsed { get; private set; }
        public float DrinkProgress =>
            IsDrinking && DrinkDurationSeconds > 0f ? Mathf.Clamp01(DrinkElapsed / DrinkDurationSeconds) : 0f;
        public bool IsFull => CurrentFlasks >= MaxFlasks;
        public string LastFeedbackMessage { get; private set; } = string.Empty;

        public event Action<int, int> Changed;
        public event Action DrinkStarted;
        public event Action DrinkCompleted;
        public event Action DrinkCancelled;
        public event Action<string> FeedbackShown;

        public bool TryStartDrink(bool isControlBlocked)
        {
            if (IsDrinking || isControlBlocked || !_health.IsAlive)
                return false;

            if (CurrentFlasks <= 0)
            {
                LastFeedbackMessage = EmptyFlaskMessage;
                FeedbackShown?.Invoke(EmptyFlaskMessage);
                return false;
            }

            if (_health.Current >= _health.Max)
            {
                LastFeedbackMessage = FullHealthMessage;
                FeedbackShown?.Invoke(FullHealthMessage);
                return false;
            }

            LastFeedbackMessage = string.Empty;
            IsDrinking = true;
            DrinkElapsed = 0f;
            DrinkStarted?.Invoke();
            return true;
        }

        public bool TickDrink(float dt)
        {
            if (!IsDrinking)
                return false;

            if (!_health.IsAlive)
            {
                CancelDrink();
                return false;
            }

            if (dt > 0f)
                DrinkElapsed += dt;

            if (DrinkElapsed < DrinkDurationSeconds - 1e-5f)
                return false;

            IsDrinking = false;
            DrinkElapsed = 0f;
            CurrentFlasks = Mathf.Max(0, CurrentFlasks - 1);
            _health.RestoreFull();
            Changed?.Invoke(CurrentFlasks, MaxFlasks);
            DrinkCompleted?.Invoke();
            return true;
        }

        public void CancelDrink()
        {
            if (!IsDrinking)
                return;

            IsDrinking = false;
            DrinkElapsed = 0f;
            DrinkCancelled?.Invoke();
        }

        public int RefillToFull() => RefillCharges(MaxFlasks);

        public int RefillCharges(int amount)
        {
            if (amount <= 0)
                return 0;

            int missing = Mathf.Max(0, MaxFlasks - CurrentFlasks);
            int added = Mathf.Min(amount, missing);
            if (added <= 0)
                return 0;

            CurrentFlasks += added;
            LastFeedbackMessage = string.Empty;
            Changed?.Invoke(CurrentFlasks, MaxFlasks);
            return added;
        }

        public bool UpgradeCapacityTo(int newMax)
        {
            if (newMax <= 0 || newMax < MaxFlasks)
                return false;

            bool changed = newMax != MaxFlasks || CurrentFlasks != newMax;
            MaxFlasks = newMax;
            CurrentFlasks = MaxFlasks;
            LastFeedbackMessage = string.Empty;
            if (changed)
                Changed?.Invoke(CurrentFlasks, MaxFlasks);
            return true;
        }

        public Progress CaptureProgress() => new Progress(CurrentFlasks, MaxFlasks);

        public void RestoreProgress(Progress progress)
        {
            CancelDrink();
            if (progress.MaxFlasks <= 0)
            {
                MaxFlasks = DefaultStartingFlasks;
                CurrentFlasks = DefaultStartingFlasks;
            }
            else
            {
                MaxFlasks = Mathf.Max(1, progress.MaxFlasks);
                CurrentFlasks = Mathf.Clamp(progress.CurrentFlasks, 0, MaxFlasks);
            }

            LastFeedbackMessage = string.Empty;
            Changed?.Invoke(CurrentFlasks, MaxFlasks);
        }
    }
}
