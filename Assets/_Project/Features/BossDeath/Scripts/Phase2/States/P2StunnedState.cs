using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Staggered vulnerability state entered after diminishing-returns stun evaluation
    /// or Air Stomp interruption of a non-Super-Armor skill charge.
    /// </summary>
    public sealed class P2StunnedState : IDeathPhase2State
    {
        private readonly DeathPhase2Context _ctx;
        private float _remaining;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => false;

        public P2StunnedState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Configure(float durationSeconds)
        {
            _remaining = Mathf.Max(0.05f, durationSeconds);
        }

        public void Enter()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Motor?.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Animator?.PlayState("p2_stun", 1f);

            if (_ctx.Data != null)
            {
                _ctx.PlayCombatSfx(
                    _ctx.Data.Audio.InterruptStaggerSfx,
                    _ctx.CenterPosition,
                    AudioPriority.Critical,
                    "sfx_boss2_interrupt_stagger",
                    "[Tử Thần loạng choạng!]");
            }
        }

        public void Exit() { }

        public void Tick()
        {
            _remaining -= _ctx.Controller.CurrentTickDt;
            if (_remaining <= 0f)
            {
                _ctx.Controller.CompleteNonSkillState(0.15f);
            }
        }

        public void FixedTick() { }

        public void OnInterrupted() { }
    }
}
