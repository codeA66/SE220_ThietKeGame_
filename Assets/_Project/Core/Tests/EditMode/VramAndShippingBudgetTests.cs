using System;
using System.Collections.Generic;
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

        // Wave 2 target: pad/fix all legacy entries and reduce allowlist to 0
        private static readonly HashSet<string> LegacyNonMult4Bc7Allowlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Assets/_Project/Art/Characters/Bosses/Death/ChainAndWall/RottingHand.png",
            "Assets/_Project/Art/Characters/Bosses/Death/ChainAndWall/WallCorps3.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_Preshot/FXAtkfauchagePreshot_gradient_0000.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_Preshot/FXAtkfauchagePreshot_gradient_0001.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_Preshot/FXAtkfauchagePreshot_gradient_0002.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0000.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0001.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0002.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0003.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0004.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0005.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_0006.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0000.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0001.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0002.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0003.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0004.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0005.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0006.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0007.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0008.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0009.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0010.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0011.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0012.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0013.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0014.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_loop_0015.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_start_0000.png",
            "Assets/_Project/Art/Characters/Bosses/Death/FxAdele/fxAtkfauchage_PreshotBubble/FXAtkfauchagePreshot_start_0001.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_10.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_awaken/spr_bossdeath_p2_awaken_11.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_charge/spr_bossdeath_p2_blinkreap_charge_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_charge/spr_bossdeath_p2_blinkreap_charge_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_load/spr_bossdeath_p2_blinkreap_load_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_load/spr_bossdeath_p2_blinkreap_load_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_load/spr_bossdeath_p2_blinkreap_load_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_load/spr_bossdeath_p2_blinkreap_load_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_load/spr_bossdeath_p2_blinkreap_load_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_load/spr_bossdeath_p2_blinkreap_load_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_blink_reap/spr_bossdeath_p2_blinkreap_end_10.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_charge/spr_bossdeath_p2_crossrend_charge_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_charge/spr_bossdeath_p2_crossrend_charge_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_charge/spr_bossdeath_p2_crossrend_charge_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_load/spr_bossdeath_p2_crossrend_load_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_cross_rend/spr_bossdeath_p2_crossrend_end_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_10.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive/spr_bossdeath_p2_dive_end_11.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive_charge/spr_bossdeath_p2_dive_charge_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive_charge/spr_bossdeath_p2_dive_charge_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive_load/spr_bossdeath_p2_dive_load_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive_load/spr_bossdeath_p2_dive_load_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive_load/spr_bossdeath_p2_dive_load_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_dive_load/spr_bossdeath_p2_dive_load_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_10.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_11.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_12.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_13.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_14.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_idle/spr_bossdeath_p2_idle_15.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_charge/spr_bossdeath_p2_lance_charge_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_charge/spr_bossdeath_p2_lance_charge_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_charge/spr_bossdeath_p2_lance_charge_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_load/spr_bossdeath_p2_lance_load_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_strike/spr_bossdeath_p2_lance_strike_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_strike/spr_bossdeath_p2_lance_strike_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_strike/spr_bossdeath_p2_lance_strike_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_strike/spr_bossdeath_p2_lance_strike_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_strike/spr_bossdeath_p2_lance_strike_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_lance_strike/spr_bossdeath_p2_lance_strike_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_overdrive_scream/spr_bossdeath_p2_overdrive_scream_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire/spr_bossdeath_p2_spire_end_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_charge/spr_bossdeath_p2_spire_charge_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_charge/spr_bossdeath_p2_spire_charge_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_spire_load/spr_bossdeath_p2_spire_load_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_stun/spr_bossdeath_p2_stun_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_true_defeat/spr_bossdeath_p2_true_defeat_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_ult_conduct/spr_bossdeath_p2_ult_conduct_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_ult_conduct/spr_bossdeath_p2_ult_conduct_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_ult_conduct/spr_bossdeath_p2_ult_conduct_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_ult_conduct/spr_bossdeath_p2_ult_conduct_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_ult_overheat/spr_bossdeath_p2_ult_overheat_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_ult_overheat/spr_bossdeath_p2_ult_overheat_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walk/spr_bossdeath_p2_walk_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Frames/p2_walkBack/spr_bossdeath_p2_walkBack_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/CrossSlash/vfx_p2_crossslash_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DissolveAsh/vfx_p2_dissolveash_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/DiveSlam/vfx_p2_diveslam_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/LightningSparks/vfx_p2_lightningsparks_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/OverdriveWave/vfx_p2_overdrivewave_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Slashes/vfx_p2_slashes_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_ground_shockwave_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_ground_shockwave_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_ground_shockwave_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_ground_shockwave_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_plasma_crescent_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_plasma_crescent_01.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_plasma_crescent_02.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/Telegraphs/vfx_p2_plasma_crescent_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_00.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_03.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_04.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_05.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_06.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_07.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_08.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_09.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_10.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/Vfx/TrueShatter/vfx_p2_trueshatter_11.png",
            "Assets/_Project/Art/Characters/Bosses/Death/Phase2/tex_deatharena_fogband_neutral.png",
            "Assets/_Project/Art/Environment/DeathArena/Tiles/exitDoor-02.png",
            "Assets/_Project/Art/Environment/DeathArena/Tiles/exitDoor-03.png",
            "Assets/_Project/Art/Environment/DeathArena/Tiles/groundFoliage_0.png",
            "Assets/_Project/Art/Environment/GothicDungeon/Textures/T_GothicDungeon_Architecture.png",
            "Assets/_Project/Art/Environment/GothicDungeon/Textures/T_GothicDungeon_DebrisAndEffects.png",
            "Assets/_Project/Art/Environment/GothicDungeon/Textures/T_GothicDungeon_ElementalEffects.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_00.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_01.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_02.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_03.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_04.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_05.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_06.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_07.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_08.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_09.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_10.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_11.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_12.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_13.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_14.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_15.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_16.png",
            "Assets/_Project/Art/VFX/Explosion/explosion_17.png",
            "Assets/_Project/Art/VFX/Movement/fx_land_00.png",
            "Assets/_Project/Art/VFX/Movement/fx_land_01.png",
            "Assets/_Project/Art/VFX/Movement/fx_land_02.png",
            "Assets/_Project/Art/VFX/Movement/fx_land_03.png",
            "Assets/_Project/Art/VFX/Movement/fx_land_04.png",
            "Assets/_Project/Art/VFX/Movement/fx_land_05.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_00.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_01.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_02.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_03.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_04.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_05.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_06.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_07.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_08.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Blood_09.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_00.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_01.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_02.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_03.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_04.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_05.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_06.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_07.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_08.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_09.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_10.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Carry_11.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_00.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_01.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_02.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_03.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_04.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_05.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_06.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_07.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_08.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/Fatal_09.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/altarScroll3.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/altarScroll4.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/fxPixelWhite.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/fxSmallStar.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/fxStar.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/fxWhiteRay.png",
            "Assets/_Project/Art/VFX/ReferenceFeedback/goldSpark.png",
            "Assets/_Project/Art/VFX/Spawn/fxSlimeGround0.png",
            "Assets/_Project/Art/VFX/Spawn/fxSlimeGround1.png",
            "Assets/_Project/Art/VFX/Weapon/fxAtkBackstabberA_00.png",
            "Assets/_Project/Art/VFX/Weapon/fxAtkBackstabberA_01.png",
            "Assets/_Project/Art/VFX/Weapon/fxAtkBackstabberA_02.png",
            "Assets/_Project/Art/VFX/Weapon/fxAtkBackstabberB_00.png",
            "Assets/_Project/Art/VFX/Weapon/fxAtkBackstabberB_01.png",
            "Assets/_Project/Art/VFX/Weapon/fxAtkBackstabberB_02.png",
        };

        [Test]
        public void BellwellIdentity_AndTelemetrySettings_AreLocked()
        {
            Assert.AreEqual(
                "SE220 Studio",
                PlayerSettings.companyName,
                "PlayerSettings.companyName must be locked to 'SE220 Studio'.");
            Assert.AreEqual(
                "Bellwell",
                PlayerSettings.productName,
                "PlayerSettings.productName must be locked to 'Bellwell'.");
            Assert.AreEqual(
                "com.se220.bellwell",
                PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone),
                "Standalone applicationIdentifier must be locked to 'com.se220.bellwell'.");

            UnityEngine.Object[] projectSettingsAssets =
                AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            Assert.IsNotNull(projectSettingsAssets, "Failed to load ProjectSettings/ProjectSettings.asset.");
            Assert.GreaterOrEqual(
                projectSettingsAssets.Length,
                1,
                "ProjectSettings/ProjectSettings.asset returned no serialized PlayerSettings object.");

            using (var serializedSettings = new SerializedObject(projectSettingsAssets[0]))
            {
                SerializedProperty submitAnalyticsProp = serializedSettings.FindProperty("submitAnalytics");
                Assert.IsNotNull(
                    submitAnalyticsProp,
                    "Missing 'submitAnalytics' SerializedProperty on ProjectSettings/ProjectSettings.asset.");

                bool submitAnalyticsEnabled = submitAnalyticsProp.propertyType == SerializedPropertyType.Boolean
                    ? submitAnalyticsProp.boolValue
                    : submitAnalyticsProp.intValue != 0;
                Assert.IsFalse(
                    submitAnalyticsEnabled,
                    "PlayerSettings submitAnalytics must be 0 (disabled) for shipping builds.");
            }

            string standaloneDefines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone) ?? string.Empty;
            string[] tokens = standaloneDefines.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                Assert.AreNotEqual(
                    "SENTIS_ANALYTICS_ENABLED",
                    tokens[i].Trim(),
                    "Dead SENTIS_ANALYTICS_ENABLED define from pruned com.unity.ai.inference must not be present.");
            }
        }

        [Test]
        public void AllStandaloneBc7Textures_EnforceMult4AlignmentRatchet()
        {
            const string artRoot = "Assets/_Project/Art";
            const int bc7FormatValue = (int)TextureImporterFormat.BC7;

            var uniquePaths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string filePath in Directory.EnumerateFiles(artRoot, "*.meta", SearchOption.AllDirectories))
            {
                string assetPath = filePath.Substring(0, filePath.Length - 5).Replace('\\', '/');
                if (File.Exists(assetPath))
                {
                    uniquePaths.Add(assetPath);
                }
            }

            int scannedBc7Count = 0;
            var allOffenders = new List<string>();
            var unexpectedOffenders = new List<string>();

            foreach (string path in uniquePaths)
            {
                if (!TryReadStandaloneBc7Meta(path + ".meta", bc7FormatValue, out int maxTextureSize, out int npotScale))
                {
                    continue;
                }

                scannedBc7Count++;

                int width = 0;
                int height = 0;
                bool readFromHeader =
                    path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                    TryReadPngDimensions(path, out width, out height);

                bool needsImportedDimensions =
                    !readFromHeader ||
                    width <= 0 ||
                    height <= 0 ||
                    npotScale != 0 ||
                    (maxTextureSize > 0 && Math.Max(width, height) > maxTextureSize);

                if (needsImportedDimensions)
                {
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    Assert.IsNotNull(tex, $"Failed to load Standalone BC7 Texture2D at '{path}'.");
                    width = tex.width;
                    height = tex.height;
                    Resources.UnloadAsset(tex);
                }

                if (width % 4 != 0 || height % 4 != 0)
                {
                    string entry = $"{path} ({width}x{height})";
                    allOffenders.Add(entry);
                    if (!LegacyNonMult4Bc7Allowlist.Contains(path))
                    {
                        unexpectedOffenders.Add(entry);
                    }
                }
            }

            Assert.Greater(
                scannedBc7Count,
                0,
                "Expected Standalone BC7 Texture2D assets under Assets/_Project/Art.");

            Assert.AreEqual(
                0,
                unexpectedOffenders.Count,
                $"Found {unexpectedOffenders.Count} new non-mult-4 Standalone BC7 texture(s) outside LegacyNonMult4Bc7Allowlist:\n" +
                string.Join("\n", unexpectedOffenders));

            Assert.LessOrEqual(
                allOffenders.Count,
                LegacyNonMult4Bc7Allowlist.Count,
                $"Total non-mult-4 Standalone BC7 textures ({allOffenders.Count}) exceeded ratchet ceiling ({LegacyNonMult4Bc7Allowlist.Count}).");
        }

        private static bool TryReadStandaloneBc7Meta(string metaPath, int bc7FormatValue, out int maxTextureSize, out int npotScale)
        {
            maxTextureSize = 0;
            npotScale = 0;

            string text = File.ReadAllText(metaPath);
            if (text.IndexOf("TextureImporter:", StringComparison.Ordinal) < 0 ||
                text.IndexOf("buildTarget: Standalone", StringComparison.Ordinal) < 0)
            {
                return false;
            }

            bool inStandalone = false;
            int standaloneMaxSize = 0;
            int defaultMaxSize = 0;
            int standaloneFormat = -1;
            int standaloneOverridden = 0;

            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("nPOTScale:", StringComparison.Ordinal))
                    {
                        int.TryParse(trimmed.Substring("nPOTScale:".Length).Trim(), out npotScale);
                    }
                    else if (!inStandalone && defaultMaxSize == 0 && trimmed.StartsWith("maxTextureSize:", StringComparison.Ordinal))
                    {
                        int.TryParse(trimmed.Substring("maxTextureSize:".Length).Trim(), out defaultMaxSize);
                    }
                    else if (trimmed.StartsWith("buildTarget:", StringComparison.Ordinal))
                    {
                        string target = trimmed.Substring("buildTarget:".Length).Trim();
                        inStandalone = string.Equals(target, "Standalone", StringComparison.Ordinal);
                    }
                    else if (inStandalone)
                    {
                        if (trimmed.StartsWith("- serializedVersion:", StringComparison.Ordinal))
                        {
                            inStandalone = false;
                        }
                        else if (trimmed.StartsWith("maxTextureSize:", StringComparison.Ordinal))
                        {
                            int.TryParse(trimmed.Substring("maxTextureSize:".Length).Trim(), out standaloneMaxSize);
                        }
                        else if (trimmed.StartsWith("textureFormat:", StringComparison.Ordinal))
                        {
                            int.TryParse(trimmed.Substring("textureFormat:".Length).Trim(), out standaloneFormat);
                        }
                        else if (trimmed.StartsWith("overridden:", StringComparison.Ordinal))
                        {
                            int.TryParse(trimmed.Substring("overridden:".Length).Trim(), out standaloneOverridden);
                        }
                    }
                }
            }

            if (standaloneOverridden != 1 || standaloneFormat != bc7FormatValue)
            {
                return false;
            }

            maxTextureSize = standaloneMaxSize > 0 ? standaloneMaxSize : defaultMaxSize;
            return true;
        }

        private static bool TryReadPngDimensions(string pngPath, out int width, out int height)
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
    }
}
