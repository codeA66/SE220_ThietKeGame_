using System.IO;
using DeadCells.Tools.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadCells.Core.Tests
{
    public sealed class VramAndShippingBudgetTests
    {
        [Test]
        public void StandaloneWindows_UsesExplicitDirect3D11_AndLowManagedStripping()
        {
            Assert.IsFalse(
                PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64),
                "StandaloneWindows64 must disable implicit D3D12 auto-graphics to prevent 4 GB GPU OOM/bloat.");

            GraphicsDeviceType[] apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
            Assert.IsNotNull(apis);
            Assert.GreaterOrEqual(apis.Length, 1);
            Assert.AreEqual(
                GraphicsDeviceType.Direct3D11,
                apis[0],
                "StandaloneWindows64 primary Graphics API must be Direct3D11.");

            Assert.AreEqual(
                ManagedStrippingLevel.Low,
                PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Standalone),
                "Standalone ManagedStrippingLevel must be Low.");
        }

        [Test]
        public void PlayerIndexSprites_AreLosslessTightCropped_AndNotForcedIntoBloatedAtlas()
        {
            Assert.IsFalse(
                File.Exists(VramTextureOptimizer.PlayerIndexAtlasPath),
                "Player/Bow index sprites must remain loose tight-cropped PNGs so Unity strips unused frames.");

            Texture2D playerIdle = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/_Project/Art/Characters/Player/Sprites/idle_00.png");
            Assert.IsNotNull(playerIdle);
            Assert.Less(playerIdle.width, 150, "Player idle_00.png must be tight-cropped (down from 300px empty canvas).");
            Assert.Less(playerIdle.height, 150, "Player idle_00.png must be tight-cropped (down from 300px empty canvas).");

            var importer = AssetImporter.GetAtPath("Assets/_Project/Art/Characters/Player/Sprites/idle_00.png") as TextureImporter;
            Assert.IsNotNull(importer);
            Assert.AreEqual(FilterMode.Point, importer.filterMode);
            Assert.IsFalse(importer.sRGBTexture,
                "Palette-indexed Player sprites MUST stay Linear (sRGBTexture=false) so PaletteSwapLit2D reads raw R-channel indices.");
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression,
                "Palette-indexed Player sprites MUST remain Uncompressed RGBA32 to protect exact R-channel indices.");

            // Block-aligned large textures must be multiples of 4 so Standalone BC7 actually engages (zero RGBA32 fallback).
            string[] mult4Bc7Checks =
            {
                "Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png",
                "Assets/_Project/Art/Environment/GothicDungeon/Textures/T_GothicDungeon_DungeonProps.png",
                "Assets/_Project/Art/Environment/DeathArena/Background/parallax_skeleton2.png",
            };
            for (int i = 0; i < mult4Bc7Checks.Length; i++)
            {
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(mult4Bc7Checks[i]);
                Assert.IsNotNull(tex, mult4Bc7Checks[i]);
                Assert.AreEqual(0, tex.width % 4, $"'{mult4Bc7Checks[i]}' width ({tex.width}) must be multiple of 4 for BC7.");
                Assert.AreEqual(0, tex.height % 4, $"'{mult4Bc7Checks[i]}' height ({tex.height}) must be multiple of 4 for BC7.");
            }
        }

        [Test]
        public void Phase2BossAtlas_UsesStandaloneBc7Hq_WithPointAndNoRotation()
        {
            string atlasPath = VramTextureOptimizer.Phase2AtlasPath;
            var importer = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
            Assert.IsNotNull(importer, $"Missing SpriteAtlasImporter at '{atlasPath}'.");
            Assert.AreEqual(FilterMode.Point, importer.textureSettings.filterMode);
            Assert.IsFalse(importer.packingSettings.enableRotation);

            TextureImporterPlatformSettings standalone = importer.GetPlatformSettings("Standalone");
            Assert.IsTrue(standalone.overridden, "Phase 2 atlas must enable Standalone platform override.");
            Assert.AreEqual(TextureImporterCompression.CompressedHQ, standalone.textureCompression);
            Assert.AreEqual(TextureImporterFormat.BC7, standalone.format);
            Assert.AreEqual(100, standalone.compressionQuality);
        }

        [Test]
        public void LinearLutAndPaletteTextures_RemainStrictlyUncompressedRgba32()
        {
            string[] mustStayUncompressed =
            {
                "Assets/_Project/Art/Characters/Bosses/Death/Phase2/spr_bossdeath_p2_shards_01.png",
                "Assets/_Project/Art/Characters/Player/Sprites/idle_00.png",
            };

            for (int i = 0; i < mustStayUncompressed.Length; i++)
            {
                string path = mustStayUncompressed[i];
                if (!File.Exists(path))
                {
                    continue;
                }

                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(importer, $"Missing TextureImporter at '{path}'.");
                TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                TextureImporterCompression effective =
                    standalone.overridden ? standalone.textureCompression : importer.textureCompression;
                Assert.AreEqual(TextureImporterCompression.Uncompressed, effective,
                    $"LUT / palette-index texture '{path}' must remain Uncompressed RGBA32.");
            }
        }

        [Test]
        public void RepresentativeLooseBossAndEnemyTextures_UseStandaloneBc7Bc5_AndMatchedNormalSizes()
        {
            (string path, FilterMode expectedFilter)[] diffuseBc7Samples =
            {
                ("Assets/_Project/Art/Characters/Bosses/Death/Adele/idle_01.png", FilterMode.Point),
                ("Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkdrain_end/FXAtkDrain_end_0071.png", FilterMode.Point),
                ("Assets/_Project/Art/Characters/Enemies/Rat/idle_00.png", FilterMode.Point),
                ("Assets/_Project/Art/Environment/Prison/Sprites/WallTapestry_04.png", FilterMode.Bilinear),
            };

            for (int i = 0; i < diffuseBc7Samples.Length; i++)
            {
                string path = diffuseBc7Samples[i].path;
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.IsNotNull(importer, $"Missing TextureImporter at '{path}'.");
                Assert.AreEqual(diffuseBc7Samples[i].expectedFilter, importer.filterMode, path);
                Assert.IsFalse(importer.mipmapEnabled, path);

                TextureImporterPlatformSettings standalone = importer.GetPlatformTextureSettings("Standalone");
                Assert.IsTrue(standalone.overridden, $"Expected Standalone override on '{path}'.");
                Assert.AreEqual(TextureImporterCompression.CompressedHQ, standalone.textureCompression, path);
                Assert.AreEqual(TextureImporterFormat.BC7, standalone.format, path);
            }

            // Paired diffuse + _n.png normal maps must share exact identical dimensions after tight-crop
            string[] pairedDiffusePaths =
            {
                "Assets/_Project/Art/Characters/Bosses/Death/Adele/idle_00.png",
                "Assets/_Project/Art/Characters/Bosses/Death/Adele/idle_01.png",
            };

            for (int i = 0; i < pairedDiffusePaths.Length; i++)
            {
                string diffusePath = pairedDiffusePaths[i];
                string normalPath = diffusePath.Substring(0, diffusePath.Length - 4) + "_n.png";

                Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
                Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                Assert.IsNotNull(diff, diffusePath);
                Assert.IsNotNull(norm, normalPath);
                Assert.AreEqual(diff.width, norm.width, $"Diffuse/normal width mismatch: {diffusePath}");
                Assert.AreEqual(diff.height, norm.height, $"Diffuse/normal height mismatch: {diffusePath}");

                var normImp = AssetImporter.GetAtPath(normalPath) as TextureImporter;
                Assert.IsNotNull(normImp, normalPath);
                Assert.AreEqual(TextureImporterType.NormalMap, normImp.textureType, normalPath);
                TextureImporterPlatformSettings normStandalone = normImp.GetPlatformTextureSettings("Standalone");
                Assert.IsTrue(normStandalone.overridden, normalPath);
                Assert.AreEqual(TextureImporterCompression.CompressedHQ, normStandalone.textureCompression, normalPath);
            }
        }

        [Test]
        public void Phase1ProneCorpseSprites_HaveMatchedNormals_SecondaryBinding_AndStandaloneBc7Hq()
        {
            const string root = "Assets/_Project/Art/Characters/Bosses/Death/CorpseProne";
            for (int i = 0; i < 6; i++)
            {
                string diffusePath = $"{root}/spr_bossdeath_p1_corpse_prone_{i:00}.png";
                string normalPath = $"{root}/spr_bossdeath_p1_corpse_prone_{i:00}_normal.png";

                Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
                Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                Assert.IsNotNull(diff, $"Missing prone corpse diffuse frame: {diffusePath}");
                Assert.IsNotNull(norm, $"Missing prone corpse normal map: {normalPath}");
                Assert.AreEqual(0, diff.width % 4, $"Prone corpse width ({diff.width}) must be mult-4 for BC7: {diffusePath}");
                Assert.AreEqual(0, diff.height % 4, $"Prone corpse height ({diff.height}) must be mult-4 for BC7: {diffusePath}");
                Assert.AreEqual(diff.width, norm.width, $"Prone corpse diffuse/normal width mismatch: {diffusePath}");
                Assert.AreEqual(diff.height, norm.height, $"Prone corpse diffuse/normal height mismatch: {diffusePath}");

                var diffImp = AssetImporter.GetAtPath(diffusePath) as TextureImporter;
                var normImp = AssetImporter.GetAtPath(normalPath) as TextureImporter;
                Assert.IsNotNull(diffImp, diffusePath);
                Assert.IsNotNull(normImp, normalPath);

                Assert.AreEqual(TextureImporterType.Sprite, diffImp.textureType, diffusePath);
                Assert.AreEqual(FilterMode.Point, diffImp.filterMode, diffusePath);
                Assert.IsFalse(diffImp.mipmapEnabled, diffusePath);
                Assert.AreEqual(32f, diffImp.spritePixelsPerUnit, 0.001f, diffusePath);

                var texSettings = new TextureImporterSettings();
                diffImp.ReadTextureSettings(texSettings);
                Assert.AreEqual((int)SpriteAlignment.BottomCenter, texSettings.spriteAlignment, diffusePath);

                TextureImporterPlatformSettings diffStandalone = diffImp.GetPlatformTextureSettings("Standalone");
                Assert.IsTrue(diffStandalone.overridden, diffusePath);
                Assert.AreEqual(TextureImporterCompression.CompressedHQ, diffStandalone.textureCompression, diffusePath);
                Assert.AreEqual(TextureImporterFormat.BC7, diffStandalone.format, diffusePath);

                Assert.AreEqual(TextureImporterType.NormalMap, normImp.textureType, normalPath);
                Assert.IsFalse(normImp.convertToNormalmap, normalPath);
                Assert.IsFalse(normImp.sRGBTexture, normalPath);
                Assert.AreEqual(FilterMode.Point, normImp.filterMode, normalPath);
                TextureImporterPlatformSettings normStandalone = normImp.GetPlatformTextureSettings("Standalone");
                Assert.IsTrue(normStandalone.overridden, normalPath);
                Assert.AreEqual(TextureImporterCompression.CompressedHQ, normStandalone.textureCompression, normalPath);

                SecondarySpriteTexture[] secondary = diffImp.secondarySpriteTextures;
                Assert.IsNotNull(secondary, diffusePath);
                bool boundNormal = false;
                for (int s = 0; s < secondary.Length; s++)
                {
                    if (secondary[s].name == "_NormalMap" && secondary[s].texture == norm)
                    {
                        boundNormal = true;
                        break;
                    }
                }

                Assert.IsTrue(boundNormal, $"Prone corpse sprite '{diffusePath}' must bind '{normalPath}' as _NormalMap.");
            }
        }
    }
}
