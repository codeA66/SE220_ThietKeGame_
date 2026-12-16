using System;
using System.Threading;
using DeadCells.Combat;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Handoff contract between BossEncounterController and an individual encounter phase.
    /// Phase 1 (Death) signals PhaseCompleted strictly once on lethal interception without
    /// directly completing the run, allowing a future Phase 2 to plug in cleanly.
    /// </summary>
    public interface IBossPhase
    {
        string PhaseId { get; }
        string DisplayName { get; }
        Health Health { get; }
        event Action<IBossPhase> PhaseCompleted;
        void PrepareForIntro();
        void BeginCombat();
        Awaitable RunDefeatSequenceAsync(CancellationToken ct);
        void AbortAndCleanup();
    }
}
