using System;
using System.Collections.Generic;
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
        private const float CameraPathSmoothSeconds = 0.03f;
        private const float CameraStartFraction = 0.3f;   // the camera only starts moving this far into a pass: that is the lag
        private const float CameraTailSeconds = 0.25f;    // the camera keeps arriving after the shadow is gone
        private const float MaxLeanDegrees = 4f;
        private const float LeanDegreesPerUnitSpeed = 0.12f;
        private const float LeanFollow = 0.25f;
        private const float SearchSweepUnits = 4.5f;
        private const float SearchLookHoldSeconds = 0.3f;
        private const float SearchPanSeconds = 0.55f;
        private const float SearchReturnSeconds = 0.45f;
        private const float FormingPlaceholderSeconds = 0.6f;
        private const float FreezeFrameSeconds = 1.4f;
        private const float FreezeAnimSpeed = 0.01f;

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
        private CanvasGroup _nameOverlayGroup;
        private RectTransform _titleCard;
        private Vector2 _titleCardHome;
        private float _overlayWidth;
        private Camera _camera;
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

                // Shot C1: wide establishing shot of the sealed arena
                Frame(settings, bossSpot + new Vector2(0f, 0.6f), 0.9f, baseOrtho * 1.12f);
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

            float ortho = baseOrtho * 0.85f;
            float camY = floorY + 1.8f;
            float camLeft = ClampCamX(settings, leftX, ortho);
            float camRight = ClampCamX(settings, rightX, ortho);

            // Pass A: Distant phantom silhouette glides Left -> Right behind cathedral ruins
            SetShadowActive(settings.ShadowBackground, true);
            SetShadowActive(settings.ShadowForeground, false);
            PlaySfxClip(settings, settings.ShadowSwooshSfx, 0.55f);

            // Hard cut to where he enters, then the camera sets off late and arrives after he is gone
            Cut(settings, new Vector2(camLeft, camY), ortho);
            float total = bgDur + CameraTailSeconds;
            float lastP = 0f;
            await WaitSkippableAsync(
                settings,
                total,
                ct,
                q =>
                {
                    float sp = Mathf.Clamp01(q * total / bgDur);
                    if (settings.ShadowBackground != null)
                    {
                        float eased = sp * sp * (3f - 2f * sp);
                        float x = Mathf.Lerp(leftX, rightX, eased);
                        float y = bgY + Mathf.Sin(sp * Mathf.PI) * 0.65f;
                        settings.ShadowBackground.position = new Vector3(x, y, settings.ShadowBackground.position.z);
                        SetShadowAlpha(settings.ShadowBackground, Mathf.Clamp01(Mathf.Sin(sp * Mathf.PI) * 1.85f) * 0.88f);
                    }

                    float lag = Smooth(Mathf.Clamp01((q - CameraStartFraction) / (1f - CameraStartFraction)));
                    PathShot(settings, new Vector2(Mathf.Lerp(camLeft, camRight, lag), camY), ortho, (q - lastP) * total);
                    lastP = q;
                });

            SetShadowActive(settings.ShadowBackground, false);
            if (WasSkipped)
            {
                return;
            }

            // Suspense beat: the camera holds where it ended while the lean settles, so pass B starts from here
            await HoldAsync(settings, pauseDur, ct);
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

            total = fgDur + CameraTailSeconds;
            lastP = 0f;
            try
            {
                await WaitSkippableAsync(
                    settings,
                    total,
                    ct,
                    q =>
                    {
                        float sp = Mathf.Clamp01(q * total / fgDur);
                        if (settings.ShadowForeground != null)
                        {
                            float eased = sp < 0.5f
                                ? 4f * sp * sp * sp
                                : 1f - Mathf.Pow(-2f * sp + 2f, 3f) * 0.5f;
                            float x = Mathf.Lerp(rightX, leftX, eased);
                            float y = fgY - Mathf.Sin(sp * Mathf.PI) * 0.35f;
                            settings.ShadowForeground.position = new Vector3(x, y, settings.ShadowForeground.position.z);
                            SetShadowAlpha(settings.ShadowForeground, Mathf.Clamp01(Mathf.Sin(sp * Mathf.PI) * 2.2f) * 0.94f);
                        }

                        float lag = Smooth(Mathf.Clamp01((q - CameraStartFraction) / (1f - CameraStartFraction)));
                        PathShot(settings, new Vector2(Mathf.Lerp(camRight, camLeft, lag), camY), ortho, (q - lastP) * total);
                        lastP = q;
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

        private async Awaitable RunSearchAsync(Settings settings, Vector2 bossSpot, float baseOrtho, CancellationToken ct)
        {
            Vector2 altar = bossSpot + new Vector2(0f, 0.4f);
            float ortho = baseOrtho * 0.95f;

            // Still looking where he vanished, sweep across to the other side, hold, then come back to the empty altar
            await PanAsync(settings, new Vector2(_camPos.x, altar.y), ortho, SearchLookHoldSeconds, ct);
            if (WasSkipped)
            {
                return;
            }

            await PanAsync(settings, new Vector2(altar.x + SearchSweepUnits, altar.y), ortho, SearchPanSeconds, ct);
            if (WasSkipped)
            {
                return;
            }

            await HoldAsync(settings, SearchLookHoldSeconds, ct);
            if (WasSkipped)
            {
                return;
            }

            await PanAsync(settings, altar, ortho, SearchReturnSeconds, ct);
            if (WasSkipped)
            {
                return;
            }

            // Placeholder hold on the empty altar: Death's forming effect goes here later
            await HoldAsync(settings, FormingPlaceholderSeconds, ct);
        }

        private async Awaitable PanAsync(Settings settings, Vector2 to, float toOrtho, float seconds, CancellationToken ct)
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
                    float e = Smooth(p);
                    PathShot(settings, Vector2.Lerp(from, to, e), Mathf.Lerp(fromOrtho, toOrtho, e), (p - lastP) * seconds);
                    lastP = p;
                });
        }

        private Awaitable HoldAsync(Settings settings, float seconds, CancellationToken ct) =>
            PanAsync(settings, _camPos, _camOrtho, seconds, ct);

        // Hard cut: the camera lands on the shot immediately and no lean is generated by the jump.
        private void Cut(Settings settings, Vector2 pos, float ortho)
        {
            pos.x = ClampCamX(settings, pos.x, ortho);
            _camPos = pos;
            _camOrtho = ortho;
            settings.CameraFollow?.BeginFocusOverride(pos, CutSmoothTime, ortho, bypassBounds: true);
        }

        // One authored step of a camera move. Bounds are clamped here, so the path never freezes against the engine's clamp,
        // and the lean comes from the camera's own horizontal speed so it settles by itself when the camera stops.
        private void PathShot(Settings settings, Vector2 pos, float ortho, float dt)
        {
            pos.x = ClampCamX(settings, pos.x, ortho);
            float vx = dt > 0f ? (pos.x - _camPos.x) / dt : 0f;
            _camPos = pos;
            _camOrtho = ortho;
            float target = Mathf.Clamp(-vx * LeanDegreesPerUnitSpeed, -MaxLeanDegrees, MaxLeanDegrees);
            _leanRoll = Mathf.Lerp(_leanRoll, target, LeanFollow);
            SetCameraRoll(settings, _leanRoll);
            settings.CameraFollow?.BeginFocusOverride(pos, CameraPathSmoothSeconds, ortho, bypassBounds: true);
        }

        private float ClampCamX(Settings settings, float x, float ortho)
        {
            if (settings.Bounds == null || _camera == null)
            {
                return x;
            }

            float halfWidth = ortho * _camera.aspect;
            float min = settings.Bounds.ArenaLeftX + halfWidth;
            float max = settings.Bounds.ArenaRightX - halfWidth;
            return min <= max ? Mathf.Clamp(x, min, max) : (settings.Bounds.ArenaLeftX + settings.Bounds.ArenaRightX) * 0.5f;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private async Awaitable RunBossAppearAsync(Settings settings, Vector2 bossSpot, float baseOrtho, CancellationToken ct)
        {
            SetBossVisible(settings, true);
            PositionBoss(settings, bossSpot, facing: -1);
            // Near-zero animation speed holds the first frame while the camera punches in
            PlayBossAnimation(settings, "scream", facing: -1, speed: FreezeAnimSpeed);
            SetCameraRoll(settings, 0f);
            Frame(settings, bossSpot + new Vector2(0f, 0.3f), 0.08f, baseOrtho * 0.6f);
            settings.CameraFollow?.Punch(Vector2.down, 0.4f, 0.2f);
            settings.ScreenFlashOverlay?.TryPulse(IntroArrivalFlashColor, 0.3f, 0.35f);

            BuildNameOverlay(settings);
            await WaitSkippableAsync(settings, FreezeFrameSeconds, ct, progress => AnimateNameOverlay(settings, progress));
            ReleaseNameOverlay();
            SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);
        }

        // Runtime UGUI under the title card's own Canvas: no scene edits, and the chain links reuse the boss chain's sprites.
        private void BuildNameOverlay(Settings settings)
        {
            ReleaseNameOverlay();
            CanvasGroup titleGroup = settings.BossTitleCanvasGroup;
            Canvas canvas = titleGroup != null ? titleGroup.GetComponentInParent<Canvas>() : null;
            if (canvas == null)
            {
                return;
            }

            var canvasRect = (RectTransform)canvas.transform;
            _overlayWidth = Mathf.Max(1f, canvasRect.rect.width);
            float height = Mathf.Max(1f, canvasRect.rect.height);

            _nameOverlay = new GameObject("IntroNameOverlay", typeof(RectTransform), typeof(CanvasGroup));
            var root = (RectTransform)_nameOverlay.transform;
            root.SetParent(canvasRect, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            root.SetSiblingIndex(titleGroup.transform.GetSiblingIndex()); // behind the title card
            _nameOverlayGroup = _nameOverlay.GetComponent<CanvasGroup>();
            _nameOverlayGroup.alpha = 0f;
            _nameOverlayGroup.blocksRaycasts = false;
            _nameOverlayGroup.interactable = false;

            var tint = new GameObject("Tint", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            tint.transform.SetParent(root, false);
            Stretch((RectTransform)tint.transform);
            tint.color = new Color(0.04f, 0.0f, 0.08f, 0.6f);
            tint.raycastTarget = false;

            // Huge ghost-name streaks sliding across in opposing directions
            Font font = titleGroup.GetComponentInChildren<Text>() != null
                ? titleGroup.GetComponentInChildren<Text>().font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            AddNameRow(root, font, height * 0.20f, height * 0.17f, dir: -1f, speed: 0.55f, alpha: 0.16f);
            AddNameRow(root, font, 0f, height * 0.17f, dir: 1f, speed: 0.4f, alpha: 0.10f);
            AddNameRow(root, font, -height * 0.20f, height * 0.17f, dir: -1f, speed: 0.7f, alpha: 0.16f);

            // Chain rows above and below, scrolling against each other
            var links = settings.DeathBossController != null && settings.DeathBossController.Context != null && settings.DeathBossController.Context.ChainPrefab != null
                ? settings.DeathBossController.Context.ChainPrefab.LinkSprites
                : null;
            if (links != null && links.Count > 0)
            {
                AddChainRow(root, links, height * 0.40f, height * 0.085f, dir: 1f, speed: 1.0f);
                AddChainRow(root, links, height * 0.31f, height * 0.06f, dir: -1f, speed: 1.4f);
                AddChainRow(root, links, -height * 0.31f, height * 0.06f, dir: 1f, speed: 1.4f);
                AddChainRow(root, links, -height * 0.40f, height * 0.085f, dir: -1f, speed: 1.0f);
            }

            _titleCard = titleGroup.transform as RectTransform;
            _titleCardHome = _titleCard != null ? _titleCard.anchoredPosition : Vector2.zero;
        }

        private void AddNameRow(RectTransform root, Font font, float y, float fontSize, float dir, float speed, float alpha)
        {
            var go = new GameObject("NameStreak", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(root, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(_overlayWidth * 4f, fontSize * 1.3f);
            rect.anchoredPosition = new Vector2(0f, y);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = Mathf.RoundToInt(fontSize);
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.color = new Color(0.78f, 0.55f, 1f, alpha);
            text.text = "DEATH      DEATH      DEATH      DEATH      DEATH      DEATH";
            text.raycastTarget = false;
            _overlayRows.Add(new OverlayRow { Rect = rect, Direction = dir, Speed = _overlayWidth * speed, Period = 0f });
        }

        private void AddChainRow(RectTransform root, IReadOnlyList<Sprite> links, float y, float linkSize, float dir, float speed)
        {
            var rowGo = new GameObject("ChainRow", typeof(RectTransform));
            var row = (RectTransform)rowGo.transform;
            row.SetParent(root, false);
            row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
            row.anchoredPosition = new Vector2(0f, y);

            float spacing = linkSize * 0.8f;
            int pattern = links.Count;
            float period = spacing * pattern;
            int count = Mathf.CeilToInt((_overlayWidth + period * 2f) / spacing);
            for (int i = 0; i < count; i++)
            {
                var link = new GameObject("Link", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                link.transform.SetParent(row, false);
                var linkRect = (RectTransform)link.transform;
                linkRect.sizeDelta = new Vector2(linkSize, linkSize);
                linkRect.anchoredPosition = new Vector2((i - count / 2) * spacing, 0f);
                link.sprite = links[i % pattern];
                link.preserveAspect = true;
                link.raycastTarget = false;
            }

            _overlayRows.Add(new OverlayRow { Rect = row, Direction = dir, Speed = _overlayWidth * speed, Period = period });
        }

        private void AnimateNameOverlay(Settings settings, float progress)
        {
            if (_nameOverlay != null)
            {
                float edge = Mathf.Min(1f, progress / 0.1f, (1f - progress) / 0.12f);
                _nameOverlayGroup.alpha = Mathf.Clamp01(edge);
                foreach (OverlayRow row in _overlayRows)
                {
                    float offset = row.Direction * row.Speed * progress;
                    // Chain rows wrap each pattern repeat so the scroll never runs out of links
                    row.Rect.anchoredPosition = new Vector2(row.Period > 0f ? offset % row.Period : offset, row.Rect.anchoredPosition.y);
                }
            }

            // The title card slams in from the right, holds, then tears off to the left
            if (_titleCard != null)
            {
                float x = 0f;
                if (progress < 0.2f)
                {
                    float k = progress / 0.2f;
                    x = Mathf.Pow(1f - k, 3f) * _overlayWidth;
                }
                else if (progress > 0.8f)
                {
                    float k = (progress - 0.8f) / 0.2f;
                    x = -k * k * k * _overlayWidth;
                }

                _titleCard.anchoredPosition = _titleCardHome + new Vector2(x, 0f);
                SetTitleCardVisual(settings.BossTitleCanvasGroup, 1f, 1f);
            }
        }

        private void ReleaseNameOverlay()
        {
            if (_titleCard != null)
            {
                _titleCard.anchoredPosition = _titleCardHome;
                _titleCard = null;
            }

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
                _nameOverlayGroup = null;
            }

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
