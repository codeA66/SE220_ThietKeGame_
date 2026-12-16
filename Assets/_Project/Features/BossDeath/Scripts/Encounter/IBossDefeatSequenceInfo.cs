namespace DeadCells.BossDeath
{
    /// <summary>
    /// Phase-agnostic defeat sequence telemetry consumed by BossEncounterController
    /// without coupling to Phase 1 concrete controller types.
    /// </summary>
    public interface IBossDefeatSequenceInfo
    {
        bool PlayedWinJingle { get; }
        bool WasSkipped { get; }
    }
}
