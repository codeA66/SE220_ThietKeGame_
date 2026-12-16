using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Sequence F (7.00s unscaled): True Final Disintegration & Moonbreak Dawn finale.
    /// Beat timing: F1=0.65s, F2=1.45s, F3=1.15s, F4=1.25s (crown floor impact at progress 0.32 -> t=3.65s;
    /// 4.15-4.50s = 0.35s Ma stillness), F5=1.40s (dawn ambience + TrueVictorySfx + DAExit unlock), F6=1.10s.
    /// Drives Boss acting under AnimatorUpdateMode.UnscaledTime (pause-safe), renders pixel Storm-Crown prop via
    /// SpriteRenderer + CrownDissolveMaterial using serialized URP2D materials and crisp point-sampled pixel assets,
    /// fades storm out cleanly by t=3.15s, restores calm dawn ambience at F5, and guards dead-player HUD/control.
    /// </summary>
    public sealed class Phase2TrueDefeatSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;

        private const float SyncStepFallbackSeconds = 0.05f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float CrownRestHeightOffsetY = 0.04f;
        private const float F3FlashDurationSeconds = 0.24f;
        private const float F3FlashAlpha = 0.42f;
        private const float CrownImpactProgress = 0.32f;   // 3.25 + 0.32 * 1.25 = 3.65s exact!
        private const float CrownCrackProgress = 0.56f;    // 3.95s
        private const float CrownVanishProgress = 0.72f;   // 4.15s -> 4.15..4.50s = 0.35s Ma stillness

        private static readonly int DissolveAmountPropertyId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int VerticalBiasPropertyId = Shader.PropertyToID("_VerticalBias");

        private static readonly Color DawnFlashColor = new Color32(255, 224, 172, 255);
        private static readonly Color EclipseStartSkyTint = new Color32(255, 84, 88, 255);
        private static readonly Color EclipseStartSkyWash = new Color32(54, 16, 28, 224);       // #36101C
        private static readonly Color EclipseStartFog = new Color32(214, 86, 80, 224);
        private static readonly Color EclipseStartGlobal = new Color32(230, 146, 142, 255);
        private static readonly Color EclipseStartBrazier = new Color32(255, 136, 42, 255);
        private static readonly Color EclipseStartMoonRay = new Color32(255, 154, 114, 255);
        private static readonly Color EclipseStartParallaxMid = new Color32(208, 94, 100, 255);
        private static readonly Color EclipseStartGroundMist = new Color32(224, 108, 98, 235);

        // Pure ShatterWarm #4A1C26 crimson-amber ember wash (zero pea-green!)
        private static readonly Color ShatterWarmSkyTint = new Color32(228, 96, 108, 255);
        private static readonly Color ShatterWarmSkyWash = new Color32(74, 28, 38, 224);        // #4A1C26
        private static readonly Color ShatterWarmFog = new Color32(188, 76, 92, 195);
        private static readonly Color ShatterWarmGlobal = new Color32(236, 178, 154, 255);
        private static readonly Color ShatterWarmBrazier = new Color32(255, 178, 86, 255);
        private static readonly Color ShatterWarmMoonRay = new Color32(255, 198, 138, 255);
        private static readonly Color ShatterWarmParallaxMid = new Color32(196, 118, 124, 255);
        private static readonly Color ShatterWarmGroundMist = new Color32(214, 128, 126, 215);

        // Moonbreak Dawn #1D2E42 with bright DAExit focal clarity (focal >= 0.34, crushed_shadow <= 55%)
        private static readonly Color DawnSkyTint = new Color32(154, 144, 236, 255);
        private static readonly Color DawnSkyWash = new Color32(29, 46, 66, 224);               // #1D2E42
        private static readonly Color DawnFog = new Color32(124, 110, 214, 136);
        private static readonly Color DawnGlobal = new Color32(198, 220, 246, 255);             // #C6DCF6
        private static readonly Color DawnBrazier = new Color32(236, 190, 122, 255);
        private static readonly Color DawnMoonRay = new Color32(214, 238, 255, 255);
        private static readonly Color DawnGoldRay = new Color32(255, 232, 176, 255);            // #FFE8B0
        private static readonly Color DawnParallaxMidTint = new Color32(186, 206, 240, 255);
        private static readonly Color DawnGroundMistTint = new Color32(176, 206, 240, 190);

        private static readonly Color CrownWhiteGold = new Color32(255, 246, 214, 255);
        private static readonly Color CrownTipGold = new Color32(255, 209, 102, 255);
        private static readonly Color CrownGold = new Color32(217, 167, 74, 255);
        private static readonly Color CrownCrimson = new Color32(209, 47, 63, 255);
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
            public VfxSpawner VfxSpawner;
            public AudioSource SfxSource;
            public AudioSource VoSource;
            public Action<AudioClip, string, string> PlayVo;
            public Action UnlockTrueVictoryExit;
            public Action<bool> StopCutsceneAudioAndVo;
            public Action ClearStrayProjectiles;
            public Action<float, float> SetStormAmbienceLevel;
            public Action<float> FadeOutStormAmbience;
            public Action<float> RestoreCalmDawnAmbience;
            public Func<bool> CanRestorePlayerHudAndControl;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
        }

        private float _skipHoldElapsed;
        private TrueDefeatRuntimeFx _runtimeFx;
        private Animator _unscaledBossAnimator;
        private float _savedBossAnimSpeed = 1f;
        private bool _animatorPausedForMenu;

        public bool WasSkipped { get; private set; }
        public bool CompletedSuccessfully { get; private set; }
        public bool PlayedWinJingle { get; private set; }
        public bool AppliedSnap { get; private set; }
        public bool SpawnedStormCrownProp { get; private set; }
        public bool StormCrownImpactedFloor { get; private set; }
        public bool StormCrownCracked { get; private set; }
        public bool CrownDropSfxPlayed { get; private set; }
        public bool RestoredDawnAmbience { get; private set; }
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
            CrownDropSfxPlayed = false;
            RestoredDawnAmbience = false;
            CleanupRuntimeFx();
            RestoreBossAnimator();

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
                settings.ClearStrayProjectiles?.Invoke();
                settings.Player?.EnterTransitionLock();
                settings.Player?.ClearCutscenePose();
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);

                EnableUnscaledBossAnimator(settings);

                if (settings.BossHealthBarHud != null)
                {
                    settings.BossHealthBarHud.SetVisible(false, immediate: false);
                }

                // F1 (0.00-0.65s): Boss "p2_stun", storm lowers 0.40 -> 0.14, crystal fracture SFX + caption, core fracture pulses
                settings.Phase2Controller?.Context?.Animator?.PlayState("p2_stun", 1f);
                settings.SetStormAmbienceLevel?.Invoke(0.14f, 0.55f);
                if (settings.Phase2Data != null && settings.Phase2Data.Audio.ShardShatterSfx != null)
                {
                    PlaySfx(settings, settings.Phase2Data.Audio.ShardShatterSfx, 0.72f, "sfx_boss2_core_fracture", "[Lõi Nhật Thực nứt vỡ]");
                }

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
                        Light2D coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                        if (coreLight != null)
                        {
                            coreLight.enabled = true;
                            coreLight.intensity = Mathf.Lerp(1.5f, 2.6f, pulse);
                        }
                    });

                // F2 (0.65-2.10s, 1.45s): Boss "p2_ult_conduct", drift to (0, 4.60), FinalDeathVo (1.35s, ends 100ms before F3)
                if (!WasSkipped)
                {
                    settings.Phase2Controller?.Context?.Animator?.PlayState("p2_ult_conduct", 1f);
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

                            float swell = 0.45f + 0.55f * Mathf.Clamp01(progress) * (0.75f + 0.25f * Mathf.Sin(progress * 12.5f));
                            _runtimeFx?.UpdateFractureRays(pos, swell, radiusScale: Mathf.Lerp(1.6f, 3.1f, eased), seedShift: progress > 0.5f ? 2f : 1f);
                            Light2D coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                            if (coreLight != null)
                            {
                                coreLight.enabled = true;
                                coreLight.intensity = Mathf.Lerp(1.8f, 2.8f, eased);
                            }
                        });
                }

                _runtimeFx?.HideFractureRays();

                // F3 (2.10-3.25s, 1.15s): Boss "p2_true_defeat" (1.15s exact), bottom-up dissolve (0 corpse), EclipseShatterSfx + caption,
                // soft flash a=0.42 / 0.24s, FadeOutStormAmbience(1.05s) (0 by 3.15s), pure ShatterWarm #4A1C26
                if (!WasSkipped)
                {
                    settings.Phase2Controller?.Context?.Animator?.PlayState("p2_true_defeat", 1f);
                    settings.FadeOutStormAmbience?.Invoke(1.05f);
                    settings.HitStop?.Slow(0.95f, 0.35f);
                    settings.CameraFollow?.Punch(Vector2.up, 0.36f, 0.28f);
                    settings.CameraFollow?.Shake(0.46f, 0.45f);
                    settings.ScreenFlashOverlay?.TryPulse(DawnFlashColor, F3FlashDurationSeconds, F3FlashAlpha);

                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.EclipseShatterSfx, 0.95f, "sfx_boss2_eclipse_shatter", "[Nhật Thực vỡ tan]", AudioPriority.Critical);
                        SpawnPixelVfx(settings, settings.Phase2Data.Vfx.TrueShatterVfx, altarApex, 1.35f);
                        SpawnPixelVfx(settings, settings.Phase2Data.Vfx.DissolveAshVfx, altarApex, 1.20f);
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
                            Light2D coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                            if (coreLight != null) coreLight.intensity = 2.6f * decay;
                            Light2D rimLight = settings.Phase2Controller?.Context?.BossRimLight;
                            if (rimLight != null) rimLight.intensity = 1.65f * decay;
                        });

                    _runtimeFx?.HideDisintegrationColumn();
                    HideBossCompletely(settings);
                }

                // F4 (3.25-4.50s, 1.25s): Pixel Storm-Crown SpriteRenderer (48x48 @ 32 PPU = 1.50u) tumbles to FloorY;
                // CrownDropSfx fires STRICTLY on floor impact at progress >= 0.32f (t=3.65s, 0ms sync);
                // dissolves completely by progress 0.72f (t=4.15s) leaving 4.15-4.50s = 0.35s Ma stillness!
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(centerX, floorY + 1.45f), 0.45f, baseOrtho * 0.85f);

                    SpawnedStormCrownProp = true;
                    Vector2 crownRestPos = new Vector2(centerX, floorY + CrownRestHeightOffsetY);
                    _runtimeFx?.BeginStormCrownDrop(altarApex, crownRestPos);

                    await WaitSkippableAsync(
                        settings,
                        1.25f,
                        ct,
                        progress =>
                        {
                            if (!StormCrownImpactedFloor && progress >= CrownImpactProgress)
                            {
                                StormCrownImpactedFloor = true;
                                CrownDropSfxPlayed = true;
                                settings.CameraFollow?.Punch(Vector2.down, 0.14f, 0.18f);
                                if (settings.Phase2Data != null)
                                {
                                    PlaySfx(settings, settings.Phase2Data.Audio.CrownDropSfx, 0.85f, "sfx_boss2_crown_drop", "[Vương miện rơi vỡ]");
                                    SpawnPixelVfx(settings, settings.Phase2Data.Vfx.LightningSparksVfx, crownRestPos + new Vector2(0f, 0.15f), 0.90f);
                                }
                            }

                            if (!StormCrownCracked && progress >= CrownCrackProgress)
                            {
                                StormCrownCracked = true;
                            }

                            ApplyShatterToDawnAtmosphere(settings.SkyRig, progress * 0.35f);
                            _runtimeFx?.UpdateStormCrownDrop(altarApex, crownRestPos, floorY, progress);
                        });

                    _runtimeFx?.HideStormCrownProp();
                }

                // F5 (4.50-5.90s, 1.40s): RestoreCalmDawnAmbience(1.40f) + TrueVictorySfx + caption + unlock DAExit + Hero faces +1 + crisp Dawn & ExitRay
                if (!WasSkipped)
                {
                    RestoreDawnAmbienceOnce(settings, 1.40f);
                    settings.Player?.Context?.Face(1);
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

                // F6 (5.90-7.00s, 1.10s): Letterbox retract + smooth camera return to Hero + gentle moonray fade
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
                RestoreBossAnimator();
                CleanupRuntimeFx();
                HideBossCompletely(settings);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
                settings.Player?.ClearCutscenePose();

                bool snapImmediately = WasSkipped || canceled || ct.IsCancellationRequested || settings.WaitUnscaled != null;
                if (snapImmediately)
                {
                    settings.Letterbox?.ResetImmediate();
                    settings.CameraFollow?.SetCombatOrthoMultiplier(1f, 0f);
                    settings.CameraFollow?.EndFocusOverride(0f);
                    settings.CameraFollow?.SnapToTarget();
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
                    settings.Player != null && canRestore)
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
            RestoreBossAnimator();
            CleanupRuntimeFx();
            settings.StopCutsceneAudioAndVo?.Invoke(true);
            settings.ClearStrayProjectiles?.Invoke();
            settings.Phase2Controller?.Context?.Pools?.ReturnAllToPool();
            settings.Phase2Controller?.Context?.SetUltiDarknessAlpha(0f);
            HideBossCompletely(settings);

            settings.Player?.ClearCutscenePose();
            settings.Player?.Context?.Face(1);

            settings.LeftArenaWall?.Open();
            settings.RightArenaWall?.Open();
            ApplyDawnAtmosphere(settings.SkyRig, 1f);
            RestoreDawnAmbienceOnce(settings, 0.35f);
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

        private void RestoreDawnAmbienceOnce(Settings settings, float durationSeconds)
        {
            if (RestoredDawnAmbience)
            {
                return;
            }

            RestoredDawnAmbience = true;
            settings.RestoreCalmDawnAmbience?.Invoke(Mathf.Max(0f, durationSeconds));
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
                PlaySfx(
                    settings,
                    settings.Phase2Data.Audio.TrueVictorySfx,
                    0.90f,
                    "sfx_boss2_true_victory",
                    "[Bình minh khai quang — Chiến thắng]",
                    AudioPriority.Critical);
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

        private void EnableUnscaledBossAnimator(Settings settings)
        {
            _unscaledBossAnimator = settings?.Phase2Controller?.Context?.Animator?.Animator;
            _animatorPausedForMenu = false;
            if (_unscaledBossAnimator != null)
            {
                _savedBossAnimSpeed = _unscaledBossAnimator.speed > 0f ? _unscaledBossAnimator.speed : 1f;
                _unscaledBossAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }
        }

        private void SyncBossAnimatorPauseState(bool menuPaused)
        {
            if (_unscaledBossAnimator == null)
            {
                return;
            }

            if (menuPaused && !_animatorPausedForMenu)
            {
                _animatorPausedForMenu = true;
                if (_unscaledBossAnimator.speed > 0f) _savedBossAnimSpeed = _unscaledBossAnimator.speed;
                _unscaledBossAnimator.speed = 0f;
            }
            else if (!menuPaused && _animatorPausedForMenu)
            {
                _animatorPausedForMenu = false;
                _unscaledBossAnimator.speed = _savedBossAnimSpeed > 0f ? _savedBossAnimSpeed : 1f;
            }
        }

        private void RestoreBossAnimator()
        {
            if (_unscaledBossAnimator != null)
            {
                _unscaledBossAnimator.updateMode = AnimatorUpdateMode.Normal;
                _unscaledBossAnimator.speed = 1f;
            }

            _unscaledBossAnimator = null;
            _animatorPausedForMenu = false;
            _savedBossAnimSpeed = 1f;
        }

        private static void SpawnPixelVfx(Settings settings, VfxDefinition def, Vector2 pos, float scale)
        {
            if (def == null)
            {
                return;
            }

            VfxSpawner spawner = settings.VfxSpawner != null
                ? settings.VfxSpawner
                : settings.Phase2Controller?.Context?.Vfx;
            if (spawner == null)
            {
                return;
            }

            PooledVfx handle = spawner.PlayHandle(def, pos, flipX: false, scale: scale);
            handle?.SetUnscaledTime(true);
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
                bool menuPaused = BossUnscaledWait.IsMenuPaused(settings.HitStop);
                SyncBossAnimatorPauseState(menuPaused);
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

        private static void PlaySfx(
            Settings settings,
            AudioClip clip,
            float volume,
            string captionKey = null,
            string captionText = null,
            AudioPriority priority = AudioPriority.High)
        {
            if (clip != null && settings.SfxSource != null && settings.SfxSource.isActiveAndEnabled)
            {
                settings.SfxSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            }

            if (!string.IsNullOrEmpty(captionKey) && !string.IsNullOrEmpty(captionText))
            {
                AudioSettingsService.EmitCaption(captionKey, captionText, AudioBus.SfxGameplay, priority);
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
                Mathf.Lerp(0.72f, 0.78f, t),
                Color.Lerp(EclipseStartBrazier, ShatterWarmBrazier, t),
                Mathf.Lerp(0.38f, 0.56f, t),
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
                Mathf.Lerp(0.74f, 0.72f, t),
                Color.Lerp(ShatterWarmBrazier, DawnBrazier, t),
                Mathf.Lerp(0.54f, 0.85f, t),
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
                Mathf.Lerp(0.70f, 0.74f, t),
                Color.Lerp(ShatterWarmBrazier, DawnBrazier, t),
                Mathf.Lerp(0.56f, 0.90f, t),
                Color.Lerp(ShatterWarmMoonRay, DawnMoonRay, t),
                Color.Lerp(ShatterWarmParallaxMid, DawnParallaxMidTint, t),
                Color.Lerp(ShatterWarmGroundMist, DawnGroundMistTint, t),
                suppressPhase1BurstFx: true);
        }

        private TrueDefeatRuntimeFx CreateRuntimeFx(Settings settings)
        {
            Material sharedAddMat = settings.Phase2Data?.Vfx?.AdditiveMaterial;
            if (sharedAddMat == null &&
                settings.Phase2Controller?.Context?.DefeatLightningFx != null &&
                settings.Phase2Controller.Context.DefeatLightningFx.PrimaryBolt != null)
            {
                sharedAddMat = settings.Phase2Controller.Context.DefeatLightningFx.PrimaryBolt.sharedMaterial;
            }

            Material fxAlphaMat = settings.Phase2Data?.Vfx?.FxAlphaMaterial;
            Material crownDissolveMat = settings.Phase2Data?.Vfx?.CrownDissolveMaterial;
            Sprite[] crownFrames = settings.Phase2Data != null ? settings.Phase2Data.Vfx.CrownPropFrames : Array.Empty<Sprite>();
            return new TrueDefeatRuntimeFx(sharedAddMat, fxAlphaMat, crownDissolveMat, crownFrames);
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
            private const int ShatterRingSegments = 24;
            private static readonly float[] DawnRayXOffsets = { -4.4f, -1.8f, 0.5f };
            private static readonly float[] DawnRayTopWidths = { 1.8f, 2.5f, 1.6f };
            private static readonly float[] DawnRayBotWidths = { 3.2f, 4.4f, 2.8f };
            private static readonly float[] DawnRayAlphas = { 0.24f, 0.34f, 0.24f };

            private readonly Material _lineMat;
            private readonly Material _crownMat;
            private readonly Sprite[] _crownFrames;
            private readonly MaterialPropertyBlock _crownMpb = new MaterialPropertyBlock();

            private readonly LineRenderer[] _fractureRays = new LineRenderer[FractureRayCount];
            private readonly Vector3[] _fractureBuf = new Vector3[FractureRayPoints];

            private readonly LineRenderer _disintColumnLine;
            private readonly LineRenderer _shatterRingLine;
            private readonly Vector3[] _ringBuf = new Vector3[ShatterRingSegments];
            private readonly LineRenderer[] _emberStreaks = new LineRenderer[EmberStreakCount];

            // Pixel Storm-Crown prop rendered strictly via SpriteRenderer + CrownPropFrames (48x48 @ 32 PPU = 1.50u BottomCenter) + CrownDissolveMaterial
            private readonly Transform _crownRoot;
            private readonly SpriteRenderer _crownSpriteRenderer;
            private readonly LineRenderer _crownCrackSeam;
            private readonly LineRenderer[] _impactSparks = new LineRenderer[ImpactSparkCount];

            // Crisp Dawn ExitRay shafts + warm DAExit point Light2D beacon
            private readonly LineRenderer[] _dawnRayShafts = new LineRenderer[DawnRayShaftCount];
            private readonly Light2D _dawnExitLight;

            public GameObject Root { get; private set; }

            public TrueDefeatRuntimeFx(
                Material sharedAddMat,
                Material fxAlphaMat,
                Material crownDissolveMat,
                Sprite[] crownFrames)
            {
                Root = new GameObject("__Phase2TrueDefeatRuntimeFx");
                _crownFrames = crownFrames ?? Array.Empty<Sprite>();
                _lineMat = sharedAddMat != null ? sharedAddMat : fxAlphaMat;
                _crownMat = crownDissolveMat != null ? crownDissolveMat : (fxAlphaMat != null ? fxAlphaMat : _lineMat);

                for (int i = 0; i < FractureRayCount; i++)
                {
                    _fractureRays[i] = CreateLine(Root.transform, $"CoreFractureRay_{i}", 37, 0.14f, 0.02f, loop: false);
                }

                _disintColumnLine = CreateLine(Root.transform, "DisintegrationColumn", 34, 1.85f, 0.95f, loop: false);
                _shatterRingLine = CreateLine(Root.transform, "ShatterShockRing", 38, 0.16f, 0.16f, loop: true);

                for (int i = 0; i < EmberStreakCount; i++)
                {
                    _emberStreaks[i] = CreateLine(Root.transform, $"AshEmberStreak_{i}", 36, 0.065f, 0.014f, loop: false);
                }

                var crownGo = new GameObject("StormCrownPixelProp");
                crownGo.transform.SetParent(Root.transform, false);
                _crownRoot = crownGo.transform;
                _crownSpriteRenderer = crownGo.AddComponent<SpriteRenderer>();
                _crownSpriteRenderer.sortingLayerName = "VFX";
                _crownSpriteRenderer.sortingOrder = 39;
                if (_crownMat != null)
                {
                    _crownSpriteRenderer.sharedMaterial = _crownMat;
                }

                if (_crownFrames.Length > 0 && _crownFrames[0] != null)
                {
                    _crownSpriteRenderer.sprite = _crownFrames[0];
                }

                _crownSpriteRenderer.enabled = false;

                _crownCrackSeam = CreateLine(Root.transform, "CrownCrackSeam", 41, 0.10f, 0.03f, loop: false);
                for (int i = 0; i < ImpactSparkCount; i++)
                {
                    _impactSparks[i] = CreateLine(Root.transform, $"CrownImpactSpark_{i}", 37, 0.10f, 0.02f, loop: false);
                }

                for (int i = 0; i < DawnRayShaftCount; i++)
                {
                    _dawnRayShafts[i] = CreateLine(Root.transform, $"DawnExitRayShaft_{i}", 12 + i, 2.2f, 3.6f, loop: false);
                }

                var exitLightGo = new GameObject("DawnExitBeaconLight");
                exitLightGo.transform.SetParent(Root.transform, false);
                _dawnExitLight = exitLightGo.AddComponent<Light2D>();
                _dawnExitLight.lightType = Light2D.LightType.Point;
                _dawnExitLight.color = DawnGoldRay;
                _dawnExitLight.intensity = 0f;
                _dawnExitLight.pointLightInnerRadius = 2.2f;
                _dawnExitLight.pointLightOuterRadius = 8.5f;
                _dawnExitLight.enabled = false;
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

                if (_disintColumnLine != null)
                {
                    _disintColumnLine.enabled = alpha > 0.02f;
                    if (_disintColumnLine.enabled)
                    {
                        float colTop = apexPos.y + Mathf.Lerp(3.5f, 9.5f, ease);
                        _disintColumnLine.positionCount = 2;
                        _disintColumnLine.SetPosition(0, new Vector3(apexPos.x, floorY + 0.15f, 0f));
                        _disintColumnLine.SetPosition(1, new Vector3(apexPos.x, colTop, 0f));
                        _disintColumnLine.startWidth = Mathf.Lerp(2.4f, 1.1f, p);
                        _disintColumnLine.endWidth = Mathf.Lerp(1.2f, 0.45f, p);
                        _disintColumnLine.startColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.44f * alpha);
                        _disintColumnLine.endColor = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, 0.06f * alpha);
                    }
                }

                float ringA = (1f - p) * (1f - p);
                if (_shatterRingLine != null)
                {
                    _shatterRingLine.enabled = ringA > 0.02f;
                    if (_shatterRingLine.enabled)
                    {
                        float rx = Mathf.Lerp(0.8f, 5.1f, ease);
                        float ry = rx * 0.86f;
                        for (int i = 0; i < ShatterRingSegments; i++)
                        {
                            float angle = (i / (float)ShatterRingSegments) * Mathf.PI * 2f;
                            _ringBuf[i] = new Vector3(apexPos.x + Mathf.Cos(angle) * rx, apexPos.y + Mathf.Sin(angle) * ry, 0f);
                        }

                        _shatterRingLine.positionCount = ShatterRingSegments;
                        _shatterRingLine.SetPositions(_ringBuf);
                        Color c = Color.Lerp(CrownTipGold, CrownCrimson, p * 0.78f);
                        c.a = 0.78f * ringA;
                        _shatterRingLine.startColor = c;
                        _shatterRingLine.endColor = c;
                    }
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
                if (_disintColumnLine != null) _disintColumnLine.enabled = false;
                if (_shatterRingLine != null) _shatterRingLine.enabled = false;
                for (int i = 0; i < _emberStreaks.Length; i++)
                {
                    if (_emberStreaks[i] != null) _emberStreaks[i].enabled = false;
                }
            }

            public void BeginStormCrownDrop(Vector2 startPos, Vector2 restPos)
            {
                if (Root == null || _crownRoot == null || _crownSpriteRenderer == null) return;
                _crownRoot.position = new Vector3(startPos.x, startPos.y, 0f);
                _crownRoot.rotation = Quaternion.identity;
                _crownRoot.localScale = Vector3.one;
                SetCrownFrame(0);
                ApplyCrownDissolve(0f, 1f);
                _crownSpriteRenderer.enabled = true;
            }

            public void UpdateStormCrownDrop(Vector2 startPos, Vector2 restPos, float floorY, float progress)
            {
                if (Root == null || _crownRoot == null || _crownSpriteRenderer == null) return;
                float p = Mathf.Clamp01(progress);

                // 0.00..0.32 (t=3.25..3.65s): Gravity tumble to FloorY, frame 0 (intact)
                // 0.32..0.56 (t=3.65..3.95s): Floor impact bounce + sparks, frame 1
                // 0.56..0.72 (t=3.95..4.15s): Crack (frame 2 -> 3) & dissolve _DissolveAmount 0 -> 1
                // 0.72..1.00 (t=4.15..4.50s): 0.35s Ma stillness — crown vanished, zero FX!
                if (p >= CrownVanishProgress)
                {
                    HideStormCrownProp();
                    return;
                }

                Vector2 crownPos = restPos;
                float rotDeg = -14f;
                float dissolve = 0f;
                float alpha = 1f;
                int frameIndex = 0;

                if (p < CrownImpactProgress)
                {
                    float u = p / CrownImpactProgress;
                    crownPos = new Vector2(
                        Mathf.Lerp(startPos.x, restPos.x, u),
                        Mathf.Lerp(startPos.y, restPos.y, u * u));
                    rotDeg = Mathf.Lerp(0f, -342f, u);
                    frameIndex = 0;
                    HideImpactSparks();
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                }
                else if (p < CrownCrackProgress)
                {
                    float u = (p - CrownImpactProgress) / (CrownCrackProgress - CrownImpactProgress);
                    float bounceY = 4f * u * (1f - u) * 0.52f;
                    crownPos = new Vector2(restPos.x + Mathf.Sin(u * Mathf.PI * 0.5f) * 0.10f, restPos.y + bounceY);
                    rotDeg = Mathf.Lerp(-342f, -374f, u);
                    frameIndex = 1;
                    UpdateCrownImpactSparks(new Vector2(restPos.x, floorY + 0.06f), u);
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                }
                else
                {
                    float u = (p - CrownCrackProgress) / (CrownVanishProgress - CrownCrackProgress);
                    crownPos = new Vector2(restPos.x + 0.10f, restPos.y);
                    rotDeg = -14f;
                    frameIndex = u < 0.45f ? 2 : 3;
                    dissolve = Mathf.Clamp01(u);
                    alpha = 1f - u * u;
                    HideImpactSparks();
                    UpdateCrownCrackSeam(crownPos, 1f - u);
                    UpdateCrownAshMotes(crownPos, floorY, u);
                }

                _crownRoot.position = new Vector3(crownPos.x, crownPos.y, 0f);
                _crownRoot.rotation = Quaternion.Euler(0f, 0f, rotDeg);
                _crownRoot.localScale = Vector3.one;
                SetCrownFrame(frameIndex);
                ApplyCrownDissolve(dissolve, alpha);
                _crownSpriteRenderer.enabled = alpha > 0.02f;
            }

            public void HideStormCrownProp()
            {
                if (_crownSpriteRenderer != null) _crownSpriteRenderer.enabled = false;
                HideImpactSparks();
                if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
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

                for (int i = 0; i < DawnRayShaftCount; i++)
                {
                    LineRenderer lr = _dawnRayShafts[i];
                    if (lr == null) continue;
                    lr.enabled = show;
                    if (!show) continue;

                    float scaleW = Mathf.Lerp(0.55f, 1.15f, t);
                    float baseX = exitBasePos.x + DawnRayXOffsets[i];
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(baseX - 4.4f, floorY + 14.5f, 0f));
                    lr.SetPosition(1, new Vector3(baseX, floorY + 0.1f, 0f));
                    lr.startWidth = DawnRayTopWidths[i] * scaleW;
                    lr.endWidth = DawnRayBotWidths[i] * scaleW;
                    Color rayColor = i == 2 ? DawnGoldRay : Color.Lerp(DawnMoonRay, DawnGoldRay, 0.35f + i * 0.25f);
                    lr.startColor = new Color(rayColor.r, rayColor.g, rayColor.b, 0.04f * baseAlpha);
                    lr.endColor = new Color(rayColor.r, rayColor.g, rayColor.b, DawnRayAlphas[i] * baseAlpha);
                }

                if (_dawnExitLight != null)
                {
                    _dawnExitLight.enabled = show;
                    if (show)
                    {
                        _dawnExitLight.transform.position = new Vector3(exitBasePos.x - 1.2f, floorY + 2.4f, 0f);
                        _dawnExitLight.color = Color.Lerp(DawnMoonRay, DawnGoldRay, 0.65f);
                        _dawnExitLight.intensity = 1.85f * baseAlpha;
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
            }

            private void SetCrownFrame(int frameIndex)
            {
                if (_crownSpriteRenderer == null || _crownFrames.Length == 0)
                {
                    return;
                }

                int clamped = Mathf.Clamp(frameIndex, 0, _crownFrames.Length - 1);
                Sprite sprite = _crownFrames[clamped];
                if (sprite != null)
                {
                    _crownSpriteRenderer.sprite = sprite;
                }
            }

            private void ApplyCrownDissolve(float dissolveAmount, float alpha)
            {
                if (_crownSpriteRenderer == null)
                {
                    return;
                }

                _crownSpriteRenderer.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
                _crownSpriteRenderer.GetPropertyBlock(_crownMpb);
                _crownMpb.SetFloat(DissolveAmountPropertyId, Mathf.Clamp01(dissolveAmount));
                _crownMpb.SetFloat(VerticalBiasPropertyId, 0.55f);
                _crownSpriteRenderer.SetPropertyBlock(_crownMpb);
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

            private void UpdateCrownCrackSeam(Vector2 crownPos, float intensity)
            {
                if (_crownCrackSeam == null) return;
                float a = Mathf.Clamp01(intensity);
                _crownCrackSeam.enabled = a > 0.02f;
                _crownCrackSeam.positionCount = 4;
                _crownCrackSeam.SetPosition(0, new Vector3(crownPos.x, crownPos.y + 0.05f, 0f));
                _crownCrackSeam.SetPosition(1, new Vector3(crownPos.x + 0.06f, crownPos.y + 0.40f, 0f));
                _crownCrackSeam.SetPosition(2, new Vector3(crownPos.x - 0.05f, crownPos.y + 0.80f, 0f));
                _crownCrackSeam.SetPosition(3, new Vector3(crownPos.x + 0.02f, crownPos.y + 1.25f, 0f));
                _crownCrackSeam.startColor = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, a);
                _crownCrackSeam.endColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.35f * a);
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

            private LineRenderer CreateLine(
                Transform parent,
                string name,
                int sortingOrder,
                float startWidth,
                float endWidth,
                bool loop)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = loop;
                lr.numCapVertices = 0;
                lr.numCornerVertices = 0;
                lr.startWidth = startWidth;
                lr.endWidth = endWidth;
                lr.sortingLayerName = "VFX";
                lr.sortingOrder = sortingOrder;
                if (_lineMat != null)
                {
                    lr.sharedMaterial = _lineMat;
                }

                lr.enabled = false;
                return lr;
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
