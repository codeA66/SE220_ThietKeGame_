using System;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Zero-allocation runtime controller for the 6 adeleArena FxGhost parallax layers
    /// (disp/DeathArena.hx:207-433), strictly rendered behind parallax_ruins*.
    /// Supports Continuous looping layers (fx_glow, fx_ghost1, fx_phantom, fx_spectre3)
    /// and OneShotCooldown burst layers (fx_fog1/2 every 4-6s, fx_spectre1/2 every 1-1.5s),
    /// cleanly toggling SpriteRenderer.enabled off between bursts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathArenaFxGhostController : MonoBehaviour
    {
        public enum PlaybackMode
        {
            Continuous = 0,
            OneShotCooldown = 1
        }

        private const float MinAnimatorSpeed = 0.05f;
        private const float DefaultFallbackClipDuration = 1.2f;

        [Header("Playback Mode & Visuals")]
        [SerializeField] private PlaybackMode _mode = PlaybackMode.Continuous;
        [SerializeField] private SpriteRenderer _primaryRenderer;
        [SerializeField] private Animator _primaryAnimator;
        [SerializeField] private string _primaryStateName = string.Empty;
        [SerializeField] private SpriteRenderer _secondaryRenderer;
        [SerializeField] private Animator _secondaryAnimator;
        [SerializeField] private string _secondaryStateName = string.Empty;
        [SerializeField, Range(0f, 1f)] private float _alpha = 0.35f;
        [SerializeField, Min(MinAnimatorSpeed)] private float _animatorSpeed = 0.3f;

        [Header("One-Shot Cooldown Settings")]
        [SerializeField, Min(0.1f)] private float _minCooldownSeconds = 4.0f;
        [SerializeField, Min(0.1f)] private float _maxCooldownSeconds = 6.0f;
        [SerializeField, Min(0f)] private float _secondaryDelayMinSeconds = 0.0f;
        [SerializeField, Min(0f)] private float _secondaryDelayMaxSeconds = 1.5f;
        [SerializeField, Min(0.1f)] private float _fallbackClipDurationSeconds = DefaultFallbackClipDuration;
        [SerializeField] private bool _startHiddenInOneShot = true;

        private bool _initialized;
        private float _cooldownRemaining;
        private bool _primaryPlaying;
        private float _primaryElapsed;
        private float _primaryDuration;
        private bool _secondaryPending;
        private float _secondaryDelayRemaining;
        private bool _secondaryPlaying;
        private float _secondaryElapsed;
        private float _secondaryDuration;

        public Func<float, float, float> RandomRange { get; set; }

        public PlaybackMode Mode => _mode;
        public float Alpha => _alpha;
        public float AnimatorSpeed => _animatorSpeed;
        public bool IsPrimaryVisible => _primaryRenderer != null && _primaryRenderer.enabled;
        public bool IsSecondaryVisible => _secondaryRenderer != null && _secondaryRenderer.enabled;

        private void Awake()
        {
            InitializeController();
        }

        private void OnEnable()
        {
            if (!_initialized)
            {
                InitializeController();
            }
            else if (_mode == PlaybackMode.OneShotCooldown && _startHiddenInOneShot && !_primaryPlaying && !_secondaryPlaying)
            {
                SetRendererEnabled(_primaryRenderer, false);
                SetRendererEnabled(_secondaryRenderer, false);
            }
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Configure(
            PlaybackMode mode,
            SpriteRenderer primaryRenderer,
            Animator primaryAnimator = null,
            string primaryStateName = "",
            SpriteRenderer secondaryRenderer = null,
            Animator secondaryAnimator = null,
            string secondaryStateName = "",
            float alpha = 0.35f,
            float animatorSpeed = 0.3f,
            float minCooldownSeconds = 4.0f,
            float maxCooldownSeconds = 6.0f,
            float secondaryDelayMinSeconds = 0.0f,
            float secondaryDelayMaxSeconds = 1.5f,
            float fallbackClipDurationSeconds = DefaultFallbackClipDuration,
            bool startHiddenInOneShot = true)
        {
            _mode = mode;
            _primaryRenderer = primaryRenderer;
            _primaryAnimator = primaryAnimator;
            _primaryStateName = primaryStateName ?? string.Empty;
            _secondaryRenderer = secondaryRenderer;
            _secondaryAnimator = secondaryAnimator;
            _secondaryStateName = secondaryStateName ?? string.Empty;
            _alpha = Mathf.Clamp01(alpha);
            _animatorSpeed = Mathf.Max(MinAnimatorSpeed, animatorSpeed);
            _minCooldownSeconds = Mathf.Max(0.1f, minCooldownSeconds);
            _maxCooldownSeconds = Mathf.Max(_minCooldownSeconds, maxCooldownSeconds);
            _secondaryDelayMinSeconds = Mathf.Max(0f, secondaryDelayMinSeconds);
            _secondaryDelayMaxSeconds = Mathf.Max(_secondaryDelayMinSeconds, secondaryDelayMaxSeconds);
            _fallbackClipDurationSeconds = Mathf.Max(0.1f, fallbackClipDurationSeconds);
            _startHiddenInOneShot = startHiddenInOneShot;
            _initialized = false;
            InitializeController();
        }

        public void Tick(float deltaTime)
        {
            if (!_initialized)
            {
                InitializeController();
            }

            if (_mode != PlaybackMode.OneShotCooldown || deltaTime <= 0f)
            {
                return;
            }

            TickActiveChannel(
                _primaryRenderer,
                _primaryAnimator,
                deltaTime,
                ref _primaryPlaying,
                ref _primaryElapsed,
                _primaryDuration);

            if (_secondaryPlaying)
            {
                TickActiveChannel(
                    _secondaryRenderer,
                    _secondaryAnimator,
                    deltaTime,
                    ref _secondaryPlaying,
                    ref _secondaryElapsed,
                    _secondaryDuration);
            }
            else if (_secondaryPending)
            {
                _secondaryDelayRemaining -= deltaTime;
                if (_secondaryDelayRemaining <= 0f)
                {
                    _secondaryPending = false;
                    TriggerChannel(
                        _secondaryRenderer,
                        _secondaryAnimator,
                        _secondaryStateName,
                        ref _secondaryPlaying,
                        ref _secondaryElapsed);
                }
            }

            _cooldownRemaining -= deltaTime;
            if (_cooldownRemaining <= 0f)
            {
                _cooldownRemaining = SampleRange(_minCooldownSeconds, _maxCooldownSeconds);
                TriggerChannel(
                    _primaryRenderer,
                    _primaryAnimator,
                    _primaryStateName,
                    ref _primaryPlaying,
                    ref _primaryElapsed);

                if (_secondaryRenderer != null)
                {
                    float delay = SampleRange(_secondaryDelayMinSeconds, _secondaryDelayMaxSeconds);
                    if (delay <= 0f)
                    {
                        _secondaryPending = false;
                        TriggerChannel(
                            _secondaryRenderer,
                            _secondaryAnimator,
                            _secondaryStateName,
                            ref _secondaryPlaying,
                            ref _secondaryElapsed);
                    }
                    else
                    {
                        _secondaryPending = true;
                        _secondaryDelayRemaining = delay;
                    }
                }
            }
        }

        private void InitializeController()
        {
            if (_primaryRenderer == null)
            {
                _primaryRenderer = GetComponentInChildren<SpriteRenderer>(true);
            }

            if (_primaryAnimator == null && _primaryRenderer != null)
            {
                _primaryAnimator = _primaryRenderer.GetComponent<Animator>();
            }

            if (_primaryAnimator == null)
            {
                _primaryAnimator = GetComponentInChildren<Animator>(true);
            }

            if (_secondaryRenderer != null && _secondaryAnimator == null)
            {
                _secondaryAnimator = _secondaryRenderer.GetComponent<Animator>();
            }

            ApplyRendererAlpha(_primaryRenderer, _alpha);
            ApplyRendererAlpha(_secondaryRenderer, _alpha);

            float speed = Mathf.Max(MinAnimatorSpeed, _animatorSpeed);
            ApplyAnimatorSpeed(_primaryAnimator, speed);
            ApplyAnimatorSpeed(_secondaryAnimator, speed);

            _primaryDuration = ResolveEffectiveClipDuration(_primaryAnimator, _primaryStateName, speed, _fallbackClipDurationSeconds);
            _secondaryDuration = ResolveEffectiveClipDuration(_secondaryAnimator, _secondaryStateName, speed, _fallbackClipDurationSeconds);

            _primaryPlaying = false;
            _primaryElapsed = 0f;
            _secondaryPending = false;
            _secondaryDelayRemaining = 0f;
            _secondaryPlaying = false;
            _secondaryElapsed = 0f;

            if (_mode == PlaybackMode.Continuous)
            {
                SetRendererEnabled(_primaryRenderer, true);
                SetRendererEnabled(_secondaryRenderer, true);
            }
            else
            {
                SetRendererEnabled(_primaryRenderer, !_startHiddenInOneShot);
                SetRendererEnabled(_secondaryRenderer, !_startHiddenInOneShot);
                _cooldownRemaining = SampleRange(_minCooldownSeconds * 0.5f, _maxCooldownSeconds);
            }

            _initialized = true;
        }

        private void TriggerChannel(
            SpriteRenderer renderer,
            Animator animator,
            string stateName,
            ref bool isPlaying,
            ref float elapsed)
        {
            if (renderer == null)
            {
                isPlaying = false;
                return;
            }

            ApplyRendererAlpha(renderer, _alpha);
            renderer.enabled = true;
            isPlaying = true;
            elapsed = 0f;

            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            {
                animator.speed = Mathf.Max(MinAnimatorSpeed, _animatorSpeed);
                if (!string.IsNullOrEmpty(stateName))
                {
                    animator.Play(stateName, 0, 0f);
                }
                else
                {
                    AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
                    animator.Play(info.shortNameHash, 0, 0f);
                }
            }
        }

        private static void TickActiveChannel(
            SpriteRenderer renderer,
            Animator animator,
            float dt,
            ref bool isPlaying,
            ref float elapsed,
            float duration)
        {
            if (!isPlaying)
            {
                return;
            }

            elapsed += dt;
            bool finishedByTimer = elapsed >= duration;
            bool finishedByAnimator = false;

            if (!finishedByTimer &&
                elapsed > 0.05f &&
                Application.isPlaying &&
                animator != null &&
                animator.isActiveAndEnabled &&
                animator.runtimeAnimatorController != null)
            {
                AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
                if (!info.loop && info.normalizedTime >= 0.99f)
                {
                    finishedByAnimator = true;
                }
            }

            if (finishedByTimer || finishedByAnimator)
            {
                isPlaying = false;
                SetRendererEnabled(renderer, false);
            }
        }

        private float SampleRange(float minVal, float maxVal)
        {
            float lo = Mathf.Min(minVal, maxVal);
            float hi = Mathf.Max(minVal, maxVal);
            if (Mathf.Approximately(lo, hi))
            {
                return lo;
            }

            if (RandomRange != null)
            {
                return Mathf.Clamp(RandomRange(lo, hi), lo, hi);
            }

            return UnityEngine.Random.Range(lo, hi);
        }

        private static float ResolveEffectiveClipDuration(Animator animator, string stateName, float speed, float fallbackSeconds)
        {
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
                if (clips != null && clips.Length > 0)
                {
                    AnimationClip chosen = null;
                    if (!string.IsNullOrEmpty(stateName))
                    {
                        for (int i = 0; i < clips.Length; i++)
                        {
                            if (clips[i] != null && string.Equals(clips[i].name, stateName, StringComparison.OrdinalIgnoreCase))
                            {
                                chosen = clips[i];
                                break;
                            }
                        }
                    }

                    if (chosen == null)
                    {
                        chosen = clips[0];
                    }

                    if (chosen != null && chosen.length > 0.01f)
                    {
                        return chosen.length / Mathf.Max(MinAnimatorSpeed, speed);
                    }
                }
            }

            return Mathf.Max(0.1f, fallbackSeconds);
        }

        private static void ApplyRendererAlpha(SpriteRenderer renderer, float alpha)
        {
            if (renderer == null)
            {
                return;
            }

            Color c = renderer.color;
            c.a = Mathf.Clamp01(alpha);
            renderer.color = c;
        }

        private static void ApplyAnimatorSpeed(Animator animator, float speed)
        {
            if (animator != null)
            {
                animator.speed = speed;
            }
        }

        private static void SetRendererEnabled(SpriteRenderer renderer, bool enabled)
        {
            if (renderer != null)
            {
                renderer.enabled = enabled;
            }
        }
    }
}
