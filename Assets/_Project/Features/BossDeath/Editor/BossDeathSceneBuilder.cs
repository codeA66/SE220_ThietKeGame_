using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Editor
{
    /// <summary>
    /// Deterministic Unity Editor scene and prefab builder for Boss Death (Adele) Encounter Phase 1.
    /// Builds all 8 BossDeath prefabs, Assets/_Project/Scenes/DeathArena.unity, Main_Level Exit Door wiring,
    /// and EditorBuildSettings index 2 strictly via Unity Editor APIs.
    /// </summary>
    public static class BossDeathSceneBuilder
    {
        private const int GroundLayer = 6;
        private const int PlayerLayer = 7;
        private const int EnemyLayer = 8;

        private const float ArenaLeftX = -12.75f;
        private const float ArenaRightX = 12.75f;
        private const float FloorY = 0f;
        private const float CeilingY = 15.0f;

        private const string BossFeatureRoot = "Assets/_Project/Features/BossDeath";
        private const string PrefabsRoot = BossFeatureRoot + "/Prefabs";
        private const string BossDataPath = BossFeatureRoot + "/Data/BossDeathData.asset";
        private const string BossLitMatPath = BossFeatureRoot + "/Data/Mat_BossDeath_Lit2D.mat";
        private const string BossAddMatPath = BossFeatureRoot + "/Data/Mat_BossDeath_Additive.mat";
        private const string BossVfxRoot = BossFeatureRoot + "/Data/DeathVfxConfigs";
        private const string BossAnimRoot = BossFeatureRoot + "/Animations";
        private const string BossControllerPath = BossAnimRoot + "/Boss_Death.controller";

        private const string DeathArtRoot = "Assets/_Project/Art/Characters/Bosses/Death";
        private const string ArenaArtRoot = "Assets/_Project/Art/Environment/DeathArena";
        private const string SkeletonSkyPath = ArenaArtRoot + "/skeleton.png";
        private const string GothicTilesRoot = "Assets/_Project/Art/Environment/GothicDungeon/Tiles";
        private const string FontsRoot = "Assets/_Project/Art/Fonts";
        private const string DisplayFontPath = FontsRoot + "/crimson_pro_bold.ttf";
        private const string BodyFontPath = FontsRoot + "/crimson_pro_regular.ttf";

        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private const string PlayerHudPrefabPath = "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab";
        private const string PostProcessProfilePath = "Assets/_Project/Settings/DeadCells_PostProcessProfile.asset";
        private const string InputActionsPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private const string SpriteLitMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string SpriteUnlitMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";

        private const string DeathArenaScenePath = RunSession.ThirdStagePath;
        private const string MainLevelScenePath = RunSession.SecondStagePath;

        private const string BossVictoryHeading = "Tử Thần gục ngã!";
        private const string BossVictoryDescription = "Bạn đã hạ gục Death (Phase 1). Chọn Chơi lại để bắt đầu lượt mới.";
        private const string QaEvidenceRelativeDir = "production/qa/evidence/story-boss-death-phase1";

        private sealed class BuiltPrefabs
        {
            public GameObject BossDeath;
            public GameObject DeathScythe;
            public GameObject DeathSickle;
            public GameObject DeathChain;
            public GameObject DeathHomingSoul;
            public GameObject DeathSoulOrb;
            public GameObject DeathArenaWall;
            public GameObject UiBossHealthBar;
        }

        public static void BuildAllFromCli()
        {
            BossDeathAssetImporter.ImportAll();
            BuildPrefabsAndDeathArenaScene();
            WireMainLevelExitTrigger();
            EnsureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameDebug.Log("BossDeathSceneBuilder.BuildAllFromCli completed cleanly.", LogTopic.Gameplay);
        }

        [MenuItem("Tools/DeadCells/BossDeath/Build Prefabs & DeathArena Scene")]
        public static void BuildPrefabsAndDeathArenaScene()
        {
            EnsureFolderHierarchy(PrefabsRoot);
            BossDeathData data = LoadRequired<BossDeathData>(BossDataPath);
            Material litMat = LoadRequired<Material>(BossLitMatPath);
            Material addMat = LoadRequired<Material>(BossAddMatPath);
            Material spriteLit = LoadRequired<Material>(SpriteLitMatPath);
            Font displayFont = LoadRequired<Font>(DisplayFontPath);

            BuildAllEightPrefabs(data, litMat, addMat, spriteLit, displayFont);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            BuildDeathArenaScene();
            EnsureBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameDebug.Log("BossDeathSceneBuilder: built 8 prefabs, DeathArena.unity, and BuildSettings.", LogTopic.Gameplay);
        }

        [MenuItem("Tools/DeadCells/BossDeath/Wire Main_Level ExitToDeathTrigger")]
        public static void WireMainLevelExitTrigger()
        {
            // Open scene FIRST before loading assets so Single-mode scene load never unloads unreferenced assets!
            Scene scene = EditorSceneManager.OpenScene(MainLevelScenePath, OpenSceneMode.Single);

            BossDeathData data = LoadRequired<BossDeathData>(BossDataPath);
            Material addMat = LoadRequired<Material>(BossAddMatPath);
            GameObject chainPrefabGo = LoadRequired<GameObject>(PrefabsRoot + "/Death_Chain.prefab");
            DeathChainEntity chainPrefab = chainPrefabGo.GetComponent<DeathChainEntity>();
            if (chainPrefab == null)
            {
                throw new InvalidOperationException("Death_Chain.prefab missing DeathChainEntity component.");
            }
            LevelExitTrigger exitTrigger = UnityEngine.Object.FindAnyObjectByType<LevelExitTrigger>();
            if (exitTrigger == null)
            {
                throw new InvalidOperationException("Main_Level.unity is missing LevelExitTrigger on Exit Door.");
            }

            RunSession runSession = exitTrigger.Session != null
                ? exitTrigger.Session
                : UnityEngine.Object.FindAnyObjectByType<RunSession>();
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            CameraFollow2D cameraFollow = UnityEngine.Object.FindAnyObjectByType<CameraFollow2D>();
            HitStop hitStop = UnityEngine.Object.FindAnyObjectByType<HitStop>();
            VfxSpawner vfxSpawner = UnityEngine.Object.FindAnyObjectByType<VfxSpawner>();

            if (runSession == null || player == null || cameraFollow == null || hitStop == null || vfxSpawner == null)
            {
                throw new InvalidOperationException("Main_Level.unity missing required core components for ExitToDeathTrigger wiring.");
            }

            // Separate root Canvas for BossScreenFadeOverlay (idempotent reuse)
            BossScreenFadeOverlay fadeOverlay = FindRootBossFadeOverlay(scene);
            if (fadeOverlay == null)
            {
                fadeOverlay = CreateBossScreenFadeOverlayRoot(hitStop);
            }
            else
            {
                var soFade = new SerializedObject(fadeOverlay);
                soFade.FindProperty("_hitStop").objectReferenceValue = hitStop;
                soFade.ApplyModifiedPropertiesWithoutUndo();
            }

            GameObject exitDoorGo = exitTrigger.gameObject;
            if (!exitDoorGo.TryGetComponent(out AudioSource doorAudio))
            {
                doorAudio = exitDoorGo.AddComponent<AudioSource>();
            }

            Configure2DAudioSource(doorAudio);

            Transform gradientTr = exitDoorGo.transform.Find("ExitWhiteGradient");
            GameObject gradientGo = gradientTr != null ? gradientTr.gameObject : new GameObject("ExitWhiteGradient");
            if (gradientTr == null)
            {
                gradientGo.transform.SetParent(exitDoorGo.transform, false);
            }

            gradientGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            gradientGo.transform.localScale = new Vector3(1.5f, 2.5f, 1f);
            if (!gradientGo.TryGetComponent(out SpriteRenderer gradientSr))
            {
                gradientSr = gradientGo.AddComponent<SpriteRenderer>();
            }

            Sprite whiteGradientSprite = LoadRequired<Sprite>(DeathArtRoot + "/ChainAndWall/whiteGradient.png");
            gradientSr.sprite = whiteGradientSprite;
            gradientSr.sharedMaterial = addMat;
            gradientSr.sortingLayerName = "VFX";
            gradientSr.sortingOrder = 115;
            gradientSr.color = new Color(0.25f, 0.92f, 1f, 0.85f);
            gradientGo.SetActive(false);

            if (!exitDoorGo.TryGetComponent(out ExitToDeathTrigger deathTrigger))
            {
                deathTrigger = exitDoorGo.AddComponent<ExitToDeathTrigger>();
            }

            var soTrigger = new SerializedObject(deathTrigger);
            soTrigger.FindProperty("_exitTrigger").objectReferenceValue = exitTrigger;
            soTrigger.FindProperty("_runSession").objectReferenceValue = runSession;
            soTrigger.FindProperty("_player").objectReferenceValue = player;
            soTrigger.FindProperty("_cameraFollow").objectReferenceValue = cameraFollow;
            soTrigger.FindProperty("_fadeOverlay").objectReferenceValue = fadeOverlay;
            soTrigger.FindProperty("_hitStop").objectReferenceValue = hitStop;
            soTrigger.FindProperty("_vfxSpawner").objectReferenceValue = vfxSpawner;
            soTrigger.FindProperty("_chainPrefab").objectReferenceValue = chainPrefab;
            soTrigger.FindProperty("_whiteGradientOverlay").objectReferenceValue = gradientSr;
            soTrigger.FindProperty("_chainGrabVfx").objectReferenceValue = data.Vfx.ChainGrabVfx;
            soTrigger.FindProperty("_chainGrabSfx").objectReferenceValue = data.Audio.ChainGrabSfx;
            soTrigger.FindProperty("_sfxSource").objectReferenceValue = doorAudio;
            soTrigger.FindProperty("_deathArenaBuildIndex").intValue = 2;
            soTrigger.FindProperty("_diveSpeed").floatValue = ExitToAdeleSequence.DefaultDiveSpeed;
            soTrigger.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, MainLevelScenePath))
            {
                throw new InvalidOperationException($"Failed to save {MainLevelScenePath}.");
            }

            GameDebug.Log("BossDeathSceneBuilder: wired ExitToDeathTrigger + BossScreenFadeOverlay onto Main_Level.unity.", LogTopic.Gameplay);
        }

        public static void EnsureBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes ?? Array.Empty<EditorBuildSettingsScene>());
            EnsureSceneAtIndex(scenes, 0, RunSession.FirstStagePath);
            EnsureSceneAtIndex(scenes, 1, RunSession.SecondStagePath);
            EnsureSceneAtIndex(scenes, 2, RunSession.ThirdStagePath);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        public static void RebuildDeathArenaAndCaptureQaFromCli()
        {
            BuildDeathArenaScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            CaptureQaEvidenceScreenshotsFromCli();
        }

        [MenuItem("Tools/DeadCells/BossDeath/Capture QA Evidence Screenshots")]
        public static void CaptureQaEvidenceScreenshotsFromCli()
        {
            const int width = 1280;
            const int height = 720;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir = Path.Combine(projectRoot, QaEvidenceRelativeDir);
            Directory.CreateDirectory(outDir);

            Scene scene = EditorSceneManager.OpenScene(DeathArenaScenePath, OpenSceneMode.Single);
            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            if (cam == null)
            {
                throw new InvalidOperationException("DeathArena.unity missing Main Camera for screenshot capture.");
            }

            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            DeathBossController boss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            BossHealthBarHud bossHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);
            DefeatScreen defeatScreen = UnityEngine.Object.FindAnyObjectByType<DefeatScreen>(FindObjectsInactive.Include);
            ParallaxLayer2D[] parallaxLayers = UnityEngine.Object.FindObjectsByType<ParallaxLayer2D>(FindObjectsInactive.Include);

            DeathArenaWall leftWall = GameObject.Find("LeftArenaWall")?.GetComponent<DeathArenaWall>();
            DeathArenaWall rightWall = GameObject.Find("RightArenaWall")?.GetComponent<DeathArenaWall>();
            DeathArenaWall bossDoor = GameObject.Find("BossDoor")?.GetComponent<DeathArenaWall>();
            GameObject playerHudGo = GameObject.Find("PlayerHUD");
            GameObject ultiDarknessGo = GameObject.Find("BossCinematicOverlays")?.transform.Find("UltiDarkness")?.gameObject;

            // Temporarily bind all Overlay Canvases to ScreenSpaceCamera on Foreground layer so Camera.Render() composites UI + URP 2D
            Canvas[] allCanvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include);
            for (int i = 0; i < allCanvases.Length; i++)
            {
                Canvas c = allCanvases[i];
                if (c.isRootCanvas)
                {
                    int origOrder = c.sortingOrder;
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = cam;
                    c.planeDistance = 5f;
                    c.sortingLayerName = "Foreground";
                    c.sortingOrder = 100 + origOrder;
                }
            }

            // Ensure PlayerHUD displays a crisp sample value in EditMode capture
            if (playerHudGo != null)
            {
                foreach (Text t in playerHudGo.GetComponentsInChildren<Text>(true))
                {
                    if (t.name.IndexOf("Health", StringComparison.OrdinalIgnoreCase) >= 0 && string.IsNullOrEmpty(t.text))
                    {
                        t.text = "100 / 100";
                    }
                }
            }

            var tempSpawned = new List<GameObject>();
            try
            {
                // Shot 1: DAEntrance spawn view
                SetCanvasVisible(playerHudGo, true);
                SetBossHudPreview(bossHud, visible: false, currentHp: 1350, maxHp: 1350, trailFraction: 1f);
                SetDefeatPanelPreview(defeatScreen, visible: false);
                if (ultiDarknessGo != null) ultiDarknessGo.SetActive(false);
                if (player != null) player.transform.position = new Vector3(-19.0f, FloorY, 0f);
                PositionCameraAndParallax(cam, parallaxLayers, new Vector3(-18.5f, 3.8f, -10f), 7.0f);
                RenderCameraToPng(cam, width, height, Path.Combine(outDir, "01_da_entrance.png"));

                // Shot 2: DAMiddle combat + Boss_Death (#EDFBFF Lit2D) + 6-slice sky + UI_BossHealthBar (crimson_pro_bold.ttf)
                SetCanvasVisible(playerHudGo, true);
                SetBossHudPreview(bossHud, visible: true, currentHp: 1080, maxHp: 1350, trailFraction: 0.87f);
                SetDefeatPanelPreview(defeatScreen, visible: false);
                if (player != null) player.transform.position = new Vector3(-5.5f, FloorY, 0f);
                if (boss != null) boss.transform.position = new Vector3(4.5f, 3.8f, 0f);
                PositionCameraAndParallax(cam, parallaxLayers, new Vector3(0f, 4.8f, -10f), 7.0f);
                RenderCameraToPng(cam, width, height, Path.Combine(outDir, "02_da_middle_combat_hud.png"));

                // Shot 3: SoulUltimate climax — 4 DeathChains + 6 SoulOrbs + closed DeathArenaWalls + UltiDarkness
                SetCanvasVisible(playerHudGo, true);
                SetBossHudPreview(bossHud, visible: true, currentHp: 405, maxHp: 1350, trailFraction: 0.42f);
                leftWall?.Close(animate: false);
                rightWall?.Close(animate: false);
                if (player != null) player.transform.position = new Vector3(-1.5f, FloorY, 0f);
                if (boss != null) boss.transform.position = new Vector3(3.8f, 5.2f, 0f);

                GameObject orbPrefab = LoadRequired<GameObject>(PrefabsRoot + "/Death_SoulOrb.prefab");
                GameObject chainPrefabGo = LoadRequired<GameObject>(PrefabsRoot + "/Death_Chain.prefab");
                Vector2 bossPos = boss != null ? (Vector2)boss.transform.position : new Vector2(3.8f, 5.2f);
                for (int i = 0; i < 6; i++)
                {
                    float ang = (Mathf.PI * 2f * i) / 6f + 0.35f;
                    Vector3 orbPos = new Vector3(bossPos.x + Mathf.Cos(ang) * 2.25f, bossPos.y + Mathf.Sin(ang) * 2.25f, 0f);
                    var orbGo = (GameObject)PrefabUtility.InstantiatePrefab(orbPrefab);
                    orbGo.transform.position = orbPos;
                    tempSpawned.Add(orbGo);
                }

                if (player != null && bounds != null)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 origin = bounds.GetUltimateChainOrigin(i);
                        var chainGo = (GameObject)PrefabUtility.InstantiatePrefab(chainPrefabGo);
                        chainGo.transform.position = new Vector3(origin.x, origin.y, 0f);
                        tempSpawned.Add(chainGo);
                        DeathChainEntity chain = chainGo.GetComponent<DeathChainEntity>();
                        if (chain != null)
                        {
                            chain.AutoTickInUnityLifecycle = false;
                            chain.SelfCleanWhenTargetDead = false;
                            chain.SuppressGrabEffects = true;
                            chain.Initialize(origin, player.transform, 0.75f, null, new Vector2(0f, 1.0f));
                            chain.Tick(1.8f);
                        }
                    }
                }

                if (ultiDarknessGo != null)
                {
                    ultiDarknessGo.SetActive(true);
                    CanvasGroup cg = ultiDarknessGo.GetComponent<CanvasGroup>();
                    if (cg != null) cg.alpha = 0.08f;
                }

                PositionCameraAndParallax(cam, parallaxLayers, new Vector3(0.0f, 5.2f, -10f), 7.8f);
                RenderCameraToPng(cam, width, height, Path.Combine(outDir, "03_soul_ultimate_chains.png"));

                // Shot 4: DAExit unlocked + Boss Death Vietnamese victory screen
                for (int i = tempSpawned.Count - 1; i >= 0; i--)
                {
                    if (tempSpawned[i] != null) UnityEngine.Object.DestroyImmediate(tempSpawned[i]);
                }

                tempSpawned.Clear();
                if (ultiDarknessGo != null) ultiDarknessGo.SetActive(false);
                leftWall?.Open();
                rightWall?.Open();
                bossDoor?.Open();
                if (boss != null)
                {
                    Transform bossVisual = boss.transform.Find("Visual");
                    if (bossVisual != null) bossVisual.gameObject.SetActive(false);
                }

                SetCanvasVisible(playerHudGo, true);
                SetBossHudPreview(bossHud, visible: false, currentHp: 1, maxHp: 1350, trailFraction: 0f);
                SetDefeatPanelPreview(defeatScreen, visible: true);
                if (player != null) player.transform.position = new Vector3(18.2f, FloorY, 0f);
                PositionCameraAndParallax(cam, parallaxLayers, new Vector3(18.5f, 3.8f, -10f), 7.0f);
                RenderCameraToPng(cam, width, height, Path.Combine(outDir, "04_da_exit_defeat.png"));
            }
            finally
            {
                for (int i = tempSpawned.Count - 1; i >= 0; i--)
                {
                    if (tempSpawned[i] != null) UnityEngine.Object.DestroyImmediate(tempSpawned[i]);
                }

                // Discard all temporary capture mutations without ever saving DeathArena.unity
                EditorSceneManager.OpenScene(DeathArenaScenePath, OpenSceneMode.Single);
            }

            GameDebug.Log($"BossDeathSceneBuilder: captured 4 QA evidence PNGs ({width}x{height}) to {QaEvidenceRelativeDir}.", LogTopic.Gameplay);
        }

        private static void PositionCameraAndParallax(Camera cam, ParallaxLayer2D[] layers, Vector3 pos, float orthoSize)
        {
            cam.transform.position = pos;
            cam.orthographicSize = orthoSize;
            if (layers != null)
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layers[i] != null)
                    {
                        layers[i].UpdateParallax(pos);
                    }
                }
            }

            Canvas.ForceUpdateCanvases();
        }

        private static void SetCanvasVisible(GameObject root, bool visible)
        {
            if (root == null)
            {
                return;
            }

            if (!root.TryGetComponent(out CanvasGroup cg))
            {
                cg = root.AddComponent<CanvasGroup>();
            }

            cg.alpha = visible ? 1f : 0f;
        }

        private static void SetBossHudPreview(BossHealthBarHud hud, bool visible, int currentHp, int maxHp, float trailFraction)
        {
            if (hud == null)
            {
                return;
            }

            var so = new SerializedObject(hud);
            CanvasGroup cg = so.FindProperty("_canvasGroup").objectReferenceValue as CanvasGroup;
            RectTransform fill = so.FindProperty("_fill").objectReferenceValue as RectTransform;
            RectTransform trail = so.FindProperty("_trailFill").objectReferenceValue as RectTransform;
            Text nameText = so.FindProperty("_nameText").objectReferenceValue as Text;
            Text valueText = so.FindProperty("_valueText").objectReferenceValue as Text;

            if (cg != null) cg.alpha = visible ? 1f : 0f;
            float frac = maxHp > 0 ? Mathf.Clamp01((float)currentHp / maxHp) : 0f;
            if (fill != null) fill.anchorMax = new Vector2(frac, fill.anchorMax.y);
            if (trail != null) trail.anchorMax = new Vector2(Mathf.Clamp01(trailFraction), trail.anchorMax.y);
            if (nameText != null) nameText.text = "Death";
            if (valueText != null) valueText.text = $"{currentHp} / {maxHp}";
        }

        private static void SetDefeatPanelPreview(DefeatScreen screen, bool visible)
        {
            if (screen == null)
            {
                return;
            }

            var so = new SerializedObject(screen);
            GameObject panel = so.FindProperty("_panel").objectReferenceValue as GameObject;
            Text heading = so.FindProperty("_heading").objectReferenceValue as Text;
            Text desc = so.FindProperty("_description").objectReferenceValue as Text;
            string victoryHeading = so.FindProperty("_victoryHeadingOverride").stringValue;
            string victoryDesc = so.FindProperty("_victoryDescriptionOverride").stringValue;

            if (heading != null) heading.text = !string.IsNullOrWhiteSpace(victoryHeading) ? victoryHeading : DefeatScreen.VictoryHeadingText;
            if (desc != null) desc.text = !string.IsNullOrWhiteSpace(victoryDesc) ? victoryDesc : DefeatScreen.VictoryDescriptionText;
            if (panel != null) panel.SetActive(visible);
        }

        private static void RenderCameraToPng(Camera cam, int width, int height, string outputPath)
        {
            var rtDesc = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24)
            {
                sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear
            };
            var rt = new RenderTexture(rtDesc);
            rt.Create();

            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);

            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                tex.Apply();

                byte[] pngBytes = tex.EncodeToPNG();
                File.WriteAllBytes(outputPath, pngBytes);
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static BuiltPrefabs BuildAllEightPrefabs(
            BossDeathData data,
            Material litMat,
            Material addMat,
            Material spriteLit,
            Font displayFont)
        {
            var result = new BuiltPrefabs();

            result.DeathScythe = BuildDeathScythePrefab(litMat);
            result.DeathSickle = BuildDeathSicklePrefab(data, litMat);
            result.DeathChain = BuildDeathChainPrefab(data, spriteLit);
            result.DeathHomingSoul = BuildDeathHomingSoulPrefab(data, addMat);
            result.DeathSoulOrb = BuildDeathSoulOrbPrefab(addMat);
            result.DeathArenaWall = BuildDeathArenaWallPrefab(data, spriteLit);
            result.UiBossHealthBar = BuildUiBossHealthBarPrefab(displayFont);
            result.BossDeath = BuildBossDeathPrefab(data, litMat, result);

            return result;
        }

        private static GameObject BuildDeathScythePrefab(Material litMat)
        {
            Sprite scytheSprite = LoadRequired<Sprite>(DeathArtRoot + "/AdeleSythe/lanceFaux_00.png");
            AnimatorController spinController = AssetDatabase.LoadAssetAtPath<AnimatorController>(BossAnimRoot + "/DeathScythe_Spin.controller");

            var root = new GameObject("Death_Scythe");
            try
            {
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = scytheSprite;
                sr.sharedMaterial = litMat;
                sr.sortingLayerName = "VFX";
                sr.sortingOrder = 10;

                if (spinController != null)
                {
                    Animator anim = visual.AddComponent<Animator>();
                    anim.runtimeAnimatorController = spinController;
                }

                DeathScytheEntity entity = root.AddComponent<DeathScytheEntity>();
                var so = new SerializedObject(entity);
                so.FindProperty("_visualTransform").objectReferenceValue = visual.transform;
                so.FindProperty("_hitboxWidthUnits").floatValue = DeathScytheEntity.DefaultHitboxWidthUnits;
                so.FindProperty("_hitboxHeightUnits").floatValue = DeathScytheEntity.DefaultHitboxHeightUnits;
                so.FindProperty("_perTargetCooldownSeconds").floatValue = DeathScytheEntity.DefaultPerTargetCooldownSeconds;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Death_Scythe.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildDeathSicklePrefab(BossDeathData data, Material litMat)
        {
            Sprite sickleSprite = LoadRequired<Sprite>(DeathArtRoot + "/AdeleSytheProjectile/lanceFaux_00.png");
            AnimatorController spinController = AssetDatabase.LoadAssetAtPath<AnimatorController>(BossAnimRoot + "/DeathSickle_Spin.controller");

            var root = new GameObject("Death_Sickle") { layer = EnemyLayer };
            try
            {
                Health health = root.AddComponent<Health>();
                var soHealth = new SerializedObject(health);
                soHealth.FindProperty("_maxHealth").intValue = 1;
                soHealth.FindProperty("_invulnerabilityAfterHit").floatValue = 0f;
                soHealth.ApplyModifiedPropertiesWithoutUndo();

                CircleCollider2D col = root.AddComponent<CircleCollider2D>();
                col.radius = DeathSickleEntity.DefaultRadiusUnits;
                col.isTrigger = true;

                Hurtbox hurtbox = root.AddComponent<Hurtbox>();
                var soHurtbox = new SerializedObject(hurtbox);
                soHurtbox.FindProperty("_health").objectReferenceValue = health;
                soHurtbox.ApplyModifiedPropertiesWithoutUndo();

                AudioSource audio = root.AddComponent<AudioSource>();
                Configure2DAudioSource(audio);

                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = sickleSprite;
                sr.sharedMaterial = litMat;
                sr.sortingLayerName = "Actors";
                sr.sortingOrder = 15;

                if (spinController != null)
                {
                    Animator anim = visual.AddComponent<Animator>();
                    anim.runtimeAnimatorController = spinController;
                }

                DeathSickleEntity sickle = root.AddComponent<DeathSickleEntity>();
                var soSickle = new SerializedObject(sickle);
                soSickle.FindProperty("_health").objectReferenceValue = health;
                soSickle.FindProperty("_spriteRenderer").objectReferenceValue = sr;
                soSickle.FindProperty("_hurtboxCollider").objectReferenceValue = col;
                soSickle.FindProperty("_sfxSource").objectReferenceValue = audio;
                soSickle.FindProperty("_spawnSfx").objectReferenceValue = data.Audio.SickleSpawnSfx;
                soSickle.FindProperty("_breakSfx").objectReferenceValue = data.Audio.SickleBreakSfx;
                soSickle.FindProperty("_breakVfx").objectReferenceValue = data.Vfx.ScytheDeleteVfx;
                soSickle.FindProperty("_radiusUnits").floatValue = DeathSickleEntity.DefaultRadiusUnits;
                soSickle.FindProperty("_fadeInSeconds").floatValue = DeathSickleEntity.DefaultFadeInSeconds;
                soSickle.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Death_Sickle.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildDeathChainPrefab(BossDeathData data, Material spriteLit)
        {
            Sprite linkSprite = LoadRequired<Sprite>(DeathArtRoot + "/ChainAndWall/RottingCorps0.png");
            Sprite handSprite = LoadRequired<Sprite>(DeathArtRoot + "/ChainAndWall/RottingHand.png");

            var root = new GameObject("Death_Chain");
            try
            {
                AudioSource audio = root.AddComponent<AudioSource>();
                Configure2DAudioSource(audio);

                var handGo = new GameObject("RottingHand");
                handGo.transform.SetParent(root.transform, false);
                SpriteRenderer handSr = handGo.AddComponent<SpriteRenderer>();
                handSr.sprite = handSprite;
                handSr.sharedMaterial = spriteLit;
                handSr.sortingLayerName = "VFX";
                handSr.sortingOrder = 121;

                DeathChainEntity chain = root.AddComponent<DeathChainEntity>();
                var so = new SerializedObject(chain);
                so.FindProperty("_linkSprite").objectReferenceValue = linkSprite;
                so.FindProperty("_handSprite").objectReferenceValue = handSprite;
                so.FindProperty("_handRenderer").objectReferenceValue = handSr;
                so.FindProperty("_sfxSource").objectReferenceValue = audio;
                so.FindProperty("_loopSfx").objectReferenceValue = data.Audio.ChainLoopSfx;
                so.FindProperty("_grabSfx").objectReferenceValue = data.Audio.ChainGrabSfx;
                so.FindProperty("_segmentSpacingUnits").floatValue = 0.75f;
                so.FindProperty("_sortingLayerName").stringValue = "VFX";
                so.FindProperty("_sortingOrder").intValue = 120;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Death_Chain.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildDeathHomingSoulPrefab(BossDeathData data, Material addMat)
        {
            Sprite soulSprite = LoadRequired<Sprite>(DeathArtRoot + "/FxAdele/FXAmesChercheuse0.png");

            var root = new GameObject("Death_HomingSoul");
            try
            {
                AudioSource audio = root.AddComponent<AudioSource>();
                Configure2DAudioSource(audio);

                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = soulSprite;
                sr.sharedMaterial = addMat;
                sr.sortingLayerName = "VFX";
                sr.sortingOrder = 20;

                HomingSoulProjectile proj = root.AddComponent<HomingSoulProjectile>();
                var so = new SerializedObject(proj);
                so.FindProperty("_radiusUnits").floatValue = HomingSoulProjectile.DefaultRadiusUnits;
                so.FindProperty("_dragPer30HzTick").floatValue = HomingSoulProjectile.DefaultDragPer30HzTick;
                so.FindProperty("_sfxSource").objectReferenceValue = audio;
                so.FindProperty("_hitSfx").objectReferenceValue = data.SoulShot.SfxHit;
                so.FindProperty("_hitVfx").objectReferenceValue = data.Vfx.SoulShardVfx;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Death_HomingSoul.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildDeathSoulOrbPrefab(Material addMat)
        {
            Sprite orbSprite = LoadRequired<Sprite>(DeathArtRoot + "/FxAdele/fxAmes/FXAmes_0000.png");

            var root = new GameObject("Death_SoulOrb");
            try
            {
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = orbSprite;
                sr.sharedMaterial = addMat;
                sr.sortingLayerName = "VFX";
                sr.sortingOrder = 25;

                root.AddComponent<SoulOrbEntity>();
                return SavePrefab(root, PrefabsRoot + "/Death_SoulOrb.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildDeathArenaWallPrefab(BossDeathData data, Material spriteLit)
        {
            var wallCorps = new Sprite[5];
            for (int i = 0; i < wallCorps.Length; i++)
            {
                wallCorps[i] = LoadRequired<Sprite>($"{DeathArtRoot}/ChainAndWall/WallCorps{i}.png");
            }

            Sprite wallHands = LoadRequired<Sprite>(DeathArtRoot + "/ChainAndWall/WallHands.png");

            var root = new GameObject("Death_ArenaWall") { layer = GroundLayer };
            try
            {
                BoxCollider2D col = root.AddComponent<BoxCollider2D>();
                col.size = new Vector2(1.5f, CeilingY);
                col.offset = new Vector2(0f, CeilingY * 0.5f);
                col.isTrigger = false;

                AudioSource audio = root.AddComponent<AudioSource>();
                Configure2DAudioSource(audio);

                var visualRoot = new GameObject("Visual");
                visualRoot.transform.SetParent(root.transform, false);

                const int SegmentCount = 10;
                float stepY = CeilingY / SegmentCount;
                for (int i = 0; i < SegmentCount; i++)
                {
                    var seg = new GameObject($"WallCorps_{i}");
                    seg.transform.SetParent(visualRoot.transform, false);
                    seg.transform.localPosition = new Vector3(0f, (i + 0.5f) * stepY, 0f);
                    SpriteRenderer sr = seg.AddComponent<SpriteRenderer>();
                    sr.sprite = wallCorps[i % wallCorps.Length];
                    sr.sharedMaterial = spriteLit;
                    sr.sortingLayerName = "Ground";
                    sr.sortingOrder = 5;
                }

                float[] handYs = { 2.5f, 7.5f, 12.0f };
                for (int i = 0; i < handYs.Length; i++)
                {
                    var hand = new GameObject($"WallHands_{i}");
                    hand.transform.SetParent(visualRoot.transform, false);
                    hand.transform.localPosition = new Vector3(0f, handYs[i], 0f);
                    SpriteRenderer sr = hand.AddComponent<SpriteRenderer>();
                    sr.sprite = wallHands;
                    sr.sharedMaterial = spriteLit;
                    sr.sortingLayerName = "Ground";
                    sr.sortingOrder = 6;
                }

                DeathArenaWall wall = root.AddComponent<DeathArenaWall>();
                var so = new SerializedObject(wall);
                so.FindProperty("_wallCollider").objectReferenceValue = col;
                so.FindProperty("_visualRoot").objectReferenceValue = visualRoot.transform;
                so.FindProperty("_audioSource").objectReferenceValue = audio;
                so.FindProperty("_closeSfx").objectReferenceValue = data.Audio.ArenaWallCloseSfx;
                so.FindProperty("_startClosed").boolValue = false;
                so.FindProperty("_slideDuration").floatValue = DeathArenaWall.DefaultSlideDuration;
                so.FindProperty("_openOffsetY").floatValue = 8f;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Death_ArenaWall.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildUiBossHealthBarPrefab(Font displayFont)
        {
            var root = new GameObject("UI_BossHealthBar", typeof(RectTransform));
            try
            {
                Canvas canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 15;

                CanvasScaler scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                root.AddComponent<GraphicRaycaster>();
                CanvasGroup cg = root.AddComponent<CanvasGroup>();
                cg.alpha = 0f;
                cg.blocksRaycasts = false;
                cg.interactable = false;

                // 4% safe insets (strictly inside [3.5%, 5%])
                GameObject safeArea = CreateUiChild(root.transform, "SafeAreaContainer", new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f));

                // Top-center gothic obsidian bar backplate (contrast >= 12:1 against warm bone typography)
                GameObject backplate = CreateUiChild(safeArea.transform, "BarBackplate", new Vector2(0.20f, 0.87f), new Vector2(0.80f, 0.98f));
                Image backImg = backplate.AddComponent<Image>();
                backImg.color = new Color32(14, 10, 18, 236);
                backImg.raycastTarget = false;
                Outline border = backplate.AddComponent<Outline>();
                border.effectColor = new Color32(176, 138, 64, 215);
                border.effectDistance = new Vector2(2f, -2f);

                GameObject nameGo = CreateUiChild(backplate.transform, "BossNameText", new Vector2(0.03f, 0.46f), new Vector2(0.68f, 0.94f));
                Text nameText = nameGo.AddComponent<Text>();
                nameText.font = displayFont;
                nameText.fontSize = 30;
                nameText.fontStyle = FontStyle.Bold;
                nameText.alignment = TextAnchor.MiddleLeft;
                nameText.color = new Color32(244, 234, 214, 255);
                nameText.text = "Death";
                nameText.raycastTarget = false;
                Shadow nameShadow = nameGo.AddComponent<Shadow>();
                nameShadow.effectColor = new Color32(0, 0, 0, 220);
                nameShadow.effectDistance = new Vector2(2f, -2f);

                GameObject valueGo = CreateUiChild(backplate.transform, "HealthValueText", new Vector2(0.68f, 0.46f), new Vector2(0.97f, 0.94f));
                Text valueText = valueGo.AddComponent<Text>();
                valueText.font = displayFont;
                valueText.fontSize = 22;
                valueText.alignment = TextAnchor.MiddleRight;
                valueText.color = new Color32(226, 212, 184, 255);
                valueText.text = "1350 / 1350";
                valueText.raycastTarget = false;

                GameObject trackGo = CreateUiChild(backplate.transform, "BarTrack", new Vector2(0.03f, 0.14f), new Vector2(0.97f, 0.40f));
                Image trackImg = trackGo.AddComponent<Image>();
                trackImg.color = new Color32(28, 18, 28, 255);
                trackImg.raycastTarget = false;

                GameObject trailGo = CreateUiChild(trackGo.transform, "TrailFill", Vector2.zero, Vector2.one);
                Image trailImg = trailGo.AddComponent<Image>();
                trailImg.color = new Color32(224, 146, 56, 255);
                trailImg.raycastTarget = false;

                GameObject fillGo = CreateUiChild(trackGo.transform, "Fill", Vector2.zero, Vector2.one);
                Image fillImg = fillGo.AddComponent<Image>();
                fillImg.color = new Color32(178, 24, 38, 255);
                fillImg.raycastTarget = false;

                BossHealthBarHud hud = root.AddComponent<BossHealthBarHud>();
                var so = new SerializedObject(hud);
                so.FindProperty("_canvasGroup").objectReferenceValue = cg;
                so.FindProperty("_fill").objectReferenceValue = fillGo.GetComponent<RectTransform>();
                so.FindProperty("_trailFill").objectReferenceValue = trailGo.GetComponent<RectTransform>();
                so.FindProperty("_nameText").objectReferenceValue = nameText;
                so.FindProperty("_valueText").objectReferenceValue = valueText;
                so.FindProperty("_titleFont").objectReferenceValue = displayFont;
                so.FindProperty("_fadeDuration").floatValue = BossHealthBarHud.DefaultFadeDuration;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/UI_BossHealthBar.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildBossDeathPrefab(BossDeathData data, Material litMat, BuiltPrefabs prefabs)
        {
            Sprite idleSprite = LoadRequired<Sprite>(DeathArtRoot + "/Adele/idle_00.png");
            AnimatorController controller = LoadRequired<AnimatorController>(BossControllerPath);

            var root = new GameObject("Boss_Death") { layer = EnemyLayer };
            try
            {
                Health health = root.AddComponent<Health>();
                var soHealth = new SerializedObject(health);
                soHealth.FindProperty("_maxHealth").intValue = data.MaxHealth;
                soHealth.FindProperty("_invulnerabilityAfterHit").floatValue = 0f;
                soHealth.ApplyModifiedPropertiesWithoutUndo();

                BoxCollider2D hurtboxCol = root.AddComponent<BoxCollider2D>();
                hurtboxCol.size = new Vector2(data.HitboxWidthUnits, data.HitboxHeightUnits);
                hurtboxCol.offset = Vector2.zero;
                hurtboxCol.isTrigger = true;

                Hurtbox hurtbox = root.AddComponent<Hurtbox>();
                var soHurtbox = new SerializedObject(hurtbox);
                soHurtbox.FindProperty("_health").objectReferenceValue = health;
                soHurtbox.ApplyModifiedPropertiesWithoutUndo();

                AudioSource audio = root.AddComponent<AudioSource>();
                Configure2DAudioSource(audio);

                // Visual child anchored strictly at footY = (0, -2.0625, 0) under centerPos root
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = new Vector3(0f, -data.HitboxHalfHeightUnits, 0f);

                SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = idleSprite;
                sr.sharedMaterial = litMat;
                sr.sortingLayerName = "Actors";
                sr.sortingOrder = 10;

                Animator animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;

                var chestAnchor = new GameObject("ChestAnchor");
                chestAnchor.transform.SetParent(root.transform, false);
                chestAnchor.transform.localPosition = new Vector3(0f, 0.75f, 0f);

                DeathBossController boss = root.AddComponent<DeathBossController>();
                var soBoss = new SerializedObject(boss);
                soBoss.FindProperty("_data").objectReferenceValue = data;
                soBoss.FindProperty("_health").objectReferenceValue = health;
                soBoss.FindProperty("_visualAnimator").objectReferenceValue = animator;
                soBoss.FindProperty("_visualRenderer").objectReferenceValue = sr;
                soBoss.FindProperty("_hurtboxCollider").objectReferenceValue = hurtboxCol;
                soBoss.FindProperty("_sfxSource").objectReferenceValue = audio;
                soBoss.FindProperty("_playerTargetMask").intValue = 1 << PlayerLayer;
                soBoss.FindProperty("_scythePrefab").objectReferenceValue = prefabs.DeathScythe.GetComponent<DeathScytheEntity>();
                soBoss.FindProperty("_sicklePrefab").objectReferenceValue = prefabs.DeathSickle.GetComponent<DeathSickleEntity>();
                soBoss.FindProperty("_chainPrefab").objectReferenceValue = prefabs.DeathChain.GetComponent<DeathChainEntity>();
                soBoss.FindProperty("_homingSoulPrefab").objectReferenceValue = prefabs.DeathHomingSoul.GetComponent<HomingSoulProjectile>();
                soBoss.FindProperty("_soulOrbPrefab").objectReferenceValue = prefabs.DeathSoulOrb.GetComponent<SoulOrbEntity>();
                soBoss.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Boss_Death.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildDeathArenaScene()
        {
            // Create empty scene FIRST, then load all assets so Single-mode NewScene never unloads them!
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BossDeathData data = LoadRequired<BossDeathData>(BossDataPath);
            Material addMat = LoadRequired<Material>(BossAddMatPath);
            Material spriteLit = LoadRequired<Material>(SpriteLitMatPath);
            Material spriteUnlit = LoadRequired<Material>(SpriteUnlitMatPath);
            Font displayFont = LoadRequired<Font>(DisplayFontPath);
            Font bodyFont = LoadRequired<Font>(BodyFontPath);
            var prefabs = new BuiltPrefabs
            {
                BossDeath = LoadRequired<GameObject>(PrefabsRoot + "/Boss_Death.prefab"),
                DeathScythe = LoadRequired<GameObject>(PrefabsRoot + "/Death_Scythe.prefab"),
                DeathSickle = LoadRequired<GameObject>(PrefabsRoot + "/Death_Sickle.prefab"),
                DeathChain = LoadRequired<GameObject>(PrefabsRoot + "/Death_Chain.prefab"),
                DeathHomingSoul = LoadRequired<GameObject>(PrefabsRoot + "/Death_HomingSoul.prefab"),
                DeathSoulOrb = LoadRequired<GameObject>(PrefabsRoot + "/Death_SoulOrb.prefab"),
                DeathArenaWall = LoadRequired<GameObject>(PrefabsRoot + "/Death_ArenaWall.prefab"),
                UiBossHealthBar = LoadRequired<GameObject>(PrefabsRoot + "/UI_BossHealthBar.prefab")
            };

            // 1. Lighting & Post-Processing
            var globalLightGo = new GameObject("Global Light 2D");
            Light2D globalLight = globalLightGo.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.intensity = 0.92f;
            globalLight.color = new Color(0.76f, 0.80f, 0.95f, 1f);

            VolumeProfile postProfile = LoadRequired<VolumeProfile>(PostProcessProfilePath);
            var volGo = new GameObject("Global Volume") { layer = 0 };
            Volume globalVol = volGo.AddComponent<Volume>();
            globalVol.isGlobal = true;
            globalVol.priority = 0f;
            globalVol.weight = 1f;
            globalVol.sharedProfile = postProfile;

            // 2. Main Camera + CameraFollow2D (dark gothic twilight #181626, sum=84 < 90, never #314D79)
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.position = new Vector3(-19f, 2.5f, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.0f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(24, 22, 38, 255);
            camGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask |= 1 << 0;
            CameraFollow2D camFollow = camGo.AddComponent<CameraFollow2D>();

            // 3. GothicDungeon 24 PPU 3-room architecture + solid Ground=6 geometry
            BuildGothicArchitectureAndColliders(spriteLit);
            BuildArenaAccentLights();

            // 4. Parallax Sky (6 sliced skeleton.png regions) + 6 animated adeleArena FX layers
            BuildParallaxSkyAndFxLayers(camGo.transform, addMat, spriteUnlit);

            // 5. VfxSpawner, HitStop, CombatAudioHub, Systems
            VfxDefinition[] allBossVfx = LoadAllBossVfx();
            var vfxGo = new GameObject("VfxSpawner");
            VfxSpawner vfxSpawner = vfxGo.AddComponent<VfxSpawner>();
            var soVfx = new SerializedObject(vfxSpawner);
            SerializedProperty prewarmProp = soVfx.FindProperty("_prewarm");
            prewarmProp.arraySize = allBossVfx.Length;
            for (int i = 0; i < allBossVfx.Length; i++)
            {
                prewarmProp.GetArrayElementAtIndex(i).objectReferenceValue = allBossVfx[i];
            }

            soVfx.ApplyModifiedPropertiesWithoutUndo();

            var audioHubGo = new GameObject("CombatAudioHub");
            audioHubGo.AddComponent<CombatAudioHub>();

            var systemsGo = new GameObject("Systems");
            HitStop hitStop = systemsGo.AddComponent<HitStop>();
            RunSession runSession = systemsGo.AddComponent<RunSession>();
            RunSceneRestart runRestart = systemsGo.AddComponent<RunSceneRestart>();
            BossEncounterController encounter = systemsGo.AddComponent<BossEncounterController>();

            AudioSource musicIntroSrc = CreateChildAudioSource(systemsGo.transform, "MusicIntroSource", loop: false, volume: 0.75f);
            AudioSource musicLoopSrc = CreateChildAudioSource(systemsGo.transform, "MusicLoopSource", loop: true, volume: 0.75f);
            AudioSource encounterSfxSrc = CreateChildAudioSource(systemsGo.transform, "EncounterSfxSource", loop: false, volume: 1.0f);
            AudioSource ambienceSrc = CreateChildAudioSource(systemsGo.transform, "ArenaAmbienceSource", loop: true, volume: 0.45f);
            ambienceSrc.clip = data.Audio.ArenaAmbienceMusic;
            ambienceSrc.playOnAwake = true;

            // 6. Player instance at DAEntrance (-19, 0, 0), _autoRespawn = false, _spawnHead = null
            GameObject playerPrefab = LoadRequired<GameObject>(PlayerPrefabPath);
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.name = "Player";
            playerGo.transform.position = new Vector3(-19.0f, FloorY, 0f);
            playerGo.transform.localScale = Vector3.one;

            // Match Main_Level & NhaGiamGiengChuong: promote Player renderers from Default (index 0) to Actors (index 5)
            // so the Player renders strictly in front of ParallaxFar, ParallaxMid, Background, and Ground layers.
            foreach (SpriteRenderer sr in playerGo.GetComponentsInChildren<SpriteRenderer>(true))
            {
                sr.sortingLayerName = "Actors";
            }

            foreach (ParticleSystemRenderer psr in playerGo.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                psr.sortingLayerName = "Actors";
            }

            PlayerController playerCtrl = playerGo.GetComponent<PlayerController>();
            PlayerInputReader playerInput = playerGo.GetComponent<PlayerInputReader>();
            Health playerHealth = playerGo.GetComponent<Health>();
            PlayerBow playerBow = playerGo.GetComponentInChildren<PlayerBow>(true);

            var soPlayer = new SerializedObject(playerCtrl);
            soPlayer.FindProperty("_autoRespawn").boolValue = false;
            soPlayer.FindProperty("_spawnHead").objectReferenceValue = null;
            soPlayer.ApplyModifiedPropertiesWithoutUndo();

            PlayerSpawnHead spawnHeadComp = playerGo.GetComponentInChildren<PlayerSpawnHead>(true);
            if (spawnHeadComp != null)
            {
                spawnHeadComp.gameObject.SetActive(false);
            }

            PlayerVfx playerVfx = playerGo.GetComponentInChildren<PlayerVfx>(true);
            if (playerVfx != null)
            {
                var soPvfx = new SerializedObject(playerVfx);
                soPvfx.FindProperty("_spawner").objectReferenceValue = vfxSpawner;
                soPvfx.ApplyModifiedPropertiesWithoutUndo();
            }

            PlayerFeedback playerFeedback = playerGo.GetComponentInChildren<PlayerFeedback>(true);
            if (playerFeedback != null)
            {
                var soFb = new SerializedObject(playerFeedback);
                soFb.FindProperty("_camera").objectReferenceValue = camFollow;
                soFb.FindProperty("_hitStop").objectReferenceValue = hitStop;
                soFb.ApplyModifiedPropertiesWithoutUndo();
            }

            var soCam = new SerializedObject(camFollow);
            soCam.FindProperty("_target").objectReferenceValue = playerGo.transform;
            soCam.FindProperty("_offset").vector2Value = new Vector2(0f, 1.8f);
            soCam.FindProperty("_deadzone").vector2Value = new Vector2(0.6f, 0.4f);
            soCam.FindProperty("_smoothTime").floatValue = 0.12f;
            soCam.FindProperty("_useBounds").boolValue = true;
            soCam.FindProperty("_bounds").rectValue = new Rect(-26f, -2.5f, 52f, 19.5f);
            soCam.ApplyModifiedPropertiesWithoutUndo();

            var soRun = new SerializedObject(runSession);
            soRun.FindProperty("_playerHealth").objectReferenceValue = playerHealth;
            soRun.ApplyModifiedPropertiesWithoutUndo();

            // 7. DeathArenaBounds + 3 Room Markers + 8 Destinations + RoomDeathTrigger
            DeathArenaBounds bounds = BuildArenaBoundsAndMarkers();

            // 8. LeftArenaWall, RightArenaWall, BossDoor (starts closed Ground=6), DAExit (collider starts disabled)
            DeathArenaWall leftWall = InstantiateArenaWall(prefabs.DeathArenaWall, "LeftArenaWall", new Vector3(ArenaLeftX - 0.75f, FloorY, 0f), startClosed: false);
            DeathArenaWall rightWall = InstantiateArenaWall(prefabs.DeathArenaWall, "RightArenaWall", new Vector3(ArenaRightX + 0.75f, FloorY, 0f), startClosed: false);
            DeathArenaWall bossDoorWall = InstantiateArenaWall(prefabs.DeathArenaWall, "BossDoor", new Vector3(ArenaRightX + 1.75f, FloorY, 0f), startClosed: true);

            var exitGo = new GameObject("DAExit");
            exitGo.transform.position = new Vector3(21.0f, FloorY + 1.75f, 0f);
            BoxCollider2D exitCol = exitGo.AddComponent<BoxCollider2D>();
            exitCol.size = new Vector2(2.4f, 3.5f);
            exitCol.isTrigger = true;
            exitCol.enabled = false;
            LevelExitTrigger exitTrigger = exitGo.AddComponent<LevelExitTrigger>();
            var soExit = new SerializedObject(exitTrigger);
            soExit.FindProperty("_session").objectReferenceValue = runSession;
            soExit.ApplyModifiedPropertiesWithoutUndo();

            // Intro Shadows (AdeleShadow_background & AdeleShadow_foreground)
            Transform shadowBg = CreateIntroShadow("AdeleShadow_background", DeathArtRoot + "/FxAdele/AdeleShadow_background.png", spriteUnlit, "Background", 2);
            Transform shadowFg = CreateIntroShadow("AdeleShadow_foreground", DeathArtRoot + "/FxAdele/AdeleShadow_foreground.png", spriteUnlit, "Foreground", 5);

            // 9. Four Distinct Root Canvases + Cinematic Overlays Canvas + EventSystem
            // 9a. PlayerHUD (Root Canvas #1)
            GameObject playerHudPrefab = LoadRequired<GameObject>(PlayerHudPrefabPath);
            var playerHudGo = (GameObject)PrefabUtility.InstantiatePrefab(playerHudPrefab);
            playerHudGo.name = "PlayerHUD";
            PlayerHealthHud healthHud = playerHudGo.GetComponentInChildren<PlayerHealthHud>(true);
            if (healthHud != null)
            {
                var soHh = new SerializedObject(healthHud);
                soHh.FindProperty("_health").objectReferenceValue = playerHealth;
                soHh.ApplyModifiedPropertiesWithoutUndo();
            }

            PlayerEquipmentHud equipHud = playerHudGo.GetComponentInChildren<PlayerEquipmentHud>(true);
            if (equipHud != null)
            {
                var soEh = new SerializedObject(equipHud);
                soEh.FindProperty("_player").objectReferenceValue = playerCtrl;
                soEh.FindProperty("_bow").objectReferenceValue = playerBow;
                soEh.ApplyModifiedPropertiesWithoutUndo();
            }

            DarkFantasyHud darkHud = playerHudGo.GetComponent<DarkFantasyHud>();
            if (darkHud != null)
            {
                var soDh = new SerializedObject(darkHud);
                soDh.FindProperty("_customSerifFont").objectReferenceValue = displayFont;
                soDh.ApplyModifiedPropertiesWithoutUndo();
            }

            // 9b. UI_BossHealthBar (Root Canvas #2)
            var bossHudGo = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.UiBossHealthBar);
            bossHudGo.name = "UI_BossHealthBar";
            BossHealthBarHud bossHealthHud = bossHudGo.GetComponent<BossHealthBarHud>();

            // 9c. DefeatScreen (Root Canvas #3, crimson_pro_bold.ttf + Boss Death Vietnamese victory override)
            DefeatScreen defeatScreen = CreateDefeatScreenRoot(runSession, displayFont, bodyFont);
            var soRestart = new SerializedObject(runRestart);
            soRestart.FindProperty("_screen").objectReferenceValue = defeatScreen;
            soRestart.ApplyModifiedPropertiesWithoutUndo();

            // 9d. BossScreenFadeOverlay (Root Canvas #4)
            BossScreenFadeOverlay fadeOverlay = CreateBossScreenFadeOverlayRoot(hitStop);

            // 9e. BossCinematicOverlays (UltiDarkness + BossScreenFlashOverlay + BossTitleCard)
            CreateCinematicOverlaysCanvas(
                displayFont,
                bodyFont,
                out BossScreenFlashOverlay flashOverlay,
                out CanvasGroup ultiDarknessGroup,
                out GameObject ultiDarknessObj,
                out CanvasGroup titleCardGroup);

            // 9f. EventSystem (UI input module wired to InputSystem_Actions)
            CreateEventSystemRoot();

            // 10. Boss_Death prefab instance wired to scene
            var bossGo = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.BossDeath);
            bossGo.name = "Boss_Death";
            bossGo.transform.position = new Vector3(bounds.BossSpotPosition.x, bounds.BossSpotPosition.y, 0f);
            DeathBossController bossCtrl = bossGo.GetComponent<DeathBossController>();

            var soBoss = new SerializedObject(bossCtrl);
            soBoss.FindProperty("_bounds").objectReferenceValue = bounds;
            soBoss.FindProperty("_player").objectReferenceValue = playerCtrl;
            soBoss.FindProperty("_vfx").objectReferenceValue = vfxSpawner;
            soBoss.FindProperty("_hitStop").objectReferenceValue = hitStop;
            soBoss.FindProperty("_cameraFollow").objectReferenceValue = camFollow;
            soBoss.FindProperty("_bossHealthBarHud").objectReferenceValue = bossHealthHud;
            soBoss.FindProperty("_screenFlashOverlay").objectReferenceValue = flashOverlay;
            soBoss.FindProperty("_ultiDarkness").objectReferenceValue = ultiDarknessGroup;
            SerializedProperty wallsProp = soBoss.FindProperty("_arenaWalls");
            wallsProp.arraySize = 2;
            wallsProp.GetArrayElementAtIndex(0).objectReferenceValue = leftWall;
            wallsProp.GetArrayElementAtIndex(1).objectReferenceValue = rightWall;
            soBoss.FindProperty("_bossDoor").objectReferenceValue = bossDoorWall.GetComponent<BoxCollider2D>();
            soBoss.FindProperty("_runSession").objectReferenceValue = runSession;
            soBoss.ApplyModifiedPropertiesWithoutUndo();

            // 11. Wire BossEncounterController
            var soEnc = new SerializedObject(encounter);
            SerializedProperty phasesProp = soEnc.FindProperty("_phaseBehaviours");
            phasesProp.arraySize = 1;
            phasesProp.GetArrayElementAtIndex(0).objectReferenceValue = bossCtrl;
            soEnc.FindProperty("_data").objectReferenceValue = data;
            soEnc.FindProperty("_runSession").objectReferenceValue = runSession;
            soEnc.FindProperty("_player").objectReferenceValue = playerCtrl;
            soEnc.FindProperty("_playerInput").objectReferenceValue = playerInput;
            soEnc.FindProperty("_bounds").objectReferenceValue = bounds;
            soEnc.FindProperty("_cameraFollow").objectReferenceValue = camFollow;
            soEnc.FindProperty("_hitStop").objectReferenceValue = hitStop;
            soEnc.FindProperty("_vfxSpawner").objectReferenceValue = vfxSpawner;
            soEnc.FindProperty("_leftArenaWall").objectReferenceValue = leftWall;
            soEnc.FindProperty("_rightArenaWall").objectReferenceValue = rightWall;
            soEnc.FindProperty("_bossDoorWall").objectReferenceValue = bossDoorWall;
            soEnc.FindProperty("_bossDoorCollider").objectReferenceValue = bossDoorWall.GetComponent<BoxCollider2D>();
            soEnc.FindProperty("_bossDoorVisual").objectReferenceValue = bossDoorWall.transform.Find("Visual")?.gameObject;
            soEnc.FindProperty("_exitTrigger").objectReferenceValue = exitTrigger;
            soEnc.FindProperty("_bossHealthBarHud").objectReferenceValue = bossHealthHud;
            soEnc.FindProperty("_fadeOverlay").objectReferenceValue = fadeOverlay;
            soEnc.FindProperty("_flashOverlay").objectReferenceValue = flashOverlay;
            soEnc.FindProperty("_ultiDarknessOverlay").objectReferenceValue = ultiDarknessGroup;
            soEnc.FindProperty("_ultiDarknessObject").objectReferenceValue = ultiDarknessObj;
            soEnc.FindProperty("_bossTitleCanvasGroup").objectReferenceValue = titleCardGroup;
            soEnc.FindProperty("_chainPrefab").objectReferenceValue = prefabs.DeathChain.GetComponent<DeathChainEntity>();
            soEnc.FindProperty("_shadowBackground").objectReferenceValue = shadowBg;
            soEnc.FindProperty("_shadowForeground").objectReferenceValue = shadowFg;
            soEnc.FindProperty("_musicIntroSource").objectReferenceValue = musicIntroSrc;
            soEnc.FindProperty("_musicLoopSource").objectReferenceValue = musicLoopSrc;
            soEnc.FindProperty("_sfxSource").objectReferenceValue = encounterSfxSrc;
            soEnc.FindProperty("_arrivalDiveSpeed").floatValue = EnterDeathArenaSequence.DefaultDiveSpeed;
            soEnc.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, DeathArenaScenePath))
            {
                throw new InvalidOperationException($"Failed to save {DeathArenaScenePath}.");
            }
        }

        private static void BuildGothicArchitectureAndColliders(Material spriteLit)
        {
            var archRoot = new GameObject("DeathArena_Architecture");

            // Exact flat floor/ceiling/outer solid colliders on layer Ground (6)
            var collidersRoot = new GameObject("SolidColliders");
            collidersRoot.transform.SetParent(archRoot.transform, false);

            CreateSolidGroundBox(collidersRoot.transform, "ArenaFloor", new Vector2(0f, -2f), new Vector2(64f, 4f));
            CreateSolidGroundBox(collidersRoot.transform, "ArenaCeiling", new Vector2(0f, CeilingY + 2f), new Vector2(64f, 4f));
            CreateSolidGroundBox(collidersRoot.transform, "OuterWallLeft", new Vector2(-28f, 7.5f), new Vector2(4f, 23f));
            CreateSolidGroundBox(collidersRoot.transform, "OuterWallRight", new Vector2(28f, 7.5f), new Vector2(4f, 23f));

            // 24 PPU GothicDungeon Tilemap visuals
            var gridGo = new GameObject("GothicGrid");
            gridGo.transform.SetParent(archRoot.transform, false);
            Grid grid = gridGo.AddComponent<Grid>();
            grid.cellSize = new Vector3(1f, 1f, 0f);

            TileBase[] topRowTiles = LoadTileSeries(GothicTilesRoot + "/Terrain", "MasonryRow1_", 6);
            TileBase[] midRowTiles = LoadTileSeries(GothicTilesRoot + "/Terrain", "MasonryRow2_", 6);
            TileBase[] deepRowTiles = LoadTileSeries(GothicTilesRoot + "/Terrain", "MasonryRow3_", 6);
            TileBase[] wallPanelTiles = LoadTileSeries(GothicTilesRoot + "/Architecture", "WallPanel_", 6);
            TileBase[] pillarTiles = LoadTileSeries(GothicTilesRoot + "/Architecture", "Pillar_", 4);
            TileBase[] doorFrameTiles = LoadTileSeries(GothicTilesRoot + "/Architecture", "DoorFrame_", 4);

            // Background gothic masonry framing DAEntrance & DAExit while keeping DAMiddle sky bay open
            var bgGo = new GameObject("BackgroundMasonry");
            bgGo.transform.SetParent(gridGo.transform, false);
            Tilemap bgMap = bgGo.AddComponent<Tilemap>();
            TilemapRenderer bgRenderer = bgGo.AddComponent<TilemapRenderer>();
            bgRenderer.sharedMaterial = spriteLit;
            bgRenderer.sortingLayerName = "Background";
            bgRenderer.sortingOrder = -2;
            bgMap.color = new Color(0.84f, 0.85f, 0.94f, 1f);

            if (wallPanelTiles.Length > 0)
            {
                for (int y = 0; y < 15; y++)
                {
                    for (int x = -26; x <= -13; x++)
                    {
                        bgMap.SetTile(new Vector3Int(x, y, 0), wallPanelTiles[Mathf.Abs(x * 3 + y) % wallPanelTiles.Length]);
                    }

                    for (int x = 13; x <= 25; x++)
                    {
                        bgMap.SetTile(new Vector3Int(x, y, 0), wallPanelTiles[Mathf.Abs(x * 3 + y) % wallPanelTiles.Length]);
                    }
                }
            }

            if (pillarTiles.Length > 0)
            {
                int[] pillarXs = { -13, -6, 6, 13 };
                for (int p = 0; p < pillarXs.Length; p++)
                {
                    for (int y = 0; y < 15; y++)
                    {
                        bgMap.SetTile(new Vector3Int(pillarXs[p], y, 0), pillarTiles[y % pillarTiles.Length]);
                    }
                }
            }

            if (doorFrameTiles.Length > 0)
            {
                for (int y = 0; y < 4; y++)
                {
                    bgMap.SetTile(new Vector3Int(20, y, 0), doorFrameTiles[y % doorFrameTiles.Length]);
                    bgMap.SetTile(new Vector3Int(22, y, 0), doorFrameTiles[(y + 1) % doorFrameTiles.Length]);
                }
            }

            // Solid foreground floor, ceiling & side enclosure masonry
            var solidGo = new GameObject("SolidMasonry") { layer = GroundLayer };
            solidGo.transform.SetParent(gridGo.transform, false);
            Tilemap solidMap = solidGo.AddComponent<Tilemap>();
            TilemapRenderer solidRenderer = solidGo.AddComponent<TilemapRenderer>();
            solidRenderer.sharedMaterial = spriteLit;
            solidRenderer.sortingLayerName = "Ground";
            solidRenderer.sortingOrder = 0;

            for (int x = -30; x <= 29; x++)
            {
                if (topRowTiles.Length > 0)
                {
                    solidMap.SetTile(new Vector3Int(x, -1, 0), topRowTiles[Mathf.Abs(x) % topRowTiles.Length]);
                }

                for (int y = -4; y <= -2; y++)
                {
                    TileBase[] bank = y == -2 && midRowTiles.Length > 0 ? midRowTiles : deepRowTiles;
                    if (bank.Length > 0)
                    {
                        solidMap.SetTile(new Vector3Int(x, y, 0), bank[Mathf.Abs(x + y) % bank.Length]);
                    }
                }

                for (int y = 15; y <= 18; y++)
                {
                    TileBase[] bank = y == 15 && midRowTiles.Length > 0 ? midRowTiles : deepRowTiles;
                    if (bank.Length > 0)
                    {
                        solidMap.SetTile(new Vector3Int(x, y, 0), bank[Mathf.Abs(x + y) % bank.Length]);
                    }
                }
            }

            for (int y = 0; y < 15; y++)
            {
                for (int x = -30; x <= -27; x++)
                {
                    if (midRowTiles.Length > 0)
                    {
                        solidMap.SetTile(new Vector3Int(x, y, 0), midRowTiles[Mathf.Abs(x + y) % midRowTiles.Length]);
                    }
                }

                for (int x = 26; x <= 29; x++)
                {
                    if (midRowTiles.Length > 0)
                    {
                        solidMap.SetTile(new Vector3Int(x, y, 0), midRowTiles[Mathf.Abs(x + y) % midRowTiles.Length]);
                    }
                }
            }
        }

        private static void BuildArenaAccentLights()
        {
            var lightsRoot = new GameObject("DeathArena_Lights");
            int[] allowedLayers =
            {
                SortingLayer.NameToID("Background"),
                SortingLayer.NameToID("Ground"),
                SortingLayer.NameToID("Actors"),
                SortingLayer.NameToID("VFX")
            };

            CreateAccentPointLight(lightsRoot.transform, "Light_EntranceSconce", new Vector3(-19f, 4.5f, 0f), new Color(0.55f, 0.88f, 1f, 1f), 1.65f, 13f, allowedLayers);
            CreateAccentPointLight(lightsRoot.transform, "Light_ArenaLeft", new Vector3(-9.0f, 5.5f, 0f), new Color(0.58f, 0.78f, 1f, 1f), 1.55f, 14f, allowedLayers);
            CreateAccentPointLight(lightsRoot.transform, "Light_ArenaCenter", new Vector3(0.0f, 6.0f, 0f), new Color(0.56f, 0.68f, 0.96f, 1f), 1.05f, 14f, allowedLayers);
            CreateAccentPointLight(lightsRoot.transform, "Light_ArenaRight", new Vector3(9.0f, 5.5f, 0f), new Color(0.72f, 0.60f, 1f, 1f), 1.55f, 14f, allowedLayers);
            CreateAccentPointLight(lightsRoot.transform, "Light_ExitBeacon", new Vector3(20.5f, 4.0f, 0f), new Color(1.0f, 0.84f, 0.52f, 1f), 2.0f, 13f, allowedLayers);
        }

        private static void CreateAccentPointLight(
            Transform parent,
            string name,
            Vector3 position,
            Color color,
            float intensity,
            float outerRadius,
            int[] targetSortingLayers)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            Light2D light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.pointLightInnerRadius = outerRadius * 0.25f;
            light.pointLightOuterRadius = outerRadius;
            light.falloffIntensity = 0.65f;

            var so = new SerializedObject(light);
            SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
            if (layersProp != null)
            {
                layersProp.arraySize = targetSortingLayers.Length;
                for (int i = 0; i < targetSortingLayers.Length; i++)
                {
                    layersProp.GetArrayElementAtIndex(i).intValue = targetSortingLayers[i];
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BuildParallaxSkyAndFxLayers(Transform cameraTransform, Material addMat, Material spriteUnlit)
        {
            var parallaxRoot = new GameObject("DeathArena_Parallax");

            // 1. 2D Sky from 6 sliced regions of skeleton.png (NEVER unsliced 2048x2048!)
            Sprite[] skySprites = AssetDatabase.LoadAllAssetsAtPath(SkeletonSkyPath).OfType<Sprite>().ToArray();
            var skyByName = skySprites.ToDictionary(s => s.name, StringComparer.Ordinal);
            if (skyByName.Count < 6)
            {
                throw new InvalidOperationException($"skeleton.png expected 6 sliced sub-sprites, found {skyByName.Count}.");
            }

            var skyRoot = new GameObject("Sky_Skeleton");
            skyRoot.transform.SetParent(parallaxRoot.transform, false);
            skyRoot.transform.position = new Vector3(0f, 8.0f, 0f);
            ParallaxLayer2D skyParallax = skyRoot.AddComponent<ParallaxLayer2D>();
            skyParallax.Configure(cameraTransform, new Vector2(0.12f, 0.04f), wrapWidthUnits: 0f, pixelSnap: true, pixelsPerUnit: 32f);

            var skyPlacements = new[]
            {
                (name: "vortex", pos: new Vector3(0f, 3.0f, 0f), scale: 1.0f, order: -20, tint: new Color(0.76f, 0.82f, 0.98f, 0.92f)),
                (name: "cloud0", pos: new Vector3(-11f, -0.5f, 0f), scale: 0.9f, order: -18, tint: new Color(0.66f, 0.72f, 0.92f, 0.86f)),
                (name: "cloud1", pos: new Vector3(11.5f, 1.5f, 0f), scale: 0.9f, order: -17, tint: new Color(0.66f, 0.72f, 0.92f, 0.86f)),
                (name: "cloud2", pos: new Vector3(-4.5f, -2.5f, 0f), scale: 0.85f, order: -16, tint: new Color(0.62f, 0.68f, 0.88f, 0.80f)),
                (name: "cloud4", pos: new Vector3(6.5f, -1.8f, 0f), scale: 0.85f, order: -15, tint: new Color(0.62f, 0.68f, 0.88f, 0.80f)),
                (name: "cloud5", pos: new Vector3(-1.5f, 5.0f, 0f), scale: 1.0f, order: -14, tint: new Color(0.74f, 0.80f, 0.96f, 0.84f))
            };

            for (int i = 0; i < skyPlacements.Length; i++)
            {
                var p = skyPlacements[i];
                if (!skyByName.TryGetValue(p.name, out Sprite sp))
                {
                    throw new InvalidOperationException($"Missing sliced sky sprite '{p.name}' on {SkeletonSkyPath}.");
                }

                var piece = new GameObject($"Sky_{p.name}");
                piece.transform.SetParent(skyRoot.transform, false);
                piece.transform.localPosition = p.pos;
                piece.transform.localScale = Vector3.one * p.scale;

                SpriteRenderer sr = piece.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.sharedMaterial = spriteUnlit;
                sr.sortingLayerName = "ParallaxFar";
                sr.sortingOrder = p.order;
                sr.color = p.tint;
            }

            // 2. All 6 animated adeleArena parallax FX layers matching CDB scrollX / alpha / Add blendMode
            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform,
                "DeathArena_glowFX",
                cameraTransform,
                scrollX: 0.37f,
                alpha: 0.2f,
                animSpeed: 0.2f,
                material: addMat,
                sortingOrderBase: 1,
                position: new Vector3(0f, 6.2f, 0f),
                clipGroups: new[] { "fx_glow" });

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform,
                "DeathArena_fogFX",
                cameraTransform,
                scrollX: 0.36f,
                alpha: 0.4f,
                animSpeed: 0.2f,
                material: spriteUnlit,
                sortingOrderBase: 2,
                position: new Vector3(0f, 5.0f, 0f),
                clipGroups: new[] { "fx_fog1", "fx_fog2" });

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform,
                "DeathArena_ghostFX",
                cameraTransform,
                scrollX: 0.37f,
                alpha: 0.7f,
                animSpeed: 0.4f,
                material: spriteUnlit,
                sortingOrderBase: 4,
                position: new Vector3(0f, 6.0f, 0f),
                clipGroups: new[] { "fx_ghost1" });

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform,
                "DeathArena_phantomFX",
                cameraTransform,
                scrollX: 0.38f,
                alpha: 0.6f,
                animSpeed: 0.3f,
                material: spriteUnlit,
                sortingOrderBase: 5,
                position: new Vector3(0f, 6.2f, 0f),
                clipGroups: new[] { "fx_phantom" });

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform,
                "DeathArena_spectreFX",
                cameraTransform,
                scrollX: 0.39f,
                alpha: 0.2f,
                animSpeed: 0.3f,
                material: addMat,
                sortingOrderBase: 6,
                position: new Vector3(0f, 6.4f, 0f),
                clipGroups: new[] { "fx_spectre1", "fx_spectre2" });

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform,
                "DeathArena_spectreLoopFX",
                cameraTransform,
                scrollX: 0.39f,
                alpha: 0.5f,
                animSpeed: 0.2f,
                material: spriteUnlit,
                sortingOrderBase: 8,
                position: new Vector3(0f, 6.4f, 0f),
                clipGroups: new[] { "fx_spectre3" });
        }

        private static void CreateAnimatedParallaxFxLayer(
            Transform parent,
            string layerName,
            Transform cameraTransform,
            float scrollX,
            float alpha,
            float animSpeed,
            Material material,
            int sortingOrderBase,
            Vector3 position,
            string[] clipGroups)
        {
            var layerGo = new GameObject(layerName);
            layerGo.transform.SetParent(parent, false);
            layerGo.transform.position = position;

            ParallaxLayer2D parallax = layerGo.AddComponent<ParallaxLayer2D>();
            parallax.Configure(cameraTransform, new Vector2(scrollX, 0f), wrapWidthUnits: 0f, pixelSnap: true, pixelsPerUnit: 32f);

            for (int i = 0; i < clipGroups.Length; i++)
            {
                string group = clipGroups[i];
                string spritePath = $"{ArenaArtRoot}/FxGhost/{group}_0000.png";
                Sprite firstFrame = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (firstFrame == null)
                {
                    string[] matches = AssetDatabase.FindAssets(group, new[] { ArenaArtRoot + "/FxGhost" });
                    for (int m = 0; m < matches.Length; m++)
                    {
                        string candidatePath = AssetDatabase.GUIDToAssetPath(matches[m]);
                        if (!candidatePath.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                        {
                            firstFrame = AssetDatabase.LoadAssetAtPath<Sprite>(candidatePath);
                            if (firstFrame != null)
                            {
                                break;
                            }
                        }
                    }
                }

                if (firstFrame == null)
                {
                    throw new InvalidOperationException($"Missing first frame sprite for parallax group '{group}'.");
                }

                AnimatorController controller = LoadRequired<AnimatorController>($"{BossAnimRoot}/Arena_{group}.controller");

                var fxChild = new GameObject(group);
                fxChild.transform.SetParent(layerGo.transform, false);
                fxChild.transform.localPosition = new Vector3((i - (clipGroups.Length - 1) * 0.5f) * 2.0f, 0f, 0f);
                fxChild.transform.localScale = Vector3.one * 1.15f;

                SpriteRenderer sr = fxChild.AddComponent<SpriteRenderer>();
                sr.sprite = firstFrame;
                sr.sharedMaterial = material;
                sr.sortingLayerName = "ParallaxMid";
                sr.sortingOrder = sortingOrderBase + i;
                sr.color = new Color(1f, 1f, 1f, alpha);

                Animator anim = fxChild.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.speed = animSpeed;
            }
        }

        private static DeathArenaBounds BuildArenaBoundsAndMarkers()
        {
            var root = new GameObject("DeathArenaBounds");
            DeathArenaBounds bounds = root.AddComponent<DeathArenaBounds>();

            Transform leftMarker = CreateMarker(root.transform, "ArenaLeft", new Vector3(ArenaLeftX, FloorY, 0f));
            Transform rightMarker = CreateMarker(root.transform, "ArenaRight", new Vector3(ArenaRightX, FloorY, 0f));
            Transform floorMarker = CreateMarker(root.transform, "Floor", new Vector3(0f, FloorY, 0f));
            Transform ceilingMarker = CreateMarker(root.transform, "Ceiling", new Vector3(0f, CeilingY, 0f));
            Transform bossSpot = CreateMarker(root.transform, "BossSpot", new Vector3(4.5f, FloorY + 3.5f, 0f));
            Transform entranceSpawn = CreateMarker(root.transform, "EntranceSpawn", new Vector3(-19.0f, FloorY, 0f));
            Transform entranceDropTop = CreateMarker(root.transform, "EntranceDropTop", new Vector3(-19.0f, FloorY + 12.5f, 0f));

            // 8 Stage 0 roam waypoints strictly within [floorY + 2.5u, floorY + 4.5u] (D1)
            Vector2[] destCoords =
            {
                new Vector2(-9.5f, FloorY + 3.1f),
                new Vector2(-6.5f, FloorY + 4.0f),
                new Vector2(-3.5f, FloorY + 3.0f),
                new Vector2(-0.5f, FloorY + 4.2f),
                new Vector2(2.5f, FloorY + 3.3f),
                new Vector2(5.5f, FloorY + 4.1f),
                new Vector2(8.5f, FloorY + 3.1f),
                new Vector2(10.0f, FloorY + 3.8f)
            };

            var destRoot = new GameObject("DeathDestinations");
            destRoot.transform.SetParent(root.transform, false);
            var destinations = new Transform[destCoords.Length];
            for (int i = 0; i < destCoords.Length; i++)
            {
                destinations[i] = CreateMarker(destRoot.transform, $"Dest_{i}", new Vector3(destCoords[i].x, destCoords[i].y, 0f));
            }

            var triggerGo = new GameObject("RoomDeathTrigger");
            triggerGo.transform.SetParent(root.transform, false);
            triggerGo.transform.position = new Vector3(-10.0f, FloorY + 4.0f, 0f);
            BoxCollider2D roomTrigger = triggerGo.AddComponent<BoxCollider2D>();
            roomTrigger.size = new Vector2(4.5f, 8.0f);
            roomTrigger.isTrigger = true;

            bounds.ConfigureFallbackBounds(ArenaLeftX, ArenaRightX, FloorY, CeilingY);
            bounds.Configure(
                leftMarker,
                rightMarker,
                floorMarker,
                ceilingMarker,
                bossSpot,
                entranceSpawn,
                entranceDropTop,
                destinations,
                roomTrigger);

            return bounds;
        }

        private static DeathArenaWall InstantiateArenaWall(GameObject wallPrefab, string name, Vector3 position, bool startClosed)
        {
            var wallGo = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab);
            wallGo.name = name;
            wallGo.layer = GroundLayer;
            wallGo.transform.position = position;

            DeathArenaWall wall = wallGo.GetComponent<DeathArenaWall>();
            var so = new SerializedObject(wall);
            so.FindProperty("_startClosed").boolValue = startClosed;
            so.ApplyModifiedPropertiesWithoutUndo();

            BoxCollider2D col = wallGo.GetComponent<BoxCollider2D>();
            if (col != null)
            {
                col.isTrigger = false;
                col.enabled = startClosed;
            }

            Transform visual = wallGo.transform.Find("Visual");
            if (visual != null)
            {
                visual.gameObject.SetActive(startClosed);
            }

            return wall;
        }

        private static Transform CreateIntroShadow(
            string name,
            string spritePath,
            Material spriteUnlit,
            string sortingLayer,
            int sortingOrder)
        {
            Sprite sp = LoadRequired<Sprite>(spritePath);
            var go = new GameObject(name);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sharedMaterial = spriteUnlit;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            sr.color = new Color(0.85f, 0.90f, 1f, 0.85f);
            go.SetActive(false);
            return go.transform;
        }

        private static DefeatScreen CreateDefeatScreenRoot(RunSession runSession, Font displayFont, Font bodyFont)
        {
            var root = new GameObject("DefeatScreen", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 25;

            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            GameObject panelGo = CreateUiChild(root.transform, "Panel", Vector2.zero, Vector2.one);
            Image backdrop = panelGo.AddComponent<Image>();
            backdrop.color = new Color32(18, 16, 30, 100);

            GameObject cardGo = CreateUiChild(panelGo.transform, "DialogCard", new Vector2(0.28f, 0.30f), new Vector2(0.72f, 0.70f));
            Image cardBg = cardGo.AddComponent<Image>();
            cardBg.color = new Color32(74, 62, 92, 248);
            Outline cardBorder = cardGo.AddComponent<Outline>();
            cardBorder.effectColor = new Color32(236, 190, 86, 255);
            cardBorder.effectDistance = new Vector2(2f, -2f);

            GameObject headingGo = CreateUiChild(cardGo.transform, "Heading", new Vector2(0.08f, 0.64f), new Vector2(0.92f, 0.90f));
            Text headingText = headingGo.AddComponent<Text>();
            headingText.font = displayFont;
            headingText.fontSize = 44;
            headingText.fontStyle = FontStyle.Bold;
            headingText.alignment = TextAnchor.MiddleCenter;
            headingText.color = new Color32(244, 232, 206, 255);
            headingText.text = DefeatScreen.DefeatHeadingText;

            GameObject descGo = CreateUiChild(cardGo.transform, "Description", new Vector2(0.5f, 0.45f), new Vector2(0.5f, 0.45f));
            RectTransform descRt = descGo.GetComponent<RectTransform>();
            descRt.sizeDelta = new Vector2(720f, 96f);
            Text descText = descGo.AddComponent<Text>();
            descText.font = bodyFont != null ? bodyFont : displayFont;
            descText.fontSize = 26;
            descText.alignment = TextAnchor.MiddleCenter;
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Overflow;
            descText.color = new Color32(224, 214, 196, 255);
            descText.text = DefeatScreen.DefeatDescriptionText;

            GameObject retryGo = CreateUiChild(cardGo.transform, "RetryButton", new Vector2(0.32f, 0.10f), new Vector2(0.68f, 0.28f));
            Image retryImg = retryGo.AddComponent<Image>();
            retryImg.color = new Color32(168, 36, 48, 255);
            Button retryBtn = retryGo.AddComponent<Button>();
            retryBtn.targetGraphic = retryImg;

            GameObject retryLabelGo = CreateUiChild(retryGo.transform, "Label", Vector2.zero, Vector2.one);
            Text retryLabel = retryLabelGo.AddComponent<Text>();
            retryLabel.font = displayFont;
            retryLabel.fontSize = 28;
            retryLabel.fontStyle = FontStyle.Bold;
            retryLabel.alignment = TextAnchor.MiddleCenter;
            retryLabel.color = new Color32(250, 242, 224, 255);
            retryLabel.text = "Chơi lại";

            panelGo.SetActive(false);

            DefeatScreen screen = root.AddComponent<DefeatScreen>();
            var so = new SerializedObject(screen);
            so.FindProperty("_run").objectReferenceValue = runSession;
            so.FindProperty("_panel").objectReferenceValue = panelGo;
            so.FindProperty("_retry").objectReferenceValue = retryBtn;
            so.FindProperty("_heading").objectReferenceValue = headingText;
            so.FindProperty("_description").objectReferenceValue = descText;
            so.FindProperty("_victoryHeadingOverride").stringValue = BossVictoryHeading;
            so.FindProperty("_victoryDescriptionOverride").stringValue = BossVictoryDescription;
            so.ApplyModifiedPropertiesWithoutUndo();

            return screen;
        }

        private static BossScreenFadeOverlay CreateBossScreenFadeOverlayRoot(HitStop hitStop)
        {
            var root = new GameObject("BossScreenFadeOverlay", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            CanvasGroup cg = root.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            GameObject blackGo = CreateUiChild(root.transform, "BlackFade", Vector2.zero, Vector2.one);
            Image blackImg = blackGo.AddComponent<Image>();
            blackImg.color = Color.black;
            blackImg.raycastTarget = false;

            BossScreenFadeOverlay fade = root.AddComponent<BossScreenFadeOverlay>();
            var so = new SerializedObject(fade);
            so.FindProperty("_fadeGroup").objectReferenceValue = cg;
            so.FindProperty("_hitStop").objectReferenceValue = hitStop;
            so.ApplyModifiedPropertiesWithoutUndo();

            return fade;
        }

        private static void CreateCinematicOverlaysCanvas(
            Font displayFont,
            Font bodyFont,
            out BossScreenFlashOverlay flashOverlay,
            out CanvasGroup ultiDarknessGroup,
            out GameObject ultiDarknessObj,
            out CanvasGroup titleCardGroup)
        {
            var root = new GameObject("BossCinematicOverlays", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;

            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // UltiDarkness
            ultiDarknessObj = CreateUiChild(root.transform, "UltiDarkness", Vector2.zero, Vector2.one);
            ultiDarknessGroup = ultiDarknessObj.AddComponent<CanvasGroup>();
            ultiDarknessGroup.alpha = 0f;
            ultiDarknessGroup.blocksRaycasts = false;
            ultiDarknessGroup.interactable = false;
            Image darkImg = ultiDarknessObj.AddComponent<Image>();
            darkImg.color = new Color32(6, 4, 14, 238);
            darkImg.raycastTarget = false;
            ultiDarknessObj.SetActive(false);

            // BossScreenFlashOverlay
            GameObject flashGo = CreateUiChild(root.transform, "BossScreenFlashOverlay", Vector2.zero, Vector2.one);
            CanvasGroup flashCg = flashGo.AddComponent<CanvasGroup>();
            flashCg.alpha = 0f;
            flashCg.blocksRaycasts = false;
            flashCg.interactable = false;
            Image flashImg = flashGo.AddComponent<Image>();
            flashImg.color = Color.white;
            flashImg.raycastTarget = false;
            flashOverlay = flashGo.AddComponent<BossScreenFlashOverlay>();
            var soFlash = new SerializedObject(flashOverlay);
            soFlash.FindProperty("_flashImage").objectReferenceValue = flashImg;
            soFlash.FindProperty("_canvasGroup").objectReferenceValue = flashCg;
            soFlash.ApplyModifiedPropertiesWithoutUndo();

            // BossTitleCard (Intro banner)
            GameObject titleGo = CreateUiChild(root.transform, "BossTitleCard", new Vector2(0.22f, 0.72f), new Vector2(0.78f, 0.90f));
            titleCardGroup = titleGo.AddComponent<CanvasGroup>();
            titleCardGroup.alpha = 0f;
            titleCardGroup.blocksRaycasts = false;
            titleCardGroup.interactable = false;

            Image titleBg = titleGo.AddComponent<Image>();
            titleBg.color = new Color32(12, 8, 18, 210);
            titleBg.raycastTarget = false;

            GameObject mainTitle = CreateUiChild(titleGo.transform, "TitleText", new Vector2(0.04f, 0.38f), new Vector2(0.96f, 0.92f));
            Text mainText = mainTitle.AddComponent<Text>();
            mainText.font = displayFont;
            mainText.fontSize = 54;
            mainText.fontStyle = FontStyle.Bold;
            mainText.alignment = TextAnchor.MiddleCenter;
            mainText.color = new Color32(246, 236, 216, 255);
            mainText.text = "DEATH";
            mainText.raycastTarget = false;

            GameObject subTitle = CreateUiChild(titleGo.transform, "SubtitleText", new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.40f));
            Text subText = subTitle.AddComponent<Text>();
            subText.font = bodyFont != null ? bodyFont : displayFont;
            subText.fontSize = 24;
            subText.alignment = TextAnchor.MiddleCenter;
            subText.color = new Color32(200, 178, 134, 255);
            subText.text = "Tử Thần";
            subText.raycastTarget = false;
        }

        private static void CreateEventSystemRoot()
        {
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();

            Type inputModuleType = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (inputModuleType != null)
            {
                Component module = esGo.AddComponent(inputModuleType);
                UnityEngine.Object actionsAsset = AssetDatabase.LoadMainAssetAtPath(InputActionsPath);
                UnityEngine.Object[] allSubAssets = AssetDatabase.LoadAllAssetsAtPath(InputActionsPath);

                var so = new SerializedObject(module);
                SerializedProperty actionsProp = so.FindProperty("m_ActionsAsset");
                if (actionsProp != null && actionsAsset != null)
                {
                    actionsProp.objectReferenceValue = actionsAsset;
                }

                AssignInputActionRef(so, "m_PointAction", allSubAssets, "UI/Point");
                AssignInputActionRef(so, "m_MoveAction", allSubAssets, "UI/Navigate");
                AssignInputActionRef(so, "m_SubmitAction", allSubAssets, "UI/Submit");
                AssignInputActionRef(so, "m_CancelAction", allSubAssets, "UI/Cancel");
                AssignInputActionRef(so, "m_LeftClickAction", allSubAssets, "UI/Click");
                AssignInputActionRef(so, "m_MiddleClickAction", allSubAssets, "UI/MiddleClick");
                AssignInputActionRef(so, "m_RightClickAction", allSubAssets, "UI/RightClick");
                AssignInputActionRef(so, "m_ScrollWheelAction", allSubAssets, "UI/ScrollWheel");
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                esGo.AddComponent<StandaloneInputModule>();
            }
        }

        private static void AssignInputActionRef(
            SerializedObject so,
            string propName,
            UnityEngine.Object[] subAssets,
            string actionPathSuffix)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null || subAssets == null)
            {
                return;
            }

            for (int i = 0; i < subAssets.Length; i++)
            {
                UnityEngine.Object obj = subAssets[i];
                if (obj != null && string.Equals(obj.name, actionPathSuffix, StringComparison.Ordinal))
                {
                    prop.objectReferenceValue = obj;
                    return;
                }
            }
        }

        private static BossScreenFadeOverlay FindRootBossFadeOverlay(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].TryGetComponent(out BossScreenFadeOverlay fade))
                {
                    return fade;
                }
            }

            return null;
        }

        private static void CreateSolidGroundBox(Transform parent, string name, Vector2 center, Vector2 size)
        {
            var go = new GameObject(name) { layer = GroundLayer };
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(center.x, center.y, 0f);
            BoxCollider2D col = go.AddComponent<BoxCollider2D>();
            col.size = size;
            col.isTrigger = false;
        }

        private static Transform CreateMarker(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            return go.transform;
        }

        private static AudioSource CreateChildAudioSource(Transform parent, string name, bool loop, float volume)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            AudioSource src = go.AddComponent<AudioSource>();
            Configure2DAudioSource(src);
            src.loop = loop;
            src.volume = volume;
            return src;
        }

        private static void Configure2DAudioSource(AudioSource src)
        {
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
        }

        private static GameObject CreateUiChild(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
            return go;
        }

        private static TileBase[] LoadTileSeries(string folder, string prefix, int maxCount)
        {
            var tiles = new List<TileBase>(maxCount);
            for (int i = 1; i <= maxCount; i++)
            {
                string path = $"{folder}/{prefix}{i:000}.asset";
                TileBase tile = AssetDatabase.LoadAssetAtPath<TileBase>(path);
                if (tile != null)
                {
                    tiles.Add(tile);
                }
            }

            return tiles.ToArray();
        }

        private static VfxDefinition[] LoadAllBossVfx()
        {
            string[] guids = AssetDatabase.FindAssets("t:VfxDefinition", new[] { BossVfxRoot });
            var defs = new List<VfxDefinition>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                VfxDefinition def = AssetDatabase.LoadAssetAtPath<VfxDefinition>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (def != null)
                {
                    defs.Add(def);
                }
            }

            return defs.ToArray();
        }

        private static GameObject SavePrefab(GameObject root, string prefabPath)
        {
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool success);
            if (!success || saved == null)
            {
                throw new InvalidOperationException($"Failed to save prefab at {prefabPath}.");
            }

            return saved;
        }

        private static T LoadRequired<T>(string assetPath) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset == null)
            {
                throw new InvalidOperationException($"BossDeathSceneBuilder missing required asset: {assetPath}");
            }

            return asset;
        }

        private static void EnsureSceneAtIndex(List<EditorBuildSettingsScene> list, int index, string scenePath)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (string.Equals(list[i].path, scenePath, StringComparison.Ordinal))
                {
                    list.RemoveAt(i);
                }
            }

            var entry = new EditorBuildSettingsScene(scenePath, true);
            if (index <= list.Count)
            {
                list.Insert(index, entry);
            }
            else
            {
                list.Add(entry);
            }
        }

        private static void EnsureFolderHierarchy(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
