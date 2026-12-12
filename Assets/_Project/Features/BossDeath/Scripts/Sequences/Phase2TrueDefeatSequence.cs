using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Sequence F (7.00s unscaled): True Final Disintegration & Moonbreak Dawn finale.
    /// Clears all Phase 2 pools, floats Boss to altar center, dissolves Boss upward to ZERO corpse,
    /// drops & shatters the Storm-Crown, parts the storm sky to dawn (#1D2E42 @ 0.05x),
    /// unlocks true DAExit, and supports pause-safe 0.6s Hold-to-Skip single-frame atomic snap.
    /// </summary>
    public sealed class Phase2TrueDefeatSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;

        private const float SyncStepFallbackSeconds = 0.05f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private static readonly Color DawnFlashColor = new Color(1.0f, 0.80f, 0.48f, 1f);
        private static readonly Color DawnSkyTint = new Color32(136, 184, 216, 255); // #88B8D8
        private static readonly Color DawnSkyWash = new Color32(29, 46, 66, 98);     // #1D2E42
        private static readonly Color DawnFog = new Color32(141, 180, 204, 210);     // #8DB4CC
        private static readonly Color DawnGlobal = new Color32(166, 200, 220, 255);  // #A6C8DC
        private static readonly Color DawnBrazier = new Color32(232, 184, 114, 255); // #E8B872
        private static readonly Color DawnMoonRay = new Color32(200, 228, 248, 255); // #C8E4F8
        private static readonly Color DawnParallaxMidTint = new Color32(172, 196, 226, 255);
        private static readonly Color DawnGroundMistTint = new Color32(176, 202, 226, 185);

        public sealed class Settings
        {
            public DeathPhase2Controller Phase2Controller;
            public BossDeathPhase2Data Phase2Data;
            public Transform BossTransform;
            public PlayerController Player;
            public PlayerInputReader PlayerInput;
            public DeathArenaBounds Bounds;
            public DeathArenaWall LeftArenaWall;
            public DeathArenaWall RightArenaWall;
            public BossHealthBarHud BossHealthBarHud;
            public CanvasGroup BossTitleCanvasGroup;
            public BossCinematicLetterboxOverlay Letterbox;
            public BossScreenFlashOverlay ScreenFlashOverlay;
            public CameraFollow2D CameraFollow;
            public HitStop HitStop;
            public DeathArenaSkyRig SkyRig;
            public BossArenaContactShadow ContactShadow;
            public AudioSource SfxSource;
            public AudioSource VoSource;
            public Action<AudioClip, string, string> PlayVo;
            public Action UnlockTrueVictoryExit;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
        }

        private float _skipHoldElapsed;

        public bool WasSkipped { get; private set; }
        public bool CompletedSuccessfully { get; private set; }
        public bool PlayedWinJingle { get; private set; }
        public bool AppliedSnap { get; private set; }

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            _skipHoldElapsed = 0f;
            WasSkipped = false;
            CompletedSuccessfully = false;
            PlayedWinJingle = false;
            AppliedSnap = false;

            if (settings == null)
            {
                return false;
            }

            bool canceled = false;
            float baseOrtho = ResolveBaseOrthoSize(settings.CameraFollow);
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            float centerX = settings.Bounds != null ? settings.Bounds.ArenaCenterX : 0f;
            Vector2 startPos = settings.Phase2Controller?.Context != null
                ? settings.Phase2Controller.Context.CenterPosition
                : (settings.BossTransform != null ? (Vector2)settings.BossTransform.position : new Vector2(centerX, floorY + 3.0f));
            Vector2 altarApex = new Vector2(centerX, floorY + 4.60f);

            try
            {
                ct.ThrowIfCancellationRequested();

                settings.Phase2Controller?.Context?.Pools?.ReturnAllToPool();
                settings.Phase2Controller?.Context?.SetUltiDarknessAlpha(0f);
                settings.Player?.EnterTransitionLock();
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);

                if (settings.BossHealthBarHud != null)
                {
                    settings.BossHealthBarHud.SetVisible(false, immediate: false);
                }

                // F1 (0.00-0.65s): Core fracture + letterbox in + 0.20x slow-mo
                settings.Letterbox?.Show(BossCinematicLetterboxOverlay.DefaultShowDurationSeconds, showSkipPrompt: true);
                settings.CameraFollow?.BeginFocusOverride(startPos, 0.25f, baseOrtho * 0.86f);
                settings.HitStop?.Slow(0.35f, 0.20f);
                settings.CameraFollow?.Shake(0.36f, 0.32f);
                await WaitSkippableAsync(settings, 0.65f, ct, null);

                // F2 (0.65-2.10s): Drift to altar center + open arena walls + final VO
                if (!WasSkipped)
                {
                    settings.LeftArenaWall?.Open();
                    settings.RightArenaWall?.Open();
                    settings.CameraFollow?.BeginFocusOverride(altarApex, 1.40f, baseOrtho * 1.08f);

                    if (settings.Phase2Data != null)
                    {
                        settings.PlayVo?.Invoke(
                            settings.Phase2Data.Audio.FinalDeathVo,
                            "vo_boss2_final_death",
                            "[Vương miện vỡ tan] ...Tĩnh lặng... cuối cùng...");
                    }

                    await WaitSkippableAsync(
                        settings,
                        1.45f,
                        ct,
                        progress =>
                        {
                            Vector2 pos = Vector2.Lerp(startPos, altarApex, progress);
                            settings.Phase2Controller?.Context?.Motor?.SnapTo(pos);
                            settings.Phase2Controller?.SyncTransformToMotor();
                        });
                }

                // F3 (2.10-3.25s): Upward disintegration dissolve (0 -> 1), ZERO corpse left on FloorY!
                if (!WasSkipped)
                {
                    settings.HitStop?.Slow(0.95f, 0.35f);
                    settings.CameraFollow?.Punch(Vector2.up, 0.36f, 0.28f);
                    settings.CameraFollow?.Shake(0.46f, 0.45f);
                    settings.ScreenFlashOverlay?.TryPulse(DawnFlashColor, 0.30f, 0.68f);

                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.EclipseShatterSfx, 0.95f);
                    }

                    await WaitSkippableAsync(
                        settings,
                        1.15f,
                        ct,
                        progress => settings.Phase2Controller?.Context?.SetDissolve(progress, 1.0f));

                    HideBossCompletely(settings);
                }

                // F4 (3.25-4.50s): Storm-Crown drop & crumble to ash
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(centerX, floorY + 1.45f), 0.45f, baseOrtho * 0.85f);
                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.CrownDropSfx, 0.85f);
                    }

                    await WaitSkippableAsync(settings, 1.25f, ct, null);
                }

                // F5 (4.50-5.90s): Dawn sky break (0.05x) + unlock true exit + True Victory Fanfare
                if (!WasSkipped)
                {
                    settings.SkyRig?.SetAtmosphere(
                        0.05f,
                        DawnSkyTint,
                        DawnSkyWash,
                        DawnFog,
                        DawnGlobal,
                        0.58f,
                        DawnBrazier,
                        0.65f,
                        DawnMoonRay,
                        DawnParallaxMidTint,
                        DawnGroundMistTint,
                        suppressPhase1BurstFx: true);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(9.50f, floorY + 3.80f), 0.90f, baseOrtho * 1.10f);
                    settings.UnlockTrueVictoryExit?.Invoke();
                    PlayTrueVictoryJingleOnce(settings);
                    await WaitSkippableAsync(settings, 1.40f, ct, null);
                }

                // F6 (5.90-7.00s): Letterbox retract + smooth camera return to Hero
                if (!WasSkipped)
                {
                    settings.Letterbox?.Hide(0.45f);
                    settings.CameraFollow?.EndFocusOverride(0.95f);
                    await WaitSkippableAsync(settings, 1.10f, ct, null);
                }

                if (WasSkipped)
                {
                    ApplySnapToTrueVictory(settings);
                }
                else
                {
                    HideBossCompletely(settings);
                }

                CompletedSuccessfully = true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                HideBossCompletely(settings);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);

                bool snapImmediately = WasSkipped || canceled || ct.IsCancellationRequested || settings.WaitUnscaled != null;
                if (snapImmediately)
                {
                    settings.Letterbox?.ResetImmediate();
                    settings.CameraFollow?.SetCombatOrthoMultiplier(1f, 0f);
                    settings.CameraFollow?.EndFocusOverride(0f);
                    settings.CameraFollow?.SnapToTarget();
                }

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

        public void ApplySnapToTrueVictory(Settings settings)
        {
            if (settings == null)
            {
                return;
            }

            AppliedSnap = true;
            settings.Phase2Controller?.Context?.Pools?.ReturnAllToPool();
            settings.Phase2Controller?.Context?.SetUltiDarknessAlpha(0f);
            HideBossCompletely(settings);

            settings.LeftArenaWall?.Open();
            settings.RightArenaWall?.Open();
            settings.SkyRig?.SetAtmosphere(
                0.05f,
                DawnSkyTint,
                DawnSkyWash,
                DawnFog,
                DawnGlobal,
                0.58f,
                DawnBrazier,
                0.65f,
                DawnMoonRay,
                DawnParallaxMidTint,
                DawnGroundMistTint,
                suppressPhase1BurstFx: true);
            settings.UnlockTrueVictoryExit?.Invoke();
            PlayTrueVictoryJingleOnce(settings);

            if (settings.BossHealthBarHud != null)
            {
                settings.BossHealthBarHud.SetVisible(false, immediate: true);
                settings.BossHealthBarHud.ResetPhaseTheme();
                settings.BossHealthBarHud.Unbind();
            }

            settings.ScreenFlashOverlay?.ClearImmediate();
            settings.Letterbox?.ResetImmediate();
            if (settings.BossTitleCanvasGroup != null)
            {
                settings.BossTitleCanvasGroup.alpha = 0f;
            }

            BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
            settings.CameraFollow?.SetCombatOrthoMultiplier(1f, 0f);
            settings.CameraFollow?.EndFocusOverride(0f);
            settings.CameraFollow?.SnapToTarget();
        }

        private void PlayTrueVictoryJingleOnce(Settings settings)
        {
            if (PlayedWinJingle)
            {
                return;
            }

            PlayedWinJingle = true;
            if (settings.Phase2Data != null && settings.Phase2Data.Audio.TrueVictorySfx != null)
            {
                PlaySfx(settings, settings.Phase2Data.Audio.TrueVictorySfx, 0.90f);
            }
        }

        private static void HideBossCompletely(Settings settings)
        {
            if (settings.Phase2Controller?.Context != null)
            {
                settings.Phase2Controller.Context.SetDissolve(1f, 1.0f);
                settings.Phase2Controller.Context.SetBossVisualVisible(false);
                settings.Phase2Controller.Context.SetCorpseOnGroundFlag(false);
            }

            settings.ContactShadow?.SetHiddenOverride(true);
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

        private void UpdateHoldToSkip(Settings settings, float dt)
        {
            if (settings.PlayerInput == null || dt <= 0f)
            {
                return;
            }

            if (settings.PlayerInput.IsSkipHeld)
            {
                _skipHoldElapsed += dt;
                float progress = Mathf.Clamp01(_skipHoldElapsed / HoldToSkipDurationSeconds);
                settings.Letterbox?.SetSkipProgress(progress, visible: true);
                if (_skipHoldElapsed >= HoldToSkipDurationSeconds - 1e-5f)
                {
                    WasSkipped = true;
                }
            }
            else if (_skipHoldElapsed > 0f)
            {
                _skipHoldElapsed = 0f;
                settings.Letterbox?.SetSkipProgress(0f, visible: true);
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

        private static void PlaySfx(Settings settings, AudioClip clip, float volume)
        {
            if (clip != null && settings.SfxSource != null && settings.SfxSource.isActiveAndEnabled)
            {
                settings.SfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }

        private static float ResolveBaseOrthoSize(CameraFollow2D cameraFollow)
        {
            if (cameraFollow != null && cameraFollow.TryGetComponent(out Camera cam) && cam.orthographic && cam.orthographicSize > 0f)
            {
                return cam.orthographicSize;
            }

            return DefaultBaseOrthoSize;
        }
    }
}
