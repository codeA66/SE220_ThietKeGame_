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
        private const float CrownRestHeightOffsetY = 0.30f;
        private static readonly Color DawnFlashColor = new Color(1.0f, 0.80f, 0.48f, 1f);
        private static readonly Color EclipseStartSkyTint = new Color32(255, 84, 88, 255);
        private static readonly Color EclipseStartSkyWash = new Color32(96, 30, 46, 112);
        private static readonly Color EclipseStartFog = new Color32(214, 86, 80, 224);
        private static readonly Color EclipseStartGlobal = new Color32(230, 146, 142, 255);
        private static readonly Color EclipseStartBrazier = new Color32(255, 136, 42, 255);
        private static readonly Color EclipseStartMoonRay = new Color32(255, 154, 114, 255);
        private static readonly Color EclipseStartParallaxMid = new Color32(208, 94, 100, 255);
        private static readonly Color EclipseStartGroundMist = new Color32(224, 108, 98, 235);
        private static readonly Color ShatterWarmSkyTint = new Color32(246, 148, 108, 255);
        private static readonly Color ShatterWarmSkyWash = new Color32(72, 38, 46, 92);
        private static readonly Color ShatterWarmFog = new Color32(218, 134, 104, 228);
        private static readonly Color ShatterWarmGlobal = new Color32(236, 182, 144, 255);
        private static readonly Color ShatterWarmBrazier = new Color32(255, 178, 86, 255);
        private static readonly Color ShatterWarmMoonRay = new Color32(255, 204, 142, 255);
        private static readonly Color ShatterWarmParallaxMid = new Color32(206, 142, 126, 255);
        private static readonly Color ShatterWarmGroundMist = new Color32(232, 168, 132, 240);
        // parallax_fogBG.png base texture is vivid emerald RGB(124,245,155) and sits at sortingOrder -22
        // IN FRONT OF SkyAtmosphereWash (-39); suppress G in DawnFog/DawnSkyTint so moonbreak dawn renders
        // true cool dawn-indigo (#1D2E42 / #3A5383) with zero radioactive mint-green bleed.
        private static readonly Color DawnSkyTint = new Color32(148, 124, 236, 255);
        private static readonly Color DawnSkyWash = new Color32(29, 46, 66, 238);    // #1D2E42 moonbreak dawn wash over emerald SkyFill
        private static readonly Color DawnFog = new Color32(118, 86, 214, 132);      // x RGB(124,245,155) => ~#3A5383 cool dawn mist
        private static readonly Color DawnGlobal = new Color32(182, 206, 236, 255);  // #B6CEEC
        private static readonly Color DawnBrazier = new Color32(232, 184, 114, 255); // #E8B872
        private static readonly Color DawnMoonRay = new Color32(204, 232, 250, 255); // #CCE8FA
        private static readonly Color DawnGoldRay = new Color32(255, 226, 164, 255); // #FFE2A4
        private static readonly Color DawnParallaxMidTint = new Color32(174, 196, 236, 255);
        private static readonly Color DawnGroundMistTint = new Color32(168, 198, 236, 195);
        private static readonly Color CrownWhiteGold = new Color32(255, 246, 214, 255); // #FFF6D6
        private static readonly Color CrownTipGold = new Color32(255, 209, 102, 255);   // #FFD166
        private static readonly Color CrownGold = new Color32(217, 167, 74, 255);       // #D9A74A
        private static readonly Color CrownDeepGold = new Color32(178, 118, 30, 255);   // #B2761E
        private static readonly Color CrownCrimson = new Color32(209, 47, 63, 255);     // #D12F3F
        private static readonly Color CrownIronCore = new Color32(58, 18, 28, 255);     // #3A121C forged crimson-iron
        private static readonly Color CrownObsidianRim = new Color32(24, 10, 18, 255);  // #180A12 silhouette outline
        private static readonly Color StoneDustColor = new Color(0.78f, 0.74f, 0.68f, 0.72f);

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
        private TrueDefeatRuntimeFx _runtimeFx;

        public bool WasSkipped { get; private set; }
        public bool CompletedSuccessfully { get; private set; }
        public bool PlayedWinJingle { get; private set; }
        public bool AppliedSnap { get; private set; }
        public bool SpawnedStormCrownProp { get; private set; }
        public bool StormCrownImpactedFloor { get; private set; }
        public bool StormCrownCracked { get; private set; }
        public bool HasActiveRuntimeFx => _runtimeFx != null && _runtimeFx.Root != null;

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            _skipHoldElapsed = 0f;
            WasSkipped = false;
            CompletedSuccessfully = false;
            PlayedWinJingle = false;
            AppliedSnap = false;
            SpawnedStormCrownProp = false;
            StormCrownImpactedFloor = false;
            StormCrownCracked = false;
            CleanupRuntimeFx();

            if (settings == null)
            {
                return false;
            }

            bool canceled = false;
            float baseOrtho = ResolveBaseOrthoSize(settings.CameraFollow);
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            float centerX = settings.Bounds != null ? settings.Bounds.ArenaCenterX : 0f;
            float rightX = settings.Bounds != null ? settings.Bounds.ArenaRightX : 12.75f;
            Vector2 startPos = settings.Phase2Controller?.Context != null
                ? settings.Phase2Controller.Context.CenterPosition
                : (settings.BossTransform != null ? (Vector2)settings.BossTransform.position : new Vector2(centerX, floorY + 3.0f));
            Vector2 altarApex = new Vector2(centerX, floorY + 4.60f);

            try
            {
                ct.ThrowIfCancellationRequested();

                _runtimeFx = CreateRuntimeFx(settings);

                settings.Phase2Controller?.Context?.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
                settings.Phase2Controller?.Context?.Pools?.ReturnAllToPool();
                settings.Phase2Controller?.Context?.SetUltiDarknessAlpha(0f);
                settings.Player?.EnterTransitionLock();
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);

                if (settings.BossHealthBarHud != null)
                {
                    settings.BossHealthBarHud.SetVisible(false, immediate: false);
                }

                // F1 (0.00-0.65s): Staggered photosafe (<=2.5 Hz) core fracture crackle pulses + letterbox in + 0.20x slow-mo
                settings.Letterbox?.Show(BossCinematicLetterboxOverlay.DefaultShowDurationSeconds, showSkipPrompt: true);
                settings.CameraFollow?.BeginFocusOverride(startPos, 0.25f, baseOrtho * 0.86f);
                settings.HitStop?.Slow(0.35f, 0.20f);
                settings.CameraFollow?.Shake(0.36f, 0.32f);
                await WaitSkippableAsync(
                    settings,
                    0.65f,
                    ct,
                    progress =>
                    {
                        float pulseA = Mathf.Exp(-Mathf.Pow((progress - 0.16f) / 0.18f, 2f));
                        float pulseB = Mathf.Exp(-Mathf.Pow((progress - 0.68f) / 0.20f, 2f));
                        float pulse = Mathf.Clamp01(Mathf.Max(pulseA, pulseB));
                        _runtimeFx?.UpdateFractureRays(startPos, pulse, radiusScale: Mathf.Lerp(1.0f, 1.85f, progress), seedShift: progress > 0.45f ? 1f : 0f);
                        var coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                        if (coreLight != null)
                        {
                            coreLight.enabled = true;
                            coreLight.intensity = Mathf.Lerp(1.5f, 2.6f, pulse);
                        }
                    });

                // F2 (0.65-2.10s): Smooth eased deceleration drift to altar apex + expanding overload fracture beams + open arena walls + final VO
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
                            float eased = 1f - Mathf.Pow(1f - progress, 2.5f);
                            Vector2 pos = Vector2.Lerp(startPos, altarApex, eased);
                            settings.Phase2Controller?.Context?.Motor?.SnapTo(pos);
                            settings.Phase2Controller?.SyncTransformToMotor();

                            // Photosafe slow overload swell (~1.4 Hz)
                            float swell = 0.45f + 0.55f * Mathf.Clamp01(progress) * (0.75f + 0.25f * Mathf.Sin(progress * 12.5f));
                            _runtimeFx?.UpdateFractureRays(pos, swell, radiusScale: Mathf.Lerp(1.6f, 3.1f, eased), seedShift: progress > 0.5f ? 2f : 1f);
                            var coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                            if (coreLight != null)
                            {
                                coreLight.enabled = true;
                                coreLight.intensity = Mathf.Lerp(1.8f, 2.8f, eased);
                            }
                        });
                }

                _runtimeFx?.HideFractureRays();

                // F3 (2.10-3.25s): Upward crimson-gold disintegration dissolve (0 -> 1) + ember column + radial shatter burst, ZERO corpse on FloorY!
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
                        progress =>
                        {
                            settings.Phase2Controller?.Context?.SetDissolve(progress, 1.0f);
                            _runtimeFx?.UpdateDisintegrationColumn(altarApex, floorY, progress);
                            ApplyShatterWarmAtmosphere(settings.SkyRig, Mathf.Sin(progress * Mathf.PI * 0.65f));

                            float decay = (1f - progress) * (1f - progress);
                            var coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                            if (coreLight != null) coreLight.intensity = 2.6f * decay;
                            var rimLight = settings.Phase2Controller?.Context?.BossRimLight;
                            if (rimLight != null) rimLight.intensity = 1.65f * decay;
                        });

                    _runtimeFx?.HideDisintegrationColumn();
                    HideBossCompletely(settings);
                }

                // F4 (3.25-4.50s): Visible Storm-Crown prop tumbles upright from altarApex -> FloorY+0.30f, bounces with stone dust/sparks, cracks & dissolves to ash!
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(centerX, floorY + 1.45f), 0.45f, baseOrtho * 0.85f);
                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.CrownDropSfx, 0.85f);
                    }

                    SpawnedStormCrownProp = true;
                    _runtimeFx?.BeginStormCrownDrop(altarApex, new Vector2(centerX, floorY + CrownRestHeightOffsetY));

                    await WaitSkippableAsync(
                        settings,
                        1.25f,
                        ct,
                        progress =>
                        {
                            if (!StormCrownImpactedFloor && progress >= 0.32f)
                            {
                                StormCrownImpactedFloor = true;
                                settings.CameraFollow?.Punch(Vector2.down, 0.14f, 0.18f);
                            }

                            if (!StormCrownCracked && progress >= 0.56f)
                            {
                                StormCrownCracked = true;
                            }

                            ApplyShatterToDawnAtmosphere(settings.SkyRig, progress * 0.35f);
                            _runtimeFx?.UpdateStormCrownDrop(altarApex, new Vector2(centerX, floorY + CrownRestHeightOffsetY), floorY, progress);
                        });

                    _runtimeFx?.HideStormCrownProp();
                }

                // F5 (4.50-5.90s): Smooth moonbreak dawn sky transition (2.30x -> 0.05x) + feathered additive dawn god-rays framing glowing DAExit + unlock true exit + fanfare
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(12.20f, floorY + 3.60f), 0.90f, baseOrtho * 1.06f);
                    settings.UnlockTrueVictoryExit?.Invoke();
                    PlayTrueVictoryJingleOnce(settings);

                    await WaitSkippableAsync(
                        settings,
                        1.40f,
                        ct,
                        progress =>
                        {
                            float skyT = Mathf.Clamp01(progress / 0.60f);
                            float easedSky = skyT * skyT * (3f - 2f * skyT);
                            ApplyDawnAtmosphere(settings.SkyRig, easedSky);
                            _runtimeFx?.UpdateDawnMoonrayBeam(new Vector2(rightX + 5.8f, floorY), floorY, easedSky, alphaScale: 1f);
                        });

                    ApplyDawnAtmosphere(settings.SkyRig, 1f);
                }

                // F6 (5.90-7.00s): Letterbox retract + smooth camera return to Hero + gentle moonray fade
                if (!WasSkipped)
                {
                    settings.Letterbox?.Hide(0.45f);
                    settings.CameraFollow?.EndFocusOverride(0.95f);
                    await WaitSkippableAsync(
                        settings,
                        1.10f,
                        ct,
                        progress =>
                        {
                            float fade = 1f - Mathf.Clamp01(progress);
                            _runtimeFx?.UpdateDawnMoonrayBeam(new Vector2(rightX + 5.8f, floorY), floorY, 1f, alphaScale: fade * fade);
                        });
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
                CleanupRuntimeFx();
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

                bool playerAlive = settings.Player == null || settings.Player.Health == null || settings.Player.Health.IsAlive;
                if (playerAlive)
                {
                    DarkFantasyHud.SetVisible(true);
                }

                MinimapHud.SetSequenceBlocked(false);
                if (playerAlive)
                {
                    settings.Player?.RestorePlayerControlAndPhysics();
                }

                if (!canceled && !ct.IsCancellationRequested &&
                    settings.Player != null && playerAlive)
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
            CleanupRuntimeFx();
            settings.Phase2Controller?.Context?.Pools?.ReturnAllToPool();
            settings.Phase2Controller?.Context?.SetUltiDarknessAlpha(0f);
            HideBossCompletely(settings);

            settings.LeftArenaWall?.Open();
            settings.RightArenaWall?.Open();
            ApplyDawnAtmosphere(settings.SkyRig, 1f);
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

        private static void ApplyShatterWarmAtmosphere(DeathArenaSkyRig skyRig, float t01)
        {
            if (skyRig == null)
            {
                return;
            }

            float t = Mathf.Clamp01(t01);
            skyRig.SetAtmosphere(
                Mathf.Lerp(2.30f, 1.45f, t),
                Color.Lerp(EclipseStartSkyTint, ShatterWarmSkyTint, t),
                Color.Lerp(EclipseStartSkyWash, ShatterWarmSkyWash, t),
                Color.Lerp(EclipseStartFog, ShatterWarmFog, t),
                Color.Lerp(EclipseStartGlobal, ShatterWarmGlobal, t),
                Mathf.Lerp(0.72f, 0.80f, t),
                Color.Lerp(EclipseStartBrazier, ShatterWarmBrazier, t),
                Mathf.Lerp(0.38f, 0.52f, t),
                Color.Lerp(EclipseStartMoonRay, ShatterWarmMoonRay, t),
                Color.Lerp(EclipseStartParallaxMid, ShatterWarmParallaxMid, t),
                Color.Lerp(EclipseStartGroundMist, ShatterWarmGroundMist, t),
                suppressPhase1BurstFx: true);
        }

        private static void ApplyShatterToDawnAtmosphere(DeathArenaSkyRig skyRig, float t01)
        {
            if (skyRig == null)
            {
                return;
            }

            float t = Mathf.Clamp01(t01);
            skyRig.SetAtmosphere(
                Mathf.Lerp(1.45f, 0.05f, t),
                Color.Lerp(ShatterWarmSkyTint, DawnSkyTint, t),
                Color.Lerp(ShatterWarmSkyWash, DawnSkyWash, t),
                Color.Lerp(ShatterWarmFog, DawnFog, t),
                Color.Lerp(ShatterWarmGlobal, DawnGlobal, t),
                Mathf.Lerp(0.74f, 0.66f, t),
                Color.Lerp(ShatterWarmBrazier, DawnBrazier, t),
                Mathf.Lerp(0.48f, 0.70f, t),
                Color.Lerp(ShatterWarmMoonRay, DawnMoonRay, t),
                Color.Lerp(ShatterWarmParallaxMid, DawnParallaxMidTint, t),
                Color.Lerp(ShatterWarmGroundMist, DawnGroundMistTint, t),
                suppressPhase1BurstFx: true);
        }

        private static void ApplyDawnAtmosphere(DeathArenaSkyRig skyRig, float t01)
        {
            if (skyRig == null)
            {
                return;
            }

            float t = Mathf.Clamp01(t01);
            skyRig.SetAtmosphere(
                Mathf.Lerp(1.05f, 0.05f, t),
                Color.Lerp(ShatterWarmSkyTint, DawnSkyTint, t),
                Color.Lerp(ShatterWarmSkyWash, DawnSkyWash, t),
                Color.Lerp(ShatterWarmFog, DawnFog, t),
                Color.Lerp(ShatterWarmGlobal, DawnGlobal, t),
                Mathf.Lerp(0.70f, 0.66f, t),
                Color.Lerp(ShatterWarmBrazier, DawnBrazier, t),
                Mathf.Lerp(0.52f, 0.72f, t),
                Color.Lerp(ShatterWarmMoonRay, DawnMoonRay, t),
                Color.Lerp(ShatterWarmParallaxMid, DawnParallaxMidTint, t),
                Color.Lerp(ShatterWarmGroundMist, DawnGroundMistTint, t),
                suppressPhase1BurstFx: true);
        }

        private TrueDefeatRuntimeFx CreateRuntimeFx(Settings settings)
        {
            Material sharedAddMat = settings.Phase2Controller?.Context?.DefeatLightningFx != null &&
                                    settings.Phase2Controller.Context.DefeatLightningFx.PrimaryBolt != null
                ? settings.Phase2Controller.Context.DefeatLightningFx.PrimaryBolt.sharedMaterial
                : null;
            return new TrueDefeatRuntimeFx(sharedAddMat);
        }

        private void CleanupRuntimeFx()
        {
            if (_runtimeFx != null)
            {
                _runtimeFx.Dispose();
                _runtimeFx = null;
            }
        }

        private sealed class TrueDefeatRuntimeFx
        {
            private const int FractureRayCount = 6;
            private const int FractureRayPoints = 4;
            private const int EmberStreakCount = 12;
            private const int ImpactSparkCount = 8;
            private const int DawnRayShaftCount = 3;

            private readonly Material _ownedSpriteMat;
            private readonly Material _lineMat;
            private readonly Mesh _leftCrownMesh;
            private readonly Mesh _rightCrownMesh;
            private readonly Mesh _gemMesh;

            private readonly LineRenderer[] _fractureRays = new LineRenderer[FractureRayCount];
            private readonly Vector3[] _fractureBuf = new Vector3[FractureRayPoints];

            // Feathered F3 ascending disintegration column + radial shatter shockwave (zero hard polygon edges!)
            private readonly SpriteRenderer _disintOuterColumnSr;
            private readonly SpriteRenderer _disintInnerColumnSr;
            private readonly SpriteRenderer _disintFloorGlowSr;
            private readonly SpriteRenderer _shatterRingSr;
            private readonly SpriteRenderer _shatterCoreGlowSr;
            private readonly LineRenderer[] _emberStreaks = new LineRenderer[EmberStreakCount];

            // Storm-Crown prop (two split halves + dark obsidian silhouette backing + rich gold-crimson rim + ruby diamond gem + feathered floor ember glow)
            private readonly Transform _crownRoot;
            private readonly Transform _crownLeftHalf;
            private readonly Transform _crownRightHalf;
            private readonly MeshRenderer _crownLeftRenderer;
            private readonly MeshRenderer _crownRightRenderer;
            private readonly MeshRenderer _crownGemRenderer;
            private readonly LineRenderer _crownLeftBacking;
            private readonly LineRenderer _crownRightBacking;
            private readonly LineRenderer _crownLeftRim;
            private readonly LineRenderer _crownRightRim;
            private readonly LineRenderer _crownCrackSeam;
            private readonly SpriteRenderer _crownFloorGlowSr;
            private readonly LineRenderer[] _impactSparks = new LineRenderer[ImpactSparkCount];
            private readonly Color[] _leftCrownColors;
            private readonly Color[] _rightCrownColors;
            private readonly Color[] _gemColors = new Color[4];
            private readonly Color[] _leftCrownBaseColors;
            private readonly Color[] _rightCrownBaseColors;

            // Feathered multi-layer additive dawn god-rays + glowing DAExit beacon halo (zero hard polygon trapezoid!)
            private readonly SpriteRenderer[] _dawnRayShafts = new SpriteRenderer[DawnRayShaftCount];
            private readonly SpriteRenderer _dawnExitBeaconSr;

            public GameObject Root { get; private set; }

            public TrueDefeatRuntimeFx(Material sharedAddMat)
            {
                Root = new GameObject("__Phase2TrueDefeatRuntimeFx");

                Shader spriteShader = Shader.Find("Sprites/Default");
                if (spriteShader != null)
                {
                    _ownedSpriteMat = new Material(spriteShader);
                }

                _lineMat = sharedAddMat != null ? sharedAddMat : _ownedSpriteMat;

                for (int i = 0; i < FractureRayCount; i++)
                {
                    _fractureRays[i] = CreateLine(Root.transform, $"CoreFractureRay_{i}", 37, 0.14f, 0.02f, loop: false, worldSpace: true);
                }

                _disintOuterColumnSr = CreateSoftSprite(Root.transform, "DisintegrationColumnOuter", Phase2VfxProceduralSprites.SoftColumn, 33);
                _disintInnerColumnSr = CreateSoftSprite(Root.transform, "DisintegrationColumnInner", Phase2VfxProceduralSprites.SoftColumn, 34);
                _disintFloorGlowSr = CreateSoftSprite(Root.transform, "DisintegrationFloorBounce", Phase2VfxProceduralSprites.SoftGlow, 32);
                _shatterRingSr = CreateSoftSprite(Root.transform, "ShatterShockRing", Phase2VfxProceduralSprites.SoftRing, 38);
                _shatterCoreGlowSr = CreateSoftSprite(Root.transform, "ShatterCoreGlow", Phase2VfxProceduralSprites.SoftGlow, 37);

                for (int i = 0; i < EmberStreakCount; i++)
                {
                    _emberStreaks[i] = CreateLine(Root.transform, $"AshEmberStreak_{i}", 36, 0.065f, 0.014f, loop: false, worldSpace: true);
                }

                // Storm-Crown runtime prop hierarchy
                var crownRootGo = new GameObject("StormCrownProp");
                crownRootGo.transform.SetParent(Root.transform, false);
                _crownRoot = crownRootGo.transform;

                var leftGo = new GameObject("CrownLeftHalf");
                leftGo.transform.SetParent(_crownRoot, false);
                _crownLeftHalf = leftGo.transform;
                _leftCrownMesh = BuildCrownHalfMesh(isRight: false, out _leftCrownBaseColors);
                _leftCrownColors = new Color[_leftCrownBaseColors.Length];
                _crownLeftRenderer = AttachMeshRenderer(leftGo, _leftCrownMesh, _ownedSpriteMat != null ? _ownedSpriteMat : _lineMat, 38);

                var rightGo = new GameObject("CrownRightHalf");
                rightGo.transform.SetParent(_crownRoot, false);
                _crownRightHalf = rightGo.transform;
                _rightCrownMesh = BuildCrownHalfMesh(isRight: true, out _rightCrownBaseColors);
                _rightCrownColors = new Color[_rightCrownBaseColors.Length];
                _crownRightRenderer = AttachMeshRenderer(rightGo, _rightCrownMesh, _ownedSpriteMat != null ? _ownedSpriteMat : _lineMat, 38);

                _gemMesh = BuildDiamondMesh(0.16f, 0.23f);
                _crownGemRenderer = CreateMeshChild(_crownLeftHalf, "CrownCoreGem", _gemMesh, _ownedSpriteMat != null ? _ownedSpriteMat : _lineMat, 40);
                _crownGemRenderer.transform.localPosition = new Vector3(0f, 0.08f, 0f);

                // Dark obsidian silhouette backing behind metallic gold-crimson rim for bold pixel-art contrast
                _crownLeftBacking = CreateLine(_crownLeftHalf, "CrownLeftBacking", 37, 0.13f, 0.13f, loop: true, worldSpace: false, useSpriteMat: true);
                ConfigureCrownHalfRim(_crownLeftBacking, isRight: false, useSpriteMat: true);

                _crownRightBacking = CreateLine(_crownRightHalf, "CrownRightBacking", 37, 0.13f, 0.13f, loop: true, worldSpace: false, useSpriteMat: true);
                ConfigureCrownHalfRim(_crownRightBacking, isRight: true, useSpriteMat: true);

                _crownLeftRim = CreateLine(_crownLeftHalf, "CrownLeftRim", 39, 0.068f, 0.068f, loop: true, worldSpace: false, useSpriteMat: true);
                ConfigureCrownHalfRim(_crownLeftRim, isRight: false, useSpriteMat: true);

                _crownRightRim = CreateLine(_crownRightHalf, "CrownRightRim", 39, 0.068f, 0.068f, loop: true, worldSpace: false, useSpriteMat: true);
                ConfigureCrownHalfRim(_crownRightRim, isRight: true, useSpriteMat: true);

                _crownCrackSeam = CreateLine(Root.transform, "CrownCrackSeam", 41, 0.11f, 0.035f, loop: false, worldSpace: true);
                _crownFloorGlowSr = CreateSoftSprite(Root.transform, "CrownFloorEmberGlow", Phase2VfxProceduralSprites.SoftGlow, 35);

                for (int i = 0; i < ImpactSparkCount; i++)
                {
                    _impactSparks[i] = CreateLine(Root.transform, $"CrownImpactSpark_{i}", 37, 0.10f, 0.02f, loop: false, worldSpace: true);
                }

                SetCrownActive(false);

                for (int i = 0; i < DawnRayShaftCount; i++)
                {
                    _dawnRayShafts[i] = CreateSoftSprite(Root.transform, $"DawnMoonrayShaft_{i}", Phase2VfxProceduralSprites.SoftColumn, 12 + i);
                }

                _dawnExitBeaconSr = CreateSoftSprite(Root.transform, "DawnExitBeaconGlow", Phase2VfxProceduralSprites.SoftGlow, 15);
            }

            public void UpdateFractureRays(Vector2 origin, float intensity01, float radiusScale, float seedShift)
            {
                if (Root == null) return;
                float a = Mathf.Clamp01(intensity01);
                for (int i = 0; i < FractureRayCount; i++)
                {
                    LineRenderer lr = _fractureRays[i];
                    if (lr == null) continue;
                    lr.enabled = a > 0.02f;
                    float angle = (i / (float)FractureRayCount) * Mathf.PI * 2f + 0.35f + seedShift * 0.28f;
                    Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Vector2 perp = new Vector2(-dir.y, dir.x);
                    float len = radiusScale * (0.82f + (i % 2) * 0.32f);

                    for (int k = 0; k < FractureRayPoints; k++)
                    {
                        float f = k / (float)(FractureRayPoints - 1);
                        float jag = (k == 0 || k == FractureRayPoints - 1) ? 0f : ((k % 2 == 0 ? 0.20f : -0.22f) * (i % 2 == 0 ? 1f : -1f));
                        Vector2 p = origin + dir * (len * f) + perp * jag;
                        _fractureBuf[k] = new Vector3(p.x, p.y, 0f);
                    }

                    lr.positionCount = FractureRayPoints;
                    lr.SetPositions(_fractureBuf);
                    lr.widthMultiplier = Mathf.Lerp(0.05f, 0.18f, a);
                    lr.startColor = new Color(CrownWhiteGold.r, CrownWhiteGold.g, CrownWhiteGold.b, 0.95f * a);
                    lr.endColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.0f);
                }
            }

            public void HideFractureRays()
            {
                for (int i = 0; i < _fractureRays.Length; i++)
                {
                    if (_fractureRays[i] != null) _fractureRays[i].enabled = false;
                }
            }

            public void UpdateDisintegrationColumn(Vector2 apexPos, float floorY, float progress)
            {
                if (Root == null) return;
                float p = Mathf.Clamp01(progress);
                float ease = 1f - Mathf.Pow(1f - p, 2.2f);
                float alpha = Mathf.Sin(p * Mathf.PI * 0.96f);

                float colHeight = Mathf.Lerp(5.5f, 12.5f, ease);
                float colCenterY = Mathf.Max(floorY + colHeight * 0.44f, apexPos.y + 1.8f);

                if (_disintOuterColumnSr != null)
                {
                    _disintOuterColumnSr.enabled = alpha > 0.02f;
                    _disintOuterColumnSr.transform.position = new Vector3(apexPos.x, colCenterY, 0f);
                    _disintOuterColumnSr.transform.localScale = new Vector3(Mathf.Lerp(4.2f, 2.2f, p), colHeight, 1f);
                    _disintOuterColumnSr.color = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.34f * alpha);
                }

                if (_disintInnerColumnSr != null)
                {
                    _disintInnerColumnSr.enabled = alpha > 0.02f;
                    _disintInnerColumnSr.transform.position = new Vector3(apexPos.x, colCenterY + 0.4f, 0f);
                    _disintInnerColumnSr.transform.localScale = new Vector3(Mathf.Lerp(1.9f, 0.85f, p), colHeight * 0.92f, 1f);
                    _disintInnerColumnSr.color = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, 0.44f * alpha);
                }

                if (_disintFloorGlowSr != null)
                {
                    _disintFloorGlowSr.enabled = alpha > 0.02f;
                    _disintFloorGlowSr.transform.position = new Vector3(apexPos.x, floorY + 0.25f, 0f);
                    _disintFloorGlowSr.transform.localScale = new Vector3(Mathf.Lerp(6.5f, 11.5f, ease), 2.2f, 1f);
                    _disintFloorGlowSr.color = new Color(CrownGold.r, CrownGold.g, CrownGold.b, 0.38f * alpha);
                }

                float ringA = (1f - p) * (1f - p);
                if (_shatterRingSr != null)
                {
                    _shatterRingSr.enabled = ringA > 0.02f;
                    float diam = Mathf.Lerp(1.6f, 10.2f, ease);
                    _shatterRingSr.transform.position = new Vector3(apexPos.x, apexPos.y, 0f);
                    _shatterRingSr.transform.localScale = new Vector3(diam, diam * 0.86f, 1f);
                    Color c = Color.Lerp(CrownTipGold, CrownCrimson, p * 0.78f);
                    c.a = 0.72f * ringA;
                    _shatterRingSr.color = c;
                }

                if (_shatterCoreGlowSr != null)
                {
                    _shatterCoreGlowSr.enabled = ringA > 0.02f;
                    float diam = Mathf.Lerp(2.4f, 6.2f, ease);
                    _shatterCoreGlowSr.transform.position = new Vector3(apexPos.x, apexPos.y, 0f);
                    _shatterCoreGlowSr.transform.localScale = new Vector3(diam, diam, 1f);
                    _shatterCoreGlowSr.color = new Color(CrownWhiteGold.r, CrownWhiteGold.g, CrownWhiteGold.b, 0.56f * ringA);
                }

                for (int i = 0; i < EmberStreakCount; i++)
                {
                    LineRenderer lr = _emberStreaks[i];
                    if (lr == null) continue;
                    lr.enabled = alpha > 0.02f;
                    float lane = ((i / (float)(EmberStreakCount - 1)) - 0.5f) * 2.4f;
                    float cycle = (p * 1.25f + (i % 5) * 0.14f) % 1f;
                    float yHead = apexPos.y - 1.0f + cycle * 6.5f;
                    float yTail = yHead - Mathf.Lerp(0.38f, 0.95f, cycle);
                    float sway = Mathf.Sin(cycle * 5.0f + i) * 0.20f;
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(apexPos.x + lane + sway, yTail, 0f));
                    lr.SetPosition(1, new Vector3(apexPos.x + lane * 0.72f + sway, yHead, 0f));
                    float a = Mathf.Sin(cycle * Mathf.PI) * alpha;
                    lr.startColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.22f * a);
                    lr.endColor = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, 0.92f * a);
                }
            }

            public void HideDisintegrationColumn()
            {
                if (_disintOuterColumnSr != null) _disintOuterColumnSr.enabled = false;
                if (_disintInnerColumnSr != null) _disintInnerColumnSr.enabled = false;
                if (_disintFloorGlowSr != null) _disintFloorGlowSr.enabled = false;
                if (_shatterRingSr != null) _shatterRingSr.enabled = false;
                if (_shatterCoreGlowSr != null) _shatterCoreGlowSr.enabled = false;
                for (int i = 0; i < _emberStreaks.Length; i++)
                {
                    if (_emberStreaks[i] != null) _emberStreaks[i].enabled = false;
                }
            }

            public void BeginStormCrownDrop(Vector2 startPos, Vector2 restPos)
            {
                if (Root == null) return;
                SetCrownActive(true);
                _crownRoot.position = new Vector3(startPos.x, startPos.y, 0f);
                _crownRoot.rotation = Quaternion.identity;
                _crownRoot.localScale = Vector3.one;
                _crownLeftHalf.localPosition = Vector3.zero;
                _crownRightHalf.localPosition = Vector3.zero;
                _crownLeftHalf.localRotation = Quaternion.identity;
                _crownRightHalf.localRotation = Quaternion.identity;
                ApplyCrownAlpha(1f, emberFlash: 0f);
            }

            public void UpdateStormCrownDrop(Vector2 startPos, Vector2 restPos, float floorY, float progress)
            {
                if (Root == null || _crownRoot == null) return;
                float p = Mathf.Clamp01(progress);

                // Phase 1 (0.00..0.32): Full 360-degree gravity tumble from altarApex -> FloorY + 0.30f (lands UPRIGHT!)
                // Phase 2 (0.32..0.56): Single crisp stone bounce + impact dust/sparks, settling upright-canted (-16 deg)
                // Phase 3 (0.56..0.78): Crack into two halves with golden fracture seam
                // Phase 4 (0.78..1.00): Dissolve to rising golden ash motes
                Vector2 crownPos = restPos;
                float rotDeg = -16f;
                float splitDist = 0f;
                float splitTiltDeg = 0f;
                float crownAlpha = 1f;
                float crownScale = 1f;
                float emberFlash = 0f;

                if (p < 0.32f)
                {
                    float u = p / 0.32f;
                    crownPos = new Vector2(
                        Mathf.Lerp(startPos.x, restPos.x, u),
                        Mathf.Lerp(startPos.y, restPos.y, u * u));
                    rotDeg = Mathf.Lerp(0f, -342f, u);
                    HideImpactSparks();
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                    if (_crownFloorGlowSr != null) _crownFloorGlowSr.enabled = false;
                }
                else if (p < 0.56f)
                {
                    float u = (p - 0.32f) / 0.24f;
                    float bounceY = 4f * u * (1f - u) * 0.62f;
                    crownPos = new Vector2(restPos.x + Mathf.Sin(u * Mathf.PI * 0.5f) * 0.12f, restPos.y + bounceY);
                    rotDeg = Mathf.Lerp(-342f, -376f, u); // settles at -16 deg upright canted!
                    emberFlash = (1f - u) * 0.28f;
                    UpdateCrownImpactSparks(new Vector2(restPos.x, floorY + 0.06f), u);
                    UpdateCrownFloorGlow(new Vector2(restPos.x, floorY + 0.10f), Mathf.Lerp(1.6f, 3.2f, u), (1f - u) * 0.56f);
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                }
                else if (p < 0.78f)
                {
                    float u = (p - 0.56f) / 0.22f;
                    float easeCrack = 1f - Mathf.Pow(1f - u, 2f);
                    crownPos = new Vector2(restPos.x + 0.12f, restPos.y);
                    rotDeg = -16f;
                    splitDist = Mathf.Lerp(0f, 0.28f, easeCrack);
                    splitTiltDeg = Mathf.Lerp(0f, 14f, easeCrack);
                    emberFlash = Mathf.Sin(u * Mathf.PI) * 0.45f;
                    HideImpactSparks();
                    UpdateCrownCrackSeam(crownPos, u);
                    UpdateCrownFloorGlow(new Vector2(crownPos.x, floorY + 0.10f), Mathf.Lerp(2.0f, 3.4f, u), Mathf.Sin(u * Mathf.PI) * 0.52f);
                }
                else
                {
                    float u = (p - 0.78f) / 0.22f;
                    crownPos = new Vector2(restPos.x + 0.12f, restPos.y);
                    rotDeg = -16f;
                    splitDist = Mathf.Lerp(0.28f, 0.42f, u);
                    splitTiltDeg = Mathf.Lerp(14f, 22f, u);
                    crownAlpha = (1f - u) * (1f - u);
                    crownScale = Mathf.Lerp(1f, 0.76f, u);
                    HideImpactSparks();
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                    UpdateCrownFloorGlow(new Vector2(crownPos.x, floorY + 0.10f), 2.8f, crownAlpha * 0.36f);
                    UpdateCrownAshMotes(crownPos, floorY, u);
                }

                _crownRoot.position = new Vector3(crownPos.x, crownPos.y, 0f);
                _crownRoot.rotation = Quaternion.Euler(0f, 0f, rotDeg);
                _crownRoot.localScale = new Vector3(crownScale, crownScale, 1f);
                _crownLeftHalf.localPosition = new Vector3(-splitDist, 0f, 0f);
                _crownRightHalf.localPosition = new Vector3(splitDist, 0f, 0f);
                _crownLeftHalf.localRotation = Quaternion.Euler(0f, 0f, splitTiltDeg);
                _crownRightHalf.localRotation = Quaternion.Euler(0f, 0f, -splitTiltDeg);
                ApplyCrownAlpha(crownAlpha, emberFlash);
            }

            public void HideStormCrownProp()
            {
                SetCrownActive(false);
                HideImpactSparks();
                if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                if (_crownFloorGlowSr != null) _crownFloorGlowSr.enabled = false;
                for (int i = 0; i < _emberStreaks.Length; i++)
                {
                    if (_emberStreaks[i] != null) _emberStreaks[i].enabled = false;
                }
            }

            public void UpdateDawnMoonrayBeam(Vector2 exitBasePos, float floorY, float widenProgress01, float alphaScale)
            {
                if (Root == null) return;
                float t = Mathf.Clamp01(widenProgress01);
                float baseAlpha = t * Mathf.Clamp01(alphaScale);
                bool show = baseAlpha > 0.01f;

                // 3 staggered feathered additive god-ray shafts (SoftColumn) descending at -18 deg toward unlocked DAExit
                float[] xOffsets = { -4.2f, -1.6f, 0.8f };
                float[] widths = { 2.8f, 3.8f, 2.4f };
                float[] alphas = { 0.20f, 0.26f, 0.18f };
                float[] angles = { -16f, -18f, -20f };

                for (int i = 0; i < DawnRayShaftCount; i++)
                {
                    SpriteRenderer sr = _dawnRayShafts[i];
                    if (sr == null) continue;
                    sr.enabled = show;
                    if (!show) continue;

                    float w = widths[i] * Mathf.Lerp(0.55f, 1.15f, t);
                    float h = 16.5f;
                    sr.transform.position = new Vector3(exitBasePos.x + xOffsets[i], floorY + 6.8f, 0f);
                    sr.transform.rotation = Quaternion.Euler(0f, 0f, angles[i]);
                    sr.transform.localScale = new Vector3(w, h, 1f);
                    Color rayColor = i == 2 ? DawnGoldRay : Color.Lerp(DawnMoonRay, DawnGoldRay, i * 0.25f);
                    rayColor.a = alphas[i] * baseAlpha;
                    sr.color = rayColor;
                }

                // Soft warm golden beacon halo framing the unlocked DAExit archway
                if (_dawnExitBeaconSr != null)
                {
                    _dawnExitBeaconSr.enabled = show;
                    if (show)
                    {
                        float haloSize = Mathf.Lerp(3.2f, 5.8f, t);
                        _dawnExitBeaconSr.transform.position = new Vector3(exitBasePos.x - 0.5f, floorY + 2.1f, 0f);
                        _dawnExitBeaconSr.transform.localScale = new Vector3(haloSize, haloSize * 0.92f, 1f);
                        _dawnExitBeaconSr.color = new Color(DawnGoldRay.r, DawnGoldRay.g, DawnGoldRay.b, 0.34f * baseAlpha);
                    }
                }
            }

            public void Dispose()
            {
                if (Root != null)
                {
                    DestroySafe(Root);
                    Root = null;
                }

                DestroySafe(_leftCrownMesh);
                DestroySafe(_rightCrownMesh);
                DestroySafe(_gemMesh);
                DestroySafe(_ownedSpriteMat);
            }

            private void SetCrownActive(bool active)
            {
                if (_crownLeftRenderer != null) _crownLeftRenderer.enabled = active;
                if (_crownRightRenderer != null) _crownRightRenderer.enabled = active;
                if (_crownGemRenderer != null) _crownGemRenderer.enabled = active;
                if (_crownLeftBacking != null) _crownLeftBacking.enabled = active;
                if (_crownRightBacking != null) _crownRightBacking.enabled = active;
                if (_crownLeftRim != null) _crownLeftRim.enabled = active;
                if (_crownRightRim != null) _crownRightRim.enabled = active;
            }

            private void ApplyCrownAlpha(float alpha01, float emberFlash)
            {
                float a = Mathf.Clamp01(alpha01);
                bool show = a > 0.02f;
                SetCrownActive(show);
                if (!show) return;

                for (int i = 0; i < _leftCrownBaseColors.Length; i++)
                {
                    Color c = Color.Lerp(_leftCrownBaseColors[i], CrownTipGold, emberFlash * 0.45f);
                    c.a = a;
                    _leftCrownColors[i] = c;
                }
                _leftCrownMesh.colors = _leftCrownColors;

                for (int i = 0; i < _rightCrownBaseColors.Length; i++)
                {
                    Color c = Color.Lerp(_rightCrownBaseColors[i], CrownTipGold, emberFlash * 0.45f);
                    c.a = a;
                    _rightCrownColors[i] = c;
                }
                _rightCrownMesh.colors = _rightCrownColors;

                // Blazing ruby-crimson Storm-Core jewel at crown center
                Color gemEdge = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, a);
                Color gemCore = Color.Lerp(new Color(1.0f, 0.36f, 0.24f, a), CrownTipGold, emberFlash * 0.55f);
                gemCore.a = a;
                _gemColors[0] = gemEdge;
                _gemColors[1] = gemCore;
                _gemColors[2] = gemCore;
                _gemColors[3] = gemEdge;
                _gemMesh.colors = _gemColors;

                Color backCol = new Color(CrownObsidianRim.r, CrownObsidianRim.g, CrownObsidianRim.b, 0.92f * a);
                if (_crownLeftBacking != null)
                {
                    _crownLeftBacking.startColor = backCol;
                    _crownLeftBacking.endColor = backCol;
                }

                if (_crownRightBacking != null)
                {
                    _crownRightBacking.startColor = backCol;
                    _crownRightBacking.endColor = backCol;
                }

                Color rimStart = Color.Lerp(CrownTipGold, CrownWhiteGold, emberFlash * 0.5f);
                Color rimEnd = Color.Lerp(CrownCrimson, CrownGold, 0.35f + emberFlash * 0.35f);
                rimStart.a = 0.98f * a;
                rimEnd.a = 0.92f * a;
                if (_crownLeftRim != null)
                {
                    _crownLeftRim.startColor = rimStart;
                    _crownLeftRim.endColor = rimEnd;
                }

                if (_crownRightRim != null)
                {
                    _crownRightRim.startColor = rimStart;
                    _crownRightRim.endColor = rimEnd;
                }
            }

            private void UpdateCrownImpactSparks(Vector2 floorPos, float u01)
            {
                float u = Mathf.Clamp01(u01);
                float ease = 1f - Mathf.Pow(1f - u, 2.5f);
                float alpha = (1f - u) * (1f - u);

                for (int i = 0; i < ImpactSparkCount; i++)
                {
                    LineRenderer lr = _impactSparks[i];
                    if (lr == null) continue;
                    lr.enabled = alpha > 0.02f;
                    bool isRight = (i & 1) == 0;
                    int tier = i / 2;
                    bool isDust = tier >= 2;
                    float dirX = isRight ? 1f : -1f;
                    float spreadX = (0.7f + tier * 0.55f) * ease * dirX;
                    float arcY = isDust
                        ? Mathf.Sin(u * Mathf.PI) * (0.28f + (tier - 2) * 0.14f)
                        : Mathf.Sin(u * Mathf.PI) * (0.75f + tier * 0.35f);
                    Vector2 head = floorPos + new Vector2(spreadX, arcY);
                    Vector2 tail = floorPos + new Vector2(spreadX * 0.58f, arcY * 0.55f);
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(tail.x, tail.y, 0f));
                    lr.SetPosition(1, new Vector3(head.x, head.y, 0f));
                    Color c = isDust ? StoneDustColor : CrownTipGold;
                    lr.startColor = new Color(c.r, c.g, c.b, c.a * alpha * 0.35f);
                    lr.endColor = new Color(c.r, c.g, c.b, c.a * alpha);
                }
            }

            private void HideImpactSparks()
            {
                for (int i = 0; i < _impactSparks.Length; i++)
                {
                    if (_impactSparks[i] != null) _impactSparks[i].enabled = false;
                }
            }

            private void UpdateCrownCrackSeam(Vector2 crownPos, float u01)
            {
                if (_crownCrackSeam == null) return;
                float a = Mathf.Sin(Mathf.Clamp01(u01) * Mathf.PI);
                _crownCrackSeam.enabled = a > 0.02f;
                _crownCrackSeam.positionCount = 4;
                _crownCrackSeam.SetPosition(0, new Vector3(crownPos.x, crownPos.y - 0.30f, 0f));
                _crownCrackSeam.SetPosition(1, new Vector3(crownPos.x + 0.07f, crownPos.y + 0.06f, 0f));
                _crownCrackSeam.SetPosition(2, new Vector3(crownPos.x - 0.06f, crownPos.y + 0.42f, 0f));
                _crownCrackSeam.SetPosition(3, new Vector3(crownPos.x + 0.02f, crownPos.y + 0.85f, 0f));
                _crownCrackSeam.startColor = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, a);
                _crownCrackSeam.endColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.35f * a);
            }

            private void UpdateCrownFloorGlow(Vector2 floorPos, float width, float alpha)
            {
                if (_crownFloorGlowSr == null) return;
                float a = Mathf.Clamp01(alpha);
                _crownFloorGlowSr.enabled = a > 0.02f;
                _crownFloorGlowSr.transform.position = new Vector3(floorPos.x, floorPos.y, 0f);
                _crownFloorGlowSr.transform.localScale = new Vector3(width, width * 0.28f, 1f);
                _crownFloorGlowSr.color = new Color(CrownGold.r, CrownGold.g, CrownGold.b, a);
            }

            private void UpdateCrownAshMotes(Vector2 crownPos, float floorY, float u01)
            {
                float u = Mathf.Clamp01(u01);
                float alpha = Mathf.Sin(u * Mathf.PI);
                for (int i = 0; i < EmberStreakCount; i++)
                {
                    LineRenderer lr = _emberStreaks[i];
                    if (lr == null) continue;
                    lr.enabled = alpha > 0.02f;
                    float spread = ((i / (float)(EmberStreakCount - 1)) - 0.5f) * 1.45f;
                    float rise = u * (1.2f + (i % 4) * 0.35f);
                    float drift = Mathf.Sin(u * 4.5f + i) * 0.16f;
                    float yHead = Mathf.Max(floorY + 0.08f, crownPos.y + rise);
                    float yTail = Mathf.Max(floorY + 0.05f, yHead - 0.24f);
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(crownPos.x + spread + drift, yTail, 0f));
                    lr.SetPosition(1, new Vector3(crownPos.x + spread + drift * 1.2f, yHead, 0f));
                    lr.startColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.25f * alpha);
                    lr.endColor = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, 0.90f * alpha);
                }
            }

            private SpriteRenderer CreateSoftSprite(Transform parent, string name, Sprite sprite, int sortingOrder)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.sharedMaterial = _lineMat;
                sr.sortingLayerName = "VFX";
                sr.sortingOrder = sortingOrder;
                sr.enabled = false;
                return sr;
            }

            private LineRenderer CreateLine(
                Transform parent,
                string name,
                int sortingOrder,
                float startWidth,
                float endWidth,
                bool loop,
                bool worldSpace,
                bool useSpriteMat = false)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = worldSpace;
                lr.loop = loop;
                lr.numCapVertices = 2;
                lr.numCornerVertices = 2;
                lr.startWidth = startWidth;
                lr.endWidth = endWidth;
                lr.sortingLayerName = "VFX";
                lr.sortingOrder = sortingOrder;
                lr.sharedMaterial = useSpriteMat && _ownedSpriteMat != null ? _ownedSpriteMat : _lineMat;
                lr.enabled = false;
                return lr;
            }

            private void ConfigureCrownHalfRim(LineRenderer lr, bool isRight, bool useSpriteMat = false)
            {
                if (lr == null) return;
                lr.sharedMaterial = useSpriteMat && _ownedSpriteMat != null ? _ownedSpriteMat : _lineMat;
                float s = isRight ? 1f : -1f;
                Vector3[] pts =
                {
                    new Vector3(0f, -0.26f, 0f),
                    new Vector3(s * 0.66f, -0.26f, 0f),
                    new Vector3(s * 0.78f, 0.36f, 0f),
                    new Vector3(s * 0.48f, 0.04f, 0f),
                    new Vector3(s * 0.36f, 0.56f, 0f),
                    new Vector3(s * 0.14f, 0.12f, 0f),
                    new Vector3(0f, 0.72f, 0f)
                };
                lr.positionCount = pts.Length;
                lr.SetPositions(pts);
            }

            private static Mesh BuildCrownHalfMesh(bool isRight, out Color[] baseColors)
            {
                float s = isRight ? 1f : -1f;
                var verts = new[]
                {
                    new Vector3(0f, -0.26f, 0f),       // 0 bottom center
                    new Vector3(s * 0.66f, -0.26f, 0f),// 1 bottom outer
                    new Vector3(s * 0.60f, 0.06f, 0f), // 2 mid outer
                    new Vector3(s * 0.78f, 0.36f, 0f), // 3 outer prong tip
                    new Vector3(s * 0.48f, 0.04f, 0f), // 4 valley 1
                    new Vector3(s * 0.36f, 0.56f, 0f), // 5 mid prong tip
                    new Vector3(s * 0.14f, 0.12f, 0f), // 6 valley 2
                    new Vector3(0f, 0.72f, 0f),        // 7 center crown spire tip
                    new Vector3(0f, 0.06f, 0f)         // 8 inner band center
                };

                // Rich forged crimson-iron base -> deep burnished metallic gold -> molten gold prong tips
                baseColors = new[]
                {
                    CrownIronCore,
                    CrownIronCore,
                    CrownDeepGold,
                    CrownTipGold,
                    CrownDeepGold,
                    CrownTipGold,
                    CrownGold,
                    CrownTipGold,
                    CrownGold
                };

                int[] tris = isRight
                    ? new[]
                    {
                        0, 8, 2,
                        0, 2, 1,
                        2, 4, 3,
                        8, 4, 2,
                        8, 6, 4,
                        4, 6, 5,
                        8, 7, 6
                    }
                    : new[]
                    {
                        0, 2, 8,
                        0, 1, 2,
                        2, 3, 4,
                        8, 2, 4,
                        8, 4, 6,
                        4, 5, 6,
                        8, 6, 7
                    };

                var mesh = new Mesh { name = isRight ? "StormCrownRightMesh" : "StormCrownLeftMesh" };
                mesh.vertices = verts;
                mesh.triangles = tris;
                mesh.colors = baseColors;
                mesh.RecalculateBounds();
                return mesh;
            }

            private static Mesh BuildDiamondMesh(float halfW, float halfH)
            {
                var mesh = new Mesh { name = "StormCrownGemMesh" };
                mesh.vertices = new[]
                {
                    new Vector3(0f, -halfH, 0f),
                    new Vector3(halfW, 0f, 0f),
                    new Vector3(0f, halfH, 0f),
                    new Vector3(-halfW, 0f, 0f)
                };
                mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                mesh.colors = new[] { CrownCrimson, CrownTipGold, CrownTipGold, CrownCrimson };
                mesh.RecalculateBounds();
                return mesh;
            }

            private static MeshRenderer CreateMeshChild(Transform parent, string name, Mesh mesh, Material mat, int sortingOrder)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                return AttachMeshRenderer(go, mesh, mat, sortingOrder);
            }

            private static MeshRenderer AttachMeshRenderer(GameObject go, Mesh mesh, Material mat, int sortingOrder)
            {
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingLayerName = "VFX";
                mr.sortingOrder = sortingOrder;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return mr;
            }

            private static void DestroySafe(UnityEngine.Object obj)
            {
                if (obj == null) return;
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(obj);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(obj);
                }
            }
        }
    }
}
