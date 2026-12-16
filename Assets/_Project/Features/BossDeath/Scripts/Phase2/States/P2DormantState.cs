namespace DeadCells.BossDeath
{
    /// <summary>
    /// Inactive standby state before Phase 2 awakening completes or after Phase 2 lethal interception.
    /// </summary>
    public sealed class P2DormantState : IDeathPhase2State
    {
        private readonly DeathPhase2Context _ctx;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => false;

        public P2DormantState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _ctx.IsChargingSkill = false;
            _ctx.Motor?.StopImmediate();
            _ctx.Animator?.PlayState("p2_idle", 1f);
        }

        public void Exit() { }

        public void Tick() { }

        public void FixedTick() { }

        public void OnInterrupted() { }
    }
}
