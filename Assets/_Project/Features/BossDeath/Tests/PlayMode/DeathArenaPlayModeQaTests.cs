using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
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
                yield return null;
                yield return null;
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
                Assert.IsTrue(encounter.DefeatStarted);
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
            Assert.IsTrue(encounter.IsEncounterCompleted);
            Assert.IsTrue(encounter.IsExitUnlocked, "DAExit must unlock after defeat.");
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
            var rt = new RenderTexture(CaptureWidth, CaptureHeight, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 1;
            rt.Create();

            RenderTexture prevTarget = cam.targetTexture;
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
                RenderTexture.active = null;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
                Resources.UnloadUnusedAssets();
                GC.Collect();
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
