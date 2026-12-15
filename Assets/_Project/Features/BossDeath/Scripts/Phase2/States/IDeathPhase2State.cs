using DeadCells.Core.StateMachine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Extended state contract for Boss Death Phase 2 FSM states.
    /// </summary>
    public interface IDeathPhase2State : IState
    {
        DeathPhase2Action ActionId { get; }
        bool GrantsSuperArmor { get; }
        void OnInterrupted();
    }
}
