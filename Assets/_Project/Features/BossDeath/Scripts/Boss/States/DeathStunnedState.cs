using DeadCells.Core.StateMachine;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Brief stun state entered only when DamageInfo.Stun > 0 passes Super-Armor and Entity.hx diminishing returns.
    /// Advances AI lock cooldown concurrently while stunned so post-interrupt lockouts do not stack on top of stun.
    /// </summary>
    public sealed class DeathStunnedState : IState
    {
        private readonly DeathContext _ctx;
        private float _duration;
        private float _remaining;

        public float RemainingSeconds => _remaining;

        public DeathStunnedState(DeathContext context)
        {
            _ctx = context;
        }

        public void Configure(float durationSeconds)
        {
            _duration = Mathf.Max(0.01f, durationSeconds);
        }

        public void Enter()
        {
            _remaining = _duration;
            _ctx.HasSuperArmor = false;
            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.Animator.PlayState("stun");
        }

        public void Exit()
        {
            _remaining = 0f;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            _ctx.TickAiLock(dt);
            _remaining -= dt;
            if (_remaining <= 0f)
            {
                _ctx.Controller.TransitionToAfterScreamOrStun();
            }
        }

        public void FixedTick() { }
    }
}
