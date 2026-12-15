namespace DeadCells.BossDeath
{
    /// <summary>
    /// Neutral aerial hover state that paces AI lockouts and dispatches decisions from
    /// DeathPhase2AiDirector (Stage 2B Overdrive scream, Storm-Charge Ult, Rhythm Pairs, or solo skills).
    /// </summary>
    public sealed class P2ActionSelectState : IDeathPhase2State
    {
        private readonly DeathPhase2Context _ctx;

        public DeathPhase2Action ActionId => DeathPhase2Action.None;
        public bool GrantsSuperArmor => false;

        public P2ActionSelectState(DeathPhase2Context ctx)
        {
            _ctx = ctx;
        }

        public void Enter()
        {
            _ctx.IsChargingSkill = false;
            _ctx.HasSuperArmor = false;
            _ctx.Animator?.PlayState("p2_idle", _ctx.SpeedMultiplier);
            _ctx.Motor?.BeginHoverHero();
        }

        public void Exit() { }

        public void Tick()
        {
            if (!_ctx.Controller.IsCombatActive || _ctx.Controller.IsPhaseCompleted || _ctx.IsCinematicActive)
            {
                return;
            }

            float now = _ctx.Controller.Now;
            if (now < _ctx.AiLockUntil)
            {
                return;
            }

            if (_ctx.Controller.ForcedAction != DeathPhase2Action.None)
            {
                DeathPhase2Action forced = _ctx.Controller.ForcedAction;
                _ctx.Controller.SetForcedActionForTests(DeathPhase2Action.None);
                _ctx.Controller.TryDispatchActionState(forced);
                return;
            }

            AiPerceptionSnapshot snap = _ctx.BuildPerceptionSnapshot(now);
            AiDecision decision = _ctx.Director.ChooseNextDecision(in snap);
            _ctx.Controller.TryDispatchDecision(in decision);
        }

        public void FixedTick() { }

        public void OnInterrupted()
        {
            _ctx.Motor?.StopImmediate();
        }
    }
}
