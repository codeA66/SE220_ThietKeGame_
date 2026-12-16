using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Sequence E (6.00s unscaled): "The False Triumph" exit-door ambush & Storm-Crowned metamorphosis.
    /// Beat timing: E1=0.65s, E2=0.85s, E3=0.85s, E3b Ma=0.40s [2.35-2.75s], E4=0.90s [2.75-3.65s],
    /// E5=1.40s [3.65-5.05s], E6=0.95s [5.05-6.00s].
    /// At E4 (t=2.75s), schedules Phase 2 V5 intro (+0.05s lead + 3.200s intro = 6.000s 0ms combat drop).
    /// Drives Boss & Hero acting under AnimatorUpdateMode.UnscaledTime (pause-safe), lifts BossHealthBarHud
    /// by 0.072f to clear letterbox for the 5-pip Storm Charge Arc, and uses strictly pixel VFX / URP2D materials.
    /// </summary>
    public sealed class Phase2AwakeningSequence
    {
        public const float HoldToSkipDurationSeconds = 0.6f;
        public const float PostCutsceneGraceSeconds = 0.5f;
        public const float AwakenAnchorHeightY = 3.45f;
        public const float CombatAnchorHeightY = 2.95f;
        public const float HudLetterboxLiftAnchorY = 0.072f;
        public const string TitlePrimaryEn = "DEATH, STORM-CROWNED";
        public const string TitleSubtitleVi = "Tử Thần — Lôi Thực";

        private const float SyncStepFallbackSeconds = 0.05f;
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float TitleEntranceStartScale = 1.06f;
        private const float AwakeningFlashAlpha = 0.58f;
        private const float AwakeningFlashDuration = 0.22f;
        private const float CorpseLurchHeightY = 0.55f;
        private const float E4SecondaryStrikeProgress = 0.14f / 0.90f;
        private const float E5LandingSlamProgress = 0.38f;

        private static readonly Color AwakeningFlashColor = new Color32(255, 240, 198, 255);    // #FFF0C6 warm ivory-gold flash
        private static readonly Color InterludeSkyTint = new Color32(118, 146, 186, 255);
        private static readonly Color InterludeSkyWash = new Color32(22, 34, 56, 118);
        private static readonly Color InterludeFog = new Color32(96, 124, 156, 205);
        private static readonly Color InterludeGlobal = new Color32(146, 166, 196, 255);
        private static readonly Color InterludeBrazier = new Color32(178, 128, 86, 255);
        private static readonly Color InterludeParallaxMidTint = new Color32(138, 158, 194, 255);
        private static readonly Color InterludeGroundMistTint = new Color32(124, 148, 180, 215);

        private static readonly Color EclipseBarFillColor = new Color32(209, 47, 63, 255);      // #D12F3F
        private static readonly Color EclipseBarTrailColor = new Color32(217, 167, 74, 255);    // #D9A74A
        private static readonly Color EclipseGoldColor = new Color32(217, 167, 74, 255);        // #D9A74A
        private static readonly Color EclipseWhiteGoldColor = new Color32(255, 246, 214, 255);  // #FFF6D6
        private static readonly Color EclipseCrimsonColor = new Color32(209, 47, 63, 255);      // #D12F3F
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
            public VfxSpawner VfxSpawner;
            public AudioSource SfxSource;
            public AudioSource VoSource;
            public Light2D BossRimLight;
            public Light2D BossCoreLight;
            public Action<bool> StartPhase2Music;
            public Action<AudioClip, float, float> SwapArenaAmbience;
            public Action<AudioClip, string, string> PlayVo;
            public Action CollectVitalityRemnantIfNeeded;
            public Action ClearStrayProjectiles;
            public Func<bool> CanRestorePlayerHudAndControl;
            public Action<bool> StopCutsceneAudioAndVo;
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
        private Animator _unscaledPhase1Animator;
        private Animator _unscaledPhase2Animator;
        private float _savedPhase1AnimSpeed = 1f;
        private float _savedPhase2AnimSpeed = 1f;
        private bool _animatorsPausedForMenu;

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
            RestoreBossAnimators();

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
            Vector2 awakenAnchor = new Vector2(3.50f, floorY + AwakenAnchorHeightY);
            Vector2 combatAnchor = new Vector2(3.50f, floorY + CombatAnchorHeightY);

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

                EnableUnscaledBossAnimators(settings);

                // Resolve Beat E2 wake lights AFTER PrepareForIntro() (Boss_Death_Phase2 starts inactive in DeathArena).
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

                // E1 (0.00-0.65s): Cut ambience, single DoorSlamSfx + caption, AmbushMockVo, Hero Flinch + scripted backstep facing +1
                settings.Phase2Controller?.Context?.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
                settings.DefeatLightningFx?.ClearImmediate();
                settings.CollectVitalityRemnantIfNeeded?.Invoke();
                float clampedX = ClampHeroInsideAmbushZone(settings);
                settings.Player?.SetCutscenePose(PlayerCutscenePose.Flinch);
                settings.Player?.BeginScriptedBackstep(clampedX - 0.35f, lockedFacing: 1, speedMultiplier: 0.65f);
                CloseWallsAndDoor(settings, animateWalls: true);
                settings.SwapArenaAmbience?.Invoke(null, 0f, 0.06f);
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
                    PlaySfx(settings, settings.Phase2Data.Audio.DoorSlamSfx, 0.90f, "sfx_boss2_door_slam", "[Cổng sắt sập mạnh]");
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

                // E2 (0.65-1.50s): Whip-drag left, Hero faces -1 + BraceCrouch, prone corpse horizontal shudder & golden fracture (0..0.45),
                // then violent +0.55u hover-twitch lurch + floor ash/lightning bursts (0.45..1.00); risers finish by 2.25s
                Vector2 e3AscentOrigin = corpseOrigin;
                float e3StartTiltDeg = -4f;
                if (!WasSkipped)
                {
                    ClampHeroInsideAmbushZone(settings, faceLeft: true);
                    settings.Player?.SetCutscenePose(PlayerCutscenePose.BraceCrouch);
                    settings.Phase1Controller?.Context?.Animator?.PlayState("stun", 1f);
                    Transform p1VisualTr = ResolvePhase1VisualTransform(settings);
                    float p1InitialZDeg = p1VisualTr != null ? p1VisualTr.localEulerAngles.z : 0f;
                    if (p1InitialZDeg > 180f)
                    {
                        p1InitialZDeg -= 360f;
                    }

                    settings.CameraFollow?.BeginFocusOverride(new Vector2(corpseOrigin.x, floorY + 1.85f), 0.42f, baseOrtho * 0.88f);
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
                        PlaySfx(settings, settings.Phase2Data.Audio.CorpseLevitateSfx, 0.80f, "sfx_boss2_corpse_levitate", "[Xác Tử Thần trỗi dậy]");
                        PlaySfx(settings, settings.Phase2Data.Audio.HeartbeatRiserSfx, 0.85f, "sfx_boss2_heartbeat_riser", "[Nhịp tim dồn dập]");
                    }

                    bool firedE2LurchBurst = false;
                    bool firedE2Tremor = false;
                    await WaitSkippableAsync(
                        settings,
                        0.85f,
                        ct,
                        progress =>
                        {
                            Vector2 curCorpsePos = corpseOrigin;
                            float curTiltDeg;

                            if (progress < 0.45f)
                            {
                                float u = progress / 0.45f;
                                float shudderAmp = Mathf.Lerp(0.04f, 0.14f, u);
                                float shudderX = Mathf.Sin(progress * 96f) * shudderAmp;
                                float shudderY = Mathf.Cos(progress * 64f) * (0.025f * u);
                                curCorpsePos = corpseOrigin + new Vector2(shudderX, shudderY);
                                curTiltDeg = p1InitialZDeg + Mathf.Sin(progress * 82f) * (5.5f * u);

                                if (e2CoreLight != null)
                                {
                                    float crackPulse = 0.5f + 0.5f * Mathf.Sin(progress * 42f);
                                    e2CoreLight.color = Color.Lerp(EclipseGoldColor, EclipseWhiteGoldColor, 0.35f * u);
                                    e2CoreLight.intensity = Mathf.Lerp(0.25f, 0.90f, u) + 0.14f * crackPulse * u;
                                }

                                if (e2RimLight != null)
                                {
                                    e2RimLight.color = Color.Lerp(EclipseGoldColor, EclipseWhiteGoldColor, 0.25f * u);
                                    e2RimLight.intensity = Mathf.Lerp(0.65f, 1.50f, u);
                                }
                            }
                            else
                            {
                                float u = (progress - 0.45f) / 0.55f;
                                if (!firedE2LurchBurst)
                                {
                                    firedE2LurchBurst = true;
                                    SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DissolveAshVfx, new Vector2(corpseOrigin.x, floorY + 0.35f), 1.15f);
                                    SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, new Vector2(corpseOrigin.x, floorY + 0.25f), 1.0f);
                                    settings.CameraFollow?.Punch(Vector2.up, 0.16f, 0.14f);
                                }

                                float liftEase = 1f - Mathf.Pow(1f - u, 3f);
                                float twitchY = Mathf.Sin(u * Mathf.PI * 3.5f) * 0.05f * (1f - 0.5f * u);
                                float twitchX = Mathf.Sin(u * 44f) * 0.06f * (1f - 0.45f * u);
                                curCorpsePos = corpseOrigin + new Vector2(twitchX, CorpseLurchHeightY * liftEase + twitchY);

                                // Sharp tilt jerk lifting prone silhouette toward upright ascension
                                float uprightKick = u < 0.35f
                                    ? Mathf.Lerp(p1InitialZDeg, 10f, u / 0.35f)
                                    : Mathf.Lerp(10f, e3StartTiltDeg, (u - 0.35f) / 0.65f);
                                curTiltDeg = uprightKick;

                                if (e2CoreLight != null)
                                {
                                    e2CoreLight.color = Color.Lerp(EclipseGoldColor, EclipseWhiteGoldColor, 0.35f + 0.25f * u);
                                    e2CoreLight.intensity = Mathf.Lerp(0.90f, 1.30f, u);
                                }

                                if (e2RimLight != null)
                                {
                                    e2RimLight.color = Color.Lerp(EclipseGoldColor, EclipseCrimsonColor, 0.30f * u);
                                    e2RimLight.intensity = Mathf.Lerp(1.50f, 1.85f, u);
                                }
                            }

                            if (settings.Phase1Transform != null)
                            {
                                settings.Phase1Transform.position = new Vector3(curCorpsePos.x, curCorpsePos.y, settings.Phase1Transform.position.z);
                            }

                            if (p1VisualTr != null)
                            {
                                p1VisualTr.localRotation = Quaternion.Euler(0f, 0f, curTiltDeg);
                            }

                            if (!firedE2Tremor && progress >= 0.65f)
                            {
                                firedE2Tremor = true;
                                settings.CameraFollow?.Shake(0.14f, 0.28f);
                            }

                            e3AscentOrigin = curCorpsePos;
                            _runtimeFx?.UpdateCorpseWakePull(curCorpsePos, floorY, progress);
                        });

                    _runtimeFx?.HideCorpseWakeFracture();
                }

                // E3 (1.50-2.35s): Continuous zoom-in (0.88x -> 0.80x) as dissolving corpse ascends to awakenAnchor,
                // double DissolveAshVfx bursts, crimson-gold sky lightning flickers, and rising Core/Rim light surge
                if (!WasSkipped)
                {
                    SwapPhase1ToDissolveMaterial(settings);
                    settings.Phase1Controller?.Context?.Animator?.PlayState("scream", 1f);
                    Transform p1VisualTr = ResolvePhase1VisualTransform(settings);
                    SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DissolveAshVfx, e3AscentOrigin + new Vector2(0f, 0.55f), 1.20f);

                    settings.CameraFollow?.BeginFocusOverride(awakenAnchor, 0.78f, baseOrtho * 0.80f);
                    bool firedMidAscentBurst = false;
                    await WaitSkippableAsync(
                        settings,
                        0.85f,
                        ct,
                        progress =>
                        {
                            float eased = CubicEaseInOut(progress);
                            float tremorDamp = Mathf.Sin(progress * Mathf.PI) * (1f - 0.55f * progress);
                            float tremorX = Mathf.Sin(progress * 14.0f) * 0.07f * tremorDamp;
                            float tremorY = Mathf.Cos(progress * 11.0f) * 0.04f * tremorDamp;
                            Vector2 pos = Vector2.Lerp(e3AscentOrigin, awakenAnchor, eased) + new Vector2(tremorX, tremorY);
                            if (settings.Phase1Transform != null)
                            {
                                settings.Phase1Transform.position = new Vector3(pos.x, pos.y, settings.Phase1Transform.position.z);
                            }

                            if (p1VisualTr != null)
                            {
                                p1VisualTr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(e3StartTiltDeg, 0f, eased));
                            }

                            if (!firedMidAscentBurst && progress >= 0.52f)
                            {
                                firedMidAscentBurst = true;
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DissolveAshVfx, pos + new Vector2(0f, 0.35f), 1.40f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, pos, 1.10f);
                                settings.CameraFollow?.Shake(0.12f, 0.20f);
                            }

                            // Two photosafe (<= 2.5 Hz) crimson-gold sky lightning flickers during ascension
                            float flickerA = Mathf.Exp(-Mathf.Pow((progress - 0.32f) / 0.08f, 2f));
                            float flickerB = Mathf.Exp(-Mathf.Pow((progress - 0.76f) / 0.07f, 2f));
                            float skyFlicker = Mathf.Clamp01(Mathf.Max(flickerA, flickerB));

                            if (e2CoreLight != null)
                            {
                                e2CoreLight.enabled = true;
                                e2CoreLight.color = Color.Lerp(EclipseGoldColor, EclipseWhiteGoldColor, 0.60f + 0.40f * eased);
                                e2CoreLight.intensity = Mathf.Lerp(1.30f, 2.40f, eased) + 0.35f * skyFlicker;
                            }

                            if (e2RimLight != null)
                            {
                                e2RimLight.enabled = true;
                                e2RimLight.color = Color.Lerp(EclipseGoldColor, EclipseCrimsonColor, 0.30f + 0.70f * eased);
                                e2RimLight.intensity = Mathf.Lerp(1.85f, 2.45f, eased) + 0.30f * skyFlicker;
                            }

                            settings.Phase1Controller?.Context?.Animator?.SetDissolve(eased, 0.35f);
                            _runtimeFx?.UpdateLevitationTethers(corpseOrigin, pos, floorY, progress, skyFlicker);
                            var awakenPal = Phase2AtmospherePalettes.Awakening;
                            Color vortexTint = Color.Lerp(
                                Color.Lerp(InterludeSkyTint, awakenPal.VortexTint, eased),
                                EclipseGoldColor,
                                skyFlicker * 0.28f);
                            Color moonKeyCol = Color.Lerp(
                                Color.Lerp(InterludeGlobal, awakenPal.MoonKeyColor, eased),
                                EclipseWhiteGoldColor,
                                skyFlicker * 0.55f);
                            settings.SkyRig?.SetAtmosphere(
                                Mathf.Lerp(0.55f, awakenPal.SpeedMultiplier, eased),
                                vortexTint,
                                Color.Lerp(InterludeSkyWash, awakenPal.SkyWashColor, eased),
                                Color.Lerp(InterludeFog, awakenPal.FogColor, eased),
                                Color.Lerp(InterludeGlobal, awakenPal.GlobalLightColor, eased),
                                Mathf.Lerp(0.62f, awakenPal.GlobalLightIntensity, eased) + 0.16f * skyFlicker,
                                Color.Lerp(InterludeBrazier, awakenPal.BrazierColor, eased),
                                Mathf.Lerp(0.30f, awakenPal.MoonRayAlpha, eased) + 0.20f * skyFlicker,
                                Color.Lerp(InterludeGlobal, awakenPal.MoonRayTint, eased),
                                Color.Lerp(InterludeParallaxMidTint, awakenPal.ParallaxMidTint, eased),
                                Color.Lerp(InterludeGroundMistTint, awakenPal.GroundMistTint, eased),
                                suppressPhase1BurstFx: true,
                                moonKeyIntensityOverride: Mathf.Lerp(0.85f, awakenPal.MoonKeyIntensity, eased) + 0.55f * skyFlicker,
                                moonKeyColorOverride: moonKeyCol);
                        });
                }

                _runtimeFx?.HideLevitationTethers();

                // E3b (2.35-2.75s, 0.40s Ma vacuum): Total sonic stillness, 0 shake, tight 0.79x hold,
                // hypnotic micro-implosion core glint (2.4 -> 0.35 -> snap 2.8 at p=0.95) + pre-explosion darkening pulse
                if (!WasSkipped)
                {
                    settings.SfxSource?.Stop();
                    settings.SwapArenaAmbience?.Invoke(null, 0.02f, 0.04f);
                    settings.CameraFollow?.BeginFocusOverride(awakenAnchor, 0.34f, baseOrtho * 0.79f);
                    await WaitSkippableAsync(
                        settings,
                        0.40f,
                        ct,
                        progress =>
                        {
                            float coreIntensity;
                            float rimIntensity;
                            float darkDip;
                            if (progress < 0.95f)
                            {
                                float contractT = Mathf.Clamp01(progress / 0.88f);
                                float easeIn = contractT * contractT;
                                coreIntensity = Mathf.Lerp(2.40f, 0.35f, easeIn);
                                rimIntensity = Mathf.Lerp(2.45f, 0.45f, easeIn);
                                darkDip = Mathf.Sin(Mathf.Clamp01(progress / 0.95f) * Mathf.PI * 0.85f);
                            }
                            else
                            {
                                coreIntensity = 2.80f;
                                rimIntensity = 2.65f;
                                darkDip = 0f;
                            }

                            if (e2CoreLight != null)
                            {
                                e2CoreLight.enabled = true;
                                e2CoreLight.color = progress >= 0.95f ? EclipseWhiteGoldColor : EclipseGoldColor;
                                e2CoreLight.intensity = coreIntensity;
                            }

                            if (e2RimLight != null)
                            {
                                e2RimLight.enabled = true;
                                e2RimLight.color = progress >= 0.95f ? EclipseGoldColor : EclipseCrimsonColor;
                                e2RimLight.intensity = rimIntensity;
                            }

                            var awakenPal = Phase2AtmospherePalettes.Awakening;
                            float snapBoost = progress >= 0.95f ? 0.14f : 0f;
                            settings.SkyRig?.SetAtmosphere(
                                awakenPal.SpeedMultiplier * Mathf.Lerp(1f, 0.45f, darkDip),
                                awakenPal.VortexTint,
                                awakenPal.SkyWashColor,
                                awakenPal.FogColor,
                                awakenPal.GlobalLightColor,
                                Mathf.Lerp(awakenPal.GlobalLightIntensity, 0.52f, darkDip) + snapBoost,
                                awakenPal.BrazierColor,
                                Mathf.Lerp(awakenPal.MoonRayAlpha, 0.22f, darkDip),
                                awakenPal.MoonRayTint,
                                awakenPal.ParallaxMidTint,
                                awakenPal.GroundMistTint,
                                suppressPhase1BurstFx: true,
                                moonKeyIntensityOverride: Mathf.Lerp(awakenPal.MoonKeyIntensity, 0.65f, darkDip) + snapBoost * 2.2f,
                                moonKeyColorOverride: progress >= 0.95f ? EclipseWhiteGoldColor : awakenPal.MoonKeyColor);

                            _runtimeFx?.UpdateMaImplosion(awakenAnchor, progress);
                        });
                }

                _runtimeFx?.HideMaImplosion();

                // E4 (2.75-3.65s): Restore P1 rotation & hide corpse; reveal P2 with Stage 2A lights; "p2_awaken" -> "p2_overdrive_scream";
                // warm ivory-gold flash a=0.58 / 0.22s; dual sky-splitting storm strikes (t=0 & t+0.14s); heavy hitstop/punch/shake + CloakEmbers(32);
                // StartMusicOnce(skipIntro: false) (2.75 + 0.05 + 3.200 = 6.000s!) THEN SwapArenaAmbience(EclipseStormAmbience)
                if (!WasSkipped)
                {
                    Phase2AtmospherePalettes.Awakening.ApplyTo(settings.SkyRig, suppressPhase1BurstFx: true);
                    HidePhase1Corpse(settings, floorY);
                    ShowPhase2AtAnchor(settings, awakenAnchor, dissolve: 1f, applyStageVisuals: false, enableStage2ALights: true);
                    settings.Phase2Controller?.Context?.Animator?.PlayState("p2_awaken", 1f);
                    settings.Player?.SetCutscenePose(PlayerCutscenePose.Flinch);

                    settings.CameraFollow?.BeginFocusOverride(awakenAnchor, 0.16f, baseOrtho * 0.82f);
                    settings.HitStop?.Slow(0.22f, 0.32f);
                    settings.CameraFollow?.Punch(Vector2.down, 0.46f, 0.28f);
                    settings.CameraFollow?.Shake(0.52f, 0.38f);
                    LastLightningPaletteUsed = DeathLightningPalette.Phase2CrimsonGoldEclipse;
                    settings.DefeatLightningFx?.PlayStrike(
                        awakenAnchor,
                        awakenAnchor + new Vector2(0f, 6.0f),
                        DeathDefeatLightningFx.DefaultStrikeDurationSeconds,
                        DeathLightningPalette.Phase2CrimsonGoldEclipse);
                    settings.ScreenFlashOverlay?.TryPulse(AwakeningFlashColor, AwakeningFlashDuration, AwakeningFlashAlpha);
                    SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.OverdriveWaveVfx, awakenAnchor, 1.75f);
                    SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, new Vector2(awakenAnchor.x, floorY + 0.25f), 1.65f);
                    settings.Phase2Controller?.Context?.BurstCloakEmbers(32);

                    StartMusicOnce(settings, skipIntro: false);
                    if (settings.Phase2Data != null)
                    {
                        if (settings.Phase2Data.Audio.EclipseStormAmbience != null)
                        {
                            settings.SwapArenaAmbience?.Invoke(settings.Phase2Data.Audio.EclipseStormAmbience, 0.35f, 0.85f);
                        }

                        PlaySfx(settings, settings.Phase2Data.Audio.EclipseDropSfx, 0.95f, "sfx_boss2_eclipse_drop", "[Nhật Thực giáng lâm]", AudioPriority.Critical);
                        settings.PlayVo?.Invoke(
                            settings.Phase2Data.Audio.AwakeningRoarVo,
                            "vo_boss2_awakening_roar",
                            "[Sấm nổ] CHIÊM NGƯỠNG NHẬT THỰC!");
                    }

                    bool firedSecondaryStormStrike = false;
                    bool switchedToOverdriveScream = false;
                    await WaitSkippableAsync(
                        settings,
                        0.90f,
                        ct,
                        progress =>
                        {
                            float matT = Mathf.Clamp01(progress / 0.44f);
                            float matEase = 1f - (1f - matT) * (1f - matT);
                            settings.Phase2Controller?.Context?.SetDissolve(1f - matEase, 0.90f);

                            if (!firedSecondaryStormStrike && progress >= E4SecondaryStrikeProgress)
                            {
                                firedSecondaryStormStrike = true;
                                Vector2 secondaryImpact = awakenAnchor + new Vector2(0.85f, -0.30f);
                                settings.DefeatLightningFx?.PlayStrike(
                                    secondaryImpact,
                                    awakenAnchor + new Vector2(1.45f, 6.4f),
                                    DeathDefeatLightningFx.DefaultStrikeDurationSeconds * 0.85f,
                                    DeathLightningPalette.Phase2CrimsonGoldEclipse);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, new Vector2(secondaryImpact.x, floorY + 0.25f), 1.35f);
                                settings.CameraFollow?.Punch(Vector2.down, 0.20f, 0.14f);
                                if (settings.Phase2Data != null && settings.Phase2Data.Audio.LightningStrikeSfxB != null)
                                {
                                    PlaySfx(settings, settings.Phase2Data.Audio.LightningStrikeSfxB, 0.68f);
                                }
                            }

                            if (!switchedToOverdriveScream && progress >= 0.52f)
                            {
                                switchedToOverdriveScream = true;
                                settings.Phase2Controller?.Context?.Animator?.PlayState("p2_overdrive_scream", 1f);
                            }

                            _runtimeFx?.UpdateStrikeShockwave(awakenAnchor, floorY, progress);
                        });
                }

                _runtimeFx?.HideStrikeShockwave();

                // E5 (3.65-5.05s): Tight camera during ease-in slam drop onto combatAnchor (p=0..0.38) -> DiveSlamVfx + punch/shake,
                // THEN smooth pull-out to (6.60, floorY+3.45) 1.04x as Title Card + HUD (lifted 0.072f) + HP refill sweep in!
                if (!WasSkipped)
                {
                    ApplyPhase2TitleTexts(settings.BossTitleCanvasGroup, settings.Phase2Data);
                    SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, TitleEntranceStartScale);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(combatAnchor.x + 0.45f, floorY + 2.95f), 0.24f, baseOrtho * 0.86f);

                    if (settings.BossHealthBarHud != null && settings.NextPhase != null)
                    {
                        int stormMax = settings.Phase2Data != null ? settings.Phase2Data.StormChargeRequiredForUlt : 5;
                        CacheAndLiftHudSafeArea(settings.BossHealthBarHud, 1f);
                        settings.BossHealthBarHud.SetPhaseTheme(EclipseBarFillColor, EclipseBarTrailColor);
                        settings.BossHealthBarHud.Bind(settings.NextPhase.Health, settings.NextPhase.DisplayName);
                        settings.BossHealthBarHud.SetRefillFraction(0f);
                        settings.BossHealthBarHud.SetStormCharge(0, stormMax, immediate: true);
                        settings.BossHealthBarHud.SetStormChargeVisible(true);
                        settings.BossHealthBarHud.SetVisible(true, immediate: false);
                    }

                    bool firedLandingSlam = false;
                    bool firedRefillAudio = false;
                    await WaitSkippableAsync(
                        settings,
                        1.40f,
                        ct,
                        progress =>
                        {
                            // Ease-in slam descent from AwakenAnchor (3.45) to CombatAnchor (2.95) over p = 0..0.38
                            if (progress < E5LandingSlamProgress)
                            {
                                float slamT = Mathf.Clamp01(progress / E5LandingSlamProgress);
                                float slamEase = slamT * slamT * slamT;
                                Vector2 bossPos = Vector2.Lerp(awakenAnchor, combatAnchor, slamEase);
                                PositionPhase2Transform(settings, bossPos);
                                SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, TitleEntranceStartScale);
                                settings.BossHealthBarHud?.SetRefillFraction(0f);
                                return;
                            }

                            if (!firedLandingSlam)
                            {
                                firedLandingSlam = true;
                                PositionPhase2Transform(settings, combatAnchor);
                                settings.Phase2Controller?.TriggerVisualSquash(1.14f, 0.86f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.DiveSlamVfx, new Vector2(combatAnchor.x, floorY + 0.12f), 1.35f);
                                SpawnPixelVfx(settings, settings.Phase2Data?.Vfx?.LightningSparksVfx, new Vector2(combatAnchor.x, floorY + 0.20f), 1.15f);
                                settings.CameraFollow?.Punch(Vector2.down, 0.30f, 0.18f);
                                settings.CameraFollow?.Shake(0.26f, 0.20f);
                                settings.CameraFollow?.BeginFocusOverride(new Vector2(6.60f, floorY + 3.45f), 0.58f, baseOrtho * 1.04f);
                                if (settings.Phase2Data != null && settings.Phase2Data.Audio.PlungeSlamSfx != null)
                                {
                                    PlaySfx(settings, settings.Phase2Data.Audio.PlungeSlamSfx, 0.68f);
                                }
                            }

                            float postLandT = Mathf.Clamp01((progress - E5LandingSlamProgress) / (1f - E5LandingSlamProgress));
                            if (postLandT < 0.60f)
                            {
                                _runtimeFx?.UpdateStrikeShockwave(combatAnchor, floorY, postLandT / 0.60f);
                            }
                            else
                            {
                                _runtimeFx?.HideStrikeShockwave();
                            }

                            // Crisp Title Card sweep after landing: 0.38..0.50 ease-in, 0.50..0.86 full hold, 0.86..1.00 ease-out
                            float titleAlpha;
                            float titleScale = 1f;
                            if (progress < 0.50f)
                            {
                                float tIn = Mathf.Clamp01((progress - E5LandingSlamProgress) / (0.50f - E5LandingSlamProgress));
                                float easeIn = 1f - Mathf.Pow(1f - tIn, 3f);
                                titleAlpha = easeIn;
                                titleScale = Mathf.Lerp(TitleEntranceStartScale, 1f, easeIn);
                            }
                            else if (progress > 0.86f)
                            {
                                float tOut = Mathf.Clamp01((1f - progress) / 0.14f);
                                titleAlpha = tOut * tOut;
                            }
                            else
                            {
                                titleAlpha = 1f;
                            }

                            SetTitleCardVisual(settings.BossTitleCanvasGroup, titleAlpha, titleScale);

                            // Smooth cubic ease-out Boss HP refill (0% -> 100% over p=0.38..0.78) + Silent-Action #10 shimmer audio
                            if (!firedRefillAudio)
                            {
                                firedRefillAudio = true;
                                CombatAudioHub.TryPlay(SfxId.ChestHeal, 0.65f);
                                if (settings.Phase2Data != null && settings.Phase2Data.Audio.BlinkChargeSfx != null)
                                {
                                    PlaySfx(settings, settings.Phase2Data.Audio.BlinkChargeSfx, 0.55f, "sfx_boss2_hp_refill", "[Năng lượng Nhật Thực tràn đầy]");
                                }
                            }

                            float refill = Mathf.Clamp01((progress - E5LandingSlamProgress) / 0.40f);
                            float easedRefill = 1f - Mathf.Pow(1f - refill, 3f);
                            settings.BossHealthBarHud?.SetRefillFraction(easedRefill);

                            // Settle Awakening sky into Stage 2A blood-eclipse wine across E5 (preserve 1.80x vortex contract)
                            Phase2AtmospherePalettes.BeatPalette.Lerp(
                                Phase2AtmospherePalettes.Awakening,
                                Phase2AtmospherePalettes.Stage2A,
                                easedRefill).ApplyTo(settings.SkyRig, suppressPhase1BurstFx: true);
                        });

                    _runtimeFx?.HideStrikeShockwave();
                    if (!WasSkipped)
                    {
                        PositionPhase2Transform(settings, combatAnchor);
                        settings.BossHealthBarHud?.SetRefillFraction(1f);
                        Phase2AtmospherePalettes.Stage2A.ApplyTo(settings.SkyRig, suppressPhase1BurstFx: true);
                    }
                }

                // E6 (5.05-6.00s): Boss "p2_lance_load" -> "p2_idle", Hero steps forward & clears pose, letterbox retracts -> t=6.000s combat handoff!
                if (!WasSkipped)
                {
                    SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, 1f);
                    settings.Phase2Controller?.Context?.Animator?.PlayState("p2_lance_load", 1f);
                    settings.Player?.ClearCutscenePose();
                    if (settings.Player != null)
                    {
                        float minWalkX = settings.Bounds != null ? settings.Bounds.ArenaLeftX + 2.0f : -10.0f;
                        float stepTargetX = Mathf.Max(minWalkX, settings.Player.transform.position.x - 0.55f);
                        settings.Player.BeginScriptedWalk(stepTargetX, speedMultiplier: 0.42f);
                    }

                    settings.Letterbox?.Hide(BossCinematicLetterboxOverlay.DefaultHideDurationSeconds);
                    settings.CameraFollow?.EndFocusOverride(0.45f);
                    bool switchedToIdle = false;
                    await WaitSkippableAsync(
                        settings,
                        0.95f,
                        ct,
                        progress =>
                        {
                            if (!switchedToIdle && progress >= 0.45f)
                            {
                                switchedToIdle = true;
                                settings.Phase2Controller?.Context?.Animator?.PlayState("p2_idle", 1f);
                            }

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
                    ShowPhase2AtAnchor(settings, combatAnchor, dissolve: 0f);
                    settings.Player?.ClearCutscenePose();
                }

                CompletedSuccessfully = true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                RestorePhase1VisualRotation(settings);
                RestorePhase1Material(settings);
                RestoreBossAnimators();
                CleanupRuntimeFx();
                RestoreHudSafeAreaImmediate();
                SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, 1f);
                RestoreTitleTextSettings(settings.BossTitleCanvasGroup);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
                settings.Player?.ClearCutscenePose();

                bool snapImmediately = WasSkipped || canceled || ct.IsCancellationRequested || settings.WaitUnscaled != null;
                if (snapImmediately)
                {
                    settings.Letterbox?.ResetImmediate();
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

        public void ApplySnapToPhase2Combat(Settings settings)
        {
            if (settings == null)
            {
                return;
            }

            AppliedSnap = true;
            RestorePhase1VisualRotation(settings);
            RestoreBossAnimators();
            CleanupRuntimeFx();
            RestoreHudSafeAreaImmediate();
            RestoreTitleTextSettings(settings.BossTitleCanvasGroup);
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            Vector2 combatAnchor = new Vector2(3.50f, floorY + CombatAnchorHeightY);

            settings.StopCutsceneAudioAndVo?.Invoke(false);
            settings.ClearStrayProjectiles?.Invoke();
            settings.Player?.ClearCutscenePose();
            settings.Phase2Controller?.Context?.SuppressPhase1LingeringFx(clearActiveVfxPool: true);
            settings.CollectVitalityRemnantIfNeeded?.Invoke();
            ClampHeroInsideAmbushZone(settings, faceLeft: true);
            HidePhase1Corpse(settings, floorY);
            ShowPhase2AtAnchor(settings, combatAnchor, dissolve: 0f);
            CloseWallsAndDoor(settings, animateWalls: false);
            Phase2AtmospherePalettes.Stage2A.ApplyTo(settings.SkyRig, suppressPhase1BurstFx: true);
            settings.DefeatLightningFx?.ClearImmediate();
            settings.ScreenFlashOverlay?.ClearImmediate();
            settings.Letterbox?.ResetImmediate();
            SetTitleCardVisual(settings.BossTitleCanvasGroup, 0f, 1f);

            if (settings.BossHealthBarHud != null && settings.NextPhase != null)
            {
                int stormMax = settings.Phase2Data != null ? settings.Phase2Data.StormChargeRequiredForUlt : 5;
                settings.BossHealthBarHud.SetPhaseTheme(EclipseBarFillColor, EclipseBarTrailColor);
                settings.BossHealthBarHud.Bind(settings.NextPhase.Health, settings.NextPhase.DisplayName);
                settings.BossHealthBarHud.SetRefillFraction(1f);
                settings.BossHealthBarHud.SetStormCharge(0, stormMax, immediate: true);
                settings.BossHealthBarHud.SetStormChargeVisible(true);
                settings.BossHealthBarHud.SetVisible(true, immediate: true);
            }

            BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
            settings.CameraFollow?.EndFocusOverride(0f);
            settings.CameraFollow?.SnapToTarget();
            StartMusicOnce(settings, skipIntro: true);
            if (settings.Phase2Data != null && settings.Phase2Data.Audio.EclipseStormAmbience != null)
            {
                settings.SwapArenaAmbience?.Invoke(settings.Phase2Data.Audio.EclipseStormAmbience, 0.25f, 0.20f);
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

        private void StartMusicOnce(Settings settings, bool skipIntro)
        {
            if (MusicStarted)
            {
                return;
            }

            MusicStarted = true;
            settings.StartPhase2Music?.Invoke(skipIntro);
        }

        private static float ClampHeroInsideAmbushZone(Settings settings, bool faceLeft = false)
        {
            float maxSafeX = settings.Bounds != null
                ? Mathf.Min(BossEncounterController.AmbushHeroClampMaxX, settings.Bounds.ArenaRightX - 1.15f)
                : BossEncounterController.AmbushHeroClampMaxX;
            if (settings.Player == null)
            {
                return maxSafeX;
            }

            Vector3 pos = settings.Player.transform.position;
            float clampedX = Mathf.Min(pos.x, maxSafeX);
            if (pos.x > maxSafeX || faceLeft)
            {
                settings.Player.TeleportTo(new Vector2(clampedX, pos.y), faceLeft ? -1 : 0);
            }

            return clampedX;
        }

        private static void CloseWallsAndDoor(Settings settings, bool animateWalls)
        {
            settings.LeftArenaWall?.Close(animate: animateWalls, playSfx: false);
            settings.RightArenaWall?.Close(animate: animateWalls, playSfx: false);
            settings.LockBossDoor?.Invoke();
        }

        private void EnableUnscaledBossAnimators(Settings settings)
        {
            _unscaledPhase1Animator = settings?.Phase1Controller?.Context?.Animator?.Animator;
            _unscaledPhase2Animator = settings?.Phase2Controller?.Context?.Animator?.Animator;
            _animatorsPausedForMenu = false;

            if (_unscaledPhase1Animator != null)
            {
                _savedPhase1AnimSpeed = _unscaledPhase1Animator.speed > 0f ? _unscaledPhase1Animator.speed : 1f;
                _unscaledPhase1Animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }

            if (_unscaledPhase2Animator != null)
            {
                _savedPhase2AnimSpeed = _unscaledPhase2Animator.speed > 0f ? _unscaledPhase2Animator.speed : 1f;
                _unscaledPhase2Animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }
        }

        private void SyncBossAnimatorPauseState(bool menuPaused)
        {
            if (menuPaused && !_animatorsPausedForMenu)
            {
                _animatorsPausedForMenu = true;
                if (_unscaledPhase1Animator != null)
                {
                    if (_unscaledPhase1Animator.speed > 0f) _savedPhase1AnimSpeed = _unscaledPhase1Animator.speed;
                    _unscaledPhase1Animator.speed = 0f;
                }

                if (_unscaledPhase2Animator != null)
                {
                    if (_unscaledPhase2Animator.speed > 0f) _savedPhase2AnimSpeed = _unscaledPhase2Animator.speed;
                    _unscaledPhase2Animator.speed = 0f;
                }
            }
            else if (!menuPaused && _animatorsPausedForMenu)
            {
                _animatorsPausedForMenu = false;
                if (_unscaledPhase1Animator != null)
                {
                    _unscaledPhase1Animator.speed = _savedPhase1AnimSpeed > 0f ? _savedPhase1AnimSpeed : 1f;
                }

                if (_unscaledPhase2Animator != null)
                {
                    _unscaledPhase2Animator.speed = _savedPhase2AnimSpeed > 0f ? _savedPhase2AnimSpeed : 1f;
                }
            }
        }

        private void RestoreBossAnimators()
        {
            if (_unscaledPhase1Animator != null)
            {
                _unscaledPhase1Animator.updateMode = AnimatorUpdateMode.Normal;
                _unscaledPhase1Animator.speed = 1f;
            }

            if (_unscaledPhase2Animator != null)
            {
                _unscaledPhase2Animator.updateMode = AnimatorUpdateMode.Normal;
                _unscaledPhase2Animator.speed = 1f;
            }

            _unscaledPhase1Animator = null;
            _unscaledPhase2Animator = null;
            _animatorsPausedForMenu = false;
            _savedPhase1AnimSpeed = 1f;
            _savedPhase2AnimSpeed = 1f;
        }

        private static Transform ResolvePhase1VisualTransform(Settings settings)
        {
            SpriteRenderer sr = settings?.Phase1Controller?.Context?.Animator?.SpriteRenderer;
            return sr != null ? sr.transform : settings?.Phase1Transform;
        }

        private static void RestorePhase1VisualRotation(Settings settings)
        {
            Transform visTr = ResolvePhase1VisualTransform(settings);
            if (visTr != null)
            {
                visTr.localRotation = Quaternion.identity;
            }

            if (settings?.Phase1Transform != null)
            {
                settings.Phase1Transform.localRotation = Quaternion.identity;
            }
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
            RestorePhase1VisualRotation(settings);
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

        private static void PositionPhase2Transform(Settings settings, Vector2 pos)
        {
            if (settings.Phase2Transform != null)
            {
                settings.Phase2Transform.position = new Vector3(pos.x, pos.y, settings.Phase2Transform.position.z);
            }

            settings.Phase2Controller?.Context?.Motor?.SnapTo(pos);
        }

        private static void ShowPhase2AtAnchor(
            Settings settings,
            Vector2 anchor,
            float dissolve,
            bool applyStageVisuals = true,
            bool enableStage2ALights = false)
        {
            if (settings.Phase2Transform != null)
            {
                settings.Phase2Transform.gameObject.SetActive(true);
                settings.Phase2Transform.position = new Vector3(anchor.x, anchor.y, settings.Phase2Transform.position.z);
            }

            if (settings.Phase2Controller?.Context != null)
            {
                DeathPhase2Context ctx = settings.Phase2Controller.Context;
                ctx.Motor?.SnapTo(anchor);
                ctx.Motor?.SetFacing(1);
                ctx.Animator?.SetFacing(1);
                ctx.Animator?.PlayState("p2_idle", 1f);
                ctx.SetDissolve(dissolve, 0.35f);
                ctx.SetBossVisualVisible(true);
                if (applyStageVisuals)
                {
                    ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2A);
                }
                else if (enableStage2ALights)
                {
                    BossDeathPhase2Data data = settings.Phase2Data != null ? settings.Phase2Data : ctx.Data;
                    if (ctx.BossRimLight != null)
                    {
                        ctx.BossRimLight.enabled = true;
                        ctx.BossRimLight.color = data != null ? data.Vfx.RimColorStage2A : EclipseCrimsonColor;
                        ctx.BossRimLight.intensity = 1.35f;
                        ctx.BossRimLight.pointLightOuterRadius = 4.6f;
                    }

                    if (ctx.BossCoreLight != null)
                    {
                        ctx.BossCoreLight.enabled = true;
                        ctx.BossCoreLight.color = data != null ? data.Vfx.CoreColorStage2A : Phase2AtmospherePalettes.Awakening.MoonKeyColor;
                        ctx.BossCoreLight.intensity = 1.25f;
                    }
                }

                if (ctx.HurtboxCollider != null)
                {
                    ctx.HurtboxCollider.enabled = true;
                }
            }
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
            Material sharedAddMat = settings.Phase2Data?.Vfx?.AdditiveMaterial;
            if (sharedAddMat == null &&
                settings.DefeatLightningFx != null &&
                settings.DefeatLightningFx.PrimaryBolt != null)
            {
                sharedAddMat = settings.DefeatLightningFx.PrimaryBolt.sharedMaterial;
            }

            Material fxAlphaMat = settings.Phase2Data?.Vfx?.FxAlphaMaterial;
            Sprite shockRingSprite = settings.Phase2Data?.Vfx?.TelegraphSafeRingSprite;
            Sprite[] groundShockFrames = settings.Phase2Data != null ? settings.Phase2Data.Vfx.GroundShockwaveFrames : Array.Empty<Sprite>();
            return new AwakeningRuntimeFx(sharedAddMat, fxAlphaMat, shockRingSprite, groundShockFrames);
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
            private const int ShockRingSegments = 24;

            private readonly Material _lineMat;
            private readonly Material _spriteMat;
            private readonly Sprite[] _groundShockFrames;
            private readonly LineRenderer[] _slamStreaks = new LineRenderer[SlamStreakCount];
            private readonly LineRenderer _slamEdgeFlash;
            private readonly LineRenderer[] _tethers = new LineRenderer[TetherCount];
            private readonly Vector3[] _tetherBuf = new Vector3[TetherPoints];
            private readonly LineRenderer[] _debrisStreaks = new LineRenderer[DebrisStreakCount];
            private readonly LineRenderer _groundShockRingLine;
            private readonly LineRenderer _zenithCoronaRingLine;
            private readonly LineRenderer _corpseFractureLine;
            private readonly Vector3[] _fractureBuf = new Vector3[5];
            private readonly Vector3[] _ringBuf = new Vector3[ShockRingSegments];
            private readonly SpriteRenderer _groundShockSprite;

            public GameObject Root { get; private set; }

            public AwakeningRuntimeFx(
                Material sharedAddMat,
                Material fxAlphaMat,
                Sprite shockRingSprite,
                Sprite[] groundShockFrames)
            {
                Root = new GameObject("__Phase2AwakeningRuntimeFx");
                _groundShockFrames = groundShockFrames ?? Array.Empty<Sprite>();
                _lineMat = sharedAddMat != null ? sharedAddMat : fxAlphaMat;
                _spriteMat = fxAlphaMat != null ? fxAlphaMat : _lineMat;

                _slamEdgeFlash = CreateLine("SlamFlashSeam", 34, 0.22f, 0.08f, loop: false);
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

                _groundShockRingLine = CreateLine("GroundShockwaveRing", 32, 0.14f, 0.14f, loop: true);
                _zenithCoronaRingLine = CreateLine("ZenithCoronaRing", 16, 0.12f, 0.12f, loop: true, sortingLayerName: "Actors");
                _corpseFractureLine = CreateLine("CorpseFractureSeam", 36, 0.14f, 0.05f, loop: false);

                Sprite initialShockSprite = _groundShockFrames.Length > 0 ? _groundShockFrames[0] : shockRingSprite;
                if (initialShockSprite != null)
                {
                    var shockGo = new GameObject("GroundShockwavePixel");
                    shockGo.transform.SetParent(Root.transform, false);
                    _groundShockSprite = shockGo.AddComponent<SpriteRenderer>();
                    _groundShockSprite.sprite = initialShockSprite;
                    _groundShockSprite.sharedMaterial = _spriteMat;
                    _groundShockSprite.sortingLayerName = "VFX";
                    _groundShockSprite.sortingOrder = 33;
                    _groundShockSprite.enabled = false;
                }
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

                if (_slamEdgeFlash != null)
                {
                    _slamEdgeFlash.enabled = alpha > 0.02f;
                    float h = Mathf.Lerp(1.8f, 6.8f, easeOut);
                    _slamEdgeFlash.positionCount = 2;
                    _slamEdgeFlash.SetPosition(0, new Vector3(wallBasePos.x - 0.12f, wallBasePos.y, 0f));
                    _slamEdgeFlash.SetPosition(1, new Vector3(wallBasePos.x - 0.12f, wallBasePos.y + h, 0f));
                    _slamEdgeFlash.startColor = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, 0.72f * alpha);
                    _slamEdgeFlash.endColor = new Color(EclipseWhiteGoldColor.r, EclipseWhiteGoldColor.g, EclipseWhiteGoldColor.b, 0.08f * alpha);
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
                if (_slamEdgeFlash != null) _slamEdgeFlash.enabled = false;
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
                float alpha = Mathf.Sin(p * Mathf.PI) * 0.80f;

                if (_corpseFractureLine != null)
                {
                    float fractureAlpha = p < 0.45f
                        ? Mathf.Clamp01(p / 0.30f) * (0.72f + 0.28f * Mathf.Sin(p * 48f))
                        : Mathf.Clamp01(1f - (p - 0.45f) / 0.40f);
                    _corpseFractureLine.enabled = fractureAlpha > 0.02f;
                    if (_corpseFractureLine.enabled)
                    {
                        float halfSpan = Mathf.Lerp(0.45f, 1.65f, Mathf.Clamp01(p / 0.45f));
                        float yBase = Mathf.Max(floorY + 0.12f, corpsePos.y - 0.18f);
                        for (int k = 0; k < _fractureBuf.Length; k++)
                        {
                            float f = (k / (float)(_fractureBuf.Length - 1)) * 2f - 1f;
                            float jagY = (k == 0 || k == _fractureBuf.Length - 1) ? 0f : ((k & 1) == 1 ? 0.12f : -0.08f);
                            _fractureBuf[k] = new Vector3(corpsePos.x + f * halfSpan, yBase + jagY, 0f);
                        }

                        _corpseFractureLine.positionCount = _fractureBuf.Length;
                        _corpseFractureLine.SetPositions(_fractureBuf);
                        _corpseFractureLine.startColor = new Color(EclipseWhiteGoldColor.r, EclipseWhiteGoldColor.g, EclipseWhiteGoldColor.b, 0.92f * fractureAlpha);
                        _corpseFractureLine.endColor = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, 0.85f * fractureAlpha);
                    }
                }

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
                    lr.startColor = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, 0.24f * alpha);
                    lr.endColor = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, alpha);
                }
            }

            public void HideCorpseWakeFracture()
            {
                if (_corpseFractureLine != null) _corpseFractureLine.enabled = false;
            }

            public void UpdateLevitationTethers(Vector2 corpseOrigin, Vector2 currentPos, float floorY, float progress, float skyFlicker01 = 0f)
            {
                if (Root == null)
                {
                    return;
                }

                float p = Mathf.Clamp01(progress);
                float flickerBoost = 1f + 0.35f * Mathf.Clamp01(skyFlicker01);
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
                    lr.startColor = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, Mathf.Clamp01(0.32f * intensity * flickerBoost));
                    lr.endColor = new Color(EclipseWhiteGoldColor.r, EclipseWhiteGoldColor.g, EclipseWhiteGoldColor.b, Mathf.Clamp01(0.92f * intensity * flickerBoost));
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

            public void UpdateMaImplosion(Vector2 anchorPos, float progress)
            {
                if (Root == null)
                {
                    return;
                }

                float p = Mathf.Clamp01(progress);
                bool snapGlint = p >= 0.95f;
                float contractT = Mathf.Clamp01(p / 0.92f);
                float easeIn = contractT * contractT;

                if (_zenithCoronaRingLine != null)
                {
                    _zenithCoronaRingLine.enabled = true;
                    float radius = snapGlint ? 1.35f : Mathf.Lerp(2.35f, 0.26f, easeIn);
                    WriteEllipseRing(_zenithCoronaRingLine, anchorPos, radius, radius);
                    Color c = snapGlint
                        ? new Color(EclipseWhiteGoldColor.r, EclipseWhiteGoldColor.g, EclipseWhiteGoldColor.b, 0.92f)
                        : Color.Lerp(EclipseCrimsonColor, EclipseGoldColor, contractT);
                    if (!snapGlint)
                    {
                        c.a = Mathf.Lerp(0.45f, 0.85f, contractT);
                    }

                    _zenithCoronaRingLine.startColor = c;
                    _zenithCoronaRingLine.endColor = c;
                }

                for (int i = 0; i < DebrisStreakCount; i++)
                {
                    LineRenderer lr = _debrisStreaks[i];
                    if (lr == null) continue;
                    lr.enabled = !snapGlint;
                    if (snapGlint) continue;

                    float angle = (i / (float)DebrisStreakCount) * Mathf.PI * 2f + p * 0.85f;
                    Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float outerR = Mathf.Lerp(2.85f, 0.45f, easeIn);
                    float innerR = Mathf.Max(0.18f, outerR - Mathf.Lerp(0.75f, 0.22f, easeIn));
                    Vector2 tail = anchorPos + dir * outerR;
                    Vector2 head = anchorPos + dir * innerR;
                    lr.positionCount = 2;
                    lr.SetPosition(0, new Vector3(tail.x, tail.y, 0f));
                    lr.SetPosition(1, new Vector3(head.x, head.y, 0f));
                    float a = Mathf.Lerp(0.28f, 0.85f, contractT);
                    lr.startColor = new Color(EclipseCrimsonColor.r, EclipseCrimsonColor.g, EclipseCrimsonColor.b, 0.15f * a);
                    lr.endColor = new Color(EclipseWhiteGoldColor.r, EclipseWhiteGoldColor.g, EclipseWhiteGoldColor.b, a);
                }
            }

            public void HideMaImplosion()
            {
                if (_zenithCoronaRingLine != null) _zenithCoronaRingLine.enabled = false;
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

                if (_groundShockRingLine != null)
                {
                    _groundShockRingLine.enabled = alpha > 0.02f;
                    if (_groundShockRingLine.enabled)
                    {
                        float rx = Mathf.Lerp(0.9f, 4.6f, ease);
                        float ry = Mathf.Lerp(0.22f, 0.68f, ease);
                        WriteEllipseRing(_groundShockRingLine, new Vector2(anchorPos.x, floorY + 0.12f), rx, ry);
                        Color c = Color.Lerp(EclipseWhiteGoldColor, EclipseCrimsonColor, p * 0.72f);
                        c.a = 0.78f * alpha;
                        _groundShockRingLine.startColor = c;
                        _groundShockRingLine.endColor = c;
                    }
                }

                if (_zenithCoronaRingLine != null)
                {
                    _zenithCoronaRingLine.enabled = alpha > 0.02f;
                    if (_zenithCoronaRingLine.enabled)
                    {
                        float radius = Mathf.Lerp(0.8f, 3.4f, ease);
                        WriteEllipseRing(_zenithCoronaRingLine, anchorPos, radius, radius);
                        Color c = Color.Lerp(EclipseGoldColor, EclipseCrimsonColor, p);
                        c.a = 0.62f * alpha;
                        _zenithCoronaRingLine.startColor = c;
                        _zenithCoronaRingLine.endColor = c;
                    }
                }

                if (_groundShockSprite != null)
                {
                    _groundShockSprite.enabled = alpha > 0.02f;
                    if (_groundShockSprite.enabled)
                    {
                        if (_groundShockFrames.Length > 0)
                        {
                            int idx = Mathf.Clamp(Mathf.FloorToInt(p * _groundShockFrames.Length), 0, _groundShockFrames.Length - 1);
                            if (_groundShockFrames[idx] != null)
                            {
                                _groundShockSprite.sprite = _groundShockFrames[idx];
                            }
                        }

                        _groundShockSprite.transform.position = new Vector3(anchorPos.x, floorY + 0.16f, 0f);
                        float scaleX = Mathf.Lerp(1.1f, 2.4f, ease);
                        _groundShockSprite.transform.localScale = new Vector3(scaleX, 1.15f, 1f);
                        _groundShockSprite.color = new Color(EclipseGoldColor.r, EclipseGoldColor.g, EclipseGoldColor.b, 0.85f * alpha);
                    }
                }
            }

            public void HideStrikeShockwave()
            {
                if (_groundShockRingLine != null) _groundShockRingLine.enabled = false;
                if (_zenithCoronaRingLine != null) _zenithCoronaRingLine.enabled = false;
                if (_groundShockSprite != null) _groundShockSprite.enabled = false;
            }

            public void Dispose()
            {
                if (Root != null)
                {
                    DestroySafe(Root);
                    Root = null;
                }
            }

            private void WriteEllipseRing(LineRenderer lr, Vector2 center, float rx, float ry)
            {
                for (int i = 0; i < ShockRingSegments; i++)
                {
                    float angle = (i / (float)ShockRingSegments) * Mathf.PI * 2f;
                    _ringBuf[i] = new Vector3(center.x + Mathf.Cos(angle) * rx, center.y + Mathf.Sin(angle) * ry, 0f);
                }

                lr.positionCount = ShockRingSegments;
                lr.SetPositions(_ringBuf);
            }

            private LineRenderer CreateLine(
                string name,
                int sortingOrder,
                float startWidth,
                float endWidth,
                bool loop,
                string sortingLayerName = "VFX")
            {
                var go = new GameObject(name);
                go.transform.SetParent(Root.transform, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.loop = loop;
                lr.numCapVertices = 0;
                lr.numCornerVertices = 0;
                lr.startWidth = startWidth;
                lr.endWidth = endWidth;
                lr.sortingLayerName = sortingLayerName;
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
    }
}
