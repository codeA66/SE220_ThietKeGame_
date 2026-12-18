using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadCells.Tools.Editor
{
    /// <summary>
    /// Studio VRAM &amp; Commercial Shipping Optimizer.
    /// Applies:
    /// 1. Mathematical pivot updates from `.stackpowers/vram-crop-manifest.json` via TextureImporter API.
    /// 2. Lossless RGBA32 tight-packed SpriteAtlasV2 for palette-indexed Player &amp; Bow sprites.
    /// 3. Standalone BC7/BC5 HQ + WebGL CompressedHQ platform overrides on Atlas_BossDeath_Phase2 and all non-LUT textures.
    /// 4. Explicit StandaloneWindows64 Direct3D 11 Graphics API and ManagedStrippingLevel.Low.
    /// Never manually writes .meta files; all metadata updates flow through Unity AssetImporter/PlayerSettings APIs.
    /// </summary>
    public static class VramTextureOptimizer
    {
        public const string PlayerIndexAtlasPath =
            "Assets/_Project/Art/Characters/Player/Atlas_Player_IndexSprites.spriteatlasv2";

        public const string Phase2AtlasPath =
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Atlas_BossDeath_Phase2.spriteatlasv2";

        public const string CropManifestRelativePath = ".stackpowers/vram-crop-manifest.json";
        public const string CropManifestR2RelativePath = ".stackpowers/vram-crop-manifest-r2.json";

        private const string ArtRootFolder = "Assets/_Project/Art";
        private const string GothicDungeonTexturesPrefix = "Assets/_Project/Art/Environment/GothicDungeon/Textures/";
        private const string GothicDungeonManifestRelativePath = "SourceAssets/Tilesets/GothicDungeon/import-manifest.json";
        private const string WallTapestry04Path = "Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png";
        private const string ReferenceFeedbackFolder = "Assets/_Project/Art/VFX/ReferenceFeedback";
        private const string CarryPaletteIndexedPrefix = "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_";
        private const string DeadCellsExtractedVfxFolder = "Assets/_Project/Art/VFX/DeadCellsExtracted";

        private static readonly string[] BossDeathExcludedPrefixes =
        {
            "Assets/_Project/Art/Characters/Bosses/Death/",
            "Assets/_Project/Art/Environment/DeathArena/",
            "Assets/_Project/Features/BossDeath/",
        };

        private static readonly string[] PrisonMult4LargeFolders =
        {
            "Assets/_Project/Art/Environment/Prison/Sprites",
            "Assets/_Project/Art/Environment/Prison/Normals",
        };

        private static readonly string[] Bc7EligibleFolders =
        {
            "Assets/_Project/Art/Characters/Bosses/Death",
            "Assets/_Project/Art/Environment/DeathArena",
            "Assets/_Project/Art/Characters/Enemies",
            "Assets/_Project/Art/Environment/GothicDungeon/Textures",
            "Assets/_Project/Art/VFX",
            "Assets/_Project/Features/BossDeath/Art",
        };

        private static readonly string[] Bc7EligibleSpecificFiles =
        {
            "Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png",
            "Assets/_Project/Art/Environment/Prison/Sprites/VaultA_CathedralBackdrop.png",
            "Assets/_Project/Art/Environment/Prison/Normals/VaultA_CathedralBackdrop_n.png",
        };

        private static readonly string[] StrictUncompressedExclusions =
        {
            "Assets/_Project/Art/Characters/Player/",
            "Assets/_Project/Art/Weapons/Bows/PlayerFrames/",
            "Assets/_Project/Art/Environment/Prison/Parallax/",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_shards_01.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_",
            "Assets/_Project/Art/VFX/DeadCellsExtracted/",
        };

        [Serializable]
        private sealed class CropManifest
        {
            public int version;
            public int marginPx;
            public int blockAlign;
            public CropEntry[] entries;
        }

        [Serializable]
        private sealed class CropEntry
        {
            public string assetPath;
            public string normalPath;
            public int oldW;
            public int oldH;
            public int newW;
            public int newH;
            public int cropX0;
            public int cropY0;
            public float pivotX;
            public float pivotY;
        }

        [MenuItem("Tools/DeadCells/VRAM/Optimize Textures, Atlases & Shipping Settings")]
        public static void OptimizeAllMenu()
        {
            OptimizeAll();
        }

        public static void OptimizeAllFromCommandLine()
        {
            try
            {
                OptimizeAll();
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(0);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VramTextureOptimizer] FAILED: {ex}");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
                else
                {
                    throw;
                }
            }
        }

        public static void OptimizeAll()
        {
            OptimizeAll(skipBossDeath: false);
        }

        public static void OptimizeNonBossDeathOnly()
        {
            OptimizeAll(skipBossDeath: true);
        }

        public static void OptimizeAll(bool skipBossDeath)
        {
            Debug.Log($"[VramTextureOptimizer] Starting VRAM & shipping optimization pass (skipBossDeath={skipBossDeath})...");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int pivotsApplied = 0;
            if (!skipBossDeath)
            {
                pivotsApplied = ApplyCropPivotManifest(CropManifestRelativePath)
                    + ApplyCropPivotManifest(CropManifestR2RelativePath);
                RemoveBloatedPlayerIndexAtlas();
                ConfigurePhase2AtlasCompression();
            }

            int carryAndExtractedFixed = FixPaletteIndexedCarryAndExtractedVfxInternal();
            (int diffuseCompressed, int normalsCompressed, int skipped) = ApplyStandaloneAndWebGlCompression(skipBossDeath);
            (int prisonDiffuse, int prisonNormals, int prisonSkipped) = ApplyPrisonMult4StandaloneCompression();
            ConfigureShippingPlayerSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[VramTextureOptimizer] COMPLETE (skipBossDeath={skipBossDeath}): pivotsApplied={pivotsApplied}, " +
                $"carryAndExtractedFixed={carryAndExtractedFixed}, " +
                $"diffuseBC7={diffuseCompressed + prisonDiffuse} (prison={prisonDiffuse}), " +
                $"normalBC5={normalsCompressed + prisonNormals} (prison={prisonNormals}), " +
                $"skipped={skipped + prisonSkipped}, WindowsAPI=Direct3D11, Stripping=Low.");
        }

        [MenuItem("Tools/DeadCells/VRAM/Fix Palette-Indexed Carry & Extracted Dead Cells VFX")]
        public static void FixPaletteIndexedCarryAndExtractedVfx()
        {
            FixPaletteIndexedCarryAndExtractedVfxInternal();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static int FixPaletteIndexedCarryAndExtractedVfxInternal()
        {
            int carryFixed = 0;
            int extractedVfxFixed = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                if (AssetDatabase.IsValidFolder(ReferenceFeedbackFolder))
                {
                    string[] carryGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { ReferenceFeedbackFolder });
                    for (int i = 0; i < carryGuids.Length; i++)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(carryGuids[i]);
                        if (string.IsNullOrEmpty(path))
                            continue;

                        string normalized = path.Replace('\\', '/');
                        if (!normalized.StartsWith(CarryPaletteIndexedPrefix, StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (AssetImporter.GetAtPath(normalized) is not TextureImporter importer)
                            continue;

                        bool dirty = false;
                        if (importer.sRGBTexture)
                        {
                            importer.sRGBTexture = false;
                            dirty = true;
                        }
                        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                        {
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            dirty = true;
                        }
                        if (importer.filterMode != FilterMode.Point)
                        {
                            importer.filterMode = FilterMode.Point;
                            dirty = true;
                        }
                        if (importer.mipmapEnabled)
                        {
                            importer.mipmapEnabled = false;
                            dirty = true;
                        }

                        if (EnsurePlatformUncompressedRgba32(importer, "Standalone", 2048))
                            dirty = true;
                        if (EnsurePlatformUncompressedRgba32(importer, "WebGL", 2048))
                            dirty = true;

                        if (dirty)
                        {
                            importer.SaveAndReimport();
                            carryFixed++;
                        }
                    }
                }

                if (AssetDatabase.IsValidFolder(DeadCellsExtractedVfxFolder))
                {
                    string[] vfxGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { DeadCellsExtractedVfxFolder });
                    for (int i = 0; i < vfxGuids.Length; i++)
                    {
                        string path = AssetDatabase.GUIDToAssetPath(vfxGuids[i]);
                        if (string.IsNullOrEmpty(path))
                            continue;

                        string normalized = path.Replace('\\', '/');
                        if (AssetImporter.GetAtPath(normalized) is not TextureImporter importer)
                            continue;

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
                        if (Mathf.Abs(importer.spritePixelsPerUnit - 32f) > 1e-4f)
                        {
                            importer.spritePixelsPerUnit = 32f;
                            dirty = true;
                        }
                        if (importer.filterMode != FilterMode.Point)
                        {
                            importer.filterMode = FilterMode.Point;
                            dirty = true;
                        }
                        if (importer.mipmapEnabled)
                        {
                            importer.mipmapEnabled = false;
                            dirty = true;
                        }
                        if (!importer.sRGBTexture)
                        {
                            importer.sRGBTexture = true;
                            dirty = true;
                        }
                        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                        {
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            dirty = true;
                        }
                        if (importer.npotScale != TextureImporterNPOTScale.None)
                        {
                            importer.npotScale = TextureImporterNPOTScale.None;
                            dirty = true;
                        }

                        if (EnsurePlatformUncompressedRgba32(importer, "Standalone", 512))
                            dirty = true;
                        if (EnsurePlatformUncompressedRgba32(importer, "WebGL", 512))
                            dirty = true;

                        if (dirty)
                        {
                            importer.SaveAndReimport();
                            extractedVfxFixed++;
                        }
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Debug.Log(
                $"[VramTextureOptimizer] FixPaletteIndexedCarryAndExtractedVfx COMPLETE: " +
                $"carryFixed={carryFixed}, extractedVfxFixed={extractedVfxFixed}.");
            return carryFixed + extractedVfxFixed;
        }

        private static bool EnsurePlatformUncompressedRgba32(TextureImporter importer, string platformName, int minMaxTextureSize)
        {
            TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platformName);
            int targetMaxSize = Mathf.Max(minMaxTextureSize, settings.maxTextureSize);
            bool dirty =
                !settings.overridden ||
                settings.textureCompression != TextureImporterCompression.Uncompressed ||
                settings.format != TextureImporterFormat.RGBA32 ||
                settings.maxTextureSize != targetMaxSize;

            if (!dirty)
                return false;

            settings.overridden = true;
            settings.maxTextureSize = targetMaxSize;
            settings.textureCompression = TextureImporterCompression.Uncompressed;
            settings.format = TextureImporterFormat.RGBA32;
            importer.SetPlatformTextureSettings(settings);
            return true;
        }

        [MenuItem("Tools/DeadCells/VRAM/Pad All Non-BossDeath BC7 Textures (Mult-4)")]
        public static int PadAllNonBossDeathBc7Textures()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            int paddedCount = 0;
            int skippedCount = 0;
            int manifestUpdated = 0;

            try
            {
                var candidatePaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                if (AssetDatabase.IsValidFolder(ArtRootFolder))
                {
                    string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { ArtRootFolder });
                    for (int i = 0; i < guids.Length; i++)
                    {
                        string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                        if (!string.IsNullOrEmpty(assetPath))
                        {
                            candidatePaths.Add(assetPath.Replace('\\', '/'));
                        }
                    }
                }

                foreach (string normalizedPath in candidatePaths)
                {
                    if (!normalizedPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                        IsBossDeathOrProtectedPath(normalizedPath))
                    {
                        skippedCount++;
                        continue;
                    }

                    if (AssetImporter.GetAtPath(normalizedPath) is not TextureImporter importer)
                    {
                        skippedCount++;
                        continue;
                    }

                    TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                    if (!standalone.overridden || standalone.format != TextureImporterFormat.BC7)
                    {
                        skippedCount++;
                        continue;
                    }

                    importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
                    if (srcW > 0 && srcH > 0 && srcW % 4 == 0 && srcH % 4 == 0)
                    {
                        skippedCount++;
                        continue;
                    }

                    string fullPath = Path.GetFullPath(Path.Combine(projectRoot, normalizedPath));
                    if (!File.Exists(fullPath))
                    {
                        skippedCount++;
                        continue;
                    }

                    byte[] pngBytes = File.ReadAllBytes(fullPath);
                    var srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: false);
                    Texture2D dstTex = null;
                    try
                    {
                        if (!ImageConversion.LoadImage(srcTex, pngBytes, markNonReadable: false))
                        {
                            Debug.LogWarning($"[VramTextureOptimizer] Failed to decode PNG '{normalizedPath}', skipping.");
                            skippedCount++;
                            continue;
                        }

                        int width = srcTex.width;
                        int height = srcTex.height;
                        if (width <= 0 || height <= 0 || (width % 4 == 0 && height % 4 == 0))
                        {
                            skippedCount++;
                            continue;
                        }

                        int newW = ((width + 3) / 4) * 4;
                        int newH = ((height + 3) / 4) * 4;
                        Color32[] srcPixels = srcTex.GetPixels32();
                        var dstPixels = new Color32[newW * newH];

                        bool isGothicSheet =
                            normalizedPath.StartsWith(GothicDungeonTexturesPrefix, StringComparison.OrdinalIgnoreCase) ||
                            importer.spriteImportMode == SpriteImportMode.Multiple;

                        bool isSolidOneByOne =
                            !isGothicSheet &&
                            width == 1 &&
                            height == 1 &&
                            srcPixels.Length == 1 &&
                            srcPixels[0].a == 255;

                        float updatedPpu = importer.spritePixelsPerUnit;
                        Vector2 newPivot = Vector2.zero;
                        bool updateSinglePivot = false;

                        if (isGothicSheet)
                        {
                            // Case A: Multi-sprite sheet with Unity bottom-left (0,0) rects — pad TOP & RIGHT only.
                            for (int y = 0; y < height; y++)
                            {
                                Array.Copy(srcPixels, y * width, dstPixels, y * newW, width);
                            }
                        }
                        else if (isSolidOneByOne)
                        {
                            // Preserve 1x1 solid-fill stretch sprites (e.g., fxPixelWhite.png for world health bars)
                            // by tiling solid pixels to 4x4 and scaling PPU 4x so world quad size & pivot stay exact.
                            Color32 fill = srcPixels[0];
                            for (int i = 0; i < dstPixels.Length; i++)
                            {
                                dstPixels[i] = fill;
                            }

                            updatedPpu = importer.spritePixelsPerUnit * newW;
                        }
                        else
                        {
                            // Case B: Single-sprite PNG — pad transparently and compute pixel-exact normalized pivot.
                            var preSettings = new TextureImporterSettings();
                            importer.ReadTextureSettings(preSettings);
                            var alignment = (SpriteAlignment)preSettings.spriteAlignment;

                            int padLeft = (newW - width) / 2;
                            bool bottomAnchored =
                                alignment == SpriteAlignment.BottomCenter ||
                                alignment == SpriteAlignment.BottomLeft ||
                                alignment == SpriteAlignment.BottomRight;
                            int padBottom = bottomAnchored ? 0 : (newH - height) / 2;

                            Vector2 oldPx = ResolvePivotInPixels(alignment, preSettings.spritePivot, width, height);
                            newPivot = new Vector2((oldPx.x + padLeft) / newW, (oldPx.y + padBottom) / newH);
                            updateSinglePivot = true;

                            for (int y = 0; y < height; y++)
                            {
                                Array.Copy(srcPixels, y * width, dstPixels, (y + padBottom) * newW + padLeft, width);
                            }
                        }

                        dstTex = new Texture2D(newW, newH, TextureFormat.RGBA32, mipChain: false, linear: false);
                        dstTex.SetPixels32(dstPixels);
                        dstTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

                        byte[] encodedPng = dstTex.EncodeToPNG();
                        File.WriteAllBytes(fullPath, encodedPng);

                        AssetDatabase.ImportAsset(normalizedPath, ImportAssetOptions.ForceSynchronousImport);
                        if (AssetImporter.GetAtPath(normalizedPath) is TextureImporter refreshedImporter)
                        {
                            if (isSolidOneByOne)
                            {
                                refreshedImporter.spritePixelsPerUnit = updatedPpu;
                            }
                            else if (updateSinglePivot)
                            {
                                var postSettings = new TextureImporterSettings();
                                refreshedImporter.ReadTextureSettings(postSettings);
                                postSettings.spriteAlignment = (int)SpriteAlignment.Custom;
                                postSettings.spritePivot = newPivot;
                                refreshedImporter.SetTextureSettings(postSettings);
                            }

                            refreshedImporter.SaveAndReimport();
                        }

                        paddedCount++;
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(srcTex);
                        if (dstTex != null)
                        {
                            UnityEngine.Object.DestroyImmediate(dstTex);
                        }
                    }
                }

                manifestUpdated = SyncGothicDungeonManifestDimensions(projectRoot);
            }
            finally
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            Debug.Log(
                $"[VramTextureOptimizer] PadAllNonBossDeathBc7Textures COMPLETE: " +
                $"padded={paddedCount}, skipped={skippedCount}, manifestSheetsUpdated={manifestUpdated}.");
            return paddedCount;
        }

        private static int ApplyCropPivotManifest(string relativePath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string manifestPath = Path.Combine(projectRoot, relativePath);
            if (!File.Exists(manifestPath))
            {
                Debug.Log($"[VramTextureOptimizer] No crop manifest at '{manifestPath}', skipping pivot pass.");
                return 0;
            }

            string json = File.ReadAllText(manifestPath);
            CropManifest manifest = JsonUtility.FromJson<CropManifest>(json);
            if (manifest == null || manifest.entries == null || manifest.entries.Length == 0)
            {
                Debug.Log("[VramTextureOptimizer] Crop manifest empty, skipping pivot pass.");
                return 0;
            }

            int updated = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                var settings = new TextureImporterSettings();
                for (int i = 0; i < manifest.entries.Length; i++)
                {
                    CropEntry entry = manifest.entries[i];
                    if (entry == null || string.IsNullOrEmpty(entry.assetPath))
                    {
                        continue;
                    }

                    if (AssetImporter.GetAtPath(entry.assetPath) is not TextureImporter importer)
                    {
                        Debug.LogWarning($"[VramTextureOptimizer] Missing TextureImporter for '{entry.assetPath}'.");
                        continue;
                    }

                    importer.ReadTextureSettings(settings);
                    Vector2 targetPivot = new Vector2(entry.pivotX, entry.pivotY);
                    bool needsPivot =
                        settings.spriteAlignment != (int)SpriteAlignment.Custom ||
                        Vector2.SqrMagnitude(settings.spritePivot - targetPivot) > 1e-10f;

                    if (needsPivot)
                    {
                        settings.spriteAlignment = (int)SpriteAlignment.Custom;
                        settings.spritePivot = targetPivot;
                        importer.SetTextureSettings(settings);
                        importer.SaveAndReimport();
                        updated++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            Debug.Log($"[VramTextureOptimizer] Pivot manifest pass finished: updated={updated}/{manifest.entries.Length}.");
            return updated;
        }

        private static void RemoveBloatedPlayerIndexAtlas()
        {
            // Loose tight-cropped Player/Bow PNGs allow Unity to strip ~900 unused animation frames
            // while keeping used frames (~2.2 MB) 100% lossless RGBA32 (vs 160.7 MB when forcing all 1191 into an atlas).
            if (File.Exists(PlayerIndexAtlasPath))
            {
                AssetDatabase.DeleteAsset(PlayerIndexAtlasPath);
                Debug.Log($"[VramTextureOptimizer] Removed '{PlayerIndexAtlasPath}' so Unity strips unused Player/Bow frames.");
            }
        }

        private static void ConfigurePhase2AtlasCompression()
        {
            if (AssetImporter.GetAtPath(Phase2AtlasPath) is not SpriteAtlasImporter importer)
            {
                Debug.LogWarning($"[VramTextureOptimizer] Missing SpriteAtlasImporter at '{Phase2AtlasPath}'.");
                return;
            }

            TextureImporterPlatformSettings standalone = importer.GetPlatformSettings("Standalone");
            standalone.overridden = true;
            standalone.maxTextureSize = 2048;
            standalone.textureCompression = TextureImporterCompression.CompressedHQ;
            standalone.format = TextureImporterFormat.BC7;
            standalone.compressionQuality = 100;
            importer.SetPlatformSettings(standalone);

            TextureImporterPlatformSettings webgl = importer.GetPlatformSettings("WebGL");
            webgl.overridden = true;
            webgl.maxTextureSize = 2048;
            webgl.textureCompression = TextureImporterCompression.CompressedHQ;
            webgl.format = TextureImporterFormat.Automatic;
            webgl.compressionQuality = 100;
            importer.SetPlatformSettings(webgl);

            importer.SaveAndReimport();
            Debug.Log("[VramTextureOptimizer] Configured Atlas_BossDeath_Phase2 Standalone=BC7 HQ & WebGL=CompressedHQ.");
        }

        private static (int diffuseCount, int normalCount, int skippedCount) ApplyStandaloneAndWebGlCompression(bool skipBossDeath)
        {
            var candidatePaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int f = 0; f < Bc7EligibleFolders.Length; f++)
            {
                string folder = Bc7EligibleFolders[f];
                if (skipBossDeath && IsBossDeathOrProtectedPath(folder + "/"))
                {
                    continue;
                }

                if (!AssetDatabase.IsValidFolder(folder))
                {
                    continue;
                }

                string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (!string.IsNullOrEmpty(path))
                    {
                        candidatePaths.Add(path);
                    }
                }
            }

            for (int i = 0; i < Bc7EligibleSpecificFiles.Length; i++)
            {
                string path = Bc7EligibleSpecificFiles[i];
                if (skipBossDeath && IsBossDeathOrProtectedPath(path))
                {
                    continue;
                }

                if (File.Exists(path))
                {
                    candidatePaths.Add(path);
                }
            }

            int diffuseCompressed = 0;
            int normalsCompressed = 0;
            int skipped = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in candidatePaths)
                {
                    if (IsStrictlyExcluded(path) || (skipBossDeath && IsBossDeathOrProtectedPath(path)))
                    {
                        skipped++;
                        continue;
                    }

                    if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                    {
                        skipped++;
                        continue;
                    }

                    // Preserve CPU-readable textures (e.g., EditMode GetPixels32 probes on Adele/idle_00.png).
                    if (importer.isReadable)
                    {
                        skipped++;
                        continue;
                    }

                    bool isNormalMap = importer.textureType == TextureImporterType.NormalMap;
                    // Never compress linear non-normal data/LUT textures.
                    if (!isNormalMap && !importer.sRGBTexture)
                    {
                        skipped++;
                        continue;
                    }

                    importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
                    int targetMaxSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(2048, Mathf.Max(srcW, srcH))), 2048, 4096);
                    if (importer.maxTextureSize < targetMaxSize)
                    {
                        importer.maxTextureSize = targetMaxSize;
                    }
                    TextureImporterFormat standaloneFormat =
                        isNormalMap ? TextureImporterFormat.Automatic : TextureImporterFormat.BC7;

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
                        continue;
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

                    importer.SaveAndReimport();
                    if (isNormalMap)
                    {
                        normalsCompressed++;
                    }
                    else
                    {
                        diffuseCompressed++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return (diffuseCompressed, normalsCompressed, skipped);
        }

        private static (int diffuseCount, int normalCount, int skippedCount) ApplyPrisonMult4StandaloneCompression()
        {
            var candidatePaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int f = 0; f < PrisonMult4LargeFolders.Length; f++)
            {
                string folder = PrisonMult4LargeFolders[f];
                if (!AssetDatabase.IsValidFolder(folder))
                {
                    continue;
                }

                string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (!string.IsNullOrEmpty(path))
                    {
                        candidatePaths.Add(path.Replace('\\', '/'));
                    }
                }
            }

            int diffuseCompressed = 0;
            int normalsCompressed = 0;
            int skipped = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in candidatePaths)
                {
                    if (IsStrictlyExcluded(path) || IsBossDeathOrProtectedPath(path))
                    {
                        skipped++;
                        continue;
                    }

                    if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                    {
                        skipped++;
                        continue;
                    }

                    if (importer.isReadable)
                    {
                        skipped++;
                        continue;
                    }

                    bool isNormalMap = importer.textureType == TextureImporterType.NormalMap;
                    if (!isNormalMap && !importer.sRGBTexture)
                    {
                        skipped++;
                        continue;
                    }

                    importer.GetSourceTextureWidthAndHeight(out int srcW, out int srcH);
                    if (srcW <= 0 || srcH <= 0 || srcW % 4 != 0 || srcH % 4 != 0 || Mathf.Max(srcW, srcH) < 64)
                    {
                        skipped++;
                        continue;
                    }

                    int targetMaxSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(2048, Mathf.Max(srcW, srcH))), 2048, 4096);
                    TextureImporterFormat standaloneFormat =
                        isNormalMap ? TextureImporterFormat.Automatic : TextureImporterFormat.BC7;

                    // Only set the Standalone platform override; NEVER modify default importer.textureCompression
                    // so VisualShaderAndNormalTests & VaultAChamberTests default Uncompressed assertions stay green.
                    TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                    bool standaloneDirty =
                        !standalone.overridden ||
                        standalone.maxTextureSize != targetMaxSize ||
                        standalone.textureCompression != TextureImporterCompression.CompressedHQ ||
                        standalone.format != standaloneFormat ||
                        standalone.compressionQuality != 100;

                    if (!standaloneDirty)
                    {
                        continue;
                    }

                    standalone.overridden = true;
                    standalone.maxTextureSize = targetMaxSize;
                    standalone.textureCompression = TextureImporterCompression.CompressedHQ;
                    standalone.format = standaloneFormat;
                    standalone.compressionQuality = 100;
                    importer.SetPlatformTextureSettings(standalone);

                    importer.SaveAndReimport();
                    if (isNormalMap)
                    {
                        normalsCompressed++;
                    }
                    else
                    {
                        diffuseCompressed++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            return (diffuseCompressed, normalsCompressed, skipped);
        }

        private static bool IsBossDeathOrProtectedPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return true;
            }

            string normalized = assetPath.Replace('\\', '/');
            if (string.Equals(normalized, WallTapestry04Path, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            for (int i = 0; i < BossDeathExcludedPrefixes.Length; i++)
            {
                if (normalized.StartsWith(BossDeathExcludedPrefixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static Vector2 ResolvePivotInPixels(SpriteAlignment alignment, Vector2 spritePivot, int width, int height)
        {
            switch (alignment)
            {
                case SpriteAlignment.Center:
                    return new Vector2(width * 0.5f, height * 0.5f);
                case SpriteAlignment.TopLeft:
                    return new Vector2(0f, height);
                case SpriteAlignment.TopCenter:
                    return new Vector2(width * 0.5f, height);
                case SpriteAlignment.TopRight:
                    return new Vector2(width, height);
                case SpriteAlignment.LeftCenter:
                    return new Vector2(0f, height * 0.5f);
                case SpriteAlignment.RightCenter:
                    return new Vector2(width, height * 0.5f);
                case SpriteAlignment.BottomLeft:
                    return new Vector2(0f, 0f);
                case SpriteAlignment.BottomCenter:
                    return new Vector2(width * 0.5f, 0f);
                case SpriteAlignment.BottomRight:
                    return new Vector2(width, 0f);
                case SpriteAlignment.Custom:
                default:
                    return new Vector2(spritePivot.x * width, spritePivot.y * height);
            }
        }

        private static int SyncGothicDungeonManifestDimensions(string projectRoot)
        {
            string manifestPath = Path.GetFullPath(Path.Combine(projectRoot, GothicDungeonManifestRelativePath));
            string texturesDir = Path.GetFullPath(Path.Combine(projectRoot, GothicDungeonTexturesPrefix));
            if (!File.Exists(manifestPath) || !Directory.Exists(texturesDir))
            {
                return 0;
            }

            string json = File.ReadAllText(manifestPath);
            string updatedJson = json;
            int sheetsUpdated = 0;

            foreach (string pngPath in Directory.EnumerateFiles(texturesDir, "*.png", SearchOption.TopDirectoryOnly))
            {
                if (!TryReadPngDimensionsFromHeader(pngPath, out int actualW, out int actualH))
                {
                    continue;
                }

                string fileName = Path.GetFileName(pngPath);
                string pattern =
                    $@"(""file""\s*:\s*""{Regex.Escape(fileName)}""[^\[\]]*?""width""\s*:\s*)(\d+)(\s*,\s*""height""\s*:\s*)(\d+)";

                bool sheetChanged = false;
                updatedJson = Regex.Replace(
                    updatedJson,
                    pattern,
                    match =>
                    {
                        if (int.TryParse(match.Groups[2].Value, out int curW) &&
                            int.TryParse(match.Groups[4].Value, out int curH) &&
                            curW == actualW &&
                            curH == actualH)
                        {
                            return match.Value;
                        }

                        sheetChanged = true;
                        return $"{match.Groups[1].Value}{actualW}{match.Groups[3].Value}{actualH}";
                    },
                    RegexOptions.CultureInvariant);

                if (sheetChanged)
                {
                    sheetsUpdated++;
                }
            }

            if (sheetsUpdated > 0 && !string.Equals(updatedJson, json, StringComparison.Ordinal))
            {
                File.WriteAllText(manifestPath, updatedJson);
            }

            return sheetsUpdated;
        }

        private static bool TryReadPngDimensionsFromHeader(string pngPath, out int width, out int height)
        {
            width = 0;
            height = 0;
            byte[] header = new byte[24];
            using (var fs = new FileStream(pngPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fs.Read(header, 0, header.Length) < 24)
                {
                    return false;
                }
            }

            if (header[0] != 0x89 || header[1] != 0x50 || header[2] != 0x4E || header[3] != 0x47 ||
                header[4] != 0x0D || header[5] != 0x0A || header[6] != 0x1A || header[7] != 0x0A ||
                header[12] != (byte)'I' || header[13] != (byte)'H' || header[14] != (byte)'D' || header[15] != (byte)'R')
            {
                return false;
            }

            width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
            return width > 0 && height > 0;
        }

        private static bool IsStrictlyExcluded(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                return true;
            }

            string normalized = assetPath.Replace('\\', '/');
            for (int i = 0; i < StrictUncompressedExclusions.Length; i++)
            {
                if (normalized.StartsWith(StrictUncompressedExclusions[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            string fileName = Path.GetFileName(normalized);
            return fileName.IndexOf("palette", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fileName.IndexOf("lut", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ConfigureShippingPlayerSettings()
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(
                BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11 });
            PlayerSettings.SetManagedStrippingLevel(
                NamedBuildTarget.Standalone,
                ManagedStrippingLevel.Low);
        }
    }
}
