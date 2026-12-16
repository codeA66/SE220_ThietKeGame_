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
    /// Beat timing: F1=0.65s, F2=1.45s (3 escalating micro-tremors & camera tighten 1.04x->0.90x),
    /// F3=1.15s (lightning strike + golden dawn flash + Hero recoil/brace), F4=1.25s (2-bounce Storm-Crown at
    /// p=0.30 & p=0.50, dissolve p=0.60..0.76 leaving glowing ember/ash scorch remnant through Ma silence),
    /// F5=1.40s (Hero 0.25s beat -> Face(+1), unified Phase2AtmospherePalettes.Dawn + DAExit unlock),
    /// F6=1.10s (letterbox retract + DawnMoonrayBeam settles to 0.35f persistent warm dawn glow).
    /// </summary>
    public sealed class Phase2TrueDefeatSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;
        public const float PersistentDawnGlowAlpha = 0.35f;

        private const float SyncStepFallbackSeconds = 0.05f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float CrownRestHeightOffsetY = 0.04f;
        private const float F3FlashDurationSeconds = 0.28f;
        private const float F3FlashAlpha = 0.68f;
        private const float HeroBlastRecoilUnits = 0.35f;
        private const float CrownImpactProgress = 0.30f;       // Heavy bounce #1 + CrownDropSfx (tick 8 @ 0.05s = 0.32 >= 0.30)
        private const float CrownSecondBounceProgress = 0.50f; // Smaller bounce #2 + sparks
        private const float CrownCrackProgress = 0.60f;        // Fracture & dissolve begin
        private const float CrownVanishProgress = 0.76f;       // Crown dissolved -> glowing ember/ash scorch remnant through Ma
        private const float F5HeroTurnDelayProgress = 0.25f / 1.40f;

        private static readonly int DissolveAmountPropertyId = Shader.PropertyToID("_DissolveAmount");
        private static readonly int VerticalBiasPropertyId = Shader.PropertyToID("_VerticalBias");

        private static readonly Color DawnFlashColor = new Color32(255, 228, 174, 255);
        private static readonly Color DawnMoonRay = new Color32(214, 238, 255, 255);
        private static readonly Color DawnGoldRay = new Color32(255, 232, 176, 255);            // #FFE8B0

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
            public DeathDefeatLightningFx DefeatLightningFx;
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
            float leftX = settings.Bounds != null ? settings.Bounds.ArenaLeftX : -12.75f;
            float centerX = settings.Bounds != null ? settings.Bounds.ArenaCenterX : 0f;
            float rightX = settings.Bounds != null ? settings.Bounds.ArenaRightX : 12.75f;
            Vector2 startPos = settings.Phase2Controller?.Context != null
                ? settings.Phase2Controller.Context.CenterPosition
                : (settings.BossTransform != null ? (Vector2)settings.BossTransform.position : new Vector2(centerX, floorY + 3.0f));
            Vector2 altarApex = new Vector2(centerX, floorY + 4.60f);
            Vector2 crownRestPos = new Vector2(centerX, floorY + CrownRestHeightOffsetY);
            Vector2 exitBasePos = new Vector2(rightX + 5.8f, floorY);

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
                settings.Player?.Context?.Face(ResolveHeroDirectionToX(settings, startPos.x, 1));
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);

                EnableUnscaledBossAnimator(settings);

                if (settings.BossHealthBarHud != null)
                {
                    settings.BossHealthBarHud.SetVisible(false, immediate: false);
                }

                // F1 (0.00-0.65s): Boss "p2_stun", Hero faces Boss in alert stance, storm lowers 0.40 -> 0.14, core fracture pulses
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

                // F2 (0.65-2.10s, 1.45s): Boss "p2_ult_conduct", drift to altarApex with 3 escalating micro-tremors (0.25, 0.60, 0.88),
                // BossRimLight surge 1.35 -> 2.75, LightningSparks/DissolveAsh bursts, camera tightening 1.04x -> 0.90x, Hero tracks Boss
                if (!WasSkipped)
                {
                    settings.Phase2Controller?.Context?.Animator?.PlayState("p2_ult_conduct", 1f);
                    settings.LeftArenaWall?.Open();
                    settings.RightArenaWall?.Open();
                    settings.CameraFollow?.BeginFocusOverride(altarApex, 0.45f, baseOrtho * 1.04f);

                    if (settings.Phase2Data != null)
                    {
                        settings.PlayVo?.Invoke(
                            settings.Phase2Data.Audio.FinalDeathVo,
                            "vo_boss2_final_death",
                            "[Vương miện vỡ tan] ...Tĩnh lặng... cuối cùng...");
                    }

                    bool firedTremor1 = false;
                    bool firedTremor2 = false;
                    bool firedTremor3 = false;
                    await WaitSkippableAsync(
                        settings,
                        1.45f,
                        ct,
                        progress =>
                        {
                            float eased = 1f - Mathf.Pow(1f - progress, 2.5f);
                            float jitterAmp = Mathf.Lerp(0.02f, 0.11f, progress * progress);
                            Vector2 tremorJitter = new Vector2(
                                Mathf.Sin(progress * 74f) * jitterAmp,
                                Mathf.Cos(progress * 58f) * (jitterAmp * 0.55f));
                            Vector2 pos = Vector2.Lerp(startPos, altarApex, eased) + tremorJitter;
                            settings.Phase2Controller?.Context?.Motor?.SnapTo(pos);
                            settings.Phase2Controller?.SyncTransformToMotor();
                            settings.Player?.Context?.Face(ResolveHeroDirectionToX(settings, pos.x, 1));

                            if (!firedTremor1 && progress >= 0.25f)
                            {
                                firedTremor1 = true;
                                settings.CameraFollow?.Shake(0.16f, 0.16f);
                                settings.CameraFollow?.BeginFocusOverride(altarApex, 0.55f, baseOrtho * 0.98f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, pos, 1.10f);
                            }

                            if (!firedTremor2 && progress >= 0.60f)
                            {
                                firedTremor2 = true;
                                settings.CameraFollow?.Shake(0.22f, 0.18f);
                                settings.CameraFollow?.BeginFocusOverride(altarApex, 0.48f, baseOrtho * 0.93f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DissolveAshVfx, pos, 1.05f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, pos + new Vector2(0.32f, -0.22f), 1.10f);
                            }

                            if (!firedTremor3 && progress >= 0.88f)
                            {
                                firedTremor3 = true;
                                settings.CameraFollow?.Shake(0.28f, 0.20f);
                                settings.CameraFollow?.BeginFocusOverride(altarApex, 0.22f, baseOrtho * 0.90f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DissolveAshVfx, pos, 1.05f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, pos + new Vector2(-0.32f, 0.18f), 1.10f);
                            }

                            float swell = 0.45f + 0.55f * Mathf.Clamp01(progress) * (0.75f + 0.25f * Mathf.Sin(progress * 12.5f));
                            _runtimeFx?.UpdateFractureRays(pos, swell, radiusScale: Mathf.Lerp(1.6f, 3.25f, eased), seedShift: progress > 0.60f ? 2f : (progress > 0.25f ? 1f : 0f));
                            Light2D coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                            if (coreLight != null)
                            {
                                coreLight.enabled = true;
                                coreLight.intensity = Mathf.Lerp(1.80f, 2.95f, eased);
                            }

                            Light2D rimLight = settings.Phase2Controller?.Context?.BossRimLight;
                            if (rimLight != null)
                            {
                                rimLight.enabled = true;
                                rimLight.intensity = Mathf.Lerp(1.35f, 2.75f, eased);
                            }
                        });
                }

                _runtimeFx?.HideFractureRays();

                // F3 (2.10-3.25s, 1.15s): Boss "p2_true_defeat", DefeatLightningFx strike, golden dawn flash a=0.68 / 0.28s,
                // HitStop.Slow(0.20, 0.38), Shake(0.55, 0.42), TrueShatter(1.80) + double DissolveAsh(1.40) + OverdriveWave(1.55),
                // Hero Flinch + 0.35u recoil backstep -> BraceCrouch, unified Phase2AtmospherePalettes.ShatterWarm
                if (!WasSkipped)
                {
                    settings.Phase2Controller?.Context?.Motor?.SnapTo(altarApex);
                    settings.Phase2Controller?.SyncTransformToMotor();
                    settings.Phase2Controller?.Context?.Animator?.PlayState("p2_true_defeat", 1f);
                    settings.FadeOutStormAmbience?.Invoke(1.05f);

                    int blastBossDir = ResolveHeroDirectionToX(settings, altarApex.x, 1);
                    if (settings.Player != null)
                    {
                        float heroX = settings.Player.transform.position.x;
                        float recoilTargetX = Mathf.Clamp(heroX - blastBossDir * HeroBlastRecoilUnits, leftX + 1.0f, rightX - 1.0f);
                        settings.Player.SetCutscenePose(PlayerCutscenePose.Flinch);
                        settings.Player.BeginScriptedBackstep(recoilTargetX, lockedFacing: blastBossDir, speedMultiplier: 0.72f);
                    }

                    settings.HitStop?.Slow(0.20f, 0.38f);
                    settings.CameraFollow?.Punch(Vector2.up, 0.42f, 0.28f);
                    settings.CameraFollow?.Shake(0.55f, 0.42f);
                    settings.ScreenFlashOverlay?.TryPulse(DawnFlashColor, F3FlashDurationSeconds, F3FlashAlpha);

                    DeathDefeatLightningFx lightningFx = ResolveDefeatLightningFx(settings);
                    lightningFx?.PlayStrike(
                        altarApex,
                        altarApex + new Vector2(0f, 6.2f),
                        DeathDefeatLightningFx.DefaultStrikeDurationSeconds,
                        DeathLightningPalette.Phase2CrimsonGoldEclipse);

                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.EclipseShatterSfx, 0.95f, "sfx_boss2_eclipse_shatter", "[Nhật Thực vỡ tan]", AudioPriority.Critical);
                        SpawnPixelVfx(settings, settings.Phase2Data.Vfx.TrueShatterVfx, altarApex, 1.80f);
                        SpawnPixelVfx(settings, settings.Phase2Data.Vfx.DissolveAshVfx, altarApex + new Vector2(-0.45f, 0.20f), 1.40f);
                        SpawnPixelVfx(settings, settings.Phase2Data.Vfx.OverdriveWaveVfx, altarApex, 1.55f);
                    }

                    bool heroBracedForWave = false;
                    bool firedSecondDissolveAsh = false;
                    await WaitSkippableAsync(
                        settings,
                        1.15f,
                        ct,
                        progress =>
                        {
                            if (!heroBracedForWave && progress >= 0.28f)
                            {
                                heroBracedForWave = true;
                                settings.Player?.SetCutscenePose(PlayerCutscenePose.BraceCrouch);
                            }

                            if (!firedSecondDissolveAsh && progress >= 0.34f)
                            {
                                firedSecondDissolveAsh = true;
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DissolveAshVfx, altarApex + new Vector2(0.45f, -0.30f), 1.40f);
                            }

                            settings.Phase2Controller?.Context?.SetDissolve(progress, 1.0f);
                            _runtimeFx?.UpdateDisintegrationColumn(altarApex, floorY, progress);
                            ApplyShatterWarmAtmosphere(settings.SkyRig, Mathf.Sin(progress * Mathf.PI * 0.65f));

                            float decay = (1f - progress) * (1f - progress);
                            Light2D coreLight = settings.Phase2Controller?.Context?.BossCoreLight;
                            if (coreLight != null) coreLight.intensity = 2.95f * decay;
                            Light2D rimLight = settings.Phase2Controller?.Context?.BossRimLight;
                            if (rimLight != null) rimLight.intensity = 2.75f * decay;
                        });

                    _runtimeFx?.HideDisintegrationColumn();
                    HideBossCompletely(settings);
                }

                // F4 (3.25-4.50s, 1.25s): Hero straightens & tracks falling Storm-Crown; 2-bounce physical iron tumble
                // (p=0.30 heavy bounce + CrownDropSfx + sparks + punch; p=0.50 smaller bounce + sparks);
                // crown dissolves p=0.60..0.76 leaving glowing ember/ash ground scorch remnant through Ma silence!
                if (!WasSkipped)
                {
                    settings.Player?.ClearCutscenePose();
                    settings.Player?.Context?.Face(ResolveHeroDirectionToX(settings, crownRestPos.x, 1));
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(centerX, floorY + 1.45f), 0.45f, baseOrtho * 0.85f);

                    SpawnedStormCrownProp = true;
                    _runtimeFx?.BeginStormCrownDrop(altarApex, crownRestPos);

                    bool firedSecondBounce = false;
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
                                settings.CameraFollow?.Punch(Vector2.down, 0.18f, 0.18f);
                                if (settings.Phase2Data != null)
                                {
                                    PlaySfx(settings, settings.Phase2Data.Audio.CrownDropSfx, 0.88f, "sfx_boss2_crown_drop", "[Vương miện rơi vỡ]");
                                    SpawnPixelVfx(settings, settings.Phase2Data.Vfx.LightningSparksVfx, crownRestPos + new Vector2(0f, 0.15f), 1.05f);
                                }
                            }

                            if (!firedSecondBounce && progress >= CrownSecondBounceProgress)
                            {
                                firedSecondBounce = true;
                                settings.CameraFollow?.Punch(Vector2.down, 0.08f, 0.10f);
                                if (settings.Phase2Data != null)
                                {
                                    PlaySfx(settings, settings.Phase2Data.Audio.CrownDropSfx, 0.42f);
                                    SpawnPixelVfx(settings, settings.Phase2Data.Vfx.LightningSparksVfx, crownRestPos + new Vector2(0.14f, 0.12f), 0.75f);
                                }
                            }

                            if (!StormCrownCracked && progress >= CrownCrackProgress)
                            {
                                StormCrownCracked = true;
                            }

                            ApplyShatterToDawnAtmosphere(settings.SkyRig, progress * 0.35f);
                            _runtimeFx?.UpdateStormCrownDrop(altarApex, crownRestPos, floorY, progress);
                        });

                    _runtimeFx?.HideStormCrownProp(keepScorchRemnant: true);
                }

                // F5 (4.50-5.90s, 1.40s): RestoreCalmDawnAmbience + TrueVictorySfx + DAExit unlock;
                // Hero holds 0.25s contemplative beat then turns cleanly to sunlit exit (Face(+1)); unified Phase2AtmospherePalettes.Dawn
                if (!WasSkipped)
                {
                    RestoreDawnAmbienceOnce(settings, 1.40f);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(12.20f, floorY + 3.60f), 0.90f, baseOrtho * 1.06f);
                    settings.UnlockTrueVictoryExit?.Invoke();
                    PlayTrueVictoryJingleOnce(settings);

                    bool heroTurnedToExit = false;
                    await WaitSkippableAsync(
                        settings,
                        1.40f,
                        ct,
                        progress =>
                        {
                            if (!heroTurnedToExit && progress >= F5HeroTurnDelayProgress)
                            {
                                heroTurnedToExit = true;
                                settings.Player?.Context?.Face(1);
                            }

                            float skyT = Mathf.Clamp01(progress / 0.60f);
                            float easedSky = skyT * skyT * (3f - 2f * skyT);
                            ApplyDawnAtmosphere(settings.SkyRig, easedSky);
                            _runtimeFx?.UpdateCrownScorchRemnant(crownRestPos + new Vector2(0.20f, 0f), floorY, intensity01: Mathf.Lerp(0.75f, 0f, easedSky), phase: progress * 4f);
                            _runtimeFx?.UpdateDawnMoonrayBeam(exitBasePos, floorY, easedSky, alphaScale: 1f);
                        });

                    if (!WasSkipped)
                    {
                        if (!heroTurnedToExit)
                        {
                            settings.Player?.Context?.Face(1);
                        }

                        _runtimeFx?.HideCrownScorchRemnant();
                        ApplyDawnAtmosphere(settings.SkyRig, 1f);
                    }
                }

                // F6 (5.90-7.00s, 1.10s): Letterbox retract + smooth camera return to Hero + settle DawnMoonrayBeam to 0.35f persistent glow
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
                            float p = Mathf.Clamp01(progress);
                            float smooth = p * p * (3f - 2f * p);
                            float settledAlpha = Mathf.Lerp(1f, PersistentDawnGlowAlpha, smooth);
                            _runtimeFx?.UpdateDawnMoonrayBeam(exitBasePos, floorY, 1f, alphaScale: settledAlpha);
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
                    ResolveDefeatLightningFx(settings)?.ClearImmediate();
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

            ResolveDefeatLightningFx(settings)?.ClearImmediate();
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

        private static DeathDefeatLightningFx ResolveDefeatLightningFx(Settings settings)
        {
            if (settings == null)
            {
                return null;
            }

            return settings.DefeatLightningFx != null
                ? settings.DefeatLightningFx
                : settings.Phase2Controller?.Context?.DefeatLightningFx;
        }

        private static int ResolveHeroDirectionToX(Settings settings, float targetX, int fallbackDir)
        {
            if (settings?.Player == null)
            {
                return fallbackDir;
            }

            float dx = targetX - settings.Player.transform.position.x;
            if (Mathf.Abs(dx) < 0.05f)
            {
                return fallbackDir;
            }

            return dx >= 0f ? 1 : -1;
        }

        private static void ApplyShatterWarmAtmosphere(DeathArenaSkyRig skyRig, float t01)
        {
            if (skyRig == null)
            {
                return;
            }

            Phase2AtmospherePalettes.BeatPalette.Lerp(
                Phase2AtmospherePalettes.Stage2B,
                Phase2AtmospherePalettes.ShatterWarm,
                t01).ApplyTo(skyRig, suppressPhase1BurstFx: true);
        }

        private static void ApplyShatterToDawnAtmosphere(DeathArenaSkyRig skyRig, float t01)
        {
            if (skyRig == null)
            {
                return;
            }

            Phase2AtmospherePalettes.BeatPalette.Lerp(
                Phase2AtmospherePalettes.ShatterWarm,
                Phase2AtmospherePalettes.Dawn,
                t01).ApplyTo(skyRig, suppressPhase1BurstFx: true);
        }

        private static void ApplyDawnAtmosphere(DeathArenaSkyRig skyRig, float t01)
        {
            if (skyRig == null)
            {
                return;
            }

            float t = Mathf.Clamp01(t01);
            float blended = t >= 0.999f ? 1f : Mathf.Lerp(0.35f, 1.0f, t);
            Phase2AtmospherePalettes.BeatPalette.Lerp(
                Phase2AtmospherePalettes.ShatterWarm,
                Phase2AtmospherePalettes.Dawn,
                blended).ApplyTo(skyRig, suppressPhase1BurstFx: true);
        }

        private TrueDefeatRuntimeFx CreateRuntimeFx(Settings settings)
        {
            Material sharedAddMat = settings.Phase2Data?.Vfx?.AdditiveMaterial;
            DeathDefeatLightningFx lightningFx = ResolveDefeatLightningFx(settings);
            if (sharedAddMat == null &&
                lightningFx != null &&
                lightningFx.PrimaryBolt != null)
            {
                sharedAddMat = lightningFx.PrimaryBolt.sharedMaterial;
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
                _runtimeFx.HideAll();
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
            private const int ShatterRingSegments = 24;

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
            private readonly LineRenderer _crownScorchRing;
            private readonly Light2D _scorchEmberLight;
            private readonly LineRenderer[] _impactSparks = new LineRenderer[ImpactSparkCount];

            // Unified silky volumetric Dawn Exit god-ray rig (reuses DeadCells/AdditiveGodRay2D, zero flat LineRenderer quads)
            private readonly DawnVolumetricExitRig _dawnRig;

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
                _crownScorchRing = CreateLine(Root.transform, "CrownGroundScorch", 31, 0.16f, 0.16f, loop: true);
                var scorchLightGo = new GameObject("CrownScorchEmberLight");
                scorchLightGo.transform.SetParent(Root.transform, false);
                _scorchEmberLight = scorchLightGo.AddComponent<Light2D>();
                _scorchEmberLight.lightType = Light2D.LightType.Point;
                _scorchEmberLight.color = CrownGold;
                _scorchEmberLight.intensity = 0f;
                _scorchEmberLight.pointLightInnerRadius = 0.35f;
                _scorchEmberLight.pointLightOuterRadius = 2.3f;
                _scorchEmberLight.enabled = false;
                for (int i = 0; i < ImpactSparkCount; i++)
                {
                    _impactSparks[i] = CreateLine(Root.transform, $"CrownImpactSpark_{i}", 37, 0.10f, 0.02f, loop: false);
                }

                _dawnRig = new DawnVolumetricExitRig(Root.transform, _lineMat, "DawnExitVolumetricRig");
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

                // 0.00..0.30: Gravity tumble to FloorY, frame 0 (intact)
                // 0.30..0.50: Heavy iron bounce #1 + sparks, frame 1
                // 0.50..0.60: Smaller bounce #2 + sparks, frame 1
                // 0.60..0.76: Crack (frame 2 -> 3) & dissolve _DissolveAmount 0 -> 1 + scorch ember fade-in
                // 0.76..1.00: Ma silence — crown vanished, soft glowing ember/ash ground scorch remnant persists!
                Vector2 settledPos = new Vector2(restPos.x + 0.20f, restPos.y);
                if (p >= CrownVanishProgress)
                {
                    float maU = (p - CrownVanishProgress) / Mathf.Max(0.01f, 1f - CrownVanishProgress);
                    HideStormCrownProp(keepScorchRemnant: true);
                    UpdateCrownScorchRemnant(settledPos, floorY, intensity01: Mathf.Lerp(1.0f, 0.72f, maU), phase: maU * 2.5f);
                    return;
                }

                Vector2 crownPos = settledPos;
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
                    HideCrownScorchRemnant();
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                }
                else if (p < CrownSecondBounceProgress)
                {
                    float u = (p - CrownImpactProgress) / (CrownSecondBounceProgress - CrownImpactProgress);
                    float bounceY = 4f * u * (1f - u) * 0.56f;
                    crownPos = new Vector2(restPos.x + Mathf.Sin(u * Mathf.PI * 0.5f) * 0.14f, restPos.y + bounceY);
                    rotDeg = Mathf.Lerp(-342f, -372f, u);
                    frameIndex = 1;
                    UpdateCrownImpactSparks(new Vector2(restPos.x, floorY + 0.06f), u, spreadScale: 1.0f);
                    HideCrownScorchRemnant();
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                }
                else if (p < CrownCrackProgress)
                {
                    float u = (p - CrownSecondBounceProgress) / (CrownCrackProgress - CrownSecondBounceProgress);
                    float bounceY = 4f * u * (1f - u) * 0.18f;
                    crownPos = new Vector2(restPos.x + Mathf.Lerp(0.14f, 0.20f, u), restPos.y + bounceY);
                    rotDeg = Mathf.Lerp(-372f, -374f, u);
                    frameIndex = 1;
                    UpdateCrownImpactSparks(new Vector2(restPos.x + 0.14f, floorY + 0.06f), u, spreadScale: 0.62f);
                    UpdateCrownScorchRemnant(settledPos, floorY, intensity01: 0.28f * u, phase: u, includeEmberWisps: false);
                    if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                }
                else
                {
                    float u = (p - CrownCrackProgress) / (CrownVanishProgress - CrownCrackProgress);
                    crownPos = settledPos;
                    rotDeg = -14f;
                    frameIndex = u < 0.45f ? 2 : 3;
                    dissolve = Mathf.Clamp01(u);
                    alpha = 1f - u * u;
                    HideImpactSparks();
                    UpdateCrownCrackSeam(crownPos, 1f - u);
                    UpdateCrownAshMotes(crownPos, floorY, u);
                    UpdateCrownScorchRemnant(settledPos, floorY, intensity01: Mathf.Lerp(0.28f, 1.0f, u), phase: u * 1.5f, includeEmberWisps: false);
                }

                _crownRoot.position = new Vector3(crownPos.x, crownPos.y, 0f);
                _crownRoot.rotation = Quaternion.Euler(0f, 0f, rotDeg);
                _crownRoot.localScale = Vector3.one;
                SetCrownFrame(frameIndex);
                ApplyCrownDissolve(dissolve, alpha);
                _crownSpriteRenderer.enabled = alpha > 0.02f;
            }

            public void UpdateCrownScorchRemnant(Vector2 scorchPos, float floorY, float intensity01, float phase, bool includeEmberWisps = true)
            {
                if (Root == null) return;
                float a = Mathf.Clamp01(intensity01);
                bool show = a > 0.02f;

                if (_crownScorchRing != null)
                {
                    _crownScorchRing.enabled = show;
                    if (show)
                    {
                        float pulse = 0.88f + 0.12f * Mathf.Sin(phase * 3.8f);
                        float rx = 0.88f * pulse;
                        float ry = 0.16f * pulse;
                        for (int i = 0; i < ShatterRingSegments; i++)
                        {
                            float angle = (i / (float)ShatterRingSegments) * Mathf.PI * 2f;
                            _ringBuf[i] = new Vector3(scorchPos.x + Mathf.Cos(angle) * rx, floorY + 0.06f + Mathf.Sin(angle) * ry, 0f);
                        }

                        _crownScorchRing.positionCount = ShatterRingSegments;
                        _crownScorchRing.SetPositions(_ringBuf);
                        Color scorchCol = Color.Lerp(CrownCrimson, CrownGold, 0.45f + 0.25f * pulse);
                        scorchCol.a = 0.62f * a;
                        _crownScorchRing.startColor = scorchCol;
                        _crownScorchRing.endColor = scorchCol;
                    }
                }

                if (_scorchEmberLight != null)
                {
                    _scorchEmberLight.enabled = show;
                    if (show)
                    {
                        float breath = 0.86f + 0.14f * Mathf.Sin(phase * 3.2f);
                        _scorchEmberLight.transform.position = new Vector3(scorchPos.x, floorY + 0.28f, 0f);
                        _scorchEmberLight.color = Color.Lerp(CrownCrimson, CrownGold, 0.60f);
                        _scorchEmberLight.intensity = 0.68f * a * breath;
                    }
                }

                if (!includeEmberWisps)
                {
                    return;
                }

                // Soft slow-drifting ash/ember wisps rising from the floor scorch during Ma
                int wispCount = Mathf.Min(6, _emberStreaks.Length);
                for (int i = 0; i < _emberStreaks.Length; i++)
                {
                    LineRenderer lr = _emberStreaks[i];
                    if (lr == null) continue;
                    if (!show || i >= wispCount)
                    {
                        lr.enabled = false;
                        continue;
                    }

                    lr.enabled = true;
                    float cycle = (phase * 0.42f + i * 0.19f) % 1f;
                    float xOff = ((i / (float)Mathf.Max(1, wispCount - 1)) - 0.5f) * 1.15f + Mathf.Sin(cycle * 4.0f + i) * 0.10f;
                    float yHead = floorY + 0.10f + cycle * 1.15f;
                    float yTail = Mathf.Max(floorY + 0.05f, yHead - 0.16f);
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(scorchPos.x + xOff, yTail, 0f));
                    lr.SetPosition(1, new Vector3(scorchPos.x + xOff * 0.92f, yHead, 0f));
                    float wispA = Mathf.Sin(cycle * Mathf.PI) * 0.58f * a;
                    lr.startColor = new Color(CrownCrimson.r, CrownCrimson.g, CrownCrimson.b, 0.20f * wispA);
                    lr.endColor = new Color(CrownTipGold.r, CrownTipGold.g, CrownTipGold.b, wispA);
                }
            }

            public void HideCrownScorchRemnant()
            {
                if (_crownScorchRing != null) _crownScorchRing.enabled = false;
                if (_scorchEmberLight != null)
                {
                    _scorchEmberLight.intensity = 0f;
                    _scorchEmberLight.enabled = false;
                }

                for (int i = 0; i < _emberStreaks.Length; i++)
                {
                    if (_emberStreaks[i] != null) _emberStreaks[i].enabled = false;
                }
            }

            public void HideStormCrownProp(bool keepScorchRemnant = false)
            {
                if (_crownSpriteRenderer != null) _crownSpriteRenderer.enabled = false;
                HideImpactSparks();
                if (_crownCrackSeam != null) _crownCrackSeam.enabled = false;
                if (!keepScorchRemnant)
                {
                    HideCrownScorchRemnant();
                }
            }

            public void HideAll()
            {
                HideFractureRays();
                HideDisintegrationColumn();
                HideStormCrownProp(keepScorchRemnant: false);
                _dawnRig?.HideAll();
            }

            public void UpdateDawnMoonrayBeam(Vector2 exitBasePos, float floorY, float widenProgress01, float alphaScale)
            {
                if (Root == null) return;
                _dawnRig?.Show(exitBasePos, floorY, widenProgress01, alphaScale);
            }

            public void Dispose()
            {
                _dawnRig?.Dispose();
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

            private void UpdateCrownImpactSparks(Vector2 floorPos, float u01, float spreadScale = 1f)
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
                    float spreadX = (0.7f + tier * 0.55f) * ease * dirX * spreadScale;
                    float arcY = isDust
                        ? Mathf.Sin(u * Mathf.PI) * (0.28f + (tier - 2) * 0.14f) * spreadScale
                        : Mathf.Sin(u * Mathf.PI) * (0.75f + tier * 0.35f) * spreadScale;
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

    /// <summary>
    /// Shared AGS lookdev-lighting volumetric dawn exit rig used by both Sequence F (F5/F6) and
    /// persistent post-victory DAExit glow so the handoff has zero visual pop, zero hard polygon edges,
    /// coherent celestial shaft angles (matching ExitRay_PortalShaft / MoonRay_*), and smooth world-Y floor melt.
    /// </summary>
    public sealed class DawnVolumetricExitRig
    {
        public const int ShaftCount = 3;

        private const string GodRayShaderName = "DeadCells/AdditiveGodRay2D";
        private const int UnitQuadSize = 4;

        // Motivated coherent upper-right -> lower-left '/' angle matching DeathArena ExitRay_PortalShaft (-20 deg)
        private static readonly float[] ShaftCenterXOffsets = { -3.55f, -0.65f, 1.75f };
        private static readonly float[] ShaftCenterYOffsets = { 5.95f, 5.75f, 5.25f };
        private static readonly float[] ShaftAnglesDeg = { -21.0f, -19.5f, -18.0f };
        private static readonly float[] ShaftWidths = { 4.90f, 5.60f, 4.35f };
        private static readonly float[] ShaftHeights = { 13.60f, 13.90f, 12.60f };
        private static readonly float[] ShaftPeakAlphas = { 0.24f, 0.36f, 0.32f };
        private static readonly float[] ShaftFloorFadeBands = { 2.85f, 2.35f, 1.95f };
        private static readonly float[] ShaftScrollSpeeds = { 0.08f, 0.11f, 0.095f };
        private static readonly string[] ShaftSortingLayers = { "ParallaxMid", "Background", "Background" };
        private static readonly int[] ShaftSortingOrders = { -1, -2, -1 };

        private static readonly Color DawnMoonSilver = new Color32(198, 232, 255, 255); // #C6E8FF cool twilight fill
        private static readonly Color DawnCreamGold = new Color32(255, 236, 194, 255);  // #FFECC2 cathedral break
        private static readonly Color DawnHearthGold = new Color32(255, 212, 130, 255); // #FFD482 warm portal key
        private static readonly Color DawnBounceGold = new Color32(255, 224, 156, 255); // #FFE09C indirect floor bounce

        private static readonly int ColorPropId = Shader.PropertyToID("_Color");
        private static readonly int ScrollSpeedPropId = Shader.PropertyToID("_ScrollSpeed");
        private static readonly int ShimmerStrengthPropId = Shader.PropertyToID("_ShimmerStrength");
        private static readonly int EdgeSoftnessPropId = Shader.PropertyToID("_EdgeSoftness");
        private static readonly int FloorClipYPropId = Shader.PropertyToID("_FloorClipY");
        private static readonly int FloorFadeHeightPropId = Shader.PropertyToID("_FloorFadeHeight");
        private static readonly int ProceduralModePropId = Shader.PropertyToID("_ProceduralMode");

        private GameObject _root;
        private readonly SpriteRenderer[] _shafts = new SpriteRenderer[ShaftCount];
        private readonly MaterialPropertyBlock[] _shaftMpbs = new MaterialPropertyBlock[ShaftCount];
        private SpriteRenderer _groundBouncePool;
        private readonly MaterialPropertyBlock _bounceMpb = new MaterialPropertyBlock();
        private Light2D _skylightBounce;

        private Texture2D _ownedUnitTexture;
        private Sprite _ownedUnitSprite;
        private Material _ownedGodRayMat;

        private Vector2 _lastExitBasePos;
        private float _lastFloorY;
        private float _lastWiden01 = 1f;
        private float _lastAlphaScale;
        private float _breathPhase;

        public bool IsVisible { get; private set; }
        public GameObject Root => _root;
        public SpriteRenderer[] ShaftRenderers => _shafts;
        public SpriteRenderer GroundBounceRenderer => _groundBouncePool;
        public Light2D SkylightBounce => _skylightBounce;

        public DawnVolumetricExitRig(Transform parent, Material fallbackAdditiveMat, string rootName = "__Phase2DawnExitGlow")
        {
            _root = new GameObject(string.IsNullOrEmpty(rootName) ? "__Phase2DawnExitGlow" : rootName);
            if (parent != null)
            {
                _root.transform.SetParent(parent, false);
            }

            Material godRayMat = ResolveVolumetricMaterial(fallbackAdditiveMat);
            _ownedUnitSprite = BuildPointUnitSprite(out _ownedUnitTexture);

            for (int i = 0; i < ShaftCount; i++)
            {
                var shaftGo = new GameObject($"DawnVolumetricShaft_{i}");
                shaftGo.transform.SetParent(_root.transform, false);
                SpriteRenderer sr = shaftGo.AddComponent<SpriteRenderer>();
                sr.sprite = _ownedUnitSprite;
                if (godRayMat != null)
                {
                    sr.sharedMaterial = godRayMat;
                }

                sr.sortingLayerName = ShaftSortingLayers[i];
                sr.sortingOrder = ShaftSortingOrders[i];
                sr.enabled = false;
                _shafts[i] = sr;
                _shaftMpbs[i] = new MaterialPropertyBlock();
            }

            var bounceGo = new GameObject("DawnFloorBounceHaze");
            bounceGo.transform.SetParent(_root.transform, false);
            _groundBouncePool = bounceGo.AddComponent<SpriteRenderer>();
            _groundBouncePool.sprite = _ownedUnitSprite;
            if (godRayMat != null)
            {
                _groundBouncePool.sharedMaterial = godRayMat;
            }

            _groundBouncePool.sortingLayerName = "Background";
            _groundBouncePool.sortingOrder = -2;
            _groundBouncePool.enabled = false;

            var lightGo = new GameObject("DawnPersistentExitLight");
            lightGo.transform.SetParent(_root.transform, false);
            _skylightBounce = lightGo.AddComponent<Light2D>();
            _skylightBounce.lightType = Light2D.LightType.Point;
            _skylightBounce.color = DawnCreamGold;
            _skylightBounce.intensity = 0f;
            _skylightBounce.pointLightInnerRadius = 1.8f;
            _skylightBounce.pointLightOuterRadius = 11.2f;
            _skylightBounce.falloffIntensity = 0.78f;
            _skylightBounce.enabled = false;
        }

        public void Show(Vector2 exitBasePos, float floorY, float widenProgress01, float alphaScale)
        {
            if (_root == null)
            {
                return;
            }

            _lastExitBasePos = exitBasePos;
            _lastFloorY = floorY;
            _lastWiden01 = Mathf.Clamp01(widenProgress01);
            _lastAlphaScale = Mathf.Clamp01(alphaScale);
            ApplyVisualState(breathFactor: 1f);
        }

        public void Tick(float unscaledDt)
        {
            if (!IsVisible || _root == null || unscaledDt <= 0f)
            {
                return;
            }

            // Gentle 0.42 Hz living atmospheric cloud-drift shimmer (strictly < 3 Hz flash-safety cap)
            _breathPhase = (_breathPhase + unscaledDt * 0.42f * Mathf.PI * 2f) % (Mathf.PI * 200f);
            float breath = 1f + 0.055f * Mathf.Sin(_breathPhase);
            ApplyVisualState(breath);
        }

        public void HideAll()
        {
            IsVisible = false;
            _lastAlphaScale = 0f;
            for (int i = 0; i < _shafts.Length; i++)
            {
                if (_shafts[i] != null)
                {
                    _shafts[i].enabled = false;
                }
            }

            if (_groundBouncePool != null)
            {
                _groundBouncePool.enabled = false;
            }

            if (_skylightBounce != null)
            {
                _skylightBounce.intensity = 0f;
                _skylightBounce.enabled = false;
            }
        }

        public void Dispose()
        {
            HideAll();
            if (_root != null)
            {
                DestroySafe(_root);
                _root = null;
            }

            DestroySafe(_ownedUnitSprite);
            _ownedUnitSprite = null;
            DestroySafe(_ownedUnitTexture);
            _ownedUnitTexture = null;
            DestroySafe(_ownedGodRayMat);
            _ownedGodRayMat = null;
        }

        private void ApplyVisualState(float breathFactor)
        {
            float baseAlpha = _lastWiden01 * _lastAlphaScale;
            bool show = baseAlpha > 0.01f;
            IsVisible = show;

            // Gentle perceptual curve so settled 0.35f persistent glow remains warm, dreamy, and unclipped
            float visualAlpha = show ? Mathf.Pow(baseAlpha, 0.68f) : 0f;
            float widthScale = Mathf.Lerp(0.68f, 1.0f, _lastWiden01);
            float floorClipY = _lastFloorY + 0.04f;

            for (int i = 0; i < ShaftCount; i++)
            {
                SpriteRenderer sr = _shafts[i];
                if (sr == null) continue;
                sr.enabled = show;
                if (!show) continue;

                float phaseBreath = 1f + 0.045f * Mathf.Sin(_breathPhase + i * 1.45f);
                float worldW = ShaftWidths[i] * widthScale;
                float worldH = ShaftHeights[i];
                Transform tr = sr.transform;
                tr.position = new Vector3(_lastExitBasePos.x + ShaftCenterXOffsets[i], _lastFloorY + ShaftCenterYOffsets[i], 0f);
                tr.rotation = Quaternion.Euler(0f, 0f, ShaftAnglesDeg[i]);
                tr.localScale = ComputeSpriteScale(sr.sprite, worldW, worldH);

                Color shaftColor = i == 0 ? DawnMoonSilver : (i == 1 ? DawnCreamGold : DawnHearthGold);
                float a = Mathf.Clamp01(ShaftPeakAlphas[i] * visualAlpha * phaseBreath);
                sr.color = new Color(shaftColor.r, shaftColor.g, shaftColor.b, a);

                MaterialPropertyBlock mpb = _shaftMpbs[i];
                sr.GetPropertyBlock(mpb);
                mpb.SetColor(ColorPropId, Color.white);
                mpb.SetFloat(ScrollSpeedPropId, ShaftScrollSpeeds[i]);
                mpb.SetFloat(ShimmerStrengthPropId, 0.22f);
                mpb.SetFloat(EdgeSoftnessPropId, 0.30f);
                mpb.SetFloat(FloorClipYPropId, floorClipY);
                mpb.SetFloat(FloorFadeHeightPropId, ShaftFloorFadeBands[i]);
                mpb.SetFloat(ProceduralModePropId, 1.0f);
                sr.SetPropertyBlock(mpb);
            }

            if (_groundBouncePool != null)
            {
                _groundBouncePool.enabled = show;
                if (show)
                {
                    Transform btr = _groundBouncePool.transform;
                    btr.position = new Vector3(_lastExitBasePos.x - 0.35f, _lastFloorY + 0.85f, 0f);
                    btr.rotation = Quaternion.identity;
                    btr.localScale = ComputeSpriteScale(_groundBouncePool.sprite, 8.8f * widthScale, 2.35f);

                    float bounceA = Mathf.Clamp01(0.22f * visualAlpha * breathFactor);
                    _groundBouncePool.color = new Color(DawnBounceGold.r, DawnBounceGold.g, DawnBounceGold.b, bounceA);

                    _groundBouncePool.GetPropertyBlock(_bounceMpb);
                    _bounceMpb.SetColor(ColorPropId, Color.white);
                    _bounceMpb.SetFloat(ScrollSpeedPropId, 0.05f);
                    _bounceMpb.SetFloat(ShimmerStrengthPropId, 0.10f);
                    _bounceMpb.SetFloat(EdgeSoftnessPropId, 0.32f);
                    _bounceMpb.SetFloat(FloorClipYPropId, _lastFloorY - 0.02f);
                    _bounceMpb.SetFloat(FloorFadeHeightPropId, 0.52f);
                    _bounceMpb.SetFloat(ProceduralModePropId, 2.0f);
                    _groundBouncePool.SetPropertyBlock(_bounceMpb);
                }
            }

            if (_skylightBounce != null)
            {
                _skylightBounce.enabled = show;
                if (show)
                {
                    _skylightBounce.transform.position = new Vector3(_lastExitBasePos.x - 1.35f, _lastFloorY + 4.45f, 0f);
                    _skylightBounce.color = Color.Lerp(DawnMoonSilver, DawnHearthGold, 0.72f);
                    _skylightBounce.pointLightInnerRadius = 1.8f;
                    _skylightBounce.pointLightOuterRadius = 11.2f;
                    _skylightBounce.falloffIntensity = 0.78f;
                    _skylightBounce.intensity = 1.15f * baseAlpha * breathFactor;
                }
            }
        }

        private Material ResolveVolumetricMaterial(Material fallbackAdditiveMat)
        {
            Shader resolvedShader = null;
            GameObject existingExitRay = GameObject.Find("ExitRay_PortalShaft");
            if (existingExitRay != null && existingExitRay.TryGetComponent(out SpriteRenderer existingSr) &&
                existingSr.sharedMaterial != null &&
                existingSr.sharedMaterial.shader != null &&
                string.Equals(existingSr.sharedMaterial.shader.name, GodRayShaderName, StringComparison.Ordinal))
            {
                resolvedShader = existingSr.sharedMaterial.shader;
            }

            if (resolvedShader == null)
            {
                resolvedShader = Shader.Find(GodRayShaderName);
            }

            if (resolvedShader != null)
            {
                _ownedGodRayMat = new Material(resolvedShader)
                {
                    name = "Mat_DawnVolumetricExit_Runtime",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _ownedGodRayMat.SetColor(ColorPropId, Color.white);
                _ownedGodRayMat.SetFloat(ScrollSpeedPropId, 0.10f);
                _ownedGodRayMat.SetFloat(ShimmerStrengthPropId, 0.22f);
                _ownedGodRayMat.SetFloat(EdgeSoftnessPropId, 0.30f);
                return _ownedGodRayMat;
            }

            return fallbackAdditiveMat;
        }

        private static Vector3 ComputeSpriteScale(Sprite sprite, float desiredWorldWidth, float desiredWorldHeight)
        {
            if (sprite == null)
            {
                return new Vector3(desiredWorldWidth, desiredWorldHeight, 1f);
            }

            Vector2 size = sprite.bounds.size;
            float sx = size.x > 1e-4f ? desiredWorldWidth / size.x : desiredWorldWidth;
            float sy = size.y > 1e-4f ? desiredWorldHeight / size.y : desiredWorldHeight;
            return new Vector3(sx, sy, 1f);
        }

        private static Sprite BuildPointUnitSprite(out Texture2D texture)
        {
            texture = new Texture2D(UnitQuadSize, UnitQuadSize, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Tex_DawnVolumetricQuad_Point",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[UnitQuadSize * UnitQuadSize];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(255, 255, 255, 255);
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, UnitQuadSize, UnitQuadSize),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: UnitQuadSize);
            sprite.name = "Spr_DawnVolumetricQuad";
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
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
