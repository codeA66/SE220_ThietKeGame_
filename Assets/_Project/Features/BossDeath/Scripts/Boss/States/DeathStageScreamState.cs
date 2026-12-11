using DeadCells.Core.StateMachine;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Interphase scream state triggered on 80%, 60%, and 30% HP escalation thresholds.
    /// Locks AI for 1.1s, clears stale AI lock on entry, resets flight friction to 0.7,
    /// destroys active scythe and Stage 0 sickles, holds Super-Armor while screaming,
    /// and plays scream animation/SFX/VFX/camera shake.
    /// </summary>
    public sealed class DeathStageScreamState : IState
    {
        private readonly DeathContext _ctx;
        private float _duration = 1.1f;
        private float _remaining;

        public float RemainingSeconds => _remaining;

        public DeathStageScreamState(DeathContext context)
        {
            _ctx = context;
        }

        public void Configure(float durationSeconds)
        {
            _duration = Mathf.Max(0.05f, durationSeconds);
        }

        public void Enter()
        {
            _remaining = _duration;
            _ctx.ClearAiLock();
            _ctx.Motor.ResetForSkillCharge(zeroVelocity: true);
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.HasSuperArmor = true;

            _ctx.DestroyActiveScythe();
            _ctx.DestroyActiveSickles();

            _ctx.Animator.PlayState("scream");
            _ctx.BurstCloakWisps(14);
            if (_ctx.Data != null)
            {
                _ctx.PlaySfx(_ctx.Data.Audio.InterphaseScreamSfx);
                if (_ctx.Vfx != null && _ctx.Data.Vfx.InterphaseScreamVfx != null)
                {
                    _ctx.Vfx.Play(_ctx.Data.Vfx.InterphaseScreamVfx, _ctx.CenterPosition);
                }
            }

            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.Shake(0.28f, 0.35f);
            }
        }

        public void Exit()
        {
            _ctx.HasSuperArmor = false;
            _remaining = 0f;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            _remaining -= dt;
            if (_remaining <= 0f)
            {
                _ctx.Controller.TransitionToAfterScreamOrStun();
            }
        }

        public void FixedTick() { }
    }
}
