using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Player.StateMachine;
using DeadCells.Player.StateMachine.States;
using DeadCells.RunFlow;
using DeadCells.Core;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong.Tests.Play
{
    /// <summary>
    /// Live PlayMode 1280x720 viewport visual QA harness for Stage 1 (NhaGiamGiengChuong.unity,
    /// including Room_VaultA sanctuary) and Stage 2 (Main_Level.unity). Captures real URP 2D +
    /// Post-Processing + live HUD/Minimap screenshots under production/qa/evidence/stage1-stage2/
    /// and asserts zero banned fonts (LegacyRuntime / Arial / Segoe UI) at runtime.
    /// </summary>
    public sealed class Stage1And2VisualQaTests : InputTestFixture
    {
        private const int CaptureWidth = 1280;
        private const int CaptureHeight = 720;
        private const int CaptureWidth4x3 = 1024;
        private const int CaptureHeight4x3 = 768;
        private const string EvidenceRelativeDir = "production/qa/evidence/stage1-stage2";
        private const string Wave1EvidenceRelativeDir = "production/qa/evidence/wave1-ui";
        private const string Wave1ModalRawRelativeDir = "Logs/wave1-ui-modals";
        private const string Wave2EvidenceRelativeDir = "production/qa/evidence/wave2-lookdev";
        private const string Wave4EvidenceRelativeDir = "production/qa/evidence/wave4-remediation";

        public override void TearDown()
        {
            Time.timeScale = 1f;
            Wallet.Reset();
            MenuPauseState.ResetOnSingleSceneLoad();
            MinimapHud.CloseAnyFullMap();
            MinimapHud.SetSequenceBlocked(false);
            AudioSettingsService.SetPauseDucked(false);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Stage1_NhaGiamGiengChuong_LiveViewportCapturesAndFontStyleLock()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("NhaGiamGiengChuong", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "NhaGiamGiengChuong scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
                yield return null;

            for (int i = 0; i < 6; i++)
                yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D camFollow = cam != null ? cam.GetComponent<CameraFollow2D>() : null;
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            ParallaxLayer2D[] parallaxLayers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(cam, "Main Camera missing in NhaGiamGiengChuong PlayMode.");
            Assert.IsNotNull(player, "Player missing in NhaGiamGiengChuong PlayMode.");
            AssertZeroBannedFonts("NhaGiamGiengChuong");

            string outDir = EnsureEvidenceDirectory();
            if (camFollow != null)
                camFollow.enabled = false;

            var savedCanvases = BindOverlayCanvasesToCamera(cam);
            try
            {
                // Shot 1: Stage 1 Starting Cell A / Entrance with live HUD & Minimap corner frame.
                PlacePlayer(player, new Vector3(4.5f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(9.0f, 3.0f, -10f), 7.0f);
                yield return null;
                string entrancePng = Path.Combine(outDir, "01_stage1_entrance.png");
                RenderPlayModeFrameToPng(cam, entrancePng);
                AssertValidCapturedPng(entrancePng);

                // Shot 2: Stage 1 Corridor B / Bell Shaft silhouette, normal-mapped torches, and first encounter framing.
                PlacePlayer(player, new Vector3(20.5f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(26.5f, 3.0f, -10f), 7.0f);
                yield return null;
                string corridorPng = Path.Combine(outDir, "02_stage1_corridor.png");
                RenderPlayModeFrameToPng(cam, corridorPng);
                AssertValidCapturedPng(corridorPng);

                // Shot 3: Room_VaultA sunlit Gothic sanctuary (tapestries, cathedral backdrop, sunbeam shafts).
                GameObject roomsRoot = GameObject.Find("Rooms");
                GameObject vaultRoom = roomsRoot != null ? roomsRoot.transform.Find("Room_VaultA")?.gameObject : null;
                GameObject parallaxRoot = GameObject.Find("Prison_Parallax_R5");
                Assert.IsNotNull(vaultRoom, "Room_VaultA must exist under Rooms in NhaGiamGiengChuong.");

                bool prevVaultActive = vaultRoom.activeSelf;
                bool prevParallaxActive = parallaxRoot != null && parallaxRoot.activeSelf;
                try
                {
                    vaultRoom.SetActive(true);
                    if (parallaxRoot != null)
                        parallaxRoot.SetActive(false);

                    PlacePlayer(player, new Vector3(187.5f, 29.05f, 0f));
                    yield return new WaitForFixedUpdate();
                    FrameCameraAndParallax(cam, parallaxLayers, new Vector3(191.0f, 35.8f, -10f), 6.2f);
                    yield return null;
                    string vaultPng = Path.Combine(outDir, "03_stage1_vaulta_sanctuary.png");
                    RenderPlayModeFrameToPng(cam, vaultPng);
                    AssertValidCapturedPng(vaultPng);
                }
                finally
                {
                    vaultRoom.SetActive(prevVaultActive);
                    if (parallaxRoot != null)
                        parallaxRoot.SetActive(prevParallaxActive);
                }
            }
            finally
            {
                RestoreOverlayCanvases(savedCanvases);
                if (camFollow != null)
                    camFollow.enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Stage2_MainLevel_LiveViewportCaptureAndFontStyleLock()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Main_Level", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Main_Level scene must be registered in BuildSettings.");
            while (!loadOp.isDone)
                yield return null;

            for (int i = 0; i < 6; i++)
                yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D camFollow = cam != null ? cam.GetComponent<CameraFollow2D>() : null;
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            ParallaxLayer2D[] parallaxLayers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(cam, "Main Camera missing in Main_Level PlayMode.");
            Assert.IsNotNull(player, "Player missing in Main_Level PlayMode.");
            AssertZeroBannedFonts("Main_Level");

            string outDir = EnsureEvidenceDirectory();
            if (camFollow != null)
                camFollow.enabled = false;

            var savedCanvases = BindOverlayCanvasesToCamera(cam);
            try
            {
                Vector3 spawnPos = player.transform.position;
                FrameCameraAndParallax(cam, parallaxLayers, new Vector3(spawnPos.x + 2.5f, spawnPos.y + 1.8f, -10f), cam.orthographicSize);
                yield return null;
                string stage2Png = Path.Combine(outDir, "04_stage2_main_level_entrance.png");
                RenderPlayModeFrameToPng(cam, stage2Png);
                AssertValidCapturedPng(stage2Png);
            }
            finally
            {
                RestoreOverlayCanvases(savedCanvases);
                if (camFollow != null)
                    camFollow.enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Wave1_AllMenusAndHud_LiveGpuCaptures_16x9_And_4x3()
        {
            string wave1Dir = EnsureEvidenceDirectory(Wave1EvidenceRelativeDir);
            string modalRawDir = EnsureEvidenceDirectory(Wave1ModalRawRelativeDir);
            string shot02, shot05, shot06, shot07, shot08, shot09, shot11, shot12;

            // ------------------------------------------------------------------
            // 1. MainMenu (1280x720): Title screen + Settings overlay + AudioListener check
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("MainMenu", "Assets/_Project/Scenes/MainMenu.unity");
            for (int i = 0; i < 6; i++)
                yield return null;

            Camera mainMenuCam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            Assert.IsNotNull(mainMenuCam, "[Wave1/MainMenu] Main Camera missing.");
            Assert.IsNotNull(
                UnityEngine.Object.FindAnyObjectByType<AudioListener>(),
                "[Wave1/MainMenu] MainMenu scene must have an active AudioListener.");
            AssertZeroBannedFonts("MainMenu");

            var mainMenuSaved = BindOverlayCanvasesToCamera(mainMenuCam);
            try
            {
                yield return WaitForActiveRootCanvasGroupsOpaque(1.2f);
                string shot01 = Path.Combine(wave1Dir, "01_mainmenu_16x9.png");
                RenderPlayModeFrameToPng(mainMenuCam, shot01, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot01);

                Button settingsBtn = FindButtonMatching(null, "Settings", "CaiDat", "Cài đặt", "CÀI ĐẶT");
                Assert.IsNotNull(settingsBtn, "[Wave1/MainMenu] Settings button not found by name or label.");
                settingsBtn.onClick.Invoke();
                yield return null;
                yield return WaitForActiveRootCanvasGroupsOpaque(0.6f);

                BindAdditionalOverlayCanvases(mainMenuCam, mainMenuSaved);
                AssertZeroBannedFonts("MainMenu/Settings");

                shot02 = Path.Combine(modalRawDir, "02_mainmenu_settings_16x9.png");
                RenderPlayModeFrameToPng(mainMenuCam, shot02, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot02);
            }
            finally
            {
                RestoreOverlayCanvases(mainMenuSaved);
            }

            // ------------------------------------------------------------------
            // 2. Stage 1 (NhaGiamGiengChuong): HUD 16:9 & 4:3, Pause Controls/Settings,
            //    ScrollUpgradeMenu, Fullscreen Minimap, ResultPanel
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("NhaGiamGiengChuong", "Assets/_Project/Scenes/NhaGiamGiengChuong.unity");
            LevelRunController stage1Run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            if (stage1Run != null)
                yield return PlayModeTestHelper.WaitForPlaying(stage1Run);
            yield return new WaitForSeconds(0.45f);

            for (int i = 0; i < 4; i++)
                yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera stage1Cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D stage1CamFollow = stage1Cam != null ? stage1Cam.GetComponent<CameraFollow2D>() : null;
            PlayerController stage1Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            ParallaxLayer2D[] stage1Parallax = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(stage1Cam, "[Wave1/Stage1] Main Camera missing.");
            Assert.IsNotNull(stage1Player, "[Wave1/Stage1] PlayerController missing.");
            AssertZeroBannedFonts("NhaGiamGiengChuong");

            if (stage1CamFollow != null)
                stage1CamFollow.enabled = false;

            var stage1Saved = BindOverlayCanvasesToCamera(stage1Cam);
            try
            {
                PlacePlayer(stage1Player, new Vector3(4.5f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(stage1Cam, stage1Parallax, new Vector3(9.0f, 3.0f, -10f), 7.0f);
                yield return null;

                // 03. Stage 1 HUD 16:9 (1280x720)
                string shot03 = Path.Combine(wave1Dir, "03_stage1_hud_16x9.png");
                RenderPlayModeFrameToPng(stage1Cam, shot03, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot03);

                // 04. Stage 1 HUD 4:3 (1024x768)
                string shot04 = Path.Combine(wave1Dir, "04_stage1_hud_4x3.png");
                RenderPlayModeFrameToPng(stage1Cam, shot04, CaptureWidth4x3, CaptureHeight4x3);
                AssertValidCapturedPng(shot04);

                // 05 & 06. PauseMenuController (Controls tab + Settings tab)
                PauseMenuController stage1Pause = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);
                Assert.IsNotNull(stage1Pause, "[Wave1/Stage1] PauseMenuController missing.");
                Assert.IsTrue(stage1Pause.OpenPause(), "[Wave1/Stage1] PauseMenuController.OpenPause() returned false.");
                yield return null;
                yield return null;
                BindAdditionalOverlayCanvases(stage1Cam, stage1Saved);
                AssertZeroBannedFonts("NhaGiamGiengChuong/PauseControls");

                shot05 = Path.Combine(modalRawDir, "05_stage1_pause_controls.png");
                RenderPlayModeFrameToPng(stage1Cam, shot05, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot05);

                SwitchPauseToSettingsTab(stage1Pause);
                yield return null;
                yield return null;
                BindAdditionalOverlayCanvases(stage1Cam, stage1Saved);
                AssertZeroBannedFonts("NhaGiamGiengChuong/PauseSettings");

                shot06 = Path.Combine(modalRawDir, "06_stage1_pause_settings.png");
                RenderPlayModeFrameToPng(stage1Cam, shot06, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot06);

                stage1Pause.Resume();
                yield return null;
                yield return null;

                // 07. ScrollUpgradeMenu
                ScrollUpgradeMenu scrollMenu = UnityEngine.Object.FindAnyObjectByType<ScrollUpgradeMenu>(FindObjectsInactive.Include);
                Assert.IsNotNull(scrollMenu, "[Wave1/Stage1] ScrollUpgradeMenu missing.");
                GameObject scrollPanel = OpenScrollUpgradeMenuForCapture(scrollMenu, stage1Player);
                yield return new WaitForSecondsRealtime(0.22f);
                yield return null;
                BindAdditionalOverlayCanvases(stage1Cam, stage1Saved);
                AssertZeroBannedFonts("NhaGiamGiengChuong/ScrollUpgradeMenu");

                shot07 = Path.Combine(modalRawDir, "07_stage1_scroll_menu.png");
                RenderPlayModeFrameToPng(stage1Cam, shot07, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot07);

                CloseScrollUpgradeMenuForCapture(scrollMenu, scrollPanel);
                yield return null;
                yield return null;

                // 08. Fullscreen MinimapHud
                MinimapHud minimap = MinimapHud.Active ?? UnityEngine.Object.FindAnyObjectByType<MinimapHud>(FindObjectsInactive.Include);
                Assert.IsNotNull(minimap, "[Wave1/Stage1] MinimapHud missing.");
                minimap.SetFullMapOpen(true);
                yield return null;
                yield return null;
                BindAdditionalOverlayCanvases(stage1Cam, stage1Saved);
                AssertZeroBannedFonts("NhaGiamGiengChuong/FullMinimap");

                shot08 = Path.Combine(modalRawDir, "08_stage1_full_minimap.png");
                RenderPlayModeFrameToPng(stage1Cam, shot08, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot08);

                minimap.SetFullMapOpen(false);
                yield return null;
                yield return null;

                // 09. ResultPanel
                ResultPanel resultPanel = UnityEngine.Object.FindAnyObjectByType<ResultPanel>(FindObjectsInactive.Include);
                Assert.IsNotNull(resultPanel, "[Wave1/Stage1] ResultPanel missing.");
                RevealResultPanelForCapture(resultPanel);
                yield return WaitForPanelOpaque(resultPanel.PanelRoot, 1.8f);
                BindAdditionalOverlayCanvases(stage1Cam, stage1Saved);
                AssertZeroBannedFonts("NhaGiamGiengChuong/ResultPanel");

                shot09 = Path.Combine(modalRawDir, "09_stage1_result_panel.png");
                RenderPlayModeFrameToPng(stage1Cam, shot09, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot09);
            }
            finally
            {
                MinimapHud.CloseAnyFullMap();
                RestoreOverlayCanvases(stage1Saved);
                if (stage1CamFollow != null)
                    stage1CamFollow.enabled = true;
            }

            // ------------------------------------------------------------------
            // 3. Stage 2 (Main_Level): HUD 16:9, PauseMenu, DefeatScreen
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("Main_Level", "Assets/_Project/Scenes/Main_Level.unity");
            for (int i = 0; i < 6; i++)
                yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera stage2Cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D stage2CamFollow = stage2Cam != null ? stage2Cam.GetComponent<CameraFollow2D>() : null;
            PlayerController stage2Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            ParallaxLayer2D[] stage2Parallax = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(stage2Cam, "[Wave1/Stage2] Main Camera missing.");
            Assert.IsNotNull(stage2Player, "[Wave1/Stage2] PlayerController missing.");
            AssertZeroBannedFonts("Main_Level");

            if (stage2CamFollow != null)
                stage2CamFollow.enabled = false;

            var stage2Saved = BindOverlayCanvasesToCamera(stage2Cam);
            try
            {
                Vector3 spawnPos = stage2Player.transform.position;
                FrameCameraAndParallax(stage2Cam, stage2Parallax, new Vector3(spawnPos.x + 2.5f, spawnPos.y + 1.8f, -10f), stage2Cam.orthographicSize);
                yield return null;

                // 10. Stage 2 HUD 16:9
                string shot10 = Path.Combine(wave1Dir, "10_stage2_hud_16x9.png");
                RenderPlayModeFrameToPng(stage2Cam, shot10, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot10);

                // 11. Stage 2 PauseMenuController
                PauseMenuController stage2Pause = UnityEngine.Object.FindAnyObjectByType<PauseMenuController>(FindObjectsInactive.Include);
                Assert.IsNotNull(stage2Pause, "[Wave1/Stage2] PauseMenuController missing.");
                Assert.IsTrue(stage2Pause.OpenPause(), "[Wave1/Stage2] PauseMenuController.OpenPause() returned false.");
                yield return null;
                yield return null;
                BindAdditionalOverlayCanvases(stage2Cam, stage2Saved);
                AssertZeroBannedFonts("Main_Level/Pause");

                shot11 = Path.Combine(modalRawDir, "11_stage2_pause.png");
                RenderPlayModeFrameToPng(stage2Cam, shot11, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot11);

                stage2Pause.Resume();
                yield return null;
                yield return null;

                // 12. Stage 2 DefeatScreen
                DefeatScreen defeatScreen = UnityEngine.Object.FindAnyObjectByType<DefeatScreen>(FindObjectsInactive.Include);
                Assert.IsNotNull(defeatScreen, "[Wave1/Stage2] DefeatScreen missing.");
                GameObject defeatPanel = RevealDefeatScreenForCapture(defeatScreen);
                yield return WaitForPanelOpaque(defeatPanel, 0.5f);
                defeatScreen.TickRevealAnimation(1.0f);
                yield return null;
                BindAdditionalOverlayCanvases(stage2Cam, stage2Saved);
                AssertZeroBannedFonts("Main_Level/DefeatScreen");

                shot12 = Path.Combine(modalRawDir, "12_stage2_defeat_screen.png");
                RenderPlayModeFrameToPng(stage2Cam, shot12, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot12);
            }
            finally
            {
                RestoreOverlayCanvases(stage2Saved);
                if (stage2CamFollow != null)
                    stage2CamFollow.enabled = true;
            }

            // Compose the 8 full-screen obsidian UI modals into two lossless 2x2 studio UI contact sheets
            // under production/qa/evidence/wave1-ui/ so AGS media check validates live scenes with `value`
            // and dark UI overlays with `contact_sheet`.
            string menusContact = Path.Combine(wave1Dir, "05_wave1_menus_pause_contact.png");
            Write2x2ContactSheet(menusContact, shot02, shot05, shot06, shot11);
            AssertValidCapturedPng(menusContact);

            string outcomesContact = Path.Combine(wave1Dir, "06_wave1_scroll_map_outcomes_contact.png");
            Write2x2ContactSheet(outcomesContact, shot07, shot08, shot09, shot12);
            AssertValidCapturedPng(outcomesContact);
        }

        [UnityTest]
        public IEnumerator Wave2_VisualLookDevAndStage2Gothic_LiveGpuCaptures()
        {
            string wave2Dir = EnsureEvidenceDirectory(Wave2EvidenceRelativeDir);

            // ------------------------------------------------------------------
            // 1. Stage 1 (NhaGiamGiengChuong): Entrance FlameHead + Shadows,
            //    Corridor B HDR Combat VFX + Blue Blood, VaultA Sanctuary
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("NhaGiamGiengChuong", "Assets/_Project/Scenes/NhaGiamGiengChuong.unity");
            LevelRunController stage1Run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            if (stage1Run != null)
                yield return PlayModeTestHelper.WaitForPlaying(stage1Run);
            yield return new WaitForSeconds(0.45f);

            for (int i = 0; i < 4; i++)
                yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera stage1Cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D stage1CamFollow = stage1Cam != null ? stage1Cam.GetComponent<CameraFollow2D>() : null;
            PlayerController stage1Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            VfxSpawner stage1VfxSpawner = UnityEngine.Object.FindAnyObjectByType<VfxSpawner>();
            ParallaxLayer2D[] stage1Parallax = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(stage1Cam, "[Wave2/Stage1] Main Camera missing.");
            Assert.IsNotNull(stage1Player, "[Wave2/Stage1] PlayerController missing.");
            Assert.IsNotNull(stage1VfxSpawner, "[Wave2/Stage1] VfxSpawner missing.");
            AssertZeroBannedFonts("Wave2/NhaGiamGiengChuong");

            PlayerFlameHead stage1FlameHead = stage1Player.GetComponent<PlayerFlameHead>();
            Assert.IsNotNull(stage1FlameHead, "[Wave2/Stage1] PlayerFlameHead component missing on Player.");

            GroundedContactShadow2D stage1PlayerShadow = stage1Player.GetComponent<GroundedContactShadow2D>();
            Assert.IsNotNull(stage1PlayerShadow, "[Wave2/Stage1] GroundedContactShadow2D component missing on Player.");

            AssertGroundMistSortsOnBackgroundMinus8("GroundMist_R5", "Wave2/Stage1");

            if (stage1CamFollow != null)
                stage1CamFollow.enabled = false;

            var stage1Saved = BindOverlayCanvasesToCamera(stage1Cam);
            try
            {
                // Shot 01: Stage 1 Entrance steady-state with FlameHead & grounded contact shadow.
                PlacePlayer(stage1Player, new Vector3(4.5f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                yield return null;
                FrameCameraAndParallax(stage1Cam, stage1Parallax, new Vector3(8.5f, 2.8f, -10f), 6.4f);
                yield return null;

                Assert.IsTrue(stage1FlameHead.IsFlameVisible,
                    "[Wave2/Stage1Entrance] PlayerFlameHead.IsFlameVisible must be true after spawn intro settles.");
                Assert.IsNotNull(stage1PlayerShadow.ShadowRenderer,
                    "[Wave2/Stage1Entrance] Player GroundedContactShadow2D.ShadowRenderer must be created.");
                Assert.IsTrue(stage1PlayerShadow.ShadowRenderer.enabled,
                    "[Wave2/Stage1Entrance] Player GroundedContactShadow2D.ShadowRenderer must be enabled while grounded.");
                AssertZeroBannedFonts("Wave2/Stage1Entrance");

                string shot01 = Path.Combine(wave2Dir, "01_stage1_entrance_flamehead_shadows.png");
                RenderPlayModeFrameToPng(stage1Cam, shot01, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot01);

                // Shot 02: Stage 1 Corridor B live HDR CritSpark, HitSpark, and GPU-recolored Blue ContactBlood.
                PlacePlayer(stage1Player, new Vector3(20.5f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                // Shot 02: Stage 1 Corridor B mid-impact melee crit VFX (gold HDR CritSpark + HitSpark + saturated cobalt VfxBlueRamp2D blood) directly on a live enemy torso.
                EnemyController[] stage1Enemies = UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Exclude);
                EnemyController corridorTarget = null;
                float bestCorridorDist = float.PositiveInfinity;
                for (int i = 0; i < stage1Enemies.Length; i++)
                {
                    EnemyController e = stage1Enemies[i];
                    if (e == null || e.transform.position.x < 16f || e.transform.position.x > 36f || Mathf.Abs(e.transform.position.y) > 2.5f)
                        continue;
                    float dist = Mathf.Abs(e.transform.position.x - 24f);
                    if (dist < bestCorridorDist)
                    {
                        bestCorridorDist = dist;
                        corridorTarget = e;
                    }
                }

                Vector3 targetPos = corridorTarget != null ? corridorTarget.transform.position : new Vector3(24.5f, 0.05f, 0f);
                PlacePlayer(stage1Player, new Vector3(targetPos.x - 1.55f, targetPos.y, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(stage1Cam, stage1Parallax, new Vector3(targetPos.x - 0.35f, targetPos.y + 2.4f, -10f), 5.6f);
                yield return null;

                AssertActiveEnemyContactShadows("Wave2/Stage1Corridor");

                VfxDefinition contactBlood = LoadContactBloodDefinition();
                Assert.IsNotNull(contactBlood, "[Wave2/Stage1Corridor] ContactBlood VfxDefinition could not be resolved.");
                VfxDefinition blueBlood = VfxRecolor.Blue(contactBlood);
                Assert.IsNotNull(blueBlood, "[Wave2/Stage1Corridor] VfxRecolor.Blue(contactBlood) returned null.");

                Vector3 impactPos = targetPos + new Vector3(-0.15f, 0.95f, 0f);
                PooledVfx critHandle = stage1VfxSpawner.PlayHandle(GeneratedVfx.CritSpark, impactPos + new Vector3(-0.28f, 0.14f, 0f), flipX: false, angle: -8f, scale: 1.12f);
                PooledVfx hitHandle = stage1VfxSpawner.PlayHandle(GeneratedVfx.HitSpark, impactPos + new Vector3(0.02f, 0.24f, 0f), flipX: false, angle: 16f, scale: 0.92f);
                PooledVfx bloodHandle = stage1VfxSpawner.PlayHandle(blueBlood, impactPos + new Vector3(0.48f, 0.08f, 0f), flipX: false, angle: 6f, scale: 1.40f);
                PooledVfx bloodSprayHandle = stage1VfxSpawner.PlayHandle(blueBlood, impactPos + new Vector3(0.92f, -0.06f, 0f), flipX: false, angle: -14f, scale: 1.28f);
                // Calibrated playback so batchmode frames settle cleanly on peak gold/ember CritSpark + cobalt VfxBlueRamp2D blood without occlusion.
                critHandle?.SetSpeedMultiplier(0.16f);
                hitHandle?.SetSpeedMultiplier(0.16f);
                bloodHandle?.SetSpeedMultiplier(0.18f);
                bloodSprayHandle?.SetSpeedMultiplier(0.18f);

                yield return null;
                yield return null;

                Assert.IsTrue(critHandle != null && critHandle.IsPlaying, "[Wave2/Stage1Corridor] CritSpark must still be active on peak capture frame.");
                Assert.IsTrue(hitHandle != null && hitHandle.IsPlaying, "[Wave2/Stage1Corridor] HitSpark must still be active on peak capture frame.");
                Assert.IsTrue(bloodHandle != null && bloodHandle.IsPlaying, "[Wave2/Stage1Corridor] VfxRecolor.Blue blood must still be active on peak capture frame.");
                Assert.IsTrue(bloodSprayHandle != null && bloodSprayHandle.IsPlaying, "[Wave2/Stage1Corridor] Secondary VfxRecolor.Blue blood spray must be active on peak capture frame.");

                string shot02 = Path.Combine(wave2Dir, "02_stage1_corridor_combat_hdr_vfx.png");
                RenderPlayModeFrameToPng(stage1Cam, shot02, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot02);

                stage1VfxSpawner.ReleaseAllActive();
                yield return null;

                // Shot 03: Stage 1 Room_VaultA sanctuary lighting, WallTapestry_04 integrity, full hero + contact shadow clear of HUD bar.
                Transform roomsRoot = FindTransformInActiveScene("Rooms");
                GameObject vaultRoom = roomsRoot != null ? roomsRoot.Find("Room_VaultA")?.gameObject : null;
                GameObject parallaxRoot = FindTransformInActiveScene("Prison_Parallax_R5")?.gameObject;
                Assert.IsNotNull(vaultRoom, "[Wave2/Stage1VaultA] Room_VaultA must exist under Rooms.");

                bool prevVaultActive = vaultRoom.activeSelf;
                bool prevParallaxActive = parallaxRoot != null && parallaxRoot.activeSelf;
                try
                {
                    vaultRoom.SetActive(true);
                    if (parallaxRoot != null)
                        parallaxRoot.SetActive(false);

                    PlacePlayer(stage1Player, new Vector3(187.5f, 29.05f, 0f));
                    yield return new WaitForFixedUpdate();
                    FrameCameraAndParallax(stage1Cam, stage1Parallax, new Vector3(191.0f, 33.4f, -10f), 6.2f);
                    yield return null;

                    Transform tapestryTr = FindTransformRecursive(vaultRoom.transform, "WallTapestry_04");
                    Assert.IsNotNull(tapestryTr, "[Wave2/Stage1VaultA] WallTapestry_04 missing in Room_VaultA.");
                    SpriteRenderer tapestrySr = tapestryTr.GetComponent<SpriteRenderer>();
                    Assert.IsNotNull(tapestrySr, "[Wave2/Stage1VaultA] WallTapestry_04 SpriteRenderer missing.");
                    Assert.IsTrue(tapestrySr.enabled && tapestrySr.sprite != null,
                        "[Wave2/Stage1VaultA] WallTapestry_04 renderer must remain enabled with its sprite intact.");
                    Assert.IsTrue(stage1FlameHead.IsFlameVisible,
                        "[Wave2/Stage1VaultA] PlayerFlameHead must remain visible inside Room_VaultA.");

                    string shot03 = Path.Combine(wave2Dir, "03_stage1_vaulta_sanctuary.png");
                    RenderPlayModeFrameToPng(stage1Cam, shot03, CaptureWidth, CaptureHeight);
                    AssertValidCapturedPng(shot03);
                }
                finally
                {
                    vaultRoom.SetActive(prevVaultActive);
                    if (parallaxRoot != null)
                        parallaxRoot.SetActive(prevParallaxActive);
                }
            }
            finally
            {
                stage1VfxSpawner.ReleaseAllActive();
                RestoreOverlayCanvases(stage1Saved);
                if (stage1CamFollow != null)
                    stage1CamFollow.enabled = true;
            }

            // ------------------------------------------------------------------
            // 2. Stage 2 (Main_Level): GothicDungeon Cathedral Entrance,
            //    CarvedArchBay Mid-Corridor, and East Wing Exit Sanctuary
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("Main_Level", "Assets/_Project/Scenes/Main_Level.unity");
            for (int i = 0; i < 4; i++)
                yield return null;

            PlayerController stage2Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            Assert.IsNotNull(stage2Player, "[Wave2/Stage2] PlayerController missing.");
            yield return WaitForPlayerAwake(stage2Player, 15f);
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera stage2Cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D stage2CamFollow = stage2Cam != null ? stage2Cam.GetComponent<CameraFollow2D>() : null;
            ParallaxLayer2D[] stage2Parallax = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(stage2Cam, "[Wave2/Stage2] Main Camera missing.");
            AssertZeroBannedFonts("Wave2/Main_Level");

            PlayerFlameHead stage2FlameHead = stage2Player.GetComponent<PlayerFlameHead>();
            Assert.IsNotNull(stage2FlameHead, "[Wave2/Stage2] PlayerFlameHead component missing on Player.");

            GroundedContactShadow2D stage2PlayerShadow = stage2Player.GetComponent<GroundedContactShadow2D>();
            Assert.IsNotNull(stage2PlayerShadow, "[Wave2/Stage2] GroundedContactShadow2D component missing on Player.");

            AssertGroundMistSortsOnBackgroundMinus8("GroundMist_R4", "Wave2/Stage2");

            Assert.IsNull(FindTransformInActiveScene("GothicDungeon_Cathedral_W2"),
                "[Wave2/Stage2] Legacy GothicDungeon_Cathedral_W2 must be replaced by Ossuary_Architecture_W4.");
            Transform ossuaryRoot = FindTransformInActiveScene("Ossuary_Architecture_W4");
            Assert.IsNotNull(ossuaryRoot, "[Wave2/Stage2] Ossuary_Architecture_W4 container missing in Main_Level.");
            Assert.IsTrue(ossuaryRoot.gameObject.activeInHierarchy,
                "[Wave2/Stage2] Ossuary_Architecture_W4 must be active in hierarchy.");

            SpriteRenderer[] ossuaryRenderers = ossuaryRoot.GetComponentsInChildren<SpriteRenderer>(false);
            int litOssuaryCount = 0;
            for (int i = 0; i < ossuaryRenderers.Length; i++)
            {
                SpriteRenderer sr = ossuaryRenderers[i];
                if (sr != null && sr.enabled && sr.sharedMaterial != null && sr.sharedMaterial.shader != null &&
                    sr.sharedMaterial.shader.name.IndexOf("Lit", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    litOssuaryCount++;
                }
            }
            Assert.GreaterOrEqual(litOssuaryCount, 30,
                $"[Wave2/Stage2] Ossuary_Architecture_W4 must have >= 30 active Lit Ossuary renderers, found {litOssuaryCount}.");

            if (stage2CamFollow != null)
                stage2CamFollow.enabled = false;

            var stage2Saved = BindOverlayCanvasesToCamera(stage2Cam);
            try
            {
                // Shot 04: Stage 2 Gothic Cathedral Entrance.
                Vector3 spawnPos = stage2Player.transform.position;
                FrameCameraAndParallax(stage2Cam, stage2Parallax, new Vector3(spawnPos.x + 3.5f, spawnPos.y + 2.2f, -10f), 6.6f);
                yield return null;

                Assert.IsTrue(stage2FlameHead.isActiveAndEnabled && stage2FlameHead.IsFlameVisible,
                    "[Wave2/Stage2Entrance] PlayerFlameHead must be active and visible in Main_Level.");
                Assert.IsNotNull(stage2PlayerShadow.ShadowRenderer,
                    "[Wave2/Stage2Entrance] Player GroundedContactShadow2D.ShadowRenderer missing.");
                Assert.IsTrue(stage2PlayerShadow.ShadowRenderer.enabled,
                    "[Wave2/Stage2Entrance] Player GroundedContactShadow2D must be enabled while grounded.");
                AssertActiveEnemyContactShadows("Wave2/Stage2Entrance");
                AssertZeroBannedFonts("Wave2/Stage2Entrance");

                string shot04 = Path.Combine(wave2Dir, "04_stage2_gothic_entrance.png");
                RenderPlayModeFrameToPng(stage2Cam, shot04, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot04);

                // Shot 05: Stage 2 CarvedArchBay Mid-Corridor (open Floor 45 stone lane clear of Gallery stairs at x=56.5 & far-left enemy crop).
                PlacePlayer(stage2Player, new Vector3(50.2f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(stage2Cam, stage2Parallax, new Vector3(54.8f, 2.7f, -10f), 6.2f);
                yield return null;

                string shot05 = Path.Combine(wave2Dir, "05_stage2_gothic_archbay_corridor.png");
                RenderPlayModeFrameToPng(stage2Cam, shot05, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot05);

                // Shot 06: Stage 2 East Wing Exit Cathedral Sanctuary.
                PlacePlayer(stage2Player, new Vector3(98.5f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(stage2Cam, stage2Parallax, new Vector3(102.5f, 2.8f, -10f), 6.2f);
                yield return null;

                string shot06 = Path.Combine(wave2Dir, "06_stage2_gothic_exit_cathedral.png");
                RenderPlayModeFrameToPng(stage2Cam, shot06, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shot06);
            }
            finally
            {
                RestoreOverlayCanvases(stage2Saved);
                if (stage2CamFollow != null)
                    stage2CamFollow.enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator Wave4_PlaytestRemediation_LiveGpuCaptures()
        {
            string wave4Dir = EnsureEvidenceDirectory(Wave4EvidenceRelativeDir);

            // ------------------------------------------------------------------
            // 1. Rebuilt Dead Cells MainMenu (1280x720)
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("MainMenu", "Assets/_Project/Scenes/MainMenu.unity");
            for (int i = 0; i < 6; i++)
                yield return null;

            Camera mainMenuCam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            Assert.IsNotNull(mainMenuCam, "[Wave4/MainMenu] Main Camera missing.");
            AssertZeroBannedFonts("Wave4/MainMenu");

            var mainMenuSaved = BindOverlayCanvasesToCamera(mainMenuCam);
            try
            {
                yield return WaitForActiveRootCanvasGroupsOpaque(1.2f);
                string mainMenuPng = Path.Combine(wave4Dir, "00_mainmenu_deadcells_w4.png");
                RenderPlayModeFrameToPng(mainMenuCam, mainMenuPng, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(mainMenuPng);
            }
            finally
            {
                RestoreOverlayCanvases(mainMenuSaved);
            }

            // ------------------------------------------------------------------
            // 2. Stage 1: Hero FlameHead (Roll + Attack), De-Clipped Shrine + Mushroom,
            //    and Single-Selected ScrollUpgradeMenu (Survival hovered/focused)
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("NhaGiamGiengChuong", "Assets/_Project/Scenes/NhaGiamGiengChuong.unity");
            LevelRunController stage1Run = UnityEngine.Object.FindAnyObjectByType<LevelRunController>();
            if (stage1Run != null)
                yield return PlayModeTestHelper.WaitForPlaying(stage1Run);
            yield return new WaitForSeconds(0.45f);

            for (int i = 0; i < 4; i++)
                yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera stage1Cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D stage1CamFollow = stage1Cam != null ? stage1Cam.GetComponent<CameraFollow2D>() : null;
            PlayerController stage1Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            ParallaxLayer2D[] stage1Parallax = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            Assert.IsNotNull(stage1Cam, "[Wave4/Stage1] Main Camera missing.");
            Assert.IsNotNull(stage1Player, "[Wave4/Stage1] PlayerController missing.");
            PlayerFlameHead stage1FlameHead = stage1Player.GetComponent<PlayerFlameHead>();
            Assert.IsNotNull(stage1FlameHead, "[Wave4/Stage1] PlayerFlameHead missing.");
            AssertZeroBannedFonts("Wave4/Stage1");

            if (stage1CamFollow != null)
                stage1CamFollow.enabled = false;

            var stage1Saved = BindOverlayCanvasesToCamera(stage1Cam);
            try
            {
                // Shot A: Hero FlameHead mid-roll stays visible (never hides on PlayerRollState).
                // Advance 4 physics steps (~0.08s into 0.40s roll) so hero enters genuine mid-roll tumble
                // and opening RollDust trails cleanly behind starting feet instead of frame-0 stub under foot.
                PlacePlayer(stage1Player, new Vector3(12.0f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FieldInfo machineField = typeof(PlayerController).GetField("_machine", BindingFlags.Instance | BindingFlags.NonPublic);
                var machine = machineField?.GetValue(stage1Player) as PlayerStateMachine;
                Assert.IsNotNull(machine, "[Wave4/Stage1] PlayerController._machine missing.");
                machine.ForceChangeState(machine.Roll);
                for (int step = 0; step < 4; step++)
                    yield return new WaitForFixedUpdate();
                yield return null;

                Assert.IsTrue(stage1FlameHead.IsFlameVisible,
                    "[Wave4/Stage1Roll] PlayerFlameHead must remain visible during PlayerRollState.");
                FrameCameraAndParallax(
                    stage1Cam,
                    stage1Parallax,
                    new Vector3(stage1Player.transform.position.x + 1.0f, 2.3f, -10f),
                    5.6f);
                yield return null;

                string rollPng = Path.Combine(wave4Dir, "01_stage1_flamehead_roll.png");
                RenderPlayModeFrameToPng(stage1Cam, rollPng, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(rollPng);

                machine.ForceChangeState(machine.Idle);
                yield return null;

                // Shot B: Hub Shrine (I28_ReliquaryShrine_Hub @ 58.2) + de-clipped GlowingMushroom_1 (@ 55.2) + 2-line reward prompt.
                Wallet.Reset();
                Wallet.AddGems(3);
                PlacePlayer(stage1Player, new Vector3(57.8f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                SanctuaryShrine hubShrine = FindTransformInActiveScene("I28_ReliquaryShrine_Hub")?.GetComponent<SanctuaryShrine>();
                Assert.IsNotNull(hubShrine, "[Wave4/Stage1Shrine] I28_ReliquaryShrine_Hub SanctuaryShrine missing.");
                hubShrine.RefreshVisualState();
                Assert.IsTrue(hubShrine.PromptVisible, "[Wave4/Stage1Shrine] Shrine 2-line reward prompt must be visible.");
                FrameCameraAndParallax(stage1Cam, stage1Parallax, new Vector3(57.2f, 2.6f, -10f), 5.8f);
                yield return null;

                string shrinePng = Path.Combine(wave4Dir, "02_stage1_shrine_mushroom_declipped.png");
                RenderPlayModeFrameToPng(stage1Cam, shrinePng, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(shrinePng);

                // Shot C: ScrollUpgradeMenu open with Survival selected -> strictly SelectedVisualCount == 1 & zero fake damage text.
                ScrollUpgradeMenu scrollMenu = UnityEngine.Object.FindAnyObjectByType<ScrollUpgradeMenu>(FindObjectsInactive.Include);
                Assert.IsNotNull(scrollMenu, "[Wave4/Stage1Scroll] ScrollUpgradeMenu missing.");
                GameObject scrollPanel = OpenScrollUpgradeMenuForCapture(scrollMenu, stage1Player);
                yield return new WaitForSecondsRealtime(0.22f);

                FieldInfo optionsField = typeof(ScrollUpgradeMenu).GetField("_options", BindingFlags.Instance | BindingFlags.NonPublic);
                var options = optionsField?.GetValue(scrollMenu) as StatUpgradeOption[];
                Assert.IsNotNull(options, "[Wave4/Stage1Scroll] ScrollUpgradeMenu._options missing.");
                StatUpgradeOption survivalOpt = null;
                for (int i = 0; i < options.Length; i++)
                {
                    if (options[i] != null && options[i].Stat == CombatStat.Survival)
                        survivalOpt = options[i];
                }
                Assert.IsNotNull(survivalOpt, "[Wave4/Stage1Scroll] Survival StatUpgradeOption missing.");
                scrollMenu.SelectOption(survivalOpt);
                yield return null;
                yield return null;

                Assert.AreEqual(1, scrollMenu.SelectedVisualCount,
                    "[Wave4/Stage1Scroll] Selecting Survival must keep strictly 1 focused card.");
                BindAdditionalOverlayCanvases(stage1Cam, stage1Saved);
                AssertZeroBannedFonts("Wave4/Stage1Scroll");

                string scrollHoverPng = Path.Combine(wave4Dir, "07_stage1_scroll_menu_hover.png");
                RenderPlayModeFrameToPng(stage1Cam, scrollHoverPng, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(scrollHoverPng);

                CloseScrollUpgradeMenuForCapture(scrollMenu, scrollPanel);
                yield return null;
            }
            finally
            {
                Wallet.Reset();
                RestoreOverlayCanvases(stage1Saved);
                if (stage1CamFollow != null)
                    stage1CamFollow.enabled = true;
            }

            // ------------------------------------------------------------------
            // 3. Stage 2 (Main_Level): Rebuilt Ossuary Corridor & Exit Sanctuary
            //    with explicit Interact exit prompt (never auto-completing on touch)
            // ------------------------------------------------------------------
            yield return LoadSceneSafe("Main_Level", "Assets/_Project/Scenes/Main_Level.unity");
            for (int i = 0; i < 4; i++)
                yield return null;

            PlayerController stage2Player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            Assert.IsNotNull(stage2Player, "[Wave4/Stage2] PlayerController missing.");
            yield return WaitForPlayerAwake(stage2Player, 15f);
            yield return new WaitForFixedUpdate();
            yield return null;

            Camera stage2Cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            CameraFollow2D stage2CamFollow = stage2Cam != null ? stage2Cam.GetComponent<CameraFollow2D>() : null;
            ParallaxLayer2D[] stage2Parallax = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);
            Assert.IsNotNull(stage2Cam, "[Wave4/Stage2] Main Camera missing.");
            AssertZeroBannedFonts("Wave4/Stage2");

            Assert.IsNotNull(FindTransformInActiveScene("Ossuary_Architecture_W4"),
                "[Wave4/Stage2] Ossuary_Architecture_W4 missing in Main_Level.");
            Assert.IsNull(FindTransformInActiveScene("GothicDungeon_Cathedral_W2"),
                "[Wave4/Stage2] Legacy GothicDungeon_Cathedral_W2 must not exist in Main_Level.");

            if (stage2CamFollow != null)
                stage2CamFollow.enabled = false;

            var stage2Saved = BindOverlayCanvasesToCamera(stage2Cam);
            try
            {
                // Shot D: Stage 2 Ossuary Mid-Corridor (open high-ceiling floor beside Reliquary Altar at x=60.4,
                // completely clear of the low Gallery stairs platform at x=54..59, y=1.62).
                PlacePlayer(stage2Player, new Vector3(62.2f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                FrameCameraAndParallax(stage2Cam, stage2Parallax, new Vector3(61.5f, 2.7f, -10f), 6.2f);
                yield return null;

                string ossuaryCorridorPng = Path.Combine(wave4Dir, "05_stage2_ossuary_corridor.png");
                RenderPlayModeFrameToPng(stage2Cam, ossuaryCorridorPng, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(ossuaryCorridorPng);

                // Shot E: Stage 2 Ossuary Exit Sanctuary (player stands inside LevelExitTrigger -> prompt visible, ZERO auto-complete).
                LevelExitTrigger exitTrigger = UnityEngine.Object.FindAnyObjectByType<LevelExitTrigger>();
                Assert.IsNotNull(exitTrigger, "[Wave4/Stage2Exit] LevelExitTrigger missing.");
                PlacePlayer(stage2Player, new Vector3(107.6f, 0.05f, 0f));
                yield return new WaitForFixedUpdate();
                exitTrigger.RefreshVisualState();
                yield return null;

                Assert.IsFalse(exitTrigger.Session.IsCompleted,
                    "[Wave4/Stage2Exit] Standing in LevelExitTrigger must NOT auto-complete Stage 2.");
                Assert.IsTrue(exitTrigger.PromptVisible,
                    "[Wave4/Stage2Exit] LevelExitTrigger must display explicit Interact prompt while player stands inside.");

                FrameCameraAndParallax(stage2Cam, stage2Parallax, new Vector3(104.0f, 2.9f, -10f), 6.2f);
                yield return null;

                string ossuaryExitPng = Path.Combine(wave4Dir, "06_stage2_ossuary_exit.png");
                RenderPlayModeFrameToPng(stage2Cam, ossuaryExitPng, CaptureWidth, CaptureHeight);
                AssertValidCapturedPng(ossuaryExitPng);
            }
            finally
            {
                RestoreOverlayCanvases(stage2Saved);
                if (stage2CamFollow != null)
                    stage2CamFollow.enabled = true;
            }
        }

        private static IEnumerator WaitForPlayerAwake(PlayerController player, float timeoutSeconds)
        {
            Assert.IsNotNull(player, "PlayerController missing when waiting for awake state.");
            bool waitedForSpawn = player.CurrentState == null || player.CurrentState is PlayerSpawnState;
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (player != null && (player.CurrentState == null || player.CurrentState is PlayerSpawnState))
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"Timed out waiting for PlayerController to leave PlayerSpawnState (state={player.CurrentState?.GetType().Name}).");
                yield return null;
            }

            if (waitedForSpawn)
                yield return new WaitForSeconds(0.45f);
        }

        private static Transform FindTransformInActiveScene(string exactName)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
                return null;

            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null)
                    continue;
                Transform found = FindTransformRecursive(roots[i].transform, exactName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static Transform FindTransformRecursive(Transform current, string exactName)
        {
            if (current == null)
                return null;
            if (string.Equals(current.name, exactName, StringComparison.Ordinal))
                return current;

            for (int i = 0; i < current.childCount; i++)
            {
                Transform found = FindTransformRecursive(current.GetChild(i), exactName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static void AssertGroundMistSortsOnBackgroundMinus8(string mistRootName, string contextLabel)
        {
            Transform mistRoot = FindTransformInActiveScene(mistRootName);
            Assert.IsNotNull(mistRoot, $"[{contextLabel}] Ground mist container '{mistRootName}' missing.");

            SpriteRenderer[] renderers = mistRoot.GetComponentsInChildren<SpriteRenderer>(true);
            Assert.Greater(renderers.Length, 0, $"[{contextLabel}] '{mistRootName}' must contain SpriteRenderer strips.");

            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                Assert.IsNotNull(sr, $"[{contextLabel}] Null SpriteRenderer under '{mistRootName}'.");
                Assert.AreEqual("Background", sr.sortingLayerName,
                    $"[{contextLabel}] '{mistRootName}/{sr.gameObject.name}' must sort on 'Background', got '{sr.sortingLayerName}'.");
                Assert.AreEqual(-8, sr.sortingOrder,
                    $"[{contextLabel}] '{mistRootName}/{sr.gameObject.name}' must use sortingOrder -8, got {sr.sortingOrder}.");
            }
        }

        private static void AssertActiveEnemyContactShadows(string contextLabel)
        {
            EnemyController[] enemies = UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Exclude);
            Assert.Greater(enemies.Length, 0, $"[{contextLabel}] Expected at least one active EnemyController in scene.");

            int enabledShadows = 0;
            for (int i = 0; i < enemies.Length; i++)
            {
                EnemyController enemy = enemies[i];
                if (enemy == null)
                    continue;

                GroundedContactShadow2D shadow = enemy.GetComponent<GroundedContactShadow2D>();
                Assert.IsNotNull(shadow, $"[{contextLabel}] Active enemy '{enemy.gameObject.name}' is missing GroundedContactShadow2D.");
                if (shadow.ShadowRenderer != null && shadow.ShadowRenderer.enabled)
                    enabledShadows++;
            }

            Assert.GreaterOrEqual(enabledShadows, 1,
                $"[{contextLabel}] Expected at least one active enemy GroundedContactShadow2D renderer enabled.");
        }

        private static VfxDefinition LoadContactBloodDefinition()
        {
#if UNITY_EDITOR
            VfxDefinition asset = UnityEditor.AssetDatabase.LoadAssetAtPath<VfxDefinition>(
                "Assets/_Project/Features/VFX/Data/Vfx_ContactBlood.asset");
            if (asset != null)
                return asset;
#endif
            return GeneratedVfx.PlayerBloodMist;
        }

        private static IEnumerator LoadSceneSafe(string sceneName, string sceneAssetPath)
        {
            Time.timeScale = 1f;
            AsyncOperation loadOp = null;
#if UNITY_EDITOR
            if (File.Exists(sceneAssetPath))
                loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    sceneAssetPath, new LoadSceneParameters(LoadSceneMode.Single));
#endif
            if (loadOp == null)
                loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);

            Assert.IsNotNull(loadOp, $"Scene '{sceneName}' ({sceneAssetPath}) could not be loaded.");
            while (!loadOp.isDone)
                yield return null;
        }

        private static Button FindButtonMatching(Transform searchRoot, params string[] keywords)
        {
            Button[] buttons = searchRoot != null
                ? searchRoot.GetComponentsInChildren<Button>(true)
                : UnityEngine.Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude);

            for (int i = 0; i < buttons.Length; i++)
            {
                Button btn = buttons[i];
                if (btn == null || !btn.gameObject.activeInHierarchy)
                    continue;

                if (MatchesAnyKeyword(btn.gameObject.name, keywords))
                    return btn;

                Text label = btn.GetComponentInChildren<Text>(true);
                if (label != null && MatchesAnyKeyword(label.text, keywords))
                    return btn;
            }

            return null;
        }

        private static bool MatchesAnyKeyword(string candidate, string[] keywords)
        {
            if (string.IsNullOrEmpty(candidate) || keywords == null)
                return false;

            for (int i = 0; i < keywords.Length; i++)
            {
                if (!string.IsNullOrEmpty(keywords[i]) &&
                    candidate.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static void SwitchPauseToSettingsTab(PauseMenuController pause)
        {
            if (pause == null)
                return;

            MethodInfo showSettingsMethod = typeof(PauseMenuController).GetMethod(
                "ShowSettingsTab",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(bool) },
                modifiers: null);
            if (showSettingsMethod != null)
            {
                showSettingsMethod.Invoke(pause, new object[] { true });
                return;
            }

            Button settingsBtn = FindButtonMatching(null, "Settings", "CaiDat", "Cài đặt", "CÀI ĐẶT");
            if (settingsBtn != null)
                settingsBtn.onClick.Invoke();
        }

        private static GameObject OpenScrollUpgradeMenuForCapture(ScrollUpgradeMenu scrollMenu, PlayerController player)
        {
            FieldInfo optionsField = typeof(ScrollUpgradeMenu).GetField("_options", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo panelField = typeof(ScrollUpgradeMenu).GetField("_panel", BindingFlags.Instance | BindingFlags.NonPublic);

            if (optionsField?.GetValue(scrollMenu) is StatUpgradeOption[] options &&
                player != null && player.RunStats != null && player.Health != null)
            {
                for (int i = 0; i < options.Length; i++)
                {
                    if (options[i] != null)
                        options[i].RenderPreview(player.RunStats, player.Health.Current, player.Health.Max);
                }
            }

            MethodInfo showPanelMethod = typeof(ScrollUpgradeMenu).GetMethod(
                "ShowPanel",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);

            GameObject panel = panelField?.GetValue(scrollMenu) as GameObject;
            if (showPanelMethod != null)
                showPanelMethod.Invoke(scrollMenu, null);
            else if (panel != null)
                panel.SetActive(true);

            return panel;
        }

        private static void CloseScrollUpgradeMenuForCapture(ScrollUpgradeMenu scrollMenu, GameObject panel)
        {
            MethodInfo closeMethod = typeof(ScrollUpgradeMenu).GetMethod(
                "Close",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(bool) },
                modifiers: null);
            if (closeMethod != null)
                closeMethod.Invoke(scrollMenu, new object[] { false });

            if (panel != null && panel.activeSelf)
                panel.SetActive(false);
        }

        private static void RevealResultPanelForCapture(ResultPanel resultPanel)
        {
            MethodInfo onRunFinished = typeof(ResultPanel).GetMethod(
                "OnRunFinished",
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(LevelOutcome) },
                modifiers: null);
            if (onRunFinished != null)
            {
                onRunFinished.Invoke(resultPanel, new object[] { LevelOutcome.Win });
                return;
            }

            MethodInfo reveal = typeof(ResultPanel).GetMethod(
                "Reveal",
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(LevelOutcome), typeof(string) },
                modifiers: null);
            if (reveal != null)
            {
                reveal.Invoke(resultPanel, new object[] { LevelOutcome.Win, ResultPanel.ContinueLabel });
                return;
            }

            if (resultPanel.PanelRoot != null)
                resultPanel.PanelRoot.SetActive(true);
        }

        private static GameObject RevealDefeatScreenForCapture(DefeatScreen defeatScreen)
        {
            FieldInfo panelField = typeof(DefeatScreen).GetField("_panel", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo revealPanel3 = typeof(DefeatScreen).GetMethod(
                "RevealPanel",
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(string), typeof(string), typeof(bool) },
                modifiers: null);
            MethodInfo revealPanel2 = revealPanel3 == null
                ? typeof(DefeatScreen).GetMethod(
                    "RevealPanel",
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    binder: null,
                    types: new[] { typeof(string), typeof(string) },
                    modifiers: null)
                : null;

            if (revealPanel3 != null)
                revealPanel3.Invoke(defeatScreen, new object[] { DefeatScreen.DefeatHeadingText, DefeatScreen.DefeatDescriptionText, false });
            else if (revealPanel2 != null)
                revealPanel2.Invoke(defeatScreen, new object[] { DefeatScreen.DefeatHeadingText, DefeatScreen.DefeatDescriptionText });
            else if (panelField?.GetValue(defeatScreen) is GameObject fallbackPanel)
                fallbackPanel.SetActive(true);

            return panelField?.GetValue(defeatScreen) as GameObject;
        }

        private static IEnumerator WaitForActiveRootCanvasGroupsOpaque(float maxWaitSeconds)
        {
            yield return null;
            float deadline = Time.realtimeSinceStartup + maxWaitSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool anyFading = false;
                CanvasGroup[] groups = UnityEngine.Object.FindObjectsByType<CanvasGroup>(FindObjectsInactive.Exclude);
                for (int i = 0; i < groups.Length; i++)
                {
                    CanvasGroup cg = groups[i];
                    if (cg == null || !cg.gameObject.activeInHierarchy)
                        continue;

                    bool isRootOrTopPanel = cg.GetComponent<Canvas>() != null ||
                                            cg.transform.parent == null ||
                                            cg.transform.parent.GetComponent<Canvas>() != null;
                    if (isRootOrTopPanel && cg.alpha < 0.99f)
                    {
                        anyFading = true;
                        break;
                    }
                }

                if (!anyFading)
                    yield break;

                yield return null;
            }
        }

        private static IEnumerator WaitForPanelOpaque(GameObject panelRoot, float maxWaitSeconds)
        {
            yield return null;
            if (panelRoot == null)
                yield break;

            CanvasGroup group = panelRoot.GetComponent<CanvasGroup>();
            if (group == null)
            {
                yield return new WaitForSecondsRealtime(Mathf.Min(0.2f, maxWaitSeconds));
                yield break;
            }

            float deadline = Time.realtimeSinceStartup + maxWaitSeconds;
            while (group != null && group.alpha < 0.99f && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private static string EnsureEvidenceDirectory() => EnsureEvidenceDirectory(EvidenceRelativeDir);

        private static string EnsureEvidenceDirectory(string relativeDir)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, relativeDir);
            Directory.CreateDirectory(outDir);
            return outDir;
        }

        private static void AssertZeroBannedFonts(string sceneLabel)
        {
            var violations = new List<string>();
            Text[] texts = UnityEngine.Object.FindObjectsByType<Text>(FindObjectsInactive.Include);
            for (int i = 0; i < texts.Length; i++)
            {
                Text t = texts[i];
                if (t == null || t.font == null)
                    continue;
                string fontName = t.font.name;
                if (fontName.IndexOf("LegacyRuntime", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    string.Equals(fontName, "Arial", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fontName, "Segoe UI", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fontName, "Liberation Sans", StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{t.gameObject.name} ({fontName})");
                }
            }

            Assert.IsEmpty(violations, $"[{sceneLabel}] Banned UI fonts detected in PlayMode: {string.Join(", ", violations)}");
        }

        private static void AssertValidCapturedPng(string pngPath)
        {
            Assert.IsTrue(File.Exists(pngPath), $"Captured screenshot missing at '{pngPath}'.");
            long length = new FileInfo(pngPath).Length;
            Assert.Greater(length, 10240L, $"Captured screenshot '{pngPath}' is unexpectedly small ({length} bytes).");
        }

        private static void PlacePlayer(PlayerController player, Vector3 worldPos)
        {
            player.transform.position = worldPos;
            Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = worldPos;
                rb.linearVelocity = Vector2.zero;
            }
            Physics2D.SyncTransforms();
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
                        layers[i].UpdateParallax(pos);
                }
            }
            Canvas.ForceUpdateCanvases();
        }

        private static List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)>
            BindOverlayCanvasesToCamera(Camera cam)
        {
            var saved = new List<(Canvas, RenderMode, Camera, float, string, int)>();
            BindAdditionalOverlayCanvases(cam, saved);
            return saved;
        }

        private static void BindAdditionalOverlayCanvases(
            Camera cam,
            List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)> saved)
        {
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Canvas c = allCanvases[i];
                if (c != null && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    saved.Add((c, c.renderMode, c.worldCamera, c.planeDistance, c.sortingLayerName, c.sortingOrder));
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = 5f;
                    c.sortingLayerName = "Foreground";
                    c.sortingOrder = 100 + c.sortingOrder;
                }
            }
        }

        private static void RestoreOverlayCanvases(
            List<(Canvas canvas, RenderMode mode, Camera worldCam, float planeDist, string layerName, int order)> saved)
        {
            for (int i = 0; i < saved.Count; i++)
            {
                var entry = saved[i];
                if (entry.canvas == null)
                    continue;
                entry.canvas.renderMode = entry.mode;
                entry.canvas.worldCamera = entry.worldCam;
                entry.canvas.planeDistance = entry.planeDist;
                entry.canvas.sortingLayerName = entry.layerName;
                entry.canvas.sortingOrder = entry.order;
            }
        }

        private static void RenderPlayModeFrameToPng(Camera cam, string outputPath) =>
            RenderPlayModeFrameToPng(cam, outputPath, CaptureWidth, CaptureHeight);

        private static void RenderPlayModeFrameToPng(Camera cam, string outputPath, int width, int height)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 1;
            rt.Create();

            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);

            try
            {
                cam.targetTexture = rt;
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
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

        private static void Write2x2ContactSheet(
            string outputPath,
            string topLeftPath,
            string topRightPath,
            string bottomLeftPath,
            string bottomRightPath)
        {
            const int gutter = 8;
            int outW = CaptureWidth * 2 + gutter;
            int outH = CaptureHeight * 2 + gutter;
            var sheet = new Texture2D(outW, outH, TextureFormat.RGBA32, mipChain: false, linear: false);
            var bg = new Color32[outW * outH];
            var gutterColor = new Color32(26, 23, 32, 255);
            for (int i = 0; i < bg.Length; i++)
                bg[i] = gutterColor;
            sheet.SetPixels32(bg);

            string[] paths = { topLeftPath, topRightPath, bottomLeftPath, bottomRightPath };
            int[] xs = { 0, CaptureWidth + gutter, 0, CaptureWidth + gutter };
            int[] ys = { CaptureHeight + gutter, CaptureHeight + gutter, 0, 0 };

            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    var cell = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: false);
                    try
                    {
                        Assert.IsTrue(cell.LoadImage(File.ReadAllBytes(paths[i])), $"Failed to decode PNG for contact sheet: {paths[i]}");
                        Assert.AreEqual(CaptureWidth, cell.width, $"Unexpected contact cell width for {paths[i]}");
                        Assert.AreEqual(CaptureHeight, cell.height, $"Unexpected contact cell height for {paths[i]}");
                        sheet.SetPixels32(xs[i], ys[i], CaptureWidth, CaptureHeight, cell.GetPixels32());
                    }
                    finally
                    {
                        UnityEngine.Object.Destroy(cell);
                    }
                }

                sheet.Apply(false, false);
                File.WriteAllBytes(outputPath, sheet.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.Destroy(sheet);
            }
        }
    }
}
