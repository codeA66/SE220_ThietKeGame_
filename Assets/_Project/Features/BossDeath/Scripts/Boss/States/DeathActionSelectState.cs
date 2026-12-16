using System;
using DeadCells.Core.StateMachine;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stages 1-3 neutral flight and action-selection hub.
    /// Flies in HoverHero trajectory (clamped to [floorY + 2.5u, floorY + 4.8u]) while AI lock cools down,
    /// preserves finishing attack recovery animations, drives walk/walkBack/walk_flipSide locomotion,
    /// and dispatches registered combat skill states when ready.
    /// </summary>
    public sealed class DeathActionSelectState : IState
    {
        private const float LocomotionVelocityThreshold = 0.35f;

        private readonly DeathContext _ctx;
        private int _lastFacing = -1;
        private bool _isPlayingFlipSide;

        public DeathActionSelectState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            _ctx.Controller.SetCurrentAction(DeathAction.None);
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Motor.BeginHoverHero();
            _lastFacing = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : -1;
            _isPlayingFlipSide = false;

            if (!_ctx.Animator.IsRecoveryClipActive || _ctx.Animator.IsCurrentStateFinished())
            {
                UpdateLocomotionAnimation(forceIdleIfStill: true);
            }
        }

        public void Exit()
        {
            _isPlayingFlipSide = false;
        }

        public void Tick()
        {
            float dt = _ctx.Controller.CurrentTickDt;
            if (dt <= 0f)
            {
                return;
            }

            if (_ctx.Controller.TryCheckEscalation())
            {
                return;
            }

            UpdateLocomotionAnimation(forceIdleIfStill: false);

            _ctx.TickAiLock(dt);
            if (_ctx.AiLockRemaining > 0f)
            {
                return;
            }

            if (!_ctx.Controller.HasRegisteredActionStates)
            {
                return;
            }

            DeathAction pendingForced = _ctx.Controller.ForcedAction;
            if (pendingForced != DeathAction.None && !_ctx.Controller.IsActionStateRegistered(pendingForced))
            {
                return;
            }

            DeathAction chosen = _ctx.Controller.ChooseNextAction(_ctx.DistanceToHero);
            if (chosen != DeathAction.None)
            {
                _ctx.Controller.TryDispatchActionState(chosen);
            }
        }

        public void FixedTick() { }

        private void UpdateLocomotionAnimation(bool forceIdleIfStill)
        {
            int facing = _ctx.Motor.FacingDirection != 0 ? _ctx.Motor.FacingDirection : 1;

            if (_ctx.Animator.IsRecoveryClipActive && !_ctx.Animator.IsCurrentStateFinished())
            {
                _lastFacing = facing;
                return;
            }

            if (_isPlayingFlipSide)
            {
                if (string.Equals(_ctx.Animator.CurrentClipName, "walk_flipSide", StringComparison.Ordinal) &&
                    !_ctx.Animator.IsCurrentStateFinished())
                {
                    _lastFacing = facing;
                    return;
                }

                _isPlayingFlipSide = false;
            }

            float vx = _ctx.Motor.Velocity.x;
            float signedVx = vx * facing;
            string currentClip = _ctx.Animator.CurrentClipName;

            if (!forceIdleIfStill &&
                facing != _lastFacing &&
                Mathf.Abs(vx) > LocomotionVelocityThreshold &&
                (string.Equals(currentClip, "walk", StringComparison.Ordinal) ||
                 string.Equals(currentClip, "walkBack", StringComparison.Ordinal)))
            {
                _lastFacing = facing;
                _isPlayingFlipSide = true;
                _ctx.Animator.PlayState("walk_flipSide");
                return;
            }

            _lastFacing = facing;
            string desiredClip = signedVx > LocomotionVelocityThreshold
                ? "walk"
                : (signedVx < -LocomotionVelocityThreshold ? "walkBack" : "idle");

            if (forceIdleIfStill || !string.Equals(currentClip, desiredClip, StringComparison.Ordinal))
            {
                _ctx.Animator.PlayState(desiredClip);
            }
        }
    }
}
