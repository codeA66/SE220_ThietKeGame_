using System.Threading;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Terminal Phase 2 defeat state hosting True Final Disintegration (Sequence F):
    /// releases all pools, dissolves Boss upward (zero corpse on FloorY), and delegates
    /// visual/audio sequencing to Phase2TrueDefeatSequence (or test DefeatSequenceRunner).
    /// </summary>
    public sealed class P2TrueDefeatState : IDeathPhase2State
    {
        private readonly DeathPhase2Context _ctx;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => true;
        public bool PlayedWinJingle { get; private set; }
        public bool WasSkipped { get; private set; }

        public P2TrueDefeatState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _ctx.IsCinematicActive = true;
            _ctx.HasSuperArmor = true;
            _ctx.IsInvulnerable = true;
            _ctx.IsChargingSkill = false;
            _ctx.Pools?.ReturnAllToPool();
            _ctx.Motor?.StopImmediate();
            _ctx.SetUltiDarknessAlpha(0f);
        }

        public void Exit() { }

        public void Tick() { }

        public void FixedTick() { }

        public void OnInterrupted() { }

        public Awaitable RunDefeatSequenceAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            PlayedWinJingle = false;
            WasSkipped = false;
            _ctx.Pools?.ReturnAllToPool();
            _ctx.SetBossVisualVisible(false);
            _ctx.SetCorpseOnGroundFlag(false);
            PlayedWinJingle = true;
            return BossUnscaledWait.Completed();
        }

        internal void RecordSequenceOutcome(bool playedWinJingle, bool wasSkipped)
        {
            PlayedWinJingle = playedWinJingle;
            WasSkipped = wasSkipped;
        }
    }
}
