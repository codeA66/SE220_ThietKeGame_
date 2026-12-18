using DeadCells.Core.Audio;
using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    public class PlayerRunState : PlayerStateBase
    {
        private const float FootstepInterval = 0.28f;
        private float _footstepTimer;

        public PlayerRunState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public override void Enter()
        {
            _footstepTimer = 0.08f;
            Ctx.SetGravityScale(Ctx.Config.GravityScale);
            Ctx.TryStandUpCollider();
        }

        // Idling on a slope switches gravity off; hand it back on the way out.
        public override void Exit() => Ctx.SetGravityScale(Ctx.Config.GravityScale);

        public override void Tick()
        {
            if (TryGroundedActions() || TryCrouch())
                return;
            if (!Ctx.HasMoveInput)
                Machine.ChangeState(Machine.Idle);
        }

        public override void FixedTick()
        {
            Ctx.FaceInput();
            Ctx.ApplyGroundedMove(Ctx.Input.MoveX * Ctx.Config.RunSpeed);
            if (Ctx.IsGrounded && Mathf.Abs(Ctx.Input.MoveX) > 0.1f)
            {
                _footstepTimer -= Time.fixedDeltaTime;
                if (_footstepTimer <= 0f)
                {
                    _footstepTimer = FootstepInterval;
                    CombatAudioHub.Play(SfxId.FootstepStone, 0.42f);
                }
            }
        }
    }
}
