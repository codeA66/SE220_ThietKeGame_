using System.Threading;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Standalone full-screen black fader owned by BossDeath (zero dependency on NhaGiamGiengChuong).
    /// Drives CanvasGroup alpha via unscaled frame stepping so HitStop pauses never stall transitions.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossScreenFadeOverlay : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _fadeGroup;

        public float CurrentAlpha { get; private set; }
        public CanvasGroup FadeGroup => _fadeGroup;

        private void Awake()
        {
            if (_fadeGroup == null)
            {
                TryGetComponent(out _fadeGroup);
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

        public async Awaitable FadeToAsync(float targetAlpha, float duration, CancellationToken ct)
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
                elapsed += Mathf.Max(0f, Time.unscaledDeltaTime);
                float t = Mathf.Clamp01(elapsed / duration);
                SetAlphaImmediate(Mathf.Lerp(start, clampedTarget, t));
            }

            SetAlphaImmediate(clampedTarget);
        }
    }
}
