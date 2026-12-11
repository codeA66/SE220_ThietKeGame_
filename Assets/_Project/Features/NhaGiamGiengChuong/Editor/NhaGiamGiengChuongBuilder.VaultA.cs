using System;
using System.IO;
using System.Linq;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Tools.Editor;
using DeadCells.VFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace DeadCells.NhaGiamGiengChuong.Editor
{
    public static partial class NhaGiamGiengChuongBuilder
    {
        private const string VaultASpriteFolder = "Assets/_Project/Art/Environment/Prison/Sprites";
        private const string VaultAAudioFolder = FeatureRoot + "/Audio";
        private const string VaultAAudioPath = VaultAAudioFolder + "/RoomAmbient_VaultA.wav";
        private const string VaultAMusicIntroPath = VaultAAudioFolder + "/music_vaulta_sanctuary_intro.ogg";
        private const string VaultAMusicLoopPath = VaultAAudioFolder + "/music_vaulta_sanctuary_loop.ogg";
        private const string VaultAAmbienceCathedralPath = VaultAAudioFolder + "/amb_vaulta_cathedral_loop.ogg";
        private const string VaultAAmbienceCandlePath = VaultAAudioFolder + "/amb_vaulta_candle_crackle_loop.ogg";
        private const string VaultASfxSecretRevealPath = VaultAAudioFolder + "/sfx_vaulta_secret_reveal_01.wav";
        private const string VaultASfxPassageEnterPath = VaultAAudioFolder + "/sfx_vaulta_passage_enter_01.wav";
        private const string VaultASfxPassageExitPath = VaultAAudioFolder + "/sfx_vaulta_passage_exit_01.wav";
        private const string VaultASfxInscriptionOpenPath = VaultAAudioFolder + "/sfx_vaulta_inscription_open_01.wav";
        private const string VaultASfxInscriptionClosePath = VaultAAudioFolder + "/sfx_vaulta_inscription_close_01.wav";
        private const string VaultADisplayFontPath = "Assets/_Project/Art/Fonts/crimson_pro_bold.ttf";
        private const string VaultABodyFontPath = "Assets/_Project/Art/Fonts/crimson_pro_regular.ttf";
        private const string VaultAMonoFontPath = "Assets/_Project/Art/Fonts/jetbrains_mono_regular.ttf";
        private const string VaultAInscriptionTitle = "Bức Họa Không Đề Tên";
        private const string VaultAInscriptionBody =
            "Giữa vương quốc đổ nát và muôn vàn vòng lặp u tối, vẫn còn một khoảng nắng chẳng bao giờ tắt.\n" +
            "Nơi lưu giữ hình bóng của một tình yêu thuần khiết và vĩnh hằng.";
        private const string VaultAInscriptionDismissHint = "[E] Đóng  ·  Di chuyển để rời đi";

        private static readonly Rect MainMapBounds = new Rect(-104f, -20f, 340f, 86f);
        private static readonly Rect VaultABounds = new Rect(176f, 27f, 28f, 24f);

        private static readonly Color VaultAUiPromptShadow = new Color32(6, 4, 8, 199);
        private static readonly Color VaultAUiBannerShadow = new Color32(5, 4, 7, 209);
        private static readonly Color VaultAUiIron = new Color32(46, 40, 48, 255);
        private static readonly Color VaultAUiGold = new Color32(176, 138, 64, 255);
        private static readonly Color VaultAUiBrightGold = new Color32(236, 190, 86, 255);
        private static readonly Color VaultAUiBone = new Color32(226, 212, 184, 255);
        private static readonly Color VaultAUiMuted = new Color32(190, 180, 164, 255);
        private static readonly Color VaultAUiCrimson = new Color32(150, 16, 26, 255);
        private static readonly Color VaultAUiLetterbox = new Color32(8, 6, 10, 255);
        private static readonly Color VaultAUiLetterboxHairline = new Color32(176, 138, 64, 107);

        private static readonly (string fileName, int maxSize)[] VaultAPixelSpriteSpecs =
        {
            ("VaultA_CathedralBackdrop.png", 1024),
            ("VaultA_SunArchWindow.png", 256),
            ("VaultA_SunbeamShaft.png", 512),
            ("VaultA_SandstoneColumn.png", 512),
            ("VaultA_RoyalBanner.png", 256),
            ("VaultA_Candelabra.png", 128),
            ("VaultA_CandleFlames.png", 128),
            ("VaultA_AltarDais.png", 512),
            ("VaultA_HangingIvy.png", 256),
            ("VaultA_StonePlinth.png", 64),
            ("VaultA_RoyalCarpet.png", 128),
            ("VaultA_MossFlowers.png", 64),
            ("VaultA_CrackedWallPatch.png", 128),
            ("VaultA_DarkFissure.png", 128),
            ("VaultA_UiFrame9Slice.png", 64),
        };

        private static readonly string[] VaultANormalSpriteNames =
        {
            "VaultA_CathedralBackdrop.png",
            "VaultA_SunArchWindow.png",
            "VaultA_SandstoneColumn.png",
            "VaultA_RoyalBanner.png",
            "VaultA_Candelabra.png",
            "VaultA_AltarDais.png",
            "VaultA_HangingIvy.png",
            "VaultA_StonePlinth.png",
            "VaultA_RoyalCarpet.png",
            "VaultA_MossFlowers.png",
            "VaultA_CrackedWallPatch.png",
            "VaultA_DarkFissure.png",
        };

        private sealed class VaultASanctuaryMaterials
        {
            public Material GodRay;
            public Material StainedGlass;
            public Material CathedralBackdrop;
            public Material CandleFlame;
            public Material BannerSway;
            public Material IvySway;
            public Material SanctuaryMist;
            public Material PrisonMistSpill;
        }

        private static VaultASanctuaryMaterials EnsureVaultASanctuaryMaterials()
        {
            string dir = EnvironmentMaterialBuilder.MaterialDirectory;

            Material GetOrCreate(string fileName, string shaderName)
            {
                Shader shader = Shader.Find(shaderName);
                if (shader == null)
                    throw new InvalidOperationException($"Missing required VaultA shader: '{shaderName}'.");
                string path = $"{dir}/{fileName}";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, path);
                }
                else if (mat.shader != shader)
                {
                    mat.shader = shader;
                }
                return mat;
            }

            var godRay = GetOrCreate("Mat_VaultA_GodRay.mat", "DeadCells/VaultASanctuaryGodRay2D");
            godRay.SetColor("_Color", new Color(1.00f, 0.90f, 0.66f, 0.56f));
            godRay.SetFloat("_ScrollSpeed", 0.08f);
            godRay.SetFloat("_ShimmerStrength", 0.24f);
            godRay.SetFloat("_DustSparkle", 0.20f);
            godRay.SetFloat("_TapestryClearance", 0.84f);
            godRay.SetVector("_PortraitBounds", new Vector4(190.0f, 37.5f, 3.65f, 4.95f));
            EditorUtility.SetDirty(godRay);

            var stainedGlass = GetOrCreate("Mat_VaultA_StainedGlass.mat", "DeadCells/VaultAStainedGlass2D");
            stainedGlass.SetColor("_Color", Color.white);
            stainedGlass.SetColor("_GlassEmissionColor", new Color(1.36f, 1.12f, 0.78f, 1.0f));
            stainedGlass.SetFloat("_GlassThreshold", 0.48f);
            stainedGlass.SetFloat("_ShimmerSpeed", 0.35f);
            stainedGlass.SetFloat("_ShimmerAmount", 0.10f);
            stainedGlass.SetFloat("_GlassMode", 0.0f);
            EditorUtility.SetDirty(stainedGlass);

            var cathedralBackdrop = GetOrCreate("Mat_VaultA_CathedralBackdrop.mat", "DeadCells/VaultAStainedGlass2D");
            cathedralBackdrop.SetColor("_Color", Color.white);
            cathedralBackdrop.SetColor("_GlassEmissionColor", new Color(0.84f, 1.18f, 1.56f, 1.0f));
            cathedralBackdrop.SetFloat("_GlassThreshold", 0.48f);
            cathedralBackdrop.SetFloat("_ShimmerSpeed", 0.22f);
            cathedralBackdrop.SetFloat("_ShimmerAmount", 0.09f);
            cathedralBackdrop.SetFloat("_GlassMode", 1.0f);
            EditorUtility.SetDirty(cathedralBackdrop);

            var candleFlame = GetOrCreate("Mat_VaultA_CandleFlame.mat", "DeadCells/VaultACandleFlame2D");
            candleFlame.SetColor("_EmissionColor", new Color(1.92f, 1.32f, 0.56f, 1.0f));
            candleFlame.SetFloat("_FlickerSpeed", 4.2f);
            candleFlame.SetFloat("_FlickerAmount", 0.14f);
            candleFlame.SetFloat("_SwayAmount", 0.014f);
            candleFlame.SetFloat("_CenterWickV", 0.893f);
            candleFlame.SetFloat("_ArchDrop", 0.340f);
            candleFlame.SetFloat("_FlameHeightV", 0.072f);
            EditorUtility.SetDirty(candleFlame);

            var bannerSway = GetOrCreate("Mat_VaultA_BannerSway.mat", "DeadCells/VertexSway2D");
            bannerSway.SetColor("_Color", Color.white);
            bannerSway.SetFloat("_SwayAmplitude", 0.045f);
            bannerSway.SetFloat("_SwayFrequency", 1.15f);
            bannerSway.SetFloat("_SwayPhaseScale", 0.65f);
            bannerSway.SetFloat("_UseWorldYPin", 0.0f);
            bannerSway.SetFloat("_PinTopWorldY", 0.0f);
            bannerSway.SetFloat("_SwaySpanY", 1.0f);
            EditorUtility.SetDirty(bannerSway);

            var ivySway = GetOrCreate("Mat_VaultA_IvySway.mat", "DeadCells/VertexSway2D");
            ivySway.SetColor("_Color", Color.white);
            ivySway.SetFloat("_SwayAmplitude", 0.055f);
            ivySway.SetFloat("_SwayFrequency", 0.95f);
            ivySway.SetFloat("_SwayPhaseScale", 0.80f);
            ivySway.SetFloat("_UseWorldYPin", 0.0f);
            ivySway.SetFloat("_PinTopWorldY", 0.0f);
            ivySway.SetFloat("_SwaySpanY", 1.0f);
            EditorUtility.SetDirty(ivySway);

            var sanctuaryMist = GetOrCreate("Mat_VaultA_SanctuaryMist.mat", "DeadCells/GroundMist2D");
            sanctuaryMist.SetColor("_MistColor", new Color(0.94f, 0.78f, 0.54f, 0.15f));
            sanctuaryMist.SetFloat("_ScrollSpeed", 0.018f);
            sanctuaryMist.SetFloat("_NoiseScale", 2.8f);
            EditorUtility.SetDirty(sanctuaryMist);

            var prisonMistSpill = GetOrCreate("Mat_VaultA_PrisonMistSpill.mat", "DeadCells/GroundMist2D");
            prisonMistSpill.SetColor("_MistColor", new Color(0.38f, 0.74f, 0.82f, 0.30f));
            prisonMistSpill.SetFloat("_ScrollSpeed", 0.025f);
            prisonMistSpill.SetFloat("_NoiseScale", 3.2f);
            EditorUtility.SetDirty(prisonMistSpill);

            AssetDatabase.SaveAssets();
            return new VaultASanctuaryMaterials
            {
                GodRay = godRay,
                StainedGlass = stainedGlass,
                CathedralBackdrop = cathedralBackdrop,
                CandleFlame = candleFlame,
                BannerSway = bannerSway,
                IvySway = ivySway,
                SanctuaryMist = sanctuaryMist,
                PrisonMistSpill = prisonMistSpill,
            };
        }

        /// <summary>
        /// Reimports the 15 VaultA pixel-art sprites at 24 PPU Point, rebuilds VaultA.prefab,
        /// and surgically refreshes the VaultA objects in NhaGiamGiengChuong.unity without
        /// modifying unrelated room prefabs or scene entries.
        /// </summary>
        [MenuItem("Tools/DeadCells/Scenes/Rebuild VaultA Pixel Polish")]
        public static void RebuildVaultAPolish()
        {
            SortingLayerSetup.EnsureDeadCellsSortingLayers();
            var spriteLit = AssetDatabase.LoadAssetAtPath<Material>(SpriteLitMatPath);
            if (spriteLit == null)
                throw new InvalidOperationException("Missing material: " + SpriteLitMatPath);
            var spriteUnlit = AssetDatabase.LoadAssetAtPath<Material>(SpriteUnlitMatPath);
            if (spriteUnlit == null)
                throw new InvalidOperationException("Missing material: " + SpriteUnlitMatPath);
            var particlesUnlit = AssetDatabase.LoadAssetAtPath<Material>(ParticlesUnlitMatPath);
            if (particlesUnlit == null)
                throw new InvalidOperationException("Missing material: " + ParticlesUnlitMatPath);

            ConfigureVaultASpriteImporters();
            var palette = LoadPrisonPalette();
            SaveRoomPrefab("VaultA", root => BuildRoomVaultA(root, spriteLit, spriteUnlit, particlesUnlit, palette));

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var roomsRoot = GameObject.Find("Rooms")
                ?? throw new InvalidOperationException("Missing 'Rooms' root in " + ScenePath);
            var interactionsRoot = GameObject.Find("Interactions")
                ?? throw new InvalidOperationException("Missing 'Interactions' root in " + ScenePath);
            var runController = UnityEngine.Object.FindAnyObjectByType<LevelRunController>(FindObjectsInactive.Include)
                ?? throw new InvalidOperationException("Missing LevelRunController in " + ScenePath);
            var playerCtrl = UnityEngine.Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include)
                ?? throw new InvalidOperationException("Missing PlayerController in " + ScenePath);
            var playerHealth = playerCtrl.GetComponent<Health>()
                ?? throw new InvalidOperationException("Missing Player Health in " + ScenePath);
            var playerCol = playerCtrl.GetComponent<BoxCollider2D>()
                ?? throw new InvalidOperationException("Missing Player BoxCollider2D in " + ScenePath);
            var inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath)
                ?? throw new InvalidOperationException("Missing InputActionAsset: " + InputActionsPath);
            var camFollow = UnityEngine.Object.FindAnyObjectByType<CameraFollow2D>(FindObjectsInactive.Include)
                ?? throw new InvalidOperationException("Missing CameraFollow2D in " + ScenePath);
            var playerHudGo = GameObject.Find("PlayerHUD")
                ?? throw new InvalidOperationException("Missing PlayerHUD in " + ScenePath);

            DestroyExistingChild(roomsRoot.transform, "Room_VaultA");
            DestroyExistingSceneRoot(scene, "VaultA_ScreenFadeOverlay");
            string[] vaultInteractionNames =
            {
                "VaultA_ChamberAudio",
                "VaultA_IntroAudio",
                "VaultA_SfxAudio",
                "VaultA_UiAudio",
                "I24_VaultA_Inscription",
                "VaultA_FramingSequence",
                "I22_VaultA_Entry",
                "I23_VaultA_Exit",
                "I22_WallA_Masonry",
            };
            foreach (string childName in vaultInteractionNames)
                DestroyExistingChild(interactionsRoot.transform, childName);

            BuildVaultAInScene(
                roomsRoot,
                interactionsRoot,
                runController,
                playerCtrl,
                playerHealth,
                playerCol,
                inputActions,
                camFollow,
                playerHudGo,
                spriteLit,
                spriteUnlit,
                particlesUnlit);

            CalibrateVaultAScrollPresentation();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Failed to save scene: " + ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NhaGiamGiengChuongBuilder] RebuildVaultAPolish completed cleanly.");
        }

        private static void CalibrateVaultAScrollPresentation()
        {
            int groundLayerId = SortingLayerSetup.GetSortingLayerId("Ground");
            foreach (string scrollName in new[] { "I20_Scroll_VaultA1", "I21_Scroll_VaultA2" })
            {
                var scrollGo = GameObject.Find(scrollName);
                if (scrollGo == null)
                    continue;

                var pickup = scrollGo.GetComponent<PowerScrollPickup>();
                if (pickup != null)
                {
                    var so = new SerializedObject(pickup);
                    var glowGo = so.FindProperty("_glow")?.objectReferenceValue as GameObject;
                    if (glowGo != null && glowGo.TryGetComponent<Light2D>(out var glowLight))
                    {
                        glowLight.intensity = Mathf.Min(glowLight.intensity, 0.58f);
                        glowLight.pointLightOuterRadius = Mathf.Min(glowLight.pointLightOuterRadius, 3.2f);
                        EditorUtility.SetDirty(glowLight);
                    }
                }

                foreach (var sr in scrollGo.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (sr == null || !sr.gameObject.name.StartsWith("ScrollAura_R5_", StringComparison.Ordinal))
                        continue;
                    sr.sortingLayerID = groundLayerId;
                    sr.sortingOrder = -1;
                    sr.transform.localScale = new Vector3(0.32f, 0.32f, 1f);
                    sr.color = new Color(1.00f, 0.86f, 0.54f, 0.36f);
                    EditorUtility.SetDirty(sr);
                }
            }
        }

        private static void DestroyExistingChild(Transform parent, string childName)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child.name == childName)
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
        }

        private static void DestroyExistingSceneRoot(UnityEngine.SceneManagement.Scene scene, string rootName)
        {
            foreach (GameObject rootGo in scene.GetRootGameObjects())
            {
                if (rootGo.name == rootName)
                    UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        private static void ConfigureVaultASpriteImporters()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Monumental centerpiece tapestry (1082x1454 @ 135 PPU = 8.01u x 10.77u) — Bilinear + BC7 (CompressedHQ)
            ConfigureSingleSpriteImporter($"{VaultASpriteFolder}/WallTapestry_04.png", 135f, FilterMode.Bilinear, 2048, null, TextureImporterCompression.CompressedHQ);

            // Unified 24-PPU Point pixel-art sprites matching native Dead Cells Prison masonry 1:1
            foreach (var item in VaultAPixelSpriteSpecs)
            {
                Vector4? border = item.fileName == "VaultA_UiFrame9Slice.png"
                    ? new Vector4(14f, 14f, 14f, 14f)
                    : (Vector4?)null;
                ConfigureSingleSpriteImporter($"{VaultASpriteFolder}/{item.fileName}", 24f, FilterMode.Point, item.maxSize, border);
            }

            // Generate & bind crisp FilterMode.Point URP 2D _NormalMap secondary textures on all 12 lit/stained-glass VaultA sprites
            foreach (string fileName in VaultANormalSpriteNames)
                PrisonNormalMapGenerator.GenerateAndBindNormalForSprite($"{VaultASpriteFolder}/{fileName}");

            ConfigureVaultAAudioImporters();
        }

        private static void ConfigureVaultAAudioImporters()
        {
            // Default CompressedInMemory (WebGL-safe even without WebGL PlaybackEngine module) + Standalone Streaming override + loadInBackground.
            ConfigureSingleAudioImporter(VaultAMusicIntroPath, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.85f, forceToMono: false, loadInBackground: true, preloadAudioData: true, addWebGlCompressedOverride: true, addStandaloneStreamingOverride: true);
            ConfigureSingleAudioImporter(VaultAMusicLoopPath, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.85f, forceToMono: false, loadInBackground: true, preloadAudioData: true, addWebGlCompressedOverride: true, addStandaloneStreamingOverride: true);
            ConfigureSingleAudioImporter(VaultAAmbienceCathedralPath, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.80f, forceToMono: false, loadInBackground: true, preloadAudioData: true, addWebGlCompressedOverride: true, addStandaloneStreamingOverride: true);
            ConfigureSingleAudioImporter(VaultAAmbienceCandlePath, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.80f, forceToMono: true, loadInBackground: false, preloadAudioData: true, addWebGlCompressedOverride: false);
            ConfigureSingleAudioImporter(VaultASfxSecretRevealPath, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.PCM, 1.0f, forceToMono: false, loadInBackground: false, preloadAudioData: true, addWebGlCompressedOverride: false);
            ConfigureSingleAudioImporter(VaultASfxPassageEnterPath, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.PCM, 1.0f, forceToMono: false, loadInBackground: false, preloadAudioData: true, addWebGlCompressedOverride: false);
            ConfigureSingleAudioImporter(VaultASfxPassageExitPath, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.PCM, 1.0f, forceToMono: false, loadInBackground: false, preloadAudioData: true, addWebGlCompressedOverride: false);
            ConfigureSingleAudioImporter(VaultASfxInscriptionOpenPath, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.PCM, 1.0f, forceToMono: false, loadInBackground: false, preloadAudioData: true, addWebGlCompressedOverride: false);
            ConfigureSingleAudioImporter(VaultASfxInscriptionClosePath, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.PCM, 1.0f, forceToMono: false, loadInBackground: false, preloadAudioData: true, addWebGlCompressedOverride: false);
            // Keep RoomAmbient_VaultA.wav aligned with Wave B policy (Standalone Streaming, WebGL/default CompressedInMemory, loadInBackground=true).
            ConfigureSingleAudioImporter(VaultAAudioPath, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.70f, forceToMono: false, loadInBackground: true, preloadAudioData: true, addWebGlCompressedOverride: true, addStandaloneStreamingOverride: true);
        }

        private static void ConfigureSingleAudioImporter(
            string assetPath,
            AudioClipLoadType loadType,
            AudioCompressionFormat compressionFormat,
            float quality,
            bool forceToMono,
            bool loadInBackground = false,
            bool preloadAudioData = true,
            bool addWebGlCompressedOverride = false,
            bool addStandaloneStreamingOverride = false)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
                throw new InvalidOperationException($"Missing VaultA audio asset at: {assetPath}");

            bool dirty = false;
            if (importer.forceToMono != forceToMono)
            {
                importer.forceToMono = forceToMono;
                dirty = true;
            }
            if (importer.loadInBackground != loadInBackground)
            {
                importer.loadInBackground = loadInBackground;
                dirty = true;
            }
            var settings = importer.defaultSampleSettings;
            if (settings.loadType != loadType)
            {
                settings.loadType = loadType;
                dirty = true;
            }
            if (settings.compressionFormat != compressionFormat)
            {
                settings.compressionFormat = compressionFormat;
                dirty = true;
            }
            if (compressionFormat == AudioCompressionFormat.Vorbis && Mathf.Abs(settings.quality - quality) > 0.01f)
            {
                settings.quality = quality;
                dirty = true;
            }
            if (settings.preloadAudioData != preloadAudioData)
            {
                settings.preloadAudioData = preloadAudioData;
                dirty = true;
            }
            if (dirty)
                importer.defaultSampleSettings = settings;

            if (addStandaloneStreamingOverride)
            {
                var standalone = new AudioImporterSampleSettings
                {
                    loadType = AudioClipLoadType.Streaming,
                    compressionFormat = AudioCompressionFormat.Vorbis,
                    quality = quality,
                    sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                    preloadAudioData = preloadAudioData,
                };
                if (!importer.ContainsSampleSettingsOverride("Standalone") ||
                    importer.GetOverrideSampleSettings("Standalone").loadType != standalone.loadType ||
                    importer.GetOverrideSampleSettings("Standalone").preloadAudioData != standalone.preloadAudioData)
                {
                    importer.SetOverrideSampleSettings("Standalone", standalone);
                    dirty = true;
                }
            }

            if (addWebGlCompressedOverride)
            {
                var webgl = new AudioImporterSampleSettings
                {
                    loadType = AudioClipLoadType.CompressedInMemory,
                    compressionFormat = AudioCompressionFormat.Vorbis,
                    quality = quality,
                    sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                    preloadAudioData = preloadAudioData,
                };
                if (!importer.ContainsSampleSettingsOverride("WebGL") ||
                    importer.GetOverrideSampleSettings("WebGL").loadType != webgl.loadType ||
                    importer.GetOverrideSampleSettings("WebGL").preloadAudioData != webgl.preloadAudioData)
                {
                    importer.SetOverrideSampleSettings("WebGL", webgl);
                    dirty = true;
                }
            }

            if (dirty)
                importer.SaveAndReimport();
        }

        private static AudioClip LoadVaultAAudioClip(string assetPath)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            if (clip == null)
                throw new InvalidOperationException($"Missing VaultA AudioClip at: {assetPath}");
            return clip;
        }

        private static void ConfigureSingleSpriteImporter(
            string assetPath,
            float ppu,
            FilterMode filterMode = FilterMode.Point,
            int maxTextureSize = 2048,
            Vector4? spriteBorder = null,
            TextureImporterCompression compression = TextureImporterCompression.Uncompressed)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException($"Missing texture asset for VaultA: {assetPath}");

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                dirty = true;
            }
            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                dirty = true;
            }
            if (Mathf.Abs(importer.spritePixelsPerUnit - ppu) > 0.01f)
            {
                importer.spritePixelsPerUnit = ppu;
                dirty = true;
            }
            if (importer.filterMode != filterMode)
            {
                importer.filterMode = filterMode;
                dirty = true;
            }
            if (importer.maxTextureSize != maxTextureSize)
            {
                importer.maxTextureSize = maxTextureSize;
                dirty = true;
            }
            if (importer.textureCompression != compression)
            {
                importer.textureCompression = compression;
                dirty = true;
            }
            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                dirty = true;
            }
            if (spriteBorder.HasValue && (importer.spriteBorder - spriteBorder.Value).sqrMagnitude > 0.01f)
            {
                importer.spriteBorder = spriteBorder.Value;
                dirty = true;
            }
            if (dirty)
                importer.SaveAndReimport();
        }

        private static Sprite LoadVaultASprite(string fileName)
        {
            string path = $"{VaultASpriteFolder}/{fileName}";
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sp == null)
                throw new InvalidOperationException($"Missing VaultA sprite at: {path}");
            return sp;
        }

        private static void BuildRoomVaultA(GameObject root, Material mat, Material unlitMat, Material particlesUnlit, PrisonPalette pal)
        {
            var colRoot = CreateChild(root, "Collision");
            var artRoot = CreateChild(root, "Art");

            // Sealed sunlit royal sanctuary: X=[176..204] (28u), Y=[29..49] (20u), strictly inside A06 envelope
            AddSolidBox(colRoot, "Floor_VaultA", 176f, 204f, 28f, 29f);
            AddSolidBox(colRoot, "Ceiling_VaultA", 175.5f, 204.5f, 49f, 49.5f);
            AddSolidBox(colRoot, "Wall_VaultA_West", 175.5f, 176f, 28f, 49f);
            AddSolidBox(colRoot, "Wall_VaultA_East", 204f, 204.5f, 28f, 49f);

            // Dedicated VaultVisualGrid (distinct names from VisualGrid/TM_Background/TM_SolidVisual to preserve A08/A10/A20 == 9 counts)
            var gridGo = CreateChild(artRoot, "VaultVisualGrid");
            var grid = gridGo.AddComponent<Grid>();
            grid.cellSize = new Vector3(1f, 1f, 0f);

            int bgLayerId = SortingLayerSetup.GetSortingLayerId("Background");
            int groundLayerId = SortingLayerSetup.GetSortingLayerId("Ground");
            int vfxLayerId = SortingLayerSetup.GetSortingLayerId("VFX");

            var vaultMats = EnsureVaultASanctuaryMaterials();

            var cathedralBackTint = new Color(0.55f, 0.52f, 0.50f, 1f);
            var cathedralLimestoneSolid = new Color(1.00f, 0.92f, 0.80f, 1f);
            var bgTm = CreateVisualTilemap(gridGo, "TM_VaultBack", mat, bgLayerId, -20, cathedralBackTint);
            // Strictly behind VaultA_CathedralBackdrop (-19) and cleared so zero random Prison moss blobs float over the cathedral!
            var decalTm = CreateVisualTilemap(gridGo, "TM_VaultDecals", mat, bgLayerId, -21, cathedralBackTint);
            var solidTm = CreateVisualTilemap(gridGo, "TM_VaultSolid", mat, groundLayerId, -5, cathedralLimestoneSolid);
            var rimTm = CreateVisualTilemap(gridGo, "TM_VaultRim", mat, groundLayerId, -3, cathedralLimestoneSolid);

            PaintPrisonBackWall(bgTm, decalTm, pal, 176f, 204f, 29f, 49f);
            decalTm.ClearAllTiles();
            PaintPrisonSolidFloor(solidTm, rimTm, pal, 176f, 204f, 28f, 29f);
            PaintPrisonCeiling(solidTm, rimTm, pal, 176f, 204f, 49f, 49.5f);
            PaintPrisonOuterWall(solidTm, pal, 175.5f, 176f, 28f, 49.5f);
            PaintPrisonOuterWall(solidTm, pal, 204f, 204.5f, 28f, 49.5f);
            PaintVisualDirtSkirt(solidTm, pal, 172, 208, 25, 28);
            PaintVisualDirtSkirt(solidTm, pal, 172, 208, 49, 52);
            PaintVisualDirtSkirt(solidTm, pal, 172, 176, 28, 50);
            PaintVisualDirtSkirt(solidTm, pal, 204, 208, 28, 50);

            // 1. Calm Monumental 24-PPU Gothic Cathedral Backdrop (normal-mapped stone + glowing sapphire side-bay stained glass!)
            var backdropSprite = LoadVaultASprite("VaultA_CathedralBackdrop.png");
            PlaceVaultASprite(artRoot, "VaultA_CathedralBackdrop", backdropSprite, vaultMats.CathedralBackdrop, bgLayerId, -19, new Vector3(190.0f, VaultAGroundedY(backdropSprite, 29f), 0f), Color.white);

            // 2. High Gothic Jewel-Toned Rose Skylight (lit normal-mapped stone arch + selective HDR sunlit stained glass!)
            PlaceVaultASprite(artRoot, "VaultA_Skylight", LoadVaultASprite("VaultA_SunArchWindow.png"), vaultMats.StainedGlass, bgLayerId, -16, new Vector3(190.0f, 46.0f, 0f), Color.white);

            // 3. Four Towering Floor-to-Ceiling Directional Gothic Piers (warm sunlit rim faces INWARD toward WallTapestry_04!)
            var colSprite = LoadVaultASprite("VaultA_SandstoneColumn.png");
            float colY = VaultAGroundedY(colSprite, 29f);
            PlaceVaultASprite(artRoot, "VaultA_Column_FarWest", colSprite, mat, bgLayerId, -14, new Vector3(176.5f, colY, 0f), new Color(0.86f, 0.88f, 0.94f, 1f));
            PlaceVaultASprite(artRoot, "VaultA_Column_West", colSprite, mat, bgLayerId, -14, new Vector3(182.2f, colY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Column_East", colSprite, mat, bgLayerId, -14, new Vector3(197.8f, colY, 0f), Color.white, new Vector3(-1f, 1f, 1f));
            PlaceVaultASprite(artRoot, "VaultA_Column_FarEast", colSprite, mat, bgLayerId, -14, new Vector3(203.5f, colY, 0f), new Color(0.86f, 0.88f, 0.94f, 1f), new Vector3(-1f, 1f, 1f));

            // 4. Flanking Aged-Burgundy Velvet Royal Banners (living VertexSway2D breeze + normal-mapped drapery!)
            var bannerSprite = LoadVaultASprite("VaultA_RoyalBanner.png");
            PlaceVaultASprite(artRoot, "VaultA_Banner_West", bannerSprite, vaultMats.BannerSway, bgLayerId, -13, new Vector3(184.4f, 41.2f, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Banner_East", bannerSprite, vaultMats.BannerSway, bgLayerId, -13, new Vector3(195.6f, 41.2f, 0f), Color.white);

            // 5. Majestic 2D Side-View Carved Limestone & Burgundy-Velvet Royal Sanctuary Dais centered beneath tapestry
            // Placed at -12 so nave runner carpet (-13) tucks seamlessly behind the dais steps and candelabra tripod feet (-10)!
            var daisSprite = LoadVaultASprite("VaultA_AltarDais.png");
            PlaceVaultASprite(artRoot, "VaultA_AltarDais", daisSprite, mat, bgLayerId, -12, new Vector3(190.0f, VaultAGroundedY(daisSprite, 29f), 0f), Color.white);

            // 6. HERO FULL-RES LOSSLESS ROYAL TAPESTRY (1082x1454 @ 135 PPU = 8.01u x 10.77u, centered at (190.0, 37.6))
            PlaceVaultASprite(artRoot, "WallTapestry_04", LoadVaultASprite("WallTapestry_04.png"), mat, bgLayerId, -12, new Vector3(190.0f, 37.6f, 0f), Color.white);

            // 7. Moody Cascading Cathedral Ivy & Velvet Rose Garlands (living VertexSway2D gentle cathedral draft!)
            var ivySprite = LoadVaultASprite("VaultA_HangingIvy.png");
            float ceilIvyY = VaultACeilingY(ivySprite, 49f);
            PlaceVaultASprite(artRoot, "VaultA_Ivy_TopL", ivySprite, vaultMats.IvySway, bgLayerId, -11, new Vector3(184.8f, 45.95f, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Ivy_TopR", ivySprite, vaultMats.IvySway, bgLayerId, -11, new Vector3(195.2f, 45.95f, 0f), Color.white, new Vector3(-1f, 1f, 1f));
            PlaceVaultASprite(artRoot, "VaultA_Ivy_CeilW", ivySprite, vaultMats.IvySway, bgLayerId, -11, new Vector3(179.5f, ceilIvyY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Ivy_CeilE", ivySprite, vaultMats.IvySway, bgLayerId, -11, new Vector3(200.5f, ceilIvyY, 0f), Color.white, new Vector3(-1f, 1f, 1f));

            // 8. Twin Antique 5-Branch Wrought-Bronze Candelabras + Exact-Aligned HDR Animated Candle Flames!
            var candSprite = LoadVaultASprite("VaultA_Candelabra.png");
            var flameSprite = LoadVaultASprite("VaultA_CandleFlames.png");
            float candY = VaultAGroundedY(candSprite, 29f);
            PlaceVaultASprite(artRoot, "VaultA_Candelabra_W", candSprite, mat, bgLayerId, -10, new Vector3(184.6f, candY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_CandleFlames_W", flameSprite, vaultMats.CandleFlame, bgLayerId, -9, new Vector3(184.6f, candY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Candelabra_E", candSprite, mat, bgLayerId, -10, new Vector3(195.4f, candY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_CandleFlames_E", flameSprite, vaultMats.CandleFlame, bgLayerId, -9, new Vector3(195.4f, candY, 0f), Color.white);

            // 9. Symmetrical Aged Burgundy Velvet & Antique-Gold Nave Runner (Background -13: cleanly behind Dais -12, Candelabras -10 & Plinths -9!)
            var carpetSprite = LoadVaultASprite("VaultA_RoyalCarpet.png");
            float carpetY = VaultAGroundedY(carpetSprite, 29f, sinkUnits: 2f / 24f);
            foreach (float cx in new[] { 180.0f, 183.6f, 196.4f, 200.0f })
                PlaceVaultASprite(artRoot, $"VaultA_Carpet_{cx:F1}", carpetSprite, mat, bgLayerId, -13, new Vector3(cx, carpetY, 0f), Color.white);

            // 10. Moody Sanctuary Moss, Ferns & Fallen Rose Petals grounded flush along nave floor
            var mossSprite = LoadVaultASprite("VaultA_MossFlowers.png");
            float mossY = VaultAGroundedY(mossSprite, 29f);
            foreach (float mx in new[] { 179.6f, 183.4f, 196.6f, 200.9f })
                PlaceVaultASprite(artRoot, $"VaultA_Flora_{mx:F1}", mossSprite, mat, groundLayerId, -1, new Vector3(mx, mossY, 0f), Color.white);

            // 11. Carved Gothic Reliquary Stone Plinths with Burgundy Velvet Cushions beneath the 2 bonus scrolls
            var plinthSprite = LoadVaultASprite("VaultA_StonePlinth.png");
            float plinthY = VaultAGroundedY(plinthSprite, 29f);
            PlaceVaultASprite(artRoot, "VaultA_Plinth_1", plinthSprite, mat, bgLayerId, -9, new Vector3(199.6f, plinthY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Plinth_2", plinthSprite, mat, bgLayerId, -9, new Vector3(202.3f, plinthY, 0f), Color.white);

            // 12. Return Fissure Visual inside VaultA west wall (x=178.2, grounded flush at y=29)
            var returnFissureSprite = LoadVaultASprite("VaultA_DarkFissure.png");
            PlaceVaultASprite(artRoot, "VaultA_ReturnFissure", returnFissureSprite, mat, bgLayerId, -9, new Vector3(178.2f, VaultAGroundedY(returnFissureSprite, 29f), 0f), Color.white);

            // 13. Additive Animated Volumetric Cathedral Sunbeam Shafts (rounded-box portrait clearance keeps WallTapestry_04 crystal sharp!)
            var sunbeamSprite = LoadVaultASprite("VaultA_SunbeamShaft.png");
            PlaceVaultASprite(artRoot, "VaultA_GodrayMain", sunbeamSprite, vaultMats.GodRay, vfxLayerId, 1, new Vector3(188.6f, 39.2f, 0f), new Color(1f, 0.94f, 0.76f, 0.90f));
            PlaceVaultASprite(artRoot, "VaultA_GodrayAccent", sunbeamSprite, vaultMats.GodRay, vfxLayerId, 1, new Vector3(191.6f, 39.2f, 0f), new Color(1f, 0.90f, 0.70f, 0.68f), new Vector3(-1f, 1f, 1f));

            // 13b. Whisper-Soft Drifting Floor Mist on Background/-8 (strictly BEHIND Actors so player silhouette & altar steps stay crisp!)
            if (pal.WhitePixel != null)
            {
                PlaceVaultASlicedMist(artRoot, "VaultA_SanctuaryMist", pal.WhitePixel, vaultMats.SanctuaryMist, bgLayerId, -8, new Vector3(190.0f, 29.95f, 0f), new Vector2(26.0f, 1.9f), Color.white);
                PlaceVaultASlicedMist(artRoot, "VaultA_ReturnMistSpill", pal.WhitePixel, vaultMats.PrisonMistSpill, bgLayerId, -8, new Vector3(178.4f, 30.05f, 0f), new Vector2(5.8f, 2.1f), Color.white);
            }

            // 14. Sculpted 9-Light Theatrical Sanctuary Rig (Warm Celestial/Candle Key vs Cool Twilight Wing Fill, all volumeIntensity <= 0.08f for A12!)
            // Calibrated specifically for DeadCells_PostProcessProfile (postExposure=+0.55, ACES, Bloom=1.05) + normal maps.
            AddVaultAPointLight(artRoot, "VaultA_SkylightSunKey", new Vector3(190.0f, 45.2f, 0f), new Color(1.00f, 0.89f, 0.69f, 1f), 0.86f, 2.0f, 14.5f, 0.55f, flicker: false, seed: 0f, enableVolumetric: true, volumeIntensity: 0.08f);
            AddVaultAPointLight(artRoot, "VaultA_TapestrySpotlight", new Vector3(190.0f, 37.8f, 0f), new Color(1.00f, 0.96f, 0.89f, 1f), 0.90f, 3.2f, 7.2f, 0.64f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_DaisSunPool", new Vector3(190.0f, 31.0f, 0f), new Color(1.00f, 0.87f, 0.64f, 1f), 0.78f, 2.4f, 9.0f, 0.55f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_CandleLight_W", new Vector3(184.6f, 33.4f, 0f), new Color(1.00f, 0.66f, 0.27f, 1f), 0.84f, 0.6f, 6.2f, 0.62f, flicker: true, seed: 1.7f, enableVolumetric: true, volumeIntensity: 0.07f);
            AddVaultAPointLight(artRoot, "VaultA_CandleLight_E", new Vector3(195.4f, 33.4f, 0f), new Color(1.00f, 0.66f, 0.27f, 1f), 0.84f, 0.6f, 6.2f, 0.62f, flicker: true, seed: 4.3f, enableVolumetric: true, volumeIntensity: 0.07f);
            AddVaultAPointLight(artRoot, "VaultA_WingTwilight_W", new Vector3(179.4f, 41.0f, 0f), new Color(0.32f, 0.52f, 0.72f, 1f), 0.58f, 2.2f, 11.5f, 0.50f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_WingTwilight_E", new Vector3(200.6f, 41.0f, 0f), new Color(0.32f, 0.52f, 0.72f, 1f), 0.58f, 2.2f, 11.5f, 0.50f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_ReturnFissureSpill", new Vector3(178.2f, 30.65f, 0f), new Color(0.32f, 0.72f, 0.80f, 1f), 1.24f, 1.2f, 6.2f, 0.56f, flicker: false, seed: 0f, enableVolumetric: true, volumeIntensity: 0.08f);
            AddVaultAPointLight(artRoot, "VaultA_RelicAlcoveGlow", new Vector3(201.0f, 30.2f, 0f), new Color(0.92f, 0.74f, 0.45f, 1f), 0.36f, 0.7f, 4.8f, 0.60f, flicker: false, seed: 0f);

            // 15. Living Atmospheric Golden Sunbeam Dust Motes, Tumbling Sanctuary Rose Petals, Rising Candle Sparks & Cold Return-Breach Mist Motes
            CreateVaultAAmbientParticles(artRoot, "VaultA_SunMotes", particlesUnlit, vfxLayerId, new Vector3(190.0f, 39.5f, 0f), new Vector3(15f, 13f, 0.1f), new Color(1.00f, 0.91f, 0.68f, 0.72f), 0.072f, 20f, rising: false, tumbling: false);
            CreateVaultAAmbientParticles(artRoot, "VaultA_Petals", particlesUnlit, vfxLayerId, new Vector3(190.0f, 45.4f, 0f), new Vector3(18f, 3.2f, 0.1f), new Color(0.76f, 0.22f, 0.28f, 0.82f), 0.115f, 5.5f, rising: false, tumbling: true);
            CreateVaultAAmbientParticles(artRoot, "VaultA_CandleEmbers_W", particlesUnlit, vfxLayerId, new Vector3(184.6f, 33.7f, 0f), new Vector3(1.8f, 0.4f, 0.1f), new Color(1.00f, 0.76f, 0.34f, 0.86f), 0.052f, 6.0f, rising: true, tumbling: false);
            CreateVaultAAmbientParticles(artRoot, "VaultA_CandleEmbers_E", particlesUnlit, vfxLayerId, new Vector3(195.4f, 33.7f, 0f), new Vector3(1.8f, 0.4f, 0.1f), new Color(1.00f, 0.76f, 0.34f, 0.86f), 0.052f, 6.0f, rising: true, tumbling: false);
            CreateVaultAAmbientParticles(artRoot, "VaultA_ReturnFissureMotes", particlesUnlit, vfxLayerId, new Vector3(178.2f, 30.4f, 0f), new Vector3(1.4f, 1.8f, 0.1f), new Color(0.45f, 0.84f, 0.90f, 0.74f), 0.052f, 4.5f, rising: true, tumbling: false);

            // 16. Diegetic Sanctuary Room-Tone Ambience & Twin 3D Spatial Candelabra Crackle (auto-toggles with Room_VaultA!)
            var ambGo = CreateChild(artRoot, "VaultA_CathedralAmbience");
            ambGo.transform.position = new Vector3(190.0f, 35.0f, 0f);
            var ambSrc = ambGo.AddComponent<AudioSource>();
            ambSrc.clip = LoadVaultAAudioClip(VaultAAmbienceCathedralPath);
            ambSrc.playOnAwake = true;
            ambSrc.loop = true;
            ambSrc.spatialBlend = 0f;
            ambSrc.volume = 0.20f;
            ambSrc.priority = 200;

            var candleClip = LoadVaultAAudioClip(VaultAAmbienceCandlePath);
            AddVaultASpatialCandleAudio(artRoot, "VaultA_CandleAudio_W", candleClip, new Vector3(184.6f, 33.2f, 0f), 0.98f);
            AddVaultASpatialCandleAudio(artRoot, "VaultA_CandleAudio_E", candleClip, new Vector3(195.4f, 33.2f, 0f), 1.03f);
        }

        private static void AddVaultASpatialCandleAudio(GameObject parent, string name, AudioClip clip, Vector3 pos, float pitch)
        {
            var go = CreateChild(parent, name);
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.playOnAwake = true;
            src.loop = true;
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 0.9f;
            src.maxDistance = 5.8f;
            src.volume = 0.24f;
            src.pitch = pitch;
            src.priority = 210;
        }

        private static void BuildVaultAInScene(
            GameObject roomsRoot,
            GameObject interactionsRoot,
            LevelRunController runController,
            PlayerController playerCtrl,
            Health playerHealth,
            BoxCollider2D playerCol,
            InputActionAsset inputActions,
            CameraFollow2D camFollow,
            GameObject playerHudGo,
            Material spriteLit,
            Material spriteUnlit,
            Material particlesUnlit)
        {
            // 1. Instantiate Room_VaultA prefab under Rooms and keep inactive at rest (zero A06/GPU cost until entered)
            var vaultPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{RoomsFolder}/VaultA.prefab");
            if (vaultPrefab == null)
                throw new InvalidOperationException($"Missing VaultA prefab at {RoomsFolder}/VaultA.prefab");
            var vaultRoomGo = (GameObject)PrefabUtility.InstantiatePrefab(vaultPrefab, roomsRoot.transform);
            vaultRoomGo.name = "Room_VaultA";
            vaultRoomGo.transform.position = Vector3.zero;
            vaultRoomGo.SetActive(false);

            var parallaxRoot = GameObject.Find("Prison_Parallax_R5");

            // 2. Full-screen ScreenFadeOverlay + Letterbox Canvas (sortingOrder 85, strictly below PauseMenu 90)
            var fader = CreateVaultAScreenFadeOverlay();

            // 3. Dedicated 2-Stage Sanctuary Music Sources (DSP-chained Intro Reveal -> Seamless 70s Loop) + Interactive SFX Source
            var chamberAudioGo = CreateChild(interactionsRoot, "VaultA_ChamberAudio");
            var chamberAudio = chamberAudioGo.AddComponent<AudioSource>();
            chamberAudio.playOnAwake = false;
            chamberAudio.loop = true;
            chamberAudio.spatialBlend = 0f;
            chamberAudio.volume = 0f;
            chamberAudio.priority = 128;
            chamberAudio.clip = LoadVaultAAudioClip(VaultAMusicLoopPath);

            var introAudioGo = CreateChild(interactionsRoot, "VaultA_IntroAudio");
            var introAudio = introAudioGo.AddComponent<AudioSource>();
            introAudio.playOnAwake = false;
            introAudio.loop = false;
            introAudio.spatialBlend = 0f;
            introAudio.volume = 0f;
            introAudio.priority = 128;
            introAudio.clip = LoadVaultAAudioClip(VaultAMusicIntroPath);

            var sfxAudioGo = CreateChild(interactionsRoot, "VaultA_SfxAudio");
            var sfxAudio = sfxAudioGo.AddComponent<AudioSource>();
            sfxAudio.playOnAwake = false;
            sfxAudio.loop = false;
            sfxAudio.spatialBlend = 0f;
            sfxAudio.volume = 1f;
            sfxAudio.priority = 64;

            var uiAudioGo = CreateChild(interactionsRoot, "VaultA_UiAudio");
            var uiAudio = uiAudioGo.AddComponent<AudioSource>();
            uiAudio.playOnAwake = false;
            uiAudio.loop = false;
            uiAudio.spatialBlend = 0f;
            uiAudio.volume = 1f;
            uiAudio.priority = 64;

            // 4. I24_VaultA_Inscription (under tapestry center, unlocked only after framing sequence)
            var inscription = CreateVaultAInscription(interactionsRoot, runController, playerCtrl, playerHealth, playerCol, inputActions, uiAudio);

            // 5. VaultA_FramingSequence (one-shot trigger at x=183.5 -> slow walk to 188.8 + camera pan/zoom to (190.0, 37.6))
            var gameplayCanvas = playerHudGo.GetComponent<Canvas>() ?? playerHudGo.GetComponentInChildren<Canvas>(true);
            var scrollPres = UnityEngine.Object.FindAnyObjectByType<ScrollPickupPresentation>(FindObjectsInactive.Include);
            GameObject statsStrip = scrollPres != null
                ? new SerializedObject(scrollPres).FindProperty("_statsStrip")?.objectReferenceValue as GameObject
                : null;
            var framingSeq = CreateVaultAFramingSequence(
                interactionsRoot, runController, playerCtrl, playerHealth, playerCol, camFollow, fader, chamberAudio, introAudio, gameplayCanvas, statsStrip, inscription);

            // 6. Entry & Exit PassageTransitions
            var entryPassage = CreateVaultAPassage(
                interactionsRoot,
                "I22_VaultA_Entry",
                new Vector2(0.75f, 0f),
                new Vector2(1.8f, 2.4f),
                "E",
                "Vào",
                184f,
                runController,
                playerCtrl,
                playerHealth,
                playerCol,
                inputActions,
                fader,
                camFollow,
                destination: new Vector2(180f, 29f),
                arrivalFacing: 1,
                targetBounds: VaultABounds,
                isEnteringChamber: true,
                chamberRoot: vaultRoomGo,
                dungeonParallaxRoot: parallaxRoot,
                chamberAudio: chamberAudio,
                framingSequence: framingSeq,
                startsUnlocked: false,
                sfxSource: sfxAudio,
                transitionSfx: LoadVaultAAudioClip(VaultASfxPassageEnterPath));

            CreateVaultAPassage(
                interactionsRoot,
                "I23_VaultA_Exit",
                new Vector2(178.5f, 29f),
                new Vector2(2.2f, 2.4f),
                "E",
                "Quay lại",
                238f,
                runController,
                playerCtrl,
                playerHealth,
                playerCol,
                inputActions,
                fader,
                camFollow,
                destination: new Vector2(1.2f, 0f),
                arrivalFacing: 1,
                targetBounds: MainMapBounds,
                isEnteringChamber: false,
                chamberRoot: vaultRoomGo,
                dungeonParallaxRoot: parallaxRoot,
                chamberAudio: chamberAudio,
                framingSequence: framingSeq,
                startsUnlocked: true,
                promptLocalY: 2.85f,
                sfxSource: sfxAudio,
                transitionSfx: LoadVaultAAudioClip(VaultASfxPassageExitPath));

            // 7. I22_WallA_Masonry on Room A West Wall (x=0, behind spawn & Art_A_Bed)
            CreateRoomACrackedMasonry(interactionsRoot, entryPassage, spriteLit, particlesUnlit, sfxAudio);
        }

        private static ScreenFadeOverlay CreateVaultAScreenFadeOverlay()
        {
            var root = new GameObject("VaultA_ScreenFadeOverlay");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 85;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var fadeGo = new GameObject("FadeCurtain", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            fadeGo.transform.SetParent(root.transform, false);
            var fadeRect = fadeGo.GetComponent<RectTransform>();
            fadeRect.anchorMin = Vector2.zero;
            fadeRect.anchorMax = Vector2.one;
            fadeRect.offsetMin = Vector2.zero;
            fadeRect.offsetMax = Vector2.zero;
            var fadeImg = fadeGo.GetComponent<Image>();
            fadeImg.color = Color.black;
            fadeImg.raycastTarget = false;
            var fadeGroup = fadeGo.GetComponent<CanvasGroup>();
            fadeGroup.alpha = 0f;
            fadeGroup.blocksRaycasts = false;

            RectTransform CreateBar(string name, bool top)
            {
                var barGo = new GameObject(name, typeof(RectTransform), typeof(Image));
                barGo.transform.SetParent(root.transform, false);
                var rect = barGo.GetComponent<RectTransform>();
                rect.anchorMin = top ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
                rect.anchorMax = top ? new Vector2(1f, 1f) : new Vector2(1f, 0f);
                rect.pivot = top ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(0f, 0f);
                var img = barGo.GetComponent<Image>();
                img.color = VaultAUiLetterbox;
                img.raycastTarget = false;

                var hairlineGo = new GameObject("GoldHairline", typeof(RectTransform), typeof(Image));
                hairlineGo.transform.SetParent(barGo.transform, false);
                var hairRect = hairlineGo.GetComponent<RectTransform>();
                hairRect.anchorMin = top ? new Vector2(0f, 0f) : new Vector2(0f, 1f);
                hairRect.anchorMax = top ? new Vector2(1f, 0f) : new Vector2(1f, 1f);
                hairRect.pivot = top ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 1f);
                hairRect.anchoredPosition = Vector2.zero;
                hairRect.sizeDelta = new Vector2(0f, 2f);
                var hairImg = hairlineGo.GetComponent<Image>();
                hairImg.color = VaultAUiLetterboxHairline;
                hairImg.raycastTarget = false;

                barGo.SetActive(false);
                return rect;
            }

            var topBar = CreateBar("LetterboxTop", true);
            var bottomBar = CreateBar("LetterboxBottom", false);

            var overlay = root.AddComponent<ScreenFadeOverlay>();
            var so = new SerializedObject(overlay);
            so.FindProperty("_fadeGroup").objectReferenceValue = fadeGroup;
            so.FindProperty("_topBar").objectReferenceValue = topBar;
            so.FindProperty("_bottomBar").objectReferenceValue = bottomBar;
            so.FindProperty("_barMaxHeight").floatValue = 96f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return overlay;
        }

        private static WallInscription CreateVaultAInscription(
            GameObject parent,
            LevelRunController run,
            PlayerController player,
            Health playerHealth,
            BoxCollider2D playerCol,
            InputActionAsset inputActions,
            AudioSource uiAudioSource)
        {
            var root = CreateChild(parent, "I24_VaultA_Inscription");
            root.transform.position = new Vector3(190.0f, 29f, 0f);

            var trigger = root.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 1.2f);
            trigger.size = new Vector2(3.5f, 2.4f);

            var promptGo = CreateChild(root, "PromptIndicator");
            var promptGroup = BuildVaultAPromptBadge(promptGo, "E", "Quan sát", 246f);
            SetVaultAWorldCanvasLocalOffset(promptGo, new Vector3(0f, 2.35f, 0f));
            promptGo.SetActive(false);

            var bannerGo = CreateChild(root, "InscriptionBanner");
            var bannerGroup = BuildVaultAInscriptionBanner(bannerGo, VaultAInscriptionTitle, VaultAInscriptionBody, out Text titleText, out Text bodyText);
            SetVaultAWorldCanvasLocalOffset(bannerGo, new Vector3(0f, 1.85f, 0f));
            bannerGo.SetActive(false);

            var ins = root.AddComponent<WallInscription>();
            var so = new SerializedObject(ins);
            so.FindProperty("_title").stringValue = VaultAInscriptionTitle;
            so.FindProperty("_body").stringValue = VaultAInscriptionBody;
            so.FindProperty("_startsUnlocked").boolValue = false;
            so.FindProperty("_run").objectReferenceValue = run;
            so.FindProperty("_player").objectReferenceValue = player;
            so.FindProperty("_playerHealth").objectReferenceValue = playerHealth;
            so.FindProperty("_playerCollider").objectReferenceValue = playerCol;
            so.FindProperty("_triggerZone").objectReferenceValue = trigger;
            so.FindProperty("_inputActions").objectReferenceValue = inputActions;
            so.FindProperty("_promptIndicator").objectReferenceValue = promptGo;
            so.FindProperty("_promptCanvasGroup").objectReferenceValue = promptGroup;
            so.FindProperty("_bannerRoot").objectReferenceValue = bannerGo;
            so.FindProperty("_bannerCanvasGroup").objectReferenceValue = bannerGroup;
            so.FindProperty("_titleText").objectReferenceValue = titleText;
            so.FindProperty("_bannerText").objectReferenceValue = bodyText;
            so.FindProperty("_uiAudioSource").objectReferenceValue = uiAudioSource;
            so.FindProperty("_openSfx").objectReferenceValue = LoadVaultAAudioClip(VaultASfxInscriptionOpenPath);
            so.FindProperty("_closeSfx").objectReferenceValue = LoadVaultAAudioClip(VaultASfxInscriptionClosePath);
            so.FindProperty("_uiSfxVolume").floatValue = 0.50f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return ins;
        }

        private static ChamberFramingSequence CreateVaultAFramingSequence(
            GameObject parent,
            LevelRunController run,
            PlayerController player,
            Health playerHealth,
            BoxCollider2D playerCol,
            CameraFollow2D camFollow,
            ScreenFadeOverlay fader,
            AudioSource chamberAudio,
            AudioSource introAudio,
            Canvas gameplayHud,
            GameObject statsStrip,
            WallInscription inscription)
        {
            var root = CreateChild(parent, "VaultA_FramingSequence");
            root.transform.position = new Vector3(183.85f, 29f, 0f);

            var trigger = root.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 9.75f);
            trigger.size = new Vector2(1.3f, 19.5f);

            var seq = root.AddComponent<ChamberFramingSequence>();
            var so = new SerializedObject(seq);
            so.FindProperty("_run").objectReferenceValue = run;
            so.FindProperty("_player").objectReferenceValue = player;
            so.FindProperty("_playerHealth").objectReferenceValue = playerHealth;
            so.FindProperty("_playerCollider").objectReferenceValue = playerCol;
            so.FindProperty("_triggerZone").objectReferenceValue = trigger;
            so.FindProperty("_cameraFollow").objectReferenceValue = camFollow;
            so.FindProperty("_fader").objectReferenceValue = fader;
            so.FindProperty("_chamberAudio").objectReferenceValue = chamberAudio;
            so.FindProperty("_introAudio").objectReferenceValue = introAudio;
            so.FindProperty("_targetAudioVolume").floatValue = 0.34f;
            so.FindProperty("_audioFadeInDuration").floatValue = 0.75f;
            so.FindProperty("_gameplayHud").objectReferenceValue = gameplayHud;
            so.FindProperty("_statsStrip").objectReferenceValue = statsStrip;
            so.FindProperty("_inscription").objectReferenceValue = inscription;
            so.FindProperty("_walkTargetX").floatValue = 188.8f;
            so.FindProperty("_walkSpeedMultiplier").floatValue = 0.38f;
            so.FindProperty("_cameraFocusPoint").vector2Value = new Vector2(190.0f, 37.6f);
            so.FindProperty("_focusSmoothTime").floatValue = 1.5f;
            so.FindProperty("_focusOrthoSize").floatValue = 6.6f;
            so.FindProperty("_holdDuration").floatValue = 3.2f;
            so.FindProperty("_returnSmoothTime").floatValue = 0.9f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return seq;
        }

        private static PassageTransition CreateVaultAPassage(
            GameObject parent,
            string name,
            Vector2 floorPos,
            Vector2 triggerSize,
            string keyGlyph,
            string actionLabel,
            float promptWidth,
            LevelRunController run,
            PlayerController player,
            Health playerHealth,
            BoxCollider2D playerCol,
            InputActionAsset inputActions,
            ScreenFadeOverlay fader,
            CameraFollow2D camFollow,
            Vector2 destination,
            int arrivalFacing,
            Rect targetBounds,
            bool isEnteringChamber,
            GameObject chamberRoot,
            GameObject dungeonParallaxRoot,
            AudioSource chamberAudio,
            ChamberFramingSequence framingSequence,
            bool startsUnlocked,
            float promptLocalY = 2.55f,
            AudioSource sfxSource = null,
            AudioClip transitionSfx = null)
        {
            var root = CreateChild(parent, name);
            root.transform.position = new Vector3(floorPos.x, floorPos.y, 0f);

            var trigger = root.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, triggerSize.y * 0.5f);
            trigger.size = triggerSize;

            var promptGo = CreateChild(root, "PromptIndicator");
            var promptGroup = BuildVaultAPromptBadge(promptGo, keyGlyph, actionLabel, promptWidth);
            SetVaultAWorldCanvasLocalOffset(promptGo, new Vector3(0f, promptLocalY, 0f));
            promptGo.SetActive(false);

            var passage = root.AddComponent<PassageTransition>();
            var so = new SerializedObject(passage);
            so.FindProperty("_run").objectReferenceValue = run;
            so.FindProperty("_player").objectReferenceValue = player;
            so.FindProperty("_playerHealth").objectReferenceValue = playerHealth;
            so.FindProperty("_playerCollider").objectReferenceValue = playerCol;
            so.FindProperty("_triggerZone").objectReferenceValue = trigger;
            so.FindProperty("_inputActions").objectReferenceValue = inputActions;
            so.FindProperty("_promptIndicator").objectReferenceValue = promptGo;
            so.FindProperty("_promptCanvasGroup").objectReferenceValue = promptGroup;
            so.FindProperty("_fader").objectReferenceValue = fader;
            so.FindProperty("_cameraFollow").objectReferenceValue = camFollow;
            so.FindProperty("_destination").vector2Value = destination;
            so.FindProperty("_arrivalFacing").intValue = arrivalFacing;
            so.FindProperty("_targetCameraBounds").rectValue = targetBounds;
            so.FindProperty("_isEnteringChamber").boolValue = isEnteringChamber;
            so.FindProperty("_chamberRoot").objectReferenceValue = chamberRoot;
            so.FindProperty("_dungeonParallaxRoot").objectReferenceValue = dungeonParallaxRoot;
            so.FindProperty("_chamberAudio").objectReferenceValue = chamberAudio;
            so.FindProperty("_chamberAudioVolume").floatValue = 0.34f;
            so.FindProperty("_framingSequence").objectReferenceValue = framingSequence;
            so.FindProperty("_startsUnlocked").boolValue = startsUnlocked;
            so.FindProperty("_fadeDuration").floatValue = 0.35f;
            so.FindProperty("_sfxSource").objectReferenceValue = sfxSource;
            so.FindProperty("_transitionSfx").objectReferenceValue = transitionSfx;
            so.FindProperty("_transitionSfxVolume").floatValue = 0.56f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return passage;
        }

        private static void CreateRoomACrackedMasonry(
            GameObject parent,
            PassageTransition entryPassage,
            Material spriteLit,
            Material particlesUnlit,
            AudioSource revealAudioSource)
        {
            int bgLayerId = SortingLayerSetup.GetSortingLayerId("Background");
            int vfxLayerId = SortingLayerSetup.GetSortingLayerId("VFX");

            var root = CreateChild(parent, "I22_WallA_Masonry");
            root.transform.position = new Vector3(0.25f, 0f, 0f);

            var health = root.AddComponent<Health>();
            var soH = new SerializedObject(health);
            soH.FindProperty("_maxHealth").intValue = 1;
            soH.FindProperty("_invulnerabilityAfterHit").floatValue = 0f;
            soH.ApplyModifiedPropertiesWithoutUndo();

            var hurtboxGo = CreateChild(root, "Hurtbox");
            hurtboxGo.layer = 8; // Enemy layer — hit cleanly by PlayerCombat & PlayerBow without touching Player.prefab
            hurtboxGo.transform.localPosition = new Vector3(0.05f, 1.1f, 0f);
            var hurtCol = hurtboxGo.AddComponent<BoxCollider2D>();
            hurtCol.isTrigger = true;
            hurtCol.size = new Vector2(0.70f, 2.2f);
            var hurtbox = hurtboxGo.AddComponent<Hurtbox>();
            var soHurt = new SerializedObject(hurtbox);
            soHurt.FindProperty("_health").objectReferenceValue = health;
            soHurt.ApplyModifiedPropertiesWithoutUndo();

            var intactSprite = LoadVaultASprite("VaultA_CrackedWallPatch.png");
            var intactGo = PlaceVaultASprite(
                root,
                "IntactMasonry",
                intactSprite,
                spriteLit,
                bgLayerId,
                -10,
                new Vector3(0.45f, VaultAGroundedY(intactSprite, 0f), 0f),
                Color.white);
            // Whisper-subtle warm golden sanctuary light leak + drifting golden specks hinting at the hidden wall in Room A (volumeIntensity <= 0.08f for A12!)
            AddVaultAPointLight(intactGo, "WallA_SecretLeakLight", new Vector3(0.60f, 1.32f, 0f), new Color(1.00f, 0.79f, 0.44f, 1f), 0.76f, 0.25f, 2.7f, 0.58f, flicker: true, seed: 2.9f, enableVolumetric: true, volumeIntensity: 0.08f);
            CreateVaultAAmbientParticles(intactGo, "WallA_SecretHintMotes", particlesUnlit, vfxLayerId, new Vector3(0.56f, 1.32f, 0f), new Vector3(0.24f, 0.85f, 0.1f), new Color(1.00f, 0.86f, 0.52f, 0.72f), 0.052f, 2.5f, rising: true, tumbling: false);

            var fissureSprite = LoadVaultASprite("VaultA_DarkFissure.png");
            var fissureGo = PlaceVaultASprite(
                root,
                "WallFissure",
                fissureSprite,
                spriteLit,
                bgLayerId,
                -9,
                new Vector3(0.55f, VaultAGroundedY(fissureSprite, 0f), 0f),
                Color.white);
            AddVaultAPointLight(fissureGo, "WallA_BreachWarmGlow", new Vector3(0.62f, 1.35f, 0f), new Color(1.00f, 0.84f, 0.52f, 1f), 0.82f, 0.35f, 4.0f, 0.58f, flicker: true, seed: 5.1f, enableVolumetric: true, volumeIntensity: 0.08f);
            fissureGo.SetActive(false);

            var psGo = CreateChild(root, "BreakDebris");
            psGo.transform.position = new Vector3(0.45f, 1.1f, 0f);
            var ps = psGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.gravityModifier = 1.6f;
            main.startColor = new Color(0.32f, 0.37f, 0.46f, 1f);
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.4f, 1.8f, 0.1f);
            var psRend = psGo.GetComponent<ParticleSystemRenderer>();
            psRend.sharedMaterial = particlesUnlit;
            psRend.sortingLayerID = vfxLayerId;
            psRend.sortingOrder = 10;

            var masonry = root.AddComponent<CrackedMasonry>();
            var soM = new SerializedObject(masonry);
            soM.FindProperty("_health").objectReferenceValue = health;
            soM.FindProperty("_hurtboxCollider").objectReferenceValue = hurtCol;
            soM.FindProperty("_intactVisual").objectReferenceValue = intactGo;
            soM.FindProperty("_fissureVisual").objectReferenceValue = fissureGo;
            soM.FindProperty("_entryPassage").objectReferenceValue = entryPassage;
            soM.FindProperty("_breakParticles").objectReferenceValue = ps;
            soM.FindProperty("_revealAudioSource").objectReferenceValue = revealAudioSource;
            soM.FindProperty("_secretRevealClip").objectReferenceValue = LoadVaultAAudioClip(VaultASfxSecretRevealPath);
            soM.FindProperty("_secretRevealVolume").floatValue = 0.62f;
            soM.ApplyModifiedPropertiesWithoutUndo();
        }

        private static float VaultAGroundedY(Sprite sprite, float floorY, float sinkUnits = 0f) =>
            floorY + sprite.bounds.size.y * 0.5f - sinkUnits;

        private static float VaultACeilingY(Sprite sprite, float ceilingY) =>
            ceilingY - sprite.bounds.size.y * 0.5f;

        private static Font LoadVaultAFont(string assetPath)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
            if (font == null)
                throw new InvalidOperationException($"Missing curated VaultA font asset at: {assetPath}");
            return font;
        }

        private static CanvasGroup BuildVaultAPromptBadge(GameObject targetGo, string keyGlyph, string actionLabel, float width)
        {
            Font displayFont = LoadVaultAFont(VaultADisplayFontPath);
            Font monoFont = LoadVaultAFont(VaultAMonoFontPath);

            var canvas = targetGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingLayerID = SortingLayerSetup.GetSortingLayerId("VFX");
            canvas.sortingOrder = 25;

            var group = targetGo.AddComponent<CanvasGroup>();
            group.alpha = 1f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var canvasRect = targetGo.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(width + 12f, 58f);
            canvasRect.localScale = Vector3.one * 0.0125f;

            // 1. Offset drop shadow for high-contrast lift over sunlit sandstone
            RectTransform shadowRect = CreateVaultAUiRect("DropShadow", targetGo.transform);
            StretchVaultARect(shadowRect, 3f, -3f, -3f, 3f);
            AddVaultAUiImage(shadowRect.gameObject, VaultAUiPromptShadow);

            // 2. Crisp 24-PPU pixel-art 9-slice Gothic sanctuary UI border (100/24/4.85 -> ~12px crisp border on 58px badge!)
            Sprite pixelFrame = LoadVaultASprite("VaultA_UiFrame9Slice.png");
            RectTransform outerFrame = CreateVaultAUiRect("OuterGoldFrame", targetGo.transform);
            StretchVaultARect(outerFrame, 0f, 0f, 0f, 0f);
            var frameImg = AddVaultAUiImage(outerFrame.gameObject, new Color(1f, 1f, 1f, 0.96f));
            frameImg.sprite = pixelFrame;
            frameImg.type = Image.Type.Sliced;
            frameImg.pixelsPerUnitMultiplier = 4.85f;

            // 3. Left-docked [E] keycap plate (28x28 iron fill + 2px bright-gold rim, centered inside obsidian interior)
            RectTransform keycap = CreateVaultAUiRect("KeycapPlate", targetGo.transform);
            keycap.anchorMin = new Vector2(0f, 0.5f);
            keycap.anchorMax = new Vector2(0f, 0.5f);
            keycap.pivot = new Vector2(0f, 0.5f);
            keycap.anchoredPosition = new Vector2(18f, 0f);
            keycap.sizeDelta = new Vector2(28f, 28f);
            AddVaultAUiImage(keycap.gameObject, VaultAUiBrightGold);

            RectTransform keycapInner = CreateVaultAUiRect("KeycapInner", keycap);
            StretchVaultARect(keycapInner, 2f, 2f, 2f, 2f);
            AddVaultAUiImage(keycapInner.gameObject, VaultAUiIron);

            RectTransform keyGlyphRect = CreateVaultAUiRect("KeycapGlyph", keycapInner);
            StretchVaultARect(keyGlyphRect, 0f, 0f, 0f, 0f);
            var keyText = AddVaultAUiText(
                keyGlyphRect.gameObject,
                monoFont,
                keyGlyph,
                18,
                FontStyle.Bold,
                VaultAUiBrightGold,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Overflow,
                VerticalWrapMode.Overflow,
                1.0f,
                new Vector2(1.2f, -1.2f));
            keyText.raycastTarget = false;

            // 4. Vietnamese action verb in curated display serif
            RectTransform labelRect = CreateVaultAUiRect("ActionLabel", targetGo.transform);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(54f, 6f);
            labelRect.offsetMax = new Vector2(-18f, -6f);
            AddVaultAUiText(
                labelRect.gameObject,
                displayFont,
                actionLabel,
                22,
                FontStyle.Bold,
                VaultAUiBone,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Overflow,
                VerticalWrapMode.Overflow,
                1.0f,
                new Vector2(1.5f, -1.5f));

            return group;
        }

        private static CanvasGroup BuildVaultAInscriptionBanner(
            GameObject targetGo,
            string title,
            string body,
            out Text titleText,
            out Text bodyText)
        {
            Font displayFont = LoadVaultAFont(VaultADisplayFontPath);
            Font bodyFont = LoadVaultAFont(VaultABodyFontPath);

            var canvas = targetGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingLayerID = SortingLayerSetup.GetSortingLayerId("VFX");
            canvas.sortingOrder = 26;

            var group = targetGo.AddComponent<CanvasGroup>();
            group.alpha = 1f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var canvasRect = targetGo.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(744f, 184f);
            canvasRect.localScale = Vector3.one * 0.012f;

            // 1. Offset drop shadow
            RectTransform shadowRect = CreateVaultAUiRect("DropShadow", targetGo.transform);
            StretchVaultARect(shadowRect, 5f, -5f, -5f, 5f);
            AddVaultAUiImage(shadowRect.gameObject, VaultAUiBannerShadow);

            // 2. Crisp 24-PPU pixel-art 9-slice Gothic sanctuary frame (100/24/2.78 -> ~21px crisp beveled border with zero text overlap!)
            Sprite pixelFrame = LoadVaultASprite("VaultA_UiFrame9Slice.png");
            RectTransform outerFrame = CreateVaultAUiRect("OuterGoldFrame", targetGo.transform);
            StretchVaultARect(outerFrame, 0f, 0f, 0f, 0f);
            var frameImg = AddVaultAUiImage(outerFrame.gameObject, new Color(1f, 1f, 1f, 0.97f));
            frameImg.sprite = pixelFrame;
            frameImg.type = Image.Type.Sliced;
            frameImg.pixelsPerUnitMultiplier = 2.78f;

            // 3. Top-center gothic crest diamond
            AddVaultADiamondOrnament(canvasRect, "TopCrestDiamond", new Vector2(0.5f, 1f), 11f, 5f);

            // 4. Gold display title header
            RectTransform titleRect = CreateVaultAUiRect("TitleText", targetGo.transform);
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -20f);
            titleRect.sizeDelta = new Vector2(-72f, 34f);
            titleText = AddVaultAUiText(
                titleRect.gameObject,
                displayFont,
                title,
                26,
                FontStyle.Bold,
                VaultAUiBrightGold,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Overflow,
                VerticalWrapMode.Overflow,
                1.0f,
                new Vector2(1.5f, -1.5f));

            // 5. Ornamental 2px tarnished-gold divider rule + central diamond
            RectTransform dividerRect = CreateVaultAUiRect("DividerRule", targetGo.transform);
            dividerRect.anchorMin = new Vector2(0.5f, 1f);
            dividerRect.anchorMax = new Vector2(0.5f, 1f);
            dividerRect.pivot = new Vector2(0.5f, 0.5f);
            dividerRect.anchoredPosition = new Vector2(0f, -56f);
            dividerRect.sizeDelta = new Vector2(380f, 2f);
            AddVaultAUiImage(dividerRect.gameObject, VaultAUiGold);
            AddVaultADiamondOrnament(dividerRect, "DividerDiamond", new Vector2(0.5f, 0.5f), 8f, 3f);

            // 6. Vietnamese quote body with generous lineSpacing (1.28f) & clean 2-line poetic balance (zero orphan wrap!)
            RectTransform bodyRect = CreateVaultAUiRect("LoreText", targetGo.transform);
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.offsetMin = new Vector2(28f, 40f);
            bodyRect.offsetMax = new Vector2(-28f, -64f);
            bodyText = AddVaultAUiText(
                bodyRect.gameObject,
                bodyFont,
                body,
                18,
                FontStyle.Normal,
                VaultAUiBone,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Wrap,
                VerticalWrapMode.Overflow,
                1.28f,
                new Vector2(1.2f, -1.2f));

            // 7. Legible bottom dismiss hint (fontSize=16 compliant with style-bible.yaml min_body_px: 16!)
            RectTransform hintRect = CreateVaultAUiRect("DismissHint", targetGo.transform);
            hintRect.anchorMin = new Vector2(0f, 0f);
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 15f);
            hintRect.sizeDelta = new Vector2(-56f, 22f);
            AddVaultAUiText(
                hintRect.gameObject,
                bodyFont,
                VaultAInscriptionDismissHint,
                16,
                FontStyle.Normal,
                VaultAUiMuted,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Overflow,
                VerticalWrapMode.Overflow,
                1.0f,
                new Vector2(1.0f, -1.0f));

            return group;
        }

        private static void SetVaultAWorldCanvasLocalOffset(GameObject canvasGo, Vector3 localOffset)
        {
            var rect = canvasGo.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition3D = localOffset;
                rect.localPosition = localOffset;
                EditorUtility.SetDirty(rect);
            }
            else
            {
                canvasGo.transform.localPosition = localOffset;
            }
        }

        private static RectTransform CreateVaultAUiRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void StretchVaultARect(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static Image AddVaultAUiImage(GameObject go, Color color)
        {
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Text AddVaultAUiText(
            GameObject go,
            Font font,
            string content,
            int fontSize,
            FontStyle fontStyle,
            Color color,
            TextAnchor alignment,
            HorizontalWrapMode horizontalOverflow,
            VerticalWrapMode verticalOverflow,
            float lineSpacing,
            Vector2 shadowOffset)
        {
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = horizontalOverflow;
            text.verticalOverflow = verticalOverflow;
            text.lineSpacing = lineSpacing;
            text.supportRichText = false;
            text.text = content;
            text.raycastTarget = false;

            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.95f);
            shadow.effectDistance = shadowOffset;
            return text;
        }

        private static void AddVaultADiamondOrnament(RectTransform parent, string name, Vector2 anchor, float outerSize, float coreSize)
        {
            RectTransform outer = CreateVaultAUiRect(name, parent);
            outer.anchorMin = anchor;
            outer.anchorMax = anchor;
            outer.pivot = new Vector2(0.5f, 0.5f);
            outer.anchoredPosition = Vector2.zero;
            outer.sizeDelta = new Vector2(outerSize, outerSize);
            outer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            AddVaultAUiImage(outer.gameObject, VaultAUiBrightGold);

            RectTransform core = CreateVaultAUiRect("Core", outer);
            core.anchorMin = new Vector2(0.5f, 0.5f);
            core.anchorMax = new Vector2(0.5f, 0.5f);
            core.pivot = new Vector2(0.5f, 0.5f);
            core.anchoredPosition = Vector2.zero;
            core.sizeDelta = new Vector2(coreSize, coreSize);
            AddVaultAUiImage(core.gameObject, VaultAUiCrimson);
        }

        private static GameObject PlaceVaultASprite(
            GameObject parent,
            string name,
            Sprite sprite,
            Material material,
            int sortingLayerId,
            int sortingOrder,
            Vector3 worldPos,
            Color color,
            Vector3? scale = null)
        {
            var go = CreateChild(parent, name);
            go.transform.position = worldPos;
            if (scale.HasValue)
                go.transform.localScale = scale.Value;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sharedMaterial = material;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;
            sr.color = color;
            return go;
        }

        private static GameObject PlaceVaultASlicedMist(
            GameObject parent,
            string name,
            Sprite sprite,
            Material material,
            int sortingLayerId,
            int sortingOrder,
            Vector3 worldPos,
            Vector2 worldSize,
            Color color)
        {
            var go = CreateChild(parent, name);
            go.transform.position = worldPos;
            go.transform.localScale = Vector3.one;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = worldSize;
            sr.sharedMaterial = material;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;
            sr.color = color;
            return go;
        }

        private static void AddVaultAPointLight(
            GameObject parent,
            string name,
            Vector3 pos,
            Color color,
            float intensity,
            float innerRadius,
            float outerRadius,
            float falloff,
            bool flicker,
            float seed,
            bool enableVolumetric = false,
            float volumeIntensity = 0f)
        {
            var go = CreateChild(parent, name);
            go.transform.position = pos;
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.pointLightInnerRadius = innerRadius;
            light.pointLightOuterRadius = outerRadius;
            light.falloffIntensity = falloff;
            ConfigureGameplayPointLight(light, enableVolumetric: enableVolumetric, volumeIntensity: volumeIntensity, addFlicker: flicker, phaseSeed: seed);
            var lightSo = new SerializedObject(light);
            var shadowProp = lightSo.FindProperty("m_ShadowsEnabled");
            if (shadowProp != null && shadowProp.boolValue)
            {
                shadowProp.boolValue = false;
                lightSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void CreateVaultAAmbientParticles(
            GameObject parent,
            string name,
            Material particlesUnlit,
            int vfxLayerId,
            Vector3 pos,
            Vector3 boxSize,
            Color color,
            float size,
            float rate,
            bool rising = false,
            bool tumbling = false)
        {
            var go = CreateChild(parent, name);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = rising ? new ParticleSystem.MinMaxCurve(1.4f, 2.8f) : new ParticleSystem.MinMaxCurve(4.5f, 8.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.28f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.65f, size * 1.18f);
            main.gravityModifier = rising ? -0.04f : (tumbling ? 0.025f : 0.01f);
            main.startColor = color;
            if (tumbling)
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            var em = ps.emission;
            em.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = boxSize;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.14f, 0.20f);
            vel.y = rising ? new ParticleSystem.MinMaxCurve(0.24f, 0.56f) : new ParticleSystem.MinMaxCurve(-0.28f, -0.06f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            // Smooth bell-curve alpha fade-in / fade-out (eliminates harsh particle popping!)
            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.22f),
                    new GradientAlphaKey(0.88f, 0.72f),
                    new GradientAlphaKey(0f, 1f),
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            var sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.25f, 1.0f),
                new Keyframe(0.80f, 0.85f),
                new Keyframe(1f, rising ? 0.1f : 0.3f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // Organic air-current flutter
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = tumbling ? 0.35f : 0.18f;
            noise.frequency = tumbling ? 0.55f : 0.35f;
            noise.scrollSpeed = 0.25f;
            noise.damping = true;

            if (tumbling)
            {
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-1.4f, 1.4f);
            }

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = particlesUnlit;
            rend.sortingLayerID = vfxLayerId;
            rend.sortingOrder = 5;
        }

        [MenuItem("Tools/DeadCells/Scenes/Capture VaultA GPU Verification Frames")]
        public static void CaptureVaultAGpuVerificationFrames()
        {
            string[] vaultShaders =
            {
                "DeadCells/VaultASanctuaryGodRay2D",
                "DeadCells/VaultAStainedGlass2D",
                "DeadCells/VaultACandleFlame2D",
                "DeadCells/VertexSway2D",
                "DeadCells/GroundMist2D",
            };
            int shaderErrors = 0;
            int shaderWarnings = 0;
            foreach (string sn in vaultShaders)
            {
                var sh = Shader.Find(sn);
                if (sh == null || ShaderUtil.ShaderHasError(sh))
                {
                    shaderErrors++;
                    Debug.LogError($"[VAULTA_GPU_CAPTURE] Shader missing or compile error: {sn}");
                    continue;
                }
                foreach (var msg in ShaderUtil.GetShaderMessages(sh))
                {
                    if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                        shaderErrors++;
                    else if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Warning)
                        shaderWarnings++;
                    Debug.Log($"[VAULTA_GPU_CAPTURE] ShaderMsg({sn}) [{msg.severity}] line={msg.line}: {msg.message}");
                }
            }
            Debug.Log($"[VAULTA_GPU_CAPTURE] gfxDevice={SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) vaultShaderErrors={shaderErrors} vaultShaderWarnings={shaderWarnings}");

            string outDir = Environment.GetEnvironmentVariable("VAULTA_GPU_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(outDir))
                outDir = Path.GetFullPath("production/qa/evidence/vaulta-polish");
            Directory.CreateDirectory(outDir);

            string prefix = Environment.GetEnvironmentVariable("VAULTA_CAPTURE_PREFIX");
            if (string.IsNullOrWhiteSpace(prefix))
                prefix = "after";

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
                throw new InvalidOperationException("Failed to open NhaGiamGiengChuong.unity for VaultA GPU capture.");

            var cam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            if (cam == null)
                throw new InvalidOperationException("Main Camera missing in NhaGiamGiengChuong.unity.");

            var roomsRoot = GameObject.Find("Rooms")
                ?? throw new InvalidOperationException("Missing Rooms root.");
            var vaultTr = roomsRoot.transform.Find("Room_VaultA")
                ?? throw new InvalidOperationException("Missing Room_VaultA.");
            var vaultGo = vaultTr.gameObject;
            var parallaxGo = GameObject.Find("Prison_Parallax_R5");
            var playerCtrl = UnityEngine.Object.FindAnyObjectByType<PlayerController>(FindObjectsInactive.Include);
            var inscription = UnityEngine.Object.FindAnyObjectByType<WallInscription>(FindObjectsInactive.Include);
            var exitPassage = UnityEngine.Object.FindObjectsByType<PassageTransition>(FindObjectsInactive.Include)
                .SingleOrDefault(p => p.name == "I23_VaultA_Exit");

            bool origVaultActive = vaultGo.activeSelf;
            bool origParallaxActive = parallaxGo != null && parallaxGo.activeSelf;
            Vector3 origPlayerPos = playerCtrl != null ? playerCtrl.transform.position : Vector3.zero;
            bool origBannerActive = inscription != null && inscription.BannerRoot != null && inscription.BannerRoot.activeSelf;
            bool origPromptActive = inscription != null && inscription.PromptIndicator != null && inscription.PromptIndicator.activeSelf;
            bool origExitPromptActive = exitPassage != null && exitPassage.PromptIndicator != null && exitPassage.PromptIndicator.activeSelf;
            Vector3 origCamPos = cam.transform.position;
            float origOrtho = cam.orthographicSize;
            var origTarget = cam.targetTexture;

            const int width = 1280;
            const int height = 720;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.hideFlags = HideFlags.DontUnloadUnusedAsset;
            rt.antiAliasing = 1;
            rt.Create();
            var readTex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            readTex.hideFlags = HideFlags.DontUnloadUnusedAsset;

            const System.Reflection.BindingFlags NonPublicInstance =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var updateMeshMethod = typeof(Light2D).GetMethod("UpdateMesh", NonPublicInstance);
            var updateBoundsMethod = typeof(Light2D).GetMethod("UpdateBoundingSphere", NonPublicInstance);

            void RefreshSceneLightsAndFx()
            {
                foreach (var pin in UnityEngine.Object.FindObjectsByType<VertexSwayPin2D>(FindObjectsInactive.Include))
                    pin.ApplyPropertyBlock();
                foreach (var light in UnityEngine.Object.FindObjectsByType<Light2D>(FindObjectsInactive.Include))
                {
                    if (light != null && light.isActiveAndEnabled && light.lightType != Light2D.LightType.Global)
                    {
                        updateMeshMethod?.Invoke(light, new object[] { true });
                        updateBoundsMethod?.Invoke(light, null);
                    }
                }
                foreach (var ps in vaultGo.GetComponentsInChildren<ParticleSystem>(false))
                    ps.Simulate(3.0f, withChildren: false, restart: true);
            }

            void CaptureShot(string fileName, Vector3 camPos, float orthoSize)
            {
                cam.transform.position = camPos;
                cam.orthographicSize = orthoSize;
                cam.Render();

                RenderTexture.active = rt;
                readTex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readTex.Apply(false, false);
                RenderTexture.active = null;

                var px = readTex.GetPixelData<Color32>(0);
                double sumLum = 0.0;
                int clip240 = 0;
                int clip250 = 0;
                int dark12 = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 c = px[i];
                    double lum = 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
                    sumLum += lum;
                    if (c.r >= 240 || c.g >= 240 || c.b >= 240) clip240++;
                    if (c.r >= 250 || c.g >= 250 || c.b >= 250) clip250++;
                    if (lum <= 12.0) dark12++;
                }
                int n = Math.Max(1, px.Length);
                string fullPath = Path.Combine(outDir, fileName);
                File.WriteAllBytes(fullPath, readTex.EncodeToPNG());
                Debug.Log(
                    $"[VAULTA_GPU_CAPTURE] {fileName} cam={camPos} ortho={orthoSize:F2} " +
                    $"meanLum={sumLum / n:F2} clip>=240={clip240 * 100.0 / n:F3}% clip>=250={clip250 * 100.0 / n:F3}% dark<=12={dark12 * 100.0 / n:F2}%");
            }

            try
            {
                cam.targetTexture = rt;

                // 1..4: Inside Room_VaultA (VaultA active, dungeon parallax hidden)
                vaultGo.SetActive(true);
                if (parallaxGo != null) parallaxGo.SetActive(false);
                if (playerCtrl != null) playerCtrl.transform.position = new Vector3(187.4f, 29.0f, 0f);
                if (inscription != null)
                {
                    if (inscription.BannerRoot != null) inscription.BannerRoot.SetActive(false);
                    if (inscription.PromptIndicator != null) inscription.PromptIndicator.SetActive(false);
                }
                if (exitPassage != null && exitPassage.PromptIndicator != null)
                    exitPassage.PromptIndicator.SetActive(false);
                RefreshSceneLightsAndFx();

                // Warmup render pass
                cam.transform.position = new Vector3(190.0f, 37.6f, -10f);
                cam.orthographicSize = 6.6f;
                cam.Render();

                CaptureShot($"{prefix}_01_sanctuary_wide.png", new Vector3(190.0f, 38.4f, -10f), 9.6f);
                CaptureShot($"{prefix}_02_tapestry_framing.png", new Vector3(190.0f, 37.6f, -10f), 6.6f);

                // Shot 3: Lower dais + player + open InscriptionBanner
                if (inscription != null && inscription.BannerRoot != null)
                {
                    inscription.BannerRoot.SetActive(true);
                    var cg = inscription.BannerRoot.GetComponent<CanvasGroup>();
                    if (cg != null) cg.alpha = 1f;
                }
                CaptureShot($"{prefix}_03_dais_banner_ui.png", new Vector3(190.0f, 33.4f, -10f), 5.6f);

                // Shot 3b: Player + PromptIndicator ([E] Quan sát) in front of Altar Dais (verifies 9-slice prompt badge & player silhouette!)
                if (inscription != null)
                {
                    if (inscription.BannerRoot != null) inscription.BannerRoot.SetActive(false);
                    if (inscription.PromptIndicator != null)
                    {
                        inscription.PromptIndicator.SetActive(true);
                        var pcg = inscription.PromptIndicator.GetComponent<CanvasGroup>();
                        if (pcg != null) pcg.alpha = 1f;
                    }
                }
                if (playerCtrl != null) playerCtrl.transform.position = new Vector3(188.6f, 29.0f, 0f);
                CaptureShot($"{prefix}_06_dais_prompt_player.png", new Vector3(190.0f, 33.2f, -10f), 5.4f);

                // Shot 4: East wing relic plinths + scrolls
                if (inscription != null)
                {
                    if (inscription.BannerRoot != null) inscription.BannerRoot.SetActive(false);
                    if (inscription.PromptIndicator != null) inscription.PromptIndicator.SetActive(false);
                }
                CaptureShot($"{prefix}_04_east_plinths.png", new Vector3(197.4f, 33.6f, -10f), 5.4f);

                // Shot 7: Far-west Return Fissure + player + live [E] Quay lại 9-slice exit prompt badge
                if (playerCtrl != null) playerCtrl.transform.position = new Vector3(178.9f, 29.0f, 0f);
                if (exitPassage != null && exitPassage.PromptIndicator != null)
                {
                    exitPassage.PromptIndicator.SetActive(true);
                    var ecg = exitPassage.PromptIndicator.GetComponent<CanvasGroup>();
                    if (ecg != null) ecg.alpha = 1f;
                }
                CaptureShot($"{prefix}_07_west_return_fissure.png", new Vector3(184.6f, 33.0f, -10f), 4.8f);
                if (exitPassage != null && exitPassage.PromptIndicator != null)
                    exitPassage.PromptIndicator.SetActive(false);

                // Shot 5: Room A secret cracked wall (VaultA inactive, parallax active)
                vaultGo.SetActive(false);
                if (parallaxGo != null) parallaxGo.SetActive(true);
                if (playerCtrl != null) playerCtrl.transform.position = origPlayerPos;
                RefreshSceneLightsAndFx();
                CaptureShot($"{prefix}_05_rooma_secret_wall.png", new Vector3(4.5f, 2.8f, -10f), 4.8f);
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = origTarget;
                cam.transform.position = origCamPos;
                cam.orthographicSize = origOrtho;
                vaultGo.SetActive(origVaultActive);
                if (parallaxGo != null) parallaxGo.SetActive(origParallaxActive);
                if (playerCtrl != null) playerCtrl.transform.position = origPlayerPos;
                if (inscription != null)
                {
                    if (inscription.BannerRoot != null) inscription.BannerRoot.SetActive(origBannerActive);
                    if (inscription.PromptIndicator != null) inscription.PromptIndicator.SetActive(origPromptActive);
                }
                if (exitPassage != null && exitPassage.PromptIndicator != null)
                    exitPassage.PromptIndicator.SetActive(origExitPromptActive);
                UnityEngine.Object.DestroyImmediate(readTex);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        public static void CalibrateVaultAAudioVolumesFromCli()
        {
            string prefabPath = $"{RoomsFolder}/VaultA.prefab";
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var catAmb = prefabRoot.transform.Find("Art/VaultA_CathedralAmbience")?.GetComponent<AudioSource>();
                if (catAmb != null) catAmb.volume = 0.20f;
                foreach (string child in new[] { "Art/VaultA_CandleAudio_W", "Art/VaultA_CandleAudio_E" })
                {
                    var candleSrc = prefabRoot.transform.Find(child)?.GetComponent<AudioSource>();
                    if (candleSrc != null) candleSrc.volume = 0.24f;
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/NhaGiamGiengChuong.unity", OpenSceneMode.Single);
            var framing = UnityEngine.Object.FindAnyObjectByType<ChamberFramingSequence>(FindObjectsInactive.Include);
            if (framing != null)
            {
                var soF = new SerializedObject(framing);
                soF.FindProperty("_targetAudioVolume").floatValue = 0.34f;
                soF.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(framing);
            }

            foreach (var passage in UnityEngine.Object.FindObjectsByType<PassageTransition>(FindObjectsInactive.Include))
            {
                var soP = new SerializedObject(passage);
                soP.FindProperty("_chamberAudioVolume").floatValue = 0.34f;
                soP.FindProperty("_transitionSfxVolume").floatValue = 0.56f;
                soP.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(passage);
            }

            var masonry = UnityEngine.Object.FindAnyObjectByType<CrackedMasonry>(FindObjectsInactive.Include);
            if (masonry != null)
            {
                var soM = new SerializedObject(masonry);
                soM.FindProperty("_secretRevealVolume").floatValue = 0.62f;
                soM.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(masonry);
            }

            var inscription = UnityEngine.Object.FindAnyObjectByType<WallInscription>(FindObjectsInactive.Include);
            if (inscription != null)
            {
                var soI = new SerializedObject(inscription);
                soI.FindProperty("_uiSfxVolume").floatValue = 0.50f;
                soI.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(inscription);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
