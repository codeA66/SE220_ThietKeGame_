using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// One-shot room intro sequence owned by BossEncounterController on roomDeathTrigger.
    /// Supports 0.6s unscaled Hold-to-Skip via PlayerInputReader.IsSkipHeld, snapping atomically
    /// to final arena lock + boss position + HUD + music + camera, and always restores input,
    /// HUD, camera, non-menu HitStop, and 0.5s post-cutscene grace in finally.
    /// </summary>
    public sealed class EnterRoomDeathBossSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;
        public const float TitleFadeDurationSeconds = 0.15f;
        public const float DefaultShadowFlyDurationSeconds = 0.8f;
        public const float DefaultBossEntryDurationSeconds = 0.75f;
        public const float DefaultTitleHoldDurationSeconds = 0.55f;
        public const float DefaultWallLockDurationSeconds = 0.35f;
        private const float SyncStepFallbackSeconds = 0.1f;
        private const float TitleEntranceStartScale = 1.06f;

        public sealed class Settings
        {
            public IBossPhase ActivePhase;
            public Transform BossTransform;
            public DeathBossController DeathBossController;
            public PlayerController Player;
            public PlayerInputReader PlayerInput;
            public DeathArenaBounds Bounds;
            public DeathArenaWall LeftArenaWall;
            public DeathArenaWall RightArenaWall;
            public Action LockBossDoor;
            public BossHealthBarHud BossHealthBarHud;
            public CanvasGroup BossTitleCanvasGroup;
            public CameraFollow2D CameraFollow;
            public HitStop HitStop;
            public Transform ShadowBackground;
            public Transform ShadowForeground;
            public Action<bool> StartBossMusic;
            public AudioSource SfxSource;
            public AudioClip BossIntroSfx;
            public Action ClearStrayProjectiles;
            public float ShadowFlyDurationSeconds = DefaultShadowFlyDurationSeconds;
            public float BossEntryDurationSeconds = DefaultBossEntryDurationSeconds;
            public float TitleFadeDurationSeconds = EnterRoomDeathBossSequence.TitleFadeDurationSeconds;
            public float TitleHoldDurationSeconds = DefaultTitleHoldDurationSeconds;
            public float WallLockDurationSeconds = DefaultWallLockDurationSeconds;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
        }

        private float _skipHoldElapsed;

        public bool WasSkipped { get; private set; }
        public bool CompletedSuccessfully { get; private set; }
        public bool MusicStarted { get; private set; }

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            _skipHoldElapsed = 0f;
            WasSkipped = false;
            CompletedSuccessfully = false;
            MusicStarted = false;

            if (settings == null)
            {
                return false;
            }

            bool canceled = false;

            try
            {
                ct.ThrowIfCancellationRequested();

                settings.Player?.EnterTransitionLock();
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);

                ClearStrayProjectiles(settings);
                settings.ActivePhase?.PrepareForIntro();

                Vector2 bossSpot = settings.Bounds != null
                    ? settings.Bounds.BossSpotPosition
                    : (settings.BossTransform != null ? (Vector2)settings.BossTransform.position : Vector2.zero);
                Vector2 bossStartPos = bossSpot + new Vector2(0f, 6.5f);

                if (settings.BossTransform != null)
                {
                    PositionBoss(settings, bossStartPos);
                }

                // 1. Fly AdeleShadow_background and AdeleShadow_foreground across the room.
                await RunShadowFlyByAsync(settings, bossSpot, ct);

                // 2. Focus camera on BossSpot and fly Death into position.
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(bossSpot, smoothTime: 0.45f, targetOrthoSize: null, bypassBounds: false);
                    PlayIntroSfx(settings);
                    await RunBossFlyInAsync(settings, bossStartPos, bossSpot, ct);
                }

                // 3. Fade Boss title card (0.15s unscaled) & start DeathArena_intro -> DeathArena_loop music.
                if (!WasSkipped)
                {
                    StartMusicOnce(settings, skipIntro: false);
                    await FadeTitleCardAsync(settings, 0f, 1f, settings.TitleFadeDurationSeconds, ct);
                }

                if (!WasSkipped)
                {
                    await WaitSkippableAsync(settings, settings.TitleHoldDurationSeconds, ct, onStep: null);
                }

                if (!WasSkipped)
                {
                    await FadeTitleCardAsync(settings, 1f, 0f, settings.TitleFadeDurationSeconds, ct);
                }

                // 4. Close both DeathArenaWalls and lock BossDoor, then bind and fade in BossHealthBarHud.
                if (!WasSkipped)
                {
                    CloseWallsAndDoor(settings, animateWalls: true);
                    BindHealthBar(settings, immediate: false);
                    await WaitSkippableAsync(settings, settings.WallLockDurationSeconds, ct, onStep: null);
                }

                // 5. Atomic snap on 0.6s Hold-to-Skip.
                if (WasSkipped)
                {
                    SnapToFinalState(settings, bossSpot);
                }
                else
                {
                    PositionBoss(settings, bossSpot);
                    SetShadowsActive(settings, false);
                    SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);
                }

                CompletedSuccessfully = true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                SetShadowsActive(settings, false);
                SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
                settings.CameraFollow?.EndFocusOverride(0f);
                settings.CameraFollow?.SnapToTarget();
                DarkFantasyHud.SetVisible(true);
                MinimapHud.SetSequenceBlocked(false);
                settings.Player?.RestorePlayerControlAndPhysics();

                if (!canceled && !ct.IsCancellationRequested &&
                    settings.Player != null &&
                    (settings.Player.Health == null || settings.Player.Health.IsAlive))
                {
                    settings.Player.GrantBriefInvulnerability(PostCutsceneGraceSeconds);
                }
            }

            return CompletedSuccessfully && !canceled && !ct.IsCancellationRequested;
        }

        private void SnapToFinalState(Settings settings, Vector2 bossSpot)
        {
            SetShadowsActive(settings, false);
            SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);
            PositionBoss(settings, bossSpot);
            CloseWallsAndDoor(settings, animateWalls: false);
            StartMusicOnce(settings, skipIntro: true);
            BindHealthBar(settings, immediate: true);
            BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
            settings.CameraFollow?.EndFocusOverride(0f);
            settings.CameraFollow?.SnapToTarget();
        }

        private async Awaitable RunShadowFlyByAsync(Settings settings, Vector2 bossSpot, CancellationToken ct)
        {
            float leftX = settings.Bounds != null ? settings.Bounds.ArenaLeftX - 4f : bossSpot.x - 14f;
            float rightX = settings.Bounds != null ? settings.Bounds.ArenaRightX + 4f : bossSpot.x + 14f;
            float bgY = bossSpot.y + 1.5f;
            float fgY = bossSpot.y - 0.5f;

            SetShadowsActive(settings, true);
            await WaitSkippableAsync(
                settings,
                settings.ShadowFlyDurationSeconds,
                ct,
                progress =>
                {
                    if (settings.ShadowBackground != null)
                    {
                        float x = Mathf.Lerp(leftX, rightX, progress);
                        settings.ShadowBackground.position = new Vector3(x, bgY, settings.ShadowBackground.position.z);
                    }

                    if (settings.ShadowForeground != null)
                    {
                        float x = Mathf.Lerp(rightX, leftX, progress);
                        settings.ShadowForeground.position = new Vector3(x, fgY, settings.ShadowForeground.position.z);
                    }
                });
            SetShadowsActive(settings, false);
        }

        private async Awaitable RunBossFlyInAsync(Settings settings, Vector2 startPos, Vector2 bossSpot, CancellationToken ct)
        {
            await WaitSkippableAsync(
                settings,
                settings.BossEntryDurationSeconds,
                ct,
                progress =>
                {
                    float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), 2f);
                    PositionBoss(settings, Vector2.Lerp(startPos, bossSpot, eased));
                });

            if (!WasSkipped)
            {
                PositionBoss(settings, bossSpot);
            }
        }

        private async Awaitable FadeTitleCardAsync(
            Settings settings,
            float fromAlpha,
            float toAlpha,
            float duration,
            CancellationToken ct)
        {
            if (settings.BossTitleCanvasGroup == null)
            {
                await WaitSkippableAsync(settings, duration, ct, onStep: null);
                return;
            }

            bool isFadeIn = toAlpha > fromAlpha;
            SetTitleCardVisual(settings.BossTitleCanvasGroup, fromAlpha, isFadeIn ? TitleEntranceStartScale : 1f);
            await WaitSkippableAsync(
                settings,
                duration,
                ct,
                progress =>
                {
                    float alpha = Mathf.Lerp(fromAlpha, toAlpha, progress);
                    float scale = 1f;
                    if (isFadeIn)
                    {
                        float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), 3f);
                        scale = Mathf.Lerp(TitleEntranceStartScale, 1f, eased);
                    }

                    SetTitleCardVisual(settings.BossTitleCanvasGroup, alpha, scale);
                });

            if (!WasSkipped)
            {
                SetTitleCardVisual(settings.BossTitleCanvasGroup, toAlpha, 1f);
            }
        }

        private async Awaitable WaitSkippableAsync(
            Settings settings,
            float durationSeconds,
            CancellationToken ct,
            Action<float> onStep)
        {
            ct.ThrowIfCancellationRequested();
            if (WasSkipped)
            {
                return;
            }

            if (durationSeconds <= 0f)
            {
                onStep?.Invoke(1f);
                return;
            }

            float elapsed = 0f;
            int guard = 0;

            while (elapsed < durationSeconds && !WasSkipped && guard < 360)
            {
                ct.ThrowIfCancellationRequested();
                guard++;

                float dt = await StepFrameUnscaledAsync(settings, durationSeconds - elapsed, ct);
                float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
                float effectiveDt = Mathf.Max(0f, nextElapsed - elapsed);
                elapsed = nextElapsed;

                UpdateHoldToSkip(settings, effectiveDt);
                if (WasSkipped)
                {
                    return;
                }

                onStep?.Invoke(Mathf.Clamp01(elapsed / durationSeconds));
            }
        }

        private void UpdateHoldToSkip(Settings settings, float effectiveUnscaledDt)
        {
            if (settings.PlayerInput == null || effectiveUnscaledDt <= 0f)
            {
                return;
            }

            if (settings.PlayerInput.IsSkipHeld)
            {
                _skipHoldElapsed += effectiveUnscaledDt;
                if (_skipHoldElapsed >= HoldToSkipDurationSeconds - 1e-5f)
                {
                    WasSkipped = true;
                }
            }
            else
            {
                _skipHoldElapsed = 0f;
            }
        }

        private static async Awaitable<float> StepFrameUnscaledAsync(Settings settings, float remainingSeconds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (settings.WaitUnscaled != null)
            {
                float step = settings.UnscaledDeltaTimeProvider != null
                    ? Mathf.Max(0.001f, settings.UnscaledDeltaTimeProvider())
                    : Mathf.Clamp(remainingSeconds, 0.001f, SyncStepFallbackSeconds);
                await settings.WaitUnscaled(step, ct);
                return step;
            }

            await Awaitable.NextFrameAsync(ct);
            return settings.UnscaledDeltaTimeProvider != null
                ? Mathf.Max(0f, settings.UnscaledDeltaTimeProvider())
                : Time.unscaledDeltaTime;
        }

        private void StartMusicOnce(Settings settings, bool skipIntro)
        {
            if (MusicStarted)
            {
                return;
            }

            MusicStarted = true;
            settings.StartBossMusic?.Invoke(skipIntro);
        }

        private static void ClearStrayProjectiles(Settings settings)
        {
            settings.Player?.Context?.Bow?.ResetShots();
            settings.ClearStrayProjectiles?.Invoke();
        }

        private static void CloseWallsAndDoor(Settings settings, bool animateWalls)
        {
            settings.LeftArenaWall?.Close(animate: animateWalls);
            settings.RightArenaWall?.Close(animate: animateWalls);
            settings.LockBossDoor?.Invoke();
        }

        private static void BindHealthBar(Settings settings, bool immediate)
        {
            if (settings.BossHealthBarHud == null || settings.ActivePhase == null)
            {
                return;
            }

            settings.BossHealthBarHud.Bind(settings.ActivePhase.Health, settings.ActivePhase.DisplayName);
            settings.BossHealthBarHud.SetVisible(true, immediate: immediate);
        }

        private static void PositionBoss(Settings settings, Vector2 position)
        {
            if (settings.BossTransform != null)
            {
                settings.BossTransform.position = new Vector3(position.x, position.y, settings.BossTransform.position.z);
            }

            if (settings.DeathBossController != null && settings.DeathBossController.Context != null)
            {
                settings.DeathBossController.Context.Motor.SnapTo(position);
            }
        }

        private static void SetShadowsActive(Settings settings, bool active)
        {
            if (settings.ShadowBackground != null)
            {
                settings.ShadowBackground.gameObject.SetActive(active);
            }

            if (settings.ShadowForeground != null)
            {
                settings.ShadowForeground.gameObject.SetActive(active);
            }
        }

        private static void SetTitleCardAlpha(CanvasGroup titleGroup, float alpha)
        {
            SetTitleCardVisual(titleGroup, alpha, 1f);
        }

        private static void SetTitleCardVisual(CanvasGroup titleGroup, float alpha, float uniformScale)
        {
            if (titleGroup == null)
            {
                return;
            }

            titleGroup.alpha = Mathf.Clamp01(alpha);
            titleGroup.blocksRaycasts = false;
            titleGroup.interactable = false;
            titleGroup.transform.localScale = new Vector3(uniformScale, uniformScale, 1f);
        }

        private static void PlayIntroSfx(Settings settings)
        {
            if (settings.BossIntroSfx != null && settings.SfxSource != null && settings.SfxSource.isActiveAndEnabled)
            {
                settings.SfxSource.PlayOneShot(settings.BossIntroSfx, 1f);
            }
            else
            {
                CombatAudioHub.Play(SfxId.TeleportWarp, 0.7f);
            }
        }
    }
}
