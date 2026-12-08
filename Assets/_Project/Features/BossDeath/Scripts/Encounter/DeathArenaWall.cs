using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Vertical sliding bone-and-hand barrier locking DAMiddle boundaries during the boss fight.
    /// Keeps solid collision on layer Ground (6) and advances its 0.8s slide with unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathArenaWall : MonoBehaviour
    {
        public const int GroundLayer = 6;
        public const float DefaultSlideDuration = 0.8f;

        [Header("References")]
        [SerializeField] private BoxCollider2D _wallCollider;
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _closeSfx;

        [Header("Slide Settings")]
        [SerializeField] private bool _startClosed = false;
        [SerializeField, Min(0.01f)] private float _slideDuration = DefaultSlideDuration;
        [SerializeField, Min(0f)] private float _openOffsetY = 8f;

        private Vector3 _closedVisualLocalPos;
        private bool _hasVisualBaseline;
        private bool _isSliding;

        public bool IsClosed { get; private set; }
        public float SlideProgress { get; private set; }
        public float SlideDuration => _slideDuration;
        public BoxCollider2D WallCollider => _wallCollider;
        public Transform VisualRoot => _visualRoot;

        private void Awake()
        {
            EnsureSetup();
            if (_startClosed)
            {
                Close(animate: false);
            }
            else
            {
                Open();
            }
        }

        private void Update()
        {
            if (_isSliding)
            {
                Tick(Time.unscaledDeltaTime);
            }
        }

        public void Configure(
            BoxCollider2D wallCollider,
            Transform visualRoot = null,
            AudioClip closeSfx = null,
            AudioSource audioSource = null,
            float slideDuration = DefaultSlideDuration,
            float openOffsetY = 8f)
        {
            _wallCollider = wallCollider;
            _visualRoot = visualRoot;
            _closeSfx = closeSfx;
            _audioSource = audioSource;
            _slideDuration = Mathf.Max(0.01f, slideDuration);
            _openOffsetY = Mathf.Max(0f, openOffsetY);
            _hasVisualBaseline = false;
            EnsureSetup();
        }

        public void Close(bool animate = true)
        {
            EnsureSetup();
            bool wasClosed = IsClosed;
            IsClosed = true;

            if (_wallCollider != null)
            {
                _wallCollider.gameObject.layer = GroundLayer;
                _wallCollider.isTrigger = false;
                _wallCollider.enabled = true;
            }

            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(true);
            }

            if (animate && _slideDuration > 0f)
            {
                if (!wasClosed)
                {
                    SlideProgress = 0f;
                    _isSliding = true;
                    ApplyVisualSlide(SlideProgress);
                    PlayCloseSfx();
                }
            }
            else
            {
                SlideProgress = 1f;
                _isSliding = false;
                ApplyVisualSlide(1f);
            }
        }

        public void Open()
        {
            EnsureSetup();
            IsClosed = false;
            _isSliding = false;
            SlideProgress = 0f;

            if (_wallCollider != null)
            {
                _wallCollider.enabled = false;
            }

            ApplyVisualSlide(0f);
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(false);
            }
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (!_isSliding || !IsClosed)
            {
                return;
            }

            float dt = Mathf.Max(0f, unscaledDeltaTime);
            if (_slideDuration <= 0f)
            {
                SlideProgress = 1f;
                _isSliding = false;
            }
            else
            {
                SlideProgress = Mathf.Clamp01(SlideProgress + dt / _slideDuration);
                if (SlideProgress >= 1f)
                {
                    _isSliding = false;
                }
            }

            ApplyVisualSlide(SlideProgress);
        }

        private void EnsureSetup()
        {
            gameObject.layer = GroundLayer;

            if (_wallCollider == null && !TryGetComponent(out _wallCollider))
            {
                _wallCollider = gameObject.AddComponent<BoxCollider2D>();
            }

            if (_wallCollider != null)
            {
                _wallCollider.gameObject.layer = GroundLayer;
                _wallCollider.isTrigger = false;
            }

            if (_audioSource == null)
            {
                TryGetComponent(out _audioSource);
            }

            if (!_hasVisualBaseline && _visualRoot != null)
            {
                _closedVisualLocalPos = _visualRoot.localPosition;
                _hasVisualBaseline = true;
            }
        }

        private void ApplyVisualSlide(float progress)
        {
            if (_visualRoot == null)
            {
                return;
            }

            float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), 2f);
            Vector3 startPos = _closedVisualLocalPos + Vector3.up * _openOffsetY;
            _visualRoot.localPosition = Vector3.Lerp(startPos, _closedVisualLocalPos, eased);
        }

        private void PlayCloseSfx()
        {
            if (_closeSfx == null || _audioSource == null || !Application.isPlaying)
            {
                return;
            }

            _audioSource.PlayOneShot(_closeSfx);
        }
    }
}
