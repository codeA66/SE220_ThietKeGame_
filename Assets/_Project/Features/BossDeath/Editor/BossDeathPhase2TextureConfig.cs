using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeadCells.BossDeath.Editor
{
    /// <summary>
    /// Scoped batchmode importer configurator for Boss Death Phase 2 textures.
    /// Avoids global AssetPostprocessor invalidation across the repository.
    /// </summary>
    public static class BossDeathPhase2TextureConfig
    {
        private const string Phase2ArtRoot = "Assets/_Project/Art/Characters/Bosses/Death/Phase2";
        private const float BossPixelsPerUnit = 32f;

        public static void ConfigurePhase2Textures()
        {
            if (!Directory.Exists(Phase2ArtRoot))
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing directory: {Phase2ArtRoot}");
                return;
            }

            string[] files = Directory.GetFiles(Phase2ArtRoot, "*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    string assetPath = files[i].Replace('\\', '/');
                    var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                    {
                        Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing TextureImporter for {assetPath}");
                        continue;
                    }

                    string fileName = Path.GetFileName(assetPath);
                    if (assetPath.EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase) ||
                        assetPath.EndsWith("_n.png", StringComparison.OrdinalIgnoreCase))
                    {
                        importer.textureType = TextureImporterType.NormalMap;
                        importer.convertToNormalmap = false;
                        importer.sRGBTexture = false;
                        importer.filterMode = FilterMode.Point;
                        importer.mipmapEnabled = false;
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        importer.npotScale = TextureImporterNPOTScale.None;
                        importer.SaveAndReimport();
                        continue;
                    }

                    if (string.Equals(fileName, "Pal_BossDeathP2_LUT.png", StringComparison.OrdinalIgnoreCase))
                    {
                        importer.textureType = TextureImporterType.Default;
                        importer.sRGBTexture = false;
                        importer.filterMode = FilterMode.Point;
                        importer.mipmapEnabled = false;
                        importer.wrapMode = TextureWrapMode.Clamp;
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        importer.npotScale = TextureImporterNPOTScale.None;
                        importer.SaveAndReimport();
                        continue;
                    }

                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = BossPixelsPerUnit;
                    importer.filterMode = FilterMode.Point;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.alphaIsTransparency = true;

                    var settings = new TextureImporterSettings();
                    importer.ReadTextureSettings(settings);
                    settings.spriteMode = (int)SpriteImportMode.Single;
                    settings.spritePixelsPerUnit = BossPixelsPerUnit;
                    settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
                    settings.spritePivot = new Vector2(0.5f, 0f);
                    settings.spriteGenerateFallbackPhysicsShape = false;
                    importer.SetTextureSettings(settings);

                    importer.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[BossDeathPhase2TextureConfig] Configured {files.Length} textures under {Phase2ArtRoot}.");
        }
    }
}
