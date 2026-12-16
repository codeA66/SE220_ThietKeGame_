using DeadCells.CameraSystem;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Vertical sliding bone-and-hand barrier locking DAMiddle boundaries during the boss fight (DeathArenaWall.hx:143-176).
    /// Keeps solid collision on layer Ground (6), mirrors its +90-degree rotated visual root inward toward arena center
    /// via _inwardSign (localScale.y flip when rotated +90 deg, or localScale.x fallback if unrotated), keeps wall visuals
    /// behind foreground Actors (Background / Ground -1), and advances its 0.8s slide with unscaled time.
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
        [SerializeField] private SpriteRenderer _spectralRimGlow;
        [SerializeField] private ParticleSystem _wallSlamDust;
        [SerializeField] private CameraFollow2D _cameraFollow;

        [Header("Orientation & Sorting")]
        [Tooltip("+1 faces right (left arena wall), -1 faces left (right arena wall), mirroring the +90 deg rotated visual inward toward arena center.")]
        [SerializeField] private int _inwardSign = 1;
        [SerializeField] private string _visualSortingLayerName = "Ground";
        [SerializeField] private int _visualSortingOrder = -1;
        [SerializeField] private bool _enforceVisualSorting;

        [Header("Slide Settings")]
        [SerializeField] private bool _startClosed = false;
        [SerializeField, Min(0.01f)] private float _slideDuration = DefaultSlideDuration;
        [SerializeField, Min(0f)] private float _openOffsetY = 8f;

        private Vector3 _closedVisualLocalPos;
        private bool _hasVisualBaseline;
        private bool _isSliding;
        private bool _isRetracting;
        private bool _pendingSlamBurst;
        private Color _spectralRimBaseColor = new Color(0.243f, 0.839f, 0.604f, 0.34f);
        private bool _hasSpectralRimBaseColor;

        public bool IsClosed { get; private set; }
        public bool IsRetracting => _isSliding && _isRetracting;
        public float SlideProgress { get; private set; }
        public float SlideDuration => _slideDuration;
        public int InwardSign => _inwardSign < 0 ? -1 : 1;
        public BoxCollider2D WallCollider => _wallCollider;
        public Transform VisualRoot => _visualRoot;
        public int CloseSfxPlayCount { get; private set; }

        private void Awake()
        {
            EnsureSetup();
            if (_startClosed)
            {
                Close(animate: false);
            }
            else
            {
                Open(animate: false);
            }
        }

        private void Update()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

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
            float openOffsetY = 8f,
            int inwardSign = 1)
        {
            _wallCollider = wallCollider;
            _visualRoot = visualRoot;
            _closeSfx = closeSfx;
            _audioSource = audioSource;
            _slideDuration = Mathf.Max(0.01f, slideDuration);
            _openOffsetY = Mathf.Max(0f, openOffsetY);
            _inwardSign = inwardSign < 0 ? -1 : 1;
            _hasVisualBaseline = false;
            EnsureSetup();
        }

        public void SetInwardSign(int inwardSign)
        {
            _inwardSign = inwardSign < 0 ? -1 : 1;
            ApplyInwardOrientation();
        }

        public void Close(bool animate = true, bool playSfx = true)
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
                    _isRetracting = false;
                    _pendingSlamBurst = true;
                    ApplyVisualSlide(SlideProgress);
                    UpdateSpectralRim(SlideProgress, visible: true);
                    if (playSfx)
                    {
                        PlayCloseSfx();
                    }
                }
            }
            else
            {
                SlideProgress = 1f;
                _isSliding = false;
                _isRetracting = false;
                _pendingSlamBurst = false;
                ApplyVisualSlide(1f);
                UpdateSpectralRim(1f, visible: true);
            }
        }

        public void Open()
        {
            Open(animate: Application.isPlaying);
        }

        public void Open(bool animate)
        {
            EnsureSetup();
            bool wasClosed = IsClosed;
            IsClosed = false;
            _pendingSlamBurst = false;

            if (_wallCollider != null)
            {
                _wallCollider.enabled = false;
            }

            if (_wallSlamDust != null)
            {
                _wallSlamDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            if (animate && wasClosed && _slideDuration > 0f && _visualRoot != null)
            {
                if (SlideProgress <= 0f)
                {
                    SlideProgress = 1f;
                }

                _isSliding = true;
                _isRetracting = true;
                _visualRoot.gameObject.SetActive(true);
                ApplyVisualSlide(SlideProgress);
                UpdateSpectralRim(SlideProgress, visible: true);
                return;
            }

            _isSliding = false;
            _isRetracting = false;
            SlideProgress = 0f;
            ApplyVisualSlide(0f);
            UpdateSpectralRim(0f, visible: false);
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(false);
            }
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (!_isSliding)
            {
                return;
            }

            float dt = Mathf.Max(0f, unscaledDeltaTime);

            if (_isRetracting)
            {
                if (_slideDuration <= 0f)
                {
                    SlideProgress = 0f;
                    _isSliding = false;
                    _isRetracting = false;
                }
                else
                {
                    SlideProgress = Mathf.Clamp01(SlideProgress - dt / _slideDuration);
                    if (SlideProgress <= 0f)
                    {
                        _isSliding = false;
                        _isRetracting = false;
                    }
                }

                ApplyVisualSlide(SlideProgress);
                bool stillVisible = _isSliding && SlideProgress > 0.001f;
                UpdateSpectralRim(SlideProgress, visible: stillVisible);
                if (!stillVisible && _visualRoot != null)
                {
                    _visualRoot.gameObject.SetActive(false);
                }

                return;
            }

            if (!IsClosed)
            {
                _isSliding = false;
                return;
            }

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
            UpdateSpectralRim(SlideProgress, visible: true);

            if (!_isSliding && _pendingSlamBurst)
            {
                _pendingSlamBurst = false;
                TriggerWallSlamFeedback();
            }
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

            if (!_hasSpectralRimBaseColor && _spectralRimGlow != null)
            {
                _spectralRimBaseColor = _spectralRimGlow.color;
                _hasSpectralRimBaseColor = true;
            }

            ApplyInwardOrientation();

            if (_enforceVisualSorting && _visualRoot != null)
            {
                ApplyVisualSorting();
            }
        }

        private void ApplyInwardOrientation()
        {
            if (_visualRoot == null)
            {
                return;
            }

            int sign = InwardSign;
            Vector3 scale = _visualRoot.localScale;
            float zRot = Mathf.Repeat(_visualRoot.localEulerAngles.z + 180f, 360f) - 180f;
            bool isRotatedVertical = Mathf.Abs(Mathf.Abs(zRot) - 90f) <= 15f;

            // Matches DeathArenaWall.hx:143-144: spr.rotation += PI/2; spr.scaleY = dirToHero.
            if (isRotatedVertical)
            {
                float absY = Mathf.Abs(scale.y) > 1e-4f ? Mathf.Abs(scale.y) : 1f;
                scale.y = absY * sign;
            }
            else
            {
                float absX = Mathf.Abs(scale.x) > 1e-4f ? Mathf.Abs(scale.x) : 1f;
                scale.x = absX * sign;
            }

            _visualRoot.localScale = scale;
        }

        private void ApplyVisualSorting()
        {
            SpriteRenderer[] renderers = _visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(_visualSortingLayerName))
                {
                    sr.sortingLayerName = _visualSortingLayerName;
                }

                sr.sortingOrder = _visualSortingOrder;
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
            CloseSfxPlayCount++;
        }

        private void UpdateSpectralRim(float slideProgress, bool visible)
        {
            if (_spectralRimGlow == null)
            {
                return;
            }

            if (!_hasSpectralRimBaseColor)
            {
                _spectralRimBaseColor = _spectralRimGlow.color;
                _hasSpectralRimBaseColor = true;
            }

            _spectralRimGlow.enabled = visible;
            if (visible)
            {
                Color c = _spectralRimBaseColor;
                c.a = _spectralRimBaseColor.a * Mathf.Lerp(0.18f, 1f, Mathf.Clamp01(slideProgress));
                _spectralRimGlow.color = c;
            }
        }

        private void TriggerWallSlamFeedback()
        {
            if (_wallSlamDust != null && Application.isPlaying)
            {
                _wallSlamDust.Play(true);
            }

            if (_cameraFollow != null && Application.isPlaying)
            {
                _cameraFollow.Shake(0.12f, 0.14f);
            }
        }
    }
}
