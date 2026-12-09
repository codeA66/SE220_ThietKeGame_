using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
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
        public const float DefaultDiveSpeed = 24f;
        public const float DefaultPreGrabDelaySeconds = 0.35f;
        public const float DefaultChainMaxTravelSeconds = 1.2f;
        public const float DefaultDiveDurationSeconds = 0.45f;
        public const float DefaultFadeOutDurationSeconds = 0.35f;
        private const float ChainSpawnDepthOffsetUnits = 6.5f;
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
            public AudioSource SfxSource;
            public int DeathArenaBuildIndex = 2;
            public float DiveSpeed = DefaultDiveSpeed;
            public float PreGrabDelaySeconds = DefaultPreGrabDelaySeconds;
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

            try
            {
                ct.ThrowIfCancellationRequested();

                settings.Player?.EnterTransitionLock();
                MinimapHud.SetSequenceBlocked(true);

                ShowCyanGradient(settings.WhiteGradientOverlay);
                settings.CameraFollow?.Shake(0.32f, 0.45f);

                await WaitDurationAsync(settings, settings.PreGrabDelaySeconds, ct);

                if (settings.Player != null)
                {
                    Vector2 playerPos = settings.Player.transform.position;
                    Vector2 chainOrigin = new Vector2(playerPos.x, playerPos.y - ChainSpawnDepthOffsetUnits);
                    activeChain = SpawnChain(settings.ChainPrefab, chainOrigin);
                    if (activeChain != null)
                    {
                        bool grabSignaled = false;
                        activeChain.AutoTickInUnityLifecycle = settings.WaitUnscaled == null && Application.isPlaying;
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

                        if (settings.SfxSource != null && settings.ChainGrabSfx != null && settings.SfxSource.isActiveAndEnabled)
                        {
                            settings.SfxSource.PlayOneShot(settings.ChainGrabSfx, 0.9f);
                        }

                        await WaitUntilChainGrabsAsync(settings, activeChain, () => grabSignaled || activeChain.HasGrabbed, ct);
                    }

                    ct.ThrowIfCancellationRequested();
                    settings.CameraFollow?.Shake(0.42f, 0.35f);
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
                    settings.WhiteGradientOverlay.gameObject.SetActive(sceneLoadStarted && gradientWasActive);
                }

                if (!sceneLoadStarted)
                {
                    BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
                    settings.FadeOverlay?.ResetImmediate();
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
            if (configuredBuildIndex >= 0)
            {
                return configuredBuildIndex;
            }

            return SceneUtility.GetBuildIndexByScenePath(RunSession.ThirdStagePath);
        }

        private static bool TryStartSceneLoad(Func<int, bool> customLoader, int buildIndex)
        {
            if (customLoader != null)
            {
                return customLoader(buildIndex);
            }

            if (buildIndex < 0 || !Application.isPlaying)
            {
                return false;
            }

            AsyncOperation op = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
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

        private static void ShowCyanGradient(SpriteRenderer renderer)
        {
            if (renderer == null)
            {
                return;
            }

            renderer.color = CyanGradientColor;
            renderer.gameObject.SetActive(true);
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

            while (elapsed < maxWait && !isGrabbed() && chain != null && !chain.IsDisposed && guard < 240)
            {
                ct.ThrowIfCancellationRequested();
                guard++;

                float dt = await StepFrameUnscaledAsync(settings, ct);
                if (!chain.AutoTickInUnityLifecycle && dt > 0f)
                {
                    chain.Tick(dt);
                }

                elapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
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
            while (elapsed < duration && guard < 240)
            {
                ct.ThrowIfCancellationRequested();
                guard++;

                float dt = await StepFrameUnscaledAsync(settings, ct);
                if (chain != null && !chain.IsDisposed && dt > 0f)
                {
                    chain.Tick(dt);
                }

                elapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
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
