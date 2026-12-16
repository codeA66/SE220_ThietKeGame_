using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Sequence E (6.00s unscaled): "The False Triumph" exit-door ambush & Storm-Crowned metamorphosis.
    /// Clamps Hero cleanly inside RightArenaWall, auto-collects Vitality Remnant, slams walls/BossDoor,
    /// levitates & dissolves Phase 1 corpse, triggers zenith lightning metamorphosis into Phase 2,
    /// displays "DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực", refills BossHealthBarHud 0->100%,
    /// and supports pause-safe 0.6s Hold-to-Skip single-frame atomic snap.
    /// </summary>
    public sealed class Phase2AwakeningSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;
        public const string TitlePrimaryEn = "DEATH, STORM-CROWNED";
        public const string TitleSubtitleVi = "Tử Thần — Lôi Thực";

        private const float SyncStepFallbackSeconds = 0.05f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float HudLetterboxLiftAnchorY = 0.048f;
        private const float TitleEntranceStartScale = 1.06f;
        private static readonly Color AwakeningFlashColor = new Color(1.0f, 0.86f, 0.35f, 1f);
        private static readonly Color InterludeSkyTint = new Color32(118, 146, 186, 255);
        private static readonly Color InterludeSkyWash = new Color32(22, 34, 56, 118);
        private static readonly Color InterludeFog = new Color32(96, 124, 156, 205);
        private static readonly Color InterludeGlobal = new Color32(146, 166, 196, 255);
        private static readonly Color InterludeBrazier = new Color32(178, 128, 86, 255);
        private static readonly Color InterludeParallaxMidTint = new Color32(138, 158, 194, 255);
        private static readonly Color InterludeGroundMistTint = new Color32(124, 148, 180, 215);
        // parallax_fogBG.png base texture is vivid emerald RGB(124,245,155) at sortingOrder -22
        // IN FRONT OF SkyAtmosphereWash (-39); crush G in AwakeningFog/Stage2AFog and keep
        // SkyWash alpha high so E4/E5 render true plum-void/blood-eclipse (#221024/#542C48)
        // with zero murky olive-green mixing.
        private static readonly Color AwakeningSkyTint = new Color32(220, 74, 136, 255);
        private static readonly Color AwakeningSkyWash = new Color32(34, 16, 36, 215);
        private static readonly Color AwakeningFog = new Color32(172, 46, 118, 175);
        private static readonly Color AwakeningGlobal = new Color32(230, 168, 184, 255);
        private static readonly Color AwakeningBrazier = new Color32(246, 159, 0, 255);
        private static readonly Color AwakeningMoonRayTint = new Color32(242, 182, 156, 255);
        private static readonly Color AwakeningParallaxMidTint = new Color32(184, 96, 138, 255);
        private static readonly Color AwakeningGroundMistTint = new Color32(214, 138, 154, 245);
        private static readonly Color Stage2ASkyTint = new Color32(236, 72, 108, 255);
        private static readonly Color Stage2ASkyWash = new Color32(38, 18, 34, 210);
        private static readonly Color Stage2AFog = new Color32(176, 42, 88, 180);
        private static readonly Color Stage2AGlobal = new Color32(204, 134, 150, 255);
        private static readonly Color Stage2ABrazier = new Color32(246, 159, 0, 255);
        private static readonly Color Stage2AMoonRayTint = new Color32(234, 138, 144, 255);
        private static readonly Color Stage2AParallaxMidTint = new Color32(176, 94, 124, 255);
        private static readonly Color Stage2AGroundMistTint = new Color32(174, 92, 118, 215);
        private static readonly Color EclipseBarFillColor = new Color32(209, 47, 63, 255);   // #D12F3F
        private static readonly Color EclipseBarTrailColor = new Color32(217, 167, 74, 255); // #D9A74A
        private static readonly Color EclipseGoldColor = new Color32(217, 167, 74, 255);     // #D9A74A
        private static readonly Color EclipseWhiteGoldColor = new Color32(255, 246, 214, 255); // #FFF6D6
        private static readonly Color EclipseCrimsonColor = new Color32(209, 47, 63, 255);   // #D12F3F
        private static readonly Color SlamDustColor = new Color(0.76f, 0.72f, 0.66f, 0.68f);

        public sealed class Settings
        {
            public IBossPhase CompletedPhase;
            public IBossPhase NextPhase;
            public DeathBossController Phase1Controller;
            public DeathPhase2Controller Phase2Controller;
            public BossDeathPhase2Data Phase2Data;
            public Transform Phase1Transform;
            public Transform Phase2Transform;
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
            public DeathArenaSkyRig SkyRig;
            public DeathDefeatLightningFx DefeatLightningFx;
            public AudioSource SfxSource;
            public AudioSource VoSource;
            public Light2D BossRimLight;
            public Light2D BossCoreLight;
            public Action<bool> StartPhase2Music;
            public Action<AudioClip, float, float> SwapArenaAmbience;
            public Action<AudioClip, string, string> PlayVo;
            public Action CollectVitalityRemnantIfNeeded;
            public Action ClearStrayProjectiles;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
        }

        private static readonly int FleshColorPropertyId = Shader.PropertyToID("_FleshColor");
        private static readonly Color Phase1CorpseFleshColor = new Color32(237, 251, 255, 255); // #EDFBFF

        private float _skipHoldElapsed;
        private AwakeningRuntimeFx _runtimeFx;
        private SpriteRenderer _swappedPhase1Renderer;
        private Material _savedPhase1Material;
        private MaterialPropertyBlock _phase1DissolveMpb;
        private RectTransform _hudSafeAreaRect;
        private Vector2 _hudSafeAreaOrigAnchorMin;
        private Vector2 _hudSafeAreaOrigAnchorMax;
        private bool _hudSafeAreaLifted;
        private Text _cachedTitleMainText;
        private bool _origMainBestFit;
        private int _origMainMinSize;
        private int _origMainMaxSize;
        private Text _cachedTitleSubText;
        private bool _origSubBestFit;
        private int _origSubMinSize;
        private int _origSubMaxSize;
        private bool _hasSavedTitleTextSettings;

        public bool WasSkipped { get; private set; }
        public bool CompletedSuccessfully { get; private set; }
        public bool MusicStarted { get; private set; }
        public bool AppliedSnap { get; private set; }
        public DeathLightningPalette LastLightningPaletteUsed { get; private set; } = DeathLightningPalette.Phase1SpectralCyan;
        public bool HasActiveRuntimeFx => _runtimeFx != null && _runtimeFx.Root != null;

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            _skipHoldElapsed = 0f;
            WasSkipped = false;
            CompletedSuccessfully = false;
            MusicStarted = false;
            AppliedSnap = false;
            LastLightningPaletteUsed = DeathLightningPalette.Phase1SpectralCyan;
            CleanupRuntimeFx();
            RestoreHudSafeAreaImmediate();
            RestoreTitleTextSettings(settings?.BossTitleCanvasGroup);

            if (settings == null)
            {
                return false;
            }

            bool canceled = false;
            float baseOrtho = ResolveBaseOrthoSize(settings.CameraFollow);
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            float rightWallX = settings.Bounds != null ? settings.Bounds.ArenaRightX + 0.55f : 13.30f;
            Vector2 corpseOrigin = settings.Phase1Transform != null
                ? (Vector2)settings.Phase1Transform.position
                : new Vector2(4.50f, floorY + 0.55f);
            Vector2 awakenAnchor = new Vector2(3.50f, floorY + 2.75f);

            try
            {
                ct.ThrowIfCancellationRequested();

                _runtimeFx = CreateRuntimeFx(settings);

                settings.Player?.EnterTransitionLock();
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);
                settings.Player?.Context?.Bow?.ResetShots();
                settings.ClearStrayProjectiles?.Invoke();
                settings.NextPhase?.PrepareForIntro();

                // Resolve Beat E2 wake lights AFTER PrepareForIntro() (Boss_Death_Phase2 starts inactive in DeathArena,
                // so pre-snapshotted Context lights are null and Phase 2's GameObject remains inactive until Beat E4).
                Light2D e2RimLight = settings.BossRimLight;
                if (e2RimLight == null)
                {
                    Light2D p1Rim = settings.Phase1Controller?.Context?.BossRimLight;
                    e2RimLight = (p1Rim != null && p1Rim.gameObject.activeInHierarchy)
                        ? p1Rim
                        : settings.Phase2Controller?.Context?.BossRimLight;
                }

                Light2D e2CoreLight = settings.BossCoreLight ?? settings.Phase2Controller?.Context?.BossCoreLight;

                if (settings.Phase2Controller != null && settings.Phase2Controller.Context != null)
                {
                    settings.Phase2Controller.Context.SetDissolve(1f, 0.35f);
                    settings.Phase2Controller.Context.SetBossVisualVisible(false);
                }

                // E1 (0.00-0.65s): Suppress lingering Phase 1 cyan starburst/burst FX, clear Phase 1 lightning, collect remnant, clamp Hero <= 11.60u, slam walls/BossDoor + grounded slam dust/embers
                settings.Phase2Controller?.Context?.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
                settings.DefeatLightningFx?.ClearImmediate();
                settings.CollectVitalityRemnantIfNeeded?.Invoke();
                ClampHeroInsideAmbushZone(settings);
                CloseWallsAndDoor(settings, animateWalls: true);
                settings.SkyRig?.SetAtmosphere(
                    0.55f,
                    InterludeSkyTint,
                    InterludeSkyWash,
                    InterludeFog,
                    InterludeGlobal,
                    0.62f,
                    InterludeBrazier,
                    0.30f,
                    parallaxMidTint: InterludeParallaxMidTint,
                    groundMistTint: InterludeGroundMistTint,
                    suppressPhase1BurstFx: true);
                settings.Letterbox?.Show(BossCinematicLetterboxOverlay.DefaultShowDurationSeconds, showSkipPrompt: true);
                settings.CameraFollow?.BeginFocusOverride(new Vector2(12.40f, floorY + 2.20f), 0.18f, baseOrtho * 0.90f);
                settings.CameraFollow?.Punch(Vector2.left, 0.34f, 0.22f);
                settings.CameraFollow?.Shake(0.32f, 0.28f);

                if (settings.Phase2Data != null)
                {
                    PlaySfx(settings, settings.Phase2Data.Audio.DoorSlamSfx, 0.90f);
                    settings.PlayVo?.Invoke(
                        settings.Phase2Data.Audio.AmbushMockVo,
                        "vo_boss2_ambush_mock",
                        "[Cửa sắt sập] Ngươi tưởng mộ đá giữ nổi ta sao?");
                }

                await WaitSkippableAsync(
                    settings,
                    0.65f,
                    ct,
                    progress => _runtimeFx?.UpdateWallSlamBurst(new Vector2(rightWallX, floorY + 0.08f), progress));

                _runtimeFx?.HideWallSlamBurst();

                // E2 (0.65-1.55s): Whip-drag camera left to fallen Phase 1 corpse + Hero turns left + rim/core wake + ash pull
                if (!WasSkipped)
                {
                    ClampHeroInsideAmbushZone(settings, faceLeft: true);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(4.50f, floorY + 1.85f), 0.42f, baseOrtho * 0.88f);
                    if (e2CoreLight != null)
                    {
                        e2CoreLight.enabled = true;
                        e2CoreLight.color = EclipseGoldColor;
                        e2CoreLight.intensity = 0.25f;
                    }

                    if (e2RimLight != null)
                    {
                        e2RimLight.enabled = true;
                        e2RimLight.color = EclipseGoldColor;
                        e2RimLight.intensity = 0.65f;
                    }

                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.CorpseLevitateSfx, 0.80f);
                        PlaySfx(settings, settings.Phase2Data.Audio.HeartbeatRiserSfx, 0.85f);
                        if (settings.Phase2Data.Audio.EclipseStormAmbience != null)
                        {
                            settings.SwapArenaAmbience?.Invoke(settings.Phase2Data.Audio.EclipseStormAmbience, 0.45f, 1.2f);
                        }
                    }

                    bool firedE2Tremor = false;
                    await WaitSkippableAsync(
                        settings,
                        0.90f,
                        ct,
                        progress =>
                        {
                            float eased = progress * progress * (3f - 2f * progress);
                            if (e2CoreLight != null)
                            {
                                e2CoreLight.intensity = Mathf.Lerp(0.25f, 0.65f, eased);
                            }

                            if (e2RimLight != null)
                            {
                                e2RimLight.intensity = Mathf.Lerp(0.65f, 1.40f, eased);
                            }

                            if (!firedE2Tremor && progress >= 0.65f)
                            {
                                firedE2Tremor = true;
                                settings.CameraFollow?.Shake(0.08f, 0.30f);
                            }

                            _runtimeFx?.UpdateCorpseWakePull(corpseOrigin, floorY, progress);
                        });
                }

                // E3 (1.55-2.75s): Eased vertical levitation + subtle tremor + crimson-gold energy tethers & floor debris pull + Phase 1 dissolve (0 -> 1)
                if (!WasSkipped)
                {
                    SwapPhase1ToDissolveMaterial(settings);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(4.00f, floorY + 3.30f), 0.55f, baseOrtho * 0.92f);
                    await WaitSkippableAsync(
                        settings,
                        1.20f,
                        ct,
                        progress =>
                        {
                            float eased = CubicEaseInOut(progress);
                            float tremorDamp = Mathf.Sin(progress * Mathf.PI) * (1f - 0.55f * progress);
                            float tremorX = Mathf.Sin(progress * 14.0f) * 0.075f * tremorDamp;
                            float tremorY = Mathf.Cos(progress * 11.0f) * 0.045f * tremorDamp;
                            Vector2 pos = Vector2.Lerp(corpseOrigin, awakenAnchor, eased) + new Vector2(tremorX, tremorY);
                            if (settings.Phase1Transform != null)
                            {
                                settings.Phase1Transform.position = new Vector3(pos.x, pos.y, settings.Phase1Transform.position.z);
                            }

                            settings.Phase1Controller?.Context?.Animator?.SetDissolve(eased, 0.35f);
                            _runtimeFx?.UpdateLevitationTethers(corpseOrigin, pos, floorY, progress);
                            settings.SkyRig?.SetAtmosphere(
                                Mathf.Lerp(0.55f, 1.80f, eased),
                                Color.Lerp(InterludeSkyTint, AwakeningSkyTint, eased),
                                Color.Lerp(InterludeSkyWash, AwakeningSkyWash, eased),
                                Color.Lerp(InterludeFog, AwakeningFog, eased),
                                Color.Lerp(InterludeGlobal, AwakeningGlobal, eased),
                                Mathf.Lerp(0.62f, 0.74f, eased),
                                Color.Lerp(InterludeBrazier, AwakeningBrazier, eased),
                                Mathf.Lerp(0.30f, 0.42f, eased),
                                Color.Lerp(InterludeGlobal, AwakeningMoonRayTint, eased),
                                Color.Lerp(InterludeParallaxMidTint, AwakeningParallaxMidTint, eased),
                                Color.Lerp(InterludeGroundMistTint, AwakeningGroundMistTint, eased),
                                suppressPhase1BurstFx: true);
                        });
                }

                _runtimeFx?.HideLevitationTethers();

                // E4 (2.75-3.65s): Crimson-Gold Eclipse zenith bolt metamorphosis strike + ground shockwave + swap P1 -> P2 + 150 BPM DSP music
                if (!WasSkipped)
                {
                    settings.SkyRig?.SetAtmosphere(
                        1.80f,
                        AwakeningSkyTint,
                        AwakeningSkyWash,
                        AwakeningFog,
                        AwakeningGlobal,
                        0.74f,
                        AwakeningBrazier,
                        0.42f,
                        AwakeningMoonRayTint,
                        AwakeningParallaxMidTint,
                        AwakeningGroundMistTint,
                        suppressPhase1BurstFx: true);
                    HidePhase1Corpse(settings, floorY);
                    ShowPhase2AtAnchor(settings, awakenAnchor, dissolve: 1f, applyStageVisuals: false);
                    settings.CameraFollow?.BeginFocusOverride(awakenAnchor, 0.16f, baseOrtho * 0.84f);
                    settings.HitStop?.Slow(0.28f, 0.25f);
                    settings.CameraFollow?.Punch(Vector2.down, 0.38f, 0.26f);
                    settings.CameraFollow?.Shake(0.42f, 0.38f);
                    LastLightningPaletteUsed = DeathLightningPalette.Phase2CrimsonGoldEclipse;
                    settings.DefeatLightningFx?.PlayStrike(
                        awakenAnchor,
                        awakenAnchor + new Vector2(0f, 6.0f),
                        DeathDefeatLightningFx.DefaultStrikeDurationSeconds,
                        DeathLightningPalette.Phase2CrimsonGoldEclipse);
                    settings.ScreenFlashOverlay?.TryPulse(AwakeningFlashColor, 0.24f, 0.52f);

                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.EclipseDropSfx, 0.95f);
                        settings.PlayVo?.Invoke(
                            settings.Phase2Data.Audio.AwakeningRoarVo,
                            "vo_boss2_awakening_roar",
                            "[Sấm nổ] CHIÊM NGƯỠNG NHẬT THỰC!");
                    }

                    StartMusicOnce(settings, skipIntro: false);
                    await WaitSkippableAsync(
                        settings,
                        0.90f,
                        ct,
                        progress =>
                        {
                            // Swift smooth top-down materialization (verticalBias 0.90) so no blocky noise band lingers over Death's waist
                            float matT = Mathf.Clamp01(progress / 0.44f);
                            float matEase = 1f - (1f - matT) * (1f - matT);
                            settings.Phase2Controller?.Context?.SetDissolve(1f - matEase, 0.90f);
                            _runtimeFx?.UpdateStrikeShockwave(awakenAnchor, floorY, progress);
                        });
                }

                _runtimeFx?.HideStrikeShockwave();

                // E5 (3.65-5.05s): Title Card ("DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực") + HUD Eclipse Refill 0->100% cleanly above letterbox/skip pill
                if (!WasSkipped)
                {
                    ApplyPhase2TitleTexts(settings.BossTitleCanvasGroup, settings.Phase2Data);
                    SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, TitleEntranceStartScale);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(6.60f, floorY + 3.45f), 0.50f, baseOrtho * 1.04f);

                    if (settings.BossHealthBarHud != null && settings.NextPhase != null)
                    {
                        CacheAndLiftHudSafeArea(settings.BossHealthBarHud, 1f);
                        settings.BossHealthBarHud.SetPhaseTheme(EclipseBarFillColor, EclipseBarTrailColor);
                        settings.BossHealthBarHud.Bind(settings.NextPhase.Health, settings.NextPhase.DisplayName);
                        settings.BossHealthBarHud.SetRefillFraction(0f);
                        settings.BossHealthBarHud.SetVisible(true, immediate: false);
                    }

                    await WaitSkippableAsync(
                        settings,
                        1.40f,
                        ct,
                        progress =>
                        {
                            // Crisp 0.20s ease-in, 1.00s hold, 0.20s ease-out on Title Card
                            float titleAlpha;
                            float titleScale = 1f;
                            if (progress < 0.143f)
                            {
                                float tIn = Mathf.Clamp01(progress / 0.143f);
                                float easeIn = 1f - Mathf.Pow(1f - tIn, 3f);
                                titleAlpha = easeIn;
                                titleScale = Mathf.Lerp(TitleEntranceStartScale, 1f, easeIn);
                            }
                            else if (progress > 0.857f)
                            {
                                float tOut = Mathf.Clamp01((1f - progress) / 0.143f);
                                titleAlpha = tOut * tOut;
                            }
                            else
                            {
                                titleAlpha = 1f;
                            }

                            SetTitleCardVisual(settings.BossTitleCanvasGroup, titleAlpha, titleScale);

                            // Smooth 0.85s cubic ease-out Boss HP refill (0% -> 100%)
                            float refill = Mathf.Clamp01((progress - 0.10f) / 0.61f);
                            float easedRefill = 1f - Mathf.Pow(1f - refill, 3f);
                            settings.BossHealthBarHud?.SetRefillFraction(easedRefill);

                            // Settle sky colors cleanly from Awakening plum-void into Stage 2A blood-eclipse wine across E5
                            // while preserving the 1.80x Sequence E vortex speed contract (Stage 2A combat sets 1.45x on BeginCombat).
                            settings.SkyRig?.SetAtmosphere(
                                1.80f,
                                Color.Lerp(AwakeningSkyTint, Stage2ASkyTint, easedRefill),
                                Color.Lerp(AwakeningSkyWash, Stage2ASkyWash, easedRefill),
                                Color.Lerp(AwakeningFog, Stage2AFog, easedRefill),
                                Color.Lerp(AwakeningGlobal, Stage2AGlobal, easedRefill),
                                Mathf.Lerp(0.74f, 0.70f, easedRefill),
                                Color.Lerp(AwakeningBrazier, Stage2ABrazier, easedRefill),
                                Mathf.Lerp(0.42f, 0.36f, easedRefill),
                                Color.Lerp(AwakeningMoonRayTint, Stage2AMoonRayTint, easedRefill),
                                Color.Lerp(AwakeningParallaxMidTint, Stage2AParallaxMidTint, easedRefill),
                                Color.Lerp(AwakeningGroundMistTint, Stage2AGroundMistTint, easedRefill),
                                suppressPhase1BurstFx: true);
                        });
                }

                // E6-E7 (5.05-6.00s): Retract letterbox, settle Boss HP bar down to gameplay rest, glide camera back to Hero/combat
                if (!WasSkipped)
                {
                    SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, 1f);
                    settings.Letterbox?.Hide(BossCinematicLetterboxOverlay.DefaultHideDurationSeconds);
                    settings.CameraFollow?.EndFocusOverride(0.45f);
                    await WaitSkippableAsync(
                        settings,
                        0.95f,
                        ct,
                        progress =>
                        {
                            float settle = 1f - Mathf.Clamp01(progress / 0.40f);
                            float easedSettle = settle * settle;
                            ApplyHudSafeAreaLift(easedSettle);
                        });
                }

                if (WasSkipped)
                {
                    ApplySnapToPhase2Combat(settings);
                }
                else
                {
                    HidePhase1Corpse(settings, floorY);
                    ShowPhase2AtAnchor(settings, awakenAnchor, dissolve: 0f);
                }

                CompletedSuccessfully = true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                RestorePhase1Material(settings);
                CleanupRuntimeFx();
                RestoreHudSafeAreaImmediate();
                SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, 1f);
                RestoreTitleTextSettings(settings.BossTitleCanvasGroup);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);

                bool snapImmediately = WasSkipped || canceled || ct.IsCancellationRequested || settings.WaitUnscaled != null;
                if (snapImmediately)
                {
                    settings.Letterbox?.ResetImmediate();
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

        public void ApplySnapToPhase2Combat(Settings settings)
        {
            if (settings == null)
            {
                return;
            }

            AppliedSnap = true;
            CleanupRuntimeFx();
            RestoreHudSafeAreaImmediate();
            RestoreTitleTextSettings(settings.BossTitleCanvasGroup);
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            Vector2 awakenAnchor = new Vector2(3.50f, floorY + 2.75f);

            settings.Phase2Controller?.Context?.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
            settings.CollectVitalityRemnantIfNeeded?.Invoke();
            ClampHeroInsideAmbushZone(settings, faceLeft: true);
            HidePhase1Corpse(settings, floorY);
            ShowPhase2AtAnchor(settings, awakenAnchor, dissolve: 0f);
            CloseWallsAndDoor(settings, animateWalls: false);
            settings.SkyRig?.SetAtmosphere(
                1.80f,
                Stage2ASkyTint,
                Stage2ASkyWash,
                Stage2AFog,
                Stage2AGlobal,
                0.66f,
                Stage2ABrazier,
                0.34f,
                Stage2AMoonRayTint,
                Stage2AParallaxMidTint,
                Stage2AGroundMistTint,
                suppressPhase1BurstFx: true);
            settings.DefeatLightningFx?.ClearImmediate();
            settings.ScreenFlashOverlay?.ClearImmediate();
            settings.Letterbox?.ResetImmediate();
            SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, 1f);

            if (settings.BossHealthBarHud != null && settings.NextPhase != null)
            {
                settings.BossHealthBarHud.SetPhaseTheme(EclipseBarFillColor, EclipseBarTrailColor);
                settings.BossHealthBarHud.Bind(settings.NextPhase.Health, settings.NextPhase.DisplayName);
                settings.BossHealthBarHud.SetRefillFraction(1f);
                settings.BossHealthBarHud.SetVisible(true, immediate: true);
            }

            BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
            settings.CameraFollow?.EndFocusOverride(0f);
            settings.CameraFollow?.SnapToTarget();
            StartMusicOnce(settings, skipIntro: true);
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

        private void StartMusicOnce(Settings settings, bool skipIntro)
        {
            if (MusicStarted)
            {
                return;
            }

            MusicStarted = true;
            settings.StartPhase2Music?.Invoke(skipIntro);
        }

        private static void ClampHeroInsideAmbushZone(Settings settings, bool faceLeft = false)
        {
            if (settings.Player == null)
            {
                return;
            }

            float maxSafeX = settings.Bounds != null
                ? Mathf.Min(BossEncounterController.AmbushHeroClampMaxX, settings.Bounds.ArenaRightX - 1.15f)
                : BossEncounterController.AmbushHeroClampMaxX;
            Vector3 pos = settings.Player.transform.position;
            if (pos.x > maxSafeX || faceLeft)
            {
                settings.Player.TeleportTo(new Vector2(Mathf.Min(pos.x, maxSafeX), pos.y), faceLeft ? -1 : 0);
            }
        }

        private static void CloseWallsAndDoor(Settings settings, bool animateWalls)
        {
            settings.LeftArenaWall?.Close(animate: animateWalls, playSfx: false);
            settings.RightArenaWall?.Close(animate: animateWalls, playSfx: false);
            settings.LockBossDoor?.Invoke();
        }

        private void SwapPhase1ToDissolveMaterial(Settings settings)
        {
            if (_swappedPhase1Renderer != null)
            {
                return;
            }

            SpriteRenderer p1Sr = settings?.Phase1Controller?.Context?.Animator?.SpriteRenderer;
            Material dissolveMat = settings?.Phase2Data?.Vfx?.DissolveLitMaterial;
            if (p1Sr == null || dissolveMat == null || p1Sr.sharedMaterial == dissolveMat)
            {
                return;
            }

            _swappedPhase1Renderer = p1Sr;
            _savedPhase1Material = p1Sr.sharedMaterial;
            p1Sr.sharedMaterial = dissolveMat;

            _phase1DissolveMpb ??= new MaterialPropertyBlock();
            p1Sr.GetPropertyBlock(_phase1DissolveMpb);
            _phase1DissolveMpb.SetColor(FleshColorPropertyId, Phase1CorpseFleshColor);
            p1Sr.SetPropertyBlock(_phase1DissolveMpb);
        }

        private void RestorePhase1Material(Settings settings)
        {
            settings?.Phase1Controller?.Context?.Animator?.SetDissolve(0f, 0.35f);
            if (_swappedPhase1Renderer != null)
            {
                if (_savedPhase1Material != null)
                {
                    _swappedPhase1Renderer.sharedMaterial = _savedPhase1Material;
                }

                _swappedPhase1Renderer = null;
                _savedPhase1Material = null;
            }
        }

        private void HidePhase1Corpse(Settings settings, float floorY)
        {
            RestorePhase1Material(settings);
            if (settings.Phase1Controller?.Context != null)
            {
                settings.Phase1Controller.Context.SetBossCorpseOnGround(false, floorY);
                settings.Phase1Controller.Context.SetBossVisualVisible(false);
            }

            if (settings.Phase1Transform != null)
            {
                settings.Phase1Transform.gameObject.SetActive(false);
            }
        }

        private static void ShowPhase2AtAnchor(Settings settings, Vector2 anchor, float dissolve, bool applyStageVisuals = true)
        {
            if (settings.Phase2Transform != null)
            {
                settings.Phase2Transform.gameObject.SetActive(true);
                settings.Phase2Transform.position = new Vector3(anchor.x, anchor.y, settings.Phase2Transform.position.z);
            }

            if (settings.Phase2Controller?.Context != null)
            {
                settings.Phase2Controller.Context.Motor?.SnapTo(anchor);
                settings.Phase2Controller.Context.Motor?.SetFacing(1);
                settings.Phase2Controller.Context.Animator?.SetFacing(1);
                settings.Phase2Controller.Context.Animator?.PlayState("p2_idle", 1f);
                settings.Phase2Controller.Context.SetDissolve(dissolve, 0.35f);
                settings.Phase2Controller.Context.SetBossVisualVisible(true);
                if (applyStageVisuals)
                {
                    settings.Phase2Controller.Context.ApplyStageVisuals(DeathPhase2Stage.Stage2A);
                }
                if (settings.Phase2Controller.Context.HurtboxCollider != null)
                {
                    settings.Phase2Controller.Context.HurtboxCollider.enabled = true;
                }
            }
        }

        private void ApplyPhase2TitleTexts(CanvasGroup titleGroup, BossDeathPhase2Data phase2Data)
        {
            if (titleGroup == null)
            {
                return;
            }

            string mainTitle = phase2Data != null && !string.IsNullOrEmpty(phase2Data.DisplayName)
                ? phase2Data.DisplayName
                : TitlePrimaryEn;
            string subTitle = phase2Data != null && !string.IsNullOrEmpty(phase2Data.SubtitleVi)
                ? phase2Data.SubtitleVi
                : TitleSubtitleVi;

            Transform mainTr = titleGroup.transform.Find("TitleText");
            if (mainTr != null && mainTr.TryGetComponent(out Text mainText))
            {
                if (!_hasSavedTitleTextSettings)
                {
                    _cachedTitleMainText = mainText;
                    _origMainBestFit = mainText.resizeTextForBestFit;
                    _origMainMinSize = mainText.resizeTextMinSize;
                    _origMainMaxSize = mainText.resizeTextMaxSize;
                }

                mainText.text = mainTitle;
                mainText.resizeTextForBestFit = true;
                mainText.resizeTextMinSize = 18;
                mainText.resizeTextMaxSize = 48;
            }

            Transform subTr = titleGroup.transform.Find("SubtitleText");
            if (subTr != null && subTr.TryGetComponent(out Text subText))
            {
                if (!_hasSavedTitleTextSettings)
                {
                    _cachedTitleSubText = subText;
                    _origSubBestFit = subText.resizeTextForBestFit;
                    _origSubMinSize = subText.resizeTextMinSize;
                    _origSubMaxSize = subText.resizeTextMaxSize;
                }

                subText.text = subTitle;
                subText.resizeTextForBestFit = true;
                subText.resizeTextMinSize = 14;
                subText.resizeTextMaxSize = 24;
            }

            _hasSavedTitleTextSettings = true;
        }

        private void RestoreTitleTextSettings(CanvasGroup titleGroup)
        {
            if (!_hasSavedTitleTextSettings)
            {
                return;
            }

            if (_cachedTitleMainText != null)
            {
                _cachedTitleMainText.resizeTextForBestFit = _origMainBestFit;
                _cachedTitleMainText.resizeTextMinSize = _origMainMinSize;
                _cachedTitleMainText.resizeTextMaxSize = _origMainMaxSize;
            }

            if (_cachedTitleSubText != null)
            {
                _cachedTitleSubText.resizeTextForBestFit = _origSubBestFit;
                _cachedTitleSubText.resizeTextMinSize = _origSubMinSize;
                _cachedTitleSubText.resizeTextMaxSize = _origSubMaxSize;
            }

            if (titleGroup != null)
            {
                titleGroup.transform.localScale = Vector3.one;
            }

            _cachedTitleMainText = null;
            _cachedTitleSubText = null;
            _hasSavedTitleTextSettings = false;
        }

        private void CacheAndLiftHudSafeArea(BossHealthBarHud hud, float liftFraction01)
        {
            if (hud == null)
            {
                return;
            }

            if (!_hudSafeAreaLifted)
            {
                Transform safeTr = hud.transform.Find("SafeAreaContainer");
                if (safeTr is RectTransform safeRt)
                {
                    _hudSafeAreaRect = safeRt;
                    _hudSafeAreaOrigAnchorMin = safeRt.anchorMin;
                    _hudSafeAreaOrigAnchorMax = safeRt.anchorMax;
                    _hudSafeAreaLifted = true;
                }
            }

            ApplyHudSafeAreaLift(liftFraction01);
        }

        private void ApplyHudSafeAreaLift(float liftFraction01)
        {
            if (!_hudSafeAreaLifted || _hudSafeAreaRect == null)
            {
                return;
            }

            float dy = HudLetterboxLiftAnchorY * Mathf.Clamp01(liftFraction01);
            _hudSafeAreaRect.anchorMin = new Vector2(_hudSafeAreaOrigAnchorMin.x, _hudSafeAreaOrigAnchorMin.y + dy);
            _hudSafeAreaRect.anchorMax = new Vector2(_hudSafeAreaOrigAnchorMax.x, _hudSafeAreaOrigAnchorMax.y + dy);
        }

        private void RestoreHudSafeAreaImmediate()
        {
            if (_hudSafeAreaLifted && _hudSafeAreaRect != null)
            {
                _hudSafeAreaRect.anchorMin = _hudSafeAreaOrigAnchorMin;
                _hudSafeAreaRect.anchorMax = _hudSafeAreaOrigAnchorMax;
            }

            _hudSafeAreaRect = null;
            _hudSafeAreaLifted = false;
        }

        private static void SetTitleCardVisual(CanvasGroup titleGroup, float alpha, float scale)
        {
            if (titleGroup == null)
            {
                return;
            }

            titleGroup.alpha = Mathf.Clamp01(alpha);
            titleGroup.blocksRaycasts = false;
            titleGroup.interactable = false;
            float s = Mathf.Max(0.5f, scale);
            titleGroup.transform.localScale = new Vector3(s, s, 1f);
        }

        private static float CubicEaseInOut(float t)
        {
            float c = Mathf.Clamp01(t);
            return c < 0.5f
                ? 4f * c * c * c
                : 1f - Mathf.Pow(-2f * c + 2f, 3f) * 0.5f;
        }

        private AwakeningRuntimeFx CreateRuntimeFx(Settings settings)
        {
            Material sharedAddMat = settings.DefeatLightningFx != null && settings.DefeatLightningFx.PrimaryBolt != null
                ? settings.DefeatLightningFx.PrimaryBolt.sharedMaterial
                : null;
            return new AwakeningRuntimeFx(sharedAddMat);
        }

        private void CleanupRuntimeFx()
        {
            if (_runtimeFx != null)
            {
                _runtimeFx.Dispose();
                _runtimeFx = null;
            }
        }

        private sealed class AwakeningRuntimeFx
        {
            private const int SlamStreakCount = 8;
            private const int TetherCount = 3;
            private const int TetherPoints = 7;
            private const int DebrisStreakCount = 6;

            private readonly Material _ownedFallbackMat;
            private readonly Material _lineMat;
            private readonly LineRenderer[] _slamStreaks = new LineRenderer[SlamStreakCount];
            private readonly SpriteRenderer _slamColumnGlow;
            private readonly LineRenderer[] _tethers = new LineRenderer[TetherCount];
            private readonly Vector3[] _tetherBuf = new Vector3[TetherPoints];
            private readonly LineRenderer[] _debrisStreaks = new LineRenderer[DebrisStreakCount];
            private readonly SpriteRenderer _groundShockRingSr;
            private readonly SpriteRenderer _groundShockGlowSr;
            private readonly SpriteRenderer _zenithCoronaRingSr;
            private readonly SpriteRenderer _zenithAuraGlowSr;

            public GameObject Root { get; private set; }

            public AwakeningRuntimeFx(Material sharedAddMat)
            {
                Root = new GameObject("__Phase2AwakeningRuntimeFx");
                if (sharedAddMat != null)
                {
                    _lineMat = sharedAddMat;
                }
                else
                {
                    Shader fallback = Shader.Find("Sprites/Default");
                    if (fallback != null)
                    {
                        _ownedFallbackMat = new Material(fallback);
                        _lineMat = _ownedFallbackMat;
                    }
                }

                _slamColumnGlow = CreateSoftSprite("SlamFlashColumn", Phase2VfxProceduralSprites.SoftColumn, "VFX", 34);
                for (int i = 0; i < SlamStreakCount; i++)
                {
                    _slamStreaks[i] = CreateLine($"SlamDebris_{i}", 35, 0.14f, 0.03f, loop: false);
                }

                for (int i = 0; i < TetherCount; i++)
                {
                    _tethers[i] = CreateLine($"LevitationTether_{i}", 34, 0.13f, 0.04f, loop: false);
                }

                for (int i = 0; i < DebrisStreakCount; i++)
                {
                    _debrisStreaks[i] = CreateLine($"DebrisPull_{i}", 33, 0.09f, 0.02f, loop: false);
                }

                // Feathered radial shockwaves (zero hard edges, corona aura sits behind Actors sortingOrder 16 so Death's silhouette stays razor-crisp!)
                _groundShockRingSr = CreateSoftSprite("GroundShockwaveRing", Phase2VfxProceduralSprites.SoftRing, "VFX", 32);
                _groundShockGlowSr = CreateSoftSprite("GroundShockwaveGlow", Phase2VfxProceduralSprites.SoftGlow, "VFX", 31);
                _zenithCoronaRingSr = CreateSoftSprite("ZenithCoronaRing", Phase2VfxProceduralSprites.SoftRing, "Actors", 16);
                _zenithAuraGlowSr = CreateSoftSprite("ZenithAuraGlow", Phase2VfxProceduralSprites.SoftGlow, "Actors", 15);
            }

            public void UpdateWallSlamBurst(Vector2 wallBasePos, float progress)
            {
                if (Root == null)
                {
                    return;
                }

                float p = Mathf.Clamp01(progress);
                float easeOut = 1f - Mathf.Pow(1f - p, 3f);
                float alpha = (1f - p) * (1f - p);

                if (_slamColumnGlow != null)
                {
                    _slamColumnGlow.enabled = alpha > 0.02f;
                    float h = Mathf.Lerp(2.2f, 7.4f, easeOut);
                    _slamColumnGlow.transform.position = new Vector3(wallBasePos.x - 0.15f, wallBasePos.y + h * 0.5f, 0f);
                    _slamColumnGlow.transform.localScale = new Vector3(Mathf.Lerp(0.85f, 1.55f, easeOut), h, 1f);
                    _slamColumnGlow.color = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, 0.55f * alpha);
                }

                for (int i = 0; i < SlamStreakCount; i++)
                {
                    LineRenderer lr = _slamStreaks[i];
                    if (lr == null) continue;
                    lr.enabled = alpha > 0.02f;
                    bool isEmber = (i & 1) == 1;
                    float angleDeg = 108f + i * 9.5f;
                    float rad = angleDeg * Mathf.Deg2Rad;
                    float speed = isEmber ? (2.6f + (i % 3) * 0.9f) : (1.8f + (i % 4) * 0.55f);
                    float dist = speed * easeOut;
                    float trailLen = isEmber ? 0.55f : 0.85f;
                    Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                    Vector2 head = wallBasePos + dir * dist + new Vector2(0f, -0.45f * p * p);
                    Vector2 tail = wallBasePos + dir * Mathf.Max(0f, dist - trailLen * (1f - 0.5f * p));
                    head.y = Mathf.Max(wallBasePos.y, head.y);
                    tail.y = Mathf.Max(wallBasePos.y, tail.y);

                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(tail.x, tail.y, 0f));
                    lr.SetPosition(1, new Vector3(head.x, head.y, 0f));
                    Color c = isEmber ? EclipseGoldColor : SlamDustColor;
                    lr.startColor = new Color(c.r, c.g, c.b, c.a * alpha * 0.35f);
                    lr.endColor = new Color(c.r, c.g, c.b, c.a * alpha);
                }
            }

            public void HideWallSlamBurst()
            {
                if (_slamColumnGlow != null) _slamColumnGlow.enabled = false;
                for (int i = 0; i < _slamStreaks.Length; i++)
                {
                    if (_slamStreaks[i] != null) _slamStreaks[i].enabled = false;
                }
            }

            public void UpdateCorpseWakePull(Vector2 corpsePos, float floorY, float progress)
            {
                if (Root == null)
                {
                    return;
                }

                float p = Mathf.Clamp01(progress);
                float alpha = Mathf.Sin(p * Mathf.PI) * 0.72f;
                for (int i = 0; i < DebrisStreakCount; i++)
                {
                    LineRenderer lr = _debrisStreaks[i];
                    if (lr == null) continue;
                    lr.enabled = alpha > 0.02f;
                    float side = (i % 2 == 0 ? -1f : 1f) * (1.2f + (i / 2) * 0.85f);
                    Vector2 start = new Vector2(corpsePos.x + side, floorY + 0.06f);
                    Vector2 cur = Vector2.Lerp(start, corpsePos + new Vector2(0f, 0.25f), p * p);
                    Vector2 prev = Vector2.Lerp(start, corpsePos + new Vector2(0f, 0.25f), Mathf.Max(0f, p * p - 0.16f));
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(prev.x, prev.y, 0f));
                    lr.SetPosition(1, new Vector3(cur.x, cur.y, 0f));
                    lr.startColor = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, 0.2f * alpha);
                    lr.endColor = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, alpha);
                }
            }

            public void UpdateLevitationTethers(Vector2 corpseOrigin, Vector2 currentPos, float floorY, float progress)
            {
                if (Root == null)
                {
                    return;
                }

                float p = Mathf.Clamp01(progress);
                float intensity = Mathf.Sin(p * Mathf.PI * 0.92f) * Mathf.Lerp(0.55f, 1.0f, p);

                for (int t = 0; t < TetherCount; t++)
                {
                    LineRenderer lr = _tethers[t];
                    if (lr == null) continue;
                    lr.enabled = intensity > 0.02f;
                    float xOff = (t - 1) * 1.45f;
                    Vector2 basePt = new Vector2(corpseOrigin.x + xOff, floorY + 0.06f);
                    Vector2 topPt = currentPos + new Vector2(xOff * 0.22f, 0.15f);

                    for (int k = 0; k < TetherPoints; k++)
                    {
                        float f = k / (float)(TetherPoints - 1);
                        Vector2 pt = Vector2.Lerp(basePt, topPt, f);
                        float arch = Mathf.Sin(f * Mathf.PI);
                        float jag = Mathf.Sin((f * 3.5f + p * 2.2f + t * 1.7f) * Mathf.PI) * 0.26f * arch;
                        pt.x += jag;
                        _tetherBuf[k] = new Vector3(pt.x, pt.y, 0f);
                    }

                    lr.positionCount = TetherPoints;
                    lr.SetPositions(_tetherBuf);
                    lr.startColor = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, 0.30f * intensity);
                    lr.endColor = new Color(EclipseWhiteGoldColor.r, EclipseWhiteGoldColor.g, EclipseWhiteGoldColor.b, 0.92f * intensity);
                }

                for (int i = 0; i < DebrisStreakCount; i++)
                {
                    LineRenderer lr = _debrisStreaks[i];
                    if (lr == null) continue;
                    lr.enabled = intensity > 0.02f;
                    float cycle = (p * 1.4f + i * 0.17f) % 1f;
                    float xSpread = ((i % 2 == 0 ? -1f : 1f) * (0.65f + (i / 2) * 0.55f)) * (1f - 0.55f * cycle);
                    float yHead = Mathf.Lerp(floorY + 0.08f, currentPos.y + 0.35f, cycle * cycle);
                    float yTail = Mathf.Max(floorY + 0.05f, yHead - 0.42f);
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(currentPos.x + xSpread, yTail, 0f));
                    lr.SetPosition(1, new Vector3(currentPos.x + xSpread * 0.75f, yHead, 0f));
                    float a = Mathf.Sin(cycle * Mathf.PI) * intensity;
                    lr.startColor = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, 0.25f * a);
                    lr.endColor = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, 0.90f * a);
                }
            }

            public void HideLevitationTethers()
            {
                for (int i = 0; i < _tethers.Length; i++)
                {
                    if (_tethers[i] != null) _tethers[i].enabled = false;
                }

                for (int i = 0; i < _debrisStreaks.Length; i++)
                {
                    if (_debrisStreaks[i] != null) _debrisStreaks[i].enabled = false;
                }
            }

            public void UpdateStrikeShockwave(Vector2 anchorPos, float floorY, float progress)
            {
                if (Root == null)
                {
                    return;
                }

                float p = Mathf.Clamp01(progress);
                float ease = 1f - Mathf.Pow(1f - p, 2.5f);
                float alpha = (1f - p) * (1f - p);

                // Feathered grounded elliptical shockwave & ember bounce on FloorY beneath metamorphosis
                if (_groundShockRingSr != null)
                {
                    _groundShockRingSr.enabled = alpha > 0.02f;
                    float diamX = Mathf.Lerp(1.8f, 9.2f, ease);
                    float diamY = Mathf.Lerp(0.42f, 1.35f, ease);
                    _groundShockRingSr.transform.position = new Vector3(anchorPos.x, floorY + 0.12f, 0f);
                    _groundShockRingSr.transform.localScale = new Vector3(diamX, diamY, 1f);
                    Color c = Color.Lerp(EclipseWhiteGoldColor, EclipseCrimsonColor, p * 0.72f);
                    c.a = 0.72f * alpha;
                    _groundShockRingSr.color = c;
                }

                if (_groundShockGlowSr != null)
                {
                    _groundShockGlowSr.enabled = alpha > 0.02f;
                    float glowW = Mathf.Lerp(2.4f, 6.2f, ease);
                    _groundShockGlowSr.transform.position = new Vector3(anchorPos.x, floorY + 0.18f, 0f);
                    _groundShockGlowSr.transform.localScale = new Vector3(glowW, 1.45f, 1f);
                    _groundShockGlowSr.color = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, 0.42f * alpha);
                }

                // Soft feathered circular corona & aura strictly behind Actors so Death's silhouette stays unobstructed
                if (_zenithCoronaRingSr != null)
                {
                    _zenithCoronaRingSr.enabled = alpha > 0.02f;
                    float diam = Mathf.Lerp(1.6f, 6.8f, ease);
                    _zenithCoronaRingSr.transform.position = new Vector3(anchorPos.x, anchorPos.y, 0f);
                    _zenithCoronaRingSr.transform.localScale = new Vector3(diam, diam, 1f);
                    Color c = Color.Lerp(EclipseGoldColor, EclipseCrimsonColor, p);
                    c.a = 0.58f * alpha;
                    _zenithCoronaRingSr.color = c;
                }

                if (_zenithAuraGlowSr != null)
                {
                    _zenithAuraGlowSr.enabled = alpha > 0.02f;
                    float diam = Mathf.Lerp(2.2f, 5.0f, ease);
                    _zenithAuraGlowSr.transform.position = new Vector3(anchorPos.x, anchorPos.y, 0f);
                    _zenithAuraGlowSr.transform.localScale = new Vector3(diam, diam, 1f);
                    _zenithAuraGlowSr.color = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, 0.34f * alpha);
                }
            }

            public void HideStrikeShockwave()
            {
                if (_groundShockRingSr != null) _groundShockRingSr.enabled = false;
                if (_groundShockGlowSr != null) _groundShockGlowSr.enabled = false;
                if (_zenithCoronaRingSr != null) _zenithCoronaRingSr.enabled = false;
                if (_zenithAuraGlowSr != null) _zenithAuraGlowSr.enabled = false;
            }

            public void Dispose()
            {
                if (Root != null)
                {
                    DestroySafe(Root);
                    Root = null;
                }

                if (_ownedFallbackMat != null)
                {
                    DestroySafe(_ownedFallbackMat);
                }
            }

            private SpriteRenderer CreateSoftSprite(string name, Sprite sprite, string sortingLayerName, int sortingOrder)
            {
                var go = new GameObject(name);
                go.transform.SetParent(Root.transform, false);
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                sr.sharedMaterial = _lineMat;
                sr.sortingLayerName = sortingLayerName;
                sr.sortingOrder = sortingOrder;
                sr.enabled = false;
                return sr;
            }

            private LineRenderer CreateLine(string name, int sortingOrder, float startWidth, float endWidth, bool loop)
            {
                var go = new GameObject(name);
                go.transform.SetParent(Root.transform, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = loop;
                lr.numCapVertices = 2;
                lr.numCornerVertices = 2;
                lr.startWidth = startWidth;
                lr.endWidth = endWidth;
                lr.sortingLayerName = "VFX";
                lr.sortingOrder = sortingOrder;
                lr.sharedMaterial = _lineMat;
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
