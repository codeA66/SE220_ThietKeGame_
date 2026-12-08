using System.Threading;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Unscaled-time async wait helpers for Boss Death cinematics and combat sequences.
    /// Advances via NextFrameAsync and Time.unscaledDeltaTime so hit-stop pauses never stall waits.
    /// </summary>
    public static class BossUnscaledWait
    {
        /// <summary>
        /// Waits for the specified unscaled duration by accumulating Time.unscaledDeltaTime per frame.
        /// </summary>
        public static async Awaitable WaitForUnscaledSecondsAsync(float seconds, CancellationToken ct)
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
                elapsed += Mathf.Max(0f, Time.unscaledDeltaTime);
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
