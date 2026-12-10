using DeadCells.Core.Audio;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Tactile 90ms unscaled ease-out hover/focus/press scale punch and subtle UI click SFX
    /// for DeathArena's DefeatScreen RetryButton (zero edits to DefeatScreen defaults or Audio clip count).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossDeathModalJuice : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        IPointerDownHandler,
        IPointerUpHandler,
        ISelectHandler,
        IDeselectHandler,
        ISubmitHandler
    {
        public const float DefaultPunchDurationSeconds = 0.09f;
        public const float DefaultFocusScale = 1.04f;
        public const float DefaultPressScale = 0.97f;

        [SerializeField, Min(0.01f)] private float _punchDurationSeconds = DefaultPunchDurationSeconds;
        [SerializeField, Min(1f)] private float _focusScale = DefaultFocusScale;
        [SerializeField, Range(0.85f, 1f)] private float _pressScale = DefaultPressScale;
        [SerializeField] private bool _playUiSfx = true;

        private RectTransform _rectTransform;
        private Vector3 _baseScale = Vector3.one;
        private bool _hasBaseScale;
        private float _startScaleFactor = 1f;
        private float _currentScaleFactor = 1f;
        private float _targetScaleFactor = 1f;
        private float _elapsed = 1f;
        private bool _isHovered;
        private bool _isSelected;
        private bool _isPressed;

        public float CurrentScaleFactor => _currentScaleFactor;
        public float TargetScaleFactor => _targetScaleFactor;

        private void Awake()
        {
            CacheTransform();
        }

        private void OnEnable()
        {
            CacheTransform();
            _isHovered = false;
            _isSelected = false;
            _isPressed = false;
            SetScaleImmediate(1f);
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isSelected = false;
            _isPressed = false;
            SetScaleImmediate(1f);
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        public void Tick(float unscaledDt)
        {
            if (unscaledDt <= 0f || Mathf.Approximately(_currentScaleFactor, _targetScaleFactor))
            {
                return;
            }

            float duration = Mathf.Max(0.01f, _punchDurationSeconds);
            _elapsed = Mathf.Min(duration, _elapsed + unscaledDt);
            float t = Mathf.Clamp01(_elapsed / duration);
            // Smooth cubic ease-out
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            _currentScaleFactor = Mathf.Lerp(_startScaleFactor, _targetScaleFactor, eased);
            ApplyScale(_currentScaleFactor);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            PlayFocusTick();
            RefreshTargetScale();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
            RefreshTargetScale();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _isPressed = true;
            PlayConfirmClick();
            RefreshTargetScale();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _isPressed = false;
            RefreshTargetScale();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _isSelected = true;
            PlayFocusTick();
            RefreshTargetScale();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            _isPressed = false;
            RefreshTargetScale();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            PlayConfirmClick();
            BeginTweenTo(_pressScale);
        }

        private void RefreshTargetScale()
        {
            float target = _isPressed
                ? _pressScale
                : ((_isHovered || _isSelected) ? _focusScale : 1f);
            BeginTweenTo(target);
        }

        private void BeginTweenTo(float target)
        {
            CacheTransform();
            if (Mathf.Approximately(_targetScaleFactor, target))
            {
                return;
            }

            _startScaleFactor = _currentScaleFactor;
            _targetScaleFactor = target;
            _elapsed = 0f;
        }

        private void SetScaleImmediate(float factor)
        {
            _startScaleFactor = factor;
            _currentScaleFactor = factor;
            _targetScaleFactor = factor;
            _elapsed = _punchDurationSeconds;
            ApplyScale(factor);
        }

        private void ApplyScale(float factor)
        {
            if (_rectTransform != null)
            {
                _rectTransform.localScale = _baseScale * factor;
            }
            else
            {
                transform.localScale = _baseScale * factor;
            }
        }

        private void CacheTransform()
        {
            if (_rectTransform == null)
            {
                _rectTransform = transform as RectTransform;
            }

            if (!_hasBaseScale)
            {
                Vector3 current = _rectTransform != null ? _rectTransform.localScale : transform.localScale;
                _baseScale = (current.sqrMagnitude > 1e-4f) ? current : Vector3.one;
                _hasBaseScale = true;
            }
        }

        private void PlayFocusTick()
        {
            if (_playUiSfx && Application.isPlaying)
            {
                CombatAudioHub.Play(SfxId.GrenadeBounce, 0.16f);
            }
        }

        private void PlayConfirmClick()
        {
            if (_playUiSfx && Application.isPlaying)
            {
                CombatAudioHub.Play(SfxId.ShieldClang, 0.22f);
            }
        }
    }
}
