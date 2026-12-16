namespace DeadCells.BossDeath
{
    /// <summary>
    /// Common lifecycle contract for prewarmed Phase 2 sub-entities managed by <see cref="BossSubEntityPools"/>.
    /// </summary>
    public interface IPooledBossSubEntity
    {
        bool IsActiveInPool { get; }

        void ReturnToPool();

        void Tick(float dt);
    }
}
