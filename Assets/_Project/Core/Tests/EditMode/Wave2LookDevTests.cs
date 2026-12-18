using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using DeadCells.Enemies.States;
using DeadCells.Player;
using DeadCells.Tools.Editor;
using DeadCells.VFX;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadCells.Core.Tests
{
    public sealed class Wave2LookDevTests
    {
        private const string VfxRecolorSourcePath = "Assets/_Project/Features/VFX/Scripts/VfxRecolor.cs";
        private const string EnemyAttackStateBaseSourcePath = "Assets/_Project/Features/Enemies/Scripts/States/EnemyAttackStateBase.cs";
        private const string PaletteSwapGlowShaderPath = "Assets/_Project/Art/Shaders/PaletteSwapGlow2D.shader";
        private const string PaletteSwapGlowShaderName = "DeadCells/PaletteSwapGlow2D";
        private const string BlueRampShaderName = "DeadCells/VfxBlueRamp2D";
        private const string GraphicsSettingsPath = "ProjectSettings/GraphicsSettings.asset";
        private const string PlayerPrefabPath = "Assets/_Project/Features/Player/Prefabs/Player.prefab";
        private const string Stage1ScenePath = "Assets/_Project/Scenes/NhaGiamGiengChuong.unity";
        private const string PrisonGroundMistMaterialPath = "Assets/_Project/Art/Materials/Environment/Mat_GroundMist_Prison.mat";

        private static readonly string[] RegularEnemyPrefabPaths =
        {
            "Assets/_Project/Features/Enemies/Prefabs/Enemy_Rat.prefab",
            "Assets/_Project/Features/Enemies/Prefabs/Enemy_Zombie.prefab",
            "Assets/_Project/Features/Enemies/Prefabs/Enemy_Shield.prefab",
            "Assets/_Project/Features/Enemies/Prefabs/Enemy_Archer.prefab",
            "Assets/_Project/Features/Enemies/Prefabs/Enemy_Grenadier.prefab",
        };

        private static readonly string[] Wave2UnlitVfxAssetPaths =
        {
            "Assets/_Project/Features/VFX/Data/Vfx_ContactGlint.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_CollectedGlint.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_Explosion.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_SwingStartSwordA.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_SwingStartSwordB.asset",
            "Assets/_Project/Features/VFX/Data/Vfx_SwingStartSwordC.asset",
        };

        private static readonly Regex PulseSpeedDefaultRegex = new Regex(
            @"_PulseSpeed\s*\(\s*""[^""]*""\s*,\s*Float\s*\)\s*=\s*([0-9]+(?:\.[0-9]+)?)",
            RegexOptions.CultureInvariant);

        private string _savedScenePath;
        private bool _openedScene;

        [TearDown]
        public void TearDown()
        {
            if (_openedScene)
            {
                RestoreSavedScene(_savedScenePath);
                _openedScene = false;
                _savedScenePath = null;
            }
        }

        [Test]
        public void VfxRecolor_SourceHasZeroReadPixels_AndNonReadableUsesGpuBlueRampShader()
        {
            Assert.IsTrue(File.Exists(VfxRecolorSourcePath), $"Missing source file at '{VfxRecolorSourcePath}'.");
            string source = File.ReadAllText(VfxRecolorSourcePath);
            StringAssert.DoesNotContain("ReadPixels", source, "VfxRecolor.cs must not perform GPU ReadPixels readback.");
            StringAssert.DoesNotContain("RenderTexture.GetTemporary", source, "VfxRecolor.cs must not allocate temporary RenderTextures.");
            StringAssert.DoesNotContain("Graphics.Blit", source, "VfxRecolor.cs must not invoke Graphics.Blit.");

            VfxRecolor.ClearCacheAndDestroy();

            Texture2D nonReadableTex = null;
            Sprite sourceSprite = null;
            VfxDefinition sourceDef = null;
            try
            {
                nonReadableTex = new Texture2D(4, 4, TextureFormat.RGBA32, mipChain: false, linear: false)
                {
                    name = "Wave2Test_NonReadableBloodTex",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[16];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32(210, 24, 30, 255);
                nonReadableTex.SetPixels32(pixels);
                nonReadableTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                Assert.IsFalse(nonReadableTex.isReadable, "Test texture must be non-readable to exercise GPU shader path.");

                sourceSprite = Sprite.Create(nonReadableTex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 32f);
                sourceSprite.hideFlags = HideFlags.HideAndDontSave;

                sourceDef = VfxDefinition.Create("TestNonReadableBlood", new[] { sourceSprite }, 30f, 1f, 8, 1);

                VfxDefinition blueDef = VfxRecolor.Blue(sourceDef);
                Assert.IsNotNull(blueDef, "VfxRecolor.Blue must return a recolored VfxDefinition.");
                Assert.AreNotSame(sourceDef, blueDef, "VfxRecolor.Blue must create a distinct definition for blue output.");
                Assert.IsNotNull(blueDef.Frames, "Recolored VfxDefinition must preserve Frames array.");
                Assert.AreEqual(1, blueDef.Frames.Length);
                Assert.AreSame(sourceDef.Frames[0], blueDef.Frames[0],
                    "Non-readable sprites must share source frames with zero texture duplication.");

                Material materialOverride = blueDef.MaterialOverride;
                Assert.IsNotNull(materialOverride, "Non-readable VfxRecolor.Blue must attach MaterialOverride.");

                Shader blueRampShader = Shader.Find(BlueRampShaderName);
                if (blueRampShader != null)
                {
                    Assert.IsNotNull(materialOverride.shader, "MaterialOverride shader must not be null.");
                    Assert.AreEqual(BlueRampShaderName, materialOverride.shader.name,
                        $"Non-readable VfxRecolor.Blue must bind '{BlueRampShaderName}'.");
                }
                else
                {
                    Assert.IsTrue(blueDef.Unlit, "Fallback path when blue ramp shader is absent must mark definition unlit.");
                    Assert.AreSame(RuntimeSprites.UnlitMaterial, materialOverride,
                        "Fallback path must bind RuntimeSprites.UnlitMaterial.");
                }

                VfxRecolor.ClearCacheAndDestroy();
                Assert.IsTrue(blueDef == null, "VfxRecolor.ClearCacheAndDestroy() must destroy cached blue VfxDefinition.");
                if (blueRampShader != null)
                {
                    Assert.IsTrue(materialOverride == null,
                        "VfxRecolor.ClearCacheAndDestroy() must destroy runtime VfxBlueRamp2D material.");
                }
            }
            finally
            {
                VfxRecolor.ClearCacheAndDestroy();
                if (sourceDef != null)
                    UnityEngine.Object.DestroyImmediate(sourceDef);
                if (sourceSprite != null)
                    UnityEngine.Object.DestroyImmediate(sourceSprite);
                if (nonReadableTex != null)
                    UnityEngine.Object.DestroyImmediate(nonReadableTex);
            }
        }

        [Test]
        public void EnemyTelegraphAndGlowShader_EnforceWcagSafePulseRateUnder2_5Hz()
        {
            Assert.Greater(EnemyAttackStateBase.TelegraphPulseHz, 0f,
                "EnemyAttackStateBase.TelegraphPulseHz must be positive.");
            Assert.LessOrEqual(EnemyAttackStateBase.TelegraphPulseHz, 2.5f,
                $"EnemyAttackStateBase.TelegraphPulseHz ({EnemyAttackStateBase.TelegraphPulseHz:F2} Hz) exceeds WCAG-safe 2.5 Hz cap.");

            Assert.IsTrue(File.Exists(EnemyAttackStateBaseSourcePath),
                $"Missing source file at '{EnemyAttackStateBaseSourcePath}'.");
            string attackSource = File.ReadAllText(EnemyAttackStateBaseSourcePath);
            StringAssert.Contains("Mathf.Sin", attackSource,
                "EnemyAttackStateBase must use smooth Mathf.Sin telegraph modulation.");
            StringAssert.DoesNotContain("Mathf.Repeat", attackSource,
                "EnemyAttackStateBase must not use square-wave Mathf.Repeat strobe flashing.");

            Shader glowShader = Shader.Find(PaletteSwapGlowShaderName);
            Assert.IsNotNull(glowShader, $"Shader '{PaletteSwapGlowShaderName}' could not be found.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(glowShader),
                $"Shader '{PaletteSwapGlowShaderName}' has compile errors.");

            int pulseSpeedIdx = glowShader.FindPropertyIndex("_PulseSpeed");
            Assert.AreNotEqual(-1, pulseSpeedIdx,
                $"Shader '{PaletteSwapGlowShaderName}' is missing '_PulseSpeed' property.");
            float defaultPulseSpeed = glowShader.GetPropertyDefaultFloatValue(pulseSpeedIdx);
            Assert.Greater(defaultPulseSpeed, 0f,
                $"Shader '{PaletteSwapGlowShaderName}' default _PulseSpeed must be positive.");
            Assert.LessOrEqual(defaultPulseSpeed, 2.5f,
                $"Shader '{PaletteSwapGlowShaderName}' default _PulseSpeed ({defaultPulseSpeed:F2} Hz) exceeds WCAG-safe 2.5 Hz cap.");

            Assert.IsTrue(File.Exists(PaletteSwapGlowShaderPath),
                $"Missing shader file at '{PaletteSwapGlowShaderPath}'.");
            string shaderSource = File.ReadAllText(PaletteSwapGlowShaderPath);
            Match match = PulseSpeedDefaultRegex.Match(shaderSource);
            Assert.IsTrue(match.Success, "Could not parse default _PulseSpeed in PaletteSwapGlow2D.shader.");
            float parsedDefault = float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.LessOrEqual(parsedDefault, 2.5f,
                $"PaletteSwapGlow2D.shader declared _PulseSpeed default ({parsedDefault:F2} Hz) exceeds 2.5 Hz.");
        }

        [Test]
        public void GeneratedVfx_PrewarmCommon_GoldCritSparkUnlit_AndOrganicAscendBeam()
        {
            GeneratedVfx.PrewarmCommon();

            Assert.IsNotNull(GeneratedVfx.CritSpark, "GeneratedVfx.CritSpark must be initialized.");
            Assert.IsTrue(GeneratedVfx.CritSpark.Unlit, "GeneratedVfx.CritSpark must be marked Unlit.");
            Assert.IsTrue(GeneratedVfx.HitSpark.Unlit, "GeneratedVfx.HitSpark must be marked Unlit.");
            Assert.IsTrue(GeneratedVfx.ShieldClang.Unlit, "GeneratedVfx.ShieldClang must be marked Unlit.");
            Assert.IsTrue(GeneratedVfx.WindupGlint.Unlit, "GeneratedVfx.WindupGlint must be marked Unlit.");
            Assert.IsTrue(GeneratedVfx.ArrowImpact.Unlit, "GeneratedVfx.ArrowImpact must be marked Unlit.");
            Assert.IsTrue(GeneratedVfx.AscendBeam.Unlit, "GeneratedVfx.AscendBeam must be marked Unlit.");

            Sprite[] critFrames = GeneratedVfx.CritSpark.Frames;
            Assert.IsNotNull(critFrames, "CritSpark.Frames must not be null.");
            Assert.GreaterOrEqual(critFrames.Length, 3, "CritSpark must have at least 3 frames.");

            int frame0OpaquePixels = 0;
            int warmGoldDominantPixels = 0;
            int blueDominantPixels = 0;

            for (int f = 0; f < critFrames.Length; f++)
            {
                Sprite frame = critFrames[f];
                Assert.IsNotNull(frame, $"CritSpark frame {f} must not be null.");
                Assert.IsNotNull(frame.texture, $"CritSpark frame {f} texture must not be null.");
                Assert.IsTrue(frame.texture.isReadable, $"CritSpark frame {f} procedural texture must be readable.");

                Color32[] pixels = frame.texture.GetPixels32();
                for (int p = 0; p < pixels.Length; p++)
                {
                    Color32 c = pixels[p];
                    if (c.a < 128)
                        continue;

                    if (f == 0)
                        frame0OpaquePixels++;

                    if (c.r > c.b + 20 && c.g > c.b)
                        warmGoldDominantPixels++;
                    else if (c.b > c.r + 10)
                        blueDominantPixels++;
                }
            }

            Assert.Greater(frame0OpaquePixels, 20, "CritSpark.Frames[0] must contain bright impact core pixels.");
            Assert.GreaterOrEqual(warmGoldDominantPixels, 40,
                $"CritSpark peak frames must contain warm gold-dominant pixels (r > b), found {warmGoldDominantPixels}.");
            Assert.AreEqual(0, blueDominantPixels,
                $"CritSpark must be warm gold-hot (r > b), never blue; found {blueDominantPixels} blue-dominant pixels.");

            Sprite[] beamFrames = GeneratedVfx.AscendBeam.Frames;
            Assert.IsNotNull(beamFrames, "AscendBeam.Frames must not be null.");
            Assert.GreaterOrEqual(beamFrames.Length, 3, "AscendBeam must have at least 3 frames.");

            Sprite peakBeam = beamFrames[2];
            Assert.IsNotNull(peakBeam, "AscendBeam peak frame must not be null.");
            Texture2D beamTex = peakBeam.texture;
            Assert.IsNotNull(beamTex, "AscendBeam peak frame texture must not be null.");
            Assert.IsTrue(beamTex.isReadable, "AscendBeam procedural texture must be readable.");

            int width = beamTex.width;
            int height = beamTex.height;
            int cx = width / 2;
            Color32[] beamPixels = beamTex.GetPixels32();

            var distinctLeftEdges = new HashSet<int>();
            var distinctRightEdges = new HashSet<int>();
            int asymmetricRows = 0;

            int yStart = Math.Min(24, height - 1);
            int yEnd = Math.Max(yStart + 1, height - 40);
            for (int y = yStart; y < yEnd; y++)
            {
                int rowOffset = y * width;
                int leftEdge = -1;
                int rightEdge = -1;

                for (int x = 0; x < width; x++)
                {
                    if (beamPixels[rowOffset + x].a >= 64)
                    {
                        leftEdge = x;
                        break;
                    }
                }

                for (int x = width - 1; x >= 0; x--)
                {
                    if (beamPixels[rowOffset + x].a >= 64)
                    {
                        rightEdge = x;
                        break;
                    }
                }

                if (leftEdge >= 0 && rightEdge >= leftEdge)
                {
                    distinctLeftEdges.Add(leftEdge);
                    distinctRightEdges.Add(rightEdge);
                    int leftHalf = cx - leftEdge;
                    int rightHalf = rightEdge - cx;
                    if (Math.Abs(leftHalf - rightHalf) >= 1)
                        asymmetricRows++;
                }
            }

            Assert.GreaterOrEqual(distinctLeftEdges.Count, 6,
                $"AscendBeam left edge must organically taper and wobble (>= 6 distinct X coords), got {distinctLeftEdges.Count}.");
            Assert.GreaterOrEqual(distinctRightEdges.Count, 6,
                $"AscendBeam right edge must organically taper and wobble (>= 6 distinct X coords), got {distinctRightEdges.Count}.");
            Assert.GreaterOrEqual(asymmetricRows, 10,
                $"AscendBeam left/right edges must carry organic wobble asymmetry (>= 10 rows), got {asymmetricRows}.");
        }

        [Test]
        public void HeroAndRegularEnemiesPrefabs_WireFlameHeadAndContactShadows_PreservingMovementPhysics()
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(playerPrefab, $"Missing Player prefab at '{PlayerPrefabPath}'.");

            PlayerFlameHead flameHead = playerPrefab.GetComponent<PlayerFlameHead>();
            Assert.IsNotNull(flameHead, "Player.prefab must have PlayerFlameHead attached.");
            Assert.Greater(flameHead.VisualFootLiftY, 0f,
                $"PlayerFlameHead.VisualFootLiftY ({flameHead.VisualFootLiftY:F4}) must be > 0.");
            Assert.LessOrEqual(flameHead.VisualFootLiftY, 0.125f,
                $"PlayerFlameHead.VisualFootLiftY ({flameHead.VisualFootLiftY:F4}) must be <= 0.125 (4 px at 32 PPU).");

            GroundedContactShadow2D playerShadow = playerPrefab.GetComponent<GroundedContactShadow2D>();
            Assert.IsNotNull(playerShadow, "Player.prefab must have GroundedContactShadow2D attached.");

            PlayerSpawnHead spawnHead = playerPrefab.GetComponentInChildren<PlayerSpawnHead>(true);
            Assert.IsNotNull(spawnHead, "Player.prefab must preserve PlayerSpawnHead child.");
            Assert.IsNotNull(spawnHead.Renderer, "PlayerSpawnHead must preserve its SpriteRenderer reference.");
            Assert.IsFalse(spawnHead.Renderer.enabled,
                "PlayerSpawnHead SpriteRenderer must remain disabled at rest on Player.prefab.");

            BoxCollider2D box = playerPrefab.GetComponent<BoxCollider2D>();
            Assert.IsNotNull(box, "Player.prefab must preserve its root BoxCollider2D.");
            Assert.AreEqual(0f, box.offset.x, 1e-4f, "Player BoxCollider2D.offset.x must stay untouched at 0.");
            Assert.AreEqual(0.8f, box.offset.y, 1e-4f, "Player BoxCollider2D.offset.y must stay untouched at 0.8.");
            Assert.AreEqual(0.74f, box.size.x, 1e-4f, "Player BoxCollider2D.size.x must stay untouched at 0.74.");
            Assert.AreEqual(1.54f, box.size.y, 1e-4f, "Player BoxCollider2D.size.y must stay untouched at 1.54.");
            Assert.AreEqual(0.03f, box.edgeRadius, 1e-4f, "Player BoxCollider2D.edgeRadius must stay untouched at 0.03.");

            for (int i = 0; i < RegularEnemyPrefabPaths.Length; i++)
            {
                string enemyPath = RegularEnemyPrefabPaths[i];
                GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(enemyPath);
                Assert.IsNotNull(enemyPrefab, $"Missing enemy prefab at '{enemyPath}'.");
                Assert.IsNotNull(enemyPrefab.GetComponent<GroundedContactShadow2D>(),
                    $"Enemy prefab '{enemyPath}' must have GroundedContactShadow2D attached.");
            }
        }

        [Test]
        public void Stage1_NhaGiamGiengChuong_GroundMistR5_SortsOnBackgroundMinus8()
        {
            Assert.IsTrue(File.Exists(Stage1ScenePath), $"Missing Stage 1 scene at '{Stage1ScenePath}'.");

            _savedScenePath = SceneManager.GetActiveScene().path;
            _openedScene = true;
            try
            {
                Scene scene = EditorSceneManager.OpenScene(Stage1ScenePath, OpenSceneMode.Single);
                Transform mistRoot = FindTransformInRoots(scene.GetRootGameObjects(), "GroundMist_R5");
                Assert.IsNotNull(mistRoot, "GroundMist_R5 root missing in NhaGiamGiengChuong.unity.");

                SpriteRenderer[] renderers = mistRoot.GetComponentsInChildren<SpriteRenderer>(true);
                Assert.AreEqual(9, renderers.Length,
                    $"GroundMist_R5 must contain 9 mist strip renderers, found {renderers.Length}.");

                Material expectedMistMat = AssetDatabase.LoadAssetAtPath<Material>(PrisonGroundMistMaterialPath);
                Assert.IsNotNull(expectedMistMat, $"Missing material at '{PrisonGroundMistMaterialPath}'.");

                for (int i = 0; i < renderers.Length; i++)
                {
                    SpriteRenderer sr = renderers[i];
                    Assert.IsNotNull(sr, $"Null SpriteRenderer at GroundMist_R5 index {i}.");
                    Assert.AreEqual("Background", sr.sortingLayerName,
                        $"GroundMist_R5/{sr.gameObject.name} must sort on 'Background', got '{sr.sortingLayerName}'.");
                    Assert.AreEqual(-8, sr.sortingOrder,
                        $"GroundMist_R5/{sr.gameObject.name} must use sortingOrder -8, got {sr.sortingOrder}.");
                    Assert.AreSame(expectedMistMat, sr.sharedMaterial,
                        $"GroundMist_R5/{sr.gameObject.name} must use '{PrisonGroundMistMaterialPath}'.");
                    Assert.GreaterOrEqual(sr.color.a, 0.80f,
                        $"GroundMist_R5/{sr.gameObject.name} color.a ({sr.color.a:F2}) must be >= 0.80.");
                }
            }
            finally
            {
                RestoreSavedScene(_savedScenePath);
                _openedScene = false;
                _savedScenePath = null;
            }
        }

        [Test]
        public void Wave2_ShadersMaterialsAndBakedCombatVfx_AreValidAndUnlit()
        {
            Shader blueRamp = Shader.Find(BlueRampShaderName);
            Assert.IsNotNull(blueRamp, $"Shader '{BlueRampShaderName}' could not be found.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(blueRamp),
                $"Shader '{BlueRampShaderName}' has compile errors.");

            UnityEngine.Object[] graphicsAssets = AssetDatabase.LoadAllAssetsAtPath(GraphicsSettingsPath);
            Assert.IsNotNull(graphicsAssets, $"Unable to load '{GraphicsSettingsPath}'.");
            Assert.Greater(graphicsAssets.Length, 0, $"'{GraphicsSettingsPath}' returned no assets.");

            var graphicsSo = new SerializedObject(graphicsAssets[0]);
            SerializedProperty alwaysIncluded = graphicsSo.FindProperty("m_AlwaysIncludedShaders");
            Assert.IsNotNull(alwaysIncluded, "GraphicsSettings.m_AlwaysIncludedShaders property missing.");
            Assert.IsTrue(alwaysIncluded.isArray, "GraphicsSettings.m_AlwaysIncludedShaders must be an array.");

            bool blueRampIncluded = false;
            for (int i = 0; i < alwaysIncluded.arraySize; i++)
            {
                Shader entry = alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (entry != null && (entry == blueRamp || string.Equals(entry.name, BlueRampShaderName, StringComparison.Ordinal)))
                {
                    blueRampIncluded = true;
                    break;
                }
            }
            Assert.IsTrue(blueRampIncluded,
                $"Shader '{BlueRampShaderName}' must be registered in GraphicsSettings m_AlwaysIncludedShaders.");

            string[] wave2Materials = EnvironmentMaterialBuilder.Wave2MaterialPaths;
            Assert.IsNotNull(wave2Materials, "EnvironmentMaterialBuilder.Wave2MaterialPaths must not be null.");
            Assert.AreEqual(6, wave2Materials.Length,
                $"Expected 6 Wave 2 materials in EnvironmentMaterialBuilder.Wave2MaterialPaths, found {wave2Materials.Length}.");

            for (int i = 0; i < wave2Materials.Length; i++)
            {
                string matPath = wave2Materials[i];
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                Assert.IsNotNull(mat, $"Missing Wave 2 material at '{matPath}'.");
                Assert.IsNotNull(mat.shader, $"Wave 2 material '{matPath}' has null shader.");
                Assert.AreNotEqual("Hidden/InternalErrorShader", mat.shader.name,
                    $"Wave 2 material '{matPath}' fell back to Hidden/InternalErrorShader.");
                Assert.IsFalse(ShaderUtil.ShaderHasError(mat.shader),
                    $"Wave 2 material '{matPath}' shader '{mat.shader.name}' has compile errors.");
            }

            for (int i = 0; i < Wave2UnlitVfxAssetPaths.Length; i++)
            {
                string vfxPath = Wave2UnlitVfxAssetPaths[i];
                VfxDefinition vfx = AssetDatabase.LoadAssetAtPath<VfxDefinition>(vfxPath);
                Assert.IsNotNull(vfx, $"Missing baked combat VFX asset at '{vfxPath}'.");
                Assert.IsTrue(vfx.Unlit, $"Light-emitting baked VFX asset '{vfxPath}' must have Unlit == true.");
            }
        }

        [Test]
        public void GroundedContactShadow2D_RefreshNow_ScalesWithHeight_FreezesWhenPaused_AndHidesWhenDead()
        {
            var floorGo = new GameObject("Wave2Test_Floor", typeof(BoxCollider2D));
            floorGo.layer = 6; // Ground
            floorGo.transform.position = new Vector3(0f, -0.5f, 0f);
            floorGo.GetComponent<BoxCollider2D>().size = new Vector2(10f, 1f);

            var actorGo = new GameObject("Wave2Test_Actor");
            actorGo.layer = 7;
            actorGo.transform.position = new Vector3(0f, 0.02f, 0f);
            var health = actorGo.AddComponent<DeadCells.Combat.Health>();
            health.Initialize(10, 0f);
            var shadow = actorGo.AddComponent<GroundedContactShadow2D>();
            shadow.Configure(actorGo.transform, 1 << 6, new Vector2(0.86f, 0.20f), 0.68f, 5.5f);

            try
            {
                Physics2D.SyncTransforms();
                shadow.RefreshNow();
                Assert.IsNotNull(shadow.ShadowRenderer, "ShadowRenderer must be created by RefreshNow.");
                Assert.IsTrue(shadow.ShadowRenderer.enabled, "Grounded actor shadow must be enabled.");
                float groundedScaleX = shadow.ShadowRenderer.transform.localScale.x;
                float groundedAlpha = shadow.ShadowRenderer.color.a;

                // Elevated actor scales down and fades shadow smoothly.
                actorGo.transform.position = new Vector3(0f, 2.75f, 0f);
                Physics2D.SyncTransforms();
                shadow.RefreshNow();
                Assert.IsTrue(shadow.ShadowRenderer.enabled, "Mid-air actor within maxHeightUnits must still project shadow.");
                Assert.Less(shadow.ShadowRenderer.transform.localScale.x, groundedScaleX, "Elevated shadow must shrink.");
                Assert.Less(shadow.ShadowRenderer.color.a, groundedAlpha, "Elevated shadow must fade.");

                // Pausing menu must freeze shadow visible instead of popping it out (LP-CODE-REVIEW P1-3).
                float pausedScaleX = shadow.ShadowRenderer.transform.localScale.x;
                DeadCells.Core.MenuPauseState.Acquire();
                try
                {
                    actorGo.transform.position = new Vector3(0f, 0.02f, 0f);
                    Physics2D.SyncTransforms();
                    shadow.RefreshNow();
                    Assert.IsTrue(shadow.ShadowRenderer.enabled, "Contact shadow must stay frozen visible while MenuPauseState.IsPaused is true.");
                    Assert.AreEqual(pausedScaleX, shadow.ShadowRenderer.transform.localScale.x, 1e-4f,
                        "Contact shadow transform must freeze while MenuPauseState.IsPaused is true.");
                }
                finally
                {
                    DeadCells.Core.MenuPauseState.Release();
                }

                // Killing actor must hide contact shadow cleanly.
                health.Initialize(10, 0f);
                health.TakeDamage(new DeadCells.Combat.DamageInfo(999, 1, 0f, 0f, false, null));
                shadow.RefreshNow();
                Assert.IsFalse(shadow.ShadowRenderer.enabled, "Dead actor contact shadow must hide immediately.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(actorGo);
                UnityEngine.Object.DestroyImmediate(floorGo);
            }
        }

        [Test]
        public void PlayerFlameHead_HidesUnconditionallyDuringSpawnState_AndRestoresVisualFootLiftOnDisable()
        {
            string source = File.ReadAllText("Assets/_Project/Features/Player/Scripts/PlayerFlameHead.cs");
            StringAssert.Contains("currentState is PlayerSpawnState ||", source,
                "PlayerFlameHead.ShouldShowFlameHead must hide unconditionally throughout PlayerSpawnState including rebirth rise (LP-CODE-REVIEW P1-2).");

            var rootGo = new GameObject("Wave2Test_FlamePlayer");
            var visualGo = new GameObject("Visual", typeof(SpriteRenderer));
            visualGo.transform.SetParent(rootGo.transform, false);
            visualGo.transform.localPosition = Vector3.zero;

            try
            {
                var flameHead = rootGo.AddComponent<PlayerFlameHead>();
                // Invoke OnEnable / OnDisable lifecycle directly via SendMessage-free reflection to verify exact foot-lift restore.
                var onEnable = typeof(PlayerFlameHead).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var onDisable = typeof(PlayerFlameHead).GetMethod("OnDisable", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(onEnable);
                Assert.IsNotNull(onDisable);

                onEnable.Invoke(flameHead, null);
                Assert.AreEqual(flameHead.VisualFootLiftY, visualGo.transform.localPosition.y, 1e-4f,
                    "Visual child must receive exact VisualFootLiftY offset on enable.");

                onDisable.Invoke(flameHead, null);
                Assert.AreEqual(0f, visualGo.transform.localPosition.y, 1e-4f,
                    "Visual child must restore its original localPosition.y cleanly on disable.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        private static Transform FindTransformInRoots(GameObject[] roots, string exactName)
        {
            if (roots == null)
                return null;

            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] == null)
                    continue;
                Transform found = FindTransformRecursive(roots[i].transform, exactName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static Transform FindTransformRecursive(Transform current, string exactName)
        {
            if (current == null)
                return null;
            if (string.Equals(current.name, exactName, StringComparison.Ordinal))
                return current;

            for (int i = 0; i < current.childCount; i++)
            {
                Transform found = FindTransformRecursive(current.GetChild(i), exactName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private static void RestoreSavedScene(string scenePath)
        {
            if (!string.IsNullOrEmpty(scenePath) && File.Exists(scenePath))
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
