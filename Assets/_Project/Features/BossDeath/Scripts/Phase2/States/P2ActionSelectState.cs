using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Neutral aerial hover state that paces AI lockouts and dispatches decisions from
    /// DeathPhase2AiDirector (Stage 2B Overdrive scream, Storm-Charge Ult, Rhythm Pairs, or solo skills).
    /// </summary>
    public sealed class P2ActionSelectState : IDeathPhase2State
    {
        private const float WalkEnterSpeedThreshold = 1.2f;
        private const float IdleExitSpeedThreshold = 0.6f;

        private readonly DeathPhase2Context _ctx;
        private string _activeLocomotionClip;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => false;

        public P2ActionSelectState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _activeLocomotionClip = "p2_idle";
            _ctx.Animator?.PlayState("p2_idle", _ctx.SpeedMultiplier);
            _ctx.Motor?.BeginHoverHero();
        }

        public void Exit() { }

        public void Tick()
        {
            if (!_ctx.Controller.IsCombatActive || _ctx.Controller.IsPhaseCompleted || _ctx.IsCinematicActive)
            {
                return;
            }

            UpdateLocomotionClip();

            float now = _ctx.Controller.Now;
            if (now < _ctx.AiLockUntil)
            {
                return;
            }

            if (_ctx.Controller.ForcedAction != DeathPhase2Action.None)
            {
                DeathPhase2Action forced = _ctx.Controller.ForcedAction;
                _ctx.Controller.SetForcedActionForTests(DeathPhase2Action.None);
                _ctx.Controller.TryDispatchActionState(forced);
                return;
            }

            AiPerceptionSnapshot snap = _ctx.BuildPerceptionSnapshot(now);
            AiDecision decision = _ctx.Director.ChooseNextDecision(in snap);
            _ctx.Controller.TryDispatchDecision(in decision);
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.Motor?.StopImmediate();
        }

        private void UpdateLocomotionClip()
        {
            if (_ctx.Motor == null || _ctx.Animator == null)
            {
                return;
            }

            float vx = _ctx.Motor.Velocity.x;
            int facing = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : 1;
            float signedVx = vx * facing;

            string desired = _activeLocomotionClip;
            if (signedVx >= WalkEnterSpeedThreshold)
            {
                desired = "p2_walk";
            }
            else if (signedVx <= -WalkEnterSpeedThreshold)
            {
                desired = "p2_walkBack";
            }
            else if (Mathf.Abs(vx) < IdleExitSpeedThreshold)
            {
                desired = "p2_idle";
            }

            if (desired != _activeLocomotionClip)
            {
                _activeLocomotionClip = desired;
                _ctx.Animator.PlayState(desired, _ctx.SpeedMultiplier);
            }
        }
    }
}
