using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace DeadCells.BossDeath.Editor
{
    /// <summary>
    /// Scoped batchmode importer configurator for Boss Death Phase 2 textures.
    /// Configures 32 PPU Point Uncompressed sprites with exact manifest grid SpriteRects,
    /// Linear Uncompressed NormalMaps bound as _NormalMap secondary textures, and Uncompressed LUT.
    /// Avoids global AssetPostprocessor invalidation across the repository.
    /// </summary>
    public static class BossDeathPhase2TextureConfig
    {
        private const string Phase2ArtRoot = "Assets/_Project/Art/Characters/Bosses/Death/Phase2";
        private const string NormalSecondaryName = "_NormalMap";
        private const float BossPixelsPerUnit = 32f;

        private readonly struct SheetSpec
        {
            public readonly string FileName;
            public readonly int CellWidth;
            public readonly int CellHeight;
            public readonly int Cols;
            public readonly int Rows;
            public readonly bool HasNormal;
            public readonly bool SRgbTexture;
            public readonly SpriteAlignment Alignment;
            public readonly Vector2 Pivot;

            public SheetSpec(
                string fileName,
                int cellWidth,
                int cellHeight,
                int cols,
                int rows,
                bool hasNormal,
                SpriteAlignment alignment,
                Vector2 pivot,
                bool sRgbTexture = true)
            {
                FileName = fileName;
                CellWidth = cellWidth;
                CellHeight = cellHeight;
                Cols = cols;
                Rows = rows;
                HasNormal = hasNormal;
                SRgbTexture = sRgbTexture;
                Alignment = alignment;
                Pivot = pivot;
            }
        }

        private static readonly SheetSpec[] ManifestSheets =
        {
            new SheetSpec("spr_bossdeath_p2_idle_01.png", 176, 312, 8, 1, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_move_01.png", 176, 312, 9, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_awaken_01.png", 176, 312, 8, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_dive_01.png", 240, 312, 7, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_spire_01.png", 176, 312, 7, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_blinkreap_01.png", 264, 312, 8, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_crossrend_01.png", 208, 312, 7, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_lance_01.png", 240, 312, 6, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_ult_overdrive_01.png", 208, 312, 8, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_stun_defeat_01.png", 176, 312, 9, 2, true, SpriteAlignment.BottomCenter, new Vector2(0.5f, 0f)),
            new SheetSpec("spr_bossdeath_p2_shards_01.png", 32, 48, 6, 1, true, SpriteAlignment.Center, new Vector2(0.5f, 0.5f), sRgbTexture: false),
            new SheetSpec("vfx_bossdeath_p2_slashes_01.png", 256, 160, 6, 2, false, SpriteAlignment.Center, new Vector2(0.5f, 0.5f)),
            new SheetSpec("vfx_bossdeath_p2_telegraphs_01.png", 128, 128, 4, 2, false, SpriteAlignment.Center, new Vector2(0.5f, 0.5f)),
            new SheetSpec("vfx_bossdeath_p2_judgement_01.png", 256, 256, 6, 2, false, SpriteAlignment.Center, new Vector2(0.5f, 0.5f)),
        };

        public static void ConfigurePhase2Textures()
        {
            if (!Directory.Exists(Phase2ArtRoot))
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing directory: {Phase2ArtRoot}");
                return;
            }

            // Pass 1: Normal maps and LUT
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < ManifestSheets.Length; i++)
                {
                    SheetSpec spec = ManifestSheets[i];
                    if (!spec.HasNormal)
                    {
                        continue;
                    }

                    string normPath = $"{Phase2ArtRoot}/{Path.GetFileNameWithoutExtension(spec.FileName)}_normal.png";
                    ConfigureNormalMap(normPath);
                }

                ConfigureLut($"{Phase2ArtRoot}/Pal_BossDeathP2_LUT.png");
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Pass 2: Grid-sliced sprite sheets + _NormalMap secondary texture bindings
            var dataProviderFactories = new SpriteDataProviderFactories();
            dataProviderFactories.Init();

            for (int i = 0; i < ManifestSheets.Length; i++)
            {
                SheetSpec spec = ManifestSheets[i];
                string sheetPath = $"{Phase2ArtRoot}/{spec.FileName}";
                Texture2D normalTex = null;
                if (spec.HasNormal)
                {
                    string normPath = $"{Phase2ArtRoot}/{Path.GetFileNameWithoutExtension(spec.FileName)}_normal.png";
                    normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
                }

                ConfigureSpriteSheet(sheetPath, spec, normalTex, dataProviderFactories);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[BossDeathPhase2TextureConfig] Configured {ManifestSheets.Length} sheets, normals, and LUT cleanly.");
        }

        private static void ConfigureNormalMap(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing normal importer: {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = false;
            standalone.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(standalone);

            importer.SaveAndReimport();
        }

        private static void ConfigureLut(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = true;
            standalone.textureCompression = TextureImporterCompression.Uncompressed;
            standalone.format = TextureImporterFormat.RGBA32;
            importer.SetPlatformTextureSettings(standalone);

            importer.SaveAndReimport();
        }

        private static void ConfigureSpriteSheet(
            string assetPath,
            SheetSpec spec,
            Texture2D normalTex,
            SpriteDataProviderFactories factories)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing sprite importer: {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.sRGBTexture = spec.SRgbTexture;
            importer.spritePixelsPerUnit = BossPixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = false;
            standalone.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(standalone);

            if (normalTex != null)
            {
                SecondarySpriteTexture[] existing = importer.secondarySpriteTextures ?? Array.Empty<SecondarySpriteTexture>();
                var updated = new List<SecondarySpriteTexture>(existing.Length + 1);
                for (int i = 0; i < existing.Length; i++)
                {
                    if (!string.Equals(existing[i].name, NormalSecondaryName, StringComparison.Ordinal))
                    {
                        updated.Add(existing[i]);
                    }
                }

                updated.Add(new SecondarySpriteTexture
                {
                    name = NormalSecondaryName,
                    texture = normalTex
                });
                importer.secondarySpriteTextures = updated.ToArray();
            }

            importer.SaveAndReimport();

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

            string stem = Path.GetFileNameWithoutExtension(spec.FileName);
            int total = spec.Cols * spec.Rows;
            var newRects = new SpriteRect[total];
            var nameFilePairs = new List<SpriteNameFileIdPair>(total);

            for (int r = 0; r < spec.Rows; r++)
            {
                for (int c = 0; c < spec.Cols; c++)
                {
                    int idx = r * spec.Cols + c;
                    string spriteName = $"{stem}_{idx:00}";
                    GUID spriteId = existingIds.TryGetValue(spriteName, out GUID prevId) && !prevId.Empty()
                        ? prevId
                        : GUID.Generate();

                    int texX = c * spec.CellWidth;
                    int texY = (spec.Rows - 1 - r) * spec.CellHeight;
                    newRects[idx] = new SpriteRect
                    {
                        name = spriteName,
                        rect = new Rect(texX, texY, spec.CellWidth, spec.CellHeight),
                        alignment = spec.Alignment,
                        pivot = spec.Pivot,
                        border = Vector4.zero,
                        spriteID = spriteId
                    };
                    nameFilePairs.Add(new SpriteNameFileIdPair(spriteName, spriteId));
                }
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
    }
}
