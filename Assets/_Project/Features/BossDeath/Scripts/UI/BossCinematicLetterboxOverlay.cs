using DeadCells.Combat;
using DeadCells.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Widescreen 2.35:1 gothic letterbox bars + live 0.6s Hold-to-Skip progress pill living inside
    /// BossCinematicOverlays (preserves the 4 distinct root Canvases invariant).
    /// Driven strictly on unscaled time via BossUnscaledWait pause awareness with zero per-frame allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossCinematicLetterboxOverlay : MonoBehaviour
    {
        public const float DefaultBarHeightFraction = 0.105f;
        public const float DefaultShowDurationSeconds = 0.35f;
        public const float DefaultHideDurationSeconds = 0.30f;
        private const float SkipIdleAlpha = 0.68f;
        private const float SkipHoldingAlpha = 1.0f;

        [Header("Letterbox Bars")]
        [SerializeField] private CanvasGroup _barsGroup;
        [SerializeField] private RectTransform _topBar;
        [SerializeField] private RectTransform _bottomBar;
        [SerializeField, Range(0.05f, 0.18f)] private float _barHeightFraction = DefaultBarHeightFraction;

        [Header("Hold-to-Skip Progress Pill")]
        [SerializeField] private CanvasGroup _skipPromptGroup;
        [SerializeField] private RectTransform _skipFillRect;
        [SerializeField] private Text _skipLabel;

        [Header("Pause Guard")]
        [SerializeField] private HitStop _hitStop;

        private float _currentAmount;
        private float _startAmount;
        private float _targetAmount;
        private float _animElapsed;
        private float _animDuration;
        private bool _isAnimating;
        private bool _skipPromptVisible;
        private float _skipProgress;

        public float CurrentBarAmount => _currentAmount;
        public float TargetBarAmount => _targetAmount;
        public float CurrentSkipProgress => _skipProgress;
        public bool IsSkipPromptVisible => _skipPromptVisible;
        public float BarHeightFraction => _barHeightFraction;
        public RectTransform TopBar => _topBar;
        public RectTransform BottomBar => _bottomBar;
        public CanvasGroup SkipPromptGroup => _skipPromptGroup;
        public RectTransform SkipFillRect => _skipFillRect;
        public Text SkipLabel => _skipLabel;

        private void Awake()
        {
            if (_hitStop == null)
            {
                _hitStop = FindAnyObjectByType<HitStop>();
            }

            ResetImmediate();
        }

        private void Update()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

            if (_isAnimating)
            {
                Tick(Time.unscaledDeltaTime);
            }
        }

        private void OnDisable()
        {
            ResetImmediate();
        }

        public void Configure(
            CanvasGroup barsGroup,
            RectTransform topBar,
            RectTransform bottomBar,
            CanvasGroup skipPromptGroup,
            RectTransform skipFillRect,
            Text skipLabel = null,
            HitStop hitStop = null,
            float barHeightFraction = DefaultBarHeightFraction)
        {
            _barsGroup = barsGroup;
            _topBar = topBar;
            _bottomBar = bottomBar;
            _skipPromptGroup = skipPromptGroup;
            _skipFillRect = skipFillRect;
            _skipLabel = skipLabel;
            _hitStop = hitStop;
            _barHeightFraction = Mathf.Clamp(barHeightFraction, 0.05f, 0.18f);
            ResetImmediate();
        }

        public void Show(float durationSeconds = DefaultShowDurationSeconds, bool showSkipPrompt = true)
        {
            _skipPromptVisible = showSkipPrompt;
            _skipProgress = 0f;
            StartAnimation(1f, durationSeconds);
            ApplySkipVisual();
        }

        public void Hide(float durationSeconds = DefaultHideDurationSeconds)
        {
            _skipPromptVisible = false;
            _skipProgress = 0f;
            ApplySkipVisual();
            StartAnimation(0f, durationSeconds);
        }

        public void SetSkipProgress(float progress01, bool visible = true)
        {
            _skipPromptVisible = visible;
            _skipProgress = Mathf.Clamp01(progress01);
            ApplySkipVisual();
        }

        public void SetImmediate(float barAmount01, bool showSkipPrompt = false, float skipProgress01 = 0f)
        {
            _isAnimating = false;
            _animElapsed = 0f;
            _animDuration = 0f;
            _currentAmount = Mathf.Clamp01(barAmount01);
            _startAmount = _currentAmount;
            _targetAmount = _currentAmount;
            _skipPromptVisible = showSkipPrompt;
            _skipProgress = Mathf.Clamp01(skipProgress01);

            ApplyBarVisual(_currentAmount);
            ApplySkipVisual();
        }

        public void ResetImmediate()
        {
            SetImmediate(0f, showSkipPrompt: false, skipProgress01: 0f);
        }

        public void Tick(float rawUnscaledDt)
        {
            if (!_isAnimating)
            {
                return;
            }

            if (_animDuration <= 0f)
            {
                _currentAmount = _targetAmount;
                _isAnimating = false;
                ApplyBarVisual(_currentAmount);
                ApplySkipVisual();
                return;
            }

            float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(_animElapsed, rawUnscaledDt, _hitStop);
            if (Mathf.Approximately(nextElapsed, _animElapsed))
            {
                return;
            }

            _animElapsed = nextElapsed;
            float t = Mathf.Clamp01(_animElapsed / _animDuration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            _currentAmount = Mathf.Lerp(_startAmount, _targetAmount, eased);

            if (t >= 1f)
            {
                _currentAmount = _targetAmount;
                _isAnimating = false;
            }

            ApplyBarVisual(_currentAmount);
            ApplySkipVisual();
        }

        private void StartAnimation(float target, float durationSeconds)
        {
            _targetAmount = Mathf.Clamp01(target);
            _startAmount = _currentAmount;
            _animElapsed = 0f;
            _animDuration = Mathf.Max(0f, durationSeconds);

            if (_animDuration <= 0f || !Application.isPlaying)
            {
                if (_animDuration <= 0f)
                {
                    _currentAmount = _targetAmount;
                    _isAnimating = false;
                    ApplyBarVisual(_currentAmount);
                    return;
                }
            }

            _isAnimating = true;
            ApplyBarVisual(_currentAmount);
        }

        private void ApplyBarVisual(float amount01)
        {
            float clamped = Mathf.Clamp01(amount01);
            float h = _barHeightFraction * clamped;

            if (_topBar != null)
            {
                _topBar.anchorMin = new Vector2(0f, 1f - h);
                _topBar.anchorMax = new Vector2(1f, 1f);
                _topBar.offsetMin = Vector2.zero;
                _topBar.offsetMax = Vector2.zero;
            }

            if (_bottomBar != null)
            {
                _bottomBar.anchorMin = new Vector2(0f, 0f);
                _bottomBar.anchorMax = new Vector2(1f, h);
                _bottomBar.offsetMin = Vector2.zero;
                _bottomBar.offsetMax = Vector2.zero;
            }

            if (_barsGroup != null)
            {
                _barsGroup.alpha = clamped > 0.001f ? Mathf.Clamp01(clamped * 1.4f) : 0f;
                _barsGroup.blocksRaycasts = false;
                _barsGroup.interactable = false;
            }
        }

        private void ApplySkipVisual()
        {
            if (_skipFillRect != null)
            {
                _skipFillRect.anchorMin = Vector2.zero;
                _skipFillRect.anchorMax = new Vector2(_skipProgress, 1f);
                _skipFillRect.offsetMin = Vector2.zero;
                _skipFillRect.offsetMax = Vector2.zero;
            }

            if (_skipPromptGroup != null)
            {
                bool show = _skipPromptVisible && (_currentAmount > 0.05f || _targetAmount > 0.05f || _skipProgress > 0.001f);
                float baseAlpha = _skipProgress > 0.001f ? SkipHoldingAlpha : SkipIdleAlpha;
                float barGate = Mathf.Clamp01(Mathf.Max(_currentAmount, _skipProgress) * 1.5f);
                _skipPromptGroup.alpha = show ? baseAlpha * Mathf.Max(0.35f, barGate) : 0f;
                _skipPromptGroup.blocksRaycasts = false;
                _skipPromptGroup.interactable = false;
            }
        }
    }
}
