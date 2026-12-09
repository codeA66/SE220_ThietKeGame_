using System;
using DeadCells.CameraSystem;
using DeadCells.Combat;
using DeadCells.HUD;
using DeadCells.Player;
using DeadCells.Tools.Editor;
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
        private const string VaultAAudioPath = FeatureRoot + "/Audio/RoomAmbient_VaultA.wav";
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
        private static readonly Color VaultAUiObsidianPrompt = new Color32(13, 10, 14, 242);
        private static readonly Color VaultAUiObsidianBanner = new Color32(13, 10, 14, 245);
        private static readonly Color VaultAUiIron = new Color32(46, 40, 48, 255);
        private static readonly Color VaultAUiGold = new Color32(176, 138, 64, 255);
        private static readonly Color VaultAUiGoldFiligree = new Color32(176, 138, 64, 122);
        private static readonly Color VaultAUiBrightGold = new Color32(236, 190, 86, 255);
        private static readonly Color VaultAUiBone = new Color32(226, 212, 184, 255);
        private static readonly Color VaultAUiMuted = new Color32(140, 148, 160, 255);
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
            ("VaultA_AltarDais.png", 512),
            ("VaultA_HangingIvy.png", 256),
            ("VaultA_StonePlinth.png", 64),
            ("VaultA_RoyalCarpet.png", 128),
            ("VaultA_MossFlowers.png", 64),
            ("VaultA_CrackedWallPatch.png", 128),
            ("VaultA_DarkFissure.png", 128),
        };

        /// <summary>
        /// Reimports the 13 VaultA pixel-art sprites at 24 PPU Point, rebuilds VaultA.prefab,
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

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Failed to save scene: " + ScenePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[NhaGiamGiengChuongBuilder] RebuildVaultAPolish completed cleanly.");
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
            // Monumental full-res lossless centerpiece tapestry (1082x1454 @ 135 PPU = 8.01u x 10.77u) — preserved untouched
            ConfigureSingleSpriteImporter($"{VaultASpriteFolder}/WallTapestry_04.png", 135f, FilterMode.Bilinear, 2048);

            // Unified 24-PPU Point pixel-art sprites matching native Dead Cells Prison masonry 1:1
            foreach (var item in VaultAPixelSpriteSpecs)
                ConfigureSingleSpriteImporter($"{VaultASpriteFolder}/{item.fileName}", 24f, FilterMode.Point, item.maxSize);
        }

        private static void ConfigureSingleSpriteImporter(string assetPath, float ppu, FilterMode filterMode = FilterMode.Point, int maxTextureSize = 2048)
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
            if (importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                dirty = true;
            }
            if (importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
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

            var warmSandstoneWall = new Color(1.00f, 0.90f, 0.72f, 1f);
            var warmSandstoneSolid = new Color(0.98f, 0.88f, 0.70f, 1f);
            var bgTm = CreateVisualTilemap(gridGo, "TM_VaultBack", mat, bgLayerId, -20, warmSandstoneWall);
            var decalTm = CreateVisualTilemap(gridGo, "TM_VaultDecals", mat, bgLayerId, -18, new Color(0.95f, 0.88f, 0.74f, 1f));
            var solidTm = CreateVisualTilemap(gridGo, "TM_VaultSolid", mat, groundLayerId, -5, warmSandstoneSolid);
            var rimTm = CreateVisualTilemap(gridGo, "TM_VaultRim", mat, groundLayerId, -3, warmSandstoneSolid);

            PaintPrisonBackWall(bgTm, decalTm, pal, 176f, 204f, 29f, 49f);
            PaintPrisonSolidFloor(solidTm, rimTm, pal, 176f, 204f, 28f, 29f);
            PaintPrisonCeiling(solidTm, rimTm, pal, 176f, 204f, 49f, 49.5f);
            PaintPrisonOuterWall(solidTm, pal, 175.5f, 176f, 28f, 49.5f);
            PaintPrisonOuterWall(solidTm, pal, 204f, 204.5f, 28f, 49.5f);
            PaintVisualDirtSkirt(solidTm, pal, 172, 208, 25, 28);
            PaintVisualDirtSkirt(solidTm, pal, 172, 208, 49, 52);
            PaintVisualDirtSkirt(solidTm, pal, 172, 176, 28, 50);
            PaintVisualDirtSkirt(solidTm, pal, 204, 208, 28, 50);

            // 1. Full 24-PPU Sunlit Gothic Cathedral Backdrop covering X=[176..204], Y=[29..49] with recessed tapestry niche
            var backdropSprite = LoadVaultASprite("VaultA_CathedralBackdrop.png");
            PlaceVaultASprite(artRoot, "VaultA_CathedralBackdrop", backdropSprite, mat, bgLayerId, -19, new Vector3(190.0f, VaultAGroundedY(backdropSprite, 29f), 0f), Color.white);

            // 2. High Gothic Stained-Glass Rose Skylight crowning the centerpiece arch (unlit luminous daylight)
            PlaceVaultASprite(artRoot, "VaultA_Skylight", LoadVaultASprite("VaultA_SunArchWindow.png"), unlitMat, bgLayerId, -16, new Vector3(190.0f, 46.0f, 0f), Color.white);

            // 3. Four Towering Floor-to-Ceiling 24-PPU Sandstone Columns with creeping ivy (Y=[29..49], strictly 1:1 scale)
            var colSprite = LoadVaultASprite("VaultA_SandstoneColumn.png");
            float colY = VaultAGroundedY(colSprite, 29f);
            PlaceVaultASprite(artRoot, "VaultA_Column_FarWest", colSprite, mat, bgLayerId, -14, new Vector3(176.5f, colY, 0f), new Color(0.94f, 0.91f, 0.87f, 1f));
            PlaceVaultASprite(artRoot, "VaultA_Column_West", colSprite, mat, bgLayerId, -14, new Vector3(182.2f, colY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Column_East", colSprite, mat, bgLayerId, -14, new Vector3(197.8f, colY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Column_FarEast", colSprite, mat, bgLayerId, -14, new Vector3(203.5f, colY, 0f), new Color(0.94f, 0.91f, 0.87f, 1f));

            // 4. Flanking Royal Crimson & Gold Heraldic Banners (chains anchored cleanly under upper rose garlands)
            var bannerSprite = LoadVaultASprite("VaultA_RoyalBanner.png");
            PlaceVaultASprite(artRoot, "VaultA_Banner_West", bannerSprite, mat, bgLayerId, -13, new Vector3(184.4f, 41.2f, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Banner_East", bannerSprite, mat, bgLayerId, -13, new Vector3(195.6f, 41.2f, 0f), Color.white);

            // 5. True 2D Side-View Stepped Sandstone & Crimson-Velvet Royal Sanctuary Dais centered beneath tapestry
            var daisSprite = LoadVaultASprite("VaultA_AltarDais.png");
            PlaceVaultASprite(artRoot, "VaultA_AltarDais", daisSprite, mat, bgLayerId, -13, new Vector3(190.0f, VaultAGroundedY(daisSprite, 29f), 0f), Color.white);

            // 6. HERO FULL-RES LOSSLESS ROYAL TAPESTRY (1082x1454 @ 135 PPU = 8.01u x 10.77u, centered at (190.0, 37.6))
            PlaceVaultASprite(artRoot, "WallTapestry_04", LoadVaultASprite("WallTapestry_04.png"), mat, bgLayerId, -12, new Vector3(190.0f, 37.6f, 0f), Color.white);

            // 7. Lush Sunlit Ivy & Blooming Ivory/Crimson Rose Garlands draping arches & ceiling corners (1:1 pixel scale)
            var ivySprite = LoadVaultASprite("VaultA_HangingIvy.png");
            float ceilIvyY = VaultACeilingY(ivySprite, 49f);
            PlaceVaultASprite(artRoot, "VaultA_Ivy_TopL", ivySprite, mat, bgLayerId, -11, new Vector3(184.8f, 45.0f, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Ivy_TopR", ivySprite, mat, bgLayerId, -11, new Vector3(195.2f, 45.0f, 0f), Color.white, new Vector3(-1f, 1f, 1f));
            PlaceVaultASprite(artRoot, "VaultA_Ivy_CeilW", ivySprite, mat, bgLayerId, -11, new Vector3(179.5f, ceilIvyY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Ivy_CeilE", ivySprite, mat, bgLayerId, -11, new Vector3(200.5f, ceilIvyY, 0f), Color.white, new Vector3(-1f, 1f, 1f));

            // 8. Twin Antique 5-Branch Gilded-Brass Candelabras flanking the royal dais (grounded flush at y=29)
            var candSprite = LoadVaultASprite("VaultA_Candelabra.png");
            float candY = VaultAGroundedY(candSprite, 29f);
            PlaceVaultASprite(artRoot, "VaultA_Candelabra_W", candSprite, mat, bgLayerId, -10, new Vector3(184.6f, candY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Candelabra_E", candSprite, mat, bgLayerId, -10, new Vector3(195.4f, candY, 0f), Color.white);

            // 9. Seamlessly Tileable 24-PPU Crimson Velvet & Gold Brocade Runner extending from entrance to dais
            var carpetSprite = LoadVaultASprite("VaultA_RoyalCarpet.png");
            float carpetY = VaultAGroundedY(carpetSprite, 29f, sinkUnits: 2f / 24f);
            for (float cx = 180.0f; cx <= 184.0f; cx += 4.0f)
                PlaceVaultASprite(artRoot, $"VaultA_Carpet_{cx:F0}", carpetSprite, mat, groundLayerId, -2, new Vector3(cx, carpetY, 0f), Color.white);

            // 10. Sunlit Moss & Wildflower Clusters grounded flush along cracked nave floor
            var mossSprite = LoadVaultASprite("VaultA_MossFlowers.png");
            float mossY = VaultAGroundedY(mossSprite, 29f);
            foreach (float mx in new[] { 179.6f, 183.4f, 196.6f, 200.9f })
                PlaceVaultASprite(artRoot, $"VaultA_Flora_{mx:F1}", mossSprite, mat, groundLayerId, -1, new Vector3(mx, mossY, 0f), Color.white);

            // 11. Carved Gothic Sandstone Relic Plinths beneath the 2 bonus scrolls (x=199.6 & 202.3, grounded flush at y=29)
            var plinthSprite = LoadVaultASprite("VaultA_StonePlinth.png");
            float plinthY = VaultAGroundedY(plinthSprite, 29f);
            PlaceVaultASprite(artRoot, "VaultA_Plinth_1", plinthSprite, mat, bgLayerId, -9, new Vector3(199.6f, plinthY, 0f), Color.white);
            PlaceVaultASprite(artRoot, "VaultA_Plinth_2", plinthSprite, mat, bgLayerId, -9, new Vector3(202.3f, plinthY, 0f), Color.white);

            // 12. Return Fissure Visual inside VaultA west wall (x=178.2, grounded flush at y=29)
            var returnFissureSprite = LoadVaultASprite("VaultA_DarkFissure.png");
            PlaceVaultASprite(artRoot, "VaultA_ReturnFissure", returnFissureSprite, mat, bgLayerId, -9, new Vector3(178.2f, VaultAGroundedY(returnFissureSprite, 29f), 0f), Color.white);

            // 13. Bayer-Dithered 24-PPU Golden Volumetric Sunbeam Shafts (strictly 1:1 / mirror scale; subtle over tapestry)
            var sunbeamSprite = LoadVaultASprite("VaultA_SunbeamShaft.png");
            PlaceVaultASprite(artRoot, "VaultA_GodrayMain", sunbeamSprite, unlitMat, vfxLayerId, 2, new Vector3(188.8f, 39.2f, 0f), new Color(1f, 0.95f, 0.80f, 0.48f));
            PlaceVaultASprite(artRoot, "VaultA_GodrayAccent", sunbeamSprite, unlitMat, vfxLayerId, 2, new Vector3(191.6f, 39.2f, 0f), new Color(1f, 0.93f, 0.76f, 0.34f), new Vector3(-1f, 1f, 1f));

            // 14. Rich Warm Sunlit Cathedral Lighting (isolated inside Room_VaultA; never touches Global Light 2D)
            AddVaultAPointLight(artRoot, "VaultA_SunFill_Center", new Vector3(190.0f, 40.5f, 0f), new Color(1.00f, 0.94f, 0.80f, 1f), 1.38f, 5.5f, 19.5f, 0.42f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_TapestryHalo", new Vector3(190.0f, 37.6f, 0f), new Color(1.00f, 0.96f, 0.88f, 1f), 0.75f, 4.2f, 9.5f, 0.48f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_SunFill_West", new Vector3(180.2f, 35.0f, 0f), new Color(1.00f, 0.91f, 0.74f, 1f), 0.95f, 2.8f, 13.0f, 0.50f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_SunFill_East", new Vector3(200.5f, 34.0f, 0f), new Color(1.00f, 0.91f, 0.74f, 1f), 0.98f, 2.8f, 13.0f, 0.50f, flicker: false, seed: 0f);
            AddVaultAPointLight(artRoot, "VaultA_CandleLight_W", new Vector3(184.6f, 33.4f, 0f), new Color(1.00f, 0.78f, 0.40f, 1f), 1.15f, 0.9f, 6.8f, 0.60f, flicker: true, seed: 1.7f);
            AddVaultAPointLight(artRoot, "VaultA_CandleLight_E", new Vector3(195.4f, 33.4f, 0f), new Color(1.00f, 0.78f, 0.40f, 1f), 1.15f, 0.9f, 6.8f, 0.60f, flicker: true, seed: 4.3f);

            // 15. Atmospheric Golden Dust Motes, Drifting Rose Petals & Tiny Rising Candle Embers
            CreateVaultAAmbientParticles(artRoot, "VaultA_SunMotes", particlesUnlit, vfxLayerId, new Vector3(190.0f, 39.0f, 0f), new Vector3(22f, 14f, 0.1f), new Color(1f, 0.94f, 0.72f, 0.58f), 0.085f, 16f);
            CreateVaultAAmbientParticles(artRoot, "VaultA_Petals", particlesUnlit, vfxLayerId, new Vector3(190.0f, 45.2f, 0f), new Vector3(18f, 3.5f, 0.1f), new Color(0.92f, 0.52f, 0.56f, 0.72f), 0.13f, 6.0f);
            CreateVaultAAmbientParticles(artRoot, "VaultA_CandleEmbers_W", particlesUnlit, vfxLayerId, new Vector3(184.6f, 33.6f, 0f), new Vector3(1.6f, 0.5f, 0.1f), new Color(1f, 0.84f, 0.42f, 0.78f), 0.06f, 5.5f, rising: true);
            CreateVaultAAmbientParticles(artRoot, "VaultA_CandleEmbers_E", particlesUnlit, vfxLayerId, new Vector3(195.4f, 33.6f, 0f), new Vector3(1.6f, 0.5f, 0.1f), new Color(1f, 0.84f, 0.42f, 0.78f), 0.06f, 5.5f, rising: true);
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

            // 3. Dedicated Sanctuary Felt-Piano AudioSource
            var chamberAudioGo = CreateChild(interactionsRoot, "VaultA_ChamberAudio");
            var chamberAudio = chamberAudioGo.AddComponent<AudioSource>();
            chamberAudio.playOnAwake = false;
            chamberAudio.loop = true;
            chamberAudio.spatialBlend = 0f;
            chamberAudio.volume = 0f;
            var pianoClip = AssetDatabase.LoadAssetAtPath<AudioClip>(VaultAAudioPath);
            if (pianoClip == null)
                throw new InvalidOperationException("Missing VaultA piano clip at: " + VaultAAudioPath);
            chamberAudio.clip = pianoClip;

            // 4. I24_VaultA_Inscription (under tapestry center, unlocked only after framing sequence)
            var inscription = CreateVaultAInscription(interactionsRoot, runController, playerCtrl, playerHealth, playerCol, inputActions);

            // 5. VaultA_FramingSequence (one-shot trigger at x=183.5 -> slow walk to 188.8 + camera pan/zoom to (190.0, 37.6))
            var gameplayCanvas = playerHudGo.GetComponent<Canvas>() ?? playerHudGo.GetComponentInChildren<Canvas>(true);
            var scrollPres = UnityEngine.Object.FindAnyObjectByType<ScrollPickupPresentation>(FindObjectsInactive.Include);
            GameObject statsStrip = scrollPres != null
                ? new SerializedObject(scrollPres).FindProperty("_statsStrip")?.objectReferenceValue as GameObject
                : null;
            var framingSeq = CreateVaultAFramingSequence(
                interactionsRoot, runController, playerCtrl, playerHealth, playerCol, camFollow, fader, chamberAudio, gameplayCanvas, statsStrip, inscription);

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
                startsUnlocked: false);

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
                startsUnlocked: true);

            // 7. I22_WallA_Masonry on Room A West Wall (x=0, behind spawn & Art_A_Bed)
            CreateRoomACrackedMasonry(interactionsRoot, entryPassage, spriteLit, particlesUnlit);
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
            InputActionAsset inputActions)
        {
            var root = CreateChild(parent, "I24_VaultA_Inscription");
            root.transform.position = new Vector3(190.0f, 29f, 0f);

            var trigger = root.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, 1.2f);
            trigger.size = new Vector2(3.5f, 2.4f);

            var promptGo = CreateChild(root, "PromptIndicator");
            var promptGroup = BuildVaultAPromptBadge(promptGo, "E", "Quan sát", 246f);
            promptGo.transform.localPosition = new Vector3(0f, 2.35f, 0f);
            promptGo.SetActive(false);

            var bannerGo = CreateChild(root, "InscriptionBanner");
            var bannerGroup = BuildVaultAInscriptionBanner(bannerGo, VaultAInscriptionTitle, VaultAInscriptionBody, out Text titleText, out Text bodyText);
            bannerGo.transform.localPosition = new Vector3(0f, 1.85f, 0f);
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
            so.FindProperty("_targetAudioVolume").floatValue = 0.58f;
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
            bool startsUnlocked)
        {
            var root = CreateChild(parent, name);
            root.transform.position = new Vector3(floorPos.x, floorPos.y, 0f);

            var trigger = root.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.offset = new Vector2(0f, triggerSize.y * 0.5f);
            trigger.size = triggerSize;

            var promptGo = CreateChild(root, "PromptIndicator");
            var promptGroup = BuildVaultAPromptBadge(promptGo, keyGlyph, actionLabel, promptWidth);
            promptGo.transform.localPosition = new Vector3(0f, 2.55f, 0f);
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
            so.FindProperty("_chamberAudioVolume").floatValue = 0.58f;
            so.FindProperty("_framingSequence").objectReferenceValue = framingSequence;
            so.FindProperty("_startsUnlocked").boolValue = startsUnlocked;
            so.FindProperty("_fadeDuration").floatValue = 0.35f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return passage;
        }

        private static void CreateRoomACrackedMasonry(
            GameObject parent,
            PassageTransition entryPassage,
            Material spriteLit,
            Material particlesUnlit)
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
            canvasRect.sizeDelta = new Vector2(width, 52f);
            canvasRect.localScale = Vector3.one * 0.0125f;

            // 1. Offset drop shadow for high-contrast lift over sunlit sandstone
            RectTransform shadowRect = CreateVaultAUiRect("DropShadow", targetGo.transform);
            StretchVaultARect(shadowRect, 2f, -2f, -2f, 2f);
            AddVaultAUiImage(shadowRect.gameObject, VaultAUiPromptShadow);

            // 2. Tarnished-gold outer frame (2px) -> iron bevel (2px) -> obsidian fill
            RectTransform outerFrame = CreateVaultAUiRect("OuterGoldFrame", targetGo.transform);
            StretchVaultARect(outerFrame, 0f, 0f, 0f, 0f);
            AddVaultAUiImage(outerFrame.gameObject, VaultAUiGold);

            RectTransform ironBevel = CreateVaultAUiRect("InnerIronBevel", targetGo.transform);
            StretchVaultARect(ironBevel, 2f, 2f, 2f, 2f);
            AddVaultAUiImage(ironBevel.gameObject, VaultAUiIron);

            RectTransform obsidianFill = CreateVaultAUiRect("ObsidianFill", targetGo.transform);
            StretchVaultARect(obsidianFill, 4f, 4f, 4f, 4f);
            AddVaultAUiImage(obsidianFill.gameObject, VaultAUiObsidianPrompt);

            // 3. Left/right midpoint gold-and-crimson diamond ornaments matching DarkFantasyHud
            AddVaultADiamondOrnament(canvasRect, "OrnamentLeft", new Vector2(0f, 0.5f), 8f, 4f);
            AddVaultADiamondOrnament(canvasRect, "OrnamentRight", new Vector2(1f, 0.5f), 8f, 4f);

            // 4. Left-docked [E] keycap plate (32x32 iron fill + 2px bright-gold rim)
            RectTransform keycap = CreateVaultAUiRect("KeycapPlate", targetGo.transform);
            keycap.anchorMin = new Vector2(0f, 0.5f);
            keycap.anchorMax = new Vector2(0f, 0.5f);
            keycap.pivot = new Vector2(0f, 0.5f);
            keycap.anchoredPosition = new Vector2(12f, 0f);
            keycap.sizeDelta = new Vector2(32f, 32f);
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
                20,
                FontStyle.Bold,
                VaultAUiBrightGold,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Overflow,
                VerticalWrapMode.Overflow,
                1.0f,
                new Vector2(1.2f, -1.2f));
            keyText.raycastTarget = false;

            // 5. Vietnamese action verb in curated display serif
            RectTransform labelRect = CreateVaultAUiRect("ActionLabel", targetGo.transform);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(52f, 4f);
            labelRect.offsetMax = new Vector2(-14f, -4f);
            AddVaultAUiText(
                labelRect.gameObject,
                displayFont,
                actionLabel,
                23,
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
            canvasRect.sizeDelta = new Vector2(640f, 186f);
            canvasRect.localScale = Vector3.one * 0.0125f;

            // 1. Offset drop shadow
            RectTransform shadowRect = CreateVaultAUiRect("DropShadow", targetGo.transform);
            StretchVaultARect(shadowRect, 4f, -4f, -4f, 4f);
            AddVaultAUiImage(shadowRect.gameObject, VaultAUiBannerShadow);

            // 2. Tarnished-gold outer border (3px) -> iron bevel (3px) -> obsidian fill
            RectTransform outerFrame = CreateVaultAUiRect("OuterGoldFrame", targetGo.transform);
            StretchVaultARect(outerFrame, 0f, 0f, 0f, 0f);
            AddVaultAUiImage(outerFrame.gameObject, VaultAUiGold);

            RectTransform ironBevel = CreateVaultAUiRect("InnerIronBevel", targetGo.transform);
            StretchVaultARect(ironBevel, 3f, 3f, 3f, 3f);
            AddVaultAUiImage(ironBevel.gameObject, VaultAUiIron);

            RectTransform obsidianFill = CreateVaultAUiRect("ObsidianFill", targetGo.transform);
            StretchVaultARect(obsidianFill, 6f, 6f, 6f, 6f);
            AddVaultAUiImage(obsidianFill.gameObject, VaultAUiObsidianBanner);

            // 3. Hollow 1px inner gold filigree hairline at 10px inset
            RectTransform filigreeRoot = CreateVaultAUiRect("InnerFiligreeLine", targetGo.transform);
            StretchVaultARect(filigreeRoot, 10f, 10f, 10f, 10f);
            AddVaultAFiligreeBorder(filigreeRoot, VaultAUiGoldFiligree, 1f);

            // 4. Four corner diamonds (10x10) + top-center crest diamond (12x12)
            AddVaultADiamondOrnament(canvasRect, "CornerTopLeft", new Vector2(0f, 1f), 10f, 4f);
            AddVaultADiamondOrnament(canvasRect, "CornerTopRight", new Vector2(1f, 1f), 10f, 4f);
            AddVaultADiamondOrnament(canvasRect, "CornerBottomLeft", new Vector2(0f, 0f), 10f, 4f);
            AddVaultADiamondOrnament(canvasRect, "CornerBottomRight", new Vector2(1f, 0f), 10f, 4f);
            AddVaultADiamondOrnament(canvasRect, "TopCrestDiamond", new Vector2(0.5f, 1f), 12f, 5f);

            // 5. Gold display title header
            RectTransform titleRect = CreateVaultAUiRect("TitleText", targetGo.transform);
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0.5f, 1f);
            titleRect.anchoredPosition = new Vector2(0f, -16f);
            titleRect.sizeDelta = new Vector2(-52f, 34f);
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

            // 6. Ornamental 2px tarnished-gold divider rule + central diamond
            RectTransform dividerRect = CreateVaultAUiRect("DividerRule", targetGo.transform);
            dividerRect.anchorMin = new Vector2(0.5f, 1f);
            dividerRect.anchorMax = new Vector2(0.5f, 1f);
            dividerRect.pivot = new Vector2(0.5f, 0.5f);
            dividerRect.anchoredPosition = new Vector2(0f, -55f);
            dividerRect.sizeDelta = new Vector2(380f, 2f);
            AddVaultAUiImage(dividerRect.gameObject, VaultAUiGold);
            AddVaultADiamondOrnament(dividerRect, "DividerDiamond", new Vector2(0.5f, 0.5f), 8f, 3f);

            // 7. Vietnamese quote body with generous lineSpacing (1.24f) for stacked diacritics
            RectTransform bodyRect = CreateVaultAUiRect("LoreText", targetGo.transform);
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.offsetMin = new Vector2(26f, 34f);
            bodyRect.offsetMax = new Vector2(-26f, -64f);
            bodyText = AddVaultAUiText(
                bodyRect.gameObject,
                bodyFont,
                body,
                20,
                FontStyle.Normal,
                VaultAUiBone,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Wrap,
                VerticalWrapMode.Overflow,
                1.24f,
                new Vector2(1.2f, -1.2f));

            // 8. Subtle bottom dismiss hint
            RectTransform hintRect = CreateVaultAUiRect("DismissHint", targetGo.transform);
            hintRect.anchorMin = new Vector2(0f, 0f);
            hintRect.anchorMax = new Vector2(1f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 12f);
            hintRect.sizeDelta = new Vector2(-48f, 20f);
            AddVaultAUiText(
                hintRect.gameObject,
                bodyFont,
                VaultAInscriptionDismissHint,
                14,
                FontStyle.Normal,
                VaultAUiMuted,
                TextAnchor.MiddleCenter,
                HorizontalWrapMode.Overflow,
                VerticalWrapMode.Overflow,
                1.0f,
                new Vector2(1.0f, -1.0f));

            return group;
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

        private static void AddVaultAFiligreeBorder(RectTransform parent, Color color, float thickness)
        {
            RectTransform top = CreateVaultAUiRect("FiligreeTop", parent);
            top.anchorMin = new Vector2(0f, 1f);
            top.anchorMax = new Vector2(1f, 1f);
            top.pivot = new Vector2(0.5f, 1f);
            top.anchoredPosition = Vector2.zero;
            top.sizeDelta = new Vector2(0f, thickness);
            AddVaultAUiImage(top.gameObject, color);

            RectTransform bottom = CreateVaultAUiRect("FiligreeBottom", parent);
            bottom.anchorMin = new Vector2(0f, 0f);
            bottom.anchorMax = new Vector2(1f, 0f);
            bottom.pivot = new Vector2(0.5f, 0f);
            bottom.anchoredPosition = Vector2.zero;
            bottom.sizeDelta = new Vector2(0f, thickness);
            AddVaultAUiImage(bottom.gameObject, color);

            RectTransform left = CreateVaultAUiRect("FiligreeLeft", parent);
            left.anchorMin = new Vector2(0f, 0f);
            left.anchorMax = new Vector2(0f, 1f);
            left.pivot = new Vector2(0f, 0.5f);
            left.anchoredPosition = Vector2.zero;
            left.sizeDelta = new Vector2(thickness, 0f);
            AddVaultAUiImage(left.gameObject, color);

            RectTransform right = CreateVaultAUiRect("FiligreeRight", parent);
            right.anchorMin = new Vector2(1f, 0f);
            right.anchorMax = new Vector2(1f, 1f);
            right.pivot = new Vector2(1f, 0.5f);
            right.anchoredPosition = Vector2.zero;
            right.sizeDelta = new Vector2(thickness, 0f);
            AddVaultAUiImage(right.gameObject, color);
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
            float seed)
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
            ConfigureGameplayPointLight(light, enableVolumetric: false, volumeIntensity: 0f, addFlicker: flicker, phaseSeed: seed);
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
            bool rising = false)
        {
            var go = CreateChild(parent, name);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.startLifetime = rising ? new ParticleSystem.MinMaxCurve(1.4f, 2.8f) : new ParticleSystem.MinMaxCurve(4.0f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size * 1.2f);
            main.gravityModifier = rising ? -0.05f : 0.03f;
            main.startColor = color;
            var em = ps.emission;
            em.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = boxSize;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.18f, 0.25f);
            vel.y = rising ? new ParticleSystem.MinMaxCurve(0.28f, 0.65f) : new ParticleSystem.MinMaxCurve(-0.35f, -0.08f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = particlesUnlit;
            rend.sortingLayerID = vfxLayerId;
            rend.sortingOrder = 5;
        }
    }
}
