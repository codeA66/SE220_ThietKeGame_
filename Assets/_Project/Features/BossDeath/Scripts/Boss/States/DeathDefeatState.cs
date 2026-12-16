using System;
using System.Threading;
using DeadCells.Core.Audio;
using DeadCells.Core.StateMachine;
using DeadCells.HUD;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Phase 1 defeat cinematic sequence (Death.hx:2400-2541) driven strictly on unscaled time
    /// via BossUnscaledWait with widescreen letterbox bars, progressive rim-light crescendo,
    /// dramatic sky-vortex lightning strike (DeathDefeatLightningFx), 0.6s Hold-to-Skip progress pill,
    /// and guaranteed cleanup on skip or cancel.
    /// </summary>
    public sealed class DeathDefeatState : IState
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float DefaultDefeatFlySpeedUnitsPerSec = 3.825f;
        public const float BossSpotHoverOffsetY = 2.25f;
        public const float DefeatZoomFactor = 0.85f;
        public const float PostDefeatGraceSeconds = 0.5f;
        public const float PostCorpseSlamToWinJingleDelaySeconds = 0.35f;

        private const float DefaultBaseOrthoSize = 7.0f;
        private const float WaitAfterFlightSeconds = 0.5f;
        private const float DeathStartClipDurationSeconds = 0.5f;
        private const float DeathZoomDurationSeconds = 4.0f;
        private const float DeathVfxWaitSeconds = 1.0f;
        private const float LightningImpactVisibleHoldSeconds = 0.18f;
        private const float CorpseFallDurationSeconds = 0.42f;
        private const float FinalTailWaitSeconds = 0.5f;
        private const float TremorPulseIntervalSeconds = 0.65f;

        private static readonly Color LightningFlashColor = new Color(0.84f, 0.97f, 1.0f, 1f);
        private static readonly Color BoneWispPrimaryColor = new Color32(237, 251, 255, 255);   // #EDFBFF
        private static readonly Color BoneWispSecondaryColor = new Color32(190, 216, 228, 255); // #BED8E4
        private const int BoneWispBurstCount = 10;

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
        public bool LightningFired { get; private set; }
        public bool OpenedArenaWalls { get; private set; }
        public bool OpenedBossDoor { get; private set; }
        public bool PlayedLightningImpactSfx { get; private set; }
        public bool PlayedWinJingle { get; private set; }
        public float LastPostCorpseSlamJingleLeadSeconds { get; private set; }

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
            LightningFired = false;
            OpenedArenaWalls = false;
            OpenedBossDoor = false;
            PlayedLightningImpactSfx = false;
            PlayedWinJingle = false;
            LastPostCorpseSlamJingleLeadSeconds = 0f;
            bool canceled = false;

            try
            {
                // Cutscene Sandbox Contract: lock Player control/immunity so holding [Space] to skip never triggers jump
                _ctx.Player?.EnterTransitionLock();

                // Widescreen cinema framing + hide combat HUD during finale
                DarkFantasyHud.SetVisible(false);
                if (_ctx.BossHealthBarHud != null)
                {
                    _ctx.BossHealthBarHud.SetVisible(false, immediate: false);
                }

                _ctx.CinematicLetterbox?.Show(BossCinematicLetterboxOverlay.DefaultShowDurationSeconds, showSkipPrompt: true);

                // Beat 1: rtc_death_die1 + implosion VFX + cloak wisps burst + camera impact pull
                _ctx.Animator.PlayState("implosion");
                _ctx.BurstCloakWisps(24);
                _ctx.SetBossRimIntensityMultiplier(1.35f);
                if (_ctx.Data != null)
                {
                    _ctx.PlaySfx(_ctx.Data.Audio.DieIntroSfx);
                    if (_ctx.Vfx != null && _ctx.Data.Vfx.SoulBlastExplosionVfx != null)
                    {
                        PooledVfx blast = _ctx.Vfx.PlayHandle(
                            _ctx.Data.Vfx.SoulBlastExplosionVfx,
                            _ctx.FootWorldPosition,
                            flipX: _ctx.Motor.FacingDirection < 0,
                            scale: 1.15f);
                        blast?.SetUnscaledTime(true);
                    }

                    SpawnBoneWispBurst(_ctx.CenterPosition, BoneWispBurstCount);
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

                    _ctx.CameraFollow.BeginFocusOverride(_ctx.CenterPosition, smoothTime: 0.40f, targetOrthoSize: _cachedBaseOrtho);
                    _ctx.CameraFollow.Shake(0.30f, 0.32f);
                }

                // Beat 2: linear ascension at 3.825 u/s to BossSpot + (0, 2.25u)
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

                // Beat 3: wait 0.5s hover
                await WaitWithSkipAsync(WaitAfterFlightSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 4: retract both DeathArenaWalls, face +1 toward altar
                _ctx.OpenArenaWalls();
                OpenedArenaWalls = true;
                _ctx.Motor.SetFacing(1);
                _ctx.Animator.SetFacing(1);

                // Beat 5: death_start / death_loop + rtc_death_die2 + epic 0.85x zoom-out over 4.0s + rising tremor & rim flare
                _ctx.Animator.PlayState("death_start");
                if (_ctx.Data != null)
                {
                    _ctx.PlaySfx(_ctx.Data.Audio.DieLoopSfx);
                }

                if (_ctx.CameraFollow != null)
                {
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

                float nextTremorAt = 0f;
                float loopDuration = DeathZoomDurationSeconds - DeathStartClipDurationSeconds;
                await WaitWithSkipAsync(
                    loopDuration,
                    ct,
                    progress =>
                    {
                        _ctx.SetBossRimIntensityMultiplier(Mathf.Lerp(1.35f, 2.35f, progress));
                        float elapsedInLoop = progress * loopDuration;
                        if (elapsedInLoop >= nextTremorAt)
                        {
                            nextTremorAt = elapsedInLoop + TremorPulseIntervalSeconds;
                            float amp = Mathf.Lerp(0.08f, 0.19f, progress);
                            _ctx.CameraFollow?.Shake(amp, 0.35f);
                        }
                    });
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 6: fx_adeleDeath anchored to FootWorldPosition + cloak wisp eruption + wait 1.0s
                _ctx.BurstCloakWisps(30);
                if (_ctx.Vfx != null && _ctx.Data != null && _ctx.Data.Vfx.DeathDefeatVfx != null)
                {
                    PooledVfx defeatVfx = _ctx.Vfx.PlayHandle(
                        _ctx.Data.Vfx.DeathDefeatVfx,
                        _ctx.FootWorldPosition,
                        flipX: false,
                        scale: 1.0f);
                    defeatVfx?.SetUnscaledTime(true);
                }

                await WaitWithSkipAsync(DeathVfxWaitSeconds, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                // Beat 7: Sky-Vortex Lightning Bolt at (x + 3.0u, centerY + 6.0u) + flash + impact shake + crisp thunder/die beat -> 0.35s later win jingle + HitStop.Slow + vanish + open BossDoor
                LightningPosition = new Vector2(_ctx.CenterPosition.x + 3.0f, _ctx.CenterPosition.y + 6.0f);
                LightningFired = true;
                _ctx.DefeatLightningFx?.PlayStrike(
                    _ctx.CenterPosition,
                    LightningPosition,
                    DeathDefeatLightningFx.DefaultStrikeDurationSeconds);

                if (_ctx.ScreenFlashOverlay != null)
                {
                    _ctx.ScreenFlashOverlay.TryPulse(LightningFlashColor, 0.30f, 0.72f);
                }

                _ctx.CameraFollow?.Shake(0.45f, 0.45f);
                SpawnBoneWispBurst(_ctx.CenterPosition, BoneWispBurstCount);

                // Crisp thunder/impact beat at exact lightning strike, cleanly separated from jingle_boss_win (~0.35s later)
                AudioClip thunderClip = ProceduralSfxLibrary.GetClip(SfxId.GrenadeExplode);
                if (thunderClip != null && _ctx.SfxSource != null && _ctx.SfxSource.isActiveAndEnabled)
                {
                    _ctx.PlaySfx(thunderClip, 0.78f);
                    PlayedLightningImpactSfx = true;
                }
                else
                {
                    CombatAudioHub.Play(SfxId.GrenadeExplode, 0.78f);
                    PlayedLightningImpactSfx = true;
                }

                if (_ctx.Data != null)
                {
                    _ctx.PlaySfx(_ctx.Data.Audio.BossDieSfx);
                }

                if (_ctx.HitStop != null && _ctx.HitStop.isActiveAndEnabled)
                {
                    _ctx.HitStop.Slow(1.5f, 0.35f);
                }

                // Hold Boss Death visible briefly inside the plasma strike, then crash his scorched corpse onto FloorY
                if (WaitUnscaled == null)
                {
                    await WaitWithSkipAsync(LightningImpactVisibleHoldSeconds, ct);
                    if (_skipped)
                    {
                        ApplySnapFinalState();
                        return;
                    }

                    await DropCorpseToFloorAsync(ct);
                    if (_skipped)
                    {
                        ApplySnapFinalState();
                        return;
                    }
                }
                else
                {
                    bool usingProne = _ctx.Animator != null && _ctx.Animator.PlayProneCorpseLoop();
                    Vector2 floorPos = new Vector2(
                        _ctx.CenterPosition.x,
                        _ctx.FloorY + (usingProne ? DeathContext.ProneCorpseRootOffsetY : 0.55f));
                    _ctx.Motor.SnapTo(floorPos);
                    _ctx.Controller.SyncTransformToMotor();
                }

                _ctx.SetBossRimIntensityMultiplier(1f);
                _ctx.SetBossCorpseOnGround(true, _ctx.FloorY);

                if (_ctx.CameraFollow != null)
                {
                    _ctx.CameraFollow.EndFocusOverride(1.0f);
                }

                _ctx.OpenBossDoor();
                OpenedBossDoor = true;

                // Clean audible pause after corpse floor slam before ringing jingle_boss_win
                float jingleLeadSeconds = PostCorpseSlamToWinJingleDelaySeconds;
                LastPostCorpseSlamJingleLeadSeconds = jingleLeadSeconds;
                if (jingleLeadSeconds > 0f)
                {
                    await WaitWithSkipAsync(jingleLeadSeconds, ct);
                    if (_skipped)
                    {
                        ApplySnapFinalState();
                        return;
                    }
                }

                if (_ctx.Data != null)
                {
                    AudioClip winJingle = _ctx.Data.Audio.BossWinJingleSfx;
                    if (winJingle != null && _ctx.SfxSource != null && _ctx.SfxSource.isActiveAndEnabled)
                    {
                        _ctx.PlaySfx(winJingle);
                        PlayedWinJingle = true;
                    }
                }

                if (WaitUnscaled != null)
                {
                    _ctx.CinematicLetterbox?.ResetImmediate();
                }
                else
                {
                    _ctx.CinematicLetterbox?.Hide(0.45f);
                }

                float tailWait = WaitUnscaled == null
                    ? Mathf.Max(0.15f, FinalTailWaitSeconds - jingleLeadSeconds)
                    : FinalTailWaitSeconds;
                await WaitWithSkipAsync(tailWait, ct);
                if (_skipped)
                {
                    ApplySnapFinalState();
                    return;
                }

                if (IsPlayerAliveForHudRestore())
                {
                    DarkFantasyHud.SetVisible(true);
                }

                IsSequenceCompleted = true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
                ApplySnapFinalState();
                throw;
            }
            finally
            {
                IsRunning = false;
                _ctx.SetBossRimIntensityMultiplier(1f);
                _ctx.CinematicLetterbox?.SetSkipProgress(0f, visible: false);
                bool playerAlive = IsPlayerAliveForHudRestore();
                if (playerAlive)
                {
                    _ctx.Player?.RestorePlayerControlAndPhysics();
                }

                if (!canceled && !ct.IsCancellationRequested &&
                    _ctx.Player != null &&
                    playerAlive)
                {
                    _ctx.Player.GrantBriefInvulnerability(PostDefeatGraceSeconds);
                }

                if (playerAlive)
                {
                    DarkFantasyHud.SetVisible(true);
                }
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
            bool switchedToImplosionLoop = false;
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
                if (!switchedToImplosionLoop &&
                    string.Equals(_ctx.Animator.CurrentClipName, "implosion", StringComparison.Ordinal) &&
                    _ctx.Animator.IsCurrentStateFinished())
                {
                    switchedToImplosionLoop = true;
                    _ctx.Animator.PlayState("implosion_loop", 0.5f);
                }

                float t = Mathf.Clamp01(elapsed / duration);
                Vector2 pos = Vector2.Lerp(start, target, t);
                _ctx.Motor.SnapTo(pos);
                _ctx.Controller.SyncTransformToMotor();
                _ctx.CameraFollow?.BeginFocusOverride(pos, smoothTime: 0.25f, targetOrthoSize: _cachedBaseOrtho);
            }

            _ctx.Motor.SnapTo(target);
            _ctx.Controller.SyncTransformToMotor();
        }

        private async Awaitable WaitWithSkipAsync(float seconds, CancellationToken ct, Action<float> onStep = null)
        {
            ct.ThrowIfCancellationRequested();
            if (seconds <= 0f)
            {
                onStep?.Invoke(1f);
                return;
            }

            if (WaitUnscaled != null)
            {
                if (AccumulateSkipHold(seconds))
                {
                    return;
                }

                await WaitUnscaled(seconds, ct);
                onStep?.Invoke(1f);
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
                onStep?.Invoke(Mathf.Clamp01(elapsed / seconds));
            }
        }

        private bool AccumulateSkipHold(float dt)
        {
            if (IsSkipInputHeld())
            {
                _skipHoldElapsed += Mathf.Max(0f, dt);
                _ctx.CinematicLetterbox?.SetSkipProgress(
                    Mathf.Clamp01(_skipHoldElapsed / HoldToSkipDurationSeconds),
                    visible: true);
                if (_skipHoldElapsed >= HoldToSkipDurationSeconds)
                {
                    _skipped = true;
                    return true;
                }
            }
            else if (_skipHoldElapsed > 0f)
            {
                _skipHoldElapsed = 0f;
                _ctx.CinematicLetterbox?.SetSkipProgress(0f, visible: true);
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

        private async Awaitable DropCorpseToFloorAsync(CancellationToken ct)
        {
            _ctx.CaptureCorpseBaselineVisualLocalPosition();
            bool hasProneCorpse = _ctx.Animator != null && _ctx.Animator.HasProneCorpseState;
            Vector2 startPos = _ctx.CenterPosition;
            Vector2 floorPos = new Vector2(
                startPos.x,
                _ctx.FloorY + (hasProneCorpse ? DeathContext.ProneCorpseRootOffsetY : 0.55f));
            Transform visTr = _ctx.Animator != null && _ctx.Animator.SpriteRenderer != null
                ? _ctx.Animator.SpriteRenderer.transform
                : null;
            Vector3 startVisLocal = visTr != null ? visTr.localPosition : Vector3.zero;
            Vector3 endVisLocal = hasProneCorpse
                ? Vector3.zero
                : new Vector3(0f, DeathContext.CorpseVisualLocalOffsetY, 0f);

            float elapsed = 0f;
            while (elapsed < CorpseFallDurationSeconds)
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
                float t = Mathf.Clamp01(elapsed / CorpseFallDurationSeconds);
                float gravityT = t * t;
                Vector2 pos = Vector2.Lerp(startPos, floorPos, gravityT);
                _ctx.Motor.SnapTo(pos);
                _ctx.Controller.SyncTransformToMotor();

                if (visTr != null)
                {
                    visTr.localPosition = Vector3.Lerp(startVisLocal, endVisLocal, gravityT);
                    visTr.localRotation = Quaternion.identity;
                }
            }

            _ctx.Motor.SnapTo(floorPos);
            _ctx.Controller.SyncTransformToMotor();
            _ctx.Animator?.PlayProneCorpseLoop();
            VfxDefinition dustVfx = _ctx.Data != null ? _ctx.Data.Vfx?.CorpseImpactDustVfx : null;
            if (dustVfx != null && _ctx.Vfx != null)
            {
                PooledVfx dustHandle = _ctx.Vfx.PlayHandle(dustVfx, new Vector2(floorPos.x, _ctx.FloorY));
                dustHandle?.SetUnscaledTime(true);
            }

            _ctx.BurstCloakWisps(22);
            _ctx.CameraFollow?.Punch(Vector2.down, 0.30f, 0.22f);
            _ctx.CameraFollow?.Shake(0.28f, 0.26f);
            if (_ctx.Data != null && _ctx.Data.Audio.ChainHookSfx != null)
            {
                _ctx.PlaySfx(_ctx.Data.Audio.ChainHookSfx, 0.85f);
            }
        }

        private void SpawnBoneWispBurst(Vector2 origin, int count)
        {
            if (_ctx.Vfx == null || _ctx.Data == null || count <= 0)
            {
                return;
            }

            VfxDefinition wispDef = _ctx.Data.Vfx.SoulScatterVfx != null
                ? _ctx.Data.Vfx.SoulScatterVfx
                : _ctx.Data.Vfx.SoulShardVfx;
            if (wispDef == null)
            {
                return;
            }

            bool flipHeadFirst = _ctx.Data.Vfx.SoulScatterVfx != null;
            float stepDeg = 360f / count;
            for (int i = 0; i < count; i++)
            {
                float angleDeg = i * stepDeg + ((i & 1) == 0 ? 7f : -7f);
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                float speed = _ctx.Controller.NextRandom(10f, 16f);
                PooledVfx handle = _ctx.Vfx.PlayHandle(wispDef, origin + dir * 0.45f, flipX: flipHeadFirst, angle: angleDeg, scale: 0.95f);
                if (handle != null)
                {
                    handle.SetUnscaledTime(true);
                    handle.SetVelocity(dir * speed, drag: 0.14f, orientToVelocity: true);
                    handle.SetFlipY(dir.x < 0f);
                    handle.SetTintOverride((i & 1) == 0 ? BoneWispPrimaryColor : BoneWispSecondaryColor);
                }
            }
        }

        private void ApplySnapFinalState()
        {
            _ctx.SetBossRimIntensityMultiplier(1f);
            Vector2 bossSpot = _ctx.Bounds != null ? _ctx.Bounds.BossSpotPosition : _ctx.CenterPosition;
            _ctx.Motor.SetFacing(1);
            _ctx.Animator?.SetFacing(1);
            bool usingProne = _ctx.Animator != null && _ctx.Animator.PlayProneCorpseLoop();
            _ctx.Motor.SnapTo(new Vector2(
                bossSpot.x,
                _ctx.FloorY + (usingProne ? DeathContext.ProneCorpseRootOffsetY : 0.55f)));
            _ctx.Controller.SyncTransformToMotor();
            _ctx.SetBossCorpseOnGround(true, _ctx.FloorY);
            _ctx.DefeatLightningFx?.ClearImmediate();
            _ctx.CinematicLetterbox?.ResetImmediate();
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
            bool playerAlive = IsPlayerAliveForHudRestore();
            if (playerAlive)
            {
                DarkFantasyHud.SetVisible(true);
            }

            if (_ctx.Player != null && playerAlive)
            {
                _ctx.Player.RestorePlayerControlAndPhysics();
                _ctx.Player.GrantBriefInvulnerability(PostDefeatGraceSeconds);
            }

            IsSequenceCompleted = true;
        }

        private bool IsPlayerAliveForHudRestore()
        {
            bool playerAlive = _ctx.Player == null || _ctx.Player.Health == null || _ctx.Player.Health.IsAlive;
            bool runDefeated = _ctx.RunSession != null && _ctx.RunSession.IsDefeated;
            return playerAlive && !runDefeated;
        }
    }
}
