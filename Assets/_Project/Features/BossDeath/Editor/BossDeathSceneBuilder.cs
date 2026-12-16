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
using UnityEngine.Audio;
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
        private const int OneWayPlatformLayer = 9;

        private const float ArenaLeftX = -12.75f;
        private const float ArenaRightX = 12.75f;
        private const float FloorY = 0f;
        private const float CeilingY = 15.0f;
        private const float WoodenPlatformTopY = 3.75f; // 5 cells (0.75u) above FloorY matching DAMiddle.tmx y=12

        private const string BossFeatureRoot = "Assets/_Project/Features/BossDeath";
        private const string PrefabsRoot = BossFeatureRoot + "/Prefabs";
        private const string MasterAudioMixerPath = "Assets/_Project/Audio/Resources/MasterAudioMixer.mixer";
        private const string BossUiArtRoot = BossFeatureRoot + "/Art/UI";
        private const string BossDataPath = BossFeatureRoot + "/Data/BossDeathData.asset";
        private const string BossLitMatPath = BossFeatureRoot + "/Data/Mat_BossDeath_Lit2D.mat";
        private const string BossAddMatPath = BossFeatureRoot + "/Data/Mat_BossDeath_Additive.mat";
        private const string BossFxAlphaMatPath = BossDeathAssetImporter.BossFxAlphaMatPath;
        private const string BossParticle2DMatPath = BossDeathAssetImporter.BossParticle2DMatPath;
        private const string ExitDoorMatPath = BossFeatureRoot + "/Data/Mat_DeathArena_ExitDoor.mat";
        private const string GroundMistMatPath = BossFeatureRoot + "/Data/Mat_GroundMist_DeathArena.mat";
        private const string MoonRayMatPath = BossFeatureRoot + "/Data/Mat_DeathArena_MoonRay.mat";
        private const string ExitRayMatPath = BossFeatureRoot + "/Data/Mat_DeathArena_ExitRay.mat";
        private const string EmissiveCyanMatPath = BossFeatureRoot + "/Data/Mat_DeathArena_EmissiveCyan.mat";
        private const string EmissiveAmberMatPath = BossFeatureRoot + "/Data/Mat_DeathArena_EmissiveAmber.mat";
        private const string VertexSwayMatPath = BossFeatureRoot + "/Data/Mat_DeathArena_VertexSway.mat";
        private const string BossVfxRoot = BossFeatureRoot + "/Data/DeathVfxConfigs";
        private const string BossAnimRoot = BossFeatureRoot + "/Animations";
        private const string BossControllerPath = BossAnimRoot + "/Boss_Death.controller";

        private const string DeathArtRoot = "Assets/_Project/Art/Characters/Bosses/Death";
        private const string ArenaArtRoot = "Assets/_Project/Art/Environment/DeathArena";
        private const string ArenaTilesRoot = ArenaArtRoot + "/Tiles";
        private const string ArenaBgRoot = ArenaArtRoot + "/Background";
        private const string SkeletonSkyPath = ArenaArtRoot + "/skeleton.png";
        private const string WallLanternSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/prisonWallLantern_00.png";
        private const string SunbeamShaftSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/VaultA_SunbeamShaft.png";
        private const string WhitePixelSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/whitePixel_00.png";
        private const string FxGlowWhiteSpritePath = "Assets/_Project/Art/VFX/ReferenceFeedback/fxGlowWhite.png";
        private const string FxStarSpritePath = "Assets/_Project/Art/VFX/ReferenceFeedback/fxStar.png";
        private const string FontsRoot = "Assets/_Project/Art/Fonts";
        private const string DisplayFontPath = FontsRoot + "/crimson_pro_bold.ttf";
        private const string BodyFontPath = FontsRoot + "/crimson_pro_regular.ttf";
        private const string MonoFontPath = FontsRoot + "/jetbrains_mono_regular.ttf";

        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private const string PlayerHudPrefabPath = "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab";
        private const string PostProcessProfilePath = "Assets/_Project/Settings/DeadCells_PostProcessProfile.asset";
        private const string InputActionsPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private const string SpriteLitMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string SpriteUnlitMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";

        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const string DeathArenaScenePath = RunSession.ThirdStagePath;
        private const string MainLevelScenePath = RunSession.SecondStagePath;

        private const string BossVictoryHeading = "Tử Thần gục ngã!";
        private const string BossVictoryDescription = "Tử Thần đã bị đánh bại. Chọn Chơi lại để bắt đầu lượt mới.";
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
            public GameObject BossDeathPhase2;
            public GameObject DeathP2StormShard;
            public GameObject DeathP2LightningPillar;
            public GameObject DeathP2EclipseBlade;
            public GameObject DeathP2Afterimage;
            public GameObject DeathP2SafeRing;
        }

        public static void OverhaulDeathArenaFromCli()
        {
            BossDeathAssetImporter.ImportUiAndMaterials();
            BuildPrefabsAndDeathArenaScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameDebug.Log("BossDeathSceneBuilder.OverhaulDeathArenaFromCli completed cleanly (DeathArena + BossDeath prefabs only).", LogTopic.Gameplay);
        }

        [MenuItem("Tools/DeadCells/BossDeath/Apply Round 2 Playtest Overhaul")]
        public static void ApplyRound2PlaytestOverhaulFromCli()
        {
            BossDeathAssetImporter.ImportRound2PlaytestAssetsFromCli();
            WireMainLevelExitTrigger();
            WirePhase2PrefabsAndDeathArenaFromCli();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameDebug.Log("BossDeathSceneBuilder.ApplyRound2PlaytestOverhaulFromCli completed cleanly.", LogTopic.Gameplay);
        }

        public static void RepairMissingMonoScriptsFromCli()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string scriptsRoot = Path.Combine(projectRoot, "Assets/_Project");
            string[] asmdefFiles = Directory.GetFiles(scriptsRoot, "*.asmdef", SearchOption.AllDirectories);
            string[] csFiles = Directory.GetFiles(scriptsRoot, "*.cs", SearchOption.AllDirectories);

            LogMonoScriptProbe("BEFORE");

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < asmdefFiles.Length; i++)
                {
                    string rel = asmdefFiles[i].Substring(projectRoot.Length + 1).Replace('\\', '/');
                    AssetDatabase.ImportAsset(rel, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }

                for (int i = 0; i < csFiles.Length; i++)
                {
                    string rel = csFiles[i].Substring(projectRoot.Length + 1).Replace('\\', '/');
                    AssetDatabase.ImportAsset(rel, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            LogMonoScriptProbe("AFTER");
            GameDebug.Log($"BossDeathSceneBuilder.RepairMissingMonoScriptsFromCli: force-reimported {asmdefFiles.Length} .asmdef and {csFiles.Length} .cs files.", LogTopic.Gameplay);
        }

        private static void LogMonoScriptProbe(string phase)
        {
            string[] probePaths =
            {
                "Assets/_Project/Features/VFX/Scripts/VfxDefinition.cs",
                "Assets/_Project/Features/VFX/Scripts/VfxSpawner.cs",
                "Assets/_Project/Features/CameraSystem/Scripts/CameraFollow2D.cs",
                "Assets/_Project/Core/Scripts/Audio/CombatAudioHub.cs"
            };

            for (int i = 0; i < probePaths.Length; i++)
            {
                string path = probePaths[i];
                MonoScript ms = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                string cls = ms != null ? (ms.GetClass()?.FullName ?? "<null-class>") : "<null-script>";
                string guid = AssetDatabase.AssetPathToGUID(path);
                GameDebug.Log($"[MonoScriptProbe:{phase}] {path} -> ms={(ms != null)} class={cls} guid={guid}", LogTopic.Gameplay);
            }

            VfxDefinition probeDef = ScriptableObject.CreateInstance<VfxDefinition>();
            try
            {
                MonoScript fromSo = MonoScript.FromScriptableObject(probeDef);
                string soPath = fromSo != null ? AssetDatabase.GetAssetPath(fromSo) : "<null>";
                string soGuid = !string.IsNullOrEmpty(soPath) ? AssetDatabase.AssetPathToGUID(soPath) : "<none>";
                GameDebug.Log($"[MonoScriptProbe:{phase}] FromScriptableObject(VfxDefinition) -> ms={(fromSo != null)} path={soPath} guid={soGuid}", LogTopic.Gameplay);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probeDef);
            }
        }

        public static void ApplyPhase1PlaytestPolishFromCli()
        {
            // Fast OOM-safe single-pass parity rebuild (materials, Boss_Death.controller transitions,
            // split/new Vfx_Death_* assets, BossDeathData.asset) WITHOUT reimporting 3,000+ PNGs!
            BossDeathAssetImporter.RebuildParityAssetsFromCli();

            BossDeathData data = LoadRequired<BossDeathData>(BossDataPath);
            Material addMat = LoadRequired<Material>(BossAddMatPath);

            UpgradeBossVfxDefinitions(data, addMat);
            ApplyTunedPhase1CombatProfile(data);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Rebuilds all 8 prefabs (including Death_Scythe BackingAura + URP 2D particle material) and re-saves DeathArena.unity cleanly.
            BuildPrefabsAndDeathArenaScene();
            WireMainLevelExitTrigger();
            EnsureBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameDebug.Log("BossDeathSceneBuilder.ApplyPhase1PlaytestPolishFromCli completed cleanly.", LogTopic.Gameplay);
        }

        private const string Phase2ArtRoot = DeathArtRoot + "/Phase2";
        private const string Phase2IdleFrame0Path = Phase2ArtRoot + "/Frames/p2_idle/spr_bossdeath_p2_idle_00.png";
        private const string Phase2BladeFrame0Path = Phase2ArtRoot + "/Vfx/Telegraphs/vfx_p2_plasma_crescent_00.png";
        private const string Phase2NeutralFogBandSpritePath = Phase2ArtRoot + "/tex_deatharena_fogband_neutral.png";
        private const string Phase2StormPipFramePath = Phase2ArtRoot + "/UI/UI_StormPip_Frame.png";
        private const string Phase2StormPipFillPath = Phase2ArtRoot + "/UI/UI_StormPip_Fill.png";
        private const string Phase2StormPipGlowPath = Phase2ArtRoot + "/UI/UI_StormPip_Glow.png";
        private const string BossPhase2DataPath = BossFeatureRoot + "/Data/BossDeathPhase2Data.asset";
        private const string BossPhase2ControllerPath = BossAnimRoot + "/Phase2/BossDeathP2.controller";
        private const string BossPhase2DissolveMatPath = BossFeatureRoot + "/Data/Mat_BossDeathP2_DissolveLit2D.mat";
        private const string BossPhase2LightningArcMatPath = BossFeatureRoot + "/Data/Mat_BossDeathP2_LightningArc2D.mat";
        private const string BossPhase2AddMatPath = BossFeatureRoot + "/Data/Mat_BossDeathP2_Additive.mat";
        private const string BossPhase2FxAlphaMatPath = BossDeathAssetImporter.Phase2FxAlphaMatPath;
        private const string BossPhase2ShardsLutMatPath = BossFeatureRoot + "/Data/Mat_BossDeathP2_ShardsLut2D.mat";
        private const string PrewarmShadersPath = "Assets/_Project/Settings/PrewarmShaders.shadervariants";
        private const string GraphicsSettingsAssetPath = "ProjectSettings/GraphicsSettings.asset";
        private const string FlaskHudFilledSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/fioleBliquidGreen_00.png";
        private const string FlaskHudEmptySpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/fioleB_00.png";

        private static readonly string[] RequiredPhase2PrewarmShaders =
        {
            "DeadCells/StormLightningArc2D",
            "DeadCells/BossMetamorphosisDissolve2D",
            "DeadCells/BossDeathFxAlpha2D",
            "DeadCells/EmissiveHdr2D",
            "DeadCells/GroundMist2D",
            "DeadCells/PaletteSwapLit2D",
            "DeadCells/AdditiveGodRay2D"
        };

        [MenuItem("Tools/DeadCells/BossDeath/Wire Phase 2 Prefabs & DeathArena")]
        public static void WirePhase2PrefabsAndDeathArenaFromCli()
        {
            EnsureFolderHierarchy(PrefabsRoot);
            BossDeathPhase2Data p2Data = LoadRequired<BossDeathPhase2Data>(BossPhase2DataPath);
            Font displayFont = LoadRequired<Font>(DisplayFontPath);
            Font monoFont = LoadRequired<Font>(MonoFontPath);

            var built = default(BuiltPrefabs);
            BuildAllPhase2Prefabs(p2Data, ref built);
            built.UiBossHealthBar = BuildUiBossHealthBarPrefab(displayFont, monoFont);
            UpdatePlayerHudPrefabWithFlaskHud(displayFont, monoFont);
            EnsurePhase2PrewarmShaders();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Scene scene = EditorSceneManager.OpenScene(DeathArenaScenePath, OpenSceneMode.Single);
            p2Data = LoadRequired<BossDeathPhase2Data>(BossPhase2DataPath);
            GameObject phase2Prefab = LoadRequired<GameObject>(PrefabsRoot + "/Boss_Death_Phase2.prefab");
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>(FindObjectsInactive.Include);
            DeathBossController phase1Ctrl = UnityEngine.Object.FindAnyObjectByType<DeathBossController>(FindObjectsInactive.Include);
            PlayerController playerCtrl = UnityEngine.Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>(FindObjectsInactive.Include);
            CameraFollow2D camFollow = UnityEngine.Object.FindAnyObjectByType<CameraFollow2D>(FindObjectsInactive.Include);
            HitStop hitStop = UnityEngine.Object.FindAnyObjectByType<HitStop>(FindObjectsInactive.Include);
            VfxSpawner vfxSpawner = UnityEngine.Object.FindAnyObjectByType<VfxSpawner>(FindObjectsInactive.Include);
            RunSession runSession = UnityEngine.Object.FindAnyObjectByType<RunSession>(FindObjectsInactive.Include);
            BossHealthBarHud bossHealthHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);
            BossScreenFlashOverlay flashOverlay = UnityEngine.Object.FindAnyObjectByType<BossScreenFlashOverlay>(FindObjectsInactive.Include);
            BossCinematicLetterboxOverlay cinematicLetterbox = UnityEngine.Object.FindAnyObjectByType<BossCinematicLetterboxOverlay>(FindObjectsInactive.Include);
            DeathDefeatLightningFx defeatLightningFx = UnityEngine.Object.FindAnyObjectByType<DeathDefeatLightningFx>(FindObjectsInactive.Include);
            DeathArenaSkyRig skyRig = UnityEngine.Object.FindAnyObjectByType<DeathArenaSkyRig>(FindObjectsInactive.Include);

            if (encounter == null || phase1Ctrl == null || playerCtrl == null || bounds == null || vfxSpawner == null)
            {
                throw new InvalidOperationException("DeathArena.unity missing core Phase 1 scene objects required for Phase 2 wiring.");
            }

            VfxDefinition[] allBossVfx = LoadAllBossVfx();
            var soVfx = new SerializedObject(vfxSpawner);
            SerializedProperty prewarmProp = soVfx.FindProperty("_prewarm");
            prewarmProp.arraySize = allBossVfx.Length;
            for (int i = 0; i < allBossVfx.Length; i++)
            {
                prewarmProp.GetArrayElementAtIndex(i).objectReferenceValue = allBossVfx[i];
            }
            soVfx.ApplyModifiedPropertiesWithoutUndo();

            DeathArenaWall leftWall = GameObject.Find("LeftArenaWall")?.GetComponent<DeathArenaWall>();
            DeathArenaWall rightWall = GameObject.Find("RightArenaWall")?.GetComponent<DeathArenaWall>();
            GameObject bossDoorWall = GameObject.Find("BossDoor");
            SpriteRenderer ultiDarknessBackdrop = GameObject.Find("UltiDarknessBackdrop")?.GetComponent<SpriteRenderer>();
            CanvasGroup ultiEdgeVignette = GameObject.Find("UltiEdgeVignette")?.GetComponent<CanvasGroup>();
            BossArenaContactShadow bossShadow = GameObject.Find("BossContactShadow")?.GetComponent<BossArenaContactShadow>();
            GameObject systemsGo = GameObject.Find("Systems");
            GameObject playerHudGo = GameObject.Find("PlayerHUD");

            WirePhase2InDeathArenaScene(
                p2Data,
                phase2Prefab,
                encounter,
                phase1Ctrl,
                playerCtrl,
                bounds,
                camFollow,
                hitStop,
                vfxSpawner,
                runSession,
                bossHealthHud,
                flashOverlay,
                ultiDarknessBackdrop,
                ultiEdgeVignette,
                skyRig,
                cinematicLetterbox,
                defeatLightningFx,
                bossShadow,
                leftWall,
                rightWall,
                bossDoorWall,
                systemsGo,
                playerHudGo);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, DeathArenaScenePath))
            {
                throw new InvalidOperationException($"Failed to save {DeathArenaScenePath}.");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameDebug.Log("BossDeathSceneBuilder.WirePhase2PrefabsAndDeathArenaFromCli completed cleanly.", LogTopic.Gameplay);
        }

        private static void BuildAllPhase2Prefabs(BossDeathPhase2Data p2Data, ref BuiltPrefabs result)
        {
            if (result == null)
            {
                result = new BuiltPrefabs();
            }

            Material dissolveMat = LoadRequired<Material>(BossPhase2DissolveMatPath);
            Material lightningArcMat = LoadRequired<Material>(BossPhase2LightningArcMatPath);
            Material addMatP2 = LoadRequired<Material>(BossPhase2AddMatPath);
            Material fxAlphaMatP2 = LoadRequired<Material>(BossPhase2FxAlphaMatPath);
            Material shardsLutMat = LoadRequired<Material>(BossPhase2ShardsLutMatPath);

            result.DeathP2StormShard = BuildStormShardPrefab(addMatP2, lightningArcMat, shardsLutMat);
            result.DeathP2LightningPillar = BuildLightningPillarPrefab(addMatP2, lightningArcMat);
            result.DeathP2EclipseBlade = BuildEclipseBladePrefab(addMatP2, fxAlphaMatP2);
            result.DeathP2Afterimage = BuildAfterimagePrefab(addMatP2);
            result.DeathP2SafeRing = BuildSafeRingPrefab(addMatP2);
            result.BossDeathPhase2 = BuildBossDeathPhase2Prefab(p2Data, dissolveMat, addMatP2, result);
        }

        private static Sprite LoadSlicedPhase2Sprite(string sheetFileName, string spriteName)
        {
            string sheetPath = $"{Phase2ArtRoot}/{sheetFileName}";
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(sheetPath).OfType<Sprite>().ToArray();
            for (int i = 0; i < sprites.Length; i++)
            {
                if (string.Equals(sprites[i].name, spriteName, StringComparison.Ordinal))
                {
                    return sprites[i];
                }
            }

            throw new InvalidOperationException($"BossDeathSceneBuilder missing sliced sprite '{spriteName}' on '{sheetPath}'.");
        }

        private static GameObject BuildStormShardPrefab(Material addMatP2, Material lightningArcMat, Material shardsLutMat)
        {
            Sprite shardSprite = LoadSlicedPhase2Sprite("spr_bossdeath_p2_shards_01.png", "spr_bossdeath_p2_shards_01_00");
            var root = new GameObject("DeathP2_StormShard") { layer = EnemyLayer };
            try
            {
                Health health = root.AddComponent<Health>();
                var soHealth = new SerializedObject(health);
                soHealth.FindProperty("_maxHealth").intValue = 1;
                soHealth.FindProperty("_invulnerabilityAfterHit").floatValue = 0f;
                soHealth.ApplyModifiedPropertiesWithoutUndo();

                CircleCollider2D col = root.AddComponent<CircleCollider2D>();
                col.radius = 0.45f;
                col.isTrigger = true;

                Hurtbox hurtbox = root.AddComponent<Hurtbox>();
                var soHurtbox = new SerializedObject(hurtbox);
                soHurtbox.FindProperty("_health").objectReferenceValue = health;
                soHurtbox.ApplyModifiedPropertiesWithoutUndo();

                SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
                sr.sprite = shardSprite;
                sr.sharedMaterial = shardsLutMat;
                sr.sortingLayerName = "Actors";
                sr.sortingOrder = 16;

                TrailRenderer trail = root.AddComponent<TrailRenderer>();
                trail.sharedMaterial = addMatP2;
                trail.sortingLayerName = "VFX";
                trail.sortingOrder = 14;
                trail.time = 0.08f;
                trail.startWidth = 0.045f;
                trail.endWidth = 0.005f;
                trail.emitting = false;
                var trailGrad = new Gradient();
                trailGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.96f, 0.62f, 0.12f, 1f), 0f),
                        new GradientColorKey(new Color(0.62f, 0.36f, 1.0f, 1f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.45f, 0f),
                        new GradientAlphaKey(0.0f, 1f)
                    });
                trail.colorGradient = trailGrad;

                var arcGo = new GameObject("ArcRenderer");
                arcGo.transform.SetParent(root.transform, false);
                LineRenderer arcLine = arcGo.AddComponent<LineRenderer>();
                arcLine.sharedMaterial = lightningArcMat;
                arcLine.sortingLayerName = "VFX";
                arcLine.sortingOrder = 15;
                arcLine.useWorldSpace = true;
                arcLine.positionCount = 2;
                arcLine.startWidth = 0.18f;
                arcLine.endWidth = 0.14f;
                arcLine.enabled = false;

                var lightGo = new GameObject("ShardLight");
                lightGo.transform.SetParent(root.transform, false);
                Light2D shardLight = lightGo.AddComponent<Light2D>();
                shardLight.lightType = Light2D.LightType.Point;
                shardLight.color = new Color(1.0f, 0.78f, 0.32f, 1f);
                shardLight.intensity = 0.85f;
                shardLight.pointLightInnerRadius = 0.4f;
                shardLight.pointLightOuterRadius = 2.6f;
                shardLight.falloffIntensity = 0.55f;
                ConfigureLightSortingLayers(shardLight, new[] { SortingLayer.NameToID("Actors"), SortingLayer.NameToID("Ground") }, shadowsEnabled: false);

                StormShardEntity entity = root.AddComponent<StormShardEntity>();
                var so = new SerializedObject(entity);
                so.FindProperty("_health").objectReferenceValue = health;
                so.FindProperty("_hurtbox").objectReferenceValue = hurtbox;
                so.FindProperty("_hurtboxCollider").objectReferenceValue = col;
                so.FindProperty("_spriteRenderer").objectReferenceValue = sr;
                so.FindProperty("_trailRenderer").objectReferenceValue = trail;
                so.FindProperty("_arcRenderer").objectReferenceValue = arcLine;
                so.FindProperty("_shardLight").objectReferenceValue = shardLight;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/DeathP2_StormShard.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildLightningPillarPrefab(Material addMatP2, Material lightningArcMat)
        {
            var root = new GameObject("DeathP2_LightningPillar");
            try
            {
                LineRenderer telegraphLine = root.AddComponent<LineRenderer>();
                telegraphLine.sharedMaterial = lightningArcMat;
                telegraphLine.sortingLayerName = "VFX";
                telegraphLine.sortingOrder = 14;
                telegraphLine.useWorldSpace = true;
                telegraphLine.positionCount = 2;
                telegraphLine.startWidth = 0.14f;
                telegraphLine.endWidth = 0.08f;
                telegraphLine.startColor = new Color(1.0f, 0.72f, 0.25f, 0.78f);
                telegraphLine.endColor = new Color(0.92f, 0.20f, 0.22f, 0.45f);

                BoxCollider2D strikeCol = root.AddComponent<BoxCollider2D>();
                strikeCol.isTrigger = true;
                strikeCol.size = new Vector2(2.0f, 15.0f);
                strikeCol.enabled = false;

                var boltGo = new GameObject("Bolt");
                boltGo.transform.SetParent(root.transform, false);
                LineRenderer boltLine = boltGo.AddComponent<LineRenderer>();
                boltLine.sharedMaterial = lightningArcMat;
                boltLine.sortingLayerName = "VFX";
                boltLine.sortingOrder = 17;
                boltLine.useWorldSpace = true;
                boltLine.positionCount = 2;
                boltLine.startWidth = 1.6f;
                boltLine.endWidth = 1.35f;
                boltLine.enabled = false;

                var lightGo = new GameObject("PillarLight");
                lightGo.transform.SetParent(root.transform, false);
                Light2D pillarLight = lightGo.AddComponent<Light2D>();
                pillarLight.lightType = Light2D.LightType.Point;
                pillarLight.color = new Color(1.0f, 0.84f, 0.36f, 1f);
                pillarLight.intensity = 1.25f;
                pillarLight.pointLightInnerRadius = 0.6f;
                pillarLight.pointLightOuterRadius = 4.2f;
                pillarLight.falloffIntensity = 0.55f;
                ConfigureLightSortingLayers(pillarLight, new[] { SortingLayer.NameToID("Actors"), SortingLayer.NameToID("Ground") }, shadowsEnabled: false);

                SkyLightningPillarEntity entity = root.AddComponent<SkyLightningPillarEntity>();
                var so = new SerializedObject(entity);
                so.FindProperty("_telegraphRenderer").objectReferenceValue = telegraphLine;
                so.FindProperty("_boltLineRenderer").objectReferenceValue = boltLine;
                so.FindProperty("_strikeCollider").objectReferenceValue = strikeCol;
                so.FindProperty("_pillarLight").objectReferenceValue = pillarLight;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/DeathP2_LightningPillar.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildEclipseBladePrefab(Material addMatP2, Material fxAlphaMatP2)
        {
            Sprite bladeSprite = LoadRequired<Sprite>(Phase2BladeFrame0Path);
            var root = new GameObject("DeathP2_EclipseBlade");
            try
            {
                BoxCollider2D col = root.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                col.size = new Vector2(1.8f, 0.9f);

                SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
                sr.sprite = bladeSprite;
                sr.sharedMaterial = fxAlphaMatP2;
                sr.sortingLayerName = "VFX";
                sr.sortingOrder = 16;

                TrailRenderer trail = root.AddComponent<TrailRenderer>();
                trail.sharedMaterial = addMatP2;
                trail.sortingLayerName = "VFX";
                trail.sortingOrder = 15;
                trail.time = 0.08f;
                trail.startWidth = 0.06f;
                trail.endWidth = 0.005f;
                trail.emitting = false;
                var trailGrad = new Gradient();
                trailGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.88f, 0.22f, 0.26f, 1f), 0f),
                        new GradientColorKey(new Color(0.96f, 0.62f, 0.14f, 1f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.55f, 0f),
                        new GradientAlphaKey(0.0f, 1f)
                    });
                trail.colorGradient = trailGrad;

                EclipseBladeProjectile entity = root.AddComponent<EclipseBladeProjectile>();
                var so = new SerializedObject(entity);
                so.FindProperty("_hitboxCollider").objectReferenceValue = col;
                so.FindProperty("_spriteRenderer").objectReferenceValue = sr;
                so.FindProperty("_trailRenderer").objectReferenceValue = trail;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/DeathP2_EclipseBlade.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildAfterimagePrefab(Material addMatP2)
        {
            Sprite idleSprite = LoadRequired<Sprite>(Phase2IdleFrame0Path);
            var root = new GameObject("DeathP2_Afterimage");
            try
            {
                SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
                sr.sprite = idleSprite;
                sr.sharedMaterial = addMatP2;
                sr.sortingLayerName = "Actors";
                sr.sortingOrder = 12;

                EclipseAfterimageEntity entity = root.AddComponent<EclipseAfterimageEntity>();
                var so = new SerializedObject(entity);
                so.FindProperty("_spriteRenderer").objectReferenceValue = sr;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/DeathP2_Afterimage.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildSafeRingPrefab(Material addMatP2)
        {
            Sprite whitePixel = LoadRequired<Sprite>(WhitePixelSpritePath);
            var root = new GameObject("DeathP2_SafeRing");
            try
            {
                LineRenderer line = root.AddComponent<LineRenderer>();
                line.sharedMaterial = addMatP2;
                line.sortingLayerName = "VFX";
                line.sortingOrder = 12;
                line.useWorldSpace = true;
                line.loop = true;
                line.startWidth = 0.14f;
                line.endWidth = 0.14f;

                var fillGo = new GameObject("DangerFill");
                fillGo.transform.SetParent(root.transform, false);
                SpriteRenderer fillSr = fillGo.AddComponent<SpriteRenderer>();
                fillSr.sprite = whitePixel;
                fillSr.sharedMaterial = addMatP2;
                fillSr.sortingLayerName = "VFX";
                fillSr.sortingOrder = 10;
                fillSr.color = new Color(0.75f, 0.16f, 0.22f, 0.18f);

                EclipseSafeRingOverlay entity = root.AddComponent<EclipseSafeRingOverlay>();
                var so = new SerializedObject(entity);
                so.FindProperty("_lineRenderer").objectReferenceValue = line;
                so.FindProperty("_dangerFillRenderer").objectReferenceValue = fillSr;
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/DeathP2_SafeRing.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildBossDeathPhase2Prefab(
            BossDeathPhase2Data p2Data,
            Material dissolveMat,
            Material addMatP2,
            BuiltPrefabs built)
        {
            Sprite idleSprite = LoadRequired<Sprite>(Phase2IdleFrame0Path);
            AnimatorController controller = LoadRequired<AnimatorController>(BossPhase2ControllerPath);

            var root = new GameObject("Boss_Death_Phase2") { layer = EnemyLayer };
            try
            {
                Health health = root.AddComponent<Health>();
                var soHealth = new SerializedObject(health);
                soHealth.FindProperty("_maxHealth").intValue = p2Data.MaxHealth;
                soHealth.FindProperty("_invulnerabilityAfterHit").floatValue = p2Data.InvulnerabilityAfterHit;
                soHealth.ApplyModifiedPropertiesWithoutUndo();

                BoxCollider2D hurtCol = root.AddComponent<BoxCollider2D>();
                hurtCol.isTrigger = true;
                hurtCol.size = new Vector2(p2Data.HitboxWidthUnits, p2Data.HitboxHeightUnits);
                hurtCol.offset = Vector2.zero;

                Hurtbox hurtbox = root.AddComponent<Hurtbox>();
                var soHurtbox = new SerializedObject(hurtbox);
                soHurtbox.FindProperty("_health").objectReferenceValue = health;
                soHurtbox.ApplyModifiedPropertiesWithoutUndo();

                var visualGo = new GameObject("Visual");
                visualGo.transform.SetParent(root.transform, false);
                visualGo.transform.localPosition = new Vector3(0f, -p2Data.HitboxHalfHeightUnits, 0f);
                SpriteRenderer sr = visualGo.AddComponent<SpriteRenderer>();
                sr.sprite = idleSprite;
                sr.sharedMaterial = dissolveMat;
                sr.sortingLayerName = "Actors";
                sr.sortingOrder = 18;
                Animator anim = visualGo.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;

                var rimGo = new GameObject("BossRimLight");
                rimGo.transform.SetParent(root.transform, false);
                rimGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
                Light2D rimLight = rimGo.AddComponent<Light2D>();
                rimLight.lightType = Light2D.LightType.Point;
                rimLight.color = new Color(1.0f, 0.72f, 0.30f, 1f);
                rimLight.intensity = 1.05f;
                rimLight.pointLightInnerRadius = 0.8f;
                rimLight.pointLightOuterRadius = 5.4f;
                rimLight.falloffIntensity = 0.55f;
                ConfigureLightSortingLayers(rimLight, new[] { SortingLayer.NameToID("Actors") }, shadowsEnabled: false);

                var coreGo = new GameObject("BossCoreLight");
                coreGo.transform.SetParent(root.transform, false);
                coreGo.transform.localPosition = new Vector3(0f, 0.55f, 0f);
                Light2D coreLight = coreGo.AddComponent<Light2D>();
                coreLight.lightType = Light2D.LightType.Point;
                coreLight.color = new Color(0.95f, 0.32f, 0.38f, 1f);
                coreLight.intensity = 1.15f;
                coreLight.pointLightInnerRadius = 0.4f;
                coreLight.pointLightOuterRadius = 3.6f;
                coreLight.falloffIntensity = 0.5f;
                ConfigureLightSortingLayers(coreLight, new[] { SortingLayer.NameToID("Actors") }, shadowsEnabled: false);

                var embersGo = new GameObject("CloakEmbers");
                embersGo.transform.SetParent(root.transform, false);
                embersGo.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                ParticleSystem embersPs = embersGo.AddComponent<ParticleSystem>();
                ParticleSystem.MainModule embersMain = embersPs.main;
                embersMain.maxParticles = 22;
                embersMain.loop = true;
                embersMain.playOnAwake = false;
                embersMain.startLifetime = 0.9f;
                embersMain.startSpeed = 1.2f;
                embersMain.startSize = 0.16f;
                embersMain.startColor = new Color(1.0f, 0.74f, 0.28f, 0.85f);
                embersMain.simulationSpace = ParticleSystemSimulationSpace.World;
                ParticleSystem.EmissionModule embersEmission = embersPs.emission;
                embersEmission.rateOverTime = 14f;
                ParticleSystem.ShapeModule embersShape = embersPs.shape;
                embersShape.shapeType = ParticleSystemShapeType.Circle;
                embersShape.radius = 0.85f;
                ParticleSystemRenderer embersRenderer = embersGo.GetComponent<ParticleSystemRenderer>();
                embersRenderer.sharedMaterial = LoadRequired<Material>(BossParticle2DMatPath);
                embersRenderer.sortingLayerName = "VFX";
                embersRenderer.sortingOrder = 17;

                AudioSource sfxSrc = CreateChildAudioSource(root.transform, "SfxSource", loop: false, volume: 1f, AudioSettingsService.GroupSfxGameplay);
                AudioSource voSrc = CreateChildAudioSource(root.transform, "VoSource", loop: false, volume: 1f, AudioSettingsService.GroupVo);

                DeathPhase2Controller ctrl = root.AddComponent<DeathPhase2Controller>();
                var so = new SerializedObject(ctrl);
                so.FindProperty("_data").objectReferenceValue = p2Data;
                so.FindProperty("_health").objectReferenceValue = health;
                so.FindProperty("_visualAnimator").objectReferenceValue = anim;
                so.FindProperty("_visualRenderer").objectReferenceValue = sr;
                so.FindProperty("_hurtboxCollider").objectReferenceValue = hurtCol;
                so.FindProperty("_sfxSource").objectReferenceValue = sfxSrc;
                so.FindProperty("_voSource").objectReferenceValue = voSrc;
                so.FindProperty("_bossRimLight").objectReferenceValue = rimLight;
                so.FindProperty("_bossCoreLight").objectReferenceValue = coreLight;
                so.FindProperty("_cloakEmbers").objectReferenceValue = embersPs;
                so.FindProperty("_playerTargetMask").intValue = 1 << PlayerLayer;
                so.FindProperty("_stormShardPrefab").objectReferenceValue = built.DeathP2StormShard.GetComponent<StormShardEntity>();
                so.FindProperty("_lightningPillarPrefab").objectReferenceValue = built.DeathP2LightningPillar.GetComponent<SkyLightningPillarEntity>();
                so.FindProperty("_eclipseBladePrefab").objectReferenceValue = built.DeathP2EclipseBlade.GetComponent<EclipseBladeProjectile>();
                so.FindProperty("_afterimagePrefab").objectReferenceValue = built.DeathP2Afterimage.GetComponent<EclipseAfterimageEntity>();
                so.FindProperty("_safeRingPrefab").objectReferenceValue = built.DeathP2SafeRing.GetComponent<EclipseSafeRingOverlay>();
                so.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Boss_Death_Phase2.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void UpdatePlayerHudPrefabWithFlaskHud(Font displayFont, Font monoFont)
        {
            Sprite filledSprite = LoadRequired<Sprite>(FlaskHudFilledSpritePath);
            Sprite emptySprite = LoadRequired<Sprite>(FlaskHudEmptySpritePath);

            GameObject hudRoot = PrefabUtility.LoadPrefabContents(PlayerHudPrefabPath);
            try
            {
                int uiLayer = hudRoot.layer;

                // Preserve existing FlaskHudRoot + PlayerFlaskHud component so prefab fileIDs stay stable
                // across rebuilds and scene overrides (e.g. NhaGiamGiengChuong PlayerFlaskHud._player) never orphan!
                Transform existingFlask = hudRoot.transform.Find("FlaskHudRoot");
                GameObject flaskRootGo;
                if (existingFlask != null)
                {
                    flaskRootGo = existingFlask.gameObject;
                    flaskRootGo.layer = uiLayer;
                    for (int c = flaskRootGo.transform.childCount - 1; c >= 0; c--)
                    {
                        UnityEngine.Object.DestroyImmediate(flaskRootGo.transform.GetChild(c).gameObject);
                    }
                }
                else
                {
                    flaskRootGo = new GameObject("FlaskHudRoot", typeof(RectTransform)) { layer = uiLayer };
                    flaskRootGo.transform.SetParent(hudRoot.transform, false);
                }

                RectTransform flaskRt = flaskRootGo.GetComponent<RectTransform>();
                if (flaskRt == null)
                {
                    flaskRt = flaskRootGo.AddComponent<RectTransform>();
                }
                flaskRt.anchorMin = Vector2.zero;
                flaskRt.anchorMax = Vector2.zero;
                flaskRt.pivot = Vector2.zero;
                flaskRt.anchoredPosition = new Vector2(32f, 132f);
                flaskRt.sizeDelta = new Vector2(204f, 52f);

                var backdropGo = new GameObject("FlaskBackdrop", typeof(RectTransform), typeof(Image)) { layer = uiLayer };
                backdropGo.transform.SetParent(flaskRootGo.transform, false);
                RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
                backdropRt.anchorMin = Vector2.zero;
                backdropRt.anchorMax = Vector2.one;
                backdropRt.offsetMin = Vector2.zero;
                backdropRt.offsetMax = Vector2.zero;
                Image backdropImg = backdropGo.GetComponent<Image>();
                backdropImg.color = new Color(0.05f, 0.06f, 0.09f, 0.82f);
                backdropImg.raycastTarget = false;
                UnityEngine.UI.Outline backdropOutline = backdropGo.AddComponent<UnityEngine.UI.Outline>();
                backdropOutline.effectColor = new Color32(158, 128, 72, 210);
                backdropOutline.effectDistance = new Vector2(1.5f, -1.5f);

                var slotImages = new Image[4];
                var liquidImages = new Image[4];
                for (int i = 0; i < 4; i++)
                {
                    var slotGo = new GameObject($"FlaskSlot_{i}", typeof(RectTransform)) { layer = uiLayer };
                    slotGo.transform.SetParent(flaskRootGo.transform, false);
                    RectTransform slotRt = slotGo.GetComponent<RectTransform>();
                    slotRt.anchorMin = Vector2.zero;
                    slotRt.anchorMax = Vector2.zero;
                    slotRt.pivot = new Vector2(0.5f, 0.5f);
                    slotRt.anchoredPosition = new Vector2(26f + i * 28f, 26f);
                    slotRt.sizeDelta = new Vector2(44f, 44f);

                    // Child 0 (behind): glowing emerald liquid fill
                    var liquidGo = new GameObject("LiquidFill", typeof(RectTransform), typeof(Image)) { layer = uiLayer };
                    liquidGo.transform.SetParent(slotGo.transform, false);
                    RectTransform liquidRt = liquidGo.GetComponent<RectTransform>();
                    liquidRt.anchorMin = Vector2.zero;
                    liquidRt.anchorMax = Vector2.one;
                    liquidRt.offsetMin = Vector2.zero;
                    liquidRt.offsetMax = Vector2.zero;
                    Image liquidImg = liquidGo.GetComponent<Image>();
                    liquidImg.sprite = filledSprite;
                    liquidImg.color = new Color32(118, 224, 152, 255);
                    liquidImg.preserveAspect = true;
                    liquidImg.raycastTarget = false;
                    liquidImages[i] = liquidImg;

                    // Child 1 (front): crisp vial outline frame
                    var glassGo = new GameObject("GlassOverlay", typeof(RectTransform), typeof(Image)) { layer = uiLayer };
                    glassGo.transform.SetParent(slotGo.transform, false);
                    RectTransform glassRt = glassGo.GetComponent<RectTransform>();
                    glassRt.anchorMin = Vector2.zero;
                    glassRt.anchorMax = Vector2.one;
                    glassRt.offsetMin = Vector2.zero;
                    glassRt.offsetMax = Vector2.zero;
                    Image slotImg = glassGo.GetComponent<Image>();
                    slotImg.sprite = emptySprite;
                    slotImg.color = Color.white;
                    slotImg.preserveAspect = true;
                    slotImg.raycastTarget = false;
                    slotImages[i] = slotImg;

                    if (i >= 2)
                    {
                        slotGo.SetActive(false);
                    }
                }

                var keycapGo = new GameObject("KeycapText", typeof(RectTransform), typeof(Text)) { layer = uiLayer };
                keycapGo.transform.SetParent(flaskRootGo.transform, false);
                RectTransform keycapRt = keycapGo.GetComponent<RectTransform>();
                keycapRt.anchorMin = Vector2.zero;
                keycapRt.anchorMax = Vector2.zero;
                keycapRt.pivot = Vector2.zero;
                keycapRt.anchoredPosition = new Vector2(138f, 25f);
                keycapRt.sizeDelta = new Vector2(58f, 24f);
                Text keycapText = keycapGo.GetComponent<Text>();
                keycapText.font = monoFont;
                keycapText.fontSize = 16;
                keycapText.alignment = TextAnchor.MiddleRight;
                keycapText.horizontalOverflow = HorizontalWrapMode.Overflow;
                keycapText.verticalOverflow = VerticalWrapMode.Overflow;
                keycapText.color = new Color32(236, 190, 86, 255);
                keycapText.text = "[F]";
                keycapText.raycastTarget = false;

                var countGo = new GameObject("CountText", typeof(RectTransform), typeof(Text)) { layer = uiLayer };
                countGo.transform.SetParent(flaskRootGo.transform, false);
                RectTransform countRt = countGo.GetComponent<RectTransform>();
                countRt.anchorMin = Vector2.zero;
                countRt.anchorMax = Vector2.zero;
                countRt.pivot = Vector2.zero;
                countRt.anchoredPosition = new Vector2(138f, 3f);
                countRt.sizeDelta = new Vector2(58f, 24f);
                Text countText = countGo.GetComponent<Text>();
                countText.font = monoFont;
                countText.fontSize = 16;
                countText.alignment = TextAnchor.MiddleRight;
                countText.horizontalOverflow = HorizontalWrapMode.Overflow;
                countText.verticalOverflow = VerticalWrapMode.Overflow;
                countText.color = new Color32(236, 232, 224, 255);
                countText.text = "2/2";
                countText.raycastTarget = false;

                var feedbackGo = new GameObject("FeedbackText", typeof(RectTransform), typeof(Text)) { layer = uiLayer };
                feedbackGo.transform.SetParent(flaskRootGo.transform, false);
                RectTransform feedbackRt = feedbackGo.GetComponent<RectTransform>();
                feedbackRt.anchorMin = Vector2.zero;
                feedbackRt.anchorMax = Vector2.zero;
                feedbackRt.pivot = new Vector2(0f, 0f);
                feedbackRt.anchoredPosition = new Vector2(0f, 54f);
                feedbackRt.sizeDelta = new Vector2(190f, 24f);
                Text feedbackText = feedbackGo.GetComponent<Text>();
                feedbackText.font = displayFont;
                feedbackText.fontSize = 16;
                feedbackText.alignment = TextAnchor.MiddleLeft;
                feedbackText.horizontalOverflow = HorizontalWrapMode.Overflow;
                feedbackText.verticalOverflow = VerticalWrapMode.Overflow;
                feedbackText.color = new Color32(238, 176, 98, 255);
                feedbackText.text = string.Empty;
                feedbackText.enabled = false;
                feedbackText.raycastTarget = false;

                PlayerFlaskHud flaskHud = flaskRootGo.GetComponent<PlayerFlaskHud>();
                if (flaskHud == null)
                {
                    flaskHud = flaskRootGo.AddComponent<PlayerFlaskHud>();
                }
                var so = new SerializedObject(flaskHud);
                SerializedProperty slotsProp = so.FindProperty("_flaskSlotImages");
                slotsProp.arraySize = 4;
                SerializedProperty liquidsProp = so.FindProperty("_flaskLiquidImages");
                liquidsProp.arraySize = 4;
                for (int i = 0; i < 4; i++)
                {
                    slotsProp.GetArrayElementAtIndex(i).objectReferenceValue = slotImages[i];
                    liquidsProp.GetArrayElementAtIndex(i).objectReferenceValue = liquidImages[i];
                }
                so.FindProperty("_countText").objectReferenceValue = countText;
                so.FindProperty("_keycapText").objectReferenceValue = keycapText;
                so.FindProperty("_feedbackText").objectReferenceValue = feedbackText;
                so.FindProperty("_filledLiquidSprite").objectReferenceValue = filledSprite;
                so.FindProperty("_emptyFlaskSprite").objectReferenceValue = emptySprite;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(hudRoot, PlayerHudPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(hudRoot);
            }
        }

        private static void WirePhase2InDeathArenaScene(
            BossDeathPhase2Data p2Data,
            GameObject phase2Prefab,
            BossEncounterController encounter,
            DeathBossController phase1Ctrl,
            PlayerController playerCtrl,
            DeathArenaBounds bounds,
            CameraFollow2D camFollow,
            HitStop hitStop,
            VfxSpawner vfxSpawner,
            RunSession runSession,
            BossHealthBarHud bossHealthHud,
            BossScreenFlashOverlay flashOverlay,
            SpriteRenderer ultiDarknessBackdrop,
            CanvasGroup ultiEdgeVignette,
            DeathArenaSkyRig skyRig,
            BossCinematicLetterboxOverlay cinematicLetterbox,
            DeathDefeatLightningFx defeatLightningFx,
            BossArenaContactShadow bossShadow,
            DeathArenaWall leftWall,
            DeathArenaWall rightWall,
            GameObject bossDoorWall,
            GameObject systemsGo,
            GameObject playerHudGo)
        {
            if (phase2Prefab == null)
            {
                throw new InvalidOperationException("Missing Boss_Death_Phase2 prefab during DeathArena wiring.");
            }

            foreach (DeathPhase2Controller existingP2 in UnityEngine.Object.FindObjectsByType<DeathPhase2Controller>(FindObjectsInactive.Include))
            {
                if (existingP2 != null)
                {
                    UnityEngine.Object.DestroyImmediate(existingP2.gameObject);
                }
            }

            GameObject oldAmbush = GameObject.Find("Phase2AmbushTrigger");
            if (oldAmbush != null)
            {
                UnityEngine.Object.DestroyImmediate(oldAmbush);
            }

            if (systemsGo != null)
            {
                Transform oldVo = systemsGo.transform.Find("EncounterVoSource");
                if (oldVo != null) UnityEngine.Object.DestroyImmediate(oldVo.gameObject);
                Transform oldOverdrive = systemsGo.transform.Find("MusicOverdriveSource");
                if (oldOverdrive != null) UnityEngine.Object.DestroyImmediate(oldOverdrive.gameObject);
            }

            var phase2Go = (GameObject)PrefabUtility.InstantiatePrefab(phase2Prefab);
            phase2Go.name = "Boss_Death_Phase2";
            phase2Go.transform.position = new Vector3(3.50f, FloorY + 3.45f, 0f);
            phase2Go.transform.localScale = Vector3.one;

            DeathPhase2Controller phase2Ctrl = phase2Go.GetComponent<DeathPhase2Controller>();
            var soP2 = new SerializedObject(phase2Ctrl);
            soP2.FindProperty("_bounds").objectReferenceValue = bounds;
            soP2.FindProperty("_player").objectReferenceValue = playerCtrl;
            soP2.FindProperty("_vfx").objectReferenceValue = vfxSpawner;
            soP2.FindProperty("_hitStop").objectReferenceValue = hitStop;
            soP2.FindProperty("_cameraFollow").objectReferenceValue = camFollow;
            soP2.FindProperty("_bossHealthBarHud").objectReferenceValue = bossHealthHud;
            soP2.FindProperty("_screenFlashOverlay").objectReferenceValue = flashOverlay;
            soP2.FindProperty("_ultiDarkness").objectReferenceValue = null;
            soP2.FindProperty("_ultiDarknessBackdrop").objectReferenceValue = ultiDarknessBackdrop;
            soP2.FindProperty("_ultiEdgeVignette").objectReferenceValue = ultiEdgeVignette;
            soP2.FindProperty("_skyRig").objectReferenceValue = skyRig;
            soP2.FindProperty("_cinematicLetterbox").objectReferenceValue = cinematicLetterbox;
            soP2.FindProperty("_defeatLightningFx").objectReferenceValue = defeatLightningFx;
            soP2.FindProperty("_contactShadow").objectReferenceValue = bossShadow;
            SerializedProperty p2Walls = soP2.FindProperty("_arenaWalls");
            p2Walls.arraySize = 2;
            p2Walls.GetArrayElementAtIndex(0).objectReferenceValue = leftWall;
            p2Walls.GetArrayElementAtIndex(1).objectReferenceValue = rightWall;
            soP2.FindProperty("_bossDoor").objectReferenceValue = bossDoorWall != null ? bossDoorWall.GetComponent<BoxCollider2D>() : null;
            soP2.FindProperty("_runSession").objectReferenceValue = runSession;
            soP2.FindProperty("_playerTargetMask").intValue = 1 << PlayerLayer;
            soP2.ApplyModifiedPropertiesWithoutUndo();

            // Dormant before Sequence E awakening activates Boss_Death_Phase2
            phase2Go.SetActive(false);

            if (bossShadow != null)
            {
                var soShadow = new SerializedObject(bossShadow);
                soShadow.FindProperty("_phase2StageSource").objectReferenceValue = phase2Ctrl;
                soShadow.ApplyModifiedPropertiesWithoutUndo();
            }

            var ambushGo = new GameObject("Phase2AmbushTrigger");
            ambushGo.transform.position = new Vector3(11.25f, 7.50f, 0f);
            BoxCollider2D ambushCol = ambushGo.AddComponent<BoxCollider2D>();
            ambushCol.isTrigger = true;
            ambushCol.size = new Vector2(2.50f, 15.00f);
            ambushCol.enabled = false;

            AudioSource voSrc = systemsGo != null
                ? CreateChildAudioSource(systemsGo.transform, "EncounterVoSource", loop: false, volume: 1.0f, AudioSettingsService.GroupVo)
                : null;
            AudioSource overdriveSrc = systemsGo != null
                ? CreateChildAudioSource(systemsGo.transform, "MusicOverdriveSource", loop: true, volume: 0f, AudioSettingsService.GroupMusic)
                : null;

            if (playerHudGo != null)
            {
                PlayerFlaskHud flaskHud = playerHudGo.GetComponentInChildren<PlayerFlaskHud>(true);
                if (flaskHud != null)
                {
                    var soFlask = new SerializedObject(flaskHud);
                    soFlask.FindProperty("_player").objectReferenceValue = playerCtrl;
                    soFlask.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Ensure Mat_GroundMist_DeathArena is pure neutral white while Mist_ArenaFloor supplies Phase 1 chartreuse
            Material mistMat = AssetDatabase.LoadAssetAtPath<Material>(GroundMistMatPath);
            if (mistMat != null)
            {
                mistMat.SetColor("_MistColor", new Color(1f, 1f, 1f, 0.46f));
                EditorUtility.SetDirty(mistMat);
            }

            SpriteRenderer floorMistSr = GameObject.Find("GroundMist_DeathArena/Mist_ArenaFloor")?.GetComponent<SpriteRenderer>()
                ?? GameObject.Find("Mist_ArenaFloor")?.GetComponent<SpriteRenderer>();
            if (floorMistSr != null)
            {
                floorMistSr.color = new Color(0.65f, 0.85f, 0.14f, 1f);
                EditorUtility.SetDirty(floorMistSr);
            }

            EnsureAndWireSkyAtmosphereTargets(skyRig);

            // Build VitalityRemnantOrb child GameObject under encounter (inactive by default, zero shadows)
            Transform oldOrb = encounter.transform.Find("VitalityRemnantOrb");
            if (oldOrb != null)
            {
                UnityEngine.Object.DestroyImmediate(oldOrb.gameObject);
            }

            var orbGo = new GameObject("VitalityRemnantOrb");
            orbGo.transform.SetParent(encounter.transform, false);
            orbGo.transform.position = new Vector3(5.85f, FloorY + 0.95f, 0f);

            SpriteRenderer orbSr = orbGo.AddComponent<SpriteRenderer>();
            Sprite orbSprite = p2Data.Vfx.VitalityRemnantFrames.Length > 0
                ? p2Data.Vfx.VitalityRemnantFrames[0]
                : LoadSlicedPhase2Sprite("spr_bossdeath_vitality_remnant_01.png", "spr_bossdeath_vitality_remnant_01_00");
            orbSr.sprite = orbSprite;
            Material orbMat = p2Data.Vfx.FxAlphaMaterial != null ? p2Data.Vfx.FxAlphaMaterial : p2Data.Vfx.AdditiveMaterial;
            if (orbMat != null)
            {
                orbSr.sharedMaterial = orbMat;
            }
            orbSr.sortingLayerName = "VFX";
            orbSr.sortingOrder = 22;

            Light2D orbLight = orbGo.AddComponent<Light2D>();
            orbLight.lightType = Light2D.LightType.Point;
            orbLight.color = new Color32(108, 232, 198, 255); // #6CE8C6
            orbLight.intensity = 0.95f;
            orbLight.pointLightInnerRadius = 0.35f;
            orbLight.pointLightOuterRadius = 2.4f;
            orbLight.falloffIntensity = 0.55f;
            ConfigureLightSortingLayers(
                orbLight,
                new[] { SortingLayer.NameToID("Actors"), SortingLayer.NameToID("Ground"), SortingLayer.NameToID("VFX") },
                shadowsEnabled: false);

            CircleCollider2D orbCol = orbGo.AddComponent<CircleCollider2D>();
            orbCol.isTrigger = true;
            orbCol.radius = 1.25f;

            orbGo.SetActive(false);
            encounter.ConfigureVitalityRemnantOrb(orbGo.transform, orbSr, orbLight, orbCol);

            var soEnc = new SerializedObject(encounter);
            SerializedProperty phasesProp = soEnc.FindProperty("_phaseBehaviours");
            phasesProp.arraySize = 2;
            phasesProp.GetArrayElementAtIndex(0).objectReferenceValue = phase1Ctrl;
            phasesProp.GetArrayElementAtIndex(1).objectReferenceValue = phase2Ctrl;
            soEnc.FindProperty("_phaseHandoffMode").intValue = (int)EncounterPhaseHandoffMode.FakeVictoryExitAmbush;
            soEnc.FindProperty("_phase2AmbushTrigger").objectReferenceValue = ambushCol;
            soEnc.FindProperty("_musicOverdriveSource").objectReferenceValue = overdriveSrc;
            soEnc.FindProperty("_voSource").objectReferenceValue = voSrc;
            soEnc.FindProperty("_skyRig").objectReferenceValue = skyRig;
            soEnc.FindProperty("_phase2Data").objectReferenceValue = p2Data;
            soEnc.FindProperty("_vitalityRemnantRoot").objectReferenceValue = orbGo.transform;
            soEnc.FindProperty("_vitalityRemnantRenderer").objectReferenceValue = orbSr;
            soEnc.FindProperty("_vitalityRemnantLight").objectReferenceValue = orbLight;
            soEnc.FindProperty("_vitalityRemnantCollider").objectReferenceValue = orbCol;
            soEnc.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureAndWireSkyAtmosphereTargets(DeathArenaSkyRig skyRig)
        {
            if (skyRig == null)
            {
                return;
            }

            SpriteRenderer skyWashRenderer = null;
            GameObject skyRootGo = GameObject.Find("DeathArena_sky");
            if (skyRootGo != null)
            {
                Transform existingWash = skyRootGo.transform.Find("SkyAtmosphereWash");
                if (existingWash != null)
                {
                    skyWashRenderer = existingWash.GetComponent<SpriteRenderer>();
                }
                else
                {
                    SpriteRenderer skyFillSr = skyRootGo.transform.Find("SkyFill")?.GetComponent<SpriteRenderer>();
                    Material spriteUnlit = skyFillSr != null ? skyFillSr.sharedMaterial : null;
                    Sprite whitePixel = LoadRequired<Sprite>(WhitePixelSpritePath);
                    GameObject washGo = CreateSceneSprite(
                        skyRootGo.transform,
                        "SkyAtmosphereWash",
                        whitePixel,
                        spriteUnlit,
                        Vector3.zero,
                        new Vector3(3200f, 900f, 1f),
                        "ParallaxFar",
                        -39,
                        new Color(0f, 0f, 0f, 0f),
                        localCoords: true);
                    skyWashRenderer = washGo.GetComponent<SpriteRenderer>();
                }
            }

            SpriteRenderer fogBandRenderer = GameObject.Find("DeathArena_fogBG/FogBand")?.GetComponent<SpriteRenderer>()
                ?? GameObject.Find("FogBand")?.GetComponent<SpriteRenderer>();
            Light2D globalLight = GameObject.Find("Global Light 2D")?.GetComponent<Light2D>();
            Light2D moonKeyLight = GameObject.Find("Light_MoonlitArenaKey")?.GetComponent<Light2D>();

            string[] moonRayNames =
            {
                "MoonRay_Entrance",
                "MoonRay_ArenaCenterLeft",
                "MoonRay_ArenaCenterRight"
            };
            var moonRays = new List<SpriteRenderer>(moonRayNames.Length);
            for (int i = 0; i < moonRayNames.Length; i++)
            {
                SpriteRenderer raySr = GameObject.Find(moonRayNames[i])?.GetComponent<SpriteRenderer>();
                if (raySr != null)
                {
                    moonRays.Add(raySr);
                }
            }

            string[] brazierNames =
            {
                "Brasero_EntranceWest",
                "Brasero_EntranceEast",
                "Brasero_ArenaFarLeft",
                "Brasero_ArenaMidLeft",
                "Brasero_ArenaMidRight",
                "Brasero_ArenaFarRight"
            };
            var brazierLights = new List<Light2D>(brazierNames.Length);
            var brazierFlames = new List<SpriteRenderer>(brazierNames.Length);
            for (int i = 0; i < brazierNames.Length; i++)
            {
                GameObject brazierGo = GameObject.Find(brazierNames[i]);
                if (brazierGo == null)
                {
                    continue;
                }

                Light2D bLight = brazierGo.transform.Find("BraseroLight")?.GetComponent<Light2D>()
                    ?? brazierGo.GetComponentInChildren<Light2D>(true);
                if (bLight != null)
                {
                    brazierLights.Add(bLight);
                }

                SpriteRenderer bFlame = brazierGo.transform.Find("SpectralFlameCore")?.GetComponent<SpriteRenderer>();
                if (bFlame != null)
                {
                    brazierFlames.Add(bFlame);
                }
            }

            string[] midLayerRootNames =
            {
                "DeathArena_skeletons2",
                "DeathArena_skeletons1",
                "DeathArena_ruins5",
                "DeathArena_ruins3",
                "DeathArena_ruins2",
                "DeathArena_ruins1"
            };
            var parallaxMidRenderers = new List<SpriteRenderer>(16);
            for (int i = 0; i < midLayerRootNames.Length; i++)
            {
                GameObject midRoot = GameObject.Find(midLayerRootNames[i]);
                if (midRoot == null)
                {
                    continue;
                }

                SpriteRenderer[] srs = midRoot.GetComponentsInChildren<SpriteRenderer>(true);
                for (int j = 0; j < srs.Length; j++)
                {
                    if (srs[j] != null)
                    {
                        parallaxMidRenderers.Add(srs[j]);
                    }
                }
            }

            var groundMistRenderers = new List<SpriteRenderer>(2);
            SpriteRenderer floorMistSr = GameObject.Find("GroundMist_DeathArena/Mist_ArenaFloor")?.GetComponent<SpriteRenderer>()
                ?? GameObject.Find("Mist_ArenaFloor")?.GetComponent<SpriteRenderer>();
            if (floorMistSr != null)
            {
                groundMistRenderers.Add(floorMistSr);
            }

            string[] burstFxNames =
            {
                "DeathArena_fogFX",
                "DeathArena_spectreFX",
                "DeathArena_glowFX",
                "DeathArena_ghostFX",
                "DeathArena_phantomFX",
                "DeathArena_spectreLoopFX"
            };
            var phase1BurstFxRoots = new List<GameObject>(burstFxNames.Length);
            for (int i = 0; i < burstFxNames.Length; i++)
            {
                GameObject fxGo = GameObject.Find(burstFxNames[i]);
                if (fxGo != null)
                {
                    phase1BurstFxRoots.Add(fxGo);
                }
            }

            Sprite neutralFogSprite = AssetDatabase.LoadAssetAtPath<Sprite>(Phase2NeutralFogBandSpritePath);
            if (neutralFogSprite != null)
            {
                skyRig.SetPhase2NeutralFogSprite(neutralFogSprite);
            }

            var soRig = new SerializedObject(skyRig);
            soRig.FindProperty("_skyAtmosphereWash").objectReferenceValue = skyWashRenderer;
            soRig.FindProperty("_fogBandRenderer").objectReferenceValue = fogBandRenderer;
            if (neutralFogSprite != null)
            {
                soRig.FindProperty("_phase2NeutralFogSprite").objectReferenceValue = neutralFogSprite;
            }
            soRig.FindProperty("_globalLight").objectReferenceValue = globalLight;
            soRig.FindProperty("_moonKeyLight").objectReferenceValue = moonKeyLight;

            SerializedProperty rayProp = soRig.FindProperty("_moonRayRenderers");
            rayProp.arraySize = moonRays.Count;
            for (int i = 0; i < moonRays.Count; i++)
            {
                rayProp.GetArrayElementAtIndex(i).objectReferenceValue = moonRays[i];
            }

            SerializedProperty lightProp = soRig.FindProperty("_brazierLights");
            lightProp.arraySize = brazierLights.Count;
            for (int i = 0; i < brazierLights.Count; i++)
            {
                lightProp.GetArrayElementAtIndex(i).objectReferenceValue = brazierLights[i];
            }

            SerializedProperty flameProp = soRig.FindProperty("_brazierFlameRenderers");
            flameProp.arraySize = brazierFlames.Count;
            for (int i = 0; i < brazierFlames.Count; i++)
            {
                flameProp.GetArrayElementAtIndex(i).objectReferenceValue = brazierFlames[i];
            }

            SerializedProperty midProp = soRig.FindProperty("_parallaxMidRenderers");
            midProp.arraySize = parallaxMidRenderers.Count;
            for (int i = 0; i < parallaxMidRenderers.Count; i++)
            {
                midProp.GetArrayElementAtIndex(i).objectReferenceValue = parallaxMidRenderers[i];
            }

            SerializedProperty mistProp = soRig.FindProperty("_groundMistRenderers");
            mistProp.arraySize = groundMistRenderers.Count;
            for (int i = 0; i < groundMistRenderers.Count; i++)
            {
                mistProp.GetArrayElementAtIndex(i).objectReferenceValue = groundMistRenderers[i];
            }

            SerializedProperty burstProp = soRig.FindProperty("_phase1BurstFxRoots");
            burstProp.arraySize = phase1BurstFxRoots.Count;
            for (int i = 0; i < phase1BurstFxRoots.Count; i++)
            {
                burstProp.GetArrayElementAtIndex(i).objectReferenceValue = phase1BurstFxRoots[i];
            }

            soRig.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skyRig);
        }

        internal static void UpgradeBossVfxDefinitions(BossDeathData data, Material addMat)
        {
            Material fxAlphaMat = AssetDatabase.LoadAssetAtPath<Material>(BossFxAlphaMatPath);
            if (fxAlphaMat == null)
            {
                fxAlphaMat = addMat;
            }

            string fxRoot = DeathArtRoot + "/FxAdele";
            VfxDefinition preshotBeam = AssetDatabase.LoadAssetAtPath<VfxDefinition>($"{BossVfxRoot}/Vfx_Death_BigScythePreshotBeam.asset");
            if (preshotBeam == null || preshotBeam.Frames == null || preshotBeam.Frames.Length == 0)
            {
                preshotBeam = EnsureVfxDefinitionFromFolder(
                    "Vfx_Death_BigScythePreshotBeam",
                    fxRoot + "/fxAtkfauchage_PreshotBorders",
                    "FXAtkfauchagePreshot_border",
                    fps: 18f,
                    sortingOrder: 12);
            }

            VfxDefinition soulDrainEnd = AssetDatabase.LoadAssetAtPath<VfxDefinition>($"{BossVfxRoot}/Vfx_Death_SoulDrainEnd.asset");
            if (soulDrainEnd == null || soulDrainEnd.Frames == null || soulDrainEnd.Frames.Length == 0)
            {
                soulDrainEnd = EnsureVfxDefinitionFromFolder(
                    "Vfx_Death_SoulDrainEnd",
                    fxRoot + "/fxAtkdrain_end",
                    "FXAtkDrain_end",
                    fps: 24f,
                    sortingOrder: 16);
            }

            // Dead Cells Death.hx parity: all sbFx / sbFxBack boss attack atlas FX use Alpha + GlowKey (Mat_BossDeath_FxAlpha)
            // with clean Color.white tint (no clamped fake HDR vertex colors); ONLY true additive FX bind Mat_BossDeath_Additive!
            var vfxProfiles = new Dictionary<string, (Color tint, float scale, int order, bool useAdditive)>(StringComparer.Ordinal)
            {
                // Alpha + GlowKey boss attack VFX (sbFx / sbFxBack)
                { "Vfx_Death_ScytheSummoning", (Color.white, 1.00f, 14, false) },
                { "Vfx_Death_ScytheComboSwing", (Color.white, 1.00f, 15, false) },
                { "Vfx_Death_ScytheDelete", (Color.white, 1.00f, 14, false) },
                { "Vfx_Death_BigScytheDown", (Color.white, 1.00f, 16, false) },
                { "Vfx_Death_BigScytheUp", (Color.white, 1.00f, 16, false) },
                { "Vfx_Death_BigScytheDeleteDown", (Color.white, 1.00f, 14, false) },
                { "Vfx_Death_BigScytheDeleteUp", (Color.white, 1.00f, 14, false) },
                { "Vfx_Death_BigScythePreshotLoop", (Color.white, 1.00f, 13, false) },
                { "Vfx_Death_BigScythePreshotStrike", (Color.white, 1.00f, 16, false) },
                { "Vfx_Death_BigScythePreshotGradient", (Color.white, 1.00f, 11, false) },
                { "Vfx_Death_BigScythePreshotBeam", (Color.white, 1.00f, 12, false) },
                { "Vfx_Death_SoulBlastCharge", (Color.white, 1.00f, 15, false) },
                { "Vfx_Death_SoulBlastExplosion", (Color.white, 1.00f, 16, false) },
                { "Vfx_Death_SoulDrain", (Color.white, 1.00f, 15, false) },
                { "Vfx_Death_SoulDrainLoop", (Color.white, 1.00f, 15, false) },
                { "Vfx_Death_SoulDrainEnd", (Color.white, 1.00f, 16, false) },
                { "Vfx_Death_ChainGrab", (Color.white, 1.00f, 18, false) },
                { "Vfx_Death_Defeat", (Color.white, 1.00f, 18, false) },
                { "Vfx_Death_SoulScatter", (Color.white, 1.00f, 15, false) },
                { "Vfx_Death_ScytheBackingAura", (Color.white, 1.00f, 9, false) },

                // True additive FX only (Death.hx / Fx.hx)
                { "Vfx_Death_HomingSoul", (Color.white, 1.15f, 15, true) },
                { "Vfx_Death_SoulShard", (new Color(0.55f, 0.92f, 1.00f, 1f), 1.10f, 15, true) },
                { "Vfx_Death_InterphaseScream", (Color.white, 1.00f, 16, true) }
            };

            foreach (KeyValuePair<string, (Color tint, float scale, int order, bool useAdditive)> kv in vfxProfiles)
            {
                string path = $"{BossVfxRoot}/{kv.Key}.asset";
                VfxDefinition def = AssetDatabase.LoadAssetAtPath<VfxDefinition>(path);
                if (def == null)
                {
                    continue;
                }

                var so = new SerializedObject(def);
                so.FindProperty("_tint").colorValue = kv.Value.tint;
                so.FindProperty("_scale").floatValue = kv.Value.scale;
                so.FindProperty("_sortingOrder").intValue = kv.Value.order;
                so.FindProperty("_unlit").boolValue = true;
                SerializedProperty matProp = so.FindProperty("_materialOverride");
                if (matProp != null)
                {
                    matProp.objectReferenceValue = kv.Value.useAdditive ? addMat : fxAlphaMat;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(def);
            }

            var soData = new SerializedObject(data);
            SerializedProperty vfxProp = soData.FindProperty("_vfx");
            if (vfxProp != null)
            {
                AssignVfxRefIfFound(vfxProp, "_homingSoulVfx", "Vfx_Death_HomingSoul");
                AssignVfxRefIfFound(vfxProp, "_bigScythePreshotBeamVfx", "Vfx_Death_BigScythePreshotBeam", preshotBeam);
                AssignVfxRefIfFound(vfxProp, "_soulDrainEndVfx", "Vfx_Death_SoulDrainEnd", soulDrainEnd);
                AssignVfxRefIfFound(vfxProp, "_soulBlastChargeVfx", "Vfx_Death_SoulBlastCharge");
                AssignVfxRefIfFound(vfxProp, "_bigScytheDeleteDownVfx", "Vfx_Death_BigScytheDeleteDown");
                AssignVfxRefIfFound(vfxProp, "_bigScytheDeleteUpVfx", "Vfx_Death_BigScytheDeleteUp");
                AssignVfxRefIfFound(vfxProp, "_bigScythePreshotGradientVfx", "Vfx_Death_BigScythePreshotGradient");
                AssignVfxRefIfFound(vfxProp, "_soulDrainLoopVfx", "Vfx_Death_SoulDrainLoop");
                AssignVfxRefIfFound(vfxProp, "_scytheBackingAuraVfx", "Vfx_Death_ScytheBackingAura");
            }

            soData.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
        }

        private static void AssignVfxRefIfFound(SerializedProperty vfxProp, string relativePropName, string assetName, VfxDefinition fallback = null)
        {
            SerializedProperty prop = vfxProp.FindPropertyRelative(relativePropName);
            if (prop == null)
            {
                return;
            }

            VfxDefinition def = fallback ?? AssetDatabase.LoadAssetAtPath<VfxDefinition>($"{BossVfxRoot}/{assetName}.asset");
            if (def != null)
            {
                prop.objectReferenceValue = def;
            }
        }

        private static VfxDefinition EnsureVfxDefinitionFromFolder(string assetName, string folderPath, string prefix, float fps, int sortingOrder)
        {
            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { folderPath });
            var sprites = new List<Sprite>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (p.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                if (sp != null && (string.IsNullOrEmpty(prefix) || sp.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    sprites.Add(sp);
                }
            }

            if (sprites.Count == 0)
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (p.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                    if (sp != null)
                    {
                        sprites.Add(sp);
                    }
                }
            }

            sprites.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            if (sprites.Count == 0)
            {
                return null;
            }

            string assetPath = $"{BossVfxRoot}/{assetName}.asset";
            VfxDefinition def = AssetDatabase.LoadAssetAtPath<VfxDefinition>(assetPath);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<VfxDefinition>();
                def.name = assetName;
                AssetDatabase.CreateAsset(def, assetPath);
            }

            var so = new SerializedObject(def);
            SerializedProperty framesProp = so.FindProperty("_frames");
            framesProp.arraySize = sprites.Count;
            for (int i = 0; i < sprites.Count; i++)
            {
                framesProp.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            }

            so.FindProperty("_fps").floatValue = fps;
            so.FindProperty("_sortingOrder").intValue = sortingOrder;
            so.FindProperty("_prewarmCount").intValue = 3;
            so.FindProperty("_unlit").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            return def;
        }

        internal static void ApplyTunedPhase1CombatProfile(BossDeathData data)
        {
            var so = new SerializedObject(data);
            // Validated via AGS combat-ttk simulation (design/balance/sim-combat-ttk-boss-death-phase1.json -> PASS)
            so.FindProperty("_maxHealth").intValue = 1950;
            so.FindProperty("_phase0RoamSpeed").floatValue = 2.8f;
            so.FindProperty("_phase0PauseRange").vector2Value = new Vector2(0.35f, 0.85f);
            so.FindProperty("_sickleWaveIntervalRange").vector2Value = new Vector2(3.0f, 4.5f);
            so.FindProperty("_sickleSpeedCellsPer30Hz").floatValue = 0.28f;
            so.FindProperty("_sickleDamage").intValue = 18;

            SerializedProperty stagesProp = so.FindProperty("_escalationStages");
            float[] stageSpeeds = { 1.00f, 1.12f, 1.24f, 1.38f };
            for (int i = 0; i < Mathf.Min(stagesProp.arraySize, stageSpeeds.Length); i++)
            {
                SerializedProperty stageElem = stagesProp.GetArrayElementAtIndex(i);
                stageElem.FindPropertyRelative("_speedMultiplier").floatValue = stageSpeeds[i];
            }

            TuneSkillProp(so.FindProperty("_scytheCombo"), damage: 20, charge: 1.55f, cooldown: 7.0f, aiLock: new Vector2(0.45f, 0.85f));
            TuneSkillProp(so.FindProperty("_bigScytheAtkDown"), damage: 34, charge: 1.45f, cooldown: 4.5f, aiLock: new Vector2(0.65f, 1.15f));
            TuneSkillProp(so.FindProperty("_bigScytheAtkUp"), damage: 34, charge: 0.65f, cooldown: 0f, aiLock: new Vector2(0.65f, 1.15f));
            TuneSkillProp(so.FindProperty("_scytheThrow"), damage: 24, charge: 1.40f, cooldown: 5.5f, aiLock: new Vector2(0.70f, 1.20f));
            TuneSkillProp(so.FindProperty("_soulShot"), damage: 16, charge: 0.85f, cooldown: 3.2f, aiLock: new Vector2(0.45f, 0.85f));
            TuneSkillProp(so.FindProperty("_soulBlast"), damage: 25, charge: 0.58f, cooldown: 1.8f, aiLock: new Vector2(0.50f, 0.90f));
            TuneSkillProp(so.FindProperty("_soulUltimate"), damage: 0, charge: 7.0f, cooldown: 26.0f, aiLock: new Vector2(1.50f, 1.50f));

            SerializedProperty ultiProp = so.FindProperty("_ultimate");
            if (ultiProp != null)
            {
                SerializedProperty harvestProp = ultiProp.FindPropertyRelative("_soulsHarvestedOnStageEscalation");
                if (harvestProp != null)
                {
                    harvestProp.intValue = 1;
                }

                SerializedProperty grabRadiusProp = ultiProp.FindPropertyRelative("_chainGrabRadiusPx");
                if (grabRadiusProp != null)
                {
                    grabRadiusProp.intValue = 18;
                }

                SerializedProperty nukeProp = ultiProp.FindPropertyRelative("_nukeMaxHpRatio");
                if (nukeProp != null)
                {
                    nukeProp.floatValue = 0.55f;
                }

                SerializedProperty missTimeoutProp = ultiProp.FindPropertyRelative("_chainMissTimeoutSeconds");
                if (missTimeoutProp != null)
                {
                    missTimeoutProp.floatValue = 2.8f;
                }

                ultiProp.FindPropertyRelative("_postUltimateAiLock").floatValue = 1.5f;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
        }

        private static void TuneSkillProp(SerializedProperty skillProp, int damage, float charge, float cooldown, Vector2 aiLock)
        {
            if (skillProp == null)
            {
                return;
            }

            skillProp.FindPropertyRelative("_damage").intValue = damage;
            skillProp.FindPropertyRelative("_chargeSeconds").floatValue = charge;
            skillProp.FindPropertyRelative("_cooldownSeconds").floatValue = cooldown;
            skillProp.FindPropertyRelative("_aiLockAfterRange").vector2Value = aiLock;
        }

        public static void BuildAllFromCli()
        {
            BossDeathAssetImporter.ImportAll();

            BossDeathData data = LoadRequired<BossDeathData>(BossDataPath);
            Material addMat = LoadRequired<Material>(BossAddMatPath);
            UpgradeBossVfxDefinitions(data, addMat);
            ApplyTunedPhase1CombatProfile(data);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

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
            Material fxAlphaMat = LoadRequired<Material>(BossFxAlphaMatPath);
            Material spriteLit = LoadRequired<Material>(SpriteLitMatPath);
            Material particle2DMat = LoadRequired<Material>(BossParticle2DMatPath);
            Font displayFont = LoadRequired<Font>(DisplayFontPath);
            Font monoFont = LoadRequired<Font>(MonoFontPath);

            BuiltPrefabs prefabs = BuildAllEightPrefabs(data, litMat, addMat, fxAlphaMat, spriteLit, particle2DMat, displayFont, monoFont);
            BossDeathPhase2Data p2Data = AssetDatabase.LoadAssetAtPath<BossDeathPhase2Data>(BossPhase2DataPath);
            if (p2Data != null)
            {
                BuildAllPhase2Prefabs(p2Data, ref prefabs);
                UpdatePlayerHudPrefabWithFlaskHud(displayFont, monoFont);
            }

            EnsurePhase2PrewarmShaders();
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
            LevelExitTrigger exitTrigger = FindComponentInScene<LevelExitTrigger>(scene);
            if (exitTrigger == null)
            {
                throw new InvalidOperationException("Main_Level.unity is missing LevelExitTrigger on Exit Door.");
            }

            RunSession runSession = exitTrigger.Session != null
                ? exitTrigger.Session
                : FindComponentInScene<RunSession>(scene);
            PlayerController player = FindComponentInScene<PlayerController>(scene);
            CameraFollow2D cameraFollow = FindComponentInScene<CameraFollow2D>(scene);
            HitStop hitStop = FindComponentInScene<HitStop>(scene);
            VfxSpawner vfxSpawner = FindComponentInScene<VfxSpawner>(scene);

            if (runSession == null || player == null || cameraFollow == null || hitStop == null || vfxSpawner == null)
            {
                throw new InvalidOperationException(
                    $"Main_Level.unity missing required core components for ExitToDeathTrigger wiring " +
                    $"(runSession={runSession != null}, player={player != null}, cameraFollow={cameraFollow != null}, " +
                    $"hitStop={hitStop != null}, vfxSpawner={vfxSpawner != null}). " +
                    $"If MonoScripts failed to resolve after Library copy, run RepairMissingMonoScriptsFromCli first.");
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

            // Round 2: remove ExitWhiteGradient blue rectangle completely from Main_Level exit trigger.
            Transform gradientTr = exitDoorGo.transform.Find("ExitWhiteGradient");
            if (gradientTr != null)
            {
                UnityEngine.Object.DestroyImmediate(gradientTr.gameObject);
            }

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
            soTrigger.FindProperty("_whiteGradientOverlay").objectReferenceValue = null;
            soTrigger.FindProperty("_chainGrabVfx").objectReferenceValue = data.Vfx.ChainGrabVfx;
            soTrigger.FindProperty("_chainGrabSfx").objectReferenceValue = data.Audio.ChainGrabSfx;
            soTrigger.FindProperty("_sfxSource").objectReferenceValue = doorAudio;
            soTrigger.FindProperty("_deathArenaBuildIndex").intValue = 3;
            soTrigger.FindProperty("_diveSpeed").floatValue = ExitToAdeleSequence.DefaultDiveSpeed;
            soTrigger.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, MainLevelScenePath))
            {
                throw new InvalidOperationException($"Failed to save {MainLevelScenePath}.");
            }

            GameDebug.Log("BossDeathSceneBuilder: wired ExitToDeathTrigger + BossScreenFadeOverlay onto Main_Level.unity.", LogTopic.Gameplay);
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    T found = roots[i].GetComponentInChildren<T>(true);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }

            return UnityEngine.Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
        }

        public static void EnsureBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes ?? Array.Empty<EditorBuildSettingsScene>());
            EnsureSceneAtIndex(scenes, 0, MainMenuScenePath);
            EnsureSceneAtIndex(scenes, 1, RunSession.FirstStagePath);
            EnsureSceneAtIndex(scenes, 2, RunSession.SecondStagePath);
            EnsureSceneAtIndex(scenes, 3, RunSession.ThirdStagePath);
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
            SpriteRenderer ultiBackdrop = GameObject.Find("UltiDarknessBackdrop")?.GetComponent<SpriteRenderer>();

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
                if (ultiBackdrop != null) ultiBackdrop.enabled = false;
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

                if (ultiBackdrop != null)
                {
                    ultiBackdrop.enabled = true;
                    Color bc = ultiBackdrop.color;
                    bc.a = 0.85f * 0.93f;
                    ultiBackdrop.color = bc;
                    ultiBackdrop.transform.position = new Vector3(0f, 5.2f, 0f);
                }

                PositionCameraAndParallax(cam, parallaxLayers, new Vector3(0.0f, 5.2f, -10f), 7.8f);
                RenderCameraToPng(cam, width, height, Path.Combine(outDir, "03_soul_ultimate_chains.png"));

                // Shot 4: DAExit unlocked + Boss Death Vietnamese victory screen
                for (int i = tempSpawned.Count - 1; i >= 0; i--)
                {
                    if (tempSpawned[i] != null) UnityEngine.Object.DestroyImmediate(tempSpawned[i]);
                }

                tempSpawned.Clear();
                if (ultiBackdrop != null) ultiBackdrop.enabled = false;
                leftWall?.Open();
                rightWall?.Open();
                bossDoor?.Open();
                if (boss != null)
                {
                    Transform bossVisual = boss.transform.Find("Visual");
                    if (bossVisual != null) bossVisual.gameObject.SetActive(false);
                }

                SetCanvasVisible(playerHudGo, false);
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
            Material fxAlphaMat,
            Material spriteLit,
            Material particle2DMat,
            Font displayFont,
            Font monoFont)
        {
            var result = new BuiltPrefabs();

            result.DeathScythe = BuildDeathScythePrefab(litMat, fxAlphaMat);
            result.DeathSickle = BuildDeathSicklePrefab(data, litMat);
            result.DeathChain = BuildDeathChainPrefab(data, spriteLit, fxAlphaMat, addMat, particle2DMat);
            result.DeathHomingSoul = BuildDeathHomingSoulPrefab(data, addMat);
            result.DeathSoulOrb = BuildDeathSoulOrbPrefab(addMat);
            result.DeathArenaWall = BuildDeathArenaWallPrefab(data, spriteLit, particle2DMat);
            result.UiBossHealthBar = BuildUiBossHealthBarPrefab(displayFont, monoFont);
            result.BossDeath = BuildBossDeathPrefab(data, litMat, addMat, particle2DMat, result);

            return result;
        }

        private static GameObject BuildDeathScythePrefab(Material litMat, Material fxAlphaMat)
        {
            Sprite scytheSprite = LoadRequired<Sprite>(DeathArtRoot + "/AdeleSythe/lanceFaux_00.png");
            Sprite backingAuraSprite = LoadRequired<Sprite>(DeathArtRoot + "/FxAdele/fxAtkCharge/FXAtkCharge_Faux_0000.png");
            AnimatorController spinController = AssetDatabase.LoadAssetAtPath<AnimatorController>(BossAnimRoot + "/DeathScythe_Spin.controller");
            AnimatorController auraController = AssetDatabase.LoadAssetAtPath<AnimatorController>(BossDeathAssetImporter.DeathScytheAuraControllerPath);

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

                // Authentic Dead Cells DeathScythe.scytheFx backing aura (FXAtkCharge_Faux, Alpha + GlowKey, strictly behind Visual)
                var backingAuraGo = new GameObject("BackingAura");
                backingAuraGo.transform.SetParent(root.transform, false);
                backingAuraGo.transform.localPosition = Vector3.zero;
                SpriteRenderer auraSr = backingAuraGo.AddComponent<SpriteRenderer>();
                auraSr.sprite = backingAuraSprite;
                auraSr.sharedMaterial = fxAlphaMat;
                auraSr.sortingLayerName = "VFX";
                auraSr.sortingOrder = 9;
                auraSr.color = Color.white;

                if (auraController != null)
                {
                    Animator auraAnim = backingAuraGo.AddComponent<Animator>();
                    auraAnim.runtimeAnimatorController = auraController;
                }

                DeathScytheEntity entity = root.AddComponent<DeathScytheEntity>();
                var so = new SerializedObject(entity);
                so.FindProperty("_visualTransform").objectReferenceValue = visual.transform;
                SerializedProperty visSrProp = so.FindProperty("_visualSpriteRenderer");
                if (visSrProp != null)
                {
                    visSrProp.objectReferenceValue = sr;
                }

                SerializedProperty backingAuraProp = so.FindProperty("_backingAuraRenderer");
                if (backingAuraProp != null)
                {
                    backingAuraProp.objectReferenceValue = auraSr;
                }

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

        private static GameObject BuildDeathChainPrefab(BossDeathData data, Material spriteLit, Material fxAlphaMat, Material addMat, Material particle2DMat)
        {
            var linkSprites = new Sprite[5];
            for (int i = 0; i < linkSprites.Length; i++)
            {
                linkSprites[i] = LoadRequired<Sprite>($"{DeathArtRoot}/ChainAndWall/RottingCorps{i}.png");
            }

            Sprite handSprite = LoadRequired<Sprite>(DeathArtRoot + "/ChainAndWall/RottingHand.png");
            Sprite grabHoldLastFrame = LoadRequired<Sprite>(DeathArtRoot + "/FxAdele/fx_AdelechainGrab/fx_AdelechainGrab_0018.png");
            Sprite fxGlowWhite = LoadRequired<Sprite>(FxGlowWhiteSpritePath);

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
                handSr.sortingLayerName = "Actors";
                handSr.sortingOrder = -1;

                var grabHoldGo = new GameObject("GrabHoldVisual");
                grabHoldGo.transform.SetParent(root.transform, false);
                grabHoldGo.transform.localScale = new Vector3(1.10f, 1.10f, 1f);
                SpriteRenderer grabHoldSr = grabHoldGo.AddComponent<SpriteRenderer>();
                grabHoldSr.sprite = grabHoldLastFrame;
                grabHoldSr.sharedMaterial = fxAlphaMat;
                grabHoldSr.sortingLayerName = "VFX";
                grabHoldSr.sortingOrder = 18;
                grabHoldSr.color = Color.white;
                grabHoldSr.enabled = false;

                // Subtle spectral violet grab halo so the choked Player silhouette stays 100% readable (zero triple-additive blowout!)
                var grabAuraGo = new GameObject("GrabAuraHalo");
                grabAuraGo.transform.SetParent(grabHoldGo.transform, false);
                grabAuraGo.transform.localPosition = Vector3.zero;
                grabAuraGo.transform.localScale = new Vector3(0.65f, 0.65f, 1f);
                SpriteRenderer grabAuraSr = grabAuraGo.AddComponent<SpriteRenderer>();
                grabAuraSr.sprite = fxGlowWhite;
                grabAuraSr.sharedMaterial = addMat;
                grabAuraSr.sortingLayerName = "VFX";
                grabAuraSr.sortingOrder = 17;
                grabAuraSr.color = new Color(0.75f, 0.35f, 1.0f, 0.16f);
                grabAuraSr.enabled = false;

                // Pooled necrotic sparks pulsing around choked Hero while _grabHoldVisible (native URP 2D particle material)
                var sparksGo = new GameObject("ChainGrabSparks");
                sparksGo.transform.SetParent(grabHoldGo.transform, false);
                sparksGo.transform.localPosition = Vector3.zero;
                ParticleSystem sparksPs = sparksGo.AddComponent<ParticleSystem>();
                var sMain = sparksPs.main;
                sMain.loop = true;
                sMain.playOnAwake = false;
                sMain.simulationSpace = ParticleSystemSimulationSpace.World;
                sMain.maxParticles = 22;
                sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
                sMain.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.35f);
                sMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                sMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.95f, 0.35f, 0.85f, 0.85f),
                    new Color(0.55f, 0.98f, 1.0f, 0.82f));
                sMain.gravityModifier = -0.08f;
                var sEmit = sparksPs.emission;
                sEmit.enabled = true;
                sEmit.rateOverTime = 24f;
                var sShape = sparksPs.shape;
                sShape.enabled = true;
                sShape.shapeType = ParticleSystemShapeType.Circle;
                sShape.radius = 0.45f;
                ParticleSystemRenderer sparksRenderer = sparksGo.GetComponent<ParticleSystemRenderer>();
                if (sparksRenderer != null)
                {
                    sparksRenderer.sharedMaterial = particle2DMat;
                    sparksRenderer.sortingLayerName = "VFX";
                    sparksRenderer.sortingOrder = 19;
                }

                DeathChainEntity chain = root.AddComponent<DeathChainEntity>();
                var so = new SerializedObject(chain);
                so.FindProperty("_linkSprite").objectReferenceValue = linkSprites[0];
                SerializedProperty linkArrayProp = so.FindProperty("_linkSprites");
                linkArrayProp.arraySize = linkSprites.Length;
                for (int i = 0; i < linkSprites.Length; i++)
                {
                    linkArrayProp.GetArrayElementAtIndex(i).objectReferenceValue = linkSprites[i];
                }

                so.FindProperty("_linkMaterial").objectReferenceValue = spriteLit;
                so.FindProperty("_handSprite").objectReferenceValue = handSprite;
                so.FindProperty("_handRenderer").objectReferenceValue = handSr;
                so.FindProperty("_grabHoldRenderer").objectReferenceValue = grabHoldSr;
                so.FindProperty("_grabHoldLastFrameSprite").objectReferenceValue = grabHoldLastFrame;
                so.FindProperty("_grabAuraHalo").objectReferenceValue = grabAuraSr;
                so.FindProperty("_chainGrabSparks").objectReferenceValue = sparksPs;
                so.FindProperty("_sfxSource").objectReferenceValue = audio;
                so.FindProperty("_loopSfx").objectReferenceValue = data.Audio.ChainLoopSfx;
                so.FindProperty("_grabSfx").objectReferenceValue = data.Audio.ChainGrabSfx;
                so.FindProperty("_segmentSpacingUnits").floatValue = DeathChainEntity.DefaultSegmentSpacingUnits;
                so.FindProperty("_sortingLayerName").stringValue = DeathChainEntity.DefaultSortingLayerName;
                so.FindProperty("_sortingOrder").intValue = DeathChainEntity.DefaultSortingOrder;
                so.FindProperty("_grabHoldSortingLayerName").stringValue = "VFX";
                so.FindProperty("_grabHoldSortingOrder").intValue = 18;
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
            AnimatorController idleController = LoadRequired<AnimatorController>(BossAnimRoot + "/DeathHomingSoul_Idle.controller");

            var root = new GameObject("Death_HomingSoul");
            try
            {
                AudioSource audio = root.AddComponent<AudioSource>();
                Configure2DAudioSource(audio);

                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                visual.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
                SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = soulSprite;
                sr.sharedMaterial = addMat;
                sr.sortingLayerName = "VFX";
                sr.sortingOrder = 20;
                sr.color = Color.white;

                Animator anim = visual.AddComponent<Animator>();
                anim.runtimeAnimatorController = idleController;

                // Dead Cells Death.hx:1745 electric cyan-blue (#0077FF -> #4CC8FF) slender comet ribbon
                TrailRenderer trail = root.AddComponent<TrailRenderer>();
                trail.sharedMaterial = addMat;
                trail.sortingLayerName = "VFX";
                trail.sortingOrder = 19;
                trail.time = 0.22f;
                trail.minVertexDistance = 0.06f;
                trail.startWidth = 0.16f;
                trail.endWidth = 0.01f;
                trail.widthCurve = new AnimationCurve(
                    new Keyframe(0f, 0.16f),
                    new Keyframe(1f, 0.01f));
                var homingGrad = new Gradient();
                homingGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color32(0, 119, 255, 255), 0f),   // #0077FF
                        new GradientColorKey(new Color32(76, 200, 255, 255), 1f)   // #4CC8FF
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.85f, 0f),
                        new GradientAlphaKey(0.0f, 1f)
                    });
                trail.colorGradient = homingGrad;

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
            Sprite fxGlowWhite = LoadRequired<Sprite>(FxGlowWhiteSpritePath);
            AnimatorController idleController = LoadRequired<AnimatorController>(BossAnimRoot + "/DeathSoulOrb_Idle.controller");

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

                Animator anim = visual.AddComponent<Animator>();
                anim.runtimeAnimatorController = idleController;

                // Subtle additive spectral halo (toned down so FXAmes/soulShard pixel art stays razor-sharp)
                var haloGo = new GameObject("OrbHalo");
                haloGo.transform.SetParent(root.transform, false);
                haloGo.transform.localPosition = Vector3.zero;
                haloGo.transform.localScale = new Vector3(0.45f, 0.45f, 1f);
                SpriteRenderer haloSr = haloGo.AddComponent<SpriteRenderer>();
                haloSr.sprite = fxGlowWhite;
                haloSr.sharedMaterial = addMat;
                haloSr.sortingLayerName = "VFX";
                haloSr.sortingOrder = 24;
                haloSr.color = new Color(0.424f, 0.910f, 1.0f, 0.20f); // #6CE8FF subtle glow

                // Slender short comet trail (disabled by default during steady circular orbit so orbs never draw a geometric purple ring!)
                TrailRenderer trail = root.AddComponent<TrailRenderer>();
                trail.time = 0.08f;
                trail.emitting = false;
                trail.minVertexDistance = 0.08f;
                trail.widthCurve = new AnimationCurve(
                    new Keyframe(0f, 0.09f),
                    new Keyframe(1f, 0.0f));
                trail.numCornerVertices = 0;
                trail.numCapVertices = 0;
                trail.sharedMaterial = addMat;
                trail.sortingLayerName = "VFX";
                trail.sortingOrder = 23;
                var grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color32(115, 242, 255, 255), 0f), // #73F2FF
                        new GradientColorKey(new Color32(124, 72, 232, 255), 0.55f),
                        new GradientColorKey(new Color32(64, 16, 152, 255), 1f)    // #401098
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.48f, 0f),
                        new GradientAlphaKey(0.20f, 0.55f),
                        new GradientAlphaKey(0.0f, 1f)
                    });
                trail.colorGradient = grad;

                SoulOrbEntity orb = root.AddComponent<SoulOrbEntity>();
                var soOrb = new SerializedObject(orb);
                SerializedProperty orbVisProp = soOrb.FindProperty("_visualRenderer");
                if (orbVisProp != null)
                {
                    orbVisProp.objectReferenceValue = sr;
                }

                soOrb.FindProperty("_orbHaloTransform").objectReferenceValue = haloGo.transform;
                soOrb.FindProperty("_trailRenderer").objectReferenceValue = trail;
                soOrb.FindProperty("_normalTrailTimeSeconds").floatValue = 0.08f;
                soOrb.FindProperty("_spiralTrailTimeSeconds").floatValue = SoulOrbEntity.DefaultSpiralTrailTimeSeconds;
                soOrb.ApplyModifiedPropertiesWithoutUndo();

                return SavePrefab(root, PrefabsRoot + "/Death_SoulOrb.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildDeathArenaWallPrefab(BossDeathData data, Material spriteLit, Material particle2DMat)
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

                // Matches DeathArenaWall.hx:143-176: rotated +90 deg CCW so local +X stacks vertically upward
                // and localScale.y flips cleanly toward arena center via _inwardSign.
                var visualRoot = new GameObject("Visual");
                visualRoot.transform.SetParent(root.transform, false);
                visualRoot.transform.localPosition = Vector3.zero;
                visualRoot.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

                // Subtle spectral necro tint matching DeathArenaWall.hx setGlowColor(0x254600)
                Color spectralTint = new Color(0.84f, 0.96f, 0.76f, 1f);

                const int SegmentCount = 6;
                const float StepAlongVertical = 2.40f; // WallCorps width = 80px @ 32 PPU = 2.50u (0.10u organic overlap)
                for (int i = 0; i < SegmentCount; i++)
                {
                    var seg = new GameObject($"WallCorps_{i}");
                    seg.transform.SetParent(visualRoot.transform, false);
                    seg.transform.localPosition = new Vector3((i + 0.5f) * StepAlongVertical, 0f, 0f);
                    SpriteRenderer sr = seg.AddComponent<SpriteRenderer>();
                    sr.sprite = wallCorps[i % wallCorps.Length];
                    sr.sharedMaterial = spriteLit;
                    sr.sortingLayerName = "Ground";
                    sr.sortingOrder = -1;
                    sr.color = spectralTint;
                }

                // Single WallHands base anchored right at floor level (DeathArenaWall.hx:153-162)
                var hand = new GameObject("WallHands_Base");
                hand.transform.SetParent(visualRoot.transform, false);
                hand.transform.localPosition = new Vector3(1.15f, 0.18f, 0f);
                SpriteRenderer handSr = hand.AddComponent<SpriteRenderer>();
                handSr.sprite = wallHands;
                handSr.sharedMaterial = spriteLit;
                handSr.sortingLayerName = "Ground";
                handSr.sortingOrder = 0;
                handSr.color = spectralTint;

                // One-shot floor-slam dust burst triggered when Close(animate: true) lands
                var dustGo = new GameObject("WallSlamDust");
                dustGo.transform.SetParent(root.transform, false);
                dustGo.transform.localPosition = new Vector3(0f, 0.18f, 0f);
                ParticleSystem dustPs = dustGo.AddComponent<ParticleSystem>();
                var dMain = dustPs.main;
                dMain.loop = false;
                dMain.playOnAwake = false;
                dMain.duration = 0.55f;
                dMain.simulationSpace = ParticleSystemSimulationSpace.World;
                dMain.maxParticles = 12;
                dMain.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
                dMain.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.0f);
                dMain.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
                dMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.522f, 0.800f, 0.761f, 0.72f),
                    new Color(0.180f, 0.290f, 0.259f, 0.55f));
                dMain.gravityModifier = 0.45f;
                var dEmit = dustPs.emission;
                dEmit.enabled = true;
                dEmit.rateOverTime = 0f;
                dEmit.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
                var dShape = dustPs.shape;
                dShape.enabled = true;
                dShape.shapeType = ParticleSystemShapeType.Cone;
                dShape.angle = 60f;
                dShape.radius = 0.55f;
                ParticleSystemRenderer dustRenderer = dustGo.GetComponent<ParticleSystemRenderer>();
                if (dustRenderer != null)
                {
                    dustRenderer.sharedMaterial = particle2DMat;
                    dustRenderer.sortingLayerName = "Ground";
                    dustRenderer.sortingOrder = 2;
                }

                DeathArenaWall wall = root.AddComponent<DeathArenaWall>();
                var so = new SerializedObject(wall);
                so.FindProperty("_wallCollider").objectReferenceValue = col;
                so.FindProperty("_visualRoot").objectReferenceValue = visualRoot.transform;
                so.FindProperty("_audioSource").objectReferenceValue = audio;
                so.FindProperty("_closeSfx").objectReferenceValue = data.Audio.ArenaWallCloseSfx;
                so.FindProperty("_spectralRimGlow").objectReferenceValue = null;
                so.FindProperty("_wallSlamDust").objectReferenceValue = dustPs;
                so.FindProperty("_inwardSign").intValue = 1;
                so.FindProperty("_visualSortingLayerName").stringValue = "Ground";
                so.FindProperty("_visualSortingOrder").intValue = -1;
                so.FindProperty("_enforceVisualSorting").boolValue = false;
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

        public static void EnsurePhase2PrewarmShaders()
        {
            var resolvedShaders = new List<Shader>(RequiredPhase2PrewarmShaders.Length);
            for (int i = 0; i < RequiredPhase2PrewarmShaders.Length; i++)
            {
                string shaderName = RequiredPhase2PrewarmShaders[i];
                Shader shader = Shader.Find(shaderName);
                if (shader != null)
                {
                    resolvedShaders.Add(shader);
                }
                else
                {
                    Debug.LogWarning($"[BossDeathSceneBuilder] Could not resolve shader '{shaderName}' for PSO prewarm.");
                }
            }

            string settingsDir = Path.GetDirectoryName(PrewarmShadersPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(settingsDir))
            {
                EnsureFolderHierarchy(settingsDir);
            }

            ShaderVariantCollection svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(PrewarmShadersPath);
            bool svcDirty = false;
            if (svc == null)
            {
                svc = new ShaderVariantCollection();
                AssetDatabase.CreateAsset(svc, PrewarmShadersPath);
                svcDirty = true;
            }

            for (int i = 0; i < resolvedShaders.Count; i++)
            {
                Shader shader = resolvedShaders[i];
                if (TryAddShaderVariant(svc, shader, PassType.ScriptableRenderPipeline))
                    svcDirty = true;
                if (TryAddShaderVariant(svc, shader, PassType.ScriptableRenderPipeline, "INSTANCING_ON"))
                    svcDirty = true;
                if (TryAddShaderVariant(svc, shader, PassType.ScriptableRenderPipeline, "USE_SHAPE_LIGHT_TYPE_0"))
                    svcDirty = true;
                if (TryAddShaderVariant(svc, shader, PassType.ScriptableRenderPipeline, "USE_SHAPE_LIGHT_TYPE_0", "INSTANCING_ON"))
                    svcDirty = true;
            }

            if (svcDirty)
            {
                EditorUtility.SetDirty(svc);
            }

            UnityEngine.Object[] gfxAssets = AssetDatabase.LoadAllAssetsAtPath(GraphicsSettingsAssetPath);
            if (gfxAssets == null || gfxAssets.Length == 0)
            {
                return;
            }

            var soGfx = new SerializedObject(gfxAssets[0]);
            SerializedProperty alwaysIncluded = soGfx.FindProperty("m_AlwaysIncludedShaders");
            if (alwaysIncluded != null && alwaysIncluded.isArray)
            {
                var existing = new HashSet<UnityEngine.Object>();
                for (int i = 0; i < alwaysIncluded.arraySize; i++)
                {
                    UnityEngine.Object obj = alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (obj != null)
                    {
                        existing.Add(obj);
                    }
                }

                for (int i = 0; i < resolvedShaders.Count; i++)
                {
                    Shader shader = resolvedShaders[i];
                    if (existing.Contains(shader))
                    {
                        continue;
                    }

                    int idx = alwaysIncluded.arraySize;
                    alwaysIncluded.InsertArrayElementAtIndex(idx);
                    alwaysIncluded.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
                    existing.Add(shader);
                }
            }

            SerializedProperty preloaded = soGfx.FindProperty("m_PreloadedShaders");
            if (preloaded != null && preloaded.isArray && svc != null)
            {
                bool alreadyPreloaded = false;
                for (int i = 0; i < preloaded.arraySize; i++)
                {
                    if (preloaded.GetArrayElementAtIndex(i).objectReferenceValue == svc)
                    {
                        alreadyPreloaded = true;
                        break;
                    }
                }

                if (!alreadyPreloaded)
                {
                    int idx = preloaded.arraySize;
                    preloaded.InsertArrayElementAtIndex(idx);
                    preloaded.GetArrayElementAtIndex(idx).objectReferenceValue = svc;
                }
            }

            soGfx.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gfxAssets[0]);
        }

        private static bool TryAddShaderVariant(
            ShaderVariantCollection svc,
            Shader shader,
            PassType passType,
            params string[] keywords)
        {
            try
            {
                var variant = keywords != null && keywords.Length > 0
                    ? new ShaderVariantCollection.ShaderVariant(shader, passType, keywords)
                    : new ShaderVariantCollection.ShaderVariant(shader, passType);
                if (!svc.Contains(variant))
                {
                    return svc.Add(variant);
                }
            }
            catch
            {
                // Ignore pass types or keywords not declared on a specific URP 2D shader.
            }

            return false;
        }

        private static GameObject BuildUiBossHealthBarPrefab(Font displayFont, Font monoFont)
        {
            Sprite frameSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossBar_Frame.png");
            Sprite fillSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossBar_Fill.png");
            Sprite trailSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossBar_Trail.png");
            Sprite notchSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossBar_Notch.png");
            Sprite titlePlateSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossBar_TitlePlate.png");
            Sprite sheenSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossBar_Sheen.png");
            Sprite pipFrameSprite = AssetDatabase.LoadAssetAtPath<Sprite>(Phase2StormPipFramePath);
            Sprite pipFillSprite = AssetDatabase.LoadAssetAtPath<Sprite>(Phase2StormPipFillPath);
            Sprite pipGlowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(Phase2StormPipGlowPath);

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

                // Soft feathered obsidian-ink ribbon + gold underline behind BossTitleRow for >10:1 readability over any VFX
                GameObject titlePlateGo = CreateUiChild(safeArea.transform, "BossTitlePlate", new Vector2(0.235f, 0.101f), new Vector2(0.765f, 0.150f));
                Image titlePlateImg = titlePlateGo.AddComponent<Image>();
                titlePlateImg.sprite = titlePlateSprite;
                titlePlateImg.type = Image.Type.Sliced;
                titlePlateImg.pixelsPerUnitMultiplier = 0.85f;
                titlePlateImg.color = Color.white;
                titlePlateImg.raycastTarget = false;

                // Title & HP row directly above the gold underline — NEVER blocking the upper sky vortex
                GameObject titleRow = CreateUiChild(safeArea.transform, "BossTitleRow", new Vector2(0.258f, 0.108f), new Vector2(0.742f, 0.149f));

                GameObject nameGo = CreateUiChild(titleRow.transform, "BossNameText", new Vector2(0.0f, 0.0f), new Vector2(0.65f, 1.0f));
                Text nameText = nameGo.AddComponent<Text>();
                nameText.font = displayFont;
                nameText.fontSize = 32;
                nameText.fontStyle = FontStyle.Bold;
                nameText.alignment = TextAnchor.LowerLeft;
                nameText.color = new Color32(246, 236, 214, 255);
                nameText.text = "Death";
                nameText.raycastTarget = false;
                Outline nameOutline = nameGo.AddComponent<Outline>();
                nameOutline.effectColor = new Color32(10, 6, 14, 235);
                nameOutline.effectDistance = new Vector2(1.4f, -1.4f);
                Shadow nameShadow = nameGo.AddComponent<Shadow>();
                nameShadow.effectColor = new Color32(0, 0, 0, 230);
                nameShadow.effectDistance = new Vector2(2f, -3f);

                GameObject valueGo = CreateUiChild(titleRow.transform, "HealthValueText", new Vector2(0.65f, 0.0f), new Vector2(1.0f, 1.0f));
                Text valueText = valueGo.AddComponent<Text>();
                valueText.font = monoFont != null ? monoFont : displayFont;
                valueText.fontSize = 22;
                valueText.fontStyle = FontStyle.Normal;
                valueText.alignment = TextAnchor.LowerRight;
                valueText.color = new Color32(236, 224, 198, 255);
                valueText.text = "1350 / 1350";
                valueText.raycastTarget = false;
                Outline valueOutline = valueGo.AddComponent<Outline>();
                valueOutline.effectColor = new Color32(10, 6, 14, 210);
                valueOutline.effectDistance = new Vector2(1.0f, -1.0f);
                Shadow valueShadow = valueGo.AddComponent<Shadow>();
                valueShadow.effectColor = new Color32(0, 0, 0, 210);
                valueShadow.effectDistance = new Vector2(1.2f, -1.8f);

                // Sculpted gothic 9-slice bar housing at bottom-center (anchor 0.23..0.77, 0.040..0.100 <= 0.15f)
                GameObject frameGo = CreateUiChild(safeArea.transform, "BarFrame", new Vector2(0.23f, 0.040f), new Vector2(0.77f, 0.100f));
                Image frameImg = frameGo.AddComponent<Image>();
                frameImg.sprite = frameSprite;
                frameImg.type = Image.Type.Sliced;
                frameImg.pixelsPerUnitMultiplier = 1.0f;
                frameImg.color = Color.white;
                frameImg.raycastTarget = false;

                // Inner recessed trough aligned pixel-exact to BarFrame 9-slice border (L=48, B=14, R=48, T=14)
                GameObject trackGo = CreateUiChild(frameGo.transform, "BarTrack", Vector2.zero, Vector2.one);
                RectTransform trackRt = trackGo.GetComponent<RectTransform>();
                trackRt.offsetMin = new Vector2(49f, 14f);
                trackRt.offsetMax = new Vector2(-49f, -14f);

                GameObject trailGo = CreateUiChild(trackGo.transform, "TrailFill", Vector2.zero, Vector2.one);
                Image trailImg = trailGo.AddComponent<Image>();
                trailImg.sprite = trailSprite;
                trailImg.type = Image.Type.Sliced;
                trailImg.pixelsPerUnitMultiplier = 1f;
                trailImg.color = Color.white;
                trailImg.raycastTarget = false;

                GameObject fillGo = CreateUiChild(trackGo.transform, "Fill", Vector2.zero, Vector2.one);
                Image fillImg = fillGo.AddComponent<Image>();
                fillImg.sprite = fillSprite;
                fillImg.type = Image.Type.Sliced;
                fillImg.pixelsPerUnitMultiplier = 1f;
                fillImg.color = Color.white;
                fillImg.raycastTarget = false;
                fillGo.AddComponent<RectMask2D>();

                // Diagonal warm-gold specular sheen clipped inside Fill via RectMask2D (Image.Type.Sliced!)
                GameObject sheenGo = CreateUiChild(fillGo.transform, "FillSheen", new Vector2(-0.42f, 0f), new Vector2(-0.14f, 1f));
                Image sheenImg = sheenGo.AddComponent<Image>();
                sheenImg.sprite = sheenSprite;
                sheenImg.type = Image.Type.Sliced;
                sheenImg.pixelsPerUnitMultiplier = 1f;
                sheenImg.color = new Color(1f, 0.96f, 0.86f, 0.22f);
                sheenImg.raycastTarget = false;

                // Engraved diegetic gold stage escalation notch markers at 30%, 60%, and 80% HP (above Fill/Trail, Sliced!)
                float[] notchThresholds = { 0.30f, 0.60f, 0.80f };
                string[] notchNames = { "Notch_30", "Notch_60", "Notch_80" };
                var phase1Notches = new GameObject[notchThresholds.Length];
                for (int i = 0; i < notchThresholds.Length; i++)
                {
                    float nx = notchThresholds[i];
                    GameObject notchGo = CreateUiChild(trackGo.transform, notchNames[i], new Vector2(nx, 0f), new Vector2(nx, 1f));
                    RectTransform notchRt = notchGo.GetComponent<RectTransform>();
                    notchRt.sizeDelta = new Vector2(12f, 4f);
                    notchRt.anchoredPosition = Vector2.zero;
                    Image notchImg = notchGo.AddComponent<Image>();
                    notchImg.sprite = notchSprite;
                    notchImg.type = Image.Type.Sliced;
                    notchImg.pixelsPerUnitMultiplier = 1f;
                    notchImg.color = new Color(1f, 0.96f, 0.88f, 0.92f);
                    notchImg.raycastTarget = false;
                    phase1Notches[i] = notchGo;
                }

                // Phase 2 Stage 2B Overdrive threshold notch at 45% HP (inactive by default until Phase 2 theme activates)
                GameObject notch45Go = CreateUiChild(trackGo.transform, "Notch_45", new Vector2(0.45f, 0f), new Vector2(0.45f, 1f));
                RectTransform notch45Rt = notch45Go.GetComponent<RectTransform>();
                notch45Rt.sizeDelta = new Vector2(12f, 4f);
                notch45Rt.anchoredPosition = Vector2.zero;
                Image notch45Img = notch45Go.AddComponent<Image>();
                notch45Img.sprite = notchSprite;
                notch45Img.type = Image.Type.Sliced;
                notch45Img.pixelsPerUnitMultiplier = 1f;
                notch45Img.color = new Color(1f, 0.84f, 0.48f, 0.96f);
                notch45Img.raycastTarget = false;
                notch45Go.SetActive(false);

                // Phase 2 5-pip Storm Charge Arc centered beneath BarFrame (anchorMin 0.37,0.006 -> anchorMax 0.63,0.038)
                GameObject stormArcGo = CreateUiChild(
                    safeArea.transform,
                    "StormChargeArc",
                    new Vector2(0.37f, 0.006f),
                    new Vector2(0.63f, 0.038f));

                float[] pipArcY = { 2f, -1f, -3f, -1f, 2f };
                var pipFrames = new Image[pipArcY.Length];
                var pipFills = new Image[pipArcY.Length];
                var pipGlows = new Image[pipArcY.Length];
                for (int i = 0; i < pipArcY.Length; i++)
                {
                    GameObject pipGo = CreateUiChild(
                        stormArcGo.transform,
                        $"StormPip_{i}",
                        new Vector2(0.5f, 0.5f),
                        new Vector2(0.5f, 0.5f));
                    RectTransform pipRt = pipGo.GetComponent<RectTransform>();
                    pipRt.sizeDelta = new Vector2(22f, 22f);
                    pipRt.anchoredPosition = new Vector2((i - 2) * 32f, pipArcY[i]);

                    Image pipFrameImg = pipGo.AddComponent<Image>();
                    pipFrameImg.sprite = pipFrameSprite;
                    pipFrameImg.preserveAspect = true;
                    pipFrameImg.color = new Color32(94, 74, 54, 255);
                    pipFrameImg.raycastTarget = false;
                    pipFrames[i] = pipFrameImg;

                    GameObject glowGo = CreateUiChild(pipGo.transform, "Glow", Vector2.zero, Vector2.one);
                    RectTransform glowRt = glowGo.GetComponent<RectTransform>();
                    glowRt.sizeDelta = new Vector2(6f, 6f);
                    Image pipGlowImg = glowGo.AddComponent<Image>();
                    pipGlowImg.sprite = pipGlowSprite;
                    pipGlowImg.preserveAspect = true;
                    pipGlowImg.color = new Color32(255, 224, 138, 200);
                    pipGlowImg.enabled = false;
                    pipGlowImg.raycastTarget = false;
                    pipGlows[i] = pipGlowImg;

                    GameObject pipFillGo = CreateUiChild(pipGo.transform, "Fill", Vector2.zero, Vector2.one);
                    Image pipFillImg = pipFillGo.AddComponent<Image>();
                    pipFillImg.sprite = pipFillSprite;
                    pipFillImg.preserveAspect = true;
                    pipFillImg.color = new Color32(217, 167, 74, 255);
                    pipFillImg.enabled = false;
                    pipFillImg.raycastTarget = false;
                    pipFills[i] = pipFillImg;
                }

                stormArcGo.SetActive(false);

                BossHealthBarHud hud = root.AddComponent<BossHealthBarHud>();
                var so = new SerializedObject(hud);
                so.FindProperty("_canvasGroup").objectReferenceValue = cg;
                so.FindProperty("_fill").objectReferenceValue = fillGo.GetComponent<RectTransform>();
                so.FindProperty("_trailFill").objectReferenceValue = trailGo.GetComponent<RectTransform>();
                so.FindProperty("_sheenRect").objectReferenceValue = sheenGo.GetComponent<RectTransform>();
                so.FindProperty("_sheenImage").objectReferenceValue = sheenImg;
                so.FindProperty("_nameText").objectReferenceValue = nameText;
                so.FindProperty("_valueText").objectReferenceValue = valueText;
                so.FindProperty("_titleFont").objectReferenceValue = displayFont;
                so.FindProperty("_valueFont").objectReferenceValue = monoFont != null ? monoFont : displayFont;
                so.FindProperty("_fadeDuration").floatValue = BossHealthBarHud.DefaultFadeDuration;
                so.ApplyModifiedPropertiesWithoutUndo();

                hud.ConfigureStormCharge(phase1Notches, notch45Go, stormArcGo, pipFrames, pipFills, pipGlows);
                EditorUtility.SetDirty(hud);

                return SavePrefab(root, PrefabsRoot + "/UI_BossHealthBar.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildBossDeathPrefab(
            BossDeathData data,
            Material litMat,
            Material addMat,
            Material particle2DMat,
            BuiltPrefabs prefabs)
        {
            Sprite idleSprite = LoadRequired<Sprite>(DeathArtRoot + "/Adele/idle_00.png");
            Sprite fxStar = LoadRequired<Sprite>(FxStarSpritePath);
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

                // Subtle pixel-crisp dark-violet / spectral cyan cloak wisps drifting around Death's silhouette (Actors order 9, native URP 2D particle material)
                var wispsGo = new GameObject("CloakWisps");
                wispsGo.transform.SetParent(root.transform, false);
                wispsGo.transform.localPosition = new Vector3(0f, -1.1f, 0f);
                ParticleSystem wispsPs = wispsGo.AddComponent<ParticleSystem>();
                var wMain = wispsPs.main;
                wMain.loop = true;
                wMain.playOnAwake = true;
                wMain.prewarm = true;
                wMain.simulationSpace = ParticleSystemSimulationSpace.World;
                wMain.maxParticles = 28;
                wMain.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
                wMain.startSpeed = new ParticleSystem.MinMaxCurve(0.32f, 0.78f);
                wMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.26f);
                wMain.gravityModifier = -0.06f;
                wMain.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.58f, 0.34f, 0.90f, 0.52f),
                    new Color(0.48f, 0.90f, 1.00f, 0.46f));
                var wEmit = wispsPs.emission;
                wEmit.enabled = true;
                wEmit.rateOverTime = 8f;
                var wShape = wispsPs.shape;
                wShape.enabled = true;
                wShape.shapeType = ParticleSystemShapeType.Circle;
                wShape.radius = 1.15f;
                var wColLife = wispsPs.colorOverLifetime;
                wColLife.enabled = true;
                var wGrad = new Gradient();
                wGrad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.55f, 0.88f, 1f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.62f, 0.25f), new GradientAlphaKey(0f, 1f) });
                wColLife.color = wGrad;
                ParticleSystemRenderer wispsRenderer = wispsGo.GetComponent<ParticleSystemRenderer>();
                if (wispsRenderer != null)
                {
                    wispsRenderer.sharedMaterial = particle2DMat;
                    wispsRenderer.sortingLayerName = "Actors";
                    wispsRenderer.sortingOrder = 9;
                }

                var chestAnchor = new GameObject("ChestAnchor");
                chestAnchor.transform.SetParent(root.transform, false);
                chestAnchor.transform.localPosition = new Vector3(0f, 0.75f, 0f);

                // Crisp pixel-star SoulUltimate chest vortex halo (no smooth milky spotlight sticker over Death's cloak!)
                var chestVortexGo = new GameObject("ChestVortexHalo");
                chestVortexGo.transform.SetParent(chestAnchor.transform, false);
                chestVortexGo.transform.localPosition = Vector3.zero;
                chestVortexGo.transform.localScale = new Vector3(0.38f, 0.38f, 1f);
                SpriteRenderer chestVortexSr = chestVortexGo.AddComponent<SpriteRenderer>();
                chestVortexSr.sprite = fxStar;
                chestVortexSr.sharedMaterial = addMat;
                chestVortexSr.sortingLayerName = "VFX";
                chestVortexSr.sortingOrder = 26;
                chestVortexSr.color = new Color(0.48f, 0.26f, 1.0f, 0f); // electric violet (peak alpha <= 0.20)
                chestVortexSr.enabled = false;

                // Refined rim Light2D affecting strictly Actors (intensity >= 1.1f with crisp falloff so matte cloak & white bones pop cleanly)
                var rimGo = new GameObject("BossRimLight");
                rimGo.transform.SetParent(root.transform, false);
                rimGo.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                Light2D rimLight = rimGo.AddComponent<Light2D>();
                rimLight.lightType = Light2D.LightType.Point;
                rimLight.color = new Color32(126, 239, 255, 255); // #7EEFFF
                rimLight.intensity = 1.15f;
                rimLight.pointLightInnerRadius = 0.65f;
                rimLight.pointLightOuterRadius = 4.20f;
                rimLight.falloffIntensity = 0.72f;
                ConfigureLightSortingLayers(rimLight, new[] { SortingLayer.NameToID("Actors") });

                DeathBossController boss = root.AddComponent<DeathBossController>();
                var soBoss = new SerializedObject(boss);
                soBoss.FindProperty("_data").objectReferenceValue = data;
                soBoss.FindProperty("_health").objectReferenceValue = health;
                soBoss.FindProperty("_visualAnimator").objectReferenceValue = animator;
                soBoss.FindProperty("_visualRenderer").objectReferenceValue = sr;
                soBoss.FindProperty("_hurtboxCollider").objectReferenceValue = hurtboxCol;
                soBoss.FindProperty("_sfxSource").objectReferenceValue = audio;
                soBoss.FindProperty("_bossRimLight").objectReferenceValue = rimLight;
                soBoss.FindProperty("_cloakWisps").objectReferenceValue = wispsPs;
                soBoss.FindProperty("_chestVortexHalo").objectReferenceValue = chestVortexSr;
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
            Material exitDoorMat = LoadRequired<Material>(ExitDoorMatPath);
            Material mistMat = AssetDatabase.LoadAssetAtPath<Material>(GroundMistMatPath);
            Material moonRayMat = LoadRequired<Material>(MoonRayMatPath);
            Material exitRayMat = LoadRequired<Material>(ExitRayMatPath);
            Material emissiveCyanMat = LoadRequired<Material>(EmissiveCyanMatPath);
            Material emissiveAmberMat = LoadRequired<Material>(EmissiveAmberMatPath);
            Material vertexSwayMat = LoadRequired<Material>(VertexSwayMatPath);
            Material spriteLit = LoadRequired<Material>(SpriteLitMatPath);
            Material spriteUnlit = LoadRequired<Material>(SpriteUnlitMatPath);
            Material particle2DMat = LoadRequired<Material>(BossParticle2DMatPath);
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

            // 1. Chiaroscuro Global Light 2D (0.43f cool moonlit indigo #8EA8D8) + Post-Process Volume
            var globalLightGo = new GameObject("Global Light 2D");
            Light2D globalLight = globalLightGo.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.intensity = 0.43f;
            globalLight.color = new Color32(142, 168, 216, 255); // #8EA8D8
            ConfigureLightSortingLayers(globalLight, GetAllSortingLayerIds());

            VolumeProfile postProfile = LoadRequired<VolumeProfile>(PostProcessProfilePath);
            var volGo = new GameObject("Global Volume") { layer = 0 };
            Volume globalVol = volGo.AddComponent<Volume>();
            globalVol.isGlobal = true;
            globalVol.priority = 0f;
            globalVol.weight = 1f;
            globalVol.sharedProfile = postProfile;

            // 2. Main Camera + CameraFollow2D (deep nocturnal abyss #0B0E18, sum=49 < 90, never #314D79)
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.position = new Vector3(-18.5f, 3.8f, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.0f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(11, 14, 24, 255); // #0B0E18
            camGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            uacd.volumeLayerMask |= 1 << 0;
            CameraFollow2D camFollow = camGo.AddComponent<CameraFollow2D>();

            // 3. Official 24 PPU adeleArena open-sky 3-room architecture, 2 wooden OneWayPlatforms, DAExit monument
            BuildAdeleArenaArchitectureAndColliders(spriteLit, exitDoorMat, emissiveAmberMat);

            // 4. Sculpted chiaroscuro Brasero sconces (TorchFlicker2D + HDR flames), volumetric god-rays, ambient soul motes, GroundMist
            SpriteRenderer mistArenaFloorSr = BuildArenaLightingAndMist(spriteLit, addMat, emissiveCyanMat, moonRayMat, exitRayMat, particle2DMat, mistMat);

            // 5. Full 19-layer 038---DeathArena.json Parallax, Spine Sky_Skeleton vortex, 6 FxGhost layers, and swaying Foreground framing
            DeathArenaSkyRig skyRig = BuildParallaxSkyAndFxLayers(camGo.transform, addMat, spriteLit, spriteUnlit, vertexSwayMat);

            // 6. World-space UltiDarknessBackdrop on Actors/-20 (in front of Background/Mist/Ground, behind Chains/Player/Boss/VFX/UI!)
            SpriteRenderer ultiDarknessBackdrop = CreateUltiDarknessBackdrop(spriteUnlit);

            // 7. VfxSpawner, HitStop, CombatAudioHub, Systems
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

            AudioSource musicIntroSrc = CreateChildAudioSource(systemsGo.transform, "MusicIntroSource", loop: false, volume: 0.75f, AudioSettingsService.GroupMusic);
            AudioSource musicLoopSrc = CreateChildAudioSource(systemsGo.transform, "MusicLoopSource", loop: true, volume: 0.75f, AudioSettingsService.GroupMusic);
            AudioSource encounterSfxSrc = CreateChildAudioSource(systemsGo.transform, "EncounterSfxSource", loop: false, volume: 1.0f, AudioSettingsService.GroupSfxGameplay);
            AudioSource ambienceSrc = CreateChildAudioSource(systemsGo.transform, "ArenaAmbienceSource", loop: true, volume: 0.45f, AudioSettingsService.GroupAmbience);
            ambienceSrc.clip = data.Audio.ArenaAmbienceMusic;
            ambienceSrc.playOnAwake = true;

            // 8. Player instance at DAEntrance (-19, 0, 0), _autoRespawn = false, _spawnHead = null
            GameObject playerPrefab = LoadRequired<GameObject>(PlayerPrefabPath);
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.name = "Player";
            playerGo.transform.position = new Vector3(-19.0f, FloorY, 0f);
            playerGo.transform.localScale = Vector3.one;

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

            // 9. DeathArenaBounds + 3 Room Markers + 8 Destinations + RoomDeathTrigger
            DeathArenaBounds bounds = BuildArenaBoundsAndMarkers();

            // 10. LeftArenaWall (+1), RightArenaWall (-1), distinct Gothic BossDoor at x=16.5 (zero overlap!), DAExit trigger
            DeathArenaWall leftWall = InstantiateArenaWall(prefabs.DeathArenaWall, "LeftArenaWall", new Vector3(ArenaLeftX - 0.75f, FloorY, 0f), startClosed: false, inwardSign: 1, cameraFollow: camFollow);
            DeathArenaWall rightWall = InstantiateArenaWall(prefabs.DeathArenaWall, "RightArenaWall", new Vector3(ArenaRightX + 0.75f, FloorY, 0f), startClosed: false, inwardSign: -1, cameraFollow: camFollow);
            DeathArenaWall bossDoorWall = BuildDistinctGothicBossDoor(data, spriteLit, new Vector3(16.5f, FloorY, 0f));

            var exitGo = new GameObject("DAExit");
            exitGo.transform.position = new Vector3(21.2f, FloorY + 1.75f, 0f);
            BoxCollider2D exitCol = exitGo.AddComponent<BoxCollider2D>();
            exitCol.size = new Vector2(2.6f, 3.6f);
            exitCol.isTrigger = true;
            exitCol.enabled = false;
            LevelExitTrigger exitTrigger = exitGo.AddComponent<LevelExitTrigger>();
            var soExit = new SerializedObject(exitTrigger);
            soExit.FindProperty("_session").objectReferenceValue = runSession;
            soExit.ApplyModifiedPropertiesWithoutUndo();

            // Intro Shadows (AdeleShadow_background & AdeleShadow_foreground)
            Transform shadowBg = CreateIntroShadow("AdeleShadow_background", DeathArtRoot + "/FxAdele/AdeleShadow_background.png", spriteUnlit, "Background", 2);
            Transform shadowFg = CreateIntroShadow("AdeleShadow_foreground", DeathArtRoot + "/FxAdele/AdeleShadow_foreground.png", spriteUnlit, "Foreground", 5);

            // 11. Four Distinct Root Canvases + Cinematic Overlays Canvas + EventSystem
            // 11a. PlayerHUD (Root Canvas #1)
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

            // 11b. UI_BossHealthBar (Root Canvas #2)
            var bossHudGo = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.UiBossHealthBar);
            bossHudGo.name = "UI_BossHealthBar";
            BossHealthBarHud bossHealthHud = bossHudGo.GetComponent<BossHealthBarHud>();

            // 11c. DefeatScreen (Root Canvas #3, ornate 9-slice gothic modal + clean Vietnamese victory copy)
            DefeatScreen defeatScreen = CreateDefeatScreenRoot(runSession, displayFont, bodyFont);
            var soRestart = new SerializedObject(runRestart);
            soRestart.FindProperty("_screen").objectReferenceValue = defeatScreen;
            soRestart.ApplyModifiedPropertiesWithoutUndo();

            // 11d. BossScreenFadeOverlay (Root Canvas #4)
            BossScreenFadeOverlay fadeOverlay = CreateBossScreenFadeOverlayRoot(hitStop);

            // 11e. BossCinematicOverlays (UltiEdgeVignette + CinematicLetterbox + BossScreenFlashOverlay + ornate 9-slice BossTitleCard; NO ScreenSpace UltiDarkness!)
            CreateCinematicOverlaysCanvas(
                displayFont,
                bodyFont,
                hitStop,
                out BossScreenFlashOverlay flashOverlay,
                out CanvasGroup titleCardGroup,
                out CanvasGroup ultiEdgeVignette,
                out BossCinematicLetterboxOverlay cinematicLetterbox);

            // 11e2. World-space Cathedral Sky-Vortex Lightning FX for DeathDefeatState Beat 7
            DeathDefeatLightningFx defeatLightningFx = CreateDefeatLightningFx(addMat, hitStop);

            // 11f. EventSystem (UI input module wired to InputSystem_Actions)
            CreateEventSystemRoot();

            // 12. Boss_Death prefab instance wired to scene (world-space _ultiDarknessBackdrop + _ultiEdgeVignette, UI _ultiDarkness null)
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
            soBoss.FindProperty("_ultiDarkness").objectReferenceValue = null;
            soBoss.FindProperty("_ultiDarknessBackdrop").objectReferenceValue = ultiDarknessBackdrop;
            SerializedProperty arenaMistProp = soBoss.FindProperty("_arenaFloorMist");
            if (arenaMistProp != null)
            {
                arenaMistProp.objectReferenceValue = mistArenaFloorSr;
            }

            soBoss.FindProperty("_ultiEdgeVignette").objectReferenceValue = ultiEdgeVignette;
            soBoss.FindProperty("_cinematicLetterbox").objectReferenceValue = cinematicLetterbox;
            soBoss.FindProperty("_defeatLightningFx").objectReferenceValue = defeatLightningFx;
            SerializedProperty wallsProp = soBoss.FindProperty("_arenaWalls");
            wallsProp.arraySize = 2;
            wallsProp.GetArrayElementAtIndex(0).objectReferenceValue = leftWall;
            wallsProp.GetArrayElementAtIndex(1).objectReferenceValue = rightWall;
            soBoss.FindProperty("_bossDoor").objectReferenceValue = bossDoorWall.GetComponent<BoxCollider2D>();
            soBoss.FindProperty("_runSession").objectReferenceValue = runSession;
            soBoss.ApplyModifiedPropertiesWithoutUndo();

            // 12b. Grounded 2D Contact Shadows for Player & Boss Death (zero modification to Player.prefab!)
            BossArenaContactShadow bossContactShadow = BuildGroundedContactShadows(playerGo.transform, bossGo.transform, bossCtrl, data, spriteUnlit, addMat);

            // 13. Wire BossEncounterController
            EnsureAndWireSkyAtmosphereTargets(skyRig);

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
            soEnc.FindProperty("_ultiDarknessOverlay").objectReferenceValue = null;
            soEnc.FindProperty("_ultiDarknessObject").objectReferenceValue = null;
            soEnc.FindProperty("_ultiDarknessBackdrop").objectReferenceValue = ultiDarknessBackdrop;
            soEnc.FindProperty("_ultiEdgeVignette").objectReferenceValue = ultiEdgeVignette;
            soEnc.FindProperty("_bossTitleCanvasGroup").objectReferenceValue = titleCardGroup;
            soEnc.FindProperty("_cinematicLetterbox").objectReferenceValue = cinematicLetterbox;
            soEnc.FindProperty("_defeatLightningFx").objectReferenceValue = defeatLightningFx;
            soEnc.FindProperty("_defeatScreen").objectReferenceValue = defeatScreen;
            soEnc.FindProperty("_chainPrefab").objectReferenceValue = prefabs.DeathChain.GetComponent<DeathChainEntity>();
            soEnc.FindProperty("_shadowBackground").objectReferenceValue = shadowBg;
            soEnc.FindProperty("_shadowForeground").objectReferenceValue = shadowFg;
            soEnc.FindProperty("_musicIntroSource").objectReferenceValue = musicIntroSrc;
            soEnc.FindProperty("_musicLoopSource").objectReferenceValue = musicLoopSrc;
            soEnc.FindProperty("_sfxSource").objectReferenceValue = encounterSfxSrc;
            soEnc.FindProperty("_arenaAmbienceSource").objectReferenceValue = ambienceSrc;
            soEnc.FindProperty("_arrivalDiveSpeed").floatValue = EnterDeathArenaSequence.DefaultDiveSpeed;
            soEnc.ApplyModifiedPropertiesWithoutUndo();

            BossDeathPhase2Data p2Data = AssetDatabase.LoadAssetAtPath<BossDeathPhase2Data>(BossPhase2DataPath);
            GameObject p2Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsRoot + "/Boss_Death_Phase2.prefab");
            if (p2Data != null && p2Prefab != null)
            {
                WirePhase2InDeathArenaScene(
                    p2Data,
                    p2Prefab,
                    encounter,
                    bossCtrl,
                    playerCtrl,
                    bounds,
                    camFollow,
                    hitStop,
                    vfxSpawner,
                    runSession,
                    bossHealthHud,
                    flashOverlay,
                    ultiDarknessBackdrop,
                    ultiEdgeVignette,
                    skyRig,
                    cinematicLetterbox,
                    defeatLightningFx,
                    bossContactShadow,
                    leftWall,
                    rightWall,
                    bossDoorWall.gameObject,
                    systemsGo,
                    playerHudGo);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, DeathArenaScenePath))
            {
                throw new InvalidOperationException($"Failed to save {DeathArenaScenePath}.");
            }
        }

        private static SpriteRenderer CreateUltiDarknessBackdrop(Material spriteUnlit)
        {
            Sprite whitePixel = LoadRequired<Sprite>(WhitePixelSpritePath);
            var go = new GameObject("UltiDarknessBackdrop");
            go.transform.position = new Vector3(0f, 4.8f, 0f);
            go.transform.localScale = new Vector3(960f, 600f, 1f);

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = whitePixel;
            sr.sharedMaterial = spriteUnlit;
            sr.sortingLayerName = "Actors";
            sr.sortingOrder = -20; // Strictly in front of Parallax/Background/Mist/Ground, strictly behind Death_Chain (-2), Player (0), Boss (10), VFX, UI!
            sr.color = new Color(0.03f, 0.02f, 0.07f, 0f); // Deep Dead Cells nocturnal blackout void
            sr.enabled = false;
            return sr;
        }

        private static void BuildAdeleArenaArchitectureAndColliders(Material spriteLit, Material exitDoorMat, Material emissiveAmberMat)
        {
            var archRoot = new GameObject("DeathArena_Architecture");

            // 1. Solid collision bounds on layer Ground (6): flat floor top == FloorY (0.0), open-sky invisible ceiling cap
            var collidersRoot = new GameObject("SolidColliders");
            collidersRoot.transform.SetParent(archRoot.transform, false);

            CreateSolidGroundBox(collidersRoot.transform, "ArenaFloor", new Vector2(0f, FloorY - 2f), new Vector2(64f, 4f));
            CreateSolidGroundBox(collidersRoot.transform, "ArenaCeilingBounds", new Vector2(0f, CeilingY + 2f), new Vector2(64f, 4f));
            CreateSolidGroundBox(collidersRoot.transform, "OuterWallLeft", new Vector2(-28f, 7.5f), new Vector2(4f, 23f));
            CreateSolidGroundBox(collidersRoot.transform, "OuterWallRight", new Vector2(28f, 7.5f), new Vector2(4f, 23f));

            // 2. Official 24 PPU adeleArena floor & sub-floor bedrock (top edge == exact FloorY = 0.0u, ZERO GothicDungeon!)
            Sprite dirtSprite = LoadRequired<Sprite>(ArenaTilesRoot + "/dirt.png");
            Sprite[] floorStampsWide = LoadArenaTileSeries("floorStamp_", 12, 21);
            Sprite[] stoneStamps = LoadArenaTileSeries("stoneStamp_", 0, 11);
            Sprite[] stoneWalls = LoadArenaTileSeries("stoneWall_", 0, 7);
            Sprite[] backWalls = LoadArenaTileSeries("backWall_", 0, 9);
            Sprite[] roofMoss = LoadArenaTileSeries("roofMoss_", 0, 2);
            Sprite[] groundFoliage = LoadArenaTileSeries("groundFoliage_", 0, 1);
            Sprite[] stampWallsMed = LoadArenaTileSeries("stampWallMedium_", 0, 5);
            Sprite[] leaves = LoadArenaTileSeries("leaf_", 0, 6);

            var floorVisualRoot = new GameObject("FloorMasonry_AdeleArena");
            floorVisualRoot.transform.SetParent(archRoot.transform, false);

            // Pitch-black solid bedrock skirt spanning [-36..+36] x [-10..0.0] (top strictly flush with FloorY = 0.0)
            CreateSceneSprite(
                floorVisualRoot.transform,
                "Bedrock_SolidBase",
                dirtSprite,
                spriteLit,
                new Vector3(0f, FloorY - 5.0f, 0f),
                new Vector3(72f, 10f, 1f),
                "Ground",
                -5,
                Color.white);

            // Carved skull-masonry floor slabs (72x48 @ 24 PPU = 3.0u x 2.0u -> centerY = -1.0u => top == 0.0u EXACT!)
            for (int i = 0; i < 20; i++)
            {
                float x = -28.5f + i * 3.0f;
                Sprite slab = floorStampsWide[Mathf.Abs(i * 7 + 3) % floorStampsWide.Length];
                CreateSceneSprite(
                    floorVisualRoot.transform,
                    $"FloorSlab_{i}",
                    slab,
                    spriteLit,
                    new Vector3(x, FloorY - 1.0f, 0f),
                    Vector3.one,
                    "Ground",
                    -2,
                    Color.white);
            }

            // Subtle weathered stone strata in sub-floor bedrock
            for (int i = 0; i < 14; i++)
            {
                float x = -26f + i * 4.0f + ((i % 2 == 0) ? 0.5f : -0.4f);
                float y = FloorY - 3.1f - (i % 3) * 0.7f;
                Sprite stamp = stoneStamps[Mathf.Abs(i * 5 + 1) % stoneStamps.Length];
                CreateSceneSprite(
                    floorVisualRoot.transform,
                    $"SubFloorStrata_{i}",
                    stamp,
                    spriteLit,
                    new Vector3(x, y, 0f),
                    Vector3.one,
                    "Ground",
                    -4,
                    new Color(0.76f, 0.80f, 0.86f, 0.90f));
            }

            // Organic damp moss hanging over the floor edge (strictly at/below FloorY so player boots stay crisp)
            float[] foliageXs = { -22.5f, -16.8f, -9.8f, -2.0f, 4.2f, 10.6f, 18.0f, 23.8f };
            for (int i = 0; i < foliageXs.Length; i++)
            {
                Sprite fsp = groundFoliage[i % groundFoliage.Length];
                CreateSceneSprite(
                    floorVisualRoot.transform,
                    $"FloorLipMoss_{i}",
                    fsp,
                    spriteLit,
                    new Vector3(foliageXs[i], FloorY - 0.52f, 0f),
                    new Vector3(0.85f, 0.85f, 1f),
                    "Ground",
                    2,
                    new Color(0.72f, 0.86f, 0.78f, 0.92f));
            }

            // Scattered fallen gothic leaves resting softly on stone floor
            float[] leafXs = { -20.2f, -14.8f, -7.2f, 0.6f, 7.8f, 15.2f, 19.6f };
            for (int i = 0; i < leafXs.Length; i++)
            {
                Sprite lsp = leaves[i % leaves.Length];
                CreateSceneSprite(
                    floorVisualRoot.transform,
                    $"FloorLeaf_{i}",
                    lsp,
                    spriteLit,
                    new Vector3(leafXs[i], FloorY + 0.14f, 0f),
                    new Vector3(0.85f, 0.85f, 1f),
                    "Ground",
                    2,
                    new Color(0.66f, 0.76f, 0.72f, 0.85f));
            }

            // Low outer retaining parapet walls at extreme west (-28..-26) and extreme east (+26..+28) — OPEN SKY everywhere!
            var perimeterRoot = new GameObject("OuterParapets_OpenSky");
            perimeterRoot.transform.SetParent(archRoot.transform, false);
            CreateSceneSprite(perimeterRoot.transform, "WestRetainingWall", dirtSprite, spriteLit, new Vector3(-28.5f, 5.5f, 0f), new Vector3(5f, 11f, 1f), "Ground", 0, Color.white);
            CreateSceneSprite(perimeterRoot.transform, "EastRetainingWall", dirtSprite, spriteLit, new Vector3(28.5f, 5.5f, 0f), new Vector3(5f, 11f, 1f), "Ground", 0, Color.white);
            for (int row = 0; row < 10; row++)
            {
                CreateSceneSprite(perimeterRoot.transform, $"WestStoneEdge_{row}", stoneWalls[row % stoneWalls.Length], spriteLit, new Vector3(-26.15f, row + 0.5f, 0f), Vector3.one, "Ground", 1, Color.white);
                CreateSceneSprite(perimeterRoot.transform, $"EastStoneEdge_{row}", stoneWalls[(row + 3) % stoneWalls.Length], spriteLit, new Vector3(26.15f, row + 0.5f, 0f), Vector3.one, "Ground", 1, Color.white);
            }

            // DAEntrance atmospheric ruined courtyard abutment (left far side only, low broken parapet, open sky above!)
            var entranceDeco = new GameObject("DAEntrance_CourtyardRuin");
            entranceDeco.transform.SetParent(archRoot.transform, false);
            for (int x = -25; x <= -21; x++)
            {
                int colHeight = x <= -24 ? 4 : (x <= -22 ? 3 : 2);
                for (int y = 0; y < colHeight; y++)
                {
                    Sprite bw = backWalls[Mathf.Abs(x * 3 + y * 5) % backWalls.Length];
                    CreateSceneSprite(
                        entranceDeco.transform,
                        $"EntranceWall_{x}_{y}",
                        bw,
                        spriteLit,
                        new Vector3(x + 0.5f, FloorY + y + 0.5f, 0f),
                        Vector3.one,
                        "Background",
                        -7,
                        new Color(0.76f, 0.80f, 0.88f, 1f));
                }
            }

            CreateSceneSprite(entranceDeco.transform, "EntranceWallStamp", stampWallsMed[0], spriteLit, new Vector3(-23.5f, FloorY + 1.5f, 0f), Vector3.one, "Background", -6, new Color(0.80f, 0.84f, 0.90f, 1f));
            CreateSceneSprite(entranceDeco.transform, "EntranceRoofMoss", roofMoss[0], spriteLit, new Vector3(-23.0f, FloorY + 3.4f, 0f), Vector3.one, "Background", -5, new Color(0.75f, 0.86f, 0.80f, 0.92f));
            Sprite archSprite = LoadRequired<Sprite>(ArenaTilesRoot + "/smallDoorMetaFront.png");
            CreateSceneSprite(entranceDeco.transform, "EntranceArchway", archSprite, spriteLit, new Vector3(-23.2f, FloorY + 2.0f, 0f), Vector3.one, "Background", -5, new Color(0.82f, 0.86f, 0.92f, 1f));

            // 3. Two authentic DAMiddle one-way bone-wood platforms at y = 3.75u (matching DAMiddle.tmx y=12!)
            var platformsRoot = new GameObject("DAMiddle_OneWayPlatforms");
            platformsRoot.transform.SetParent(archRoot.transform, false);
            BuildOneWayWoodenPlatform(platformsRoot.transform, "OneWayPlatform_Left", -8.5f, -2.5f, WoodenPlatformTopY, spriteLit);
            BuildOneWayWoodenPlatform(platformsRoot.transform, "OneWayPlatform_Right", 2.5f, 8.5f, WoodenPlatformTopY, spriteLit);

            // 4. DAExit monumental gothic exit archway (exitDoor.png with amber #FF00FF remap + PortalBackOut_0.png)
            var exitArchRoot = new GameObject("DAExit_PortalMonument");
            exitArchRoot.transform.SetParent(archRoot.transform, false);

            Sprite exitDoorSprite = LoadRequired<Sprite>(ArenaTilesRoot + "/exitDoor.png");
            CreateSceneSprite(
                exitArchRoot.transform,
                "DAExit_OssuaryArch",
                exitDoorSprite,
                exitDoorMat,
                new Vector3(19.6f, FloorY + exitDoorSprite.bounds.extents.y, 0f),
                Vector3.one,
                "Background",
                -5,
                Color.white);

            // Tuck PortalBackOut_0 cleanly inside the ossuary archway doorway so jagged skull ribs frame it with zero box edges!
            Sprite portalBackOut = LoadRequired<Sprite>(ArenaTilesRoot + "/PortalBackOut_0.png");
            CreateSceneSprite(
                exitArchRoot.transform,
                "DAExit_PortalBackOut",
                portalBackOut,
                spriteLit,
                new Vector3(21.4f, FloorY + portalBackOut.bounds.extents.y * 0.88f, 0f),
                new Vector3(0.82f, 0.88f, 1f),
                "Background",
                -8,
                new Color(0.95f, 0.94f, 0.98f, 1f));

            // Stone arch trim anchoring the exit portal seamlessly onto the ossuary courtyard
            CreateSceneSprite(
                exitArchRoot.transform,
                "DAExit_StoneFrame",
                archSprite,
                spriteLit,
                new Vector3(21.4f, FloorY + 2.15f, 0f),
                new Vector3(1.18f, 1.15f, 1f),
                "Background",
                -6,
                new Color(0.84f, 0.88f, 0.94f, 1f));

            // Tightly clamped golden-amber portal glow framed strictly INSIDE the exit archway (never bleeding onto right masonry!)
            Sprite fxGlowWhite = LoadRequired<Sprite>(FxGlowWhiteSpritePath);
            CreateSceneSprite(
                exitArchRoot.transform,
                "DAExit_PortalHalo",
                fxGlowWhite,
                emissiveAmberMat,
                new Vector3(21.4f, FloorY + 2.1f, 0f),
                new Vector3(0.52f, 0.78f, 1f),
                "Background",
                -4,
                new Color(1.0f, 1.0f, 1.0f, 0.26f));
        }

        private static void BuildOneWayWoodenPlatform(
            Transform parent,
            string name,
            float xMin,
            float xMax,
            float topY,
            Material spriteLit)
        {
            float width = xMax - xMin;
            float centerX = (xMin + xMax) * 0.5f;

            var platformGo = new GameObject(name) { layer = OneWayPlatformLayer };
            platformGo.transform.SetParent(parent, false);
            platformGo.transform.position = new Vector3(centerX, topY - 0.15f, 0f);

            BoxCollider2D col = platformGo.AddComponent<BoxCollider2D>();
            col.size = new Vector2(width, 0.30f);
            col.offset = Vector2.zero;
            col.isTrigger = false;
            col.usedByEffector = true;

            PlatformEffector2D effector = platformGo.AddComponent<PlatformEffector2D>();
            effector.useOneWay = true;
            effector.useOneWayGrouping = true;
            effector.surfaceArc = 160f;
            effector.useColliderMask = false;

            Sprite leftPlank = LoadRequired<Sprite>(ArenaTilesRoot + "/woodenPlatform_left.png");
            Sprite rightPlank = LoadRequired<Sprite>(ArenaTilesRoot + "/woodenPlatform_right.png");
            Sprite[] midPlanks = LoadArenaTileSeries("woodenPlatform_", 0, 4);
            Sprite cornerLeft = LoadRequired<Sprite>(ArenaTilesRoot + "/woodenCornerLeft.png");
            Sprite cornerRight = LoadRequired<Sprite>(ArenaTilesRoot + "/woodenCornerRight.png");

            var artGo = new GameObject("Visual");
            artGo.transform.SetParent(platformGo.transform, false);

            // woodenPlatform_* is 24x48 @ 24 PPU (1u x 2u); opaque top rib starts at pixel y=20 (+4px = +0.1667u above center).
            // Centering sprites at world Y = topY - 0.1667f places the walkable surface flush with topY!
            int plankCount = Mathf.Max(2, Mathf.RoundToInt(width));
            float spriteWorldY = topY - (4f / 24f);
            for (int i = 0; i < plankCount; i++)
            {
                Sprite sp = i == 0
                    ? leftPlank
                    : (i == plankCount - 1 ? rightPlank : midPlanks[i % midPlanks.Length]);
                float worldX = xMin + i + 0.5f;
                CreateSceneSprite(
                    artGo.transform,
                    $"Plank_{i}",
                    sp,
                    spriteLit,
                    new Vector3(worldX, spriteWorldY, 0f),
                    Vector3.one,
                    "Ground",
                    -2,
                    new Color(0.78f, 0.76f, 0.73f, 1f));
            }

            CreateSceneSprite(artGo.transform, "CornerLeft", cornerLeft, spriteLit, new Vector3(xMin + 0.35f, topY - 0.85f, 0f), new Vector3(0.65f, 0.65f, 1f), "Ground", -3, new Color(0.71f, 0.70f, 0.66f, 0.95f));
            CreateSceneSprite(artGo.transform, "CornerRight", cornerRight, spriteLit, new Vector3(xMax - 0.35f, topY - 0.85f, 0f), new Vector3(0.65f, 0.65f, 1f), "Ground", -3, new Color(0.71f, 0.70f, 0.66f, 0.95f));
        }

        private static DeathArenaWall BuildDistinctGothicBossDoor(BossDeathData data, Material spriteLit, Vector3 position)
        {
            var root = new GameObject("BossDoor") { layer = GroundLayer };
            root.transform.position = position;

            BoxCollider2D col = root.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1.5f, CeilingY);
            col.offset = new Vector2(0f, CeilingY * 0.5f);
            col.isTrigger = false;
            col.enabled = true;

            AudioSource audio = root.AddComponent<AudioSource>();
            Configure2DAudioSource(audio);

            var visualRoot = new GameObject("Visual");
            visualRoot.transform.SetParent(root.transform, false);

            Sprite archSprite = LoadRequired<Sprite>(ArenaTilesRoot + "/smallDoorMetaFront.png");
            Sprite hingeSprite = LoadRequired<Sprite>(ArenaTilesRoot + "/hingeSmallDoor.png");
            Sprite[] chains = LoadArenaTileSeries("chain_", 0, 4);
            Sprite chainAnchor = LoadRequired<Sprite>(ArenaTilesRoot + "/chainAnchor.png");

            // Ornate gothic stone arch frame + hanging iron chain portcullis (completely distinct from Death_ArenaWall!)
            CreateSceneSprite(visualRoot.transform, "GateArch", archSprite, spriteLit, new Vector3(0f, 2.0f, 0f), new Vector3(1.1f, 1.35f, 1f), "Ground", 0, new Color(0.76f, 0.80f, 0.88f, 1f), localCoords: true);
            CreateSceneSprite(visualRoot.transform, "GateHingeL", hingeSprite, spriteLit, new Vector3(-0.75f, 1.8f, 0f), Vector3.one, "Ground", 1, Color.white, localCoords: true);
            CreateSceneSprite(visualRoot.transform, "GateHingeR", hingeSprite, spriteLit, new Vector3(0.75f, 1.8f, 0f), new Vector3(-1f, 1f, 1f), "Ground", 1, Color.white, localCoords: true);
            CreateSceneSprite(visualRoot.transform, "GateChainAnchor", chainAnchor, spriteLit, new Vector3(0f, 5.2f, 0f), Vector3.one, "Ground", 1, Color.white, localCoords: true);

            float[] barXs = { -0.45f, 0f, 0.45f };
            for (int b = 0; b < barXs.Length; b++)
            {
                for (int c = 0; c < 5; c++)
                {
                    CreateSceneSprite(
                        visualRoot.transform,
                        $"GateBar_{b}_{c}",
                        chains[(b + c) % chains.Length],
                        spriteLit,
                        new Vector3(barXs[b], 0.5f + c * 1.0f, 0f),
                        Vector3.one,
                        "Ground",
                        0,
                        new Color(0.72f, 0.78f, 0.86f, 1f),
                        localCoords: true);
                }
            }

            DeathArenaWall door = root.AddComponent<DeathArenaWall>();
            var so = new SerializedObject(door);
            so.FindProperty("_wallCollider").objectReferenceValue = col;
            so.FindProperty("_visualRoot").objectReferenceValue = visualRoot.transform;
            so.FindProperty("_audioSource").objectReferenceValue = audio;
            so.FindProperty("_closeSfx").objectReferenceValue = data.Audio.ArenaWallCloseSfx;
            so.FindProperty("_inwardSign").intValue = -1;
            so.FindProperty("_visualSortingLayerName").stringValue = "Ground";
            so.FindProperty("_visualSortingOrder").intValue = 0;
            so.FindProperty("_enforceVisualSorting").boolValue = false;
            so.FindProperty("_startClosed").boolValue = true;
            so.FindProperty("_slideDuration").floatValue = DeathArenaWall.DefaultSlideDuration;
            so.FindProperty("_openOffsetY").floatValue = 6f;
            so.ApplyModifiedPropertiesWithoutUndo();

            return door;
        }

        private static SpriteRenderer BuildArenaLightingAndMist(
            Material spriteLit,
            Material addMat,
            Material emissiveCyanMat,
            Material moonRayMat,
            Material exitRayMat,
            Material particle2DMat,
            Material mistMat)
        {
            var lightsRoot = new GameObject("DeathArena_Lights");
            int[] gameplayLayers =
            {
                SortingLayer.NameToID("Default"),
                SortingLayer.NameToID("Background"),
                SortingLayer.NameToID("Ground"),
                SortingLayer.NameToID("Actors"),
                SortingLayer.NameToID("VFX")
            };

            Sprite lanternSprite = LoadRequired<Sprite>(WallLanternSpritePath);
            Sprite fxGlowSprite = LoadRequired<Sprite>(FxGlowWhiteSpritePath);
            Sprite pillarBase = LoadRequired<Sprite>(ArenaTilesRoot + "/stoneWall_0.png");
            Sprite collarCap = LoadRequired<Sprite>(ArenaTilesRoot + "/chainAnchor.png");
            Sprite sunbeamShaft = LoadRequired<Sprite>(SunbeamShaftSpritePath);

            // 6 Diegetic Turquoise Brasero / Gothic Lantern Sconces with sculpted chiaroscuro pools & TorchFlicker2D
            Color turquoiseLight = new Color32(74, 212, 255, 255); // #4AD4FF
            (string name, float x, float y, float intensity, float outer)[] sconces =
            {
                ("Brasero_EntranceWest", -21.5f, 2.35f, 1.85f, 7.2f),
                ("Brasero_EntranceEast", -15.2f, 2.35f, 1.72f, 6.8f),
                ("Brasero_ArenaFarLeft", -10.5f, 2.45f, 1.80f, 7.1f),
                ("Brasero_ArenaMidLeft", -3.8f, 2.45f, 1.65f, 6.6f),
                ("Brasero_ArenaMidRight", 3.8f, 2.45f, 1.65f, 6.6f),
                ("Brasero_ArenaFarRight", 10.5f, 2.45f, 1.80f, 7.1f)
            };

            for (int i = 0; i < sconces.Length; i++)
            {
                var s = sconces[i];
                CreateDiegeticBraseroSconce(
                    lightsRoot.transform,
                    s.name,
                    new Vector3(s.x, s.y, 0f),
                    lanternSprite,
                    pillarBase,
                    collarCap,
                    fxGlowSprite,
                    spriteLit,
                    emissiveCyanMat,
                    particle2DMat,
                    turquoiseLight,
                    s.intensity,
                    s.outer,
                    flickerSpeed: 2.6f + i * 0.16f,
                    flickerPhaseOffset: i * 1.15f,
                    gameplayLayers);
            }

            // Warm Amber Portal Beacons in DAExit (illuminating PortalBackOut_0, ossuary exit arch, and BossDoor walkway)
            CreateAccentPointLight(
                lightsRoot.transform,
                "Light_ExitArchApproach",
                new Vector3(16.8f, 3.0f, 0f),
                new Color32(255, 178, 86, 255),
                intensity: 1.75f,
                innerRadius: 1.6f,
                outerRadius: 9.2f,
                targetSortingLayers: gameplayLayers,
                useNormalMap: true);

            Light2D exitBeacon = CreateAccentPointLight(
                lightsRoot.transform,
                "Light_ExitPortalBeacon",
                new Vector3(21.2f, 2.8f, 0f),
                new Color32(255, 204, 110, 255), // #FFCC6E
                intensity: 2.35f,
                innerRadius: 2.0f,
                outerRadius: 10.8f,
                targetSortingLayers: gameplayLayers,
                useNormalMap: true);
            TorchFlicker2D exitFlicker = exitBeacon.gameObject.AddComponent<TorchFlicker2D>();
            exitFlicker.Configure(exitBeacon, baseIntensity: 2.35f, baseOuterRadius: 10.8f, amplitude: 0.06f, speed: 2.1f, phaseOffset: 0.5f);

            // Subtle moonlit airborne key light over DAMiddle so mid-air swings & platforms stay sculpted
            CreateAccentPointLight(
                lightsRoot.transform,
                "Light_MoonlitArenaKey",
                new Vector3(0.0f, 7.2f, 0f),
                new Color(0.58f, 0.74f, 0.98f, 1f),
                intensity: 0.80f,
                innerRadius: 2.8f,
                outerRadius: 13.0f,
                targetSortingLayers: new[] { SortingLayer.NameToID("Background"), SortingLayer.NameToID("Ground"), SortingLayer.NameToID("Actors") },
                useNormalMap: true);

            // Volumetric Moonlight & Exit God-Rays (reusing DeadCells/AdditiveGodRay2D — zero new shaders!)
            var godRaysRoot = new GameObject("GodRays");
            godRaysRoot.transform.SetParent(lightsRoot.transform, false);

            CreateVolumetricGodRay(
                godRaysRoot.transform, "MoonRay_Entrance", sunbeamShaft, moonRayMat,
                new Vector3(-15.5f, 6.3f, 0f), rotZ: -22f, scale: new Vector3(0.72f, 1.45f, 1f),
                sortingLayer: "ParallaxMid", sortingOrder: -2, tint: new Color(1f, 1f, 1f, 0.78f));

            CreateVolumetricGodRay(
                godRaysRoot.transform, "MoonRay_ArenaCenterLeft", sunbeamShaft, moonRayMat,
                new Vector3(-2.6f, 6.6f, 0f), rotZ: -20f, scale: new Vector3(0.92f, 1.55f, 1f),
                sortingLayer: "ParallaxMid", sortingOrder: -2, tint: new Color(1f, 1f, 1f, 0.95f));

            CreateVolumetricGodRay(
                godRaysRoot.transform, "MoonRay_ArenaCenterRight", sunbeamShaft, moonRayMat,
                new Vector3(5.4f, 6.4f, 0f), rotZ: -18f, scale: new Vector3(0.80f, 1.48f, 1f),
                sortingLayer: "ParallaxMid", sortingOrder: -2, tint: new Color(1f, 1f, 1f, 0.82f));

            CreateVolumetricGodRay(
                godRaysRoot.transform, "ExitRay_PortalShaft", sunbeamShaft, exitRayMat,
                new Vector3(19.8f, 4.4f, 0f), rotZ: -20f, scale: new Vector3(0.62f, 1.05f, 1f),
                sortingLayer: "Background", sortingOrder: -3, tint: Color.white);

            // Living Ambient Cathedral Soul Motes (28 max particles across [-24, 15] x [0.6, 11.5])
            CreateAmbientParticleField(
                lightsRoot.transform,
                "CathedralSoulMotes",
                position: new Vector3(-4.5f, 6.0f, 0f),
                boxScale: new Vector3(39.0f, 10.9f, 1f),
                maxParticles: 28,
                rateOverTime: 4.5f,
                lifetimeMin: 4.0f,
                lifetimeMax: 6.5f,
                speedMin: 0.18f,
                speedMax: 0.42f,
                sizeMin: 0.07f,
                sizeMax: 0.14f,
                colorStart: new Color32(115, 242, 255, 255), // #73F2FF
                colorEnd: new Color32(133, 204, 194, 255),   // #85CCC2
                peakAlpha: 0.55f,
                material: particle2DMat,
                sortingLayer: "Background",
                sortingOrder: -3);

            // Rising Golden Portal Dust Motes inside DAExit (14 max particles)
            CreateAmbientParticleField(
                lightsRoot.transform,
                "DAExit_GoldenDust",
                position: new Vector3(21.2f, 2.3f, 0f),
                boxScale: new Vector3(3.4f, 3.6f, 1f),
                maxParticles: 14,
                rateOverTime: 3.5f,
                lifetimeMin: 2.4f,
                lifetimeMax: 4.0f,
                speedMin: 0.25f,
                speedMax: 0.62f,
                sizeMin: 0.06f,
                sizeMax: 0.12f,
                colorStart: new Color32(255, 204, 122, 255), // #FFCC7A
                colorEnd: new Color32(236, 190, 86, 255),    // #ECBE56
                peakAlpha: 0.72f,
                material: particle2DMat,
                sortingLayer: "Background",
                sortingOrder: -3);

            // Low-lying spectral GroundMist hugging FloorY (pure neutral _MistColor so Phase 1 Mist_ArenaFloor supplies chartreuse and Phase 2 stays neutral!)
            SpriteRenderer mistArenaFloorSr = null;
            if (mistMat != null)
            {
                mistMat.SetColor("_MistColor", new Color(1f, 1f, 1f, 0.46f));
                EditorUtility.SetDirty(mistMat);

                Sprite whitePixel = LoadRequired<Sprite>(WhitePixelSpritePath);
                var mistRoot = new GameObject("GroundMist_DeathArena");
                var strip = new GameObject("Mist_ArenaFloor");
                strip.transform.SetParent(mistRoot.transform, false);
                strip.transform.position = new Vector3(0f, FloorY + 1.35f, 0f);
                strip.transform.localScale = new Vector3(56f * 24f, 2.7f * 24f, 1f);
                mistArenaFloorSr = strip.AddComponent<SpriteRenderer>();
                mistArenaFloorSr.sprite = whitePixel;
                mistArenaFloorSr.sharedMaterial = mistMat;
                mistArenaFloorSr.sortingLayerName = "Background";
                mistArenaFloorSr.sortingOrder = 105;
                mistArenaFloorSr.color = new Color(0.65f, 0.85f, 0.14f, 1f);
            }

            return mistArenaFloorSr;
        }

        private static void CreateVolumetricGodRay(
            Transform parent,
            string name,
            Sprite shaftSprite,
            Material godRayMat,
            Vector3 worldPos,
            float rotZ,
            Vector3 scale,
            string sortingLayer,
            int sortingOrder,
            Color tint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.Euler(0f, 0f, rotZ);
            go.transform.localScale = scale;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = shaftSprite;
            sr.sharedMaterial = godRayMat;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            sr.color = tint;
        }

        private static void CreateAmbientParticleField(
            Transform parent,
            string name,
            Vector3 position,
            Vector3 boxScale,
            int maxParticles,
            float rateOverTime,
            float lifetimeMin,
            float lifetimeMax,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            Color colorStart,
            Color colorEnd,
            float peakAlpha,
            Material material,
            string sortingLayer,
            int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetimeMin, lifetimeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.gravityModifier = -0.04f;
            main.startColor = new ParticleSystem.MinMaxGradient(colorStart, colorEnd);

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = rateOverTime;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = boxScale;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            vel.y = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(colorStart, 0f), new GradientColorKey(colorEnd, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peakAlpha, 0.35f), new GradientAlphaKey(peakAlpha * 0.85f, 0.72f), new GradientAlphaKey(0f, 1f) });
            colLife.color = grad;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = material;
                psr.sortingLayerName = sortingLayer;
                psr.sortingOrder = sortingOrder;
            }
        }

        private static void CreateDiegeticBraseroSconce(
            Transform parent,
            string name,
            Vector3 flamePos,
            Sprite lanternSprite,
            Sprite plinthSprite,
            Sprite collarCapSprite,
            Sprite fxGlowSprite,
            Material spriteLit,
            Material emissiveCyanMat,
            Material particle2DMat,
            Color lightColor,
            float intensity,
            float outerRadius,
            float flickerSpeed,
            float flickerPhaseOffset,
            int[] targetSortingLayers)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = flamePos;

            // Short gothic stone post anchoring the lantern diegetically down to FloorY
            var postGo = new GameObject("StonePost");
            postGo.transform.SetParent(go.transform, false);
            postGo.transform.position = new Vector3(flamePos.x, FloorY + 1.00f, 0f);
            postGo.transform.localScale = new Vector3(0.36f, 2.00f, 1f);
            SpriteRenderer postSr = postGo.AddComponent<SpriteRenderer>();
            postSr.sprite = plinthSprite;
            postSr.sharedMaterial = spriteLit;
            postSr.sortingLayerName = "Background";
            postSr.sortingOrder = -7;
            postSr.color = new Color(0.62f, 0.70f, 0.80f, 1f);

            // Wrought-iron collar cap tucked cleanly under the lantern housing
            var collarGo = new GameObject("IronCollarCap");
            collarGo.transform.SetParent(go.transform, false);
            collarGo.transform.position = new Vector3(flamePos.x, FloorY + 1.66f, 0f);
            collarGo.transform.localScale = new Vector3(0.32f, 0.22f, 1f);
            SpriteRenderer collarSr = collarGo.AddComponent<SpriteRenderer>();
            collarSr.sprite = collarCapSprite;
            collarSr.sharedMaterial = spriteLit;
            collarSr.sortingLayerName = "Background";
            collarSr.sortingOrder = -6;
            collarSr.color = new Color(0.36f, 0.48f, 0.58f, 1f);

            // Gothic wrought-iron lantern fixture tinted cool teal-iron so orange flame never fights spectral cyan
            var fixtureGo = new GameObject("LanternFixture");
            fixtureGo.transform.SetParent(go.transform, false);
            fixtureGo.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            SpriteRenderer fixtureSr = fixtureGo.AddComponent<SpriteRenderer>();
            fixtureSr.sprite = lanternSprite;
            fixtureSr.sharedMaterial = spriteLit;
            fixtureSr.sortingLayerName = "Background";
            fixtureSr.sortingOrder = -6;
            fixtureSr.color = new Color(0.58f, 0.86f, 0.96f, 1f);

            // HDR selective-bloom turquoise spectral flame core tucked cleanly inside the lantern glass
            var flameGo = new GameObject("SpectralFlameCore");
            flameGo.transform.SetParent(go.transform, false);
            flameGo.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            flameGo.transform.localScale = new Vector3(0.12f, 0.16f, 1f);
            SpriteRenderer flameSr = flameGo.AddComponent<SpriteRenderer>();
            flameSr.sprite = fxGlowSprite;
            flameSr.sharedMaterial = emissiveCyanMat;
            flameSr.sortingLayerName = "Background";
            flameSr.sortingOrder = -5;
            flameSr.color = new Color(0.75f, 1.0f, 1.0f, 0.92f);

            // Rising turquoise spectral embers (6 per brazier = 36 total)
            var emberGo = new GameObject("SpectralEmbers");
            emberGo.transform.SetParent(go.transform, false);
            emberGo.transform.localPosition = Vector3.zero;
            ParticleSystem ps = emberGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 6;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.09f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.35f, 0.92f, 1.0f, 0.85f));
            main.gravityModifier = -0.14f;
            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 3.0f;
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.20f;
            ParticleSystemRenderer psr = emberGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = particle2DMat;
                psr.sortingLayerName = "Background";
                psr.sortingOrder = -4;
            }

            Light2D braseroLight = CreateAccentPointLight(
                go.transform,
                "BraseroLight",
                flamePos,
                lightColor,
                intensity,
                innerRadius: 1.0f,
                outerRadius: outerRadius,
                targetSortingLayers: targetSortingLayers,
                useNormalMap: true);
            TorchFlicker2D flicker = braseroLight.gameObject.AddComponent<TorchFlicker2D>();
            flicker.Configure(braseroLight, intensity, outerRadius, amplitude: 0.09f, speed: flickerSpeed, phaseOffset: flickerPhaseOffset);
        }

        private static Light2D CreateAccentPointLight(
            Transform parent,
            string name,
            Vector3 position,
            Color color,
            float intensity,
            float innerRadius,
            float outerRadius,
            int[] targetSortingLayers,
            bool useNormalMap)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            Light2D light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.pointLightInnerRadius = innerRadius;
            light.pointLightOuterRadius = outerRadius;
            light.falloffIntensity = 0.62f;

            ConfigureLightSortingLayers(light, targetSortingLayers);
            if (useNormalMap)
            {
                var so = new SerializedObject(light);
                SerializedProperty qProp = so.FindProperty("m_NormalMapQuality");
                SerializedProperty dProp = so.FindProperty("m_NormalMapDistance");
                if (qProp != null) qProp.intValue = (int)Light2D.NormalMapQuality.Fast;
                if (dProp != null) dProp.floatValue = 3.2f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            return light;
        }

        private static void ConfigureLightSortingLayers(Light2D light, int[] targetSortingLayers, bool shadowsEnabled = false)
        {
            if (light == null || targetSortingLayers == null)
            {
                return;
            }

            var so = new SerializedObject(light);
            SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
            if (layersProp != null && layersProp.isArray)
            {
                layersProp.arraySize = targetSortingLayers.Length;
                for (int i = 0; i < targetSortingLayers.Length; i++)
                {
                    layersProp.GetArrayElementAtIndex(i).intValue = targetSortingLayers[i];
                }
            }

            SerializedProperty shadowsProp = so.FindProperty("m_ShadowsEnabled");
            if (shadowsProp != null)
            {
                shadowsProp.boolValue = shadowsEnabled;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static int[] GetAllSortingLayerIds()
        {
            return new[]
            {
                SortingLayer.NameToID("Default"),
                SortingLayer.NameToID("ParallaxFar"),
                SortingLayer.NameToID("ParallaxMid"),
                SortingLayer.NameToID("Background"),
                SortingLayer.NameToID("Ground"),
                SortingLayer.NameToID("Actors"),
                SortingLayer.NameToID("VFX"),
                SortingLayer.NameToID("Foreground")
            };
        }

        private static DeathArenaSkyRig BuildParallaxSkyAndFxLayers(
            Transform cameraTransform,
            Material addMat,
            Material spriteLit,
            Material spriteUnlit,
            Material vertexSwayMat)
        {
            var parallaxRoot = new GameObject("DeathArena_Parallax");

            // Layer 1: DeathArena_sky backdrop (official sky.png is already nocturnal emerald-teal #0C2D1F — use Color.white so it is never double-multiplied to black!)
            Sprite skyTile = LoadRequired<Sprite>(ArenaBgRoot + "/sky.png");
            var skyBgGo = new GameObject("DeathArena_sky");
            skyBgGo.transform.SetParent(parallaxRoot.transform, false);
            skyBgGo.transform.position = new Vector3(0f, 6.5f, 0f);
            skyBgGo.AddComponent<ParallaxLayer2D>().Configure(cameraTransform, new Vector2(0.30f, 0.30f), 0f, pixelSnap: false, pixelsPerUnit: 24f);
            CreateSceneSprite(skyBgGo.transform, "SkyFill", skyTile, spriteUnlit, Vector3.zero, new Vector3(2400f, 700f, 1f), "ParallaxFar", -40, Color.white, localCoords: true);
            Sprite whitePixelSky = LoadRequired<Sprite>(WhitePixelSpritePath);
            CreateSceneSprite(skyBgGo.transform, "SkyAtmosphereWash", whitePixelSky, spriteUnlit, Vector3.zero, new Vector3(3200f, 900f, 1f), "ParallaxFar", -39, new Color(0f, 0f, 0f, 0f), localCoords: true);

            // Layer 2: Sky_Skeleton Spine vortex rig (exact bone_perspectate scaleY=0.454 + all 10 slots from skeleton.json!)
            Sprite[] skySprites = AssetDatabase.LoadAllAssetsAtPath(SkeletonSkyPath).OfType<Sprite>().ToArray();
            var skyByName = skySprites.ToDictionary(s => s.name, StringComparer.Ordinal);
            if (skyByName.Count < 6)
            {
                throw new InvalidOperationException($"skeleton.png expected 6 sliced sub-sprites, found {skyByName.Count}.");
            }

            var skyRoot = new GameObject("Sky_Skeleton");
            skyRoot.transform.SetParent(parallaxRoot.transform, false);
            skyRoot.transform.position = new Vector3(0f, 8.2f, 0f);
            skyRoot.AddComponent<ParallaxLayer2D>().Configure(cameraTransform, new Vector2(0.14f, 0.05f), wrapWidthUnits: 0f, pixelSnap: false, pixelsPerUnit: 32f);

            var bonePerspectate = new GameObject("bone_perspectate");
            bonePerspectate.transform.SetParent(skyRoot.transform, false);
            bonePerspectate.transform.localPosition = Vector3.zero;
            bonePerspectate.transform.localScale = new Vector3(1f, DeathArenaSkyRig.PerspectiveScaleY, 1f);

            // Exact 10 Spine slots from skeleton.json scaled by 0.44f into open upper gothic sky
            const float RigScale = 0.44f;
            var spineSlots = new[]
            {
                (slot: "cloud8", region: "cloud5", x: -1.67f, y: 11.35f, sx: 1.2555f, sy: 1.2555f, rot: -78.08f, order: -35, mat: spriteUnlit, tint: new Color(0.76f, 0.88f, 1.00f, 0.72f)),
                (slot: "vortex", region: "vortex", x: 22.14f, y: 0.10f, sx: 1.0000f, sy: 1.0000f, rot: 90.26f, order: -34, mat: addMat, tint: new Color(0.58f, 0.90f, 1.00f, 0.85f)),
                (slot: "cloud0", region: "cloud0", x: -48.27f, y: 2.65f, sx: 1.0000f, sy: 1.0000f, rot: -89.43f, order: -33, mat: spriteUnlit, tint: new Color(0.46f, 0.64f, 0.86f, 0.78f)),
                (slot: "cloud4", region: "cloud4", x: -118.50f, y: 104.51f, sx: 1.0000f, sy: 1.0000f, rot: -19.18f, order: -32, mat: spriteUnlit, tint: new Color(0.50f, 0.68f, 0.90f, 0.70f)),
                (slot: "cloud6", region: "cloud4", x: -121.91f, y: -100.69f, sx: 1.3660f, sy: -1.3660f, rot: -31.21f, order: -31, mat: spriteUnlit, tint: new Color(0.48f, 0.66f, 0.88f, 0.66f)),
                (slot: "cloud2", region: "cloud2", x: -11.54f, y: 331.34f, sx: 1.8630f, sy: 1.8630f, rot: -148.84f, order: -30, mat: spriteUnlit, tint: new Color(0.42f, 0.58f, 0.82f, 0.60f)),
                (slot: "cloud3", region: "cloud2", x: -178.24f, y: -257.75f, sx: 1.8309f, sy: 1.8309f, rot: 0.00f, order: -29, mat: spriteUnlit, tint: new Color(0.42f, 0.58f, 0.82f, 0.56f)),
                (slot: "cloud7", region: "cloud1", x: -61.85f, y: 342.70f, sx: -2.0023f, sy: 1.7421f, rot: -54.52f, order: -28, mat: spriteUnlit, tint: new Color(0.38f, 0.54f, 0.76f, 0.52f)),
                (slot: "cloud1", region: "cloud1", x: 315.88f, y: 160.62f, sx: 2.1437f, sy: 2.1437f, rot: 34.23f, order: -27, mat: spriteUnlit, tint: new Color(0.38f, 0.54f, 0.76f, 0.52f)),
                (slot: "cloud5", region: "cloud1", x: -152.88f, y: -216.29f, sx: 3.1480f, sy: -2.5421f, rot: -97.59f, order: -26, mat: spriteUnlit, tint: new Color(0.36f, 0.50f, 0.72f, 0.46f))
            };

            var rigLayers = new DeathArenaSkyRig.RotatingLayer[spineSlots.Length];
            for (int i = 0; i < spineSlots.Length; i++)
            {
                var s = spineSlots[i];
                if (!skyByName.TryGetValue(s.region, out Sprite sp))
                {
                    throw new InvalidOperationException($"Missing sliced sky sprite '{s.region}' on {SkeletonSkyPath}.");
                }

                // Bone pivot rotates cleanly around vortex center while child sprite holds Spine attachment offset
                var boneGo = new GameObject($"bone_rotate_{s.slot}");
                boneGo.transform.SetParent(bonePerspectate.transform, false);
                boneGo.transform.localPosition = Vector3.zero;

                var slotGo = new GameObject($"Sky_{s.slot}");
                slotGo.transform.SetParent(boneGo.transform, false);
                slotGo.transform.localPosition = new Vector3((s.x / 32f) * RigScale, (s.y / 32f) * RigScale, 0f);
                slotGo.transform.localRotation = Quaternion.Euler(0f, 0f, s.rot);
                slotGo.transform.localScale = new Vector3(s.sx * RigScale, s.sy * RigScale, 1f);

                SpriteRenderer sr = slotGo.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.sharedMaterial = s.mat;
                sr.sortingLayerName = "ParallaxFar";
                sr.sortingOrder = s.order;
                sr.color = s.tint;

                bool isOuter = s.slot == "cloud1" || s.slot == "cloud2" || s.slot == "cloud3" || s.slot == "cloud5" || s.slot == "cloud7";
                rigLayers[i] = new DeathArenaSkyRig.RotatingLayer
                {
                    Target = boneGo.transform,
                    DegreesPerSecond = isOuter
                        ? DeathArenaSkyRig.DefaultOuterCloudCounterDegreesPerSecond * (0.85f + (i % 3) * 0.15f)
                        : DeathArenaSkyRig.DefaultVortexDegreesPerSecond * (0.90f + (i % 3) * 0.12f)
                };
            }

            DeathArenaSkyRig skyRig = skyRoot.AddComponent<DeathArenaSkyRig>();
            skyRig.Configure(bonePerspectate.transform, rigLayers, DeathArenaSkyRig.PerspectiveScaleY);

            // Layer 3: DeathArena_fogBG (luminous cool-horizon lift grading smoothly to upper sky so actors & ruins pop)
            Sprite fogBgSprite = LoadRequired<Sprite>(ArenaBgRoot + "/parallax_fogBG.png");
            var fogBgGo = new GameObject("DeathArena_fogBG");
            fogBgGo.transform.SetParent(parallaxRoot.transform, false);
            fogBgGo.transform.position = new Vector3(0f, 5.2f, 0f);
            fogBgGo.AddComponent<ParallaxLayer2D>().Configure(cameraTransform, new Vector2(0.35f, 0.25f), 0f, pixelSnap: false, pixelsPerUnit: 24f);
            CreateSceneSprite(fogBgGo.transform, "FogBand", fogBgSprite, spriteUnlit, Vector3.zero, new Vector3(1440f, 1.05f, 1f), "ParallaxFar", -22, new Color(0.36f, 0.64f, 0.76f, 0.70f), localCoords: true);

            // Layers 4-9: All 6 FxGhost layers on ParallaxFar (-18..-10), scaled 0.95..1.05 with compensated negative X anchors
            // (1373x366 sheets store visible art at x=521..1373px right of center!) and authentic Dead Cells alphas so ghosts/spectres/fog
            // read unmistakably across the open mid-upper emerald sky above the bone ridge!
            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform, "DeathArena_glowFX", cameraTransform,
                scrollX: 0.37f, alpha: 0.26f, animSpeed: 0.2f, material: addMat,
                sortingLayer: "ParallaxFar", sortingOrderBase: -18, position: new Vector3(-11.5f, 7.2f, 0f), scale: 1.00f,
                clipGroups: new[] { "fx_glow" },
                mode: DeathArenaFxGhostController.PlaybackMode.Continuous, minCd: 4f, maxCd: 6f, secMin: 0f, secMax: 0f);

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform, "DeathArena_fogFX", cameraTransform,
                scrollX: 0.36f, alpha: 0.42f, animSpeed: 0.2f, material: spriteUnlit,
                sortingLayer: "ParallaxFar", sortingOrderBase: -17, position: new Vector3(-13.0f, 7.6f, 0f), scale: 1.05f,
                clipGroups: new[] { "fx_fog1", "fx_fog2" },
                mode: DeathArenaFxGhostController.PlaybackMode.OneShotCooldown, minCd: 4.0f, maxCd: 6.0f, secMin: 0.0f, secMax: 1.5f);

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform, "DeathArena_ghostFX", cameraTransform,
                scrollX: 0.37f, alpha: 0.68f, animSpeed: 0.4f, material: spriteUnlit,
                sortingLayer: "ParallaxFar", sortingOrderBase: -15, position: new Vector3(-15.5f, 8.6f, 0f), scale: 1.00f,
                clipGroups: new[] { "fx_ghost1" },
                mode: DeathArenaFxGhostController.PlaybackMode.Continuous, minCd: 4f, maxCd: 6f, secMin: 0f, secMax: 0f);

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform, "DeathArena_phantomFX", cameraTransform,
                scrollX: 0.38f, alpha: 0.58f, animSpeed: 0.3f, material: spriteUnlit,
                sortingLayer: "ParallaxFar", sortingOrderBase: -14, position: new Vector3(-21.0f, 8.4f, 0f), scale: 1.00f,
                clipGroups: new[] { "fx_phantom" },
                mode: DeathArenaFxGhostController.PlaybackMode.Continuous, minCd: 4f, maxCd: 6f, secMin: 0f, secMax: 0f);

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform, "DeathArena_spectreFX", cameraTransform,
                scrollX: 0.39f, alpha: 0.28f, animSpeed: 0.3f, material: addMat,
                sortingLayer: "ParallaxFar", sortingOrderBase: -13, position: new Vector3(-14.0f, 8.8f, 0f), scale: 0.98f,
                clipGroups: new[] { "fx_spectre1", "fx_spectre2" },
                mode: DeathArenaFxGhostController.PlaybackMode.OneShotCooldown, minCd: 1.0f, maxCd: 1.5f, secMin: 0.0f, secMax: 0.5f);

            CreateAnimatedParallaxFxLayer(
                parallaxRoot.transform, "DeathArena_spectreLoopFX", cameraTransform,
                scrollX: 0.39f, alpha: 0.50f, animSpeed: 0.2f, material: spriteUnlit,
                sortingLayer: "ParallaxFar", sortingOrderBase: -11, position: new Vector3(-17.5f, 8.5f, 0f), scale: 1.00f,
                clipGroups: new[] { "fx_spectre3" },
                mode: DeathArenaFxGhostController.PlaybackMode.Continuous, minCd: 4f, maxCd: 6f, secMin: 0f, secMax: 0f);

            // Layers 10-11: Far ossuary bone hills & gothic tracery windows (ParallaxMid -20..-15, seated low so spectral sky layers read clearly above ridge!)
            Sprite skel2 = LoadRequired<Sprite>(ArenaBgRoot + "/parallax_skeleton2.png");
            var skel2Go = new GameObject("DeathArena_skeletons2");
            skel2Go.transform.SetParent(parallaxRoot.transform, false);
            skel2Go.transform.position = new Vector3(0f, 2.85f, 0f);
            skel2Go.AddComponent<ParallaxLayer2D>().Configure(cameraTransform, new Vector2(0.40f, 0.32f), 0f, pixelSnap: true, pixelsPerUnit: 24f);
            CreateSceneSprite(skel2Go.transform, "SkeletonRidge", skel2, spriteUnlit, Vector3.zero, Vector3.one, "ParallaxMid", -20, new Color(0.62f, 0.78f, 0.86f, 0.94f), localCoords: true);

            Sprite skel1 = LoadRequired<Sprite>(ArenaBgRoot + "/parallax_skeleton1.png");
            var skel1Go = new GameObject("DeathArena_skeletons1");
            skel1Go.transform.SetParent(parallaxRoot.transform, false);
            skel1Go.transform.position = new Vector3(0f, 3.4f, 0f);
            skel1Go.AddComponent<ParallaxLayer2D>().Configure(cameraTransform, new Vector2(0.50f, 0.40f), 0f, pixelSnap: true, pixelsPerUnit: 24f);
            // Tuck gothic tracery windows neatly behind the flanking cathedral ruins so zero rectangular edges cut into open center sky
            float[] skel1Xs = { -21.0f, 21.5f };
            for (int i = 0; i < skel1Xs.Length; i++)
            {
                CreateSceneSprite(skel1Go.transform, $"CathedralWindow_{i}", skel1, spriteUnlit, new Vector3(skel1Xs[i], 0f, 0f), Vector3.one, "ParallaxMid", -15, new Color(0.46f, 0.60f, 0.72f, 0.72f), localCoords: true);
            }

            // Layers 12-15: Midground ruined cathedral arches pushed cooler indigo-slate for crisp aerial depth separation (clear upper sky gap!)
            Color ruinsFarTint = new Color(0.52f, 0.60f, 0.76f, 1.0f);
            Color ruinsMidTint = new Color(0.48f, 0.56f, 0.72f, 1.0f);
            CreateParallaxPropLayer(parallaxRoot.transform, "DeathArena_ruins5", cameraTransform, ArenaBgRoot + "/parallax_ruins5.png", spriteUnlit, new Vector2(0.60f, 0.46f), "ParallaxMid", -10, ruinsFarTint, new[] { new Vector3(-2.0f, 3.55f, 0f), new Vector3(20.0f, 3.55f, 0f) });
            CreateParallaxPropLayer(parallaxRoot.transform, "DeathArena_ruins3", cameraTransform, ArenaBgRoot + "/parallax_ruins3.png", spriteUnlit, new Vector2(0.55f, 0.44f), "ParallaxMid", -8, ruinsFarTint, new[] { new Vector3(-22.0f, 3.55f, 0f), new Vector3(11.0f, 3.55f, 0f) });
            CreateParallaxPropLayer(parallaxRoot.transform, "DeathArena_ruins2", cameraTransform, ArenaBgRoot + "/parallax_ruins2.png", spriteUnlit, new Vector2(0.60f, 0.46f), "ParallaxMid", -6, ruinsMidTint, new[] { new Vector3(-13.5f, 3.55f, 0f), new Vector3(14.0f, 3.55f, 0f) });
            // Tall cathedral arch ruins1 placed strictly on the outer wings so DAMiddle center sky stays completely open!
            CreateParallaxPropLayer(parallaxRoot.transform, "DeathArena_ruins1", cameraTransform, ArenaBgRoot + "/parallax_ruins1.png", spriteUnlit, new Vector2(0.60f, 0.46f), "ParallaxMid", -4, new Color(0.58f, 0.66f, 0.80f, 1.0f), new[] { new Vector3(-20.5f, 3.8f, 0f), new Vector3(21.5f, 3.8f, 0f) });

            // Layers 16-19: World-space normal-mapped corpse mounds (Background -12..-9, LIT!)
            // corpses1 & corpses3 are low skull piles hugging the floor; corpses2 & corpses4 are flat-topped bone-arch buttresses
            // positioned directly UNDERNEATH the two y=3.75u wooden one-way platforms (top <= 3.75u — NEVER floating behind Boss!)
            Color corpseLitTint = new Color(0.83f, 0.82f, 0.85f, 1.0f);
            CreateStaticArenaBgProp(parallaxRoot.transform, "DeathArena_corpses1", ArenaBgRoot + "/parallax_corpses1.png", spriteLit, "Background", -12, corpseLitTint, new[] { new Vector3(-8.5f, FloorY + 3.45f, 0f) });
            CreateStaticArenaBgProp(parallaxRoot.transform, "DeathArena_corpses3", ArenaBgRoot + "/parallax_corpses3.png", spriteLit, "Background", -10, corpseLitTint, new[] { new Vector3(10.5f, FloorY + 3.45f, 0f), new Vector3(-20.5f, FloorY + 3.45f, 0f) });
            CreateStaticArenaBgProp(parallaxRoot.transform, "DeathArena_corpses2", ArenaBgRoot + "/parallax_corpses2.png", spriteLit, "Background", -11, new Color(0.76f, 0.76f, 0.82f, 1.0f), new[] { new Vector3(-5.5f, FloorY + 0.45f, 0f) });
            CreateStaticArenaBgProp(parallaxRoot.transform, "DeathArena_corpses4", ArenaBgRoot + "/parallax_corpses4.png", spriteLit, "Background", -9, new Color(0.76f, 0.76f, 0.82f, 1.0f), new[] { new Vector3(5.5f, FloorY + 0.45f, 0f) });

            // Layer 19: parallax_corpses5 (922x50 @ 24 PPU => 2.0833u tall, extents.y=1.0417u -> center at FloorY-1.04f puts bright top walkway flush at FloorY=0.00f!)
            CreateStaticArenaBgProp(
                parallaxRoot.transform,
                "DeathArena_corpses5",
                ArenaBgRoot + "/parallax_corpses5.png",
                spriteLit,
                "Ground",
                1,
                new Color(0.88f, 0.90f, 0.94f, 1.0f),
                new[] { new Vector3(-15.5f, FloorY - 1.04f, 0f), new Vector3(22.9f, FloorY - 1.04f, 0f) });

            // Layer 20: Swaying silhouetted Foreground framing (hanging chains + roof moss at outer non-blocking margins, y >= 7.5u)
            BuildForegroundSilhouetteFraming(parallaxRoot.transform, vertexSwayMat);
            return skyRig;
        }

        private static void BuildForegroundSilhouetteFraming(Transform parent, Material vertexSwayMat)
        {
            var fgRoot = new GameObject("DeathArena_ForegroundFraming");
            fgRoot.transform.SetParent(parent, false);

            Sprite[] chains = LoadArenaTileSeries("chain_", 0, 4);
            Sprite chainDown = LoadRequired<Sprite>(ArenaTilesRoot + "/chainDown.png");
            Sprite[] roofMoss = LoadArenaTileSeries("roofMoss_", 0, 2);
            Color fgSilhouette = new Color(0.26f, 0.34f, 0.44f, 0.92f);

            // Strictly anchored under actual flanking cathedral arches & outer edges (zero floating chains in open center sky!)
            (string name, float x, float topY, int linkCount, int mossIndex)[] drops =
            {
                ("FgChain_EntranceWest", -23.6f, 11.8f, 4, 0),
                ("FgChain_EntranceArchInner", -19.2f, 11.9f, 3, 1),
                ("FgChain_ArenaWestArch", -12.6f, 12.0f, 4, 2),
                ("FgChain_ArenaEastArch", 12.6f, 12.0f, 4, 0),
                ("FgChain_ExitArchEdge", 17.2f, 12.0f, 3, 1)
            };

            for (int d = 0; d < drops.Length; d++)
            {
                var drop = drops[d];
                var cluster = new GameObject(drop.name);
                cluster.transform.SetParent(fgRoot.transform, false);

                CreateSceneSprite(
                    cluster.transform,
                    "RoofMoss",
                    roofMoss[drop.mossIndex % roofMoss.Length],
                    vertexSwayMat,
                    new Vector3(drop.x, drop.topY + 0.1f, 0f),
                    new Vector3(1.25f, 1.25f, 1f),
                    "Foreground",
                    4,
                    fgSilhouette);

                for (int c = 0; c < drop.linkCount; c++)
                {
                    float y = drop.topY - 0.5f - c * 0.95f;
                    Sprite sp = (c == drop.linkCount - 1) ? chainDown : chains[(d + c) % chains.Length];
                    CreateSceneSprite(
                        cluster.transform,
                        $"ChainLink_{c}",
                        sp,
                        vertexSwayMat,
                        new Vector3(drop.x, y, 0f),
                        new Vector3(1.1f, 1.1f, 1f),
                        "Foreground",
                        2 + (d % 2),
                        fgSilhouette);
                }
            }
        }

        private static BossArenaContactShadow BuildGroundedContactShadows(
            Transform playerTransform,
            Transform bossTransform,
            DeathBossController bossCtrl,
            BossDeathData data,
            Material spriteUnlit,
            Material addMat)
        {
            Sprite fxGlowWhite = LoadRequired<Sprite>(FxGlowWhiteSpritePath);
            var shadowsRoot = new GameObject("DeathArena_ContactShadows");

            // Player grounded contact shadow (adapts to FloorY=0 and wooden platforms topY=3.75u; zero edit to Player.prefab)
            var playerShadowGo = new GameObject("PlayerContactShadow");
            playerShadowGo.transform.SetParent(shadowsRoot.transform, false);
            SpriteRenderer playerShadowSr = playerShadowGo.AddComponent<SpriteRenderer>();
            playerShadowSr.sprite = fxGlowWhite;
            playerShadowSr.sharedMaterial = spriteUnlit;
            playerShadowSr.sortingLayerName = "Ground";
            playerShadowSr.sortingOrder = 3;
            BossArenaContactShadow playerShadow = playerShadowGo.AddComponent<BossArenaContactShadow>();
            playerShadow.Configure(
                target: playerTransform,
                shadowRenderer: playerShadowSr,
                floorY: FloorY,
                platformTopY: WoodenPlatformTopY,
                usePlatformAnchoring: true,
                targetFootOffsetY: 0f,
                groundedScale: new Vector2(0.52f, 0.12f),
                groundedAlpha: 0.62f,
                minAlpha: 0.14f,
                maxHeightUnits: 5.5f,
                baseColor: new Color(0.03f, 0.04f, 0.08f, 1f));

            // Boss Death floor projection shadow + subtle necrotic stage rim glow on FloorY
            var bossShadowGo = new GameObject("BossContactShadow");
            bossShadowGo.transform.SetParent(shadowsRoot.transform, false);
            SpriteRenderer bossShadowSr = bossShadowGo.AddComponent<SpriteRenderer>();
            bossShadowSr.sprite = fxGlowWhite;
            bossShadowSr.sharedMaterial = spriteUnlit;
            bossShadowSr.sortingLayerName = "Ground";
            bossShadowSr.sortingOrder = 3;

            var bossRimGo = new GameObject("BossFloorRimGlow");
            bossRimGo.transform.SetParent(bossShadowGo.transform, false);
            bossRimGo.transform.localPosition = Vector3.zero;
            bossRimGo.transform.localScale = new Vector3(1.24f, 1.24f, 1f);
            SpriteRenderer bossRimSr = bossRimGo.AddComponent<SpriteRenderer>();
            bossRimSr.sprite = fxGlowWhite;
            bossRimSr.sharedMaterial = addMat;
            bossRimSr.sortingLayerName = "Ground";
            bossRimSr.sortingOrder = 2;
            bossRimSr.color = new Color(0.42f, 0.88f, 1.0f, 0.16f);

            BossArenaContactShadow bossShadow = bossShadowGo.AddComponent<BossArenaContactShadow>();
            bossShadow.Configure(
                target: bossTransform,
                shadowRenderer: bossShadowSr,
                floorY: FloorY,
                platformTopY: WoodenPlatformTopY,
                usePlatformAnchoring: false,
                targetFootOffsetY: data.HitboxHalfHeightUnits,
                groundedScale: new Vector2(1.08f, 0.18f),
                groundedAlpha: 0.60f,
                minAlpha: 0.30f,
                maxHeightUnits: 6.5f,
                baseColor: new Color(0.05f, 0.03f, 0.12f, 1f),
                bossStageSource: bossCtrl,
                stageRimRenderer: bossRimSr);
            return bossShadow;
        }

        private static void CreateParallaxPropLayer(
            Transform parent,
            string layerName,
            Transform cameraTransform,
            string spritePath,
            Material material,
            Vector2 scrollFactor,
            string sortingLayer,
            int sortingOrder,
            Color tint,
            Vector3[] placements)
        {
            Sprite sp = LoadRequired<Sprite>(spritePath);
            var go = new GameObject(layerName);
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;
            go.AddComponent<ParallaxLayer2D>().Configure(cameraTransform, scrollFactor, 0f, pixelSnap: true, pixelsPerUnit: 24f);

            for (int i = 0; i < placements.Length; i++)
            {
                CreateSceneSprite(go.transform, $"{layerName}_{i}", sp, material, placements[i], Vector3.one, sortingLayer, sortingOrder, tint, localCoords: true);
            }
        }

        private static void CreateStaticArenaBgProp(
            Transform parent,
            string layerName,
            string spritePath,
            Material material,
            string sortingLayer,
            int sortingOrder,
            Color tint,
            Vector3[] worldPositions)
        {
            Sprite sp = LoadRequired<Sprite>(spritePath);
            var go = new GameObject(layerName);
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;

            for (int i = 0; i < worldPositions.Length; i++)
            {
                CreateSceneSprite(go.transform, $"{layerName}_{i}", sp, material, worldPositions[i], Vector3.one, sortingLayer, sortingOrder, tint, localCoords: false);
            }
        }

        private static void CreateAnimatedParallaxFxLayer(
            Transform parent,
            string layerName,
            Transform cameraTransform,
            float scrollX,
            float alpha,
            float animSpeed,
            Material material,
            string sortingLayer,
            int sortingOrderBase,
            Vector3 position,
            float scale,
            string[] clipGroups,
            DeathArenaFxGhostController.PlaybackMode mode,
            float minCd,
            float maxCd,
            float secMin,
            float secMax)
        {
            var layerGo = new GameObject(layerName);
            layerGo.transform.SetParent(parent, false);
            layerGo.transform.position = position;

            ParallaxLayer2D parallax = layerGo.AddComponent<ParallaxLayer2D>();
            parallax.Configure(cameraTransform, new Vector2(scrollX, 0.05f), wrapWidthUnits: 0f, pixelSnap: false, pixelsPerUnit: 32f);

            SpriteRenderer primarySr = null;
            Animator primaryAnim = null;
            string primaryState = string.Empty;
            SpriteRenderer secondarySr = null;
            Animator secondaryAnim = null;
            string secondaryState = string.Empty;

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
                fxChild.transform.localScale = Vector3.one * scale;

                SpriteRenderer sr = fxChild.AddComponent<SpriteRenderer>();
                sr.sprite = firstFrame;
                sr.sharedMaterial = material;
                sr.sortingLayerName = sortingLayer;
                sr.sortingOrder = sortingOrderBase + i;
                // Luminous spectral emerald-cyan tint matching gothic cathedral sky readability
                sr.color = new Color(0.76f, 0.95f, 0.92f, alpha);
                if (mode == DeathArenaFxGhostController.PlaybackMode.OneShotCooldown)
                {
                    sr.enabled = false;
                }

                Animator anim = fxChild.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.speed = animSpeed;

                if (i == 0)
                {
                    primarySr = sr;
                    primaryAnim = anim;
                    primaryState = $"Arena_{group}";
                }
                else if (i == 1)
                {
                    secondarySr = sr;
                    secondaryAnim = anim;
                    secondaryState = $"Arena_{group}";
                }
            }

            DeathArenaFxGhostController fxCtrl = layerGo.AddComponent<DeathArenaFxGhostController>();
            fxCtrl.Configure(
                mode,
                primarySr,
                primaryAnim,
                primaryState,
                secondarySr,
                secondaryAnim,
                secondaryState,
                alpha: alpha,
                animatorSpeed: animSpeed,
                minCooldownSeconds: minCd,
                maxCooldownSeconds: maxCd,
                secondaryDelayMinSeconds: secMin,
                secondaryDelayMaxSeconds: secMax,
                startHiddenInOneShot: true);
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

        private static DeathArenaWall InstantiateArenaWall(
            GameObject wallPrefab,
            string name,
            Vector3 position,
            bool startClosed,
            int inwardSign = 1,
            CameraFollow2D cameraFollow = null)
        {
            var wallGo = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab);
            wallGo.name = name;
            wallGo.layer = GroundLayer;
            wallGo.transform.position = position;

            DeathArenaWall wall = wallGo.GetComponent<DeathArenaWall>();
            var so = new SerializedObject(wall);
            so.FindProperty("_startClosed").boolValue = startClosed;
            so.FindProperty("_inwardSign").intValue = inwardSign < 0 ? -1 : 1;
            so.FindProperty("_cameraFollow").objectReferenceValue = cameraFollow;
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
                Vector3 sc = visual.localScale;
                sc.y = Mathf.Abs(sc.y) * (inwardSign < 0 ? -1f : 1f);
                visual.localScale = sc;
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
            Sprite modalFrameSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_DeathModal_Frame.png");
            Sprite modalCrestSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_DeathModal_Crest.png");
            Sprite buttonNormalSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_DeathButton_Idle.png");
            Sprite buttonFocusedSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_DeathButton_Focused.png");
            Sprite whitePixel = LoadRequired<Sprite>(WhitePixelSpritePath);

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
            CanvasGroup panelCg = panelGo.AddComponent<CanvasGroup>();
            panelCg.alpha = 1f;
            Image backdrop = panelGo.AddComponent<Image>();
            backdrop.sprite = whitePixel;
            backdrop.color = new Color32(12, 16, 28, 92); // ~36% atmospheric gothic smoke dim so DAExit PortalBackOut_0 & sky stay luminous behind modal

            // Cathedral-grade beveled stone-velvet & gold modal panel with tightened editorial proportions (0.29..0.71)
            GameObject cardGo = CreateUiChild(panelGo.transform, "DialogCard", new Vector2(0.29f, 0.29f), new Vector2(0.71f, 0.71f));
            RectTransform cardRt = cardGo.GetComponent<RectTransform>();
            Image cardBg = cardGo.AddComponent<Image>();
            cardBg.sprite = modalFrameSprite;
            cardBg.type = Image.Type.Sliced;
            cardBg.pixelsPerUnitMultiplier = 1.0f;
            cardBg.color = new Color32(255, 255, 255, 250);

            // Subtle top gothic finial ornament accent inside DialogCard
            GameObject topCrestGo = CreateUiChild(cardGo.transform, "TopFinialCrest", new Vector2(0.32f, 0.855f), new Vector2(0.68f, 0.935f));
            Image topCrestImg = topCrestGo.AddComponent<Image>();
            topCrestImg.sprite = modalCrestSprite;
            topCrestImg.type = Image.Type.Simple;
            topCrestImg.preserveAspect = true;
            topCrestImg.color = new Color(1f, 0.96f, 0.86f, 0.78f);
            topCrestImg.raycastTarget = false;

            GameObject headingGo = CreateUiChild(cardGo.transform, "Heading", new Vector2(0.08f, 0.65f), new Vector2(0.92f, 0.85f));
            Text headingText = headingGo.AddComponent<Text>();
            headingText.font = displayFont;
            headingText.fontSize = 48;
            headingText.fontStyle = FontStyle.Bold;
            headingText.alignment = TextAnchor.MiddleCenter;
            headingText.color = new Color32(246, 230, 194, 255);
            headingText.text = DefeatScreen.DefeatHeadingText;
            Shadow headShadow = headingGo.AddComponent<Shadow>();
            headShadow.effectColor = new Color32(0, 0, 0, 235);
            headShadow.effectDistance = new Vector2(2f, -3f);

            // Engraved gothic ruby-gold crown divider between Heading and Description
            GameObject dividerCrestGo = CreateUiChild(cardGo.transform, "DividerCrest", new Vector2(0.18f, 0.545f), new Vector2(0.82f, 0.655f));
            Image dividerCrestImg = dividerCrestGo.AddComponent<Image>();
            dividerCrestImg.sprite = modalCrestSprite;
            dividerCrestImg.type = Image.Type.Simple;
            dividerCrestImg.preserveAspect = true;
            dividerCrestImg.color = Color.white;
            dividerCrestImg.raycastTarget = false;

            GameObject descGo = CreateUiChild(cardGo.transform, "Description", new Vector2(0.5f, 0.43f), new Vector2(0.5f, 0.43f));
            RectTransform descRt = descGo.GetComponent<RectTransform>();
            descRt.sizeDelta = new Vector2(660f, 88f);
            Text descText = descGo.AddComponent<Text>();
            descText.font = bodyFont != null ? bodyFont : displayFont;
            descText.fontSize = 25;
            descText.alignment = TextAnchor.MiddleCenter;
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Overflow;
            descText.color = new Color32(226, 212, 184, 255);
            descText.text = DefeatScreen.DefeatDescriptionText;
            Shadow descShadow = descGo.AddComponent<Shadow>();
            descShadow.effectColor = new Color32(0, 0, 0, 200);
            descShadow.effectDistance = new Vector2(1.5f, -2f);

            GameObject retryGo = CreateUiChild(cardGo.transform, "RetryButton", new Vector2(0.28f, 0.11f), new Vector2(0.72f, 0.28f));
            Image retryImg = retryGo.AddComponent<Image>();
            retryImg.sprite = buttonNormalSprite;
            retryImg.type = Image.Type.Sliced;
            retryImg.pixelsPerUnitMultiplier = 1.0f;
            retryImg.color = Color.white;

            Button retryBtn = retryGo.AddComponent<Button>();
            retryBtn.targetGraphic = retryImg;
            retryBtn.transition = Selectable.Transition.SpriteSwap;
            retryBtn.spriteState = new SpriteState
            {
                highlightedSprite = buttonFocusedSprite,
                selectedSprite = buttonFocusedSprite,
                pressedSprite = buttonFocusedSprite,
                disabledSprite = buttonNormalSprite
            };
            // Tactile 90ms unscaled ease-out hover/focus/press juice + subtle UI click SFX
            retryGo.AddComponent<BossDeathModalJuice>();

            GameObject retryLabelGo = CreateUiChild(retryGo.transform, "Label", Vector2.zero, Vector2.one);
            Text retryLabel = retryLabelGo.AddComponent<Text>();
            retryLabel.font = displayFont;
            retryLabel.fontSize = 30;
            retryLabel.fontStyle = FontStyle.Bold;
            retryLabel.alignment = TextAnchor.MiddleCenter;
            retryLabel.color = new Color32(252, 244, 224, 255);
            retryLabel.text = "Chơi lại";
            Shadow btnShadow = retryLabelGo.AddComponent<Shadow>();
            btnShadow.effectColor = new Color32(0, 0, 0, 230);
            btnShadow.effectDistance = new Vector2(1.5f, -2f);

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
            so.FindProperty("_hidePlayerHudWhenShown").boolValue = true;
            so.FindProperty("_panelCanvasGroup").objectReferenceValue = panelCg;
            so.FindProperty("_animatedCardTransform").objectReferenceValue = cardRt;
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
            HitStop hitStop,
            out BossScreenFlashOverlay flashOverlay,
            out CanvasGroup titleCardGroup,
            out CanvasGroup ultiEdgeVignette,
            out BossCinematicLetterboxOverlay cinematicLetterbox)
        {
            Sprite titleRibbonSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_BossTitle_Ribbon.png");
            Sprite ultiVignetteSprite = LoadRequired<Sprite>(BossUiArtRoot + "/UI_Ulti_Vignette.png");
            Sprite whitePixel = LoadRequired<Sprite>(WhitePixelSpritePath);

            var root = new GameObject("BossCinematicOverlays", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;

            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // Photosafe radial-edge SoulUltimate vignette living cleanly inside BossCinematicOverlays (preserves 4 distinct root Canvases!)
            GameObject vigGo = CreateUiChild(root.transform, "UltiEdgeVignette", Vector2.zero, Vector2.one);
            ultiEdgeVignette = vigGo.AddComponent<CanvasGroup>();
            ultiEdgeVignette.alpha = 0f;
            ultiEdgeVignette.blocksRaycasts = false;
            ultiEdgeVignette.interactable = false;
            Image vigImg = vigGo.AddComponent<Image>();
            vigImg.sprite = ultiVignetteSprite;
            vigImg.type = Image.Type.Simple;
            vigImg.color = Color.white;
            vigImg.raycastTarget = false;

            // Widescreen 2.35:1 gothic letterbox bars + live 0.6s Hold-to-Skip progress pill (lives inside BossCinematicOverlays!)
            GameObject letterboxGo = CreateUiChild(root.transform, "CinematicLetterbox", Vector2.zero, Vector2.one);
            GameObject barsRoot = CreateUiChild(letterboxGo.transform, "LetterboxBarsRoot", Vector2.zero, Vector2.one);
            CanvasGroup barsCg = barsRoot.AddComponent<CanvasGroup>();
            barsCg.alpha = 0f;
            barsCg.blocksRaycasts = false;
            barsCg.interactable = false;

            Color obsidianBar = new Color32(5, 4, 8, 255);
            Color goldHairline = new Color32(176, 138, 64, 158); // #B08A40 burnished gothic hairline

            GameObject topBarGo = CreateUiChild(barsRoot.transform, "TopBar", new Vector2(0f, 1f), Vector2.one);
            Image topBarImg = topBarGo.AddComponent<Image>();
            topBarImg.sprite = whitePixel;
            topBarImg.color = obsidianBar;
            topBarImg.raycastTarget = false;
            GameObject topTrimGo = CreateUiChild(topBarGo.transform, "GoldTrim", new Vector2(0f, 0f), new Vector2(1f, 0f));
            RectTransform topTrimRt = topTrimGo.GetComponent<RectTransform>();
            topTrimRt.pivot = new Vector2(0.5f, 0f);
            topTrimRt.sizeDelta = new Vector2(0f, 2f);
            Image topTrimImg = topTrimGo.AddComponent<Image>();
            topTrimImg.sprite = whitePixel;
            topTrimImg.color = goldHairline;
            topTrimImg.raycastTarget = false;

            GameObject bottomBarGo = CreateUiChild(barsRoot.transform, "BottomBar", Vector2.zero, new Vector2(1f, 0f));
            Image bottomBarImg = bottomBarGo.AddComponent<Image>();
            bottomBarImg.sprite = whitePixel;
            bottomBarImg.color = obsidianBar;
            bottomBarImg.raycastTarget = false;
            GameObject bottomTrimGo = CreateUiChild(bottomBarGo.transform, "GoldTrim", new Vector2(0f, 1f), new Vector2(1f, 1f));
            RectTransform bottomTrimRt = bottomTrimGo.GetComponent<RectTransform>();
            bottomTrimRt.pivot = new Vector2(0.5f, 1f);
            bottomTrimRt.sizeDelta = new Vector2(0f, 2f);
            Image bottomTrimImg = bottomTrimGo.AddComponent<Image>();
            bottomTrimImg.sprite = whitePixel;
            bottomTrimImg.color = goldHairline;
            bottomTrimImg.raycastTarget = false;

            // Hold-to-Skip pill tucked cleanly inside the bottom letterbox safe area (3.5% right margin)
            GameObject skipRootGo = CreateUiChild(letterboxGo.transform, "SkipPromptRoot", new Vector2(0.72f, 0.020f), new Vector2(0.965f, 0.084f));
            CanvasGroup skipCg = skipRootGo.AddComponent<CanvasGroup>();
            skipCg.alpha = 0f;
            skipCg.blocksRaycasts = false;
            skipCg.interactable = false;

            GameObject skipLabelGo = CreateUiChild(skipRootGo.transform, "SkipLabel", new Vector2(0f, 0.28f), new Vector2(1f, 1f));
            Text skipText = skipLabelGo.AddComponent<Text>();
            skipText.font = bodyFont != null ? bodyFont : displayFont;
            skipText.fontSize = 20;
            skipText.alignment = TextAnchor.MiddleRight;
            skipText.color = new Color32(226, 212, 184, 255); // #E2D4B8 parchment gold
            skipText.text = "Giữ [E] / [Space] để bỏ qua";
            skipText.raycastTarget = false;
            Shadow skipShadow = skipLabelGo.AddComponent<Shadow>();
            skipShadow.effectColor = new Color32(0, 0, 0, 220);
            skipShadow.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject skipTrackGo = CreateUiChild(skipRootGo.transform, "SkipTrack", new Vector2(0.18f, 0.04f), new Vector2(1f, 0.24f));
            Image skipTrackImg = skipTrackGo.AddComponent<Image>();
            skipTrackImg.sprite = whitePixel;
            skipTrackImg.color = new Color32(58, 50, 66, 240); // #3A3242 legible slate track against obsidian letterbox
            skipTrackImg.raycastTarget = false;
            Outline skipTrackBorder = skipTrackGo.AddComponent<Outline>();
            skipTrackBorder.effectColor = new Color32(176, 138, 64, 155); // #B08A40 burnished gold border visible even at 0% idle
            skipTrackBorder.effectDistance = new Vector2(1f, -1f);

            GameObject skipFillGo = CreateUiChild(skipTrackGo.transform, "SkipFill", Vector2.zero, new Vector2(0f, 1f));
            Image skipFillImg = skipFillGo.AddComponent<Image>();
            skipFillImg.sprite = whitePixel;
            skipFillImg.color = new Color32(236, 190, 86, 255); // #ECBE56 burnished gold fill
            skipFillImg.raycastTarget = false;

            cinematicLetterbox = letterboxGo.AddComponent<BossCinematicLetterboxOverlay>();
            var soLb = new SerializedObject(cinematicLetterbox);
            soLb.FindProperty("_barsGroup").objectReferenceValue = barsCg;
            soLb.FindProperty("_topBar").objectReferenceValue = topBarGo.GetComponent<RectTransform>();
            soLb.FindProperty("_bottomBar").objectReferenceValue = bottomBarGo.GetComponent<RectTransform>();
            soLb.FindProperty("_skipPromptGroup").objectReferenceValue = skipCg;
            soLb.FindProperty("_skipFillRect").objectReferenceValue = skipFillGo.GetComponent<RectTransform>();
            soLb.FindProperty("_skipLabel").objectReferenceValue = skipText;
            soLb.FindProperty("_hitStop").objectReferenceValue = hitStop;
            soLb.FindProperty("_barHeightFraction").floatValue = BossCinematicLetterboxOverlay.DefaultBarHeightFraction;
            soLb.ApplyModifiedPropertiesWithoutUndo();

            // BossScreenFlashOverlay (UltiDarkness is strictly world-space UltiDarknessBackdrop behind Actors/VFX/UI!)
            GameObject flashGo = CreateUiChild(root.transform, "BossScreenFlashOverlay", Vector2.zero, Vector2.one);
            CanvasGroup flashCg = flashGo.AddComponent<CanvasGroup>();
            flashCg.alpha = 0f;
            flashCg.blocksRaycasts = false;
            flashCg.interactable = false;
            Image flashImg = flashGo.AddComponent<Image>();
            flashImg.sprite = whitePixel;
            flashImg.color = Color.white;
            flashImg.raycastTarget = false;
            flashOverlay = flashGo.AddComponent<BossScreenFlashOverlay>();
            var soFlash = new SerializedObject(flashOverlay);
            soFlash.FindProperty("_flashImage").objectReferenceValue = flashImg;
            soFlash.FindProperty("_canvasGroup").objectReferenceValue = flashCg;
            soFlash.ApplyModifiedPropertiesWithoutUndo();

            // Ornate 9-slice gothic BossTitleCard (Intro banner, cleanly clear of the 10.5% top letterbox bar!)
            GameObject titleGo = CreateUiChild(root.transform, "BossTitleCard", new Vector2(0.22f, 0.69f), new Vector2(0.78f, 0.865f));
            titleCardGroup = titleGo.AddComponent<CanvasGroup>();
            titleCardGroup.alpha = 0f;
            titleCardGroup.blocksRaycasts = false;
            titleCardGroup.interactable = false;

            Image titleBg = titleGo.AddComponent<Image>();
            titleBg.sprite = titleRibbonSprite;
            titleBg.type = Image.Type.Sliced;
            titleBg.pixelsPerUnitMultiplier = 0.85f;
            titleBg.color = Color.white;
            titleBg.raycastTarget = false;

            GameObject mainTitle = CreateUiChild(titleGo.transform, "TitleText", new Vector2(0.08f, 0.36f), new Vector2(0.92f, 0.90f));
            Text mainText = mainTitle.AddComponent<Text>();
            mainText.font = displayFont;
            mainText.fontSize = 54;
            mainText.fontStyle = FontStyle.Bold;
            mainText.alignment = TextAnchor.MiddleCenter;
            mainText.color = new Color32(246, 236, 216, 255);
            mainText.text = "DEATH";
            mainText.raycastTarget = false;
            Shadow titleShadow = mainTitle.AddComponent<Shadow>();
            titleShadow.effectColor = new Color32(0, 0, 0, 230);
            titleShadow.effectDistance = new Vector2(2f, -3f);

            GameObject subTitle = CreateUiChild(titleGo.transform, "SubtitleText", new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.40f));
            Text subText = subTitle.AddComponent<Text>();
            subText.font = bodyFont != null ? bodyFont : displayFont;
            subText.fontSize = 24;
            subText.alignment = TextAnchor.MiddleCenter;
            subText.color = new Color32(216, 188, 134, 255);
            subText.text = "Tử Thần";
            subText.raycastTarget = false;
        }

        private static DeathDefeatLightningFx CreateDefeatLightningFx(Material addMat, HitStop hitStop)
        {
            Sprite fxGlowWhite = LoadRequired<Sprite>(FxGlowWhiteSpritePath);

            var root = new GameObject("DeathDefeatLightningFx");
            root.transform.position = new Vector3(4.5f, 5.75f, 0f);

            Color violetEdge = new Color32(123, 30, 255, 255); // #7B1EFF
            Color whiteCore = Color.white;                     // #FFFFFF

            LineRenderer outerGlowBolt = CreateLightningLine(root.transform, "OuterGlowBolt", addMat, sortingOrder: 36, startWidth: 0.46f, endWidth: 0.26f, startColor: violetEdge, endColor: new Color(0.482f, 0.118f, 1.0f, 0.62f));
            LineRenderer primaryBolt = CreateLightningLine(root.transform, "PrimaryBolt", addMat, sortingOrder: 38, startWidth: 0.20f, endWidth: 0.10f, startColor: whiteCore, endColor: new Color(0.92f, 0.86f, 1.0f, 1.0f));
            LineRenderer branchLeft = CreateLightningLine(root.transform, "BranchLeft", addMat, sortingOrder: 37, startWidth: 0.14f, endWidth: 0.05f, startColor: whiteCore, endColor: violetEdge);
            LineRenderer branchRight = CreateLightningLine(root.transform, "BranchRight", addMat, sortingOrder: 37, startWidth: 0.14f, endWidth: 0.05f, startColor: whiteCore, endColor: violetEdge);

            // Subtle atmospheric strike beam (capped at low alpha so pixel-art Death & fx_adeleDeath stay razor-clear)
            var beamGo = new GameObject("BeamGlow");
            beamGo.transform.SetParent(root.transform, false);
            SpriteRenderer beamSr = beamGo.AddComponent<SpriteRenderer>();
            beamSr.sprite = fxGlowWhite;
            beamSr.sharedMaterial = addMat;
            beamSr.sortingLayerName = "VFX";
            beamSr.sortingOrder = 35;
            beamSr.color = new Color(0.482f, 0.118f, 1.0f, 0f); // #7B1EFF (peak alpha 0.24 driven at strike)
            beamSr.enabled = false;

            var impactGo = new GameObject("ImpactHalo");
            impactGo.transform.SetParent(root.transform, false);
            impactGo.transform.localScale = new Vector3(0.50f, 0.50f, 1f);
            SpriteRenderer impactSr = impactGo.AddComponent<SpriteRenderer>();
            impactSr.sprite = fxGlowWhite;
            impactSr.sharedMaterial = addMat;
            impactSr.sortingLayerName = "VFX";
            impactSr.sortingOrder = 39;
            impactSr.color = new Color(0.85f, 0.72f, 1.0f, 0f); // tight violet-white core (peak alpha 0.32)
            impactSr.enabled = false;

            var lightGo = new GameObject("StrikeLight");
            lightGo.transform.SetParent(root.transform, false);
            Light2D strikeLight = lightGo.AddComponent<Light2D>();
            strikeLight.lightType = Light2D.LightType.Point;
            strikeLight.color = new Color32(198, 174, 255, 255); // crisp violet-white cathedral flash
            strikeLight.intensity = 0f;
            strikeLight.pointLightInnerRadius = 2.0f;
            strikeLight.pointLightOuterRadius = 12.0f;
            strikeLight.falloffIntensity = 0.60f;
            ConfigureLightSortingLayers(strikeLight, new[]
            {
                SortingLayer.NameToID("Background"),
                SortingLayer.NameToID("Ground"),
                SortingLayer.NameToID("Actors"),
                SortingLayer.NameToID("VFX")
            });
            strikeLight.enabled = false;

            DeathDefeatLightningFx fx = root.AddComponent<DeathDefeatLightningFx>();
            var so = new SerializedObject(fx);
            so.FindProperty("_primaryBolt").objectReferenceValue = primaryBolt;
            so.FindProperty("_outerGlowBolt").objectReferenceValue = outerGlowBolt;
            so.FindProperty("_branchLeft").objectReferenceValue = branchLeft;
            so.FindProperty("_branchRight").objectReferenceValue = branchRight;
            so.FindProperty("_beamGlow").objectReferenceValue = beamSr;
            so.FindProperty("_impactHalo").objectReferenceValue = impactSr;
            so.FindProperty("_strikeLight").objectReferenceValue = strikeLight;
            so.FindProperty("_hitStop").objectReferenceValue = hitStop;
            so.FindProperty("_lightPeakIntensity").floatValue = 2.8f;
            so.ApplyModifiedPropertiesWithoutUndo();

            return fx;
        }

        private static LineRenderer CreateLightningLine(
            Transform parent,
            string name,
            Material addMat,
            int sortingOrder,
            float startWidth,
            float endWidth,
            Color startColor,
            Color endColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 0;
            lr.sharedMaterial = addMat;
            lr.sortingLayerName = "VFX";
            lr.sortingOrder = sortingOrder;
            lr.numCapVertices = 0;
            lr.numCornerVertices = 0;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.textureMode = LineTextureMode.Stretch;
            lr.widthMultiplier = Mathf.Max(0.001f, startWidth);
            lr.widthCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(1f, Mathf.Clamp01(endWidth / Mathf.Max(0.001f, startWidth))));
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
                new[] { new GradientAlphaKey(startColor.a, 0f), new GradientAlphaKey(endColor.a, 1f) });
            lr.colorGradient = grad;
            lr.enabled = false;
            return lr;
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

        private static AudioSource CreateChildAudioSource(
            Transform parent,
            string name,
            bool loop,
            float volume,
            string mixerGroupName = AudioSettingsService.GroupSfxGameplay)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            AudioSource src = go.AddComponent<AudioSource>();
            Configure2DAudioSource(src, mixerGroupName);
            src.loop = loop;
            src.volume = volume;
            return src;
        }

        private static void Configure2DAudioSource(AudioSource src, string mixerGroupName = AudioSettingsService.GroupSfxGameplay)
        {
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            AudioMixerGroup group = ResolveMasterMixerGroup(mixerGroupName);
            if (group != null)
            {
                src.outputAudioMixerGroup = group;
            }
        }

        private static AudioMixerGroup ResolveMasterMixerGroup(string groupName)
        {
            if (string.IsNullOrEmpty(groupName))
            {
                return null;
            }

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MasterAudioMixerPath);
            if (mixer == null)
            {
                return null;
            }

            AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);
            if (matches == null || matches.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < matches.Length; i++)
            {
                if (matches[i] != null && string.Equals(matches[i].name, groupName, StringComparison.Ordinal))
                {
                    return matches[i];
                }
            }

            return matches[0];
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

        private static GameObject CreateSceneSprite(
            Transform parent,
            string name,
            Sprite sprite,
            Material material,
            Vector3 position,
            Vector3 scale,
            string sortingLayer,
            int sortingOrder,
            Color color,
            bool localCoords = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (localCoords)
            {
                go.transform.localPosition = position;
            }
            else
            {
                go.transform.position = position;
            }

            go.transform.localScale = scale;
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sharedMaterial = material;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            sr.color = color;
            return go;
        }

        private static Sprite[] LoadArenaTileSeries(string prefix, int startInclusive, int endInclusive)
        {
            var list = new List<Sprite>(endInclusive - startInclusive + 1);
            for (int i = startInclusive; i <= endInclusive; i++)
            {
                string path = $"{ArenaTilesRoot}/{prefix}{i}.png";
                Sprite sp = LoadRequired<Sprite>(path);
                list.Add(sp);
            }

            return list.ToArray();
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
