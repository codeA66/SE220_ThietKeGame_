using DeadCells.Core;
using DeadCells.Player.StateMachine.States;

namespace DeadCells.Player.StateMachine
{
    /// <summary>
    /// Owns every player state (created once) and the single active state.
    /// All transitions go through ChangeState.
    /// </summary>
    public class PlayerStateMachine
    {
        private readonly DeadCells.Core.StateMachine.StateMachine _core = new();
        private readonly PlayerContext _context;

        public PlayerStateMachine(PlayerContext context)
        {
            _context = context;
            Idle = new PlayerIdleState(context, this);
            Run = new PlayerRunState(context, this);
            Jump = new PlayerJumpState(context, this);
            Fall = new PlayerFallState(context, this);
            Land = new PlayerLandState(context, this);
            Roll = new PlayerRollState(context, this);
            Attack = new PlayerAttackState(context, this);
            BowAttack = new PlayerBowAttackState(context, this);
            LedgeClimb = new PlayerLedgeClimbState(context, this);
            AirJump = new PlayerAirJumpState(context, this);
            Stomp = new PlayerStompState(context, this);
            Climb = new PlayerClimbState(context, this);
            WallCling = new PlayerWallClingState(context, this);
            Crouch = new PlayerCrouchState(context, this);
            Hurt = new PlayerHurtState(context, this);
            Dead = new PlayerDeadState(context, this);
            Spawn = new PlayerSpawnState(context, this);
            ScriptedWalk = new PlayerScriptedWalkState(context, this);
            Choke = new PlayerChokeState(context, this);
            ForcedDive = new PlayerForcedDiveState(context, this);
        }

        public IPlayerState Current => (IPlayerState)_core.Current;

        public IPlayerState Idle { get; }
        public IPlayerState Run { get; }
        public IPlayerState Jump { get; }
        public IPlayerState Fall { get; }
        public IPlayerState Land { get; }
        public IPlayerState Roll { get; }
        public IPlayerState Attack { get; }
        public IPlayerState BowAttack { get; }
        public IPlayerState LedgeClimb { get; }
        public IPlayerState AirJump { get; }
        public IPlayerState Stomp { get; }
        public IPlayerState Climb { get; }
        public IPlayerState WallCling { get; }
        public IPlayerState Crouch { get; }
        public IPlayerState Hurt { get; }
        public IPlayerState Dead { get; }
        public IPlayerState Spawn { get; }
        public PlayerScriptedWalkState ScriptedWalk { get; }
        public PlayerChokeState Choke { get; }
        public PlayerForcedDiveState ForcedDive { get; }

        /// <summary>
        /// Switches state. Only one transition is accepted per Tick.
        /// Returns false if a transition already happened in the current Tick.
        /// </summary>
        public bool ChangeState(IPlayerState next)
        {
            var previous = _core.Current;
            if (!_core.ChangeState(next))
                return false;
            GameDebug.Log($"{previous?.GetType().Name ?? "None"} -> {next.GetType().Name}", LogTopic.Gameplay);
            return true;
        }

        /// <summary>
        /// Switches state even if a transition already happened in this Tick. Only for interrupts that
        /// must not be lost (taking damage, dying).
        /// </summary>
        public void ForceChangeState(IPlayerState next)
        {
            var previous = _core.Current;
            _core.ForceChangeState(next);
            GameDebug.Log($"{previous?.GetType().Name ?? "None"} -> {next.GetType().Name}", LogTopic.Gameplay);
        }

        public void Tick() => _core.Tick();

        public void FixedTick() => _core.FixedTick();

        /// <summary>
        /// Resolves the fallback state when an action completes or cancels: Fall when airborne,
        /// Crouch while crouch is held or overhead clearance is blocked, otherwise Run or Idle.
        /// </summary>
        public IPlayerState ResolveDefaultState()
        {
            if (!_context.IsGrounded)
                return Fall;
            if (_context.IsCrouchHeld || !_context.CanStandUp())
                return Crouch;
            return _context.HasMoveInput ? Run : Idle;
        }
    }
}
