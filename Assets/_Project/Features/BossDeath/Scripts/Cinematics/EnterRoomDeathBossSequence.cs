using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.UI;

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
        private const float DefaultBaseOrthoSize = 7.0f;
        private const float CutSmoothTime = 0.01f;
        // Camera paths are authored from progress; the engine's smoothing is only a light filter on top of them.
        private const float CameraPathSmoothSeconds = 0.1f;   // a little weight on top of the authored track
        private const float CameraTailSeconds = 0.25f;    // the camera keeps arriving after the shadow is gone
        private const float MaxLeanDegrees = 4f;
        private const float LeanDegreesPerUnitSpeed = 0.12f;
        private const float LeanResponse = 10f;          // how fast the lean catches up with the camera speed, per second
        // Frantic search: quick darts that alternate sides, each a little shorter and faster, with a split-second look at each end.
        // x, y = offset from the altar; z = seconds to get there; w = seconds held looking
        private static readonly Vector4[] SearchDarts =
        {
            new Vector4(5.5f, 0.3f, 0.24f, SearchLookSeconds),
            new Vector4(-4.5f, -0.2f, 0.2f, SearchLookSeconds),
            new Vector4(2.5f, 0.15f, 0.16f, SearchLookSeconds),
        };
        private const float SearchLookSeconds = 0.3f;       // held at each end before changing direction
        private const float ShadowTurnDelaySeconds = 0.3f;  // the camera only reacts this long after the second shadow sets off the other way
        private const float SearchStartDelaySeconds = 0.5f; // beat after the second dash before the camera starts looking around
        private const float SearchSettleSeconds = 0.2f;
        // Death rises from a bog (the big scythe sweep's warning pool): souls sink into it, the shadows plunge in, he rises out
        private const float GatherSeconds = 0.5f;
        private const float PlungeSeconds = 0.35f;
        private const float RiseSeconds = 0.6f;
        private const float FormingSeconds = GatherSeconds + PlungeSeconds + RiseSeconds;
        private const int GatherSoulCount = 10;
        private const float GatherRadius = 7f;
        private const float PlungeStartOffsetX = 0.6f;
        private const float PlungeStartHeight = 10f;   // dives straight down from above the frame
        private const float PlungeStagger = 0.18f;     // the second shadow follows the first down
        private const float BogPivotHeight = 3.125f;   // the pool sits at the bottom of a centre-pivot canvas (same offset the sweep uses)
        private const float BogSurfaceHeight = 0.45f;  // top of the ooze above the floor: everything below is clipped
        private const int BindingChainCount = 8;
        private const float BindingChainSpeed = 45f;      // units per second, faster than the in-fight grab so they land during the rise
        private const float BindingChainFirstDelay = 0.05f;
        private const float BindingChainStagger = 0.04f;
        private const float ChainFrameInsetX = 0.96f;          // hands grab just inside the screen's side edges
        private const float ChainDebrisSeconds = 1.6f;
        private const float BindingChainScale = 0.65f;          // thinner than the in-fight grab chain
        private const float BindingChainSagUnits = 1.1f;        // how far the hanging chains droop before the pull
        private const float FreezeFrameSeconds = 2f;
        private const float ScreamFreezeFraction = 0.55f;   // widest cloak flare, about frame 25 of the 46-frame scream
        private const float ScreamHoldFraction = 0.28f;     // frame 13: hunched with his hand over his face, the pose held before the scream
        private const float ScreamWindupFraction = 0.37f;   // frame 17: the hand comes away and the scream bursts open
        private const float ScreamHoldSeconds = 0.45f;      // he holds the crouch, chains taut, before the scream bursts out
        private const float FreezeRunUpZoom = 0.6f;         // where the chain pull lands by the end of the wind-up
        private const float FreezeZoom = 0.28f;             // the punch-in between the scream opening and the freeze
        private const float FreezePullBackZoom = 0.5f;
        // The scream frames use a centre pivot with padded canvases; in the held pose his head sits ~17% of the sprite height above centre
        private const float FreezeFaceHeightFraction = 0.17f;
        private const float NameLandFraction = 0.16f;
        private const float BandAngleDegrees = -6f;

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

        private sealed class OverlayRow
        {
            public RectTransform Rect;
            public float Direction;
            public float Speed;
            public float Period;
        }

        private readonly List<OverlayRow> _overlayRows = new List<OverlayRow>(8);
        private GameObject _nameOverlay;
        private RectTransform _band;
        private Vector2 _bandHome;
        private Vector2 _nameHome;
        private Text _nameText;
        private Text _subText;
        private float _overlayWidth;
        private struct CamKey
        {
            public float Time;
            public Vector3 Pose; // x, y, ortho size
        }

        // One continuous camera track runs under every beat from the establishing shot to the empty-altar hold,
        // so moves flow into each other instead of each beat starting and stopping its own move.
        private readonly List<CamKey> _track = new List<CamKey>(16);
        private float _trackTime;
        private bool _trackActive;
        private readonly RectTransform[] _subRules = new RectTransform[2];
        private float _subRuleLength;
        private Camera _camera;
        private readonly List<PooledVfx> _gatherSouls = new List<PooledVfx>(GatherSoulCount);
        private readonly List<GameObject> _formingObjects = new List<GameObject>(4);
        private readonly List<SpriteRenderer> _maskedRenderers = new List<SpriteRenderer>(3);
        private Sprite _formingSquare;
        private PooledVfx _bog;
        private Transform _risingBody;
        private Vector3 _risingBodyHome;
        private bool _risingIsChild;

        private readonly List<DeathChainEntity> _bindingChains = new List<DeathChainEntity>(BindingChainCount);
        private readonly List<GameObject> _chainAnchors = new List<GameObject>(BindingChainCount);
        private readonly List<Vector2> _chainAnchorOffsets = new List<Vector2>(BindingChainCount); // in half-screen units
        private int _chainsGrabbed;
        private bool _screamHeld;
        private bool _chainPulling;
        private float _pullFromOrtho;
        private float _pullToOrtho;
        private float _chainDefaultSpacing;
        private Vector2 _camPos;
        private float _camOrtho;
        private float _leanRoll;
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
            _camera = settings.CameraFollow != null ? settings.CameraFollow.GetComponent<Camera>() : null;
            _camPos = settings.CameraFollow != null ? (Vector2)settings.CameraFollow.transform.position : Vector2.zero;
            _camOrtho = baseOrtho;
            _leanRoll = 0f;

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

                // Shot C1: wide establishing shot of the sealed arena; the camera track takes over from here
                BuildIntroCameraTrack(settings, bossSpot, baseOrtho);
                await WaitSkippableAsync(settings, settings.EstablishingHoldDurationSeconds, ct, onStep: null);

                // Shot C2 -> C3 -> C4: Sequential background phantom -> silent suspense beat -> foreground lens slash!
                if (!WasSkipped)
                {
                    await RunSequentialShadowFlyByAsync(settings, bossSpot, baseOrtho, ct);
                }

                // Shot C4b: the camera searches left and right for where he went, then holds on the empty altar
                if (!WasSkipped)
                {
                    await RunSearchAsync(settings, bossSpot, baseOrtho, ct);
                }

                // Shot C5: Death appears at the altar, the camera snaps level and punches in, and the frame freezes on him
                if (!WasSkipped)
                {
                    await RunBossAppearAsync(settings, bossSpot, baseOrtho, ct);
                }

                // Shot C6: the scream plays out while the camera holds tight on Death
                if (!WasSkipped)
                {
                    await WaitSkippableAsync(
                        settings,
                        settings.TitleHoldDurationSeconds + 2f * settings.TitleFadeDurationSeconds,
                        ct,
                        onStep: null);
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
                ReleaseNameOverlay();
                ReleaseBindingChains(settings);
                ReleaseForming();
                if (_screamHeld)
                {
                    settings.DeathBossController?.Context?.Animator?.SetAnimSpeed(1f);
                    _screamHeld = false;
                }

                _trackActive = false;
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
                });

            SetShadowActive(settings.ShadowBackground, false);
            if (WasSkipped)
            {
                return;
            }

            // Suspense beat while the camera, still catching up, arrives where he already left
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

        // The camera track does the looking around; this beat just gives it the time.
        private async Awaitable RunSearchAsync(Settings settings, Vector2 bossSpot, float baseOrtho, CancellationToken ct)
        {
            await WaitSkippableAsync(settings, SearchSeconds - FormingSeconds, ct, onStep: null);
            if (WasSkipped)
            {
                return;
            }

            await RunFormingAsync(settings, bossSpot, ct);
        }

        private async Awaitable RunFormingAsync(Settings settings, Vector2 bossSpot, CancellationToken ct)
        {
            DeathContext ctx = settings.DeathBossController != null ? settings.DeathBossController.Context : null;
            SpriteRenderer body = ctx != null ? ctx.BossSpriteRenderer : null;
            ArenaExtents(settings, bossSpot, out float floorY, out _, out _, out _);
            PositionBoss(settings, bossSpot, facing: -1);
            Bounds bodyBounds = BodyBounds(body, bossSpot);
            var pool = new Vector2(bossSpot.x, floorY);
            float surfaceY = floorY + BogSurfaceHeight;
            BossDeathData.BossVfxConfig vfx = VfxConfig(settings);

            // 1. Gather: the bog opens under the altar and souls are dragged down into it, spreading it wider
            _bog = PlayVfx(settings, vfx?.BigScythePreshotLoopVfx, pool + new Vector2(0f, BogPivotHeight));
            _bog?.SetLoop(true);
            SetBog(0.25f, 1f);
            int spawned = 0;
            PlaySfxClip(settings, settings.ShadowSwooshSfx, 0.35f);
            await WaitSkippableAsync(
                settings,
                GatherSeconds,
                ct,
                p =>
                {
                    int due = Mathf.Min(GatherSoulCount, Mathf.CeilToInt(p / 0.6f * GatherSoulCount));
                    while (spawned < due)
                    {
                        float angle = (spawned * 137.5f + 20f) * Mathf.Deg2Rad;
                        Vector2 from = pool + new Vector2(Mathf.Cos(angle) * GatherRadius, 1.5f + Mathf.Abs(Mathf.Sin(angle)) * GatherRadius * 0.5f);
                        float travel = Mathf.Max(0.1f, GatherSeconds * (1f - p));
                        PooledVfx shard = PlayVfx(settings, vfx?.SoulShardVfx, from);
                        if (shard != null)
                        {
                            shard.SetLoop(true);
                            shard.SetVelocity((pool + new Vector2(0f, BogSurfaceHeight) - from) / travel);
                            _gatherSouls.Add(shard);
                        }

                        spawned++;
                    }

                    SetBog(Mathf.Lerp(0.25f, 1.3f, Smooth(p)), 1f);
                    settings.CameraFollow?.Shake(0.04f + 0.1f * p, 0.12f);
                });
            ReleaseGatherSouls();
            if (WasSkipped)
            {
                return;
            }

            // 2. Plunge: the two chase shadows turn nose-down and dive into the bog from above, one right after the other
            BeginBogMask(surfaceY, bossSpot.x, Mathf.Max(bodyBounds.size.x * 1.5f, PlungeStartOffsetX * 2.5f));
            var leftStart = pool + new Vector2(-PlungeStartOffsetX, PlungeStartHeight);
            var rightStart = pool + new Vector2(PlungeStartOffsetX, PlungeStartHeight);
            var leftEnd = pool + new Vector2(-0.2f, -3f);
            var rightEnd = pool + new Vector2(0.2f, -3f);
            SpriteRenderer fromLeft = SpawnShadowClone(settings.ShadowBackground, leftStart);
            SpriteRenderer fromRight = SpawnShadowClone(settings.ShadowForeground, rightStart);
            // The background shadow flew left to right and the foreground one right to left: turn each so its nose points down
            if (fromLeft != null)
            {
                fromLeft.transform.rotation = Quaternion.Euler(0f, 0f, -90f);
            }

            if (fromRight != null)
            {
                fromRight.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
            }

            // Each dive ends with its tail fully under the surface, so nothing is cut off while still showing
            leftEnd.y = SubmergedY(fromLeft, surfaceY, leftEnd.y);
            rightEnd.y = SubmergedY(fromRight, surfaceY, rightEnd.y);
            MaskRenderer(fromLeft);
            MaskRenderer(fromRight);
            PlaySfxClip(settings, settings.ShadowSwooshSfx, 0.9f);
            await WaitSkippableAsync(
                settings,
                PlungeSeconds,
                ct,
                p =>
                {
                    float a = Mathf.Clamp01(p / (1f - PlungeStagger));
                    float b = Mathf.Clamp01((p - PlungeStagger) / (1f - PlungeStagger));
                    MoveShadowClone(fromLeft, Vector2.Lerp(leftStart, leftEnd, a * a), Mathf.Clamp01(a * 4f) * 0.9f);
                    MoveShadowClone(fromRight, Vector2.Lerp(rightStart, rightEnd, b * b), Mathf.Clamp01(b * 4f) * 0.9f);
                });
            DestroyFormingObject(fromLeft);
            DestroyFormingObject(fromRight);
            if (WasSkipped)
            {
                return;
            }

            // Impact: the bog erupts, flashes and lurches wider; the chains start binding the screen from here
            PlayVfx(settings, vfx?.BigScythePreshotStrikeVfx, pool + new Vector2(0f, BogPivotHeight));
            settings.ScreenFlashOverlay?.TryPulse(IntroArrivalFlashColor, 0.45f, 0.25f);
            settings.HitStop?.Trigger(0.07f);
            settings.CameraFollow?.Shake(0.3f, 0.25f);
            SetBog(1.6f, 1f);
            LaunchBindingChains(settings, pool + new Vector2(0f, BogSurfaceHeight));

            // 3. Rise: he slides up out of the ooze, clipped at its surface, as the bog drains away under him
            SetBossVisible(settings, true);
            MaskRenderer(body);
            float depth = bodyBounds.max.y - surfaceY + 0.3f;
            BeginRise(settings, body, depth);
            bool broke = false;
            await WaitSkippableAsync(
                settings,
                RiseSeconds,
                ct,
                p =>
                {
                    StepRise(settings, body, depth, Smooth(p));
                    if (!broke && p >= 0.12f)
                    {
                        broke = true;
                        PlayVfx(settings, vfx?.BigScythePreshotStrikeVfx, pool + new Vector2(0f, BogPivotHeight));
                        ctx?.BurstCloakWisps(10);
                    }

                    if (Application.isPlaying && UnityEngine.Random.value < 0.4f)
                    {
                        Sparks.Emit(new Vector2(bossSpot.x + UnityEngine.Random.Range(-0.4f, 0.4f) * bodyBounds.size.x, surfaceY), 1, SparkBurst.Soul, default);
                    }

                    SetBog(1.6f, 1f - Mathf.Clamp01((p - 0.7f) / 0.3f));
                    settings.CameraFollow?.Shake(0.06f, 0.1f);
                });
            ReleaseForming();
            PositionBoss(settings, bossSpot, facing: -1);
        }

        private void SetBog(float spread, float alpha)
        {
            if (_bog == null)
            {
                return;
            }

            _bog.SetScaleXY(new Vector2(spread, 1f));
            _bog.SetTintOverride(new Color(1f, 1f, 1f, alpha));
        }

        // Moves only the body's own transform when it is a child, so the motor and its collider stay on the altar.
        private void BeginRise(Settings settings, SpriteRenderer body, float depth)
        {
            if (body == null)
            {
                return;
            }

            _risingIsChild = settings.BossTransform != null && body.transform != settings.BossTransform;
            _risingBody = _risingIsChild ? body.transform : (settings.BossTransform != null ? settings.BossTransform : body.transform);
            _risingBodyHome = _risingIsChild ? _risingBody.localPosition : _risingBody.position;
            StepRise(settings, body, depth, 0f);
        }

        private void StepRise(Settings settings, SpriteRenderer body, float depth, float progress)
        {
            if (_risingBody == null)
            {
                return;
            }

            Vector3 offset = Vector3.down * (depth * (1f - progress));
            if (!_risingIsChild)
            {
                _risingBody.position = _risingBodyHome + offset;
            }
            else
            {
                _risingBody.localPosition = _risingBodyHome + _risingBody.parent.InverseTransformVector(offset);
            }
        }

        private static Bounds BodyBounds(SpriteRenderer body, Vector2 fallback)
        {
            if (body == null || body.sprite == null)
            {
                return new Bounds(fallback + new Vector2(0f, 1.5f), new Vector3(3f, 4f, 0f));
            }

            // Read from the sprite rather than the renderer, which reports empty bounds while it is hidden
            Bounds local = body.sprite.bounds;
            Vector3 scale = body.transform.lossyScale;
            return new Bounds(
                body.transform.TransformPoint(local.center),
                new Vector3(local.size.x * Mathf.Abs(scale.x), local.size.y * Mathf.Abs(scale.y), 0f));
        }

        private SpriteRenderer SpawnShadowClone(Transform shadow, Vector2 position)
        {
            if (shadow == null || !shadow.TryGetComponent(out SpriteRenderer source) || source.sprite == null)
            {
                return null;
            }

            var go = new GameObject("FormingShadow");
            go.transform.SetPositionAndRotation(position, shadow.rotation);
            go.transform.localScale = shadow.lossyScale;
            var clone = go.AddComponent<SpriteRenderer>();
            clone.sprite = source.sprite;
            clone.flipX = source.flipX;
            clone.sharedMaterial = source.sharedMaterial;
            clone.sortingLayerID = source.sortingLayerID;
            clone.sortingOrder = source.sortingOrder;
            Color c = source.color;
            c.a = 0f;
            clone.color = c;
            _formingObjects.Add(go);
            return clone;
        }

        private static float SubmergedY(SpriteRenderer clone, float surfaceY, float fallback) =>
            clone != null ? Mathf.Min(fallback, surfaceY - clone.bounds.extents.y - 0.3f) : fallback;

        private static void MoveShadowClone(SpriteRenderer clone, Vector2 position, float alpha)
        {
            if (clone == null)
            {
                return;
            }

            clone.transform.position = new Vector3(position.x, position.y, clone.transform.position.z);
            Color c = clone.color;
            c.a = alpha;
            clone.color = c;
        }

        // Everything masked shows only above the bog's surface line.
        private void BeginBogMask(float surfaceY, float centerX, float width)
        {
            if (_formingSquare == null)
            {
                _formingSquare = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0f), 4f);
            }

            var maskGo = new GameObject("BogMask");
            maskGo.transform.position = new Vector3(centerX, surfaceY, 0f);
            maskGo.transform.localScale = new Vector3(width, 60f, 1f);
            maskGo.AddComponent<SpriteMask>().sprite = _formingSquare;
            _formingObjects.Add(maskGo);
        }

        private void MaskRenderer(SpriteRenderer renderer)
        {
            if (renderer != null)
            {
                renderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                _maskedRenderers.Add(renderer);
            }
        }

        // Death's own rotting chains shoot out of him in every direction and their hands grab the arena's walls,
        // ceiling and floor, tethering him in place. Anchors are where each ray from his chest meets the arena edge.
        // Death's rotting chains erupt from the bog and their hands grab the screen itself: the letterbox bars and the side
        // edges. Each anchor is stored relative to the view, so it rides the screen edge as the camera moves and zooms.
        private void LaunchBindingChains(Settings settings, Vector2 origin)
        {
            ReleaseBindingChains(settings);
            DeathContext ctx = settings.DeathBossController != null ? settings.DeathBossController.Context : null;
            if (ctx == null || _camera == null)
            {
                return;
            }

            float bar = settings.Letterbox != null ? settings.Letterbox.BarHeightFraction : BossCinematicLetterboxOverlay.DefaultBarHeightFraction;
            float innerY = 1f - 2f * bar; // inner edge of the letterbox bars, in half-screen units
            var frame = Rect.MinMaxRect(-ChainFrameInsetX, -innerY, ChainFrameInsetX, innerY);
            Vector2 view = ViewCenter();
            Vector2 half = ViewHalfExtents();
            var from = new Vector2((origin.x - view.x) / half.x, (origin.y - view.y) / half.y);
            from = new Vector2(Mathf.Clamp(from.x, frame.xMin * 0.9f, frame.xMax * 0.9f), Mathf.Clamp(from.y, frame.yMin * 0.9f, frame.yMax * 0.9f));

            // Mostly upward and sideways, a couple down into the bottom bar
            float turn = UnityEngine.Random.Range(-20f, 20f);
            for (int i = 0; i < BindingChainCount; i++)
            {
                float angle = (turn - 30f + (i + UnityEngine.Random.Range(-0.3f, 0.3f)) * 240f / (BindingChainCount - 1)) * Mathf.Deg2Rad;
                Vector2 offset = RayToRectEdge(from, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), frame);
                bool sideEdge = Mathf.Abs(offset.x) >= ChainFrameInsetX - 0.01f;
                var anchor = new GameObject("IntroChainAnchor");
                anchor.transform.position = view + Vector2.Scale(offset, half);
                _chainAnchors.Add(anchor);
                _chainAnchorOffsets.Add(offset);

                DeathChainEntity chain = ctx.SpawnChain(
                    origin,
                    anchor.transform,
                    0.75f,
                    (c, at) => OnBindingChainGrabbed(settings, c, sideEdge),
                    playLoopSfx: false);
                if (chain == null)
                {
                    continue;
                }

                // Pooled and shared with the ultimate, so the size goes back to normal in ReleaseBindingChains
                _chainDefaultSpacing = chain.SegmentSpacingUnits;
                chain.transform.localScale = Vector3.one * BindingChainScale;
                chain.SetSegmentSpacing(_chainDefaultSpacing * BindingChainScale);
                chain.HonorTargetInvulnerability = false;
                chain.EnablePassThroughHomingCutoff = false;
                chain.SetSpeedOverride(BindingChainSpeed * UnityEngine.Random.Range(0.85f, 1.15f));
                chain.SetLaunchDelay(BindingChainFirstDelay + i * BindingChainStagger + UnityEngine.Random.Range(0f, 0.04f));
                _bindingChains.Add(chain);
            }
        }

        private Vector2 ViewCenter() => _camera != null ? (Vector2)_camera.transform.position : _camPos;

        private Vector2 ViewHalfExtents()
        {
            float h = _camera != null ? _camera.orthographicSize : _camOrtho;
            float aspect = _camera != null ? _camera.aspect : 16f / 9f;
            return new Vector2(h * aspect, h);
        }

        // Keeps every hand on its spot of the screen edge: as the camera pushes in, the edges close on Death
        // and the chains shorten, so the zoom reads as the chains reeling the screen in.
        private void UpdateChainAnchors()
        {
            if (_chainAnchors.Count == 0)
            {
                return;
            }

            Vector2 view = ViewCenter();
            Vector2 half = ViewHalfExtents();
            for (int i = 0; i < _chainAnchors.Count; i++)
            {
                if (_chainAnchors[i] != null)
                {
                    _chainAnchors[i].transform.position = view + Vector2.Scale(_chainAnchorOffsets[i], half);
                }
            }

            float slack = BindingChainSagUnits;
            if (_chainPulling)
            {
                float k = Mathf.InverseLerp(_pullToOrtho, _pullFromOrtho, _camOrtho);
                slack *= k * k; // stays loose at first, then snaps taut as the pull lands
            }

            foreach (DeathChainEntity chain in _bindingChains)
            {
                if (chain != null)
                {
                    chain.GrabbedSlackUnits = slack;
                }
            }
        }

        private void OnBindingChainGrabbed(Settings settings, DeathChainEntity chain, bool sideEdge)
        {
            _chainsGrabbed++;

            // The chain-wrap coil sits on the grabbed spot: turned it wraps a letterbox bar, upright it wraps a side edge
            if (chain != null && chain.GrabHoldRenderer != null)
            {
                chain.GrabHoldRenderer.transform.rotation = Quaternion.Euler(0f, 0f, sideEdge ? 0f : 90f);
            }

            settings.CameraFollow?.Shake(0.14f, 0.12f);
            DeathContext ctx = settings.DeathBossController != null ? settings.DeathBossController.Context : null;
            if (ctx != null && ctx.UltiEdgeVignette != null)
            {
                ctx.UltiEdgeVignette.alpha = ctx.UltiEdgeVignetteMaxAlpha * 0.8f * Mathf.Clamp01(_chainsGrabbed / (float)BindingChainCount);
            }
        }

        private static Vector2 RayToRectEdge(Vector2 from, Vector2 dir, Rect rect)
        {
            float tx = dir.x > 1e-4f ? (rect.xMax - from.x) / dir.x : dir.x < -1e-4f ? (rect.xMin - from.x) / dir.x : float.MaxValue;
            float ty = dir.y > 1e-4f ? (rect.yMax - from.y) / dir.y : dir.y < -1e-4f ? (rect.yMin - from.y) / dir.y : float.MaxValue;
            return from + dir * Mathf.Max(0.05f, Mathf.Min(tx, ty));
        }

        // He roars and tears free: each chain snaps at a random point. The half still in the bog drops back down,
        // the half held by the screen whips outward, and every link and hand tumbles away under gravity.
        private void BreakBindingChains(Settings settings)
        {
            if (_bindingChains.Count == 0)
            {
                return;
            }

            DeathContext ctx = settings.DeathBossController != null ? settings.DeathBossController.Context : null;
            if (Application.isPlaying)
            {
                foreach (DeathChainEntity chain in _bindingChains)
                {
                    if (chain != null && chain.IsActive)
                    {
                        ShatterChain(chain);
                    }
                }
            }

            ctx?.PlaySfx(ctx.Data != null && ctx.Data.Audio != null ? ctx.Data.Audio.ChainGrabSfx : null, 0.8f);
            ReleaseBindingChains(settings);
        }

        private static void ShatterChain(DeathChainEntity chain)
        {
            Vector2 origin = chain.OriginPosition;
            Vector2 tip = chain.TipPosition;
            Vector2 axis = tip - origin;
            float length = Mathf.Max(0.01f, axis.magnitude);
            Vector2 along = axis / length;
            var side = new Vector2(-along.y, along.x);
            float breakAt = UnityEngine.Random.Range(0.35f, 0.65f);
            Sparks.Emit(origin + axis * breakAt, 1, SparkBurst.Soul, default);

            // Read once at the moment of the break, never per frame
            foreach (SpriteRenderer piece in chain.GetComponentsInChildren<SpriteRenderer>(false))
            {
                if (!piece.enabled || piece.sprite == null)
                {
                    continue;
                }

                Vector2 at = piece.transform.position;
                bool bogSide = Vector2.Dot(at - origin, along) / length < breakAt;
                Vector2 velocity = bogSide
                    ? -along * UnityEngine.Random.Range(1.5f, 4f) + Vector2.up * UnityEngine.Random.Range(1f, 3f)
                    : along * UnityEngine.Random.Range(5f, 11f) + side * UnityEngine.Random.Range(-3f, 3f) + Vector2.up * 2f;

                var go = new GameObject("ChainShard");
                go.transform.SetPositionAndRotation(piece.transform.position, piece.transform.rotation);
                go.transform.localScale = piece.transform.lossyScale;
                var shard = go.AddComponent<SpriteRenderer>();
                shard.sprite = piece.sprite;
                shard.flipX = piece.flipX;
                shard.flipY = piece.flipY;
                shard.color = piece.color;
                shard.sharedMaterial = piece.sharedMaterial;
                shard.sortingLayerID = piece.sortingLayerID;
                shard.sortingOrder = piece.sortingOrder;
                var body = go.AddComponent<Rigidbody2D>();
                body.gravityScale = 3f;
                body.linearVelocity = velocity;
                body.angularVelocity = UnityEngine.Random.Range(-720f, 720f);
                UnityEngine.Object.Destroy(go, ChainDebrisSeconds);
            }
        }

        private void ReleaseBindingChains(Settings settings)
        {
            foreach (DeathChainEntity chain in _bindingChains)
            {
                if (chain != null)
                {
                    chain.transform.localScale = Vector3.one;
                    chain.SetSegmentSpacing(_chainDefaultSpacing);
                    chain.DisposeChain();
                }
            }

            _bindingChains.Clear();
            foreach (GameObject anchor in _chainAnchors)
            {
                DestroyObject(anchor);
            }

            _chainAnchors.Clear();
            _chainAnchorOffsets.Clear();
            _chainsGrabbed = 0;
            _chainPulling = false;
            DeathContext ctx = settings.DeathBossController != null ? settings.DeathBossController.Context : null;
            if (ctx != null && ctx.UltiEdgeVignette != null)
            {
                ctx.UltiEdgeVignette.alpha = 0f;
            }
        }

        private void ReleaseGatherSouls()
        {
            foreach (PooledVfx shard in _gatherSouls)
            {
                if (shard != null)
                {
                    shard.StopAndRelease();
                }
            }

            _gatherSouls.Clear();
        }

        private void DestroyFormingObject(Component part)
        {
            if (part != null)
            {
                _formingObjects.Remove(part.gameObject);
                DestroyObject(part.gameObject);
            }
        }

        // Safe to call any time: the skip path and the finally block both land here.
        private void ReleaseForming()
        {
            ReleaseGatherSouls();
            foreach (GameObject go in _formingObjects)
            {
                DestroyObject(go);
            }

            _formingObjects.Clear();
            DestroyObject(_formingSquare);
            _formingSquare = null;
            foreach (SpriteRenderer renderer in _maskedRenderers)
            {
                if (renderer != null)
                {
                    renderer.maskInteraction = SpriteMaskInteraction.None;
                }
            }

            _maskedRenderers.Clear();
            if (_bog != null)
            {
                _bog.StopAndRelease();
                _bog = null;
            }

            if (_risingBody != null)
            {
                // A child goes back to its own offset; the root is put back by PositionBoss or the skip snap
                if (_risingIsChild)
                {
                    _risingBody.localPosition = _risingBodyHome;
                }
                else
                {
                    _risingBody.position = _risingBodyHome;
                }

                _risingBody = null;
            }
        }

        private static void DestroyObject(UnityEngine.Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(target);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static float SearchSeconds =>
            CameraTailSeconds + SearchStartDelaySeconds + SearchDartsSeconds + SearchSettleSeconds + FormingSeconds;

        private static float SearchDartsSeconds
        {
            get
            {
                float total = 0f;
                foreach (Vector4 dart in SearchDarts)
                {
                    total += dart.z + dart.w;
                }

                return total;
            }
        }

        // Keys line up with the beats' own durations. The camera starts each chase late and arrives after the shadow
        // is gone (the lag), and holds are keys with the same pose so the camera eases through them instead of stopping dead.
        private void BuildIntroCameraTrack(Settings settings, Vector2 bossSpot, float baseOrtho)
        {
            ArenaExtents(settings, bossSpot, out float floorY, out _, out float arenaLeft, out float arenaRight);
            float bgDur = Mathf.Max(0.05f, settings.ShadowBackgroundFlyDurationSeconds);
            float pauseDur = Mathf.Max(0f, settings.ShadowPauseDurationSeconds);
            float fgDur = Mathf.Max(0.05f, settings.ShadowForegroundFlyDurationSeconds);
            float establish = Mathf.Max(0.05f, settings.EstablishingHoldDurationSeconds);

            float chase = baseOrtho * 0.85f;
            float search = baseOrtho * 0.95f;
            float chaseY = floorY + 1.8f;
            Vector2 altar = bossSpot + new Vector2(0f, 0.4f);
            float camLeft = ClampCamera(settings, new Vector2(arenaLeft - 10f, chaseY), chase).x;
            float camRight = ClampCamera(settings, new Vector2(arenaRight + 10f, chaseY), chase).x;

            _track.Clear();
            _trackTime = 0f;
            // Hold on the player until the first shadow streaks past them, then take off after it from rest
            float bgStart = establish;
            float bgLeftX = settings.Bounds != null ? settings.Bounds.ArenaLeftX - 5.5f : bossSpot.x - 16f;
            float bgRightX = settings.Bounds != null ? settings.Bounds.ArenaRightX + 5.5f : bossSpot.x + 16f;
            float passTime = bgStart + bgDur * InverseSmooth(Mathf.InverseLerp(bgLeftX, bgRightX, _camPos.x));
            AddKey(settings, 0f, _camPos, _camOrtho);
            AddKey(settings, passTime, _camPos, _camOrtho);
            AddKey(settings, Mathf.Max(bgStart + bgDur + CameraTailSeconds, passTime + 0.4f), new Vector2(camRight, chaseY), chase);

            float fgStart = bgStart + bgDur + pauseDur;
            AddKey(settings, Mathf.Max(fgStart + ShadowTurnDelaySeconds, bgStart + bgDur + CameraTailSeconds + 0.05f), new Vector2(camRight, chaseY), chase);
            AddKey(settings, fgStart + fgDur + CameraTailSeconds, new Vector2(camLeft, chaseY), chase);

            float t = fgStart + fgDur + CameraTailSeconds + SearchStartDelaySeconds;
            AddKey(settings, t, new Vector2(camLeft, chaseY), chase);
            foreach (Vector4 dart in SearchDarts)
            {
                var look = new Vector2(altar.x + dart.x, altar.y + dart.y);
                t += dart.z;
                AddKey(settings, t, look, search);
                t += dart.w;
                AddKey(settings, t, look, search);
            }

            t += SearchSettleSeconds;
            AddKey(settings, t, altar, search);
            AddKey(settings, fgStart + fgDur + SearchSeconds, altar, baseOrtho * 0.9f); // placeholder hold creeps in a touch

            _trackActive = true;
        }

        // Inverse of smoothstep on [0,1], so the camera knows when the eased shadow crosses a given point.
        private static float InverseSmooth(float y) => 0.5f - Mathf.Sin(Mathf.Asin(1f - 2f * Mathf.Clamp01(y)) / 3f);

        private void AddKey(Settings settings, float time, Vector2 pos, float ortho)
        {
            pos = ClampCamera(settings, pos, ortho);
            _track.Add(new CamKey { Time = time, Pose = new Vector3(pos.x, pos.y, ortho) });
        }

        private void StepCameraTrack(Settings settings, float dt)
        {
            if (!_trackActive || _track.Count == 0)
            {
                return;
            }

            _trackTime += dt;
            Vector3 pose = EvaluateTrack(_trackTime);
            PathShot(settings, new Vector2(pose.x, pose.y), pose.z, dt);
        }

        // Cubic Hermite through the keys. Tangents are the average neighbouring slope, zeroed at holds and turnarounds and
        // capped so the camera never overshoots a key: velocity stays continuous, so one move flows into the next.
        private Vector3 EvaluateTrack(float time)
        {
            int last = _track.Count - 1;
            if (time <= _track[0].Time)
            {
                return _track[0].Pose;
            }

            if (time >= _track[last].Time)
            {
                return _track[last].Pose;
            }

            int i = 0;
            while (i < last - 1 && time > _track[i + 1].Time)
            {
                i++;
            }

            CamKey a = _track[i];
            CamKey b = _track[i + 1];
            float h = Mathf.Max(1e-4f, b.Time - a.Time);
            float u = Mathf.Clamp01((time - a.Time) / h);
            Vector3 ma = TrackTangent(i);
            Vector3 mb = TrackTangent(i + 1);
            float u2 = u * u;
            float u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * a.Pose + (u3 - 2f * u2 + u) * h * ma + (-2f * u3 + 3f * u2) * b.Pose + (u3 - u2) * h * mb;
        }

        private Vector3 TrackTangent(int i)
        {
            if (i <= 0 || i >= _track.Count - 1)
            {
                return Vector3.zero;
            }

            Vector3 left = (_track[i].Pose - _track[i - 1].Pose) / Mathf.Max(1e-4f, _track[i].Time - _track[i - 1].Time);
            Vector3 right = (_track[i + 1].Pose - _track[i].Pose) / Mathf.Max(1e-4f, _track[i + 1].Time - _track[i].Time);
            return new Vector3(SlopeAt(left.x, right.x), SlopeAt(left.y, right.y), SlopeAt(left.z, right.z));
        }

        private static float SlopeAt(float left, float right)
        {
            if (left * right <= 0f)
            {
                return 0f;
            }

            float m = (left + right) * 0.5f;
            float cap = 3f * Mathf.Min(Mathf.Abs(left), Mathf.Abs(right));
            return Mathf.Clamp(m, -cap, cap);
        }

        private async Awaitable PanAsync(Settings settings, Vector2 to, float toOrtho, float seconds, CancellationToken ct, bool easeIn = false, bool easeOut = false)
        {
            Vector2 from = _camPos;
            float fromOrtho = _camOrtho;
            float lastP = 0f;
            await WaitSkippableAsync(
                settings,
                seconds,
                ct,
                p =>
                {
                    float e = easeIn ? p * p * p : easeOut ? 1f - (1f - p) * (1f - p) * (1f - p) : Smooth(p);
                    PathShot(settings, Vector2.Lerp(from, to, e), Mathf.Lerp(fromOrtho, toOrtho, e), (p - lastP) * seconds);
                    lastP = p;
                });
        }

        // One authored step of a camera move. The path is pre-clamped (stricter than the engine's clamp, which then never
        // pins it mid-move), and the lean comes from the camera's own horizontal speed so it settles when the camera stops.
        private void PathShot(Settings settings, Vector2 pos, float ortho, float dt)
        {
            pos = ClampCamera(settings, pos, ortho);
            if (dt > 0f)
            {
                float vx = (pos.x - _camPos.x) / dt;
                float target = Mathf.Clamp(-vx * LeanDegreesPerUnitSpeed, -MaxLeanDegrees, MaxLeanDegrees);
                _leanRoll = Mathf.Lerp(_leanRoll, target, 1f - Mathf.Exp(-LeanResponse * dt));
                SetCameraRoll(settings, _leanRoll);
            }

            _camPos = pos;
            _camOrtho = ortho;
            settings.CameraFollow?.BeginFocusOverride(pos, CameraPathSmoothSeconds, ortho, bypassBounds: false);
            UpdateChainAnchors();
        }

        // Same clamp as CameraFollow2D, widened for the largest lean so a rolled frame's corners stay inside the level.
        private Vector2 ClampCamera(Settings settings, Vector2 pos, float ortho)
        {
            CameraFollow2D follow = settings.CameraFollow;
            if (follow == null || _camera == null || !follow.UseBounds)
            {
                return pos;
            }

            Rect bounds = follow.CurrentBounds;
            float sin = Mathf.Sin(MaxLeanDegrees * Mathf.Deg2Rad);
            float cos = Mathf.Cos(MaxLeanDegrees * Mathf.Deg2Rad);
            float halfWidth = ortho * _camera.aspect;
            float extentX = halfWidth * cos + ortho * sin;
            float extentY = ortho * cos + halfWidth * sin;
            pos.x = Mathf.Clamp(pos.x, bounds.xMin + extentX, Mathf.Max(bounds.xMin + extentX, bounds.xMax - extentX));
            pos.y = Mathf.Clamp(pos.y, bounds.yMin + extentY, Mathf.Max(bounds.yMin + extentY, bounds.yMax - extentY));
            return pos;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private async Awaitable RunBossAppearAsync(Settings settings, Vector2 bossSpot, float baseOrtho, CancellationToken ct)
        {
            DeathContext ctx = settings.DeathBossController != null ? settings.DeathBossController.Context : null;
            SpriteRenderer body = ctx != null ? ctx.BossSpriteRenderer : null;

            SetBossVisible(settings, true);
            PositionBoss(settings, bossSpot, facing: -1);

            // He crouches into the scream's wind-up; the roar, flash and burst wait for the scream to open
            PlayedArrivalScream = true;
            PlayBossAnimation(settings, "scream", facing: -1);
            ctx?.BurstCloakWisps(22);
            StartMusicOnce(settings, skipIntro: false);

            // The chains reel the camera in while he crouches into the wind-up, then it punches in closer as the scream
            // bursts open and lands on his face right at the freeze
            _trackActive = false;
            Vector2 face = FaceOf(body, bossSpot);
            float clip = ctx != null && ctx.Animator != null ? ctx.Animator.CurrentClipDurationSeconds : 1.5f;
            float windup = clip * ScreamHoldFraction;
            float release = clip * (ScreamWindupFraction - ScreamHoldFraction);
            float burst = clip * (ScreamFreezeFraction - ScreamWindupFraction);
            _chainPulling = true;
            _pullFromOrtho = _camOrtho;
            _pullToOrtho = baseOrtho * FreezeRunUpZoom;
            if (_bindingChains.Count > 0)
            {
                settings.CameraFollow?.Shake(0.22f, 0.2f);
                ctx?.PlaySfx(ctx.Data != null && ctx.Data.Audio != null ? ctx.Data.Audio.ChainGrabSfx : null, 0.5f);
            }

            await PanAsync(settings, face, baseOrtho * FreezeRunUpZoom, Mathf.Max(0.05f, windup), ct, easeIn: true);
            if (WasSkipped)
            {
                return;
            }

            // Held breath: he freezes with his hand over his face, the chains strain and the camera creeps in a touch
            _screamHeld = true;
            ctx?.Animator?.SetAnimSpeed(0.01f);
            await WaitSkippableAsync(
                settings,
                ScreamHoldSeconds,
                ct,
                p =>
                {
                    PathShot(settings, face, baseOrtho * Mathf.Lerp(FreezeRunUpZoom, FreezeRunUpZoom * 0.9f, Smooth(p)), Time.unscaledDeltaTime);
                    settings.CameraFollow?.Shake(0.03f + 0.05f * p, 0.08f);
                });
            ctx?.Animator?.SetAnimSpeed(1f);
            _screamHeld = false;
            if (WasSkipped)
            {
                return;
            }

            // The hand comes away from his face
            await PanAsync(settings, face, baseOrtho * FreezeRunUpZoom * 0.9f, Mathf.Max(0.05f, release), ct);
            if (WasSkipped)
            {
                return;
            }

            // The scream bursts out: roar, flash, the scream wave, then the punch-in
            PlayVfx(settings, VfxConfig(settings)?.InterphaseScreamVfx, bossSpot + new Vector2(0f, 0.6f));
            settings.ScreenFlashOverlay?.TryPulse(IntroArrivalFlashColor, 0.3f, 0.35f);
            PlayIntroSfx(settings);
            settings.CameraFollow?.Shake(0.34f, 0.38f);
            await PanAsync(settings, FaceOf(body, bossSpot), baseOrtho * FreezeZoom, Mathf.Max(0.05f, burst), ct, easeOut: true);
            if (WasSkipped)
            {
                return;
            }

            // Freeze frame: stop the whole world (wisps, effects, animation) on the held pose
            _leanRoll = 0f;
            SetCameraRoll(settings, 0f);
            settings.CameraFollow?.StepCamera(0.25f); // land the zoom now: the camera stops stepping itself while time is frozen
            UpdateChainAnchors();
            foreach (DeathChainEntity chain in _bindingChains)
            {
                chain?.Tick(1f / 60f); // pin the hands to the final frame before time stops
            }

            settings.HitStop?.Trigger(FreezeFrameSeconds + 1f); // ended explicitly below; the margin only keeps it from ending early
            settings.CameraFollow?.Punch(Vector2.down, 0.35f, 0.2f);

            BuildNameOverlay(settings);
            bool landed = false;
            await WaitSkippableAsync(
                settings,
                FreezeFrameSeconds,
                ct,
                p =>
                {
                    AnimateNameOverlay(p);
                    if (!landed && p >= NameLandFraction)
                    {
                        landed = true;
                        settings.CameraFollow?.Shake(0.3f, 0.2f);
                    }
                });
            ReleaseNameOverlay();
            if (WasSkipped)
            {
                return; // the finally block clears the hit-stop
            }

            // Unfreeze: the scream plays out with a heavy shake and a slight pull back
            BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
            BreakBindingChains(settings);
            settings.CameraFollow?.Shake(0.4f, 0.4f);
            Frame(settings, _camPos, 0.5f, baseOrtho * FreezePullBackZoom);
        }

        private static Vector2 FaceOf(SpriteRenderer body, Vector2 bossSpot)
        {
            if (body == null || body.sprite == null)
            {
                return bossSpot + new Vector2(0f, 1f);
            }

            Bounds b = body.bounds;
            return new Vector2(b.center.x, b.center.y + b.size.y * FreezeFaceHeightFraction);
        }

        // Runtime UGUI under the title card's own Canvas: no scene edits, and the chain links reuse the boss chain's sprites.
        // The name goes on a slanted band across the lower third, clear of the letterbox bars.
        private void BuildNameOverlay(Settings settings)
        {
            ReleaseNameOverlay();
            CanvasGroup titleGroup = settings.BossTitleCanvasGroup;
            var host = titleGroup != null ? titleGroup.transform.parent as RectTransform : null;
            if (host == null || titleGroup.GetComponentInParent<Canvas>() == null)
            {
                return;
            }

            _overlayWidth = Mathf.Max(1f, host.rect.width);
            float height = Mathf.Max(1f, host.rect.height);

            // A sibling just behind the scene's title card, so it draws over the letterbox like the card does
            _nameOverlay = new GameObject("IntroNameOverlay", typeof(RectTransform));
            var root = (RectTransform)_nameOverlay.transform;
            root.SetParent(host, false);
            Stretch(root);
            root.SetSiblingIndex(titleGroup.transform.GetSiblingIndex());

            float barFraction = settings.Letterbox != null
                ? settings.Letterbox.BarHeightFraction
                : BossCinematicLetterboxOverlay.DefaultBarHeightFraction;
            float bandHeight = height * 0.2f;
            float bandWidth = _overlayWidth * 1.5f;
            float centerY = -(0.5f - barFraction) * height + 0.5f * bandHeight + 0.15f * height;

            var bandGo = new GameObject("Band", typeof(RectTransform), typeof(Image));
            _band = (RectTransform)bandGo.transform;
            _band.SetParent(root, false);
            _band.anchorMin = _band.anchorMax = new Vector2(0.5f, 0.5f);
            _band.sizeDelta = new Vector2(bandWidth, bandHeight);
            _band.localRotation = Quaternion.Euler(0f, 0f, BandAngleDegrees);
            _bandHome = new Vector2(0f, centerY);
            _band.anchoredPosition = _bandHome;
            var bandImage = bandGo.GetComponent<Image>();
            bandImage.color = new Color32(18, 0, 24, 217);
            bandImage.raycastTarget = false;

            AddEdgeStrip(_band, top: true, height * 0.008f);
            AddEdgeStrip(_band, top: false, height * 0.008f);

            var links = settings.DeathBossController != null && settings.DeathBossController.Context != null && settings.DeathBossController.Context.ChainPrefab != null
                ? settings.DeathBossController.Context.ChainPrefab.LinkSprites
                : null;
            if (links != null && links.Count > 0)
            {
                float linkSize = height * 0.032f;
                AddChainRow(_band, links, bandWidth, bandHeight * 0.5f + linkSize * 0.4f, linkSize, dir: 1f, speed: 0.5f);
                AddChainRow(_band, links, bandWidth, -(bandHeight * 0.5f + linkSize * 0.4f), linkSize, dir: -1f, speed: 0.35f);
            }

            // Fonts and strings come from the scene's own title card so the Vietnamese subtitle keeps a font that renders it
            Text sceneTitle = titleGroup.transform.Find("TitleText") != null ? titleGroup.transform.Find("TitleText").GetComponent<Text>() : null;
            Text sceneSub = titleGroup.transform.Find("SubtitleText") != null ? titleGroup.transform.Find("SubtitleText").GetComponent<Text>() : null;
            Font titleFont = sceneTitle != null ? sceneTitle.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Font subFont = sceneSub != null ? sceneSub.font : titleFont;
            string title = sceneTitle != null && !string.IsNullOrEmpty(sceneTitle.text) ? sceneTitle.text : "DEATH";
            string subtitle = sceneSub != null && !string.IsNullOrEmpty(sceneSub.text) ? sceneSub.text : "Tử Thần";

            _nameText = AddBandText(_band, "Name", titleFont, Mathf.RoundToInt(height * 0.13f), SpaceOut(title, "  "),
                new Color32(246, 236, 216, 255), new Vector2(bandWidth, bandHeight * 0.65f), new Vector2(0f, bandHeight * 0.1f));
            _nameText.fontStyle = FontStyle.Bold;
            _nameText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(3f, -4f);
            _nameHome = _nameText.rectTransform.anchoredPosition;

            // Epithet: spaced capitals in lilac with a dark outline and a faint purple halo, between rules that draw outward
            _subText = AddBandText(_band, "Subtitle", subFont, Mathf.RoundToInt(height * 0.038f), SpaceOut(subtitle.ToUpperInvariant(), " "),
                new Color32(214, 186, 255, 255), new Vector2(bandWidth, bandHeight * 0.3f), new Vector2(0f, -bandHeight * 0.3f));
            _subText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -2f);

            float ruleGap = _subText.preferredWidth * 0.5f + height * 0.02f;
            float ruleY = _subText.rectTransform.anchoredPosition.y;
            _subRuleLength = height * 0.09f;
            _subRules[0] = AddRule(_band, new Vector2(-ruleGap, ruleY), -1f, height);
            _subRules[1] = AddRule(_band, new Vector2(ruleGap, ruleY), 1f, height);
            SetTextAlpha(_nameText, 0f);
            SetTextAlpha(_subText, 0f);
        }

        private static void AddEdgeStrip(RectTransform band, bool top, float thickness)
        {
            var strip = new GameObject("Edge", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = (RectTransform)strip.transform;
            rect.SetParent(band, false);
            float anchorY = top ? 1f : 0f;
            rect.anchorMin = new Vector2(0f, anchorY);
            rect.anchorMax = new Vector2(1f, anchorY);
            rect.pivot = new Vector2(0.5f, anchorY);
            rect.sizeDelta = new Vector2(0f, thickness);
            rect.anchoredPosition = Vector2.zero;
            strip.color = new Color32(176, 110, 255, 255);
            strip.raycastTarget = false;
        }

        private static Text AddBandText(RectTransform band, string name, Font font, int fontSize, string content, Color color, Vector2 size, Vector2 position)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(band, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = color;
            text.text = content;
            text.raycastTarget = false;
            return text;
        }

        private void AddChainRow(RectTransform parent, IReadOnlyList<Sprite> links, float span, float y, float linkSize, float dir, float speed)
        {
            var rowGo = new GameObject("ChainRow", typeof(RectTransform));
            var row = (RectTransform)rowGo.transform;
            row.SetParent(parent, false);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
            row.anchoredPosition = new Vector2(0f, y);

            float spacing = linkSize * 0.8f;
            int pattern = links.Count;
            float period = spacing * pattern;
            int count = Mathf.CeilToInt((span + period * 2f) / spacing);
            for (int i = 0; i < count; i++)
            {
                var link = new GameObject("Link", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                link.transform.SetParent(row, false);
                var linkRect = (RectTransform)link.transform;
                linkRect.sizeDelta = new Vector2(linkSize, linkSize);
                linkRect.anchoredPosition = new Vector2((i - count / 2) * spacing, 0f);
                link.sprite = links[i % pattern];
                link.preserveAspect = true;
                link.color = new Color(1f, 1f, 1f, 0.55f);
                link.raycastTarget = false;
            }

            _overlayRows.Add(new OverlayRow { Rect = row, Direction = dir, Speed = _overlayWidth * speed, Period = period });
        }

        private void AnimateNameOverlay(float progress)
        {
            if (_band == null)
            {
                return;
            }

            // The band shoots in along its own angle, then wipes off the far side as the scream resumes
            Vector2 along = _band.localRotation * Vector2.right;
            float enter = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress / 0.08f), 3f);
            float exit = Smooth(Mathf.Clamp01((progress - 0.85f) / 0.15f));
            float offset = (1f - enter) * _overlayWidth * 1.4f - exit * _overlayWidth * 1.8f;
            _band.anchoredPosition = _bandHome + along * offset;

            // The name slams in from oversize with a little overshoot, then creeps so the freeze isn't dead
            float slam = Mathf.Clamp01((progress - 0.06f) / 0.10f);
            const float c1 = 1.70158f;
            float back = 1f + (c1 + 1f) * Mathf.Pow(slam - 1f, 3f) + c1 * Mathf.Pow(slam - 1f, 2f);
            _nameText.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(1.6f, 1f, back);
            SetTextAlpha(_nameText, slam);
            _nameText.rectTransform.anchoredPosition = _nameHome + new Vector2(_overlayWidth * 0.02f * Mathf.Clamp01(progress / 0.85f), 0f);
            // The epithet settles in from wide while its rules draw outward to diamond tips
            float sub = Mathf.Clamp01((progress - 0.18f) / 0.12f);
            SetTextAlpha(_subText, sub);
            _subText.rectTransform.localScale = new Vector3(Mathf.Lerp(1.35f, 1f, 1f - Mathf.Pow(1f - sub, 3f)), 1f, 1f);
            float rule = 1f - Mathf.Pow(1f - Mathf.Clamp01((progress - 0.24f) / 0.14f), 3f);
            foreach (RectTransform r in _subRules)
            {
                if (r != null)
                {
                    r.gameObject.SetActive(rule > 0f);
                    r.sizeDelta = new Vector2(_subRuleLength * rule, r.sizeDelta.y);
                }
            }

            foreach (OverlayRow row in _overlayRows)
            {
                float rowOffset = row.Direction * row.Speed * progress;
                row.Rect.anchoredPosition = new Vector2(row.Period > 0f ? rowOffset % row.Period : rowOffset, row.Rect.anchoredPosition.y);
            }
        }

        // A thin purple rule growing outward from the epithet, with a diamond riding its far end.
        private static RectTransform AddRule(RectTransform band, Vector2 position, float side, float height)
        {
            var rule = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)rule.transform;
            rect.SetParent(band, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(side < 0f ? 1f : 0f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(0f, height * 0.004f);
            var image = rule.GetComponent<Image>();
            image.color = new Color32(176, 110, 255, 255);
            image.raycastTarget = false;

            var tip = new GameObject("Diamond", typeof(RectTransform), typeof(Image));
            var tipRect = (RectTransform)tip.transform;
            tipRect.SetParent(rect, false);
            float edge = side < 0f ? 0f : 1f;
            tipRect.anchorMin = tipRect.anchorMax = new Vector2(edge, 0.5f);
            tipRect.sizeDelta = new Vector2(height * 0.016f, height * 0.016f);
            tipRect.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var tipImage = tip.GetComponent<Image>();
            tipImage.color = new Color32(214, 186, 255, 255);
            tipImage.raycastTarget = false;
            rule.SetActive(false);
            return rect;
        }

        // Letter-spaces a string; combining marks stay glued to their letter so Vietnamese accents survive.
        private static string SpaceOut(string text, string gap)
        {
            string composed = text.Normalize(NormalizationForm.FormC);
            var sb = new StringBuilder(composed.Length * (gap.Length + 1));
            for (int i = 0; i < composed.Length; i++)
            {
                char c = composed[i];
                if (i > 0 && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(gap);
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        private static void SetTextAlpha(Text text, float alpha)
        {
            Color c = text.color;
            c.a = Mathf.Clamp01(alpha);
            text.color = c;
        }

        private void ReleaseNameOverlay()
        {
            if (_nameOverlay != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_nameOverlay);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_nameOverlay);
                }

                _nameOverlay = null;
            }

            _band = null;
            _nameText = null;
            _subText = null;
            _subRules[0] = null;
            _subRules[1] = null;
            _overlayRows.Clear();
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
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

                StepCameraTrack(settings, effectiveDt);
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

        private static void PlayBossAnimation(Settings settings, string stateName, int facing)
        {
            if (settings.DeathBossController?.Context == null)
            {
                return;
            }

            settings.DeathBossController.Context.Motor.SetFacing(facing);
            settings.DeathBossController.Context.Animator.SetFacing(facing);
            settings.DeathBossController.Context.Animator.PlayState(stateName);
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
