using System;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Prewarmed afterimage ghost used by Blink-Reap Crescent (P2_03) and Voltaic Lance Skewer (P2_05).
    /// Cached per-instance tint. Blink samples the visual anchor, not its moving pool parent.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EclipseAfterimageEntity : MonoBehaviour, IPooledBossSubEntity
    {
        private static readonly int ColorPropId = Shader.PropertyToID("_Color");
        private static readonly int EmissionPropId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private SpriteRenderer _spriteRenderer;

        private MaterialPropertyBlock _mpb, _savedProperties;
        private Vector3 _anchor, _savedLocalPosition;
        private Color _savedColor;
        private Sprite _savedSprite;
        private bool _savedFlip, _usesEmission;
        internal bool IsBlink { get; private set; }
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

        // FixedUpdate/parent motion can follow a pool tick. Pin again before drawing.
        private void LateUpdate() => PinBlinkAnchor();

        internal void PinBlinkAnchor()
        {
            if (IsBlink && _isActiveInPool) transform.position = _anchor;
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
            Begin(position, sprite, flipX, initialTint, fadeDurationSeconds, blink: false);
        }

        internal void ActivateBlink(Vector3 anchor, Sprite sprite, bool flipX, Color tint)
        {
            Begin(anchor, sprite, flipX, tint, .22f, blink: true);
        }

        private void Begin(Vector3 position, Sprite sprite, bool flipX, Color initialTint,
            float fadeDurationSeconds, bool blink)
        {
            EnsureComponents();
            RestoreBlink();
            IsBlink = blink;
            var shared = _spriteRenderer != null ? _spriteRenderer.sharedMaterial : null;
            _usesEmission = shared != null && shared.HasProperty(EmissionPropId);

            if (blink)
            {
                _anchor = position;
                _savedLocalPosition = transform.localPosition;
                _savedColor = _spriteRenderer.color;
                _savedFlip = _spriteRenderer.flipX;
                _savedSprite = _spriteRenderer.sprite;
                _spriteRenderer.GetPropertyBlock(_savedProperties);
                _spriteRenderer.GetPropertyBlock(_mpb);
            }
            else
            {
                position.z = transform.position.z;
                if (_spriteRenderer != null)
                {
                    _spriteRenderer.GetPropertyBlock(_mpb);
                }
            }

            _isReturning = false;
            _initialTint = initialTint;
            _currentTint = initialTint;
            _fadeDurationSeconds = Mathf.Max(0.02f, fadeDurationSeconds);
            _elapsed = 0f;

            transform.position = position;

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

            PinBlinkAnchor();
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
                if (IsBlink) RestoreBlink();
                else ApplyTintViaPropertyBlock(Color.clear);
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

        private void RestoreBlink()
        {
            if (!IsBlink) return;
            IsBlink = false;
            _usesEmission = false;
            _currentTint = Color.clear;
            transform.localPosition = _savedLocalPosition;
            _spriteRenderer.sprite = _savedSprite;
            _spriteRenderer.flipX = _savedFlip;
            _spriteRenderer.color = _savedColor;
            _spriteRenderer.SetPropertyBlock(_savedProperties.isEmpty ? null : _savedProperties);
            _mpb.Clear();
        }

        private void ApplyTintViaPropertyBlock(Color tint)
        {
            if (_spriteRenderer == null)
            {
                return;
            }

            // EmissiveHdr2D multiplies tex.a by _EmissionColor.a and vertex alpha.
            // Apply _EmissionColor on EmissiveHdr2D for BOTH Activate() and ActivateBlink();
            // fall back cleanly when renderer uses a non-emission material.
            if (_usesEmission)
            {
                _mpb.SetColor(EmissionPropId, tint);
                _spriteRenderer.SetPropertyBlock(_mpb);
                return;
            }

            if (IsBlink)
            {
                _spriteRenderer.color = tint;
                return;
            }

            _mpb.SetColor(ColorPropId, tint);
            _spriteRenderer.SetPropertyBlock(_mpb);
        }

        private void EnsureComponents()
        {
            _mpb ??= new MaterialPropertyBlock();
            _savedProperties ??= new MaterialPropertyBlock();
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
