using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// Non-interactive scripted transition/walk state: holds invulnerable lock during fades or walks
    /// smoothly along flat ground toward a target X coordinate once grounded.
    /// </summary>
    public sealed class PlayerScriptedWalkState : PlayerStateBase
    {
        private const float ArrivalTolerance = 0.08f;

        private bool _walkEnabled;
        private bool _isBackstep;
        private int _lockedFacing;
        private float _targetX;
        private float _speedMultiplier = 0.38f;

        public bool HasArrived { get; private set; }

        public PlayerScriptedWalkState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public void ConfigureHold()
        {
            _walkEnabled = false;
            _isBackstep = false;
            _lockedFacing = 0;
            HasArrived = false;
        }

        public void ConfigureWalk(float targetX, float speedMultiplier)
        {
            _walkEnabled = true;
            _isBackstep = false;
            _lockedFacing = 0;
            _targetX = targetX;
            _speedMultiplier = Mathf.Clamp(speedMultiplier, 0.05f, 1.5f);
            HasArrived = false;
        }

        public void ConfigureBackstep(float targetX, int lockedFacing, float speedMultiplier)
        {
            _walkEnabled = true;
            _isBackstep = true;
            _lockedFacing = lockedFacing == 0 ? Ctx.FacingDirection : (lockedFacing > 0 ? 1 : -1);
            _targetX = targetX;
            _speedMultiplier = Mathf.Clamp(speedMultiplier, 0.05f, 1.5f);
            HasArrived = false;
        }

        public override void Enter()
        {
            Ctx.SetGravityScale(Ctx.Config.GravityScale);
            Ctx.SetHorizontalVelocity(0f);
            Ctx.IsInvulnerable = true;
            if (_isBackstep && _lockedFacing != 0)
                Ctx.Face(_lockedFacing);
        }

        public override void Exit()
        {
            Ctx.IsInvulnerable = false;
            _walkEnabled = false;
            _isBackstep = false;
            _lockedFacing = 0;
            HasArrived = false;
            if (Ctx.Animator != null && Ctx.Animator.isActiveAndEnabled)
            {
                Ctx.Animator.SetHurt(false);
                Ctx.Animator.SetCrouching(false);
            }
        }

        public override void Tick() { }

        public override void FixedTick()
        {
            if (_isBackstep && _lockedFacing != 0)
                Ctx.Face(_lockedFacing);

            if (!_walkEnabled || HasArrived)
            {
                Ctx.SetHorizontalVelocity(0f);
                Ctx.ClampFallSpeed();
                return;
            }

            if (!_isBackstep && !Ctx.IsGrounded)
            {
                Ctx.SetHorizontalVelocity(0f);
                Ctx.ClampFallSpeed();
                return;
            }

            float dx = _targetX - Ctx.Position.x;
            if (Mathf.Abs(dx) <= ArrivalTolerance)
            {
                Ctx.SetHorizontalVelocity(0f);
                Ctx.ClampFallSpeed();
                HasArrived = true;
                return;
            }

            int dir = dx >= 0f ? 1 : -1;
            float speed = dir * Ctx.Config.RunSpeed * _speedMultiplier;
            if (_isBackstep)
            {
                if (Ctx.IsGrounded)
                {
                    Ctx.ApplyGroundedMove(speed);
                }
                else
                {
                    Ctx.SetHorizontalVelocity(speed);
                    Ctx.ClampFallSpeed();
                }
            }
            else
            {
                Ctx.Face(dir);
                Ctx.ApplyGroundedMove(speed);
            }
        }
    }
}
