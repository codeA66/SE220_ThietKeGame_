using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Unscaled-time cinematic dragging the Player underground through East Wing via DeathChainEntity
    /// into DeathArena.unity. Keeps the Player kinematic/invulnerable during a successful LoadSceneAsync
    /// and restores Player control/physics strictly on failure or cancellation.
    /// </summary>
    public sealed class ExitToAdeleSequence
    {
        public const float DefaultDiveSpeed = 14.5f;
        public const float DefaultPreGrabDelaySeconds = 0.55f;
        public const float DefaultChainSpeedOverrideUnitsPerSec = 13.5f;
        public const float DefaultGrabHoldSeconds = 0.62f;
        public const float DefaultChainMaxTravelSeconds = 1.6f;
        public const float DefaultDiveDurationSeconds = 0.72f;
        public const float DefaultFadeOutDurationSeconds = 0.42f;
        private const float ChainSpawnDepthOffsetUnits = 7.5f;
        private const float DiveChainAnchorDepthOffsetUnits = 24.0f;
        private const float SyncStepFallbackSeconds = 0.05f;
        private static readonly Color CyanGradientColor = new Color(0.25f, 0.92f, 1f, 0.85f);

        public sealed class Settings
        {
            public RunSession RunSession;
            public PlayerController Player;
            public CameraFollow2D CameraFollow;
            public BossScreenFadeOverlay FadeOverlay;
            public HitStop HitStop;
            public VfxSpawner VfxSpawner;
            public DeathChainEntity ChainPrefab;
            public SpriteRenderer WhiteGradientOverlay;
            public VfxDefinition ChainGrabVfx;
            public AudioClip ChainGrabSfx;
            public int DeathArenaBuildIndex = 2;
            public float DiveSpeed = DefaultDiveSpeed;
            public float PreGrabDelaySeconds = DefaultPreGrabDelaySeconds;
            public float ChainSpeedOverrideUnitsPerSec = DefaultChainSpeedOverrideUnitsPerSec;
            public float GrabHoldSeconds = DefaultGrabHoldSeconds;
            public float ChainMaxTravelSeconds = DefaultChainMaxTravelSeconds;
            public float DiveDurationSeconds = DefaultDiveDurationSeconds;
            public float FadeOutDurationSeconds = DefaultFadeOutDurationSeconds;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
            public Func<int, bool> SceneLoader;
        }

        public bool SceneLoadStarted { get; private set; }
        public bool ChainGrabbed { get; private set; }
        public bool ContinuationStaged { get; private set; }

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            SceneLoadStarted = false;
            ChainGrabbed = false;
            ContinuationStaged = false;

            if (settings == null)
            {
                return false;
            }

            bool sceneLoadStarted = false;
            DeathChainEntity activeChain = null;
            bool hadGradient = settings.WhiteGradientOverlay != null;
            bool gradientWasActive = hadGradient && settings.WhiteGradientOverlay.gameObject.activeSelf;
            Vector3 originalGradientScale = hadGradient ? settings.WhiteGradientOverlay.transform.localScale : Vector3.one;
            float baseOrtho = ResolveBaseOrthoSize(settings.CameraFollow);

            try
            {
                ct.ThrowIfCancellationRequested();

                settings.Player?.EnterTransitionLock();
                MinimapHud.SetSequenceBlocked(true);
                CombatAudioHub.FadeAmbient(0f, 0.35f);

                if (settings.Player != null)
                {
                    Vector2 p = settings.Player.transform.position;
                    settings.CameraFollow?.BeginFocusOverride(
                        p + new Vector2(0f, -0.5f),
                        smoothTime: 0.35f,
                        targetOrthoSize: baseOrtho * 0.92f,
                        bypassBounds: false);
                }

                settings.CameraFollow?.Shake(0.32f, 0.45f);
                await RampCyanGradientAsync(settings, originalGradientScale, settings.PreGrabDelaySeconds, ct);

                if (settings.Player != null)
                {
                    Vector2 playerPos = settings.Player.transform.position;
                    Vector2 chainOrigin = new Vector2(playerPos.x, playerPos.y - ChainSpawnDepthOffsetUnits);
                    activeChain = SpawnChain(settings.ChainPrefab, chainOrigin);
                    if (activeChain != null)
                    {
                        bool grabSignaled = false;
                        activeChain.AutoTickInUnityLifecycle = settings.WaitUnscaled == null && Application.isPlaying;
                        activeChain.HonorTargetInvulnerability = false;
                        activeChain.Initialize(
                            chainOrigin,
                            settings.Player.transform,
                            DeathChainEntity.DefaultGrabRadiusUnits,
                            (_, _) =>
                            {
                                grabSignaled = true;
                                ChainGrabbed = true;
                            },
                            targetOffset: new Vector2(0f, 0.8f),
                            vfxSpawner: settings.VfxSpawner,
                            grabVfx: settings.ChainGrabVfx,
                            grabSfx: settings.ChainGrabSfx);
                        if (settings.ChainSpeedOverrideUnitsPerSec > 0f)
                        {
                            activeChain.SetSpeedOverride(settings.ChainSpeedOverrideUnitsPerSec);
                        }

                        await WaitUntilChainGrabsAsync(settings, activeChain, () => grabSignaled || activeChain.HasGrabbed, ct);

                        // Dramatic grab-hold freeze so Player clearly reads the spectral rotting hand & chain wrapped around them
                        ct.ThrowIfCancellationRequested();
                        if (settings.HitStop != null && settings.HitStop.isActiveAndEnabled && settings.WaitUnscaled == null)
                        {
                            settings.HitStop.Trigger(0.08f);
                        }

                        settings.CameraFollow?.BeginFocusOverride(
                            playerPos + new Vector2(0f, 0.25f),
                            smoothTime: 0.22f,
                            targetOrthoSize: baseOrtho * 0.84f,
                            bypassBounds: false);
                        settings.CameraFollow?.Shake(0.26f, 0.30f);

                        if (settings.GrabHoldSeconds > 0f)
                        {
                            await WaitDurationWithChainTickAsync(settings, activeChain, settings.GrabHoldSeconds, ct);
                        }
                    }

                    ct.ThrowIfCancellationRequested();
                    settings.CameraFollow?.Punch(Vector2.down, 0.45f, 0.28f);
                    settings.CameraFollow?.Shake(0.45f, 0.38f);
                    settings.CameraFollow?.BeginFocusOverride(
                        playerPos + new Vector2(0f, -3.5f),
                        smoothTime: 0.40f,
                        targetOrthoSize: baseOrtho * 0.90f,
                        bypassBounds: true);
                    if (activeChain != null)
                    {
                        activeChain.SetOriginPosition(new Vector2(playerPos.x, playerPos.y - DiveChainAnchorDepthOffsetUnits));
                    }

                    settings.Player.BeginForcedDive(Mathf.Max(1f, settings.DiveSpeed), noclipGround: true);
                }

                await WaitDurationWithChainTickAsync(settings, activeChain, settings.DiveDurationSeconds, ct);
                await FadeOverlayAsync(settings, 1f, settings.FadeOutDurationSeconds, ct);

                ct.ThrowIfCancellationRequested();

                bool staged = TryStageContinuation(settings.RunSession, settings.Player);
                ContinuationStaged = staged;

                int buildIndex = ResolveDeathArenaBuildIndex(settings.DeathArenaBuildIndex);
                bool loadAccepted = TryStartSceneLoad(settings.SceneLoader, buildIndex);
                if (loadAccepted)
                {
                    sceneLoadStarted = true;
                    SceneLoadStarted = true;
                }
                else if (staged)
                {
                    RunSession.ClearContinuation();
                    ContinuationStaged = false;
                }
            }
            catch (OperationCanceledException)
            {
                if (!sceneLoadStarted && ContinuationStaged)
                {
                    RunSession.ClearContinuation();
                    ContinuationStaged = false;
                }
            }
            finally
            {
                if (activeChain != null)
                {
                    activeChain.DisposeChain();
                }

                if (hadGradient && settings.WhiteGradientOverlay != null)
                {
                    settings.WhiteGradientOverlay.transform.localScale = originalGradientScale;
                    settings.WhiteGradientOverlay.gameObject.SetActive(sceneLoadStarted && gradientWasActive);
                }

                if (!sceneLoadStarted)
                {
                    BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
                    settings.CameraFollow?.EndFocusOverride(0f);
                    settings.CameraFollow?.SnapToTarget();
                    settings.FadeOverlay?.ResetImmediate();
                    CombatAudioHub.FadeAmbient(1f, 0.35f);
                    MinimapHud.SetSequenceBlocked(false);
                    settings.Player?.RestorePlayerControlAndPhysics();
                }
            }

            return sceneLoadStarted;
        }

        private static bool TryStageContinuation(RunSession runSession, PlayerController player)
        {
            if (player == null || player.RunStats == null || player.Weapons == null)
            {
                return false;
            }

            string originPath = runSession != null && !string.IsNullOrEmpty(runSession.RestartScenePath)
                ? runSession.RestartScenePath
                : RunSession.SecondStagePath;

            return RunSession.TryAdvanceStage(
                RunSession.SecondStagePath,
                originPath,
                player.CaptureRunProgress(),
                EnterDeathArenaSequence.ArrivalCinematicId);
        }

        private static int ResolveDeathArenaBuildIndex(int configuredBuildIndex)
        {
            int byPath = SceneUtility.GetBuildIndexByScenePath(RunSession.ThirdStagePath);
            if (byPath >= 0)
            {
                return byPath;
            }

            return configuredBuildIndex;
        }

        private static bool TryStartSceneLoad(Func<int, bool> customLoader, int buildIndex)
        {
            if (customLoader != null)
            {
                return customLoader(buildIndex);
            }

            if (!Application.isPlaying)
            {
                return false;
            }

            AsyncOperation op = buildIndex >= 0
                ? SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single)
                : null;
            if (op == null)
            {
                op = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            }

            return op != null;
        }

        private static DeathChainEntity SpawnChain(DeathChainEntity prefab, Vector2 origin)
        {
            if (prefab != null)
            {
                return UnityEngine.Object.Instantiate(prefab, new Vector3(origin.x, origin.y, 0f), Quaternion.identity);
            }

            var runtimeGo = new GameObject("ExitToAdele_DeathChain");
            runtimeGo.transform.position = new Vector3(origin.x, origin.y, 0f);
            return runtimeGo.AddComponent<DeathChainEntity>();
        }

        private static void ShowCyanGradient(SpriteRenderer renderer, float alphaScale = 1f)
        {
            if (renderer == null)
            {
                return;
            }

            Color c = CyanGradientColor;
            c.a = CyanGradientColor.a * Mathf.Clamp01(alphaScale);
            renderer.color = c;
            renderer.gameObject.SetActive(true);
        }

        private static async Awaitable RampCyanGradientAsync(
            Settings settings,
            Vector3 targetScale,
            float durationSeconds,
            CancellationToken ct)
        {
            SpriteRenderer renderer = settings.WhiteGradientOverlay;
            if (renderer == null || durationSeconds <= 0f || settings.WaitUnscaled != null)
            {
                ShowCyanGradient(renderer, 1f);
                await WaitDurationAsync(settings, durationSeconds, ct);
                return;
            }

            ShowCyanGradient(renderer, 0f);
            float elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                ct.ThrowIfCancellationRequested();
                float dt = await StepFrameUnscaledAsync(settings, ct);
                float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
                if (Mathf.Approximately(nextElapsed, elapsed))
                {
                    continue;
                }

                elapsed = nextElapsed;
                float p = Mathf.Clamp01(elapsed / durationSeconds);
                float eased = 1f - Mathf.Pow(1f - p, 2f);
                ShowCyanGradient(renderer, eased);
                renderer.transform.localScale = new Vector3(
                    targetScale.x,
                    targetScale.y * Mathf.Lerp(0.35f, 1f, eased),
                    targetScale.z);
            }

            ShowCyanGradient(renderer, 1f);
            renderer.transform.localScale = targetScale;
        }

        private static float ResolveBaseOrthoSize(CameraFollow2D camFollow)
        {
            if (camFollow != null && camFollow.TryGetComponent(out Camera cam) && cam.orthographic && cam.orthographicSize > 0f)
            {
                return cam.orthographicSize;
            }

            return 7f;
        }

        private static async Awaitable WaitUntilChainGrabsAsync(
            Settings settings,
            DeathChainEntity chain,
            Func<bool> isGrabbed,
            CancellationToken ct)
        {
            float maxWait = Mathf.Max(0.05f, settings.ChainMaxTravelSeconds);
            float elapsed = 0f;
            int guard = 0;
            bool useSyncGuard = settings.WaitUnscaled != null;

            while (elapsed < maxWait && !isGrabbed() && chain != null && !chain.IsDisposed && (!useSyncGuard || guard < 240))
            {
                ct.ThrowIfCancellationRequested();
                if (useSyncGuard)
                {
                    guard++;
                }

                float dt = await StepFrameUnscaledAsync(settings, ct);
                float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
                if (Mathf.Approximately(nextElapsed, elapsed))
                {
                    continue;
                }

                if (!chain.AutoTickInUnityLifecycle && dt > 0f)
                {
                    chain.Tick(dt);
                }

                elapsed = nextElapsed;
            }
        }

        private static async Awaitable WaitDurationWithChainTickAsync(
            Settings settings,
            DeathChainEntity chain,
            float duration,
            CancellationToken ct)
        {
            if (duration <= 0f)
            {
                return;
            }

            if (chain == null || chain.AutoTickInUnityLifecycle)
            {
                await WaitDurationAsync(settings, duration, ct);
                return;
            }

            float elapsed = 0f;
            int guard = 0;
            bool useSyncGuard = settings.WaitUnscaled != null;
            while (elapsed < duration && (!useSyncGuard || guard < 240))
            {
                ct.ThrowIfCancellationRequested();
                if (useSyncGuard)
                {
                    guard++;
                }

                float dt = await StepFrameUnscaledAsync(settings, ct);
                float nextElapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
                if (Mathf.Approximately(nextElapsed, elapsed))
                {
                    continue;
                }

                if (chain != null && !chain.IsDisposed && dt > 0f)
                {
                    chain.Tick(dt);
                }

                elapsed = nextElapsed;
            }
        }

        private static async Awaitable WaitDurationAsync(Settings settings, float seconds, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (seconds <= 0f)
            {
                return;
            }

            if (settings.WaitUnscaled != null)
            {
                await settings.WaitUnscaled(seconds, ct);
                return;
            }

            await BossUnscaledWait.WaitForUnscaledSecondsAsync(seconds, ct, hitStop: settings.HitStop);
        }

        private static async Awaitable FadeOverlayAsync(Settings settings, float targetAlpha, float duration, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (settings.FadeOverlay == null)
            {
                return;
            }

            if (settings.WaitUnscaled != null)
            {
                await settings.WaitUnscaled(Mathf.Max(0f, duration), ct);
                settings.FadeOverlay.SetAlphaImmediate(targetAlpha);
                return;
            }

            await settings.FadeOverlay.FadeToAsync(targetAlpha, duration, ct);
        }

        private static async Awaitable<float> StepFrameUnscaledAsync(Settings settings, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (settings.WaitUnscaled != null)
            {
                float dt = settings.UnscaledDeltaTimeProvider != null
                    ? Mathf.Max(0.001f, settings.UnscaledDeltaTimeProvider())
                    : SyncStepFallbackSeconds;
                await settings.WaitUnscaled(dt, ct);
                return dt;
            }

            await Awaitable.NextFrameAsync(ct);
            return settings.UnscaledDeltaTimeProvider != null
                ? Mathf.Max(0f, settings.UnscaledDeltaTimeProvider())
                : Time.unscaledDeltaTime;
        }
    }
}
