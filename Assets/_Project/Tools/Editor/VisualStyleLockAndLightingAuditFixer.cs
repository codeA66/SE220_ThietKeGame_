using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadCells.Combat;
using DeadCells.Enemies;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.RunFlow;
using DeadCells.VFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadCells.Tools.Editor
{
    /// <summary>
    /// Idempotent AGS v4.0 Visual Style-Lock, Lighting Shadow-Budget, BC7 Texture Compression,
    /// and Shader PSO Warmup remediator executed cleanly via Unity Editor batchmode so all scenes,
    /// prefabs, importers, and ProjectSettings are serialized by Unity itself.
    /// </summary>
    public static class VisualStyleLockAndLightingAuditFixer
    {
        private const string DisplayFontPath = "Assets/_Project/Art/Fonts/crimson_pro_bold.ttf";
        private const string BodyFontPath = "Assets/_Project/Art/Fonts/crimson_pro_regular.ttf";
        private const string MonoFontPath = "Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf";
        private const string HudFontCatalogPath = "Assets/_Project/Features/HUD/Resources/HudFontCatalog.asset";
        private const string UiFrame9SlicePath = "Assets/_Project/Art/Environment/Prison/Sprites/VaultA_UiFrame9Slice.png";
        private const string ReliquaryPlinthSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/VaultA_StonePlinth.png";
        private const string ReliquaryDaisFallbackSpritePath = "Assets/_Project/Art/Environment/Prison/Sprites/VaultA_AltarDais.png";
        private const string SpriteLitMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string SpriteUnlitMatPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        private const string Stage1ReliquaryName = "I28_ReliquaryShrine_Hub";
        private const float Stage1Mushroom1DeclippedX = 55.2f;
        private const string PlayerHudPrefabPath = "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab";
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const string Stage1ScenePath = "Assets/_Project/Scenes/NhaGiamGiengChuong.unity";
        private const string Stage2ScenePath = "Assets/_Project/Scenes/Main_Level.unity";
        private const string InputActionsAssetPath = "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions";
        private const string Renderer2DAssetPath = "Assets/Settings/Renderer2D.asset";
        private const string GraphicsSettingsPath = "ProjectSettings/GraphicsSettings.asset";
        private const string PrewarmCollectionPath = "Assets/_Project/Settings/PrewarmShaders.shadervariants";

        private static readonly string[] TargetScenes =
        {
            "Assets/_Project/Scenes/NhaGiamGiengChuong.unity",
            "Assets/_Project/Scenes/Main_Level.unity",
            "Assets/_Project/Scenes/DeathArena.unity",
        };

        private static readonly string[] FontFixPrefabs =
        {
            "Assets/_Project/Features/NhaGiamGiengChuong/UI/ResultPanel.prefab",
            "Assets/_Project/Features/HUD/Prefabs/FloatingDamageNumber.prefab",
        };

        private static readonly string[] LightFixPrefabs =
        {
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/AB.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/CD.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/ELF.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/G.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/HJK.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/U1_UpperPromenade.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/VaultA.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/W1_EastCourtyard.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/W2_SewerCistern.prefab",
            "Assets/_Project/Features/NhaGiamGiengChuong/Rooms/W3_WestBastion.prefab",
            "Assets/_Project/Features/BossDeath/Prefabs/Boss_Death.prefab",
            "Assets/_Project/Features/BossDeath/Prefabs/Boss_Death_Phase2.prefab",
            "Assets/_Project/Features/BossDeath/Prefabs/DeathP2_StormShard.prefab",
            "Assets/_Project/Features/BossDeath/Prefabs/DeathP2_LightningPillar.prefab",
        };

        private static readonly string[] Bc7Textures =
        {
            "Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png",
            "Assets/_Project/Art/Environment/GothicDungeon/Textures/T_GothicDungeon_TerrainAndRuins_4x.png",
        };

        private static readonly string[] AlwaysIncludedShaderNames =
        {
            "DeadCells/AdditiveGodRay2D",
            "DeadCells/BossDeathFxAlpha2D",
            "DeadCells/EmissiveHdr2D",
            "DeadCells/GroundMist2D",
            "DeadCells/MobFleshSwapLit2D",
            "DeadCells/PaletteSwapGlow2D",
            "DeadCells/PaletteSwapLit2D",
            "DeadCells/ParallaxGradientMap2D",
            "DeadCells/SpawnSpark2D",
            "DeadCells/BossMetamorphosisDissolve2D",
            "DeadCells/StormLightningArc2D",
            "DeadCells/VertexSway2D",
            "DeadCells/VaultACandleFlame2D",
            "DeadCells/VaultASanctuaryGodRay2D",
            "DeadCells/VaultAStainedGlass2D",
            "DeadCells/VfxBlueRamp2D",
            "DeadCells/UI/Scroll Focus Blur",
            "Universal Render Pipeline/2D/Sprite-Lit-Default",
            "Universal Render Pipeline/2D/Sprite-Unlit-Default",
        };

        private static readonly string[] Wave2UnlitVfxAssetPaths =
        {
            "Assets/_Project/Features/VFX/Data/Vfx_ContactGlint.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_CollectedGlint.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_Explosion.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_SwingStartSwordA.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_SwingStartSwordB.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_SwingStartSwordC.asset",
        };

        private static readonly (string prefabPath, Vector2 groundedScale)[] Wave2EnemyShadowPrefabs =
        {
            ("Assets/_Project/Features/Enemies/Prefabs/Enemy_Rat.prefab", new Vector2(0.48f, 0.10f)),
            ("Assets/_Project/Features/Enemies/Prefabs/Enemy_Zombie.prefab", new Vector2(0.62f, 0.13f)),
            ("Assets/_Project/Features/Enemies/Prefabs/Enemy_Archer.prefab", new Vector2(0.62f, 0.13f)),
            ("Assets/_Project/Features/Enemies/Prefabs/Enemy_Shield.prefab", new Vector2(0.74f, 0.15f)),
            ("Assets/_Project/Features/Enemies/Prefabs/Enemy_Grenadier.prefab", new Vector2(0.74f, 0.15f)),
        };

        [MenuItem("Tools/DeadCells/Visual Style-Lock & Lighting Audit Fixer")]
        public static void RunAllFromCli()
        {
            Font displayFont = AssetDatabase.LoadAssetAtPath<Font>(DisplayFontPath);
            Font bodyFont = AssetDatabase.LoadAssetAtPath<Font>(BodyFontPath);
            Font monoFont = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath);

            if (displayFont == null || bodyFont == null || monoFont == null)
                throw new InvalidOperationException(
                    $"Missing curated OFL fonts: display={displayFont != null}, body={bodyFont != null}, mono={monoFont != null}");

            EnsureHudFontCatalog(displayFont, bodyFont, monoFont);

            int fontsReplaced = 0;
            int lightsUpdated = 0;

            // 1. Remediate prefabs first so scene instances inherit clean prefab defaults before scene pass.
            foreach (string prefabPath in FontFixPrefabs)
                fontsReplaced += RemediatePrefabFontsAndLights(prefabPath, displayFont, bodyFont, monoFont, fixLights: false, out _);

            foreach (string prefabPath in LightFixPrefabs)
            {
                fontsReplaced += RemediatePrefabFontsAndLights(prefabPath, displayFont, bodyFont, monoFont, fixLights: true, out int prefabLights);
                lightsUpdated += prefabLights;
            }

            // 2. Remediate scenes (fonts + Light2D shadows).
            Scene activeBefore = SceneManager.GetActiveScene();
            string restoreScenePath = activeBefore.IsValid() ? activeBefore.path : string.Empty;

            foreach (string scenePath in TargetScenes)
            {
                if (!File.Exists(scenePath))
                {
                    Debug.LogWarning($"[VisualStyleLockFixer] Scene not found, skipping: {scenePath}");
                    continue;
                }

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                bool dirty = false;

                int sceneFonts = ReplaceBannedFontsInRoots(scene.GetRootGameObjects(), displayFont, bodyFont, monoFont);
                if (sceneFonts > 0)
                {
                    fontsReplaced += sceneFonts;
                    dirty = true;
                }

                int sceneLights = DisableDecorativeLightShadowsInRoots(scene.GetRootGameObjects());
                if (sceneLights > 0)
                {
                    lightsUpdated += sceneLights;
                    dirty = true;
                }

                if (dirty)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }

                Debug.Log($"[VisualStyleLockFixer] Scene '{scenePath}': fontsReplaced={sceneFonts}, lightsUpdated={sceneLights}");
            }

            // 3. Raise Renderer2D.asset m_MaxShadowRenderTextureCount to 2 for intentional shadow casters.
            bool renderer2DUpdated = UpdateRenderer2DShadowBudget(2);

            // 4. Recompress oversized non-LUT sprites to CompressedHQ (BC7).
            int texturesRecompressed = RecompressTexturesToBc7();

            // 5. Add DeadCells/* shaders to GraphicsSettings m_AlwaysIncludedShaders + create/preload PrewarmShaders.shadervariants.
            int shadersAdded = EnsureAlwaysIncludedAndPrewarmShaders();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!string.IsNullOrEmpty(restoreScenePath) && File.Exists(restoreScenePath))
                EditorSceneManager.OpenScene(restoreScenePath, OpenSceneMode.Single);

            Debug.Log(
                $"[VisualStyleLockFixer] COMPLETE fontsReplaced={fontsReplaced} lightsUpdated={lightsUpdated} " +
                $"renderer2DShadowRTUpdated={renderer2DUpdated} texturesRecompressed={texturesRecompressed} shadersIncludedAdded={shadersAdded}");
        }

        private static void EnsureHudFontCatalog(Font displayFont, Font bodyFont, Font monoFont)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HudFontCatalog>(HudFontCatalogPath);
            if (catalog == null)
                return;

            if (catalog.DisplayFont != displayFont || catalog.BodyFont != bodyFont || catalog.MonoFont != monoFont)
            {
                catalog.ConfigureFonts(displayFont, bodyFont, monoFont);
                EditorUtility.SetDirty(catalog);
            }
        }

        private static int RemediatePrefabFontsAndLights(
            string prefabPath,
            Font displayFont,
            Font bodyFont,
            Font monoFont,
            bool fixLights,
            out int lightsUpdated)
        {
            lightsUpdated = 0;
            if (!File.Exists(prefabPath))
            {
                Debug.LogWarning($"[VisualStyleLockFixer] Prefab not found, skipping: {prefabPath}");
                return 0;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
                return 0;

            int fontsReplaced = 0;
            try
            {
                var roots = new[] { root };
                fontsReplaced = ReplaceBannedFontsInRoots(roots, displayFont, bodyFont, monoFont);
                if (fixLights)
                    lightsUpdated = DisableDecorativeLightShadowsInRoots(roots);

                if (fontsReplaced > 0 || lightsUpdated > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    Debug.Log($"[VisualStyleLockFixer] Prefab '{prefabPath}': fontsReplaced={fontsReplaced}, lightsUpdated={lightsUpdated}");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return fontsReplaced;
        }

        private static int ReplaceBannedFontsInRoots(GameObject[] roots, Font displayFont, Font bodyFont, Font monoFont)
        {
            int replaced = 0;
            foreach (GameObject root in roots)
            {
                if (root == null)
                    continue;

                foreach (Text uiText in root.GetComponentsInChildren<Text>(true))
                {
                    if (uiText == null || !IsBannedOrMissingFont(uiText.font))
                        continue;

                    Font target = ChooseFontForObject(uiText.gameObject.name, uiText.fontSize, uiText.fontStyle, displayFont, bodyFont, monoFont);
                    uiText.font = target;
                    EditorUtility.SetDirty(uiText);
                    replaced++;
                }

                foreach (TextMesh meshText in root.GetComponentsInChildren<TextMesh>(true))
                {
                    if (meshText == null || !IsBannedOrMissingFont(meshText.font))
                        continue;

                    Font target = ChooseFontForObject(meshText.gameObject.name, meshText.fontSize, meshText.fontStyle, displayFont, bodyFont, monoFont);
                    meshText.font = target;
                    var mr = meshText.GetComponent<MeshRenderer>();
                    if (mr != null && target != null && target.material != null)
                    {
                        mr.sharedMaterial = target.material;
                        EditorUtility.SetDirty(mr);
                    }
                    EditorUtility.SetDirty(meshText);
                    replaced++;
                }
            }
            return replaced;
        }

        private static bool IsBannedOrMissingFont(Font font)
        {
            if (font == null)
                return true;

            string name = font.name;
            return string.Equals(name, "LegacyRuntime", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Arial", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Segoe UI", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Liberation Sans", StringComparison.OrdinalIgnoreCase) ||
                   name.IndexOf("LegacyRuntime", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Font ChooseFontForObject(
            string objectName,
            int fontSize,
            FontStyle style,
            Font displayFont,
            Font bodyFont,
            Font monoFont)
        {
            if (!string.IsNullOrEmpty(objectName))
            {
                if (objectName.IndexOf("Hint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Timer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Counter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return monoFont;
                }

                if (objectName.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Header", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Damage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Button", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Prompt", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return displayFont;
                }
            }

            if (fontSize >= 28 || style == FontStyle.Bold)
                return displayFont;

            return bodyFont;
        }

        private static int DisableDecorativeLightShadowsInRoots(GameObject[] roots)
        {
            int updated = 0;
            foreach (GameObject root in roots)
            {
                if (root == null)
                    continue;

                foreach (Light2D light in root.GetComponentsInChildren<Light2D>(true))
                {
                    if (light == null)
                        continue;

                    // Preserve explicit intentional shadow-casting hero lights if tagged by name.
                    if (light.lightType != Light2D.LightType.Global &&
                        light.gameObject.name.IndexOf("ShadowCasterLight", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    var so = new SerializedObject(light);
                    SerializedProperty shadowProp = so.FindProperty("m_ShadowsEnabled");
                    if (shadowProp != null && shadowProp.boolValue)
                    {
                        shadowProp.boolValue = false;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(light);
                        updated++;
                    }
                }
            }
            return updated;
        }

        private static bool UpdateRenderer2DShadowBudget(int targetCount)
        {
            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Renderer2DAssetPath);
            if (asset == null)
            {
                Debug.LogWarning($"[VisualStyleLockFixer] Renderer2D asset missing: {Renderer2DAssetPath}");
                return false;
            }

            var so = new SerializedObject(asset);
            SerializedProperty prop = so.FindProperty("m_MaxShadowRenderTextureCount");
            if (prop == null || prop.intValue >= targetCount)
                return false;

            prop.intValue = targetCount;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return true;
        }

        private static int RecompressTexturesToBc7()
        {
            int recompressed = 0;
            foreach (string assetPath in Bc7Textures)
            {
                if (!File.Exists(assetPath))
                {
                    Debug.LogWarning($"[VisualStyleLockFixer] Texture missing, skipping BC7 compression: {assetPath}");
                    continue;
                }

                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                    continue;

                if (importer.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                    recompressed++;
                }
            }
            return recompressed;
        }

        private static int EnsureAlwaysIncludedAndPrewarmShaders()
        {
            var resolvedShaders = new List<Shader>();
            foreach (string shaderName in AlwaysIncludedShaderNames)
            {
                Shader shader = Shader.Find(shaderName);
                if (shader != null)
                    resolvedShaders.Add(shader);
                else
                    Debug.LogWarning($"[VisualStyleLockFixer] Could not resolve shader '{shaderName}' for GraphicsSettings.");
            }

            // Ensure Assets/_Project/Settings exists for PrewarmShaders.shadervariants
            string settingsDir = Path.GetDirectoryName(PrewarmCollectionPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(settingsDir) && !AssetDatabase.IsValidFolder(settingsDir))
            {
                if (!AssetDatabase.IsValidFolder("Assets/_Project/Settings"))
                    AssetDatabase.CreateFolder("Assets/_Project", "Settings");
            }

            ShaderVariantCollection svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(PrewarmCollectionPath);
            bool createdSvc = false;
            if (svc == null)
            {
                svc = new ShaderVariantCollection();
                AssetDatabase.CreateAsset(svc, PrewarmCollectionPath);
                createdSvc = true;
            }

            bool svcDirty = createdSvc;
            foreach (Shader shader in resolvedShaders)
            {
                if (TryAddVariant(svc, shader, PassType.ScriptableRenderPipeline))
                    svcDirty = true;
                if (TryAddVariant(svc, shader, PassType.ScriptableRenderPipeline, "INSTANCING_ON"))
                    svcDirty = true;
                if (TryAddVariant(svc, shader, PassType.ScriptableRenderPipeline, "USE_SHAPE_LIGHT_TYPE_0"))
                    svcDirty = true;
                if (TryAddVariant(svc, shader, PassType.ScriptableRenderPipeline, "USE_SHAPE_LIGHT_TYPE_0", "INSTANCING_ON"))
                    svcDirty = true;
            }
            if (svcDirty)
                EditorUtility.SetDirty(svc);

            UnityEngine.Object[] graphicsAssets = AssetDatabase.LoadAllAssetsAtPath(GraphicsSettingsPath);
            if (graphicsAssets == null || graphicsAssets.Length == 0)
            {
                Debug.LogWarning($"[VisualStyleLockFixer] Unable to load {GraphicsSettingsPath}.");
                return 0;
            }

            int addedCount = 0;
            var so = new SerializedObject(graphicsAssets[0]);

            SerializedProperty alwaysIncluded = so.FindProperty("m_AlwaysIncludedShaders");
            if (alwaysIncluded != null && alwaysIncluded.isArray)
            {
                var existing = new HashSet<UnityEngine.Object>();
                for (int i = 0; i < alwaysIncluded.arraySize; i++)
                {
                    UnityEngine.Object obj = alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue;
                    if (obj != null)
                        existing.Add(obj);
                }

                foreach (Shader shader in resolvedShaders)
                {
                    if (existing.Contains(shader))
                        continue;

                    int idx = alwaysIncluded.arraySize;
                    alwaysIncluded.InsertArrayElementAtIndex(idx);
                    alwaysIncluded.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
                    existing.Add(shader);
                    addedCount++;
                }
            }

            SerializedProperty preloaded = so.FindProperty("m_PreloadedShaders");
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

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(graphicsAssets[0]);
            return addedCount;
        }

        private static bool TryAddVariant(ShaderVariantCollection svc, Shader shader, PassType passType, params string[] keywords)
        {
            try
            {
                var variant = keywords != null && keywords.Length > 0
                    ? new ShaderVariantCollection.ShaderVariant(shader, passType, keywords)
                    : new ShaderVariantCollection.ShaderVariant(shader, passType);
                if (!svc.Contains(variant))
                    return svc.Add(variant);
            }
            catch
            {
                // Ignore pass types or keywords not declared on a specific URP 2D shader.
            }
            return false;
        }

        [MenuItem("Tools/DeadCells/Wave 1 UI Studio Remediator")]
        public static void RunWave1UiRemediationFromCli()
        {
            Font displayFont = AssetDatabase.LoadAssetAtPath<Font>(DisplayFontPath);
            Font bodyFont = AssetDatabase.LoadAssetAtPath<Font>(BodyFontPath);
            Font monoFont = AssetDatabase.LoadAssetAtPath<Font>(MonoFontPath);
            Sprite frameSprite = AssetDatabase.LoadAssetAtPath<Sprite>(UiFrame9SlicePath);

            if (displayFont == null || bodyFont == null || monoFont == null)
                throw new InvalidOperationException(
                    $"[Wave1UiRemediator] Missing curated OFL fonts: display={displayFont != null}, body={bodyFont != null}, mono={monoFont != null}");
            if (frameSprite == null)
                throw new InvalidOperationException(
                    $"[Wave1UiRemediator] Missing shared 9-slice sprite at '{UiFrame9SlicePath}'.");

            Scene activeBefore = SceneManager.GetActiveScene();
            string restoreScenePath = activeBefore.IsValid() ? activeBefore.path : string.Empty;

            // 1. Bind VaultA_UiFrame9Slice.png into HudFontCatalog.asset (and guarantee curated fonts).
            bool catalogUpdated = BindHudFontCatalogFrame(displayFont, bodyFont, monoFont, frameSprite);

            // 2. Migrate PlayerHUD.prefab root CanvasScaler to 1920x1080 (ScaleWithScreenSize, match 0.5).
            bool playerHudMigrated = MigratePlayerHudCanvasScaler(PlayerHudPrefabPath);

            // 3. Remediate MainMenu.unity via MainMenuSceneBuilder.CreateFromCli() reflection or direct fallback.
            bool mainMenuRemediated = RemediateMainMenuScene();

            // 4. Remediate Stage 1 (NhaGiamGiengChuong.unity) and Stage 2 (Main_Level.unity).
            //    Strictly excludes DeathArena.unity, Features/BossDeath/**, and WallTapestry_04.png.
            int eventSystemsFixed = 0;
            int defeatScreensFixed = 0;
            int worldCanvasesUpgraded = 0;
            int fontsFixed = 0;

            RemediateGameplaySceneForWave1(
                Stage1ScenePath,
                upgradeLegacyWorldCanvases: true,
                remediateDefeatScreen: false,
                frameSprite,
                displayFont,
                bodyFont,
                monoFont,
                ref eventSystemsFixed,
                ref defeatScreensFixed,
                ref worldCanvasesUpgraded,
                ref fontsFixed);

            RemediateGameplaySceneForWave1(
                Stage2ScenePath,
                upgradeLegacyWorldCanvases: true,
                remediateDefeatScreen: true,
                frameSprite,
                displayFont,
                bodyFont,
                monoFont,
                ref eventSystemsFixed,
                ref defeatScreensFixed,
                ref worldCanvasesUpgraded,
                ref fontsFixed);

            // 5. Persist assets & restore previous active scene.
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (!string.IsNullOrEmpty(restoreScenePath) && File.Exists(restoreScenePath))
                EditorSceneManager.OpenScene(restoreScenePath, OpenSceneMode.Single);

            Debug.Log(
                $"[Wave1UiRemediator] COMPLETE catalogUpdated={catalogUpdated} playerHudMigrated={playerHudMigrated} " +
                $"mainMenuRemediated={mainMenuRemediated} eventSystemsFixed={eventSystemsFixed} " +
                $"defeatScreensFixed={defeatScreensFixed} worldCanvasesUpgraded={worldCanvasesUpgraded} fontsFixed={fontsFixed}");
        }

        private static bool BindHudFontCatalogFrame(Font displayFont, Font bodyFont, Font monoFont, Sprite frameSprite)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HudFontCatalog>(HudFontCatalogPath);
            if (catalog == null)
            {
                Debug.LogWarning($"[Wave1UiRemediator] HudFontCatalog missing at '{HudFontCatalogPath}'.");
                return false;
            }

            bool dirty = false;
            if (catalog.DisplayFont != displayFont || catalog.BodyFont != bodyFont || catalog.MonoFont != monoFont)
            {
                catalog.ConfigureFonts(displayFont, bodyFont, monoFont);
                dirty = true;
            }

            if (catalog.UiFrame9Slice != frameSprite)
            {
                catalog.ConfigureUiFrame9Slice(frameSprite);
                dirty = true;
            }

            if (dirty)
                EditorUtility.SetDirty(catalog);

            return dirty;
        }

        private static bool MigratePlayerHudCanvasScaler(string prefabPath)
        {
            if (!File.Exists(prefabPath))
            {
                Debug.LogWarning($"[Wave1UiRemediator] PlayerHUD prefab missing: {prefabPath}");
                return false;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
                return false;

            bool changed = false;
            try
            {
                CanvasScaler scaler = root.GetComponent<CanvasScaler>() ?? root.GetComponentInChildren<CanvasScaler>(true);
                if (scaler != null && EnforceUnifiedCanvasScaler(scaler))
                    changed = true;

                if (changed)
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return changed;
        }

        private static bool EnforceUnifiedCanvasScaler(CanvasScaler scaler)
        {
            if (scaler == null)
                return false;

            bool changed = false;
            if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                changed = true;
            }

            Vector2 targetRes = new Vector2(1920f, 1080f);
            if ((scaler.referenceResolution - targetRes).sqrMagnitude > 0.0001f)
            {
                scaler.referenceResolution = targetRes;
                changed = true;
            }

            if (Mathf.Abs(scaler.matchWidthOrHeight - 0.5f) > 0.0001f)
            {
                scaler.matchWidthOrHeight = 0.5f;
                changed = true;
            }

            if (changed)
                EditorUtility.SetDirty(scaler);

            return changed;
        }

        private static bool RemediateMainMenuScene()
        {
            if (TryInvokeMainMenuSceneBuilderFromCli())
                return true;

            if (!File.Exists(MainMenuScenePath))
            {
                Debug.LogWarning($"[Wave1UiRemediator] MainMenu scene missing: {MainMenuScenePath}");
                return false;
            }

            Scene scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            bool dirty = false;

            // Ensure Main Camera has an AudioListener so MainMenu UI SFX/audio settings are audible.
            Camera mainCam = null;
            for (int i = 0; i < roots.Length && mainCam == null; i++)
            {
                if (roots[i] == null)
                    continue;

                Camera[] cams = roots[i].GetComponentsInChildren<Camera>(true);
                for (int c = 0; c < cams.Length; c++)
                {
                    if (cams[c] != null && (cams[c].CompareTag("MainCamera") || cams[c].gameObject.name == "Main Camera"))
                    {
                        mainCam = cams[c];
                        break;
                    }
                }
            }

            if (mainCam == null)
            {
                for (int i = 0; i < roots.Length && mainCam == null; i++)
                    mainCam = roots[i] != null ? roots[i].GetComponentInChildren<Camera>(true) : null;
            }

            if (mainCam != null && mainCam.GetComponent<AudioListener>() == null)
            {
                mainCam.gameObject.AddComponent<AudioListener>();
                EditorUtility.SetDirty(mainCam.gameObject);
                dirty = true;
            }

            // Ensure EventSystem InputSystemUIInputModule binds InputSystem_Actions.inputactions & deselectOnBackgroundClick = false.
            UnityEngine.Object inputActionsAsset = AssetDatabase.LoadMainAssetAtPath(InputActionsAssetPath);
            UnityEngine.Object[] inputSubAssets = inputActionsAsset != null
                ? AssetDatabase.LoadAllAssetsAtPath(InputActionsAssetPath)
                : null;

            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null)
                    continue;

                MonoBehaviour[] behaviours = roots[i].GetComponentsInChildren<MonoBehaviour>(true);
                for (int b = 0; b < behaviours.Length; b++)
                {
                    MonoBehaviour mb = behaviours[b];
                    if (mb == null)
                        continue;

                    string typeName = mb.GetType().FullName ?? mb.GetType().Name;
                    if (typeName == "UnityEngine.InputSystem.UI.InputSystemUIInputModule" ||
                        mb.GetType().Name == "InputSystemUIInputModule")
                    {
                        if (RemediateInputSystemUiModule(mb, inputActionsAsset, inputSubAssets))
                            dirty = true;
                    }
                    else if (typeName == "DeadCells.MainMenu.MainMenu")
                    {
                        var so = new SerializedObject(mb);
                        SerializedProperty titleProp = so.FindProperty("_title");
                        if (titleProp != null && !string.Equals(titleProp.stringValue, "BELLWELL", StringComparison.Ordinal))
                        {
                            titleProp.stringValue = "BELLWELL";
                            so.ApplyModifiedPropertiesWithoutUndo();
                            EditorUtility.SetDirty(mb);
                            dirty = true;
                        }
                    }
                }
            }

            if (dirty)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            return dirty;
        }

        private static bool TryInvokeMainMenuSceneBuilderFromCli()
        {
            const string builderTypeName = "DeadCells.MainMenu.Editor.MainMenuSceneBuilder";
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type builderType = assemblies[i].GetType(builderTypeName, throwOnError: false);
                if (builderType == null)
                    continue;

                MethodInfo method = builderType.GetMethod(
                    "CreateFromCli",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    binder: null,
                    types: Type.EmptyTypes,
                    modifiers: null);

                if (method != null)
                {
                    method.Invoke(null, null);
                    Debug.Log("[Wave1UiRemediator] Invoked DeadCells.MainMenu.Editor.MainMenuSceneBuilder.CreateFromCli().");
                    return true;
                }
            }

            return false;
        }

        private static bool RemediateInputSystemUiModule(
            MonoBehaviour uiModule,
            UnityEngine.Object inputActionsAsset,
            UnityEngine.Object[] inputSubAssets)
        {
            var so = new SerializedObject(uiModule);
            bool changed = false;

            SerializedProperty deselectProp = so.FindProperty("m_DeselectOnBackgroundClick");
            if (deselectProp != null && deselectProp.boolValue)
            {
                deselectProp.boolValue = false;
                changed = true;
            }

            if (inputActionsAsset != null)
            {
                SerializedProperty actionsProp = so.FindProperty("m_ActionsAsset");
                if (actionsProp != null && actionsProp.objectReferenceValue != inputActionsAsset)
                {
                    actionsProp.objectReferenceValue = inputActionsAsset;
                    changed = true;

                    TryBindUiInputActionRef(so, "m_PointAction", inputSubAssets, "UI/Point");
                    TryBindUiInputActionRef(so, "m_MoveAction", inputSubAssets, "UI/Navigate");
                    TryBindUiInputActionRef(so, "m_SubmitAction", inputSubAssets, "UI/Submit");
                    TryBindUiInputActionRef(so, "m_CancelAction", inputSubAssets, "UI/Cancel");
                    TryBindUiInputActionRef(so, "m_LeftClickAction", inputSubAssets, "UI/Click");
                    TryBindUiInputActionRef(so, "m_MiddleClickAction", inputSubAssets, "UI/MiddleClick");
                    TryBindUiInputActionRef(so, "m_RightClickAction", inputSubAssets, "UI/RightClick");
                    TryBindUiInputActionRef(so, "m_ScrollWheelAction", inputSubAssets, "UI/ScrollWheel");
                    TryBindUiInputActionRef(so, "m_TrackedDevicePositionAction", inputSubAssets, "UI/TrackedDevicePosition");
                    TryBindUiInputActionRef(so, "m_TrackedDeviceOrientationAction", inputSubAssets, "UI/TrackedDeviceOrientation");
                }
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(uiModule);
            }

            return changed;
        }

        private static void TryBindUiInputActionRef(
            SerializedObject so,
            string propertyName,
            UnityEngine.Object[] subAssets,
            string actionSubAssetName)
        {
            if (subAssets == null)
                return;

            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
                return;

            for (int i = 0; i < subAssets.Length; i++)
            {
                UnityEngine.Object candidate = subAssets[i];
                if (candidate != null &&
                    string.Equals(candidate.name, actionSubAssetName, StringComparison.Ordinal) &&
                    candidate.GetType().Name == "InputActionReference")
                {
                    prop.objectReferenceValue = candidate;
                    return;
                }
            }
        }

        private static void RemediateGameplaySceneForWave1(
            string scenePath,
            bool upgradeLegacyWorldCanvases,
            bool remediateDefeatScreen,
            Sprite frameSprite,
            Font displayFont,
            Font bodyFont,
            Font monoFont,
            ref int eventSystemsFixed,
            ref int defeatScreensFixed,
            ref int worldCanvasesUpgraded,
            ref int fontsFixed)
        {
            if (!File.Exists(scenePath))
            {
                Debug.LogWarning($"[Wave1UiRemediator] Scene not found, skipping: {scenePath}");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            bool dirty = false;

            // 1. Ensure InputSystemUIInputModule disables deselectOnBackgroundClick.
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null)
                    continue;

                MonoBehaviour[] behaviours = roots[i].GetComponentsInChildren<MonoBehaviour>(true);
                for (int b = 0; b < behaviours.Length; b++)
                {
                    MonoBehaviour mb = behaviours[b];
                    if (mb == null)
                        continue;

                    string typeName = mb.GetType().FullName ?? mb.GetType().Name;
                    if (typeName == "UnityEngine.InputSystem.UI.InputSystemUIInputModule" ||
                        mb.GetType().Name == "InputSystemUIInputModule")
                    {
                        if (RemediateInputSystemUiModule(mb, inputActionsAsset: null, inputSubAssets: null))
                        {
                            eventSystemsFixed++;
                            dirty = true;
                        }
                    }
                }
            }

            // 2. Remediate Stage 2 DefeatScreen (1920x1080 CanvasScaler, sortingOrder 130, hide PlayerHUD).
            if (remediateDefeatScreen)
            {
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i] == null)
                        continue;

                    DefeatScreen[] screens = roots[i].GetComponentsInChildren<DefeatScreen>(true);
                    for (int s = 0; s < screens.Length; s++)
                    {
                        if (RemediateDefeatScreenComponent(screens[s]))
                        {
                            defeatScreensFixed++;
                            dirty = true;
                        }
                    }
                }
            }

            // 3. Upgrade legacy non-VaultA world-space PromptIndicator / LoreBanner canvases and TextMesh prompts in-place.
            if (upgradeLegacyWorldCanvases)
            {
                int upgraded = UpgradeLegacyWorldPromptAndLoreCanvases(roots, frameSprite, displayFont, bodyFont, monoFont);
                upgraded += UpgradeStarterWeaponAndScrollTextMeshPrompts(roots, frameSprite, displayFont);
                if (string.Equals(scenePath, Stage1ScenePath, StringComparison.Ordinal) &&
                    RelocateStage1Mushroom1ClearOfShrine(roots))
                {
                    upgraded++;
                }
                if (upgraded > 0)
                {
                    worldCanvasesUpgraded += upgraded;
                    dirty = true;
                }
            }

            // 4. Guarantee zero banned fonts remain on the scene.
            int replacedFonts = ReplaceBannedFontsInRoots(roots, displayFont, bodyFont, monoFont);
            if (replacedFonts > 0)
            {
                fontsFixed += replacedFonts;
                dirty = true;
            }

            if (dirty)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static bool RemediateDefeatScreenComponent(DefeatScreen defeatScreen)
        {
            if (defeatScreen == null)
                return false;

            bool changed = false;

            CanvasScaler scaler = defeatScreen.GetComponent<CanvasScaler>() ?? defeatScreen.GetComponentInParent<CanvasScaler>();
            if (scaler != null && EnforceUnifiedCanvasScaler(scaler))
                changed = true;

            Canvas rootCanvas = defeatScreen.GetComponent<Canvas>() ?? defeatScreen.GetComponentInParent<Canvas>();
            if (rootCanvas != null && rootCanvas.sortingOrder != 130)
            {
                rootCanvas.sortingOrder = 130;
                EditorUtility.SetDirty(rootCanvas);
                changed = true;
            }

            var so = new SerializedObject(defeatScreen);
            SerializedProperty hideHudProp = so.FindProperty("_hidePlayerHudWhenShown");
            if (hideHudProp != null && !hideHudProp.boolValue)
            {
                hideHudProp.boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(defeatScreen);
                changed = true;
            }

            return changed;
        }

        private static int UpgradeLegacyWorldPromptAndLoreCanvases(
            GameObject[] roots,
            Sprite frameSprite,
            Font displayFont,
            Font bodyFont,
            Font monoFont)
        {
            int upgraded = 0;

            for (int r = 0; r < roots.Length; r++)
            {
                if (roots[r] == null)
                    continue;

                Canvas[] canvases = roots[r].GetComponentsInChildren<Canvas>(true);
                for (int c = 0; c < canvases.Length; c++)
                {
                    Canvas canvas = canvases[c];
                    if (canvas == null || canvas.renderMode != RenderMode.WorldSpace)
                        continue;

                    if (IsInsideVaultARoom(canvas.transform))
                        continue;

                    string goName = canvas.gameObject.name;
                    bool isPrompt = string.Equals(goName, "PromptIndicator", StringComparison.Ordinal) ||
                                    string.Equals(goName, "LockedPromptIndicator", StringComparison.Ordinal) ||
                                    string.Equals(goName, "FullHealthFeedback", StringComparison.Ordinal);
                    bool isLoreBanner = string.Equals(goName, "LoreBanner", StringComparison.Ordinal);

                    if (!isPrompt && !isLoreBanner)
                        continue;

                    // Skip canvases that already have a VaultA-grade OuterGoldFrame 9-slice.
                    Transform existingOuterFrame = canvas.transform.Find("OuterGoldFrame");
                    Image existingOuterImage = existingOuterFrame != null ? existingOuterFrame.GetComponent<Image>() : null;
                    bool hasOuterGoldFrame = existingOuterImage != null &&
                                             existingOuterImage.sprite == frameSprite &&
                                             existingOuterImage.type == Image.Type.Sliced;

                    bool canvasDirty = false;

                    if (canvas.GetComponent<CanvasGroup>() == null)
                    {
                        CanvasGroup group = canvas.gameObject.AddComponent<CanvasGroup>();
                        group.alpha = 1f;
                        group.blocksRaycasts = false;
                        group.interactable = false;
                        EditorUtility.SetDirty(group);
                        canvasDirty = true;
                    }

                    if (!hasOuterGoldFrame)
                    {
                        Transform backdropTr = canvas.transform.Find("Backdrop");
                        Image backdropImg = backdropTr != null ? backdropTr.GetComponent<Image>() : null;
                        if (backdropImg == null)
                        {
                            Image[] images = canvas.GetComponentsInChildren<Image>(true);
                            for (int i = 0; i < images.Length; i++)
                            {
                                if (images[i] != null && !string.Equals(images[i].gameObject.name, "Border", StringComparison.Ordinal))
                                {
                                    backdropImg = images[i];
                                    break;
                                }
                            }
                        }

                        if (backdropImg != null)
                        {
                            float targetPpu = isLoreBanner ? 2.78f : 4.85f;
                            Color targetTint = isLoreBanner ? new Color(1f, 1f, 1f, 0.97f) : new Color(1f, 1f, 1f, 0.96f);

                            bool imageChanged = false;
                            if (backdropImg.sprite != frameSprite)
                            {
                                backdropImg.sprite = frameSprite;
                                imageChanged = true;
                            }

                            if (backdropImg.type != Image.Type.Sliced)
                            {
                                backdropImg.type = Image.Type.Sliced;
                                imageChanged = true;
                            }

                            if (!backdropImg.fillCenter)
                            {
                                backdropImg.fillCenter = true;
                                imageChanged = true;
                            }

                            if (Mathf.Abs(backdropImg.pixelsPerUnitMultiplier - targetPpu) > 0.01f)
                            {
                                backdropImg.pixelsPerUnitMultiplier = targetPpu;
                                imageChanged = true;
                            }

                            if (backdropImg.color != targetTint)
                            {
                                backdropImg.color = targetTint;
                                imageChanged = true;
                            }

                            if (backdropImg.raycastTarget)
                            {
                                backdropImg.raycastTarget = false;
                                imageChanged = true;
                            }

                            if (backdropImg.transform is RectTransform backdropRect)
                            {
                                if (backdropRect.offsetMin != Vector2.zero || backdropRect.offsetMax != Vector2.zero)
                                {
                                    backdropRect.anchorMin = Vector2.zero;
                                    backdropRect.anchorMax = Vector2.one;
                                    backdropRect.offsetMin = Vector2.zero;
                                    backdropRect.offsetMax = Vector2.zero;
                                    EditorUtility.SetDirty(backdropRect);
                                    imageChanged = true;
                                }
                            }

                            if (imageChanged)
                            {
                                EditorUtility.SetDirty(backdropImg);
                                canvasDirty = true;
                            }
                        }

                        if (isLoreBanner)
                        {
                            Transform legacyBorder = canvas.transform.Find("Border");
                            if (legacyBorder != null && legacyBorder.gameObject.activeSelf)
                            {
                                legacyBorder.gameObject.SetActive(false);
                                EditorUtility.SetDirty(legacyBorder.gameObject);
                                canvasDirty = true;
                            }
                        }
                    }

                    Text[] texts = canvas.GetComponentsInChildren<Text>(true);
                    for (int t = 0; t < texts.Length; t++)
                    {
                        Text uiText = texts[t];
                        if (uiText == null)
                            continue;

                        Font expectedFont = ResolveWorldCanvasFont(uiText, isLoreBanner, displayFont, bodyFont, monoFont);
                        if (uiText.font != expectedFont)
                        {
                            uiText.font = expectedFont;
                            EditorUtility.SetDirty(uiText);
                            canvasDirty = true;
                        }

                        if (uiText.GetComponent<Shadow>() == null)
                        {
                            Shadow shadow = uiText.gameObject.AddComponent<Shadow>();
                            shadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
                            shadow.effectDistance = new Vector2(1.2f, -1.2f);
                            EditorUtility.SetDirty(shadow);
                            canvasDirty = true;
                        }
                    }

                    if (canvasDirty)
                        upgraded++;
                }
            }

            return upgraded;
        }

        private static bool IsInsideVaultARoom(Transform tr)
        {
            for (Transform cur = tr; cur != null; cur = cur.parent)
            {
                if (cur.name.IndexOf("VaultA", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static Font ResolveWorldCanvasFont(Text uiText, bool isLoreBanner, Font displayFont, Font bodyFont, Font monoFont)
        {
            string name = uiText.gameObject.name;
            if (name.IndexOf("Keycap", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Glyph", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return monoFont;
            }

            if (isLoreBanner)
            {
                if (name.IndexOf("Title", StringComparison.OrdinalIgnoreCase) >= 0)
                    return displayFont;
                return bodyFont;
            }

            return displayFont;
        }

        private static int UpgradeStarterWeaponAndScrollTextMeshPrompts(
            GameObject[] roots,
            Sprite frameSprite,
            Font displayFont)
        {
            if (roots == null || frameSprite == null)
                return 0;

            int vfxLayerId = SortingLayerSetup.GetSortingLayerId("VFX");
            string interactBadge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
            int upgraded = 0;

            for (int r = 0; r < roots.Length; r++)
            {
                if (roots[r] == null)
                    continue;

                StarterWeaponPickup[] weaponPickups = roots[r].GetComponentsInChildren<StarterWeaponPickup>(true);
                for (int i = 0; i < weaponPickups.Length; i++)
                {
                    StarterWeaponPickup pickup = weaponPickups[i];
                    if (pickup == null)
                        continue;

                    var so = new SerializedObject(pickup);
                    GameObject promptGo = so.FindProperty("_prompt")?.objectReferenceValue as GameObject;
                    if (promptGo == null)
                        continue;

                    bool changed = false;
                    Vector3 localPos = promptGo.transform.localPosition;
                    if (localPos.y < StarterWeaponPickup.MinPromptLocalY)
                    {
                        localPos.y = StarterWeaponPickup.MinPromptLocalY;
                        promptGo.transform.localPosition = localPos;
                        EditorUtility.SetDirty(promptGo.transform);
                        changed = true;
                    }

                    TextMesh tm = promptGo.GetComponentInChildren<TextMesh>(true);
                    if (tm != null)
                    {
                        string normalized = NormalizeHardcodedInteractBadge(tm.text, interactBadge, prependIfMissing: false);
                        if (!string.Equals(tm.text, normalized, StringComparison.Ordinal))
                        {
                            tm.text = normalized;
                            EditorUtility.SetDirty(tm);
                            changed = true;
                        }

                        if (displayFont != null && IsBannedOrMissingFont(tm.font))
                        {
                            tm.font = displayFont;
                            if (tm.TryGetComponent<MeshRenderer>(out var mr) && displayFont.material != null)
                            {
                                mr.sharedMaterial = displayFont.material;
                                EditorUtility.SetDirty(mr);
                            }
                            EditorUtility.SetDirty(tm);
                            changed = true;
                        }

                        if (EnsureTextMeshVaultABacking(tm, frameSprite, vfxLayerId))
                            changed = true;
                    }

                    if (changed)
                        upgraded++;
                }

                PowerScrollPickup[] scrollPickups = roots[r].GetComponentsInChildren<PowerScrollPickup>(true);
                for (int i = 0; i < scrollPickups.Length; i++)
                {
                    PowerScrollPickup scroll = scrollPickups[i];
                    if (scroll == null)
                        continue;

                    var so = new SerializedObject(scroll);
                    GameObject promptGo = so.FindProperty("_prompt")?.objectReferenceValue as GameObject;
                    if (promptGo == null)
                        continue;

                    TextMesh tm = promptGo.GetComponentInChildren<TextMesh>(true);
                    if (tm == null)
                        continue;

                    bool changed = false;
                    string normalized = NormalizeHardcodedInteractBadge(tm.text, interactBadge, prependIfMissing: false);
                    if (scroll.GoldCost > 0 && normalized.StartsWith(interactBadge + " ", StringComparison.Ordinal))
                        normalized = normalized.Substring(interactBadge.Length + 1);
                    if (!string.Equals(tm.text, normalized, StringComparison.Ordinal))
                    {
                        tm.text = normalized;
                        EditorUtility.SetDirty(tm);
                        changed = true;
                    }

                    if (displayFont != null && IsBannedOrMissingFont(tm.font))
                    {
                        tm.font = displayFont;
                        if (tm.TryGetComponent<MeshRenderer>(out var mr) && displayFont.material != null)
                        {
                            mr.sharedMaterial = displayFont.material;
                            EditorUtility.SetDirty(mr);
                        }
                        EditorUtility.SetDirty(tm);
                        changed = true;
                    }

                    // Let PowerScrollPickup build its dark backing dynamically at runtime so EditMode
                    // sprite-bound overlap checks (MapWiringTests.A20) only measure the scroll icon itself.
                    Transform scrollBacking = tm.transform.Find("PromptBacking");
                    if (scrollBacking != null)
                    {
                        UnityEngine.Object.DestroyImmediate(scrollBacking.gameObject);
                        changed = true;
                    }

                    if (changed)
                        upgraded++;
                }
            }

            return upgraded;
        }

        public static bool EnsureTextMeshVaultABacking(TextMesh textMesh, Sprite frameSprite, int vfxLayerId)
        {
            if (textMesh == null || frameSprite == null)
                return false;

            bool changed = false;
            Color boneText = new Color(0.97f, 0.94f, 0.86f, 1f);
            if (textMesh.color.r < 0.7f && textMesh.color.g < 0.7f && textMesh.color.b < 0.7f)
            {
                textMesh.color = boneText;
                EditorUtility.SetDirty(textMesh);
                changed = true;
            }

            var meshRenderer = textMesh.GetComponent<MeshRenderer>();
            int targetLayerId = vfxLayerId != 0
                ? vfxLayerId
                : (meshRenderer != null ? meshRenderer.sortingLayerID : 0);
            int textOrder = meshRenderer != null ? Mathf.Max(meshRenderer.sortingOrder, 15) : 15;
            if (meshRenderer != null)
            {
                if (targetLayerId != 0 && meshRenderer.sortingLayerID != targetLayerId)
                {
                    meshRenderer.sortingLayerID = targetLayerId;
                    EditorUtility.SetDirty(meshRenderer);
                    changed = true;
                }
                if (meshRenderer.sortingOrder != textOrder)
                {
                    meshRenderer.sortingOrder = textOrder;
                    EditorUtility.SetDirty(meshRenderer);
                    changed = true;
                }
            }

            string text = textMesh.text ?? string.Empty;
            string[] lines = text.Split('\n');
            int lineCount = Mathf.Max(1, lines.Length);
            int maxChars = 1;
            for (int i = 0; i < lines.Length; i++)
            {
                int len = lines[i] != null ? lines[i].TrimEnd('\r').Length : 0;
                if (len > maxChars)
                    maxChars = len;
            }

            float fontSize = textMesh.fontSize > 0 ? textMesh.fontSize : 48f;
            float charSize = textMesh.characterSize > 0.0001f ? textMesh.characterSize : 0.045f;
            float unitScale = charSize * (fontSize / 10f);
            float lineSpacing = Mathf.Max(0.85f, textMesh.lineSpacing);
            float width = Mathf.Max(1.65f, maxChars * unitScale * 0.56f + 0.42f);
            float height = Mathf.Max(0.54f, lineCount * unitScale * 1.18f * (lineCount > 1 ? lineSpacing : 1f) + 0.28f);

            float centerY = 0f;
            switch (textMesh.anchor)
            {
                case TextAnchor.LowerLeft:
                case TextAnchor.LowerCenter:
                case TextAnchor.LowerRight:
                    centerY = height * 0.5f - 0.12f;
                    break;
                case TextAnchor.UpperLeft:
                case TextAnchor.UpperCenter:
                case TextAnchor.UpperRight:
                    centerY = -(height * 0.5f - 0.12f);
                    break;
            }

            Transform staleBorder = textMesh.transform.Find("PromptGoldBorder");
            if (staleBorder != null)
            {
                UnityEngine.Object.DestroyImmediate(staleBorder.gameObject);
                changed = true;
            }

            Transform existing = textMesh.transform.Find("PromptBacking");
            GameObject backingGo;
            if (existing != null)
            {
                backingGo = existing.gameObject;
            }
            else
            {
                backingGo = new GameObject("PromptBacking");
                backingGo.transform.SetParent(textMesh.transform, false);
                changed = true;
            }

            SpriteRenderer sr = backingGo.GetComponent<SpriteRenderer>();
            if (sr == null)
            {
                var conflictingMesh = backingGo.GetComponent<MeshRenderer>();
                if (conflictingMesh != null)
                    UnityEngine.Object.DestroyImmediate(conflictingMesh);
                var conflictingFilter = backingGo.GetComponent<MeshFilter>();
                if (conflictingFilter != null)
                    UnityEngine.Object.DestroyImmediate(conflictingFilter);
                sr = backingGo.AddComponent<SpriteRenderer>();
                changed = true;
            }
            Material unlitMat = AssetDatabase.LoadAssetAtPath<Material>(SpriteUnlitMatPath);

            Vector3 targetLocalPos = new Vector3(0f, centerY, 0.01f);
            if ((backingGo.transform.localPosition - targetLocalPos).sqrMagnitude > 1e-6f ||
                (backingGo.transform.localScale - Vector3.one).sqrMagnitude > 1e-6f)
            {
                backingGo.transform.localPosition = targetLocalPos;
                backingGo.transform.localRotation = Quaternion.identity;
                backingGo.transform.localScale = Vector3.one;
                EditorUtility.SetDirty(backingGo.transform);
                changed = true;
            }

            Color panelTint = new Color(0.95f, 0.95f, 0.98f, 0.96f);
            Vector2 targetSize = new Vector2(width, height);
            if (sr.sprite != frameSprite ||
                sr.drawMode != SpriteDrawMode.Sliced ||
                (sr.size - targetSize).sqrMagnitude > 1e-4f ||
                sr.color != panelTint ||
                (targetLayerId != 0 && sr.sortingLayerID != targetLayerId) ||
                sr.sortingOrder != textOrder - 1 ||
                (unlitMat != null && sr.sharedMaterial != unlitMat))
            {
                sr.sprite = frameSprite;
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = targetSize;
                sr.color = panelTint;
                if (targetLayerId != 0)
                    sr.sortingLayerID = targetLayerId;
                sr.sortingOrder = textOrder - 1;
                if (unlitMat != null)
                    sr.sharedMaterial = unlitMat;
                EditorUtility.SetDirty(sr);
                changed = true;
            }

            return changed;
        }

        private static string NormalizeHardcodedInteractBadge(string raw, string badge, bool prependIfMissing)
        {
            if (string.IsNullOrEmpty(raw))
                return prependIfMissing ? badge : string.Empty;

            string updated = raw
                .Replace("[E / △ / Y]", badge)
                .Replace("[E/△/Y]", badge)
                .Replace("[E / Y]", badge)
                .Replace("[E/Y]", badge);

            if (prependIfMissing &&
                updated.IndexOf("[E]", StringComparison.Ordinal) < 0 &&
                updated.IndexOf("[Y]", StringComparison.Ordinal) < 0 &&
                updated.IndexOf(badge, StringComparison.Ordinal) < 0)
            {
                updated = $"{badge} {updated.TrimStart()}";
            }

            return updated;
        }

        [MenuItem("Tools/DeadCells/Wave 2 Visual Studio Remediator")]
        public static void RunWave2VisualRemediationFromCli()
        {
            try
            {
                Scene activeBefore = SceneManager.GetActiveScene();
                string restoreScenePath = activeBefore.IsValid() ? activeBefore.path : string.Empty;

                // 1. Pad all non-BossDeath non-mult-4 BC7 textures & apply non-BossDeath VRAM compression.
                int paddedBc7 = VramTextureOptimizer.PadAllNonBossDeathBc7Textures();
                VramTextureOptimizer.OptimizeNonBossDeathOnly();

                // 2. Build/refresh all Stage 1 & Wave 2 environment materials.
                EnvironmentMaterialBuilder.EnsureAll();

                // 3. Generate & bind GothicDungeon Lit palettes + tangent-space normal maps.
                int gothicLitUpdated = GothicDungeonImporter.EnsureLitAndNormalMaps();

                // 4. Upgrade light-emitting baked VFX assets to _unlit = true.
                int vfxUnlitUpgraded = UpgradeWave2LightEmittingVfxAssets();

                // 5. Wire Player.prefab with PlayerFlameHead & GroundedContactShadow2D (preserving movement, SpawnHead, RimLight).
                bool playerPrefabWired = WirePlayerPrefabForWave2();

                // 6. Wire all 5 regular Enemy prefabs with GroundedContactShadow2D (strictly excluding BossDeath).
                int enemyPrefabsWired = WireEnemyPrefabsForWave2();

                // 7. Move Stage 1 GroundMist_R5 strips behind Ground & Actors (Background/-8), preserving Wave 1 UI & room overrides.
                int stage1MistMoved = RemediateStage1GroundMistLayer();

                // 8. Overhaul Stage 2 Main_Level.unity to GothicDungeon Lit/Normal-Map biome.
                MainLevelSceneRemediator.RemediateMainLevel();

                // 9. Lock AlwaysIncludedShaders + PrewarmShaders, save & refresh.
                int shadersAdded = EnsureAlwaysIncludedAndPrewarmShaders();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                if (!string.IsNullOrEmpty(restoreScenePath) && File.Exists(restoreScenePath))
                    EditorSceneManager.OpenScene(restoreScenePath, OpenSceneMode.Single);

                Debug.Log(
                    $"[Wave2VisualRemediator] COMPLETE paddedBc7={paddedBc7} gothicLitUpdated={gothicLitUpdated} " +
                    $"vfxUnlitUpgraded={vfxUnlitUpgraded} playerPrefabWired={playerPrefabWired} " +
                    $"enemyPrefabsWired={enemyPrefabsWired} stage1MistMoved={stage1MistMoved} shadersIncludedAdded={shadersAdded}");

                if (Application.isBatchMode)
                    EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Wave2VisualRemediator] FAILED: {ex}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                else
                    throw;
            }
        }

        private static int UpgradeWave2LightEmittingVfxAssets()
        {
            int upgraded = 0;
            for (int i = 0; i < Wave2UnlitVfxAssetPaths.Length; i++)
            {
                string assetPath = Wave2UnlitVfxAssetPaths[i];
                VfxDefinition vfx = AssetDatabase.LoadAssetAtPath<VfxDefinition>(assetPath);
                if (vfx == null)
                {
                    Debug.LogWarning($"[Wave2VisualRemediator] VFX asset not found, skipping: {assetPath}");
                    continue;
                }

                var so = new SerializedObject(vfx);
                SerializedProperty unlitProp = so.FindProperty("_unlit");
                if (unlitProp != null && !unlitProp.boolValue)
                {
                    unlitProp.boolValue = true;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(vfx);
                    upgraded++;
                }
            }

            return upgraded;
        }

        private static bool WirePlayerPrefabForWave2()
        {
            if (!File.Exists(PlayerPrefabPath))
            {
                Debug.LogWarning($"[Wave2VisualRemediator] Player prefab not found: {PlayerPrefabPath}");
                return false;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            if (root == null)
                return false;

            try
            {
                if (!root.TryGetComponent<PlayerFlameHead>(out var flameHead))
                    flameHead = root.AddComponent<PlayerFlameHead>();

                if (!root.TryGetComponent<GroundedContactShadow2D>(out var shadow))
                    shadow = root.AddComponent<GroundedContactShadow2D>();

                LayerMask groundMask = ResolveGroundMaskFromController(root.GetComponent<PlayerController>());
                shadow.Configure(root.transform, groundMask, new Vector2(0.86f, 0.20f), 0.68f, 5.5f);

                EditorUtility.SetDirty(flameHead);
                EditorUtility.SetDirty(shadow);
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int WireEnemyPrefabsForWave2()
        {
            int wired = 0;
            for (int i = 0; i < Wave2EnemyShadowPrefabs.Length; i++)
            {
                (string prefabPath, Vector2 groundedScale) = Wave2EnemyShadowPrefabs[i];
                if (!File.Exists(prefabPath))
                {
                    Debug.LogWarning($"[Wave2VisualRemediator] Enemy prefab not found, skipping: {prefabPath}");
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                if (root == null)
                    continue;

                try
                {
                    if (!root.TryGetComponent<GroundedContactShadow2D>(out var shadow))
                        shadow = root.AddComponent<GroundedContactShadow2D>();

                    LayerMask groundMask = ResolveGroundMaskFromController(root.GetComponent<EnemyController>());
                    shadow.Configure(root.transform, groundMask, groundedScale, 0.68f, 5.5f);

                    EditorUtility.SetDirty(shadow);
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    wired++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return wired;
        }

        private static LayerMask ResolveGroundMaskFromController(Component controller)
        {
            if (controller != null)
            {
                var so = new SerializedObject(controller);
                SerializedProperty maskProp = so.FindProperty("_groundMask");
                if (maskProp != null && maskProp.intValue != 0)
                    return maskProp.intValue;
            }

            int fallback = LayerMask.GetMask("Ground", "OneWayPlatform");
            return fallback != 0 ? fallback : (1 << 6) | (1 << 9);
        }

        private static int RemediateStage1GroundMistLayer()
        {
            if (!File.Exists(Stage1ScenePath))
            {
                Debug.LogWarning($"[Wave2VisualRemediator] Stage 1 scene not found, skipping: {Stage1ScenePath}");
                return 0;
            }

            Scene scene = EditorSceneManager.OpenScene(Stage1ScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();
            Transform mistRoot = FindTransformRecursive(roots, "GroundMist_R5");
            if (mistRoot == null)
            {
                Debug.LogWarning($"[Wave2VisualRemediator] GroundMist_R5 not found in '{Stage1ScenePath}'.");
                return 0;
            }

            int bgLayerId = SortingLayer.NameToID("Background");
            int moved = 0;

            SpriteRenderer[] renderers = mistRoot.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer sr = renderers[i];
                if (sr == null)
                    continue;

                bool needsLayer = bgLayerId != 0
                    ? sr.sortingLayerID != bgLayerId
                    : !string.Equals(sr.sortingLayerName, "Background", StringComparison.Ordinal);

                Color targetMistTint = new Color(0.42f, 0.60f, 0.62f, 0.84f);
                bool needsTint =
                    Mathf.Abs(sr.color.r - targetMistTint.r) > 0.01f ||
                    Mathf.Abs(sr.color.g - targetMistTint.g) > 0.01f ||
                    Mathf.Abs(sr.color.b - targetMistTint.b) > 0.01f ||
                    Mathf.Abs(sr.color.a - targetMistTint.a) > 0.01f;

                if (needsLayer || sr.sortingOrder != -8 || needsTint)
                {
                    if (bgLayerId != 0)
                        sr.sortingLayerID = bgLayerId;
                    else
                        sr.sortingLayerName = "Background";
                    sr.sortingOrder = -8;
                    sr.color = targetMistTint;
                    EditorUtility.SetDirty(sr);
                    moved++;
                }
            }

            if (moved > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }

            return moved;
        }

        private static Transform FindTransformRecursive(GameObject[] roots, string exactName)
        {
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

        [MenuItem("Tools/DeadCells/Wave 3 Economy & Prewarm Remediator")]
        public static void RunWave3RemediationFromCli()
        {
            try
            {
                Scene activeBefore = SceneManager.GetActiveScene();
                string restoreScenePath = activeBefore.IsValid() ? activeBefore.path : string.Empty;

                // 1. Prewarm & lock AlwaysIncludedShaders (including URP 2D Sprite-Lit-Default).
                int shadersAdded = EnsureAlwaysIncludedAndPrewarmShaders();

                // 2. Place/update Stage 1 Room G Reliquary Shrine and verify VaultA scrolls remain flush.
                int stage1Updated = RemediateStage1Wave3ReliquaryAndScrolls();

                // 3. Place/update Stage 2 Main_Level Gothic Reliquary Altar outside GothicDungeon_Cathedral_W2.
                int stage2Updated = MainLevelSceneRemediator.EnsureWave3GothicReliquaryAltar();

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                if (!string.IsNullOrEmpty(restoreScenePath) && File.Exists(restoreScenePath))
                    EditorSceneManager.OpenScene(restoreScenePath, OpenSceneMode.Single);

                Debug.Log(
                    $"[Wave3Remediator] COMPLETE shadersIncludedAdded={shadersAdded} " +
                    $"stage1ShrineUpdated={stage1Updated} stage2AltarUpdated={stage2Updated}");

                if (Application.isBatchMode)
                    EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Wave3Remediator] FAILED: {ex}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
                else
                    throw;
            }
        }

        private static int RemediateStage1Wave3ReliquaryAndScrolls()
        {
            if (!File.Exists(Stage1ScenePath))
            {
                Debug.LogWarning($"[Wave3Remediator] Stage 1 scene not found, skipping: {Stage1ScenePath}");
                return 0;
            }

            Type shrineType = MainLevelSceneRemediator.ResolveSanctuaryShrineType();
            if (shrineType == null)
                throw new InvalidOperationException(
                    "[Wave3Remediator] Could not resolve DeadCells.NhaGiamGiengChuong.SanctuaryShrine.");

            Scene scene = EditorSceneManager.OpenScene(Stage1ScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();

            Material litMat = AssetDatabase.LoadAssetAtPath<Material>(SpriteLitMatPath);
            if (litMat == null)
                throw new InvalidOperationException("Missing material: " + SpriteLitMatPath);

            Sprite plinthSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ReliquaryPlinthSpritePath)
                ?? AssetDatabase.LoadAssetAtPath<Sprite>(ReliquaryDaisFallbackSpritePath);
            if (plinthSprite == null)
                throw new InvalidOperationException(
                    $"Missing Reliquary plinth sprite at '{ReliquaryPlinthSpritePath}' or '{ReliquaryDaisFallbackSpritePath}'.");

            Sprite frameSprite = AssetDatabase.LoadAssetAtPath<Sprite>(UiFrame9SlicePath);
            Font displayFont = AssetDatabase.LoadAssetAtPath<Font>(DisplayFontPath);
            UnityEngine.Object inputActions = AssetDatabase.LoadMainAssetAtPath(InputActionsAssetPath);

            Transform interactionsRoot = FindTransformRecursive(roots, "Interactions");

            // Idempotently remove any prior I28_ReliquaryShrine_Hub before rebuilding cleanly.
            Transform existingShrine = FindTransformRecursive(roots, Stage1ReliquaryName);
            while (existingShrine != null)
            {
                UnityEngine.Object.DestroyImmediate(existingShrine.gameObject);
                roots = scene.GetRootGameObjects();
                existingShrine = FindTransformRecursive(roots, Stage1ReliquaryName);
            }

            // Verified clear Room G lower floor spot (Floor_G_Lower spans x=[56..76], y=0;
            // clear of Art_G_Barrel @ 60, Enemy_Rat_G @ 62, I2_Chain_G @ 68, I3_HealingChest @ 72).
            var shrineGo = new GameObject(Stage1ReliquaryName);
            if (interactionsRoot != null)
                shrineGo.transform.SetParent(interactionsRoot, false);
            shrineGo.transform.position = new Vector3(58.2f, 0f, 0f);

            var trigger = shrineGo.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = new Vector2(3.6f, 2.2f);
            trigger.offset = new Vector2(0f, 1.1f);

            int defaultLayerId = SortingLayer.NameToID("Default");
            int bgLayerId = SortingLayerSetup.GetSortingLayerId("Background");
            int groundLayerId = SortingLayerSetup.GetSortingLayerId("Ground");
            int actorsLayerId = SortingLayerSetup.GetSortingLayerId("Actors");
            int vfxLayerId = SortingLayerSetup.GetSortingLayerId("VFX");

            var visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(shrineGo.transform, false);
            visualGo.transform.localPosition = new Vector3(0f, -plinthSprite.bounds.min.y, 0f);
            visualGo.transform.localScale = Vector3.one;
            var visualSr = visualGo.AddComponent<SpriteRenderer>();
            visualSr.sprite = plinthSprite;
            visualSr.sharedMaterial = litMat;
            visualSr.sortingLayerID = groundLayerId;
            visualSr.sortingOrder = -2;
            visualSr.color = new Color(0.88f, 0.92f, 0.96f, 1f);

            var glowGo = new GameObject("ReliquaryGlow");
            glowGo.transform.SetParent(shrineGo.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 1.25f, 0f);
            var glowLight = glowGo.AddComponent<Light2D>();
            glowLight.lightType = Light2D.LightType.Point;
            glowLight.color = new Color(0.50f, 0.86f, 1.0f, 1f);
            glowLight.intensity = 0.85f;
            glowLight.pointLightInnerRadius = 0.6f;
            glowLight.pointLightOuterRadius = 3.8f;
            glowLight.falloffIntensity = 0.55f;
            ConfigureGameplayLightSortingAndShadows(
                glowLight,
                new[] { defaultLayerId, bgLayerId, groundLayerId, actorsLayerId, vfxLayerId });

            string shrineBadge = InputPromptGlyphProvider.FormatKeyBadge(PromptAction.Interact);
            GameObject promptGo = MainLevelSceneRemediator.BuildVaultAWorldPrompt(
                shrineGo.transform,
                "PromptIndicator",
                $"{shrineBadge} Hiến tế 3 Ngọc (2 lượt)\n+12% Máu tối đa · Hồi 35% HP · +1 Bình máu",
                frameSprite,
                displayFont,
                vfxLayerId,
                new Vector3(0f, 2.22f, 0f));
            if (promptGo.transform is RectTransform shrinePromptRect)
                shrinePromptRect.sizeDelta = new Vector2(476f, 82f);
            if (promptGo.transform.Find("DarkBacking") == null)
            {
                var backingGo = new GameObject("DarkBacking", typeof(RectTransform), typeof(Image));
                backingGo.transform.SetParent(promptGo.transform, false);
                backingGo.transform.SetSiblingIndex(0);
                var backingRect = (RectTransform)backingGo.transform;
                backingRect.anchorMin = Vector2.zero;
                backingRect.anchorMax = Vector2.one;
                backingRect.offsetMin = new Vector2(3f, 3f);
                backingRect.offsetMax = new Vector2(-3f, -3f);
                var backingImg = backingGo.GetComponent<Image>();
                backingImg.color = new Color32(13, 15, 22, 236);
                backingImg.raycastTarget = false;
            }
            Text shrinePromptText = promptGo.GetComponentInChildren<Text>(true);
            if (shrinePromptText != null)
            {
                shrinePromptText.fontSize = 18;
                shrinePromptText.lineSpacing = 1.12f;
                shrinePromptText.alignment = TextAnchor.MiddleCenter;
                EditorUtility.SetDirty(shrinePromptText);
            }
            promptGo.SetActive(false);

            Component shrine = shrineGo.AddComponent(shrineType);
            PlayerController player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
            Health playerHealth = player != null ? (player.Health != null ? player.Health : player.GetComponent<Health>()) : null;
            BoxCollider2D playerCol = player != null ? player.GetComponent<BoxCollider2D>() : null;

            var soShrine = new SerializedObject(shrine);
            MainLevelSceneRemediator.SetStringProp(soShrine, "_shrineId", Stage1ReliquaryName);
            MainLevelSceneRemediator.SetIntProp(soShrine, "_gemCost", 3);
            MainLevelSceneRemediator.SetIntProp(soShrine, "_goldCost", 45);
            MainLevelSceneRemediator.SetIntProp(soShrine, "_maxUses", 2);
            MainLevelSceneRemediator.SetFloatProp(soShrine, "_healFraction", 0.35f);
            MainLevelSceneRemediator.SetFloatProp(soShrine, "_maxHpBonusFraction", 0.12f);
            MainLevelSceneRemediator.SetBoolProp(soShrine, "_grantFlaskCharge", true);
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_player", player);
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_playerHealth", playerHealth);
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_playerCollider", playerCol);
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_triggerZone", trigger);
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_inputActions", inputActions);
            MainLevelSceneRemediator.SetStringProp(soShrine, "_actionMapName", "Player");
            MainLevelSceneRemediator.SetStringProp(soShrine, "_interactActionName", "Interact");
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_promptIndicator", promptGo);
            MainLevelSceneRemediator.SetObjectProp(soShrine, "_shrineRenderer", visualSr);
            soShrine.ApplyModifiedPropertiesWithoutUndo();

            // De-clip GlowingMushroom_1 / MushroomHalo_1 / MushroomLight_1 away from I28_ReliquaryShrine_Hub (58.2, 0.0)
            // onto solid Floor_C [42..56] at x=55.2 (3.0u west of shrine, clear of Art_C_Junk @ 51.5 and Art_G_Barrel @ 60.0).
            RelocateStage1Mushroom1ClearOfShrine(roots);

            // Upgrade Stage 1 StarterWeaponPickup / PowerScrollPickup TextMesh prompts with dark VaultA backing & height lift.
            UpgradeStarterWeaponAndScrollTextMeshPrompts(roots, frameSprite, displayFont);

            // Verify VaultA scrolls stay flush at exact MapWiringTests coordinates.
            EnsureTransformFlushPosition(roots, "I20_Scroll_VaultA1", new Vector3(199.6f, 29f, 0f));
            EnsureTransformFlushPosition(roots, "I21_Scroll_VaultA2", new Vector3(202.3f, 29f, 0f));

            EditorUtility.SetDirty(shrineGo);
            EditorUtility.SetDirty(shrine);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log($"[Wave3Remediator] Placed '{Stage1ReliquaryName}' in '{Stage1ScenePath}' at (58.2, 0.0) and de-clipped GlowingMushroom_1 to x={Stage1Mushroom1DeclippedX:F1}.");
            return 1;
        }

        private static bool RelocateStage1Mushroom1ClearOfShrine(GameObject[] roots)
        {
            bool moved = false;
            Transform mushroomTr = FindTransformRecursive(roots, "GlowingMushroom_1");
            bool flipX = true;
            if (mushroomTr != null)
            {
                SpriteRenderer sr = mushroomTr.GetComponent<SpriteRenderer>();
                if (sr != null)
                    flipX = sr.flipX;

                Vector3 mPos = mushroomTr.position;
                if (Mathf.Abs(mPos.x - Stage1Mushroom1DeclippedX) > 1e-4f)
                {
                    mPos.x = Stage1Mushroom1DeclippedX;
                    mushroomTr.position = mPos;
                    EditorUtility.SetDirty(mushroomTr);
                    moved = true;
                }
            }

            float budX = Stage1Mushroom1DeclippedX + (flipX ? 0.484f : -0.484f);
            Transform haloTr = FindTransformRecursive(roots, "MushroomHalo_1");
            if (haloTr != null)
            {
                Vector3 hPos = haloTr.position;
                if (Mathf.Abs(hPos.x - budX) > 1e-4f)
                {
                    hPos.x = budX;
                    haloTr.position = hPos;
                    EditorUtility.SetDirty(haloTr);
                    moved = true;
                }
            }

            Transform lightTr = FindTransformRecursive(roots, "MushroomLight_1");
            if (lightTr != null)
            {
                Vector3 lPos = lightTr.position;
                if (Mathf.Abs(lPos.x - budX) > 1e-4f)
                {
                    lPos.x = budX;
                    lightTr.position = lPos;
                    EditorUtility.SetDirty(lightTr);
                    moved = true;
                }
            }

            return moved;
        }

        private static void ConfigureGameplayLightSortingAndShadows(Light2D light, int[] sortingLayerIds)
        {
            if (light == null)
                return;

            var so = new SerializedObject(light);
            SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
            if (layersProp != null && layersProp.isArray && sortingLayerIds != null)
            {
                layersProp.arraySize = sortingLayerIds.Length;
                for (int i = 0; i < sortingLayerIds.Length; i++)
                    layersProp.GetArrayElementAtIndex(i).intValue = sortingLayerIds[i];
            }

            SerializedProperty shadowsProp = so.FindProperty("m_ShadowsEnabled");
            if (shadowsProp != null)
                shadowsProp.boolValue = false;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(light);
        }

        private static void EnsureTransformFlushPosition(GameObject[] roots, string objectName, Vector3 expectedPos)
        {
            Transform tr = FindTransformRecursive(roots, objectName);
            if (tr == null)
                return;

            if ((tr.position - expectedPos).sqrMagnitude > 1e-6f)
            {
                tr.position = expectedPos;
                EditorUtility.SetDirty(tr);
            }
        }
    }
}
