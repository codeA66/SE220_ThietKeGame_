using DeadCells.Core.StateMachine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Inactive pre-intro, post-lethal, and aborted idle state for Boss Death.
    /// </summary>
    public sealed class DeathDormantState : IState
    {
        private readonly DeathContext _ctx;

        public DeathDormantState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            _ctx.Motor.StopImmediate();
            _ctx.Animator.PlayState("idle");
        }

        public void Exit() { }

        public void Tick() { }

        public void FixedTick() { }
    }
}
