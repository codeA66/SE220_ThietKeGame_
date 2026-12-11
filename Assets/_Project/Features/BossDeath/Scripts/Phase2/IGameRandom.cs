using System;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Abstraction over random number generation so Boss AI selection is deterministic
    /// in EditMode soak tests while using UnityEngine.Random at runtime.
    /// </summary>
    public interface IGameRandom
    {
        /// <summary>Returns a sample uniformly distributed in [0, 1).</summary>
        float NextFloat01();

        /// <summary>Returns a sample in [minInclusive, maxInclusive] (or [min, max) depending on implementation).</summary>
        float Range(float minInclusive, float maxInclusive);

        /// <summary>Returns an integer in [minInclusive, maxExclusive).</summary>
        int RangeInt(int minInclusive, int maxExclusive);
    }

    /// <summary>
    /// Deterministic, zero-allocation Xorshift32 RNG for reproducible Boss AI simulation and unit tests.
    /// </summary>
    public sealed class SeededGameRandom : IGameRandom
    {
        public const uint DefaultSeed = 0x6D2B79F5u;
        private const float FloatScale = 1f / 16777216f;

        private uint _state;

        public uint State => _state;

        public SeededGameRandom(uint seed = DefaultSeed)
        {
            Reset(seed);
        }

        public void Reset(uint seed)
        {
            _state = seed == 0u ? DefaultSeed : seed;
        }

        public uint NextUInt32()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        public float NextFloat01()
        {
            return (NextUInt32() >> 8) * FloatScale;
        }

        public float Range(float minInclusive, float maxInclusive)
        {
            if (maxInclusive <= minInclusive)
            {
                return minInclusive;
            }

            return minInclusive + (maxInclusive - minInclusive) * NextFloat01();
        }

        public int RangeInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }

            ulong span = (ulong)((long)maxExclusive - minInclusive);
            uint sample = NextUInt32();
            return minInclusive + (int)(sample % span);
        }
    }

    /// <summary>
    /// Runtime RNG adapter backed by UnityEngine.Random with zero per-call heap allocations.
    /// </summary>
    public sealed class UnityGameRandom : IGameRandom
    {
        private const float MaxExclusiveFloat01 = 0.99999994f;

        public float NextFloat01()
        {
            float value = UnityEngine.Random.value;
            return value >= 1f ? MaxExclusiveFloat01 : value;
        }

        public float Range(float minInclusive, float maxInclusive)
        {
            if (maxInclusive <= minInclusive)
            {
                return minInclusive;
            }

            return UnityEngine.Random.Range(minInclusive, maxInclusive);
        }

        public int RangeInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }

            return UnityEngine.Random.Range(minInclusive, maxExclusive);
        }
    }
}
