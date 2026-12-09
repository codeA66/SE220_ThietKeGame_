using System;
using System.Threading;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEngine;

namespace DeadCells.BossDeath
{
    /// <summary>
    /// Arrival drop-in cinematic owned by BossEncounterController in DeathArena.unity.
    /// Runs strictly when RunSession.IncomingArrivalCinematicId == "EnterDeathArena";
    /// Direct Play skips drop-in cleanly and places the Player at EntranceSpawnPosition.
    /// </summary>
    public sealed class EnterDeathArenaSequence
    {
        public const string ArrivalCinematicId = "EnterDeathArena";
        public const float FadeInDurationSeconds = 0.25f;
        public const float PostArrivalGraceSeconds = 0.5f;
        public const float DefaultDiveSpeed = 24f;
        public const float DefaultLandingTimeoutSeconds = 2.5f;
        private const float ChainFloorDepthOffsetUnits = 2.0f;
        private const float SyncStepFallbackSeconds = 0.05f;

        public sealed class Settings
        {
            public RunSession RunSession;
            public PlayerController Player;
            public DeathArenaBounds Bounds;
            public CameraFollow2D CameraFollow;
            public BossScreenFadeOverlay FadeOverlay;
            public HitStop HitStop;
            public VfxSpawner VfxSpawner;
            public DeathChainEntity ChainPrefab;
            public VfxDefinition LandingVfx;
            public AudioClip ChainGrabSfx;
            public float DiveSpeed = DefaultDiveSpeed;
            public float FadeInDurationSeconds = EnterDeathArenaSequence.FadeInDurationSeconds;
            public float LandingTimeoutSeconds = DefaultLandingTimeoutSeconds;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
        }

        public bool CompletedDropIn { get; private set; }

        public static bool ShouldRunArrival(RunSession runSession)
        {
            return runSession != null &&
                   string.Equals(runSession.IncomingArrivalCinematicId, ArrivalCinematicId, StringComparison.Ordinal);
        }

        public static void PlacePlayerAtEntranceSpawn(
            PlayerController player,
            DeathArenaBounds bounds,
            CameraFollow2D cameraFollow,
            BossScreenFadeOverlay fadeOverlay)
        {
            fadeOverlay?.ResetImmediate();
            if (player != null && bounds != null)
            {
                player.TeleportTo(bounds.EntranceSpawnPosition, facingDirection: 1);
            }

            cameraFollow?.SnapToTarget();
        }

        public async Awaitable RunAsync(Settings settings, CancellationToken ct)
        {
            CompletedDropIn = false;
            if (settings == null || !ShouldRunArrival(settings.RunSession))
            {
                return;
            }

            DeathChainEntity activeChain = null;
            bool canceled = false;

            try
            {
                ct.ThrowIfCancellationRequested();

                // Hold full black immediately on frame 0 so there is zero 1-frame snap before fading in.
                settings.FadeOverlay?.SetAlphaImmediate(1f);
                MinimapHud.SetSequenceBlocked(true);

                Vector2 dropTop = settings.Bounds != null
                    ? settings.Bounds.EntranceDropTopPosition
                    : (settings.Player != null ? (Vector2)settings.Player.transform.position : Vector2.zero);

                if (settings.Player != null)
                {
                    settings.Player.TeleportTo(dropTop, facingDirection: 1);
                }

                settings.CameraFollow?.SnapToTarget();

                if (settings.Player != null)
                {
                    float floorY = settings.Bounds != null ? settings.Bounds.FloorY : (dropTop.y - 12f);
                    Vector2 chainOrigin = new Vector2(dropTop.x, floorY - ChainFloorDepthOffsetUnits);
                    activeChain = SpawnChain(settings.ChainPrefab, chainOrigin);
                    if (activeChain != null)
                    {
                        float initialDist = Vector2.Distance(chainOrigin, dropTop);
                        activeChain.AutoTickInUnityLifecycle = settings.WaitUnscaled == null && Application.isPlaying;
                        activeChain.SuppressGrabEffects = true;
                        activeChain.Initialize(
                            chainOrigin,
                            settings.Player.transform,
                            Mathf.Max(DeathChainEntity.DefaultGrabRadiusUnits, initialDist + 2f),
                            onTargetGrabbed: null,
                            targetOffset: new Vector2(0f, 0.8f),
                            vfxSpawner: settings.VfxSpawner,
                            grabVfx: null,
                            grabSfx: null);
                        activeChain.Tick(0.016f);
                    }

                    settings.Player.BeginForcedDive(Mathf.Max(1f, settings.DiveSpeed), noclipGround: false);
                }

                await FadeFromBlackAsync(settings, ct);
                await WaitForLandingAsync(settings, activeChain, ct);

                ct.ThrowIfCancellationRequested();

                if (activeChain != null)
                {
                    activeChain.DisposeChain();
                    activeChain = null;
                }

                settings.CameraFollow?.Shake(0.22f, 0.2f);
                if (settings.VfxSpawner != null && settings.LandingVfx != null && settings.Player != null)
                {
                    settings.VfxSpawner.Play(settings.LandingVfx, settings.Player.transform.position);
                }

                CompletedDropIn = true;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            finally
            {
                if (activeChain != null)
                {
                    activeChain.DisposeChain();
                }

                settings.FadeOverlay?.ResetImmediate();
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);
                MinimapHud.SetSequenceBlocked(false);
                settings.Player?.RestorePlayerControlAndPhysics();

                if (!canceled && !ct.IsCancellationRequested &&
                    settings.Player != null &&
                    (settings.Player.Health == null || settings.Player.Health.IsAlive))
                {
                    settings.Player.GrantBriefInvulnerability(PostArrivalGraceSeconds);
                }
            }
        }

        private static DeathChainEntity SpawnChain(DeathChainEntity prefab, Vector2 origin)
        {
            if (prefab != null)
            {
                return UnityEngine.Object.Instantiate(prefab, new Vector3(origin.x, origin.y, 0f), Quaternion.identity);
            }

            var runtimeGo = new GameObject("EnterDeathArena_DeathChain");
            runtimeGo.transform.position = new Vector3(origin.x, origin.y, 0f);
            return runtimeGo.AddComponent<DeathChainEntity>();
        }

        private static async Awaitable FadeFromBlackAsync(Settings settings, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            float fadeDuration = Mathf.Max(0f, settings.FadeInDurationSeconds);
            if (settings.FadeOverlay == null)
            {
                return;
            }

            if (settings.WaitUnscaled != null)
            {
                await settings.WaitUnscaled(fadeDuration, ct);
                settings.FadeOverlay.SetAlphaImmediate(0f);
                return;
            }

            await settings.FadeOverlay.FadeToAsync(0f, fadeDuration, ct);
        }

        private static async Awaitable WaitForLandingAsync(Settings settings, DeathChainEntity chain, CancellationToken ct)
        {
            if (settings.Player == null)
            {
                return;
            }

            float timeout = Mathf.Max(0.1f, settings.LandingTimeoutSeconds);
            float elapsed = 0f;
            int guard = 0;

            while (!settings.Player.IsForcedDiveLanded && elapsed < timeout && guard < 240)
            {
                ct.ThrowIfCancellationRequested();
                guard++;

                float dt = await StepFrameUnscaledAsync(settings, ct);
                if (chain != null && !chain.IsDisposed && !chain.AutoTickInUnityLifecycle && dt > 0f)
                {
                    chain.Tick(dt);
                }

                elapsed = BossUnscaledWait.AccumulateUnscaledDelta(elapsed, dt, settings.HitStop);
            }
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
