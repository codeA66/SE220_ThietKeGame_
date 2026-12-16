using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.Core.Audio;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Tests
{
    public sealed class BossDeathSceneWiringTests
    {
        private const string PrefabsRoot = "Assets/_Project/Features/BossDeath/Prefabs";
        private const string BossDeathDataPath = "Assets/_Project/Features/BossDeath/Data/BossDeathData.asset";
        private const string BossLitMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Lit2D.mat";
        private const string BossAddMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Additive.mat";
        private const string BossFxAlphaMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_FxAlpha.mat";
        private const string BossParticle2DMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_BossDeath_Particle2D.mat";
        private const string BossControllerPath = "Assets/_Project/Features/BossDeath/Animations/Boss_Death.controller";
        private const string DeathScytheAuraControllerPath = "Assets/_Project/Features/BossDeath/Animations/DeathScythe_Aura.controller";
        private const string DisplayFontPath = "Assets/_Project/Art/Fonts/crimson_pro_bold.ttf";
        private const string MonoFontPath = "Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf";
        private const string MoonRayMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_DeathArena_MoonRay.mat";
        private const string ExitRayMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_DeathArena_ExitRay.mat";
        private const string EmissiveCyanMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_DeathArena_EmissiveCyan.mat";
        private const string EmissiveAmberMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_DeathArena_EmissiveAmber.mat";
        private const string VertexSwayMatPath = "Assets/_Project/Features/BossDeath/Data/Mat_DeathArena_VertexSway.mat";
        private const string SkeletonSkyPath = "Assets/_Project/Art/Environment/DeathArena/skeleton.png";
        private const string AudioRoot = "Assets/_Project/Features/BossDeath/Audio";
        private const string PostProcessProfilePath = "Assets/_Project/Settings/DeadCells_PostProcessProfile.asset";

        private const string ExpectedVictoryHeading = "Tử Thần gục ngã!";
        private const string ExpectedVictoryDescription = "Tử Thần đã bị đánh bại. Chọn Chơi lại để bắt đầu lượt mới.";

        private static readonly string[] RequiredPrefabNames =
        {
            "Boss_Death.prefab",
            "Death_Scythe.prefab",
            "Death_Sickle.prefab",
            "Death_Chain.prefab",
            "Death_HomingSoul.prefab",
            "Death_SoulOrb.prefab",
            "Death_ArenaWall.prefab",
            "UI_BossHealthBar.prefab"
        };

        private static readonly Dictionary<string, Rect> ExpectedSkeletonSkyRects = new Dictionary<string, Rect>(StringComparer.Ordinal)
        {
            { "vortex", new Rect(2f, 1128f, 770f, 735f) },
            { "cloud0", new Rect(2f, 131f, 977f, 995f) },
            { "cloud1", new Rect(774f, 1128f, 472f, 766f) },
            { "cloud2", new Rect(981f, 131f, 811f, 592f) },
            { "cloud4", new Rect(1248f, 725f, 645f, 639f) },
            { "cloud5", new Rect(2f, 1865f, 194f, 181f) }
        };

        private static readonly HashSet<string> ShortCombatSfxFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "purpleDLC_Death_scytheCharge01.wav",
            "purpleDLC_Death_scytheSmall_break.wav",
            "purpleDLC_Death_scytheSmall_spawn.wav",
            "purpleDLC_Death_soulShot_charge.wav",
            "purpleDLC_Death_soulShot_hit.wav",
            "purpleDLC_Death_soulShot_release.wav",
            "rtc_death_hook.wav"
        };

        private static readonly HashSet<string> StreamingLoopMusicFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DeathArena_loop.ogg",
            "death_arena_amb.ogg"
        };

        private string _previousScenePath;
        private readonly List<UnityEngine.Object> _tempObjects = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            _previousScenePath = SceneManager.GetActiveScene().path;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();

            if (!string.IsNullOrEmpty(_previousScenePath) && File.Exists(_previousScenePath))
            {
                EditorSceneManager.OpenScene(_previousScenePath, OpenSceneMode.Single);
            }
            else
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void EditorBuildSettings_RegistersThreeStagesInLinearOrder()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            Assert.IsNotNull(scenes);
            Assert.GreaterOrEqual(scenes.Length, 4, "EditorBuildSettings must register at least 4 scenes (MainMenu -> Stage 1 -> Stage 2 -> DeathArena).");

            Assert.AreEqual("Assets/_Project/Scenes/MainMenu.unity", scenes[0].path);
            Assert.IsTrue(scenes[0].enabled, "MainMenu must be enabled at index 0.");

            Assert.AreEqual(RunSession.FirstStagePath, scenes[1].path);
            Assert.IsTrue(scenes[1].enabled, "Stage 1 (NhaGiamGiengChuong) must be enabled at index 1.");

            Assert.AreEqual(RunSession.SecondStagePath, scenes[2].path);
            Assert.IsTrue(scenes[2].enabled, "Stage 2 (Main_Level) must be enabled at index 2.");

            Assert.AreEqual(RunSession.ThirdStagePath, scenes[3].path);
            Assert.IsTrue(scenes[3].enabled, "Stage 3 (DeathArena) must be enabled at index 3.");

            Assert.AreEqual(3, SceneUtility.GetBuildIndexByScenePath(RunSession.ThirdStagePath),
                "SceneUtility.GetBuildIndexByScenePath(RunSession.ThirdStagePath) must resolve to index 3.");
        }

        [Test]
        public void SkeletonSkyAtlas_IsSlicedIntoSixExactRegions_AndNeverAssignedUnsliced()
        {
            var importer = AssetImporter.GetAtPath(SkeletonSkyPath) as TextureImporter;
            Assert.IsNotNull(importer, $"Missing TextureImporter at {SkeletonSkyPath}");
            Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
            Assert.AreEqual(SpriteImportMode.Multiple, importer.spriteImportMode,
                "skeleton.png must be sliced in SpriteImportMode.Multiple (6 Spine sky regions).");
            Assert.AreEqual(32f, importer.spritePixelsPerUnit, 1e-4f);
            Assert.AreEqual(FilterMode.Bilinear, importer.filterMode,
                "skeleton.png must use FilterMode.Bilinear per Dead Cells skeleton.satlas:5.");

            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(SkeletonSkyPath).OfType<Sprite>().ToArray();
            Assert.AreEqual(ExpectedSkeletonSkyRects.Count, sprites.Length,
                "skeleton.png must expose exactly 6 sliced sky sub-sprites.");

            var byName = sprites.ToDictionary(s => s.name, StringComparer.Ordinal);
            foreach (KeyValuePair<string, Rect> kv in ExpectedSkeletonSkyRects)
            {
                Assert.IsTrue(byName.TryGetValue(kv.Key, out Sprite sp), $"Missing sliced sky sprite '{kv.Key}' on skeleton.png.");
                Assert.AreEqual(kv.Value.x, sp.rect.x, 0.5f, $"{kv.Key} rect.x mismatch");
                Assert.AreEqual(kv.Value.y, sp.rect.y, 0.5f, $"{kv.Key} rect.y mismatch");
                Assert.AreEqual(kv.Value.width, sp.rect.width, 0.5f, $"{kv.Key} rect.width mismatch");
                Assert.AreEqual(kv.Value.height, sp.rect.height, 0.5f, $"{kv.Key} rect.height mismatch");
            }
        }

        [Test]
        public void BossDeathAudioClips_All26HavePreloadAudioDataAndCorrectLoadTypes()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioRoot })
                .Where(g => !AssetDatabase.GUIDToAssetPath(g).StartsWith(AudioRoot + "/Phase2/", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            Assert.AreEqual(26, guids.Length, "Expected exactly 26 BossDeath audio clips under Features/BossDeath/Audio.");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                string fileName = Path.GetFileName(path);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                Assert.IsNotNull(importer, $"Missing AudioImporter for {path}");

                AudioImporterSampleSettings defaults = importer.defaultSampleSettings;
                Assert.IsTrue(defaults.preloadAudioData, $"preloadAudioData must be true on {fileName}");

                if (StreamingLoopMusicFiles.Contains(fileName))
                {
                    Assert.IsTrue(importer.ContainsSampleSettingsOverride("Standalone"),
                        $"Long loop '{fileName}' must define an explicit Standalone Streaming override.");
                    AudioImporterSampleSettings standalone = importer.GetOverrideSampleSettings("Standalone");
                    Assert.AreEqual(AudioClipLoadType.Streaming, standalone.loadType,
                        $"Long music/ambience loop '{fileName}' must use Streaming on Standalone.");
                    Assert.IsTrue(standalone.preloadAudioData, $"Standalone override preloadAudioData must be true on {fileName}");

                    AudioImporterSampleSettings webgl = importer.GetOverrideSampleSettings("WebGL");
                    Assert.AreEqual(AudioClipLoadType.CompressedInMemory, webgl.loadType,
                        $"Long loop '{fileName}' effective WebGL loadType must be CompressedInMemory (WebGL has no Streaming audio).");
                    Assert.IsTrue(webgl.preloadAudioData, $"WebGL effective preloadAudioData must be true on {fileName}");
                }
                else if (ShortCombatSfxFiles.Contains(fileName))
                {
                    Assert.IsFalse(importer.loadInBackground, $"Short combat SFX '{fileName}' must set loadInBackground = false.");
                    Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, defaults.loadType,
                        $"Short combat SFX '{fileName}' (<2s) must use DecompressOnLoad.");
                    Assert.IsTrue(
                        defaults.compressionFormat == AudioCompressionFormat.PCM ||
                        defaults.compressionFormat == AudioCompressionFormat.ADPCM,
                        $"Short combat SFX '{fileName}' must use PCM or ADPCM, got {defaults.compressionFormat}.");
                }
                else
                {
                    Assert.IsFalse(importer.loadInBackground, $"Combat/stinger clip '{fileName}' must set loadInBackground = false.");
                    Assert.AreEqual(AudioClipLoadType.CompressedInMemory, defaults.loadType,
                        $"Medium stinger/loop '{fileName}' (2-20s) must use CompressedInMemory.");
                    Assert.AreEqual(AudioCompressionFormat.Vorbis, defaults.compressionFormat,
                        $"Medium stinger/loop '{fileName}' must use Vorbis compression.");
                }
            }
        }

        [Test]
        public void BossDeathPrefabs_AllEightExist_WithValidComponentsMaterialsAndNoMissingScripts()
        {
            BossDeathData expectedData = AssetDatabase.LoadAssetAtPath<BossDeathData>(BossDeathDataPath);
            Material expectedLitMat = AssetDatabase.LoadAssetAtPath<Material>(BossLitMatPath);
            Material expectedFxAlphaMat = AssetDatabase.LoadAssetAtPath<Material>(BossFxAlphaMatPath);
            Material expectedParticle2DMat = AssetDatabase.LoadAssetAtPath<Material>(BossParticle2DMatPath);
            AnimatorController expectedController = AssetDatabase.LoadAssetAtPath<AnimatorController>(BossControllerPath);
            AnimatorController expectedScytheAuraController = AssetDatabase.LoadAssetAtPath<AnimatorController>(DeathScytheAuraControllerPath);
            Font expectedFont = AssetDatabase.LoadAssetAtPath<Font>(DisplayFontPath);

            Assert.IsNotNull(expectedData);
            Assert.IsNotNull(expectedLitMat);
            Assert.AreEqual("DeadCells/MobFleshSwapLit2D", expectedLitMat.shader.name);
            Color32 litFlesh = expectedLitMat.GetColor("_FleshColor");
            Assert.AreEqual(new Color32(237, 251, 255, 255), litFlesh, "_FleshColor must equal #EDFBFF.");
            Assert.IsNotNull(expectedFxAlphaMat, "Missing Mat_BossDeath_FxAlpha.mat for Alpha + GlowKey boss attack VFX.");
            Assert.AreEqual("DeadCells/BossDeathFxAlpha2D", expectedFxAlphaMat.shader.name);
            Assert.IsNotNull(expectedParticle2DMat, "Missing Mat_BossDeath_Particle2D.mat for native URP 2D particle systems.");
            Assert.AreNotEqual("Universal Render Pipeline/Particles/Unlit", expectedParticle2DMat.shader.name,
                "BossDeath particles must use a URP 2D shader, never URP 3D ParticlesUnlit.");
            Assert.IsNotNull(expectedController);
            Assert.IsNotNull(expectedScytheAuraController, "Missing DeathScythe_Aura.controller for Death_Scythe BackingAura.");
            Assert.IsNotNull(expectedFont);

            var prefabs = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            for (int i = 0; i < RequiredPrefabNames.Length; i++)
            {
                string name = RequiredPrefabNames[i];
                string path = $"{PrefabsRoot}/{name}";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Missing required prefab at {path}");
                AssertZeroMissingScriptsRecursive(prefab, path);
                prefabs[name] = prefab;

                foreach (AudioSource audioSource in prefab.GetComponentsInChildren<AudioSource>(true))
                {
                    Assert.AreEqual(0f, audioSource.spatialBlend, 1e-4f,
                        $"AudioSource on '{path}/{audioSource.name}' must be 2D (spatialBlend == 0).");
                }
            }

            // 1. Boss_Death.prefab
            GameObject bossPrefab = prefabs["Boss_Death.prefab"];
            Assert.AreEqual(8, bossPrefab.layer, "Boss_Death.prefab root must be on layer Enemy (8).");

            DeathBossController bossCtrl = bossPrefab.GetComponent<DeathBossController>();
            Assert.IsNotNull(bossCtrl, "Boss_Death.prefab missing DeathBossController.");
            var soBoss = new SerializedObject(bossCtrl);
            Assert.AreSame(expectedData, soBoss.FindProperty("_data").objectReferenceValue);
            Assert.IsNotNull(soBoss.FindProperty("_scythePrefab").objectReferenceValue);
            Assert.IsNotNull(soBoss.FindProperty("_sicklePrefab").objectReferenceValue);
            Assert.IsNotNull(soBoss.FindProperty("_chainPrefab").objectReferenceValue);
            Assert.IsNotNull(soBoss.FindProperty("_homingSoulPrefab").objectReferenceValue);
            Assert.IsNotNull(soBoss.FindProperty("_soulOrbPrefab").objectReferenceValue);
            Assert.IsNotNull(soBoss.FindProperty("_sfxSource").objectReferenceValue);

            Health bossHealth = bossPrefab.GetComponent<Health>();
            Assert.IsNotNull(bossHealth, "Boss_Death.prefab missing Health.");
            var soHealth = new SerializedObject(bossHealth);
            Assert.AreEqual(0f, soHealth.FindProperty("_invulnerabilityAfterHit").floatValue, 1e-5f,
                "Boss_Death Health._invulnerabilityAfterHit must be 0f.");

            Hurtbox bossHurtbox = bossPrefab.GetComponent<Hurtbox>();
            Assert.IsNotNull(bossHurtbox, "Boss_Death.prefab missing Hurtbox.");
            Assert.AreSame(bossHealth, bossHurtbox.Target);

            BoxCollider2D bossCol = bossPrefab.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(bossCol, "Boss_Death.prefab missing BoxCollider2D.");
            Assert.AreEqual(2.25f, bossCol.size.x, 1e-4f);
            Assert.AreEqual(4.125f, bossCol.size.y, 1e-4f);
            Assert.AreEqual(Vector2.zero, bossCol.offset);

            Transform visual = bossPrefab.transform.Find("Visual");
            Assert.IsNotNull(visual, "Boss_Death.prefab missing Visual child.");
            Assert.AreEqual(0f, visual.localPosition.x, 1e-4f);
            Assert.AreEqual(-2.0625f, visual.localPosition.y, 1e-4f,
                "Boss_Death Visual child must anchor at localPosition (0, -2.0625, 0) [footY].");
            Assert.AreEqual(0f, visual.localPosition.z, 1e-4f);

            SpriteRenderer bossSr = visual.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(bossSr);
            Assert.IsNotNull(bossSr.sprite);
            Assert.AreSame(expectedLitMat, bossSr.sharedMaterial,
                "Boss_Death Visual must use Mat_BossDeath_Lit2D.mat (never Default-Material).");

            Animator bossAnim = visual.GetComponent<Animator>();
            Assert.IsNotNull(bossAnim);
            Assert.AreSame(expectedController, bossAnim.runtimeAnimatorController);

            Assert.IsNotNull(bossPrefab.transform.Find("ChestAnchor"), "Boss_Death.prefab missing ChestAnchor child.");
            Assert.IsNotNull(bossPrefab.transform.Find("ChestAnchor/ChestVortexHalo"), "Boss_Death.prefab missing ChestVortexHalo child.");
            Transform cloakWispsTr = bossPrefab.transform.Find("CloakWisps");
            Assert.IsNotNull(cloakWispsTr?.GetComponent<ParticleSystem>(), "Boss_Death.prefab missing CloakWisps ParticleSystem.");
            ParticleSystemRenderer cloakWispsPsr = cloakWispsTr.GetComponent<ParticleSystemRenderer>();
            Assert.IsNotNull(cloakWispsPsr);
            Assert.AreSame(expectedParticle2DMat, cloakWispsPsr.sharedMaterial,
                "Boss_Death CloakWisps must use Mat_BossDeath_Particle2D (URP 2D), never URP 3D ParticlesUnlit.");
            Transform rimLightTr = bossPrefab.transform.Find("BossRimLight");
            Assert.IsNotNull(rimLightTr, "Boss_Death.prefab missing BossRimLight child.");
            Light2D rimLight = rimLightTr.GetComponent<Light2D>();
            Assert.IsNotNull(rimLight);
            Assert.AreEqual(Light2D.LightType.Point, rimLight.lightType);
            Assert.GreaterOrEqual(rimLight.intensity, 1.1f, "BossRimLight intensity must be >= 1.1f for GOTY silhouette separation.");

            // 2. Death_Scythe.prefab (Visual on VFX 10 + BackingAura on VFX 9 with Mat_BossDeath_FxAlpha)
            GameObject scythePrefab = prefabs["Death_Scythe.prefab"];
            DeathScytheEntity scytheEntity = scythePrefab.GetComponent<DeathScytheEntity>();
            Assert.IsNotNull(scytheEntity);
            SpriteRenderer scytheSr = scythePrefab.transform.Find("Visual")?.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(scytheSr);
            Assert.IsNotNull(scytheSr.sprite);
            Assert.AreSame(expectedLitMat, scytheSr.sharedMaterial,
                "Death_Scythe.prefab must use Mat_BossDeath_Lit2D.mat to remap #FF00FF mask texels.");
            Transform backingAuraTr = scythePrefab.transform.Find("BackingAura");
            Assert.IsNotNull(backingAuraTr, "Death_Scythe.prefab must carry BackingAura child (FXAtkCharge_Faux).");
            SpriteRenderer backingAuraSr = backingAuraTr.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(backingAuraSr);
            Assert.AreEqual("VFX", backingAuraSr.sortingLayerName);
            Assert.AreEqual(9, backingAuraSr.sortingOrder, "BackingAura must sit strictly behind Death_Scythe Visual (VFX 10).");
            Assert.AreSame(expectedFxAlphaMat, backingAuraSr.sharedMaterial, "BackingAura must bind Mat_BossDeath_FxAlpha.");
            Animator backingAuraAnim = backingAuraTr.GetComponent<Animator>();
            Assert.IsNotNull(backingAuraAnim, "Death_Scythe BackingAura must carry an Animator.");
            Assert.AreSame(expectedScytheAuraController, backingAuraAnim.runtimeAnimatorController);
            var soScythe = new SerializedObject(scytheEntity);
            Assert.AreSame(backingAuraSr, soScythe.FindProperty("_backingAuraRenderer").objectReferenceValue,
                "Death_Scythe.prefab must wire _backingAuraRenderer onto DeathScytheEntity.");

            // 3. Death_Sickle.prefab
            GameObject sicklePrefab = prefabs["Death_Sickle.prefab"];
            Assert.AreEqual(8, sicklePrefab.layer, "Death_Sickle.prefab must be on layer Enemy (8).");
            Assert.IsNotNull(sicklePrefab.GetComponent<DeathSickleEntity>());
            Health sickleHealth = sicklePrefab.GetComponent<Health>();
            Assert.IsNotNull(sickleHealth);
            Hurtbox sickleHurtbox = sicklePrefab.GetComponent<Hurtbox>();
            Assert.IsNotNull(sickleHurtbox);
            Assert.AreSame(sickleHealth, sickleHurtbox.Target);
            SpriteRenderer sickleSr = sicklePrefab.GetComponentInChildren<SpriteRenderer>(true);
            Assert.IsNotNull(sickleSr);
            Assert.IsNotNull(sickleSr.sprite);
            Assert.AreSame(expectedLitMat, sickleSr.sharedMaterial,
                "Death_Sickle.prefab must use Mat_BossDeath_Lit2D.mat to remap #FF00FF mask texels.");

            // 4. Death_Chain.prefab
            GameObject chainPrefab = prefabs["Death_Chain.prefab"];
            DeathChainEntity chain = chainPrefab.GetComponent<DeathChainEntity>();
            Assert.IsNotNull(chain);
            var soChain = new SerializedObject(chain);
            Assert.IsNotNull(soChain.FindProperty("_linkSprite").objectReferenceValue);
            Assert.AreEqual(5, soChain.FindProperty("_linkSprites").arraySize, "Death_Chain must wire all 5 RottingCorps0..4 sprites.");
            Assert.IsNotNull(soChain.FindProperty("_linkMaterial").objectReferenceValue, "Death_Chain must wire 2D lit _linkMaterial.");
            Assert.IsNotNull(soChain.FindProperty("_handSprite").objectReferenceValue);
            Assert.IsNotNull(soChain.FindProperty("_grabHoldRenderer").objectReferenceValue, "Death_Chain must wire _grabHoldRenderer.");
            var grabHoldSr = soChain.FindProperty("_grabHoldRenderer").objectReferenceValue as SpriteRenderer;
            Assert.AreSame(expectedFxAlphaMat, grabHoldSr.sharedMaterial,
                "Death_Chain GrabHoldVisual must use Mat_BossDeath_FxAlpha (Alpha blend, eliminating triple-additive blowout).");
            Assert.IsNotNull(soChain.FindProperty("_grabHoldLastFrameSprite").objectReferenceValue, "Death_Chain must wire fx_AdelechainGrab last frame.");
            var grabAuraSr = soChain.FindProperty("_grabAuraHalo").objectReferenceValue as SpriteRenderer;
            Assert.IsNotNull(grabAuraSr, "Death_Chain must wire GrabAuraHalo.");
            Assert.LessOrEqual(grabAuraSr.color.a, 0.25f, "Death_Chain GrabAuraHalo alpha must stay subtle so Player stays readable.");
            var chainSparksPs = soChain.FindProperty("_chainGrabSparks").objectReferenceValue as ParticleSystem;
            Assert.IsNotNull(chainSparksPs, "Death_Chain must wire ChainGrabSparks.");
            Assert.AreSame(expectedParticle2DMat, chainSparksPs.GetComponent<ParticleSystemRenderer>()?.sharedMaterial,
                "ChainGrabSparks must use Mat_BossDeath_Particle2D (URP 2D).");
            Assert.AreEqual("Actors", soChain.FindProperty("_sortingLayerName").stringValue);
            Assert.AreEqual(-2, soChain.FindProperty("_sortingOrder").intValue);
            Assert.IsNotNull(soChain.FindProperty("_sfxSource").objectReferenceValue);
            Assert.IsNotNull(soChain.FindProperty("_loopSfx").objectReferenceValue);
            Assert.IsNotNull(soChain.FindProperty("_grabSfx").objectReferenceValue);

            // 5. Death_HomingSoul.prefab
            GameObject homingPrefab = prefabs["Death_HomingSoul.prefab"];
            Assert.IsNotNull(homingPrefab.GetComponent<HomingSoulProjectile>());
            SpriteRenderer homingSr = homingPrefab.GetComponentInChildren<SpriteRenderer>(true);
            Assert.IsNotNull(homingSr);
            Assert.IsNotNull(homingSr.sprite);
            StringAssert.Contains("FXAmesChercheuse", homingSr.sprite.name);
            Animator homingAnim = homingPrefab.GetComponentInChildren<Animator>(true);
            Assert.IsNotNull(homingAnim, "Death_HomingSoul.prefab must carry a live Animator.");
            Assert.IsNotNull(homingAnim.runtimeAnimatorController, "Death_HomingSoul Animator must wire looping controller.");

            // 6. Death_SoulOrb.prefab
            GameObject orbPrefab = prefabs["Death_SoulOrb.prefab"];
            Assert.IsNotNull(orbPrefab.GetComponent<SoulOrbEntity>());
            SpriteRenderer orbSr = orbPrefab.GetComponentInChildren<SpriteRenderer>(true);
            Assert.IsNotNull(orbSr);
            Assert.IsNotNull(orbSr.sprite);
            StringAssert.Contains("FXAmes", orbSr.sprite.name);
            Animator orbAnim = orbPrefab.GetComponentInChildren<Animator>(true);
            Assert.IsNotNull(orbAnim, "Death_SoulOrb.prefab must carry a live Animator.");
            Assert.IsNotNull(orbAnim.runtimeAnimatorController, "Death_SoulOrb Animator must wire looping controller.");
            Assert.IsNotNull(orbPrefab.transform.Find("OrbHalo"), "Death_SoulOrb.prefab must carry additive OrbHalo child.");
            TrailRenderer orbTrail = orbPrefab.GetComponent<TrailRenderer>();
            Assert.IsNotNull(orbTrail, "Death_SoulOrb.prefab must carry glowing TrailRenderer.");
            Assert.IsFalse(orbTrail.emitting, "Death_SoulOrb TrailRenderer must default emitting=false so orbiting orbs never form a geometric circle.");
            Assert.LessOrEqual(orbTrail.time, 0.12f, "Death_SoulOrb TrailRenderer must stay a slender short comet (<=0.12s).");

            // 7. Death_ArenaWall.prefab
            GameObject wallPrefab = prefabs["Death_ArenaWall.prefab"];
            Assert.AreEqual(DeathArenaWall.GroundLayer, wallPrefab.layer, "Death_ArenaWall.prefab must be on layer Ground (6).");
            Assert.IsNotNull(wallPrefab.GetComponent<DeathArenaWall>());
            Assert.IsNull(wallPrefab.transform.Find("Visual/SpectralRimGlow"), "Death_ArenaWall.prefab must omit SpectralRimGlow.");
            Transform wallDustTr = wallPrefab.transform.Find("WallSlamDust");
            Assert.IsNotNull(wallDustTr?.GetComponent<ParticleSystem>(), "Death_ArenaWall.prefab must include WallSlamDust.");
            Assert.AreSame(expectedParticle2DMat, wallDustTr.GetComponent<ParticleSystemRenderer>()?.sharedMaterial,
                "WallSlamDust must use Mat_BossDeath_Particle2D (URP 2D).");
            BoxCollider2D wallCol = wallPrefab.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(wallCol);
            Assert.IsFalse(wallCol.isTrigger, "Death_ArenaWall BoxCollider2D must be solid.");
            Transform wallVisual = wallPrefab.transform.Find("Visual");
            Assert.IsNotNull(wallVisual);
            Assert.AreEqual(90f, wallVisual.localEulerAngles.z, 0.5f, "Death_ArenaWall Visual must be rotated +90 deg per DeathArenaWall.hx.");
            SpriteRenderer[] wallRenderers = wallPrefab.GetComponentsInChildren<SpriteRenderer>(true);
            Assert.Greater(wallRenderers.Length, 0);
            Assert.IsTrue(wallRenderers.Any(r => r.sprite != null && r.sprite.name.StartsWith("WallCorps", StringComparison.Ordinal)),
                "Death_ArenaWall visual must include WallCorps sprites.");
            Assert.AreEqual(1, wallRenderers.Count(r => r.sprite != null && r.sprite.name == "WallHands"),
                "Death_ArenaWall visual must have strictly one WallHands base at floor.");

            // 8. UI_BossHealthBar.prefab
            GameObject hudPrefab = prefabs["UI_BossHealthBar.prefab"];
            Canvas hudCanvas = hudPrefab.GetComponent<Canvas>();
            Assert.IsNotNull(hudCanvas, "UI_BossHealthBar.prefab must carry a root Canvas.");
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, hudCanvas.renderMode);

            BossHealthBarHud bossHud = hudPrefab.GetComponent<BossHealthBarHud>();
            Assert.IsNotNull(bossHud);
            Assert.AreSame(expectedFont, bossHud.TitleFont,
                "UI_BossHealthBar.prefab must wire _titleFont = crimson_pro_bold.ttf.");
            Font expectedMonoFont = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath);
            Assert.IsNotNull(expectedMonoFont);
            Assert.AreSame(expectedMonoFont, bossHud.ValueFont,
                "UI_BossHealthBar.prefab must wire _valueFont = jetbrains_mono_regular.ttf for tabular HP digits.");
            Assert.IsNotNull(hudPrefab.transform.Find("SafeAreaContainer/BossTitlePlate"), "UI_BossHealthBar missing BossTitlePlate.");
            Assert.IsNotNull(hudPrefab.transform.Find("SafeAreaContainer/BarFrame/BarTrack/Fill/FillSheen"), "UI_BossHealthBar missing FillSheen.");
            Assert.IsNotNull(hudPrefab.transform.Find("SafeAreaContainer/BarFrame/BarTrack/Notch_30"), "UI_BossHealthBar missing 30% escalation notch.");
            Assert.IsNotNull(hudPrefab.transform.Find("SafeAreaContainer/BarFrame/BarTrack/Notch_60"), "UI_BossHealthBar missing 60% escalation notch.");
            Assert.IsNotNull(hudPrefab.transform.Find("SafeAreaContainer/BarFrame/BarTrack/Notch_80"), "UI_BossHealthBar missing 80% escalation notch.");

            Image[] hudImages = hudPrefab.GetComponentsInChildren<Image>(true);
            Assert.GreaterOrEqual(hudImages.Length, 3, "UI_BossHealthBar must render Frame, TrailFill, and Fill Images.");
            foreach (Image img in hudImages)
            {
                bool isStormPip = img.name.StartsWith("StormPip_", StringComparison.Ordinal) ||
                    (img.transform.parent != null && img.transform.parent.name.StartsWith("StormPip_", StringComparison.Ordinal));
                Assert.IsNotNull(img.sprite, $"UI_BossHealthBar Image '{img.name}' must use a crafted sprite (m_Sprite != null).");
                Image.Type expectedType = isStormPip ? Image.Type.Simple : Image.Type.Sliced;
                Assert.AreEqual(expectedType, img.type, $"UI_BossHealthBar Image '{img.name}' must use Image.Type.{expectedType}.");
            }

            RectTransform barFrameRt = hudPrefab.transform.Find("SafeAreaContainer/BarFrame") as RectTransform;
            Assert.IsNotNull(barFrameRt, "UI_BossHealthBar missing SafeAreaContainer/BarFrame.");
            Assert.LessOrEqual(barFrameRt.anchorMax.y, 0.15f, "UI_BossHealthBar must sit cleanly at bottom-center (never blocking upper sky vortex).");

            Text[] hudTexts = hudPrefab.GetComponentsInChildren<Text>(true);
            Assert.GreaterOrEqual(hudTexts.Length, 2);
            foreach (Text t in hudTexts)
            {
                Assert.IsNotNull(t.font);
                Assert.AreNotEqual("LegacyRuntime", t.font.name, $"Forbidden LegacyRuntime font on UI_BossHealthBar/{t.name}");
                Assert.AreNotEqual("Arial", t.font.name, $"Forbidden Arial font on UI_BossHealthBar/{t.name}");
            }

            RectTransform safeArea = hudPrefab.transform.Find("SafeAreaContainer") as RectTransform;
            Assert.IsNotNull(safeArea, "UI_BossHealthBar.prefab must include SafeAreaContainer with 3.5%-5% safe insets.");
            Assert.That(safeArea.anchorMin.x, Is.InRange(0.035f, 0.05f));
            Assert.That(safeArea.anchorMin.y, Is.InRange(0.035f, 0.05f));
            Assert.That(1f - safeArea.anchorMax.x, Is.InRange(0.035f, 0.05f));
            Assert.That(1f - safeArea.anchorMax.y, Is.InRange(0.035f, 0.05f));

            // 9. MasterAudioMixer routing guard on all BossDeath prefabs carrying AudioSources
            string[] sfxAudioPrefabs =
            {
                "Boss_Death.prefab",
                "Death_ArenaWall.prefab",
                "Death_Chain.prefab",
                "Death_HomingSoul.prefab",
                "Death_Sickle.prefab"
            };
            foreach (string prefabName in sfxAudioPrefabs)
            {
                AudioSource[] sources = prefabs[prefabName].GetComponentsInChildren<AudioSource>(true);
                Assert.Greater(sources.Length, 0, $"{prefabName} must carry at least one AudioSource.");
                foreach (AudioSource src in sources)
                {
                    Assert.IsNotNull(src.outputAudioMixerGroup,
                        $"{prefabName}/{src.name} AudioSource must route through MasterAudioMixer (never null).");
                    Assert.AreEqual(AudioSettingsService.GroupSfxGameplay, src.outputAudioMixerGroup.name,
                        $"{prefabName}/{src.name} AudioSource must route to '{AudioSettingsService.GroupSfxGameplay}'.");
                }
            }
        }

        [Test]
        public void MainLevel_ExitDoor_HasExitToDeathTriggerWiredAlongsideIntactLevelExitTrigger()
        {
            Scene scene = EditorSceneManager.OpenScene(RunSession.SecondStagePath, OpenSceneMode.Single);
            AssertZeroMissingScriptsInScene(scene);

            LevelExitTrigger exitTrigger = UnityEngine.Object.FindAnyObjectByType<LevelExitTrigger>();
            Assert.IsNotNull(exitTrigger, "Main_Level missing LevelExitTrigger on Exit Door.");
            Assert.IsNotNull(exitTrigger.Session, "Main_Level LevelExitTrigger must remain wired to RunSession.");

            BoxCollider2D exitCol = exitTrigger.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(exitCol);
            Assert.IsTrue(exitCol.isTrigger);

            ExitToDeathTrigger deathTrigger = exitTrigger.GetComponent<ExitToDeathTrigger>();
            Assert.IsNotNull(deathTrigger, "Main_Level Exit Door must have ExitToDeathTrigger attached.");

            var so = new SerializedObject(deathTrigger);
            Assert.AreSame(exitTrigger, so.FindProperty("_exitTrigger").objectReferenceValue);
            Assert.AreSame(exitTrigger.Session, so.FindProperty("_runSession").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_player").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_cameraFollow").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_fadeOverlay").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_hitStop").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_vfxSpawner").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_chainPrefab").objectReferenceValue);
            Assert.IsNull(so.FindProperty("_whiteGradientOverlay").objectReferenceValue,
                "Round 2 removed ExitWhiteGradient blue cyan rectangle completely from Main_Level.");
            Assert.IsNull(exitTrigger.transform.Find("ExitWhiteGradient"),
                "Main_Level Exit Door must not contain removed ExitWhiteGradient child.");
            Assert.IsNotNull(so.FindProperty("_chainGrabVfx").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_chainGrabSfx").objectReferenceValue);
            Assert.IsNotNull(so.FindProperty("_sfxSource").objectReferenceValue);
            Assert.AreEqual(3, so.FindProperty("_deathArenaBuildIndex").intValue);

            var fadeOverlay = so.FindProperty("_fadeOverlay").objectReferenceValue as BossScreenFadeOverlay;
            Assert.IsNotNull(fadeOverlay);
            Canvas fadeCanvas = fadeOverlay.GetComponent<Canvas>();
            Assert.IsNotNull(fadeCanvas, "Main_Level BossScreenFadeOverlay must live on its own root Canvas.");
            Assert.IsNull(fadeOverlay.transform.parent, "BossScreenFadeOverlay must be a root GameObject (never nested under PlayerHUD).");
        }

        [Test]
        public void DeathArenaScene_WiresThreeRoomsBoundsWallsAnimatedParallaxSkyLightingAndSeparateCanvases()
        {
            Assert.IsTrue(File.Exists(Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), RunSession.ThirdStagePath)),
                $"Missing generated scene at {RunSession.ThirdStagePath}");

            Scene scene = EditorSceneManager.OpenScene(RunSession.ThirdStagePath, OpenSceneMode.Single);
            AssertZeroMissingScriptsInScene(scene);

            // 1. Player configured cleanly without auto-respawn or headless rebirth intro
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            Assert.IsNotNull(player, "DeathArena missing PlayerController.");
            var soPlayer = new SerializedObject(player);
            Assert.IsFalse(soPlayer.FindProperty("_autoRespawn").boolValue,
                "DeathArena Player must disable _autoRespawn.");
            Assert.IsNull(soPlayer.FindProperty("_spawnHead").objectReferenceValue,
                "DeathArena Player must set _spawnHead = null (no headless rebirth intro).");
            Transform playerVisual = player.transform.Find("Visual");
            Assert.IsNotNull(playerVisual, "DeathArena Player missing Visual child.");
            SpriteRenderer playerVisualSr = playerVisual.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(playerVisualSr, "DeathArena Player Visual missing SpriteRenderer.");
            Assert.AreEqual("Actors", playerVisualSr.sortingLayerName,
                "DeathArena Player Visual SpriteRenderer must render on 'Actors' layer (in front of Parallax/Background).");

            // 2. Arena bounds, 3 rooms, flat DAMiddle [24,27] x [14,16], 6-8 destinations in [floorY+2.5, floorY+4.5]
            DeathArenaBounds bounds = UnityEngine.Object.FindAnyObjectByType<DeathArenaBounds>();
            Assert.IsNotNull(bounds, "DeathArena missing DeathArenaBounds.");
            Assert.That(bounds.ArenaWidth, Is.InRange(24f, 27f), $"DAMiddle width ({bounds.ArenaWidth:F2}) must be in [24, 27].");
            Assert.That(bounds.ArenaHeight, Is.InRange(14f, 16f), $"DAMiddle ceiling ({bounds.ArenaHeight:F2}) must be in [14, 16].");
            Assert.IsNotNull(bounds.BossSpot);
            Assert.IsNotNull(bounds.EntranceSpawn);
            Assert.IsNotNull(bounds.EntranceDropTop);
            Assert.IsNotNull(bounds.RoomDeathTrigger);
            Assert.That(bounds.DeathDestinations.Count, Is.InRange(6, 8));
            foreach (Transform dest in bounds.DeathDestinations)
            {
                Assert.IsNotNull(dest);
                Assert.That(dest.position.y, Is.InRange(bounds.FloorY + 2.5f, bounds.FloorY + 4.5f),
                    $"DeathDestination '{dest.name}' y={dest.position.y:F2} must satisfy [floorY+2.5, floorY+4.5] (D1).");
                Assert.That(dest.position.x, Is.InRange(bounds.ArenaLeftX, bounds.ArenaRightX));
            }

            // 3. BossEncounterController, DeathBossController, BossDoor & initially disabled DAExit
            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>();
            Assert.IsNotNull(encounter, "DeathArena missing BossEncounterController.");
            var soEnc = new SerializedObject(encounter);
            Assert.GreaterOrEqual(soEnc.FindProperty("_phaseBehaviours").arraySize, 1);
            Assert.IsNotNull(soEnc.FindProperty("_data").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_runSession").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_player").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_bounds").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_cameraFollow").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_hitStop").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_vfxSpawner").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_leftArenaWall").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_rightArenaWall").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_bossDoorWall").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_exitTrigger").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_bossHealthBarHud").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_fadeOverlay").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_flashOverlay").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_shadowBackground").objectReferenceValue);
            Assert.IsNotNull(soEnc.FindProperty("_shadowForeground").objectReferenceValue);
            var musicIntroSrc = soEnc.FindProperty("_musicIntroSource").objectReferenceValue as AudioSource;
            var musicLoopSrc = soEnc.FindProperty("_musicLoopSource").objectReferenceValue as AudioSource;
            var encounterSfxSrc = soEnc.FindProperty("_sfxSource").objectReferenceValue as AudioSource;
            var arenaAmbienceSrc = soEnc.FindProperty("_arenaAmbienceSource").objectReferenceValue as AudioSource;
            Assert.IsNotNull(musicIntroSrc);
            Assert.IsNotNull(musicLoopSrc);
            Assert.IsNotNull(encounterSfxSrc);
            Assert.IsNotNull(arenaAmbienceSrc,
                "BossEncounterController must wire _arenaAmbienceSource to ArenaAmbienceSource.");
            Assert.AreEqual(AudioSettingsService.GroupMusic, musicIntroSrc.outputAudioMixerGroup?.name,
                "MusicIntroSource must route to MasterAudioMixer/Music.");
            Assert.AreEqual(AudioSettingsService.GroupMusic, musicLoopSrc.outputAudioMixerGroup?.name,
                "MusicLoopSource must route to MasterAudioMixer/Music.");
            Assert.AreEqual(AudioSettingsService.GroupSfxGameplay, encounterSfxSrc.outputAudioMixerGroup?.name,
                "EncounterSfxSource must route to MasterAudioMixer/SFX_Gameplay.");
            Assert.AreEqual(AudioSettingsService.GroupAmbience, arenaAmbienceSrc.outputAudioMixerGroup?.name,
                "ArenaAmbienceSource must route to MasterAudioMixer/Ambience.");

            var bossDoorWall = soEnc.FindProperty("_bossDoorWall").objectReferenceValue as DeathArenaWall;
            var rightArenaWall = soEnc.FindProperty("_rightArenaWall").objectReferenceValue as DeathArenaWall;
            Assert.IsNotNull(bossDoorWall);
            Assert.IsNotNull(rightArenaWall);
            AudioSource bossDoorAudio = bossDoorWall.GetComponent<AudioSource>();
            Assert.IsNotNull(bossDoorAudio, "BossDoor must carry an AudioSource.");
            Assert.AreEqual(AudioSettingsService.GroupSfxGameplay, bossDoorAudio.outputAudioMixerGroup?.name,
                "BossDoor AudioSource must route to MasterAudioMixer/SFX_Gameplay.");
            Assert.AreEqual(DeathArenaWall.GroundLayer, bossDoorWall.gameObject.layer,
                "BossDoor must be on layer Ground (6).");
            var soBossDoor = new SerializedObject(bossDoorWall);
            Assert.IsTrue(soBossDoor.FindProperty("_startClosed").boolValue, "BossDoor must start closed.");
            Assert.GreaterOrEqual(Mathf.Abs(bossDoorWall.transform.position.x - rightArenaWall.transform.position.x), 2.5f,
                "BossDoor must stand clearly separate from RightArenaWall (zero overlap).");
            Assert.IsFalse(bossDoorWall.GetComponentsInChildren<SpriteRenderer>(true).Any(r => r.sprite != null && r.sprite.name.StartsWith("WallCorps", StringComparison.Ordinal)),
                "BossDoor must be a distinct gothic gate, NOT a duplicate Death_ArenaWall.");

            // 3b. Official adeleArena 24 PPU architecture: ZERO GothicDungeon tiles, exact FloorY == 0.0, 2 wooden OneWayPlatforms, PortalBackOut_0
            foreach (SpriteRenderer sr in UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include))
            {
                if (sr.sprite != null)
                {
                    string assetPath = AssetDatabase.GetAssetPath(sr.sprite);
                    Assert.IsFalse(assetPath.IndexOf("GothicDungeon", StringComparison.OrdinalIgnoreCase) >= 0,
                        $"DeathArena must NEVER use GothicDungeon assets (found '{assetPath}' on '{sr.name}').");
                }
            }

            Assert.AreEqual(0, UnityEngine.Object.FindObjectsByType<UnityEngine.Tilemaps.Tilemap>(FindObjectsInactive.Include).Length,
                "DeathArena must not contain legacy GothicDungeon Tilemaps.");

            GameObject floorMasonry = GameObject.Find("FloorMasonry_AdeleArena");
            Assert.IsNotNull(floorMasonry, "Missing FloorMasonry_AdeleArena.");
            SpriteRenderer[] floorSlabs = floorMasonry.GetComponentsInChildren<SpriteRenderer>(true)
                .Where(r => r.name.StartsWith("FloorSlab_", StringComparison.Ordinal)).ToArray();
            Assert.GreaterOrEqual(floorSlabs.Length, 16, "Expected adeleArena floor slabs spanning the 3 rooms.");
            foreach (SpriteRenderer slab in floorSlabs)
            {
                Assert.AreEqual(bounds.FloorY, slab.bounds.max.y, 0.02f,
                    $"FloorSlab '{slab.name}' top visual edge ({slab.bounds.max.y:F3}) must match FloorY ({bounds.FloorY:F3}) with zero player sinking.");
            }

            GameObject corpses5 = GameObject.Find("DeathArena_corpses5");
            Assert.IsNotNull(corpses5, "Missing DeathArena_corpses5 foreground walkway curb.");
            SpriteRenderer[] corpses5Renderers = corpses5.GetComponentsInChildren<SpriteRenderer>(true);
            Assert.GreaterOrEqual(corpses5Renderers.Length, 2, "Expected tiled DeathArena_corpses5 walkway sprites across the arena.");
            foreach (SpriteRenderer curb in corpses5Renderers)
            {
                Assert.LessOrEqual(curb.bounds.max.y, bounds.FloorY + 0.05f,
                    $"DeathArena_corpses5 '{curb.name}' top edge ({curb.bounds.max.y:F3}) must not rise above FloorY ({bounds.FloorY:F3}) and sink the player.");
                Assert.GreaterOrEqual(curb.bounds.max.y, bounds.FloorY - 0.10f,
                    $"DeathArena_corpses5 '{curb.name}' top edge ({curb.bounds.max.y:F3}) should sit flush with FloorY ({bounds.FloorY:F3}).");
            }

            SpriteRenderer skyFill = GameObject.Find("DeathArena_sky")?.transform.Find("SkyFill")?.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(skyFill, "Missing DeathArena_sky/SkyFill SpriteRenderer.");
            Assert.GreaterOrEqual(skyFill.color.r, 0.9f, "SkyFill must not double-multiply sky.png into crushed black.");
            Assert.GreaterOrEqual(skyFill.color.g, 0.9f, "SkyFill must not double-multiply sky.png into crushed black.");
            Assert.GreaterOrEqual(skyFill.color.b, 0.9f, "SkyFill must not double-multiply sky.png into crushed black.");

            PlatformEffector2D[] oneWayPlatforms = UnityEngine.Object.FindObjectsByType<PlatformEffector2D>(FindObjectsInactive.Include);
            Assert.AreEqual(2, oneWayPlatforms.Length, "DAMiddle must provide exactly 2 authentic wooden one-way platforms (DAMiddle.tmx).");
            foreach (PlatformEffector2D eff in oneWayPlatforms)
            {
                Assert.AreEqual(9, eff.gameObject.layer, $"One-way platform '{eff.name}' must be on layer OneWayPlatform (9).");
                Assert.IsTrue(eff.useOneWay);
                BoxCollider2D pcol = eff.GetComponent<BoxCollider2D>();
                Assert.IsNotNull(pcol);
                Assert.IsTrue(pcol.usedByEffector);
                Assert.AreEqual(3.75f, pcol.bounds.max.y, 0.05f, $"One-way platform '{eff.name}' top surface must sit at y=3.75u.");
            }

            GameObject exitPortalGo = GameObject.Find("DAExit_PortalBackOut");
            Assert.IsNotNull(exitPortalGo, "DAExit missing PortalBackOut_0 monument.");
            Assert.AreEqual("PortalBackOut_0", exitPortalGo.GetComponent<SpriteRenderer>()?.sprite?.name);

            GameObject exitHaloGo = GameObject.Find("DAExit_PortalHalo");
            Assert.IsNotNull(exitHaloGo, "DAExit missing DAExit_PortalHalo.");
            SpriteRenderer exitHaloSr = exitHaloGo.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(exitHaloSr);
            Assert.LessOrEqual(exitHaloGo.transform.localScale.x, 0.60f, "DAExit_PortalHalo X scale must stay clamped inside portal arch.");
            Assert.LessOrEqual(exitHaloGo.transform.localScale.y, 0.85f, "DAExit_PortalHalo Y scale must stay clamped inside portal arch.");
            Assert.LessOrEqual(exitHaloSr.color.a, 0.35f, "DAExit_PortalHalo alpha must stay subtle (<=0.35).");

            // 3c. World-space UltiDarknessBackdrop on Actors/-20 (in front of Background/Mist/Ground, strictly behind Death_Chain -2, Player 0, Boss 10, VFX/UI!)
            GameObject ultiBackdropGo = GameObject.Find("UltiDarknessBackdrop");
            Assert.IsNotNull(ultiBackdropGo, "DeathArena missing world-space UltiDarknessBackdrop.");
            SpriteRenderer ultiBackdropSr = ultiBackdropGo.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(ultiBackdropSr);
            Assert.AreEqual("Actors", ultiBackdropSr.sortingLayerName,
                "UltiDarknessBackdrop must sit on Actors (strictly in front of Background/Mist/Ground and behind Chains/Player/Boss/VFX).");
            Assert.AreEqual(-20, ultiBackdropSr.sortingOrder,
                "UltiDarknessBackdrop must sit at Actors sortingOrder -20 (strictly behind Death_Chain at -2).");
            Assert.Less(ultiBackdropSr.sortingOrder, -2,
                "UltiDarknessBackdrop sortingOrder must be strictly < -2 (behind Death_Chain).");
            Assert.IsFalse(ultiBackdropSr.enabled, "UltiDarknessBackdrop must start disabled.");
            Assert.IsNull(GameObject.Find("BossCinematicOverlays")?.transform.Find("UltiDarkness"),
                "Legacy ScreenSpaceOverlay UltiDarkness must be removed so SoulUltimate never blacks out Actors/UI.");
            Assert.AreSame(ultiBackdropSr, soEnc.FindProperty("_ultiDarknessBackdrop").objectReferenceValue);
            Assert.IsNull(soEnc.FindProperty("_ultiDarknessOverlay").objectReferenceValue);

            DeathBossController sceneBoss = UnityEngine.Object.FindAnyObjectByType<DeathBossController>();
            Assert.IsNotNull(sceneBoss);
            var soSceneBoss = new SerializedObject(sceneBoss);
            Assert.AreSame(ultiBackdropSr, soSceneBoss.FindProperty("_ultiDarknessBackdrop").objectReferenceValue);
            Assert.IsNull(soSceneBoss.FindProperty("_ultiDarkness").objectReferenceValue);
            SpriteRenderer sceneMistSr = GameObject.Find("Mist_ArenaFloor")?.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(sceneMistSr, "DeathArena missing Mist_ArenaFloor SpriteRenderer.");
            Assert.AreSame(sceneMistSr, soSceneBoss.FindProperty("_arenaFloorMist").objectReferenceValue,
                "Boss_Death must wire Mist_ArenaFloor into _arenaFloorMist so SoulUltimate fades floor mist cleanly in sync.");

            var exitTrigger = soEnc.FindProperty("_exitTrigger").objectReferenceValue as LevelExitTrigger;
            Assert.IsNotNull(exitTrigger);
            Assert.IsNotNull(exitTrigger.Session);
            Collider2D exitCol = exitTrigger.GetComponent<Collider2D>();
            Assert.IsNotNull(exitCol);
            Assert.IsFalse(exitCol.enabled, "DAExit LevelExitTrigger collider must start disabled behind closed BossDoor.");

            // 4. All 6 animated adeleArena parallax FX layers + 6 sliced skeleton.png sky sprites
            Material addMat = AssetDatabase.LoadAssetAtPath<Material>(BossAddMatPath);
            Assert.IsNotNull(addMat);

            string[] requiredParallaxFxNames =
            {
                "DeathArena_glowFX",
                "DeathArena_fogFX",
                "DeathArena_ghostFX",
                "DeathArena_phantomFX",
                "DeathArena_spectreFX",
                "DeathArena_spectreLoopFX"
            };
            for (int i = 0; i < requiredParallaxFxNames.Length; i++)
            {
                string fxName = requiredParallaxFxNames[i];
                GameObject fxGo = GameObject.Find(fxName);
                Assert.IsNotNull(fxGo, $"Missing animated parallax FX layer '{fxName}'.");
                Assert.IsNotNull(fxGo.GetComponent<ParallaxLayer2D>(), $"'{fxName}' must have ParallaxLayer2D.");
                Assert.IsNotNull(fxGo.GetComponent<DeathArenaFxGhostController>(), $"'{fxName}' must have DeathArenaFxGhostController.");

                SpriteRenderer[] renderers = fxGo.GetComponentsInChildren<SpriteRenderer>(true);
                Assert.Greater(renderers.Length, 0, $"'{fxName}' must have at least one SpriteRenderer.");
                foreach (SpriteRenderer sr in renderers)
                {
                    Assert.AreEqual("ParallaxFar", sr.sortingLayerName, $"'{fxName}' must sit on ParallaxFar strictly behind parallax_ruins*.");
                    Assert.GreaterOrEqual(sr.transform.localScale.x, 0.90f,
                        $"'{fxName}/{sr.name}' localScale ({sr.transform.localScale.x:F2}) must be >= 0.90 so spectral sky layers stay visible.");
                }

                Animator[] animators = fxGo.GetComponentsInChildren<Animator>(true);
                Assert.Greater(animators.Length, 0, $"'{fxName}' must have an Animator driving its clip.");
                foreach (Animator anim in animators)
                {
                    Assert.IsNotNull(anim.runtimeAnimatorController, $"'{fxName}/{anim.name}' missing AnimatorController.");
                }

                if (fxName == "DeathArena_glowFX" || fxName == "DeathArena_spectreFX")
                {
                    foreach (SpriteRenderer sr in renderers)
                    {
                        Assert.AreSame(addMat, sr.sharedMaterial,
                            $"Additive FX layer '{fxName}' must use Mat_BossDeath_Additive.mat.");
                    }
                }
            }

            // 4b. All remaining 13 official 038---DeathArena.json background/parallax layers present
            string[] requiredOfficialBgLayers =
            {
                "DeathArena_sky",
                "DeathArena_fogBG",
                "DeathArena_skeletons2",
                "DeathArena_skeletons1",
                "DeathArena_ruins5",
                "DeathArena_ruins3",
                "DeathArena_ruins2",
                "DeathArena_ruins1",
                "DeathArena_corpses1",
                "DeathArena_corpses2",
                "DeathArena_corpses3",
                "DeathArena_corpses4",
                "DeathArena_corpses5"
            };
            for (int i = 0; i < requiredOfficialBgLayers.Length; i++)
            {
                Assert.IsNotNull(GameObject.Find(requiredOfficialBgLayers[i]),
                    $"Missing official 038---DeathArena.json layer '{requiredOfficialBgLayers[i]}'.");
            }

            GameObject skyRoot = GameObject.Find("Sky_Skeleton");
            Assert.IsNotNull(skyRoot, "DeathArena missing Sky_Skeleton container.");
            Assert.IsNotNull(skyRoot.GetComponent<ParallaxLayer2D>(), "Sky_Skeleton must have ParallaxLayer2D.");
            DeathArenaSkyRig skyRig = skyRoot.GetComponent<DeathArenaSkyRig>();
            Assert.IsNotNull(skyRig, "Sky_Skeleton must have DeathArenaSkyRig driving bone_perspectate rotation.");
            Assert.AreEqual(DeathArenaSkyRig.PerspectiveScaleY, skyRig.PerspectiveScale.y, 1e-3f);
            SpriteRenderer[] skyRenderers = skyRoot.GetComponentsInChildren<SpriteRenderer>(true);
            Assert.GreaterOrEqual(skyRenderers.Length, 10, "Sky_Skeleton must render all 10 Spine slots from skeleton.json.");

            var foundSkyRegions = new HashSet<string>(StringComparer.Ordinal);
            foreach (SpriteRenderer sr in skyRenderers)
            {
                Assert.IsNotNull(sr.sprite, $"Sky renderer '{sr.name}' missing sprite.");
                Assert.Less(sr.sprite.rect.width, 2048f, $"Sky renderer '{sr.name}' must NEVER assign unsliced 2048x2048 skeleton.png!");
                Assert.Less(sr.sprite.rect.height, 2048f, $"Sky renderer '{sr.name}' must NEVER assign unsliced 2048x2048 skeleton.png!");
                foundSkyRegions.Add(sr.sprite.name);
            }

            foreach (string regionName in ExpectedSkeletonSkyRects.Keys)
            {
                CollectionAssert.Contains(foundSkyRegions, regionName,
                    $"Sky_Skeleton missing sliced region '{regionName}'.");
            }

            // 5. Camera gothic dark clear color (never #314D79), Light2D Global Light, PostProcess Volume
            Camera cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            Assert.IsNotNull(cam, "DeathArena missing Main Camera.");
            Color32 camBg = cam.backgroundColor;
            Assert.AreNotEqual(new Color32(49, 77, 121, 255), camBg,
                "DeathArena camera clear color must be dark gothic, NEVER Unity default blue #314D79.");
            Assert.Less(camBg.r + camBg.g + camBg.b, 90,
                $"DeathArena camera clear color ({camBg.r},{camBg.g},{camBg.b}) must be dark gothic.");

            var uacd = cam.GetComponent<UniversalAdditionalCameraData>();
            Assert.IsNotNull(uacd);
            Assert.IsTrue(uacd.renderPostProcessing, "Main Camera must enable renderPostProcessing.");
            Assert.IsNotNull(cam.GetComponent<CameraFollow2D>());

            Light2D globalLight = UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include)
                .FirstOrDefault(l => l.lightType == Light2D.LightType.Global);
            Assert.IsNotNull(globalLight, "DeathArena missing Global Light 2D.");
            Assert.That(globalLight.intensity, Is.InRange(0.38f, 0.52f),
                $"DeathArena Global Light 2D intensity ({globalLight.intensity:F2}) must follow chiaroscuro ~0.44f calibration (never flat 0.92f).");
            foreach (Light2D light in UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include))
            {
                var soLight = new SerializedObject(light);
                SerializedProperty shadowsProp = soLight.FindProperty("m_ShadowsEnabled");
                if (shadowsProp != null)
                {
                    Assert.IsFalse(shadowsProp.boolValue,
                        $"Decorative Light2D '{light.name}' in DeathArena must disable m_ShadowsEnabled.");
                }
            }
            Assert.IsNotNull(GameObject.Find("GroundMist_DeathArena"), "DeathArena missing GroundMist_DeathArena.");

            VolumeProfile expectedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProcessProfilePath);
            Assert.IsNotNull(expectedProfile);
            Volume globalVol = UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include)
                .FirstOrDefault(v => v.enabled && v.isGlobal);
            Assert.IsNotNull(globalVol, "DeathArena missing enabled Global Volume.");
            Assert.AreSame(expectedProfile, globalVol.sharedProfile,
                "DeathArena Global Volume must reference DeadCells_PostProcessProfile.asset.");

            // 6. Four distinct root Canvases (PlayerHUD, DefeatScreen, UI_BossHealthBar, BossScreenFadeOverlay)
            PlayerHealthHud playerHud = UnityEngine.Object.FindAnyObjectByType<PlayerHealthHud>(FindObjectsInactive.Include);
            DefeatScreen defeatScreen = UnityEngine.Object.FindAnyObjectByType<DefeatScreen>(FindObjectsInactive.Include);
            BossHealthBarHud bossHealthHud = UnityEngine.Object.FindAnyObjectByType<BossHealthBarHud>(FindObjectsInactive.Include);
            BossScreenFadeOverlay fadeOverlay = UnityEngine.Object.FindAnyObjectByType<BossScreenFadeOverlay>(FindObjectsInactive.Include);

            Assert.IsNotNull(playerHud, "DeathArena missing PlayerHUD.");
            Assert.IsNotNull(defeatScreen, "DeathArena missing DefeatScreen.");
            Assert.IsNotNull(bossHealthHud, "DeathArena missing UI_BossHealthBar.");
            Assert.IsNotNull(fadeOverlay, "DeathArena missing BossScreenFadeOverlay.");

            Canvas playerHudCanvas = playerHud.GetComponentInParent<Canvas>(true)?.rootCanvas;
            Canvas defeatCanvas = defeatScreen.GetComponentInParent<Canvas>(true)?.rootCanvas;
            Canvas bossHudCanvas = bossHealthHud.GetComponentInParent<Canvas>(true)?.rootCanvas;
            Canvas fadeCanvas = fadeOverlay.GetComponentInParent<Canvas>(true)?.rootCanvas;

            Assert.IsNotNull(playerHudCanvas);
            Assert.IsNotNull(defeatCanvas);
            Assert.IsNotNull(bossHudCanvas);
            Assert.IsNotNull(fadeCanvas);

            var distinctRootCanvases = new HashSet<Canvas> { playerHudCanvas, defeatCanvas, bossHudCanvas, fadeCanvas };
            Assert.AreEqual(4, distinctRootCanvases.Count,
                "PlayerHUD, DefeatScreen, UI_BossHealthBar, and BossScreenFadeOverlay must live on 4 distinct root Canvases.");
            Assert.IsNull(playerHudCanvas.transform.parent);
            Assert.IsNull(defeatCanvas.transform.parent);
            Assert.IsNull(bossHudCanvas.transform.parent);
            Assert.IsNull(fadeCanvas.transform.parent);

            // 7. DefeatScreen crimson_pro_bold.ttf + Boss Death Vietnamese victory copy override
            Font displayFont = AssetDatabase.LoadAssetAtPath<Font>(DisplayFontPath);
            Assert.IsNotNull(displayFont);
            var soDefeat = new SerializedObject(defeatScreen);
            Assert.AreEqual(ExpectedVictoryHeading, soDefeat.FindProperty("_victoryHeadingOverride").stringValue);
            Assert.AreEqual(ExpectedVictoryDescription, soDefeat.FindProperty("_victoryDescriptionOverride").stringValue);
            Assert.IsFalse(soDefeat.FindProperty("_victoryDescriptionOverride").stringValue.Contains("Phase 1"),
                "DefeatScreen victory copy must never leak internal 'Phase 1' jargon.");
            Assert.IsTrue(soDefeat.FindProperty("_hidePlayerHudWhenShown").boolValue,
                "DeathArena DefeatScreen must hide PlayerHUD when shown.");

            Image[] defeatImages = defeatScreen.GetComponentsInChildren<Image>(true);
            Assert.GreaterOrEqual(defeatImages.Length, 3);
            foreach (Image img in defeatImages)
            {
                Assert.IsNotNull(img.sprite, $"DefeatScreen Image '{img.name}' must have a non-null sprite.");
            }

            Button retryBtn = soDefeat.FindProperty("_retry").objectReferenceValue as Button;
            Assert.IsNotNull(retryBtn);
            Assert.AreEqual(Selectable.Transition.SpriteSwap, retryBtn.transition, "DefeatScreen RetryButton must use SpriteSwap focus transition.");
            Assert.IsNotNull(retryBtn.spriteState.selectedSprite, "DefeatScreen RetryButton must wire UI_DeathButton_Focused selectedSprite.");

            Image titleCardImg = GameObject.Find("BossCinematicOverlays")?.transform.Find("BossTitleCard")?.GetComponent<Image>();
            Assert.IsNotNull(titleCardImg);
            Assert.IsNotNull(titleCardImg.sprite, "BossTitleCard must use crafted 9-slice UI_BossTitle_Ribbon sprite.");
            Assert.AreEqual(Image.Type.Sliced, titleCardImg.type);

            Text headingText = soDefeat.FindProperty("_heading").objectReferenceValue as Text;
            Text descText = soDefeat.FindProperty("_description").objectReferenceValue as Text;
            Assert.IsNotNull(headingText);
            Assert.IsNotNull(descText);
            Assert.AreSame(displayFont, headingText.font, "DefeatScreen heading must use crimson_pro_bold.ttf.");
            Assert.GreaterOrEqual(descText.rectTransform.sizeDelta.y, 50f,
                "DefeatScreen description height must be >= 50px to avoid 2-line truncation.");

            foreach (Text text in UnityEngine.Object.FindObjectsByType<Text>(FindObjectsInactive.Include))
            {
                Assert.IsNotNull(text.font, $"UI Text '{text.name}' has null font.");
                Assert.AreNotEqual("LegacyRuntime", text.font.name, $"Forbidden LegacyRuntime font on '{text.name}'.");
            }

            // 8. All AudioSources in DeathArena are 2D (spatialBlend == 0)
            foreach (AudioSource audioSource in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
            {
                Assert.AreEqual(0f, audioSource.spatialBlend, 1e-4f,
                    $"AudioSource on '{audioSource.name}' must be 2D (spatialBlend == 0).");
            }

            // 9. RunSession + RunSceneRestart + BossScreenFlashOverlay + VfxSpawner + HitStop wired
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<RunSession>());
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<RunSceneRestart>());
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<BossScreenFlashOverlay>(FindObjectsInactive.Include));
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<VfxSpawner>());
            Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<HitStop>());

            // 10. GOTY Polish Pass wiring (5 materials reusing existing shaders, TorchFlicker2D, GodRays, Foreground sway, Contact Shadows, Ambient motes <= 110, UltiEdgeVignette, DefeatScreen Crest + Juice)
            Material moonRayMat = AssetDatabase.LoadAssetAtPath<Material>(MoonRayMatPath);
            Material exitRayMat = AssetDatabase.LoadAssetAtPath<Material>(ExitRayMatPath);
            Material emissiveCyanMat = AssetDatabase.LoadAssetAtPath<Material>(EmissiveCyanMatPath);
            Material emissiveAmberMat = AssetDatabase.LoadAssetAtPath<Material>(EmissiveAmberMatPath);
            Material vertexSwayMat = AssetDatabase.LoadAssetAtPath<Material>(VertexSwayMatPath);
            Assert.IsNotNull(moonRayMat);
            Assert.AreEqual("DeadCells/AdditiveGodRay2D", moonRayMat.shader.name);
            Assert.IsNotNull(exitRayMat);
            Assert.AreEqual("DeadCells/AdditiveGodRay2D", exitRayMat.shader.name);
            Assert.IsNotNull(emissiveCyanMat);
            Assert.AreEqual("DeadCells/EmissiveHdr2D", emissiveCyanMat.shader.name);
            Assert.IsNotNull(emissiveAmberMat);
            Assert.AreEqual("DeadCells/EmissiveHdr2D", emissiveAmberMat.shader.name);
            Assert.IsNotNull(vertexSwayMat);
            Assert.AreEqual("DeadCells/VertexSway2D", vertexSwayMat.shader.name);

            TorchFlicker2D[] flickers = UnityEngine.Object.FindObjectsByType<TorchFlicker2D>(FindObjectsInactive.Include);
            Assert.GreaterOrEqual(flickers.Length, 7, "All 6 BraseroLights + Light_ExitPortalBeacon must carry TorchFlicker2D.");

            GameObject godRays = GameObject.Find("GodRays");
            Assert.IsNotNull(godRays, "DeathArena missing volumetric GodRays container.");
            Assert.GreaterOrEqual(godRays.GetComponentsInChildren<SpriteRenderer>(true).Length, 4, "Expected 3 moonlight + 1 exit god-ray shafts.");

            GameObject fgFraming = GameObject.Find("DeathArena_ForegroundFraming");
            Assert.IsNotNull(fgFraming, "DeathArena missing swaying Foreground silhouette framing.");
            Assert.GreaterOrEqual(fgFraming.GetComponentsInChildren<SpriteRenderer>(true).Length, 10);

            BossArenaContactShadow[] shadows = UnityEngine.Object.FindObjectsByType<BossArenaContactShadow>(FindObjectsInactive.Include);
            Assert.AreEqual(2, shadows.Length, "DeathArena must wire grounded contact shadows for Player and Boss Death.");

            Assert.IsNotNull(GameObject.Find("CathedralSoulMotes")?.GetComponent<ParticleSystem>(), "Missing CathedralSoulMotes.");
            GameObject goldenDustGo = GameObject.Find("DAExit_GoldenDust");
            Assert.IsNotNull(goldenDustGo?.GetComponent<ParticleSystem>(), "Missing DAExit_GoldenDust.");
            Material sceneParticle2DMat = AssetDatabase.LoadAssetAtPath<Material>(BossParticle2DMatPath);
            Assert.IsNotNull(sceneParticle2DMat);
            Assert.AreSame(sceneParticle2DMat, goldenDustGo.GetComponent<ParticleSystemRenderer>()?.sharedMaterial,
                "DAExit_GoldenDust must use Mat_BossDeath_Particle2D (URP 2D).");
            int totalAmbientParticles = 0;
            foreach (ParticleSystem ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include))
            {
                if (ps.main.playOnAwake && ps.main.loop)
                {
                    totalAmbientParticles += ps.main.maxParticles;
                }
            }

            Assert.LessOrEqual(totalAmbientParticles, 110, $"Total looping ambient particles ({totalAmbientParticles}) must stay <= 110 budget.");

            Assert.IsNotNull(GameObject.Find("BossCinematicOverlays")?.transform.Find("UltiEdgeVignette"), "Missing UltiEdgeVignette inside BossCinematicOverlays.");
            Assert.IsNotNull(soSceneBoss.FindProperty("_ultiEdgeVignette").objectReferenceValue, "Boss_Death must wire _ultiEdgeVignette.");
            Assert.IsNotNull(soEnc.FindProperty("_ultiEdgeVignette").objectReferenceValue, "BossEncounterController must wire _ultiEdgeVignette.");

            Assert.IsNotNull(retryBtn.GetComponent<BossDeathModalJuice>(), "DefeatScreen RetryButton in DeathArena must carry BossDeathModalJuice.");
            Assert.IsNotNull(defeatScreen.transform.Find("Panel/DialogCard/DividerCrest"), "DefeatScreen DialogCard missing DividerCrest.");
            Assert.IsNotNull(defeatScreen.transform.Find("Panel/DialogCard/TopFinialCrest"), "DefeatScreen DialogCard missing TopFinialCrest.");

            // 11. AGS v4.0 Cinematic Cutscene Wiring (CinematicLetterbox + Hold-to-Skip Pill + DeathDefeatLightningFx + TitleCard clearance)
            BossCinematicLetterboxOverlay letterbox = UnityEngine.Object.FindAnyObjectByType<BossCinematicLetterboxOverlay>(FindObjectsInactive.Include);
            Assert.IsNotNull(letterbox, "DeathArena missing BossCinematicLetterboxOverlay inside BossCinematicOverlays.");
            Assert.IsNotNull(letterbox.TopBar, "CinematicLetterbox missing TopBar.");
            Assert.IsNotNull(letterbox.BottomBar, "CinematicLetterbox missing BottomBar.");
            Assert.IsNotNull(letterbox.SkipPromptGroup, "CinematicLetterbox missing SkipPromptGroup.");
            Assert.IsNotNull(letterbox.SkipFillRect, "CinematicLetterbox missing SkipFillRect.");
            Assert.IsNotNull(letterbox.SkipLabel, "CinematicLetterbox missing SkipLabel.");
            Assert.GreaterOrEqual(letterbox.SkipLabel.fontSize, 16, "SkipLabel fontSize must be >= 16px per style-bible.");
            Assert.AreSame(letterbox, soEnc.FindProperty("_cinematicLetterbox").objectReferenceValue, "BossEncounterController must wire _cinematicLetterbox.");
            Assert.AreSame(letterbox, soSceneBoss.FindProperty("_cinematicLetterbox").objectReferenceValue, "Boss_Death must wire _cinematicLetterbox.");

            RectTransform titleCardRt = GameObject.Find("BossCinematicOverlays")?.transform.Find("BossTitleCard") as RectTransform;
            Assert.IsNotNull(titleCardRt);
            Assert.LessOrEqual(titleCardRt.anchorMax.y, 1f - letterbox.BarHeightFraction - 0.01f,
                "BossTitleCard must clear the top widescreen letterbox bar cleanly.");

            DeathDefeatLightningFx lightningFx = UnityEngine.Object.FindAnyObjectByType<DeathDefeatLightningFx>(FindObjectsInactive.Include);
            Assert.IsNotNull(lightningFx, "DeathArena missing world-space DeathDefeatLightningFx.");
            Assert.IsNotNull(lightningFx.PrimaryBolt, "DeathDefeatLightningFx missing PrimaryBolt LineRenderer.");
            Assert.IsNotNull(lightningFx.OuterGlowBolt, "DeathDefeatLightningFx missing OuterGlowBolt plasma corona LineRenderer.");
            Assert.IsNotNull(lightningFx.BranchLeft, "DeathDefeatLightningFx missing BranchLeft LineRenderer.");
            Assert.IsNotNull(lightningFx.BranchRight, "DeathDefeatLightningFx missing BranchRight LineRenderer.");
            Assert.IsNotNull(lightningFx.BeamGlow, "DeathDefeatLightningFx missing BeamGlow SpriteRenderer.");
            Assert.IsNotNull(lightningFx.ImpactHalo, "DeathDefeatLightningFx missing ImpactHalo SpriteRenderer.");
            Assert.IsNotNull(lightningFx.StrikeLight, "DeathDefeatLightningFx missing StrikeLight Light2D.");
            Assert.IsFalse(lightningFx.PrimaryBolt.enabled, "DeathDefeatLightningFx must start disabled.");
            Assert.AreSame(lightningFx, soEnc.FindProperty("_defeatLightningFx").objectReferenceValue, "BossEncounterController must wire _defeatLightningFx.");
            Assert.AreSame(lightningFx, soSceneBoss.FindProperty("_defeatLightningFx").objectReferenceValue, "Boss_Death must wire _defeatLightningFx.");
        }

        [Test]
        public void BossWinJingleSfx_IsNotDoublePlayedWhenDeathDefeatStateAlreadyEmittedIt()
        {
            GameObject root = new GameObject("__WinJingleDedupTest");
            _tempObjects.Add(root);

            BossDeathPlayerTestHarness player = BossDeathPlayerTestHarness.Create(root.transform, new Vector2(-5f, 0f));
            BossDeathPlayerTestHarness.InvokePrivateMethod(player.Controller, "Start");

            BossDeathData data = ScriptableObject.CreateInstance<BossDeathData>();
            _tempObjects.Add(data);
            AudioClip winClip = AudioClip.Create("TestWinJingle", 1024, 1, 44100, false);
            _tempObjects.Add(winClip);
            data.Audio.SetEditorClips(
                interphaseScreamSfx: null,
                sickleSpawnSfx: null,
                sickleBreakSfx: null,
                bossDieSfx: null,
                arenaWallCloseSfx: null,
                chainLoopSfx: null,
                chainGrabSfx: null,
                dieIntroSfx: null,
                dieLoopSfx: null,
                bossIntroSfx: null,
                chainHookSfx: null,
                bossWinJingleSfx: winClip,
                arenaIntroMusic: null,
                arenaLoopMusic: null,
                arenaAmbienceMusic: null);

            GameObject bossGo = new GameObject("Boss");
            bossGo.transform.SetParent(root.transform, false);
            AudioSource bossAudio = bossGo.AddComponent<AudioSource>();
            DeathBossController boss = bossGo.AddComponent<DeathBossController>();
            boss.AutoStepInUnityLifecycle = false;
            BossDeathPlayerTestHarness.SetPrivateField(boss, "_sfxSource", bossAudio);
            boss.InitializeForTests(data, bounds: null, player: player.Controller);
            boss.DefeatState.WaitUnscaled = (_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return BossUnscaledWait.Completed();
            };

            GameObject encounterGo = new GameObject("Encounter");
            encounterGo.transform.SetParent(root.transform, false);
            AudioSource encAudio = encounterGo.AddComponent<AudioSource>();
            BossEncounterController encounter = encounterGo.AddComponent<BossEncounterController>();
            encounter.Configure(
                runSession: null,
                player: player.Controller,
                bounds: null,
                data: data,
                playerInput: player.Input,
                sfxSource: encAudio);
            encounter.SetPhases(new IBossPhase[] { boss });
            encounter.StartEncounter();

            // Unskipped lethal defeat -> DeathDefeatState emits BossWinJingleSfx at Beat 7, BossEncounterController skips duplicate.
            Assert.IsTrue(boss.Health.TakeDamage(new DamageInfo(99999, 1, 0f, 0f, true, player.PlayerGo)));
            Assert.IsTrue(boss.DefeatState.PlayedWinJingle,
                "Unskipped DeathDefeatState with active AudioSource must play BossWinJingleSfx.");
            Assert.IsFalse(encounter.LastVictoryJinglePlayedByController,
                "BossEncounterController must NOT play BossWinJingleSfx a second time when DeathDefeatState already played it.");
        }

        private static void AssertZeroMissingScriptsRecursive(GameObject root, string label)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                Assert.AreEqual(0, missing, $"Found {missing} missing script(s) on '{label}/{t.name}'.");
            }
        }

        private static void AssertZeroMissingScriptsInScene(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                AssertZeroMissingScriptsRecursive(roots[i], scene.path);
            }
        }

        [Test]
        public void BossDeathPhase2AudioClips_All30HavePreloadAndValidWebGlLoadTypes()
        {
            string phase2AudioRoot = AudioRoot + "/Phase2";
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { phase2AudioRoot });
            Assert.AreEqual(30, guids.Length, "Expected exactly 30 BossDeath Phase 2 audio clips under Features/BossDeath/Audio/Phase2.");

            var shortP2Sfx = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "sfx_boss2_plunge_warn_01.wav",
                "sfx_boss2_plunge_slam_01.wav",
                "sfx_boss2_shockwave_crawl_01.wav",
                "sfx_boss2_lightning_warn_01.wav",
                "sfx_boss2_lightning_strike_01.wav",
                "sfx_boss2_lightning_strike_02.wav",
                "sfx_boss2_blink_charge_01.wav",
                "sfx_boss2_blink_slash_01.wav",
                "sfx_boss2_crossrend_cast_01.wav",
                "sfx_boss2_shard_shatter_01.wav",
                "sfx_boss2_interrupt_stagger_01.wav",
                "sfx_boss2_door_slam_01.wav",
                "sfx_boss2_crown_drop_01.wav"
            };
            var streamP2Loops = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "mus_boss2_eclipse_loop_01.ogg",
                "mus_boss2_overdrive_stem_01.ogg",
                "amb_boss2_eclipse_storm_01.ogg"
            };

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                string fileName = Path.GetFileName(path);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                Assert.IsNotNull(importer, $"Missing AudioImporter for '{path}'.");

                AudioImporterSampleSettings defaults = importer.defaultSampleSettings;
                Assert.IsTrue(defaults.preloadAudioData, $"preloadAudioData must be true on Phase 2 clip '{fileName}'.");

                if (streamP2Loops.Contains(fileName))
                {
                    Assert.IsTrue(importer.ContainsSampleSettingsOverride("Standalone"),
                        $"Phase 2 stream loop '{fileName}' must define a Standalone Streaming override.");
                    AudioImporterSampleSettings standalone = importer.GetOverrideSampleSettings("Standalone");
                    Assert.AreEqual(AudioClipLoadType.Streaming, standalone.loadType,
                        $"Phase 2 music/ambience loop '{fileName}' must use Streaming on Standalone.");
                    Assert.IsTrue(standalone.preloadAudioData);

                    AudioImporterSampleSettings webgl = importer.GetOverrideSampleSettings("WebGL");
                    Assert.AreEqual(AudioClipLoadType.CompressedInMemory, webgl.loadType,
                        $"Phase 2 loop '{fileName}' WebGL loadType must be CompressedInMemory.");
                    Assert.IsTrue(webgl.preloadAudioData);
                }
                else if (shortP2Sfx.Contains(fileName))
                {
                    Assert.IsFalse(importer.loadInBackground, $"Short Phase 2 combat SFX '{fileName}' must set loadInBackground = false.");
                    Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, defaults.loadType,
                        $"Short Phase 2 combat SFX '{fileName}' must use DecompressOnLoad.");
                    Assert.IsTrue(
                        defaults.compressionFormat == AudioCompressionFormat.PCM ||
                        defaults.compressionFormat == AudioCompressionFormat.ADPCM,
                        $"Short Phase 2 combat SFX '{fileName}' must use PCM or ADPCM, got {defaults.compressionFormat}.");
                }
                else
                {
                    Assert.IsFalse(importer.loadInBackground, $"Medium Phase 2 clip '{fileName}' must set loadInBackground = false.");
                    Assert.AreEqual(AudioClipLoadType.CompressedInMemory, defaults.loadType,
                        $"Medium Phase 2 clip '{fileName}' must use CompressedInMemory.");
                    Assert.AreEqual(AudioCompressionFormat.Vorbis, defaults.compressionFormat,
                        $"Medium Phase 2 clip '{fileName}' must use Vorbis compression.");
                }
            }
        }

        [Test]
        public void BossDeathPhase2DataAndPrefabs_AllSixExist_WithValidMaterialsAnimStatesAndNoMissingScripts()
        {
            const string phase2DataPath = "Assets/_Project/Features/BossDeath/Data/BossDeathPhase2Data.asset";
            const string phase2ControllerPath = "Assets/_Project/Features/BossDeath/Animations/Phase2/BossDeathP2.controller";
            const string phase2AtlasPath = "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Atlas_BossDeath_Phase2.spriteatlasv2";
            const string phase2ArtRoot = "Assets/_Project/Art/Characters/Bosses/Death/Phase2";

            BossDeathPhase2Data p2Data = AssetDatabase.LoadAssetAtPath<BossDeathPhase2Data>(phase2DataPath);
            Assert.IsNotNull(p2Data, $"Missing BossDeathPhase2Data asset at '{phase2DataPath}'.");

            // 1. Verify all 30 audio slots non-null
            BossDeathPhase2Data.Phase2AudioBlock audio = p2Data.Audio;
            Assert.IsNotNull(audio.EclipseIntroMusic);
            Assert.IsNotNull(audio.EclipseLoopMusic);
            Assert.IsNotNull(audio.OverdriveStemMusic);
            Assert.IsNotNull(audio.EclipseStormAmbience);
            Assert.IsNotNull(audio.AmbushMockVo);
            Assert.IsNotNull(audio.AwakeningRoarVo);
            Assert.IsNotNull(audio.OverdriveScreamVo);
            Assert.IsNotNull(audio.FinalDeathVo);
            Assert.IsNotNull(audio.FalseVictoryTremorSfx);
            Assert.IsNotNull(audio.DoorSlamSfx);
            Assert.IsNotNull(audio.CorpseLevitateSfx);
            Assert.IsNotNull(audio.HeartbeatRiserSfx);
            Assert.IsNotNull(audio.EclipseDropSfx);
            Assert.IsNotNull(audio.OverdriveShiftSfx);
            Assert.IsNotNull(audio.EclipseShatterSfx);
            Assert.IsNotNull(audio.CrownDropSfx);
            Assert.IsNotNull(audio.TrueVictorySfx);
            Assert.IsNotNull(audio.PlungeWarnSfx);
            Assert.IsNotNull(audio.PlungeSlamSfx);
            Assert.IsNotNull(audio.ShockwaveCrawlSfx);
            Assert.IsNotNull(audio.LightningWarnSfx);
            Assert.IsNotNull(audio.LightningStrikeSfxA);
            Assert.IsNotNull(audio.LightningStrikeSfxB);
            Assert.IsNotNull(audio.BlinkChargeSfx);
            Assert.IsNotNull(audio.BlinkSlashSfx);
            Assert.IsNotNull(audio.CrossRendCastSfx);
            Assert.IsNotNull(audio.ShardShatterSfx);
            Assert.IsNotNull(audio.SupernovaChargeSfx);
            Assert.IsNotNull(audio.SupernovaReleaseSfx);
            Assert.IsNotNull(audio.InterruptStaggerSfx);

            // 2. Verify all 8 Phase 2 materials, Data/Pal_BossDeathP2_LUT.png binding, 8 VFX definitions & 6 skills
            BossDeathPhase2Data.Phase2VfxBlock vfxBlock = p2Data.Vfx;
            Assert.IsNotNull(vfxBlock.DissolveLitMaterial);
            Assert.AreEqual("DeadCells/BossMetamorphosisDissolve2D", vfxBlock.DissolveLitMaterial.shader.name);
            Assert.IsNotNull(vfxBlock.LightningArcMaterial);
            Assert.AreEqual("DeadCells/StormLightningArc2D", vfxBlock.LightningArcMaterial.shader.name);
            Assert.IsNotNull(vfxBlock.AdditiveMaterial);
            Assert.AreEqual("DeadCells/EmissiveHdr2D", vfxBlock.AdditiveMaterial.shader.name);
            Assert.IsNotNull(vfxBlock.ShardsLutMaterial);
            Assert.AreEqual("DeadCells/PaletteSwapLit2D", vfxBlock.ShardsLutMaterial.shader.name);
            Texture lutTex = vfxBlock.ShardsLutMaterial.GetTexture("_PaletteTex");
            Assert.IsNotNull(lutTex, "Mat_BossDeathP2_ShardsLut2D must bind Pal_BossDeathP2_LUT.png.");
            Assert.AreEqual(
                "Assets/_Project/Features/BossDeath/Data/Pal_BossDeathP2_LUT.png",
                AssetDatabase.GetAssetPath(lutTex),
                "Mat_BossDeathP2_ShardsLut2D must bind Data/Pal_BossDeathP2_LUT.png.");
            Assert.IsNotNull(vfxBlock.FxAlphaMaterial);
            Assert.AreEqual("DeadCells/BossDeathFxAlpha2D", vfxBlock.FxAlphaMaterial.shader.name);
            Assert.IsNotNull(vfxBlock.DarkBackingMaterial);
            Assert.AreEqual("DeadCells/EmissiveHdr2D", vfxBlock.DarkBackingMaterial.shader.name);
            Assert.IsNotNull(vfxBlock.DashedRailMaterial);
            Assert.AreEqual("DeadCells/EmissiveHdr2D", vfxBlock.DashedRailMaterial.shader.name);
            Assert.IsNotNull(vfxBlock.CrownDissolveMaterial);
            Assert.AreEqual("DeadCells/BossMetamorphosisDissolve2D", vfxBlock.CrownDissolveMaterial.shader.name);

            VfxDefinition[] p2Vfx =
            {
                vfxBlock.LightningSparksVfx,
                vfxBlock.DissolveAshVfx,
                vfxBlock.TrueShatterVfx,
                vfxBlock.SlashesVfx,
                vfxBlock.TelegraphsVfx,
                vfxBlock.DiveSlamVfx,
                vfxBlock.CrossSlashVfx,
                vfxBlock.OverdriveWaveVfx
            };
            for (int i = 0; i < p2Vfx.Length; i++)
            {
                Assert.IsNotNull(p2Vfx[i], $"Phase 2 VFX index {i} must not be null.");
                Assert.IsNotNull(p2Vfx[i].Frames);
                Assert.Greater(p2Vfx[i].Frames.Length, 0);
                Assert.IsNotNull(p2Vfx[i].MaterialOverride, $"Phase 2 VFX '{p2Vfx[i].name}' must bind MaterialOverride.");
            }

            foreach (DeathPhase2SkillId id in (DeathPhase2SkillId[])Enum.GetValues(typeof(DeathPhase2SkillId)))
            {
                BossDeathPhase2Data.Phase2SkillConfig skill = p2Data.GetSkill(id);
                Assert.IsNotNull(skill);
                Assert.IsNotNull(skill.SfxWarn, $"Skill {id} missing SfxWarn.");
                Assert.IsNotNull(skill.SfxRelease, $"Skill {id} missing SfxRelease.");
                Assert.IsNotNull(skill.SfxHit, $"Skill {id} missing SfxHit.");
                Assert.IsNotNull(skill.TelegraphVfx, $"Skill {id} missing TelegraphVfx.");
                Assert.IsNotNull(skill.ExecuteVfx, $"Skill {id} missing ExecuteVfx.");
            }

            // 3. Verify all 24 animation states in BossDeathP2.controller (synced with tools/phase2_sprite_manifest.json)
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(phase2ControllerPath);
            Assert.IsNotNull(controller, $"Missing AnimatorController at '{phase2ControllerPath}'.");
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            Assert.IsNotNull(sm.defaultState);
            Assert.AreEqual("p2_idle", sm.defaultState.name);
            var stateNames = new HashSet<string>(sm.states.Select(s => s.state.name), StringComparer.Ordinal);
            string[] requiredStates =
            {
                "p2_idle", "p2_walk", "p2_walkBack", "p2_awaken", "p2_overdrive_scream",
                "p2_ult_conduct", "p2_ult_overheat", "p2_stun", "p2_true_defeat",
                "p2_dive_load", "p2_dive_charge", "p2_dive",
                "p2_spire_load", "p2_spire_charge", "p2_spire",
                "p2_blink_load", "p2_blink_charge", "p2_blink_reap",
                "p2_cross_load", "p2_cross_charge", "p2_cross_rend",
                "p2_lance_load", "p2_lance_charge", "p2_lance_strike"
            };
            foreach (string stateName in requiredStates)
            {
                Assert.IsTrue(stateNames.Contains(stateName), $"BossDeathP2.controller missing state '{stateName}'.");
                ChildAnimatorState child = sm.states.First(s => s.state.name == stateName);
                Assert.IsNotNull(child.state.motion, $"State '{stateName}' missing AnimationClip motion.");
            }

            // 4. Verify Atlas_BossDeath_Phase2.spriteatlasv2 packs ONLY hero frames/props/UI and NEVER un-atlased Vfx/ or linear LUT shards
            Assert.IsTrue(File.Exists(phase2AtlasPath), $"Missing SpriteAtlasV2 at '{phase2AtlasPath}'.");
            SpriteAtlasAsset atlasAsset = SpriteAtlasAsset.Load(phase2AtlasPath);
            Assert.IsNotNull(atlasAsset);
            string atlasYaml = File.ReadAllText(phase2AtlasPath);

            string shardsGuid = AssetDatabase.AssetPathToGUID($"{phase2ArtRoot}/spr_bossdeath_p2_shards_01.png");
            Assert.IsFalse(string.IsNullOrEmpty(shardsGuid), "Missing spr_bossdeath_p2_shards_01.png GUID.");
            StringAssert.DoesNotContain(shardsGuid, atlasYaml,
                "Atlas_BossDeath_Phase2 must NOT pack linear LUT sheet 'spr_bossdeath_p2_shards_01.png'.");

            string vfxFolderGuid = AssetDatabase.AssetPathToGUID($"{phase2ArtRoot}/Vfx");
            if (!string.IsNullOrEmpty(vfxFolderGuid))
            {
                StringAssert.DoesNotContain(vfxFolderGuid, atlasYaml,
                    "Atlas_BossDeath_Phase2 must NOT pack un-atlased BossDeathFxAlpha2D Vfx/ folder.");
            }

            string[] vfxAssetGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { $"{phase2ArtRoot}/Vfx" });
            for (int i = 0; i < vfxAssetGuids.Length; i++)
            {
                StringAssert.DoesNotContain(vfxAssetGuids[i], atlasYaml,
                    $"Atlas_BossDeath_Phase2 must NOT pack un-atlased Vfx texture '{AssetDatabase.GUIDToAssetPath(vfxAssetGuids[i])}'.");
            }

            string atlasMeta = File.ReadAllText(phase2AtlasPath + ".meta");
            StringAssert.Contains("filterMode: 0", atlasMeta, "Atlas_BossDeath_Phase2.spriteatlasv2 must use Point filtering.");
            StringAssert.Contains("enableRotation: 0", atlasMeta, "Atlas_BossDeath_Phase2.spriteatlasv2 must disable sprite rotation.");

            // 5. Verify all 6 Phase 2 prefabs
            string[] requiredPhase2Prefabs =
            {
                "Boss_Death_Phase2.prefab",
                "DeathP2_StormShard.prefab",
                "DeathP2_LightningPillar.prefab",
                "DeathP2_EclipseBlade.prefab",
                "DeathP2_Afterimage.prefab",
                "DeathP2_SafeRing.prefab"
            };
            foreach (string prefabName in requiredPhase2Prefabs)
            {
                string path = $"{PrefabsRoot}/{prefabName}";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Missing Phase 2 prefab '{path}'.");
                AssertZeroMissingScriptsRecursive(prefab, path);

                foreach (Light2D light in prefab.GetComponentsInChildren<Light2D>(true))
                {
                    var soLight = new SerializedObject(light);
                    SerializedProperty shadowsProp = soLight.FindProperty("m_ShadowsEnabled");
                    Assert.IsNotNull(shadowsProp);
                    Assert.IsFalse(shadowsProp.boolValue, $"Light2D '{light.name}' on '{prefabName}' must disable m_ShadowsEnabled.");
                }

                foreach (AudioSource src in prefab.GetComponentsInChildren<AudioSource>(true))
                {
                    Assert.AreEqual(0f, src.spatialBlend, 1e-4f, $"{prefabName}/{src.name} must be 2D.");
                    Assert.IsNotNull(src.outputAudioMixerGroup, $"{prefabName}/{src.name} must route through MasterAudioMixer.");
                }
            }

            GameObject bossP2Prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsRoot}/Boss_Death_Phase2.prefab");
            ParticleSystem embers = bossP2Prefab.transform.Find("CloakEmbers")?.GetComponent<ParticleSystem>();
            Assert.IsNotNull(embers, "Boss_Death_Phase2.prefab missing CloakEmbers ParticleSystem.");
            Assert.LessOrEqual(embers.main.maxParticles, 22, "CloakEmbers maxParticles must stay <= 22 (total scene particles <= 96).");

            AudioSource p2Sfx = bossP2Prefab.transform.Find("SfxSource")?.GetComponent<AudioSource>();
            AudioSource p2Vo = bossP2Prefab.transform.Find("VoSource")?.GetComponent<AudioSource>();
            Assert.IsNotNull(p2Sfx);
            Assert.IsNotNull(p2Vo);
            Assert.AreEqual(AudioSettingsService.GroupSfxGameplay, p2Sfx.outputAudioMixerGroup.name);
            Assert.AreEqual(AudioSettingsService.GroupVo, p2Vo.outputAudioMixerGroup.name);
        }

        [Test]
        public void DeathArenaScene_WiresPhase2EncounterAmbushVoOverdriveHudAndPsoPrewarm()
        {
            Scene scene = EditorSceneManager.OpenScene(RunSession.ThirdStagePath, OpenSceneMode.Single);
            AssertZeroMissingScriptsInScene(scene);

            BossEncounterController encounter = UnityEngine.Object.FindAnyObjectByType<BossEncounterController>(FindObjectsInactive.Include);
            Assert.IsNotNull(encounter);
            var soEnc = new SerializedObject(encounter);
            SerializedProperty phasesProp = soEnc.FindProperty("_phaseBehaviours");
            Assert.AreEqual(2, phasesProp.arraySize, "BossEncounterController._phaseBehaviours must wire [Phase1, Phase2].");
            Assert.IsInstanceOf<DeathBossController>(phasesProp.GetArrayElementAtIndex(0).objectReferenceValue);
            Assert.IsInstanceOf<DeathPhase2Controller>(phasesProp.GetArrayElementAtIndex(1).objectReferenceValue);
            Assert.AreEqual((int)EncounterPhaseHandoffMode.FakeVictoryExitAmbush, soEnc.FindProperty("_phaseHandoffMode").intValue);

            BoxCollider2D ambushCol = soEnc.FindProperty("_phase2AmbushTrigger").objectReferenceValue as BoxCollider2D;
            Assert.IsNotNull(ambushCol, "Missing _phase2AmbushTrigger on BossEncounterController.");
            Assert.AreEqual(11.25f, ambushCol.transform.position.x, 1e-3f);
            Assert.AreEqual(7.50f, ambushCol.transform.position.y, 1e-3f);
            Assert.AreEqual(2.50f, ambushCol.size.x, 1e-3f);
            Assert.AreEqual(15.00f, ambushCol.size.y, 1e-3f);
            Assert.IsTrue(ambushCol.isTrigger);
            Assert.IsFalse(ambushCol.enabled, "Phase2AmbushTrigger must start disabled until Phase 1 defeat.");

            AudioSource voSource = soEnc.FindProperty("_voSource").objectReferenceValue as AudioSource;
            AudioSource overdriveSource = soEnc.FindProperty("_musicOverdriveSource").objectReferenceValue as AudioSource;
            Assert.IsNotNull(voSource);
            Assert.IsNotNull(overdriveSource);
            Assert.AreEqual(AudioSettingsService.GroupVo, voSource.outputAudioMixerGroup?.name);
            Assert.AreEqual(AudioSettingsService.GroupMusic, overdriveSource.outputAudioMixerGroup?.name);
            Assert.IsNotNull(soEnc.FindProperty("_skyRig").objectReferenceValue as DeathArenaSkyRig);
            Assert.IsNotNull(soEnc.FindProperty("_phase2Data").objectReferenceValue as BossDeathPhase2Data);
            Assert.IsNotNull(soEnc.FindProperty("_vitalityRemnantRoot").objectReferenceValue as Transform,
                "DeathArena BossEncounterController must wire _vitalityRemnantRoot.");
            Assert.IsNotNull(soEnc.FindProperty("_vitalityRemnantRenderer").objectReferenceValue as SpriteRenderer,
                "DeathArena BossEncounterController must wire _vitalityRemnantRenderer.");
            Assert.IsNotNull(soEnc.FindProperty("_vitalityRemnantCollider").objectReferenceValue as CircleCollider2D,
                "DeathArena BossEncounterController must wire _vitalityRemnantCollider.");

            DeathPhase2Controller phase2Ctrl = phasesProp.GetArrayElementAtIndex(1).objectReferenceValue as DeathPhase2Controller;
            Assert.IsNotNull(phase2Ctrl);
            Assert.IsFalse(phase2Ctrl.gameObject.activeSelf, "Boss_Death_Phase2 must start inactive before Sequence E awakening.");

            var soP2 = new SerializedObject(phase2Ctrl);
            Assert.IsNotNull(soP2.FindProperty("_bounds").objectReferenceValue);
            Assert.IsNotNull(soP2.FindProperty("_player").objectReferenceValue);
            Assert.IsNotNull(soP2.FindProperty("_vfx").objectReferenceValue);
            Assert.IsNotNull(soP2.FindProperty("_cameraFollow").objectReferenceValue);
            Assert.IsNotNull(soP2.FindProperty("_skyRig").objectReferenceValue);
            Assert.IsNotNull(soP2.FindProperty("_contactShadow").objectReferenceValue);
            Assert.IsNotNull(soP2.FindProperty("_bossDoor").objectReferenceValue);

            BossArenaContactShadow bossShadow = GameObject.Find("BossContactShadow")?.GetComponent<BossArenaContactShadow>();
            Assert.IsNotNull(bossShadow);
            Assert.AreEqual(phase2Ctrl, new SerializedObject(bossShadow).FindProperty("_phase2StageSource").objectReferenceValue);

            PlayerFlaskHud flaskHud = UnityEngine.Object.FindAnyObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            Assert.IsNotNull(flaskHud, "PlayerHUD in DeathArena must contain PlayerFlaskHud.");
            Assert.IsNotNull(new SerializedObject(flaskHud).FindProperty("_player").objectReferenceValue);
            Font bannedLegacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (Text text in flaskHud.GetComponentsInChildren<Text>(true))
            {
                Assert.IsNotNull(text.font);
                Assert.AreNotSame(bannedLegacy, text.font);
                Assert.GreaterOrEqual(text.fontSize, 16);
            }

            // Verify both Phase 2 shaders in PrewarmShaders.shadervariants and GraphicsSettings.m_AlwaysIncludedShaders
            ShaderVariantCollection svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>("Assets/_Project/Settings/PrewarmShaders.shadervariants");
            Assert.IsNotNull(svc);
            string svcText = File.ReadAllText("Assets/_Project/Settings/PrewarmShaders.shadervariants");
            Shader dissolveShader = Shader.Find("DeadCells/BossMetamorphosisDissolve2D");
            Shader lightningShader = Shader.Find("DeadCells/StormLightningArc2D");
            Assert.IsNotNull(dissolveShader);
            Assert.IsNotNull(lightningShader);
            StringAssert.Contains(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(dissolveShader)), svcText);
            StringAssert.Contains(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(lightningShader)), svcText);

            UnityEngine.Object[] gfxAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            Assert.IsNotNull(gfxAssets);
            Assert.Greater(gfxAssets.Length, 0);
            var alwaysProp = new SerializedObject(gfxAssets[0]).FindProperty("m_AlwaysIncludedShaders");
            var includedShaders = new HashSet<UnityEngine.Object>();
            for (int i = 0; i < alwaysProp.arraySize; i++)
            {
                includedShaders.Add(alwaysProp.GetArrayElementAtIndex(i).objectReferenceValue);
            }
            Assert.IsTrue(includedShaders.Contains(dissolveShader), "GraphicsSettings.m_AlwaysIncludedShaders missing DeadCells/BossMetamorphosisDissolve2D.");
            Assert.IsTrue(includedShaders.Contains(lightningShader), "GraphicsSettings.m_AlwaysIncludedShaders missing DeadCells/StormLightningArc2D.");

            Shader fxAlphaShader = Shader.Find("DeadCells/BossDeathFxAlpha2D");
            Assert.IsNotNull(fxAlphaShader);
            Assert.IsTrue(includedShaders.Contains(fxAlphaShader), "GraphicsSettings.m_AlwaysIncludedShaders missing DeadCells/BossDeathFxAlpha2D.");

            // Verify all 6 Phase 1 FxGhost parallax layers are wired into DeathArenaSkyRig._phase1BurstFxRoots
            DeathArenaSkyRig skyRig = UnityEngine.Object.FindAnyObjectByType<DeathArenaSkyRig>(FindObjectsInactive.Include);
            Assert.IsNotNull(skyRig);
            SerializedProperty burstRoots = new SerializedObject(skyRig).FindProperty("_phase1BurstFxRoots");
            Assert.IsNotNull(burstRoots);
            Assert.AreEqual(6, burstRoots.arraySize, "DeathArenaSkyRig._phase1BurstFxRoots must wire all 6 Phase 1 FxGhost parallax layers.");
            var wiredBurstNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < burstRoots.arraySize; i++)
            {
                GameObject go = burstRoots.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                Assert.IsNotNull(go, $"Null entry at _phase1BurstFxRoots[{i}].");
                wiredBurstNames.Add(go.name);
            }

            foreach (string requiredFx in new[] { "DeathArena_fogFX", "DeathArena_spectreFX", "DeathArena_glowFX", "DeathArena_ghostFX", "DeathArena_phantomFX", "DeathArena_spectreLoopFX" })
            {
                Assert.IsTrue(wiredBurstNames.Contains(requiredFx), $"DeathArenaSkyRig._phase1BurstFxRoots missing '{requiredFx}'.");
            }
        }

        [Test]
        public void V4OstStems_Exact150BpmSampleCountsStereoAndIntroInMemoryContract()
        {
            string phase2AudioRoot = AudioRoot + "/Phase2";
            AudioClip intro = AssetDatabase.LoadAssetAtPath<AudioClip>($"{phase2AudioRoot}/mus_boss2_eclipse_intro_01.ogg");
            AudioClip loop = AssetDatabase.LoadAssetAtPath<AudioClip>($"{phase2AudioRoot}/mus_boss2_eclipse_loop_01.ogg");
            AudioClip overdrive = AssetDatabase.LoadAssetAtPath<AudioClip>($"{phase2AudioRoot}/mus_boss2_overdrive_stem_01.ogg");

            Assert.IsNotNull(intro, "Missing V5 OST intro stem.");
            Assert.IsNotNull(loop, "Missing V5 OST loop stem.");
            Assert.IsNotNull(overdrive, "Missing V5 OST overdrive stem.");

            // V5 150.000 BPM @ 44100 Hz: 2 bars = 141,120 samples (3.200s); 48 bars = 3,386,880 samples (76.800s)
            Assert.AreEqual(44100, intro.frequency, "V5 OST intro must be 44.1 kHz.");
            Assert.AreEqual(44100, loop.frequency, "V5 OST loop must be 44.1 kHz.");
            Assert.AreEqual(44100, overdrive.frequency, "V5 OST overdrive stem must be 44.1 kHz.");
            Assert.AreEqual(2, intro.channels, "V5 OST intro must be stereo.");
            Assert.AreEqual(2, loop.channels, "V5 OST loop must be stereo.");
            Assert.AreEqual(2, overdrive.channels, "V5 OST overdrive stem must be stereo.");
            Assert.AreEqual(141120, intro.samples, "V5 OST intro must be exact 2 bars (141,120 samples / 3.200s).");
            Assert.AreEqual(3386880, loop.samples, "V5 OST loop must be exact 48 bars (3,386,880 samples / 76.800s).");
            Assert.AreEqual(3386880, overdrive.samples, "V5 OST overdrive must be exact 48 bars (3,386,880 samples / 76.800s).");
            Assert.AreEqual(loop.samples, overdrive.samples, "Loop and Overdrive stem sample counts must match identically for DSP phase lock.");

            // Intro (3.200s) must stay CompressedInMemory + loadInBackground=false to prevent Beat E4 DSP underrun
            var introImporter = AssetImporter.GetAtPath($"{phase2AudioRoot}/mus_boss2_eclipse_intro_01.ogg") as AudioImporter;
            Assert.IsNotNull(introImporter);
            Assert.IsFalse(introImporter.loadInBackground, "mus_boss2_eclipse_intro_01.ogg must NOT load in background.");
            Assert.AreEqual(AudioClipLoadType.CompressedInMemory, introImporter.defaultSampleSettings.loadType,
                "mus_boss2_eclipse_intro_01.ogg must stay CompressedInMemory for zero-latency DSP PlayScheduled.");

            // Preview showcase files must NEVER be imported into Assets/
            Assert.IsFalse(File.Exists(Path.Combine(phase2AudioRoot, "boss2_full_ost_preview.wav")));
            Assert.IsFalse(File.Exists(Path.Combine(phase2AudioRoot, "boss2_full_ost_preview.ogg")));
        }

        [Test]
        public void PlayerHudPrefab_AndStage2MainLevel_WireFlaskHudWithoutBannedFonts()
        {
            const string playerHudPath = "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab";
            GameObject hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(playerHudPath);
            Assert.IsNotNull(hudPrefab, $"Missing PlayerHUD.prefab at '{playerHudPath}'.");

            PlayerFlaskHud prefabFlaskHud = hudPrefab.GetComponentInChildren<PlayerFlaskHud>(true);
            Assert.IsNotNull(prefabFlaskHud, "PlayerHUD.prefab must contain PlayerFlaskHud.");
            var soPrefab = new SerializedObject(prefabFlaskHud);
            Assert.AreEqual(4, soPrefab.FindProperty("_flaskSlotImages").arraySize, "PlayerFlaskHud must wire 4 flask slot images.");
            Assert.AreEqual(4, soPrefab.FindProperty("_flaskLiquidImages").arraySize, "PlayerFlaskHud must wire 4 flask liquid images.");
            Assert.IsNotNull(soPrefab.FindProperty("_countText").objectReferenceValue);
            Assert.IsNotNull(soPrefab.FindProperty("_keycapText").objectReferenceValue);
            Assert.IsNotNull(soPrefab.FindProperty("_feedbackText").objectReferenceValue);

            Scene stage2Scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Main_Level.unity", OpenSceneMode.Single);
            Assert.IsTrue(stage2Scene.IsValid());
            PlayerFlaskHud stage2FlaskHud = UnityEngine.Object.FindAnyObjectByType<PlayerFlaskHud>(FindObjectsInactive.Include);
            Assert.IsNotNull(stage2FlaskHud, "Main_Level.unity (Stage 2) must contain PlayerFlaskHud via PlayerHUD.");

            Font bannedLegacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach (Text text in stage2FlaskHud.GetComponentsInChildren<Text>(true))
            {
                Assert.IsNotNull(text.font);
                Assert.AreNotSame(bannedLegacy, text.font, "Stage 2 PlayerFlaskHud must never use LegacyRuntime.ttf.");
                Assert.GreaterOrEqual(text.fontSize, 16);
            }
        }
    }
}
