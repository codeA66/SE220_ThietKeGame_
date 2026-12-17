using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DeadCells.Core;
using DeadCells.HUD;
using DeadCells.VFX;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace DeadCells.BossDeath.Editor
{
    /// <summary>
    /// Deterministic Unity asset importer and data builder for Boss Death (Adele) Encounter Phase 1.
    /// Configures 32 PPU point-filtered sprites and paired normal maps, builds materials, VFX definitions,
    /// AnimatorController clips, BossDeathData.asset from CDB + Adele_tracks.json, and global WebGL fonts.
    /// </summary>
    public static class BossDeathAssetImporter
    {
        private const float BossPixelsPerUnit = 32f;
        private const float ArenaTilePixelsPerUnit = 24f;
        private const float AdelePivotPx = 400f;
        private const float AdeleHalfHeightUnits = 132f / 64f; // 2.0625u
        private const float AnimationFps = 30f;
        private const string NormalSecondaryName = "_NormalMap";

        private const string DeathArtRoot = "Assets/_Project/Art/Characters/Bosses/Death";
        private const string ArenaArtRoot = "Assets/_Project/Art/Environment/DeathArena";
        private const string ArenaTilesRoot = ArenaArtRoot + "/Tiles";
        private const string ArenaBgRoot = ArenaArtRoot + "/Background";
        private const string SkeletonSkyPath = ArenaArtRoot + "/skeleton.png";
        private const string FontsRoot = "Assets/_Project/Art/Fonts";
        private const string BossFeatureRoot = "Assets/_Project/Features/BossDeath";
        private const string BossUiArtRoot = BossFeatureRoot + "/Art/UI";
        private const string BossAudioRoot = BossFeatureRoot + "/Audio";
        private const string BossDataRoot = BossFeatureRoot + "/Data";
        private const string BossVfxDataRoot = BossDataRoot + "/DeathVfxConfigs";
        private const string BossAnimRoot = BossFeatureRoot + "/Animations";
        private const string ReferenceFeedbackVfxRoot = "Assets/_Project/Art/VFX/ReferenceFeedback";
        private const string HudResourcesRoot = "Assets/_Project/Features/HUD/Resources";
        private const string PlayerHudPrefabPath = "Assets/_Project/Features/HUD/Prefabs/PlayerHUD.prefab";

        public const string BossFxAlphaMatPath = BossDataRoot + "/Mat_BossDeath_FxAlpha.mat";
        public const string BossParticle2DMatPath = BossDataRoot + "/Mat_BossDeath_Particle2D.mat";
        public const string DeathScytheAuraControllerPath = BossAnimRoot + "/DeathScythe_Aura.controller";

        private const string CleanVictoryHeading = "Tử Thần gục ngã!";
        private const string CleanVictoryDescription = "Tử Thần đã bị đánh bại. Chọn Chơi lại để bắt đầu lượt mới.";

        private static readonly Regex FrameSuffixRegex = new Regex(@"^(.+?)_?(\d+)$", RegexOptions.Compiled);

        private static readonly HashSet<string> ReadableSampleSprites = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            DeathArtRoot + "/Adele/idle_00.png",
            DeathArtRoot + "/AdeleSythe/lanceFaux_00.png",
            DeathArtRoot + "/AdeleSytheProjectile/lanceFaux_00.png"
        };

        private static readonly HashSet<string> LoopingClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "idle",
            "hacheMenu",
            "death_loop",
            "implosion_loop",
            "taunt_loop",
            "walk",
            "walkBack",
            "fauchageDown_charge",
            "fauchageUp_charge",
            "lanceFaux_charge",
            "lanceFauxDash_charge",
            "teteChercheuse_charge",
            "explosion_charge",
            "drain_load"
        };

        private static readonly HashSet<string> NonLoopingFxGhostClips = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fx_fog1",
            "fx_fog2",
            "fx_spectre1",
            "fx_spectre2"
        };

        // Exact 9-slice borders (L, B, R, T) matching all 12 crafted gothic UI sprites under Features/BossDeath/Art/UI
        private static readonly (string FileName, Vector4 Border, FilterMode Filter)[] GothicUiSpriteSpecs =
        {
            ("UI_BossBar_Frame.png", new Vector4(48f, 14f, 48f, 14f), FilterMode.Point),
            ("UI_BossBar_Fill.png", new Vector4(8f, 4f, 8f, 4f), FilterMode.Point),
            ("UI_BossBar_Trail.png", new Vector4(8f, 4f, 8f, 4f), FilterMode.Point),
            ("UI_BossBar_Notch.png", new Vector4(2f, 4f, 2f, 4f), FilterMode.Point),
            ("UI_BossBar_TitlePlate.png", new Vector4(48f, 8f, 48f, 8f), FilterMode.Point),
            ("UI_BossBar_Sheen.png", new Vector4(4f, 4f, 4f, 4f), FilterMode.Bilinear),
            ("UI_BossTitle_Ribbon.png", new Vector4(72f, 16f, 72f, 16f), FilterMode.Point),
            ("UI_DeathModal_Frame.png", new Vector4(48f, 48f, 48f, 48f), FilterMode.Point),
            ("UI_DeathModal_Crest.png", new Vector4(64f, 8f, 64f, 8f), FilterMode.Point),
            ("UI_DeathButton_Idle.png", new Vector4(32f, 14f, 32f, 14f), FilterMode.Point),
            ("UI_DeathButton_Focused.png", new Vector4(32f, 14f, 32f, 14f), FilterMode.Point),
            ("UI_Ulti_Vignette.png", Vector4.zero, FilterMode.Bilinear)
        };

        private static readonly (string Name, Rect Rect)[] SkeletonSkyRegions =
        {
            ("vortex", new Rect(2f, 1128f, 770f, 735f)),
            ("cloud0", new Rect(2f, 131f, 977f, 995f)),
            ("cloud1", new Rect(774f, 1128f, 472f, 766f)),
            ("cloud2", new Rect(981f, 131f, 811f, 592f)),
            ("cloud4", new Rect(1248f, 725f, 645f, 639f)),
            ("cloud5", new Rect(2f, 1865f, 194f, 181f))
        };

        private static readonly HashSet<string> ShortCombatSfxFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "purpleDLC_Death_scytheCharge01.wav",
            "purpleDLC_Death_scytheSmall_break.wav",
            "purpleDLC_Death_scytheSmall_spawn.wav",
            "purpleDLC_Death_soulShot_charge.wav",
            "purpleDLC_Death_soulShot_hit.wav",
            "purpleDLC_Death_soulShot_release.wav",
            "rtc_death_hook.wav",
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

        private static readonly HashSet<string> StreamingLoopMusicFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DeathArena_loop.ogg",
            "death_arena_amb.ogg",
            "mus_boss2_eclipse_loop_01.ogg",
            "mus_boss2_overdrive_stem_01.ogg",
            "amb_boss2_eclipse_storm_01.ogg"
        };

        private const string Phase2ArtRoot = DeathArtRoot + "/Phase2";
        private const string Phase2FramesRoot = Phase2ArtRoot + "/Frames";
        private const string Phase2VfxArtRoot = Phase2ArtRoot + "/Vfx";
        private const string Phase2UiArtRoot = Phase2ArtRoot + "/UI";
        private const string Phase2AudioRoot = BossAudioRoot + "/Phase2";
        private const string Phase2AnimRoot = BossAnimRoot + "/Phase2";
        private const string Phase2DataPath = BossDataRoot + "/BossDeathPhase2Data.asset";
        private const string Phase2LutPath = BossDataRoot + "/Pal_BossDeathP2_LUT.png";
        private const string Phase2AtlasPath = Phase2ArtRoot + "/Atlas_BossDeath_Phase2.spriteatlasv2";
        private const string Phase2ControllerPath = Phase2AnimRoot + "/BossDeathP2.controller";
        private const string Phase2SpriteManifestRelPath = "tools/phase2_sprite_manifest.json";
        private const int OomUnloadBatchSize = 200;

        public const string Phase2FxAlphaMatPath = BossDataRoot + "/Mat_BossDeathP2_FxAlpha.mat";
        public const string Phase2DarkBackingMatPath = BossDataRoot + "/Mat_BossDeathP2_DarkBacking.mat";
        public const string Phase2DashedRailMatPath = BossDataRoot + "/Mat_BossDeathP2_DashedRail.mat";
        public const string Phase2CrownDissolveMatPath = BossDataRoot + "/Mat_BossDeathP2_CrownDissolveLit2D.mat";

        [MenuItem("Tools/DeadCells/BossDeath/Import Assets & Build Data")]
        public static void ImportAll()
        {
            EnsureFolderHierarchy(BossDataRoot);
            EnsureFolderHierarchy(BossVfxDataRoot);
            EnsureFolderHierarchy(BossAnimRoot);
            EnsureFolderHierarchy(HudResourcesRoot);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureTexturesAndNormals();
            ConfigureSkeletonSkyAtlas();
            ConfigureGothicUiSprites();
            ConfigureBossDeathAudioImporters();

            Dictionary<string, object> cdbExtract = LoadCdbExtract();
            Color32 fleshColor = ExtractFleshColor(cdbExtract);

            BuildMaterials(fleshColor);
            BuildAnimations();
            Dictionary<string, VfxDefinition> vfxMap = BuildVfxDefinitions();
            BuildBossDeathDataAsset(cdbExtract, fleshColor, vfxMap);
            ImportPhase1CorpseProneAndDustAssets();
            WireGlobalWebGlFonts();

            DeleteLegacyPhase2AssetsFromManifest();
            BossDeathPhase2TextureConfig.ConfigurePhase2Textures();
            ImportPhase2AssetsInternal();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnloadEditorMemory();
            GameDebug.Log("BossDeathAssetImporter.ImportAll completed cleanly.", LogTopic.Gameplay);
        }

        [MenuItem("Tools/DeadCells/BossDeath/Import Phase 2 Assets Only")]
        public static void ImportPhase2AssetsFromCli()
        {
            EnsureFolderHierarchy(BossDataRoot);
            EnsureFolderHierarchy(BossVfxDataRoot);
            EnsureFolderHierarchy(Phase2AnimRoot);

            DeleteLegacyPhase2AssetsFromManifest();
            BossDeathPhase2TextureConfig.ConfigurePhase2Textures();
            ConfigureBossDeathAudioImporters();
            ImportPhase2AssetsInternal();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnloadEditorMemory();
            GameDebug.Log("BossDeathAssetImporter.ImportPhase2AssetsFromCli completed cleanly.", LogTopic.Gameplay);
        }

        [MenuItem("Tools/DeadCells/BossDeath/Import Round 2 Playtest Assets (Prone Corpse + Dust)")]
        public static void ImportRound2PlaytestAssetsFromCli()
        {
            EnsureFolderHierarchy(BossDataRoot);
            EnsureFolderHierarchy(BossVfxDataRoot);
            EnsureFolderHierarchy(BossAnimRoot);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportPhase1CorpseProneAndDustAssets();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnloadEditorMemory();
            GameDebug.Log("BossDeathAssetImporter.ImportRound2PlaytestAssetsFromCli completed cleanly.", LogTopic.Gameplay);
        }

        private const string Phase1CorpseProneArtRoot = DeathArtRoot + "/CorpseProne";

        public static void ImportPhase1CorpseProneAndDustAssets()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullFolder = Path.Combine(projectRoot, Phase1CorpseProneArtRoot.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(fullFolder))
            {
                return;
            }

            string[] pngFiles = Directory.GetFiles(fullFolder, "*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(pngFiles, StringComparer.OrdinalIgnoreCase);

            // Normalize legacy *_n.png corpse normals to *_normal.png via AssetDatabase.MoveAsset
            // so AGS media-check classifies them as pbr_map (matching Phase2 *_normal.png convention).
            bool movedAnyLegacyNormal = false;
            for (int i = 0; i < pngFiles.Length; i++)
            {
                string assetPath = pngFiles[i].Substring(projectRoot.Length + 1).Replace('\\', '/');
                if (assetPath.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                {
                    string targetNormalPath = assetPath.Substring(0, assetPath.Length - "_n.png".Length) + "_normal.png";
                    string moveError = AssetDatabase.MoveAsset(assetPath, targetNormalPath);
                    if (string.IsNullOrEmpty(moveError))
                    {
                        movedAnyLegacyNormal = true;
                    }
                }
            }

            if (movedAnyLegacyNormal)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                pngFiles = Directory.GetFiles(fullFolder, "*.png", SearchOption.TopDirectoryOnly);
                Array.Sort(pngFiles, StringComparer.OrdinalIgnoreCase);
            }

            var diffuseNormalPairs = new List<(string diffusePath, string normalPath)>();

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < pngFiles.Length; i++)
                {
                    string assetPath = pngFiles[i].Substring(projectRoot.Length + 1).Replace('\\', '/');
                    if (AssetImporter.GetAtPath(assetPath) is not TextureImporter importer)
                    {
                        continue;
                    }

                    bool isNormalMap =
                        assetPath.EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase) ||
                        assetPath.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase);
                    bool changed = false;

                    if (isNormalMap)
                    {
                        if (importer.textureType != TextureImporterType.NormalMap)
                        {
                            importer.textureType = TextureImporterType.NormalMap;
                            changed = true;
                        }

                        if (importer.convertToNormalmap)
                        {
                            importer.convertToNormalmap = false;
                            changed = true;
                        }

                        if (importer.sRGBTexture)
                        {
                            importer.sRGBTexture = false;
                            changed = true;
                        }

                        if (importer.filterMode != FilterMode.Point)
                        {
                            importer.filterMode = FilterMode.Point;
                            changed = true;
                        }

                        if (importer.mipmapEnabled)
                        {
                            importer.mipmapEnabled = false;
                            changed = true;
                        }

                        if (importer.maxTextureSize != 2048)
                        {
                            importer.maxTextureSize = 2048;
                            changed = true;
                        }

                        if (importer.npotScale != TextureImporterNPOTScale.None)
                        {
                            importer.npotScale = TextureImporterNPOTScale.None;
                            changed = true;
                        }

                        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                        {
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            changed = true;
                        }

                        changed |= ApplyCorpsePlatformSettings(importer, isNormalMap: true);
                    }
                    else
                    {
                        if (importer.textureType != TextureImporterType.Sprite)
                        {
                            importer.textureType = TextureImporterType.Sprite;
                            changed = true;
                        }

                        if (importer.spriteImportMode != SpriteImportMode.Single)
                        {
                            importer.spriteImportMode = SpriteImportMode.Single;
                            changed = true;
                        }

                        if (!Mathf.Approximately(importer.spritePixelsPerUnit, 32f))
                        {
                            importer.spritePixelsPerUnit = 32f;
                            changed = true;
                        }

                        if (importer.filterMode != FilterMode.Point)
                        {
                            importer.filterMode = FilterMode.Point;
                            changed = true;
                        }

                        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                        {
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            changed = true;
                        }

                        if (importer.mipmapEnabled)
                        {
                            importer.mipmapEnabled = false;
                            changed = true;
                        }

                        if (importer.maxTextureSize != 2048)
                        {
                            importer.maxTextureSize = 2048;
                            changed = true;
                        }

                        if (importer.npotScale != TextureImporterNPOTScale.None)
                        {
                            importer.npotScale = TextureImporterNPOTScale.None;
                            changed = true;
                        }

                        if (!importer.alphaIsTransparency)
                        {
                            importer.alphaIsTransparency = true;
                            changed = true;
                        }

                        var settings = new TextureImporterSettings();
                        importer.ReadTextureSettings(settings);
                        if (settings.spriteAlignment != (int)SpriteAlignment.BottomCenter ||
                            (settings.spritePivot - new Vector2(0.5f, 0f)).sqrMagnitude > 0.0001f)
                        {
                            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
                            settings.spritePivot = new Vector2(0.5f, 0f);
                            importer.SetTextureSettings(settings);
                            changed = true;
                        }

                        changed |= ApplyCorpsePlatformSettings(importer, isNormalMap: false);

                        string siblingNormalPath = assetPath.Substring(0, assetPath.Length - 4) + "_normal.png";
                        if (!File.Exists(Path.Combine(projectRoot, siblingNormalPath.Replace('/', Path.DirectorySeparatorChar))))
                        {
                            siblingNormalPath = assetPath.Substring(0, assetPath.Length - 4) + "_n.png";
                        }

                        if (File.Exists(Path.Combine(projectRoot, siblingNormalPath.Replace('/', Path.DirectorySeparatorChar))))
                        {
                            diffuseNormalPairs.Add((assetPath, siblingNormalPath));
                        }
                    }

                    if (changed)
                    {
                        importer.SaveAndReimport();
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            if (diffuseNormalPairs.Count > 0)
            {
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = 0; i < diffuseNormalPairs.Count; i++)
                    {
                        Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(diffuseNormalPairs[i].normalPath);
                        if (normalTex != null)
                        {
                            BindSecondaryNormalTexture(diffuseNormalPairs[i].diffusePath, normalTex);
                        }
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            // 1. Build 6-frame prone wind-sway loop clip and wire state "death_prone_loop" into Boss_Death.controller
            List<Sprite> proneFrames = LoadSpritesMatching(Phase1CorpseProneArtRoot, "spr_bossdeath_p1_corpse_prone_");
            if (proneFrames.Count > 0)
            {
                AnimationClip proneClip = CreateOrUpdateSpriteClip(
                    $"{BossAnimRoot}/BossDeath_death_prone_loop.anim",
                    "BossDeath_death_prone_loop",
                    proneFrames,
                    fps: 6f,
                    loop: true);

                string controllerPath = BossAnimRoot + "/Boss_Death.controller";
                AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                if (controller != null)
                {
                    AnimatorStateMachine sm = controller.layers[0].stateMachine;
                    AnimatorState targetState = null;
                    ChildAnimatorState[] childStates = sm.states;
                    for (int i = 0; i < childStates.Length; i++)
                    {
                        if (string.Equals(childStates[i].state.name, DeathAnimatorBridge.DeathProneLoopStateName, StringComparison.Ordinal))
                        {
                            targetState = childStates[i].state;
                            break;
                        }
                    }

                    if (targetState == null)
                    {
                        targetState = sm.AddState(DeathAnimatorBridge.DeathProneLoopStateName, new Vector3(260f, -110f, 0f));
                    }

                    targetState.motion = proneClip;
                    targetState.speed = 1.0f;
                    EditorUtility.SetDirty(controller);
                }
            }

            // 2. Build 10-frame bilateral ground impact dust VFX and wire onto BossDeathData._vfx._corpseImpactDustVfx
            List<Sprite> dustFrames = LoadSpritesMatching(Phase1CorpseProneArtRoot, "spr_bossdeath_p1_corpse_dust_");
            if (dustFrames.Count > 0)
            {
                Material fxAlphaMat = AssetDatabase.LoadAssetAtPath<Material>(BossFxAlphaMatPath);
                VfxDefinition dustDef = CreateOrUpdateVfx(
                    "Vfx_Death_CorpseImpactDust",
                    dustFrames,
                    fps: 24f,
                    sortingOrder: 16,
                    materialOverride: fxAlphaMat,
                    prewarmCount: 2);

                BossDeathData p1Data = AssetDatabase.LoadAssetAtPath<BossDeathData>(BossDataRoot + "/BossDeathData.asset");
                if (p1Data != null && dustDef != null)
                {
                    var soData = new SerializedObject(p1Data);
                    SerializedProperty vfxProp = soData.FindProperty("_vfx");
                    if (vfxProp != null)
                    {
                        SetObjectRefRelative(vfxProp, "_corpseImpactDustVfx", dustDef);
                    }

                    soData.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(p1Data);
                }
            }
        }

        private static bool ApplyCorpsePlatformSettings(TextureImporter importer, bool isNormalMap)
        {
            const int targetMaxSize = 2048;
            TextureImporterFormat standaloneFormat = isNormalMap
                ? TextureImporterFormat.Automatic
                : TextureImporterFormat.BC7;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");

            bool standaloneDirty =
                !standalone.overridden ||
                standalone.maxTextureSize != targetMaxSize ||
                standalone.textureCompression != TextureImporterCompression.CompressedHQ ||
                standalone.format != standaloneFormat ||
                standalone.compressionQuality != 100;

            bool webglDirty =
                !webgl.overridden ||
                webgl.maxTextureSize != targetMaxSize ||
                webgl.textureCompression != TextureImporterCompression.CompressedHQ ||
                webgl.format != TextureImporterFormat.Automatic ||
                webgl.compressionQuality != 100;

            if (!standaloneDirty && !webglDirty)
            {
                return false;
            }

            standalone.overridden = true;
            standalone.maxTextureSize = targetMaxSize;
            standalone.textureCompression = TextureImporterCompression.CompressedHQ;
            standalone.format = standaloneFormat;
            standalone.compressionQuality = 100;
            importer.SetPlatformTextureSettings(standalone);

            webgl.overridden = true;
            webgl.maxTextureSize = targetMaxSize;
            webgl.textureCompression = TextureImporterCompression.CompressedHQ;
            webgl.format = TextureImporterFormat.Automatic;
            webgl.compressionQuality = 100;
            importer.SetPlatformTextureSettings(webgl);

            return true;
        }

        private static Dictionary<string, object> LoadPhase2SpriteManifest()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string manifestPath = Path.Combine(projectRoot, Phase2SpriteManifestRelPath);
            if (!File.Exists(manifestPath))
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Missing Phase 2 sprite manifest at '{Phase2SpriteManifestRelPath}'.");
            }

            Dictionary<string, object> manifest = ParseJsonObject(File.ReadAllText(manifestPath));
            if (manifest == null)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Failed to parse '{Phase2SpriteManifestRelPath}'.");
            }

            return manifest;
        }

        private static void DeleteLegacyPhase2AssetsFromManifest()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string manifestPath = Path.Combine(projectRoot, Phase2SpriteManifestRelPath);
            if (!File.Exists(manifestPath))
            {
                return;
            }

            Dictionary<string, object> manifest = ParseJsonObject(File.ReadAllText(manifestPath));
            if (manifest == null ||
                !manifest.TryGetValue("legacy_pngs_to_delete", out object listObj) ||
                !(listObj is List<object> legacyList) ||
                legacyList.Count == 0)
            {
                return;
            }

            int deletedCount = 0;
            for (int i = 0; i < legacyList.Count; i++)
            {
                if (!(legacyList[i] is string rawPath) || string.IsNullOrEmpty(rawPath))
                {
                    continue;
                }

                string assetPath = rawPath.Replace('\\', '/');
                bool exists = !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath)) ||
                              File.Exists(Path.Combine(projectRoot, assetPath));
                if (!exists)
                {
                    continue;
                }

                if (AssetDatabase.DeleteAsset(assetPath))
                {
                    deletedCount++;
                }
            }

            if (deletedCount > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                UnloadEditorMemory();
                GameDebug.Log($"BossDeathAssetImporter: deleted {deletedCount} legacy Phase 2 assets cleanly via AssetDatabase.", LogTopic.Gameplay);
            }
        }

        private static void ImportPhase2AssetsInternal()
        {
            EnsureFolderHierarchy(BossDataRoot);
            EnsureFolderHierarchy(BossVfxDataRoot);
            EnsureFolderHierarchy(Phase2AnimRoot);

            Dictionary<string, object> manifest = LoadPhase2SpriteManifest();

            // 1. Build Phase 2 materials (DissolveLit2D, CrownDissolveLit2D, LightningArc2D, Additive, FxAlpha, DarkBacking, DashedRail, ShardsLut2D)
            Shader dissolveShader = Shader.Find("DeadCells/BossMetamorphosisDissolve2D");
            if (dissolveShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/BossMetamorphosisDissolve2D'.");
            }

            Material dissolveMat = CreateOrUpdateMaterial(
                BossDataRoot + "/Mat_BossDeathP2_DissolveLit2D.mat",
                "Mat_BossDeathP2_DissolveLit2D",
                dissolveShader);
            dissolveMat.SetColor("_FleshColor", new Color(0.851f, 0.655f, 0.290f, 1f));
            dissolveMat.SetColor("_EdgeColorInner", new Color(2.10f, 1.48f, 0.42f, 1f));
            dissolveMat.SetColor("_EdgeColorOuter", new Color(1.65f, 0.28f, 0.34f, 1f));
            dissolveMat.SetFloat("_DissolveAmount", 0f);
            dissolveMat.SetFloat("_EdgeWidth", 0.12f);
            dissolveMat.SetFloat("_NoiseScale", 24f);
            dissolveMat.SetFloat("_DissolveHeight", 5.5f);
            dissolveMat.SetFloat("_VerticalBias", 0.35f);
            dissolveMat.SetFloat("_SelfLitWeight", 0.48f);
            dissolveMat.SetFloat("_Flash", 0f);
            dissolveMat.SetColor("_FlashColor", Color.white);
            EditorUtility.SetDirty(dissolveMat);

            Material crownDissolveMat = CreateOrUpdateMaterial(
                Phase2CrownDissolveMatPath,
                "Mat_BossDeathP2_CrownDissolveLit2D",
                dissolveShader);
            crownDissolveMat.SetColor("_FleshColor", new Color(0.851f, 0.655f, 0.290f, 1f));
            crownDissolveMat.SetColor("_EdgeColorInner", new Color(2.10f, 1.48f, 0.42f, 1f));
            crownDissolveMat.SetColor("_EdgeColorOuter", new Color(1.65f, 0.28f, 0.34f, 1f));
            crownDissolveMat.SetFloat("_DissolveAmount", 0f);
            crownDissolveMat.SetFloat("_EdgeWidth", 0.12f);
            crownDissolveMat.SetFloat("_NoiseScale", 16.0f);
            crownDissolveMat.SetFloat("_DissolveHeight", 1.5f);
            crownDissolveMat.SetFloat("_VerticalBias", 0.35f);
            crownDissolveMat.SetFloat("_SelfLitWeight", 0.48f);
            crownDissolveMat.SetFloat("_Flash", 0f);
            crownDissolveMat.SetColor("_FlashColor", Color.white);
            EditorUtility.SetDirty(crownDissolveMat);

            Shader lightningArcShader = Shader.Find("DeadCells/StormLightningArc2D");
            if (lightningArcShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/StormLightningArc2D'.");
            }

            Material lightningArcMat = CreateOrUpdateMaterial(
                BossDataRoot + "/Mat_BossDeathP2_LightningArc2D.mat",
                "Mat_BossDeathP2_LightningArc2D",
                lightningArcShader);
            lightningArcMat.SetColor("_CoreColor", new Color(2.15f, 1.92f, 1.15f, 1f));
            lightningArcMat.SetColor("_CoronaColor", new Color(1.60f, 0.34f, 0.42f, 1f));
            lightningArcMat.SetFloat("_Amplitude", 0.14f);
            lightningArcMat.SetFloat("_Segments", 14f);
            lightningArcMat.SetFloat("_CoreWidth", 0.055f);
            lightningArcMat.SetFloat("_CoronaWidth", 0.24f);
            lightningArcMat.SetFloat("_JitterHz", 2.5f);
            lightningArcMat.SetFloat("_Intensity", 1f);
            lightningArcMat.SetFloat("_PixelSteps", 24f);
            EditorUtility.SetDirty(lightningArcMat);

            Shader emissiveShader = Shader.Find("DeadCells/EmissiveHdr2D");
            if (emissiveShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/EmissiveHdr2D'.");
            }

            Material addMatP2 = CreateOrUpdateMaterial(
                BossDataRoot + "/Mat_BossDeathP2_Additive.mat",
                "Mat_BossDeathP2_Additive",
                emissiveShader);
            addMatP2.SetColor("_EmissionColor", Color.white);
            addMatP2.SetFloat("_PulseSpeed", 0f);
            addMatP2.SetFloat("_PulseAmount", 0f);
            addMatP2.SetFloat("_DstBlend", (float)BlendMode.One);
            EditorUtility.SetDirty(addMatP2);

            Material darkBackingMatP2 = CreateOrUpdateMaterial(
                Phase2DarkBackingMatPath,
                "Mat_BossDeathP2_DarkBacking",
                emissiveShader);
            darkBackingMatP2.SetColor("_EmissionColor", Color.white);
            darkBackingMatP2.SetFloat("_PulseSpeed", 0f);
            darkBackingMatP2.SetFloat("_PulseAmount", 0f);
            darkBackingMatP2.SetFloat("_DstBlend", 10f); // BlendMode.OneMinusSrcAlpha
            EditorUtility.SetDirty(darkBackingMatP2);

            Texture2D dashedRailTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Phase2ArtRoot + "/tex_p2_dashed_rail_8x32.png");
            if (dashedRailTex == null)
            {
                throw new InvalidOperationException($"Missing Phase 2 dashed rail texture at '{Phase2ArtRoot}/tex_p2_dashed_rail_8x32.png'.");
            }

            Material dashedRailMatP2 = CreateOrUpdateMaterial(
                Phase2DashedRailMatPath,
                "Mat_BossDeathP2_DashedRail",
                emissiveShader);
            dashedRailMatP2.SetTexture("_MainTex", dashedRailTex);
            dashedRailMatP2.SetColor("_EmissionColor", Color.white);
            dashedRailMatP2.SetFloat("_PulseSpeed", 0f);
            dashedRailMatP2.SetFloat("_PulseAmount", 0f);
            dashedRailMatP2.SetFloat("_DstBlend", 10f); // BlendMode.OneMinusSrcAlpha
            EditorUtility.SetDirty(dashedRailMatP2);

            Shader fxAlphaShader = Shader.Find("DeadCells/BossDeathFxAlpha2D");
            if (fxAlphaShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/BossDeathFxAlpha2D'.");
            }

            Material fxAlphaMatP2 = CreateOrUpdateMaterial(
                Phase2FxAlphaMatPath,
                "Mat_BossDeathP2_FxAlpha",
                fxAlphaShader);
            fxAlphaMatP2.SetColor("_GlowInnerColor", new Color(2.15f, 1.88f, 1.10f, 1f));
            fxAlphaMatP2.SetColor("_GlowOuterColor", new Color(1.95f, 0.22f, 0.32f, 1f));
            fxAlphaMatP2.SetFloat("_GlowIntensity", 1.15f);
            fxAlphaMatP2.SetFloat("_GlowSpread", 1.5f);
            fxAlphaMatP2.SetFloat("_WhiteHdrBoost", 1.45f);
            fxAlphaMatP2.SetFloat("_WhiteThreshold", 0.85f);
            EditorUtility.SetDirty(fxAlphaMatP2);

            Shader paletteLitShader = Shader.Find("DeadCells/PaletteSwapLit2D");
            if (paletteLitShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/PaletteSwapLit2D'.");
            }

            Texture2D lutTex = AssetDatabase.LoadAssetAtPath<Texture2D>(Phase2LutPath);
            if (lutTex == null)
            {
                throw new InvalidOperationException($"Missing flipped Phase 2 LUT texture at '{Phase2LutPath}'.");
            }

            Material shardsLutMat = CreateOrUpdateMaterial(
                BossDataRoot + "/Mat_BossDeathP2_ShardsLut2D.mat",
                "Mat_BossDeathP2_ShardsLut2D",
                paletteLitShader);
            shardsLutMat.SetTexture("_PaletteTex", lutTex);
            shardsLutMat.SetFloat("_PaletteRow", 2f); // Stage 2A in Unity UV row order [Dormant=0, Awakening=1, Stage2A=2, Stage2B=3]
            shardsLutMat.SetFloat("_PaletteRows", 4f);
            shardsLutMat.SetFloat("_SelfLitWeight", 0.58f);
            shardsLutMat.SetFloat("_Flash", 0f);
            EditorUtility.SetDirty(shardsLutMat);

            // 2. Build all 24 non-uniform Sakurai-timed Phase 2 clips + BossDeathP2.controller with Exit transitions
            BuildPhase2ClipsAndController(manifest);
            UnloadEditorMemory();

            // 3. Build all 8 pixel VfxDefinitions (un-atlased Vfx/* folders binding Mat_BossDeathP2_FxAlpha)
            Dictionary<string, VfxDefinition> p2VfxMap = BuildPhase2VfxDefinitions(manifest, fxAlphaMatP2);
            VfxDefinition vfxSlashes = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_Slashes");
            VfxDefinition vfxDiveSlam = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_DiveSlam");
            VfxDefinition vfxCrossSlash = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_CrossSlash");
            VfxDefinition vfxLightningSparks = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_LightningSparks");
            VfxDefinition vfxTelegraphs = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_Telegraphs");
            VfxDefinition vfxDissolveAsh = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_DissolveAsh");
            VfxDefinition vfxTrueShatter = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_TrueShatter");
            VfxDefinition vfxOverdriveWave = RequirePhase2Vfx(p2VfxMap, "Vfx_P2_OverdriveWave");
            UnloadEditorMemory();

            // 4. Populate BossDeathPhase2Data.asset (all 30 clips, 8 mats, 8 VFX, sprites, timing knobs, Rhythm Pair floor, 6 skills)
            BossDeathPhase2Data data = AssetDatabase.LoadAssetAtPath<BossDeathPhase2Data>(Phase2DataPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<BossDeathPhase2Data>();
                AssetDatabase.CreateAsset(data, Phase2DataPath);
            }

            AudioClip plungeWarn = LoadPhase2Audio("sfx_boss2_plunge_warn_01.wav");
            AudioClip plungeSlam = LoadPhase2Audio("sfx_boss2_plunge_slam_01.wav");
            AudioClip shockwaveCrawl = LoadPhase2Audio("sfx_boss2_shockwave_crawl_01.wav");
            AudioClip lightningWarn = LoadPhase2Audio("sfx_boss2_lightning_warn_01.wav");
            AudioClip lightningStrikeA = LoadPhase2Audio("sfx_boss2_lightning_strike_01.wav");
            AudioClip lightningStrikeB = LoadPhase2Audio("sfx_boss2_lightning_strike_02.wav");
            AudioClip blinkCharge = LoadPhase2Audio("sfx_boss2_blink_charge_01.wav");
            AudioClip blinkSlash = LoadPhase2Audio("sfx_boss2_blink_slash_01.wav");
            AudioClip crossRendCast = LoadPhase2Audio("sfx_boss2_crossrend_cast_01.wav");
            AudioClip shardShatter = LoadPhase2Audio("sfx_boss2_shard_shatter_01.wav");
            AudioClip supernovaCharge = LoadPhase2Audio("sfx_boss2_supernova_charge_01.wav");
            AudioClip supernovaRelease = LoadPhase2Audio("sfx_boss2_supernova_release_01.wav");
            AudioClip interruptStagger = LoadPhase2Audio("sfx_boss2_interrupt_stagger_01.wav");

            data.Audio.SetEditorTimingKnobs(1.60f, 0.05f);
            data.Audio.SetEditorMusicAndVo(
                eclipseIntroMusic: LoadPhase2Audio("mus_boss2_eclipse_intro_01.ogg"),
                eclipseLoopMusic: LoadPhase2Audio("mus_boss2_eclipse_loop_01.ogg"),
                overdriveStemMusic: LoadPhase2Audio("mus_boss2_overdrive_stem_01.ogg"),
                eclipseStormAmbience: LoadPhase2Audio("amb_boss2_eclipse_storm_01.ogg"),
                ambushMockVo: LoadPhase2Audio("vo_boss2_ambush_mock_01.wav"),
                awakeningRoarVo: LoadPhase2Audio("vo_boss2_awakening_roar_01.wav"),
                overdriveScreamVo: LoadPhase2Audio("vo_boss2_overdrive_scream_01.wav"),
                finalDeathVo: LoadPhase2Audio("vo_boss2_final_death_01.wav"));

            data.Audio.SetEditorCutsceneAndCombatSfx(
                falseVictoryTremorSfx: LoadPhase2Audio("sfx_boss2_falsevic_tremor_01.wav"),
                doorSlamSfx: LoadPhase2Audio("sfx_boss2_door_slam_01.wav"),
                corpseLevitateSfx: LoadPhase2Audio("sfx_boss2_corpse_levitate_01.wav"),
                heartbeatRiserSfx: LoadPhase2Audio("sfx_boss2_heartbeat_riser_01.wav"),
                eclipseDropSfx: LoadPhase2Audio("sfx_boss2_eclipse_drop_01.wav"),
                overdriveShiftSfx: LoadPhase2Audio("sfx_boss2_overdrive_shift_01.wav"),
                eclipseShatterSfx: LoadPhase2Audio("sfx_boss2_eclipse_shatter_01.wav"),
                crownDropSfx: LoadPhase2Audio("sfx_boss2_crown_drop_01.wav"),
                trueVictorySfx: LoadPhase2Audio("sfx_boss2_true_victory_01.wav"),
                plungeWarnSfx: plungeWarn,
                plungeSlamSfx: plungeSlam,
                shockwaveCrawlSfx: shockwaveCrawl,
                lightningWarnSfx: lightningWarn,
                lightningStrikeSfxA: lightningStrikeA,
                lightningStrikeSfxB: lightningStrikeB,
                blinkChargeSfx: blinkCharge,
                blinkSlashSfx: blinkSlash,
                crossRendCastSfx: crossRendCast,
                shardShatterSfx: shardShatter,
                supernovaChargeSfx: supernovaCharge,
                supernovaReleaseSfx: supernovaRelease,
                interruptStaggerSfx: interruptStagger);

            data.Vfx.SetEditorAssets(
                dissolveLitMaterial: dissolveMat,
                lightningArcMaterial: lightningArcMat,
                additiveMaterial: addMatP2,
                shardsLutMaterial: shardsLutMat,
                lightningSparksVfx: vfxLightningSparks,
                dissolveAshVfx: vfxDissolveAsh,
                trueShatterVfx: vfxTrueShatter,
                slashesVfx: vfxSlashes,
                telegraphsVfx: vfxTelegraphs);

            data.Vfx.SetEditorExtendedVfxAndMaterials(
                diveSlamVfx: vfxDiveSlam,
                crossSlashVfx: vfxCrossSlash,
                overdriveWaveVfx: vfxOverdriveWave,
                fxAlphaMaterial: fxAlphaMatP2,
                darkBackingMaterial: darkBackingMatP2,
                dashedRailMaterial: dashedRailMatP2,
                crownDissolveMaterial: crownDissolveMat);

            string telegraphsArtDir = Phase2VfxArtRoot + "/Telegraphs";
            Sprite[] crownPropFrames = LoadSlicedSheetSprites("spr_bossdeath_p2_crown_prop_01.png").ToArray();
            Sprite[] vitalityRemnantFrames = LoadSlicedSheetSprites("spr_bossdeath_vitality_remnant_01.png").ToArray();
            Sprite[] plasmaCrescentFrames =
            {
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_plasma_crescent_00.png"),
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_plasma_crescent_01.png"),
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_plasma_crescent_02.png"),
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_plasma_crescent_03.png"),
            };
            Sprite[] groundShockwaveFrames =
            {
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_ground_shockwave_00.png"),
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_ground_shockwave_01.png"),
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_ground_shockwave_02.png"),
                LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_ground_shockwave_03.png"),
            };

            data.Vfx.SetEditorSprites(
                crownPropFrames: crownPropFrames,
                vitalityRemnantFrames: vitalityRemnantFrames,
                plasmaCrescentFrames: plasmaCrescentFrames,
                groundShockwaveFrames: groundShockwaveFrames,
                telegraphChevronSprite: LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_telegraph_chevron.png"),
                telegraphStarburstSprite: LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_telegraph_starburst.png"),
                telegraphHatchedDiscSprite: LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_telegraph_hatched_disc.png"),
                telegraphSafeRingSprite: LoadRequiredPhase2Sprite($"{telegraphsArtDir}/vfx_p2_telegraph_safe_ring.png"),
                stormPipFrameSprite: LoadRequiredPhase2Sprite($"{Phase2UiArtRoot}/UI_StormPip_Frame.png"),
                stormPipFillSprite: LoadRequiredPhase2Sprite($"{Phase2UiArtRoot}/UI_StormPip_Fill.png"),
                stormPipGlowSprite: LoadRequiredPhase2Sprite($"{Phase2UiArtRoot}/UI_StormPip_Glow.png"),
                neutralFogBandSprite: LoadRequiredPhase2Sprite($"{Phase2ArtRoot}/tex_deatharena_fogband_neutral.png"));

            data.GuillotineDive.SetEditorAssets(plungeWarn, plungeSlam, shockwaveCrawl, vfxTelegraphs, vfxDiveSlam);
            data.SpireLattice.SetEditorAssets(lightningWarn, lightningStrikeA, lightningStrikeB, vfxTelegraphs, vfxLightningSparks);
            data.BlinkReap.SetEditorAssets(blinkCharge, blinkSlash, blinkSlash, vfxTelegraphs, vfxSlashes);
            data.CrossRend.SetEditorAssets(lightningWarn, crossRendCast, crossRendCast, vfxTelegraphs, vfxCrossSlash);
            data.VoltaicLance.SetEditorAssets(lightningWarn, blinkSlash, plungeSlam, vfxTelegraphs, vfxSlashes);
            data.EclipseJudgement.SetEditorAssets(supernovaCharge, supernovaRelease, lightningStrikeB, vfxTelegraphs, vfxLightningSparks);

            // Enforce >= MinSafeRhythmBreathGapSeconds (0.22f) breath gap across all Rhythm Pairs
            float minSafeBreath = DeathPhase2AiDirector.MinSafeRhythmBreathGapSeconds;
            var soData = new SerializedObject(data);
            SerializedProperty globalBreathProp = soData.FindProperty("_rhythmPairBreathGapSeconds");
            if (globalBreathProp != null && globalBreathProp.floatValue < minSafeBreath)
            {
                globalBreathProp.floatValue = minSafeBreath;
            }

            SerializedProperty rhythmPairsProp = soData.FindProperty("_rhythmPairs");
            if (rhythmPairsProp != null && rhythmPairsProp.isArray)
            {
                for (int i = 0; i < rhythmPairsProp.arraySize; i++)
                {
                    SerializedProperty entry = rhythmPairsProp.GetArrayElementAtIndex(i);
                    SerializedProperty gapProp = entry.FindPropertyRelative("_breathGapSeconds");
                    if (gapProp != null && gapProp.floatValue < minSafeBreath)
                    {
                        gapProp.floatValue = minSafeBreath;
                    }
                }
            }

            soData.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);

            // 5. Tight SpriteAtlasV2 for hero frames, sRGB props & UI ONLY (NEVER un-atlased Vfx/ or linear LUT shards!)
            BuildPhase2SpriteAtlas();
        }

        private static void BuildPhase2ClipsAndController(Dictionary<string, object> manifest)
        {
            if (!manifest.TryGetValue("clips", out object clipsObj) || !(clipsObj is List<object> clipEntries) || clipEntries.Count == 0)
            {
                throw new InvalidOperationException("BossDeathAssetImporter: Phase 2 sprite manifest missing 'clips' definitions.");
            }

            AnimatorController p2Controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Phase2ControllerPath);
            if (p2Controller == null)
            {
                p2Controller = AnimatorController.CreateAnimatorControllerAtPath(Phase2ControllerPath);
            }

            AnimatorStateMachine sm = p2Controller.layers[0].stateMachine;
            var existingStates = new Dictionary<string, AnimatorState>(StringComparer.Ordinal);
            foreach (ChildAnimatorState child in sm.states)
            {
                existingStates[child.state.name] = child.state;
            }

            AnimatorState defaultIdleState = null;
            AnimationClip walkClip = null;
            var manifestTransitions = new List<(string From, string To)>(clipEntries.Count);
            int loadedFrameCounter = 0;

            for (int i = 0; i < clipEntries.Count; i++)
            {
                if (!(clipEntries[i] is Dictionary<string, object> entry))
                {
                    continue;
                }

                string clipName = GetString(entry, "clipName");
                if (string.IsNullOrEmpty(clipName))
                {
                    throw new InvalidOperationException($"BossDeathAssetImporter: Clip entry {i} missing 'clipName'.");
                }

                bool loop = entry.TryGetValue("loop", out object loopObj) && loopObj is bool b && b;
                string nextState = GetString(entry, "nextState");
                float duration = GetFloat(entry, "duration", 0f);
                List<Sprite> frames = LoadSpritesFromManifestList(entry, "frames", clipName);
                float[] frameTimes = ReadFloatArray(entry, "frameTimes");
                float[] frameDurations = ReadFloatArray(entry, "frameDurations");

                AnimationClip clip = CreateOrUpdatePhase2Clip(
                    $"{Phase2AnimRoot}/{clipName}.anim",
                    frames,
                    loop,
                    frameTimes,
                    frameDurations,
                    duration);

                if (!existingStates.TryGetValue(clipName, out AnimatorState state))
                {
                    state = sm.AddState(clipName, new Vector3(260f + (i % 4) * 220f, (i / 4) * 65f, 0f));
                    existingStates[clipName] = state;
                }

                state.motion = clip;
                state.speed = 1.0f;

                if (string.Equals(clipName, "p2_idle", StringComparison.Ordinal))
                {
                    defaultIdleState = state;
                }
                else if (string.Equals(clipName, "p2_walk", StringComparison.Ordinal))
                {
                    walkClip = clip;
                }

                if (!string.IsNullOrEmpty(nextState))
                {
                    manifestTransitions.Add((clipName, nextState));
                }

                loadedFrameCounter += frames.Count;
                if (loadedFrameCounter >= OomUnloadBatchSize)
                {
                    loadedFrameCounter = 0;
                    UnloadEditorMemory();
                }
            }

            // Rebind legacy p2_move alias if already present so zero states point to deleted legacy sheets
            if (walkClip != null && existingStates.TryGetValue("p2_move", out AnimatorState legacyMoveState))
            {
                legacyMoveState.motion = walkClip;
                legacyMoveState.speed = 1.0f;
            }

            string legacyMoveClipPath = $"{Phase2AnimRoot}/p2_move.anim";
            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(legacyMoveClipPath)))
            {
                AssetDatabase.DeleteAsset(legacyMoveClipPath);
            }

            if (defaultIdleState != null)
            {
                sm.defaultState = defaultIdleState;
            }

            // Canonical Phase 1-style Exit-Time transitions (exitTime = 1f, duration = 0f)
            EnsureExitTransition(existingStates, "p2_dive_load", "p2_dive_charge");
            EnsureExitTransition(existingStates, "p2_spire_load", "p2_spire_charge");
            EnsureExitTransition(existingStates, "p2_blink_load", "p2_blink_charge");
            EnsureExitTransition(existingStates, "p2_cross_load", "p2_cross_charge");
            EnsureExitTransition(existingStates, "p2_lance_load", "p2_lance_charge");
            EnsureExitTransition(existingStates, "p2_dive", "p2_idle");
            EnsureExitTransition(existingStates, "p2_spire", "p2_idle");
            EnsureExitTransition(existingStates, "p2_blink_reap", "p2_idle");
            EnsureExitTransition(existingStates, "p2_cross_rend", "p2_idle");
            EnsureExitTransition(existingStates, "p2_lance_strike", "p2_idle");
            EnsureExitTransition(existingStates, "p2_overdrive_scream", "p2_idle");
            EnsureExitTransition(existingStates, "p2_awaken", "p2_idle");

            for (int i = 0; i < manifestTransitions.Count; i++)
            {
                EnsureExitTransition(existingStates, manifestTransitions[i].From, manifestTransitions[i].To);
            }

            EditorUtility.SetDirty(p2Controller);
        }

        private static Dictionary<string, VfxDefinition> BuildPhase2VfxDefinitions(
            Dictionary<string, object> manifest,
            Material fxAlphaMatP2)
        {
            if (!manifest.TryGetValue("vfxPacks", out object packsObj) || !(packsObj is List<object> packs) || packs.Count == 0)
            {
                throw new InvalidOperationException("BossDeathAssetImporter: Phase 2 sprite manifest missing 'vfxPacks'.");
            }

            var map = new Dictionary<string, VfxDefinition>(packs.Count, StringComparer.Ordinal);
            for (int i = 0; i < packs.Count; i++)
            {
                if (!(packs[i] is Dictionary<string, object> pack))
                {
                    continue;
                }

                string assetName = GetString(pack, "assetName");
                if (string.IsNullOrEmpty(assetName))
                {
                    throw new InvalidOperationException($"BossDeathAssetImporter: VFX pack entry {i} missing 'assetName'.");
                }

                float fps = GetFloat(pack, "fps", 24f);
                int sortingOrder = GetInt(pack, "sortingOrder", 12);
                List<Sprite> frames = LoadSpritesFromManifestList(pack, "frames", assetName);
                map[assetName] = CreateOrUpdatePhase2Vfx(assetName, frames, fps, sortingOrder, fxAlphaMatP2);
            }

            return map;
        }

        private static VfxDefinition RequirePhase2Vfx(Dictionary<string, VfxDefinition> map, string assetName)
        {
            if (!map.TryGetValue(assetName, out VfxDefinition def) || def == null)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Missing required Phase 2 VFX '{assetName}' in manifest.");
            }

            return def;
        }

        private static List<Sprite> LoadSpritesFromManifestList(Dictionary<string, object> entry, string listKey, string label)
        {
            if (!entry.TryGetValue(listKey, out object listObj) || !(listObj is List<object> rawPaths) || rawPaths.Count == 0)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Manifest entry '{label}' missing '{listKey}'.");
            }

            var sprites = new List<Sprite>(rawPaths.Count);
            for (int i = 0; i < rawPaths.Count; i++)
            {
                string path = rawPaths[i] as string;
                if (string.IsNullOrEmpty(path))
                {
                    throw new InvalidOperationException($"BossDeathAssetImporter: Empty frame path at index {i} for '{label}'.");
                }

                sprites.Add(LoadRequiredPhase2Sprite(path.Replace('\\', '/')));
            }

            return sprites;
        }

        private static Sprite LoadRequiredPhase2Sprite(string assetPath)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (sprite == null)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Missing required Phase 2 Sprite at '{assetPath}'.");
            }

            return sprite;
        }

        private static float[] ReadFloatArray(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.TryGetValue(key, out object val) || !(val is List<object> list) || list.Count == 0)
            {
                return Array.Empty<float>();
            }

            var result = new float[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                result[i] = list[i] != null ? Convert.ToSingle(list[i], CultureInfo.InvariantCulture) : 0f;
            }

            return result;
        }

        private static List<Sprite> LoadSlicedSheetSprites(string sheetFileName)
        {
            string sheetPath = $"{Phase2ArtRoot}/{sheetFileName}";
            Sprite[] loaded = AssetDatabase.LoadAllAssetsAtPath(sheetPath).OfType<Sprite>().ToArray();
            if (loaded.Length == 0)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: No sliced sub-sprites found at '{sheetPath}'.");
            }

            Array.Sort(loaded, (a, b) => ExtractTrailingFrameIndex(a.name).CompareTo(ExtractTrailingFrameIndex(b.name)));
            return new List<Sprite>(loaded);
        }

        private static int ExtractTrailingFrameIndex(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return 0;
            }

            int lastUnderscore = name.LastIndexOf('_');
            if (lastUnderscore < 0 || lastUnderscore + 1 >= name.Length)
            {
                return 0;
            }

            return int.TryParse(name.Substring(lastUnderscore + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : 0;
        }

        private static AnimationClip CreateOrUpdatePhase2Clip(
            string clipPath,
            List<Sprite> frames,
            bool loop,
            float[] frameTimes,
            float[] frameDurations,
            float totalDuration)
        {
            if (frames == null || frames.Count == 0)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Clip '{clipPath}' has 0 sprite frames.");
            }

            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(clipPath) };
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.frameRate = 60f;
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            bool hasTimes = frameTimes != null && frameTimes.Length == frames.Count;
            bool hasDurations = frameDurations != null && frameDurations.Length == frames.Count;
            var resolvedTimes = new float[frames.Count];
            float runningTime = 0f;
            for (int i = 0; i < frames.Count; i++)
            {
                if (hasTimes)
                {
                    resolvedTimes[i] = Mathf.Max(0f, frameTimes[i]);
                }
                else
                {
                    resolvedTimes[i] = runningTime;
                    runningTime += hasDurations ? Mathf.Max(0.01f, frameDurations[i]) : (1f / 30f);
                }
            }

            float computedEnd = resolvedTimes[frames.Count - 1] +
                (hasDurations ? Mathf.Max(0.01f, frameDurations[frames.Count - 1]) : (1f / 30f));
            float targetEnd = totalDuration > resolvedTimes[frames.Count - 1] + 1e-4f ? totalDuration : computedEnd;
            bool addHoldKey = targetEnd > resolvedTimes[frames.Count - 1] + 1e-4f;

            var keyframes = new ObjectReferenceKeyframe[addHoldKey ? frames.Count + 1 : frames.Count];
            for (int i = 0; i < frames.Count; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe
                {
                    time = resolvedTimes[i],
                    value = frames[i]
                };
            }

            if (addHoldKey)
            {
                // Terminal hold key guarantees clip.length equals exact Sakurai duration (e.g. 1.15s / 0.95s / 0.80s)
                keyframes[frames.Count] = new ObjectReferenceKeyframe
                {
                    time = targetEnd,
                    value = frames[frames.Count - 1]
                };
            }

            EditorCurveBinding binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static VfxDefinition CreateOrUpdatePhase2Vfx(
            string assetName,
            List<Sprite> frames,
            float fps,
            int sortingOrder,
            Material materialOverride)
        {
            VfxDefinition def = CreateOrUpdateVfx(assetName, frames, fps, sortingOrder, materialOverride);
            EditorUtility.SetDirty(def);
            return def;
        }

        private static AudioClip LoadPhase2Audio(string fileName)
        {
            string path = $"{Phase2AudioRoot}/{fileName}";
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: Missing Phase 2 AudioClip at '{path}'.");
            }

            return clip;
        }

        private static void BuildPhase2SpriteAtlas()
        {
            // Pack ONLY hero albedo frames, sRGB props, and Storm Charge UI sprites.
            // NEVER pack un-atlased Vfx/ folders (BossDeathFxAlpha2D uses GetDimensions + CanUseSpriteAtlas=False),
            // NEVER pack *_normal.png, NEVER pack Linear LUT spr_bossdeath_p2_shards_01.png, and NEVER pack Repeat rails.
            var packPaths = new List<string>(200);
            List<string> framePngs = CollectAssetPngs(Phase2FramesRoot);
            for (int i = 0; i < framePngs.Count; i++)
            {
                if (!framePngs[i].EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase))
                {
                    packPaths.Add(framePngs[i]);
                }
            }

            packPaths.Add($"{Phase2ArtRoot}/spr_bossdeath_p2_crown_prop_01.png");
            packPaths.Add($"{Phase2ArtRoot}/spr_bossdeath_vitality_remnant_01.png");
            packPaths.Add($"{Phase2UiArtRoot}/UI_StormPip_Frame.png");
            packPaths.Add($"{Phase2UiArtRoot}/UI_StormPip_Fill.png");
            packPaths.Add($"{Phase2UiArtRoot}/UI_StormPip_Glow.png");

            var packTargets = new List<UnityEngine.Object>(packPaths.Count);
            for (int i = 0; i < packPaths.Count; i++)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(packPaths[i]);
                if (tex == null)
                {
                    throw new InvalidOperationException($"BossDeathAssetImporter: Missing Phase 2 atlas texture '{packPaths[i]}'.");
                }

                packTargets.Add(tex);
            }

            var packing = new SpriteAtlasPackingSettings
            {
                blockOffset = 1,
                padding = 4,
                enableRotation = false,
                enableTightPacking = false,
                enableAlphaDilation = false
            };
            var texSettings = new SpriteAtlasTextureSettings
            {
                readable = false,
                generateMipMaps = false,
                sRGB = true,
                filterMode = FilterMode.Point
            };

            var atlas = new SpriteAtlasAsset();
            atlas.SetIncludeInBuild(true);
            atlas.SetPackingSettings(packing);
            atlas.SetTextureSettings(texSettings);

            TextureImporterPlatformSettings defaultPlatform = atlas.GetPlatformSettings("DefaultTexturePlatform");
            defaultPlatform.textureCompression = TextureImporterCompression.Uncompressed;
            atlas.SetPlatformSettings(defaultPlatform);

            TextureImporterPlatformSettings standalonePlatform = atlas.GetPlatformSettings("Standalone");
            standalonePlatform.overridden = true;
            standalonePlatform.maxTextureSize = 2048;
            standalonePlatform.textureCompression = TextureImporterCompression.CompressedHQ;
            standalonePlatform.format = TextureImporterFormat.BC7;
            standalonePlatform.compressionQuality = 100;
            atlas.SetPlatformSettings(standalonePlatform);

            TextureImporterPlatformSettings webglPlatform = atlas.GetPlatformSettings("WebGL");
            webglPlatform.overridden = true;
            webglPlatform.maxTextureSize = 2048;
            webglPlatform.textureCompression = TextureImporterCompression.CompressedHQ;
            webglPlatform.format = TextureImporterFormat.Automatic;
            webglPlatform.compressionQuality = 100;
            atlas.SetPlatformSettings(webglPlatform);

            atlas.Add(packTargets.ToArray());
            SpriteAtlasAsset.Save(atlas, Phase2AtlasPath);
            AssetDatabase.ImportAsset(Phase2AtlasPath, ImportAssetOptions.ForceSynchronousImport);

            if (AssetImporter.GetAtPath(Phase2AtlasPath) is SpriteAtlasImporter atlasImporter)
            {
                atlasImporter.includeInBuild = true;
                atlasImporter.packingSettings = packing;
                atlasImporter.textureSettings = texSettings;
                TextureImporterPlatformSettings impPlatform = atlasImporter.GetPlatformSettings("DefaultTexturePlatform");
                impPlatform.textureCompression = TextureImporterCompression.Uncompressed;
                atlasImporter.SetPlatformSettings(impPlatform);
                atlasImporter.SetPlatformSettings(standalonePlatform);
                atlasImporter.SetPlatformSettings(webglPlatform);
                atlasImporter.SaveAndReimport();
            }
        }

        /// <summary>
        /// Low-RAM fast path for visual/UI/material polish passes: refreshes the 12 Gothic UI sprites
        /// and BossDeath URP 2D materials without re-scanning all 3,000+ already-imported art PNGs.
        /// </summary>
        public static void ImportUiAndMaterials()
        {
            EnsureFolderHierarchy(BossDataRoot);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureGothicUiSprites();
            Dictionary<string, object> cdbExtract = LoadCdbExtract();
            Color32 fleshColor = ExtractFleshColor(cdbExtract);
            BuildMaterials(fleshColor);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnloadEditorMemory();
            GameDebug.Log("BossDeathAssetImporter.ImportUiAndMaterials completed cleanly.", LogTopic.Gameplay);
        }

        /// <summary>
        /// Fast OOM-safe parity rebuild path (ZERO 3,000-PNG reimport): rebuilds materials, Boss_Death.controller
        /// exit-time transitions and DeathScythe_Aura controller, split/alpha VfxDefinitions, and BossDeathData.asset.
        /// </summary>
        public static void RebuildParityAssetsFromCli()
        {
            EnsureFolderHierarchy(BossDataRoot);
            EnsureFolderHierarchy(BossVfxDataRoot);
            EnsureFolderHierarchy(BossAnimRoot);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Dictionary<string, object> cdbExtract = LoadCdbExtract();
            Color32 fleshColor = ExtractFleshColor(cdbExtract);

            BuildMaterials(fleshColor);
            BuildAnimations();
            Dictionary<string, VfxDefinition> vfxMap = BuildVfxDefinitions();
            BuildBossDeathDataAsset(cdbExtract, fleshColor, vfxMap);

            AssetDatabase.SaveAssets();
            UnloadEditorMemory();
            GameDebug.Log("BossDeathAssetImporter.RebuildParityAssetsFromCli completed cleanly.", LogTopic.Gameplay);
        }

        private static void ConfigureTexturesAndNormals()
        {
            List<string> allPngs = CollectAssetPngs(DeathArtRoot);
            allPngs.AddRange(CollectAssetPngs(ArenaArtRoot));

            var normalPaths = new List<string>(1024);
            var diffusePaths = new List<string>(2048);

            for (int i = 0; i < allPngs.Count; i++)
            {
                string path = allPngs[i];
                if (path.StartsWith(Phase2ArtRoot + "/", StringComparison.OrdinalIgnoreCase))
                {
                    // Phase 2 sheets are configured exclusively by BossDeathPhase2TextureConfig (Multiple + *_normal.png).
                    continue;
                }

                if (path.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                {
                    normalPaths.Add(path);
                }
                else
                {
                    diffusePaths.Add(path);
                }
            }

            const int BatchSize = 100;

            for (int start = 0; start < normalPaths.Count; start += BatchSize)
            {
                int end = Mathf.Min(normalPaths.Count, start + BatchSize);
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = start; i < end; i++)
                    {
                        ConfigureNormalImporter(normalPaths[i]);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                UnloadEditorMemory();
            }

            for (int start = 0; start < diffusePaths.Count; start += BatchSize)
            {
                int end = Mathf.Min(diffusePaths.Count, start + BatchSize);
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = start; i < end; i++)
                    {
                        ConfigureDiffuseSpriteImporter(diffusePaths[i]);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                UnloadEditorMemory();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Second pass: bind _NormalMap secondary textures in bounded chunks so native memory stays flat
            var normalSet = new HashSet<string>(normalPaths, StringComparer.OrdinalIgnoreCase);
            for (int start = 0; start < diffusePaths.Count; start += BatchSize)
            {
                int end = Mathf.Min(diffusePaths.Count, start + BatchSize);
                var loadedNormals = new Texture2D[end - start];
                for (int i = start; i < end; i++)
                {
                    string diffPath = diffusePaths[i];
                    string candidateNorm = diffPath.Substring(0, diffPath.Length - 4) + "_n.png";
                    if (normalSet.Contains(candidateNorm))
                    {
                        loadedNormals[i - start] = AssetDatabase.LoadAssetAtPath<Texture2D>(candidateNorm);
                    }
                }

                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = start; i < end; i++)
                    {
                        Texture2D normalTex = loadedNormals[i - start];
                        if (normalTex != null)
                        {
                            BindSecondaryNormalTexture(diffusePaths[i], normalTex);
                        }
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                Array.Clear(loadedNormals, 0, loadedNormals.Length);
                UnloadEditorMemory();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnloadEditorMemory();
        }

        private static void UnloadEditorMemory()
        {
            Resources.UnloadUnusedAssets();
            EditorUtility.UnloadUnusedAssetsImmediate(true);
            GC.Collect();
        }

        private static void ConfigureNormalImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            int targetMaxSize = IsFxGhostAsset(assetPath) ? 512 : 2048;
            TextureImporterCompression targetCompression = ShouldUseCompressedHq(assetPath)
                ? TextureImporterCompression.CompressedHQ
                : TextureImporterCompression.Uncompressed;

            bool dirty =
                importer.textureType != TextureImporterType.NormalMap ||
                importer.convertToNormalmap ||
                importer.sRGBTexture ||
                importer.filterMode != FilterMode.Point ||
                importer.mipmapEnabled ||
                importer.maxTextureSize != targetMaxSize ||
                importer.textureCompression != targetCompression ||
                importer.npotScale != TextureImporterNPOTScale.None;

            if (!dirty)
            {
                return;
            }

            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = targetMaxSize;
            importer.textureCompression = targetCompression;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        private static bool ShouldUseCompressedHq(string assetPath)
        {
            // Compress giant FxGhost (640 x 1373x366 = ~1.28GB uncompressed!) and large Background parallax layers
            // (zero #FF00FF masks) to BC7 CompressedHQ, slashing Unity RAM/VRAM by 4x-8x without visual loss.
            if (assetPath.StartsWith(ArenaArtRoot + "/FxGhost/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (assetPath.StartsWith(ArenaBgRoot + "/parallax_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static void ConfigureDiffuseSpriteImporter(string assetPath)
        {
            if (string.Equals(assetPath, SkeletonSkyPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            bool wantReadable = ReadableSampleSprites.Contains(assetPath);
            float targetPpu = IsArenaEnvironment24PpuAsset(assetPath) ? ArenaTilePixelsPerUnit : BossPixelsPerUnit;
            bool isFxGhost = IsFxGhostAsset(assetPath);
            int targetMaxSize = isFxGhost ? 512 : 2048;
            TextureImporterCompression targetCompression = ShouldUseCompressedHq(assetPath)
                ? TextureImporterCompression.CompressedHQ
                : TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);

            bool dirty =
                importer.textureType != TextureImporterType.Sprite ||
                importer.spriteImportMode != SpriteImportMode.Single ||
                !Mathf.Approximately(importer.spritePixelsPerUnit, targetPpu) ||
                importer.filterMode != FilterMode.Point ||
                importer.mipmapEnabled ||
                importer.maxTextureSize != targetMaxSize ||
                importer.textureCompression != targetCompression ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                !importer.alphaIsTransparency ||
                importer.isReadable != wantReadable ||
                settings.spriteAlignment != (int)SpriteAlignment.Center;

            if (!dirty)
            {
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = targetPpu;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = targetMaxSize;
            importer.textureCompression = targetCompression;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = wantReadable;

            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = targetPpu;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePivot = new Vector2(0.5f, 0.5f);
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
        }

        private static bool IsFxGhostAsset(string assetPath)
        {
            return assetPath.StartsWith(ArenaArtRoot + "/FxGhost/", StringComparison.OrdinalIgnoreCase);
        }

        public static void ReimportFxGhostForLowRam()
        {
            string ghostRoot = ArenaArtRoot + "/FxGhost";
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { ghostRoot });
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    if (path.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                    {
                        ConfigureNormalImporter(path);
                    }
                    else
                    {
                        ConfigureDiffuseSpriteImporter(path);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
            }
        }

        private static bool IsArenaEnvironment24PpuAsset(string assetPath)
        {
            return assetPath.StartsWith(ArenaTilesRoot + "/", StringComparison.OrdinalIgnoreCase) ||
                   assetPath.StartsWith(ArenaBgRoot + "/", StringComparison.OrdinalIgnoreCase);
        }

        private static void BindSecondaryNormalTexture(string spritePath, Texture2D normalTex)
        {
            var importer = AssetImporter.GetAtPath(spritePath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            SecondarySpriteTexture[] existing = importer.secondarySpriteTextures ?? Array.Empty<SecondarySpriteTexture>();
            var updated = new List<SecondarySpriteTexture>(existing.Length + 1);
            bool alreadyExact = false;

            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].name == NormalSecondaryName)
                {
                    if (existing[i].texture == normalTex)
                    {
                        alreadyExact = true;
                    }

                    continue;
                }

                updated.Add(existing[i]);
            }

            if (alreadyExact && existing.Length == updated.Count + 1)
            {
                return;
            }

            updated.Add(new SecondarySpriteTexture
            {
                name = NormalSecondaryName,
                texture = normalTex
            });

            importer.secondarySpriteTextures = updated.ToArray();
            importer.SaveAndReimport();
        }

        public static void ConfigureSkeletonSkyAtlas()
        {
            var importer = AssetImporter.GetAtPath(SkeletonSkyPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"Missing required sky atlas TextureImporter at {SkeletonSkyPath}.");
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = BossPixelsPerUnit;
            // Per Dead Cells skeleton.satlas:5 ("filter: Linear,Linear") for smooth vortex rotation; BC7 saves 8x VRAM
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;

            var factories = new SpriteDataProviderFactories();
            factories.Init();
            ISpriteEditorDataProvider dataProvider = factories.GetSpriteEditorDataProviderFromObject(importer);
            dataProvider.InitSpriteEditorDataProvider();

            var existingIds = new Dictionary<string, GUID>(StringComparer.Ordinal);
            SpriteRect[] existingRects = dataProvider.GetSpriteRects();
            if (existingRects != null)
            {
                for (int i = 0; i < existingRects.Length; i++)
                {
                    if (!string.IsNullOrEmpty(existingRects[i].name))
                    {
                        existingIds[existingRects[i].name] = existingRects[i].spriteID;
                    }
                }
            }

            var newRects = new SpriteRect[SkeletonSkyRegions.Length];
            var nameFilePairs = new List<SpriteNameFileIdPair>(SkeletonSkyRegions.Length);
            for (int i = 0; i < SkeletonSkyRegions.Length; i++)
            {
                string regionName = SkeletonSkyRegions[i].Name;
                Rect regionRect = SkeletonSkyRegions[i].Rect;
                GUID spriteId = existingIds.TryGetValue(regionName, out GUID prevId) && !prevId.Empty()
                    ? prevId
                    : GUID.Generate();

                newRects[i] = new SpriteRect
                {
                    name = regionName,
                    rect = regionRect,
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    border = Vector4.zero,
                    spriteID = spriteId
                };
                nameFilePairs.Add(new SpriteNameFileIdPair(regionName, spriteId));
            }

            dataProvider.SetSpriteRects(newRects);
            ISpriteNameFileIdDataProvider nameIdProvider = dataProvider.GetDataProvider<ISpriteNameFileIdDataProvider>();
            if (nameIdProvider != null)
            {
                nameIdProvider.SetNameFileIdPairs(nameFilePairs);
            }

            dataProvider.Apply();
            importer.SaveAndReimport();
        }

        public static void ConfigureGothicUiSprites()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < GothicUiSpriteSpecs.Length; i++)
                {
                    string assetPath = $"{BossUiArtRoot}/{GothicUiSpriteSpecs[i].FileName}";
                    Vector4 border = GothicUiSpriteSpecs[i].Border;
                    FilterMode filterMode = GothicUiSpriteSpecs[i].Filter;
                    var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                    {
                        throw new InvalidOperationException($"Missing required gothic UI sprite at {assetPath}.");
                    }

                    var settings = new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);

                    bool dirty =
                        importer.textureType != TextureImporterType.Sprite ||
                        importer.spriteImportMode != SpriteImportMode.Single ||
                        !Mathf.Approximately(importer.spritePixelsPerUnit, 100f) ||
                        importer.filterMode != filterMode ||
                        importer.mipmapEnabled ||
                        importer.textureCompression != TextureImporterCompression.Uncompressed ||
                        importer.npotScale != TextureImporterNPOTScale.None ||
                        !importer.alphaIsTransparency ||
                        importer.spriteBorder != border ||
                        settings.spriteAlignment != (int)SpriteAlignment.Center;

                    if (!dirty)
                    {
                        continue;
                    }

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = 100f;
                    importer.filterMode = filterMode;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.alphaIsTransparency = true;
                    importer.isReadable = false;
                    importer.spriteBorder = border;

                    importer.ReadTextureSettings(settings);
                    settings.spriteMode = (int)SpriteImportMode.Single;
                    settings.spritePixelsPerUnit = 100f;
                    settings.spriteAlignment = (int)SpriteAlignment.Center;
                    settings.spritePivot = new Vector2(0.5f, 0.5f);
                    settings.spriteBorder = border;
                    settings.spriteGenerateFallbackPhysicsShape = false;
                    importer.SetTextureSettings(settings);

                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        public static void ConfigureBossDeathAudioImporters()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullAudioDir = Path.Combine(projectRoot, BossAudioRoot);
            if (!Directory.Exists(fullAudioDir))
            {
                return;
            }

            string[] wavFiles = Directory.GetFiles(fullAudioDir, "*.wav", SearchOption.AllDirectories);
            string[] oggFiles = Directory.GetFiles(fullAudioDir, "*.ogg", SearchOption.AllDirectories);
            var allFiles = new List<string>(wavFiles.Length + oggFiles.Length);
            allFiles.AddRange(wavFiles);
            allFiles.AddRange(oggFiles);
            allFiles.Sort(StringComparer.Ordinal);

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < allFiles.Count; i++)
                {
                    string assetPath = allFiles[i].Substring(projectRoot.Length + 1).Replace('\\', '/');
                    ConfigureSingleAudioImporter(assetPath);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static void ConfigureSingleAudioImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
            {
                return;
            }

            string fileName = Path.GetFileName(assetPath);
            bool isLongLoop = StreamingLoopMusicFiles.Contains(fileName);
            bool isShortCombat = ShortCombatSfxFiles.Contains(fileName);

            AudioImporterSampleSettings defaults = importer.defaultSampleSettings;
            defaults.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            defaults.preloadAudioData = true;

            if (isLongLoop)
            {
                importer.loadInBackground = true;

                // Default to CompressedInMemory so WebGL (which has no Streaming audio) receives CompressedInMemory
                // even on editors without the WebGL module installed, while Standalone explicitly overrides to Streaming.
                defaults.loadType = AudioClipLoadType.CompressedInMemory;
                defaults.compressionFormat = AudioCompressionFormat.Vorbis;
                defaults.quality = 0.7f;
                importer.defaultSampleSettings = defaults;

                AudioImporterSampleSettings standalone = defaults;
                standalone.loadType = AudioClipLoadType.Streaming;
                standalone.compressionFormat = AudioCompressionFormat.Vorbis;
                standalone.quality = 0.7f;
                standalone.preloadAudioData = true;
                importer.SetOverrideSampleSettings("Standalone", standalone);

                AudioImporterSampleSettings webgl = defaults;
                webgl.loadType = AudioClipLoadType.CompressedInMemory;
                webgl.compressionFormat = AudioCompressionFormat.AAC;
                webgl.quality = 0.7f;
                webgl.preloadAudioData = true;
                if (!importer.SetOverrideSampleSettings("WebGL", webgl))
                {
                    webgl.compressionFormat = AudioCompressionFormat.Vorbis;
                    importer.SetOverrideSampleSettings("WebGL", webgl);
                }
            }
            else if (isShortCombat)
            {
                importer.loadInBackground = false;
                defaults.loadType = AudioClipLoadType.DecompressOnLoad;
                defaults.compressionFormat = AudioCompressionFormat.ADPCM;
                defaults.quality = 1f;
                importer.defaultSampleSettings = defaults;
                importer.ClearSampleSettingOverride("Standalone");
                importer.ClearSampleSettingOverride("WebGL");
            }
            else
            {
                importer.loadInBackground = false;
                defaults.loadType = AudioClipLoadType.CompressedInMemory;
                defaults.compressionFormat = AudioCompressionFormat.Vorbis;
                defaults.quality = 0.7f;
                importer.defaultSampleSettings = defaults;
                importer.ClearSampleSettingOverride("Standalone");
                importer.ClearSampleSettingOverride("WebGL");
            }

            importer.SaveAndReimport();
        }

        private static void BuildMaterials(Color32 fleshColor)
        {
            Shader litShader = Shader.Find("DeadCells/MobFleshSwapLit2D");
            if (litShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/MobFleshSwapLit2D'.");
            }

            string litMatPath = BossDataRoot + "/Mat_BossDeath_Lit2D.mat";
            Material litMat = AssetDatabase.LoadAssetAtPath<Material>(litMatPath);
            if (litMat == null)
            {
                litMat = new Material(litShader) { name = "Mat_BossDeath_Lit2D" };
                AssetDatabase.CreateAsset(litMat, litMatPath);
            }
            else
            {
                litMat.shader = litShader;
            }

            litMat.SetColor("_FleshColor", fleshColor);
            litMat.SetFloat("_SelfLitWeight", 0.55f);
            litMat.SetFloat("_Flash", 0f);
            litMat.SetColor("_FlashColor", Color.white);
            litMat.SetColor("_GlowInnerColor", new Color(1.35f, 1.35f, 1.45f, 1f));
            litMat.SetColor("_GlowOuterColor", new Color(0.20f, 0.05f, 1.85f, 1f));
            litMat.SetFloat("_GlowIntensity", 1.0f);
            litMat.SetFloat("_GlowSpread", 1.5f);
            EditorUtility.SetDirty(litMat);

            Shader fxAlphaShader = Shader.Find("DeadCells/BossDeathFxAlpha2D");
            if (fxAlphaShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/BossDeathFxAlpha2D'.");
            }

            Material fxAlphaMat = CreateOrUpdateMaterial(BossFxAlphaMatPath, "Mat_BossDeath_FxAlpha", fxAlphaShader);
            fxAlphaMat.SetColor("_GlowInnerColor", new Color(1.35f, 1.35f, 1.45f, 1f));
            fxAlphaMat.SetColor("_GlowOuterColor", new Color(0.20f, 0.05f, 1.85f, 1f));
            fxAlphaMat.SetFloat("_GlowIntensity", 1.0f);
            fxAlphaMat.SetFloat("_GlowSpread", 1.5f);
            fxAlphaMat.SetFloat("_WhiteHdrBoost", 1.25f);
            fxAlphaMat.SetFloat("_WhiteThreshold", 0.85f);
            EditorUtility.SetDirty(fxAlphaMat);

            Shader particle2DShader = Shader.Find("DeadCells/SpawnSpark2D");
            bool usesSpawnSpark = particle2DShader != null;
            if (particle2DShader == null)
            {
                particle2DShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            }

            if (particle2DShader == null)
            {
                throw new InvalidOperationException("Missing URP 2D particle shader ('DeadCells/SpawnSpark2D' or 'Universal Render Pipeline/2D/Sprite-Unlit-Default').");
            }

            Material particle2DMat = CreateOrUpdateMaterial(BossParticle2DMatPath, "Mat_BossDeath_Particle2D", particle2DShader);
            if (usesSpawnSpark)
            {
                particle2DMat.SetFloat("_Intensity", 1.25f);
                particle2DMat.SetFloat("_Pixels", 6f);
                particle2DMat.SetFloat("_CoreSize", 0.36f);
                particle2DMat.SetFloat("_HaloStrength", 0.30f);
                particle2DMat.SetFloat("_CoreWhiten", 0.45f);
            }
            EditorUtility.SetDirty(particle2DMat);

            Shader additiveShader = Shader.Find("DeadCells/EmissiveHdr2D");
            if (additiveShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/EmissiveHdr2D'.");
            }

            string addMatPath = BossDataRoot + "/Mat_BossDeath_Additive.mat";
            Material addMat = AssetDatabase.LoadAssetAtPath<Material>(addMatPath);
            if (addMat == null)
            {
                addMat = new Material(additiveShader) { name = "Mat_BossDeath_Additive" };
                AssetDatabase.CreateAsset(addMat, addMatPath);
            }
            else
            {
                addMat.shader = additiveShader;
            }

            addMat.SetColor("_EmissionColor", Color.white);
            addMat.SetFloat("_PulseSpeed", 0f);
            addMat.SetFloat("_PulseAmount", 0f);
            addMat.SetFloat("_DstBlend", (float)BlendMode.One);
            EditorUtility.SetDirty(addMat);

            // Exit door material remapping #FF00FF portal glow mask to warm gothic amber (#FFC660)
            string exitDoorMatPath = BossDataRoot + "/Mat_DeathArena_ExitDoor.mat";
            Material exitDoorMat = AssetDatabase.LoadAssetAtPath<Material>(exitDoorMatPath);
            if (exitDoorMat == null)
            {
                exitDoorMat = new Material(litShader) { name = "Mat_DeathArena_ExitDoor" };
                AssetDatabase.CreateAsset(exitDoorMat, exitDoorMatPath);
            }
            else
            {
                exitDoorMat.shader = litShader;
            }

            exitDoorMat.SetColor("_FleshColor", new Color32(255, 198, 96, 255));
            exitDoorMat.SetFloat("_SelfLitWeight", 0.55f);
            exitDoorMat.SetFloat("_Flash", 0f);
            exitDoorMat.SetColor("_FlashColor", Color.white);
            exitDoorMat.SetFloat("_GlowIntensity", 0f);
            EditorUtility.SetDirty(exitDoorMat);

            // Authentic Dead Cells DeathArena chartreuse-lime pixel-snapped ground mist (#A6D924)
            Shader mistShader = Shader.Find("DeadCells/GroundMist2D");
            if (mistShader != null)
            {
                string mistMatPath = BossDataRoot + "/Mat_GroundMist_DeathArena.mat";
                Material mistMat = AssetDatabase.LoadAssetAtPath<Material>(mistMatPath);
                if (mistMat == null)
                {
                    mistMat = new Material(mistShader) { name = "Mat_GroundMist_DeathArena" };
                    AssetDatabase.CreateAsset(mistMat, mistMatPath);
                }
                else
                {
                    mistMat.shader = mistShader;
                }

                // Neutral white mist color so Phase 1 Mist_ArenaFloor tint supplies chartreuse and Phase 2 stays pure neutral
                mistMat.SetColor("_MistColor", new Color(1f, 1f, 1f, 0.46f));
                mistMat.SetFloat("_ScrollSpeed", 0.035f);
                mistMat.SetFloat("_NoiseScale", 3.2f);
                mistMat.SetFloat("_PixelSnap", 24f);
                EditorUtility.SetDirty(mistMat);
            }

            // GOTY Pillar A Materials — strictly reusing existing URP 2D shaders (zero new shaders!)
            Shader godRayShader = Shader.Find("DeadCells/AdditiveGodRay2D");
            if (godRayShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/AdditiveGodRay2D'.");
            }

            Material moonRayMat = CreateOrUpdateMaterial(BossDataRoot + "/Mat_DeathArena_MoonRay.mat", "Mat_DeathArena_MoonRay", godRayShader);
            moonRayMat.SetColor("_Color", new Color(0.471f, 0.784f, 1.0f, 0.22f)); // #78C8FF volumetric moon-cyan
            moonRayMat.SetFloat("_ScrollSpeed", 0.12f);
            moonRayMat.SetFloat("_ShimmerStrength", 0.22f);
            EditorUtility.SetDirty(moonRayMat);

            Material exitRayMat = CreateOrUpdateMaterial(BossDataRoot + "/Mat_DeathArena_ExitRay.mat", "Mat_DeathArena_ExitRay", godRayShader);
            exitRayMat.SetColor("_Color", new Color(1.0f, 0.831f, 0.518f, 0.26f)); // #FFD484 warm golden exit shaft
            exitRayMat.SetFloat("_ScrollSpeed", 0.10f);
            exitRayMat.SetFloat("_ShimmerStrength", 0.18f);
            EditorUtility.SetDirty(exitRayMat);

            Material emissiveCyanMat = CreateOrUpdateMaterial(BossDataRoot + "/Mat_DeathArena_EmissiveCyan.mat", "Mat_DeathArena_EmissiveCyan", additiveShader);
            emissiveCyanMat.SetColor("_EmissionColor", new Color(0.26f, 1.52f, 2.15f, 1.0f)); // Rich spectral turquoise-cyan HDR bloom (zero milky white-egg core)
            emissiveCyanMat.SetFloat("_PulseSpeed", 2.6f);
            emissiveCyanMat.SetFloat("_PulseAmount", 0.14f);
            emissiveCyanMat.SetFloat("_DstBlend", (float)BlendMode.One);
            EditorUtility.SetDirty(emissiveCyanMat);

            Material emissiveAmberMat = CreateOrUpdateMaterial(BossDataRoot + "/Mat_DeathArena_EmissiveAmber.mat", "Mat_DeathArena_EmissiveAmber", additiveShader);
            emissiveAmberMat.SetColor("_EmissionColor", new Color(2.15f, 1.48f, 0.55f, 1.0f)); // HDR warm golden portal glow
            emissiveAmberMat.SetFloat("_PulseSpeed", 1.6f);
            emissiveAmberMat.SetFloat("_PulseAmount", 0.12f);
            emissiveAmberMat.SetFloat("_DstBlend", (float)BlendMode.One);
            EditorUtility.SetDirty(emissiveAmberMat);

            Shader vertexSwayShader = Shader.Find("DeadCells/VertexSway2D");
            if (vertexSwayShader == null)
            {
                throw new InvalidOperationException("Missing required shader 'DeadCells/VertexSway2D'.");
            }

            Material vertexSwayMat = CreateOrUpdateMaterial(BossDataRoot + "/Mat_DeathArena_VertexSway.mat", "Mat_DeathArena_VertexSway", vertexSwayShader);
            vertexSwayMat.SetColor("_Color", Color.white);
            vertexSwayMat.SetFloat("_SwayAmplitude", 0.06f);
            vertexSwayMat.SetFloat("_SwayFrequency", 1.2f);
            vertexSwayMat.SetFloat("_SwayPhaseScale", 0.7f);
            vertexSwayMat.SetFloat("_UseWorldYPin", 0f);
            EditorUtility.SetDirty(vertexSwayMat);
        }

        private static Material CreateOrUpdateMaterial(string assetPath, string name, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            return mat;
        }

        private static void BuildAnimations()
        {
            Dictionary<string, List<Sprite>> adeleClips = LoadGroupedSprites(DeathArtRoot + "/Adele");
            var createdClips = new Dictionary<string, AnimationClip>(adeleClips.Count, StringComparer.Ordinal);

            foreach (KeyValuePair<string, List<Sprite>> kv in adeleClips)
            {
                string clipName = kv.Key;
                List<Sprite> frames = kv.Value;
                if (frames.Count == 0)
                {
                    continue;
                }

                string clipPath = $"{BossAnimRoot}/BossDeath_{clipName}.anim";
                AnimationClip clip = CreateOrUpdateSpriteClip(clipPath, $"BossDeath_{clipName}", frames, AnimationFps, LoopingClipNames.Contains(clipName));
                createdClips[clipName] = clip;
            }

            // Sub-entity spin loops + looping single-clip controllers
            List<Sprite> scytheFrames = LoadSortedSpritesInFolder(DeathArtRoot + "/AdeleSythe");
            if (scytheFrames.Count > 0)
            {
                AnimationClip scytheClip = CreateOrUpdateSpriteClip($"{BossAnimRoot}/DeathScythe_Spin.anim", "DeathScythe_Spin", scytheFrames, AnimationFps, loop: true);
                CreateOrUpdateSingleClipController($"{BossAnimRoot}/DeathScythe_Spin.controller", "DeathScythe_Spin", scytheClip);
            }

            // DeathScythe BackingAura loop (FXAtkCharge_Faux_0000..0011, 12f @ 30fps)
            List<Sprite> scytheAuraFrames = LoadSpritesMatching(DeathArtRoot + "/FxAdele/fxAtkCharge", "FXAtkCharge_Faux_");
            if (scytheAuraFrames.Count > 0)
            {
                AnimationClip auraClip = CreateOrUpdateSpriteClip($"{BossAnimRoot}/DeathScythe_Aura.anim", "DeathScythe_Aura", scytheAuraFrames, AnimationFps, loop: true);
                CreateOrUpdateSingleClipController(DeathScytheAuraControllerPath, "DeathScythe_Aura", auraClip);
            }

            List<Sprite> sickleFrames = LoadSortedSpritesInFolder(DeathArtRoot + "/AdeleSytheProjectile");
            if (sickleFrames.Count > 0)
            {
                AnimationClip sickleClip = CreateOrUpdateSpriteClip($"{BossAnimRoot}/DeathSickle_Spin.anim", "DeathSickle_Spin", sickleFrames, AnimationFps, loop: true);
                CreateOrUpdateSingleClipController($"{BossAnimRoot}/DeathSickle_Spin.controller", "DeathSickle_Spin", sickleClip);
            }

            // SoulOrb (FXAmes) and HomingSoul (FXAmesChercheuse0..7) looping controllers
            List<Sprite> soulOrbFrames = LoadSpritesMatching(DeathArtRoot + "/FxAdele/fxAmes", "FXAmes_");
            if (soulOrbFrames.Count > 0)
            {
                AnimationClip orbClip = CreateOrUpdateSpriteClip($"{BossAnimRoot}/DeathSoulOrb_Idle.anim", "DeathSoulOrb_Idle", soulOrbFrames, 24f, loop: true);
                CreateOrUpdateSingleClipController($"{BossAnimRoot}/DeathSoulOrb_Idle.controller", "DeathSoulOrb_Idle", orbClip);
            }

            List<Sprite> homingSoulFrames = LoadSpritesMatching(DeathArtRoot + "/FxAdele", "FXAmesChercheuse");
            if (homingSoulFrames.Count > 0)
            {
                AnimationClip homingClip = CreateOrUpdateSpriteClip($"{BossAnimRoot}/DeathHomingSoul_Idle.anim", "DeathHomingSoul_Idle", homingSoulFrames, 20f, loop: true);
                CreateOrUpdateSingleClipController($"{BossAnimRoot}/DeathHomingSoul_Idle.controller", "DeathHomingSoul_Idle", homingClip);
            }

            // Arena FxGhost parallax clips: one-shot (fx_fog1/2, fx_spectre1/2) vs continuous looping
            Dictionary<string, List<Sprite>> ghostClips = LoadGroupedSprites(ArenaArtRoot + "/FxGhost");
            foreach (KeyValuePair<string, List<Sprite>> kv in ghostClips)
            {
                if (kv.Value.Count > 0)
                {
                    bool shouldLoop = !NonLoopingFxGhostClips.Contains(kv.Key);
                    AnimationClip arenaClip = CreateOrUpdateSpriteClip($"{BossAnimRoot}/Arena_{kv.Key}.anim", $"Arena_{kv.Key}", kv.Value, 16f, loop: shouldLoop);
                    CreateOrUpdateSingleClipController($"{BossAnimRoot}/Arena_{kv.Key}.controller", $"Arena_{kv.Key}", arenaClip);
                }
            }

            // Build or update Boss_Death.controller preserving GUID
            string controllerPath = BossAnimRoot + "/Boss_Death.controller";
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            var existingStates = new Dictionary<string, AnimatorState>(StringComparer.Ordinal);
            ChildAnimatorState[] childStates = sm.states;
            for (int i = 0; i < childStates.Length; i++)
            {
                existingStates[childStates[i].state.name] = childStates[i].state;
            }

            AnimatorState idleState = null;
            int row = 0;
            foreach (KeyValuePair<string, AnimationClip> kv in createdClips)
            {
                if (!existingStates.TryGetValue(kv.Key, out AnimatorState state))
                {
                    state = sm.AddState(kv.Key, new Vector3(260f + (row % 4) * 220f, (row / 4) * 65f, 0f));
                    existingStates[kv.Key] = state;
                }

                state.motion = kv.Value;
                // Keep every AnimatorState at 1.0x so DeathAnimatorBridge.PlayState(state, speed) is the sole speed authority.
                state.speed = 1.0f;

                if (string.Equals(kv.Key, "idle", StringComparison.OrdinalIgnoreCase))
                {
                    idleState = state;
                }

                row++;
            }

            if (idleState != null)
            {
                sm.defaultState = idleState;
            }

            // Exit-time transitions eliminating mid-charge animation freezes and end-clip snapping (VFX-03)
            EnsureExitTransition(existingStates, "fauchageDown_load", "fauchageDown_charge");
            EnsureExitTransition(existingStates, "fauchageUp_load", "fauchageUp_charge");
            EnsureExitTransition(existingStates, "explosion_load", "explosion_charge");
            EnsureExitTransition(existingStates, "teteChercheuse_load", "teteChercheuse_charge");
            EnsureExitTransition(existingStates, "lanceFaux_load", "lanceFaux_charge");
            EnsureExitTransition(existingStates, "implosion", "implosion_loop");
            EnsureExitTransition(existingStates, "death_start", "death_loop");
            EnsureExitTransition(existingStates, "walk_toIdle", "idle");
            EnsureExitTransition(existingStates, "walkBack_toIdle", "idle");
            EnsureExitTransition(existingStates, "fauchageDown_end", "fauchageDown_deleteSythe");
            EnsureExitTransition(existingStates, "fauchageUp_end", "fauchageUp_deleteSythe");
            EnsureExitTransition(existingStates, "fauchageDown_deleteSythe", "idle");
            EnsureExitTransition(existingStates, "fauchageUp_deleteSythe", "idle");
            EnsureExitTransition(existingStates, "hacheMenu_deleteSythe", "idle");
            EnsureExitTransition(existingStates, "lanceFaux_end", "lanceFaux_endNoSythe");
            EnsureExitTransition(existingStates, "lanceFaux_endNoSythe", "idle");
            EnsureExitTransition(existingStates, "explosion_end", "idle");
            EnsureExitTransition(existingStates, "teteChercheuse_end", "idle");

            EditorUtility.SetDirty(controller);
        }

        private static void EnsureExitTransition(
            Dictionary<string, AnimatorState> states,
            string fromStateName,
            string toStateName)
        {
            if (!states.TryGetValue(fromStateName, out AnimatorState fromState) ||
                !states.TryGetValue(toStateName, out AnimatorState toState))
            {
                return;
            }

            AnimatorStateTransition[] transitions = fromState.transitions;
            for (int i = 0; i < transitions.Length; i++)
            {
                if (transitions[i].destinationState == toState)
                {
                    transitions[i].hasExitTime = true;
                    transitions[i].exitTime = 1f;
                    transitions[i].duration = 0f;
                    transitions[i].hasFixedDuration = true;
                    return;
                }
            }

            AnimatorStateTransition t = fromState.AddTransition(toState);
            t.hasExitTime = true;
            t.exitTime = 1f;
            t.duration = 0f;
            t.hasFixedDuration = true;
        }

        private static AnimatorController CreateOrUpdateSingleClipController(
            string controllerPath,
            string stateName,
            AnimationClip clip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState targetState = null;
            ChildAnimatorState[] states = sm.states;
            for (int i = 0; i < states.Length; i++)
            {
                if (string.Equals(states[i].state.name, stateName, StringComparison.Ordinal))
                {
                    targetState = states[i].state;
                    break;
                }
            }

            if (targetState == null)
            {
                targetState = sm.AddState(stateName, new Vector3(260f, 80f, 0f));
            }

            targetState.motion = clip;
            sm.defaultState = targetState;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip CreateOrUpdateSpriteClip(
            string assetPath,
            string clipName,
            List<Sprite> frames,
            float fps,
            bool loop)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = clipName };
                AssetDatabase.CreateAsset(clip, assetPath);
            }

            clip.frameRate = fps;
            var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            var keys = new ObjectReferenceKeyframe[frames.Count];
            for (int i = 0; i < frames.Count; i++)
            {
                keys[i] = new ObjectReferenceKeyframe
                {
                    time = i / fps,
                    value = frames[i]
                };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static Dictionary<string, VfxDefinition> BuildVfxDefinitions()
        {
            var map = new Dictionary<string, VfxDefinition>(StringComparer.Ordinal);
            string fxRoot = DeathArtRoot + "/FxAdele";

            Material fxAlphaMat = AssetDatabase.LoadAssetAtPath<Material>(BossFxAlphaMatPath);
            Material addMat = AssetDatabase.LoadAssetAtPath<Material>(BossDataRoot + "/Mat_BossDeath_Additive.mat");
            if (fxAlphaMat == null)
            {
                throw new InvalidOperationException($"Missing required material '{BossFxAlphaMatPath}'. Run BuildMaterials first.");
            }

            if (addMat == null)
            {
                throw new InvalidOperationException($"Missing required material '{BossDataRoot}/Mat_BossDeath_Additive.mat'. Run BuildMaterials first.");
            }

            // sbFx / sbFxBack boss attack VFX: Alpha blend + #FF00FF GlowKey (Mat_BossDeath_FxAlpha) + neutral Color.white tint
            map["ScytheSummoning"] = CreateOrUpdateVfx("Vfx_Death_ScytheSummoning", LoadSpritesMatching(fxRoot + "/fxAtksytheSummoning", "fxSytheSummoning_"), 30f, 14, fxAlphaMat);
            map["ScytheComboSwing"] = CreateOrUpdateVfx("Vfx_Death_ScytheComboSwing", LoadSpritesMatching(fxRoot + "/fxAtkHacheMenu", "FXAtkHacheMenu_"), 30f, 15, fxAlphaMat);
            map["ScytheDelete"] = CreateOrUpdateVfx("Vfx_Death_ScytheDelete", LoadSpritesMatching(fxRoot + "/fxAtkhacheMenu_deleteSythe", "fxAtkhacheMenu_deleteSythe_"), 30f, 14, fxAlphaMat);
            map["BigScytheDown"] = CreateOrUpdateVfx("Vfx_Death_BigScytheDown", LoadSpritesMatching(fxRoot + "/fxAtkfauchage_Down", "FXAtkfauchageDown_"), 30f, 16, fxAlphaMat);
            map["BigScytheUp"] = CreateOrUpdateVfx("Vfx_Death_BigScytheUp", LoadSpritesMatching(fxRoot + "/fxAtkfauchage_Up", "FXAtkfauchageUp_"), 30f, 16, fxAlphaMat);
            map["BigScytheDeleteDown"] = CreateOrUpdateVfx("Vfx_Death_BigScytheDeleteDown", LoadSpritesMatching(fxRoot + "/fxAtkfauchageDown_deleteSythe", "fxAtkfauchageDown_deleteSythe_"), 30f, 14, fxAlphaMat);
            map["BigScytheDeleteUp"] = CreateOrUpdateVfx("Vfx_Death_BigScytheDeleteUp", LoadSpritesMatching(fxRoot + "/fxAtkfauchageUp_deleteSythe", "fxAtkfauchageUp_deleteSythe_"), 30f, 14, fxAlphaMat);
            map["BigScythePreshotLoop"] = CreateOrUpdateVfx("Vfx_Death_BigScythePreshotLoop", LoadSpritesMatching(fxRoot + "/fxAtkfauchage_PreshotBubble", "FXAtkfauchagePreshot_loop_"), 24f, 13, fxAlphaMat, prewarmCount: 6);
            map["BigScythePreshotStrike"] = CreateOrUpdateVfx("Vfx_Death_BigScythePreshotStrike", LoadSpritesMatching(fxRoot + "/fxAtkfauchage_PreshotBubble", "FXAtkfauchagePreshot_0"), 30f, 16, fxAlphaMat, prewarmCount: 6);
            map["BigScythePreshotGradient"] = CreateOrUpdateVfx("Vfx_Death_BigScythePreshotGradient", LoadSpritesMatching(fxRoot + "/fxAtkfauchage_Preshot", "FXAtkfauchagePreshot_gradient_"), 24f, 11, fxAlphaMat, prewarmCount: 2);
            map["BigScythePreshotBeam"] = CreateOrUpdateVfx("Vfx_Death_BigScythePreshotBeam", LoadSpritesMatching(fxRoot + "/fxAtkfauchage_PreshotBorders", "FXAtkfauchagePreshot_gradientBorder_"), 18f, 12, fxAlphaMat, prewarmCount: 4);

            // Split fxAtkexplosion_end: charge implosion (0007..0033, 27f) vs instant detonation blast (0034..0045, 12f) (VFX-02)
            map["SoulBlastCharge"] = CreateOrUpdateVfx("Vfx_Death_SoulBlastCharge", LoadSpritesMatchingFrameRange(fxRoot + "/fxAtkexplosion_end", "FXAtkExplosion_", 7, 33), 30f, 15, fxAlphaMat);
            map["SoulBlastExplosion"] = CreateOrUpdateVfx("Vfx_Death_SoulBlastExplosion", LoadSpritesMatchingFrameRange(fxRoot + "/fxAtkexplosion_end", "FXAtkExplosion_", 34, 45), 30f, 16, fxAlphaMat);

            map["SoulDrain"] = CreateOrUpdateVfx("Vfx_Death_SoulDrain", LoadSpritesMatching(fxRoot + "/fxAtkdrain", "FXAtkDrain_0"), 30f, 15, fxAlphaMat);
            map["SoulDrainLoop"] = CreateOrUpdateVfx("Vfx_Death_SoulDrainLoop", LoadSpritesMatching(fxRoot + "/fxAtkdrain", "FXAtkDrain_loop_"), 30f, 15, fxAlphaMat);
            map["SoulDrainEnd"] = CreateOrUpdateVfx("Vfx_Death_SoulDrainEnd", LoadSpritesMatching(fxRoot + "/fxAtkdrain_end", "FXAtkDrain_end_"), 30f, 16, fxAlphaMat);
            map["ChainGrab"] = CreateOrUpdateVfx("Vfx_Death_ChainGrab", LoadSpritesMatching(fxRoot + "/fx_AdelechainGrab", "fx_AdelechainGrab_"), 15f, 18, fxAlphaMat);
            map["DeathDefeat"] = CreateOrUpdateVfx("Vfx_Death_Defeat", LoadSpritesMatching(fxRoot + "/fx_adeleDeath", "fx_adeleDeath_"), 24f, 18, fxAlphaMat);
            map["SoulScatter"] = CreateOrUpdateVfx("Vfx_Death_SoulScatter", LoadSpritesMatching(fxRoot + "/fxAmes", "FXAmes_"), 24f, 15, fxAlphaMat, prewarmCount: 14);
            map["ScytheBackingAura"] = CreateOrUpdateVfx("Vfx_Death_ScytheBackingAura", LoadSpritesMatching(fxRoot + "/fxAtkCharge", "FXAtkCharge_Faux_"), 30f, 9, fxAlphaMat);

            // True additive FX only: HomingSoul, SoulShard, and InterphaseScream (crisp star/halo rings, NOT FXAtkCharge_Faux!)
            map["HomingSoul"] = CreateOrUpdateVfx("Vfx_Death_HomingSoul", LoadSpritesMatching(fxRoot, "FXAmesChercheuse"), 24f, 15, addMat, prewarmCount: 6);
            map["SoulShard"] = CreateOrUpdateVfx("Vfx_Death_SoulShard", LoadSpritesMatching(fxRoot, "soulShard_"), 24f, 15, addMat, prewarmCount: 8);
            map["InterphaseScream"] = CreateOrUpdateVfx("Vfx_Death_InterphaseScream", LoadInterphaseScreamSprites(), 24f, 16, addMat, prewarmCount: 10);

            return map;
        }

        private static List<Sprite> LoadInterphaseScreamSprites()
        {
            string[] candidates =
            {
                ReferenceFeedbackVfxRoot + "/fxStar.png",
                ReferenceFeedbackVfxRoot + "/fxGlowWhite.png",
                ReferenceFeedbackVfxRoot + "/fxSmallStar.png"
            };

            var sprites = new List<Sprite>(candidates.Length);
            for (int i = 0; i < candidates.Length; i++)
            {
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(candidates[i]);
                if (sp != null)
                {
                    sprites.Add(sp);
                }
            }

            return sprites;
        }

        private static VfxDefinition CreateOrUpdateVfx(
            string assetName,
            List<Sprite> frames,
            float fps,
            int sortingOrder,
            Material materialOverride,
            float scale = 1f,
            int prewarmCount = 3)
        {
            if (frames == null || frames.Count == 0)
            {
                throw new InvalidOperationException($"BossDeathAssetImporter: VFX '{assetName}' resolved 0 sprite frames.");
            }

            string path = $"{BossVfxDataRoot}/{assetName}.asset";
            VfxDefinition def = AssetDatabase.LoadAssetAtPath<VfxDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<VfxDefinition>();
                def.name = assetName;
                AssetDatabase.CreateAsset(def, path);
            }

            var so = new SerializedObject(def);
            SerializedProperty framesProp = so.FindProperty("_frames");
            framesProp.arraySize = frames.Count;
            for (int i = 0; i < frames.Count; i++)
            {
                framesProp.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
            }

            so.FindProperty("_fps").floatValue = fps;
            so.FindProperty("_tint").colorValue = Color.white;
            so.FindProperty("_scale").floatValue = scale;
            so.FindProperty("_sortingOrder").intValue = sortingOrder;
            so.FindProperty("_prewarmCount").intValue = Mathf.Max(1, prewarmCount);
            so.FindProperty("_unlit").boolValue = true;
            SerializedProperty matProp = so.FindProperty("_materialOverride");
            if (matProp != null)
            {
                matProp.objectReferenceValue = materialOverride;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            return def;
        }

        private static void BuildBossDeathDataAsset(
            Dictionary<string, object> cdbExtract,
            Color32 fleshColor,
            Dictionary<string, VfxDefinition> vfxMap)
        {
            string dataAssetPath = BossDataRoot + "/BossDeathData.asset";
            BossDeathData data = AssetDatabase.LoadAssetAtPath<BossDeathData>(dataAssetPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<BossDeathData>();
                AssetDatabase.CreateAsset(data, dataAssetPath);
            }

            Dictionary<string, object> mobDeath = GetDict(cdbExtract, "mob_Death");
            int rawLife = GetFirstIntFromListOrScalar(mobDeath, "life", 4500);
            int scaledMaxHealth = Mathf.Clamp(Mathf.RoundToInt(rawLife * 0.30f), 1200, 1500);

            Color32 glowInner = IntToColor32(GetInt(mobDeath, "glowInnerColor", 0xFFFFFF));
            Color32 glowOuter = IntToColor32(GetInt(mobDeath, "glowOuterColor", 0x1300FF));
            data.SetEditorCombatStats(scaledMaxHealth, 1.0f, fleshColor, glowInner, glowOuter);

            // Parse Bip001 Spine2 tracks with stride-3 indexing [x, y, rot]
            BossDeathData.ChestTrackClip[] trackClips = ParseSpine2ChestTracks(out Vector2 defaultChestOffset);
            data.SetEditorChestTracks(defaultChestOffset, trackClips);

            // Populate 7 skills from CDB skill array
            var cdbSkillsById = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            if (mobDeath != null && mobDeath.TryGetValue("skill", out object skillsObj) && skillsObj is List<object> skillList)
            {
                for (int i = 0; i < skillList.Count; i++)
                {
                    if (skillList[i] is Dictionary<string, object> sdict &&
                        sdict.TryGetValue("id", out object idObj) &&
                        idObj is string sid)
                    {
                        cdbSkillsById[sid] = sdict;
                    }
                }
            }

            PopulateSkillFromCdb(data.ScytheCombo, cdbSkillsById, "scytheCombo", vfxMap["ScytheSummoning"], vfxMap["ScytheComboSwing"]);
            PopulateSkillFromCdb(data.BigScytheAtkDown, cdbSkillsById, "bigScytheAtkDown", vfxMap["ScytheSummoning"], vfxMap["BigScytheDown"]);
            PopulateSkillFromCdb(data.BigScytheAtkUp, cdbSkillsById, "bigScytheAtkUp", vfxMap["ScytheSummoning"], vfxMap["BigScytheUp"]);
            PopulateSkillFromCdb(data.ScytheThrow, cdbSkillsById, "scytheThrow", vfxMap["ScytheSummoning"], null);
            PopulateSkillFromCdb(data.SoulShot, cdbSkillsById, "soulShot", vfxMap["SoulShard"], vfxMap["HomingSoul"]);
            PopulateSkillFromCdb(data.SoulBlast, cdbSkillsById, "soulBlast", vfxMap["SoulBlastCharge"], vfxMap["SoulBlastExplosion"]);
            PopulateSkillFromCdb(data.SoulUltimate, cdbSkillsById, "soulUltimate", vfxMap["SoulDrain"], vfxMap["SoulBlastExplosion"]);

            data.Audio.SetEditorClips(
                interphaseScreamSfx: LoadAudio("purpleDLC_Death_interphaseScream.wav"),
                sickleSpawnSfx: LoadAudio("purpleDLC_Death_scytheSmall_spawn.wav"),
                sickleBreakSfx: LoadAudio("purpleDLC_Death_scytheSmall_break.wav"),
                bossDieSfx: LoadAudio("enm_beholder_die.wav"),
                arenaWallCloseSfx: LoadAudio("enm_mamatick_side_charge.wav"),
                chainLoopSfx: LoadAudio("purpleDLC_DeathChain_LoopChain.wav"),
                chainGrabSfx: LoadAudio("purpleDLC_DeathChain_Grab.wav"),
                dieIntroSfx: LoadAudio("rtc_death_die1.wav"),
                dieLoopSfx: LoadAudio("rtc_death_die2.wav"),
                bossIntroSfx: LoadAudio("rtc_death_intro.wav"),
                chainHookSfx: LoadAudio("rtc_death_hook.wav"),
                bossWinJingleSfx: LoadAudio("jingle_boss_win.wav"),
                arenaIntroMusic: LoadAudio("DeathArena_intro.ogg"),
                arenaLoopMusic: LoadAudio("DeathArena_loop.ogg"),
                arenaAmbienceMusic: LoadAudio("death_arena_amb.ogg"));

            data.Vfx.SetEditorDefinitions(
                scytheSummoningVfx: vfxMap["ScytheSummoning"],
                scytheComboSwingVfx: vfxMap["ScytheComboSwing"],
                bigScytheDownVfx: vfxMap["BigScytheDown"],
                bigScytheUpVfx: vfxMap["BigScytheUp"],
                bigScythePreshotLoopVfx: vfxMap["BigScythePreshotLoop"],
                bigScythePreshotStrikeVfx: vfxMap["BigScythePreshotStrike"],
                soulBlastExplosionVfx: vfxMap["SoulBlastExplosion"],
                soulDrainVfx: vfxMap["SoulDrain"],
                soulShardVfx: vfxMap["SoulShard"],
                chainGrabVfx: vfxMap["ChainGrab"],
                deathDefeatVfx: vfxMap["DeathDefeat"],
                scytheDeleteVfx: vfxMap["ScytheDelete"],
                interphaseScreamVfx: vfxMap["InterphaseScream"],
                soulScatterVfx: vfxMap["SoulScatter"],
                homingSoulVfx: vfxMap["HomingSoul"],
                bigScythePreshotBeamVfx: vfxMap["BigScythePreshotBeam"],
                soulDrainEndVfx: vfxMap["SoulDrainEnd"]);

            var soData = new SerializedObject(data);
            SerializedProperty vhProp = soData.FindProperty("_victoryHeading");
            SerializedProperty vdProp = soData.FindProperty("_victoryDescription");
            if (vhProp != null) vhProp.stringValue = CleanVictoryHeading;
            if (vdProp != null) vdProp.stringValue = CleanVictoryDescription;

            SerializedProperty vfxProp = soData.FindProperty("_vfx");
            if (vfxProp != null)
            {
                SetObjectRefRelative(vfxProp, "_soulBlastChargeVfx", vfxMap["SoulBlastCharge"]);
                SetObjectRefRelative(vfxProp, "_bigScytheDeleteDownVfx", vfxMap["BigScytheDeleteDown"]);
                SetObjectRefRelative(vfxProp, "_bigScytheDeleteUpVfx", vfxMap["BigScytheDeleteUp"]);
                SetObjectRefRelative(vfxProp, "_bigScythePreshotGradientVfx", vfxMap["BigScythePreshotGradient"]);
                SetObjectRefRelative(vfxProp, "_soulDrainLoopVfx", vfxMap["SoulDrainLoop"]);
                SetObjectRefRelative(vfxProp, "_scytheBackingAuraVfx", vfxMap["ScytheBackingAura"]);
                SetObjectRefRelative(vfxProp, "_homingSoulVfx", vfxMap["HomingSoul"]);
                SetObjectRefRelative(vfxProp, "_bigScythePreshotBeamVfx", vfxMap["BigScythePreshotBeam"]);
                SetObjectRefRelative(vfxProp, "_soulDrainEndVfx", vfxMap["SoulDrainEnd"]);
            }

            soData.ApplyModifiedPropertiesWithoutUndo();

            // Apply canonical Phase 1 rebalanced combat profile (1950 HP / fair SoulUltimate) and
            // VFX upgrades so running ImportAll() or RebuildParityAssetsFromCli() never reverts playtest polish.
            Material addMat = AssetDatabase.LoadAssetAtPath<Material>(BossDataRoot + "/Mat_BossDeath_Additive.mat");
            if (addMat != null)
            {
                BossDeathSceneBuilder.UpgradeBossVfxDefinitions(data, addMat);
            }

            BossDeathSceneBuilder.ApplyTunedPhase1CombatProfile(data);
            EditorUtility.SetDirty(data);
        }

        private static void SetObjectRefRelative(SerializedProperty parent, string relativePath, UnityEngine.Object value)
        {
            SerializedProperty prop = parent.FindPropertyRelative(relativePath);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
            }
        }

        private static readonly Dictionary<string, (string Charge, string Release, string Hit)> CanonicalSkillSfxFiles =
            new Dictionary<string, (string Charge, string Release, string Hit)>(StringComparer.OrdinalIgnoreCase)
            {
                { "scytheCombo", ("purpleDLC_Death_scytheCharge01.wav", "purpleDLC_Death_scytheCombo_release.wav", null) },
                { "bigScytheAtkDown", ("purpleDLC_Death_scytheCharge01.wav", "purpleDLC_Death_scytheDown_release.wav", null) },
                { "bigScytheAtkUp", ("purpleDLC_Death_scytheCharge01.wav", "purpleDLC_Death_scytheUp_release.wav", null) },
                { "scytheThrow", ("purpleDLC_Death_scytheCharge01.wav", "purpleDLC_Death_scytheThrow_release.wav", null) },
                { "soulShot", ("purpleDLC_Death_soulShot_charge.wav", "purpleDLC_Death_soulShot_release.wav", "purpleDLC_Death_soulShot_hit.wav") },
                { "soulBlast", ("purpleDLC_Death_soulBlast_load.wav", "purpleDLC_Death_soulBlast_end.wav", null) },
                { "soulUltimate", ("purpleDLC_Death_soulUltimate_release.wav", null, null) }
            };

        private static void PopulateSkillFromCdb(
            BossDeathData.BossSkillConfig target,
            Dictionary<string, Dictionary<string, object>> cdbSkills,
            string cdbId,
            VfxDefinition chargeVfx,
            VfxDefinition executeVfx)
        {
            if (target == null)
            {
                return;
            }

            CanonicalSkillSfxFiles.TryGetValue(cdbId, out (string Charge, string Release, string Hit) fallbackSfx);

            if (!cdbSkills.TryGetValue(cdbId, out Dictionary<string, object> row) || row == null)
            {
                AudioClip preservedCharge = target.SfxCharge != null ? target.SfxCharge : LoadAudio(fallbackSfx.Charge);
                AudioClip preservedRelease = target.SfxRelease != null ? target.SfxRelease : LoadAudio(fallbackSfx.Release);
                AudioClip preservedHit = target.SfxHit != null ? target.SfxHit : LoadAudio(fallbackSfx.Hit);
                target.SetEditorAssets(preservedCharge, preservedRelease, preservedHit, chargeVfx, executeVfx);
                return;
            }

            int rawPower = GetFirstIntFromListOrScalar(row, "power", 0);
            int scaledDamage = string.Equals(cdbId, "soulUltimate", StringComparison.OrdinalIgnoreCase) || rawPower <= 0
                ? 0
                : Mathf.Clamp(Mathf.RoundToInt(12f + (rawPower - 8f) * (16f / 17f)), 12, 28);

            float charge = GetFloat(row, "charge", target.ChargeSeconds);
            float cooldown = GetFloat(row, "coolDown", target.CooldownSeconds);

            int hitFrame = GetInt(row, "hitFrame", target.HitFrame);
            float rawRadius = GetFloat(row, "radius", 0f);
            Dictionary<string, object> props = GetDict(row, "props");

            float radiusCells = target.RadiusCells;
            float widthCells = target.HitboxWidthCells;
            float heightCells = target.HitboxHeightCells;

            if (string.Equals(cdbId, "soulBlast", StringComparison.OrdinalIgnoreCase) && rawRadius > 0f)
            {
                radiusCells = rawRadius;
            }
            else if (rawRadius > 0f && widthCells > 0f)
            {
                widthCells = rawRadius;
            }

            if (props != null && props.ContainsKey("height"))
            {
                heightCells = GetFloat(props, "height", heightCells);
            }

            float speed = props != null && props.ContainsKey("speed")
                ? GetFloat(props, "speed", target.Speed)
                : target.Speed;
            float moveSpeed = props != null && props.ContainsKey("move")
                ? GetFloat(props, "move", target.MoveSpeed)
                : target.MoveSpeed;
            float tick = props != null && props.ContainsKey("tick")
                ? GetFloat(props, "tick", target.TickIntervalSeconds)
                : target.TickIntervalSeconds;
            float chargeAnimSpd = GetFloat(row, "chargeAnimSpd", target.ChargeAnimSpeed);
            float execAnimSpd = GetFloat(row, "execAnimSpd", target.ExecAnimSpeed);

            target.SetEditorCdbTimingAndPower(
                damage: scaledDamage,
                chargeSeconds: charge,
                cooldownSeconds: cooldown,
                hitFrame: hitFrame,
                radiusCells: radiusCells,
                hitboxWidthCells: widthCells,
                hitboxHeightCells: heightCells,
                speed: speed,
                moveSpeed: moveSpeed,
                tickIntervalSeconds: tick,
                durationSeconds: target.DurationSeconds,
                chargeAnimSpeed: chargeAnimSpd > 0f ? chargeAnimSpd : 1f,
                execAnimSpeed: execAnimSpd > 0f ? execAnimSpd : 1f);

            AudioClip sfxCharge = FirstNonNullAudio(LoadAudioFromCdbRelPath(GetString(row, "sfxCharge")), target.SfxCharge, LoadAudio(fallbackSfx.Charge));
            AudioClip sfxRelease = FirstNonNullAudio(LoadAudioFromCdbRelPath(GetString(row, "sfxRelease")), target.SfxRelease, LoadAudio(fallbackSfx.Release));
            AudioClip sfxHit = FirstNonNullAudio(LoadAudioFromCdbRelPath(GetString(row, "sfxHit")), target.SfxHit, LoadAudio(fallbackSfx.Hit));
            target.SetEditorAssets(sfxCharge, sfxRelease, sfxHit, chargeVfx, executeVfx);
        }

        private static AudioClip FirstNonNullAudio(AudioClip primary, AudioClip secondary, AudioClip tertiary)
        {
            if (primary != null) return primary;
            if (secondary != null) return secondary;
            return tertiary;
        }

        private static BossDeathData.ChestTrackClip[] ParseSpine2ChestTracks(out Vector2 defaultOffsetFromCenter)
        {
            defaultOffsetFromCenter = new Vector2(0f, 0.75f);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string tracksFile = Path.Combine(projectRoot, DeathArtRoot, "Adele_tracks.json");
            if (!File.Exists(tracksFile))
            {
                return Array.Empty<BossDeathData.ChestTrackClip>();
            }

            if (!(MiniJsonParser.Parse(File.ReadAllText(tracksFile)) is Dictionary<string, object> root))
            {
                return Array.Empty<BossDeathData.ChestTrackClip>();
            }

            var clips = new List<BossDeathData.ChestTrackClip>(root.Count);
            foreach (KeyValuePair<string, object> kv in root)
            {
                if (!(kv.Value is Dictionary<string, object> bones) ||
                    !bones.TryGetValue("Bip001 Spine2", out object arrObj) ||
                    !(arrObj is List<object> arr) ||
                    arr.Count < 3)
                {
                    continue;
                }

                int frameCount = arr.Count / 3;
                var offsets = new Vector2[frameCount];
                for (int f = 0; f < frameCount; f++)
                {
                    float x = Convert.ToSingle(arr[f * 3], CultureInfo.InvariantCulture);
                    float y = Convert.ToSingle(arr[f * 3 + 1], CultureInfo.InvariantCulture);
                    float offsetXFromFoot = (x - AdelePivotPx) / BossPixelsPerUnit;
                    float offsetYFromFoot = (AdelePivotPx - y) / BossPixelsPerUnit;
                    offsets[f] = new Vector2(offsetXFromFoot, offsetYFromFoot - AdeleHalfHeightUnits);
                }

                if (string.Equals(kv.Key, "drain_load", StringComparison.Ordinal) && offsets.Length > 0)
                {
                    defaultOffsetFromCenter = offsets[0];
                }

                clips.Add(new BossDeathData.ChestTrackClip(kv.Key, offsets));
            }

            return clips.ToArray();
        }

        private static void WireGlobalWebGlFonts()
        {
            Font displayFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "/crimson_pro_bold.ttf");
            Font bodyFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "/crimson_pro_regular.ttf");
            Font monoFont = AssetDatabase.LoadAssetAtPath<Font>(FontsRoot + "/jetbrains_mono_regular.ttf");

            if (displayFont == null)
            {
                throw new InvalidOperationException("Missing display font Assets/_Project/Art/Fonts/crimson_pro_bold.ttf.");
            }

            string catalogPath = HudResourcesRoot + "/HudFontCatalog.asset";
            HudFontCatalog catalog = AssetDatabase.LoadAssetAtPath<HudFontCatalog>(catalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<HudFontCatalog>();
                AssetDatabase.CreateAsset(catalog, catalogPath);
            }

            catalog.ConfigureFonts(displayFont, bodyFont, monoFont);
            EditorUtility.SetDirty(catalog);

            if (File.Exists(Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), PlayerHudPrefabPath)))
            {
                GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PlayerHudPrefabPath);
                try
                {
                    bool dirty = false;
                    if (!prefabRoot.TryGetComponent(out DarkFantasyHud hud))
                    {
                        hud = prefabRoot.AddComponent<DarkFantasyHud>();
                        dirty = true;
                    }

                    var so = new SerializedObject(hud);
                    SerializedProperty fontProp = so.FindProperty("_customSerifFont");
                    if (fontProp != null && fontProp.objectReferenceValue != displayFont)
                    {
                        fontProp.objectReferenceValue = displayFont;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        dirty = true;
                    }

                    Text[] hudTexts = prefabRoot.GetComponentsInChildren<Text>(true);
                    for (int i = 0; i < hudTexts.Length; i++)
                    {
                        Text t = hudTexts[i];
                        if (t != null && (t.font == null || t.font.name == "LegacyRuntime" || t.font.name == "Arial"))
                        {
                            t.font = displayFont;
                            dirty = true;
                        }
                    }

                    if (dirty)
                    {
                        PrefabUtility.SaveAsPrefabAsset(prefabRoot, PlayerHudPrefabPath);
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(prefabRoot);
                }
            }
        }

        private static Dictionary<string, object> LoadCdbExtract()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string jsonPath = Path.Combine(projectRoot, ".stackpowers", "cache", "deadcells_raw", "death_cdb_extract.json");
            if (!File.Exists(jsonPath))
            {
                return new Dictionary<string, object>();
            }

            return MiniJsonParser.Parse(File.ReadAllText(jsonPath)) as Dictionary<string, object>
                   ?? new Dictionary<string, object>();
        }

        private static Color32 ExtractFleshColor(Dictionary<string, object> cdbExtract)
        {
            Dictionary<string, object> mob = GetDict(cdbExtract, "mob_Death");
            int fleshInt = GetInt(mob, "flesh1", 15596543); // 0xEDFBFF
            return IntToColor32(fleshInt);
        }

        private static Color32 IntToColor32(int rgb)
        {
            byte r = (byte)((rgb >> 16) & 0xFF);
            byte g = (byte)((rgb >> 8) & 0xFF);
            byte b = (byte)(rgb & 0xFF);
            return new Color32(r, g, b, 255);
        }

        private static AudioClip LoadAudioFromCdbRelPath(string cdbRelPath)
        {
            if (string.IsNullOrEmpty(cdbRelPath))
            {
                return null;
            }

            string fileName = Path.GetFileName(cdbRelPath);
            return LoadAudio(fileName);
        }

        private static AudioClip LoadAudio(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return null;
            }

            return AssetDatabase.LoadAssetAtPath<AudioClip>($"{BossAudioRoot}/{fileName}");
        }

        private static List<string> CollectAssetPngs(string assetFolder)
        {
            var result = new List<string>();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullDir = Path.Combine(projectRoot, assetFolder);
            if (!Directory.Exists(fullDir))
            {
                return result;
            }

            string[] files = Directory.GetFiles(fullDir, "*.png", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.Ordinal);
            for (int i = 0; i < files.Length; i++)
            {
                string rel = files[i].Substring(projectRoot.Length + 1).Replace('\\', '/');
                result.Add(rel);
            }

            return result;
        }

        private static Dictionary<string, List<Sprite>> LoadGroupedSprites(string assetFolder)
        {
            var grouped = new Dictionary<string, List<(int index, Sprite sprite)>>(StringComparer.Ordinal);
            List<string> pngs = CollectAssetPngs(assetFolder);

            for (int i = 0; i < pngs.Count; i++)
            {
                string path = pngs[i];
                if (path.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp == null)
                {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(path);
                Match m = FrameSuffixRegex.Match(stem);
                string groupName = m.Success ? m.Groups[1].Value : stem;
                int frameIdx = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;

                if (!grouped.TryGetValue(groupName, out List<(int index, Sprite sprite)> list))
                {
                    list = new List<(int index, Sprite sprite)>();
                    grouped[groupName] = list;
                }

                list.Add((frameIdx, sp));
            }

            var finalMap = new Dictionary<string, List<Sprite>>(grouped.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<(int index, Sprite sprite)>> kv in grouped)
            {
                kv.Value.Sort((a, b) => a.index.CompareTo(b.index));
                var sprites = new List<Sprite>(kv.Value.Count);
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    sprites.Add(kv.Value[i].sprite);
                }

                finalMap[kv.Key] = sprites;
            }

            return finalMap;
        }

        private static List<Sprite> LoadSortedSpritesInFolder(string assetFolder)
        {
            return LoadSpritesMatching(assetFolder, string.Empty);
        }

        private static List<Sprite> LoadSpritesMatching(string assetFolder, string filePrefix)
        {
            return LoadSpritesMatchingFrameRange(assetFolder, filePrefix, int.MinValue, int.MaxValue);
        }

        private static List<Sprite> LoadSpritesMatchingFrameRange(
            string assetFolder,
            string filePrefix,
            int minFrameIndex,
            int maxFrameIndex)
        {
            List<string> pngs = CollectAssetPngs(assetFolder);
            var pairs = new List<(int index, string name, Sprite sprite)>();

            for (int i = 0; i < pngs.Count; i++)
            {
                string path = pngs[i];
                if (path.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase) ||
                    path.EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string fileName = Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrEmpty(filePrefix) && !fileName.StartsWith(filePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Do not recurse into deeper sub-groups when loading root fxAdele sprites
                if (string.IsNullOrEmpty(filePrefix) == false)
                {
                    string parentAssetDir = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? string.Empty;
                    if (!string.Equals(parentAssetDir, assetFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                Match m = FrameSuffixRegex.Match(fileName);
                int idx = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : i;
                if (idx < minFrameIndex || idx > maxFrameIndex)
                {
                    continue;
                }

                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sp == null)
                {
                    continue;
                }

                pairs.Add((idx, fileName, sp));
            }

            pairs.Sort((a, b) =>
            {
                int cmp = a.index.CompareTo(b.index);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.name, b.name);
            });

            var result = new List<Sprite>(pairs.Count);
            for (int i = 0; i < pairs.Count; i++)
            {
                result.Add(pairs[i].sprite);
            }

            return result;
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

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val is Dictionary<string, object> sub)
            {
                return sub;
            }

            return null;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val is string s)
            {
                return s;
            }

            return null;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null)
            {
                return Convert.ToInt32(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        private static float GetFloat(Dictionary<string, object> dict, string key, float fallback)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null)
            {
                return Convert.ToSingle(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        private static int GetFirstIntFromListOrScalar(Dictionary<string, object> dict, string key, int fallback)
        {
            if (dict == null || !dict.TryGetValue(key, out object val) || val == null)
            {
                return fallback;
            }

            if (val is List<object> list && list.Count > 0 && list[0] != null)
            {
                return Convert.ToInt32(list[0], CultureInfo.InvariantCulture);
            }

            return Convert.ToInt32(val, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parses a JSON object using the zero-dependency RFC-8259 MiniJsonParser.
        /// </summary>
        internal static Dictionary<string, object> ParseJsonObject(string json)
        {
            return MiniJsonParser.Parse(json) as Dictionary<string, object>;
        }

        /// <summary>
        /// Zero-dependency RFC-8259 JSON parser for Editor-time CDB &amp; Adele_tracks dictionary deserialization.
        /// </summary>
        private static class MiniJsonParser
        {
            public static object Parse(string json)
            {
                if (string.IsNullOrEmpty(json))
                {
                    return null;
                }

                int index = 0;
                return ParseValue(json, ref index);
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length)
                {
                    return null;
                }

                char c = s[i];
                switch (c)
                {
                    case '{':
                        return ParseObject(s, ref i);
                    case '[':
                        return ParseArray(s, ref i);
                    case '"':
                        return ParseString(s, ref i);
                    case 't':
                        i += 4;
                        return true;
                    case 'f':
                        i += 5;
                        return false;
                    case 'n':
                        i += 4;
                        return null;
                    default:
                        return ParseNumber(s, ref i);
                }
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; // '{'
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length)
                    {
                        break;
                    }

                    if (s[i] == '}')
                    {
                        i++;
                        break;
                    }

                    if (s[i] == ',')
                    {
                        i++;
                        continue;
                    }

                    string key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ':')
                    {
                        i++;
                    }

                    dict[key] = ParseValue(s, ref i);
                }

                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>();
                i++; // '['
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length)
                    {
                        break;
                    }

                    if (s[i] == ']')
                    {
                        i++;
                        break;
                    }

                    if (s[i] == ',')
                    {
                        i++;
                        continue;
                    }

                    list.Add(ParseValue(s, ref i));
                }

                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                var sb = new StringBuilder();
                i++; // '"'
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"')
                    {
                        break;
                    }

                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        switch (esc)
                        {
                            case '"':
                            case '\\':
                            case '/':
                                sb.Append(esc);
                                break;
                            case 'b':
                                sb.Append('\b');
                                break;
                            case 'f':
                                sb.Append('\f');
                                break;
                            case 'n':
                                sb.Append('\n');
                                break;
                            case 'r':
                                sb.Append('\r');
                                break;
                            case 't':
                                sb.Append('\t');
                                break;
                            case 'u':
                                if (i + 4 <= s.Length)
                                {
                                    int code = Convert.ToInt32(s.Substring(i, 4), 16);
                                    sb.Append((char)code);
                                    i += 4;
                                }

                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private static object ParseNumber(string s, ref int i)
            {
                int start = i;
                bool isFloat = false;
                while (i < s.Length)
                {
                    char c = s[i];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+')
                    {
                        i++;
                    }
                    else if (c == '.' || c == 'e' || c == 'E')
                    {
                        isFloat = true;
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                string token = s.Substring(start, i - start);
                if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lval))
                {
                    return lval;
                }

                double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dval);
                return dval;
            }

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
            }
        }
    }
}
