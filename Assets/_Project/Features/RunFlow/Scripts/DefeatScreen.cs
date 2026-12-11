using System;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.RunFlow
{
    [DisallowMultipleComponent]
    public sealed class DefeatScreen : MonoBehaviour
    {
        public const string DefeatHeadingText = "Lượt chơi kết thúc";
        public const string DefeatDescriptionText = "Quay lại điểm xuất phát để bắt đầu lượt mới.";
        public const string VictoryHeadingText = "Hoàn thành màn!";
        public const string VictoryDescriptionText = "Bạn đã vượt qua khu giam giữ. Chọn Chơi lại để bắt đầu lượt mới.";

        public const float DefaultRevealFadeDuration = 0.18f;
        public const float DefaultRevealScaleStart = 0.95f;

        [SerializeField] private RunSession _run;
        [SerializeField] private GameObject _panel;
        [SerializeField] private Button _retry;
        [SerializeField] private Text _heading;
        [SerializeField] private Text _description;
        [Tooltip("Seconds after death before the screen appears; long enough for the scarf to float away on the beam.")]
        [SerializeField, Min(0f)] private float _revealDelay = 1.7f;
        [SerializeField] private string _victoryHeadingOverride;
        [SerializeField] private string _victoryDescriptionOverride;

        [Header("Reveal Presentation")]
        [SerializeField] private bool _hidePlayerHudWhenShown;
        [SerializeField] private CanvasGroup _panelCanvasGroup;
        [SerializeField] private RectTransform _animatedCardTransform;
        [SerializeField, Min(0f)] private float _revealFadeDuration = DefaultRevealFadeDuration;
        [SerializeField, Range(0.5f, 1f)] private float _revealScaleStart = DefaultRevealScaleStart;

        private bool _pendingReveal;
        private float _revealElapsedUnscaled;
        private bool _isAnimatingReveal;
        private float _revealAnimElapsed;

        public float RevealDelay => _revealDelay;
        public bool HidePlayerHudWhenShown => _hidePlayerHudWhenShown;
        public bool IsPanelShown => _panel != null && _panel.activeSelf;
        public event Action RetryRequested;
        public event Action PanelShown;

        private void OnEnable()
        {
            if (_run != null)
            {
                _run.Defeated += ShowAfterDeath;
                _run.Completed += ShowAfterVictory;
            }
            if (_retry != null)
                _retry.onClick.AddListener(RequestRetry);

            if (_run != null && _run.IsCompleted)
                ShowAfterVictory();
            else if (_run != null && _run.IsDefeated)
                ShowAfterDeath();
        }

        private void OnDisable()
        {
            if (_run != null)
            {
                _run.Defeated -= ShowAfterDeath;
                _run.Completed -= ShowAfterVictory;
            }
            if (_retry != null)
                _retry.onClick.RemoveListener(RequestRetry);
            _pendingReveal = false;
            _revealElapsedUnscaled = 0f;
            _isAnimatingReveal = false;
            _revealAnimElapsed = 0f;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_pendingReveal)
                TickUnscaled(dt);
            if (_isAnimatingReveal)
                TickRevealAnimation(dt);
        }

        public void TickUnscaled(float unscaledDeltaTime)
        {
            if (!_pendingReveal)
                return;

            _revealElapsedUnscaled += Mathf.Max(0f, unscaledDeltaTime);
            if (_revealElapsedUnscaled < _revealDelay)
                return;

            _pendingReveal = false;
            RevealPanel(DefeatHeadingText, DefeatDescriptionText);
        }

        public void TickRevealAnimation(float unscaledDeltaTime)
        {
            if (!_isAnimatingReveal)
                return;

            _revealAnimElapsed += Mathf.Max(0f, unscaledDeltaTime);
            float t = _revealFadeDuration > 0f ? Mathf.Clamp01(_revealAnimElapsed / _revealFadeDuration) : 1f;
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            ApplyRevealVisualState(eased);
            if (t >= 1f)
                _isAnimatingReveal = false;
        }

        public void ConfigureVictoryCopy(string headingOverride, string descriptionOverride)
        {
            _victoryHeadingOverride = headingOverride;
            _victoryDescriptionOverride = descriptionOverride;
        }

        public void SetRetryAvailable(bool available)
        {
            if (_retry == null)
                return;

            _retry.interactable = available;
            if (available && _panel != null && _panel.activeInHierarchy)
                _retry.Select();
        }

        private void ShowAfterDeath()
        {
            if (_pendingReveal || (_panel != null && _panel.activeSelf))
                return;

            _pendingReveal = true;
            _revealElapsedUnscaled = 0f;
            if (_revealDelay <= 0f)
                TickUnscaled(0f);
        }

        private void ShowAfterVictory()
        {
            _pendingReveal = false;
            _revealElapsedUnscaled = 0f;
            string heading = !string.IsNullOrWhiteSpace(_victoryHeadingOverride)
                ? _victoryHeadingOverride
                : VictoryHeadingText;
            string description = !string.IsNullOrWhiteSpace(_victoryDescriptionOverride)
                ? _victoryDescriptionOverride
                : VictoryDescriptionText;
            RevealPanel(heading, description);
        }

        private void RevealPanel(string headingText, string descriptionText)
        {
            if (_heading != null)
                _heading.text = headingText;
            if (_description != null)
                _description.text = descriptionText;
            if (_panel != null)
                _panel.SetActive(true);

            ResolveRevealAnimationTargets();
            if (Application.isPlaying && _revealFadeDuration > 0f)
            {
                _isAnimatingReveal = true;
                _revealAnimElapsed = 0f;
                ApplyRevealVisualState(0f);
            }
            else
            {
                _isAnimatingReveal = false;
                _revealAnimElapsed = _revealFadeDuration;
                ApplyRevealVisualState(1f);
            }

            if (_retry != null && _retry.interactable)
                _retry.Select();

            PanelShown?.Invoke();
        }

        private void ResolveRevealAnimationTargets()
        {
            if (_panel == null)
                return;

            if (_panelCanvasGroup == null)
            {
                if (!_panel.TryGetComponent(out _panelCanvasGroup) && Application.isPlaying)
                    _panelCanvasGroup = _panel.AddComponent<CanvasGroup>();
            }

            if (_animatedCardTransform == null)
                _animatedCardTransform = _panel.transform.Find("DialogCard") as RectTransform;
        }

        private void ApplyRevealVisualState(float easedProgress)
        {
            float clamped = Mathf.Clamp01(easedProgress);
            if (_panelCanvasGroup != null)
            {
                _panelCanvasGroup.alpha = clamped;
                _panelCanvasGroup.blocksRaycasts = true;
                _panelCanvasGroup.interactable = true;
            }

            if (_animatedCardTransform != null)
            {
                float scale = Mathf.Lerp(_revealScaleStart, 1f, clamped);
                _animatedCardTransform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void RequestRetry() => RetryRequested?.Invoke();
    }
}
