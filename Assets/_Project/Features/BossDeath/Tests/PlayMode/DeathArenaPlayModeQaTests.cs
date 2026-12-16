using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.NhaGiamGiengChuong;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests.Play
{
    /// <summary>
    /// Real Unity Play Mode visual & runtime verification harness for DeathArena.unity.
    /// Executes live Start()/Update()/Animator/Light2D/PostProcessing/PlayerHUD pipelines and
    /// captures 4 authentic 1280x720 Play Mode QA screenshots under production/qa/evidence/story-boss-death-phase1/.
    /// </summary>
    public sealed class DeathArenaPlayModeQaTests : InputTestFixture
    {
        private const int CaptureWidth = 1280;
        private const int CaptureHeight = 720;
        private const int Pilot480Width = 854;
        private const int Pilot480Height = 480;
        private const string QaEvidenceRelativeDir = "production/qa/evidence/story-boss-death-phase1";
        private const string Phase2QaEvidenceRelativeDir = "production/qa/evidence/story-boss-death-phase2";

        private readonly List<GameObject> _tempSpawned = new List<GameObject>();

        public override void Setup()
        {
            base.Setup();
        }

        public override void TearDown()
        {
            Time.timeScale = 1f;
            base.TearDown();
        }

        [UnityTearDown]
        public IEnumerator CleanupAfterPlayModeTest()
        {
            for (int i = _tempSpawned.Count - 1; i >= 0; i--)
            {
                if (_tempSpawned[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempSpawned[i]);
                }
            }

            _tempSpawned.Clear();
            foreach (PlayerInputReader reader in UnityEngine.Object.FindObjectsByType<PlayerInputReader>(FindObjectsInactive.Include))
            {
                if (reader != null)
                {
                    reader.SetSkipHeldForTests(false);
                    reader.enabled = false;
                }
            }

            MenuPauseState.ResetForDomainReload();
            AudioSettingsService.SetVoDuckNormalized(0f);
            Time.timeScale = 1f;
            BossScreenFlashOverlay.ReducedFlashScale = 1f;
            RunSession.ClearContinuation();
            yield return FlushGpuAndManagedMemory();
        }

        private static IEnumerator FlushGpuAndManagedMemory()
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        [UnityTest]
        public IEnumerator DeathArena_RealPlayMode_RuntimeIntegrityAndFourQaScreenshots()
        {
            RunSession.ClearContinuation();
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            // Let Start(), PlayerEquipmentHud, Animators, DeathArenaSkyRig, Light2D, and Post-Processing settle live.
            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate();
            yield return null;

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D camFollow = cam != null ? cam.GetComponent<CameraFollow2D>() : null;
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            BossHealthBarHud bossHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);
            BossCinematicLetterboxOverlay letterbox = UnityEngine.Object.FindAnyObjectByType<BossCinematicLetterboxOverlay>(FindObjectsInactive.Include);
            DeathDefeatLightningFx lightningFx = UnityEngine.Object.FindAnyObjectByType<DeathDefeatLightningFx>(FindObjectsInactive.Include);
            CanvasGroup bossTitleCard = GameObject.Find("BossCinematicOverlays")?.transform.Find("BossTitleCard")?.GetComponent<CanvasGroup>();
            DefeatScreen defeatScreen = UnityEngine.Object.FindAnyObjectByType<DefeatScreen>(FindObjectsInactive.Include);
            RunSession runSession = UnityEngine.Object.FindAnyObjectByType<RunSession>();
            DarkFantasyHud darkHud = UnityEngine.Object.FindAnyObjectByType<DarkFantasyHud>(FindObjectsInactive.Include);
            DeathArenaSkyRig skyRig = UnityEngine.Object.FindAnyObjectByType<DeathArenaSkyRig>();
            VfxSpawner vfxSpawner = UnityEngine.Object.FindAnyObjectByType<VfxSpawner>();
            ParallaxLayer2D[] parallaxLayers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);
            BossArenaContactShadow[] contactShadows = UnityEngine.Object.FindObjectsByType<BossArenaContactShadow>(FindObjectsInactive.Include);

            DeathArenaWall leftWall = GameObject.Find("LeftArenaWall")?.GetComponent<DeathArenaWall>();
            DeathArenaWall rightWall = GameObject.Find("RightArenaWall")?.GetComponent<DeathArenaWall>();
            DeathArenaWall bossDoor = GameObject.Find("BossDoor")?.GetComponent<DeathArenaWall>();

            Assert.IsNotNull(cam, "Main Camera missing in DeathArena Play Mode.");
            Assert.IsNotNull(player, "Player missing in DeathArena Play Mode.");
            Assert.IsNotNull(boss, "Boss_Death missing in DeathArena Play Mode.");
            Assert.IsNotNull(bounds, "DeathArenaBounds missing in DeathArena Play Mode.");
            Assert.IsNotNull(encounter, "BossEncounterController missing in DeathArena Play Mode.");
            Assert.IsNotNull(bossHud, "UI_BossHealthBar missing in DeathArena Play Mode.");
            Assert.IsNotNull(letterbox, "BossCinematicLetterboxOverlay missing in DeathArena Play Mode.");
            Assert.IsNotNull(lightningFx, "DeathDefeatLightningFx missing in DeathArena Play Mode.");
            Assert.IsNotNull(bossTitleCard, "BossTitleCard missing in DeathArena Play Mode.");
            Assert.IsTrue(boss.Context.IsBossVisualHidden, "Boss_Death must start hidden in Play Mode prior to RoomDeathTrigger for intro suspense.");
            Assert.IsNotNull(defeatScreen, "DefeatScreen missing in DeathArena Play Mode.");
            Assert.IsNotNull(runSession, "RunSession missing in DeathArena Play Mode.");
            Assert.IsNotNull(darkHud, "PlayerHUD DarkFantasyHud missing in DeathArena Play Mode.");
            Assert.IsNotNull(skyRig, "DeathArenaSkyRig missing in DeathArena Play Mode.");
            Assert.IsNotNull(vfxSpawner, "VfxSpawner missing in DeathArena Play Mode.");
            Assert.IsNotNull(boss.Context?.UltiDarknessBackdrop, "UltiDarknessBackdrop missing on DeathContext in Play Mode.");

            // Verify PlayerHUD Start() activated live weapon icons (zero empty black boxes!)
            PlayerEquipmentHud equipHud = darkHud.GetComponentInChildren<PlayerEquipmentHud>(true);
            Assert.IsNotNull(equipHud, "PlayerEquipmentHud missing in Play Mode.");
            Image[] hudWeaponImages = equipHud.GetComponentsInChildren<Image>(true);
            int enabledWeaponIcons = 0;
            for (int i = 0; i < hudWeaponImages.Length; i++)
            {
                if (hudWeaponImages[i].enabled &&
                    hudWeaponImages[i].sprite != null &&
                    hudWeaponImages[i].name.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    enabledWeaponIcons++;
                }
            }

            Assert.GreaterOrEqual(enabledWeaponIcons, 2,
                $"Real PlayMode PlayerHUD must display both active weapon icons (found {enabledWeaponIcons}).");

            // Verify Player rests cleanly on FloorY == 0.0 without sinking
            Assert.AreEqual(bounds.FloorY, player.transform.position.y, 0.12f,
                $"Player Y ({player.transform.position.y:F3}) must stand cleanly on FloorY ({bounds.FloorY:F3}).");

            // Verify DeathArenaSkyRig perspective scale is live
            Assert.AreEqual(DeathArenaSkyRig.PerspectiveScaleY, skyRig.PerspectiveRoot.localScale.y, 1e-3f);

            // Prevent automatic encounter AI / camera drift during staged 4-moment captures
            boss.AutoStepInUnityLifecycle = false;
            if (camFollow != null)
            {
                camFollow.enabled = false;
            }

            // Prepare deterministic output directory
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, QaEvidenceRelativeDir);
            Directory.CreateDirectory(outDir);

            // Snapshot original Canvas states and temporarily bind ScreenSpaceOverlay Canvases to ScreenSpaceCamera
            // so RenderTexture captures live PlayMode URP 2D + Post-Processing + live HUD/UI together at 1280x720.
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            var savedCanvases = new List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)>();
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Canvas c = allCanvases[i];
                if (c != null && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    savedCanvases.Add((c, c.renderMode, c.worldCamera, c.planeDistance, c.sortingLayerName, c.sortingOrder));
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = 5f;
                    c.sortingLayerName = "Foreground";
                    c.sortingOrder = 100 + c.sortingOrder;
                }
            }

            try
            {
                // =========================================================================
                // SHOT 1: DAEntrance — live PlayMode PlayerHUD, open sky vortex, Brasero sconces, GroundMist
                // =========================================================================
                DarkFantasyHud.SetVisible(true);
                bossHud.SetVisible(false, immediate: true);
                boss.Context.SetUltiDarknessAlpha(0f);
                PlacePlayerGrounded(player, new Vector3(-18.0f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();
                yield return null;

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(-13.5f, 4.4f, -10f), 7.0f);
                SyncContactShadows(contactShadows, 0.5f);
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "01_da_entrance.png"));

                // =========================================================================
                // SHOT 2: DAMiddle combat — Boss Death + rim light + 2 wooden one-way platforms + ornate bottom-center Boss HUD
                // =========================================================================
                DarkFantasyHud.SetVisible(true);
                boss.Context.SetBossVisualVisible(true);
                bossHud.Bind(boss.Health, boss.DisplayName);
                bossHud.SetVisible(true, immediate: true);
                // Bypass dormant damage filter so real live BossHealthBarHud renders ~80% crimson fill + amber damage trail,
                // then settle the transient hit-flash so Boss Death's purple cloak & #EDFBFF skull render cleanly!
                boss.Health.TakeDamage(new DamageInfo(Mathf.RoundToInt(boss.Health.Max * 0.20f), 1, 0f, 0f, false, player.gameObject, bypassDamageFilter: true));
                boss.Context.Animator?.ClearHitFlash();
                HideActiveDamagePopups();
                boss.Context.SetUltiDarknessAlpha(0f);
                PlacePlayerGrounded(player, new Vector3(-5.5f, bounds.FloorY, 0f));
                boss.transform.position = new Vector3(4.5f, 3.8f, 0f);
                yield return new WaitForFixedUpdate();
                yield return null;

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(0.0f, 4.4f, -10f), 7.0f);
                SyncContactShadows(contactShadows, 1.0f);
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "02_da_middle_combat_hud.png"));

                // =========================================================================
                // SHOT 3: SoulUltimate climax at REAL PlayMode UltiDarkness alpha = 0.85f!
                // Proves background darkens dramatically while Boss (Stage 3 aura + ChestVortexHalo),
                // Player, 4 lit chains + GrabAuraHalo/Sparks, 6 orbiting SoulOrbs with glowing trails,
                // UltiEdgeVignette, SpectralRimGlow walls, and Boss HUD stay 100% sharp!
                // =========================================================================
                DarkFantasyHud.SetVisible(true);
                boss.Health.TakeDamage(new DamageInfo(Mathf.RoundToInt(boss.Health.Max * 0.50f), 1, 0f, 0f, false, player.gameObject, bypassDamageFilter: true)); // ~30% HP
                boss.ApplyStageVisualAura(3);
                boss.Context.Animator?.ClearHitFlash();
                HideActiveDamagePopups();
                bossHud.SetVisible(true, immediate: true);
                leftWall?.Close(animate: false);
                rightWall?.Close(animate: false);
                PlacePlayerGrounded(player, new Vector3(-1.5f, bounds.FloorY, 0f));
                boss.transform.position = new Vector3(3.8f, 4.9f, 0f);

                // Spawn 6 animated orbiting SoulOrbs using Boss's live prefab and advance along orbit so TrailRenderers draw curved ribbons
                SoulOrbEntity orbPrefab = GetPrivateField<SoulOrbEntity>(boss, "_soulOrbPrefab");
                DeathChainEntity chainPrefab = GetPrivateField<DeathChainEntity>(boss, "_chainPrefab");
                Assert.IsNotNull(orbPrefab, "Boss_Death missing _soulOrbPrefab.");
                Assert.IsNotNull(chainPrefab, "Boss_Death missing _chainPrefab.");

                Vector2 bossPos = boss.transform.position;
                var spawnedOrbs = new List<SoulOrbEntity>(6);
                for (int i = 0; i < 6; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / 6f + 0.10f;
                    Vector3 orbPos = new Vector3(bossPos.x + Mathf.Cos(ang) * 2.35f, bossPos.y + Mathf.Sin(ang) * 2.35f, 0f);
                    SoulOrbEntity orb = UnityEngine.Object.Instantiate(orbPrefab, orbPos, Quaternion.identity);
                    orb.AutoTickInUnityLifecycle = false;
                    orb.Initialize(boss.transform, orbPos + new Vector3(0f, SoulOrbEntity.DefaultSpawnDropUnits, 0f), ang, 2.35f, 3.0f, easeDurationSeconds: 0f);
                    orb.BeginSpiral(4.0f);
                    _tempSpawned.Add(orb.gameObject);
                    spawnedOrbs.Add(orb);
                }

                // Spawn 4 lit RottingCorps0..4 chains from authentic above-floor origins (+1.25f / +8.25f)
                DeathChainEntity grabChain = null;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 origin = bounds.GetUltimateChainOrigin(i);
                    Assert.Greater(origin.y, bounds.FloorY, $"Chain origin #{i} must stay above FloorY.");
                    DeathChainEntity chain = UnityEngine.Object.Instantiate(chainPrefab, new Vector3(origin.x, origin.y, 0f), Quaternion.identity);
                    _tempSpawned.Add(chain.gameObject);
                    chain.AutoTickInUnityLifecycle = false;
                    chain.SelfCleanWhenTargetDead = false;
                    chain.SuppressGrabEffects = true;
                    chain.Initialize(origin, player.transform, 0.75f, null, new Vector2(0f, 1.0f));
                    chain.Tick(1.8f);
                    if (i == 0)
                    {
                        grabChain = chain;
                    }
                }

                // Hold fx_AdelechainGrab last frame + violet GrabAuraHalo & ChainGrabSparks cleanly around the Hero
                grabChain?.ShowGrabHold((Vector2)player.transform.position + new Vector2(0f, 0.95f), 1);

                // Frame camera FIRST, then activate real PlayMode UltiDarkness + ChestVortexHalo + UltiEdgeVignette at alpha = 0.85f!
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(0.0f, 4.8f, -10f), 7.6f);
                boss.Context.SetUltiDarknessAlpha(0.85f);
                Assert.IsTrue(boss.Context.UltiDarknessBackdrop.enabled, "UltiDarknessBackdrop must enable at alpha=0.85.");
                Assert.AreEqual("Actors", boss.Context.UltiDarknessBackdrop.sortingLayerName,
                    "UltiDarknessBackdrop must sit on Actors (in front of Background/Mist/Ground, behind Chains/Player/Boss/VFX).");
                Assert.AreEqual(-20, boss.Context.UltiDarknessBackdrop.sortingOrder,
                    "UltiDarknessBackdrop must sit at Actors sortingOrder -20.");
                Assert.Less(boss.Context.UltiDarknessBackdrop.sortingOrder, -2,
                    "UltiDarknessBackdrop sortingOrder must be strictly < -2 (behind Death_Chain).");

                // Step live frames while orbiting SoulOrbs + spinning ChestVortexHalo so distinct comet tails & sparks render crisply
                for (int step = 0; step < 5; step++)
                {
                    for (int o = 0; o < spawnedOrbs.Count; o++)
                    {
                        spawnedOrbs[o].TickOrb(0.018f, bossPos, boss.Context.ChestWorldPosition);
                    }

                    boss.Context.TickChestVortex(0.03f, 0.85f);
                    yield return null;
                }

                SyncContactShadows(contactShadows, 2.0f);
                boss.Context.SyncUltiDarknessBackdropToCamera();
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "03_soul_ultimate_chains.png"));
                yield return FlushGpuAndManagedMemory();

                // =========================================================================
                // SHOT 4: DAExit unlocked + PortalBackOut_0 + Ornate 9-slice DefeatScreen (PlayerHUD hidden via PanelShown!)
                // =========================================================================
                for (int i = _tempSpawned.Count - 1; i >= 0; i--)
                {
                    if (_tempSpawned[i] != null)
                    {
                        UnityEngine.Object.Destroy(_tempSpawned[i]);
                    }
                }

                _tempSpawned.Clear();
                boss.Context.SetUltiDarknessAlpha(0f);
                leftWall?.Open();
                rightWall?.Open();
                bossDoor?.Open();
                boss.gameObject.SetActive(false);

                // Clear any lingering damage popup from Shot 3 so Shot 4 victory frame is spotless
                HideActiveDamagePopups();

                PlacePlayerGrounded(player, new Vector3(19.6f, bounds.FloorY, 0f));
                SyncContactShadows(contactShadows, 3.0f);
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(13.5f, 5.1f, -10f), 7.0f);

                // Trigger real RunSession victory -> DefeatScreen.PanelShown automatically hides PlayerHUD & BossHealthBarHud!
                runSession.CompleteRun();
                defeatScreen.TickRevealAnimation(1.0f); // settle 0.18s cubic ease-out cleanly to alpha=1.0
                yield return null;

                Assert.IsTrue(defeatScreen.IsPanelShown, "DefeatScreen must be shown after RunSession.CompleteRun().");
                Assert.IsFalse(bossHud.IsVisible, "BossHealthBarHud must hide cleanly when DefeatScreen opens.");
                Assert.IsFalse(DarkFantasyHud.IsVisible, "PlayerHUD must hide cleanly when DefeatScreen opens.");

                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "04_da_exit_defeat.png"));

                // =========================================================================
                // SHOT 5: Cinematic Boss Intro Stinger (Widescreen 2.35:1 gold-trimmed letterbox +
                // Boss Death arrival scream + ornate BossTitleCard ribbon + Hold-to-Skip gold progress pill!)
                // =========================================================================
                defeatScreen.gameObject.SetActive(false);
                DarkFantasyHud.SetVisible(false);
                bossHud.SetVisible(false, immediate: true);
                boss.gameObject.SetActive(true);
                boss.Context.SetBossVisualVisible(true);
                boss.ApplyStageVisualAura(0);
                boss.Context.Motor.SetFacing(-1);
                boss.Context.Animator.SetFacing(-1);
                boss.Context.Animator.PlayState("scream");
                boss.transform.position = new Vector3(bounds.BossSpotPosition.x, bounds.BossSpotPosition.y, 0f);
                boss.Context.BurstCloakWisps(22);
                leftWall?.Open();
                rightWall?.Open();
                bossDoor?.Close(animate: false);
                PlacePlayerGrounded(player, new Vector3(-7.2f, bounds.FloorY, 0f));

                letterbox.SetImmediate(1f, showSkipPrompt: true, skipProgress01: 0.45f);
                bossTitleCard.alpha = 1f;
                bossTitleCard.transform.localScale = Vector3.one;

                // Place AdeleShadow_foreground streaking dramatically across the far-left edge for kinetic motion feel
                Transform shadowFg = GameObject.Find("AdeleShadow_foreground")?.transform;
                if (shadowFg != null)
                {
                    shadowFg.gameObject.SetActive(true);
                    shadowFg.position = new Vector3(-5.8f, bounds.BossSpotPosition.y + 0.2f, 0f);
                }

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(1.8f, 4.3f, -10f), 6.25f);
                SyncContactShadows(contactShadows, 4.0f);
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "05_cutscene_boss_intro.png"));

                if (shadowFg != null)
                {
                    shadowFg.gameObject.SetActive(false);
                }

                bossTitleCard.alpha = 0f;

                // =========================================================================
                // SHOT 6: Cathedral Defeat Finale — 0.85x wide cathedral zoom-out + widescreen letterbox +
                // Pixel-Stepped Violet Lightning Strike + dripping pure-white fx_adeleDeath spectral skull!
                // =========================================================================
                vfxSpawner.ReleaseAllActive();
                Vector2 defeatHover = bounds.BossSpotPosition + new Vector2(0f, DeathDefeatState.BossSpotHoverOffsetY);
                boss.transform.position = new Vector3(defeatHover.x, defeatHover.y, 0f);
                boss.ApplyStageVisualAura(3);
                boss.Context.SetBossRimIntensityMultiplier(2.2f);
                boss.Context.Motor.SetFacing(1);
                boss.Context.Animator.SetFacing(1);
                boss.Context.Animator.PlayState("death_loop");
                boss.Context.BurstCloakWisps(28);
                bossDoor?.Open();
                PlacePlayerGrounded(player, new Vector3(-4.2f, bounds.FloorY, 0f));

                letterbox.SetImmediate(1f, showSkipPrompt: true, skipProgress01: 0f);

                // Trigger official fx_adeleDeath dripping spectral skull at FootWorldPosition and advance ~12 frames (~0.40s)
                PooledVfx defeatSkullVfx = boss.Context.Data?.Vfx?.DeathDefeatVfx != null
                    ? vfxSpawner.PlayHandle(boss.Context.Data.Vfx.DeathDefeatVfx, boss.Context.FootWorldPosition, flipX: false, scale: 1.0f)
                    : null;
                defeatSkullVfx?.SetUnscaledTime(true);
                float defeatVfxElapsed = 0f;
                for (int frameGuard = 0; frameGuard < 90 && defeatVfxElapsed < 0.40f; frameGuard++)
                {
                    yield return null;
                    defeatVfxElapsed += Time.unscaledDeltaTime;
                }

                Vector2 lightningSky = new Vector2(defeatHover.x + 3.0f, defeatHover.y + 6.0f);
                lightningFx.PlayStrike(defeatHover, lightningSky, DeathDefeatLightningFx.DefaultStrikeDurationSeconds);

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(2.8f, 5.2f, -10f), 7.0f / DeathDefeatState.DefeatZoomFactor);
                SyncContactShadows(contactShadows, 5.0f);
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "06_cutscene_defeat_lightning.png"));

                vfxSpawner.ReleaseAllActive();
                lightningFx.ClearImmediate();
                letterbox.ResetImmediate();

                // =========================================================================
                // SHOT 7: Beat 7 Fallen Boss Corpse on FloorY (Phase 2 hook) —
                // Boss corpse rests visibly on FloorY with hurtbox disabled, scorched tint,
                // dim ember rim, and BossArenaContactShadow Stage 3 floor rim suppressed!
                // =========================================================================
                vfxSpawner.ReleaseAllActive();
                DarkFantasyHud.SetVisible(true);
                bossHud.SetVisible(false, immediate: true);
                boss.Context.SetBossRimIntensityMultiplier(1f);
                boss.Context.Motor.SetFacing(1);
                boss.Context.Animator.SetFacing(1);
                boss.Context.Animator.PlayState("death_loop");
                boss.Context.SetBossCorpseOnGround(true, bounds.FloorY);
                bossDoor?.Open();
                PlacePlayerGrounded(player, new Vector3(-2.8f, bounds.FloorY, 0f));

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(1.5f, 3.6f, -10f), 6.2f);
                SyncContactShadows(contactShadows, 6.0f);
                yield return null;

                Assert.IsTrue(boss.Context.IsBossCorpseOnGround,
                    "Beat 7 fallen corpse must set IsBossCorpseOnGround == true.");
                Assert.IsFalse(boss.Context.IsBossVisualHidden,
                    "Beat 7 fallen corpse visual must stay visible on FloorY.");
                Assert.IsTrue(boss.gameObject.activeInHierarchy && boss.Context.Animator.SpriteRenderer.enabled,
                    "Beat 7 fallen Boss SpriteRenderer must remain active on FloorY.");
                Assert.AreEqual(bounds.FloorY + 0.55f, boss.transform.position.y, 0.05f,
                    "Beat 7 fallen Boss corpse root must rest cleanly at FloorY + 0.55u.");

                bool verifiedBossContactShadow = false;
                for (int i = 0; i < contactShadows.Length; i++)
                {
                    BossArenaContactShadow shadow = contactShadows[i];
                    if (shadow != null && shadow.Target == boss.transform)
                    {
                        verifiedBossContactShadow = true;
                        Assert.IsNotNull(shadow.ShadowRenderer, "Boss contact shadow must retain ShadowRenderer.");
                        Assert.IsTrue(shadow.ShadowRenderer.enabled,
                            "Grounded contact shadow must remain active beneath fallen Boss corpse.");
                        Assert.IsNotNull(shadow.StageRimRenderer, "Boss contact shadow must wire StageRimRenderer.");
                        Assert.IsFalse(shadow.StageRimRenderer.enabled,
                            "BossArenaContactShadow stage rim must be disabled when Boss corpse rests on FloorY.");
                    }
                }

                Assert.IsTrue(verifiedBossContactShadow,
                    "DeathArena must include a BossArenaContactShadow targeting Boss_Death.");

                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "07_boss_corpse_ground.png"));

                // =========================================================================
                // SHOT 8: Live BigScytheSweep VFX — Ground preshot bursts + vertical gradient
                // column + FXAtkfauchageDown pitch-black void crescent & razor-white arc!
                // =========================================================================
                vfxSpawner.ReleaseAllActive();
                boss.Context.SetBossCorpseOnGround(false, bounds.FloorY);
                boss.AbortAndCleanup();
                boss.gameObject.SetActive(true);
                boss.Context.SetBossVisualVisible(true);
                boss.Health.Initialize(boss.Health.Max, 0f);
                DarkFantasyHud.SetVisible(true);
                bossHud.Bind(boss.Health, boss.DisplayName);
                bossHud.SetVisible(true, immediate: true);
                leftWall?.Close(animate: false);
                rightWall?.Close(animate: false);
                PlacePlayerGrounded(player, new Vector3(-3.5f, bounds.FloorY, 0f));
                boss.transform.position = new Vector3(3.5f, 3.5f, 0f);
                boss.BeginCombat();
                boss.SetStageForTests(3, clearForcedAction: true);
                Assert.IsTrue(boss.TryDispatchActionState(DeathAction.BigScytheAttack));
                for (int step = 0; step < 160 && !boss.BigScytheSweepState.ExecutedDownSweep; step++)
                {
                    boss.Tick(0.025f);
                    boss.FixedTick(0.025f);
                }

                Assert.IsTrue(boss.BigScytheSweepState.ExecutedDownSweep,
                    "Shot 08 must reach BigScytheSweep ExecuteDown to capture preshot bursts + gradient column + FXAtkfauchageDown.");
                HideActiveDamagePopups();
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(0.0f, 4.4f, -10f), 7.2f);
                SyncContactShadows(contactShadows, 7.0f);
                // Advance deterministically past Dead Cells' single 1-frame red flash (FXAtkfauchageDown_0005)
                // onto the signature #07040C void crescent + white/cobalt GlowKey arc frames (0006..0009).
                string capturedSlashSprite = null;
                float slashWaitDeadline = Time.realtimeSinceStartup + 2.0f;
                while (Time.realtimeSinceStartup < slashWaitDeadline)
                {
                    PooledVfx[] activeVfx = UnityEngine.Object.FindObjectsByType<PooledVfx>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < activeVfx.Length; i++)
                    {
                        PooledVfx vfx = activeVfx[i];
                        if (vfx == null || !vfx.IsPlaying)
                        {
                            continue;
                        }

                        SpriteRenderer sr = vfx.GetComponent<SpriteRenderer>();
                        string spName = sr != null && sr.sprite != null ? sr.sprite.name : string.Empty;
                        if (spName.StartsWith("FXAtkfauchageDown_", StringComparison.Ordinal))
                        {
                            capturedSlashSprite = spName;
                            if (string.Equals(spName, "FXAtkfauchageDown_0007", StringComparison.Ordinal) ||
                                string.Equals(spName, "FXAtkfauchageDown_0008", StringComparison.Ordinal) ||
                                string.Equals(spName, "FXAtkfauchageDown_0009", StringComparison.Ordinal))
                            {
                                break;
                            }
                        }
                    }

                    if (string.Equals(capturedSlashSprite, "FXAtkfauchageDown_0007", StringComparison.Ordinal) ||
                        string.Equals(capturedSlashSprite, "FXAtkfauchageDown_0008", StringComparison.Ordinal) ||
                        string.Equals(capturedSlashSprite, "FXAtkfauchageDown_0009", StringComparison.Ordinal))
                    {
                        break;
                    }

                    yield return null;
                }

                Assert.IsFalse(string.IsNullOrEmpty(capturedSlashSprite),
                    "Shot 08 must capture an active FXAtkfauchageDown crescent frame.");
                Assert.AreNotEqual("FXAtkfauchageDown_0005", capturedSlashSprite,
                    "Shot 08 must advance past the single 1-frame flat red flash (FXAtkfauchageDown_0005) onto void-crescent frames.");
                UnityEngine.Debug.Log($"[DeathArenaPlayModeQaTests] Shot 08 captured on {capturedSlashSprite}");

                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "08_vfx_big_scythe_sweep.png"));

                // =========================================================================
                // SHOT 9: Live ScytheCombo dash (attached FXAtkHacheMenu) + thrown Death_Scythe
                // with FXAtkCharge_Faux BackingAura!
                // =========================================================================
                boss.AbortAndCleanup();
                vfxSpawner.ReleaseAllActive();
                PlacePlayerGrounded(player, new Vector3(-5.5f, bounds.FloorY, 0f));
                boss.transform.position = new Vector3(7.5f, 3.2f, 0f);
                boss.BeginCombat();
                boss.SetStageForTests(3, clearForcedAction: true);
                Assert.IsTrue(boss.TryDispatchActionState(DeathAction.ScytheCombo));
                for (int step = 0; step < 180 && boss.ScytheComboState.CurrentSubPhase != DeathScytheComboState.SubPhase.Execute; step++)
                {
                    boss.Tick(0.03f);
                    boss.FixedTick(0.03f);
                }

                Assert.AreEqual(DeathScytheComboState.SubPhase.Execute, boss.ScytheComboState.CurrentSubPhase,
                    "Shot 09 must reach ScytheCombo Execute dash with attached FXAtkHacheMenu.");
                for (int step = 0; step < 4; step++)
                {
                    boss.Tick(0.03f);
                    boss.FixedTick(0.03f);
                }

                DeathScytheEntity scythePrefab = GetPrivateField<DeathScytheEntity>(boss, "_scythePrefab");
                Assert.IsNotNull(scythePrefab, "Boss_Death missing _scythePrefab.");
                DeathScytheEntity thrownScythe = UnityEngine.Object.Instantiate(scythePrefab, new Vector3(-0.8f, 3.1f, 0f), Quaternion.identity);
                thrownScythe.AutoTickInUnityLifecycle = false;
                thrownScythe.Initialize(new Vector2(-0.8f, 3.1f), new Vector2(-8.0f, 3.1f), DeathScytheEntity.DefaultSpeedUnitsPerSec, 20, 0);
                thrownScythe.Tick(0.03f);
                _tempSpawned.Add(thrownScythe.gameObject);

                HideActiveDamagePopups();
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(0.5f, 4.2f, -10f), 7.0f);
                SyncContactShadows(contactShadows, 8.0f);
                yield return null;
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "09_vfx_scythe_combo_and_throw.png"));
                DestroyTempSpawned();

                // =========================================================================
                // SHOT 10: Live SoulBlast detonation (translucent split 12f FXAtkExplosion +
                // 12 head-first flying SoulScatter ghosts on left-center) + 3 HomingSoul skulls
                // with electric cyan #0077FF trails streaming unobstructed across open right sky!
                // =========================================================================
                boss.AbortAndCleanup();
                vfxSpawner.ReleaseAllActive();
                PlacePlayerGrounded(player, new Vector3(-3.0f, bounds.FloorY, 0f));
                boss.transform.position = new Vector3(-2.2f, 3.6f, 0f);
                boss.BeginCombat();
                boss.SetStageForTests(3, clearForcedAction: true);
                Assert.IsTrue(boss.TryDispatchActionState(DeathAction.SoulBlast));
                for (int step = 0; step < 120 && !boss.SoulBlastState.DetonatedThisCast; step++)
                {
                    boss.Tick(0.03f);
                    boss.FixedTick(0.03f);
                }

                Assert.IsTrue(boss.SoulBlastState.DetonatedThisCast,
                    "Shot 10 must trigger SoulBlast detonation for instant translucent FXAtkExplosion + head-first SoulScatter.");

                HomingSoulProjectile homingPrefab = GetPrivateField<HomingSoulProjectile>(boss, "_homingSoulPrefab");
                Assert.IsNotNull(homingPrefab, "Boss_Death missing _homingSoulPrefab.");
                GameObject homingTargetGo = new GameObject("__Shot10HomingTarget");
                homingTargetGo.transform.position = new Vector3(10.5f, 4.4f, 0f);
                _tempSpawned.Add(homingTargetGo);

                var shotHoming = new List<HomingSoulProjectile>(3);
                float[] fanAnglesDeg = { -16f, 0f, 16f };
                Vector2 homingOrigin = new Vector2(1.0f, 4.3f);
                for (int h = 0; h < fanAnglesDeg.Length; h++)
                {
                    HomingSoulProjectile proj = UnityEngine.Object.Instantiate(homingPrefab, new Vector3(homingOrigin.x, homingOrigin.y, 0f), Quaternion.identity);
                    proj.AutoTickInUnityLifecycle = false;
                    proj.DestroyGameObjectOnFinish = false;
                    proj.Initialize(homingOrigin, fanAnglesDeg[h] * Mathf.Deg2Rad, HomingSoulProjectile.DefaultInitialSpeedUnitsPerSec, 2.0f, 16, homingTargetGo.transform, 0);
                    _tempSpawned.Add(proj.gameObject);
                    shotHoming.Add(proj);
                }

                // Advance 14 ticks (~0.35s) with live frames so cyan #0077FF comet ribbons arc cleanly across the open right sky
                for (int step = 0; step < 14; step++)
                {
                    for (int h = 0; h < shotHoming.Count; h++)
                    {
                        shotHoming[h].Tick(0.025f);
                    }

                    if ((step & 1) == 1)
                    {
                        yield return null;
                    }
                }

                HideActiveDamagePopups();
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(1.2f, 4.2f, -10f), 7.2f);
                SyncContactShadows(contactShadows, 9.0f);
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "10_vfx_soul_blast_and_shot.png"));
                DestroyTempSpawned();
                vfxSpawner.ReleaseAllActive();

                // =========================================================================
                // SHOT 11: Stage 0 Death_Sickle swarm (materialized, zero procedural Z-spin) +
                // live StageScream expanding razor-sharp concentric additive rings!
                // =========================================================================
                boss.AbortAndCleanup();
                vfxSpawner.ReleaseAllActive();
                boss.Health.Initialize(boss.Health.Max, 0f);
                PlacePlayerGrounded(player, new Vector3(-4.8f, bounds.FloorY, 0f));
                boss.transform.position = new Vector3(2.5f, 4.0f, 0f);
                boss.BeginCombat();
                boss.SetStageForTests(0, clearForcedAction: true);

                // Trigger authentic Stage 0 -> Stage 1 escalation scream FIRST (StageScreamState spawns staggered concentric rings!)
                int stage1Damage = Mathf.CeilToInt(boss.Health.Max * 0.25f);
                Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(stage1Damage, 1, 0f, 0f, false, player.gameObject, bypassDamageFilter: true)));
                Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState,
                    "Shot 11 must enter live DeathStageScreamState to capture concentric additive rings.");
                boss.Context.Animator?.ClearHitFlash();
                HideActiveDamagePopups();

                for (int step = 0; step < 5; step++)
                {
                    boss.Tick(0.05f);
                    boss.FixedTick(0.05f);
                }

                // Spawn 3 materialized Death_Sickle prefabs cleanly around the arena
                DeathSickleEntity sicklePrefab = GetPrivateField<DeathSickleEntity>(boss, "_sicklePrefab");
                Assert.IsNotNull(sicklePrefab, "Boss_Death missing _sicklePrefab.");
                Vector2[] sicklePositions =
                {
                    new Vector2(-2.0f, 4.9f),
                    new Vector2(-0.2f, 2.4f),
                    new Vector2(6.0f, 4.6f)
                };
                for (int s = 0; s < sicklePositions.Length; s++)
                {
                    DeathSickleEntity sickle = UnityEngine.Object.Instantiate(sicklePrefab, new Vector3(sicklePositions[s].x, sicklePositions[s].y, 0f), Quaternion.identity);
                    sickle.AutoTickInUnityLifecycle = false;
                    sickle.DestroyGameObjectOnDeath = false;
                    sickle.Initialize(sicklePositions[s], player.transform, DeathSickleEntity.DefaultSpeedUnitsPerSec, 18, 0);
                    for (int f = 0; f < 5; f++)
                    {
                        sickle.Tick(0.25f); // materialize past 1.0s fade-in
                    }

                    _tempSpawned.Add(sickle.gameObject);
                }

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(0.5f, 4.4f, -10f), 7.0f);
                SyncContactShadows(contactShadows, 10.0f);
                yield return null;
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "11_vfx_sickles_and_scream.png"));
                DestroyTempSpawned();
                vfxSpawner.ReleaseAllActive();
                boss.AbortAndCleanup();

                // Verify all 11 PNGs (01..07 baseline + 08..11 live combat VFX) exist and are non-trivial
                string[] expectedFiles =
                {
                    "01_da_entrance.png",
                    "02_da_middle_combat_hud.png",
                    "03_soul_ultimate_chains.png",
                    "04_da_exit_defeat.png",
                    "05_cutscene_boss_intro.png",
                    "06_cutscene_defeat_lightning.png",
                    "07_boss_corpse_ground.png",
                    "08_vfx_big_scythe_sweep.png",
                    "09_vfx_scythe_combo_and_throw.png",
                    "10_vfx_soul_blast_and_shot.png",
                    "11_vfx_sickles_and_scream.png"
                };
                for (int i = 0; i < expectedFiles.Length; i++)
                {
                    string fullPath = Path.Combine(outDir, expectedFiles[i]);
                    Assert.IsTrue(File.Exists(fullPath), $"Missing PlayMode screenshot: {fullPath}");
                    Assert.Greater(new FileInfo(fullPath).Length, 10000L, $"Screenshot too small/corrupt: {fullPath}");
                }
            }
            finally
            {
                for (int i = 0; i < savedCanvases.Count; i++)
                {
                    var s = savedCanvases[i];
                    if (s.canvas != null)
                    {
                        s.canvas.renderMode = s.mode;
                        s.canvas.worldCamera = s.worldCam;
                        s.canvas.planeDistance = s.planeDist;
                        s.canvas.sortingLayerName = s.layerName;
                        s.canvas.sortingOrder = s.order;
                    }
                }

                if (camFollow != null)
                {
                    camFollow.enabled = true;
                }
            }
        }

        [UnityTest]
        public IEnumerator FullCutsceneChain_MainLevelExitToDeathArenaIntro_CompletesZeroSoftlock()
        {
            RunSession.ClearContinuation();

            // 1. Load live Main_Level.unity and trigger real ExitToDeathTrigger -> ExitToAdeleSequence -> LoadSceneAsync(DeathArena)
            AsyncOperation mainLoad = SceneManager.LoadSceneAsync("Main_Level", LoadSceneMode.Single);
            Assert.IsNotNull(mainLoad, "Main_Level scene must be registered in BuildSettings.");
            while (!mainLoad.isDone)
            {
                yield return null;
            }

            yield return null;
            yield return new WaitForFixedUpdate();

            ExitToDeathTrigger exitToDeath = UnityEngine.Object.FindAnyObjectByType<ExitToDeathTrigger>();
            RunSession mainSession = UnityEngine.Object.FindAnyObjectByType<RunSession>();
            Assert.IsNotNull(exitToDeath, "Main_Level missing ExitToDeathTrigger.");
            Assert.IsNotNull(mainSession, "Main_Level missing RunSession.");

            Assert.IsTrue(exitToDeath.HandleExitTransition(mainSession), "ExitToDeathTrigger must intercept Main_Level exit.");

            // Wait for ExitToAdeleSequence to complete chain-pull + dive + LoadSceneAsync("DeathArena")
            float loadDeadline = Time.realtimeSinceStartup + 45f;
            while (SceneManager.GetActiveScene().name != "DeathArena" && Time.realtimeSinceStartup < loadDeadline)
            {
                yield return null;
            }

            // Let DeathArena Start() and Awake() settle one extra frame
            yield return null;

            Assert.AreEqual("DeathArena", SceneManager.GetActiveScene().name,
                $"ExitToAdeleSequence must transition live from Main_Level into DeathArena " +
                $"(active={SceneManager.GetActiveScene().name}[idx={SceneManager.GetActiveScene().buildIndex}], " +
                $"thirdStageIdx={SceneUtility.GetBuildIndexByScenePath(RunSession.ThirdStagePath)}, " +
                $"lastLoadStarted={(exitToDeath != null ? exitToDeath.LastSceneLoadStarted.ToString() : "destroyed")}).");

            // 2. Wait for live EnterDeathArenaSequence arrival drop-in to land cleanly on FloorY
            yield return null;
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            BossCinematicLetterboxOverlay letterbox = UnityEngine.Object.FindAnyObjectByType<BossCinematicLetterboxOverlay>(FindObjectsInactive.Include);
            BossHealthBarHud bossHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);

            Assert.IsNotNull(encounter);
            Assert.IsNotNull(player);
            Assert.IsNotNull(boss);
            Assert.IsNotNull(bounds);
            Assert.IsNotNull(letterbox);
            Assert.IsNotNull(bossHud);
            Assert.IsTrue(encounter.ArrivalPlayed, "Arriving from Main_Level must trigger EnterDeathArenaSequence drop-in.");

            float arrivalDeadline = Time.realtimeSinceStartup + 15f;
            while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < arrivalDeadline)
            {
                yield return null;
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "EnterDeathArenaSequence must finish cleanly.");
            Assert.IsFalse(player.IsInForcedLock, "Player must be released after arrival drop-in.");
            Assert.IsTrue(boss.Context.IsBossVisualHidden, "Boss Death must stay hidden until RoomDeathTrigger fires.");

            // 3. Walk Player into RoomDeathTrigger -> live EnterRoomDeathBossSequence runs end-to-end!
            PlacePlayerGrounded(player, new Vector3(bounds.RoomDeathTrigger.bounds.center.x, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;

            Assert.IsTrue(encounter.EncounterStarted, "Entering RoomDeathTrigger must trigger EnterRoomDeathBossSequence.");
            Assert.IsTrue(encounter.IsSequenceRunning, "Boss intro sequence must be actively playing.");

            float introDeadline = Time.realtimeSinceStartup + 20f;
            bool sawLetterboxEngaged = false;
            while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < introDeadline)
            {
                if (letterbox.TargetBarAmount > 0.5f)
                {
                    sawLetterboxEngaged = true;
                }

                yield return null;
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "EnterRoomDeathBossSequence must complete cleanly without softlock.");
            Assert.IsTrue(sawLetterboxEngaged, "Widescreen letterbox must engage during live Boss intro.");
            Assert.AreEqual(0f, letterbox.TargetBarAmount, 1e-4f, "Widescreen letterbox must retract after intro.");
            Assert.IsFalse(letterbox.IsSkipPromptVisible, "Skip prompt must hide after intro.");
            Assert.IsFalse(boss.Context.IsBossVisualHidden, "Boss Death must be visible and fighting after intro.");
            Assert.IsTrue(bossHud.IsVisible, "BossHealthBarHud must be visible after intro.");
            Assert.IsTrue(DarkFantasyHud.IsVisible, "PlayerHUD must be restored after intro.");
            Assert.IsFalse(MinimapHud.IsSequenceBlocked, "MinimapHud must be unblocked after intro.");
            Assert.IsFalse(player.IsInScriptedSequence, "Player control must be fully restored.");
            Assert.IsFalse(player.IsInForcedLock, "Player physics must be Dynamic and unlocked.");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f, "TimeScale must be 1.0 after intro.");
        }

        [UnityTest]
        public IEnumerator DeathArena_LiveBossCombat_AutoStepTicksEscalatesAndCompletesDefeatCleanly()
        {
            RunSession.ClearContinuation();
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate();

            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            PlayerInputReader playerInput = player != null ? player.GetComponent<PlayerInputReader>() : null;
            DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            BossHealthBarHud bossHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);

            Assert.IsNotNull(player);
            Assert.IsNotNull(playerInput);
            Assert.IsNotNull(boss);
            Assert.IsNotNull(bounds);
            Assert.IsNotNull(encounter);
            Assert.IsNotNull(bossHud);
            Assert.IsTrue(boss.AutoStepInUnityLifecycle, "Live PlayMode combat test MUST run with AutoStepInUnityLifecycle == true.");
            Assert.IsNotNull(encounter.ArenaAmbienceSource, "BossEncounterController must wire ArenaAmbienceSource in DeathArena.");

            PlacePlayerGrounded(player, new Vector3(-4.0f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();

            // Activate live encounter combat (Stage 0 roam -> Update/FixedUpdate step boss motor live)
            encounter.StartEncounter();
            Assert.IsTrue(boss.IsCombatActive);
            Assert.IsInstanceOf<DeathPhase0RoamState>(boss.ActiveState);
            Assert.IsTrue(bossHud.IsVisible);

            Vector3 startPos = boss.transform.position;
            float moveDeadline = Time.realtimeSinceStartup + 1.5f;
            while (Vector3.Distance(boss.transform.position, startPos) < 0.05f && Time.realtimeSinceStartup < moveDeadline)
            {
                yield return null;
            }

            Assert.Greater(Vector3.Distance(boss.transform.position, startPos), 0.05f,
                "Live Boss Death Update/FixedUpdate loop must actively move the boss during Stage 0 roam.");

            // Player damages Boss past 80% HP threshold -> live Stage 1 escalation scream + melee hit-impact SFX
            int damageToStage1 = Mathf.CeilToInt(boss.Health.Max * 0.22f);
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(damageToStage1, 1, 0f, 0f, false, player.gameObject)));
            Assert.AreEqual(1, boss.CurrentStage, "Damaging Boss past 80% HP must escalate live to Stage 1.");
            Assert.IsInstanceOf<DeathStageScreamState>(boss.ActiveState);
            Assert.GreaterOrEqual(boss.HitImpactSfxPlayCount, 1, "Damaging Boss live must emit melee hit-impact SFX.");

            // Wait live past the 1.1s scream lock so Boss exits into combat AI on its own Update() tick
            float screamDeadline = Time.realtimeSinceStartup + 3.0f;
            while (boss.ActiveState is DeathStageScreamState && Time.realtimeSinceStartup < screamDeadline)
            {
                yield return null;
            }

            Assert.IsNotInstanceOf<DeathStageScreamState>(boss.ActiveState,
                "Live Boss Death must complete StageScream and enter active combat AI.");
            Assert.IsTrue(boss.IsCombatActive);

            // Step a few live frames of active combat before delivering lethal blow -> clean defeat handoff!
            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            try
            {
                Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                Assert.IsTrue(boss.IsPhaseCompleted);
                Assert.AreEqual(1, boss.Health.Current);
                if (encounter.PhaseHandoffMode == EncounterPhaseHandoffMode.FakeVictoryExitAmbush && encounter.Phases.Count >= 2)
                {
                    Assert.AreEqual(BossEncounterState.DefeatCinematic, encounter.State);
                    Assert.IsTrue(encounter.IsSequenceRunning, "2-phase Phase 1 defeat must run FakeVictoryLure defeat sequence.");
                }
                else
                {
                    Assert.IsTrue(encounter.DefeatStarted);
                }
                Assert.IsFalse(encounter.IsBossMusicPlaying, "Boss music must begin fading out immediately on defeat.");

                // Hold Skip cleanly through the live defeat sequence so the test completes deterministically and verifies unlock
                playerInput.SetSkipHeldForTests(true);
                float defeatDeadline = Time.realtimeSinceStartup + 8.0f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < defeatDeadline)
                {
                    yield return null;
                }
            }
            finally
            {
                playerInput.SetSkipHeldForTests(false);
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "Defeat sequence must finish cleanly with zero softlock.");
            if (encounter.PhaseHandoffMode == EncounterPhaseHandoffMode.FakeVictoryExitAmbush && encounter.Phases.Count >= 2)
            {
                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State,
                    "2-phase DeathArena must enter FakeVictoryLure after Phase 1 defeat.");
                Assert.IsFalse(encounter.IsEncounterCompleted, "Encounter must not complete after Phase 1 fake victory.");
                Assert.IsFalse(encounter.IsExitUnlocked, "DAExit must stay hard-locked during FakeVictoryLure.");
                Assert.IsTrue(encounter.IsFakeVictoryDoorUnlocked, "BossDoor must open during FakeVictoryLure.");
                Assert.IsTrue(encounter.IsVitalityRemnantAvailable, "VitalityRemnant must be granted on Phase 1 defeat.");
            }
            else
            {
                Assert.IsTrue(encounter.IsEncounterCompleted);
                Assert.IsTrue(encounter.IsExitUnlocked, "DAExit must unlock after defeat.");
            }
            Assert.IsTrue(boss.Context.IsBossCorpseOnGround, "Boss corpse must rest visibly on FloorY after defeat (Phase 2 hook).");
            Assert.IsFalse(boss.Context.IsBossVisualHidden, "Boss corpse visual must remain visible on the floor after defeat.");
            Assert.IsFalse(boss.IsCombatActive, "Boss must stay inactive after defeat.");
            Assert.IsFalse(player.IsInScriptedSequence, "Player control must be restored after defeat.");
            Assert.IsFalse(player.IsInForcedLock, "Player physics must be Dynamic after defeat.");
            Assert.IsTrue(DarkFantasyHud.IsVisible, "PlayerHUD must be restored after defeat.");
            Assert.IsFalse(MinimapHud.IsSequenceBlocked, "MinimapHud must be unblocked after defeat.");
            Assert.AreEqual(1f, Time.timeScale, 1e-4f, "TimeScale must be 1.0 after defeat.");

            // Negative check: stepping additional live frames after defeat must never resurrect Boss combat AI
            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            BossArenaContactShadow[] postDefeatShadows = UnityEngine.Object.FindObjectsByType<BossArenaContactShadow>(FindObjectsInactive.Include);
            for (int i = 0; i < postDefeatShadows.Length; i++)
            {
                BossArenaContactShadow shadow = postDefeatShadows[i];
                if (shadow != null && shadow.Target == boss.transform && shadow.StageRimRenderer != null)
                {
                    Assert.IsFalse(shadow.StageRimRenderer.enabled,
                        "BossArenaContactShadow stage rim must stay disabled after live Beat 7 corpse settle.");
                }
            }

            Assert.IsFalse(boss.IsCombatActive);
            Assert.IsNotInstanceOf<DeathActionSelectState>(boss.ActiveState);
        }

        private static void SyncContactShadows(BossArenaContactShadow[] shadows, float unscaledTime)
        {
            if (shadows == null)
            {
                return;
            }

            for (int i = 0; i < shadows.Length; i++)
            {
                if (shadows[i] != null)
                {
                    shadows[i].SyncNow(unscaledTime);
                }
            }
        }

        private static void HideActiveDamagePopups()
        {
            BossDamagePopup[] activePopups = UnityEngine.Object.FindObjectsByType<BossDamagePopup>(FindObjectsInactive.Exclude);
            for (int i = 0; i < activePopups.Length; i++)
            {
                if (activePopups[i] != null)
                {
                    activePopups[i].gameObject.SetActive(false);
                }
            }
        }

        private static void PlacePlayerGrounded(PlayerController player, Vector3 worldPos)
        {
            player.transform.position = worldPos;
            Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = worldPos;
                rb.linearVelocity = Vector2.zero;
            }
        }

        private static void FrameCameraAndParallax(Camera cam, ParallaxLayer2D[] layers, Vector3 pos, float orthoSize)
        {
            cam.transform.position = pos;
            cam.orthographicSize = orthoSize;
            if (layers != null)
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layers[i] != null && layers[i].isActiveAndEnabled)
                    {
                        layers[i].UpdateParallax(pos);
                    }
                }
            }

            Canvas.ForceUpdateCanvases();
        }

        private void DestroyTempSpawned()
        {
            for (int i = _tempSpawned.Count - 1; i >= 0; i--)
            {
                if (_tempSpawned[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempSpawned[i]);
                }
            }

            _tempSpawned.Clear();
        }

        private static void RenderPlayModeFrameToPng(Camera cam, string outputPath)
        {
            RenderPlayModeFrameToPng(cam, outputPath, CaptureWidth, CaptureHeight);
        }

        private static void RenderPlayModeFrameToPng(Camera cam, string outputPath, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 1;
            rt.Create();

            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);

            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                tex.Apply(false, false);
                byte[] pngBytes = tex.EncodeToPNG();
                UnityEngine.Object.Destroy(tex);
                tex = null;
                File.WriteAllBytes(outputPath, pngBytes);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                if (tex != null)
                {
                    UnityEngine.Object.Destroy(tex);
                }
            }
        }

        private static void CaptureLiveGameViewBothResolutions(
            Camera cam,
            string outDir,
            string stem,
            List<string> paths480,
            List<string> paths720)
        {
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            var savedCanvases = new List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)>();

            try
            {
                for (int i = 0; i < allCanvases.Length; i++)
                {
                    Canvas c = allCanvases[i];
                    if (c != null && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        savedCanvases.Add((c, c.renderMode, c.worldCamera, c.planeDistance, c.sortingLayerName, c.sortingOrder));
                        c.renderMode = RenderMode.ScreenSpaceCamera;
                        c.worldCamera = cam;
                        c.planeDistance = 5f;
                        c.sortingLayerName = "Foreground";
                        c.sortingOrder = 100 + c.sortingOrder;
                    }
                }

                Canvas.ForceUpdateCanvases();
                string p480 = Path.Combine(outDir, $"{stem}_480.png");
                string p720 = Path.Combine(outDir, $"{stem}_720.png");
                RenderPlayModeFrameToPng(cam, p480, Pilot480Width, Pilot480Height);
                RenderPlayModeFrameToPng(cam, p720, CaptureWidth, CaptureHeight);
                paths480?.Add(p480);
                paths720?.Add(p720);
            }
            finally
            {
                for (int i = 0; i < savedCanvases.Count; i++)
                {
                    var s = savedCanvases[i];
                    if (s.canvas != null)
                    {
                        s.canvas.renderMode = s.mode;
                        s.canvas.worldCamera = s.worldCam;
                        s.canvas.planeDistance = s.planeDist;
                        s.canvas.sortingLayerName = s.layerName;
                        s.canvas.sortingOrder = s.order;
                    }
                }
            }
        }

        private static void CaptureFramedBothResolutions(
            Camera cam,
            CameraFollow2D camFollow,
            ParallaxLayer2D[] layers,
            BossArenaContactShadow[] contactShadows,
            float unscaledTime,
            Vector3 camPos,
            float orthoSize,
            string outDir,
            string stem,
            List<string> paths480,
            List<string> paths720)
        {
            bool prevCamFollowEnabled = camFollow != null && camFollow.enabled;
            Vector3 prevCamPos = cam.transform.position;
            float prevOrtho = cam.orthographicSize;

            try
            {
                if (camFollow != null)
                {
                    camFollow.enabled = false;
                }

                FrameCameraAndParallax(cam, layers, camPos, orthoSize);
                SyncContactShadows(contactShadows, unscaledTime);
                CaptureLiveGameViewBothResolutions(cam, outDir, stem, paths480, paths720);
            }
            finally
            {
                cam.transform.position = prevCamPos;
                cam.orthographicSize = prevOrtho;
                if (camFollow != null)
                {
                    camFollow.enabled = prevCamFollowEnabled;
                }
            }
        }

        private static void BuildHorizontalStripPng(IReadOnlyList<string> inputPaths, string stripPath, int tileWidth, int tileHeight)
        {
            if (inputPaths == null || inputPaths.Count == 0)
            {
                return;
            }

            int count = inputPaths.Count;
            Texture2D strip = new Texture2D(tileWidth * count, tileHeight, TextureFormat.RGBA32, mipChain: false, linear: false);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    byte[] raw = File.ReadAllBytes(inputPaths[i]);
                    Texture2D tile = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: false);
                    try
                    {
                        Assert.IsTrue(tile.LoadImage(raw), $"Failed to decode tile PNG for strip: {inputPaths[i]}");
                        Assert.AreEqual(tileWidth, tile.width, $"Unexpected tile width in {inputPaths[i]}");
                        Assert.AreEqual(tileHeight, tile.height, $"Unexpected tile height in {inputPaths[i]}");
                        strip.SetPixels32(i * tileWidth, 0, tileWidth, tileHeight, tile.GetPixels32());
                    }
                    finally
                    {
                        UnityEngine.Object.Destroy(tile);
                    }
                }

                strip.Apply(false, false);
                byte[] stripBytes = strip.EncodeToPNG();
                UnityEngine.Object.Destroy(strip);
                strip = null;
                File.WriteAllBytes(stripPath, stripBytes);
            }
            finally
            {
                if (strip != null)
                {
                    UnityEngine.Object.Destroy(strip);
                }
            }
        }

        [UnityTest]
        public IEnumerator DeathArena_Phase2FullEncounter_AmbushAwakeningCombatUltTrueDefeatAndFiveQaScreenshots()
        {
            RunSession.ClearContinuation();
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate();

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D camFollow = cam != null ? cam.GetComponent<CameraFollow2D>() : null;
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            PlayerInputReader playerInput = player != null ? player.GetComponent<PlayerInputReader>() : null;
            DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathPhase2Controller phase2 = UnityEngine.Object.FindAnyObjectByType<DeathPhase2Controller>(FindObjectsInactive.Include);
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            BossHealthBarHud bossHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);
            BossCinematicLetterboxOverlay letterbox = UnityEngine.Object.FindAnyObjectByType<BossCinematicLetterboxOverlay>(FindObjectsInactive.Include);
            CanvasGroup bossTitleCard = GameObject.Find("BossCinematicOverlays")?.transform.Find("BossTitleCard")?.GetComponent<CanvasGroup>();
            PlayerFlaskHud flaskHud = UnityEngine.Object.FindAnyObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            ParallaxLayer2D[] parallaxLayers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);
            BossArenaContactShadow[] contactShadows = UnityEngine.Object.FindObjectsByType<BossArenaContactShadow>(FindObjectsInactive.Include);

            Assert.IsNotNull(cam);
            Assert.IsNotNull(player);
            Assert.IsNotNull(playerInput);
            Assert.IsNotNull(boss);
            Assert.IsNotNull(phase2, "DeathArena must include DeathPhase2Controller.");
            Assert.IsNotNull(bounds);
            Assert.IsNotNull(encounter);
            Assert.IsNotNull(bossHud);
            Assert.IsNotNull(letterbox);
            Assert.IsNotNull(bossTitleCard);
            Assert.IsNotNull(flaskHud, "PlayerFlaskHud must be present on PlayerHUD in DeathArena.");
            Assert.IsFalse(phase2.gameObject.activeSelf, "Boss_Death_Phase2 must start inactive before Sequence E.");
            Assert.AreEqual(EncounterPhaseHandoffMode.FakeVictoryExitAmbush, encounter.PhaseHandoffMode);
            Assert.AreEqual(2, encounter.Phases.Count);

            RectTransform bossHudSafeArea = bossHud.transform.Find("SafeAreaContainer") as RectTransform;
            Assert.IsNotNull(bossHudSafeArea, "BossHealthBarHud must contain SafeAreaContainer for E5 letterbox lift.");
            float baselineSafeAreaAnchorMinY = bossHudSafeArea.anchorMin.y;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, Phase2QaEvidenceRelativeDir);
            Directory.CreateDirectory(outDir);

            // 1. Defeat Phase 1 cleanly -> FakeVictoryLure
            PlacePlayerGrounded(player, new Vector3(-4.0f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            encounter.StartEncounter();
            yield return null;

            try
            {
                Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                playerInput.SetSkipHeldForTests(true);
                float p1Deadline = Time.realtimeSinceStartup + 8f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < p1Deadline)
                {
                    yield return null;
                }
            }
            finally
            {
                playerInput.SetSkipHeldForTests(false);
            }

            Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);
            Assert.IsFalse(encounter.IsExitUnlocked, "DAExit collider must stay locked during FakeVictoryLure.");
            Assert.IsFalse(encounter.IsEncounterCompleted);
            Assert.IsTrue(encounter.IsVitalityRemnantAvailable);
            Assert.IsTrue(encounter.IsVitalityRemnantOrbVisible,
                "Diegetic VitalityRemnantOrb must be visible on arena floor during FakeVictoryLure.");
            Vector2 remnantOrbPos = encounter.VitalityRemnantOrbPosition;
            Assert.Greater(remnantOrbPos.y, bounds.FloorY,
                "VitalityRemnantOrb must hover visibly above FloorY.");
            Assert.Less(remnantOrbPos.x, BossEncounterController.DefaultAmbushFallbackMinX,
                "VitalityRemnantOrb must be reachable on the arena floor before the ambush trigger.");

            // Shot 13: Diegetic VitalityRemnantOrb glowing beside prone Phase 1 corpse before collection
            yield return null;
            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 0.5f,
                new Vector3(Mathf.Clamp(remnantOrbPos.x, 0f, 8.5f), 4.4f, -10f), 7.0f,
                Path.Combine(outDir, "13_p2_vitality_remnant_orb.png"));

            // Spend 1 flask + 40 HP so floor Vitality Remnant Orb collection is verifiable before ambush
            // Clear 0.5s post-cutscene grace from Phase 1 defeat before applying simulated HP/flask spend
            player.AdvancePostCutsceneGrace(0.6f);
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(20, 1, 0f, 0f, false, null)));
            Assert.IsTrue(player.Flasks.TryStartDrink(false));
            Assert.IsTrue(player.Flasks.TickDrink(PlayerFlaskInventory.DrinkDurationSeconds));
            Assert.AreEqual(1, player.Flasks.CurrentFlasks);
            float playerHitGraceDeadline = Time.realtimeSinceStartup + 2f;
            while (player.Health.IsInvulnerable && Time.realtimeSinceStartup < playerHitGraceDeadline)
            {
                yield return null;
            }
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(40, 1, 0f, 0f, false, null)));
            int hpBeforeRemnant = player.Health.Current;
            Assert.Less(hpBeforeRemnant, player.Health.Max, "Pre-remnant simulated damage must leave HP below Max.");

            // Walk Hero onto the visible VitalityRemnantOrb on the floor -> collects cleanly without firing ambush early
            PlacePlayerGrounded(player, new Vector3(remnantOrbPos.x, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            float remnantCollectDeadline = Time.realtimeSinceStartup + 1.5f;
            while (encounter.IsVitalityRemnantAvailable && Time.realtimeSinceStartup < remnantCollectDeadline)
            {
                yield return null;
            }
            Assert.IsFalse(encounter.IsVitalityRemnantAvailable, "Walking onto VitalityRemnantOrb on floor must collect it.");
            Assert.IsTrue(encounter.VitalityRemnantCollected, "VitalityRemnantCollected must become true after floor pickup.");
            Assert.IsFalse(encounter.IsVitalityRemnantOrbVisible, "VitalityRemnantOrb must hide immediately once collected.");
            Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State,
                "Collecting VitalityRemnantOrb on floor must not trigger Phase 2 ambush prematurely.");
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks, "Vitality Remnant must refill flask charges.");
            Assert.Greater(player.Health.Current, hpBeforeRemnant, "Vitality Remnant must restore +30% MaxHP.");

            // 2. Walk Hero into ambush X-sweep beyond clamp (>11.60u) -> Shot 08 (False-Victory Ambush & clamp)
            PlacePlayerGrounded(player, new Vector3(12.2f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            yield return new WaitForSecondsRealtime(0.45f);

            Assert.IsTrue(encounter.IsSequenceRunning, "Entering ambush zone must launch Sequence E.");
            Assert.AreEqual(BossEncounterState.Phase2Awakening, encounter.State);
            Assert.LessOrEqual(player.transform.position.x, BossEncounterController.AmbushHeroClampMaxX + 0.05f,
                "Ambush trigger must clamp Hero inside RightArenaWall without pinching.");

            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 1.0f,
                new Vector3(5.5f, 4.4f, -10f), 7.0f, Path.Combine(outDir, "08_p2_false_victory_ambush.png"));

            // 3. Step Sequence E to E5 climax (Phase 2 active + Storm-Crowned Title Card + refill >= 85%) -> Shot 09
            float titleDeadline = Time.realtimeSinceStartup + 12f;
            while ((!phase2.gameObject.activeInHierarchy ||
                    bossTitleCard.alpha < 0.95f ||
                    bossHud.CurrentFillFraction < 0.85f) &&
                   Time.realtimeSinceStartup < titleDeadline)
            {
                yield return null;
            }

            Assert.IsTrue(phase2.gameObject.activeInHierarchy, "Sequence E must activate Boss_Death_Phase2.");
            Assert.GreaterOrEqual(bossTitleCard.alpha, 0.95f, "BossTitleCard must display DEATH, STORM-CROWNED / Tử Thần — Lôi Thực at full opacity.");
            Assert.GreaterOrEqual(bossHud.CurrentFillFraction, 0.85f, "Shot 09 must demonstrate the crimson-gold Boss HP refill bar (not empty 0/1750).");
            Assert.IsTrue(bossHud.IsStormChargeVisible, "E5 must display the 5-pip Storm Charge HUD.");
            Assert.AreEqual(5, bossHud.MaxStormCharge, "Phase 2 Storm Charge HUD must expose 5 pips.");
            Assert.IsTrue(bossHud.IsPhase2OverdriveNotchVisible, "E5 must enable the Stage 2B 45% Overdrive notch.");
            Assert.GreaterOrEqual(bossHudSafeArea.anchorMin.y,
                baselineSafeAreaAnchorMinY + Phase2AwakeningSequence.HudLetterboxLiftAnchorY * 0.90f,
                "E5 must lift BossHealthBarHud SafeAreaContainer by >= 0.072 anchorY so StormChargeArc clears the bottom letterbox.");

            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 2.0f,
                new Vector3(2.4f, 4.6f, -10f), 6.8f, Path.Combine(outDir, "09_p2_awakening_title_card.png"));
            yield return FlushGpuAndManagedMemory();

            // Finish Sequence E cleanly via Hold-to-Skip -> Phase 2 Fighting
            try
            {
                playerInput.SetSkipHeldForTests(true);
                float seqEDeadline = Time.realtimeSinceStartup + 8f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < seqEDeadline)
                {
                    yield return null;
                }
            }
            finally
            {
                playerInput.SetSkipHeldForTests(false);
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "Sequence E must finish cleanly.");
            Assert.AreEqual(BossEncounterState.Fighting, encounter.State);
            Assert.IsTrue(phase2.IsCombatActive);
            Assert.AreEqual(DeathPhase2Stage.Stage2A, phase2.Context.CurrentStage);
            Assert.IsFalse(player.IsInForcedLock, "Player control must be restored after Sequence E.");
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsTrue(bossHud.IsVisible);
            Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-4f,
                "Hold-to-Skip exiting Sequence E must release VO ducking cleanly to 0.");
            Assert.AreEqual(baselineSafeAreaAnchorMinY, bossHudSafeArea.anchorMin.y, 1e-3f,
                "BossHealthBarHud SafeAreaContainer lift must restore cleanly after Sequence E.");
            Assert.IsNotNull(phase2.Context.Pools.PoolRoot,
                "BossPhase2SubEntityPools root must be created on Phase 2 combat activation.");
            Assert.IsNull(phase2.Context.Pools.PoolRoot.parent,
                "BossPhase2SubEntityPools must reside at scene root (parent == null) so boss motion never drags pooled sub-entities.");
            GameObject poolsRootGo = GameObject.Find("BossPhase2SubEntityPools");
            Assert.IsNotNull(poolsRootGo, "BossPhase2SubEntityPools root GameObject must exist in scene.");
            Assert.IsNull(poolsRootGo.transform.parent, "BossPhase2SubEntityPools.transform.parent must be null.");

            // 4. Stage 2A combat + live 5-pip Storm Charge HUD sync + Storm Shard spawn & 1-HP shatter -> Shot 10
            phase2.Context.SetStormCharge(3);
            Assert.IsTrue(bossHud.IsStormChargeVisible, "Storm Charge 5-pip HUD must remain visible during Phase 2 combat.");
            Assert.AreEqual(3, bossHud.CurrentStormCharge,
                "BossHealthBarHud 5-pip Storm Charge must update live via OnStormChargeChanged.");

            float combatSafeLeftX = Mathf.Max(bounds.ArenaLeftX + 1.8f, bounds.ArenaCenterX - 9.2f);
            PlacePlayerGrounded(player, new Vector3(combatSafeLeftX, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            phase2.TryDispatchActionState(DeathPhase2Action.CrossRend);
            StormShardEntity spawnedShard = phase2.Context.SpawnStormShardAfterSkill();
            phase2.Context.SpawnStormShardAfterSkill();
            Assert.IsNotNull(spawnedShard, "Stage 2A combat must spawn a destructible Storm Shard.");
            yield return new WaitForSeconds(0.74f);

            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 3.0f,
                new Vector3(0f, 4.4f, -10f), 7.0f, Path.Combine(outDir, "10_p2_stage2a_combat_shards.png"));

            // Break 1-HP shard cleanly and confirm Storm Charge HUD pip drains in sync
            int chargeBeforeShardShatter = bossHud.CurrentStormCharge;
            Health shardHealth = spawnedShard.GetComponent<Health>();
            Assert.IsNotNull(shardHealth);
            Assert.IsTrue(shardHealth.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, player.gameObject)));
            yield return null;
            Assert.IsFalse(spawnedShard.gameObject.activeInHierarchy, "Destroying 1-HP Storm Shard must return it cleanly to pool.");
            Assert.AreEqual(phase2.Context.StormCharge, bossHud.CurrentStormCharge,
                "BossHealthBarHud Storm Charge must match DeathPhase2Context after shard shatter.");
            Assert.Less(bossHud.CurrentStormCharge, chargeBeforeShardShatter,
                "Shattering a Storm Shard must drain 1 Storm Charge pip on BossHealthBarHud.");

            // 5. Escalate Stage 2B Overdrive (<= 45% HP) + P2_ULT Eclipse Judgement wide zoom -> Shot 11
            int damageTo2B = Mathf.CeilToInt(phase2.Health.Max * 0.60f);
            Assert.IsTrue(phase2.Health.TakeDamage(new DamageInfo(damageTo2B, 1, 0f, 0f, false, player.gameObject)));
            float enter2BDeadline = Time.realtimeSinceStartup + 6f;
            while (phase2.Context.CurrentStage != DeathPhase2Stage.Stage2B && Time.realtimeSinceStartup < enter2BDeadline)
            {
                yield return null;
            }
            Assert.AreEqual(DeathPhase2Stage.Stage2B, phase2.Context.CurrentStage,
                "Dropping Phase 2 HP <= 45% must escalate cleanly to Stage 2B Overdrive.");

            float screamDeadline = Time.realtimeSinceStartup + 4f;
            while (phase2.ActiveState is P2OverdriveScreamState && Time.realtimeSinceStartup < screamDeadline)
            {
                yield return null;
            }

            Assert.IsTrue(player.Health.IsAlive, "Player must survive Stage 2B transition before P2_ULT test.");

            // Measure 120 Stage 2B AI/FSM/Pools ticks + steady-state GC allocation (PF-PERF-PSO telemetry)
            phase2.Tick(1f / 60f);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long memBefore = GC.GetTotalMemory(false);
            double[] samplesMs = new double[120];
            for (int sIdx = 0; sIdx < samplesMs.Length; sIdx++)
            {
                long t0 = Stopwatch.GetTimestamp();
                phase2.Tick(1f / 60f);
                phase2.FixedTick(1f / 60f);
                long t1 = Stopwatch.GetTimestamp();
                samplesMs[sIdx] = (t1 - t0) * 1000.0 / Stopwatch.Frequency;
            }
            long memAfter = GC.GetTotalMemory(false);
            Array.Sort(samplesMs);
            double sumMs = 0.0;
            for (int sIdx = 0; sIdx < samplesMs.Length; sIdx++) sumMs += samplesMs[sIdx];
            double meanMs = sumMs / samplesMs.Length;
            double p95Ms = samplesMs[Mathf.Min(samplesMs.Length - 1, Mathf.FloorToInt(samplesMs.Length * 0.95f))];
            double maxMs = samplesMs[samplesMs.Length - 1];
            double gcBytesPerFrame = Math.Max(0L, memAfter - memBefore) / (double)samplesMs.Length;

            string perfDir = Path.Combine(projectRoot, ".stackpowers/evidence");
            Directory.CreateDirectory(perfDir);
            string perfJson = string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"schema_version\": \"1.0.0\",\n" +
                "  \"benchmark\": \"DeathPhase2_Stage2B_LiveCombatTicks\",\n" +
                "  \"sample_frames\": 120,\n" +
                "  \"budget_ms_per_frame\": 2.0,\n" +
                "  \"mean_ms\": {0:F4},\n" +
                "  \"p95_ms\": {1:F4},\n" +
                "  \"max_ms\": {2:F4},\n" +
                "  \"gc_bytes_per_frame\": {3:F2},\n" +
                "  \"verdict\": \"{4}\",\n" +
                "  \"recorded_at_utc\": \"{5}\"\n" +
                "}}\n",
                meanMs,
                p95Ms,
                maxMs,
                gcBytesPerFrame,
                meanMs < 2.0 ? "PASS" : "FAIL",
                DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            File.WriteAllText(Path.Combine(perfDir, "t08-perf-profile.json"), perfJson);
            Assert.Less(meanMs, 2.0, $"Phase 2 Stage 2B AI/FSM/Pools mean tick time {meanMs:F4} ms exceeded 2.0 ms budget.");
            Assert.Less(p95Ms, 3.5, $"Phase 2 Stage 2B p95 tick time {p95Ms:F4} ms exceeded 3.5 ms ceiling.");

            // Populate up to Stage 2B max active Storm Shards (4 in Round 2) and place Hero in safe outer corridor (+8.0u) BEFORE Beat 1 strike
            int expectedStage2BShards = phase2.Context.Data.GetMaxActiveStormShards(DeathPhase2Stage.Stage2B);
            for (int sIdx = 0; sIdx < expectedStage2BShards; sIdx++)
            {
                phase2.Context.SpawnStormShardAfterSkill();
            }
            Assert.AreEqual(expectedStage2BShards, phase2.Context.Pools.ActiveStormShardCount, "Stage 2B must display all active Storm Shards.");

            player.Health.RestoreFull();
            float ultSafeRightX = Mathf.Min(bounds.ArenaRightX - 1.8f, bounds.ArenaCenterX + 10.5f);
            PlacePlayerGrounded(player, new Vector3(ultSafeRightX, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.EclipseJudgement),
                "Phase 2 must dispatch P2_ULT Eclipse Judgement.");
            yield return new WaitForSeconds(0.82f);

            Assert.IsTrue(phase2.Context.IsUltActive);
            float ultOrtho = 7.0f * phase2.Context.Data.UltCombatOrthoMultiplier;
            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 4.0f,
                new Vector3(0f, 4.6f, -10f), ultOrtho, Path.Combine(outDir, "11_p2_stage2b_overdrive_ult_zoom.png"));
            yield return FlushGpuAndManagedMemory();

            // Advance P2_ULT until Beat 3 completes into Overheat punish window (proving zero 1-shots on Player)
            float ultDeadline = Time.realtimeSinceStartup + 16f;
            while (phase2.Context.IsUltActive && Time.realtimeSinceStartup < ultDeadline)
            {
                yield return null;
            }

            Assert.IsFalse(phase2.Context.IsUltActive, "P2_ULT must finish Beat 1..3 cleanly into Overheat.");
            Assert.IsTrue(player.Health.IsAlive, $"Interactive P2_ULT must honor player positioning/limits with zero 1-shots (hp={player.Health.Current}, x={player.transform.position.x:F2}).");
            Assert.GreaterOrEqual(player.Health.Current, 50, "Dodging Beat 1 & Beat 3 in safe corridor (+8.0u) must take <= 50% HP total during P2_ULT.");

            // 6. Deliver lethal blow (WITHOUT BypassDamageFilter) -> Sequence F Dawn Finale + DAExit Unlock -> Shot 12
            float hurtGraceDeadline = Time.realtimeSinceStartup + 2f;
            while (phase2.Health.IsInvulnerable && Time.realtimeSinceStartup < hurtGraceDeadline)
            {
                yield return null;
            }

            try
            {
                Assert.IsTrue(phase2.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                Assert.IsTrue(phase2.IsPhaseCompleted);
                Assert.IsTrue(encounter.DefeatStarted);

                playerInput.SetSkipHeldForTests(true);
                float seqFDeadline = Time.realtimeSinceStartup + 10f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < seqFDeadline)
                {
                    yield return null;
                }
            }
            finally
            {
                playerInput.SetSkipHeldForTests(false);
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "Sequence F must finish cleanly with zero softlock.");
            Assert.IsTrue(encounter.IsEncounterCompleted, "Encounter must complete only after Sequence F.");
            Assert.IsTrue(encounter.IsExitUnlocked, "True DAExit must unlock after Sequence F.");
            Assert.IsTrue(phase2.Context.IsBossVisualHidden, "Boss_Death_Phase2 must disintegrate visually to ZERO corpse after Sequence F.");
            Assert.IsFalse(phase2.Context.IsBossCorpseOnGround, "Boss_Death_Phase2 must leave zero corpse on FloorY after Sequence F.");
            Assert.IsTrue(DarkFantasyHud.IsVisible);
            Assert.IsFalse(MinimapHud.IsSequenceBlocked);
            Assert.IsFalse(player.IsInScriptedSequence);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
            Assert.AreEqual(0f, AudioSettingsService.VoDuckNormalized, 1e-4f,
                "Hold-to-Skip exiting Sequence F must leave VoDuckNormalized == 0f.");

            PlacePlayerGrounded(player, new Vector3(12.0f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 5.0f,
                new Vector3(12.5f, 4.4f, -10f), 7.4f, Path.Combine(outDir, "12_p2_true_defeat_dawn.png"));

            string[] phase2Captures =
            {
                "08_p2_false_victory_ambush.png",
                "09_p2_awakening_title_card.png",
                "10_p2_stage2a_combat_shards.png",
                "11_p2_stage2b_overdrive_ult_zoom.png",
                "12_p2_true_defeat_dawn.png",
                "13_p2_vitality_remnant_orb.png"
            };
            for (int i = 0; i < phase2Captures.Length; i++)
            {
                string fullPath = Path.Combine(outDir, phase2Captures[i]);
                Assert.IsTrue(File.Exists(fullPath), $"Missing Phase 2 PlayMode screenshot: {fullPath}");
                Assert.Greater(new FileInfo(fullPath).Length, 10000L, $"Phase 2 screenshot too small/corrupt: {fullPath}");
            }
        }

        [UnityTest]
        public IEnumerator DeathArena_SameFrameEscapeAtAmbushAndIntroTriggers_OpensPauseWithoutFiringCutscene_AndResumesCleanly()
        {
            PlayerInputReader playerInput = null;
            PauseMenuController pauseMenu = null;

            try
            {
                Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
                RunSession.ClearContinuation();
                MenuPauseState.ResetForDomainReload();

                AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
                Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
                while (!loadOp.isDone)
                {
                    yield return null;
                }

                for (int i = 0; i < 6; i++)
                {
                    yield return null;
                }

                yield return new WaitForFixedUpdate();
                yield return null;

                PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
                playerInput = player != null ? player.GetComponent<PlayerInputReader>() : null;
                DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
                DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
                BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
                pauseMenu = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);

                float pauseReadyDeadline = Time.realtimeSinceStartup + 5f;
                while ((pauseMenu == null || !pauseMenu.CanPause) && Time.realtimeSinceStartup < pauseReadyDeadline)
                {
                    pauseMenu = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);
                    yield return null;
                }

                Assert.IsNotNull(player);
                Assert.IsNotNull(playerInput);
                Assert.IsNotNull(boss);
                Assert.IsNotNull(bounds);
                Assert.IsNotNull(bounds.RoomDeathTrigger);
                Assert.IsNotNull(encounter);
                Assert.IsNotNull(pauseMenu, "PauseMenuController must auto-spawn in DeathArena.");
                Assert.IsTrue(pauseMenu.CanPause, "PauseMenuController must allow pause before encounter intro.");
                Assert.IsFalse(encounter.EncounterStarted);
                Assert.IsFalse(encounter.IsSequenceRunning);

                // Part A: Same-frame Esc + RoomDeathTrigger entry -> Pause opens, Intro does NOT fire
                PlacePlayerGrounded(player, new Vector3(bounds.RoomDeathTrigger.bounds.center.x, bounds.FloorY, 0f));
                Physics2D.SyncTransforms();
                Press(keyboard.escapeKey);
                yield return null;

                Assert.IsTrue(pauseMenu.IsPaused, "Same-frame Esc at RoomDeathTrigger must open PauseMenu.");
                Assert.IsTrue(MenuPauseState.IsPaused, "Same-frame Esc must acquire MenuPauseState.");
                Assert.AreEqual(0f, Time.timeScale, 1e-4f, "PauseMenu must freeze Time.timeScale to 0.");
                Assert.IsFalse(encounter.EncounterStarted,
                    "Same-frame Esc must block RoomDeathTrigger from launching Boss intro cutscene.");
                Assert.IsFalse(encounter.IsSequenceRunning,
                    "Intro sequence must remain idle while menu-paused.");

                Release(keyboard.escapeKey);
                yield return null;
                yield return null;
                Assert.IsTrue(pauseMenu.IsPaused);
                Assert.IsFalse(encounter.EncounterStarted);

                // Resume via real Esc -> Intro cutscene now launches cleanly
                Press(keyboard.escapeKey);
                yield return null;
                Release(keyboard.escapeKey);
                yield return null;

                Assert.IsFalse(pauseMenu.IsPaused, "Second Esc press must close PauseMenu cleanly.");
                Assert.IsFalse(MenuPauseState.IsPaused, "Closing PauseMenu must release MenuPauseState.");
                Assert.AreEqual(1f, Time.timeScale, 1e-4f, "Resuming must restore Time.timeScale == 1f.");
                Assert.IsTrue(encounter.EncounterStarted,
                    "Resuming while inside RoomDeathTrigger must launch Boss intro cleanly.");
                Assert.IsTrue(encounter.IsSequenceRunning,
                    "Intro cutscene must run after resuming from pause.");

                // Skip intro -> defeat Phase 1 -> FakeVictoryLure
                try
                {
                    playerInput.SetSkipHeldForTests(true);
                    float introDeadline = Time.realtimeSinceStartup + 8f;
                    while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < introDeadline)
                    {
                        yield return null;
                    }
                }
                finally
                {
                    playerInput.SetSkipHeldForTests(false);
                }

                Assert.AreEqual(BossEncounterState.Fighting, encounter.State);
                PlacePlayerGrounded(player, new Vector3(-4.0f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();

                try
                {
                    Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                    playerInput.SetSkipHeldForTests(true);
                    float p1DefeatDeadline = Time.realtimeSinceStartup + 8f;
                    while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < p1DefeatDeadline)
                    {
                        yield return null;
                    }
                }
                finally
                {
                    playerInput.SetSkipHeldForTests(false);
                }

                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);
                Assert.IsFalse(encounter.IsSequenceRunning);
                Assert.IsTrue(pauseMenu.CanPause, "PauseMenu must be available during FakeVictoryLure.");

                // Part B: Same-frame Esc + crossing x = 10.60f ambush trigger -> Pause opens, Seq E does NOT fire
                PlacePlayerGrounded(player, new Vector3(10.60f, bounds.FloorY, 0f));
                Physics2D.SyncTransforms();
                Press(keyboard.escapeKey);
                yield return null;

                Assert.IsTrue(pauseMenu.IsPaused, "Same-frame Esc at x=10.60 ambush trigger must open PauseMenu.");
                Assert.IsTrue(MenuPauseState.IsPaused, "Same-frame Esc at ambush trigger must acquire MenuPauseState.");
                Assert.AreEqual(0f, Time.timeScale, 1e-4f, "PauseMenu must hold Time.timeScale == 0 at ambush trigger.");
                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State,
                    "Same-frame Esc must hold State == FakeVictoryLure without launching Sequence E.");
                Assert.IsFalse(encounter.IsSequenceRunning,
                    "Sequence E must not start while menu-paused.");

                Release(keyboard.escapeKey);
                yield return null;
                yield return null;
                Assert.IsTrue(pauseMenu.IsPaused);
                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);
                Assert.IsFalse(encounter.IsSequenceRunning);

                // Resume via real Esc -> Sequence E fires cleanly!
                Press(keyboard.escapeKey);
                yield return null;
                Release(keyboard.escapeKey);
                yield return null;

                Assert.IsFalse(pauseMenu.IsPaused);
                Assert.IsFalse(MenuPauseState.IsPaused);
                Assert.AreEqual(1f, Time.timeScale, 1e-4f);
                Assert.AreEqual(BossEncounterState.Phase2Awakening, encounter.State,
                    "Resuming at x=10.60 must fire Sequence E (Phase2Awakening) cleanly.");
                Assert.IsTrue(encounter.IsSequenceRunning,
                    "Sequence E must run actively upon resuming from pause.");

                // Cleanly abort/finish Sequence E before TearDown
                encounter.AbortAndCleanup();
                yield return null;
            }
            finally
            {
                if (playerInput != null)
                {
                    playerInput.SetSkipHeldForTests(false);
                }

                if (pauseMenu != null && pauseMenu.IsPaused)
                {
                    pauseMenu.Resume();
                }

                foreach (PlayerInputReader reader in UnityEngine.Object.FindObjectsByType<PlayerInputReader>(FindObjectsInactive.Include))
                {
                    if (reader != null)
                    {
                        reader.SetSkipHeldForTests(false);
                        reader.enabled = false;
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator DeathArena_MidTransitionPlayerDeath_NeverResurrectsHudOrInput()
        {
            RunSession.ClearContinuation();
            MenuPauseState.ResetForDomainReload();

            AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate();

            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            PlayerInputReader playerInput = player != null ? player.GetComponent<PlayerInputReader>() : null;
            DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            DefeatScreen defeatScreen = UnityEngine.Object.FindAnyObjectByType<DefeatScreen>(FindObjectsInactive.Include);

            Assert.IsNotNull(player);
            Assert.IsNotNull(playerInput);
            Assert.IsNotNull(boss);
            Assert.IsNotNull(bounds);
            Assert.IsNotNull(encounter);
            Assert.IsNotNull(defeatScreen, "DeathArena must include DefeatScreen.");

            PlacePlayerGrounded(player, new Vector3(-4.0f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            encounter.StartEncounter();
            yield return null;

            // Kill Phase 1 WITHOUT skip -> enters RunFakeVictoryLureTransitionAsync (DefeatCinematic)
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
            Assert.AreEqual(BossEncounterState.DefeatCinematic, encounter.State);
            Assert.IsTrue(encounter.IsSequenceRunning, "Phase 1 defeat must start RunFakeVictoryLureTransitionAsync.");

            yield return null;
            yield return null;

            // Kill Player mid-transition (bypassing cutscene invulnerability & filter)
            Assert.IsTrue(player.Health.TakeDamage(new DamageInfo(
                9999, -1, 0f, 0f, false, null,
                bypassDamageFilter: true, bypassInvulnerability: true)));
            Assert.IsFalse(player.Health.IsAlive, "Player must be dead mid-transition.");

            // Wait for DefeatScreen's unscaled reveal delay (1.7s) to surface the defeat panel cleanly
            float defeatRevealDeadline = Time.realtimeSinceStartup + Mathf.Max(4.0f, defeatScreen.RevealDelay + 2.0f);
            while (!defeatScreen.IsPanelShown && Time.realtimeSinceStartup < defeatRevealDeadline)
            {
                yield return null;
            }

            // Step a few extra frames to prove canceled RunFakeVictoryLureTransitionAsync never resurrects HUD/input
            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            Assert.IsTrue(defeatScreen.IsPanelShown, "DefeatScreen must be shown after mid-transition player death.");
            Assert.AreEqual(BossEncounterState.Aborted, encounter.State,
                "Mid-transition player death must abort the encounter cleanly.");
            Assert.IsFalse(encounter.IsSequenceRunning,
                "Mid-transition player death must cancel RunFakeVictoryLureTransitionAsync.");
            Assert.IsFalse(DarkFantasyHud.IsVisible,
                "DarkFantasyHud must stay hidden when DefeatScreen is shown after mid-transition death.");
            Assert.IsFalse(playerInput.enabled,
                "PlayerInputReader must stay disabled for a dead player after canceled transition.");
        }

        private static void CapturePlayModeFrameWithOverlays(
            Camera cam,
            CameraFollow2D camFollow,
            ParallaxLayer2D[] layers,
            BossArenaContactShadow[] contactShadows,
            float unscaledTime,
            Vector3 camPos,
            float orthoSize,
            string outputPath)
        {
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            var savedCanvases = new List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)>();
            bool prevCamFollowEnabled = camFollow != null && camFollow.enabled;
            Vector3 prevCamPos = cam.transform.position;
            float prevOrtho = cam.orthographicSize;

            try
            {
                if (camFollow != null)
                {
                    camFollow.enabled = false;
                }

                for (int i = 0; i < allCanvases.Length; i++)
                {
                    Canvas c = allCanvases[i];
                    if (c != null && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        savedCanvases.Add((c, c.renderMode, c.worldCamera, c.planeDistance, c.sortingLayerName, c.sortingOrder));
                        c.renderMode = RenderMode.ScreenSpaceCamera;
                        c.worldCamera = cam;
                        c.planeDistance = 5f;
                        c.sortingLayerName = "Foreground";
                        c.sortingOrder = 100 + c.sortingOrder;
                    }
                }

                FrameCameraAndParallax(cam, layers, camPos, orthoSize);
                SyncContactShadows(contactShadows, unscaledTime);
                RenderPlayModeFrameToPng(cam, outputPath);
            }
            finally
            {
                for (int i = 0; i < savedCanvases.Count; i++)
                {
                    var s = savedCanvases[i];
                    if (s.canvas != null)
                    {
                        s.canvas.renderMode = s.mode;
                        s.canvas.worldCamera = s.worldCam;
                        s.canvas.planeDistance = s.planeDist;
                        s.canvas.sortingLayerName = s.layerName;
                        s.canvas.sortingOrder = s.order;
                    }
                }

                cam.transform.position = prevCamPos;
                cam.orthographicSize = prevOrtho;
                if (camFollow != null)
                {
                    camFollow.enabled = prevCamFollowEnabled;
                }
            }
        }

#if UNITY_EDITOR
        // Explicitly selected only: no file access or sprite substitution in normal tests or players.
        [UnityTest, Explicit("Requires the T09 gray strips and a fresh T09_POSE_EVIDENCE_DIR.")]
        public IEnumerator DeathArena_DiveBlinkGrayPrototype() => RunPoseStudy(red: false);

#if UNITY_EDITOR
        // Unity AI Assistant 2.20 documents this test bootstrap to avoid starting an unrelated
        // background relay. This fixture has no package dependency; keep strict LogAssert intact.
        [UnityEditor.InitializeOnLoadMethod]
        private static void IsolateRedBatch()
        {
            bool blink = RedBatchSelected("BLINK", nameof(DeathArena_BlinkRedPilot));
            if (!blink && !RedBatchSelected("DIVE", nameof(DeathArena_DiveRedPilot))) return;
            var relay = Type.GetType("Unity.Relay.Editor.RelayService, Unity.AI.Assistant.Editor", false);
            var optOut = relay?.GetMethod("SuppressAutoStart", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (optOut == null) return; // Other package versions retain their normal startup and logging.
            optOut.Invoke(null, null);
            UnityEngine.Debug.Log($"T09 RED {(blink ? "Blink" : "Dive")}: Unity Assistant RelayService.SuppressAutoStart invoked for this isolated test.");
        }

        private static bool RedBatchSelected(string skill, string test)
        {
            if (!Application.isBatchMode || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable($"T09_{skill}_RED_EVIDENCE_DIR"))
                || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable($"T09_{skill}_RED_SHA256"))) return false;
            var args = Environment.GetCommandLineArgs();
            int filter = Array.IndexOf(args, "-testFilter");
            return Array.IndexOf(args, "-runTests") >= 0 && filter >= 0 && filter + 1 < args.Length &&
                args[filter + 1] == typeof(DeathArenaPlayModeQaTests).FullName + "." + test;
        }
#endif

        [UnityTest, Explicit("Requires T09_DIVE_RED_SHA256 and a fresh T09_DIVE_RED_EVIDENCE_DIR.")]
        public IEnumerator DeathArena_DiveRedPilot() => RunPoseStudy(red: true);

        [UnityTest, Explicit("Requires T09_BLINK_RED_SHA256 and a fresh T09_BLINK_RED_EVIDENCE_DIR.")]
        public IEnumerator DeathArena_BlinkRedPilot() => RunPoseStudy(red: true, blinkOnly: true);

        private IEnumerator RunPoseStudy(bool red, bool blinkOnly = false)
        {
            if (blinkOnly) Assert.IsTrue(red && RedBatchSelected("BLINK", nameof(DeathArena_BlinkRedPilot)));
            string revision = Environment.GetEnvironmentVariable("T09_DIVE_POLISH_REVISION");
            string polishedHash = Environment.GetEnvironmentVariable("T09_DIVE_POLISH_SHA256");
            bool polish = red && !blinkOnly && (revision != null || polishedHash != null);
            if (polish)
            {
                Assert.IsTrue(revision is "rev01" or "rev02", "Unknown Dive polish revision.");
                Assert.IsTrue(RedBatchSelected("DIVE", nameof(DeathArena_DiveRedPilot)));
                string approved = Environment.GetEnvironmentVariable("T09_DIVE_RED_SHA256")?.ToUpperInvariant();
                Assert.AreEqual("FB20C01AD656A208FD431FD9CCD3BDA8D264D79382B242EB1031D89DEBC2A261", approved);
                Assert.IsFalse(string.IsNullOrWhiteSpace(polishedHash));
                Assert.AreNotEqual(approved, polishedHash.ToUpperInvariant());
                if (revision == "rev02")
                    Assert.AreEqual("3C11B41D4EA182D960243C177D1FF469E860C50B666B32584E590BFA62C9ACFE", polishedHash.ToUpperInvariant());
            }
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, blinkOnly ? "../Logs/t09-blink-vfx" :
                polish ? "../Logs/t09-dive-red-polish" : red ? "../Logs/t09-dive-red-pilot" : "../Logs/t09-pose-prototype"));
            string path = Environment.GetEnvironmentVariable(blinkOnly ? "T09_BLINK_RED_EVIDENCE_DIR" :
                red ? "T09_DIVE_RED_EVIDENCE_DIR" : "T09_POSE_EVIDENCE_DIR");
            Assert.IsTrue(!string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path));
            string output = Path.GetFullPath(path);
            Assert.IsTrue(output.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && output.StartsWith(@"D:\", StringComparison.OrdinalIgnoreCase) && Directory.Exists(output));
            if (red)
            {
                Assert.AreEqual(output, path.Replace('/', '\\'), "No traversal in the red output path.");
                Assert.IsTrue(string.Equals(Path.Combine(root, "builder"), Path.GetDirectoryName(output),
                    StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(File.Exists(Path.Combine(output, "pairs.csv")));
                if (blinkOnly || polish)
                {
                    Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(output), @"^gpu-[0-9]{8}t[0-9]{6}z$"));
                    Assert.IsEmpty(Directory.GetFiles(output, "*.png"));
                }
            }
            for (var d = new DirectoryInfo(output); d != null; d = d.Parent)
                Assert.IsFalse((d.Attributes & FileAttributes.ReparsePoint) != 0, "No output junctions: " + d.FullName);
            Assert.IsFalse(File.Exists(Path.Combine(output, "trace.csv")), "Use a new evidence directory.");
            Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType);

            RunSession.ClearContinuation();
            yield return SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            for (int i = 0; i < 6; i++) yield return null;
            yield return new WaitForFixedUpdate();
            var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            var input = player.GetComponent<PlayerInputReader>();
            var encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            var phase1 = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            var boss = UnityEngine.Object.FindAnyObjectByType<DeathPhase2Controller>(FindObjectsInactive.Include);
            var bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            var cam = Camera.main;
            Assert.IsNotNull(cam);
            Assert.IsFalse(boss.gameObject.activeSelf);
            bool auto = boss.AutoStepInUnityLifecycle;
            boss.AutoStepInUnityLifecycle = false;
            try
            {
                PlacePlayerGrounded(player, new Vector3(-4f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();
                encounter.StartEncounter();
                yield return null;
                Assert.IsTrue(phase1.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                input.SetSkipHeldForTests(true);
                float until = Time.realtimeSinceStartup + 15f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);

                // Let only P1's ongoing blast finish naturally before the ambush. After P2 starts,
                // waiting would spend post-cutscene grace; manual P2 stepping instead freezes Update effects.
                var blast = phase1.Context.Data.Vfx.SoulBlastExplosionVfx;
                Assert.IsNotNull(blast);
                Assert.IsNotNull(phase1.Context.Vfx);
                float t0 = Time.realtimeSinceStartup;
                UnityEngine.Debug.Log($"T09 pre-settle actor={boss.transform.position:F3} camera={cam.transform.position:F3} ortho={cam.orthographicSize:F3}");
                foreach (var fx in phase1.Context.Vfx.GetComponentsInChildren<DeadCells.VFX.PooledVfx>())
                {
                    if (fx.Definition != blast) continue;
                    UnityEngine.Debug.Log($"T09 settle {blast.name} at {fx.transform.position:F3}, sprite={fx.GetComponent<SpriteRenderer>().sprite.name}");
                    while (fx.gameObject.activeInHierarchy && Time.realtimeSinceStartup - t0 < 5f)
                        yield return null;
                    Assert.IsFalse(fx.gameObject.activeInHierarchy, "P1 blast did not return to pool.");
                }
                UnityEngine.Debug.Log($"T09 settled in {Time.realtimeSinceStartup - t0:F3}s actor={boss.transform.position:F3} camera={cam.transform.position:F3} ortho={cam.orthographicSize:F3}");
                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);
                Assert.IsFalse(boss.gameObject.activeSelf);

                PlacePlayerGrounded(player, new Vector3(12.2f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();
                until = Time.realtimeSinceStartup + 18f;
                while (!boss.IsCombatActive && Time.realtimeSinceStartup < until) yield return null;
                input.SetSkipHeldForTests(false);
                Assert.IsTrue(boss.IsCombatActive);
                Assert.AreEqual(BossEncounterState.Fighting, encounter.State);
                Assert.IsTrue(boss.Context.Animator.Animator.isActiveAndEnabled);
                Assert.AreSame(player, boss.Context.Player);

                // Paired shots share one simulation tick. This is stepped GPU evidence, not a realtime recording.
                using (var study = new GrayStudy(boss, cam, output, red, blinkOnly, polish ? revision : null))
                {
                    study.Load(blinkOnly
                        ? Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/t09-blink-red-pilot/art"))
                        : Path.Combine(root, "art"));
                    foreach (var stage in new[] { DeathPhase2Stage.Stage2A, DeathPhase2Stage.Stage2B })
                    {
                        if (!blinkOnly) study.Run(stage, DeathPhase2Action.GuillotineDive);
                        if (!red || blinkOnly) study.Run(stage, DeathPhase2Action.BlinkReap);
                    }
                    if (blinkOnly) study.CheckBlinkLifecycle();
                }
            }
            finally
            {
                input.SetSkipHeldForTests(false);
                boss.AutoStepInUnityLifecycle = auto;
            }
        }

        private sealed class GrayStudy : IDisposable
        {
            private const float Dt = 1f / 60f;
            private readonly DeathPhase2Controller _boss;
            private readonly DeathPhase2Context _ctx;
            private readonly Camera _cam;
            private readonly Vector3 _cameraStart;
            private readonly float _initialOrtho;
            private readonly string _out;
            private readonly StreamWriter _trace;
            private readonly SpriteRenderer _body;
            private readonly List<UnityEngine.Object> _assets = new List<UnityEngine.Object>();
            private readonly ParallaxLayer2D[] _layers;
            private readonly BossArenaContactShadow[] _shadows;
            private readonly List<Renderer> _decor = new List<Renderer>();
            private readonly List<Renderer> _hazards = new List<Renderer>();
            private readonly SpriteRenderer[] _marks = new SpriteRenderer[8];
            private readonly Sprite[] _dive = new Sprite[4], _blink = new Sprite[4];
            private readonly Sprite[] _diveBlind = new Sprite[4], _blinkBlind = new Sprite[4];
            private readonly RenderTexture[] _targets = new RenderTexture[2];
            private readonly Texture2D[] _readbacks = new Texture2D[2];
            private int _attempts, _damage, _sequence, _boxOrder, _cueOrder;
            private P2PreviewKey _keyAtBox;
            private Vector2 _box, _size;
            private Sprite _seen;
            private bool _seenFlip;

            private readonly bool _red, _blinkOnly;
            private readonly Sprite[] _polishedDive;
            private readonly string _diveRevision;
            private readonly SpriteRenderer _hero;
            private readonly Sprite[] _reverseTell = new Sprite[2];
            private Vector2 _blinkOrigin, _blinkTarget;
            private int _cleaveDir;
            private StreamWriter _pairs, _controls;
            private EclipseAfterimageEntity _departure, _arrival, _entry;
            private Sprite _commitSource;
            private bool _departureFlip;
            private Vector3 _sourceAnchor, _arrivalAnchor;
            private int _ghostAge;
            private string _ghostMask, _control;
            private Transform _cue;
            private SpriteRenderer[] _glyphs;
            private int _checkedFades;
            private readonly MaterialPropertyBlock _properties = new();
            private string _submittedState;
            private readonly List<(Canvas canvas, Camera cam, float depth, int layer, int order)> _overlays = new();

            public GrayStudy(DeathPhase2Controller boss, Camera camera, string output, bool red, bool blinkOnly, string diveRevision)
            {
                _red = red;
                _blinkOnly = blinkOnly;
                _boss = boss;
                _ctx = boss.Context;
                _body = _ctx.Animator.SpriteRenderer;
                _diveRevision = diveRevision;
                if (_diveRevision != null)
                {
                    _polishedDive = new Sprite[4];
                    _hero = _ctx.Player.Context.Sprite;
                    Assert.IsNotNull(_hero);
                }
                _cam = camera;
                _initialOrtho = camera.orthographicSize;
                _cameraStart = camera.transform.position;
                _layers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);
                _shadows = UnityEngine.Object.FindObjectsByType<BossArenaContactShadow>(FindObjectsInactive.Include);
                _out = output;
                _trace = new StreamWriter(File.Open(Path.Combine(output, "trace.csv"), FileMode.CreateNew, FileAccess.Write));
                if (_red)
                    _trace.WriteLine("step_hz,stage,action,tick,seconds,fsm_phase,remaining,key,actor_x,actor_y,hero_x,hero_y,target_x,target_y,facing,old_sprite,old_flip,new_key,anim_norm,box_events,attack_index,key_in_box_callback,box_order,new_view_submit_order,box_x,box_y,box_w,box_h,damage,waves,pillars,shot,old720,old480,new720,new480" +
                        (_blinkOnly ? ",beat,chimed,hero_facing,key_mirrored,ghosts" : ""));
                else
                    _trace.WriteLine("step_hz,stage,action,tick,seconds,fsm_phase,remaining,beat,key,chimed,actor_x,actor_y,hero_x,hero_y,target_x,target_y,facing,old_sprite,old_flip,anim_norm,bridge_frame,preview_sprite,preview_flip,cue,cue_x,cue_y,box_events,attack_index,key_in_box_callback,box_order,cue_view_submit_order,box_x,box_y,box_w,box_h,damage,waves,pillars,ghosts,shot,old720,old480,body720,body480,cue720,cue480");
                _ctx.PreviewBoxAttempt += OnBox;
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += ObserveRender;
            }

            private void OnBox(Vector2 center, Vector2 size, int damage)
            {
                _attempts++;
                _keyAtBox = _ctx.PreviewPose.Key;
                _boxOrder = ++_sequence;
                _box = center;
                _size = size;
                _damage = damage;
                if (_blinkOnly)
                {
                    Assert.Less(Vector2.Distance(_blinkTarget, _ctx.CenterPosition), .0001f, "Blink box before snap.");
                    Assert.AreEqual(_cleaveDir, _ctx.Motor.FacingDirection);
                    Assert.IsFalse(_cue.gameObject.activeSelf, "Marker survived snap.");
                    Assert.AreSame(_commitSource, _body.sprite);
                    // Both snapshots precede the box. Rent appends to the previously empty lane.
                    var live = _ctx.Pools.ActiveAfterimages;
                    Assert.AreEqual(2, live.Count);
                    _departure = live[0];
                    _arrival = live[1];
                    _arrivalAnchor = _body.transform.position;
                    Assert.AreNotSame(_departure, _arrival);
                    Assert.Greater(Vector3.Distance(_sourceAnchor, _arrivalAnchor), 1f);
                    _ghostAge = 0;
                    GhostMask();
                }
            }

            // Derive anchors from the actual pre- and post-snap renderer, never the motor center.
            private string GhostMask()
            {
                var live = _ctx.Pools.ActiveAfterimages;
                string Snapshot(EclipseAfterimageEntity ghost, Vector3 anchor, bool flip, float alpha)
                {
                    var r = ghost.SpriteRenderer;
                    Assert.IsTrue(ghost.IsActiveInPool && r.enabled && r.gameObject.activeInHierarchy);
                    Assert.AreSame(ghost.transform, r.transform);
                    Assert.AreSame(_boss.transform, r.transform.parent.parent);
                    Assert.AreEqual(_control == (ghost == _departure ? "departure_off" : "arrival_off"), r.forceRenderingOff);
                    Assert.Less(Vector3.Distance(r.transform.position, anchor), .0001f);
                    Assert.AreEqual(flip, r.flipX);
                    Assert.AreSame(_commitSource, r.sprite);
                    var c = ghost.CurrentTint;
                    Assert.AreEqual(alpha * (1f - _ghostAge * Dt / .22f), c.a, .0001f);
                    Assert.IsTrue(r.sharedMaterial.HasProperty("_EmissionColor"));
                    r.GetPropertyBlock(_properties);
                    Assert.AreEqual(c.a, _properties.GetColor("_EmissionColor").a, .0001f);
                    return FormattableString.Invariant(
                        $"{EntityId.ToULong(ghost.GetEntityId())},{Matrix(r.transform.localToWorldMatrix)},{flip},{EntityId.ToULong(r.sharedMaterial.GetEntityId())},{c.r:R},{c.g:R},{c.b:R},{c.a:R}");
                }
                Assert.AreEqual(2, live.Count);
                Assert.AreSame(_departure, live[0]);
                Assert.AreSame(_arrival, live[1]);
                return Snapshot(_departure, _sourceAnchor, _departureFlip, .18f) + "," +
                    Snapshot(_arrival, _arrivalAnchor, _cleaveDir < 0, .055f);
            }

            private void AssertMarker(P2PreviewPose pose)
            {
                bool visible = pose.Key == P2PreviewKey.Tell || pose.Key == P2PreviewKey.Commit;
                Assert.AreEqual(visible, _cue.gameObject.activeInHierarchy);
                if (!visible) return;
                Assert.Less(Vector2.Distance(_cue.position, _blinkTarget), .0001f);
                foreach (var glyph in _glyphs)
                {
                    Assert.IsTrue(glyph.enabled && glyph.gameObject.activeInHierarchy && !glyph.forceRenderingOff);
                    Assert.AreEqual(glyph.name.EndsWith("Core", StringComparison.Ordinal)
                        ? "FFDB59" : "581018", ColorUtility.ToHtmlStringRGB(glyph.color));
                }
                var rail = _cue.Find("TetherCore");
                Assert.AreEqual(pose.Key == P2PreviewKey.Commit ? .045f : .085f, rail.localScale.y, .001f);
                Assert.Less(Vector2.Distance(_cue.Find("DiamondCore").position, _blinkTarget), .0001f);
                for (int j = 0; j < 3; j++)
                {
                    var arrow = _cue.Find($"Arrow{j}Core").GetComponent<SpriteRenderer>();
                    Assert.AreEqual(_cleaveDir < 0, arrow.flipX);
                    Assert.Greater(arrow.transform.localPosition.x * _cleaveDir, .45f);
                    // The actual second cast crosses back through the old pose. The diamond
                    // stays centered; only the arrow band clears the hands, within the cut lane.
                    bool reverse = pose.Beat == 2;
                    var center = arrow.transform.localPosition;
                    Assert.AreEqual(reverse ? -.70f : 0f, center.y, .0001f);
                    Assert.Less(Mathf.Abs(center.y + .1f) + .20f, reverse ? 1.3f : 1.2f);
                    Assert.AreEqual(center, _cue.Find($"Arrow{j}Edge").localPosition);
                    float travel = ((reverse ? .34f : .52f) - pose.Remaining) * 12f + j * .43f;
                    Assert.AreEqual(reverse ? .46f : .63f,
                        center.x * _cleaveDir - Mathf.Repeat(travel, 1.29f), .0001f);
                }
            }

            // Observe the actual URP submission, independently of the value written before Camera.Render.
            private void ObserveRender(UnityEngine.Rendering.ScriptableRenderContext _, Camera camera)
            {
                if (camera != _cam) return;
                _cueOrder = ++_sequence;
                _seen = _body.sprite;
                _seenFlip = _body.flipX;
                if (!_red) return;
                _ghostMask = _blinkOnly && _ctx.Pools.ActiveAfterimageCount == 2 ? GhostMask() : null;
                // Sample each URP submission, not just the requested camera settings.
                var p = camera.transform.position;
                var c = _body.color;
                var animator = _ctx.Animator.Animator.GetCurrentAnimatorStateInfo(0);
                float rim = _ctx.BossRimLight?.intensity ?? -1f, core = _ctx.BossCoreLight?.intensity ?? -1f;
                _submittedState = FormattableString.Invariant(
                    $"{Time.frameCount},{Time.time:R},{p.x:R},{p.y:R},{p.z:R},{camera.orthographicSize:R},{Matrix(camera.worldToCameraMatrix)},{Matrix(camera.projectionMatrix)},{Matrix(_body.transform.localToWorldMatrix)},{_seenFlip},{_body.sharedMaterial.name},{c.r:R},{c.g:R},{c.b:R},{c.a:R},{rim:R},{core:R},{animator.fullPathHash},{animator.normalizedTime:R}");
            }

            private static string Matrix(Matrix4x4 matrix)
            {
                var values = new string[16];
                for (int i = 0; i < values.Length; i++)
                    values[i] = matrix[i / 4, i % 4].ToString("R", CultureInfo.InvariantCulture);
                return string.Join(" ", values);
            }

            private T Own<T>(T value) where T : UnityEngine.Object
            {
                _assets.Add(value);
                return value;
            }

            public void Dispose()
            {
                _ctx.PreviewBoxAttempt -= OnBox;
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= ObserveRender;
                _trace.Dispose();
                _pairs?.Dispose();
                _controls?.Dispose();
                foreach (var s in _overlays)
                {
                    s.canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    s.canvas.worldCamera = s.cam;
                    s.canvas.planeDistance = s.depth;
                    s.canvas.sortingLayerID = s.layer;
                    s.canvas.sortingOrder = s.order;
                }
                FrameCameraAndParallax(_cam, _layers, _cameraStart, _initialOrtho);
                foreach (var rt in _targets) if (rt != null) rt.Release();
                for (int i = _assets.Count - 1; i >= 0; i--) UnityEngine.Object.Destroy(_assets[i]);
            }

            public void Load(string art)
            {
                if (_blinkOnly)
                {
                    Assert.AreEqual("rev02", Environment.GetEnvironmentVariable("T09_BLINK_RED_REVISION"));
                    for (var d = new DirectoryInfo(art); d != null; d = d.Parent)
                        Assert.IsFalse((d.Attributes & FileAttributes.ReparsePoint) != 0);
                    art = Path.Combine(art, "rev02");
                    _cue = _boss.transform.Find("P2_BlinkCue");
                    Assert.IsNotNull(_cue);
                    _glyphs = _cue.GetComponentsInChildren<SpriteRenderer>(true);
                    Assert.AreEqual(10, _glyphs.Length);
                    _controls = new StreamWriter(File.Open(Path.Combine(_out, "vfx_controls.csv"), FileMode.CreateNew, FileAccess.Write));
                    _controls.WriteLine("shot,width,height,image,sha256,submit_order,body,control,world_sha256,age,marker,target_x,target_y,dir,width_core,arrow_x,arrow_y,source," +
                        "dep_id,dep_matrix,dep_flip,dep_material,dep_r,dep_g,dep_b,dep_a,arr_id,arr_matrix,arr_flip,arr_material,arr_r,arr_g,arr_b,arr_a");
                    UnityEngine.Debug.Log("T09 RED Blink revision rev02, actual runtime VFX");
                    LoadStrip(Path.Combine(art, "blinkreap_keys.png"), 264, _blink);
                }
                else if (_polishedDive != null)
                {
                    string approved = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/t09-dive-red-pilot/art"));
                    foreach (var root in new[] { approved, art })
                        for (var d = new DirectoryInfo(root); d != null; d = d.Parent)
                            Assert.IsFalse((d.Attributes & FileAttributes.ReparsePoint) != 0);
                    LoadStrip(Path.Combine(approved, "dive_keys.png"), 240, _dive);
                    LoadStrip(Path.Combine(art, _diveRevision, "dive_keys.png"), 240, _polishedDive);
                }
                else LoadStrip(Path.Combine(art, "dive_keys.png"), 240, _dive);
                if (!_red)
                {
                    LoadStrip(Path.Combine(art, "blinkreap_keys.png"), 264, _blink);
                    LoadStrip(Path.Combine(art, "dive_nocrown.png"), 240, _diveBlind);
                    LoadStrip(Path.Combine(art, "blinkreap_nocrown.png"), 264, _blinkBlind);
                }
                for (int i = 0; i < 2; i++)
                {
                    int w = i == 0 ? 1280 : 854, h = i == 0 ? 720 : 480;
                    _targets[i] = Own(new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB));
                    Assert.IsTrue(_targets[i].Create());
                    _readbacks[i] = Own(new Texture2D(w, h, TextureFormat.RGBA32, false));
                }
                if (_red)
                {
                    _pairs = new StreamWriter(File.Open(Path.Combine(_out, "pairs.csv"), FileMode.CreateNew, FileAccess.Write));
                    _pairs.WriteLine("shot,variant,width,height,image,sprite,submit_order,frame,game_time,cam_x,cam_y,cam_z,ortho,view,projection,actor_matrix,flip,material,r,g,b,a,rim,core,anim_state,anim_norm" +
                        (_blinkOnly ? ",beat,chimed,facing,key_mirrored,sha256" : _polishedDive == null ? "" :
                            ",fsm_state,hero_sprite,hero_matrix,hero_flip,hero_enabled,hero_x0,hero_y0,hero_x1,hero_y1,hero_off,body_off,sha256"));
                    // Project the existing HUD into the camera target once, identically for both views.
                    foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                    {
                        if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                        _overlays.Add((c, c.worldCamera, c.planeDistance, c.sortingLayerID, c.sortingOrder));
                        c.renderMode = RenderMode.ScreenSpaceCamera;
                        c.worldCamera = _cam;
                        c.planeDistance = 5f;
                        c.sortingLayerName = "Foreground";
                        c.sortingOrder += 100;
                    }
                    return; // no gray masks, markers or VFX overrides
                }
                foreach (var r in _boss.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == _body || r.forceRenderingOff) continue;
                    if (r.GetComponentInParent<EclipseBladeProjectile>(true) ||
                        r.GetComponentInParent<SkyLightningPillarEntity>(true)) _hazards.Add(r);
                    else _decor.Add(r);
                }
                foreach (var r in UnityEngine.Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsInactive.Include))
                    if (!r.forceRenderingOff && !_decor.Contains(r)) _decor.Add(r);

                var pixel = Own(Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1),
                    new Vector2(.5f, .5f), 1f, 0, SpriteMeshType.FullRect));
                for (int i = 0; i < _marks.Length; i++)
                {
                    var mark = Own(new GameObject("T09 cue")).AddComponent<SpriteRenderer>();
                    mark.sortingLayerID = _body.sortingLayerID;
                    mark.sortingOrder = _body.sortingOrder + 2;
                    mark.sprite = pixel;
                    mark.enabled = false;
                    _marks[i] = mark;
                }
            }

            private void LoadStrip(string path, int width, Sprite[] keys)
            {
                if (_red)
                {
                    Assert.IsFalse((File.GetAttributes(Path.GetDirectoryName(path)) & FileAttributes.ReparsePoint) != 0);
                    Assert.IsFalse((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);
                }
                byte[] bytes = File.ReadAllBytes(path);
                if (_red)
                {
                    string digest = Digest(bytes);
                    string approved = Environment.GetEnvironmentVariable(_blinkOnly ? "T09_BLINK_RED_SHA256" :
                        keys == _polishedDive ? "T09_DIVE_POLISH_SHA256" : "T09_DIVE_RED_SHA256");
                    Assert.AreEqual(approved?.ToUpperInvariant(), digest, "Missing or mismatched frozen red strip hash.");
                    Assert.AreEqual("89-50-4E-47-0D-0A-1A-0A", BitConverter.ToString(bytes, 0, 8));
                    UnityEngine.Debug.Log($"T09 matched RED {(_blinkOnly ? "Blink" : "Dive")} SHA256 {digest}");
                }
                Assert.IsTrue(bytes.Length > 25 && bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 &&
                    bytes[3] == 71 && bytes[24] == 8 && bytes[25] == 6, "Expected 8-bit RGBA PNG: " + path);
                var tex = Own(new Texture2D(2, 2, TextureFormat.RGBA32, false));
                Assert.IsTrue(tex.LoadImage(bytes));
                Assert.AreEqual(width * keys.Length, tex.width);
                Assert.AreEqual(312, tex.height);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                var pixels = tex.GetPixels32();
                for (int i = 0; i < keys.Length; i++)
                {
                    int opaque = 0;
                    for (int y = 0; y < tex.height; y++)
                        for (int x = 0; x < width; x++)
                            if (pixels[y * tex.width + width * i + x].a > 127) opaque++;
                    Assert.That(opaque, Is.InRange(1, width * tex.height - 1), "Blank or solid key in " + path);
                    keys[i] = Own(Sprite.Create(tex, new Rect(i * width, 0, width, 312),
                        new Vector2(0.5f, 0f), 32f, 0, SpriteMeshType.FullRect));
                    keys[i].name = Path.GetFileNameWithoutExtension(path) + "_" + (P2PreviewKey)(i + 1);
                    if (keys == _polishedDive) keys[i].name += "_" + _diveRevision;
                }
            }

            private void Stroke(int i, Vector2 from, Vector2 to, float width)
            {
                var mark = _marks[i];
                Vector2 d = to - from;
                mark.transform.SetPositionAndRotation((from + to) * 0.5f,
                    Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg));
                mark.transform.localScale = new Vector3(d.magnitude, width, 1f);
                mark.color = new Color(1f, 0.91f, 0.69f, 0.93f);
                mark.enabled = true;
            }

            private void DrawMarker(bool dive, Vector2 p, int facing, bool commit)
            {
                if (dive)
                {
                    // Open plumb, never a solid impact, at the tracked floor X only.
                    for (int i = 0; i < 6; i++)
                    {
                        var a = p + new Vector2(i % 2 == 0 ? -.43f : .43f, .24f + i / 2 * .42f);
                        Stroke(i, a, a + Vector2.up * .25f, .075f);
                    }
                    Stroke(6, p + new Vector2(-.26f, .36f), p + Vector2.up * .1f, .10f);
                    Stroke(7, p + new Vector2(.26f, .36f), p + Vector2.up * .1f, .10f);
                }
                else
                {
                    // Hollow diamond at the actual snap destination + facing chevrons.
                    Vector2 dx = Vector2.right * (.29f * facing), dy = Vector2.up * .29f;
                    Stroke(0, p + dy, p + dx, .075f);
                    Stroke(1, p + dx, p - dy, .075f);
                    Stroke(2, p - dy, p - dx, .075f);
                    Stroke(3, p - dx, p + dy, .075f);
                    for (int i = 0; i < 2; i++)
                    {
                        var tip = p + dx * (2.2f + i * 1.05f);
                        var tail = tip - dx * .59f;
                        Stroke(4 + 2 * i, tail + dy * .65f, tip, commit ? .06f : .095f);
                        Stroke(5 + 2 * i, tail - dy * .65f, tip, commit ? .06f : .095f);
                    }
                }
            }

            private void RenderView(int i, string stem, string variant)
            {
                var rt = _targets[i];
                var sprite = _body.sprite;
                _seen = null;
                _cam.Render();
                Assert.AreSame(sprite, _seen, "URP did not submit the expected actor.");
                Assert.AreEqual(_body.flipX, _seenFlip);
                RenderTexture.active = rt;
                var tex = _readbacks[i];
                tex.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0, false);
                byte[] png = tex.EncodeToPNG();
                string fileName = $"{stem}{variant}_{rt.height}.png";
                using var file = File.Open(Path.Combine(_out, fileName), FileMode.CreateNew, FileAccess.Write);
                file.Write(png, 0, png.Length);
                if (!_red) return;
                if (_control != null)
                {
                    var world = Digest(System.Text.Encoding.UTF8.GetBytes(_submittedState));
                    bool marker = _cue.gameObject.activeSelf;
                    float width = marker ? _cue.Find("TetherCore").localScale.y : 0;
                    Vector3 arrow = marker ? _cue.Find("Arrow0Core").localPosition : Vector3.zero;
                    var mask = _ghostMask ?? new string(',', 15);
                    string source = _ghostMask == null ? "" : _commitSource.name;
                    _controls.WriteLine(FormattableString.Invariant(
                        $"{stem},{rt.width},{rt.height},{fileName},{Digest(png)},{_cueOrder},{_seen.name},{_control},{world},{_ghostAge},{marker},{_blinkTarget.x:R},{_blinkTarget.y:R},{_cleaveDir},{width:R},{arrow.x:R},{arrow.y:R},{source},{mask}"));
                    return;
                }
                string extra = "";
                if (_blinkOnly)
                {
                    var pose = _ctx.PreviewPose;
                    bool mirrored = _seen == _reverseTell[0] || _seen == _reverseTell[1];
                    Assert.AreEqual(variant == "_new" && _seenFlip != (pose.Facing < 0), mirrored);
                    extra = $",{pose.Beat},{pose.Chimed},{pose.Facing},{mirrored},{Digest(png)}";
                }
                else if (_polishedDive != null)
                {
                    var lo = _cam.WorldToViewportPoint(_hero.bounds.min);
                    var hi = _cam.WorldToViewportPoint(_hero.bounds.max);
                    extra = FormattableString.Invariant(
                        $",{_boss.ActiveState.GetType().Name},{_hero.sprite?.name},{Matrix(_hero.transform.localToWorldMatrix)},{_hero.flipX},{_hero.enabled},{lo.x:R},{lo.y:R},{hi.x:R},{hi.y:R},{_hero.forceRenderingOff},{_body.forceRenderingOff},{Digest(png)}");
                }
                _pairs.WriteLine($"{stem},{variant.TrimStart('_')},{rt.width},{rt.height},{fileName},{_seen.name},{_cueOrder},{_submittedState}{extra}");
            }

            // Independent subtraction controls only, after the strict pair. No ghost sprite substitution.
            private void CaptureControl(int i, string stem, string role, SpriteRenderer ghost = null)
            {
                var mask = _ghostMask;
                var frozen = _submittedState;
                int primaryOrder = _cueOrder;
                if (ghost != null) Assert.IsFalse(ghost.forceRenderingOff);
                try
                {
                    _control = role;
                    if (ghost != null) ghost.forceRenderingOff = true;
                    else foreach (var g in _glyphs) g.forceRenderingOff = true;
                    RenderView(i, stem, "_" + role);
                    Assert.AreEqual(frozen, _submittedState);
                    Assert.AreEqual(mask, _ghostMask);
                }
                finally
                {
                    if (ghost != null) ghost.forceRenderingOff = false;
                    else foreach (var g in _glyphs) g.forceRenderingOff = false;
                    _control = null;
                    _cueOrder = primaryOrder;
                }
            }

            // First submit unmodified gameplay, then the approved and polished keys. No simulation steps
            // between views. Subtraction controls follow the clean views and cannot leak into the next shot.
            private void CaptureDiveViews(int i, string stem, Sprite approved)
            {
                Sprite original = _body.sprite, hero = _hero.sprite;
                var material = _body.sharedMaterial;
                bool idle = _boss.ActiveState is P2ActionSelectState;
                Assert.AreEqual(idle, approved == null);
                var polished = idle ? null : _polishedDive[Array.IndexOf(_dive, approved)];
                Assert.IsFalse(_body.forceRenderingOff || _hero.forceRenderingOff);
                RenderTexture.active = _targets[i];
                Canvas.ForceUpdateCanvases();
                RenderView(i, stem, idle ? "_idle" : "_old");
                string frozen = _submittedState;
                int originalOrder = _cueOrder;
                if (_boxOrder > 0) Assert.Greater(originalOrder, _boxOrder);

                void View(string suffix, Sprite actor)
                {
                    _body.sprite = actor;
                    RenderView(i, stem, suffix);
                    Assert.AreEqual(frozen, _submittedState, "Dive world changed within a matched set.");
                    Assert.AreSame(material, _body.sharedMaterial);
                    Assert.AreSame(hero, _hero.sprite);
                }

                try
                {
                    if (!idle)
                    {
                        View("_new", approved);
                        View("_polished", polished);
                        Assert.Greater(_cueOrder, originalOrder);
                    }
                    int primary = _cueOrder;
                    _hero.forceRenderingOff = true;
                    View(idle ? "_idle_hero_off" : "_old_hero_off", original);
                    if (!idle)
                    {
                        View("_new_hero_off", approved);
                        View("_polished_hero_off", polished);
                    }
                    _body.forceRenderingOff = true;
                    View("_no_body_hero_off", original);
                    _hero.forceRenderingOff = false;
                    View("_no_body", original);
                    _cueOrder = primary;
                }
                finally
                {
                    _body.sprite = original;
                    _body.forceRenderingOff = _hero.forceRenderingOff = false;
                }
            }

            private void CapturePair(string stem, Sprite replacement = null)
            {
                var original = _body.sprite;
                var previous = _cam.targetTexture;
                var active = RenderTexture.active;
                try
                {
                    for (int i = 0; i < _targets.Length; i++)
                    {
                        var rt = _targets[i];
                        _cam.targetTexture = rt;
                        if (!_red)
                        {
                            RenderView(i, stem, "");
                            continue;
                        }
                        if (_polishedDive != null)
                        {
                            CaptureDiveViews(i, stem, replacement);
                            continue;
                        }
                        Assert.IsNotNull(replacement);
                        RenderTexture.active = rt;
                        Canvas.ForceUpdateCanvases();
                        RenderView(i, stem, "_old");
                        var frozen = _submittedState;
                        var primaryMask = _ghostMask;
                        var material = _body.sharedMaterial;
                        int oldOrder = _cueOrder;
                        _body.sprite = replacement; // sole A/B intervention; no tick, flip, material or cue change
                        RenderView(i, stem, "_new");
                        Assert.AreEqual(frozen, _submittedState, "Scene changed between red submissions.");
                        Assert.AreEqual(primaryMask, _ghostMask, "Primary pair afterimages changed.");
                        if (_blinkOnly && _cue.gameObject.activeSelf)
                            CaptureControl(i, stem, "cue_off_new");
                        Assert.AreSame(material, _body.sharedMaterial);
                        _body.sprite = original;
                        if (_blinkOnly)
                        {
                            if (_cue.gameObject.activeSelf) CaptureControl(i, stem, "cue_off");
                            if (_ctx.Pools.ActiveAfterimageCount == 1)
                                CaptureControl(i, stem, "entry_off", _entry.SpriteRenderer);
                            if (primaryMask != null)
                            {
                                CaptureControl(i, stem, "departure_off", _departure.SpriteRenderer);
                                CaptureControl(i, stem, "arrival_off", _arrival.SpriteRenderer);
                                Assert.AreEqual(primaryMask, GhostMask());
                            }
                        }
                        Assert.Greater(_cueOrder, oldOrder);
                        if (_boxOrder > 0) Assert.Greater(oldOrder, _boxOrder);
                    }
                }
                finally
                {
                    if (_red) _body.sprite = original;
                    _cam.targetTexture = previous;
                    RenderTexture.active = active;
                }
            }

            private static string Digest(byte[] bytes)
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            }

            // The second wind-up announces the new side before the motor turns. Preserve the
            // Animator flip for A/B and reverse only this pose's texels, once, in a temporary copy.
            private Sprite ReverseBlinkTell(Sprite key, int index)
            {
                Assert.That(index, Is.InRange(0, 1));
                if (_reverseTell[index] != null) return _reverseTell[index];
                var src = key.texture;
                int left = (int)key.rect.x, width = (int)key.rect.width;
                var pixels = src.GetPixels32();
                for (int y = 0; y < src.height; y++)
                    Array.Reverse(pixels, y * src.width + left, width);
                var tex = Own(new Texture2D(src.width, src.height, TextureFormat.RGBA32, false));
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                var actual = tex.GetPixels32();
                var original = src.GetPixels32();
                for (int y = 0; y < src.height; y++)
                {
                    int row = y * src.width + left;
                    for (int x = 0; x < width; x++)
                        if (!actual[row + x].Equals(original[row + width - 1 - x]))
                            Assert.Fail($"Mirror mismatch at ({x},{y}) in {key.name}");
                }
                var value = Own(Sprite.Create(tex, key.rect, new Vector2(.5f, 0f), key.pixelsPerUnit, 0, SpriteMeshType.FullRect));
                value.name = key.name + "_mirror";
                Assert.AreEqual(key.pivot, value.pivot);
                UnityEngine.Debug.Log($"T09 RED Blink atlas {value.name} RGBA32-bottom-up SHA256 {Digest(tex.GetRawTextureData())}");
                return _reverseTell[index] = value;
            }

            private void RedBlinkSample(DeathPhase2Stage stage, int tick, string shot, object phase,
                P2PreviewPose pose, Sprite key)
            {
                bool doubleStrike = stage == DeathPhase2Stage.Stage2B;
                bool second = doubleStrike && tick >= 60;
                int t = second ? tick - 60 : tick;
                int release = second ? 21 : 32; // ceil(.34 / Dt), ceil(.52 / Dt)
                int recovery = release + 5; // .08 s active, stepped at 60 Hz
                var expected = t < release - 6 ? P2PreviewKey.Tell : t < release ? P2PreviewKey.Commit :
                    t < recovery ? P2PreviewKey.Active : P2PreviewKey.Recover;
                float remaining = t < release ? (second ? .34f : .52f) - t * Dt :
                    t < recovery ? .08f - (t - release) * Dt :
                    (second ? .68f : doubleStrike ? .38f : .55f) - (t - recovery) * Dt;
                Assert.AreEqual(expected, pose.Key);
                Assert.AreEqual(second ? 2 : 1, pose.Beat);
                Assert.AreEqual(second || tick >= 18, pose.Chimed);
                Assert.AreEqual(remaining, pose.Remaining, .0001f);
                Assert.AreEqual((second ? 1 : 0) + (t >= release ? 1 : 0), _attempts);
                Vector2 pos = _ctx.CenterPosition, hero = _ctx.HeroFootPosition;
                int sign = doubleStrike ? -1 : 1;
                Assert.AreEqual(sign * (tick < 12 ? 1.5f : doubleStrike && tick >= 47 ? -1.25f : .6f), hero.x, .0001f);
                if (t == 0)
                {
                    // Independently latch from the live hero only at each new tell. A movement
                    // during Tell 1 must not retarget; a movement in Breath must feed Tell 2.
                    var center = _ctx.HeroCenterPosition;
                    int facing = _ctx.HeroFacingDirection;
                    Assert.AreEqual(sign, facing);
                    _blinkOrigin = pos;
                    _blinkTarget = new Vector2(
                        Mathf.Clamp(center.x + (second ? 2.2f : -2.2f) * facing, _ctx.ArenaLeftX + 1.2f, _ctx.ArenaRightX - 1.2f),
                        Mathf.Clamp(center.y + .8f, _ctx.FloorY + 1.8f, _ctx.FloorY + 6f));
                    _cleaveDir = center.x >= _blinkTarget.x ? 1 : -1;
                    if (second) Assert.AreNotEqual(_blinkOrigin, _blinkTarget);
                }
                Assert.AreEqual(_cleaveDir, pose.Facing);
                Assert.Less(Vector2.Distance(_blinkTarget, pose.Target), .0001f);
                Assert.Less(Vector2.Distance(t < release ? _blinkOrigin : _blinkTarget, pos), .0001f);
                if (_boxOrder != 0)
                {
                    // PerformBlinkAndCleave raises the box after snapping but before setting the
                    // Cleave phase. The callback sees Commit; the same post-Tick render must be Active.
                    Assert.AreEqual(release, t);
                    Assert.AreEqual(P2PreviewKey.Commit, _keyAtBox);
                    Assert.AreEqual(P2PreviewKey.Active, pose.Key);
                    Assert.AreEqual(_blinkTarget.x + _cleaveDir * 1.1f, _box.x, .0001f);
                    Assert.AreEqual(_blinkTarget.y - .1f, _box.y, .0001f);
                    Assert.AreEqual(4.2f, _size.x, .0001f);
                    Assert.AreEqual(second ? 2.6f : 2.4f, _size.y, .0001f);
                    Assert.AreEqual(24, _damage);
                    Assert.IsNotEmpty(shot);
                }

                var old = _body.sprite;
                bool flip = _body.flipX, mirrored = flip != (_cleaveDir < 0);
                Assert.AreEqual(second && t < release, mirrored);
                if (mirrored) key = ReverseBlinkTell(key, (int)pose.Key - 1);
                AssertMarker(pose);
                _ghostAge = t >= release ? t - release : t;
                int count = !second && t < 14 ? 1 : t >= release && _ghostAge < 14 ? 2 : 0;
                Assert.AreEqual(count, _ctx.Pools.ActiveAfterimageCount, $"Unexpected ghost count at tick {tick}.");
                if (count == 1)
                {
                    if (t == 0)
                    {
                        _entry = _ctx.Pools.ActiveAfterimages[0];
                        _sourceAnchor = _body.transform.position;
                    }
                    Assert.AreSame(_entry, _ctx.Pools.ActiveAfterimages[0]);
                    Assert.Less(Vector3.Distance(_entry.SpriteRenderer.transform.position, _sourceAnchor), .0001f);
                    Assert.AreEqual(.10f * (1f - t * Dt / .22f), _entry.CurrentTint.a, .0001f);
                }
                if (!second && t == 14) AssertReturned(_entry);
                if (count == 2) GhostMask();
                if (t == release + 14)
                {
                    AssertReturned(_departure);
                    AssertReturned(_arrival);
                    _checkedFades++;
                }
                if (pose.Key == P2PreviewKey.Commit)
                {
                    Assert.Less(Vector2.Distance(_boss.transform.position, _blinkOrigin), .0001f);
                    (_commitSource, _sourceAnchor, _departureFlip) = (old, _body.transform.position, flip);
                }
                if (shot.Length > 0)
                {
                    _ctx.CameraFollow.SnapToTarget();
                    FrameCameraAndParallax(_cam, _layers, _cam.transform.position, _cam.orthographicSize);
                    SyncContactShadows(_shadows, tick * Dt);
                    CapturePair(shot, key);
                    Assert.AreSame(old, _body.sprite);
                    Assert.AreEqual(flip, _body.flipX);
                }
                string images = shot.Length > 0
                    ? $"{shot}_old_720.png,{shot}_old_480.png,{shot}_new_720.png,{shot}_new_480.png" : ",,,";
                float norm = _ctx.Animator.Animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                var pool = _ctx.Pools;
                _trace.WriteLine(FormattableString.Invariant(
                    $"60,{stage},BlinkReap,{tick},{tick * Dt:F6},{phase},{pose.Remaining:F6},{pose.Key},{pos.x:F4},{pos.y:F4},{hero.x:F4},{hero.y:F4},{pose.Target.x:F4},{pose.Target.y:F4},{pose.Facing},{old.name},{flip},{key.name},{norm:F6},{(_boxOrder > 0 ? 1 : 0)},{_attempts},{_keyAtBox},{_boxOrder},{_cueOrder},{_box.x:F4},{_box.y:F4},{_size.x:F4},{_size.y:F4},{_damage},{pool.ActiveEclipseBladeCount},{pool.ActiveLightningPillarCount},{shot},{images},{pose.Beat},{pose.Chimed},{_ctx.HeroFacingDirection},{mirrored},{pool.ActiveAfterimageCount}"));
            }

            private void RedDiveSample(DeathPhase2Stage stage, int tick, string shot, object phase,
                P2PreviewPose pose, Sprite key)
            {
                var pool = _ctx.Pools;
                var old = _body.sprite;
                bool flip = _body.flipX;
                Vector2 pos = _ctx.CenterPosition, hero = _ctx.HeroFootPosition;
                int sign = stage == DeathPhase2Stage.Stage2A ? 1 : -1;
                Assert.AreEqual(sign, pose.Facing);
                Assert.AreEqual(sign < 0, flip);
                Assert.AreEqual(sign * (tick < 12 ? 1.5f : .6f), pose.Target.x, .0001f);
                Assert.AreEqual(_ctx.FloorY + 2.1875f, pose.Target.y, .0001f);
                if (_attempts == 0)
                {
                    Assert.AreEqual(0, pool.ActiveEclipseBladeCount);
                    Assert.AreEqual(0, pool.ActiveLightningPillarCount);
                }
                if (_boxOrder != 0)
                {
                    Assert.AreEqual(P2PreviewKey.Active, pose.Key);
                    Assert.AreEqual(pose.Target.x, _box.x, .0001f);
                    Assert.AreEqual(_ctx.FloorY + 1.3f, _box.y, .0001f);
                    Assert.AreEqual(new Vector2(3f, 2.6f), _size);
                    Assert.AreEqual(_ctx.FloorY, _ctx.FootY, .0001f);
                    Assert.AreEqual(28, _damage);
                    Assert.AreEqual(2, pool.ActiveEclipseBladeCount);
                    Assert.AreEqual(stage == DeathPhase2Stage.Stage2B ? 2 : 0, pool.ActiveLightningPillarCount);
                    Assert.IsNotEmpty(shot);
                }

                if (shot.Length > 0)
                {
                    _ctx.CameraFollow.SnapToTarget();
                    var p = _cam.transform.position;
                    var ortho = _cam.orthographicSize;
                    FrameCameraAndParallax(_cam, _layers, p, ortho);
                    SyncContactShadows(_shadows, tick * Dt);
                    CapturePair(shot, key);
                    // Elevated OLD art can exceed the live viewport; retain it plus a labeled wider diagnostic.
                    if (_polishedDive == null && pos.y > _ctx.FloorY + 6f)
                    {
                        int mainOrder = _cueOrder;
                        try
                        {
                            _cam.orthographicSize = 10.5f;
                            CapturePair(shot + "_wide", key);
                        }
                        finally
                        {
                            _cam.orthographicSize = ortho;
                            _cueOrder = mainOrder;
                        }
                    }
                    Assert.AreSame(old, _body.sprite);
                    Assert.AreEqual(flip, _body.flipX);
                }
                string images = shot.Length > 0
                    ? $"{shot}_old_720.png,{shot}_old_480.png,{shot}_new_720.png,{shot}_new_480.png" : ",,,";
                float norm = _ctx.Animator.Animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                _trace.WriteLine(FormattableString.Invariant(
                    $"60,{stage},GuillotineDive,{tick},{tick * Dt:F6},{phase},{pose.Remaining:F6},{pose.Key},{pos.x:F4},{pos.y:F4},{hero.x:F4},{hero.y:F4},{pose.Target.x:F4},{pose.Target.y:F4},{pose.Facing},{old.name},{flip},{key.name},{norm:F6},{(_boxOrder > 0 ? 1 : 0)},{_attempts},{_keyAtBox},{_boxOrder},{_cueOrder},{_box.x:F4},{_box.y:F4},{_size.x:F4},{_size.y:F4},{_damage},{pool.ActiveEclipseBladeCount},{pool.ActiveLightningPillarCount},{shot},{images}"));
            }

            private void CaptureFollow(string shot)
            {
                _ctx.CameraFollow.SnapToTarget();
                Vector3 p = _cam.transform.position;
                UnityEngine.Debug.Log($"T09 {shot} follow-HUD camera={p:F3} ortho={_cam.orthographicSize:F3}");
                CapturePlayModeFrameWithOverlays(_cam, _ctx.CameraFollow, _layers, _shadows, 0f, p,
                    _cam.orthographicSize, Path.Combine(_out, shot + "_follow_hud_720.png"));
                FrameCameraAndParallax(_cam, _layers, new Vector3(0f, 4.4f, -10f), 7f);
            }

            private void AssertReturned(EclipseAfterimageEntity ghost)
            {
                Assert.IsFalse(ghost.IsActiveInPool || ghost.SpriteRenderer.enabled);
                ghost.SpriteRenderer.GetPropertyBlock(_properties);
                Assert.IsFalse(_properties.HasProperty(Shader.PropertyToID("_EmissionColor")));
                Assert.IsFalse(ghost.SpriteRenderer.forceRenderingOff);
            }

            public void CheckBlinkLifecycle()
            {
                int attempts = _attempts;
                void StartTell()
                {
                    Assert.IsTrue(_boss.TryDispatchActionState(DeathPhase2Action.BlinkReap));
                    Assert.IsTrue(_cue.gameObject.activeInHierarchy);
                    Assert.AreEqual(1, _ctx.Pools.ActiveAfterimageCount);
                }
                void Cleared()
                {
                    Assert.IsFalse(_cue.gameObject.activeSelf);
                    Assert.AreEqual(0, _ctx.Pools.ActiveAfterimageCount);
                    Assert.AreEqual(attempts, _attempts);
                }

                StartTell();
                var entry = _ctx.Pools.ActiveAfterimages[0];
                var anchor = entry.transform.position;
                var material = entry.SpriteRenderer.sharedMaterial;
                _ctx.Motor.SnapTo(_ctx.CenterPosition + Vector2.right * .5f);
                _boss.FixedTick(Dt);
                _boss.Tick(Dt);
                Assert.Greater(Vector3.Distance(_body.transform.position, anchor), .4f);
                Assert.Less(Vector3.Distance(entry.transform.position, anchor), .0001f);
                Assert.Less(Vector2.Distance(_ctx.PreviewPose.Target, _cue.position), .0001f);
                Assert.IsTrue(_boss.enabled);
                try
                {
                    _boss.enabled = false;
                    Cleared();
                    AssertReturned(entry);
                }
                finally { _boss.enabled = true; }

                // Re-rent precisely the same object through Lance's normal activation API.
                var lance = _ctx.Pools.RentAfterimage();
                Assert.AreSame(entry, lance);
                var tint = new Color(.96f, .62f, 0f, .72f);
                lance.Activate(_ctx.CenterPosition, _body.sprite, false, tint, .22f);
                lance.Tick(.11f);
                Assert.AreEqual(.36f, lance.CurrentTint.a, .0001f);
                Assert.AreSame(material, lance.SpriteRenderer.sharedMaterial);
                Assert.AreEqual(Color.white, lance.SpriteRenderer.color);
                Assert.Less(Vector2.Distance(lance.transform.position, _ctx.CenterPosition), .0001f);
                lance.SpriteRenderer.GetPropertyBlock(_properties);
                Assert.IsFalse(_properties.HasProperty(Shader.PropertyToID("_EmissionColor")));
                Assert.AreEqual(.36f, _properties.GetColor("_Color").a, .0001f);
                lance.Tick(.12f);
                AssertReturned(lance);
                Cleared();

                Assert.IsTrue(_boss.TryDispatchActionState(DeathPhase2Action.VoltaicLance));
                StartTell();
                Assert.Greater(_boss.TryApplyStun(1f, isAirStomp: true), 0f);
                Cleared();
                StartTell();
                Assert.IsTrue(_boss.TryDispatchActionState(DeathPhase2Action.VoltaicLance));
                Cleared();
                StartTell();
                Assert.IsTrue(_boss.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, _ctx.Player.gameObject)));
                Assert.IsTrue(_boss.IsPhaseCompleted);
                Cleared();
                UnityEngine.Debug.Log("T09 Blink lifecycle PASS: parent move/disable/Lance API reuse/stun/action switch/lethal; no extra attempts.");
            }

            public void Run(DeathPhase2Stage stage, DeathPhase2Action action)
            {
                int sign = stage == DeathPhase2Stage.Stage2A ? 1 : -1;
                bool dive = action == DeathPhase2Action.GuillotineDive;
                if (_red) Assert.AreEqual(_blinkOnly ? DeathPhase2Action.BlinkReap : DeathPhase2Action.GuillotineDive, action);
                int releases = !dive && stage == DeathPhase2Stage.Stage2B ? 2 : 1;
                var bridge = _ctx.Animator;
                var animator = bridge.Animator;
                var keys = dive ? _dive : _blink;
                _ctx.Pools.ReturnAllToPool();
                _ctx.ApplyStageVisuals(stage);
                _ctx.Player.TeleportTo(new Vector2(sign * 1.5f, _ctx.FloorY), sign);
                _ctx.Motor.SnapTo(new Vector2(-sign * 3.5f, _ctx.FloorY + 4.2f));
                _ctx.Motor.SetFacing(sign);
                Physics2D.SyncTransforms();
                _boss.FixedTick(Dt);
                animator.Update(0f);
                _attempts = _checkedFades = 0;
                Assert.IsTrue(_boss.TryDispatchActionState(action));
                Assert.AreEqual(stage == DeathPhase2Stage.Stage2A ? 1.15f : 1.32f, animator.speed, .001f);
                var fsm = _boss.ActiveState;
                var phase = fsm.GetType().GetField("_phase",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(phase);
                if (_red) _boss.Tick(0f); // sync motor facing through the real bridge before the initial matched shot
                else FrameCameraAndParallax(_cam, _layers, new Vector3(0f, 4.4f, -10f), 7f);
                var material = _body.sharedMaterial;
                P2PreviewPose prior = default;
                int keyMask = 0;
                for (int tick = 0; tick < 180; tick++)
                {
                    int before = _attempts;
                    _box = _size = default;
                    _damage = _boxOrder = _cueOrder = 0;
                    _keyAtBox = P2PreviewKey.None;
                    if (tick == 12 || (tick == 47 && releases == 2))
                    {
                        _ctx.Player.TeleportTo(new Vector2(sign * (tick == 12 ? 0.6f : -1.25f), _ctx.FloorY), sign);
                        Physics2D.SyncTransforms();
                    }
                    if (tick > 0)
                    {
                        _boss.Tick(Dt);
                        _boss.FixedTick(Dt);
                    }
                    animator.Update(tick == 0 ? 0f : Dt);
                    var pose = _ctx.PreviewPose;
                    if (_boss.ActiveState != fsm)
                    {
                        Assert.AreEqual(P2PreviewKey.None, pose.Key);
                        Assert.IsInstanceOf<P2ActionSelectState>(_boss.ActiveState);
                        Assert.IsTrue(_body.sprite.name.StartsWith("spr_bossdeath_p2_idle_"));
                        if (_blinkOnly) Assert.AreEqual(releases == 2 ? 127 : 70, tick, "Unexpected return-to-idle tick.");
                        if (_polishedDive != null)
                        {
                            Assert.AreEqual(stage == DeathPhase2Stage.Stage2A ? 87 : 78, tick);
                            Assert.AreEqual(P2PreviewKey.Recover, prior.Key);
                            Assert.AreEqual(0, _boxOrder);
                            _ctx.CameraFollow.SnapToTarget();
                            FrameCameraAndParallax(_cam, _layers, _cam.transform.position, _cam.orthographicSize);
                            SyncContactShadows(_shadows, tick * Dt);
                            CapturePair($"{stage}_{action}_{tick:D3}_idle");
                            Assert.AreSame(material, _body.sharedMaterial);
                        }
                        break;
                    }

                    Assert.AreNotEqual(P2PreviewKey.None, pose.Key);
                    Assert.AreEqual(pose.Key == P2PreviewKey.Active && prior.Key != P2PreviewKey.Active ? 1 : 0,
                        _attempts - before, "The first active key must coincide with the real box attempt.");
                    Assert.IsTrue(_body.enabled && _body.gameObject.activeInHierarchy);
                    var old = _body.sprite;
                    bool flip = _body.flipX;
                    StringAssert.StartsWith(dive ? "spr_bossdeath_p2_dive_" : "spr_bossdeath_p2_blinkreap_", old.name);
                    int index = (int)pose.Key - 1;
                    keyMask |= 1 << ((pose.Beat - 1) * 4 + index);
                    bool apex = dive && tick == 36;
                    bool capture = prior.Key != pose.Key || prior.Chimed != pose.Chimed || tick == 12 ||
                        (dive && (tick == 23 || apex)) || (!dive && pose.Beat == 2 && tick == 70);
                    if (_red && dive && pose.Key == P2PreviewKey.Commit && _ctx.Motor.HasArrived) capture = true;
                    if (_polishedDive != null && tick == (stage == DeathPhase2Stage.Stage2A ? 86 : 77)) capture = true;
                    if (_diveRevision == "rev02" && (tick is 45 or 46 or 47)) capture = true;
                    if (_blinkOnly && (tick is 14 or 31 or 45 or 46 or 47 or 80 or 94 or 95 or 100)) capture = true;
                    string shot = capture ? $"{stage}_{action}_{tick:D3}" : "";
                    if (_red)
                    {
                        if (_blinkOnly) RedBlinkSample(stage, tick, shot, phase.GetValue(fsm), pose, keys[index]);
                        else RedDiveSample(stage, tick, shot, phase.GetValue(fsm), pose, keys[index]);
                        Assert.AreSame(material, _body.sharedMaterial);
                        prior = pose;
                        continue;
                    }
                    if (capture)
                    {
                        SyncContactShadows(_shadows, tick * Dt);
                        CapturePair(shot + "_old");
                    }

                    bool show = pose.Key == P2PreviewKey.Tell || (!dive && pose.Key == P2PreviewKey.Commit);
                    Vector2 cue = dive ? new Vector2(pose.Target.x, _ctx.FloorY) : pose.Target;
                    try
                    {
                        // Presentation only; never leave gray art in Animator history, pooled effects or the next action.
                        _body.sprite = keys[index];
                        _body.flipX = pose.Facing < 0;
                        if (capture)
                        {
                            foreach (var r in _decor) r.forceRenderingOff = true;
                            foreach (var r in _hazards) r.forceRenderingOff = true;
                            _body.sprite = (dive ? _diveBlind : _blinkBlind)[index];
                            CapturePair(shot + "_body");
                            _body.sprite = keys[index];
                            foreach (var r in _hazards) r.forceRenderingOff = false;
                            if (show)
                            {
                                Vector3 viewport = _cam.WorldToViewportPoint(cue);
                                Assert.IsTrue(viewport.z > 0 && viewport.x > 0 && viewport.x < 1 &&
                                    viewport.y > 0 && viewport.y < 1, "Cue is outside the camera.");
                                DrawMarker(dive, cue, pose.Facing, pose.Key == P2PreviewKey.Commit);
                            }
                            CapturePair(shot + "_cue");
                            if (_boxOrder > 0) Assert.Greater(_cueOrder, _boxOrder);
                            if (apex)
                            {
                                int order = _cueOrder;
                                CaptureFollow(shot);
                                _cueOrder = order;
                            }
                        }
                        string images = capture
                            ? $"{shot}_old_720.png,{shot}_old_480.png,{shot}_body_720.png,{shot}_body_480.png,{shot}_cue_720.png,{shot}_cue_480.png"
                            : ",,,,,";
                        Vector2 pos = _ctx.CenterPosition, hero = _ctx.HeroFootPosition;
                        var pool = _ctx.Pools;
                        string marker = !show ? "off" : dive ? "plumb" : "flank";
                        _trace.WriteLine(FormattableString.Invariant(
                            $"60,{stage},{action},{tick},{tick * Dt:F6},{phase.GetValue(fsm)},{pose.Remaining:F6},{pose.Beat},{pose.Key},{pose.Chimed},{pos.x:F4},{pos.y:F4},{hero.x:F4},{hero.y:F4},{pose.Target.x:F4},{pose.Target.y:F4},{pose.Facing},{old.name},{flip},{animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F6},{bridge.CurrentFrameIndex},{_body.sprite.name},{_body.flipX},{marker},{(show ? cue.x : 0f):F4},{(show ? cue.y : 0f):F4},{_attempts - before},{_attempts},{_keyAtBox},{_boxOrder},{_cueOrder},{_box.x:F4},{_box.y:F4},{_size.x:F4},{_size.y:F4},{_damage},{pool.ActiveEclipseBladeCount},{pool.ActiveLightningPillarCount},{pool.ActiveAfterimageCount},{shot},{images}"));
                    }
                    finally
                    {
                        _body.sprite = old;
                        _body.flipX = flip;
                        if (capture)
                        {
                            foreach (var r in _decor) r.forceRenderingOff = false;
                            foreach (var r in _hazards) r.forceRenderingOff = false;
                            foreach (var r in _marks) r.enabled = false;
                        }
                    }
                    Assert.AreSame(old, _body.sprite);
                    Assert.AreEqual(flip, _body.flipX);
                    Assert.AreSame(material, _body.sharedMaterial);
                    prior = pose;
                }
                _trace.Flush();
                Assert.IsInstanceOf<P2ActionSelectState>(_boss.ActiveState);
                Assert.AreEqual(releases, _attempts);
                if (_blinkOnly)
                {
                    Assert.AreEqual(releases, _checkedFades);
                    Assert.IsFalse(_cue.gameObject.activeSelf);
                    Assert.AreEqual(0, _ctx.Pools.ActiveAfterimageCount);
                }
                Assert.AreEqual(releases == 2 ? 255 : 15, keyMask, "Missing a key/beat.");
            }
        }
#endif

        private static IEnumerator LoadDeathArenaIntoPhase2Combat(
            Action<Camera, CameraFollow2D, PlayerController, PlayerInputReader, BossEncounterController, DeathBossController, DeathPhase2Controller, DeathArenaBounds, ParallaxLayer2D[], BossArenaContactShadow[]> onReady)
        {
            RunSession.ClearContinuation();
            yield return FlushGpuAndManagedMemory();
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate();

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D camFollow = cam != null ? cam.GetComponent<CameraFollow2D>() : null;
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            PlayerInputReader input = player != null ? player.GetComponent<PlayerInputReader>() : null;
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            DeathBossController phase1 = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathPhase2Controller phase2 = UnityEngine.Object.FindAnyObjectByType<DeathPhase2Controller>(FindObjectsInactive.Include);
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            ParallaxLayer2D[] layers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);
            BossArenaContactShadow[] shadows = UnityEngine.Object.FindObjectsByType<BossArenaContactShadow>(FindObjectsInactive.Include);

            Assert.IsNotNull(cam);
            Assert.IsNotNull(player);
            Assert.IsNotNull(input);
            Assert.IsNotNull(encounter);
            Assert.IsNotNull(phase1);
            Assert.IsNotNull(phase2);
            Assert.IsNotNull(bounds);

            try
            {
                PlacePlayerGrounded(player, new Vector3(-4.0f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();
                encounter.StartEncounter();
                yield return null;

                Assert.IsTrue(phase1.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                input.SetSkipHeldForTests(true);
                float p1Deadline = Time.realtimeSinceStartup + 12f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < p1Deadline)
                {
                    yield return null;
                }

                Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);

                PlacePlayerGrounded(player, new Vector3(12.2f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();
                float p2Deadline = Time.realtimeSinceStartup + 15f;
                while (!phase2.IsCombatActive && Time.realtimeSinceStartup < p2Deadline)
                {
                    yield return null;
                }
            }
            finally
            {
                input.SetSkipHeldForTests(false);
            }

            Assert.IsTrue(phase2.IsCombatActive, "Expected Phase 2 combat active after skipped Sequence E.");
            Assert.AreEqual(BossEncounterState.Fighting, encounter.State);
            yield return FlushGpuAndManagedMemory();
            onReady(cam, camFollow, player, input, encounter, phase1, phase2, bounds, layers, shadows);
        }

        private static string ResolvePilotOutputDir(string defaultSubfolder)
        {
            string overrideDir = Environment.GetEnvironmentVariable("P2_PILOT_OUT_DIR");
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = string.IsNullOrWhiteSpace(overrideDir)
                ? Path.Combine(projectRoot, "Logs", "phase2-vfx-pilots", defaultSubfolder)
                : Path.GetFullPath(overrideDir);
            Directory.CreateDirectory(outDir);
            return outDir;
        }

        private static void StepPhase2Deterministic(DeathPhase2Controller phase2, float dt)
        {
            phase2.Tick(dt);
            phase2.FixedTick(dt);
            phase2.Context.Animator?.Animator?.Update(dt);
        }

        [UnityTest, Explicit("Wave C Pilot 1: Cross-Rend outbound + Stage 2B return cue/ribbon at 480p & 720p + 1x strip.")]
        public IEnumerator DeathArena_Phase2Pilot1_CrossRendVfxCapture()
        {
            Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "GPU PlayMode pilot must not run with -nographics.");

            Camera cam = null;
            CameraFollow2D camFollow = null;
            PlayerController player = null;
            DeathPhase2Controller phase2 = null;
            DeathArenaBounds bounds = null;
            ParallaxLayer2D[] layers = null;
            BossArenaContactShadow[] shadows = null;

            yield return LoadDeathArenaIntoPhase2Combat((c, cf, p, _, _, _, p2, b, l, s) =>
            {
                cam = c;
                camFollow = cf;
                player = p;
                phase2 = p2;
                bounds = b;
                layers = l;
                shadows = s;
            });

            string outDir = ResolvePilotOutputDir("pilot1-crossrend");
            const float dt = 1f / 60f;
            bool prevAuto = phase2.AutoStepInUnityLifecycle;
            phase2.AutoStepInUnityLifecycle = false;
            var shots480 = new List<string>();
            var shots720 = new List<string>();

            try
            {
                var ctx = phase2.Context;
                player.Health.DamageFilter = _ => false;

                // --- Stage 2A outbound Cross-Rend (muzzle + mid-flight) ---
                ctx.Pools.ReturnAllToPool();
                ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2A);
                PlacePlayerGrounded(player, new Vector3(4.5f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(-4.5f, bounds.FloorY + 3.9f));
                ctx.Motor.SetFacing(1);
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.CrossRend));
                for (int step = 1; step <= 54; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (step == 42)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0.5f, 4.2f, -10f), 7.0f, outDir, "01_s2a_outbound_muzzle", shots480, shots720);
                    }
                    else if (step == 52)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(2.0f, 4.2f, -10f), 7.0f, outDir, "02_s2a_outbound_flight", shots480, shots720);
                    }
                }

                yield return FlushGpuAndManagedMemory();

                // --- Stage 2B wall-impact flare, return wire cue, and active inward return ribbon ---
                ctx.Pools.ReturnAllToPool();
                ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2B);
                float wallRight = ctx.ArenaRightX;
                PlacePlayerGrounded(player, new Vector3(wallRight - 2.0f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(wallRight - 9.0f, bounds.FloorY + 3.9f));
                ctx.Motor.SetFacing(1);
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.CrossRend));
                EclipseBladeProjectile levelBlade = null;
                int wallContactStep = -1;
                int returnBirthStep = -1;
                bool capturedWall = false;
                bool capturedCue = false;
                bool capturedReturn = false;

                for (int step = 1; step <= 135; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (step == 41)
                    {
                        foreach (var b in ctx.Pools.ActiveEclipseBlades)
                        {
                            if (Mathf.Abs(b.Velocity.y) < 0.001f)
                            {
                                levelBlade = b;
                                break;
                            }
                        }
                    }

                    if (wallContactStep < 0 && levelBlade != null && !levelBlade.IsActiveInPool)
                    {
                        wallContactStep = step;
                        if (!capturedWall)
                        {
                            capturedWall = true;
                            CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                                new Vector3(wallRight - 4.5f, 4.0f, -10f), 6.6f, outDir, "03_s2b_wall_impact_flare", shots480, shots720);
                        }
                    }

                    if (!capturedCue && wallContactStep > 0 && step == wallContactStep + 22)
                    {
                        capturedCue = true;
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(wallRight - 4.5f, 4.0f, -10f), 6.6f, outDir, "04_s2b_return_cue", shots480, shots720);
                    }

                    if (returnBirthStep < 0)
                    {
                        foreach (var b in ctx.Pools.ActiveEclipseBlades)
                        {
                            if (b.Velocity.x < -0.1f)
                            {
                                returnBirthStep = step;
                                break;
                            }
                        }
                    }

                    if (!capturedReturn && returnBirthStep > 0 && step == returnBirthStep + 4)
                    {
                        capturedReturn = true;
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(wallRight - 5.2f, 4.0f, -10f), 6.8f, outDir, "05_s2b_return_ribbon", shots480, shots720);
                    }
                }

                Assert.IsTrue(capturedWall, "Pilot 1 failed to observe Stage 2B wall impact.");
                Assert.IsTrue(capturedCue, "Pilot 1 failed to capture Stage 2B return cue.");
                Assert.IsTrue(capturedReturn, "Pilot 1 failed to capture Stage 2B return ribbon.");

                BuildHorizontalStripPng(shots480, Path.Combine(outDir, "pilot1_strip_480.png"), Pilot480Width, Pilot480Height);
                BuildHorizontalStripPng(shots720, Path.Combine(outDir, "pilot1_strip_720.png"), CaptureWidth, CaptureHeight);
            }
            finally
            {
                player.Health.DamageFilter = null;
                phase2.Context.Pools.ReturnAllToPool();
                phase2.AutoStepInUnityLifecycle = prevAuto;
            }
        }

        [UnityTest, Explicit("Wave C Pilot 2: Spire 2A/2B, Judgement Beats 1-3 + Overheat, Dive, Blink v02, Lance at 480p & 720p + 1x strips.")]
        public IEnumerator DeathArena_Phase2Pilot2_SpireUltCombatVfxCapture()
        {
            Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "GPU PlayMode pilot must not run with -nographics.");

            Camera cam = null;
            CameraFollow2D camFollow = null;
            PlayerController player = null;
            DeathPhase2Controller phase2 = null;
            DeathArenaBounds bounds = null;
            ParallaxLayer2D[] layers = null;
            BossArenaContactShadow[] shadows = null;

            yield return LoadDeathArenaIntoPhase2Combat((c, cf, p, _, _, _, p2, b, l, s) =>
            {
                cam = c;
                camFollow = cf;
                player = p;
                phase2 = p2;
                bounds = b;
                layers = l;
                shadows = s;
            });

            string outDir = ResolvePilotOutputDir("pilot2-spire-ult");
            const float dt = 1f / 60f;
            bool prevAuto = phase2.AutoStepInUnityLifecycle;
            phase2.AutoStepInUnityLifecycle = false;

            var spire480 = new List<string>();
            var spire720 = new List<string>();
            var ult480 = new List<string>();
            var ult720 = new List<string>();
            var skills480 = new List<string>();
            var skills720 = new List<string>();

            try
            {
                var ctx = phase2.Context;
                player.Health.DamageFilter = _ => false;

                // =========================================================================
                // PART A: Spire Stage 2A (bright) + Stage 2B (Wave A vs Wave B, dark beat, expiry & re-rent)
                // =========================================================================
                ctx.Pools.ReturnAllToPool();
                ctx.SetUltiDarknessAlpha(0f);
                ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2A);
                PlacePlayerGrounded(player, new Vector3(0.0f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(-1.5f, bounds.FloorY + 3.8f));
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.SpireLattice));
                for (int step = 1; step <= 70; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (step == 34)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.2f, outDir, "01_spire2a_telegraph", spire480, spire720);
                    }
                    else if (step == 49)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.2f, outDir, "02_spire2a_strike", spire480, spire720);
                    }
                }

                // Natural expiry check
                for (int step = 0; step < 30 && ctx.Pools.ActiveLightningPillarCount > 0; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                }
                Assert.AreEqual(0, ctx.Pools.ActiveLightningPillarCount, "Spire 2A pillars must expire cleanly.");

                // Stage 2B Wave A vs Wave B + dark arena beat
                ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2B);
                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.SpireLattice));
                for (int step = 1; step <= 98; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (step == 32)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.4f, outDir, "03_spire2b_waveA_waveB_telegraph", spire480, spire720);
                    }
                    else if (step == 49)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.4f, outDir, "04_spire2b_waveA_strike_waveB_lock", spire480, spire720);
                    }
                    else if (step == 76)
                    {
                        ctx.SetUltiDarknessAlpha(0.22f);
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.4f, outDir, "05_spire2b_dark_waveB_telegraph", spire480, spire720);
                        ctx.SetUltiDarknessAlpha(0f);
                    }
                    else if (step == 89)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.4f, outDir, "06_spire2b_waveB_strike", spire480, spire720);
                    }
                }

                // Force-return & re-rent clean state check
                ctx.Pools.ReturnAllToPool();
                Assert.AreEqual(0, ctx.Pools.ActiveLightningPillarCount);
                BuildHorizontalStripPng(spire480, Path.Combine(outDir, "pilot2_spire_strip_480.png"), Pilot480Width, Pilot480Height);
                BuildHorizontalStripPng(spire720, Path.Combine(outDir, "pilot2_spire_strip_720.png"), CaptureWidth, CaptureHeight);
                yield return FlushGpuAndManagedMemory();

                // =========================================================================
                // PART B: Eclipse Judgement Beats 1, 2 (floor beam + platform bolts), 3 (collapse burst), Overheat
                // =========================================================================
                ctx.Pools.ReturnAllToPool();
                ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2B);
                PlacePlayerGrounded(player, new Vector3(8.0f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(0f, bounds.FloorY + 5.2f));
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                ctx.SetStormCharge(5);
                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.EclipseJudgement));
                float ultOrtho = 7.0f * ctx.Data.UltCombatOrthoMultiplier;

                // Beat 1: 0..2.20s (132 steps); Beat 2: 2.20..4.40s (132..264, floor beam @ 3.00s = step 180);
                // Beat 3: 4.40..6.20s (264..372, collapse detonation @ ~5.25-5.35s); Overheat: 6.20..7.80s (372..468)
                int burstStartStep = -1;
                bool capturedBurst = false;
                bool capturedOverheat = false;
                for (int step = 1; step <= 430; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (burstStartStep < 0 && ctx.Pools.ActiveSafeRingCount > 0 && ctx.Pools.ActiveSafeRings[0].IsBursting)
                    {
                        burstStartStep = step;
                    }

                    if (step == 52)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.6f, -10f), ultOrtho, outDir, "07_ult_beat1_pillars", ult480, ult720);
                    }
                    else if (step == 186)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.6f, -10f), ultOrtho, outDir, "08_ult_beat2_floor_beam_bolts", ult480, ult720);
                    }
                    else if (step == 296)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.6f, -10f), ultOrtho, outDir, "09_ult_beat3_collapse_windup", ult480, ult720);
                    }
                    else if (!capturedBurst && burstStartStep > 0 && step == burstStartStep + 4)
                    {
                        capturedBurst = true;
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.6f, -10f), ultOrtho, outDir, "10_ult_beat3_collapse_burst", ult480, ult720);
                    }
                    else if (!capturedOverheat && ctx.IsOverheatVulnerable && step >= 385)
                    {
                        capturedOverheat = true;
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.0f, outDir, "11_ult_overheat_punish", ult480, ult720);
                    }
                }
                Assert.IsTrue(capturedBurst, "Pilot 2 must capture Beat 3 Collapse Burst.");
                Assert.IsTrue(capturedOverheat, "Pilot 2 must capture Overheat punish window.");

                BuildHorizontalStripPng(ult480, Path.Combine(outDir, "pilot2_ult_strip_480.png"), Pilot480Width, Pilot480Height);
                BuildHorizontalStripPng(ult720, Path.Combine(outDir, "pilot2_ult_strip_720.png"), CaptureWidth, CaptureHeight);
                yield return FlushGpuAndManagedMemory();

                // =========================================================================
                // PART C: Dive rev02, Blink v02 regression check, Voltaic Lance
                // =========================================================================
                ctx.Pools.ReturnAllToPool();
                ctx.SetUltiDarknessAlpha(0f);
                ctx.ApplyStageVisuals(DeathPhase2Stage.Stage2B);
                PlacePlayerGrounded(player, new Vector3(1.5f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(-3.5f, bounds.FloorY + 4.2f));
                ctx.Motor.SetFacing(1);
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                // Dive plunge & impact (event-driven so 13 captures exact +0.03s post-FloorY impact!)
                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.GuillotineDive));
                int diveImpactStep = -1;
                bool capturedDivePlunge = false;
                bool capturedDiveImpact = false;
                for (int step = 1; step <= 70; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (diveImpactStep < 0 && ctx.Pools.ActiveEclipseBladeCount >= 2)
                    {
                        diveImpactStep = step;
                    }

                    if (!capturedDivePlunge && diveImpactStep < 0 && step >= 39 && ctx.CenterPosition.y < bounds.FloorY + 8.5f)
                    {
                        capturedDivePlunge = true;
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.2f, outDir, "12_dive_plunge_wake", skills480, skills720);
                    }
                    else if (!capturedDiveImpact && diveImpactStep > 0 && step == diveImpactStep + 2)
                    {
                        capturedDiveImpact = true;
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.4f, -10f), 7.2f, outDir, "13_dive_impact_shockwave", skills480, skills720);
                    }
                }
                Assert.IsTrue(capturedDivePlunge, "Pilot 2 must capture Dive plunge wake.");
                Assert.IsTrue(capturedDiveImpact, "Pilot 2 must capture Dive FloorY impact shockwave (+0.03s post-impact).");

                // Blink v02 regression check
                ctx.Pools.ReturnAllToPool();
                PlacePlayerGrounded(player, new Vector3(-1.5f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(4.0f, bounds.FloorY + 3.8f));
                ctx.Motor.SetFacing(-1);
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.BlinkReap));
                for (int step = 1; step <= 40; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (step == 20)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.2f, -10f), 7.0f, outDir, "14_blink_v02_tell_marker", skills480, skills720);
                    }
                    else if (step == 33)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.2f, -10f), 7.0f, outDir, "15_blink_v02_cleave_ghosts", skills480, skills720);
                    }
                }

                // Voltaic Lance sightline & lunge wake
                ctx.Pools.ReturnAllToPool();
                PlacePlayerGrounded(player, new Vector3(4.5f, bounds.FloorY, 0f));
                ctx.Motor.SnapTo(new Vector2(-5.5f, bounds.FloorY + 3.2f));
                ctx.Motor.SetFacing(1);
                phase2.FixedTick(dt);
                Physics2D.SyncTransforms();

                Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.VoltaicLance));
                for (int step = 1; step <= 58; step++)
                {
                    StepPhase2Deterministic(phase2, dt);
                    if (step == 26)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.2f, -10f), 7.2f, outDir, "16_lance_sightline_tell", skills480, skills720);
                    }
                    else if (step == 47)
                    {
                        CaptureFramedBothResolutions(cam, camFollow, layers, shadows, step * dt,
                            new Vector3(0f, 4.2f, -10f), 7.2f, outDir, "17_lance_dash_wake", skills480, skills720);
                    }
                }

                BuildHorizontalStripPng(skills480, Path.Combine(outDir, "pilot2_skills_strip_480.png"), Pilot480Width, Pilot480Height);
                BuildHorizontalStripPng(skills720, Path.Combine(outDir, "pilot2_skills_strip_720.png"), CaptureWidth, CaptureHeight);
            }
            finally
            {
                player.Health.DamageFilter = null;
                phase2.Context.Pools.ReturnAllToPool();
                phase2.Context.SetUltiDarknessAlpha(0f);
                phase2.AutoStepInUnityLifecycle = prevAuto;
            }
        }

        [UnityTest, Explicit("Wave C Pilot 3: Real GPU GameView captures of Sequence E & Sequence F at 480p & 720p + 1x beat strips.")]
        public IEnumerator DeathArena_Phase2Pilot3_CutscenesEFRealGpuCapture()
        {
            Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null, SystemInfo.graphicsDeviceType,
                "GPU PlayMode pilot must not run with -nographics.");

            RunSession.ClearContinuation();
            yield return FlushGpuAndManagedMemory();
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("DeathArena", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "DeathArena scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return new WaitForFixedUpdate();

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            PlayerInputReader input = player != null ? player.GetComponent<PlayerInputReader>() : null;
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            DeathBossController phase1 = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathPhase2Controller phase2 = UnityEngine.Object.FindAnyObjectByType<DeathPhase2Controller>(FindObjectsInactive.Include);
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();

            BossHealthBarHud bossHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);
            CanvasGroup bossTitleCard = GameObject.Find("BossCinematicOverlays")?.transform.Find("BossTitleCard")?.GetComponent<CanvasGroup>();

            Assert.IsNotNull(cam);
            Assert.IsNotNull(player);
            Assert.IsNotNull(input);
            Assert.IsNotNull(encounter);
            Assert.IsNotNull(phase1);
            Assert.IsNotNull(phase2);
            Assert.IsNotNull(bounds);
            Assert.IsNotNull(bossHud);
            Assert.IsNotNull(bossTitleCard);

            string outDir = ResolvePilotOutputDir("pilot3-cutscenes-ef");
            var seqE480 = new List<string>();
            var seqE720 = new List<string>();
            var seqF480 = new List<string>();
            var seqF720 = new List<string>();

            IEnumerator WaitGameUnscaledSeconds(float seconds, Func<bool> keepWaiting)
            {
                float acc = 0f;
                float guard = Time.realtimeSinceStartup + Mathf.Max(8f, seconds * 6f);
                while (acc < seconds && keepWaiting() && Time.realtimeSinceStartup < guard)
                {
                    yield return null;
                    acc += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                }
            }

            // 1. Finish Phase 1 cleanly into FakeVictoryLure
            try
            {
                PlacePlayerGrounded(player, new Vector3(-4.0f, bounds.FloorY, 0f));
                yield return new WaitForFixedUpdate();
                encounter.StartEncounter();
                yield return null;
                Assert.IsTrue(phase1.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
                input.SetSkipHeldForTests(true);
                float p1Deadline = Time.realtimeSinceStartup + 12f;
                while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < p1Deadline)
                {
                    yield return null;
                }
            }
            finally
            {
                input.SetSkipHeldForTests(false);
            }

            Assert.AreEqual(BossEncounterState.FakeVictoryLure, encounter.State);
            yield return FlushGpuAndManagedMemory();

            // 2. Trigger LIVE unskipped Sequence E (6.00s) with state-driven beat capture (immune to PNG-encode clock drift)
            PlacePlayerGrounded(player, new Vector3(12.2f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();

            float seqEStartDeadline = Time.realtimeSinceStartup + 4f;
            while (!encounter.IsSequenceRunning && Time.realtimeSinceStartup < seqEStartDeadline)
            {
                yield return null;
            }
            Assert.IsTrue(encounter.IsSequenceRunning, "Sequence E must start when entering ambush trigger.");
            Assert.AreEqual(BossEncounterState.Phase2Awakening, encounter.State);

            // E1: Gate slam + visible dust/ember burst framing Hero & slamming gate
            yield return WaitGameUnscaledSeconds(0.14f, () => encounter.IsSequenceRunning);
            CaptureLiveGameViewBothResolutions(cam, outDir, "01_seqE_E1_slam", seqE480, seqE720);

            // E3: Wait until Phase 1 corpse is visibly mid-levitation (y >= FloorY + 1.85u) with crimson-gold tethers
            float e3Deadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && phase1.transform.position.y < bounds.FloorY + 1.85f && Time.realtimeSinceStartup < e3Deadline)
            {
                yield return null;
            }
            Assert.GreaterOrEqual(phase1.transform.position.y, bounds.FloorY + 1.80f, "Pilot 3 E3 must catch corpse mid-levitation.");
            yield return null;
            CaptureLiveGameViewBothResolutions(cam, outDir, "02_seqE_E3_levitation", seqE480, seqE720);

            // E4: Wait until Phase 2 activates (exact E4 swap + crimson-gold zenith lightning strike!)
            float e4Deadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && !phase2.gameObject.activeInHierarchy && Time.realtimeSinceStartup < e4Deadline)
            {
                yield return null;
            }
            Assert.IsTrue(phase2.gameObject.activeInHierarchy, "Pilot 3 E4 must observe Phase 2 activation.");
            yield return WaitGameUnscaledSeconds(0.12f, () => encounter.IsSequenceRunning);
            CaptureLiveGameViewBothResolutions(cam, outDir, "03_seqE_E4_zenith_strike", seqE480, seqE720);

            // E5: Wait until Title Card ("DEATH, STORM-CROWNED" / "Tử Thần — Lôi Thực") + Boss HP refill are visible!
            float e5Deadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && (bossTitleCard.alpha < 0.85f || !bossHud.IsVisible) && Time.realtimeSinceStartup < e5Deadline)
            {
                yield return null;
            }
            Assert.GreaterOrEqual(bossTitleCard.alpha, 0.85f, "Pilot 3 E5 must capture visible BossTitleCard.");
            Assert.IsTrue(bossHud.IsVisible, "Pilot 3 E5 must capture visible BossHealthBarHud refill.");
            yield return WaitGameUnscaledSeconds(0.32f, () => encounter.IsSequenceRunning && bossTitleCard.alpha >= 0.85f);
            CaptureLiveGameViewBothResolutions(cam, outDir, "04_seqE_E5_title_hud", seqE480, seqE720);

            // Let Sequence E finish naturally into Phase 2 Fighting
            float seqEEndDeadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < seqEEndDeadline)
            {
                yield return null;
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "Sequence E must complete naturally without softlock.");
            Assert.AreEqual(BossEncounterState.Fighting, encounter.State);
            Assert.IsTrue(phase2.IsCombatActive);

            BuildHorizontalStripPng(seqE480, Path.Combine(outDir, "pilot3_seqE_strip_480.png"), Pilot480Width, Pilot480Height);
            BuildHorizontalStripPng(seqE720, Path.Combine(outDir, "pilot3_seqE_strip_720.png"), CaptureWidth, CaptureHeight);
            yield return FlushGpuAndManagedMemory();

            // 3. Deliver lethal blow to Phase 2 (no BypassDamageFilter) -> LIVE unskipped Sequence F (7.00s)
            float invulnDeadline = Time.realtimeSinceStartup + 2f;
            while (phase2.Health.IsInvulnerable && Time.realtimeSinceStartup < invulnDeadline)
            {
                yield return null;
            }

            Assert.IsTrue(phase2.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.gameObject)));
            Assert.IsTrue(phase2.IsPhaseCompleted);
            Assert.IsTrue(encounter.IsSequenceRunning, "Lethal hit on Phase 2 must launch Sequence F.");

            // F3: Wait until Boss reaches altarApex (y >= FloorY + 4.45u) and enters upward dissolve (0.40s into F3's 1.15s)
            float f3Deadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && !phase2.Context.IsBossVisualHidden &&
                   phase2.transform.position.y < bounds.FloorY + 4.45f && Time.realtimeSinceStartup < f3Deadline)
            {
                yield return null;
            }
            yield return WaitGameUnscaledSeconds(0.40f, () => encounter.IsSequenceRunning && !phase2.Context.IsBossVisualHidden);
            CaptureLiveGameViewBothResolutions(cam, outDir, "05_seqF_F3_dissolve", seqF480, seqF720);

            // F4 Drop/Bounce: Wait until Boss finishes F3 dissolve (IsBossVisualHidden == true -> exact F4 start!), then 0.42s into 1.25s F4
            float f4Deadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && !phase2.Context.IsBossVisualHidden && Time.realtimeSinceStartup < f4Deadline)
            {
                yield return null;
            }
            Assert.IsTrue(phase2.Context.IsBossVisualHidden, "F3 must hide Boss visual before F4 Storm-Crown drop.");
            yield return WaitGameUnscaledSeconds(0.42f, () => encounter.IsSequenceRunning && !encounter.IsExitUnlocked);
            CaptureLiveGameViewBothResolutions(cam, outDir, "06_seqF_F4_crown_drop", seqF480, seqF720);

            // F4 Mid-Shatter: +0.34s later (~0.76s into F4's 1.25s — golden fracture crack & splitting halves BEFORE fadeout)
            yield return WaitGameUnscaledSeconds(0.34f, () => encounter.IsSequenceRunning && !encounter.IsExitUnlocked);
            CaptureLiveGameViewBothResolutions(cam, outDir, "07_seqF_F4_crown_shatter", seqF480, seqF720);

            // F5 Dawn Exit: Wait until DAExit unlocks, then +0.75s so 0.85s dawn moonbreak sky & soft god-rays settle
            float f5Deadline = Time.realtimeSinceStartup + 10f;
            while (encounter.IsSequenceRunning && !encounter.IsExitUnlocked && Time.realtimeSinceStartup < f5Deadline)
            {
                yield return null;
            }
            Assert.IsTrue(encounter.IsExitUnlocked, "Sequence F F5 must unlock true DAExit.");
            yield return WaitGameUnscaledSeconds(0.75f, () => encounter.IsSequenceRunning);
            CaptureLiveGameViewBothResolutions(cam, outDir, "08_seqF_F5_dawn_exit", seqF480, seqF720);

            // Let Sequence F finish naturally
            float seqFEndDeadline = Time.realtimeSinceStartup + 12f;
            while (encounter.IsSequenceRunning && Time.realtimeSinceStartup < seqFEndDeadline)
            {
                yield return null;
            }

            Assert.IsFalse(encounter.IsSequenceRunning, "Sequence F must complete naturally without softlock.");
            Assert.IsTrue(encounter.IsEncounterCompleted, "Encounter must complete after Sequence F.");
            Assert.IsTrue(encounter.IsExitUnlocked, "DAExit must unlock after Sequence F.");
            Assert.IsTrue(phase2.Context.IsBossVisualHidden, "Phase 2 must leave zero corpse after Sequence F.");
            Assert.IsFalse(phase2.Context.IsBossCorpseOnGround);

            BuildHorizontalStripPng(seqF480, Path.Combine(outDir, "pilot3_seqF_strip_480.png"), Pilot480Width, Pilot480Height);
            BuildHorizontalStripPng(seqF720, Path.Combine(outDir, "pilot3_seqF_strip_720.png"), CaptureWidth, CaptureHeight);
            yield return FlushGpuAndManagedMemory();
        }

        private static T GetPrivateField<T>(object target, string fieldName) where T : class
        {
            var field = target.GetType().GetField(fieldName,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return field?.GetValue(target) as T;
        }
    }
}
