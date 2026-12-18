using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeadCells.Tools.Editor
{
    /// <summary>
    /// Configures all Dead Cells v35 UI chrome, stat scroll emblems, and menu flame/ember VFX PNGs
    /// extracted by tools/ExtractDeadCellsUiAssets.py into crisp uGUI Sprites (9-slice borders,
    /// Point/UI filtering, mipmapEnabled = false, FullRect mesh, RGBA32 quality).
    /// </summary>
    public static class DeadCellsUiAssetImporter
    {
        public const string ExtractedRoot = "Assets/_Project/Art/UI/DeadCellsExtracted";
        public const string ResourcesDir = ExtractedRoot + "/Resources/DeadCellsUi";
        public const string ManifestPath = ExtractedRoot + "/deadcells-ui-manifest.json";

        [Serializable]
        private sealed class Manifest
        {
            public int schemaVersion;
            public SpriteEntry[] sprites;
        }

        [Serializable]
        private sealed class SpriteEntry
        {
            public string file;
            public string resource;
            public string category;
            public int width;
            public int height;
            public string filter;
            public int[] border;
        }

        [MenuItem("Tools/DeadCells/UI/Import Extracted Dead Cells UI Assets")]
        public static void ImportAll()
        {
            if (!Directory.Exists(ResourcesDir))
            {
                Debug.LogWarning($"[DeadCellsUiAssetImporter] Directory not found: {ResourcesDir}");
                return;
            }

            var manifestByFile = LoadManifestLookup();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string[] pngFiles = Directory.GetFiles(ResourcesDir, "*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(pngFiles, StringComparer.OrdinalIgnoreCase);

            int configured = 0;
            int updated = 0;

            for (int i = 0; i < pngFiles.Length; i++)
            {
                string assetPath = pngFiles[i].Replace('\\', '/');
                string fileName = Path.GetFileName(assetPath);
                manifestByFile.TryGetValue(fileName, out SpriteEntry entry);

                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                    importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                }

                if (importer == null)
                {
                    Debug.LogWarning($"[DeadCellsUiAssetImporter] Missing TextureImporter for {assetPath}");
                    continue;
                }

                bool useBilinear = entry != null &&
                                   string.Equals(entry.filter, "Bilinear", StringComparison.OrdinalIgnoreCase);
                FilterMode targetFilter = useBilinear ? FilterMode.Bilinear : FilterMode.Point;
                Vector4 targetBorder = ResolveBorder(entry, fileName);

                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);

                TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");

                bool dirty =
                    importer.textureType != TextureImporterType.Sprite ||
                    importer.spriteImportMode != SpriteImportMode.Single ||
                    !Mathf.Approximately(importer.spritePixelsPerUnit, 100f) ||
                    importer.spriteBorder != targetBorder ||
                    importer.filterMode != targetFilter ||
                    importer.wrapMode != TextureWrapMode.Clamp ||
                    importer.mipmapEnabled ||
                    importer.isReadable ||
                    !importer.alphaIsTransparency ||
                    !importer.sRGBTexture ||
                    importer.npotScale != TextureImporterNPOTScale.None ||
                    importer.textureCompression != TextureImporterCompression.Uncompressed ||
                    importer.maxTextureSize != 2048 ||
                    settings.spriteMeshType != SpriteMeshType.FullRect ||
                    settings.spriteGenerateFallbackPhysicsShape ||
                    standalone.overridden ||
                    webgl.overridden;

                configured++;
                if (!dirty)
                    continue;

                settings.textureType = TextureImporterType.Sprite;
                settings.spriteMode = (int)SpriteImportMode.Single;
                settings.spritePixelsPerUnit = 100f;
                settings.spriteBorder = targetBorder;
                settings.filterMode = targetFilter;
                settings.wrapMode = TextureWrapMode.Clamp;
                settings.mipmapEnabled = false;
                settings.readable = false;
                settings.alphaIsTransparency = true;
                settings.sRGBTexture = true;
                settings.npotScale = TextureImporterNPOTScale.None;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spriteGenerateFallbackPhysicsShape = false;
                settings.spritePivot = new Vector2(0.5f, 0.5f);
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                importer.SetTextureSettings(settings);

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                importer.spriteBorder = targetBorder;
                importer.filterMode = targetFilter;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.isReadable = false;
                importer.alphaIsTransparency = true;
                importer.sRGBTexture = true;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 2048;

                standalone.overridden = false;
                importer.SetPlatformTextureSettings(standalone);
                webgl.overridden = false;
                importer.SetPlatformTextureSettings(webgl);

                importer.SaveAndReimport();
                updated++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[DeadCellsUiAssetImporter] ImportAll COMPLETE configured={configured} reimported={updated}");
        }

        private static Dictionary<string, SpriteEntry> LoadManifestLookup()
        {
            var map = new Dictionary<string, SpriteEntry>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(ManifestPath))
                return map;

            try
            {
                Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
                if (manifest?.sprites == null)
                    return map;

                for (int i = 0; i < manifest.sprites.Length; i++)
                {
                    SpriteEntry entry = manifest.sprites[i];
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.file))
                        map[entry.file] = entry;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DeadCellsUiAssetImporter] Failed reading manifest '{ManifestPath}': {ex.Message}");
            }

            return map;
        }

        private static Vector4 ResolveBorder(SpriteEntry entry, string fileName)
        {
            if (entry?.border != null && entry.border.Length == 4)
                return new Vector4(entry.border[0], entry.border[1], entry.border[2], entry.border[3]);

            return fileName switch
            {
                "dc_box_main.png" => new Vector4(3f, 3f, 3f, 3f),
                "dc_box_info.png" => new Vector4(5f, 5f, 5f, 5f),
                "dc_box_line.png" => new Vector4(4f, 3f, 4f, 3f),
                "dc_box_hud.png" => new Vector4(2f, 2f, 2f, 2f),
                "dc_box_select.png" => new Vector4(8f, 8f, 8f, 8f),
                "dc_box_select_red.png" => new Vector4(8f, 8f, 8f, 8f),
                "dc_box_select_tint.png" => new Vector4(8f, 8f, 8f, 8f),
                "dc_box_collector.png" => new Vector4(20f, 20f, 20f, 20f),
                "dc_box_validation.png" => new Vector4(8f, 8f, 8f, 8f),
                "dc_frame_bg.png" => new Vector4(8f, 6f, 8f, 6f),
                "dc_select_leftright.png" => new Vector4(18f, 4f, 18f, 4f),
                "dc_select_leftright_tint.png" => new Vector4(18f, 4f, 18f, 4f),
                "dc_select_mid.png" => new Vector4(18f, 4f, 18f, 4f),
                "dc_select_mid_tint.png" => new Vector4(18f, 4f, 18f, 4f),
                "dc_divider_line.png" => new Vector4(6f, 0f, 6f, 0f),
                "dc_divider_line_tint.png" => new Vector4(6f, 0f, 6f, 0f),
                _ => Vector4.zero
            };
        }
    }
}
