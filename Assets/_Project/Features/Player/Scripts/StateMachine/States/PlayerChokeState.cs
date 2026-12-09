using UnityEngine;

namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// Kinematic zero-gravity lock holding the player at an exact anchor position while caught by Boss Death's chains.
    /// Blocks all gameplay input and normal damage until EndChokeLock or RestorePlayerControlAndPhysics runs.
    /// </summary>
    public sealed class PlayerChokeState : PlayerStateBase
    {
        private Vector2 _anchorPosition;
        private int _facingDirection = 1;

        public Vector2 AnchorPosition => _anchorPosition;
        public int FacingDirection => _facingDirection;

        public PlayerChokeState(PlayerContext context, PlayerStateMachine machine) : base(context, machine) { }

        public void Configure(Vector2 anchorPosition, int facingDirection)
        {
            _anchorPosition = anchorPosition;
            _facingDirection = facingDirection < 0 ? -1 : 1;
        }

        public override void Enter()
        {
            Ctx.Animator?.HideBow();
            Ctx.SetCrouchCollider(false);
            Ctx.SetExcludeGround(false);
            Ctx.SetKinematic(true);
            Ctx.SetGravityScale(0f);
            Ctx.SnapPosition(_anchorPosition);
            Ctx.Face(_facingDirection);
            Ctx.Animator?.SetChoke(true);
        }

        public override void FixedTick()
        {
            Ctx.MovePosition(_anchorPosition);
        }

        public override void Exit()
        {
            Ctx.Animator?.SetChoke(false);
            Ctx.RestoreDefaultPhysics();
        }
    }
}
