using DeadCells.Core.StateMachine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Stages 1-3 neutral flight and action-selection hub.
    /// Flies in HoverHero trajectory (clamped to [floorY + 2.5u, floorY + 4.8u]) while AI lock cools down,
    /// and dispatches registered combat skill states when ready.
    /// </summary>
    public sealed class DeathActionSelectState : IState
    {
        private readonly DeathContext _ctx;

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
            _ctx.Animator.PlayState("idle");
        }

        public void Exit() { }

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
    }
}
