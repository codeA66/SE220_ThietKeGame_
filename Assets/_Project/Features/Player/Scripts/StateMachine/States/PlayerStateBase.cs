namespace DeadCells.Player.StateMachine.States
{
    /// <summary>
    /// Shared plumbing and the common transition checks used by grounded and airborne states.
    /// </summary>
    public abstract class PlayerStateBase : IPlayerState
    {
        protected readonly PlayerContext Ctx;
        protected readonly PlayerStateMachine Machine;

        protected PlayerStateBase(PlayerContext context, PlayerStateMachine machine)
        {
            Ctx = context;
            Machine = machine;
        }

        public virtual void Enter() { }
        public virtual void Exit() { }
        public virtual void Tick() { }
        public virtual void FixedTick() { }

        /// <summary>
        /// Roll, attack, drop through, jump or fall from a grounded state. Returns true if a transition started.
        /// </summary>
        protected bool TryGroundedActions()
        {
            if (TryRoll() || TryAttack() || TryDrink())
                return true;

            if (Ctx.TryDropThrough())
                return Machine.ChangeState(Machine.Fall);

            if (TryClimb())
                return true;

            if (Ctx.JumpBuffered && Ctx.WithinCoyoteTime && !Ctx.IsDownHeld)
                return Machine.ChangeState(Machine.Jump);

            if (!Ctx.IsGrounded)
                return Machine.ChangeState(Machine.Fall);

            return false;
        }

        /// <summary>
        /// Stomp, attack, roll, climb, ledge climb, wall cling or air jump while airborne. Returns true if a transition started.
        /// </summary>
        protected bool TryAirActions()
        {
            if (Ctx.IsDownHeld && Ctx.Input.JumpPressed)
                return Machine.ChangeState(Machine.Stomp);

            if (Ctx.Config.AllowAirAttack && TryAttack())
                return true;

            return TryRoll() || TryClimb() || TryLedgeClimb() || TryWallCling() || TryAirJump();
        }

        protected bool TryWallCling() => Ctx.TryFindWall(out _) && Machine.ChangeState(Machine.WallCling);

        /// <summary>
        /// Grab a chain or vine the player overlaps while holding up. A grab that would start at or
        /// above the chain top is refused, because the trigger overhangs its deck by half a unit.
        /// </summary>
        protected bool TryClimb() =>
            Ctx.IsUpHeld && Ctx.CanMountClimbableUpward() && Machine.ChangeState(Machine.Climb);

        /// <summary>
        /// Crouch when holding down or crouch on the ground. Returns true if a transition started.
        /// </summary>
        protected bool TryCrouch() => Ctx.IsCrouchHeld && Ctx.IsGrounded && Machine.ChangeState(Machine.Crouch);

        /// <summary>
        /// Idle, Run or Crouch depending on grounding/ceiling/input, or Fall when airborne.
        /// </summary>
        protected void ReturnToDefault() => Machine.ChangeState(Machine.ResolveDefaultState());

        /// <summary>
        /// Drink a flask when grounded, a charge is ready and life is not full.
        /// </summary>
        protected bool TryDrink()
        {
            var health = Ctx.Health;
            return Ctx.Input.HealPressed && Ctx.IsGrounded && Ctx.Flask != null && Ctx.Flask.IsReady
                && health != null && health.IsAlive && health.Current < health.Max
                && Machine.ChangeState(Machine.Drink);
        }

        protected bool TryRoll() => Ctx.Input.RollPressed && Ctx.CanRoll && Machine.ChangeState(Machine.Roll);

        /// <summary>
        /// Starts a swing, continuing a combo that a roll interrupted if it is still within the carry window.
        /// </summary>
        protected bool TryAttack()
        {
            if (!Ctx.Input.AttackPressed || Ctx.Weapons.Equipped == PlayerWeaponSlot.None)
                return false;
            if (Ctx.Weapons.Equipped == PlayerWeaponSlot.Bow)
                return Ctx.Bow.CanShoot && Machine.ChangeState(Machine.BowAttack);
            Ctx.PendingComboIndex = Ctx.TakeComboStartIndex();
            return Machine.ChangeState(Machine.Attack);
        }

        /// <summary>
        /// Mantle onto a ledge in front of the player. Returns true if a transition started.
        /// </summary>
        protected bool TryLedgeClimb()
        {
            if (!Ctx.TryFindLedge(out var standPoint))
                return false;
            Ctx.LedgeStandPoint = standPoint;
            return Machine.ChangeState(Machine.LedgeClimb);
        }

        /// <summary>
        /// Jump again while airborne if an air jump is available. Returns true if a transition started.
        /// </summary>
        protected bool TryAirJump() =>
            (!Ctx.IsColliderCrouched || Ctx.CanStandUp()) && Ctx.CanAirJump && Machine.ChangeState(Machine.AirJump);

        protected void ApplyAirControl()
        {
            if (Ctx.IsWallJumpHorizontalLocked)
                return;
            Ctx.FaceInput();
            Ctx.SetHorizontalVelocity(Ctx.Input.MoveX * Ctx.Config.AirSpeed);
        }
    }
}
