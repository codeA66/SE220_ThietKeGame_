using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace DeadCells.BossDeath.Editor
{
    /// <summary>
    /// Scoped batchmode importer configurator for Boss Death Phase 2 textures.
    /// Configures 180 individual hero frames with exact Custom pivots from phase2_pivots.json,
    /// paired Linear NormalMaps (Standalone Uncompressed / WebGL CompressedHQ <= 32 MB budget),
    /// 8 un-atlased pixel VFX folders, grid-sliced props, Storm Charge UI sprites, atmosphere
    /// textures, and the vertically flipped Linear LUT under Features/BossDeath/Data.
    /// Uses 200-asset Resources.UnloadUnusedAssets() batching for strict Unity OOM hygiene.
    /// </summary>
    public static class BossDeathPhase2TextureConfig
    {
        private const string Phase2ArtRoot = "Assets/_Project/Art/Characters/Bosses/Death/Phase2";
        private const string Phase2FramesRoot = Phase2ArtRoot + "/Frames";
        private const string Phase2VfxRoot = Phase2ArtRoot + "/Vfx";
        private const string Phase2UiRoot = Phase2ArtRoot + "/UI";
        private const string Phase2LutPath = "Assets/_Project/Features/BossDeath/Data/Pal_BossDeathP2_LUT.png";
        private const string NeutralFogBandPath = Phase2ArtRoot + "/tex_deatharena_fogband_neutral.png";
        private const string DashedRailPath = Phase2ArtRoot + "/tex_p2_dashed_rail_8x32.png";
        private const string PivotsRelativePath = "tools/p2_anim/phase2_pivots.json";
        private const string NormalSecondaryName = "_NormalMap";
        private const float BossPixelsPerUnit = 32f;
        private const int MaxTextureSize = 2048;
        private const int UnloadBatchSize = 200;

        private readonly struct PivotEntry
        {
            public readonly Vector2 Pivot;
            public readonly string NormalPath;

            public PivotEntry(Vector2 pivot, string normalPath)
            {
                Pivot = pivot;
                NormalPath = normalPath;
            }
        }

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

        private static readonly SheetSpec[] PropSheets =
        {
            new SheetSpec(
                "spr_bossdeath_p2_crown_prop_01.png",
                48, 48, 4, 1,
                hasNormal: true,
                SpriteAlignment.BottomCenter,
                new Vector2(0.5f, 0f),
                sRgbTexture: true),
            new SheetSpec(
                "spr_bossdeath_vitality_remnant_01.png",
                32, 32, 4, 1,
                hasNormal: false,
                SpriteAlignment.Center,
                new Vector2(0.5f, 0.5f),
                sRgbTexture: true),
            new SheetSpec(
                "spr_bossdeath_p2_shards_01.png",
                32, 48, 6, 1,
                hasNormal: true,
                SpriteAlignment.Center,
                new Vector2(0.5f, 0.5f),
                sRgbTexture: false),
        };

        private static readonly string[] SingleUiAndAtmosphereSprites =
        {
            Phase2UiRoot + "/UI_StormPip_Frame.png",
            Phase2UiRoot + "/UI_StormPip_Fill.png",
            Phase2UiRoot + "/UI_StormPip_Glow.png",
            NeutralFogBandPath,
        };

        public static void ConfigurePhase2Textures()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (!Directory.Exists(Path.Combine(projectRoot, Phase2ArtRoot)))
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing directory: {Phase2ArtRoot}");
                return;
            }

            Dictionary<string, PivotEntry> pivotsByPath = LoadHeroPivots(projectRoot);
            List<string> framePngs = CollectAssetPngs(projectRoot, Phase2FramesRoot);
            var heroNormalPaths = new List<string>(200);
            var heroFramePaths = new List<string>(200);
            for (int i = 0; i < framePngs.Count; i++)
            {
                string path = framePngs[i];
                if (path.EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase))
                {
                    heroNormalPaths.Add(path);
                }
                else
                {
                    heroFramePaths.Add(path);
                }
            }

            List<string> vfxPngs = CollectAssetPngs(projectRoot, Phase2VfxRoot);
            var vfxFramePaths = new List<string>(vfxPngs.Count);
            for (int i = 0; i < vfxPngs.Count; i++)
            {
                if (!vfxPngs[i].EndsWith("_normal.png", StringComparison.OrdinalIgnoreCase))
                {
                    vfxFramePaths.Add(vfxPngs[i]);
                }
            }

            // Collect all normal maps (180 hero frame normals + prop normals)
            var allNormalPaths = new List<string>(heroNormalPaths.Count + PropSheets.Length);
            allNormalPaths.AddRange(heroNormalPaths);
            for (int i = 0; i < PropSheets.Length; i++)
            {
                if (PropSheets[i].HasNormal)
                {
                    allNormalPaths.Add($"{Phase2ArtRoot}/{Path.GetFileNameWithoutExtension(PropSheets[i].FileName)}_normal.png");
                }
            }

            // Pass 1: Normal maps (Standalone Uncompressed + WebGL CompressedHQ), LUT, and repeat dashed rail
            for (int start = 0; start < allNormalPaths.Count; start += UnloadBatchSize)
            {
                int end = Mathf.Min(allNormalPaths.Count, start + UnloadBatchSize);
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = start; i < end; i++)
                    {
                        ConfigureNormalMap(allNormalPaths[i]);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                UnloadBatchMemory();
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                ConfigureLut(Phase2LutPath);
                ConfigureRepeatTexture(DashedRailPath);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnloadBatchMemory();

            // Pass 2A: 180 individual hero frames with exact Custom pivots + _NormalMap secondary binding
            for (int start = 0; start < heroFramePaths.Count; start += UnloadBatchSize)
            {
                int end = Mathf.Min(heroFramePaths.Count, start + UnloadBatchSize);
                var loadedNormals = new Texture2D[end - start];
                for (int i = start; i < end; i++)
                {
                    string framePath = heroFramePaths[i];
                    string normPath = ResolveNormalPath(framePath, pivotsByPath);
                    if (!string.IsNullOrEmpty(normPath))
                    {
                        loadedNormals[i - start] = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
                    }
                }

                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = start; i < end; i++)
                    {
                        string framePath = heroFramePaths[i];
                        Vector2 pivot = pivotsByPath.TryGetValue(framePath, out PivotEntry entry)
                            ? entry.Pivot
                            : new Vector2(0.5f, 0f);
                        ConfigureSingleSprite(
                            framePath,
                            SpriteAlignment.Custom,
                            pivot,
                            sRgbTexture: true,
                            normalTex: loadedNormals[i - start]);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                Array.Clear(loadedNormals, 0, loadedNormals.Length);
                UnloadBatchMemory();
            }

            // Pass 2B: All 8 un-atlased pixel VFX folders + UI StormPip sprites + Neutral FogBand
            var singleCenterSprites = new List<string>(vfxFramePaths.Count + SingleUiAndAtmosphereSprites.Length);
            singleCenterSprites.AddRange(vfxFramePaths);
            singleCenterSprites.AddRange(SingleUiAndAtmosphereSprites);

            for (int start = 0; start < singleCenterSprites.Count; start += UnloadBatchSize)
            {
                int end = Mathf.Min(singleCenterSprites.Count, start + UnloadBatchSize);
                AssetDatabase.StartAssetEditing();
                try
                {
                    for (int i = start; i < end; i++)
                    {
                        ConfigureSingleSprite(
                            singleCenterSprites[i],
                            SpriteAlignment.Center,
                            new Vector2(0.5f, 0.5f),
                            sRgbTexture: true,
                            normalTex: null);
                    }
                }
                finally
                {
                    AssetDatabase.StopAssetEditing();
                }

                UnloadBatchMemory();
            }

            // Pass 3: Grid-sliced prop sprite sheets (crown prop 4x1, vitality remnant 4x1, shards 6x1 linear)
            var dataProviderFactories = new SpriteDataProviderFactories();
            dataProviderFactories.Init();

            for (int i = 0; i < PropSheets.Length; i++)
            {
                SheetSpec spec = PropSheets[i];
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
            UnloadBatchMemory();

            Debug.Log(
                $"[BossDeathPhase2TextureConfig] Configured {heroFramePaths.Count} hero frames " +
                $"({pivotsByPath.Count} pivot entries), {allNormalPaths.Count} normals (WebGL CompressedHQ), " +
                $"{vfxFramePaths.Count} VFX frames, {PropSheets.Length} prop sheets, UI, atmosphere, and LUT cleanly.");
        }

        private static Dictionary<string, PivotEntry> LoadHeroPivots(string projectRoot)
        {
            var result = new Dictionary<string, PivotEntry>(256, StringComparer.OrdinalIgnoreCase);
            string fullPath = Path.Combine(projectRoot, PivotsRelativePath);
            if (!File.Exists(fullPath))
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Pivot file not found at '{PivotsRelativePath}'; falling back to (0.5, 0.0).");
                return result;
            }

            Dictionary<string, object> root = BossDeathAssetImporter.ParseJsonObject(File.ReadAllText(fullPath));
            if (root == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Failed to parse '{PivotsRelativePath}'; falling back to (0.5, 0.0).");
                return result;
            }

            foreach (KeyValuePair<string, object> kv in root)
            {
                if (!(kv.Value is Dictionary<string, object> entry))
                {
                    continue;
                }

                float px = ReadFloat(entry, "pivotX", 0.5f);
                float py = ReadFloat(entry, "pivotY", 0f);
                string normalPath = entry.TryGetValue("normalPath", out object normObj) && normObj is string normStr
                    ? normStr.Replace('\\', '/')
                    : null;
                result[kv.Key.Replace('\\', '/')] = new PivotEntry(new Vector2(px, py), normalPath);
            }

            return result;
        }

        private static string ResolveNormalPath(string framePath, Dictionary<string, PivotEntry> pivotsByPath)
        {
            if (pivotsByPath.TryGetValue(framePath, out PivotEntry entry) && !string.IsNullOrEmpty(entry.NormalPath))
            {
                return entry.NormalPath;
            }

            if (framePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                return framePath.Substring(0, framePath.Length - 4) + "_normal.png";
            }

            return null;
        }

        private static List<string> CollectAssetPngs(string projectRoot, string assetFolder)
        {
            var result = new List<string>();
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

        private static void ConfigureNormalMap(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing normal importer: {assetPath}");
                return;
            }

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");

            bool dirty =
                importer.textureType != TextureImporterType.NormalMap ||
                importer.convertToNormalmap ||
                importer.sRGBTexture ||
                importer.filterMode != FilterMode.Point ||
                importer.mipmapEnabled ||
                importer.maxTextureSize != MaxTextureSize ||
                importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                !standalone.overridden ||
                standalone.maxTextureSize != MaxTextureSize ||
                standalone.textureCompression != TextureImporterCompression.CompressedHQ ||
                standalone.format != TextureImporterFormat.Automatic ||
                standalone.compressionQuality != 100 ||
                !webgl.overridden ||
                webgl.maxTextureSize != MaxTextureSize ||
                webgl.textureCompression != TextureImporterCompression.CompressedHQ;

            if (!dirty)
            {
                return;
            }

            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = MaxTextureSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;

            standalone.overridden = true;
            standalone.maxTextureSize = MaxTextureSize;
            standalone.textureCompression = TextureImporterCompression.CompressedHQ;
            standalone.format = TextureImporterFormat.Automatic;
            standalone.compressionQuality = 100;
            importer.SetPlatformTextureSettings(standalone);

            webgl.overridden = true;
            webgl.maxTextureSize = MaxTextureSize;
            webgl.textureCompression = TextureImporterCompression.CompressedHQ;
            webgl.format = TextureImporterFormat.Automatic;
            importer.SetPlatformTextureSettings(webgl);

            importer.SaveAndReimport();
        }

        private static void ConfigureLut(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing LUT importer: {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = true;
            standalone.maxTextureSize = MaxTextureSize;
            standalone.textureCompression = TextureImporterCompression.Uncompressed;
            standalone.format = TextureImporterFormat.RGBA32;
            importer.SetPlatformTextureSettings(standalone);

            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");
            webgl.overridden = true;
            webgl.maxTextureSize = MaxTextureSize;
            webgl.textureCompression = TextureImporterCompression.Uncompressed;
            webgl.format = TextureImporterFormat.RGBA32;
            importer.SetPlatformTextureSettings(webgl);

            importer.SaveAndReimport();
        }

        private static void ConfigureRepeatTexture(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing repeat texture importer: {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = true;
            standalone.maxTextureSize = MaxTextureSize;
            standalone.textureCompression = TextureImporterCompression.CompressedHQ;
            standalone.format = TextureImporterFormat.BC7;
            standalone.compressionQuality = 100;
            importer.SetPlatformTextureSettings(standalone);

            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");
            webgl.overridden = true;
            webgl.maxTextureSize = MaxTextureSize;
            webgl.textureCompression = TextureImporterCompression.CompressedHQ;
            webgl.format = TextureImporterFormat.Automatic;
            webgl.compressionQuality = 100;
            importer.SetPlatformTextureSettings(webgl);

            importer.SaveAndReimport();
        }

        private static void ConfigureSingleSprite(
            string assetPath,
            SpriteAlignment alignment,
            Vector2 pivot,
            bool sRgbTexture,
            Texture2D normalTex)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[BossDeathPhase2TextureConfig] Missing single sprite importer: {assetPath}");
                return;
            }

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");
            TextureImporterCompression targetStandaloneComp =
                sRgbTexture ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            TextureImporterFormat targetStandaloneFmt =
                sRgbTexture ? TextureImporterFormat.BC7 : TextureImporterFormat.RGBA32;

            bool normalMatches = HasExactSecondaryNormal(importer, normalTex);
            bool dirty =
                importer.textureType != TextureImporterType.Sprite ||
                importer.spriteImportMode != SpriteImportMode.Single ||
                importer.sRGBTexture != sRgbTexture ||
                !Mathf.Approximately(importer.spritePixelsPerUnit, BossPixelsPerUnit) ||
                importer.filterMode != FilterMode.Point ||
                importer.mipmapEnabled ||
                importer.maxTextureSize != MaxTextureSize ||
                importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                !importer.alphaIsTransparency ||
                importer.isReadable ||
                !standalone.overridden ||
                standalone.textureCompression != targetStandaloneComp ||
                standalone.format != targetStandaloneFmt ||
                (sRgbTexture && !webgl.overridden) ||
                settings.spriteAlignment != (int)alignment ||
                Vector2.SqrMagnitude(settings.spritePivot - pivot) > 1e-10f ||
                settings.spriteGenerateFallbackPhysicsShape ||
                !normalMatches;

            if (!dirty)
            {
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.sRGBTexture = sRgbTexture;
            importer.spritePixelsPerUnit = BossPixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = MaxTextureSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;

            standalone.overridden = true;
            standalone.maxTextureSize = MaxTextureSize;
            standalone.textureCompression = targetStandaloneComp;
            standalone.format = targetStandaloneFmt;
            standalone.compressionQuality = 100;
            importer.SetPlatformTextureSettings(standalone);

            if (sRgbTexture)
            {
                webgl.overridden = true;
                webgl.maxTextureSize = MaxTextureSize;
                webgl.textureCompression = TextureImporterCompression.CompressedHQ;
                webgl.format = TextureImporterFormat.Automatic;
                webgl.compressionQuality = 100;
                importer.SetPlatformTextureSettings(webgl);
            }

            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spritePixelsPerUnit = BossPixelsPerUnit;
            settings.spriteAlignment = (int)alignment;
            settings.spritePivot = pivot;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);

            ApplySecondaryNormal(importer, normalTex);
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
            importer.maxTextureSize = MaxTextureSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = false;

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden = true;
            standalone.maxTextureSize = MaxTextureSize;
            standalone.textureCompression = spec.SRgbTexture
                ? TextureImporterCompression.CompressedHQ
                : TextureImporterCompression.Uncompressed;
            standalone.format = spec.SRgbTexture
                ? TextureImporterFormat.BC7
                : TextureImporterFormat.RGBA32;
            standalone.compressionQuality = 100;
            importer.SetPlatformTextureSettings(standalone);

            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");
            webgl.overridden = true;
            webgl.maxTextureSize = MaxTextureSize;
            webgl.textureCompression = spec.SRgbTexture
                ? TextureImporterCompression.CompressedHQ
                : TextureImporterCompression.Uncompressed;
            webgl.format = spec.SRgbTexture
                ? TextureImporterFormat.Automatic
                : TextureImporterFormat.RGBA32;
            webgl.compressionQuality = 100;
            importer.SetPlatformTextureSettings(webgl);

            ApplySecondaryNormal(importer, normalTex);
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

        private static bool HasExactSecondaryNormal(TextureImporter importer, Texture2D normalTex)
        {
            SecondarySpriteTexture[] existing = importer.secondarySpriteTextures ?? Array.Empty<SecondarySpriteTexture>();
            int matchingCount = 0;
            Texture2D foundTex = null;
            for (int i = 0; i < existing.Length; i++)
            {
                if (string.Equals(existing[i].name, NormalSecondaryName, StringComparison.Ordinal))
                {
                    matchingCount++;
                    foundTex = existing[i].texture;
                }
            }

            if (normalTex == null)
            {
                return matchingCount == 0;
            }

            return matchingCount == 1 && foundTex == normalTex;
        }

        private static void ApplySecondaryNormal(TextureImporter importer, Texture2D normalTex)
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

            if (normalTex != null)
            {
                updated.Add(new SecondarySpriteTexture
                {
                    name = NormalSecondaryName,
                    texture = normalTex
                });
            }

            importer.secondarySpriteTextures = updated.ToArray();
        }

        private static float ReadFloat(Dictionary<string, object> dict, string key, float fallback)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val != null)
            {
                return Convert.ToSingle(val, CultureInfo.InvariantCulture);
            }

            return fallback;
        }

        private static void UnloadBatchMemory()
        {
            Resources.UnloadUnusedAssets();
            EditorUtility.UnloadUnusedAssetsImmediate(true);
            GC.Collect();
        }
    }
}
