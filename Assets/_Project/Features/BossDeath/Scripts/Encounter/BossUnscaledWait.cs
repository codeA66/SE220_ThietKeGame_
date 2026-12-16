using System;
using System.Threading;
using DeadCells.Combat;
using DeadCells.Core;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Unscaled-time async wait helpers for Boss Death cinematics and combat sequences.
    /// Advances via NextFrameAsync and Time.unscaledDeltaTime so combat hit-stops never stall waits,
    /// while freezing elapsed accumulation whenever a gameplay menu pause is active.
    /// </summary>
    public static class BossUnscaledWait
    {
        private static HitStop s_cachedHitStop;
        private static int s_lastMissFrame = -1;

        public static Func<bool> GlobalMenuPausePredicate { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_cachedHitStop = null;
            s_lastMissFrame = -1;
            GlobalMenuPausePredicate = null;
        }

        public static bool IsMenuPaused(HitStop hitStop = null, Func<bool> isMenuPaused = null)
        {
            if (MenuPauseState.IsPaused)
            {
                return true;
            }

            if (isMenuPaused != null && isMenuPaused())
            {
                return true;
            }

            if (GlobalMenuPausePredicate != null && GlobalMenuPausePredicate())
            {
                return true;
            }

            HitStop resolved = hitStop != null ? hitStop : ResolveSceneHitStop();
            return resolved != null && resolved.IsMenuPaused;
        }

        private static HitStop ResolveSceneHitStop()
        {
            if (s_cachedHitStop != null)
            {
                return s_cachedHitStop;
            }

            if (Application.isPlaying && s_lastMissFrame == Time.frameCount)
            {
                return null;
            }

            s_cachedHitStop = UnityEngine.Object.FindAnyObjectByType<HitStop>();
            if (s_cachedHitStop == null && Application.isPlaying)
            {
                s_lastMissFrame = Time.frameCount;
            }

            return s_cachedHitStop;
        }

        public static float AccumulateUnscaledDelta(
            float elapsed,
            float rawUnscaledDt,
            HitStop hitStop = null,
            Func<bool> isMenuPaused = null)
        {
            if (IsMenuPaused(hitStop, isMenuPaused))
            {
                return elapsed;
            }

            return elapsed + Mathf.Max(0f, rawUnscaledDt);
        }

        /// <summary>
        /// Waits for the specified unscaled duration by accumulating Time.unscaledDeltaTime per frame
        /// while not paused by an active menu overlay.
        /// </summary>
        public static async Awaitable WaitForUnscaledSecondsAsync(
            float seconds,
            CancellationToken ct,
            Func<bool> isMenuPaused = null,
            HitStop hitStop = null)
        {
            ct.ThrowIfCancellationRequested();
            if (seconds <= 0f)
            {
                return;
            }

            float elapsed = 0f;
            while (elapsed < seconds)
            {
                await Awaitable.NextFrameAsync(ct);
                elapsed = AccumulateUnscaledDelta(elapsed, Time.unscaledDeltaTime, hitStop, isMenuPaused);
            }
        }

        /// <summary>
        /// Returns an already-completed single-await Awaitable for synchronous EditMode test stubs.
        /// </summary>
        public static Awaitable Completed()
        {
            var source = new AwaitableCompletionSource();
            source.SetResult();
            return source.Awaitable;
        }
    }
}
