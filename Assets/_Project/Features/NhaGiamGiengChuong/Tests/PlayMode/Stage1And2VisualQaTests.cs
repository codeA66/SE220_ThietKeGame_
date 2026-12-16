using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DeadCells.CameraSystem;
using DeadCells.HUD;
using DeadCells.Player;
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
        private const string EvidenceRelativeDir = "production/qa/evidence/stage1-stage2";

        public override void TearDown()
        {
            Time.timeScale = 1f;
            MinimapHud.SetSequenceBlocked(false);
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

        private static string EnsureEvidenceDirectory()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, EvidenceRelativeDir);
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
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            var saved = new List<(Canvas, RenderMode, Camera, float, string, int)>();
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
            return saved;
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
    }
}
