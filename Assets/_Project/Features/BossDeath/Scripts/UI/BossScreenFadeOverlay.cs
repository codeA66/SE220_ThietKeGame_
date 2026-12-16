using System;
using System.Threading;
using DeadCells.Combat;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Standalone full-screen black fader owned by BossDeath (zero dependency on NhaGiamGiengChuong).
    /// Drives CanvasGroup alpha via unscaled frame stepping so combat HitStop pauses never stall transitions,
    /// while pausing fade progression whenever a gameplay menu pause is active.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossScreenFadeOverlay : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _fadeGroup;
        [SerializeField] private HitStop _hitStop;

        public float CurrentAlpha { get; private set; }
        public CanvasGroup FadeGroup => _fadeGroup;

        private void Awake()
        {
            if (_fadeGroup == null)
            {
                TryGetComponent(out _fadeGroup);
            }

            if (_hitStop == null)
            {
                _hitStop = FindAnyObjectByType<HitStop>();
            }

            ResetImmediate();
        }

        private void OnDisable()
        {
            ResetImmediate();
        }

        public void Configure(CanvasGroup fadeGroup)
        {
            _fadeGroup = fadeGroup;
            SetAlphaImmediate(CurrentAlpha);
        }

        public void SetHitStop(HitStop hitStop)
        {
            _hitStop = hitStop;
        }

        public void SetAlphaImmediate(float alpha)
        {
            CurrentAlpha = Mathf.Clamp01(alpha);
            if (_fadeGroup != null)
            {
                _fadeGroup.alpha = CurrentAlpha;
                _fadeGroup.blocksRaycasts = CurrentAlpha > 0.01f;
                _fadeGroup.interactable = false;
            }
        }

        public void ResetImmediate()
        {
            SetAlphaImmediate(0f);
        }

        public bool AdvanceFadeStep(
            float startAlpha,
            float targetAlpha,
            float duration,
            ref float elapsed,
            float rawUnscaledDt,
            Func<bool> isMenuPaused = null)
        {
            float clampedTarget = Mathf.Clamp01(targetAlpha);
            if (duration <= 0f)
            {
                SetAlphaImmediate(clampedTarget);
                return true;
            }

            float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, rawUnscaledDt, _hitStop, isMenuPaused);
            if (Mathf.Approximately(nextElapsed, elapsed))
            {
                return elapsed >= duration;
            }

            elapsed = nextElapsed;
            float t = Mathf.Clamp01(elapsed / duration);
            SetAlphaImmediate(Mathf.Lerp(Mathf.Clamp01(startAlpha), clampedTarget, t));
            return elapsed >= duration;
        }

        public async Awaitable FadeToAsync(
            float targetAlpha,
            float duration,
            CancellationToken ct,
            Func<bool> isMenuPaused = null)
        {
            ct.ThrowIfCancellationRequested();
            float clampedTarget = Mathf.Clamp01(targetAlpha);
            if (duration <= 0f)
            {
                SetAlphaImmediate(clampedTarget);
                return;
            }

            float start = CurrentAlpha;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                await Awaitable.NextFrameAsync(ct);
                AdvanceFadeStep(start, clampedTarget, duration, ref elapsed, Time.unscaledDeltaTime, isMenuPaused);
            }

            SetAlphaImmediate(clampedTarget);
        }
    }
}
