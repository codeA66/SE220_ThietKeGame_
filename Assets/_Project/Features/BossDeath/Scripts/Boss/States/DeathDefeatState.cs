using System;
using System.Threading;
using DeadCells.Core.StateMachine;
using DeadCells.HUD;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Phase 1 defeat cinematic sequence (Death.hx) driven strictly on unscaled time via BossUnscaledWait
    /// with 0.6s Hold-to-Skip via PlayerInputReader.IsSkipHeld and guaranteed cleanup on skip or cancel.
    /// </summary>
    public sealed class DeathDefeatState : IState
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float DefaultDefeatFlySpeedUnitsPerSec = 3.825f;
        public const float BossSpotHoverOffsetY = 2.25f;
        public const float DefeatZoomFactor = 0.85f;
        public const float PostDefeatGraceSeconds = 0.5f;

        private const float DefaultBaseOrthoSize = 7.0f;
        private const float WaitAfterFlightSeconds = 0.5f;
        private const float DeathStartClipDurationSeconds = 0.5f;
        private const float DeathZoomDurationSeconds = 4.0f;
        private const float DeathVfxWaitSeconds = 1.0f;
        private const float FinalTailWaitSeconds = 0.5f;

        private readonly DeathContext _ctx;

        private float _skipHoldElapsed;
        private bool _skipped;
        private float _cachedBaseOrtho = DefaultBaseOrthoSize;

        /// <summary>Optional injectable unscaled wait delegate for deterministic EditMode tests.</summary>
        public Func<float, CancellationToken, Awaitable> WaitUnscaled { get; set; }

        public bool IsRunning { get; private set; }
        public bool WasSkipped => _skipped;
        public bool IsSequenceCompleted { get; private set; }
        public Vector2 DefeatFlightTarget { get; private set; }
        public Vector2 LightningPosition { get; private set; }
        public bool OpenedArenaWalls { get; private set; }
        public bool OpenedBossDoor { get; private set; }
        public bool PlayedWinJingle { get; private set; }

        public DeathDefeatState(DeathContext context)
        {
            _ctx = context;
        }

        public void Enter()
        {
            _ctx.IsCinematicActive = true;
            _ctx.HasSuperArmor = true;
            _ctx.IsInvulnerable = true;
            _ctx.IsChargingSkill = false;
            _ctx.ActiveSkillInterruptCallback = null;
            _ctx.Motor.StopImmediate();
            _ctx.DestroyAllSubEntities();
            _ctx.Souls.ClearAll();
            _ctx.ReleasePlayerChokeIfActive();
            _ctx.SetUltiDarknessAlpha(0f);
        }

        public void Exit()
        {
            IsRunning = false;
        }

        public void Tick() { }

        public void FixedTick() { }

        public async Awaitable RunDefeatSequenceAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            IsRunning = true;
            IsSequenceCompleted = false;
            _skipped = false;
            _skipHoldElapsed = 0f;
            OpenedArenaWalls = false;
            OpenedBossDoor = false;
            PlayedWinJingle = false;

            try
            {
                // Beat 1: rtc_death_die1 + implosion VFX
                _ctx.Animator.PlayState("implosion");
                if (_ctx.Data != null)
                {
                    _ctx.PlaySfx(_ctx.Data.Audio.DieIntroSfx);
                    if (_ctx.Vfx != null && _ctx.Data.Vfx.SoulBlastExplosionVfx != null)
                    {
                        _ctx.Vfx.Play(_ctx.Data.Vfx.SoulBlastExplosionVfx, _ctx.CenterPosition);
                    }
                }

                // Beat 2: linear fly at 3.825 u/s to BossSpot + (0, 2.25u)
                Vector2 bossSpot = _ctx.Bounds != null ? _ctx.Bounds.BossSpotPosition : _ctx.CenterPosition;
                DefeatFlightTarget = bossSpot + new Vector2(0f, BossSpotHoverOffsetY);
                float flySpeed = _ctx.Data != null && _ctx.Data.DefeatFlySpeedUnitsPerSec > 0f
                    ? _ctx.Data.DefeatFlySpeedUnitsPerSec
                    : DefaultDefeatFlySpeedUnitsPerSec;

                await FlyLinearlyToTargetAsync(DefeatFlightTarget, flySpeed, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 3: wait 0.5s
                await WaitWithSkipAsync(WaitAfterFlightSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 4: open both DeathArenaWalls, face +1
                _ctx.OpenArenaWalls();
                OpenedArenaWalls = true;
                _ctx.Motor.SetFacing(1);
                _ctx.Animator.SetFacing(1);

                // Beat 5: death_start / death_loop + rtc_death_die2 + zoom 0.85x over 4.0s
                _ctx.Animator.PlayState("death_start");
                if (_ctx.Data != null)
                {
                    _ctx.PlaySfx(_ctx.Data.Audio.DieLoopSfx);
                }

                if (_ctx.CameraFollow != null)
                {
                    if (!_ctx.CameraFollow.IsFocusOverrideActive)
                    {
                        Camera cam = _ctx.CameraFollow.GetComponent<Camera>();
                        _cachedBaseOrtho = cam != null && cam.orthographic && cam.orthographicSize > 0f
                            ? cam.orthographicSize
                            : DefaultBaseOrthoSize;
                    }

                    _ctx.CameraFollow.BeginFocusOverride(
                        _ctx.CenterPosition,
                        smoothTime: DeathZoomDurationSeconds,
                        targetOrthoSize: _cachedBaseOrtho / DefeatZoomFactor);
                }

                await WaitWithSkipAsync(DeathStartClipDurationSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                _ctx.Animator.PlayState("death_loop");

                await WaitWithSkipAsync(DeathZoomDurationSeconds - DeathStartClipDurationSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 6: fx_adeleDeath + wait 1.0s
                if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.DeathDefeatVfx != null)
                {
                    _ctx.Vfx.Play(_ctx.Data.Vfx.DeathDefeatVfx, _ctx.CenterPosition);
                }

                await WaitWithSkipAsync(DeathVfxWaitSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 7: lightning at (x + 3.0u, centerY + 6.0u) + flash + win jingle + beholder die + HitStop.Slow(1.5, 0.35) + re-track + open BossDoor
                LightningPosition = new Vector2(_ctx.CenterPosition.x + 3.0f, _ctx.CenterPosition.y + 6.0f);
                if (_ctx.ScreenFlashOverlay != null)
                {
                    _ctx.ScreenFlashOverlay.TryPulse(Color.white, 0.3f, 0.8f);
                }

                if (_ctx.Data != null)
                {
                    AudioClip winJingle = _ctx.Data.Audio.BossWinJingleSfx;
                    if (winJingle != null && _ctx.SfxSource != null && _ctx.SfxSource.isActiveAndEnabled)
                    {
                        _ctx.PlaySfx(winJingle);
                        PlayedWinJingle = true;
                    }

                    _ctx.PlaySfx(_ctx.Data.Audio.BossDieSfx);
                }

                if (_ctx.HitStop != null && _ctx.HitStop.isActiveAndEnabled)
                {
                    _ctx.HitStop.Slow(1.5f, 0.35f);
                }

                _ctx.SetBossVisualVisible(false);

                if (_ctx.CameraFollow != null)
                {
                    _ctx.CameraFollow.EndFocusOverride(1.0f);
                }

                _ctx.OpenBossDoor();
                OpenedBossDoor = true;

                await WaitWithSkipAsync(FinalTailWaitSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                if (_ctx.Player != null)
                {
                    _ctx.Player.GrantBriefInvulnerability(PostDefeatGraceSeconds);
                }

                IsSequenceCompleted = true;
            }
            catch (OperationCanceledException)
            {
                ApplySnapFinalState();
                throw;
            }
            finally
            {
                IsRunning = false;
            }
        }

        private async Awaitable FlyLinearlyToTargetAsync(Vector2 target, float speedUnitsPerSec, CancellationToken ct)
        {
            Vector2 start = _ctx.CenterPosition;
            float distance = Vector2.Distance(start, target);
            if (distance <= 0.02f || speedUnitsPerSec <= 0f)
            {
                _ctx.Motor.SnapTo(target);
                _ctx.Controller.SyncTransformToMotor();
                return;
            }

            float duration = distance / speedUnitsPerSec;
            if (WaitUnscaled != null)
            {
                await WaitWithSkipAsync(duration, ct);
                _ctx.Motor.SnapTo(target);
                _ctx.Controller.SyncTransformToMotor();
                return;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                ct.ThrowIfCancellationRequested();
                await Awaitable.NextFrameAsync(ct);

                float rawDt = Time.unscaledDeltaTime;
                if (BossUnscaledWait.IsMenuPaused(_ctx.HitStop))
                {
                    continue;
                }

                if (AccumulateSkipHold(rawDt))
                {
                    _ctx.Motor.SnapTo(target);
                    _ctx.Controller.SyncTransformToMotor();
                    return;
                }

                elapsed += Mathf.Max(0f, rawDt);
                float t = Mathf.Clamp01(elapsed / duration);
                _ctx.Motor.SnapTo(Vector2.Lerp(start, target, t));
                _ctx.Controller.SyncTransformToMotor();
            }

            _ctx.Motor.SnapTo(target);
            _ctx.Controller.SyncTransformToMotor();
        }

        private async Awaitable WaitWithSkipAsync(float seconds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (seconds <= 0f)
            {
                return;
            }

            if (WaitUnscaled != null)
            {
                if (AccumulateSkipHold(seconds))
                {
                    return;
                }

                await WaitUnscaled(seconds, ct);
                return;
            }

            float elapsed = 0f;
            while (elapsed < seconds)
            {
                ct.ThrowIfCancellationRequested();
                await Awaitable.NextFrameAsync(ct);

                float rawDt = Time.unscaledDeltaTime;
                if (BossUnscaledWait.IsMenuPaused(_ctx.HitStop))
                {
                    continue;
                }

                if (AccumulateSkipHold(rawDt))
                {
                    return;
                }

                elapsed += Mathf.Max(0f, rawDt);
            }
        }

        private bool AccumulateSkipHold(float dt)
        {
            if (IsSkipInputHeld())
            {
                _skipHoldElapsed += Mathf.Max(0f, dt);
                if (_skipHoldElapsed >= HoldToSkipDurationSeconds)
                {
                    _skipped = true;
                    return true;
                }
            }
            else
            {
                _skipHoldElapsed = 0f;
            }

            return false;
        }

        private bool IsSkipInputHeld()
        {
            return _ctx.Player != null &&
                   _ctx.Player.Context != null &&
                   _ctx.Player.Context.Input != null &&
                   _ctx.Player.Context.Input.IsSkipHeld;
        }

        private void ApplySnapFinalState()
        {
            _ctx.SetBossVisualVisible(false);
            _ctx.OpenArenaWalls();
            OpenedArenaWalls = true;
            _ctx.OpenBossDoor();
            OpenedBossDoor = true;

            _ctx.ReleasePlayerChokeIfActive();
            _ctx.SetUltiDarknessAlpha(0f);

            if (_ctx.CameraFollow != null)
            {
                _ctx.CameraFollow.EndFocusOverride(0f);
                _ctx.CameraFollow.SnapToTarget();
            }

            _ctx.CancelNonMenuHitStop();
            DarkFantasyHud.SetVisible(true);

            if (_ctx.Player != null)
            {
                _ctx.Player.GrantBriefInvulnerability(PostDefeatGraceSeconds);
            }

            IsSequenceCompleted = true;
        }
    }
}
