using System;
using DeadCells.Combat;
using DeadCells.Core;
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
        private static readonly Color StormPipEmptyFrameColor = new Color32(94, 74, 54, 255);      // #5E4A36 hollow dark bronze
        private static readonly Color StormPipChargedFrameColor = new Color32(246, 212, 130, 255); // warm gold rim
        private static readonly Color StormPipChargedFillColor = new Color32(217, 167, 74, 255);   // #D9A74A molten gold
        private static readonly Color StormPipFullPulseCrimson = new Color32(209, 47, 63, 255);    // #D12F3F crimson-gold pulse
        private static readonly Color StormPipDrainFlashCrimson = new Color32(242, 71, 71, 255);   // #F24747 shard drain flash
        private static readonly Color StormPipGlowGold = new Color32(255, 224, 138, 200);
        private const int MaxSupportedStormPips = 8;
        private const float StormPipPopStartScale = 1.38f;
        private const float StormPipPopDurationSeconds = 0.24f;
        private const float StormPipDrainFlashDurationSeconds = 0.28f;
        private const float StormPipDrainShakePx = 4f;
        private const float StormPipFullPulseHz = 1.8f; // <= 2.0 Hz WCAG photosafe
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

        [Header("Phase Notches & Storm Charge Arc")]
        [SerializeField] private GameObject[] _phase1Notches = Array.Empty<GameObject>();
        [SerializeField] private GameObject _phase2OverdriveNotch;
        [SerializeField] private GameObject _stormChargeRoot;
        [SerializeField] private Image[] _stormPipFrames = Array.Empty<Image>();
        [SerializeField] private Image[] _stormPipFills = Array.Empty<Image>();
        [SerializeField] private Image[] _stormPipGlows = Array.Empty<Image>();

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
        private DeathPhase2Context _boundStormContext;
        private Action<int, int> _cachedStormChargeHandler;
        private readonly float[] _pipPopRemaining = new float[MaxSupportedStormPips];
        private readonly float[] _pipDrainRemaining = new float[MaxSupportedStormPips];
        private readonly Vector2[] _pipFrameBasePos = new Vector2[MaxSupportedStormPips];
        private readonly bool[] _pipFrameBasePosCached = new bool[MaxSupportedStormPips];
        private float _stormFullPulseElapsed;

        public bool IsVisible { get; private set; }
        public float CurrentAlpha { get; private set; }
        public float CurrentFillFraction { get; private set; } = 1f;
        public float TrailFillFraction { get; private set; } = 1f;
        public string DisplayName { get; private set; } = string.Empty;
        public Health BoundHealth => _boundHealth;
        public Font TitleFont => _titleFont;
        public Font ValueFont => _valueFont;
        public float FadeDuration => _fadeDuration;
        public int CurrentStormCharge { get; private set; }
        public int MaxStormCharge { get; private set; } = 5;
        public bool IsStormChargeVisible { get; private set; }
        public bool IsPhase2OverdriveNotchVisible => _phase2OverdriveNotch != null && _phase2OverdriveNotch.activeSelf;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_fallbackFont = null;

        private void Awake()
        {
            if (_canvasGroup == null)
            {
                TryGetComponent(out _canvasGroup);
            }

            _cachedStormChargeHandler ??= OnBoundStormChargeChanged;
            CacheBarImages();
            ResolvePhaseNotchesIfMissing();
            ApplyTypography();
            SetPhaseNotchMode(isPhase2: _hasPhaseThemeOverride);
            SetStormChargeVisible(false);
            SetVisible(false, immediate: true);
        }

        private void Update()
        {
            if (MenuPauseState.IsPaused)
            {
                return;
            }

            Tick(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            UnbindStormCharge();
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
            UnbindHealthOnly();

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

        public void ConfigureStormCharge(
            GameObject[] phase1Notches,
            GameObject phase2OverdriveNotch,
            GameObject stormChargeRoot,
            Image[] stormPipFrames,
            Image[] stormPipFills,
            Image[] stormPipGlows)
        {
            _phase1Notches = phase1Notches ?? Array.Empty<GameObject>();
            _phase2OverdriveNotch = phase2OverdriveNotch;
            _stormChargeRoot = stormChargeRoot;
            _stormPipFrames = stormPipFrames ?? Array.Empty<Image>();
            _stormPipFills = stormPipFills ?? Array.Empty<Image>();
            _stormPipGlows = stormPipGlows ?? Array.Empty<Image>();
            Array.Clear(_pipFrameBasePosCached, 0, _pipFrameBasePosCached.Length);
            SetPhaseNotchMode(isPhase2: _hasPhaseThemeOverride);
            ApplyStormChargeVisuals(0f);
        }

        public void SetStormChargeVisible(bool visible)
        {
            IsStormChargeVisible = visible;
            if (_stormChargeRoot != null)
            {
                _stormChargeRoot.SetActive(visible);
            }

            if (visible)
            {
                ApplyStormChargeVisuals(0f);
            }
        }

        public void SetStormCharge(int current, int max, bool immediate = false)
        {
            int resolvedMax = Mathf.Max(1, max);
            int clampedCurrent = Mathf.Clamp(current, 0, resolvedMax);
            int previous = CurrentStormCharge;

            MaxStormCharge = resolvedMax;
            CurrentStormCharge = clampedCurrent;

            if (immediate)
            {
                Array.Clear(_pipPopRemaining, 0, _pipPopRemaining.Length);
                Array.Clear(_pipDrainRemaining, 0, _pipDrainRemaining.Length);
                _stormFullPulseElapsed = 0f;
            }
            else if (clampedCurrent > previous)
            {
                int start = Mathf.Clamp(previous, 0, MaxSupportedStormPips);
                int end = Mathf.Clamp(clampedCurrent, 0, MaxSupportedStormPips);
                for (int i = start; i < end; i++)
                {
                    _pipPopRemaining[i] = StormPipPopDurationSeconds;
                    _pipDrainRemaining[i] = 0f;
                }
            }
            else if (clampedCurrent < previous)
            {
                int start = Mathf.Clamp(clampedCurrent, 0, MaxSupportedStormPips);
                int end = Mathf.Clamp(previous, 0, MaxSupportedStormPips);
                for (int i = start; i < end; i++)
                {
                    _pipDrainRemaining[i] = StormPipDrainFlashDurationSeconds;
                    _pipPopRemaining[i] = 0f;
                }
            }

            ApplyStormChargeVisuals(0f);
        }

        public void BindStormCharge(DeathPhase2Context context)
        {
            UnbindStormCharge();
            if (context == null)
            {
                SetStormChargeVisible(false);
                return;
            }

            _boundStormContext = context;
            _cachedStormChargeHandler ??= OnBoundStormChargeChanged;
            _boundStormContext.OnStormChargeChanged += _cachedStormChargeHandler;

            int max = _boundStormContext.Data != null ? _boundStormContext.Data.StormChargeRequiredForUlt : 5;
            SetStormCharge(_boundStormContext.StormCharge, max, immediate: true);
            SetStormChargeVisible(true);
        }

        public void UnbindStormCharge()
        {
            if (_boundStormContext != null && _cachedStormChargeHandler != null)
            {
                _boundStormContext.OnStormChargeChanged -= _cachedStormChargeHandler;
            }

            _boundStormContext = null;
        }

        public void Unbind()
        {
            UnbindHealthOnly();
            UnbindStormCharge();
        }

        private void UnbindHealthOnly()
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
            ResolvePhaseNotchesIfMissing();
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

            SetPhaseNotchMode(isPhase2: true);
        }

        public void ResetPhaseTheme()
        {
            _hasPhaseThemeOverride = false;
            _phaseTrailOverride = null;
            CacheBarImages();
            ResolvePhaseNotchesIfMissing();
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

            SetPhaseNotchMode(isPhase2: false);
            UnbindStormCharge();
            SetStormCharge(0, MaxStormCharge, immediate: true);
            SetStormChargeVisible(false);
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
            TickStormCharge(dt);
        }

        private void OnBoundStormChargeChanged(int current, int max)
        {
            SetStormCharge(current, max, immediate: false);
        }

        private void TickStormCharge(float dt)
        {
            if (!IsStormChargeVisible)
            {
                return;
            }

            ApplyStormChargeVisuals(dt);
        }

        private void ApplyStormChargeVisuals(float dt)
        {
            bool isFull = MaxStormCharge > 0 && CurrentStormCharge >= MaxStormCharge;
            if (isFull)
            {
                _stormFullPulseElapsed += dt;
            }
            else
            {
                _stormFullPulseElapsed = 0f;
            }

            float fullPulseWave = isFull
                ? 0.5f + 0.5f * Mathf.Sin(_stormFullPulseElapsed * (Mathf.PI * 2f * StormPipFullPulseHz))
                : 0f;

            int frameLen = _stormPipFrames != null ? _stormPipFrames.Length : 0;
            int fillLen = _stormPipFills != null ? _stormPipFills.Length : 0;
            int glowLen = _stormPipGlows != null ? _stormPipGlows.Length : 0;
            int pipCount = Mathf.Min(MaxSupportedStormPips, Mathf.Max(frameLen, Mathf.Max(fillLen, glowLen)));

            for (int i = 0; i < pipCount; i++)
            {
                if (dt > 0f)
                {
                    if (_pipPopRemaining[i] > 0f)
                    {
                        _pipPopRemaining[i] = Mathf.Max(0f, _pipPopRemaining[i] - dt);
                    }

                    if (_pipDrainRemaining[i] > 0f)
                    {
                        _pipDrainRemaining[i] = Mathf.Max(0f, _pipDrainRemaining[i] - dt);
                    }
                }

                bool inRange = i < MaxStormCharge;
                bool charged = inRange && i < CurrentStormCharge;
                float popT = _pipPopRemaining[i] > 0f ? (_pipPopRemaining[i] / StormPipPopDurationSeconds) : 0f;
                float drainT = _pipDrainRemaining[i] > 0f ? (_pipDrainRemaining[i] / StormPipDrainFlashDurationSeconds) : 0f;

                Image frameImg = i < frameLen ? _stormPipFrames[i] : null;
                Image fillImg = i < fillLen ? _stormPipFills[i] : null;
                Image glowImg = i < glowLen ? _stormPipGlows[i] : null;

                if (frameImg != null)
                {
                    frameImg.enabled = inRange;
                    RectTransform rt = frameImg.rectTransform;
                    if (rt != null)
                    {
                        if (!_pipFrameBasePosCached[i])
                        {
                            _pipFrameBasePos[i] = rt.anchoredPosition;
                            _pipFrameBasePosCached[i] = true;
                        }

                        float scale = inRange ? Mathf.Lerp(1f, StormPipPopStartScale, popT * popT) : 1f;
                        rt.localScale = new Vector3(scale, scale, 1f);
                        float shakeX = (inRange && drainT > 0f)
                            ? Mathf.Sin(drainT * Mathf.PI * 6f) * StormPipDrainShakePx * drainT
                            : 0f;
                        rt.anchoredPosition = _pipFrameBasePos[i] + new Vector2(shakeX, 0f);
                    }

                    if (inRange)
                    {
                        if (charged)
                        {
                            frameImg.color = isFull
                                ? Color.Lerp(StormPipChargedFrameColor, StormPipFullPulseCrimson, fullPulseWave * 0.55f)
                                : StormPipChargedFrameColor;
                        }
                        else if (drainT > 0f)
                        {
                            frameImg.color = Color.Lerp(StormPipEmptyFrameColor, StormPipDrainFlashCrimson, drainT);
                        }
                        else
                        {
                            frameImg.color = StormPipEmptyFrameColor;
                        }
                    }
                }

                if (fillImg != null)
                {
                    if (!inRange)
                    {
                        fillImg.enabled = false;
                    }
                    else if (charged)
                    {
                        fillImg.enabled = true;
                        fillImg.color = isFull
                            ? Color.Lerp(StormPipChargedFillColor, StormPipFullPulseCrimson, fullPulseWave * 0.72f)
                            : StormPipChargedFillColor;
                    }
                    else if (drainT > 0f)
                    {
                        fillImg.enabled = true;
                        fillImg.color = new Color(
                            StormPipDrainFlashCrimson.r,
                            StormPipDrainFlashCrimson.g,
                            StormPipDrainFlashCrimson.b,
                            drainT);
                    }
                    else
                    {
                        fillImg.enabled = false;
                    }
                }

                if (glowImg != null)
                {
                    if (!inRange)
                    {
                        glowImg.enabled = false;
                    }
                    else if (charged)
                    {
                        glowImg.enabled = true;
                        if (isFull)
                        {
                            Color pulseGlow = Color.Lerp(StormPipGlowGold, StormPipFullPulseCrimson, fullPulseWave * 0.80f);
                            pulseGlow.a = Mathf.Lerp(0.55f, 0.98f, fullPulseWave);
                            glowImg.color = pulseGlow;
                        }
                        else
                        {
                            glowImg.color = new Color(
                                StormPipGlowGold.r,
                                StormPipGlowGold.g,
                                StormPipGlowGold.b,
                                Mathf.Lerp(0.42f, 0.95f, popT));
                        }
                    }
                    else if (drainT > 0f)
                    {
                        glowImg.enabled = true;
                        glowImg.color = new Color(
                            StormPipDrainFlashCrimson.r,
                            StormPipDrainFlashCrimson.g,
                            StormPipDrainFlashCrimson.b,
                            drainT * 0.75f);
                    }
                    else
                    {
                        glowImg.enabled = false;
                    }
                }
            }
        }

        private void ResolvePhaseNotchesIfMissing()
        {
            Transform track = _fill != null ? _fill.parent : null;
            if (track == null)
            {
                return;
            }

            if (_phase1Notches == null || _phase1Notches.Length == 0)
            {
                Transform n30 = track.Find("Notch_30");
                Transform n60 = track.Find("Notch_60");
                Transform n80 = track.Find("Notch_80");
                int found = (n30 != null ? 1 : 0) + (n60 != null ? 1 : 0) + (n80 != null ? 1 : 0);
                if (found > 0)
                {
                    _phase1Notches = new GameObject[found];
                    int idx = 0;
                    if (n30 != null) _phase1Notches[idx++] = n30.gameObject;
                    if (n60 != null) _phase1Notches[idx++] = n60.gameObject;
                    if (n80 != null) _phase1Notches[idx++] = n80.gameObject;
                }
            }

            if (_phase2OverdriveNotch == null)
            {
                Transform n45 = track.Find("Notch_45");
                if (n45 != null)
                {
                    _phase2OverdriveNotch = n45.gameObject;
                }
            }
        }

        private void SetPhaseNotchMode(bool isPhase2)
        {
            if (_phase1Notches != null)
            {
                for (int i = 0; i < _phase1Notches.Length; i++)
                {
                    if (_phase1Notches[i] != null)
                    {
                        _phase1Notches[i].SetActive(!isPhase2);
                    }
                }
            }

            if (_phase2OverdriveNotch != null)
            {
                _phase2OverdriveNotch.SetActive(isPhase2);
            }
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
