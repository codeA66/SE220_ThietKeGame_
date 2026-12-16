using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// Scripted downward dive state for chain-pull exit (kinematic noclip) and DeathArena arrival drop-in (dynamic landing).
    /// Intentionally suppresses stomp combat damage and stomp streak events.
    /// </summary>
    public sealed class PlayerForcedDiveState : PlayerStateBase
    {
        private float _diveSpeed = 18f;
        private bool _noclipGround;

        public bool HasLanded { get; private set; }
        public float DiveSpeed => _diveSpeed;
        public bool NoclipGround => _noclipGround;

        public PlayerForcedDiveState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public void Configure(float diveSpeed, bool noclipGround)
        {
            _diveSpeed = Mathf.Max(0.1f, diveSpeed);
            _noclipGround = noclipGround;
            HasLanded = false;
        }

        public override void Enter()
        {
            HasLanded = false;
            Ctx.Animator?.HideBow();
            Ctx.SetCrouchCollider(false);

            if (_noclipGround)
            {
                Ctx.SetExcludeGround(true);
                Ctx.SetKinematic(true);
                Ctx.SetGravityScale(0f);
            }
            else
            {
                Ctx.SetExcludeGround(false);
                Ctx.SetKinematic(false);
                Ctx.SetGravityScale(Ctx.Config.GravityScale);
                Ctx.SetHorizontalVelocity(0f);
                Ctx.SetVerticalVelocity(-_diveSpeed);
            }
        }

        public override void Tick()
        {
            if (!_noclipGround && !HasLanded && Ctx.IsGrounded)
            {
                HasLanded = true;
                Ctx.SetHorizontalVelocity(0f);
                Ctx.SetVerticalVelocity(0f);
            }
        }

        public override void FixedTick() => FixedTick(Time.fixedDeltaTime);

        public void FixedTick(float fixedDeltaTime)
        {
            if (_noclipGround)
            {
                float dt = Mathf.Max(0f, fixedDeltaTime);
                Ctx.MovePosition(Ctx.Position + Vector2.down * (_diveSpeed * dt));
                return;
            }

            Ctx.SetHorizontalVelocity(0f);
            if (HasLanded || Ctx.IsGrounded)
            {
                HasLanded = true;
                Ctx.SetVerticalVelocity(0f);
            }
            else
            {
                Ctx.SetVerticalVelocity(-_diveSpeed);
            }
        }

        public override void Exit()
        {
            HasLanded = false;
            Ctx.RestoreDefaultPhysics();
        }
    }
}
