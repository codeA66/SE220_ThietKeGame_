using System.Collections.Generic;
using UnityEngine;

namespace DeadCells.VFX
{
    /// <summary>
    /// Object pool for one-shot sprite effects. Instances are created in Awake (prewarm) and only
    /// grow if more effects than the prewarm count play at the same time.
    /// </summary>
    public class VfxSpawner : MonoBehaviour
    {
        [Tooltip("Effects to pre-pool at startup.")]
        [SerializeField] private VfxDefinition[] _prewarm;

        private readonly Dictionary<VfxDefinition, Stack<PooledVfx>> _pools = new();
        private readonly List<PooledVfx> _active = new();

        private void Awake()
        {
            if (_prewarm == null)
                return;
            foreach (var definition in _prewarm)
                Prewarm(definition);
        }

        private void Start()
        {
            GeneratedVfx.PrewarmCommon(this);
        }

        /// <summary>
        /// Ensures at least <see cref="VfxDefinition.PrewarmCount"/> pooled instances exist for the definition.
        /// </summary>
        public void Prewarm(VfxDefinition definition)
        {
            if (definition == null)
                return;
            var pool = GetPool(definition);
            for (int i = pool.Count; i < definition.PrewarmCount; i++)
                pool.Push(Create(definition));
        }

        /// <summary>
        /// Plays an effect once. angle rotates it in degrees around its pivot (counter-clockwise); scale
        /// multiplies the size set on the definition.
        /// </summary>
        public void Play(VfxDefinition definition, Vector3 position, bool flipX = false, float angle = 0f, float scale = 1f)
        {
            if (definition == null)
                return;
            var pool = GetPool(definition);
            var vfx = pool.Count > 0 ? pool.Pop() : Create(definition);
            vfx.Play(position, flipX, angle, scale);
            _active.Add(vfx);
        }

        /// <summary>
        /// Plays an effect and returns its active PooledVfx handle so callers can attach, loop,
        /// set velocity/speed/timebase, or cancel/release it cleanly.
        /// </summary>
        public PooledVfx PlayHandle(VfxDefinition definition, Vector2 position, bool flipX = false, float angle = 0f, float scale = 1f)
        {
            if (definition == null)
                return null;
            var pool = GetPool(definition);
            var vfx = pool.Count > 0 ? pool.Pop() : Create(definition);
            vfx.Play(new Vector3(position.x, position.y, 0f), flipX, angle, scale);
            _active.Add(vfx);
            return vfx;
        }

        /// <summary>
        /// Cleanly stops and returns every active PooledVfx owned by this spawner to its pool.
        /// </summary>
        public void ReleaseAllActive()
        {
            while (_active.Count > 0)
            {
                int lastIndex = _active.Count - 1;
                PooledVfx vfx = _active[lastIndex];
                _active.RemoveAt(lastIndex);
                if (vfx != null)
                {
                    vfx.StopAndRelease();
                }
            }
        }

        private Stack<PooledVfx> GetPool(VfxDefinition definition)
        {
            if (!_pools.TryGetValue(definition, out var pool))
            {
                pool = new Stack<PooledVfx>(definition.PrewarmCount);
                _pools.Add(definition, pool);
            }
            return pool;
        }

        private PooledVfx Create(VfxDefinition definition)
        {
            var go = new GameObject(definition.name);
            go.transform.SetParent(transform, false);
            go.SetActive(false);
            go.AddComponent<SpriteRenderer>();
            var vfx = go.AddComponent<PooledVfx>();
            vfx.Init(definition, Release);
            return vfx;
        }

        private void Release(PooledVfx vfx)
        {
            _active.Remove(vfx);
            GetPool(vfx.Definition).Push(vfx);
        }
    }
}
