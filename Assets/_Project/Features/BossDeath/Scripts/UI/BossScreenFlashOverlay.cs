using System;
using DeadCells.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Full-screen combat flash overlay enforcing the photosensitivity rate limit
    /// (>= 0.34s minimum interval between pulses, i.e., <= 2.94 Hz).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossScreenFlashOverlay : MonoBehaviour
    {
        public const float MinPhotosafeIntervalSeconds = 0.34f;
        public const float DefaultMaxAlpha = 0.85f;

        /// <summary>
        /// Accessibility flash-intensity multiplier in [0, 1] (default 1.0 = full intensity, 0.0 = suppressed).
        /// Applied to both full-screen flash pulses and DeathDefeatLightningFx strike luminance.
        /// </summary>
        public static float ReducedFlashScale { get; set; } = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAccessibilitySettings()
        {
            ReducedFlashScale = 1f;
        }

        [SerializeField] private Image _flashImage;
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField, Min(MinPhotosafeIntervalSeconds)] private float _minIntervalSeconds = MinPhotosafeIntervalSeconds;
        [SerializeField, Range(0f, 1f)] private float _maxAllowedAlpha = DefaultMaxAlpha;

        private Func<float> _clock = DefaultClock;
        private float _lastFlashTime = float.NegativeInfinity;
        private float _activeDuration;
        private float _remainingDuration;
        private float _peakAlpha;

        public float CurrentAlpha { get; private set; }
        public Color CurrentColor { get; private set; } = Color.white;
        public float MinIntervalSeconds => Mathf.Max(MinPhotosafeIntervalSeconds, _minIntervalSeconds);
        public bool IsFlashing => _remainingDuration > 0f && CurrentAlpha > 0f;

        private void Awake()
        {
            if (_flashImage == null)
            {
                TryGetComponent(out _flashImage);
            }

            if (_canvasGroup == null)
            {
                TryGetComponent(out _canvasGroup);
            }

            ClearImmediate();
        }

        private void Update()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

            Tick(Time.unscaledDeltaTime);
        }

        private void OnDisable()
        {
            ClearImmediate();
        }

        public void Configure(
            Image flashImage,
            CanvasGroup canvasGroup = null,
            float minIntervalSeconds = MinPhotosafeIntervalSeconds,
            float maxAllowedAlpha = DefaultMaxAlpha)
        {
            _flashImage = flashImage;
            _canvasGroup = canvasGroup;
            _minIntervalSeconds = Mathf.Max(MinPhotosafeIntervalSeconds, minIntervalSeconds);
            _maxAllowedAlpha = Mathf.Clamp01(maxAllowedAlpha);
            ClearImmediate();
        }

        public void SetClock(Func<float> clock)
        {
            _clock = clock ?? DefaultClock;
        }

        public bool TryPulse(Color color, float duration, float maxAlpha = DefaultMaxAlpha)
        {
            float now = _clock != null ? _clock() : DefaultClock();
            float requiredInterval = MinIntervalSeconds;
            if (now - _lastFlashTime < requiredInterval)
            {
                return false;
            }

            _lastFlashTime = now;
            _activeDuration = Mathf.Max(0.01f, duration);
            _remainingDuration = _activeDuration;
            float flashScale = Mathf.Clamp01(ReducedFlashScale);
            _peakAlpha = Mathf.Clamp(maxAlpha, 0f, _maxAllowedAlpha) * flashScale;
            CurrentColor = new Color(color.r, color.g, color.b, 1f);
            ApplyVisual(_peakAlpha);
            return true;
        }

        public void Tick(float unscaledDt)
        {
            if (_remainingDuration <= 0f)
            {
                if (CurrentAlpha > 0f)
                {
                    ApplyVisual(0f);
                }

                return;
            }

            float dt = Mathf.Max(0f, unscaledDt);
            _remainingDuration = Mathf.Max(0f, _remainingDuration - dt);
            float t = _activeDuration > 0f ? Mathf.Clamp01(_remainingDuration / _activeDuration) : 0f;
            ApplyVisual(_peakAlpha * t);
        }

        public void ClearImmediate()
        {
            _remainingDuration = 0f;
            _activeDuration = 0f;
            _peakAlpha = 0f;
            ApplyVisual(0f);
        }

        private void ApplyVisual(float alpha)
        {
            CurrentAlpha = Mathf.Clamp01(alpha);
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = CurrentAlpha;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.interactable = false;
            }

            if (_flashImage != null)
            {
                Color c = CurrentColor;
                c.a = _canvasGroup != null ? 1f : CurrentAlpha;
                _flashImage.color = c;
                _flashImage.raycastTarget = false;
            }
        }

        private static float DefaultClock() => Time.unscaledTime;
    }
}
