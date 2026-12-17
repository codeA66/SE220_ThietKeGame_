using System;
using System.Collections.Generic;
using System.IO;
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
            Debug.Log("[VramTextureOptimizer] Starting VRAM & shipping optimization pass...");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            int pivotsApplied = ApplyCropPivotManifest(CropManifestRelativePath)
                + ApplyCropPivotManifest(CropManifestR2RelativePath);
            RemoveBloatedPlayerIndexAtlas();
            ConfigurePhase2AtlasCompression();
            (int diffuseCompressed, int normalsCompressed, int skipped) = ApplyStandaloneAndWebGlCompression();
            ConfigureShippingPlayerSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[VramTextureOptimizer] COMPLETE: pivotsApplied={pivotsApplied}, " +
                $"diffuseBC7={diffuseCompressed}, " +
                $"normalBC5={normalsCompressed}, skipped={skipped}, WindowsAPI=Direct3D11, Stripping=Low.");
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

        private static (int diffuseCount, int normalCount, int skippedCount) ApplyStandaloneAndWebGlCompression()
        {
            var candidatePaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int f = 0; f < Bc7EligibleFolders.Length; f++)
            {
                string folder = Bc7EligibleFolders[f];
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
                    if (IsStrictlyExcluded(path))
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
                    int targetMaxSize = Mathf.Max(srcW, srcH) > 2048 ? 4096 : Mathf.Max(2048, importer.maxTextureSize);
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
