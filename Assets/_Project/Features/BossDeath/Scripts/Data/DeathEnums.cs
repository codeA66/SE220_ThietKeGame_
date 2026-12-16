namespace DeadCells.BossDeath
{
    /// <summary>
    /// High-level boss combat actions selected by the 0BC AI or forced on stage escalation.
    /// </summary>
    public enum DeathAction
    {
        None = 0,
        ScytheCombo = 1,
        BigScytheAttack = 2,
        ScytheThrow = 3,
        SoulShot = 4,
        SoulBlast = 5,
        SoulUltimate = 6
    }

    /// <summary>
    /// Concrete skill identifiers matching the 7 Dead Cells 0BC Death skills in CDB.
    /// </summary>
    public enum DeathSkillId
    {
        ScytheCombo = 0,
        BigScytheAtkDown = 1,
        BigScytheAtkUp = 2,
        ScytheThrow = 3,
        SoulShot = 4,
        SoulBlast = 5,
        SoulUltimate = 6
    }

    /// <summary>
    /// Aerial movement modes driven by the 30 Hz-calibrated DeathMovementMotor.
    /// </summary>
    public enum DeathMoveMode
    {
        None = 0,
        Constant = 1,
        Distance = 2,
        Linear = 3,
        HoverHero = 4,
        Phase0Roam = 5
    }

    /// <summary>
    /// High-level lifecycle state of the BossEncounterController inside DeathArena.
    /// </summary>
    public enum BossEncounterState
    {
        Idle = 0,
        ArrivalCinematic = 1,
        IntroCinematic = 2,
        Fighting = 3,
        PhaseTransition = 4,
        DefeatCinematic = 5,
        Completed = 6,
        Aborted = 7,
        FakeVictoryLure = 8,
        Phase2Awakening = 9
    }

    /// <summary>
    /// Controls how BossEncounterController transitions after Phase 1 completes.
    /// Immediate preserves standalone Phase 1 behavior; FakeVictoryExitAmbush enters the Phase 2 lure.
    /// </summary>
    public enum EncounterPhaseHandoffMode
    {
        Immediate = 0,
        FakeVictoryExitAmbush = 1
    }
}
