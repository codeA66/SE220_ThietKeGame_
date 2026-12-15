using DeadCells.Combat;
using DeadCells.HUD;
using UnityEngine;
using UnityEngine.UI;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Dedicated Boss Health Bar HUD with unscaled 0.15s fade visibility, lagging damage trail,
    /// clean 9-slice zero-fill hiding, and subtle damage hit flash.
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

        private static readonly Color HitFlashTint = new Color(1f, 0.88f, 0.72f, 1f);
        private static readonly Color LowHpPulseTint = new Color(1f, 0.72f, 0.68f, 1f);
        private static Font s_fallbackFont;

        [Header("UI References")]
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private RectTransform _fill;
        [SerializeField] private RectTransform _trailFill;
        [SerializeField] private RectTransform _sheenRect;
        [SerializeField] private Image _sheenImage;
        [SerializeField] private Text _nameText;
        [SerializeField] private Text _valueText;
        [SerializeField] private Font _titleFont;
        [SerializeField] private Font _valueFont;

        [Header("Motion & Trail")]
        [SerializeField, Min(0.01f)] private float _fadeDuration = DefaultFadeDuration;
        [SerializeField, Min(0f)] private float _trailHoldDuration = 0.15f;
        [SerializeField, Min(0.01f)] private float _trailShrinkSpeed = 1.5f;
        [SerializeField, Min(0f)] private float _hitFlashDuration = 0.08f;
        [SerializeField, Min(0.5f)] private float _sheenPeriodSeconds = 3.2f;
        [SerializeField, Range(0f, 1f)] private float _lowHpThreshold = 0.30f;
        [SerializeField, Range(0.1f, 2.5f)] private float _lowHpPulseHz = 1.2f;

        private Health _boundHealth;
        private Image _fillImage;
        private Image _trailImage;
        private Color _fillBaseColor = Color.white;
        private Color _defaultFillBaseColor = Color.white;
        private Color _defaultTrailBaseColor = Color.white;
        private bool _hasFillBaseColor;
        private bool _hasDefaultFillBaseColor;
        private bool _hasDefaultTrailBaseColor;
        private bool _hasPhaseThemeOverride;
        private Color _phaseFillOverride = Color.white;
        private Color? _phaseTrailOverride;
        private float _hitFlashRemaining;
        private float _sheenElapsed;
        private float _lowHpPulseElapsed;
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
        public Font ValueFont => _valueFont;
        public float FadeDuration => _fadeDuration;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_fallbackFont = null;

        private void Awake()
        {
            if (_canvasGroup == null)
            {
                TryGetComponent(out _canvasGroup);
            }

            CacheBarImages();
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
            _hasFillBaseColor = false;
            _hasDefaultFillBaseColor = false;
            _hasDefaultTrailBaseColor = false;
            _hasPhaseThemeOverride = false;
            _phaseTrailOverride = null;

            CacheBarImages();
            ApplyTypography();
            ApplyAlpha(CurrentAlpha);
        }

        public void Bind(Health bossHealth, string displayName)
        {
            Unbind();

            _boundHealth = bossHealth;
            DisplayName = displayName ?? string.Empty;
            _healthInitialized = false;
            _hitFlashRemaining = 0f;

            CacheBarImages();
            RestoreFillBaseColor();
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

            _hitFlashRemaining = 0f;
            RestoreFillBaseColor();
        }

        public void SetPhaseTheme(Color fillColor, Color? trailColor = null)
        {
            _hasPhaseThemeOverride = true;
            _phaseFillOverride = fillColor;
            _phaseTrailOverride = trailColor;
            CacheBarImages();
            _fillBaseColor = fillColor;
            _hasFillBaseColor = true;
            if (_fillImage != null)
            {
                _fillImage.color = fillColor;
            }

            if (_trailImage != null && trailColor.HasValue)
            {
                _trailImage.color = trailColor.Value;
            }
        }

        public void ResetPhaseTheme()
        {
            _hasPhaseThemeOverride = false;
            _phaseTrailOverride = null;
            CacheBarImages();
            if (_hasDefaultFillBaseColor)
            {
                _fillBaseColor = _defaultFillBaseColor;
                _hasFillBaseColor = true;
                if (_fillImage != null)
                {
                    _fillImage.color = _defaultFillBaseColor;
                }
            }

            if (_trailImage != null && _hasDefaultTrailBaseColor)
            {
                _trailImage.color = _defaultTrailBaseColor;
            }
        }

        public void SetRefillFraction(float fraction)
        {
            CacheBarImages();
            float clamped = float.IsNaN(fraction) || float.IsInfinity(fraction) ? 0f : Mathf.Clamp01(fraction);
            _healthInitialized = true;
            _hitFlashRemaining = 0f;
            _holdTimer = 0f;
            CurrentFillFraction = clamped;
            TrailFillFraction = clamped;
            ApplyFillAnchor(_fill, _fillImage, clamped);
            ApplyFillAnchor(_trailFill, _trailImage, clamped);

            if (_boundHealth != null && _valueText != null)
            {
                int displayCurrent = Mathf.Clamp(Mathf.RoundToInt(_boundHealth.Max * clamped), 0, _boundHealth.Max);
                _valueText.text = $"{displayCurrent} / {_boundHealth.Max}";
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
            TickHitFlash(dt);
            TickSheen(dt);
            TickLowHpPulse(dt);
        }

        private void OnHealthChanged(int current, int max)
        {
            RenderHealth(current, max);
        }

        private void RenderHealth(int current, int max)
        {
            CacheBarImages();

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
                TriggerHitFlash();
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

            ApplyFillAnchor(_fill, _fillImage, CurrentFillFraction);
            ApplyFillAnchor(_trailFill, _trailImage, TrailFillFraction);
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
                ApplyFillAnchor(_trailFill, _trailImage, TrailFillFraction);
            }
        }

        private void TriggerHitFlash()
        {
            if (_fillImage == null || _hitFlashDuration <= 0f)
            {
                return;
            }

            _hitFlashRemaining = _hitFlashDuration;
            _fillImage.color = Color.Lerp(_fillBaseColor, HitFlashTint, 0.55f);
        }

        private void TickHitFlash(float dt)
        {
            if (_hitFlashRemaining <= 0f || _fillImage == null)
            {
                return;
            }

            _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - dt);
            if (_hitFlashRemaining <= 0f || _hitFlashDuration <= 0f)
            {
                RestoreFillBaseColor();
            }
            else
            {
                float ratio = _hitFlashRemaining / _hitFlashDuration;
                _fillImage.color = Color.Lerp(_fillBaseColor, HitFlashTint, ratio * 0.55f);
            }
        }

        private void TickSheen(float dt)
        {
            if (_sheenRect == null)
            {
                return;
            }

            bool visible = IsVisible && CurrentAlpha > 0.01f && CurrentFillFraction > 0.01f;
            if (_sheenImage != null)
            {
                _sheenImage.enabled = visible;
            }

            if (!visible || dt <= 0f)
            {
                return;
            }

            float period = Mathf.Max(0.5f, _sheenPeriodSeconds);
            _sheenElapsed = (_sheenElapsed + dt) % period;
            const float SweepDuration = 1.05f;
            const float HalfWidth = 0.14f;

            if (_sheenElapsed <= SweepDuration)
            {
                float t = Mathf.Clamp01(_sheenElapsed / SweepDuration);
                float eased = t * t * (3f - 2f * t);
                float center = Mathf.Lerp(-HalfWidth - 0.05f, 1f + HalfWidth + 0.05f, eased);
                _sheenRect.anchorMin = new Vector2(center - HalfWidth, 0f);
                _sheenRect.anchorMax = new Vector2(center + HalfWidth, 1f);
            }
            else
            {
                _sheenRect.anchorMin = new Vector2(-HalfWidth * 3f, 0f);
                _sheenRect.anchorMax = new Vector2(-HalfWidth, 1f);
            }
        }

        private void TickLowHpPulse(float dt)
        {
            if (_fillImage == null || !_hasFillBaseColor || _hitFlashRemaining > 0f)
            {
                return;
            }

            bool lowHp = IsVisible && CurrentFillFraction > 0.0005f && CurrentFillFraction <= _lowHpThreshold;
            if (!lowHp)
            {
                _lowHpPulseElapsed = 0f;
                if (_fillImage.color != _fillBaseColor)
                {
                    _fillImage.color = _fillBaseColor;
                }

                return;
            }

            _lowHpPulseElapsed += dt;
            float hz = Mathf.Clamp(_lowHpPulseHz, 0.1f, 2.5f);
            float wave = 0.5f + 0.5f * Mathf.Sin(_lowHpPulseElapsed * (Mathf.PI * 2f * hz));
            _fillImage.color = Color.Lerp(_fillBaseColor, LowHpPulseTint, wave * 0.28f);
        }

        private void RestoreFillBaseColor()
        {
            if (_fillImage != null && _hasFillBaseColor)
            {
                _fillImage.color = _fillBaseColor;
            }
        }

        private void CacheBarImages()
        {
            if (_fill != null && _fillImage == null)
            {
                _fill.TryGetComponent(out _fillImage);
            }

            if (_fillImage != null && !_hasDefaultFillBaseColor)
            {
                _defaultFillBaseColor = _fillImage.color;
                _hasDefaultFillBaseColor = true;
            }

            if (_fillImage != null && !_hasFillBaseColor)
            {
                _fillBaseColor = _hasPhaseThemeOverride ? _phaseFillOverride : _defaultFillBaseColor;
                _hasFillBaseColor = true;
                if (_hasPhaseThemeOverride)
                {
                    _fillImage.color = _phaseFillOverride;
                }
            }

            if (_trailFill != null && _trailImage == null)
            {
                _trailFill.TryGetComponent(out _trailImage);
            }

            if (_trailImage != null && !_hasDefaultTrailBaseColor)
            {
                _defaultTrailBaseColor = _trailImage.color;
                _hasDefaultTrailBaseColor = true;
                if (_hasPhaseThemeOverride && _phaseTrailOverride.HasValue)
                {
                    _trailImage.color = _phaseTrailOverride.Value;
                }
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
                _valueText.font = _valueFont != null ? _valueFont : resolved;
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

        private static void ApplyFillAnchor(RectTransform target, Image image, float fraction)
        {
            if (target == null)
            {
                return;
            }

            float clamped = float.IsNaN(fraction) || float.IsInfinity(fraction) ? 0f : Mathf.Clamp01(fraction);
            Vector2 anchorMax = target.anchorMax;
            anchorMax.x = clamped;
            target.anchorMax = anchorMax;

            // Prevent 9-slice border caps from pinching into a visible stub at zero health.
            if (image != null)
            {
                image.enabled = clamped > 0.0005f;
            }
        }
    }
}
