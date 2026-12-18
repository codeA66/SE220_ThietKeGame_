using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeadCells.Tools.Editor
{
    /// <summary>
    /// Deterministic 24-PPU Unity AssetImporter configurator for authentic Dead Cells Ossuary
    /// assets extracted into <c>Assets/_Project/Art/Environment/Ossuary/</c>:
    /// <list type="bullet">
    ///   <item>
    ///     <description>
    ///       <b>Sprites/</b>: 24 PPU, Point filter, FullRect mesh, sRGB, Uncompressed, NPOT=None,
    ///       bottom-center pivot <c>(0.5, 0.0)</c> for floor-grounded arches/alcoves/props and
    ///       center pivot <c>(0.5, 0.5)</c> for wall reliefs, hanging chains/shrouds, ceiling
    ///       braces, and wall torches; binds exact same-dimension paired <c>Normals/*_n.png</c>
    ///       under secondary sprite texture <c>_NormalMap</c>.
    ///     </description>
    ///   </item>
    ///   <item>
    ///     <description>
    ///       <b>Normals/</b>: <c>TextureImporterType.NormalMap</c>, <c>convertToNormalmap = false</c>,
    ///       Linear (<c>sRGBTexture = false</c>), Point filter, no mipmaps, NPOT=None, Uncompressed.
    ///     </description>
    ///   </item>
    ///   <item>
    ///     <description>
    ///       <b>Parallax/</b>: 24 PPU Sprite, Point filter, horizontal Repeat (<c>wrapModeU = Repeat</c>,
    ///       <c>wrapModeV = Clamp</c>), FullRect, center pivot <c>(0.5, 0.5)</c>, no mipmaps, Uncompressed.
    ///     </description>
    ///   </item>
    ///   <item>
    ///     <description>
    ///       <b>Gradients/</b>: Linear Default LUT texture (<c>sRGBTexture = false</c>), Point filter,
    ///       Clamped wrap, no mipmaps, NPOT=None, Uncompressed.
    ///     </description>
    ///   </item>
    /// </list>
    /// </summary>
    public static class OssuaryBiomeImporter
    {
        public const string RootDirectory = "Assets/_Project/Art/Environment/Ossuary";
        public const string SpritesDirectory = RootDirectory + "/Sprites";
        public const string NormalsDirectory = RootDirectory + "/Normals";
        public const string ParallaxDirectory = RootDirectory + "/Parallax";
        public const string GradientsDirectory = RootDirectory + "/Gradients";
        public const float PixelsPerUnit = 24f;
        public const string NormalSecondaryTextureName = "_NormalMap";

        /// <summary>
        /// Wall decals, reliefs, hanging chains/shrouds, corner braces, and wall sconces use
        /// center pivot (0.5, 0.5). All other Ossuary sprites are floor-grounded props or arches
        /// and use bottom-center pivot (0.5, 0.0).
        /// </summary>
        private static readonly string[] CenterPivotPrefixes =
        {
            "ossuary_wall_slab_",
            "ossuary_hanging_shroud_",
            "ossuary_chain_link",
            "ossuary_torch_sconce",
            "ossuary_brace_",
        };

        [MenuItem("Tools/DeadCells/Tilesets/Import Ossuary Biome Assets")]
        public static void ImportAllMenu()
        {
            ImportAll();
        }

        public static void ImportAllBatch()
        {
            ImportAll();
        }

        public static int ImportAll()
        {
            if (!Directory.Exists(SpritesDirectory))
                throw new DirectoryNotFoundException($"Missing Ossuary Sprites directory: '{SpritesDirectory}'.");
            if (!Directory.Exists(NormalsDirectory))
                throw new DirectoryNotFoundException($"Missing Ossuary Normals directory: '{NormalsDirectory}'.");

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string[] spriteAssetPaths = CollectPngAssetPaths(SpritesDirectory);
            string[] parallaxAssetPaths = Directory.Exists(ParallaxDirectory)
                ? CollectPngAssetPaths(ParallaxDirectory)
                : Array.Empty<string>();
            string[] gradientAssetPaths = Directory.Exists(GradientsDirectory)
                ? CollectPngAssetPaths(GradientsDirectory)
                : Array.Empty<string>();

            if (spriteAssetPaths.Length == 0)
                throw new InvalidOperationException($"No PNG sprites found under '{SpritesDirectory}'.");

            int normalsUpdated = 0;
            int spritesUpdated = 0;
            int parallaxUpdated = 0;
            int gradientsUpdated = 0;

            // Step 1: Configure all paired normal maps first so Texture2D assets are ready before secondary binding.
            var pairedEntries = new (string spritePath, string normalPath)[spriteAssetPaths.Length];
            for (int i = 0; i < spriteAssetPaths.Length; i++)
            {
                string spritePath = spriteAssetPaths[i];
                string stem = Path.GetFileNameWithoutExtension(spritePath);
                string normalPath = $"{NormalsDirectory}/{stem}_n.png";
                if (!File.Exists(normalPath))
                    throw new FileNotFoundException($"Missing paired Ossuary normal map '{normalPath}' for sprite '{spritePath}'.", normalPath);

                if (ConfigureNormalImporter(normalPath))
                    normalsUpdated++;

                pairedEntries[i] = (spritePath, normalPath);
            }

            // Step 2: Configure every 24-PPU diffuse sprite, verify exact dimension parity, and bind _NormalMap.
            for (int i = 0; i < pairedEntries.Length; i++)
            {
                var entry = pairedEntries[i];
                Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(entry.normalPath);
                if (normalTex == null)
                    throw new InvalidOperationException($"Failed to load imported Ossuary normal map Texture2D '{entry.normalPath}'.");

                if (ConfigureSpriteAndBindNormal(entry.spritePath, entry.normalPath, normalTex))
                    spritesUpdated++;
            }

            // Step 3: Configure Ossuary parallax scroller textures (24 PPU, Point, horizontal Repeat, no mipmaps).
            for (int i = 0; i < parallaxAssetPaths.Length; i++)
            {
                if (ConfigureParallaxImporter(parallaxAssetPaths[i]))
                    parallaxUpdated++;
            }

            // Step 4: Configure Ossuary palette gradient ramps (Linear, Clamped, Point, no mipmaps).
            for (int i = 0; i < gradientAssetPaths.Length; i++)
            {
                if (ConfigureGradientImporter(gradientAssetPaths[i]))
                    gradientsUpdated++;
            }

            int totalUpdated = normalsUpdated + spritesUpdated + parallaxUpdated + gradientsUpdated;
            if (totalUpdated > 0)
                AssetDatabase.SaveAssets();

            Debug.Log(
                $"[OssuaryBiomeImporter] ImportAll COMPLETE " +
                $"sprites={spriteAssetPaths.Length} (updated={spritesUpdated}) " +
                $"normals={spriteAssetPaths.Length} (updated={normalsUpdated}) " +
                $"parallax={parallaxAssetPaths.Length} (updated={parallaxUpdated}) " +
                $"gradients={gradientAssetPaths.Length} (updated={gradientsUpdated})");

            return totalUpdated;
        }

        public static SpriteAlignment GetExpectedSpriteAlignment(string spriteFileName)
        {
            string stem = Path.GetFileNameWithoutExtension(spriteFileName ?? string.Empty);
            for (int i = 0; i < CenterPivotPrefixes.Length; i++)
            {
                if (stem.StartsWith(CenterPivotPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return SpriteAlignment.Center;
            }

            return SpriteAlignment.BottomCenter;
        }

        public static Vector2 GetExpectedSpritePivot(string spriteFileName)
        {
            return GetExpectedSpriteAlignment(spriteFileName) == SpriteAlignment.Center
                ? new Vector2(0.5f, 0.5f)
                : new Vector2(0.5f, 0.0f);
        }

        private static string[] CollectPngAssetPaths(string folderPath)
        {
            return Directory.EnumerateFiles(folderPath, "*.png", SearchOption.TopDirectoryOnly)
                .Select(p => p.Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();
        }

        private static bool ConfigureNormalImporter(string normalPath)
        {
            var importer = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException($"Missing TextureImporter for Ossuary normal map '{normalPath}'.");

            bool dirty =
                importer.textureType != TextureImporterType.NormalMap ||
                importer.convertToNormalmap ||
                importer.sRGBTexture ||
                importer.filterMode != FilterMode.Point ||
                importer.wrapMode != TextureWrapMode.Clamp ||
                importer.mipmapEnabled ||
                importer.isReadable ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.maxTextureSize < 2048;

            if (!dirty)
                return false;

            importer.textureType = TextureImporterType.NormalMap;
            importer.convertToNormalmap = false;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
            return true;
        }

        private static bool ConfigureSpriteAndBindNormal(string spritePath, string normalPath, Texture2D normalTex)
        {
            var spriteImporter = AssetImporter.GetAtPath(spritePath) as TextureImporter;
            if (spriteImporter == null)
                throw new InvalidOperationException($"Missing TextureImporter for Ossuary sprite '{spritePath}'.");

            var normalImporter = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (normalImporter == null)
                throw new InvalidOperationException($"Missing TextureImporter for Ossuary normal map '{normalPath}'.");

            spriteImporter.GetSourceTextureWidthAndHeight(out int diffW, out int diffH);
            normalImporter.GetSourceTextureWidthAndHeight(out int normW, out int normH);
            if (diffW != normW || diffH != normH)
            {
                throw new InvalidOperationException(
                    $"Ossuary diffuse/normal dimension mismatch for '{spritePath}': diffuse={diffW}x{diffH}, normal={normW}x{normH}.");
            }

            string fileName = Path.GetFileName(spritePath);
            SpriteAlignment targetAlignment = GetExpectedSpriteAlignment(fileName);
            Vector2 targetPivot = GetExpectedSpritePivot(fileName);

            var settings = new TextureImporterSettings();
            spriteImporter.ReadTextureSettings(settings);

            bool settingsDirty =
                spriteImporter.textureType != TextureImporterType.Sprite ||
                spriteImporter.spriteImportMode != SpriteImportMode.Single ||
                Mathf.Abs(spriteImporter.spritePixelsPerUnit - PixelsPerUnit) > 1e-4f ||
                spriteImporter.filterMode != FilterMode.Point ||
                spriteImporter.wrapMode != TextureWrapMode.Clamp ||
                spriteImporter.mipmapEnabled ||
                spriteImporter.isReadable ||
                !spriteImporter.alphaIsTransparency ||
                !spriteImporter.sRGBTexture ||
                spriteImporter.npotScale != TextureImporterNPOTScale.None ||
                spriteImporter.textureCompression != TextureImporterCompression.Uncompressed ||
                spriteImporter.maxTextureSize < 2048 ||
                settings.spriteMeshType != SpriteMeshType.FullRect ||
                settings.spriteGenerateFallbackPhysicsShape ||
                settings.spriteAlignment != (int)targetAlignment ||
                Vector2.Distance(settings.spritePivot, targetPivot) > 1e-4f;

            bool secondaryDirty = NeedsSecondaryNormalBinding(spriteImporter, normalTex, out SecondarySpriteTexture[] updatedSecondary);

            if (!settingsDirty && !secondaryDirty)
                return false;

            spriteImporter.textureType = TextureImporterType.Sprite;
            spriteImporter.spriteImportMode = SpriteImportMode.Single;
            spriteImporter.spritePixelsPerUnit = PixelsPerUnit;
            spriteImporter.filterMode = FilterMode.Point;
            spriteImporter.wrapMode = TextureWrapMode.Clamp;
            spriteImporter.mipmapEnabled = false;
            spriteImporter.isReadable = false;
            spriteImporter.alphaIsTransparency = true;
            spriteImporter.sRGBTexture = true;
            spriteImporter.npotScale = TextureImporterNPOTScale.None;
            spriteImporter.textureCompression = TextureImporterCompression.Uncompressed;
            spriteImporter.maxTextureSize = 2048;

            spriteImporter.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            settings.spriteAlignment = (int)targetAlignment;
            settings.spritePivot = targetPivot;
            spriteImporter.SetTextureSettings(settings);

            if (secondaryDirty)
                spriteImporter.secondarySpriteTextures = updatedSecondary;

            spriteImporter.SaveAndReimport();
            return true;
        }

        private static bool NeedsSecondaryNormalBinding(
            TextureImporter importer,
            Texture2D normalTex,
            out SecondarySpriteTexture[] updated)
        {
            SecondarySpriteTexture[] existing = importer.secondarySpriteTextures ?? Array.Empty<SecondarySpriteTexture>();
            var list = new List<SecondarySpriteTexture>(existing.Length + 1);
            bool alreadyExact = false;
            int normalCount = 0;

            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].name == NormalSecondaryTextureName)
                {
                    normalCount++;
                    if (existing[i].texture == normalTex)
                        alreadyExact = true;
                    continue;
                }

                list.Add(existing[i]);
            }

            if (alreadyExact && normalCount == 1)
            {
                updated = existing;
                return false;
            }

            list.Add(new SecondarySpriteTexture
            {
                name = NormalSecondaryTextureName,
                texture = normalTex,
            });
            updated = list.ToArray();
            return true;
        }

        private static bool ConfigureParallaxImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException($"Missing TextureImporter for Ossuary parallax texture '{assetPath}'.");

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);

            bool dirty =
                importer.textureType != TextureImporterType.Sprite ||
                importer.spriteImportMode != SpriteImportMode.Single ||
                Mathf.Abs(importer.spritePixelsPerUnit - PixelsPerUnit) > 1e-4f ||
                importer.filterMode != FilterMode.Point ||
                importer.wrapModeU != TextureWrapMode.Repeat ||
                importer.wrapModeV != TextureWrapMode.Clamp ||
                importer.mipmapEnabled ||
                importer.isReadable ||
                !importer.alphaIsTransparency ||
                !importer.sRGBTexture ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.maxTextureSize < 2048 ||
                settings.spriteMeshType != SpriteMeshType.FullRect ||
                settings.spriteGenerateFallbackPhysicsShape ||
                settings.spriteAlignment != (int)SpriteAlignment.Center;

            if (!dirty)
                return false;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;

            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePivot = new Vector2(0.5f, 0.5f);
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
            return true;
        }

        private static bool ConfigureGradientImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                throw new InvalidOperationException($"Missing TextureImporter for Ossuary gradient texture '{assetPath}'.");

            bool dirty =
                importer.textureType != TextureImporterType.Default ||
                importer.sRGBTexture ||
                importer.filterMode != FilterMode.Point ||
                importer.wrapMode != TextureWrapMode.Clamp ||
                importer.mipmapEnabled ||
                importer.isReadable ||
                importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed;

            if (!dirty)
                return false;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 512;
            importer.SaveAndReimport();
            return true;
        }
    }
}
