using DeadCells.Combat;
using DeadCells.HUD;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Dedicated Boss Health Bar HUD with unscaled 0.15s fade visibility and lagging damage trail.
    /// Uses a serialized display font with style-bible serif fallbacks only.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossHealthBarHud : MonoBehaviour
    {
        public const float DefaultFadeDuration = 0.15f;

        private static readonly string[] AllowedSerifFallbacks =
        {
            "Georgia",
            "Palatino Linotype",
            "Cambria"
        };

        private static Font s_fallbackFont;

        [Header("UI References")]
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private RectTransform _fill;
        [SerializeField] private RectTransform _trailFill;
        [SerializeField] private Text _nameText;
        [SerializeField] private Text _valueText;
        [SerializeField] private Font _titleFont;

        [Header("Motion & Trail")]
        [SerializeField, Min(0.01f)] private float _fadeDuration = DefaultFadeDuration;
        [SerializeField, Min(0f)] private float _trailHoldDuration = 0.15f;
        [SerializeField, Min(0.01f)] private float _trailShrinkSpeed = 1.5f;

        private Health _boundHealth;
        private float _targetAlpha;
        private float _holdTimer;
        private bool _healthInitialized;

        public bool IsVisible { get; private set; }
        public float CurrentAlpha { get; private set; }
        public float CurrentFillFraction { get; private set; } = 1f;
        public float TrailFillFraction { get; private set; } = 1f;
        public string DisplayName { get; private set; } = string.Empty;
        public Health BoundHealth => _boundHealth;
        public Font TitleFont => _titleFont;
        public float FadeDuration => _fadeDuration;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_fallbackFont = null;

        private void Awake()
        {
            if (_canvasGroup == null)
            {
                TryGetComponent(out _canvasGroup);
            }

            ApplyTypography();
            SetVisible(false, immediate: true);
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            Unbind();
        }

        public void Configure(
            CanvasGroup canvasGroup,
            RectTransform fill,
            RectTransform trailFill,
            Text nameText,
            Text valueText = null,
            Font titleFont = null,
            float fadeDuration = DefaultFadeDuration)
        {
            _canvasGroup = canvasGroup;
            _fill = fill;
            _trailFill = trailFill;
            _nameText = nameText;
            _valueText = valueText;
            _titleFont = titleFont;
            _fadeDuration = Mathf.Max(0.01f, fadeDuration);

            ApplyTypography();
            ApplyAlpha(CurrentAlpha);
        }

        public void Bind(Health bossHealth, string displayName)
        {
            Unbind();

            _boundHealth = bossHealth;
            DisplayName = displayName ?? string.Empty;
            _healthInitialized = false;

            ApplyTypography();
            if (_nameText != null)
            {
                _nameText.text = DisplayName;
            }

            if (_boundHealth != null)
            {
                _boundHealth.Changed += OnHealthChanged;
                RenderHealth(_boundHealth.Current, _boundHealth.Max);
            }
            else
            {
                RenderHealth(0, 1);
            }
        }

        public void Unbind()
        {
            if (_boundHealth != null)
            {
                _boundHealth.Changed -= OnHealthChanged;
                _boundHealth = null;
            }
        }

        public void SetVisible(bool visible, bool immediate = false)
        {
            IsVisible = visible;
            _targetAlpha = visible ? 1f : 0f;
            if (immediate || _fadeDuration <= 0f)
            {
                ApplyAlpha(_targetAlpha);
            }
        }

        public void Tick(float unscaledDeltaTime)
        {
            float dt = Mathf.Max(0f, unscaledDeltaTime);
            if (!Mathf.Approximately(CurrentAlpha, _targetAlpha))
            {
                float step = _fadeDuration > 0f ? dt / _fadeDuration : 1f;
                ApplyAlpha(Mathf.MoveTowards(CurrentAlpha, _targetAlpha, step));
            }

            TickTrail(dt);
        }

        private void OnHealthChanged(int current, int max)
        {
            RenderHealth(current, max);
        }

        private void RenderHealth(int current, int max)
        {
            float fraction = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            if (!_healthInitialized)
            {
                _healthInitialized = true;
                CurrentFillFraction = fraction;
                TrailFillFraction = fraction;
                _holdTimer = 0f;
            }
            else if (fraction < CurrentFillFraction)
            {
                CurrentFillFraction = fraction;
                _holdTimer = _trailHoldDuration;
            }
            else
            {
                CurrentFillFraction = fraction;
                if (CurrentFillFraction >= TrailFillFraction)
                {
                    TrailFillFraction = CurrentFillFraction;
                    _holdTimer = 0f;
                }
            }

            ApplyFillAnchor(_fill, CurrentFillFraction);
            ApplyFillAnchor(_trailFill, TrailFillFraction);
            if (_valueText != null)
            {
                _valueText.text = $"{current} / {max}";
            }
        }

        private void TickTrail(float dt)
        {
            if (!_healthInitialized || TrailFillFraction <= CurrentFillFraction)
            {
                return;
            }

            if (_holdTimer > 0f)
            {
                float consumed = Mathf.Min(_holdTimer, dt);
                _holdTimer -= consumed;
                dt -= consumed;
            }

            if (dt > 0f)
            {
                TrailFillFraction = Mathf.MoveTowards(TrailFillFraction, CurrentFillFraction, _trailShrinkSpeed * dt);
                ApplyFillAnchor(_trailFill, TrailFillFraction);
            }
        }

        private void ApplyAlpha(float alpha)
        {
            CurrentAlpha = Mathf.Clamp01(alpha);
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = CurrentAlpha;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.interactable = false;
            }
        }

        private void ApplyTypography()
        {
            Font resolved = ResolveFont();
            if (resolved == null)
            {
                return;
            }

            if (_nameText != null)
            {
                _nameText.font = resolved;
            }

            if (_valueText != null)
            {
                _valueText.font = resolved;
            }
        }

        private Font ResolveFont()
        {
            if (_titleFont != null)
            {
                return _titleFont;
            }

            Font catalogFont = HudFontCatalog.LoadDisplayFont();
            if (catalogFont != null)
            {
                return catalogFont;
            }

            if (s_fallbackFont == null)
            {
#if !UNITY_WEBGL
                s_fallbackFont = Font.CreateDynamicFontFromOSFont(AllowedSerifFallbacks, 18);
#endif
                if (s_fallbackFont == null)
                {
                    s_fallbackFont = new Font("Georgia");
                }
            }

            return s_fallbackFont;
        }

        private static void ApplyFillAnchor(RectTransform target, float fraction)
        {
            if (target == null)
            {
                return;
            }

            Vector2 anchorMax = target.anchorMax;
            anchorMax.x = Mathf.Clamp01(fraction);
            target.anchorMax = anchorMax;
        }
    }
}
