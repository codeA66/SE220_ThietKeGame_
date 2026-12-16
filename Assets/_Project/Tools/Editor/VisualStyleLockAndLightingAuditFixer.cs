using System;
using System.Collections.Generic;
using System.IO;
using DeadCells.HUD;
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
            "DeadCells/UI/Scroll Focus Blur",
            "Universal Render Pipeline/2D/Sprite-Unlit-Default",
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
    }
}
