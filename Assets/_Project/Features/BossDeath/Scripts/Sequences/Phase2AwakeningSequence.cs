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
        private static readonly Color AwakeningFlashColor = new Color(1.0f, 0.86f, 0.35f, 1f);
        private static readonly Color InterludeSkyTint = new Color32(118, 146, 186, 255);
        private static readonly Color InterludeSkyWash = new Color32(22, 34, 56, 128);
        private static readonly Color InterludeFog = new Color32(86, 114, 144, 200);
        private static readonly Color InterludeGlobal = new Color32(132, 152, 182, 255);
        private static readonly Color InterludeBrazier = new Color32(165, 116, 76, 255);
        private static readonly Color InterludeParallaxMidTint = new Color32(128, 148, 184, 255);
        private static readonly Color InterludeGroundMistTint = new Color32(104, 126, 158, 200);
        private static readonly Color AwakeningSkyTint = new Color32(232, 118, 156, 255);
        private static readonly Color AwakeningSkyWash = new Color32(78, 42, 82, 92);
        private static readonly Color AwakeningFog = new Color32(186, 102, 114, 225);
        private static readonly Color AwakeningGlobal = new Color32(212, 152, 168, 255);
        private static readonly Color AwakeningBrazier = new Color32(246, 159, 0, 255);
        private static readonly Color AwakeningMoonRayTint = new Color32(238, 176, 148, 255);
        private static readonly Color AwakeningParallaxMidTint = new Color32(178, 112, 142, 255);
        private static readonly Color AwakeningGroundMistTint = new Color32(192, 118, 134, 235);
        private static readonly Color Stage2ASkyTint = new Color32(240, 92, 118, 255);
        private static readonly Color Stage2ASkyWash = new Color32(66, 28, 52, 144);
        private static readonly Color Stage2AFog = new Color32(172, 74, 96, 210);
        private static readonly Color Stage2AGlobal = new Color32(196, 126, 142, 255);
        private static readonly Color Stage2ABrazier = new Color32(246, 159, 0, 255);
        private static readonly Color Stage2AMoonRayTint = new Color32(234, 138, 144, 255);
        private static readonly Color Stage2AParallaxMidTint = new Color32(170, 94, 122, 255);
        private static readonly Color Stage2AGroundMistTint = new Color32(166, 82, 108, 210);
        private static readonly Color EclipseBarFillColor = new Color32(209, 47, 63, 255);   // #D12F3F
        private static readonly Color EclipseBarTrailColor = new Color32(217, 167, 74, 255); // #D9A74A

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
            public Action<AudioClip, string, string> PlayVo;
            public Action CollectVitalityRemnantIfNeeded;
            public Action ClearStrayProjectiles;
            public Func<float, CancellationToken, Awaitable> WaitUnscaled;
            public Func<float> UnscaledDeltaTimeProvider;
        }

        private float _skipHoldElapsed;

        public bool WasSkipped { get; private set; }
        public bool CompletedSuccessfully { get; private set; }
        public bool MusicStarted { get; private set; }
        public bool AppliedSnap { get; private set; }

        public async Awaitable<bool> RunAsync(Settings settings, CancellationToken ct)
        {
            _skipHoldElapsed = 0f;
            WasSkipped = false;
            CompletedSuccessfully = false;
            MusicStarted = false;
            AppliedSnap = false;

            if (settings == null)
            {
                return false;
            }

            bool canceled = false;
            float baseOrtho = ResolveBaseOrthoSize(settings.CameraFollow);
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            Vector2 corpseOrigin = new Vector2(4.50f, floorY + 0.55f);
            Vector2 awakenAnchor = new Vector2(3.50f, floorY + 2.75f);

            try
            {
                ct.ThrowIfCancellationRequested();

                settings.Player?.EnterTransitionLock();
                DarkFantasyHud.SetVisible(false);
                MinimapHud.SetSequenceBlocked(true);
                settings.Player?.Context?.Bow?.ResetShots();
                settings.ClearStrayProjectiles?.Invoke();
                settings.NextPhase?.PrepareForIntro();

                if (settings.Phase2Controller != null && settings.Phase2Controller.Context != null)
                {
                    settings.Phase2Controller.Context.SetDissolve(1f, 0.35f);
                    settings.Phase2Controller.Context.SetBossVisualVisible(false);
                }

                // E1 (0.00-0.65s): Clear lingering Phase 1 lightning, collect remnant, clamp Hero <= 11.60u, slam walls/BossDoor, Interlude sky shift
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
                    0.48f,
                    InterludeBrazier,
                    0.24f,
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

                await WaitSkippableAsync(settings, 0.65f, ct, null);

                // E2 (0.65-1.55s): Whip-drag camera left to fallen Phase 1 corpse
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(4.50f, floorY + 1.85f), 0.42f, baseOrtho * 0.88f);
                    if (settings.BossCoreLight != null)
                    {
                        settings.BossCoreLight.enabled = true;
                        settings.BossCoreLight.intensity = 0.55f;
                    }

                    if (settings.Phase2Data != null)
                    {
                        PlaySfx(settings, settings.Phase2Data.Audio.CorpseLevitateSfx, 0.80f);
                        PlaySfx(settings, settings.Phase2Data.Audio.HeartbeatRiserSfx, 0.85f);
                    }

                    await WaitSkippableAsync(settings, 0.90f, ct, null);
                }

                // E3 (1.55-2.75s): Vertical levitation & Phase 1 dissolve (0 -> 1) + SkyRig acceleration
                if (!WasSkipped)
                {
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(4.00f, floorY + 3.30f), 0.55f, baseOrtho * 0.92f);
                    await WaitSkippableAsync(
                        settings,
                        1.20f,
                        ct,
                        progress =>
                        {
                            float eased = progress * progress * (3f - 2f * progress);
                            Vector2 pos = Vector2.Lerp(corpseOrigin, awakenAnchor, eased);
                            if (settings.Phase1Transform != null)
                            {
                                settings.Phase1Transform.position = new Vector3(pos.x, pos.y, settings.Phase1Transform.position.z);
                            }

                            settings.Phase1Controller?.Context?.Animator?.SetDissolve(eased, 0.35f);
                            settings.SkyRig?.SetAtmosphere(
                                Mathf.Lerp(0.55f, 1.80f, eased),
                                Color.Lerp(InterludeSkyTint, AwakeningSkyTint, eased),
                                Color.Lerp(InterludeSkyWash, AwakeningSkyWash, eased),
                                Color.Lerp(InterludeFog, AwakeningFog, eased),
                                Color.Lerp(InterludeGlobal, AwakeningGlobal, eased),
                                Mathf.Lerp(0.48f, 0.68f, eased),
                                Color.Lerp(InterludeBrazier, AwakeningBrazier, eased),
                                Mathf.Lerp(0.24f, 0.36f, eased),
                                Color.Lerp(InterludeGlobal, AwakeningMoonRayTint, eased),
                                Color.Lerp(InterludeParallaxMidTint, AwakeningParallaxMidTint, eased),
                                Color.Lerp(InterludeGroundMistTint, AwakeningGroundMistTint, eased),
                                suppressPhase1BurstFx: true);
                        });
                }

                // E4 (2.75-3.65s): Zenith bolt metamorphosis strike, photosafe flash, swap P1 -> P2, start 150 BPM DSP music
                if (!WasSkipped)
                {
                    settings.SkyRig?.SetAtmosphere(
                        1.80f,
                        AwakeningSkyTint,
                        AwakeningSkyWash,
                        AwakeningFog,
                        AwakeningGlobal,
                        0.68f,
                        AwakeningBrazier,
                        0.36f,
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
                    settings.DefeatLightningFx?.PlayStrike(awakenAnchor, awakenAnchor + new Vector2(0f, 6.0f));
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
                        progress => settings.Phase2Controller?.Context?.SetDissolve(1f - progress, 0.35f));
                }

                // E5 (3.65-5.05s): Title Card ("DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực") + HUD Eclipse Refill 0->100%
                if (!WasSkipped)
                {
                    ApplyPhase2TitleTexts(settings.BossTitleCanvasGroup, settings.Phase2Data);
                    SetTitleCardAlpha(settings.BossTitleCanvasGroup, 1f);
                    settings.CameraFollow?.BeginFocusOverride(new Vector2(5.80f, floorY + 3.60f), 0.50f, baseOrtho * 1.02f);

                    if (settings.BossHealthBarHud != null && settings.NextPhase != null)
                    {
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
                            float refill = Mathf.Clamp01(progress / 0.65f);
                            float easedRefill = 1f - Mathf.Pow(1f - refill, 3f);
                            settings.BossHealthBarHud?.SetRefillFraction(easedRefill);
                            if (progress > 0.85f)
                            {
                                SetTitleCardAlpha(settings.BossTitleCanvasGroup, Mathf.Clamp01((1f - progress) / 0.15f));
                            }
                        });
                }

                // E6-E7 (5.05-6.00s): Retract letterbox, glide camera back to Hero/combat
                if (!WasSkipped)
                {
                    SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);
                    settings.Letterbox?.Hide(BossCinematicLetterboxOverlay.DefaultHideDurationSeconds);
                    settings.CameraFollow?.EndFocusOverride(0.45f);
                    await WaitSkippableAsync(settings, 0.95f, ct, null);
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
                SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);
                BossEncounterController.ResetNonMenuHitStop(settings.HitStop);

                bool snapImmediately = WasSkipped || canceled || ct.IsCancellationRequested || settings.WaitUnscaled != null;
                if (snapImmediately)
                {
                    settings.Letterbox?.ResetImmediate();
                    settings.CameraFollow?.EndFocusOverride(0f);
                    settings.CameraFollow?.SnapToTarget();
                }

                DarkFantasyHud.SetVisible(true);
                MinimapHud.SetSequenceBlocked(false);
                settings.Player?.RestorePlayerControlAndPhysics();

                if (!canceled && !ct.IsCancellationRequested &&
                    settings.Player != null &&
                    (settings.Player.Health == null || settings.Player.Health.IsAlive))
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
            float floorY = settings.Bounds != null ? settings.Bounds.FloorY : 0f;
            Vector2 awakenAnchor = new Vector2(3.50f, floorY + 2.75f);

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
                0.56f,
                Stage2ABrazier,
                0.30f,
                Stage2AMoonRayTint,
                Stage2AParallaxMidTint,
                Stage2AGroundMistTint,
                suppressPhase1BurstFx: true);
            settings.DefeatLightningFx?.ClearImmediate();
            settings.ScreenFlashOverlay?.ClearImmediate();
            settings.Letterbox?.ResetImmediate();
            SetTitleCardAlpha(settings.BossTitleCanvasGroup, 0f);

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

        private static void HidePhase1Corpse(Settings settings, float floorY)
        {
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

        private static void ApplyPhase2TitleTexts(CanvasGroup titleGroup, BossDeathPhase2Data phase2Data)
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
                mainText.text = mainTitle;
            }

            Transform subTr = titleGroup.transform.Find("SubtitleText");
            if (subTr != null && subTr.TryGetComponent(out Text subText))
            {
                subText.text = subTitle;
            }
        }

        private static void SetTitleCardAlpha(CanvasGroup titleGroup, float alpha)
        {
            if (titleGroup == null)
            {
                return;
            }

            titleGroup.alpha = Mathf.Clamp01(alpha);
            titleGroup.blocksRaycasts = false;
            titleGroup.interactable = false;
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
