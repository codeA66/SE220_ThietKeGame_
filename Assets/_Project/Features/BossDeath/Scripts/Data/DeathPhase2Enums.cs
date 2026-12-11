namespace DeadCells.BossDeath
{
    /// <summary>
    /// High-level combat actions selected by DeathPhase2AiDirector.
    /// </summary>
    public enum DeathPhase2Action
    {
        None = 0,
        GuillotineDive = 1,
        SpireLattice = 2,
        BlinkReap = 3,
        CrossRend = 4,
        VoltaicLance = 5,
        EclipseJudgement = 6
    }

    /// <summary>
    /// Concrete Phase 2 skill identifiers covering 5 active skills and the interactive ultimate.
    /// </summary>
    public enum DeathPhase2SkillId
    {
        P2_01_GuillotineDive = 0,
        P2_02_SpireLattice = 1,
        P2_03_BlinkReap = 2,
        P2_04_CrossRend = 3,
        P2_05_VoltaicLance = 4,
        P2_ULT_EclipseJudgement = 5
    }

    /// <summary>
    /// Phase 2 encounter escalation stage (Stage 2A Storm Awakening, Stage 2B Blood-Eclipse Overdrive).
    /// </summary>
    public enum DeathPhase2Stage
    {
        Stage2A = 0,
        Stage2B = 1
    }

    /// <summary>
    /// Canonical non-overlapping 2-move combo chains unlocked during Stage 2B Overdrive.
    /// </summary>
    public enum RhythmPairId
    {
        None = 0,
        SpireToLance = 1,
        CrossToBlink = 2,
        BlinkToGuillotine = 3
    }
}
