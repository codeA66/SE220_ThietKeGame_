using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Tilemaps;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DeadCells.Tools.Editor
{
    public static class GothicDungeonImporter
    {
        private const string Root = "Assets/_Project/Art/Environment/GothicDungeon";
        public const string NormalDirectory = Root + "/Normals";
        private const string ManifestPath = "SourceAssets/Tilesets/GothicDungeon/import-manifest.json";
        private const string MaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string NormalSecondaryTextureName = "_NormalMap";
        private const float SobelStrength = 1.6f;
        private const float AlphaCutoff = 0.05f;

        public static readonly string[] GothicTextureFileNames =
        {
            "T_GothicDungeon_Architecture.png",
            "T_GothicDungeon_DungeonProps.png",
            "T_GothicDungeon_ElementalEffects.png",
            "T_GothicDungeon_DebrisAndEffects.png",
            "T_GothicDungeon_TerrainAndRuins_4x.png"
        };

        public static readonly string[] GothicPaletteNames =
        {
            "GothicDungeon_Architecture",
            "GothicDungeon_Nature",
            "GothicDungeon_Props",
            "GothicDungeon_Terrain"
        };

        [Serializable] private class Manifest { public Sheet[] sheets; }
        [Serializable] private class Sheet
        {
            public string file;
            public int width, height, pixelsPerUnit;
            public Entry[] sprites;
        }
        [Serializable] private class Entry
        {
            public string name, group, category;
            public int x, y, width, height;
            public bool referenceOnly;
            public Outline[] outlines;
        }
        [Serializable] private class Outline { public Vector2[] points; }

        [MenuItem("Tools/DeadCells/Tilesets/Import Gothic Dungeon")]
        public static void Import() => Import(ManifestPath, Root);

        public static void Import(string manifestPathOverride, string rootOverride = null)
        {
            string activeManifestPath = string.IsNullOrWhiteSpace(manifestPathOverride) ? ManifestPath : manifestPathOverride;
            string activeRoot = string.IsNullOrWhiteSpace(rootOverride) ? Root : rootOverride;

            Check(File.Exists(activeManifestPath), "Missing manifest: " + activeManifestPath);
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(activeManifestPath));
            ValidateManifestBeforeImport(manifest, activeRoot);

            var groups = new Dictionary<string, List<Tile>>(StringComparer.Ordinal);
            var factories = new SpriteDataProviderFactories();
            factories.Init();
            foreach (var sheet in manifest.sheets)
            {
                var path = activeRoot + "/Textures/" + sheet.file;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Check(importer != null, "Missing texture: " + path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Multiple;
                importer.spritePixelsPerUnit = sheet.pixelsPerUnit;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.Tight;
                settings.spriteGenerateFallbackPhysicsShape = false;
                importer.SetTextureSettings(settings);
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.isReadable = false;
                importer.alphaIsTransparency = true;
                importer.sRGBTexture = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 8192;
                importer.npotScale = TextureImporterNPOTScale.None;

                var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
                provider.InitSpriteEditorDataProvider();
                var rects = sheet.sprites.Select(entry => new SpriteRect
                {
                    name = entry.name,
                    rect = new Rect(entry.x, entry.y, entry.width, entry.height),
                    pivot = new Vector2(0.5f, 0.5f),
                    alignment = SpriteAlignment.Center,
                    spriteID = new GUID(Hash128.Compute(sheet.file + ":" + entry.name).ToString())
                }).ToArray();
                provider.SetSpriteRects(rects);
                provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(
                    rects.Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID)));
                var outlineProvider = provider.GetDataProvider<ISpriteOutlineDataProvider>();
                for (int i = 0; i < rects.Length; i++)
                {
                    var entry = sheet.sprites[i];
                    if (entry.outlines != null && entry.outlines.Length > 0)
                        outlineProvider.SetOutlines(rects[i].spriteID, entry.outlines.Select(outline => outline.points).ToList());
                }
                provider.Apply();
                importer.SaveAndReimport();
                var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(sprite => sprite.name);
                Check(sprites.Count == sheet.sprites.Length, "Sprite count mismatch: " + path);
                foreach (var entry in sheet.sprites)
                {
                    var sprite = sprites[entry.name];
                    Check(sprite.vertices.Length >= 3, "Empty sprite mesh: " + entry.name);
                    if (entry.referenceOnly)
                        continue;
                    EnsureFolder(activeRoot + "/Tiles/" + entry.group);
                    var tilePath = activeRoot + "/Tiles/" + entry.group + "/" + entry.name + ".asset";
                    var tile = AssetDatabase.LoadAssetAtPath<Tile>(tilePath);
                    if (tile == null)
                    {
                        Check(!File.Exists(tilePath), "Existing file is not a Tile: " + tilePath);
                        tile = ScriptableObject.CreateInstance<Tile>();
                        tile.name = entry.name;
                        tile.sprite = sprite;
                        tile.colliderType = Tile.ColliderType.None;
                        AssetDatabase.CreateAsset(tile, tilePath);
                    }
                    else if (tile.sprite != sprite || tile.colliderType != Tile.ColliderType.None)
                    {
                        tile.sprite = sprite;
                        tile.colliderType = Tile.ColliderType.None;
                        EditorUtility.SetDirty(tile);
                    }
                    if (!groups.TryGetValue(entry.group, out var tiles))
                        groups.Add(entry.group, tiles = new List<Tile>());
                    tiles.Add(tile);
                }
                Console.WriteLine("GOTHIC_SHEET_IMPORTED " + sheet.file + " sprites=" + sprites.Count);
            }

            EnsureFolder(activeRoot + "/Palettes");
            foreach (var group in groups)
                UpsertGroupPalette(activeRoot, group.Key, group.Value);

            AssetDatabase.SaveAssets();
            Verify(activeManifestPath, activeRoot);
        }

        [MenuItem("Tools/DeadCells/Tilesets/Ensure Gothic Dungeon Lit & Normal Maps")]
        private static void EnsureLitAndNormalMapsMenu() => EnsureLitAndNormalMaps();

        public static int EnsureLitAndNormalMaps()
        {
            var litMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Check(litMat != null, "Missing material: " + MaterialPath);

            Directory.CreateDirectory(NormalDirectory);

            int writtenCount = 0;
            int normalReimportCount = 0;
            int spriteBindCount = 0;
            int palettesUpdated = 0;

            var entries = new (string sourcePath, string normalPath, int width, int height)[GothicTextureFileNames.Length];

            for (int i = 0; i < GothicTextureFileNames.Length; i++)
            {
                string fileName = GothicTextureFileNames[i];
                string sourcePath = Root + "/Textures/" + fileName;
                string stem = Path.GetFileNameWithoutExtension(fileName);
                string normalPath = NormalDirectory + "/" + stem + "_n.png";

                if (!File.Exists(sourcePath))
                    throw new FileNotFoundException($"Missing GothicDungeon source texture '{sourcePath}'.", sourcePath);

                byte[] pngBytes = GenerateSobelNormalPng(sourcePath, out int width, out int height);
                if (WriteBytesIfChanged(normalPath, pngBytes))
                    writtenCount++;

                entries[i] = (sourcePath, normalPath, width, height);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (ConfigureGothicNormalImporter(entry.normalPath, entry.width, entry.height))
                    normalReimportCount++;

                Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(entry.normalPath);
                Check(normalTex != null, "Failed to load imported GothicDungeon normal map: " + entry.normalPath);

                if (BindSecondaryNormalTexture(entry.sourcePath, normalTex))
                    spriteBindCount++;
            }

            for (int i = 0; i < GothicPaletteNames.Length; i++)
            {
                string palettePath = Root + "/Palettes/" + GothicPaletteNames[i] + ".prefab";
                if (!File.Exists(palettePath))
                    continue;

                if (EnsurePaletteMaterial(palettePath, litMat))
                    palettesUpdated++;
            }

            int totalUpdated = writtenCount + normalReimportCount + spriteBindCount + palettesUpdated;
            if (totalUpdated > 0)
                AssetDatabase.SaveAssets();

            Debug.Log(
                $"[GothicDungeonImporter] EnsureLitAndNormalMaps COMPLETE " +
                $"textures={GothicTextureFileNames.Length} pngWritten={writtenCount} " +
                $"normalReimported={normalReimportCount} secondaryBound={spriteBindCount} " +
                $"palettesUpdated={palettesUpdated} totalUpdated={totalUpdated}");

            return totalUpdated;
        }

        private static byte[] GenerateSobelNormalPng(string spritePath, out int width, out int height)
        {
            byte[] srcBytes = File.ReadAllBytes(spritePath);
            Texture2D srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            Color32[] pixels;

            try
            {
                if (!ImageConversion.LoadImage(srcTex, srcBytes, markNonReadable: false))
                    throw new InvalidOperationException($"Failed to decode PNG '{spritePath}'.");

                width = srcTex.width;
                height = srcTex.height;
                pixels = srcTex.GetPixels32();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(srcTex);
            }

            const float inv255 = 1f / 255f;
            const float inv255Sq = inv255 * inv255;
            float[] heights = new float[pixels.Length];

            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                heights[i] = (0.299f * c.r + 0.587f * c.g + 0.114f * c.b) * c.a * inv255Sq;
            }

            var flatNormal = new Color32(128, 128, 255, 255);
            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    int idx = rowOffset + x;
                    if (pixels[idx].a * inv255 < AlphaCutoff)
                    {
                        pixels[idx] = flatNormal;
                        continue;
                    }

                    float tl = SampleHeight(heights, width, height, x - 1, y + 1);
                    float tc = SampleHeight(heights, width, height, x, y + 1);
                    float tr = SampleHeight(heights, width, height, x + 1, y + 1);
                    float ml = SampleHeight(heights, width, height, x - 1, y);
                    float mr = SampleHeight(heights, width, height, x + 1, y);
                    float bl = SampleHeight(heights, width, height, x - 1, y - 1);
                    float bc = SampleHeight(heights, width, height, x, y - 1);
                    float br = SampleHeight(heights, width, height, x + 1, y - 1);

                    float dx = (tr + 2f * mr + br) - (tl + 2f * ml + bl);
                    float dy = (tl + 2f * tc + tr) - (bl + 2f * bc + br);

                    Vector3 n = new Vector3(-dx * SobelStrength, -dy * SobelStrength, 1f).normalized;
                    pixels[idx] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }

            Texture2D outTex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: true);
            try
            {
                outTex.SetPixels32(pixels);
                outTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return ImageConversion.EncodeToPNG(outTex);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(outTex);
            }
        }

        private static float SampleHeight(float[] heights, int width, int height, int x, int y)
        {
            int cx = Mathf.Clamp(x, 0, width - 1);
            int cy = Mathf.Clamp(y, 0, height - 1);
            return heights[cy * width + cx];
        }

        private static bool WriteBytesIfChanged(string path, byte[] bytes)
        {
            if (File.Exists(path))
            {
                byte[] existing = File.ReadAllBytes(path);
                if (BytesEqual(existing, bytes))
                    return false;
            }

            File.WriteAllBytes(path, bytes);
            return true;
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }

            return true;
        }

        private static bool ConfigureGothicNormalImporter(string normalPath, int width, int height)
        {
            var importer = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            Check(importer != null, "Missing TextureImporter for GothicDungeon normal map: " + normalPath);

            int targetMaxSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(2048, Mathf.Max(width, height))), 2048, 4096);
            int webglMaxSize = Mathf.Min(targetMaxSize, 4096);

            TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
            TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");

            bool defaultDirty =
                importer.textureType != TextureImporterType.NormalMap ||
                importer.convertToNormalmap ||
                importer.sRGBTexture ||
                importer.filterMode != FilterMode.Point ||
                importer.mipmapEnabled ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                importer.maxTextureSize != targetMaxSize;

            bool standaloneDirty =
                !standalone.overridden ||
                standalone.maxTextureSize != targetMaxSize ||
                standalone.textureCompression != TextureImporterCompression.CompressedHQ ||
                standalone.format != TextureImporterFormat.Automatic ||
                standalone.compressionQuality != 100;

            bool webglDirty =
                !webgl.overridden ||
                webgl.maxTextureSize != webglMaxSize ||
                webgl.textureCompression != TextureImporterCompression.CompressedHQ ||
                webgl.format != TextureImporterFormat.Automatic ||
                webgl.compressionQuality != 100;

            if (!defaultDirty && !standaloneDirty && !webglDirty)
                return false;

            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = targetMaxSize;

            standalone.overridden = true;
            standalone.maxTextureSize = targetMaxSize;
            standalone.textureCompression = TextureImporterCompression.CompressedHQ;
            standalone.format = TextureImporterFormat.Automatic;
            standalone.compressionQuality = 100;
            importer.SetPlatformTextureSettings(standalone);

            webgl.overridden = true;
            webgl.maxTextureSize = webglMaxSize;
            webgl.textureCompression = TextureImporterCompression.CompressedHQ;
            webgl.format = TextureImporterFormat.Automatic;
            webgl.compressionQuality = 100;
            importer.SetPlatformTextureSettings(webgl);

            importer.SaveAndReimport();
            return true;
        }

        private static bool BindSecondaryNormalTexture(string spritePath, Texture2D normalTex)
        {
            var importer = AssetImporter.GetAtPath(spritePath) as TextureImporter;
            Check(importer != null, "Missing TextureImporter for GothicDungeon source texture: " + spritePath);

            SecondarySpriteTexture[] existing = importer.secondarySpriteTextures ?? Array.Empty<SecondarySpriteTexture>();
            var updated = new List<SecondarySpriteTexture>(existing.Length + 1);
            bool alreadyExact = false;
            int normalEntryCount = 0;

            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].name == NormalSecondaryTextureName)
                {
                    normalEntryCount++;
                    if (existing[i].texture == normalTex)
                        alreadyExact = true;
                    continue;
                }

                updated.Add(existing[i]);
            }

            if (alreadyExact && normalEntryCount == 1)
                return false;

            updated.Add(new SecondarySpriteTexture
            {
                name = NormalSecondaryTextureName,
                texture = normalTex
            });

            importer.secondarySpriteTextures = updated.ToArray();
            importer.SaveAndReimport();
            return true;
        }

        private static bool EnsurePaletteMaterial(string palettePath, Material litMat)
        {
            var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(palettePath);
            if (existingPrefab == null)
                return false;

            var existingRenderers = existingPrefab.GetComponentsInChildren<TilemapRenderer>(true);
            bool needsUpdate = existingRenderers.Length > 0 && existingRenderers.Any(r => r != null && r.sharedMaterial != litMat);
            if (!needsUpdate)
                return false;

            var contents = PrefabUtility.LoadPrefabContents(palettePath);
            try
            {
                var renderers = contents.GetComponentsInChildren<TilemapRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null && renderers[i].sharedMaterial != litMat)
                    {
                        renderers[i].sharedMaterial = litMat;
                        EditorUtility.SetDirty(renderers[i]);
                    }
                }

                var savedPrefab = PrefabUtility.SaveAsPrefabAsset(contents, palettePath);
                EnsureGridPaletteSubAsset(savedPrefab, palettePath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        public static void Verify() => Verify(ManifestPath, Root);

        public static void Verify(string manifestPathOverride, string rootOverride = null)
        {
            string activeManifestPath = string.IsNullOrWhiteSpace(manifestPathOverride) ? ManifestPath : manifestPathOverride;
            string activeRoot = string.IsNullOrWhiteSpace(rootOverride) ? Root : rootOverride;

            Check(File.Exists(activeManifestPath), "Missing manifest: " + activeManifestPath);
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(activeManifestPath));
            Check(manifest != null && manifest.sheets != null, "Invalid manifest: " + activeManifestPath);
            int spriteCount = 0, tileCount = 0;
            var expectedGroups = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var sheet in manifest.sheets)
            {
                var path = activeRoot + "/Textures/" + sheet.file;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Check(texture != null && importer != null, "Missing texture or importer: " + path);

                importer.GetSourceTextureWidthAndHeight(out int sourceWidth, out int sourceHeight);
                Check(sourceWidth == sheet.width && sourceHeight == sheet.height,
                    $"Source texture size mismatch ({path}): got {sourceWidth}x{sourceHeight}, expected {sheet.width}x{sheet.height}.");

                int expectedStandaloneMax = Mathf.Clamp(
                    Mathf.NextPowerOfTwo(Mathf.Max(2048, Mathf.Max(sheet.width, sheet.height))),
                    2048,
                    4096);
                TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                if (standalone.overridden)
                {
                    Check(standalone.maxTextureSize <= 4096,
                        $"Standalone maxTextureSize exceeds 4096 cap ({path}): {standalone.maxTextureSize}.");
                    Check(standalone.maxTextureSize == expectedStandaloneMax,
                        $"Standalone maxTextureSize mismatch ({path}): got {standalone.maxTextureSize}, expected {expectedStandaloneMax}.");
                }

                int effectiveMaxSize = standalone.overridden ? standalone.maxTextureSize : importer.maxTextureSize;
                int maxSourceDim = Mathf.Max(sheet.width, sheet.height);
                int expectedWidth = sheet.width;
                int expectedHeight = sheet.height;
                if (effectiveMaxSize > 0 && maxSourceDim > effectiveMaxSize)
                {
                    float scale = (float)effectiveMaxSize / maxSourceDim;
                    expectedWidth = Mathf.RoundToInt(sheet.width * scale);
                    expectedHeight = Mathf.RoundToInt(sheet.height * scale);
                }

                Check(texture.width == expectedWidth && texture.height == expectedHeight,
                    $"Texture was unexpectedly downscaled ({path}): got {texture.width}x{texture.height}, expected {expectedWidth}x{expectedHeight}.");
                Check(importer.spritePixelsPerUnit == sheet.pixelsPerUnit && !importer.mipmapEnabled
                    && importer.filterMode == FilterMode.Point && !importer.isReadable, "Invalid import settings: " + path);
                var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(sprite => sprite.name);
                Check(sprites.Count == sheet.sprites.Length, "Unexpected sprite count: " + path);

                bool isUnscaled = texture.width == sheet.width && texture.height == sheet.height;
                float rectScaleX = (float)texture.width / sheet.width;
                float rectScaleY = (float)texture.height / sheet.height;
                foreach (var entry in sheet.sprites)
                {
                    var sprite = sprites[entry.name];
                    bool rectValid = isUnscaled
                        ? sprite.rect == new Rect(entry.x, entry.y, entry.width, entry.height)
                        : Mathf.Abs(sprite.rect.x - entry.x * rectScaleX) <= 1.5f
                            && Mathf.Abs(sprite.rect.y - entry.y * rectScaleY) <= 1.5f
                            && Mathf.Abs(sprite.rect.width - entry.width * rectScaleX) <= 1.5f
                            && Mathf.Abs(sprite.rect.height - entry.height * rectScaleY) <= 1.5f;
                    Check(rectValid && sprite.vertices.Length >= 3 && sprite.triangles.Length >= 3, "Invalid sprite: " + entry.name);
                    spriteCount++;
                    if (entry.referenceOnly)
                        continue;
                    var tile = AssetDatabase.LoadAssetAtPath<Tile>(activeRoot + "/Tiles/" + entry.group + "/" + entry.name + ".asset");
                    Check(tile != null && tile.sprite == sprite && tile.colliderType == Tile.ColliderType.None,
                        "Invalid tile reference/collider: " + entry.name);
                    tileCount++;
                    expectedGroups[entry.group] = expectedGroups.TryGetValue(entry.group, out int count) ? count + 1 : 1;
                }
            }
            foreach (var group in expectedGroups)
            {
                var palette = AssetDatabase.LoadAssetAtPath<GameObject>(activeRoot + "/Palettes/GothicDungeon_" + group.Key + ".prefab");
                var paletteMap = palette != null ? palette.GetComponentInChildren<Tilemap>() : null;
                Check(paletteMap != null && paletteMap.GetUsedTilesCount() == group.Value,
                    "Palette is incomplete: " + group.Key);
            }
            Console.WriteLine("GOTHIC_TILESET_VERIFIED sprites=" + spriteCount + " tiles=" + tileCount + " palettes=" + expectedGroups.Count);
        }

        private static void ValidateManifestBeforeImport(Manifest manifest, string activeRoot)
        {
            Check(manifest != null && manifest.sheets != null && manifest.sheets.Length > 0, "Manifest contains no sheets.");
            var seenSprites = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sheet in manifest.sheets)
            {
                Check(sheet != null && !string.IsNullOrWhiteSpace(sheet.file), "Manifest sheet file name is empty.");
                Check(sheet.width > 0 && sheet.height > 0 && sheet.pixelsPerUnit > 0, "Invalid dimensions/PPU on sheet: " + sheet.file);
                string texPath = activeRoot + "/Textures/" + sheet.file;
                Check(File.Exists(texPath), "Missing texture: " + texPath);
                Check(sheet.sprites != null && sheet.sprites.Length > 0, "Sheet has no sprites: " + sheet.file);

                foreach (var entry in sheet.sprites)
                {
                    Check(entry != null && !string.IsNullOrWhiteSpace(entry.name), "Empty sprite name in sheet: " + sheet.file);
                    Check(seenSprites.Add(entry.name), "Duplicate sprite name in manifest: " + entry.name);
                    Check(entry.x >= 0 && entry.y >= 0 && entry.width > 0 && entry.height > 0
                        && entry.x + entry.width <= sheet.width && entry.y + entry.height <= sheet.height,
                        $"Sprite rect out of bounds for {entry.name} ({entry.x},{entry.y},{entry.width},{entry.height}) on {sheet.file} ({sheet.width}x{sheet.height}).");
                    if (!entry.referenceOnly)
                        Check(!string.IsNullOrWhiteSpace(entry.group), "Paintable sprite missing group: " + entry.name);
                }
            }
        }

        private static void UpsertGroupPalette(string activeRoot, string groupKey, List<Tile> groupTiles)
        {
            var name = "GothicDungeon_" + groupKey;
            var path = activeRoot + "/Palettes/" + name + ".prefab";
            bool existed = File.Exists(path);

            var litMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existed)
            {
                var existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var existingMap = existingPrefab != null ? existingPrefab.GetComponentInChildren<Tilemap>() : null;
                var existingRenderer = existingMap != null ? existingMap.GetComponent<TilemapRenderer>() : null;
                if (existingMap != null)
                {
                    var placedSet = CollectPlacedTiles(existingMap);
                    bool materialMatches = litMat == null || existingRenderer == null || existingRenderer.sharedMaterial == litMat;
                    if (materialMatches && groupTiles.All(t => placedSet.Contains(t)))
                        return;
                }
            }
            else
            {
                GridPaletteUtility.CreateNewPalette(activeRoot + "/Palettes", name, GridLayout.CellLayout.Rectangle,
                    GridPalette.CellSizing.Manual, new Vector3(1f, 1f, 0f), GridLayout.CellSwizzle.XYZ);
            }

            var contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map = contents.GetComponentInChildren<Tilemap>();
                map.name = groupKey;
                map.GetComponent<TilemapRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);

                var alreadyPlaced = CollectPlacedTiles(map);
                var tilesToPlace = existed
                    ? groupTiles.Where(t => !alreadyPlaced.Contains(t)).ToList()
                    : groupTiles;

                int column = 0;
                int rowY = 0;
                int rowHeight = 0;
                if (existed && alreadyPlaced.Count > 0)
                    rowY = ComputeNextAppendRowY(map);

                foreach (var tile in tilesToPlace)
                {
                    int width = Mathf.CeilToInt(tile.sprite.bounds.size.x) + 2;
                    int height = Mathf.CeilToInt(tile.sprite.bounds.size.y) + 2;
                    if (column + width > 56 && column > 0)
                    {
                        column = 0;
                        rowY -= rowHeight;
                        rowHeight = 0;
                    }
                    map.SetTile(new Vector3Int(column + width / 2, rowY - height / 2, 0), tile);
                    column += width;
                    rowHeight = Mathf.Max(rowHeight, height);
                }
                var savedPrefab = PrefabUtility.SaveAsPrefabAsset(contents, path);
                EnsureGridPaletteSubAsset(savedPrefab, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void EnsureGridPaletteSubAsset(GameObject savedPrefab, string prefabPath)
        {
            if (savedPrefab == null || AssetDatabase.LoadAssetAtPath<GridPalette>(prefabPath) != null)
                return;

            var gridPalette = ScriptableObject.CreateInstance<GridPalette>();
            gridPalette.name = "Palette Settings";
            gridPalette.cellSizing = GridPalette.CellSizing.Manual;
            gridPalette.transparencySortMode = TransparencySortMode.Default;
            gridPalette.transparencySortAxis = new Vector3(0f, 0f, 1f);
            AssetDatabase.AddObjectToAsset(gridPalette, savedPrefab);
            EditorUtility.SetDirty(savedPrefab);
        }

        private static HashSet<TileBase> CollectPlacedTiles(Tilemap map)
        {
            var set = new HashSet<TileBase>();
            foreach (var pos in map.cellBounds.allPositionsWithin)
            {
                var t = map.GetTile(pos);
                if (t != null)
                    set.Add(t);
            }
            return set;
        }

        private static int ComputeNextAppendRowY(Tilemap map)
        {
            int minBottomY = 0;
            bool any = false;
            foreach (var pos in map.cellBounds.allPositionsWithin)
            {
                if (map.GetTile(pos) is not Tile tile || tile.sprite == null)
                    continue;
                int halfH = (Mathf.CeilToInt(tile.sprite.bounds.size.y) + 2) / 2 + 1;
                int bottomY = pos.y - halfH;
                if (!any || bottomY < minBottomY)
                {
                    minBottomY = bottomY;
                    any = true;
                }
            }
            return any ? minBottomY : 0;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            Check(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path))), "Could not create " + path);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
