using System;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Prewarmed afterimage ghost used by Blink-Reap Crescent (P2_03) and Voltaic Lance Skewer (P2_05).
    /// Fades strictly via a cached MaterialPropertyBlock — zero per-instance material cloning.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EclipseAfterimageEntity : MonoBehaviour, IPooledBossSubEntity
    {
        private static readonly int ColorPropId = Shader.PropertyToID("_Color");

        [SerializeField] private SpriteRenderer _spriteRenderer;

        private MaterialPropertyBlock _mpb;
        private Action<EclipseAfterimageEntity> _poolRelease;
        private Color _initialTint = new Color(0.96f, 0.62f, 0f, 0.72f);
        private Color _currentTint;
        private float _fadeDurationSeconds = 0.25f;
        private float _elapsed;
        private bool _isActiveInPool;
        private bool _isReturning;

        public bool AutoTickInUnityLifecycle { get; set; }
        public bool IsActiveInPool => _isActiveInPool;
        public SpriteRenderer SpriteRenderer
        {
            get
            {
                EnsureComponents();
                return _spriteRenderer;
            }
        }
        public Color CurrentTint => _currentTint;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDisable()
        {
            if (_isActiveInPool && !_isReturning)
            {
                ReturnToPool();
            }
        }

        private void Update()
        {
            if (AutoTickInUnityLifecycle && _isActiveInPool)
            {
                Tick(Time.deltaTime);
            }
        }

        public void SetPoolRelease(Action<EclipseAfterimageEntity> poolRelease)
        {
            _poolRelease = poolRelease;
        }

        public void Activate(
            Vector2 position,
            Sprite sprite,
            bool flipX,
            Color initialTint,
            float fadeDurationSeconds = 0.25f)
        {
            EnsureComponents();

            _isReturning = false;
            _initialTint = initialTint;
            _currentTint = initialTint;
            _fadeDurationSeconds = Mathf.Max(0.02f, fadeDurationSeconds);
            _elapsed = 0f;

            transform.position = new Vector3(position.x, position.y, transform.position.z);

            if (_spriteRenderer != null)
            {
                if (sprite != null)
                {
                    _spriteRenderer.sprite = sprite;
                }

                _spriteRenderer.flipX = flipX;
                _spriteRenderer.enabled = true;
                ApplyTintViaPropertyBlock(_currentTint);
            }

            _isActiveInPool = true;
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
        }

        public void Tick(float dt)
        {
            if (!_isActiveInPool || _isReturning || dt <= 0f)
            {
                return;
            }

            _elapsed += dt;
            float t = Mathf.Clamp01(_elapsed / _fadeDurationSeconds);
            _currentTint = new Color(_initialTint.r, _initialTint.g, _initialTint.b, _initialTint.a * (1f - t));
            ApplyTintViaPropertyBlock(_currentTint);

            if (t >= 1f)
            {
                ReturnToPool();
            }
        }

        public void ReturnToPool()
        {
            if (_isReturning)
            {
                return;
            }

            bool wasActive = _isActiveInPool;
            _isReturning = true;
            _isActiveInPool = false;

            if (_spriteRenderer != null)
            {
                _spriteRenderer.enabled = false;
                ApplyTintViaPropertyBlock(Color.clear);
            }

            if (this != null && gameObject != null && gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }

            if (wasActive)
            {
                _poolRelease?.Invoke(this);
            }

            _isReturning = false;
        }

        private void ApplyTintViaPropertyBlock(Color tint)
        {
            if (_spriteRenderer == null)
            {
                return;
            }

            if (_mpb == null)
            {
                _mpb = new MaterialPropertyBlock();
            }

            _mpb.SetColor(ColorPropId, tint);
            _spriteRenderer.SetPropertyBlock(_mpb);
        }

        private void EnsureComponents()
        {
            if (_spriteRenderer == null)
            {
                _spriteRenderer = GetComponent<SpriteRenderer>();
                if (_spriteRenderer == null)
                {
                    _spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
                }
            }
        }
    }
}
