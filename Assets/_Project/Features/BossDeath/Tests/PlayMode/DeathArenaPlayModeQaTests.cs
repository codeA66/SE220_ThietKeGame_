using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using NUnit.Framework;
using UnityEngine;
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
    public sealed class DeathArenaPlayModeQaTests
    {
        private const int CaptureWidth = 1280;
        private const int CaptureHeight = 720;
        private const string QaEvidenceRelativeDir = "production/qa/evidence/story-boss-death-phase1";
        private const string Phase2QaEvidenceRelativeDir = "production/qa/evidence/story-boss-death-phase2";

        private readonly List<GameObject> _tempSpawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _tempSpawned.Count - 1; i >= 0; i--)
            {
                if (_tempSpawned[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempSpawned[i]);
                }
            }

            _tempSpawned.Clear();
            Time.timeScale = 1f;
            BossScreenFlashOverlay.ReducedFlashScale = 1f;
            RunSession.ClearContinuation();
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
                Assert.AreEqual("Background", boss.Context.UltiDarknessBackdrop.sortingLayerName);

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
                // Jagged HDR Sky-Vortex Lightning Bolt + 2 Forks + Volumetric Beam + Dynamic Light2D Strike!
                // =========================================================================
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
                Vector2 lightningSky = new Vector2(defeatHover.x + 3.0f, defeatHover.y + 6.0f);
                lightningFx.PlayStrike(defeatHover, lightningSky, DeathDefeatLightningFx.DefaultStrikeDurationSeconds);

                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(2.8f, 5.2f, -10f), 7.0f / DeathDefeatState.DefeatZoomFactor);
                SyncContactShadows(contactShadows, 5.0f);
                yield return null;
                RenderPlayModeFrameToPng(cam, Path.Combine(outDir, "06_cutscene_defeat_lightning.png"));

                lightningFx.ClearImmediate();
                letterbox.ResetImmediate();

                // =========================================================================
                // SHOT 7: Beat 7 Fallen Boss Corpse on FloorY (Phase 2 hook) —
                // Boss corpse rests visibly on FloorY with hurtbox disabled, scorched tint,
                // dim ember rim, and BossArenaContactShadow Stage 3 floor rim suppressed!
                // =========================================================================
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

                // Verify all 7 PNGs exist and are non-trivial
                string[] expectedFiles =
                {
                    "01_da_entrance.png",
                    "02_da_middle_combat_hud.png",
                    "03_soul_ultimate_chains.png",
                    "04_da_exit_defeat.png",
                    "05_cutscene_boss_intro.png",
                    "06_cutscene_defeat_lightning.png",
                    "07_boss_corpse_ground.png"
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

        private static void RenderPlayModeFrameToPng(Camera cam, string outputPath)
        {
            var rt = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 1;
            rt.Create();

            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            var tex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, mipChain: false, linear: false);

            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0f, 0f, CaptureWidth, CaptureHeight), 0, 0);
                tex.Apply();
                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
                Resources.UnloadUnusedAssets();
                GC.Collect();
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

            // Spend 1 flask + 40 HP so Vitality Remnant recovery is verifiable on ambush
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

            // 2. Walk Hero into ambush X-sweep beyond clamp (>11.60u) -> Shot 08 (False-Victory Ambush & clamp)
            PlacePlayerGrounded(player, new Vector3(12.2f, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();
            yield return new WaitForSecondsRealtime(0.45f);

            Assert.IsTrue(encounter.IsSequenceRunning, "Entering ambush zone must launch Sequence E.");
            Assert.AreEqual(BossEncounterState.Phase2Awakening, encounter.State);
            Assert.LessOrEqual(player.transform.position.x, BossEncounterController.AmbushHeroClampMaxX + 0.05f,
                "Ambush trigger must clamp Hero inside RightArenaWall without pinching.");
            Assert.IsFalse(encounter.IsVitalityRemnantAvailable, "Ambush must collect missed Vitality Remnant.");
            Assert.AreEqual(player.Flasks.MaxFlasks, player.Flasks.CurrentFlasks, "Vitality Remnant must refill flask charges.");
            Assert.Greater(player.Health.Current, hpBeforeRemnant, "Vitality Remnant must restore +30% MaxHP.");

            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 1.0f,
                new Vector3(5.5f, 4.4f, -10f), 7.0f, Path.Combine(outDir, "08_p2_false_victory_ambush.png"));

            // 3. Step Sequence E to E5 climax (Phase 2 active + Storm-Crowned Title Card + refill) -> Shot 09
            float titleDeadline = Time.realtimeSinceStartup + 12f;
            while ((!phase2.gameObject.activeInHierarchy || bossTitleCard.alpha < 0.7f) &&
                   Time.realtimeSinceStartup < titleDeadline)
            {
                yield return null;
            }

            Assert.IsTrue(phase2.gameObject.activeInHierarchy, "Sequence E must activate Boss_Death_Phase2.");
            Assert.GreaterOrEqual(bossTitleCard.alpha, 0.7f, "BossTitleCard must display DEATH, STORM-CROWNED / Tử Thần — Lôi Thực.");

            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 2.0f,
                new Vector3(2.4f, 4.6f, -10f), 6.8f, Path.Combine(outDir, "09_p2_awakening_title_card.png"));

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

            // 4. Stage 2A combat + Storm Shard spawn & 1-HP shatter -> Shot 10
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

            // Break 1-HP shard cleanly
            Health shardHealth = spawnedShard.GetComponent<Health>();
            Assert.IsNotNull(shardHealth);
            Assert.IsTrue(shardHealth.TakeDamage(new DamageInfo(10, 1, 0f, 0f, false, player.gameObject)));
            yield return null;
            Assert.IsFalse(spawnedShard.gameObject.activeInHierarchy, "Destroying 1-HP Storm Shard must return it cleanly to pool.");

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

            // Populate up to 3 active Storm Shards in Stage 2B and place Hero in safe outer corridor (+8.0u) BEFORE Beat 1 strike
            for (int sIdx = 0; sIdx < 3; sIdx++)
            {
                phase2.Context.SpawnStormShardAfterSkill();
            }
            Assert.AreEqual(3, phase2.Context.Pools.ActiveStormShardCount, "Stage 2B must display all 3 active Storm Shards.");

            player.Health.RestoreFull();
            float ultSafeRightX = Mathf.Min(bounds.ArenaRightX - 1.8f, bounds.ArenaCenterX + 8.0f);
            PlacePlayerGrounded(player, new Vector3(ultSafeRightX, bounds.FloorY, 0f));
            yield return new WaitForFixedUpdate();

            Assert.IsTrue(phase2.TryDispatchActionState(DeathPhase2Action.EclipseJudgement),
                "Phase 2 must dispatch P2_ULT Eclipse Judgement.");
            yield return new WaitForSeconds(0.82f);

            Assert.IsTrue(phase2.Context.IsUltActive);
            float ultOrtho = 7.0f * phase2.Context.Data.UltCombatOrthoMultiplier;
            CapturePlayModeFrameWithOverlays(cam, camFollow, parallaxLayers, contactShadows, 4.0f,
                new Vector3(0f, 4.6f, -10f), ultOrtho, Path.Combine(outDir, "11_p2_stage2b_overdrive_ult_zoom.png"));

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
                "12_p2_true_defeat_dawn.png"
            };
            for (int i = 0; i < phase2Captures.Length; i++)
            {
                string fullPath = Path.Combine(outDir, phase2Captures[i]);
                Assert.IsTrue(File.Exists(fullPath), $"Missing Phase 2 PlayMode screenshot: {fullPath}");
                Assert.Greater(new FileInfo(fullPath).Length, 10000L, $"Phase 2 screenshot too small/corrupt: {fullPath}");
            }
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

        private static T GetPrivateField<T>(object target, string fieldName) where T : class
        {
            var field = target.GetType().GetField(fieldName,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return field?.GetValue(target) as T;
        }
    }
}
