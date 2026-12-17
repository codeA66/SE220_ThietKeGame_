using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// One-shot cinematic room intro sequence owned by BossEncounterController on roomDeathTrigger
    /// (EnterRoomDeathBoss.hx choreography + AGS v4.0 Cutscene Sandbox Contract).
    /// Supports widescreen 2.35:1 letterbox bars, tilted sequential background -> foreground phantom shadow fly-bys
    /// the camera leans along, Death appearing at the altar with a zoom-in freeze frame, then an arrival scream push-in
    /// + title stinger, 0.6s unscaled
    /// Hold-to-Skip progress pill, atomic skip snap, smooth 0.45s gameplay camera handoff, and
    /// guaranteed cleanup + 0.5s post-cutscene grace in finally.
    /// </summary>
    public sealed class EnterRoomDeathBossSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;
        public const float TitleFadeDurationSeconds = 0.20f;
        public const float DefaultEstablishingHoldSeconds = 0.6f;
        public const float DefaultShadowFlyDurationSeconds = 0.96f;
        public const float DefaultShadowBgFlyDurationSeconds = 0.52f;
        public const float DefaultShadowPauseDurationSeconds = 0.24f;
        public const float DefaultShadowFgFlyDurationSeconds = 0.44f;
        public const float DefaultBossEntryDurationSeconds = 0.78f;
        public const float DefaultTitleHoldDurationSeconds = 0.72f;
        public const float DefaultWallLockDurationSeconds = 0.38f;
        private const float SyncStepFallbackSeconds = 0.1f;
        private const float TitleEntranceStartScale = 1.08f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float CutSmoothTime = 0.01f;
        private const float FreezeFrameSeconds = 0.5f;
        private const float FreezeAnimSpeed = 0.01f;
        private const float IntroTiltDegrees = -3f;

        private static readonly Color IntroArrivalFlashColor = new Color32(176, 110, 255, 255);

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
            public BossCinematicLetterboxOverlay Letterbox;
            public BossScreenFlashOverlay ScreenFlashOverlay;
            public CameraFollow2D CameraFollow;
            public HitStop HitStop;
            public Transform ShadowBackground;
            public Transform ShadowForeground;
            public Action<bool> StartBossMusic;
            public AudioSource SfxSource;
            public AudioClip BossIntroSfx;
            public AudioClip ShadowSwooshSfx;
            public AudioClip WallCloseSfx;
            public Action ClearStrayProjectiles;
            public Func<bool> CanRestorePlayerHudAndControl;
            public float EstablishingHoldDurationSeconds = DefaultEstablishingHoldSeconds;
            public float ShadowFlyDurationSeconds = DefaultShadowFlyDurationSeconds;
            public float ShadowBackgroundFlyDurationSeconds = DefaultShadowBgFlyDurationSeconds;
            public float ShadowPauseDurationSeconds = DefaultShadowPauseDurationSeconds;
            public float ShadowForegroundFlyDurationSeconds = DefaultShadowFgFlyDurationSeconds;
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
        public bool PlayedSequentialShadows { get; private set; }
        public bool PlayedArrivalScream { get; private set; }
        public int WallCloseSfxPlayCount { get; private set; }

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            _skipHoldElapsed = 0f;
            WasSkipped = false;
            CompletedSuccessfully = false;
            MusicStarted = false;
            PlayedSequentialShadows = false;
            PlayedArrivalScream = false;
            WallCloseSfxPlayCount = 0;

            if (settings == null)
            {
                return false;
            }

            bool canceled = false;
            float baseOrtho = ResolveBaseOrthoSize(settings.CameraFollow);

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

                // Stage Boss hidden at its spot (it appears there after the shadows) and ensure shadows start hidden
                SetShadowsActive(settings, false);
                SetBossVisible(settings, false);
                if (settings.BossTransform != null)
                {
                    PositionBoss(settings, bossSpot, facing: -1);
                }

                settings.Letterbox?.Show(BossCinematicLetterboxOverlay.DefaultShowDurationSeconds, showSkipPrompt: true);
                settings.LockBossDoor?.Invoke();

                // Shot C1: wide establishing shot of the sealed arena
                Frame(settings, bossSpot + new Vector2(0f, 0.6f), 0.9f, baseOrtho * 1.12f);
                await WaitSkippableAsync(settings, settings.EstablishingHoldDurationSeconds, ct, onStep: null);

                // Shot C2 -> C3 -> C4: Sequential background phantom -> silent suspense beat -> foreground lens slash!
                if (!WasSkipped)
                {
                    await RunSequentialShadowFlyByAsync(settings, bossSpot, baseOrtho, ct);
                }

                // Shot C5: Death appears at the altar, the camera snaps level and punches in, and the frame freezes on him
                if (!WasSkipped)
                {
                    await RunBossAppearAsync(settings, bossSpot, baseOrtho, ct);
                }

                if (!WasSkipped)
                {
                    PlayedArrivalScream = true;
                    PlayBossAnimation(settings, "scream", facing: -1);
                    settings.DeathBossController?.Context?.BurstCloakWisps(22);
                    PlayVfx(settings, VfxConfig(settings)?.InterphaseScreamVfx, bossSpot + new Vector2(0f, 0.6f));
                    // The freeze breaks into the scream: keep pushing in on his face
                    Frame(settings, bossSpot + new Vector2(0f, 0.1f), 0.5f, baseOrtho * 0.5f);
                    settings.CameraFollow?.Shake(0.34f, 0.38f);
                    settings.ScreenFlashOverlay?.TryPulse(IntroArrivalFlashColor, 0.22f, 0.28f);
                    PlayIntroSfx(settings);
                    StartMusicOnce(settings, skipIntro: false);
                }

                // Shot C6: Ornate gothic BossTitleCard ("DEATH / Tử Thần") reveal + hold + fade
                if (!WasSkipped)
                {
                    await FadeTitleCardAsync(settings, 0f, 1f, settings.TitleFadeDurationSeconds, ct);
                }

                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(
                        bossSpot + new Vector2(0f, 0.2f),
                        smoothTime: 0.60f,
                        targetOrthoSize: baseOrtho * 0.94f,
                        bypassBounds: false);
                    await WaitSkippableAsync(settings, settings.TitleHoldDurationSeconds, ct, onStep: null);
                }

                if (!WasSkipped)
                {
                    await FadeTitleCardAsync(settings, 1f, 0f, settings.TitleFadeDurationSeconds, ct);
                }

                // Slam both DeathArenaWalls shut with dust/camera shake, firing WallCloseSfx strictly once centrally
                if (!WasSkipped)
                {
                    // Pan from Death across to the player as the stone walls slam shut
                    if (settings.Player != null)
                    {
                        Frame(settings, (Vector2)settings.Player.transform.position + new Vector2(0f, 1f), 0.4f, baseOrtho);
                    }

                    CloseWallsAndDoor(settings, animateWalls: true);
                    if (PlaySfxClip(settings, settings.WallCloseSfx, 0.9f))
                    {
                        WallCloseSfxPlayCount++;
                    }

                    settings.CameraFollow?.Shake(0.22f, 0.25f);
                    BindHealthBar(settings, immediate: false);
                    await WaitSkippableAsync(settings, settings.WallLockDurationSeconds, ct, onStep: null);
                }

                // Atomic snap on 0.6s Hold-to-Skip vs smooth finish
                if (WasSkipped)
                {
                    SnapToFinalState(settings, bossSpot);
                }
                else
                {
                    SetBossVisible(settings, true);
                    PositionBoss(settings, bossSpot, facing: -1);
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
                SetCameraRoll(settings, 0f);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);

                bool snapImmediately = WasSkipped || canceled || ct.IsCancellationRequested || settings.WaitUnscaled != null;
                if (snapImmediately)
                {
                    settings.Letterbox?.ResetImmediate();
                    settings.CameraFollow?.EndFocusOverride(0f);
                    settings.CameraFollow?.SnapToTarget();
                }
                else
                {
                    // Shot C7: Smooth 0.45s cinematic blend back to gameplay + smooth letterbox retract
                    settings.Letterbox?.Hide(BossCinematicLetterboxOverlay.DefaultHideDurationSeconds);
                    settings.CameraFollow?.EndFocusOverride(0.45f);
                }

                if (!canceled && !ct.IsCancellationRequested)
                {
                    SetBossVisible(settings, true);
                }

                bool playerAlive = settings.Player == null || settings.Player.Health == null || settings.Player.Health.IsAlive;
                bool canRestore = playerAlive &&
                    (settings.CanRestorePlayerHudAndControl == null || settings.CanRestorePlayerHudAndControl());

                if (canRestore)
                {
                    DarkFantasyHud.SetVisible(true);
                }

                MinimapHud.SetSequenceBlocked(false);
                if (canRestore)
                {
                    settings.Player?.RestorePlayerControlAndPhysics();
                }

                if (!canceled && !ct.IsCancellationRequested &&
                    settings.Player != null &&
                    canRestore)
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
            settings.Letterbox?.ResetImmediate();
            SetBossVisible(settings, true);
            PositionBoss(settings, bossSpot, facing: -1);
            PlayBossAnimation(settings, "idle", facing: -1);
            CloseWallsAndDoor(settings, animateWalls: false);
            StartMusicOnce(settings, skipIntro: true);
            BindHealthBar(settings, immediate: true);
            BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
            settings.CameraFollow?.EndFocusOverride(0f);
            settings.CameraFollow?.SnapToTarget();
        }

        private async Awaitable RunSequentialShadowFlyByAsync(
            Settings settings,
            Vector2 bossSpot,
            float baseOrtho,
            CancellationToken ct)
        {
            float leftX = settings.Bounds != null ? settings.Bounds.ArenaLeftX - 5.5f : bossSpot.x - 16f;
            float rightX = settings.Bounds != null ? settings.Bounds.ArenaRightX + 5.5f : bossSpot.x + 16f;
            float bgY = bossSpot.y + 1.6f;
            ArenaExtents(settings, bossSpot, out float floorY, out _, out _, out _);
            float fgY = bossSpot.y - 0.35f;

            float bgDur = Mathf.Max(0.05f, settings.ShadowBackgroundFlyDurationSeconds);
            float pauseDur = Mathf.Max(0f, settings.ShadowPauseDurationSeconds);
            float fgDur = Mathf.Max(0.05f, settings.ShadowForegroundFlyDurationSeconds);

            // Pass A: Distant phantom silhouette glides Left -> Right behind cathedral ruins
            SetShadowActive(settings.ShadowBackground, true);
            SetShadowActive(settings.ShadowForeground, false);
            PlaySfxClip(settings, settings.ShadowSwooshSfx, 0.55f);

            await WaitSkippableAsync(
                settings,
                bgDur,
                ct,
                progress =>
                {
                    if (settings.ShadowBackground != null)
                    {
                        float eased = progress * progress * (3f - 2f * progress);
                        float x = Mathf.Lerp(leftX, rightX, eased);
                        float y = bgY + Mathf.Sin(progress * Mathf.PI) * 0.65f;
                        settings.ShadowBackground.position = new Vector3(x, y, settings.ShadowBackground.position.z);
                        SetShadowAlpha(settings.ShadowBackground, Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI) * 1.85f) * 0.88f);
                    }

                    // The camera tracks the phantom left to right and leans into the motion
                    float sweep = progress * progress * (3f - 2f * progress);
                    Frame(settings, new Vector2(Mathf.Lerp(leftX, rightX, sweep), floorY + 1.8f), 0.12f, baseOrtho * 0.85f);
                    SetCameraRoll(settings, Mathf.Lerp(-IntroTiltDegrees, IntroTiltDegrees, sweep));
                });

            SetShadowActive(settings.ShadowBackground, false);
            if (WasSkipped)
            {
                return;
            }

            // Suspense beat: brief dead silence while camera tightens onto the altar
            settings.CameraFollow?.BeginFocusOverride(
                bossSpot + new Vector2(0f, 0.4f),
                smoothTime: 0.45f,
                targetOrthoSize: baseOrtho * 0.96f,
                bypassBounds: false);
            await WaitSkippableAsync(settings, pauseDur, ct, onStep: null);
            if (WasSkipped)
            {
                return;
            }

            // Pass B: Aggressive foreground phantom slashes Right -> Left right across the camera lens!
            Vector3 originalFgScale = settings.ShadowForeground != null ? settings.ShadowForeground.localScale : Vector3.one;
            if (settings.ShadowForeground != null)
            {
                settings.ShadowForeground.localScale = new Vector3(originalFgScale.x * 1.15f, originalFgScale.y * 1.15f, originalFgScale.z);
            }

            SetShadowActive(settings.ShadowForeground, true);
            PlaySfxClip(settings, settings.ShadowSwooshSfx, 0.85f);
            settings.CameraFollow?.Shake(0.16f, 0.22f);

            try
            {
                await WaitSkippableAsync(
                    settings,
                    fgDur,
                    ct,
                    progress =>
                    {
                        if (settings.ShadowForeground != null)
                        {
                            float eased = progress < 0.5f
                                ? 4f * progress * progress * progress
                                : 1f - Mathf.Pow(-2f * progress + 2f, 3f) * 0.5f;
                            float x = Mathf.Lerp(rightX, leftX, eased);
                            float y = fgY - Mathf.Sin(progress * Mathf.PI) * 0.35f;
                            settings.ShadowForeground.position = new Vector3(x, y, settings.ShadowForeground.position.z);
                            SetShadowAlpha(settings.ShadowForeground, Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI) * 2.2f) * 0.94f);
                            // Whip back right to left, leaning the other way
                            Frame(settings, new Vector2(x, fgY + 1.4f), 0.1f, baseOrtho * 0.8f);
                            SetCameraRoll(settings, Mathf.Lerp(IntroTiltDegrees, -IntroTiltDegrees, eased));
                        }
                    });
            }
            finally
            {
                if (settings.ShadowForeground != null)
                {
                    settings.ShadowForeground.localScale = originalFgScale;
                }

                SetShadowActive(settings.ShadowForeground, false);
            }

            if (!WasSkipped)
            {
                PlayedSequentialShadows = true;
            }
        }

        private async Awaitable RunBossAppearAsync(Settings settings, Vector2 bossSpot, float baseOrtho, CancellationToken ct)
        {
            SetBossVisible(settings, true);
            PositionBoss(settings, bossSpot, facing: -1);
            // Near-zero animation speed holds the first frame while the camera punches in
            PlayBossAnimation(settings, "scream", facing: -1, speed: FreezeAnimSpeed);
            settings.DeathBossController?.Context?.BurstCloakWisps(22);
            SetCameraRoll(settings, 0f);
            Frame(settings, bossSpot + new Vector2(0f, 0.3f), 0.08f, baseOrtho * 0.6f);
            settings.CameraFollow?.Punch(Vector2.down, 0.4f, 0.2f);
            settings.ScreenFlashOverlay?.TryPulse(IntroArrivalFlashColor, 0.3f, 0.35f);
            await WaitSkippableAsync(settings, FreezeFrameSeconds, ct, onStep: null);
        }

        private static PooledVfx PlayVfx(Settings settings, VfxDefinition definition, Vector2 position, float angle = 0f)
        {
            VfxSpawner spawner = settings.DeathBossController != null && settings.DeathBossController.Context != null
                ? settings.DeathBossController.Context.Vfx
                : null;
            return spawner != null && definition != null ? spawner.PlayHandle(definition, position, angle: angle) : null;
        }

        private static BossDeathData.BossVfxConfig VfxConfig(Settings settings) =>
            settings.DeathBossController != null && settings.DeathBossController.Context != null && settings.DeathBossController.Context.Data != null
                ? settings.DeathBossController.Context.Data.Vfx
                : null;

        private static void Frame(Settings settings, Vector2 target, float smoothTime, float orthoSize) =>
            settings.CameraFollow?.BeginFocusOverride(target, smoothTime, orthoSize, bypassBounds: false);

        // CameraFollow2D never writes rotation, so the intro owns the roll and must always reset it.
        private static void SetCameraRoll(Settings settings, float degrees)
        {
            if (settings.CameraFollow != null)
            {
                settings.CameraFollow.transform.rotation = Quaternion.Euler(0f, 0f, degrees);
            }
        }

        private static void ArenaExtents(Settings settings, Vector2 bossSpot, out float floorY, out float ceilingY, out float leftX, out float rightX)
        {
            DeathArenaBounds b = settings.Bounds;
            floorY = b != null ? b.FloorY : bossSpot.y - 2f;
            ceilingY = b != null ? b.CeilingY : bossSpot.y + 6f;
            leftX = b != null ? b.ArenaLeftX : bossSpot.x - 10f;
            rightX = b != null ? b.ArenaRightX : bossSpot.x + 10f;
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
            bool useSyncGuard = settings.WaitUnscaled != null;

            while (elapsed < durationSeconds && !WasSkipped && (!useSyncGuard || guard < 360))
            {
                ct.ThrowIfCancellationRequested();
                if (useSyncGuard)
                {
                    guard++;
                }

                float dt = await StepFrameUnscaledAsync(settings, durationSeconds - elapsed, ct);
                float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
                float effectiveDt = Mathf.Max(0f, nextElapsed - elapsed);
                elapsed = nextElapsed;

                if (effectiveDt <= 0f)
                {
                    continue;
                }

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
                float progress = Mathf.Clamp01(_skipHoldElapsed / HoldToSkipDurationSeconds);
                settings.Letterbox?.SetSkipProgress(progress, visible: true);
                if (_skipHoldElapsed >= HoldToSkipDurationSeconds - 1e-5f)
                {
                    WasSkipped = true;
                }
            }
            else
            {
                if (_skipHoldElapsed > 0f)
                {
                    _skipHoldElapsed = 0f;
                    settings.Letterbox?.SetSkipProgress(0f, visible: true);
                }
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
            // Suppress per-wall SFX during synced cutscene close so WallCloseSfx fires once cleanly (zero 3x coherent clipping).
            settings.LeftArenaWall?.Close(animate: animateWalls, playSfx: false);
            settings.RightArenaWall?.Close(animate: animateWalls, playSfx: false);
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

        private static void SetBossVisible(Settings settings, bool visible)
        {
            settings.DeathBossController?.Context?.SetBossVisualVisible(visible);
        }

        private static void PlayBossAnimation(Settings settings, string stateName, int facing, float speed = 1f)
        {
            if (settings.DeathBossController?.Context == null)
            {
                return;
            }

            settings.DeathBossController.Context.Motor.SetFacing(facing);
            settings.DeathBossController.Context.Animator.SetFacing(facing);
            settings.DeathBossController.Context.Animator.PlayState(stateName, speed);
        }

        private static void PositionBoss(Settings settings, Vector2 position, int facing)
        {
            if (settings.BossTransform != null)
            {
                settings.BossTransform.position = new Vector3(position.x, position.y, settings.BossTransform.position.z);
            }

            if (settings.DeathBossController != null && settings.DeathBossController.Context != null)
            {
                settings.DeathBossController.Context.Motor.SnapTo(position);
                settings.DeathBossController.Context.Motor.SetFacing(facing);
                settings.DeathBossController.Context.Animator.SetFacing(facing);
            }
        }

        private static void SetShadowsActive(Settings settings, bool active)
        {
            SetShadowActive(settings.ShadowBackground, active);
            SetShadowActive(settings.ShadowForeground, active);
        }

        private static void SetShadowActive(Transform shadow, bool active)
        {
            if (shadow == null)
            {
                return;
            }

            shadow.gameObject.SetActive(active);
            if (!active)
            {
                SetShadowAlpha(shadow, 0.85f);
            }
        }

        private static void SetShadowAlpha(Transform shadow, float alpha)
        {
            if (shadow != null && shadow.TryGetComponent(out SpriteRenderer sr))
            {
                Color c = sr.color;
                c.a = Mathf.Clamp01(alpha);
                sr.color = c;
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

        private static float ResolveBaseOrthoSize(CameraFollow2D camFollow)
        {
            if (camFollow != null && camFollow.TryGetComponent(out Camera cam) && cam.orthographic && cam.orthographicSize > 0f)
            {
                return cam.orthographicSize;
            }

            return DefaultBaseOrthoSize;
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

        private static bool PlaySfxClip(Settings settings, AudioClip clip, float volume)
        {
            if (clip != null && settings.SfxSource != null && settings.SfxSource.isActiveAndEnabled)
            {
                settings.SfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
                return true;
            }

            return false;
        }
    }
}
