using UnityEngine;

namespace DeadCells.Combat
{
    /// <summary>
    /// Marks a collider as hittable and points it at the Health that takes the damage.
    /// Caches the target's SpriteRenderer so hot-path consumers avoid hierarchy lookups in FixedUpdate.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class Hurtbox : MonoBehaviour
    {
        [SerializeField] private Health _health;
        [SerializeField] private SpriteRenderer _renderer;

        private SpriteRenderer _cachedRenderer;
        private bool _rendererResolved;

        public IDamageable Target => _health;

        public SpriteRenderer CachedRenderer
        {
            get
            {
                if (_renderer != null)
                    return _renderer;
                if (!_rendererResolved)
                {
                    ResolveRenderer(cacheNull: true);
                }
                return _cachedRenderer;
            }
        }

        private void Awake()
        {
            ResolveRenderer(cacheNull: false);
        }

        private void ResolveRenderer(bool cacheNull)
        {
            if (_renderer != null)
            {
                _cachedRenderer = _renderer;
                _rendererResolved = true;
                return;
            }

            _cachedRenderer = _health != null
                ? _health.GetComponentInChildren<SpriteRenderer>()
                : GetComponentInChildren<SpriteRenderer>();
            if (_cachedRenderer != null || cacheNull)
                _rendererResolved = true;
        }
    }
}
